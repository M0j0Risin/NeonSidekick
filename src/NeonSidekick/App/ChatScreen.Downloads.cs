using NeonSidekick.Diagnostics;
using NeonSidekick.Downloads;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Speech;
using NeonSidekick.UI;

namespace NeonSidekick.App;

/// <summary>
/// The embedded download queue (2026-12-07, the user's pick: a second embedded download queues, where it paused the first before). Each pick is a
/// row of <see cref="DownloadRegistry.Current"/> from Queued through Running to its end, so the queue moves rows, not files, and the
/// <c>/downloads</c> pane lists the line. Only the newest pick switches the LLM when it ends (<see cref="EmbeddedPick.Serial"/>, with the LLM
/// generation it was picked under); earlier ones only install. A resume from the pane is install-only and takes no number.
/// </summary>
internal sealed partial class ChatScreen
{
    /// <summary>
    /// One embedded pick, queued or running. <paramref name="Model"/> null is the llama.cpp runtime alone (a partial of the pinned tag resumed);
    /// <paramref name="Serial"/> 0 an install-only resume, which never switches; <paramref name="Generation"/> the LLM generation at the pick.
    /// </summary>
    private sealed record EmbeddedPick(string Name, EmbeddedModel? Model, Func<Task>? Installed, long Serial, long Generation, DownloadHandle Row);

    private readonly object _pickGate = new();
    private readonly List<EmbeddedPick> _embeddedQueue = [];
    private EmbeddedPick? _runningPick;
    private long _embeddedPickSerial;

    /// <summary>Whether <paramref name="model"/> is downloading now or waits in the queue.</summary>
    private bool DownloadingOrQueued(EmbeddedModel model)
    {
        lock (_pickGate)
        {
            return (_jobs.Running(BackgroundJobKind.EmbeddedDownload) && string.Equals(_downloading?.Id, model.Id, StringComparison.Ordinal))
                || _embeddedQueue.Exists(p => string.Equals(p.Model?.Id, model.Id, StringComparison.Ordinal));
        }
    }

    // The pick's row, queued until its work starts: its total the catalog's sizes for what it will fetch, the runtime's included.
    private EmbeddedPick NewPick(IEmbeddedLlm embedded, EmbeddedModel model, Func<Task>? installed, long serial)
    {
        long total = embedded.BytesToDownload(model) + embedded.RuntimeBytesToDownload(_effective());
        var weights = EmbeddedModelCatalog.WeightsSpec(embedded.ModelsDirectory, model);
        var row = DownloadRegistry.Current.Begin(DownloadText.ModelName(model.Display, model.Quant), DownloadKind.Model, EmbeddedModelCatalog.Folder(embedded.ModelsDirectory, model), total,
            resumable: true, weights.DownloadUrl?.Host ?? "", queued: true);
        return new EmbeddedPick(DownloadText.ModelName(model.Display, model.Quant), model, installed, serial, _llmGeneration, row);
    }

    /// <summary>
    /// Queues or starts an embedded pick (<see cref="StartEmbeddedDownloadAsync"/>): behind a running one it waits, said with
    /// <see cref="DownloadText.Queued"/>; else it starts at once.
    /// </summary>
    private async Task PickEmbeddedDownloadAsync(IEmbeddedLlm embedded, EmbeddedModel model, Func<Task>? installed, bool installOnly, CancellationToken cancellationToken)
    {
        var pick = NewPick(embedded, model, installed, installOnly ? 0 : Interlocked.Increment(ref _embeddedPickSerial));
        _embeddedDownloads++;
        EmbeddedPick? ahead;
        lock (_pickGate)
        {
            ahead = _jobs.Running(BackgroundJobKind.EmbeddedDownload) ? _runningPick : null;
            if (ahead is not null)
            {
                _embeddedQueue.Add(pick);
            }
        }

        if (ahead is not null)
        {
            _transcript.Notice(DownloadText.Queued(pick.Name, ahead.Name));
            return;
        }

        await RunEmbeddedPickAsync(pick, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The pinned runtime's partial resumed from the pane: install-only, queued as a model's would be.</summary>
    private async Task PickRuntimeDownloadAsync(IEmbeddedLlm embedded, CancellationToken cancellationToken)
    {
        var effective = _effective();
        string name = DownloadText.RuntimeName(embedded.Backend(effective).Backend.ToString());
        var row = DownloadRegistry.Current.Begin(name, DownloadKind.Runtime, embedded.LlamaDirectory, embedded.RuntimeBytesToDownload(effective), resumable: true, queued: true);
        var pick = new EmbeddedPick(name, null, null, 0, _llmGeneration, row);
        EmbeddedPick? ahead;
        lock (_pickGate)
        {
            ahead = _jobs.Running(BackgroundJobKind.EmbeddedDownload) ? _runningPick : null;
            if (ahead is not null)
            {
                _embeddedQueue.Add(pick);
            }
        }

        if (ahead is not null)
        {
            _transcript.Notice(DownloadText.Queued(name, ahead.Name));
            return;
        }

        await RunEmbeddedPickAsync(pick, cancellationToken).ConfigureAwait(false);
    }

    // The pick's job: its row the ambient parent, so every file of the install reports into it, and started with the job's own cancel as its owner.
    private async Task RunEmbeddedPickAsync(EmbeddedPick pick, CancellationToken cancellationToken)
    {
        if (_session.Embedded is not { } embedded)
        {
            DownloadRegistry.Current.Remove(pick.Row.Id);
            return;
        }

        var effective = _effective();
        ModelResult result = default;
        lock (_pickGate)
        {
            _runningPick = pick;
        }

        _downloading = pick.Model;
        _transcript.Notice(pick.Serial == 0 || pick.Model is null ? DownloadText.Resuming(pick.Name) : BackgroundJobText.DownloadStarted(pick.Model));
        await _jobs.StartAsync(
            BackgroundJobKind.EmbeddedDownload,
            async (phase, token) =>
            {
                var outer = DownloadRegistry.Parent;
                DownloadRegistry.Parent = pick.Row;
                pick.Row.Start(DownloadRegistry.Owner);
                try
                {
                    result = pick.Model is { } model
                        ? await embedded.InstallAsync(model, effective, phase, token).ConfigureAwait(false)
                        : await embedded.EnsureRuntimeAsync(effective, phase, token).ConfigureAwait(false);
                    pick.Row.End(result.Ok, result.Detail);
                }
                catch (OperationCanceledException)
                {
                    pick.Row.End(DownloadState.Paused);
                    throw;
                }
                catch (Exception ex)
                {
                    pick.Row.End(false, ex.Message);
                    throw;
                }
                finally
                {
                    DownloadRegistry.Parent = outer;
                }
            },
            outcome => EmbeddedPickEndedAsync(pick, outcome, result, cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// A pick's end, at the loop top: a ✕ from <c>/downloads</c> says <see cref="DownloadText.Cancelled"/> (its partial deleted), any other stop
    /// <see cref="EmbeddedLlmText.PausedNotice"/>; installed, the switch only for the newest pick picked under the LLM generation still in force.
    /// The next queued pick starts either way.
    /// </summary>
    private async Task EmbeddedPickEndedAsync(EmbeddedPick pick, JobOutcome outcome, ModelResult result, CancellationToken cancellationToken)
    {
        lock (_pickGate)
        {
            if (ReferenceEquals(_runningPick, pick))
            {
                _runningPick = null;
            }
        }

        _downloading = null;
        DrainDiagnostics();
        if (outcome.End == JobEnd.Cancelled)
        {
            pick.Row.End(DownloadState.Paused);
            if (pick.Row.Entry().State == DownloadState.Cancelled)
            {
                DropPickPartials(pick);
                _transcript.Notice(DownloadText.Cancelled(pick.Name));
            }
            else
            {
                _transcript.Notice(EmbeddedLlmText.PausedNotice);
            }

            await StartNextEmbeddedAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        if (outcome.End == JobEnd.Failed || !result.Ok)
        {
            string error = outcome.Error?.Message ?? result.Detail;
            pick.Row.End(false, error);
            _transcript.Error(error);
            await StartNextEmbeddedAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        pick.Row.End(DownloadState.Done);
        if (pick.Model is not { } model)
        {
            _transcript.Notice(DownloadText.Installed(pick.Name));
            await StartNextEmbeddedAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        _transcript.Notice(NoticeGlyphs.Llm + EmbeddedLlmText.Installed(model));
        bool switches = pick.Serial != 0 && pick.Installed is not null
            && pick.Serial == Interlocked.Read(ref _embeddedPickSerial) && pick.Generation == _llmGeneration;
        if (!switches && pick.Serial != 0)
        {
            _transcript.Notice(BackgroundJobText.InstalledNotSwitched(model));
        }

        await StartNextEmbeddedAsync(cancellationToken).ConfigureAwait(false);
        if (switches)
        {
            await pick.Installed!().ConfigureAwait(false);
        }
    }

    // A ✕'s delete, for what the stopped work left that its own drop didn't reach (a cancel during the gate's wait or the merge). Never a file
    // another download writes.
    private void DropPickPartials(EmbeddedPick pick)
    {
        if (pick.Model is not { } model || _session.Embedded is not { } embedded)
        {
            return;
        }

        var paths = new List<string> { EmbeddedModelCatalog.WeightsSpec(embedded.ModelsDirectory, model).Path, EmbeddedModelCatalog.MmprojSpec(embedded.ModelsDirectory, model).Path };
        if (EmbeddedModelCatalog.DrafterSpec(embedded.ModelsDirectory, model) is { } drafter)
        {
            paths.Add(drafter.Path);
        }

        foreach (string path in paths.Where(p => !DownloadRegistry.Current.IsRunning(p)))
        {
            try
            {
                ModelStore.DropPartials(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                DiagnosticLog.Warn("Downloads", "Couldn't delete the partial of " + path + ": " + ex.Message);
            }
        }
    }

    /// <summary>The queue's next pick, when the slot is free and the screen isn't ending.</summary>
    private async Task StartNextEmbeddedAsync(CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested || _jobs.Running(BackgroundJobKind.EmbeddedDownload))
        {
            return;
        }

        EmbeddedPick next;
        lock (_pickGate)
        {
            if (_embeddedQueue.Count == 0)
            {
                return;
            }

            next = _embeddedQueue[0];
            _embeddedQueue.RemoveAt(0);
        }

        await RunEmbeddedPickAsync(next, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The queue emptied where the running download is paused (the embedded switch off, a profile switch): each queued pick with a partial on disk
    /// goes to Paused, the rest are dropped, said in one notice. The running one's stop is the caller's.
    /// </summary>
    private void EmptyEmbeddedQueue()
    {
        List<EmbeddedPick> dropped;
        lock (_pickGate)
        {
            dropped = [.. _embeddedQueue];
            _embeddedQueue.Clear();
        }

        foreach (var pick in dropped)
        {
            if (pick.Model is { } model && _session.Embedded?.State(model).Kind == EmbeddedModelStateKind.Partial)
            {
                pick.Row.End(DownloadState.Paused);
            }
            else
            {
                DownloadRegistry.Current.Remove(pick.Row.Id);
            }
        }

        if (dropped.Count > 0)
        {
            _transcript.Notice(DownloadText.QueueEmptied(dropped.Count));
        }
    }

    /// <summary>A queued pick of <paramref name="name"/>'s row taken out of the line (the pane's ✕, a removal); true when it was there.</summary>
    private bool UnqueuePick(int rowId)
    {
        EmbeddedPick? found;
        lock (_pickGate)
        {
            found = _embeddedQueue.Find(p => p.Row.Id == rowId);
            if (found is not null)
            {
                _embeddedQueue.Remove(found);
            }
        }

        if (found is null)
        {
            return false;
        }

        DownloadRegistry.Current.Remove(found.Row.Id);
        return true;
    }

    /// <summary>Moves a queued pick up (<paramref name="by"/> −1) or down (+1) in the line; false at an end.</summary>
    private bool MoveQueuedPick(int rowId, int by)
    {
        lock (_pickGate)
        {
            int at = _embeddedQueue.FindIndex(p => p.Row.Id == rowId);
            int to = at + by;
            if (at < 0 || to < 0 || to >= _embeddedQueue.Count)
            {
                return false;
            }

            (_embeddedQueue[at], _embeddedQueue[to]) = (_embeddedQueue[to], _embeddedQueue[at]);
        }

        DownloadRegistry.Current.Raise(force: true);
        return true;
    }

    /// <summary>
    /// ⏵ start now on a queued pick: it goes to the head of the line and the running one is paused, so the end's start takes it. Nothing runs: it
    /// starts at once.
    /// </summary>
    private async Task<bool> StartQueuedNowAsync(int rowId, CancellationToken cancellationToken)
    {
        EmbeddedPick? running;
        lock (_pickGate)
        {
            int at = _embeddedQueue.FindIndex(p => p.Row.Id == rowId);
            if (at < 0)
            {
                return false;
            }

            var pick = _embeddedQueue[at];
            _embeddedQueue.RemoveAt(at);
            _embeddedQueue.Insert(0, pick);
            running = _jobs.Running(BackgroundJobKind.EmbeddedDownload) ? _runningPick : null;
        }

        if (running is null)
        {
            await StartNextEmbeddedAsync(cancellationToken).ConfigureAwait(false);
        }
        else
        {
            DownloadRegistry.Current.Pause(running.Row.Id);
        }

        return true;
    }

    /// <summary>
    /// <c>/downloads</c> (2026-12-07, the user's ask): <see cref="DownloadsMenu"/>'s live pane, under a reply too; <c>clear</c> takes the finished
    /// rows off. Without the pane (or from the Web UI, which never sends it) the lines through <paramref name="sink"/>.
    /// </summary>
    private async Task ShowDownloadsAsync(string args, INoticeSink sink, CancellationToken cancellationToken)
    {
        if (string.Equals(args.Trim(), DownloadText.ClearWord, StringComparison.OrdinalIgnoreCase))
        {
            sink.Notice(DownloadText.Cleared(DownloadRegistry.Current.ClearFinished()));
            return;
        }

        if (args.Trim().Length > 0)
        {
            sink.Error(DownloadText.Usage);
            return;
        }

        if (_pane.Enabled && !FromWebNow)
        {
            await new DownloadsMenu(DownloadRegistry.Current, DownloadsHostNow(), sink, _menuPane, _pane.Time).ShowAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        var partials = ScanPartials();
        var entries = DownloadRegistry.Current.Snapshot().Where(e => !(e.State == DownloadState.Paused && partials.Any(p => !p.Orphan && p.Name == e.Name)))
            .Concat(partials.Select((p, i) => p.Entry(-(i + 1)))).ToList();
        foreach (string line in DownloadText.Lines(entries))
        {
            sink.Notice(line);
        }
    }

    // The pane's seams over this screen.
    private DownloadsHost DownloadsHostNow() => new(
        ScanPartials,
        () => _session.Embedded is { } embedded ? ModelStore.FreeBytesOn(embedded.ModelsDirectory) : null,
        QueuedPickRows,
        CanResume,
        ResumeDownloadAsync,
        UnqueuePick,
        MoveQueuedPick,
        StartQueuedNowAsync,
        DeletePartial);

    /// <summary>The partials on disk now, none while nothing embedded is here.</summary>
    private IReadOnlyList<PartialFile> ScanPartials() => _session.Embedded is { } embedded
        ? DownloadPartials.Scan(embedded.ModelsDirectory, embedded.LlamaDirectory, embedded.Catalog, DownloadRegistry.Current.IsRunning)
        : [];

    // ▶ on a partial of a catalog model or the pinned runtime, or on a paused row that names a catalog model; never while the embedded switch is
    // off (a resume is an install, and nothing is downloaded to be used then).
    private bool CanResume(DownloadEntry entry, PartialFile? partial) =>
        _session.Embedded is { } embedded && _effective().EmbeddedLlmServer
        && (partial is { Runtime: true } || (partial?.Model ?? ModelNamed(embedded, entry.Name)) is not null);

    private static EmbeddedModel? ModelNamed(IEmbeddedLlm embedded, string name) =>
        embedded.Catalog.FirstOrDefault(m => string.Equals(DownloadText.ModelName(m.Display, m.Quant), name, StringComparison.Ordinal));

    /// <summary>▶: an install-only pick of the model (or the runtime), queued behind a running one as any pick is.</summary>
    private async Task ResumeDownloadAsync(DownloadEntry entry, PartialFile? partial, CancellationToken cancellationToken)
    {
        if (_session.Embedded is not { } embedded)
        {
            return;
        }

        if (partial is { Runtime: true })
        {
            await PickRuntimeDownloadAsync(embedded, cancellationToken).ConfigureAwait(false);
            return;
        }

        if ((partial?.Model ?? ModelNamed(embedded, entry.Name)) is not { } model)
        {
            return;
        }

        if (DownloadingOrQueued(model))
        {
            _transcript.Notice(BackgroundJobText.AlreadyDownloading(model));
            return;
        }

        // A paused row of this run gives way to the new pick's row, so the model shows once.
        if (partial is null && entry.Id > 0)
        {
            DownloadRegistry.Current.Remove(entry.Id);
        }

        await PickEmbeddedDownloadAsync(embedded, model, installed: null, installOnly: true, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>🗑️: a partial's files to the Recycle Bin (the Trash), as every app delete under <c>File deletes to Recycle bin</c>; null when they went.</summary>
    private string? DeletePartial(PartialFile partial)
    {
        var bin = _effective().FileDeletesToRecycleBin ? _recycleBin : null;
        foreach (string path in partial.Files)
        {
            if (DownloadRegistry.Current.IsRunning(path))
            {
                continue;
            }

            try
            {
                var moved = bin?.Move(Path.GetFullPath(path));
                if (moved is { Outcome: Files.RecycleOutcome.Failed } failed)
                {
                    return failed.Message;
                }

                if (moved is null or { Outcome: Files.RecycleOutcome.NoBin })
                {
                    if (Directory.Exists(path))
                    {
                        Directory.Delete(path, recursive: true);
                    }
                    else if (File.Exists(path))
                    {
                        File.Delete(path);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return ex.Message;
            }
        }

        DiagnosticLog.Info("Downloads", "Deleted the partial " + partial.Path);
        return null;
    }

    /// <summary>The queued picks' row ids, in line order (the pane's ↑/↓ and its Queued section).</summary>
    private IReadOnlyList<int> QueuedPickRows()
    {
        lock (_pickGate)
        {
            return [.. _embeddedQueue.Select(p => p.Row.Id)];
        }
    }
}

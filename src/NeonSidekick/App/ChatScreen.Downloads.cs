using System.Collections.Concurrent;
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
/// <para>The line moves on when a pick ends, but for a ⏸ the user asked of the running one (2026-12-08, the user's call on review #49): that
/// holds the queue until something is started again. A ✕, a removal, ⏵ start now and the switch-off or a profile switch all move it on (the
/// last two empty it first). Whether a pick runs is <see cref="_runningPick"/>, set as it starts and cleared only at its end's handling, never
/// the job's slot, which frees before its end is drained (review #20).</para>
/// <para>From the pane under a reply (review #95, #97), ▶ and ⏵ wait for the idle line (<see cref="_downloadActs"/>), so no job starts on the
/// pane's token and nothing is written from the reply's watch; every pick's job runs on the screen's own token (<see cref="_lifetime"/>).</para>
/// </summary>
internal sealed partial class ChatScreen
{
    /// <summary>
    /// One embedded pick, queued or running. <paramref name="Model"/> null is the llama.cpp runtime alone (a partial resumed), of
    /// <paramref name="Backend"/> (the partial's own, 2026-12-08, review #44); <paramref name="Serial"/> 0 an install-only pick (Install only, or
    /// ▶), which never switches; <paramref name="Generation"/> the LLM generation at the pick. <paramref name="Resumed"/>: ▶'s pick, the only one
    /// whose start says "resuming" (2026-12-17, the Mac pass: an Install only on a fresh home said "📥 resuming …", serial 0 read as a resume).
    /// </summary>
    private sealed record EmbeddedPick(string Name, EmbeddedModel? Model, Func<Task>? Installed, long Serial, long Generation, DownloadHandle Row, LlamaBackend? Backend = null,
        bool Resumed = false);

    private readonly object _pickGate = new();
    private readonly List<EmbeddedPick> _embeddedQueue = [];
    private EmbeddedPick? _runningPick;
    private long _embeddedPickSerial;

    // The highest serial that switched (2026-12-08, review #45): a pick ⏵ start now paused and queued again ends after the newer one, and must
    // not switch back to itself.
    private long _switchedSerial;

    // The running pick ⏵ start now paused (2026-12-08, review #45): its end queues it again, behind the one started, rather than dropping it.
    private EmbeddedPick? _preempted;

    // The pick that ⏵ started over it (2026-12-08, review #70): the paused one goes back right after it while it still waits, else at the head.
    private EmbeddedPick? _preemptedFor;

    // The pick the user's ⏸ stopped (2026-12-08, review #68): it holds the line, explicitly, until a start, ⏵, its removal or its partial's 🗑️
    // lets go. It was implicit before (nothing running with picks queued), which nothing but a start released.
    private EmbeddedPick? _held;

    // An installed pick's switch (2026-12-08, review #64, #66): its end may be handled inside the downloads pane or on the turn task, and the
    // switch connects under its own watch, so there it waits here for the loop's top (a later switching pick replaces it); elsewhere it runs at once.
    private EmbeddedPick? _parkedSwitch;

    // Set while one AdvanceEmbeddedAsync is posted to the turn task from the pane's tick (2026-12-08, review #66), so the tick posts one at a time.
    private int _advancePosted;

    // The pane's acts under a reply and the update row's ✕ at the idle line (2026-12-08, review #95, #96, #97), run at the loop's top or by the
    // idle pane's Settle.
    private readonly ConcurrentQueue<Func<Task>> _downloadActs = new();

    // The screen's own token (RunAsync's), the one every pick's job runs on (2026-12-08, review #95: a job started on a pane's token was
    // cancelled by the pane's close).
    private CancellationToken _lifetime;

    /// <summary>
    /// The model page's and <c>/hf</c>'s <i>Install only</i> (2026-12-09, Item #19): an install-only pick behind the queue, as <c>/downloads</c>' resume
    /// makes one. Under a reply it waits for the idle line, as ▶ does (2026-12-11, review #25: it wrote to the transcript under the reply), and says
    /// nothing itself: true when it started now (or runs next, the reply over), false when it waits, so the caller says it in its own pane.
    /// </summary>
    private async Task<bool> InstallOnlyAsync(EmbeddedModel model, CancellationToken cancellationToken)
    {
        if (!_turnRunning)
        {
            await InstallOnlyNowAsync(model).ConfigureAwait(false);   // a fault is the caller's, never "started" (2026-12-13, review #19)
            return true;
        }

        _downloadActs.Enqueue(() => InstallOnlyNowAsync(model));
        if (ReplyOver)
        {
            Post(DrainDownloadActsAsync);   // the reply ended under the pane: the turn task runs it next (review #66's rule)
            return true;
        }

        return false;
    }

    /// <summary>Install only at the idle line: the same model downloading or queued says so and starts nothing (<see cref="StartEmbeddedDownloadAsync"/>'s guard).</summary>
    private async Task InstallOnlyNowAsync(EmbeddedModel model)
    {
        if (_session.Embedded is not { } embedded)
        {
            return;
        }

        if (DownloadingOrQueued(model))
        {
            _transcript.Notice(BackgroundJobText.AlreadyDownloading(model));
            return;
        }

        await PickEmbeddedDownloadAsync(embedded, model, installed: null, installOnly: true, _lifetime).ConfigureAwait(false);
    }

    /// <summary>
    /// The model page's <i>Stop the download</i> (Item #19): a queued pick of the model leaves the line; a running one pauses as <c>/downloads</c>' ⏸
    /// does, its partial kept for a resume. Never <see cref="StopEmbeddedDownloadOfAsync"/>, the removal's stop.
    /// </summary>
    private Task StopDownloadKeepingAsync(EmbeddedModel model)
    {
        int[] queued;
        int? running;
        lock (_pickGate)
        {
            queued = [.. _embeddedQueue.Where(p => string.Equals(p.Model?.Id, model.Id, StringComparison.Ordinal)).Select(p => p.Row.Id)];
            running = string.Equals(_runningPick?.Model?.Id, model.Id, StringComparison.Ordinal) ? _runningPick!.Row.Id : null;
        }

        foreach (int row in queued)
        {
            UnqueuePick(row);
        }

        if (running is int id)
        {
            DownloadRegistry.Current.Pause(id);
        }

        return Task.CompletedTask;
    }

    /// <summary>Whether <paramref name="model"/> is downloading now or waits in the queue.</summary>
    private bool DownloadingOrQueued(EmbeddedModel model)
    {
        lock (_pickGate)
        {
            return string.Equals(_runningPick?.Model?.Id, model.Id, StringComparison.Ordinal)
                || _embeddedQueue.Exists(p => string.Equals(p.Model?.Id, model.Id, StringComparison.Ordinal));
        }
    }

    // A queued row's ✕ takes it out of the line (2026-12-08, review #3: with no owner its ✕ was never offered); its job's cancel replaces it at
    // the start.
    private DownloadHandle QueuedRow(string name, DownloadKind kind, string target, long total, string host = "")
    {
        var row = DownloadRegistry.Current.Begin(name, kind, target, total, resumable: true, host, queued: true);
        row.SetOwner(() => UnqueuePick(row.Id));
        return row;
    }

    // The pick's row, queued until its work starts: its total the catalog's sizes for what it will fetch, the runtime's included (taken again at
    // the start, RunEmbeddedPickAsync).
    private EmbeddedPick NewPick(IEmbeddedLlm embedded, EmbeddedModel model, Func<Task>? installed, long serial)
    {
        var effective = _effective();
        long total = embedded.BytesToDownload(model, effective.EmbeddedDrafter) + embedded.RuntimeBytesToDownload(effective);
        var weights = EmbeddedModelCatalog.WeightsSpec(embedded.ModelsDirectory, model);
        string name = DownloadText.ModelName(model.Display, model.Quant);
        string folder = EmbeddedModelCatalog.Folder(embedded.ModelsDirectory, model);
        DropPausedRows(DownloadKind.Model, folder);
        var row = QueuedRow(name, DownloadKind.Model, folder, total, weights.DownloadUrl?.Host ?? "");
        return new EmbeddedPick(name, model, installed, serial, _llmGeneration, row);
    }

    // This run's Paused rows of the same thing give way to a new pick's row, so it shows once (2026-12-08, review #69, #41: ▶ from a partial, a
    // re-pick from /server, /hf or the catalog left the old row beside the new one).
    private static void DropPausedRows(DownloadKind kind, string target) =>
        DownloadRegistry.Current.RemoveWhere(e => e.State == DownloadState.Paused && e.Kind == kind && SameFolder(e.Target, target));

    /// <summary>Whether two download targets name the same folder (full paths, a trailing separator aside, case ignored).</summary>
    internal static bool SameFolder(string a, string b) =>
        a.Length > 0 && b.Length > 0
        && string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Queues or starts an embedded pick (<see cref="StartEmbeddedDownloadAsync"/>): behind a running one it waits, said with
    /// <see cref="DownloadText.Queued"/>; else it starts at once. <paramref name="releasesHold"/>: ▶'s own pick, which starts at once past a ⏸'s
    /// hold (2026-12-11, review #33: any pick did, so a new one jumped the held line).
    /// </summary>
    private async Task PickEmbeddedDownloadAsync(IEmbeddedLlm embedded, EmbeddedModel model, Func<Task>? installed, bool installOnly, CancellationToken cancellationToken,
        bool releasesHold = false, bool resumed = false)
    {
        var pick = NewPick(embedded, model, installed, installOnly ? 0 : Interlocked.Increment(ref _embeddedPickSerial)) with { Resumed = resumed };
        _embeddedDownloads++;
        await QueueOrRunAsync(pick, releasesHold).ConfigureAwait(false);
    }

    /// <summary>
    /// The runtime's partial resumed from the pane: install-only, queued as a model's would be, of <paramref name="backend"/> (the partial's own),
    /// else the one in force. Refused while a runtime pick already runs or waits (2026-12-08, review #75).
    /// </summary>
    private async Task PickRuntimeDownloadAsync(IEmbeddedLlm embedded, LlamaBackend? backend)
    {
        var chosen = backend ?? embedded.Backend(_effective()).Backend;
        string name = DownloadText.RuntimeName(LlamaRelease.Name(chosen));
        bool already;
        lock (_pickGate)
        {
            // The same backend's runtime only (2026-12-08, review #72: another backend's partial is another download).
            already = (_runningPick is { Model: null } running && running.Backend == chosen) || _embeddedQueue.Exists(p => p.Model is null && p.Backend == chosen);
        }

        if (already)
        {
            _transcript.Notice(DownloadText.AlreadyInLine(name));
            return;
        }

        // Its target the backend's own install folder (2026-12-08, review #47: the whole llama folder hid every other runtime's partial).
        string folder = LlamaRelease.Folder(embedded.LlamaDirectory, chosen);
        DropPausedRows(DownloadKind.Runtime, folder);
        var row = QueuedRow(name, DownloadKind.Runtime, folder, embedded.RuntimeBytesToDownload(chosen));
        await QueueOrRunAsync(new EmbeddedPick(name, null, null, 0, _llmGeneration, row, chosen), releasesHold: true).ConfigureAwait(false);   // ▶'s alone
    }

    // Behind a running pick it waits; else it runs now, taken as running under the same lock so a second pick can't slip past it. A ⏸'s hold or a
    // line already waiting keeps it at the tail too (2026-12-11, review #33), unless it is ▶'s own (releasesHold) or a pick of the held download
    // itself (the user taking it up again, as ▶ would), which starts and lets go.
    private async Task QueueOrRunAsync(EmbeddedPick pick, bool releasesHold = false)
    {
        string? behind;
        bool startHead = false;
        lock (_pickGate)
        {
            releasesHold |= _held is { } held && (held.Model is { } heldModel
                ? string.Equals(heldModel.Id, pick.Model?.Id, StringComparison.Ordinal)
                : pick.Model is null && held.Backend == pick.Backend);
            behind = _runningPick?.Name
                ?? (releasesHold ? null : _held?.Name ?? (_embeddedQueue.Count > 0 ? _embeddedQueue[0].Name : null));
            if (behind is not null)
            {
                _embeddedQueue.Add(pick);
                startHead = _runningPick is null && _held is null;   // a line with nothing running or holding it: its head starts
            }
            else
            {
                _runningPick = pick;
            }
        }

        if (behind is not null)
        {
            _transcript.Notice(DownloadText.Queued(pick.Name, behind));
            if (startHead)
            {
                await StartNextEmbeddedAsync().ConfigureAwait(false);
            }

            return;
        }

        await RunEmbeddedPickAsync(pick).ConfigureAwait(false);
    }

    // The pick's job: its row the ambient parent, so every file of the install reports into it, and started with the job's own cancel as its owner.
    // Its total and file count are taken again here (2026-12-08, review #64): the pick ahead may have brought the runtime or a shared file.
    private async Task RunEmbeddedPickAsync(EmbeddedPick pick)
    {
        if (_session.Embedded is not { } embedded)
        {
            lock (_pickGate)
            {
                if (ReferenceEquals(_runningPick, pick))
                {
                    _runningPick = null;
                }
            }

            DownloadRegistry.Current.Remove(pick.Row.Id);
            await StartNextEmbeddedAsync().ConfigureAwait(false);
            return;
        }

        var effective = _effective();
        ModelResult result = default;
        lock (_pickGate)
        {
            _runningPick = pick;
            _held = null;   // a start lets go of a ⏸'s hold (review #49)
        }

        if (pick.Model is { } picked)
        {
            pick.Row.SetTotal(embedded.BytesToDownload(picked, effective.EmbeddedDrafter) + embedded.RuntimeBytesToDownload(effective));
            pick.Row.SetFiles(embedded.FilesToDownload(picked, effective.EmbeddedDrafter));
        }
        else
        {
            pick.Row.SetTotal(embedded.RuntimeBytesToDownload(pick.Backend ?? embedded.Backend(effective).Backend));
        }

        _downloading = pick.Model;
        _transcript.Notice(pick.Resumed || pick.Model is null ? DownloadText.Resuming(pick.Name) : BackgroundJobText.DownloadStarted(pick.Model));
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
                        : await embedded.EnsureRuntimeAsync(effective, phase, token, pick.Backend).ConfigureAwait(false);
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
            outcome => EmbeddedPickEndedAsync(pick, outcome, result),
            _lifetime).ConfigureAwait(false);
    }

    /// <summary>
    /// A pick's end, at the loop top or wherever the line is moved on (<see cref="AdvanceEmbeddedAsync"/>): a ✕ from <c>/downloads</c> says
    /// <see cref="DownloadText.Cancelled"/> (its partial deleted, else <see cref="DownloadText.CancelledKept"/>), a ⏵ start now's pause queues it
    /// again behind the one started, any other stop <see cref="EmbeddedLlmText.PausedNotice"/>; installed, the switch only for the newest pick
    /// picked under the LLM generation still in force, parked for the loop's top (<see cref="_parkedSwitch"/>). The next queued pick starts, but
    /// after the user's own ⏸, which holds the line (<see cref="_held"/>, 2026-12-08, review #49).
    /// </summary>
    private async Task EmbeddedPickEndedAsync(EmbeddedPick pick, JobOutcome outcome, ModelResult result)
    {
        bool preempted;
        EmbeddedPick? startedOver = null;
        lock (_pickGate)
        {
            if (ReferenceEquals(_runningPick, pick))
            {
                _runningPick = null;
            }

            preempted = ReferenceEquals(_preempted, pick);
            if (preempted)
            {
                _preempted = null;
                startedOver = _preemptedFor;
                _preemptedFor = null;
            }
        }

        _downloading = null;
        DrainDiagnostics();
        // A ⏸ or ⏵ that landed as the install finished (2026-12-08, review #71): the job reads cancelled, but the work ended Ok and its row Done.
        bool installed = outcome.End != JobEnd.Failed && (result.Ok || pick.Row.Entry().State == DownloadState.Done);
        if (!installed && outcome.End == JobEnd.Cancelled)
        {
            pick.Row.End(DownloadState.Paused);
            var state = pick.Row.Entry().State;
            if (state == DownloadState.Cancelled)
            {
                _transcript.Notice(DropPickPartials(pick) ? DownloadText.Cancelled(pick.Name) : DownloadText.CancelledKept(pick.Name));
            }
            else if (preempted)
            {
                Requeue(pick, startedOver);
            }
            else
            {
                _transcript.Notice(_effective().EmbeddedLlmServer ? EmbeddedLlmText.PausedNotice : EmbeddedLlmText.PausedSwitchedOffNotice);
                if (pick.Row.PauseAsked)
                {
                    lock (_pickGate)
                    {
                        _held = pick;   // the user's ⏸ holds the line (review #49)
                    }
                }
            }

            await StartNextEmbeddedAsync().ConfigureAwait(false);
            return;
        }

        if (!installed)
        {
            string error = outcome.Error?.Message ?? result.Detail;
            pick.Row.End(false, error);
            _transcript.Error(error);
            await StartNextEmbeddedAsync().ConfigureAwait(false);
            return;
        }

        pick.Row.End(DownloadState.Done);
        if (pick.Model is not { } model)
        {
            _transcript.Notice(DownloadText.Installed(pick.Name));
            await StartNextEmbeddedAsync().ConfigureAwait(false);
            return;
        }

        _transcript.Notice(NoticeGlyphs.Llm + EmbeddedLlmText.Installed(model));
        // The newest pick switches: no newer one waits in the line (2026-12-08, review #63: the all-time serial left a pick whose newer one was
        // unqueued never switching), none switched already, and the LLM generation unchanged.
        bool switches;
        lock (_pickGate)
        {
            switches = pick.Serial != 0 && pick.Installed is not null && pick.Serial > _switchedSerial
                && !_embeddedQueue.Exists(p => p.Serial > pick.Serial) && pick.Generation == _llmGeneration;
            if (switches)
            {
                _switchedSerial = pick.Serial;
                _parkedSwitch = pick;
            }
        }

        if (!switches && pick.Serial != 0)
        {
            _transcript.Notice(BackgroundJobText.InstalledNotSwitched(model));
        }

        await StartNextEmbeddedAsync().ConfigureAwait(false);
        if (switches && !_turnRunning && !_menuPane.IsOpen)
        {
            await RunParkedSwitchAsync().ConfigureAwait(false);   // no pane and no turn here: the switch runs now, as before
        }
    }

    /// <summary>
    /// The parked switch (<see cref="_parkedSwitch"/>), at the loop's top after the jobs' ends: never inside a pane or on the turn task, since it
    /// connects under its own watch. Still only under the LLM generation it was picked in.
    /// </summary>
    private async Task RunParkedSwitchAsync()
    {
        EmbeddedPick? pick;
        lock (_pickGate)
        {
            pick = _parkedSwitch;
            _parkedSwitch = null;
        }

        if (pick?.Installed is { } installed && pick.Generation == _llmGeneration)
        {
            await installed().ConfigureAwait(false);
        }
    }

    // A pick ⏵ start now paused goes back in the line behind the one started (2026-12-08, review #45): right after it while it still waits (a
    // second ⏵ may have put another ahead, review #70), else at the head; the same pick (its serial and its switch), a fresh queued row in place
    // of its paused one, so it shows once.
    private void Requeue(EmbeddedPick pick, EmbeddedPick? startedOver)
    {
        var entry = pick.Row.Entry();
        var row = QueuedRow(pick.Name, pick.Row.Kind, pick.Row.Target, entry.Total ?? 0, pick.Row.Host);
        DownloadRegistry.Current.Remove(pick.Row.Id);
        EmbeddedPick? ahead;
        lock (_pickGate)
        {
            int after = startedOver is null ? -1 : _embeddedQueue.FindIndex(p => ReferenceEquals(p, startedOver));
            int at = after + 1;
            _embeddedQueue.Insert(at, pick with { Row = row });
            ahead = at > 0 ? _embeddedQueue[at - 1] : _runningPick;
        }

        if (ahead is not null)
        {
            _transcript.Notice(DownloadText.Queued(pick.Name, ahead.Name));
        }
    }

    /// <summary>
    /// What a pick writes: a model's weights, projector and drafter (each with its catalog file, null for the weights), or the runtime's
    /// <c>.parts</c> folder. The partials scan keeps away from them while the pick runs or waits (2026-12-08, review #21: a running install's own
    /// projector partial, not yet begun, was listed as deletable).
    /// </summary>
    private static List<(string Path, EmbeddedFile? File)> PickPaths(IEmbeddedLlm embedded, EmbeddedPick pick) => PickPaths(embedded, pick.Model, pick.Backend);

    private static List<(string Path, EmbeddedFile? File)> PickPaths(IEmbeddedLlm embedded, EmbeddedModel? picked, LlamaBackend? backend)
    {
        if (picked is not { } model)
        {
            return [(ModelStore.PartsPath(LlamaRelease.Folder(embedded.LlamaDirectory, backend ?? LlamaBackend.Cpu)), null)];
        }

        var paths = EmbeddedModelCatalog.WeightSpecs(embedded.ModelsDirectory, model).Select(w => (w.Path, (EmbeddedFile?)null)).ToList();   // every part (Item #18)
        foreach (var file in EmbeddedModelCatalog.SharedFiles(model))
        {
            paths.Add((EmbeddedModelCatalog.SharedPath(embedded.ModelsDirectory, file), file));
        }

        return paths;
    }

    /// <summary>
    /// A ✕'s delete, for what the stopped work left that its own drop didn't reach (a cancel during the gate's wait or the merge). Never a file
    /// another download writes, nor a shared file another model in the line, installed or part-way uses (2026-12-08, review #5). A runtime pick's
    /// <c>.parts</c> folder too (review #82). True when everything went.
    /// </summary>
    private bool DropPickPartials(EmbeddedPick pick)
    {
        if (_session.Embedded is not { } embedded)
        {
            return false;
        }

        bool all = true;
        foreach (var (path, file) in PickPaths(embedded, pick))
        {
            if (DownloadRegistry.Current.IsRunning(path) || (file is not null && SharedElsewhere(embedded, pick, file)))
            {
                all = false;
                continue;
            }

            try
            {
                if (pick.Model is null)
                {
                    if (Directory.Exists(path))
                    {
                        Directory.Delete(path, recursive: true);
                    }
                }
                else
                {
                    ModelStore.DropPartials(path);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                all = false;
                DiagnosticLog.Warn("Downloads", "Couldn't delete the partial of " + path + ": " + ex.Message);
            }
        }

        return all;
    }

    // Whether another model uses this shared file and needs what's on disk of it: one in the line or running, installed, or part-way.
    private bool SharedElsewhere(IEmbeddedLlm embedded, EmbeddedPick pick, EmbeddedFile file)
    {
        List<string> picked;
        lock (_pickGate)
        {
            picked = [.. _embeddedQueue.Append(_runningPick).Where(p => p is not null && !ReferenceEquals(p, pick) && p.Model is not null).Select(p => p!.Model!.Id)];
        }

        return embedded.Catalog.Any(m => !string.Equals(m.Id, pick.Model?.Id, StringComparison.Ordinal) && EmbeddedModelCatalog.Uses(m, file)
            && (picked.Contains(m.Id, StringComparer.Ordinal) || embedded.State(m).Kind is EmbeddedModelStateKind.Installed or EmbeddedModelStateKind.Partial));
    }

    /// <summary>The queue's next pick, when none runs and the screen isn't ending.</summary>
    private async Task StartNextEmbeddedAsync()
    {
        if (_lifetime.IsCancellationRequested)
        {
            return;
        }

        EmbeddedPick next;
        lock (_pickGate)
        {
            // Idempotent (2026-12-08, review #64): nothing while one runs, the user's ⏸ holds the line, or nothing waits.
            if (_runningPick is not null || _held is not null || _embeddedQueue.Count == 0)
            {
                return;
            }

            next = _embeddedQueue[0];
            _embeddedQueue.RemoveAt(0);
            _runningPick = next;
        }

        await RunEmbeddedPickAsync(next).ConfigureAwait(false);
    }

    /// <summary>
    /// The queue emptied where the running download is paused (the embedded switch off, a profile switch): each queued pick with a partial on disk
    /// goes to Paused, the rest are dropped, said in one notice. The running one's stop is the caller's, and a start now's pause won't queue it again.
    /// </summary>
    private void EmptyEmbeddedQueue()
    {
        List<EmbeddedPick> dropped;
        lock (_pickGate)
        {
            dropped = [.. _embeddedQueue];
            _embeddedQueue.Clear();
            _preempted = null;
            _preemptedFor = null;
            _held = null;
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

    /// <summary>A queued pick's row taken out of the line (the pane's ✕, a removal); true when it was there.</summary>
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
    /// ⏵ start now on a queued pick: the running one is paused, remembered with the pick started over it so its end queues it again right behind
    /// (review #45, #70), and the pick goes to the head once the pause is asked. Nothing runs (or the user's ⏸ holds the line): the hold lets go
    /// and it starts at once. A running one whose row already ended or is stopping has its end on the way (2026-12-08, review #1, #6, #65): it
    /// isn't paused again, the pick only goes to the head, and that end moves the line on. False when the pick isn't queued, or the running one
    /// can't pause.
    /// </summary>
    private async Task<bool> StartQueuedNowAsync(int rowId)
    {
        EmbeddedPick? running;
        EmbeddedPick pick;
        lock (_pickGate)
        {
            int at = _embeddedQueue.FindIndex(p => p.Row.Id == rowId);
            if (at < 0)
            {
                return false;
            }

            pick = _embeddedQueue[at];
            running = _runningPick;
        }

        if (running is null)
        {
            ToHead(pick);
            await ReleaseHoldAsync(_ => true).ConfigureAwait(false);
            return true;
        }

        var entry = running.Row.Entry();
        if (!entry.Active || entry.Stopping)
        {
            ToHead(pick);
            return true;
        }

        bool set;
        lock (_pickGate)
        {
            set = _preempted is null;
            if (set)
            {
                _preempted = running;
                _preemptedFor = pick;
            }
        }

        if (DownloadRegistry.Current.Pause(running.Row.Id))
        {
            ToHead(pick);
            return true;
        }

        if (set)
        {
            lock (_pickGate)
            {
                if (ReferenceEquals(_preempted, running))
                {
                    _preempted = null;
                    _preemptedFor = null;
                }
            }
        }

        return false;
    }

    // A queued pick to the head of the line, if it still waits.
    private void ToHead(EmbeddedPick pick)
    {
        lock (_pickGate)
        {
            if (_embeddedQueue.Remove(pick))
            {
                _embeddedQueue.Insert(0, pick);
            }
        }

        DownloadRegistry.Current.Raise(force: true);
    }

    /// <summary>
    /// The user's ⏸ lets go of the line (2026-12-08, review #68) when <paramref name="which"/> answers true for the held pick: ⏵ start now, the held
    /// model's removal, its partial's 🗑️. The next queued pick starts.
    /// </summary>
    private async Task ReleaseHoldAsync(Func<EmbeddedPick, bool> which)
    {
        lock (_pickGate)
        {
            if (_held is { } held && which(held))
            {
                _held = null;
            }
        }

        await StartNextEmbeddedAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Moves the line on where the user is (2026-12-08, review #64, #65, #66): the embedded downloads' ends first (only theirs: the other jobs'
    /// still wait for the loop's top), then the pane's acts, then the next pick. At the loop's top, from the idle downloads pane's tick, and on the
    /// turn task once the reply ended under a pane.
    /// </summary>
    private async Task AdvanceEmbeddedAsync()
    {
        await _jobs.DrainAsync(BackgroundJobKind.EmbeddedDownload).ConfigureAwait(false);
        await DrainDownloadActsAsync().ConfigureAwait(false);
        await StartNextEmbeddedAsync().ConfigureAwait(false);
    }

    // The downloads pane's tick (its Settle): idle, the line moves on here; under a reply that already ended (the acts run on the turn task while
    // the pane stays open), one advance at a time is posted to it; under a running reply, nothing (the acts wait for the idle line).
    private Task SettleDownloads()
    {
        if (!_turnRunning)
        {
            return AdvanceEmbeddedAsync();
        }

        if (ReplyOver && Interlocked.Exchange(ref _advancePosted, 1) == 0)
        {
            Post(async () =>
            {
                Volatile.Write(ref _advancePosted, 0);
                await AdvanceEmbeddedAsync().ConfigureAwait(false);
            });
        }

        return Task.CompletedTask;
    }

    // Whether the reply under a pane open now has ended, its acts running on the turn task (EndWatchAsync).
    private bool ReplyOver => Reply.Ended.IsCancellationRequested;

    /// <summary>Whether a job of <paramref name="kind"/> holds its slot (2026-12-08, review #57: a test waits for the slot to free, never a sleep).</summary>
    internal bool JobRunningForTests(BackgroundJobKind kind) => _jobs.Running(kind);

    /// <summary>
    /// <c>/downloads</c> (2026-12-07, the user's ask): <see cref="DownloadsMenu"/>'s live pane, under a reply too; <c>clear</c> takes the finished
    /// rows off. The downloaded pictures' <c>view</c>, <c>thumbs</c> and <c>purge</c> (2026-12-31) are <c>ChatScreen.BrowserFolder.cs</c>'s. Without the pane (or from the Web UI, which never sends it) the lines through <paramref name="sink"/>.
    /// </summary>
    private async Task ShowDownloadsAsync(string args, INoticeSink sink, CancellationToken cancellationToken)
    {
        if (string.Equals(args.Trim(), DownloadText.ClearWord, StringComparison.OrdinalIgnoreCase))
        {
            sink.Notice(DownloadText.Cleared(ClearDownloads(ScanPartials())));
            return;
        }

        switch (PictureFolderCommand.Parse(args))
        {
            case PictureFolderVerb.View:
                OpenViewerOn(DownloadsRootFolder, _downloadsOfUser);
                return;
            case PictureFolderVerb.Thumbs:
                OpenThumbsOn(DownloadsRootFolder, _downloadsOfUser);
                return;
            case PictureFolderVerb.Purge:
                await PurgeDownloadedPicturesAsync(cancellationToken).ConfigureAwait(false);
                return;
        }

        if (args.Trim().Length > 0)
        {
            sink.Error(DownloadText.Usage);
            return;
        }

        if (_pane.Enabled && !FromWebNow)
        {
            await new DownloadsMenu(DownloadRegistry.Current, DownloadsHostNow(sink), sink, _menuPane, _pane.Time).ShowAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        foreach (string line in DownloadText.Lines(DownloadPartials.Merge(DownloadRegistry.Current.Snapshot(), ScanPartials()), QueuedPickRows()))
        {
            sink.Notice(line);
        }
    }

    /// <summary>
    /// 🧹 and <c>/downloads clear</c>: the finished rows off, and the Paused ones with nothing left to resume (no partial on disk stands for them and
    /// ▶ can't start them again; 2026-12-08, review #22). How many went.
    /// </summary>
    private int ClearDownloads(IReadOnlyList<PartialFile> partials) =>
        DownloadRegistry.Current.ClearFinished()
        + DownloadRegistry.Current.RemoveWhere(e => e.State == DownloadState.Paused && !CanResume(e, null) && !partials.Any(p => DownloadPartials.SameDownload(e, p)));

    // The pane's seams over this screen.
    private DownloadsHost DownloadsHostNow(INoticeSink sink) => new(
        ScanPartials,
        () => _session.Embedded is { } embedded ? ModelStore.DriveSpaceOn(embedded.ModelsDirectory) : null,
        QueuedPickRows,
        CanResume,
        (entry, partial, _) => ResumeFromPaneAsync(entry, partial, sink),
        UnqueuePick,
        MoveQueuedPick,
        (rowId, _) => StartNowFromPaneAsync(rowId, sink),
        DeletePartial,
        DeletesToBin,
        SettleDownloads,
        ClearDownloads,
        DownloadBytesToCome);

    /// <summary>
    /// <c>/downloads</c>' "to come" on the models' drive (2026-12-29): what the running downloads still write, and what the waiting picks will. The disk
    /// checks keep <see cref="DownloadRegistry.PendingBytesOn"/>: a waiting pick is checked when it starts. Reads the drive.
    /// </summary>
    internal long DownloadBytesToCome()
    {
        if (_session.Embedded is not { } embedded)
        {
            return 0;
        }

        EmbeddedPick? running;
        List<EmbeddedPick> waiting;
        lock (_pickGate)
        {
            (running, waiting) = (_runningPick, [.. _embeddedQueue]);
        }

        // Taken as running, its job not begun: its row adds nothing yet, so it still counts as waiting.
        if (running?.Row.Entry().State == DownloadState.Queued)
        {
            waiting.Insert(0, running);
            running = null;
        }

        var effective = _effective();
        return DownloadRegistry.Current.PendingBytesOn(embedded.ModelsDirectory)
            + WaitingBytes(embedded, embedded.Backend(effective).Backend, effective.EmbeddedDrafter, [.. waiting.Select(Of)], running is null ? null : Of(running));

        static (EmbeddedModel?, LlamaBackend?) Of(EmbeddedPick pick) => (pick.Model, pick.Backend);
    }

    /// <summary>
    /// What the <paramref name="waiting"/> picks will write on the models' drive (2026-12-30, the review's #9: each row's own total counted a projector, a
    /// drafter or the runtime once a pick, and a resumed partial from its first byte): each file once, less what is on disk, and none the
    /// <paramref name="running"/> pick fetches, whose row counts them.
    /// </summary>
    internal static long WaitingBytes(IEmbeddedLlm embedded, LlamaBackend backend, bool drafter, IReadOnlyList<(EmbeddedModel? Model, LlamaBackend? Backend)> waiting,
        (EmbeddedModel? Model, LlamaBackend? Backend)? running)
    {
        ArgumentNullException.ThrowIfNull(embedded);
        ArgumentNullException.ThrowIfNull(waiting);
        var counted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (running is { } now)
        {
            _ = Sum(now);
        }

        return waiting.Sum(Sum);

        long Sum((EmbeddedModel? Model, LlamaBackend? Backend) pick)
        {
            long bytes = 0;
            foreach (var (path, file) in pick.Model is null ? [] : PickPaths(embedded, pick.Model, pick.Backend))
            {
                if ((drafter || file is null || !ReferenceEquals(file, pick.Model!.Drafter)) && counted.Add(path))
                {
                    long size = file?.Bytes ?? EmbeddedModelCatalog.WeightSpecs(embedded.ModelsDirectory, pick.Model!).First(w => w.Path == path).ApproxBytes;
                    bytes += Left(size, file is null ? [path] : [path, EmbeddedModelCatalog.LegacyPath(embedded.ModelsDirectory, pick.Model!, file)]);
                }
            }

            // The runtime every pick needs, its own backend's or the one in force; none when it is installed.
            var needed = pick.Backend ?? backend;
            string parts = PickPaths(embedded, null, needed)[0].Path;
            return counted.Add(parts) && DownloadRegistry.SameRoot(parts, embedded.ModelsDirectory)
                ? bytes + Math.Max(0, embedded.RuntimeBytesToDownload(needed) - DownloadPartials.FolderBytes(parts))
                : bytes;
        }

        // What is left of a file at the first of its places: nothing once it is whole at any.
        static long Left(long size, IReadOnlyList<string> places)
        {
            try
            {
                return places.Any(p => File.Exists(p) && new FileInfo(p).Length == size) ? 0 : Math.Max(0, size - ModelStore.PartialBytes(places[0]));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return size;
            }
        }
    }

    // ▶ from the pane: under a reply it waits for the idle line (review #95, #97), said so, or for the turn task once the reply ended (#66); else
    // it runs now, on the screen's task.
    private Task ResumeFromPaneAsync(DownloadEntry entry, PartialFile? partial, INoticeSink sink)
    {
        // Offered with the switch off too, and refused there with the reason (2026-12-18, the Mac pass: the row had no ▶ then, so the key did nothing).
        if (!_effective().EmbeddedLlmServer)
        {
            sink.Error(EmbeddedLlmText.ResumeSwitchedOffError);
            return Task.CompletedTask;
        }

        if (!_turnRunning)
        {
            return ResumeDownloadAsync(entry, partial);
        }

        _downloadActs.Enqueue(() => ResumeDownloadAsync(entry, partial));
        AfterTheReply(entry.Name, sink);
        return Task.CompletedTask;
    }

    // ⏵ from the pane, the same way.
    private Task<bool> StartNowFromPaneAsync(int rowId, INoticeSink sink)
    {
        if (!_turnRunning)
        {
            return StartQueuedNowAsync(rowId);
        }

        string? name;
        lock (_pickGate)
        {
            name = _embeddedQueue.Find(p => p.Row.Id == rowId)?.Name;
        }

        if (name is null)
        {
            return Task.FromResult(false);
        }

        _downloadActs.Enqueue(() => StartQueuedNowAsync(rowId));
        AfterTheReply(name, sink);
        return Task.FromResult(true);
    }

    // An act left for the idle line: said so under a running reply; once the reply ended under the pane (2026-12-08, review #66) the turn task
    // runs it next, posted, and nothing is said.
    private void AfterTheReply(string name, INoticeSink sink)
    {
        if (ReplyOver)
        {
            Post(DrainDownloadActsAsync);
            return;
        }

        sink.Notice(DownloadText.AfterTheReply(name));
    }

    /// <summary>The acts the pane left for the idle line, run in order (its top, or the idle pane's Settle). A failing one is a log line.</summary>
    private async Task DrainDownloadActsAsync()
    {
        while (_downloadActs.TryDequeue(out var act))
        {
            try
            {
                await act().ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                DiagnosticLog.Error("Downloads", "A downloads act failed: " + Llm.Assistant.Explain(ex), ex);
            }
        }
    }

    /// <summary>
    /// The partials on disk now, none while nothing embedded is here. A path counts as running while a download writes it, or a pick that runs or
    /// waits will (review #21).
    /// </summary>
    private IReadOnlyList<PartialFile> ScanPartials() => _session.Embedded is { } embedded
        ? DownloadPartials.Scan(embedded.ModelsDirectory, embedded.LlamaDirectory, embedded.Catalog, RunningCheck(embedded))
        : [];

    // Whether a path is written now or will be by a pick in the line: the registry's rows, then each pick's own paths.
    private Func<string, bool> RunningCheck(IEmbeddedLlm embedded)
    {
        List<string> picked;
        lock (_pickGate)
        {
            picked = [.. _embeddedQueue.Append(_runningPick).Where(p => p is not null).SelectMany(p => PickPaths(embedded, p!)).Select(p => p.Path)];
        }

        return path => DownloadRegistry.Current.IsRunning(path) || picked.Exists(p => DownloadRegistry.Covers(p, path) || DownloadRegistry.Covers(path, p));
    }

    // ▶ on a partial of a catalog model or the pinned runtime, or on a paused row that names a catalog model; never while the embedded switch is
    // off (a resume is an install, and nothing is downloaded to be used then).
    // The switch aside since 2026-12-18: ▶ shows with Embedded servers enabled off and says why it can't resume (ResumeFromPaneAsync).
    private bool CanResume(DownloadEntry entry, PartialFile? partial) =>
        _session.Embedded is { } embedded
        && (partial is { Runtime: true } || (partial?.Model ?? ModelNamed(embedded, entry)) is not null);

    /// <summary>
    /// The catalog model a paused row names: the one whose folder is the row's target (a pick's row targets the model's folder), else by its name
    /// (2026-12-11: an alias set while the row waited renamed the model, and the name alone found none).
    /// </summary>
    internal static EmbeddedModel? ModelNamed(IEmbeddedLlm embedded, DownloadEntry entry)
    {
        if (entry.Target.Length > 0)
        {
            string target = Path.GetFullPath(entry.Target).TrimEnd('\\', '/');
            if (embedded.Catalog.FirstOrDefault(m => string.Equals(Path.GetFullPath(EmbeddedModelCatalog.Folder(embedded.ModelsDirectory, m)).TrimEnd('\\', '/'), target,
                StringComparison.OrdinalIgnoreCase)) is { } byFolder)
            {
                return byFolder;
            }
        }

        return embedded.Catalog.FirstOrDefault(m => string.Equals(DownloadText.ModelName(m.Display, m.Quant), entry.Name, StringComparison.Ordinal));
    }

    /// <summary>▶: an install-only pick of the model (or the runtime, of the partial's own backend), queued behind a running one as any pick is.</summary>
    private async Task ResumeDownloadAsync(DownloadEntry entry, PartialFile? partial)
    {
        if (_session.Embedded is not { } embedded)
        {
            return;
        }

        if (partial is { Runtime: true })
        {
            await PickRuntimeDownloadAsync(embedded, partial.Backend).ConfigureAwait(false);
            return;
        }

        if ((partial?.Model ?? ModelNamed(embedded, entry)) is not { } model)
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

        await PickEmbeddedDownloadAsync(embedded, model, installed: null, installOnly: true, _lifetime, releasesHold: true, resumed: true).ConfigureAwait(false);   // ▶ (review #33)
    }

    // The test DeletePartial goes by: the bin when File › Delete to Recycle bin is on and there is one (the prompts say so, review #72).
    private bool DeletesToBin() => _effective().FileDeletesToRecycleBin && _recycleBin is not null;

    /// <summary>
    /// 🗑️: a partial's files to the Recycle Bin (the Trash), as every app delete under <c>File › Delete to Recycle bin</c>; null when they went.
    /// Refused whole while any of them is being written (2026-12-08, review #68: those were skipped and the rest said "deleted").
    /// </summary>
    private string? DeletePartial(PartialFile partial)
    {
        var running = _session.Embedded is { } embedded ? RunningCheck(embedded) : DownloadRegistry.Current.IsRunning;
        if (running(partial.Path) || partial.Files.Any(running))
        {
            return DownloadText.DownloadingNow;
        }

        var bin = DeletesToBin() ? _recycleBin : null;
        foreach (string path in partial.Files)
        {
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
        // The Paused rows it stood for go with it, unless something of theirs is still on disk (2026-12-08, review #19: ▶ on one restarted the
        // download from nothing), and a ⏸ that held the line on it lets go (review #68; the pane's next tick starts the next pick).
        var left = ScanPartials();
        DownloadRegistry.Current.RemoveWhere(e => e.State == DownloadState.Paused && DownloadPartials.SameDownload(e, partial)
            && !left.Any(p => DownloadPartials.SameDownload(e, p)));
        lock (_pickGate)
        {
            if (_held is { } held && DownloadPartials.SameDownload(held.Row.Entry(), partial))
            {
                _held = null;
            }
        }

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

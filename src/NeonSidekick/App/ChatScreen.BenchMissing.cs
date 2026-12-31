using NeonSidekick.Bench;
using NeonSidekick.Diagnostics;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Settings;
using NeonSidekick.UI;

namespace NeonSidekick.App;

// ── /bench missing (2026-12-28) ────────────────────────────────────────────

internal sealed partial class ChatScreen
{
    private string? _benchLevel;
    private volatile bool _benchBatch;

    /// <summary>The level the bars and the page show: the one a batch runs now, whose copy of the settings isn't saved, else <paramref name="saved"/>'s.</summary>
    internal string ReasoningShown(string saved) => Volatile.Read(ref _benchLevel) ?? _session.ReasoningInForce(saved);

    /// <summary>
    /// <c>/bench missing</c> (2026-12-28, the user's ask): every test on each local model, at each level it offers, that has no full run saved
    /// (<see cref="LlmSession.FindBenchMissingAsync"/>). The checklist first (the page, and a console without panes, get a yes/no over all of it), then the
    /// clean slate a run starts from, then the batch (<see cref="BenchBatch"/>) under one watch: typing, panes and <c>/exit</c> are what they are under
    /// <c>/bench</c>, and one Esc stops it all, keeping the runs that ended. It needs no connected model. The table, then the profile's own model again.
    /// </summary>
    private async Task HandleBenchMissingAsync(CancellationToken cancellationToken)
    {
        var history = new BenchHistory(_settings.ProfileDirectory);
        if (!history.TryRuns(out var saved, out string? unread))
        {
            _transcript.Error(BenchText.RunsUnread(unread));   // read as none, it would offer every level again
            return;
        }

        BenchMissingList? found = null;
        bool stopped = await WaitUnderWatchAsync(
            async token => found = await _transcript.WithSpinnerAsync(BenchText.MissingLooking, () => _session.FindBenchMissingAsync(_effective(), saved, token)).ConfigureAwait(false),
            KeySource.IsTurnCancel, cancellationToken).ConfigureAwait(false);
        if (stopped || found is not { } list)
        {
            return;
        }

        bool asks = !FromWebNow && _pane.Enabled && _menu.CanShowMenus() && list.Targets.Count > 0;
        if (!asks)
        {
            foreach (string note in list.Notes.Concat(BenchText.MissingLeftOut(list)))
            {
                _transcript.Notice(note);
            }

            if (list.Ticked.Count == 0)
            {
                if (list.Targets.Count == 0)
                {
                    _transcript.Notice(list.Complete > 0 ? BenchText.MissingNone : BenchText.MissingNoModels);
                }

                return;
            }
        }

        var picked = asks ? await _menu.PickBenchMissingAsync(list, cancellationToken).ConfigureAwait(false)
            : await ConfirmAsync(BenchText.MissingQuestion(list), cancellationToken).ConfigureAwait(false) ? list.Ticked : null;
        if (picked is null || !await EndPrivateForResetAsync(cancellationToken, ClearAndRefresh).ConfigureAwait(false))
        {
            return;
        }

        await RunBenchBatchAsync(history, picked, cancellationToken).ConfigureAwait(false);
    }

    private async Task RunBenchBatchAsync(BenchHistory history, IReadOnlyList<BenchTarget> targets, CancellationToken cancellationToken)
    {
        await StopWarmupAsync().ConfigureAwait(false);
        _llmGeneration++;
        _session.Usage.HideFromHint();
        Interlocked.Increment(ref _benchRuns);   // the Bench tab's deletes wait, as under a run
        using var idle = HoldIdle();
        var batch = new BenchBatch(_session, history, _time, new BenchScreenHost(this));
        var ordered = BenchMissing.Order(targets, _session.ShownBaseUrl, _session.ShownModelId);
        _benchBatch = true;
        try
        {
            using var batchCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            using var stop = new CancellationTokenSource();
            using var killScope = BeginKillScope(batchCts);
            var watcher = StartReplyWatch(batchCts, stop.Token, cancellationToken);
            try
            {
                await batch.RunAsync(ordered, batchCts.Token).ConfigureAwait(false);
            }
            finally
            {
                stop.Cancel();
                await watcher.ConfigureAwait(false);
                Volatile.Write(ref _benchLevel, null);
                _benchBatch = false;
                if (!cancellationToken.IsCancellationRequested)
                {
                    WriteBenchBatchEnd(batch);
                }

                bool killed = killScope.Kill is not null;   // once (asleep, 2026-12-30) or twice
                try
                {
                    await EndTurnAsync(closePane: batchCts.IsCancellationRequested, cancellationToken, run: true,
                        before: () => OweOwnModelAsync(batch, killed, cancellationToken)).ConfigureAwait(false);
                    if (!batch.Exited && !cancellationToken.IsCancellationRequested)
                    {
                        await batch.StartAgainAsync(_effective(), exiting: false, killed, cancellationToken).ConfigureAwait(false);
                    }
                }
                finally
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        await batch.ExitAsync(_effective(), phase: null).ConfigureAwait(false);   // the app closes: EndTurnAsync did none of it (2026-12-30)
                    }
                }
            }
        }
        finally
        {
            _benchBatch = false;
            Interlocked.Decrement(ref _benchRuns);
        }

        DrainDiagnostics();
    }

    // The profile's own model, owed as a switch under a reply is, so a server changed in a pane meanwhile wins. Nothing before an /exit, but the batch's own
    // let go (2026-12-30), and nothing after the kill switch when it is an embedded one: loaded again, it would be reported unloaded.
    private async Task OweOwnModelAsync(BenchBatch batch, bool killed, CancellationToken cancellationToken)
    {
        var saved = _effective();
        if (ExitComesNext())
        {
            await _transcript.WithSpinnerAsync(BenchText.MissingEnding, async setLabel =>
            {
                await batch.ExitAsync(saved, setLabel).ConfigureAwait(false);
                return true;
            }).ConfigureAwait(false);
            ReportLeftoverDocker();
            return;
        }

        bool gone = killed && EmbeddedEndpoint.Chosen(saved);
        await _transcript.WithSpinnerAsync(ConnectingLabel, async setLabel =>
        {
            await batch.LeaveAsync(saved, always: gone, setLabel, cancellationToken).ConfigureAwait(false);
            return true;
        }).ConfigureAwait(false);
        ReportLeftoverDocker();
        if (!gone)
        {
            if (batch.HasOwn(saved))
            {
                // A container at the profile's typed address, whose model loads for minutes: Ctrl+C ends the wait, as it ends a connect's (2026-12-30).
                await ConnectUnderWatchAsync(NoticeGlyphs.Llm, token => _transcript.WithSpinnerAsync(ConnectingLabel, async setLabel =>
                {
                    await batch.StartOwnAsync(saved, setLabel, token).ConfigureAwait(false);
                    return true;
                }), cancellationToken).ConfigureAwait(false);
            }

            _deferred |= SettingsChanges.Llm;
        }
    }

    // Whether an /exit waits with no message for the model before it (2026-12-30: one queued ahead of it went to whatever the batch had loaded last).
    private bool ExitComesNext()
    {
        foreach (var line in _pendingLines)
        {
            var command = line.CommandText is { } text ? ParseLine(text).Command : SlashCommand.None;
            if (command is SlashCommand.Exit or SlashCommand.None)
            {
                return command == SlashCommand.Exit;
            }
        }

        return false;
    }

    private void WriteBenchBatchEnd(BenchBatch batch)
    {
        if (batch.Stopped)
        {
            _transcript.Notice(BenchText.MissingStopped);
        }

        if (batch.Runs.Count == 0 && batch.Skipped.Count == 0)
        {
            return;
        }

        _transcript.Blank();
        WriteMarkdownReply(BenchText.MissingSummary(batch.Runs, batch.Skipped));
        if (batch.Runs.Count > 0)
        {
            _transcript.MarkupLine(_ => BenchText.Margin + Theme.StyleMarkup(Theme.DimText, BenchText.SeeResults), WebUi.FeedKind.Notice, BenchText.SeeResults);
        }
    }

    /// <summary>The screen under a batch: its writes are the turn task's, as a run's are.</summary>
    private sealed class BenchScreenHost(ChatScreen screen) : IBenchBatchHost
    {
        private readonly List<BenchResult> _held = [];   // without the pane the spinner owns the screen: written once it stops
        private int _idCells;
        private bool _gapped;

        public AppSettingsData Settings => screen._effective();

        /// <summary>
        /// The step under its spinner, the quick commands typed meanwhile run as under a reply: a batch takes hours, and until its end
        /// Ctrl+W did nothing and a <c>/sampling</c> value went to whatever model came last. They write on this task, so a result is posted too.
        /// </summary>
        public Task StepAsync(string label, Func<Action<string>, Task> step) => screen._transcript.WithSpinnerAsync(label, async setLabel =>
        {
            var running = step(setLabel);
            if (screen._pane.Enabled)
            {
                await screen.RunActsUntilAsync(running).ConfigureAwait(false);
                await screen.DrainActsAsync().ConfigureAwait(false);   // one posted as it ended
            }

            await running.ConfigureAwait(false);
            return true;
        });

        public async Task BetweenAsync(string? level)
        {
            Volatile.Write(ref screen._benchLevel, level);
            if (screen._pane.Enabled)
            {
                await screen.DrainActsAsync().ConfigureAwait(false);   // typed for the model that ran: before the next connect
            }

            screen._session.Usage.HideFromHint();
            screen._pane.RefreshHint();
            if (screen._session.TakeFitNote() is { } fitNote)
            {
                foreach (string line in fitNote.Split('\n'))
                {
                    screen._transcript.Notice(NoticeGlyphs.Llm + line);
                }
            }

            screen.ReportLeftoverDocker();
            screen.DrainDiagnostics();
        }

        public void Notice(string text) => screen._transcript.Notice(text);

        public void Error(string text) => screen._transcript.Error(text);

        public void Heading(BenchRun run, IReadOnlyList<BenchTest> tests, BenchContext context)
        {
            screen._transcript.Blank();
            screen.WriteBenchHeading(run, tests, context);
            _idCells = BenchText.IdCells(tests);
            _gapped = false;
        }

        public void Result(BenchResult result, IReadOnlyList<BenchTest> tests)
        {
            if (screen._pane.Enabled)
            {
                screen.Post(() => Write(result));
            }
            else
            {
                _held.Add(result);
            }
        }

        public void Ended(BenchRun run, bool saved)
        {
            _held.ForEach(Write);
            _held.Clear();
            screen._transcript.Notice(BenchText.MissingScore(run));
            if (!saved)
            {
                screen._transcript.Warning(BenchText.NotSaved);
            }
        }

        private void Write(BenchResult result)
        {
            if (!_gapped)
            {
                _gapped = true;
                screen._transcript.Blank();
            }

            screen.WriteTestResult(result, _idCells);
        }
    }
}

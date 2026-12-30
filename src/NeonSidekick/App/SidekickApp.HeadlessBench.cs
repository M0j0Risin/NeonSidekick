using NeonSidekick.Bench;
using NeonSidekick.Settings;

namespace NeonSidekick.App;

// ── /bench missing headless (2026-12-28) ───────────────────────────────────

public sealed partial class SidekickApp
{
    /// <summary>
    /// <c>/bench missing</c> headless: the models and levels it found, a line each, then the batch, unasked. A model that doesn't load is an <c>[error]</c>
    /// line, so the run ends with exit code 4; the others still run. The run's own model is connected again at the end.
    /// </summary>
    private async Task HeadlessBenchMissingAsync(LlmSession session, BenchHistory history, Func<Task> forgetConversation, CancellationToken cancellationToken)
    {
        if (!history.TryRuns(out var saved, out string? unread))
        {
            await HeadlessLineAsync("[error] " + BenchText.RunsUnread(unread)).ConfigureAwait(false);
            return;
        }

        var list = await session.FindBenchMissingAsync(EffectiveSettings, saved, cancellationToken).ConfigureAwait(false);
        foreach (string note in list.Notes.Concat(BenchText.MissingLeftOut(list)))
        {
            await HeadlessNoticeLineAsync("[notice] " + note).ConfigureAwait(false);
        }

        if (list.Ticked.Count == 0)
        {
            if (list.Targets.Count == 0)
            {
                await HeadlessNoticeLineAsync("[notice] " + (list.Complete > 0 ? BenchText.MissingNone : BenchText.MissingNoModels)).ConfigureAwait(false);
            }

            return;
        }

        await HeadlessNoticeLineAsync("[notice] " + BenchText.MissingCount(list.Ticked, list.Complete)).ConfigureAwait(false);
        foreach (var target in list.Ticked)
        {
            await HeadlessNoticeLineAsync("[notice] " + BenchText.MissingLine(target)).ConfigureAwait(false);
        }

        await forgetConversation().ConfigureAwait(false);
        var host = new HeadlessBenchHost(this, session);
        var batch = new BenchBatch(session, history, _time, host);
        await batch.RunAsync(BenchMissing.Order(list.Ticked, session.ShownBaseUrl, session.ShownModelId), cancellationToken).ConfigureAwait(false);
        await host.FlushAsync().ConfigureAwait(false);
        if (batch.Stopped)
        {
            await HeadlessNoticeLineAsync("[notice] " + BenchText.MissingStopped).ConfigureAwait(false);
        }

        if (batch.Runs.Count > 0 || batch.Skipped.Count > 0)
        {
            await HeadlessLineAsync(HeadlessReplyPrefix + BenchText.MissingSummary(batch.Runs, batch.Skipped)).ConfigureAwait(false);
        }

        try
        {
            if (!cancellationToken.IsCancellationRequested)
            {
                await batch.LeaveAsync(EffectiveSettings, always: false, host.Phase, cancellationToken).ConfigureAwait(false);
                await batch.StartOwnAsync(EffectiveSettings, host.Phase, cancellationToken).ConfigureAwait(false);
                await session.ConnectAsync(EffectiveSettings, host.Phase, cancellationToken).ConfigureAwait(false);
                await batch.StartAgainAsync(EffectiveSettings, exiting: false, killed: false, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            if (cancellationToken.IsCancellationRequested)
            {
                // Ctrl+C ends the run, and nothing is asked of a model any more: the batch's own goes, the containers that ran before come back (2026-12-30).
                await batch.ExitAsync(EffectiveSettings, host.Phase).ConfigureAwait(false);
            }
        }

        await host.BetweenAsync(null).ConfigureAwait(false);
        if (cancellationToken.IsCancellationRequested)
        {
            return;
        }

        await HeadlessNoticeLineAsync("[notice] " + (session.Endpoint is { } endpoint ? LlmSession.ConnectedLine(endpoint) : HeadlessNoServerLine)).ConfigureAwait(false);
    }

    /// <summary>Headless under a batch: a line per event. Each is written as it comes, after the one before.</summary>
    private sealed class HeadlessBenchHost(SidekickApp app, LlmSession session) : IBenchBatchHost
    {
        private Task _written = Task.CompletedTask;
        private string? _said;

        public AppSettingsData Settings => app.EffectiveSettings;

        /// <summary>A Docker container's steps, said as at the start of a run.</summary>
        public void Phase(string step)
        {
            if (Docker.DockerServerText.IsClearStep(step))
            {
                app.HeadlessDockerPhase(step);
            }
        }

        public async Task StepAsync(string label, Func<Action<string>, Task> step)
        {
            // A step's name once: a model's levels connect it again, and a run's tests have lines of their own.
            if (label != _said)
            {
                _said = label;
                Notice(label);
            }

            await FlushAsync().ConfigureAwait(false);
            await step(Phase).ConfigureAwait(false);
            await FlushAsync().ConfigureAwait(false);
        }

        public async Task BetweenAsync(string? level)
        {
            if (session.TakeFitNote() is { } fitNote)
            {
                foreach (string line in fitNote.Split('\n'))
                {
                    Notice(line);
                }
            }

            await FlushAsync().ConfigureAwait(false);
            app.ReportHeadlessLeftover(session);
        }

        public void Notice(string text) => _written = AfterAsync(_written, () => app.HeadlessNoticeLineAsync("[notice] " + text));

        public void Error(string text) => _written = AfterAsync(_written, () => app.HeadlessLineAsync("[error] " + text));

        public void Heading(BenchRun run, IReadOnlyList<BenchTest> tests, BenchContext context)
        {
            if (tests.Any(t => t.SizedToWindow))
            {
                Notice(BenchText.ContextLine(context, tests));
            }
        }

        public void Result(BenchResult result, IReadOnlyList<BenchTest> tests)
        {
            Notice(BenchText.ResultLine(result));
            if (BenchText.AnswerLine(result) is { } answer)
            {
                Notice(answer);
            }
        }

        public void Ended(BenchRun run, bool saved)
        {
            Notice(BenchText.MissingScore(run));
            if (!saved)
            {
                Notice(BenchText.NotSaved);
            }
        }

        public Task FlushAsync() => _written;

        private static async Task AfterAsync(Task before, Func<Task> write)
        {
            await before.ConfigureAwait(false);
            await write().ConfigureAwait(false);
        }
    }
}

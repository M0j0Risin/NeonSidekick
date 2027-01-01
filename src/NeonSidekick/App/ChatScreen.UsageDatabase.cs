using NeonSidekick.Sessions;
using NeonSidekick.UI;
using Spectre.Console.Rendering;

namespace NeonSidekick.App;

// ── /usage › Database (2026-12-06, the user's asks and picks: the Session database section and Models on a tab of their own, between Sessions
// and Bench) ────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────
// The database's figures and each model across the saved sessions, both read once a visit (a purge or rename on the Sessions tab
// reads them again, UsageSessionsChanged). The section was the Sessions tab's (after its list) and Models Bench's (at its top) until then.
// Two buttons since 2026-12-31: 📗 export and 🧹 reclaim, neither changing a session.

internal sealed partial class ChatScreen
{
    /// <summary>The Session database section's figures for this visit, read at the tab's first build.</summary>
    private SessionDbStats? _usageDatabaseStats;

    /// <summary>The Database tab's content (2026-12-06): the Session database section, then Models.</summary>
    private IRenderable UsageDatabaseTab() =>
        UsageText.DatabaseTab(_usageDatabaseStats ??= UsageDatabaseStats(), UsageModelsFacts(_usageModelStats ??= _sessions.ModelStats()), UsageBodyWidth());

    /// <summary>The tab with no pane (2026-12-06, <c>/usage database</c>): the section's lines, a blank line, then Models'.</summary>
    private IEnumerable<string> UsageDatabaseLines() =>
        UsageText.DatabaseLines(UsageDatabaseStats(), UsageModelsFacts(_sessions.ModelStats()), UsageBodyWidth());

    /// <summary>
    /// The Session database section's figures (2026-11-29, the user's ask), read when the tab is built: the unreadable sentinel while the
    /// store can't be read, so the section says so rather than vanishing.
    /// </summary>
    private SessionDbStats UsageDatabaseStats()
    {
        var effective = _effective();
        return _sessions.DatabaseStats(_time.GetUtcNow(), effective.SessionRetentionDays, _time.LocalTimeZone) is { } stats
            ? stats with { Logging = effective.SessionLogging }
            : SessionDbStats.Unreadable;
    }

    // ── 📗 export and 🧹 reclaim (2026-12-31, the user's asks) ──────────────────────────────────

    /// <summary>What a button on the tab closed the pane for; the visit's loop does it and opens the tab again.</summary>
    private enum UsageDatabaseAct
    {
        None,
        Export,
        Reclaim,
    }

    private UsageDatabaseAct _usageDatabaseAct;

    private bool UsageDatabaseHasSessions() => (_usageDatabaseStats ??= UsageDatabaseStats()).Sessions > 0;

    private bool UsageDatabaseReclaimable() => (_usageDatabaseStats ??= UsageDatabaseStats()).FreeBytes >= UsageText.ReclaimMinBytes;

    /// <summary>The tab's 📗 export, <see cref="UsageBenchExportButton"/>'s twin: drawn while any session is saved, and not refused under a reply, as it only reads.</summary>
    private InfoButton UsageDatabaseExportButton() => new(
        UsageText.DatabaseExportButton,
        new InfoKey(UsageText.DatabaseExportKey),
        UsageDatabaseHasSessions,
        _ =>
        {
            _usageDatabaseAct = UsageDatabaseAct.Export;
            return InfoStopResult.Close;
        });

    /// <summary>The tab's 🧹 reclaim: drawn while there is <see cref="UsageText.ReclaimMinBytes"/> to give back; under a reply it waits, whose turn is saved through the same lock.</summary>
    private InfoButton UsageDatabaseReclaimButton(ReplyRun reply) => new(
        UsageText.DatabaseReclaimButton,
        new InfoKey(UsageText.DatabaseReclaimKey),
        UsageDatabaseReclaimable,
        _ =>
        {
            if (reply.Running)
            {
                _info.Status(MenuPane.NoticeKind.Notice, SettingsMenu.NotWhileReplyRunsNotice);
                return InfoStopResult.Stay;
            }

            _usageDatabaseAct = UsageDatabaseAct.Reclaim;
            return InfoStopResult.Close;
        });

    /// <summary>The export: the app's yes/no naming the count and the file, cursor on No; a yes reads the store and writes it off the screen's thread. A No says nothing, as Bench's.</summary>
    private async Task UsageDatabaseExportAsync(ReplyRun reply, CancellationToken cancellationToken)
    {
        var status = new UsageStatusSink(UsageSink(reply), _info);
        var (target, refusal) = SessionFiguresExport.Plan(_files, _time);
        if (target is null)
        {
            status.Error(refusal!);
            return;
        }

        if (!await ConfirmAsync(SessionFiguresText.Question((_usageDatabaseStats ?? UsageDatabaseStats()).Sessions, target.Full), cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        UsageDatabaseSay(status, await Task.Run(() => SessionFiguresExport.Write(target, _sessions, _time), CancellationToken.None).ConfigureAwait(false));
    }

    /// <summary>The reclaim (<see cref="SessionStore.Reclaim"/>) under a spinner, off the screen's thread. No question: no session, turn or history line goes.</summary>
    private async Task UsageDatabaseReclaimAsync(ReplyRun reply)
    {
        var status = new UsageStatusSink(UsageSink(reply), _info);
        var done = await _transcript.WithSpinnerAsync(SessionFiguresText.ReclaimingLabel, () => Task.Run(_sessions.Reclaim)).ConfigureAwait(false);
        UsageDatabaseSay(status, SessionFiguresText.Reclaimed(done));
    }

    private static void UsageDatabaseSay(UsageStatusSink status, (string Line, bool Failed) said)
    {
        if (said.Failed)
        {
            status.Error(said.Line);
        }
        else
        {
            status.Notice(said.Line);
        }
    }
}

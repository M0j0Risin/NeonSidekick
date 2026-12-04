using NeonSidekick.Files;
using NeonSidekick.Sessions;
using NeonSidekick.UI;
using Spectre.Console.Rendering;

namespace NeonSidekick.App;

// ── /usage › Sessions (2026-12-04, the user's ask: the /sessions picker as a /usage tab, after Context and before Bench) ─────────────────────
// The stored conversations, one stop a row, typing filtering them (the user's pick), the cursor's session in the box under the list, and the
// Session database section after it while no filter is typed (Bench's until then). Enter closes the pane for the row page (restore, rename,
// export, purge), then the tab opens again on the same row; Del closes it for the purge's yes/no, as Bench's delete does. 📁 here (Alt+H) keeps
// to the working folder's sessions. The list and the section's figures are read once a visit and again only after a change.

internal sealed partial class ChatScreen
{
    // The visit's state: the filter typed and the here switch (both kept across the pane's close and reopen), the store's list and the
    // database's figures as read (the tab rebuilds on every filter key), the last build (its stops' sessions), and the row to come back to.
    private string _usageSessionsFilter = "";
    private bool _usageSessionsHere;
    private IReadOnlyList<SessionSummary>? _usageSessionsAll;
    private SessionDbStats? _usageSessionsStats;
    private UsageText.SessionsLayoutResult? _sessionsLayout;
    private long? _usageSessionsReturn;
    private int _usageSessionsReturnIndex = -1;

    /// <summary>The Sessions tab's per-visit state cleared, at a visit's start and end (<see cref="ShowUsagePaneAsync"/>).</summary>
    private void UsageSessionsReset(bool here = false)
    {
        _usageSessionsFilter = "";
        _usageSessionsHere = here;
        _usageSessionsAll = null;
        _usageSessionsStats = null;
        _sessionsLayout = null;
        _usageSessionsReturn = null;
        _usageSessionsReturnIndex = -1;
    }

    /// <summary>The tab as an <see cref="InfoTab"/> (2026-12-04): the list, its filter, its box, its keys and 📁 here.</summary>
    private InfoTab UsageSessionsInfoTab(ReplyRun reply) => new(UsageText.SessionsTabTitle, UsageSessionsTab)
    {
        Stops = () => _sessionsLayout?.Stops ?? [],
        StopKey = (stop, key) => UsageSessionsStopKeyAsync(stop, key, reply),
        InitialStop = UsageSessionsInitialStop,
        StopKeys = _ => UsageText.SessionsStopKeys,
        HintPart = UsageText.SessionsHereKeys,   // with no stop in view
        Button = UsageSessionsHereButton(),
        Filter = new InfoFilter(() => _usageSessionsFilter, text => _usageSessionsFilter = text,
            () => _sessionsLayout is { } layout ? MenuFilter.CaptionOrNull(_usageSessionsFilter, layout.Kept, layout.Total) : null),
        Footer = UsageSessionFooter,
    };

    /// <summary>
    /// The Sessions tab's content, its stops kept for the keys: the store's list (all, or the working folder's under 📁 here) under the filter,
    /// then the database's section while no filter hides it. Both read once a visit (<see cref="UsageSessionsChanged"/> reads them again).
    /// </summary>
    private IRenderable UsageSessionsTab()
    {
        var all = _usageSessionsAll ??= _sessions.List(0);
        string? root = _files.Root;
        var listed = _usageSessionsHere ? all.Where(s => FolderMatch.Same(s.Cwd, root)).ToList() : all;
        string filter = _usageSessionsFilter;
        var stats = filter.Length == 0 ? _usageSessionsStats ??= UsageDatabaseStats() : null;
        int width = Math.Max(1, _pane.Profile.Width);
        var layout = UsageText.SessionsLayout(listed, _sessionId, root, _usageSessionsHere, filter, _time.LocalTimeZone, stats, UsageBodyWidth(),
            r => ScreenPane.RenderLines(r, _pane, width).Count);
        _sessionsLayout = layout;
        return layout.Content;
    }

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

    /// <summary>The session a Sessions stop stands for in the build the user saw (a list row's, a biggest session's); null out of range.</summary>
    private long? UsageSessionAt(int stop) =>
        _sessionsLayout?.Targets is { } targets && stop >= 0 && stop < targets.Count ? targets[stop] : null;

    /// <summary>The box under the list (2026-12-04, the picker's footer): the cursor's session in full, a biggest one's looked up by id.</summary>
    private MenuFooter? UsageSessionFooter(int stop)
    {
        if (UsageSessionAt(stop) is not { } id)
        {
            return null;
        }

        var session = _usageSessionsAll?.FirstOrDefault(s => s.Id == id) ?? _sessions.Summary(id);
        return session is null ? null : SessionsMenu.Footer(session, session.Id == _sessionId, _time.LocalTimeZone);
    }

    /// <summary>
    /// The stop the cursor starts on: the row a page or a question left from (its own place while it still stands for that session, else that
    /// session's first row, else the place clamped, for the row that took a purged one's), else the first; used once.
    /// </summary>
    private int UsageSessionsInitialStop()
    {
        var targets = _sessionsLayout?.Targets ?? [];
        var back = _usageSessionsReturn;
        int index = _usageSessionsReturnIndex;
        _usageSessionsReturn = null;
        _usageSessionsReturnIndex = -1;
        if (targets.Count == 0)
        {
            return 0;
        }

        if (back is { } id)
        {
            if (index >= 0 && index < targets.Count && targets[index] == id)
            {
                return index;
            }

            int at = targets.ToList().IndexOf(id);
            if (at >= 0)
            {
                return at;
            }
        }

        return index >= 0 ? Math.Clamp(index, 0, targets.Count - 1) : 0;
    }

    /// <summary>
    /// A Sessions stop's key: Enter (or a double-click) closes the pane for the row page, Del (or Backspace with no filter typed) for the purge's
    /// question; under a running reply both are refused on the status line, as the picker refused them. Space does nothing there.
    /// </summary>
    private Task<InfoStopResult> UsageSessionsStopKeyAsync(int stop, InfoStopKey key, ReplyRun reply)
    {
        if (key is not (InfoStopKey.Enter or InfoStopKey.Delete) || UsageSessionAt(stop) is null)
        {
            return Task.FromResult(InfoStopResult.Ignored);
        }

        if (reply.Running)
        {
            _info.Status(MenuPane.NoticeKind.Notice, SettingsMenu.NotWhileReplyRunsNotice);
            return Task.FromResult(InfoStopResult.Ignored);
        }

        return Task.FromResult(InfoStopResult.Close);
    }

    /// <summary>
    /// The tab's 📁 here (2026-12-04, <c>/sessions here</c> on the strip): always drawn, lit while the list keeps to the working folder's
    /// sessions; Alt+H or a click switches, the filter kept and the cursor on the first row.
    /// </summary>
    private InfoButton UsageSessionsHereButton() => new(
        TextCells.Spaced(UsageText.SessionsHereButton),
        new InfoKey(null, ConsoleKey.H, ConsoleModifiers.Alt),
        () => true,
        _ =>
        {
            _usageSessionsHere = !_usageSessionsHere;
            return InfoStopResult.StayAt(0);
        })
    {
        Lit = () => _usageSessionsHere,
    };

    /// <summary>
    /// What a Sessions stop closed the pane for (2026-12-04): Del's purge after the screen's yes/no, as Bench's delete asks, or Enter's row page
    /// (<see cref="SessionsMenu.RowPageAsync"/>); every line through the visit's sink, which the reopened pane shows. The session to restore
    /// (the visit then ends), or null to open the tab again on the same row, or the one that took a purged row's place.
    /// </summary>
    private async Task<long?> UsageSessionsActAsync(int stop, InfoStopKey key, ReplyRun reply, CancellationToken cancellationToken)
    {
        var lines = UsageSink(reply);
        var status = new UsageStatusSink(lines, _info);
        long? target = UsageSessionAt(stop);
        _usageSessionsReturn = target;
        _usageSessionsReturnIndex = stop;
        if (target is not { } id)
        {
            return null;
        }

        if (_sessions.Summary(id) is not { } session)
        {
            // Purged since the list was read (another copy of the app, a retention run): said, and the list read again.
            status.Notice(UsageText.SessionGoneNotice(id));
            UsageSessionsChanged();
            return null;
        }

        if (key == InfoStopKey.Delete)
        {
            if (!await ConfirmAsync(SessionsMenu.PurgePrompt(session), cancellationToken).ConfigureAwait(false))
            {
                lines.Notice(KeptNotice);
                return null;
            }

            // The same purge as /sessions purge <id> and the row page's (SessionStore.Purge).
            if (_sessions.Purge(id))
            {
                UsageSessionPurged(id);
                status.Notice(SessionsMenu.PurgedNotice(id));
            }
            else
            {
                status.Error(SessionsMenu.PurgeFailedError(id));
            }

            UsageSessionsChanged();
            return null;
        }

        var outcome = await _sessionsMenu.RowPageAsync(session, id == _sessionId, status, cancellationToken).ConfigureAwait(false);
        if (outcome == SessionsMenu.RowOutcome.Restore)
        {
            return id;
        }

        if (outcome == SessionsMenu.RowOutcome.Changed)
        {
            UsageSessionsChanged();
        }

        return null;
    }

    /// <summary>
    /// A rename or a purge from the tab (2026-12-04): the list and the figures read again at the next build, and the session's name on the upper
    /// rule read again (the old picker's close did it, "the pane may have renamed this conversation"), on the turn's task under a reply.
    /// </summary>
    private void UsageSessionsChanged()
    {
        _usageSessionsAll = null;
        _usageSessionsStats = null;
        if (_turnRunning)
        {
            Post(RefreshSessionTitle);
        }
        else
        {
            RefreshSessionTitle();
        }
    }

    /// <summary>Whether a line opens the /usage pane on its Sessions tab (2026-12-04): a bare <c>/sessions</c> or <c>/sessions here</c>, typed as either.</summary>
    private static bool OpensSessionsTab(SlashCommand command, string args) =>
        command == SlashCommand.Session && ParseSessionArgs(args).Kind is SessionActionKind.Pane or SessionActionKind.Here;

    /// <summary>Whether a line opens the /usage pane at all (2026-12-04): on its Sessions tab, or <c>/usage</c> with a tab's word or none.</summary>
    private static bool OpensUsagePane(SlashCommand command, string args) =>
        OpensSessionsTab(command, args) || (command == SlashCommand.Usage && !UsageText.IsSysprompt(args) && UsageTab(args) is not null);

    /// <summary>A session purged from the tab or its row page: the conversation on screen forgotten when it was that one, as the picker's purge did.</summary>
    private void UsageSessionPurged(long id)
    {
        if (_sessionId == id)
        {
            ForgetSession(left: false);
        }
    }

    /// <summary>
    /// A session's restore from the tab (2026-11-29 for Bench's biggest sessions; the Sessions tab's since 2026-12-04): the visit ends and
    /// <c>/sessions &lt;id&gt;</c> runs as typed, with its own questions (the folder offer): pended to the idle line, or under a reply deferred
    /// to its end with the deferred notice, as /usage's compact jump.
    /// </summary>
    private void UsageRestoreSession(long id) => UsageRunAsTyped("/sessions " + id.ToString(System.Globalization.CultureInfo.InvariantCulture));
}

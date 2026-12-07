using NeonSidekick.Sessions;
using Spectre.Console.Rendering;

namespace NeonSidekick.App;

// ── /usage › Database (2026-12-06, the user's asks and picks: the Session database section and Models on a tab of their own, between Sessions
// and Bench) ────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────
// Read-only: the database's figures and each model across the saved sessions, both read once a visit (a purge or rename on the Sessions tab
// reads them again, UsageSessionsChanged). The section was the Sessions tab's (after its list) and Models Bench's (at its top) until then.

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
}

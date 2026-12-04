using NeonSidekick.Files;
using NeonSidekick.Sessions;
using NeonSidekick.UI;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace NeonSidekick.App;

// ── The Sessions tab (2026-12-04, the user's ask: the /sessions picker folded into /usage, after Context and before Bench) ──────────────────
// The stored conversations newest first, one stop a row, typing filtering them (the user's pick, over the find), the cursor's session
// described in the box under the list, then, with no filter typed, the Session database section (Bench's until then). Enter opens a row's
// page (restore, rename, export, purge), Del purges after a yes, 📁 here (Alt+H) keeps to the working folder's. /sessions is its shortcut.

public static partial class UsageText
{
    /// <summary>The tab's title. Pinned.</summary>
    public const string SessionsTabTitle = "Sessions";

    /// <summary>The Sessions tab's index among <c>/usage</c>' leaves: the second (2026-12-04), after Context and before Bench.</summary>
    public const int SessionsTabIndex = 1;

    /// <summary>The word <c>/usage sessions</c> takes (2026-12-04); <c>/sessions</c> is its shortcut, every form. Pinned.</summary>
    public const string SessionsWord = "sessions";

    /// <summary>The argument list's note beside <see cref="SessionsWord"/>.</summary>
    public const string SessionsWordNote = "the stored conversations and the session database";

    /// <summary>The hint's keys on a session's row (and a biggest session's). Pinned by the hint's fit test.</summary>
    public const string SessionsStopKeys = "Enter = open · Del = purge · " + SessionsHereKeys;

    /// <summary>The here button's key in the hints: the stops' and, with none in view, the tab's own part.</summary>
    public const string SessionsHereKeys = "Alt+H = here";

    /// <summary>
    /// The tab's here button (2026-12-04, <c>/sessions here</c> on the strip): lit while the list keeps to the working folder's sessions; Alt+H
    /// (never a bare letter, which the filter takes) or a click switches between them and every session.
    /// </summary>
    public const string SessionsHereButton = "📁 here";

    /// <summary>A row's Enter or Del whose session is gone since the list was read (another copy purged it). Pinned.</summary>
    public static string SessionGoneNotice(long id) => "(" + NoticeGlyphs.Session + "session " + SessionText.Id(id) + " is gone)";

    /// <summary>
    /// The Sessions tab built once (2026-12-04): its content, each stop's first line, the session each stop stands for (a row's, a biggest
    /// session's), and how many rows the filter kept of how many.
    /// </summary>
    public sealed record SessionsLayoutResult(IRenderable Content, IReadOnlyList<int> Stops, IReadOnlyList<long> Targets, int Kept, int Total);

    /// <summary>
    /// The tab (2026-12-04): <paramref name="sessions"/> (newest first, already held to the folder under <paramref name="here"/>) under
    /// <paramref name="filter"/>, each row <see cref="SessionsMenu.RowMarkup"/> (the conversation on screen marked, a session of
    /// <paramref name="root"/> marked while every folder's is listed); the empty and no-match rows dim; then, with no filter typed and
    /// <paramref name="database"/> given, a blank row and the Session database section. <paramref name="lines"/> counts the lines a renderable
    /// draws at the pane's width, as <see cref="BenchLayout"/>'s.
    /// </summary>
    public static SessionsLayoutResult SessionsLayout(IReadOnlyList<SessionSummary> sessions, long? current, string? root, bool here, string filter,
        TimeZoneInfo zone, SessionDbStats? database, int width, Func<IRenderable, int> lines)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(lines);
        var rows = new List<(IRenderable Shown, long? Session)>();
        int kept = 0;
        if (sessions.Count == 0)
        {
            rows.Add((new Text(here ? SessionText.NoneHere : SessionsMenu.EmptyNotice, Theme.DimText), null));
        }
        else
        {
            var (idWidth, turnsWidth) = SessionsMenu.Widths(sessions);
            foreach (var session in sessions.Where(s => SessionsMenu.Matches(filter, s)))
            {
                kept++;
                // Every row of the here view is this folder's: no mark on each (2026-11-22, the review's #110).
                rows.Add((new FittedMarkup(SessionsMenu.RowMarkup(session, session.Id == current, zone, idWidth, turnsWidth, !here && FolderMatch.Same(session.Cwd, root))), session.Id));
            }

            if (kept == 0)
            {
                rows.Add((new Markup(MenuFilter.NoMatchRow(filter)), null));
            }
        }

        if (filter.Length == 0 && database is not null)
        {
            rows.Add((new Text(""), null));
            rows.AddRange(DatabaseRows(database, Math.Max(1, width)).Select(r => (r.Shown, r.Session)));
        }

        var shown = rows.Select(r => (IRenderable)new Indented(r.Shown, SystemPromptSummary.BodyIndent)).ToList();
        var stops = new List<int>();
        var targets = new List<long>();
        int drawn = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i].Session is { } id)
            {
                stops.Add(drawn);
                targets.Add(id);
            }

            drawn += lines(shown[i]);
        }

        return new SessionsLayoutResult(new Rows(shown), stops, targets, kept, sessions.Count);
    }

    /// <summary>The Session database section's lines with no pane (2026-12-04, Bench's until then): its heading, then its lines.</summary>
    public static IEnumerable<string> SessionsDatabaseLines(SessionDbStats stats, int width)
    {
        ArgumentNullException.ThrowIfNull(stats);
        return DatabaseRows(stats, Math.Max(1, width)).Select(r => r.Plain);
    }
}

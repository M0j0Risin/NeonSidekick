using NeonSidekick.Files;
using NeonSidekick.Sessions;
using NeonSidekick.UI;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace NeonSidekick.App;

// ── The Sessions tab (2026-12-04, the user's ask: the /sessions picker folded into /usage, after Context and before Bench) ──────────────────
// The stored conversations newest first, one stop a row, typing filtering them (the user's pick, over the find), the cursor's session
// described in the box under the list. The Session database section followed the list, with no filter typed, until 2026-12-06 (the Database
// tab's since). Enter opens a row's page (restore, rename, export, purge), Del purges after a yes, 📁 here (Alt+H) keeps to the working
// folder's. /sessions is its shortcut.

public static partial class UsageText
{
    /// <summary>The tab's title. Pinned.</summary>
    public const string SessionsTabTitle = "Sessions";

    /// <summary>The Sessions tab's index among <c>/usage</c>' leaves: the second (2026-12-04), after Context and before Bench.</summary>
    public const int SessionsTabIndex = 1;

    /// <summary>The word <c>/usage sessions</c> takes (2026-12-04); <c>/sessions</c> is its shortcut, every form. Pinned.</summary>
    public const string SessionsWord = "sessions";

    /// <summary>The argument list's note beside <see cref="SessionsWord"/>.</summary>
    public const string SessionsWordNote = "the stored conversations";   // "… and the session database" until 2026-12-06, the Database tab's since

    /// <summary>The hint's keys on a session's row. Pinned by the hint's fit test.</summary>
    public const string SessionsStopKeys = "Enter = open · Del = purge · " + SessionsHereKeys;

    /// <summary>The here button's key in the hints: the stops' and, with none in view, the tab's own part.</summary>
    public const string SessionsHereKeys = "Alt + h here";

    /// <summary>
    /// The tab's here button (2026-12-04, <c>/sessions here</c> on the strip): lit while the list keeps to the working folder's sessions; Alt+H
    /// (never a bare letter, which the filter takes) or a click switches between them and every session.
    /// </summary>
    public const string SessionsHereButton = "📁 here";

    /// <summary>A row's Enter or Del whose session is gone since the list was read (another copy purged it). Pinned.</summary>
    public static string SessionGoneNotice(long id) => "(" + NoticeGlyphs.Session + "session " + SessionText.Id(id) + " is gone)";

    /// <summary>
    /// The Sessions tab built once (2026-12-04): its content, each stop's first line, the session each stop stands for (a row's), and how many
    /// rows the filter kept of how many.
    /// </summary>
    public sealed record SessionsLayoutResult(IRenderable Content, IReadOnlyList<int> Stops, IReadOnlyList<long> Targets, int Kept, int Total);

    /// <summary>
    /// The tab (2026-12-04): <paramref name="sessions"/> (newest first, already held to the folder under <paramref name="here"/>) under
    /// <paramref name="filter"/>, each row <see cref="SessionsMenu.RowMarkup"/> (the conversation on screen marked, a session of
    /// <paramref name="root"/> marked while every folder's is listed); the empty and no-match rows dim. The list alone since 2026-12-06 (the
    /// Session database section, after it until then, is the Database tab's). <paramref name="lines"/> counts the lines a renderable draws at
    /// the pane's width, as <see cref="BenchLayout"/>'s.
    /// </summary>
    public static SessionsLayoutResult SessionsLayout(IReadOnlyList<SessionSummary> sessions, long? current, string? root, bool here, string filter,
        TimeZoneInfo zone, Func<IRenderable, int> lines)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(lines);
        var rows = new List<(IRenderable Shown, long? Session)>();
        int kept = 0;
        if (sessions.Count == 0)
        {
            rows.Add((new Text(here ? SessionText.NoneHere : SessionsMenu.EmptyRow, Theme.DimText), null));
        }
        else
        {
            var (idWidth, turnsWidth) = SessionsMenu.Widths(sessions);
            foreach (var session in sessions.Where(s => SessionsMenu.Matches(filter, s)))
            {
                kept++;
                // Every row of the here view is this folder's: no mark on each (2026-11-22, the review's #110).
                rows.Add((new FittedMarkup(SessionsMenu.RowMarkup(session, session.Id == current, zone, idWidth, turnsWidth, !here && !string.IsNullOrWhiteSpace(session.Cwd) && !FolderMatch.Same(session.Cwd, root))), session.Id));
            }

            if (kept == 0)
            {
                rows.Add((new Markup(MenuFilter.NoMatchRow(filter)), null));
            }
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
}

using System.Globalization;
using NeonSidekick.Files;
using NeonSidekick.Sessions;
using NeonSidekick.UI;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace NeonSidekick.App;

// ── The Database tab (2026-12-06, the user's asks and picks: the Session database section, then Models, between Sessions and Bench) ────────
// The Session database section (2026-11-29, the user's ask and picks: layout C, the file and free space, how much is measured, retention and
// logging, the turns a week) is the profile's sessions.db itself: the Bench tab's, below Recent runs, until 2026-12-04; the Sessions tab's,
// after the list, until 2026-12-06. Its three biggest sessions (stops that opened or purged one) went on 2026-12-06 ("we don't need it here").
// Models (every model across the saved sessions, the one in use marked) was the Bench tab's top until then. A read-only tab: no stops.

public static partial class UsageText
{
    /// <summary>The tab's title (2026-12-06, the user's ask). Pinned.</summary>
    public const string DatabaseTabTitle = "Database";

    /// <summary>The Database tab's index among <c>/usage</c>' leaves: the third (2026-12-06), after Sessions and before Bench.</summary>
    public const int DatabaseTabIndex = 2;

    /// <summary>The word <c>/usage database</c> takes (2026-12-06). Pinned.</summary>
    public const string DatabaseWord = "database";

    /// <summary>The argument list's note beside <see cref="DatabaseWord"/>.</summary>
    public const string DatabaseWordNote = "the session database and each model's use";

    /// <summary>The section's heading (Bench's until 2026-12-04, the Sessions tab's until 2026-12-06, the Database tab's since).</summary>
    public const string SessionsDatabaseHeading = "Session database";

    /// <summary>The one dim line while the store can't be read.</summary>
    public const string BenchDatabaseUnreadable = "sessions.db can't be read now";

    /// <summary>The section's labels, dim in their own column.</summary>
    public const string DbFileLabel = "File";

    public const string DbHoldsLabel = "Holds";

    public const string DbKeptLabel = "Kept";

    public const string DbMeasuredLabel = "Measured";

    public const string DbWeeksLabel = "Turns/week";

    /// <summary>A share whose column this run hasn't got.</summary>
    public const string DbNotRecorded = "not recorded";

    private const int DbLabelCells = 10;

    private const string Sparks = "▁▂▃▄▅▆▇█";

    /// <summary>
    /// The Database tab's export button (2026-12-31, the user's ask: what the Bench tab has): on the strip while any session is saved;
    /// <see cref="DatabaseExportKey"/> or a click asks, then writes the figures to a spreadsheet (<see cref="SessionFiguresExport"/>). Bench's own words and key.
    /// </summary>
    public const string DatabaseExportButton = BenchExportButton;

    public const char DatabaseExportKey = BenchExportKey;

    /// <summary>The reclaim button (2026-12-31, the user's ask), right of the export's, while at least <see cref="ReclaimMinBytes"/> is reclaimable. Pinned.</summary>
    public const string DatabaseReclaimButton = "🧹 reclaim";

    public const char DatabaseReclaimKey = 'r';

    /// <summary>The least reclaimable space the button is drawn for: a turn always leaves a little.</summary>
    public const long ReclaimMinBytes = 1_000_000;

    /// <summary>What the tab adds to its hint for the buttons drawn; null for none.</summary>
    public static string? DatabaseHint(bool export, bool reclaim) => (export, reclaim) switch
    {
        (true, true) => "Alt + e export · r reclaim",
        (true, false) => "Alt + e export",
        (false, true) => "Alt + r reclaim",
        _ => null,
    };

    /// <summary>The File line's value: <c>48.2 MB + WAL 1.1 MB · 6.3 MB reclaimable</c>, the WAL and the free pages left out at 0.</summary>
    public static string DbFileValue(SessionDbStats stats)
    {
        ArgumentNullException.ThrowIfNull(stats);
        return FileText.Size(stats.FileBytes)
            + (stats.WalBytes > 0 ? " + WAL " + FileText.Size(stats.WalBytes) : "")
            + (stats.FreeBytes > 0 ? Sep + FileText.Size(stats.FreeBytes) + " reclaimable" : "");
    }

    /// <summary>The Holds line's value: <c>412 sessions · 3906 turns · 2026-08-14 → 2026-11-29</c>, no dates with no session.</summary>
    public static string DbHoldsValue(SessionDbStats stats)
    {
        ArgumentNullException.ThrowIfNull(stats);
        string value = SessionText.Sessions(stats.Sessions) + Sep + SessionText.Turns(stats.Turns);
        return stats.Oldest is { } oldest && stats.Newest is { } newest
            ? value + Sep + TimeZoneInfo.ConvertTime(oldest, stats.Zone).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " → " + TimeZoneInfo.ConvertTime(newest, stats.Zone).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : value;
    }

    /// <summary>
    /// The Kept line's value: <c>logging on · forever</c>, or with a retention <c>logging on · 30 days: 41 sessions go at the next start</c>
    /// (the purge runs where the store is bound, at the start and after a profile switch).
    /// </summary>
    public static string DbKeptValue(bool logging, int retentionDays, int due) =>
        (logging ? "logging on" : "logging off") + Sep + (retentionDays <= 0
            ? "forever"
            : Plural(retentionDays, "day", "days") + ": " + (due == 0 ? "none go" : Plural(due, "session goes", "sessions go")) + " at the next start");

    /// <summary>The Measured line's value: <c>model 90% · timing 36% · context 36% of turns</c>, a missing column's figure <see cref="DbNotRecorded"/>.</summary>
    public static string DbMeasuredValue(SessionDbStats stats)
    {
        ArgumentNullException.ThrowIfNull(stats);
        string Share(int? count) => count is { } n
            ? Math.Round(100.0 * n / Math.Max(1, stats.Turns), MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture) + "%"
            : DbNotRecorded;
        return "model " + Share(stats.WithModel) + Sep + "timing " + Share(stats.Timed) + Sep + "context " + Share(stats.WithContext) + " of turns";
    }

    /// <summary>
    /// The Turns/week line's value as (plain, markup): the bars, a zero week a dim <c>▁</c>, then <c>(Aug → Nov, peak 412)</c>; at most
    /// <paramref name="room"/> cells of bars (the newest weeks kept). Null with under two weeks of turns.
    /// </summary>
    public static (string Plain, string Markup)? DbWeeksValue(SessionDbStats stats, int room)
    {
        ArgumentNullException.ThrowIfNull(stats);
        var weeks = stats.Weeks;
        int first = -1;
        for (int i = 0; i < weeks.Count; i++)
        {
            if (weeks[i] > 0)
            {
                first = i;
                break;
            }
        }

        if (first < 0 || weeks.Count - first < 2)
        {
            return null;
        }

        int shown = Math.Max(2, Math.Min(weeks.Count, room));
        var last = weeks.Skip(weeks.Count - shown).ToList();
        int peak = Math.Max(1, last.Max());
        var plain = new System.Text.StringBuilder();
        var markup = new System.Text.StringBuilder();
        foreach (int count in last)
        {
            char bar = count == 0 ? Sparks[0] : Sparks[Math.Clamp((int)Math.Ceiling(count * (double)Sparks.Length / peak) - 1, 0, Sparks.Length - 1)];
            plain.Append(bar);
            markup.Append(count == 0 ? "[" + Theme.DimText.ToMarkup() + "]" + bar + "[/]" : bar.ToString());
        }

        var today = stats.Today;
        string Month(int back) => today.AddDays(-7 * back).ToString("MMM", CultureInfo.InvariantCulture);
        string tail = "   (" + Month(shown - 1) + " → " + Month(0) + ", peak " + last.Max().ToString(CultureInfo.InvariantCulture) + ")";
        return (plain + tail, markup + "[" + Theme.DimText.ToMarkup() + "]" + Markup.Escape(tail) + "[/]");
    }

    /// <summary>A row of the tab (2026-12-04, a Bench row until then): its plain text and what the pane draws.</summary>
    private sealed record DatabaseRow(string Plain, IRenderable Shown);

    /// <summary>
    /// The Database tab (2026-12-06, the user's ask): the Session database section, a blank row, then Models (every model across the saved
    /// sessions, the one in use marked), each row indented as Bench's and Sessions' are. No stops: the info pane's own keys scroll and find.
    /// </summary>
    public static IRenderable DatabaseTab(SessionDbStats stats, ModelsFacts models, int width) =>
        new Rows(DatabaseTabRows(stats, models, Math.Max(1, width)).Select(r => TabRow(r.Shown)));

    /// <summary>A row of the Database or Bench tab in the pane's margin, a section's rule from the edge as everywhere else (2026-12-20).</summary>
    private static IRenderable TabRow(IRenderable row) => row is SectionRule ? row : new Indented(row, SystemPromptSummary.BodyIndent);

    /// <summary>The tab's lines with no pane (2026-12-06; the Session database section the Sessions tab's, Models Bench's, until then).</summary>
    public static IEnumerable<string> DatabaseLines(SessionDbStats stats, ModelsFacts models, int width) =>
        DatabaseTabRows(stats, models, Math.Max(1, width)).Select(r => r.Plain);

    private static IEnumerable<DatabaseRow> DatabaseTabRows(SessionDbStats stats, ModelsFacts models, int width)
    {
        ArgumentNullException.ThrowIfNull(stats);
        ArgumentNullException.ThrowIfNull(models);
        foreach (var row in DatabaseRows(stats, width))
        {
            yield return row;
        }

        yield return new DatabaseRow("", new Text(""));
        yield return new DatabaseRow(SectionRule.Lead + " " + ModelsHeading, new SectionRule(SectionRule.Markup(ModelsHeading)));
        foreach (var row in ModelsRows(models.Stats, models.Logging, width, models.IsPrivate, models.Current))
        {
            yield return new DatabaseRow(row.Text, ModelsRowShown(row));
        }
    }

    /// <summary>The section's rows (2026-11-29): the heading, then its lines.</summary>
    private static IEnumerable<DatabaseRow> DatabaseRows(SessionDbStats stats, int width)
    {
        yield return new DatabaseRow(SectionRule.Lead + " " + SessionsDatabaseHeading, new SectionRule(SectionRule.Markup(SessionsDatabaseHeading)));
        if (stats.IsUnreadable)
        {
            yield return new DatabaseRow(BenchDatabaseUnreadable, new Text(BenchDatabaseUnreadable, Theme.DimText));
            yield break;
        }

        string gap = new(' ', BenchGap);
        int room = Math.Max(1, width - DbLabelCells - BenchGap);
        static string Label(string label) => label + new string(' ', Math.Max(0, DbLabelCells - TextCells.Width(label)));
        DatabaseRow Line(string label, string plainValue, string markupValue)
        {
            string plain = (Label(label) + gap + plainValue).TrimEnd();
            return new DatabaseRow(plain, new FittedMarkup("[" + Theme.DimText.ToMarkup() + "]" + Markup.Escape(Label(label)) + "[/]" + gap + markupValue));
        }

        DatabaseRow Plain(string label, string value) => Line(label, value, Markup.Escape(value));

        yield return Plain(DbFileLabel, DbFileValue(stats));
        yield return Plain(DbHoldsLabel, DbHoldsValue(stats));
        yield return Plain(DbKeptLabel, DbKeptValue(stats.Logging, stats.RetentionDays, stats.RetentionDue));
        if (stats.Turns > 0)
        {
            yield return Plain(DbMeasuredLabel, DbMeasuredValue(stats));
            if (DbWeeksValue(stats, room - 24) is { } weeks)
            {
                yield return new DatabaseRow("", new Text(""));
                yield return Line(DbWeeksLabel, weeks.Plain, weeks.Markup);
            }
        }
    }
}

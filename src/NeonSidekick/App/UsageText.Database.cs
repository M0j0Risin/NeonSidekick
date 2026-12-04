using System.Globalization;
using NeonSidekick.Files;
using NeonSidekick.Sessions;
using NeonSidekick.UI;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace NeonSidekick.App;

// ── The Session database section (2026-11-29, the user's ask and picks: layout C, the file and free space, how much is measured, retention
// and logging, the turns a week and the biggest sessions) ───────────────────────────────────────────────────────────────────────────────
// The profile's sessions.db itself. The Bench tab's, below Recent runs, until 2026-12-04 (the user's ask); since then the Sessions tab's, after
// the list, while no filter is typed (UsageText.Sessions.cs). The biggest sessions are stops, as a list row is: Enter opens one, Del purges it.

public static partial class UsageText
{
    /// <summary>The section's heading (Bench's until 2026-12-04, the Sessions tab's since).</summary>
    public const string SessionsDatabaseHeading = "Session database";

    /// <summary>The one dim line while the store can't be read.</summary>
    public const string BenchDatabaseUnreadable = "sessions.db can't be read now";

    /// <summary>The section's labels, dim in their own column.</summary>
    public const string DbFileLabel = "File";

    public const string DbHoldsLabel = "Holds";

    public const string DbKeptLabel = "Kept";

    public const string DbMeasuredLabel = "Measured";

    public const string DbWeeksLabel = "Turns/week";

    public const string DbBiggestLabel = "Biggest";

    /// <summary>A share whose column this run hasn't got.</summary>
    public const string DbNotRecorded = "not recorded";

    private const int DbLabelCells = 10;

    private const string Sparks = "▁▂▃▄▅▆▇█";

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

    /// <summary>
    /// The Biggest rows as (plain, markup), one a session: <c>#id</c> right-aligned to the widest, the title cut in the middle, the size, the
    /// turns and the last update; narrow, the date goes first, then the turns.
    /// </summary>
    public static IReadOnlyList<(string Plain, string Markup)> DbBiggestRows(IReadOnlyList<BigSession> biggest, int room, TimeZoneInfo? zone = null)
    {
        zone ??= TimeZoneInfo.Local;   // the figures' zone (2026-12-03, the review's #26), as the weeks read them
        ArgumentNullException.ThrowIfNull(biggest);
        if (biggest.Count == 0)
        {
            return [];
        }

        var ids = biggest.Select(b => SessionText.Id(b.Id)).ToList();
        var sizes = biggest.Select(b => FileText.Size(b.Bytes)).ToList();
        var turns = biggest.Select(b => SessionText.Turns(b.Turns)).ToList();
        var dates = biggest.Select(b => TimeZoneInfo.ConvertTime(b.Updated, zone).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToList();
        int idW = ids.Max(TextCells.Width), sizeW = sizes.Max(TextCells.Width), turnsW = turns.Max(TextCells.Width), dateW = 10;
        bool showTurns = true, showDate = true;
        int TitleRoom() => room - idW - BenchGap - BenchGap - sizeW - (showTurns ? BenchGap + turnsW : 0) - (showDate ? BenchGap + dateW : 0);
        if (TitleRoom() < ModelsModelMin)
        {
            showDate = false;
        }

        if (TitleRoom() < ModelsModelMin)
        {
            showTurns = false;
        }

        int titleW = Math.Max(1, Math.Min(biggest.Max(b => TextCells.Width(b.Title)), TitleRoom()));
        static string Pad(string text, int cells) => text + new string(' ', Math.Max(0, cells - TextCells.Width(text)));
        static string Right(string text, int cells) => new string(' ', Math.Max(0, cells - TextCells.Width(text))) + text;
        string gap = new(' ', BenchGap);
        var rows = new List<(string, string)>();
        for (int i = 0; i < biggest.Count; i++)
        {
            string id = Right(ids[i], idW);
            string title = Pad(CutMiddle(biggest[i].Title, titleW), titleW);
            string rest = gap + Right(sizes[i], sizeW) + (showTurns ? gap + Right(turns[i], turnsW) : "") + (showDate ? gap + dates[i] : "");
            string plain = (id + gap + title + rest).TrimEnd();
            rows.Add((plain, "[" + Theme.DimText.ToMarkup() + "]" + Markup.Escape(id) + "[/]" + gap + Markup.Escape(title) + Markup.Escape(rest.TrimEnd())));
        }

        return rows;
    }

    /// <summary>A row of the section (2026-12-04, a Bench row until then): its plain text, what the pane draws, and the session it stands for (a biggest session's).</summary>
    private sealed record DatabaseRow(string Plain, IRenderable Shown, long? Session = null);

    /// <summary>The section's rows (2026-11-29): the heading, then its lines; a biggest session's row a stop.</summary>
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
        DatabaseRow Line(string label, string plainValue, string markupValue, long? session = null)
        {
            string plain = (Label(label) + gap + plainValue).TrimEnd();
            return new DatabaseRow(plain, new FittedMarkup("[" + Theme.DimText.ToMarkup() + "]" + Markup.Escape(Label(label)) + "[/]" + gap + markupValue), session);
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

        if (stats.Sessions > 0 && stats.Biggest.Count > 0)
        {
            yield return new DatabaseRow("", new Text(""));
            var rows = DbBiggestRows(stats.Biggest, room, stats.Zone);
            for (int i = 0; i < rows.Count; i++)
            {
                yield return Line(i == 0 ? DbBiggestLabel : "", rows[i].Plain, rows[i].Markup, stats.Biggest[i].Id);
            }
        }
    }
}

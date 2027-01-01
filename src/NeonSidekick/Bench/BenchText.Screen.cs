using System.Globalization;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.Bench;

/// <summary>
/// The screen's own forms of a <c>/bench</c> run (2026-11-29, the user's asks and picks): the heading (Item #20, the banner's twin), a line
/// per group in the run, the result lines in aligned columns with their marks in the Bench grid's colors (Item #22), the table's tree
/// glyphs and the pointer under it (Item #21), and the run's whole figures (Item #23). Each line is a width factory (<see cref="WidthMarkup"/>),
/// its colors taken when it is made, so a resize lays it out again in the colors it was drawn with. The page and headless keep the plain forms.
/// </summary>
public static partial class BenchText
{
    // ── The heading (Item #20) ─────────────────────────────────────────────

    /// <summary>The heading's title, the banner's spacing and margin (2026-11-29, the user's pick of three mocks: the banner's twin). Pinned.</summary>
    public const string HeadingTitle = "  B E N C H";


    /// <summary>The glyph before the page's plain heading notice.</summary>
    public const string HeadingGlyph = "🧪";

    /// <summary>
    /// <c>9 tests · window 102,656</c>, or <c>window unknown</c>: the heading's right part; on the embedded server its KV cache precision
    /// (<paramref name="kvCache"/>) before the window it sizes, <c>9 tests · 8-bit · window 213,760</c> (2026-12-04, the user's ask).
    /// </summary>
    public static string HeadingRight(int count, int? window, string? kvCache = null) =>
        string.Create(CultureInfo.InvariantCulture, $"{count} {(count == 1 ? "test" : "tests")}") + LevelSeparator
        + (kvCache is { Length: > 0 } ? kvCache + LevelSeparator : "")
        + (window is { } w ? string.Create(CultureInfo.InvariantCulture, $"window {w:N0}") : "window unknown");

    /// <summary>The fewest cells the model keeps before the heading's right part gives way (2026-12-04): the banner's path minimum.</summary>
    public static int HeadingModelMinCells => App.SidekickApp.BannerPathMinCells;

    /// <summary>
    /// The heading's title line for any width, laid out as the banner's (<c>SidekickApp.BannerTitleAt</c>): <see cref="HeadingTitle"/> in the
    /// gradient, the model and level dim, and at the right edge, dim, <see cref="HeadingRight"/>. Narrow, the model is cut in the middle first, so
    /// a long name never pushes the right part out (2026-12-04, the user's ask: as the status bar shrinks the model's name; the right part
    /// dropped first until then), down to <see cref="HeadingModelMinCells"/>; narrower still the right part drops, then the model is cut
    /// again. Pure; the colors are taken now.
    /// </summary>
    public static Func<int, string> HeadingAt(string model, string? level, int count, int? window, string? kvCache = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        // The layout shared with /shell's headings since 2026-12-01 (TranscriptHeadings.At); the level rides the left part, never cut away.
        string right = HeadingRight(count, window, kvCache);
        string tail = level is null ? "" : LevelSeparator + level;
        var kept = TranscriptHeadings.At(HeadingTitle, model, right, tail, keepRight: true);
        var dropped = TranscriptHeadings.At(HeadingTitle, model, right, tail);
        int fixedCells = TextCells.Width(HeadingTitle) + 2 * TranscriptHeadings.Gap + TextCells.Width(tail) + TextCells.Width(right);
        return width => width - fixedCells >= Math.Min(HeadingModelMinCells, TextCells.Width(model)) ? kept(width) : dropped(width);
    }

    /// <summary>The page's heading notice: <c>🧪 Bench · qwen · low · 9 tests · window 102,656</c> (<c>· 8-bit</c> before the window on the embedded server).</summary>
    public static string HeadingPlain(string model, string? level, int count, int? window, string? kvCache = null) =>
        HeadingGlyph + " Bench" + LevelSeparator + model + (level is null ? "" : LevelSeparator + level) + LevelSeparator + HeadingRight(count, window, kvCache);

    /// <summary>One group of the run under the heading: its name, its tests' ids joined, and a sized group's prompt size.</summary>
    public sealed record GroupLine(string Group, string Tests, string? Size);

    /// <summary>The Window Capacity line's size when the window is unknown. Pinned.</summary>
    public const string SaturationSkippedSize = "skipped: window unknown";

    /// <summary>After a long prompt's size when the window is unknown. Pinned.</summary>
    public const string WindowUnknownNote = "(window unknown)";

    /// <summary>
    /// The run's groups in the run's order, a line each (2026-11-29, round 10: the user's pick, a line per group, the sizes in a column):
    /// <c>Long Context · needle · multihop · ~51.6k each</c> (<c>each</c> with two or more), <c>Window Capacity · saturation · ~101.6k</c>;
    /// with no window <c>~X each (window unknown)</c> and <see cref="SaturationSkippedSize"/>, <see cref="ContextLine"/>'s facts. Pure.
    /// </summary>
    public static IReadOnlyList<GroupLine> GroupLines(BenchContext context, IReadOnlyList<BenchTest> tests)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(tests);
        var lines = new List<GroupLine>();
        foreach (var group in tests.GroupBy(t => t.Category))
        {
            var ids = group.Select(t => t.Id).ToList();
            string? size = group.Key switch
            {
                BenchCategory.LongContext => "~" + Thousands(ContextBudget.PromptEstimate(context.HaystackUnits)) + (ids.Count > 1 ? " each" : "")
                    + (context.ContextWindowTokens is null ? " " + WindowUnknownNote : ""),
                BenchCategory.WindowCapacity => context.ContextWindowTokens is null
                    ? SaturationSkippedSize
                    : "~" + Thousands(ContextBudget.SaturationPromptEstimate(context.SaturationUnits, context.TokensPerUnit)),
                _ => null,
            };
            lines.Add(new GroupLine(GroupName(group.Key), string.Join(LevelSeparator, ids), size));
        }

        return lines;
    }

    /// <summary>The page's plain form of a group line: <c>Long Context: needle · multihop · ~51.6k each</c>.</summary>
    public static string GroupLinePlain(GroupLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return line.Group + ": " + line.Tests + (line.Size is null ? "" : LevelSeparator + line.Size);
    }

    /// <summary>The margin every heading, group and result line starts at (the title's two cells).</summary>
    public const string Margin = "  ";

    /// <summary>The cells between the group lines' columns and the result lines'.</summary>
    public const int ColumnGap = 2;

    /// <summary>
    /// <paramref name="lines"/>[<paramref name="index"/>] for any width: the group's name in the secondary accent padded to the widest, the
    /// ids dim padded to the widest when any line has a size, then the size dim. Too long for the width, the size drops first, then the ids
    /// are cut with an ellipsis. Pure; the colors are taken now.
    /// </summary>
    public static Func<int, string> GroupLineAt(IReadOnlyList<GroupLine> lines, int index)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var line = lines[index];
        int groupWidth = lines.Max(l => TextCells.Width(l.Group));
        bool sized = lines.Any(l => l.Size is not null);
        int testsWidth = lines.Max(l => TextCells.Width(l.Tests));
        var accent = Theme.AccentSecondary;
        var dim = Theme.DimText;
        string gap = new(' ', ColumnGap);
        return width =>
        {
            string head = Margin + Theme.StyleMarkup(accent, Pad(line.Group, groupWidth)) + gap;
            int room = width - TextCells.Width(Margin) - groupWidth - ColumnGap;
            if (line.Size is { } size && testsWidth + ColumnGap + TextCells.Width(size) <= room)
            {
                return head + Theme.StyleMarkup(dim, Pad(line.Tests, testsWidth) + gap + size);
            }

            return head + Theme.StyleMarkup(dim, ScreenPane.Fit(line.Tests, Math.Max(1, room)));
        };
    }

    private static string Pad(string text, int cells) => text + new string(' ', Math.Max(0, cells - TextCells.Width(text)));

    // ── The result lines (Item #22) ────────────────────────────────────────

    /// <summary>
    /// A verdict's mark's style, the Bench grid's colors (2026-11-29, the user's ask): pass <see cref="Theme.GoodText"/>, fail and error
    /// <see cref="Theme.WarnText"/>, skipped dim. One helper for the grid, the result lines and the table's Verdict column, so they can't drift.
    /// </summary>
    public static Style MarkStyle(BenchVerdict verdict) => verdict switch
    {
        BenchVerdict.Pass => Theme.GoodText,
        BenchVerdict.Fail or BenchVerdict.Error => Theme.WarnText,
        _ => Theme.DimText,
    };

    /// <summary>
    /// The run table's Verdict column (2026-11-29, the user's ask and pick): a cell's first glyph, when it is a verdict's mark, in
    /// <see cref="MarkStyle"/>; null otherwise, so the test names' tree glyphs and every other cell draw as before.
    /// </summary>
    public static Style? CellMark(string glyph) => glyph switch
    {
        "✓" => MarkStyle(BenchVerdict.Pass),
        "✗" => MarkStyle(BenchVerdict.Fail),
        "!" => MarkStyle(BenchVerdict.Error),
        "–" => MarkStyle(BenchVerdict.Skipped),
        _ => (Style?)null,
    };

    /// <summary>The widest id among <paramref name="tests"/>: the result lines' id column, known at the run's start so lines landing one by one line up.</summary>
    public static int IdCells(IReadOnlyList<BenchTest> tests)
    {
        ArgumentNullException.ThrowIfNull(tests);
        return tests.Count == 0 ? 0 : tests.Max(t => TextCells.Width(t.Id));
    }

    /// <summary>The column a result's reason starts at: the margin, the mark and its space, the id column and the gap.</summary>
    public static int ReasonColumn(int idCells) => TextCells.Width(Margin) + 2 + idCells + ColumnGap;

    /// <summary>
    /// A finished test's line for any width (2026-11-29, the user's pick: aligned columns): the margin, the mark in <see cref="MarkStyle"/>,
    /// the id padded to <paramref name="idCells"/> in body text, then the reason dim from <see cref="ReasonColumn"/>, wrapped with its
    /// continuation lines under the reason's column. No notice glyph. <see cref="ResultLine"/> stays the page's and headless's form. Pure.
    /// </summary>
    public static Func<int, string> ResultMarkupAt(BenchResult result, int idCells)
    {
        ArgumentNullException.ThrowIfNull(result);
        var mark = MarkStyle(result.Verdict);
        var body = Theme.Body;
        var dim = Theme.DimText;
        int column = ReasonColumn(idCells);
        string head = Margin + Theme.StyleMarkup(mark, Mark(result.Verdict)) + " " + Theme.StyleMarkup(body, Pad(result.Test, idCells)) + new string(' ', ColumnGap);
        return width =>
        {
            var wrapped = TextCells.WrapWords(result.Reason, Math.Max(10, width - column));
            var text = new System.Text.StringBuilder(head).Append(Theme.StyleMarkup(dim, wrapped[0]));
            foreach (string more in wrapped.Skip(1))
            {
                text.Append('\n').Append(' ', column).Append(Theme.StyleMarkup(dim, more));
            }

            return text.ToString();
        };
    }

    /// <summary>A fail's answer under its reason's column, dim, cut to one line (<see cref="AnswerLine"/>'s text); null when there is none.</summary>
    public static Func<int, string>? AnswerMarkupAt(BenchResult result, int idCells)
    {
        if (AnswerLine(result) is not { } answer)
        {
            return null;
        }

        var dim = Theme.DimText;
        int column = ReasonColumn(idCells);
        string text = answer.TrimStart();
        return width => new string(' ', column) + Theme.StyleMarkup(dim, ScreenPane.Fit(text, Math.Max(1, width - column)));
    }

    // ── The table's tree and the pointer under it (Item #21) ───────────────

    /// <summary>A test's row under its group, another following (2026-11-29, the user's pick: the tests hang under their group). Pinned.</summary>
    public const string TreeMid = "├ ";

    /// <summary>The last test of its group.</summary>
    public const string TreeLast = "└ ";

    /// <summary>Under a saved run's facts: where to read the runs again (2026-11-29, the user's wording). Pinned.</summary>
    public const string SeeResults = "review · /usage bench";

    /// <summary>Above the run's recent-runs grid (Item #24). Pinned.</summary>
    public const string RecentRunsHeading = "Recent runs";

    // ── The run's whole figures (Item #23) ─────────────────────────────────

    /// <summary>The run facts' input row: the prompt tokens and the long tests' prompt speed. Pinned.</summary>
    public const string InputLabel = "Input";

    /// <summary>The run facts' output row: the output tokens, the thinking and the decode speed. Pinned.</summary>
    public const string OutputLabel = "Output";

    /// <summary>What a speed change under 1% either way says. Pinned.</summary>
    public const string SpeedSame = "same";

    /// <summary>Before the speed change on the Last run row. Pinned.</summary>
    public const string SpeedWord = "speed";

    // A test timed for the decode speed: its output and its rate both reported.
    private static bool Timed(BenchResult r) => r.CompletionTokens is > 0 && r.TokensPerSecond is > 0;

    /// <summary>
    /// The decode speed of <paramref name="results"/> as a whole: their output over their decode time (each one's output over its rate),
    /// so a long answer weighs as it should; null with none timed.
    /// </summary>
    public static double? OutputSpeed(IEnumerable<BenchResult> results)
    {
        ArgumentNullException.ThrowIfNull(results);
        long tokens = 0;
        double seconds = 0;
        foreach (var r in results.Where(Timed))
        {
            tokens += r.CompletionTokens!.Value;
            seconds += r.CompletionTokens.Value / r.TokensPerSecond!.Value;
        }

        return seconds > 0 ? tokens / seconds : null;
    }

    /// <summary>The slowest and fastest test's own decode rate, <c>(108–179)</c>; null with fewer than two timed.</summary>
    public static string? SpeedRange(BenchRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var rates = run.Results.Where(Timed).Select(r => r.TokensPerSecond!.Value).ToList();
        return rates.Count < 2 ? null : "(" + Whole(rates.Min()) + "–" + Whole(rates.Max()) + ")";
    }

    // The long tests' prompt speeds: their prompt tokens over their wall time less their decode time, a positive remainder only. Over any
    // results since 2026-12-06 (the Bench grid's row reads its own latest results, Item #28).
    private static List<(long Tokens, double Seconds)> PromptRates(IEnumerable<BenchResult> results)
    {
        var rates = new List<(long, double)>();
        foreach (var r in results)
        {
            if (BenchCatalog.Find(r.Test) is not { SizedToWindow: true } || r.PromptTokens is not > 0 || r.Seconds <= 0)
            {
                continue;
            }

            double decode = Timed(r) ? r.CompletionTokens!.Value / r.TokensPerSecond!.Value : 0;
            double left = r.Seconds - decode;
            if (left > 0)
            {
                rates.Add((r.PromptTokens.Value, left));
            }
        }

        return rates;
    }

    /// <summary>
    /// The long tests' prompt speed pooled (Long Context and Window Capacity): their prompt tokens over their wall time less decode time. An
    /// estimate (the first token's wait, the network and a busy server fall in it), so the row writes it with <c>~</c>; null with none.
    /// </summary>
    public static double? PromptSpeed(BenchRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return PromptSpeed(run.Results);
    }

    /// <summary><see cref="PromptSpeed(BenchRun)"/> over any results (2026-12-06, the grid's row: the latest result per test it shows).</summary>
    public static double? PromptSpeed(IEnumerable<BenchResult> results)
    {
        ArgumentNullException.ThrowIfNull(results);
        var rates = PromptRates(results);
        double seconds = rates.Sum(r => r.Seconds);
        return rates.Count == 0 || seconds <= 0 ? null : rates.Sum(r => r.Tokens) / seconds;
    }

    /// <summary>A figure the results hold none of, in the grid and on Recent runs (2026-12-06), dim in the grid. Pinned.</summary>
    public const string NoFigure = "—";

    /// <summary>
    /// The Bench grid's <c>in</c> and <c>out</c> cells (2026-12-06, the user's asks: the speeds a run reports, instead of the last run's date):
    /// the prompt speed (<see cref="PromptSpeed(IEnumerable{BenchResult})"/>) and the decode speed (<see cref="OutputSpeed"/>) both compact
    /// (2026-12-11, the user's ask: one format, so a decode speed past 1,000 reads <c>1.2k</c> as a prompt speed does), as
    /// bare figures (no <c>tok/s</c>, no <c>~</c>: one column of figures, where <see cref="InputValue"/>'s stands alone and keeps its <c>~</c>);
    /// null for a figure the results hold none of. Over the results given: a grid row passes each test's latest result, the ones its marks
    /// read (2026-12-07, review #48), and a Recent runs line its own run's (<see cref="RunFigures"/>).
    /// </summary>
    public static (string? In, string? Out) GridSpeeds(IEnumerable<BenchResult> results)
    {
        ArgumentNullException.ThrowIfNull(results);
        var list = results as IReadOnlyCollection<BenchResult> ?? results.ToList();
        return (PromptSpeed(list) is { } prompt ? Compact(prompt) : null, OutputSpeed(list) is { } decode ? Compact(decode) : null);
    }

    /// <summary>
    /// A Recent runs line's last four cells' figures (2026-12-06, the user's ask and pick): the run's prompt speed compact, its prompt tokens compact, its
    /// decode speed compact (2026-12-11) and its completion tokens compact, as the Input and Output rows count them; <see cref="NoFigure"/> for each missing.
    /// The line draws each side's tokens first (2027-01-01).
    /// </summary>
    public static (string In, string InTokens, string Out, string OutTokens) RunFigures(BenchRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var (input, output) = GridSpeeds(run.Results);
        return (input ?? NoFigure,
            run.Results.Any(r => r.PromptTokens is not null) ? App.UsageText.CompactNumber(run.Results.Sum(r => r.PromptTokens ?? 0)) : NoFigure,
            output ?? NoFigure,
            run.Results.Any(r => r.CompletionTokens is not null) ? App.UsageText.CompactNumber(run.Results.Sum(r => r.CompletionTokens ?? 0)) : NoFigure);
    }

    /// <summary>The slowest and fastest long test's prompt speed, <c>(2.1k–2.8k)</c>; null with fewer than two.</summary>
    public static string? PromptSpeedRange(BenchRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var rates = PromptRates(run.Results).Select(r => r.Tokens / r.Seconds).ToList();
        return rates.Count < 2 ? null : "(" + Compact(rates.Min()) + "–" + Compact(rates.Max()) + ")";
    }

    /// <summary>
    /// The Input row (2026-11-29, round 10: the user split the figures by direction): <c>215,520 tokens · ~2.4k tok/s (2.1k–2.8k)</c>; a
    /// part with no figures left out; null with neither.
    /// </summary>
    public static string? InputValue(BenchRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var parts = new List<string>(2);
        if (run.Results.Any(r => r.PromptTokens is not null))
        {
            parts.Add(Tokens(run.Results.Sum(r => r.PromptTokens ?? 0)));
        }

        if (PromptSpeed(run) is { } speed)
        {
            parts.Add("~" + Compact(speed) + " tok/s" + (PromptSpeedRange(run) is { } range ? " " + range : ""));
        }

        return parts.Count == 0 ? null : string.Join(LevelSeparator, parts);
    }

    /// <summary>
    /// The Output row: <c>3,252 tokens (thinking ~410) · 149 tok/s (108–179)</c> — the thinking with <c>~</c> when any count is the app's
    /// estimate, the speed weighed by decode time (<see cref="OutputSpeed"/>); a part with no figures left out; null with neither.
    /// </summary>
    public static string? OutputValue(BenchRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var parts = new List<string>(2);
        if (run.Results.Any(r => r.CompletionTokens is not null))
        {
            string tokens = Tokens(run.Results.Sum(r => r.CompletionTokens ?? 0));
            long thinking = run.Results.Sum(r => r.ReasoningTokens ?? 0);
            if (thinking > 0)
            {
                bool estimated = run.Results.Any(r => r.ReasoningTokens is > 0 && r.ReasoningEstimated);
                tokens += " (thinking " + (estimated ? "~" : "") + thinking.ToString("N0", CultureInfo.InvariantCulture) + ")";
            }

            parts.Add(tokens);
        }

        if (OutputSpeed(run.Results) is { } speed)
        {
            parts.Add(Whole(speed) + " tok/s" + (SpeedRange(run) is { } range ? " " + range : ""));
        }

        return parts.Count == 0 ? null : string.Join(LevelSeparator, parts);
    }

    /// <summary>
    /// The decode speed against <paramref name="previous"/> over only the tests both runs timed: <c>+3%</c>, <c>−5%</c>, or
    /// <see cref="SpeedSame"/> under 1% either way; null when they share no timed test.
    /// </summary>
    public static string? SpeedChange(BenchRun previous, BenchRun run)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(run);
        var before = previous.Results.Where(Timed).GroupBy(r => r.Test, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Last(), StringComparer.OrdinalIgnoreCase);
        var now = run.Results.Where(Timed).GroupBy(r => r.Test, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.Last()).Where(r => before.ContainsKey(r.Test)).ToList();
        if (now.Count == 0 || OutputSpeed(now) is not { } after || OutputSpeed(now.Select(r => before[r.Test])) is not { } was || was <= 0)
        {
            return null;
        }

        double change = (after / was - 1) * 100;
        if (Math.Abs(change) < 1)
        {
            return SpeedSame;
        }

        int whole = (int)Math.Round(Math.Abs(change));
        return (change > 0 ? "+" : "−") + whole.ToString(CultureInfo.InvariantCulture) + "%";
    }

    private static string Tokens(long tokens) => tokens.ToString("N0", CultureInfo.InvariantCulture) + " tokens";

    private static string Whole(double rate) => Math.Round(rate).ToString("0", CultureInfo.InvariantCulture);

    private static string Compact(double rate) => App.UsageText.CompactNumber((long)Math.Round(rate));
}

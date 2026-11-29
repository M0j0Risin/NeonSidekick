using System.Globalization;
using NeonSidekick.Bench;
using NeonSidekick.Sessions;
using NeonSidekick.UI;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace NeonSidekick.App;

// ── The Bench tab (2026-11-27, the user's idea: the Models tab named "Bench", with the /bench results) ─────────────────────────────────────
// One tab answers how each model does in use and on the tests: In use (the Models table as it was), Tests (a grid, one row per model and
// reasoning level, each test's latest verdict) and Recent runs. The caption over In use went on 2026-11-27 (the user's ask), with
// /bench history (/usage bench opens the same tab).

public static partial class UsageText
{
    /// <summary>The tab's title and index; <c>/usage bench</c> (and <c>/usage models</c>) opens the pane on it.</summary>
    public const string BenchTabTitle = "Bench";

    /// <summary>
    /// The Bench tab's index: the second since 2026-11-28 (Item #6 of the /usage cleanup, the user's ask: <c>Context · Bench · Prompt …</c>,
    /// the two usage tabs together); after Skills until then (2026-11-27, the last-3 review's #4).
    /// </summary>
    public const int BenchTabIndex = 1;

    /// <summary>The word <c>/usage bench</c> takes (2026-11-27); <see cref="ModelsWord"/> still opens the tab.</summary>
    public const string BenchWord = "bench";

    /// <summary>The argument list's note beside <see cref="BenchWord"/>.</summary>
    public const string BenchWordNote = "each model in use and on /bench";

    /// <summary>The tab's section headings.</summary>
    public const string BenchInUseHeading = "In use";

    public const string BenchTestsHeading = "Tests";

    public const string BenchRecentHeading = "Recent runs";

    /// <summary>A grid row's level for a run saved before the level was.</summary>
    public const string BenchNoLevel = "—";

    /// <summary>The grid's two last columns' headings.</summary>
    public const string BenchScoreHeading = "score";

    public const string BenchLastRunHeading = "last run";

    /// <summary>
    /// Your setup's grid row (the connected model at the current level), after its level, dim (2026-11-28, Item #7 of the /usage cleanup, the
    /// user's pick): the row bold with this, where a <c>▸ </c> in a 2-cell slot marked it from 2026-11-27, a slot every other row left blank and
    /// that clashed with the row cursor's ▶.
    /// </summary>
    public const string BenchYoursNote = "(yours)";

    /// <summary>The legend under the grid: the marks (the short headings' meanings left out since 2026-11-28, the user's ask).</summary>
    public const string BenchLegend = "✓ pass · ✗ fail · ! error";

    /// <summary>
    /// A grid column's heading: the test's id, the three long ones short so the grid fits a 108-column window (2026-11-27).
    /// </summary>
    public static string BenchGridHeading(string id) => id switch
    {
        "sycophancy" => "syco",
        "multihop" => "multi",
        "saturation" => "sat",   // "satur" until 2026-11-28 (the user's ask)
        _ => id,
    };

    /// <summary>The recent runs' note (2026-11-27): <c>12 runs saved</c> (its <c>/bench history</c> hint went with the command, the user's ask).</summary>
    public static string BenchRunsSaved(int count) =>
        Plural(count, "run", "runs") + " saved";

    /// <summary>How many runs Recent runs shows, newest first (10 since 2026-11-28, the user's ask; 8 until then).</summary>
    public const int BenchRecentShown = 10;

    private const int BenchGap = 2;

    private sealed record BenchRow(string Plain, IRenderable Shown, BenchStop? Stop = null);

    /// <summary>
    /// What a Bench stop stands for (2026-11-28, Item #8 of the /usage cleanup): a grid row (its model and level, <see cref="At"/> null) or a
    /// Recent runs line (that run's time and model). The row cursor's Del deletes it: the row's runs (<see cref="BenchGrid.SameRow"/>) or
    /// the one run.
    /// </summary>
    public sealed record BenchStop(string Model, string? Level, DateTimeOffset? At = null)
    {
        /// <summary>Whether <paramref name="run"/> is what this stop deletes.</summary>
        public bool Matches(BenchRun run) => At is { } at
            ? run.At == at && run.Model.Equals(Model, StringComparison.OrdinalIgnoreCase)
            : BenchGrid.SameRow(run, Model, Level);
    }

    /// <summary>The Bench tab built once (2026-11-28): its content, each stop's first line in it, and what each stop stands for.</summary>
    public sealed record BenchLayoutResult(IRenderable Content, IReadOnlyList<int> Stops, IReadOnlyList<BenchStop> Targets);

    /// <summary>The Bench stop's keys for the hint (2026-11-28, Item #8). Pinned by the hint's fit test.</summary>
    public const string BenchStopKeys = "Del = delete · Shift+Del = delete all";

    /// <summary>The Bench tab's delete-all button (2026-11-28, Item #8): on the strip after the titles while runs are saved; Shift+Del presses it.</summary>
    public const string BenchDeleteAllButton = "🗑 delete all";

    /// <summary>The pane's tab (2026-11-27). <paramref name="current"/> marks your setup's grid row; null marks none.</summary>
    public static IRenderable BenchTab(IReadOnlyList<ModelStat> stats, IReadOnlyList<BenchRun> runs, (string? Model, string Reasoning)? current,
        bool logging, int width, bool isPrivate = false) =>
        new Rows(BenchRows(stats, runs, current, logging, width, isPrivate).Select(r => (IRenderable)new Indented(r.Shown, SystemPromptSummary.BodyIndent)));

    /// <summary>
    /// The tab with its row cursor's stops (2026-11-28, Item #8 of the /usage cleanup): every grid row and every Recent runs line, nothing
    /// else. <paramref name="lines"/> counts the lines a renderable draws at the pane's width (the pane's own render), so a stop's line is what
    /// the rows before it draw (review 5, pass 5): a blank row draws none and a dim note may wrap, so rows are not lines.
    /// </summary>
    public static BenchLayoutResult BenchLayout(IReadOnlyList<ModelStat> stats, IReadOnlyList<BenchRun> runs, (string? Model, string Reasoning)? current,
        bool logging, int width, Func<IRenderable, int> lines, bool isPrivate = false)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var rows = BenchRows(stats, runs, current, logging, width, isPrivate);
        var shown = rows.Select(r => (IRenderable)new Indented(r.Shown, SystemPromptSummary.BodyIndent)).ToList();
        var stops = new List<int>();
        var targets = new List<BenchStop>();
        // Each row rendered once, a running count kept (2026-11-29, the review of 48472034's #28: the rows before every stop were rendered
        // again for each). A row alone draws the lines it draws among the others, a blank one included.
        int drawn = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i].Stop is { } stop)
            {
                stops.Add(drawn);
                targets.Add(stop);
            }

            drawn += lines(shown[i]);
        }

        return new BenchLayoutResult(new Rows(shown), stops, targets);
    }

    /// <summary>The tab's lines with no pane (a redirected console), at the transcript's width.</summary>
    public static IEnumerable<string> BenchLines(IReadOnlyList<ModelStat> stats, IReadOnlyList<BenchRun> runs, (string? Model, string Reasoning)? current,
        bool logging, int width, bool isPrivate = false) =>
        BenchRows(stats, runs, current, logging, width, isPrivate).Select(r => r.Plain);

    private static List<BenchRow> BenchRows(IReadOnlyList<ModelStat> stats, IReadOnlyList<BenchRun> runs, (string? Model, string Reasoning)? current,
        bool logging, int width, bool isPrivate)
    {
        ArgumentNullException.ThrowIfNull(stats);
        ArgumentNullException.ThrowIfNull(runs);
        width = Math.Max(1, width);
        var rows = new List<BenchRow>();
        void Dim(string text) => rows.Add(new BenchRow(text, new Text(text, Theme.DimText)));
        void Blank() => rows.Add(new BenchRow("", new Text("")));
        void Heading(string heading) =>
            rows.Add(new BenchRow(SectionRule.Lead + " " + heading, new SectionRule(SectionRule.Markup(heading))));

        var inUse = ModelsRows(stats, logging, width, isPrivate);
        if (stats.Count == 0 && runs.Count == 0)
        {
            foreach (var (text, _, _) in inUse)
            {
                Dim(text);
            }

            Dim(BenchText.NoRuns);
            return rows;
        }

        Heading(BenchInUseHeading);
        foreach (var (text, dim, rule) in inUse)
        {
            rows.Add(new BenchRow(text, rule ? new SectionRule(SectionRule.Bare) : new Text(text, dim ? Theme.DimText : Theme.Body)));
        }

        Blank();
        Heading(BenchTestsHeading);
        if (runs.Count == 0)
        {
            Dim(BenchText.NoRuns);
            return rows;
        }

        rows.AddRange(GridRows(BenchGrid.Rows(runs), current, width));
        Blank();
        Heading(BenchRecentHeading);
        rows.AddRange(RecentRows(runs, width));
        Dim(BenchRunsSaved(runs.Count));
        return rows;
    }

    /// <summary>
    /// The grid: a dim heading row, a row per model and level (yours bold, <see cref="BenchYoursNote"/> after its level), then the legend; narrow,
    /// only the score and last run.
    /// </summary>
    /// <remarks>
    /// Since 2026-11-28 (Item #7 of the /usage cleanup, the user's asks): the model and the level are two columns, Recent runs' shape (one
    /// <c>model · level</c> string cut in the middle until then, so the levels landed wherever each name ended), the level whole and only the
    /// model cut; and no 2-cell pointer slot, so the names start under In use's <c>Model</c> and Recent runs' dates. The narrow test counts the
    /// level column, <see cref="BenchYoursNote"/> in it when a row is marked.
    /// </remarks>
    private static IEnumerable<BenchRow> GridRows(IReadOnlyList<BenchGridRow> grid, (string? Model, string Reasoning)? current, int width)
    {
        var tests = BenchCatalog.All;
        var headings = tests.Select(t => BenchGridHeading(t.Id)).ToList();
        var scores = grid.Select(r => string.Create(CultureInfo.InvariantCulture, $"{r.Passed}/{r.Counted}")).ToList();
        int scoreWidth = Math.Max(BenchScoreHeading.Length, scores.Max(s => s.Length));
        int lastWidth = Math.Max(BenchLastRunHeading.Length, "yyyy-MM-dd".Length);
        int tail = BenchGap + scoreWidth + BenchGap + lastWidth;
        int testsWidth = headings.Sum(h => BenchGap + TextCells.Width(h));
        var yours = grid.Select(row => current is { Model: { } model } you
            && row.Model.Equals(model, StringComparison.OrdinalIgnoreCase)
            && row.Reasoning is not null && row.Reasoning.Equals(you.Reasoning, StringComparison.OrdinalIgnoreCase)).ToList();
        var levels = grid.Select((r, i) => (r.Reasoning ?? BenchNoLevel) + (yours[i] ? " " + BenchYoursNote : "")).ToList();
        int levelWidth = levels.Max(TextCells.Width);
        bool narrow = ModelsModelMin + BenchGap + levelWidth + testsWidth + tail > width;
        int modelWidth = Math.Max(ModelsModelMin, Math.Min(grid.Max(r => TextCells.Width(r.Model)), width - BenchGap - levelWidth - (narrow ? 0 : testsWidth) - tail));

        static string Pad(string text, int cells) => text + new string(' ', Math.Max(0, cells - TextCells.Width(text)));
        static string Right(string text, int cells) => new string(' ', Math.Max(0, cells - TextCells.Width(text))) + text;
        string gap = new(' ', BenchGap);

        string headPlain = Pad("", modelWidth) + gap + Pad("", levelWidth) + (narrow ? "" : string.Concat(headings.Select(h => gap + h)))
            + gap + Right(BenchScoreHeading, scoreWidth) + gap + Pad(BenchLastRunHeading, lastWidth);
        yield return new BenchRow(headPlain, new FittedMarkup(Markup.Escape(headPlain).Insert(0, "[" + Theme.DimText.ToMarkup() + "]") + "[/]"));

        string bold = "[" + new Style(Theme.Body.Foreground, decoration: Decoration.Bold).ToMarkup() + "]";
        string dim = "[" + Theme.DimText.ToMarkup() + "]";
        for (int i = 0; i < grid.Count; i++)
        {
            var row = grid[i];
            string name = Pad(CutMiddle(row.Model, modelWidth), modelWidth);
            string level = row.Reasoning ?? BenchNoLevel;
            string levelCell = Pad(levels[i], levelWidth);
            var plain = new System.Text.StringBuilder(name).Append(gap).Append(levelCell);
            var markup = new System.Text.StringBuilder(yours[i]
                ? bold + Markup.Escape(name) + "[/]" + gap + bold + Markup.Escape(level) + "[/] " + dim + Markup.Escape(BenchYoursNote) + "[/]"
                    + new string(' ', Math.Max(0, levelWidth - TextCells.Width(levels[i])))
                : Markup.Escape(name) + gap + Markup.Escape(levelCell));
            if (!narrow)
            {
                for (int t = 0; t < tests.Count; t++)
                {
                    int w = TextCells.Width(headings[t]);
                    int left = (w - 1) / 2;
                    string cell = row.Latest.TryGetValue(tests[t].Id, out var seen) ? BenchText.Mark(seen.Result.Verdict) : " ";
                    var style = seen.Result?.Verdict switch
                    {
                        BenchVerdict.Pass => Theme.GoodText,
                        BenchVerdict.Fail or BenchVerdict.Error => Theme.WarnText,
                        _ => Theme.DimText,
                    };
                    string before = gap + new string(' ', left);
                    string after = new(' ', Math.Max(0, w - left - 1));
                    plain.Append(before).Append(cell).Append(after);
                    markup.Append(before).Append('[').Append(style.ToMarkup()).Append(']').Append(Markup.Escape(cell)).Append("[/]").Append(after);
                }
            }

            string lastRun = row.LastRun.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            string rest = gap + Right(scores[i], scoreWidth) + gap + Pad(lastRun, lastWidth);
            plain.Append(rest);
            markup.Append(Markup.Escape(rest));
            yield return new BenchRow(plain.ToString(), new FittedMarkup(markup.ToString()), new BenchStop(row.Model, row.Reasoning));
        }

        if (!narrow)
        {
            yield return new BenchRow(BenchLegend, new Text(BenchLegend, Theme.DimText));
        }
    }

    /// <summary>The newest <see cref="BenchRecentShown"/> runs, a line each: when, the model, the reasoning, what ran, the tally and the time.</summary>
    private static IEnumerable<BenchRow> RecentRows(IReadOnlyList<BenchRun> runs, int width)
    {
        var shown = runs.Reverse().Take(BenchRecentShown).ToList();
        var cells = shown.Select(run => (
            Run: run,
            When: run.At.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            run.Model,
            Reasoning: run.Reasoning ?? "",
            What: BenchGrid.WhatRan(run),
            Score: string.Create(CultureInfo.InvariantCulture, $"{run.Passed}/{run.Counted}"),
            Time: BenchText.Elapsed(run.Results.Sum(r => r.Seconds)))).ToList();
        int reasoningWidth = cells.Max(c => TextCells.Width(c.Reasoning));
        int whatWidth = cells.Max(c => TextCells.Width(c.What));
        int scoreWidth = cells.Max(c => c.Score.Length);
        int fixedWidth = 16 + BenchGap + BenchGap + reasoningWidth + BenchGap + whatWidth + BenchGap + scoreWidth + BenchGap + cells.Max(c => c.Time.Length);
        int modelWidth = Math.Max(ModelsModelMin, Math.Min(cells.Max(c => TextCells.Width(c.Model)), width - fixedWidth));
        static string Pad(string text, int n) => text + new string(' ', Math.Max(0, n - TextCells.Width(text)));
        string gap = new(' ', BenchGap);
        foreach (var c in cells)
        {
            string line = (c.When + gap + Pad(CutMiddle(c.Model, modelWidth), modelWidth) + gap + Pad(c.Reasoning, reasoningWidth) + gap
                + Pad(c.What, whatWidth) + gap + new string(' ', scoreWidth - c.Score.Length) + c.Score + gap + c.Time).TrimEnd();
            yield return new BenchRow(line, new FittedMarkup(Markup.Escape(line)), new BenchStop(c.Run.Model, c.Run.Reasoning, c.Run.At));
        }
    }
}

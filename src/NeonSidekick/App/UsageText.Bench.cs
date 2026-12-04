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
// /bench history (/usage bench opens the same tab). Since 2026-11-29 (the user's ask and picks) In use is the Context tab's Models section
// (UsageText.Models.cs), so the tab is Tests, Recent runs and the Session database. Since 2026-11-30 (the user's ask and pick) In use is
// back at the tab's top as Models, the model in use marked; Context keeps a one-model copy. /usage models (2026-11-21 to 2026-11-30) is gone.

public static partial class UsageText
{
    /// <summary>The tab's title and index; <c>/usage bench</c> opens the pane on it (<c>/usage models</c> too until 2026-11-29, gone since 2026-11-30).</summary>
    public const string BenchTabTitle = "Bench";

    /// <summary>
    /// The Bench tab's index: the second since 2026-11-28 (Item #6 of the /usage cleanup, the user's ask: <c>Context · Bench · Prompt …</c>,
    /// the two usage tabs together); after Skills until then (2026-11-27, the last-3 review's #4).
    /// </summary>
    public const int BenchTabIndex = 1;

    /// <summary>The word <c>/usage bench</c> takes (2026-11-27).</summary>
    public const string BenchWord = "bench";

    /// <summary>The argument list's note beside <see cref="BenchWord"/>.</summary>
    public const string BenchWordNote = "each model in use and on /bench";   // without "in use and" 2026-11-29 to 2026-11-30, while Models sat on Context

    /// <summary>The tab's section headings (In use's went to Context as Models on 2026-11-29, and came back as <see cref="ModelsHeading"/> on 2026-11-30).</summary>
    public const string BenchTestsHeading = "Tests";

    public const string BenchRecentHeading = "Recent runs";

    /// <summary>A grid row's level for a run saved before the level was.</summary>
    public const string BenchNoLevel = "—";

    /// <summary>The grid's two last columns' headings.</summary>
    public const string BenchScoreHeading = "score";

    public const string BenchLastRunHeading = "last run";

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
    /// <remarks>Since 2026-11-29 (the Session database section) a stop may stand for one of the biggest sessions (<see cref="SessionId"/>):
    /// Enter restores it, and it matches no run, so no delete can reach runs through it.</remarks>
    /// <remarks>Since 2026-12-02 (About the tests) a stop may stand for a test's explanation (<see cref="TestId"/>): Enter or Space opens or closes it, and
    /// it matches no run either.</remarks>
    public sealed record BenchStop(string Model, string? Level, DateTimeOffset? At = null, long? SessionId = null, string? TestId = null)
    {
        /// <summary>Whether <paramref name="run"/> is what this stop deletes.</summary>
        public bool Matches(BenchRun run) => TestId is null && (SessionId is null && At is { } at
            ? run.At == at && run.Model.Equals(Model, StringComparison.OrdinalIgnoreCase)
            : SessionId is null && BenchGrid.SameRow(run, Model, Level));

        /// <summary>Whether it stands for saved runs (a grid row or a recent run), the stops a delete reaches.</summary>
        public bool IsRuns => SessionId is null && TestId is null;
    }

    /// <summary>The Bench tab's last section (2026-12-02, the user's ask: at the very bottom). Pinned.</summary>
    public const string BenchAboutHeading = "About the tests";

    /// <summary>What a test's row is indented under its category in About the tests (2026-12-02, the user's ask: the categories stand out).</summary>
    public const string BenchAboutIndent = "  ";

    /// <summary>The hint on a test's row in About the tests. Pinned by the hint's fit test.</summary>
    public const string BenchAboutStopKeys = "Enter = open or close · " + BenchRunKeys;

    /// <summary>A closed and an open test row's mark: a code block's fold glyphs (<see cref="ToolGroupText.CollapsedGlyph"/>, the user's ask).</summary>
    public const string BenchAboutClosed = ToolGroupText.CollapsedGlyph + " ";
    public const string BenchAboutOpen = ToolGroupText.ExpandedGlyph + " ";

    /// <summary>The Bench tab built once (2026-11-28): its content, each stop's first line in it, and what each stop stands for.</summary>
    public sealed record BenchLayoutResult(IRenderable Content, IReadOnlyList<int> Stops, IReadOnlyList<BenchStop> Targets);

    /// <summary>The Bench stop's keys for the hint (2026-11-28, Item #8; the run button's first since 2026-12-02). Pinned by the hint's fit test.</summary>
    public const string BenchStopKeys = BenchRunKeys + " · Del = delete · Shift+Del = all";   // "all" alone since the run key joined, to fit 119 cells

    /// <summary>
    /// The Bench tab's run button (2026-12-02, the user's ask: <c>/bench</c>'s runs from the tab): on the strip before
    /// <see cref="BenchDeleteAllButton"/>; <see cref="BenchRunKey"/> or a click opens a picker of what <c>/bench</c> takes (every test, a group,
    /// one test), and the pick runs as <c>/bench &lt;word&gt;</c> typed.
    /// </summary>
    public const string BenchRunButton = "▷ run";   // hollow: ▶ is the stops' cursor

    /// <summary>The run button's key, bare (Shift+R starts a find).</summary>
    public const char BenchRunKey = 'r';

    /// <summary>The run button's key in the hints: the stops' and, with none in view, the tab's own part.</summary>
    public const string BenchRunKeys = "r = run";

    /// <summary>The run picker's title, under the pane's crumb.</summary>
    public const string BenchRunTitle = Label + " › " + BenchTabTitle + " › Run";

    /// <summary>The run picker's two lists' headings (2026-12-02, the user's ask): every test and each category, then single tests. Pinned.</summary>
    public const string BenchRunGroupsHeading = "Groups";
    public const string BenchRunTestsHeading = "Tests";

    /// <summary>
    /// The Bench tab's delete-all button (2026-11-28, Item #8): on the strip after the titles while runs are saved; Shift+Del presses it.
    /// The can with U+FE0F since 2026-11-29 (the user's ask: the bare U+1F5D1 was painted two cells over its one, hiding the space and
    /// putting the click span a cell off), the form the app uses everywhere else.
    /// </summary>
    public const string BenchDeleteAllButton = "🗑️ delete all";

    /// <summary>
    /// The pane's tab (2026-11-27). <paramref name="current"/> marks your setup's grid row; null marks none. <paramref name="models"/> puts the
    /// Models table at the top (2026-11-30); null leaves it out.
    /// </summary>
    public static IRenderable BenchTab(IReadOnlyList<BenchRun> runs, (string? Model, string Reasoning)? current, int width, SessionDbStats? database = null,
        ModelsFacts? models = null, IReadOnlySet<string>? openTests = null) =>
        new Rows(BenchRows(runs, current, width, database, models, openTests).Select(r => (IRenderable)new Indented(r.Shown, SystemPromptSummary.BodyIndent)));

    /// <summary>
    /// The tab with its row cursor's stops (2026-11-28, Item #8 of the /usage cleanup): every grid row and every Recent runs line, nothing
    /// else. <paramref name="lines"/> counts the lines a renderable draws at the pane's width (the pane's own render), so a stop's line is what
    /// the rows before it draw (review 5, pass 5): a blank row draws none and a dim note may wrap, so rows are not lines.
    /// </summary>
    public static BenchLayoutResult BenchLayout(IReadOnlyList<BenchRun> runs, (string? Model, string Reasoning)? current, int width,
        Func<IRenderable, int> lines, SessionDbStats? database = null, ModelsFacts? models = null, IReadOnlySet<string>? openTests = null)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var rows = BenchRows(runs, current, width, database, models, openTests);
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

    /// <summary>
    /// The tab's lines with no pane (a redirected console), at the transcript's width. About the tests is left out (2026-12-03, the review's #67):
    /// its rows open on the pane's keys, so here they were only closed headings. <paramref name="about"/> puts it back (the tests read the pane's rows so).
    /// </summary>
    public static IEnumerable<string> BenchLines(IReadOnlyList<BenchRun> runs, (string? Model, string Reasoning)? current, int width,
        SessionDbStats? database = null, ModelsFacts? models = null, bool about = false) =>
        BenchRows(runs, current, width, database, models, about: about).Select(r => r.Plain);

    /// <remarks>The Session database section (2026-11-29) follows on every path, after a blank row, when <paramref name="database"/> is given; About
    /// the tests (2026-12-02) last, after a blank row, each test open when <paramref name="openTests"/> holds its id.</remarks>
    private static List<BenchRow> BenchRows(IReadOnlyList<BenchRun> runs, (string? Model, string Reasoning)? current, int width, SessionDbStats? database,
        ModelsFacts? models, IReadOnlySet<string>? openTests = null, bool about = true)
    {
        var rows = BenchRowsAbove(runs, current, width, models);
        if (database is not null)
        {
            rows.Add(new BenchRow("", new Text("")));
            rows.AddRange(DatabaseRows(database, Math.Max(1, width)));
        }

        if (about)
        {
            rows.Add(new BenchRow("", new Text("")));
            rows.AddRange(AboutRows(openTests ?? new HashSet<string>()));
        }

        return rows;
    }

    /// <summary>
    /// About the tests (2026-12-02, the user's asks): under its heading, each category's name (bold in <see cref="Theme.Body"/>, the page's bright
    /// white, since 2026-12-04, the user's ask; in <see cref="Theme.SectionHeading"/> from later on 2026-12-02, dim before that; a blank row before
    /// each but the first), then a row per test indented
    /// <see cref="BenchAboutIndent"/>, a stop, drawn as a code block's label (its fold glyph, id and title in <see cref="Theme.MarkdownCodeLabel"/>);
    /// an open test's explanation under it (<see cref="BenchText.About"/>) as a code block's body, one slab in <see cref="Theme.MarkdownCodeBlock"/>
    /// indented under the title, the three parts wrapped, the second and third led by their bold label.
    /// </summary>
    private static IEnumerable<BenchRow> AboutRows(IReadOnlySet<string> open)
    {
        yield return new BenchRow(SectionRule.Lead + " " + BenchAboutHeading, new SectionRule(SectionRule.Markup(BenchAboutHeading)));
        int idWidth = BenchCatalog.All.Max(t => t.Id.Length) + 2;
        string under = new(' ', BenchAboutIndent.Length + BenchAboutClosed.Length + idWidth);
        var category = Theme.Body.Combine(new Style(decoration: Decoration.Bold));   // the body's bright white (2026-12-04, the user's ask: the section heading's color until then)
        bool first = true;
        foreach (var group in BenchCatalog.All.GroupBy(t => t.Category))
        {
            if (!first)
            {
                yield return new BenchRow("", new Text(""));
            }

            first = false;
            string name = BenchText.GroupName(group.Key);
            yield return new BenchRow(name, new Text(name, category));
            foreach (var test in group)
            {
                bool isOpen = open.Contains(test.Id);
                string mark = isOpen ? BenchAboutOpen : BenchAboutClosed;
                string plain = BenchAboutIndent + mark + test.Id.PadRight(idWidth) + test.Title;
                yield return new BenchRow(plain, new Markup(Theme.StyleMarkup(Theme.MarkdownCodeLabel, plain)), new BenchStop("", null, TestId: test.Id));
                if (!isOpen)
                {
                    continue;
                }

                var (what, passes, tells) = BenchText.About(test.Id);
                var slab = Theme.MarkdownCodeBlock;
                var bold = new Style(slab.Foreground, slab.Background, Decoration.Bold);
                var body = new Rows(
                    new Paragraph(what, slab),
                    new Paragraph(BenchText.AboutPassesLabel, bold).Append(passes, slab),
                    new Paragraph(BenchText.AboutTellsLabel, bold).Append(tells, slab));
                string plainBody = string.Join("\n", under + what, under + BenchText.AboutPassesLabel + passes, under + BenchText.AboutTellsLabel + tells);
                yield return new BenchRow(plainBody, new Indented(new UI.Markdown.PaddedSlab(body, slab), under.Length));
            }
        }
    }

    /// <remarks>From 2026-11-29 (the user's ask) without In use, which was the Context tab's Models: the Tests rule first, over
    /// <see cref="BenchText.NoRuns"/> while no run is saved. Since 2026-11-30 (the user's ask and pick) <paramref name="models"/> puts Models
    /// first again (every model, the one in use marked), rows with no stop, then a blank row.</remarks>
    private static List<BenchRow> BenchRowsAbove(IReadOnlyList<BenchRun> runs, (string? Model, string Reasoning)? current, int width, ModelsFacts? models)
    {
        ArgumentNullException.ThrowIfNull(runs);
        width = Math.Max(1, width);
        var rows = new List<BenchRow>();
        void Dim(string text) => rows.Add(new BenchRow(text, new Text(text, Theme.DimText)));
        void Blank() => rows.Add(new BenchRow("", new Text("")));
        void Heading(string heading) =>
            rows.Add(new BenchRow(SectionRule.Lead + " " + heading, new SectionRule(SectionRule.Markup(heading))));

        if (models is not null)
        {
            Heading(ModelsHeading);
            foreach (var row in ModelsRows(models.Stats, models.Logging, width, models.IsPrivate, models.Current))
            {
                rows.Add(new BenchRow(row.Text, ModelsRowShown(row)));
            }

            Blank();
        }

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
    /// The grid: a dim heading row, a row per model and level (yours, the connected model at the current level, its model and level bold in
    /// the accent color, <see cref="Theme.MarkedMarkup"/>), then the legend; narrow, only the score and last run.
    /// </summary>
    /// <remarks>
    /// Since 2026-11-28 (Item #7 of the /usage cleanup, the user's asks): the model and the level are two columns, Recent runs' shape (one
    /// <c>model · level</c> string cut in the middle until then, so the levels landed wherever each name ended), the level whole and only the
    /// model cut; and no 2-cell pointer slot, so the names start under In use's <c>Model</c> and Recent runs' dates. The narrow test counts the
    /// level column. Your row was bold with a dim <c>(yours)</c> after its level from 2026-11-28; since 2026-11-29 (the user's pick of four
    /// mocks) only the accent color marks it, so the level column is as wide as its longest level whatever is marked.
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
        var levels = grid.Select(r => r.Reasoning ?? BenchNoLevel).ToList();
        int levelWidth = levels.Max(TextCells.Width);
        bool narrow = ModelsModelMin + BenchGap + levelWidth + testsWidth + tail > width;
        int modelWidth = Math.Max(ModelsModelMin, Math.Min(grid.Max(r => TextCells.Width(r.Model)), width - BenchGap - levelWidth - (narrow ? 0 : testsWidth) - tail));

        static string Pad(string text, int cells) => text + new string(' ', Math.Max(0, cells - TextCells.Width(text)));
        static string Right(string text, int cells) => new string(' ', Math.Max(0, cells - TextCells.Width(text))) + text;
        string gap = new(' ', BenchGap);

        string headPlain = Pad("", modelWidth) + gap + Pad("", levelWidth) + (narrow ? "" : string.Concat(headings.Select(h => gap + h)))
            + gap + Right(BenchScoreHeading, scoreWidth) + gap + Pad(BenchLastRunHeading, lastWidth);
        yield return new BenchRow(headPlain, new FittedMarkup(Markup.Escape(headPlain).Insert(0, "[" + Theme.DimText.ToMarkup() + "]") + "[/]"));

        for (int i = 0; i < grid.Count; i++)
        {
            var row = grid[i];
            string name = Pad(CutMiddle(row.Model, modelWidth), modelWidth);
            string levelCell = Pad(levels[i], levelWidth);
            var plain = new System.Text.StringBuilder(name).Append(gap).Append(levelCell);
            var markup = new System.Text.StringBuilder(yours[i]
                ? Theme.MarkedMarkup(name) + gap + Theme.MarkedMarkup(levelCell)
                : Markup.Escape(name) + gap + Markup.Escape(levelCell));
            if (!narrow)
            {
                for (int t = 0; t < tests.Count; t++)
                {
                    int w = TextCells.Width(headings[t]);
                    int left = (w - 1) / 2;
                    string cell = row.Latest.TryGetValue(tests[t].Id, out var seen) ? BenchText.Mark(seen.Result.Verdict) : " ";
                    // The run's result lines and table color their marks the same (2026-11-29, BenchText.MarkStyle: one helper, no drift).
                    var style = seen.Result is { } shown ? BenchText.MarkStyle(shown.Verdict) : Theme.DimText;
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

    /// <summary>The newest <see cref="BenchRecentShown"/> runs as the tab's rows, each a stop (<see cref="RecentLines"/>' lines).</summary>
    private static IEnumerable<BenchRow> RecentRows(IReadOnlyList<BenchRun> runs, int width)
    {
        var shown = runs.Reverse().Take(BenchRecentShown).ToList();
        var lines = RecentLines(runs, width);
        for (int i = 0; i < lines.Count; i++)
        {
            yield return new BenchRow(lines[i].Plain, new FittedMarkup(lines[i].Markup), new BenchStop(shown[i].Model, shown[i].Reasoning, shown[i].At));
        }
    }

    /// <summary>
    /// The newest <see cref="BenchRecentShown"/> runs, a line each: when, the model, the reasoning, what ran, the tally and the time. Shared
    /// with the end of a <c>/bench</c> run (2026-11-29, the user's ask: the last 10 runs under the facts), so the two can't drift; the run
    /// whose <see cref="BenchRun.At"/> equals <paramref name="mark"/> in <see cref="Theme.MarkedMarkup"/>, your setup's row style. Pure.
    /// </summary>
    internal static IReadOnlyList<(string Plain, string Markup)> RecentLines(IReadOnlyList<BenchRun> runs, int width, DateTimeOffset? mark = null)
    {
        ArgumentNullException.ThrowIfNull(runs);
        var shown = runs.Reverse().Take(BenchRecentShown).ToList();
        if (shown.Count == 0)
        {
            return [];
        }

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
        var lines = new List<(string, string)>(cells.Count);
        foreach (var c in cells)
        {
            string line = (c.When + gap + Pad(CutMiddle(c.Model, modelWidth), modelWidth) + gap + Pad(c.Reasoning, reasoningWidth) + gap
                + Pad(c.What, whatWidth) + gap + new string(' ', scoreWidth - c.Score.Length) + c.Score + gap + c.Time).TrimEnd();
            lines.Add((line, mark is { } at && c.Run.At == at ? Theme.MarkedMarkup(line) : Markup.Escape(line)));
        }

        return lines;
    }
}

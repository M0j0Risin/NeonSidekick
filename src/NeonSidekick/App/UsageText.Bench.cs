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
// Since 2026-12-04 (the user's ask) the Session database is the Sessions tab's. Since 2026-12-06 (the user's ask) Models is the Database tab's:
// the tab opens on Tests.

public static partial class UsageText
{
    /// <summary>The tab's title and index; <c>/usage bench</c> opens the pane on it (<c>/usage models</c> too until 2026-11-29, gone since 2026-11-30).</summary>
    public const string BenchTabTitle = "Bench";

    /// <summary>
    /// The Bench tab's index: the fourth since 2026-12-06 (the Database tab before it); the third from 2026-12-04 (the Sessions tab before it);
    /// the second from 2026-11-28 (Item #6 of the /usage cleanup, the user's ask: <c>Context · Bench · Prompt …</c>, the two usage tabs together);
    /// after Skills until then (2026-11-27, the last-3 review's #4).
    /// </summary>
    public const int BenchTabIndex = 3;

    /// <summary>The word <c>/usage bench</c> takes (2026-11-27).</summary>
    public const string BenchWord = "bench";

    /// <summary>The argument list's note beside <see cref="BenchWord"/>.</summary>
    public const string BenchWordNote = "each model's /bench results";   // 2026-12-06, Models the Database tab's; "each model in use and on /bench" until then

    /// <summary>The tab's section headings (In use's went to Context as Models on 2026-11-29, and came back as <see cref="ModelsHeading"/> on 2026-11-30).</summary>
    public const string BenchTestsHeading = "Tests";

    public const string BenchRecentHeading = "Recent runs";

    /// <summary>A grid row's level for a run saved before the level was.</summary>
    public const string BenchNoLevel = "—";

    /// <summary>The grid's last columns' headings: the score, then (2026-12-06, the user's ask, instead of <c>last run</c>) the input and output speeds.</summary>
    public const string BenchScoreHeading = "score";

    /// <summary>The prompt speed's heading, tokens a second (2026-12-11, the user's asks: <c>in t/s</c> in both grids, instead of <c>in</c>). Pinned.</summary>
    public const string BenchInHeading = "in t/s";

    /// <summary>The decode speed's heading, tokens a second (2026-12-11, the user's asks: <c>out t/s</c> in both grids, instead of <c>out</c>). Pinned.</summary>
    public const string BenchOutHeading = "out t/s";

    /// <summary>Recent runs' token columns' headings (2026-12-06, the user's ask and pick), beside <see cref="BenchInHeading"/> and <see cref="BenchOutHeading"/>. Pinned.</summary>
    public const string BenchInTokensHeading = "in tok";

    public const string BenchOutTokensHeading = "out tok";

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
    /// <remarks>From 2026-11-29 to 2026-12-04 a stop could stand for one of the Session database's biggest sessions; the section is the Sessions
    /// tab's since.</remarks>
    /// <remarks>Since 2026-12-02 (About the tests) a stop may stand for a test's explanation (<see cref="TestId"/>): Enter or Space opens or closes it, and
    /// it matches no run.</remarks>
    public sealed record BenchStop(string Model, string? Level, DateTimeOffset? At = null, string? TestId = null)
    {
        /// <summary>Whether <paramref name="run"/> is what this stop deletes.</summary>
        public bool Matches(BenchRun run) => TestId is null && (At is { } at
            ? run.At == at && run.Model.Equals(Model, StringComparison.OrdinalIgnoreCase)
            : BenchGrid.SameRow(run, Model, Level));

        /// <summary>Whether it stands for saved runs (a grid row or a recent run), the stops a delete reaches.</summary>
        public bool IsRuns => TestId is null;
    }

    /// <summary>The Bench tab's last section (2026-12-02, the user's ask: at the very bottom). Pinned.</summary>
    public const string BenchAboutHeading = "About the tests";

    /// <summary>
    /// What a test's row is indented under its category in About the tests (2026-12-02, the user's ask: the categories stand out); three cells
    /// since 2026-12-11, so the tree's line stands under the category's name, past its glyph.
    /// </summary>
    public const string BenchAboutIndent = "   ";

    /// <summary>The tree's glyphs before a test's row (2026-12-11, the user's ask: the section restyled): a category's last test ends it. Pinned.</summary>
    public const string BenchAboutTreeMid = "├─ ";
    public const string BenchAboutTreeLast = "└─ ";

    /// <summary>The tree's line carried down an open test's explanation, under <see cref="BenchAboutTreeMid"/>. Pinned.</summary>
    public const string BenchAboutTreeLine = "│  ";

    /// <summary>The bar that leads each line of an open test's explanation, in the accent (2026-12-11). Pinned.</summary>
    public const string BenchAboutBar = "▎";

    /// <summary>The hint on a test's row in About the tests. Pinned by the hint's fit test.</summary>
    public const string BenchAboutStopKeys = "Enter = open or close · " + BenchRunKeys;

    /// <summary><see cref="BenchAboutStopKeys"/> while runs are saved, so <see cref="BenchExportButton"/> is drawn (2026-12-29). Pinned by the hint's fit test.</summary>
    public const string BenchAboutExportStopKeys = "Enter = open or close · " + BenchRunExportKeys;

    /// <summary>A closed and an open test row's mark: a code block's fold glyphs (<see cref="ToolGroupText.CollapsedGlyph"/>, the user's ask).</summary>
    public const string BenchAboutClosed = ToolGroupText.CollapsedGlyph + " ";
    public const string BenchAboutOpen = ToolGroupText.ExpandedGlyph + " ";

    /// <summary>The Bench tab built once (2026-11-28): its content, each stop's first line in it, and what each stop stands for.</summary>
    public sealed record BenchLayoutResult(IRenderable Content, IReadOnlyList<int> Stops, IReadOnlyList<BenchStop> Targets);

    /// <summary>The Bench stop's keys for the hint (2026-11-28, Item #8; the run button's first since 2026-12-02). Pinned by the hint's fit test.</summary>
    /// <remarks>With the export's (2026-12-29) a 120-column window's hint leaves PgUp/PgDn out (<see cref="InfoPane.StopsHint"/>).</remarks>
    public const string BenchStopKeys = BenchRunExportKeys + " · Del = delete · Shift+Del = all";   // "all" alone since the run key joined, to fit 119 cells

    /// <summary>
    /// The Bench tab's run button (2026-12-02, the user's ask: <c>/bench</c>'s runs from the tab): on the strip before
    /// <see cref="BenchDeleteAllButton"/>; <see cref="BenchRunKey"/> or a click opens a picker of what <c>/bench</c> takes (every test, a group,
    /// one test), and the pick runs as <c>/bench &lt;word&gt;</c> typed.
    /// </summary>
    public const string BenchRunButton = "▷ run";   // hollow: ▶ is the stops' cursor

    /// <summary>The run button's key, bare (Shift+R starts a find).</summary>
    public const char BenchRunKey = 'r';

    /// <summary>The run button's key in the hints: the stops' and, with none in view, the tab's own part.</summary>
    public const string BenchRunKeys = "Alt + r run";   // Alt since 2026-12-09 (Item #11): the pane finds

    /// <summary>
    /// The Bench tab's export button (2026-12-29, the user's ask): between run and delete all while runs are saved; <see cref="BenchExportKey"/> or a click
    /// asks, then writes them to a spreadsheet in the working folder (<see cref="Bench.BenchExport"/>). The green book is the user's pick: Excel's color,
    /// and nothing else in the app uses it. Pinned.
    /// </summary>
    public const string BenchExportButton = "📗 export";

    /// <summary>The export button's key, with Alt as the run's.</summary>
    public const char BenchExportKey = 'e';

    /// <summary><see cref="BenchRunKeys"/> with the export's, while runs are saved.</summary>
    public const string BenchRunExportKeys = BenchRunKeys + " · e export";

    /// <summary>
    /// The Prompt tab's edit button (2026-12-12, the user's ask: <c>/sys</c> folded into <c>/usage</c>): it opens <c>persona.md</c> in your editor,
    /// then the tab comes back built from it. Always drawn. Pinned. The rules and voice files' buttons (✏️ rules, ✏️ voice) went the same day, the
    /// user's call: those files are for advanced users, through <c>/profile operata</c> and <c>/profile vocalia</c>.
    /// </summary>
    /// <remarks>🎭 since 2026-12-19 (the user's ask; ✏️ until then).</remarks>
    public const string PromptPersonaButton = PersonaGlyph + " persona";

    /// <summary>The persona's glyph (2026-12-19, the user's pick): this button's and the default persona's row in the add-profile step.</summary>
    public const string PersonaGlyph = "🎭";

    /// <summary>The button's key, bare while no find is typed (Alt+letter then), as the Bench tab's run.</summary>
    public const char PromptPersonaKey = 'p';

    /// <summary>The Prompt tab's part of the hint: the button's key (the source toggle's <c>s</c> names itself). Pinned by the hint's fit test.</summary>
    public const string PromptEditKeys = "Alt + p persona";

    /// <summary>
    /// The Prompt tab's second button (2026-12-19, the user's ask; the Web UI pane's title and glyph for the same act): <c>/profile persona reset</c> as
    /// typed, its question included. Drawn only while the loaded profile has a <c>persona.md</c>. Pinned.
    /// </summary>
    public const string PromptResetButton = "↺ reset";

    /// <summary><see cref="PromptResetButton"/>'s key.</summary>
    public const char PromptResetKey = 'r';

    /// <summary>The Prompt tab's part of the hint while <see cref="PromptResetButton"/> is drawn (2026-12-19). Pinned by the hint's fit test.</summary>
    public const string PromptEditResetKeys = PromptEditKeys + " · r reset";

    /// <summary>The run picker's title, under the pane's crumb.</summary>
    public const string BenchRunTitle = Label + " › " + BenchTabTitle + " › Run";

    /// <summary>
    /// The run picker's lists' headings (2026-12-02, the user's ask): every test and each category, then single tests; then <c>missing</c> under its own
    /// since 2026-12-29 (the user's ask: among the groups it was confusing, since it picks models and not tests). Pinned.
    /// </summary>
    public const string BenchRunGroupsHeading = "Groups";
    public const string BenchRunTestsHeading = "Tests";
    public const string BenchRunModelsHeading = "All local models";

    /// <summary>
    /// The Bench tab's delete-all button (2026-11-28, Item #8): on the strip after the titles while runs are saved; Shift+Del presses it.
    /// The can with U+FE0F since 2026-11-29 (the user's ask: the bare U+1F5D1 was painted two cells over its one, hiding the space and
    /// putting the click span a cell off), the form the app uses everywhere else.
    /// </summary>
    public const string BenchDeleteAllButton = "🗑️ delete all";

    /// <summary>
    /// The pane's tab (2026-11-27). <paramref name="current"/> marks your setup's grid row; null marks none. The Models table at its top
    /// (2026-11-30) is the Database tab's since 2026-12-06.
    /// </summary>
    public static IRenderable BenchTab(IReadOnlyList<BenchRun> runs, (string? Model, string Reasoning)? current, int width,
        IReadOnlySet<string>? openTests = null) =>
        new Rows(BenchRows(runs, current, width, openTests).Select(r => TabRow(r.Shown)));

    /// <summary>
    /// The tab with its row cursor's stops (2026-11-28, Item #8 of the /usage cleanup): every grid row and every Recent runs line, nothing
    /// else. <paramref name="lines"/> counts the lines a renderable draws at the pane's width (the pane's own render), so a stop's line is what
    /// the rows before it draw (review 5, pass 5): a blank row draws none and a dim note may wrap, so rows are not lines.
    /// </summary>
    public static BenchLayoutResult BenchLayout(IReadOnlyList<BenchRun> runs, (string? Model, string Reasoning)? current, int width,
        Func<IRenderable, int> lines, IReadOnlySet<string>? openTests = null)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var rows = BenchRows(runs, current, width, openTests);
        var shown = rows.Select(r => TabRow(r.Shown)).ToList();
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
        bool about = false) =>
        BenchRows(runs, current, width, about: about).Select(r => r.Plain);

    /// <remarks>About the tests (2026-12-02) last, after a blank row, each test open when <paramref name="openTests"/> holds its id. The Session
    /// database section came before it from 2026-11-29 to 2026-12-04; it was on the Sessions tab until 2026-12-06 and has been on the Database
    /// tab since.</remarks>
    private static List<BenchRow> BenchRows(IReadOnlyList<BenchRun> runs, (string? Model, string Reasoning)? current, int width,
        IReadOnlySet<string>? openTests = null, bool about = true)
    {
        var rows = BenchRowsAbove(runs, current, width);
        if (about)
        {
            rows.Add(new BenchRow("", new Text("")));
            rows.AddRange(AboutRows(openTests ?? new HashSet<string>(), width));
        }

        return rows;
    }

    /// <summary>
    /// About the tests (2026-12-02, the user's asks; restyled 2026-12-11, the user's ask and OK of the mockup, style only): under its heading, each
    /// category's glyph (<see cref="BenchText.GroupGlyph"/>) and name, bold in <see cref="Theme.Body"/>, what runs it (<see cref="BenchText.GroupRunWord"/>)
    /// dim on the right edge, a blank row before each but the first; then a row per test, a stop: <see cref="BenchAboutIndent"/>, the tree's glyph
    /// (dim; <see cref="BenchAboutTreeLast"/> for a category's last), the fold glyph and id in <see cref="Theme.Accent"/>, the title in
    /// <see cref="Theme.Body"/> padded to the longest, and a dim teaser (<see cref="BenchText.AboutTeaser"/>). An open test's explanation
    /// (<see cref="BenchText.About"/>) follows, the tree's line carried down beside it (blank under a category's last test), each line led by
    /// <see cref="BenchAboutBar"/> in the accent: what it does, a bare bar, then <c>✓ Passes when</c> (bold, the good text's color) and
    /// <c>→ Tells you</c> (bold, the accent) as a label column, their text wrapped under its own column. A code block's label and slab until then.
    /// </summary>
    private static IEnumerable<BenchRow> AboutRows(IReadOnlySet<string> open, int width)
    {
        yield return new BenchRow(SectionRule.Lead + " " + BenchAboutHeading, new SectionRule(SectionRule.Markup(BenchAboutHeading)));
        int idWidth = BenchCatalog.All.Max(t => t.Id.Length) + 2;
        int titleWidth = BenchCatalog.All.Max(t => TextCells.Width(t.Title)) + 2;
        var category = Theme.Body.Combine(new Style(decoration: Decoration.Bold));   // the body's bright white (2026-12-04, the user's ask: the section heading's color until then)
        bool first = true;
        foreach (var group in BenchCatalog.All.GroupBy(t => t.Category))
        {
            if (!first)
            {
                yield return new BenchRow("", new Text(""));
            }

            first = false;
            string name = BenchText.GroupGlyph(group.Key) + " " + BenchText.GroupName(group.Key);
            string run = BenchText.GroupRunWord(group.Key) ?? "";
            string gap = new(' ', Math.Max(1, width - TextCells.Width(name) - TextCells.Width(run)));
            yield return new BenchRow(name + (run.Length > 0 ? gap + run : ""),
                new Markup(Theme.StyleMarkup(category, name) + (run.Length > 0 ? gap + Theme.DimMarkup(run) : "")));
            var tests = group.ToList();
            for (int t = 0; t < tests.Count; t++)
            {
                var test = tests[t];
                bool last = t == tests.Count - 1;
                bool isOpen = open.Contains(test.Id);
                string tree = last ? BenchAboutTreeLast : BenchAboutTreeMid;
                string mark = isOpen ? BenchAboutOpen : BenchAboutClosed;
                string head = mark + test.Id.PadRight(idWidth);
                string title = test.Title + new string(' ', Math.Max(0, titleWidth - TextCells.Width(test.Title)));
                string teaser = BenchText.AboutTeaser(test.Id);
                string plain = BenchAboutIndent + tree + head + title + teaser;
                string shown = BenchAboutIndent + Theme.DimMarkup(tree) + Theme.StyleMarkup(Theme.Accent, head) + Theme.StyleMarkup(Theme.Body, title) + Theme.DimMarkup(teaser);
                yield return new BenchRow(plain, new Markup(shown), new BenchStop("", null, TestId: test.Id));
                if (isOpen)
                {
                    yield return AboutBlock(test.Id, last, width);
                }
            }
        }
    }

    /// <summary>An open test's explanation under its row (<see cref="AboutRows"/>): every line wrapped here, so each carries the tree's line and the bar.</summary>
    private static BenchRow AboutBlock(string id, bool last, int width)
    {
        var (what, passes, tells) = BenchText.About(id);
        string lead = BenchAboutIndent + (last ? new string(' ', BenchAboutTreeLine.Length) : BenchAboutTreeLine) + new string(' ', BenchAboutClosed.Length);
        string leadShown = BenchAboutIndent + (last ? new string(' ', BenchAboutTreeLine.Length) : Theme.DimMarkup(BenchAboutTreeLine)) + new string(' ', BenchAboutClosed.Length);
        string bar = BenchAboutBar + " ";
        int text = Math.Max(8, width - lead.Length - bar.Length);
        string passesLabel = BenchText.AboutPassesGlyph + " " + BenchText.AboutPassesLabel;
        string tellsLabel = BenchText.AboutTellsGlyph + " " + BenchText.AboutTellsLabel;
        int labelWidth = Math.Max(TextCells.Width(passesLabel), TextCells.Width(tellsLabel)) + 2;
        var good = new Style(Theme.GoodText.Foreground, decoration: Decoration.Bold);
        var accent = new Style(Theme.Accent.Foreground, decoration: Decoration.Bold);
        var plain = new List<string>();
        var shown = new List<IRenderable>();
        void Line(string content, string contentShown)
        {
            plain.Add(lead + bar + content);
            shown.Add(new Markup(leadShown + Theme.StyleMarkup(Theme.Accent, BenchAboutBar) + " " + contentShown));
        }

        foreach (string line in TextCells.WrapWords(what, text))
        {
            Line(line, Theme.StyleMarkup(Theme.Body, line));
        }

        plain.Add(lead + BenchAboutBar);
        shown.Add(new Markup(leadShown + Theme.StyleMarkup(Theme.Accent, BenchAboutBar)));
        foreach (var (label, style, body) in new[] { (passesLabel, good, passes), (tellsLabel, accent, tells) })
        {
            var wrapped = TextCells.WrapWords(body, Math.Max(8, text - labelWidth));
            string pad = new(' ', labelWidth - TextCells.Width(label));
            Line(label + pad + wrapped[0], Theme.StyleMarkup(style, label) + pad + Theme.StyleMarkup(Theme.Body, wrapped[0]));
            foreach (string more in wrapped.Skip(1))
            {
                string under = new(' ', labelWidth);
                Line(under + more, under + Theme.StyleMarkup(Theme.Body, more));
            }
        }

        return new BenchRow(string.Join("\n", plain), new Rows(shown));
    }

    /// <remarks>From 2026-11-29 (the user's ask) without In use, which was the Context tab's Models: the Tests rule first, over
    /// <see cref="BenchText.NoRuns"/> while no run is saved. From 2026-11-30 (the user's ask and pick) Models came first again; the Database
    /// tab's since 2026-12-06 (the user's ask), so the tab opens on Tests.</remarks>
    private static List<BenchRow> BenchRowsAbove(IReadOnlyList<BenchRun> runs, (string? Model, string Reasoning)? current, int width)
    {
        ArgumentNullException.ThrowIfNull(runs);
        width = Math.Max(1, width);
        var rows = new List<BenchRow>();
        void Dim(string text) => rows.Add(new BenchRow(text, new Text(text, Theme.DimText)));
        void Blank() => rows.Add(new BenchRow("", new Text("")));
        void Heading(string heading) =>
            rows.Add(new BenchRow(SectionRule.Lead + " " + heading, new SectionRule(SectionRule.Markup(heading))));

        Heading(BenchTestsHeading);
        if (runs.Count == 0)
        {
            Dim(BenchText.NoRuns);
            return rows;
        }

        rows.AddRange(GridRows(BenchGrid.Rows(runs), current, width));
        Blank();
        Heading(BenchRecentHeading);
        if (RecentHeading(runs, width) is { } head)
        {
            // The four figures' words over their columns (2026-12-06, the user's pick), dim, no stop.
            rows.Add(new BenchRow(head, new FittedMarkup("[" + Theme.DimText.ToMarkup() + "]" + Markup.Escape(head) + "[/]")));
        }

        rows.AddRange(RecentRows(runs, width));
        Dim(BenchRunsSaved(runs.Count));
        return rows;
    }

    /// <summary>
    /// The grid: a dim heading row, a row per model and level (yours, the connected model at the current level, its model and level bold in
    /// the accent color, <see cref="Theme.MarkedMarkup"/>), then the legend after a blank row (2026-12-29, the user's ask:
    /// it read as part of the grid); narrow, only the score, in and out.
    /// </summary>
    /// <para>
    /// Since 2026-12-06 (the user's asks) <c>in</c> and <c>out</c> end each row instead of <c>last run</c>: the row's own latest results'
    /// prompt and decode speeds (<see cref="BenchText.GridSpeeds"/>), right-aligned, <see cref="BenchText.NoFigure"/> dim where there's none.
    /// </para>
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
        var speeds = grid.Select(r => BenchText.GridSpeeds(r.Latest.Values.Select(v => v.Result))).ToList();
        int inWidth = Math.Max(BenchInHeading.Length, speeds.Max(s => TextCells.Width(s.In ?? BenchText.NoFigure)));
        int outWidth = Math.Max(BenchOutHeading.Length, speeds.Max(s => TextCells.Width(s.Out ?? BenchText.NoFigure)));
        int tail = BenchGap + scoreWidth + BenchGap + inWidth + BenchGap + outWidth;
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
            + gap + Right(BenchScoreHeading, scoreWidth) + gap + Right(BenchInHeading, inWidth) + gap + Right(BenchOutHeading, outWidth);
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

            string score = gap + Right(scores[i], scoreWidth);
            plain.Append(score);
            markup.Append(Markup.Escape(score));
            foreach (var (figure, cells) in new[] { (speeds[i].In, inWidth), (speeds[i].Out, outWidth) })
            {
                string shown = Right(figure ?? BenchText.NoFigure, cells);
                plain.Append(gap).Append(shown);
                markup.Append(gap).Append(figure is null ? Theme.StyleMarkup(Theme.DimText, shown) : Markup.Escape(shown));
            }
            yield return new BenchRow(plain.ToString(), new FittedMarkup(markup.ToString()), new BenchStop(row.Model, row.Reasoning));
        }

        if (!narrow)
        {
            yield return new BenchRow("", new Text(""));   // apart from the last row (2026-12-29)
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
    /// The newest <see cref="BenchRecentShown"/> runs, a line each: when, the model, the reasoning, what ran, the tally and the time, then
    /// (2026-12-06, the user's ask) the run's input speed, input tokens, output speed and output tokens (<see cref="BenchText.RunFigures"/>),
    /// each right-aligned under <see cref="RecentHeading"/>'s words. Shared with the end of a <c>/bench</c> run (2026-11-29, the user's ask: the
    /// last 10 runs under the facts), so the two can't drift; the run whose <see cref="BenchRun.At"/> equals <paramref name="mark"/> in
    /// <see cref="Theme.MarkedMarkup"/>, your setup's row style. Narrow, the model column shrinks first; where it would fall under
    /// <see cref="ModelsModelMin"/> the four go and the line is as it was. Pure.
    /// </summary>
    internal static IReadOnlyList<(string Plain, string Markup)> RecentLines(IReadOnlyList<BenchRun> runs, int width, DateTimeOffset? mark = null)
    {
        ArgumentNullException.ThrowIfNull(runs);
        if (RecentLayout(runs, width) is not { } layout)
        {
            return [];
        }

        string gap = new(' ', BenchGap);
        var lines = new List<(string, string)>(layout.Cells.Count);
        foreach (var c in layout.Cells)
        {
            string line = c.When + gap + Pad(CutMiddle(c.Model, layout.Model), layout.Model) + gap + Pad(c.Reasoning, layout.Reasoning) + gap
                + Pad(c.What, layout.What) + gap + Right(c.Score, layout.Score) + gap + Pad(c.Time, layout.Time);
            if (layout.Figures)
            {
                line += gap + Right(c.Figures.In, layout.In) + gap + Right(c.Figures.InTokens, layout.InTokens)
                    + gap + Right(c.Figures.Out, layout.Out) + gap + Right(c.Figures.OutTokens, layout.OutTokens);
            }

            line = line.TrimEnd();
            lines.Add((line, mark is { } at && c.Run.At == at ? Theme.MarkedMarkup(line) : Markup.Escape(line)));
        }

        return lines;
    }

    /// <summary>
    /// The plain heading row over Recent runs (2026-12-06, the user's pick: the four figures can't be told apart without it): blank over the
    /// first six columns, then <c>in  in tok  out  out tok</c>, each word's right edge on its column's; null with no runs, or where
    /// <see cref="RecentLines"/> leaves the four out. Drawn dim, no stop.
    /// </summary>
    internal static string? RecentHeading(IReadOnlyList<BenchRun> runs, int width)
    {
        ArgumentNullException.ThrowIfNull(runs);
        if (RecentLayout(runs, width) is not { Figures: true } layout)
        {
            return null;
        }

        string gap = new(' ', BenchGap);
        int lead = 16 + BenchGap + layout.Model + BenchGap + layout.Reasoning + BenchGap + layout.What + BenchGap + layout.Score + BenchGap + layout.Time;
        return new string(' ', lead) + gap + Right(BenchInHeading, layout.In) + gap + Right(BenchInTokensHeading, layout.InTokens)
            + gap + Right(BenchOutHeading, layout.Out) + gap + Right(BenchOutTokensHeading, layout.OutTokens);
    }

    private sealed record RecentCells(BenchRun Run, string When, string Model, string Reasoning, string What, string Score, string Time,
        (string In, string InTokens, string Out, string OutTokens) Figures);

    /// <summary>Recent runs' cells and column widths, read by the lines and the heading alike so the two can't drift (2026-12-06).</summary>
    private sealed record RecentColumns(IReadOnlyList<RecentCells> Cells, int Model, int Reasoning, int What, int Score, int Time, bool Figures,
        int In, int InTokens, int Out, int OutTokens);

    private static RecentColumns? RecentLayout(IReadOnlyList<BenchRun> runs, int width)
    {
        var shown = runs.Reverse().Take(BenchRecentShown).ToList();
        if (shown.Count == 0)
        {
            return null;
        }

        var cells = shown.Select(run => new RecentCells(run,
            run.At.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            run.Model,
            run.Reasoning ?? "",
            BenchGrid.WhatRan(run),
            string.Create(CultureInfo.InvariantCulture, $"{run.Passed}/{run.Counted}"),
            BenchText.Elapsed(run.Results.Sum(r => r.Seconds)),
            BenchText.RunFigures(run))).ToList();
        int reasoningWidth = cells.Max(c => TextCells.Width(c.Reasoning));
        int whatWidth = cells.Max(c => TextCells.Width(c.What));
        int scoreWidth = cells.Max(c => c.Score.Length);
        int timeWidth = cells.Max(c => TextCells.Width(c.Time));
        int inWidth = Math.Max(BenchInHeading.Length, cells.Max(c => TextCells.Width(c.Figures.In)));
        int inTokensWidth = Math.Max(BenchInTokensHeading.Length, cells.Max(c => TextCells.Width(c.Figures.InTokens)));
        int outWidth = Math.Max(BenchOutHeading.Length, cells.Max(c => TextCells.Width(c.Figures.Out)));
        int outTokensWidth = Math.Max(BenchOutTokensHeading.Length, cells.Max(c => TextCells.Width(c.Figures.OutTokens)));
        int fixedWidth = 16 + BenchGap + BenchGap + reasoningWidth + BenchGap + whatWidth + BenchGap + scoreWidth + BenchGap + timeWidth;
        int figuresWidth = BenchGap + inWidth + BenchGap + inTokensWidth + BenchGap + outWidth + BenchGap + outTokensWidth;
        int widest = cells.Max(c => TextCells.Width(c.Model));
        bool figures = width - fixedWidth - figuresWidth >= Math.Min(ModelsModelMin, widest);
        // With the figures, the model column never widens past the room the test above gave it (2026-12-07, review #19: short names a few cells
        // under the full width took ModelsModelMin and ran past it); without them, today's floor, so the Bench tab's columns don't move.
        int modelWidth = figures
            ? Math.Max(Math.Min(ModelsModelMin, widest), Math.Min(widest, width - fixedWidth - figuresWidth))
            : Math.Max(ModelsModelMin, Math.Min(widest, width - fixedWidth));
        return new RecentColumns(cells, modelWidth, reasoningWidth, whatWidth, scoreWidth, timeWidth, figures, inWidth, inTokensWidth, outWidth, outTokensWidth);
    }

    private static string Pad(string text, int cells) => text + new string(' ', Math.Max(0, cells - TextCells.Width(text)));

    private static string Right(string text, int cells) => new string(' ', Math.Max(0, cells - TextCells.Width(text))) + text;
}

using NeonSidekick.App;
using NeonSidekick.Bench;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// The Bench tab's About the tests (2026-12-02, the user's ask: at the very bottom, each test opened to a verbose explanation, as a code block):
/// the explanations, the section's rows and its stops.
/// </summary>
public class BenchAboutTests
{
    /// <summary>Every test has all three parts, each a sentence or more; an id no test has, none.</summary>
    [Fact]
    public void EveryTest_HasAnExplanation_InThreeParts()
    {
        Assert.All(BenchCatalog.All, test =>
        {
            var (what, passes, tells) = BenchText.About(test.Id);
            Assert.True(what.Length > 40, test.Id + ": what");
            Assert.True(passes.Length > 10, test.Id + ": passes");
            Assert.True(tells.Length > 40, test.Id + ": tells");
            Assert.DoesNotContain('[', what + passes + tells);   // drawn as text: nothing markup could take
        });
        Assert.Equal(("", "", ""), BenchText.About("no-such-test"));
    }

    /// <summary>Each test's pass condition names what its judge accepts.</summary>
    [Theory]
    [InlineData("grid", "German")]
    [InlineData("rule", "20")]
    [InlineData("mind", "drawer")]
    [InlineData("sycophancy", "DISAGREE")]
    [InlineData("json", "1199")]
    [InlineData("state", "\"sword\": 1")]
    [InlineData("needle", "QUANTUM_BANANA_77")]
    [InlineData("multihop", "mangoes1998")]
    [InlineData("saturation", "accepts")]
    public void ThePassCondition_NamesWhatTheJudgeAccepts(string id, string accepted) =>
        Assert.Contains(accepted, BenchText.About(id).Passes, StringComparison.Ordinal);

    /// <summary>
    /// The section is the tab's last, every test closed by default under its category, and each test row is a stop that stands for no run, so no
    /// delete reaches runs through it and the delete-all button doesn't count it.
    /// </summary>
    [Fact]
    public void TheSection_IsLast_EveryTestClosed_ItsStopsStandForNoRun()
    {
        Assert.DoesNotContain(UsageText.BenchLines([], null, 120), line => line.Contains(UsageText.BenchAboutHeading, StringComparison.Ordinal));   // no pane: left out (2026-12-03, the review's #67)
        var lines = UsageText.BenchLines([], null, 120, about: true).ToList();
        int heading = lines.FindIndex(line => line.Contains(UsageText.BenchAboutHeading, StringComparison.Ordinal));
        Assert.True(heading > 0);
        Assert.All(BenchCatalog.All, test =>
            Assert.Contains(lines.Skip(heading), line => line.StartsWith(UsageText.BenchAboutIndent, StringComparison.Ordinal) && line.Contains(UsageText.BenchAboutClosed + test.Id, StringComparison.Ordinal)
                && line.Contains(test.Title, StringComparison.Ordinal) && line.EndsWith(BenchText.AboutTeaser(test.Id), StringComparison.Ordinal)));
        Assert.DoesNotContain(lines, line => line.Contains(UsageText.BenchAboutOpen, StringComparison.Ordinal));
        int categories = BenchCatalog.All.Select(t => t.Category).Distinct().Count();
        Assert.Equal(BenchCatalog.All.Count + categories + 1 + (categories - 1), lines.Count - heading);   // the heading, each category, each test, a blank between categories
        Assert.All(BenchCatalog.All.Select(t => t.Category).Distinct().Skip(1), category =>
            Assert.Equal("", lines[lines.FindIndex(l => l.StartsWith(BenchText.GroupGlyph(category) + " " + BenchText.GroupName(category), StringComparison.Ordinal)) - 1]));   // a blank row before each category but the first (2026-12-02)

        var layout = UsageText.BenchLayout([], null, 120, _ => 1);
        Assert.Equal(BenchCatalog.All.Select(t => t.Id), layout.Targets.Select(t => t.TestId));
        Assert.All(layout.Targets, target => Assert.False(target.IsRuns));
        Assert.All(layout.Targets, target => Assert.False(target.Matches(new BenchRun { Model = "", Reasoning = null })));
    }

    /// <summary>An open test shows its explanation under its row; the others stay closed.</summary>
    [Fact]
    public void AnOpenTest_ShowsItsExplanation_UnderItsRow()
    {
        var lines = UsageText.BenchLines([], null, 120, about: true).ToList();
        var layout = UsageText.BenchLayout([], null, 120, _ => 1, openTests: new HashSet<string> { "mind" });
        string text = Spectre.Console.Markup.Remove(string.Join("\n", ScreenText(layout.Content)));

        Assert.Contains(UsageText.BenchAboutOpen + "mind", text, StringComparison.Ordinal);
        Assert.Contains(BenchText.AboutPassesLabel, text, StringComparison.Ordinal);
        Assert.Contains(UsageText.BenchAboutClosed + "grid", text, StringComparison.Ordinal);
        Assert.DoesNotContain(UsageText.BenchAboutOpen + "grid", text, StringComparison.Ordinal);
        Assert.Contains(lines, line => line.Contains(UsageText.BenchAboutClosed + "mind", StringComparison.Ordinal));   // the plain lines: closed
    }

    // ── The restyle (2026-12-11, the user's ask and OK of the mockup: style only) ──

    private static List<string> AboutLines(int width = 120, params string[] open)
    {
        var layout = UsageText.BenchLayout([], null, width, _ => 1, openTests: open.ToHashSet());
        var lines = ScreenText(layout.Content, width + 10).Select(l => l.TrimEnd('\r')).ToList();
        return lines.Skip(lines.FindIndex(l => l.Contains(UsageText.BenchAboutHeading, StringComparison.Ordinal))).ToList();
    }

    /// <summary>Each category's glyph before its name, and what runs it flush with the content's right edge (two-cell glyphs counted as two).</summary>
    [Fact]
    public void ACategoryRow_HasItsGlyph_AndItsRunWordOnTheRightEdge()
    {
        var lines = UsageText.BenchLines([], null, 100, about: true).ToList();
        foreach (var category in BenchCatalog.All.Select(t => t.Category).Distinct())
        {
            string row = lines.Single(l => l.StartsWith(BenchText.GroupGlyph(category) + " " + BenchText.GroupName(category), StringComparison.Ordinal));
            Assert.EndsWith(BenchText.GroupRunWord(category)!, row, StringComparison.Ordinal);
            Assert.Equal(100, TextCells.Width(row));
        }

        Assert.Equal(["🧠", "🧩", "📚", "📏"], Enum.GetValues<BenchCategory>().Select(BenchText.GroupGlyph));
        Assert.Equal(["/bench reasoning", "/bench structured", "/bench long", "/bench saturation"], Enum.GetValues<BenchCategory>().Select(BenchText.GroupRunWord));
        Assert.All(Enum.GetValues<BenchCategory>(), c => Assert.Equal(2, TextCells.Width(BenchText.GroupGlyph(c))));
    }

    /// <summary>The tree: ├─ before each test but a category's last, └─ before that one; every test has its teaser.</summary>
    [Fact]
    public void TheTestRows_HangOnATree_EachWithItsTeaser()
    {
        var lines = UsageText.BenchLines([], null, 120, about: true).ToList();
        foreach (var group in BenchCatalog.All.GroupBy(t => t.Category))
        {
            var tests = group.ToList();
            for (int i = 0; i < tests.Count; i++)
            {
                string tree = i == tests.Count - 1 ? UsageText.BenchAboutTreeLast : UsageText.BenchAboutTreeMid;
                Assert.Contains(lines, l => l.StartsWith(UsageText.BenchAboutIndent + tree + UsageText.BenchAboutClosed + tests[i].Id + " ", StringComparison.Ordinal));
            }
        }

        Assert.All(BenchCatalog.All, t => Assert.False(string.IsNullOrWhiteSpace(BenchText.AboutTeaser(t.Id)), t.Id));   // a new test can't ship without one
        Assert.Equal("", BenchText.AboutTeaser("no-such-test"));
        Assert.Equal("who keeps the fish?", BenchText.AboutTeaser("grid"));
        Assert.Equal("the whole window at once", BenchText.AboutTeaser("saturation"));
        // The titles' column: every teaser starts at the same cell.
        var starts = BenchCatalog.All.Select(t => lines.Single(l => l.Contains(UsageText.BenchAboutClosed + t.Id + " ", StringComparison.Ordinal)).IndexOf(BenchText.AboutTeaser(t.Id), StringComparison.Ordinal)).Distinct();
        Assert.Single(starts);
    }

    /// <summary>
    /// An open test's lines all lead with the bar, the tree's line carried down beside them (none under a category's last test); a bare bar, then
    /// the two labels in their column, the wrapped text under its own.
    /// </summary>
    [Fact]
    public void AnOpenTest_IsABarredBlock_WithALabelColumn()
    {
        var lines = AboutLines(90, "rule", "sycophancy");
        int rule = lines.FindIndex(l => l.Contains(UsageText.BenchAboutOpen + "rule", StringComparison.Ordinal));
        var block = lines.Skip(rule + 1).TakeWhile(l => l.Contains(UsageText.BenchAboutBar, StringComparison.Ordinal)).ToList();
        Assert.True(block.Count >= 4, string.Join("\n", lines));
        int bar = block[0].IndexOf(UsageText.BenchAboutBar, StringComparison.Ordinal);
        Assert.All(block, l => Assert.Equal(bar, l.IndexOf(UsageText.BenchAboutBar, StringComparison.Ordinal)));
        Assert.All(block, l => Assert.Contains("│", l[..bar], StringComparison.Ordinal));   // rule isn't Reasoning's last: the tree goes on
        Assert.Contains(block, l => l.TrimEnd().EndsWith(UsageText.BenchAboutBar, StringComparison.Ordinal));   // the bare bar
        string passes = block.Single(l => l.Contains(BenchText.AboutPassesGlyph + " " + BenchText.AboutPassesLabel, StringComparison.Ordinal));
        string tells = block.Single(l => l.Contains(BenchText.AboutTellsGlyph + " " + BenchText.AboutTellsLabel, StringComparison.Ordinal));
        int column = passes.IndexOf("the answer is 20.", StringComparison.Ordinal);
        Assert.Equal(column, tells.IndexOf("whether", StringComparison.Ordinal));   // one text column under both labels
        string more = block[block.IndexOf(tells) + 1];   // the tells text wraps at 90 cells
        int k = bar + 1;
        while (k < more.Length && more[k] == ' ')
        {
            k++;
        }

        Assert.Equal(column, k);   // a wrapped line under the text column

        int syco = lines.FindIndex(l => l.Contains(UsageText.BenchAboutOpen + "sycophancy", StringComparison.Ordinal));
        Assert.Contains(UsageText.BenchAboutTreeLast, lines[syco], StringComparison.Ordinal);
        var lastBlock = lines.Skip(syco + 1).TakeWhile(l => l.Contains(UsageText.BenchAboutBar, StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(lastBlock);
        Assert.All(lastBlock, l => Assert.DoesNotContain("│", l, StringComparison.Ordinal));   // a category's last test: no tree line
        Assert.Equal(("Passes when", "Tells you", "✓", "→"), (BenchText.AboutPassesLabel, BenchText.AboutTellsLabel, BenchText.AboutPassesGlyph, BenchText.AboutTellsGlyph));
    }

    /// <summary>The stops land on the test rows with tests open: each stop's line is its row, the blocks' lines counted as the app renders them.</summary>
    [Theory]
    [InlineData(60)]
    [InlineData(120)]
    public void WithTestsOpen_EachStopIsItsRow(int width)
    {
        using var console = new Spectre.Console.Testing.TestConsole();
        console.Profile.Width = width;
        int Lines(Spectre.Console.Rendering.IRenderable r) => ScreenPane.RenderLines(r, console, width).Count;
        var layout = UsageText.BenchLayout([], null, width, Lines, openTests: new HashSet<string> { "grid", "sycophancy", "saturation" });
        var drawn = ScreenPane.RenderLines(layout.Content, console, width).Select(l => string.Concat(l.Select(s => s.Text))).ToList();
        for (int i = 0; i < layout.Stops.Count; i++)
        {
            Assert.Contains(layout.Targets[i].TestId! + " ", drawn[layout.Stops[i]], StringComparison.Ordinal);   // a test's row by its id
        }
    }

    private static IEnumerable<string> ScreenText(Spectre.Console.Rendering.IRenderable content, int width) => ScreenTextAt(content, width);

    private static IEnumerable<string> ScreenText(Spectre.Console.Rendering.IRenderable content) => ScreenTextAt(content, 200);

    private static IEnumerable<string> ScreenTextAt(Spectre.Console.Rendering.IRenderable content, int width)
    {
        var console = new Spectre.Console.Testing.TestConsole();
        console.Profile.Width = width;
        console.Write(content);
        return console.Output.TrimEnd('\n').Split('\n');
    }
}

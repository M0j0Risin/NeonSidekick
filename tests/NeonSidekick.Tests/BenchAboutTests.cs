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
            Assert.Contains(lines.Skip(heading), line => line.StartsWith(UsageText.BenchAboutIndent + UsageText.BenchAboutClosed + test.Id, StringComparison.Ordinal) && line.EndsWith(test.Title, StringComparison.Ordinal)));
        Assert.DoesNotContain(lines, line => line.StartsWith(UsageText.BenchAboutIndent + UsageText.BenchAboutOpen, StringComparison.Ordinal));
        int categories = BenchCatalog.All.Select(t => t.Category).Distinct().Count();
        Assert.Equal(BenchCatalog.All.Count + categories + 1 + (categories - 1), lines.Count - heading);   // the heading, each category, each test, a blank between categories
        Assert.All(BenchCatalog.All.Select(t => BenchText.GroupName(t.Category)).Distinct().Skip(1), name =>
            Assert.Equal("", lines[lines.IndexOf(name) - 1]));   // a blank row before each category but the first (2026-12-02)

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
        Assert.Contains(lines, line => line.StartsWith(UsageText.BenchAboutIndent + UsageText.BenchAboutClosed + "mind", StringComparison.Ordinal));   // the plain lines: closed
    }

    private static IEnumerable<string> ScreenText(Spectre.Console.Rendering.IRenderable content)
    {
        var console = new Spectre.Console.Testing.TestConsole();
        console.Profile.Width = 200;
        console.Write(content);
        return console.Output.Split('\n');
    }
}

using System.Globalization;
using System.Text.RegularExpressions;
using NeonSidekick.App;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/usage context</c> (2026-11-01, feature idea #1): the pane opens on the Context tab; without a pane its lines print alone, while a bare
/// <c>/usage</c> prints them before the trend and the scopes (after the Statistics lines until the merge, 2026-11-27); a group switched off leaves the tab and the estimate falls by its tools; any other
/// word is the usage error; typing <c>/usage </c> offers <c>context</c>.
/// </summary>
public partial class ChatScreenTests
{
    /// <summary>
    /// The <c>/usage</c> pane's title row: its label, then the five tabs (one tab, the label alone, until the Context tab on 2026-11-01; two until
    /// /sys' Prompt and Tools tabs and the new Skills tab came on 2026-11-07; five until the Models tab on 2026-11-21; six until Statistics and
    /// Context merged on 2026-11-27; Context, Bench and Automata since 2026-11-28, Items #6 and #19 of the /usage cleanup, the prompt's tabs
    /// Automata's sub-tabs; Sessions since 2026-12-04; Database between Sessions and Bench since 2026-12-06).
    /// </summary>
    private static string UsagePaneTitle => UsageText.Label + " │ " + UsageText.ContextTabTitle + " · " + UsageText.SessionsTabTitle + " · " + UsageText.DatabaseTabTitle + " · " + UsageText.BenchTabTitle + " · " + UsageText.AutomataTabTitle + " ";

    /// <summary>The root strip on Prompt or Project, whose source toggle (2026-11-29, Item #25) follows the titles.</summary>
    private static string UsagePaneTitleWithSource => UsagePaneTitle + InfoPane.ToggleSeparator + " " + UsageText.SourceToggleTitle + " ";

    /// <summary>The root strip on the Prompt tab (2026-12-12, /sys folded in): the source toggle, then its three edit buttons.</summary>
    private static string UsagePromptPaneTitle => UsagePaneTitleWithSource
        + string.Concat(new[] { UsageText.PromptPersonaButton, UsageText.PromptRulesButton, UsageText.PromptVoiceButton }.Select(b => InfoPane.ToggleSeparator + " " + b + " "));

    /// <summary>The strip on the Sessions tab (2026-12-04): its 📁 here button after the tabs.</summary>
    private static string UsageSessionsPaneTitle => UsagePaneTitle + InfoPane.ToggleSeparator + " " + UsageText.SessionsHereButton + " ";

    /// <summary>
    /// Automata's second strip (2026-11-28, Item #19 of the /usage cleanup), as drawn at the tests' 240 columns with <paramref name="active"/>
    /// (0 Prompt, 1 Tools, 2 Skills, 3 Memory since Item #9, 4 Project since Item #18) lit: the row right under <see cref="UsagePaneTitle"/>'s while a sub-tab shows.
    /// </summary>
    private static string UsageSubStrip(int active) => Spectre.Console.Markup.Remove(InfoPane.SubStripRows(UsageText.Label,
        [SystemPromptSummary.PromptTabTitle, SystemPromptSummary.ToolsTabTitle, SystemPromptSummary.SkillsTabTitle, SystemPromptSummary.MemoryTabTitle, SystemPromptSummary.ProjectTabTitle], active, 240)[0]);   // Project since Item #18

    [Fact]
    public async Task WithGeometry_UsageContext_OpensOnTheContextTab()
    {
        _settings.Update(d => { d.TtsOutput = false; d.MenuMaxHeight = "full"; });
        _console.Profile.Height = 80;
        _geometry = new ScreenGeometry(() => null);
        PushLine("/usage context");
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(UsageText.PromptLabel, output, StringComparison.Ordinal);
        Assert.Contains(UsageText.NothingSentYet, output, StringComparison.Ordinal);
        Assert.Contains(UsageText.NothingCounted, output, StringComparison.Ordinal);   // one tab since the merge (2026-11-27): the breakdown, then the tokens
    }

    [Fact]
    public async Task UsageContext_WithoutThePane_PrintsTheContextLinesAlone()
    {
        _settings.Update(d => d.TtsOutput = false);
        PushLine("/usage context");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("  · Context: ~", output, StringComparison.Ordinal);
        Assert.Contains("  · prompt: ~", output, StringComparison.Ordinal);
        Assert.DoesNotContain(UsageText.NothingCounted, output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Usage_WithoutThePane_PrintsTheBreakdown_ThenTheScopes()
    {
        _settings.Update(d => d.TtsOutput = false);
        PushLine("/usage");
        PushLine("/exit");

        string output = await RunAsync();

        // The tab's order since the merge (2026-11-27): the breakdown, then the scopes.
        int statistics = output.IndexOf(UsageText.NothingCounted, StringComparison.Ordinal);
        int context = output.IndexOf("  · prompt: ~", StringComparison.Ordinal);
        Assert.True(context >= 0 && statistics > context);
    }

    [Fact]
    public async Task UsageContext_AGroupSwitchedOff_LeavesTheTab_AndTheEstimateFallsByItsTools()
    {
        _settings.Update(d => d.TtsOutput = false);
        PushLine("/usage context");
        PushLine("/memory off");
        PushLine("/usage context");
        PushLine("/exit");

        string output = await RunAsync();

        var totals = Regex.Matches(output, @"  · Context: ~([\d,]+) tokens").Select(m => long.Parse(m.Groups[1].Value, NumberStyles.AllowThousands, CultureInfo.InvariantCulture)).ToList();
        Assert.Equal(2, totals.Count);
        var memory = Regex.Match(output, @"  ·   Memory: ~(\d+)");
        Assert.True(memory.Success);
        Assert.Single(Regex.Matches(output, @"  ·   Memory: "));   // gone the second time
        Assert.True(totals[1] <= totals[0] - long.Parse(memory.Groups[1].Value, CultureInfo.InvariantCulture));   // its tools, and its prompt section too
    }

    [Fact]
    public async Task Usage_AnyOtherWord_IsTheUsageError()
    {
        _settings.Update(d => d.TtsOutput = false);
        PushLine("/usage reset");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(UsageText.UsageError, output, StringComparison.Ordinal);
    }

    /// <summary>
    /// <c>/usage prompt</c> without a pane (2026-11-08, the review: each word on its own, so a wrong tab or a fall-through to the
    /// Statistics lines would fail): the Prompt lines alone, no tool and no skills heading.
    /// </summary>
    [Fact]
    public async Task Usage_WithoutThePane_Prompt_PrintsThePromptAlone()
    {
        _settings.Update(d => d.TtsOutput = false);
        PushLine("/usage prompt");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("  · Persona — default", output, StringComparison.Ordinal);
        Assert.DoesNotContain("  · Files (", output, StringComparison.Ordinal);
        Assert.DoesNotContain("  · Skills — ", output, StringComparison.Ordinal);
        Assert.DoesNotContain(UsageText.NothingCounted, output, StringComparison.Ordinal);
    }

    /// <summary><c>/usage tools</c> without a pane (2026-11-08, the review): the tool lines alone.</summary>
    [Fact]
    public async Task Usage_WithoutThePane_Tools_PrintsTheToolsAlone()
    {
        _settings.Update(d => d.TtsOutput = false);
        PushLine("/usage tools");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("  · Files (20)", output, StringComparison.Ordinal);
        Assert.DoesNotContain("  · Persona — ", output, StringComparison.Ordinal);
        Assert.DoesNotContain("  · Skills — ", output, StringComparison.Ordinal);
        Assert.DoesNotContain(UsageText.NothingCounted, output, StringComparison.Ordinal);
    }

    /// <summary><c>/usage skills</c> without a pane (2026-11-08, the review: no test typed it): the heading, the block's directive and the line, nothing else.</summary>
    [Fact]
    public async Task Usage_WithoutThePane_Skills_PrintsTheSkillsAlone()
    {
        _settings.Update(d => d.TtsOutput = false);
        PushLine("/usage skills");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("  · Skills — on, none installed", output, StringComparison.Ordinal);
        Assert.Contains("  ·   " + Skills.SkillsPrompt.DirectiveWithoutSkills[..60], output, StringComparison.Ordinal);
        Assert.Contains("  ·   " + SystemPromptSummary.NoSkillsLine, output, StringComparison.Ordinal);
        Assert.DoesNotContain("  · Persona — ", output, StringComparison.Ordinal);
        Assert.DoesNotContain("  · Files (", output, StringComparison.Ordinal);
        Assert.DoesNotContain(UsageText.NothingCounted, output, StringComparison.Ordinal);
    }

    /// <summary><c>/usage skills</c> with the pane (2026-11-08, the review): it opens on the Skills tab, not the Prompt tab.</summary>
    [Fact]
    public async Task Usage_WithGeometry_Skills_OpensOnTheSkillsTab()
    {
        _settings.Update(d => { d.TtsOutput = false; d.MenuMaxHeight = "full"; });
        _console.Profile.Height = 80;
        _geometry = new ScreenGeometry(() => null);
        PushLine("/usage skills");
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(HeadingRow("── Skills ── on, none installed"), output, StringComparison.Ordinal);
        Assert.DoesNotContain(HeadingRow("── Persona ── default"), output, StringComparison.Ordinal);
        Assert.DoesNotContain(UsageText.NothingCounted, output, StringComparison.Ordinal);
    }

    [Fact]
    public void Usage_ArgumentList_OffersContext()
    {
        var sources = new ChatScreen.ArgumentSources(() => [], "default", [], _ => [], _ => new Files.MentionResult(Files.FileOutcome.Ok, [], false), _ => new Files.MentionResult(Files.FileOutcome.Ok, [], false));

        Assert.Equal(
        [
            new CompletionItem(UsageText.ContextWord, UsageText.ContextWordNote),
            new CompletionItem(UsageText.SessionsWord, UsageText.SessionsWordNote),   // 2026-12-04, /sessions folded in
            new CompletionItem(UsageText.DatabaseWord, UsageText.DatabaseWordNote),   // 2026-12-06, the Database tab
            new CompletionItem(UsageText.BenchWord, UsageText.BenchWordNote),   // 2026-11-27; second since 2026-11-28
            new CompletionItem(UsageText.AutomataWord, UsageText.AutomataWordNote),   // the root over the prompt's tabs (2026-11-28)
            new CompletionItem(UsageText.PromptWord, UsageText.PromptWordNote),   // the three from /sys in tab order (2026-11-07)
            new CompletionItem(UsageText.ToolsWord, UsageText.ToolsWordNote),
            new CompletionItem(UsageText.SkillsWord, UsageText.SkillsWordNote),
            new CompletionItem(UsageText.MemoryWord, UsageText.MemoryWordNote),   // 2026-11-28, Item #9
            new CompletionItem(UsageText.ProjectWord, UsageText.ProjectWordNote),   // 2026-11-28, Item #18
            new CompletionItem(UsageText.SyspromptWord, UsageText.SyspromptWordNote),   // 2026-11-23
            new CompletionItem("persona", ChatScreen.SysFileNote("persona.md")),   // the prompt files, from /sys (2026-12-12)
            new CompletionItem("operata", ChatScreen.SysFileNote("operata.md")),
            new CompletionItem("vocalia", ChatScreen.SysFileNote("vocalia.md")),
        ], ChatScreen.ArgumentItems("/usage", "", sources));
        Assert.Single(ChatScreen.ArgumentItems("/usage", "co", sources));
        Assert.Equal([UsageText.DatabaseWord], ChatScreen.ArgumentItems("/usage", "d", sources).Select(i => i.Text));
        Assert.Equal(UsageText.DatabaseTabIndex, ChatScreen.UsageTab("database"));
        Assert.Equal([UsageText.SessionsWord, UsageText.SkillsWord, UsageText.SyspromptWord], ChatScreen.ArgumentItems("/usage", "s", sources).Select(i => i.Text));
        // After sessions, /sessions' own words, the line kept as typed (2026-12-04).
        Assert.Contains(ChatScreen.ArgumentItems("/usage", "sessions h", sources), i => i.Text == UsageText.SessionsWord + " here");
        Assert.Empty(ChatScreen.ArgumentItems("/usage", "x", sources));
    }

    /// <summary>
    /// Automata (2026-11-28, Item #19 of the /usage cleanup): <c>/usage automata</c> opens on Prompt under the second strip; → from Bench lands
    /// on Prompt; Tab from Bench lands on Automata's sub-tab shown last.
    /// </summary>
    [Fact]
    public async Task WithGeometry_UsageAutomata_OpensOnPrompt_AndTheKeysReachItFromBench()
    {
        _settings.Update(d => { d.TtsOutput = false; d.MenuMaxHeight = "full"; });
        _console.Profile.Height = 150;
        _geometry = new ScreenGeometry(() => null);
        PushLine("/usage automata");
        _console.Input.PushKey(Keys.Escape);
        PushLine("/usage bench");
        _console.Input.PushKey(Keys.Right);
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        int first = output.IndexOf(Titled(UsagePromptPaneTitle) + "\n" + UsageSubStrip(0), StringComparison.Ordinal);
        Assert.True(first >= 0);
        Assert.Contains(HeadingRow("── Persona ── default"), output[first..], StringComparison.Ordinal);
        int bench = output.IndexOf("/usage bench", first, StringComparison.Ordinal);
        Assert.True(output.IndexOf(Titled(UsagePromptPaneTitle) + "\n" + UsageSubStrip(0), bench, StringComparison.Ordinal) > bench);   // → from Bench: Prompt
    }

    /// <summary><c>/usage automata</c> with no pane (review 11, pass 6): every sub-tab's lines, each under its title, in strip order.</summary>
    [Fact]
    public async Task Usage_WithoutThePane_Automata_PrintsEverySubTab_InOrder()
    {
        _settings.Update(d => d.TtsOutput = false);
        PushLine("/usage automata");
        PushLine("/exit");

        string output = await RunAsync();

        string[] titles = [SystemPromptSummary.PromptTabTitle, SystemPromptSummary.ToolsTabTitle, SystemPromptSummary.SkillsTabTitle, SystemPromptSummary.MemoryTabTitle, SystemPromptSummary.ProjectTabTitle];
        int at = 0;
        foreach (string title in titles)
        {
            int next = output.IndexOf(UsageText.AutomataTabTitle + " › " + title, at, StringComparison.Ordinal);
            Assert.True(next >= at, title);
            at = next;
        }
    }
}

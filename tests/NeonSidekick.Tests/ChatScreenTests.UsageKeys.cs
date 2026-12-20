using NeonSidekick.App;
using NeonSidekick.Llm;
using NeonSidekick.Mcp;
using NeonSidekick.Sessions;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/usage</c> › Context's row cursor (2026-11-27, the user's ask): the pane opens with the cursor on the first tool group (Files in this
/// rig, the largest); Space switches a group's on/off from the row, or says why it can't; Enter on Tools, History and Thinking opens where the
/// row is changed and comes back to the same row, and since 2026-11-28 (Item #1 of the /usage cleanup) on a group, the System prompt or the
/// Off row opens it in place. Without the pane, the trend prints after two replies, never under <c>/usage context</c>, and <c>/clear</c> ends it.
/// </summary>
public partial class ChatScreenTests
{
    /// <summary>The cursor's line on the Context tab: the stop pointer, then a closed group's mark and label under the Tools row (2026-11-28).</summary>
    private static string CursorOn(string label) => InfoPane.StopPointer + UsageText.CollapsedMark + " " + label + " ";

    /// <summary>The cursor on an open group (2026-11-28).</summary>
    private static string CursorOnOpen(string label) => InfoPane.StopPointer + UsageText.ExpandedMark + " " + label + " ";

    /// <summary>The cursor on a group with no mark: switched off during the visit, it doesn't open.</summary>
    private static string CursorOnPlain(string label) => InfoPane.StopPointer + "  " + label + " ";

    /// <summary>The cursor on a tool row under an open group (2026-11-28): one sub-indent more.</summary>
    private static string CursorOnTool(string name) => InfoPane.StopPointer + "    " + name + " ";

    /// <summary>From Files to the resources group in its rig: past the ten other groups (the server's own row, smaller, after it).</summary>
    private const int ResourcesDowns = 12;   // the Commands group since 2026-12-13

    /// <summary>From Files to the Off row (2026-11-28): past the eleven other groups (Commands since 2026-12-13). Eight groups are off in this rig, each by its switch alone.</summary>
    private const int OffDowns = 12;   // the Commands group since 2026-12-13

    /// <summary>From Files to History: past the eleven other groups and the Off row (2026-11-28).</summary>
    private const int HistoryDowns = 13;

    /// <summary>The hint on Files, where the Context tab's cursor starts (2026-11-28, Item #3: the hint follows the cursor's row).</summary>
    private static readonly string FilesHint = InfoPane.StopsHint(UsageText.KeySwitch + " · " + UsageText.KeyExpand);

    /// <summary>From Files to History under a reply: past the twelve groups and the Off row (the reply's tools the same).</summary>
    private const int HistoryDownsMidTurn = 13;

    private void UsagePane()
    {
        _settings.Update(d => { d.TtsOutput = false; d.MenuMaxHeight = "full"; });
        _console.Profile.Height = 80;
        _geometry = new ScreenGeometry(() => null);
    }

    [Fact]
    public async Task UsagePane_OpensWithTheCursorOnTheFirstGroup_AndSpaceSwitchesItOff_ThenOn()
    {
        UsagePane();
        // Both in one visit: a group already off at the open isn't listed, so a second visit would open on the next group.
        PushLine("/usage");
        _console.Input.PushKey(Keys.Char(' '));
        _console.Input.PushKey(Keys.Char(' '));
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        bool sawOff = false;
        _settings.Changed += d => sawOff |= !d.FileTools;
        string output = await RunAsync();

        Assert.Contains(CursorOn("Files"), output, StringComparison.Ordinal);
        Assert.True(sawOff);                       // the first Space saved it off
        Assert.True(_settings.Current.FileTools);  // the second back on
        // Off during the visit: the row stays at its place, unmarked (it doesn't open), its note the one word.
        Assert.Matches(System.Text.RegularExpressions.Regex.Escape(CursorOnPlain("Files")) + @"\s+~[\d.,k]+\s+" + UsageText.GroupOff, output);
    }

    [Fact]
    public async Task UsagePane_SpaceOnShell_SaysItHasMoreThanOnAndOff_AndChangesNothing()
    {
        UsagePane();
        // Skills off, so it isn't listed (2026-12-07): its size and Shell's are a few tokens apart, and Shell's follows the shells installed, so
        // their order could flip from one machine to the next.
        _settings.Update(d => d.AgentSkills = false);
        var before = _settings.Current.ShellCommandPolicy;
        PushLine("/usage");
        _console.Input.PushKey(Keys.Down);
        _console.Input.PushKey(Keys.Down);
        _console.Input.PushKey(Keys.Down);   // Files, GitLib, Web, Shell
        _console.Input.PushKey(Keys.Char(' '));
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(CursorOn("Shell"), output, StringComparison.Ordinal);
        Assert.Contains(UsageText.NotASwitchNotice("Shell"), output, StringComparison.Ordinal);
        // On the pane's status line too (2026-11-28, Item #5), right under the strip, where the pane doesn't cover it.
        Assert.Contains(Titled(UsagePaneTitle) + "\n" + Spectre.Console.Markup.Remove(TranscriptRenderer.NoticeMarkup(UsageText.NotASwitchNotice("Shell"))), output, StringComparison.Ordinal);
        Assert.Equal("Shell has more than on and off; set it in /tools", UsageText.NotASwitchNotice("Shell"));
        Assert.Equal("Clock has no switch of its own; see /tools", UsageText.NoSwitchNotice("Clock", UsageText.ToolsCommand));
        Assert.Equal(before, _settings.Current.ShellCommandPolicy);
    }

    /// <summary>
    /// Enter on Files (2026-11-28, Item #1 of the /usage cleanup; it opened /tools › Files until then) opens it in place: its tools under it,
    /// the pane still open, the cursor on Files; Enter again closes it.
    /// </summary>
    [Fact]
    public async Task UsagePane_EnterOnFiles_OpensItInPlace_AndEnterAgainClosesIt()
    {
        UsagePane();
        PushLine("/usage");
        _console.Input.PushKey(Keys.Enter);
        _console.Input.PushKey(Keys.Enter);
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        int open = output.IndexOf(CursorOnOpen("Files"), StringComparison.Ordinal);
        Assert.True(open > 0);
        Assert.Contains("      " + Llm.Tools.SearchFilesTool.ToolName + " ", output[open..], StringComparison.Ordinal);   // a tool row, one sub-indent in
        Assert.Contains(CursorOn("Files"), output[open..], StringComparison.Ordinal);   // closed again
        Assert.True(_settings.Current.FileTools);   // nothing switched
    }

    /// <summary>
    /// Space on a tool row (2026-11-28) switches that tool in /tools' list: the row stays where it was, dimmed off (the first order holds, so
    /// the cursor keeps it), and Space again brings the same tool back.
    /// </summary>
    [Fact]
    public async Task UsagePane_SpaceOnAToolRow_SwitchesThatTool_AndTheRowKeepsItsPlace()
    {
        UsagePane();
        PushLine("/usage");
        _console.Input.PushKey(Keys.Enter);
        _console.Input.PushKey(Keys.Down);        // the largest tool, which off would sort last
        _console.Input.PushKey(Keys.Char(' '));
        _console.Input.PushKey(Keys.Char(' '));
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        bool sawOff = false;
        _settings.Changed += d => sawOff |= d.ToolsDisabled.Contains(Llm.Tools.SearchFilesTool.ToolName);
        string output = await RunAsync();

        Assert.True(sawOff);
        Assert.Empty(_settings.Current.ToolsDisabled);   // the same tool back on
        Assert.Matches(System.Text.RegularExpressions.Regex.Escape(CursorOnTool(Llm.Tools.SearchFilesTool.ToolName)) + @"\s+~[\d.,k]+\s+" + UsageText.GroupOff, output);
        Assert.Contains(ToolsText.FlippedNotice(Llm.Tools.SearchFilesTool.ToolName, false), output, StringComparison.Ordinal);
    }

    /// <summary>A tool switched off in /tools before the visit is listed last, dimmed off, and Space turns it on (2026-11-28).</summary>
    [Fact]
    public async Task UsagePane_AToolOffBeforeTheVisit_IsListedLast_AndSpaceTurnsItOn()
    {
        UsagePane();
        _settings.Update(d => d.ToolsDisabled = [Llm.Tools.SearchFilesTool.ToolName]);
        PushLine("/usage");
        _console.Input.PushKey(Keys.Enter);
        for (int i = 0; i < 20; i++)
        {
            _console.Input.PushKey(Keys.Down);   // past Files' nineteen tools offered, onto the one off
        }

        _console.Input.PushKey(Keys.Char(' '));
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(CursorOnTool(Llm.Tools.SearchFilesTool.ToolName), output, StringComparison.Ordinal);
        Assert.Empty(_settings.Current.ToolsDisabled);
    }

    /// <summary>Enter on a tool row closes its group, the cursor on the group (2026-11-28): Space then switches the group.</summary>
    [Fact]
    public async Task UsagePane_EnterOnAToolRow_ClosesItsGroup_TheCursorOnTheGroup()
    {
        UsagePane();
        PushLine("/usage");
        _console.Input.PushKey(Keys.Enter);
        _console.Input.PushKey(Keys.Down);
        _console.Input.PushKey(Keys.Down);
        _console.Input.PushKey(Keys.Enter);
        _console.Input.PushKey(Keys.Char(' '));
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.False(_settings.Current.FileTools);   // Space landed on Files
        Assert.Empty(_settings.Current.ToolsDisabled);
    }

    /// <summary>A group switched off with Space closes and doesn't open again until it is back on (2026-11-28).</summary>
    [Fact]
    public async Task UsagePane_AGroupSwitchedOff_ClosesAndDoesntOpen()
    {
        UsagePane();
        PushLine("/usage");
        _console.Input.PushKey(Keys.Enter);        // open
        _console.Input.PushKey(Keys.Char(' '));    // off: closed
        _console.Input.PushKey(Keys.Enter);        // nothing
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        int off = output.LastIndexOf(CursorOnPlain("Files"), StringComparison.Ordinal);
        Assert.True(off > 0);
        Assert.DoesNotContain(CursorOnOpen("Files"), output[off..], StringComparison.Ordinal);
        Assert.False(_settings.Current.FileTools);
    }

    /// <summary>
    /// The System prompt opens into its sections (2026-11-28; Enter showed the Prompt tab until then), and Enter on a section shows the
    /// Prompt tab, the pane still open; back on Context the row is still open.
    /// </summary>
    [Fact]
    public async Task UsagePane_EnterOnTheSystemPromptRow_OpensItsSections_AndASectionShowsThePromptTab()
    {
        UsagePane();
        PushLine("/usage");
        _console.Input.PushKey(Keys.Up);
        _console.Input.PushKey(Keys.Up);     // Tools, then System prompt
        _console.Input.PushKey(Keys.Enter);  // open: Operata, Persona, Memory, Skills
        _console.Input.PushKey(Keys.Down);
        _console.Input.PushKey(Keys.Down);   // Persona
        _console.Input.PushKey(Keys.Enter);
        _console.Input.PushKey(Keys.Left);
        _console.Input.PushKey(Keys.Left);
        _console.Input.PushKey(Keys.Left);
        _console.Input.PushKey(Keys.Left);   // Prompt under System since 2026-11-28 (Item #19): ← walks every leaf, Bench, Database (2026-12-06), Sessions (2026-12-04), then Context
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(InfoPane.StopPointer + UsageText.PromptLabel + " " + UsageText.ExpandedMark, output, StringComparison.Ordinal);
        int persona = output.IndexOf(InfoPane.StopPointer + "  Persona ", StringComparison.Ordinal);
        Assert.True(persona > 0);
        int tab = output.IndexOf(HeadingRow("── Persona ── default"), persona, StringComparison.Ordinal);
        Assert.True(tab > 0);   // the Prompt tab's own section
        Assert.Contains(UsageText.PromptLabel + " " + UsageText.ExpandedMark, output[tab..], StringComparison.Ordinal);   // still open
    }

    /// <summary>Enter on the System prompt's Skills section shows the Skills tab (2026-11-28): the Prompt tab leaves the catalog out.</summary>
    [Fact]
    public async Task UsagePane_EnterOnTheSkillsSection_ShowsTheSkillsTab()
    {
        UsagePane();
        PushLine("/usage");
        _console.Input.PushKey(Keys.Up);
        _console.Input.PushKey(Keys.Up);
        _console.Input.PushKey(Keys.Enter);
        for (int i = 0; i < 4; i++)
        {
            _console.Input.PushKey(Keys.Down);   // Operata, Persona, Memory, Skills
        }

        _console.Input.PushKey(Keys.Enter);
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        int skills = output.IndexOf(InfoPane.StopPointer + "  " + SystemPromptSummary.SkillsLabel + " ", StringComparison.Ordinal);
        Assert.True(skills > 0);
        Assert.Contains(SectionRule.Lead + " " + SystemPromptSummary.SkillsLabel + " " + SectionRule.Lead + " ", output[skills..], StringComparison.Ordinal);   // the Skills tab's heading
    }

    /// <summary>Enter on the System prompt's Memory section shows the Memory tab (2026-11-28, Item #9): the Prompt tab leaves the section out.</summary>
    [Fact]
    public async Task UsagePane_EnterOnTheMemorySection_ShowsTheMemoryTab()
    {
        UsagePane();
        PushLine("/usage");
        _console.Input.PushKey(Keys.Up);
        _console.Input.PushKey(Keys.Up);
        _console.Input.PushKey(Keys.Enter);
        for (int i = 0; i < 3; i++)
        {
            _console.Input.PushKey(Keys.Down);   // Operata, Persona, Memory
        }

        _console.Input.PushKey(Keys.Enter);
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        int memory = output.IndexOf(InfoPane.StopPointer + "  " + SystemPromptSummary.MemoryLabel + " ", StringComparison.Ordinal);
        Assert.True(memory > 0);
        Assert.Contains(SystemPromptSummary.MemoryRidesRecall, output[memory..], StringComparison.Ordinal);   // the Memory tab's line
        Assert.Contains(UsageText.MemoryManageHint, output[memory..], StringComparison.Ordinal);   // its hint part
    }

    /// <summary>
    /// The groups off at the open (2026-11-28, the user's call) sit under one Off row: Enter opens it, Space on one turns it on in place (the
    /// Off count one less, the Tools row's count one more) and Space again off.
    /// </summary>
    [Fact]
    public async Task UsagePane_TheOffRow_ListsTheGroupsOff_AndSpaceTurnsOneOnInPlace()
    {
        UsagePane();
        PushLine("/usage");
        for (int i = 0; i < OffDowns; i++)
        {
            _console.Input.PushKey(Keys.Down);
        }

        _console.Input.PushKey(Keys.Enter);
        _console.Input.PushKey(Keys.Down);        // Image, the largest
        _console.Input.PushKey(Keys.Char(' '));   // on
        _console.Input.PushKey(Keys.Char(' '));   // off again
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        bool sawOn = false;
        _settings.Changed += d => sawOn |= d.ImageTools;
        string output = await RunAsync();

        Assert.Contains(CursorOnOpen(UsageText.OffLabel), output, StringComparison.Ordinal);
        Assert.Contains(InfoPane.StopPointer + "  " + UsageText.CollapsedMark + " Image ", output, StringComparison.Ordinal);
        Assert.True(sawOn);
        Assert.False(_settings.Current.ImageTools);
        Assert.Contains("8 groups", output, StringComparison.Ordinal);   // Off's count while Image is on (7 until Hugging Face's group, off by default, 2026-12-05)
        Assert.Contains("in 13 groups", output, StringComparison.Ordinal);   // Commands since 2026-12-13
    }

    /// <summary>
    /// Image off, and image_info off on its own too (2026-11-28, the user's question): Space on Image under Off brings it back without
    /// image_info, which shows dimmed off under it.
    /// </summary>
    [Fact]
    public async Task UsagePane_AGroupTurnedOnUnderOff_KeepsItsToolsOffByName()
    {
        UsagePane();
        _settings.Update(d => d.ToolsDisabled = [Llm.Tools.ImageInfoTool.ToolName]);
        PushLine("/usage");
        for (int i = 0; i < OffDowns; i++)
        {
            _console.Input.PushKey(Keys.Down);
        }

        _console.Input.PushKey(Keys.Enter);
        _console.Input.PushKey(Keys.Down);
        _console.Input.PushKey(Keys.Char(' '));   // Image on
        _console.Input.PushKey(Keys.Enter);       // its tools
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.True(_settings.Current.ImageTools);
        Assert.Equal([Llm.Tools.ImageInfoTool.ToolName], _settings.Current.ToolsDisabled);
        Assert.Matches(@"      " + Llm.Tools.ImageInfoTool.ToolName + @"\s+~[\d.,k]+\s+" + UsageText.GroupOff, output);
    }

    /// <summary>
    /// A group whose last tool goes off during the visit (2026-11-28) stays in place at 0, dimmed, its tools open for Space to turn back on.
    /// </summary>
    [Fact]
    public async Task UsagePane_AGroupsLastToolOff_KeepsTheGroupInPlaceAtZero()
    {
        UsagePane();
        PushLine("/usage");
        for (int i = 0; i < 11; i++)
        {
            _console.Input.PushKey(Keys.Down);   // Help, the smallest group: one tool
        }

        _console.Input.PushKey(Keys.Enter);
        _console.Input.PushKey(Keys.Down);
        _console.Input.PushKey(Keys.Char(' '));   // its one tool off
        _console.Input.PushKey(Keys.Char(' '));   // on again: the cursor still on it
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Matches(UsageText.ExpandedMark + @" Help\s+0\s+" + UsageText.GroupOff, output);
        Assert.Empty(_settings.Current.ToolsDisabled);
    }

    /// <summary>
    /// A group whose switch is on but whose every tool is off by name before the visit (2026-11-28) is under Off, noted so; Space brings all
    /// its tools back.
    /// </summary>
    [Fact]
    public async Task UsagePane_AGroupWithEveryToolOff_IsUnderOff_AndSpaceBringsThemBack()
    {
        UsagePane();
        _settings.Update(d => d.ToolsDisabled = [Llm.Tools.NeonHelpTool.ToolName]);
        PushLine("/usage");
        for (int i = 0; i < OffDowns - 1; i++)
        {
            _console.Input.PushKey(Keys.Down);   // Help is under Off now: one group fewer above it
        }

        _console.Input.PushKey(Keys.Enter);
        for (int i = 0; i < 10; i++)
        {
            _console.Input.PushKey(Keys.Down);   // Help, the smallest of the ten (nine until Hugging Face's group, off by default, 2026-12-05)
        }

        _console.Input.PushKey(Keys.Char(' '));
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(UsageText.AllToolsOffNote, output, StringComparison.Ordinal);
        Assert.Contains(InfoPane.StopPointer + "  " + UsageText.CollapsedMark + " Help ", output, StringComparison.Ordinal);
        Assert.Empty(_settings.Current.ToolsDisabled);
        Assert.Contains(ToolsText.GroupFlippedNotice("Help", 1, on: true), output, StringComparison.Ordinal);   // one line (the review's #58)
    }

    /// <summary>
    /// Space again on that group (2026-11-29, the review of 48472034's #2): the cursor still on it, its tools go off again, the switch left
    /// as it was.
    /// </summary>
    [Fact]
    public async Task UsagePane_AGroupWithEveryToolOff_SpaceTwice_TurnsThemOffAgain()
    {
        UsagePane();
        _settings.Update(d => d.ToolsDisabled = [Llm.Tools.NeonHelpTool.ToolName]);
        var before = _settings.Current;
        PushLine("/usage");
        for (int i = 0; i < OffDowns - 1; i++)
        {
            _console.Input.PushKey(Keys.Down);
        }

        _console.Input.PushKey(Keys.Enter);
        for (int i = 0; i < 10; i++)
        {
            _console.Input.PushKey(Keys.Down);
        }

        _console.Input.PushKey(Keys.Char(' '));   // on
        _console.Input.PushKey(Keys.Char(' '));   // off again
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Equal([Llm.Tools.NeonHelpTool.ToolName], _settings.Current.ToolsDisabled);
        Assert.Equal(before.HelpTools, _settings.Current.HelpTools);
        Assert.Contains(ToolsText.GroupFlippedNotice("Help", 1, on: false), output, StringComparison.Ordinal);
    }

    /// <summary>
    /// An MCP server whose every tool goes off during the visit (2026-11-29, the review's #12) keeps its row, at 0 and dimmed, its tools still
    /// open; Space on the row brings back the tools switched off during the visit, not the server's switch.
    /// </summary>
    [Fact]
    public async Task UsagePane_AnMcpServersLastToolOff_KeepsItsRow_AndSpaceBringsTheToolsBack()
    {
        UsagePane();
        _mcpServers.ReadOnly("pipe", "echo", "fail");
        McpServer();
        PushLine("/usage");
        for (int i = 0; i < 12; i++)
        {
            _console.Input.PushKey(Keys.Down);   // the server's row
        }

        _console.Input.PushKey(Keys.Enter);       // open
        _console.Input.PushKey(Keys.Down);
        _console.Input.PushKey(Keys.Char(' '));   // the first tool off
        _console.Input.PushKey(Keys.Down);
        _console.Input.PushKey(Keys.Char(' '));   // the second: the group is empty
        _console.Input.PushKey(Keys.Up);
        _console.Input.PushKey(Keys.Up);          // the group's row, still there
        _console.Input.PushKey(Keys.Char(' '));   // both back
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Matches(UsageText.ExpandedMark + " " + SystemPromptSummary.McpGroupPrefix + @"pipe\s+0\s+" + UsageText.GroupOff, output);
        Assert.Empty(_settings.Current.ToolsDisabled);
        Assert.Empty(_settings.Current.McpServersDisabled);
    }

    /// <summary>
    /// Plan mode with every Shell tool off by name (2026-11-29, the review's #37): plan mode bans them anyway, so Shell isn't listed under Off
    /// as a group Space would bring back.
    /// </summary>
    [Fact]
    public async Task UsagePane_InPlanMode_AGroupPlanModeBans_IsNotUnderOff()
    {
        UsagePane();
        _settings.Update(d => d.ToolsDisabled = ["execute_code", "process", "run_command"]);
        _chat.EnqueueText("What should it cover?");
        PushLine("/plan Add a guide");
        PushLine("/usage");
        for (int i = 0; i < 40; i++)
        {
            _console.Input.PushKey(Keys.Down);   // to the last stop, Thinking
        }

        _console.Input.PushKey(Keys.Up);
        _console.Input.PushKey(Keys.Up);          // History, then the Off row
        _console.Input.PushKey(Keys.Enter);
        _console.Input.PushKey(Keys.Escape);
        PushLine("/plan cancel");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(CursorOnOpen(UsageText.OffLabel), output, StringComparison.Ordinal);
        Assert.DoesNotContain(UsageText.AllToolsOffNote, output, StringComparison.Ordinal);
    }

    /// <summary>
    /// <c>-</c> closes every open row (2026-11-28, the folder browser's key), the cursor on a tool's group; its button shows only while a row
    /// is open, and with none open <c>-</c> starts a find as before.
    /// </summary>
    [Fact]
    public async Task UsagePane_Minus_ClosesEveryOpenRow_TheCursorOnTheToolsGroup()
    {
        UsagePane();
        PushLine("/usage");
        _console.Input.PushKey(Keys.Up);
        _console.Input.PushKey(Keys.Up);
        _console.Input.PushKey(Keys.Enter);        // the System prompt open
        for (int i = 0; i < 6; i++)
        {
            _console.Input.PushKey(Keys.Down);     // its four sections, Tools, Files
        }

        _console.Input.PushKey(Keys.Enter);        // Files open
        _console.Input.PushKey(Keys.Down);
        _console.Input.PushKey(Keys.Alt('-'));    // both closed, the cursor on Files
        _console.Input.PushKey(Keys.Char(' '));    // Files off
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(FolderText.CollapseAllButton, output, StringComparison.Ordinal);
        int closed = output.LastIndexOf(UsageText.PromptLabel + " " + UsageText.CollapsedMark, StringComparison.Ordinal);
        Assert.True(closed > output.IndexOf(UsageText.PromptLabel + " " + UsageText.ExpandedMark, StringComparison.Ordinal));
        Assert.False(_settings.Current.FileTools);
    }

    /// <summary>With nothing open there is no button, and <c>-</c> types into the find (2026-11-28).</summary>
    [Fact]
    public async Task UsagePane_Minus_WithNothingOpen_StartsAFind()
    {
        UsagePane();
        PushLine("/usage");
        _console.Input.PushKey(Keys.Char('-'));
        _console.Input.PushKey(Keys.Escape);
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.DoesNotContain(FolderText.CollapseAllButton, output, StringComparison.Ordinal);
        Assert.Contains("find: -", output, StringComparison.Ordinal);
    }

    /// <summary>
    /// Enter on Thinking opens the setting's own page (2026-11-28, Item #3 of the /usage cleanup, the user's ask: it opened /settings searched
    /// for the name), titled <c>Settings › LLM preserve thinking</c>; Esc there changes nothing and /usage comes back on the Thinking row.
    /// </summary>
    [Fact]
    public async Task UsagePane_EnterOnThinking_OpensItsOwnPage_AndEscComesBackOnThinking()
    {
        UsagePane();
        bool before = _settings.Current.LlmPreserveThinking;
        PushLine("/usage");
        for (int i = 0; i < HistoryDowns + 1; i++)
        {
            _console.Input.PushKey(Keys.Down);   // from Files past the groups, the Off row and History, onto Thinking
        }

        _console.Input.PushKey(Keys.Enter);
        _console.Input.PushKey(Keys.Escape); // the page
        _console.Input.PushKey(Keys.Escape); // /usage again
        PushLine("/exit");

        string output = await RunAsync();

        string crumb = SettingsMenu.GroupCrumb((SettingsTab)Enumerable.Range(0, SettingsMenu.TabFields.Count).First(i => SettingsMenu.TabFields[i].Contains(SettingsField.LlmPreserveThinking))) + " › ";   // as inside /settings (2026-12-20)
        int page = output.IndexOf(crumb, StringComparison.Ordinal);
        Assert.True(page > 0, "the setting's own page");
        Assert.DoesNotContain(SettingsMenu.SearchEmptyLine, output, StringComparison.Ordinal);
        Assert.True(output.LastIndexOf(InfoPane.StopPointer + UsageText.ThinkingLabel, StringComparison.Ordinal) > page, "back on Thinking");
        Assert.Equal(before, _settings.Current.LlmPreserveThinking);
    }

    /// <summary>Space on Thinking flips LLM preserve thinking in place, its note following; Space again brings it back.</summary>
    [Fact]
    public async Task UsagePane_SpaceOnThinking_FlipsPreserveThinking_AndBack()
    {
        UsagePane();
        bool before = _settings.Current.LlmPreserveThinking;
        var steps = new List<Action<ScriptedInput>> { Line("/usage") };
        for (int i = 0; i < HistoryDowns + 1; i++)
        {
            steps.Add(Key(Keys.Down));
        }

        steps.Add(Key(Keys.Char(' ')));
        steps.Add(Key(Keys.Char(' ')));
        steps.Add(Key(Keys.Escape));
        steps.Add(Line("/exit"));
        StepsWhenIdle([.. steps]);

        string output = await RunAsync();

        Assert.Equal(before, _settings.Current.LlmPreserveThinking);   // twice flipped
        Assert.Contains(UsageText.ThinkingSent, output, StringComparison.Ordinal);
        Assert.Contains(UsageText.ThinkingNotSent, output, StringComparison.Ordinal);
    }

    /// <summary>
    /// The hint names the cursor's row's keys (2026-11-28, Item #3): an open group's Enter collapses, History's expands (its compact is a row
    /// under it since 2026-11-29, Item #31), Thinking's chooses.
    /// </summary>
    [Fact]
    public async Task UsagePane_TheHint_FollowsTheCursorsRow()
    {
        UsagePane();
        PushLine("/usage");
        _console.Input.PushKey(Keys.Enter);   // Files opens
        _console.Input.PushKey(Keys.Alt('-'));   // and closes with the rest, the cursor staying on Files
        for (int i = 0; i < HistoryDowns; i++)
        {
            _console.Input.PushKey(Keys.Down);   // onto History
        }

        _console.Input.PushKey(Keys.Down);   // onto Thinking
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(InfoPane.StopsHint(UsageText.KeySwitch + " · " + UsageText.KeyExpand), output, StringComparison.Ordinal);
        // An open group: its collapse, the collapse-all part left out since the whole would pass 119 cells (the strip's button offers it).
        Assert.Contains(InfoPane.StopsHint(UsageText.KeySwitch + " · " + UsageText.KeyCollapse), output, StringComparison.Ordinal);
        Assert.Contains(InfoPane.StopsHint(UsageText.KeyExpand), output, StringComparison.Ordinal);
        Assert.Contains(InfoPane.StopsHint(UsageText.KeySwitch + " · " + UsageText.KeyChoose), output, StringComparison.Ordinal);
        Assert.DoesNotContain(InfoPane.StopsHintText, output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UsagePane_EnterOnHistory_OpensIt_AndSpaceOnIt_AsksToCompact_AndAYesCompacts()
    {
        UsagePane();
        _settings.Update(d => d.LlmCompactKeepRecent = 1);
        ReplyWithUsage();
        _chat.Enqueue(FakeChatClient.Text("tw"), FakeChatClient.Text("o"), FakeChatClient.Usage(12, 3));
        _chat.Enqueue(FakeChatClient.Text("A summary."), FakeChatClient.Usage(30, 4));   // the compact
        var steps = new List<Action<ScriptedInput>> { Line("a"), Line("b"), Line("/usage") };
        steps.AddRange(Enumerable.Repeat(Key(Keys.Down), HistoryDowns));   // from Files past the groups and the Off row onto History
        // History opens (2026-11-29, Item #31); its Space compacts (2026-12-01, the compact row gone); y moves to Yes, Enter picks it.
        steps.AddRange([Key(Keys.Enter), Key(Keys.Char(' ')), Key(Keys.Char('y')), Key(Keys.Enter), Key(Keys.Escape), Line("/exit")]);
        StepsWhenIdle([.. steps]);

        string output = await RunAsync();

        Assert.Contains(UsageText.HistoryLabel + " " + UsageText.ExpandedMark, output, StringComparison.Ordinal);   // opened in place
        Assert.Contains(UsageText.CompactQuestion, output, StringComparison.Ordinal);
        Assert.Contains(UsageText.CompactModeCaption(CompactMode.Summary), output, StringComparison.Ordinal);   // the old row's note, as the caption
        Assert.Contains("🗜️ compacted", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Usage_WithoutThePane_TheTrendAfterTwoReplies_NoneUnderContext_AndClearEndsIt()
    {
        _settings.Update(d => d.TtsOutput = false);
        ReplyWithUsage();
        ReplyWithUsage();
        PushLine("a");
        PushLine("b");
        PushLine("/usage context");
        PushLine("/usage");
        PushLine("/clear");
        PushLine("/usage");
        PushLine("/exit");

        string output = await RunAsync();

        string trend = "  · " + UsageText.TrendSpeedLabel.ToLowerInvariant() + ": ";
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(output, System.Text.RegularExpressions.Regex.Escape(trend)));   // the first /usage's alone
        int context = output.IndexOf("  · Context: ~", StringComparison.Ordinal);
        Assert.True(output.IndexOf(trend, StringComparison.Ordinal) > output.IndexOf("  · Context: ~", context + 1, StringComparison.Ordinal));
    }

    /// <summary>An MCP server's row (the last group here, the smallest): Space switches that server alone, never the shared MCP switch.</summary>
    [Fact]
    public async Task UsagePane_SpaceOnAnMcpServersRow_DisablesThatServerAlone()
    {
        UsagePane();
        _mcpServers.ReadOnly("pipe", "echo", "fail");
        McpServer();
        PushLine("/usage");
        for (int i = 0; i < 12; i++)
        {
            _console.Input.PushKey(Keys.Down);   // from Files past the ten other groups onto the server's
        }

        _console.Input.PushKey(Keys.Char(' '));
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(CursorOn(SystemPromptSummary.McpGroupPrefix + "pipe"), output, StringComparison.Ordinal);
        Assert.Equal(["pipe"], _settings.Current.McpServersDisabled);
        Assert.True(_settings.Current.McpServers);
        // Stopped shows on the status line (2026-11-28, Item #5); the flipped line, whose row shows the change, doesn't.
        Assert.Contains(Titled(UsagePaneTitle) + "\n" + Spectre.Console.Markup.Remove(TranscriptRenderer.NoticeMarkup(McpText.StoppedNotice("pipe"))), output, StringComparison.Ordinal);
        Assert.DoesNotContain(Titled(UsagePaneTitle) + "\n" + Spectre.Console.Markup.Remove(TranscriptRenderer.NoticeMarkup(McpText.ServerFlippedNotice("pipe", false))), output, StringComparison.Ordinal);
    }

    /// <summary>
    /// Space on a server's row that fails to connect (2026-11-27, the last-3 review's #41): the server is saved off again, so the row stays
    /// dimmed under the cursor true to the setting, and the failure says why.
    /// </summary>
    [Fact]
    public async Task UsagePane_SpaceOnAServerThatFailsToConnect_LeavesItOff()
    {
        UsagePane();
        _mcpServers.ReadOnly("pipe", "echo", "fail");
        McpServer();
        _settings.Changed += d =>
        {
            if (d.McpServersDisabled.Contains("pipe"))
            {
                _mcpServers.Failing.Add("pipe");   // switched off: the next connect fails
            }
        };
        PushLine("/usage");
        for (int i = 0; i < 12; i++)
        {
            _console.Input.PushKey(Keys.Down);
        }

        _console.Input.PushKey(Keys.Char(' '));   // off
        _console.Input.PushKey(Keys.Char(' '));   // on again: the connect fails
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Equal(["pipe"], _settings.Current.McpServersDisabled);
        Assert.Contains(McpText.ConnectingNotice("pipe"), output, StringComparison.Ordinal);
        Assert.Contains(McpText.FailedNotice("pipe", ""), output, StringComparison.Ordinal);
        Assert.Contains(CursorOn(SystemPromptSummary.McpGroupPrefix + "pipe"), output, StringComparison.Ordinal);
    }

    /// <summary>A restored conversation's trend is seeded from its saved turns (2026-11-27): <c>/usage</c> without the pane prints it at once.</summary>
    [Fact]
    public async Task Usage_ARestoredConversation_SeedsTheTrend_FromItsSavedTurns()
    {
        _settings.Update(d => d.TtsOutput = false);
        long id;
        using (var store = OpenSessions())
        {
            id = store.Begin("saved", "llama")!.Value;
            var history = new ConversationHistory("");
            foreach (var (written, seconds) in new[] { (40L, 2.0), (90L, 3.0) })
            {
                var usage = new TokenUsage(100, written, 100 + written, 1, TimeSpan.FromMilliseconds(400), TimeSpan.FromSeconds(seconds));
                store.AppendTurn(id, "q", "r", 0, [], [], 0, 100, written, false, model: "llama", usage: usage, contextTokens: 100 + written);
                history.AddUser("q");
                history.AddAssistant("r");
            }

            store.SaveHistory(id, SessionHistory.ToJson(history.Messages));
        }

        PushLine("/usage");
        PushLine("/sessions " + id);
        PushLine("/usage");
        PushLine("/exit");

        string output = await RunAsync();

        string trend = "  · " + UsageText.TrendSpeedLabel.ToLowerInvariant() + ": ";
        int restored = output.IndexOf("/sessions " + id, StringComparison.Ordinal);
        Assert.DoesNotContain(trend, output[..restored], StringComparison.Ordinal);   // nothing before the restore
        Assert.Contains(trend, output[restored..], StringComparison.Ordinal);
        Assert.Contains(UsageText.TrendSpeedLabel.ToLowerInvariant() + ": 20, 30", output[restored..], StringComparison.Ordinal);   // the two saved speeds, one per reply
    }

    /// <summary><c>mcp_read</c>'s group (the servers' resources) is one tool, not a server's switch: Space says so and switches nothing.</summary>
    [Fact]
    public async Task UsagePane_SpaceOnTheResourcesGroup_SaysItIsNoSwitch_AndChangesNothing()
    {
        UsagePane();
        _mcpServers.ReadOnly("pipe", "echo", "fail");
        _mcpServers.Resources("pipe", ("file:///notes.txt", "notes", "hello"));
        McpServer();
        PushLine("/usage");
        for (int i = 0; i < ResourcesDowns; i++)
        {
            _console.Input.PushKey(Keys.Down);
        }

        _console.Input.PushKey(Keys.Char(' '));
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(CursorOn(SystemPromptSummary.McpResourcesGroup), output, StringComparison.Ordinal);
        Assert.Contains(UsageText.NoSwitchNotice(SystemPromptSummary.McpResourcesGroup, UsageText.McpCommand), output, StringComparison.Ordinal);
        Assert.Empty(_settings.Current.McpServersDisabled);
        Assert.True(_settings.Current.McpServers);
    }

    /// <summary>Space on <c>mcp_read</c>'s own row under the resources group (2026-11-29, pass 57 of the review's #13): /mcp, as the group's row says.</summary>
    [Fact]
    public async Task UsagePane_SpaceOnTheResourcesTool_SaysSeeMcp_AndChangesNothing()
    {
        UsagePane();
        _mcpServers.ReadOnly("pipe", "echo", "fail");
        _mcpServers.Resources("pipe", ("file:///notes.txt", "notes", "hello"));
        McpServer();
        PushLine("/usage");
        for (int i = 0; i < ResourcesDowns; i++)
        {
            _console.Input.PushKey(Keys.Down);
        }

        _console.Input.PushKey(Keys.Enter);
        _console.Input.PushKey(Keys.Down);
        _console.Input.PushKey(Keys.Char(' '));
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(UsageText.NoSwitchNotice(McpReadTool.ToolName, UsageText.McpCommand), output, StringComparison.Ordinal);
        Assert.Empty(_settings.Current.ToolsDisabled);
    }

    /// <summary>
    /// Enter on an MCP server's row (2026-11-28, Item #1 of the /usage cleanup; it opened <c>/mcp</c> until then) opens it in place: the
    /// server's tools, each without the server's own prefix, since the group row names it.
    /// </summary>
    [Fact]
    public async Task UsagePane_EnterOnAnMcpServersRow_ListsItsTools_WithoutTheServersPrefix()
    {
        UsagePane();
        _mcpServers.ReadOnly("pipe", "echo", "fail");
        McpServer();
        PushLine("/usage");
        for (int i = 0; i < 12; i++)
        {
            _console.Input.PushKey(Keys.Down);
        }

        _console.Input.PushKey(Keys.Enter);
        _console.Input.PushKey(Keys.Down);
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(CursorOnOpen(SystemPromptSummary.McpGroupPrefix + "pipe"), output, StringComparison.Ordinal);
        Assert.Matches(System.Text.RegularExpressions.Regex.Escape(InfoPane.StopPointer + "    ") + "(echo|fail) ", output);
        Assert.DoesNotContain("    pipe" + McpToolName.Separator, output, StringComparison.Ordinal);
        Assert.Empty(_settings.Current.McpServersDisabled);   // Enter switched nothing
    }

    /// <summary>A server switched off in /mcp before the visit (2026-11-28): no tools to price it, so it is in neither the groups nor Off.</summary>
    [Fact]
    public async Task UsagePane_AServerOffBeforeTheVisit_IsInNeitherTheGroupsNorOff()
    {
        UsagePane();
        _mcpServers.ReadOnly("pipe", "echo", "fail");
        _settings.Update(d => d.McpServersDisabled = ["pipe"]);
        McpServer();
        PushLine("/usage");
        for (int i = 0; i < OffDowns; i++)
        {
            _console.Input.PushKey(Keys.Down);
        }

        _console.Input.PushKey(Keys.Enter);
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(CursorOnOpen(UsageText.OffLabel), output, StringComparison.Ordinal);
        Assert.DoesNotContain(SystemPromptSummary.McpGroupPrefix + "pipe ", output, StringComparison.Ordinal);
    }

    /// <summary>Under a reply (2026-11-27): Space on an MCP server's row would reconnect it, so it answers the pane's not-while-a-reply note.</summary>
    [Fact]
    public async Task MidTurn_UsagePane_SpaceOnAnMcpServersRow_IsNotWhileAReplyRuns()
    {
        _mcpServers.ReadOnly("pipe", "echo", "fail");
        McpServer();
        MidTurnHeldFixture(async ct =>
        {
            Scripted().Push(Keys.CtrlU);
            Scripted().Push([.. Enumerable.Repeat(Keys.Down, OffDowns), Keys.Char(' '), Keys.Escape]);
            await UntilAsync(() => Scripted().Queued == 0, ct);
        });

        string output = await RunAsync();

        Assert.Contains(SettingsMenu.NotWhileReplyRunsNotice, output, StringComparison.Ordinal);
        Assert.Empty(_settings.Current.McpServersDisabled);
        Assert.Contains("three.", output, StringComparison.Ordinal);   // the reply went on
    }

    /// <summary>Under a reply, Space on History and a yes queue <c>/compact</c>, which runs once the reply ends.</summary>
    [Fact]
    public async Task MidTurn_UsagePane_SpaceOnHistory_AndAYes_CompactsOnceTheReplyEnds()
    {
        _settings.Update(d => d.LlmCompactKeepRecent = 0);
        MidTurnHeldFixture(async ct =>
        {
            Scripted().Push(Keys.CtrlU);
            Scripted().Push([.. Enumerable.Repeat(Keys.Down, HistoryDownsMidTurn), Keys.Char(' '), Keys.Char('y'), Keys.Enter, Keys.Escape]);
            await UntilAsync(() => Scripted().Queued == 0, ct);
        });
        _chat.Enqueue(FakeChatClient.Text("A summary."), FakeChatClient.Usage(30, 4));   // the compact, after the reply

        string output = await RunAsync();

        Assert.Contains(UsageText.CompactQuestion, output, StringComparison.Ordinal);
        int reply = output.IndexOf("three.", StringComparison.Ordinal);
        int compacted = output.IndexOf("🗜️ compacted", StringComparison.Ordinal);
        Assert.True(reply > 0 && compacted > reply, "the compact after the reply");
    }

    /// <summary>
    /// After a reply the headline is scaled to the server's count (2026-11-28, Item #2 of the /usage cleanup); a Space flip since makes the
    /// estimate the next request's, the last count after it. (The fake's counts are far below the estimate, so the scale is clamped here.)
    /// </summary>
    [Fact]
    public async Task UsagePane_AfterAReply_ASpaceFlip_ShowsTheNextRequestsHeadline()
    {
        UsagePane();
        ReplyWithUsage();
        PushLine("a");
        PushLine("/usage");
        _console.Input.PushKey(Keys.Char(' '));
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        int flipped = output.LastIndexOf(CursorOnPlain("Files"), StringComparison.Ordinal);
        Assert.True(flipped > 0);
        Assert.Contains(UsageText.NextRequest(25), output, StringComparison.Ordinal);   // 10 in, 15 out
        Assert.DoesNotContain(UsageText.ServerCounted(25), output, StringComparison.Ordinal);   // the reference line gone: the headline says it
    }
}

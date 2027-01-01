using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Help;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Plans;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>neon_help</c> (2026-10-02): the catalog covers every setting and every command (so a new one without its help fails here),
/// the answers for each sort of query, the tool's schema and arguments, plan mode and the rule.
/// </summary>
public class NeonHelpTests
{
    private readonly NeonHelpTool _tool = new();

    private string Invoke(string? query = null, string? kind = null)
    {
        var args = new Dictionary<string, object?>();
        if (query is not null)
        {
            args[NeonHelpTool.QueryArgument] = query;
        }

        if (kind is not null)
        {
            args[NeonHelpTool.KindArgument] = kind;
        }

        return (string)_tool.InvokeAsync(new AIFunctionArguments(args)).AsTask().GetAwaiter().GetResult()!;
    }

    // ── The catalog ──────────────────────────────────────────────────────────

    /// <summary>
    /// On a list that filters as you type a bare letter filters, so the help names its buttons' keys with Alt (2026-12-24, the review's #15 and #19);
    /// and the web page's one <i>Browser mode</i> button is <c>m</c>.
    /// </summary>
    [Fact]
    public void ButtonsOnFilteringLists_AreNamedWithAlt()
    {
        string Form(string command) => Help.HelpCommands.Commands.SelectMany(c => c.Forms).Single(f => f.Syntax == command).Meaning;
        (string Text, string Bare, string Alt)[] named =
        [
            (Form("/youtube list --clear"), "`d`", "Alt+D"),
            (Form("/hf <search>"), "`a`", "Alt+A"),
            (HelpSettings.DescribeAsWritten(SettingsField.ShellCommandAllowed), "`c`", "Alt+C"),
            (HelpSettings.DescribeAsWritten(SettingsField.EmbeddedModels), "`s`", "Alt+S"),
            (HelpSettings.DescribeAsWritten(SettingsField.EmbeddedModels), "`x`", "Alt+X"),
            (HelpSettings.DescribeAsWritten(SettingsField.BotChatLimitedSkills), "`n`", "Alt+N"),
            (HelpSettings.DescribeAsWritten(SettingsField.WebBrowserMode), "`h`", "`m`"),
            (Form("/tools <group>"), "`h`", "`m`"),
            (Help.HelpMac.Forms["/tools <group>"], "`h`", "`m`"),
        ];
        Assert.All(named, n =>
        {
            Assert.DoesNotContain(n.Bare, n.Text, StringComparison.Ordinal);
            Assert.Contains(n.Alt, n.Text, StringComparison.Ordinal);
        });
    }

    /// <summary>
    /// <i>File › Checkpoints</i>' help names the setting that decides where an undo's deletes go (2026-10-28, review P2-12: it said the
    /// Recycle bin whatever <i>File › Delete to Recycle bin</i> said), on both systems, and that skills aren't undone either. The Windows text
    /// read as written (2026-10-29, the Mac pass: <see cref="HelpSettings.Describe"/> is the Mac's own text on a Mac).
    /// </summary>
    [Fact]
    public void FileCheckpointsHelp_NamesTheBinSetting()
    {
        Assert.Contains("*Delete to Recycle bin*", HelpSettings.DescribeAsWritten(SettingsField.FileCheckpoints), StringComparison.Ordinal);   // the short label: the File tab's own row (2026-12-12)
        Assert.Contains("*Delete to Trash*", NeonSidekick.Help.HelpMac.Settings[SettingsField.FileCheckpoints], StringComparison.Ordinal);
        Assert.All(new[] { HelpSettings.DescribeAsWritten(SettingsField.FileCheckpoints), NeonSidekick.Help.HelpMac.Settings[SettingsField.FileCheckpoints] },
            text => Assert.Contains("deleted for good", text, StringComparison.Ordinal));
    }

    /// <summary>
    /// A Mac's purge forms name its row, <i>File › Delete to Trash</i>, and say a volume with no Trash asks again before a for-good delete
    /// (2026-11-03, the docs pass: they named the Recycle bin's row and said such a volume deleted for good, but a purge stops there and asks).
    /// </summary>
    [Fact]
    public void MacPurgeForms_NameTheTrashRow_AndAskAgainWithNoTrash()
    {
        // /shell isolation purge (2026-12-01) removes no files: a Mac's isolation keeps no container, and its form says so.
        var purges = NeonSidekick.Help.HelpMac.Forms.Where(f => f.Key.EndsWith(" purge", StringComparison.Ordinal) && f.Key != "/shell isolation purge").ToList();
        Assert.Equal(8, purges.Count);   // /render purge since 2026-11-28 (#126), /downloads purge since 2026-12-31
        Assert.All(purges, f =>
        {
            Assert.Contains("*File › Delete to Trash*", f.Value, StringComparison.Ordinal);
            Assert.Contains("asks again", f.Value, StringComparison.Ordinal);
            Assert.DoesNotContain("Recycle bin", f.Value, StringComparison.Ordinal);
        });
    }

    /// <summary>
    /// A convert's delete (2026-11-29, the review of 48472034's #15, a safety fact): the help says it goes for good with the setting off, and a
    /// drive with no bin asks again; the Mac's forms name the Trash row and never the Recycle bin.
    /// </summary>
    [Fact]
    public void TheConvertForms_SayForGood_AndTheMacsNameTheTrashRow()
    {
        foreach (string form in new[] { "/commands", "/skills" })
        {
            string windows = NeonSidekick.Help.HelpCommands.AsWritten.SelectMany(c => c.Forms).Single(f => f.Syntax == form).Meaning;
            Assert.Contains("*File › Delete to Recycle bin*", windows, StringComparison.Ordinal);
            Assert.Contains("else for good", windows, StringComparison.Ordinal);
            string mac = NeonSidekick.Help.HelpMac.Forms[form];
            Assert.Contains("*File › Delete to Trash*", mac, StringComparison.Ordinal);
            Assert.Contains("asks again", mac, StringComparison.Ordinal);
            Assert.DoesNotContain("Recycle bin", mac, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// The two event-log rows a Mac's Event log tab shows with no Mac text until 2026-11-03 (the docs pass) say what they do there, never
    /// "Windows only"; and the switch's text no longer says a Mac does not use the offered list.
    /// </summary>
    [Fact]
    public void MacEventLogRows_SayWhatTheyDoThere()
    {
        foreach (var field in new[] { SettingsField.EventLogComputersOffered })
        {
            string text = NeonSidekick.Help.HelpMac.Settings[field];
            Assert.Contains("`local`", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Windows only", text, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("does not use", NeonSidekick.Help.HelpMac.Settings[SettingsField.EventLogTools], StringComparison.Ordinal);
    }

    [Fact]
    public void EverySetting_HasHelp_OnePlace_AndADefault()
    {
        var rows = HelpLocation.RowsFor(windows: true);   // Windows' table holds every field (a Mac's leaves out the Windows-only menus, 2026-10-22)
        foreach (var field in Enum.GetValues<SettingsField>())
        {
            Assert.False(string.IsNullOrWhiteSpace(HelpSettings.Describe(field)), $"{field} has no help: add it to HelpSettings.Describe");
            Assert.Single(rows, r => r.Field == field);
            Assert.NotNull(HelpLocation.Default(field));
        }

        Assert.Equal(Enum.GetValues<SettingsField>().Length, rows.Count);
        Assert.Equal(HelpLocation.RowsFor(OperatingSystem.IsWindows()), HelpLocation.Rows);   // the table in use is this system's
    }

    /// <summary>
    /// Every setting has a brief for the band under the list (2026-11-08, the user's call: the band showed the manual's text), and every
    /// brief, a Mac's too, is short plain text: at most 200 characters, whole in the band's rows at 80 columns, no Markdown, no OS tag
    /// (a Mac never shows the Windows-only menus) and no "by default" (the band's last line is the default).
    /// </summary>
    [Fact]
    public void EverySetting_HasABrief_ThatFitsTheBand()
    {
        var problems = new List<string>();
        var texts = Enum.GetValues<SettingsField>().Select(f => (Field: f, Text: HelpSettings.BriefAsWritten(f), Mac: false))
            .Concat(NeonSidekick.Help.HelpMac.Briefs.Select(p => (Field: p.Key, Text: p.Value, Mac: true)));
        foreach (var (field, text, mac) in texts)
        {
            string name = field + (mac ? " (Mac)" : "");
            if (string.IsNullOrWhiteSpace(text))
            {
                problems.Add(name + ": no brief");
                continue;
            }

            var lines = NeonSidekick.UI.MenuPane.FooterLines(new NeonSidekick.UI.MenuFooter(text, SettingsMenu.DefaultLabel + "x"), 80 - NeonSidekick.UI.MenuPane.NoPointer.Length);
            string shown = string.Join(' ', lines.Take(lines.Count - 1));
            if (text.Length > 200)
            {
                problems.Add($"{name}: {text.Length} characters");
            }
            else if (shown != text)
            {
                problems.Add(name + ": cut in the band at 80 columns");
            }

            foreach (string banned in new[] { "`", "*", "Windows only", "by default" })
            {
                if (text.Contains(banned, StringComparison.Ordinal))
                {
                    problems.Add($"{name}: has \"{banned}\"");
                }
            }
        }

        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    /// <summary>
    /// Off Windows the help leaves out the menus only Windows has (2026-10-22, the user's ask): the Services and Tasks menus' rows, and
    /// those alone, so <c>neon_help</c>, its search and <c>/settings</c>' search and changed page never name a row a Mac does not show.
    /// </summary>
    [Fact]
    public void OffWindows_TheHelp_LeavesOutTheServicesAndTasksRows()
    {
        var windowsOnly = ToolsText.WindowsOnlyMenus.SelectMany(title => SettingsMenu.ToolsTabFields[ToolsText.MenuIndex(title)]).ToHashSet();
        var mac = HelpLocation.RowsFor(windows: false);

        Assert.Equal(8, windowsOnly.Count);   // three rows each for Services and Tasks (their add/edit and file rows went, 2026-11-27), Monitors' two (2026-10-23; the profile's setup 2026-11-30)
        // Rows apart from whole menus (2026-11-30, the shell sandboxing plan): the isolation read folders, Windows' alone (the watch's row too until
        // 2026-12-02, when it became Shell police's third value).
        windowsOnly.UnionWith([SettingsField.ShellIsolationReadFolders, SettingsField.ShellIsolationHosts]);   // the hosts 2026-12-24
        Assert.Equal(HelpLocation.RowsFor(windows: true).Where(r => !windowsOnly.Contains(r.Field)), mac);
        Assert.DoesNotContain(mac, r => r.Field == SettingsField.ServiceTools || r.Field == SettingsField.TaskTools);
    }

    [Fact]
    public void EveryCommand_HasItsForms_AndNoFormNamesACommandThatIsNotThere()
    {
        var commands = SlashCommands.HelpEntries.Select(e => e.Command).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(commands, HelpCommands.Commands.Select(c => c.Command).ToArray());   // A to Z, one each
        foreach (var command in HelpCommands.Commands)
        {
            Assert.NotEmpty(command.Forms);
            foreach (var form in command.Forms)
            {
                Assert.StartsWith(command.Command, form.Syntax, StringComparison.Ordinal);
                Assert.False(string.IsNullOrWhiteSpace(form.Meaning), form.Syntax);
            }
        }
    }

    /// <summary>/find's help names the message jump (2026-11-02, review P11-4), Option's on a Mac.</summary>
    [Fact]
    public void Find_NamesTheMessageJump()
    {
        string find = HelpCommands.Commands.Single(c => c.Command == "/find").Forms.Single().Meaning;
        Assert.Contains(OperatingSystem.IsMacOS() ? "Option+Up/Down" : "Ctrl+Up/Down", find, StringComparison.Ordinal);
        Assert.Contains("Option+Up/Down", HelpMac.Forms["/find [<words>]"], StringComparison.Ordinal);
    }

    [Fact]
    public void Location_IsWorkedOutFromTheMenus()
    {
        Assert.Equal("/tools › Devices › Camera › Watch interval", HelpLocation.Of(SettingsField.CameraWatchSeconds).Path);   // a menu on Media since 2026-10-09
        Assert.Equal("/tools › Databases › PostgreSQL › PostgreSQL mode", HelpLocation.Of(SettingsField.PostgresMode).Path);
        Assert.Equal("/settings › Client › Layout › Hints bar", HelpLocation.Of(SettingsField.HintsBar).Path);   // under Client since 2026-12-05 (a root tab Layout earlier that day); a root tab since 2026-11-29; Client › Toolbars from 2026-11-21; Client › Interface until then
        Assert.Equal("/settings › Client › Layout › Toolbar order", HelpLocation.Of(SettingsField.BarOrder).Path);
        Assert.Equal("/settings › Client › Layout › Show header", HelpLocation.Of(SettingsField.ShowHeader).Path);   // Client › Chat until 2026-12-05
        Assert.Equal("/tools › Core › Sessions › Session tools", HelpLocation.Of(SettingsField.SessionTool).Path);   // /settings › Client › Sessions › Session tool until 2026-11-21
        Assert.Equal("/tools › Core › Sessions › Session search max results", HelpLocation.Of(SettingsField.SessionSearchMaxResults).Path);
        Assert.Equal("/tools › Core › Shell › Police", HelpLocation.Of(SettingsField.ShellPolice).Path);   // a menu on Standard since 2026-10-10 (a plain tab until then)
        Assert.Equal("Shell", HelpLocation.Of(SettingsField.ShellPolice).Menu);
        Assert.Equal("/settings › Client › Interface › Tool collapse count", HelpLocation.Of(SettingsField.ToolCollapseCount).Path);   // /tools › Core › Options until 2026-12-28
        Assert.Equal("/settings › Client › Interface › Profile", HelpLocation.Of(SettingsField.Profile).Path);   // General's until later on 2026-10-10
        Assert.Equal("/settings › Agents › Botchat › Botchat camera", HelpLocation.Of(SettingsField.BotChatCamera).Path);   // under Agents since 2026-12-12; a root tab from 2026-12-07 (› Client › Botchat until then)
        Assert.Equal("/settings › Agents › Advisors › Advisor list", HelpLocation.Of(SettingsField.AdvisorList).Path);   // under the Agents group since 2026-12-06 (a plain tab, naming no menu, until then)
        Assert.Equal("/skills › Reflection › Auto-run", HelpLocation.Of(SettingsField.ReflectionAutoLearn).Path);   // /tools › Core › Skills from 2026-11-30 to 2026-12-02 (the user's ask: back)
        Assert.Equal("/tools › Core › Skills › Skill editor", HelpLocation.Of(SettingsField.SkillEditor).Path);
        Assert.Equal("/tools › Core › Skills › Agent skills", HelpLocation.Of(SettingsField.AgentSkills).Path);   // /skills › Options until 2026-11-30
        Assert.Equal("/skills › Reflection", HelpLocation.Of(SettingsField.ReflectionMinToolCalls).Pane + HelpText.PathSeparator + HelpLocation.Of(SettingsField.ReflectionMinToolCalls).Tab);
        Assert.Equal("/mcp › Options › MCP servers enabled", HelpLocation.Of(SettingsField.McpServers).Path);
        Assert.Equal("10 seconds", HelpLocation.Default(SettingsField.CameraWatchSeconds));   // the unit in the value since 2026-12-20 (the label's until then)
        Assert.Equal(HelpText.WorkingDirectoryDefault, HelpLocation.Default(SettingsField.WorkingDirectory));
        Assert.Equal(OperatingSystem.IsWindows() ? @"(the profile's files folder: <home>\profiles\<profile>\files)" : "(the profile's files folder: <home>/profiles/<profile>/files)",
            HelpText.WorkingDirectoryDefault);   // the machine's own separators (2026-12-16)
    }

    // ── The answers ──────────────────────────────────────────────────────────

    [Fact]
    public void NoQuery_IsTheOverview_EveryPaneWithItsTabs_AndEveryCommand()
    {
        string text = Invoke();

        Assert.StartsWith(HelpText.OverviewHeading, text, StringComparison.Ordinal);
        Assert.EndsWith(HelpText.OverviewTail, text, StringComparison.Ordinal);
        foreach (var pane in HelpLocation.Panes)
        {
            Assert.Contains("- " + pane.Command + ": " + pane.Summary + ". Tabs: " + string.Join(", ", pane.Tabs) + "\n", text);
        }

        Assert.Contains("\nSlash commands: " + string.Join(", ", SlashCommands.HelpEntries.Select(e => e.Label)) + "\n", text);
        Assert.True(text.Length < 3000, text.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));   // a first look a small model can afford
    }

    [Fact]
    public void CommandKind_NoQuery_ListsEveryCommandWithItsFirstSentence_Whole()
    {
        string text = Invoke(kind: "command");

        Assert.StartsWith(HelpText.CommandListHeading + "\n", text, StringComparison.Ordinal);
        foreach (var entry in SlashCommands.HelpEntries)
        {
            Assert.Contains("\n- " + entry.Label + ": " + HelpText.FirstSentence(entry.Summary), text);
        }

        Assert.DoesNotContain(HelpText.CutNote, text);
    }

    [Theory]
    [InlineData("/camera")]
    [InlineData("camera")]
    [InlineData("/camera watch")]
    [InlineData("/CAMERA")]
    public void ACommand_ListsEveryForm(string query)
    {
        string text = Invoke(query);

        Assert.StartsWith("Command /camera:", text, StringComparison.Ordinal);
        foreach (var form in HelpCommands.Commands.Single(c => c.Command == "/camera").Forms)
        {
            Assert.Contains("\n- " + form.Syntax + ": " + form.Meaning, text);
        }
    }

    [Fact]
    public void AnAlias_IsItsCommand()
    {
        Assert.StartsWith("Command /settings:", Invoke("//"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Camera watch interval")]   // the row's name until 2026-12-12: the tab's title and the label still find it
    [InlineData("camera watch interval")]
    [InlineData("Watch interval")]
    public void ASettingByName_IsWhereItIs_ItsDefault_AndWhatItDoes(string query)
    {
        Assert.Equal(
            "Setting Watch interval\n  Where: /tools › Devices › Camera › Watch interval (open /tools, go to the Devices tab, then Camera on the second row of tabs, Enter on the row edits it)\n  Default: 10 seconds\n  What it does: " + HelpSettings.Describe(SettingsField.CameraWatchSeconds),
            Invoke(query));
    }

    [Fact]
    public void PartOfASettingsName_ListsEachThatHoldsIt()
    {
        string text = Invoke("watch min gap", "setting");

        Assert.StartsWith("Setting Watch min gap\n", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/tools camera")]
    [InlineData("tools camera")]
    [InlineData("camera tab")]
    [InlineData("camera menu")]
    public void ATab_ListsItsRows_WithDefaultsAndAFirstSentence(string query)
    {
        string text = Invoke(query);

        Assert.StartsWith("Tab /tools › Devices › Camera:\n", text, StringComparison.Ordinal);   // a menu on Media since 2026-10-09, answered as its tab was
        Assert.Equal(10, HelpLocation.InMenu("/tools", ToolsText.CameraTabTitle).Count);   // Output folder went 2026-12-13
        foreach (var row in HelpLocation.InMenu("/tools", ToolsText.CameraTabTitle))
        {
            Assert.Contains("\n- " + row.Label + " (default " + HelpLocation.Default(row.Field) + "): ", text);
        }
    }

    [Fact]
    public void EveryPaneAndTab_IsAnsweredWhole()
    {
        foreach (var pane in HelpLocation.Panes)
        {
            Assert.DoesNotContain(HelpText.CutNote, Invoke(pane.Command));
            foreach (string tab in pane.Tabs)
            {
                string text = Invoke(pane.Command + " " + tab);
                Assert.StartsWith("Tab " + pane.Command + HelpText.PathSeparator + tab + ":", text, StringComparison.Ordinal);
                Assert.DoesNotContain(HelpText.CutNote, text);
            }

            foreach (var (tab, menu) in HelpLocation.Menus(pane.Command))
            {
                string text = Invoke(pane.Command + " " + menu);
                Assert.StartsWith("Tab " + pane.Command + HelpText.PathSeparator + tab + HelpText.PathSeparator + menu + ":", text, StringComparison.Ordinal);
                Assert.DoesNotContain(HelpText.CutNote, text);
            }
        }
    }

    [Fact]
    public void ATabByItsStartOrItsLongName_IsFound()
    {
        Assert.StartsWith("Tab /tools › Files › Git:", Invoke("/tools git"), StringComparison.Ordinal);
        Assert.StartsWith("Tab /tools › Home › HomeAssistant:", Invoke("/tools home assistant"), StringComparison.Ordinal);   // on Home since 2026-10-11
        Assert.StartsWith("Tab /tools › Home: " + HelpText.MenusTab(["HomeAssistant", "Shopping"]), Invoke("/tools home"), StringComparison.Ordinal);   // Monitors here on 2026-10-23 until later that day (Devices)
        Assert.StartsWith("Tab /tools › Devices: " + HelpText.MenusTab(OperatingSystem.IsWindows() ? ["Camera", "Screen", "Monitors", "Print"] : ["Camera", "Screen", "Print"]), Invoke("/tools devices"), StringComparison.Ordinal);   // Monitors between Screen and Print later on 2026-10-23, Windows only   // the tab said whole wins over HomeAssistant
        Assert.StartsWith("Tab /tools › Apps: " + HelpText.MenusTab(["Docker", "ComfyUI", "YouTube", "Obsidian", "HuggingFace"]), Invoke("/tools apps"), StringComparison.Ordinal);   // HuggingFace last since 2026-12-05; Obsidian before it since 2026-10-17 (the user's order)
        Assert.StartsWith("Tab /tools › Admin: " + HelpText.MenusTab(OperatingSystem.IsWindows() ? ["Network", "EventLog", "Services", "Tasks", "Directory"] : ["Network", "EventLog", "Directory"]), Invoke("/tools admin"), StringComparison.Ordinal);   // a Mac's three since 2026-10-22   // Network first since 2026-10-16 (the user's order); later still on 2026-10-15 (the admin-tools plan)
        Assert.StartsWith("Tab /tools › Admin › EventLog:", Invoke("/tools eventlog"), StringComparison.Ordinal);
        Assert.StartsWith("Tab /tools › Admin › Network:", Invoke("/tools network"), StringComparison.Ordinal);   // on Core until 2026-10-16
        // The standing groups' menus (2026-10-18): Clock and Help on Core; "time" still the Timers menu it starts.
        Assert.StartsWith("Tab /tools › Core › Clock:", Invoke("/tools clock"), StringComparison.Ordinal);
        Assert.StartsWith("Tab /tools › Core › Help:", Invoke("/tools help"), StringComparison.Ordinal);
        Assert.StartsWith("Tab /tools › Core › Timers:", Invoke("/tools time"), StringComparison.Ordinal);
        Assert.StartsWith("Tab /tools › Core › Clock:", Invoke("clock menu"), StringComparison.Ordinal);
    }

    /// <summary>
    /// A title said whole wins over one it starts (2026-10-10, the user's pick: the Files tab over the File menu): /tools file is the menu,
    /// /tools files the group, whose hint names the menu's word; "file tab" is the menu alone.
    /// </summary>
    [Fact]
    public void AWholeTitle_WinsOverOneItStarts()
    {
        Assert.StartsWith("Tab /tools › Files › File:", Invoke("/tools file"), StringComparison.Ordinal);
        string group = Invoke("/tools files");
        Assert.StartsWith("Tab /tools › Files: " + HelpText.MenusTab(["File", "Image", "Video", "UNC", "Git"]), group, StringComparison.Ordinal);   // Video 2026-11-12; Obsidian on Apps since 2026-10-17
        Assert.EndsWith("\nAsk for one menu (/tools file) for its rows' defaults and what each does.", group, StringComparison.Ordinal);
        Assert.StartsWith("Tab /tools › Files › File:", Invoke("file tab"), StringComparison.Ordinal);
        Assert.DoesNotContain("Tab /tools › Files:", Invoke("file tab"));
        Assert.StartsWith("Tab /tools › Apps: ", Invoke("/tools app"), StringComparison.Ordinal);   // a start still finds one
    }

    /// <summary>The picture rows' own menu (2026-10-10, the user's ask): /tools image answers it, and a row on it names the menu as its place.</summary>
    [Fact]
    public void TheImageMenu_IsFound_AndItsRowsNameIt()
    {
        Assert.StartsWith("Tab /tools › Files › Image:", Invoke("/tools image"), StringComparison.Ordinal);
        Assert.Contains("\n  Where: /tools › Files › Image › Edit mode (open /tools, go to the Files tab, then Image on the second row of tabs, Enter on the row edits it)\n", Invoke("Edit mode", "setting"));
    }

    /// <summary>A group tab (2026-10-09) lists its menus and their rows' names, and says how to ask for one. Pinned.</summary>
    [Fact]
    public void AGroupTab_ListsItsMenus_AndTheirRowsNames()
    {
        string text = Invoke("/tools database");

        Assert.StartsWith("Tab /tools › Databases: " + HelpText.MenusTab(["SQL", "MySQL", "PostgreSQL", "Oracle", "SQLite", "DuckDB"]) + "\n- SQL: SQL tools, SQL mode, ", text, StringComparison.Ordinal);
        Assert.Contains("\n- Oracle: Oracle tools, ", text);
        Assert.EndsWith("\nAsk for one menu (/tools sql) for its rows' defaults and what each does.", text, StringComparison.Ordinal);
        Assert.Equal("the menus Print, Camera (a second row of tabs under the tab; ←/→ step through them)", HelpText.MenusTab(["Print", "Camera"]));
        Assert.Equal([(ToolsText.CoreTabTitle, "Shell"), (ToolsText.CoreTabTitle, "Web"), (ToolsText.CoreTabTitle, ToolsText.SkillsMenuTitle), (ToolsText.CoreTabTitle, ToolsText.SessionsMenuTitle), (ToolsText.CoreTabTitle, "Ask"), (ToolsText.CoreTabTitle, ToolsText.HelpMenuTitle), (ToolsText.CoreTabTitle, ToolsText.ClockMenuTitle), (ToolsText.CoreTabTitle, ToolsText.TimersMenuTitle), (ToolsText.FilesTabTitle, "File")], HelpLocation.Menus("/tools").Take(9));   // Skills after Timers since 2026-11-30 (the user's pick); Sessions between Timers and Ask since 2026-11-21; Clock and Help since 2026-10-18   // the user's order since 2026-10-16 (Network to Admin)   // Network after Web later still on 2026-10-15 (the admin-tools plan)   // Timers before Options since later on 2026-10-15   // the Standard group first since later on 2026-10-10, then Files; Shopping before Options on 2026-10-11 until it went to Home later that day
        Assert.Equal([(SettingsMenu.ClientTabTitle, "Interface"), (SettingsMenu.ClientTabTitle, SettingsMenu.LlmTabTitle), (SettingsMenu.ClientTabTitle, "Sessions"), (SettingsMenu.ClientTabTitle, SettingsMenu.WebUiTabTitle), (SettingsMenu.ClientTabTitle, SettingsMenu.VoiceTabTitle)], HelpLocation.Menus("/settings").Take(5));   // Botchat off Client, a root tab, since 2026-12-07   // LLM second under Client since 2026-12-06   // TTS and STT under Client since 2026-12-05   // Self-hosted after Common (Embedded there for part of 2026-12-04)   // Web UI before Botchat, Toolbars a root tab, 2026-11-29   // the Servers and Voice groups since 2026-10-10; Common and Http (the Model tab) later that day; the Client group first later still; Web UI under Client since 2026-10-14; Toolbars after it since 2026-11-21
    }

    [Fact]
    public void ATabWithoutSettings_SaysWhatItLists()
    {
        Assert.Equal("Tab /tools › Offered: " + HelpText.ListTab("/tools", ToolsText.OfferedTabTitle), Invoke("/tools offered"));
    }

    [Fact]
    public void APane_ListsEveryTab_WithItsRowsNames()
    {
        string text = Invoke("/skills");

        Assert.StartsWith("Pane /skills: " + HelpText.SkillsPaneSummary + ".\n", text, StringComparison.Ordinal);
        Assert.Contains("\n- Offered: " + HelpText.ListTab("/skills", "Offered"), text);
        Assert.Contains("\n- Options: " + string.Join(", ", HelpLocation.OnTab("/skills", "Options").Select(r => r.Label)), text);
    }

    [Fact]
    public void Keys_ListEveryKey_AndAKeyByItself()
    {
        string keys = Invoke("keyboard shortcuts");
        Assert.StartsWith(HelpText.KeysHeading + "\n- Enter: ", keys, StringComparison.Ordinal);
        Assert.EndsWith(HelpText.KeysTail, keys, StringComparison.Ordinal);
        Assert.Equal(keys, Invoke(kind: "keys"));
        Assert.Equal("Key Ctrl+H: open the help (/help)", Invoke("ctrl+h"));   // the command back in brackets on one line (its own column on the tab since 2026-10-05)
        // The line's undo, worded "on the line" apart from /undo's files, and /sessions' new chord (2026-11-29).
        Assert.Equal("Key Ctrl+Z: undo the last edit on the line (a word at a time" + (OperatingSystem.IsMacOS() ? "; Cmd+Z is the terminal's)" : ")"), Invoke("ctrl+z"));
        Assert.Equal("Key Ctrl+Alt+E: open /usage on its Sessions tab (/sessions)", Invoke("ctrl+alt+e"));
    }

    [Fact]
    public void PlainWords_ScoreTheSettingNamedLikeThemFirst()
    {
        string text = Invoke("how do I change the push to talk key");

        Assert.StartsWith(HelpText.MatchesHeading("how do I change the push to talk key") + "\n\nSetting STT push-to-talk key\n", text, StringComparison.Ordinal);
    }

    [Fact]
    public void PlainWords_UnderACommandKind_FindOnlyCommands()
    {
        string text = Invoke("photo webcam", "command");

        Assert.StartsWith(HelpText.MatchesHeading("photo webcam") + "\n\nCommand /camera:", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Setting ", text);
    }

    [Fact]
    public void NothingMatching_SaysSo()
    {
        Assert.Equal(HelpText.NothingFound("zzqx plorb"), Invoke("zzqx plorb"));
    }

    [Fact]
    public void ABadKind_IsAnErrorSentence()
    {
        Assert.Equal("Unknown kind 'color'; use any, command, setting, pane, keys, tool, interface, startup or files.", Invoke("x", "color"));
    }

    /// <summary>Endpoints (Self-hosted until 2026-12-18, Http until 2026-12-04) answers to its spaced name and its old one, as Home Assistant does to its README name.</summary>
    [Fact]
    public void TheSelfHostedTab_AnswersToItsOldName_AndSpaced()
    {
        string expected = "Tab /settings › " + SettingsMenu.LocalTabTitle + " › " + SettingsMenu.SelfHostedTabTitle + ":";
        foreach (string asked in new[] { "/settings endpoints", "/settings self-hosted", "/settings self hosted", "/settings selfhosted", "/settings http" })
        {
            Assert.StartsWith(expected, Invoke(asked), StringComparison.Ordinal);
        }
    }

    /// <summary>The Sampling tab (2026-12-30; Common from 2026-12-18) answers with its two rows, to its old name too, and every row that was on the two tabs to the names it wore before.</summary>
    [Fact]
    public void TheSamplingTab_AnswersWithItsRows_AndTheOldNamesStillFindThem()
    {
        foreach (string asked in new[] { "/settings sampling", "/settings common" })
        {
            string tab = Invoke(asked);
            Assert.StartsWith("Tab /settings › " + SettingsMenu.LocalTabTitle + " › " + SettingsMenu.LocalSamplingTabTitle + ":", tab, StringComparison.Ordinal);
            Assert.All(new[] { "Your values", "Model cards" }, row => Assert.Contains(row, tab, StringComparison.Ordinal));
            Assert.DoesNotContain("Preserve thinking", tab, StringComparison.Ordinal);
        }

        foreach (var (old, field) in new[]
        {
            ("LLM servers", SettingsField.LlmServers), ("LLM preserve thinking", SettingsField.LlmPreserveThinking), ("Common preserve thinking", SettingsField.LlmPreserveThinking),
            ("Sampling", SettingsField.LlmSampling), ("LLM sampling", SettingsField.LlmSampling), ("Sampling cards", SettingsField.LlmSamplingCards), ("LLM sampling cards", SettingsField.LlmSamplingCards),
        })
        {
            Assert.StartsWith("Setting " + SettingsMenu.FieldName(field) + "\n", Invoke(old, "setting"), StringComparison.Ordinal);   // a bare "sampling" is the command's too
            Assert.Contains(NeonHelp.FindSettings(old), r => r.Field == field);
        }
    }

    /// <summary>The Model tab (LLM until 2026-12-12) answers to its old name, and its rows to theirs (<c>llm context length</c>).</summary>
    [Fact]
    public void TheModelTab_AnswersToItsOldName()
    {
        string expected = "Tab /settings › " + SettingsMenu.ClientTabTitle + " › " + SettingsMenu.LlmTabTitle + ":";
        foreach (string asked in new[] { "/settings model", "/settings llm" })
        {
            Assert.StartsWith(expected, Invoke(asked), StringComparison.Ordinal);
        }

        Assert.StartsWith("Setting Context length\n", Invoke("llm context length"), StringComparison.Ordinal);
    }

    /// <summary>The Interface tab (Chat until 2026-12-28) answers to its old name, its rows to theirs, and Options' five to where they were.</summary>
    [Fact]
    public void TheInterfaceTab_AnswersToItsOldName_AndItsRowsToTheirOldTabs()
    {
        string expected = "Tab /settings › " + SettingsMenu.ClientTabTitle + " › " + SettingsMenu.InterfaceTabTitle + ":";
        foreach (string asked in new[] { "/settings interface", "/settings chat" })
        {
            Assert.StartsWith(expected, Invoke(asked), StringComparison.Ordinal);
        }

        Assert.StartsWith("Setting Show markdown\n", Invoke("chat show markdown"), StringComparison.Ordinal);
        Assert.StartsWith("Setting Show file diffs\n", Invoke("options show file diffs"), StringComparison.Ordinal);
        Assert.Contains(NeonHelp.FindSettings("chat"), r => r.Field == SettingsField.Theme);
        var options = NeonHelp.FindSettings("options").Select(r => r.Field).ToList();
        Assert.All(new[] { SettingsField.ToolCollapseCount, SettingsField.CodeCollapseCount, SettingsField.ShowFileDiffs, SettingsField.DiffMaxLines, SettingsField.DiffCollapseCount, SettingsField.ToolsDollarMention, SettingsField.SkillHashMention },
            f => Assert.Contains(f, options));
    }

    /// <summary>The WebUI tab (Web UI until 2026-12-29) answers to both spellings, and so do its rows in a search.</summary>
    [Fact]
    public void TheWebUiTab_AnswersToBothSpellings_AndSoDoItsRows()
    {
        string expected = "Tab /settings › " + SettingsMenu.ClientTabTitle + " › " + SettingsMenu.WebUiTabTitle + ":";
        foreach (string asked in new[] { "/settings webui", "/settings web ui", "webui tab", "Web UI tab" })
        {
            Assert.StartsWith(expected, Invoke(asked), StringComparison.Ordinal);
        }

        foreach (string asked in new[] { "webui port", "web ui port" })
        {
            Assert.StartsWith("Setting Port\n", Invoke(asked), StringComparison.Ordinal);
            Assert.Equal(SettingsField.WebUiPort, NeonHelp.FindSettings(asked)[0].Field);
        }

        Assert.All(SettingsMenu.TabFields[(int)SettingsTab.WebUi], f => Assert.Contains(NeonHelp.FindSettings("web ui"), r => r.Field == f));
        Assert.Equal(SettingsField.WebUi, NeonHelp.FindSettings("web ui")[0].Field);
    }

    /// <summary>The Mentions tab (2026-12-28): each row answers to its old name, its signs too, and to its tab's name with its own.</summary>
    [Theory]
    [InlineData("@-mention folder mode", SettingsField.FileMentionFolderMode)]
    [InlineData("#-mention enabled", SettingsField.SkillHashMention)]
    [InlineData("$-mention enabled", SettingsField.ToolsDollarMention)]
    [InlineData("^-mention enabled", SettingsField.ComfyStarMention)]
    [InlineData("UNC *-mention enabled", SettingsField.UncCaretMention)]
    [InlineData("%-mention enabled", SettingsField.DatabasePercentMention)]
    public void AMentionRow_AnswersToItsOldName(string old, SettingsField field)
    {
        string row = "Setting " + SettingsMenu.FieldName(field) + "\n";
        foreach (string query in new[] { old, "mentions " + SettingsMenu.FieldName(field) })
        {
            string answer = Invoke(query);
            Assert.StartsWith(row, answer, StringComparison.Ordinal);
            Assert.DoesNotContain("\n\nSetting ", answer, StringComparison.Ordinal);   // that row alone
        }

        Assert.Contains(NeonHelp.FindSettings(old), r => r.Field == field);
        Assert.Contains(NeonHelp.FindSettings("mentions"), r => r.Field == field);
    }

    /// <summary>The six old switches, a row a database type until 2026-12-29: each name still finds the one that covers them all.</summary>
    [Theory]
    [InlineData("SQL")]
    [InlineData("MySQL")]
    [InlineData("PostgreSQL")]
    [InlineData("Oracle")]
    [InlineData("SQLite")]
    [InlineData("DuckDB")]
    public void AnOldDatabaseMention_FindsTheOneRow(string family) =>
        Assert.Contains(NeonHelp.FindSettings(family + " %-mention"), r => r.Field == SettingsField.DatabasePercentMention);

    /// <summary>The Voice tab (2026-12-29) answers to its name and its two old ones, and its own rows come first for "voice".</summary>
    [Fact]
    public void TheVoiceTab_AnswersToItsOldTabs_AndVoiceFindsTtsVoiceFirst()
    {
        string expected = "Tab /settings › " + SettingsMenu.ClientTabTitle + " › " + SettingsMenu.VoiceTabTitle + ":";
        foreach (string asked in new[] { "tts tab", "stt tab", "voice tab" })
        {
            Assert.StartsWith(expected, Invoke(asked), StringComparison.Ordinal);
        }

        Assert.Equal(SettingsField.TtsVoice, NeonHelp.FindSettings("voice")[0].Field);
        Assert.Equal(SettingsField.TtsVoice, NeonHelp.FindSettings("tts voice")[0].Field);
    }

    /// <summary>A mention's sign is let go in a search, so "% databases" must not be the one answer to a bare "databases", nor "$ tools" to "tools".</summary>
    [Theory]
    [InlineData("sql")]
    [InlineData("mysql")]
    [InlineData("postgresql")]
    [InlineData("oracle")]
    [InlineData("sqlite")]
    [InlineData("duckdb")]
    [InlineData("databases")]
    [InlineData("tools")]
    [InlineData("skills")]
    [InlineData("files")]
    [InlineData("unc shares")]
    [InlineData("comfyui workflows")]
    public void AMentionRow_IsNeverTheLoneAnswerToItsPlainWord(string word)
    {
        foreach (string? kind in new[] { null, "setting" })
        {
            string bare = Invoke(word, kind);
            Assert.False(bare.StartsWith("Setting ", StringComparison.Ordinal) && bare.Contains("› " + SettingsMenu.MentionsTabTitle + " ›", StringComparison.Ordinal)
                && !bare.Contains("\n\n", StringComparison.Ordinal), bare);
        }
    }

    /// <summary>
    /// A command answers to its own name and forms, and a command that is also a setting's plain name ("/theme") stays the command.
    /// (A setting named as a command, "/copy user prompt", answered to its whole name from 2026-12-04 until it retired on 2026-12-05.)
    /// </summary>
    [Fact]
    public void ASlashNamedSetting_AnswersToItsWholeName_TheCommandsToTheirs()
    {
        Assert.StartsWith("Command /copy:", Invoke("/copy"), StringComparison.Ordinal);
        Assert.StartsWith("Command /copy:", Invoke("/copy --thinking"), StringComparison.Ordinal);
        Assert.StartsWith("Command /theme:", Invoke("/theme"), StringComparison.Ordinal);
        Assert.StartsWith("Setting Show thinking\n", Invoke("Show thinking"), StringComparison.Ordinal);
    }

    /// <summary>
    /// The Web UI tab's short names (2026-12-18): a bare "video" still answers what it did, never the switch alone; with the tab's name, by its old
    /// name or as a setting, the row answers, here and in the /settings search.
    /// </summary>
    [Theory]
    [InlineData("chat", SettingsField.WebUiChatControls, "Chat controls")]
    [InlineData("voice", SettingsField.WebUiVoice, "Voice controls")]
    [InlineData("home", SettingsField.WebUiHomeControls, "Home controls")]
    [InlineData("shopping", SettingsField.WebUiShoppingControls, "Shopping controls")]
    [InlineData("video", SettingsField.WebUiYouTubeControls, "Video controls")]
    [InlineData("bot check", SettingsField.WebUiBotCheckControl, "Bot check control")]
    [InlineData("theme", SettingsField.WebUiProfileTheme, "Profile theme")]
    public void AWebUiRowsPlainWord_IsNotItsAnswer_ButItsTabsNameAndItsOldNameAre(string word, SettingsField field, string oldName)
    {
        string row = "Setting " + SettingsMenu.FieldName(field) + "\n";
        string place = HelpLocation.Of(field).Path;
        Assert.Equal(word, SettingsMenu.FieldName(field).ToLowerInvariant());
        Assert.Equal([oldName], HelpLocation.OldNames(field));
        foreach (string? kind in new[] { null, "setting" })
        {
            string bare = Invoke(word, kind);
            Assert.False(bare.StartsWith(row + "  Where: " + place + " ", StringComparison.Ordinal) && !bare.Contains("\n\n", StringComparison.Ordinal), bare);
        }

        foreach (string query in new[] { "web ui " + word, oldName, "Web UI " + oldName })
        {
            string answer = Invoke(query);
            Assert.StartsWith(row, answer, StringComparison.Ordinal);
            Assert.Contains(place, answer, StringComparison.Ordinal);
        }

        Assert.Contains(NeonHelp.FindSettings("web ui " + word), r => r.Field == field);
        Assert.Equal(field, NeonHelp.FindSettings(oldName)[0].Field);
    }

    /// <summary>The other renames: the old name still finds the row.</summary>
    [Theory]
    [InlineData("connection details", SettingsField.WebUiConnectionDetails)]
    [InlineData("sign in mode", SettingsField.WebUiSignInMode)]
    [InlineData("browser botcheck window", SettingsField.WebBrowserBotcheckWindow)]
    [InlineData("embedded models", SettingsField.EmbeddedModels)]   // Embedded catalog since 2026-12-23
    public void ARenamedRow_AnswersToItsOldName(string query, SettingsField field)
    {
        Assert.StartsWith("Setting " + SettingsMenu.FieldName(field) + "\n", Invoke(query), StringComparison.Ordinal);
        Assert.Contains(NeonHelp.FindSettings(query), r => r.Field == field);
    }

    [Fact]
    public void ALongAnswer_IsCut_WithTheNote()
    {
        string text = Invoke("/settings chat");
        string capped = HelpText.Cap(text + "\n" + new string('x', HelpText.MaxChars));

        Assert.True(capped.Length <= HelpText.MaxChars, capped.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.EndsWith("\n" + HelpText.CutNote, capped, StringComparison.Ordinal);
        Assert.Same(text, HelpText.Cap(text));
    }

    /// <summary>
    /// The code audit's ten help lines (2026-10-18; eleven since 2026-10-21, the stop tone) hold to the 200-character first sentence: <see cref="HelpText.FirstSentence"/> cuts a
    /// longer one with "…" in silence in the model's listings.
    /// </summary>
    [Fact]
    public void TheCodeAuditsHelpLines_HaveAFirstSentenceNeverCut()
    {
        var settings = new[] { SettingsField.CodeAuditPasses, SettingsField.CodeAuditCleanPasses, SettingsField.CodeAuditLowKeepsStreak, SettingsField.CodeAuditAskUser, SettingsField.CodeAuditFocus, SettingsField.CodeAuditWebResearch, SettingsField.CodeAuditPassToolCalls, SettingsField.CodeAuditStopTone }
            .Select(HelpSettings.Describe);
        var forms = HelpCommands.Commands.Single(c => c.Command == "/code").Forms.Where(f => f.Syntax.StartsWith("/code audit", StringComparison.Ordinal)).Select(f => f.Meaning);   // /code-audit's own entry until 2026-12-14
        var lines = settings.Concat(forms).ToList();
        Assert.Equal(12, lines.Count);
        Assert.All(lines, line => Assert.False(HelpText.FirstSentence(line).EndsWith('…'), line));
    }

    /// <summary>Confirm focus by change's help line (2026-11-18, Phase 3 item 3) holds to the 200-character first sentence, and names both reviews.</summary>
    [Fact]
    public void TheConfirmFocusByChangeHelpLine_HasAFirstSentenceNeverCut_AndNamesBoth()
    {
        string line = HelpSettings.Describe(SettingsField.ConfirmFocusByChange);
        string first = HelpText.FirstSentence(line);
        Assert.False(first.EndsWith('…'), line);
        Assert.Contains("gap review", first, StringComparison.Ordinal);
        Assert.Contains("code audit", first, StringComparison.Ordinal);
    }

    [Fact]
    public void FirstSentence_StopsAtTheFirstFullStop_AndCapsALongOne()
    {
        Assert.Equal("One.", HelpText.FirstSentence("One. Two."));
        Assert.Equal("No stop", HelpText.FirstSentence("No stop"));
        Assert.Equal(200, HelpText.FirstSentence(new string('a', 300)).Length);
    }

    // ── The tool ─────────────────────────────────────────────────────────────

    [Fact]
    public void Schema_HasAnOptionalQueryAndKind()
    {
        Assert.Equal("neon_help", NeonHelpTool.ToolName);
        Assert.Equal(NeonHelpTool.ToolName, _tool.Name);
        Assert.Contains("NeonSidekick's own manual", _tool.Description);

        var schema = _tool.JsonSchema;
        Assert.Equal("object", schema.GetProperty("type").GetString());
        var properties = schema.GetProperty("properties");
        Assert.Equal([NeonHelpTool.QueryArgument, NeonHelpTool.KindArgument], properties.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Equal(HelpText.Kinds, properties.GetProperty("kind").GetProperty("enum").EnumerateArray().Select(e => e.GetString()!).ToArray());
        Assert.False(schema.TryGetProperty("required", out _));
    }

    [Fact]
    public void PlanMode_KeepsIt()
    {
        Assert.True(PlanTools.Allowed(NeonHelpTool.ToolName));
    }

    [Fact]
    public void TheRule_RidesAfterTheFileRule_OnlyWhileOffered()
    {
        Assert.Equal(Assistant.OperatingRules + " " + Assistant.HelpRule, Assistant.DefaultRules(markdown: false, tools: true, help: true));
        Assert.Equal(Assistant.OperatingRules, Assistant.DefaultRules(markdown: false, tools: true));
        Assert.DoesNotContain(Assistant.HelpRule, Assistant.DefaultRules(markdown: false, tools: false, help: true));
        Assert.Contains(NeonHelpTool.ToolName, Assistant.HelpRule);
    }

    [Fact]
    public void TheGroup_SortsAmongTheOthers_UnderItsSwitch_AndCountsASwitchedOffTool()
    {
        var help = ChatScreen.HelpTools();
        var groups = SystemPromptSummary.ToolGroups([], [], [], [], memoryEnabled: false, disabled: ToolsText.DisabledSet([NeonHelpTool.ToolName]), help: help);

        // Alphabetical since 2026-10-04 (the user's ask; after the timers, where the turn offers it, until then).
        Assert.Equal(["Clock (0)", "Files (0)", HelpText.GroupTitle + " (0 of 1)", "Memory (0)", "Timers (0)"], groups.Select(g => g.Name).ToArray());
        var group = groups[2];
        Assert.Equal(SettingsField.HelpTools, group.Switch);   // its own switch since 2026-10-18 (none until then)
        Assert.False(group.Offers(NeonHelpTool.ToolName));
    }

    /// <summary>The settings search's finder (2026-10-04): the name first, the description after, the shorter name on a tie; none for no word.</summary>
    [Fact]
    public void FindSettings_ScoresNameOverDescription()
    {
        var found = NeonHelp.FindSettings("tts voice");
        Assert.Equal(SettingsField.TtsVoice, found[0].Field);
        Assert.All(NeonHelp.FindSettings("wake phrase").Take(1), r => Assert.Equal(SettingsField.SttWakePhrase, r.Field));
        Assert.Empty(NeonHelp.FindSettings("   "));
        Assert.True(NeonHelp.FindSettings("a", max: 3).Count <= 3);
    }

    /// <summary>The rows that left the Self-hosted tab (2026-12-18) are still found by its name (2026-12-19).</summary>
    [Fact]
    public void TheOldLocalTab_FindsTheRowsItHeld()
    {
        foreach (var field in new[] { SettingsField.LlmServers, SettingsField.LlmPreserveThinking, SettingsField.LlmSampling, SettingsField.LlmSamplingCards })
        {
            Assert.EndsWith(" Self-hosted", HelpLocation.SearchName(HelpLocation.Rows.Single(r => r.Field == field)), StringComparison.Ordinal);
        }

        Assert.DoesNotContain(HelpLocation.Rows.Where(r => r.Field == SettingsField.WebUi), r => HelpLocation.SearchName(r).Contains("Self-hosted", StringComparison.Ordinal));
    }
}

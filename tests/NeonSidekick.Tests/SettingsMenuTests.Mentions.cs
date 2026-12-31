using System.Text.RegularExpressions;
using NeonSidekick.App;
using NeonSidekick.Help;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// 2026-12-28, the user's asks: every mention's switch on <c>/settings</c> › Client › Mentions, <c>@</c>'s own among them, the folds and diffs off
/// <c>/tools</c> › Core › Options onto the Interface tab, and that tab's name, Chat until then.
/// </summary>
public partial class SettingsMenuTests
{
    /// <summary>The keys that reach <paramref name="field"/>'s row from the pane's first tab: → a tab at a time, ↓ a row at a time (a heading is no stop).</summary>
    private static ConsoleKeyInfo[] ToField(SettingsTab tab, SettingsField field) =>
        [.. Enumerable.Repeat(Keys.Right, (int)tab), .. Enumerable.Repeat(Keys.Down, SettingsMenu.TabFields[(int)tab].ToList().IndexOf(field))];

    private static readonly SettingsField[] s_mentions =
    [
        SettingsField.FileAtMention, SettingsField.FileMentionFolderMode, SettingsField.SkillHashMention, SettingsField.ToolsDollarMention,
        SettingsField.DatabasePercentMention, SettingsField.UncCaretMention, SettingsField.ComfyStarMention,   // one % row, and ^ and * traded (2026-12-29)
    ];

    /// <summary>A new mention setting first fails here: it goes on the Mentions tab, not on its family's.</summary>
    [Fact]
    public void EveryMentionSetting_IsOnTheMentionsTab_AndNowhereElse()
    {
        Assert.Equal(s_mentions, SettingsMenu.TabFields[(int)SettingsTab.Mentions]);
        Assert.Equal(s_mentions.Order(), Enum.GetValues<SettingsField>().Where(f => f.ToString().Contains("Mention", StringComparison.Ordinal)).Order());
        var elsewhere = SettingsMenu.TabFields.Where((_, tab) => tab != (int)SettingsTab.Mentions).Concat(SettingsMenu.ToolsTabFields)
            .Concat(SettingsMenu.SkillsTabFields).Concat(SettingsMenu.McpTabFields).Concat(SettingsMenu.CommandsTabFields).SelectMany(t => t);
        Assert.Empty(elsewhere.Intersect(s_mentions));
        Assert.Equal(["@ files", "@ folder pick", "# skills", "$ tools", "% databases", "^ UNC shares", "* ComfyUI workflows"], s_mentions.Select(SettingsMenu.FieldName));
        Assert.Equal(["Autocomplete"], SettingsMenu.TabSections[SettingsTab.Mentions].Select(s => s.Title));
        Assert.Equal("Mentions", SettingsMenu.TabTitles[(int)SettingsTab.Mentions]);
        // Every one but the folder pick is an on/off row, on by default, and read at the keystroke.
        var fresh = new AppSettingsData();
        Assert.All(s_mentions.Where(f => f != SettingsField.FileMentionFolderMode), f => Assert.True(SettingsMenu.IsToggle(f) && SettingsMenu.IsOn(f, fresh) && !SettingsMenu.RefusedMidTurn(f), f.ToString()));
    }

    /// <summary>A mention's list is empty while its source is off, and the row's footer says which switch: on its family's tab the switch was right above.</summary>
    [Theory]
    [InlineData(SettingsField.SkillHashMention, "Agent skills is off, so # lists nothing.")]
    [InlineData(SettingsField.ToolsDollarMention, "Model › Offer tools is off, so $ lists nothing.")]
    [InlineData(SettingsField.UncCaretMention, "UNC tools is off, so ^ lists nothing.")]
    [InlineData(SettingsField.ComfyStarMention, "ComfyUI tools is off, so * lists nothing.")]
    [InlineData(SettingsField.DatabasePercentMention, "Every database's tools are off, so % lists nothing.")]
    public void AMentionWhoseSourceIsOff_SaysSo(SettingsField field, string expected)
    {
        var off = new AppSettingsData { AgentSkills = false, LlmOfferTools = false, UncTools = false, ComfyTools = false, SqlTools = false, MySqlTools = false, PostgresTools = false, OracleTools = false, SqliteTools = false, DuckDbTools = false };
        Assert.Equal(expected, SettingsMenu.MentionNote(field, off, () => true));
        _settings.Update(d => { d.AgentSkills = d.LlmOfferTools = d.UncTools = d.ComfyTools = d.SqlTools = d.MySqlTools = d.PostgresTools = d.OracleTools = d.SqliteTools = d.DuckDbTools = false; });
        Assert.EndsWith(" " + expected, _menu.FieldFooter(field, _settings.Current).Text);

        var on = new AppSettingsData { AgentSkills = true, LlmOfferTools = true, UncTools = true, ComfyTools = true, ComfyUrl = "http://gpu-box:8188", SqlTools = true, MySqlTools = true, PostgresTools = true, OracleTools = true, SqliteTools = true, DuckDbTools = true };
        Assert.Null(SettingsMenu.MentionNote(field, on, () => true));
    }

    [Fact]
    public void AMentionsNote_TheOtherReasons_AndNoneWhenTheRowItselfIsOff()
    {
        var data = new AppSettingsData { AgentSkills = true, LlmOfferTools = false, ComfyTools = true, ComfyUrl = "" };
        Assert.Equal("Model › Offer tools is off, so # lists nothing.", SettingsMenu.MentionNote(SettingsField.SkillHashMention, data, () => true));
        Assert.Equal("ComfyUI › URL isn't set, so * lists nothing.", SettingsMenu.MentionNote(SettingsField.ComfyStarMention, data, () => true));
        data.ComfyUrl = "http://gpu-box:8188";
        Assert.Equal("No ComfyUI workflow is offered, so * lists nothing.", SettingsMenu.MentionNote(SettingsField.ComfyStarMention, data, () => false));
        data.SkillHashMention = false;
        Assert.Null(SettingsMenu.MentionNote(SettingsField.SkillHashMention, data, () => true));
        Assert.Null(SettingsMenu.MentionNote(SettingsField.FileAtMention, data, () => false));   // @ needs nothing on the PC
        Assert.Null(SettingsMenu.MentionNote(SettingsField.Theme, data, () => false));
    }

    /// <summary>One % row for the six families (2026-12-29): any one with its tools on is something to list, so the note waits for all six.</summary>
    [Fact]
    public void TheDatabasesNote_SaysNothing_WhileOneFamilysToolsAreOn()
    {
        Action<AppSettingsData>[] on = [d => d.SqlTools = true, d => d.OracleTools = true, d => d.MySqlTools = true, d => d.SqliteTools = true, d => d.DuckDbTools = true, d => d.PostgresTools = true];
        Assert.All(on, set =>
        {
            var data = new AppSettingsData { SqlTools = false, OracleTools = false, MySqlTools = false, SqliteTools = false, DuckDbTools = false, PostgresTools = false };
            Assert.NotNull(SettingsMenu.MentionNote(SettingsField.DatabasePercentMention, data, () => true));
            set(data);
            Assert.Null(SettingsMenu.MentionNote(SettingsField.DatabasePercentMention, data, () => true));
        });
    }

    [Fact]
    public async Task OnThePane_FileAtMention_IsTheMentionsTabsFirstRow_AndSaves()
    {
        var (menu, pane) = PaneMenu();
        Push([.. ToField(SettingsTab.Mentions, SettingsField.FileAtMention), Keys.Char(' '), Keys.Escape]);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        Assert.False(_settings.Current.FileAtMention);
        Assert.Contains("▸ @ files                      on\n", Output);
        Assert.Contains("▸ @ files                      off\n", Output);
        PaneMessage.AssertOnRule(Output, "@ files: off");
        pane.Dispose();
    }

    /// <summary>The tab is Interface since 2026-12-28: no doc and no string the app shows still sends anyone to "Chat › …". Comments keep their history.</summary>
    [Fact]
    public void NoDocAndNoString_StillNamesTheChatTab() =>
        AssertNoDocAndNoString(new Regex("(?<!WebUI › )(?<![A-Za-z])Chat › |Client › Chat(?![A-Za-z])", RegexOptions.CultureInvariant));

    /// <summary>The tab is WebUI since 2026-12-29 (the user's ask): no path spells it "Web UI", the feature's name and its switch's.</summary>
    [Fact]
    public void NoDocAndNoString_StillSpellsTheWebUiTabAsTwoWords() =>
        AssertNoDocAndNoString(new Regex("Web UI ›|› Web UI", RegexOptions.CultureInvariant));

    /// <summary>No line of the docs and no string of the app's matches <paramref name="old"/>; its comments may.</summary>
    private static void AssertNoDocAndNoString(Regex old)
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "NeonSidekick.slnx")))
        {
            root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("no repo above " + AppContext.BaseDirectory);
        }

        foreach (string doc in Directory.EnumerateFiles(Path.Combine(root, "docs"), "*.md").Append(Path.Combine(root, "README.md")))
        {
            Assert.All(File.ReadAllLines(doc), line => Assert.False(old.IsMatch(line), Path.GetFileName(doc) + ": " + line));
        }

        var quoted = new Regex("\"(?:[^\"\\\\]|\\\\.)*\"|//.*", RegexOptions.CultureInvariant);   // a string whole, so its // isn't a comment; a comment to the line's end
        string source = Path.Combine(root, "src", "NeonSidekick");
        foreach (string file in Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(source, file);
            if (relative.StartsWith("obj", StringComparison.Ordinal) || relative.StartsWith("bin", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (string line in File.ReadLines(file).Where(l => old.IsMatch(l)))
            {
                Assert.All(quoted.Matches(line).Cast<Match>().Where(m => m.Value[0] == '"'), m => Assert.False(old.IsMatch(m.Value), relative + ": " + m.Value));
            }
        }
    }

    // ── The folds and diffs, on /tools › Core › Options until 2026-12-28 ─────

    [Fact]
    public async Task OnThePane_DiffMaxLines_OnInterface_Typed_ZeroIsTheHeaderAlone_OutOfRangeRefused()
    {
        // Later on 2026-10-03: under Show file diffs; 0 to 500, 10 by default (40 until later that day), 0 = the header line alone.
        var (menu, pane) = PaneMenu();
        Push([.. ToField(SettingsTab.Interface, SettingsField.DiffMaxLines), Keys.Enter]);   // Edit diff max lines: the typed slot with "10"
        Push(Keys.Backspace, Keys.Backspace, Keys.Char('5'), Keys.Char('0'), Keys.Char('1'), Keys.Enter);   // refused: 501
        Push(Keys.Enter, Keys.Backspace, Keys.Backspace, Keys.Char('0'), Keys.Enter);        // 0: the header alone
        Push(Keys.Enter, Keys.Backspace, Keys.Char('1'), Keys.Char('2'), Keys.Enter);        // 12
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(12, _settings.Current.DiffMaxLines);
        Assert.Contains("Edit diff max lines " + SettingsMenu.DiffMaxLinesRangeError + "; keeping 10.", Output);
        PaneMessage.AssertOnRule(Output, "Edit diff max lines: header only");
        PaneMessage.AssertOnRule(Output, "Edit diff max lines: 12 lines");
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_DiffCollapseCount_OnInterface_Typed_ZeroIsOff_OutOfRangeRefused()
    {
        // 2026-10-04, the user's ask and place: under Edit diff max lines; 0 to 500, 10 by default, 0 = off.
        var (menu, pane) = PaneMenu();
        Push([.. ToField(SettingsTab.Interface, SettingsField.DiffCollapseCount), Keys.Enter]);   // Diff collapse count: the typed slot with "10"
        Push(Keys.Backspace, Keys.Backspace, Keys.Char('5'), Keys.Char('0'), Keys.Char('1'), Keys.Enter);   // refused: 501
        Push(Keys.Enter, Keys.Backspace, Keys.Backspace, Keys.Char('0'), Keys.Enter);        // 0: off
        Push(Keys.Enter, Keys.Backspace, Keys.Char('5'), Keys.Enter);                        // 5
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(5, _settings.Current.DiffCollapseCount);
        Assert.Contains("Diff collapse count " + SettingsMenu.DiffCollapseCountRangeError + "; keeping 10.", Output);
        PaneMessage.AssertOnRule(Output, "Diff collapse count: off");
        PaneMessage.AssertOnRule(Output, "Diff collapse count: 5 lines");
        Assert.Equal("must be 0 to 500 lines (0 = off)", SettingsMenu.DiffCollapseCountRangeError);
        Assert.Equal("Diff collapse count", SettingsMenu.FieldName(SettingsField.DiffCollapseCount));
        Assert.Equal(10, new AppSettingsData().DiffCollapseCount);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_ToolCollapseCount_OnInterface_Typed_ZeroIsOff_OutOfRangeRefused()
    {
        // On Interface under Folding since 2026-12-28, 2 by default, 0 = off.
        var (menu, pane) = PaneMenu();
        Push([.. ToField(SettingsTab.Interface, SettingsField.ToolCollapseCount), Keys.Enter]);   // Tool collapse count: the typed slot with "2"
        Push(Keys.Backspace, Keys.Char('1'), Keys.Char('0'), Keys.Char('1'), Keys.Enter);   // refused: 101
        Push(Keys.Enter, Keys.Backspace, Keys.Char('0'), Keys.Enter);                        // 0: off
        Push(Keys.Enter, Keys.Backspace, Keys.Char('5'), Keys.Enter);                        // 5
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(5, _settings.Current.ToolCollapseCount);
        Assert.Contains("Tool collapse count " + SettingsMenu.ToolCollapseCountRangeError + "; keeping 2.", Output);
        PaneMessage.AssertOnRule(Output, "Tool collapse count: off");
        PaneMessage.AssertOnRule(Output, "Tool collapse count: 5 lines");
        Assert.Equal("must be 0 to 100 lines (0 = off)", SettingsMenu.ToolCollapseCountRangeError);
        Assert.Equal("Tool collapse count", SettingsMenu.FieldName(SettingsField.ToolCollapseCount));
        Assert.False(SettingsMenu.IsToggle(SettingsField.ToolCollapseCount));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.ToolCollapseCount));
        Assert.Equal(2, new AppSettingsData().ToolCollapseCount);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_CodeCollapseCount_OnInterface_Typed_ZeroIsOff_OutOfRangeRefused()
    {
        // Later on 2026-09-22, the user's place: under Tool collapse count; 0 to 100, 20 by default, 0 = off.
        var (menu, pane) = PaneMenu();
        Push([.. ToField(SettingsTab.Interface, SettingsField.CodeCollapseCount), Keys.Enter]);   // Code collapse count: the typed slot with "20"
        Push(Keys.Backspace, Keys.Backspace, Keys.Char('1'), Keys.Char('0'), Keys.Char('1'), Keys.Enter);   // refused: 101
        Push(Keys.Enter, Keys.Backspace, Keys.Backspace, Keys.Char('0'), Keys.Enter);                      // 0: off
        Push(Keys.Enter, Keys.Backspace, Keys.Char('3'), Keys.Char('0'), Keys.Enter);                      // 30
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(30, _settings.Current.CodeCollapseCount);
        Assert.Contains("Code collapse count " + SettingsMenu.CodeCollapseCountRangeError + "; keeping 20.", Output);
        PaneMessage.AssertOnRule(Output, "Code collapse count: off");
        PaneMessage.AssertOnRule(Output, "Code collapse count: 30 lines");
        Assert.Equal("must be 0 to 100 lines (0 = off)", SettingsMenu.CodeCollapseCountRangeError);
        Assert.Equal("Code collapse count", SettingsMenu.FieldName(SettingsField.CodeCollapseCount));
        Assert.False(SettingsMenu.IsToggle(SettingsField.CodeCollapseCount));
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.CodeCollapseCount));
        Assert.Equal(20, new AppSettingsData().CodeCollapseCount);
        pane.Dispose();
    }
}

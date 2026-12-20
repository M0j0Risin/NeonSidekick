using NeonSidekick.App;
using NeonSidekick.Settings;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/tools</c> › Offered's group headings as stops (2026-11-29, Item #26, the user's ask and picks): Space switches the group, Enter
/// opens its settings; a group with no switch, or one with more than on and off, says so.
/// </summary>
public partial class ToolsMenuTests
{
    /// <summary>The Offered row of the heading of the group labeled <paramref name="label"/>.</summary>
    private int HeadingRowOf(string label) => ToolsText.HeadingGroups(Facts()).Single(h => h.Value.Label == label).Key;

    /// <summary>The ↓ presses from <paramref name="from"/> to <paramref name="to"/> on Offered, headings stops and gaps skipped.</summary>
    private int StopsBetween(int from, int to)
    {
        var rows = ToolsText.OfferedRows(Facts());
        int step = Math.Sign(to - from);
        int count = 0;
        for (int r = from + step; step != 0 && r != to + step; r += step)
        {
            if (rows[r].Markup.Length > 0)
            {
                count++;
            }
        }

        return count;
    }

    [Fact]
    public void HeadingGroups_HasAnEntryForExactlyTheHeadingRows_WithAndWithoutAFilter_AndWithTheListOff()
    {
        foreach (var filter in new[] { "", "time", "nothing-has-this" })
        {
            var facts = Facts();
            Assert.Equal(ToolsText.HeadingRows(ToolsText.OfferedRows(facts, filter)).Order(), ToolsText.HeadingGroups(facts, filter).Keys.Order());
        }

        _settings.Update(d => d.LlmOfferTools = false);
        var off = Facts();
        Assert.Equal(ToolsText.HeadingRows(ToolsText.OfferedRows(off)).Order(), ToolsText.HeadingGroups(off).Keys.Order());
        Assert.All(ToolsText.HeadingGroups(off), h => Assert.True(ToolsText.OfferedRows(off)[h.Key].Heading));
    }

    [Fact]
    public void TabAndSubOf_FindsTheSwitchsMenu_AndNullForOneOffTools()
    {
        var docker = ToolsText.TabAndSubOf(SettingsField.DockerTools, windows: true);
        Assert.NotNull(docker);
        Assert.Equal(ToolsText.AppsTabTitle, ToolsText.TabTitles[docker.Value.Tab]);
        int menu = ToolsText.ShownMenus(docker.Value.Tab, windows: true)[docker.Value.Sub];
        Assert.Equal(ToolsText.DockerTabTitle, ToolsText.MenuTitles[menu]);
        Assert.Equal(SettingsField.DockerTools, SettingsMenu.SectionedField(SettingsMenu.ToolsTabFields[menu], SettingsMenu.ToolsMenuSections[menu], docker.Value.Row));
        Assert.Null(ToolsText.TabAndSubOf(SettingsField.MemoryMode, windows: true));
        // Agent skills has a menu since 2026-11-30 (Core › Skills): Enter on the Offered tab's Skills heading jumps there.
        var skills = ToolsText.TabAndSubOf(SettingsField.AgentSkills, windows: true);
        Assert.NotNull(skills);
        Assert.Equal(ToolsText.CoreTabTitle, ToolsText.TabTitles[skills.Value.Tab]);
        Assert.Equal(ToolsText.SkillsMenuTitle, ToolsText.MenuTitles[ToolsText.ShownMenus(skills.Value.Tab, windows: true)[skills.Value.Sub]]);
    }

    [Fact]
    public async Task OnThePane_UpFromTheFirstTool_LandsOnItsHeading_AndSpaceThereSwitchesTheClock()
    {
        var (menu, pane, _) = PaneMenu();
        Push(Keys.Up, Keys.Char(' '), Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains("\n▸  Clock · 3 ", Output);
        Assert.False(_settings.Current.ClockTools);
        Assert.Empty(_settings.Current.ToolsDisabled);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_SpaceOnMemorysHeading_SaysItIsNoSwitch_NothingSaved()
    {
        var (menu, pane, _) = PaneMenu();
        string mode = _settings.Current.MemoryMode;
        var rows = ToolsText.OfferedRows(Facts());
        Down(StopsBetween(ToolsText.FirstToolRow(rows), HeadingRowOf("Memory")));
        Push(Keys.Char(' '), Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(ToolsText.HeadingNotASwitchNotice("Memory"), Output);
        Assert.Equal(mode, _settings.Current.MemoryMode);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_SpaceOnAHeading_SwitchesTheGroup_TheToolsOwnListKept_AndAgainSwitchesItBack()
    {
        var (menu, pane, _) = PaneMenu();
        var rows = ToolsText.OfferedRows(Facts());
        int files = HeadingRowOf("Files");
        Down(StopsBetween(ToolsText.FirstToolRow(rows), files));
        Push(Keys.Char(' '));
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.False(_settings.Current.FileTools);
        Assert.Empty(_settings.Current.ToolsDisabled);
        Assert.Contains("off: " + ToolsText.SwitchOffReason(SettingsField.FileTools), Output);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_EnterOnAHeading_OpensItsMenu_TheCursorOnTheSwitch()
    {
        var (menu, pane, _) = PaneMenu();
        var rows = ToolsText.OfferedRows(Facts());
        Down(StopsBetween(ToolsText.FirstToolRow(rows), HeadingRowOf("Files")));
        Push(Keys.Enter, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains("▸ " + SettingsMenu.FieldName(SettingsField.FileTools) + "  ", Output);
        Assert.True(_settings.Current.FileTools);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_AnOverriddenSwitch_IsWarnedOf_NothingSaved()
    {
        var (menu, pane, _) = PaneMenu(overriddenBy: f => f == SettingsField.FileTools ? "--no-file-tools" : null);
        var rows = ToolsText.OfferedRows(Facts());
        Down(StopsBetween(ToolsText.FirstToolRow(rows), HeadingRowOf("Files")));
        Push(Keys.Char(' '), Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.True(_settings.Current.FileTools);
        Assert.Contains(SettingsMenu.OverrideNotice("--no-file-tools"), Output);
        pane.Dispose();
    }

    [Fact]
    public void TheOfferedHint_FitsAWindow()
    {
        Assert.True(TextCells.Width(MenuFilter.Hint(ToolsText.OfferedToolsKeys, "")) <= 119);
        Assert.True(TextCells.Width(MenuFilter.Hint(ToolsText.OfferedToolsKeys, "x")) <= 119);
    }
}

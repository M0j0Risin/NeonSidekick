using NeonSidekick.App;
using NeonSidekick.Settings;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// Every settings checklist filters as you type (2026-12-23, the user's ask: "these lists can get quite large in the real world"): the rows a
/// typed word keeps, the caption that counts them, all and none on the rows shown, the buttons on Alt alone so every letter types, and a move
/// that waits for the filter to clear.
/// </summary>
public partial class ToolsMenuTests
{
    // ── the rows a filter keeps (pure) ───────────────────────────────────────

    [Fact]
    public void FilterRows_KeepsTheMatches_TheirHeadings_AndTheRowsThatAlwaysShow()
    {
        // + New (always), a heading, two entries, a blank note, a heading, one skipped entry.
        var page = new MenuPage("t", ["+ New", "── A ──", "alpha", "beta", "", "── Skipped ──", "broken"], SettingsMenu.ToggleKeys)
        {
            Headings = new HashSet<int> { 1, 5 },
            Notes = new HashSet<int> { 4 },
        };
        string?[] matches = [null, "", "alpha", "beta", "", "", "broken"];

        var all = SettingsMenu.FilterRows(page, matches, "");
        Assert.Equal([0, 1, 2, 3, 4, 5, 6], all.Kept);
        Assert.Null(all.Page.Caption);

        var some = SettingsMenu.FilterRows(page, matches, "br");
        Assert.Equal([0, 4, 5, 6], some.Kept);   // the A group goes; the blank over the Skipped heading stays under + New
        Assert.Equal([6], some.Matching);
        Assert.Equal(MenuFilter.Caption("br", 1, 3), some.Page.Caption);
        Assert.Equal(new HashSet<int> { 2 }, some.Page.Headings);
        Assert.Equal(new HashSet<int> { 1 }, some.Page.Notes);
        Assert.Contains(MenuFilter.FilteringKeys, some.Page.Hint);
        Assert.DoesNotContain("a all", MenuFilter.FilteringKeys);

        var none = SettingsMenu.FilterRows(page, matches, "zzz");
        Assert.Equal([0], none.Kept);   // + New stays, so no no-match row
        Assert.False(none.NoMatch);
    }

    [Fact]
    public void FilterRows_ADividerHidesWhileTyping_AndNothingLeftIsTheNoMatchRow()
    {
        var page = new MenuPage("t", ["one", "───", "two"], SettingsMenu.ToggleKeys);
        string?[] matches = ["one", "", "two"];
        Assert.Equal([0, 1, 2], SettingsMenu.FilterRows(page, matches, "").Kept);
        Assert.Equal([2], SettingsMenu.FilterRows(page, matches, "tw").Kept);

        var none = SettingsMenu.FilterRows(page, matches, "zzz");
        Assert.True(none.NoMatch);
        Assert.Equal([MenuFilter.NoMatchRow("zzz")], none.Page.Rows);
        Assert.True(none.Page.Placeholder);
    }

    [Fact]
    public void TheHints_FitAndDropTheirLetterAndMovePiecesWhileTyping()
    {
        foreach (string hint in (string[])[SettingsMenu.ToggleKeys, SettingsMenu.DefaultToggleKeys, SettingsMenu.LockedToggleKeys, SettingsMenu.CodeAuditFocusKeys,
            SettingsMenu.ToolbarToggleKeys, SettingsMenu.PerfBarToggleKeys, SettingsMenu.StatusBarToggleKeys, SettingsMenu.WizardSchemaKeys,
            SettingsMenu.ConnectionManagerKeys, SettingsMenu.ComfyManagerKeys])
        {
            Assert.True(TextCells.Width(MenuFilter.Closing(hint)) <= 119, hint);   // opened from the input line, Esc = close is a cell longer
            Assert.EndsWith(MenuFilter.TypeAndBackKeys, hint);
            Assert.DoesNotContain("Shift+", MenuFilter.Hint(hint, "x"));   // a filter turns the moves off, so the hint stops naming them
        }

        Assert.Equal('v', SettingsMenu.DividerKey);   // Alt+V: Alt alone answers on a filtering page, and + takes Shift
    }

    // ── on the pane ─────────────────────────────────────────────────────────

    /// <summary>A typed name narrows the connections, Alt+a offers only the ones shown, and the caption counts them.</summary>
    [Fact]
    public async Task OnThePane_TheSqlList_ATypedNameNarrowsIt_AndAltAOffersOnlyThoseShown()
    {
        SqlProfileFile($$"""{ "connections": { "aw": {{WindowsEntry}}, "bw": {{WindowsEntry}} } }""");
        var (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.SqlTabTitle, SettingsField.SqlConnectionsOffered);
        Push(Keys.Char('b'), Keys.Char('w'));
        Push(Keys.Alt('a'));
        Push(Keys.Escape, Keys.Escape, Keys.Escape);   // the filter, the list, the pane

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(["bw"], _settings.Current.SqlConnectionsOffered);
        Assert.Contains(MenuFilter.Caption("bw", 1, 2), Output);
    }

    /// <summary>A bare letter types into the filter: it never presses select all.</summary>
    [Fact]
    public async Task OnThePane_TheSqlList_ABareLetter_TypesRatherThanPressing()
    {
        SqlProfileFile($$"""{ "connections": { "aw": {{WindowsEntry}} } }""");
        var (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.SqlTabTitle, SettingsField.SqlConnectionsOffered);
        Push(Keys.Char(SettingsMenu.SelectAllKey));
        Push(Keys.Escape, Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Null(_settings.Current.SqlConnectionsOffered);
        Assert.Contains(MenuFilter.Caption("a", 1, 1), Output);
    }

    /// <summary>Alt+n under a filter unticks only the languages shown; the others keep theirs.</summary>
    [Fact]
    public async Task OnThePane_TheCodeLanguages_AltNUnderAFilter_UnticksOnlyThoseShown()
    {
        _settings.Update(d => d.ShellCodeLanguages = ["powershell", "python", "node"]);
        var (menu, pane, _) = PaneMenu();
        Push(ToTab(ToolsText.ShellTabTitle));
        Push([.. Enumerable.Repeat(Keys.Down, ToolsText.ShownFields(ToolsText.MenuIndex(ToolsText.ShellTabTitle)).ToList().IndexOf(SettingsField.ShellCodeLanguages)), Keys.Enter]);
        Push(Keys.Char('p'), Keys.Char('y'));
        Push(Keys.Alt('n'));
        Push(Keys.Escape, Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(["powershell", "node"], _settings.Current.ShellCodeLanguages);
        pane.Dispose();
    }

    /// <summary>A word no engine holds leaves the dim no-match row.</summary>
    [Fact]
    public async Task OnThePane_TheEngines_AWordNoneHolds_IsTheNoMatchRow()
    {
        var (menu, pane, _) = PaneMenu();
        OpenWebRow(MetasearchEnginesRow);
        Push(Keys.Char('z'), Keys.Char('q'), Keys.Char('x'));
        Push(Keys.Escape, Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(MenuFilter.NoMatchLine("zqx"), Output);
        Assert.Null(_settings.Current.WebMetasearchEngines);
        pane.Dispose();
    }

    /// <summary>The review series' #12: what the filter reads of a row is its text, never its markup or its tick.</summary>
    [Theory]
    [InlineData("[[x]] sales  [grey]gone[/]", "sales  gone")]
    [InlineData("[[ ]] sales", "sales")]
    [InlineData("[grey][[x]] sales[/]", "sales")]
    [InlineData("+ New", "+ New")]
    [InlineData("[[x]]y", "[x]y")]
    [InlineData("    [grey]hidden[/]", "    hidden")]
    public void RowText_DropsTheMarkupAndTheTick(string row, string expected) => Assert.Equal(expected, SettingsMenu.RowText(row));

    /// <summary>#12: every engine is ticked, so a typed <c>x</c> once kept them all; it keeps the names that hold one.</summary>
    [Fact]
    public async Task OnThePane_TheEngines_AnX_KeepsNoRowForItsTick()
    {
        var names = NeonSidekick.Web.BuiltInMetaSearch.EngineNames;
        int holding = names.Count(n => n.Contains('x', StringComparison.OrdinalIgnoreCase));
        Assert.True(holding < names.Count);
        var (menu, pane, _) = PaneMenu();
        OpenWebRow(MetasearchEnginesRow);
        Push(Keys.Char('x'));
        Push(Keys.Escape, Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(MenuFilter.Caption("x", holding, names.Count), Output);
        pane.Dispose();
    }

    /// <summary>#12 on the connection list, whose rows are filtered on their own.</summary>
    [Fact]
    public async Task OnThePane_TheSqlList_AnX_KeepsNoRowForItsTick()
    {
        const string Entry = """{ "server": "srv", "database": "db", "auth": "windows" }""";
        SqlProfileFile($$"""{ "connections": { "aw": {{Entry}}, "box": {{Entry}} } }""");
        _settings.Update(d => d.SqlConnectionsOffered = ["aw", "box"]);
        var (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.SqlTabTitle, SettingsField.SqlConnectionsOffered);
        Push(Keys.Char('x'));
        Push(Keys.Escape, Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(MenuFilter.Caption("x", 1, 2), Output);
    }
}

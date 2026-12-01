using NeonSidekick.App;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// The offered button of the ComfyUI, SQL, Oracle, MySQL, SQLite, PostgreSQL and UNC tool pages (2026-10-05, the user's ask: the
/// police page's strings button for the "… offered" checklists): the count on the title row, O opening the row's own checklist,
/// the page coming back with the count read again.
/// </summary>
public partial class ToolsMenuTests
{
    [Fact]
    public void OfferedButtons_CarryTheRowsValue_LitUnlessNone()
    {
        Assert.Equal("☑  offered (2 of 5)", SettingsMenu.OfferedTitle("2 of 5"));   // two spaces: WT draws ☑ two cells wide (the user's ask)
        Assert.Equal("☑  offered (none of 3)", SettingsMenu.OfferedTitle("none of 3"));
        Assert.Equal([new MenuButton("☑  offered (2 of 5)", 'o', true)], SettingsMenu.OfferedButtons("2 of 5"));
        Assert.Equal([new MenuButton("☑  offered (none of 3)", 'o', false)], SettingsMenu.OfferedButtons("none of 3"));
        Assert.Equal(1, TextCells.Width(SettingsMenu.OfferedButton[..1]));
        Assert.Equal("  o", SettingsMenu.OfferedButton[1..4]);
        Assert.Equal("Enter = choose · o = offered · Esc = back", SettingsMenu.OfferedToggleKeys);
    }

    /// <summary>
    /// Every offered switch's page carries the button with its row's count; with nothing defined, O opens the family's list, its add row alone
    /// (2026-11-27, the connection managers: an error until then), and Esc comes back to the page.
    /// </summary>
    [Theory]
    [InlineData(SettingsField.SqlTools, SettingsField.SqlConnectionsOffered)]
    [InlineData(SettingsField.OracleTools, SettingsField.OracleConnectionsOffered)]
    [InlineData(SettingsField.MySqlTools, SettingsField.MySqlConnectionsOffered)]
    [InlineData(SettingsField.SqliteTools, SettingsField.SqliteDatabasesOffered)]
    [InlineData(SettingsField.PostgresTools, SettingsField.PostgresConnectionsOffered)]
    [InlineData(SettingsField.UncTools, SettingsField.UncSharesOffered)]
    public async Task SwitchPage_AnOfferedGroup_HasTheOfferedButton_AndComesBack(SettingsField toolSwitch, SettingsField offered)
    {
        var (_, pane, settings) = PaneMenu();
        bool was = SettingsMenu.FieldValue(toolSwitch, _settings.Current, _settings.ProfileDirectory) == "on";
        Push(Keys.Char('o'), Keys.Escape, Keys.Escape);

        await SwitchPageAsync(settings, toolSwitch, CancellationToken.None);

        string row = SettingsMenu.FieldValue(offered, _settings.Current, _settings.ProfileDirectory);
        Assert.EndsWith(SettingsMenu.OfferedSuffix, row, StringComparison.Ordinal);   // "none of 0 offered"; the button takes the count alone
        string value = row[..^SettingsMenu.OfferedSuffix.Length];
        Assert.StartsWith("none of ", value, StringComparison.Ordinal);
        string page = "\n" + Titled(ToolsText.Label + " › " + SettingsMenu.FieldName(toolSwitch) + " │ " + SettingsMenu.OfferedTitle(value) + " ") + "\n";
        int first = Output.IndexOf(page, StringComparison.Ordinal);
        Assert.True(first >= 0, Output);
        Assert.True(Output.IndexOf(page, first + 1, StringComparison.Ordinal) > first, Output);   // back on the page after the list
        Assert.Contains(SettingsMenu.OfferedToggleKeys, Output);
        Assert.Equal(was, SettingsMenu.FieldValue(toolSwitch, _settings.Current, _settings.ProfileDirectory) == "on");
        Assert.False(pane.OverlayOpen);
        pane.Dispose();
    }

    /// <summary>
    /// ComfyUI's button (2026-11-25, the workflow manager): O opens the workflow list, which with nothing installed is its add row alone (no
    /// error), and Esc comes back to the page; the button reads the count without the row's "offered".
    /// </summary>
    [Fact]
    public async Task SwitchPage_Comfy_TheOfferedButton_OpensTheWorkflowList_AndComesBack()
    {
        var (_, pane, settings) = PaneMenu();
        Push(Keys.Char('o'), Keys.Escape, Keys.Escape);

        await SwitchPageAsync(settings, SettingsField.ComfyTools, CancellationToken.None);

        string page = "\n" + Titled(ToolsText.Label + " › " + SettingsMenu.FieldName(SettingsField.ComfyTools) + " │ " + SettingsMenu.OfferedTitle("none of 0") + " ") + "\n";
        int first = Output.IndexOf(page, StringComparison.Ordinal);
        Assert.True(first >= 0, Output);
        Assert.True(Output.IndexOf(page, first + 1, StringComparison.Ordinal) > first, Output);
        Assert.Contains(SettingsMenu.ComfyNewWorkflowRow, Output);
        Assert.DoesNotContain(NeonSidekick.Comfy.ComfyText.NoWorkflows([_settings.ProfileComfyDirectory, _settings.GlobalComfyDirectory]), Output);
        Assert.False(pane.OverlayOpen);
        pane.Dispose();
    }

    /// <summary>O opens the checklist, a tick saves, ESC comes back to the page with the count lit, and no "unchanged" follows.</summary>
    [Fact]
    public async Task SwitchPage_Sql_TheOfferedButton_TicksAConnection_AndTheCountFollows()
    {
        string path = NeonSidekick.Sql.SqlConfigFile.ProfilePath(_settings.ProfileDirectory);
        Directory.CreateDirectory(NeonSidekick.Settings.Profiles.ConfigsDirectory(_settings.ProfileDirectory));
        File.WriteAllText(path, """{ "connections": { "aw": { "server": "x", "database": "db", "auth": "windows" }, "prod": { "server": "y", "database": "db", "auth": "windows" } } }""");
        var (_, pane, settings) = PaneMenu();
        Push(Keys.Char('o'), Keys.Char(' '), Keys.Escape, Keys.Escape);   // the button, aw ticked (Space, 2026-11-27), back to the page, out

        await SwitchPageAsync(settings, SettingsField.SqlTools, CancellationToken.None);

        Assert.Equal(["aw"], _settings.Current.SqlConnectionsOffered);
        string before = "\n" + Titled(ToolsText.Label + " › SQL tools │ ☑  offered (none of 2) ") + "\n";
        string list = ToolsText.Label + " › " + SettingsMenu.FieldName(SettingsField.SqlConnectionsOffered) + " │ ";   // the checklist, its own buttons after
        string after = "\n" + Titled(ToolsText.Label + " › SQL tools │ ☑  offered (1 of 2) ") + "\n";
        Assert.True(Output.IndexOf(before, StringComparison.Ordinal) < Output.IndexOf(list, StringComparison.Ordinal), Output);
        Assert.True(Output.IndexOf(list, StringComparison.Ordinal) < Output.LastIndexOf(after, StringComparison.Ordinal), Output);
        Assert.DoesNotContain("  · " + SettingsMenu.UnchangedNotice + "\n", Output);
        Assert.False(pane.OverlayOpen);
        pane.Dispose();
    }

    /// <summary>A switch with no offered checklist keeps the plain on/off page.</summary>
    [Fact]
    public async Task SwitchPage_ATool_WithoutAChecklist_HasNoOfferedButton()
    {
        var (_, pane, settings) = PaneMenu();
        Push(Keys.Char('o'), Keys.Escape);

        await SwitchPageAsync(settings, SettingsField.DockerTools, CancellationToken.None);

        Assert.DoesNotContain(SettingsMenu.OfferedButton, Output);
        pane.Dispose();
    }
}

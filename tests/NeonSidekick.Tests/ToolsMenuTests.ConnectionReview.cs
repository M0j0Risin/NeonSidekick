using NeonSidekick.App;
using NeonSidekick.EventLog;
using NeonSidekick.Settings;
using NeonSidekick.Sql;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// The connection managers after the a9235f1e review (2026-11-28): a rename onto the other file's name refused (#2), Move only where the
/// other file is free (#24/#101), the <c>o</c> key (#54), a skipped row's Space (#17/#100), a file's own <c>local</c> deleted with the
/// built-in returning (#28), a new name landing on a password another entry keeps shared (#15/#76), and one nobody names refused (#22/#55).
/// </summary>
public partial class ToolsMenuTests
{
    [Fact]
    public async Task OnThePane_ARenameOntoTheGlobalFilesName_IsRefused_AsDuplicateIs()
    {
        string profile = SqlProfileFile($$"""{ "connections": { "aw": {{WindowsEntry}} } }""");
        SqlGlobalFile($$"""{ "connections": { "bw": {{WindowsEntry}} } }""");
        var (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.SqlTabTitle, SettingsField.SqlConnectionsOffered);
        Push(Keys.Enter);                                                // aw's actions
        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // Rename
        Push(Keys.Backspace, Keys.Backspace);
        Type("bw");                                                      // refused: the field stays open
        Push(Keys.Escape, Keys.Escape, Keys.Escape, Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(SettingsMenu.ConnectionNameTaken("connection", "bw", SettingsMenu.ConnectionWhereGlobalFile), Output);
        Assert.Equal(["aw"], SqlConfigFile.Load(profile).Connections.Select(c => c.Name));
    }

    [Fact]
    public async Task OnThePane_AnEntryWhoseNameTheOtherFileHolds_HasNoMove()
    {
        SqlProfileFile($$"""{ "connections": { "aw": {{WindowsEntry}} } }""");
        SqlGlobalFile($$"""{ "connections": { "aw": {{WindowsEntry}} } }""");
        var (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.SqlTabTitle, SettingsField.SqlConnectionsOffered);
        Push(Keys.Enter, Keys.Escape);                   // the first aw's actions, then back
        Push(Keys.Down, Keys.Enter, Keys.Escape);        // the other's
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains("› aw", Output);
        Assert.DoesNotContain(SettingsMenu.ComfyMoveToGlobalAction, Output);
        Assert.DoesNotContain(SettingsMenu.ComfyMoveToProfileAction, Output);
    }

    /// <summary><c>o</c> asks which file when the two differ; with no editor the error names the file picked.</summary>
    [Fact]
    public async Task OnThePane_O_AsksWhichFile_AndOpensIt()
    {
        SqlProfileFile($$"""{ "connections": { "aw": {{WindowsEntry}} } }""");
        var (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.SqlTabTitle, SettingsField.SqlConnectionsOffered);
        Push(Keys.Char(SettingsMenu.ConnectionOpenFileKey));
        Push(Keys.Down, Keys.Enter);                     // the global file
        Push(Keys.Escape, Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(SettingsMenu.ConnectionOpenFileButton, Output);
        Assert.Contains(SettingsMenu.ConnectionOpenWhichQuestion, Output);
        Assert.Contains(SettingsMenu.SqlEditFailedError(SqlConfigFile.GlobalPath(_settings.StorageDirectory), Comfy.ComfyText.NoEditor), Output);
    }

    [Fact]
    public async Task OnThePane_SpaceOnASkippedRow_SaysToFixItInTheFile()
    {
        SqlProfileFile($$"""{ "connections": { "aw": {{WindowsEntry}}, "broken": { "auth": "windows" } } }""");
        _settings.Update(d => d.SqlConnectionsOffered = ["aw"]);
        var (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.SqlTabTitle, SettingsField.SqlConnectionsOffered);
        Push(Keys.End, Keys.Char(' '));                  // broken: nothing to offer
        Push(Keys.Escape, Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(SettingsMenu.ConnectionFixInFileNotice, Output);
        Assert.Equal(["aw"], _settings.Current.SqlConnectionsOffered);
    }

    /// <summary>A file's own <c>local</c> can be deleted: the question says the built-in returns, and its offer stays (the built-in answers to it).</summary>
    [Fact]
    public async Task OnThePane_AFilesLocal_CanBeDeleted_AndTheBuiltInReturns_StillOffered()
    {
        string path = EventLogConfigFile.ProfilePath(_settings.ProfileDirectory);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, """{ "computers": { "local": { "logs": ["System"] } } }""");
        _settings.Update(d => d.EventLogComputersOffered = ["local"]);
        var (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.EventLogTabTitle, SettingsField.EventLogComputersOffered);
        Push(Keys.Delete, Keys.Char('y'), Keys.Enter);
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(SettingsMenu.ConnectionBuiltInReturns("local").Trim(), Output);
        Assert.Empty(EventLogConfigFile.Load(path).Computers);
        Assert.Equal(["local"], _settings.Current.EventLogComputersOffered);
    }

    /// <summary>The built-in <c>local</c> opened in Edit and left untouched leaves as an edit does, without a new entry's question or notice (#66).</summary>
    [Fact]
    public async Task OnThePane_AnUntouchedLocal_LeavesTheWizard_WithNothingChanged()
    {
        var (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.EventLogTabTitle, SettingsField.EventLogComputersOffered);
        Push(Keys.Enter, Keys.Enter, Keys.Enter);        // local's actions, Edit, this profile's file: its Logs page
        Push(Keys.Escape);                               // left untouched: nothing to ask
        Push(Keys.Escape, Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.DoesNotContain(SettingsMenu.NewDiscardQuestion("computer"), Output);
        Assert.DoesNotContain(SettingsMenu.ConnectionNoneAddedNotice("computer"), Output);
        Assert.False(File.Exists(EventLogConfigFile.ProfilePath(_settings.ProfileDirectory)));
    }

    /// <summary>
    /// A rename onto a name whose stored password another profile's entry signs in with shares it: the notice says so, nothing is written over
    /// it, and the old password (no one else's) is let go.
    /// </summary>
    [WindowsFact]
    public async Task OnThePane_ARenameOntoAnotherEntrysPassword_SharesIt()
    {
        string name = UniqueName(), renamed = name + "x";
        string from = "NeonSidekick/sql/" + name, to = "NeonSidekick/sql/" + renamed;
        try
        {
            Assert.Null(WindowsCredentials.WriteGeneric(from, "reader", "mine", "x").Error);
            Assert.Null(WindowsCredentials.WriteGeneric(to, "reader", "theirs", "x").Error);
            string path = SqlProfileFile($$"""{ "connections": { "{{name}}": {{CredmanEntry()}} } }""");
            SqlOtherProfileFile($$"""{ "connections": { "{{renamed}}": {{CredmanEntry()}} } }""");
            var (menu, _, _) = PaneMenu();
            OpenMenuRow(ToolsText.SqlTabTitle, SettingsField.SqlConnectionsOffered);
            Push(Keys.Enter);
            Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // Rename
            Push(Keys.End);
            Type("x");
            Push(Keys.Enter);
            Push(Keys.Escape, Keys.Escape, Keys.Escape, Keys.Escape);

            await menu.ShowAsync(CancellationToken.None);

            Assert.Contains(SettingsMenu.ConnectionPasswordSharedNotice(renamed, to), Output);
            Assert.Equal("theirs", WindowsCredentials.ReadGeneric(to).Value);
            Assert.True(WindowsCredentials.ReadGeneric(from).NotFound);
            Assert.Equal([renamed], SqlConfigFile.Load(path).Connections.Select(c => c.Name));
        }
        finally
        {
            WindowsCredentials.DeleteGeneric(from);
            WindowsCredentials.DeleteGeneric(to);
        }
    }

    /// <summary>A password already stored at the new name that no entry names is never written over: the rename is refused, both kept.</summary>
    [WindowsFact]
    public async Task OnThePane_ARenameOntoAnUnnamedStoredPassword_IsRefused()
    {
        string name = UniqueName(), renamed = name + "x";
        string from = "NeonSidekick/sql/" + name, to = "NeonSidekick/sql/" + renamed;
        try
        {
            Assert.Null(WindowsCredentials.WriteGeneric(from, "reader", "mine", "x").Error);
            Assert.Null(WindowsCredentials.WriteGeneric(to, "reader", "orphan", "x").Error);
            string path = SqlProfileFile($$"""{ "connections": { "{{name}}": {{CredmanEntry()}} } }""");
            var (menu, _, _) = PaneMenu();
            OpenMenuRow(ToolsText.SqlTabTitle, SettingsField.SqlConnectionsOffered);
            Push(Keys.Enter);
            Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // Rename
            Push(Keys.End);
            Type("x");
            Push(Keys.Enter);
            Push(Keys.Escape, Keys.Escape, Keys.Escape, Keys.Escape, Keys.Escape);

            await menu.ShowAsync(CancellationToken.None);

            Assert.Contains(SettingsMenu.ConnectionTargetOrphan(to), Output);
            Assert.Equal("mine", WindowsCredentials.ReadGeneric(from).Value);
            Assert.Equal("orphan", WindowsCredentials.ReadGeneric(to).Value);
            Assert.Equal([name], SqlConfigFile.Load(path).Connections.Select(c => c.Name));
        }
        finally
        {
            WindowsCredentials.DeleteGeneric(from);
            WindowsCredentials.DeleteGeneric(to);
        }
    }
}

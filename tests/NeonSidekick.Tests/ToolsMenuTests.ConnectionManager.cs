using NeonSidekick.App;
using NeonSidekick.EventLog;
using NeonSidekick.Settings;
using NeonSidekick.Sql;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// The connection managers (2026-11-27, the user's ask: one ComfyUI-style list per family, with Delete): the list's order and its Skipped
/// group, Space and a/n, a global entry hidden by the profile's, Delete (asked, No first; the offered list pruned, an uncovered global taking
/// the place), Rename, Duplicate and Move, the built-in <c>local</c>, a never-set offered list, and the password a delete, rename or copy
/// leaves, moves or copies (Credential Manager on Windows; the Keychain side is <c>.aot/mac_todo.md</c>'s).
/// </summary>
public partial class ToolsMenuTests
{
    private const string WindowsEntry = """{ "server": "x", "database": "db", "auth": "windows" }""";

    private string SqlProfileFile(string json)
    {
        Directory.CreateDirectory(Profiles.ConfigsDirectory(_settings.ProfileDirectory));
        string path = SqlConfigFile.ProfilePath(_settings.ProfileDirectory);
        File.WriteAllText(path, json);
        return path;
    }

    private string SqlGlobalFile(string json)
    {
        Directory.CreateDirectory(Profiles.ConfigsDirectory(_settings.StorageDirectory));
        string path = SqlConfigFile.GlobalPath(_settings.StorageDirectory);
        File.WriteAllText(path, json);
        return path;
    }

    /// <summary>Another profile's <c>sql.json</c> (the in-use scan reads every profile's file).</summary>
    private string SqlOtherProfileFile(string json)
    {
        string dir = Path.Combine(_settings.StorageDirectory, "profiles", "other");
        Directory.CreateDirectory(Profiles.ConfigsDirectory(dir));
        string path = SqlConfigFile.ProfilePath(dir);
        File.WriteAllText(path, json);
        return path;
    }

    private static string CredmanEntry(string user = "reader") => $$"""{ "server": "x", "database": "db", "auth": "sql", "user": "{{user}}", "passwordStore": "credman" }""";

    private static string UniqueName() => "t" + Guid.NewGuid().ToString("N")[..10];

    [Fact]
    public void ConnectionManager_Strings_ArePinned()
    {
        Assert.Equal("Enter = open · Space = offer · Del = delete · Alt + a all · n none · o open a file · type = filter · Esc = back", SettingsMenu.ConnectionManagerKeys);   // the Alt form since 2026-12-23
        Assert.Equal("Enter = open · Esc = back", SettingsMenu.ConnectionManagerPlainKeys);
        Assert.Equal("Delete connection 'aw' from x.json?", SettingsMenu.ConnectionDeleteQuestion("connection", "aw", "x.json", "", ""));
        Assert.Equal("Delete connection 'aw' from x.json? The global connection 'aw' shows in its place, not offered.",
            SettingsMenu.ConnectionDeleteQuestion("connection", "aw", "x.json", "", SettingsMenu.ConnectionDeleteUncovers("connection", "aw")));
        Assert.Equal($" Its password in {SqlText.CredentialStore} (NeonSidekick/sql/aw) goes too.", SettingsMenu.ConnectionPasswordGoes("NeonSidekick/sql/aw"));
        Assert.Equal($" Its password in {SqlText.CredentialStore} (T) stays: another entry signs in with it.", SettingsMenu.ConnectionPasswordInUse("T"));
        Assert.Equal($" Its password in {SqlText.CredentialStore} (T) stays: f.json can't be read to check who else uses it.", SettingsMenu.ConnectionPasswordUnreadable("T", "f.json"));
        Assert.Equal($" Its password in {SqlText.CredentialStore} (T) stays: it is a credential you named.", SettingsMenu.ConnectionPasswordNamed("T"));
        Assert.Equal("No connection added.", SettingsMenu.ConnectionNoneAddedNotice("connection"));
        Assert.Equal(" offered", SettingsMenu.OfferedSuffix);

        // Each family's "set it with …" names the manager's Edit, under the row's own label.
        Assert.Equal(SqlText.EditRow, "Edit in " + SettingsMenu.QualifiedName(SettingsField.SqlConnectionsOffered));
        Assert.Equal(NeonSidekick.Oracle.OracleText.EditRow, "Edit in " + SettingsMenu.QualifiedName(SettingsField.OracleConnectionsOffered));
        Assert.Equal(NeonSidekick.MySql.MySqlText.EditRow, "Edit in " + SettingsMenu.QualifiedName(SettingsField.MySqlConnectionsOffered));
        Assert.Equal(NeonSidekick.Postgres.PostgresText.EditRow, "Edit in " + SettingsMenu.QualifiedName(SettingsField.PostgresConnectionsOffered));
        Assert.Equal(NeonSidekick.Unc.UncText.EditRow, "Edit in " + SettingsMenu.QualifiedName(SettingsField.UncSharesOffered));
        Assert.Equal(EventLogText.EditRow, "Edit in " + SettingsMenu.QualifiedName(SettingsField.EventLogComputersOffered));
        Assert.Equal(NeonSidekick.ActiveDirectory.DirectoryText.EditRow, "Edit in " + SettingsMenu.QualifiedName(SettingsField.DirectoryDomainsOffered));
        Assert.Equal(NeonSidekick.Services.ServiceConfigFile.Family.Info.EditRow, "Edit in " + SettingsMenu.QualifiedName(SettingsField.ServiceComputersOffered));
        Assert.Equal(NeonSidekick.Tasks.TaskConfigFile.Family.Info.EditRow, "Edit in " + SettingsMenu.QualifiedName(SettingsField.TaskComputersOffered));
        Assert.Equal(SettingsMenu.QualifiedName(SettingsField.ServiceComputersOffered), NeonSidekick.Services.ServiceConfigFile.Family.Info.OfferedSetting);
    }

    /// <summary>The list: + New, the entries of both files A to Z with their scope, then the refused ones under Skipped with their reason.</summary>
    [Fact]
    public async Task OnThePane_TheSqlList_ShowsBothFilesAToZ_ThenTheSkippedOnes()
    {
        SqlProfileFile($$"""{ "connections": { "zeta": {{WindowsEntry}}, "Alpha": {{WindowsEntry}}, "broken": { "server": "x", "database": "db", "auth": "windows", "colour": "red" } } }""");
        SqlGlobalFile($$"""{ "connections": { "mid": {{WindowsEntry}} } }""");
        var (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.SqlTabTitle, SettingsField.SqlConnectionsOffered);
        Push(Keys.End);                                  // broken, the last row: its band
        Push(Keys.Escape, Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        int list = Output.LastIndexOf(SettingsMenu.ConnectionWizardNewRow("connection"), StringComparison.Ordinal);
        Assert.True(list >= 0);
        int alpha = Output.IndexOf("Alpha", list, StringComparison.Ordinal), mid = Output.IndexOf("mid ", list, StringComparison.Ordinal);
        int zeta = Output.IndexOf("zeta", list, StringComparison.Ordinal), skipped = Output.IndexOf(SettingsMenu.ComfySkippedHeading, list, StringComparison.Ordinal);
        int broken = Output.IndexOf("broken", list, StringComparison.Ordinal);
        Assert.True(alpha < mid && mid < zeta && zeta < skipped && skipped < broken, $"Alpha {alpha}, mid {mid}, zeta {zeta}, Skipped {skipped}, broken {broken}");
        Assert.Contains("[ ] Alpha", Output);
        Assert.Contains("colour", Output[broken..]);                                     // the reason names the unknown key
        Assert.Contains(SqlConfigFile.ProfilePath(_settings.ProfileDirectory), Output);   // the band's file
    }

    /// <summary>Space offers and hides one; a offers every listed one, n none.</summary>
    [Fact]
    public async Task OnThePane_TheSqlList_SpaceAndAAndN_SetTheOfferedList()
    {
        SqlProfileFile($$"""{ "connections": { "aw": {{WindowsEntry}}, "bw": {{WindowsEntry}} } }""");
        var (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.SqlTabTitle, SettingsField.SqlConnectionsOffered);
        Push(Keys.Down, Keys.Char(' '));                 // bw offered
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);
        Assert.Equal(["bw"], _settings.Current.SqlConnectionsOffered);

        (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.SqlTabTitle, SettingsField.SqlConnectionsOffered);
        Push(Keys.Alt('a'));
        Push(Keys.Escape, Keys.Escape);
        await menu.ShowAsync(CancellationToken.None);
        Assert.Equal(["aw", "bw"], _settings.Current.SqlConnectionsOffered);

        (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.SqlTabTitle, SettingsField.SqlConnectionsOffered);
        Push(Keys.Alt('n'));
        Push(Keys.Escape, Keys.Escape);
        await menu.ShowAsync(CancellationToken.None);
        Assert.Empty(_settings.Current.SqlConnectionsOffered!);
    }

    /// <summary>
    /// A global entry the profile's hides is listed dim, not offerable (Space says the profile's is the one); deleting the profile's says the
    /// global one takes its place, not offered (2026-11-28, the a9235f1e review's #23/#48, the user's call: the offer goes with the entry).
    /// </summary>
    [Fact]
    public async Task OnThePane_AHiddenGlobalEntry_IsListedDim_AndDeletingTheProfilesUncoversIt()
    {
        string profile = SqlProfileFile($$"""{ "connections": { "aw": {{WindowsEntry}} } }""");
        string global = SqlGlobalFile($$"""{ "connections": { "aw": {{WindowsEntry}} } }""");
        _settings.Update(d => d.SqlConnectionsOffered = ["aw"]);
        var (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.SqlTabTitle, SettingsField.SqlConnectionsOffered);
        Push(Keys.Down, Keys.Char(' '));                 // the global aw: the profile's is offered
        Push(Keys.Up, Keys.Delete, Keys.Char('y'), Keys.Enter);   // the profile's aw: gone
        Push(Keys.Escape, Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(SettingsMenu.ConnectionHiddenNote, Output);
        Assert.Contains(SettingsMenu.ConnectionHiddenOfferNotice("connection", "aw"), Output);
        Assert.Contains(SettingsMenu.ConnectionHidesGlobalNote("connection"), Output);
        Assert.Contains(SettingsMenu.ConnectionDeleteQuestion("connection", "aw", profile, "", SettingsMenu.ConnectionDeleteUncovers("connection", "aw")), Output);
        Assert.Contains(SettingsMenu.ConnectionDeleteUncoveredNotice("connection", "aw"), Output);
        Assert.Empty(SqlConfigFile.Load(profile).Connections);
        Assert.Single(SqlConfigFile.Load(global).Connections);
        Assert.Empty(_settings.Current.SqlConnectionsOffered!);
    }

    /// <summary>Del asks, No first: No keeps it; Yes takes it out of its file, comments kept, and the offered list drops the name.</summary>
    [Fact]
    public async Task OnThePane_Delete_AsksFirst_ThenRemovesTheEntry_AndItsTick()
    {
        string path = SqlProfileFile($$"""
            {
              // the user's note
              "connections": {
                "aw": {{WindowsEntry}}, // aw's
                "bw": {{WindowsEntry}}
              }
            }
            """);
        _settings.Update(d => d.SqlConnectionsOffered = ["aw", "bw"]);
        var (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.SqlTabTitle, SettingsField.SqlConnectionsOffered);
        Push(Keys.Delete, Keys.Enter);                   // aw: No
        Push(Keys.Delete, Keys.Char('y'), Keys.Enter);   // aw: gone
        Push(Keys.Escape, Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(ChatScreen.KeptNotice, Output);
        Assert.Contains(SettingsMenu.ConnectionDeletedNotice("connection", "aw", path), Output);
        string text = File.ReadAllText(path);
        Assert.Contains("// the user's note", text);
        var loaded = SqlConfigFile.Load(path);
        Assert.Empty(loaded.Problems);
        Assert.Equal(["bw"], loaded.Connections.Select(c => c.Name));
        Assert.Equal(["bw"], _settings.Current.SqlConnectionsOffered);
    }

    /// <summary>Delete from the actions page, and a skipped entry's actions: Open the file and Delete, which takes the refused entry out.</summary>
    [Fact]
    public async Task OnThePane_ASkippedEntry_CanBeDeleted_FromItsActions()
    {
        string path = SqlProfileFile($$"""{ "connections": { "aw": {{WindowsEntry}}, "broken": { "server": "x", "database": "db", "auth": "windows", "colour": "red" } } }""");
        var (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.SqlTabTitle, SettingsField.SqlConnectionsOffered);
        Push(Keys.End, Keys.Enter);                      // broken's actions
        Push(Keys.End, Keys.Enter, Keys.Char('y'), Keys.Enter);   // Delete, Yes
        Push(Keys.Escape, Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(SettingsMenu.ConnectionOpenFileAction, Output);
        var loaded = SqlConfigFile.Load(path);
        Assert.Empty(loaded.Problems);
        Assert.Equal(["aw"], loaded.Connections.Select(c => c.Name));
    }

    /// <summary>Rename splices the name alone (comments kept) and the tick follows; Duplicate's copy starts hidden; Move takes it to the home's file.</summary>
    [Fact]
    public async Task OnThePane_Rename_Duplicate_AndMove()
    {
        string profile = SqlProfileFile($$"""
            {
              "connections": {
                "aw": { "server": "x", "database": "db", "auth": "windows", "description": "the sample" } // aw's
              }
            }
            """);
        _settings.Update(d => d.SqlConnectionsOffered = ["aw"]);
        var (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.SqlTabTitle, SettingsField.SqlConnectionsOffered);
        Push(Keys.Enter);                                // aw's actions
        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // Rename
        Push(Keys.Backspace, Keys.Backspace);
        Type("adventure");
        Push(Keys.Enter);                                // the list follows it: its actions
        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Enter);             // Duplicate
        Push(Keys.Enter);                                // adventure-copy, suggested
        Push(Keys.Enter);                                // the copy's actions
        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // Move to global
        Push(Keys.Escape, Keys.Escape, Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(SettingsMenu.ConnectionRenamedNotice("connection", "aw", "adventure", global: false), Output);
        Assert.Contains(SettingsMenu.ConnectionDuplicatedNotice("connection", "adventure", "adventure-copy"), Output);
        Assert.Contains(SettingsMenu.ConnectionMovedNotice("connection", "adventure-copy", global: true), Output);
        Assert.Contains("// aw's", File.ReadAllText(profile));
        Assert.Equal(["adventure"], SqlConfigFile.Load(profile).Connections.Select(c => c.Name));
        var global = SqlConfigFile.Load(SqlConfigFile.GlobalPath(_settings.StorageDirectory));
        var copy = Assert.Single(global.Connections);
        Assert.Equal(("adventure-copy", "the sample"), (copy.Name, copy.Config.Description));
        Assert.Equal(["adventure"], _settings.Current.SqlConnectionsOffered);
    }

    /// <summary>A rename to a name the other file holds is refused, and the entry stays as it was.</summary>
    [Fact]
    public async Task OnThePane_ARenameToATakenName_IsRefused()
    {
        string profile = SqlProfileFile($$"""{ "connections": { "aw": {{WindowsEntry}}, "bw": {{WindowsEntry}} } }""");
        var (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.SqlTabTitle, SettingsField.SqlConnectionsOffered);
        Push(Keys.Enter);
        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // Rename
        Push(Keys.Backspace, Keys.Backspace);
        Type("bw");                                      // refused: the field stays open
        Push(Keys.Escape, Keys.Escape, Keys.Escape, Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(["aw", "bw"], SqlConfigFile.Load(profile).Connections.Select(c => c.Name));
    }

    /// <summary>
    /// <c>local</c>, built in: listed first, offered by a never-set list, its actions without Duplicate, Rename, Move or Delete, and Del on it
    /// says why. Opening the list leaves a never-set offered list null; the first Space writes one.
    /// </summary>
    [Fact]
    public async Task OnThePane_TheEventLogList_KeepsLocal_AndANeverSetListUntilASpace()
    {
        Assert.Null(_settings.Current.EventLogComputersOffered);
        var (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.EventLogTabTitle, SettingsField.EventLogComputersOffered);
        Push(Keys.Delete);                               // local: built in
        Push(Keys.Enter, Keys.Escape);                   // its actions, then back
        Push(Keys.Escape, Keys.Escape);                  // exactly: a key left over would end the next visit

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains("[x] local", Output);
        Assert.Contains(SettingsMenu.ConnectionBuiltInNotice("local"), Output);
        int actions = Output.LastIndexOf("› local", StringComparison.Ordinal);   // the actions page's crumb
        Assert.True(actions >= 0);
        Assert.Contains(SettingsMenu.ComfyTestAction, Output[actions..]);
        Assert.DoesNotContain(SettingsMenu.ComfyRenameAction, Output[actions..]);
        Assert.DoesNotContain(SettingsMenu.ComfyDuplicateAction, Output[actions..]);
        Assert.DoesNotContain(SettingsMenu.ComfyDeleteAction, Output[actions..]);
        Assert.Null(_settings.Current.EventLogComputersOffered);

        (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.EventLogTabTitle, SettingsField.EventLogComputersOffered);
        Push(Keys.Char(' '));                            // local hidden: the list written
        Push(Keys.Escape, Keys.Escape);
        await menu.ShowAsync(CancellationToken.None);

        Assert.Empty(_settings.Current.EventLogComputersOffered!);
    }

    /// <summary>The in-use scan reads every profile's file and the home's, the entry being changed left out; an unreadable file answers for every target.</summary>
    [Fact]
    public void TargetInUseAnywhere_ReadsEveryProfilesFile()
    {
        string own = SqlProfileFile($$"""{ "connections": { "aw": {{CredmanEntry()}} } }""");
        var (_, _, settings) = PaneMenu();

        Assert.True(settings.TargetInUseAnywhere("NeonSidekick/sql/aw").InUse);
        Assert.True(settings.TargetInUseAnywhere("NeonSidekick/sql/aw", (own, "aw")).Free);   // itself only

        SqlOtherProfileFile($$"""{ "connections": { "aw": {{CredmanEntry()}} } }""");
        Assert.True(settings.TargetInUseAnywhere("NeonSidekick/sql/aw", (own, "aw")).InUse);

        string unc = NeonSidekick.Unc.UncConfigFile.ProfilePath(_settings.ProfileDirectory);
        File.WriteAllText(unc, """{ "shares": { "fin": { "path": "\\\\srv\\fin", "credential": "NeonSidekick/sql/bw" } } }""");
        Assert.True(settings.TargetInUseAnywhere("NeonSidekick/sql/bw").InUse);              // another family's custom credential

        File.WriteAllText(unc, "{ not json");
        var use = settings.TargetInUseAnywhere("NeonSidekick/sql/cw");
        Assert.False(use.InUse);
        Assert.Equal(unc, use.Unreadable);
        Assert.False(use.Free);
    }

    [WindowsFact]   // Credential Manager matches a target in any case
    public void SameCredentialItem_IgnoresCase_OnWindows()
    {
        Assert.True(WindowsCredentials.SameCredentialItem("NeonSidekick/sql/aw", "NeonSidekick/sql/AW"));
        Assert.False(WindowsCredentials.SameCredentialItem("NeonSidekick/sql/aw", "NeonSidekick/sql/bw"));
    }

    [MacFact]   // the Keychain matches its service exactly
    public void SameCredentialItem_IsExact_OnAMac()
    {
        Assert.False(WindowsCredentials.SameCredentialItem("NeonSidekick/sql/aw", "NeonSidekick/sql/AW"));
        Assert.True(WindowsCredentials.SameCredentialItem("NeonSidekick/sql/aw", "NeonSidekick/sql/aw"));
    }

    /// <summary>
    /// Delete's password sentence follows what it will do: an own password no other entry reads goes (and is gone after); one another profile's
    /// entry reads stays; a credential the entry names stays; the file store says nothing.
    /// </summary>
    [WindowsFact]   // Credential Manager (the Keychain's twin is mac_todo's)
    public async Task OnThePane_Delete_RemovesOrKeepsThePassword_AsItsQuestionSays()
    {
        string gone = UniqueName(), shared = UniqueName(), named = UniqueName(), file = UniqueName();
        string goneTarget = "NeonSidekick/sql/" + gone, sharedTarget = "NeonSidekick/sql/" + shared, namedTarget = "NeonSidekick/sql/" + named + "-team";
        try
        {
            foreach (string target in new[] { goneTarget, sharedTarget, namedTarget })
            {
                Assert.Null(WindowsCredentials.WriteGeneric(target, "reader", "s3cret", "x").Error);
            }

            string path = SqlProfileFile($$"""
                { "connections": {
                  "{{gone}}": {{CredmanEntry()}},
                  "{{shared}}": {{CredmanEntry()}},
                  "{{named}}": { "server": "x", "database": "db", "auth": "sql", "user": "reader", "passwordStore": "credman", "credential": "{{namedTarget}}" },
                  "{{file}}": { "server": "x", "database": "db", "auth": "sql", "user": "reader", "password": "plain" }
                } }
                """);
            SqlOtherProfileFile($$"""{ "connections": { "{{shared}}": {{CredmanEntry()}} } }""");
            var (menu, _, _) = PaneMenu();
            OpenMenuRow(ToolsText.SqlTabTitle, SettingsField.SqlConnectionsOffered);
            for (int i = 0; i < 4; i++)
            {
                Push(Keys.Home, Keys.Down, Keys.Delete, Keys.Char('y'), Keys.Enter);   // the first entry each time
            }

            Push(Keys.Escape, Keys.Escape, Keys.Escape);

            await menu.ShowAsync(CancellationToken.None);
            string flat = System.Text.RegularExpressions.Regex.Replace(Output, @" *×?\r?\n *", " ");   // the question wraps on the pane

            Assert.Contains(SettingsMenu.ConnectionPasswordGoes(goneTarget), flat);
            Assert.Contains(SettingsMenu.ConnectionPasswordRemovedNotice(goneTarget), flat);
            Assert.True(WindowsCredentials.ReadGeneric(goneTarget).NotFound);
            Assert.Contains(SettingsMenu.ConnectionPasswordInUse(sharedTarget), flat);
            Assert.Equal("s3cret", WindowsCredentials.ReadGeneric(sharedTarget).Value);
            Assert.Contains(SettingsMenu.ConnectionPasswordNamed(namedTarget), flat);
            Assert.Equal("s3cret", WindowsCredentials.ReadGeneric(namedTarget).Value);
            Assert.Contains(SettingsMenu.ConnectionDeleteQuestion("connection", file, path, "", ""), flat);
            Assert.Empty(SqlConfigFile.Load(path).Connections);
        }
        finally
        {
            foreach (string target in new[] { goneTarget, sharedTarget, namedTarget })
            {
                WindowsCredentials.DeleteGeneric(target);
            }
        }
    }

    /// <summary>Rename moves an own password to the new name (the old one let go); Duplicate copies it to the copy's.</summary>
    [WindowsFact]
    public async Task OnThePane_RenameMovesThePassword_AndDuplicateCopiesIt()
    {
        string name = UniqueName(), renamed = name + "x";
        string from = "NeonSidekick/sql/" + name, to = "NeonSidekick/sql/" + renamed, copy = to + "-copy";
        try
        {
            Assert.Null(WindowsCredentials.WriteGeneric(from, "reader", "s3cret", "x").Error);
            string path = SqlProfileFile($$"""{ "connections": { "{{name}}": {{CredmanEntry()}} } }""");
            _settings.Update(d => d.SqlConnectionsOffered = [name]);
            var (menu, _, _) = PaneMenu();
            OpenMenuRow(ToolsText.SqlTabTitle, SettingsField.SqlConnectionsOffered);
            Push(Keys.Enter);
            Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // Rename
            Push(Keys.End);
            Type("x");                                       // name + "x"
            Push(Keys.Enter);                                // its actions
            Push(Keys.Down, Keys.Down, Keys.Down, Keys.Enter);             // Duplicate
            Push(Keys.Enter);                                // the suggested -copy
            Push(Keys.Escape, Keys.Escape, Keys.Escape, Keys.Escape);

            await menu.ShowAsync(CancellationToken.None);

            Assert.Contains(SettingsMenu.ConnectionPasswordMovedNotice(from, to), Output);
            Assert.Contains(SettingsMenu.ConnectionPasswordCopiedNotice(copy), Output);
            Assert.True(WindowsCredentials.ReadGeneric(from).NotFound);
            Assert.Equal("s3cret", WindowsCredentials.ReadGeneric(to).Value);
            Assert.Equal("s3cret", WindowsCredentials.ReadGeneric(copy).Value);
            Assert.Equal([renamed, renamed + "-copy"], SqlConfigFile.Load(path).Connections.Select(c => c.Name));
            Assert.Equal([renamed], _settings.Current.SqlConnectionsOffered);
        }
        finally
        {
            WindowsCredentials.DeleteGeneric(from);
            WindowsCredentials.DeleteGeneric(to);
            WindowsCredentials.DeleteGeneric(copy);
        }
    }

    /// <summary>A case-only rename keeps the password where it is (Credential Manager matches any case) and the tick follows the new spelling.</summary>
    [WindowsFact]
    public async Task OnThePane_ACaseOnlyRename_KeepsThePasswordReadable()
    {
        string name = UniqueName(), upper = name.ToUpperInvariant();
        string target = "NeonSidekick/sql/" + name;
        try
        {
            Assert.Null(WindowsCredentials.WriteGeneric(target, "reader", "s3cret", "x").Error);
            string path = SqlProfileFile($$"""{ "connections": { "{{name}}": {{CredmanEntry()}} } }""");
            _settings.Update(d => d.SqlConnectionsOffered = [name]);
            var (menu, _, _) = PaneMenu();
            OpenMenuRow(ToolsText.SqlTabTitle, SettingsField.SqlConnectionsOffered);
            Push(Keys.Enter);
            Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // Rename
            Push([.. Enumerable.Repeat(Keys.Backspace, name.Length)]);
            Type(upper);
            Push(Keys.Escape, Keys.Escape, Keys.Escape, Keys.Escape);

            await menu.ShowAsync(CancellationToken.None);

            var loaded = Assert.Single(SqlConfigFile.Load(path).Connections);
            Assert.Equal(upper, loaded.Name);
            Assert.Equal("s3cret", WindowsCredentials.ReadGeneric("NeonSidekick/sql/" + upper).Value);
            Assert.Equal([upper], _settings.Current.SqlConnectionsOffered);
        }
        finally
        {
            WindowsCredentials.DeleteGeneric(target);
        }
    }

    /// <summary>The review series' #5: a typo leaves + New alone; the Backspace that brings an entry back puts the cursor on it, so Enter opens its actions, not the wizard.</summary>
    [Fact]
    public async Task OnThePane_TheSqlList_ATypoThenBackspace_LandsOnTheMatch_NotOnNew()
    {
        string profile = SqlProfileFile($$"""{ "connections": { "aw": {{WindowsEntry}}, "bw": {{WindowsEntry}} } }""");
        var (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.SqlTabTitle, SettingsField.SqlConnectionsOffered);
        Push(Keys.Char('b'), Keys.Char('w'), Keys.Char('q'), Keys.Down, Keys.Backspace);
        Push(Keys.Enter);                                              // bw's actions
        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Enter, Keys.Enter); // Duplicate, bw-copy suggested
        Push(Keys.Escape, Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(["aw", "bw", "bw-copy"], SqlConfigFile.Load(profile).Connections.Select(c => c.Name).Order());
    }

    /// <summary>#9: an entry renamed or copied under a name the filter doesn't hold clears the filter, so the next key acts on it.</summary>
    [Theory]
    [InlineData(4, "aw")]        // Rename
    [InlineData(3, "aw-copy")]   // Duplicate
    public async Task OnThePane_TheSqlList_ANameTheFilterWouldHide_ClearsIt(int action, string suggested)
    {
        SqlProfileFile($$"""{ "connections": { "aw": {{WindowsEntry}}, "awb": {{WindowsEntry}} } }""");
        _settings.Update(d => d.SqlConnectionsOffered = []);
        var (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.SqlTabTitle, SettingsField.SqlConnectionsOffered);
        Push(Keys.Char('a'), Keys.Char('w'));
        Push(Keys.Enter);
        Push([.. Enumerable.Repeat(Keys.Down, action), Keys.Enter]);
        Push([.. Enumerable.Repeat(Keys.Backspace, suggested.Length)]);
        Type("zed");
        Push(Keys.Char(' '));                                          // zed offered
        Push(Keys.Escape, Keys.Escape);                                // the list and the pane: no filter left to clear

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(["zed"], _settings.Current.SqlConnectionsOffered);
    }
}

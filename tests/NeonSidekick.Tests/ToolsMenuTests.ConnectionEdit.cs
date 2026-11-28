using NeonSidekick.App;
using NeonSidekick.Sql;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// The connection wizards' edit (2026-10-05, the user's ask: "add/edit"): the first page of the entries, a pick opening the
/// summary prefilled, a save writing the entry back in its place — renamed, its password kept, its place in the offered list.
/// </summary>
public partial class ToolsMenuTests
{
    [Fact]
    public void ConnectionEdit_Strings_AndTheOfferedList_ArePinned()
    {
        Assert.Equal("+ New connection", SettingsMenu.ConnectionWizardNewRow("connection"));
        Assert.Equal("Nothing changed.", SettingsMenu.ConnectionWizardUnchangedNotice);
        Assert.Equal("•••••• (stored)", SettingsMenu.SqlWizardMaskedKept);
        Assert.Equal("Saved 'aw' in x.", SqlText.ConnectionChanged("aw", "x"));
        Assert.Equal("Could not save 'aw': why.", SqlText.ConnectionChangeFailed("aw", "why"));

        // An add appends; a rename keeps the old name's place; a hidden save takes it out; the case of a match does not matter.
        Assert.Equal(["a", "new"], SettingsMenu.ConnectionOfferedAfterSave(["a"], null, "new", offer: true));
        Assert.Equal(["a"], SettingsMenu.ConnectionOfferedAfterSave(["a"], null, "new", offer: false));
        Assert.Equal(["new"], SettingsMenu.ConnectionOfferedAfterSave(null, null, "new", offer: true));
        Assert.Equal(["a", "renamed", "c"], SettingsMenu.ConnectionOfferedAfterSave(["a", "OLD", "c"], "old", "renamed", offer: true));
        Assert.Equal(["a", "c"], SettingsMenu.ConnectionOfferedAfterSave(["a", "old", "c"], "old", "renamed", offer: false));
        Assert.Equal(["a", "old"], SettingsMenu.ConnectionOfferedAfterSave(["a"], "old", "old", offer: true));   // an edit of one not offered, offered now
        Assert.Equal(0, SettingsMenu.ConnectionWizardStartCursor(null, []));
        Assert.Equal(0, SettingsMenu.ConnectionWizardStartCursor("aw", ["AW"]));
        Assert.Equal(1, SettingsMenu.ConnectionWizardStartCursor("aw", null));
    }

    /// <summary>
    /// SQL: the first page lists the saved ones after <c>+ New connection</c>; the pick opens the summary prefilled (the password
    /// masked as stored); Name and Server changed from it; the save renames the entry in its place, comments and the other entry
    /// kept, the unasked <c>credential</c> carried, and the offered list keeps its order. The server moved, so the stored password is let
    /// go and asked again (2026-10-24, the database review's E9: it was carried to the new server; this test pinned that until then).
    /// </summary>
    [Fact]
    public async Task OnThePane_TheSqlWizard_EditsASavedConnection_RenamesIt_KeepsItsPassword_AndItsPlaceInTheOfferedList()
    {
        string path = SqlConfigFile.ProfilePath(_settings.ProfileDirectory);
        Directory.CreateDirectory(NeonSidekick.Settings.Profiles.ConfigsDirectory(_settings.ProfileDirectory));
        File.WriteAllText(path, """
            {
              // the user's note
              "connections": {
                "aw": { "server": "old", "database": "db", "auth": "sql", "user": "reader", "password": "s3cret", "credential": "Team/aw", "description": "the sample" }, // kept
                "first": { "server": "a", "database": "db", "auth": "windows" }
              }
            }
            """);
        _settings.Update(d => d.SqlConnectionsOffered = ["aw", "first"]);
        var (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.SqlTabTitle, SettingsField.SqlConnectionsOffered);
        Push(Keys.Enter, Keys.Enter);                                 // the entry (the list opens on it, 2026-11-27), then Edit
        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // the Name row (four actions, File, Name)
        Push(Keys.Backspace, Keys.Backspace);
        Type("adventure");
        Push(Keys.Down, Keys.Enter);                                  // the Server row, under Name (the cursor stayed on Name, 2026-11-26)
        Push(Keys.Backspace, Keys.Backspace, Keys.Backspace);
        Type("new");
        Type("n3w-secret");                                           // the Password page: the server moved (E9)
        Push(Keys.Home, Keys.Enter);                                  // Save, and offer it (the cursor came back on Server)
        Push(Keys.Escape, Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(SettingsMenu.SqlWizardHostMovedNotice, Output);
        Assert.Contains("+ New connection", Output);
        Assert.Contains(SettingsMenu.SqlWizardMaskedKept, Output);
        Assert.Contains("Saved 'adventure' in ", Output);
        Assert.DoesNotContain("s3cret", Output);
        string text = File.ReadAllText(path);
        Assert.Contains("// the user's note", text);
        Assert.Contains("}, // kept", text);
        var loaded = SqlConfigFile.Load(path);
        Assert.Empty(loaded.Problems);
        Assert.Equal(["adventure", "first"], loaded.Connections.Select(c => c.Name));
        var adventure = loaded.Connections[0].Config;
        Assert.Equal(("new", "reader", "Team/aw", "the sample"), (adventure.Server, adventure.User, adventure.Credential, adventure.Description));
        Assert.Equal("n3w-secret", SqlSecrets.Resolve(loaded.Connections[0]).Value);
        Assert.Equal(["adventure", "first"], _settings.Current.SqlConnectionsOffered);
    }

    /// <summary>The first page lists the saved connections A to Z across both files (2026-10-11, the user's ask), not the profile's then the home's.</summary>
    [Fact]
    public async Task OnThePane_TheSqlWizard_ListsTheSavedConnectionsAToZ()
    {
        Directory.CreateDirectory(NeonSidekick.Settings.Profiles.ConfigsDirectory(_settings.ProfileDirectory));
        File.WriteAllText(SqlConfigFile.ProfilePath(_settings.ProfileDirectory), """{ "connections": { "zeta": { "server": "x", "database": "db", "auth": "windows" }, "Alpha": { "server": "y", "database": "db", "auth": "windows" } } }""");
        Directory.CreateDirectory(NeonSidekick.Settings.Profiles.ConfigsDirectory(_settings.StorageDirectory));
        File.WriteAllText(SqlConfigFile.GlobalPath(_settings.StorageDirectory), """{ "connections": { "mid": { "server": "z", "database": "db", "auth": "windows" } } }""");
        var (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.SqlTabTitle, SettingsField.SqlConnectionsOffered);
        Push(Keys.Escape);                               // the list: the visit ends
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        int list = Output.IndexOf(SettingsMenu.ConnectionWizardNewRow("connection"), StringComparison.Ordinal);
        Assert.True(list >= 0);
        int alpha = Output.IndexOf("Alpha", list, StringComparison.Ordinal), mid = Output.IndexOf("mid ", list, StringComparison.Ordinal), zeta = Output.IndexOf("zeta", list, StringComparison.Ordinal);
        Assert.True(alpha < mid && mid < zeta, $"Alpha {alpha}, mid {mid}, zeta {zeta}");
    }

    /// <summary>An edit's ESC on its summary is back to the list, Cancel there says nothing changed, ESC on the list ends the visit; the file untouched.</summary>
    [Fact]
    public async Task OnThePane_TheSqlWizard_AnEditsEscGoesBackToTheList_AndCancelChangesNothing()
    {
        string path = SqlConfigFile.ProfilePath(_settings.ProfileDirectory);
        Directory.CreateDirectory(NeonSidekick.Settings.Profiles.ConfigsDirectory(_settings.ProfileDirectory));
        const string Before = """{ "connections": { "aw": { "server": "x", "database": "db", "auth": "windows" } } }""";
        File.WriteAllText(path, Before);
        var (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.SqlTabTitle, SettingsField.SqlConnectionsOffered);
        Push(Keys.Enter, Keys.Enter);                    // aw (the list opens on it, 2026-11-27), then Edit
        Push(Keys.Escape);                               // its summary: back to its actions
        Push(Keys.Enter);                                // Edit again
        Push(Keys.Down, Keys.Down, Keys.Enter);          // Cancel, from Save hidden (aw is not offered)
        Push(Keys.Escape, Keys.Escape);                  // its actions, then the list: the visit ends
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(SettingsMenu.ConnectionWizardUnchangedNotice, Output);
        Assert.DoesNotContain(SettingsMenu.ConnectionNoneAddedNotice("connection"), Output);   // an edit left is no add left (2026-11-27)
        Assert.Equal(Before, File.ReadAllText(path));
    }

    /// <summary>
    /// The other five: a saved entry picked, renamed from its summary and saved hidden (the cursor's start, since it is not
    /// offered); the entry renamed in its file, its comment kept, its password (where it has one) still read.
    /// </summary>
    [Theory]
    [InlineData("oracle")]
    [InlineData("mysql")]
    [InlineData("postgres")]
    [InlineData("sqlite")]
    [InlineData("unc")]
    public async Task OnThePane_EachWizard_RenamesASavedEntry_KeepingItsPasswordAndComment(string family)
    {
        Directory.CreateDirectory(NeonSidekick.Settings.Profiles.ConfigsDirectory(_settings.ProfileDirectory));
        string path;
        Func<IReadOnlyList<string>> names;
        Func<string?> password;
        Action open;
        switch (family)
        {
            case "oracle":
                path = NeonSidekick.Oracle.OracleConfigFile.ProfilePath(_settings.ProfileDirectory);
                File.WriteAllText(path, "{ \"connections\": { // mine\n\"old\": { \"dataSource\": \"localhost:1521/FREEPDB1\", \"user\": \"neon\", \"password\": \"pw\" } } }");
                names = () => NeonSidekick.Oracle.OracleConfigFile.Load(path).Connections.Select(c => c.Name).ToList();
                password = () => NeonSidekick.Oracle.OracleSecrets.Resolve(NeonSidekick.Oracle.OracleConfigFile.Load(path).Connections[0]).Value;
                open = () => OpenMenuRow(ToolsText.OracleTabTitle, SettingsField.OracleConnectionsOffered);
                break;
            case "mysql":
                path = NeonSidekick.MySql.MySqlConfigFile.ProfilePath(_settings.ProfileDirectory);
                File.WriteAllText(path, "{ \"connections\": { // mine\n\"old\": { \"host\": \"localhost\", \"database\": \"shop\", \"user\": \"neon\", \"password\": \"pw\" } } }");
                names = () => NeonSidekick.MySql.MySqlConfigFile.Load(path).Connections.Select(c => c.Name).ToList();
                password = () => NeonSidekick.MySql.MySqlSecrets.Resolve(NeonSidekick.MySql.MySqlConfigFile.Load(path).Connections[0]).Value;
                open = () => OpenMenuRow(ToolsText.MySqlTabTitle, SettingsField.MySqlConnectionsOffered);
                break;
            case "postgres":
                path = NeonSidekick.Postgres.PostgresConfigFile.ProfilePath(_settings.ProfileDirectory);
                File.WriteAllText(path, "{ \"connections\": { // mine\n\"old\": { \"host\": \"localhost\", \"database\": \"shop\", \"user\": \"neon\", \"password\": \"pw\" } } }");
                names = () => NeonSidekick.Postgres.PostgresConfigFile.Load(path).Connections.Select(c => c.Name).ToList();
                password = () => NeonSidekick.Postgres.PostgresSecrets.Resolve(NeonSidekick.Postgres.PostgresConfigFile.Load(path).Connections[0]).Value;
                open = () => OpenMenuRow(ToolsText.PostgresTabTitle, SettingsField.PostgresConnectionsOffered);
                break;
            case "sqlite":
                path = NeonSidekick.Sqlite.SqliteConfigFile.ProfilePath(_settings.ProfileDirectory);
                File.WriteAllText(path, "{ \"databases\": { // mine\n\"old\": { \"path\": \"notes.db\", \"description\": \"the notes\" } } }");
                names = () => NeonSidekick.Sqlite.SqliteConfigFile.Load(path).Databases.Select(d => d.Name).ToList();
                password = () => NeonSidekick.Sqlite.SqliteConfigFile.Load(path).Databases[0].Config.Description;   // no password: the unasked-for row carried
                open = () => OpenMenuRow(ToolsText.SqliteTabTitle, SettingsField.SqliteDatabasesOffered);
                break;
            default:
                path = NeonSidekick.Unc.UncConfigFile.ProfilePath(_settings.ProfileDirectory);
                File.WriteAllText(path, "{ \"shares\": { // mine\n\"old\": { \"path\": \"//fs02/fin\", \"auth\": \"runas\", \"user\": \"CORP\\\\svc\", \"password\": \"pw\" } } }");
                names = () => NeonSidekick.Unc.UncConfigFile.Load(path).Shares.Select(s => s.Name).ToList();
                password = () => NeonSidekick.Unc.UncSecrets.Resolve(NeonSidekick.Unc.UncConfigFile.Load(path).Shares[0]).Value;
                open = () => OpenMenuRow(ToolsText.UncTabTitle, SettingsField.UncSharesOffered);
                break;
        }

        var (menu, _, _) = PaneMenu();
        open();
        Push(Keys.Enter, Keys.Enter);                                 // the entry (the list opens on it, 2026-11-27), then Edit
        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter); // from Save hidden (not offered) to the Name row
        Push(Keys.Backspace, Keys.Backspace, Keys.Backspace);
        Type("renamed");
        Push(Keys.Home, Keys.Down, Keys.Enter);                       // Save, hidden: Home, then one down (the cursor stayed on Name)
        Push(Keys.Escape, Keys.Escape, Keys.Escape, Keys.Escape);   // one more for the group menu (2026-10-09)

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(["renamed"], names());
        Assert.Equal(family == "sqlite" ? "the notes" : "pw", password());
        Assert.Contains("// mine", File.ReadAllText(path));
        Assert.Contains("Saved 'renamed' in ", Output);
        Assert.DoesNotContain("Added 'renamed'", Output);
    }
}

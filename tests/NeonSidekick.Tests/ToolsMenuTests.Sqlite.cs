using Microsoft.Data.Sqlite;
using NeonSidekick.App;
using NeonSidekick.Settings;
using NeonSidekick.Sqlite;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>The SQLite tab of <c>/tools</c> (2026-10-04): after MySQL, its rows, the wizard over a real file, the checklist and the default pick.</summary>
public partial class ToolsMenuTests
{
    /// <summary>The SQLite tab (<see cref="ToTab"/>), then the row and Enter.</summary>
    private void OpenSqliteRow(int row) => Push([.. ToTab(ToolsText.SqliteTabTitle), .. Enumerable.Repeat(Keys.Down, row), Keys.Enter]);

    private string MakeSqliteFile(string name)
    {
        Directory.CreateDirectory(_dir);
        string path = Path.Combine(_dir, name);
        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ConnectionString))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE a (x); CREATE TABLE b (y); CREATE VIEW v AS SELECT 1;";
            command.ExecuteNonQuery();
        }

        return path;
    }

    [Fact]
    public void TheTab_IsAfterMySql_WithItsRows_AndItsWordsArePinned()
    {
        Assert.Equal(ToolsText.MenuIndex(ToolsText.MySqlTabTitle) + 1, ToolsText.MenuIndex(ToolsText.SqliteTabTitle));   // menus on Database since 2026-10-09
        Assert.True(InGroup(ToolsText.SqliteTabTitle));
        Assert.Equal(
            [SettingsField.SqliteTools, SettingsField.SqliteMode, SettingsField.SqliteStatementsAllowed, SettingsField.SqliteDatabasesOffered, SettingsField.SqliteSandboxFiles, SettingsField.SqlitePercentMention, SettingsField.SqliteQueryMaxRows, SettingsField.SqliteQueryTimeoutSeconds],
            TabFields(ToolsText.SqliteTabTitle));
        Assert.Equal("Opened 'shop' read-only: 3 tables and views.", SettingsMenu.SqliteWizardTestOk("shop", 3));
        Assert.Equal("none of 2", SettingsMenu.SqliteOfferedValue(null, new SqliteCatalog([new("a", new() { Path = "a.db" }, "x.json"), new("b", new() { Path = "b.db" }, "x.json")], [])));
    }

    /// <summary><c>SQLite add database</c>: the profile's file, a name, the file, no description; Test opens it read-only; Save offers it.</summary>
    [Fact]
    public async Task OnThePane_TheSqliteWizard_WalksADatabase_TestsIt_AndSavesItOffered()
    {
        string db = MakeSqliteFile("shop.db");
        string path = SqliteConfigFile.ProfilePath(_settings.ProfileDirectory);
        var (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.SqliteTabTitle, SettingsField.SqliteDatabasesOffered);
        Push(Keys.Home, Keys.Enter);              // + New database: the list first (2026-11-27)
        Push(Keys.Enter);                         // the profile's file
        Type("my shop");                          // refused: a space
        Push([.. Enumerable.Repeat(Keys.Backspace, 7)]);
        Type("shop");
        Type(db);
        Push(Keys.Enter);                         // no description
        Push(Keys.Down, Keys.Down, Keys.Enter);   // Test
        Push(Keys.Up, Keys.Up, Keys.Enter);       // Save, and offer it
        Push(Keys.Escape, Keys.Escape, Keys.Escape);   // one more for the group menu (2026-10-09)

        await menu.ShowAsync(CancellationToken.None);

        var shop = Assert.Single(SqliteConfigFile.Load(path).Databases);
        Assert.Equal(("shop", db), (shop.Name, shop.FullPath));
        Assert.Contains(SettingsMenu.SqlWizardNameSpaces, Output);
        Assert.Contains(SettingsMenu.SqliteWizardTestOk("shop", 3), Output);
        Assert.Contains(SettingsMenu.SqliteWizardAdded("shop", path), Output);
        Assert.Equal(["shop"], _settings.Current.SqliteDatabasesOffered);
    }

    /// <summary><c>SQLite databases offered</c> lists A to Z (2026-10-11, the user's ask), not the file's order: the first row is <c>Alpha</c>.</summary>
    [Fact]
    public async Task OnThePane_TheSqliteOffered_ListsTheDatabasesAToZ()
    {
        Directory.CreateDirectory(NeonSidekick.Settings.Profiles.ConfigsDirectory(_settings.ProfileDirectory));
        File.WriteAllText(SqliteConfigFile.ProfilePath(_settings.ProfileDirectory), """{ "databases": { "zeta": { "path": "z.db" }, "Alpha": { "path": "a.db" } } }""");
        var (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.SqliteTabTitle, SettingsField.SqliteDatabasesOffered);
        Push(Keys.Char(' '));                     // Alpha on, the first row
        Push(Keys.Escape);
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(["Alpha"], _settings.Current.SqliteDatabasesOffered);
    }

    /// <summary><c>SQLite mode</c> (2026-10-05): read-only by default, the pick lists both with their hints, read-write saved.</summary>
    [Fact]
    public async Task OnThePane_TheProtectionMode_PicksReadWrite()
    {
        Assert.Equal("read-only", _settings.Current.SqliteMode);
        Assert.StartsWith("read-write  ", SettingsMenu.SqliteModeLabel("read-write"), StringComparison.Ordinal);   // a gap past the longest name
        var (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.SqliteTabTitle, SettingsField.SqliteMode);
        Push(Keys.Down, Keys.Enter);              // read-write
        Push(Keys.Escape, Keys.Escape);   // one more for the group menu (2026-10-09)

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal("read-write", _settings.Current.SqliteMode);
        Assert.Contains(SqliteModes.Describe("read-only"), Output);
    }

    /// <summary><c>SQLite statements allowed</c> (later on 2026-10-05): changing data, creating and reading by default; Enter ticks dropping beside them.</summary>
    [Fact]
    public async Task OnThePane_TheStatementsAllowed_TicksAKind()
    {
        Assert.Equal(["data", "create", "read"], _settings.Current.SqliteStatementsAllowed);
        var (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.SqliteTabTitle, SettingsField.SqliteStatementsAllowed);
        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // dropping, after deleting (later on 2026-10-05)
        Push(Keys.Escape);                                   // out of the checklist
        Push(Keys.Escape, Keys.Escape);   // one more for the group menu (2026-10-09)

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(["data", "create", "drop", "read"], _settings.Current.SqliteStatementsAllowed);
        Assert.Contains("DROP TABLE, INDEX, VIEW, TRIGGER", Output);
    }

    /// <summary>D puts the default back (2026-10-05, the user's ask): changing data, creating, reading, whatever was ticked.</summary>
    [Fact]
    public async Task OnThePane_TheStatementsAllowed_DefaultPutsTheDefaultBack()
    {
        _settings.Update(d => d.SqliteStatementsAllowed = ["delete", "drop", "pragma"]);
        var (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.SqliteTabTitle, SettingsField.SqliteStatementsAllowed);
        Push(Keys.Char('d'));
        Push(Keys.Escape);
        Push(Keys.Escape, Keys.Escape);   // one more for the group menu (2026-10-09)

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(["data", "create", "read"], _settings.Current.SqliteStatementsAllowed);
        Assert.Contains(SettingsMenu.DefaultsButton, Output);
        Assert.Contains(SettingsMenu.DefaultToggleKeys, Output);
    }

    /// <summary>N clears every kind and A ticks them all, saved in menu order.</summary>
    [Fact]
    public async Task OnThePane_TheStatementsAllowed_NoneThenAll()
    {
        var (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.SqliteTabTitle, SettingsField.SqliteStatementsAllowed);
        Push(Keys.Char('n'));
        Push(Keys.Char('a'));
        Push(Keys.Escape);
        Push(Keys.Escape, Keys.Escape);   // one more for the group menu (2026-10-09)

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(SqliteStatementKinds.Names, _settings.Current.SqliteStatementsAllowed);
    }

    [Fact]
    public void TheStatementsAllowed_Value_NamesTwo_CountsMore_AndSaysWhenUnused()
    {
        Assert.Equal("changing data", SettingsMenu.SqliteStatementsValue(["data"], "read-write"));
        Assert.Equal("changing data, dropping", SettingsMenu.SqliteStatementsValue(["DROP", "data", "nonsense"], "read-write"));
        Assert.Equal("changing data, creating, reading", SettingsMenu.SqliteStatementsValue(["data", "create", "read"], "read-write"));
        Assert.Equal("4 of 8", SettingsMenu.SqliteStatementsValue(["data", "create", "drop", "read"], "read-write"));
        Assert.Equal("none (used under read-write)", SettingsMenu.SqliteStatementsValue([], "read-only"));
        Assert.Equal("changing data, creating, reading (used under read-write)", SettingsMenu.SqliteStatementsValue(null, null));
    }

    /// <summary>The checklist ticks a named database, ESC out of the wizard's first page writes nothing.</summary>
    [Fact]
    public async Task OnThePane_TheChecklist_AndEscOutOfTheWizard()
    {
        Assert.Null(SqliteConfigFile.AddDatabase(SqliteConfigFile.GlobalPath(_settings.StorageDirectory), "notes", new SqliteDatabaseConfig { Path = MakeSqliteFile("notes.db") }));
        var (menu, _, _) = PaneMenu();
        OpenMenuRow(ToolsText.SqliteTabTitle, SettingsField.SqliteDatabasesOffered);
        Push(Keys.Char(' '));                     // tick notes (Space, 2026-11-27)
        Push(Keys.Home, Keys.Enter);              // + New database: the wizard
        Push(Keys.Escape);                        // out of its first page: nothing
        Push(Keys.Escape, Keys.Escape, Keys.Escape);   // one more for the group menu (2026-10-09)

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(["notes"], _settings.Current.SqliteDatabasesOffered);
        Assert.Contains(SettingsMenu.ConnectionNoneAddedNotice("database"), Output);
        Assert.False(File.Exists(SqliteConfigFile.ProfilePath(_settings.ProfileDirectory)));
    }
}

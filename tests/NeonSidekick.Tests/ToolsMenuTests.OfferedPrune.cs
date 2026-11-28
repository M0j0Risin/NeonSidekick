using NeonSidekick.App;
using NeonSidekick.Settings;
using NeonSidekick.Sqlite;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.Tests;

/// <summary>
/// The offered checklists drop a saved name they no longer list as they open (2026-10-04, the user's call: such a name rode along
/// unseen at every save, even N kept it, so <c>profile.json</c> held workflows long deleted). The status line names what went; a
/// whole file that cannot be read drops nothing, and a name a load problem still names (a broken entry, a workflow that failed to
/// load) keeps its tick.
/// </summary>
public partial class ToolsMenuTests
{
    /// <summary>Seeds <paramref name="field"/> with "gone" before <paramref name="kept"/>, opens its checklist and leaves it at once: the gone name is dropped and named, and no "unchanged" follows.</summary>
    private async Task AssertDroppedAsItOpensAsync(SettingsField field, Action<AppSettingsData, List<string>> seed, Func<AppSettingsData, List<string>?> read, Action open, params string[] kept)
    {
        _settings.Update(d => seed(d, ["gone", .. kept]));
        var (menu, _, _) = PaneMenu();
        open();
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(kept, read(_settings.Current));
        Assert.Contains(SettingsMenu.StaleDroppedNotice(field, ["gone"]), Output);
        Assert.DoesNotContain(SettingsMenu.UnchangedNotice, Output);
    }

    private void WriteProfileFile(string path, string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, json);
    }

    [Fact]
    public async Task TheSqlOffered_DropsAGoneName_AsItOpens()
    {
        WriteProfileFile(NeonSidekick.Sql.SqlConfigFile.ProfilePath(_settings.ProfileDirectory), """{ "connections": { "aw": { "server": "x", "database": "db", "auth": "windows" } } }""");
        await AssertDroppedAsItOpensAsync(SettingsField.SqlConnectionsOffered, (d, v) => d.SqlConnectionsOffered = v, d => d.SqlConnectionsOffered,
            () => Push([.. ToTab(ToolsText.SqlTabTitle), Keys.Down, Keys.Down, Keys.Down, Keys.Enter]), "aw");
    }

    [Fact]
    public async Task TheOracleOffered_DropsAGoneName_AsItOpens()
    {
        WriteProfileFile(NeonSidekick.Oracle.OracleConfigFile.ProfilePath(_settings.ProfileDirectory), """{ "connections": { "free": { "dataSource": "x:1521/y", "user": "u" } } }""");
        await AssertDroppedAsItOpensAsync(SettingsField.OracleConnectionsOffered, (d, v) => d.OracleConnectionsOffered = v, d => d.OracleConnectionsOffered, () => OpenMenuRow(ToolsText.OracleTabTitle, SettingsField.OracleConnectionsOffered), "free");
    }

    [Fact]
    public async Task TheMySqlOffered_DropsAGoneName_AsItOpens()
    {
        WriteProfileFile(NeonSidekick.MySql.MySqlConfigFile.ProfilePath(_settings.ProfileDirectory), """{ "connections": { "shop": { "host": "localhost", "database": "db", "user": "reader" } } }""");
        await AssertDroppedAsItOpensAsync(SettingsField.MySqlConnectionsOffered, (d, v) => d.MySqlConnectionsOffered = v, d => d.MySqlConnectionsOffered, () => OpenMenuRow(ToolsText.MySqlTabTitle, SettingsField.MySqlConnectionsOffered), "shop");
    }

    [Fact]
    public async Task ThePostgresOffered_DropsAGoneName_AsItOpens()
    {
        WriteProfileFile(NeonSidekick.Postgres.PostgresConfigFile.ProfilePath(_settings.ProfileDirectory), """{ "connections": { "shop": { "host": "localhost", "database": "shop", "user": "reader" } } }""");
        await AssertDroppedAsItOpensAsync(SettingsField.PostgresConnectionsOffered, (d, v) => d.PostgresConnectionsOffered = v, d => d.PostgresConnectionsOffered, () => OpenMenuRow(ToolsText.PostgresTabTitle, SettingsField.PostgresConnectionsOffered), "shop");
    }

    [Fact]
    public async Task TheSqliteOffered_DropsAGoneName_AsItOpens()
    {
        Assert.Null(SqliteConfigFile.AddDatabase(SqliteConfigFile.GlobalPath(_settings.StorageDirectory), "notes", new SqliteDatabaseConfig { Path = MakeSqliteFile("notes.db") }));
        await AssertDroppedAsItOpensAsync(SettingsField.SqliteDatabasesOffered, (d, v) => d.SqliteDatabasesOffered = v, d => d.SqliteDatabasesOffered, () => OpenMenuRow(ToolsText.SqliteTabTitle, SettingsField.SqliteDatabasesOffered), "notes");
    }

    [Fact]
    public async Task TheUncOffered_DropsAGoneName_AsItOpens()
    {
        WriteProfileFile(NeonSidekick.Unc.UncConfigFile.ProfilePath(_settings.ProfileDirectory), """{ "shares": { "eng": { "path": "//fs01/eng" } } }""");
        await AssertDroppedAsItOpensAsync(SettingsField.UncSharesOffered, (d, v) => d.UncSharesOffered = v, d => d.UncSharesOffered, () => OpenMenuRow(ToolsText.UncTabTitle, SettingsField.UncSharesOffered), "eng");
    }

    [Fact]
    public async Task TheComfyOffered_DropsAGoneName_AsItOpens()
    {
        ComfyWorkflowFile(_settings.ProfileComfyDirectory, "pony-txt2img");
        await AssertDroppedAsItOpensAsync(SettingsField.ComfyWorkflowsOffered, (d, v) => d.ComfyWorkflowsOffered = v, d => d.ComfyWorkflowsOffered, () => OpenImagesRow(3), "pony-txt2img");
    }

    /// <summary>
    /// A broken entry keeps every offer through the opening and through a save (2026-11-28, the a9235f1e review's #19/#77: the list prunes as
    /// the turns do, only when both files read clean), the gone name too.
    /// </summary>
    [Fact]
    public async Task TheSqlOffered_KeepsABrokenEntrysName()
    {
        WriteProfileFile(NeonSidekick.Sql.SqlConfigFile.ProfilePath(_settings.ProfileDirectory), """{ "connections": { "aw": { "server": "x", "database": "db", "auth": "windows" }, "broken": { "auth": "windows" } } }""");
        _settings.Update(d => d.SqlConnectionsOffered = ["gone", "broken"]);
        var (menu, _, _) = PaneMenu();
        Push([.. ToTab(ToolsText.SqlTabTitle), Keys.Down, Keys.Down, Keys.Down, Keys.Enter]);
        Push(Keys.Char(' '));                                // aw on (Space, 2026-11-27)
        Push(Keys.Escape, Keys.Escape, Keys.Escape);   // one more for the group menu (2026-10-09)

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(["aw", "gone", "broken"], _settings.Current.SqlConnectionsOffered);
        Assert.DoesNotContain(SettingsMenu.StaleDroppedNotice(SettingsField.SqlConnectionsOffered, ["gone"]), Output);
    }

    /// <summary>A profile file that cannot be read hides its names, so nothing is dropped while it is broken.</summary>
    [Fact]
    public async Task TheSqlOffered_DropsNothing_WhileAFileCannotBeRead()
    {
        WriteProfileFile(NeonSidekick.Sql.SqlConfigFile.ProfilePath(_settings.ProfileDirectory), "{ not json");
        WriteProfileFile(NeonSidekick.Sql.SqlConfigFile.GlobalPath(_settings.StorageDirectory), """{ "connections": { "aw": { "server": "x", "database": "db", "auth": "windows" } } }""");
        _settings.Update(d => d.SqlConnectionsOffered = ["mine", "aw"]);
        var (menu, _, _) = PaneMenu();
        Push([.. ToTab(ToolsText.SqlTabTitle), Keys.Down, Keys.Down, Keys.Down, Keys.Enter]);
        Push(Keys.Escape, Keys.Escape, Keys.Escape);   // one more for the group menu (2026-10-09)

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(["mine", "aw"], _settings.Current.SqlConnectionsOffered);
        Assert.DoesNotContain("no longer listed", Output);
    }

    /// <summary>A workflow whose file failed to load keeps its tick; the gone one goes.</summary>
    [Fact]
    public async Task TheComfyOffered_KeepsAWorkflowThatFailedToLoad()
    {
        ComfyWorkflowFile(_settings.ProfileComfyDirectory, "pony-txt2img");
        File.WriteAllText(Path.Combine(_settings.ProfileComfyDirectory, "broken.json"), "{ not json");
        _settings.Update(d => d.ComfyWorkflowsOffered = ["gone", "broken", "pony-txt2img"]);
        var (menu, _, _) = PaneMenu();
        OpenImagesRow(3);
        Push(Keys.Escape, Keys.Escape, Keys.Escape);   // one more for the group menu (2026-10-09)

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(["broken", "pony-txt2img"], _settings.Current.ComfyWorkflowsOffered);
        Assert.Contains(SettingsMenu.StaleDroppedNotice(SettingsField.ComfyWorkflowsOffered, ["gone"]), Output);
    }

    [Fact]
    public void StaleDroppedNotice_NamesTheFieldTheCountAndTheNames() =>
        Assert.Equal("ComfyUI workflows: dropped 2 no longer listed: a, b", SettingsMenu.StaleDroppedNotice(SettingsField.ComfyWorkflowsOffered, ["a", "b"]));

    /// <summary>
    /// The ComfyUI list's rows line up (2026-10-04, the user's ask): family, shape and size each start in one column, the size's <c>×</c> too.
    /// Since 2026-11-25 the size is blank where the graph takes none, and the scope column after it still lines up.
    /// </summary>
    [Fact]
    public void TheComfyOfferedRows_LineUpTheirColumns()
    {
        const string Sized = "{\"6\":{\"class_type\":\"CLIPTextEncode\",\"inputs\":{\"text\":\"{{prompt}}\"}},\"5\":{\"class_type\":\"EmptyLatentImage\",\"inputs\":{\"width\":\"{{width}}\",\"height\":\"{{height}}\"}}}";
        Directory.CreateDirectory(_settings.ProfileComfyDirectory);
        File.WriteAllText(Path.Combine(_settings.ProfileComfyDirectory, "a.json"), Sized);
        File.WriteAllText(Path.Combine(_settings.ProfileComfyDirectory, "image-to-image-long.json"),
            "{\"6\":{\"class_type\":\"CLIPTextEncode\",\"inputs\":{\"text\":\"{{prompt}}\"}},\"7\":{\"class_type\":\"LoadImage\",\"inputs\":{\"image\":\"{{image}}\"}},\"5\":{\"class_type\":\"EmptyLatentImage\",\"inputs\":{\"width\":\"{{width}}\",\"height\":\"{{height}}\"}}}");
        ComfyWorkflowFile(_settings.ProfileComfyDirectory, "no-size");
        var installed = new NeonSidekick.Comfy.ComfyWorkflowCatalog(() => [_settings.ProfileComfyDirectory]).Workflows;
        var columns = SettingsMenu.ComfyOfferedColumns.Of(installed);
        var rows = installed.Select(w => Markup.Remove(SettingsMenu.ComfyOfferedRow(w, false, columns))).ToList();
        var scoped = installed.Select(w => Markup.Remove(SettingsMenu.ComfyOfferedRow(w, false, columns, scope: "global"))).ToList();

        Assert.Equal(["a", "image-to-image-long", "no-size"], installed.Select(w => w.Name));
        Assert.Equal("image-to-image-long".Length + 2, columns.Name);
        Assert.StartsWith("[ ] a" + new string(' ', columns.Name - 1), rows[0]);
        Assert.Equal(rows[0].IndexOf("text → image", StringComparison.Ordinal), rows[1].IndexOf("image → image", StringComparison.Ordinal));   // the shapes in one column
        Assert.Contains("text → image   ", rows[0]);                                                                                          // padded to image → image, two apart
        Assert.Equal(rows[0].IndexOf('×'), rows[1].IndexOf('×'));                                                                             // the sizes too
        Assert.DoesNotContain('×', rows[2]);                                                                                                  // no size where the graph takes none
        Assert.Equal(scoped[0].IndexOf("global", StringComparison.Ordinal), scoped[2].IndexOf("global", StringComparison.Ordinal));          // the scope in one column
        Assert.DoesNotContain(" · ", rows[0]);
    }
}

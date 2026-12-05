using NeonSidekick.App;
using NeonSidekick.Settings;

namespace NeonSidekick.Tests;

/// <summary>
/// The KV cache item's upgrade on load (2026-12-05, the user's ask: <c>KV cache</c> an item of its own on both bars, <i>Embedded show KV on
/// tool bars</i> retired): a profile keeps what it showed, and an order saved before the item has it just before the model.
/// </summary>
public sealed class KvItemUpgradeTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    /// <summary>The neon profile's own lists (2026-12-05): its toolbar order and right side, saved before the item.</summary>
    private static readonly List<string> NeonToolbarRight = ["cmdlist", "police", "isolation", "path", "model"];

    private static List<string> NeonToolbarOrder() =>
    [
        "settings", "tools", "sessions", "divider:1", "profile", "themes", "usage", "divider:2", "memory", "skills", "advisors",
        "divider:3", "commands", "prompts", "queue", "divider:4", "files", "web", "webui", "divider:5", "mcp", "midi", "ask",
        "image", "docker", "eventlog", "network", "services", "tasks", "directory", "obsidian", "sql", "oracle", "mysql", "sqlite",
        "duckdb", "postgres", "unc", "ha", "comfy", "camera", "print", "log", "process", "comfyview", "comfythumbs", "favorites",
        "youtube", "browserlinks", "shoppinglist", "cmdlist", "police", "isolation", "path", "model",
    ];

    [Fact]
    public void TheRetiredKey_IsReadFromTheText()
    {
        Assert.Equal("EmbeddedKvOnToolbars", KvItemUpgrade.RetiredKey);
        Assert.True(KvItemUpgrade.RetiredValue("{ \"EmbeddedKvOnToolbars\": true }"));
        Assert.False(KvItemUpgrade.RetiredValue("{ \"EmbeddedKvOnToolbars\": false }"));
        Assert.Null(KvItemUpgrade.RetiredValue("{ \"SchemaVersion\": 2 }"));
        Assert.Null(KvItemUpgrade.RetiredValue("{ \"EmbeddedKvOnToolbars\": \"yes\" }"));
        Assert.Null(KvItemUpgrade.RetiredValue("not json"));
        Assert.Null(KvItemUpgrade.RetiredValue("[]"));
    }

    /// <summary>The key true: each saved items list holding the model gains the KV cache, the toolbar's kept items too; a null list is left to the defaults.</summary>
    [Fact]
    public void KeyTrue_TheSavedItemsListsWithTheModel_GainIt()
    {
        var data = new AppSettingsData
        {
            StatusBarItems = ["status", "usage", "model"],
            ToolbarItems = ["settings", "model"],
            ToolbarLastItems = ["tools", "model"],
        };

        KvItemUpgrade.Apply(data, "{ \"EmbeddedKvOnToolbars\": true }");

        Assert.Equal(["status", "usage", "kv", "model"], data.StatusBarItems);
        Assert.Equal(["settings", "kv", "model"], data.ToolbarItems);
        Assert.Equal(["tools", "kv", "model"], data.ToolbarLastItems);

        var plain = new AppSettingsData { ToolbarItems = ["settings", "path"] };
        KvItemUpgrade.Apply(plain, "{ \"EmbeddedKvOnToolbars\": true }");
        Assert.Null(plain.StatusBarItems);   // the defaults, which hold it on the status bar
        Assert.True(StatusBarItems.Resolve(plain.StatusBarItems).Contains(StatusBarItems.Kv));
        Assert.Equal(["settings", "path"], plain.ToolbarItems);   // no model checked: nothing showed the word
    }

    /// <summary>The key false: nothing gains it, and a null status bar list becomes the old defaults outright, without it.</summary>
    [Fact]
    public void KeyFalse_NothingGainsIt_ANullStatusBarListIsMadeExplicit()
    {
        var data = new AppSettingsData { ToolbarItems = ["settings", "model"] };

        KvItemUpgrade.Apply(data, "{ \"EmbeddedKvOnToolbars\": false }");

        Assert.Equal(["status", "spinner", "reading", "usage", "model"], data.StatusBarItems);
        Assert.False(StatusBarItems.Resolve(data.StatusBarItems).Contains(StatusBarItems.Kv));
        Assert.Equal(["settings", "model"], data.ToolbarItems);
    }

    /// <summary>
    /// The placement, with no key at all (a profile saved before the setting existed): a saved order without the KV cache gets it just
    /// before the model, and so does its right side; a second load changes nothing.
    /// </summary>
    [Fact]
    public void NoKey_AnOrderWithoutIt_GetsItBeforeTheModel_AndItsRightSideToo()
    {
        var data = new AppSettingsData
        {
            ToolbarOrder = NeonToolbarOrder(),
            ToolbarRight = [.. NeonToolbarRight],
            StatusBarOrder = ["status", "spinner", "reading", "usage", "model", "cwd"],
            StatusBarRight = ["model", "cwd"],
        };

        KvItemUpgrade.Apply(data, "{ \"SchemaVersion\": 2 }");

        Assert.Equal(["cmdlist", "police", "isolation", "path", "kv", "model"], data.ToolbarOrder![^6..]);
        Assert.Equal(["cmdlist", "police", "isolation", "path", "kv", "model"], data.ToolbarRight);
        Assert.Equal(["status", "spinner", "reading", "usage", "kv", "model", "cwd"], data.StatusBarOrder);
        Assert.Equal(["kv", "model", "cwd"], data.StatusBarRight);
        Assert.Null(data.StatusBarItems);   // no key: visibility untouched
        Assert.Equal([ToolbarItems.Kv, ToolbarItems.Model], ToolbarItems.Sides(data.ToolbarOrder, data.ToolbarRight).Right.TakeLast(2));

        List<string>[] before = [[.. data.ToolbarOrder], [.. data.ToolbarRight], [.. data.StatusBarOrder], [.. data.StatusBarRight]];
        KvItemUpgrade.Apply(data, "{ \"SchemaVersion\": 2 }");
        Assert.Equal(before, [data.ToolbarOrder, data.ToolbarRight!, data.StatusBarOrder, data.StatusBarRight!]);
    }

    /// <summary>
    /// A profile saved by this build is never re-upgraded: its order holds the KV cache already and its file no key (but the marker every
    /// save since writes), so a right side the user moved the item out of stays as the user left it.
    /// </summary>
    [Fact]
    public void AnOrderHoldingIt_IsTheUsers_ItsRightSideLeftAlone()
    {
        var data = new AppSettingsData
        {
            ToolbarOrder = ["kv", "settings", "path", "model"],
            ToolbarRight = ["path", "model"],
            StatusBarItems = ["status", "model"],
        };

        KvItemUpgrade.Apply(data, "{ \"SchemaVersion\": 2, \"TranscriptThumbnails\": \"small\" }");

        Assert.Equal(["kv", "settings", "path", "model"], data.ToolbarOrder);
        Assert.Equal(["path", "model"], data.ToolbarRight);
        Assert.Equal(["status", "model"], data.StatusBarItems);
    }

    /// <summary>
    /// A status bar saved before the item with no order (null until the user moves an item) but a right list of its own: no retired key, no
    /// marker, so it is from before the item and the KV cache joins the right side before the model (2026-12-05, a review finding); the same
    /// file saved by this build (the marker there) is left as the user has it.
    /// </summary>
    [Fact]
    public void NoKeyNoMarker_ARightListWithoutAnOrder_GainsIt_TheMarkerLeavesItAlone()
    {
        Assert.Equal("TranscriptThumbnails", KvItemUpgrade.MarkerKey);
        Assert.True(KvItemUpgrade.HasKey("{ \"TranscriptThumbnails\": \"off\" }", KvItemUpgrade.MarkerKey));
        Assert.False(KvItemUpgrade.HasKey("{ \"SchemaVersion\": 2 }", KvItemUpgrade.MarkerKey));
        Assert.False(KvItemUpgrade.HasKey("not json", KvItemUpgrade.MarkerKey));

        var old = new AppSettingsData { StatusBarRight = ["usage", "model", "cwd"] };
        KvItemUpgrade.Apply(old, "{ \"SchemaVersion\": 2 }");
        Assert.Equal(["usage", "kv", "model", "cwd"], old.StatusBarRight);
        Assert.Null(old.StatusBarOrder);

        var mine = new AppSettingsData { StatusBarRight = ["usage", "model", "cwd"] };
        KvItemUpgrade.Apply(mine, "{ \"SchemaVersion\": 2, \"TranscriptThumbnails\": \"small\" }");
        Assert.Equal(["usage", "model", "cwd"], mine.StatusBarRight);
    }

    /// <summary>The key present: a right side gains it even with the order null (the default order holds it already).</summary>
    [Fact]
    public void KeyPresent_ASavedRightSide_GainsIt_WithoutASavedOrder()
    {
        var data = new AppSettingsData { ToolbarRight = ["path", "model"], StatusBarRight = ["usage", "model", "cwd"] };

        KvItemUpgrade.Apply(data, "{ \"EmbeddedKvOnToolbars\": false }");

        Assert.Equal(["path", "kv", "model"], data.ToolbarRight);
        Assert.Equal(["usage", "kv", "model", "cwd"], data.StatusBarRight);
        Assert.Null(data.ToolbarOrder);
    }

    /// <summary>Every read site upgrades: the profile a start loads and another profile's file read by <see cref="Profiles.ReadProfileFile"/>.</summary>
    [Fact]
    public async Task BothReadSites_Upgrade_AndTheNextSaveDropsTheKey()
    {
        string json = "{ \"EmbeddedKvOnToolbars\": true, \"ToolbarItems\": [\"settings\", \"model\"], \"ToolbarOrder\": [\"settings\", \"path\", \"model\"], \"ToolbarRight\": [\"path\", \"model\"], \"SchemaVersion\": 2 }";
        Directory.CreateDirectory(Profiles.Directory(_dir, Profiles.DefaultName));
        string file = Profiles.ProfileFile(_dir, Profiles.DefaultName);
        File.WriteAllText(file, json);

        var read = Profiles.ReadProfileFile(file);
        Assert.Equal(["settings", "kv", "model"], read.ToolbarItems);
        Assert.Equal(["settings", "path", "kv", "model"], read.ToolbarOrder);
        Assert.Equal(["path", "kv", "model"], read.ToolbarRight);

        using (var settings = new AppSettings(_dir))
        {
            Assert.Equal(["settings", "kv", "model"], settings.Current.ToolbarItems);
            Assert.Equal(["path", "kv", "model"], settings.Current.ToolbarRight);
            settings.Update(d => d.LlmModel = "saved");
            await settings.FlushAsync();
        }

        Assert.DoesNotContain(KvItemUpgrade.RetiredKey, File.ReadAllText(file), StringComparison.Ordinal);
        using var reloaded = new AppSettings(_dir);
        Assert.Equal(["settings", "kv", "model"], reloaded.Current.ToolbarItems);
        Assert.Equal(["settings", "path", "kv", "model"], reloaded.Current.ToolbarOrder);
    }
}

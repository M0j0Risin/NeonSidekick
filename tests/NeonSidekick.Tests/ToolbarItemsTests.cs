using NeonSidekick.App;
using NeonSidekick.UI;
using Xunit;

namespace NeonSidekick.Tests;

/// <summary><c>Show toolbar</c>'s checklist (2026-09-29, the user's ask): the items, their glyphs, rows, and how a saved list reads.</summary>
public sealed class ToolbarItemsTests
{
    [Fact]
    public void TheItems_AreTheStripInOrder_ThePathLast()
    {
        // The ID card after the gear and the rising chart after the Usage chart (later on 2026-09-29, the user's ask); the tool
        // switches, the log and the two viewers in the user's order, the chart moved behind the log (2026-10-03) and behind the viewers later that day, the last glyph.
        Assert.Equal(
        [
            "settings", "profile", "themes", "webui", "tools", "mcp", "skills", "commands", "sessions", "midi", "usage", "memory", "prompts", "queue", "ask", "cmdlist", "police", "isolation",
            "isolationnet", "files", "image", "web", "advisors", "docker", "eventlog", "network", "services", "tasks", "directory", "obsidian", "sql", "oracle", "mysql", "sqlite", "duckdb", "postgres", "unc", "ha", "comfy", "camera", "print",
            "log", "process", "favorites", "youtube", "browserlinks", "shoppinglist", "huggingface", "downloads", "path", "kv", "model",
        ], ToolbarItems.Names);   // "isolationnet" after "isolation" (2026-12-09, Item #13); "downloads" after "huggingface" (2026-12-08, /downloads); "huggingface" after "shoppinglist" (2026-12-05, /hf); "shell" after "police" until 🐚 left the strip (2026-12-01, the user's pick); the model's name after the path (2026-10-12, the user's ask); "perf" before the path until it was retired (2026-10-14); "sys" after "commands" until it was (2026-11-07); "midi" after "sessions" since 2026-11-12 (the user's ask)
        Assert.Equal("⚙️ 🪪 🧮 📱 🛠️ 🔌 🎓 🪄 💬 🎹 📊 💾 📣 ⏳ 🙋 🔒 👮 🫧 🧱 📁 🖼️ 🌐 🦉 🐳 🪵 📡 🧩 📅 🏢 💎 🛢️ 🔮 🐬 🪶 🦆 🐘 🔗 🏠 🎨 📸 🖨️ 📄 ⚡ 💖 📺 ⭐ 🛒 🤗 📥 📂", string.Join(" ", ToolbarItems.Names.SkipLast(2).Select(ToolbarItems.Glyph)));   // the KV cache and the name drawn as text (2026-12-05)   // 💖 after 🪟 (2026-11-29)   // the folder since 2026-09-29
        Assert.Equal("", ToolbarItems.Glyph(ToolbarItems.Model));   // no glyph: the name itself
        Assert.Equal(ChatScreen.ToolbarStrip, string.Join(" ", ToolbarItems.Names.Where(id => id is not ("cmdlist" or "police" or "isolation" or "isolationnet" or "path" or "kv" or "model")).Select(ToolbarItems.Glyph)));   // one source for the glyphs
        Assert.Equal(FolderText.FolderGlyph, ToolbarItems.Glyph(ToolbarItems.Path));   // the Folders pane's, one source
        Assert.All(ToolbarItems.Names.SkipLast(3), id => Assert.Equal(ChatScreen.ToolbarWord(ToolbarItems.Glyph(id)), ToolbarItems.Describe(id)));   // the note is the line the glyph runs
        Assert.Equal(ChatScreen.CwdBrowseLine, ToolbarItems.Describe(ToolbarItems.Path));
        Assert.Equal("/server", ToolbarItems.Describe(ToolbarItems.Model));
        Assert.Equal("Model name", ToolbarItems.Title(ToolbarItems.Model));
        Assert.Equal("Model name: Qwen3-30B · double-click to open", ToolbarItems.ModelNote("Qwen3-30B"));
        Assert.DoesNotContain(ToolbarItems.Model, ToolbarItems.Defaults);
        Assert.Equal(ToolsText.SwitchWords.Where(w => w is not (ToolsText.ShellSwitchWord or ToolsText.ShoppingSwitchWord or ToolsText.TimersSwitchWord or ToolsText.ClockSwitchWord or ToolsText.HelpSwitchWord or ToolsText.MonitorsSwitchWord or ToolsText.SessionsSwitchWord or ToolsText.SkillsSwitchWord)), ToolbarItems.Names.Where(id => ToolsText.ToolbarSwitchField(id) is not null));   // /tools shell has no glyph since 🐚 left (2026-12-01)   // 🎓 shares skills with /tools but opens /skills (2026-11-30)   // 💾 shares sessions with /tools but opens /sessions (2026-11-21)   // the clock and help have no glyph either (2026-10-18)
        Assert.Equal([ToolbarItems.Files, ToolbarItems.ShoppingList], ToolbarItems.Resolve(["files", "Shopping"]).Order(StringComparer.Ordinal));   // a saved "shopping" (🛒's id for a few hours) is the list's item   // each switch's id is its /tools word; shopping's 🛒 opens the list instead (2026-10-11)
    }

    [Fact]
    public void Resolve_NullIsTheDefaults_EmptyIsNone_UnknownWordsGo()
    {
        // Settings, Tools, Skills, Memory, the lock, the officer, Files and Web switches and the path since 2026-10-05 (the Shell's too until 🐚 left, 2026-12-01)
        // (the user's pick; the last seven alone from 2026-10-03; the lock, the officer and the path from 2026-10-02; Settings, Tools, Skills, Sessions and the path from later on 2026-09-29, every
        // item before).
        Assert.Equal(["settings", "profile", "webui", "tools", "skills", "commands", "usage", "memory", "prompts", "ask", "cmdlist", "police", "isolation", "isolationnet", "files", "web", "advisors", "unc", "huggingface", "path"], ToolbarItems.Defaults);   // neon's defaults since 2026-12-13 (🙋 🔗 🤗 in, 🧮 💬 ⏳ out)   // isolationnet since 2026-12-09 (Item #13)   // the neon profile's since 2026-11-23 (the user's ask: 🪪 🧮 💬 🦉 in, 🙋 🖼️ out); 🌄 since 2026-10-10, ⏳ since 2026-10-13, 📣 since 2026-10-14, 📱 since 2026-10-17 (drawn after 🌐), 🪄 📊 🙋 since 2026-11-07
        Assert.Equal(ToolbarItems.Defaults, ToolbarItems.Names.Where(ToolbarItems.Resolve(null).Contains));
        Assert.Equal(ToolbarItems.Names, ToolbarItems.Names.Where(ToolbarItems.Resolve([.. ToolbarItems.Names]).Contains));
        Assert.Empty(ToolbarItems.Resolve([]));
        Assert.Equal(["tools", "usage", "path"], ToolbarItems.Names.Where(ToolbarItems.Resolve([" PATH ", "usage", "Tools", "nonsense"]).Contains));
    }

    [Fact]
    public void Toggle_HidesKeepingTheItems_ShowsThemAgain_TheDefaultsTheFirstTime()
    {
        // /toolbar (later on 2026-09-30, the user's ask), PerfBarMode.Toggle's shape.
        var hiddenDefaults = ToolbarItems.Toggle("", null, null)!.Value;
        Assert.Empty(hiddenDefaults.Items!);
        Assert.Null(hiddenDefaults.LastItems);                                                   // the defaults, kept as null
        Assert.Null(ToolbarItems.Toggle("", [], null)!.Value.Items);                             // shown again: the defaults
        var hidden = ToolbarItems.Toggle(" ", ["usage", "tools"], null)!.Value;
        Assert.Empty(hidden.Items!);
        Assert.Equal(["tools", "usage"], hidden.LastItems);                                      // strip order, as Save writes
        Assert.Equal(["tools", "usage"], ToolbarItems.Toggle("", hidden.Items, hidden.LastItems)!.Value.Items);
        Assert.Null(ToolbarItems.Toggle("", [], ["nonsense"])!.Value.Items);                     // a last list naming nothing: the defaults
        Assert.Equal(["usage"], ToolbarItems.Toggle("ON", ["usage"], ["tools"])!.Value.Items);  // already shown: as it is
        Assert.Empty(ToolbarItems.Toggle("off", [], ["tools"])!.Value.Items!);                   // already hidden: as it is
        Assert.Equal(["tools"], ToolbarItems.Toggle("off", [], ["tools"])!.Value.LastItems);
        Assert.Equal(["tools"], ToolbarItems.Toggle("on", [], ["tools"])!.Value.Items);
        Assert.Null(ToolbarItems.Toggle("sideways", null, null));

        Assert.Equal(["on", "off", "edit"], ToolbarItems.Words);   // edit since 2026-10-12
        Assert.Equal("show or hide the toolbar", ToolbarItems.HelpSummary);   // its forms are /help's third column since 2026-10-05
        Assert.Equal("(toolbar off)", ToolbarItems.Notice(false));
        Assert.Equal("(toolbar on)", ToolbarItems.Notice(true));
        Assert.Equal("/toolbar takes on, off or edit, or nothing to toggle.", ToolbarItems.UsageError);   // edit since 2026-10-12
    }

    [Fact]
    public void Save_TheDefaultsAreNull_ElseStripOrder_EveryItemAFullList()
    {
        Assert.Null(ToolbarItems.Save(new HashSet<string> { "path", "huggingface", "unc", "advisors", "web", "files", "isolationnet", "isolation", "police", "cmdlist", "ask", "prompts", "memory", "usage", "commands", "skills", "tools", "webui", "profile", "settings" }));   // neon's defaults since 2026-12-13; neon's since 2026-11-23; ask, usage and commands from 2026-11-07
        Assert.Equal(ToolbarItems.Names, ToolbarItems.Save(ToolbarItems.Names.ToHashSet()));
        Assert.Equal([], ToolbarItems.Save(new HashSet<string>()));
        Assert.Equal(["usage", "path"], ToolbarItems.Save(new HashSet<string> { "path", "usage" }));
    }

    /// <summary>
    /// ⭐ Links ("Saved links" until 2026-12-05; later on 2026-10-13, the user's ask and pick): after 📺 in the default order, beside 📺 wherever a saved order moved
    /// it, unchecked in a saved checklist and not among the defaults, double-clicked to <c>/browser links</c>.
    /// </summary>
    [Fact]
    public void TheSavedLinksItem_FollowsYouTube_OffByDefault()
    {
        var saved = ToolbarItems.Names.Where(n => n != ToolbarItems.BrowserLinks && n != ToolbarItems.YouTube).Prepend(ToolbarItems.YouTube).ToList();
        Assert.Equal([ToolbarItems.YouTube, ToolbarItems.BrowserLinks], ToolbarItems.Order(saved).Take(2));
        Assert.DoesNotContain(ToolbarItems.BrowserLinks, ToolbarItems.Defaults);
        Assert.Equal("⭐", ToolbarItems.Glyph(ToolbarItems.BrowserLinks));
        Assert.Equal("Links", ToolbarItems.Title(ToolbarItems.BrowserLinks));
        Assert.Equal("browserlinks", ToolbarItems.BrowserLinks);   // the saved id stays, so a profile with ⭐ on keeps it
        Assert.Equal("/browser links", ToolbarItems.Describe(ToolbarItems.BrowserLinks));
        Assert.Equal("/browser links", ChatScreen.ToolbarWord(ChatScreen.BrowserLinksToolGlyph));
    }

    /// <summary>
    /// 📥 Downloads (2026-12-08, the user's ask): after 🤗, off by default (a saved list without it keeps it off, and the order puts it after 🤗),
    /// the lower rule's own glyph, opening <c>/downloads</c>.
    /// </summary>
    [Fact]
    public void TheDownloadsItem_FollowsHuggingFace_OffByDefault_AndOpensDownloads()
    {
        Assert.Equal("downloads", ToolbarItems.Downloads);
        Assert.Equal(ToolbarItems.Names.ToList().IndexOf(ToolbarItems.HuggingFace) + 1, ToolbarItems.Names.ToList().IndexOf(ToolbarItems.Downloads));
        Assert.DoesNotContain(ToolbarItems.Downloads, ToolbarItems.Defaults);
        Assert.DoesNotContain(ToolbarItems.Downloads, ToolbarItems.Resolve(null));
        Assert.DoesNotContain(ToolbarItems.Downloads, ToolbarItems.Resolve([ToolbarItems.HuggingFace, ToolbarItems.Path]));
        var order = ToolbarItems.Order([.. ToolbarItems.Names.Where(n => n != ToolbarItems.Downloads)]).ToList();
        Assert.Equal(order.IndexOf(ToolbarItems.HuggingFace) + 1, order.IndexOf(ToolbarItems.Downloads));
        Assert.Equal("📥", ToolbarItems.Glyph(ToolbarItems.Downloads));
        Assert.Equal(BackgroundJobText.DownloadGlyph, ChatScreen.DownloadsToolGlyph);
        Assert.Equal("Downloads", ToolbarItems.Title(ToolbarItems.Downloads));
        Assert.Equal("/downloads", ToolbarItems.Describe(ToolbarItems.Downloads));
        Assert.Equal(ToolbarItems.Downloads, ChatScreen.ToolbarItemOf("📥"));
        Assert.Equal("/downloads", ChatScreen.ToolbarWord(ChatScreen.DownloadsToolGlyph));
    }

    /// <summary>
    /// 💖 Favorites (2026-11-29, the user's ask and pick): after ⚡ (🪟 until 2026-12-29) in the list, beside ⚡ wherever a saved order without it moved it,
    /// not among the defaults, double-clicked to <c>/favorites</c>, the glyph that heads the pane.
    /// </summary>
    [Fact]
    public void TheFavoritesItem_FollowsTheProcessItem_OffByDefault()
    {
        var saved = ToolbarItems.Names.Where(n => n != ToolbarItems.Favorites && n != ToolbarItems.Process).Prepend(ToolbarItems.Process).ToList();
        Assert.Equal([ToolbarItems.Process, ToolbarItems.Favorites], ToolbarItems.Order(saved).Take(2));
        Assert.DoesNotContain(ToolbarItems.Favorites, ToolbarItems.Defaults);
        Assert.Equal("💖", ToolbarItems.Glyph(ToolbarItems.Favorites));
        Assert.Equal(Favorites.FavoritesText.PaneGlyph, ToolbarItems.Glyph(ToolbarItems.Favorites));
        Assert.Equal("Favorites", ToolbarItems.Title(ToolbarItems.Favorites));
        Assert.Equal("/favorites", ToolbarItems.Describe(ToolbarItems.Favorites));
        Assert.Equal("/favorites", ChatScreen.ToolbarWord(ChatScreen.FavoritesToolGlyph));
    }

    /// <summary>
    /// On a terminal that draws a selector sequence one cell wide (Terminal.app, iTerm2's alternate screen) a row with ⚙️ 🛠️ 🛢️ 🖨️ takes a
    /// space more, so every row's title and command start in the same cell (2026-10-23, the user's iTerm2 screenshot: those four rows began a
    /// cell left of the rest).
    /// </summary>
    [Fact]
    public void Labels_LineUp_WhereASelectorSequenceIsOneCell()
    {
        bool was = TextCells.NarrowSelectorSequences;
        try
        {
            TextCells.NarrowSelectorSequences = true;
            Assert.Equal("[[x]] ⚙️   Settings                " + Theme.DimMarkup("/settings"), ToolbarItems.Label("settings", true));
            int cells = TextCells.Width(Spectre.Console.Markup.Remove(ToolbarItems.Label("memory", true)));
            foreach (string id in new[] { "settings", "tools", "sql", "print" })
            {
                Assert.Equal(cells - "/memory".Length + ToolbarItems.Describe(id).Length, TextCells.Width(Spectre.Console.Markup.Remove(ToolbarItems.Label(id, true))));
            }
        }
        finally
        {
            TextCells.NarrowSelectorSequences = was;
        }
    }

    [Fact]
    public void Value_AndLabels_ArePinned()
    {
        Assert.Equal("20 of 52", ToolbarItems.Value(null));   // of 52 since the Comfy viewers left (2026-12-29); 20 of 54 since 🧱 the isolation network (2026-12-09); of 52 until 📥 (2026-12-08); of 51 since the KV cache (2026-12-05);   // 🫧 a default since 2026-12-02;   // the defaults (19 of 50 until 🐚 went, 2026-12-01; of 49 until 💖, 2026-11-29; 17 until neon's became them, 2026-11-23; of 48 until 🎹, 2026-11-12; 14 until 🪄, 📊 and 🙋 became defaults, of 49 until 🎭 went, 2026-11-07; of 48 until 🪄, 2026-11-01; of 47 until 🦆, 2026-10-25; 13 until 📱, 2026-10-17; of 43 until 📡 🧩 📅 🏢, later still on 2026-10-15; of 42 until 🪵, 2026-10-15; of 41 since 📈 went, 2026-10-14; 📣 2026-10-14; ⏳ 2026-10-13, of 40 with it; 🌄 2026-10-10; 2026-10-05; 7 from 2026-10-03, 3 from 2026-10-02, of 13 until 2026-10-03; of 37 since 🙋, 2026-10-09; of 39 since Model name, 2026-10-12)
        Assert.Equal("all", ToolbarItems.Value([.. ToolbarItems.Names]));
        Assert.Equal("off", ToolbarItems.Value([]));
        Assert.Equal("2 of 52", ToolbarItems.Value(["usage", "path"]));   // of 52 until 📥 (2026-12-08); of 50 until the KV cache (2026-12-05); until 🐚 went (2026-12-01); of 49 until 💖 (2026-11-29); of 48 until 🎹 (2026-11-12); of 49 until 🎭 went (2026-11-07); of 48 until 🪄 (2026-11-01)
        Assert.Equal("[[x]] ⚙️  Settings                " + Theme.DimMarkup("/settings"), ToolbarItems.Label("settings", true));
        Assert.Equal("[[ ]] 📂  Working directory path  " + Theme.DimMarkup("/cwd browse"), ToolbarItems.Label("path", false));
        Assert.Equal("[[x]] 💾  Memory                  " + Theme.DimMarkup("/memory"), ToolbarItems.Label("memory", true));
        Assert.Equal("[[ ]] 🙋  Ask                     " + Theme.DimMarkup("/tools ask"), ToolbarItems.Label("ask", false));   // 2026-10-09, the user's ask
        Assert.Equal("[[x]] 🪪  Profile                 " + Theme.DimMarkup("/profile"), ToolbarItems.Label("profile", true));
        Assert.DoesNotContain("perf", ToolbarItems.Resolve(["perf", "files"]));   // 📈 Performance until it was retired (2026-10-14): a saved one is dropped
        Assert.DoesNotContain("perf", ToolbarItems.Order(["perf", "files"]));
        // 🎭 /sys until it was retired (2026-11-07, the user's ask: its tabs went to /usage): a saved one is dropped, in the checks, the order and the right side.
        Assert.Equal(["files"], ToolbarItems.Resolve(["sys", "files"]));
        Assert.Equal(ToolbarItems.Order(["settings", "divider:1", "tools"]), ToolbarItems.Order(["settings", "sys", "divider:1", "tools"]));
        Assert.DoesNotContain("sys", ToolbarItems.Order(["sys"]));
        Assert.DoesNotContain("sys", ToolbarItems.ResolveRight(["sys", "path"]));
        Assert.Equal("1 of 52", ToolbarItems.Value(["sys", "files"]));
        // 🐚 Shell until it left the strip (2026-12-01, the user's pick: the policy slot says off, ask and yolo): a saved one is dropped, in the checks and the order.
        Assert.Equal(["files"], ToolbarItems.Resolve(["shell", "files"]));
        Assert.DoesNotContain("shell", ToolbarItems.Order(["shell", "files"]));
        Assert.Equal("[[x]] 🔒  Shell policy            " + Theme.DimMarkup("/shell policy"), ToolbarItems.Label("cmdlist", true));   // "Shell › Allowed commands" and /tools shell allowed until 2026-12-01
        Assert.Equal("[[ ]] 👮  Shell police            " + Theme.DimMarkup("/shell police"), ToolbarItems.Label("police", false));   // the chip keeps its own name
        // The tool switches, the log and the viewers (2026-10-03, the user's names).
        Assert.Equal("[[x]] 📁  Files                   " + Theme.DimMarkup("/tools files"), ToolbarItems.Label("files", true));
        Assert.DoesNotContain("claude", ToolbarItems.Resolve(["claude", "files"]));   // ✴️ the Claude Code advisor until it was retired (2026-10-10): a saved one is dropped
        Assert.Equal("[[ ]] 🛢️  SQL                     " + Theme.DimMarkup("/tools sql"), ToolbarItems.Label("sql", false));   // 🪟 until 2026-10-04
        // Themes (2026-10-04, the user's ask).
        Assert.Equal("[[ ]] 🧮  Themes                  " + Theme.DimMarkup("/theme"), ToolbarItems.Label("themes", false));
        Assert.Equal("[[ ]] 🏠  Home                    " + Theme.DimMarkup("/tools ha"), ToolbarItems.Label("ha", false));   // "HA" until 2026-10-09 (the user's ask)
        Assert.Equal("[[ ]] 🎨  ComfyUI                 " + Theme.DimMarkup("/tools comfy"), ToolbarItems.Label("comfy", false));
        Assert.Equal("[[ ]] 📄  Log                     " + Theme.DimMarkup("/log"), ToolbarItems.Label("log", false));
        Assert.Equal("[[ ]] ⚡  Process                 " + Theme.DimMarkup("/process"), ToolbarItems.Label("process", false));   // 2026-10-05, the user's ask
        Assert.Equal("[[ ]] 📺  YouTube                 " + Theme.DimMarkup("/youtube list"), ToolbarItems.Label("youtube", false));   // the Camera live viewer's place until 2026-10-08
    }

    /// <summary>
    /// The two Comfy viewers left the toolbar on 2026-12-29 (the user's ask): a saved check and place of either is dropped, and every other item
    /// keeps its own. The neon profile's order as it was saved that day, both in it, is the default order now (the user's ask) and saves as null.
    /// </summary>
    [Fact]
    public void TheComfyViewers_AreDroppedFromASavedBar_AndNeonsOrderIsTheDefault()
    {
        string[] neon =
        [
            "settings", "tools", "usage", "divider:1", "prompts", "commands", "skills", "divider:2", "profile", "advisors", "ask", "divider:3", "web", "files", "unc", "divider:4",
            "memory", "webui", "huggingface", "divider:5", "cmdlist", "police", "isolation", "isolationnet", "divider:6", "favorites", "comfy", "image", "camera", "browserlinks", "youtube",
            "process", "log", "sessions", "queue", "mcp", "themes", "comfyview", "comfythumbs", "midi", "print", "ha", "docker", "obsidian", "network", "eventlog", "services", "tasks",
            "directory", "sql", "oracle", "mysql", "sqlite", "duckdb", "postgres", "shoppinglist", "downloads", "path", "kv", "model",
        ];

        Assert.Equal(52, ToolbarItems.Names.Length);
        Assert.Equal(["log", "themes"], ToolbarItems.Resolve(["log", "comfyview", "comfythumbs", "themes"]).Order(StringComparer.Ordinal));
        Assert.Equal(ToolbarItems.DefaultOrder, ToolbarItems.Order(neon));
        Assert.Null(ToolbarItems.SaveOrder(ToolbarItems.Order(neon)));
        Assert.Equal(["themes", "midi", "log"], ToolbarItems.Order(["themes", "comfyview", "midi", "comfythumbs", "log"]).Where(id => id is "themes" or "midi" or "log" or "comfyview" or "comfythumbs"));
        // An item of the last group, checked, draws after the shell switches and a divider.
        Assert.Equal(["⚙️", ScreenPane.DividerGlyph, "🔒", ScreenPane.DividerGlyph, "🎨"],
            ChatScreen.ToolbarPartsFor(ToolbarItems.Resolve(["settings", "cmdlist", "comfy"]), new Settings.AppSettingsData { ShellCommandPolicy = "ask" }, "", "", "").Left.Select(i => i.Text));
    }

    /// <summary>
    /// SETTINGS.md's Tool bar row names the default count of every item (2026-12-06, review #42: it said 51 after kv and 🤗 made 52), held to
    /// the code here.
    /// </summary>
    [Fact]
    public void SettingsMd_TheToolBarRow_CountsTheDefaultsOfEveryItem()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "NeonSidekick.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        string row = File.ReadAllLines(Path.Combine(dir.FullName, "docs", "SETTINGS.md")).Single(l => l.StartsWith("| Tool bar |", StringComparison.Ordinal));
        Assert.Contains($"({ToolbarItems.Defaults.Length} of {ToolbarItems.Names.Length})", row, StringComparison.Ordinal);
    }
}

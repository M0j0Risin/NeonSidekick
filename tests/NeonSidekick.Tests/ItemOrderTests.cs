using NeonSidekick.App;
using NeonSidekick.Perf;
using NeonSidekick.Settings;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// The toolbar's and the performance bar's order (2026-10-12, the user's ask: the home bar picker's move keys on their
/// checklists): <see cref="ItemOrder"/>, <see cref="ToolbarItems.Order"/> and <see cref="PerfBarItems.Order"/>, and the bars
/// drawing in it.
/// </summary>
public class ItemOrderTests
{
    private static readonly string[] Names = ["a", "b", "c", "d"];

    [Fact]
    public void Resolve_NullIsTheNames_ASavedOrderIsKept_UnknownsDropped_MissingOnesAfterTheirPredecessor()
    {
        Assert.Equal(Names, ItemOrder.Resolve(null, Names));
        Assert.Equal(["d", "c", "b", "a"], ItemOrder.Resolve(["d", "c", "b", "a"], Names));
        Assert.Equal(["c", "d", "a", "b"], ItemOrder.Resolve([" C ", "gone", null!, "a", "c"], Names));   // trimmed, any case; d after c, b after a
        Assert.Equal(["a", "b", "d", "c"], ItemOrder.Resolve(["d", "c"], Names));                         // a first (nothing before it), b after a
    }

    /// <summary>
    /// The two groups (2026-10-13, the user's ask: any item of the hint bar and the tool bar pinned left or right): a split keeps the
    /// order within each side; a step inside a group moves the item there, a step past the group's edge crosses into the other group
    /// (the index unchanged), Home/End stay within the item's own group.
    /// </summary>
    [Fact]
    public void MoveInGroups_MovesWithinAGroup_CrossesAtItsEdge_TopAndBottomStayInIt()
    {
        var sides = ItemOrder.Split(Names, new HashSet<string> { "b", "d" });
        Assert.Equal(["a", "c"], sides.Left);
        Assert.Equal(["b", "d"], sides.Right);
        Assert.Equal(["a", "c", "b", "d"], sides.All);
        Assert.True(sides.IsRight("d"));

        AssertSides(["c", "a"], ["b", "d"], 0, ItemOrder.MoveInGroups(sides, 1, -1));
        AssertSides(["a"], ["c", "b", "d"], 1, ItemOrder.MoveInGroups(sides, 1, 1));       // off the left's end: the right's first
        AssertSides(["a", "c", "b"], ["d"], 2, ItemOrder.MoveInGroups(sides, 2, -1));      // off the right's start: the left's last
        AssertSides(["a", "c"], ["d", "b"], 3, ItemOrder.MoveInGroups(sides, 2, 1));
        AssertSides(["a", "c"], ["b", "d"], 3, ItemOrder.MoveInGroups(sides, 3, 1));       // the right's last stays
        AssertSides(["a", "c"], ["b", "d"], 0, ItemOrder.MoveInGroups(sides, 0, -1));      // the left's first stays
        AssertSides(["a", "c"], ["d", "b"], 2, ItemOrder.MoveInGroups(sides, 3, HomeBarItems.Top));      // the top of its own group
        AssertSides(["c", "a"], ["b", "d"], 1, ItemOrder.MoveInGroups(sides, 0, HomeBarItems.Bottom));   // the bottom of its own group
        AssertSides(["a", "c"], ["b", "d"], 9, ItemOrder.MoveInGroups(sides, 9, 1));       // out of range: nothing
    }

    /// <summary>Shift+←/→ (2026-10-13): to the right group's start, to the left group's end — next to the gap; already there, nothing.</summary>
    [Fact]
    public void ToSide_PinsTheItemNextToTheGap()
    {
        var sides = ItemOrder.Split(Names, new HashSet<string> { "c" });
        AssertSides(["b", "d"], ["a", "c"], 2, ItemOrder.ToSide(sides, 0, toRight: true));
        AssertSides(["a", "b", "d", "c"], [], 3, ItemOrder.ToSide(sides, 3, toRight: false));
        AssertSides(["a", "b", "d"], ["c"], 0, ItemOrder.ToSide(sides, 0, toRight: false));   // already left
        AssertSides(["a", "b", "d"], ["c"], 3, ItemOrder.ToSide(sides, 3, toRight: true));    // already right
    }

    /// <summary>
    /// Three groups (later on 2026-10-13, the user's ask: the home bar pinned left, center or right): the split keeps the order within
    /// each, the left wins an id named twice; a step off a group's edge crosses into the next one, the center between the two.
    /// </summary>
    [Fact]
    public void ThreeGroups_SplitInOrder_AndAStepOffAnEdge_CrossesIntoTheNextGroup()
    {
        var sides = ItemOrder.SplitCentered(Names, new HashSet<string> { "a", "d" }, new HashSet<string> { "d", "c" });
        Assert.Equal(["a", "d"], sides.Left);
        Assert.Equal(["b"], sides.Center);
        Assert.Equal(["c"], sides.Right);
        Assert.Equal(["a", "d", "b", "c"], sides.All);
        Assert.True(sides.HasCenter);
        Assert.True(sides.IsCenter("b"));
        Assert.False(ItemOrder.Split(Names, new HashSet<string>()).HasCenter);

        AssertThree(["a"], ["d", "b"], ["c"], 1, ItemOrder.MoveInGroups(sides, 1, 1));        // off the left's end: the center's first
        AssertThree(["a", "d"], [], ["b", "c"], 2, ItemOrder.MoveInGroups(sides, 2, 1));      // off the center's end: the right's first
        AssertThree(["a", "d", "b"], [], ["c"], 2, ItemOrder.MoveInGroups(sides, 2, -1));     // off the center's start: the left's last
        AssertThree(["a", "d"], ["b", "c"], [], 3, ItemOrder.MoveInGroups(sides, 3, -1));     // off the right's start: the center's last
        AssertThree(["a", "d"], ["b"], ["c"], 3, ItemOrder.MoveInGroups(sides, 3, 1));        // the right's last stays

        // An empty center is still a group to cross: the left's last down lands there, and down again on the right.
        var empty = new ItemOrder.Sided(["a", "b"], ["c"], []);
        var (once, at) = ItemOrder.MoveInGroups(empty, 1, 1);
        AssertThree(["a"], ["b"], ["c"], 1, (once, at));
        AssertThree(["a"], [], ["b", "c"], 1, ItemOrder.MoveInGroups(once, at, 1));
        Assert.True(once.SameAs(new ItemOrder.Sided(["a"], ["c"], ["b"])));
        Assert.False(once.SameAs(empty));
    }

    /// <summary>Shift+←/→ with a center (later on 2026-10-13): one group a press, next to the gap; the outermost group that way stays.</summary>
    [Fact]
    public void ToSide_WithACenter_MovesOneGroupAPress()
    {
        var sides = new ItemOrder.Sided(["a"], ["d"], ["b", "c"]);
        AssertThree([], ["a", "b", "c"], ["d"], 0, ItemOrder.ToSide(sides, 0, toRight: true));    // left → the center's start
        AssertThree(["a"], ["b"], ["c", "d"], 2, ItemOrder.ToSide(sides, 2, toRight: true));     // center → the right's start
        AssertThree(["a", "b"], ["c"], ["d"], 1, ItemOrder.ToSide(sides, 1, toRight: false));    // center → the left's end
        AssertThree(["a"], ["b", "c", "d"], [], 3, ItemOrder.ToSide(sides, 3, toRight: false));  // right → the center's end
        AssertThree(["a"], ["b", "c"], ["d"], 3, ItemOrder.ToSide(sides, 3, toRight: true));     // already right
        AssertThree(["a"], ["b", "c"], ["d"], 0, ItemOrder.ToSide(sides, 0, toRight: false));    // already left

        var (added, landed) = ItemOrder.AddDivider(sides, -1);   // no item: the center's end
        AssertThree(["a"], ["b", "c", "divider:1"], ["d"], 3, (added, landed));
        (added, landed) = ItemOrder.AddDivider(sides, 1);
        AssertThree(["a"], ["b", "divider:1", "c"], ["d"], 2, (added, landed));
    }

    private static void AssertThree(string[] left, string[] center, string[] right, int index, (ItemOrder.Sided Groups, int Index) moved)
    {
        Assert.Equal(left, moved.Groups.Left);
        Assert.Equal(center, moved.Groups.Center);
        Assert.Equal(right, moved.Groups.Right);
        Assert.Equal(index, moved.Index);
    }

    [Fact]
    public void TheRightGroup_ResolvesAndSaves_NullForTheDefaults()
    {
        Assert.True(ItemOrder.ResolveRight(null, Names, ["d"]).SetEquals(["d"]));
        Assert.True(ItemOrder.ResolveRight([" B ", "gone", null!], Names, ["d"]).SetEquals(["b"]));
        Assert.Empty(ItemOrder.ResolveRight([], Names, ["d"]));
        Assert.Null(ItemOrder.SaveRight(["d"], Names, ["d"]));
        Assert.Equal(["b", "d"], ItemOrder.SaveRight(["d", "b"], Names, ["d"]));
        Assert.Equal([], ItemOrder.SaveRight([], Names, ["d"]));

        Assert.True(ToolbarItems.ResolveRight(null).SetEquals([ToolbarItems.Path, ToolbarItems.Kv, ToolbarItems.Model]));   // the row as it was, the KV cache with the name since 2026-12-05
        Assert.True(StatusBarItems.ResolveRight(null).SetEquals([StatusBarItems.Kv, StatusBarItems.Model, StatusBarItems.WorkingDirectory]));
    }

    private static void AssertSides(string[] left, string[] right, int index, (ItemOrder.Sided Groups, int Index) moved)
    {
        Assert.Equal(left, moved.Groups.Left);
        Assert.Equal(right, moved.Groups.Right);
        Assert.Equal(index, moved.Index);
    }

    private static void AssertMoved(string[] expected, int index, (List<string> Order, int Index) moved)
    {
        Assert.Equal(expected, moved.Order);
        Assert.Equal(index, moved.Index);
    }

    [Fact]
    public void Save_IsNull_ForTheNamesOwnOrder()
    {
        Assert.Null(ItemOrder.Save(["a", "b", "c", "d"], Names));
        Assert.Equal(["b", "a", "c", "d"], ItemOrder.Save(["b", "a", "c", "d"], Names));
        Assert.Null(ToolbarItems.SaveOrder(ToolbarItems.Order(null)));
        Assert.Null(PerfBarItems.SaveOrder(PerfBarItems.Order(null)));
    }

    /// <summary>
    /// Dividers (2026-10-13, the user's ask): their own ids, kept only where asked for; a new one takes the lowest free number; one is
    /// shown only between two drawn items; the tool bar's default order holds two (after Memory and after Shell).
    /// </summary>
    [Fact]
    public void Dividers_AreTheirOwnIds_KeptWhereAsked_ShownBetweenItemsAlone()
    {
        Assert.True(ItemOrder.IsDivider("divider:1"));
        Assert.True(ItemOrder.IsDivider("divider:12"));
        Assert.False(ItemOrder.IsDivider("divider:0"));
        Assert.False(ItemOrder.IsDivider("divider:"));
        Assert.False(ItemOrder.IsDivider("divider:x"));
        Assert.False(ItemOrder.IsDivider("Divider:1"));
        Assert.Equal("divider:2", ItemOrder.NextDivider(["divider:1", "divider:3", "a"]));
        Assert.Equal("divider:1", ItemOrder.NextDivider([]));
        Assert.Equal(["a", "divider:1", "b"], ItemOrder.Resolve(["a", " DIVIDER:1 ", "b", "divider:1"], ["a", "b"], keepDividers: true));
        Assert.Equal(["a", "b"], ItemOrder.Resolve(["a", "divider:1", "b"], ["a", "b"]));
        Assert.True(ItemOrder.ResolveRight(["b", "divider:2"], ["a", "b"], [], keepDividers: true).SetEquals(["b", "divider:2"]));
        Assert.Equal(["b", "divider:2"], ItemOrder.SaveRight(["divider:2", "b"], ["a", "b"], []));
        Assert.Null(ItemOrder.Save(["a", "divider:1", "b"], ["a", "b"], ["a", "divider:1", "b"]));

        // Shown only between two drawn items: none at an end, none doubled, none beside a hidden one's gap.
        Assert.Equal(["a", "divider:1", "c"], ItemOrder.ShownDividers(["divider:9", "a", "divider:1", "b", "divider:2", "c", "divider:3"], id => id != "b"));
        Assert.Equal(["a"], ItemOrder.ShownDividers(["a", "divider:1", "b"], id => id == "a"));

        var (added, at) = ItemOrder.AddDivider(new ItemOrder.Sided(["a", "b"], ["c"]), 2);
        Assert.Equal(["c", "divider:1"], added.Right);
        Assert.Equal(3, at);
        (added, at) = ItemOrder.AddDivider(new ItemOrder.Sided(["a", "b"], ["c"]), 0);
        Assert.Equal(["a", "divider:1", "b"], added.Left);
        Assert.Equal(1, at);

        // The neon profile's order since 2026-11-23 (the user's ask): fifteen groups, the dividers numbered from the left; three dividers
        // from 2026-10-13 until then, the first ahead of 📊 since 2026-11-07.
        Assert.Equal([ToolbarItems.Settings, ToolbarItems.Tools, ToolbarItems.Sessions, "divider:1", ToolbarItems.Profile, ToolbarItems.Themes, ToolbarItems.Usage, "divider:2"], ToolbarItems.DefaultOrder.Take(8));
        Assert.Equal([ToolbarItems.Advisors, "divider:3", ToolbarItems.Commands], ToolbarItems.DefaultOrder.SkipWhile(id => id != ToolbarItems.Advisors).Take(3));   // neon's two dividers here are one
        Assert.Equal([ToolbarItems.Police, ToolbarItems.Isolation, ToolbarItems.IsolationNetwork, "divider:6", ToolbarItems.Process], ToolbarItems.DefaultOrder.SkipWhile(id => id != ToolbarItems.Police).Take(5));   // its network after 🫧 (2026-12-09)   // 🫧 after the officer since 2026-12-02 (🐚 until 2026-12-01)
        Assert.Equal([ToolbarItems.Postgres, "divider:14", ToolbarItems.BrowserLinks, ToolbarItems.ShoppingList, ToolbarItems.HuggingFace, ToolbarItems.Downloads, ToolbarItems.Path, ToolbarItems.Kv, ToolbarItems.Model], ToolbarItems.DefaultOrder[^9..]);   // 📥 after 🤗 (2026-12-08); the KV cache before the name since 2026-12-05; 🤗 after 🛒 later that day
        Assert.Equal(ToolbarItems.Names.Length + 14, ToolbarItems.DefaultOrder.Length);
        Assert.Equal(ToolbarItems.Names.Order(StringComparer.Ordinal), ToolbarItems.DefaultOrder.Where(id => !ItemOrder.IsDivider(id)).Order(StringComparer.Ordinal));   // every item once
        Assert.Null(ToolbarItems.SaveOrder(ToolbarItems.DefaultOrder));
        Assert.Equal(ToolbarItems.Names, ToolbarItems.Order([.. ToolbarItems.Names]));   // a saved order without them stays without
    }

    /// <summary>The toolbar's order (2026-10-13): every item free, the path no longer held last; by default the path and the name are the right group.</summary>
    [Fact]
    public void TheToolbarsOrder_IsEveryItemFree_ThePathAndTheNameRightByDefault()
    {
        Assert.Equal(ToolbarItems.DefaultOrder, ToolbarItems.Order(null));   // with its dividers since 2026-10-13 (three later that day)
        var order = ToolbarItems.Order(["path", "shoppinglist", "settings"]);
        Assert.Equal(["path", "kv", "model", "shoppinglist"], order.Take(4));   // the KV cache after the path, its neighbour, and the model after it
        Assert.Equal(ToolbarItems.Names.Length, order.Count);
        var sides = ToolbarItems.Sides(null, null);
        Assert.Equal([ToolbarItems.Path, ToolbarItems.Kv, ToolbarItems.Model], sides.Right);
        Assert.Equal(ToolbarItems.DefaultOrder, sides.All);
        var moved = ToolbarItems.Sides(["model", "settings"], ["settings"]);
        Assert.Equal(["settings"], moved.Right);
        Assert.Equal(["model", "profile"], moved.Left.Take(2));
    }

    [Fact]
    public void TheToolbarStrip_DrawsInTheSavedOrder()
    {
        var items = ToolbarItems.Resolve(["settings", "tools", "skills"]);
        Assert.Equal(string.Join(ChatScreen.GlyphSeparator, ChatScreen.SettingsToolGlyph, ChatScreen.ToolsToolGlyph, ChatScreen.SkillsToolGlyph), ChatScreen.ToolbarStripFor(items, new AppSettingsData()).Strip);
        var (strip, _) =ChatScreen.ToolbarStripFor(items, new AppSettingsData { ToolbarOrder = ["skills", "settings"] });
        Assert.Equal(string.Join(ChatScreen.GlyphSeparator, ChatScreen.SkillsToolGlyph, ChatScreen.SettingsToolGlyph, ChatScreen.ToolsToolGlyph), strip);
        // The left group's glyphs, then the right's (2026-10-13).
        (strip, _) = ChatScreen.ToolbarStripFor(items, new AppSettingsData { ToolbarRight = ["settings"] });
        Assert.Equal(string.Join(ChatScreen.GlyphSeparator, ChatScreen.ToolsToolGlyph, ChatScreen.SkillsToolGlyph, ChatScreen.SettingsToolGlyph), strip);
    }

    [Fact]
    public void ThePerformanceBar_DrawsItsMeters_AndItsRowValue_InTheSavedOrder()
    {
        // A saved order is a full one (the checklist saves every meter); RAM first.
        List<string> saved = ["ram", "cpu", "gpu", "vram", "net", "netdown", "netup", "ctx", "toks", "ttft", "proc"];
        var items = new HashSet<string>(["cpu", "ram"], StringComparer.Ordinal);
        var reading = new PerfSnapshot(34, 50, null, null);
        string usual = PerfBar.Render(PerfBarStyle.Text, items, reading, 120)!.Text;
        string moved = PerfBar.Render(PerfBarStyle.Text, items, reading, 120, order: PerfBarItems.Order(saved))!.Text;
        Assert.True(usual.IndexOf("CPU", StringComparison.Ordinal) < usual.IndexOf("RAM", StringComparison.Ordinal));
        Assert.True(moved.IndexOf("RAM", StringComparison.Ordinal) < moved.IndexOf("CPU", StringComparison.Ordinal));

        Assert.Equal(saved, PerfBarItems.Order(saved));
        // A profile saved before CTX (2026-11-21): it lands after NET↑, its neighbour, the rest kept.
        Assert.Equal(saved, PerfBarItems.Order(["ram", "cpu", "gpu", "vram", "net", "netdown", "netup", "proc"]));
        // A profile saved with CTX but before TOKS (2026-12-05): it lands after CTX.
        Assert.Equal(saved, PerfBarItems.Order(["ram", "cpu", "gpu", "vram", "net", "netdown", "netup", "ctx", "proc"]));
        // A profile saved with TOKS but before TTFT (2026-12-06): it lands after TOKS.
        Assert.Equal(saved, PerfBarItems.Order(["ram", "cpu", "gpu", "vram", "net", "netdown", "netup", "ctx", "toks", "proc"]));
        Assert.Equal("RAM, CPU · text", PerfBarItems.Value(["cpu", "ram"], "text", saved));
        Assert.Equal("CPU, RAM · text", PerfBarItems.Value(["cpu", "ram"], "text"));
    }

    [Fact]
    public void ACopy_KeepsBothOrders_ApartFromTheSource()
    {
        var source = new AppSettingsData { ToolbarOrder = ["log"], PerformanceBarOrder = ["ram"], ToolbarRight = ["log"], StatusBarRight = ["usage"], HomeBarLeft = ["area:den"], HomeBarRight = ["shopping:list"], PerformanceBarLeft = ["cpu"], PerformanceBarRight = ["proc"] };
        var copy = AppSettings.Copy(source);
        Assert.Equal(["cpu"], copy.PerformanceBarLeft);
        Assert.Equal(["proc"], copy.PerformanceBarRight);
        Assert.NotSame(source.PerformanceBarLeft, copy.PerformanceBarLeft);
        Assert.NotSame(source.PerformanceBarRight, copy.PerformanceBarRight);
        Assert.Equal(["area:den"], copy.HomeBarLeft);
        Assert.Equal(["shopping:list"], copy.HomeBarRight);
        Assert.NotSame(source.HomeBarLeft, copy.HomeBarLeft);
        Assert.NotSame(source.HomeBarRight, copy.HomeBarRight);
        Assert.Equal(["log"], copy.ToolbarOrder);
        Assert.Equal(["log"], copy.ToolbarRight);
        Assert.Equal(["usage"], copy.StatusBarRight);
        Assert.NotSame(source.ToolbarRight, copy.ToolbarRight);
        Assert.NotSame(source.StatusBarRight, copy.StatusBarRight);
        Assert.Equal(["ram"], copy.PerformanceBarOrder);
        Assert.NotSame(source.ToolbarOrder, copy.ToolbarOrder);
        Assert.NotSame(source.PerformanceBarOrder, copy.PerformanceBarOrder);
    }

    /// <summary>
    /// Toolbar order (2026-10-12, the user's ask): the bars under the lower rule, null their default order; a saved order
    /// mended as the others are; the row's value; the pane's <see cref="PaneBar"/>s; a copy keeps it apart. Since 2026-10-14 the
    /// hint bar is the Hints bar and the Status bar: a saved order that named <c>hint</c> gets both at its top (no migration).
    /// </summary>
    [Fact]
    public void TheBarsOrder_IsTheFiveBars_DefaultForNull_TheRowNamesThem()
    {
        Assert.Equal(["hints", "status", "toolbar", "perf", "home"], PaneBars.Order(null));
        Assert.Equal(["hints", "perf", "home", "status", "toolbar"], PaneBars.Order([" PERF ", "spark", "status"]));   // hints first, toolbar after status, home after perf
        Assert.Equal(["hints", "status", "toolbar", "perf", "home"], PaneBars.Order(["toolbar", "perf", "hint", "home"]));   // the old word dropped: both at the top
        Assert.Equal(["hints", "status", "perf", "toolbar", "home"], PaneBars.Order(["perf", "toolbar", "hint", "home"]));
        Assert.Null(PaneBars.SaveOrder(PaneBars.Order(null)));
        Assert.Equal(PaneBars.DefaultValue, PaneBars.Value(null));
        Assert.Equal(PaneBars.DefaultValue, PaneBars.Value(["status", "toolbar"]));
        Assert.Equal("Hints bar, Tool bar, Performance bar, Status bar, Home bar", PaneBars.Value(["toolbar", "perf", "status", "home"]));
        Assert.Equal([PaneBar.Hints, PaneBar.Toolbar, PaneBar.Perf, PaneBar.Status, PaneBar.Home], PaneBars.Bars(["toolbar", "perf", "status", "home"]));
        Assert.Equal(ScreenPane.DefaultBarOrder, PaneBars.Bars(null));

        Assert.True(PaneBars.Shown(PaneBars.Status, new AppSettingsData()));
        Assert.True(PaneBars.Shown(PaneBars.Hints, new AppSettingsData()));
        Assert.True(PaneBars.Shown(PaneBars.Hints, new AppSettingsData { HintsBar = HintsBarMode.Always }));
        Assert.False(PaneBars.Shown(PaneBars.Hints, new AppSettingsData { HintsBar = HintsBarMode.Off }));
        Assert.False(PaneBars.Shown(PaneBars.Home, new AppSettingsData()));
        Assert.False(PaneBars.Shown(PaneBars.Perf, new AppSettingsData { PerformanceBarItems = [] }));
        Assert.True(PaneBars.Shown(PaneBars.Perf, new AppSettingsData()));   // the default four

        var source = new AppSettingsData { BarOrder = ["home"] };
        var copy = AppSettings.Copy(source);
        Assert.Equal(["home"], copy.BarOrder);
        Assert.NotSame(source.BarOrder, copy.BarOrder);
    }

    /// <summary>The ids a Mac's Tool bar checklist hides in these cases (2026-10-22): the capital ones.</summary>
    private static bool Shown(string id) => id.ToLowerInvariant() == id;

    /// <summary>
    /// <see cref="ItemOrder.Reinsert"/> (2026-10-22, the user's ask: a Mac's Tool bar checklist hides 🧩 and 📅): an edit of the shown ids gets the
    /// hidden ones back on the group they were in, right after the id they followed (first in the group with none), and an unedited view
    /// is the order it came from, so a default saves as one.
    /// </summary>
    [Fact]
    public void Reinsert_PutsTheHiddenIdsBack_AfterTheIdTheyFollowed_OnTheirSide()
    {
        var before = new ItemOrder.Sided(["H", "a", "K", "b", "c"], ["x", "R"]);
        Assert.Equal(new ItemOrder.Sided(["a", "b", "c"], ["x"]).All, ItemOrder.Only(before, Shown).All);

        Assert.True(ItemOrder.Reinsert(before, ItemOrder.Only(before, Shown), Shown).SameAs(before));   // unedited: as it was

        var moved = ItemOrder.Reinsert(before, new ItemOrder.Sided(["b", "a", "c"], ["x"]), Shown);   // a swapped past b
        Assert.Equal(["H", "b", "a", "K", "c"], moved.Left);   // K still after a, H still first
        Assert.Equal(["x", "R"], moved.Right);

        var sided = ItemOrder.Reinsert(before, new ItemOrder.Sided(["a", "b", "c", "x"], []), Shown);   // x pinned left: R stays right
        Assert.Equal(["H", "a", "K", "b", "c", "x"], sided.Left);
        Assert.Equal(["R"], sided.Right);

        var centered = new ItemOrder.Sided(["a"], ["b"], ["H", "c"]);
        Assert.True(ItemOrder.Reinsert(centered, ItemOrder.Only(centered, Shown), Shown).SameAs(centered));   // three groups too
    }

    /// <summary>The Tool bar's default order through a Mac's checklist and back saves as the default (2026-10-22): null, as before.</summary>
    [Fact]
    public void Reinsert_TheToolbarsDefault_WithTheMacsHiddenItems_SavesAsTheDefault()
    {
        bool mac(string id) => ItemOrder.IsDivider(id) || ToolbarItems.IsHere(id, windows: false);
        var sides = ToolbarItems.Sides(null, null);
        var back = ItemOrder.Reinsert(sides, ItemOrder.Only(sides, mac), mac);

        Assert.DoesNotContain(ToolbarItems.Services, ItemOrder.Only(sides, mac).All);
        Assert.Null(ToolbarItems.SaveOrder(back.All));
        Assert.Null(ToolbarItems.SaveRight(back.Right));
    }
}

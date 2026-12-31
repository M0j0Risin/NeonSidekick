using System.Text.RegularExpressions;
using NeonSidekick.App;
using NeonSidekick.Emojis;
using NeonSidekick.HomeAssistant;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// The home bar's picker (2026-10-12, <c>/settings › Client › Chat › Show home bar</c>; Client › Toolbars › Home bar since 2026-11-21): its tabs, adding from Rooms and Lights,
/// the bar's order changed with the move keys and Delete, and the notice without Home Assistant.
/// </summary>
public partial class SettingsMenuTests
{
    private static HaCatalog HomeCatalog() => new(
        [new HaFloor("ground", "Ground", 0)],
        [new HaAreaEntry("den", "Den", "ground")],
        [],
        [
            new HaRegistryEntity("light.den_lamp", null, "den", null, false, false, null, []),
            new HaRegistryEntity("switch.kettle", null, null, null, false, false, null, []),
        ],
        [],
        [
            new HaEntity("light.den_lamp", "Den Lamp", "on", null, default, null),
            new HaEntity("switch.kettle", "Kettle", "off", null, default, null),
        ]);

    /// <summary>
    /// One long name (2026-11-24, review #64): the bar tab's heads, the rooms' and a domain tab's names pad to at most the room pane's cap; the bar
    /// cuts a longer head, as the bar does, and the checklists print a longer name whole.
    /// </summary>
    [Fact]
    public void ThePickersTabs_PadToTheCap_NeverToOneLongName()
    {
        string longName = new('x', 60);
        var catalog = new HaCatalog(
            [new HaFloor("ground", "Ground", 0)],
            [new HaAreaEntry("den", "Den", "ground"), new HaAreaEntry("long", longName, "ground")],
            [],
            [
                new HaRegistryEntity("light.den_lamp", null, "den", null, false, false, null, []),
                new HaRegistryEntity("light.long", null, "den", null, false, false, null, []),
            ],
            [],
            [
                new HaEntity("light.den_lamp", "Den Lamp", "on", null, default, null),
                new HaEntity("light.long", longName, "off", null, default, null),
            ]);
        var sides = ItemOrder.Split(["entity:light.den_lamp", "entity:light.long"], new HashSet<string>());

        var tabs = SettingsMenu.HomePickerTabs(catalog, sides, "", null, null);

        static int Gap(IEnumerable<string> rows, string after) =>
            rows.Select(Spectre.Console.Markup.Remove).Select(r => Regex.Match(r, Regex.Escape(after) + "( +)")).First(m => m.Success).Groups[1].Length;
        var bar = tabs.Single(t => t.Tab.Title == HomeBarText.BarTab).Tab.Rows;
        Assert.InRange(Gap(bar, "Den Lamp"), 1, HomeBarText.RoomHeadCap);
        Assert.Contains(bar.Select(Spectre.Console.Markup.Remove), r => r.Contains('…') && !r.Contains(longName, StringComparison.Ordinal));
        var rooms = tabs.Single(t => t.Tab.Title == HomeBarText.RoomsTab).Tab.Rows;
        Assert.InRange(Gap(rooms, "[ ] Den"), 1, HomeBarText.RoomHeadCap);
        var lights = tabs.Single(t => t.Tab.Title == HomeBarText.LightsTab).Tab.Rows;
        Assert.InRange(Gap(lights, "Den Lamp"), 1, HomeBarText.RoomHeadCap);
        Assert.Contains(lights.Select(Spectre.Console.Markup.Remove), r => r.Contains(longName, StringComparison.Ordinal));
    }

    [Fact]
    public void ShowHomeBar_IsTheToolbarsTabsRowAfterThePerformanceBar_OffByDefault()
    {
        var bars = SettingsMenu.TabFields[(int)SettingsTab.Layout].ToList();   // the Chat tab's until 2026-11-21
        Assert.Equal(bars.IndexOf(SettingsField.ShowPerformanceBar) + 1, bars.IndexOf(SettingsField.ShowHomeBar));
        Assert.Equal("Home bar", SettingsMenu.FieldName(SettingsField.ShowHomeBar));   // "Show home bar" until 2026-10-12, the user's name
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.ShowHomeBar, new AppSettingsData(), "C:\\p"));
        Assert.Equal("2 · den, kettle", SettingsMenu.FieldValue(SettingsField.ShowHomeBar, new AppSettingsData { HomeBarItems = ["area:den", "entity:switch.kettle"] }, "C:\\p"));
    }

    /// <summary>The picker's <c>bar:</c> button as a click at the end of the strip (2026-11-07): the column read off the drawn strip.</summary>
    private static int ShowBarColumn(string output, bool shown)
    {
        string button = SettingsMenu.ShowBarButton(shown);
        string row = output.Split('\n').Last(l => l.Contains(button, StringComparison.Ordinal));
        return TextCells.Width(row[..row.IndexOf(button, StringComparison.Ordinal)]) + 2;
    }

    /// <summary>
    /// The picker's <c>bar:</c> button (2026-11-07, the user's ask; click-only, the user's pick): a click hides the bar as <c>/homebar</c> does,
    /// the items kept in the last list, and a second shows them again; <c>h</c> on the bar's tab touches nothing. Since 2026-11-21 (the user's
    /// ask) the hidden bar's chips stay listed on its tab, not the empty bar's line.
    /// </summary>
    [Fact]
    public async Task ThePicker_TheBarButton_AClickHides_AndShowsAgain_AndHIsNoKeyForIt()
    {
        _console.Profile.Width = 240;
        _settings.Update(d =>
        {
            d.HomeAssistantUrl = "http://ha.test:8123";
            d.HomeAssistantToken = "secret";
            d.HomeBarItems = ["area:den", "entity:switch.kettle"];
        });
        var (menu, pane, input) = ClickablePaneMenu(cursorTop: 100);
        menu.HomeCatalog = _ => Task.FromResult<(HaCatalog?, string?)>((HomeCatalog(), null));
        input.Push(Keys.Char('h'), Keys.Escape);   // no key: nothing changes

        Assert.False(await menu.EditHomeBarAsync(own: true, CancellationToken.None));
        Assert.Equal(["area:den", "entity:switch.kettle"], _settings.Current.HomeBarItems);
        Assert.Contains(SettingsMenu.ShowBarButton(true), Output);

        int column = ShowBarColumn(Output, shown: true);
        input.PushClick(column, 100);              // hidden
        input.Push(Keys.Escape);
        Assert.True(await menu.EditHomeBarAsync(own: true, CancellationToken.None));
        Assert.Empty(_settings.Current.HomeBarItems!);
        Assert.Equal(["area:den", "entity:switch.kettle"], _settings.Current.HomeBarLastItems);
        Assert.Contains(SettingsMenu.ShowBarButton(false), Output);
        PaneMessage.AssertOnRule(Output, "Home bar: " + HomeBarText.NoItems, whole: false);
        string hiddenPage = Output[Output.LastIndexOf(SettingsMenu.ShowBarButton(false), StringComparison.Ordinal)..];
        Assert.Contains("Den", hiddenPage);
        Assert.Contains("Kettle", hiddenPage);
        Assert.DoesNotContain(HomeBarText.EmptyBar, hiddenPage);

        input.PushClick(ShowBarColumn(Output, shown: false), 100);   // shown again
        input.Push(Keys.Escape);
        Assert.True(await menu.EditHomeBarAsync(own: true, CancellationToken.None));
        Assert.Equal(["area:den", "entity:switch.kettle"], _settings.Current.HomeBarItems);
        pane.Dispose();
    }

    /// <summary>With nothing ever picked the button has nothing to show (2026-11-07): the notice, nothing saved.</summary>
    [Fact]
    public async Task ThePicker_TheBarButton_WithNothingEverPicked_SaysSo_AndSavesNothing()
    {
        _console.Profile.Width = 240;
        var (menu, pane, input) = ClickablePaneMenu(cursorTop: 100);
        input.Push(Keys.Escape);
        Assert.False(await menu.EditHomeBarAsync(own: true, CancellationToken.None));

        input.PushClick(ShowBarColumn(Output, shown: false), 100);
        input.Push(Keys.Escape);
        Assert.False(await menu.EditHomeBarAsync(own: true, CancellationToken.None));

        Assert.Equal("Nothing to show yet: pick items on the other tabs", HomeBarText.NothingToShow);   // no "rooms and devices" since 2026-11-08 (the review)
        PaneMessage.AssertOnRule(Output, HomeBarText.NothingToShow, whole: false);
        Assert.Null(_settings.Current.HomeBarItems);
        Assert.Null(_settings.Current.HomeBarLastItems);
        pane.Dispose();
    }

    /// <summary>
    /// The picker's <c>bar:</c> keeps the cursor on a tab other than On the bar (2026-11-08, the review: it went to the top on every tab):
    /// on Rooms, two rows down, a click on <c>bar:</c> and Enter toggle the third room, not the first. Since 2026-11-21 (the user's ask) that
    /// tick while hidden joins the kept items and the bar stays hidden.
    /// </summary>
    [Fact]
    public async Task ThePicker_TheBarButton_OnTheRoomsTab_KeepsTheCursorRow()
    {
        _console.Profile.Width = 240;
        _settings.Update(d =>
        {
            d.HomeAssistantUrl = "http://ha.test:8123";
            d.HomeAssistantToken = "secret";
            d.HomeBarItems = ["entity:switch.kettle"];
        });
        var catalog = new HaCatalog(
            [new HaFloor("ground", "Ground", 0)],
            [new HaAreaEntry("attic", "Attic", "ground"), new HaAreaEntry("den", "Den", "ground"), new HaAreaEntry("hall", "Hall", "ground")],
            [],
            [],
            [],
            []);
        var (menu, pane, input) = ClickablePaneMenu(cursorTop: 100);
        menu.HomeCatalog = _ => Task.FromResult<(HaCatalog?, string?)>((catalog, null));
        input.Push(Keys.Escape);
        Assert.False(await menu.EditHomeBarAsync(own: true, CancellationToken.None));
        int column = ShowBarColumn(Output, shown: true);

        input.Push(Keys.Right, Keys.Down, Keys.Down);   // Rooms, the third row
        input.PushClick(column, 100);                   // hidden, the cursor kept
        input.Push(Keys.Enter, Keys.Escape);            // the third room on
        Assert.True(await menu.EditHomeBarAsync(own: true, CancellationToken.None));

        Assert.Empty(_settings.Current.HomeBarItems!);
        Assert.Equal(["entity:switch.kettle", "area:hall"], _settings.Current.HomeBarLastItems);
        pane.Dispose();
    }

    /// <summary>
    /// Rules on the bar's pages (2026-11-24, the user's ask): a divider's page is the moves, a rule, the pins, a rule, Remove (no name or emoji
    /// group, so never two rules in a row); a bar with nothing pinned right ends on that heading, no bare rule before + Add divider.
    /// </summary>
    [Fact]
    public async Task ThePicker_ADividersPage_HasTwoRules_AndAnEmptyRightGroupTakesNoRule()
    {
        _settings.Update(d =>
        {
            d.HomeAssistantUrl = "http://ha.test:8123";
            d.HomeAssistantToken = "secret";
            d.HomeBarItems = ["divider:1", "entity:light.den_lamp"];
        });
        var (menu, pane) = PaneMenu();
        menu.HomeCatalog = _ => Task.FromResult<(HaCatalog?, string?)>((HomeCatalog(), null));
        Push(Keys.Enter, Keys.Escape, Keys.Escape);   // the divider's page, back, closed

        Assert.False(await menu.EditHomeBarAsync(own: true, CancellationToken.None));

        Assert.Matches(Regex.Escape(HomeBarText.MoveBottom + "\n") + " *─+ *\n  " + Regex.Escape(HomeBarText.PinLeftItem + "\n  " + HomeBarText.PinRightItem + "\n") + " *─+ *\n  " + Regex.Escape(HomeBarText.RemoveItem + "\n"), Output);
        Assert.Matches(Regex.Escape(SettingsMenu.PinnedRightHeading) + "[^\n]*\n  " + Regex.Escape(HomeBarText.AddDividerRow), Output);
        pane.Dispose();
    }

    /// <summary>With an item pinned right, a bare rule sets + Add divider apart from it (2026-11-24).</summary>
    [Fact]
    public async Task ThePicker_AnItemPinnedRight_TakesARuleBeforeAddDivider()
    {
        _settings.Update(d =>
        {
            d.HomeAssistantUrl = "http://ha.test:8123";
            d.HomeAssistantToken = "secret";
            d.HomeBarItems = ["entity:light.den_lamp"];
            d.HomeBarRight = ["entity:light.den_lamp"];
        });
        var (menu, pane) = PaneMenu();
        menu.HomeCatalog = _ => Task.FromResult<(HaCatalog?, string?)>((HomeCatalog(), null));
        Push(Keys.Escape);

        Assert.False(await menu.EditHomeBarAsync(own: true, CancellationToken.None));

        Assert.Matches("Den Lamp[^\n]*\n *─+ *\n  " + Regex.Escape(HomeBarText.AddDividerRow), Output);
        pane.Dispose();
    }

    /// <summary>
    /// Hidden, the bar's tab edits the kept items (2026-11-21, the user's ask): a Shift+↓ move, a Delete and + Add divider change them, the
    /// bar stays hidden, and <b>bar:</b> then shows exactly the edited list.
    /// </summary>
    [Fact]
    public async Task ThePicker_WhileHidden_TheMoveKeysDeleteAndADivider_EditTheKeptItems_AndBarShowsThem()
    {
        _console.Profile.Width = 240;
        _settings.Update(d =>
        {
            d.HomeAssistantUrl = "http://ha.test:8123";
            d.HomeAssistantToken = "secret";
            d.HomeBarItems = [];
            d.HomeBarLastItems = ["area:den", "entity:switch.kettle", "entity:light.den_lamp"];
        });
        var (menu, pane, input) = ClickablePaneMenu(cursorTop: 100);
        menu.HomeCatalog = _ => Task.FromResult<(HaCatalog?, string?)>((HomeCatalog(), null));
        var shiftDown = new ConsoleKeyInfo('\0', ConsoleKey.DownArrow, shift: true, alt: false, control: false);
        var delete = new ConsoleKeyInfo('\0', ConsoleKey.Delete, shift: false, alt: false, control: false);
        input.Push(
            shiftDown,              // den below the kettle
            delete,                 // and off; the cursor on the lamp
            Keys.Down, Keys.Enter,  // + Add divider, at the center's end
            Keys.Escape);

        Assert.True(await menu.EditHomeBarAsync(own: true, CancellationToken.None));

        Assert.Empty(_settings.Current.HomeBarItems!);
        Assert.Equal(["entity:switch.kettle", "entity:light.den_lamp", "divider:1"], _settings.Current.HomeBarLastItems);
        Assert.Contains(SettingsMenu.ShowBarButton(false), Output);

        input.PushClick(ShowBarColumn(Output, shown: false), 100);
        input.Push(Keys.Escape);
        Assert.True(await menu.EditHomeBarAsync(own: true, CancellationToken.None));
        Assert.Equal(["entity:switch.kettle", "entity:light.den_lamp", "divider:1"], _settings.Current.HomeBarItems);
        pane.Dispose();
    }

    /// <summary>
    /// Hidden, the other tabs mark the kept items (2026-11-21): Rooms ticks the kept room, and unticking it, the last one, leaves the empty
    /// bar's line; <b>bar:</b> then has nothing to show and saves nothing.
    /// </summary>
    [Fact]
    public async Task ThePicker_WhileHidden_RoomsMarksAKeptRoom_UntickingTheLast_LeavesNothingToShow()
    {
        _console.Profile.Width = 240;
        _settings.Update(d =>
        {
            d.HomeAssistantUrl = "http://ha.test:8123";
            d.HomeAssistantToken = "secret";
            d.HomeBarItems = [];
            d.HomeBarLastItems = ["area:den"];
        });
        var (menu, pane, input) = ClickablePaneMenu(cursorTop: 100);
        menu.HomeCatalog = _ => Task.FromResult<(HaCatalog?, string?)>((HomeCatalog(), null));
        input.Push(Keys.Right);
        input.Push(Keys.Char(' '), Keys.Left, Keys.Escape);   // Rooms: Den off; back to On the bar

        Assert.True(await menu.EditHomeBarAsync(own: true, CancellationToken.None));

        Assert.Contains("[x] Den", Output);
        Assert.Empty(_settings.Current.HomeBarItems!);
        Assert.Empty(_settings.Current.HomeBarLastItems!);
        Assert.Contains(HomeBarText.EmptyBar, Output[Output.LastIndexOf("[ ] Den", StringComparison.Ordinal)..]);

        input.PushClick(ShowBarColumn(Output, shown: false), 100);
        input.Push(Keys.Escape);
        Assert.False(await menu.EditHomeBarAsync(own: true, CancellationToken.None));
        PaneMessage.AssertOnRule(Output, HomeBarText.NothingToShow, whole: false);
        Assert.Empty(_settings.Current.HomeBarItems!);
        Assert.Empty(_settings.Current.HomeBarLastItems!);
        pane.Dispose();
    }

    /// <summary>
    /// Shown after a hide (the kept items then equal the shown ones), removing every chip empties the kept items too (2026-11-21): the empty
    /// bar's line, not a hidden list of the old chips, and the Web UI's Home tab shows none.
    /// </summary>
    [Fact]
    public async Task ThePicker_RemovingTheLastChipWhileShown_EmptiesTheKeptItemsToo()
    {
        _settings.Update(d =>
        {
            d.HomeAssistantUrl = "http://ha.test:8123";
            d.HomeAssistantToken = "secret";
            d.HomeBarItems = ["area:den"];
            d.HomeBarLastItems = ["area:den"];   // as a show leaves it
        });
        var (menu, pane) = PaneMenu();
        menu.HomeCatalog = _ => Task.FromResult<(HaCatalog?, string?)>((HomeCatalog(), null));
        Push(new ConsoleKeyInfo('\0', ConsoleKey.Delete, shift: false, alt: false, control: false), Keys.Escape);

        Assert.True(await menu.EditHomeBarAsync(own: true, CancellationToken.None));

        Assert.Empty(_settings.Current.HomeBarItems!);
        Assert.Empty(_settings.Current.HomeBarLastItems!);
        Assert.Contains(HomeBarText.EmptyBar, Output);
        Assert.Empty(NeonSidekick.WebUi.WebHomeView.Items(_settings.Current));
        pane.Dispose();
    }

    [Fact]
    public async Task ThePicker_AddsFromRoomsAndLights_ThenTheMoveKeysAndDeleteChangeTheBar()
    {
        _settings.Update(d => { d.HomeAssistantUrl = "http://ha.test:8123"; d.HomeAssistantToken = "secret"; });
        var (menu, pane) = PaneMenu();
        menu.HomeCatalog = _ => Task.FromResult<(HaCatalog?, string?)>((HomeCatalog(), null));
        var shiftUp = new ConsoleKeyInfo('\0', ConsoleKey.UpArrow, shift: true, alt: false, control: false);
        var delete = new ConsoleKeyInfo('\0', ConsoleKey.Delete, shift: false, alt: false, control: false);
        Push(
            Keys.Right, Keys.Char(' '),                // Rooms: Den on
            Keys.Right, Keys.Char(' '),                // Lights: Den Lamp on
            Keys.Left, Keys.Left, Keys.Down, shiftUp,  // On the bar: the lamp up a place
            delete,                                    // and off again
            Keys.Escape);

        Assert.True(await menu.EditHomeBarAsync(own: true, CancellationToken.None));

        Assert.Equal(["area:den"], _settings.Current.HomeBarItems);
        Assert.Contains(HomeBarText.BarTab, Output);
        Assert.Contains(HomeBarText.RoomsTab, Output);
        Assert.Contains(HomeBarText.LightsTab, Output);
        Assert.Contains("[x] Den", Output);
        Assert.Contains(" 1. 💡 Den Lamp", Output);   // after the move, numbered first
        Assert.Contains(MenuFilter.Closing(HomeBarText.BarHint), Output);
        Assert.False(pane.OverlayOpen);
        pane.Dispose();
    }

    /// <summary>The picker's hints say where Esc goes (2026-12-24, the review's #33): back to <c>/settings</c>, or closed from <c>/homebar edit</c>.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ThePickersHints_SayBackInSettings_AndCloseOnTheirOwn(bool own)
    {
        _console.Profile.Width = 200;
        _settings.Update(d => { d.HomeAssistantUrl = "http://ha.test:8123"; d.HomeAssistantToken = "secret"; });
        var (menu, pane) = PaneMenu();
        menu.HomeCatalog = _ => Task.FromResult<(HaCatalog?, string?)>((HomeCatalog(), null));
        Push(Keys.Right, Keys.Escape);

        await menu.EditHomeBarAsync(own, CancellationToken.None);

        string said = own ? "Esc = close" : "Esc = back", other = own ? "Esc = back" : "Esc = close";
        Assert.Contains("←/→ = tabs · " + said, Output);            // the bar's own tab
        Assert.Contains(MenuFilter.TypeKeys + " · " + said, Output);   // and one that filters
        Assert.DoesNotContain(other, Output);
        pane.Dispose();
    }

    /// <summary>
    /// Pinned left, center or right (later on 2026-10-13, the user's ask): the bar's tab shows the three groups under their headings;
    /// Shift+←/→ pin the item a group over, the Pin rows of Enter's page do it for a terminal that keeps the keys, and Delete takes an
    /// item off with its side.
    /// </summary>
    [Fact]
    public async Task ThePicker_PinsItemsLeftCenterOrRight_AndDeleteTakesTheSideToo()
    {
        _settings.Update(d =>
        {
            d.HomeAssistantUrl = "http://ha.test:8123";
            d.HomeAssistantToken = "secret";
            d.HomeBarItems = ["area:den", "entity:light.den_lamp", "entity:switch.kettle"];
        });
        var (menu, pane) = PaneMenu();
        menu.HomeCatalog = _ => Task.FromResult<(HaCatalog?, string?)>((HomeCatalog(), null));
        var shiftLeft = new ConsoleKeyInfo('\0', ConsoleKey.LeftArrow, shift: true, alt: false, control: false);
        var shiftRight = new ConsoleKeyInfo('\0', ConsoleKey.RightArrow, shift: true, alt: false, control: false);
        var delete = new ConsoleKeyInfo('\0', ConsoleKey.Delete, shift: false, alt: false, control: false);
        Push(
            shiftLeft,                                                               // the room left (the cursor opens on it, under the center's heading)
            Keys.Down, shiftRight,                                                   // the lamp right
            Keys.Enter, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter,      // its actions › Pin left: past the center to the left's end
            Keys.Escape);

        Assert.True(await menu.EditHomeBarAsync(own: true, CancellationToken.None));

        Assert.Equal(["area:den", "entity:light.den_lamp", "entity:switch.kettle"], _settings.Current.HomeBarItems);
        Assert.Equal(["area:den", "entity:light.den_lamp"], _settings.Current.HomeBarLeft);
        Assert.Null(_settings.Current.HomeBarRight);
        Assert.Contains(SettingsMenu.PinnedLeftHeading, Output);
        Assert.Contains(SettingsMenu.PinnedCenterHeading, Output);
        Assert.Contains(SettingsMenu.PinnedRightHeading, Output);
        Assert.Contains(SettingsMenu.EmptySideNote(right: false), Output);   // nothing on the left at first
        Assert.Contains(HomeBarText.PinCenterItem, Output);
        Assert.Contains(HomeBarText.PinLeftItem, Output);

        // Delete on the lamp (the left's last, the second row under its heading) takes it off, and its side with it.
        Push(Keys.Down, delete, Keys.Escape);
        Assert.True(await menu.EditHomeBarAsync(own: true, CancellationToken.None));
        Assert.Equal(["area:den", "entity:switch.kettle"], _settings.Current.HomeBarItems);
        Assert.Equal(["area:den"], _settings.Current.HomeBarLeft);
        pane.Dispose();
    }

    /// <summary>Shift+↓ off the center's last item makes it the right group's first (later on 2026-10-13), as on the sided checklists.</summary>
    [Fact]
    public async Task ThePicker_AStepOffTheCentersEnd_PinsTheItemRight()
    {
        _settings.Update(d =>
        {
            d.HomeAssistantUrl = "http://ha.test:8123";
            d.HomeAssistantToken = "secret";
            d.HomeBarItems = ["area:den", "entity:light.den_lamp"];
        });
        var (menu, pane) = PaneMenu();
        menu.HomeCatalog = _ => Task.FromResult<(HaCatalog?, string?)>((HomeCatalog(), null));
        var shiftDown = new ConsoleKeyInfo('\0', ConsoleKey.DownArrow, shift: true, alt: false, control: false);
        Push(Keys.Down, shiftDown, Keys.Escape);

        Assert.True(await menu.EditHomeBarAsync(own: true, CancellationToken.None));

        Assert.Equal(["entity:light.den_lamp"], _settings.Current.HomeBarRight);
        Assert.Null(_settings.Current.HomeBarLeft);
        Assert.Equal(["area:den", "entity:light.den_lamp"], _settings.Current.HomeBarItems);
        pane.Dispose();
    }

    [Fact]
    public async Task ThePicker_ListsZonesOnTheirOwnTab_AfterSecurity_AndAddsOne()
    {
        _settings.Update(d => { d.HomeAssistantUrl = "http://ha.test:8123"; d.HomeAssistantToken = "secret"; });
        var (menu, pane) = PaneMenu();
        var catalog = new HaCatalog([], [], [], [new HaRegistryEntity("zone.home", null, null, null, false, false, null, [])], [], [new HaEntity("zone.home", "Home", "1", null, default, null)]);
        menu.HomeCatalog = _ => Task.FromResult<(HaCatalog?, string?)>((catalog, null));
        var titles = SettingsMenu.HomeDomainTabs.Select(t => t.Title).ToList();
        Assert.Equal(titles.IndexOf(HomeBarText.SafetyTab) + 1, titles.IndexOf(HomeBarText.ZonesTab));
        Assert.DoesNotContain("zone", SettingsMenu.HomeHiddenDomains);

        // On the bar, Rooms, then the kinds up to Zones.
        Push([.. Enumerable.Repeat(Keys.Right, titles.IndexOf(HomeBarText.ZonesTab) + 2), Keys.Char(' '), Keys.Escape]);

        Assert.True(await menu.EditHomeBarAsync(own: true, CancellationToken.None));

        Assert.Equal(["entity:zone.home"], _settings.Current.HomeBarItems);
        Assert.Contains(HomeBarText.ZonesTab, Output);
        pane.Dispose();
    }

    /// <summary>Cameras on Security (2026-10-27, the ring-integration plan; hidden until then), never on Other; a disabled one (Ring's last recording) not at all.</summary>
    [Fact]
    public async Task ThePicker_ListsCamerasOnSecurity_NotOther_AndLeavesADisabledOneOut()
    {
        _settings.Update(d => { d.HomeAssistantUrl = "http://ha.test:8123"; d.HomeAssistantToken = "secret"; });
        var (menu, pane) = PaneMenu();
        var catalog = new HaCatalog([], [], [],
            [
                new HaRegistryEntity("camera.porch_live_view", null, null, null, false, false, null, []),
                new HaRegistryEntity("camera.porch_last_recording", null, null, null, true, false, null, []),
            ],
            [],
            [new HaEntity("camera.porch_live_view", "Porch Live view", "idle", null, default, null)]);
        menu.HomeCatalog = _ => Task.FromResult<(HaCatalog?, string?)>((catalog, null));
        var titles = SettingsMenu.HomeDomainTabs.Select(t => t.Title).ToList();
        Assert.Contains("camera", SettingsMenu.HomeDomainTabs.Single(t => t.Title == HomeBarText.SafetyTab).Domains);
        Assert.DoesNotContain("camera", SettingsMenu.HomeHiddenDomains);

        // On the bar, Rooms, then the kinds up to Security; Other's emptiness is read below.
        Push([.. Enumerable.Repeat(Keys.Right, titles.IndexOf(HomeBarText.SafetyTab) + 2), Keys.Char(' '), Keys.Escape]);

        Assert.True(await menu.EditHomeBarAsync(own: true, CancellationToken.None));

        Assert.Equal(["entity:camera.porch_live_view"], _settings.Current.HomeBarItems);
        Assert.Contains("Porch Live view", Output);
        Assert.DoesNotContain("last_recording", Output);
        Assert.DoesNotContain("Last recording", Output);
        pane.Dispose();
    }

    /// <summary>The bar's tab shows an item's own glyph, read from its state's attributes (2026-10-12: a TV was 🎵 there and 📺 on its chip).</summary>
    [Fact]
    public async Task ThePicker_ShowsAnItemsGlyphFromItsAttributes_AsItsChipDoes()
    {
        _settings.Update(d =>
        {
            d.HomeAssistantUrl = "http://ha.test:8123";
            d.HomeAssistantToken = "secret";
            d.HomeBarItems = ["entity:media_player.bravia"];
        });
        var (menu, pane) = PaneMenu();
        var attributes = System.Text.Json.JsonDocument.Parse("""{"device_class":"tv"}""").RootElement;
        var catalog = new HaCatalog([], [], [], [new HaRegistryEntity("media_player.bravia", null, null, null, false, false, null, [])], [], [new HaEntity("media_player.bravia", "BRAVIA", "on", null, attributes, null)]);
        menu.HomeCatalog = _ => Task.FromResult<(HaCatalog?, string?)>((catalog, null));
        Push(Keys.Escape);

        Assert.False(await menu.EditHomeBarAsync(own: true, CancellationToken.None));   // nothing changed

        Assert.Contains(" 1. " + HomeChips.TvGlyph + " BRAVIA", Output);
        pane.Dispose();
    }

    [Fact]
    public async Task ThePicker_RenamesAnItemOnTheBar_ShowsTheAlias_ABlankIsTheEmojiAlone_AndDefaultNameTakesItOff()
    {
        _settings.Update(d =>
        {
            d.HomeAssistantUrl = "http://ha.test:8123";
            d.HomeAssistantToken = "secret";
            d.HomeBarItems = ["entity:light.den_lamp"];
        });
        var (menu, pane) = PaneMenu();
        menu.HomeCatalog = _ => Task.FromResult<(HaCatalog?, string?)>((HomeCatalog(), null));
        Push(Keys.Enter, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter, Keys.Ctrl(ConsoleKey.A), Keys.Backspace);   // its actions › Rename
        _console.Input.PushText("Lamp");
        Push(Keys.Enter);
        Push(Keys.Right, Keys.Right, Keys.Left, Keys.Left);   // Lights shows it quoted; back on the bar
        Push(Keys.Enter, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter, Keys.Ctrl(ConsoleKey.A), Keys.Backspace, Keys.Enter);   // blank: the emoji alone
        Push(Keys.Enter, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // its actions › Default name
        Push(Keys.Escape);

        Assert.True(await menu.EditHomeBarAsync(own: true, CancellationToken.None));

        Assert.Contains(HomeBarText.RenameItem, Output);
        Assert.Contains(HomeBarText.RenameKeys, Output);
        Assert.Contains(" 1. 💡 Lamp  Den Lamp · Den", Output);
        Assert.Contains("\"Lamp\" · light.den_lamp", Output);
        Assert.Contains(" 1. 💡   " + HomeBarText.EmojiAlone + " · Den Lamp · Den", Output);   // later on 2026-10-12: a blank is the emoji alone
        // The labels padded to the widest shown (2026-11-24, the user's pick): "Rename on the bar…" here.
        Assert.Contains(HomeBarText.DefaultNameItem.PadRight(HomeBarText.RenameItem.Length) + "  Den Lamp", Output);
        Assert.Null(_settings.Current.HomeBarAliases);
        pane.Dispose();
    }

    [Fact]
    public async Task ThePicker_WithoutHomeAssistant_OpensOnTheBarAndShopping_AndTheCartHasNoRename()
    {
        // Until later on 2026-10-12 it only said where to set Home Assistant up; the 🛒 chip needs none (the user's call).
        _console.Profile.Width = 120;
        var (menu, pane) = PaneMenu();
        menu.HomeCatalog = _ => throw new InvalidOperationException("never read");
        Push(Keys.Right, Keys.Char(' '));           // Shopping: Space puts the cart on the bar
        Push(Keys.Left, Keys.Enter, Keys.Escape);    // its actions, then back
        Push(Keys.Escape);

        Assert.True(await menu.EditHomeBarAsync(own: true, CancellationToken.None));

        Assert.Equal([HomeBarItems.Shopping], _settings.Current.HomeBarItems);
        Assert.Contains(HomeBarText.ShoppingTab, Output);
        Assert.DoesNotContain(HomeBarText.RoomsTab, Output);
        Assert.Contains("[x] " + HomeChips.ShoppingGlyph + " " + HomeBarText.ShoppingName, Output);
        Assert.Contains(" 1. " + HomeChips.ShoppingGlyph + " " + HomeBarText.ShoppingName + "  " + HomeBarText.ShoppingWhere, Output);
        Assert.Contains(HomeBarText.EmojiItem, Output);
        Assert.DoesNotContain(HomeBarText.RenameItem, Output);   // no name to change
        pane.Dispose();
    }

    /// <summary>
    /// The monitors' tab (2026-10-23, the monitors plan): only with the screen's hook, before Shopping, its row's note the monitors connected;
    /// Space puts the 🖥️ on the bar, and its actions page offers the emoji and no rename.
    /// </summary>
    [Fact]
    public async Task ThePicker_TheMonitorsTab_PutsTheItemOnTheBar_AndItHasNoRename()
    {
        _console.Profile.Width = 160;
        var (menu, pane) = PaneMenu();
        menu.HomeCatalog = _ => throw new InvalidOperationException("never read");
        menu.HomeMonitors = _ => Task.FromResult<IReadOnlyList<string>>(["1 LG ULTRAWIDE", "2 XG27UQDMS"]);
        Push(Keys.Right, Keys.Char(' '));           // Monitors: Space puts the 🖥️ on the bar
        Push(Keys.Left, Keys.Enter, Keys.Escape);    // its actions, then back
        Push(Keys.Escape);

        Assert.True(await menu.EditHomeBarAsync(own: true, CancellationToken.None));

        Assert.Equal([HomeBarItems.Monitors], _settings.Current.HomeBarItems);
        string strip = Output.Split('\n').First(l => l.Contains(HomeBarText.MonitorsTab, StringComparison.Ordinal) && l.Contains(HomeBarText.ShoppingTab, StringComparison.Ordinal));
        Assert.True(strip.IndexOf(HomeBarText.MonitorsTab, StringComparison.Ordinal) < strip.IndexOf(HomeBarText.ShoppingTab, StringComparison.Ordinal), strip);
        Assert.Contains("[x] " + HomeChips.MonitorsGlyph + " " + HomeBarText.MonitorsName, Output);
        Assert.Contains("1 LG ULTRAWIDE, 2 XG27UQDMS", Output);
        Assert.Contains(" 1. " + HomeChips.MonitorsGlyph + " " + HomeBarText.MonitorsName + "  " + HomeBarText.MonitorsWhere, Output);
        Assert.Contains(HomeBarText.EmojiItem, Output);
        Assert.DoesNotContain(HomeBarText.RenameItem, Output);
        pane.Dispose();
    }

    /// <summary>Without the hook (no monitor system: a Mac, a test without one) there is no Monitors tab, and a saved 🖥️ is marked not on this PC.</summary>
    [Fact]
    public async Task ThePicker_WithoutAMonitorSystem_HasNoMonitorsTab_AndMarksASavedItem()
    {
        _console.Profile.Width = 160;
        _settings.Update(d => d.HomeBarItems = [HomeBarItems.Monitors]);
        var (menu, pane) = PaneMenu();
        menu.HomeCatalog = _ => throw new InvalidOperationException("never read");
        Push(Keys.Escape);

        await menu.EditHomeBarAsync(own: true, CancellationToken.None);

        Assert.DoesNotContain(" " + HomeBarText.MonitorsTab + " ", Output.Split('\n').First(l => l.Contains(HomeBarText.ShoppingTab, StringComparison.Ordinal)));
        Assert.Contains(HomeBarText.MonitorsNotHere, Output);
        pane.Dispose();
    }

    [Fact]
    public async Task ThePicker_WithHomeAssistant_PutsShoppingLast()
    {
        _console.Profile.Width = 200;
        _settings.Update(d =>
        {
            d.HomeAssistantUrl = "http://ha.test:8123";
            d.HomeAssistantToken = "secret";
        });
        var (menu, pane) = PaneMenu();
        menu.HomeCatalog = _ => Task.FromResult<(HaCatalog?, string?)>((HomeCatalog(), null));
        Push(Keys.Escape);

        await menu.EditHomeBarAsync(own: true, CancellationToken.None);

        string strip = Output.Split('\n').First(l => l.Contains(HomeBarText.RoomsTab, StringComparison.Ordinal));
        Assert.True(strip.IndexOf(HomeBarText.OtherTab, StringComparison.Ordinal) < strip.IndexOf(HomeBarText.ShoppingTab, StringComparison.Ordinal), strip);
        pane.Dispose();
    }

    /// <summary>
    /// Change emoji (later on 2026-10-12, the user's ask): the actions page opens the emoji grid for the item, a pick shows on the bar's
    /// tab with the own glyph dim beside it, Default emoji puts the own one back, and so does the grid's 🚫 (its band says so).
    /// </summary>
    [Fact]
    public async Task ThePicker_ChangesAnItemsEmoji_AndDefaultEmojiOrTheGridsNoneTakesItOff()
    {
        _console.Profile.Width = 160;
        _settings.Update(d =>
        {
            d.HomeAssistantUrl = "http://ha.test:8123";
            d.HomeAssistantToken = "secret";
            d.HomeBarItems = ["entity:light.den_lamp"];
        });
        var (menu, pane) = PaneMenu();
        menu.HomeCatalog = _ => Task.FromResult<(HaCatalog?, string?)>((HomeCatalog(), null));
        Push(Keys.Enter, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // its actions › Change emoji…
        _console.Input.PushText("fox");
        Push(Keys.Enter);                                                                     // 🦊, saved
        Push(Keys.Enter, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // its actions › Default emoji
        Push(Keys.Enter, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);
        _console.Input.PushText("fox");
        Push(Keys.Enter);                                                                     // 🦊 again
        Push(Keys.Enter, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);
        _console.Input.PushText("fox");
        Push(Keys.Left, Keys.Enter);                                                          // the grid's 🚫, before the first result
        Push(Keys.Escape);

        Assert.True(await menu.EditHomeBarAsync(own: true, CancellationToken.None));
        string afterPick = Output;

        Assert.Contains(HomeBarText.EmojiItem, afterPick);
        Assert.Contains(HomeBarText.DefaultEmojiItem, afterPick);
        Assert.Contains(" 1. 🦊 Den Lamp", afterPick);
        Assert.Contains(HomeBarText.DefaultGlyphNote(HomeChips.LightGlyph), afterPick);
        Assert.Contains(HomeBarText.DefaultGlyphFooter(HomeChips.LightGlyph).Split("  ", 2)[1], afterPick);   // the cursor on 🚫: its band
        Assert.DoesNotContain(EmojiText.PreviewLine("🦊", "neon"), afterPick);   // not the avatar's
        Assert.DoesNotContain("this profile's avatar", afterPick);
        Assert.Null(_settings.Current.HomeBarGlyphs);
        pane.Dispose();
    }

    [Fact]
    public async Task ThePicker_EscOnTheEmojiGrid_KeepsTheEmoji()
    {
        _settings.Update(d =>
        {
            d.HomeAssistantUrl = "http://ha.test:8123";
            d.HomeAssistantToken = "secret";
            d.HomeBarItems = ["entity:light.den_lamp"];
            d.HomeBarGlyphs = new() { ["entity:light.den_lamp"] = "🦊" };
        });
        var (menu, pane) = PaneMenu();
        menu.HomeCatalog = _ => Task.FromResult<(HaCatalog?, string?)>((HomeCatalog(), null));
        Push(Keys.Enter, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter, Keys.Escape, Keys.Escape);

        Assert.False(await menu.EditHomeBarAsync(own: true, CancellationToken.None));

        Assert.Equal("🦊", _settings.Current.HomeBarGlyphs?["entity:light.den_lamp"]);
        Assert.Contains(" 1. 🦊 Den Lamp", Output);
        pane.Dispose();
    }
}

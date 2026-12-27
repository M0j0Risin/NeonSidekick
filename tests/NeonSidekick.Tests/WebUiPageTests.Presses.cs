using System.Text.Json;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// The Home and Shopping pages keep still under a finger and say what was refused (2026-12-26, the last-10 review's Batch 8), in headless Edge: a
/// sheet, a tile and the video's remote keep their buttons over the reads; a press that leaves its row is no long-press; the quick reads end; one
/// question to the house at a time; a refusal is said in the sheet that covers the page; and a name typed on a line's sheet outlives its quantity's change.
/// </summary>
public sealed partial class WebUiPageTests
{
    private const string SheetAction = "document.querySelector('#sheet-body .sheet-actions button')";
    private const string DeskTile = "document.querySelector('.tile')";

    private async Task<HeadlessPage?> HomePageAsync(Home home)
    {
        _backend.Home = home;
        if (await SignedInAsync("/home") is not { } page)
        {
            return null;
        }

        await page.WaitAsync("document.querySelectorAll('.tile').length >= 2", "the tiles");
        await page.EvalAsync(HoldFetch);
        return page;
    }

    private static async Task OpenDeskAsync(HeadlessPage page)
    {
        await page.EvalAsync(DeskTile + ".querySelector('.more').click()");
        await page.WaitAsync(SheetAction + " !== null && document.activeElement.id === 'sheet-close'", "the desk's sheet");
    }

    /// <summary>A pointer's press on <paramref name="element"/> with nothing after it: the caller lifts it, or takes it off.</summary>
    private static Task PointerAsync(HeadlessPage page, string element, string type, int button = 0, bool ctrl = false) =>
        page.EvalAsync(element + ".dispatchEvent(new PointerEvent('" + type + "', { bubbles: " + (type == "pointerleave" ? "false" : "true") + ", button: " + button.ToString(System.Globalization.CultureInfo.InvariantCulture) + ", ctrlKey: " + (ctrl ? "true" : "false") + ", clientX: 5, clientY: 5 }))");

    [WindowsFact]
    public async Task Home_AnOpenSheet_KeepsItsButtons_OverTheSameRead_AndTheKeyboardOverANewOne()   // #54
    {
        var home = new Home { DeskEntity = "lock.den_door" };
        if (await HomePageAsync(home) is not { } page)
        {
            return;
        }

        await OpenDeskAsync(page);
        await page.EvalAsync("window.__button = " + SheetAction + "; window.__button.focus()");
        int reads = Volatile.Read(ref home.SheetReads);
        await WaitForAsync(() => Volatile.Read(ref home.SheetReads) >= reads + 2);
        Assert.True((await page.EvalAsync("window.__button.isConnected && document.activeElement === window.__button")).GetBoolean());

        home.DeskState = "on";
        await page.WaitAsync("document.getElementById('sheet-title').textContent === 'Desk · on'", "the new state");
        Assert.True((await page.EvalAsync("document.activeElement === " + SheetAction)).GetBoolean());

        // A question written over it, answered No: the sheet is drawn again, though it reads the same.
        await page.EvalAsync(SheetAction + ".click()");
        await page.WaitAsync("document.getElementById('sheet-title').textContent === 'Unlock Door?'", "the question");
        await page.EvalAsync("document.querySelector('#sheet-body .choices button').click()");
        await page.WaitAsync("document.getElementById('sheet-title').textContent === 'Desk · on' && " + SheetAction + " !== null", "the sheet again");
    }

    [WindowsFact]
    public async Task Home_ATileUnderAFinger_IsNotReplaced_AndItsTapCounts()   // #55
    {
        var home = new Home();
        if (await HomePageAsync(home) is not { } page)
        {
            return;
        }

        await page.EvalAsync("window.__tile = " + DeskTile);
        await PointerAsync(page, DeskTile, "pointerdown");
        home.DeskValue = "80%";
        await page.EvalAsync("poller.now()");
        int reads = Volatile.Read(ref home.Reads);
        await page.WaitAsync("home.tiles[0].value === '80%'", "the read");
        Assert.True((await page.EvalAsync("window.__tile.isConnected")).GetBoolean());
        await PointerAsync(page, "window.__tile", "pointerup");
        await page.EvalAsync("window.__tile.click()");
        await page.WaitAsync(DeskTile + ".querySelector('.value') !== null && " + DeskTile + ".querySelector('.value').textContent === '80%'", "drawn once it was lifted");
        await WaitForAsync(() => home.Taps.Contains("entity:light.desk") || home.Acts.Count > 0 || Volatile.Read(ref home.SheetReads) > 0);
        Assert.Equal(["entity:light.desk"], home.Taps);
        Assert.Equal(0, Volatile.Read(ref home.SheetReads));   // no long-press fired behind it
        Assert.True(reads > 0);
    }

    [WindowsFact]
    public async Task ACtrlClickWhoseLiftNeverComes_StopsNoDrawing()   // 2026-12-27, the last-10 review's #21: a Mac's context menu takes it
    {
        var home = new Home();
        if (await HomePageAsync(home) is not { } page)
        {
            return;
        }

        await PointerAsync(page, DeskTile, "pointerdown", ctrl: true);
        home.DeskValue = "80%";
        await page.EvalAsync("poller.now()");
        await page.WaitAsync(DeskTile + ".querySelector('.value') !== null && " + DeskTile + ".querySelector('.value').textContent === '80%'", "drawn");
        if (await ShoppingPageAsync() is null)
        {
            return;
        }

        await PointerAsync(page, "document.querySelector('.shop-item')", "pointerdown", ctrl: true);
        Assert.False((await page.EvalAsync("held()")).GetBoolean());
    }

    /// <summary>A sheet opened on a slow or failing link shows nothing of the one before, and says why it stays empty (2026-12-27, the last-10 review's #13).</summary>
    [WindowsFact]
    public async Task Home_ASheetNotReadYet_HoldsNoOtherDevicesButtons()
    {
        var home = new Home { DeskEntity = "lock.den_door" };
        if (await HomePageAsync(home) is not { } page)
        {
            return;
        }

        const string Stands = "document.getElementById('sheet-title').textContent + '|' + document.querySelectorAll('#sheet-body button').length";
        const string Note = "document.getElementById('sheet-note').textContent";
        await OpenDeskAsync(page);
        await page.EvalAsync("document.getElementById('sheet-close').click()");
        await page.WaitAsync("openSheet === null", "closed");
        await page.EvalAsync("window.__hold = '/api/home/sheet'; document.querySelectorAll('.tile')[1].querySelector('.more').click(); 0");
        await page.WaitAsync("openSheet !== null && window.__held.length === 1", "another's sheet");
        Assert.Equal("|0", await page.TextAsync(Stands));
        await page.EvalAsync("window.__held.shift().cut(); 0");
        await page.WaitAsync(Note + " === " + JsonSerializer.Serialize(WebUiText.HomeSheetNotRead), "the failure said", show: Note);
        await page.EvalAsync("window.__hold = null; for (const h of window.__held.splice(0)) h.go(); 0");
        await page.WaitAsync(SheetAction + " !== null && " + Note + " === ''", "read, and the sentence gone");

        // A question answered: its Yes is gone with it, not only once the next read lands; the keyboard is on ✕.
        await page.EvalAsync(SheetAction + ".click()");
        await page.WaitAsync("document.getElementById('sheet-title').textContent === 'Unlock Door?'", "the question");
        await page.EvalAsync("window.__hold = '/api/home/sheet'; document.querySelector('#sheet-body .choices button').click(); 0");
        Assert.Equal("|0 sheet-close", await page.TextAsync(Stands + " + ' ' + document.activeElement.id"));
        await page.EvalAsync("window.__hold = null; for (const h of window.__held.splice(0)) h.go(); 0");
        await page.WaitAsync(SheetAction + " !== null", "the sheet again");
    }

    [WindowsFact]
    public async Task Home_ASlowRead_OlderThanTheOneDrawn_IsDropped_AndTheTimerWaitsForIt()   // 2026-12-27, the last-10 review's #25
    {
        var home = new Home();
        if (await HomePageAsync(home) is not { } page)
        {
            return;
        }

        const string Title = "document.getElementById('sheet-title').textContent";
        await OpenDeskAsync(page);
        await page.EvalAsync("window.__hold = '/api/home/sheet'; 0");
        await page.WaitAsync("window.__held.length === 1", "the timer's read");
        await Task.Delay(2300);
        Assert.Equal(1, (await page.EvalAsync("window.__held.length")).GetInt32());   // two ticks went by it

        await page.EvalAsync("readSheet(openSheet.ref); window.__hold = null; 0");   // a tap's own read never waits
        home.DeskState = "on";
        await page.EvalAsync("clearInterval(openSheet.timer); window.__held[1].go(); 0");
        await page.WaitAsync(Title + " === 'Desk · on'", "the newer one");
        home.DeskState = "off";
        int reads = Volatile.Read(ref home.SheetReads);
        await page.EvalAsync("window.__held[0].go(); 0");
        await WaitForAsync(() => Volatile.Read(ref home.SheetReads) > reads);
        await Task.Delay(200);
        Assert.Equal("Desk · on", await page.TextAsync(Title));
    }

    [WindowsFact]
    public async Task Home_ARoomDrawnAgain_KeepsTheKeyboardOnItsControl()   // 2026-12-27, the last-10 review's #18
    {
        var home = new Home { Rooms = TestRooms() };
        if (await HomePageAsync(home) is not { } page)
        {
            return;
        }

        const string Controls = "[...document.querySelectorAll('.room-box[data-key=\"den\"] :is(summary, button)')]";
        await page.EvalAsync("document.getElementById('rooms').open = true");   // folded, nothing in it takes the keyboard
        int count = (await page.EvalAsync(Controls + ".length")).GetInt32();
        Assert.Equal(9, count);   // the fold, All lights, the lamp's two, the door's two, the thermostat's ›, the scene, the header's switch
        for (int i = 0; i < count; i++)
        {
            string at = Controls + "[" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]";
            await page.EvalAsync("window.__was = " + at + "; window.__was.focus()");
            home.Rooms = TestRooms(i % 2 == 0 ? "2 of 2 on" : "1 of 2 on");
            await page.EvalAsync("poller.now()");
            await page.WaitAsync("!window.__was.isConnected", "Den drawn again");
            Assert.True((await page.EvalAsync("document.activeElement === " + at)).GetBoolean(), at);
        }

        // A light that stands in its zone's box too: the keyboard stays in the box it is in.
        var rooms = TestRooms();
        home.Rooms = [.. rooms, rooms[0] with { Key = "zone", Name = "Zone" }];
        const string Zone = "document.querySelector('.room-box[data-key=\"zone\"]')";
        await page.WaitAsync(Zone + " !== null", "the zone");
        await page.EvalAsync(Zone + ".querySelector('details').open = true; window.__was = " + Zone + ".querySelector('.room-more'); window.__was.focus()");
        rooms = TestRooms("2 of 2 on");
        home.Rooms = [.. rooms, rooms[0] with { Key = "zone", Name = "Zone" }];
        await page.WaitAsync("!window.__was.isConnected", "both drawn again");
        Assert.True((await page.EvalAsync("document.activeElement === " + Zone + ".querySelector('.room-more')")).GetBoolean());
    }

    [WindowsFact]
    public async Task Shopping_ALineTicked_KeepsTheKeyboard()   // 2026-12-27, the last-10 review's #19
    {
        if (await ShoppingPageAsync() is not { } page)
        {
            return;
        }

        const string On = "document.activeElement.className + ' ' + (document.activeElement.closest('.shop-row') || document.body).querySelector('.name')?.textContent";
        await page.EvalAsync("window.__was = document.querySelectorAll('.shop-item')[1]; window.__was.focus()");
        _backend.List = _backend.List with { Groups = [new WebShopGroup("Unplaced", [ShopLine(7, "Milk", 2)])], Ticked = [ShopLine(8, "Eggs", ticked: true)] };
        await page.EvalAsync("poller.now()");
        await page.WaitAsync("!window.__was.isConnected", "drawn again");
        Assert.Equal("shop-item checked Eggs", await page.TextAsync(On));

        await page.EvalAsync("window.__was = document.querySelector('.shop-more'); window.__was.focus()");
        _backend.List = _backend.List with { Groups = [new WebShopGroup("Unplaced", [ShopLine(6, "Tea"), ShopLine(7, "Milk", 2)])] };
        await page.EvalAsync("poller.now()");
        await page.WaitAsync("!window.__was.isConnected", "another line above it");
        Assert.Equal("shop-more Milk ×2", await page.TextAsync(On));
    }

    [WindowsFact]
    public async Task Home_TheQuickReads_EndWithTheirSixSeconds_ThoughNothingChanges()   // #74
    {
        var home = new Home { DeskMark = "pending" };
        if (await HomePageAsync(home) is not { } page)
        {
            return;
        }

        await page.EvalAsync("quickUntil = Date.now() + 500; poller.every(300); poller.now()");
        await Task.Delay(1000);
        int reads = Volatile.Read(ref home.Reads);
        await Task.Delay(2400);
        Assert.InRange(Volatile.Read(ref home.Reads) - reads, 0, 3);   // every 1.5 s, not every 300 ms
    }

    [WindowsFact]
    public async Task Home_ASecondEnter_WhileTheHouseIsAsked_AsksNothing()   // #78
    {
        if (await HomePageAsync(new Home()) is not { } page)
        {
            return;
        }

        await page.EvalAsync("window.__hold = '/api/home/say'; askText.value = 'is the door locked?'; 0");
        await KeyAsync(page, "Enter", "askText");
        await KeyAsync(page, "Enter", "askText");
        Assert.Equal(1, (await page.EvalAsync("window.__held.length")).GetInt32());
        await page.EvalAsync("window.__hold = null; window.__held[0].go(); 0");
        await page.WaitAsync("askText.value === '' && !askSend.disabled", "answered");
    }

    [WindowsFact]
    public async Task WhatIsTyped_WhileAQuestionOrAnItemGoesOut_StaysInItsBox()   // #71, #82
    {
        if (await HomePageAsync(new Home()) is not { } page)
        {
            return;
        }

        async Task SendAsync(string box, string button, string path, string sent, string then, string left)
        {
            await SetInputAsync(page, box, sent);
            await page.EvalAsync("window.__hold = '" + path + "'; document.getElementById('" + button + "').click(); 0");
            await page.WaitAsync("window.__held.length === 1", "the post");
            await SetInputAsync(page, box, then);
            await page.EvalAsync("window.__hold = null; window.__held[0].go(); 0");
            await page.WaitAsync("document.getElementById('" + button + "').disabled === false && document.getElementById('" + box + "').value !== " + JsonSerializer.Serialize(then), "the sent part gone",
                show: "document.getElementById('" + box + "').value");
            Assert.Equal(left, await page.TextAsync("document.getElementById('" + box + "').value"));
        }

        await SendAsync("ask-text", "ask-send", "/api/home/say", "is the door locked?", "is the door locked? and the garage?", "and the garage?");
        if (await ShoppingPageAsync() is null)
        {
            return;
        }

        await page.EvalAsync(HoldFetch);
        await SendAsync("add-text", "add-go", "/api/shopping/add", "eggs", "eggs milk", "milk");

        // Another item that only starts as the one sent did (2026-12-27, the last-10 review's #20).
        await SetInputAsync(page, "add-text", "milk");
        await page.EvalAsync("window.__held.length = 0; window.__hold = '/api/shopping/add'; document.getElementById('add-go').click(); 0");
        await page.WaitAsync("window.__held.length === 1", "the post");
        await SetInputAsync(page, "add-text", "");
        await SetInputAsync(page, "add-text", "milkshake");
        await page.EvalAsync("window.__hold = null; window.__held[0].go(); 0");
        await page.WaitAsync("!adding", "answered");
        Assert.Equal("milkshake", await page.TextAsync("document.getElementById('add-text').value"));
    }

    [WindowsFact]
    public async Task Home_ARefusedAct_IsSaidInTheSheet_AndGoesWithIt()   // #79
    {
        const string Said = "Home Assistant refused it.";
        var home = new Home { ActReply = new WebReply(WebOutcome.Refused, Said) };
        if (await HomePageAsync(home) is not { } page)
        {
            return;
        }

        const string Note = "document.getElementById('sheet-note')";
        await OpenDeskAsync(page);
        await page.EvalAsync(SheetAction + ".click()");
        await page.WaitAsync(Note + " !== null && " + Note + ".textContent === " + JsonSerializer.Serialize(Said) + " && !" + Note + ".classList.contains('hidden')", "the refusal in the sheet");
        await page.EvalAsync("document.getElementById('sheet-close').click()");
        await page.WaitAsync("document.getElementById('sheet-back').classList.contains('hidden')", "closed");
        await OpenDeskAsync(page);
        Assert.True((await page.EvalAsync(Note + ".classList.contains('hidden')")).GetBoolean());
    }

    [WindowsFact]
    public async Task Home_TheVideosRemote_KeepsItsButtons_AndReadsTheVideoAtTheTap()   // #81
    {
        static WebHomeVideo Card(string state, double position, int? count = null) =>
            new(state, "Big Buck Bunny", "Blender", position, 635, 100, false, count is null ? null : 1, count, null);
        var home = new Home { VideoCard = Card("playing", 3) };
        if (await HomePageAsync(home) is not { } page)
        {
            return;
        }

        const string PlayPause = "[...document.querySelectorAll('#video .remote button')].find(b => b.textContent === '⏯')";
        await page.WaitAsync("!!" + PlayPause, "the remote");
        await page.EvalAsync("window.__button = " + PlayPause + "; window.__button.focus()");
        home.VideoCard = Card("paused", 40);
        await page.WaitAsync("document.querySelector('#video .video-clock').textContent.startsWith('0:40')", "the card read again");
        Assert.True((await page.EvalAsync("window.__button.isConnected && document.activeElement === window.__button")).GetBoolean());
        Assert.Equal("H2 video-title video-meta video-clock remote", await page.TextAsync("[...document.getElementById('video').children].map(e => e.className || e.tagName).join(' ')"));
        await page.EvalAsync("window.__button.click()");
        await WaitForAsync(() => home.Videos.Count == 1);
        Assert.Equal("play", home.Videos[0]);

        home.VideoCard = Card("playing", 41, count: 3);   // a playlist: ⏮ and ⏭ join them
        await page.WaitAsync("document.querySelectorAll('#video .remote button').length === 8 && document.querySelectorAll('#video .remote').length === 1", "the whole remote");
    }

    [WindowsFact]
    public async Task APressThatLeavesItsRow_OrTheMousesOtherButton_OpensNoSheet()   // #83
    {
        if (await HomePageAsync(new Home()) is not { } page)
        {
            return;
        }

        const string Shut = "document.getElementById('sheet-back').classList.contains('hidden')";
        async Task PressAsync(string row)
        {
            await PointerAsync(page, row, "pointerdown");
            await PointerAsync(page, row, "pointerleave");
            await Task.Delay(700);
            Assert.True((await page.EvalAsync(Shut)).GetBoolean());
            await PointerAsync(page, row, "pointerdown", button: 2);
            await PointerAsync(page, row, "pointerdown", ctrl: true);   // a Mac's other button (2026-12-27, the last-10 review's #21)
            await Task.Delay(700);
            Assert.True((await page.EvalAsync(Shut)).GetBoolean());
            await PointerAsync(page, row, "pointerdown");   // held where it is: still the long-press
            await page.WaitAsync("!" + Shut, "the sheet");
        }

        await PressAsync(DeskTile);
        if (await ShoppingPageAsync() is null)
        {
            return;
        }

        await PressAsync("document.querySelector('.shop-item')");
    }

    [WindowsFact]
    public async Task Shopping_ANameTypedOnALinesSheet_OutlivesItsQuantitysChange()   // #70
    {
        if (await ShoppingPageAsync() is not { } page)
        {
            return;
        }

        const string Name = "document.getElementById('rename-text').value";
        await OpenMilkAsync(page);
        await page.EvalAsync("document.getElementById('rename-text').focus()");
        await SetInputAsync(page, "rename-text", "Oat milk");
        await page.EvalAsync("document.getElementById('qty-more').focus()");
        _backend.List = _backend.List with { Groups = [new WebShopGroup("Unplaced", [ShopLine(7, "Milk", 5), ShopLine(8, "Eggs")])] };
        await page.WaitAsync("document.getElementById('qty').textContent === '5'", "the PC's quantity");
        Assert.Equal("Oat milk", await page.TextAsync(Name));

        // Another line's sheet, or this one's opened again, starts from the list's name; and one not typed in follows the list.
        await page.EvalAsync("document.getElementById('sheet-close').click()");
        await page.WaitAsync("document.getElementById('sheet-back').classList.contains('hidden')", "closed");
        await OpenMilkAsync(page);
        Assert.Equal("Milk", await page.TextAsync(Name));
        _backend.List = _backend.List with { Groups = [new WebShopGroup("Unplaced", [ShopLine(7, "Whole milk", 5), ShopLine(8, "Eggs")])] };
        await page.WaitAsync(Name + " === 'Whole milk'", "renamed at the PC");
    }

    [WindowsFact]
    public async Task Shopping_PastItemsThatCantBeRead_AreSaidSo_AndARefusedOneIsPutBack()   // #72
    {
        _backend.BoughtList = null;
        if (await ShoppingPageAsync() is not { } page)
        {
            return;
        }

        const string Note = "document.getElementById('sheet-note').textContent";
        const string Names = "[...document.querySelectorAll('#past-list .shop-past-add')].map(b => b.textContent).join('|')";
        await page.EvalAsync("document.getElementById('past').click()");
        await page.WaitAsync(Note + " === " + JsonSerializer.Serialize(WebUiText.PastNotRead), "the failure said");
        await page.EvalAsync("document.getElementById('sheet-close').click()");
        await page.WaitAsync("document.getElementById('sheet-back').classList.contains('hidden')", "closed");

        _backend.BoughtList = new WebBought([new WebBoughtItem(4, "Bread", "Bread", 1), new WebBoughtItem(5, "Tea", "Tea", 1)], "2 past items");
        await page.EvalAsync("document.getElementById('past').click()");
        await page.WaitAsync("document.querySelectorAll('#past-list .shop-past-row').length === 2 && " + Note + " === ''", "the past items");
        string names = await page.TextAsync(Names);
        _backend.ShopReply = new WebReply(WebOutcome.Refused, "The list is full.");
        _backend.BoughtList = null;   // and the read after it fails
        await page.EvalAsync("document.querySelector('.shop-past-add').click()");
        await page.WaitAsync(Note + " === 'The list is full.' && document.querySelectorAll('#past-list .shop-past-row').length === 2", "its row back");
        Assert.Equal(names, await page.TextAsync(Names));
    }
}

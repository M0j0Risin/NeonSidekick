using NeonSidekick.Tests.Fakes;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// Shopping and Home under a finger and at a keyboard (2026-12-28, the last-10 review's Batch E), in headless Edge: a read left out during a press comes
/// as it ends; a long-press swallows no key's press after it; the store picker follows the list; the past items' sheet opens without the last visit's
/// filter and keeps the keyboard; a hidden page asks nothing of an open sheet; and two quick taps on ⏯ or 🔇 do two different things.
/// </summary>
public sealed partial class WebUiPageTests
{
    private const string ShopRow = "document.querySelector('.shop-item')";
    private const string ShopRows = "document.querySelectorAll('.shop-row').length";

    /// <summary>The click a real press ends in, which carries its count, as a key's and a script's don't.</summary>
    private static Task MouseClickAsync(HeadlessPage page, string element) =>
        page.EvalAsync(element + ".dispatchEvent(new MouseEvent('click', { bubbles: true, detail: 1 }))");

    [WindowsFact]
    public async Task Shopping_AReadLeftOutDuringAPress_ComesAsItEnds()   // #64
    {
        if (await ShoppingPageAsync() is not { } page)
        {
            return;
        }

        await PointerAsync(page, ShopRow, "pointerdown");
        _backend.List = _backend.List with { Groups = [new WebShopGroup("Unplaced", [ShopLine(8, "Eggs")])] };
        await page.EvalAsync("poller.now()");   // the timer starts over too: the next read by itself is 5 s off
        await Task.Delay(300);
        Assert.Equal(2, (await page.EvalAsync(ShopRows)).GetInt32());
        await PointerAsync(page, ShopRow, "pointerup");
        await page.WaitAsync(ShopRows + " === 1", "the list as the finger lifts", 2);
    }

    [WindowsFact]
    public async Task ALongPress_WhoseClickNeverCame_SwallowsNoKeysPress()   // #29
    {
        if (await ShoppingPageAsync() is not { } page)
        {
            return;
        }

        await PointerAsync(page, ShopRow, "pointerdown");
        await page.WaitAsync(Sheet, "the line's sheet");
        await MouseClickAsync(page, ShopRow);   // the press's own click: no tick
        await PointerAsync(page, ShopRow, "pointerdown");
        await Task.Delay(700);
        await page.EvalAsync(ShopRow + ".click()");   // a key's, with the sheet still open
        await UntilAsync(() => !_backend.Checks.IsEmpty, "ticked by the key");
        Assert.Single(_backend.Checks);

        await PointerAsync(page, ShopRow, "pointerdown");
        await Task.Delay(700);
        await page.EvalAsync("document.getElementById('sheet-close').click()");
        await page.WaitAsync("!(" + Sheet + ")", "closed");
        await MouseClickAsync(page, ShopRow);
        await UntilAsync(() => _backend.Checks.Count == 2, "ticked by a tap once the sheet closed");

        var home = new Home();
        if (await HomePageAsync(home) is null)
        {
            return;
        }

        await PointerAsync(page, DeskTile, "pointerdown");
        await page.WaitAsync("openSheet !== null", "the desk's sheet");
        await MouseClickAsync(page, DeskTile);
        Assert.Empty(home.Taps);
        await PointerAsync(page, DeskTile, "pointerdown");
        await Task.Delay(700);
        await page.EvalAsync(DeskTile + ".click()");
        await UntilAsync(() => home.Taps.Count == 1, "turned by the key");
    }

    [WindowsFact]
    public async Task Shopping_TheStorePicker_FollowsAStoreChangedElsewhere_ThoughItHasTheKeyboard()   // #27
    {
        if (await ShoppingPageAsync() is not { } page)
        {
            return;
        }

        const string Pick = "document.querySelector('#store select')";
        _backend.List = _backend.List with { Stores = [new WebShopStore(1, "Corner"), new WebShopStore(2, "Market")], Active = 1 };
        await page.EvalAsync("poller.now()");
        await page.WaitAsync(Pick + ".value === '1'", "the picker");
        await page.EvalAsync(Pick + ".focus()");
        _backend.List = _backend.List with { Active = 2 };
        await page.EvalAsync("poller.now()");
        await page.WaitAsync(Pick + ".value === '2'", "the PC's store");
        Assert.True((await page.EvalAsync("document.activeElement === " + Pick)).GetBoolean());

        await page.EvalAsync(Pick + ".value = '1'");   // on its way to a pick: a read that brings no other store leaves it
        await page.EvalAsync("poller.now()");
        await Task.Delay(400);
        Assert.Equal("1", await page.TextAsync(Pick + ".value"));
    }

    [WindowsFact]
    public async Task Shopping_ThePastItems_OpenWithoutTheLastFilter_AndKeepTheKeyboard()   // #28, #6
    {
        static WebBought Bought(int count) => new([.. Enumerable.Range(1, count).Select(i => new WebBoughtItem(i, "Item " + i, "Item " + i, 1))], count + " items");
        _backend.BoughtList = Bought(9);
        if (await ShoppingPageAsync() is not { } page)
        {
            return;
        }

        const string Filter = "document.getElementById('past-filter').classList.contains('hidden')";
        const string FocusKey6 = "(document.activeElement.dataset.focus || document.activeElement.id)";
        await page.EvalAsync("document.getElementById('past').click()");
        await page.WaitAsync("!" + Filter + " && document.querySelectorAll('#past-list .shop-past-row').length === 9", "nine, with the filter");

        // The keyboard on a row's 🗑️: a draw keeps it there, and the row's own going hands it to ✕, still in the sheet.
        await page.EvalAsync("document.querySelectorAll('.shop-forget')[1].focus(); drawPast()");
        Assert.Equal("forget:2", await page.TextAsync(FocusKey6));
        _backend.OnShop = _ => _backend.BoughtList = new WebBought([.. Bought(9).Items.Where(i => i.Id != 2)], "8 items");
        await page.EvalAsync("(b => { b.click(); b.click(); })(document.querySelectorAll('.shop-forget')[1])");
        await page.WaitAsync("document.querySelectorAll('#past-list .shop-past-row').length === 8", "forgotten");
        Assert.Equal("sheet-close", await page.TextAsync(FocusKey6));

        await page.EvalAsync("document.getElementById('sheet-close').click()");
        await page.WaitAsync("!(" + Sheet + ")", "closed");
        _backend.BoughtList = Bought(9);
        await page.EvalAsync("document.getElementById('past').click()");
        await page.WaitAsync("!" + Filter, "the filter again");
        await page.EvalAsync("document.getElementById('sheet-close').click()");
        await page.WaitAsync("!(" + Sheet + ")", "closed again");
        _backend.BoughtList = Bought(1);
        await page.EvalAsync(HoldFetch);
        await page.EvalAsync("window.__hold = '/api/shopping/bought'; document.getElementById('past').click(); 0");
        await page.WaitAsync(Sheet + " && window.__held.length === 1", "open, its read out");
        Assert.True((await page.EvalAsync(Filter)).GetBoolean());
        await page.EvalAsync("window.__hold = null; window.__held[0].go(); 0");
        await page.WaitAsync("document.querySelectorAll('#past-list .shop-past-row').length === 1", "read");
    }

    [WindowsFact]
    public async Task Home_AHiddenPage_AsksNothingOfItsOpenSheet_AndReadsItAsItShows()   // #57
    {
        var home = new Home();
        if (await HomePageAsync(home) is not { } page)
        {
            return;
        }

        await OpenDeskAsync(page);
        await page.EvalAsync("(() => { window.__away = true; Object.defineProperty(document, 'hidden', { configurable: true, get: () => window.__away }); document.dispatchEvent(new Event('visibilitychange')); })()");
        await Task.Delay(300);   // one already on its way
        int reads = Volatile.Read(ref home.SheetReads);
        await Task.Delay(2300);
        Assert.Equal(reads, Volatile.Read(ref home.SheetReads));
        home.DeskState = "on";
        await page.EvalAsync("window.__away = false; document.dispatchEvent(new Event('visibilitychange')); 0");
        await page.WaitAsync("document.getElementById('sheet-title').textContent === 'Desk · on'", "read as it shows");
    }

    [WindowsFact]
    public async Task Home_TwoQuickTapsOnTheRemote_TurnItThereAndBack()   // #63
    {
        var home = new Home { VideoCard = new("playing", "Big Buck Bunny", "Blender", 3, 635, 100, false, null, null, null) };
        if (await HomePageAsync(home) is not { } page)
        {
            return;
        }

        static string Button(string face) => "[...document.querySelectorAll('#video .remote button')].find(b => b.textContent === '" + face + "')";
        await page.WaitAsync("!!" + Button("⏯"), "the remote");
        foreach (var (face, first, second) in ((string, string, string)[])[("⏯", "pause", "play"), ("🔇", "mute", "unmute")])
        {
            int before = home.Videos.Count;
            await page.EvalAsync(Button(face) + ".click()");
            await UntilAsync(() => home.Videos.Count == before + 1, first);
            await page.EvalAsync(Button(face) + ".click()");
            await UntilAsync(() => home.Videos.Count == before + 2, second);
            Assert.Equal([first, second], home.Videos.Skip(before));
        }
    }
}

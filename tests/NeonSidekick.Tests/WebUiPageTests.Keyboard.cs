using System.Text.Json;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// What every page shares, from the last-10 review of 2026-12-28 (its #26, #30-#32, #35, #51, #53, #54, #56, #66 and #67), in headless Edge: a held key is
/// one press on a two-tap button, the keyboard keeps its place over a post, a close and a button that goes off, an older answer never draws over a
/// newer one, an input method's Esc is its own, a pinch zoom is no keyboard, and no page leaves for the Video tab over something open on it.
/// </summary>
public sealed partial class WebUiPageTests
{
    private const string Focused = "(e => e.id || e.dataset.focus || e.tagName)(document.activeElement)";

    private static Task FocusOnAsync(HeadlessPage page, string element) => page.EvalAsync(element + ".focus(); 0");

    // ── One press (#51) ──

    [WindowsFact]
    public async Task AHeldEnter_ArmsATwoTapButton_AndNeverPressesItASecondTime()
    {
        if (await ShoppingPageAsync(withTicked: true) is not { } page)
        {
            return;
        }

        await FocusOnAsync(page, "clearButton");
        await page.EnterAsync();
        await page.WaitAsync("Neon.armed()", "armed");
        await page.EvalAsync("Neon.disarm()");
        await page.EnterAsync(held: false);
        for (int i = 0; i < 4; i++)
        {
            await page.EnterAsync(held: true);
        }

        await Task.Delay(200);
        Assert.True((await page.EvalAsync("Neon.armed()")).GetBoolean());
        Assert.Empty(_backend.ShopCalls);
        await page.EnterAsync();
        await WaitForAsync(() => _backend.ShopCalls.Contains("clear"));
    }

    [WindowsFact]
    public async Task AHeldDelete_InThePicture_DeletesNothing()
    {
        if (await KeyedStripOverlayAsync(3, null, 3, 2, 1) is not { } page)
        {
            return;
        }

        const string Held = "document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Delete', repeat: true, bubbles: true, cancelable: true }))";
        await page.WaitAsync("!" + DeleteHidden + " && overlayImg.complete && overlayImg.naturalWidth > 0", "the picture");
        await page.PressAsync("Delete", 46);
        await page.WaitAsync(DeleteArmed, "armed");
        await page.EvalAsync(Held + "; " + Held + "; 0");
        await Task.Delay(200);
        Assert.Empty(_backend.Deleted);
        Assert.True((await page.EvalAsync(DeleteArmed)).GetBoolean());
        await page.PressAsync("Delete", 46);
        await WaitForAsync(() => _backend.Deleted.Count == 1);
    }

    // ── The keyboard's place (#31, #54, #67) ──

    [WindowsFact]
    public async Task EnterOnTheHeadersLevel_KeepsTheKeyboardThere_AMouseLeavesItOff()
    {
        if (await BoxPageAsync(State() with { Model = "qwen3.8-27b", Reasoning = "high", ReasoningMark = "◕", Commands = true }) is not { } page)
        {
            return;
        }

        await page.EvalAsync("window.__hold = '/api/picker'");
        await FocusOnAsync(page, "levelButton");
        await page.EnterAsync();
        await page.WaitAsync("window.__held.length === 1 && levelButton.disabled", "its post out");
        await page.EvalAsync("window.__held[0].go(); 0");
        await page.WaitAsync("document.activeElement === levelButton && !levelButton.disabled", "the keyboard back on it", show: Focused);

        await RealClickAsync(page, "levelButton");
        await page.WaitAsync("window.__held.length === 2", "a click's post out");
        await page.EvalAsync("window.__held[1].go(); 0");
        await page.WaitAsync("!levelButton.disabled", "over");
        Assert.NotEqual("levelButton", await page.TextAsync("document.activeElement === levelButton ? 'levelButton' : ''"));
    }

    [WindowsFact]
    public async Task EnterOnSend_GoesOnInTheBox()
    {
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        await SetDraftAsync(page, "hello");
        await FocusOnAsync(page, "sendBtn");
        await page.EnterAsync();
        await WaitForAsync(() => _backend.Sent.Count == 1);
        await page.WaitAsync("document.activeElement === draft", "the box", show: Focused);
    }

    [WindowsFact]
    public async Task EnterOnShoppingsAdd_GoesOnInItsBox()
    {
        if (await ShoppingPageAsync() is not { } page)
        {
            return;
        }

        await page.EvalAsync("addText.value = 'Tea'; addText.dispatchEvent(new Event('input', { bubbles: true })); addGo.focus(); 0");
        await page.EnterAsync();
        await WaitForAsync(() => _backend.ShopCalls.Contains("add Tea"));
        await page.WaitAsync("document.activeElement === addText", "the add box", show: Focused);
    }

    [WindowsFact]
    public async Task AtTheLastPicture_TheKeyboardGoesToTheOtherArrow()
    {
        if (await KeyedStripOverlayAsync(2, null, 3, 2, 1) is not { } page)
        {
            return;
        }

        await FocusOnAsync(page, "overlayNext");
        await page.EnterAsync();
        await page.WaitAsync(OverlayName + " === 'pic-1.png' && overlayNext.disabled && document.activeElement === overlayPrev", "‹", show: Focused);
    }

    [WindowsFact]
    public async Task ASheetClosedByTheKeyboard_GivesItBackToWhatOpenedIt_ARedrawnOneToo()
    {
        if (await ShoppingPageAsync() is not { } page)
        {
            return;
        }

        await FocusOnAsync(page, "document.querySelector('[data-focus=\"more:7\"]')");
        await page.EnterAsync();
        await page.WaitAsync(Sheet + " && document.activeElement === sheetClose", "the line's sheet");
        await page.EvalAsync("render(list); 0");   // the 5 s read: its › is a new one
        await page.EnterAsync();
        await page.WaitAsync("!(" + Sheet + ") && document.activeElement.dataset.focus === 'more:7'", "the keyboard back on ›", show: Focused);
    }

    [WindowsFact]
    public async Task TheUsageCard_AndAPictureOverFavorites_GiveTheKeyboardBack()
    {
        _backend.Card = UsageCard(30);
        _backend.FavoritesView = TwoFavorites();
        if (await UsagePageAsync(width: 900) is not { } page)
        {
            return;
        }

        await page.WaitAsync("!usageBtn.classList.contains('hidden')", "the figures");
        await FocusOnAsync(page, "usageBtn");
        await page.EnterAsync();
        await page.WaitAsync("usageOpen()", "the card");
        await FocusOnAsync(page, "document.getElementById('usage-close')");
        await page.EnterAsync();
        await page.WaitAsync("!usageOpen() && document.activeElement === usageBtn", "back on the figures", show: Focused);

        await OpenFavoritesAsync(page);
        await FocusOnAsync(page, "document.querySelector('[data-focus=\"picture:k2\"]')");
        await page.EnterAsync();
        await page.WaitAsync("shown !== null", "the picture");
        await FocusOnAsync(page, "overlayClose");
        await page.EvalAsync("drawFavorites(); 0");
        await page.EnterAsync();
        await page.WaitAsync("shown === null && document.activeElement.dataset.focus === 'picture:k2'", "back on its tile", show: Focused);
    }

    /// <summary>The review of the fixes: after a mouse's ✕ the keyboard stays with no control, so the next letter typed goes to the message box.</summary>
    [WindowsFact]
    public async Task APictureClosedByTheMouse_LeavesTheKeyboardToTheMessageBox()
    {
        _backend.FavoritesView = TwoFavorites();
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        await OpenFavoritesAsync(page);
        await FocusOnAsync(page, "document.querySelector('[data-focus=\"picture:k2\"]')");
        await page.EvalAsync("document.body.dispatchEvent(new PointerEvent('pointerdown', { bubbles: true })); document.querySelector('[data-focus=\"picture:k2\"]').click()");
        await page.WaitAsync("shown !== null", "the picture");
        await FocusOnAsync(page, "overlayClose");
        await page.EvalAsync("overlayClose.click()");
        await page.WaitAsync("shown === null", "closed");
        Assert.NotEqual("picture:k2", await page.TextAsync("document.activeElement.dataset.focus || ''"));
    }

    // ── The newest read (#26, #32, #35) ──

    [WindowsFact]
    public async Task AnOlderAnswer_NeverDrawsOverANewerOne_InFavoritesAndTheUsageCard()
    {
        _backend.Card = UsageCard(30);
        _backend.FavoritesView = TwoFavorites();
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        const string Tiles = "document.querySelectorAll('.favorites-tile').length";
        await OpenFavoritesAsync(page);
        await page.EvalAsync("window.__hold = '/api/favorites'; loadFavorites(); loadFavorites(); 0");
        await page.WaitAsync("window.__held.length === 2", "two reads out");
        _backend.FavoritesView = new WebFavoritesView([], []);
        await page.EvalAsync("window.__held[1].go(); 0");
        await page.WaitAsync(Tiles + " === 0", "the newer: cleared");
        _backend.FavoritesView = TwoFavorites();
        await page.EvalAsync("window.__held[0].go(); 0");
        await Task.Delay(400);
        Assert.Equal(0, (await page.EvalAsync(Tiles)).GetInt32());

        await page.EvalAsync("window.__held.length = 0; window.__hold = '/api/usage'; readUsage(); readUsage(); 0");
        await page.WaitAsync("window.__held.length === 2", "two reads out");
        _backend.Card = UsageCard(60, "2.4k");
        await page.EvalAsync("window.__held[1].go(); 0");
        await page.WaitAsync("document.getElementById('usage-context').textContent.includes('2.4k')", "the newer figures");
        _backend.Card = UsageCard(30);
        await page.EvalAsync("window.__held[0].go(); 0");
        await Task.Delay(400);
        Assert.Contains("2.4k", await page.TextAsync("document.getElementById('usage-context').textContent"), StringComparison.Ordinal);
    }

    [WindowsFact]
    public async Task APastItemJustAdded_NeverComesBackWithAnOlderRead()
    {
        _backend.BoughtList = new WebBought([new(1, "Milk", "Milk", 1), new(2, "Eggs", "Eggs", 1), new(3, "Tea", "Tea", 1)], "3 lines bought before");
        if (await ShoppingPageAsync() is not { } page)
        {
            return;
        }

        const string Names = "[...document.querySelectorAll('.shop-past-add')].map(b => b.textContent).join(' ')";
        await page.EvalAsync(HoldFetch);
        await page.EvalAsync("document.getElementById('past').click()");
        await page.WaitAsync(Names + " === 'Milk Eggs Tea'", "the past items");
        await page.EvalAsync("window.__hold = '/api/shopping/'; document.querySelectorAll('.shop-past-add')[0].click(); 0");
        await page.WaitAsync("window.__held.length === 1", "Milk's post");
        await page.EvalAsync("window.__held[0].go(); 0");
        await page.WaitAsync("window.__held.length === 2", "Milk's read");
        await page.EvalAsync("document.querySelectorAll('.shop-past-add')[0].click(); 0");
        await page.WaitAsync("window.__held.length === 3 && " + Names + " === 'Tea'", "Eggs' post");

        _backend.BoughtList = new WebBought([new(2, "Eggs", "Eggs", 1), new(3, "Tea", "Tea", 1)], "2 lines bought before");
        await page.EvalAsync("window.__held[1].go(); 0");
        await Task.Delay(400);
        Assert.Equal("Tea", await page.TextAsync(Names));
        _backend.BoughtList = new WebBought([new(3, "Tea", "Tea", 1)], "1 line bought before");
        await page.EvalAsync("window.__hold = null; window.__held[2].go(); 0");
        await page.WaitAsync("pastCaption.textContent.startsWith('1 ') && " + Names + " === 'Tea'", "Eggs' own read");
    }

    // ── An input method's Esc (#53) ──

    [WindowsFact]
    public async Task AnInputMethodsEsc_ClosesNothing()
    {
        _backend.Card = UsageCard(30);
        _backend.FavoritesView = TwoFavorites();
        if (await ShoppingPageAsync() is not { } page)
        {
            return;
        }

        await page.EvalAsync("openLine(7)");
        await page.WaitAsync(Sheet, "the line's sheet");
        await BoxKeyAsync(page, "Escape", "renameText", 229);
        await Task.Delay(100);
        Assert.True((await page.EvalAsync(Sheet)).GetBoolean());
        await BoxKeyAsync(page, "Escape", "renameText", 27);
        await page.WaitAsync("!(" + Sheet + ")", "a plain Esc's close");

        _backend.Snap = new WebSnapshot([], [], State(), WebUiText.Words, null, new WebStatus(null, null, null, new WebUsage("1.2k / 4.1k", "30%", "46 tok/s")));
        await page.GoAsync(await page.TextAsync("location.origin + '/'"));
        await page.WaitAsync("typeof state !== 'undefined' && state !== null", "Chat");
        await OpenUsageAsync(page);
        await BoxKeyAsync(page, "Escape", keyCode: 229);
        Assert.True((await page.EvalAsync("usageOpen()")).GetBoolean());
        await OpenFavoritesAsync(page);
        await BoxKeyAsync(page, "Escape", keyCode: 229);
        Assert.True((await page.EvalAsync("favoritesOpen()")).GetBoolean());
        await BoxKeyAsync(page, "Escape", keyCode: 27);
        await page.WaitAsync("!favoritesOpen()", "a plain Esc's close");
    }

    // ── Zoom, the jump, the reload (#56, #30, #66) ──

    [WindowsFact]
    public async Task APinchZoom_IsNoKeyboard()
    {
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        async Task<int> Inset(string viewport) => (await page.EvalAsync("Neon.keyboardInset(800, " + viewport + ")")).GetInt32();
        Assert.Equal(300, await Inset("{ height: 500, offsetTop: 0 }"));
        Assert.Equal(300, await Inset("{ height: 500, offsetTop: 0, scale: 1 }"));
        Assert.Equal(0, await Inset("{ height: 400, offsetTop: 120, scale: 2 }"));
        Assert.Equal(300, await Inset("{ height: 250, offsetTop: 60, scale: 2 }"));   // both
    }

    [WindowsFact]
    public async Task NoPageLeavesForTheVideoTab_OverSomethingOpenOnIt()
    {
        _backend.Card = UsageCard(30);
        if (await KeyedStripOverlayAsync(3, null, 3, 2, 1) is not { } page)
        {
            return;
        }

        async Task<bool> Blocked() => (await page.EvalAsync("Neon.watchBlocked()")).GetBoolean();
        Assert.True(await Blocked());
        await page.EvalAsync("closeOverlay()");
        await page.WaitAsync("shown === null && drawerOpen", "the drawer");
        await page.EvalAsync("document.activeElement.blur()");
        Assert.True(await Blocked());
        await page.EvalAsync("closeDrawer()");
        await page.WaitAsync("!drawerOpen", "closed");
        Assert.False(await Blocked());
        await page.EvalAsync("toggleUsage()");
        await page.WaitAsync("usageOpen()", "the usage card");
        Assert.True(await Blocked());
    }

    [WindowsFact]
    public async Task ShoppingsAndHomesSheets_HoldThePage_AndAReloadLeavesNoEntryBehind()
    {
        if (await ShoppingPageAsync() is not { } page)
        {
            return;
        }

        foreach (string path in new[] { "/shopping", "/home" })
        {
            if (path == "/home")
            {
                _backend.Home = new Home();
                await page.GoAsync(await page.TextAsync("location.origin + '/home'"));
                await page.WaitAsync("document.querySelectorAll('.tile').length > 0", "the tiles");
            }

            await page.EvalAsync("document.activeElement.blur()");
            Assert.False((await page.EvalAsync("Neon.watchBlocked()")).GetBoolean(), path);
            await page.EvalAsync(path == "/home" ? "showSheet('x'); 0" : "openLine(7)");
            await page.EvalAsync("document.activeElement.blur()");
            Assert.True((await page.EvalAsync("Neon.watchBlocked()")).GetBoolean(), path);

            await page.EvalAsync("history.replaceState({ sheet: true }, ''); window.__old = true; location.reload(); 0");
            await page.WaitAsync("!window.__old && document.readyState === 'complete' && typeof Neon !== 'undefined'", "the page again");
            Assert.Equal("null", await page.TextAsync(HistoryState));
        }
    }
}

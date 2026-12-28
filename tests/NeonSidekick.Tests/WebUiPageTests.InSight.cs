using NeonSidekick.Tests.Fakes;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// What the pages keep in sight (2026-12-28, the last-10 review's Batch F), in headless Edge: nothing under a notch, a phone held sideways; what Home,
/// Shopping and Video say at the window's bottom over a long list; and at most three waiting messages over the box, the rest counted.
/// </summary>
public sealed partial class WebUiPageTests
{
    /// <summary>The first of the elements <paramref name="selectors"/> name whose own words or controls reach under the notch (59 px a side), or "".</summary>
    private static string UnderTheNotch(params string[] selectors) =>
        "[" + string.Join(",", selectors.Select(s => "'" + s + "'")) + "].map(s => [s, document.querySelector(s)]).filter(([, e]) => { if (!e) return true; const r = e.getBoundingClientRect(); "
        + "return r.width === 0 || r.left < 58.5 || r.right > innerWidth - 58.5; }).map(([s, e]) => s + ' ' + (e ? JSON.stringify(e.getBoundingClientRect()) : 'gone')).join('; ')";

    [WindowsFact]
    public async Task APhoneHeldSideways_KeepsNothingUnderItsNotch()   // #38
    {
        _backend.List = new WebShopping(WebUiText.ToGet(1), null, [new WebShopGroup("Unplaced", [ShopLine(7, "Milk")])], "Ticked", [], "(guess)", "tag") { Writable = true, AnyOpen = true, Words = WebUiText.ShopWords };
        if (await SignedInAsync("/shopping") is not { } page)
        {
            return;
        }

        await page.ViewportAsync(844, 390);
        await page.InsetsAsync(left: 59, right: 59, bottom: 21);
        await page.WaitAsync("innerWidth === 844 && !!document.querySelector('.shop-row')", "sideways");
        Assert.Equal("", await page.TextAsync(UnderTheNotch("#profile", "header.top nav", ".shop-row", "#add")));
        Assert.True((await page.EvalAsync(NoSidewaysScroll)).GetBoolean());
        await page.EvalAsync("document.querySelector('.shop-more').click()");
        await page.WaitAsync(Sheet, "a line's sheet");
        Assert.Equal("", await page.TextAsync(UnderTheNotch("#sheet-title", "#sheet-close")));

        await page.NavigateAsync(Root);
        await page.WaitAsync("typeof draft !== 'undefined' && document.querySelector('footer.bottom').getBoundingClientRect().height > 0", "Chat");
        Assert.Equal("", await page.TextAsync(UnderTheNotch("#draft")));
        Assert.InRange((await page.EvalAsync("innerWidth - document.getElementById('send').getBoundingClientRect().right")).GetDouble(), 46.5, 60);   // its circle hangs 12 px over the text's edge, its mark within
    }

    [WindowsFact]
    public async Task WhatAPageSays_StaysInSight_OverALongList()   // #45
    {
        _backend.List = new WebShopping(WebUiText.ToGet(90), null, [new WebShopGroup("Unplaced", [.. Enumerable.Range(1, 90).Select(i => ShopLine(i, "Item " + i))])], "Ticked", [], "(guess)", "tag") { Writable = true, AnyOpen = true, Words = WebUiText.ShopWords };
        if (await SignedInAsync("/shopping") is not { } page)
        {
            return;
        }

        await page.WaitAsync("document.querySelectorAll('.shop-row').length === 90", "the list");
        const string InSight = "(r => r.height > 0 && r.top >= 0 && r.bottom <= innerHeight + 0.5 && document.elementFromPoint(r.left + 4, r.top + r.height / 2).id === 'message')(document.getElementById('message').getBoundingClientRect())";
        await page.EvalAsync("Neon.say('Not now.')");
        await page.WaitAsync(InSight, "said over the list");
        await page.EvalAsync("window.scrollTo({ top: document.documentElement.scrollHeight, behavior: 'instant' })");
        await page.WaitAsync("window.scrollY > innerHeight && " + InSight, "at the end too");
        Assert.True((await page.EvalAsync("getComputedStyle(document.getElementById('message')).backgroundImage !== 'none' || getComputedStyle(document.getElementById('message')).backgroundColor !== 'rgba(0, 0, 0, 0)'")).GetBoolean());
        await page.EvalAsync("Neon.say('')");
        Assert.Equal(0, (await page.EvalAsync("document.getElementById('message').getBoundingClientRect().height")).GetDouble());
    }

    [WindowsTheory]
    [InlineData(3, 3, "")]
    [InlineData(20, 4, "+17 more")]
    public async Task TheWaitingMessages_ShowThree_AndCountTheRest(int waiting, int rows, string last)   // #48
    {
        _backend.QueueView = QueueView();
        _backend.Snap = new WebSnapshot([], [], State() with { Queued = [.. Enumerable.Range(1, waiting).Select(i => "message " + i)] }, WebUiText.Words);
        if (await SignedInAsync("/") is not { } page)
        {
            return;
        }

        const string Lines = "[...document.querySelectorAll('#queued > div')]";
        await page.WaitAsync(Lines + ".length > 0 && words.queuedMore === " + System.Text.Json.JsonSerializer.Serialize(WebUiText.QueuedMore), "the waiting messages");
        Assert.Equal(rows, (await page.EvalAsync(Lines + ".length")).GetInt32());
        Assert.Contains("message 3", await page.TextAsync(Lines + "[2].textContent"), StringComparison.Ordinal);
        if (last.Length > 0)
        {
            Assert.Equal(last, await page.TextAsync(Lines + ".pop().textContent"));
            await page.EvalAsync(Lines + ".pop().click()");
            await page.WaitAsync("manageOpen()", "the Queue panel");
        }
    }
}

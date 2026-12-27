using System.Globalization;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// The filters in headless Edge (2026-12-27, the user's pick: the draft line's look): each a line between two of the theme's rules with 🔍 and a ✕
/// that empties it, on the 🗂️ sheet, a question's pick card, Shopping's places and past items, and the Video tab.
/// </summary>
public sealed partial class WebUiPageTests
{
    // A script saying whether line is drawn as one: the header's own rule over and under it, end to end, and input bare in 16 px.
    internal static string LineOf(string line, string input) =>
        "((l, i) => { const rule = getComputedStyle(document.querySelector('header.top'), '::after').backgroundImage, s = getComputedStyle(i);"
        + " return ['::before', '::after'].every(p => { const r = getComputedStyle(l, p); return r.content !== 'none' && r.position === 'absolute' && r.left === '0px' && r.right === '0px' && r.backgroundImage === rule; })"
        + " && s.backgroundColor === 'rgba(0, 0, 0, 0)' && s.borderTopWidth === '0px' && s.outlineStyle === 'none' && s.fontSize === '16px' && i.getBoundingClientRect().height >= 43.5; })(" + line + ", " + input + ")";

    /// <summary>One filter whole: a line, no ✕ while empty, and typed in, a ✕ whose click empties it, brings the rows back and leaves the keyboard in it.</summary>
    internal static async Task FilterIsALineAsync(HeadlessPage page, string input, string rows, string typed, int count, int left)
    {
        string line = input + ".parentNode", clear = line + ".querySelector('.filter-clear')";
        static string N(int n) => n.ToString(CultureInfo.InvariantCulture);
        Assert.Equal("filter-line", await page.TextAsync(line + ".className"));
        Assert.True((await page.EvalAsync(LineOf(line, input))).GetBoolean(), "the line");
        Assert.True((await page.EvalAsync(input + ".placeholder.trim() !== '' && " + clear + ".getBoundingClientRect().width === 0")).GetBoolean(), "no ✕ while it is empty");
        Assert.True((await page.EvalAsync(NoSidewaysScroll)).GetBoolean());

        // A click on 🔍 lands in the box.
        await page.EvalAsync(input + ".scrollIntoView({ block: 'center' })");
        double y = (await page.EvalAsync("(r => r.top + r.height / 2)(" + line + ".getBoundingClientRect())")).GetDouble();
        await page.ClickAsync((await page.EvalAsync(line + ".getBoundingClientRect().left + 8")).GetDouble(), y);
        Assert.True((await page.EvalAsync("document.activeElement === " + input)).GetBoolean(), "focus from 🔍");
        foreach (char c in typed)
        {
            await page.TypeAsync(c);
        }

        await page.WaitAsync(rows + " === " + N(left), "the rows the filter leaves");
        Assert.True((await page.EvalAsync(clear + ".getBoundingClientRect().width >= 43.5")).GetBoolean(), "the ✕");
        await page.EvalAsync(input + ".scrollIntoView({ block: 'center' })");
        y = (await page.EvalAsync("(r => r.top + r.height / 2)(" + line + ".getBoundingClientRect())")).GetDouble();
        await page.ClickAsync((await page.EvalAsync(line + ".getBoundingClientRect().right - 20")).GetDouble(), y);
        await page.WaitAsync(input + ".value === '' && " + rows + " === " + N(count), "every row back");
        Assert.True((await page.EvalAsync("document.activeElement === " + input)).GetBoolean(), "the keyboard left in the box");
    }

    private static readonly string[] Twelve = [.. Enumerable.Range(1, 12).Select(i => i == 12 ? "zebra" : "row " + i.ToString(CultureInfo.InvariantCulture))];

    [WindowsTheory]
    [InlineData(320)]
    [InlineData(900)]
    public async Task TheSheetsFilter_IsALine_WithItsOwnClear(int width)
    {
        if (await PromptsPageAsync(width, prompts: Twelve) is not { } page)
        {
            return;
        }

        await OpenSheetAsync(page);
        await FilterIsALineAsync(page, "document.getElementById('manage-filter')", Rows + ".filter(r => !r.classList.contains('hidden')).length", "zeb", 12, 1);
        await ClickTabAsync(page, "queue");   // the tab with none leaves no line behind
        await page.WaitAsync("document.getElementById('manage-filter').parentNode.getBoundingClientRect().height === 0", "no line with no filter");
    }

    [WindowsTheory]
    [InlineData(320)]
    [InlineData(900)]
    public async Task APickCardsFilter_IsALine_WithItsOwnClear(int width)
    {
        var pick = new WebAskView("m1", "pick", "Model", null, null, null, [new WebChoice("cancel", "Cancel")], null, null, null, [.. Twelve.Select(t => new WebPickItem(t, t))]);
        _backend.Snap = new WebSnapshot([], [pick], State(), WebUiText.Words);
        if (await SignedInAsync("/", width) is not { } page)
        {
            return;
        }

        const string Items = "[...document.querySelectorAll('#asks .pick button:not(.filter-clear)')].filter(b => b.getBoundingClientRect().height > 0).length";
        await page.WaitAsync(Items + " === 12", "the card's rows");
        await FilterIsALineAsync(page, "document.querySelector('#asks .pick input[type=search]')", Items, "zeb", 12, 1);
    }

    [WindowsTheory]
    [InlineData(320)]
    [InlineData(900)]
    public async Task ShoppingsFilters_AreLines_WithTheirOwnClear_AndNoneWithFewRows(int width)
    {
        _backend.PlacesList = new WebShopPlaces("⌖ Where is Milk?", 2, [.. Twelve.Select((t, i) => new WebShopPlaceChoice(t, i + 3, null))], -1, false, null);
        _backend.BoughtList = new WebBought([.. Twelve.Select((t, i) => new WebBoughtItem(i + 1, t, t, 1))], "12 lines bought before");
        if (await PlaceSheetAsync(12) is not { } page)
        {
            return;
        }

        await page.ViewportAsync(width);
        await page.WaitAsync("innerWidth === " + width.ToString(CultureInfo.InvariantCulture), "the width");
        await FilterIsALineAsync(page, "document.getElementById('place-filter')", PlaceRows, "zeb", 12, 1);
        await page.EvalAsync("document.getElementById('sheet-close').click()");
        await page.WaitAsync("!(" + Sheet + ")", "closed");

        const string PastRows = "document.querySelectorAll('#past-list .shop-past-row').length";
        await page.EvalAsync("document.getElementById('past').click()");
        await page.WaitAsync(Sheet + " && " + PastRows + " === 12", "the past items");
        await FilterIsALineAsync(page, "document.getElementById('past-filter')", PastRows, "zeb", 12, 1);
        await page.EvalAsync("document.getElementById('sheet-close').click()");
        await page.WaitAsync("!(" + Sheet + ")", "closed");

        _backend.BoughtList = new WebBought([new WebBoughtItem(1, "Bread", "Bread", 1)], "1 line bought before");
        await page.EvalAsync("document.getElementById('past').click()");
        await page.WaitAsync(Sheet + " && " + PastRows + " === 1", "one past item");
        Assert.Equal(0, (await page.EvalAsync("document.getElementById('past-filter').parentNode.getBoundingClientRect().height")).GetDouble());
    }
}

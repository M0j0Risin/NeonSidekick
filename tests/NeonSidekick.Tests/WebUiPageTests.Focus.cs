using NeonSidekick.Tests.Fakes;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// The message box takes the keyboard (2026-12-26, the user's ask) on a desktop as the page loads, as its window gains the focus and on a click
/// that acts on nothing; never over selected text, a button, an open sheet or a question, and never on a touch screen. A click on a line of the
/// transcript leaves it (later that day, the last-10 review's #44), and what is typed then lands in the box. Headless Edge reports a
/// fine pointer whatever its width, so a page is a desktop's here unless its matchMedia says otherwise.
/// </summary>
public sealed partial class WebUiPageTests
{
    private const string FocusedId = "document.activeElement.id";

    private static Task ScrollToAsync(HeadlessPage page, string element) =>
        page.EvalAsync("(e => { e.scrollIntoView({ block: 'center' }); return true; })(" + element + ")");

    private static async Task RealClickAsync(HeadlessPage page, string element, int clicks = 1)
    {
        await ScrollToAsync(page, element);
        double x = (await page.EvalAsync("(r => r.left + 12)(" + element + ".getBoundingClientRect())")).GetDouble();
        double y = (await page.EvalAsync("(r => r.top + r.height / 2)(" + element + ".getBoundingClientRect())")).GetDouble();
        for (int n = 1; n <= clicks; n++)
        {
            await page.ClickAsync(x, y, n);
        }
    }

    private const string FirstLine = "document.querySelector('.entry.user')";

    private async Task<HeadlessPage?> FocusPageAsync()
    {
        _backend.SessionsFor = _ => new WebSessionsView("p", [ManageRow], [], true);
        _backend.Snap = new WebSnapshot([new WebEntry(1, "user", "hello there", null, null, false)], [], State(), WebUiText.Words);
        if (await SignedInAsync("/", width: 900) is not { } page)
        {
            return null;
        }

        await page.WaitAsync(FirstLine + " !== null", "the transcript");
        return page;
    }

    [WindowsFact]
    public async Task TheBox_HasTheKeyboard_OnLoad_AfterABareClick_AndAsTheWindowGainsIt()
    {
        if (await FocusPageAsync() is not { } page)
        {
            return;
        }

        Assert.Equal("draft", await page.TextAsync(FocusedId));

        await RealClickAsync(page, FirstLine);
        Assert.Equal("", await page.TextAsync(FocusedId));
        await page.TypeAsync(' ');
        Assert.Equal("", await page.TextAsync(FocusedId));   // Space scrolls
        await page.TypeAsync('h');
        await page.TypeAsync('i');
        Assert.Equal("draft hi", await page.TextAsync(FocusedId + " + ' ' + " + Draft + ".value"));

        await page.EvalAsync(Draft + ".blur()");
        await RealClickAsync(page, "document.getElementById('profile')");   // the header's bare part
        Assert.Equal("draft", await page.TextAsync(FocusedId));

        await page.EvalAsync(Draft + ".blur()");
        Assert.Equal("", await page.TextAsync(FocusedId));
        await page.EvalAsync("window.dispatchEvent(new Event('focus'))");
        Assert.Equal("draft", await page.TextAsync(FocusedId));
    }

    [WindowsFact]
    public async Task TheBox_LeavesTheKeyboard_ToAButton_AnOpenSheet_ASelection_AndAQuestion()
    {
        if (await FocusPageAsync() is not { } page)
        {
            return;
        }

        // A button keeps what a click gives it.
        await RealClickAsync(page, "document.querySelector('.tab-menu-button')");
        Assert.NotEqual("draft", await page.TextAsync(FocusedId));
        await RealClickAsync(page, FirstLine);   // the menu goes with the press
        await page.TypeAsync('a');
        Assert.Equal("draft", await page.TextAsync(FocusedId));

        // An open sheet keeps it; the click on the transcript that closes it gives it to the box.
        await OpenManageAsync(page);
        await RealClickAsync(page, "document.getElementById('manage-note').parentElement.querySelector('.manage-list')");
        await page.EvalAsync("window.dispatchEvent(new Event('focus'))");
        Assert.NotEqual("draft", await page.TextAsync(FocusedId));
        await RealClickAsync(page, FirstLine);
        await page.WaitAsync(ManageHidden, "the sheet closed");
        await page.TypeAsync('b');
        Assert.Equal("draft ab", await page.TextAsync(FocusedId + " + ' ' + " + Draft + ".value"));

        // A double-click selects a word, still there to copy.
        await RealClickAsync(page, FirstLine, clicks: 2);
        Assert.NotEqual("", (await page.TextAsync("String(getSelection())")).Trim());
        Assert.NotEqual("draft", await page.TextAsync(FocusedId));
        await page.EvalAsync("getSelection().removeAllRanges()");

        // A question's card open: a click beside it leaves the box alone.
        PublishAsks(new WebAskView("a1", "yesno", "Allow?", null, null, null, [new WebChoice("y", "Yes"), new WebChoice("n", "No")], null, null, null));
        await page.WaitAsync("document.querySelectorAll('#asks > *').length > 0", "the question");
        await page.EvalAsync("document.activeElement.blur()");
        await RealClickAsync(page, FirstLine);
        await page.TypeAsync('c');
        Assert.NotEqual("draft", await page.TextAsync(FocusedId));
    }

    /// <summary>A click, then a Shift+click further on, selects the text between (2026-12-26, the last-10 review's #44).</summary>
    [WindowsFact]
    public async Task AShiftClick_SelectsFromTheClickBefore()
    {
        _backend.Snap = new WebSnapshot([.. Enumerable.Range(1, 3).Select(n => new WebEntry(n, "user", "line number " + n, null, null, false))], [], State(), WebUiText.Words);
        if (await SignedInAsync("/", width: 900) is not { } page)
        {
            return;
        }

        const string Lines = "document.querySelectorAll('.entry.user')";
        await page.WaitAsync(Lines + ".length === 3", "the transcript");
        await RealClickAsync(page, Lines + "[0]");
        double x = (await page.EvalAsync("(r => r.left + 60)(" + Lines + "[2].getBoundingClientRect())")).GetDouble();
        double y = (await page.EvalAsync("(r => r.top + r.height / 2)(" + Lines + "[2].getBoundingClientRect())")).GetDouble();
        await page.ClickAsync(x, y, shift: true);
        Assert.Contains("line number 2", await page.TextAsync("String(getSelection())"), StringComparison.Ordinal);
    }

    [WindowsFact]
    public async Task OnATouchScreen_TheBoxWaitsForItsOwnTap()
    {
        if (_page is null)
        {
            return;
        }

        await _page.OnNewDocumentAsync("(() => { const real = window.matchMedia.bind(window); window.matchMedia = q => q === '(pointer: fine)' ? { matches: false, addEventListener() {}, removeEventListener() {} } : real(q); })()");
        if (await FocusPageAsync() is not { } page)
        {
            return;
        }

        Assert.Equal("", await page.TextAsync(FocusedId));
        await RealClickAsync(page, FirstLine);
        await page.EvalAsync("window.dispatchEvent(new Event('focus'))");
        Assert.Equal("", await page.TextAsync(FocusedId));
    }

    /// <summary>PgUp and PgDn scroll the transcript with the box holding the keyboard, as they do at the terminal.</summary>
    [WindowsFact]
    public async Task PageUpAndDown_ScrollTheTranscript_WithTheBoxFocused()
    {
        _backend.Snap = new WebSnapshot([.. Enumerable.Range(1, 120).Select(n => new WebEntry(n, "user", "line", null, null, false))], [], State(), WebUiText.Words);
        if (await SignedInAsync("/", width: 900) is not { } page)
        {
            return;
        }

        await page.WaitAsync("document.querySelectorAll('.entry.user').length === 120 && scrollY > 500", "the transcript at its end");
        await page.EvalAsync(Draft + ".focus()");
        double end = (await page.EvalAsync("scrollY")).GetDouble();
        await page.PressAsync("PageUp", 33);
        await page.WaitAsync("scrollY < " + (end - 200).ToString(System.Globalization.CultureInfo.InvariantCulture), "a page up", show: "scrollY + ''");
        double up = (await page.EvalAsync("scrollY")).GetDouble();
        await page.PressAsync("PageDown", 34);
        await page.WaitAsync("scrollY > " + (up + 200).ToString(System.Globalization.CultureInfo.InvariantCulture), "a page down", show: "scrollY + ''");
        Assert.Equal("draft", await page.TextAsync(FocusedId));
    }
}

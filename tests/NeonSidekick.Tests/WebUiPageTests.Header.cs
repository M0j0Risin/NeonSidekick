using System.Globalization;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// The chat page's polish of 2026-12-26 around the draft pane, in headless Edge: the session's name on the upper rule (cut, then gone, never on
/// the header's line), and the working directory at the right end of the model's line, giving up its front a folder at a time and gone before the
/// model's name loses a letter.
/// </summary>
public sealed partial class WebUiPageTests
{
    private const string LongTitle = "Greeting and project directory context, then a good deal more about what the conversation went on to and how it all came out in the very end, with all of the figures and the links it named";

    private const string NameRect = "document.getElementById('session-name').getBoundingClientRect()";

    private const string FolderShown = "(document.getElementById('folder').classList.contains('hidden') ? '' : document.getElementById('folder').textContent)";

    private const string NoSidewaysScroll = "document.documentElement.scrollWidth <= innerWidth";

    [WindowsTheory]
    [InlineData(320)]
    [InlineData(390)]
    [InlineData(900)]
    public async Task TheSessionsName_StandsOnTheUpperRule_CutToLeaveSomeOfIt(int width)
    {
        _backend.Snap = new WebSnapshot([], [], State() with { Title = LongTitle }, WebUiText.Words);
        if (await SignedInAsync("/", width) is not { } page)
        {
            return;
        }

        await page.WaitAsync("document.getElementById('session-name').textContent !== ''", "the name");
        Assert.Equal("m", await page.TextAsync("document.getElementById('model').textContent"));   // the model alone on its line
        Assert.Equal(LongTitle, await page.TextAsync("document.getElementById('session-name').title"));
        const string Box = "document.querySelector('.draft-box').getBoundingClientRect()";
        Assert.True((await page.EvalAsync("document.getElementById('session-name').scrollWidth > document.getElementById('session-name').clientWidth")).GetBoolean(), "cut");
        Assert.True((await page.EvalAsync(NameRect + ".left - " + Box + ".left")).GetDouble() >= 63.5, "64 px of rule before it");
        Assert.True((await page.EvalAsync(Box + ".right - " + NameRect + ".right")).GetDouble() is > 4 and < 24, "a short piece of rule after it");
        Assert.True((await page.EvalAsync("Math.abs((" + NameRect + ".top + " + NameRect + ".bottom) / 2 - " + Box + ".top) <= 1.5")).GetBoolean(), "on the rule");
        Assert.True((await page.EvalAsync(NameRect + ".top >= document.querySelector('footer.bottom').getBoundingClientRect().top")).GetBoolean(), "inside the pane");
        Assert.True((await page.EvalAsync(NoSidewaysScroll)).GetBoolean());
        // A tap there is the message box's.
        Assert.Equal("draft", await page.TextAsync("(r => document.elementFromPoint(r.left + 20, r.bottom - 2).id)(" + NameRect + ")"));
    }

    [WindowsFact]
    public async Task TheSessionsName_IsGoneInATinyWindow_AndWithNoName_ThePaneNoHigherForOne()
    {
        _backend.Snap = new WebSnapshot([], [], State(), WebUiText.Words);
        if (await SignedInAsync("/") is not { } page)
        {
            return;
        }

        await page.WaitAsync("document.getElementById('model').textContent === 'm'", "the state");
        Assert.True(await HiddenAsync(page, "session-name"));
        const string Height = "document.querySelector('footer.bottom').offsetHeight";
        double bare = (await page.EvalAsync(Height)).GetDouble();
        Publish("state", Json(State() with { Title = "Plans for the trip" }));
        await page.WaitAsync(NameRect + ".width > 0", "a name that came");
        Assert.Equal(bare, (await page.EvalAsync(Height)).GetDouble());

        await page.ViewportAsync(240);
        await page.WaitAsync("innerWidth === 240 && " + NameRect + ".width === 0", "no name at 240 px");
    }

    [WindowsFact]
    public async Task TheFolder_GivesUpItsFrontAFolderAtATime_AndGoesBeforeTheModelIsCut()
    {
        const string Folder = @"D:\Repo\NeonCompanion\src\NeonSidekick";
        const string Model = "qwen3.8-27b-nvfp4-high";
        _backend.Snap = new WebSnapshot([], [], State() with { Model = Model, Folder = Folder }, WebUiText.Words);
        if (await SignedInAsync("/", width: 900) is not { } page)
        {
            return;
        }

        await page.WaitAsync(FolderShown + " !== ''", "the folder");
        Assert.Equal(Folder, await page.TextAsync(FolderShown));
        Assert.Equal(Folder, await page.TextAsync("document.getElementById('folder').title"));
        const string FolderRight = "document.getElementById('folder').getBoundingClientRect().right";
        Assert.Equal(900 - 16, (await page.EvalAsync(FolderRight)).GetDouble(), 1);   // the rule's end
        Assert.True((await page.EvalAsync("document.getElementById('folder').getBoundingClientRect().top >= document.getElementById('profile').getBoundingClientRect().bottom - 1")).GetBoolean(), "under the menu");

        var seen = new List<string>();
        for (int width = 460; width >= 200; width -= 20)
        {
            await page.ViewportAsync(width);
            await page.WaitAsync("innerWidth === " + width.ToString(CultureInfo.InvariantCulture), "the width");
            await page.EvalAsync("new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r))).then(() => true)");
            seen.Add(await page.TextAsync(FolderShown));
            Assert.True((await page.EvalAsync("(m => m.scrollWidth <= m.clientWidth)(document.getElementById('model'))")).GetBoolean(), "the model whole at " + width.ToString(CultureInfo.InvariantCulture));
            Assert.True((await page.EvalAsync(NoSidewaysScroll)).GetBoolean());
        }

        string[] forms = [Folder, @"…\NeonCompanion\src\NeonSidekick", @"…\src\NeonSidekick", @"…\NeonSidekick", ""];
        Assert.Equal(forms, seen.Where((s, i) => i == 0 || s != seen[i - 1]));

        // Back to its whole as the room returns; a Mac's path is cut at its own separator, the ~ kept with what follows it.
        await page.ViewportAsync(900);
        await page.WaitAsync(FolderShown + " === " + System.Text.Json.JsonSerializer.Serialize(Folder), "the whole path back");
        Assert.Equal("~/work/site|…/site", await page.TextAsync("folderForms('~/work/site').join('|')"));
        Assert.Equal(@"\\nas\media\films|…\media\films|…\films", await page.TextAsync(@"folderForms('\\\\nas\\media\\films').join('|')"));
        Assert.Equal(@"D:\Repo", await page.TextAsync(@"folderForms('D:\\Repo').join('|')"));
    }

    /// <summary>What the header holds, and its rule, are as wide as the draft pane (2026-12-27, the user's ask); its ground is the page's.</summary>
    [WindowsTheory]
    [InlineData(390)]
    [InlineData(900)]
    [InlineData(1400)]
    public async Task TheHeader_IsAsWideAsTheDraftPane(int width)
    {
        _backend.Snap = new WebSnapshot([], [], State() with { Folder = @"~\src\site" }, WebUiText.Words);
        if (await SignedInAsync("/", width) is not { } page)
        {
            return;
        }

        await page.WaitAsync(FolderShown + " !== ''", "the folder");
        const string Ends = "(r => Math.round(r.left) + ',' + Math.round(r.right))";
        string box = await page.TextAsync(Ends + "(document.querySelector('.draft-box').getBoundingClientRect())");
        Assert.Equal(box, await page.TextAsync("Math.round(document.querySelector('header.top .who').getBoundingClientRect().left) + ',' + Math.round(document.getElementById('folder').getBoundingClientRect().right)"));
        Assert.Equal(box, await page.TextAsync("(s => Math.round(parseFloat(s.left)) + ',' + Math.round(document.documentElement.clientWidth - parseFloat(s.right)))(getComputedStyle(document.querySelector('header.top'), '::after'))"));
        Assert.True((await page.EvalAsync("document.querySelector('header.top').offsetWidth === document.documentElement.clientWidth")).GetBoolean(), "its ground over the page's width");
        Assert.True((await page.EvalAsync(NoSidewaysScroll)).GetBoolean());
    }

    private static WebState Leveled(bool commands = true, string level = "high", string mark = "◕") =>
        State() with { Model = "qwen3.8-27b", Reasoning = level, ReasoningMark = mark, Commands = commands };

    // A real click at the left end of an element, dy pixels off its middle.
    private static async Task ClickAtAsync(HeadlessPage page, string id, string x, int dy)
    {
        string rect = "document.getElementById('" + id + "').getBoundingClientRect()";
        double left = (await page.EvalAsync("(r => " + x + ")(" + rect + ")")).GetDouble();
        double middle = (await page.EvalAsync("(r => r.top + r.height / 2)(" + rect + ")")).GetDouble();
        await page.ClickAsync(left, middle + dy, 1);
    }

    /// <summary>The level beside the model (2026-12-27, the user's ask): the terminal's disc and the word, the disc alone on a phone, redrawn by a new state.</summary>
    [WindowsFact]
    public async Task TheReasoningLevel_StandsByTheModel_ItsDiscAloneOnAPhone()
    {
        _backend.Snap = new WebSnapshot([], [], Leveled(), WebUiText.Words);
        if (await SignedInAsync("/", width: 900) is not { } page)
        {
            return;
        }

        const string Shown = "document.getElementById('level').innerText.replace(/\\s+/g, ' ').trim()";
        await page.WaitAsync(Shown + " === '◕ high'", "the disc and the word");
        Assert.True((await page.EvalAsync("(g => g > 0 && g < 24)(document.getElementById('level').getBoundingClientRect().left - document.getElementById('model').getBoundingClientRect().right)")).GetBoolean(), "right after the model");
        Assert.Equal(WebUiText.ReasoningTitle.Replace("{0}", "high", StringComparison.Ordinal) + " · " + WebUiText.TapToChange, await page.TextAsync("document.getElementById('level').getAttribute('aria-label')"));
        Assert.Equal("qwen3.8-27b · " + WebUiText.TapToChange, await page.TextAsync("document.getElementById('model-button').title"));

        await page.ViewportAsync(390);
        await page.WaitAsync("innerWidth === 390 && " + Shown + " === '◕'", "the disc alone");
        Publish("state", Json(Leveled(level: "none", mark: "○")));
        await page.WaitAsync(Shown + " === '○'", "a level changed at the PC");
        Publish("state", Json(State() with { Model = "" }));
        await page.WaitAsync("document.getElementById('level').classList.contains('hidden')", "nothing with no model");
        Assert.True((await page.EvalAsync("document.getElementById('model-button').disabled")).GetBoolean());
    }

    /// <summary>A tap on either posts what it opens, a few pixels off its text too, and leaves the draft and ↑'s history; the level's reaches over the folder's room.</summary>
    [WindowsTheory]
    [InlineData(320)]
    [InlineData(390)]
    [InlineData(900)]
    public async Task TheModelAndTheLevel_OpenTheirPickers_AlsoALittleOffTheirText(int width)
    {
        _backend.Snap = new WebSnapshot([], [], Leveled() with { Folder = @"~\src\site" }, WebUiText.Words);
        if (await SignedInAsync("/", width) is not { } page)
        {
            return;
        }

        await page.WaitAsync("!document.getElementById('level').classList.contains('hidden') && " + FolderShown + " !== ''", "the level and the folder");
        await SetDraftAsync(page, "half a thought");
        string history = await page.TextAsync("JSON.stringify(msgHistory.lines)");
        int taps = 0;
        foreach (var (id, what, x, dy) in new[]
        {
            ("model", WebPickerRequest.Model, "r.left + 8", 0), ("model", WebPickerRequest.Model, "r.left + 8", -13), ("model", WebPickerRequest.Model, "r.right - 4", 13),
            ("level", WebPickerRequest.Reasoning, "r.left + 4", 0), ("level", WebPickerRequest.Reasoning, "r.left + 4", -13), ("level", WebPickerRequest.Reasoning, "r.left + 30", 13),
        })
        {
            await ClickAtAsync(page, id, x, dy);
            taps++;
            await UntilAsync(() => _backend.Pickers.Count == taps, id + " tapped at " + x + ", " + dy.ToString(CultureInfo.InvariantCulture));
            Assert.Equal(what, _backend.Pickers.Last().What);
            await page.WaitAsync("!document.getElementById('level').disabled && !document.getElementById('model-button').disabled", "the post answered");
        }

        Assert.Equal("half a thought", await page.TextAsync(Draft + ".value"));
        Assert.Equal(history, await page.TextAsync("JSON.stringify(msgHistory.lines)"));
        Assert.True((await page.EvalAsync(NoSidewaysScroll)).GetBoolean());
        Assert.True((await page.EvalAsync("document.querySelector('header.top').offsetHeight")).GetDouble() <= 62);
        await ClickAtAsync(page, "profile", "r.left + 8", 0);   // the name's line stays the header's
        await Task.Delay(200);
        Assert.Equal(taps, _backend.Pickers.Count);

        _backend.PickerReply = new WebReply(WebOutcome.Refused, "Not now.");
        await ClickAtAsync(page, "level", "r.left + 4", 0);
        await page.WaitAsync("document.getElementById('message').textContent === 'Not now.'", "a refusal said");
    }

    [WindowsFact]
    public async Task WithCommandsOff_TheModelAndTheLevel_OnlyShow_AndDontFade()
    {
        _backend.Snap = new WebSnapshot([], [], Leveled(commands: false), WebUiText.Words);
        if (await SignedInAsync("/", width: 900) is not { } page)
        {
            return;
        }

        await page.WaitAsync("!document.getElementById('level').classList.contains('hidden')", "the level");
        Assert.Equal("1,1", await page.TextAsync("[getComputedStyle(document.getElementById('level')).opacity, getComputedStyle(document.getElementById('model-button')).opacity].join()"));
        Assert.Equal(WebUiText.ReasoningTitle.Replace("{0}", "high", StringComparison.Ordinal), await page.TextAsync("document.getElementById('level').title"));
        await ClickAtAsync(page, "level", "r.left + 4", 0);
        await ClickAtAsync(page, "model", "r.left + 8", 0);
        await Task.Delay(200);
        Assert.Empty(_backend.Pickers);
    }

    /// <summary>The menu's links stay reachable over the second line, and the header is as high as the two lines alone.</summary>
    [WindowsFact]
    public async Task TheHeadersSecondLine_LeavesTheMenuItsTaps_AndTheHeaderItsHeight()
    {
        _backend.Snap = new WebSnapshot([], [], State() with { Model = "qwen3.8-27b", Folder = @"~\src\site" }, WebUiText.Words);
        if (await SignedInAsync("/", width: 900) is not { } page)
        {
            return;
        }

        await page.WaitAsync("document.querySelector('header.top nav').classList.contains('ready') && " + FolderShown + " !== ''", "the nav and the folder");
        Assert.True((await page.EvalAsync("document.querySelector('header.top').offsetHeight")).GetDouble() <= 62);
        Assert.Equal("Chat", await page.TextAsync("(r => document.elementFromPoint(r.left + r.width / 2, r.bottom - 2).textContent)(document.querySelector('header.top nav > a.here').getBoundingClientRect())"));
        Assert.Equal("☰", await page.TextAsync("(r => document.elementFromPoint(r.left + r.width / 2, r.bottom - 2).textContent)(document.querySelector('.tab-menu-button').getBoundingClientRect())"));
        // Nothing but the page's name, its menu and the dot at the right.
        Assert.Equal("who,nav,dot,under", await page.TextAsync("[...document.querySelector('header.top').children].map(c => c.className.split(' ')[0].replace('ready', 'nav')).join()"));
    }
}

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

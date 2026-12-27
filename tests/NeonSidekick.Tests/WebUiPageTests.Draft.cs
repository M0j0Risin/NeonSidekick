using System.Text.Json;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// The draft pane like the terminal's (2026-12-26, the user's pick: the box was 146 px wide on a 390 px phone with the buttons beside it) in
/// headless Edge: the line has the pane's whole width between two rules, its buttons in a bar under it, none under another at any width; the text
/// never runs under the ✕; ➤ keeps its place as ■ shows, the listen's ✕ standing there while it listens; the usage is whole at any width, beside
/// them on a wide page and on a row above them on a narrow one. And the top bar over it: the open tab in the accent, no pill.
/// </summary>
public sealed partial class WebUiPageTests
{
    private const string BarButtons = "[...document.querySelectorAll('.draft-bar button')].filter(b => b.offsetParent !== null)";

    private static string LeftOf(string id) => "document.getElementById('" + id + "').getBoundingClientRect().left";

    [WindowsTheory]
    [InlineData(320)]
    [InlineData(360)]
    [InlineData(390)]
    [InlineData(900)]
    public async Task TheDraft_HasThePanesWholeWidth_ItsButtonsUnderIt_AtAnyWidth(int width)
    {
        _backend.Snap = new WebSnapshot([], [], State(busy: true) with { VoiceListen = "" }, WebUiText.Words, null, new WebStatus("pondering", 12_000, null, new WebUsage("46.0k / 135.2k", "34%", "42 tok/s")));
        if (await SignedInAsync("/", width) is not { } page)
        {
            return;
        }

        await page.WaitAsync(BarButtons + ".map(b => b.id).join() === 'manage-button,attach,queue-button,prompts-button,mic,usage,stop,send'", "🗂️, 📎, ⏳, 📣, 🎤 (no 🔈: speech isn't offered), the usage, ■ and ➤");
        await SetDraftAsync(page, "Can you check the tests too, and then say what is left to do before the end of the day?");
        const string Clear = "(() => { const box = document.querySelector('.draft-box').getBoundingClientRect(), bar = document.querySelector('.draft-bar').getBoundingClientRect();"
            + " const usage = document.getElementById('usage').getBoundingClientRect(), above = usage.bottom <= document.getElementById('send').getBoundingClientRect().top + 0.5;"
            + " const shown = " + BarButtons + ".filter(b => !above || b.id !== 'usage').map(b => b.getBoundingClientRect());"
            + " return above === (innerWidth <= 648) && shown.every((r, i) => i === 0 || r.left >= shown[i - 1].right - 0.5) && shown.every(r => r.height >= 44 && r.left >= 0 && r.right <= innerWidth)"
            + " && usage.height >= 32 && usage.left >= 0 && usage.right <= innerWidth && bar.top >= box.bottom - 0.5 && document.documentElement.scrollWidth <= innerWidth; })()";
        await page.WaitAsync(Clear, "no button under another at " + width + " px",
            show: BarButtons + ".map(b => b.id + ' ' + Math.round(b.getBoundingClientRect().left) + '-' + Math.round(b.getBoundingClientRect().right)).join(', ')");
        int pane = Math.Min(width - 32, 868);   // main's text column
        Assert.Equal(pane, (await page.EvalAsync("Math.round(document.querySelector('.draft-box').getBoundingClientRect().width)")).GetInt32());
        Assert.True((await page.EvalAsync(Draft + ".getBoundingClientRect().width")).GetDouble() >= pane - 20, "the box beside › alone");
        Assert.True((await page.EvalAsync("parseFloat(getComputedStyle(" + Draft + ").paddingRight) >= document.getElementById('clear-draft').getBoundingClientRect().width")).GetBoolean(), "no text under the ✕");
        Assert.True((await page.EvalAsync(Draft + ".scrollHeight <= " + Draft + ".clientHeight")).GetBoolean(), "every wrapped row shown");
        // The usage at any width, whole.
        Assert.Equal("46.0k / 135.2k · 34% · 42 tok/s", await page.TextAsync("document.getElementById('usage').textContent"));
        Assert.True((await page.EvalAsync("document.getElementById('usage').scrollWidth <= document.getElementById('usage').clientWidth")).GetBoolean());
    }

    /// <summary>
    /// ■ coming up as a reply starts, and the first figure of its speed, move nothing: the usage keeps its row, over the buttons on a narrow page
    /// and beside them on a wide one, and the pane its height, right where the two layouts meet too.
    /// </summary>
    [WindowsTheory]
    [InlineData(390, true)]
    [InlineData(648, true)]
    [InlineData(649, false)]
    [InlineData(900, false)]
    public async Task TheUsage_KeepsItsRow_AndThePaneItsHeight_AsAReplyStarts(int width, bool above)
    {
        _backend.Snap = new WebSnapshot([], [], State() with { VoiceListen = "", VoiceSpeak = "" }, WebUiText.Words, null, new WebStatus(null, null, null, new WebUsage("1,046.0k / 1,048.6k", "100%", null)));
        if (await SignedInAsync("/", width) is not { } page)
        {
            return;
        }

        const string Compose = "document.querySelector('.compose').offsetHeight";
        const string Above = "document.getElementById('usage').getBoundingClientRect().bottom <= document.getElementById('send').getBoundingClientRect().top + 0.5";
        await page.WaitAsync("document.getElementById('usage').textContent !== ''", "the usage");
        Assert.True(await HiddenAsync(page, "status"));   // the usage alone shows no status row
        double height = (await page.EvalAsync(Compose)).GetDouble();
        Assert.Equal(above, (await page.EvalAsync(Above)).GetBoolean());
        double send = (await page.EvalAsync(LeftOf("send"))).GetDouble();

        Publish("state", Json(State(busy: true) with { VoiceListen = "", VoiceSpeak = "" }));
        PublishWhenStreaming(new WebEvent("status", () => JsonSerializer.Serialize(new WebStatus("pondering", 1_000, null, new WebUsage("1,046.0k / 1,048.6k", "100%", "1,110 tok/s")), WebUiJsonContext.Default.WebStatus)));
        await page.WaitAsync("!document.getElementById('stop').classList.contains('hidden') && document.getElementById('usage').textContent.endsWith('tok/s')", "■ and the speed");
        Assert.Equal(height, (await page.EvalAsync(Compose)).GetDouble());
        Assert.Equal(above, (await page.EvalAsync(Above)).GetBoolean());
        Assert.Equal(send, (await page.EvalAsync(LeftOf("send"))).GetDouble(), 1);
        Assert.True((await page.EvalAsync("(u => u.scrollWidth <= u.clientWidth)(document.getElementById('usage'))")).GetBoolean(), "whole");
        if (above)
        {
            // Its end on the rule's.
            Assert.Equal(0, (await page.EvalAsync("document.getElementById('usage').getBoundingClientRect().right - document.querySelector('.draft-box').getBoundingClientRect().right")).GetDouble(), 1);
        }
    }

    /// <summary>
    /// The eight buttons with ■ up (⏳ and 📣 since 2026-12-27), on one row at any width: they narrow by themselves, so ➤ never drops to a row of
    /// its own; 🔊 on stands on a circle, 🔈 off on none. Tab walks them in the order they stand.
    /// </summary>
    [WindowsTheory]
    [InlineData(250, 30)]
    [InlineData(280, 30)]
    [InlineData(320, 32)]
    [InlineData(359, 32)]
    [InlineData(360, 36)]
    [InlineData(390, 36)]
    [InlineData(900, 36)]
    public async Task TheEightButtons_StandOnOneRow_WithTheSpeakerOnItsCircle(int width, int circle)
    {
        _backend.Voice = new FakeWebVoice();   // 🔊's tap is told to the app
        _backend.Snap = new WebSnapshot([], [], State(busy: true) with { VoiceListen = "", VoiceSpeak = "" }, WebUiText.Words, null, new WebStatus("pondering", 12_000, null, new WebUsage("46.0k / 135.2k", "34%", "42 tok/s")));
        if (await SignedInAsync("/", width) is not { } page)
        {
            return;
        }

        await page.WaitAsync(BarButtons + ".map(b => b.id).join() === 'manage-button,attach,queue-button,prompts-button,speak,mic,usage,stop,send'", "the whole bar");
        Assert.Equal(1, (await page.EvalAsync("new Set(" + BarButtons + ".filter(b => b.id !== 'usage').map(b => Math.round(b.getBoundingClientRect().top))).size")).GetInt32());
        Assert.True((await page.EvalAsync(BarButtons + ".every(b => b.getBoundingClientRect().left >= 0 && b.getBoundingClientRect().right <= innerWidth) && document.documentElement.scrollWidth <= innerWidth")).GetBoolean());
        Assert.True((await page.EvalAsync("(r => r.every((b, i) => i === 0 || b.left >= r[i - 1].right - 0.5))(" + BarButtons + ".filter(b => b.id !== 'usage').map(b => b.getBoundingClientRect()))")).GetBoolean(), "none under another");
        Assert.True((await page.EvalAsync(BarButtons + ".every(b => b.tabIndex === 0)")).GetBoolean());   // no order of its own: Tab follows the markup's

        Assert.Equal("rgba(0, 0, 0, 0)", await ComputedAsync(page, "#speak", "backgroundColor"));
        await page.EvalAsync("document.getElementById('speak').click()");
        await page.WaitAsync("document.getElementById('speak').textContent === '🔊'", "🔊 on");
        Assert.NotEqual("rgba(0, 0, 0, 0)", await ComputedAsync(page, "#speak", "backgroundColor"));
        Assert.Equal("content-box", await ComputedAsync(page, "#speak", "backgroundClip"));
        string size = circle.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(size + "x" + size, await page.TextAsync("(e => { const s = getComputedStyle(e); return Math.round(e.clientWidth - parseFloat(s.paddingLeft) - parseFloat(s.paddingRight)) + 'x' + Math.round(e.clientHeight - parseFloat(s.paddingTop) - parseFloat(s.paddingBottom)); })(document.getElementById('speak'))"));
    }

    /// <summary>
    /// 🎤 while it listens stands on 🔊's own circle, still, and while its words are read too, and 🗂️ while its sheet is open (2026-12-26, the
    /// user's asks); idle both are bare.
    /// </summary>
    [WindowsFact]
    public async Task TheMicrophoneAndTheSheetsButton_StandOnTheSpeakersCircle_WhileOn()
    {
        var voice = new FakeWebVoice();
        if (await ListeningPageAsync(voice) is not var (page, _))
        {
            return;
        }

        const string Look = "(id => { const s = getComputedStyle(document.getElementById(id)); return [s.backgroundColor, s.backgroundClip, s.borderRadius, s.padding, s.borderTopWidth, s.animationName].join(); })";
        await page.EvalAsync("document.getElementById('speak').click()");
        await page.WaitAsync("document.getElementById('speak').textContent === '🔊'", "🔊 on");
        string circle = await page.TextAsync(Look + "('speak')");
        Assert.Equal("rgba(0, 0, 0, 0)", await ComputedAsync(page, "#mic", "backgroundColor"));

        // 🗂️ too, while its sheet is open.
        Assert.Equal("rgba(0, 0, 0, 0) false", await page.TextAsync("getComputedStyle(document.getElementById('manage-button')).backgroundColor + ' ' + document.getElementById('manage-button').getAttribute('aria-expanded')"));
        await OpenSheetAsync(page, onPrompts: false);
        Assert.Equal(circle, await page.TextAsync(Look + "('manage-button')"));
        Assert.Equal("true", await page.TextAsync("document.getElementById('manage-button').getAttribute('aria-expanded')"));
        await page.EvalAsync("document.getElementById('manage-button').click()");
        await page.WaitAsync(ManageHidden, "the sheet closed");
        Assert.Equal("rgba(0, 0, 0, 0)", await ComputedAsync(page, "#manage-button", "backgroundColor"));

        // ⏳ and 📣 too, one at a time (2026-12-27).
        foreach (string own in (string[])["queue", "prompts"])
        {
            await page.EvalAsync("document.getElementById('" + own + "-button').click()");
            await page.WaitAsync(ManageShown + " && document.getElementById('manage').dataset.tab === '" + own + "'", own + "'s panel");
            Assert.Equal(circle, await page.TextAsync(Look + "('" + own + "-button')"));
            Assert.Equal(own + "-button", await page.TextAsync("[...document.querySelectorAll('.draft-bar .manage-button.on')].map(b => b.id).join()"));
        }

        await page.EvalAsync("document.getElementById('prompts-button').click()");
        await page.WaitAsync(ManageHidden, "the panel closed");

        await StartedListenAsync(page, voice);
        Assert.Equal(circle, await page.TextAsync(Look + "('mic')"));
        await page.EvalAsync("listen.phase = 'transcribing'; paintVoice()");
        Assert.Equal(circle, await page.TextAsync(Look + "('mic')"));
    }

    [WindowsFact]
    public async Task Send_KeepsItsPlaceAsStopShows_AndTheListensCancelStandsThere()
    {
        var voice = new FakeWebVoice();
        if (await ListeningPageAsync(voice) is not var (page, _))
        {
            return;
        }

        double send = (await page.EvalAsync(LeftOf("send"))).GetDouble();
        Publish("state", Json(State(busy: true) with { VoiceListen = "", VoiceSpeak = "" }));
        await page.WaitAsync("!document.getElementById('stop').classList.contains('hidden')", "■");
        Assert.Equal(send, (await page.EvalAsync(LeftOf("send"))).GetDouble(), 1);

        await StartedListenAsync(page, voice);
        await page.WaitAsync("document.getElementById('send').classList.contains('hidden') && !document.getElementById('listen-cancel').classList.contains('hidden')", "listening");
        Assert.Equal(send, (await page.EvalAsync(LeftOf("listen-cancel"))).GetDouble(), 1);
        Assert.True((await page.EvalAsync(LeftOf("stop") + " < " + LeftOf("listen-cancel"))).GetBoolean());   // ■ beside it, a reply running
        Publish("state", Json(State() with { VoiceListen = "", VoiceSpeak = "" }));
        await page.WaitAsync("document.getElementById('stop').classList.contains('hidden')", "the reply done");
        Assert.Equal(send, (await page.EvalAsync(LeftOf("listen-cancel"))).GetDouble(), 1);
    }

    /// <summary>
    /// The page's rules are the theme's, under the header and around the draft, and the open tab wears the accent on no ground of its own, on Chat
    /// as on the tabs behind ☰.
    /// </summary>
    [WindowsTheory]
    [InlineData("/", "header.top nav > a.here")]
    [InlineData("/about", "header.top .tab-menu-button.here")]
    public async Task TheTopBar_ShowsTheOpenTabInTheAccent_OnTheRule(string path, string here)
    {
        _backend.Css = ":root { --accent: #010203; --rule-text: #0a0b0c; --rule-image: linear-gradient(90deg, #040506, #070809); }\n";
        _backend.Snap = new WebSnapshot([], [], State(), WebUiText.Words);
        if (await SignedInAsync(path) is not { } page)
        {
            return;
        }

        await page.WaitAsync("document.querySelector('" + here + "') !== null", "the open tab");
        Assert.Equal("rgb(1, 2, 3)", await ComputedAsync(page, here, "color"));
        Assert.Equal("rgba(0, 0, 0, 0)", await ComputedAsync(page, here, "backgroundColor"));
        Assert.Equal("0px", await ComputedAsync(page, "header.top", "borderBottomWidth"));
        const string Rule = "linear-gradient(90deg, rgb(4, 5, 6), rgb(7, 8, 9))";
        Assert.Equal(Rule, await page.TextAsync("getComputedStyle(document.querySelector('header.top'), '::after').backgroundImage"));
        if (path == "/")
        {
            Assert.Equal(Rule + "|" + Rule, await page.TextAsync("['::before', '::after'].map(p => getComputedStyle(document.querySelector('.draft-box'), p).backgroundImage).join('|')"));
            Assert.Equal("rgb(10, 11, 12)", await ComputedAsync(page, ".session-name", "color"));   // the name on it, in its color as the terminal's
        }
    }
}

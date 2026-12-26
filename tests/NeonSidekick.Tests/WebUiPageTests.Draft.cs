using System.Text.Json;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// The draft pane like the terminal's (2026-12-26, the user's pick: the box was 146 px wide on a 390 px phone with the buttons beside it) in
/// headless Edge: the line has the pane's whole width between two rules, its buttons in a bar under it, none under another at any width; the text
/// never runs under the ✕; ➤ keeps its place as ■ shows, the listen's ✕ standing there while it listens; the usage beside them drops the speed,
/// then the percent, and keeps the tokens. And the top bar over it: the open tab in the accent, no pill.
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

        await page.WaitAsync(BarButtons + ".map(b => b.id).join() === 'attach,mic,usage,stop,send'", "📎, 🎤, the usage, ■ and ➤");
        await SetDraftAsync(page, "Can you check the tests too, and then say what is left to do before the end of the day?");
        const string Clear = "(() => { const box = document.querySelector('.draft-box').getBoundingClientRect(), bar = document.querySelector('.draft-bar').getBoundingClientRect();"
            + " const shown = " + BarButtons + ".map(b => b.getBoundingClientRect());"
            + " return shown.every((r, i) => i === 0 || r.left >= shown[i - 1].right - 0.5) && shown.every(r => r.height >= 44 && r.left >= 0 && r.right <= innerWidth)"
            + " && bar.top >= box.bottom - 0.5 && document.documentElement.scrollWidth <= innerWidth; })()";
        await page.WaitAsync(Clear, "no button under another at " + width + " px",
            show: BarButtons + ".map(b => b.id + ' ' + Math.round(b.getBoundingClientRect().left) + '-' + Math.round(b.getBoundingClientRect().right)).join(', ')");
        int pane = Math.Min(width - 32, 868);   // main's text column
        Assert.Equal(pane, (await page.EvalAsync("Math.round(document.querySelector('.draft-box').getBoundingClientRect().width)")).GetInt32());
        Assert.True((await page.EvalAsync(Draft + ".getBoundingClientRect().width")).GetDouble() >= pane - 20, "the box beside › alone");
        Assert.True((await page.EvalAsync("parseFloat(getComputedStyle(" + Draft + ").paddingRight) >= document.getElementById('clear-draft').getBoundingClientRect().width")).GetBoolean(), "no text under the ✕");
        Assert.True((await page.EvalAsync(Draft + ".scrollHeight <= " + Draft + ".clientHeight")).GetBoolean(), "every wrapped row shown");
        // The tokens at any width, whole.
        Assert.StartsWith("46.0k / 135.2k", await page.TextAsync("document.getElementById('usage').textContent"));
        Assert.True((await page.EvalAsync("document.getElementById('usage').scrollWidth <= document.getElementById('usage').clientWidth")).GetBoolean());
    }

    [WindowsFact]
    public async Task TheUsage_DropsTheSpeed_ThenThePercent_AsItsRoomShrinks_AndTakesThemBack()
    {
        _backend.Snap = new WebSnapshot([], [], State(), WebUiText.Words, null, new WebStatus(null, null, null, new WebUsage("46.0k / 135.2k", "34%", "42 tok/s")));
        if (await SignedInAsync("/", width: 600) is not { } page)
        {
            return;
        }

        const string Usage = "document.getElementById('usage').textContent";
        await page.WaitAsync(Usage + " === '46.0k / 135.2k · 34% · 42 tok/s'", "all of it");
        Assert.True(await HiddenAsync(page, "status"));   // the usage alone shows no status row
        var seen = new List<string>();
        foreach (int room in (int[])[600, 200, 150, 110, 60, 600])
        {
            // The room itself set, whatever this machine's font makes of a page's width.
            await page.EvalAsync("(() => { const s = document.querySelector('.usage-slot'); s.style.flex = 'none'; s.style.width = '" + room.ToString(System.Globalization.CultureInfo.InvariantCulture) + "px'; })()");
            await page.EvalAsync("new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r))).then(() => true)");
            await Task.Delay(100);
            seen.Add(await page.TextAsync(Usage));
        }

        Assert.Equal(["46.0k / 135.2k · 34% · 42 tok/s", "46.0k / 135.2k · 34%", "46.0k / 135.2k", "46.0k / 135.2k · 34% · 42 tok/s"], seen.Where((s, i) => i == 0 || s != seen[i - 1]));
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
        _backend.Css = ":root { --accent: #010203; --rule-image: linear-gradient(90deg, #040506, #070809); }\n";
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
        }
    }
}

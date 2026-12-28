using System.Globalization;
using System.Text.Json;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// The rest of the chat page's fixes from the last-10 review (2026-12-26, its Batch 6), in headless Edge: the Favorites sheet and the usage card as
/// footer panels like the other two (Back, a question, the Video tab's jump, the floating buttons), what the Favorites sheet shows and clears, the
/// stream's own retry, the reading place over a reconnect, a fold's failed read, the pictures' loading slots, the status row's height, a delete the
/// view moved past, a listen on its way as the page hides, and a reading whose clips stop coming.
/// </summary>
public sealed partial class WebUiPageTests
{
    private const string HistoryState = "JSON.stringify(history.state)";

    private static WebFavoriteItem Favorite(string key, params string[] categories) => new(key, key + ".png", categories, null, false, "/favicon.svg", "/favicon.svg", "/favicon.svg");

    private static WebFavoritesView TwoFavorites() => new([new("cats", null, 1)], [Favorite("k1", "cats"), Favorite("k2")]);

    /// <summary>The page fails (503) every request to <c>__fail</c>'s path, counted in <c>__failed</c>.</summary>
    private static Task FailingFetchAsync(HeadlessPage page, string path) => page.EvalAsync(
        "(() => { const real = window.fetch; window.__failed = 0; window.__fail = '" + path + "'; window.fetch = (p, o) => window.__fail && String(p).startsWith(window.__fail) ? (window.__failed++, Promise.resolve(new Response('{}', { status: 503 }))) : real(p, o); })()");

    private static async Task OpenFavoritesAsync(HeadlessPage page, string ready = "document.querySelectorAll('.favorites-tile').length === 2")
    {
        await page.EvalAsync("openFavorites()");
        await page.WaitAsync(ready, "the Favorites sheet");
    }

    [WindowsTheory]
    [InlineData("openFavorites()", "favorites")]   // #31
    [InlineData("toggleUsage()", "usage-card")]    // #95
    public async Task Back_ClosesTheSheet_AndStaysOnThePage(string open, string id)
    {
        _backend.FavoritesView = TwoFavorites();
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        await page.EvalAsync(open);
        await page.WaitAsync("!document.getElementById('" + id + "').classList.contains('hidden')", "the panel");
        await page.EvalAsync("window.__here = true; history.back()");
        await page.WaitAsync("window.__here && document.getElementById('" + id + "').classList.contains('hidden')", "closed by Back, the page still here");
        Assert.Equal("null", await page.TextAsync(HistoryState));
    }

    [WindowsFact]
    public async Task OnePanelTakesAnothersPlace_AndItsHistoryEntry()
    {
        StripIds(1);
        _backend.FavoritesView = TwoFavorites();
        _backend.Snap = new WebSnapshot([], [], State(), WebUiText.Words, null, null, Strip(1, 1));
        if (await SignedInAsync("/") is not { } page)
        {
            return;
        }

        await page.WaitAsync("strip !== null", "the strip");
        double before = (await page.EvalAsync("history.length")).GetDouble();
        const string Open = "PanelNames.filter(panelOpen).join(' ') + ' ' + " + HistoryState;
        await OpenFavoritesAsync(page);
        Assert.Equal("favorites {\"favorites\":true}", await page.TextAsync(Open));
        await page.EvalAsync("toggleUsage()");
        await page.WaitAsync(Open + " === 'usage {\"usage\":true}'", "the usage card alone", show: Open);
        await page.EvalAsync("openDrawer()");
        Assert.Equal("drawer {\"drawer\":true}", await page.TextAsync(Open));
        await page.EvalAsync("document.getElementById('manage-button').click()");
        await page.WaitAsync(Open + " === 'manage {\"manage\":true}'", "the 🗂️ sheet alone", show: Open);
        await page.EvalAsync("openFavorites()");
        await page.WaitAsync(Open + " === 'favorites {\"favorites\":true}'", "Favorites alone", show: Open);
        Assert.Equal(before + 1, (await page.EvalAsync("history.length")).GetDouble());

        await page.EvalAsync("document.getElementById('favorites-close').click()");
        await page.WaitAsync(Open + " === ' null'", "its entry gone with it", show: Open);
    }

    [WindowsFact]
    public async Task AQuestion_ClosesFavorites_AndLeavesThePictureOverThem()   // #14
    {
        _backend.FavoritesView = TwoFavorites();
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        var ask = new WebAskView("a1", "yesno", "Allow?", null, null, null, [new WebChoice("y", "Yes")], null, null, null);
        await OpenFavoritesAsync(page);
        PublishAsks(ask);
        await page.WaitAsync("!favoritesOpen() && " + HistoryState + " === 'null'", "the sheet out of the question's way");

        PublishAsks();
        await page.WaitAsync("asks.length === 0", "answered");
        await OpenFavoritesAsync(page);
        await page.EvalAsync("document.querySelector('.favorites-tile').click()");
        PublishAsks(ask);
        await page.WaitAsync("!favoritesOpen()", "the sheet closed under the picture");
        Assert.False(await HiddenAsync(page, "overlay"));
        await page.EvalAsync("closeOverlay()");
        await page.WaitAsync("shown === null && " + HistoryState + " === 'null'", "the sheet's entry stepped over", show: HistoryState);
    }

    [WindowsFact]
    public async Task WithFavoritesOpen_NoJumpToTheVideoTab_AndNoFloatingButtons()   // #56, #99, #100
    {
        _backend.FavoritesView = TwoFavorites();
        _backend.Snap = new WebSnapshot([.. Enumerable.Range(1, 80).Select(n => new WebEntry(n, "user", "line " + n, null, null, false))], [], State(), WebUiText.Words);
        if (await SignedInAsync("/", width: 900) is not { } page)
        {
            return;
        }

        await page.WaitAsync("!toTopBtn.classList.contains('hidden')", "⤒ at the bottom");
        await page.EvalAsync("document.activeElement.blur()");
        Assert.False((await page.EvalAsync("Neon.watchBlocked()")).GetBoolean());
        await OpenFavoritesAsync(page);
        Assert.True((await page.EvalAsync("Neon.watchBlocked()")).GetBoolean());
        await page.WaitAsync("toTopBtn.classList.contains('hidden')", "⤒ away");
        await page.EvalAsync("closeFavorites()");
        await page.WaitAsync("!toTopBtn.classList.contains('hidden')", "⤒ back");
        Assert.True((await page.EvalAsync("+getComputedStyle(headerEl).zIndex > +getComputedStyle(document.querySelector('.floaters')).zIndex")).GetBoolean());
    }

    [WindowsFact]
    public async Task Favorites_NotRead_SaysSo_AndKeepsTheRowsItHad()   // #30
    {
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        await OpenFavoritesAsync(page, "document.getElementById('favorites-grid').textContent !== ''");
        Assert.Equal(WebUiText.Words.ManageReadFailed, await page.TextAsync("document.getElementById('favorites-grid').textContent"));

        _backend.FavoritesView = TwoFavorites();
        await page.EvalAsync("loadFavorites()");
        await page.WaitAsync("document.querySelectorAll('.favorites-tile').length === 2", "read");
        _backend.FavoritesView = null;
        await page.EvalAsync("loadFavorites()");
        await page.WaitAsync("!favoritesNote.classList.contains('hidden')", "the failure said");
        Assert.Equal(2, (await page.EvalAsync("document.querySelectorAll('.favorites-tile').length")).GetInt32());
    }

    [WindowsFact]
    public async Task ACategoryGoneWhileItsClearIsArmed_NeverClearsEveryFavorite()   // #86
    {
        _backend.FavoritesView = TwoFavorites();
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        await OpenFavoritesAsync(page);
        await page.EvalAsync("document.querySelectorAll('.favorites-tab')[1].click()");
        await page.EvalAsync("favoritesClear.click()");
        _backend.FavoritesView = new([], [Favorite("k1"), Favorite("k2")]);
        await page.EvalAsync("loadFavorites()");
        await page.WaitAsync("document.querySelectorAll('.favorites-tab').length === 1", "the category gone");
        Assert.False((await page.EvalAsync("favoritesClear.classList.contains('armed')")).GetBoolean());
        await page.EvalAsync("favoritesClear.click()");   // arms only
        await Task.Delay(200);
        Assert.Empty(_backend.FavoritesCleared);

        _backend.FavoritesView = TwoFavorites();
        await page.EvalAsync("Neon.disarm(); loadFavorites()");
        await page.WaitAsync("document.querySelectorAll('.favorites-tab').length === 2", "a category again");
        await page.EvalAsync("document.querySelectorAll('.favorites-tab')[1].click()");
        await page.EvalAsync("favoritesClear.click(); favoritesClear.click()");
        await WaitForAsync(() => !_backend.FavoritesCleared.IsEmpty);
        Assert.Equal(["cats"], _backend.FavoritesCleared);
    }

    [WindowsFact]
    public async Task ARedrawOfFavorites_KeepsTheKeyboardWhereItWas()   // #88
    {
        _backend.FavoritesView = TwoFavorites();
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        await OpenFavoritesAsync(page);
        await page.EvalAsync("(t => { t.focus(); t.click(); })(document.querySelectorAll('.favorites-tab')[1])");
        Assert.Equal("tab:cats", await page.TextAsync("document.activeElement.dataset.focus"));
        await page.EvalAsync("document.querySelectorAll('.favorites-tab')[0].click(); document.querySelectorAll('.favorites-tile')[1].focus()");
        await page.EvalAsync("loadFavorites()");
        await Task.Delay(300);
        Assert.Equal("picture:k2", await page.TextAsync("document.activeElement.dataset.focus"));
    }

    [WindowsFact]
    public async Task AFavoriteInTheFullView_IsNeverLive_AndOutlivesAReconnect()   // #94
    {
        _backend.FavoritesView = TwoFavorites();
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        await OpenFavoritesAsync(page);
        await page.EvalAsync("document.querySelector('.favorites-tile').click()");
        await page.WaitAsync("shown !== null", "the view");
        Assert.True(await HiddenAsync(page, "overlay-live"));
        int before = _backend.SnapshotPages.Count;
        await page.EvalAsync("reconnect()");
        await UntilAsync(() => _backend.SnapshotPages.Count > before, "the reconnect");
        await Task.Delay(300);
        Assert.False(await HiddenAsync(page, "overlay"));
    }

    [WindowsFact]
    public async Task AStreamClosedForGood_IsOpenedAgain()   // #48
    {
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        int before = _backend.SnapshotPages.Count;
        await page.EvalAsync("(() => { const closed = source; closed.close(); closed.onerror(); })()");   // as an answer that isn't a stream leaves it
        await UntilAsync(() => _backend.SnapshotPages.Count > before, "a stream of the page's own trying");
        await page.WaitAsync("source.readyState === 1", "connected");
    }

    [WindowsFact]
    public async Task AReconnect_KeepsTheReadingPlace_UnlessThatLineIsAnother()   // #50
    {
        WebEntry[] Lines(string word) => [.. Enumerable.Range(1, 80).Select(n => new WebEntry(n, "user", word + " " + n, null, null, false))];
        _backend.Snap = new WebSnapshot(Lines("line"), [], State(), WebUiText.Words);
        if (await SignedInAsync("/", width: 900) is not { } page)
        {
            return;
        }

        await page.WaitAsync("entries.size === 80 && nearBottom()", "at the bottom");
        await page.EvalAsync("window.scrollTo(0, 700)");
        const string Top = "topEntry().textContent + ' ' + Math.round(topEntry().getBoundingClientRect().top)";
        string at = await page.TextAsync(Top);
        async Task AgainAsync()
        {
            int before = _backend.SnapshotPages.Count;
            await page.EvalAsync("window.__old = entries.get(1).el; reconnect()");
            await UntilAsync(() => _backend.SnapshotPages.Count > before, "the reconnect");
            await page.WaitAsync("entries.size === 80 && entries.get(1).el !== window.__old", "drawn again");
        }

        await AgainAsync();
        Assert.Equal(at, await page.TextAsync(Top));
        Assert.False((await page.EvalAsync("nearBottom()")).GetBoolean());

        // The app started again: the same numbers, another conversation.
        _backend.Snap = _backend.Snap with { Entries = Lines("other") };
        await AgainAsync();
        Assert.True((await page.EvalAsync("nearBottom()")).GetBoolean());
    }

    [WindowsFact]
    public async Task AFoldNotRead_SaysSo_AndAsksAgainWhenOpenedAgain()   // #51
    {
        _backend.Entries[1] = new WebEntry(1, "thinking", "the whole thought", null, null, false) { Summary = "s", Ended = true };
        _backend.Snap = new WebSnapshot([new WebEntry(1, "thinking", "", null, null, false) { Summary = "s", Ended = true, Deferred = true }], [], State(), WebUiText.Words);
        if (await SignedInAsync("/") is not { } page)
        {
            return;
        }

        const string Fold = "document.querySelector('.think-fold')";
        await page.WaitAsync("!!" + Fold, "the fold");
        await FailingFetchAsync(page, "/api/entry/");
        await page.EvalAsync(Fold + ".open = true");
        await page.WaitAsync(Fold + ".textContent.includes(" + JsonSerializer.Serialize(WebUiText.Words.ManageReadFailed) + ")", "the failure said", show: Fold + ".textContent");
        await page.EvalAsync("window.__fail = null; " + Fold + ".open = false");
        await Task.Delay(100);
        await page.EvalAsync(Fold + ".open = true");
        await page.WaitAsync(Fold + ".textContent === 'sthe whole thought'", "read the second time", show: Fold + ".textContent");
    }

    [WindowsFact]
    public async Task PicturesLoad_AfterAResetWithEverySlotTaken()   // #91
    {
        _backend.Snap = new WebSnapshot([PictureEntry(1, 5)], [], State(), WebUiText.Words);
        if (await SignedInAsync("/") is not { } page)
        {
            return;
        }

        const string Img = "document.querySelector('.tile img')";
        await page.WaitAsync("!!" + Img + " && !!" + Img + ".getAttribute('src')", "the picture");
        Assert.Equal("eager", await page.TextAsync(Img + ".loading"));   // never put off once it holds a slot
        await page.EvalAsync("window.__old = " + Img + "; loadingPictures = MaxLoads; reconnect()");   // three that will never end
        await page.WaitAsync("!!" + Img + " && " + Img + " !== window.__old && !!" + Img + ".getAttribute('src')", "the new one loads");
        await page.WaitAsync("loadingPictures === 0", "no slot kept or given twice");
    }

    [WindowsFact]
    public async Task TheLastLine_StaysInView_AsTheStatusRowComes()   // #58
    {
        _backend.Snap = new WebSnapshot([.. Enumerable.Range(1, 80).Select(n => new WebEntry(n, "user", "line " + n, null, null, false))], [], State(), WebUiText.Words);
        if (await SignedInAsync("/") is not { } page)
        {
            return;
        }

        const string Below = "Math.round(document.documentElement.scrollHeight - innerHeight - scrollY)";
        await page.WaitAsync("entries.size === 80 && " + Below + " <= 1", "at the bottom", show: Below);
        double height = (await page.EvalAsync("footerEl.offsetHeight")).GetDouble();
        PublishWhenStreaming(new WebEvent("status", () => JsonSerializer.Serialize(new WebStatus("thinking", 0, null, null), WebUiJsonContext.Default.WebStatus)));
        await page.WaitAsync("footerEl.offsetHeight > " + height.ToString(CultureInfo.InvariantCulture), "the row");
        Assert.InRange((await page.EvalAsync(Below)).GetDouble(), -1, 1);
    }

    [WindowsFact]
    public async Task ADelete_LeavesTheViewOnThePictureMovedTo()   // #37
    {
        _backend.Snap = new WebSnapshot([.. Enumerable.Range(1, 5).Select(n => new WebEntry(n, "picture", "p" + n, null, null, false,
            [new WebPicture(n, "p" + n, "/favicon.svg", "/favicon.svg", "/favicon.svg", 64, 64, false, Key: "k" + n, Deletable: true)]))], [], State(), WebUiText.Words);
        if (await BoxPageKeptAsync() is not { } page)
        {
            return;
        }

        await page.EvalAsync("openOverlay(4); window.__hold = '/api/picture/delete'; 0");
        await page.WaitAsync("pictureReady", "its picture shown");
        await page.EvalAsync("pressDelete(); pressDelete(); 0");
        await page.WaitAsync("window.__held.length === 1", "the delete");
        await page.EvalAsync("step(1)");
        Assert.Equal("p3", await page.TextAsync("shown.list[shown.at].name"));
        await page.EvalAsync("window.__held[0].go()");
        await page.WaitAsync("shown.list.length === 4", "deleted");
        Assert.Equal("p3 p3", await page.TextAsync("shown.list[shown.at].name + ' ' + overlayName.textContent"));

        // The one shown deleted: the next older takes its place.
        await page.WaitAsync("pictureReady", "its picture shown");
        await page.EvalAsync("window.__hold = null; pressDelete(); pressDelete(); 0");
        await page.WaitAsync("shown.list.length === 3", "deleted too");
        Assert.Equal("p2 p2", await page.TextAsync("shown.list[shown.at].name + ' ' + overlayName.textContent"));
    }

    /// <summary>The page on the snapshot as set, its requests held on demand (<see cref="HoldFetch"/>).</summary>
    private async Task<HeadlessPage?> BoxPageKeptAsync()
    {
        if (await SignedInAsync("/") is not { } page)
        {
            return null;
        }

        await page.WaitAsync("state !== null && entries.size > 0", "the snapshot");
        await page.EvalAsync(HoldFetch);
        return page;
    }

    private const string HidePage = "(() => { Object.defineProperty(document, 'hidden', { configurable: true, get: () => window.__hidden === true }); window.__hidden = true; document.dispatchEvent(new Event('visibilitychange')); window.dispatchEvent(new PageTransitionEvent('pagehide')); window.__hidden = false; })()";

    [WindowsTheory]   // 2026-12-27, the last-10 review's #12
    [InlineData(true)]
    [InlineData(false)]   // the browser still asks for the microphone: nothing was said
    public async Task HidingThePage_AfterTheSecondTap_BeforeTheStartIsAnswered_SendsWhatWasSaid(bool allowed)
    {
        var voice = new FakeWebVoice();
        if (await ListeningPageAsync(voice) is not var (page, _))
        {
            return;
        }

        await page.EvalAsync(HoldFetch);
        await page.EvalAsync("window.__hold = '/api/voice/start'; document.getElementById('mic').click(); 0");
        await page.WaitAsync("window.__mic.pending.length === 1", "the microphone asked for");
        if (allowed)
        {
            await page.EvalAsync("window.__mic.allow()");
            await page.WaitAsync("window.__held.length === 1", "the start on its way");
        }

        await page.EvalAsync("document.getElementById('mic').click()");
        await page.WaitAsync("listen !== null && listen.finishWanted", "the second tap");
        await page.EvalAsync(HidePage);
        if (!allowed)
        {
            await page.WaitAsync("listen === null", "ended");
            return;
        }

        await page.EvalAsync("window.__hold = null; window.__held[0].go(); 0");
        await UntilAsync(() => voice.Ends.Any(e => e.How == "finish"), "sent");
        Assert.DoesNotContain(voice.Ends, e => e.How == "cancel");
    }

    [WindowsFact]
    public async Task HidingThePage_EndsAListenStillListening_NotOneOnItsWay()   // #27
    {
        var voice = new FakeWebVoice();
        if (await ListeningPageAsync(voice) is not var (page, id))
        {
            return;
        }

        string first = await StartedListenAsync(page, voice);
        await page.EvalAsync("document.getElementById('mic').click()");
        await UntilAsync(() => voice.Ends.Any(e => e.How == "finish"), "sent");
        await page.EvalAsync(HidePage);
        await Task.Delay(200);
        Assert.DoesNotContain(voice.Ends, e => e.How == "cancel");
        PublishVoicePhase(id, first, "sent");
        await page.WaitAsync("listen === null", "it went");

        await StartedListenAsyncAgain(page, voice);
        await page.EvalAsync(HidePage);
        await UntilAsync(() => voice.Ends.Any(e => e.How == "cancel"), "one still listening canceled");
    }

    [WindowsFact]
    public async Task ASlowBacklog_GoesUpWhole_BeforeTheListenIsFinished()   // #36
    {
        var voice = new FakeWebVoice();
        if (await ListeningPageAsync(voice) is not var (page, _))
        {
            return;
        }

        await StartedListenAsync(page, voice);
        await page.EvalAsync(HoldFetch);
        await page.EvalAsync("window.__hold = '/api/voice/chunk'; for (let i = 0; i < 6; i++) listen.frames.push(new ArrayBuffer(8)); pumpChunks(listen); 0");
        await page.WaitAsync("window.__held.length === 1", "the first held");
        await page.EvalAsync("document.getElementById('mic').click()");
        await Task.Delay(2600);
        Assert.DoesNotContain(voice.Ends, e => e.How == "finish");
        await page.EvalAsync("window.__hold = null; window.__held[0].go(); 0");
        await UntilAsync(() => voice.Ends.Any(e => e.How == "finish"), "finished once all was up");
        Assert.True(voice.Chunks.Count >= 6, voice.Chunks.Count + " chunks");
    }

    [WindowsFact]
    public async Task ClipsThatStopComing_LetTheReadingRest_AndTheNextCarriesItOn()   // #42
    {
        var voice = new FakeWebVoice();
        if (await SpeakingPageAsync(voice) is not var (page, id))
        {
            return;
        }

        voice.Clips[(id, VoiceTurn, 0)] = new byte[4800];
        voice.Clips[(id, VoiceTurn, 1)] = new byte[4800];
        await FailingFetchAsync(page, "/api/voice/clip");
        await page.EvalAsync("(() => { const real = Date.now; window.__ahead = 0; Date.now = () => real() + window.__ahead; })()");
        AnnounceClip(id, 0, 4800);
        await page.WaitAsync("window.__failed >= 2 && speechOwed()", "asked again");
        await page.EvalAsync("window.__ahead = 6000");
        await page.WaitAsync("!speechOwed()", "nothing owed");
        double asked = (await page.EvalAsync("window.__failed")).GetDouble();
        await Task.Delay(700);
        Assert.Equal(asked, (await page.EvalAsync("window.__failed")).GetDouble());

        await page.EvalAsync("window.__fail = null");
        AnnounceClip(id, 1, 4800);
        await page.WaitAsync("window.__voice.clips() === 2", "the first clip and the second");
        Assert.Equal([0L, 1L], voice.ClipGets.Select(g => g.N));
    }
}

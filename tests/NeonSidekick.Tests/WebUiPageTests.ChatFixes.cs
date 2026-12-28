using System.Text.Json;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// Chat and its 🗂️ sheet, from the last-10 review of 2026-12-28 (its #4, #5, #7, #18, #33, #34, #36, #37, #39, #46, #55, #58-#62, #65, #70, #71), in
/// headless Edge: the reply's last lines stay in view under a question, a picture is acted on once it is the one seen, a reconnect keeps what was
/// open, and nothing of one profile stands under another.
/// </summary>
public sealed partial class WebUiPageTests
{
    private const string AtEnd = "document.body.scrollHeight - innerHeight - scrollY < 2";

    private static WebAskView YesNo(string id, string? body = null) => new(id, "yesno", "Allow " + id + "?", body, null, null, [new WebChoice("y", "Yes"), new WebChoice("n", "No")], null, null, null);

    private static WebAskView LongPick(string id) =>
        new(id, "pick", "Model", null, null, null, [], null, null, null, [.. Enumerable.Range(0, 60).Select(n => new WebPickItem("i" + n, "model " + n))], "i40");

    private static WebEntry[] UserLines(int count, long from = 1) => [.. Enumerable.Range(0, count).Select(n => new WebEntry(from + n, "user", "line " + (from + n), null, null, false))];

    private async Task ReconnectAsync(HeadlessPage page)
    {
        await page.EvalAsync("window.__oldLog = logEl.firstElementChild; reconnect(); 0");
        await page.WaitAsync("logEl.firstElementChild && logEl.firstElementChild !== window.__oldLog", "the transcript drawn again");
        await Task.Delay(150);
    }

    // ── The end of the page (#4, #62) ──

    [WindowsTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheRepliesLastLine_StaysOverAQuestion_AndTheWaitingLines_ButAReaderIsLeftWhereTheyAre(bool atEnd)
    {
        _backend.Snap = new WebSnapshot(UserLines(80), [], State(), WebUiText.Words);
        if (await SignedInAsync("/") is not { } page)
        {
            return;
        }

        await page.WaitAsync("entries.size === 80 && " + AtEnd, "at the end");
        if (!atEnd)
        {
            await page.EvalAsync("window.scrollTo(0, 500)");
        }

        double before = (await page.EvalAsync("scrollY")).GetDouble();
        int foot = (await page.EvalAsync("footerEl.offsetHeight")).GetInt32();
        PublishAsks(YesNo("a1", string.Join(" ", Enumerable.Repeat("why it asks", 60))));
        await page.WaitAsync("footerEl.offsetHeight > " + foot + " + 100", "the question's card");
        await Task.Delay(150);
        if (atEnd)
        {
            Assert.True((await page.EvalAsync(AtEnd)).GetBoolean());

            // A line that comes in the same moment as a card that grew the footer, before the page was laid out again.
            await page.EvalAsync("renderAsks([]); applyState({ ...state, queued: ['one', 'two', 'three', 'four', 'five', 'six', 'seven'] }); append({ seq: 900, kind: 'user', text: 'the last' }); 0");
            await Task.Delay(150);
            Assert.True((await page.EvalAsync(AtEnd)).GetBoolean());
        }
        else
        {
            Assert.Equal(before, (await page.EvalAsync("scrollY")).GetDouble());
        }
    }

    /// <summary>With the browser's own scroll anchoring, and without it, as in Safari.</summary>
    [WindowsTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFoldReadLate_KeepsThePlace_AndOneOpenedByHandStaysWhereItWasOpened(bool anchored)
    {
        string thought = string.Join("\n", Enumerable.Range(1, 60).Select(n => "thought " + n));
        _backend.Entries[41] = new WebEntry(41, "thinking", thought, null, null, false) { Summary = "s", Ended = true };
        _backend.Snap = new WebSnapshot([.. UserLines(40), new WebEntry(41, "thinking", "", null, null, false) { Summary = "s", Ended = true, Deferred = true }, .. UserLines(40, 42)], [], State(), WebUiText.Words);
        if (await SignedInAsync("/") is not { } page)
        {
            return;
        }

        const string Read = "document.querySelector('.think-body').textContent.length > 100";
        await page.WaitAsync("entries.size === 81 && " + AtEnd, "at the end");
        if (!anchored)
        {
            await page.EvalAsync("document.documentElement.style.overflowAnchor = document.body.style.overflowAnchor = 'none'");
        }

        await page.EvalAsync("document.querySelector('.think-fold').scrollIntoView({ block: 'center', behavior: 'instant' }); window.__y = scrollY; document.querySelector('.think-fold').open = true");
        await page.WaitAsync(Read, "read");
        Assert.Equal((await page.EvalAsync("window.__y")).GetDouble(), (await page.EvalAsync("scrollY")).GetDouble());

        // Every fold open: a reconnect's are read late, at the end of the page.
        await page.EvalAsync("document.querySelector('.think-fold').open = false; window.scrollTo(0, 99999); expandBtn.click()");
        await ReconnectAsync(page);
        await page.WaitAsync(Read, "read again");
        await Task.Delay(100);
        Assert.True((await page.EvalAsync(AtEnd)).GetBoolean());

        // Read again while the reader is some lines under it: those lines stay where they are.
        await page.EvalAsync(HoldFetch);
        await page.EvalAsync("window.__hold = '/api/entry/'; 0");
        await ReconnectAsync(page);
        await page.WaitAsync("window.__held.length === 1", "its read out");
        const string Line60 = "Math.round(entries.get(60).el.getBoundingClientRect().top)";
        await page.EvalAsync("entries.get(60).el.scrollIntoView({ block: 'center', behavior: 'instant' }); window.__at = " + Line60);
        Assert.True((await page.EvalAsync("document.querySelector('.think-fold').getBoundingClientRect().bottom < 0")).GetBoolean());
        await page.EvalAsync("window.__hold = null; window.__held[0].go(); 0");
        await page.WaitAsync(Read, "read under the reader");
        await Task.Delay(200);
        Assert.InRange((await page.EvalAsync(Line60 + " - window.__at")).GetDouble(), -2, 2);
    }

    /// <summary>The review of the fixes: a fold opened by hand far down a tall block grows under the finger, the page unmoved.</summary>
    [WindowsFact]
    public async Task AFoldOpenedByHand_LowInATallBlock_StaysUnderTheFinger()
    {
        _backend.Entries[41] = new WebEntry(41, "thinking", string.Join("\n", Enumerable.Range(1, 60).Select(n => "thought " + n)), null, null, false) { Summary = "s", Ended = true };
        _backend.Snap = new WebSnapshot([.. UserLines(40), new WebEntry(41, "thinking", "", null, null, false) { Summary = "s", Ended = true, Deferred = true }, .. UserLines(40, 42)], [], State(), WebUiText.Words);
        if (await SignedInAsync("/") is not { } page)
        {
            return;
        }

        const string Fold = "document.querySelector('.think-fold')";
        await page.WaitAsync("entries.size === 81 && " + AtEnd, "at the end");
        await page.EvalAsync("(() => { const tall = document.createElement('div'); tall.style.height = '1500px'; const f = " + Fold + "; f.parentElement.insertBefore(tall, f); "
            + "f.scrollIntoView({ block: 'center', behavior: 'instant' }); window.__top = f.getBoundingClientRect().top; f.open = true; })()");
        Assert.True((await page.EvalAsync(Fold + ".closest('.entry').getBoundingClientRect().top < 0")).GetBoolean());
        await page.WaitAsync("document.querySelector('.think-body').textContent.length > 100", "read");
        await Task.Delay(100);
        Assert.InRange((await page.EvalAsync(Fold + ".getBoundingClientRect().top - window.__top")).GetDouble(), -2, 2);
    }

    // ── Questions and usage (#5, #7, #33, #65) ──

    [WindowsFact]
    public async Task ANewQuestionInAnothersPlace_SendsFavoritesAway()
    {
        _backend.FavoritesView = TwoFavorites();
        _backend.Snap = new WebSnapshot([], [YesNo("a1")], State(), WebUiText.Words);
        if (await SignedInAsync("/") is not { } page)
        {
            return;
        }

        await page.WaitAsync("asks.length === 1", "the first question");
        await OpenFavoritesAsync(page);
        PublishAsks(YesNo("a1"));
        await Task.Delay(200);
        Assert.True((await page.EvalAsync("favoritesOpen()")).GetBoolean());   // the same one: nothing new
        PublishAsks(YesNo("b1"));
        await page.WaitAsync("!favoritesOpen()", "the new question in sight");
    }

    [WindowsFact]
    public async Task TheUsageCard_StaysAwayFromAQuestionThatCameMeanwhile_AndAFailedReadSaysSo()
    {
        _backend.Card = UsageCard(30);
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        await page.EvalAsync("window.__hold = '/api/usage'; toggleUsage(); 0");
        await page.WaitAsync("window.__held.length === 1", "its read");
        PublishAsks(YesNo("a1"));
        await page.WaitAsync("asks.length === 1", "the question");
        await page.EvalAsync("window.__held[0].go(); 0");
        await Task.Delay(300);
        Assert.False((await page.EvalAsync("usageOpen()")).GetBoolean());

        await page.EvalAsync("window.__held.length = 0; toggleUsage(); 0");
        await page.WaitAsync("window.__held.length === 1", "a second read");
        await page.EvalAsync("window.__held[0].cut(); 0");
        await page.WaitAsync(MessageLine + " === " + JsonSerializer.Serialize(WebUiText.Words.ManageReadFailed), "why nothing opened", show: MessageLine);
    }

    [WindowsFact]
    public async Task APickList_StaysWhereItWasScrolled_AsAnotherQuestionComes()
    {
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        const string List = "document.querySelector('.pick-list')";
        const string CurrentSeen = "(c => { const r = c.getBoundingClientRect(), l = " + List + ".getBoundingClientRect(); return r.top >= l.top && r.bottom <= l.bottom; })(document.querySelector('.pick-item.current'))";
        PublishAsks(LongPick("p1"));
        await page.WaitAsync("!!" + List + " && " + CurrentSeen, "the row in use in view");
        await page.EvalAsync(List + ".scrollTop = 35");
        await Task.Delay(100);
        PublishAsks(LongPick("p1"), YesNo("a1"));
        await page.WaitAsync("asks.length === 2", "another question");
        await Task.Delay(100);
        Assert.Equal(35, (await page.EvalAsync(List + ".scrollTop")).GetDouble());
        PublishAsks();
        await page.WaitAsync("pickPlaces.size === 0", "forgotten with its card");
    }

    // ── The picture (#55, #60, #61) ──

    [WindowsFact]
    public async Task APictureNotYetSeen_IsNeitherDeletedNorMarked()
    {
        if (await KeyedStripOverlayAsync(3, null, 3, 2, 1) is not { } page)
        {
            return;
        }

        await page.WaitAsync("pictureReady", "the picture");
        await page.EvalAsync("step(1); pressDelete(); pressDelete(); pressFavorite(); 0");   // before the next one can have loaded
        Assert.Equal("hidden", await page.TextAsync("overlayEl.classList.contains('loading') ? getComputedStyle(overlayImg).visibility : 'hidden'"));
        await Task.Delay(200);
        Assert.False((await page.EvalAsync(DeleteArmed)).GetBoolean());
        Assert.Empty(_backend.Deleted);
        await page.WaitAsync("pictureReady && getComputedStyle(overlayImg).visibility === 'visible'", "seen");

        // One that loads in neither size counts as shown: its 🗑️ works.
        await page.EvalAsync("(p => { p.mid = '/gone.png'; p.full = '/gone-too.png'; })(shown.list[2]); step(1); 0");
        Assert.False((await page.EvalAsync("pictureReady")).GetBoolean());
        await page.WaitAsync("pictureReady", "given up on");
        await page.EvalAsync("pressDelete(); 0");
        await page.WaitAsync(DeleteArmed, "armed");
    }

    [WindowsFact]
    public async Task ASwipeOverAZoomedPicture_LooksAround()
    {
        if (await KeyedStripOverlayAsync(3, null, 3, 2, 1) is not { } page)
        {
            return;
        }

        const string Swipe = "(() => { const at = x => new Touch({ identifier: 1, target: overlayImg, clientX: x, clientY: 200 });"
            + " overlayImg.dispatchEvent(new TouchEvent('touchstart', { bubbles: true, touches: [at(300)], changedTouches: [at(300)] }));"
            + " overlayImg.dispatchEvent(new TouchEvent('touchend', { bubbles: true, touches: [], changedTouches: [at(100)] })); })()";
        await page.EvalAsync("(v => Object.defineProperty(v, 'scale', { configurable: true, get: () => window.__scale || 1 }))(window.visualViewport); window.__scale = 2");
        await page.EvalAsync(Swipe);
        Assert.Equal("pic-3.png", await page.TextAsync(OverlayName));
        await page.EvalAsync("window.__scale = 1");
        await page.EvalAsync(Swipe);
        Assert.Equal("pic-2.png", await page.TextAsync(OverlayName));
    }

    [WindowsFact]
    public async Task AReconnect_KeepsThePictureAndTheFoldsOpen_OneThatIsGoneCloses()
    {
        WebDiff diff = new("a.cs", [new("+", 1, "one"), new("+", 2, "two")], null, 2, "2 lines");
        WebEntry[] Lines(params int[] pictures) =>
        [
            new(1, "thinking", "the thought", null, null, false) { Summary = "s1", Ended = true },
            new(2, "notice", "edited", null, null, false) { Diff = diff },
            new(3, "thinking", "another", null, null, false) { Summary = "s3", Ended = true },
            .. pictures.Select(id => KeyedEntry(id, id)),
        ];
        _backend.Snap = new WebSnapshot(Lines(11, 12, 13), [], State(), WebUiText.Words);
        if (await SignedInAsync("/") is not { } page)
        {
            return;
        }

        await page.WaitAsync("entries.size === 6", "the lines");
        await page.EvalAsync("document.querySelectorAll('.think-fold')[0].open = true; document.querySelector('.diff-fold').open = true; openOverlay(12); 0");
        await page.WaitAsync("shown !== null && pictureReady", "the picture");
        await ReconnectAsync(page);
        Assert.Equal("talk-12.png true", await page.TextAsync(OverlayName + " + ' ' + (shown !== null)"));
        Assert.Equal("true true false", await page.TextAsync("[...document.querySelectorAll('.think-fold, .diff-fold')].map(d => d.open).join(' ')"));

        // Another run's transcript, the same numbers: that picture is no longer there, and its neighbor isn't shown for it.
        _backend.Snap = _backend.Snap with { Entries = Lines(11, 13) };
        await ReconnectAsync(page);
        await page.WaitAsync("shown === null", "closed");
        Assert.Equal("true true false", await page.TextAsync("[...document.querySelectorAll('.think-fold, .diff-fold')].map(d => d.open).join(' ')"));

        // A new conversation's reset closes it as before.
        await page.EvalAsync("openOverlay(13); 0");
        Publish("reset", "{}");
        await page.WaitAsync("shown === null", "closed by the reset");
    }

    // ── The message box (#59, #70, #71) ──

    [WindowsFact]
    public async Task ASecondEnter_WaitsForTheFirstMessage()
    {
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        await page.EvalAsync("window.__hold = '/api/send'");
        await SetDraftAsync(page, "first");
        await BoxKeyAsync(page, "Enter");
        await page.WaitAsync("window.__held.length === 1", "its post");
        await SetDraftAsync(page, "first second");
        await BoxKeyAsync(page, "Enter");
        await Task.Delay(150);
        Assert.Equal(1, (await page.EvalAsync("window.__held.length")).GetInt32());
        await page.EvalAsync("window.__hold = null; window.__held[0].go(); 0");
        await page.WaitAsync(Draft + ".value === 'second'", "the rest alone", show: Draft + ".value");
        await BoxKeyAsync(page, "Enter");
        await WaitForAsync(() => _backend.Sent.Count == 2);
        Assert.Equal(["first", "second"], _backend.Sent.Select(s => s.Text));
        Assert.Equal("send", await page.TextAsync(Draft + ".enterKeyHint"));   // a desktop's Enter sends
    }

    [WindowsFact]
    public async Task AnotherProfile_LeavesNoneOfTheOneBeforesDrafts()
    {
        _backend.HistoryLines.Add("the first profile's line");
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        await page.EvalAsync("readHistory()");
        await page.WaitAsync("msgHistory.lines.length === 1", "its lines");
        await SetDraftAsync(page, "a private plan");
        await page.EvalAsync("clearBtn.click()");
        await page.WaitAsync("!!" + UndoButton, "Undo");
        _backend.HistoryLines.Clear();
        _backend.HistoryLines.Add("the second's");
        Publish("state", Json(State() with { Profile = "p2" }));
        await page.WaitAsync("msgHistory.lines.join() === " + JsonSerializer.Serialize("the second's") + " && msgHistory.cleared.length === 0 && !" + UndoButton, "nothing of the first's", show: "JSON.stringify(msgHistory)");
        await BoxKeyAsync(page, "ArrowUp");
        await page.WaitAsync(Draft + ".value === " + JsonSerializer.Serialize("the second's"), "the new profile's line");

        // The same profile again: the standing Undo stays.
        await SetDraftAsync(page, "typed here");
        await page.EvalAsync("clearBtn.click()");
        Publish("state", Json(State(busy: true) with { Profile = "p2" }));
        await page.WaitAsync("state.busy", "a state");
        Assert.True((await page.EvalAsync("!!" + UndoButton)).GetBoolean());
    }

    // ── Voice (#39) ──

    [WindowsFact]
    public async Task ProgressReports_StopWhileTheAppIsOutOfReach_AndGoOnWithTheNextClip()
    {
        var voice = new FakeWebVoice();
        if (await SpeakingPageAsync(voice) is not var (page, id))
        {
            return;
        }

        voice.Clips[(id, VoiceTurn, 0)] = new byte[WebAudioPlayback.ClipBytes];
        voice.Clips[(id, VoiceTurn, 1)] = new byte[WebAudioPlayback.ClipBytes];
        AnnounceClip(id, 0, WebAudioPlayback.ClipBytes);
        await page.WaitAsync("window.__voice.clips() === 1", "the clip scheduled");
        await FailingFetchAsync(page, "/api/voice/played");
        await page.EvalAsync("window.__voice.advance(0.3)");
        await page.WaitAsync("window.__failed > 0 && speech.unheardSince > 0", "a report lost");
        await page.EvalAsync("speech.unheardSince -= ClipGiveUpMs + 1000");
        await page.WaitAsync("speech.timer === 0", "given up on");
        int asked = (await page.EvalAsync("window.__failed")).GetInt32();
        await Task.Delay(800);
        Assert.Equal(asked, (await page.EvalAsync("window.__failed")).GetInt32());

        await page.EvalAsync("window.__fail = null");
        AnnounceClip(id, 1, WebAudioPlayback.ClipBytes);
        await UntilAsync(() => voice.Played.Any(p => p.Offset > 0), "reported again");
    }

    // ── The keyboard (#34, #36) ──

    [WindowsFact]
    public async Task TheKeyboard_StaysOnAChip_AStripPictureAndACategory_AsTheyAreDrawnAgain()
    {
        _backend.FavoritesView = TwoFavorites();
        StripIds(3, 2, 1);
        _backend.Snap = new WebSnapshot([], [], State(), WebUiText.Words, null, null, KeyedStrip(null, 3, 2, 1), Chips: [new("c1", "picture", "1 × 1"), new("c2", "picture", "2 × 2"), new("c3", "picture", "3 × 3")]);
        if (await SignedInAsync("/", width: 900) is not { } page)
        {
            return;
        }

        const string Remove = "document.querySelectorAll('.chip-remove')";
        await page.WaitAsync(Remove + ".length === 3", "the chips");
        await FocusOnAsync(page, Remove + "[1]");
        await page.EvalAsync("drawChips()");
        Assert.True((await page.EvalAsync("document.activeElement === " + Remove + "[1]")).GetBoolean());
        await page.EnterAsync();
        await page.WaitAsync(Remove + ".length === 2 && document.activeElement === " + Remove + "[1]", "on to the next one's ✕", show: Focused);
        await page.EnterAsync();
        await page.EnterAsync();
        await page.WaitAsync(Remove + ".length === 0 && document.activeElement.id === 'attach'", "📎 after the last", show: Focused);

        await page.EvalAsync("openDrawer(); document.querySelector('.strip-tile[data-id=\"2\"]').focus(); 0");
        Publish("strip", JsonSerializer.Serialize(KeyedStrip(null, 4, 3, 2, 1), WebUiJsonContext.Default.WebStrip));
        await page.WaitAsync("document.querySelectorAll('.strip-tile').length === 4 && document.activeElement.dataset.id === '2'", "the same tile", show: Focused);

        await page.EvalAsync("shown = { list: [{ id: 1, name: 'x', key: 'k1', markable: true, mid: '/favicon.svg', full: '/favicon.svg' }], at: 0 }; overlayEl.classList.remove('hidden'); favoriteMarks = { keys: [], categories: ['cats', 'dogs'], tags: {} }; openTagPanel(); 0");
        await FocusOnAsync(page, "overlayTagPanel.querySelectorAll('input')[1]");
        await page.EvalAsync("applyFavorites({ keys: ['k1'], categories: ['cats', 'dogs'], tags: { k1: ['dogs'] } })");
        Assert.Equal("tag:dogs true", await page.TextAsync("document.activeElement.dataset.focus + ' ' + document.activeElement.checked"));
    }

    [WindowsFact]
    public async Task FavoritesClear_IsNamedAfterTheCategoryOpen()
    {
        _backend.FavoritesView = TwoFavorites();
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        const string Name = "favoritesClear.getAttribute('aria-label')";
        await OpenFavoritesAsync(page);
        Assert.Equal("Clear all favorites", await page.TextAsync(Name));
        await page.EvalAsync("document.querySelector('[data-focus=\"tab:cats\"]').click()");
        Assert.Equal("Clear cats", await page.TextAsync(Name));
        await page.EvalAsync("favoritesClear.click()");
        await page.EvalAsync("document.querySelector('[data-focus=\"tab:\"]').click()");
        Assert.Equal("Clear all favorites", await page.TextAsync(Name));
    }

    // ── The 🗂️ sheet (#18, #37, #46, #58) ──

    [WindowsFact]
    public async Task AHalfTypedMemory_IsThereAgain_AfterAClose_ATabSwitchAndAnotherEditor_CancelDropsIt()
    {
        if (await MemoriesAsync("likes tea", "likes jazz", "has a cat") is not { } page)
        {
            return;
        }

        const string Open = "!!" + EditArea + " && " + EditArea + ".value === ";
        await EditAsync(page, 0, "likes green tea");
        await page.EvalAsync("window.NeonManage.close(false)");
        await page.WaitAsync(ManageHidden, "closed");
        await page.EvalAsync("window.NeonManage.open('memory')");
        await page.WaitAsync(Open + "'likes green tea'", "after a close");

        await ClickTabAsync(page, "history");
        await page.WaitAsync("document.getElementById('manage').dataset.tab === 'history'", "History");
        await ClickTabAsync(page, "memory");
        await page.WaitAsync(Open + "'likes green tea'", "after a tab switch");

        await EditAsync(page, 1, "likes bebop");   // its editor closes the first's
        await page.EvalAsync("document.querySelector('.memory-edit-cancel').click()");
        await page.EvalAsync(Rows + "[0].querySelector('.prompt-text').click()");
        Assert.Equal("likes green tea", await page.TextAsync(EditArea + ".value"));

        // Another profile's memory of the same words isn't this one's.
        Publish("state", Json(State() with { Profile = "p2" }));
        await page.WaitAsync("state.profile === 'p2' && !" + EditArea, "the other profile's rows");
        Publish("state", Json(State()));
        await page.WaitAsync("state.profile === 'p'", "back");
        await ReopenMemoryAsync(page);
        await page.WaitAsync(Open + "'likes green tea'", "still this profile's");

        await page.EvalAsync("document.querySelector('.memory-edit-cancel').click()");
        await ReopenMemoryAsync(page);
        await page.WaitAsync(Rows + ".length === 3", "Memory again");
        Assert.True((await page.EvalAsync(EditArea + " === null")).GetBoolean());

        // Saved: nothing is left over.
        await EditAsync(page, 2, "has two cats");
        await page.EvalAsync("document.querySelector('.memory-edit-save').click()");
        await page.WaitAsync(EditArea + " === null", "saved");
        await ReopenMemoryAsync(page);
        await page.WaitAsync(Rows + ".length === 3", "Memory once more");
        Assert.True((await page.EvalAsync(EditArea + " === null")).GetBoolean());

        // A private conversation's end takes one with it.
        await EditAsync(page, 2, "has three cats");
        await ReopenMemoryAsync(page, "privateSeen('s1'); privateSeen(''); ");
        await page.WaitAsync(Rows + ".length === 3", "Memory after it");
        Assert.True((await page.EvalAsync(EditArea + " === null")).GetBoolean());
    }

    /// <summary>The sheet closed, its Back over with, <paramref name="between"/>, and open again on Memory.</summary>
    private static async Task ReopenMemoryAsync(HeadlessPage page, string between = "")
    {
        await page.EvalAsync("window.NeonManage.close(false)");
        await page.WaitAsync(ManageHidden + " && !(history.state && history.state.manage)", "closed");
        await page.EvalAsync(between + "window.NeonManage.open('memory')");
    }

    [WindowsFact]
    public async Task AnOpenQueue_ThatReadsTheSameUnderAnotherProfile_IsNotReadWithoutEnd()
    {
        if (await QueuePageAsync(QueueView()) is not { } page)
        {
            return;
        }

        await OpenQueueAsync(page);
        await page.EvalAsync(HoldFetch + "; (real => { window.__reads = 0; Neon.get = (p, ...rest) => { if (p === '/api/queue') window.__reads++; return real(p, ...rest); }; })(Neon.get)");
        for (int n = 0; n < 4; n++)
        {
            Publish("state", Json(State(busy: n % 2 == 0) with { Profile = "p2" }));
            await page.WaitAsync("state.profile === 'p2' && state.busy === " + (n % 2 == 0 ? "true" : "false"), "state " + n);
            await Task.Delay(100);
        }

        Assert.Equal(1, (await page.EvalAsync("window.__reads")).GetInt32());
    }

    [WindowsFact]
    public async Task PromptsOpenedAsTheProfileSwitches_AreTheNewOnes()
    {
        _backend.PromptList.Add("the first profile's");
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        await page.EvalAsync("(real => { window.__late = null; Neon.get = async (p, ...rest) => { const r = await real(p, ...rest); if (p === '/api/prompts' && !window.__late) await new Promise(go => { window.__late = go; }); return r; }; })(Neon.get)");
        await page.EvalAsync("window.NeonManage.open('prompts'); 0");
        await page.WaitAsync("!!window.__late", "read, its answer on the way");
        lock (_backend.ListsGate)
        {
            _backend.PromptList.Clear();
            _backend.PromptList.Add("the second's");
        }

        Publish("state", Json(State() with { Profile = "p2" }));
        await page.WaitAsync("state.profile === 'p2'", "the other profile");
        await page.EvalAsync("window.__late(); 0");
        await page.WaitAsync(ManageShown + " && " + Rows + ".length === 1", "the sheet");
        Assert.Contains("the second's", await page.TextAsync(Rows + "[0].textContent"), StringComparison.Ordinal);
    }

    [WindowsFact]
    public async Task AMessageSent_IsInAnOpenHistoryAtOnce()
    {
        _backend.HistoryLines.Add("before");
        if (await SheetOnAsync("history", Rows + ".length === 1") is not { } page)
        {
            return;
        }

        await page.EvalAsync("remembered('sent just now')");
        await page.WaitAsync(Rows + ".length === 2 && " + Rows + "[0].textContent.includes('sent just now')", "the new line first");
    }
}

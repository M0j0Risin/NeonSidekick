using System.Text.Json;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// The message box's words are never lost, sent twice or garbled (2026-12-26, the last-10 review's Batch 5), in headless Edge: an input method's Enter,
/// what is typed while a message goes out, the Undos, the history walk, a private conversation's end, a retry after another send, a completion
/// list that is behind the text, the box's height as its width changes, and a question's open text box over a redraw.
/// </summary>
public sealed partial class WebUiPageTests
{
    /// <summary>The page's requests to <c>__hold</c>'s path wait in <c>__held</c>: <c>go()</c> lets one through, <c>cut()</c> too but loses its answer.</summary>
    private const string HoldFetch = """
        (() => {
          const real = window.fetch;
          window.__hold = null;
          window.__held = [];
          window.fetch = (path, options) => window.__hold && String(path).startsWith(window.__hold)
            ? new Promise((done, failed) => window.__held.push({
                go: () => real(path, options).then(done, failed),
                cut: () => real(path, options).then(() => failed(new TypeError('cut'))),
              }))
            : real(path, options);
        })()
        """;

    private const string MessageLine = "document.getElementById('message').textContent";
    private const string UndoButton = "[...document.querySelectorAll('#message button')].find(b => b.textContent === 'Undo')";

    private async Task<HeadlessPage?> BoxPageAsync(WebState? state = null, int width = 900)
    {
        _backend.Snap = new WebSnapshot([], [], state ?? State(), WebUiText.Words);
        if (await SignedInAsync("/", width) is not { } page)
        {
            return null;
        }

        await page.WaitAsync("state !== null", "the snapshot");
        await page.EvalAsync(HoldFetch);
        return page;
    }

    private static Task BoxKeyAsync(HeadlessPage page, string key, string element = Draft, int keyCode = 0) =>
        page.EvalAsync(element + ".dispatchEvent(new KeyboardEvent('keydown', { key: '" + key + "', keyCode: " + keyCode.ToString(System.Globalization.CultureInfo.InvariantCulture) + ", bubbles: true, cancelable: true }))");

    private static Task<string> BoxAsync(HeadlessPage page) => page.TextAsync(Draft + ".value");

    [WindowsFact]
    public async Task AnInputMethodsEnter_SendsNothing()   // #49
    {
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        await SetDraftAsync(page, "日本");
        await BoxKeyAsync(page, "Enter", keyCode: 229);   // Safari's, after the composition's end
        await Task.Delay(200);
        Assert.Empty(_backend.Sent);
        await BoxKeyAsync(page, "Enter", keyCode: 13);
        await WaitForAsync(() => _backend.Sent.Count == 1);
    }

    [WindowsFact]
    public async Task TypedWhileAMessageGoesOut_StaysAlone_InTheBox()   // #40
    {
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        await SetDraftAsync(page, "first");
        await page.EvalAsync("window.__hold = '/api/send'; send(false); 0");
        await page.WaitAsync("window.__held.length === 1", "the post");
        await SetDraftAsync(page, "first\nand second");
        await page.EvalAsync("window.__held[0].go()");
        await page.WaitAsync(Draft + ".value === 'and second' && !sendBtn.disabled", "the sent part gone", show: Draft + ".value");
        Assert.Equal("and second", await page.TextAsync("sessionStorage.getItem('neon.draft')"));

        // A message handed back above it meanwhile stays too; one changed is left alone.
        Assert.Equal("back|other|x-first|", await page.TextAsync("(() => { const b = document.createElement('textarea'); return [['back\\nfirst', 'first'], ['other', 'first'], ['x-first', 'first'], ['first', 'first']]"
            + ".map(([now, sent]) => { b.value = now; Neon.takeSent(b, sent); return b.value; }).join('|'); })()"));
    }

    [WindowsFact]
    public async Task ARetryAfterAnotherSend_IsTheSameMessage_AndOneSaidAgainAfterItsAnswerIsNot()   // #66
    {
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        await SetDraftAsync(page, "the draft");
        await page.EvalAsync("window.__hold = '/api/send'; send(false); 0");
        await page.WaitAsync("window.__held.length === 1", "the post");
        await page.EvalAsync("window.__hold = null; window.__held[0].cut(); 0");   // the app has it, its answer lost
        await page.WaitAsync("!sendBtn.disabled && " + MessageLine + " !== ''", "the failure said");
        await page.EvalAsync("sendText('a saved prompt', {})");
        await page.EvalAsync("send(false)");
        await page.EvalAsync("sendText('the draft', {})");
        await WaitForAsync(() => _backend.Sent.Count == 4);
        var ids = _backend.Sent.Select(s => s.Id).ToList();
        Assert.Equal(ids[0], ids[2]);
        Assert.Equal(3, ids.Distinct().Count());
    }

    [WindowsFact]
    public async Task AFillsUndo_ActsOnlyWhileTheBoxHoldsWhatItLeft()   // #15
    {
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        await SetDraftAsync(page, "mine");
        await page.EvalAsync("takeDraft('a prompt')");
        await page.EvalAsync(UndoButton + ".click()");
        Assert.Equal("mine", await BoxAsync(page));

        await page.EvalAsync("takeDraft('a prompt')");
        await SetDraftAsync(page, "a prompt\nmine and more");
        await page.EvalAsync(UndoButton + ".click()");
        Assert.Equal("a prompt\nmine and more", await BoxAsync(page));
    }

    [WindowsFact]
    public async Task UseInstead_PutsTheCommandAlone_AndOffersTheMessageItTookThePlaceOf()   // #41
    {
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        _backend.Reply = new WebReply(WebOutcome.Refused, "Unknown command.") { Use = "/compact" };
        await SetDraftAsync(page, "half a message");
        await page.EvalAsync("sendText('//compact', {})");
        await page.EvalAsync("[...document.querySelectorAll('#message button')].find(b => b.textContent.includes('/compact')).click()");
        Assert.Equal("/compact ", await BoxAsync(page));
        await page.EvalAsync(UndoButton + ".click()");
        Assert.Equal("half a message", await BoxAsync(page));

        // The refused text itself is no loss: no Undo.
        await SetDraftAsync(page, "//compact");
        await page.EvalAsync("send(false)");
        await page.EvalAsync("[...document.querySelectorAll('#message button')].find(b => b.textContent.includes('/compact')).click()");
        Assert.Equal("/compact ", await BoxAsync(page));
        Assert.False((await page.EvalAsync("!!" + UndoButton)).GetBoolean());
    }

    [WindowsTheory]
    [InlineData("putBack('handed back')", "handed back\ntwo")]                              // #28
    [InlineData("takeDraft('a prompt')", "a prompt\ntwo")]                                 // #28
    [InlineData("draft.value = 'two!'; draft.dispatchEvent(new Event('input'))", "two!")]   // #33
    public async Task TextPutOrTypedOverARecalledLine_ComesBackAfterTheNextWalk(string change, string expected)
    {
        _backend.HistoryLines.AddRange(["one", "two"]);
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        await SetDraftAsync(page, "");
        await BoxKeyAsync(page, "ArrowUp");
        await page.WaitAsync(Draft + ".value === 'two'", "the newest line");
        await page.EvalAsync(change);
        await page.EvalAsync(Draft + ".setSelectionRange(0, 0)");
        await BoxKeyAsync(page, "ArrowUp");
        await page.WaitAsync(Draft + ".value === 'two'", "a new walk, from the newest");
        await BoxKeyAsync(page, "ArrowDown");
        await page.WaitAsync(Draft + ".value === " + JsonSerializer.Serialize(expected), "the box's text back", show: Draft + ".value");
    }

    [WindowsFact]
    public async Task APrivateConversationsEnd_LeavesNoUndoOfItsWords_AndNoUploadOfIts()   // #29, #34
    {
        if (await BoxPageAsync(State() with { Private = "one" }) is not { } page)
        {
            return;
        }

        await SetDraftAsync(page, "a secret");
        await page.EvalAsync("document.getElementById('clear-draft').click()");
        await page.WaitAsync("!!" + UndoButton, "the ✕'s Undo");
        await page.EvalAsync("chips.push({ id: null, kind: 'picture', size: '', state: 'waiting', progress: 0, done: Promise.resolve() }); drawChips()");
        Publish("state", Json(State()));
        await page.WaitAsync("sessionStorage.getItem('neon.private') === null && document.getElementById('message').classList.contains('hidden')", "the line and its Undo gone");
        Assert.Equal(0, (await page.EvalAsync("chips.length")).GetInt32());
    }

    [WindowsFact]
    public async Task AMessageWaitingForItsUpload_AsItsPrivateConversationEnds_IsNotSent()   // #34
    {
        if (await BoxPageAsync(State() with { Private = "one" }) is not { } page)
        {
            return;
        }

        await SetDraftAsync(page, "a secret");
        await page.EvalAsync("(() => { const chip = { id: null, kind: 'picture', size: '', state: 'uploading', progress: 0 }; chip.done = new Promise(r => { window.__settle = r; }); chips.push(chip); drawChips(); send(false); })()");
        Publish("state", Json(State()));
        await page.WaitAsync("sessionStorage.getItem('neon.private') === null", "the end");
        await page.EvalAsync("window.__settle()");
        await page.WaitAsync("!sendBtn.disabled", "the send given up");
        Assert.Empty(_backend.Sent);
    }

    // ── The completion list ──

    private async Task<HeadlessPage?> ListPageAsync()
    {
        _backend.Completion = new WebCompletion(0, 0, 4, [new("/help", null, "/help ")], false);
        if (await BoxPageAsync() is not { } page)
        {
            return null;
        }

        await SetDraftAsync(page, "/hel");
        await page.WaitAsync("completion !== null", "the list");
        return page;
    }

    [WindowsFact]
    public async Task AKeyBehindTheListsText_NeverSplicesTheOldItem_AndEnterSends()   // #39
    {
        if (await ListPageAsync() is not { } page)
        {
            return;
        }

        await page.EvalAsync("window.__hold = '/api/complete'; 0");
        await SetDraftAsync(page, "/help");
        await BoxKeyAsync(page, "Tab");
        await page.EvalAsync("applyItem(0)");
        Assert.Equal("/help", await BoxAsync(page));
        await BoxKeyAsync(page, "Enter", keyCode: 13);
        await WaitForAsync(() => _backend.Sent.Count == 1);
        Assert.Equal("/help", _backend.Sent.Single().Text);
    }

    [WindowsFact]
    public async Task EscOnTheList_KeepsItClosed_WhateverWasOnItsWay()   // #52
    {
        if (await ListPageAsync() is not { } page)
        {
            return;
        }

        await page.EvalAsync("window.__hold = '/api/complete'; 0");
        await SetDraftAsync(page, "/help");
        await page.WaitAsync("window.__held.length === 1", "the question asked again");
        await BoxKeyAsync(page, "Escape");
        await page.EvalAsync("window.__held[0].go()");
        await Task.Delay(300);
        Assert.True((await page.EvalAsync("completion === null && completeEl.classList.contains('hidden')")).GetBoolean());

        // One still waiting its 120 ms goes too.
        await SetDraftAsync(page, "/hel");
        await page.EvalAsync("hideList()");
        await Task.Delay(300);
        Assert.Equal(1, (await page.EvalAsync("window.__held.length")).GetInt32());
    }

    [WindowsFact]
    public async Task ANarrowerBox_GrowsToItsText()   // #60
    {
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        await SetDraftAsync(page, string.Join(' ', Enumerable.Repeat("words", 40)));
        double wide = (await page.EvalAsync(Draft + ".offsetHeight")).GetDouble();
        await page.ViewportAsync(390);
        await page.WaitAsync("innerWidth === 390 && " + Draft + ".offsetHeight > " + wide.ToString(System.Globalization.CultureInfo.InvariantCulture) + " && " + Draft + ".scrollHeight <= " + Draft + ".clientHeight",
            "every row shown", show: Draft + ".offsetHeight + ' ' + " + Draft + ".scrollHeight");
    }

    [WindowsFact]
    public async Task AQuestionsOpenBox_KeepsItsWordsAndTheKeyboard_AsTheCardsAreDrawnAgain()   // #35
    {
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        var plan = new WebAskView("p1", "plan", "The plan", null, null, null, [new WebChoice("ok", "Approve"), new WebChoice("refine", "Refine")], "refine", null, null);
        PublishAsks(plan);
        await page.WaitAsync("document.querySelectorAll('#asks button').length === 2", "the plan's card");
        await page.EvalAsync("document.querySelectorAll('#asks button')[1].click()");
        await page.EvalAsync("(t => { t.value = 'shorter, please'; t.dispatchEvent(new Event('input')); t.setSelectionRange(3, 3); })(document.querySelector('#asks textarea'))");
        PublishAsks(plan, new WebAskView("a2", "yesno", "Allow?", null, null, null, [new WebChoice("y", "Yes")], null, null, null));
        await page.WaitAsync("document.querySelectorAll('#asks .ask').length === 2", "the cards drawn again");
        Assert.Equal("shorter, please 3 true", await page.TextAsync("(t => t.value + ' ' + t.selectionStart + ' ' + (document.activeElement === t))(document.querySelector('#asks textarea'))"));
        PublishAsks();
        await page.WaitAsync("document.querySelectorAll('#asks .ask').length === 0 && answerDrafts.size === 0", "forgotten with its question");
    }
}

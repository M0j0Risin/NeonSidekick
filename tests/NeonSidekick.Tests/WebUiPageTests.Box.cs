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
            + ".map(([now, sent]) => { b.value = sent; const went = Neon.sending(b, sent); b.value = now; b.dispatchEvent(new Event('input')); went(true); return b.value; }).join('|'); })()"));
    }

    [WindowsFact]
    public async Task ANewMessage_StartingWithTheOneGoingOut_KeepsItsFirstWords()   // 2026-12-27, the last-10 review's #20
    {
        _backend.HistoryLines.Add("old");
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        async Task SendingAsync(string text)
        {
            await SetDraftAsync(page, text);
            await page.EvalAsync("window.__held.length = 0; window.__hold = '/api/send'; send(false); window.__hold = null; 0");
            await page.WaitAsync("window.__held.length === 1", "the post");
        }

        async Task AnsweredAsync()
        {
            await page.EvalAsync("window.__held[0].go(); 0");
            await page.WaitAsync("!sendBtn.disabled", "its answer");
        }

        await SendingAsync("turn off the lights");
        await SetDraftAsync(page, "");
        await SetDraftAsync(page, "turn off the lights in the kitchen");
        await AnsweredAsync();
        Assert.Equal("turn off the lights in the kitchen", await BoxAsync(page));

        // Emptied by the page's own ✕, no key of the user's: the same.
        await SendingAsync("milk");
        await page.EvalAsync("document.getElementById('clear-draft').click()");
        await SetDraftAsync(page, "milkshake");
        await AnsweredAsync();
        Assert.Equal("milkshake", await BoxAsync(page));

        // Walked away from and back to while it went: it is that message still, and goes.
        await SendingAsync("the message");
        await BoxKeyAsync(page, "ArrowUp");
        await page.WaitAsync(Draft + ".value === 'milk'", "a line of the history", show: Draft + ".value");
        await BoxKeyAsync(page, "ArrowDown");
        await page.WaitAsync(Draft + ".value === 'the message'", "back");
        await AnsweredAsync();
        Assert.Equal("", await BoxAsync(page));

        // One refused stays as it is.
        _backend.Reply = new WebReply(WebOutcome.Refused, "No.");
        await SendingAsync("another");
        await AnsweredAsync();
        Assert.Equal("another", await BoxAsync(page));
    }

    [WindowsTheory]   // 2026-12-27, the last-10 review's #5
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMessageAnswered_AfterItsPrivateConversationEnded_LeavesNothingOfIt(bool refused)
    {
        if (await BoxPageAsync(State() with { Private = "one" }) is not { } page)
        {
            return;
        }

        if (refused)
        {
            _backend.Reply = new WebReply(WebOutcome.Refused, "Unknown command.") { Use = "/compact", AsText = true };
        }

        await SetDraftAsync(page, "/a secret");
        await page.EvalAsync("window.__hold = '/api/send'; send(false); window.__hold = null; 0");
        await page.WaitAsync("window.__held.length === 1", "the post");
        Publish("state", Json(State()));
        await page.WaitAsync("sessionStorage.getItem('neon.private') === null", "the end");
        await page.EvalAsync("window.__held[0].go(); 0");
        await page.WaitAsync("!sendBtn.disabled", "its answer");
        Assert.Equal("[]", await page.TextAsync("JSON.stringify(msgHistory.lines)"));
        Assert.Equal(0, (await page.EvalAsync("document.querySelectorAll('#message button').length")).GetInt32());
        Assert.Equal(refused, (await page.EvalAsync(MessageLine + ".includes('Unknown command.')")).GetBoolean());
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
    public async Task ARecalledLineChanged_OrCleared_LeavesTheDraftBeforeIt_ADownAway()   // 2026-12-27, the last-10 review's #10
    {
        _backend.HistoryLines.AddRange(["one", "two"]);
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        async Task WalkAsync(string key, string expected)
        {
            await page.EvalAsync(Draft + ".setSelectionRange(0, 0)");
            await BoxKeyAsync(page, key);
            await page.WaitAsync(Draft + ".value === " + JsonSerializer.Serialize(expected), expected, show: Draft + ".value");
        }

        await SetDraftAsync(page, "a long message");
        await WalkAsync("ArrowUp", "two");
        await SetDraftAsync(page, "two!");
        await WalkAsync("ArrowDown", "a long message");
        await WalkAsync("ArrowUp", "two!");
        await WalkAsync("ArrowUp", "two");
        await WalkAsync("ArrowDown", "two!");
        await WalkAsync("ArrowDown", "a long message");

        // The ✕ on the draft: ↑ is always what it took, the changed line a ↓ away.
        await page.EvalAsync("document.getElementById('clear-draft').click()");
        await WalkAsync("ArrowUp", "a long message");
        await WalkAsync("ArrowDown", "");
        await WalkAsync("ArrowDown", "two!");
        await SetDraftAsync(page, "a long message");
        await WalkAsync("ArrowUp", "a long message");
        await WalkAsync("ArrowUp", "two");
        await WalkAsync("ArrowDown", "a long message");
        await WalkAsync("ArrowDown", "a long message");

        // On a recalled line: past the blank it leaves.
        await WalkAsync("ArrowUp", "a long message");
        await page.EvalAsync("document.getElementById('clear-draft').click()");
        await WalkAsync("ArrowDown", "a long message");

        // Sent: nothing of the walk is left behind the empty box.
        await page.EvalAsync("send(false)");
        await page.WaitAsync(Draft + ".value === '' && !sendBtn.disabled", "sent");
        Assert.Equal("0 0", await page.TextAsync("msgHistory.newer.length + ' ' + msgHistory.older.length"));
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

    /// <summary>The page cuts a draft where the PC's line does (2026-12-29): a quoted path's blanks are the word's own, chat.js' wordEnd and MentionCompleter.QuotedAt the same rule.</summary>
    [WindowsFact]
    public async Task TheWordsEnd_IsThePcs_AQuotedPathsToo()
    {
        if (await ListPageAsync() is not { } page)
        {
            return;
        }

        foreach (string text in new[] { "see @no now", "@\"my no\" x", "see @\"my docs/\"now x", "@\"my is broken", "say @\"my no and \"x\" too", "a \"b c\" @\"d e\"", "@\"a b\nsee @no", "@\"\" y", "a@\"b c\"" })
        {
            for (int at = 0; at <= text.Length; at++)
            {
                int end = at;
                if (!UI.MentionCompleter.QuotedAt(text, at, out _, out int quoted))
                {
                    while (end < text.Length && !char.IsWhiteSpace(text[end]))
                    {
                        end++;
                    }
                }
                else
                {
                    end = quoted;
                }

                Assert.Equal(end, (await page.EvalAsync("wordEnd(" + JsonSerializer.Serialize(text) + ", " + at.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")")).GetInt32());
            }
        }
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

    [WindowsFact]
    public async Task AFormsBoxes_AndAPicksFilter_KeepTheKeyboard_AsTheCardsAreDrawnAgain()   // 2026-12-27, the last-10 review's #27
    {
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        var pick = new WebAskView("m1", "pick", "Model", null, null, null, [new WebChoice("cancel", "Cancel")], null, null, null,
            [.. Enumerable.Range(1, 12).Select(i => new WebPickItem(i.ToString(System.Globalization.CultureInfo.InvariantCulture), "model " + i))]);
        PublishAsks(QuestionsAsk(), pick);
        await page.WaitAsync("document.querySelectorAll('#asks .ask').length === 2", "the two cards");
        const string Boxes = "[...document.querySelectorAll('#asks input[type=text], #asks input[type=search]')]";
        await page.EvalAsync("[...document.querySelectorAll('#asks button')].find(b => b.textContent === '" + WebUiText.AskDecline + "').click()");   // the note's box too
        Assert.Equal(5, (await page.EvalAsync(Boxes + ".length")).GetInt32());
        for (int i = 0; i < 5; i++)
        {
            string box = Boxes + "[" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]";
            await page.EvalAsync("(t => { t.focus(); t.value = 'del 1'; t.dispatchEvent(new Event('input', { bubbles: true })); t.setSelectionRange(3, 3); window.__was = t; })(" + box + ")");
            PublishAsks(i % 2 == 0 ? [QuestionsAsk(), pick, new WebAskView("a2", "yesno", "Allow?", null, null, null, [new WebChoice("y", "Yes")], null, null, null)] : [QuestionsAsk(), pick]);
            await page.WaitAsync("!window.__was.isConnected", "the cards drawn again");
            Assert.Equal("del 1 3 true", await page.TextAsync("(t => t.value + ' ' + t.selectionStart + ' ' + (document.activeElement === t))(" + box + ")"));
        }

        // The filter still narrows what it did.
        Assert.Equal("model 1,model 10,model 11,model 12", await page.TextAsync("[...document.querySelectorAll('#asks .pick-item:not(.hidden) .label')].map(b => b.textContent).join()"));
        PublishAsks();
        await page.WaitAsync("document.querySelectorAll('#asks .ask').length === 0 && pickFilters.size === 0", "forgotten with its question");
    }
}

using System.Text.Json;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// The 🗂️ sheet keeps what the user has over its redraws (2026-12-26, the last-10 review's Batch 7), in headless Edge: the filter's words, the
/// keyboard's row, an armed row, a memory's open editor; a tab switch leaves no old row to tap and moves no focus out of the message box; a read
/// that failed is asked again; a resume's answer acts on its own tab; another profile's rows and a private conversation's lines go; and the pages'
/// shared reads drop a cut-off body and an answer older than the last tap.
/// </summary>
public sealed partial class WebUiPageTests
{
    private const string FocusKey = "(document.activeElement.dataset.focus || document.activeElement.dataset.tab || document.activeElement.id)";
    private const string EditArea = "document.querySelector('.memory-edit-text')";

    /// <summary>The page on the sheet's <paramref name="tab"/>, its requests held on demand (<see cref="HoldFetch"/>).</summary>
    private async Task<HeadlessPage?> SheetOnAsync(string tab, string ready, WebState? state = null)
    {
        if (await BoxPageAsync(state) is not { } page)
        {
            return null;
        }

        await page.EvalAsync("document.activeElement.blur(); window.NeonManage.open('" + tab + "')");
        await page.WaitAsync(ManageShown + " && " + ready, "the sheet on " + tab);
        return page;
    }

    private async Task<HeadlessPage?> MemoriesAsync(params string[] texts)
    {
        _backend.MemoryList.AddRange(texts.Select(t => new WebMemory(t, false)));
        return await SheetOnAsync("memory", Rows + ".length === " + texts.Length);
    }

    /// <summary>The editor of the memory at <paramref name="at"/> open, on <paramref name="typed"/>.</summary>
    private static Task EditAsync(HeadlessPage page, int at, string typed) => page.EvalAsync(
        Rows + "[" + at + "].querySelector('.prompt-text').click(); (a => { a.value = " + JsonSerializer.Serialize(typed) + "; a.dispatchEvent(new Event('input')); a.setSelectionRange(2, 2); })(" + EditArea + ")");

    private static Task TwiceAsync(HeadlessPage page, string button) => page.EvalAsync("(b => { b.click(); b.click(); })(" + button + ")");

    [WindowsFact]
    public async Task ADelete_KeepsTheFiltersWords_AndTheKeyboardInTheSheet()   // #38, #46
    {
        _backend.PromptList.AddRange(Enumerable.Range(1, 10).Select(n => (n % 2 == 0 ? "even " : "odd ") + n));
        if (await SheetOnAsync("prompts", Rows + ".length === 10") is not { } page)
        {
            return;
        }

        const string Shown = Rows + ".filter(r => !r.classList.contains('hidden')).map(r => r.querySelector('.prompt-text').lastChild.data).join(',')";
        await page.EvalAsync("(f => { f.value = 'even'; f.dispatchEvent(new Event('input')); })(document.getElementById('manage-filter'))");
        Assert.Equal("even 2,even 4,even 6,even 8,even 10", await page.TextAsync(Shown));
        await page.EvalAsync(Rows + "[1].querySelector('.row-delete').focus()");
        await TwiceAsync(page, Rows + "[1].querySelector('.row-delete')");
        await page.WaitAsync(Rows + ".length === 9", "deleted");
        Assert.Equal("even 4,even 6,even 8,even 10", await page.TextAsync(Shown));
        Assert.Equal("even", await page.TextAsync("document.getElementById('manage-filter').value"));
        await TwiceAsync(page, Rows + "[1].querySelector('.row-delete')");
        await page.WaitAsync(Rows + ".length === 8", "eight left");
        Assert.False(await HiddenAsync(page, "manage-filter"));   // it still holds the words
        Assert.Equal("true prompts", await page.TextAsync("document.getElementById('manage').contains(document.activeElement) + ' ' + " + FocusKey));

        // Another tab, then back: the words are gone.
        await ClickTabAsync(page, "history");
        await page.WaitAsync("document.querySelector('#manage .manage-tab.on').dataset.tab === 'history' && !!document.querySelector('#manage-list .manage-none')", "History");
        Assert.Equal("", await page.TextAsync("document.getElementById('manage-filter').value"));
    }

    [WindowsFact]
    public async Task AnotherRowsChange_LeavesTheOpenEditor_ItsWordsAndItsCaret()   // #23
    {
        if (await MemoriesAsync("likes tea", "has a dog") is not { } page)
        {
            return;
        }

        await EditAsync(page, 0, "likes green tea");
        await page.EvalAsync(EditArea + ".focus()");
        lock (_backend.ListsGate)
        {
            _backend.MemoryList.RemoveAt(1);
        }

        await page.EvalAsync("window.NeonManage.reset()");
        await page.WaitAsync(Rows + ".length === 1", "drawn again");
        Assert.Equal("likes green tea 2 true", await page.TextAsync("(a => a.value + ' ' + a.selectionStart + ' ' + (document.activeElement === a))(" + EditArea + ")"));

        // Its own memory gone too: the words stay, and Cancel leaves no row of it.
        lock (_backend.ListsGate)
        {
            _backend.MemoryList.Clear();
        }

        await page.EvalAsync("window.NeonManage.reset()");
        await page.WaitAsync("!!document.querySelector('#manage-list .manage-none')", "none left");
        Assert.Equal("likes green tea", await page.TextAsync(EditArea + ".value"));
        await page.EvalAsync("document.querySelector('.memory-edit-cancel').click()");
        Assert.Equal(0, (await page.EvalAsync(Rows + ".length")).GetInt32());
    }

    [WindowsFact]
    public async Task ASecondEnter_WhileASaveIsOnItsWay_PostsNothing()   // #9
    {
        if (await MemoriesAsync("likes tea") is not { } page)
        {
            return;
        }

        await EditAsync(page, 0, "likes coffee");
        await page.EvalAsync("window.__hold = '/api/memory/edit'; 0");
        await KeyAsync(page, "Enter", EditArea);
        await page.EvalAsync(EditArea + ".dispatchEvent(new Event('input'))");   // a key paints the buttons again
        await KeyAsync(page, "Enter", EditArea);
        await page.EvalAsync("document.querySelector('.memory-edit-toggle').click()");
        Assert.Equal(1, (await page.EvalAsync("window.__held.length")).GetInt32());

        // The change taken, its re-read lost: the editor stands on the memory as saved, so there is nothing to post again.
        await page.EvalAsync("window.__hold = '/api/memory'; window.__held.shift().go(); 0");
        await page.WaitAsync("window.__held.length === 1", "the re-read");
        await page.EvalAsync("window.__held.shift().cut(); window.__hold = null; 0");
        await page.WaitAsync("document.querySelector('.memory-edit-save').disabled", "nothing left to save");
        await KeyAsync(page, "Enter", EditArea);
        await Task.Delay(200);
        Assert.Equal([("likes tea", "likes coffee")], _backend.MemoriesEdited);
        Assert.Empty(_backend.MemoriesToggled);
    }

    [WindowsFact]
    public async Task ARefusedEdit_KeepsWhatWasTyped()   // #13
    {
        if (await MemoriesAsync("likes tea", "has a dog") is not { } page)
        {
            return;
        }

        _backend.ListReply = new WebReply(WebOutcome.Refused, "There is one like it.");
        await EditAsync(page, 0, "has a dog");
        await page.EvalAsync("document.querySelector('.memory-edit-save').click()");
        await page.WaitAsync("document.getElementById('message').textContent.includes('There is one like it.')", "refused");
        await Task.Delay(200);
        Assert.Equal("has a dog", await page.TextAsync(EditArea + ".value"));

        // Taken the next time: the editor goes, the row with the new words has the keyboard.
        _backend.ListReply = null;
        await page.EvalAsync("(a => { a.value = 'has a cat'; a.dispatchEvent(new Event('input')); })(" + EditArea + ")");
        await page.EvalAsync(EditArea + ".focus(); document.querySelector('.memory-edit-save').click()");
        await page.WaitAsync("!" + EditArea + " && " + FocusKey + " === '0:has a cat'", "saved", show: FocusKey);
    }

    [WindowsFact]
    public async Task ATabSwitch_LeavesNoRowOfTheTabBefore_AndNoFocusTakenFromTheBox()   // #24, #64
    {
        _backend.PromptList.AddRange(["send me"]);
        _backend.HistoryLines.Add("a line");
        if (await SheetOnAsync("prompts", Rows + ".length === 1") is not { } page)
        {
            return;
        }

        await page.EvalAsync(Rows + "[0].querySelector('.prompt-text').focus(); window.__hold = '/api/history'; 0");
        await ClickTabAsync(page, "history");
        Assert.Equal(0, (await page.EvalAsync(Rows + ".length")).GetInt32());
        Assert.Equal("history", await page.TextAsync(FocusKey));   // never dropped with its row
        await page.EvalAsync(Draft + ".focus()");
        await page.EvalAsync("window.__hold = null; window.__held.forEach(h => h.go()); 0");
        await page.WaitAsync(Rows + ".length === 1", "the history");
        Assert.Equal("draft", await page.TextAsync(FocusKey));
    }

    [WindowsFact]
    public async Task TheSheetOpenedFromTheBox_TakesTheKeyboard_ButNotFromSomeoneTyping()   // #64
    {
        _backend.PromptList.AddRange(["send me"]);
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        await page.EvalAsync("window.__hold = '/api/prompts'; " + Draft + ".focus(); window.NeonManage.open('prompts'); 0");
        await page.WaitAsync("window.__held.length === 1", "the read");
        await page.TypeAsync('h');
        await page.EvalAsync("window.__hold = null; window.__held.shift().go(); 0");
        await page.WaitAsync(ManageShown + " && " + Rows + ".length === 1", "the sheet");
        Assert.Equal("draft h", await page.TextAsync(FocusKey + " + ' ' + " + Draft + ".value"));

        await page.EvalAsync("document.getElementById('manage-close').click()");
        await page.WaitAsync(ManageHidden, "closed");
        await page.EvalAsync(Draft + ".focus(); window.NeonManage.open('prompts'); 0");
        await page.WaitAsync(ManageShown + " && document.getElementById('manage').contains(document.activeElement)", "the keyboard in the sheet");
    }

    [WindowsFact]
    public async Task ArrowsPressedQuickly_LeaveTheFocusOnTheOpenTab()   // #11
    {
        _backend.QueueView = QueueView();
        if (await SheetOnAsync("sessions", "true") is not { } page)
        {
            return;
        }

        await page.EvalAsync("document.querySelector('.manage-tab.on').focus(); window.__hold = '/api/files'; 0");
        await KeyAsync(page, "ArrowRight", "document.activeElement");   // Files, held
        await KeyAsync(page, "ArrowRight", "document.activeElement");   // on to Queue
        await page.WaitAsync(FocusKey + " === 'queue'", "Queue");
        await page.EvalAsync("window.__held.forEach(h => h.go()); 0");
        await Task.Delay(300);
        Assert.Equal("queue queue", await page.TextAsync(FocusKey + " + ' ' + document.querySelector('.manage-tab.on').dataset.tab"));
    }

    [WindowsFact]
    public async Task OnATouchScreen_TheFilterNeverTakesTheKeyboard()   // #26
    {
        if (_page is null)
        {
            return;
        }

        _backend.PromptList.AddRange(Enumerable.Range(1, 10).Select(n => "prompt " + n));
        await _page.OnNewDocumentAsync("(() => { const real = window.matchMedia.bind(window); window.matchMedia = q => q === '(pointer: fine)' ? { matches: false, addEventListener() {} } : real(q); })()");
        if (await SheetOnAsync("prompts", Rows + ".length === 10") is not { } page)
        {
            return;
        }

        Assert.False(await HiddenAsync(page, "manage-filter"));
        Assert.Equal("prompts", await page.TextAsync(FocusKey));
    }

    [WindowsFact]
    public async Task AFailedRead_IsAskedAgain_WithAStatePushAFewSecondsOn()   // #68
    {
        _backend.FilesView = null;
        if (await SheetOnAsync("files", "document.getElementById('manage-note').textContent !== ''", State()) is not { } page)
        {
            return;
        }

        _backend.FilesView = new WebFilesView([new WebFileRow("plan.pdf", "out", "3 KB", "pdf", "📄", "/files/plan.pdf")]);
        Publish("state", Json(State()));   // too soon
        await Task.Delay(300);
        Assert.Equal(0, (await page.EvalAsync("document.querySelectorAll('.file-row').length")).GetInt32());
        await page.EvalAsync("(() => { const real = Date.now; Date.now = () => real() + 5000; })()");
        Publish("state", Json(State()));
        await page.WaitAsync("document.querySelectorAll('.file-row').length === 1 && document.getElementById('manage-note').textContent === ''", "read again");
    }

    [WindowsFact]
    public async Task ARefusedResumesReason_StaysOverStatePushes_AndNeverLandsOnAnotherTab()   // #10, #62
    {
        _backend.SessionReply = new WebReply(WebOutcome.Conflict, WebUiText.ProfileSwitched);
        _backend.SessionsFor = _ => SessionsView(rows: [CurrentRow, OlderRow]);
        if (await SheetOnAsync("sessions", SessionRows + ".length === 2") is not { } page)
        {
            return;
        }

        const string Note = "document.getElementById('manage-note').textContent";
        await TwiceAsync(page, SessionRows + "[1]");
        await page.WaitAsync(Note + " === " + JsonSerializer.Serialize(WebUiText.ProfileSwitched), "the reason");
        Publish("state", Json(State(busy: true)));
        await page.WaitAsync("document.getElementById('manage-list').classList.contains('dim')", "a state push");
        Assert.StartsWith(WebUiText.ProfileSwitched, await page.TextAsync(Note), StringComparison.Ordinal);
        await page.EvalAsync(SessionRows + "[1].click()");   // the next tap: over with
        Assert.DoesNotContain(WebUiText.ProfileSwitched, await page.TextAsync(Note), StringComparison.Ordinal);

        // The answer after a tab switch: a refusal on the page's line, a yes that closes nothing.
        await page.EvalAsync("window.__hold = '/api/sessions/resume'; " + SessionRows + "[1].click(); 0");
        await page.WaitAsync("window.__held.length === 1", "the post");
        await ClickTabAsync(page, "prompts");
        await page.WaitAsync("!!document.querySelector('#manage-list .manage-none')", "Prompts");
        await page.EvalAsync("window.__held.shift().go(); 0");
        await page.WaitAsync("document.getElementById('message').textContent.includes(" + JsonSerializer.Serialize(WebUiText.ProfileSwitched) + ")", "said on the page");
        Assert.Equal("", await page.TextAsync(Note));
        Assert.True((await page.EvalAsync(ManageShown)).GetBoolean());
    }

    [WindowsFact]
    public async Task TheSameSessionsAgain_KeepTheArmedRow_AndNewOnesTheKeyboardsRow()   // #61
    {
        _backend.SessionsFor = _ => SessionsView(rows: [CurrentRow, OlderRow]);
        if (await SheetOnAsync("sessions", SessionRows + ".length === 2") is not { } page)
        {
            return;
        }

        await page.EvalAsync(SessionRows + "[1].focus(); " + SessionRows + "[1].click()");
        await page.EvalAsync("window.NeonManage.reset()");
        await Task.Delay(300);
        Assert.True((await page.EvalAsync(SessionRows + "[1].classList.contains('armed')")).GetBoolean());

        _backend.SessionsFor = _ => SessionsView(rows: [CurrentRow, OlderRow with { Id = 3, Title = "Another" }, OlderRow]);
        await page.EvalAsync("window.NeonManage.reset()");
        await page.WaitAsync(SessionRows + ".length === 3", "a new session");
        Assert.Equal("session:2", await page.TextAsync(FocusKey));
    }

    [WindowsFact]
    public async Task APrivateConversationsEnd_TakesItsLinesOffAnOpenHistoryTab()   // #21
    {
        _backend.HistoryLines.AddRange(["before", "a secret"]);
        if (await SheetOnAsync("history", Rows + ".length === 2", State() with { Private = "one" }) is not { } page)
        {
            return;
        }

        lock (_backend.ListsGate)
        {
            _backend.HistoryLines.Remove("a secret");
        }

        Publish("state", Json(State()));
        await page.WaitAsync(Rows + ".length === 1", "its line gone");
        Assert.Equal("before", await page.TextAsync(Rows + "[0].querySelector('.prompt-text').textContent"));
    }

    [WindowsFact]
    public async Task AProfileSwitch_ReadsTheOpenTabAgain_AnEditorOfTheOldOneGone()   // #21
    {
        if (await MemoriesAsync("likes tea") is not { } page)
        {
            return;
        }

        await EditAsync(page, 0, "likes green tea");
        lock (_backend.ListsGate)
        {
            _backend.MemoryList.Clear();
            _backend.MemoryList.Add(new WebMemory("the other's", false));
        }

        Publish("state", Json(State() with { Profile = "other" }));
        await page.WaitAsync("!" + EditArea + " && " + Rows + ".length === 1 && " + Rows + "[0].textContent.includes(\"the other's\")", "the other profile's");
    }

    // ── common.js ──

    [WindowsFact]
    public async Task ABodyCutOffHalfway_IsNoAnswer_AndTheNextReadIsWhole()   // #69
    {
        _backend.HistoryLines.Add("a line");
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        Assert.Equal("false 200 true", await page.TextAsync("""
            (async () => {
              const real = window.fetch;
              let cut = true;
              const asked = [];
              window.fetch = async (p, o) => {
                asked.push((o.headers || {})['If-None-Match'] || '');
                if (!cut) return new Response('{"lines":["a line"]}', { status: 200, headers: { ETag: '"1"' } });
                cut = false;
                return new Response('{"lines":["a li', { status: 200, headers: { ETag: '"1"' } });
              };
              const first = await Neon.get('/api/history?cut', true);
              const second = await Neon.get('/api/history?cut', true);
              window.fetch = real;
              return first.ok + ' ' + second.status + ' ' + (asked.join('') === '');
            })()
            """));
    }

    [WindowsFact]
    public async Task ARoundThatThrows_CostsThatRoundAlone()   // 2026-12-27, the last-10 review's #6
    {
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        await page.EvalAsync("window.__rounds = 0; Neon.poll(async () => { window.__rounds++; if (window.__rounds === 1) throw new Error('a drawing that failed'); }, 50); 0");
        await page.WaitAsync("window.__rounds >= 3", "read again after it", show: "String(window.__rounds)");
    }

    [WindowsFact]
    public async Task ATapDuringARead_DropsThatRead_AndAsksAgainAtOnce()   // #80
    {
        if (await BoxPageAsync() is not { } page)
        {
            return;
        }

        Assert.Equal("stale, new", await page.TextAsync("""
            (async () => {
              const real = window.fetch;
              const waiting = [];
              const drew = [];
              window.fetch = () => new Promise(r => waiting.push(text => r(new Response(JSON.stringify({ text }), { status: 200, headers: { ETag: text } }))));
              const poller = Neon.poll(async stale => {
                const r = await Neon.get('/api/polled', true, stale);
                drew.push(r.stale ? 'stale' : r.json.text);
              }, 60000);
              poller.now();
              waiting.shift()('old');
              await new Promise(r => setTimeout(r, 50));
              if (waiting.length) waiting.shift()('new');
              await new Promise(r => setTimeout(r, 50));
              window.fetch = real;
              return drew.join(', ');
            })()
            """));
    }
}

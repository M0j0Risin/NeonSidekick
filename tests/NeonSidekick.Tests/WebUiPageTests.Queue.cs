using System.Text.Json;
using NeonSidekick.App;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// The 🗂️ sheet's Queue tab in the browser (2026-11-16, plan lucid-roaming-lantern #42; a second sheet's first tab from 2026-11-21 until the two
/// became one on 2026-12-26, the user's ask): the third of the six tabs, focus on its tab as it opens;
/// both sides drawn, a chord's line without ✕; ✕ arms on the first tap and posts on the second; Send now and Resume only when offered; no bar
/// action on it; a mode tap posts, its message kept in the note, and the re-read on the queue tag marks the new one; the ⏳ lines and bare
/// <c>/queue</c> open the tab, or switch to it; Back and Esc close it; an open still reading never shows once sent away; a 304 keeps an armed ✕.
/// </summary>
public sealed partial class WebUiPageTests
{
    private const string QueueRows = "document.querySelectorAll('#manage-list .manage-row')";

    private const string QueueRemoves = "document.querySelectorAll('#manage-list .manage-remove')";

    private const string OnQueue = "document.getElementById('manage').dataset.tab === 'queue'";

    private static WebQueueView QueueView(bool sendOffered = false, bool held = false, string mode = "automatic") =>
        new([new WebQueuePcLine(0, "at the pc", 2)], [new WebQueueLine(4, "from the phone", false), new WebQueueLine(5, App.BotChat.ResumeLine, true)],
            mode, "empty", held, sendOffered, QueueMode.Names, QueueCancelMode.Names);

    private async Task<HeadlessPage?> QueuePageAsync(WebQueueView view, WebState? state = null, int width = 390)
    {
        _backend.QueueView = view;
        _backend.Snap = new WebSnapshot([], [], state ?? State(), WebUiText.Words, null, null);
        return await SignedInAsync("/", width);
    }

    // The sheet on its Queue tab, as the ⏳ lines open it, its rows drawn.
    private static async Task OpenQueueAsync(HeadlessPage page)
    {
        await page.WaitAsync("window.NeonManage !== undefined", "manage.js");
        await page.EvalAsync("window.NeonManage.open('queue')");
        await page.WaitAsync(ManageShown + " && " + OnQueue + " && " + QueueRows + ".length > 0", "the sheet on its Queue tab");
    }

    /// <summary>A page's message in the PC's queue (Queue mode manual, 2026-12-26) is marked 📱 on its row alone: its ✕ names it by its label as queued.</summary>
    [WindowsFact]
    public async Task TheQueueTab_MarksAPagesMessageInThePcsQueue()
    {
        var view = new WebQueueView([new WebQueuePcLine(0, "from here", 0, FromPage: true), new WebQueuePcLine(1, "typed there", 0)], [], "manual", "empty", false, true, QueueMode.Names, QueueCancelMode.Names);
        if (await QueuePageAsync(view) is not { } page)
        {
            return;
        }

        await OpenQueueAsync(page);
        Assert.Equal("📱 from here|typed there", await page.TextAsync("[...document.querySelectorAll('#manage-list .manage-text')].map(t => t.textContent).join('|')"));
        await page.EvalAsync(QueueRemoves + "[0].click(); " + QueueRemoves + "[0].click()");
        await UntilAsync(() => _backend.QueueActions.Contains("remove 0"), "its remove");
    }

    [WindowsFact]
    public async Task TheQueueTab_IsTheThird_DrawsBothSides_AndItsXTakesTwoTaps()
    {
        if (await QueuePageAsync(QueueView()) is not { } page)
        {
            return;
        }

        Assert.Equal("sessions,files,history,memory", await page.TextAsync("[...document.querySelectorAll('#manage .manage-tab')].map(t => t.dataset.tab).join()"));
        Assert.Equal("polite", await page.TextAsync("document.getElementById('manage-note').getAttribute('aria-live')"));   // its messages read out

        await OpenQueueAsync(page);
        Assert.Equal("manage-title", await page.TextAsync("document.activeElement.id"));   // focus on the panel's name, never a ✕ an Enter would arm
        Assert.True((await page.EvalAsync("document.getElementById('manage-action').classList.contains('hidden') && document.getElementById('manage-filter').classList.contains('hidden')")).GetBoolean());
        Assert.Equal("at the pc|from the phone|" + App.BotChat.ResumeLine, await page.TextAsync("[...document.querySelectorAll('#manage-list .manage-text')].map(t => t.textContent).join('|')"));
        Assert.Equal("🖼️ 2", await page.TextAsync("document.querySelector('#manage-list .manage-pictures').textContent"));
        // Each row keeps its 44 px (2026-11-20, the list's rows no longer shrink: flex none).
        Assert.True((await page.EvalAsync("Math.min(...[..." + QueueRows + "].map(r => r.getBoundingClientRect().height))")).GetDouble() >= 44);
        Assert.Equal(2, (await page.EvalAsync(QueueRemoves + ".length")).GetInt32());   // none on the chord's line
        Assert.True((await page.EvalAsync("document.querySelector('#manage-list .manage-row.chord') !== null")).GetBoolean());
        Assert.True((await page.EvalAsync("document.querySelector('.manage-send') === null && document.querySelector('.manage-resume') === null")).GetBoolean());

        await page.EvalAsync(QueueRemoves + "[1].click()");
        await page.WaitAsync(QueueRemoves + "[1].classList.contains('armed')", "armed");
        Assert.Empty(_backend.QueueActions);
        await page.EvalAsync(QueueRemoves + "[1].click()");
        await UntilAsync(() => _backend.QueueActions.Contains("remove key 4"), "the page line's remove");

        await page.EvalAsync(QueueRemoves + "[0].click(); " + QueueRemoves + "[0].click()");
        await UntilAsync(() => _backend.QueueActions.Contains("remove 0"), "the PC line's remove");

        // On to Prompts: the bar's action back.
        await ClickTabAsync(page, "prompts");
        await page.WaitAsync("!document.getElementById('manage-action').classList.contains('hidden')", "the action back on Prompts");
    }

    [WindowsFact]
    public async Task SendNowAndResume_ShowWhenOffered_AndAModeTap_KeepsItsMessage_IsMarkedAfterTheReRead()
    {
        if (await QueuePageAsync(QueueView(sendOffered: true, held: true)) is not { } page)
        {
            return;
        }

        await OpenQueueAsync(page);
        Assert.Equal(WebUiText.QueueSendNow, await page.TextAsync("document.querySelector('.manage-send').textContent"));
        await page.EvalAsync("document.querySelector('.manage-send').click()");
        await UntilAsync(() => _backend.QueueActions.Contains("send"), "Send now");
        await page.EvalAsync("document.querySelector('.manage-resume').click()");
        await UntilAsync(() => _backend.Resumes == 1, "Resume");

        const string Pressed = "document.querySelector('.manage-choices[data-field=\"mode\"] .manage-choice[aria-checked=\"true\"]').dataset.name";
        Assert.Equal("automatic", await page.TextAsync(Pressed));
        _backend.QueueReply = new WebReply(WebOutcome.Ok, "Queue mode: manual");
        await page.EvalAsync("document.querySelector('.manage-choices[data-field=\"mode\"] [data-name=\"manual\"]').click()");
        await UntilAsync(() => _backend.QueueActions.Contains("mode Manual"), "the mode's post");
        _backend.QueueView = QueueView(sendOffered: true, held: true, mode: "manual");
        Publish("state", Json(State() with { QueueTag = "moved" }));
        await page.WaitAsync(Pressed + " === 'manual'", "manual marked after the re-read");
        Assert.Equal("Queue mode: manual", await page.TextAsync("document.getElementById('manage-note').textContent"));   // the redraws left it
    }

    [WindowsFact]
    public async Task TheWaitingLines_OpenTheQueueTab_ByTapAndByEnter_OrSwitchToIt_AndBackAndEscClose()
    {
        var state = State() with { Queued = ["from the phone"] };
        if (await QueuePageAsync(QueueView(), state) is not { } page)
        {
            return;
        }

        await page.WaitAsync("!document.getElementById('queued').classList.contains('hidden')", "the ⏳ line");
        await page.EvalAsync("document.getElementById('queued').click()");
        await page.WaitAsync(ManageShown + " && " + OnQueue + " && history.state && history.state.manage", "the Queue tab by a tap");
        await page.EvalAsync("history.back()");
        await page.WaitAsync(ManageHidden + " && history.state === null", "Back: the page's own entry");

        await KeyAsync(page, "Enter", "document.getElementById('queued')");
        await page.WaitAsync(ManageShown + " && " + OnQueue, "the Queue tab by Enter");
        await KeyAsync(page, "Escape", "document.body");
        await page.WaitAsync(ManageHidden + " && history.state === null", "Esc closes it and its entry");

        // Open on another tab: a tap on the ⏳ lines switches to Queue, the entry kept.
        await OpenSheetAsync(page);
        await page.EvalAsync("document.getElementById('queued').click()");
        await page.WaitAsync(ManageShown + " && " + OnQueue + " && " + QueueRows + ".length > 0 && history.state.manage === true", "switched to Queue");
    }

    [WindowsFact]
    public async Task BareQueue_OpensTheQueueTab()
    {
        _backend.Reply = new WebReply(WebOutcome.Ok, Open: WebUiText.OpenQueue);
        if (await QueuePageAsync(QueueView()) is not { } page)
        {
            return;
        }

        await OpenSheetAsync(page);   // whatever tab was last
        await page.EvalAsync("window.NeonManage.close(false)");
        await page.WaitAsync(ManageHidden + " && history.state === null", "closed on Prompts");
        await page.EvalAsync("document.getElementById('draft').value = '/queue'");
        await page.EvalAsync("document.getElementById('send').click()");
        await page.WaitAsync(ManageShown + " && " + OnQueue + " && " + QueueRows + ".length > 0", "bare /queue on the Queue tab");
    }

    /// <summary>
    /// An open still reading counts as open (the 🗂️ sheet's #132): sent away by Esc, a question or a tap on
    /// the transcript before its read answers, it never shows and leaves no history entry.
    /// </summary>
    [WindowsTheory]
    [InlineData("esc")]
    [InlineData("ask")]
    [InlineData("tap")]
    public async Task TheSheetSentAwayWhileItReads_NeverShows(string how)
    {
        if (await QueuePageAsync(QueueView()) is not { } page)
        {
            return;
        }

        await page.WaitAsync("window.NeonManage !== undefined", "manage.js");
        await page.EvalAsync("(() => { const real = Neon.get; window.__release = null; Neon.get = (p, e) => new Promise(r => { window.__release = () => real(p, e).then(r); }); })()");
        await page.EvalAsync("setTimeout(() => document.getElementById('queue-button').click(), 0)");   // its promise waits on the held read
        await page.WaitAsync("window.__release !== null && manageOpen() && " + ManageHidden, "open while it reads, not shown");
        switch (how)
        {
            case "esc":
                await KeyAsync(page, "Escape", "document.body");
                break;
            case "ask":
                PublishAsks(new WebAskView("a2", "yesno", "Allow?", null, null, null, [new WebChoice("y", "Yes"), new WebChoice("n", "No")], null, null, null));
                await page.WaitAsync("!manageOpen()", "the question called it off");
                break;
            default:
                await page.EvalAsync("document.querySelector('main').click()");
                break;
        }

        await page.EvalAsync("window.__release(); window.__released = true");
        await page.WaitAsync("window.__released === true && !manageOpen()", "called off");
        await Task.Delay(300);
        Assert.True((await page.EvalAsync(ManageHidden + " && (history.state === null || !history.state.manage)")).GetBoolean(), "it never showed");
    }

    /// <summary>A re-read the PC answers with a 304 draws nothing (the review's #91): an armed ✕ stays armed through the feed's reset.</summary>
    [WindowsFact]
    public async Task AReReadAnsweredWith304_KeepsAnArmedX()
    {
        if (await QueuePageAsync(QueueView()) is not { } page)
        {
            return;
        }

        await OpenQueueAsync(page);
        await page.EvalAsync(QueueRemoves + "[0].click()");
        await page.WaitAsync(QueueRemoves + "[0].classList.contains('armed')", "armed");
        await page.EvalAsync("(() => { const real = Neon.get; window.__status = 0; Neon.get = (p, e) => real(p, e).then(r => { window.__status = r.status; return r; }); })()");
        await page.EvalAsync("reset()");
        await page.WaitAsync("window.__status === 304", "the 304");
        Assert.True((await page.EvalAsync(QueueRemoves + "[0].classList.contains('armed')")).GetBoolean(), "still armed");
    }

    private const string ModeGroup = "document.querySelector('#manage-list .manage-choices[data-field=\"mode\"]')";

    private const string CancelGroup = "document.querySelector('#manage-list .manage-choices[data-field=\"cancel\"]')";

    /// <summary>
    /// The two modes as radio groups (2026-11-21, the user's ask): named by their labels, each choice a radio with the checked one alone in the
    /// Tab order and one ◉ a group (hidden from a screen reader); a tap on the checked one posts nothing; → picks and posts the next, a second
    /// → while that post is out posts nothing, and after the redraw focus is on the new checked radio.
    /// </summary>
    [WindowsFact]
    public async Task TheModes_AreRadioGroups_AnArrowPicks_OnePostAtATime_FocusOnTheNewOne()
    {
        if (await QueuePageAsync(QueueView()) is not { } page)
        {
            return;
        }

        await OpenQueueAsync(page);
        foreach (var (group, label, names, checkedName) in new[] { (ModeGroup, WebUiText.QueueModeLabel, QueueMode.Names, "automatic"), (CancelGroup, WebUiText.QueueCancelLabel, QueueCancelMode.Names, "empty") })
        {
            Assert.Equal("radiogroup", await page.TextAsync(group + ".getAttribute('role')"));
            Assert.Equal(label, await page.TextAsync(group + ".getAttribute('aria-label')"));
            Assert.Equal(string.Join(',', names), await page.TextAsync("[..." + group + ".querySelectorAll('.manage-choice')].map(b => b.dataset.name).join()"));
            Assert.Equal(string.Join(',', names.Select(n => n == checkedName ? "radio true 0" : "radio false -1")),
                await page.TextAsync("[..." + group + ".querySelectorAll('.manage-choice')].map(b => b.getAttribute('role') + ' ' + b.getAttribute('aria-checked') + ' ' + b.tabIndex).join()"));
            Assert.Equal(1, (await page.EvalAsync("[..." + group + ".querySelectorAll('.manage-mark')].filter(m => m.textContent === '◉').length")).GetInt32());
            Assert.True((await page.EvalAsync("[..." + group + ".querySelectorAll('.manage-mark')].every(m => m.getAttribute('aria-hidden') === 'true')")).GetBoolean());
        }

        await page.EvalAsync(ModeGroup + ".querySelector('[data-name=\"automatic\"]').click()");
        await Task.Delay(300);
        Assert.DoesNotContain(_backend.QueueActions, a => a.StartsWith("mode", StringComparison.Ordinal));   // the checked one: nothing posted

        // The mode's post held until released.
        await page.EvalAsync("(() => { const real = window.fetch; window.__held = []; window.fetch = (u, o) => String(u).includes('/api/queue/mode') ? new Promise(r => window.__held.push(() => real(u, o).then(r))) : real(u, o); })()");
        await page.EvalAsync(ModeGroup + ".querySelector('[data-name=\"automatic\"]').focus()");
        await KeyAsync(page, "ArrowRight", "document.activeElement");
        await page.WaitAsync("window.__held.length === 1 && document.activeElement.dataset.name === 'manual'", "→ picks manual, its post out");
        await KeyAsync(page, "ArrowRight", "document.activeElement");
        await Task.Delay(300);
        Assert.Equal(1, (await page.EvalAsync("window.__held.length")).GetInt32());   // a second → posts nothing meanwhile
        _backend.QueueView = QueueView(mode: "manual");
        await page.EvalAsync("window.__held.forEach(f => f())");
        await UntilAsync(() => _backend.QueueActions.Contains("mode Manual"), "the mode's post");
        await page.WaitAsync("document.activeElement.dataset.name === 'manual' && document.activeElement.getAttribute('aria-checked') === 'true' && " + ModeGroup + ".contains(document.activeElement)",
            "focus on the new checked radio after the redraw");
        Assert.Single(_backend.QueueActions, a => a.StartsWith("mode", StringComparison.Ordinal));
    }

    /// <summary>
    /// The checked choice reads at a glance (2026-11-21): the accent ring is on it alone; and the two groups' buttons share columns, each 44 px
    /// tall, on a phone (the labels over their rows, to 520 px) and on a desktop, no row wider than the list and no choice's word cut.
    /// </summary>
    [WindowsTheory]
    [InlineData(390)]
    [InlineData(430)]
    [InlineData(480)]
    [InlineData(1024)]
    public async Task TheModes_MarkTheCheckedOne_AndLineUpInColumns(int width)
    {
        if (await QueuePageAsync(QueueView(), width: width) is not { } page)
        {
            return;
        }

        await OpenQueueAsync(page);
        const string Shadows = "[...document.querySelectorAll('#manage-list .manage-choice')].map(b => getComputedStyle(b).boxShadow)";
        Assert.Equal(2, (await page.EvalAsync(Shadows + ".filter(s => s && s !== 'none').length")).GetInt32());   // one ring a group
        Assert.True((await page.EvalAsync("[...document.querySelectorAll('#manage-list .manage-choice.on')].every(b => getComputedStyle(b).boxShadow !== 'none' && getComputedStyle(b).borderColor !== getComputedStyle(document.querySelector('#manage-list .manage-choice:not(.on)')).borderColor)")).GetBoolean());

        string lines = await page.TextAsync("(() => { const a = [..." + ModeGroup + ".querySelectorAll('.manage-choice')].map(b => b.getBoundingClientRect()); const c = [..." + CancelGroup + ".querySelectorAll('.manage-choice')].map(b => b.getBoundingClientRect());"
            + " return a.map((r, i) => Math.abs(r.left - c[i].left) < 1 && Math.abs(r.width - c[i].width) < 1).join(); })()");
        Assert.Equal("true,true,true", lines);
        Assert.True((await page.EvalAsync("Math.min(...[...document.querySelectorAll('#manage-list .manage-choice')].map(b => b.getBoundingClientRect().height))")).GetDouble() >= 44);
        Assert.True((await page.EvalAsync("(() => { const list = document.getElementById('manage-list'); return list.scrollWidth <= list.clientWidth && document.documentElement.scrollWidth <= innerWidth; })()")).GetBoolean(), "no row wider than the list");
        // Every choice's word whole, just over the narrow line too (a review, 2026-11-21: "automatic" cut below ~486 px).
        Assert.Equal("", await page.TextAsync("[...document.querySelectorAll('#manage-list .manage-choice-name')].filter(n => n.scrollWidth > n.clientWidth + 1).map(n => n.textContent).join()"));
        if (width <= 520)
        {
            // The label on a row of its own, over its buttons.
            Assert.True((await page.EvalAsync("(() => { const l = " + ModeGroup + ".querySelector('.manage-choice-label').getBoundingClientRect(); const b = " + ModeGroup + ".querySelector('.manage-choice').getBoundingClientRect(); return l.bottom <= b.top + 1; })()")).GetBoolean());
        }
    }

    /// <summary>A failed read opens the tab all the same, saying why (the review's #111); the other tabs still read.</summary>
    [WindowsFact]
    public async Task AFailedRead_OpensTheTab_SayingWhy()
    {
        _backend.PromptList.Add("one");
        if (await QueuePageAsync(null!) is not { } page)
        {
            return;
        }

        await page.WaitAsync("window.NeonManage !== undefined", "manage.js");
        await page.EvalAsync("window.NeonManage.open('queue')");
        await page.WaitAsync(ManageShown + " && " + OnQueue, "the sheet on Queue");
        await page.WaitAsync("document.getElementById('manage-note').textContent === " + JsonSerializer.Serialize(WebUiText.ManageReadFailed), "why it's empty");   // once the page has its words
        await ClickTabAsync(page, "prompts");
        await page.WaitAsync(Rows + ".length === 1 && document.getElementById('manage-note').textContent === ''", "Prompts read, the note cleared");
    }

    // ── Races (the ctx-reset review, 2026-11-21) ──

    /// <summary>
    /// Neon.get wrapped for the race tests: <c>window.__hold = path</c> holds that path's next read (fetched at once, answered at
    /// <c>window.__release()</c>, so a held answer is the view as it was), <c>window.__fail = path</c> fails every read of it, and
    /// <c>window.__reads</c> counts the Queue reads asked for, <c>window.__statuses</c> their statuses as they arrive.
    /// </summary>
    private const string ReadsWrapped = "(() => { const real = Neon.get; window.__release = null; window.__hold = null; window.__fail = null; window.__reads = 0; window.__statuses = [];"
        + " Neon.get = (p, e) => { if (p === window.__fail) return Promise.resolve({ ok: false, status: 500, json: null }); if (p === '/api/queue') window.__reads++;"
        + " const got = real(p, e).then(r => { if (p === '/api/queue') window.__statuses.push(r.status); return r; });"
        + " if (window.__hold === p) { window.__hold = null; return new Promise(r => { window.__release = () => got.then(r); }); } return got; }; })()";

    private const string NoteSays = "document.getElementById('manage-note').textContent === ";

    /// <summary>
    /// A switch to Queue superseded by a state push whose own read fails (#8): the tab is drawn empty, saying why, never with the Prompts
    /// rows it came from still showing (and live) under Queue's name.
    /// </summary>
    [WindowsFact]
    public async Task ASwitchToQueue_SupersededByAFailedRefresh_DrawsTheTabEmpty_NotThePromptsRows()
    {
        _backend.PromptList.Add("one");
        if (await QueuePageAsync(QueueView()) is not { } page)
        {
            return;
        }

        await OpenQueueAsync(page);
        await ClickTabAsync(page, "prompts");
        await page.WaitAsync(Rows + ".length === 1", "the Prompts rows");
        await page.EvalAsync(ReadsWrapped);
        await page.EvalAsync("window.__hold = '/api/queue'");
        await ClickTabAsync(page, "queue");
        await page.WaitAsync("window.__release !== null && " + OnQueue, "the switch's read held");
        await page.EvalAsync("window.__fail = '/api/queue'");
        Publish("state", Json(State() with { QueueTag = "moved" }));   // the refresh it starts fails
        await page.WaitAsync(NoteSays + JsonSerializer.Serialize(WebUiText.ManageReadFailed), "the refresh's failure said");
        await page.EvalAsync("window.__release(); window.__released = true");
        await page.WaitAsync("window.__released === true", "released");
        await Task.Delay(300);
        Assert.True((await page.EvalAsync(OnQueue + " && " + Rows + ".length === 0 && " + QueueRows + ".length === 0")).GetBoolean(), "drawn empty");
    }

    /// <summary>
    /// The same race with a refresh the PC answers 304 (#8): the Queue rows it held are drawn, since the list shows another tab's; and a state
    /// push with the tag unchanged never starts a second read (the switch stamps the tag before it reads).
    /// </summary>
    [WindowsFact]
    public async Task ASwitchToQueue_AfterAnotherTab_DrawsA304sRows_AndAnUnchangedTagStartsNoRefresh()
    {
        _backend.PromptList.Add("one");
        if (await QueuePageAsync(QueueView()) is not { } page)
        {
            return;
        }

        await OpenQueueAsync(page);
        await ClickTabAsync(page, "prompts");
        await page.WaitAsync(Rows + ".length === 1", "the Prompts rows");
        await page.EvalAsync(ReadsWrapped);

        // The tag moved while Prompts showed, then a push with it unchanged mid-switch: one read (the tag held was the last Queue draw's).
        Publish("state", Json(State() with { QueueTag = "t2" }));
        await page.WaitAsync("state.queueTag === 't2'", "the tag moved on Prompts");
        await page.EvalAsync("window.__hold = '/api/queue'");
        await ClickTabAsync(page, "queue");
        await page.WaitAsync("window.__release !== null", "held");
        Publish("state", Json(State() with { QueueTag = "t2", Busy = true }));
        await page.WaitAsync("state.busy === true", "the push arrived");
        await Task.Delay(300);
        await page.EvalAsync("window.__release()");
        await page.WaitAsync(QueueRows + ".length > 0 && " + Rows + ".length === 0", "the Queue rows");
        await Task.Delay(300);
        Assert.Equal(1, (await page.EvalAsync("window.__reads")).GetInt32());

        // A real move with a 304: the refresh's held view is drawn over the Prompts rows.
        await ClickTabAsync(page, "prompts");
        await page.WaitAsync(Rows + ".length === 1", "the Prompts rows again");
        await page.EvalAsync("window.__hold = '/api/queue'");
        await ClickTabAsync(page, "queue");
        await page.WaitAsync("window.__release !== null && window.__reads === 2", "held again");
        Publish("state", Json(State() with { QueueTag = "t3" }));
        await page.WaitAsync("window.__reads === 3 && window.__statuses.length === 3 && window.__statuses[2] === 304", "the refresh's 304");
        await page.WaitAsync(QueueRows + ".length > 0 && " + Rows + ".length === 0", "the Queue rows drawn by the 304");
        await page.EvalAsync("window.__release()");
    }

    /// <summary>A close orphans a refresh in flight (#22): reopened at once, the sheet shows the new view, never the stale read's.</summary>
    [WindowsFact]
    public async Task AQuickCloseAndReopen_NeverDrawsAStaleRefresh()
    {
        if (await QueuePageAsync(QueueView()) is not { } page)
        {
            return;
        }

        await OpenQueueAsync(page);
        await page.EvalAsync(ReadsWrapped);
        await page.EvalAsync("window.__hold = '/api/queue'");
        _backend.QueueView = new WebQueueView([new WebQueuePcLine(0, "the stale one", 0)], [], "automatic", "empty", false, false, QueueMode.Names, QueueCancelMode.Names);
        Publish("state", Json(State() with { QueueTag = "moved" }));
        await page.WaitAsync("window.__release !== null && window.__statuses.length === 1 && window.__statuses[0] === 200", "the refresh read the stale view, held");
        await KeyAsync(page, "Escape", "document.body");
        await page.WaitAsync(ManageHidden, "closed");

        _backend.QueueView = new WebQueueView([new WebQueuePcLine(0, "the new one", 0)], [], "automatic", "empty", false, false, QueueMode.Names, QueueCancelMode.Names);
        await page.EvalAsync("document.getElementById('queue-button').click()");
        await page.WaitAsync(ManageShown + " && " + OnQueue + " && [...document.querySelectorAll('#manage-list .manage-text')].map(t => t.textContent).join('|') === 'the new one'", "the new view");
        await page.EvalAsync("window.__release(); window.__released = true");
        await page.WaitAsync("window.__released === true", "released");
        await Task.Delay(300);
        Assert.Equal("the new one", await page.TextAsync("[...document.querySelectorAll('#manage-list .manage-text')].map(t => t.textContent).join('|')"));
    }

    /// <summary>A ✕'s answer that lands after a switch to another tab (#9): said on the page's line, not on that tab's note.</summary>
    [WindowsFact]
    public async Task AnXsAnswer_AfterASwitch_IsSaidOnThePagesLine()
    {
        _backend.PromptList.Add("one");
        if (await QueuePageAsync(QueueView()) is not { } page)
        {
            return;
        }

        await OpenQueueAsync(page);
        await page.EvalAsync("(() => { const real = window.fetch; window.__held = []; window.fetch = (u, o) => String(u).includes('/api/queue/remove') ? new Promise(r => window.__held.push(() => real(u, o).then(r))) : real(u, o); })()");
        await page.EvalAsync(QueueRemoves + "[0].click(); " + QueueRemoves + "[0].click()");
        await page.WaitAsync("window.__held.length === 1", "the remove's post held");
        await ClickTabAsync(page, "prompts");
        await page.WaitAsync(Rows + ".length === 1", "on Prompts");
        _backend.QueueReply = new WebReply(WebOutcome.Ok, "Taken back.");
        await page.EvalAsync("window.__held.forEach(f => f())");
        await page.WaitAsync("document.getElementById('message').textContent === 'Taken back.'", "said on the page's line");
        Assert.Equal("", await page.TextAsync("document.getElementById('manage-note').textContent"));
        Assert.Equal(1, (await page.EvalAsync(Rows + ".length")).GetInt32());   // the refresh never drew Queue over it
    }

    /// <summary>
    /// Focus survives the Queue redraw (#14, #19): on a ✕ after a removal's redraw, on the group's checked radio after a redraw a state push
    /// started; and after a failed mode post (a 304 re-read, nothing redrawn) back on the checked radio, not the one the arrow reached.
    /// </summary>
    [WindowsFact]
    public async Task FocusSurvivesTheQueueRedraw_OnAnX_AndOnARadioGroup_AndAFailedPickGoesBack()
    {
        if (await QueuePageAsync(QueueView()) is not { } page)
        {
            return;
        }

        await OpenQueueAsync(page);
        _backend.QueueView = new WebQueueView([], [new WebQueueLine(4, "from the phone", false), new WebQueueLine(5, App.BotChat.ResumeLine, true)],
            "automatic", "empty", false, false, QueueMode.Names, QueueCancelMode.Names);
        await page.EvalAsync(QueueRemoves + "[0].focus(); " + QueueRemoves + "[0].click(); " + QueueRemoves + "[0].click()");
        await UntilAsync(() => _backend.QueueActions.Contains("remove 0"), "the PC line's remove");
        await page.WaitAsync("[...document.querySelectorAll('#manage-list .manage-text')].length === 2 && document.activeElement.classList.contains('manage-remove')", "focus on the ✕ left");

        await page.EvalAsync(ModeGroup + ".querySelector('[data-name=\"automatic\"]').focus({ preventScroll: true })");
        _backend.QueueView = new WebQueueView([], [new WebQueueLine(4, "from the phone", false)], "automatic", "empty", false, false, QueueMode.Names, QueueCancelMode.Names);
        Publish("state", Json(State() with { QueueTag = "moved" }));
        await page.WaitAsync("[...document.querySelectorAll('#manage-list .manage-text')].length === 1", "the push's redraw");
        Assert.Equal("automatic", await page.TextAsync(ModeGroup + ".contains(document.activeElement) && document.activeElement.dataset.name"));

        await page.EvalAsync("(() => { const real = window.fetch; window.fetch = (u, o) => String(u).includes('/api/queue/mode') ? Promise.resolve(new Response('', { status: 500 })) : real(u, o); })()");
        await KeyAsync(page, "ArrowRight", "document.activeElement");
        await Task.Delay(500);
        Assert.Equal("automatic", await page.TextAsync(ModeGroup + ".contains(document.activeElement) && document.activeElement.dataset.name"));
    }

    /// <summary>
    /// An open called off leaves the remembered tab (#21); one whose read fails opens all the same, saying why, and is remembered (2026-12-26:
    /// Prompts, History and Memory did nothing until then, the other three opened).
    /// </summary>
    [WindowsFact]
    public async Task AnOpenCalledOff_LeavesTheRememberedTab_AndAFailedOne_OpensSayingWhy()
    {
        if (await QueuePageAsync(QueueView()) is not { } page)
        {
            return;
        }

        const string Kept = "sessionStorage.getItem('neon.manageTab')";
        await page.EvalAsync("window.NeonManage.open('files')");
        await page.WaitAsync(ManageShown, "on Files");
        await KeyAsync(page, "Escape", "document.body");
        await page.WaitAsync(ManageHidden + " && " + Kept + " === 'files'", "closed, Files remembered");
        await page.EvalAsync(ReadsWrapped);
        await page.EvalAsync("window.__hold = '/api/memory'; setTimeout(() => window.NeonManage.open('memory'), 0)");
        await page.WaitAsync("window.__release !== null && manageOpen()", "opening on Memory");
        await KeyAsync(page, "Escape", "document.body");
        await page.WaitAsync("!manageOpen()", "called off");
        await page.EvalAsync("window.__release()");
        await Task.Delay(300);
        Assert.Equal("files", await page.TextAsync(Kept));

        await page.EvalAsync("window.__fail = '/api/history'; window.NeonManage.open('history')");
        await page.WaitAsync(ManageShown + " && document.getElementById('manage').dataset.tab === 'history' && " + NoteSays + JsonSerializer.Serialize(WebUiText.ManageReadFailed),
            "open on History, saying why");
        Assert.Equal("history", await page.TextAsync(Kept));
        Assert.Equal(0, (await page.EvalAsync("document.getElementById('manage-list').childElementCount")).GetInt32());
    }

    /// <summary>
    /// A re-read that fails keeps the rows it had and says why (2026-12-26), on each tab that re-reads on its own; the next that lands takes the
    /// sentence away.
    /// </summary>
    [WindowsTheory]
    [InlineData("queue", "/api/queue", ".manage-row")]
    [InlineData("sessions", "/api/sessions", ".session-row")]
    [InlineData("files", "/api/files", ".file-row")]
    public async Task AFailedReRead_KeepsTheRows_SayingWhy(string tab, string path, string row)
    {
        _backend.SessionsFor = _ => SessionsView(rows: [OlderRow]);
        _backend.FilesView = new WebFilesView([FileRowOf("report.csv")]);
        if (await QueuePageAsync(QueueView()) is not { } page)
        {
            return;
        }

        string rows = "document.querySelectorAll('#manage-list " + row + "').length";
        await page.WaitAsync("window.NeonManage !== undefined", "manage.js");
        await page.EvalAsync("window.NeonManage.open(" + JsonSerializer.Serialize(tab) + ")");
        await page.WaitAsync(ManageShown + " && " + rows + " > 0", "the rows");
        int before = (await page.EvalAsync(rows)).GetInt32();
        await page.EvalAsync(ReadsWrapped);
        await page.EvalAsync("window.__fail = " + JsonSerializer.Serialize(path) + "; reset()");
        await page.WaitAsync(NoteSays + JsonSerializer.Serialize(WebUiText.ManageReadFailed), "the failure said");
        Assert.Equal(before, (await page.EvalAsync(rows)).GetInt32());
        await page.EvalAsync("window.__fail = null; reset()");
        await page.WaitAsync(NoteSays + "'' && " + rows + " === " + before.ToString(System.Globalization.CultureInfo.InvariantCulture), "read again, the sentence gone");
    }
}

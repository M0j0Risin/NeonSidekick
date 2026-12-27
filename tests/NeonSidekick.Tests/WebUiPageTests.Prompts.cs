using System.Text.Json;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// The page's saved prompts (later on 2026-10-15, the user's ask; the 🗂️ sheet's fourth tab on 2026-12-26, 📣's own panel since 2026-12-27) in headless Edge: they are numbered as at the PC, a tap sends the
/// prompt and leaves the draft (2026-10-16, the user's ask; ➤ did until then), ✎ fills the draft with Undo (the tap's until then), an empty list says so, the filter past eight, Esc and Back close it, bare
/// <c>/prompts</c> sent opens it, the drawer and the sheet swap without leaving a stale entry, a picture tapped under it, a reload, focus, the
/// floating buttons under it, and a refusal's Send as a message sending the prompt.
/// </summary>
public sealed partial class WebUiPageTests
{
    private async Task<HeadlessPage?> PromptsPageAsync(int width = 390, IReadOnlyList<WebEntry>? entries = null, WebState? state = null, WebStrip? strip = null, params string[] prompts)
    {
        _backend.PromptList.AddRange(prompts);
        _backend.Snap = new WebSnapshot(entries ?? [], [], state ?? State(), WebUiText.Words, null, null, strip);
        return await SignedInAsync("/", width);
    }

    // The Prompts panel opened by 📣 (2026-12-27; a tab of the 🗂️ sheet until then). onPrompts false opens 🗂️ on the tab it was on last, a fresh page's
    // on Sessions.
    private static async Task OpenSheetAsync(HeadlessPage page, bool onPrompts = true)
    {
        await page.WaitAsync("window.NeonManage !== undefined", "manage.js");
        if (!onPrompts)
        {
            await page.EvalAsync("document.getElementById('manage-button').click()");
            await page.WaitAsync(ManageShown, "the sheet");
            return;
        }

        await page.EvalAsync("document.getElementById('prompts-button').click()");
        await page.WaitAsync(ManageShown, "the panel");
        await page.WaitAsync("document.getElementById('manage').dataset.tab === 'prompts' && document.querySelector('#manage-list .prompt-row, #manage-list .manage-none') !== null",
            "the Prompts panel");
    }

    [WindowsFact]
    public async Task ThePromptsTab_IsNumberedAsAtThePc_ATapSendsThePrompt_AndLeavesTheDraft()
    {
        if (await PromptsPageAsync(prompts: ["Summarize this.", "Review the diff"]) is not { } page)
        {
            return;
        }

        await page.EvalAsync("document.getElementById('draft').value = 'mine'");
        await OpenSheetAsync(page);
        Assert.Equal("1Summarize this.", await page.TextAsync("document.querySelector('.prompt-text').textContent"));
        Assert.Equal("prompt-text", await page.TextAsync("document.activeElement.className"));   // focus on the first row
        Assert.StartsWith(WebUiText.PromptsSend, await page.TextAsync("document.querySelector('.prompt-text').getAttribute('aria-label')"));

        await page.EvalAsync("document.querySelectorAll('.prompt-text')[1].click()");
        await page.WaitAsync(ManageHidden, "closed by the send");
        Assert.True(SpinWait.SpinUntil(() => !_backend.Sent.IsEmpty, TimeSpan.FromSeconds(5)));
        Assert.Equal("Review the diff", Assert.Single(_backend.Sent).Text);
        Assert.Equal("mine", await page.TextAsync("document.getElementById('draft').value"));
    }

    [WindowsFact]
    public async Task ARowsPencil_FillsTheDraft_WithUndo_SendsNothing_AndEscClosesTheSheet_FocusBackOnTheButton()
    {
        if (await PromptsPageAsync(prompts: ["Summarize this."]) is not { } page)
        {
            return;
        }

        await page.EvalAsync("document.getElementById('draft').value = 'mine'");
        await OpenSheetAsync(page);
        Assert.Equal(WebUiText.PromptsToDraft, await page.TextAsync("document.querySelector('.prompt-draft').getAttribute('aria-label')"));
        await page.EvalAsync("document.querySelector('.prompt-draft').click()");
        await page.WaitAsync(ManageHidden + " && document.getElementById('draft').value === 'Summarize this.\\nmine'", "the prompt on the draft");
        Assert.Equal("draft", await page.TextAsync("document.activeElement.id"));
        await page.EvalAsync("[...document.querySelectorAll('#message button')].find(b => b.textContent === '" + WebUiText.Undo + "').click()");
        await page.WaitAsync("document.getElementById('draft').value === 'mine'", "undone");
        Assert.Empty(_backend.Sent);

        await OpenSheetAsync(page);
        await page.EvalAsync("document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }))");
        await page.WaitAsync(ManageHidden, "Esc closes it");
        Assert.Equal("prompts-button", await page.TextAsync("document.activeElement.id"));
    }

    [WindowsFact]
    public async Task AnEmptyList_SaysSo_AndPastEight_TheFilterShows_AndBackCloses()
    {
        if (await PromptsPageAsync() is not { } page)
        {
            return;
        }

        await OpenSheetAsync(page);
        Assert.Equal(WebUiText.PromptsNone, await page.TextAsync("document.querySelector('.manage-none').textContent"));
        await page.EvalAsync("history.back()");
        await page.WaitAsync(ManageHidden, "Back closes it");

        _backend.PromptList.AddRange(Enumerable.Range(1, 9).Select(i => "prompt " + i));
        await OpenSheetAsync(page);
        Assert.False(await HiddenAsync(page, "manage-filter"));
        Assert.Equal("manage-filter", await page.TextAsync("document.activeElement.id"));
        await page.EvalAsync("const f = document.getElementById('manage-filter'); f.value = 'prompt 9'; f.dispatchEvent(new Event('input'))");
        Assert.Equal(1, (await page.EvalAsync("[...document.querySelectorAll('.prompt-row')].filter(r => !r.classList.contains('hidden')).length")).GetInt32());
    }

    [WindowsFact]
    public async Task BarePromptsSent_OpensTheSheet_AndARefusalsSendAsAMessage_SendsThePrompt()
    {
        if (await PromptsPageAsync(prompts: ["/nope"]) is not { } page)
        {
            return;
        }

        _backend.Reply = new WebReply(WebOutcome.Ok, Open: WebUiText.OpenPrompts);
        await page.EvalAsync("document.getElementById('draft').value = '/prompts'; document.getElementById('send').click()");
        await page.WaitAsync(ManageShown + " && document.getElementById('draft').value === ''", "the sheet, the line gone from the box");

        _backend.Reply = new WebReply(WebOutcome.Refused, "Unknown command: /nope", AsText: true);
        await page.EvalAsync("document.getElementById('draft').value = 'typed since'");
        await page.EvalAsync("document.querySelector('.prompt-text').click()");   // the /nope row's tap sends it (2026-10-16; its ➤ until then)
        await page.WaitAsync("[...document.querySelectorAll('#message button')].some(b => b.textContent === '" + WebUiText.SendAsMessage + "')", "the refusal");
        _backend.Reply = WebReply.Ok;
        await page.EvalAsync("[...document.querySelectorAll('#message button')].find(b => b.textContent === '" + WebUiText.SendAsMessage + "').click()");
        Assert.True(SpinWait.SpinUntil(() => _backend.Sent.Count(s => s.AsText) == 1, TimeSpan.FromSeconds(5)));
        Assert.Equal("/nope", _backend.Sent.Single(s => s.AsText).Text);   // the prompt, not the box's text
    }

    [WindowsFact]
    public async Task TheDrawerAndTheSheet_SwapPlaces_LeavingNoStaleEntry_EitherWay()
    {
        StripIds(1);
        if (await PromptsPageAsync(strip: Strip(null, 1), prompts: ["one"]) is not { } page)
        {
            return;
        }

        await page.WaitAsync("!document.getElementById('strip-button').classList.contains('hidden')", "🎞️");
        await page.EvalAsync("document.getElementById('strip-button').click()");
        await page.WaitAsync("!document.getElementById('strip').classList.contains('hidden')", "the drawer");
        await OpenSheetAsync(page);
        Assert.True(await HiddenAsync(page, "strip"));
        await page.EvalAsync("history.back()");
        await page.WaitAsync(ManageHidden + " && history.state === null", "Back: the page's own entry");

        await OpenSheetAsync(page);
        await page.EvalAsync("document.getElementById('strip-button').click()");
        await page.WaitAsync("!document.getElementById('strip').classList.contains('hidden') && " + ManageHidden, "the drawer in its place");
        await page.EvalAsync("history.back()");
        await page.WaitAsync("document.getElementById('strip').classList.contains('hidden') && history.state === null", "Back: the page's own entry");
    }

    [WindowsFact]
    public async Task APictureUnderTheSheet_OpensOverIt_AndBackReturnsToIt_AndAReloadLeavesNoEntry()
    {
        var entry = new WebEntry(1, "picture", "p", null, null, false, [new WebPicture(5, "a.png", "/favicon.svg", "/favicon.svg", "/favicon.svg", 64, 64, false)]);
        if (await PromptsPageAsync(entries: [entry], prompts: ["one"]) is not { } page)
        {
            return;
        }

        await page.WaitAsync("document.querySelectorAll('.entry.pictures .tile').length === 1", "the picture");
        await OpenSheetAsync(page);
        await page.EvalAsync("document.querySelector('.entry.pictures .tile').click()");
        await page.WaitAsync("!document.getElementById('overlay').classList.contains('hidden')", "the overlay");
        await page.EvalAsync("history.back()");
        await page.WaitAsync("document.getElementById('overlay').classList.contains('hidden') && " + ManageShown, "back on the sheet");
        Assert.True(await HiddenAsync(page, "to-bottom"));   // the floating buttons hide under it

        await page.EvalAsync("location.reload()");
        await page.WaitAsync("document.getElementById('manage-button') !== null && history.state === null", "a reload's own entry");
    }

    // ── The tab an open lands on, in every state (the ctx-reset review, 2026-11-21) ──

    /// <summary>Bare <c>/prompts</c> with the sheet open on Queue switches it to Prompts (#12; it did nothing), the entry kept.</summary>
    [WindowsFact]
    public async Task BarePrompts_WithTheSheetOpenOnQueue_SwitchesToPrompts()
    {
        _backend.PromptList.Add("one");
        if (await QueuePageAsync(QueueView()) is not { } page)
        {
            return;
        }

        await OpenQueueAsync(page);
        _backend.Reply = new WebReply(WebOutcome.Ok, Open: WebUiText.OpenPrompts);
        await page.EvalAsync("document.getElementById('draft').value = '/prompts'; document.getElementById('send').click()");
        await page.WaitAsync("document.getElementById('manage').dataset.tab === 'prompts' && " + Rows + ".length === 1 && history.state.manage === true", "switched to Prompts");
    }

    /// <summary>The drawer opened while the sheet still reads (#20): the sheet never shows over it, and the entry stays the drawer's.</summary>
    [WindowsFact]
    public async Task TheDrawer_OpenedWhileTheSheetReads_CallsTheSheetOff()
    {
        StripIds(1);
        if (await PromptsPageAsync(strip: Strip(null, 1), prompts: ["one"]) is not { } page)
        {
            return;
        }

        await page.WaitAsync("!document.getElementById('strip-button').classList.contains('hidden') && window.NeonManage !== undefined", "🎞️");
        await page.EvalAsync("(() => { const real = Neon.get; window.__release = null; Neon.get = (p, e) => window.__release === null && p === '/api/sessions' ? new Promise(r => { window.__release = () => real(p, e).then(r); }) : real(p, e); })()");
        await page.EvalAsync("setTimeout(() => document.getElementById('manage-button').click(), 0)");
        await page.WaitAsync("window.__release !== null && manageOpen()", "the sheet opening");
        await page.EvalAsync("document.getElementById('strip-button').click()");
        await page.WaitAsync("!document.getElementById('strip').classList.contains('hidden') && !manageOpen()", "the drawer, the open called off");
        await page.EvalAsync("window.__release(); window.__released = true");
        await page.WaitAsync("window.__released === true", "released");
        await Task.Delay(300);
        Assert.True((await page.EvalAsync(ManageHidden + " && !document.getElementById('strip').classList.contains('hidden') && history.state.drawer === true")).GetBoolean());
    }

    /// <summary>A ⏳ tap while the sheet opens on Prompts (#2): it opens on Queue, never the Prompts read's rows under a lit Queue tab.</summary>
    [WindowsFact]
    public async Task TheWaitingLines_TappedWhileTheSheetOpensOnPrompts_OpenItOnQueue()
    {
        _backend.PromptList.Add("one");
        if (await QueuePageAsync(QueueView(), State() with { Queued = ["from the phone"] }) is not { } page)
        {
            return;
        }

        await page.WaitAsync("!document.getElementById('queued').classList.contains('hidden') && window.NeonManage !== undefined", "the ⏳ line");
        await page.EvalAsync("(() => { const real = Neon.get; window.__release = null; Neon.get = (p, e) => window.__release === null && p === '/api/prompts' ? new Promise(r => { window.__release = () => real(p, e).then(r); }) : real(p, e); })()");
        await page.EvalAsync("setTimeout(() => window.NeonManage.open('prompts'), 0)");
        await page.WaitAsync("window.__release !== null && manageOpen()", "opening on Prompts");
        await page.EvalAsync("document.getElementById('queued').click()");
        await page.WaitAsync(ManageShown + " && document.getElementById('manage').dataset.tab === 'queue' && document.querySelectorAll('#manage-list .manage-row').length > 0", "open on Queue");
        await page.EvalAsync("window.__release(); window.__released = true");
        await page.WaitAsync("window.__released === true", "released");
        await Task.Delay(300);
        Assert.True((await page.EvalAsync("document.getElementById('manage').dataset.tab === 'queue' && " + Rows + ".length === 0 && history.state.manage === true")).GetBoolean());
    }
}

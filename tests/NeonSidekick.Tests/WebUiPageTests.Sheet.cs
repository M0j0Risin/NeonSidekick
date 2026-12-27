using System.Text.Json;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// The 🗂️ sheet's Prompts, History and Memory tabs, ↑/↓ and the draft box in headless Edge (2026-10-16, the user's asks): ⇪ saves the draft and keeps it; a row's 🗑️ asks
/// twice, disarms after 3 s and on Esc; the 💾 tab marks a turned-off memory and says when Memory mode is off; the sheet reopens on its last tab
/// and bare <c>/prompts</c> on Prompts; the 🕘 tab lists newest first and clears on two taps; ↑/↓ walk the history (a wrapped draft's caret
/// first, the dropdown's keys its own, a sent line at once, the ✕'s text back); a one-line draft shows no scrollbar.
/// </summary>
public sealed partial class WebUiPageTests
{
    private const string Draft = "document.getElementById('draft')";

    private const string Rows = "[...document.querySelectorAll('#manage-list .prompt-row')]";

    // A tab of the 🗂️ sheet, or the button of a view with none (Queue and Prompts, 2026-12-27).
    private static Task ClickTabAsync(HeadlessPage page, string tab) =>
        page.EvalAsync("(document.querySelector('.manage-tab[data-tab=\"" + tab + "\"]') || document.getElementById('" + tab + "-button')).click()");

    private static Task KeyAsync(HeadlessPage page, string key, string target = Draft) =>
        page.EvalAsync(target + ".dispatchEvent(new KeyboardEvent('keydown', { key: '" + key + "', bubbles: true, cancelable: true }))");

    private static Task SetDraftAsync(HeadlessPage page, string text, int? caret = null) =>
        page.EvalAsync("(() => { const d = " + Draft + "; d.focus(); d.value = " + JsonSerializer.Serialize(text) + "; d.dispatchEvent(new Event('input')); const c = "
            + (caret?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "d.value.length") + "; d.setSelectionRange(c, c); })()");

    // ── The tabs, ⇪ and 🗑️ ──

    [WindowsFact]
    public async Task SaveDraft_SavesThePrompt_AndKeepsTheDraft_AnEmptyDraftPostsNothing()
    {
        if (await PromptsPageAsync(prompts: ["one"]) is not { } page)
        {
            return;
        }

        await page.EvalAsync(Draft + ".value = 'two'");
        await OpenSheetAsync(page);
        await page.EvalAsync("document.getElementById('manage-action').click()");
        await page.WaitAsync(Rows + ".length === 2", "the saved prompt listed");
        Assert.Equal("two", Assert.Single(_backend.PromptsSaved));
        Assert.Equal("two", await page.TextAsync(Draft + ".value"));   // kept

        await page.EvalAsync(Draft + ".value = '   '");
        await page.EvalAsync("document.getElementById('manage-action').click()");
        await page.WaitAsync("document.getElementById('message').textContent === " + JsonSerializer.Serialize(WebUiText.DraftEmpty), "the empty draft said");
        Assert.Single(_backend.PromptsSaved);
    }

    [WindowsFact]
    public async Task ARowsTrash_AsksTwice_ThenDeletes_AndTheListIsReadAgain()
    {
        if (await PromptsPageAsync(prompts: ["one", "two"]) is not { } page)
        {
            return;
        }

        await OpenSheetAsync(page);
        await page.EvalAsync("document.querySelector('.row-delete').click()");
        Assert.True((await page.EvalAsync("document.querySelector('.row-delete').classList.contains('armed')")).GetBoolean());
        Assert.Empty(_backend.PromptsDeleted);

        await page.EvalAsync("document.querySelector('.row-delete').click()");
        await page.WaitAsync(Rows + ".length === 1 && " + Rows + "[0].textContent.includes('two')", "the first prompt gone");
        Assert.Equal(FakeWebUiBackend.PromptId(1), Assert.Single(_backend.PromptsDeleted));
    }

    [WindowsFact]
    public async Task AnArmedTrash_DisarmsAfterThreeSeconds_AndEscDisarmsBeforeItCloses()
    {
        if (await PromptsPageAsync(prompts: ["one"]) is not { } page)
        {
            return;
        }

        await OpenSheetAsync(page);
        const string Armed = "document.querySelector('.row-delete').classList.contains('armed')";
        await page.EvalAsync("document.querySelector('.row-delete').click()");
        await page.WaitAsync("!" + Armed, "disarmed after 3 s", seconds: 6);

        await page.EvalAsync("document.querySelector('.row-delete').click()");
        await KeyAsync(page, "Escape", "document");
        await page.WaitAsync("!" + Armed, "Esc disarms first");
        Assert.True((await page.EvalAsync(ManageShown)).GetBoolean());
        await KeyAsync(page, "Escape", "document");
        await page.WaitAsync(ManageHidden, "a second Esc closes the sheet");
        Assert.Empty(_backend.PromptsDeleted);
    }

    [WindowsFact]
    public async Task TheMemoryTab_MarksATurnedOffOne_SaysWhenTheModeIsOff_AndTheSheetReopensOnIt()
    {
        _backend.MemoryList.AddRange([new WebMemory("Likes tea.", false), new WebMemory("Uses Obsidian.", true)]);
        _backend.MemoryModeOff = true;
        _backend.Reply = new WebReply(WebOutcome.Ok, Open: WebUiText.OpenPrompts);
        if (await PromptsPageAsync(prompts: ["one"]) is not { } page)
        {
            return;
        }

        await OpenSheetAsync(page);
        await ClickTabAsync(page, "memory");
        await page.WaitAsync(Rows + ".length === 2 && document.querySelector('.manage-tab[data-tab=\"memory\"]').getAttribute('aria-selected') === 'true'", "the memories");
        Assert.Contains("· " + WebUiText.MemoryOff, await page.TextAsync(Rows + "[1].textContent"), StringComparison.Ordinal);
        Assert.Equal(WebUiText.MemoryModeOff, await page.TextAsync("document.getElementById('manage-note').textContent"));
        await page.EvalAsync("document.querySelectorAll('.row-delete')[1].click()");
        await page.EvalAsync("document.querySelectorAll('.row-delete')[1].click()");
        await page.WaitAsync(Rows + ".length === 1", "the turned-off memory deleted");
        Assert.Equal("Uses Obsidian.", Assert.Single(_backend.MemoriesDeleted));

        await page.EvalAsync("document.getElementById('manage-close').click()");
        await page.WaitAsync(ManageHidden, "closed");
        await OpenSheetAsync(page, onPrompts: false);
        await page.WaitAsync("document.getElementById('manage').dataset.tab === 'memory'", "reopened on the last tab");

        // Bare /prompts opens on Prompts, whatever tab was last.
        await page.EvalAsync("document.getElementById('manage-close').click()");
        await page.WaitAsync(ManageHidden, "closed");
        await page.EvalAsync(Draft + ".value = '/prompts'");
        await page.EvalAsync("document.getElementById('send').click()");
        await page.WaitAsync(ManageShown + " && document.getElementById('manage').dataset.tab === 'prompts'", "bare /prompts on its tab");
    }

    /// <summary>
    /// A memory edited from the 💾 tab (2026-10-18, the user's ask): a tap on its text opens its editor (its text, capped, Save off until it
    /// changes); Enter posts the edit and the tab is read again; Esc closes the editor alone; Turn off posts the off/on at once.
    /// </summary>
    [WindowsFact]
    public async Task TheMemoryTab_ATapEditsAMemory_EnterSaves_EscKeepsIt_TurnOffPostsAtOnce()
    {
        _backend.MemoryList.AddRange([new WebMemory("Likes tea.", false), new WebMemory("Uses Obsidian.", false)]);
        _backend.MemoryMaxChars = 300;
        if (await PromptsPageAsync(prompts: ["one"]) is not { } page)
        {
            return;
        }

        const string Area = "document.querySelector('.memory-edit-text')";
        await OpenSheetAsync(page);
        await ClickTabAsync(page, "memory");
        await page.WaitAsync(Rows + ".length === 2", "the memories");

        // Esc closes the editor, the sheet stays.
        await page.EvalAsync("document.querySelectorAll('.memory-row .prompt-text')[0].click()");
        await page.WaitAsync(Area + " !== null", "the editor");
        Assert.Equal("Likes tea.", await page.TextAsync(Area + ".value"));
        Assert.Equal(300, (await page.EvalAsync(Area + ".maxLength")).GetInt32());
        Assert.True((await page.EvalAsync("document.querySelector('.memory-edit-save').disabled")).GetBoolean());   // nothing changed yet
        await KeyAsync(page, "Escape", Area);
        await page.WaitAsync(Area + " === null", "the editor closed");
        Assert.True((await page.EvalAsync(ManageShown)).GetBoolean());
        Assert.Empty(_backend.MemoriesEdited);

        // Changed and Enter: the edit posted, the tab read again.
        await page.EvalAsync("document.querySelectorAll('.memory-row .prompt-text')[0].click()");
        await page.WaitAsync(Area + " !== null", "the editor again");
        await page.EvalAsync("(() => { const a = " + Area + "; a.value = 'Likes green tea.'; a.dispatchEvent(new Event('input')); })()");
        await KeyAsync(page, "Enter", Area);
        await page.WaitAsync(Rows + "[0].textContent.includes('Likes green tea.')", "the edited row");
        Assert.Equal(("Likes tea.", "Likes green tea."), Assert.Single(_backend.MemoriesEdited));

        // Turn off: posted at once, the row marked off.
        await page.EvalAsync("document.querySelectorAll('.memory-row .prompt-text')[1].click()");
        await page.WaitAsync("document.querySelector('.memory-edit-toggle') !== null", "the editor on the second");
        Assert.Equal(WebUiText.MemoryTurnOff, await page.TextAsync("document.querySelector('.memory-edit-toggle').textContent"));
        await page.EvalAsync("document.querySelector('.memory-edit-toggle').click()");
        await page.WaitAsync(Rows + "[1].textContent.includes('· " + WebUiText.MemoryOff + "')", "the row off");
        Assert.Equal(("Uses Obsidian.", true), Assert.Single(_backend.MemoriesToggled));
    }

    /// <summary>
    /// The six tabs in one order (2026-12-26: the two sheets became one, the user's ask), a fresh page on Sessions, ←/→ wrapping between the ends
    /// and focusing the tab they select (index.html's order and the script's agree), the last tab kept through a close and a reload, and bare
    /// <c>/prompts</c> on Prompts whatever it was.
    /// </summary>
    [WindowsFact]
    public async Task TheSheet_ReopensOnItsLastTab_AFreshOneOnSessions_AndTheTabsReadInOrder()
    {
        _backend.Reply = new WebReply(WebOutcome.Ok, Open: WebUiText.OpenPrompts);
        if (await PromptsPageAsync(prompts: ["one"]) is not { } page)
        {
            return;
        }

        static string On(string tab) => "document.getElementById('manage').dataset.tab === '" + tab + "'";
        static string OnTab(string tab) => On(tab) + " && document.activeElement.dataset.tab === '" + tab + "'";
        Assert.Equal("sessions,files,history,memory", await page.TextAsync("[...document.querySelectorAll('.manage-tab')].map(t => t.dataset.tab).join()"));
        await OpenSheetAsync(page, onPrompts: false);
        await page.WaitAsync(OnTab("sessions"), "a fresh sheet on Sessions");
        await KeyAsync(page, "ArrowLeft", "document.querySelector('.manage-tab[data-tab=\"sessions\"]')");
        await page.WaitAsync(OnTab("memory"), "← wraps to Memory");
        await KeyAsync(page, "ArrowRight", "document.querySelector('.manage-tab[data-tab=\"memory\"]')");
        await page.WaitAsync(OnTab("sessions"), "→ wraps to Sessions");

        await ClickTabAsync(page, "history");
        await page.WaitAsync(On("history"), "on History");
        await KeyAsync(page, "ArrowRight", "document.querySelector('.manage-tab[data-tab=\"history\"]')");
        await page.WaitAsync(OnTab("memory"), "→ on to Memory, focused");
        await page.EvalAsync("document.getElementById('manage-close').click()");
        await page.WaitAsync(ManageHidden + " && history.state === null", "closed");

        await page.EvalAsync("location.reload()");
        await page.WaitAsync("window.NeonManage !== undefined && !manageOpen() && history.state === null", "reloaded");
        await OpenSheetAsync(page, onPrompts: false);
        await page.WaitAsync(On("memory"), "Memory kept after a reload");
        await page.EvalAsync("document.getElementById('manage-close').click()");
        await page.WaitAsync(ManageHidden, "closed again");

        await page.EvalAsync(Draft + ".value = '/prompts'");
        await page.EvalAsync("document.getElementById('send').click()");
        await page.WaitAsync(ManageShown + " && " + On("prompts"), "bare /prompts on its tab");
    }

    /// <summary>
    /// ⏳ and 📣 in the draft's bar (2026-12-27, the user's ask; two of the 🗂️ sheet's tabs until then) open the same panel on their own view, its
    /// name in the tabs' place: one to another and to 🗂️ in place, on one history entry, a second tap closing, the keyboard back on the opener.
    /// </summary>
    [WindowsFact]
    public async Task QueueAndPrompts_OpenByTheirOwnButtons_UnderTheirName_WithNoTabs()
    {
        _backend.QueueView = QueueView();
        if (await PromptsPageAsync(prompts: ["one"]) is not { } page)
        {
            return;
        }

        const string Tabs = "!document.querySelector('.manage-tabs').classList.contains('hidden')";
        const string Title = "document.getElementById('manage-title')";
        const string Tap = "(id => { const b = document.getElementById(id); b.focus(); b.click(); })";
        static string Shown(string view) => ManageShown + " && document.getElementById('manage').dataset.tab === '" + view + "'";
        await page.WaitAsync("window.NeonManage !== undefined && document.getElementById('queue-button').title === 'Queue' && document.getElementById('prompts-button').getAttribute('aria-label') === 'Prompts'", "the buttons' names");
        int entries = (await page.EvalAsync("history.length")).GetInt32();

        await page.EvalAsync(Tap + "('queue-button')");
        await page.WaitAsync(Shown("queue") + " && document.activeElement === " + Title, "⏳'s panel, the keyboard on its name");
        Assert.Equal(WebUiText.QueueTab + " Queue false", await page.TextAsync(Title + ".textContent + ' ' + document.getElementById('manage').getAttribute('aria-label') + ' ' + (" + Tabs + ")"));
        Assert.True((await page.EvalAsync(Title + ".offsetParent !== null && getComputedStyle(" + Title + ").outlineStyle === 'none'")).GetBoolean());

        await page.EvalAsync(Tap + "('prompts-button')");
        await page.WaitAsync(Shown("prompts") + " && " + Rows + ".length === 1", "📣's in its place");
        Assert.Equal(WebUiText.PromptsTab + " false", await page.TextAsync(Title + ".textContent + ' ' + (" + Tabs + ")"));
        await page.EvalAsync(Tap + "('manage-button')");
        await page.WaitAsync(Shown("sessions") + " && " + Tabs, "🗂️'s, on its first tab");
        Assert.True((await page.EvalAsync(Title + ".offsetParent === null")).GetBoolean());
        Assert.Equal(entries + 1, (await page.EvalAsync("history.length")).GetInt32());

        await page.EvalAsync(Tap + "('queue-button')");
        await page.WaitAsync(Shown("queue"), "⏳'s again");
        await page.EvalAsync("history.back()");
        await page.WaitAsync(ManageHidden + " && history.state === null", "one Back closes it");
        Assert.Equal("queue-button", await page.TextAsync("document.activeElement.id"));
        await page.EvalAsync(Tap + "('prompts-button')");
        await page.WaitAsync(Shown("prompts"), "📣's again");
        await page.EvalAsync(Tap + "('prompts-button')");
        await page.WaitAsync(ManageHidden, "closed by a second tap");
        Assert.Equal("prompts-button", await page.TextAsync("document.activeElement.id"));
    }

    /// <summary>🗂️ opens on the last of its own tabs, whatever ⏳ or 📣 showed since, and on Sessions from a page that remembered Queue as a tab.</summary>
    [WindowsFact]
    public async Task TheSheetsButton_OpensTheLastOfItsTabs_NeverAPanelWithItsOwnButton()
    {
        _backend.QueueView = QueueView();
        if (await PromptsPageAsync(prompts: ["one"]) is not { } page)
        {
            return;
        }

        static string Shown(string view) => ManageShown + " && document.getElementById('manage').dataset.tab === '" + view + "'";
        await OpenSheetAsync(page, onPrompts: false);
        await ClickTabAsync(page, "files");
        await page.WaitAsync(Shown("files"), "on Files");
        await ClickTabAsync(page, "queue");
        await page.WaitAsync(Shown("queue"), "on Queue");
        Assert.Equal("files", await page.TextAsync("sessionStorage.getItem('neon.manageTab')"));
        await page.EvalAsync("document.getElementById('manage-close').click()");
        await page.WaitAsync(ManageHidden, "closed");
        await OpenSheetAsync(page, onPrompts: false);
        Assert.True((await page.EvalAsync(Shown("files"))).GetBoolean());
        await page.EvalAsync("document.getElementById('manage-close').click()");
        await page.WaitAsync(ManageHidden + " && history.state === null", "closed again");

        await page.EvalAsync("sessionStorage.setItem('neon.manageTab', 'queue'); location.reload()");
        await page.WaitAsync("window.NeonManage !== undefined && !manageOpen() && history.state === null && document.getElementById('manage').dataset.tab !== 'files'", "reloaded");
        await OpenSheetAsync(page, onPrompts: false);
        Assert.True((await page.EvalAsync(Shown("sessions"))).GetBoolean());
    }

    /// <summary>
    /// The feed's reset (a new conversation, a reconnect) reads the Memory tab again too (2026-12-26, the last-10 review's #21: another profile's
    /// memories stayed) and leaves an open editor its typed text.
    /// </summary>
    [WindowsFact]
    public async Task TheFeedsReset_LeavesAnOpenMemoryEditor_AndItsText()
    {
        _backend.MemoryList.Add(new WebMemory("Likes tea.", false));
        if (await PromptsPageAsync() is not { } page)
        {
            return;
        }

        await OpenSheetAsync(page);
        await ClickTabAsync(page, "memory");
        await page.WaitAsync(Rows + ".length === 1", "the memory");
        await page.EvalAsync("document.querySelector('.memory-row .prompt-text').click()");
        await page.EvalAsync("document.querySelector('.memory-edit-text').value = 'half typed'");
        await page.EvalAsync("reset()");
        Publish("state", Json(State(busy: true) with { QueueTag = "moved" }));
        await page.WaitAsync("state.busy === true", "a state with a moved tag");
        await Task.Delay(300);
        Assert.Equal("half typed", await page.TextAsync("document.querySelector('.memory-edit-text').value"));
        // Esc with focus elsewhere in the sheet: the editor first, then the sheet.
        await KeyAsync(page, "Escape", "document.body");
        Assert.True((await page.EvalAsync("document.querySelector('.memory-edit-text') === null && " + ManageShown)).GetBoolean());
        await KeyAsync(page, "Escape", "document.body");
        await page.WaitAsync(ManageHidden, "the sheet next");
    }

    [WindowsFact]
    public async Task TheHistoryTab_ListsNewestFirst_ARowFillsTheDraft_AndClearAllTakesTwoTaps()
    {
        _backend.HistoryLines.AddRange(["first", "second"]);
        if (await PromptsPageAsync() is not { } page)
        {
            return;
        }

        await OpenSheetAsync(page);
        await ClickTabAsync(page, "history");
        await page.WaitAsync(Rows + ".length === 2", "the history");
        Assert.Equal("second", await page.TextAsync(Rows + "[0].querySelector('.prompt-text').textContent"));

        await page.EvalAsync("document.getElementById('manage-action').click()");
        Assert.True((await page.EvalAsync("document.getElementById('manage-action').classList.contains('armed')")).GetBoolean());
        Assert.Equal(0, _backend.HistoryClears);
        await page.EvalAsync("document.getElementById('manage-action').click()");
        await page.WaitAsync("document.querySelector('.manage-none') && document.querySelector('.manage-none').textContent === " + JsonSerializer.Serialize(WebUiText.HistoryNone), "the history cleared");
        Assert.Equal(1, _backend.HistoryClears);
    }

    /// <summary>
    /// The sheet in the pages' style (2026-12-27, the user's ask): the open tab the accent alone, ✕ and the action bare, each row one box with its
    /// buttons inside, 44 px, and every kind of armed button red with no other row's buttons moved.
    /// </summary>
    [WindowsTheory]
    [InlineData(390)]
    [InlineData(900)]
    public async Task TheSheet_HasBareButtons_EachRowOneBox_AndWhatIsArmedIsRed(int width)
    {
        _backend.QueueView = QueueView();
        _backend.SessionsFor = _ => new WebSessionsView("p", [ManageRow], [], true);
        _backend.HistoryLines.AddRange(["first", "second"]);
        _backend.MemoryList.AddRange([new WebMemory("Likes tea.", false), new WebMemory("Uses Obsidian.", true)]);
        if (await PromptsPageAsync(width, prompts: ["one", "two"]) is not { } page)
        {
            return;
        }

        const string Bare = "(e => { const s = getComputedStyle(e); return s.backgroundColor === 'rgba(0, 0, 0, 0)' && (s.borderTopWidth === '0px' || s.borderTopColor === 'rgba(0, 0, 0, 0)'); })";
        const string Red = "getComputedStyle(document.body.appendChild(Object.assign(document.createElement('i'), { className: 'yt-delete armed' }))).backgroundColor";
        await OpenSheetAsync(page);
        string red = await page.TextAsync(Red);
        foreach (var (tab, button, count) in new[] { ("sessions", ".session-row", 1), ("queue", ".manage-remove", 2), ("prompts", ".row-delete", 2), ("history", ".prompt-row > button", 4), ("memory", ".row-delete", 2) })
        {
            await ClickTabAsync(page, tab);
            string buttons = "[...document.querySelectorAll('#manage-list " + button + "')]";
            await page.WaitAsync(buttons + ".length === " + count.ToString(System.Globalization.CultureInfo.InvariantCulture), tab + "'s rows");
            string name = tab is "queue" or "prompts" ? "document.getElementById('manage-title')" : "document.querySelector('.manage-tab.on')";
            Assert.True((await page.EvalAsync(Bare + "(" + name + ")")).GetBoolean(), tab + "'s name");
            Assert.Equal(await page.TextAsync("getComputedStyle(document.querySelector('header.top a.here')).color"), await page.TextAsync("getComputedStyle(" + name + ").color"));
            Assert.True((await page.EvalAsync(Bare + "(document.getElementById('manage-close')) && " + Bare + "(document.getElementById('manage-action'))")).GetBoolean(), tab + "'s bar");
            if (tab != "sessions")
            {
                Assert.True((await page.EvalAsync(buttons + ".every(b => { const r = b.getBoundingClientRect(), box = b.parentNode.getBoundingClientRect(); return " + Bare
                    + "(b) && r.height >= 43 && r.width >= 43.5 && r.top >= box.top && r.bottom <= box.bottom && r.right <= box.right && getComputedStyle(b.parentNode).borderTopWidth === '1px'; })")).GetBoolean(), tab + "'s buttons in their rows");
            }

            if (tab == "history")
            {
                buttons = "[document.getElementById('manage-action')]";   // its rows' ➤ and text arm nothing; the bar's clear all does
            }

            string others = "JSON.stringify([...document.querySelectorAll('#manage-list > *')].filter(r => !r.contains(" + buttons + "[0])).map(r => [...r.children].map(c => c.getBoundingClientRect().left)))";
            string before = await page.TextAsync(others);
            await page.EvalAsync(buttons + "[0].click()");
            await page.WaitAsync(buttons + "[0].classList.contains('armed')", tab + "'s armed");
            Assert.Equal(red, await page.TextAsync("getComputedStyle(" + buttons + "[0]).backgroundColor"));
            Assert.True((await page.EvalAsync(buttons + "[0].getBoundingClientRect().width >= " + (tab == "history" ? "0" : "43.5"))).GetBoolean(), tab + "'s second tap as wide");
            Assert.Equal(before, await page.TextAsync(others));
        }

        // The keyboard's ring: inside the button, so neither the list's edge nor the row cuts it.
        await ClickTabAsync(page, "prompts");
        await page.WaitAsync("document.querySelectorAll('#manage-list .row-delete').length === 2", "the prompts again");
        Assert.True((await page.EvalAsync("[...document.querySelectorAll('#manage-list button')].every(b => parseFloat(getComputedStyle(b).outlineOffset) < 0 && getComputedStyle(b.parentNode).overflow === 'visible')")).GetBoolean());
        Assert.True((await page.EvalAsync(NoSidewaysScroll)).GetBoolean());
    }

    [WindowsFact]
    public async Task AtThreeHundredTwentyPixels_TheSheetsBarFits()
    {
        if (await PromptsPageAsync(width: 320, prompts: ["one"]) is not { } page)
        {
            return;
        }

        await OpenSheetAsync(page);
        Assert.True((await page.EvalAsync("document.documentElement.scrollWidth <= innerWidth")).GetBoolean());
        Assert.True((await page.EvalAsync("document.getElementById('manage-close').getBoundingClientRect().right <= innerWidth")).GetBoolean());
    }

    /// <summary>
    /// No width puts one of the bar's buttons under another (2026-12-17, the Mac pass: from 425 px, where app.css's fixed line showed the
    /// words, the tabs (four then, six since 2026-12-26) ran under ⇪ from draft up to 560 px and under ✕ up to 445 px, while the old test, reading only the bar's and each
    /// tab's own scroll widths, passed; the strip spilled over without scrolling). On each tab: no visible button's box starts before the one
    /// left of it ends, nothing scrolls, and each word left showing is whole. A wide screen keeps every word.
    /// </summary>
    [WindowsTheory]
    [InlineData(320)]
    [InlineData(360)]
    [InlineData(425)]
    [InlineData(430)]
    [InlineData(445)]
    [InlineData(480)]
    [InlineData(520)]
    [InlineData(560)]
    [InlineData(580)]
    [InlineData(700)]
    [InlineData(900)]
    public async Task AtAnyWidth_TheSheetsBar_PutsNoButtonUnderAnother(int width)
    {
        if (await PromptsPageAsync(width: width, prompts: ["one"]) is not { } page)
        {
            return;
        }

        const string Clear = "(() => { const bar = document.querySelector('#manage .sheet-bar'); const strip = bar.querySelector('.manage-tabs');"
            + " const shown = [...bar.querySelectorAll('button')].filter(b => b.offsetParent !== null).map(b => b.getBoundingClientRect());"
            + " return shown.every((r, i) => i === 0 || r.left >= shown[i - 1].right - 0.5)"
            + " && bar.scrollWidth <= bar.clientWidth + 1 && strip.scrollWidth <= strip.clientWidth + 1 && document.documentElement.scrollWidth <= innerWidth"
            + " && [...bar.querySelectorAll('button')].every(b => b.scrollWidth <= b.clientWidth + 1); })()";
        const string Words = "[...document.querySelectorAll('#manage .sheet-bar .tab-word')].filter(w => w.textContent).every(w => getComputedStyle(w).display !== 'none')";
        await OpenSheetAsync(page);
        foreach (string tab in (string[])["prompts", "sessions", "files", "queue", "history", "memory"])
        {
            await ClickTabAsync(page, tab);
            await page.WaitAsync("document.getElementById('manage').dataset.tab === '" + tab + "'", "on " + tab);
            await page.WaitAsync(Clear, "no button under another on " + tab + " at " + width + " px", seconds: 5,
                show: "[...document.querySelectorAll('#manage .sheet-bar button')].filter(b => b.offsetParent !== null).map(b => (b.id || b.dataset.tab) + ' '"
                    + " + Math.round(b.getBoundingClientRect().left) + '-' + Math.round(b.getBoundingClientRect().right)).join(', ')");
            if (width >= 900)
            {
                Assert.True((await page.EvalAsync(Words)).GetBoolean(), "every word on " + tab);
            }
        }
    }

    /// <summary>
    /// History's armed "Clear all?" on the smallest pages (2026-12-26): it has no glyph and must be read. At 320 px it fits beside the four tabs
    /// (six until 2026-12-27); in a smaller window they scroll inside their own strip for as long as it stands, the History tab in view, the armed
    /// button and ✕ whole on the page, which doesn't scroll sideways.
    /// </summary>
    [WindowsTheory]
    [InlineData(280, true)]
    [InlineData(320, false)]
    public async Task AnArmedClearAll_IsReadWhole_TheTabsScrollingWhereTheyMust(int width, bool scrolls)
    {
        _backend.HistoryLines.AddRange(["first", "second"]);
        if (await PromptsPageAsync(width: width) is not { } page)
        {
            return;
        }

        await OpenSheetAsync(page);
        await ClickTabAsync(page, "history");
        await page.WaitAsync(Rows + ".length === 2", "the history");
        const string Scrolls = "(() => { const s = document.querySelector('#manage .manage-tabs'); return s.scrollWidth > s.clientWidth + 1 && getComputedStyle(s).overflowX === 'auto'; })()";
        Assert.False((await page.EvalAsync(Scrolls)).GetBoolean());
        await page.EvalAsync("document.getElementById('manage-action').click()");
        await page.WaitAsync("document.getElementById('manage-action').textContent === " + JsonSerializer.Serialize(WebUiText.ClearAllArmed), "armed, in words");
        Assert.Equal(scrolls, (await page.EvalAsync(Scrolls)).GetBoolean());
        Assert.True((await page.EvalAsync("(() => { const a = document.getElementById('manage-action'), x = document.getElementById('manage-close'), s = document.querySelector('#manage .manage-tabs').getBoundingClientRect();"
            + " const ar = a.getBoundingClientRect(), xr = x.getBoundingClientRect(), t = document.querySelector('#manage .manage-tab.on').getBoundingClientRect();"
            + " return a.scrollWidth <= a.clientWidth + 1 && s.right <= ar.left + 0.5 && ar.right <= xr.left + 0.5 && xr.right <= innerWidth"
            + " && t.left >= s.left - 1 && t.right <= s.right + 1 && document.documentElement.scrollWidth <= innerWidth; })()")).GetBoolean());
        await KeyAsync(page, "Escape", "document.body");
        await page.WaitAsync("!document.getElementById('manage-action').classList.contains('armed')", "disarmed");
        Assert.False((await page.EvalAsync(Scrolls)).GetBoolean());
    }

    // ── ↑/↓ ──

    [WindowsFact]
    public async Task UpAndDown_WalkTheHistory_AndPastTheNewestBringTheDraftBack()
    {
        _backend.HistoryLines.AddRange(["first", "second"]);
        if (await PromptsPageAsync() is not { } page)
        {
            return;
        }

        await SetDraftAsync(page, "mine");
        await KeyAsync(page, "ArrowUp");
        await page.WaitAsync(Draft + ".value === 'second'", "the newest");
        await KeyAsync(page, "ArrowUp");
        await page.WaitAsync(Draft + ".value === 'first'", "the older");
        await KeyAsync(page, "ArrowUp");   // the oldest: stays
        await KeyAsync(page, "ArrowDown");
        await page.WaitAsync(Draft + ".value === 'second'", "forward again");
        await KeyAsync(page, "ArrowDown");
        await page.WaitAsync(Draft + ".value === 'mine'", "the draft in progress back");
        Assert.True((await page.EvalAsync(Draft + ".selectionStart === " + Draft + ".value.length")).GetBoolean());
    }

    [WindowsFact]
    public async Task AWalk_KeepsItsLine_WhenTheAppsLinesChangeUnderIt()
    {
        // 2026-10-19 (the code review): a re-read at focus kept the walk's place, which then named another line.
        _backend.HistoryLines.AddRange(["a", "b", "c"]);
        if (await PromptsPageAsync() is not { } page)
        {
            return;
        }

        await SetDraftAsync(page, "mine");
        await KeyAsync(page, "ArrowUp");
        await KeyAsync(page, "ArrowUp");
        await page.WaitAsync(Draft + ".value === 'b'", "walked to b");

        // The PC added two lines and the oldest went at the cap; the box takes focus again.
        lock (_backend.ListsGate)
        {
            _backend.HistoryLines.Clear();
            _backend.HistoryLines.AddRange(["b", "c", "d", "e"]);
        }
        await page.EvalAsync(Draft + ".dispatchEvent(new Event('focus'))");
        await page.WaitAsync("msgHistory.lines.length === 4", "the lines read again");

        await KeyAsync(page, "ArrowDown");
        await page.WaitAsync(Draft + ".value === 'c'", "the line after b, not two past it");
        await KeyAsync(page, "ArrowDown");
        await KeyAsync(page, "ArrowDown");
        await page.WaitAsync(Draft + ".value === 'e'", "the newest");
        await KeyAsync(page, "ArrowDown");
        await page.WaitAsync(Draft + ".value === 'mine'", "the draft set aside, kept");
    }

    [WindowsFact]
    public async Task OnAWrappedDraft_UpMovesTheCaretFirst_AndRecallsFromTheStart()
    {
        _backend.HistoryLines.Add("older");
        if (await PromptsPageAsync() is not { } page)
        {
            return;
        }

        await SetDraftAsync(page, "line one\nline two");   // the caret at the end, on the second row
        await KeyAsync(page, "ArrowUp");
        await Task.Delay(300);
        Assert.Equal("line one\nline two", await page.TextAsync(Draft + ".value"));

        await page.EvalAsync(Draft + ".setSelectionRange(0, 0)");
        await KeyAsync(page, "ArrowUp");
        await page.WaitAsync(Draft + ".value === 'older'", "recalled from the start");
    }

    [WindowsFact]
    public async Task WithTheDropdownOpen_UpIsTheLists()
    {
        _backend.HistoryLines.Add("older");
        _backend.Completion = new WebCompletion(0, 0, 3, [new WebCompletionItem("/tree", "a tree", "/tree "), new WebCompletionItem("/test", "a test", "/test ")], false);
        if (await PromptsPageAsync() is not { } page)
        {
            return;
        }

        await SetDraftAsync(page, "/tr");
        await page.WaitAsync("!document.getElementById('complete').classList.contains('hidden')", "the dropdown");
        await KeyAsync(page, "ArrowUp");
        await Task.Delay(300);
        Assert.Equal("/tr", await page.TextAsync(Draft + ".value"));
    }

    [WindowsFact]
    public async Task ALineSent_IsRecalledAtOnce_AndTheClearedTextComesBack()
    {
        if (await PromptsPageAsync() is not { } page)
        {
            return;
        }

        await SetDraftAsync(page, "hello there");
        await page.EvalAsync("document.getElementById('send').click()");
        await page.WaitAsync(Draft + ".value === ''", "sent");
        await KeyAsync(page, "ArrowUp");
        await page.WaitAsync(Draft + ".value === 'hello there'", "the sent line recalled");

        await SetDraftAsync(page, "half a thought");
        await page.EvalAsync("document.getElementById('clear-draft').click()");
        await page.WaitAsync(Draft + ".value === ''", "cleared");
        await KeyAsync(page, "ArrowUp");
        await page.WaitAsync(Draft + ".value === 'half a thought'", "the cleared text back, as Esc's at the PC");
        await KeyAsync(page, "ArrowUp");
        await page.WaitAsync(Draft + ".value === 'hello there'", "then the history");
    }

    // ── The draft box (the user's screenshot: a scrollbar under the ✕) ──

    [WindowsFact]
    public async Task AOneLineDraft_ShowsNoScrollbar_AndACappedOne_KeepsTheClearButtonOffItsScrollbar()
    {
        if (await PromptsPageAsync(width: 800) is not { } page)
        {
            return;
        }

        await SetDraftAsync(page, "one line");
        Assert.True((await page.EvalAsync(Draft + ".scrollHeight <= " + Draft + ".clientHeight")).GetBoolean());
        Assert.Equal("hidden", await page.TextAsync("getComputedStyle(" + Draft + ").overflowY"));

        await SetDraftAsync(page, string.Join('\n', Enumerable.Range(1, 80).Select(i => "line " + i)));
        Assert.Equal("auto", await page.TextAsync("getComputedStyle(" + Draft + ").overflowY"));
        Assert.True((await page.EvalAsync(
            "(() => { const d = " + Draft + ".getBoundingClientRect(), x = document.getElementById('clear-draft').getBoundingClientRect(); return x.right <= d.left + " + Draft + ".clientLeft + " + Draft + ".clientWidth + 0.5; })()")).GetBoolean());
    }

    /// <summary>
    /// A failed read on Prompts, History or Memory (the ctx-reset review's #1, 2026-11-21): the tab drawn empty, saying why, never the tab
    /// before's rows (a Queue ✕ still live) under its name; focus kept in the sheet.
    /// </summary>
    [WindowsTheory]
    [InlineData("prompts", "/api/prompts")]
    [InlineData("history", "/api/history")]
    [InlineData("memory", "/api/memory")]
    public async Task AFailedReadOnATab_DrawsItEmpty_NeverTheTabBeforesRows(string tab, string path)
    {
        if (await QueuePageAsync(QueueView()) is not { } page)
        {
            return;
        }

        await OpenQueueAsync(page);
        await page.EvalAsync(QueueRemoves + "[0].focus()");
        await page.EvalAsync("(() => { const real = Neon.get; Neon.get = (p, e) => p === " + JsonSerializer.Serialize(path) + " ? Promise.resolve({ ok: false, status: 500, json: null }) : real(p, e); })()");
        await ClickTabAsync(page, tab);
        await page.WaitAsync("document.getElementById('manage').dataset.tab === " + JsonSerializer.Serialize(tab)
            + " && document.getElementById('manage-note').textContent === " + JsonSerializer.Serialize(WebUiText.ManageReadFailed), "the failure said");
        Assert.Equal(0, (await page.EvalAsync("document.getElementById('manage-list').childElementCount")).GetInt32());
        Assert.True((await page.EvalAsync("document.getElementById('manage').contains(document.activeElement)")).GetBoolean(), "focus in the sheet");
    }
}

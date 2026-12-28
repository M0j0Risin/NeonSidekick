// NeonSidekick's Web UI, the 🗂️ sheet: one footer panel for what the phone keeps and manages at the PC. 🗂️ opens it on its four tabs, in index.html's
// order: 💬 Sessions, 📄 Files, 🕘 History, 💾 Memory. ⏳ and 📣 in the draft's bar open the same panel on Queue or Prompts, its name in the tabs' place
// (2026-12-27, the user's ask: both are used while writing). All six were tabs for a day from 2026-12-26 (the compose row was too cramped for more
// buttons on a phone, before the bar under the draft); until then the last four were a second sheet in chat.js, and the two swapped their history entries.
// The rules every tab, those two views too, shares:
// - 🗂️ opens the tab used last (neon.manageTab in sessionStorage; Sessions on a fresh page), a command or a button the one asked for: the ⏳ lines
//   and bare /queue open Queue, bare /prompts Prompts, /sessions and /sessions here Sessions. A tap on the button of the view open closes it, on
//   another one switches in place. The tab is remembered once the open lands, so one called
//   off leaves it (a review, 2026-11-21). A second open while one reads takes its place.
// - Each tab is read from the app as it shows. One serial for every read: an older answer never draws over a newer one, and a close, a tab switch
//   or a later read drops those in flight. A 304 that brings back the view drawn already draws nothing, so an armed ✕ survives (the review's #91).
// - A tab switch empties the list at once: never the tab before's rows under the new name. A read that fails as a tab opens leaves it empty,
//   saying why; a re-read that fails keeps the rows showing and says why. Either is asked again with a state push a few seconds on.
// - Every tab re-reads on the feed's reset, Sessions, Files and Queue also when the state's tag for them moves, the others after a change made
//   here or a profile switch. A redraw keeps the filter's words, the keyboard's row and an open memory editor, and the same rows aren't redrawn
//   (2026-12-26, the last-10 review: until then it threw them away).
// - One footer panel at a time: the sheet, the picture drawer and the usage card replace each other. One history entry ({manage}) whatever the
//   tab, handed over with the drawer's (replaceState), never back-then-push, whose late pop would take the new entry with it. Esc, Back, ✕, a tap
//   on the transcript or a question arriving close it; a picture tapped under it opens the overlay over it.
// - A 🗑️, a ✕ or clear all takes two taps (Neon.armTwice: the first arms it for 3 s); Esc closes an open memory editor, then disarms, then
//   closes the sheet.
// Loaded after chat.js as a classic deferred script: chat.js's globals (words, state, el, post, say, draft, takeDraft, sendText, msgHistory,
// drawerOpen, usageCard…) are read at call time, and chat.js reaches this sheet through window.NeonManage alone.
// Every row text is user or model text, set with textContent through el().
'use strict';

(() => {
  const button = document.getElementById('manage-button');
  const sheet = document.getElementById('manage');
  if (!button || !sheet) return;
  const bar = sheet.querySelector('.sheet-bar');
  const strip = sheet.querySelector('.manage-tabs');
  const title = document.getElementById('manage-title');
  // The views with a button of their own in the draft's bar and no tab.
  const own = { queue: document.getElementById('queue-button'), prompts: document.getElementById('prompts-button') };
  const openers = [button, ...Object.values(own)];
  const opener = t => own[t] || button;
  const tabEls = [...sheet.querySelectorAll('.manage-tab')];
  const ManageTabs = tabEls.map(t => t.dataset.tab);   // index.html's order: ←/→ step through this
  const closeBtn = document.getElementById('manage-close');
  const note = document.getElementById('manage-note');
  const filter = document.getElementById('manage-filter');
  Neon.filterLine(filter);
  const list = document.getElementById('manage-list');
  let action = document.getElementById('manage-action');   // the bar's action button as it stands (each tab's is a fresh one)
  let open = false;
  let opening = false;
  let want = null;   // the tab an open still reading lands on
  const isView = t => ManageTabs.includes(t) || !!own[t];
  let lastTab = ManageTabs[0];   // the one 🗂️ opens on
  try { if (ManageTabs.includes(sessionStorage.getItem('neon.manageTab'))) lastTab = sessionStorage.getItem('neon.manageTab'); } catch { /* private mode */ }
  let tab = lastTab;   // the view open, or open last
  let reading = 0;   // a read's serial, the search's too: an older answer never draws over a newer one (the review's #112)
  let openSerial = 0;   // bumped by hide and close: an open still reading when the sheet was sent away never shows (the review's #132)
  let drawn = null;   // the view last drawn: a 304 bringing it back draws nothing (the review's #91); null while another tab's rows show
  let drawnKey = '';   // what those rows were drawn from, whole: the same again draws nothing, so an armed row and the focus stay (the last-10 review's #61)
  let drawnProfile = null;   // whose rows they are (its #21)
  let failedAt = 0;   // when the open tab's last read failed, 0 once one is asked: a state push asks again (its #68)
  let stamp = null;   // the state's tag the open tab was read at (Sessions, Files and Queue)
  let filterRows = null;   // the rows the filter box narrows here (Prompts, History, Memory); null elsewhere

  // The view chosen, a tab remembered for this browser tab.
  function setTab(t) {
    tab = t;
    if (own[t]) return;
    lastTab = t;
    try { sessionStorage.setItem('neon.manageTab', t); } catch { /* private mode */ }
  }

  function tabLabel(t) {
    return {
      sessions: words.sessionsTab || '💬 Sessions', files: words.filesTab || '📄 Files', queue: words.queueTab || '⏳ Queue',
      prompts: words.promptsTab || '📣 Prompts', history: words.historyTab || '🕘 History', memory: words.memoryTab || '💾 Memory',
    }[t] || t;
  }

  // The panel's name: its own view's, or what the tabs hold.
  function sheetName() {
    return own[tab] ? tabWord(tab) : words.manageButton || 'Sessions, files, history and memory';
  }

  function tabWord(t) {
    return tabLabel(t).split(' ').slice(1).join(' ');
  }

  // The button of the view open stands on the circle.
  function paintOpeners() {
    for (const b of openers) {
      const on = open && opener(tab) === b;
      b.classList.toggle('on', on);
      b.setAttribute('aria-expanded', on ? 'true' : 'false');
    }
  }

  function paintTabs() {
    sheet.dataset.tab = tab;
    title.dataset.tab = tab;
    title.textContent = tabLabel(tab);
    title.classList.toggle('hidden', !own[tab]);
    strip.classList.toggle('hidden', !!own[tab]);
    sheet.setAttribute('aria-label', sheetName());
    paintOpeners();
    for (const t of tabEls) {
      const on = t.dataset.tab === tab;
      t.setAttribute('aria-selected', on ? 'true' : 'false');
      t.tabIndex = on ? 0 : -1;
      t.classList.toggle('on', on);
    }
  }

  // The app's words, sent with every snapshot; an open tab's action wears them too, and the bar is fitted to them.
  function paintWords() {
    const name = words.manageButton || 'Sessions, files, history and memory';
    button.setAttribute('aria-label', name);
    button.title = name;
    for (const t of Object.keys(own)) {
      own[t].setAttribute('aria-label', tabWord(t));
      own[t].title = tabWord(t);
    }
    closeBtn.setAttribute('aria-label', words.closeManage || 'Close');
    closeBtn.title = words.closeManage || 'Close';
    for (const t of tabEls) {
      const label = tabLabel(t.dataset.tab);
      t.querySelector('.tab-glyph').textContent = label.split(' ')[0];
      t.querySelector('.tab-word').textContent = label.split(' ').slice(1).join(' ');
      t.setAttribute('aria-label', label);
      t.title = label;
    }
    paintTabs();
    if (open) paintAction();
  }

  // The bar's action: ⇪ from draft (the PC pane's words) on Prompts and Memory, a two-tap clear all on History, none on the others.
  function paintAction() {
    Neon.disarm();
    const focused = document.activeElement === action;
    const fresh = action.cloneNode(false);   // its listeners gone with the old one
    action.replaceWith(fresh);
    action = fresh;
    const paint = Tabs[tab].action;
    fresh.classList.toggle('hidden', !paint);
    if (paint) paint(fresh);
    fitBar();
    if (focused) { if (paint) fresh.focus({ preventScroll: true }); else focusTab(); }
  }

  // The action's label as its glyph and its words, so a narrow phone shows the glyph alone (the whole label kept for a screen reader).
  function actionLabel(b, text) {
    const space = text.indexOf(' ');
    const glyph = space > 0 && !/^[A-Za-z]/.test(text) ? text.slice(0, space) : '';
    b.replaceChildren(el('span', 'tab-glyph', glyph), el('span', 'tab-word', glyph ? text.slice(space + 1) : text));
    b.classList.toggle('has-glyph', !!glyph);
    b.setAttribute('aria-label', text);
    b.title = text;
    fitBar();
  }

  function saveAction(b) {
    actionLabel(b, words.saveDraft || '⇪ from draft');
    b.addEventListener('click', () => {
      if (!draft.value.trim()) { say(words.draftEmpty || 'The draft is empty.'); return; }
      sheetChange(tab === 'memory' ? '/api/memory/save' : '/api/prompts/save', { text: draft.value });   // the draft stays
    });
  }

  function clearAction(b) {
    Neon.armTwice(b, on => {
      b.classList.toggle('armed', on);
      actionLabel(b, on ? (words.clearAllArmed || 'Clear all?') : (words.clearAll || '🗑️ clear all'));
    }, async () => {
      const r = await sheetChange('/api/history/clear', {});
      if (r.ok) { msgHistory.lines = []; msgHistory.cleared = []; historyReset(); }
    });
  }

  // The bar's words as far as they fit (2026-12-17, the Mac pass: from 425 px, where app.css's fixed line shows the words, the tabs ran under
  // ⇪ from draft and under ✕, in Safari and Chrome alike, the strip spilling over without a scroll). Measured, so a phone's own font decides:
  // every word first; if the bar or the tab strip overflows, the action's word goes (its glyph and aria-label stay), then the tabs' words, then
  // (2026-12-26, for six tabs at 320 px, four since 2026-12-27) half their side padding. What still doesn't fit in the smallest window is History's armed "Clear all?", which has no glyph and
  // must be read: the strip scrolls for those 3 seconds, the tab that is on in view. Again at each resize (the observer below), each action
  // label and each tab; a hidden sheet waits for its first size.
  const RetryFailedMs = 3000;
  const Tight = ['tight-action', 'tight-tabs', 'tight-pads', 'tight-scroll'];

  function fitBar() {
    if (!bar.clientWidth) return;
    strip.scrollLeft = 0;
    bar.classList.remove(...Tight);
    const over = () => bar.scrollWidth > bar.clientWidth + 1 || strip.scrollWidth > strip.clientWidth + 1;
    for (const step of Tight) {
      if (!over()) return;
      bar.classList.add(step);
    }
    if (own[tab]) return;   // no tabs to bring into view
    const on = tabEls[ManageTabs.indexOf(tab)].getBoundingClientRect();
    strip.scrollLeft = Math.max(0, on.right - strip.getBoundingClientRect().right);
  }

  if ('ResizeObserver' in window) new ResizeObserver(fitBar).observe(bar);

  function show(on) {
    const was = nearBottom();
    open = on;
    sheet.classList.toggle('hidden', !on);
    paintOpeners();   // on a circle, as 🔊 is (2026-12-26, the user's ask)
    if (!on) {
      Neon.disarm();
      closeMemoryEditor(false);
      dropReads();   // a quick reopen never meets an older read's rows (a review, 2026-11-21)
      refused = '';
    }
    keepBottom(was);
    floatSoon();
  }

  // Every read in flight dropped, and a Sessions search still waiting to go: after a tab switch it would have dropped the new tab's read.
  function dropReads() {
    clearTimeout(searchTimer);
    return ++reading;
  }

  function sayNote(text) {
    note.textContent = text || '';
    note.classList.toggle('hidden', !text);
  }

  // ── The filter ──
  // One box for the tabs that have one. Sessions': instant over the rows shown, and 300 ms after the last key the same words go to the PC.
  // Prompts', History's and Memory's: the rows shown, once there are more than eight.

  function paintFilter(label, on) {
    filter.placeholder = label;
    filter.setAttribute('aria-label', label);
    filter.classList.toggle('hidden', !on);
  }

  filter.addEventListener('input', () => {
    if (tab === 'sessions') { searchSessions(); return; }
    filterShown();
  });

  function filterShown() {
    if (!filterRows) return;
    const q = filter.value.trim().toLowerCase();
    for (const r of filterRows) r.row.classList.toggle('hidden', q.length > 0 && !r.text.includes(q));
  }

  // Prompts', History's and Memory's rows ({row, text} each), or the word for none. The words typed in the filter go over the new rows too, its
  // box standing while it holds any (2026-12-26, the last-10 review's #38: a delete showed the whole list, other rows under the finger).
  function drawRows(rows, none) {
    filterRows = rows;
    paintFilter(words.filter || 'Filter', rows.length > 8 || !!filter.value);
    list.replaceChildren(...(rows.length ? rows.map(r => r.row) : [el('div', 'manage-none', none || '')]));
    filterShown();
  }

  // ── The Sessions tab (#40) ──
  // The 50 newest, the current one marked and disabled; two taps resume one (its own paint: the row keeps its title for a screen reader and
  // says "tap again to resume" on its second line). The filter is instant over the rows shown, and 300 ms after the last key the same words
  // go to the PC, which answers the title matches across every session and, past three letters, what was said: a later ask's answer never
  // loses to an older one. Rows dim while the PC is busy; a refused resume's reason shows in the note.

  let sessionsView = null;
  let hereOnly = false;   // /sessions here (the review's #52): this folder's rows alone, until the tab or the sheet is opened another way
  let searchTimer = null;
  let lastSessions = null;   // {path, view}: the last answer alone, so a 304 draws it (the review's #29: never one kept per search)

  async function readSessions(q) {
    const path = '/api/sessions' + (q ? '?q=' + encodeURIComponent(q) : '');
    let r = await Neon.get(path, !q);   // a search never asks for a 304: its answer isn't kept
    if (r.ok && !r.json && (!lastSessions || lastSessions.path !== path)) r = await Neon.get(path, false);   // a 304 for a view let go
    if (r.ok && r.json) {
      if (!r.json.found) r.json.found = [];
      lastSessions = { path, view: r.json };
      return { view: r.json, fresh: true };
    }
    return r.ok && lastSessions && lastSessions.path === path ? { view: lastSessions.view, fresh: false } : null;
  }

  function snippetEl(parts) {
    const s = el('div', 'manage-snippet');
    for (const part of parts) s.appendChild(part.match ? el('mark', null, part.text) : document.createTextNode(part.text));
    return s;
  }

  function sessionRow(row, view) {
    const b = el('button', 'manage-row session-row');
    b.type = 'button';
    const title = el('div', 'manage-text', row.title);
    const facts = [row.when, row.turns, row.model].filter(x => x).join(' · ') + (row.current ? ' · ' + (words.sessionsCurrent || 'this conversation') : '')
      + (row.here && !hereOnly ? ' · ' + (words.sessionsHere || 'this folder') : '');
    const meta = el('div', 'manage-meta', facts);
    b.append(title, meta);
    if (row.snippet && row.snippet.length) b.appendChild(snippetEl(row.snippet));
    b.dataset.text = (row.title + ' ' + row.model).toLowerCase();
    b.dataset.focus = 'session:' + row.id;
    if (row.current) {
      b.disabled = true;
    } else if (view.resumeOffered) {
      Neon.armTwice(b, on => {
        b.classList.toggle('armed', on);
        meta.textContent = on ? (words.sessionsArmed || 'tap again to resume') : facts;
        if (on && refused) { refused = ''; paintBusy(); }
      }, () => resumeSession(row, view));
    } else {
      b.setAttribute('aria-disabled', 'true');
    }
    return b;
  }

  // The answer acts on the sheet only while Sessions is still the tab open (2026-12-26, the last-10 review's #62: a late yes closed a sheet the
  // user had moved on in, a refusal landed on another tab's note); else a refusal goes to the page's line, as queueAct's.
  async function resumeSession(row, view) {
    refused = '';
    const r = await post('/api/sessions/resume', { id: row.id, profile: view.profile });
    const here = open && tab === 'sessions';
    if (r.ok) { if (here) close(true); return; }   // the restored conversation replays in view
    if (!here) { if (r.message) say(r.message); return; }
    refused = r.message || '';
    if (sessionsView) paintBusy(); else sayNote(refused);
  }

  // Why the last resume was refused, a part of the note until the next tap, search or tab switch (its #10: the next state push wiped it).
  let refused = '';

  function paintBusy() {
    if (tab !== 'sessions' || !sessionsView) return;   // null from a tab switch until its rows land
    const busy = state && (state.busy || state.loading);
    list.classList.toggle('dim', !!busy);
    const why = state && state.loading ? (words.sessionsLoading || '') : state && state.busy ? (words.sessionsBusy || '') : '';
    const standing = sessionsView.note || (sessionsView.notSaved ? (words.sessionsNotSaved || '') : '');
    sayNote([...new Set([refused, why, standing])].filter(x => x).join(' '));
  }

  function drawSessions(view) {
    sessionsView = view;
    const rows = view.rows.filter(r => !hereOnly || r.here).map(r => sessionRow(r, view));
    const found = view.found.filter(r => !hereOnly || r.here).map(r => sessionRow(r, view));
    paintFilter(words.sessionsFilter || 'Filter', rows.length + found.length > 8 || !!filter.value);
    const parts = [...rows];
    if (found.length) parts.push(el('div', 'manage-head', words.sessionsFound || 'Found in the conversation'), ...found);
    if (!parts.length) parts.push(el('div', 'manage-none', filter.value.trim() ? (words.sessionsNoMatch || 'Nothing matches.')
      : hereOnly ? (words.sessionsNoneHere || 'No sessions in this folder yet.') : (words.sessionsNone || 'No stored sessions.')));
    list.replaceChildren(...parts);
    paintBusy();
  }

  // The instant part: the rows shown, by title and model; then the PC's.
  function searchSessions() {
    if (refused) { refused = ''; paintBusy(); }
    const q = filter.value.trim().toLowerCase();
    for (const row of list.querySelectorAll('.session-row')) row.classList.toggle('hidden', q.length > 0 && !row.dataset.text.includes(q) && !row.querySelector('.manage-snippet'));
    clearTimeout(searchTimer);
    searchTimer = setTimeout(async () => {
      const serial = ++reading;
      const tag = tagNow('sessions');
      const got = await readSessions(filter.value.trim());
      if (serial !== reading || !open || tab !== 'sessions') return;
      settle('sessions', got && { view: got.view, fresh: true }, tag);
    }, 300);
  }

  // ── The Files tab (#41) ──
  // The files the model made in this conversation and still there, newest first: a kind glyph, the name, the folder and the size the
  // server wrote. A row is a link to the url the server built (never assembled here); it opens in a new tab, or in an installed app's own
  // window, which keeps the app's cookie (an iPhone home-screen app's new tab is a Safari view without it).

  function standalone() {
    try {
      return (window.matchMedia && window.matchMedia('(display-mode: standalone)').matches) || navigator.standalone === true;
    } catch { return false; }
  }

  function fileRow(row) {
    const a = el('a', 'manage-row file-row');
    a.href = row.url;
    a.dataset.focus = 'file:' + row.url;
    if (!standalone()) { a.target = '_blank'; a.rel = 'noopener'; }
    const body = el('div', 'manage-body');
    body.append(el('div', 'manage-text', row.name), el('div', 'manage-meta', [row.folder, row.size].filter(x => x).join(' · ')));
    a.append(el('span', 'manage-glyph', row.glyph), body);
    return a;
  }

  function drawFiles(view) {
    const parts = view.rows.map(fileRow);
    if (!parts.length) parts.push(el('div', 'manage-none', words.filesNone || 'No files made in this conversation yet.'));
    if (view.trimmed) parts.push(el('div', 'manage-head', words.filesTrimmed || ''));
    list.replaceChildren(...parts);
    sayNote('');
    const hint = el('div', 'manage-head files-hint', words.filesHint || '');
    if (view.rows.length && hint.textContent) list.prepend(hint);
  }

  // ── The Prompts, History and Memory tabs (2026-10-15 to 10-18, the user's asks; chat.js's until 2026-12-26) ──
  // 📣 Prompts: a tap on a row sends the prompt at once, as typed (a command meets the page's command rules), its ✎ puts it on the draft (ahead
  // of what's there, with Undo), its 🗑️ deletes it; ⇪ saves the draft as one and keeps the draft. 🕘 History: the message history, newest first, a
  // tap on a row fills the draft and its ➤ sends it; clear all empties it. 💾 Memory: the profile's memories, a turned-off one marked, a tap
  // opening its editor, each with its 🗑️; ⇪ saves the draft as one (in every Memory mode; the tab says when it's off).

  // A 🗑️: two taps (Neon.armTwice, common.js, shared with the Video tab's saved list).
  function rowDelete(onConfirm) {
    const del = el('button', 'row-delete', '🗑️');
    del.type = 'button';
    Neon.armTwice(del, Neon.paintArmed(del, on => on ? (words.deleteRowArmed || 'Delete?') : (words.deleteRow || 'Delete')), onConfirm);
    return del;
  }

  // A row of the sheet: a saved prompt's, a history line's. A history line's text fills the draft and its ➤ sends it. A saved prompt's
  // (tapSends, 2026-10-16, the user's ask) is the other way round: a tap on its text sends it, as typed (a command meets the page's command
  // rules, refused with sendText's own message), and its ✎ puts it on the draft ahead of what's there, with Undo.
  function sendableRow(text, number, extra, tapSends, id) {
    const row = el('div', 'prompt-row');
    const send = () => { close(true); sendText(text, { fromDraft: false }); };
    const fill = () => { close(false); takeDraft(text); draft.focus(); };
    const tap = el('button', 'prompt-text');
    tap.type = 'button';
    tap.title = text;
    if (number) tap.appendChild(el('span', 'num', String(number)));
    tap.appendChild(document.createTextNode(text));
    const named = (number ? number + ' ' : '') + text;
    tap.setAttribute('aria-label', tapSends ? (words.promptsSend || 'Send this prompt') + ': ' + named : named);
    if (tapSends) tap.title = (words.promptsSend || 'Send this prompt') + ': ' + text;
    tap.addEventListener('click', tapSends ? send : fill);
    const other = tapSends ? el('button', 'prompt-draft', '✎') : el('button', 'prompt-send', '➤');
    other.type = 'button';
    const otherLabel = tapSends ? (words.promptsToDraft || 'Put on the message line') : (words.promptsSend || 'Send this prompt');
    other.setAttribute('aria-label', otherLabel);
    other.title = otherLabel;
    other.addEventListener('click', tapSends ? fill : send);
    row.appendChild(tap);
    if (extra) row.appendChild(extra);
    row.appendChild(other);
    focusKeys(id === undefined ? text : id, tap, extra, other);
    return { row, text: text.toLowerCase() };
  }

  // A row's buttons named for Neon.keepFocus: the same one of the same row has the keyboard after a redraw (2026-12-26, the last-10 review's #46).
  function focusKeys(id, ...buttons) {
    buttons.forEach((b, i) => { if (b) b.dataset.focus = i + ':' + id; });
  }

  function promptRows(sheet) {
    return (sheet.items || []).map(item => sendableRow(item.text, item.number, rowDelete(() => sheetChange('/api/prompts/delete', { id: item.id })), true, item.id));
  }

  // A memory's row (2026-10-18, the user's ask: edit one from the page): a tap on its text opens its editor in its place, the 🗑️ beside it.
  function memoryRows(sheet) {
    const max = sheet.maxChars || 0;
    memoryOpeners.clear();
    return (sheet.items || []).map(item => {
      const row = el('div', 'prompt-row memory-row' + (item.off ? ' off' : ''));
      const text = el('button', 'prompt-text');
      text.type = 'button';
      text.appendChild(document.createTextNode(item.text));
      if (item.off) text.appendChild(el('span', 'off-mark', ' · ' + (words.memoryOff || 'off')));
      // A memory for one folder (2026-11-21): this one, the PC's current, or another; the page never sees the path.
      if (item.scoped) text.appendChild(el('span', 'off-mark', ' · ' + (item.here ? (words.memoryHere || 'this folder') : (words.memoryElsewhere || 'another folder'))));
      const label = (words.memoryEdit || 'Edit this memory') + ': ' + item.text;
      text.setAttribute('aria-label', label);
      text.title = label;
      text.addEventListener('click', () => openMemoryEditor(text, item, max));
      memoryOpeners.set(item.text, kept => openMemoryEditor(text, item, max, kept));
      const del = rowDelete(() => sheetChange('/api/memory/delete', { text: item.text }));
      row.append(text, del);
      focusKeys(item.text, text, del);
      return { row, text: item.text.toLowerCase() };
    });
  }

  // The open memory editor, one at a time: { box, text, area, item, max, paint, profile, done, orphan } — the editor and the text button it stands
  // in for, the memory it edits and whose it is; done once the app took the change, orphan the row made for one whose memory went meanwhile.
  let memoryEditor = null;
  const memoryOpeners = new Map();   // a memory's text → opens its row's editor on what one before a redraw held
  let memoryPosting = false;   // a Save, Enter or Turn off on its way: another waits for its answer (2026-12-26, the last-10 review's #9)

  // The edits left half typed, by profile and memory (2026-12-28, the last-10 review's #18: the sheet closing, a tab switch or another memory's editor dropped them without a
  // word): the last one opens again as Memory next shows, the others with their memory. Cancel, Esc, a Save and a private conversation's end drop them.
  const halfTyped = new Map();   // key → { profile, item, max, value, start, end }

  function editKey(profile, text) { return JSON.stringify([profile, text]); }

  function keepEdit() {
    const e = memoryEditor;
    if (!e) return;
    const key = editKey(e.profile, e.item.text);
    halfTyped.delete(key);   // set again last: the newest
    if (e.done || e.area.value.trim() === e.item.text) return;
    halfTyped.set(key, { profile: e.profile, item: e.item, max: e.max, value: e.area.value, start: e.area.selectionStart, end: e.area.selectionEnd });
  }

  function lastEdit() {
    const mine = [...halfTyped.values()].filter(k => k.profile === (state && state.profile));
    return mine.length ? { ...mine[mine.length - 1], focused: false } : null;
  }

  function closeMemoryEditor(refocus, drop) {
    if (!memoryEditor) return;
    if (drop) halfTyped.delete(editKey(memoryEditor.profile, memoryEditor.item.text)); else keepEdit();
    const { box, text, orphan } = memoryEditor;
    memoryEditor = null;
    if (orphan) orphan.remove(); else if (box.isConnected) box.replaceWith(text);
    if (refocus) { if (orphan) focusTab(); else text.focus({ preventScroll: true }); }
  }

  // The open editor over a redraw of its tab (its #23: a half-typed edit was lost to another row's 🗑️): what it holds, unless its change was taken
  // or the profile is another's now; then its row's editor open on that, or one on top for a memory that went, its Save's answer saying so.
  function keptEditor() {
    const e = memoryEditor;
    if (!e || e.done || e.profile !== (state && state.profile)) return null;
    const focused = document.activeElement === e.area;
    return { item: e.item, max: e.max, value: e.area.value, start: e.area.selectionStart, end: e.area.selectionEnd, focused };
  }

  function reopenEditor(kept) {
    const again = memoryOpeners.get(kept.item.text);
    if (again) { again(kept); return; }
    if (kept.value.trim() === kept.item.text) return;
    const row = el('div', 'prompt-row memory-row');
    const text = el('button', 'prompt-text', kept.item.text);
    row.appendChild(text);
    list.prepend(row);
    openMemoryEditor(text, kept.item, kept.max, kept);
    memoryEditor.orphan = row;
  }

  function editorButton(label, cls) {
    const b = el('button', cls, label);
    b.type = 'button';
    return b;
  }

  // A memory's editor (2026-10-18): its text to change (Enter or Save saves, Esc or Cancel keeps it), and Turn off / Turn on at once, as the
  // PC pane's Edit and Toggle. Saving re-reads the tab, which closes it; a re-read that fails leaves it open on the memory as saved, Cancel working
  // (2026-12-26). A refused change leaves it as it is, its words with it (the last-10 review's #13).
  function openMemoryEditor(text, item, max, kept) {
    closeMemoryEditor(false);
    const left = halfTyped.get(editKey(state && state.profile, item.text));
    if (!kept && left) kept = { ...left, focused: true };
    Neon.disarm();
    const box = el('div', 'memory-edit');
    const area = el('textarea', 'memory-edit-text');
    area.value = item.text;
    area.rows = 3;
    if (max > 0) area.maxLength = max;
    area.setAttribute('aria-label', words.memoryEdit || 'Edit this memory');
    const bar = el('div', 'memory-edit-bar');
    const save = editorButton(words.memoryEditSave || 'Save', 'memory-edit-save');
    const toggle = editorButton(item.off ? (words.memoryTurnOn || 'Turn on') : (words.memoryTurnOff || 'Turn off'), 'memory-edit-toggle');
    const cancel = editorButton(words.memoryEditCancel || 'Cancel', 'memory-edit-cancel');
    const paint = () => {
      const v = area.value.trim();
      const off = !v || v === item.text;
      if (off && document.activeElement === save) area.focus({ preventScroll: true });   // a button that goes off drops the keyboard
      save.disabled = off;
      for (const b of [save, toggle]) b.setAttribute('aria-disabled', memoryPosting ? 'true' : 'false');
    };
    const post = async (path, body, taken) => {
      if (memoryPosting) return;
      memoryPosting = true;
      paint();
      const old = item.text;
      const typed = area.value;
      const profile = memoryEditor && memoryEditor.profile;
      try {
        await sheetChange(path, body, () => {
          // The sheet closed while it went: a Save took these words, and later ones are the memory's as it reads now.
          const left = body.old !== undefined && halfTyped.get(editKey(profile, old));
          const e = memoryEditor;   // this one, or the one a redraw opened again meanwhile
          const mine = !!e && e.item.text === old;
          taken(item);   // the memory as the app has it now, for a re-read that fails
          if (mine && e.item !== item) taken(e.item);
          if (left) {
            halfTyped.delete(editKey(profile, old));
            if (left.value !== typed) halfTyped.set(editKey(profile, item.text), { ...left, item });
          }
          // Over with, unless more was typed since, or an edit stands that this change didn't take.
          if (mine) e.done = body.old === undefined ? e.area.value.trim() === old : e.area.value === typed;
          text.firstChild.data = item.text;
          focusKeys(item.text, text);
          for (const b of [area, save, toggle, cancel]) b.dataset.focus = text.dataset.focus;
        });
      } finally {
        memoryPosting = false;
        if (memoryEditor) memoryEditor.paint();
      }
    };
    area.addEventListener('input', paint);
    area.addEventListener('keydown', ev => {
      if (Neon.enter(ev)) {
        ev.preventDefault();   // one line: a memory's whitespace runs into one space anyway
        if (!save.disabled) save.click();
      } else if (ev.key === 'Escape' && !Neon.composingKey(ev)) {   // an input method's own Esc drops its word alone (2026-12-28, the last-10 review's #53)
        ev.preventDefault();   // the editor alone: the sheet's Esc reads defaultPrevented
        closeMemoryEditor(true, true);
      }
    });
    save.addEventListener('click', () => {
      const typed = area.value;
      post('/api/memory/edit', { old: item.text, text: typed }, it => { it.text = typed.trim().replace(/\s+/g, ' '); });
    });
    toggle.addEventListener('click', () => post('/api/memory/toggle', { text: item.text, off: !item.off }, it => {
      it.off = !it.off;
      toggle.textContent = item.off ? (words.memoryTurnOn || 'Turn on') : (words.memoryTurnOff || 'Turn off');
    }));
    cancel.addEventListener('click', () => closeMemoryEditor(true, true));
    bar.append(save, toggle, cancel);
    box.append(area, bar);
    for (const e of [area, save, toggle, cancel]) e.dataset.focus = '0:' + item.text;
    text.replaceWith(box);
    memoryEditor = { box, text, area, item, max, paint, profile: state && state.profile, done: false, orphan: null };
    if (kept) area.value = kept.value;
    paint();
    if (kept && !kept.focused) return;
    area.focus({ preventScroll: true });
    area.setSelectionRange(kept ? kept.start : area.value.length, kept ? kept.end : area.value.length);
  }

  function historyRows(sheet) {
    return [...(sheet.lines || [])].reverse().map(line => sendableRow(line, 0, null));
  }

  // A change made on one of these tabs: posted, its sentence said on the page's line, the tab read again while it still shows, when the change was
  // taken (taken() first) or its row turned out to be gone; a refusal changed nothing (2026-12-26, the last-10 review's #13).
  async function sheetChange(path, body, taken) {
    const t = tab;
    const r = await post(path, body);
    say(r.message || '');
    if (r.ok && taken) taken();
    if (t === tab && (r.ok || r.status === 404)) await refresh();
    return r;
  }

  // ── The Queue panel (2026-11-16, plan lucid-roaming-lantern #42; the user's ask) ──
  // The PC's waiting lines and the pages' own, a ✕ that takes one back in two taps (a page's line goes to the draft), ➤ Send now and Resume only
  // when they apply, and the two queue modes, the one in force marked. No filter and no bar action; its messages go to the sheet's note, which
  // its redraws leave alone.

  // A ✕: two taps, as a 🗑️ (its own class, so the other tabs' tests never meet it).
  function queueRemoveButton(onConfirm) {
    const b = el('button', 'manage-remove', '✕');
    b.type = 'button';
    Neon.armTwice(b, on => {
      b.classList.toggle('armed', on);
      b.textContent = on ? (words.removeRowArmed || 'Take back?') : '✕';
      const text = on ? (words.removeRowArmed || 'Take back?') : (words.removeRow || 'Take back');
      b.setAttribute('aria-label', text);
      b.title = text;
    }, onConfirm);
    return b;
  }

  function queueRow(text, pictures, remove, chord) {
    const row = el('div', 'manage-row' + (chord ? ' chord' : ''));
    const label = el('div', 'manage-text', text.replace(/\s+/g, ' '));
    label.title = chord ? (words.queueChordLine || '') : text;
    row.appendChild(label);
    if (pictures > 0) row.appendChild(el('span', 'manage-pictures', '🖼️ ' + pictures));
    if (remove) row.appendChild(queueRemoveButton(remove));
    return row;
  }

  // A ✕'s, Send now's, Resume's or a mode's post: its sentence on the note while the Queue panel shows, else on the page's line (a review,
  // 2026-11-21: it landed on whichever tab was open; an empty one never clears the line, which Neon.say('') would).
  async function queueAct(path, body) {
    const r = await post(path, body);
    const here = open && tab === 'queue';
    if (here) sayNote(r.message || '');
    else if (r.message) say(r.message);
    if (here) await refresh();
    return r;
  }

  // A mode's post in flight (2026-11-21): both groups ignore taps and arrows until it answers, so held arrows can't fire a run of saves.
  let queueChoosing = false;

  // A queue mode as a radio group (2026-11-21, the user's ask: the one in force marked plainly, the two modes' buttons in columns): each choice
  // a radio, ◉ on the checked one and ○ on the others (hidden from a screen reader, which hears the name and the state), only the checked one
  // in the Tab order, ←/→ and ↑/↓ moving through and picking, as ARIA radios do. A tap on the checked one posts nothing. The pick re-reads
  // the tab, which redraws every row: focus goes back to the group's new checked radio when it was in the group.
  function queueChoiceRow(label, names, current, path, field) {
    const row = el('div', 'manage-choices');
    row.setAttribute('role', 'radiogroup');
    row.setAttribute('aria-label', label);
    row.dataset.field = field;
    const caption = el('span', 'manage-choice-label', label);
    caption.setAttribute('aria-hidden', 'true');   // the group's own name says it
    row.appendChild(caption);
    const buttons = [];
    const pick = async name => {
      if (queueChoosing || name === current) return;
      const focused = row.contains(document.activeElement);
      queueChoosing = true;
      try {
        await queueAct(path, { [field]: name });
      } finally {
        queueChoosing = false;
      }
      if (!focused) return;
      const now = list.querySelector('.manage-choices[data-field="' + field + '"] .manage-choice[aria-checked="true"]')
        || list.querySelector('.manage-choices[data-field="' + field + '"] .manage-choice[tabindex="0"]');
      if (now) now.focus({ preventScroll: true });
    };
    for (const name of names) {
      const on = name === current;
      const b = el('button', 'manage-choice' + (on ? ' on' : ''));
      b.type = 'button';
      b.setAttribute('role', 'radio');
      b.setAttribute('aria-checked', on ? 'true' : 'false');
      b.dataset.name = name;
      b.tabIndex = on ? 0 : -1;
      const mark = el('span', 'manage-mark', on ? '◉' : '○');
      mark.setAttribute('aria-hidden', 'true');
      b.append(mark, el('span', 'manage-choice-name', name));
      b.addEventListener('click', () => pick(name));
      buttons.push(b);
      row.appendChild(b);
    }
    if (buttons.length && !names.includes(current)) buttons[0].tabIndex = 0;   // none checked: the first takes Tab
    row.addEventListener('keydown', ev => {
      const step = { ArrowRight: 1, ArrowDown: 1, ArrowLeft: -1, ArrowUp: -1 }[ev.key];
      if (!step || !buttons.length) return;
      ev.preventDefault();
      if (queueChoosing) return;
      const at = buttons.indexOf(document.activeElement);
      const from = at >= 0 ? at : Math.max(0, names.indexOf(current));
      const next = (from + step + buttons.length) % buttons.length;
      buttons[next].focus({ preventScroll: true });
      pick(names[next]);
    });
    return row;
  }

  function queueDraw(view) {
    const parts = [];
    const pc = view.pc || [];
    const page = view.page || [];
    if (!pc.length && !page.length) parts.push(el('div', 'manage-none', words.queueNone || 'Nothing waiting.'));
    if (pc.length) {
      parts.push(el('div', 'manage-head', words.queueAtPc || 'At the PC'));
      for (const line of pc) {
        // 📱 marks a page's message Queue mode manual put in the PC's queue (2026-12-26).
        // A line already sent now waits behind the reply: listed, no ✕ (the review's #114).
        const removable = line.removable !== false;
        parts.push(queueRow((line.fromPage ? '📱 ' : '') + line.label, line.pictures || 0, removable ? () => queueAct('/api/queue/remove', { id: line.id }) : null, false));
      }
    }
    if (page.length) {
      parts.push(el('div', 'manage-head', words.queueFromPage || 'From the pages'));
      for (const line of page) {
        const removable = !line.chord && line.key > 0;
        parts.push(queueRow(line.text, line.pictures || 0, removable ? () => queueAct('/api/queue/remove', { key: line.key }) : null, line.chord));
      }
    }
    const actions = el('div', 'manage-actions');
    if (view.sendOffered) {
      const send = el('button', 'manage-send', words.queueSendNow || '➤ Send now');
      send.type = 'button';
      send.addEventListener('click', () => queueAct('/api/queue/send', {}));
      actions.appendChild(send);
    }
    if (view.held) {
      const resume = el('button', 'manage-resume', words.resume || 'Resume');
      resume.type = 'button';
      resume.addEventListener('click', () => queueAct('/api/queue/resume', {}));
      actions.appendChild(resume);
    }
    if (actions.childElementCount) parts.push(actions);
    // The two groups in one grid, so their buttons share columns (app.css's .manage-modes).
    const modes = el('div', 'manage-modes');
    modes.append(
      queueChoiceRow(words.queueModeLabel || 'Queue mode', view.modes || [], view.mode, '/api/queue/mode', 'mode'),
      queueChoiceRow(words.queueCancelLabel || 'Queue cancel mode', view.cancelModes || [], view.cancelMode, '/api/queue/cancel', 'cancel'));
    parts.push(modes);
    const mark = queueFocusMark();
    list.replaceChildren(...parts);
    if (mark) queueFocusBack(mark);
  }

  // Where focus sat in the Queue list before a redraw (a review, 2026-11-21: a ✕'s or a mode's redraw, or one a state push started, dropped
  // it on the page's body): a radio group by its field, a ✕ by its place among the ✕s, another button by its class.
  function queueFocusMark() {
    const at = document.activeElement;
    if (!at || !list.contains(at)) return null;
    const group = at.closest('.manage-choices');
    if (group) return { field: group.dataset.field };
    if (at.classList.contains('manage-remove')) return { remove: [...list.querySelectorAll('.manage-remove')].indexOf(at) };
    return { cls: at.className.split(' ')[0] };
  }

  // Focus put back after the redraw: the group's checked radio (or the one in the Tab order), the ✕ at the same place or the last one before
  // it, the button of the same class; the Queue panel's name when none is left. Never scrolls the list under the finger.
  function queueFocusBack(mark) {
    let to = null;
    if (mark.field) {
      const group = '.manage-choices[data-field="' + mark.field + '"] ';
      to = list.querySelector(group + '.manage-choice[aria-checked="true"]') || list.querySelector(group + '.manage-choice[tabindex="0"]');
    } else if (mark.remove !== undefined) {
      const removes = list.querySelectorAll('.manage-remove');
      to = removes.length ? removes[Math.min(Math.max(mark.remove, 0), removes.length - 1)] : null;
    } else if (mark.cls) {
      to = list.querySelector('button.' + mark.cls);
    }
    if (to) to.focus({ preventScroll: true }); else focusTab();
  }

  // ── Reading and drawing ──

  // The view of a path read with its ETag, a 304 bringing back the one held: {view, fresh}, or null when the read failed.
  function heldRead(path) {
    let last = null;
    return async () => {
      const r = await Neon.get(path, true);
      if (r.ok && r.json) { last = r.json; return { view: last, fresh: true }; }
      return r.ok && last ? { view: last, fresh: false } : null;
    };
  }

  async function plainRead(path) {
    const r = await Neon.get(path, false);
    return r.ok && r.json ? { view: r.json, fresh: true } : null;
  }

  async function readLines() {
    const r = await Neon.get('/api/history', true);
    if (r.ok && r.json) takeLines(r.json.lines || []);   // a 304 keeps the lines the page holds
    return r.ok ? { view: { lines: msgHistory.lines }, fresh: true } : null;
  }

  // Each tab: its read ({view, fresh}, null when it failed) and draw; tag, the state's field that says to read it again; action, the bar's
  // button; rows, focus goes to its rows as it opens (to its tab otherwise: the first button of a Queue is a ✕ that an Enter would arm).
  const Tabs = {
    sessions: { read: () => readSessions(filter.value.trim()), draw: drawSessions, tag: 'sessionsTag' },
    files: { read: heldRead('/api/files'), draw: drawFiles, tag: 'filesTag' },
    queue: { read: heldRead('/api/queue'), draw: queueDraw, tag: 'queueTag' },
    prompts: { read: () => plainRead('/api/prompts'), draw: v => { sayNote(''); drawRows(promptRows(v), words.promptsNone); }, action: saveAction, rows: true },
    history: { read: readLines, draw: v => { sayNote(''); drawRows(historyRows(v), words.historyNone); }, action: clearAction, rows: true },
    memory: {
      read: () => plainRead('/api/memory'),
      draw: v => { sayNote(v.modeOff ? (words.memoryModeOff || 'Memory is off.') : ''); drawRows(memoryRows(v), words.memoryNone); },
      action: saveAction, rows: true,
    },
  };

  function clearFor(t) {
    keepEdit();
    memoryEditor = null;   // the list is drawn afresh; draw() carries an open editor over
    filterRows = null;
    paintTabs();
    paintAction();
    list.classList.remove('dim');
    list.style.minHeight = '';
    if (t !== 'sessions' && !Tabs[t].rows) filter.classList.add('hidden');   // the words in it are emptied by a tab switch or an open alone
  }

  // A view on the open tab. The same rows as drawn stay as they are; new ones leave the keyboard on the row it was on (its tab when that row went)
  // and a memory's open editor open.
  function draw(t, view) {
    const key = JSON.stringify([t, view, t === 'sessions' && [hereOnly, filter.value.trim()]]);
    const profile = state && state.profile;
    const first = drawn === null;   // the tab as it opens, not a redraw
    drawn = view;
    if (key === drawnKey && profile === drawnProfile && !(memoryEditor && memoryEditor.done)) {
      if (t === 'sessions') { sessionsView = view; paintBusy(); }
      return;
    }
    drawnKey = key;
    drawnProfile = profile;
    const kept = t !== 'memory' ? null : keptEditor() || (first ? lastEdit() : null);
    Neon.keepFocus(list, () => {
      clearFor(t);
      Tabs[t].draw(view);
      if (kept) reopenEditor(kept);
    }, focusTab);
  }

  // No rows of the open tab are drawn: whatever is read next is, a 304's view too.
  function forget() {
    drawn = null;
    drawnKey = '';
    sessionsView = null;
  }

  // A tab whose read failed as it opened: empty, saying why (the review's #111).
  function drawEmpty(t) {
    const focused = list.contains(document.activeElement);
    clearFor(t);
    forget();
    filter.classList.add('hidden');
    list.replaceChildren();
    sayNote(words.manageReadFailed || '');
    if (focused) focusTab();   // its button went with the rows
  }

  // The state's tag now for a tab: each read takes it before it asks, and the tab is stamped with that (the review's #39: a view read before a
  // change was marked current with the change's tag, and never read again).
  function tagNow(t) {
    return state && Tabs[t].tag ? state[Tabs[t].tag] : null;
  }

  // A read's answer on the tab: drawn, unless a 304 brought back the view drawn already; a failed one draws the tab empty when another tab's
  // rows are showing, and keeps its own. Then read again (once the caller is done) when the state's tag moved meanwhile.
  function settle(t, got, tag) {
    const failed = words.manageReadFailed || '';
    stamp = tag;
    failedAt = got ? 0 : Date.now();
    if (!got) {
      if (drawn === null) drawEmpty(t); else sayNote(failed);
      return;
    }
    const saidFailed = !!failed && note.textContent === failed;
    if (got.fresh || got.view !== drawn) draw(t, got.view);
    else drawnProfile = state && state.profile;   // the same rows are this profile's too (2026-12-28, the last-10 review's #37: every state read them again, without end)
    if (saidFailed && note.textContent === failed) { sayNote(''); paintBusy(); }   // it reads again
    if (tagNow(t) !== stamp) Promise.resolve().then(refresh);
  }

  // A tab read for the profile that is on as its answer lands (2026-12-28, the last-10 review's #46: opened just as the PC switched, it kept the one before's rows, and a tap sent
  // an old prompt); null once live() says nobody waits for it.
  async function readTab(t, live) {
    for (;;) {
      const profile = state && state.profile;
      const tag = tagNow(t);
      const got = await Tabs[t].read();
      if (!live()) return null;
      if (profile === (state && state.profile)) return { got, tag };
    }
  }

  // The open tab read again (a change made here, a new tag, the feed's reset).
  async function refresh() {
    if (!open) return;
    const t = tab;
    const serial = ++reading;
    failedAt = 0;
    const r = await readTab(t, () => open && t === tab && serial === reading);
    if (r) settle(t, r.got, r.tag);
  }

  // The open tab, or the name standing in the tabs' place.
  function focusTab() {
    if (own[tab]) { title.focus({ preventScroll: true }); return; }
    const at = ManageTabs.indexOf(tab);
    if (at >= 0) tabEls[at].focus({ preventScroll: true });
  }

  // The keyboard into the sheet as a read lands: from the button that opened it, the sheet itself, nowhere, or the box a /command opened it from, while nothing was typed since
  // (2026-12-26, the last-10 review's #64: it jumped out of the message box mid-word, and the next Enter pressed a button here). The filter takes it on
  // a desktop alone: on a phone it raises the keyboard over the list (its #26), so there the tab has it.
  let askedFrom = null;      // what had the keyboard as the sheet, or a tab of it, was asked for
  let typedSince = false;
  document.addEventListener('beforeinput', () => { typedSince = true; });   // the user's own keys, never a script's

  function askedNow() {
    askedFrom = document.activeElement;
    typedSince = false;
  }

  function mayFocus() {
    const at = document.activeElement;
    return !at || at === document.body || openers.includes(at) || sheet.contains(at) || (at === askedFrom && !typedSince);
  }

  function focusSheet() {
    if (!mayFocus()) return;
    const filtered = !filter.classList.contains('hidden');
    if (!Tabs[tab].rows || (filtered && !desktop)) { focusTab(); return; }
    const first = filtered ? filter : list.querySelector('button') || action;
    first.focus({ preventScroll: true });
  }

  async function selectTab(t, here) {
    if (!isView(t)) return;
    askedNow();
    hereOnly = !!here && t === 'sessions';   // a tab switch shows the whole list
    const inside = list.contains(document.activeElement) || document.activeElement === filter;
    setTab(t);
    sayNote('');
    refused = '';
    filter.value = '';
    filter.classList.add('hidden');
    filterRows = null;
    keepEdit();
    memoryEditor = null;
    forget();
    // The tab before's rows go now (2026-12-26, the last-10 review's #24: a tap on one, under the new tab's name, sent a prompt), the list keeping its
    // height until the new ones land.
    list.style.minHeight = list.offsetHeight + 'px';
    list.replaceChildren();
    paintTabs();
    if (inside) focusTab();   // after the paint: the name of a view with no tab is hidden until then
    paintAction();
    const serial = dropReads();
    stamp = tagNow(t);   // now (a review, 2026-11-21): only a tag that really moves while this reads starts a refresh over it
    const r = await readTab(t, () => open && t === tab && serial === reading);
    if (!open || t !== tab) return;
    if (r) settle(t, r.got, r.tag);   // else a refresh took over, and draws the tab itself
    focusSheet();
  }

  // Opens on t, or the tab 🗂️ showed last; switched to when open, an open still reading sent there instead. Another
  // footer panel, if open, gives its history entry to this one (chat.js's openPanel); else a {manage} entry is pushed.
  async function openSheet(t, here) {
    if (t && !isView(t)) return;
    if (open) {
      if (t && t !== tab) { await selectTab(t, here); return; }
      if (hereOnly !== !!here && tab === 'sessions') {
        hereOnly = !!here;
        if (sessionsView) draw('sessions', sessionsView);
      }
      return;
    }
    if (opening) {
      if (!t) return;
      if (t === want) { hereOnly = !!here && t === 'sessions'; return; }
      stopOpening();   // the one reading never shows; this one opens on the tab asked for
    }
    opening = true;
    askedNow();
    want = t || lastTab;
    const to = want;
    hereOnly = !!here && to === 'sessions';
    filter.value = '';
    const serial = ++openSerial;
    const r = await readTab(to, () => serial === openSerial);
    if (!r) return;   // sent away while it read (an ask, Esc, Back, a tap on the transcript): it never shows
    opening = false;
    if (open) return;
    setTab(to);   // before the draw, which paints the tabs and the action from it
    sayNote('');
    forget();
    settle(to, r.got, r.tag);   // a failed read opens all the same, saying why it's empty (the review's #111)
    openPanel('manage');   // the drawer, Favorites or the usage card gives way, and its history entry with it
    show(true);
    focusSheet();
  }

  // An open still reading is called off: it pushed no history entry yet, so there is none to take back.
  function stopOpening() {
    if (!opening) return;
    opening = false;
    openSerial++;
  }

  // Gone now, its entry left to the caller. Focus goes back to the view's button when asked (Esc, Back, ✕, that button again), never on a tap outside.
  function hide(toButton) {
    stopOpening();
    if (!open) return;
    const focused = sheet.contains(document.activeElement);
    show(false);
    sayNote('');
    if (toButton && focused) opener(tab).focus({ preventScroll: true });
  }

  // ✕, Esc, 🗂️ again, a row sent, a tap on the transcript, a question arriving: the sheet goes now, and its own history entry with it.
  function close(toButton) {
    stopOpening();
    if (!open) return;
    hide(toButton);
    leavePanel('manage');
  }

  // 🗂️ over the Queue or Prompts panel switches to the tab it showed last; one of its own tabs still reading is left to open.
  button.addEventListener('click', () => {
    if (open && !own[tab]) close(true);
    else openSheet(opening && !own[want] ? undefined : lastTab);
  });
  for (const t of Object.keys(own)) own[t].addEventListener('click', () => { if (open && tab === t) close(true); else openSheet(t); });
  closeBtn.addEventListener('click', () => close(true));
  for (const t of tabEls) {
    t.addEventListener('click', () => { if (t.dataset.tab !== tab) selectTab(t.dataset.tab); });
    // The ARIA tabs' keys: ← and → move between them.
    t.addEventListener('keydown', ev => {
      if (ev.key !== 'ArrowLeft' && ev.key !== 'ArrowRight') return;
      ev.preventDefault();
      const at = (ManageTabs.indexOf(tab) + (ev.key === 'ArrowRight' ? 1 : ManageTabs.length - 1)) % ManageTabs.length;
      // Only while it is still the tab open: a later press may have moved on and landed first (the last-10 review's #11).
      selectTab(ManageTabs[at]).then(() => { if (open && tab === ManageTabs[at] && mayFocus()) focusTab(); });
    });
  }
  // Esc: an open memory editor first, then an armed button, then the sheet; not under the overlay or the usage card.
  document.addEventListener('keydown', ev => {
    if (ev.key !== 'Escape' || ev.defaultPrevented || Neon.composingKey(ev) || shown || !(open || opening) || !usageCard.classList.contains('hidden')) return;
    ev.preventDefault();
    if (memoryEditor) { closeMemoryEditor(true, true); return; }
    if (Neon.armed()) { Neon.disarm(); return; }
    close(true);
  });

  paintWords();

  window.NeonManage = {
    // Open or opening (the review's #85, #86, #129 and #132): a sheet still reading counts, so an ask, Esc or a tap sends it away before it
    // shows. isShown is the sheet on the screen alone, for the history entries: one still reading has none yet.
    isOpen: () => open || opening,
    isShown: () => open,
    has: isView,
    open: t => openSheet(t),
    openHere: () => openSheet('sessions', true),
    hide: toButton => hide(toButton),
    close: toButton => close(toButton),
    // The feed's reset (a new conversation, a reconnect): an open Sessions, Files or Queue panel is the new conversation's, and Prompts, History and
    // Memory may be another profile's (2026-12-26, the last-10 review's #21).
    reset: () => { refresh(); },
    // Each state: the open tab re-reads when its tag moved, when the profile did, and a few seconds after a read that failed.
    state: () => {
      if (!open) return;
      const moved = drawn !== null && drawnProfile !== (state && state.profile);
      const failed = failedAt > 0 && Date.now() - failedAt > RetryFailedMs && (drawn === null || !!Tabs[tab].tag);
      if (tagNow(tab) !== stamp || moved || failed) { stamp = tagNow(tab); refresh(); }
      paintBusy();
    },
    // The page's history lines changed under an open History tab (a private conversation's end): drawn from them now (its #21).
    lines: () => { if (open && tab === 'history') draw('history', { lines: msgHistory.lines }); },
    // A private conversation's end: no memory's half-typed edit outlives it.
    dropEdits: () => { closeMemoryEditor(false, true); halfTyped.clear(); },
    paintWords,
  };
})();

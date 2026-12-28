// NeonSidekick's Web UI, the shopping page (2026-10-14): the loaded profile's list walked through its store; a tap ticks or unticks a
// line. The list has no change event, so the page reads it again every five seconds while it is visible, and at once after a tap. The shared
// helpers are common.js's (2026-10-15): the post, the sentence, the dot, the self-reload after an upgrade.
// 2026-10-16 (the user's ask and picks): the /shopping pane's list controls. Over the list, the Add items line (Enter or +) with 🕘 for the past
// items' sheet; under it since 2026-12-27, Clear ticked (two taps) and Tick all / Untick all; the count is in the header; each row's › (or a long-press) opens the line's sheet: − qty + (shown at once,
// posted once the taps stop), rename with Save, a two-tap 🗑️ remove. The sheets are the Home tab's (a back drop, a history entry, Back, ✕, Esc
// or a tap outside closes one), written here after home.js's. The read is tagged (a 304 keeps what is shown), and every word comes with the list.
// 2026-11-06 (the user's ask): ⌖ place on the line's sheet opens a third sheet, the PC's place picker: a tap places the line, the forget row takes two.
'use strict';

const { el, say, post } = Neon;
const listEl = document.getElementById('list');
const headerEl = document.getElementById('header');
const countEl = document.getElementById('count');
const storeBox = document.getElementById('store');
const storeLabel = storeBox.querySelector('span');
const storePick = storeBox.querySelector('select');
const addRow = document.getElementById('add');
const addText = document.getElementById('add-text');
const addGo = document.getElementById('add-go');
const pastButton = document.getElementById('past');
const bulkRow = document.getElementById('bulk');
const tickAll = document.getElementById('tick-all');
const clearButton = document.getElementById('clear');
const sheetBack = document.getElementById('sheet-back');
const sheetTitle = document.getElementById('sheet-title');
const sheetClose = document.getElementById('sheet-close');
const sheetNote = document.getElementById('sheet-note');
const lineBody = document.getElementById('line-body');
const qtyEl = document.getElementById('qty');
const qtyLess = document.getElementById('qty-less');
const qtyMore = document.getElementById('qty-more');
const renameText = document.getElementById('rename-text');
const renameSave = document.getElementById('rename-save');
const removeButton = document.getElementById('remove');
const placeButton = document.getElementById('place');
const placeBody = document.getElementById('place-body');
const placeFilter = document.getElementById('place-filter');
const placeList = document.getElementById('place-list');
const placeNone = document.getElementById('place-none');
const pastBody = document.getElementById('past-body');
const pastCaption = document.getElementById('past-caption');
const pastFilter = document.getElementById('past-filter');
const pastList = document.getElementById('past-list');
const pastNone = document.getElementById('past-none');
Neon.filterLine(placeFilter);
Neon.filterLine(pastFilter);

let working = 0;          // posts in flight: the 5 s read waits for them
let pressing = false;     // a finger down on a row: a redraw would tear the long-press away
let skipped = false;      // a read or a draw left out for it, done as the press ends (2026-12-28, the last-10 review's #64: a tick looked lost for up to 5 s)
let pendingQty = null;    // { id, qty, timer }: the sheet's −/+ waiting for the taps to stop
let active = null;
let list = null;          // the last full body (a 304 keeps it)
let drawn = false;
let words = null;
let openSheet = null;     // { kind: 'line', id, qty, mayGo, quietFrom } | { kind: 'past' } | { kind: 'place', id, mayGo, quietFrom }
let readsStarted = 0;     // each read of the list is numbered as it starts
let shownFrom = 0;        // the number of the last read that came back ok (a 304 too): the list on show is as of then
let bought = null;
let places = null;        // the place sheet's rows, read when it opens
let adding = false;
let renaming = false;     // the line's sheet holds a name typed and not saved: the reads leave its box alone (the last-10 review's #70)

function held() {
  return working > 0 || pendingQty !== null || pressing;
}

// The reply's sentence under the page, and in the open sheet, which covers it.
function tell(text) {
  say(text || '');
  sheetSay(text);
}

// A sentence in the open sheet alone (2026-11-07, the code review): the place sheet's note, which would otherwise stay under the page once it closed.
function sheetSay(text) {
  sheetNote.textContent = openSheet ? (text || '') : '';
  sheetNote.classList.toggle('hidden', !sheetNote.textContent);
}

// Every post: the poll held while it runs, the sentence shown, the list read again at once.
async function act(path, body) {
  working++;
  let r;
  try {
    r = await post(path, body);
  } finally {
    working--;
  }
  tell(r.message || (r.ok ? '' : 'That did not go through.'));
  drawn = false;
  poller.now();
  return r;
}

// ── The rows ─────────────────────────────────────────────────────────

// A tap ticks; a long-press (500 ms, cancelled by a lift or a move) opens the line's sheet and the click after it ticks nothing. The row's
// context menu is stopped, so a phone shows none.
function longPress(node, onLong) {
  let timer = null;
  let x = 0;
  let y = 0;
  const release = () => {
    pressing = false;
    if (skipped) { skipped = false; poller.now(); }
  };
  const cancel = () => {
    if (timer) { clearTimeout(timer); timer = null; }
    if (pressing) release();
  };
  node.addEventListener('pointerdown', ev => {
    node.dataset.long = '';
    if (ev.button || ev.ctrlKey) return;   // the mouse's first button alone, and no Mac's Ctrl+click, whose menu takes the pointerup (2026-12-27, the last-10 review's #21)
    x = ev.clientX;
    y = ev.clientY;
    pressing = true;
    timer = setTimeout(() => { timer = null; node.dataset.long = '1'; onLong(); release(); }, 500);
  });
  node.addEventListener('pointermove', ev => { if (Math.abs(ev.clientX - x) > 10 || Math.abs(ev.clientY - y) > 10) cancel(); });
  node.addEventListener('pointerup', cancel);
  node.addEventListener('pointercancel', cancel);
  node.addEventListener('pointerleave', cancel);   // dragged off quickly: no long-press (2026-12-26, the last-10 review's #83)
  node.addEventListener('contextmenu', ev => ev.preventDefault());
}

function row(item, guessMark) {
  const r = el('div', 'shop-row');
  const b = el('button', 'shop-item' + (item.checked ? ' checked' : ''));
  b.type = 'button';
  b.dataset.id = String(item.id);
  b.dataset.focus = 'item:' + item.id;
  b.appendChild(el('span', 'box', item.checked ? '☑' : '☐'));
  const text = el('span', 'text');
  text.appendChild(el('span', 'name', item.text));
  if (item.note) text.appendChild(el('span', 'note', item.note));
  if (item.guess) text.appendChild(el('span', 'guess', guessMark));
  b.appendChild(text);
  b.addEventListener('click', ev => {
    // The click a long-press ends in, which may never come (the release lands on the sheet): never a key's (2026-12-28, the last-10 review's #29).
    const long = b.dataset.long === '1';
    b.dataset.long = '';
    if (long && ev.detail) return;
    tick(item.id, !item.checked);
  });
  r.appendChild(b);
  if (words && list && list.writable) {
    longPress(b, () => openLine(item.id));
    const more = el('button', 'shop-more', '›');
    more.type = 'button';
    const label = words.options.replace('{0}', () => item.name || item.text);
    more.setAttribute('aria-label', label);
    more.title = label;
    more.dataset.focus = 'more:' + item.id;
    more.addEventListener('click', () => openLine(item.id));
    r.appendChild(more);
  }
  return r;
}

// The store picker (2026-10-15): with two or more stores, the phone's own picker; a change walks the list through the new one.
function renderStores(l) {
  const stores = l.stores || [];
  storeBox.classList.toggle('hidden', stores.length < 2);
  if (stores.length < 2) return;
  storeLabel.textContent = l.storeLabel || 'Store';
  const key = stores.map(s => s.id + ':' + s.name).join('|');
  if (storePick.dataset.key !== key) {
    storePick.replaceChildren(...stores.map(s => { const o = el('option', null, s.name); o.value = String(s.id); return o; }));
    storePick.dataset.key = key;
  }
  // Left alone while it has the keyboard, unless the store itself changed (2026-12-28, the last-10 review's #27: it went on naming the old one over another's list).
  const before = active;
  active = l.active === undefined || l.active === null ? null : String(l.active);
  if (active !== null && (active !== before || document.activeElement !== storePick)) storePick.value = active;
}

async function pickStore() {
  const picked = storePick.value;
  if (picked === active) return;
  const back = Neon.busy(storePick);
  working++;
  storePick.disabled = true;
  say('');
  try {
    const r = await post('/api/shopping/store', { id: Number(picked) });
    if (!r.ok) {
      storePick.value = active;   // back to the store the list is walked through
      say(r.message || 'That did not go through.');
    }
  } finally {
    working--;
    storePick.disabled = false;
    back();
    drawn = false;
    poller.now();
  }
}

storePick.addEventListener('change', pickStore);

function allItems(l) {
  const items = [];
  for (const g of l.groups || []) items.push(...g.items);
  items.push(...(l.ticked || []));
  return items;
}

// The list's controls: none on the unavailable list (writable false) or from a server that sends no words; Clear ticked only while a line is.
function renderControls(l) {
  const on = !!(words && l.writable);
  addRow.classList.toggle('hidden', !on);
  const any = allItems(l).length > 0;
  bulkRow.classList.toggle('hidden', !on || !any);
  if (!on) return;
  addText.placeholder = words.addPlaceholder;
  addText.setAttribute('aria-label', words.addPlaceholder);
  addGo.setAttribute('aria-label', words.add);
  addGo.title = words.add;
  pastButton.setAttribute('aria-label', words.past);
  pastButton.title = words.past;
  tickAll.textContent = l.anyOpen ? words.tickAll : words.untickAll;
  const ticked = (l.ticked || []).length > 0;
  if (!ticked && clearButton.classList.contains('armed')) Neon.disarm();
  clearButton.classList.toggle('hidden', !ticked);
  if (!clearButton.classList.contains('armed')) paintClear(false);
}

function render(l) {
  words = l.words || null;
  renderStores(l);
  renderControls(l);
  countEl.textContent = l.header || '';
  headerEl.textContent = l.note || '';
  // The keyboard stays on its line, one it just ticked included (2026-12-27, the last-10 review's #19).
  Neon.keepFocus(listEl, () => {
    listEl.replaceChildren();
    for (const group of l.groups || []) {
      const g = el('section', 'shop-group');
      g.appendChild(el('h2', null, group.heading));
      for (const item of group.items) g.appendChild(row(item, l.guessMark));
      listEl.appendChild(g);
    }
    if ((l.ticked || []).length > 0) {
      const g = el('section', 'shop-group');
      g.appendChild(el('h2', null, l.tickedHeading));
      for (const item of l.ticked) g.appendChild(row(item, l.guessMark));
      listEl.appendChild(g);
    }
  });
  followLine(l);
}

async function load(stale) {
  if (held()) { skipped = true; return; }
  const n = ++readsStarted;
  const r = await Neon.get('/api/shopping', true, stale);
  if (!r.ok) return;
  shownFrom = n;
  if (r.json) {
    if (Neon.staleAssets(r.json.assets)) return;
    list = r.json;
    drawn = false;
  }
  if (list && !drawn && !held()) {
    render(list);
    drawn = true;
  } else if (list && !drawn) {
    skipped = true;
  }
}

async function tick(id, on) {
  say('');
  await act('/api/shopping/check', { id: id, on: on });
}

// ── Over the list ────────────────────────────────────────────────────

function syncAdd() {
  addGo.disabled = adding || addText.value.trim() === '';
}

async function addItems() {
  const text = addText.value;
  if (adding || text.trim() === '') return;
  const back = Neon.busy(addGo);
  adding = true;
  syncAdd();
  const sent = Neon.sending(addText, text);   // a refusal keeps the text to fix, as what was typed meanwhile (2026-12-26, the last-10 review's #71)
  let ok = false;
  try {
    ok = (await act('/api/shopping/add', { text })).ok;
  } finally {
    sent(ok);
    adding = false;
    syncAdd();
    back(addGo.disabled ? addText : null);   // off while the box is empty
  }
}

addText.addEventListener('input', syncAdd);
addText.addEventListener('keydown', ev => {
  if (Neon.enter(ev)) {
    ev.preventDefault();
    addItems();
  }
});
addGo.addEventListener('click', addItems);
tickAll.addEventListener('click', () => { if (list) act('/api/shopping/checkall', { on: !!list.anyOpen }); });

// Armed it shows two words, the whole sentence kept for a screen reader (2026-12-27: that sentence pushed the button out from under the second tap).
function paintClear(on) {
  Neon.holdWidth(clearButton, on);
  clearButton.classList.toggle('armed', on);
  const text = words ? (on ? words.clearArmed : words.clear) : '';
  clearButton.textContent = on && words ? words.clearAgain : text;
  clearButton.setAttribute('aria-label', text);
  clearButton.title = text;
}

Neon.armTwice(clearButton, paintClear, () => act('/api/shopping/clear', {}));
pastButton.addEventListener('click', openPast);

// ── The sheets ───────────────────────────────────────────────────────
// One at a time: a line's, the past items' or a line's place. It pushes a history entry, so Back, ✕, Esc or a tap outside closes it; an installed iPhone app
// has no back swipe, so the ✕ always shows. The 5 s read redraws the list alone; the open line's sheet follows its line by id.

let sheetOpener = null;   // gives the keyboard back to what opened the sheet (Neon.opener)

function showSheet(sheet) {
  const wasOpen = openSheet !== null;
  if (!wasOpen) sheetOpener = Neon.opener();
  openSheet = sheet;
  sheetNote.textContent = '';
  sheetNote.classList.add('hidden');
  sheetClose.setAttribute('aria-label', words ? words.close : 'Close');
  sheetClose.title = words ? words.close : 'Close';
  lineBody.classList.toggle('hidden', sheet.kind !== 'line');
  pastBody.classList.toggle('hidden', sheet.kind !== 'past');
  placeBody.classList.toggle('hidden', sheet.kind !== 'place');
  sheetBack.classList.remove('hidden');
  if (!wasOpen) history.pushState({ sheet: true }, '');
  sheetClose.focus();
}

function closeSheet() {
  if (!openSheet) return;
  if (history.state && history.state.sheet) history.back(); else hideSheet();
}

function hideSheet() {
  Neon.disarm();
  if (pendingQty) flushQty();   // a sheet closed inside the wait posts at once
  openSheet = null;
  for (const b of listEl.querySelectorAll('[data-long="1"]')) b.dataset.long = '';
  if (sheetOpener) sheetOpener(sheetBack);
  sheetBack.classList.add('hidden');
}

// The page reloading itself with a sheet open left its entry behind, and the first Back did nothing (2026-12-28, the last-10 review's #66).
if (history.state && history.state.sheet) history.replaceState(null, '');

// No jump to the Video tab over an open sheet (2026-12-28, the last-10 review's #30).
Neon.watchBlocked = () => Neon.blockedByDefault() || openSheet !== null;

window.addEventListener('popstate', () => { if (openSheet) hideSheet(); });
sheetClose.addEventListener('click', closeSheet);
sheetBack.addEventListener('click', ev => { if (ev.target === sheetBack) closeSheet(); });
document.addEventListener('keydown', ev => {
  if (ev.key !== 'Escape' || Neon.composingKey(ev)) return;
  if (Neon.armed()) { ev.preventDefault(); Neon.disarm(); return; }
  if (openSheet) { ev.preventDefault(); closeSheet(); }
});

// ── The line's sheet ─────────────────────────────────────────────────

function lineOf(id) {
  return list ? allItems(list).find(i => i.id === id) || null : null;
}

function openLine(id) {
  const item = lineOf(id);
  if (!item || !words) return;
  showSheet({ kind: 'line', id, qty: item.qty || 1, mayGo: false });
  sheetTitle.textContent = item.name || item.text;
  qtyEl.textContent = String(item.qty || 1);
  qtyLess.setAttribute('aria-label', words.less);
  qtyLess.title = words.less;
  qtyMore.setAttribute('aria-label', words.more);
  qtyMore.title = words.more;
  qtyEl.title = words.quantity;
  renaming = false;
  renameText.value = item.name || '';
  renameText.setAttribute('aria-label', words.rename);
  renameSave.textContent = words.save;
  syncRename();
  paintRemove(false);
  placeButton.textContent = words.place;
}

// The 5 s read: the open sheet's quantity and name follow the line unless a change waits or the rename box has focus or a name typed; a line gone meanwhile
// closes the sheet with the sentence (quietly after a rename that merged it into another line, whose sentence is shown already). A read that
// started after the rename and still has the line shows it didn't merge, so a later removal says gone again (2026-11-07, the second review).
function followLine(l) {
  if (!openSheet || (openSheet.kind !== 'line' && openSheet.kind !== 'place')) return;
  const item = allItems(l).find(i => i.id === openSheet.id);
  if (!item) {
    const quiet = openSheet.mayGo;
    closeSheet();
    if (!quiet && words) say(words.gone);
    return;
  }
  if (openSheet.quietFrom !== undefined && shownFrom >= openSheet.quietFrom) openSheet.mayGo = false;
  if (openSheet.kind !== 'line') return;   // the place sheet's title is its question, not the line's name
  sheetTitle.textContent = item.name || item.text;
  if (!pendingQty) {
    openSheet.qty = item.qty || 1;
    qtyEl.textContent = String(openSheet.qty);
  }
  if (document.activeElement !== renameText && !renaming) {
    renameText.value = item.name || '';
    syncRename();
  }
}

// − and + show the new quantity at once and post it 350 ms after the last tap: one request for a burst, the absolute quantity. The poll is held
// from the first tap, so a read can't draw the old quantity back while a change waits.
function stepQty(delta) {
  if (!openSheet || openSheet.kind !== 'line') return;
  const qty = Math.max(1, openSheet.qty + delta);
  openSheet.qty = qty;
  qtyEl.textContent = String(qty);
  if (pendingQty) clearTimeout(pendingQty.timer);
  pendingQty = { id: openSheet.id, qty, timer: setTimeout(flushQty, 350) };
}

async function flushQty() {
  if (!pendingQty) return;
  const p = pendingQty;
  clearTimeout(p.timer);
  pendingQty = null;
  await act('/api/shopping/quantity', { id: p.id, qty: p.qty });
}

qtyLess.addEventListener('click', () => stepQty(-1));
qtyMore.addEventListener('click', () => stepQty(1));

function syncRename() {
  renameSave.disabled = renameText.value.trim() === '';
}

// The reply, or null when nothing was posted (2026-11-07: ⌖ place saves a typed name first, goes on only if it went through, and shows its sentence).
async function saveRename() {
  const s = openSheet;
  const name = renameText.value.trim();
  if (!s || s.kind !== 'line' || name === '') return null;
  if (pendingQty) await flushQty();
  const from = readsStarted + 1;   // no read starts while the post runs (held), so the next one is the first to see the rename
  const r = await act('/api/shopping/rename', { id: s.id, name });
  if (r.ok) {
    s.mayGo = true;   // a merge takes this line away: the sheet then closes without a second sentence
    s.quietFrom = from;
    if (renameText.value.trim() === name) renaming = false;
    renameText.blur();
  } else if (r.status === 404 && openSheet === s) {
    closeSheet();
  }
  return r;
}

// Whether the rename box holds a name other than the line's in the last read (2026-11-07), what ⌖ place saves before it opens.
function renameTyped() {
  const s = openSheet;
  const typed = renameText.value.trim();
  if (!s || s.kind !== 'line' || typed === '' || !list) return false;
  const item = allItems(list).find(i => i.id === s.id);
  return !!item && typed !== (item.name || '');
}

renameText.addEventListener('input', () => { renaming = true; syncRename(); });
renameText.addEventListener('keydown', ev => {
  if (Neon.enter(ev)) {
    ev.preventDefault();
    saveRename();
  }
});
renameSave.addEventListener('click', saveRename);

function paintRemove(on) {
  removeButton.classList.toggle('armed', on);
  const text = words ? (on ? words.removeArmed : words.remove) : '🗑️';
  removeButton.textContent = text;
  removeButton.setAttribute('aria-label', text);
  removeButton.title = text;
}

Neon.armTwice(removeButton, paintRemove, () => {
  if (!openSheet || openSheet.kind !== 'line') return;
  const id = openSheet.id;
  if (pendingQty && pendingQty.id === id) { clearTimeout(pendingQty.timer); pendingQty = null; }   // it goes: no quantity after it
  openSheet.mayGo = true;
  closeSheet();
  act('/api/shopping/remove', { id });
});

// ── The place sheet ─────────────────────────────────────────────────
// The PC's place picker: the store's places, the line's row marked, a filter over 8 rows. A tap places the line, closes the sheet and reads the list
// again, so the line moves to its new group; the forget row takes two taps. Every label goes in as text: a location's name can come from the model or
// a store's documents.

// ⌖ place (2026-11-07, the code review): a typed name is saved first, as Save would (it was dropped), then a waiting quantity is posted, and the
// sheet opens only while the line's sheet is still the open one: closed meanwhile, it stays closed. After a rename the line may have merged into
// another, which shows only at the next read, so the place sheet then closes quietly when the line is gone; the rename said what happened, and
// its sentence leads the place sheet's note (2026-11-07, the second review: showing the sheet wiped it).
async function openPlace() {
  const s = openSheet;
  if (!s || s.kind !== 'line' || !words) return;
  const id = s.id;
  let said = '';
  if (renameTyped()) {
    const r = await saveRename();
    if (!r || !r.ok) return;   // refused or the line gone: its sentence is shown
    said = r.message || '';
  }
  if (pendingQty) await flushQty();
  if (openSheet !== s) return;
  showSheet({ kind: 'place', id, mayGo: s.mayGo, quietFrom: s.quietFrom });
  const withSaid = text => [said, text].filter(Boolean).join(' ');
  sheetSay(said);
  places = null;
  placeList.replaceChildren();
  placeNone.classList.add('hidden');
  placeFilter.value = '';
  placeFilter.classList.add('hidden');
  placeFilter.placeholder = words.placeFilter;
  placeFilter.setAttribute('aria-label', words.placeFilter);
  const r = await Neon.get('/api/shopping/places?id=' + encodeURIComponent(String(id)), false);
  if (!openSheet || openSheet.kind !== 'place' || openSheet.id !== id) return;
  if (r.status === 404) {
    const quiet = openSheet.mayGo;
    closeSheet();
    if (!quiet) say(words.gone);
    return;
  }

  if (!r.ok || !r.json) {
    sheetSay(withSaid(words.placeFailed));   // the sheet stays, saying so (2026-11-07: it stayed empty)
    return;
  }
  openSheet.mayGo = false;   // read after the rename and the line is there: it didn't merge
  places = r.json;
  if (places.title) sheetTitle.textContent = places.title;   // an unavailable list's sheet has none: the line's name stays
  sheetSay(withSaid(places.note));
  drawPlaces();
}

function drawPlaces() {
  if (!places || !words) return;
  Neon.disarm();
  const choices = places.choices || [];
  const rows = choices.length + (places.canForget ? 1 : 0);
  placeFilter.classList.toggle('hidden', rows <= 8);
  const typed = placeFilter.classList.contains('hidden') ? '' : placeFilter.value.trim();
  const q = typed.toLowerCase();
  const shown = [];
  choices.forEach((choice, i) => { if (!q || choice.label.toLowerCase().includes(q)) shown.push(placeRow(choice, i === places.current)); });
  if (places.canForget && (!q || words.forgetPlace.toLowerCase().includes(q))) shown.push(forgetPlaceRow());
  placeList.replaceChildren(...shown);
  const none = rows > 0 && shown.length === 0 ? words.noMatch.replace('{0}', () => typed) : '';
  placeNone.textContent = none;
  placeNone.classList.toggle('hidden', !none);
}

function placeRow(choice, here) {
  const b = el('button', 'shop-place' + (here ? ' here' : ''), choice.label);
  b.type = 'button';
  if (here) b.setAttribute('aria-current', 'true');
  const pick = {};
  if (choice.location !== undefined && choice.location !== null) pick.location = choice.location; else pick.section = choice.section;
  b.addEventListener('click', () => postPlace(pick));
  return b;
}

function forgetPlaceRow() {
  const b = el('button', 'shop-place', words.forgetPlace);
  b.type = 'button';
  Neon.armTwice(b, on => {
    b.classList.toggle('armed', on);
    b.textContent = on ? words.forgetPlaceArmed : words.forgetPlace;
  }, () => postPlace({ forget: true }));
  return b;
}

function postPlace(pick) {
  if (!openSheet || openSheet.kind !== 'place' || !places) return;
  const body = Object.assign({ id: openSheet.id, store: places.store }, pick);
  openSheet.mayGo = true;
  closeSheet();
  act('/api/shopping/place', body);
}

placeButton.addEventListener('click', openPlace);
placeFilter.addEventListener('input', drawPlaces);

// ── The past items' sheet ────────────────────────────────────────────
// What was bought before and is not on the list now, the PC's add page: a tap adds one again at its last quantity (the row leaves, the sheet
// stays for the next), a two-tap 🗑️ forgets it. A filter over 8 rows, as the 🗂️ sheet's.

async function openPast() {
  if (!words) return;
  showSheet({ kind: 'past' });
  sheetTitle.textContent = words.pastTitle;
  pastFilter.value = '';
  pastFilter.placeholder = words.filter;
  pastFilter.setAttribute('aria-label', words.filter);
  pastFilter.classList.add('hidden');   // the last visit's, until the read says what is needed (2026-12-28, the last-10 review's #28)
  pastNone.classList.add('hidden');
  bought = null;
  pastList.replaceChildren();
  pastCaption.textContent = '';
  await readPast();
}

// An answer that isn't the last read's is dropped, and an add or a forget counts as later than any read under way: Milk's read landing while Eggs'
// post ran drew Eggs again, and a second tap added it twice (2026-12-28, the last-10 review's #35).
const pastReads = Neon.newest();

async function readPast() {
  const r = await Neon.get('/api/shopping/bought', false, pastReads.start());
  if (r.stale) return;
  if (!openSheet || openSheet.kind !== 'past') return;
  if (!r.ok || !r.json) { if (!bought) sheetSay(words.pastFailed); return; }   // it stayed blank and said nothing (2026-12-26, the last-10 review's #72)
  if (sheetNote.textContent === words.pastFailed) sheetSay('');
  bought = r.json;
  drawPast();
}

function drawPast() {
  if (!bought || !words) return;
  Neon.disarm();
  pastCaption.textContent = bought.caption || '';
  const items = bought.items || [];
  pastFilter.classList.toggle('hidden', items.length <= 8);
  const q = pastFilter.classList.contains('hidden') ? '' : pastFilter.value.trim().toLowerCase();
  const shown = items.filter(i => !q || i.name.toLowerCase().includes(q));
  Neon.keepFocus(pastList, () => pastList.replaceChildren(...shown.map(pastRow)), () => sheetClose);   // 2026-12-28, the last-10 review's #6: it left the sheet
  const none = items.length > 0 && shown.length === 0 ? words.noMatch.replace('{0}', () => pastFilter.value.trim()) : '';
  pastNone.textContent = none;
  pastNone.classList.toggle('hidden', !none);
}

function pastRow(item) {
  const r = el('div', 'shop-past-row');
  const add = el('button', 'shop-past-add', item.text);
  add.type = 'button';
  add.dataset.focus = 'past:' + item.id;
  add.addEventListener('click', () => reAdd(item));
  r.appendChild(add);
  const forget = el('button', 'shop-forget', '🗑️');
  forget.type = 'button';
  forget.dataset.focus = 'forget:' + item.id;
  Neon.armTwice(forget, Neon.paintArmed(forget, on => on ? words.forgetArmed : words.forget), () => forgetPast(item));
  r.appendChild(forget);
  return r;
}

async function reAdd(item) {
  pastReads.past();
  const view = bought;
  const at = view ? view.items.indexOf(item) : -1;
  if (view) {
    view.items = view.items.filter(i => i.id !== item.id);   // the row leaves at once: a second tap finds nothing to add
    drawPast();
  }
  const r = await act('/api/shopping/readd', { id: item.id });
  if (!r.ok && at >= 0 && view === bought) {   // refused: its row back in its place, whatever the read below brings
    view.items.splice(at, 0, item);
    drawPast();
  }
  if (openSheet && openSheet.kind === 'past') await readPast();
}

async function forgetPast(item) {
  pastReads.past();
  await act('/api/shopping/forget', { id: item.id });
  if (openSheet && openSheet.kind === 'past') await readPast();
}

pastFilter.addEventListener('input', drawPast);

const poller = Neon.poll(load, 5000);
// The Chat badge (2026-10-15): a reply running, a question waiting.
Neon.pollPulse();

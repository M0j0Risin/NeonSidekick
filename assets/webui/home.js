// NeonSidekick's Web UI, the Home tab (2026-10-15): the home bar's items as tiles over Home Assistant's live states, a room's or a device's
// sheet, the rooms (2026-10-16: each room's switch, its devices and its scenes; the scenes alone until then), Ask the house, and the cards (the PC's YouTube window, its meters, the model). Read every 1.5 seconds while visible (a 304
// when nothing changed), every 300 ms for a moment after a tap. The tab exists only while Web UI › Home is on at the PC (later on
// 2026-10-15: a read-only tab whose taps did nothing went); a tap that asks (an unlock, a garage, gate or door, a disarm) asks here first.
// Every word is the app's (the tab's words come with each read).
'use strict';

const { el, say, post } = Neon;
const statusEl = document.getElementById('ha-status');
const tilesEl = document.getElementById('tiles');
const roomsEl = document.getElementById('rooms');
const roomGroups = roomsEl.querySelector('.room-groups');
const askEl = document.getElementById('ask');
const askText = document.getElementById('ask-text');
const askSend = document.getElementById('ask-send');
const answerEl = document.getElementById('ask-answer');
const videoEl = document.getElementById('video');
const pcEl = document.getElementById('pc');
const modelEl = document.getElementById('model');
const sheetBack = document.getElementById('sheet-back');
const sheetTitle = document.getElementById('sheet-title');
const sheetBody = document.getElementById('sheet-body');
const sheetNote = document.getElementById('sheet-note');
const still = window.matchMedia('(prefers-reduced-motion: reduce)');
let home = null;
let words = null;
let quickUntil = 0;
let openSheet = null;   // { ref, timer }
let camera = null;   // the open sheet's camera: { ref, box, img, status, refresh, abort, running, waitUntil }
let sheetJson = null;   // the sheet as drawn, null when it isn't one of the app's (the last-10 review's #54)
let videoAt = null;   // { position, at } while playing: the clock runs on between reads

// ── Reading ───────────────────────────────────────────────────────────

async function load(stale) {
  const r = await Neon.get('/api/home', true, stale);
  if (r.stale) return;   // asked again since: the next answer is the one to draw
  if (r.ok && r.json) {   // a 304: as drawn
    if (Neon.staleAssets(r.json.pulse && r.json.pulse.assets)) return;
    home = r.json;
    words = home.words;
    if (pressing) drawWaits = true; else render();
    if (Neon.pulse) Neon.pulse(home.pulse);
  }
  // After a tap: quick reads until the tile (or a room's switch or row) settles, or six seconds pass. Worked out on every read (2026-12-26, the
  // last-10 review's #74: a 304 left the page asking every 300 ms without end).
  const pending = !!home && (home.tiles.some(t => t.mark === 'pending')
    || (home.rooms || []).some(r => r.mark === 'pending' || r.devices.some(d => d.mark === 'pending')));
  poller.every(Date.now() < quickUntil && pending ? 300 : 1500);
}

// ── A press holds the page still (2026-12-26, the last-10 review's #55) ──
// While a finger or the mouse is down nothing is drawn: a tile replaced under it never got its pointerup, so its long-press fired and the tap was
// lost. What a read brought meanwhile is drawn just after the release's click, which comes behind the pointerup (at once for a press that ends in
// none: a scroll, a drag off).
let pressing = false;
let drawWaits = false;
let releaseTimer = null;

function released(ms) {
  if (!pressing) return;
  clearTimeout(releaseTimer);
  releaseTimer = setTimeout(() => {
    pressing = false;
    if (drawWaits) { drawWaits = false; render(); }
  }, ms);
}

document.addEventListener('pointerdown', ev => {
  if (ev.button || ev.ctrlKey) return;   // a Mac's context menu takes the other button's pointerup, and a Ctrl+click's (2026-12-27, the last-10 review's #21)
  clearTimeout(releaseTimer);
  pressing = true;
}, true);
document.addEventListener('click', () => released(0));
document.addEventListener('pointerup', () => released(300));
document.addEventListener('pointercancel', () => released(0));
window.addEventListener('blur', () => released(0));

function render() {
  statusEl.textContent = home.statusText || '';
  statusEl.classList.toggle('hidden', !home.statusText);
  renderTiles();
  renderRooms();
  renderAsk();
  renderVideo();
  renderPc();
  renderModel();
}

// ── The tiles ─────────────────────────────────────────────────────────

let tilesJson = null;   // the tiles as drawn: the same again leaves them be

function renderTiles() {
  const json = JSON.stringify(home.tiles);
  if (json === tilesJson) return;
  tilesJson = json;
  Neon.keepFocus(tilesEl, () => {
    tilesEl.replaceChildren();
    let group = null;
    let groupEl = null;
    for (const tile of home.tiles) {
      if (tile.group !== group) {
        group = tile.group;
        groupEl = el('div', 'tile-group');
        tilesEl.appendChild(groupEl);
      }
      const b = tileButton(tile);
      b.dataset.focus = group + ':' + tile.ref;
      groupEl.appendChild(b);
    }
  });
}

function tileButton(tile) {
  const b = el('button', 'tile tone-' + tile.tone + (tile.mark ? ' ' + tile.mark : '') + (tile.sheet ? ' has-sheet' : ''));
  b.type = 'button';
  if (tile.color) b.style.setProperty('--tile', tile.color);
  b.appendChild(el('span', 'glyph', tile.glyph));
  const text = el('span', 'text');
  text.appendChild(el('span', 'name', tile.name));
  if (tile.value) text.appendChild(el('span', 'value', tile.value));
  b.appendChild(text);
  if (tile.sheet) b.appendChild(el('span', 'more', '›'));
  b.setAttribute('aria-label', tile.name + (tile.value ? ', ' + tile.value : ''));
  if (tile.tone === 'on' || tile.tone === 'off') b.setAttribute('aria-pressed', tile.tone === 'on' ? 'true' : 'false');
  b.title = tile.note;
  b.disabled = tile.action === 'none' && !tile.sheet;
  longPress(b, () => { if (tile.sheet) showSheet(tile.ref); }, () => tap(tile));
  return b;
}

// A tap acts; a long-press (or the ›) opens the sheet. A pointer-event timer: iOS sends no contextmenu, and the tile's CSS stops its text
// selection and its link menu. A press that leaves the node, or a mouse button other than the first, is none (2026-12-26, the last-10 review's #83).
let forgetLong = null;   // the last long-press's click no longer waited for, as its sheet closes

function longPress(node, onLong, onTap) {
  let timer = null;
  let fired = false;
  let x = 0;
  let y = 0;
  node.addEventListener('pointerdown', ev => {
    fired = false;
    if (ev.button || ev.ctrlKey) return;
    x = ev.clientX;
    y = ev.clientY;
    timer = setTimeout(() => { timer = null; fired = true; forgetLong = () => { fired = false; }; onLong(); }, 500);
  });
  const cancel = () => { if (timer) { clearTimeout(timer); timer = null; } };
  node.addEventListener('pointermove', ev => { if (Math.abs(ev.clientX - x) > 10 || Math.abs(ev.clientY - y) > 10) cancel(); });
  node.addEventListener('pointerup', cancel);
  node.addEventListener('pointercancel', cancel);
  node.addEventListener('pointerleave', cancel);
  node.addEventListener('click', ev => {
    // The click a long-press ends in, which may never come (the release lands on the sheet): never a key's (2026-12-28, the last-10 review's #29).
    const long = fired;
    fired = false;
    if (long && ev.detail) return;
    if (ev.target.classList && ev.target.classList.contains('more')) { onLong(); return; }
    onTap();
  });
}

async function tap(tile, confirmed) {
  if (tile.action === 'detail') { if (tile.sheet) showSheet(tile.ref); return; }
  if (tile.action !== 'call' && tile.action !== 'confirm') return;
  say('');
  const r = await post('/api/home/tap', { ref: tile.ref, confirmed: !!confirmed });
  if (r.json && r.json.needsConfirm) { askFirst(r.json.prompt, () => tap(tile, true)); return; }
  if (!r.ok) { say(r.message || ''); return; }
  quickUntil = Date.now() + 6000;
  poller.every(300);
  poller.now();
}

// ── The sheet ─────────────────────────────────────────────────────────
// A room's devices or a device's actions, slid up from the bottom. It pushes a history entry, so Back, ✕ or a tap outside closes it; an
// installed iPhone app has no back swipe, so the ✕ always shows.

let sheetOpener = null;   // gives the keyboard back to what opened the sheet (Neon.opener)

async function showSheet(ref) {
  const wasOpen = openSheet !== null;
  if (!wasOpen) sheetOpener = Neon.opener();
  if (openSheet) clearInterval(openSheet.timer);
  openSheet = { ref, timer: setInterval(() => { if (!document.hidden) readSheet(ref, true); }, 1000), read: 0, drawn: 0, out: 0 };
  emptySheet();
  sheetSay('');
  sheetBack.classList.remove('hidden');
  if (!wasOpen) history.pushState({ sheet: true }, '');
  await readSheet(ref);
  document.getElementById('sheet-close').focus();
}

// Nothing of the sheet before, a question's Yes and No included: until the first read lands its buttons would act on the other device (2026-12-27, the
// last-10 review's #13: a tap on the lamp's sheet unlocked the door).
function emptySheet() {
  sheetJson = null;
  sheetTitle.textContent = '';
  sheetBody.replaceChildren();
}

// The reads are numbered, and an answer older than the one drawn is dropped (2026-12-27, the last-10 review's #25: a slow one drew the lamp off again
// after the tap that turned it on). The timer's waits for the one out, never more than ReadWaitMs: one hung on a lost network stops nothing.
const ReadWaitMs = 5000;

async function readSheet(ref, timed) {
  const sheet = openSheet;
  if (timed && sheet.out && Date.now() - sheet.out < ReadWaitMs) return;
  const n = ++sheet.read;
  sheet.out = Date.now();
  const r = await Neon.get('/api/home/sheet?ref=' + encodeURIComponent(ref), false);
  if (n === sheet.read) sheet.out = 0;
  if (openSheet !== sheet || sheet.asking || n < sheet.drawn) return;
  if (!r.ok || !r.json) {
    if (r.status === 404) closeSheet();
    else if (!sheetJson) sheetSay(words.sheetNotRead);   // it would stand empty without a word
    return;
  }
  if (pressing && sheetJson) return;   // the next second's read draws it; one just opened by the press itself is drawn at once
  sheet.drawn = n;
  if (sheetNote.textContent === words.sheetNotRead) sheetSay('');
  const json = JSON.stringify(r.json);
  if (json === sheetJson) return;   // as drawn: a press on it and the keyboard's place stand (2026-12-26, the last-10 review's #54)
  sheetJson = json;
  Neon.keepFocus(sheetBody, () => drawSheet(r.json), () => document.getElementById('sheet-close'));
}

// Hidden, the page asks nothing (2026-12-28, the last-10 review's #57: once a second, all night on a phone's other tab); shown again, at once.
document.addEventListener('visibilitychange', () => { if (!document.hidden && openSheet && openSheet.ref) readSheet(openSheet.ref, true); });

// A sentence in the open sheet, which covers the page's line (its #79: a refused action said nothing there).
function sheetSay(text) {
  sheetNote.textContent = openSheet ? (text || '') : '';
  sheetNote.classList.toggle('hidden', !sheetNote.textContent);
}

function tell(text) {
  say(text || '');
  sheetSay(text);
}

function drawSheet(sheet) {
  sheetTitle.textContent = sheet.title + (sheet.state ? ' · ' + sheet.state : '');
  sheetBody.replaceChildren();
  for (const row of sheet.rows) {
    const line = el('div', 'sheet-row');
    const head = el('div', 'sheet-head');
    head.appendChild(el('span', 'glyph', row.glyph));
    head.appendChild(el('span', 'name', row.name));
    if (row.entity) head.appendChild(el('span', 'state', row.state));
    line.appendChild(head);
    if (row.actions.length) {
      const acts = el('div', 'sheet-actions');
      for (const a of row.actions) {
        const b = el('button', null, a.label);
        b.type = 'button';
        b.dataset.focus = row.entity + ':' + acts.childElementCount;   // by its place: its label changes with what it did
        b.addEventListener('click', () => act(sheet.ref, row.entity, a));
        acts.appendChild(b);
      }
      line.appendChild(acts);
    }
    sheetBody.appendChild(line);
  }
  if (sheet.camera) {
    if (!camera || camera.ref !== sheet.ref) { dropCamera(); camera = cameraBox(sheet.ref); fetchStill(); }
    sheetBody.insertBefore(camera.box, sheetBody.firstChild);
  } else {
    dropCamera();
  }
}

// ── A camera's still (2026-10-27) ─────────────────────────────────────
// A camera's sheet shows its still: fetched as the sheet opens and on ↻ only, never on the sheet's own reads (each one a request to Home
// Assistant and the camera), the box kept across those reads so the picture stays. ↻ waits while a still comes, and after a "slow down" for
// as long as the app says. Closing the sheet, or a read that is no longer a camera's, drops the box and ends a fetch under way.

function cameraBox(ref) {
  const c = { ref, box: el('div', 'home-camera'), img: el('img', 'home-camera-picture hidden'), status: el('span', 'home-camera-status'), refresh: el('button', 'home-camera-refresh', words.cameraRefresh), abort: null, running: false, waitUntil: 0 };
  c.img.alt = '';
  c.refresh.type = 'button';
  c.refresh.dataset.focus = 'camera';
  c.refresh.addEventListener('click', fetchStill);
  const bar = el('div', 'home-camera-bar');
  bar.appendChild(c.status);
  bar.appendChild(c.refresh);
  c.box.appendChild(c.img);
  c.box.appendChild(bar);
  return c;
}

function paintCamera(c) {
  const waiting = Date.now() < c.waitUntil;
  c.refresh.disabled = c.running || waiting;
  c.refresh.textContent = c.running ? words.cameraFetching : words.cameraRefresh;
}

async function fetchStill() {
  const c = camera;
  if (!c || c.running || Date.now() < c.waitUntil) return;
  const back = Neon.busy(c.refresh);
  c.running = true;
  c.abort = new AbortController();
  paintCamera(c);
  const r = await Neon.picture('/api/home/camera?ref=' + encodeURIComponent(c.ref), c.abort.signal);
  if (camera !== c) return;   // closed, or another sheet's since
  c.running = false;
  c.abort = null;
  if (r.ok) {
    c.img.src = r.dataUrl;
    c.img.classList.remove('hidden');
    c.status.textContent = '';
  } else {
    c.status.textContent = r.message || '';
  }
  c.status.classList.toggle('failed', !r.ok);
  if (r.status === 429 && r.retryAfter) {
    c.waitUntil = Date.now() + r.retryAfter * 1000;
    setTimeout(() => { if (camera === c) paintCamera(c); }, r.retryAfter * 1000 + 50);
  }
  paintCamera(c);
  back(c.refresh.disabled ? document.getElementById('sheet-close') : null);   // told to wait, it stays off
}

function dropCamera() {
  if (!camera) return;
  if (camera.abort) camera.abort.abort();
  camera.box.remove();
  camera = null;
}

async function act(ref, entity, action, confirmed) {
  tell('');
  const r = await post('/api/home/act', { ref, entity, index: action.index, label: action.label, confirmed: !!confirmed });
  if (r.json && r.json.needsConfirm) { askFirst(r.json.prompt, () => act(ref, entity, action, true)); return; }
  if (!r.ok) tell(r.message);
  quickUntil = Date.now() + 6000;
  if (r.ok) poller.every(300);
  poller.now();
  if (openSheet) readSheet(openSheet.ref);
}

// The question the bar asks at the PC, here: in the sheet (opened for it when none is), Yes or No.
function askFirst(prompt, yes) {
  const opened = openSheet === null;
  if (opened) {
    sheetOpener = Neon.opener();
    openSheet = { ref: null, timer: null, read: 0, drawn: 0, out: 0 };
    sheetBack.classList.remove('hidden');
    history.pushState({ sheet: true }, '');
  }
  openSheet.asking = true;
  emptySheet();   // the question is written over the sheet
  const back = () => {
    openSheet.asking = false;
    emptySheet();
    if (opened) { closeSheet(); return; }
    document.getElementById('sheet-close').focus();
    readSheet(openSheet.ref);
  };
  sheetTitle.textContent = prompt;
  const choices = el('div', 'choices');
  const no = el('button', null, words.no);
  no.type = 'button';
  no.addEventListener('click', back);
  const ok = el('button', 'primary', words.yes);
  ok.type = 'button';
  ok.addEventListener('click', () => { back(); yes(); });
  choices.appendChild(no);
  choices.appendChild(ok);
  sheetBody.appendChild(choices);
  no.focus();
}

function closeSheet() {
  if (!openSheet) return;
  if (history.state && history.state.sheet) history.back(); else hideSheet();
}

function hideSheet() {
  if (openSheet && openSheet.timer) clearInterval(openSheet.timer);
  openSheet = null;
  if (forgetLong) forgetLong();
  sheetJson = null;
  sheetSay('');
  if (sheetOpener) sheetOpener(sheetBack);
  dropCamera();
  sheetBack.classList.add('hidden');
}

// The page reloading itself with a sheet open left its entry behind, and the first Back did nothing (2026-12-28, the last-10 review's #66).
if (history.state && history.state.sheet) history.replaceState(null, '');

// No jump to the Video tab over an open sheet (2026-12-28, the last-10 review's #30).
Neon.watchBlocked = () => Neon.blockedByDefault() || openSheet !== null;

window.addEventListener('popstate', () => { if (openSheet) hideSheet(); });
document.getElementById('sheet-close').addEventListener('click', closeSheet);
sheetBack.addEventListener('click', ev => { if (ev.target === sheetBack) closeSheet(); });
document.addEventListener('keydown', ev => { if (ev.key === 'Escape' && !Neon.composingKey(ev) && openSheet) { ev.preventDefault(); closeSheet(); } });

// ── Rooms, Ask the house ──────────────────────────────────────────────

// The rooms (2026-10-16, the user's ask: the scenes' boxes became rooms, each doing what /homebar show <room> does at the PC): a box per room, its
// header the room's name, its lights on of all and its switch (which works folded), then an All lights row with the same switch, a row per device
// (a switch, or its first action as a button, and › for its sheet; a long-press on the row too), then its scenes. The home bar's rooms open,
// the rest folded (every box open when none is on the bar); a fold the user toggles is kept on this device under neon.home.scenes.<key> (the
// scenes' boxes' key, so their folds carry over), and in memory beside it where storage throws. The page reads every 1.5 s and a light anywhere
// changes the whole list, so each box is drawn again only when its own JSON changed, in place: a long-press, the scroll place and the other boxes'
// open state are never torn down by a light in another room.
const roomFolds = new Map();
const roomsDrawn = new Map();   // key → { json, node }

function roomOpen(room, anyOnBar) {
  const key = 'neon.home.scenes.' + room.key;
  if (roomFolds.has(key)) return roomFolds.get(key);
  try {
    const kept = localStorage.getItem(key);
    if (kept === '1' || kept === '0') return kept === '1';
  } catch { /* private mode, blocked storage: the default */ }
  return anyOnBar ? room.onBar : true;
}

function keepRoomFold(room, open) {
  const key = 'neon.home.scenes.' + room.key;
  roomFolds.set(key, open);
  try { localStorage.setItem(key, open ? '1' : '0'); } catch { /* kept in memory only */ }
}

function renderRooms() {
  const rooms = home.rooms || [];
  const has = rooms.length > 0;
  roomsEl.classList.toggle('hidden', !has);
  roomsEl.querySelector(':scope > summary').textContent = words.rooms;
  const anyOnBar = rooms.some(r => r.onBar);
  const shown = new Set();
  // The keyboard stays on its control, the switch just pressed included (2026-12-27, the last-10 review's #18): each has a data-focus of its own.
  Neon.keepFocus(roomGroups, () => {
    rooms.forEach((room, i) => {
      shown.add(room.key);
      const json = JSON.stringify([room, home.controls]);
      const drawn = roomsDrawn.get(room.key);
      let node = drawn ? drawn.node : null;
      if (!drawn || drawn.json !== json) {
        const fresh = roomBox(room, anyOnBar, node);
        if (node) node.replaceWith(fresh);
        node = fresh;
        roomsDrawn.set(room.key, { json, node });
      }
      if (roomGroups.children[i] !== node) roomGroups.insertBefore(node, roomGroups.children[i] || null);
    });
    for (const [key, drawn] of roomsDrawn) {
      if (!shown.has(key)) { drawn.node.remove(); roomsDrawn.delete(key); }
    }
  });
}

// One box. Its header switch is the box's sibling, never inside the <summary> (a button nested in the details' own button is flagged by
// accessibility checkers, and its tap would fold the box): placed over the summary's right end by the CSS.
function roomBox(room, anyOnBar, old) {
  const wrap = el('div', 'room-box');
  wrap.dataset.key = room.key;
  const box = el('details', 'room-fold');
  const oldBox = old && old.querySelector('details');
  box.open = oldBox ? oldBox.open : roomOpen(room, anyOnBar);
  const summary = el('summary', room.ref ? 'with-switch' : null);
  summary.dataset.focus = room.key + ':fold';
  summary.appendChild(el('span', 'room-name', room.name));
  if (room.value) summary.appendChild(el('span', 'room-count', room.value));
  box.appendChild(summary);
  if (room.ref) {
    const all = el('div', 'room-row room-all');
    all.appendChild(el('span', 'room-row-text', words.allLights));
    all.appendChild(roomSwitch(room, words.allLights + ' · ' + room.name));
    box.appendChild(all);
  }
  for (const device of room.devices) box.appendChild(deviceRow(room, device));
  if (room.scenes.length) {
    const scenes = el('div', 'room-scenes');
    scenes.appendChild(el('div', 'room-scenes-label', words.scenes));
    const row = el('div', 'room-scene-row');
    for (const scene of room.scenes) {
      const b = el('button', null, scene.label || scene.name);
      b.type = 'button';
      b.title = scene.name;
      b.setAttribute('aria-label', scene.name);
      b.disabled = !home.controls;
      b.dataset.focus = room.key + ':' + scene.id;
      b.addEventListener('click', async () => {
        const r = await post('/api/home/scene', { id: scene.id });
        say(r.ok ? '' : r.message || '');
      });
      row.appendChild(b);
    }
    scenes.appendChild(row);
    box.appendChild(scenes);
  }
  // Opening it above queues a toggle of its own: that one is the default (or the old box's), not the user's.
  let opened = box.open;
  box.addEventListener('toggle', () => {
    if (opened) { opened = false; if (box.open) return; }
    keepRoomFold(room, box.open);
  });
  wrap.appendChild(box);
  if (room.ref) wrap.appendChild(roomSwitch(room, room.name, 'head'));
  return wrap;
}

// A room's switch (the header's and the All lights row's): the bar's own area chip, or a zone's group light, through the tile's tap (its question
// asked here first where the PC's bar asks).
function roomSwitch(room, label, extra) {
  const b = el('button', 'room-switch tone-' + room.tone + (room.mark ? ' ' + room.mark : '') + (extra ? ' ' + extra : ''));
  b.type = 'button';
  b.setAttribute('role', 'switch');
  b.setAttribute('aria-checked', room.on ? 'true' : 'false');
  b.setAttribute('aria-label', label);
  b.dataset.focus = room.key + ':' + (extra || 'all');
  if (room.color) b.style.setProperty('--tile', room.color);
  b.appendChild(el('i'));
  b.disabled = !home.controls;
  b.addEventListener('click', () => tap({ ref: room.ref, action: 'call' }));
  return b;
}

// A device's row: its quick control (a switch, or its first action as a button; none for a thermostat), › and a long-press for its sheet.
function deviceRow(room, device) {
  const ref = 'entity:' + device.entity;
  const focus = room.key + ':' + ref;   // a light in a zone stands in its own room's box too
  const row = el('div', 'room-row tone-' + device.tone + (device.mark ? ' ' + device.mark : ''));
  row.dataset.entity = device.entity;
  if (device.color) row.style.setProperty('--tile', device.color);
  if (device.note) row.title = device.note;
  const text = el('span', 'room-row-text');
  text.appendChild(el('span', 'glyph', device.glyph));
  // Its box's name left off (2026-10-17, the user's phone); the whole name its title.
  const name = el('span', 'room-row-name', device.short || device.name);
  if (device.short) name.title = device.name;
  text.appendChild(name);
  text.appendChild(el('span', 'room-row-state', device.state));
  row.appendChild(text);
  const action = { index: 0, label: device.label, ask: device.ask };
  if (device.control === 'switch') {
    const s = el('button', 'room-switch');
    s.type = 'button';
    s.setAttribute('role', 'switch');
    s.setAttribute('aria-checked', device.on ? 'true' : 'false');
    s.setAttribute('aria-label', device.name);
    s.appendChild(el('i'));
    s.disabled = !home.controls;
    s.dataset.focus = focus + ':act';
    s.addEventListener('click', () => act(ref, device.entity, action));
    row.appendChild(s);
  } else if (device.control === 'button') {
    const b = el('button', 'room-act', device.label);
    b.type = 'button';
    b.disabled = !home.controls;
    b.dataset.focus = focus + ':act';
    b.addEventListener('click', () => act(ref, device.entity, action));
    row.appendChild(b);
  }
  const more = el('button', 'room-more', '›');
  more.type = 'button';
  more.setAttribute('aria-label', words.actions + ': ' + device.name);
  more.title = words.actions;
  more.dataset.focus = focus + ':more';
  more.addEventListener('click', () => showSheet(ref));
  row.appendChild(more);
  longPress(text, () => showSheet(ref), () => {});
  return row;
}

function renderAsk() {
  askEl.classList.toggle('hidden', !home.controls || home.status === 'off');
  askEl.querySelector('h2').textContent = words.askTheHouse;
  askSend.textContent = words.ask;
}

async function sendAsk() {
  const typed = askText.value;
  const text = typed.trim();
  if (!text || askSend.disabled) return;   // one at a time: Enter twice sent it twice (2026-12-26, the last-10 review's #78)
  const back = Neon.busy(askSend);
  askSend.disabled = true;
  const sent = Neon.sending(askText, typed);   // the next question typed meanwhile stays (2026-12-26, the last-10 review's #82)
  answerEl.classList.add('hidden');
  const r = await post('/api/home/say', { text });
  askSend.disabled = false;
  back();
  answerEl.textContent = r.message || '';
  answerEl.classList.toggle('hidden', !r.message);
  answerEl.classList.toggle('failed', !r.ok);
  sent(r.ok);
}

askSend.addEventListener('click', sendAsk);
askText.addEventListener('keydown', ev => { if (Neon.enter(ev)) { ev.preventDefault(); sendAsk(); } });

// ── The cards ─────────────────────────────────────────────────────────

function clock(seconds) {
  const t = Math.max(0, Math.round(seconds));
  const h = Math.floor(t / 3600);
  const two = n => String(n).padStart(2, '0');
  return (h > 0 ? h + ':' + two(Math.floor(t % 3600 / 60)) : Math.floor(t / 60)) + ':' + two(t % 60);
}

const Remote = [
  ['previous', '⏮', 'Previous'], ['back', '⏪', 'Back 10 seconds'], ['playpause', '⏯', 'Play or pause'], ['forward', '⏩', 'Forward 10 seconds'],
  ['next', '⏭', 'Next'], ['quieter', '🔉', 'Quieter'], ['louder', '🔊', 'Louder'], ['mute', '🔇', 'Mute or unmute'],
];

// The card's words change with every read of a playing video; its remote stays the same buttons, so a press or the keyboard's place lives through
// them (2026-12-26, the last-10 review's #81). A button reads the video as it is at the tap; the row is made anew only when its set changes.
let remoteKey = null;

function renderVideo() {
  const v = home.video;
  videoEl.classList.toggle('hidden', !v);
  if (!v) { videoAt = null; return; }
  videoAt = v.state === 'playing' ? { position: v.position, at: performance.now() } : null;
  // A video waiting for its Video tab has nothing to drive yet (2026-10-16): no remote. A file on a page that can't set its volume (2026-11-13,
  // an iPhone): the phone's buttons own it; mute still works.
  const offered = !home.controls || v.state === 'waiting' ? [] : Remote.filter(([action]) =>
    !((action === 'previous' || action === 'next') && !(v.count > 1)) && !((action === 'quieter' || action === 'louder') && v.fixedVolume));
  const key = offered.map(([action]) => action).join(' ');
  const kept = videoEl.querySelector('.remote');
  const remote = key === remoteKey && kept ? kept : offered.length ? remoteRow(offered) : null;
  remoteKey = key;
  for (const child of [...videoEl.children]) if (child !== remote) child.remove();
  const parts = [el('h2', null, words.nowPlaying), el('div', 'video-title', v.title || '')];
  // Where it plays (2026-10-16): the PC's window or the Video tab, the server's words.
  const meta = [v.author, v.state, v.where, v.count ? v.entry + ' / ' + v.count : null, v.muted ? '🔇' : '🔊 ' + v.volume].filter(x => x).join(' · ');
  parts.push(el('div', 'video-meta', meta), el('div', 'video-clock', clock(v.position) + (v.duration ? ' / ' + clock(v.duration) : '')));
  if (v.failure) parts.push(el('div', 'failed', v.failure));
  videoEl.prepend(...parts);
  if (remote && remote !== kept) videoEl.appendChild(remote);
}

// ⏯ and 🔇 as the last tap left them, until a read has had the time to say so (2026-12-28, the last-10 review's #63: two quick taps did the same thing twice).
const turned = {};   // action → { on, until }

function isOn(action, v) {
  const t = turned[action];
  return t && Date.now() < t.until ? t.on : action === 'playpause' ? v.state === 'playing' : !!v.muted;
}

function remoteRow(offered) {
  const row = el('div', 'remote');
  for (const [action, glyph, label] of offered) {
    const b = el('button', null, glyph);
    b.type = 'button';
    b.setAttribute('aria-label', label);
    b.title = label;
    b.addEventListener('click', async () => {
      const v = home.video;
      if (!v) return;
      const turns = action === 'playpause' || action === 'mute';
      const on = turns && isOn(action, v);
      const mine = { on: !on, until: Infinity };
      if (turns) turned[action] = mine;
      const sent = action === 'playpause' ? (on ? 'pause' : 'play') : action === 'mute' ? (on ? 'unmute' : 'mute') : action;
      const r = await post('/api/home/video', { action: sent });
      mine.until = r.ok ? Date.now() + 3000 : 0;
      say(r.ok ? '' : r.message || '');
      poller.now();
    });
    row.appendChild(b);
  }
  return row;
}

// The clock runs on between reads while the video plays.
setInterval(() => {
  if (!videoAt || !home || !home.video) return;
  const c = videoEl.querySelector('.video-clock');
  if (!c) return;
  const at = videoAt.position + (performance.now() - videoAt.at) / 1000;
  c.textContent = clock(home.video.duration ? Math.min(at, home.video.duration) : at) + (home.video.duration ? ' / ' + clock(home.video.duration) : '');
}, 1000);

function meter(label, value) {
  const row = el('div', 'meter');
  row.appendChild(el('span', 'label', label));
  const bar = el('div', 'bar');
  const fill = el('i');
  fill.style.width = Math.max(0, Math.min(100, value)) + '%';
  bar.appendChild(fill);
  row.appendChild(bar);
  row.appendChild(el('span', 'value', value + '%'));
  return row;
}

function renderPc() {
  const p = home.pc;
  pcEl.classList.toggle('hidden', !p);
  if (!p) return;
  pcEl.replaceChildren();
  pcEl.appendChild(el('h2', null, words.thePc));
  for (const [label, value] of [['CPU', p.cpu], ['RAM', p.ram], ['GPU', p.gpu], ['VRAM', p.vram]]) {
    if (value !== undefined && value !== null) pcEl.appendChild(meter(label, value));
  }
  if (p.down || p.up) pcEl.appendChild(el('div', 'net', '↓ ' + (p.down || '–') + ' ' + words.down + ' · ↑ ' + (p.up || '–') + ' ' + words.up));
}

function renderModel() {
  const m = home.model;
  modelEl.replaceChildren();
  modelEl.appendChild(el('h2', null, words.model));
  modelEl.appendChild(el('div', 'model-name', m.model || '–'));
  const facts = [m.server, m.context ? m.context.toLocaleString('en-US') + ' ' + words.window : null, m.loading ? words.loading : m.busy ? words.busy : null].filter(x => x);
  modelEl.appendChild(el('div', 'model-meta', facts.join(' · ')));
  if (m.usage) modelEl.appendChild(el('div', 'model-usage', [m.usage.tokens, m.usage.percent, m.usage.speed].filter(x => x).join(' · ')));
}

const poller = Neon.poll(load, 1500);
if (still.matches) document.documentElement.classList.add('still');

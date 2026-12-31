// NeonSidekick's Web UI, the chat page (2026-10-14): the transcript as the app draws it, streamed over server-sent events (a snapshot on
// every (re)connect, then the changes), the page's own draft line, Stop, and the asks the app's panes put — answered here or at the PC,
// the first answer winning. Every word the asks show comes from the app; text is set with textContent, and the only HTML is a finished
// reply's, which the app renders with raw HTML escaped and the links vetted.
// Pictures (later on 2026-10-14): a picture entry carries the addresses the server built; the grid loads them lazily, three at a time, and a
// tap opens the overlay (the middle size, swipe or ‹ › for the others, Back closes it). The page reloads itself when the app serves other
// files than the ones it runs (an upgrade), once per tag.
// Later on 2026-10-15: the tabs on (this page leaves when Chat is turned off), a ✕ that clears the draft with an Undo, the floating buttons
// (expand or collapse every fold, to the top, to the bottom) and the PC's picture strip in a drawer from a 🎞️ button; the history entries
// say what each holds, so Back, Esc and a late pop close the right thing.
'use strict';

const logEl = document.getElementById('log');
const draft = document.getElementById('draft');
const sendBtn = document.getElementById('send');
const stopBtn = document.getElementById('stop');
const asksEl = document.getElementById('asks');
const waitingEl = document.getElementById('waiting');
const queuedEl = document.getElementById('queued');
const heldEl = document.getElementById('queue-held');
const resumeBtn = document.getElementById('queue-resume');
const completeEl = document.getElementById('complete');
const profileEl = document.getElementById('profile');
const modelEl = document.getElementById('model');
const modelButton = document.getElementById('model-button');
const levelButton = document.getElementById('level');
const folderEl = document.getElementById('folder');
const sessionNameEl = document.getElementById('session-name');

const overlayEl = document.getElementById('overlay');
const overlayImg = document.getElementById('overlay-img');
const overlayName = document.getElementById('overlay-name');
const overlayOpen = document.getElementById('overlay-open');
const overlayPrev = document.getElementById('overlay-prev');
const overlayNext = document.getElementById('overlay-next');
const overlayClose = document.getElementById('overlay-close');
const overlayLive = document.getElementById('overlay-live');
const overlayDelete = document.getElementById('overlay-delete');
const overlayNote = document.getElementById('overlay-note');

const desktop = window.matchMedia('(pointer: fine)').matches;
const entries = new Map();   // seq → { el, body, kind, text, pictures }
let words = {
  pictureGone: 'is no longer there.', pictureTooLarge: 'is too large to show here.', openOriginal: 'Open original',
  sendAsMessage: 'Send as a message', useLine: 'Use', draftFilled: 'Put on the draft.', undo: 'Undo', working: 'working', close: 'Close',
  noReply: '(no reply)', thinkingLive: '💭 thinking…', gone: '(no longer available)',
  clearDraft: 'Clear the draft', draftCleared: 'Draft cleared.', expandAll: 'Expand all', collapseAll: 'Collapse all', toTop: 'To the top',
  toBottom: 'To the bottom', stripButton: 'Pictures', stripOne: '1 picture', stripMany: '{0} pictures', closeStrip: 'Close the pictures',
  live: 'live', liveLabel: 'following new pictures',
};
// Expand all (later on 2026-10-15, the PC's Ctrl+O on the page alone): a mode while on, kept for the tab, so folds that arrive start open.
let expandAll = false;
try { expandAll = sessionStorage.getItem('neon.expandAll') === '1'; } catch { /* private mode */ }
let state = null;
let asks = [];
let source = null;
// The ids of the messages whose post hasn't been answered yes, by text and attachments (2026-12-26, the last-10 review's #66: one shared id let
// another send in between take the retry's, and the message went twice). A retry within PendingMs is the same message; later, the same words are new.
const pendingIds = new Map();   // key → { id, at }
const PendingMs = 5 * 60000;
const MaxPending = 8;
let profileSeen = null;   // the profile the last state named
let undoNode = null;      // the Undo standing on the message line: it holds the draft before
let privateEnds = 0;   // the private stretches seen to end: a send that waited over one doesn't go out after it
let lastAsks = new Set();   // the ids of the questions drawn last
let asksCame = 0;           // how many times a new one came
// The page's id (2026-11-13, the webui-voice plan): kept for the tab under its own key, on the stream's URL with this run's id, so the app's
// voice events reach this page alone. A duplicated tab is handed a fresh one in its first snapshot.
const ChatPageKey = 'neon.chat.page';
let chatPage = null;
try { chatPage = sessionStorage.getItem(ChatPageKey); } catch { /* private mode: a fresh id for this page's life */ }
if (!chatPage || !Neon.idShape.test(chatPage)) {
  chatPage = Neon.id();
  try { sessionStorage.setItem(ChatPageKey, chatPage); } catch { /* private mode */ }
}
let chatLoad = Neon.id();

// The shared helpers (common.js, 2026-10-15): the element maker, the post, the sentence under the composer with its buttons.
const { el, post } = Neon;
const say = text => Neon.say(text);
// The 🗂️ sheet (2026-11-16, manage.js, loaded after this script; the prompts, history, memory and queue tabs too since 2026-12-26): reached
// through its hooks alone, at call time.
const manage = () => window.NeonManage || null;
const manageOpen = () => !!(manage() && manage().isOpen());   // open or still reading (the review's #132)
const manageShown = () => !!(manage() && (manage().isShown ? manage().isShown() : manage().isOpen()));   // on the screen, with its history entry
const sayWith = Neon.say;

// At the page's end, or near it. The footer stands in the page's flow, so one that has just grown (a question, a waiting line, a chip) pushes the end
// away with no scroll: judged as before it grew, until measure() has followed it (2026-12-28, the last-10 review's #4: a question covered the reply's last lines).
let footSeen = 0;

function nearBottom() {
  const gap = document.body.scrollHeight - window.innerHeight - window.scrollY;
  return gap < 2 || gap - (footSeen ? footerEl.offsetHeight - footSeen : 0) <= 80;
}

function keepBottom(was) {
  if (was) window.scrollTo(0, document.body.scrollHeight);
}

function newId() {
  return Date.now().toString(36) + Math.random().toString(36).slice(2, 10);
}

// ── The transcript ────────────────────────────────────────────────────

// What the terminal shows besides (2026-10-15): the thinking (streamed, then folded under its summary), an edit's diff, the tool runs folded
// under their summary past Tool collapse count, a /cmd run's output, and "(no reply)". A fold the page makes on its own keeps the reading place.

// A botchat speaker's color class (2026-11-12): ' c0' to ' c5' for a whole slot 0–5 (TranscriptFeed's speaker), else nothing.
function speakerClass(entry) {
  const slot = entry.speaker;
  return entry.kind === 'speaker' && Number.isInteger(slot) && slot >= 0 && slot <= 5 ? ' c' + slot : '';
}

function renderEntry(entry) {
  let node;
  const record = { kind: entry.kind, text: entry.text, body: null, el: null };
  switch (entry.kind) {
    case 'separator':
      node = el('hr', 'entry separator');
      break;
    case 'assistant': {
      node = el('div', 'entry assistant');
      // A stretch after a break, once the reply had spoken, reads on with no glyph, as the PC's flush-left text does.
      node.appendChild(el('span', 'glyph' + (entry.continues ? ' none' : ''), entry.glyph || '●'));
      const body = el('div', 'body');
      if (entry.noReply) {
        body.classList.add('noreply');
        body.textContent = words.noReply || '(no reply)';
      } else if (entry.html) {
        body.innerHTML = entry.html;
      } else {
        body.classList.add('streaming');
        body.textContent = entry.text;
      }
      node.appendChild(body);
      record.body = body;
      break;
    }
    case 'sources': {
      // The 📚 line under a reply (2026-11-15, the web-tools plan's §2): its links rendered on the server, as a reply's are, and sent with
      // it (2026-11-16); the plain text only if a render ever failed.
      node = el('div', 'entry sources');
      const body = el('div', 'body');
      if (entry.html) {
        body.innerHTML = entry.html;
      } else {
        body.textContent = entry.text;
      }
      node.appendChild(body);
      record.body = body;
      break;
    }
    case 'thinking':
      node = el('div', 'entry thinking');
      if (entry.ended || entry.summary) {
        node.appendChild(foldedThinking({ ...entry }, record));
      } else {
        node.appendChild(el('div', 'think-head', words.thinkingLive || '💭 thinking…'));
        record.body = el('div', 'think-body', entry.text);
        node.appendChild(record.body);
      }
      break;
    case 'output':
      node = el('pre', 'entry output' + (entry.failed ? ' failed' : ''), entry.text);
      record.body = node;
      break;
    case 'run': {
      node = el('div', 'entry run' + (entry.failed ? ' failed' : ''));
      const head = el('button', 'run-head hidden');
      head.type = 'button';
      const body = el('div', 'run-body');
      node.appendChild(head);
      node.appendChild(body);
      record.run = { head, body, keep: entry.keep || 0, units: [], ended: !!entry.ended, expanded: expandAll, text: entry.text };
      head.addEventListener('click', () => { record.run.expanded = !record.run.expanded; applyRun(record.run); floatSoon(); });
      applyRun(record.run);
      break;
    }
    case 'user': {
      node = el('div', 'entry user');
      node.appendChild(el('span', 'glyph', (state && state.userAvatar) || '›'));
      node.appendChild(document.createTextNode(entry.text));
      break;
    }
    case 'picture':
      if (entry.pictures && entry.pictures.length) {
        // The welcome splash (2026-10-18, the user's ask): first on the page, centered and filling it as on the PC (fitSplash), until the
        // first sent line takes it out; a lone picture at its middle size (the tiled splash, thumbnails, went on 2026-10-20; the robot has no entry).
        node = el('div', 'entry pictures' + (entry.splash ? ' splash' : ''));
        const lone = !!entry.splash && entry.pictures.length === 1;
        const grid = el('div', 'grid' + (lone ? ' lone' : ''));
        entry.pictures.forEach(p => grid.appendChild(pictureTile(p, lone ? p.mid : p.thumb)));
        node.appendChild(grid);
        record.pictures = entry.pictures;
      } else {
        node = el('div', 'entry picture', '🖼️ ' + entry.text);
      }
      break;
    default:
      // A notice's tone (2026-10-21): one of the server's fixed words (TranscriptFeed.ToneWord), its tone- class in app.css.
      // A botchat speaker's palette slot (2026-11-12): its c0–c5 class in app.css, any other value none.
      node = el('div', 'entry ' + entry.kind + (entry.failed ? ' failed' : '') + (entry.tone ? ' tone-' + entry.tone : '') + speakerClass(entry), entry.text);
      if (entry.diff) {
        const block = diffBlock(entry.diff);
        node.appendChild(block);
        // A long folded diff a reconnect left out (2026-10-15): its rows read when it is opened.
        const fold = block.querySelector('details');
        if (entry.deferred && fold) whenOpened(fold, entry.seq, whole => { if (whole.diff) block.replaceWith(diffBlock(whole.diff, true)); });
      }
  }
  record.el = node;
  entries.set(entry.seq, record);
  const run = entry.run !== undefined && entry.run !== null ? entries.get(entry.run) : null;
  if (run && run.run) {
    // A tool line joins its run: a unit of its own, or the last one when it completes the call before it.
    const units = run.run.units;
    let unit = entry.joins && units.length ? units[units.length - 1] : null;
    if (!unit) {
      unit = el('div', 'unit');
      units.push(unit);
      run.run.body.appendChild(unit);
    }
    unit.appendChild(node);
    applyRun(run.run);
  } else {
    logEl.appendChild(node);   // no run, or its head was trimmed away: on its own
  }
}

// A run's head shows once it holds more than keep units. While it runs only the last keep show; once over, a long one folds to its head.
function applyRun(run) {
  const n = run.units.length;
  const long = run.keep > 0 && n > run.keep;
  run.head.classList.toggle('hidden', !long);
  run.head.textContent = (run.expanded ? '▾ ' : '▸ ') + run.text;
  run.head.setAttribute('aria-expanded', run.expanded ? 'true' : 'false');
  run.units.forEach((unit, i) => {
    const hidden = long && !run.expanded && (run.ended || i < n - run.keep);
    unit.classList.toggle('hidden', hidden);
  });
}

function foldedThinking(entry, record) {
  const box = el('details', 'think-fold');
  box.appendChild(el('summary', null, entry.summary || ''));
  const text = el('div', 'think-body');
  text.textContent = entry.text;
  box.appendChild(text);
  record.body = null;
  record.fold = box;
  // A reconnect's snapshot sent the summary alone (2026-10-15): the text read when it is opened, or a line saying it went.
  if (entry.deferred) whenOpened(box, entry.seq, whole => { text.textContent = whole.text; });
  box.open = expandAll;
  return box;
}

// Reads a deferred entry the first time its fold opens; one the transcript let go says so. Two reads at a time, the nearest the view first
// (later on 2026-10-15: expand-all after a reconnect would start dozens at once and a send would queue behind them); a fold closed again
// before its turn leaves the queue and is read when it opens again.
const entryQueue = [];
let entryReads = 0;
const MaxEntryReads = 2;

function whenOpened(details, seq, fill) {
  let asked = false;
  details.addEventListener('toggle', () => {
    if (!details.open || asked) return;
    asked = true;
    const failed = details.querySelector('.read-failed');
    if (failed) failed.remove();
    entryQueue.push({ details, seq, fill, again: () => { asked = false; } });
    pumpEntries();
  });
}

function distanceFromView(node) {
  const r = node.getBoundingClientRect();
  return r.bottom < 0 ? -r.bottom : r.top > window.innerHeight ? r.top - window.innerHeight : 0;
}

function pumpEntries() {
  while (entryReads < MaxEntryReads && entryQueue.length) {
    entryQueue.sort((a, b) => distanceFromView(a.details) - distanceFromView(b.details));
    const job = entryQueue.shift();
    if (!job.details.isConnected) continue;
    if (!job.details.open) { job.again(); continue; }
    entryReads++;
    Neon.get('/api/entry/' + job.seq, false).then(r => {
      if (!job.details.isConnected) return;   // a snapshot drew it again meanwhile
      // Read late, it grows the page under the reader (2026-12-28, the last-10 review's #62). One just opened by hand at the end of the page stays where it was opened.
      // By hand it grows under the line tapped, though the entry's own top may be behind the header by then.
      const byHand = !expandAll && !job.details.reopened;
      const fill = change => keepPlace(job.details.closest('.entry') || job.details, change, byHand, byHand ? job.details : null);
      if (r.ok && r.json) { fill(() => job.fill(r.json)); return; }
      if (r.status === 404) { fill(() => job.details.appendChild(el('div', 'gone', words.gone || '(no longer available)'))); return; }
      // Not read, which isn't gone (2026-12-26, the last-10 review's #51): said, and asked again when the fold is opened again.
      fill(() => job.details.appendChild(el('div', 'gone read-failed', words.manageReadFailed || "Couldn't read this from the PC.")));
      job.again();
    }).finally(() => {
      entryReads--;
      pumpEntries();
    });
  }
}

// An edit's diff as the PC draws it: the head, the rows (a gap between two hunks), the cut's last line, folded past Diff collapse count.
function diffBlock(d, open) {
  const box = el('div', 'diff');
  box.appendChild(el('div', 'diff-head', '└ ' + d.head));
  const rows = el('div', 'diff-rows');
  const width = Math.max(1, ...(d.rows || []).filter(r => r).map(r => String(r.number).length));
  for (const r of d.rows || []) {
    if (!r) { rows.appendChild(el('div', 'diff-gap', '⋮'.padStart(width))); continue; }
    const row = el('div', 'diff-row' + (r.sign === '+' ? ' add' : r.sign === '-' ? ' del' : ''));
    row.appendChild(el('span', 'num', String(r.number).padStart(width)));
    row.appendChild(el('span', 'sign', r.sign));
    row.appendChild(el('span', 'code', r.text));
    rows.appendChild(row);
  }
  if (d.more) rows.appendChild(el('div', 'diff-more', d.more));
  if (d.fold > 0) {
    const fold = el('details', 'diff-fold');
    fold.open = !!open || expandAll;
    fold.appendChild(el('summary', null, d.foldSummary));
    fold.appendChild(rows);
    box.appendChild(fold);
  } else {
    box.appendChild(rows);
  }
  return box;
}

// A change the page makes on its own (a run or a thinking block folding) keeps the reading place: near the bottom it stays at the bottom, and
// a change above the view moves the view by as much (Safari has no scroll anchoring of its own). Above the view is above the pinned header's
// lower edge (2026-12-23), as topEntry measures it.
function keepPlace(node, change, byHand, from) {
  const was = !byHand && nearBottom();
  const top = (from || node).getBoundingClientRect().top;
  const height = node.offsetHeight;
  // Chromium keeps the place by itself where Safari doesn't: with both, the page moved twice (2026-12-28).
  const root = document.documentElement;
  root.style.overflowAnchor = 'none';
  change();
  if (was) keepBottom(true);
  else if (top < headerEl.offsetHeight) window.scrollBy(0, node.offsetHeight - height);
  requestAnimationFrame(() => requestAnimationFrame(() => { root.style.overflowAnchor = ''; }));
}

function append(entry) {
  if (entries.has(entry.seq)) return;
  const was = nearBottom();
  renderEntry(entry);
  fitSplash();
  keepBottom(was);
  floatSoon();
  if (shown && !shown.fromStrip && entry.pictures && entry.pictures.length) refreshOverlay();
}

function delta(d) {
  const record = entries.get(d.seq);
  if (!record || !record.body) { reconnect(); return; }
  if (d.at === record.text.length) {
    record.text += d.text;
    const was = nearBottom();
    record.body.textContent = record.text;
    if (record.kind === 'thinking') record.body.scrollTop = record.body.scrollHeight;   // the box follows the stream
    keepBottom(was);
    floatSoon();
  } else if (d.at + d.text.length > record.text.length) {
    reconnect();   // a gap: start again from a snapshot
  }
}

function end(e) {
  const record = entries.get(e.seq);
  if (!record) return;
  floatSoon();
  if (record.run) {
    record.run.ended = true;
    keepPlace(record.el, () => applyRun(record.run));
    return;
  }
  if (record.kind === 'thinking') {
    keepPlace(record.el, () => record.el.replaceChildren(foldedThinking({ text: record.text, summary: e.summary }, record)));
    return;
  }
  if (record.kind !== 'assistant' || !record.body) return;
  const was = nearBottom();
  record.body.classList.remove('streaming');
  record.body.innerHTML = e.html;
  keepBottom(was);
}

// A run's summary rewritten: a call counted, a result failed.
function replaceRun(r) {
  const record = entries.get(r.seq);
  if (!record || !record.run) return;
  record.run.text = r.text;
  record.el.classList.toggle('failed', !!r.failed);
  applyRun(record.run);
}

function reset(snapshot) {
  entries.clear();
  logEl.replaceChildren();
  loadQueue.length = 0;
  loadingPictures = 0;   // the tiles gone with it hold no slot, whether or not their loads ever end
  loadRun++;
  entryQueue.length = 0;
  // A favorite is no picture of the conversation's (#94), and a snapshot's are drawn again (keepOverlay).
  if (!snapshot && shown && !shown.fromStrip && !shown.fromSheet) closeOverlay();
  if (manage()) manage().reset();   // an open 🗂️ tab is the new conversation's
  floatSoon();
}

// ── What a reconnect's snapshot keeps (2026-12-28, the last-10 review's #61: every phone unlocked closed the picture and folded what was open) ──
// The folds opened or closed by hand, by their line: the same number, kind and text, as the reading place is found again (backToPlace).
function foldOf(record) {
  return record.fold || (record.el && record.el.querySelector('details.diff-fold'));
}

function handFolds() {
  const kept = [];
  for (const [seq, record] of entries) {
    const fold = foldOf(record);
    const open = record.run ? record.run.expanded : fold ? fold.open : expandAll;
    if (open !== expandAll) kept.push({ seq, kind: record.kind, text: placeText(record), open });
  }
  return kept;
}

function refold(kept) {
  for (const k of kept) {
    const record = sameLine(k);
    if (!record) continue;
    const fold = foldOf(record);
    if (record.run) {
      record.run.expanded = k.open;
      applyRun(record.run);
    } else if (fold) {
      fold.reopened = true;
      fold.open = k.open;   // one the snapshot sent short is read again, as a tap would
    }
  }
}

// The full-screen picture over the pictures drawn again: it stays, or a live view goes on to the newest; one that is gone closes, showing no neighbor.
function keepOverlay() {
  if (!shown || shown.fromStrip || shown.fromSheet) return;
  const p = shown.list[shown.at];
  if (transcriptPictures().some(x => x.id === p.id && x.key === p.key && x.name === p.name)) refreshOverlay(); else closeOverlay();
}

function removeEntry(seq) {
  const record = entries.get(seq);
  if (!record) return;
  record.el.remove();
  entries.delete(seq);
  fitSplash();
  floatSoon();
  if (shown && !shown.fromStrip && record.pictures && record.pictures.length) refreshOverlay();
}

// ── Pictures ──────────────────────────────────────────────────────────

const loadQueue = [];
let loadingPictures = 0;
let loadRun = 0;   // a reset's tiles are another run's: a late event of the one before frees no slot of this one
const MaxLoads = 3;   // Send and Stop keep a connection of the browser's six

const seen = 'IntersectionObserver' in window
  ? new IntersectionObserver(items => {
    for (const item of items) {
      if (!item.isIntersecting) continue;
      seen.unobserve(item.target);
      loadQueue.push(item.target);
    }
    pump();
  }, { rootMargin: '600px 0px' })
  : null;

function pump() {
  while (loadingPictures < MaxLoads && loadQueue.length) {
    const img = loadQueue.shift();
    if (!img.isConnected || img.src) continue;
    loadingPictures++;
    const run = loadRun;
    let done = false;
    const finish = failed => {
      if (done) return;
      done = true;
      if (run === loadRun) loadingPictures--;
      if (failed) pictureFailed(img);
      pump();
    };
    img.addEventListener('load', () => finish(false), { once: true });
    img.addEventListener('error', () => finish(true), { once: true });
    // Loaded now, wherever it is by then (2026-12-26, the last-10 review's #91): a lazy one scrolled far away fires neither event and kept its slot.
    img.loading = 'eager';
    img.src = img.dataset.src;
  }
}

function pictureTile(p, src) {
  const tile = el('button', 'tile');
  tile.type = 'button';
  tile.title = p.name;
  if (p.key) tile.dataset.key = p.key;   // the 🗑️ finds a file's tiles by it
  if (p.tooLarge) {
    tile.classList.add('fallback');
    tile.textContent = p.name + ' ' + words.pictureTooLarge;
    tile.addEventListener('click', () => window.open(p.full, '_blank', 'noopener'));
    return tile;
  }
  const img = el('img');
  img.alt = p.name;
  img.loading = 'lazy';
  img.decoding = 'async';
  if (p.width > 0 && p.height > 0) {
    // The room kept before it loads, so the scroll stays at the bottom.
    img.width = p.width;
    img.height = p.height;
  }
  img.dataset.src = src || p.thumb;
  img.dataset.full = p.full;
  tile.appendChild(img);
  if (src && src !== p.thumb) img.addEventListener('load', fitSplash, { once: true });   // the splash's picture, fitted once its size is known
  tile.addEventListener('click', () => openOverlay(p.id));
  if (seen) seen.observe(img); else { loadQueue.push(img); pump(); }
  return tile;
}

// A picture that did not load: once more as its original (later on 2026-10-15: a Mac's server makes no thumbnails, and every browser draws
// ComfyUI's PNGs), then its name.
function pictureFailed(img) {
  const tile = img.closest('.tile, .strip-tile');
  if (!tile) return;
  if (img.dataset.full && !img.dataset.triedFull) {
    img.dataset.triedFull = '1';
    img.classList.add('original');
    img.addEventListener('error', () => pictureFailed(img), { once: true });
    img.src = img.dataset.full;
    return;
  }
  tile.classList.add('fallback');
  tile.replaceChildren(document.createTextNode(img.alt + (tile.classList.contains('tile') ? ' ' + words.pictureGone : '')));
}

// ── The overlay ───────────────────────────────────────────────────────

let shown = null;   // { list, at, fromStrip, fromSheet }

// ── The PC's point (later on 2026-10-15, the user's ask) ──
// The page's selection follows the PC's as the PC's follows the page's: a point (a click or an arrow on the PC's strip, its viewer's keys, a pick
// in its thumbnail browser, the viewer opened on a picture) moves an open full view to the picture with that file's key, as a step would; a view
// on the newest moved to an older one holds there, and a point at the newest makes it live again (isLive reads the slot). A pick still pending
// from a swipe is dropped, so the page never sends the PC back. A closed view, or a file the view doesn't hold, moves nothing. The sequence
// only rises within one start of the app: a fresh page takes the snapshot's without moving; a reconnect follows one newer than it had, and takes an
// older one as a fresh page does.
let lastPointSeq = null;

function applyPoint(p) {
  if (!p || (lastPointSeq !== null && p.seq <= lastPointSeq)) return;
  lastPointSeq = p.seq;
  if (!shown) return;
  const at = shown.list.findIndex(x => x.key === p.key);
  if (at < 0) return;
  clearTimeout(selectTimer);
  if (at === shown.at) return;
  shown.at = at;
  showPicture();
}

function allPictures() {
  const list = [];
  for (const record of entries.values()) for (const p of record.pictures || []) list.push(p);
  return list;
}

// The transcript's pictures newest first (later on 2026-10-15, the user's report: the view opened from the transcript ran oldest first, so its
// live picture sat at the far right while the strip's and the PC's viewer keep it at the far left): ‹ newer, › older, live always the first.
function transcriptPictures() {
  return allPictures().filter(p => !p.tooLarge && !(p.key && goneKeys.has(p.key))).reverse();
}

// The strip's pictures the overlay can show: none over the decode, none the page deleted.
function stripPictures() {
  return strip ? strip.pictures.filter(p => !p.tooLarge && !(p.key && goneKeys.has(p.key))) : [];
}

function openOverlay(id) {
  openOverlayOn(transcriptPictures(), id, false);
}

// The overlay over a list of pictures: the transcript's, the strip's (fromStrip: each step moves the PC's viewer too) or the Favorites sheet's
// (fromSheet: never live). Its history entry says which panel is open under it, so a Back lands on that one and a late pop closes nothing else.
let overlayBack = null;   // gives the keyboard back to what opened it (Neon.opener)

function openOverlayOn(list, id, fromStrip, fromSheet) {
  const at = list.findIndex(p => p.id === id);
  if (at < 0) return;
  const wasOpen = shown !== null;
  if (!wasOpen) overlayBack = Neon.opener();
  shown = { list, at, fromStrip, fromSheet: !!fromSheet };
  showPicture();
  overlayEl.classList.remove('hidden');
  if (!wasOpen) history.pushState({ overlay: true, drawer: drawerOpen, manage: manageShown(), favorites: favoritesOpen(), usage: usageOpen() }, '');
  floatSoon();
}

function showPicture() {
  const p = shown.list[shown.at];
  if (armed && armed.id !== p.id) disarmDelete();   // a step, a swipe, a live swap, the PC's point: never a second tap on another picture
  overlayImg.alt = p.name;
  delete overlayImg.dataset.tried;
  overlayReady(false);
  overlayImg.src = p.mid;
  overlayName.textContent = p.name;
  overlayOpen.textContent = words.openOriginal;
  overlayOpen.href = p.full;
  paintOverlayBar();
}

// Whether the picture named is the one seen (2026-12-28, the last-10 review's #60: until the next one had loaded the one before stood under its name, and 🗑️ or ☆ took the
// one not seen). What acts on a picture waits for it.
let pictureReady = false;

function overlayReady(on) {
  pictureReady = on;
  overlayEl.classList.toggle('loading', !on);
}

// The arrows and the live tag, for the picture shown now (a refresh that kept its picture repaints this alone).
function paintOverlayBar() {
  // At an end the arrow there goes off, and the keyboard on it to the other one (2026-12-28, the last-10 review's #67).
  const first = shown.at === 0;
  const last = shown.at === shown.list.length - 1;
  if (!first) overlayPrev.disabled = false;
  if (!last) overlayNext.disabled = false;
  Neon.turnOff(overlayPrev, first, last ? null : overlayNext, overlayClose);
  Neon.turnOff(overlayNext, last, overlayPrev, overlayClose);
  overlayLive.textContent = words.live || 'live';
  overlayLive.classList.toggle('hidden', !isLive());
  paintDelete();
  paintFavorite();
}

// ── The 🗑️ (later on 2026-10-15, the user's ask) ──
// The PC viewer's double-Del, on a phone: a picture with a file of its own shows 🗑️; the first tap arms it (red, its label says so) for 3 s, the
// second on the same picture deletes it as File › Delete to Recycle bin says. A step, a swipe, a live swap, the PC's point or the overlay closing
// disarms it. Deleted, the view moves to the next older picture (the newer when it was the oldest) or closes; every tile of that file shows its
// fallback, and the page keeps the file's key so no refresh puts it back (a snapshot starts the page over). Delete does it twice on a desktop.
const goneKeys = new Set();
let armed = null;   // { id, timer }
let noteTimer = null;

function paintDelete() {
  const p = shown && shown.list[shown.at];
  overlayDelete.classList.toggle('hidden', !(p && p.deletable));
  const on = !!(armed && p && armed.id === p.id);
  overlayDelete.classList.toggle('armed', on);
  const label = on ? (words.deleteArmed || 'Tap again to delete') : (words.deletePicture || 'Delete');
  overlayDelete.setAttribute('aria-label', label);
  overlayDelete.title = label;
}

function disarmDelete() {
  if (!armed) return;
  clearTimeout(armed.timer);
  armed = null;
  if (shown) paintDelete();
}

function overlayNoteSay(text) {
  clearTimeout(noteTimer);
  overlayNote.textContent = text || '';
  overlayNote.classList.toggle('hidden', !text);
  if (text) noteTimer = setTimeout(() => overlayNote.classList.add('hidden'), 3000);
}

async function pressDelete() {
  if (!shown || !pictureReady) return;
  const p = shown.list[shown.at];
  if (!p || !p.deletable) return;
  if (shownKey(p) && favoriteKeys.has(shownKey(p))) { overlayNoteSay(words.pictureIsFavorite || '★ a favorite: unmark it first.'); return; }
  if (!armed || armed.id !== p.id) {
    disarmDelete();
    armed = { id: p.id, timer: setTimeout(disarmDelete, 3000) };
    paintDelete();
    return;
  }
  disarmDelete();
  const r = await post('/api/picture/delete', { id: p.id });
  overlayNoteSay(r.message);
  if (!r.ok) return;
  if (p.key) {
    goneKeys.add(p.key);
    for (const tile of document.querySelectorAll('.tile[data-key="' + p.key + '"]')) {
      tile.classList.add('fallback');
      tile.replaceChildren(document.createTextNode(p.name + ' ' + words.pictureGone));
    }
  }
  if (!shown) return;
  // The picture on the screen by now, which a step may have moved past the deleted one (2026-12-26, the last-10 review's #37), stays there.
  const kept = x => x.id !== p.id && !(p.key && x.key === p.key);
  const now = shown.list[shown.at];
  const list = shown.list.filter(kept);
  if (!list.length) { closeOverlay(); return; }
  shown.at = Math.min(shown.list.slice(0, shown.at).filter(kept).length, list.length - 1);
  shown.list = list;
  if (list[shown.at].id === now.id) paintOverlayBar(); else showPicture();
}

Neon.pressOnce(overlayDelete);
overlayDelete.addEventListener('click', ev => { ev.stopPropagation(); pressDelete(); });

// ── The picture favorites (2026-11-29, the picture favorites plan's phase 7) ──
// The marks are a set of keys the snapshot and the whole-set 'favorites' event carry (G13, X2), never a field on a picture. ☆ shows on a picture
// with a lasting file (markable, G28) and toggles; 🏷️, with categories made at the PC, drops a checklist of them (a check puts it in, which makes
// it a favorite; unchecking the last leaves it one). While ★, 🗑️ is dimmed and says to unmark first. The sheet lists the favorites by category
// (tiles lazily loaded by key, R5) and holds a set or one at random as chips for the next message (only the free places, G22).
const overlayFavorite = document.getElementById('overlay-favorite');
const overlayTags = document.getElementById('overlay-tags');
const overlayTagPanel = document.getElementById('overlay-tag-panel');
const favoritesEl = document.getElementById('favorites');
const favoritesTabs = document.getElementById('favorites-tabs');
const favoritesGrid = document.getElementById('favorites-grid');
const favoritesNote = document.getElementById('favorites-note');
const TagPanelMax = 30;

// An element with attributes and children (the page's el takes a class and text alone).
function favEl(tag, attrs, ...children) {
  const e = document.createElement(tag);
  for (const [name, value] of Object.entries(attrs || {})) {
    if (name === 'class') e.className = value; else e.setAttribute(name, value);
  }
  for (const child of children) e.append(child);
  return e;
}
let favoriteMarks = { keys: [], categories: [], tags: {} };
let favoriteKeys = new Set();
let tagPanelOpen = false;
let favoritesView = null;
let favoritesTab = '';
let favoritesNoteTimer = null;

function applyFavorites(marks) {
  favoriteMarks = marks || { keys: [], categories: [], tags: {} };
  favoriteKeys = new Set(favoriteMarks.keys || []);
  if (shown) paintFavorite();
  if (favoritesOpen()) loadFavorites();
}

function shownKey(p) { return p ? (p.favoriteKey || p.key || null) : null; }

function paintFavorite() {
  const p = shown && shown.list[shown.at];
  const markable = !!(p && (p.markable || p.favoriteKey));
  const key = shownKey(p);
  const on = !!(key && favoriteKeys.has(key));
  overlayFavorite.classList.toggle('hidden', !markable);
  overlayFavorite.textContent = on ? '★' : '☆';
  overlayFavorite.classList.toggle('on', on);
  overlayFavorite.setAttribute('aria-pressed', on ? 'true' : 'false');
  overlayTags.classList.toggle('hidden', !markable || !(favoriteMarks.categories || []).length);
  overlayDelete.classList.toggle('dim', on);
  if (!markable) closeTagPanel(); else if (tagPanelOpen) drawTagPanel();
}

function favoriteBody(p, extra) {
  const body = p.favoriteKey ? { key: p.favoriteKey } : { id: p.id };
  return Object.assign(body, extra || {});
}

async function pressFavorite() {
  const p = shown && shown.list[shown.at];
  if (!p || !pictureReady) return;
  const r = await post('/api/picture/favorite', favoriteBody(p));
  overlayNoteSay(r.message);
}

function drawTagPanel() {
  const p = shown && shown.list[shown.at];
  const key = shownKey(p);
  const mine = new Set((key && favoriteMarks.tags && favoriteMarks.tags[key]) || []);
  const names = favoriteMarks.categories || [];
  const rows = [];
  for (const name of names.slice(0, TagPanelMax)) {
    const box = favEl('input', { type: 'checkbox', 'data-focus': 'tag:' + name });
    box.checked = mine.has(name);
    box.addEventListener('change', async () => {
      if (!pictureReady) { box.checked = !box.checked; return; }
      const r = await post('/api/favorites/category', favoriteBody(p, { name, on: box.checked }));
      overlayNoteSay(r.message);
      if (!r.ok) box.checked = !box.checked;
    });
    rows.push(favEl('label', {}, box, document.createTextNode(name)));
  }
  if (names.length > TagPanelMax) rows.push(favEl('span', { class: 'tag-more' }, '+' + (names.length - TagPanelMax) + ' more at the PC: /favorites'));
  if (!names.length) rows.push(favEl('span', { class: 'tag-more' }, 'Make categories at the PC: /favorites'));
  Neon.keepFocus(overlayTagPanel, () => overlayTagPanel.replaceChildren(...rows));   // 2026-12-28, the last-10 review's #34
}

function openTagPanel() {
  tagPanelOpen = true;
  drawTagPanel();
  overlayTagPanel.classList.remove('hidden');
  overlayTags.setAttribute('aria-expanded', 'true');
}

function closeTagPanel() {
  tagPanelOpen = false;
  overlayTagPanel.classList.add('hidden');
  overlayTags.setAttribute('aria-expanded', 'false');
}

overlayFavorite.addEventListener('click', ev => { ev.stopPropagation(); pressFavorite(); });
overlayTags.addEventListener('click', ev => { ev.stopPropagation(); if (tagPanelOpen) closeTagPanel(); else if (pictureReady) openTagPanel(); });
overlayTagPanel.addEventListener('click', ev => ev.stopPropagation());

function favoritesSay(text) {
  clearTimeout(favoritesNoteTimer);
  favoritesNote.textContent = text || '';
  favoritesNote.classList.toggle('hidden', !text);
  if (text) favoritesNoteTimer = setTimeout(() => favoritesNote.classList.add('hidden'), 4000);
}

// A read that failed keeps the rows it had and says so (2026-12-26, the last-10 review's #30: it read as "No favorites yet").
const favoriteReads = Neon.newest();

async function loadFavorites() {
  const r = await Neon.get('/api/favorites', false, favoriteReads.start());
  if (r.stale) return;   // a later read has it: this older answer would put a cleared list back (2026-12-28, the last-10 review's #26)
  if (r.ok && r.json) favoritesView = r.json;
  else if (favoritesView) favoritesSay(words.manageReadFailed);
  drawFavorites();
}

function favoritesSet() {
  if (!favoritesView) return [];
  return favoritesTab ? favoritesView.items.filter(i => (i.categories || []).includes(favoritesTab)) : favoritesView.items;
}

// The focused category or picture keeps the keyboard over the redraw (#88).
function drawFavorites() {
  Neon.keepFocus(favoritesEl, paintFavorites, () => favoritesTabs.querySelector('.on'));
  nameClear();
}

// 🗑️ clear says which it clears, with the category open now (2026-12-28, the last-10 review's #36: written once at load, it read "Clear all favorites" over one category).
function nameClear() {
  if (!favoritesClear.classList.contains('armed')) favoritesClear.setAttribute('aria-label', favoritesTab ? 'Clear ' + favoritesTab : 'Clear all favorites');
}

function paintFavorites() {
  if (!favoritesView) {
    favoritesTabs.replaceChildren();
    favoritesGrid.replaceChildren(favEl('div', { class: 'favorites-note' }, words.manageReadFailed || "Couldn't read this from the PC."));
    return;
  }
  if (favoritesTab && !favoritesView.categories.some(c => c.name === favoritesTab)) {
    favoritesTab = '';
    Neon.disarm();   // an armed 🗑️ was the gone category's (#86)
  }
  const tabs = [{ name: '', label: 'All (' + favoritesView.items.length + ')' }]
    .concat(favoritesView.categories.map(c => ({ name: c.name, label: c.name + ' (' + c.count + ')' })));
  favoritesTabs.replaceChildren(...tabs.map(t => {
    const b = favEl('button', { type: 'button', class: 'sheet-tab favorites-tab' + (t.name === favoritesTab ? ' on' : ''), role: 'tab', 'data-focus': 'tab:' + t.name }, t.label);
    b.addEventListener('click', () => { Neon.disarm(); favoritesTab = t.name; drawFavorites(); });
    return b;
  }));
  const set = favoritesSet();
  if (!set.length) {
    favoritesGrid.replaceChildren(favEl('div', { class: 'favorites-note' }, favoritesView.items.length ? '(nothing in this category yet)' : 'No favorites yet: ☆ on a picture marks one.'));
    return;
  }
  favoritesGrid.replaceChildren(...set.map((item, i) => {
    const tile = favEl('button', { type: 'button', class: 'favorites-tile' + (item.missing ? ' missing' : ''), title: item.note ? item.name + ': ' + item.note : item.name, 'data-focus': 'picture:' + item.key });
    if (item.missing) tile.textContent = item.name + ' ' + words.pictureGone;
    else {
      const img = favEl('img', { alt: item.name, loading: 'lazy' });
      img.src = item.thumb;
      tile.appendChild(img);
    }
    tile.addEventListener('click', () => openFavoriteOverlay(i));
    return tile;
  }));
}

// The overlay over the sheet's set: its own list, which no transcript refresh replaces (fromSheet).
function openFavoriteOverlay(at) {
  const list = favoritesSet().filter(i => !i.missing).map((i, n) => ({ id: -1 - n, name: i.name, mid: i.mid, full: i.full, key: i.key, favoriteKey: i.key, markable: true }));
  const pick = favoritesSet()[at];
  const id = list.findIndex(p => p.key === pick.key);
  if (id < 0) return;
  openOverlayOn(list, list[id].id, false, true);
}

async function attachFavorites(random) {
  const r = await post('/api/favorites/attach', { page: chatPage, category: favoritesTab || null, random: !!random });
  favoritesSay(r.message);
}

function favoritesOpen() { return !favoritesEl.classList.contains('hidden'); }

let favoritesBack = null;

function openFavorites() {
  if (!favoritesOpen()) {
    favoritesBack = Neon.opener();
    openPanel('favorites');
    favoritesEl.classList.remove('hidden');
    favoritesSay('');
    floatSoon();
  }
  loadFavorites();
}

// Gone now, its history entry left to the caller.
function hideFavorites() {
  if (!favoritesOpen()) return;
  Neon.disarm();
  if (favoritesBack) favoritesBack(favoritesEl);
  favoritesEl.classList.add('hidden');
  floatSoon();
}

function closeFavorites() {
  if (!favoritesOpen()) return;
  hideFavorites();
  leavePanel('favorites');
}

// ── One footer panel at a time (2026-12-26, the last-10 review's #14, #31, #56, #95 and #99) ──
// The picture drawer, the 🗂️ sheet, the Favorites sheet and the usage card, one rule for the four: opening one sends the others away; each has one
// history entry of its own name, so Back closes it, and the one that takes another's place takes its entry too (replaceState: a back() and then a
// push would lose the new one). Favorites and the usage card had neither. An open one that Back, or a close, has passed is stepped over.
const PanelNames = ['drawer', 'manage', 'favorites', 'usage'];

function panelOpen(name) {
  switch (name) {
    case 'drawer': return drawerOpen;
    case 'manage': return manageOpen();
    case 'favorites': return favoritesOpen();
    default: return usageOpen();
  }
}

function hidePanel(name, toButton) {
  switch (name) {
    case 'drawer': hideDrawer(); break;
    case 'manage': if (manage()) manage().hide(!!toButton); break;
    case 'favorites': hideFavorites(); break;
    default: hideUsage(); break;
  }
}

// Ahead of a panel's own showing: the others away (a 🗂️ sheet still reading is called off, and had no entry), the history entry its own.
function openPanel(name) {
  const others = PanelNames.filter(n => n !== name);
  const held = !shown && others.some(n => n === 'manage' ? manageShown() : panelOpen(n));
  for (const n of others) hidePanel(n);
  if (held) history.replaceState({ [name]: true }, ''); else history.pushState({ [name]: true }, '');
}

// After a panel's own hiding, by ✕, Esc or the like: its history entry goes with it.
function leavePanel(name) {
  if (history.state && history.state[name] && !history.state.overlay) history.back();
}

document.getElementById('favorites-close').addEventListener('click', closeFavorites);
document.addEventListener('keydown', ev => {
  if (ev.key === 'Escape' && !ev.defaultPrevented && !Neon.composingKey(ev) && !shown && favoritesOpen()) { ev.preventDefault(); closeFavorites(); }
});
document.getElementById('favorites-attach').addEventListener('click', () => attachFavorites(false));
document.getElementById('favorites-random').addEventListener('click', () => attachFavorites(true));

// Clear (2026-11-29, /favorites clear): the tab's set unmarked, two taps (Neon.armTwice), the armed label naming how many. The files stay;
// the sheet redraws from the store's favorites event. The category armed is the one cleared, whatever the sheet shows by the second tap
// (2026-12-26, the last-10 review's #86: a category gone meanwhile left All in its place, and every favorite was unmarked).
const favoritesClear = document.getElementById('favorites-clear');
let favoritesArmed = null;
Neon.armTwice(favoritesClear, on => {
  if (on) favoritesArmed = favoritesTab || null;
  favoritesClear.classList.toggle('armed', on);
  const text = on ? 'Clear ' + favoritesSet().length + '?' : '🗑️ clear';
  favoritesClear.textContent = text;
  if (on) favoritesClear.setAttribute('aria-label', text); else nameClear();
}, async () => {
  const r = await post('/api/favorites/clear', { category: favoritesArmed });
  favoritesSay(r.message);
  loadFavorites();
});

// ── Live (later on 2026-10-15) ──
// As the PC's viewer: on the newest slot, the first (the far left, in the strip's order and the transcript's alike), the overlay follows new
// pictures; a step off it holds the shown picture, and a step back onto it follows again. A live swap sends the PC no pick (its viewer follows on
// its own) and drops a pick still pending from a step, which would move the PC to a picture the page no longer shows.
function isLive() {
  return !!shown && !shown.fromSheet && shown.at === 0;
}

let liveWait = 0;

function refreshOverlay(waited) {
  if (!shown || shown.fromSheet) return;   // the favorites sheet's own list (2026-11-29)
  const list = shown.fromStrip ? stripPictures() : transcriptPictures();
  if (!list.length) {
    closeOverlay();
    return;
  }
  const current = shown.list[shown.at];
  const live = isLive();
  let at;
  if (live) {
    at = 0;
    // The shown picture removed (the splash cycling: a remove, then an append): a frame's wait, so the append lands first and the one before
    // never flashes.
    if (!waited && !shown.fromStrip && list.findIndex(p => p.id === current.id) < 0) {
      if (!liveWait) {
        liveWait = requestAnimationFrame(() => {
          liveWait = 0;
          refreshOverlay(true);
        });
      }
      return;   // nothing moves until then
    }
  } else {
    at = list.findIndex(p => p.id === current.id);
    if (at < 0) at = Math.min(shown.at, list.length - 1);
  }
  shown.list = list;
  shown.at = at;
  if (list[at].id !== current.id) {
    if (live) clearTimeout(selectTimer);
    showPicture();
  } else {
    paintOverlayBar();
  }
}

function step(by) {
  if (!shown) return;
  const at = shown.at + by;
  if (at < 0 || at >= shown.list.length) return;
  shown.at = at;
  showPicture();
  if (shown.fromStrip) selectOnPc(shown.list[at].id, false);
}

// Every close goes through the history entry the open pushed, so Back, ✕, Esc and a tap end the same way.
function closeOverlay() {
  if (!shown) return;
  if (history.state && history.state.overlay) history.back(); else hideOverlay();
}

function hideOverlay() {
  disarmDelete();
  closeTagPanel();
  overlayNoteSay('');
  if (overlayBack) overlayBack(overlayEl);
  shown = null;
  overlayEl.classList.add('hidden');
  overlayImg.removeAttribute('src');
  floatSoon();
}

// The overlay's middle size is a re-encode the server can't make on a Mac: once more as the original. One that loads in neither size counts as shown,
// or its 🗑️ would stay dead.
overlayImg.addEventListener('load', () => overlayReady(true));
overlayImg.addEventListener('error', () => {
  if (!shown) return;
  if (overlayImg.dataset.tried) { overlayReady(true); return; }
  overlayImg.dataset.tried = '1';
  overlayImg.src = shown.list[shown.at].full;
});

// Back, and every close that goes through the history: the page set to what the entry says it holds (later on 2026-10-15). An entry whose
// panel went meanwhile (a new chat, a question arriving, the strip gone) is stepped over, so the next Back leaves the page as it should;
// so is a {prompts} entry, the second sheet's that a page left before 2026-12-26.
window.addEventListener('popstate', settleHistory);
function settleHistory() {
  const st = history.state || {};
  if (!st.overlay && shown) hideOverlay();
  for (const name of PanelNames) if (!st[name] && panelOpen(name)) hidePanel(name, true);
  if (!shown && (st.overlay || st.prompts || PanelNames.some(name => st[name] && !panelOpen(name)))) history.back();
}
overlayClose.addEventListener('click', closeOverlay);
overlayPrev.addEventListener('click', ev => { ev.stopPropagation(); step(-1); });
overlayNext.addEventListener('click', ev => { ev.stopPropagation(); step(1); });
overlayEl.addEventListener('click', ev => { if (ev.target === overlayEl || ev.target === overlayImg) closeOverlay(); });
overlayOpen.addEventListener('click', ev => ev.stopPropagation());
document.addEventListener('keydown', ev => {
  if (!shown || Neon.composingKey(ev)) return;
  if (ev.key === 'Escape' && tagPanelOpen) { ev.preventDefault(); closeTagPanel(); }   // the 🏷️ checklist first (2026-11-29)
  else if (ev.key === 'Escape' && armed) { ev.preventDefault(); disarmDelete(); }   // an armed 🗑️ first, then the overlay
  else if (ev.key === 'Escape') { ev.preventDefault(); closeOverlay(); }
  else if (ev.key === 'ArrowLeft') step(-1);
  else if (ev.key === 'ArrowRight') step(1);
  else if (ev.key === 'Delete') { ev.preventDefault(); if (!ev.repeat) pressDelete(); }   // held, it is one press (2026-12-28, the last-10 review's #51)
});
// A swipe is one finger over the whole picture (2026-12-28, the last-10 review's #55): zoomed in, or with a second finger down, it looks around.
let touchX = null;
const zoomedIn = () => !!window.visualViewport && window.visualViewport.scale > 1.01;
overlayEl.addEventListener('touchstart', ev => { touchX = ev.touches.length === 1 && !zoomedIn() ? ev.touches[0].clientX : null; }, { passive: true });
overlayEl.addEventListener('touchend', ev => {
  if (zoomedIn() || ev.touches.length) touchX = null;
  if (touchX === null || !ev.changedTouches.length) return;
  const dx = ev.changedTouches[0].clientX - touchX;
  touchX = null;
  if (Math.abs(dx) > 50) step(dx < 0 ? 1 : -1);
}, { passive: true });

// ── The self-reload ───────────────────────────────────────────────────

// The app serves other files than the ones this page runs (an upgrade while the phone kept the tab): reload, the draft kept, once per tag.
function staleAssets(tag) {
  return Neon.staleAssets(tag, saveDraft);
}

// ── The state ─────────────────────────────────────────────────────────

// The private stretch this page last saw (2026-11-25, the private-conversations plan), kept in sessionStorage so a page away at the end, or over an
// app restart, drops what it held as it returns. Going private from none drops nothing.
function privateSeen(id) {
  let kept = null;
  try { kept = sessionStorage.getItem('neon.private'); } catch { /* private mode */ }
  if (kept && kept !== id) {
    draft.value = '';
    say('');   // an Undo there still held its words (2026-12-26, the last-10 review's #29)
    hideList();
    privateEnds++;
    pendingIds.clear();
    for (const chip of chips.filter(c => !c.id)) removeChip(chip);   // an upload on its way was that conversation's (#34); the held ones are the app's to drop
    grow();   // one row again, its ✕ gone (2026-12-26: both stood until the next key)
    try { sessionStorage.removeItem('neon.draft'); sessionStorage.removeItem('neon.stripSeen'); } catch { /* private mode */ }
    forgetHistory();
    if (manage()) manage().dropEdits();   // a memory's half-typed edit was that conversation's too
  }

  try {
    if (id) sessionStorage.setItem('neon.private', id);
    else sessionStorage.removeItem('neon.private');
  } catch { /* private mode */ }
}

// The ↑ lines, the drafts cleared or set aside, all gone, and the app's lines read again.
function forgetHistory() {
  msgHistory.lines = [];
  msgHistory.cleared = [];
  msgHistory.newer = [];
  msgHistory.older = [];
  historyReset();
  if (manage()) manage().lines();   // an open History tab shows none of them (the last-10 review's #21)
  // Read again without the ETag (2026-11-26, the review's #53): a 304 would leave the list empty until the app's lines next change.
  Neon.get('/api/history', false).then(r => {
    if (!r.ok || !r.json) return;
    takeLines(r.json.lines || []);
    if (manage()) manage().lines();
  }).catch(() => { /* the next read fills it */ });
}

// Another profile (2026-12-28, the last-10 review's #70: ↑ and the Undo brought the one before's drafts back): as the terminal, which loads the new one's history.
function profileMoved(name) {
  const before = profileSeen;
  profileSeen = name;
  if (before === null || before === name) return;
  if (undoNode && undoNode.isConnected) say('');
  forgetHistory();
}

const QueuedShown = 3;

function applyState(s) {
  if (Neon.tabs(s.chatTab, s.homeTab, s.shoppingTab, s.youTubeTab)) return;   // Chat turned off at the PC: on to a tab that is on
  state = s;
  Neon.theme(s.theme);
  // User line style (2026-10-21): the user's lines as the transcript draws them, app.css's body[data-user-line] rules.
  document.body.dataset.userLine = s.userLine || 'bold';
  document.body.classList.toggle('avatars', !!(s.modelAvatar || s.userAvatar));   // either one widens both sides' marks (2026-12-28)
  profileEl.textContent = (s.modelAvatar ? s.modelAvatar + ' ' : '') + s.profile + (s.planMode ? ' · plan' : '');
  // A private conversation (2026-11-25): 🕶️ beside the model; a page that kept another stretch's id drops its draft and its ↑ list.
  modelEl.textContent = (s.private ? '🕶️ ' : '') + s.model;
  paintPickers();
  folderEl.title = s.folder || '';
  fitFolder();
  // The session's name on the draft's upper rule (2026-12-26, the user's ask, as at the terminal; beside the model until then).
  sessionNameEl.textContent = s.title || '';
  sessionNameEl.title = s.title || '';
  sessionNameEl.classList.toggle('hidden', !s.title);
  privateSeen(s.private || '');
  profileMoved(s.profile || '');
  paintGhost();
  drawStop();   // ■ while busy or this page owes audio (2026-11-13)
  if (sentSpoken && !s.busy && Date.now() - sentSpoken > 3000) sentSpoken = 0;
  holdWake();
  releaseWake();
  drawStatus();   // a busy PC with no label to show still spins
  // Or a message waits behind a pane that only shows something there (2026-12-18): the app's sentence names the one to close.
  waitingEl.textContent = s.waitingAtPc ? '⏸ Waiting for an answer at the PC: ' + s.waitingAtPc : s.closePane || '';
  waitingEl.classList.toggle('hidden', !s.waitingAtPc && !s.closePane);
  // The held queue (2026-10-17): the banner while a cancel holds the waiting lines, its Resume sending them.
  heldEl.querySelector('.queue-held-text').textContent = s.queueHeld || '';
  resumeBtn.textContent = words.resume || 'Resume';
  heldEl.classList.toggle('hidden', !s.queueHeld);
  queuedEl.replaceChildren();
  // The first few; the Queue panel, a tap away, lists them all (2026-12-28, the last-10 review's #48: twenty of them covered a phone's screen).
  const waiting = s.queued || [];
  for (const line of waiting.slice(0, QueuedShown)) queuedEl.appendChild(el('div', null, '⏳ ' + line.replace(/\s+/g, ' ')));
  if (waiting.length > QueuedShown) queuedEl.appendChild(el('div', 'queued-more', (words.queuedMore || '+{0} more').replace('{0}', String(waiting.length - QueuedShown))));
  queuedEl.classList.toggle('hidden', !(s.queued || []).length);
  if (manage()) manage().state();   // an open Sessions, Files or Queue panel re-reads when its tag moved
  paintVoice();   // 🎤 as the PC's voice stands (2026-11-13)
  updateTitle();
}

// ── The model and its reasoning level (2026-12-27, the user's ask) ────
// The terminal's disc after the model's name, and the level's word, which a phone leaves out: the level in force on this model, the app's to say. A tap on
// either opens its picker (/model, /reasoning) as a card, after a running reply, with nothing on the transcript or the draft's history; WebUI ›
// Commands off, they only show.
const pickersOut = new Set();   // the posts under way, 'model' and 'reasoning'

function paintPickers() {
  const s = state;
  if (!s) return;
  const may = !!s.commands;
  const label = (button, text) => {
    button.title = text;
    button.setAttribute('aria-label', text);
  };
  const tap = may ? ' · ' + (words.tapToChange || 'tap to change') : '';
  modelButton.disabled = !may || !s.model || pickersOut.has('model');
  label(modelButton, s.model ? (s.private ? (words.privateTitle || 'Private conversation') + ' · ' : '') + s.model + tap
    : s.private ? (words.privateTitle || 'Private conversation') : '');
  levelButton.classList.toggle('hidden', !s.reasoningMark);
  levelButton.querySelector('.level-mark').textContent = s.reasoningMark || '';
  levelButton.querySelector('.level-word').textContent = s.reasoning || '';
  levelButton.disabled = !may || pickersOut.has('reasoning');
  label(levelButton, (words.reasoningTitle || 'Reasoning: {0}').replace('{0}', () => s.reasoning || '') + tap);
}

async function openPicker(what) {
  const back = Neon.busy(what === 'model' ? modelButton : levelButton);
  pickersOut.add(what);
  paintPickers();
  const r = await post('/api/picker', { what, page: chatPage, speak: speakOn() });
  pickersOut.delete(what);
  paintPickers();
  back();
  if (!r.ok) say(r.message || '');
}

modelButton.addEventListener('click', () => openPicker('model'));
levelButton.addEventListener('click', () => openPicker('reasoning'));

// ── The working directory (2026-12-26, the user's ask) ────────────────
// At the right end of the model's line, as the PC's bars show it (~ for the user's folder). As the page narrows it gives up its front, a folder
// at a time, and goes when its last folder doesn't fit, all before the model's name loses a letter.

// The whole path, then … and what follows each separator; a drive, a ~ or a leading separator is never all that is cut.
function folderForms(path) {
  const forms = [path];
  for (let i = 3; i < path.length - 1; i++) if (path[i] === '\\' || path[i] === '/') forms.push('…' + path.slice(i));
  return forms;
}

function fitFolder() {
  const path = (state && state.folder) || '';
  folderEl.classList.toggle('hidden', !path);
  if (!path) return;
  for (const text of folderForms(path)) {
    folderEl.textContent = text;
    if (folderEl.clientWidth > 0 && folderEl.scrollWidth <= folderEl.clientWidth) return;
  }
  folderEl.textContent = '';
  folderEl.classList.add('hidden');   // out of the row, its gap too: the model has all of it
}

if ('ResizeObserver' in window) new ResizeObserver(fitFolder).observe(folderEl.parentElement);

// ── The status row (2026-10-15) ───────────────────────────────────────
// The PC's spinner as its busy row shows it (the turn's stage, a fun verb, a tool, a model's load) with its clocks; hidden while there is nothing
// to show. The app sends the elapsed times when the label changes; the page runs the clocks from there. The usage is on the draft's bar since
// 2026-12-26 (the user's pick, the pane like the terminal's), always whole: a narrow page gives it a row of its own (app.css). A tap on it opens the
// full /usage figures, on the page alone.

const statusEl = document.getElementById('status');
const spinEl = statusEl.querySelector('.spin');
const frameEl = spinEl.querySelector('.frame');
const labelEl = spinEl.querySelector('.label');
const clockEl = spinEl.querySelector('.clock');
const usageBtn = document.getElementById('usage');
const learnBtn = document.getElementById('learn');
const skipBtn = document.getElementById('skip');
const botResumeBtn = document.getElementById('bot-resume');
const loopEl = document.getElementById('loop');
const usageCard = document.getElementById('usage-card');
const Frames = ['⠋', '⠙', '⠸', '⠴', '⠧', '⠇', '⠏'];   // the PC's (Theme.SpinnerFrames)
const still = window.matchMedia('(prefers-reduced-motion: reduce)');
let status = null;
let started = 0;
let stepStarted = null;
let spinTimer = null;
let frame = 0;

function two(n) { return String(n).padStart(2, '0'); }

// ElapsedText.Countdown's shape: 00:12, 01:02:03 past an hour.
function countdown(ms) {
  const t = Math.max(0, Math.round(ms / 1000));
  const h = Math.floor(t / 3600);
  return (h > 0 ? two(h) + ':' : '') + two(Math.floor(t % 3600 / 60)) + ':' + two(t % 60);
}

function applyStatus(s) {
  status = s || null;
  const now = performance.now();
  if (status && status.label) {
    started = now - (status.elapsedMs || 0);
    stepStarted = status.stepMs !== undefined && status.stepMs !== null ? now - status.stepMs : null;
  }
  drawStatus();
  usageChanged(status);
}

function usageText(u) {
  return u ? [u.tokens, u.percent, u.speed].filter(x => x).join(' · ') : '';
}

resumeBtn.addEventListener('click', async () => {
  const back = Neon.busy(resumeBtn);
  resumeBtn.disabled = true;
  const r = await post('/api/queue/resume', {});
  resumeBtn.disabled = false;
  if (r.ok) heldEl.classList.add('hidden');
  else say(r.message || '');
  back(r.ok ? draft : null);   // gone with its banner
});

// The reflection's 🧠 (2026-10-17, the user's ask): shown while the PC's strip shows it; two taps cancel the reflection, as the PC's
// double-click or Ctrl+L does. The redraws only show or hide it, so an armed tap survives them; a reflection ending while it is armed
// disarms it, so a tap on a later 🧠 is never the second of an old pair.
let learnArmed = false;
const paintLearn = Neon.paintArmed(learnBtn, on => on ? (words.learnCancelArmed || 'Tap again to cancel the reflection') : (words.learnCancel || 'A reflection is running: tap twice to cancel it'));
Neon.armTwice(learnBtn, on => { learnArmed = on; paintLearn(on); }, async () => {
  const r = await post('/api/learn/cancel', {});
  if (!r.ok) say(r.message || '');
});

// A botchat's ⏭️ (2026-11-12): ESC's step at the PC (the voice, then the bot, then the chat; over a picture's spinner, the picture
// alone), shown while the chat runs. Kept apart from 🧠 in the row, so a tap meant for one never lands on the other's wider tap area.
skipBtn.addEventListener('click', async () => {
  const back = Neon.busy(skipBtn);
  skipBtn.disabled = true;
  const r = await post('/api/botchat/skip', {});
  skipBtn.disabled = false;
  back(skipBtn.classList.contains('hidden') ? draft : null);
  if (!r.ok) say(r.message || '');
});

// A stopped botchat's 👥 (2026-11-14, the user's ask): the PC's 👥 and Ctrl+Alt+B on the page, in ⏭️'s spot (never both). One tap carries the
// chat on; the app runs its own line as the PC's chord does (no row, not in the history), its voices on this page under 🔊.
botResumeBtn.addEventListener('click', async () => {
  if (speakOn()) unlockPlayback();   // before any await: the chat plays from this gesture's unlock, as a sent line's reply does
  const back = Neon.busy(botResumeBtn);
  botResumeBtn.disabled = true;
  const r = await post('/api/botchat/resume', { page: chatPage, speak: speakOn() });
  botResumeBtn.disabled = false;
  back(botResumeBtn.classList.contains('hidden') ? draft : null);
  if (!r.ok) say(r.message || '');
});

function drawStatus() {
  const label = status && status.label;
  const spinning = !!label || !!(state && state.busy);
  const learning = !!(status && status.learning);
  // The loop under way (2026-10-18, a Ralph loop's 🔁 step 4/9 · pass 6; since 2026-11-23 the PC's lower rule item: 🔁, 🔎 or ⟳, with · ending).
  const loop = (status && status.loop) || '';
  loopEl.textContent = loop;
  loopEl.classList.toggle('hidden', !loop);
  if (!learning && learnArmed) Neon.disarm();
  learnBtn.classList.toggle('hidden', !learning);
  const skipLabel = words.skip || 'Skip: the voice, then the bot, then the chat';
  if (skipBtn.title !== skipLabel) {
    skipBtn.title = skipLabel;
    skipBtn.setAttribute('aria-label', skipLabel);
  }
  skipBtn.classList.toggle('hidden', !(state && state.busy && state.botChat));
  const resumeLabel = words.botResume || 'Resume the last botchat';
  if (botResumeBtn.title !== resumeLabel) {
    botResumeBtn.title = resumeLabel;
    botResumeBtn.setAttribute('aria-label', resumeLabel);
  }
  const resumable = !!(state && state.botResume);
  botResumeBtn.classList.toggle('hidden', !resumable);
  spinEl.classList.toggle('hidden', !spinning);
  if (spinning) {
    frameEl.textContent = still.matches ? '⏳' : Frames[frame % Frames.length];
    if (label) {
      const total = countdown(performance.now() - started);
      labelEl.textContent = (stepStarted !== null ? '🛠️ ' : '') + label;
      clockEl.textContent = stepStarted !== null ? countdown(performance.now() - stepStarted) + ' · ' + total : total;
    } else {
      labelEl.textContent = words.working || 'working';
      clockEl.textContent = '';
    }
  }
  // Set only when the figures change: this runs ten times a second while the spinner turns.
  const usage = usageText(status && status.usage);
  const idle = !spinning && !learning && !loop && !resumable;
  // The footer grows and shrinks with the row, and with the figures' own on a phone: the last line stays in view (2026-12-26, the last-10
  // review's #58: it slid under the footer as each reply began).
  if (usage !== usageBtn.textContent || idle !== statusEl.classList.contains('hidden')) {
    const was = nearBottom();
    usageBtn.textContent = usage;
    usageBtn.classList.toggle('hidden', !usage);
    statusEl.classList.toggle('hidden', idle);
    keepBottom(was);
  }
  if (spinning && !spinTimer) {
    spinTimer = setInterval(() => { frame++; drawStatus(); }, 100);
  } else if (!spinning && spinTimer) {
    clearInterval(spinTimer);
    spinTimer = null;
  }
}


// The usage card (2026-10-15; a meter and tiles since 2026-10-16, the user's ask: the lines in a text box read as amateurish): the PC pane's
// own sections, the Context one as a meter (amber past 80%, red past 95%; the fill capped at full while the number says past 100 after a
// server-side trim) and the others as tiles. Open, it follows a reply: a status whose usage changed reads it again, at most once a second,
// the last change always read (an unchanged card is a 304).
const usageTitle = document.getElementById('usage-title');
const usageContext = document.getElementById('usage-context');
const usageTiles = document.getElementById('usage-tiles');
const usageEmpty = document.getElementById('usage-empty');
let usageKey = '';
let usageTimer = null;
let usageAgain = false;

function renderUsage(card) {
  usageTitle.textContent = card.title;
  usageContext.replaceChildren();
  const c = card.context;
  usageContext.classList.toggle('hidden', !c);
  if (c) {
    const head = el('div', 'usage-head');
    head.appendChild(el('span', 'usage-heading', c.heading));
    const figures = c.inUse && c.window ? c.inUse + ' / ' + c.window : c.inUse || c.window || '';
    head.appendChild(el('span', 'usage-figures', figures));
    if (c.percent !== undefined && c.percent !== null) head.appendChild(el('span', 'usage-share', c.percent + '%'));
    usageContext.appendChild(head);
    if (c.percent !== undefined && c.percent !== null) {
      const meter = el('div', 'usage-meter' + (c.percent >= 95 ? ' full' : c.percent >= 80 ? ' warn' : ''));
      meter.setAttribute('role', 'meter');
      meter.setAttribute('aria-valuemin', '0');
      meter.setAttribute('aria-valuemax', '100');
      meter.setAttribute('aria-valuenow', String(Math.min(c.percent, 100)));
      meter.setAttribute('aria-label', c.heading + ' ' + c.percent + '%');
      const fill = el('div', 'usage-meter-fill');
      fill.style.width = Math.min(c.percent, 100) + '%';
      meter.appendChild(fill);
      usageContext.appendChild(meter);
    }
    usageContext.appendChild(el('div', 'usage-source', c.source));
  }
  usageEmpty.textContent = card.empty || '';
  usageEmpty.classList.toggle('hidden', !card.empty);
  usageTiles.replaceChildren(...(card.sections || []).map(section => {
    const tile = el('section', 'usage-tile');
    const head = el('h3', null, section.heading);
    if (section.note) head.appendChild(el('span', 'usage-note', ' ' + section.note));
    tile.appendChild(head);
    const list = el('dl');
    for (const row of section.rows || []) {
      const line = el('div', 'usage-row' + (row.value.length > 18 ? ' long' : ''));
      line.appendChild(el('dt', null, row.label));
      line.appendChild(el('dd', null, row.value));
      list.appendChild(line);
    }
    tile.appendChild(list);
    return tile;
  }));
}

const usageReads = Neon.newest();   // read as often as once a second: an older answer landing last drew older figures (2026-12-28, the last-10 review's #32)

async function readUsage() {
  const r = await Neon.get('/api/usage', true, usageReads.start());
  if (r.ok && r.json) renderUsage(r.json);   // a 304: the card as drawn
  return r.ok;
}

// A status whose usage changed, while the card is open: read again, once a second at most, the last change never dropped.
function usageChanged(s) {
  const key = JSON.stringify(s && s.usage || null);
  if (key === usageKey) return;
  usageKey = key;
  if (usageCard.classList.contains('hidden')) return;
  if (usageTimer) { usageAgain = true; return; }
  readUsage();
  usageTimer = setTimeout(function tick() {
    if (usageAgain && !usageCard.classList.contains('hidden')) {
      usageAgain = false;
      readUsage();
      usageTimer = setTimeout(tick, 1000);
      return;
    }
    usageAgain = false;
    usageTimer = null;
  }, 1000);
}

let usageBack = null;

async function toggleUsage() {
  if (usageOpen()) { closeUsage(); return; }
  const asked = asksCame;
  const read = usageReads.start();
  const r = await Neon.get('/api/usage', true, read);
  if (r.stale || usageOpen()) return;   // a later tap, or a status, reads it now
  if (!r.ok) { say(words.manageReadFailed || "Couldn't read this from the PC."); return; }   // 2026-12-28, the last-10 review's #65: the tap did nothing and said nothing
  if (r.json) renderUsage(r.json);
  if (asksCame !== asked) return;   // a question came meanwhile: the card would push it off a phone's screen (its #5)
  document.getElementById('usage-close').textContent = words.close || 'Close';
  usageBack = Neon.opener();
  openPanel('usage');
  usageCard.classList.remove('hidden');
  floatSoon();
}

function usageOpen() { return !usageCard.classList.contains('hidden'); }

function hideUsage() {
  if (usageBack) usageBack(usageCard);
  usageCard.classList.add('hidden');
  floatSoon();
}

function closeUsage() {
  if (!usageOpen()) return;
  hideUsage();
  leavePanel('usage');
}

usageBtn.addEventListener('click', toggleUsage);
document.getElementById('usage-close').addEventListener('click', closeUsage);
document.addEventListener('keydown', ev => {
  if (ev.key === 'Escape' && !ev.defaultPrevented && !Neon.composingKey(ev) && !shown && !usageCard.classList.contains('hidden')) { ev.preventDefault(); closeUsage(); }
});

function updateTitle() {
  const name = state ? state.profile : 'NeonSidekick';
  document.title = (asks.length ? '(' + asks.length + ') ' : '') + name;
}

// ── The asks ──────────────────────────────────────────────────────────

// The asks' folded details opened by the user (2026-10-17: the reflection's proposal under View), kept by ask id across the rebuilds below.
const openDetails = new Set();
// ask_user's forms as the user left them (2026-11-24), by ask id: the picks, the typed words, the decline's note (questionForm).
const questionDrafts = new Map();
// A text choice's open box as the user left it (2026-12-26, the last-10 review's #35), by ask id: the choice and the words (textAnswer).
const answerDrafts = new Map();
// What is typed in a pick card's filter (2026-12-27, the last-10 review's #27), by ask id (pickList).
const pickFilters = new Map();
// Where its list was scrolled to (2026-12-28, the last-10 review's #7: any question's coming or going threw it back to the row in use, under the finger).
const pickPlaces = new Map();

// A card's control across the rebuilds: its ask and its place in the card (2026-12-27, the last-10 review's #27: the keyboard left ask_user's form in the
// middle of a word whenever another question came).
function askKey(control) {
  const card = control.closest('.ask');
  return card ? card.dataset.ask + ':' + [...card.querySelectorAll('button, input, textarea, summary, a')].indexOf(control) : null;
}

function renderAsks(list) {
  asks = list || [];
  Neon.keepFocus(asksEl, () => asksEl.replaceChildren(...asks.map(askCard)), null, askKey);
  stopBotViews(new Set(asks.filter(a => a.live).map(a => a.id)));
  const live = new Set(asks.map(a => a.id));
  for (const id of [...openDetails]) if (!live.has(id)) openDetails.delete(id);
  for (const id of [...questionDrafts.keys()]) if (!live.has(id)) questionDrafts.delete(id);
  for (const id of [...answerDrafts.keys()]) if (!live.has(id)) answerDrafts.delete(id);
  for (const id of [...pickFilters.keys()]) if (!live.has(id)) pickFilters.delete(id);
  for (const id of [...pickPlaces.keys()]) if (!live.has(id)) pickPlaces.delete(id);
  // A question not seen before, not a higher count (2026-12-28, the last-10 review's #33: one that took another's place while the page was away stayed behind Favorites).
  if (asks.some(a => !lastAsks.has(a.id))) {
    asksCame++;
    // One footer panel at a time (later on 2026-10-15): the question the PC waits on closes the drawer. Under the overlay the drawer goes at
    // once (it can't be seen) and its entry is stepped over when the overlay closes, so the picture isn't pulled away.
    if (drawerOpen) { if (shown) hideDrawer(); else closeDrawer(); }
    if (manageOpen()) { if (shown) manage().hide(false); else manage().close(false); }
    if (favoritesOpen()) { if (shown) hideFavorites(); else closeFavorites(); }   // it lies over the question (the last-10 review's #14)
    if (usageOpen()) { if (shown) hideUsage(); else closeUsage(); }   // the two pushed the question off a phone's top (2026-12-27, the last-10 review's #23)
    if (navigator.vibrate) {
      try { navigator.vibrate(200); } catch { /* not allowed */ }
    }
  }
  lastAsks = live;
  updateTitle();
}

async function answer(card, body) {
  const back = Neon.busy(card.contains(document.activeElement) ? document.activeElement : null);
  for (const b of card.querySelectorAll('button')) b.disabled = true;
  const r = await post('/api/answer', body);
  if (!r.ok) {
    say(r.message || 'That answer did not go through.');
    if (r.status !== 409) for (const b of card.querySelectorAll('button')) b.disabled = false;
    back();
  } else {
    say('');
  }
}

function askCard(ask) {
  const card = el('section', 'ask');
  card.dataset.ask = ask.id;
  card.appendChild(el('h2', null, ask.title));
  if (ask.body) card.appendChild(el('p', 'text', ask.body));
  if (ask.lines && ask.lines.length) card.appendChild(el('pre', null, ask.lines.join('\n')));
  if (ask.bodyHtml) {
    const plan = el('div', 'plan body');
    plan.innerHTML = ask.bodyHtml;
    card.appendChild(plan);
  }
  if (ask.questions && ask.questions.length) {
    card.appendChild(questionForm(card, ask));
    return card;
  }
  if (ask.items && ask.items.length) card.appendChild(pickList(card, ask));
  if (ask.live) card.appendChild(botCheckView(ask));
  const choices = el('div', 'choices');
  for (const choice of ask.choices) {
    const b = el('button', null, choice.label);
    b.type = 'button';
    if (choice.id === ask.textChoice) {
      b.addEventListener('click', () => { const box = textAnswer(card, ask, choice); if (box) box.focus(); });
    } else {
      b.addEventListener('click', () => answer(card, { askId: ask.id, choice: choice.id }));
    }
    choices.appendChild(b);
  }
  card.appendChild(choices);
  // A long text folded under the buttons (2026-10-17, the user's question: the reflection's proposal pushed Keep and Discard far down on a
  // phone): the body is the summary, the whole proposal behind View; an open fold stays open when another ask redraws the cards.
  if (ask.detail) {
    const fold = el('details', 'detail');
    fold.appendChild(el('summary', null, ask.detailLabel || 'View'));
    fold.appendChild(el('pre', null, ask.detail));
    fold.open = openDetails.has(ask.id);
    fold.addEventListener('toggle', () => { if (fold.open) openDetails.add(ask.id); else openDetails.delete(ask.id); });
    card.appendChild(fold);
  }
  const open = answerDrafts.get(ask.id);
  const typed = open && ask.choices.find(c => c.id === open.choice && c.id === ask.textChoice);
  if (typed) textAnswer(card, ask, typed);
  return card;
}

// ── A bot check's card (2026-10-17): the PC's Browser window, live, driven from here ──────────
// While a bot check runs in the PC's Browser window (WebUI › Bot check on), its card shows the window — a picture read about three
// times a second, nothing sent while it is unchanged (the ETag) — and sends taps, holds, scrolls and typing into it, so a check met away
// from home can be passed from the phone. The view outlives renderAsks' rebuilds: kept by its ask's id and moved into the new card, stopped
// once its ask is gone. Its picture's box is exactly the picture (no letterbox), so a tap's place is a fraction of the window's view.
const botViews = new Map();   // ask id → { el, stop }

function botCheckView(ask) {
  let view = botViews.get(ask.id);
  if (!view) {
    view = makeBotView(ask.id);
    botViews.set(ask.id, view);
  }
  return view.el;
}

function stopBotViews(live) {
  for (const [id, view] of botViews) {
    if (!live.has(id)) {
      view.stop();
      botViews.delete(id);
    }
  }
}

function makeBotView(askId) {
  const root = el('div', 'botcheck-view');
  const box = el('div', 'botcheck-box');
  const img = el('img', 'botcheck-picture');
  img.alt = words.botCheckPicture || "The PC's Browser window";
  img.draggable = false;
  box.appendChild(img);
  const stalled = el('p', 'botcheck-stalled hidden', words.botCheckStalled || "The window isn't drawing right now.");
  const hint = el('p', 'botcheck-hint', words.botCheckHint || 'Tap to click; touch and hold to press and hold.');
  const zooms = [1, 2, 3];
  let zoom = 0;
  function button(label, name, run) {
    const b = el('button', null, label);
    b.type = 'button';
    b.title = name;
    b.setAttribute('aria-label', name);
    b.addEventListener('click', run);
    return b;
  }
  const bar = el('div', 'botcheck-bar');
  bar.append(
    button('▲', words.botCheckScrollUp || 'Scroll up', () => send({ kind: 'scroll', x: 0.5, y: 0.5, deltaY: -600 })),
    button('▼', words.botCheckScrollDown || 'Scroll down', () => send({ kind: 'scroll', x: 0.5, y: 0.5, deltaY: 600 })),
    button('🔍', words.botCheckZoom || 'Zoom', () => {
      zoom = (zoom + 1) % zooms.length;
      img.style.width = (100 * zooms[zoom]) + '%';
      read();
    }),
    button('⏎', words.botCheckEnter || 'Enter', () => send({ kind: 'key', key: 'Enter' })),
    button('⌫', words.botCheckBackspace || 'Backspace', () => send({ kind: 'key', key: 'Backspace' })),
    button('⇥', words.botCheckTab || 'Tab', () => send({ kind: 'key', key: 'Tab' })));
  const typing = el('div', 'botcheck-type');
  const field = el('input');
  field.type = 'text';
  field.autocomplete = 'off';
  field.placeholder = words.botCheckTypeHere || 'Type into the window';
  // Enter in the box is its Type: the text goes in, no Enter key with it (⏎ sends that alone).
  field.addEventListener('keydown', ev => {
    if (Neon.enter(ev)) {
      ev.preventDefault();
      typeNow();
    }
  });
  function typeNow() {
    const text = field.value;
    if (!text) return;
    field.value = '';
    send({ kind: 'text', text });
  }
  typing.append(field, button(words.botCheckSend || 'Type', words.botCheckSend || 'Type', typeNow));
  root.append(box, stalled, hint, bar, typing);

  // The pictures: one read at a time, the next ~330 ms after the last lands; none while the tab is hidden or the card is out of view.
  let stopped = false;
  let tag = null;
  let timer = null;
  let reading = false;
  let again = false;
  let inView = true;
  const observer = 'IntersectionObserver' in window
    ? new IntersectionObserver(seen => { inView = seen.some(s => s.isIntersecting); if (inView) read(); })
    : null;
  if (observer) observer.observe(root);
  const onVisible = () => { if (!document.hidden) read(); };
  document.addEventListener('visibilitychange', onVisible);

  function soon() {
    clearTimeout(timer);
    if (!stopped) timer = setTimeout(read, 330);
  }

  function dataUrl(blob) {
    return new Promise((done, failed) => {
      const reader = new FileReader();
      reader.onload = () => done(reader.result);
      reader.onerror = failed;
      reader.readAsDataURL(blob);
    });
  }

  function over() {
    // The check is over, or the PC turned the control off: the card keeps Give up until its ask closes.
    stop();
    box.classList.add('hidden');
    stalled.classList.add('hidden');
    hint.classList.add('hidden');
    bar.classList.add('hidden');
    typing.classList.add('hidden');
  }

  async function read() {
    if (stopped) return;
    clearTimeout(timer);
    if (document.hidden || !inView) return;
    if (reading) { again = true; return; }
    reading = true;
    try {
      const width = Math.round(Math.max(320, (box.clientWidth || 360) * (window.devicePixelRatio || 1) * zooms[zoom]));
      const headers = {};
      if (tag) headers['If-None-Match'] = tag;
      const r = await fetch('/api/botcheck/frame?ask=' + encodeURIComponent(askId) + '&w=' + width, { credentials: 'same-origin', cache: 'no-store', headers });
      if (r.status === 401) { location.reload(); return; }
      if (r.status === 200) {
        const src = await dataUrl(await r.blob());
        tag = r.headers.get('ETag');
        if (!stopped) img.src = src;
        stalled.classList.add('hidden');
      } else if (r.status === 304) {
        stalled.classList.add('hidden');
      } else if (r.status === 503) {
        stalled.classList.remove('hidden');
      } else if (r.status === 403 || r.status === 404) {
        let j = null;
        try { j = await r.json(); } catch { /* none */ }
        if (j && j.tabOff) { Neon.leave(); return; }
        over();
        return;
      }
    } catch { /* the next read tries again */ } finally {
      reading = false;
    }
    if (again) { again = false; read(); } else soon();
  }

  // The input: one post at a time, so an up never overtakes its down; each asks for a fresh picture.
  const queue = [];
  let sending = false;
  function send(input) {
    if (stopped) return;
    queue.push(input);
    pump();
  }
  async function pump() {
    if (sending) return;
    sending = true;
    while (queue.length && !stopped) {
      const r = await post('/api/botcheck/input', Object.assign({ askId }, queue.shift()));
      if (r.status === 403 || r.status === 404) { queue.length = 0; over(); break; }
      if (!r.ok && r.message) say(r.message);
      read();
    }
    sending = false;
  }

  // The pointer: a quick tap clicks; one held still past 150 ms presses, and lets go where it pressed; one that moves first pans the zoomed box.
  let press = null;
  const clamp = v => Math.min(1, Math.max(0, v));
  function at(ev) {
    const r = img.getBoundingClientRect();
    return { x: clamp((ev.clientX - r.left) / r.width), y: clamp((ev.clientY - r.top) / r.height) };
  }
  img.addEventListener('pointerdown', ev => {
    if (ev.button !== 0 || !img.src || press) return;
    const p = at(ev);
    const held = { id: ev.pointerId, x: p.x, y: p.y, sx: ev.clientX, sy: ev.clientY, down: false, timer: 0 };
    held.timer = setTimeout(() => {
      if (press !== held) return;
      held.down = true;
      send({ kind: 'down', x: held.x, y: held.y });
    }, 150);
    press = held;
  });
  img.addEventListener('pointermove', ev => {
    if (!press || press.id !== ev.pointerId || press.down) return;
    if (Math.hypot(ev.clientX - press.sx, ev.clientY - press.sy) > 10) {
      clearTimeout(press.timer);
      press = null;
    }
  });
  function release(ev, cancelled) {
    if (!press || press.id !== ev.pointerId) return;
    clearTimeout(press.timer);
    if (press.down) send({ kind: 'up', x: press.x, y: press.y });
    else if (!cancelled) send({ kind: 'tap', x: press.x, y: press.y });
    press = null;
  }
  img.addEventListener('pointerup', ev => release(ev, false));
  img.addEventListener('pointercancel', ev => release(ev, true));
  img.addEventListener('contextmenu', ev => ev.preventDefault());
  // A desktop wheel over the picture scrolls the window there, its turns gathered into one post every 150 ms.
  let wheel = null;
  img.addEventListener('wheel', ev => {
    ev.preventDefault();
    const p = at(ev);
    const lines = ev.deltaMode === 1 ? 40 : ev.deltaMode === 2 ? 600 : 1;
    if (wheel) {
      wheel.deltaY += ev.deltaY * lines;
      return;
    }
    wheel = { x: p.x, y: p.y, deltaY: ev.deltaY * lines };
    setTimeout(() => {
      const w = wheel;
      wheel = null;
      if (w.deltaY) send({ kind: 'scroll', x: w.x, y: w.y, deltaY: Math.round(w.deltaY) });
    }, 150);
  }, { passive: false });

  function stop() {
    if (stopped) return;
    stopped = true;
    clearTimeout(timer);
    if (press) clearTimeout(press.timer);
    if (observer) observer.disconnect();
    document.removeEventListener('visibilitychange', onVisible);
  }

  read();
  return { el: root, stop };
}

// A pick card (later on 2026-10-14: /model, /reasoning, /rewind from the page): a filter over the rows, the one in use marked and in view.
function pickList(card, ask) {
  const box = el('div', 'pick');
  const filter = el('input');
  filter.type = 'search';
  filter.placeholder = words.filter || 'Filter';
  filter.autocomplete = 'off';
  const list = el('div', 'pick-list');
  const rows = [];
  for (const item of ask.items) {
    const b = el('button', 'pick-item' + (item.id === ask.current ? ' current' : ''));
    b.type = 'button';
    b.appendChild(el('span', 'label', item.label));
    if (item.note) b.appendChild(el('span', 'note', item.note));
    b.addEventListener('click', () => answer(card, { askId: ask.id, choice: item.id }));
    list.appendChild(b);
    rows.push({ b, text: (item.label + ' ' + (item.note || '')).toLowerCase() });
  }
  function narrow() {
    const q = filter.value.trim().toLowerCase();
    for (const r of rows) r.b.classList.toggle('hidden', q.length > 0 && !r.text.includes(q));
  }
  filter.addEventListener('input', () => { pickFilters.set(ask.id, filter.value); narrow(); });
  filter.value = pickFilters.get(ask.id) || '';
  narrow();
  if (ask.items.length > 8) box.appendChild(Neon.filterLine(filter));
  box.appendChild(list);
  requestAnimationFrame(() => {
    if (!list.isConnected) return;   // drawn again already
    if (pickPlaces.has(ask.id)) {
      list.scrollTop = pickPlaces.get(ask.id);
    } else {
      const c = list.querySelector('.current');
      if (c) c.scrollIntoView({ block: 'center' });
      pickPlaces.set(ask.id, list.scrollTop);
    }
    list.addEventListener('scroll', () => { if (list.isConnected) pickPlaces.set(ask.id, list.scrollTop); }, { passive: true });
  });
  return box;
}

// The box under a card's text choice, null when it is open already; its words are kept across renderAsks' rebuilds.
function textAnswer(card, ask, choice) {
  if (card.querySelector('textarea')) return null;
  const kept = answerDrafts.get(ask.id) || { choice: choice.id, text: '' };
  answerDrafts.set(ask.id, kept);
  const box = el('textarea');
  box.placeholder = choice.label;
  box.value = kept.text;
  box.addEventListener('input', () => { kept.text = box.value; });
  const go = el('button', 'primary', choice.label);
  go.type = 'button';
  go.addEventListener('click', () => answer(card, { askId: ask.id, choice: choice.id, text: box.value }));
  card.appendChild(box);
  card.appendChild(go);
  return box;
}

// ask_user's form (2026-11-24, the ask_user plan): single, multi and text questions; an option's description under it and the model's
// recommended tag (never checked for you); Submit never disabled, unanswered questions going back as skipped, with a count beside it; a
// second tap on a checked radio clears it, as Space does on the PC; Enter in a text box moves on rather than sending the rest as skipped;
// Decline (a note if you like) declines them all. What is picked and typed is kept by ask id (questionDrafts) across the rebuilds
// renderAsks makes on every asks event and a reconnect's snapshot; a reload starts afresh.
function questionForm(card, ask) {
  const form = el('form');
  const draft = questionDrafts.get(ask.id) || { answers: [], note: null };
  questionDrafts.set(ask.id, draft);
  const parts = [];
  ask.questions.forEach((q, qi) => {
    const set = el('fieldset');
    set.appendChild(el('legend', null, q.title ? q.title + ': ' + q.question : q.question));
    const name = ask.id + '-' + qi;
    const saved = draft.answers[qi] || (draft.answers[qi] = { picked: [], other: '', otherOn: false });
    const multi = q.kind === 'multi';
    const inputs = [];
    const part = { inputs, otherPick: null, other: null, text: q.kind === 'text', last: null };
    if (part.text) {
      const box = el('input', 'q-text');
      box.type = 'text';
      box.placeholder = words.askTyped || 'Type an answer…';
      box.value = saved.other;
      set.appendChild(box);
      part.other = box;
    } else {
      q.options.forEach((option, oi) => {
        const label = el('label');
        const input = el('input');
        input.type = multi ? 'checkbox' : 'radio';
        input.name = name;
        input.value = String(oi);
        input.checked = saved.picked.includes(oi);
        label.appendChild(input);
        label.appendChild(document.createTextNode(option.label));
        if (option.recommended) label.appendChild(el('span', 'q-rec', words.askRecommended || 'recommended'));
        set.appendChild(label);
        if (option.description) set.appendChild(el('div', 'q-desc', option.description));
        inputs.push(input);
      });
      const otherLabel = el('label');
      const otherPick = el('input');
      otherPick.type = multi ? 'checkbox' : 'radio';
      otherPick.name = name;
      otherPick.value = 'other';
      otherPick.checked = saved.otherOn;
      const other = el('input');
      other.type = 'text';
      other.placeholder = 'Other';
      other.value = saved.other;
      other.addEventListener('input', () => {
        if (other.value.trim()) {
          otherPick.checked = true;
          part.last = otherPick;
        }
      });
      otherLabel.appendChild(otherPick);
      otherLabel.appendChild(other);
      set.appendChild(otherLabel);
      part.otherPick = otherPick;
      part.other = other;
      if (!multi) {
        // A second tap on the checked radio clears it: the question goes back to skipped.
        const radios = [...inputs, otherPick];
        part.last = radios.find(r => r.checked) || null;
        for (const r of radios) {
          r.addEventListener('click', () => {
            if (part.last === r) {
              r.checked = false;
              part.last = null;
            } else {
              part.last = r;
            }
            keep();
          });
        }
      }
    }
    form.appendChild(set);
    parts.push(part);
  });

  const row = el('div', 'choices');
  const submit = el('button', 'primary', ask.submitLabel || 'Submit');
  submit.type = 'submit';
  const decline = el('button', null, words.askDecline || 'Decline');
  decline.type = 'button';
  const count = el('span', 'q-count');
  row.appendChild(submit);
  row.appendChild(decline);
  row.appendChild(count);
  form.appendChild(row);

  const noteRow = el('div', 'q-note');
  const note = el('input');
  note.type = 'text';
  note.placeholder = words.askDeclineNote || 'A note for the model (optional)';
  const send = el('button', null, words.askSend || 'Send');
  send.type = 'button';
  noteRow.appendChild(note);
  noteRow.appendChild(send);

  function openNote(text) {
    if (!noteRow.isConnected) form.appendChild(noteRow);
    note.value = text;
    draft.note = text;
  }
  function sendDecline() {
    answer(card, { askId: ask.id, choice: 'decline', text: note.value.trim() });
  }
  // Decline opens the note box; a tap while it is open declines, with the note if one was written (the PC's Enter in the note).
  decline.addEventListener('click', () => {
    if (noteRow.isConnected) { sendDecline(); return; }
    openNote(note.value);
    note.focus();
  });
  send.addEventListener('click', sendDecline);
  note.addEventListener('input', () => { draft.note = note.value; });

  function collect() {
    return parts.map(p => ({
      picked: p.inputs.filter(i => i.checked).map(i => Number(i.value)),
      other: p.text || (p.otherPick && p.otherPick.checked) ? p.other.value.trim() : '',
    }));
  }
  function keep() {
    parts.forEach((p, i) => {
      draft.answers[i] = {
        picked: p.inputs.filter(x => x.checked).map(x => Number(x.value)),
        other: p.other.value,
        otherOn: !!(p.otherPick && p.otherPick.checked),
      };
    });
    const answered = collect().filter(a => a.picked.length > 0 || a.other.length > 0).length;
    count.textContent = (words.askAnswered || '{0} of {1} answered').replace('{0}', String(answered)).replace('{1}', String(parts.length));
  }
  form.addEventListener('change', keep);
  form.addEventListener('input', keep);
  // Enter in a text box, a radio or a checkbox: the browser would send the form, every question after it skipped. It moves on
  // instead; in the note it sends the decline.
  form.addEventListener('keydown', ev => {
    if (ev.key !== 'Enter' || !(ev.target instanceof HTMLInputElement) || !['text', 'radio', 'checkbox'].includes(ev.target.type)) return;
    ev.preventDefault();   // an input method's Enter too: the browser would send the form
    if (!Neon.enter(ev)) return;
    if (ev.target === note) { sendDecline(); return; }
    const sets = [...form.querySelectorAll('fieldset')];
    const at = sets.findIndex(s => s.contains(ev.target));
    const next = at >= 0 && at + 1 < sets.length ? sets[at + 1].querySelector('input') : null;
    (next || submit).focus();
  });
  form.addEventListener('submit', ev => {
    ev.preventDefault();
    answer(card, { askId: ask.id, questions: collect() });
  });
  if (draft.note !== null) openNote(draft.note);
  keep();
  return form;
}

// ── 📎 Pictures and PDFs from the phone (2026-11-16, plan lucid-roaming-lantern #39) ──
// The 📎 opens the file picker (the camera, the gallery, files). Each file gets a chip at once, and the uploads go one at a time, in pick order
// (HTTP/1.1: four at once would hold back the page's own requests). An upload is an XHR for its progress bar; a 401 reloads, a 429 waits its
// Retry-After and tries again (three times), anything else drops the chip with the app's words. A HEIC, or a photo past the app's pixel cap,
// is drawn on a canvas first (its size read from its header, never by decoding it whole) and goes as a JPEG of at most 4096 px a side. The
// server holds the uploads for the page: its chips event (and the snapshot) is the row's source, a chip still uploading kept after them. A send
// waits for every chip to land or fail, then names the held ids. The 📎 hides while four are held.

const attachBtn = document.getElementById('attach');
const attachInput = document.getElementById('attach-input');
const chipsEl = document.getElementById('draft-chips');
let AttachMaxHeld = 4;   // the server's MaxHeldPerPage once a snapshot says it (the review's #82)
const AttachSide = 4096;
const AttachTries = 3;
const HeifBrands = ['heic', 'heix', 'hevc', 'hevx', 'heim', 'heis', 'mif1', 'msf1'];   // ImageIOFormats.HeifBrands (the review's #65)
let attachMaxBytes = 0;
let attachMaxPixels = 0;
let chips = [];   // { id, kind, size, thumb, state: 'queued'|'uploading'|'waiting'|'held', progress, file, xhr, done, settle }
let uploadChain = Promise.resolve();
// The server ids a ✕ let go (the review's #33 and #101): a chips event or a 200 that comes after the ✕ never brings one back.
const forgotten = new Set();
const AttachStallMs = 30000;   // an upload with no progress this long is cut off, then tried again (the review's #131)

attachBtn.addEventListener('click', () => attachInput.click());
attachInput.addEventListener('change', () => {
  const files = [...attachInput.files];
  attachInput.value = '';
  pickFiles(files);
});

function pickFiles(files) {
  const room = Math.max(0, AttachMaxHeld - chips.length);
  const taken = files.slice(0, room);
  if (files.length > taken.length) say((words.attachRoom || '{0} not added.').replace('{0}', String(files.length - taken.length)));
  for (const file of taken) {
    const chip = { id: null, kind: file.type === 'application/pdf' ? 'pdf' : 'picture', size: '', thumb: null, state: 'queued', progress: 0, file: file, upload: Neon.id() };
    chip.done = new Promise(resolve => { chip.settle = resolve; });
    chips.push(chip);
    uploadChain = uploadChain.then(() => uploadChip(chip)).catch(() => {});
  }
  drawChips();
}

function sleep(ms) { return new Promise(resolve => setTimeout(resolve, ms)); }

async function uploadChip(chip) {
  try {
    if (!chips.includes(chip)) return;   // its ✕ before it started
    let body = chip.file;
    try { body = await shrinkForUpload(chip.file); } catch { body = chip.file; }   // a decode that throws: the file as it is, and the app's own words
    if (attachMaxBytes > 0 && body.size > attachMaxBytes) { dropChip(chip, words.attachTooBig); return; }
    const type = body.type && (body.type.startsWith('image/') || body.type === 'application/pdf') ? body.type : 'application/octet-stream';
    for (let tries = 1; ; tries++) {
      chip.state = 'uploading';
      chip.progress = 0;
      drawChips();
      const r = await xhrUpload(body, type, chip);
      if (!chips.includes(chip)) {
        if (r.status === 200 && r.json && r.json.chip) forgetServerChip(r.json.chip.id);   // ✕ while it went
        return;
      }
      if (r.status === 200 && r.json && r.json.chip) { adoptChip(chip, r.json.chip); return; }
      if (r.status === 200 && r.json && r.json.ok) { dropChip(chip); return; }   // a retry of one sent or let go meanwhile
      if (r.status === 401) { location.reload(); return; }
      // A 429's wait, or a connection cut (status 0: a reset mid-body, the stall watchdog), tried again (the review's #100).
      if ((r.status === 429 || r.status === 0) && tries < AttachTries) {
        chip.state = 'waiting';
        drawChips();
        await sleep(r.status === 429 ? Math.max(1, r.retryAfter || 1) * 1000 : 1000);
        if (!chips.includes(chip)) return;
        continue;
      }
      dropChip(chip, r.status === 413 ? words.attachTooBig : r.status === 0 ? words.attachStopped : (r.json && r.json.message) || words.attachStopped);
      return;
    }
  } finally {
    chip.settle();
  }
}

function xhrUpload(body, type, chip) {
  return new Promise(resolve => {
    const x = new XMLHttpRequest();
    chip.xhr = x;
    // Its own id, the same on a retry: one whose answer was lost comes back as the chip it made (2026-12-28, the last-10 review's #44).
    x.open('POST', '/api/attach?page=' + encodeURIComponent(chatPage) + '&upload=' + encodeURIComponent(chip.upload));
    x.setRequestHeader('Content-Type', type);   // set by hand: a typeless file would go with none, and the gate wants one
    x.setRequestHeader('X-Neon', '1');
    let stall = null;
    const watch = () => {
      clearTimeout(stall);
      stall = setTimeout(() => { try { x.abort(); } catch { /* done */ } }, AttachStallMs);
    };
    x.upload.onprogress = ev => {
      watch();
      if (!ev.lengthComputable) return;
      chip.progress = ev.loaded / ev.total;
      if (chip.bar) chip.bar.value = chip.progress;
    };
    x.onload = () => {
      clearTimeout(stall);
      let j = null;
      try { j = JSON.parse(x.responseText); } catch { /* a bare status */ }
      resolve({ status: x.status, json: j, retryAfter: Number(x.getResponseHeader('Retry-After')) || null });
    };
    x.onerror = x.onabort = x.ontimeout = () => { clearTimeout(stall); resolve({ status: 0, json: null }); };
    x.send(body);
    watch();
  });
}

// The server's chip for an upload: the pending one becomes it, unless a chips event showed it already, or a ✕ let it go meanwhile.
function adoptChip(chip, server) {
  chip.xhr = null;
  if (forgotten.has(server.id) || chips.some(c => c !== chip && c.id === server.id)) {
    chips = chips.filter(c => c !== chip);
  } else {
    Object.assign(chip, server, { state: 'held', file: null });
  }
  drawChips();
}

function dropChip(chip, why) {
  chips = chips.filter(c => c !== chip);
  chip.dropped = true;
  drawChips();
  if (why) say(why);
}

// A ✕: an upload still sending is cut off; one whose body went is left to answer, and its 200 lets it go (the review's #33: an abort then
// could leave it held at the PC, and the chips event put it back).
function removeChip(chip) {
  chips = chips.filter(c => c !== chip);
  if (chip.xhr && !(chip.progress >= 1)) { try { chip.xhr.abort(); } catch { /* done */ } }
  if (chip.settle) chip.settle();   // a message, or what was heard, waits for it no longer
  if (chip.id) forgetServerChip(chip.id);
  drawChips();
}

// One upload let go at the PC, and never shown again here.
function forgetServerChip(id) {
  forgotten.add(id);
  post('/api/attach/forget', { id: id, page: chatPage });
  if (chips.some(c => c.id === id)) { chips = chips.filter(c => c.id !== id); drawChips(); }
}

// The page's row as the server holds it, a chip still uploading kept after them (an event, a snapshot); one a ✕ let go stays gone.
function applyChips(list, message) {
  const pending = chips.filter(c => !c.id);
  chips = (list || []).filter(s => !forgotten.has(s.id)).map(s => Object.assign(chips.find(c => c.id === s.id) || {}, s, { state: 'held' })).concat(pending);
  drawChips();
  if (message) say(message);
}

let chipNo = 0;   // a chip's own number here, the same before and after the app gives it an id

// The keyboard stays on its ✕ over the redraw, or goes to the next chip's as one leaves (2026-12-28, the last-10 review's #34); after a mouse's click the letters typed are the
// message box's, so there it isn't handed on.
function drawChips() {
  for (const chip of chips) if (!chip.no) chip.no = ++chipNo;
  const row = chips.map(chipElement);
  const at = [...chipsEl.children].findIndex(c => c.contains(document.activeElement));
  Neon.keepFocus(chipsEl, () => chipsEl.replaceChildren(...row), () => !Neon.byKeyboard() ? null
    : row.length ? row[Math.min(Math.max(at, 0), row.length - 1)].querySelector('.chip-remove') : attachBtn);
  chipsEl.classList.toggle('hidden', row.length === 0);
  attachBtn.classList.toggle('hidden', chips.length >= AttachMaxHeld);
}

function chipElement(chip) {
  const el = document.createElement('span');
  el.className = 'draft-chip' + (chip.state === 'waiting' ? ' waiting' : '');
  if (chip.id) el.dataset.id = chip.id;
  if (chip.thumb) {
    const img = document.createElement('img');
    img.src = chip.thumb;   // a data URL the server made: the page's img-src allows it, a blob: preview it wouldn't
    img.alt = '';
    el.appendChild(img);
  } else {
    const glyph = document.createElement('span');
    glyph.className = 'chip-glyph';
    glyph.textContent = chip.kind === 'pdf' ? '📄' : '🖼️';
    el.appendChild(glyph);
  }
  const label = document.createElement('span');
  label.className = 'chip-label';
  label.textContent = chip.state === 'waiting' ? words.attachWaiting : chip.kind === 'pdf' ? (words.attachPdf + ' ' + chip.size).trim() : chip.size;
  el.appendChild(label);
  chip.bar = null;
  if (!chip.id) {
    const bar = document.createElement('progress');
    bar.max = 1;
    bar.value = chip.progress || 0;
    chip.bar = bar;
    el.appendChild(bar);
  }
  const x = document.createElement('button');
  x.type = 'button';
  x.className = 'chip-remove';
  x.dataset.focus = 'chip:' + chip.no;
  x.textContent = '✕';
  x.setAttribute('aria-label', words.attachRemove || 'Remove');
  x.addEventListener('click', () => removeChip(chip));
  el.appendChild(x);
  return el;
}

// Every chip landed or failed: a photo picked just before ➤ goes with the message it was picked for. True when one failed meanwhile.
async function settleUploads() {
  const waiting = chips.filter(c => !c.id);
  if (waiting.length === 0) return false;
  await Promise.all(waiting.map(c => c.done));
  return waiting.some(c => c.dropped);
}

function heldIds() { return chips.filter(c => c.id).map(c => c.id); }

// ── The picture's size from its header (never decoding it): a JPEG's SOF and EXIF orientation, a PNG's IHDR, a WebP's VP8/VP8L/VP8X ──

function imageSize(bytes) {
  const b = bytes instanceof Uint8Array ? bytes : new Uint8Array(bytes);
  const u16 = (i, le) => le ? b[i] | (b[i + 1] << 8) : (b[i] << 8) | b[i + 1];
  const u32 = (i, le) => le ? (b[i] | (b[i + 1] << 8) | (b[i + 2] << 16) | (b[i + 3] << 24)) >>> 0 : ((b[i] << 24) | (b[i + 1] << 16) | (b[i + 2] << 8) | b[i + 3]) >>> 0;
  if (b.length >= 24 && b[0] === 0x89 && b[1] === 0x50 && b[2] === 0x4E && b[3] === 0x47) {
    return { width: u32(16, false), height: u32(20, false) };
  }
  if (b.length >= 30 && b[0] === 0x52 && b[1] === 0x49 && b[2] === 0x46 && b[3] === 0x46 && b[8] === 0x57 && b[9] === 0x45 && b[10] === 0x42 && b[11] === 0x50) {
    const kind = String.fromCharCode(b[12], b[13], b[14], b[15]);
    if (kind === 'VP8 ') return { width: u16(26, true) & 0x3FFF, height: u16(28, true) & 0x3FFF };
    if (kind === 'VP8L') return { width: 1 + (((b[22] & 0x3F) << 8) | b[21]), height: 1 + (((b[24] & 0x0F) << 10) | (b[23] << 2) | ((b[22] & 0xC0) >> 6)) };
    if (kind === 'VP8X') return { width: 1 + (b[24] | (b[25] << 8) | (b[26] << 16)), height: 1 + (b[27] | (b[28] << 8) | (b[29] << 16)) };
    return null;
  }
  if (b.length < 4 || b[0] !== 0xFF || b[1] !== 0xD8) return null;
  let orientation = 1;
  let i = 2;
  while (i + 4 <= b.length) {
    if (b[i] !== 0xFF) return null;
    const marker = b[i + 1];
    if (marker === 0xFF) { i++; continue; }   // fill
    if (marker === 0xD8 || (marker >= 0xD0 && marker <= 0xD7) || marker === 0x01) { i += 2; continue; }   // no length
    if (marker === 0xD9 || marker === 0xDA) return null;   // the image's end, or its scan, before any size
    const length = u16(i + 2, false);
    if (marker === 0xE1 && i + 10 <= b.length && String.fromCharCode(b[i + 4], b[i + 5], b[i + 6], b[i + 7]) === 'Exif') {
      orientation = exifOrientation(b, i + 10, Math.min(b.length, i + 2 + length)) || orientation;
    }
    if (marker >= 0xC0 && marker <= 0xCF && marker !== 0xC4 && marker !== 0xC8 && marker !== 0xCC) {
      if (i + 9 > b.length) return null;
      const height = u16(i + 5, false);
      const width = u16(i + 7, false);
      return orientation >= 5 && orientation <= 8 ? { width: height, height: width } : { width: width, height: height };
    }
    i += 2 + length;
  }
  return null;
}

function exifOrientation(b, tiff, end) {
  if (tiff + 8 > end) return 0;
  const le = b[tiff] === 0x49 && b[tiff + 1] === 0x49;
  if (!le && !(b[tiff] === 0x4D && b[tiff + 1] === 0x4D)) return 0;
  const u16 = i => le ? b[i] | (b[i + 1] << 8) : (b[i] << 8) | b[i + 1];
  const u32 = i => le ? (b[i] | (b[i + 1] << 8) | (b[i + 2] << 16) | (b[i + 3] << 24)) >>> 0 : ((b[i] << 24) | (b[i + 1] << 16) | (b[i + 2] << 8) | b[i + 3]) >>> 0;
  const ifd = tiff + u32(tiff + 4);
  if (ifd + 2 > end) return 0;
  const count = u16(ifd);
  for (let n = 0; n < count; n++) {
    const entry = ifd + 2 + n * 12;
    if (entry + 12 > end) return 0;
    if (u16(entry) === 0x0112) return u16(entry + 8);
  }
  return 0;
}

function isHeif(b) {
  return b.length >= 12 && String.fromCharCode(b[4], b[5], b[6], b[7]) === 'ftyp' && HeifBrands.includes(String.fromCharCode(b[8], b[9], b[10], b[11]));
}

// A HEIC (by its type, or a typeless file's ftyp brand) or a photo past the pixel cap, drawn on a canvas at most 4096 px a side and sent as a
// JPEG; anything else as it is. Past the cap it decodes straight to the smaller size, the upright one (a JPEG's orientation read above).
async function shrinkForUpload(file) {
  if (file.type === 'application/pdf') return file;
  let head = new Uint8Array(await file.slice(0, 65536).arrayBuffer());
  const heic = /^image\/hei[cf]$/i.test(file.type) || (!file.type && isHeif(head));
  let size = imageSize(head);
  if (!size && head.length >= 3 && head[0] === 0xFF && head[1] === 0xD8 && head[2] === 0xFF && file.size > head.length) {
    // A JPEG whose metadata pushes its size past the first 64 KB (the review's #32): a 1 MB look.
    head = new Uint8Array(await file.slice(0, 1048576).arrayBuffer());
    size = imageSize(head);
  }
  const gif = head.length >= 4 && head[0] === 0x47 && head[1] === 0x49 && head[2] === 0x46 && head[3] === 0x38;
  const big = (!!size && attachMaxPixels > 0 && size.width * size.height > attachMaxPixels)
    || (attachMaxBytes > 0 && file.size > attachMaxBytes && !gif);   // too many bytes: re-encoded too, a GIF never (the review's #36)
  if (!heic && !big) return file;
  let bitmap;
  if (size) {
    const scale = Math.min(1, AttachSide / Math.max(size.width, size.height));
    bitmap = await createImageBitmap(file, { resizeWidth: Math.max(1, Math.round(size.width * scale)), resizeHeight: Math.max(1, Math.round(size.height * scale)), resizeQuality: 'high' });
  } else {
    bitmap = await createImageBitmap(file);
  }
  const scale = Math.min(1, AttachSide / Math.max(bitmap.width, bitmap.height));
  const canvas = document.createElement('canvas');
  canvas.width = Math.max(1, Math.round(bitmap.width * scale));
  canvas.height = Math.max(1, Math.round(bitmap.height * scale));
  const g = canvas.getContext('2d');
  g.fillStyle = '#fff';   // a JPEG has no transparency: white under a PNG's or WebP's, never black (the review's #62)
  g.fillRect(0, 0, canvas.width, canvas.height);
  g.drawImage(bitmap, 0, 0, canvas.width, canvas.height);
  if (bitmap.close) bitmap.close();
  const blob = await new Promise(resolve => canvas.toBlob(resolve, 'image/jpeg', 0.9));
  return blob || file;
}

// ── Sending ───────────────────────────────────────────────────────────

function saveDraft() {
  try { sessionStorage.setItem('neon.draft', draft.value); } catch { /* private mode */ }
}

// ── The ghost text (2026-12-26, the user's pick) ──────────────────────
// The empty box's words, the terminal's: a lead, then commands this page can run (the app sends both; plan mode has its own), as many whole ones
// as the one line holds, six at most. Others each time the box empties, going on from the last ones shown; a list that fits whole keeps its
// order. Never two rows: a ghost that wrapped would make the empty box two high.

const MaxGhostCommands = 6;
const ghost = { start: -1, shown: 0, empty: false };   // start: the first command's place in the list, picked at random as the first list comes
const ghostPen = document.createElement('canvas').getContext('2d');

function ghostText(lead, commands) {
  return lead + (commands.length ? ', or ' + commands.join(' · ') : '');
}

function paintGhost() {
  const lead = (state && state.ghost) || '';
  const pool = (lead && state.ghostCommands) || [];
  const style = getComputedStyle(draft);
  ghostPen.font = style.fontStyle + ' ' + style.fontWeight + ' ' + style.fontSize + ' ' + style.fontFamily;
  const room = draft.clientWidth - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight) - 2;
  const fits = text => ghostPen.measureText(text).width <= room;
  let text = lead;
  ghost.shown = 0;
  if (!fits(lead)) {
    while (text && !fits(text + '…')) text = text.slice(0, -1);
    if (text) text = text.trimEnd() + '…';
  } else if (pool.length) {
    if (ghost.start < 0) ghost.start = Math.floor(Math.random() * pool.length);
    const whole = pool.length <= MaxGhostCommands && fits(ghostText(lead, pool));
    const from = whole ? 0 : ghost.start % pool.length;
    const picked = [];
    while (picked.length < Math.min(pool.length, MaxGhostCommands)) {
      const next = picked.concat(pool[(from + picked.length) % pool.length]);
      if (!fits(ghostText(lead, next))) break;
      picked.push(next[next.length - 1]);
    }
    ghost.shown = picked.length;
    text = ghostText(lead, picked);
  }
  if (draft.placeholder !== text) draft.placeholder = text;
}

// Every change to the box passes grow(): as it empties, the commands after the ones that stood there last.
function ghostTurn() {
  const empty = !draft.value;
  if (empty && !ghost.empty) {
    if (ghost.start >= 0) ghost.start += ghost.shown;
    paintGhost();
  }
  ghost.empty = empty;
}

// The ghost's words and the box's height go by its width: a phone turned, a window narrowed (2026-12-26, the last-10 review's #60: a longer draft's
// end was cut off until the next key). A height alone is grow()'s own doing.
let boxWidth = 0;
if ('ResizeObserver' in window) {
  new ResizeObserver(() => {
    paintGhost();
    if (draft.offsetWidth === boxWidth) return;
    boxWidth = draft.offsetWidth;
    requestAnimationFrame(grow);
  }).observe(draft);
}

// The box's height to its text (2026-10-16, the user's screenshot: a one-line draft showed a scrollbar under the ✕): the page sizes boxes by
// their border, so the border goes on top of scrollHeight, which leaves it out; the box scrolls only past its cap, and the ✕ keeps clear of
// the scrollbar then.
function grow() {
  Neon.boxChanged(draft);   // a message on its way: is it still the box's? (2026-12-27, the last-10 review's #20)
  ghostTurn();
  draft.style.height = 'auto';
  const border = draft.offsetHeight - draft.clientHeight;
  const cap = window.innerHeight * 0.4;
  const want = draft.scrollHeight + border;
  draft.style.height = Math.min(want, cap) + 'px';
  draft.style.overflowY = want > cap ? 'auto' : 'hidden';
  const bar = draft.offsetWidth - draft.clientWidth - border;
  draft.parentElement.style.setProperty('--sb', Math.max(0, bar) + 'px');
  syncClear();   // every change to the box, the script's too, passes here
}

function putBack(text) {
  if (!text) return;   // a picture-only line handed back: nothing for the box (the review's #90)
  draft.value = draft.value ? text + '\n' + draft.value : text;
  boxFilled();
}

// The box holds other text than was typed there: a history walk is over, so the next ↑ sets it aside (2026-12-26, the last-10 review's #28), and an
// open list was asked for the text before.
function boxFilled() {
  historyReset();
  hideList();
  saveDraft();
  grow();
}

// What a fill put in the box, taken back by its Undo only while the box still holds just that (#15): words typed since are never lost.
function sayUndo(before) {
  const filled = draft.value;
  sayWith(words.draftFilled, [{
    label: words.undo,
    run: () => {
      if (draft.value !== filled) return;
      draft.value = before;
      boxFilled();
    },
  }]);
  undoNode = Neon.lastButton();
}

function send(asText) {
  if (listen && listen.phase === 'listening') return Promise.resolve();   // Cancel holds ➤'s place while listening (2026-11-13)
  return sendText(draft.value, { fromDraft: true, asText: asText });
}

// The id a message goes under: its pending one on a retry.
function pendingFor(key) {
  const now = Date.now();
  for (const [k, p] of [...pendingIds]) if (now - p.at > PendingMs) pendingIds.delete(k);
  let pending = pendingIds.get(key);
  if (!pending) {
    pending = { id: newId(), at: now };
    pendingIds.set(key, pending);
    if (pendingIds.size > MaxPending) pendingIds.delete(pendingIds.keys().next().value);
  }
  return pending.id;
}

// One send (later on 2026-10-15, out of send for the saved prompts' ➤): the pending id kept per message so a retry is one message; the draft
// emptied only when the text came from it; a refusal's Send as a message re-sends the text refused, not whatever the box holds by then.
async function sendText(text, opts) {
  const fromDraft = !!(opts && opts.fromDraft);
  const asText = !!(opts && opts.asText);
  const attaching = fromDraft && chips.length > 0;   // the draft's ➤ takes the chips (2026-11-16, #39); a saved prompt's doesn't
  if (!text.trim() && !attaching) return;
  if (speakOn()) unlockPlayback();   // before any await: the reply plays from this gesture's unlock (2026-11-13)
  const back = Neon.busy(sendBtn);   // the keyboard on it goes on in the box (2026-12-28, the last-10 review's #54)
  sendBtn.disabled = true;
  const sent = fromDraft ? Neon.sending(draft, text) : () => false;   // what was typed meanwhile stays (2026-12-26, the last-10 review's #40)
  const stretch = privateEnds;
  let attachments;
  let leftOut = false;
  if (attaching) {
    leftOut = await settleUploads();   // every chip landed or failed first
    if (stretch !== privateEnds) { sent(false); sendBtn.disabled = false; back(draft); return; }   // written in a private conversation that is over
    attachments = heldIds();
    if (!text.trim() && attachments.length === 0) { sent(false); sendBtn.disabled = false; back(draft); return; }
  }
  // A retry is the same text with the same chips (the review's #6: new chips after a failed post are a new message, not a retry the app drops).
  const sending = text + '\u0001' + (attachments || []).join(',');
  // The page and its 🔊 (2026-11-13): a reply speaks where its message came from.
  const r = await post('/api/send', { id: pendingFor(sending), text: text, asText: asText, page: chatPage, speak: speakOn(), attachments: attachments });
  sendBtn.disabled = false;
  back(draft);
  if (r.ok) {
    if (attachments && attachments.length) { chips = chips.filter(c => !attachments.includes(c.id)); drawChips(); }
    if (speakOn()) { sentSpoken = Date.now(); holdWake(); }
    const taken = sent(true);
    // The app has it in the history now; the page's copy at once. Not one sent from a private conversation that ended meanwhile (2026-12-27, the
    // last-10 review's #5): the app forgot it, and ↑ would bring it back.
    if (stretch === privateEnds) remembered(text);
    if (fromDraft) dropDrafts(text, taken);
    pendingIds.delete(sending);
    if (fromDraft) {
      hideList();
      saveDraft();
      grow();
    }
    say(r.message || (leftOut ? words.attachLeftOut : ''));   // an attachment let go meanwhile, or one that didn't upload
    if (r.json && r.json.open === 'favorites') openFavorites();   // bare /favorites and attach (2026-11-29): the Favorites sheet
    else if (r.json && r.json.open === 'sessionsHere' && manage()) manage().openHere();   // /sessions here: this folder's rows alone (the review's #52)
    else if (r.json && r.json.open && manage() && manage().has(r.json.open)) manage().open(r.json.open);   // bare /prompts, /queue, /sessions
    return;
  }
  sent(false);
  // A refused command (later on 2026-10-14): the app's reason, and what it offers instead. The reason alone once its private conversation is over:
  // the buttons hold its words (2026-12-27, the last-10 review's #5).
  const actions = [];
  if (stretch !== privateEnds) { say(r.message || 'That message did not go through.'); return; }
  if (r.use) actions.push({ label: words.useLine + ' ' + r.use, run: () => useInstead(r.use + ' ', text) });
  if (r.asText) actions.push({ label: words.sendAsMessage, run: () => sendText(text, { fromDraft: fromDraft, asText: true }) });
  sayWith(r.message || 'That message did not go through.', actions);
}

// A refused line's Use /…: the command alone in the box, since words around it would be read as its own. Anything but the refused text it takes the
// place of comes back with Undo (2026-12-26, the last-10 review's #41: a line sent from the 🗂️ sheet isn't the box's).
function useInstead(line, refused) {
  const before = draft.value;
  draft.value = line;
  boxFilled();
  draft.focus();
  if (before.trim() && before !== refused) sayUndo(before);
}

// The ⏳ lines under the transcript open the Queue panel, by a tap or by Enter or Space.
function openQueue() { if (manage()) manage().open('queue'); }

queuedEl.addEventListener('click', openQueue);
queuedEl.addEventListener('keydown', ev => {
  if (ev.key !== 'Enter' && ev.key !== ' ') return;
  ev.preventDefault();
  openQueue();
});

// A text for the draft (/rewind, a saved prompt's ✎; /prompts <n> until 2026-10-16, which sends now): ahead of what was there, with an undo.
function takeDraft(text) {
  const before = draft.value;
  draft.value = before ? text + '\n' + before : text;
  boxFilled();
  sayUndo(before);
}

async function stop() {
  if (!(state && state.busy) && speechOwed()) { stopTail(); return; }   // a spoken tail: that voice alone (2026-11-13)
  const r = await post('/api/stop', {});
  if (!r.ok) say(r.message);
}

// ── Clearing the draft (later on 2026-10-15) ──────────────────────────
// A ✕ inside the box while it holds text; a tap empties it (its saved copy too) and offers Undo, which puts the text back only into an empty
// box. The PC's draft is its own; nothing goes to the app.

const clearBtn = document.getElementById('clear-draft');

function syncClear() {
  clearBtn.classList.toggle('hidden', !draft.value.trim());
}

clearBtn.addEventListener('pointerdown', ev => ev.preventDefault());   // the box keeps its focus, and the phone its keyboard
clearBtn.addEventListener('click', () => {
  const before = draft.value;
  if (!before) return;
  draft.value = '';
  // To the walk's end, in this tab alone (2026-10-16), as ESC's draft at the PC: ↑ brings it back.
  if (before.trim() && !msgHistory.cleared.includes(before)) msgHistory.cleared.push(before);
  msgHistory.newer.push(...msgHistory.older.splice(0));   // the older drafts would stand before it: a ↓ away now, as at the PC
  historyReset();
  saveDraft();
  grow();
  hideList();
  draft.focus();
  sayWith(words.draftCleared || 'Draft cleared.', [{
    label: words.undo || 'Undo',
    run: () => {
      if (draft.value) return;   // typed since: never overwritten
      draft.value = before;
      saveDraft();
      grow();
      draft.focus();
    },
  }]);
  undoNode = Neon.lastButton();
});

// ── The floating buttons (later on 2026-10-15) ────────────────────────
// The chevrons open or close every fold (a mode while on, as Ctrl+O at the PC), ⤒ and ⤓ go to the ends and hide at their end, 🎞️ opens the picture
// strip. They sit at the transcript's right edge, the bottom pair above the footer and the phone's keyboard, and hide under the overlay and
// the usage card.

const rootEl = document.documentElement;
const headerEl = document.querySelector('header.top');
const footerEl = document.querySelector('footer.bottom');
const expandBtn = document.getElementById('expand-all');
const toTopBtn = document.getElementById('to-top');
const toBottomBtn = document.getElementById('to-bottom');
const stripBtn = document.getElementById('strip-button');
const stripNew = document.getElementById('strip-new');
const calm = window.matchMedia('(prefers-reduced-motion: reduce)');
let floatQueued = false;

function measure() {
  rootEl.style.setProperty('--head-h', headerEl.offsetHeight + 'px');
  rootEl.style.setProperty('--foot-h', footerEl.offsetHeight + 'px');
  rootEl.style.setProperty('--kb', Neon.keyboardInset(window.innerHeight, window.visualViewport) + 'px');
  fitSplash();
  if (footSeen !== footerEl.offsetHeight) {
    const was = nearBottom();
    footSeen = footerEl.offsetHeight;
    keepBottom(was);
  }
  floatSoon();
}

// The splash's room (2026-10-18, the user's ask: centered and filling the page, as the PC fills the rows under its banner): the visible
// height less the header, the footer, main's padding and every other entry, rounded down with a pixel to spare so the page never scrolls
// by one; 200 px at the least. Nothing while no splash stands.
function fitSplash() {
  const splash = logEl.querySelector('.entry.pictures.splash');
  if (!splash) return;
  const view = window.visualViewport ? Neon.viewHeight(window.visualViewport) : window.innerHeight;   // unzoomed (2026-12-28, the last-10 review's #56)
  const main = logEl.parentElement;
  const style = main ? getComputedStyle(main) : null;
  const pad = style ? (parseFloat(style.paddingTop) || 0) + (parseFloat(style.paddingBottom) || 0) : 0;
  const others = logEl.offsetHeight - splash.offsetHeight;
  const room = Math.max(200, Math.floor(view - headerEl.offsetHeight - footerEl.offsetHeight - pad - others) - 1);
  logEl.style.setProperty('--splash-room', room + 'px');
}

function anyFold() {
  return !!logEl.querySelector('details.think-fold, details.diff-fold, .run-head:not(.hidden)');
}

function floatSoon() {
  if (floatQueued) return;
  floatQueued = true;
  requestAnimationFrame(() => {
    floatQueued = false;
    updateFloaters();
  });
}

function updateFloaters() {
  const blocked = !!shown || usageOpen() || manageOpen() || favoritesOpen();   // the 🗂️ sheet too (the review's #86), and Favorites (#99)
  const any = entries.size > 0;
  const fits = document.body.scrollHeight <= window.innerHeight + 80;
  expandBtn.classList.toggle('hidden', blocked || !any || !(expandAll || anyFold()));
  toTopBtn.classList.toggle('hidden', blocked || !any || fits || window.scrollY <= 80);
  toBottomBtn.classList.toggle('hidden', blocked || !any || fits || nearBottom());
  stripBtn.classList.toggle('hidden', blocked || !strip || drawerOpen);
}

function paintExpand() {
  expandBtn.classList.toggle('on', expandAll);
  expandBtn.setAttribute('aria-pressed', expandAll ? 'true' : 'false');
  const label = expandAll ? words.collapseAll : words.expandAll;
  expandBtn.setAttribute('aria-label', label);
  expandBtn.title = label;
}

// The line at the top of the view, so a change above it moves the view by as much.
function topEntry() {
  const top = headerEl.offsetHeight;
  for (const child of logEl.children) if (child.getBoundingClientRect().bottom > top) return child;
  return null;
}

function setAllFolds(open) {
  for (const d of logEl.querySelectorAll('details.think-fold, details.diff-fold')) d.open = open;
  for (const record of entries.values()) {
    if (!record.run) continue;
    record.run.expanded = open;
    applyRun(record.run);
  }
}

expandBtn.addEventListener('click', () => {
  const was = nearBottom();
  const anchor = topEntry();
  const before = anchor ? anchor.getBoundingClientRect().top : 0;
  expandAll = !expandAll;
  try { sessionStorage.setItem('neon.expandAll', expandAll ? '1' : '0'); } catch { /* private mode */ }
  setAllFolds(expandAll);
  paintExpand();
  if (was) keepBottom(true);
  else if (anchor && anchor.isConnected) window.scrollBy(0, anchor.getBoundingClientRect().top - before);
  floatSoon();
});
toTopBtn.addEventListener('click', () => window.scrollTo({ top: 0, behavior: calm.matches ? 'auto' : 'smooth' }));
toBottomBtn.addEventListener('click', () => window.scrollTo({ top: document.body.scrollHeight, behavior: calm.matches ? 'auto' : 'smooth' }));
window.addEventListener('scroll', floatSoon, { passive: true });
window.addEventListener('resize', measure);
if (window.visualViewport) {
  window.visualViewport.addEventListener('resize', measure);
  window.visualViewport.addEventListener('scroll', measure);
}
if ('ResizeObserver' in window) {
  const sizes = new ResizeObserver(measure);
  sizes.observe(footerEl);
  sizes.observe(headerEl);
}
logEl.addEventListener('toggle', floatSoon, true);

// ── The picture strip (later on 2026-10-15) ───────────────────────────
// The PC's ComfyUI strip, newest first, while ComfyUI › Picture strip is on: a drawer over the status row from 🎞️ (a dot on it says a picture
// came since it was last open). A tap opens the overlay over the strip's pictures and moves the PC's highlight and viewer there; each step in
// the overlay does too, a fast swipe once. The PC's pick is outlined. One footer panel at a time: a question or the usage card closes it.

const drawerEl = document.getElementById('strip');
const stripHead = document.getElementById('strip-head');
const stripRow = document.getElementById('strip-row');
const stripClose = document.getElementById('strip-close');
let strip = null;   // { pictures, selected }
let drawerOpen = false;
let stripKey = '';
let selectTimer = null;

function stripSeen() {
  try { return sessionStorage.getItem('neon.stripSeen'); } catch { return null; }
}

function markSeen() {
  if (!strip) return;
  try { sessionStorage.setItem('neon.stripSeen', String(strip.pictures[0].id)); } catch { /* private mode */ }
  stripNew.classList.add('hidden');
}

function applyStrip(st) {
  strip = st && st.pictures && st.pictures.length ? st : null;
  if (!strip) {
    try { sessionStorage.removeItem('neon.stripSeen'); } catch { /* private mode */ }
    if (shown && shown.fromStrip) closeOverlay();   // its pictures are gone too; the drawer's entry is stepped over after it
    else if (drawerOpen) closeDrawer();
    if (drawerOpen) hideDrawer();
    stripRow.replaceChildren();
    stripKey = '';
    floatSoon();
    return;
  }
  if (drawerOpen) markSeen();
  stripNew.classList.toggle('hidden', drawerOpen || String(strip.pictures[0].id) === stripSeen());
  renderStrip();
  floatSoon();
  if (shown && shown.fromStrip) refreshOverlay();
}

function renderStrip() {
  const n = strip.pictures.length;
  stripHead.textContent = '🎞️ ' + (n === 1 ? words.stripOne : (words.stripMany || '{0}').replace('{0}', String(n)));
  const key = strip.pictures.map(p => p.id).join(',');
  if (key !== stripKey) {
    const scrolled = stripRow.scrollLeft > 4 && stripKey !== '';
    stripKey = key;
    Neon.keepFocus(stripRow, () => stripRow.replaceChildren(...strip.pictures.map(stripTile)), () => stripRow.querySelector('.strip-tile'));   // 2026-12-28, the last-10 review's #34
    if (!scrolled) stripRow.scrollLeft = 0;
  }
  let outlined = null;
  for (const tile of stripRow.children) {
    const on = Number(tile.dataset.id) === strip.selected;
    tile.classList.toggle('selected', on);
    if (on) { tile.setAttribute('aria-current', 'true'); outlined = tile; } else tile.removeAttribute('aria-current');
  }
  // The PC's pick moved while the drawer is open (later on 2026-10-15): its tile scrolled into view.
  if (drawerOpen && outlined && strip.selected !== lastOutlined) outlined.scrollIntoView({ inline: 'nearest', block: 'nearest', behavior: calm.matches ? 'auto' : 'smooth' });
  lastOutlined = strip.selected;
}

let lastOutlined = null;

// The drawer opening on the PC's pick (later on 2026-10-15): its tile in view at once, with no animation; none outlined opens at the newest.
function scrollToOutlined() {
  const tile = stripRow.querySelector('.strip-tile.selected');
  if (tile) tile.scrollIntoView({ inline: 'nearest', block: 'nearest', behavior: 'instant' });
}

function stripTile(p) {
  const b = el('button', 'strip-tile');
  b.type = 'button';
  b.dataset.id = String(p.id);
  b.dataset.focus = 'strip:' + p.id;
  if (p.key) b.dataset.key = p.key;
  b.title = p.name;
  b.setAttribute('aria-label', p.name);
  if (p.tooLarge) {
    b.classList.add('fallback');
    b.textContent = p.name;
  } else {
    const img = el('img');
    img.alt = p.name;
    img.loading = 'lazy';
    img.decoding = 'async';
    img.dataset.src = p.thumb;
    img.dataset.full = p.full;
    img.addEventListener('error', () => pictureFailed(img), { once: true });
    if (drawerOpen) img.src = p.thumb;   // none loads until the drawer first opens
    b.appendChild(img);
  }
  b.addEventListener('click', () => openStripPicture(p.id));
  return b;
}

function openStripPicture(id) {
  if (!strip) return;
  openOverlayOn(stripPictures(), id, true);
  selectOnPc(id, true);
}

// The PC's highlight and its open viewer moved to the picture: a tap at once, an overlay's step after 300 ms so a fast swipe moves it once.
function selectOnPc(id, now) {
  clearTimeout(selectTimer);
  const go = () => post('/api/strip/select', { id: id });
  if (now) go(); else selectTimer = setTimeout(go, 300);
}

function showDrawer(on) {
  const was = nearBottom();
  drawerOpen = on;
  drawerEl.classList.toggle('hidden', !on);
  if (on) for (const img of stripRow.querySelectorAll('img:not([src])')) img.src = img.dataset.src;
  keepBottom(was);   // the footer grew or shrank: the last line stays in view
  updateFloaters();
}

function openDrawer() {
  if (!strip || drawerOpen) return;
  openPanel('drawer');   // a 🗂️ sheet still reading is called off too (a review, 2026-11-21: it showed over the drawer)
  showDrawer(true);
  scrollToOutlined();
  // A tile is as wide as its picture, and the pictures start loading as the drawer opens, so the tiles before the outlined one widen after
  // the scroll and push it out of view (2026-10-19, the CI-like runs: the oldest of 30 out of view every tenth run or so, 12 of the 30
  // pictures still loading 10 s on). Each picture that arrives scrolls to it again, until the row is touched or the drawer goes.
  const loading = [...stripRow.querySelectorAll('img')].filter(img => !img.complete);
  if (loading.length) {
    const touched = new AbortController();
    const again = () => { if (drawerOpen) scrollToOutlined(); else touched.abort(); };
    for (const kind of ['pointerdown', 'wheel', 'touchstart', 'keydown']) {
      stripRow.addEventListener(kind, () => touched.abort(), { once: true, passive: true, signal: touched.signal });
    }
    for (const img of loading) {
      img.addEventListener('load', again, { once: true, signal: touched.signal });
      img.addEventListener('error', again, { once: true, signal: touched.signal });
    }
  }
  markSeen();
  const first = stripRow.querySelector('button');
  if (first) first.focus({ preventScroll: true });
}

function hideDrawer() {
  if (!drawerOpen) return;
  const focused = drawerEl.contains(document.activeElement);
  showDrawer(false);
  if (focused && !stripBtn.classList.contains('hidden')) stripBtn.focus({ preventScroll: true });
}

// ✕, Esc, a tap on the transcript, the usage card, a question: the drawer goes now, and its own history entry with it.
function closeDrawer() {
  if (!drawerOpen) return;
  hideDrawer();
  leavePanel('drawer');
}

stripBtn.addEventListener('click', openDrawer);
stripClose.addEventListener('click', closeDrawer);
document.querySelector('main').addEventListener('click', ev => {
  if (drawerOpen && !ev.target.closest('.tile')) closeDrawer();
  if (manageOpen() && !ev.target.closest('.tile')) manage().close(false);
});
stripRow.addEventListener('keydown', ev => {
  if (shown || (ev.key !== 'ArrowLeft' && ev.key !== 'ArrowRight')) return;
  const tiles = [...stripRow.children];
  const at = tiles.indexOf(document.activeElement);
  if (at < 0) return;
  const next = tiles[at + (ev.key === 'ArrowRight' ? 1 : -1)];
  if (next) { ev.preventDefault(); next.focus(); }
});
// One Esc, the topmost thing: the dropdown stops it on the box, the overlay and the usage card take it first.
document.addEventListener('keydown', ev => {
  if (ev.key !== 'Escape' || ev.defaultPrevented || Neon.composingKey(ev) || shown || !drawerOpen || !usageCard.classList.contains('hidden')) return;
  ev.preventDefault();
  closeDrawer();
});

// The app's words on the buttons (sent with every snapshot).
function applyWords() {
  clearBtn.setAttribute('aria-label', words.clearDraft);
  clearBtn.title = words.clearDraft;
  toTopBtn.setAttribute('aria-label', words.toTop);
  toTopBtn.title = words.toTop;
  toBottomBtn.setAttribute('aria-label', words.toBottom);
  toBottomBtn.title = words.toBottom;
  stripBtn.setAttribute('aria-label', words.stripButton);
  stripBtn.title = words.stripButton;
  stripClose.setAttribute('aria-label', words.closeStrip);
  stripClose.title = words.closeStrip;
  drawerEl.setAttribute('aria-label', words.stripButton);
  attachBtn.setAttribute('aria-label', words.attachButton || 'Attach a picture or PDF');
  attachBtn.title = words.attachButton || 'Attach a picture or PDF';
  overlayLive.setAttribute('aria-label', words.liveLabel || 'following new pictures');
  overlayLive.title = words.liveLabel || 'following new pictures';
  paintExpand();
  paintVoice();
  if (manage()) manage().paintWords();
}

// A reload keeps the history's entries but not what they held: the current one is the page's own again.
if (history.state && ['overlay', 'prompts', ...PanelNames].some(name => history.state[name])) history.replaceState(null, '');

// ── Voice (2026-11-13, the webui-voice plan) ──────────────────────────
// 🎤 works like the PC's key: one tap listens until the PC's Silero hears you stop, or a second tap sends what was said; Cancel (or Esc on a
// desktop, once nothing else takes it) drops it. The microphone is asked for only on a tap and held only while listening, in a context of
// its own made in the tap. Its 16 kHz frames go up in order, one post in flight, a failed one sent again with the same seq; the app says
// when it stops listening (a `voice` event, or the chunk's answer). What was heard goes where STT destination says: sent as a message
// (never a command), or put on this page's box. Hidden while the state's voiceListen is null, dimmed with its sentence while it is
// non-empty, live at "". A hidden page's microphone is cut by the phone, so hiding ends a listen.

const micBtn = document.getElementById('mic');
const listenCancelBtn = document.getElementById('listen-cancel');
const voiceLiveEl = document.getElementById('voice-live');
const ChunkRetryMs = 250;
const ChunkGiveUpMs = 3000;   // the app's stall rule: past it, it transcribes what came
let listen = null;   // { id, ctx, stream, nodes, frames, seq, posting, phase, started, done, captureStopped, finishWanted, failingSince, flush }
let lastEnded = null;   // { id, canceled }: the listen that ended last, whose late `voice` event still counts unless it was canceled
let wakeLock = null;
let wakeAsking = false;

// 🔊 (the speaking half): read where the page keeps it, off when nothing is stored; this run's own choice when storage throws. Never
// turned on by 🎤 or ➤.
let speakMemory = false;
function speakOn() {
  try {
    const v = localStorage.getItem('neon.chat.speak');
    return v === null ? speakMemory : v === '1';
  } catch { return speakMemory; }
}

function voiceListenState() { return state ? state.voiceListen : null; }

function paintVoice() {
  const why = voiceListenState();
  micBtn.classList.toggle('hidden', (why === null || why === undefined) && !listen);
  const dim = !listen && (!window.isSecureContext || !!why);
  if (dim) micBtn.setAttribute('aria-disabled', 'true'); else micBtn.removeAttribute('aria-disabled');
  micBtn.classList.toggle('mic-dim', dim);
  const phase = listen ? listen.phase : null;
  micBtn.classList.toggle('listening', phase === 'listening');
  micBtn.classList.toggle('transcribing', phase === 'transcribing');
  micBtn.setAttribute('aria-pressed', phase ? 'true' : 'false');
  const label = phase === 'listening' ? words.voiceListening || 'Listening… tap to send'
    : phase === 'transcribing' ? words.voiceTranscribing || 'Transcribing…'
    : words.voiceMic || 'Speak a message';
  micBtn.title = label;
  micBtn.setAttribute('aria-label', label);
  listenCancelBtn.title = words.voiceCancel || 'Cancel the listen';
  listenCancelBtn.setAttribute('aria-label', listenCancelBtn.title);
  // Cancel takes ➤'s place while listening, so the row never holds more than four buttons.
  listenCancelBtn.classList.toggle('hidden', phase !== 'listening');
  sendBtn.classList.toggle('hidden', phase === 'listening');
  voiceLiveEl.textContent = phase ? label : '';
  paintSpeak();
}

function setAudioSession(type) {
  try { if (navigator.audioSession) navigator.audioSession.type = type; } catch { /* not this browser */ }
}

// The screen stays on while a listen runs (an iPhone locks after 30 s), while a line sent with 🔊 on waits for its reply, while audio is
// owed, and through a botchat with 🔊 on (no clip is owed between bots); asked again when the page shows if still wanted.
function wakeWanted() {
  if (listen || speechOwed()) return true;
  if (!state || !speakOn() || typeof state.voiceSpeak !== 'string') return false;
  return (!!sentSpoken && !!state.busy) || !!state.botChat;
}

async function holdWake() {
  if (wakeLock || wakeAsking || !wakeWanted() || !window.isSecureContext || !('wakeLock' in navigator)) return;
  wakeAsking = true;
  try {
    const lock = await navigator.wakeLock.request('screen');
    if (!wakeWanted()) { lock.release().catch(() => {}); return; }
    wakeLock = lock;
    lock.addEventListener('release', () => { if (wakeLock === lock) wakeLock = null; });
  } catch { /* refused, or the page hid */ } finally { wakeAsking = false; }
}

function releaseWake() {
  if (wakeWanted()) return;
  const lock = wakeLock;
  wakeLock = null;
  if (lock) lock.release().catch(() => {});
}

function base64(buffer) {
  const u = new Uint8Array(buffer);
  let s = '';
  for (let i = 0; i < u.length; i += 0x8000) s += String.fromCharCode.apply(null, u.subarray(i, i + 0x8000));
  return btoa(s);
}

micBtn.addEventListener('click', () => {
  if (listen) {
    if (listen.phase === 'listening') finishListen(listen);
    return;
  }
  if (!window.isSecureContext) { say(words.voiceNeedsHttps || 'The microphone needs the HTTPS address.'); return; }
  const why = voiceListenState();
  if (why) { say(why); return; }
  startListen();
});
listenCancelBtn.addEventListener('click', () => cancelListen());

// A tap: the context made in the gesture, before any await, then the microphone, then the app's listen. The graph runs from the moment the
// microphone opens, so the first words aren't lost while the start is in flight; its frames wait here until the app answers.
async function startListen() {
  let ctx;
  try {
    ctx = new (window.AudioContext || window.webkitAudioContext)();
  } catch {
    say(words.voiceFailed || 'The listen did not work.');
    return;
  }
  const l = { id: Neon.id(), ctx, stream: null, nodes: [], frames: [], seq: 0, posting: false, phase: 'listening', started: false, done: false,
    captureStopped: false, finishWanted: false, failingSince: 0, flush: null, saidSettling: false, telling: false };
  stopTail();   // tapping 🎤 while speaking stops the playback, and tells the app, so a refused start leaves no voice running there (2026-11-14)
  if (speakOn()) unlockPlayback();   // in the gesture: a reply to what's heard plays from here
  listen = l;
  say('');
  paintVoice();
  try { ctx.resume(); } catch { /* resumed by the graph */ }
  setAudioSession('play-and-record');
  holdWake();
  try {
    l.stream = await navigator.mediaDevices.getUserMedia({ audio: { echoCancellation: true, noiseSuppression: true, channelCount: 1 } });
    if (l.done) {
      // Canceled at the permission prompt (2026-11-14): its capture already stopped with no stream, so this one's tracks stop here.
      for (const t of l.stream.getTracks()) { try { t.stop(); } catch { /* stopped */ } }
      return;
    }
    await wireGraph(l);
  } catch {
    if (!l.done) { endLocal(l); say(words.voiceMicRefused || 'The browser did not allow the microphone.'); }
    return;
  }
  if (l.done) return;
  // The chips held now go with what is heard (2026-11-16, #39), taken at its send: a cancelled listen leaves them held.
  const r = await post('/api/voice/start', { page: chatPage, listen: l.id, speak: speakOn(), attachments: heldIds() });
  if (l.done) {
    if (r.ok) post('/api/voice/end', { page: chatPage, listen: l.id, how: 'cancel' });   // cancelled while the start was in flight
    return;
  }
  if (!r.ok) {
    endLocal(l);
    say(r.message || words.voiceFailed || 'The listen did not work.');
    return;
  }
  l.started = true;
  if (r.json && r.json.listen) applyListenState(l, r.json.listen);
  if (l.finishWanted) { finishListen(l); return; }
  pumpChunks(l);
}

// source → two ~7 kHz low-passes (above 16 kHz only) → the worklet (or the ScriptProcessor fallback) → a silent gain, which keeps the graph
// pulled on every engine. The node mixes down to one channel itself.
async function wireGraph(l) {
  const ctx = l.ctx;
  const src = ctx.createMediaStreamSource(l.stream);
  l.nodes.push(src);
  let head = src;
  if (ctx.sampleRate > 16000) {
    for (let i = 0; i < 2; i++) {
      const f = ctx.createBiquadFilter();
      f.type = 'lowpass';
      f.frequency.value = 7000;
      f.Q.value = 0.707;
      head.connect(f);
      head = f;
      l.nodes.push(f);
    }
  }
  const take = buffer => {
    if (l.done || l.captureStopped) return;
    l.frames.push(buffer);
    pumpChunks(l);
  };
  let node = null;
  if (ctx.audioWorklet && window.AudioWorkletNode) {
    try {
      await ctx.audioWorklet.addModule('/voice-worklet.js');
      node = new AudioWorkletNode(ctx, 'neon-voice', { numberOfInputs: 1, numberOfOutputs: 1, channelCount: 1, channelCountMode: 'explicit', channelInterpretation: 'speakers' });
      node.port.onmessage = ev => take(ev.data);
      l.flush = () => node.port.postMessage('flush');
    } catch {
      node = null;
    }
  }
  if (!node) {
    const resampler = new NeonResampler(ctx.sampleRate, take);
    node = ctx.createScriptProcessor(4096, 1, 1);
    node.onaudioprocess = ev => resampler.push(ev.inputBuffer.getChannelData(0));
    l.flush = () => resampler.flush();
  }
  const mute = ctx.createGain();
  mute.gain.value = 0;
  head.connect(node);
  node.connect(mute);
  mute.connect(ctx.destination);
  l.nodes.push(node, mute);
}

// The frames up, in order, one post in flight. An earlier seq the app already has answers ok; a failure is sent again with the same seq after
// the 429's Retry-After or 250 ms. Past 3 s of failures the capture stops and the app's stall rule transcribes what came.
async function pumpChunks(l) {
  if (!l.started || l.posting || l.done) return;
  l.posting = true;
  try {
    while (l.frames.length && !l.done) {
      const word = chipWord(l);
      const r = await post('/api/voice/chunk', { page: chatPage, listen: l.id, seq: l.seq, pcm: base64(l.frames[0]), ...word });
      if (l.done) return;
      if (r.ok) {
        chipWordTaken(l, word);
        l.frames.shift();
        l.seq++;
        l.failingSince = 0;
        if (r.json && r.json.listen) applyListenState(l, r.json.listen);
        continue;
      }
      if (r.status === 409 || r.status === 422) {
        // The listen is gone at the app (ended, or this page's run replaced), or the chunk was refused: the event says how it ended.
        if (r.json && r.json.listen) applyListenState(l, r.json.listen); else endLocal(l);
        l.frames.length = 0;   // it takes no more of them
        return;
      }
      const now = Date.now();
      if (!l.failingSince) l.failingSince = now;
      if (now - l.failingSince > ChunkGiveUpMs) {
        l.phase = 'transcribing';
        stopCapture(l);
        l.frames.length = 0;
        paintVoice();
        tellSettled(l);
        return;
      }
      await new Promise(resolve => setTimeout(resolve, r.retryAfter ? r.retryAfter * 1000 : ChunkRetryMs));
    }
  } finally {
    l.posting = false;
  }
}

// The page's chips as they stand, with every piece of audio (2026-12-28, the last-10 review's #50): those that go with what is heard, and whether one more is on its way,
// which the app then waits for.
function chipWord(l) {
  const settling = chips.some(c => !c.id);
  if (settling) l.saidSettling = true;
  return { attachments: heldIds(), settling };
}

// The app has that word: only then does it know that none is on its way anymore.
function chipWordTaken(l, word) {
  if (!word.settling) l.saidSettling = false;
}

// The word the app waits for once it has heard everything: every upload landed, failed or ✕'d. Said until the app has it, or the listen is over.
async function tellSettled(l) {
  if (!l.saidSettling || l.telling || l.done) return;
  l.telling = true;
  await settleUploads();
  while (!l.done) {
    const r = await post('/api/voice/end', { page: chatPage, listen: l.id, how: 'chips', attachments: heldIds() });
    if (r.ok) {
      if (r.json && r.json.listen === 'ended') applyListenState(l, 'ended');
      return;
    }
    await sleep(r.retryAfter ? r.retryAfter * 1000 : 1000);
  }
}

// The app's word on the listen (a chunk's or the end's answer): transcribing stops the capture; an end that isn't a phase of its own ends it here.
function applyListenState(l, phase) {
  if (l.done || !phase || phase === 'listening') return;
  if (phase === 'transcribing') {
    if (l.phase !== 'transcribing') {
      l.phase = 'transcribing';
      stopCapture(l, true);
      paintVoice();
    }
    tellSettled(l);
    return;
  }
  if (phase === 'ended') endLocal(l);
  // nothing, failed, heard, sent, canceled: the `voice` event says it and ends it
}

// The second tap: what's left of the capture goes up, then the app is told to transcribe it.
async function finishListen(l) {
  if (l.done || l.phase !== 'listening') return;
  if (!l.started) { l.finishWanted = true; return; }
  l.phase = 'transcribing';
  paintVoice();
  await stopCapture(l, true);
  // Until every frame is up (2026-12-26, the last-10 review's #36: 2 s cut a slow connection's last words off). It ends by itself: pumpChunks
  // empties the frames once nothing has got through for ChunkGiveUpMs, or the app takes no more.
  while (!l.done && (l.frames.length || l.posting)) {
    pumpChunks(l);
    await new Promise(resolve => setTimeout(resolve, 50));
  }
  if (l.done) return;
  // The chips as held now go with what's heard (2026-11-16, the review's #9), and one still uploading once it landed: told first and waited for after
  // (2026-12-28, the last-10 review's #50: with no audio going up meanwhile, the app's own stall sent it without).
  const word = chipWord(l);
  const r = await post('/api/voice/end', { page: chatPage, listen: l.id, how: 'finish', speak: speakOn(), ...word });
  if (r.ok) chipWordTaken(l, word);
  if (r.json && r.json.listen) applyListenState(l, r.json.listen);
  tellSettled(l);
}

function cancelListen(keepalive) {
  const l = listen;
  if (!l) return;
  const started = l.started;
  endLocal(l);
  if (lastEnded && lastEnded.id === l.id) lastEnded.canceled = true;   // Whisper may still answer: its text is not wanted
  if (started) post('/api/voice/end', { page: chatPage, listen: l.id, how: 'cancel' }, { keepalive: !!keepalive });
}

// The microphone off: flushed first when what's left still goes up, then the tracks stopped (the phone's indicator goes out) and the
// listen's context closed.
async function stopCapture(l, flush) {
  if (l.captureStopped) return;
  if (flush && l.flush) {
    try { l.flush(); } catch { /* gone */ }
    await new Promise(resolve => setTimeout(resolve, 60));   // the worklet's last frame comes back over its port
  }
  l.captureStopped = true;
  for (const n of l.nodes) { try { n.disconnect(); } catch { /* not connected */ } }
  l.nodes.length = 0;
  if (l.stream) for (const t of l.stream.getTracks()) { try { t.stop(); } catch { /* stopped */ } }
  try { l.ctx.close(); } catch { /* closed */ }
  setAudioSession('playback');
}

function endLocal(l) {
  if (l.done) return;
  l.done = true;
  lastEnded = { id: l.id, canceled: false };
  l.frames.length = 0;
  stopCapture(l);
  if (listen === l) listen = null;
  scheduleSpeech();   // a reply that began mid-listen plays now, from its first clip
  releaseWake();
  paintVoice();
}

// A listen's phases and its end, for this page alone: the running listen's, or the last one ended here unless it was canceled (2026-11-14:
// a cancel that lost the race with Whisper never pastes its text).
function onVoice(v) {
  const l = listen;
  const mine = l && v.listen === l.id;
  if (mine) {
    if (v.phase === 'listening') return;
    if (v.phase === 'transcribing') { applyListenState(l, 'transcribing'); return; }
    endLocal(l);
  } else if (!lastEnded || v.listen !== lastEnded.id || lastEnded.canceled) {
    return;
  }
  switch (v.phase) {
    case 'nothing': say(words.voiceHeardNothing || 'Heard nothing.'); break;
    case 'failed': say(v.detail || words.voiceFailed || 'The listen did not work.'); break;
    case 'heard': heardText(v.text, v.detail); break;
    case 'sent': say(v.detail || ''); break;   // a chip left off says so (the review's #51)
    default: break;
  }
}

// Heard text for the box (STT destination draft, or a send the app refused): ahead of what's there, with the refusal's word when there is one.
function heardText(text, detail) {
  if (!text) return;
  takeDraft(text);
  if (detail) say(detail);
}

// Esc on a desktop cancels a listen once none of Esc's other uses applies (the overlay, the sheet, the drawer, the usage card, the list).
document.addEventListener('keydown', ev => {
  if (ev.key !== 'Escape' || ev.defaultPrevented || Neon.composingKey(ev) || !listen || listen.phase !== 'listening') return;
  if (shown || drawerOpen || manageOpen() || !usageCard.classList.contains('hidden') || completion) return;   // the 🗂️ sheet's Esc first (#85)
  ev.preventDefault();
  cancelListen();
});

// The page away: a listen still listening ends. One already sent on its way, its transcription running at the PC, is a message all the same
// (2026-12-26, the last-10 review's #27: a phone locked right after 🎤's second tap lost what was said). So is one the second tap ended before the app
// had answered its start (2026-12-27, the last-10 review's #12); with the browser still asking for the microphone nothing was said yet.
function dropListen() {
  if (listen && listen.phase === 'listening' && !(listen.finishWanted && listen.stream)) cancelListen(true);
}

// Hidden, the phone cuts the microphone: the listen ends. Shown again, the wake lock is asked for again if still wanted.
document.addEventListener('visibilitychange', () => {
  if (document.hidden) dropListen();
  else {
    holdWake();
    if (playCtx && playCtx.state !== 'running' && playCtx.state !== 'closed') playCtx.resume().catch(() => {});
  }
});
// Going: a listen ends, and audio still owed is told gone, so the app stops synthesizing into nothing.
window.addEventListener('pagehide', () => {
  dropListen();
  if (speechOwed()) speechGone(true); else endSpeech();
});
// Back from the back-forward cache: a new run, so the app's reload rule applies, and a fresh stream.
window.addEventListener('pageshow', ev => {
  if (!ev.persisted) return;
  chatLoad = Neon.id();
  reconnect();
});

// ── Spoken replies (2026-11-13, the webui-voice plan) ─────────────────
// 🔊 asks for replies to this page's messages spoken here: off until a tap, kept in localStorage, told to the app. The app cuts a reply's
// voice into clips and announces each (`voice-clip`); the page fetches them one at a time, plays them back to back through a playback
// context of its own (never the listen's, so a listen can't move it to the earpiece) and reports how far it got about 4 times a second.
// It stops for `voice-stop`, 🔊 off, ■, a 🎤 tap, a newer turn's first clip and the page going; a reply that begins mid-listen waits for
// the listen's end and plays from its start.

const speakBtn = document.getElementById('speak');
const SpeakKey = 'neon.chat.speak';
const ClipRate = 24000;
const ClipRetryMs = 250;
const ClipGiveUpMs = 5000;
const ProgressMs = 250;
let playCtx = null;
let speech = null;   // { turn, made, next, fetching, abort, queue, sources, nextStart, timer, reporting, waiting, failedTimer }
let sentSpoken = 0;  // when a line went with 🔊 on: the screen stays on while its reply comes

function voiceSpeakState() { return state ? state.voiceSpeak : null; }

function paintSpeak() {
  const why = voiceSpeakState();
  const offered = typeof why === 'string';
  speakBtn.classList.toggle('hidden', !offered);
  const on = speakOn();
  const dim = offered && !!why && !on;
  if (dim) speakBtn.setAttribute('aria-disabled', 'true'); else speakBtn.removeAttribute('aria-disabled');
  speakBtn.classList.toggle('speak-dim', dim);
  speakBtn.classList.toggle('on', on);
  speakBtn.textContent = on ? '🔊' : '🔈';
  speakBtn.setAttribute('aria-pressed', on ? 'true' : 'false');
  const label = on ? words.voiceSpeakOn || 'Replies spoken here: tap to stop' : words.voiceSpeakOff || 'Speak replies here';
  speakBtn.title = dim ? why : label;
  speakBtn.setAttribute('aria-label', label);
}

function setSpeak(on) {
  try { localStorage.setItem(SpeakKey, on ? '1' : '0'); } catch { /* private mode: this run alone */ }
  speakMemory = on;
  post('/api/voice/speak', { page: chatPage, on: on });
  if (!on) endSpeech();
  paintSpeak();
  holdWake();
  releaseWake();
}

// 🔊 flipped in another tab of this browser (2026-11-14): the key is shared, so this page follows it and tells the app for its own id.
window.addEventListener('storage', ev => {
  if (ev.key !== SpeakKey && ev.key !== null) return;
  const on = speakOn();
  speakMemory = on;
  if (typeof voiceSpeakState() === 'string') post('/api/voice/speak', { page: chatPage, on: on });
  if (!on) endSpeech();
  paintSpeak();
  holdWake();
  releaseWake();
});

speakBtn.addEventListener('click', () => {
  if (speakOn()) { setSpeak(false); return; }
  const why = voiceSpeakState();
  if (why) { say(why); return; }
  unlockPlayback();   // in the gesture, before any await
  setSpeak(true);
});

// The playback context: made or resumed inside a gesture (a 🔊 tap, a send with 🔊 on), the Video tab's lesson; a silent buffer played
// once wakes iOS's. Its stopping while audio is owed (iOS interrupts a hidden page's) tells the app this page can play no more.
function unlockPlayback() {
  try {
    if (!playCtx || playCtx.state === 'closed') {
      playCtx = new (window.AudioContext || window.webkitAudioContext)();
      playCtx.addEventListener('statechange', onPlayState);
      const silent = playCtx.createBuffer(1, 1, ClipRate);
      const src = playCtx.createBufferSource();
      src.buffer = silent;
      src.connect(playCtx.destination);
      src.start(0);
    }
    if (playCtx.state !== 'running') playCtx.resume().catch(() => {});
  } catch { /* no Web Audio: replies stay silent here */ }
  setAudioSession('playback');
}

let playStateTimer = 0;
function onPlayState() {
  clearTimeout(playStateTimer);
  if (!playCtx || playCtx.state === 'running') { scheduleSpeech(); return; }
  // A moment's grace: a resume after a blip, or the page showing again.
  playStateTimer = setTimeout(() => {
    if (playCtx && playCtx.state !== 'running' && speechOwed()) speechGone(false);
  }, 1500);
}

// Whether this page still owes audio: clips announced and not yet played out.
function speechOwed() {
  if (!speech) return false;
  if ((speech.next < speech.made && !speech.resting) || speech.queue.length) return true;
  return !!playCtx && speech.sources.some(s => s.start + s.dur > playCtx.currentTime);
}

function newSpeech(turn) {
  endSpeech();
  speech = { turn, made: 0, next: 0, fetching: false, abort: null, queue: [], sources: [], nextStart: 0, timer: 0, reporting: false,
    waiting: null, lastSent: null, failingSince: 0, unheardSince: 0, resting: false };
  return speech;
}

// The voice stopped here: its sources silenced, its fetch dropped, its reports ended. Nothing is told to the app (the callers do that).
function endSpeech() {
  const s = speech;
  if (!s) return;
  speech = null;
  if (s.abort) { try { s.abort.abort(); } catch { /* done */ } }
  for (const src of s.sources) { try { src.node.stop(); } catch { /* ended */ } }
  s.sources.length = 0;
  s.queue.length = 0;
  clearInterval(s.timer);
  drawStop();
  releaseWake();
}

// A clip announced for this page: a newer turn stops the older one's sources first (the app's one-speaker rule).
function onClip(c) {
  if (!c || !Neon.idShape.test(c.turn || '')) return;
  if (!speakOn()) return;
  let s = speech;
  if (!s || s.turn !== c.turn) s = newSpeech(c.turn);
  s.made = Math.max(s.made, c.n + 1);
  s.resting = false;
  pumpClips(s);
  startReports(s);
  drawStop();
  holdWake();
}

function onSpeechStop(v) {
  if (speech && v && v.turn === speech.turn) endSpeech();
}

// One clip fetch at a time; a failed one tried again for the same clip (after Retry-After, or 250 ms), a 404 skipped (a stop dropped it).
// After ClipGiveUpMs of nothing but failures the reading rests (2026-12-26, the last-10 review's #42: it asked four times a second without end, the
// screen held on): its place kept, nothing owed, until the next clip or a reconnect's snapshot carries it on from there.
async function pumpClips(s) {
  if (s.fetching || speech !== s) return;
  s.fetching = true;
  s.failingSince = 0;
  try {
    while (speech === s && s.next < s.made) {
      const n = s.next;
      s.abort = new AbortController();
      const path = '/api/voice/clip?page=' + encodeURIComponent(chatPage) + '&turn=' + encodeURIComponent(s.turn) + '&n=' + n;
      const r = await Neon.bytes(path, s.abort.signal);
      if (speech !== s) return;
      if (r.ok) {
        s.queue.push({ n, buffer: toBuffer(r.buffer) });
        s.next = n + 1;
        s.failingSince = 0;
        scheduleSpeech();
        continue;
      }
      if (r.aborted) return;
      if (r.status === 404) { s.next = n + 1; continue; }
      if (!s.failingSince) s.failingSince = Date.now();
      else if (Date.now() - s.failingSince > ClipGiveUpMs) {
        s.resting = true;
        drawStop();
        releaseWake();
        return;
      }
      await new Promise(resolve => setTimeout(resolve, r.retryAfter ? r.retryAfter * 1000 : ClipRetryMs));
    }
  } finally {
    s.fetching = false;
    s.abort = null;
  }
}

// Kokoro's 24 kHz 16-bit mono as samples for a buffer of that rate (no decodeAudioData: the format is known).
function toBuffer(bytes) {
  const pcm = new Int16Array(bytes, 0, bytes.byteLength >> 1);
  const f = new Float32Array(pcm.length);
  for (let i = 0; i < pcm.length; i++) f[i] = pcm[i] / 32768;
  return f;
}

// The fetched clips scheduled back to back, unless a listen runs (they wait for its end) or the context isn't running yet.
function scheduleSpeech() {
  const s = speech;
  if (!s || listen || !s.queue.length) return;
  if (!playCtx || playCtx.state === 'closed') unlockPlayback();
  if (!playCtx) return;
  if (playCtx.state !== 'running') { playCtx.resume().catch(() => {}); return; }
  while (s.queue.length) {
    const { n, buffer } = s.queue.shift();
    const audio = playCtx.createBuffer(1, Math.max(1, buffer.length), ClipRate);
    audio.copyToChannel(buffer, 0);
    const node = playCtx.createBufferSource();
    node.buffer = audio;
    node.connect(playCtx.destination);
    const start = Math.max(playCtx.currentTime + 0.05, s.nextStart);
    node.start(start);
    const entry = { n, start, dur: audio.duration, samples: buffer.length, node };
    node.onended = () => { report(s); drawStop(); releaseWake(); };
    s.sources.push(entry);
    s.nextStart = start + audio.duration;
  }
  startReports(s);
}

function startReports(s) {
  if (s.timer) return;
  s.unheardSince = 0;
  s.timer = setInterval(() => report(s), ProgressMs);
}

// How far it got: the clip playing now and its place in samples; past the last scheduled clip, that clip's end. One post in flight, a
// newer report replacing a waiting one; the reports stop once nothing more is owed.
function report(s) {
  if (speech !== s || !playCtx || !s.sources.length) return;
  const now = playCtx.currentTime;
  let at = null;
  for (const src of s.sources) {
    if (now < src.start) break;
    at = { clip: src.n, offset: Math.min(src.samples, Math.floor((now - src.start) * ClipRate)) };
  }
  if (!at) return;
  const key = at.clip + ':' + at.offset;
  if (key === s.lastSent) {
    if (!speechOwed()) { clearInterval(s.timer); s.timer = 0; }
    return;
  }
  // Played clips are let go (the app drops them too once a report passes them).
  while (s.sources.length > 1 && s.sources[1].start <= now) s.sources.shift();
  s.waiting = at;
  sendReport(s);
}

async function sendReport(s) {
  if (s.reporting || !s.waiting) return;
  s.reporting = true;
  try {
    while (s.waiting && speech === s) {
      const at = s.waiting;
      s.waiting = null;
      const r = await post('/api/voice/played', { page: chatPage, turn: s.turn, clip: at.clip, offset: at.offset });
      if (r.ok) { s.lastSent = at.clip + ':' + at.offset; s.unheardSince = 0; continue; }
      // The app out of reach (2026-12-28, the last-10 review's #39: asked four times a second without end): given up on after a while, until the next clip or a reconnect.
      if (!s.unheardSince) s.unheardSince = Date.now();
      else if (Date.now() - s.unheardSince > ClipGiveUpMs) { clearInterval(s.timer); s.timer = 0; }
    }
  } finally {
    s.reporting = false;
  }
}

// ■ on a tail (the reply done, audio still owed): the app stops that voice alone and 🔊 stays on.
function stopTail() {
  const s = speech;
  if (!s) return;
  post('/api/voice/played', { page: chatPage, turn: s.turn, clip: 0, offset: 0, stop: true });
  endSpeech();
}

// This page can play no more (it's going, or its context stopped): the app counts the voice heard and stops it.
function speechGone(keepalive) {
  const s = speech;
  if (!s) return;
  post('/api/voice/played', { page: chatPage, turn: s.turn, clip: 0, offset: 0, gone: true }, { keepalive: !!keepalive });
  endSpeech();
}

// ■ shows while the PC is busy or this page still owes audio.
function drawStop() {
  stopBtn.classList.toggle('hidden', !(state && state.busy) && !speechOwed());
}

// A snapshot (a reconnect): the voice it names is fetched from where this page got to; none named, any left here ended at the app.
function adoptSpeaking(sp) {
  if (!sp || !speakOn()) { if (speech && !speechOwed()) endSpeech(); return; }
  let s = speech;
  if (!s || s.turn !== sp.turn) s = newSpeech(sp.turn);
  s.made = Math.max(s.made, sp.clips || 0);
  s.resting = false;
  pumpClips(s);
  startReports(s);
  drawStop();
  holdWake();
}

// ── The stream ────────────────────────────────────────────────────────

let retryTimer = 0;
const RetryMs = 2000;

function connect() {
  clearTimeout(retryTimer);
  const mine = source = new EventSource('/api/events?page=' + encodeURIComponent(chatPage) + '&load=' + encodeURIComponent(chatLoad));
  source.onopen = () => Neon.connected(true);
  source.onerror = () => {
    Neon.connected(false);
    // An answer that isn't a stream closes it for good, with no try of the browser's own (2026-12-26, the last-10 review's #48: Tailscale Serve's
    // 502 while the app restarts left the page disconnected): one of ours, unless the pulse says to leave.
    if (mine === source && mine.readyState === EventSource.CLOSED) {
      clearTimeout(retryTimer);
      retryTimer = setTimeout(reconnect, RetryMs);
    }
    // Signed out (a new token, another profile): the page itself says how to sign in again. Chat turned off (later on 2026-10-15): on to a
    // tab that is on. The pulse answers whatever tab is on.
    fetch('/api/pulse', { credentials: 'same-origin', cache: 'no-store' })
      .then(async r => {
        if (r.status === 401) { clearTimeout(retryTimer); location.reload(); return; }
        const p = r.ok ? await r.json() : null;
        if (p && p.chatTab === false) { clearTimeout(retryTimer); Neon.leave(); }
      })
      .catch(() => {});
  };
  source.addEventListener('snapshot', ev => {
    const s = JSON.parse(ev.data);
    if (staleAssets(s.state.assets)) return;   // before drawing it
    // A duplicated tab's fresh id (2026-11-13): kept from now on, this stream already under it.
    // The stream is reopened on it, so the browser's own reconnect never brings the old id back as a duplicate again.
    if (s.page && Neon.idShape.test(s.page) && s.page !== chatPage) {
      chatPage = s.page;
      try { sessionStorage.setItem(ChatPageKey, chatPage); } catch { /* private mode */ }
      reconnect();
      return;
    }
    const place = keptPlace();
    const folds = handFolds();
    if (s.words) words = s.words;
    applyWords();
    attachMaxBytes = s.attachMaxBytes || 0;   // the upload's caps, checked on the page first (2026-11-16, #39)
    attachMaxPixels = s.attachMaxPixels || 0;
    AttachMaxHeld = s.attachMaxHeld || 4;
    applyChips(s.chips || []);
    applyState(s.state);
    applyStatus(s.status);
    reset(true);
    goneKeys.clear();   // the server's pictures are what they are now; a gone file's tile shows its fallback anyway
    for (const entry of s.entries) renderEntry(entry);
    refold(folds);
    keepOverlay();
    fitSplash();
    renderAsks(s.asks);
    for (const text of s.drafts || []) takeDraft(text);
    if (s.heard) heardText(s.heard.text, s.heard.message);   // heard while the stream was down (2026-11-13)
    // A listen the app no longer runs ended while the stream was down, its end told to no one (2026-11-14): it ends here too.
    if (s.page && listen && listen.started && (s.listen || null) !== listen.id) endLocal(listen);
    if (typeof s.state.voiceSpeak === 'string' && speakOn()) post('/api/voice/speak', { page: chatPage, on: true });   // this page's 🔊
    adoptSpeaking(s.speaking);   // the clips made while the stream was down
    applyStrip(s.strip);
    applyFavorites(s.favorites);   // the favorites' marks (2026-11-29, X2)
    // The PC's point: a fresh page takes its sequence without moving; a reconnect follows one newer than it had (the strip's view survives it). An
    // older one, or none, is another start of the app, which counts from the beginning again (2026-12-30, the last-15 review's #40: the page kept the
    // old count, and followed no point until the new one passed it).
    const pointSeq = s.point ? s.point.seq : 0;
    if (lastPointSeq === null || pointSeq < lastPointSeq) lastPointSeq = pointSeq; else applyPoint(s.point);
    backToPlace(place);
    floatSoon();
    // A video waiting for the Video tab (2026-10-16): last, once the asks are drawn, so a question is never left behind.
    Neon.watch(s.state.youTubeTab === true ? (s.state.watch || null) : null);
  });
  source.addEventListener('watch', ev => Neon.watch(JSON.parse(ev.data).text || null));
  source.addEventListener('strip', ev => applyStrip(JSON.parse(ev.data)));
  source.addEventListener('favorites', ev => applyFavorites(JSON.parse(ev.data)));
  source.addEventListener('point', ev => applyPoint(JSON.parse(ev.data)));
  source.addEventListener('append', ev => append(JSON.parse(ev.data)));
  source.addEventListener('delta', ev => delta(JSON.parse(ev.data)));
  source.addEventListener('end', ev => end(JSON.parse(ev.data)));
  source.addEventListener('reset', () => reset());
  source.addEventListener('status', ev => applyStatus(JSON.parse(ev.data)));
  source.addEventListener('replace', ev => replaceRun(JSON.parse(ev.data)));
  source.addEventListener('asks', ev => renderAsks(JSON.parse(ev.data).asks));
  source.addEventListener('state', ev => {
    const s = JSON.parse(ev.data);
    if (staleAssets(s.assets)) return;
    applyState(s);
    Neon.watch(s.youTubeTab === true ? (s.watch || null) : null);
  });
  source.addEventListener('remove', ev => removeEntry(JSON.parse(ev.data).seq));
  source.addEventListener('draft', ev => takeDraft(JSON.parse(ev.data).text));
  source.addEventListener('withdrawn', ev => putBack(JSON.parse(ev.data).text));
  source.addEventListener('dropped', ev => putBack(JSON.parse(ev.data).text));
  source.addEventListener('chips', ev => { const c = JSON.parse(ev.data); applyChips(c.chips, c.message); });   // this page's held uploads (2026-11-16)
  source.addEventListener('voice', ev => onVoice(JSON.parse(ev.data)));   // this page's listen (2026-11-13)
  source.addEventListener('voice-clip', ev => onClip(JSON.parse(ev.data)));   // this page's spoken reply
  source.addEventListener('voice-stop', ev => onSpeechStop(JSON.parse(ev.data)));
}

// Where a page scrolled up to read stood, over a reconnect's snapshot (2026-12-26, the last-10 review's #50: every one threw it to the bottom): the
// line at the top of the view and its place, found again by its number, its kind and its text, since the numbers begin at 1 again with the app.
// At the bottom, with nothing drawn yet, or with that line gone, the bottom.
function keptPlace() {
  if (!entries.size || nearBottom()) return null;
  const node = topEntry();
  for (const [seq, record] of entries) {
    if (record.el === node) return { seq, kind: record.kind, text: placeText(record), top: node.getBoundingClientRect().top };
  }
  return null;
}

// A run by its first line, a folded thinking block by its summary (a snapshot leaves its text out), anything else by its text.
function placeText(record) {
  if (record.run) return record.run.units.length ? record.run.units[0].textContent : '';
  const summary = record.fold && record.fold.querySelector('summary');
  return summary ? summary.textContent : record.text || '';
}

// The line a note was made of, in the transcript drawn again since; null when another stands there now.
function sameLine(note) {
  const record = note && entries.get(note.seq);
  return record && record.kind === note.kind && placeText(record).startsWith(note.text) ? record : null;
}

function backToPlace(place) {
  const record = sameLine(place);
  if (record) {
    window.scrollBy(0, record.el.getBoundingClientRect().top - place.top);
  } else {
    window.scrollTo(0, document.body.scrollHeight);
  }
}

function reconnect() {
  if (source) source.close();
  connect();
}

try { draft.value = sessionStorage.getItem('neon.draft') || ''; } catch { /* private mode */ }
if (desktop) draft.enterKeyHint = 'send';   // where Enter sends; a phone's adds a line, and its key says so (2026-12-28, the last-10 review's #71)
grow();

// Never jump to the Video tab mid-typing or over a question (2026-10-16): a draft with text, an ask card open, the 🗂️ sheet open (its filter
// or a two-tap delete half done; the review's #129); the banner instead.
Neon.watchBlocked = () => !!draft.value.trim() || asks.length > 0
  || (document.activeElement && document.activeElement.tagName === 'INPUT')
  || !!listen || speechOwed()   // listening, or audio still owed (2026-11-13)
  || chips.length > 0 || manageOpen() || favoritesOpen()   // an upload held or in flight, a sheet being read (Favorites: the last-10 review's #56)
  || !!shown || drawerOpen || usageOpen();   // the picture, the 🎞️ drawer and the usage card too (2026-12-28, the last-10 review's #30)
draft.addEventListener('input', () => { saveDraft(); grow(); });
draft.addEventListener('keydown', ev => {
  if (Neon.enter(ev) && desktop && !ev.shiftKey && (!completion || listStale())) {
    ev.preventDefault();
    if (listen && listen.phase === 'listening') return;   // a listen is sent by the second 🎤 tap; the box keeps its text
    if (sendBtn.disabled) return;   // as ➤ (2026-12-28, the last-10 review's #59: a second message went out with the first one's text, still on its way, in front)
    send(false);
  }
});
// ── The dropdown (later on 2026-10-14) ─────────────────────────────────
// What the app completes as the PC's line does: commands and their words (when WebUI › Commands is on) and the @ # $ % ^ * mentions. The text
// goes up to the end of the word under the cursor; an answer for a text changed since is dropped by its seq.

// A list answers for the text it was asked for (2026-12-26, the last-10 review's #39): typed into since, it is stale until its next answer, and Enter
// sends as with no list, where it spliced the old item into the new text; Tab and ↑/↓ wait.

let completion = null;   // { start, end, items, cursor, truncated, sent, stale }
let completeSeq = 0;
let completeTimer = null;
let composing = false;

function plainEnd(text, at) {
  while (at < text.length && !/\s/.test(text[at])) at++;
  return at;
}

// A quoted path's blanks are the word's own (2026-12-29): @"my notes.txt" goes up whole. The PC's rule, MentionCompleter.QuotedAt: the closing quote
// is the next one with no blank before it, and an unclosed one leaves the end where the plain word's is.
function wordEnd(text, at) {
  let i = 0;
  while (i < at) {
    if (/\s/.test(text[i])) { i++; continue; }
    if (text[i] === '@' && text[i + 1] === '"') {
      let close = i + 2;
      while (close < text.length && !/["\r\n]/.test(text[close])) close++;
      if (text[close] === '"' && !/\s/.test(text[close - 1])) {
        i = plainEnd(text, close);
        if (at <= i) return i;
      } else {
        while (i < text.length && !/[\r\n]/.test(text[i])) i++;
      }
      continue;
    }
    i = plainEnd(text, i);
  }
  return plainEnd(text, at);
}

// The list away, and an answer on its way with it (2026-12-26, the last-10 review's #52: it opened the list again behind an Esc).
function hideList() {
  clearTimeout(completeTimer);
  completeSeq++;
  completion = null;
  completeEl.replaceChildren();
  completeEl.classList.add('hidden');
}

function listStale() {
  return !!completion && (completion.stale || !draft.value.startsWith(completion.sent));
}

function queryCompletion() {
  clearTimeout(completeTimer);
  completeTimer = setTimeout(askCompletion, 120);
}

async function askCompletion() {
  if (composing || draft.selectionStart !== draft.selectionEnd) { hideList(); return; }
  const at = draft.selectionStart;
  const end = wordEnd(draft.value, at);
  const whole = draft.value;
  const sent = whole.slice(0, end);
  if (!sent.trim() || sent.length > 4096) { hideList(); return; }
  const seq = ++completeSeq;
  const r = await post('/api/complete', { text: sent, cursor: at, seq: seq });
  const j = r.json;
  if (seq !== completeSeq || draft.value !== whole) return;   // asked again since, or about to be
  if (!r.ok || !j || draft.selectionStart !== at || !j.items || !j.items.length) { hideList(); return; }
  completion = { start: j.start, end: j.end, items: j.items, cursor: 0, truncated: j.truncated, sent: sent, stale: false };
  renderList();
}

function renderList() {
  completeEl.replaceChildren();
  completion.items.forEach((item, i) => {
    const row = el('div', 'option' + (i === completion.cursor ? ' on' : ''));
    row.setAttribute('role', 'option');
    row.appendChild(el('span', 'text', item.text));
    if (item.note) row.appendChild(el('span', 'note', item.note));
    // The tap keeps the draft's focus (and the phone's keyboard) up.
    row.addEventListener('pointerdown', ev => ev.preventDefault());
    row.addEventListener('click', () => applyItem(i));
    completeEl.appendChild(row);
  });
  if (completion.truncated) completeEl.appendChild(el('div', 'more', '…'));
  completeEl.classList.remove('hidden');
  const on = completeEl.querySelector('.on');
  if (on) on.scrollIntoView({ block: 'nearest' });
}

function applyItem(i) {
  if (listStale()) return;
  const item = completion.items[i];
  const text = draft.value;
  draft.value = text.slice(0, completion.start) + item.insert + text.slice(completion.end);
  const pos = completion.start + item.insert.length;
  draft.setSelectionRange(pos, pos);
  hideList();
  saveDraft();
  grow();
  queryCompletion();   // a folder's list, an argument's after its command
}

// Ahead of the Enter-sends handler: while the list is open its keys are the list's.
draft.addEventListener('keydown', ev => {
  if (!completion || Neon.composingKey(ev) || composing) return;
  if (listStale() && ev.key === 'Enter') return;   // the message's
  if (listStale() && ['ArrowDown', 'ArrowUp', 'Tab'].includes(ev.key)) { ev.preventDefault(); ev.stopImmediatePropagation(); return; }
  const n = completion.items.length;
  switch (ev.key) {
    case 'ArrowDown': completion.cursor = (completion.cursor + 1) % n; renderList(); break;
    case 'ArrowUp': completion.cursor = (completion.cursor - 1 + n) % n; renderList(); break;
    case 'Tab':
    case 'Enter': applyItem(completion.cursor); break;
    case 'Escape': hideList(); break;
    default: return;
  }
  ev.preventDefault();
  ev.stopImmediatePropagation();
});
draft.addEventListener('compositionstart', () => { composing = true; });
draft.addEventListener('compositionend', () => { composing = false; queryCompletion(); });
draft.addEventListener('input', () => {
  if (completion) completion.stale = true;
  if (!composing) queryCompletion();
});

// ── The message history (2026-10-16, the user's ask: the PC's ↑/↓ on the page) ──
// One history with the PC: the profile's lines, the page's among them (the app remembers a line as the page sends it). ↑ steps back through
// them, ↓ forward, and past the newest the draft in progress comes back — on a wrapped draft only from its first row (↑) or its end (↓), the
// box moving the caret first, as the PC's row does; a recalled line walks on until a key changes it. Read from the app as the box takes focus
// and as a walk starts (a 304 keeps the lines held); a line sent here joins the page's copy at once. What the ✕ clears goes to the walk's end,
// in this tab alone, as ESC's draft does at the PC: never sent, gone at a reload. With the completion list open its keys are the list's.
// The drafts the walk sets aside stand in two stacks, newer and older than the box's, the nearest last (2026-12-27, the last-10 review's #10; one until
// then, so a recalled line changed, or cleared, lost the draft typed before it): a recalled line changed since is a draft too, older than those it was
// recalled over. ↑ goes older, then into the history; ↓ back. The same walk as the PC's (InputLine.Editor).

const msgHistory = { lines: [], cleared: [], index: -1, newer: [], older: [], walking: false };

function walkList() { return msgHistory.lines.concat(msgHistory.cleared); }

function historyReset() {
  msgHistory.index = -1;   // at the bottom
  msgHistory.walking = false;
}

async function readHistory() {
  const r = await Neon.get('/api/history', true);
  if (r.ok && r.json) takeLines(r.json.lines || []);
}

// The app's lines taken in. A walk under way keeps the line it shows (2026-10-19, the code review: the PC's lines added, the oldest dropped
// at the cap, and the walk's place then named another line): found again by its text, the nearest to where it was; gone, the walk goes on
// from the bottom, the draft it set aside kept.
function takeLines(lines) {
  const list = walkList();
  const at = msgHistory.index;
  msgHistory.lines = lines;
  if (at < 0) return;
  if (at >= list.length) { msgHistory.index = walkList().length; return; }   // walked back to the draft: still at the bottom
  const shown = list[at];
  const now = walkList();
  let best = -1;
  now.forEach((t, i) => { if (t === shown && (best < 0 || Math.abs(i - at) < Math.abs(best - at))) best = i; });
  msgHistory.index = best >= 0 ? best : now.length;
}

function remembered(text) {
  const lines = msgHistory.lines;
  if (text && lines[lines.length - 1] !== text) lines.push(text);
  msgHistory.cleared = msgHistory.cleared.filter(t => t !== text);
  historyReset();
  if (manage()) manage().lines();   // an open 🗂️ › History shows it at once (2026-12-28, the last-10 review's #58)
}

// The box's message went: the drafts behind it go too, as at the PC. With another text in the box by then they stay, all but the sent one.
function dropDrafts(text, taken) {
  for (const side of ['newer', 'older']) msgHistory[side] = taken ? [] : msgHistory[side].filter(t => t !== text);
}

// The box's draft set aside; of blank ones standing together only the last is kept.
function setAside(drafts) {
  const last = drafts[drafts.length - 1];
  if (last !== undefined && !last.trim() && !draft.value.trim()) drafts.pop();
  drafts.push(draft.value);
}

function bringBack(drafts) {
  const text = drafts.pop() || '';
  msgHistory.index = -1;   // at the bottom
  recall(text);
}

function recall(text) {
  draft.value = text;   // no input event: the walk goes on
  hideList();           // and the dropdown stays shut, a list asked for just before included
  draft.setSelectionRange(text.length, text.length);
  saveDraft();
  grow();
}

// The box fits one row: ↑/↓ have no row to move to, so they walk at once.
function oneRow() {
  const style = getComputedStyle(draft);
  const line = parseFloat(style.lineHeight) || parseFloat(style.fontSize) * 1.4;
  return draft.scrollHeight - parseFloat(style.paddingTop) - parseFloat(style.paddingBottom) < line * 1.5;
}

function walkStep(delta) {
  const list = walkList();
  const { newer, older } = msgHistory;
  const at = msgHistory.index < 0 || msgHistory.index > list.length ? list.length : msgHistory.index;   // a list that shrank: clamped
  const onDraft = at === list.length;
  if (delta < 0 && onDraft && older.length) {
    setAside(newer);
    bringBack(older);
  } else if (delta < 0) {
    if (at === 0) return;
    if (onDraft) setAside(newer);
    msgHistory.index = at - 1;
    recall(list[at - 1]);
  } else if (at < list.length - 1) {
    msgHistory.index = at + 1;
    recall(list[at + 1]);
  } else if (!onDraft) {
    bringBack(newer);   // the draft the walk left from
  } else {
    while (newer.length && !newer[newer.length - 1].trim()) newer.pop();   // on to the draft set aside before this one, past the blank ones
    if (!newer.length) return;
    if (draft.value) setAside(older);
    bringBack(newer);
  }
  msgHistory.walking = true;
}

draft.addEventListener('focus', () => { readHistory(); });
// A typed key ends the walk (the PC's "any other key"), and the text is the draft from there: the next ↑ sets it aside (2026-12-26, the last-10
// review's #33: an edited line was lost).
draft.addEventListener('input', historyReset);
draft.addEventListener('keydown', ev => {
  if (ev.key !== 'ArrowUp' && ev.key !== 'ArrowDown') return;
  if (completion || Neon.composingKey(ev) || composing || ev.shiftKey || ev.ctrlKey || ev.altKey || ev.metaKey) return;
  const up = ev.key === 'ArrowUp';
  const caret = draft.selectionStart;
  const none = caret === draft.selectionEnd;
  const atEnd = none && (up ? caret === 0 : caret === draft.value.length);
  if (!msgHistory.walking && !atEnd && !oneRow()) return;   // the box moves the caret a row
  ev.preventDefault();
  walkKeys = walkKeys.then(() => walkKey(up)).catch(() => {});
});

// The walk's keys one after another (2026-10-19): a second ↑ pressed while the first still read the app's lines started a read of its own,
// then took the first's recalled line for a typed one and was dropped.
let walkKeys = Promise.resolve();

async function walkKey(up) {
  if (!msgHistory.walking && msgHistory.index < 0) {
    const before = draft.value;
    await readHistory();   // a walk starts on the app's lines now
    if (draft.value !== before) return;   // typed into meanwhile: the key is spent
  }
  walkStep(up ? -1 : 1);
}
draft.addEventListener('blur', () => setTimeout(() => { if (document.activeElement !== draft) hideList(); }, 150));

// ── The keyboard in the box (2026-12-26, the user's ask: come to the window, and type) ──
// On a desktop the box takes the keyboard as the page loads, as the window gains it with nothing on the page holding it, and on a click that
// acts on nothing: the empty space, the header's bare parts. Never on a phone (its keyboard would come up on every tap), over
// selected text, or with anything open over the chat. A click on a line of the transcript leaves it be (later that day, the last-10 review's #44: it
// starts a selection a Shift+click ends), and the first character typed or pasted then goes to the box; Space still scrolls.

const Acts = 'a, button, input, textarea, select, label, summary, audio, video, iframe, [tabindex], [role="button"], [role="option"]';
const tabMenuBtn = document.querySelector('.tab-menu-button');

function focusDraft() {
  if (!desktop || !getSelection().isCollapsed) return;
  if (asks.length || shown || drawerOpen || manageOpen() || !usageCard.classList.contains('hidden') || !favoritesEl.classList.contains('hidden')) return;
  if (tabMenuBtn.getAttribute('aria-expanded') === 'true') return;
  draft.focus({ preventScroll: true });
}

window.addEventListener('focus', () => { if (!document.activeElement || document.activeElement === document.body) focusDraft(); });
// After main's own click handler, which closes the sheet and the strip.
document.addEventListener('click', ev => {
  if (ev.defaultPrevented || ev.pointerType === 'touch' || ev.target.closest(Acts) || ev.target.closest('.entry')) return;
  focusDraft();
});
document.addEventListener('keydown', ev => {
  if (ev.defaultPrevented || (document.activeElement && document.activeElement !== document.body)) return;
  const chord = (ev.ctrlKey || ev.metaKey || ev.altKey) && !ev.getModifierState('AltGraph');
  const paste = (ev.ctrlKey || ev.metaKey) && !ev.altKey && ev.key.toLowerCase() === 'v';
  if (paste || (!chord && ev.key.length === 1 && ev.key !== ' ')) focusDraft();   // the key itself lands in the box it finds focused
});

sendBtn.addEventListener('click', () => send(false));
stopBtn.addEventListener('click', stop);
applyWords();
measure();
connect();
focusDraft();

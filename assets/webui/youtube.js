// NeonSidekick's Web UI, the Video tab (2026-10-16): the app's video player on the phone or a browser, and (later that day) its saved list.
// The player is the PC window's own (player-core.js, served as /youtube-core.js); this page is its transport — its own event stream from the
// app (hello, load, cmd, owner, resume, taken, close) and its reports posted back, the same JSON the PC's page posts. A page is this browser
// tab: its id lives in sessionStorage (a reload keeps it, a new tab gets its own), and each script load makes a nonce kept in memory, so the
// app tells a reconnect from a reload from a duplicated tab. Each page says whether it is in view (visible= on its stream, then a seen post on
// every change, as it goes, and on every reconnect, since the browser's own reconnect reuses the first URL): a play goes to the tab shown most
// recently, and while nothing plays the player follows it; a tab that is playing keeps it until a new play or a Play here; another waits with
// Play here, which takes the video with it (the hello says play, and this page resumes it). Leaving the tab stops the video (its place kept by
// the app), and coming back offers Resume. Under the player, the saved videos: play (a tap from a waiting page claims first), filter, move,
// remove, clear all, save the one playing. Every word is the app's.
// A video file from the PC (2026-11-12, the video-files plan): a load with file plays in the frame's own <video> (file-core.js, served as
// /youtube-file.js) while YouTube's player is hidden, not destroyed; every command after a load goes to that load's kind, and the hidden
// YouTube player's reports are dropped. A file needs no internet, so YouTube's script failing counts for YouTube loads only. A file that
// won't play asks its address once (HEAD) for why: gone (410), unreadable on the PC (503), or signed out (401,
// which reloads the page to sign in). Which player the last load went to is one `active` object (2026-11-13), never a scattered kind test.
// Chapters (2026-12-07, feature idea #52): a `chapters` event lists the loaded YouTube video's chapters under the player, kept only while
// that video is the one loaded; each report's position lights the one playing, and a tap seeks this page's own player (which reports it).
'use strict';

const hintEl = document.getElementById('hint');
const playHereBtn = document.getElementById('play-here');
const resumeBtn = document.getElementById('resume');
const frameEl = document.querySelector('.yt-frame');
const PageKey = 'neon.youtube.page';
const IdShape = /^[A-Za-z0-9_-]{16,64}$/;

function newId() {
  const bytes = new Uint8Array(16);
  crypto.getRandomValues(bytes);
  return btoa(String.fromCharCode(...bytes)).replace(/=+$/, '').replace(/\+/g, '-').replace(/\//g, '_');
}

let page = null;
try { page = sessionStorage.getItem(PageKey); } catch { /* private mode: a fresh id for this page's life */ }
if (!page || !IdShape.test(page)) {
  page = newId();
  try { sessionStorage.setItem(PageKey, page); } catch { /* private mode */ }
}
const load = newId();

let words = null;
let owner = false;
let offer = null;
let loaded = false;
let apiWaitMs = 10000;
let apiFailed = false;
let apiTimer = null;
let hello = false;
let source = null;
let renamed = false;   // the open stream's address still carries the id this tab was duplicated with (the last-10 review's #92)
let tapHint = '';

// The player the last load went to (2026-11-13, the review's fix): its kind, the player, and whether it needs YouTube's script; `idle`
// before any load and after a file stops. Set only by showKind.
const idle = { kind: null, isFile: false, player: null, needsApi: false };
let active = idle;
let fileSrc = null;
const fileEl = document.getElementById('file');
const fileHead = document.getElementById('file-head');

// Playing or not (2026-10-20, the user's asks): this page's player as its state reports say, on for playing (1) and buffering (3, so a
// mid-play buffer counts), off for any other state, an error, a taken player or a closed video. A saved play's message (the "Resumed …" sentence)
// is cleared playNoteMs after the video first reports playing, unless something else has been said since.
let playing = false;
let playNote = '';
let playNoteMs = 4000;
let playNoteTimer = null;

function setPlaying(on) { playing = on; }

// The note's timer, once: started when the video plays (or at once when the reply came with it already playing).
function notePlaying() {
  if (!playNote || playNoteTimer) return;
  const note = playNote;
  playNoteTimer = setTimeout(() => {
    playNoteTimer = null;
    const line = document.getElementById('message');
    if (playNote === note && line && line.textContent === note) Neon.say('');
    if (playNote === note) playNote = '';
  }, playNoteMs);
}

function dropPlayNote() {
  playNote = '';
  clearTimeout(playNoteTimer);
  playNoteTimer = null;
}

// A report: the player's own JSON as a string inside the post. A tick that hits the limit costs nothing (the next comes a second later); a
// report that changes who plays or closes a video waits Retry-After and goes once more.
async function report(message) {
  const important = message.ev === 'resumed' || message.ev === 'failed' || message.ev === 'page';
  const body = { page, message: JSON.stringify(message) };
  const r = await Neon.post('/api/youtube/report', body);
  if (r.status === 429 && important) {
    await new Promise(done => setTimeout(done, Math.max(1, r.retryAfter || 1) * 1000));
    await Neon.post('/api/youtube/report', body);
  }
}

// In view or not (later on 2026-10-16): the app plays on the tab shown most recently.
function visible() { return document.visibilityState === 'visible'; }

function seen(keepalive) {
  return Neon.post('/api/youtube/seen', { page, visible: keepalive ? false : visible() }, keepalive ? { keepalive: true } : undefined);
}

document.addEventListener('visibilitychange', () => { seen(false); });
window.addEventListener('pagehide', () => { seen(true); });

function send(message) {
  if (message.ev === 'state') {
    if (message.id && message.id !== playingId) { playingId = message.id; lastPosition = -1; if (chapters && chapters.videoId !== playingId) dropChapters(); }
    if (typeof message.position === 'number') { lastPosition = message.position; lightChapter(message.position); }
    // The phone's autoplay rules (2026-10-16): muted for want of a tap, the sound comes with one.
    tapHint = message.gesture && message.muted ? (words && words.tapForSound) || '' : '';
    if (message.state === 1 || message.state === 3) draw();
    setPlaying(message.state === 1 || message.state === 3);
    if (message.state === 1) notePlaying();
  }
  if (message.ev === 'error') setPlaying(false);
  if (owner) report(message);
}

const core = NeonPlayer(m => { if (!active.isFile) send(m); }, {
  autoplayFallback: true,
  onPlaying: () => { if (!active.isFile) { draw(); savedPoller.now(); } },
  onBlocked: () => { if (!active.isFile) { tapHint = (words && words.tapToStart) || ''; draw(); } },
});

// A file's MediaError says nothing of a refusal: its address answers why (410 gone, 503 unreadable on the PC, 401 signed out), and the
// sentence goes with the code. Any other answer (a 404: the play is no longer current) keeps the browser's own code.
const GoneCode = 1001;
const NoPictureCode = 1000;
const ReadCode = 2;

async function fileError(message) {
  const fw = words && words.files;
  let code = message.code;
  if (code !== NoPictureCode && fileSrc) {
    try {
      const r = await fetch(fileSrc, { method: 'HEAD', credentials: 'same-origin', cache: 'no-store' });
      if (r.status === 401) { location.reload(); return; }   // signed out: the reload signs in again
      if (r.status === 410) code = GoneCode; else if (r.status === 503) code = ReadCode;
    } catch { /* offline: the browser's own code stands */ }
  }
  if (!active.isFile || message.file !== currentToken) return;   // another load meanwhile
  if (fw) {
    fileSaid = code === GoneCode ? fw.gone : code === NoPictureCode ? fw.noPicture : fw.failed;
    Neon.say(fileSaid);
  }
  send(Object.assign({}, message, { code }));
}

let currentToken = null;
let fileSaid = '';

// A file's error sentence still showing goes with the next load (a saved play's note is left alone).
function unsayFile() {
  if (fileSaid && messageEl.textContent === fileSaid) Neon.say('');
  fileSaid = '';
}

const filePlayer = NeonFile(m => { if (!active.isFile) return; if (m.ev === 'error') { fileError(m); return; } send(m); }, {
  video: fileEl,
  autoplayFallback: true,
  onPlaying: () => { if (active.isFile) { draw(); savedPoller.now(); } },
  onBlocked: () => { if (active.isFile) { tapHint = (words && words.tapToStart) || ''; draw(); } },
  keys: () => active.isFile && owner,
});

const players = {
  file: { kind: 'file', isFile: true, player: filePlayer, needsApi: false },
  youtube: { kind: 'youtube', isFile: false, player: core, needsApi: true },
};

function ytPlayerEl() { return document.getElementById('player'); }

// Which shows: the file's <video>, YouTube's player, or neither (a stopped file; 2026-11-13: never the earlier YouTube video's last frame).
// The other is hidden, never destroyed.
function showKind(k) {
  active = players[k] || idle;
  fileEl.classList.toggle('hidden', active.kind !== 'file');
  const yt = ytPlayerEl();
  if (yt) yt.classList.toggle('hidden', active.kind !== 'youtube');
  fileHead.classList.toggle('hidden', active.kind !== 'file');
}

// A load to the page's player of its kind: a file's YouTube load forgotten first, a YouTube load's file emptied first (its stream closed).
function dispatchLoad(m) {
  if (m.file) {
    dropChapters();
    playingId = null;
    playingList = null;
    core.onMessage({ cmd: 'forget' });
    currentToken = m.file;
    fileSrc = m.src || null;
    document.getElementById('file-name').textContent = m.name || '';
    document.getElementById('file-tag').textContent = (words && words.files && words.files.tag) || '';
    showKind('file');
    filePlayer.onMessage(m);
    return;
  }
  if (active.isFile) filePlayer.empty();
  currentToken = null;
  fileSrc = null;
  showKind('youtube');
  playingId = m.id || null;   // a playlist's load names its first video in its reports
  playingList = m.list || null;
  if (chapters && chapters.videoId !== playingId) dropChapters();
  core.onMessage(m);
}

// The player of the load's kind stopped: a file emptied, so its stream ends and a dropped token is never asked again.
function stopPlayer() {
  if (active.isFile) { filePlayer.empty(); currentToken = null; fileSrc = null; showKind(null); }
  else core.onMessage({ cmd: 'stop' });
  dropChapters();
}

// ── Chapters (2026-12-07, feature idea #52) ──
const chaptersEl = document.getElementById('chapters');
const chapterListEl = document.getElementById('chapter-list');
let chapters = null;      // { videoId, chapters: [{ number, start, title }] }
let playingId = null;     // the YouTube video the last load or report named
let playingList = null;   // the YouTube playlist the last load named, whichever of its videos plays now
let litChapter = -1;
// The last position the player reported (2026-12-08, review #51): chapters that land after it are lit at once, not at the next report.
let lastPosition = -1;

function timeText(t) {
  const s = Math.max(0, Math.floor(t));
  const h = Math.floor(s / 3600), m = Math.floor(s / 60) % 60, sec = s % 60;
  const two = n => (n < 10 ? '0' : '') + n;
  return h > 0 ? h + ':' + two(m) + ':' + two(sec) : m + ':' + two(sec);
}

function dropChapters() {
  chapters = null;
  litChapter = -1;
  chapterListEl.replaceChildren();
  chaptersEl.classList.add('hidden');
}

function drawChapters() {
  chapterListEl.replaceChildren();
  litChapter = -1;
  if (!chapters || !chapters.chapters.length || active.isFile) { chaptersEl.classList.add('hidden'); return; }
  document.getElementById('chapters-caption').textContent = (words && words.chapters) || '';
  for (const c of chapters.chapters) {
    const li = document.createElement('li');
    const b = document.createElement('button');
    b.type = 'button';
    b.className = 'yt-chapter';
    const at = document.createElement('span');
    at.className = 'yt-chapter-at';
    at.textContent = timeText(c.start);
    const name = document.createElement('span');
    name.className = 'yt-chapter-name';
    name.textContent = c.title;   // the owner's words: text, never markup
    b.append(at, name);
    b.addEventListener('click', () => { if (owner && loaded && !active.isFile) core.onMessage({ cmd: 'seek', t: c.start }); });
    li.appendChild(b);
    chapterListEl.appendChild(li);
  }
  chaptersEl.classList.remove('hidden');
  if (lastPosition >= 0) lightChapter(lastPosition);
}

// The chapter the position is in: the last whose start it has reached.
function lightChapter(position) {
  if (!chapters) return;
  let at = -1;
  chapters.chapters.forEach((c, i) => { if (position + 0.5 >= c.start) at = i; });
  if (at === litChapter) return;
  const rows = chapterListEl.querySelectorAll('.yt-chapter');
  if (litChapter >= 0 && rows[litChapter]) { rows[litChapter].classList.remove('yt-chapter-now'); rows[litChapter].removeAttribute('aria-current'); }
  if (at >= 0 && rows[at]) { rows[at].classList.add('yt-chapter-now'); rows[at].setAttribute('aria-current', 'true'); }
  litChapter = at;
}

// YouTube's loader, after the player's ready hook is set; a player that never loads is a failure with a sentence, not a silence.
const api = document.createElement('script');
api.src = 'https://www.youtube.com/iframe_api';
document.head.appendChild(api);

function apiCheck() {
  if (core.apiReady()) return;
  apiFailed = true;
  draw();
  if (owner && loaded && active.needsApi) report({ ev: 'failed', reason: 'api' });
}

function draw() {
  if (!words) return;
  if (apiFailed && core.apiReady()) apiFailed = false;   // late, not gone (2026-12-26, the last-10 review's #93: the failure stood while it played)
  const waiting = !owner;
  playHereBtn.textContent = words.playHere;
  playHereBtn.classList.toggle('hidden', !waiting);
  const canResume = owner && !loaded && !!offer;
  resumeBtn.textContent = offer ? offer.label : '';
  resumeBtn.classList.toggle('hidden', !canResume);
  hintEl.textContent = waiting ? words.waiting
    : apiFailed && active.needsApi ? words.failed
    : tapHint ? tapHint
    : !loaded && !canResume ? (hello ? words.idle : words.loading)
    : '';
  const fill = canFill();
  fillBtn.textContent = windowed ? words.exitWindowed : words.windowed;
  fillBtn.classList.toggle('hidden', !fill);
  if (!fill) leaveWindowed();   // the video closed, another page took it, a Resume offer, the player failed
}

// ── Fill the window (2026-10-20, the user's ask: a "windowed fullscreen") ──
// The video fills the browser's window, the hint strip a slim black bar above it with ✕ Exit, without the screen's full screen (YouTube's own
// button). A body class restyles in place: the iframe is never moved in the DOM (that reloads the player), so the video keeps its place and
// sound. Nothing covers the video (a phone starts one only on a tap on the video itself). Ways out: the button, Esc, Back (one history entry,
// the sheets' pattern), and on its own whenever draw() hides the button; every way but Back goes through history.back() while the top entry
// is ours, so entries never pile up. Not remembered: every load starts in the normal layout.
const fillBtn = document.getElementById('fill');
const stripEl = document.querySelector('.yt-strip');
const messageEl = document.getElementById('message');
let windowed = false;
let windowedScroll = 0;
let backPending = false;

function canFill() { return owner && loaded && !(active.needsApi && apiFailed); }

function filledEntry() { return !!(history.state && history.state.filled); }

// The bar's height: the strip's, and the message's while it shows (a sentence said while filled is seen). The CSSOM, not a style attribute:
// the page's CSP refuses inline styles but not this.
function measureBar() {
  if (!windowed) return;
  const strip = stripEl.offsetHeight;
  const message = messageEl.classList.contains('hidden') ? 0 : messageEl.offsetHeight;
  document.body.style.setProperty('--yt-strip', strip + 'px');
  document.body.style.setProperty('--yt-bar', (strip + message) + 'px');
}

if (typeof ResizeObserver === 'function') {
  const bar = new ResizeObserver(measureBar);
  bar.observe(stripEl);
  bar.observe(messageEl);
}

// pushed: false when Forward came back to our entry (it is there already).
function enterWindowed(pushed) {
  if (windowed || backPending || !canFill()) return;
  windowed = true;
  windowedScroll = window.scrollY;
  if (pushed !== false) history.pushState({ filled: true }, '');
  document.body.classList.add('yt-windowed');
  measureBar();
  fillBtn.textContent = words.exitWindowed;
  fillBtn.focus();   // Enter or Esc acts at once, and a screen reader hears the change
}

// popped: Back itself, the entry gone already.
function leaveWindowed(popped) {
  if (!windowed) return;
  windowed = false;
  document.body.classList.remove('yt-windowed');
  document.body.style.removeProperty('--yt-strip');
  document.body.style.removeProperty('--yt-bar');
  window.scrollTo(0, windowedScroll);   // the hidden content had dropped it to 0
  if (words) fillBtn.textContent = words.windowed;
  if (!popped && filledEntry()) {
    backPending = true;
    history.back();
  }
}

fillBtn.addEventListener('click', () => { if (windowed) leaveWindowed(); else enterWindowed(); });

document.addEventListener('keydown', e => {
  // YouTube's own full screen takes Esc first (the browser's); inside the video's frame the keys are YouTube's.
  if (e.key === 'Escape' && !Neon.composingKey(e) && windowed && !document.fullscreenElement) {
    e.preventDefault();
    leaveWindowed();
  }
});

window.addEventListener('popstate', () => {
  backPending = false;
  const filled = filledEntry();
  if (windowed && !filled) leaveWindowed(true);
  else if (!windowed && filled) {
    if (canFill()) enterWindowed(false); else history.replaceState(null, '');
  }
});

// A reload starts in the normal layout, so an entry of ours left on top goes (the chat page's rule).
if (filledEntry()) history.replaceState(null, '');

// The offer resumed on this page: the app told first (its player switches here), then the page's own load.
async function resume(o) {
  offer = null;
  loaded = true;
  tapHint = '';
  dropPlayNote();
  Neon.say('');
  draw();
  await report({ ev: 'resumed' });
  if (o.file) {
    // The level it was left at (2026-11-13): the page builds this load itself, the app's snapshot gone with the reload.
    dispatchLoad({ cmd: 'load', file: o.file, src: o.src, name: o.name, start: o.start || 0, autoplay: true, volume: o.volume, muted: o.muted });
    return;
  }
  dispatchLoad({ cmd: 'load', id: o.videoId || undefined, list: o.playlistId || undefined, index: o.entry || 0, start: o.start || 0, autoplay: true });
}

// Back on a stream with a video still in the player (2026-12-26, the last-10 review's #77). The app follows it: nothing to do. It let go of it after a
// long gap, its place the Resume offer: still playing that one, it goes on, the app told as a Resume tells it. Anything else (another page plays,
// the video was closed or paused, another one's offer) stops here, with Play here or Resume where there is one. A playlist is told by its own id
// (2026-12-27, the last-10 review's #7): it may have gone on to its next video meanwhile, and the offer names the one before.
function backAgain(open) {
  if (owner && open) return;
  const same = !!offer && (active.isFile ? offer.file === currentToken
    : !offer.file && (offer.playlistId ? offer.playlistId === playingList : !!offer.videoId && offer.videoId === playingId));
  if (owner && playing && same) {
    offer = null;
    report({ ev: 'resumed' });
    return;
  }
  loaded = false;
  tapHint = '';
  stopPlayer();
  setPlaying(false);
}

// claim: a fresh id per Play here tap (later on 2026-10-16), so the browser's own reconnect to the same URL never claims again.
function connect(claim) {
  if (source) source.close();
  renamed = false;
  const url = '/api/youtube/events?page=' + encodeURIComponent(page) + '&load=' + encodeURIComponent(load)
    + '&visible=' + (visible() ? '1' : '0') + (claim ? '&claim=' + encodeURIComponent(claim) : '');
  source = new EventSource(url);
  source.onopen = () => { Neon.connected(true); seen(false); };
  source.onerror = () => {
    Neon.connected(false);
    // The browser's own reconnect would ask under the old id, a duplicate again, and lose the video. One under the new id takes its place now, not as
    // the hello came: a video on its way down that first stream would have been lost with it.
    if (renamed) { connect(null); return; }
    if (source.readyState !== EventSource.CLOSED) return;   // the browser reconnects by itself
    // Closed for good (a 404 when the tab went off, a 400): the pulse says whether to leave or try again.
    Neon.get('/api/pulse').then(r => {
      if (r.ok && r.json && r.json.youTubeTab !== true) { Neon.leave(); return; }
      setTimeout(() => connect(null), 2000);
    });
  };
  source.addEventListener('hello', async ev => {
    const h = JSON.parse(ev.data);
    const first = !hello;
    hello = true;
    if (h.page && IdShape.test(h.page) && h.page !== page) {
      page = h.page;   // a duplicated tab: its own id from now on
      renamed = true;
      try { sessionStorage.setItem(PageKey, page); } catch { /* private mode */ }
    }
    words = h.words;
    owner = !!h.owner;
    offer = h.resume || null;
    apiWaitMs = h.apiWaitMs || apiWaitMs;
    if (first) {
      clearTimeout(apiTimer);
      apiTimer = setTimeout(apiCheck, apiWaitMs);
    }
    if (!first && !h.play && loaded) backAgain(!!h.open);
    draw();
    drawSaved();
    // This script ran anew: a player the app thought open here is gone, unless it is the one just given this script's video (its load).
    if (first && owner) await report({ ev: 'page', load });
    // Play here took the video with it: it resumes here at once.
    if (h.play && h.resume && owner) await resume(h.resume);
  });
  source.addEventListener('load', ev => {
    loaded = true;
    offer = null;
    tapHint = '';
    const m = JSON.parse(ev.data);
    unsayFile();
    dispatchLoad(m);
    draw();
    if (apiFailed && !m.file) report({ ev: 'failed', reason: 'api' });
  });
  source.addEventListener('cmd', ev => { const m = JSON.parse(ev.data); (active.player || core).onMessage(m); });
  // The loaded video's chapters; a list for another video (a late answer) is dropped.
  source.addEventListener('chapters', ev => {
    const c = JSON.parse(ev.data);
    if (!c || !Array.isArray(c.chapters) || active.isFile || (playingId && c.videoId !== playingId)) return;
    chapters = c;
    drawChapters();
  });
  source.addEventListener('owner', ev => {
    const o = JSON.parse(ev.data);
    owner = !!o.owner;
    offer = o.resume || null;   // the offer in force now; one learned in an earlier hello may have gone since
    draw();
  });
  // An offer, or (2026-11-13) null when the app dropped it: a closed video, a profile switch, its age. A null only clears the button.
  source.addEventListener('resume', ev => {
    const o = JSON.parse(ev.data);
    offer = o || null;
    if (o) loaded = false;
    draw();
  });
  // Another page took the player (later on 2026-10-16: stopped, not paused, so no paused player here looks live).
  source.addEventListener('taken', () => {
    owner = false;
    loaded = false;
    tapHint = '';
    stopPlayer();
    setPlaying(false);
    draw();
  });
  source.addEventListener('close', () => {
    loaded = false;
    tapHint = '';
    stopPlayer();
    dropPlayNote();
    setPlaying(false);
    Neon.say(words ? words.closed : '');
    draw();
  });
}

playHereBtn.addEventListener('click', () => { dropPlayNote(); Neon.say(''); connect(newId()); });

resumeBtn.addEventListener('click', () => { if (offer) resume(offer); });

// ── The saved videos (later on 2026-10-16, the user's ask: /youtube list under the player) ──

const savedEl = document.getElementById('saved');
const savedSave = document.getElementById('saved-save');
const savedSaveList = document.getElementById('saved-save-list');
const savedClear = document.getElementById('saved-clear');
const savedFilter = document.getElementById('saved-filter');
Neon.filterLine(savedFilter);
const savedNote = document.getElementById('saved-note');
const savedList = document.getElementById('saved-list');
const openRows = new Set();   // the ids whose details are open, kept across redraws
let saved = null;

async function readSaved(stale) {
  const r = await Neon.get('/api/youtube/saved', true, stale);
  if (r.ok && r.json) {
    saved = r.json;
    drawSaved();
  }
  savedPoller.every(saved && saved.looking ? 1000 : 4000);
}

const savedPoller = Neon.poll(readSaved, 4000);

// The PC's filter: the title, or the channel and the id, case-folded.
function matches(filter, v) {
  if (!filter) return true;
  const f = filter.toLocaleLowerCase();
  return (v.title || '').toLocaleLowerCase().includes(f) || ((v.channel || '') + ' ' + v.id).toLocaleLowerCase().includes(f);
}

async function change(path, body) {
  const r = await Neon.post(path, body);
  Neon.say(r.ok ? (r.message || '') : (r.message || ''));
  savedPoller.now();
  return r;
}

async function playSaved(v) {
  const r = await Neon.post('/api/youtube/saved/play', { page, id: v.id });
  dropPlayNote();
  Neon.say(r.message || '');
  // A played video's sentence fades once it plays (2026-10-20); a refusal stays until something else is said.
  if (r.ok && r.message) {
    playNote = r.message;
    if (playing) notePlaying();
  }
  if (r.ok && frameEl && frameEl.scrollIntoView) frameEl.scrollIntoView({ behavior: 'smooth', block: 'start' });
  savedPoller.now();
}

function iconButton(cls, glyph, label) {
  const b = Neon.el('button', cls, glyph);
  b.type = 'button';
  b.setAttribute('aria-label', label);
  b.title = label;
  return b;
}

function savedRow(v, sw, moving) {
  const li = Neon.el('li', 'yt-row' + (v.done ? ' yt-watched' : ''));
  li.dataset.id = v.id;
  const main = Neon.el('div', 'yt-row-main');
  const play = Neon.el('button', 'yt-play');
  play.type = 'button';
  play.setAttribute('aria-label', v.title || v.id);
  // A saved playlist (2026-11-08): the thumbnail of the video it was left on, else the list's own thumbnail, or a tile with its mark (the
  // words' playlistMark) with neither known. A null thumb arrives as a missing field, so the test is falsy, never === null.
  if (v.playlist && !v.thumb) {
    play.appendChild(Neon.el('span', 'yt-thumb yt-list-tile', sw.playlistMark));
  } else {
    const thumb = Neon.el('img', 'yt-thumb');
    thumb.alt = '';
    thumb.loading = 'lazy';
    thumb.addEventListener('error', () => { thumb.classList.add('hidden'); });
    thumb.src = 'https://i.ytimg.com/vi/' + encodeURIComponent(v.playlist ? v.thumb : v.id) + '/mqdefault.jpg';
    play.appendChild(thumb);
  }
  const text = Neon.el('span', 'yt-text');
  text.appendChild(Neon.el('span', 'yt-title', (v.playlist ? sw.playlistMark + ' ' : '') + (v.title || v.id)));
  if (v.channel) text.appendChild(Neon.el('span', 'yt-channel', v.channel));
  text.appendChild(Neon.el('span', 'yt-place', v.place));
  play.appendChild(text);
  play.addEventListener('click', () => playSaved(v));
  main.appendChild(play);
  const open = openRows.has(v.id);
  const more = iconButton('yt-more', '⋯', sw.details);
  more.setAttribute('aria-expanded', open ? 'true' : 'false');
  main.appendChild(more);
  li.appendChild(main);

  const details = Neon.el('div', 'yt-details' + (open ? '' : ' hidden'));
  details.appendChild(Neon.el('p', 'yt-heading', v.heading));
  details.appendChild(Neon.el('p', 'yt-facts', v.details));
  const moves = Neon.el('div', 'yt-moves');
  if (moving) {
    for (const [to, glyph, label] of [['up', '▲', sw.moveUp], ['down', '▼', sw.moveDown], ['top', '⤒', sw.moveTop], ['bottom', '⤓', sw.moveBottom]]) {
      const b = iconButton('yt-move', glyph, label);
      b.addEventListener('click', () => change('/api/youtube/saved/move', { id: v.id, to }));
      moves.appendChild(b);
    }
  }
  // Watched or not, and back to the start (2027-01-01): in words, which a ✓ alone wouldn't say; there with a filter typed too, unlike the moves.
  for (const [to, label] of [[v.watched ? 'unwatched' : 'watched', v.watched ? sw.notWatched : sw.watched], ['start', sw.rewind]]) {
    const b = Neon.el('button', 'yt-mark', label);
    b.type = 'button';
    b.addEventListener('click', () => change('/api/youtube/saved/mark', { id: v.id, to }));
    moves.appendChild(b);
  }
  const del = iconButton('yt-delete', '🗑️', sw.delete);
  Neon.armTwice(del, Neon.paintArmed(del, on => on ? sw.deleteArmed : sw.delete), () => change('/api/youtube/saved/remove', { id: v.id }));
  moves.appendChild(del);
  details.appendChild(moves);
  li.appendChild(details);
  more.addEventListener('click', () => {
    const now = details.classList.toggle('hidden') === false;
    if (now) openRows.add(v.id); else openRows.delete(v.id);
    more.setAttribute('aria-expanded', now ? 'true' : 'false');
  });
  return li;
}

// The rows as they should stand, each one's element kept while what it was drawn from is the same (2026-12-26, the last-10 review's #73: a playing
// video's place, saved every 15 s, redrew them all, an armed 🗑️ and the keyboard's place lost).
const rowsDrawn = new Map();   // id → { key, node }

function placeRows(shown, sw, moving) {
  const ids = new Set();
  shown.forEach((v, i) => {
    ids.add(v.id);
    const key = JSON.stringify([v, moving, sw]);
    let drawn = rowsDrawn.get(v.id);
    if (!drawn || drawn.key !== key) {
      const node = savedRow(v, sw, moving);
      node.querySelectorAll('button').forEach((b, n) => { b.dataset.focus = v.id + ':' + n; });
      if (drawn) drawn.node.replaceWith(node);
      drawn = { key, node };
      rowsDrawn.set(v.id, drawn);
    }
    if (savedList.children[i] !== drawn.node) savedList.insertBefore(drawn.node, savedList.children[i] || null);
  });
  for (const [id, drawn] of rowsDrawn) {
    if (!ids.has(id)) { drawn.node.remove(); rowsDrawn.delete(id); }
  }
}

function drawSaved() {
  if (!words || !words.saved || !saved) return;
  const sw = words.saved;
  savedEl.classList.remove('hidden');
  savedFilter.placeholder = saved.filter;   // how many it goes over
  savedFilter.setAttribute('aria-label', saved.filter);
  savedFilter.classList.toggle('hidden', saved.items.length === 0);

  // Over the player: ☆ for a playing video not saved, ★ Saved (disabled) once it is; nothing with none open.
  const p = saved.playing;
  const list = !!(p && p.playlistId);
  savedSaveList.classList.toggle('hidden', !list);   // first: the keyboard goes there from a ☆ that turns off (2026-12-28, the last-10 review's #67)
  if (!(list && p.listSaved)) savedSaveList.disabled = false;
  savedSave.textContent = p && p.saved ? sw.saved : sw.savePlaying;
  Neon.turnOff(savedSave, !!(p && p.saved), savedSaveList, fillBtn);
  savedSave.classList.toggle('hidden', !p);
  savedSave.setAttribute('aria-label', savedSave.textContent);
  savedSave.title = savedSave.textContent;

  // The playlist's ☆ (2026-11-08): only while a playlist plays; ★ (disabled) once it is saved.
  savedSaveList.textContent = list && p.listSaved ? sw.listSaved : sw.saveList;
  Neon.turnOff(savedSaveList, !!(list && p.listSaved), savedSave, fillBtn);
  savedSaveList.setAttribute('aria-label', savedSaveList.textContent);
  savedSaveList.title = savedSaveList.textContent;

  const filter = savedFilter.value.trim();
  // Clear all, under the rows; not while the filter hides some of what it would take.
  savedClear.classList.toggle('hidden', saved.items.length === 0 || !!filter);
  if (savedClear.classList.contains('armed')) { if (filter) Neon.disarm(); } else paintClear(false);

  const shown = saved.items.filter(v => matches(filter, v));
  Neon.keepFocus(savedList, () => placeRows(shown, sw, !filter));
  const note = saved.items.length === 0 ? saved.empty
    : shown.length === 0 ? sw.noMatch.replace('{0}', () => filter)
    : saved.looking ? sw.looking
    : '';
  savedNote.textContent = note;
  savedNote.classList.toggle('hidden', !note);
}

// As Shopping's Clear ticked: two short words while armed, the whole sentence for a screen reader, the button as wide as it was.
function paintClear(on) {
  Neon.holdWidth(savedClear, on);
  savedClear.classList.toggle('armed', on);
  const sw = words && words.saved;
  const text = sw ? (on ? sw.clearArmed : sw.clearAll) : '';
  savedClear.textContent = on && sw ? sw.clearAgain : text;
  savedClear.setAttribute('aria-label', text);
  savedClear.title = text;
}

Neon.armTwice(savedClear, paintClear, () => change('/api/youtube/saved/clear', {}));
savedSave.addEventListener('click', () => change('/api/youtube/saved/save', {}));
savedSaveList.addEventListener('click', () => change('/api/youtube/saved/save-list', {}));
savedFilter.addEventListener('input', drawSaved);

connect(null);

// The tabs, the theme, the files' tag and the Chat badge, as on Shopping.
Neon.pollPulse();

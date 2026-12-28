// NeonSidekick's Web UI, what every page shares (2026-10-15): the element maker, the sentence under the page, the JSON post (the header no
// cross-site form can send; a 401 signs in again, a 429's sentence is the app's), the connection dot, the poll that rests while the page is
// hidden, the self-reload after an upgrade (once per tag), the Chat badge on the other tabs and the theme's re-link. Loaded first, before the
// page's own script; nothing here runs on its own but the theme's and the badge's wiring the page asks for. Later on 2026-10-15: the tabs on
// (a tab exists only while its controls are on at the PC), so the nav hides the others and a page whose tab went off goes to /. 2026-10-16: the
// Video tab (on only while the PC says so: Web UI › Video since later that day), and the jump to it while a video waits (watch).
// Later on 2026-10-16: post's keepalive (a page leaving still says so) and the two-tap buttons (armTwice), shared by Chat's sheet and the
// Video tab's saved list. 2026-10-27: the picture read (picture), for the Home tab's camera stills.
'use strict';

const Neon = (() => {
  const messageEl = document.getElementById('message');
  const dotEl = document.getElementById('dot');
  let assetsTag = null;

  function el(tag, cls, text) {
    const e = document.createElement(tag);
    if (cls) e.className = cls;
    if (text !== undefined && text !== null) e.textContent = text;
    return e;
  }

  // A sentence under the page, with buttons the app offered (a refused command's Send as a message, a filled draft's Undo).
  function say(text, actions) {
    if (!messageEl) return;
    messageEl.replaceChildren(document.createTextNode(text || ''));
    for (const a of actions || []) {
      const b = el('button', 'inline', a.label);
      b.type = 'button';
      b.addEventListener('click', () => { say(''); a.run(); });
      messageEl.appendChild(b);
    }
    messageEl.classList.toggle('hidden', !text);
  }

  // The last button on that line now, null with none: a page can tell later whether its own still stands there.
  function lastButton() {
    return messageEl ? messageEl.querySelector('button:last-of-type') : null;
  }

  // A JSON post the app takes from its own page only. The answer: ok, the status, the app's sentence, and the body for what else it carries.
  // options.keepalive (later on 2026-10-16): the post outlives the page (a Video tab saying it is hidden as it goes).
  async function post(path, body, options) {
    try {
      const r = await fetch(path, {
        method: 'POST',
        credentials: 'same-origin',
        headers: { 'Content-Type': 'application/json', 'X-Neon': '1' },
        body: JSON.stringify(body || {}),
        keepalive: !!(options && options.keepalive),
      });
      let j = null;
      try { j = await r.json(); } catch { /* none */ }
      if (r.status === 401) location.reload();
      if (r.status === 404 && j && j.tabOff) leave();
      return { ok: r.ok, status: r.status, message: j && j.message, asText: !!(j && j.asText), use: j && j.use, json: j, retryAfter: Number(r.headers.get('Retry-After')) || null };
    } catch {
      return { ok: false, status: 0, message: 'The app could not be reached.' };
    }
  }

  // A JSON read: the body, null for a 304 (nothing new) or a failure; a 401 signs in again. The ETag is kept per path for the next ask.
  const etags = new Map();
  // An ETag is kept only for a body that arrived whole (2026-12-26, the last-10 review's #69: a 304 for one cut off halfway left the page on the old
  // view), and never for an answer the page has no use for (stale() true once it is in: {stale}, which draws nothing).
  async function get(path, useEtag, stale) {
    try {
      const headers = {};
      if (useEtag && etags.has(path)) headers['If-None-Match'] = etags.get(path);
      const r = await fetch(path, { credentials: 'same-origin', cache: 'no-store', headers });
      if (r.status === 401) { location.reload(); return { ok: false, status: 401 }; }
      connected(r.ok || r.status === 304);
      if (r.status === 304) return stale && stale() ? { ok: false, status: 0, json: null, stale: true } : { ok: true, status: 304, json: null };
      let j = null;
      let whole = true;
      try { j = await r.json(); } catch { whole = false; }
      if (r.status === 404 && j && j.tabOff) leave();
      if (stale && stale()) return { ok: false, status: 0, json: null, stale: true };
      if (r.ok && !whole) return { ok: false, status: 0, json: null };
      if (useEtag && r.ok && r.headers.get('ETag')) etags.set(path, r.headers.get('ETag'));
      return { ok: r.ok, status: r.status, json: j };
    } catch {
      connected(false);
      return { ok: false, status: 0, json: null };
    }
  }

  // A picture only the page's own script may ask for (2026-10-27, a camera's still): sent with the header no planted <img> can send, and
  // handed back as a data: URL, which the page's policy lets in (img-src 'self' data:). The answer: ok, the status, the picture or the app's
  // sentence, a 429's wait in seconds; aborted when the signal ended it. Any answer from the app lights the dot: a camera that failed is
  // Home Assistant's trouble, not the connection's.
  async function picture(path, signal) {
    try {
      const r = await fetch(path, { credentials: 'same-origin', cache: 'no-store', headers: { 'X-Neon': '1' }, signal });
      if (r.status === 401) { location.reload(); return { ok: false, status: 401 }; }
      connected(true);
      if (r.ok) {
        const blob = await r.blob();
        const dataUrl = await new Promise((resolve, reject) => {
          const reader = new FileReader();
          reader.onload = () => resolve(reader.result);
          reader.onerror = () => reject(reader.error);
          reader.readAsDataURL(blob);
        });
        return { ok: true, status: r.status, dataUrl };
      }
      let j = null;
      try { j = await r.json(); } catch { /* none */ }
      if (r.status === 404 && j && j.tabOff) leave();
      return { ok: false, status: r.status, message: j && j.message, retryAfter: Number(r.headers.get('Retry-After')) || null };
    } catch (e) {
      if (signal && signal.aborted) return { ok: false, status: 0, aborted: true };
      connected(false);
      return { ok: false, status: 0, message: 'The app could not be reached.' };
    }
  }

  // ── Ids and bytes (2026-11-13, the webui-voice plan) ──
  // A page, run or listen id the app takes (WebVideoPlayer.IsId): 16 random bytes, base64url. Chat's send ids stay its own newId.
  const idShape = /^[A-Za-z0-9_-]{16,64}$/;

  function id() {
    const b = new Uint8Array(16);
    crypto.getRandomValues(b);
    return btoa(String.fromCharCode(...b)).replace(/=+$/, '').replace(/\+/g, '-').replace(/\//g, '_');
  }

  // A binary read (a reply's audio clip): picture()'s rules, the bytes as an ArrayBuffer.
  async function bytes(path, signal) {
    try {
      const r = await fetch(path, { credentials: 'same-origin', cache: 'no-store', headers: { 'X-Neon': '1' }, signal });
      if (r.status === 401) { location.reload(); return { ok: false, status: 401 }; }
      connected(true);
      if (r.ok) return { ok: true, status: r.status, buffer: await r.arrayBuffer() };
      let j = null;
      try { j = await r.json(); } catch { /* none */ }
      if (r.status === 404 && j && j.tabOff) leave();
      return { ok: false, status: r.status, message: j && j.message, retryAfter: Number(r.headers.get('Retry-After')) || null };
    } catch (e) {
      if (signal && signal.aborted) return { ok: false, status: 0, aborted: true };
      connected(false);
      return { ok: false, status: 0, message: 'The app could not be reached.' };
    }
  }

  // ── Two-tap buttons (later on 2026-10-16, moved here from Chat's sheet) ──
  // A 🗑️ or clear all: the first tap arms it (red, its label says so) for 3 s, the second acts. One armed at a time on the page.
  let armedNow = null;   // { button, timer, paint }

  function disarm() {
    if (!armedNow) return;
    clearTimeout(armedNow.timer);
    const was = armedNow;
    armedNow = null;
    was.paint(false);
  }

  function armed() { return !!armedNow; }

  // Holding Enter clicks a button over and over (2026-12-28, the last-10 review's #51: the first tap armed it and the second, a moment later, deleted).
  // Only where one press must be one: Shopping's held − and + go on counting. A click carries no mark of it, so its keydown is stopped.
  function pressOnce(button) {
    button.addEventListener('keydown', ev => { if (ev.repeat && (ev.key === 'Enter' || ev.key === ' ')) ev.preventDefault(); });
  }

  function armTwice(button, paint, act) {
    paint(false);
    pressOnce(button);
    button.addEventListener('click', ev => {
      ev.stopPropagation();
      if (armedNow && armedNow.button === button) {
        disarm();
        act();
        return;
      }
      disarm();
      armedNow = { button, paint, timer: setTimeout(disarm, 3000) };
      paint(true);
    });
  }

  // The usual paint: the armed class, and the label (aria-label and title) from label(on).
  function paintArmed(button, label) {
    return on => {
      button.classList.toggle('armed', on);
      const text = label(on);
      button.setAttribute('aria-label', text);
      button.title = text;
    };
  }

  // An armed button whose words are shorter keeps the width it had (2026-12-27: Clear ticked, Clear all), so the second tap lands where the first did.
  // Called before the words change. The CSSOM, as youtube.js's measureBar: the page's policy refuses a style attribute, not this.
  function holdWidth(button, on) {
    button.style.minWidth = on ? button.getBoundingClientRect().width + 'px' : '';
  }

  // ── The filters (2026-12-27, the user's pick: the draft line's look on all five) ──
  // The input put between 🔍 and ✕ in a .filter-line (app.css), in its place when it is on the page; the line is returned. ✕ empties it as the user's
  // own keys would (its input event, so the page's handler redraws) and leaves the keyboard in it: its pointerdown is stopped, or a phone's would go
  // down and up. In place of the browser's own ✕, and like it no Tab stop and nothing a screen reader hears.
  function filterLine(input) {
    const line = el('div', 'filter-line');
    if (!input.placeholder) input.placeholder = ' ';   // :placeholder-shown says it is empty, before its words are in too
    if (input.parentNode) input.replaceWith(line);
    const mark = el('span', 'filter-mark', '🔍');
    mark.setAttribute('aria-hidden', 'true');
    const clear = el('button', 'filter-clear', '✕');
    clear.type = 'button';
    clear.tabIndex = -1;
    clear.setAttribute('aria-hidden', 'true');
    clear.addEventListener('pointerdown', ev => ev.preventDefault());
    clear.addEventListener('click', () => {
      input.value = '';
      input.dispatchEvent(new Event('input', { bubbles: true }));
      input.focus({ preventScroll: true });
    });
    line.append(mark, input, clear);
    return line;
  }

  // ── Typing (2026-12-26, the last-10 review) ──
  // A key an input method takes: Enter there accepts its word, the arrows walk its list. Safari ends the composition ahead of the key that
  // accepted it, so keyCode 229 alone marks that one (#49).
  function composingKey(ev) { return ev.isComposing || ev.keyCode === 229; }
  function enter(ev) { return ev.key === 'Enter' && !composingKey(ev); }

  // A box whose text goes out (#40, #71, #82). Called before the send's first wait; what it returns is called with whether the text went, and then
  // takes it out of the box, and only it: what was typed after it meanwhile stays, as does a hand-back that landed above it. A box that stopped
  // holding the text in between is left alone, another one that starts with the same words above all (2026-12-27, the last-10 review's #20: of "milk"
  // sent and "milkshake" typed after it, "shake" was left), unless it holds just that text at the end: walked away from and back to with the
  // arrows. True when it was taken. The caret keeps its place in what stays; set only while the box has the keyboard, since Safari focuses a box
  // whose selection is set.
  const goingOut = new Set();

  function sending(box, sent) {
    function place() {
      const now = box.value;
      if (!sent) return null;
      if (now.startsWith(sent)) {
        let to = sent.length;
        while (to < now.length && /\s/.test(now[to])) to++;
        return [0, to];
      }
      return now.endsWith('\n' + sent) ? [now.length - sent.length - 1, now.length] : null;
    }
    let stood = !!place();
    const one = { box, look() { if (!place()) stood = false; } };
    box.addEventListener('input', one.look);
    goingOut.add(one);
    return went => {
      box.removeEventListener('input', one.look);
      goingOut.delete(one);
      const cut = went && (stood || box.value === sent) ? place() : null;
      if (!cut) return false;
      const [from, to] = cut;
      const now = box.value;
      const at = box.selectionStart;
      const end = box.selectionEnd;
      const moved = n => n <= from ? n : n >= to ? n - (to - from) : from;
      box.value = now.slice(0, from) + now.slice(to);
      if (document.activeElement === box) box.setSelectionRange(moved(at), moved(end));
      return true;
    };
  }

  // The script changed the box: no input event tells sending of it.
  function boxChanged(box) {
    for (const one of goingOut) if (one.box === box) one.look();
  }

  // ── A redraw that keeps the keyboard (2026-12-26, the last-10 review's #46, #54, #61, #73 and #88) ──
  // redraw() replaces rows under root; the focus then goes to the element with the key of the one that had it (keyOf, else its data-focus), or to
  // what fallback(key) names. Nothing moves when the focused element lived through the redraw, or none was in root. Never scrolls under the finger.
  // A text box holding the same words gets its caret back too (2026-12-27, the last-10 review's #27).
  function keepFocus(root, redraw, fallback, keyOf = e => e.dataset.focus) {
    const had = root.contains(document.activeElement) ? document.activeElement : null;
    const key = had ? keyOf(had) || null : null;
    const typed = had && 'value' in had ? had.value : null;
    const caret = had && typeof had.selectionStart === 'number' ? [had.selectionStart, had.selectionEnd] : null;   // null in a box that holds no text
    const result = redraw();
    const at = document.activeElement;
    if (!had || (at && at !== document.body)) return result;   // it lived through the redraw, or the redraw placed the focus itself
    const again = key ? [...root.querySelectorAll('button, input, textarea, select, a, summary, [tabindex]')].find(e => keyOf(e) === key && !e.disabled) : null;
    if (again) again.focus({ preventScroll: true });
    if (again && document.activeElement === again) {
      if (caret && again.value === typed) again.setSelectionRange(caret[0], caret[1]);
      return result;
    }
    // One a filter hides takes no focus.
    const to = fallback ? fallback(key) : null;
    if (to) to.focus({ preventScroll: true });
    return result;
  }

  // ── The keyboard's place (2026-12-28, the last-10 review's #31 and #54) ──
  // Whether the last press was a key's: the keyboard's place matters to its user alone. After a mouse's click nothing is given back, and the next letter
  // typed goes to Chat's message box, as it did.
  let byKey = false;
  document.addEventListener('keydown', () => { byKey = true; }, true);
  document.addEventListener('pointerdown', () => { byKey = false; }, true);

  // A control switched off while its post is out drops the keyboard to the page's body. Called before it goes off; what it returns gives the keyboard
  // back once the control is on again, or to the one named.
  function busy(control) {
    const had = byKey && !!control && document.activeElement === control;
    return other => {
      const now = document.activeElement;
      if (!had || (now && now !== document.body && now !== control)) return;
      (other || control).focus({ preventScroll: true });
    };
  }

  // A button that goes off for good hands the keyboard to the first of the others that can take it (2026-12-28, the last-10 review's #67).
  function turnOff(button, off, ...others) {
    if (off && document.activeElement === button) {
      const to = others.find(e => e && !e.disabled && e.getClientRects().length);
      if (to) to.focus({ preventScroll: true });
    }
    button.disabled = off;
  }

  // Who opened a sheet: called as it opens, and what it returns with the sheet just before it hides. The keyboard, when it is inside, goes back to the
  // opener itself, or to the one drawn in its place since (its data-focus, else its id). Never to a text box: a phone's keyboard would come up. Only when both presses were a key's, as busy(): a mouse's next
  // typed letter goes to Chat's message box, and a focused picture swallowed it.
  function opener() {
    const at = document.activeElement;
    const had = byKey && at && at !== document.body && !/^(INPUT|TEXTAREA)$/.test(at.tagName) ? at : null;
    const key = had && had.dataset.focus;
    const id = had && had.id;
    return root => {
      if (!had || !byKey || !root.contains(document.activeElement)) return;
      const to = had.isConnected ? had
        : key ? [...document.querySelectorAll('[data-focus]')].find(e => e.dataset.focus === key)
          : id ? document.getElementById(id) : null;
      if (to) to.focus({ preventScroll: true });
    };
  }

  // Reads of one thing that can overtake each other on a slow link (2026-12-28, the last-10 review's #26, #32, #35): start() numbers one and returns its
  // stale(), Neon.get's; past() makes every read under way an old one, for a change the page has just made itself.
  function newest() {
    let last = 0;
    return {
      start() {
        const mine = ++last;
        return () => mine !== last;
      },
      past() { last++; },
    };
  }

  // ── The tabs (later on 2026-10-15) ──  // Each tab exists only while its controls are on at the PC: the nav shows the ones on, and a page whose own tab went off (its body's
  // data-tab) goes to /, which the server sends on to a tab that is on. The nav starts hidden so a link to a tab that is off never flashes;
  // it shows once the tabs are known, or after 2 seconds whatever happens, so a page that can't reach the PC still has its links.
  let leaving = false;
  function leave() {
    if (leaving) return;
    leaving = true;
    location.replace('/');
  }

  function navReady() {
    const nav = document.querySelector('header.top nav');
    if (nav) nav.classList.add('ready');
  }
  setTimeout(navReady, 2000);

  function tabOf(href) {
    return href === '/' ? 'chat' : href === '/home' ? 'home' : href === '/shopping' ? 'shopping' : href === '/video' ? 'youtube' : null;
  }

  // True when the page leaves (its own tab is off), so the caller draws nothing more. YouTube is on only when the PC says it is (=== true), so a
  // page from before it, or a pulse that says nothing of it, never shows the link; the other three are on unless === false.
  function tabs(chat, home, shopping, youtube) {
    const on = { chat: chat !== false, home: home !== false, shopping: shopping !== false, youtube: youtube === true };
    for (const a of document.querySelectorAll('header.top nav a')) {
      const tab = tabOf(a.getAttribute('href'));
      if (tab) a.classList.toggle('hidden', !on[tab]);
    }
    labelMenu();
    navReady();
    const here = document.body.dataset.tab;
    if (here && on[here] === false) {
      leave();
      return true;
    }
    return false;
  }

  // ── The tab menu (2026-10-16, the user's pick) ──
  // Chat stays a link (it carries the busy dot and the questions' badge); Home, Shopping and YouTube sit behind one button, with ℹ️ About last
  // (2026-11-08: no tab, so the menu never empties and is never hidden), ☰ on Chat and the open page's glyph and name with ▾ on the others, so a phone's header keeps the profile's name readable. Wired as this script loads, never
  // only from tabs(): a page that can't reach the PC still gets its nav after navReady's 2 s, and its menu must work then too. It closes on a
  // pick, a press outside (pointerdown: iOS fires no click on a tap over the transcript), Esc (focus back on the button) or a scroll; ↑/↓ walk
  // it while open. Its keys act only while it is open, so the draft's history walk, the dropdown and the sheet's Esc are untouched otherwise.
  const tabMenu = document.querySelector('header.top .tab-menu');
  const tabMenuButton = tabMenu && tabMenu.querySelector('.tab-menu-button');
  const tabMenuList = tabMenu && tabMenu.querySelector('.tab-menu-list');

  function menuItems() {
    return tabMenuList ? [...tabMenuList.querySelectorAll('a')].filter(a => !a.classList.contains('hidden')) : [];
  }

  function menuOpen() {
    return !!tabMenuList && !tabMenuList.classList.contains('hidden');
  }

  function labelMenu() {
    if (!tabMenuButton) return;
    const here = tabMenuList.querySelector('a.here');
    tabMenuButton.textContent = here ? here.textContent + ' ▾' : '☰';
    tabMenuButton.classList.toggle('here', !!here);
    const names = menuItems().map(a => a.textContent.replace(/^\S+\s+/u, ''));
    const label = 'Menu: ' + names.join(', ');   // 2026-11-08: Menu, not Tabs, since About is no tab
    tabMenuButton.setAttribute('aria-label', label);
    tabMenuButton.title = label;
  }

  function pressedOutside(ev) {
    if (!tabMenu.contains(ev.target)) closeMenu(false);
  }

  function scrolled() {
    closeMenu(false);
  }

  function openMenu() {
    tabMenuList.classList.remove('hidden');
    tabMenuButton.setAttribute('aria-expanded', 'true');
    document.addEventListener('pointerdown', pressedOutside, true);
    document.addEventListener('scroll', scrolled, true);
  }

  function closeMenu(focus) {
    if (!menuOpen()) return;
    tabMenuList.classList.add('hidden');
    tabMenuButton.setAttribute('aria-expanded', 'false');
    document.removeEventListener('pointerdown', pressedOutside, true);
    document.removeEventListener('scroll', scrolled, true);
    if (focus) tabMenuButton.focus();
  }

  if (tabMenu) {
    labelMenu();
    tabMenuButton.addEventListener('click', () => { if (menuOpen()) closeMenu(false); else openMenu(); });
    tabMenuList.addEventListener('click', ev => { if (ev.target.closest('a')) closeMenu(false); });
    document.addEventListener('keydown', ev => {
      if (!menuOpen() || composingKey(ev)) return;
      if (ev.key === 'Escape') {
        ev.preventDefault();
        ev.stopPropagation();
        closeMenu(true);
      } else if (ev.key === 'ArrowDown' || ev.key === 'ArrowUp') {
        ev.preventDefault();
        ev.stopPropagation();
        const items = menuItems();
        if (!items.length) return;
        const at = items.indexOf(document.activeElement);
        const step = ev.key === 'ArrowDown' ? 1 : -1;
        items[at < 0 ? (step > 0 ? 0 : items.length - 1) : (at + step + items.length) % items.length].focus();
      }
    }, true);
  }

  // The phone's keyboard over the page's bottom (later on 2026-10-15): an iPhone doesn't shrink the layout viewport for it, so what is fixed
  // to the bottom moves up by this much. Pure, so a test can give it a viewport of its own. A pinch zoom shows less of the page too, and is no keyboard
  // (2026-12-28, the last-10 review's #56): the height counts as it was unzoomed, and where the finger moved the view to doesn't.
  function viewHeight(viewport) { return viewport.height * (viewport.scale || 1); }

  function keyboardInset(innerHeight, viewport) {
    if (!viewport) return 0;
    const zoomed = (viewport.scale || 1) > 1.01;
    return Math.max(0, Math.round(innerHeight - viewHeight(viewport) - (zoomed ? 0 : viewport.offsetTop || 0)));
  }

  function connected(on) {
    if (dotEl) dotEl.classList.toggle('on', !!on);
  }

  // Calls fn now and every ms while the page is visible; a hidden page rests, and is read at once when it shows again. The answer's every()
  // changes the pace (a tap's quick reads), now() reads at once. Over a read under way, now() makes that one stale (fn's argument says so) and
  // another follows it (2026-12-26, the last-10 review's #80: the older answer drew the list as it was before the tap, until the next round).
  function poll(fn, ms) {
    let pace = ms;
    let timer = null;
    let running = false;
    let again = false;
    async function tick() {
      clearTimeout(timer);
      timer = null;
      if (running || document.visibilityState !== 'visible') return;   // the one running sets the timer
      running = true;
      try {
        do {
          again = false;
          await fn(() => again);
        } while (again && document.visibilityState === 'visible');
      } finally {
        // Here, so a round that throws costs that round alone (2026-12-27, the last-10 review's #6: the page then never read again); the console has it.
        running = false;
        clearTimeout(timer);
        timer = setTimeout(tick, pace);
      }
    }
    function now() {
      if (running) again = true; else tick();
    }
    document.addEventListener('visibilitychange', () => { if (document.visibilityState === 'visible') tick(); });
    tick();
    return { now, every(next) { pace = next; if (timer) { clearTimeout(timer); timer = setTimeout(tick, pace); } } };
  }

  // The app serves other files than the ones this page runs (an upgrade while the phone kept the tab): reload, once per tag. True when it
  // reloads, so the caller draws nothing more. beforeReload keeps what the page must (the chat's draft).
  function staleAssets(tag, beforeReload) {
    if (!tag) return false;
    if (assetsTag === null) { assetsTag = tag; return false; }
    if (tag === assetsTag) return false;
    let tried = null;
    try { tried = sessionStorage.getItem('neon.reloaded'); } catch { /* private mode */ }
    if (tried === tag) return false;
    try { sessionStorage.setItem('neon.reloaded', tag); } catch { /* private mode */ }
    if (beforeReload) beforeReload();
    location.reload();
    return true;
  }

  // The theme's sheet re-linked when the PC's theme changes (2026-10-15, E10): the page loaded it plainly, revalidated on each load.
  let themeName = null;
  function theme(name) {
    if (name === undefined || name === null) return;
    if (themeName === null) { themeName = name; return; }
    if (name === themeName) return;
    themeName = name;
    const link = document.getElementById('theme-css');
    if (link) link.href = '/theme.css?v=' + encodeURIComponent(name || 'default');
  }

  // ── A video waiting for the Video tab (2026-10-16) ──
  // Every page jumps to /video while the PC holds a video for it, unless the page says not now (watchBlocked: by default a text field with
  // focus; Chat sets its own: a draft, an ask card, the sheet), when it shows a banner instead, a link to the tab. A page that showed the banner
  // for a waiting video never jumps for that one by itself; a new one (the flag cleared and set again) gets the usual check. A hidden page waits
  // until it shows. The YouTube page itself does nothing.
  const api = {};
  let bannerShown = false;
  let watchWords = null;
  let watchDeferred = false;
  function blockedByDefault() {
    const a = document.activeElement;
    return !!a && (a.tagName === 'TEXTAREA' || a.tagName === 'INPUT' || a.isContentEditable);
  }

  function banner(words) {
    let b = document.getElementById('watch-banner');
    if (!words) { if (b) b.remove(); return; }
    if (!b) {
      b = el('a', 'watch-banner');
      b.id = 'watch-banner';
      b.href = '/video';
      const top = document.querySelector('header.top');
      if (top && top.parentNode) top.parentNode.insertBefore(b, top.nextSibling); else document.body.prepend(b);
    }
    b.textContent = words;
  }

  function watch(words) {
    if (document.body.dataset.tab === 'youtube') return;
    watchWords = words || null;
    if (!watchWords) { bannerShown = false; banner(null); return; }
    if (bannerShown) { banner(watchWords); return; }
    if (document.visibilityState !== 'visible') {
      if (!watchDeferred) {
        watchDeferred = true;
        const shown = () => {
          if (document.visibilityState !== 'visible') return;
          document.removeEventListener('visibilitychange', shown);
          watchDeferred = false;
          watch(watchWords);
        };
        document.addEventListener('visibilitychange', shown);
      }
      return;
    }
    const blocked = api.watchBlocked ? api.watchBlocked() : blockedByDefault();
    if (blocked) { bannerShown = true; banner(watchWords); return; }
    location.assign('/video');
  }

  // The Chat badge on the other tabs (2026-10-15, E2): a dot while a reply runs, a count while the PC waits on an answer; (n) in the title; one
  // vibration on a new ask where the phone can (Android: iOS Safari has none, so the badge and the title carry it there).
  const baseTitle = document.title;
  let lastAsks = 0;
  function pulse(p) {
    if (!p) return;
    if (staleAssets(p.assets)) return;
    theme(p.theme);
    if (tabs(p.chatTab, p.homeTab, p.shoppingTab, p.youTubeTab)) return;
    watch(p.youTubeTab === true ? (p.watch || null) : null);
    // With Chat off the PC's questions are the PC's alone: no dot, no count, no (n), no vibration.
    const chatOn = p.chatTab !== false;
    const waiting = chatOn ? (p.asks || 0) + (p.waitingAtPc || p.closePane ? 1 : 0) : 0;
    const link = document.getElementById('chat-link');
    if (link) {
      link.classList.toggle('busy', chatOn && !!p.busy && waiting === 0);
      link.classList.toggle('asking', waiting > 0);
      link.dataset.badge = waiting > 0 ? String(waiting) : '';
    }
    document.title = (waiting > 0 ? '(' + waiting + ') ' : '') + baseTitle;
    if (waiting > lastAsks && navigator.vibrate) {
      try { navigator.vibrate(200); } catch { /* not allowed */ }
    }
    lastAsks = waiting;
  }

  // The pulse every 3 s for a page with no stream of its own (2026-11-08, review P2-9: Shopping, YouTube and About shared one line): the
  // menu, the Chat badge, the theme, a stale page's reload and a queued video's jump.
  function pollPulse() {
    return poll(async () => { const r = await get('/api/pulse', true); if (r.ok && r.json) pulse(r.json); }, 3000);
  }

  return Object.assign(api, { el, say, lastButton, post, get, picture, bytes, id, idShape, connected, poll, pollPulse, staleAssets, theme, pulse, tabs, leave, keyboardInset, viewHeight, watch, watchBlocked: null, blockedByDefault, pressOnce, busy, byKeyboard: () => byKey, turnOff, opener, newest, armTwice, paintArmed, disarm, armed, holdWidth, filterLine, enter, composingKey, sending, boxChanged, keepFocus });
})();

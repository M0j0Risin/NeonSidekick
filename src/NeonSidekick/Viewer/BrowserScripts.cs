using System.Text.Json;

namespace NeonSidekick.Viewer;

/// <summary>
/// The scripts the model's <c>browser_*</c> tools run in the driven page (2026-12-09, the twinkling-stream plan's Item #1), pure strings. They run
/// in an isolated world (WebView2's <c>Page.createIsolatedWorld</c>, WebKit's <c>NeonSidekick</c> content world), so the page's own scripts can't
/// see or replace them; the DOM is shared. Every argument goes in as one JSON object written by <see cref="Utf8JsonWriter"/> (whose default
/// encoder escapes quotes, angle brackets and the line separators), never concatenated into the code. Each script is one expression that
/// returns a JSON string, read back by <see cref="BrowserElements"/>.
/// </summary>
/// <remarks>
/// <para>The element list is stateless: every call walks the document again for the visible interactive elements (links, buttons, inputs,
/// selects, text areas, summaries, ARIA widget roles, contenteditable, a <c>tabindex</c> of 0 or more) in document order, numbered from 1.
/// Each carries a fingerprint (<c>k</c>: role, name, tag, address, id and name attribute hashed), so a number the model read off an older
/// list is refused when the page has changed under it rather than clicking something else.</para>
/// <para>Places are fractions of the visual viewport (0 to 1 across and down), as <see cref="BrowserInput"/>'s, so the page's zoom and the
/// display scale never matter.</para>
/// </remarks>
public static class BrowserScripts
{
    /// <summary>The marker the Web UI's pages carry (<c>&lt;meta name="neon-webui"&gt;</c>): a driven page that has it is refused.</summary>
    public const string WebUiMarker = "neon-webui";

    // The shared part: the walk, a role, a name, a state and a fingerprint for each element.
    private const string Core = """
        const A = __ARGS__;
        const vv = window.visualViewport;
        const vw = vv ? vv.width : window.innerWidth, vh = vv ? vv.height : window.innerHeight;
        const ox = vv ? vv.offsetLeft : 0, oy = vv ? vv.offsetTop : 0;
        const SEL = 'a[href],button,input,select,textarea,summary,[role=button],[role=link],[role=checkbox],[role=radio],[role=tab],[role=menuitem],'
          + '[role=menuitemcheckbox],[role=menuitemradio],[role=option],[role=switch],[role=combobox],[role=textbox],[role=searchbox],[role=slider],'
          + '[role=spinbutton],[contenteditable=""],[contenteditable=true],[tabindex]';
        const NATIVE = 'a[href],button,input,select,textarea,summary';
        const clip = (s, n) => { s = String(s || '').replace(/\s+/g, ' ').trim(); return s.length > n ? s.slice(0, n - 1) + '…' : s; };
        const typeOf = el => String(el.type || '').toLowerCase();
        const shown = el => {
          if (el.type === 'hidden') return false;
          const s = getComputedStyle(el);
          if (s.visibility === 'hidden' || s.display === 'none') return false;
          const r = el.getBoundingClientRect();
          return r.width > 0 && r.height > 0;
        };
        const roleOf = el => {
          const r = el.getAttribute('role'); if (r) return r.split(' ')[0];
          const t = el.tagName.toLowerCase(), ty = typeOf(el);
          if (t === 'a') return 'link';
          if (t === 'label' && el.control && typeOf(el.control) === 'file') return 'input:file';
          if (t === 'input') {
            if (['button', 'submit', 'reset', 'image'].includes(ty)) return 'button';
            if (ty === 'checkbox' || ty === 'radio') return ty;
            return 'input:' + (ty || 'text');
          }
          if (t === 'select' || t === 'textarea' || t === 'summary' || t === 'button') return t;
          if (el.isContentEditable) return 'editable';
          return t;
        };
        const nameOf = el => {
          const a = el.getAttribute('aria-label'); if (a && a.trim()) return clip(a, 80);
          const by = el.getAttribute('aria-labelledby');
          if (by) { const n = document.getElementById(by.split(' ')[0]); if (n && n.innerText.trim()) return clip(n.innerText, 80); }
          if (el.labels && el.labels.length && el.labels[0].innerText.trim()) return clip(el.labels[0].innerText, 80);
          if (el.placeholder) return clip(el.placeholder, 80);
          const t = el.tagName.toLowerCase();
          if (t === 'input' && ['button', 'submit', 'reset'].includes(typeOf(el))) return clip(el.value, 80);
          if (t !== 'input' && t !== 'select' && t !== 'textarea') { const tx = clip(el.innerText, 80); if (tx) return tx; }
          const img = el.querySelector ? el.querySelector('img[alt]') : null; if (img && img.alt.trim()) return clip(img.alt, 80);
          if (el.alt) return clip(el.alt, 80);
          return clip(el.title || el.name || '', 80);
        };
        const SECRET = (globalThis.__neonSecret = globalThis.__neonSecret || new WeakSet());
        const attr = (el, n) => Element.prototype.getAttribute.call(el, n) || '';
        const fieldOf = el => {
          const t = el.tagName.toLowerCase(), ty = typeOf(el);
          const ac = attr(el, 'autocomplete').toLowerCase().split(/\s+/), ids = attr(el, 'name') + ' ' + attr(el, 'id');
          if (t === 'input' && ty === 'file') return 'file';
          if (t === 'input' && ty === 'password') { SECRET.add(el); return 'password'; }
          if (SECRET.has(el)) return 'password';
          if (ac.some(a => a === 'current-password' || a === 'new-password' || a === 'one-time-code') || /(^|[^a-z])(pass|pwd|otp)/i.test(ids)) return 'password';
          if (ac.some(a => a.startsWith('cc-')) || /card.?number|cardnumber|cvc|cvv|security.?code/i.test(ids)) return 'card';
          if (t === 'textarea' || el.isContentEditable || (t === 'input' && !['checkbox', 'radio', 'button', 'submit', 'reset', 'image', 'range', 'color'].includes(ty))) return 'text';
          return '';
        };
        const stateOf = el => {
          const s = [];
          if (el.disabled || el.getAttribute('aria-disabled') === 'true') s.push('disabled');
          if (el.checked || el.getAttribute('aria-checked') === 'true') s.push('checked');
          if (el.getAttribute('aria-expanded') === 'true') s.push('expanded');
          if (el.getAttribute('aria-selected') === 'true') s.push('selected');
          if (el.required) s.push('required');
          const f = fieldOf(el);
          if (f === 'password' || f === 'card') { if (el.value) s.push('filled'); }
          else if (f === 'text' && el.value) s.push('value: ' + clip(el.value, 60));
          if (el.tagName.toLowerCase() === 'select' && el.selectedOptions && el.selectedOptions[0]) s.push('value: ' + clip(el.selectedOptions[0].text, 60));
          return s.join(', ');
        };
        const keyOf = (el, role, name) => {
          const x = role + '|' + name + '|' + el.tagName + '|' + (el.getAttribute('href') || '') + '|' + (el.id || '') + '|' + (el.getAttribute('name') || '');
          let n = 0; for (let i = 0; i < x.length; i++) n = (Math.imul(n, 31) + x.charCodeAt(i)) | 0;
          return (n >>> 0).toString(36);
        };
        // A label standing in for a file input the page hides (the usual styled "Choose a photo"), listed in its place (2026-12-17, the Mac
        // pass): one with a listed control inside it is left to that control.
        const fileLabel = el => el.tagName === 'LABEL' && !!el.control && typeOf(el.control) === 'file' && !shown(el.control) && !el.querySelector(SEL);
        const walk = () => {
          const all = [];
          for (const el of document.querySelectorAll(SEL + ',label')) {
            if (el.tagName === 'LABEL' && !el.matches(SEL) && !fileLabel(el)) continue;
            if (el.matches('[tabindex]') && !el.matches(NATIVE) && el.tabIndex < 0) continue;
            if (el.closest('[aria-hidden=true],[inert]')) continue;
            if (!shown(el)) continue;
            all.push(el);
          }
          return all;
        };
        const placeOf = el => {
          const r = el.getBoundingClientRect();
          const cx = r.left + r.width / 2 - ox, cy = r.top + r.height / 2 - oy;
          const inView = r.right > ox && r.bottom > oy && r.left < ox + vw && r.top < oy + vh;
          let covered = false;
          if (inView && cx >= 0 && cy >= 0 && cx <= vw && cy <= vh) {
            const at = document.elementFromPoint(cx + ox, cy + oy);
            covered = !!at && at !== el && !el.contains(at) && !at.contains(el);
          }
          return { x: cx / vw, y: cy / vh, inView, covered };
        };
        const targetOf = el => {
          const abs = v => { try { return v ? new URL(v, document.baseURI).href : ''; } catch (e) { return ''; } };
          const link = el.closest ? el.closest('a') : null;
          const h = link ? abs(attr(link, 'href') || attr(link, 'xlink:href')) : '';
          const tag = el.tagName.toUpperCase(), ty = typeOf(el);
          const s = tag === 'BUTTON' ? ty !== 'button' && ty !== 'reset' : (tag === 'INPUT' && ['submit', 'image'].includes(ty));
          const form = el.form || (el.closest ? el.closest('form') : null);
          if (!form) return { h, a: '', m: '', s };
          const fa = (s && attr(el, 'formaction')) || attr(form, 'action');
          const fm = (s && attr(el, 'formmethod')) || attr(form, 'method') || 'get';
          return { h, a: fa ? abs(fa) : location.href, m: String(fm).toLowerCase(), s };
        };
        const gated = () => {
          const b = document.body;
          if (!b || b.innerText.length > __CHALLENGE__) return false;
          if (document.querySelector('#challenge-form,#cf-challenge-running,#challenge-stage')) return true;
          if (/^\s*(just a moment|attention required)/i.test(document.title)) return true;
          for (const f of document.querySelectorAll('iframe[src*="challenges.cloudflare.com"],iframe[src*="hcaptcha.com"],iframe[src*="recaptcha"]')) {
            const r = f.getBoundingClientRect();
            if (r.width * r.height >= 0.5 * vw * vh) return true;
          }
          return false;
        };
        const ours = () => !!document.querySelector('meta[name="__MARKER__"]');
        const viaLabel = n => {
          if (!n || !n.closest || (n.matches && n.matches(NATIVE))) return null;
          const l = n.closest('label');
          return l && l.control ? l.control : null;
        };
        const fieldVia = el => { const c = viaLabel(el); return c && fieldOf(c) === 'file' ? 'file' : fieldOf(el); };
        const deepAt = (x, y) => {
          let at = document.elementFromPoint(x, y);
          while (at && at.shadowRoot) { const inner = at.shadowRoot.elementFromPoint(x, y); if (!inner || inner === at) break; at = inner; }
          return at;
        };
        const closestDeep = (n, s) => {
          for (let x = n; x; ) {
            const c = x.closest ? x.closest(s) : null;
            if (c) return c;
            const root = x.getRootNode ? x.getRootNode() : null;
            x = root && root.host ? root.host : null;
          }
          return null;
        };
        """;

    private const string ListBody = """
        const all = walk();
        const items = [];
        for (let i = 0; i < all.length; i++) {
          const el = all[i], p = placeOf(el);
          if (!A.all && !p.inView) continue;
          const role = roleOf(el), name = nameOf(el);
          items.push({ i: i + 1, r: role, n: name, s: stateOf(el), v: p.inView, c: p.covered, k: keyOf(el, role, name) });
        }
        const d = document.documentElement;
        return JSON.stringify({ u: location.href, t: document.title, g: gated(), o: ours(), n: all.length, sy: Math.round(window.scrollY), sh: Math.round(d ? d.scrollHeight : 0), vh: Math.round(vh), e: items });
        """;

    private const string ResolveBody = """
        const all = walk();
        const el = all[A.index - 1];
        if (!el) return JSON.stringify({ ok: false, why: 'gone' });
        const role = roleOf(el), name = nameOf(el);
        if (A.k && keyOf(el, role, name) !== A.k) return JSON.stringify({ ok: false, why: 'changed' });
        if (A.touch) el.scrollIntoView({ block: 'center', inline: 'center', behavior: 'instant' });
        const f = fieldVia(el);
        if (A.touch && A.focus && f !== 'file') {
          el.focus();
          if (A.clear) {
            if (typeof el.select === 'function' && (el.tagName === 'INPUT' || el.tagName === 'TEXTAREA')) el.select();
            else if (el.isContentEditable) { const r = document.createRange(); r.selectNodeContents(el); const s = getSelection(); s.removeAllRanges(); s.addRange(r); }
          }
        }
        const p = placeOf(el), to = targetOf(el);
        return JSON.stringify({
          ok: true, x: p.x, y: p.y, v: p.inView, c: p.covered, f, r: role, n: name, h: to.h, a: to.a, m: to.m, s: to.s,
          d: !!(el.disabled || el.getAttribute('aria-disabled') === 'true')
        });
        """;

    private const string FocusBody = """
        let el = document.activeElement;
        while (el && el.shadowRoot && el.shadowRoot.activeElement) el = el.shadowRoot.activeElement;
        if (!el || el === document.body || el === document.documentElement) return JSON.stringify({ ok: false });
        if (['IFRAME', 'FRAME', 'OBJECT', 'EMBED'].includes(el.tagName)) return JSON.stringify({ ok: true, f: 'frame', r: 'frame', n: nameOf(el), a: '', m: '', s: false });
        if (A.clear) {
          if (typeof el.select === 'function' && (el.tagName === 'INPUT' || el.tagName === 'TEXTAREA')) el.select();
          else if (el.isContentEditable) { const r = document.createRange(); r.selectNodeContents(el); const s = getSelection(); s.removeAllRanges(); s.addRange(r); }
        }
        const to = targetOf(el);
        return JSON.stringify({ ok: true, f: fieldOf(el), r: roleOf(el), n: nameOf(el), a: to.a, m: to.m, s: to.s });
        """;

    private const string AtPointBody = """
        const at = deepAt(A.px * vw + ox, A.py * vh + oy);
        const el = closestDeep(at, SEL) || viaLabel(at);
        if (!el) return JSON.stringify({ ok: false, why: 'none' });
        const role = roleOf(el), name = nameOf(el), to = targetOf(el);
        return JSON.stringify({
          ok: true, x: A.px, y: A.py, v: true, c: false, f: fieldVia(el), r: role, n: name, h: to.h, a: to.a, m: to.m, s: to.s,
          d: !!(el.disabled || el.getAttribute('aria-disabled') === 'true')
        });
        """;

    private const string ScrollBody = """
        const before = window.scrollY;
        window.scrollBy(0, A.dy * vh);
        return JSON.stringify({ moved: Math.round(window.scrollY - before) });
        """;

    private const string StateBody = """
        const b = document.body;
        return JSON.stringify({ u: location.href, t: document.title, r: document.readyState, g: gated(), o: ours(),
          m: document.getElementsByTagName('*').length + ':' + (b ? b.innerText.length : 0) });
        """;

    private const string HtmlBody = """
        const d = document.documentElement;
        return JSON.stringify({ u: location.href, t: document.title, h: d ? d.outerHTML : '', g: gated(), o: ours() });
        """;

    /// <summary>The visible interactive elements: those in view, or every one with <paramref name="all"/>.</summary>
    public static string List(bool all) => Build(ListBody, w => w.WriteBoolean("all", all));

    /// <summary>
    /// Element <paramref name="index"/> found again (its fingerprint <paramref name="key"/> checked when given), and its place, field kind, link and
    /// form's address and method (the submitter's own <c>formaction</c>/<c>formmethod</c> first, read past a clobbering field). With
    /// <paramref name="touch"/> it is scrolled into view and focused with <paramref name="focus"/> (its contents selected with <paramref name="clear"/>);
    /// without, the page is left as it is (2026-12-10, review #22, #35: the act's ask comes between the two reads).
    /// </summary>
    public static string Resolve(int index, string? key, bool focus = false, bool clear = false, bool touch = true) => Build(ResolveBody, w =>
    {
        w.WriteNumber("index", index);
        w.WriteString("k", key ?? "");
        w.WriteBoolean("focus", focus);
        w.WriteBoolean("clear", clear);
        w.WriteBoolean("touch", touch);
    });

    /// <summary>
    /// The focused element's field kind and form (its contents selected with <paramref name="clear"/>): inside an open shadow root the element
    /// there, and a focused frame (<c>iframe</c>, <c>frame</c>, <c>object</c>, <c>embed</c>) the kind <c>frame</c>, whose field this world can't see
    /// (2026-12-11, review #10).
    /// </summary>
    public static string Focused(bool clear) => Build(FocusBody, w => w.WriteBoolean("clear", clear));

    /// <summary>
    /// The element at the point (<paramref name="x"/>, <paramref name="y"/>, fractions of the visual viewport) as <see cref="Resolve"/> reads one,
    /// the page left untouched (2026-12-11, review #18: a point click is judged by where it leads, as an element's is); <c>ok</c> false when no
    /// interactive element is there (a frame's inside is left to the gate). Since 2026-12-13 (review #21, #26) it reads into open shadow roots, and a
    /// label (or a non-native control inside one) whose control is a file input reads <c>file</c>, as <see cref="Resolve"/>'s element does; a closed
    /// shadow root stays out of reach.
    /// </summary>
    public static string AtPoint(double x, double y) => Build(AtPointBody, w =>
    {
        w.WriteNumber("px", x);
        w.WriteNumber("py", y);
    });

    /// <summary>The page scrolled by <paramref name="screens"/> visual viewports' heights (down is positive).</summary>
    public static string Scroll(double screens) => Build(ScrollBody, w => w.WriteNumber("dy", Math.Clamp(screens, -5, 5)));

    /// <summary>The page's address, title, load state, and whether a bot check or the Web UI shows.</summary>
    public static string State() => Build(StateBody, _ => { });

    /// <summary>The page's DOM as HTML, with its address and title.</summary>
    public static string Html() => Build(HtmlBody, _ => { });

    private static string Build(string body, Action<Utf8JsonWriter> args)
    {
        string json = BrowserRemote.Json(args);
        // The bot check's text limit is web_fetch's (2026-12-11, review #36: a sign-in page with a reCAPTCHA isn't a bot check).
        string core = Core.Replace("__MARKER__", WebUiMarker, StringComparison.Ordinal)
            .Replace("__CHALLENGE__", Web.WebFetcher.ChallengeTextChars.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        return "(() => {\n" + core.Replace("__ARGS__", json, StringComparison.Ordinal) + "\n" + body + "\n})()";
    }
}

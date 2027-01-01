using System.Globalization;
using System.Net;

namespace NeonSidekick.WebUi;

/// <summary>
/// The Web UI's words (2026-10-14): the notices at the PC, the log lines, the sentences the pages get back, <c>/webui</c>'s pane. The
/// pages hold no wording of their own beyond their chrome: the asks' rows and the shopping list's headings are the PC's own constants.
/// </summary>
public static class WebUiText
{
    /// <summary>The glyph the Web UI's notices lead with: a phone (🌐 is the Web tools' toolbar button).</summary>
    public const string Glyph = "📱 ";

    // ── At the PC ─────────────────────────────────────────────────────────────

    /// <summary>The server stopped. Pinned.</summary>
    public const string StoppedNotice = "(" + Glyph + "Web UI stopped)";

    /// <summary>
    /// It could not listen, said for the cause found (2026-12-18, the user's report; one long guess until then): another copy of the app (a plain
    /// notice), another program, a refusal (with Windows' reserved ranges only on Windows), or <paramref name="reason"/> as given. Pinned.
    /// </summary>
    public static string PortFailed(int port, WebUiPortProblem problem, string reason, bool windows)
    {
        string number = port.ToString(CultureInfo.InvariantCulture);
        return problem switch
        {
            WebUiPortProblem.AnotherCopy => "(" + Glyph + "Web UI not started here: another NeonSidekick is already serving it on port " + number
                + ". To run both, give this profile another port in /settings › Client › WebUI.)",
            WebUiPortProblem.InUse => "Web UI: port " + number + " is in use by another program; " + PickAnotherPort,
            WebUiPortProblem.Denied => "Web UI: port " + number + " could not be opened: access denied"
                + (windows ? ". Windows may reserve it (netsh int ipv4 show excludedportrange protocol=tcp lists the reserved ranges); " : "; ") + PickAnotherPort,
            _ => "Web UI: port " + number + " could not be opened (" + reason.TrimEnd('.') + "); " + PickAnotherPort,
        };
    }

    private const string PickAnotherPort = "pick another in /settings › Client › WebUI.";

    /// <summary>Why it isn't serving, short, for the pane's status line and <c>/webui browser</c> (2026-12-18); null while no start failed. Pinned.</summary>
    public static string? NotServingWhy(int port, WebUiPortProblem problem)
    {
        string number = port.ToString(CultureInfo.InvariantCulture);
        return problem switch
        {
            WebUiPortProblem.AnotherCopy => "another NeonSidekick has port " + number,
            WebUiPortProblem.InUse => "another program has port " + number,
            WebUiPortProblem.Denied => "port " + number + " could not be opened: access denied",
            WebUiPortProblem.Other => "port " + number + " could not be opened",
            _ => null,
        };
    }

    /// <summary>A new token was made (none was saved, or this machine cannot read the saved one): browsers sign in again. Pinned.</summary>
    public const string TokenMintedNotice = "(" + Glyph + "a new Web UI sign-in token was made: open /webui's link again in each browser)";

    /// <summary>
    /// A browser signed in, naming the proxy it came through (2026-10-31: "from 100.x.y.z through Tailscale Serve"; Funnel's "through Tailscale
    /// Funnel, from the internet"). No login is named (the user's pick). Pinned.
    /// </summary>
    public static string SignedInNotice(WebUiOrigin origin) => "(" + Glyph + "a browser signed in to the Web UI from " + Where(origin) + ")";

    /// <summary>A message from the page stopped before the model answered: it went back to the page's draft. Pinned.</summary>
    public const string WithdrawnNotice = "(canceled — the message is back on the Web UI's page)";

    /// <summary>A shopping line ticked or unticked from the page, flashed on the PC's hint row (2026-10-15).</summary>
    public static string CheckedFlash(string line, bool on) => Glyph + (on ? "ticked: " : "unticked: ") + line;

    /// <summary>A pane answered from the phone, under its question. Pinned.</summary>
    public static string AnsweredNotice(string choice) => "(" + Glyph + "answered from the Web UI: " + choice + ")";

    /// <summary><c>/webui reset</c>'s question. Pinned.</summary>
    public const string ResetQuestion = "Make a new Web UI sign-in token? Every browser signed in will be signed out.";

    /// <summary><c>/webui reset</c> done. Pinned.</summary>
    public const string ResetNotice = "(" + Glyph + "a new Web UI sign-in token: every browser is signed out; /webui shows the new link)";

    /// <summary>Headless has no Web UI in this version. Pinned.</summary>
    public const string NotHeadlessError = "/webui: the Web UI is not hosted headless.";

    /// <summary>A build without the server (the screen tests). Pinned.</summary>
    public const string NotAvailableError = "/webui: the Web UI is not available in this build.";

    /// <summary><c>/webui</c>'s grammar. Pinned.</summary>
    public const string UsageError = "Usage: /webui [on|off|copy|reset|browser [--external]]";

    // ── Opening it on this PC (later on 2026-10-15, /webui browser and the pane's link) ──

    /// <summary><c>/webui browser</c>'s flag: the default browser, whatever <i>Web › Browser open</i> says.</summary>
    public const string ExternalFlag = "--external";

    /// <summary>The address <c>/webui browser</c> opens: one host, so one cookie, under either reach.</summary>
    public const string LoopbackHost = "127.0.0.1";

    /// <summary><c>/webui browser</c> with the Web UI off.</summary>
    public const string BrowserWebUiOff = "The Web UI is off: /webui on starts it.";

    /// <summary><c>/webui browser</c> while the server isn't serving: why, when its start failed (2026-12-18), else it is still starting.</summary>
    public static string BrowserNotServing(int port, WebUiPortProblem problem = WebUiPortProblem.None) => NotServingWhy(port, problem) is { } why
        ? "The Web UI isn't serving: " + why + "."
        : "The Web UI isn't serving on port " + port.ToString(System.Globalization.CultureInfo.InvariantCulture) + " yet.";

    /// <summary>The Web UI not opened on this PC (the shell refused the open): the system's words, never the link or the token.</summary>
    public static string BrowserOpenFailed(string detail) => "Could not open the Web UI on this PC: " + detail;

    /// <summary>The HTTPS tab's double-click with nothing of this run behind its address (2026-12-31, the last-10 review's #20).</summary>
    public static string BrowserHttpsNotOurs(string address) => "The Web UI didn't open: this copy doesn't answer at " + address + ". Copy the link to open it yourself.";

    /// <summary>The log line for a strip pick from the page that failed on the PC.</summary>
    public static string StripPickFailedLogLine(string detail) => "Web UI: the strip's pick did not reach the PC: " + detail;

    /// <summary>Where it went; never the link or the token.</summary>
    public static string BrowserOpened(bool window) => "📱 opened the Web UI in " + (window ? "the Browser window" : "the default browser");

    /// <summary>The audit line: where, never the link.</summary>
    public static string BrowserOpenedLogLine(bool window, bool once) => "Web UI opened on this PC in " + (window ? "the Browser window" : "the default browser") + (once ? " with a one-time link." : " with the sign-in link.");

    /// <summary>The log's lines for where <c>/webui browser</c> opens (2026-12-28): the HTTPS address, or why this computer's own. Never the link.</summary>
    public static string BrowserAtHttpsLogLine(string address) => "The Web UI opens at its HTTPS address, " + address + ".";

    public const string BrowserNoHttpsLogLine = "The Web UI opens at 127.0.0.1: there is no HTTPS address.";

    public static string BrowserHttpsSilentLogLine(string address) => "The Web UI opens at 127.0.0.1: it didn't answer at " + address + ".";

    public static string BrowserHttpsFunnelLogLine(string address) => "The Web UI opens at 127.0.0.1: " + address + " is open to the internet (Funnel), which Reach lan refuses.";

    public static string BrowserHttpsFailedLogLine(string reason) => "The Web UI opens at 127.0.0.1: its HTTPS address wasn't read: " + reason;

    /// <summary>The <c>/webui</c> pane's copy button (later on 2026-10-15, the user's ask): the shown tab's link to the clipboard.</summary>
    public const char CopyKey = 'c';

    public const string CopyWord = "copy";   // "copy link" until 2026-12-23: on the Set up HTTPS tab it copies the command

    public const string CopyButton = "⧉  copy";   // the glyphs 2026-12-18, the user's ask: bare words read as more address tabs; two blanks, the glyph draws wide (as /hf's)

    /// <summary>The pane's hint under the link: a double-click on it, or on the QR code (2026-10-20), opens it here. The key as the pane takes it since 2026-12-23 (a bare c starts a find).</summary>
    public const string LinkOpenHint = "Double-click the link or the QR code to open it on this PC. Alt+C copies the link.";

    /// <summary>The <c>localhost</c> tab's, which has no QR code (2026-11-08, the user's call: a phone that scans it opens its own localhost). Pinned.</summary>
    public const string LinkOnlyOpenHint = "Double-click the link to open it on this PC. Alt+C copies the link.";

    /// <summary><c>/webui copy</c> with nothing serving. Pinned.</summary>
    public const string NoLinkError = "/webui copy: the Web UI is not serving, so there is no link (/webui on).";

    /// <summary><c>/webui copy</c> done. Pinned.</summary>
    public const string CopiedNotice = "(" + Glyph + "the sign-in link is on the clipboard: it holds the token, so paste it only where you trust)";

    /// <summary>
    /// <c>/webui copy</c> and the pane's <c>c</c> of the <c>localhost</c> link (2026-11-08, the user's pick: "say it in the notice"): pasted on a
    /// phone it goes nowhere, so the notice names the two ways in. The token's warning kept, a safety fact. Pinned.
    /// </summary>
    public const string LocalCopiedNotice = "(" + Glyph + "the sign-in link is on the clipboard: it holds the token, so paste it only where you trust. "
        + "It's localhost, so only this computer opens it; a phone needs lan or Tailscale Serve)";

    /// <summary>The copy notice for <paramref name="link"/>: <see cref="LocalCopiedNotice"/> for <c>localhost</c>'s.</summary>
    public static string CopiedNoticeFor(WebUiLink link)
    {
        ArgumentNullException.ThrowIfNull(link);
        return IsLocalhostTab(link) ? LocalCopiedNotice : CopiedNotice;
    }

    /// <summary>
    /// Whether <paramref name="link"/> is the <c>localhost</c> one (2026-11-08; its own kind since review P1-1, from the running server's links).
    /// Its tab has no QR code, and its copy says only this computer opens it.
    /// </summary>
    public static bool IsLocalhostTab(WebUiLink link)
    {
        ArgumentNullException.ThrowIfNull(link);
        return link.Kind == WebUiLinkKind.Localhost;
    }

    /// <summary>
    /// After the reach line under <c>local</c> with no HTTPS address and no Serve hint (2026-11-08, the default since that day): how a phone gets in.
    /// Names the settings, not the pane's keys (the no-pane notices' alone since 2026-12-23: the pane has <see cref="LocalPaneNote"/>), and claims
    /// nothing of who reaches it, which Serve may change unseen (review P1-4, P2-6, P3-1, P3-6). Serve alone is enough where its address is found,
    /// so the setting is pointed at, not asked for. Pinned.
    /// </summary>
    public const string LocalOnlyNote = "A phone needs WebUI › Reach lan, or Tailscale Serve (see WebUI › HTTPS address), both in /settings › Client › WebUI.";

    /// <summary><see cref="LocalOnlyNote"/> on the pane (2026-12-23), by its own key. Pinned.</summary>
    public const string LocalPaneNote = "On a phone: Alt+L opens it to your home network.";

    /// <summary>After <see cref="LocalPaneNote"/> while the Set up HTTPS tab is there. Pinned.</summary>
    public const string LocalSetupPointer = " The Set up HTTPS tab does more: away from home, and the microphone.";

    /// <summary>Under <c>lan</c> while the Set up HTTPS tab is there (2026-12-23): what HTTPS adds. Pinned.</summary>
    public const string LanSetupPointer = "For the microphone, or to use it away from home, see the Set up HTTPS tab.";

    /// <summary><see cref="LanSetupPointer"/> beside a Tailscale tab, which works away from home already. Pinned.</summary>
    public const string TailnetSetupPointer = "For the microphone, see the Set up HTTPS tab.";

    /// <summary>Above the <c>localhost</c> link, in place of the scan hint (2026-11-08, review P1-5: the tab has no QR code). Pinned.</summary>
    public const string LocalLinkHint = "Open the link below in a browser on this computer.";

    /// <summary>Under the <c>localhost</c> link, <see cref="TokenWarning"/> without the code its tab doesn't show (2026-11-08, review P2-1). Pinned.</summary>
    public const string LinkTokenWarning = "The link holds the token: share it only with people you trust. Alt+R makes a new one.";

    /// <summary>
    /// Whether the HTTPS link is a one-time one (2026-11-02, review P12-5, the user's call): a public (Funnel) address under <c>local</c>, which
    /// lets the internet's requests in. The tailnet's address keeps the token's link. Pure.
    /// </summary>
    public static bool OnceOnly(WebUiHttps? https, WebUiAudience audience) => https is { Public: true } && audience == WebUiAudience.Local;

    /// <summary>Under a one-time HTTPS link, in place of <see cref="TokenWarning"/> (2026-11-02, review P12-5). Pinned.</summary>
    public const string OnceLinkNote = "Open to the internet, so this link signs in once, within a minute; /webui shows a fresh one.";

    /// <summary><see cref="OnceLinkNote"/> on the pane (2026-12-23), where <c>/webui</c> can't be typed: Alt+C mints a link of its own. Pinned.</summary>
    public const string OnceLinkPaneNote = "Open to the internet, so this link signs in once, within a minute. Alt+C copies a fresh one.";

    /// <summary><c>/webui copy</c> of a one-time HTTPS link (2026-11-02, review P12-5): its own, not the pane's. Pinned.</summary>
    public const string OnceCopiedNotice = "(" + Glyph + "a one-time sign-in link is on the clipboard: it signs in once, within a minute)";

    /// <summary><c>/webui copy</c> failed. Pinned.</summary>
    public const string CopyFailedError = "/webui copy: the clipboard could not be written.";

    // ── /webui's pane ─────────────────────────────────────────────────────────

    /// <summary>The pane's title.</summary>
    public const string PaneTitle = Glyph + "Web UI";

    /// <summary>
    /// The pane's status lines: on or off, the port, the reach, then the links (or why there are none). Where there is no pane, the notices;
    /// Tailscale's link marked <see cref="TailscaleMark"/> and the lead naming the tailnet (later on 2026-10-14). Pinned.
    /// </summary>
    public static IReadOnlyList<string> PaneLines(bool on, bool serving, int port, WebUiAudience audience, IReadOnlyList<WebUiLink> links,
        WebUiHttps? https = null, string? serveHint = null) =>
        PaneLines(StatusLines(on, serving, port, audience, https, serveHint), serving, audience, links, https);

    /// <summary>
    /// <see cref="PaneLines(bool, bool, int, WebUiAudience, IReadOnlyList{WebUiLink}, WebUiHttps?, string?)"/> over <paramref name="status"/>
    /// already built (2026-11-01, the review's P8-4: one <see cref="StatusLines"/> a pass, shared with the tabs). The HTTPS link is marked
    /// <see cref="FunnelMark"/> and followed by the Funnel note when Funnel opens it (P3-1).
    /// </summary>
    public static IReadOnlyList<string> PaneLines(IReadOnlyList<string> status, bool serving, WebUiAudience audience, IReadOnlyList<WebUiLink> links,
        WebUiHttps? https = null)
    {
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(links);
        var lines = new List<string>(status) { "" };
        if (!serving)
        {
            return lines;
        }

        if (links.Count == 0)
        {
            lines.Add("No private network address is up on this machine: the home network cannot reach it.");
            return lines;
        }

        lines.Add(Lead(audience, https, links.Any(l => l.Kind == WebUiLinkKind.Tailscale)));
        string? funnel = FunnelNoteFor(https, audience);
        lines.AddRange(links.Select(link => "  " + link.Url + link.Kind switch
        {
            WebUiLinkKind.Https => funnel is not null && audience == WebUiAudience.Local ? FunnelMark : HttpsMark,
            WebUiLinkKind.Tailscale => TailscaleMark,
            _ => "",
        }));
        if (funnel is not null)
        {
            lines.Add(funnel);
        }

        if (OnceOnly(https, audience))
        {
            lines.Add(OnceLinkNote);   // 2026-11-02, review P12-5
        }

        lines.Add("");
        lines.Add("The link holds the token: sending it through a messaging service hands that service the token too. /webui reset makes a new one.");
        return lines;
    }

    /// <summary>
    /// The lead above the links where there is no pane (2026-10-31; built from parts since 2026-11-01, the review's P1-13, P3-9): who can open
    /// them — this computer under <c>local</c> (P1-4), else a phone on the same network — then Serve's HTTPS link anywhere on the tailnet, a typed
    /// one wherever its proxy reaches, and Tailscale's on the tailnet. Pinned.
    /// </summary>
    public static string Lead(WebUiAudience audience, WebUiHttps? https, bool tailscale)
    {
        var parts = new List<string> { audience == WebUiAudience.Local ? "this computer" : "a phone on the same network" };
        if (https is { Detected: true } && tailscale)
        {
            parts.Add("anywhere on your tailnet for the ones marked HTTPS and Tailscale");
        }
        else
        {
            if (https is not null)
            {
                parts.Add(https.Detected ? "anywhere on your tailnet for the one marked HTTPS" : "the one marked HTTPS wherever your proxy reaches");
            }

            if (tailscale)
            {
                parts.Add("on your tailnet for the one marked Tailscale");
            }
        }

        string who = parts.Count switch
        {
            1 => parts[0],
            2 => parts[0] + ", or " + parts[1],
            _ => string.Join(", ", parts.Take(parts.Count - 1)) + ", and " + parts[^1],
        };
        return "Open one of these in the browser (" + who + "). The link signs it in and leaves the address bar at once:";
    }

    /// <summary>
    /// The pane's first lines: on or off, the port, the reach. Under <c>local</c> with an HTTPS address the reach says so (2026-10-31: the tab
    /// beside it reaches the tailnet); <paramref name="serveHint"/> (<see cref="WebUiHttpsState.ServeHint"/>) ends them, a line per <c>\n</c>.
    /// <paramref name="problem"/> is why a start failed (2026-12-18). Since 2026-12-23 (the user: some hints were outright wrong)
    /// <paramref name="pane"/> names the pane's own keys, since no command can be typed while it is open; <paramref name="setup"/> whether the
    /// Set up HTTPS tab is there to point at, <paramref name="tailnet"/> whether a Tailscale tab is.
    /// </summary>
    public static IReadOnlyList<string> StatusLines(bool on, bool serving, int port, WebUiAudience audience, WebUiHttps? https = null, string? serveHint = null, WebUiPortProblem problem = WebUiPortProblem.None,
        bool pane = false, bool setup = false, bool tailnet = false)
    {
        var lines = new List<string>
        {
            "Web UI: " + (on ? serving ? "on" : "on, not serving" + (NotServingWhy(port, problem) is { } why ? ": " + why : " yet") : pane ? "off (Alt+E turns it on)" : "off (/webui on, or /settings › Client › WebUI)"),
            "Port: " + port.ToString(CultureInfo.InvariantCulture),
            "Reach: " + WebUiReach.Name(audience) + " — " + WebUiReach.Describe(WebUiReach.Name(audience))
                + (audience == WebUiAudience.Local && https is not null ? LocalPlusHttps : ""),
        };
        if (!pane && serving && audience == WebUiAudience.Local && https is null && string.IsNullOrEmpty(serveHint))
        {
            // 2026-11-08: local is the default, so a first-time user learns how a phone gets in; Serve's own hint speaks instead (review P3-1).
            lines.Add(LocalOnlyNote);
        }

        if (!string.IsNullOrEmpty(serveHint))
        {
            lines.AddRange(serveHint.Split('\n'));
        }

        // The pane's own pointers (2026-12-23), under Serve's hint: how a phone gets in, and what the tab beside adds.
        if (pane && serving && https is null)
        {
            if (audience == WebUiAudience.Local)
            {
                lines.Add(LocalPaneNote + (setup ? LocalSetupPointer : ""));
            }
            else if (setup)
            {
                lines.Add(tailnet ? TailnetSetupPointer : LanSetupPointer);
            }
        }

        return lines;
    }

    // ── HTTPS (2026-10-31, the user's ask: Tailscale Serve's address in /webui) ──

    /// <summary>The HTTPS tab's title: short, not the long ts.net host. Pinned.</summary>
    public const string HttpsTabTitle = "HTTPS";

    /// <summary>After the HTTPS link where there is no pane. Pinned.</summary>
    public const string HttpsMark = " (HTTPS)";

    /// <summary>The reach line's tail under <c>local</c> with an HTTPS address. Pinned.</summary>
    public const string LocalPlusHttps = ", plus the HTTPS address";

    /// <summary>What heads the HTTPS tab when Tailscale Serve gave the address. Pinned.</summary>
    public const string HttpsDetectedNote = "HTTPS through Tailscale Serve: works from any device on your tailnet, at home or away.";

    /// <summary>What heads the HTTPS tab when the setting gave it. Pinned.</summary>
    public const string HttpsTypedNote = "HTTPS at the Web UI HTTPS address (/settings › Client › WebUI).";

    /// <summary>
    /// Under <see cref="HttpsDetectedNote"/> when Funnel is on for a rule to the Web UI, under <c>local</c> (a safety fact; 2026-11-01, the review's
    /// P1-1: it names the Web UI, as the funneled rule may not be the one shown). Pinned.
    /// </summary>
    public const string FunnelNote = "Funnel is on: anyone on the internet can reach the Web UI. The token is all that keeps them out.";

    /// <summary>Instead of <see cref="FunnelNote"/> under <c>lan</c>, which refuses Funnel's requests (2026-11-01, the review's P1-3). Pinned.</summary>
    public const string FunnelRefusedNote = "Funnel is on for the Web UI, but WebUI › Reach lan refuses requests from the internet.";

    /// <summary>After the HTTPS link where there is no pane, when Funnel opens it (under <c>local</c>). Pinned.</summary>
    public const string FunnelMark = " (HTTPS, open to the internet)";

    /// <summary>The Funnel note for <paramref name="https"/> under <paramref name="audience"/>: null unless Serve's address is funneled. Pure.</summary>
    public static string? FunnelNoteFor(WebUiHttps? https, WebUiAudience audience) =>
        https is { Detected: true, Public: true } ? audience == WebUiAudience.Local ? FunnelNote : FunnelRefusedNote : null;

    /// <summary>What heads Tailscale's tab beside a detected HTTPS tab: both reach the tailnet. Pinned.</summary>
    public const string TailscaleFallbackNote = "Tailscale over plain http: works on your tailnet too, if the HTTPS address doesn't.";

    /// <summary>
    /// The command that adds a Serve rule for <paramref name="port"/> on <paramref name="servePort"/> (2026-11-01, the review's P3-2: 443's short
    /// form, else <c>--https=</c>; never the Web UI's own port, which Serve and the Web UI can't both hold). No backticks in the app's text.
    /// </summary>
    public static string ServeCommand(int servePort, int port) =>
        "tailscale serve --bg " + (servePort == 443 ? "" : "--https=" + servePort.ToString(CultureInfo.InvariantCulture) + " ") + port.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Serve has rules, none for this port (a changed <i>WebUI › Port</i>; 2026-11-01, the review's P2-4: no other port is named, so an unrelated
    /// app's rule isn't called a mistake), with the command that adds one when a serve port is free. Pinned.
    /// </summary>
    public static string ServeNoRuleHint(int port, int? freeServePort) =>
        "Tailscale Serve has no rule for port " + port.ToString(CultureInfo.InvariantCulture)
        + (freeServePort is { } free ? ": " + ServeCommand(free, port) + " adds one." : ".");

    /// <summary>A Serve rule forwards to this port below the root, where the page can't live (2026-11-01, the review's P7-4). Pinned.</summary>
    public static string ServeSubPathHint(string path, int port, int? freeServePort) =>
        "Tailscale Serve forwards " + Llm.Tools.UntrustedText.Cut(Llm.Tools.UntrustedText.OneLine(path), 60) + " to port " + port.ToString(CultureInfo.InvariantCulture)
        + ", but the Web UI lives at /" + (freeServePort is { } free ? ": " + ServeCommand(free, port) + " adds a rule at /." : ".");

    /// <summary>Serve couldn't be asked (2026-11-01, the review's P6-1): the kind, never a body. Pinned.</summary>
    public static string ServeAskFailedHint(string failure) => "Tailscale Serve couldn't be asked (" + failure + "): no HTTPS tab.";

    // ── The Set up HTTPS tab (2026-12-23, the user's ask: how to set up Tailscale, or HTTPS in it, in the pane) ──

    /// <summary>The tab's title, after the address tabs. Pinned.</summary>
    public const string SetupTabTitle = "Set up HTTPS";

    /// <summary>Tailscale's own download page: the only address the tab opens.</summary>
    public const string TailscaleDownloadUrl = "https://tailscale.com/download";

    /// <summary>The check button's key: k, since c is copy's.</summary>
    public const char CheckKey = 'k';

    /// <summary>What the pane's hint calls the check button. Pinned.</summary>
    public const string CheckWord = "check";

    /// <summary>The check button on <c>/webui</c>'s strip, there with the setup tab: Tailscale asked again. Pinned.</summary>
    public const string CheckButton = "↻ check";

    /// <summary>The setup tab's command copied. Pinned.</summary>
    public const string SetupCopiedNotice = "(" + Glyph + "the command is on the clipboard: run it in a terminal)";

    /// <summary>The serve command the tab shows and copies: <see cref="ServeCommand"/> on <paramref name="servePort"/>, or with a blank to fill in when no suggested port is free.</summary>
    public static string SetupCommand(int? servePort, int port) =>
        servePort is { } free ? ServeCommand(free, port) : "tailscale serve --bg --https=<port> " + port.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// The Set up HTTPS tab (2026-12-23, the mockups the user agreed to): always the same five steps, ticked and pointed at as
    /// <paramref name="state"/> says; the phone's step never, since the app can't tell. The app shows and copies the command and never runs it.
    /// <paramref name="mac"/> says "this Mac" and where the Mac app keeps its command. Pinned.
    /// </summary>
    public static string SetupTabText(TailscaleSetup state, int? servePort, int port, bool mac)
    {
        string here = mac ? "this Mac" : "this PC";
        int next = state switch
        {
            TailscaleSetup.Unknown => 0,
            TailscaleSetup.NotInstalled => 1,
            TailscaleSetup.NotConnected => 2,
            _ => 4,
        };
        string Mark(int step) => (step == next ? "→ " : step < next && step != 3 ? "✓ " : "  ") + step.ToString(CultureInfo.InvariantCulture) + ". ";
        var lines = new List<string>
        {
            "HTTPS through Tailscale: use the page at home or away, with the microphone.",
            "Only devices on your own Tailscale network can reach it.",
            "",
            Mark(1) + "Install Tailscale on " + here + (state is TailscaleSetup.NotInstalled or TailscaleSetup.Unknown ? ": " + TailscaleDownloadUrl : "."),
            Mark(2) + "Open Tailscale on " + here + ", and sign in or connect.",
            Mark(3) + "Install Tailscale on your phone, and sign in with the same account.",
            Mark(4) + "Run this in a terminal on " + here + " (Alt+C copies it):",
            "",
            "         " + SetupCommand(servePort, port),
            "",
        };
        if (servePort is null)
        {
            lines.Add("     Pick a free port for <port>.");
        }

        if (state == TailscaleSetup.Unknown && mac)
        {
            lines.Add("     If tailscale isn't found, use /Applications/Tailscale.app/Contents/MacOS/Tailscale instead.");
        }

        if (state != TailscaleSetup.HttpsOn)
        {
            lines.Add(state == TailscaleSetup.HttpsOff ? "     It prints a link: open it and allow HTTPS." : "     If it prints a link, open it and allow HTTPS.");
        }

        lines.Add(Mark(5) + (state == TailscaleSetup.Unknown
            ? "Run tailscale serve status, and type its https address into HTTPS address in /settings › Client › WebUI."
            : "Press Alt+K. An HTTPS tab with its own QR code appears."));
        lines.Add("");
        lines.Add("Use serve, not funnel: funnel opens the page to the whole internet.");
        if (state != TailscaleSetup.HttpsOn)
        {
            lines.Add("Allowing HTTPS puts " + here + "'s name in a public certificate log.");
        }

        return string.Join("\n", lines);
    }

    /// <summary>A saved <i>WebUI › HTTPS address</i> that is neither a word nor an address (2026-11-01, the review's P4-3). Never echoes it. Pinned.</summary>
    public const string HttpsSettingBrokenHint = "WebUI › HTTPS address isn't auto, off or an https address: detecting instead.";

    /// <summary>The page's line while a message waits behind a pane that only shows something at the PC (2026-12-18): the pane's name without its glyph. Pinned.</summary>
    public static string ClosePaneAtPc(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        int space = title.IndexOf(' ', StringComparison.Ordinal);
        string name = space > 0 && !title.AsSpan(0, space).ContainsAnyInRange('0', 'z') ? title[(space + 1)..] : title;
        return "⏸ Waiting for the PC: close " + name.Trim() + " there.";
    }

    /// <summary>Under the HTTPS tab's link when no QR code holds it (a very long address). Pinned.</summary>
    public const string QrTooLongNote = "The link is too long for a QR code: copy it or open it below.";

    /// <summary>Why Serve couldn't be asked: its answer's status (2026-11-01, the review's P1-10: the kinds' words live here).</summary>
    public static string ServeFailureStatus(int status) => "HTTP " + status.ToString(CultureInfo.InvariantCulture);

    /// <summary>Why Serve couldn't be asked: no answer within the client's budget.</summary>
    public const string ServeFailureTimeout = "no answer in time";

    /// <summary>Why Serve couldn't be asked: the answer was not Serve's rules.</summary>
    public const string ServeFailureNotRules = "an answer that is not Serve's rules";

    /// <summary>Why Serve couldn't be asked: an exception, named by its type (the connection's, or another).</summary>
    public static string ServeFailureError(Exception e)
    {
        ArgumentNullException.ThrowIfNull(e);
        return e is HttpRequestException or IOException or UnauthorizedAccessException or TimeoutException
            ? "no connection (" + (e.InnerException ?? e).GetType().Name + ")"
            : "an error (" + e.GetType().Name + ")";
    }

    /// <summary>A request's proxy named by its host (2026-10-31; here since 2026-11-01, the review's P1-10). Pinned.</summary>
    public static string ProxyAt(string host) => "the proxy at " + host;

    /// <summary>A request with <c>X-Forwarded-For</c> from loopback but no host (2026-11-01, the review's P2-3). Pinned.</summary>
    public const string ProxyOnThisComputer = "a proxy on this computer";

    /// <summary>
    /// What <see cref="WebUiOrigin.Through"/> holds for a request through Tailscale Serve, shown in the sign-in notice and its log lines
    /// (moved here 2026-11-02, review P5-4: a user-visible word outside the area's text class).
    /// </summary>
    public const string TailscaleServeName = "Tailscale Serve";

    /// <summary>The log's why-no-HTTPS lines, each written once per change (the address alone, never a link or the token).</summary>
    public const string ServeNoAdapterLogLine = "Tailscale Serve: no Tailscale adapter up.";

    public static string ServeNoRuleLogLine(int port, IReadOnlyList<int> others) =>
        "Tailscale Serve: no rule for port " + port.ToString(CultureInfo.InvariantCulture)
        + (others.Count > 0 ? " (rules for " + string.Join(", ", others.Select(p => p.ToString(CultureInfo.InvariantCulture))) + ")" : "") + ".";

    public static string HttpsAddressLogLine(string address, bool funnel) =>
        "WebUI › HTTPS address: " + address + " (Tailscale Serve" + (funnel ? ", Funnel on" : "") + ").";

    public static string ServeAskFailedLogLine(string kind) => "Tailscale Serve: the local service could not be asked: " + kind + ".";

    /// <summary>Above an address's QR code (2026-10-14, the user's ask: no long address typed on a phone). Pinned.</summary>
    public const string ScanHint = "Scan with the phone's camera (on the same network), or open the link below.";

    /// <summary>Above Tailscale's QR code (later on 2026-10-14): <see cref="ScanHint"/> without "on the same network", which a tailnet is not. Pinned.</summary>
    public const string TailscaleScanHint = "Scan with the phone's camera, or open the link below.";

    /// <summary>What heads Tailscale's tab (later on 2026-10-14, the user's ask and wording). Pinned.</summary>
    public const string TailscaleNote = "Tailscale: works from any device on your tailnet, at home or away.";

    /// <summary>After Tailscale's link where there is no pane (later on 2026-10-14). Pinned.</summary>
    public const string TailscaleMark = " (Tailscale)";

    /// <summary>
    /// An address tab's text above its QR code: <paramref name="status"/> (<see cref="StatusLines"/> joined), a blank line and the scan hint;
    /// Tailscale's headed by <see cref="TailscaleNote"/> and with <see cref="TailscaleScanHint"/> (later on 2026-10-14). The HTTPS tab's Funnel
    /// note follows <paramref name="audience"/> (2026-11-01, <see cref="FunnelNoteFor"/>). The <c>localhost</c> tab has no QR code (2026-11-08),
    /// so <see cref="LocalLinkHint"/> takes the scan hint's place. Pinned.
    /// </summary>
    public static string LinkTabText(string status, WebUiLinkKind kind, WebUiHttps? https = null, WebUiAudience audience = WebUiAudience.LocalAreaNetwork) => kind switch
    {
        WebUiLinkKind.Https => (https is { Detected: false } ? HttpsTypedNote : HttpsDetectedNote)
            + (FunnelNoteFor(https, audience) is { } funnel ? "\n" + funnel : "") + "\n" + status + "\n\n" + TailscaleScanHint + "\n",
        // Beside a detected HTTPS tab, Tailscale's is the fallback (2026-10-31, the user's call: both shown); beside a typed one, whose proxy
        // may not be Tailscale, it keeps its own note (2026-11-01, the review's P4-2).
        WebUiLinkKind.Tailscale => (https is { Detected: true } ? TailscaleFallbackNote : TailscaleNote) + "\n" + status + "\n\n" + TailscaleScanHint + "\n",
        WebUiLinkKind.Localhost => status + "\n\n" + LocalLinkHint + "\n",
        _ => status + "\n\n" + ScanHint + "\n",
    };

    /// <summary>An address tab's title: <see cref="HttpsTabTitle"/> for the HTTPS link, else the host the link names (2026-10-31).</summary>
    public static string LinkTabTitle(WebUiLink link)
    {
        ArgumentNullException.ThrowIfNull(link);
        return link.Kind == WebUiLinkKind.Https ? HttpsTabTitle : LinkTabTitle(link.Url);
    }

    /// <summary>Under the link: what holding it means. Pinned.</summary>
    public const string TokenWarning = "The code and the link hold the token: share them only with people you trust. Alt+R makes a new one.";

    /// <summary>The on/off button's key on <c>/webui</c>'s pane (2026-10-14, the user's ask: <c>📱 Web UI │ enabled │ lan │ …</c>).</summary>
    public const char EnabledKey = 'e';

    /// <summary>What the pane's hint calls the on/off button: <c>e = on/off</c>. Pinned.</summary>
    public const string EnabledWord = "on/off";

    /// <summary>The on/off button on <c>/webui</c>'s strip, first after the label: what <i>Web UI</i> is now, <c>● enabled</c> or <c>○ disabled</c> (the glyphs of <c>/process</c>' running and ended, 2026-12-18). Pinned.</summary>
    public static string EnabledButton(bool on) => on ? "● enabled" : "○ disabled";

    /// <summary>The reach button's key on <c>/webui</c>'s pane (2026-10-14, the user's ask): l, the button reading lan or local.</summary>
    public const char ReachKey = 'l';

    /// <summary>What the pane's hint calls the reach button: <c>l = lan/local</c>. Pinned.</summary>
    public const string ReachWord = "lan/local";

    /// <summary>The reset button's key on <c>/webui</c>'s pane (later on 2026-10-14, the user's ask: <c>/webui reset</c> as a button, its yes too).</summary>
    public const char ResetKey = 'r';

    /// <summary>What the pane's hint calls the reset button: <c>r = new token</c>. Pinned.</summary>
    public const string ResetWord = "new token";

    /// <summary>The reset button on <c>/webui</c>'s strip, after the reach: a new sign-in token, after a yes. Pinned.</summary>
    public const string ResetButton = "↺ reset";   // the glyph 2026-12-18, as "↺ restore defaults"

    /// <summary>The reach button on <c>/webui</c>'s strip, after the on/off one: <i>WebUI › Reach</i> now, <c>⇄ lan</c> or <c>⌂ local</c> (the glyphs 2026-12-18, the user's ask). Pinned.</summary>
    public static string ReachButton(WebUiAudience audience) => (audience == WebUiAudience.Local ? "⌂ " : "⇄ ") + WebUiReach.Name(audience);

    /// <summary>An address's tab title: the host the link names.</summary>
    public static string LinkTabTitle(string link) => Uri.TryCreate(link, UriKind.Absolute, out var uri) ? uri.Host : link;

    // ── To the page ───────────────────────────────────────────────────────────

    /// <summary>A pasted sign-in whose token does not match (2026-10-15). Never echoes it.</summary>
    public const string SignInWrong = "That isn't the sign-in link or token: copy it again from /webui at the PC.";

    /// <summary>An API call without the cookie.</summary>
    public const string SignInNeeded = "Sign in first: open the link /webui shows in the app.";

    /// <summary>An API of the Chat tab while <i>WebUI › Chat</i> is off (later on 2026-10-15); the page goes to <c>/</c>.</summary>
    public const string ChatTabOff = "The Chat tab is off: WebUI › Chat in /settings › Client › WebUI turns it on.";

    /// <summary>An API of the Home tab while <i>WebUI › Home</i> is off (later on 2026-10-15).</summary>
    public const string HomeTabOff = "The Home tab is off: WebUI › Home in /settings › Client › WebUI turns it on.";

    /// <summary>An API of the Shopping tab while <i>WebUI › Shopping</i> is off (later on 2026-10-15); bare <c>/shopping</c> from the page too.</summary>
    public const string ShoppingTabOff = "The Shopping tab is off: WebUI › Shopping in /settings › Client › WebUI turns it on.";

    /// <summary>
    /// An API of the Video tab while the tab is off (2026-10-16; <i>WebUI › Video</i> since later that day, <i>YouTube open links
    /// in</i> <c>webui-window</c> until then), and <c>/youtube list</c> typed in Chat then.
    /// </summary>
    public const string YouTubeTabOff = "The Video tab is off: WebUI › Video in /settings › Client › WebUI turns it on.";

    /// <summary>The sentence for a tab that is off; each tab named (2026-10-16: a newcomer never reads another tab's).</summary>
    public static string TabOff(WebTab tab) => tab switch
    {
        WebTab.Chat => ChatTabOff,
        WebTab.Home => HomeTabOff,
        WebTab.Shopping => ShoppingTabOff,
        WebTab.YouTube => YouTubeTabOff,
        _ => "",
    };

    /// <summary>A POST without JSON and the header.</summary>
    public const string PostRefused = "Refused: not from the Web UI's own page.";

    /// <summary>A body that did not read.</summary>
    public const string BadRequest = "The request did not read.";

    // ── Commands from the page (later on 2026-10-14) ──────────────────────────

    /// <summary>Any command while <i>WebUI › Commands</i> is off.</summary>
    public const string CommandsOff = "Commands from the Web UI are off: WebUI › Commands in /settings › Client › WebUI turns them on.";

    /// <summary>A command kept for the PC (<see cref="App.WebCommands.Never"/>).</summary>
    public static string PcOnly(string word) => word + " runs at the PC only.";

    /// <summary><c>/shell</c>'s purge and setting forms from the page (2026-12-01): a phone never changes the shell's guards. Pinned.</summary>
    public static string ShellGuardsPcOnly(string word) => word + " changes the shell's guards, so it runs at the PC only.";

    /// <summary><c>/shell doctor --try</c> from the page (2026-12-04): it runs a shell line through <c>/cmd</c>, which is the PC's. Pinned.</summary>
    public const string ShellTryPcOnly = "/shell doctor --try runs a shell line, so it runs at the PC only.";

    /// <summary>The page's refusal of <c>/comfy doctor --try</c> (2026-12-13). Pinned.</summary>
    public const string ComfyTryPcOnly = "/comfy doctor --try makes a picture on the PC, so it runs at the PC only.";

    /// <summary>A form that opens a window or a pane only the PC has, and the form that works here when there is one.</summary>
    public static string OpensPane(string word, string? works) =>
        word + " opens a pane or a window at the PC, so it runs there." + (works is null ? "" : " Here: " + works + ".");

    /// <summary><c>/loop</c> over a command the page refuses (later on 2026-10-15): that command's own reason.</summary>
    public static string LoopRefused(string reason) => "/loop: " + reason;

    /// <summary>A command whose tools are switched off.</summary>
    public static string Needs(string word, string setting) => word + " needs " + setting + " on (/tools).";

    /// <summary>A word the app does not know: the page offers to send the line as a message.</summary>
    public static string UnknownCommand(string word) => "Unknown command: " + word + ". Type / to see the list.";

    /// <summary>Bare <c>/shopping</c> and <c>/shopping add</c>: the page has a shopping list of its own.</summary>
    public const string UseShoppingPage = "The shopping list is this page's Shopping tab; /shopping add <items> adds from here.";

    /// <summary>Bare <c>/about</c> (2026-11-08, the user's pick): the page has an About card behind ☰.</summary>
    public const string UseAboutPage = "The version, licenses and source code are on this page's ☰ › About.";

    /// <summary>
    /// <c>/ha camera</c> (2026-11-13, the user's pick: refused with a pointer, nothing opened at the PC): the page's Home tab has a still for each
    /// camera on the home bar — only those (the review of 2026-11-13: its rooms list no cameras), so it promises no more.
    /// </summary>
    public const string UseHomeCamerasPage = "A camera on the home bar has a still on this page's Home tab: tap its tile. /ha camera shows any camera at the PC.";

    /// <summary>The audit line of a command from the page: its word, the address and the verdict, never its words.</summary>
    public static string CommandLogLine(string word, IPAddress? remote, string verdict) =>
        "Web UI command " + word + " from " + Where(remote) + ": " + verdict + ".";

    /// <summary>A command the screen refused as it took the line (the settings changed meanwhile, or the server would be walked).</summary>
    public static string RefusedAtDispatch(string reason) => "From the Web UI: " + reason;

    /// <summary><c>/model &lt;id&gt;</c> or <c>/reasoning</c> from the page while the connect would scan for a server.</summary>
    public const string WouldScan = "the server would be looked for (none saved is in use): pick it at the PC.";

    /// <summary><c>/model &lt;id&gt;</c> from the page naming an embedded model not installed.</summary>
    public const string WouldInstall = "that embedded model is not installed: install it at the PC.";

    /// <summary><c>/tts on</c> or <c>/stt on</c> from the page while its models would be downloaded first (2026-10-19).</summary>
    public static string WouldDownload(string word) => word + " on would download its models first: turn it on at the PC.";

    /// <summary>A post past its rate limit (2026-10-15, <see cref="WebRateLimit"/>); the page does not try again by itself.</summary>
    public const string SlowDown = "Slow down: too many in a row. Try again in a moment.";

    /// <summary>An empty message.</summary>
    public const string EmptyMessage = "Nothing to send.";

    /// <summary>A message over the cap. Pinned.</summary>
    public static string TooLong(int maxBytes) => "Too long: a message holds at most " + (maxBytes / 1024).ToString(CultureInfo.InvariantCulture) + " KB.";

    /// <summary>Too many messages waiting. Pinned.</summary>
    public static string QueueFull(int max) => "The queue is full: " + max.ToString(CultureInfo.InvariantCulture) + " messages wait already.";

    /// <summary>Stop with nothing to stop.</summary>
    public const string NothingToStop = "Nothing is running.";

    /// <summary>Stop while only a model loads.</summary>
    public const string LoadingNoStop = "The model is loading; that is stopped at the PC (Esc or Ctrl+C).";

    /// <summary>An answer to an ask already answered or gone.</summary>
    public const string AskGone = "That question was answered or withdrawn.";

    /// <summary>An answer whose questions are not the ask's (a count that differs). Pinned.</summary>
    public const string AskIncomplete = "Answer every question first.";

    // ── ask_user's form (2026-11-24, the ask_user plan): the words shared with the PC's pane where it has them ──

    /// <summary>The tag beside a recommended option, the pane's word.</summary>
    public const string AskRecommended = App.QuestionMenu.RecommendedWord;

    /// <summary>A text question's box, empty: the pane's row.</summary>
    public const string AskTyped = App.QuestionMenu.TextRow;

    /// <summary>The line by Submit: <c>2 of 3 answered</c>; {0} and {1} filled by the page.</summary>
    public const string AskAnswered = "{0} of {1} answered";

    /// <summary>The decline's button, and what the PC's notice and the log say the page chose.</summary>
    public const string AskDecline = "Decline";

    /// <summary>The decline's note box, empty.</summary>
    public const string AskDeclineNote = "A note for the model (optional)";

    /// <summary>The note box's button.</summary>
    public const string AskSend = "Send";

    /// <summary>A choice the ask does not have.</summary>
    public const string NoSuchChoice = "That is not one of the choices.";

    /// <summary>A shopping line gone meanwhile.</summary>
    public const string NoSuchItem = "That line is gone from the list.";

    /// <summary>After a picture's name on the page: its file is gone, or the server would not serve it (later on 2026-10-14).</summary>
    public const string PictureGone = "is no longer there.";

    /// <summary>After a picture's name on the page: its file is over what the server decodes for a thumbnail.</summary>
    public const string PictureTooLarge = "is too large to show here; tap to open the original.";

    /// <summary>The overlay's link to the picture's original.</summary>
    public const string OpenOriginal = "Open original";

    /// <summary>A pick card's way out (later on 2026-10-14): nothing chosen.</summary>
    public const string CancelChoice = "Cancel";

    /// <summary>An info card's close.</summary>
    public const string CloseChoice = "Close";

    /// <summary>The most a list card carries, in UTF-16 characters (about 256 KB).</summary>
    public const int MaxInfoChars = 256 * 1024;

    /// <summary>Ahead of a list card cut to <see cref="MaxInfoChars"/>: its first part left out.</summary>
    public const string InfoCutNote = "(the first part is left out: the whole list is at the PC)";

    /// <summary>A rewind from the page whose message carried pictures, PDFs or pasted blocks: they come back at the PC alone.</summary>
    public const string RewindAttachmentsNotice = "(the message's pictures, PDFs and pasted blocks come back on the PC's line only: rewind there to send them again)";

    /// <summary>The page's offer under an unknown command: send the line as a message instead.</summary>
    public const string SendAsMessage = "Send as a message";

    /// <summary>The page's offer under <c>//word</c>: the command meant, put on the draft (the line follows).</summary>
    public const string UseLine = "Use";

    /// <summary>The page's line when a command put a text on its draft (<c>/prompts &lt;n&gt;</c>, <c>/rewind</c>).</summary>
    public const string DraftFilled = "Put on the draft.";

    /// <summary>The page's undo of a filled draft.</summary>
    public const string Undo = "Undo";

    /// <summary>The status row's word while the PC works with no label to show (2026-10-15: no pane at the PC).</summary>
    public const string Working = "working";

    /// <summary>The ✕ inside the page's message box (later on 2026-10-15): its label.</summary>
    public const string ClearDraft = "Clear the draft";

    /// <summary>The page's line after the ✕, with <see cref="Undo"/>.</summary>
    public const string DraftCleared = "Draft cleared.";

    /// <summary>The floating chevrons' labels (↕ until 2026-12-27; later on 2026-10-15): every fold opened, or closed again.</summary>
    public const string ExpandAll = "Expand all";

    public const string CollapseAll = "Collapse all";

    /// <summary>The floating ⤒ and ⤓ (later on 2026-10-15).</summary>
    public const string ToTop = "To the top";

    public const string ToBottom = "To the bottom";

    /// <summary>The floating 🎞️ and the drawer's region (later on 2026-10-15).</summary>
    public const string StripButton = "Pictures";

    /// <summary>The drawer's head for one picture, and for more (<c>{0}</c> the count): two words, as the page can't decline a noun.</summary>
    public const string StripOne = "1 picture";

    public const string StripMany = "{0} pictures";

    /// <summary>
    /// Under the first waiting messages over the message box, how many more there are (<c>{0}</c>; 2026-12-28, the last-10 review's #48): a tap
    /// opens the Queue panel, which lists them all.
    /// </summary>
    public const string QueuedMore = "+{0} more";

    /// <summary>The drawer's ✕.</summary>
    public const string CloseStrip = "Close the pictures";

    /// <summary>The overlay's tag while it follows new pictures, on the newest slot (later on 2026-10-15), and its label for a screen reader.</summary>
    public const string Live = "live";

    public const string LiveLabel = "following new pictures";

    /// <summary>A strip picture the page picked that the strip no longer holds, or with the strip off.</summary>
    public const string NoSuchPicture = "That picture is no longer in the strip.";

    // ── The page's saved prompts (later on 2026-10-15) ──

    /// <summary>What the page opens for bare <c>/prompts</c>.</summary>
    public const string OpenPrompts = "prompts";

    /// <summary>The Favorites sheet's name in a command's answer (2026-11-29).</summary>
    public const string OpenFavorites = "favorites";

    /// <summary>A Page line that reached the PC (never by the page's own path): what it is.</summary>
    public const string OpensOnThePage = "That opens on the page itself.";

    /// <summary>The sheet's prompts tab with nothing saved (2026-10-16: the page saves them too).</summary>
    public const string PromptsNone = "No prompts yet. ⇪ saves the draft as one.";

    /// <summary>A history row's ➤, and a saved prompt's tap since 2026-10-16 (its label, before the prompt).</summary>
    public const string PromptsSend = "Send this prompt";

    /// <summary>A saved prompt's ✎ (2026-10-16, the user's ask, when a tap came to send): the prompt on the message line, ahead of what's there.</summary>
    public const string PromptsToDraft = "Put on the message line";

    /// <summary>A long list's filter.</summary>
    public const string Filter = "Filter";

    // ── The sheet's tabs, its ⇪ and its 🗑️ (2026-10-16, the user's ask) ──

    /// <summary>The Queue panel's name, and without its glyph the draft bar's ⏳'s (2026-12-27, the user's ask; the 🗂️ sheet's third tab until then).</summary>
    public const string QueueTab = "⏳ Queue";

    /// <summary>The Prompts panel's name, and 📣's, as <see cref="QueueTab"/>.</summary>
    public const string PromptsTab = "📣 Prompts";

    /// <summary>The 🗂️ sheet's last two tabs, the other way round there: History, then Memory.</summary>
    public const string MemoryTab = "💾 Memory";

    public const string HistoryTab = "🕘 History";

    /// <summary>The memory tab with none saved.</summary>
    public const string MemoryNone = "No memories yet. ⇪ saves the draft as one.";

    /// <summary>The history tab with nothing in it.</summary>
    public const string HistoryNone = "No messages in the history yet.";

    /// <summary>The bar's ⇪ on the prompts and memory tabs: the PC's Prompts pane's own words (2026-12-03, the review's #78), one name for one action.</summary>
    public const string SaveDraft = Prompts.SavedPromptText.FromDraftButton;

    /// <summary>⇪ with an empty draft, and a memory save of nothing.</summary>
    public const string DraftEmpty = "The draft is empty: type the text to save first.";

    /// <summary>A row's 🗑️, and its label once armed.</summary>
    public const string DeleteRow = "Delete";

    public const string DeleteRowArmed = "Delete?";

    /// <summary>The history tab's clear all, and its label once armed.</summary>
    public const string ClearAll = "🗑️ clear all";

    public const string ClearAllArmed = "Clear all?";

    /// <summary>A memory turned off, after its text.</summary>
    public const string MemoryOff = "off";

    /// <summary>A memory saved for the PC's current folder only, and one for another folder (2026-11-21, feature idea #6); never the path.</summary>
    public const string MemoryHere = "this folder";

    public const string MemoryElsewhere = Memory.MemoryText.OtherFolderMark;   // the pane's words (2026-11-22, the review's #115)

    /// <summary>The memory tab's line while <i>Memory mode</i> is off.</summary>
    public const string MemoryModeOff = "Memory is off: the model doesn't see these (/memory read-write turns it on).";

    /// <summary>A delete of a saved prompt that is gone already.</summary>
    public const string PromptGone = "That prompt is no longer saved.";

    /// <summary>A delete of a memory that is gone already.</summary>
    public const string MemoryGone = "That memory is no longer saved.";

    /// <summary>A memory the store could not remove (the file could not be written).</summary>
    public const string MemoryNotRemoved = "Could not remove the memory; the log has the reason.";

    // ── The 💾 tab's edit and off/on (2026-10-18, the user's ask) ──

    /// <summary>A memory's text, the button that opens its editor (its name for a screen reader, before the text).</summary>
    public const string MemoryEdit = "Edit this memory";

    /// <summary>The editor's buttons.</summary>
    public const string MemoryEditSave = "Save";

    public const string MemoryEditCancel = "Cancel";

    /// <summary>The editor's off/on button, by the memory's state.</summary>
    public const string MemoryTurnOff = "Turn off";

    public const string MemoryTurnOn = "Turn on";

    /// <summary>An edit to nothing (the page's Save is off while the text is empty; a post that sends one).</summary>
    public const string MemoryEditEmpty = "A memory cannot be empty; delete it instead.";

    /// <summary>An off/on post that says neither.</summary>
    public const string MemoryToggleUnsaid = "Say whether to turn the memory off or on.";

    /// <summary>The PC's hint row after the page saved a prompt (its number at the PC) or deleted one.</summary>
    public static string PromptSavedFlash(int number) => "📱 saved prompt " + number.ToString(CultureInfo.InvariantCulture);

    public const string PromptDeletedFlash = "📱 deleted a prompt";

    /// <summary>The PC's hint row after the page saved a memory or deleted one.</summary>
    public const string MemorySavedFlash = "📱 saved a memory";

    public const string MemoryDeletedFlash = "📱 deleted a memory";

    /// <summary>The PC's hint row after the page edited a memory, or turned one off or on (2026-10-18).</summary>
    public const string MemoryEditedFlash = "📱 edited a memory";

    public const string MemoryDisabledFlash = "📱 turned a memory off";

    public const string MemoryEnabledFlash = "📱 turned a memory on";

    /// <summary>The PC's hint row after the page cleared the message history.</summary>
    public static string HistoryClearedFlash(int count) => "📱 cleared " + App.ChatScreen.HistoryMessages(count);

    /// <summary>The PC's flash for the page's favorites Clear (2026-11-29): what the clear said, from the phone.</summary>
    public static string FavoritesClearedFlash(string said) => "📱 " + said.Trim('(', ')');

    /// <summary>The audit lines for the sheet's changes: what changed and from where, never a prompt's or a memory's text (the log is shareable).</summary>
    public static string PromptSavedLogLine(int number, IPAddress? remote) =>
        "Web UI saved prompt " + number.ToString(CultureInfo.InvariantCulture) + " from " + Where(remote) + ".";

    public static string PromptDeletedLogLine(IPAddress? remote) => "Web UI deleted a prompt from " + Where(remote) + ".";

    public static string MemorySavedLogLine(IPAddress? remote) => "Web UI saved a memory from " + Where(remote) + ".";

    public static string MemoryDeletedLogLine(IPAddress? remote) => "Web UI deleted a memory from " + Where(remote) + ".";

    public static string MemoryEditedLogLine(IPAddress? remote) => "Web UI edited a memory from " + Where(remote) + ".";

    public static string MemoryToggledLogLine(bool off, IPAddress? remote) => "Web UI turned a memory " + (off ? "off" : "on") + " from " + Where(remote) + ".";

    public static string HistoryClearedLogLine(int count, IPAddress? remote) =>
        "Web UI cleared the message history (" + App.ChatScreen.HistoryMessages(count) + ") from " + Where(remote) + ".";

    // ── The held queue (2026-10-17, the user's question: under Queue cancel mode hold the page's lines waited with nothing saying why) ──

    /// <summary>The banner over the page's waiting lines while they are held after a cancel.</summary>
    public const string QueueHeld = "Held after a cancel: these wait until a reply ends or you resume.";

    /// <summary>The banner's button.</summary>
    public const string Resume = "Resume";

    /// <summary>The page's Resume with nothing held (a reply ended meanwhile).</summary>
    public const string NotHeld = "Nothing is held.";

    /// <summary>The PC's hint row after the page's Resume.</summary>
    public const string QueueResumedFlash = "📱 resumed the queue";

    /// <summary>The audit line.</summary>
    public static string QueueResumedLogLine(IPAddress? remote) => "Web UI resumed the held queue from " + Where(remote) + ".";

    // ── The 🗂️ sheet (2026-11-16, plan lucid-roaming-lantern: #40 sessions, #41 made files, #42 the queue; one sheet with the 📣 sheet since 2026-12-26) ──

    /// <summary>🗂️'s name, and its sheet's: its four tabs in their order (six on 2026-12-26; Queue and Prompts have their own buttons since 2026-12-27).</summary>
    public const string ManageButton = "Sessions, files, history and memory";

    /// <summary>The sheet's ✕.</summary>
    public const string CloseManage = "Close the sheet";

    /// <summary>The 🗂️ sheet's first two tabs, in their order; the Sessions tab wears the PC's Sessions glyph.</summary>
    public const string SessionsTab = "💬 Sessions";

    public const string FilesTab = "📄 Files";

    /// <summary>What the page opens for bare <c>/queue</c>, and the Queue panel's name in manage.js.</summary>
    public const string OpenQueue = "queue";

    /// <summary>What the page opens for bare <c>/sessions</c>, and the Sessions tab's name in the sheet's list.</summary>
    public const string OpenSessions = "sessions";

    /// <summary>What the page opens for <c>/sessions here</c> (2026-11-22, the review's #52): the Sessions tab with this folder's rows alone.</summary>
    public const string OpenSessionsHere = "sessionsHere";

    /// <summary>
    /// <c>/queue send|mode|cancel …</c> typed on the page: its panel has them, named by its own label (a review, 2026-11-21).
    /// </summary>
    public const string UseQueueTab = "The queue's send and modes are in the " + QueueTab + " panel here: bare /queue opens it.";

    // ── The Queue panel (2026-11-16, #42) ──

    /// <summary>The tab with nothing waiting, over its controls.</summary>
    public const string QueueNone = "Nothing waiting.";

    /// <summary>The tab's two parts.</summary>
    public const string QueueAtPc = "At the PC";

    public const string QueueFromPage = "From the pages";   // every page's lines, not only this one's (2026-11-16, the review's #25)

    /// <summary>The tab's ➤.</summary>
    public const string QueueSendNow = "➤ Send now";

    /// <summary>The two rows of choices: the settings' own names.</summary>
    public const string QueueModeLabel = "Queue mode";

    public const string QueueCancelLabel = "Queue cancel mode";

    /// <summary>A row's ✕, and its label once armed.</summary>
    public const string RemoveRow = "Take back";

    public const string RemoveRowArmed = "Take back?";

    /// <summary>A chord's line (a 👥 or a resume waiting): no ✕, and this says why.</summary>
    public const string QueueChordLine = "The app's own line: it runs when the PC is free.";

    /// <summary>A ✕ on a line that went meanwhile (sent, or taken back from another page).</summary>
    public const string LineGone = "That line is no longer waiting.";

    /// <summary>The PC's hint row and the audit line after the page took back one of the PC's lines.</summary>
    public static string QueueRemovedFlash(string label) => "📱 took back: " + label;

    public static string QueueRemovedLogLine(string label, IPAddress? remote) => "Web UI took back the queued line " + Diagnostics.LogText.Quoted(label) + " from " + Where(remote) + ".";

    /// <summary>A page's own line taken back: flashed and logged, never printed (the line is the page's).</summary>
    public const string PageLineRemovedFlash = "📱 took back a line it sent";

    public static string PageLineRemovedLogLine(IPAddress? remote) => "Web UI took back a line it sent from " + Where(remote) + ".";

    /// <summary>The Queue panel's ➤ Send now.</summary>
    public static string QueueSentFlash(string label) => "📱 sent now: " + label;

    public static string QueueSentLogLine(string label, IPAddress? remote) => "Web UI sent the queued line " + Diagnostics.LogText.Quoted(label) + " now from " + Where(remote) + ".";

    /// <summary>A mode set from the Queue panel: the setting's name and its new word.</summary>
    public static string QueueModeFlash(string setting, string word) => "📱 " + setting + ": " + word;

    public static string QueueModeLogLine(string setting, string word, IPAddress? remote) => "Web UI set " + setting + " to " + word + " from " + Where(remote) + ".";

    // ── The Sessions tab (2026-11-16, #40) ──

    /// <summary>The tab with no stored session (none with Session logging off, so no "yet").</summary>
    public const string SessionsNone = "No stored sessions.";

    /// <summary>A filter or search with no row.</summary>
    public const string SessionsNoMatch = "Nothing matches.";

    /// <summary>The filter box's placeholder and label: past three letters it also searches what was said.</summary>
    public const string SessionsFilter = "Filter, or search what was said";

    /// <summary>The divider over the full-text hits.</summary>
    public const string SessionsFound = "Found in the conversation";

    /// <summary>A row's second line once its first tap armed it.</summary>
    public const string SessionsArmed = "tap again to resume";

    /// <summary>The current session's mark.</summary>
    public const string SessionsCurrent = "this conversation";

    /// <summary>The mark of a session of the PC's folder in force (2026-11-21, feature idea #4): no other folder's path reaches the page.</summary>
    public const string SessionsHere = Sessions.SessionText.HereMark;

    /// <summary>The Sessions tab showing this folder's rows alone, with none (#52).</summary>
    public const string SessionsNoneHere = Sessions.SessionText.NoneHere;

    /// <summary>The note while the PC is busy: a reply or botchat, or a model loading.</summary>
    public const string SessionsBusy = "The PC is busy; resume once it's free.";

    public const string SessionsLoading = "A model is loading; resume once it's ready.";

    /// <summary>Above the rows with Session logging off: the stored ones still resume, as at the PC.</summary>
    public const string SessionsNotSaved = "This conversation isn't saved: Session logging is off.";

    /// <summary>A resume after the PC switched profile: the ids are the old profile's.</summary>
    public const string ProfileSwitched = "The PC switched profile; reopen the sheet.";

    /// <summary>A resume while a code audit, gap review or Ralph loop runs: a phone can't see the loop it would derail.</summary>
    public const string ResumeNotUnderLoop = "A code audit, gap review or Ralph loop is running; stop it at the PC first.";

    /// <summary>A resume while another of the page's own lines (a 👥 or a resume) waits for the idle line.</summary>
    public const string ChordWaiting = "The page's last tap is still waiting at the PC.";

    /// <summary>The PC's hint row and the audit line for a resume from the page.</summary>
    public static string SessionResumedFlash(long id) => "📱 resumed session " + Sessions.SessionText.Id(id);

    public static string SessionResumeLogLine(long id, IPAddress? remote) => "Web UI resumed session " + Sessions.SessionText.Id(id) + " from " + Where(remote) + ".";

    // ── The 🗂️ sheet's Files tab (2026-11-16, plan lucid-roaming-lantern #41) ──

    /// <summary>The Files tab with nothing made in this conversation, or nothing still there.</summary>
    public const string FilesNone = "No files made in this conversation yet.";

    /// <summary>The 🗂️ sheet's note when a tab's read didn't reach the PC (2026-11-16, the review's #111: the sheet opened silently empty before).</summary>
    public const string ManageReadFailed = "Couldn't read this from the PC.";

    /// <summary>Under the rows when the list let older entries go.</summary>
    public const string FilesTrimmed = "Older files aren't listed.";

    /// <summary>Above the rows: what is listed, and what isn't.</summary>
    public const string FilesHint = "Files the file tools made or changed; not a shell command's or a script's.";

    /// <summary>A made file opened from the page (audit, spaced per file).</summary>
    public static string MadeFileOpenedLogLine(string name, WebUiOrigin origin)
    {
        ArgumentNullException.ThrowIfNull(origin);
        return "Web UI opened the made file " + Diagnostics.LogText.Quoted(name) + " for " + Where(origin) + ".";   // a model-chosen name, quoted (#66)
    }

    /// <summary>A made file not served: gone, or unreadable (Debug).</summary>
    public static string MadeFileGoneDebug(string name, string why) => "Web UI: the made file " + Diagnostics.LogText.Quoted(name) + " was not served: " + why;

    // ── The page's 📎 (2026-11-16, plan lucid-roaming-lantern #39): pictures and PDFs sent from the phone ──

    /// <summary>The 📎's label.</summary>
    public const string AttachButton = "Attach a picture or PDF";

    /// <summary>A chip's ✕.</summary>
    public const string AttachRemove = "Remove";

    /// <summary>A chip whose upload met the rate limit and waits to try again.</summary>
    public const string AttachWaiting = "waiting";

    /// <summary>A PDF's chip, before its size.</summary>
    public const string AttachPdf = "PDF";

    /// <summary>A file over the cap, refused on the page before any byte goes (and a bare 413).</summary>
    public static readonly string AttachTooBig = "Over " + Files.FileText.Size(Files.ImageFile.MaxFileBytes) + "; too big to send.";

    /// <summary>A pick of more than there is room for: <c>{0}</c> how many were left out. The server's fifth says it with 1.</summary>
    public static readonly string AttachRoom = WebUiSession.MaxHeldPerPage.ToString(System.Globalization.CultureInfo.InvariantCulture) + " at a time; {0} not added.";

    /// <summary>A fifth upload for a page (409).</summary>
    public static readonly string AttachFull = AttachRoom.Replace("{0}", "1", StringComparison.Ordinal);

    /// <summary>An upload whose connection dropped.</summary>
    public const string AttachStopped = "The upload stopped; try again.";

    /// <summary>A send whose chip failed meanwhile: it went without that one.</summary>
    public const string AttachLeftOut = "An attachment didn't upload; the message went without it.";

    /// <summary>An upload that is neither a picture nor a PDF (415).</summary>
    public const string AttachNotPicture = "Only a picture or a PDF can be sent.";

    /// <summary>A HEIF photo the PC's codecs can't read (422): what to change on the phone.</summary>
    public const string AttachHeic = "This picture's format can't be read on the PC; choose Most Compatible in the iPhone's camera settings.";

    /// <summary>A photo over the pixel cap that reached the server (422).</summary>
    public static readonly string AttachTooManyPixels = "This photo has more than " + (Files.ImageFile.MaxPixels / 1_000_000).ToString(System.Globalization.CultureInfo.InvariantCulture)
        + " megapixels; choose a lower resolution in the camera's settings.";

    /// <summary>A picture the codecs refused (422).</summary>
    public const string AttachUnreadable = "This picture can't be read.";

    /// <summary>An upload past the bytes held in all (507).</summary>
    public const string AttachTooMuch = "Too many pictures waiting; send or remove some.";

    /// <summary>An upload that arrived across a profile switch (409): dropped, never held under the new profile.</summary>
    public const string AttachProfileSwitched = "The PC switched profile; send it again.";

    /// <summary>A send naming an upload let go after its time: said once, the line going without it.</summary>
    public static readonly string AttachExpired = string.Create(CultureInfo.InvariantCulture, $"An attachment was let go after {(int)WebUiSession.HeldFor.TotalMinutes} minutes; add it again.");

    /// <summary>A give-back past the caps: the oldest let go to make room.</summary>
    public const string AttachTrimmed = "The oldest attachment was let go to make room.";

    /// <summary>A command with attachments (the PC's rule: they go with a message).</summary>
    public const string AttachCommand = "A command can't carry attachments; send them with a message.";

    /// <summary>
    /// A phone attachment not saved, as the page reads it (the PC's warning names the file and the system's reason, which names the PC's
    /// path): a picture still went, a PDF didn't.
    /// </summary>
    public static string PhoneNotSaved(int number, bool pdf) => pdf
        ? PhonePdfLabel(number) + " couldn't be sent."
        : UI.PasteBlocks.DrawnImageLabel(number) + " wasn't saved on the PC; it was sent without a file.";

    /// <summary>The PC's warning for a phone PDF whose save failed (the reason names the file): left off, the rest going.</summary>
    public static string PhonePdfNotSavedWarning(int number, string why) => PhonePdfLabel(number) + " from the phone was not saved (" + why + "); it is left off.";

    /// <summary>A phone PDF's bare label before it has a file (2026-11-16, the review's #43: one spelling): <c>[📄 #2]</c>, as the line draws it.</summary>
    public static string PhonePdfLabel(int number) => UI.PasteBlocks.DrawnDocumentLabel(number);

    /// <summary>The log's line for a phone PDF left off, with the reason.</summary>
    public static string PhonePdfLeftOffLogLine(string why) => "A phone PDF was left off: " + why;

    /// <summary>The log's line for a phone attachment whose save failed, named in words as the paste lines are.</summary>
    public static string PhoneNotSavedLogLine(int number, bool pdf, string why) =>
        (pdf ? "[PDF #" + number.ToString(CultureInfo.InvariantCulture) + "]" : UI.PasteBlocks.ImageLabel(number)) + " from the phone not saved: " + why;

    /// <summary>The log's line for a phone attachment saved, with its path under the images folder.</summary>
    public static string PhoneSavedLogLine(bool pdf, string relative) => "A phone " + (pdf ? "PDF" : "picture") + " saved as " + relative;

    /// <summary>An upload held (audit): its kind and size, never a name (the phone's is never sent).</summary>
    public static string AttachLogLine(string kind, string size, IPAddress? remote) => "Web UI took a " + kind + " (" + size + ") from " + Where(remote) + ".";

    // ── The status row's 🧠 (2026-10-17, the user's ask: no sign on the page that a reflection held the server, and no way to stop it) ──

    /// <summary>The 🧠's label while a reflection runs, and once the first tap armed it.</summary>
    public const string LearnCancel = "A reflection is running: tap twice to cancel it";

    public const string LearnCancelArmed = "Tap again to cancel the reflection";

    /// <summary>The page's cancel with no reflection running (it ended between the status and the tap).</summary>
    public const string NoReflection = "No reflection is running.";

    /// <summary>The PC's hint row after the page canceled the reflection.</summary>
    public const string LearnCancelledFlash = "📱 canceled the reflection";

    /// <summary>The audit line.</summary>
    public static string LearnCancelledLogLine(IPAddress? remote) => "Web UI canceled the reflection from " + Where(remote) + ".";

    // ── The status row's ⏭️ during a botchat (2026-11-12, plan what-would-it-take-tingly-ullman): ESC's step at the PC ──

    /// <summary>The ⏭️'s label.</summary>
    public const string Skip = "Skip: the voice, then the bot, then the chat, as Esc does at the PC";

    /// <summary>The page's ⏭️ with no botchat, or between its waits (nothing for ESC to stop).</summary>
    public const string NothingToSkip = "Nothing to skip right now.";

    /// <summary>The page's ⏭️ while a question or a pane is open: it has the keys.</summary>
    public const string AnswerFirst = "Answer the open question first.";

    /// <summary>The PC's hint row after the page's ⏭️.</summary>
    public const string BotSkippedFlash = "📱 skipped in the botchat";

    /// <summary>The audit line.</summary>
    public static string BotSkipLogLine(IPAddress? remote) => "Web UI skipped in the botchat from " + Where(remote) + ".";

    // ── The status row's 👥 after a botchat (2026-11-14, the user's ask): the PC's 👥 and Ctrl+Alt+B on the page ──
    // Its refusals are the typed /botchat --resume's own (BotChat.NothingToResumeError, BotChat.ResumeOtherProfileError).

    /// <summary>The 👥's label.</summary>
    public const string BotResume = "Resume the last botchat, as Ctrl+Alt+B does at the PC";

    /// <summary>The PC's hint row after the page's 👥: the line runs as a chord, with no row of its own.</summary>
    public const string BotResumedFlash = "📱 resumed the botchat";

    /// <summary>The audit line.</summary>
    public static string BotResumeLogLine(IPAddress? remote) => "Web UI resumed the botchat from " + Where(remote) + ".";

    // ── The header's model and reasoning level (2026-12-27, the user's ask): a tap opens /model's or /reasoning's picker ──

    /// <summary>The level's tooltip and label, <c>{0}</c> its word.</summary>
    public const string ReasoningTitle = "Reasoning: {0}";

    /// <summary>After the level's and the model's tooltips while a tap opens their pickers (<i>WebUI › Commands</i> on).</summary>
    public const string TapToChange = "tap to change";

    /// <summary>The PC's hint row after a tap: <paramref name="command"/> runs as a chord, with no row of its own.</summary>
    public static string PickerFlash(string command) => Glyph + "opened " + command + " on the page";

    /// <summary>The audit line.</summary>
    public static string PickerLogLine(string command, IPAddress? remote) => "Web UI opened " + command + " from " + Where(remote) + ".";

    /// <summary>A picker that is neither of the two; the page never asks for one.</summary>
    public const string NoSuchPicker = "The header opens the model's picker or the reasoning level's.";

    // ── The page's 🗑️ (later on 2026-10-15) ──

    /// <summary>The overlay's 🗑️, and its label once armed.</summary>
    public const string DeletePicture = "Delete";

    public const string DeleteArmed = "Tap again to delete";

    /// <summary>A delete of a picture neither the transcript nor the strip holds, or whose file is gone already.</summary>
    public const string PictureNotHere = "That picture is no longer here.";

    /// <summary>A delete of a picture with no file of its own (pasted, a camera watch frame).</summary>
    public const string PictureHasNoFile = "That picture has no file of its own to delete.";

    /// <summary>The page's 🗑️ on a favorite (2026-11-29, the picture favorites): refused, as at the PC.</summary>
    public const string PictureIsFavorite = "★ a favorite: unmark it first.";

    /// <summary>The page's 🗑️ while the favorites can't be read (2026-11-29, review #32): refused, since it might be one.</summary>
    public const string FavoritesUnreadable = "The favorites couldn't be read, so nothing was deleted: try again at the PC.";

    /// <summary>A ☆ on a picture with no lasting file (2026-11-29, G28: a page-only picture or a temporary copy).</summary>
    public const string PictureNotMarkable = "This picture has no lasting file to mark: save it at the PC first.";

    /// <summary>The log's line for a favorites act from the page (2026-11-29).</summary>
    public static string FavoriteLogLine(string said, System.Net.IPAddress? remote) => "Web UI favorites: " + said + (remote is null ? "" : " (from " + remote + ")");

    /// <summary>The page's note after a delete: where it went (the Trash on a Mac).</summary>
    public static string PictureDeleted(string name, Files.DeleteWay way) => way switch
    {
        Files.DeleteWay.Recycled => "Moved " + name + " to the " + Files.FileText.RecycleBinName + ".",
        Files.DeleteWay.DeletedNoBin => "Deleted " + name + " (no " + Files.FileText.RecycleBinName + " on that drive).",
        _ => "Deleted " + name + ".",
    };

    /// <summary>A delete the system refused; the picture stays.</summary>
    public static string PictureDeleteFailed(string name, string detail) => "Could not delete " + name + ": " + detail;

    /// <summary>The log line for a delete that failed after the page stopped waiting: the name alone, never the path.</summary>
    public static string PictureDeleteFailedLogLine(string name, string detail, IPAddress? remote) =>
        "Web UI could not delete \"" + name + "\" for " + Where(remote) + ": " + detail;

    /// <summary>A delete the PC did not finish within the request's wait.</summary>
    public static string StillDeleting(string name) => name + " is still being deleted at the PC.";

    /// <summary>The PC's hint row after the page deleted a picture.</summary>
    public static string PictureDeletedFlash(string name, Files.DeleteWay way) =>
        "📱 " + (way == Files.DeleteWay.Recycled ? "moved " + name + " to the " + Files.FileText.RecycleBinName : "deleted " + name);

    /// <summary>The audit line: the name alone, never the path.</summary>
    public static string PictureDeletedLogLine(string name, Files.DeleteWay way, IPAddress? remote) =>
        "Web UI deleted \"" + name + "\"" + (way == Files.DeleteWay.Recycled ? " (to the " + Files.FileText.RecycleBinName + ")" : "") + " from " + Where(remote) + ".";

    /// <summary>The page's own words, sent with every snapshot.</summary>
    public static readonly WebWords Words = new(PictureGone, PictureTooLarge, OpenOriginal, SendAsMessage, UseLine, DraftFilled, Undo, Working, CloseChoice,
        UI.TranscriptRenderer.NoReplyText, UI.ThinkingFoldText.LiveBare, EntryGone,
        ClearDraft, DraftCleared, ExpandAll, CollapseAll, ToTop, ToBottom, StripButton, StripOne, StripMany, CloseStrip, Live, LiveLabel, DeletePicture, DeleteArmed, PromptsNone, PromptsSend, PromptsToDraft, Filter,
        PromptsTab, MemoryTab, HistoryTab, MemoryNone, HistoryNone, SaveDraft, DraftEmpty, DeleteRow, DeleteRowArmed, ClearAll, ClearAllArmed, MemoryOff,
        MemoryModeOff,
        BotCheckHint, BotCheckPicture, BotCheckZoom, BotCheckScrollUp, BotCheckScrollDown, BotCheckTypeHere, BotCheckSend, BotCheckEnter, BotCheckBackspace, BotCheckTab,
        BotCheckStalled, LearnCancel, LearnCancelArmed, Resume,
        MemoryEdit, MemoryEditSave, MemoryEditCancel, MemoryTurnOff, MemoryTurnOn,
        Skip, BotResume,
        VoiceMic, VoiceListening, VoiceTranscribing, VoiceCancel, VoiceSpeakOn, VoiceSpeakOff,
        VoiceHeardNothing, VoiceNeedsHttps, VoiceMicRefused, VoiceFailed,
        ManageButton, CloseManage, SessionsTab, FilesTab, QueueTab, QueueNone, QueueAtPc, QueueFromPage, QueueSendNow, QueueModeLabel,
        QueueCancelLabel, RemoveRow, RemoveRowArmed, QueueChordLine,
        SessionsNone, SessionsNoMatch, SessionsFilter, SessionsFound, SessionsArmed, SessionsCurrent, SessionsHere, SessionsBusy, SessionsLoading, SessionsNotSaved,
        FilesNone, FilesTrimmed, FilesHint,
        AttachButton, AttachRemove, AttachWaiting, AttachTooBig, AttachRoom, AttachStopped, AttachLeftOut, AttachPdf, ManageReadFailed,
        MemoryHere, MemoryElsewhere, SessionsNoneHere,
        AskRecommended, AskTyped, AskAnswered, AskDecline, AskDeclineNote, AskSend,
        App.PrivateText.PageTitle,   // the header's 🕶️ title (2026-11-25)
        ReasoningTitle, TapToChange, QueuedMore);

    // ── A bot check's card (2026-10-17): the Browser window on the page while a check runs in it ──

    /// <summary>The line under the picture.</summary>
    public const string BotCheckHint = "This is the PC's Browser window. Tap to click; touch and hold to press and hold.";

    /// <summary>The picture's alternative text.</summary>
    public const string BotCheckPicture = "The PC's Browser window";

    /// <summary>The zoom button's name (fit, 2×, 3×).</summary>
    public const string BotCheckZoom = "Zoom";

    /// <summary>The scroll buttons' names.</summary>
    public const string BotCheckScrollUp = "Scroll up";
    public const string BotCheckScrollDown = "Scroll down";

    /// <summary>The text box's placeholder.</summary>
    public const string BotCheckTypeHere = "Type into the window";

    /// <summary>The text box's button.</summary>
    public const string BotCheckSend = "Type";

    /// <summary>The key buttons' names.</summary>
    public const string BotCheckEnter = "Enter";
    public const string BotCheckBackspace = "Backspace";
    public const string BotCheckTab = "Tab";

    /// <summary>Over the last picture while the window isn't drawing.</summary>
    public const string BotCheckStalled = "The window isn't drawing right now (is the PC asleep?). Give up, or wait and it may come back.";

    /// <summary>A bot check card's input or picture refused with WebUI › Bot check off.</summary>
    public const string BotCheckControlOff = "WebUI › Bot check is off: the page can't see or drive the Browser window.";

    /// <summary>A picture or input for a check that is over, or never was.</summary>
    public const string BotCheckGone = "That bot check is over.";

    /// <summary>
    /// An input the window didn't take while its check still runs (2026-10-19, the code review: the page under it reloading, a slow window); the
    /// card stays live, where <see cref="BotCheckGone"/> ends it.
    /// </summary>
    public const string BotCheckMissed = "That didn't reach the Browser window; try again.";

    /// <summary>The PC's hint row when a page first drives a check.</summary>
    public static string BotCheckDrivenFlash(string host) => "📱 the Web UI is driving the bot check on " + host;

    /// <summary>The audit line when a page first drives a check: the address, never what it types.</summary>
    public static string BotCheckDrivenLogLine(string host, IPAddress? remote) => "The Web UI at " + Where(remote) + " is driving the bot check on " + host + ".";

    /// <summary>A folded entry whose text the page asked for after the transcript let it go (2026-10-15).</summary>
    public const string EntryGone = "(no longer available)";

    /// <summary>The shopping page's store picker (2026-10-15).</summary>
    public const string StoreLabel = "Store";

    /// <summary>A store the page picked that is gone meanwhile (2026-10-15).</summary>
    public const string NoSuchStore = "That store is gone from the list.";

    /// <summary>A store picked on the page, flashed on the PC's hint row (2026-10-15).</summary>
    public static string StoreFlash(string name) => Glyph + "store: " + name;

    // ── The Shopping tab's list controls (2026-10-16) ────────────────────────

    /// <summary>
    /// The Shopping tab's words for the list's controls (2026-10-16, the user's ask), sent with the list: <see cref="Shopping.ShoppingText"/>'s
    /// button words in its sheets, their double spaces (there for Windows Terminal's two-cell glyphs) collapsed, since a page would show the gap.
    /// The list's own are the page's since 2026-12-27 (the user's pick): words alone, the pane's ⊕, ☑, ☐ and ⊠ looking out of place there.
    /// </summary>
    public static WebShopWords ShopWords { get; } = new(
        AddPlaceholder: "Add items: 2 milk, eggs",
        Add: "Add",
        Past: "🕘 past items",
        PastTitle: "Bought before",
        Filter: "Filter the past items",
        NoMatch: UI.MenuFilter.NoMatchLine("{0}"),
        Forget: "Forget",
        ForgetArmed: "Tap again to forget",
        TickAll: "Tick all",
        UntickAll: "Untick all",
        Clear: "Clear ticked",
        ClearArmed: "Tap again to clear the ticked lines",
        Options: "{0}: options",
        Less: Collapsed(Shopping.ShoppingText.LessButton),
        More: Collapsed(Shopping.ShoppingText.MoreButton),
        Quantity: "Quantity",
        Rename: Collapsed(Shopping.ShoppingText.RenameButton),
        Save: "Save",
        Remove: "🗑️ remove",
        RemoveArmed: "Tap again to remove",
        Close: "Close",
        Gone: NoSuchItem,
        Place: Shopping.ShoppingText.PlaceButton,
        PlaceFilter: "Filter the places",
        ForgetPlace: Shopping.ShoppingText.ForgetPlaceRow,
        ForgetPlaceArmed: "Tap again to forget where it is",
        PlaceFailed: PlacesNotRead,
        PastFailed: PastNotRead,
        ClearAgain: TapAgain);

    /// <summary>What Shopping's <i>Clear ticked</i> and the Video tab's <i>Clear all</i> say while armed (2026-12-27): short, so the second tap finds them where the first did.</summary>
    public const string TapAgain = "Tap again";

    /// <summary>The Shopping tab's count in its header (2026-12-27, the user's ask: the list gets the screen): the lines still open.</summary>
    public static string ToGet(int open) => open.ToString(CultureInfo.InvariantCulture) + " to get";

    /// <summary>An empty list's sentence, <see cref="Shopping.ShoppingText.List"/>'s own.</summary>
    public const string ListEmpty = "The list is empty.";

    /// <summary>The ⌖ place sheet's read failed (2026-11-07, the code review: the sheet stayed empty and said nothing). Close it and try again.</summary>
    public const string PlacesNotRead = "Couldn't read the places. Close this and try again.";

    /// <summary>The 🕘 past items' read failed (2026-12-26, the last-10 review's #72: that sheet stayed blank too).</summary>
    public const string PastNotRead = "Couldn't read the past items. Close this and try again.";

    /// <summary>A button word with its runs of spaces made one.</summary>
    internal static string Collapsed(string text) => string.Join(' ', text.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The add box posted with no item in it (2026-10-16; the page keeps its + disabled while it is blank).</summary>
    public const string NothingToAdd = "Type an item to add: commas between several, a quantity before or after (2 milk, eggs).";

    /// <summary>One add with more than <paramref name="max"/> items, refused whole (2026-10-16).</summary>
    public static string TooManyToAdd(int max) => "Too many at once: add at most " + max.ToString(CultureInfo.InvariantCulture) + " items in one go.";

    /// <summary>A past item gone meanwhile (2026-10-16): re-added already, forgotten, or put back on the list from the PC.</summary>
    public const string NoSuchPastItem = "That item is no longer among the past items.";

    /// <summary>Lines added from the page, flashed on the PC's hint row (2026-10-16): the first three, then how many more.</summary>
    public static string AddedFlash(IReadOnlyList<string> lines) => Glyph + "added: " + FirstFew(lines);

    /// <summary>A past item forgotten from the page, flashed on the PC's hint row (2026-10-16).</summary>
    public static string ForgotFlash(string name) => Glyph + "forgot: " + name;

    /// <summary>A line's quantity changed from the page, flashed on the PC's hint row (2026-10-16): the line as it now reads.</summary>
    public static string QuantityFlash(string line) => Glyph + "quantity: " + line;

    /// <summary>A line renamed from the page, flashed on the PC's hint row (2026-10-16).</summary>
    public static string RenamedFlash(string from, string to) => Glyph + "renamed: " + from + " → " + to;

    /// <summary>A line placed from the page, or its place forgotten (null <paramref name="where"/>), flashed on the PC's hint row (2026-11-06).</summary>
    public static string PlacedFlash(string name, string? where) => Glyph + (where is null ? "forgot the place of: " + name : "placed: " + name + " → " + where);

    /// <summary>A store with no layout, on the ⌖ place sheet (2026-11-06): <see cref="Shopping.ShoppingText.NoLayoutYet"/> names the PC's keys, which a phone has none of.</summary>
    public static string NoLayoutOnPage(Shopping.ShopStore shop) => shop.Name + " has no aisles or sections yet: add them at the PC, or ask the model.";

    /// <summary>The store changed while the ⌖ place sheet was open (2026-11-06): its rows were another store's.</summary>
    public static string PlaceStoreChanged(Shopping.ShopStore shop) => "The store changed to " + shop.Name + " meanwhile: pick the place again.";

    /// <summary>⌖ place's post naming none or more than one of a location, a section or forget (2026-11-06; the page sends one).</summary>
    public const string PlaceNeedsOne = "Pick one place for the line.";

    /// <summary>A location or section that isn't the store's, gone since the ⌖ place sheet opened (2026-11-06).</summary>
    public static string NoSuchPlace(Shopping.ShopStore shop) => "That place is gone from " + shop.Name + ".";

    /// <summary>A line removed from the page, flashed on the PC's hint row (2026-10-16).</summary>
    public static string RemovedFlash(string line) => Glyph + "removed: " + line;

    /// <summary>Every line ticked or unticked from the page, flashed on the PC's hint row (2026-10-16).</summary>
    public static string CheckedAllFlash(int count, bool on) => Glyph + (on ? "ticked all: " : "unticked all: ") + Lines(count);

    /// <summary>The ticked lines cleared from the page, flashed on the PC's hint row (2026-10-16).</summary>
    public static string ClearedFlash(int count) => Glyph + "cleared the ticked: " + Lines(count);

    private static string FirstFew(IReadOnlyList<string> lines) =>
        string.Join(", ", lines.Take(3)) + (lines.Count > 3 ? " and " + (lines.Count - 3).ToString(CultureInfo.InvariantCulture) + " more" : "");

    private static string Lines(int count) => count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " line" : " lines");

    // ── The Home tab (2026-10-15) ─────────────────────────────────────────────

    /// <summary>
    /// Every Home action while <i>WebUI › Home</i> is off: a page from before the switch (later on 2026-10-15, the tab itself goes with the
    /// setting, so the host answers its 404 first; this is the backstop's 403).
    /// </summary>
    public const string HomeControlsOff = HomeTabOff;

    /// <summary>A tile, an action or a scene gone or changed since the page read it.</summary>
    public const string HomeChanged = "That changed since the page read it: look again.";

    /// <summary>No URL or token for Home Assistant: the path built from the tabs' own titles (2026-12-06, review #41: it said /settings, where no Home tab is).</summary>
    public const string HomeNotSetUp = "Home Assistant isn't set up: /tools › " + App.ToolsText.HomeTabTitle + " › " + App.ToolsText.HomeAssistantTabTitle + ".";

    /// <summary>The live feed opening.</summary>
    public const string HomeConnecting = "Connecting to Home Assistant…";

    /// <summary>The live feed lost, trying again.</summary>
    public static string HomeRetrying(string? error) => "Home Assistant can't be reached" + (string.IsNullOrWhiteSpace(error) ? "" : " (" + error.TrimEnd('.') + ")") + "; trying again.";

    /// <summary>The token refused.</summary>
    public const string HomeUnauthorized = "Home Assistant refused the token: set a new one at the PC.";

    /// <summary>A question for Assist over the cap.</summary>
    public static string HomeSayTooLong(int max) => "Too long: a question holds at most " + max.ToString(CultureInfo.InvariantCulture) + " characters.";

    /// <summary>A question while another is asked.</summary>
    public const string HomeSayBusy = "Home Assistant is still answering the last one.";

    /// <summary>The video remote with no window open.</summary>
    public const string NoVideo = "No video is open at the PC.";

    /// <summary><see cref="NoVideo"/> for where the router plays now (2026-10-16): the PC's words, or the Video tab's.</summary>
    public static string NoVideoIn(Viewer.VideoPlace place) => place == Viewer.VideoPlace.WebTab ? "No video is open in the Video tab." : NoVideo;

    /// <summary>Home's video card: where the video plays (2026-10-16), from its snapshot's place.</summary>
    public static string VideoWhere(Viewer.VideoPlace place) => place == Viewer.VideoPlace.WebTab ? "in the Video tab" : "on the PC";

    // ── The Video tab (2026-10-16) ─────────────────────────────────────────

    /// <summary>
    /// A player the page could not make, as the model and the status read it: YouTube's script never came (no internet, a blocker), or
    /// another reason. The page's own reason is never shown raw.
    /// </summary>
    public static string PlayerFailed(string? reason) => reason switch
    {
        "api" => "the Web UI's Video tab could not load YouTube's player (no internet on the phone, or a blocker stopped it).",
        _ => "the Web UI's Video tab could not start YouTube's player.",
    };

    /// <summary>The empty message box's ghost text (2026-12-26, the user's pick), the terminal's lead; the commands the page can run follow it.</summary>
    public const string GhostLead = "Type a message";

    /// <summary>The banner a page shows instead of leaving for a waiting video: a link to the tab.</summary>
    public const string WatchBanner = "▶ A video is waiting — Watch";

    /// <summary>The Video tab's words, made here as every word the pages show (<see cref="WebVideoWords"/>).</summary>
    public static WebVideoWords VideoWords { get; } = new(
        Waiting: "Playing on another page",
        PlayHere: "Play here",
        TapForSound: "Tap the video's speaker for sound",
        TapToStart: "Tap the video to start",
        Idle: "Nothing is playing here. Ask in Chat for a video, and it plays on this tab.",
        Loading: "Loading YouTube's player…",
        Failed: "YouTube's player didn't load: is this phone online?",
        Closed: "The video was closed.")
    {
        // The video filling the browser's window, the page's chrome out of the way, without the screen's full screen (2026-10-20).
        Windowed = "⛶ Fill window",
        ExitWindowed = "✕ Exit",
        // The loaded video's chapters under the player, a tap seeking to one (2026-12-07, feature idea #52).
        Chapters = "Chapters",
        // A video file from the PC (2026-11-12, the video-files plan).
        Files = new WebFileWords(
            Tag: "file on the PC",
            Failed: "This video file won't play in this browser: its format or codec isn't one it plays, or it couldn't be read.",
            NoPicture: "This video file plays sound but no picture here: it has no video, or its video codec isn't one this browser shows.",
            Gone: "This video file is no longer on the PC: it was moved or deleted."),
        // The saved list under the player (later on 2026-10-16).
        Saved = new WebSavedWords(
            NoMatch: UI.MenuFilter.NoMatchLine("{0}"),
            Details: "Details and moves",
            MoveUp: "Move up",
            MoveDown: "Move down",
            MoveTop: "Move to the top",
            MoveBottom: "Move to the bottom",
            Delete: "Remove",
            DeleteArmed: "Tap again to remove",
            ClearAll: "Clear all",
            ClearArmed: "Tap again to clear all",
            ClearAgain: TapAgain,
            SavePlaying: "☆ Save the playing video",
            Saved: "★ Saved",
            Looking: YouTube.YouTubeText.LookingUpTitles,
            SaveList: "☆ Save the playlist",
            ListSaved: "★ Playlist saved",
            PlaylistMark: YouTube.YouTubeText.PlaylistMark,
            Watched: "✓ Watched",
            NotWatched: "Not watched",
            Rewind: "↺ Rewind"),
    };

    /// <summary>
    /// The saved list's filter, saying how many it goes over (2026-12-27, the user's ask: a line over the list until then), playlists apart as
    /// <see cref="YouTube.YouTubeText.SavedCaption"/> counts them: <c>Filter 12 videos and 1 playlist</c>.
    /// </summary>
    public static string SavedFilter(int count, int playlists = 0)
    {
        static string Of(int n, string word) => n.ToString(CultureInfo.InvariantCulture) + " " + word + (n == 1 ? "" : "s");
        int videos = Math.Max(0, count - playlists);
        return "Filter " + (playlists <= 0 ? Of(videos, "video") : videos == 0 ? Of(playlists, "playlist") : Of(videos, "video") + " and " + Of(playlists, "playlist"));
    }

    /// <summary>A saved list's play from a page whose stream isn't open (later on 2026-10-16): it reconnects by itself.</summary>
    public const string YouTubePageNotConnected = "This page isn't connected to the app right now; try again in a moment.";

    /// <summary>A saved video gone meanwhile (later on 2026-10-16): removed at the PC or on another page.</summary>
    public const string SavedVideoGone = "That video is no longer saved.";

    /// <summary>A move that is none of up, down, top, bottom (later on 2026-10-16).</summary>
    public const string SavedMoveUnknown = "A move is up, down, top or bottom.";

    /// <summary>A mark that is none of watched, unwatched, start (2027-01-01).</summary>
    public const string SavedMarkUnknown = "A mark is watched, unwatched or start.";

    /// <summary>The PC's hint row as the Video tab marks a saved video watched or not, or rewinds it (2027-01-01).</summary>
    public const string SavedMarkFlash = Glyph + "Video tab: changed a saved video's place";

    /// <summary>The PC's hint row as the Video tab plays a saved video (later on 2026-10-16).</summary>
    public const string SavedPlayFlash = Glyph + "Video tab: playing a saved video";

    /// <summary>The PC's hint row as the Video tab removes a saved video.</summary>
    public const string SavedRemoveFlash = Glyph + "Video tab: removed a saved video";

    /// <summary>The PC's hint row as the Video tab clears the saved videos.</summary>
    public const string SavedClearFlash = Glyph + "Video tab: cleared the saved videos";

    /// <summary>The PC's hint row as the Video tab moves a saved video.</summary>
    public const string SavedMoveFlash = Glyph + "Video tab: moved a saved video";

    /// <summary>The PC's hint row as the Video tab saves the playing video.</summary>
    public const string SavedSaveFlash = Glyph + "Video tab: saved the playing video";

    /// <summary>The PC's hint-row flash for the playlist's ☆ (2026-11-08).</summary>
    public const string SavedSaveListFlash = Glyph + "Video tab: saved the playing playlist";

    /// <summary>A saved list's change from the page (audit, no titles): <paramref name="what"/> is <c>played</c>, <c>removed</c>, <c>cleared</c>, <c>moved</c>, <c>marked</c> or <c>saved</c>.</summary>
    public static string SavedLogLine(string what, IPAddress? remote, bool playlist = false) =>
        "Web UI: the Video tab " + what + " " + (what == "cleared" ? "the saved videos" : playlist ? "a saved playlist" : "a saved video") + " from " + Where(remote) + ".";

    /// <summary><c>/youtube list</c> typed in the page's Chat (later on 2026-10-16), or the bare <c>/youtube</c> (2026-10-18): the Video tab's saved list does it.</summary>
    public const string UseYouTubePage = "The saved videos (/youtube, /youtube list) are on the Video tab here: its saved list plays, moves and removes them.";

    /// <summary>
    /// The Resume button's words (2026-10-16): <c>Resume "Big Buck Bunny" at 3:12</c>; the id for a video with no title yet; a playlist's entry.
    /// The time from <see cref="YouTube.YouTubeIds.FormatTime"/>, so the phone and the PC's lines read alike.
    /// </summary>
    public static string ResumeLabel(string? title, string? videoId, string? playlistId, int? entry, double start)
    {
        string what = !string.IsNullOrWhiteSpace(title) ? "\"" + title + "\""
            : videoId is not null ? "video " + videoId
            : "playlist " + playlistId;
        string inList = playlistId is not null && entry is { } at ? " (entry " + (at + 1).ToString(CultureInfo.InvariantCulture) + ")" : "";
        string time = start > 0 ? " at " + YouTube.YouTubeIds.FormatTime(start) : " from the start";
        return "Resume " + what + inList + time;
    }

    /// <summary>The PC's hint row as a page takes playback with Play here.</summary>
    public const string YouTubeClaimFlash = Glyph + "Video tab: playing here now";

    /// <summary>The PC's hint row as a page's Resume tap starts the last video.</summary>
    public const string YouTubeResumeFlash = Glyph + "Video tab: resumed";

    /// <summary>A page took playback with Play here (audit).</summary>
    public static string YouTubeClaimLogLine(IPAddress? remote) => "Web UI: a Video tab took playback from " + Where(remote) + ".";

    /// <summary>A page's Resume tap (audit).</summary>
    public static string YouTubeResumeLogLine(IPAddress? remote) => "Web UI: a Video tab resumed the last video from " + Where(remote) + ".";

    /// <summary>A page became the Video tab's owner, first come or promoted (audit).</summary>
    public static string YouTubeOwnerLogLine(IPAddress? remote) => "Web UI: a Video tab became the player from " + Where(remote) + ".";

    /// <summary>The player moved to the tab in view, for its coming into view or a play (audit; later on 2026-10-16).</summary>
    public static string YouTubeMovedLogLine(IPAddress? remote) => "Web UI: the player moved to the Video tab in view from " + Where(remote) + ".";

    // ── The Video tab's Debug lines (later on 2026-10-16: the user's log held two lines for the whole muddle) ──────────────────────
    // A page by its first four characters and its address, never its whole id.

    private static string PageName(string page, IPAddress? remote) => "page " + (page.Length > 4 ? page[..4] : page) + " (" + Where(remote) + ")";

    /// <summary>A page's stream attached: in view or not, owner or waiting.</summary>
    public static string YouTubeAttachDebug(string page, IPAddress? remote, bool visible, bool owner) =>
        "Video tab: " + PageName(page, remote) + " attached " + (visible ? "in view" : "hidden") + ", " + (owner ? "the player" : "waiting") + ".";

    /// <summary>A page's stream detached.</summary>
    public static string YouTubeDetachDebug(string page, IPAddress? remote, bool owner) =>
        "Video tab: " + PageName(page, remote) + " detached" + (owner ? " (the player: its grace starts)" : "") + ".";

    /// <summary>A page came into view or left it.</summary>
    public static string YouTubeSeenDebug(string page, IPAddress? remote, bool visible, bool was) =>
        "Video tab: " + PageName(page, remote) + (visible ? " in view" : " hidden") + (visible == was ? " (unchanged)" : "") + ".";

    /// <summary>A play's fate: loaded, held, or loaded once a page showed (with the page), or held (none).</summary>
    public static string YouTubePlayDebug(string what, string? page, IPAddress? remote) =>
        "Video tab: a play " + what + (page is null ? "" : " " + PageName(page, remote)) + ".";

    /// <summary>The owner's <c>page</c> report: read as a reload, or ignored as the script the video was just given to.</summary>
    public static string YouTubePageReportDebug(string page, IPAddress? remote, bool acted) =>
        "Video tab: " + PageName(page, remote) + (acted ? " reloaded: its video closed" : " reported its script, the one just given the video: ignored") + ".";

    /// <summary>A claim honored, or ignored as the browser's reconnect repeating one.</summary>
    public static string YouTubeClaimDebug(string page, IPAddress? remote, bool honored) =>
        "Video tab: " + PageName(page, remote) + (honored ? " claimed the player" : " repeated a claim (a reconnect): ignored") + ".";

    /// <summary>YouTube's refusal on the tab, as the window logs its own.</summary>
    public static string YouTubeRefusedLogLine(string? id, int code) =>
        "YouTube refused video " + id + " in the player on the Web UI's Video tab (error " + code.ToString(CultureInfo.InvariantCulture) + ").";

    /// <summary>A video's chapters couldn't be read for the Video tab (2026-12-07); the page lists none.</summary>
    public static string ChaptersFailedLogLine(string id, string reason) =>
        "Video tab: video " + id + "'s chapters couldn't be read (" + reason + ").";

    // ── Video files on the Video tab (2026-11-12, the video-files plan) ─────────────────────────────────────────────────────────

    /// <summary><see cref="YouTubeRefusedLogLine"/>'s file form: the file and its media error (or the app's own code).</summary>
    public static string VideoFileRefusedLogLine(string? name, int code) =>
        "The video file " + name + " didn't play on the Web UI's Video tab (media error " + code.ToString(CultureInfo.InvariantCulture) + ").";

    /// <summary>The Video tab's held video dropped after <c>YouTubeText.HoldFor</c> with no tab to take it (moved here 2026-11-13).</summary>
    public const string VideoHeldTooLongLogLine = "Web UI: a video waited for a Video tab too long and was dropped.";

    /// <summary>
    /// A video file's Resume offer dropped after <c>YouTubeText.HoldFor</c> (2026-11-13, the review's fix): its token stops being served
    /// and the owner page's Resume goes.
    /// </summary>
    public static string VideoFileOfferExpiredLogLine(string? name) =>
        "Web UI: the Resume offer for the video file " + name + " expired; its address is no longer served.";

    /// <summary><see cref="VideoFileReadDebug"/>'s reason for a file that shrank under the copy (moved here from <c>MediaFileServer</c>, 2026-11-13).</summary>
    public const string VideoFileShrank = "it got shorter while it was sent";

    /// <summary>A video file not served: gone, or unreadable (Debug).</summary>
    public static string VideoFileGoneDebug(string name, string why) => "Web UI: the video file " + name + " was not served: " + why;

    /// <summary>A video file's copy stopped on the file's side (Debug).</summary>
    public static string VideoFileReadDebug(string name, string why) => "Web UI: reading the video file " + name + " stopped: " + why;

    /// <summary>The model card's server for the embedded model.</summary>
    public const string EmbeddedServer = "embedded";

    /// <summary>The model card's server for a Docker container.</summary>
    public static string DockerServer(string container) => "Docker: " + container;

    /// <summary>The model card's server for the Claude Code server.</summary>
    public const string ClaudeCodeServer = "Claude Code";

    /// <summary>A room's lights on of all, on the Home tab's room box (2026-10-16): <c>3 of 5 on</c>.</summary>
    public static string RoomLightsOn(int on, int total) =>
        on.ToString(CultureInfo.InvariantCulture) + " of " + total.ToString(CultureInfo.InvariantCulture) + " on";

    /// <summary>In a Home sheet whose first read failed (2026-12-27, the last-10 review's #13): it stands empty until one lands.</summary>
    public const string HomeSheetNotRead = "Couldn't read this. Trying again…";

    /// <summary>The Home tab's own words.</summary>
    public static readonly WebHomeWords HomeWords = new(
        HomeControlsOff, "Rooms", "Scenes", "All lights", "Actions", "Ask the house", "Ask", "Now playing", "The PC", "Model", "Yes", "No", CloseChoice, "loading", "busy", "window", "down", "up", "↻ Refresh", "Fetching…", HomeSheetNotRead);

    /// <summary>A home action from the page, flashed on the PC's hint row: the device and the service.</summary>
    public static string HomeFlash(string name, string service) => Glyph + name + ": " + service.Replace('_', ' ');

    /// <summary>A question for Assist from the page, flashed on the PC's hint row (never its words).</summary>
    public const string HomeSayFlash = Glyph + "asked Home Assistant";

    /// <summary>The video remote from the page, flashed on the PC's hint row.</summary>
    public static string HomeVideoFlash(string action) => Glyph + "video: " + action;

    /// <summary>A home action from the page (audit): the device, the service, the address.</summary>
    public static string HomeLogLine(string name, string call, IPAddress? remote) => "Web UI called " + call + " on \"" + name + "\" from " + Where(remote) + ".";

    /// <summary>A camera's still served to the page (2026-10-27, audit): the camera and the address, one line per still served.</summary>
    public static string HomeCameraLogLine(string name, IPAddress? remote) => "Web UI showed a still from \"" + name + "\" to " + Where(remote) + ".";

    /// <summary>
    /// A camera's still that failed in a way Home Assistant gave no words for (2026-10-27, the review): the page reads this, never the
    /// exception's own text, which is logged instead. Pinned.
    /// </summary>
    public static string HomeCameraFailed(string name) => name + ": the still could not be fetched; the PC's log says why";

    /// <summary>A question for Assist from the page (audit): its length alone, never its words.</summary>
    public static string HomeSayLogLine(int length, IPAddress? remote) =>
        "Web UI asked Home Assistant (" + length.ToString(CultureInfo.InvariantCulture) + " characters) from " + Where(remote) + ".";

    /// <summary>The video remote from the page (audit).</summary>
    public static string HomeVideoLogLine(string action, IPAddress? remote) => "Web UI told the video to " + action + " from " + Where(remote) + ".";

    /// <summary>A write the shopping list refused.</summary>
    public const string ShoppingWriteFailed = "The shopping list could not be written.";

    // ── The log ───────────────────────────────────────────────────────────────

    /// <summary>A browser signed in (audit). Pinned.</summary>
    public static string SignedInLogLine(WebUiOrigin origin) => "Web UI: a browser signed in from " + Where(origin) + ".";

    /// <summary>A sign-in with a wrong token. Pinned.</summary>
    public static string SignInFailedLogLine(WebUiOrigin origin) => "Web UI: a sign-in with a wrong or old token from " + Where(origin) + " was refused.";

    /// <summary>
    /// A browser at an address that is not private, or Funnel's from the internet, under <c>lan</c> (2026-11-01, the review's P1-3: a proxied
    /// request named by its origin, never 127.0.0.1). Pinned.
    /// </summary>
    public static string RefusedRemoteLogLine(WebUiOrigin origin)
    {
        ArgumentNullException.ThrowIfNull(origin);
        return "Web UI: refused a connection from " + Where(origin) + (origin.Funnel ? " (WebUI › Reach lan refuses the internet)." : " (not a private address).");
    }

    /// <summary>A request that failed.</summary>
    public static string RequestFailedLogLine(string path, Exception e) => "Web UI: " + path + " failed: " + e.Message;

    /// <summary>A pane answered from the phone (audit). Pinned.</summary>
    public static string AnsweredLogLine(string title, string choice, IPAddress? remote) =>
        "Web UI answered \"" + title + "\": " + choice + " from " + Where(remote) + ".";

    /// <summary>A store picked from the phone (audit, 2026-10-15).</summary>
    public static string StoreLogLine(string store, IPAddress? remote) => "Web UI made \"" + store + "\" the shopping store from " + Where(remote) + ".";

    /// <summary>A shopping line ticked from the phone (audit).</summary>
    public static string CheckedLogLine(string line, bool on, IPAddress? remote) =>
        "Web UI " + (on ? "ticked" : "unticked") + " \"" + line + "\" from " + Where(remote) + ".";

    /// <summary>Lines added from the phone, typed or a past item again (audit, 2026-10-16): every line as it now reads.</summary>
    public static string AddedLogLine(IReadOnlyList<string> lines, IPAddress? remote) =>
        "Web UI added " + string.Join(", ", lines.Select(l => "\"" + l + "\"")) + " to the shopping list from " + Where(remote) + ".";

    /// <summary>A past item forgotten from the phone (audit, 2026-10-16).</summary>
    public static string ForgotLogLine(string name, IPAddress? remote) => "Web UI forgot the past item \"" + name + "\" from " + Where(remote) + ".";

    /// <summary>A line's quantity changed from the phone (audit, 2026-10-16): the line as it now reads.</summary>
    public static string QuantityLogLine(string line, IPAddress? remote) => "Web UI set the quantity: \"" + line + "\" from " + Where(remote) + ".";

    /// <summary>A line renamed from the phone (audit, 2026-10-16); a merge into another line reads the same.</summary>
    public static string RenamedLogLine(string from, string to, IPAddress? remote) =>
        "Web UI renamed \"" + from + "\" to \"" + to + "\" on the shopping list from " + Where(remote) + ".";

    /// <summary>A line placed from the phone, or its place forgotten (null <paramref name="where"/>) (audit, 2026-11-06).</summary>
    public static string PlacedLogLine(string name, string? where, IPAddress? remote) =>
        (where is null ? "Web UI forgot where \"" + name + "\" is" : "Web UI placed \"" + name + "\" at \"" + where + "\"") + " on the shopping list from " + Where(remote) + ".";

    /// <summary>A line removed from the phone (audit, 2026-10-16).</summary>
    public static string RemovedLogLine(string line, IPAddress? remote) => "Web UI removed \"" + line + "\" from the shopping list from " + Where(remote) + ".";

    /// <summary>Every line ticked or unticked from the phone (audit, 2026-10-16), only when some changed.</summary>
    public static string CheckedAllLogLine(int count, bool on, IPAddress? remote) =>
        "Web UI " + (on ? "ticked" : "unticked") + " every line (" + Lines(count) + ") from " + Where(remote) + ".";

    /// <summary>The ticked lines cleared from the phone (audit, 2026-10-16), only when some went.</summary>
    public static string ClearedLogLine(int count, IPAddress? remote) => "Web UI cleared the ticked lines (" + Lines(count) + ") from " + Where(remote) + ".";

    // ── Voice (2026-11-13, the webui-voice plan) ──────────────────────────────

    /// <summary>The fix a voice failure names when only the Web UI wants voice: <c>/tts on</c> and <c>/stt on</c> would switch the PC's on too. Pinned.</summary>
    public const string VoiceRetryFix = "turn WebUI › Voice off and on at the PC to try again";

    /// <summary>A page started listening, flashed on the PC's hint row like any page action.</summary>
    public const string ListeningFlash = Glyph + "listening on the Web UI";

    /// <summary>A page stopped its own voice (■ on a tail, 🔊 off), flashed on the PC's hint row.</summary>
    public const string VoiceStoppedFlash = Glyph + "stopped the Web UI's voice";

    /// <summary>PC push-to-talk, a wake or the botchat key while a page listens: refused. Pinned.</summary>
    public const string PhoneListeningNotice = "(" + Glyph + "a Web UI page is listening; try again when it's done)";

    /// <summary>A page's 🎤 while the PC or another page listens. Pinned.</summary>
    public const string VoiceBusy = "The PC or another page is listening; try again when it's done.";

    /// <summary>A voice post with <i>WebUI › Voice</i> off, or the Chat tab off. Pinned.</summary>
    public const string VoiceOff = "Voice is off at the PC (/settings › Client › WebUI › Voice).";

    /// <summary>The voice models load at the PC (a connect running). Pinned.</summary>
    public const string VoiceGettingReady = "The PC is getting voice ready; try again in a moment.";

    /// <summary>A side that failed at the PC: <paramref name="detail"/> says what, then the fix that leaves the PC's own voice alone. Pinned.</summary>
    public static string VoiceNotReady(string detail) => "Voice isn't ready at the PC (" + detail.TrimEnd('.') + "); " + VoiceRetryFix + ".";

    /// <summary>🎤's name at rest.</summary>
    public const string VoiceMic = "Speak a message";

    /// <summary>🎤's name while it listens (a second tap sends what was said).</summary>
    public const string VoiceListening = "Listening… tap to send";

    /// <summary>🎤's name while Whisper runs.</summary>
    public const string VoiceTranscribing = "Transcribing…";

    /// <summary>The listen's Cancel button.</summary>
    public const string VoiceCancel = "Cancel the listen";

    /// <summary>🔊's name while on (a tap turns it off).</summary>
    public const string VoiceSpeakOn = "Replies spoken here: tap to stop";

    /// <summary>🔊's name while off.</summary>
    public const string VoiceSpeakOff = "Speak replies here";

    /// <summary>A listen that heard no speech.</summary>
    public const string VoiceHeardNothing = "Heard nothing.";

    /// <summary>🎤 on a page that isn't secure: the browser keeps the microphone from it.</summary>
    public const string VoiceNeedsHttps = "The microphone needs the HTTPS address (/webui shows it).";

    /// <summary>The browser refused the microphone, or has none.</summary>
    public const string VoiceMicRefused = "The browser did not allow the microphone.";

    /// <summary>A listen that failed on the page's side.</summary>
    public const string VoiceFailed = "The listen did not work.";

    /// <summary>A clip that isn't there (another page's, dropped by a stop, never made). Pinned.</summary>
    public const string VoiceClipGone = "That audio is gone.";

    /// <summary>🎤 from a page whose event stream isn't up (a reconnect under way). Pinned.</summary>
    public const string VoiceNoStream = "The page is reconnecting; try again in a moment.";

    /// <summary>A page's listen began: who.</summary>
    public static string ListenStartLogLine(string page, IPAddress? remote) => "Web UI listen on page " + Short(page) + " from " + Where(remote) + " began.";

    /// <summary>A page's listen stalled: its chunks stopped, so what came is transcribed.</summary>
    public static string ListenStalledLogLine(string page) => "Web UI listen on page " + Short(page) + ": the chunks stopped for 3 s; transcribing what came.";

    /// <summary>What a page's listen heard waits for a photo still uploading (2026-12-28).</summary>
    public static string ListenWaitsLogLine(string page) => "Web UI listen on page " + Short(page) + ": a photo is still uploading; the message waits for it.";

    /// <summary>A listen the page named that isn't running (ended, or another page's). Pinned.</summary>
    public const string VoiceListenGone = "That listen has ended.";

    /// <summary>A listen whose chunks stopped coming (the 3 s stall): what came was sent. The <c>failed</c> detail. Pinned.</summary>
    public const string PhoneStoppedSending = "The phone stopped sending audio.";

    /// <summary>A listen that failed at the PC (the recognizer, a busy lock, anything unexpected): the <c>failed</c> detail, with why. Pinned.</summary>
    public static string ListenFailed(string detail) => "Listening failed (" + detail.TrimEnd('.') + ").";

    /// <summary>The log line each page listen leaves: who, how it ended, how much audio. Never the audio or the text.</summary>
    public static string ListenLogLine(string page, string how, TimeSpan audio) =>
        string.Create(CultureInfo.InvariantCulture, $"Web UI listen on page {Short(page)} ended: {how}, {audio.TotalSeconds:F1} s of audio.");

    /// <summary>A page's speech stopped by the app (5 s silent, the page gone, the clip cap): a log line only.</summary>
    public static string VoiceStoppedLogLine(string page, string why) => "Web UI voice on page " + Short(page) + " stopped: " + why + ".";

    /// <summary>A page id as the log names it: its first 8 characters, enough to tell pages apart.</summary>
    private static string Short(string page) => page.Length <= 8 ? page : page[..8];

    /// <summary>An address past a rate limit, once a minute at most (2026-10-15).</summary>
    public static string RateLimitedLogLine(IPAddress? remote, WebRateBucket bucket) => RateLimitedLogLine(Where(remote), bucket);

    /// <summary>Who shares the one sign-in bucket of Funnel's and other proxied addresses (2026-11-01, the review's P1-2, P7-1). Pinned.</summary>
    public const string SharedSignInWhere = "the internet and other proxied addresses";

    /// <summary>A bucket past its limit, named by <paramref name="where"/>: an address, or <see cref="SharedSignInWhere"/>.</summary>
    public static string RateLimitedLogLine(string where, WebRateBucket bucket) =>
        "Web UI: too many " + bucket switch
        {
            WebRateBucket.Act => "taps",
            WebRateBucket.Say => "questions to Home Assistant",
            WebRateBucket.SignIn => "sign-in attempts",
            WebRateBucket.Report => "player reports",
            WebRateBucket.Camera => "camera pictures",
            WebRateBucket.Voice => "voice requests",
            _ => "requests",
        } + " from " + where + "; refused for now.";

    /// <summary>The address and, through a proxy, which one (2026-10-31).</summary>
    private static string Where(WebUiOrigin origin) =>
        Where(origin.Remote) + (origin.Through is not { } through ? ""
            : origin.Funnel ? " through Tailscale Funnel, from the internet"
            : " through " + through);

    /// <summary>An address as the log and the notices name it: a mapped IPv4 address as IPv4, "an unknown address" for none.</summary>
    public static string Where(IPAddress? remote) => remote is null ? "an unknown address" : (remote.IsIPv4MappedToIPv6 ? remote.MapToIPv4() : remote).ToString();

    /// <summary>The app's version, as the pages compare it.</summary>
    public static string Version => typeof(WebUiText).Assembly.GetName().Version?.ToString() ?? "";
}

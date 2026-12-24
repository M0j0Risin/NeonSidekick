using System.Globalization;
using NeonSidekick.Llm.Tools;

namespace NeonSidekick.Web;

/// <summary>
/// The words of the model driving the Browser window (2026-12-09, the twinkling-stream plan's Items #1 to #4): the tools' answers and refusals,
/// the asks, the audit's lines. The model reads most of them; the asks are the user's. Pinned by tests.
/// </summary>
public static class BrowserControlText
{
    /// <summary>
    /// How every answer that carries the driven page starts (Item #4): an older one is told by it and cut to its first line
    /// (<c>ConversationCompactor.StubSupersededBrowserPages</c>), never by the setting, which may have changed since.
    /// </summary>
    public const string PageMarker = "Browser window · ";

    /// <summary>Why the <c>browser_*</c> tools aren't offered on a system with no Browser window to drive (2026-12-13): the Offered tab's note. Pinned.</summary>
    public const string NoWindowHere = "no Browser window here";

    /// <summary>What an older page answer is cut to after its first line (Item #4).</summary>
    public const string Superseded = "(the page as it was then; a later browser result shows it now)";

    /// <summary>How a browser screenshot's file name starts (Item #4: an older one's picture is told by it and dropped).</summary>
    public const string ShotStem = "browser-";

    /// <summary>The audit's category.</summary>
    public const string Category = "Browser";

    public const string NothingOpen = "Nothing is open in the Browser window: open a page with open_url first.";

    public const string Closed = "The Browser window was closed, so the drive stopped. Open a page again with open_url only if the user asks.";

    public const string CheckWaiting = "A bot check shows in the Browser window: ask the user to finish it there, then try again.";

    public const string OwnPage = "that is one of the app's own pages (the Web UI, its sign-in link or a staged PDF), which the model never drives";

    public static string NotWeb(string scheme) => $"only http and https pages can be driven, not {scheme}:";

    public const string DialogMaybe = "The page stopped answering: a dialog may be open in the Browser window. Ask the user to close it, then try again.";

    public const string Changed = "The page changed since that list, so nothing was done. Here it is again: pick the element by its new number.";

    public static string NoSuchElement(int index) => $"There is no element [{index.ToString(CultureInfo.InvariantCulture)}] on the page now. Here is the list again.";

    public static string Covered(int index) =>
        $"Element [{index.ToString(CultureInfo.InvariantCulture)}] is covered by something else on the page (a banner or a dialog), so nothing was clicked: deal with that first.";

    public static string Disabled(int index) => $"Element [{index.ToString(CultureInfo.InvariantCulture)}] is disabled, so nothing was done.";

    public const string FileField = "That is a file upload field, which the model can't fill.";

    /// <summary>
    /// A point click whose target changed while its question was open (2026-12-13, review #33): nothing clicked, as an element's changed target
    /// says <see cref="Changed"/>. Pinned.
    /// </summary>
    public const string PointChanged = "What is at that point changed while the question was open, so nothing was clicked: take a screenshot again.";

    public const string NoShot = "x and y are pixels of a browser_screenshot: take one first.";

    public static string OffShot(int width, int height) =>
        $"That point is off the last screenshot ({width.ToString(CultureInfo.InvariantCulture)}×{height.ToString(CultureInfo.InvariantCulture)} pixels), so nothing was clicked.";

    public const string ElementOrPoint = "Give element (a number from the list) or both x and y (pixels of the last screenshot).";

    public const string NoFocus = "No field has the focus: give element, the field's number in the list.";

    public const string NotAField = "That element takes no typing.";

    /// <summary>The focus moved while a key's question was open (2026-12-11, review #3).</summary>
    public const string FocusMoved = "The focus moved while the question was open, so no key was pressed: read the page again.";

    /// <summary>A load while a screenshot was taken (2026-12-11, review #28).</summary>
    public const string ShotMoved = "The page changed while the picture was taken, so it wasn't kept: take another.";

    public static string HostChanged(string host) => HostChangedLead + $" before the input went, so nothing was sent (it had been on {host}).";

    private const string HostChangedLead = "The page moved to another site";

    /// <summary>A page load on the same site while the act's question was open (2026-12-10, review #34): nothing sent, the page listed again.</summary>
    public const string PageChanged = "A new page loaded while the question was open, so nothing was sent. Here it is now:";

    /// <summary>Whether an input's refusal says the page moved on (<see cref="HostChanged"/>, <see cref="PageChanged"/>): the answer lists the page again.</summary>
    public static bool Moved(string? why) =>
        why is not null && (why.StartsWith(HostChangedLead, StringComparison.Ordinal) || why == PageChanged);

    /// <summary>Keys or typing that went partly (2026-12-10, review #61): what went is said first, then why the rest didn't.</summary>
    public static string RestNotSent(string why) => "The rest wasn't sent: " + why;

    /// <summary>A number no list gave (2026-12-10, review #65): its fingerprint can't be checked, so nothing is done.</summary>
    public static string NotListed(int index) =>
        $"[{index.ToString(CultureInfo.InvariantCulture)}] wasn't in a list you read, so nothing was done. Here is the list:";

    /// <summary>A screenshot that couldn't be saved (2026-12-10, review #45): none taken, so no point of it is clicked on.</summary>
    public const string ShotNotSaved = "The screenshot couldn't be saved (the log says why), so there is none to click on.";

    /// <summary>The page an act reached is one the model may not use (2026-12-10, review #1): neither its address nor its list is shown.</summary>
    public const string ReachedNotShown = "the page it reached isn't one the model may use, so it isn't shown.";

    public const string Denied = "The user denied it: don't retry unless the user asks.";

    /// <summary>The user pressed <i>Take over</i> (2026-12-23): every browser tool and open_url until the reply ends.</summary>
    public const string TakenOver = "The user took the Browser window over: leave it alone and go on without it.";

    /// <summary>The user closed the window while the model drove it (2026-12-23): held as <see cref="TakenOver"/> is.</summary>
    public const string ClosedByUser = "The user closed the Browser window while you were using it: leave it closed and go on without it.";

    /// <summary>The transcript's line for <see cref="TakenOver"/>.</summary>
    public const string TakenOverNotice = "🌐 You took over the Browser window; the model leaves it alone for the rest of this reply.";

    /// <summary>Why a video the model plays goes to the default browser meanwhile (<see cref="YouTube.YouTubeText.BrowserFellBack"/>'s reason).</summary>
    public const string TakenOverReason = "the user has the Browser window for the rest of this reply";

    /// <summary>An open over a page the user took over, refused or with nobody to ask (Item #6).</summary>
    public const string KeepingPage = "the user is keeping the page they took over in the Browser window";

    public const string NotAsked = "Nobody could be asked to allow it here, so nothing was done.";

    public static string Refused(string what, string why) => $"Not loaded: {what} ({why}).";

    /// <summary>open_url under browser-control refused: nothing opened anywhere (Item #3).</summary>
    public static string NotOpened(string url, string why) => $"Not opened: {url} ({why}). Nothing was opened anywhere.";

    public static string OutOfRange(string name, string given, int min, int max) =>
        $"Error: {name} must be a whole number from {min.ToString(CultureInfo.InvariantCulture)} to {max.ToString(CultureInfo.InvariantCulture)}, not '{UntrustedText.Defang(given)}'.";

    public static string DownloadsCancelled(int count) =>
        count == 1 ? "A download the page started was cancelled: download_file fetches files." : $"{count.ToString(CultureInfo.InvariantCulture)} downloads the page started were cancelled: download_file fetches files.";

    public const string NothingBack = "There is no earlier page to go back to.";

    public const string Unattended = "It would ask the user, and nobody is asked during an unattended pass, so nothing was done.";

    // ── The answers' first lines ────────────────────────────────────────────

    public static string Opened(string url) => PageMarker + "Opened " + url + " in the Browser window.";

    public static string Clicked(string what, string host, string where) => PageMarker + $"Clicked {what} on {host}; {where}";

    public static string Typed(int count, string what, bool submitted) =>
        PageMarker + $"Typed {count.ToString(CultureInfo.InvariantCulture)} characters into {what}" + (submitted ? " and pressed Enter; " : "; ");

    public static string Pressed(string key, int times, string where) =>
        PageMarker + $"Pressed {key}" + (times > 1 ? " " + times.ToString(CultureInfo.InvariantCulture) + " times" : "") + "; " + where;

    /// <summary>
    /// What a call cut short by the user may have done (2026-12-24, the review's #17): said from before the input goes, since a take-over can close the
    /// wait for the page's answer after it went. <paramref name="act"/> in the past: <c>clicked …</c>.
    /// </summary>
    public static string MayHave(string act) => PageMarker + "May have " + act;

    public static string ClickedAct(string what, string host) => $"clicked {what} on {host}";

    public static string TypedAct(int count, string what) => $"typed {count.ToString(CultureInfo.InvariantCulture)} characters into {what}";

    public static string PressedAct(string key, int times) => "pressed " + key + (times > 1 ? " " + times.ToString(CultureInfo.InvariantCulture) + " times" : "");

    /// <summary>Typing that went, its Enter perhaps.</summary>
    public static string TypedMaybeSubmitted(int count, string what) => PageMarker + $"Typed {count.ToString(CultureInfo.InvariantCulture)} characters into {what} and may have pressed Enter";

    public static string Scrolled(string where) => PageMarker + "Scrolled; " + where;

    public static string WentBack(string where) => PageMarker + "Went back; " + where;

    public static string Read(string url) => PageMarker + "The page at " + url + ":";

    public static string Shot(int width, int height) =>
        PageMarker + $"A screenshot of the page, {width.ToString(CultureInfo.InvariantCulture)}×{height.ToString(CultureInfo.InvariantCulture)} pixels: browser_click's x and y are its pixels.";

    public static string WentTo(string url) => "the page went to " + url + ".";

    public const string Stayed = "the page stayed.";

    public const string StillLoading = "the page is still loading.";

    /// <summary>A password or card field's value as the list shows it.</summary>
    public const string Filled = "(filled)";

    // ── The element list ────────────────────────────────────────────────────

    public static string InView(int shown, int total) =>
        $"Elements in view: {shown.ToString(CultureInfo.InvariantCulture)} of {total.ToString(CultureInfo.InvariantCulture)} on the page (browser_scroll or browser_read all for the rest):";

    public static string All(int from, int to, int total) =>
        $"Elements {from.ToString(CultureInfo.InvariantCulture)} to {to.ToString(CultureInfo.InvariantCulture)} of {total.ToString(CultureInfo.InvariantCulture)}:";

    public const string NoneInView = "No interactive elements in view.";

    public static string MoreRows(int more, int nextOffset) =>
        $"({more.ToString(CultureInfo.InvariantCulture)} more; browser_read all with offset {nextOffset.ToString(CultureInfo.InvariantCulture)} lists them.)";

    public static string Position(int scrollY, int height, int view) =>
        $"Scrolled to {scrollY.ToString(CultureInfo.InvariantCulture)} of {height.ToString(CultureInfo.InvariantCulture)} pixels; the view is {view.ToString(CultureInfo.InvariantCulture)} high.";

    public const string CoveredMark = "covered";

    // ── The asks (the user's) ───────────────────────────────────────────────

    public const string TakeTitle = "🌐 Let the model use your page?";

    public static string TakeCaption(string host) => $"Let the model see and use the page you have open ({UntrustedText.Fenced(host)})?";

    /// <summary>The once row of <see cref="TakeTitle"/>'s question (2026-12-23): it holds for the page until the reply ends, not for one look.</summary>
    public const string TakeOnceRow = "Allow until this reply ends";

    /// <summary>An open over a page the user took over (2026-12-23, Item #6).</summary>
    public static string OverKeptQuestion(string opening, string kept) =>
        $"Open {UntrustedText.Fenced(opening)} over the page you took over ({UntrustedText.Fenced(kept)})? What you typed there may be lost.";

    public const string LocalTitle = "🌐 Open a local page?";

    public static string LocalCaption(string host) =>
        $"{UntrustedText.Fenced(host)} is on this machine or your local network, which Web › Browser network mode internet keeps from the web tools. Let the model open and use it in the Browser window?";

    public const string ActTitle = "🌐 Let the model act on this site?";

    /// <summary>The act's question; <paramref name="what"/> names its target since 2026-12-23 (<see cref="ClickWhat"/> and the like).</summary>
    public static string ActCaption(string host, string what) => $"Let the model {what} on {UntrustedText.Fenced(host)} in the Browser window?";

    /// <summary>
    /// The act's session row (2026-12-23): the allow covers the whole site, as it always has, and under a question naming one button the shared
    /// "Allow for this session" would read as that button alone.
    /// </summary>
    public const string ActSessionRow = "Allow anything on this site for this session";

    /// <summary>The most characters of an element's name a question shows.</summary>
    public const int AskNameChars = 40;

    /// <summary>
    /// An element as a question names it (2026-12-23, the drive plan's Item #4): its role in the app's own words (<see cref="RoleWord"/>, never
    /// what the page wrote), its name the page's, so one line, cut and fenced.
    /// </summary>
    public static string Target(string role, string name) =>
        "the " + RoleWord(role) + " " + UntrustedText.QuoteOr(UntrustedText.Cut(UntrustedText.OneLine(name ?? ""), AskNameChars), "(no name)");

    /// <summary>
    /// A role in fixed words: the page's scripts answer <c>input:text</c> and the like, or whatever the page wrote in a <c>role</c> attribute, and
    /// neither belongs in a question as the app's own words. Anything else is "element".
    /// </summary>
    public static string RoleWord(string? role) => (role ?? "").ToLowerInvariant() switch
    {
        "button" or "summary" => "button",
        "link" => "link",
        "checkbox" or "menuitemcheckbox" => "checkbox",
        "radio" or "menuitemradio" => "radio button",
        "switch" => "switch",
        "tab" => "tab",
        "menuitem" => "menu item",
        "option" => "option",
        "select" or "combobox" or "listbox" => "list",
        "slider" or "input:range" => "slider",
        "textarea" or "textbox" or "searchbox" or "spinbutton" or "editable" => "field",
        var r when r.StartsWith("input:", StringComparison.Ordinal) => "field",
        _ => "element",
    };

    public static string ClickWhat(string role, string name) => "click " + Target(role, name);

    /// <summary>A click on a point with nothing interactive under it.</summary>
    public const string ClickPoint = "click a point on the page";

    /// <summary>Typing: the field, never the text.</summary>
    public static string TypeWhat(string role, string name) => "type into " + Target(role, name);

    public static string PressWhat(string key, int times) =>
        "press " + key + (times > 1 ? " " + times.ToString(CultureInfo.InvariantCulture) + " times" : "");

    /// <summary>A key with something focused: in a field, on anything else.</summary>
    public static string PressWhat(string key, int times, string role, string name) =>
        PressWhat(key, times) + (RoleWord(role) == "field" ? " in " : " on ") + Target(role, name);

    public static string SecretQuestion(string host, string field, string name = "") => field == "frame"
        ? $"Let the model press keys in a field inside a frame on {UntrustedText.Fenced(host)}? What the field is can't be seen."
        : $"Let the model type into {(name.Length == 0 ? $"a {field} field" : $"the {field} field {UntrustedText.QuoteOr(UntrustedText.Cut(UntrustedText.OneLine(name), AskNameChars), "(no name)")}")} on {UntrustedText.Fenced(host)}?";

    // ── The audit (DiagnosticLog "Browser"; never a typed text or an element's name) ──

    public const string AuditTakenOver = "The user took the Browser window over from the model.";

    public static string AuditOpened(string url) => "The model opened " + url + " in the Browser window.";

    public static string AuditAct(string what, string host) => $"The model {what} on {host}.";

    public static string AuditTyped(int count, string host) => $"The model typed {count.ToString(CultureInfo.InvariantCulture)} characters on {host}.";

    public static string AuditAllowed(string what, string host, string how, string who) => $"Allowed {what} {host} {how} ({who}).";

    public static string AuditDenied(string what, string host) => $"Denied {what} {host}.";

    public static string AuditRefusedLoad(string url, string why) => $"Refused a page load to {url}: {why}.";
}

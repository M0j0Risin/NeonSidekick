using NeonSidekick.Web;

namespace NeonSidekick.Viewer;

/// <summary>What the driven window's gate says of a page the page itself started to load (2026-12-09, the twinkling-stream plan's Item #1).</summary>
public enum NavigationVerdict
{
    /// <summary>Let it load.</summary>
    Go,

    /// <summary>Stop it, recorded for the model's next answer.</summary>
    Refuse,

    /// <summary>Stop it while its host is looked up; loaded after when the lookup lets it through.</summary>
    Check,

    /// <summary>Stop it while the user is asked (a page on this machine or the LAN under <c>internet</c>, Item #2); loaded after a yes.</summary>
    AskLocal,
}

/// <summary>
/// The driven window's gate (2026-12-09, Items #1 and #2): <see cref="Judge"/> on the window's thread for every page the page starts to load
/// (cheap, never waits), and <see cref="Admit"/> off it for a <see cref="NavigationVerdict.Check"/> or <see cref="NavigationVerdict.AskLocal"/>
/// (a lookup, a question): true loads the page after all. <see cref="Warm"/> (2026-12-10, review #5) looks a frame's host up without asking
/// anyone, so the next load from it is judged by the cache: a frame can't wait on a lookup. <see cref="Saves"/> (2026-12-31, the browser downloads) says
/// what a download the page starts may do, asked as each starts; null saves none.
/// </summary>
public sealed record BrowserDriveGate(Func<Uri, NavigationVerdict> Judge, Func<Uri, NavigationVerdict, CancellationToken, Task<bool>> Admit,
    Func<Uri, CancellationToken, Task>? Warm = null, Func<PageSaves>? Saves = null);

/// <summary>A picture of the driven page: the JPEG and its size in pixels.</summary>
public sealed record BrowserShot(byte[] Jpeg, int Width, int Height);

/// <summary>
/// The driven window as a tool sees it after an act (2026-12-09, Item #1): the page's address and title, whether it still loads, the page loads
/// begun since the drive began (<see cref="Navigations"/>, a hop of a redirect not counted), whether the model reached this page
/// (<see cref="OpenedByModel"/>, Item #3: the user's own page asks before it is read), whether a load the gate holds waits on a lookup or a
/// question (<see cref="Pending"/>, 2026-12-10, review #41: the settle waits for it), whether the window closed, and
/// whether a download the page started still comes (<see cref="Downloading"/>, 2026-12-31). Read as often as needed: the refused loads and the downloads are <see cref="IBrowserDriver.TakeEventsAsync"/>'s (review #40).
/// </summary>
public sealed record BrowserDriveState(string Url, string Title, bool Loading, bool CanGoBack, int Navigations, bool OpenedByModel, bool Pending, bool Closed, bool Downloading = false)
{
    /// <summary>The window gone (the user's close, a profile switch): every tool answers so at once.</summary>
    public static BrowserDriveState Gone { get; } = new("", "", false, false, 0, false, false, true);
}

/// <summary>
/// What the drive did on its own since they were last taken (2026-12-10, review #40): the page loads the gate refused, and the downloads the page started
/// (2026-12-31; canceled and only counted until then): one still coming is told once, and once more when it has ended.
/// </summary>
public sealed record BrowserDriveEvents(IReadOnlyList<string> Refused, IReadOnlyList<PageDownload> Downloads)
{
    public static BrowserDriveEvents None { get; } = new([], []);
}

/// <summary>What the live test asks a driven window (2026-12-23): whether the glow and the ring show, and <i>Take over</i> as a click runs it.</summary>
internal interface IBrowserGlowProbe
{
    Task<(bool Edge, bool Ring)> GlowShownAsync();

    void TakeOverForTests();
}

/// <summary>How the user ended a drive (<see cref="IBrowserDriver.Stopped"/>, 2026-12-23).</summary>
public enum BrowserDriveStop
{
    /// <summary>The bar's <i>Take over</i>: the page stays, the user's now.</summary>
    TakenOver,

    /// <summary>The window closed while the model drove it.</summary>
    Closed,
}

/// <summary>
/// The Browser window driven by the model's <c>browser_*</c> tools (2026-12-09, the twinkling-stream plan's Item #1): reads and screenshots of the
/// page it shows, and trusted input into it. <see cref="Begin"/> marks the window driven — its title says so, the page's own loads go through the
/// gate, a download goes to the profile's folder (<see cref="WindowDownloads"/>), the hosts it reaches hand no cookies over — and <see cref="End"/> gives it back to the user as an ordinary
/// visit. Every call answers <see cref="BrowserDriveState.Gone"/>, null or a reason when the window has closed, never waits out its timeout. Never
/// throws.
/// </summary>
public interface IBrowserDriver
{
    /// <summary>
    /// A drive under <paramref name="gate"/>: on the page the open window shows (<paramref name="opening"/> null; false with no window open, none is
    /// started), or on the model's own open of <paramref name="opening"/> (<c>open_url</c>: the window started when none is open, the drive on before
    /// the page loads, and that one load let through the gate, which judged it already). A drive already on carries on.
    /// </summary>
    Task<bool> BeginAsync(BrowserDriveGate gate, Uri? opening);

    /// <summary>Whether a drive is on.</summary>
    bool Driving { get; }

    /// <summary>The drive as it stands (<see cref="BrowserDriveState"/>); null with no drive. Nothing is taken by a look.</summary>
    Task<BrowserDriveState?> StateAsync(CancellationToken cancellationToken);

    /// <summary>The page loads the gate refused and the downloads cancelled since the last take, taken (2026-12-10, review #40): one answer shows them.</summary>
    Task<BrowserDriveEvents> TakeEventsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// <paramref name="script"/> (one of <see cref="BrowserScripts"/>, returning a string) run in the page's isolated world: the string, or null when
    /// the page didn't answer in time (a dialog may be open) or the window has gone.
    /// </summary>
    Task<string?> EvaluateAsync(string script, CancellationToken cancellationToken);

    /// <summary>A JPEG of what the window shows, at most <paramref name="maxWidth"/> pixels wide; null when none could be had.</summary>
    Task<BrowserShot?> ScreenshotAsync(int maxWidth, CancellationToken cancellationToken);

    /// <summary>
    /// <paramref name="input"/> (checked against <see cref="BrowserInputLimits.Model"/>) sent into the page, only while it is still on
    /// <paramref name="expectedSite"/> (<see cref="Llm.Tools.BrowserControl.SiteKey"/>) and no page load has begun since
    /// <paramref name="expectedNavigations"/> (2026-12-10, review #34: the act's ask comes between the read and the send), checked in the same step
    /// as the send: null once sent, else why not (<see cref="Web.BrowserControlText.HostChanged"/>, <see cref="Web.BrowserControlText.PageChanged"/>).
    /// It opens the act's window (<see cref="EndAct"/>).
    /// </summary>
    Task<string?> InputAsync(BrowserInput input, string expectedSite, int expectedNavigations, CancellationToken cancellationToken);

    /// <summary>The window's Back: null once begun, else why not (nothing to go back to, the window gone). It opens the act's window.</summary>
    Task<string?> BackAsync(CancellationToken cancellationToken);

    /// <summary>
    /// A load to <paramref name="url"/>'s site let through once (2026-12-10, review #3, #33): the act's target, judged and asked about before the act,
    /// so its load keeps its POST body and the same question isn't asked again. Armed right before the act's input, taken only by a top-level load
    /// to that site (<see cref="Llm.Tools.BrowserControl.TakesAdmission"/>), and gone at <see cref="EndAct"/> (2026-12-11, review #1, #30).
    /// </summary>
    void AdmitOnce(Uri url);

    /// <summary>The act's window closed (2026-12-10, review #7, #67): a page load begun after it is the page's own, and makes the page no longer the model's.</summary>
    void EndAct();

    /// <summary>An open the window refused after <see cref="BeginAsync"/> (2026-12-10, review #23): its let-through and the page's ownership undone.</summary>
    void CancelOpen();

    /// <summary>The drive over (the turn's end, the user's close): the window stays, the user's again.</summary>
    void End();

    /// <summary>
    /// What the model acts on, shown over the page (2026-12-23, the drive plan's Item #3): nothing is waited for, a failure is the log's alone, and a
    /// page load clears it.
    /// </summary>
    void Mark(BrowserMark mark);

    /// <summary>
    /// The user ended the drive in the window: <i>Take over</i>, or its close (2026-12-23, Item #5). Raised on the window's thread, before any call
    /// can see the drive gone, so a handler takes note and returns at once.
    /// </summary>
    event Action<BrowserDriveStop>? Stopped;

    /// <summary>
    /// The address the window shows while that is a page the user took over, or browsed on to from one (2026-12-23, Item #6): what they typed there may
    /// be lost by an open over it. Null with none; read with no drive on.
    /// </summary>
    string? KeptPage { get; }

    /// <summary>The page taken over is no longer kept: the user let the model use it for the session. The model's own open and a bot check need no call: the window forgets the page as it leaves it (2026-12-24).</summary>
    void ReleaseKept();

    /// <summary>
    /// The page's messages and requests recorded while driven (2026-12-23, Item #10), and with <paramref name="uncaught"/> the errors it never caught,
    /// whose reading a page can notice; null when it didn't answer or the window has gone.
    /// </summary>
    Task<BrowserRecordView?> RecordAsync(bool uncaught, CancellationToken cancellationToken);

    /// <summary>Whether <see cref="BodyAsync"/> can answer here: WebKit gives an app no bodies.</summary>
    bool Bodies { get; }

    /// <summary>The body of request <paramref name="request"/> of the record, or why there is none; null as <see cref="RecordAsync"/>.</summary>
    Task<BrowserBody?> BodyAsync(int request, CancellationToken cancellationToken);
}

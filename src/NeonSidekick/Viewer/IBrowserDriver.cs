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
/// (a lookup, a question): true loads the page after all.
/// </summary>
public sealed record BrowserDriveGate(Func<Uri, NavigationVerdict> Judge, Func<Uri, NavigationVerdict, CancellationToken, Task<bool>> Admit);

/// <summary>A picture of the driven page: the JPEG and its size in pixels.</summary>
public sealed record BrowserShot(byte[] Jpeg, int Width, int Height);

/// <summary>
/// The driven window as a tool sees it after an act (2026-12-09, Item #1): the page's address and title, whether it still loads, the page loads
/// begun since the drive began (<see cref="Navigations"/>, a hop of a redirect not counted), whether the model reached this page
/// (<see cref="OpenedByModel"/>, Item #3: the user's own page asks before it is read), the page loads the gate refused and the downloads
/// cancelled since the last look (both taken by the look), and whether the window closed.
/// </summary>
public sealed record BrowserDriveState(
    string Url, string Title, bool Loading, bool CanGoBack, int Navigations, bool OpenedByModel, IReadOnlyList<string> Refused, int DownloadsCancelled, bool Closed)
{
    /// <summary>The window gone (the user's close, a profile switch): every tool answers so at once.</summary>
    public static BrowserDriveState Gone { get; } = new("", "", false, false, 0, false, [], 0, true);
}

/// <summary>
/// The Browser window driven by the model's <c>browser_*</c> tools (2026-12-09, the twinkling-stream plan's Item #1): reads and screenshots of the
/// page it shows, and trusted input into it. <see cref="Begin"/> marks the window driven — its title says so, the page's own loads go through the
/// gate, a download is cancelled, the hosts it reaches hand no cookies over — and <see cref="End"/> gives it back to the user as an ordinary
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

    /// <summary>The drive as it stands (<see cref="BrowserDriveState"/>), the refused loads and cancelled downloads taken; null with no drive.</summary>
    Task<BrowserDriveState?> StateAsync(CancellationToken cancellationToken);

    /// <summary>
    /// <paramref name="script"/> (one of <see cref="BrowserScripts"/>, returning a string) run in the page's isolated world: the string, or null when
    /// the page didn't answer in time (a dialog may be open) or the window has gone.
    /// </summary>
    Task<string?> EvaluateAsync(string script, CancellationToken cancellationToken);

    /// <summary>A JPEG of what the window shows, at most <paramref name="maxWidth"/> pixels wide; null when none could be had.</summary>
    Task<BrowserShot?> ScreenshotAsync(int maxWidth, CancellationToken cancellationToken);

    /// <summary>
    /// <paramref name="input"/> (checked against <see cref="BrowserInputLimits.Model"/>) sent into the page, only while it is still on
    /// <paramref name="expectedHost"/> (checked in the same step as the send): null once sent, else why not.
    /// </summary>
    Task<string?> InputAsync(BrowserInput input, string expectedHost, CancellationToken cancellationToken);

    /// <summary>The window's Back: null once begun, else why not (nothing to go back to, the window gone).</summary>
    Task<string?> BackAsync(CancellationToken cancellationToken);

    /// <summary>The drive over (the turn's end, the user's close): the window stays, the user's again.</summary>
    void End();
}

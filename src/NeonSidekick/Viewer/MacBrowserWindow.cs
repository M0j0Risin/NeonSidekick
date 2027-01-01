using System.Runtime.Versioning;
using NeonSidekick.Diagnostics;
using NeonSidekick.Web;
using static NeonSidekick.Viewer.AppKitNative;

namespace NeonSidekick.Viewer;

/// <summary>
/// The Browser window on a Mac (2026-10-18, the Mac Browser plan, the user's ask: full parity), <see cref="BrowserWindow"/>'s twin over the
/// AppKit host and WebKit (<see cref="MacBrowserKit"/>): one window per process, an accessory's as the app's other windows (no Dock icon, no
/// menu bar), on the loaded profile's own WebKit data store (<see cref="MacBrowserRules.StoreIdFileName"/>), every call posted to the main
/// thread and awaited off it, nothing waiting on the main thread. <see cref="Window"/> is all of it as an <see cref="IBrowserWindow"/>;
/// <c>Program</c> passes it on macOS 14 or later with a window server, and sets the statics below as it does Windows'.
/// No process-start site, no native library, no package: WebKit's XPC processes are WebKit's, links and files open through NSWorkspace.
/// </summary>
[SupportedOSPlatform("macos")]
internal static class MacBrowserWindows
{
    private static readonly Lock s_gate = new();
    private static MacBrowserWindow? s_open;   // written on the main thread, read anywhere under s_gate
    private static BrowserIdentity? s_identity;
    private static int s_registered;
    private static int s_solving;

    /// <summary>Where the window was when it last closed (<c>Program</c>: the profile's <c>BrowserWindowLeft</c> / <c>BrowserWindowTop</c>).</summary>
    public static Func<(int X, int Y)?>? Position { get; set; }

    /// <summary>Told the window's corner as it closes, on the main thread. It must not block.</summary>
    public static Action<int, int>? Placed { get; set; }

    /// <summary>The loaded app profile's folder (<c>Program</c>), read at each open: the store id and the lock live there; null is a temp folder.</summary>
    public static Func<string>? ProfileDirectory { get; set; }

    /// <summary>Where the window's downloads go (2026-12-31): the profile's downloads folder, as on Windows. Null cancels them.</summary>
    public static Web.BrowserDownloads? Downloads { get; set; }

    /// <summary>The setting <c>Web › Browser privacy</c> as it is now (<c>Program</c>), read when it acts.</summary>
    public static Func<BrowserPrivacyKind>? Privacy { get; set; }

    /// <summary>The results page for words typed in the address box (<c>Program</c>: <see cref="BrowserAddress.SearchUrl"/> over the settings in force).</summary>
    public static Func<string, Uri> SearchUrl { get; set; } = BrowserAddress.DuckDuckGo;

    /// <summary>The setting <c>Web › Browser home page</c> as it is now (<c>Program</c>).</summary>
    public static Func<string?>? HomePage { get; set; }

    /// <summary>What the bar's open button hands a web page to: the default browser through NSWorkspace. Main thread.</summary>
    public static Action<string> OpenLink { get; set; } = static url =>
    {
        if (!MacWebKit.OpenInBrowser(url))
        {
            DiagnosticLog.Warn("Browser", $"macOS did not open {url} in the browser.");
        }
    };

    /// <summary>What the open button hands a staged PDF's original to: its own program through NSWorkspace (Preview, as a rule). Main thread.</summary>
    public static Action<string> OpenFile { get; set; } = static path =>
    {
        if (!MacBrowserKit.OpenFile(path))
        {
            DiagnosticLog.Warn("Browser", $"macOS did not open {path}.");
        }
    };

    /// <summary>How long the Web UI's live view, a clear and a store's removal wait on the main thread (Windows' <c>RemoteTimeout</c>).</summary>
    public static readonly TimeSpan RemoteTimeout = TimeSpan.FromSeconds(5);

    /// <summary>How long a button the page pressed stays down without its release (Windows' <c>HoldLimit</c>: press-and-hold checks want up to about 10 s).</summary>
    public static readonly TimeSpan HoldLimit = TimeSpan.FromSeconds(30);

    /// <summary>The window as an <see cref="IBrowserWindow"/> (<c>Program</c> hands it to the app on a Mac).</summary>
    public static IBrowserWindow Window { get; } = new MacBrowserFacade();

    /// <summary>Whether a window can be had here: the AppKit host runs (a window server, the interactive screen) on macOS 14 or later.</summary>
    public static bool IsAvailable => AppKitHost.IsEnabled && OperatingSystem.IsMacOSVersionAtLeast(14);

    internal static BrowserPrivacyKind PrivacyNow() => Privacy?.Invoke() ?? BrowserPrivacyKind.ClearHistory;

    internal static string ProfileNow() => ProfileDirectory?.Invoke() ?? Path.Combine(Path.GetTempPath(), "NeonSidekick");

    internal static bool IsLoaded(string profile) =>
        string.Equals(Path.GetFullPath(profile), Path.GetFullPath(ProfileNow()), StringComparison.Ordinal);

    /// <summary>The home page's address now: the setting's page, else the blank page.</summary>
    public static string HomeAddress() => BrowserAddress.Home(HomePage?.Invoke())?.AbsoluteUri ?? BrowserPage.Blank;

    /// <summary>
    /// Safari as the window claims it (pass 5): the version from Safari's own bundle through <c>NSBundle</c> (a binary plist, never parsed as
    /// text), else <see cref="BrowserIdentity.SafariFallbackVersion"/>. Read once. Main thread.
    /// </summary>
    internal static BrowserIdentity Identity => s_identity ??= BrowserIdentity.Safari(SafariVersion());

    /// <summary>Safari's <c>CFBundleShortVersionString</c> through <c>NSBundle</c>; null without Safari. Any thread (Foundation's bundle reads are).</summary>
    public static string? SafariVersion()
    {
        nint pool = objc_autoreleasePoolPush();
        try
        {
            nint bundle = Send(Class("NSBundle"), Sel("bundleWithPath:"), NSString("/Applications/Safari.app"));
            nint info = bundle == 0 ? 0 : Send(bundle, Sel("infoDictionary"));
            return info == 0 ? null : FromNSString(Send(info, Sel("objectForKey:"), NSString("CFBundleShortVersionString")));
        }
        finally
        {
            objc_autoreleasePoolPop(pool);
        }
    }

    /// <summary>The open window, never one started for the asking; null with none.</summary>
    internal static MacBrowserWindow? OpenNow()
    {
        lock (s_gate)
        {
            return s_open is { Live: true } open ? open : null;
        }
    }

    /// <summary>
    /// The loaded profile's open window, else a new one (main thread): a window open on another profile's store is closed first, nothing
    /// handed over. Throws <see cref="InvalidOperationException"/> with the reason when none can be had.
    /// </summary>
    internal static MacBrowserWindow Open()
    {
        if (!IsAvailable || !AppKitHost.OnMainThread)
        {
            throw new InvalidOperationException(BrowserText.MacUnavailable);
        }

        string profile = ProfileNow();
        if (OpenNow() is { } open)
        {
            if (string.Equals(open.Profile, profile, StringComparison.Ordinal))
            {
                open.HandOut();   // a window in a check's linger counts its close afresh: the begin posted next stops it (C3)
                return open;
            }

            open.CloseQuietly();
        }

        RegisterEnd();
        var window = MacBrowserWindow.Make(profile, Identity);
        lock (s_gate)
        {
            s_open = window;
        }

        return window;
    }

    /// <summary>The window let go of as it closes (main thread).</summary>
    internal static void Closed(MacBrowserWindow window)
    {
        lock (s_gate)
        {
            if (s_open == window)
            {
                s_open = null;
            }
        }
    }

    /// <summary>The open window closed, nothing handed over (the app's exit, a profile switch); true when one was open.</summary>
    public static bool Close()
    {
        var open = OpenNow();
        if (open is null)
        {
            return false;
        }

        AppKitHost.Invoke(() =>
        {
            open.CloseQuietly();
            return true;
        }, out _);
        return true;
    }

    // The app's end closes the window while the loop still runs (a backstop for Program's own Close).
    private static void RegisterEnd()
    {
        if (Interlocked.Exchange(ref s_registered, 1) == 0)
        {
            AppKitHost.AtEnd(() => OpenNow()?.CloseQuietly());
        }
    }

    /// <summary>The window the model's own open goes to (2026-12-09, Item #1): the open one, or one started as the open's own call would.</summary>
    internal static Task<MacBrowserWindow> OpenForDriveAsync() => OpenAsync();

    /// <summary><paramref name="work"/> on the main thread with the window opened there; throws <see cref="InvalidOperationException"/> with the reason.</summary>
    private static async Task<MacBrowserWindow> OpenAsync() => await Task.Run(() =>
    {
        if (!IsAvailable)
        {
            throw new InvalidOperationException(BrowserText.MacUnavailable);
        }

        if (!AppKitHost.Invoke(Open, out var window))
        {
            throw new InvalidOperationException(BrowserText.MacFailed);
        }

        return window;
    }).ConfigureAwait(false);

    /// <summary>A main-thread answer, awaited; <paramref name="fallback"/> when the loop is not running.</summary>
    internal static Task<T> OnMain<T>(Action<TaskCompletionSource<T>> start, T fallback)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!AppKitHost.Post(() =>
        {
            try
            {
                start(done);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                DiagnosticLog.Error("Browser", "The Browser window's work failed on the main thread.", ex);
                done.TrySetResult(fallback);
            }
        }))
        {
            done.TrySetResult(fallback);
        }

        return done.Task;
    }

    private sealed class MacBrowserFacade : IBrowserWindow
    {
        public async Task<BotCheckResult> SolveAsync(BotCheckRequest request, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);
            Interlocked.Increment(ref s_solving);
            try
            {
                // Twice at most (2026-10-20, the code review's C3, Windows' rule since c6f0e19e): a window that closed before the check
                // began in it hands it back (MacBrowserWindow.IsRetry) for a new one.
                for (int attempt = 0; ; attempt++)
                {
                    MacBrowserWindow window;
                    try
                    {
                        window = await OpenAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
                    }
                    catch (InvalidOperationException ex)
                    {
                        return BotCheckResult.Ended(BotCheckEnd.Unavailable, request.Url.AbsoluteUri, ex.Message);
                    }
                    catch (OperationCanceledException)
                    {
                        return BotCheckResult.Ended(BotCheckEnd.GaveUp, request.Url.AbsoluteUri);
                    }

                    var result = await window.SolveAsync(request, cancellationToken).ConfigureAwait(false);
                    if (!MacBrowserWindow.IsRetry(result))
                    {
                        return result;
                    }

                    if (cancellationToken.IsCancellationRequested)
                    {
                        return BotCheckResult.Ended(BotCheckEnd.GaveUp, request.Url.AbsoluteUri);
                    }

                    if (attempt > 0)
                    {
                        return BotCheckResult.Ended(BotCheckEnd.Unavailable, request.Url.AbsoluteUri, BrowserText.Closed);
                    }
                }
            }
            finally
            {
                Interlocked.Decrement(ref s_solving);
            }
        }

        public string? Unavailable() =>
            Volatile.Read(ref s_solving) > 0 ? BrowserText.BotCheckWaiting
            : !IsAvailable ? BrowserText.MacUnavailable
            : null;

        public async Task<BrowserVisit> BrowseAsync(Uri? url, bool activate = true)
        {
            var window = await OpenAsync().ConfigureAwait(false);
            return await window.BrowseAsync(url, activate).ConfigureAwait(false);
        }

        public bool Close() => MacBrowserWindows.Close();

        public IBrowserDriver Driver { get; } = new MacBrowserDriver();

        // Ctrl+B (2026-10-18): asked on the AppKit thread, which owns the window's check; a check under way counts before it reaches the window.
        // A main thread that does not answer within Invoke's wait has its close called off (BrowserCloseClaim, 2026-10-20, the code review's
        // E4 on Windows, the same shape here): none is then reported only when none will happen; one already running counts as closing.
        public BrowserCloseOutcome CloseAsUser(bool forgetPlace = false)
        {
            if (Volatile.Read(ref s_solving) > 0)
            {
                return BrowserCloseOutcome.BotCheck;
            }

            if (OpenNow() is not { } open)
            {
                return BrowserCloseOutcome.None;
            }

            var claim = new BrowserCloseClaim();
            if (AppKitHost.Invoke(() => claim.TakeForWork() ? open.CloseAsUser(forgetPlace) : BrowserCloseOutcome.None, out var outcome))
            {
                return outcome;
            }

            return claim.TakeForCaller() ? BrowserCloseOutcome.None : BrowserCloseOutcome.Closing;
        }

        public Task<(string Url, string? Title)?> CurrentPageAsync() =>
            OpenNow() is { } window ? window.CurrentPageAsync() : Task.FromResult<(string Url, string? Title)?>(null);

        public void LinksChanged() => OpenNow()?.LinksChanged();

        public async Task<BrowserFrame?> FrameAsync(int maxWidth, CancellationToken cancellationToken)
        {
            if (OpenNow() is not { } window)
            {
                return null;
            }

            try
            {
                return await window.FrameAsync(maxWidth).WaitAsync(MacBrowserWindows.RemoteTimeout, cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                return null;
            }
        }

        public async Task<bool> InputAsync(BrowserInput input, CancellationToken cancellationToken)
        {
            if (OpenNow() is not { } window)
            {
                return false;
            }

            try
            {
                return await window.InputAsync(input).WaitAsync(MacBrowserWindows.RemoteTimeout, cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                return false;
            }
        }

        // With the window open on the loaded profile, it clears (it knows whether a check waits); with none, the profile's store and its
        // list of visits are cleared here with no window at all (WebKit's store answers without a view; Windows starts a hidden window).
        // 2026-10-20, the code review (C2, G3, G6): a check opening a window on the store refuses it, as the window's own clear does; WebKit
        // is loaded before its store class is asked for (it was nil, nothing cleared, the clear timed out); the store is kept across its
        // asynchronous removal; an id file that cannot be read is a reason, not a throw.
        public async Task<string?> ClearAsync(BrowserClear kind)
        {
            string profile = ProfileNow();
            if (OpenNow() is { } window && string.Equals(window.Profile, profile, StringComparison.Ordinal))
            {
                return await window.ClearAsync(kind).ConfigureAwait(false);
            }

            if (Volatile.Read(ref s_solving) > 0)
            {
                return BrowserText.ClearDuringCheck;
            }

            string file = BrowserHistory.PathFor(profile);
            if (File.Exists(file))
            {
                BrowserHistory.Delete(file);
            }

            if (kind != BrowserClear.All)
            {
                return null;
            }

            if (ReadStoreIdOf(profile, out string? unreadable) is not { } storeId)
            {
                return unreadable;   // null: never opened on this profile, nothing kept
            }

            var cleared = OnMain<string?>(done =>
            {
                // Asked again on the main thread, where Open runs: a check that began meanwhile is opening a window on this store.
                if (Volatile.Read(ref s_solving) > 0)
                {
                    done.TrySetResult(BrowserText.ClearDuringCheck);
                    return;
                }

                MacWebKit.Load();
                nint store = Send(MacWebKit.Store(storeId), Sel("retain"));
                MacBrowserKit.RemoveAll(store, () =>
                {
                    SendVoid(store, Sel("release"));
                    done.TrySetResult(null);
                });
            }, BrowserText.MacUnavailable);
            try
            {
                return await cleared.WaitAsync(MacBrowserWindows.RemoteTimeout).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                return BrowserText.MacClearTimedOut;
            }
        }

        // /profile delete (pass 6): the profile's WebKit store, which lives outside its folder, removed by the id its folder names; a window
        // open on it (a race: only another profile than the loaded one is deleted) closed first. 2026-10-20, the code review's C5: a store
        // that could not be removed keeps the profile (the reason returned), since the id in its folder is the only way back to it; a store
        // whose folder is gone (removed by an earlier try that answered late) is no reason to keep it.
        public async Task<string?> ForgetProfileAsync(string profileDirectory)
        {
            ArgumentNullException.ThrowIfNull(profileDirectory);
            if (ReadStoreIdOf(profileDirectory, out string? unreadable) is not { } storeId)
            {
                return unreadable is null ? null : BrowserText.MacStoreNotRemoved(unreadable);
            }

            if (!IsAvailable)
            {
                return MacBrowserRules.StoreKept(storeId, BrowserText.MacUnavailable);   // no main loop to hear WebKit's answer
            }

            string? failure;
            try
            {
                var removed = OnMain<string?>(done =>
                {
                    if (OpenNow() is { } open && string.Equals(open.Profile, profileDirectory, StringComparison.Ordinal))
                    {
                        open.CloseQuietly();
                    }

                    MacBrowserKit.RemoveStore(storeId, why => done.TrySetResult(why));
                }, BrowserText.MacUnavailable);
                failure = await removed.WaitAsync(MacBrowserWindows.RemoteTimeout).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                failure = BrowserText.MacRemoveTimedOut;
            }

            if (failure is null)
            {
                DiagnosticLog.Info("Browser", $"The deleted profile's WebKit data store {storeId} removed.");
                return null;
            }

            DiagnosticLog.Warn("Browser", $"The profile's WebKit data store {storeId} was not removed: {failure}");
            return MacBrowserRules.StoreKept(storeId, failure);
        }

        private static string? ReadStoreIdOf(string profileDirectory, out string? unreadable) => MacBrowserRules.TryReadStoreId(profileDirectory, out unreadable);
    }
}

/// <summary>
/// The Browser window on a Mac (<see cref="MacBrowserWindows"/>): an <see cref="AppKitWindow"/> holding the bar and a WKWebView, carrying out
/// what <see cref="BrowserJobs"/> decides. Main thread but for the <c>…Async</c> calls, which post there; nothing on it waits.
/// </summary>
[SupportedOSPlatform("macos")]
internal sealed partial class MacBrowserWindow : AppKitWindow, IBrowserViewSink
{
    /// <summary>The window's size in points before the user changes it (Windows' 1100 × 800 at 96 DPI).</summary>
    public const double DefaultWidth = BrowserPage.DefaultWidth;
    public const double DefaultHeight = BrowserPage.DefaultHeight;

    // NSWindowCollectionBehaviorMoveToActiveSpace | FullScreenAuxiliary (pass 22): a check opened over a full-screen terminal comes to that
    // Space instead of sending the user to the desktop's. Not FullScreenNone beside them (AppKitWindow's default): with it the live check
    // (2026-10-18) slid the user off iTerm2's full-screen Space to show the window.
    private const ulong Behavior = (1UL << 1) | (1UL << 8);

    private readonly BrowserJobs _jobs = new();
    private readonly List<TaskCompletionSource<BotCheckResult>> _pendingSolves = [];
    private readonly List<TaskCompletionSource<BrowserVisit>> _pendingVisits = [];
    private readonly List<HeldHandler> _held = [];
    private readonly BrowserIdentity _identity;
    private readonly string? _storeId;
    private readonly MainTimer _poll;
    private readonly MainTimer _linger;
    private FileStream? _lock;
    private nint _web;
    private nint _delegate;
    private nint _store;
    private nint _activity;
    private BrowserFullScreen _full;
    private string? _pageTitle;
    // The title the last document had, kept as a new one commits, and the count of documents committed (2026-12-18, the review of
    // d3573769): a load's title answer is trusted only while its document is the one in the view.
    private string? _titleBefore;
    private long _loads;
    private string? _shownTitle;
    // The main frame's latest answers, (address, status), newest last (2026-10-26, the bot check's redesign: WebKit's documents carry no
    // responseStatus, so a look's document takes the status of the answer for its address, BrowserCheckWatch through Describe).
    private readonly List<(string Url, int Status)> _responses = [];
    private const int MostResponses = 8;
    private string? _errorShownFor;
    private MacContentEnds _contentEnds;
    private bool _handOver = true;
    private bool _closedHere;
    // The staged PDFs this window showed, each file's URL as WebKit spells it → its https address (2026-10-18: the box, the history and
    // Open treat it as Windows' virtual host; the filter admits these files and no other).
    private readonly Dictionary<string, string> _stagedFiles = new(StringComparer.Ordinal);

    private MacBrowserWindow(string profile, BrowserIdentity identity, string? storeId)
    {
        Profile = profile;
        _identity = identity;
        _storeId = storeId;
        _poll = new MainTimer(Tick);
        _linger = new MainTimer(LingerOut);
        _glowFrame = new MainTimer(StepGlow);
        _historySave = new MainTimer(SaveHistory);
        _release = new MainTimer(() => ReleaseHeld(_jobs.Check));
        _downloadTimer = new MainTimer(DownloadTick);
        _tracked = new WindowDownloads(Post);
        _links = new BrowserLinks(profile);
        _privacy = MacBrowserWindows.PrivacyNow();
        _historyFile = BrowserHistory.PathFor(profile);
    }

    /// <summary>The profile folder whose store the window runs on.</summary>
    public string Profile { get; }

    /// <summary>Whether the window is open (made and not yet closed): any thread.</summary>
    public bool Live => !_closedHere && _alive;

    private volatile bool _alive = true;

    // /window reset (2026-12-21, the review series' #1): no place written until the window is shown again, so a window hidden in a check's linger,
    // closed by the linger after the reset's forget, can't put the old place back. Main thread.
    private bool _placeForgotten;

    protected override Action<int, int>? Placed => _probe || _placeForgotten ? null : MacBrowserWindows.Placed;

    /// <summary>The page's address as the window shows it: a staged PDF's https address for its file, else the view's own.</summary>
    private string? Source
    {
        get
        {
            string? url = _web == 0 ? null : MacBrowserKit.Url(_web);
            return url is not null && _stagedFiles.TryGetValue(url, out var staged) ? staged : url;
        }
    }

    /// <summary>
    /// The window for <paramref name="profile"/> made on the main thread: its lock taken (a second copy of the app is refused, pass 22), its
    /// store id read or made, the window, the bar and the view built, the list of visits read; nothing shown yet. Throws
    /// <see cref="InvalidOperationException"/> with the reason.
    /// </summary>
    public static MacBrowserWindow Make(string profile, BrowserIdentity identity)
    {
        FileStream? held = null;
        try
        {
            Directory.CreateDirectory(profile);
            held = new FileStream(Path.Combine(profile, MacBrowserRules.LockFileName), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            held?.Dispose();
            throw new InvalidOperationException(BrowserText.MacProfileInUse);
        }
        catch (UnauthorizedAccessException)
        {
            throw new InvalidOperationException(BrowserText.MacNoStore);
        }

        string? storeId = MacBrowserRules.StoreId(profile);
        if (storeId is null)
        {
            held.Dispose();
            throw new InvalidOperationException(BrowserText.MacNoStore);
        }

        var window = new MacBrowserWindow(profile, identity, storeId) { _lock = held };
        try
        {
            window.Build();
            return window;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DiagnosticLog.Error("Browser", "The Browser window could not be made.", ex);
            window._handOver = false;
            window.Close();
            if (window.Live && window.Window != 0)
            {
                // 2026-10-20, the code review's C7: whether AppKit tells a window never shown that it closes is not this code's to bet on;
                // the close's own end is run here when it did not (WillClose runs once), so the view, its delegate and the bar go.
                window.WillClose();
            }

            window._lock?.Dispose();
            throw new InvalidOperationException(ex is InvalidOperationException ? ex.Message : BrowserText.MacFailed);
        }
    }

    private void Build()
    {
        Create(DefaultWidth, DefaultHeight, _probe ? null : MacBrowserWindows.Position);
        SendVoidULong(Window, Sel("setCollectionBehavior:"), Behavior);
        _delegate = MacBrowserKit.NewDelegate(this);
        var (width, height) = ClientSize;
        _web = MacBrowserKit.CreateWebView(width, height, _delegate, _storeId, _identity.UserAgent);
        _store = Send(Send(Send(_web, Sel("configuration")), Sel("websiteDataStore")), Sel("retain"));
        SendVoidULong(_web, Sel("setAutoresizingMask:"), 0);   // laid out by hand with the bar (LayOut)
        SendVoid(View, Sel("addSubview:"), _web);
        MakeBar();
        MakeGlow();
        LayOut();
        ApplyStyle();
        ShowTitle();
        LoadHistory();
        if (MacBrowserWindows.PrivacyNow() == BrowserPrivacyKind.ClearHistory && File.Exists(_historyFile))
        {
            BrowserHistory.Delete(_historyFile);   // the backstop: a close that never finished left keep-history's list
            _history = [];
        }

        DiagnosticLog.Info("Browser", "Browser window opened.");
    }

    // ── Calls from other threads ──────────────────────────────────────────

    /// <summary>See <see cref="IBrowserWindow.SolveAsync"/>.</summary>
    public Task<BotCheckResult> SolveAsync(BotCheckRequest request, CancellationToken cancellationToken)
    {
        var done = new TaskCompletionSource<BotCheckResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_pendingSolves)
        {
            _pendingSolves.Add(done);
        }

        if (!Post(() => BeginSolve(request, done)))
        {
            Settle(done, RetrySolve);   // the window went before the check could begin in it: a new one takes it
        }

        var cancel = cancellationToken.Register(() =>
        {
            if (!Post(() => CancelSolve(done)))
            {
                Settle(done, BotCheckResult.Ended(BotCheckEnd.GaveUp, request.Url.AbsoluteUri));
            }
        });
        _ = done.Task.ContinueWith(_ => cancel.Dispose(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        return done.Task;
    }

    /// <summary>See <see cref="IBrowserWindow.BrowseAsync"/>.</summary>
    public Task<BrowserVisit> BrowseAsync(Uri? url, bool activate = true)
    {
        var done = new TaskCompletionSource<BrowserVisit>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_pendingVisits)
        {
            _pendingVisits.Add(done);
        }

        if (!Post(() => BeginBrowse(url, activate)))
        {
            SettleVisits(BrowserVisit.Empty with { Failure = BrowserText.Closed });
        }

        return done.Task;
    }

    /// <summary>
    /// The answer a closing window gives a check that reached it too late (2026-10-20, the code review's C3, Windows' <c>RetrySolve</c>): the
    /// facade asks a new window instead (<see cref="IsRetry"/>).
    /// </summary>
    private static readonly BotCheckResult RetrySolve = BotCheckResult.Ended(BotCheckEnd.Unavailable, "", BrowserText.Closed);

    /// <summary>Whether a check's answer is a closing window's hand-back.</summary>
    public static bool IsRetry(BotCheckResult result) => ReferenceEquals(result, RetrySolve);

    /// <summary>Work for the main thread while the window lives; false when it is gone.</summary>
    private bool Post(Action work) => Live && AppKitHost.Post(() =>
    {
        if (Live && Alive)
        {
            work();
        }
    });

    /// <summary>
    /// See <see cref="IBrowserWindow.CloseAsUser"/> (2026-10-18, Ctrl+B): the window's own close (<see cref="MacBrowserAction.Close"/>'s, so the
    /// visit's cookies are handed over), unless a check waits in it; a window hidden in a check's linger (<c>orderOut:</c>) is none. One in the
    /// Dock counts as open (2026-10-20, the code review's J4: <c>isVisible</c> is NO for it, so Ctrl+B took it home instead of closing it and
    /// the visit never handed its cookies over; Windows' <c>IsWindowVisible</c> is true for a minimized window). With <paramref name="forgetPlace"/>
    /// (<c>/window reset</c>) no place is written until it is shown again, set before the visibility test so a hidden linger window forgets it too. Main thread.
    /// </summary>
    internal BrowserCloseOutcome CloseAsUser(bool forgetPlace = false)
    {
        if (!Live || !Alive)
        {
            return BrowserCloseOutcome.None;
        }

        if (_jobs.Check is not null)
        {
            return BrowserCloseOutcome.BotCheck;
        }

        _placeForgotten |= forgetPlace;
        if (SendBool(Window, Sel("isVisible")) == 0 && SendBool(Window, Sel("isMiniaturized")) == 0)
        {
            return BrowserCloseOutcome.None;
        }

        Close();
        return BrowserCloseOutcome.Closing;
    }

    /// <summary>Closed with nothing handed over (the app's exit, a profile switch, a stale profile's window). Main thread.</summary>
    public void CloseQuietly()
    {
        _handOver = false;
        Close();
    }

    private void Settle(TaskCompletionSource<BotCheckResult> done, BotCheckResult result)
    {
        lock (_pendingSolves)
        {
            _pendingSolves.Remove(done);
        }

        done.TrySetResult(result);
    }

    private void SettleVisits(BrowserVisit visit)
    {
        TaskCompletionSource<BrowserVisit>[] waiting;
        lock (_pendingVisits)
        {
            waiting = [.. _pendingVisits];
            _pendingVisits.Clear();
        }

        foreach (var done in waiting)
        {
            done.TrySetResult(visit);
        }
    }

    // ── Going places ──────────────────────────────────────────────────────

    /// <summary>
    /// The window on <paramref name="url"/>: a staged PDF loaded as its file (its folder alone readable), a web address or the blank page
    /// loaded, anything else refused (pass 27: an address WebKit cannot take is a refusal, never a nil request).
    /// </summary>
    private void Go(string url)
    {
        if (_web == 0)
        {
            return;
        }

        _errorShownFor = null;
        if (PdfView.IsOurs(url) && PdfView.StagedFileOf(url) is { } staged)
        {
            if (MacBrowserKit.FileUrl(staged) is { } fileUrl)
            {
                _stagedFiles[fileUrl] = url;
            }

            if (!MacBrowserKit.LoadFile(_web, staged))
            {
                DiagnosticLog.Warn("Browser", "The staged PDF could not be shown in the Browser window.");
            }

            return;
        }

        if (!BrowserPage.Allows(url) || !MacBrowserKit.Load(_web, url))
        {
            DiagnosticLog.Info("Browser", BrowserText.Refused(WebUi.WebUiAuth.Redacted(url)) + ".");
        }
    }

    /// <summary>Up, in front and with the keyboard (the app activated over the terminal), back from the Dock if it was there.</summary>
    private void Show(bool activate = true)
    {
        _placeForgotten = false;   // shown again (a linger window reused): its places count again
        if (SendBool(Window, Sel("isMiniaturized")) != 0)
        {
            SendVoid(Window, Sel("deminiaturize:"), 0);
        }

        // On the active Space before the app is activated, so the activation finds a window here and has no reason to switch Spaces. The model's
        // open (2026-12-09, Item #3) orders it front without activating the app; the page is still its first responder (unproven: mac_todo).
        SendVoid(Window, Sel("orderFrontRegardless"));
        ShowWindow(activate);
        FocusPage();
    }

    /// <summary>Hidden (a check's end), the keyboard handed back to whoever had it when this window is the app's only one up.</summary>
    private void Hide()
    {
        bool key = SendBool(Window, Sel("isKeyWindow")) != 0;
        SendVoid(Window, Sel("orderOut:"), 0);
        if (key)
        {
            GiveBack();
        }
    }

    private void FocusPage()
    {
        if (_web != 0 && !EditingInBar())
        {
            SendVoid(Window, Sel("makeFirstResponder:"), _web);
        }
    }

    // ── /browser ──────────────────────────────────────────────────────────

    private void BeginBrowse(Uri? url, bool activate)
    {
        if (_jobs.BeginVisit() is { } check)
        {
            Finish(check, BotCheckResult.Ended(BotCheckEnd.GaveUp, check.Request.Url.AbsoluteUri), close: false);
        }

        StopLinger();
        string address = url?.AbsoluteUri ?? MacBrowserWindows.HomeAddress();
        DiagnosticLog.Info("Browser", activate
            ? $"The Browser window on {WebUi.WebUiAuth.Redacted(address)} for the user (/browser)."
            : $"The Browser window on {WebUi.WebUiAuth.Redacted(address)} for the model (open_url).");
        Go(address);
        Show(activate);
    }

    // ── The view's events ─────────────────────────────────────────────────

    public MacNavigationPolicy DecideAction(string? url, bool mainFrame, bool download)
    {
        if (!mainFrame)
        {
            // Frames go where they go, but while driven they are held by the gate as on Windows (2026-12-10, review #5).
            return download || DriveFrameAllows(url) ? MacNavigationPolicy.Allow : MacNavigationPolicy.Cancel;
        }

        if (url is not null && url.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            if (_stagedFiles.ContainsKey(url))
            {
                return MacNavigationPolicy.Allow;   // the staged PDF the window loaded itself (pass 19)
            }

            DiagnosticLog.Info("Browser", "A page's navigation to a file on this Mac was refused.");
            return MacNavigationPolicy.Cancel;
        }

        if (!BrowserPage.Allows(url))
        {
            DiagnosticLog.Info("Browser", BrowserText.Refused(url ?? "(none)") + ".");
            return MacNavigationPolicy.Cancel;
        }

        if (!download && !DriveAllows(url))
        {
            return MacNavigationPolicy.Cancel;   // the driven window's gate (2026-12-09, Item #1)
        }

        return download ? DownloadOrFile() : MacNavigationPolicy.Allow;
    }

    public MacNavigationPolicy DecideResponse(string? url, bool mainFrame, int status, string? mime, bool canShow, bool attachment)
    {
        if (!mainFrame)
        {
            return canShow ? MacNavigationPolicy.Allow : MacNavigationPolicy.Cancel;
        }

        _responses.Add((url ?? "", status));
        if (_responses.Count > MostResponses)
        {
            _responses.RemoveAt(0);
        }

        if (attachment || !canShow)
        {
            return DownloadOrFile();
        }

        // During a check a main-frame answer that is no page (a PDF, a picture) ends it as a file (pass 7): WebKit draws it as a plug-in
        // document the watch cannot read, and the fetcher's retry with the cookies is what Windows does with such answers anyway.
        if (_jobs.Check is { Finishing: false } && !IsPage(mime) && !(url is not null && url.StartsWith("file:", StringComparison.OrdinalIgnoreCase)))
        {
            EndAsFile();
            return MacNavigationPolicy.Cancel;
        }

        return MacNavigationPolicy.Allow;
    }

    private static bool IsPage(string? mime) =>
        mime is null || mime.StartsWith("text/", StringComparison.OrdinalIgnoreCase)
        || mime.Contains("html", StringComparison.OrdinalIgnoreCase) || mime.Contains("xml", StringComparison.OrdinalIgnoreCase);

    // A file instead of a page: a check's ends as a file, its cookies what the caller wants; a /browser one is downloaded.
    private MacNavigationPolicy DownloadOrFile()
    {
        if (_jobs.Check is not null)
        {
            EndAsFile();
            return MacNavigationPolicy.Cancel;
        }

        return MacNavigationPolicy.Download;   // a driven page's too since 2026-12-31, judged when it asks where to go
    }

    public void Started()
    {
        ClearMarks();   // what they pointed at is going
        DriveStarted();   // the driven count, one per main-frame load (2026-12-10, review #43)
        RefreshBar();
    }

    /// <summary>
    /// A new document is in the view (2026-12-17, the Mac pass's finding 24). The link the pointer was over went with the old page, whose
    /// status script never says it left, so the bubble kept it on the next page: cleared here. And WebKit didn't always say the title
    /// changed (a page with no <c>&lt;title&gt;</c> kept the last page's), so the view's is taken only when it is not the last page's
    /// (<see cref="MacBrowserRules.CommittedTitle"/>, 2026-12-18, the review of d3573769: the stale one reached the model's page state,
    /// ⌘D's name and, through a retitle, the newest visit). No visit is retitled here; <see cref="Finished"/> asks the page.
    /// <para>The load count goes up here, and only here: a new document replaces the one a pending title answer was asked of. A
    /// navigation that starts and then becomes a download leaves the page, and its answer, as they were.</para>
    /// </summary>
    public void Committed()
    {
        Hovered("");
        _loads++;
        _titleBefore = _pageTitle;
        _pageTitle = MacBrowserRules.CommittedTitle(MacBrowserKit.Title(_web), _titleBefore);
        RecordErrors();
        ShowTitle();
    }

    /// <summary>
    /// A load's end: the visit recorded and a saved link named at once, with the title as held (2026-12-18, the review of d3573769:
    /// recorded only in the title answer, a visit was lost when the page changed its own address, moved on, closed or never answered).
    /// Then the page's own <c>document.title</c> is asked for (finding 24), and its answer only corrects the title, for this load alone.
    /// <para>The answer names the address the view is at as it comes (2026-12-19), not the one it was asked at: a page that moved on inside its document
    /// (a chat's, a mail's) answers with its new title, which the old address's visit and saved link took.</para>
    /// </summary>
    public void Finished()
    {
        RefreshBar();
        if (_errorShownFor is not null)
        {
            return;   // the window's own error page: no visit, no answer
        }

        FocusPage();
        RecordVisit();
        FillLinkName();

        long load = _loads;
        string? before = _titleBefore;
        MacBrowserKit.EvaluateText(_web, MacBrowserRules.DocumentTitleScript, answer =>
        {
            if (answer is null || !Alive || _web == 0 || _errorShownFor is not null || _loads != load)
            {
                return;   // no answer (the title stays as it is), or another document since
            }

            TakeTitle(MacBrowserRules.PageTitle(answer, MacBrowserKit.Title(_web), before));
            FillLinkName();
        });
    }

    /// <summary>
    /// The page's title taken (blank is none): the newest visit retitled when it is the view's page, and the window's title shown.
    /// </summary>
    private void TakeTitle(string? title)
    {
        _pageTitle = string.IsNullOrWhiteSpace(title) ? null : title;
        if (_errorShownFor is null && _pageTitle is not null)
        {
            RetitleVisit(_pageTitle, Source);
        }

        ShowTitle();
    }

    public void Failed(bool provisional, string? domain, long code, string message, string? failingUrl)
    {
        RefreshBar();
        if (MacBrowserRules.IsQuietFailure(domain, code))
        {
            return;
        }

        DiagnosticLog.Info("Browser", $"A page did not load ({domain} {code.ToString(System.Globalization.CultureInfo.InvariantCulture)}): {message}");
        // WebKit draws no page of its own (pass 17): the window's, at the failed address, so the box keeps it and Reload retries.
        string at = failingUrl ?? Source ?? BrowserPage.Blank;
        if (provisional && _web != 0 && BrowserPage.Allows(at))
        {
            _errorShownFor = at;
            MacBrowserKit.LoadHtml(_web, BrowserText.ErrorPage(WebUi.WebUiAuth.Redacted(at), message), at);
        }
    }

    public void Changed(string key)
    {
        switch (key)
        {
            case "title":
                TakeTitle(MacBrowserKit.Title(_web));
                break;
            case "URL":
                string? source = Source;
                if (_errorShownFor is not null && !string.Equals(source, _errorShownFor, StringComparison.Ordinal))
                {
                    _errorShownFor = null;   // on to another page
                }

                _jobs.Navigated(source);
                RefreshBar();
                RefreshSaved();
                break;
            case "fullscreenState":
                bool page = MacBrowserKit.FullScreenState(_web) is 1 or 2;
                if (page != _full.Page)
                {
                    _full = _full.PageChanged(page);
                }

                break;
            case "estimatedProgress":
                // Many a load (2026-10-20, the code review's G9): the progress line alone, not the whole bar's thirty-odd sends.
                PlaceProgress();
                break;
            default:
                RefreshBar();   // loading, canGoBack, canGoForward
                break;
        }
    }

    public void NewWindow(string? url)
    {
        if (BrowserPage.Allows(url))
        {
            Go(url!);   // in place, as Windows does
        }
    }

    // The page's process ended: once, the page is loaded again; again for the same address soon after, the window says so
    // (MacBrowserRules.ContentEnded, 2026-10-20, the code review's G5: the count went back to 0 at every load's end, so a page whose process
    // died after each load reloaded for ever). The error page names the address as Failed's does, a Web UI sign-in link's token cut.
    public void ContentEnded()
    {
        string at = Source ?? BrowserPage.Blank;
        (_contentEnds, bool reload) = MacBrowserRules.ContentEnded(_contentEnds, at, TimeSpan.FromMilliseconds(Environment.TickCount64));
        DiagnosticLog.Warn("Browser", "The Browser window's web content process ended.");
        if (reload && _web != 0)
        {
            SendVoid(_web, Sel("reload"));
            return;
        }

        _errorShownFor = at;
        if (_web != 0 && BrowserPage.Allows(at))
        {
            MacBrowserKit.LoadHtml(_web, BrowserText.ErrorPage(WebUi.WebUiAuth.Redacted(at), BrowserText.ContentEnded), at);
        }
    }

    // ── The window's own events ───────────────────────────────────────────

    internal override bool KeyDown(MacKeyEvent key)
    {
        if (key.KeyCode == MacKeys.KeyEscape && EditingIn(_address))
        {
            return false;   // the box's own: its address back, the keyboard to the page (the bar's target hears cancelOperation:)
        }

        var action = MacKeys.BrowserAction(key.KeyCode, key.Flags, key.Characters, _barState.Loading, _full.Window, _finding);
        if (action == MacBrowserAction.None)
        {
            return false;
        }

        if (_full.Page && action is MacBrowserAction.Address or MacBrowserAction.History or MacBrowserAction.Links or MacBrowserAction.Find)
        {
            LeavePageFullScreen();
        }

        return Act(action);
    }

    internal override bool OtherMouseDown(long button) => MacKeys.BrowserButton(button) is var action && action != MacBrowserAction.None && Act(action);

    private bool Act(MacBrowserAction action)
    {
        switch (action)
        {
            case MacBrowserAction.Close:
                Close();
                return true;
            case MacBrowserAction.Reload:
                Reload();
                return true;
            case MacBrowserAction.Stop:
                SendVoid(_web, Sel("stopLoading"));
                return true;
            case MacBrowserAction.Back:
                SendVoid(_web, Sel("goBack"));
                return true;
            case MacBrowserAction.Forward:
                SendVoid(_web, Sel("goForward"));
                return true;
            case MacBrowserAction.Address:
                FocusAddress();
                return true;
            case MacBrowserAction.Home:
                Go(MacBrowserWindows.HomeAddress());
                return true;
            case MacBrowserAction.History:
                OpenHistoryMenu();
                return true;
            case MacBrowserAction.SaveLink:
                ToggleSaved(Source, _pageTitle);
                return true;
            case MacBrowserAction.Links:
                OpenLinksMenu();
                return true;
            case MacBrowserAction.ToggleFullScreen:
                ApplyFullScreen(!_full.Window);
                return true;
            case MacBrowserAction.LeaveFullScreen:
                ApplyFullScreen(false);
                return true;
            case MacBrowserAction.Find:
                OpenFind();
                return true;
            case MacBrowserAction.FindNext:
                FindAgain(backwards: false);
                return true;
            case MacBrowserAction.FindPrevious:
                FindAgain(backwards: true);
                return true;
            case MacBrowserAction.CloseFind:
                CloseFind();
                return true;
            case MacBrowserAction.Print:
                PrintPage(null);
                return true;
            case MacBrowserAction.ZoomIn:
                Zoom(1);
                return true;
            case MacBrowserAction.ZoomOut:
                Zoom(-1);
                return true;
            case MacBrowserAction.ZoomReset:
                Zoom(0);
                return true;
            case MacBrowserAction.Copy:
                return Edit("copy:");
            case MacBrowserAction.Cut:
                return Edit("cut:");
            case MacBrowserAction.Paste:
                return Edit("paste:");
            case MacBrowserAction.SelectAll:
                return Edit("selectAll:");
            case MacBrowserAction.Undo:
                return Edit("undo:");
            case MacBrowserAction.Redo:
                return Edit("redo:");
            default:
                return false;
        }
    }

    // The editing keys (the app has no menu bar, so nothing routes them): sent to whoever has the keyboard — the address box, the find
    // field or the page's own field (Phase 0: copy and paste in a page's <input>).
    private static bool Edit(string selector)
    {
        Send(Send(Class("NSApplication"), Sel("sharedApplication")), Sel("sendAction:to:from:"), Sel(selector), 0, 0);
        return true;
    }

    private void Reload()
    {
        if (_errorShownFor is { } failed)
        {
            _errorShownFor = null;
            Go(failed);
            return;
        }

        SendVoid(_web, Sel("reload"));
    }

    // Ctrl-Cmd-F and Esc out of it (2026-10-20, the code review's C6): the state follows what SetFullScreen did (it does nothing with no
    // screen or a closed window, and Esc was then read as leaving a full screen never entered), and the page takes the keyboard back after,
    // which AppKitWindow gives its content view.
    private void ApplyFullScreen(bool on)
    {
        SetFullScreen(on);
        _full = _full with { Window = FullScreen };
        LayOut();
        FocusPage();
    }

    private void LeavePageFullScreen()
    {
        _full = _full with { Page = false };
        MacBrowserKit.Run(_web, "document.fullscreenElement && document.exitFullscreen && document.exitFullscreen();");
    }

    internal override void Resized()
    {
        ClearMarks();   // the page lays itself out again
        LayOut();
    }

    internal override void BecameKey() => ApplyStyle();   // a /theme change reaches the window the next time it is focused (pass 20)

    protected override void OnClosed()
    {
        _alive = false;
        _closedHere = true;
        MacBrowserWindows.Closed(this);
        _poll.Stop();
        StopLinger();
        CloseMenusAndSheets();

        // A check still on is given up; a visit's cookies are read from the store after the view goes (it answers without one).
        if (_jobs.Check is { } check)
        {
            Finish(check, BotCheckResult.Ended(BotCheckEnd.GaveUp, check.Request.Url.AbsoluteUri), close: false);
        }

        TaskCompletionSource<BotCheckResult>[] solves;
        lock (_pendingSolves)
        {
            solves = [.. _pendingSolves];
            _pendingSolves.Clear();
        }

        foreach (var done in solves)
        {
            done.TrySetResult(RetrySolve);   // asked for, never begun: the window went first, and a new one takes it (C3)
        }

        var step = _jobs.Closing(_handOver, viewAlive: _web != 0);
        KeepHistoryAtClose();
        CancelDownloads();
        _tracked.Dispose();   // after: what ran is let go of already
        EndRemote();
        DriveClosed();
        EndPages();
        EndClears(BrowserText.Closed);
        foreach (var handler in _held.ToArray())
        {
            handler.Fallback();
        }

        _held.Clear();
        EndActivity(force: true);
        nint web = _web, webDelegate = _delegate;
        _web = 0;
        _delegate = 0;
        FreeGlow();
        FreeBar();
        MacBrowserKit.Release(web, webDelegate);

        nint store = _store;
        _store = 0;
        if (step == BrowserCloseStep.Harvest && store != 0)
        {
            Harvest(store);
        }
        else
        {
            if (store != 0)
            {
                SendVoid(store, Sel("release"));
            }

            SettleVisits(_jobs.Visiting ? _jobs.Visit([], _identity) : BrowserVisit.Empty);
        }

        _lock?.Dispose();
        _lock = null;
        DiagnosticLog.Info("Browser", "Browser window closed.");
    }

    // A visit's close (the user's): the store's cookies for the hosts it went to, within HarvestTimeout, then the visit settled.
    private void Harvest(nint store) => CookiesWithin(store, _jobs.HarvestHosts, BrowserJobs.HarvestTimeout, cookies =>
    {
        SendVoid(store, Sel("release"));
        SettleVisits(_jobs.Visit(cookies, _identity));
    });

    private void ShowTitle()
    {
        SyncGlow();   // ahead of the title's own early way out: the glow and Take over agree with it always
        string title = BrowserText.Title(_pageTitle, _jobs.Check is not null, _drive is not null);
        if (title != _shownTitle && Alive)
        {
            _shownTitle = title;
            SetTitle(title);
        }
    }

    private void ApplyStyle()
    {
        var style = ViewerStyle.For(NeonSidekick.UI.Theme.Current, PictureWindow.Themed());
        ApplyChrome(style);
        _glowColor = DriveGlow.Accent(style);
        ApplyBarStyle(style);
        StepGlow();
    }

    /// <summary>An NSProcessInfo activity held while a check runs or a download does (pass 28): the process is not napped meanwhile.</summary>
    private void BeginActivity()
    {
        if (_activity == 0)
        {
            nint info = Send(Class("NSProcessInfo"), Sel("processInfo"));
            _activity = Send(Send(info, Sel("beginActivityWithOptions:reason:"), unchecked((nint)0x00FFFFFFL), NSString("A bot check or a download in the Browser window")), Sel("retain"));
        }
    }

    private void EndActivity(bool force = false)
    {
        if (_activity != 0 && (force || (_jobs.Check is null && !AnyDownloadRunning)))
        {
            SendVoid(Send(Class("NSProcessInfo"), Sel("processInfo")), Sel("endActivity:"), _activity);
            SendVoid(_activity, Sel("release"));
            _activity = 0;
        }
    }
}

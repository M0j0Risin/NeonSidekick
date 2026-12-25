using System.Runtime.Versioning;
using NeonSidekick.Diagnostics;
using static NeonSidekick.Viewer.AppKitNative;

namespace NeonSidekick.Viewer;

// ── The window driven by the model on a Mac (2026-12-09, the twinkling-stream plan's Item #1; unproven: .aot/mac_todo.md) ──

/// <summary>
/// The Mac window's side of <see cref="IBrowserDriver"/>: the scripts in the app's own <c>NeonSidekick</c> content world
/// (<see cref="MacBrowserKit.Evaluate"/>), WebKit's snapshot, and the bot check's responder-method input (<see cref="SendTo"/>), held to the
/// model's limits; the gate on the page's own loads in <see cref="DecideAction"/>, downloads cancelled while driven. Everything on the main
/// thread. Built on Windows from the Mac's own primitives and the Windows driver's shape; every part waits on a Mac run.
/// </summary>
internal sealed partial class MacBrowserWindow
{
    private MacDrive? _drive;

    // When the model has driven, for what it reads of the page (2026-12-24, as BrowserRecord keeps them on Windows).
    private readonly DriveSpans _spans = new();

    private static long NowMilliseconds => TimeProvider.System.GetUtcNow().ToUnixTimeMilliseconds();
    private int _modelDepth;

    /// <summary>The page the last drive ended on (2026-12-10, review #57).</summary>
    private string? _stoppedAt;

    private sealed class MacDrive(BrowserDriveGate gate)
    {
        public BrowserDriveGate Gate { get; } = gate;

        public int Navigations { get; set; }

        public bool BackPending { get; set; }

        public long Generation { get; set; }

        public string? Admitted { get; set; }

        /// <summary>The next started load is a re-sent hop of one already counted (2026-12-10, review #43): not counted again.</summary>
        public bool SkipCount { get; set; }

        public string? AdmittedOnce { get; set; }

        public bool ActOpen { get; set; }

        public int DepthBeforeOpen { get; set; }

        public int Pending { get; set; }

        public List<string> Refused { get; } = [];

        public int Downloads { get; set; }
    }

    public Task<bool> BeginDriveAsync(BrowserDriveGate gate, Uri? opening)
    {
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!Post(() =>
        {
            var run = _drive;
            if (run is null)
            {
                if (opening is null && _stoppedAt is { } was && !string.Equals(was, Source ?? "", StringComparison.Ordinal))
                {
                    _modelDepth = 0;   // a page the user moved to since the last drive (review #57)
                }

                run = new MacDrive(gate);
                _drive = run;
                _spans.Start(NowMilliseconds);
                RecordErrors();
            }

            _jobs.Driven = true;
            if (opening is not null)
            {
                run.Admitted = opening.AbsoluteUri;
                run.DepthBeforeOpen = _modelDepth;
                run.ActOpen = true;
                _modelDepth = 0;
            }

            ShowTitle();
            done.TrySetResult(true);
        }))
        {
            done.TrySetResult(false);
        }

        return done.Task;
    }

    public void EndDrive() => Post(() =>
    {
        _spans.Stop(NowMilliseconds);
        _stoppedAt = Source;
        _drive = null;
        _jobs.Driven = false;
        ShowTitle();
    });

    // The page the user took over and still has, and the drive's end told (2026-12-23, Items #5 and #6), as BrowserWindowThread's on Windows.
    private volatile string? _keptPage;
    private bool _lingered;

    /// <summary>Told on the main thread when the user ends a drive (<see cref="IBrowserDriver.Stopped"/>).</summary>
    public Action<BrowserDriveStop>? DriveStopped { get; set; }

    /// <summary>See <see cref="IBrowserDriver.KeptPage"/>.</summary>
    public string? KeptPage => _keptPage;

    /// <summary>See <see cref="IBrowserDriver.ReleaseKept"/>.</summary>
    public void ReleaseKept() => Post(() => _keptPage = null);

    // The bar's Take over: the drive ends here, the page stays as it is and is the user's.
    private void TakeOver()
    {
        if (_drive is null)
        {
            return;
        }

        DiagnosticLog.Info(Web.BrowserControlText.Category, Web.BrowserControlText.AuditTakenOver);
        _modelDepth = 0;
        _keptPage = Source ?? "";
        DriveStopped?.Invoke(BrowserDriveStop.TakenOver);   // before the drive goes, as on Windows (2026-12-25, the review's #17)
        _stoppedAt = Source;
        _spans.Clear();   // the page is the user's: what it did while the model had it goes too, as on Windows
        _drive = null;
        _jobs.Driven = false;
        ShowTitle();
        FocusPage();
    }

    // The window closing while driven: told as Take over is, unless it closes on its own after a bot check.
    private void DriveClosed()
    {
        _keptPage = null;
        if (_drive is not null && !_lingered)
        {
            DriveStopped?.Invoke(BrowserDriveStop.Closed);
        }

        _spans.Clear();
        _drive = null;   // the drive goes with the window (2026-12-09)
    }

    // WebKit tells an app nothing of a page's errors or requests (2026-12-23, Item #10): the errors come by a listener in the app's world, put
    // there again with each document, and the requests by the page's own timings when asked for.
    private void RecordErrors()
    {
        if (_drive is not null && _web != 0)
        {
            MacBrowserKit.Run(_web, BrowserScripts.RecordErrors());
        }
    }

    public void EndDriveAct() => Post(() =>
    {
        if (_drive is { } run)
        {
            run.ActOpen = false;
            run.BackPending = false;
            run.AdmittedOnce = null;   // the act's let-through dies with it (2026-12-11, review #1, #30)
        }
    });

    public void DriveAdmitOnce(Uri url) => Post(() =>
    {
        if (_drive is { } run)
        {
            run.AdmittedOnce = Llm.Tools.BrowserControl.SiteKey(url);
        }
    });

    public void CancelDriveOpen() => Post(() =>
    {
        if (_drive is { } run)
        {
            run.Admitted = null;
            run.ActOpen = false;
            _modelDepth = run.DepthBeforeOpen;
        }
    });

    public Task<BrowserDriveEvents> DriveTakeEventsAsync()
    {
        var done = new TaskCompletionSource<BrowserDriveEvents>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!Post(() =>
        {
            if (_drive is not { } run)
            {
                done.TrySetResult(BrowserDriveEvents.None);
                return;
            }

            var taken = new BrowserDriveEvents(run.Refused.ToArray(), run.Downloads);
            run.Refused.Clear();
            run.Downloads = 0;
            done.TrySetResult(taken);
        }))
        {
            done.TrySetResult(BrowserDriveEvents.None);
        }

        return done.Task;
    }

    /// <summary>
    /// A main-frame load started (<c>webView:didStartProvisionalNavigation:</c>), counted here since 2026-12-10 (review #43: WebKit's navigation
    /// action carries no redirect flag, so counting each decision counted every hop): one per load, its server redirects belonging to it. Not
    /// driven, or between the model's acts: the page is the user's (review #7).
    /// </summary>
    private void DriveStarted()
    {
        if (_drive is not { } run)
        {
            _modelDepth = 0;
            return;
        }

        if (run.SkipCount)
        {
            run.SkipCount = false;
            return;
        }

        run.Navigations++;
        if (!run.ActOpen)
        {
            _modelDepth = 0;
            return;
        }

        if (run.BackPending)
        {
            run.BackPending = false;
            _modelDepth = Math.Max(0, _modelDepth - 1);
        }
        else
        {
            _modelDepth++;
        }

        _keptPage = null;   // the model's own act left the page the user had kept
    }

    /// <summary>The gate on a frame's load while driven (2026-12-10, review #5), as <c>BrowserWindowThread.OnDriveFrame</c> on Windows.</summary>
    private bool DriveFrameAllows(string? url)
    {
        if (_drive is not { } run || url is null || !Uri.TryCreate(url, UriKind.Absolute, out var target) || target.Scheme is not ("http" or "https"))
        {
            return true;
        }

        switch (run.Gate.Judge(target))
        {
            case NavigationVerdict.Go:
                return true;
            case NavigationVerdict.Check:
                if (run.Gate.Warm is { } warm)
                {
                    _ = Task.Run(() => warm(target, CancellationToken.None));
                }

                return true;
            default:
                run.Refused.Add(target.AbsoluteUri);
                DiagnosticLog.Info(Web.BrowserControlText.Category, Web.BrowserControlText.AuditRefusedLoad(WebUi.WebUiAuth.Redacted(target.AbsoluteUri), "a frame refused"));
                return false;
        }
    }

    public Task<BrowserDriveState?> DriveStateAsync()
    {
        var done = new TaskCompletionSource<BrowserDriveState?>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!Post(() =>
        {
            if (_drive is not { } run || _web == 0)
            {
                done.TrySetResult(null);
                return;
            }

            done.TrySetResult(new BrowserDriveState(Source ?? "", _pageTitle ?? "", MacBrowserKit.Loading(_web), MacBrowserKit.CanGoBack(_web),
                run.Navigations, _modelDepth > 0, run.Pending > 0, Closed: false));
        }))
        {
            done.TrySetResult(BrowserDriveState.Gone);
        }

        return done.Task;
    }

    public Task<string?> DriveEvaluateAsync(string script)
    {
        var done = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!Post(() =>
        {
            if (_drive is null || _web == 0)
            {
                done.TrySetResult(null);
                return;
            }

            MacBrowserKit.EvaluateText(_web, script, answer => done.TrySetResult(answer));
        }))
        {
            done.TrySetResult(null);
        }

        return done.Task;
    }

    /// <summary>What the page did while the model had it (<see cref="BrowserScripts.Record"/>).</summary>
    public Task<string?> DriveRecordAsync() => DriveEvaluateAsync(BrowserScripts.Record(_spans.All));

    public Task<BrowserShot?> DriveScreenshotAsync(int maxWidth)
    {
        var done = new TaskCompletionSource<BrowserShot?>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!Post(() =>
        {
            if (_drive is null || _web == 0)
            {
                done.TrySetResult(null);
                return;
            }

            var bounds = SendRect(_web, Sel("bounds"));
            double width = MacBrowserRules.SnapshotWidth(maxWidth, bounds.Width, Scale);
            MacBrowserKit.Snapshot(_web, width, BrowserRemote.JpegQuality, (jpeg, _) =>
            {
                if (jpeg is not { Length: > 0 } picture || BrowserRemote.JpegWidth(picture) is not { } pixels)
                {
                    done.TrySetResult(null);
                    return;
                }

                int height = bounds.Width > 0 ? (int)Math.Round(pixels * bounds.Height / bounds.Width) : 0;
                done.TrySetResult(new BrowserShot(picture, pixels, height));
            });
        }))
        {
            done.TrySetResult(null);
        }

        return done.Task;
    }

    public Task<string?> DriveInputAsync(BrowserInput input, string expectedSite, int expectedNavigations)
    {
        var done = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!Post(() =>
        {
            if (_drive is not { } run || _web == 0)
            {
                done.TrySetResult(Web.BrowserControlText.Closed);
                return;
            }

            if (BrowserRemote.Check(input, BrowserInputLimits.Model) is { } refused)
            {
                done.TrySetResult(refused);
                return;
            }

            string site = Uri.TryCreate(Source ?? "", UriKind.Absolute, out var shown) ? Llm.Tools.BrowserControl.SiteKey(shown) : "";
            if (!string.Equals(site, expectedSite, StringComparison.Ordinal))
            {
                done.TrySetResult(Web.BrowserControlText.HostChanged(expectedSite));
                return;
            }

            if (run.Navigations != expectedNavigations)
            {
                done.TrySetResult(Web.BrowserControlText.PageChanged);
                return;
            }

            run.ActOpen = true;
            done.TrySetResult(SendTo(input) ? null : Web.BrowserControlText.DialogMaybe);
        }))
        {
            done.TrySetResult(Web.BrowserControlText.Closed);
        }

        return done.Task;
    }

    public Task<string?> DriveBackAsync()
    {
        var done = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!Post(() =>
        {
            if (_drive is not { } run || _web == 0)
            {
                done.TrySetResult(Web.BrowserControlText.Closed);
                return;
            }

            if (!MacBrowserKit.CanGoBack(_web))
            {
                done.TrySetResult(Web.BrowserControlText.NothingBack);
                return;
            }

            run.BackPending = true;
            run.ActOpen = true;
            SendVoid(_web, Sel("goBack"));
            done.TrySetResult(null);
        }))
        {
            done.TrySetResult(Web.BrowserControlText.Closed);
        }

        return done.Task;
    }

    /// <summary>The gate on a main-frame load (from <see cref="DecideAction"/>): true lets it through; a look-up or a question loads it after.</summary>
    private bool DriveAllows(string? url)
    {
        if (_drive is not { } run)
        {
            return true;   // the user's own load (counted by DriveStarted)
        }

        if (url is null || !Uri.TryCreate(url, UriKind.Absolute, out var target))
        {
            return true;
        }

        // A decision while a load is under way is a hop of it (review #43): a re-sent one isn't counted again.
        bool hop = _web != 0 && MacBrowserKit.Loading(_web);
        if (string.Equals(run.Admitted, target.AbsoluteUri, StringComparison.Ordinal))
        {
            run.Admitted = null;
            return true;
        }

        if (!hop && Llm.Tools.BrowserControl.TakesAdmission(run.AdmittedOnce, target))
        {
            run.AdmittedOnce = null;   // the act's target (review #3, #33), taken only by a load to its site (2026-12-11, review #30)
            return true;
        }

        var verdict = run.Gate.Judge(target);
        switch (verdict)
        {
            case NavigationVerdict.Go:
                return true;
            case NavigationVerdict.Refuse:
                run.Refused.Add(target.AbsoluteUri);
                DiagnosticLog.Info(Web.BrowserControlText.Category, Web.BrowserControlText.AuditRefusedLoad(WebUi.WebUiAuth.Redacted(target.AbsoluteUri), "refused"));
                return false;
            default:
                long generation = ++run.Generation;
                run.Pending++;
                _ = Task.Run(() => run.Gate.Admit(target, verdict, CancellationToken.None)).ContinueWith(asked =>
                {
                    bool admitted = asked.Status == TaskStatus.RanToCompletion && asked.Result;
                    if (!Post(() =>
                    {
                        run.Pending = Math.Max(0, run.Pending - 1);
                        if (_drive != run || run.Generation != generation)
                        {
                            return;
                        }

                        if (!admitted)
                        {
                            run.Refused.Add(target.AbsoluteUri);
                            return;
                        }

                        run.Admitted = target.AbsoluteUri;
                        run.SkipCount = hop;
                        Go(target.AbsoluteUri);
                    }))
                    {
                        run.Pending = Math.Max(0, run.Pending - 1);
                    }
                }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                return false;
        }
    }

    /// <summary>A download while driven: cancelled and counted.</summary>
    private bool DriveDownload()
    {
        if (_drive is not { } run)
        {
            return false;
        }

        run.Downloads++;
        return true;
    }
}

/// <summary><see cref="IBrowserDriver"/> on a Mac: the open window asked, each call waited for at most <see cref="WindowsBrowserDriver.Wait"/>'s time.</summary>
[SupportedOSPlatform("macos")]
internal sealed class MacBrowserDriver : IBrowserDriver
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    private MacBrowserWindow? _window;
    private BrowserDriveGate? _gate;

    public bool Driving => _gate is not null && Live() is not null;

    public async Task<bool> BeginAsync(BrowserDriveGate gate, Uri? opening)
    {
        ArgumentNullException.ThrowIfNull(gate);
        MacBrowserWindow window;
        if (opening is null)
        {
            if (MacBrowserWindows.OpenNow() is not { } open)
            {
                return false;
            }

            window = open;
        }
        else
        {
            try
            {
                window = await MacBrowserWindows.OpenForDriveAsync().ConfigureAwait(false);
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        if (!ReferenceEquals(_window, window))
        {
            _window?.EndDrive();
        }

        _window = window;
        _gate = gate;
        window.DriveStopped = how => Stopped?.Invoke(how);
        bool begun;
        try
        {
            begun = await window.BeginDriveAsync(gate, opening).WaitAsync(Wait).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            window.EndDrive();   // the queued begin undone (2026-12-10, review #58)
            begun = false;
        }

        if (!begun)
        {
            _gate = null;
        }

        return begun;
    }

    public async Task<BrowserDriveEvents> TakeEventsAsync(CancellationToken cancellationToken)
    {
        if (Live() is not { } window)
        {
            return BrowserDriveEvents.None;
        }

        try
        {
            return await window.DriveTakeEventsAsync().WaitAsync(Wait, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return BrowserDriveEvents.None;
        }
    }

    public void AdmitOnce(Uri url)
    {
        ArgumentNullException.ThrowIfNull(url);
        Live()?.DriveAdmitOnce(url);
    }

    public void EndAct() => Live()?.EndDriveAct();

    public void CancelOpen() => Live()?.CancelDriveOpen();

    public async Task<BrowserDriveState?> StateAsync(CancellationToken cancellationToken)
    {
        if (Live() is not { } window)
        {
            return _gate is null ? null : BrowserDriveState.Gone;
        }

        return await Waited(window.DriveStateAsync(), cancellationToken).ConfigureAwait(false) ?? BrowserDriveState.Gone;
    }

    public async Task<string?> EvaluateAsync(string script, CancellationToken cancellationToken) =>
        Live() is { } window ? await Waited(window.DriveEvaluateAsync(script), cancellationToken).ConfigureAwait(false) : null;

    public async Task<BrowserShot?> ScreenshotAsync(int maxWidth, CancellationToken cancellationToken) =>
        Live() is { } window ? await Waited(window.DriveScreenshotAsync(maxWidth), cancellationToken).ConfigureAwait(false) : null;

    public async Task<string?> InputAsync(BrowserInput input, string expectedSite, int expectedNavigations, CancellationToken cancellationToken)
    {
        if (Live() is not { } window)
        {
            return Web.BrowserControlText.Closed;
        }

        try
        {
            return await window.DriveInputAsync(input, expectedSite, expectedNavigations).WaitAsync(Wait, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return Web.BrowserControlText.DialogMaybe;
        }
    }

    public async Task<string?> BackAsync(CancellationToken cancellationToken)
    {
        if (Live() is not { } window)
        {
            return Web.BrowserControlText.Closed;
        }

        try
        {
            return await window.DriveBackAsync().WaitAsync(Wait, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return Web.BrowserControlText.DialogMaybe;
        }
    }

    public void End()
    {
        _gate = null;
        _window?.EndDrive();
        _window = null;
    }

    public void Mark(BrowserMark mark)
    {
        ArgumentNullException.ThrowIfNull(mark);
        Live()?.DriveMark(mark);
    }

    public bool Bodies => false;

    public async Task<BrowserRecordView?> RecordAsync(bool uncaught, CancellationToken cancellationToken) =>
        Live() is { } window ? Web.BrowserElements.ParseRecord(await Waited(window.DriveRecordAsync(), cancellationToken).ConfigureAwait(false)) : null;

    public Task<BrowserBody?> BodyAsync(int request, CancellationToken cancellationToken) => Task.FromResult<BrowserBody?>(BrowserBody.None(BrowserBodyMiss.Nothing));

    /// <summary>The window driven now (the live test).</summary>
    internal IBrowserGlowProbe? WindowForTests => Live();

    public event Action<BrowserDriveStop>? Stopped;

    public string? KeptPage => MacBrowserWindows.OpenNow()?.KeptPage;

    public void ReleaseKept() => MacBrowserWindows.OpenNow()?.ReleaseKept();

    private MacBrowserWindow? Live() => _window is { Live: true } window && ReferenceEquals(MacBrowserWindows.OpenNow(), window) ? window : null;

    private static async Task<T?> Waited<T>(Task<T?> task, CancellationToken cancellationToken) where T : class
    {
        try
        {
            return await task.WaitAsync(Wait, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return null;
        }
    }
}

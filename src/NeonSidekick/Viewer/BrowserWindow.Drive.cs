using System.Text.Json;
using NeonSidekick.Diagnostics;
using static NeonSidekick.Viewer.ViewerNative;

namespace NeonSidekick.Viewer;

// ── The window driven by the model (2026-12-09, the twinkling-stream plan's Item #1) ──────────

/// <summary>
/// The window's side of <see cref="IBrowserDriver"/> on Windows: scripts in an isolated world, pictures and trusted input over the DevTools
/// protocol (<see cref="WebViewHost.CallDevTools"/>), the gate on the page's own loads (<see cref="WebViewHost.DriveGate"/>). Everything runs on
/// the window's thread; the facade (<see cref="WindowsBrowserDriver"/>) waits with a timeout, since an open <c>alert()</c> holds every DevTools
/// call (the spike).
/// </summary>
/// <remarks>
/// Step 0's spike (2026-12-09, WebView2 on this PC): <c>Page.createIsolatedWorld</c> and <c>Runtime.evaluate</c> with its <c>contextId</c> work
/// with no domain enabled, and the page's own scripts don't see the world; <c>Input.insertText</c> and a dispatched click reach a window shown
/// without activation, which never takes the foreground; a <c>select()</c> then the inserted text replaces a field's contents; a world's context
/// answers E_INVALIDARG after a page load (made again by the frame's <c>loaderId</c>); an open <c>alert()</c> holds every DevTools call and
/// <c>Page.handleJavaScriptDialog</c> says no dialog shows (the Page domain is off), so a call is given up after its wait.
/// </remarks>
internal sealed unsafe partial class BrowserWindowThread
{
    /// <summary>The drive under way, on the window's thread; null with none.</summary>
    private DriveRun? _drive;

    /// <summary>
    /// How many pages the model has moved on from the user's (2026-12-09, Item #3): 0 is the user's page. A page load the drive lets through adds
    /// one, the model's Back takes one off, a load while not driven (the user's own) sets it to 0. Kept between drives.
    /// </summary>
    private int _modelDepth;

    /// <summary>The hosts reached while driven: never handed cookies over (a model-driven visit gives <c>web_fetch</c> nothing).</summary>
    private readonly HashSet<string> _drivenHosts = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The page the last drive ended on (2026-12-10, review #57): a drive begun on another one found it the user's.</summary>
    private string? _stoppedAt;

    private sealed class DriveRun(BrowserDriveGate gate)
    {
        public BrowserDriveGate Gate { get; } = gate;

        public int Navigations { get; set; }

        public bool BackPending { get; set; }

        public long Generation { get; set; }

        /// <summary>The one address let through without a judgement: the model's own open, or a page the user was asked about and let through.</summary>
        public string? Admitted { get; set; }

        /// <summary>The re-sent <see cref="Admitted"/> load was a redirect's hop, so it doesn't count again (2026-12-10, review #43).</summary>
        public bool AdmittedRedirect { get; set; }

        /// <summary>The act's target's site let through once (<see cref="IBrowserDriver.AdmitOnce"/>), taken by the next top-level load.</summary>
        public string? AdmittedOnce { get; set; }

        /// <summary>An act's window is open (2026-12-10, review #7): the loads it starts are the model's; others make the page the page's own.</summary>
        public bool ActOpen { get; set; }

        /// <summary>The page ownership before the open (<see cref="IBrowserDriver.CancelOpen"/>).</summary>
        public int DepthBeforeOpen { get; set; }

        /// <summary>Loads the gate holds while a lookup or a question runs (review #41).</summary>
        public int Pending { get; set; }

        public List<string> Refused { get; } = [];

        public int? Context { get; set; }

        public string? LoaderId { get; set; }
    }

    /// <summary>Begins a drive (<see cref="IBrowserDriver.Begin"/>): <paramref name="opening"/> is the model's own open, let through the gate once.</summary>
    public Task<bool> BeginDriveAsync(BrowserDriveGate gate, Uri? opening)
    {
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!Post(() =>
        {
            if (_closing)
            {
                done.TrySetResult(false);
                return;
            }

            var run = _drive;
            if (run is null)
            {
                // On the page shown: one the user moved to since the last drive ended is theirs (2026-12-10, review #57).
                if (opening is null && _stoppedAt is { } was && !string.Equals(was, _barState.Source ?? "", StringComparison.Ordinal))
                {
                    _modelDepth = 0;
                }

                run = new DriveRun(gate);
                _drive = run;
                StartRecord();
            }

            if (opening is not null)
            {
                run.Admitted = opening.AbsoluteUri;
                run.DepthBeforeOpen = _modelDepth;
                run.ActOpen = true;
                _modelDepth = 0;   // the open's load makes it 1
            }

            ShowTitle();
            done.TrySetResult(true);
        }))
        {
            done.TrySetResult(false);
        }

        return done.Task;
    }

    /// <summary>Ends the drive: the title's mark off, the gate open, the window the user's again.</summary>
    public void EndDrive() => Post(StopDrive);

    private void StopDrive()
    {
        if (_drive is null)
        {
            return;
        }

        _stoppedAt = _barState.Source;
        _downloads.Release(_drive);
        _drive = null;
        StopRecord();
        ShowTitle();
    }

    // The page the user took over and still has (2026-12-23, Item #6), read off the thread; null with none.
    private volatile string? _keptPage;
    private bool _lingered;
    private bool _stopTold;

    /// <summary>Told on this thread when the user ends a drive (<see cref="IBrowserDriver.Stopped"/>).</summary>
    public Action<BrowserDriveStop>? DriveStopped { get; set; }

    /// <summary>See <see cref="IBrowserDriver.KeptPage"/>.</summary>
    public string? KeptPage => _keptPage;

    /// <summary>See <see cref="IBrowserDriver.ReleaseKept"/>.</summary>
    public void ReleaseKept() => Post(() => _keptPage = null);

    // The bar's Take over (2026-12-23, the user's ask: closing the window was the only stop, and lost the page): the drive ends here, the page
    // stays as it is and is the user's, so the model asks before it sees it again.
    private void TakeOver()
    {
        if (_drive is null)
        {
            return;
        }

        DiagnosticLog.Info(Web.BrowserControlText.Category, Web.BrowserControlText.AuditTakenOver);
        _modelDepth = 0;
        _keptPage = _barState.Source ?? "";
        DriveStopped?.Invoke(BrowserDriveStop.TakenOver);   // before the drive goes (2026-12-25, the review's #17): a call that sees none knows why
        StopDrive();
        _record.Clear();   // the page is the user's
        _host?.Focus();
    }

    // The window closing while driven: told as Take over is, unless it closes on its own after a bot check, or failed. The drive itself goes with the
    // thread (EndAll): until then the hosts reached still count as the model's.
    private void DriveClosed()
    {
        _keptPage = null;
        if (_drive is not null && !_lingered && _failure is null && !_stopTold)
        {
            _stopTold = true;
            DriveStopped?.Invoke(BrowserDriveStop.Closed);
        }
    }

    // The user browsing on from the page they took over: the next one is kept as that was.
    private void KeepTaken(string source)
    {
        if (_keptPage is not null)
        {
            _keptPage = source;
        }
    }

    /// <summary>The act's window closed (<see cref="IBrowserDriver.EndAct"/>).</summary>
    public void EndDriveAct() => Post(() =>
    {
        if (_drive is { } run)
        {
            run.ActOpen = false;
            run.BackPending = false;   // a same-document Back started no load (review #67)
            run.AdmittedOnce = null;   // the act's let-through dies with it (2026-12-11, review #1, #30)
        }
    });

    /// <summary>A load to <paramref name="url"/>'s site let through once (<see cref="IBrowserDriver.AdmitOnce"/>).</summary>
    public void DriveAdmitOnce(Uri url) => Post(() =>
    {
        if (_drive is { } run)
        {
            run.AdmittedOnce = Llm.Tools.BrowserControl.SiteKey(url);
        }
    });

    /// <summary>The open undone (<see cref="IBrowserDriver.CancelOpen"/>).</summary>
    public void CancelDriveOpen() => Post(() =>
    {
        if (_drive is { } run)
        {
            run.Admitted = null;
            run.ActOpen = false;
            _modelDepth = run.DepthBeforeOpen;
        }
    });

    /// <summary>The refused loads and the downloads, taken (<see cref="IBrowserDriver.TakeEventsAsync"/>).</summary>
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

            var taken = new BrowserDriveEvents(run.Refused.ToArray(), _downloads.Take(run));
            run.Refused.Clear();
            done.TrySetResult(taken);
        }))
        {
            done.TrySetResult(BrowserDriveEvents.None);
        }

        return done.Task;
    }

    /// <summary>Whether a drive is on (read off the thread: a hint, not a promise).</summary>
    public bool DriveOn => _drive is not null;

    public Task<BrowserDriveState?> DriveStateAsync()
    {
        var done = new TaskCompletionSource<BrowserDriveState?>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!Post(() =>
        {
            if (_drive is not { } run)
            {
                done.TrySetResult(null);
                return;
            }

            done.TrySetResult(new BrowserDriveState(_barState.Source ?? "", _pageTitle ?? "", _barState.Loading, _host is { IsCreated: true } host && host.CanGoBack,
                run.Navigations, _modelDepth > 0, run.Pending > 0, Closed: false, Downloading: _downloads.Under(run)));
        }))
        {
            done.TrySetResult(BrowserDriveState.Gone);
        }

        return done.Task;
    }

    /// <summary>A script in the page's isolated world; its string answer, or null.</summary>
    public Task<string?> DriveEvaluateAsync(string script)
    {
        var done = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!Post(() => Evaluate(script, done, retried: false)))
        {
            done.TrySetResult(null);
        }

        return done.Task;
    }

    private void Evaluate(string script, TaskCompletionSource<string?> done, bool retried)
    {
        if (_drive is not { } run || _host is not { IsCreated: true } host)
        {
            done.TrySetResult(null);
            return;
        }

        WithWorld(run, host, context =>
        {
            if (context is not { } id)
            {
                done.TrySetResult(null);
                return;
            }

            string parameters = BrowserRemote.Json(w =>
            {
                w.WriteString("expression", script);
                w.WriteNumber("contextId", id);
                w.WriteBoolean("returnByValue", true);
            });
            if (!host.CallDevTools("Runtime.evaluate", parameters, (hr, json) =>
            {
                if (hr < 0 && !retried)
                {
                    run.Context = null;   // the world went with its document: made again, once
                    run.LoaderId = null;
                    Evaluate(script, done, retried: true);
                    return;
                }

                done.TrySetResult(hr < 0 ? null : StringResult(json));
            }))
            {
                done.TrySetResult(null);
            }
        });
    }

    // The isolated world of the page's current document: kept by its loaderId, made when that changed.
    private static void WithWorld(DriveRun run, WebViewHost host, Action<int?> then)
    {
        if (!host.CallDevTools("Page.getFrameTree", "{}", (hr, json) =>
        {
            if (hr < 0 || !TryReadFrame(json, out string frameId, out string loaderId))
            {
                then(null);
                return;
            }

            if (run.Context is { } kept && run.LoaderId == loaderId)
            {
                then(kept);
                return;
            }

            string parameters = BrowserRemote.Json(w =>
            {
                w.WriteString("frameId", frameId);
                w.WriteString("worldName", "NeonSidekick");
            });
            if (!host.CallDevTools("Page.createIsolatedWorld", parameters, (hr2, json2) =>
            {
                if (hr2 >= 0 && TryReadContext(json2, out int context))
                {
                    run.Context = context;
                    run.LoaderId = loaderId;
                    then(context);
                }
                else
                {
                    then(null);
                }
            }))
            {
                then(null);
            }
        }))
        {
            then(null);
        }
    }

    public Task<BrowserShot?> DriveScreenshotAsync(int maxWidth)
    {
        var done = new TaskCompletionSource<BrowserShot?>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!Post(() =>
        {
            if (_drive is null || _host is not { IsCreated: true } host)
            {
                done.TrySetResult(null);
                return;
            }

            Unminimize();
            ReadDriveViewport(host, viewport =>
            {
                if (viewport is null)
                {
                    done.TrySetResult(null);
                    return;
                }

                string parameters = BrowserRemote.ScreenshotParameters(viewport, maxWidth, _drivePixelsPerDip);
                double scale = BrowserRemote.ScaleFor(viewport, maxWidth, _drivePixelsPerDip);
                if (!host.CallDevTools("Page.captureScreenshot", parameters, (hr, json) =>
                {
                    if (hr < 0 || !BrowserAnswers.TryReadScreenshot(json, out byte[] jpeg) || BrowserRemote.JpegWidth(jpeg) is not { } width)
                    {
                        done.TrySetResult(null);
                        return;
                    }

                    if (BrowserRemote.PixelsPerDip(width, viewport, scale) is { } perDip)
                    {
                        _drivePixelsPerDip = perDip;
                    }

                    int height = viewport.Width > 0 ? (int)Math.Round(width * viewport.Height / viewport.Width) : 0;
                    done.TrySetResult(new BrowserShot(jpeg, width, height));
                }))
                {
                    done.TrySetResult(null);
                }
            });
        }))
        {
            done.TrySetResult(null);
        }

        return done.Task;
    }

    private double _drivePixelsPerDip = 1;

    /// <summary>
    /// <paramref name="input"/> into the page under the model's limits, only while the page is still on <paramref name="expectedSite"/> and no load
    /// has begun since <paramref name="expectedNavigations"/> — read in the same work item as the send, so a page that moved on meanwhile gets
    /// nothing. Null once sent (the act's window open), else why not.
    /// </summary>
    public Task<string?> DriveInputAsync(BrowserInput input, string expectedSite, int expectedNavigations)
    {
        var done = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!Post(() =>
        {
            if (_drive is null || _host is not { IsCreated: true } host)
            {
                done.TrySetResult(Web.BrowserControlText.Closed);
                return;
            }

            if (BrowserRemote.Check(input, BrowserInputLimits.Model) is { } refused)
            {
                done.TrySetResult(refused);
                return;
            }

            Unminimize();
            ReadDriveViewport(host, viewport =>
            {
                string site = Uri.TryCreate(_barState.Source ?? "", UriKind.Absolute, out var shown) ? Llm.Tools.BrowserControl.SiteKey(shown) : "";
                if (!string.Equals(site, expectedSite, StringComparison.Ordinal))
                {
                    done.TrySetResult(Web.BrowserControlText.HostChanged(expectedSite));
                    return;
                }

                if (viewport is null || _drive is not { } run)
                {
                    done.TrySetResult(Web.BrowserControlText.DialogMaybe);
                    return;
                }

                if (run.Navigations != expectedNavigations)
                {
                    done.TrySetResult(Web.BrowserControlText.PageChanged);   // a load on the same site while the question was open (review #34)
                    return;
                }

                run.ActOpen = true;
                Send(host, BrowserRemote.Commands(input, viewport), 0, ok => done.TrySetResult(ok ? null : Web.BrowserControlText.DialogMaybe));
            });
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
            if (_drive is not { } run || _host is not { IsCreated: true } host)
            {
                done.TrySetResult(Web.BrowserControlText.Closed);
                return;
            }

            if (!host.CanGoBack)
            {
                done.TrySetResult(Web.BrowserControlText.NothingBack);
                return;
            }

            run.BackPending = true;
            run.ActOpen = true;
            host.GoBack();
            done.TrySetResult(null);
        }))
        {
            done.TrySetResult(Web.BrowserControlText.Closed);
        }

        return done.Task;
    }

    // The visible part as DevTools has it now; null when it didn't answer.
    private static void ReadDriveViewport(WebViewHost host, Action<BrowserViewport?> then)
    {
        if (!host.CallDevTools("Page.getLayoutMetrics", "{}", (hr, json) => then(hr >= 0 && BrowserAnswers.TryReadViewport(json, out var viewport) ? viewport : null)))
        {
            then(null);
        }
    }

    /// <summary>
    /// The gate on a page load (<see cref="WebViewHost.DriveGate"/>), on the window's thread: true lets it through. Not driven: the user's own load,
    /// which makes the page theirs again. Driven: the gate's verdict; a look-up or a question stops the load, and it is made again once let through,
    /// while the drive is still on and nothing newer started.
    /// </summary>
    private bool OnDriveNavigation(string uri, bool redirected)
    {
        if (_drive is not { } run)
        {
            if (!redirected)
            {
                _modelDepth = 0;
            }

            return true;
        }

        if (!Uri.TryCreate(uri, UriKind.Absolute, out var url))
        {
            return true;
        }

        if (string.Equals(run.Admitted, url.AbsoluteUri, StringComparison.Ordinal))
        {
            run.Admitted = null;
            Count(run, redirected || run.AdmittedRedirect);   // a re-sent hop is still its load's (review #43)
            run.AdmittedRedirect = false;
            return true;
        }

        if (!redirected && Llm.Tools.BrowserControl.TakesAdmission(run.AdmittedOnce, url))
        {
            // The act's target, judged and asked about before the act (review #3, #33): taken only by a load to its site (2026-12-11, review #30:
            // another site's load, refused or held, no longer eats it); the act's end clears what's left.
            run.AdmittedOnce = null;
            Count(run, redirected: false);
            return true;
        }

        var verdict = run.Gate.Judge(url);
        switch (verdict)
        {
            case NavigationVerdict.Go:
                Count(run, redirected);
                return true;
            case NavigationVerdict.Refuse:
                run.Refused.Add(url.AbsoluteUri);
                DiagnosticLog.Info(Web.BrowserControlText.Category, Web.BrowserControlText.AuditRefusedLoad(WebUi.WebUiAuth.Redacted(url.AbsoluteUri), "refused"));
                return false;
            default:
                long generation = ++run.Generation;
                run.Pending++;
                _ = AdmitLaterAsync(run, url, verdict, generation, redirected);
                return false;
        }
    }

    /// <summary>
    /// The gate on a frame's load while driven (2026-12-10, review #5, the user's call: frames only), on the window's thread: an http or https frame
    /// is judged by the drive's gate, a refusal and a local page under <c>internet</c> cancelled and named in the next answer (a frame never asks);
    /// a name not looked up yet goes, and is looked up in the background so the next load from it is judged by the cache. Not driven, or another
    /// scheme (<c>about:srcdoc</c>, <c>data:</c>, <c>blob:</c>): it goes.
    /// </summary>
    private bool OnDriveFrame(string uri)
    {
        if (_drive is not { } run || !Uri.TryCreate(uri, UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https"))
        {
            return true;
        }

        switch (run.Gate.Judge(url))
        {
            case NavigationVerdict.Go:
                return true;
            case NavigationVerdict.Check:
                if (run.Gate.Warm is { } warm)
                {
                    _ = Task.Run(() => warm(url, CancellationToken.None));
                }

                return true;
            default:
                run.Refused.Add(url.AbsoluteUri);
                DiagnosticLog.Info(Web.BrowserControlText.Category, Web.BrowserControlText.AuditRefusedLoad(WebUi.WebUiAuth.Redacted(url.AbsoluteUri), "a frame refused"));
                return false;
        }
    }

    private void Count(DriveRun run, bool redirected)
    {
        if (redirected)
        {
            return;   // a hop of the same load
        }

        run.Navigations++;
        if (!run.ActOpen)
        {
            _modelDepth = 0;   // a load the page started between the model's acts: the page is no longer the model's (review #7)
            return;
        }

        if (run.BackPending)
        {
            run.BackPending = false;
            _modelDepth = Math.Max(0, _modelDepth - 1);
            _keptPage = null;
        }
        else
        {
            _modelDepth++;
            _keptPage = null;   // the model's own act left the page the user had kept
        }
    }

    // Off the window's thread (a lookup, a question), then back on it. Continuations: the class is unsafe, which await is not allowed in.
    private Task AdmitLaterAsync(DriveRun run, Uri url, NavigationVerdict verdict, long generation, bool redirected) =>
        Task.Run(() => run.Gate.Admit(url, verdict, CancellationToken.None)).ContinueWith(asked =>
        {
            if (asked.IsFaulted)
            {
                DiagnosticLog.Debug(Web.BrowserControlText.Category, "A page load's check failed: " + asked.Exception?.GetBaseException().Message);
            }

            AdmitAnswered(run, url, generation, asked.Status == TaskStatus.RanToCompletion && asked.Result, redirected);
        }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

    private void AdmitAnswered(DriveRun run, Uri url, long generation, bool admitted, bool redirected)
    {
        if (!Post(() =>
        {
            run.Pending = Math.Max(0, run.Pending - 1);
            if (_drive != run || run.Generation != generation)
            {
                return;   // the drive ended, or a newer load started
            }

            if (!admitted)
            {
                run.Refused.Add(url.AbsoluteUri);
                return;
            }

            run.Admitted = url.AbsoluteUri;
            run.AdmittedRedirect = redirected;
            _host?.Navigate(url.AbsoluteUri);
        }))
        {
            run.Pending = Math.Max(0, run.Pending - 1);
        }
    }

    /// <summary>A download while driven (2026-12-31, the user's ask; canceled until then): held, judged and followed by <see cref="WindowDownloads"/>.</summary>
    private bool DriveDownload(WebViewDownload download)
    {
        if (_drive is not { } run)
        {
            return false;
        }

        download.Hold();
        download.Follow(_downloads.Drive(download, run.Gate, run, download.Total));
        return true;
    }

    private static bool TryReadFrame(string? json, out string frameId, out string loaderId)
    {
        frameId = "";
        loaderId = "";
        if (json is null)
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.TryGetProperty("frameTree", out var tree) && tree.TryGetProperty("frame", out var frame)
                && frame.TryGetProperty("id", out var id) && frame.TryGetProperty("loaderId", out var loader))
            {
                frameId = id.GetString() ?? "";
                loaderId = loader.GetString() ?? "";
                return frameId.Length > 0;
            }
        }
        catch (JsonException)
        {
        }
        catch (InvalidOperationException)
        {
        }

        return false;
    }

    private static bool TryReadContext(string? json, out int context)
    {
        context = 0;
        if (json is null)
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.TryGetProperty("executionContextId", out var id) && id.TryGetInt32(out context);
        }
        catch (JsonException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary><c>Runtime.evaluate</c>'s string answer (returnByValue), or null for an exception or another kind.</summary>
    internal static string? StringResult(string? json)
    {
        if (json is null)
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.TryGetProperty("exceptionDetails", out _))
            {
                return null;
            }

            return root.TryGetProperty("result", out var result) && result.TryGetProperty("value", out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}

/// <summary>
/// <see cref="IBrowserDriver"/> on Windows: the open window's thread asked, each call waited for at most <see cref="Wait"/> (an <c>alert()</c>
/// holds the page's every DevTools answer). <see cref="Begin"/> for the model's own open starts the window as the open does.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
internal sealed class WindowsBrowserDriver(Func<BrowserWindowThread?> openNow) : IBrowserDriver
{
    /// <summary>How long one call waits for the page.</summary>
    public static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    private BrowserWindowThread? _window;
    private BrowserDriveGate? _gate;

    public bool Driving => _gate is not null && Live() is not null;

    public async Task<bool> BeginAsync(BrowserDriveGate gate, Uri? opening)
    {
        ArgumentNullException.ThrowIfNull(gate);
        BrowserWindowThread window;
        if (opening is null)
        {
            if (openNow() is not { } open)
            {
                return false;
            }

            window = open;
        }
        else
        {
            try
            {
                // The window the open goes to (BrowserWindow.Open hands the one open, or starts it as the open's own call would).
                window = await Task.Run(BrowserWindow.Open).ConfigureAwait(false);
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
            // The window didn't answer (an alert(), 2026-12-10, review #58): no drive, and its queued begin undone by an end queued after it.
            window.EndDrive();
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

        var sending = window.DriveInputAsync(input, expectedSite, expectedNavigations);
        try
        {
            return await sending.WaitAsync(Wait, cancellationToken).ConfigureAwait(false);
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

    public bool Bodies => true;

    public async Task<BrowserRecordView?> RecordAsync(bool uncaught, CancellationToken cancellationToken) =>
        Live() is { } window ? await Waited(window.DriveRecordAsync(uncaught), cancellationToken).ConfigureAwait(false) : null;

    public async Task<BrowserBody?> BodyAsync(int request, CancellationToken cancellationToken) =>
        Live() is { } window ? await Waited(window.DriveBodyAsync(request), cancellationToken).ConfigureAwait(false) : null;

    /// <summary>The window driven now (the live test).</summary>
    internal IBrowserGlowProbe? WindowForTests => Live();

    public event Action<BrowserDriveStop>? Stopped;

    public string? KeptPage => openNow()?.KeptPage;

    public void ReleaseKept() => openNow()?.ReleaseKept();

    // The window the drive began on, while it is still the open one.
    private BrowserWindowThread? Live() => _window is { Alive: true } window && ReferenceEquals(openNow(), window) ? window : null;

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

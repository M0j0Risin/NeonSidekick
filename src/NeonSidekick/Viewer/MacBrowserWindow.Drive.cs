using System.Runtime.Versioning;
using NeonSidekick.Diagnostics;
using static NeonSidekick.Viewer.AppKitNative;

namespace NeonSidekick.Viewer;

// ── The window driven by the model on a Mac (2026-12-09, the twinkling-stream plan's Item #1; unproven: .notes/mac_todo.md) ──

/// <summary>
/// The Mac window's side of <see cref="IBrowserDriver"/>: the scripts in the app's own <c>NeonSidekick</c> content world
/// (<see cref="MacBrowserKit.Evaluate"/>), WebKit's snapshot, and the bot check's responder-method input (<see cref="SendTo"/>), held to the
/// model's limits; the gate on the page's own loads in <see cref="DecideAction"/>, downloads cancelled while driven. Everything on the main
/// thread. Built on Windows from the Mac's own primitives and the Windows driver's shape; every part waits on a Mac run.
/// </summary>
internal sealed partial class MacBrowserWindow
{
    private MacDrive? _drive;
    private int _modelDepth;

    private sealed class MacDrive(BrowserDriveGate gate)
    {
        public BrowserDriveGate Gate { get; } = gate;

        public int Navigations { get; set; }

        public bool BackPending { get; set; }

        public long Generation { get; set; }

        public string? Admitted { get; set; }

        public List<string> Refused { get; } = [];

        public int Downloads { get; set; }
    }

    public Task<bool> BeginDriveAsync(BrowserDriveGate gate, Uri? opening)
    {
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!Post(() =>
        {
            var run = _drive ?? new MacDrive(gate);
            _drive = run;
            _jobs.Driven = true;
            if (opening is not null)
            {
                run.Admitted = opening.AbsoluteUri;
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
        _drive = null;
        _jobs.Driven = false;
        ShowTitle();
    });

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

            var refused = run.Refused.ToArray();
            run.Refused.Clear();
            int downloads = run.Downloads;
            run.Downloads = 0;
            done.TrySetResult(new BrowserDriveState(Source ?? "", _pageTitle ?? "", MacBrowserKit.Loading(_web), MacBrowserKit.CanGoBack(_web),
                run.Navigations, _modelDepth > 0, refused, downloads, Closed: false));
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

            MacBrowserKit.Evaluate(_web, script, answer => done.TrySetResult(answer));
        }))
        {
            done.TrySetResult(null);
        }

        return done.Task;
    }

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

    public Task<string?> DriveInputAsync(BrowserInput input, string expectedHost)
    {
        var done = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!Post(() =>
        {
            if (_drive is null || _web == 0)
            {
                done.TrySetResult(Web.BrowserControlText.Closed);
                return;
            }

            if (BrowserRemote.Check(input, BrowserInputLimits.Model) is { } refused)
            {
                done.TrySetResult(refused);
                return;
            }

            if (!string.Equals(BrowserPage.HostOf(Source ?? "") ?? "", expectedHost, StringComparison.OrdinalIgnoreCase))
            {
                done.TrySetResult(Web.BrowserControlText.HostChanged(expectedHost));
                return;
            }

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
            _modelDepth = 0;   // the user's own load
            return true;
        }

        if (url is null || !Uri.TryCreate(url, UriKind.Absolute, out var target))
        {
            return true;
        }

        if (string.Equals(run.Admitted, target.AbsoluteUri, StringComparison.Ordinal))
        {
            run.Admitted = null;
            CountDrive(run);
            return true;
        }

        var verdict = run.Gate.Judge(target);
        switch (verdict)
        {
            case NavigationVerdict.Go:
                CountDrive(run);
                return true;
            case NavigationVerdict.Refuse:
                run.Refused.Add(target.AbsoluteUri);
                DiagnosticLog.Info(Web.BrowserControlText.Category, Web.BrowserControlText.AuditRefusedLoad(WebUi.WebUiAuth.Redacted(target.AbsoluteUri), "refused"));
                return false;
            default:
                long generation = ++run.Generation;
                _ = Task.Run(() => run.Gate.Admit(target, verdict, CancellationToken.None)).ContinueWith(asked =>
                {
                    bool admitted = asked.Status == TaskStatus.RanToCompletion && asked.Result;
                    Post(() =>
                    {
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
                        Go(target.AbsoluteUri);
                    });
                }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                return false;
        }
    }

    private void CountDrive(MacDrive run)
    {
        run.Navigations++;
        if (run.BackPending)
        {
            run.BackPending = false;
            _modelDepth = Math.Max(0, _modelDepth - 1);
        }
        else
        {
            _modelDepth++;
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
        bool begun = await window.BeginDriveAsync(gate, opening).WaitAsync(Wait).ConfigureAwait(false);
        if (!begun)
        {
            _gate = null;
        }

        return begun;
    }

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

    public async Task<string?> InputAsync(BrowserInput input, string expectedHost, CancellationToken cancellationToken)
    {
        if (Live() is not { } window)
        {
            return Web.BrowserControlText.Closed;
        }

        try
        {
            return await window.DriveInputAsync(input, expectedHost).WaitAsync(Wait, cancellationToken).ConfigureAwait(false);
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

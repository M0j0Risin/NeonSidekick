using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.Json;
using NeonSidekick.Diagnostics;
using static NeonSidekick.Viewer.ViewerNative;
using static NeonSidekick.Viewer.WebViewNative;

namespace NeonSidekick.Viewer;

/// <summary>The step of <see cref="WebViewHost"/>'s chain that failed.</summary>
internal enum WebViewStep
{
    /// <summary><see cref="WebViewNative.LoaderFileName"/> is not beside the exe.</summary>
    Loader,
    Environment,
    Controller,
    View,
    Settings,
    VirtualHost,
    Subscribe,
    Navigate,
}

/// <summary>
/// What a <see cref="WebViewHost"/> is for (2026-10-13, when the Browser window came beside the video window): the browser's
/// arguments, the virtual host its own page is served from (null: none), which top-level navigations may go ahead, whether the
/// settings are locked down to a player's (<see cref="WebViewNative.LockDown"/>) or left as a browser's
/// (<see cref="WebViewNative.AllowBrowsing"/>), whether it browses — a new window the page asks for opens in place, and the
/// navigation, title, address and download events are subscribed — and the log category its lines go under.
/// </summary>
internal sealed record WebViewProfile(string BrowserArguments, string? HostName, Func<string?, bool> Allows, bool LockedDown, bool Browsing, string Category)
{
    /// <summary>The video window's: the player page on its virtual host and nothing else, as it was from 2026-10-05.</summary>
    public static WebViewProfile Video { get; } = new(WebViewOptions.BrowserArguments, VideoPage.HostName, VideoPage.IsOurs, LockedDown: true, Browsing: false, "Video");

    /// <summary>
    /// The Windows video window's since 2026-11-12 (the video-files plan): <see cref="Video"/>'s, and also <paramref name="siteFolder"/>'s file page,
    /// whose <c>file:</c> address depends on the home, so it is made per window start with the folder bound (<see cref="VideoPage.IsOurs(string?, string)"/>).
    /// The same browser arguments, so the shared user data folder's options stay equal.
    /// </summary>
    public static WebViewProfile VideoFor(string siteFolder) =>
        Video with { Allows = uri => VideoPage.IsOurs(uri, siteFolder) };

    /// <summary>
    /// The Browser window's: any web page (<see cref="BrowserPage.Allows"/>), a browser's settings, and since 2026-10-14 (the PDF plan's phase
    /// 4a) the staged PDFs' host (<see cref="PdfView.HostName"/>), mapped when the window gives its folder.
    /// </summary>
    public static WebViewProfile Browser { get; } = new("", PdfView.HostName, BrowserPage.Allows, LockedDown: false, Browsing: true, "Browser");
}

/// <summary>
/// One WebView2 inside a window of ours (2026-10-05, the video window): the asynchronous chain WebView2 is built by —
/// environment, then a controller parented to the window, then the view, its settings locked down
/// (<see cref="WebViewNative.LockDown"/>), the page's folder mapped to <see cref="VideoPage.HostName"/>, the three events
/// subscribed, and the page navigated to — and the calls the window makes on it afterwards (bounds, a moved parent, a web
/// message, a script, close).
///
/// <para>Thread: WebView2 belongs to the thread that made its environment, an STA thread pumping messages; every completion
/// and event arrives on it, from inside that thread's <c>GetMessageW</c>. So this class is made and used on the window's
/// own thread and nowhere else (each call checks); what another thread wants, it posts to the window.</para>
///
/// <para>Navigation: <c>NavigationStarting</c> sees top-level navigations only, and cancels each one off the page's host
/// (<see cref="VideoPage.IsOurs"/>): a script's <c>location.href</c>, a link out of the player. The embed's iframe and the
/// <c>iframe_api</c> script are not top-level (they would come through <c>FrameNavigationStarting</c>, subscribed for the Browser profile
/// alone since 2026-12-10, review #5: the driven window's frames), so the filter never gets in the player's way. A link the player opens in a new window (the YouTube logo, "Watch on YouTube")
/// becomes <see cref="Popup"/>, handled so no browser window of WebView2's opens; the caller gives it to the default browser.
/// No watch-page fallback for an embed YouTube refuses (the user's call): that would mean letting youtube.com, its consent and
/// sign-in pages through the filter.</para>
///
/// <para>Focus: nothing here moves focus (no <c>MoveFocus</c>); the window shows without activation, and the keyboard stays
/// with the terminal until the user clicks into the video (Phase 0: the foreground stayed on Windows Terminal throughout).</para>
///
/// <para>Since 2026-10-13 a <see cref="WebViewProfile"/> says what the host is for: the video window's as above, or the Browser
/// window's (the bot checks), which goes to any web page, keeps a browser's settings, opens a new window in place, and reports its
/// navigations, title, address and downloads (<see cref="NavigationDone"/>, <see cref="TitleChanged"/>, <see cref="SourceChanged"/>,
/// <see cref="DownloadStarting"/>); it reads its cookies over the DevTools protocol (<see cref="CallDevTools"/>) and prints itself to
/// PDF (<see cref="PrintToPdf"/>).</para>
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe partial class WebViewHost
{
    private readonly nint _parent;
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private WebViewProfile _profile = WebViewProfile.Video;
    private string? _siteFolder;
    private string _url = "";
    private nint _environment;
    private nint _controller;
    private nint _webView;
    private nint _webView3;
    private nint _webView4;
    private nint _webView7;
    private nint _webView13;
    private nint _profile2;
    private readonly List<nint> _receivers = [];
    private bool _closed;

    public WebViewHost(nint parent) => _parent = parent;

    /// <summary>The view is made, its page navigating.</summary>
    public Action? Created { get; set; }

    /// <summary>A string message from the page (<c>chrome.webview.postMessage</c>).</summary>
    public Action<string>? Message { get; set; }

    /// <summary>A new window the page asked for, its URL; already handled, so nothing opened.</summary>
    public Action<string>? Popup { get; set; }

    /// <summary>A top-level navigation off the page's host, cancelled.</summary>
    public Action<string>? Refused { get; set; }

    /// <summary>
    /// A key going down while the view has the keyboard, its virtual-key code and whether it is a held key's repeat (2026-12-30): true when the window took it (the view then
    /// never sees it). Only accelerators come here — a key that types nothing, or one with Ctrl or Alt held, Escape always —
    /// so Space, the arrows and the letters stay the player's.
    /// </summary>
    public Func<int, bool, bool>? Key { get; set; }

    /// <summary>The page entered (true) or left (false) full screen — the player's own button, a double-click on the video.</summary>
    public Action<bool>? FullScreen { get; set; }

    /// <summary>A step of the chain failed with its HRESULT; the host is closed.</summary>
    public Action<WebViewStep, int>? Failed { get; set; }

    /// <summary>A browsing profile's top-level navigation completed: whether without a network error, and its HTTP status (0 when none).</summary>
    public Action<bool, int>? NavigationDone { get; set; }

    /// <summary>A browsing profile's page title changed.</summary>
    public Action<string>? TitleChanged { get; set; }

    /// <summary>A browsing profile's address changed (a navigation, a redirect, a history move).</summary>
    public Action<string>? SourceChanged { get; set; }

    /// <summary>A browsing profile's page would download a file: go ahead (nothing done), held, or refused (<see cref="WebViewDownload"/>, 2026-12-31).</summary>
    public Action<WebViewDownload>? DownloadStarting { get; set; }

    /// <summary>Asked once, before the first page: given a way to say where downloads go, which answers whether the browser took it (2026-12-31).</summary>
    public Action<Func<string, bool>>? DownloadFolder { get; set; }

    /// <summary>A browsing profile's back and forward list changed (<see cref="CanGoBack"/>, <see cref="CanGoForward"/>).</summary>
    public Action? HistoryChanged { get; set; }

    /// <summary>A browsing profile's top-level navigation was let through, its address: the page loads until <see cref="NavigationDone"/>.</summary>
    public Action<string>? NavigationBegan { get; set; }

    /// <summary>
    /// The driven Browser window's gate (2026-12-09, the twinkling-stream plan's Item #1): every top-level load the profile allows, with whether it
    /// is a redirect's hop; false cancels it. Null lets every one through.
    /// </summary>
    public Func<string, bool, bool>? DriveGate { get; set; }

    /// <summary>The driven Browser window's gate on a frame's load (2026-12-10, review #5): false cancels it. Null lets every one through.</summary>
    public Func<string, bool>? DriveFrameGate { get; set; }

    /// <summary>
    /// The pixels at the top of the window the view leaves alone (2026-10-13, the Browser window's navigation bar); 0, the whole
    /// client area, for the video window. <see cref="Resize"/> applies it.
    /// </summary>
    public int TopInset { get; set; }

    public bool IsCreated => _webView != 0;

    /// <summary>
    /// Starts the chain for <paramref name="profile"/>: the environment over <paramref name="userDataFolder"/>, then everything else as
    /// WebView2 answers, ending on <see cref="Created"/> or <see cref="Failed"/>; the profile's arguments, its virtual host over
    /// <paramref name="siteFolder"/> when it has one, its navigation rule and settings (2026-10-13). Returns false when it failed at once
    /// (no loader, no runtime). Every caller names its profile (2026-11-13: the video window's is <see cref="WebViewProfile.VideoFor"/>,
    /// which lets its file page through).
    /// </summary>
    public bool Start(string userDataFolder, string? siteFolder, string url, WebViewProfile profile)
    {
        OnThread();
        _profile = profile ?? throw new ArgumentNullException(nameof(profile));
        _siteFolder = siteFolder;
        _url = url;
        nint done = WebViewHandler.Completed(IidEnvironmentCompleted, OnEnvironment);
        nint options = WebViewOptions.Create(profile.BrowserArguments);
        try
        {
            int hr = CreateCoreWebView2EnvironmentWithOptions(null, userDataFolder, options, done);
            return hr >= 0 || Fail(WebViewStep.Environment, hr);
        }
        catch (DllNotFoundException)
        {
            return Fail(WebViewStep.Loader, unchecked((int)0x8007007E));   // HRESULT_FROM_WIN32(ERROR_MOD_NOT_FOUND)
        }
        finally
        {
            WebViewOptions.Release(options);
            WebViewHandler.Release(done);
        }
    }

    /// <summary>Fits the view to the window's client area (on <c>WM_SIZE</c>).</summary>
    public void Resize()
    {
        OnThread();
        if (_controller != 0)
        {
            Rect client;
            GetClientRect(_parent, &client);
            client.Top = Math.Min(client.Bottom, client.Top + TopInset);
            PutBounds(_controller, client);
        }
    }

    /// <summary>Tells the view its window moved (on <c>WM_MOVE</c>), so its popups and IME follow.</summary>
    public void ParentMoved()
    {
        OnThread();
        if (_controller != 0)
        {
            NotifyParentWindowPositionChanged(_controller);
        }
    }

    /// <summary>Sends the page a message; it arrives as the parsed object (<c>e.data</c>). False before the view is made.</summary>
    public bool Post(string json)
    {
        OnThread();
        return _webView != 0 && PostWebMessageAsJson(_webView, json) >= 0;
    }

    /// <summary>Runs a script in the page; <paramref name="done"/> gets its result as JSON. False before the view is made.</summary>
    public bool RunScript(string script, Action<int, string?> done)
    {
        OnThread();
        if (_webView == 0)
        {
            return false;
        }

        nint handler = WebViewHandler.Script(IidExecuteScriptCompleted, done);
        try
        {
            return ExecuteScript(_webView, script, handler) >= 0;
        }
        finally
        {
            WebViewHandler.Release(handler);
        }
    }

    /// <summary>A top-level navigation to <paramref name="url"/> (a browsing profile's next page); false before the view is made.</summary>
    public bool Navigate(string url)
    {
        OnThread();
        return _webView != 0 && WebViewNative.Navigate(_webView, url) >= 0;
    }

    /// <summary>The address the view is on; null before it is made.</summary>
    public string? Source
    {
        get
        {
            OnThread();
            return _webView == 0 ? null : WebViewNative.Source(_webView);
        }
    }

    /// <summary>The page's title; null before the view is made.</summary>
    public string? Title
    {
        get
        {
            OnThread();
            return _webView == 0 ? null : DocumentTitle(_webView);
        }
    }

    /// <summary>Reloads the page (the Browser window's F5).</summary>
    public void Reload()
    {
        OnThread();
        if (_webView != 0)
        {
            WebViewNative.Reload(_webView);
        }
    }

    /// <summary>Back a page (the Browser window's Alt+←).</summary>
    public void GoBack()
    {
        OnThread();
        if (_webView != 0)
        {
            WebViewNative.GoBack(_webView);
        }
    }

    /// <summary>Forward a page (the Browser window's Alt+→).</summary>
    public void GoForward()
    {
        OnThread();
        if (_webView != 0)
        {
            WebViewNative.GoForward(_webView);
        }
    }

    /// <summary>The page's load stopped (the Browser window's ✕, Esc while it loads).</summary>
    public void Stop()
    {
        OnThread();
        if (_webView != 0)
        {
            WebViewNative.Stop(_webView);
        }
    }

    /// <summary>
    /// The browser's data cleared (later on 2026-10-13, the Browser window's privacy): its history (<see cref="BrowserClear.History"/>:
    /// the browsing and download history) or everything its profile keeps (<see cref="BrowserClear.All"/>: cookies, sign-ins, autofill,
    /// cache, storage, history, site settings). <paramref name="done"/> gets the HRESULT on this thread. False when it could not start (no
    /// view yet; a runtime without <c>ICoreWebView2_13</c> or <c>ICoreWebView2Profile2</c>, which every evergreen one since 1.0.1185 has).
    /// </summary>
    public bool ClearBrowsingData(BrowserClear kind, Action<int> done)
    {
        OnThread();
        ArgumentNullException.ThrowIfNull(done);
        if (_webView == 0)
        {
            return false;
        }

        if (_profile2 == 0)
        {
            if (_webView13 == 0 && QueryInterface(_webView, IidWebView2_13, out _webView13) < 0)
            {
                return false;
            }

            if (GetProfile(_webView13, out nint profile) < 0 || profile == 0)
            {
                return false;
            }

            int asked = QueryInterface(profile, IidProfile2, out _profile2);
            WebViewNative.Release(profile);
            if (asked < 0)
            {
                return false;
            }
        }

        nint handler = WebViewHandler.Done(IidClearBrowsingDataCompleted, done);
        try
        {
            int hr = kind == BrowserClear.All
                ? WebViewNative.ClearBrowsingDataAll(_profile2, handler)
                : WebViewNative.ClearBrowsingData(_profile2, BrowsingDataHistory, handler);
            return hr >= 0;
        }
        finally
        {
            WebViewHandler.Release(handler);
        }
    }

    /// <summary>The keyboard to the page (the Browser window's address box done with: Enter, Esc).</summary>
    public void Focus()
    {
        OnThread();
        if (_controller != 0)
        {
            MoveFocus(_controller);
        }
    }

    /// <summary>Whether there is a page to go back to; false before the view is made.</summary>
    public bool CanGoBack
    {
        get
        {
            OnThread();
            return _webView != 0 && WebViewNative.CanGoBack(_webView);
        }
    }

    /// <summary>Whether there is a page to go forward to; false before the view is made.</summary>
    public bool CanGoForward
    {
        get
        {
            OnThread();
            return _webView != 0 && WebViewNative.CanGoForward(_webView);
        }
    }

    /// <summary>
    /// A DevTools protocol command on the page (<paramref name="method"/>, its parameters as a JSON object), its answer as JSON to
    /// <paramref name="done"/>; false before the view is made. The DevTools window stays off: the protocol is the app's alone.
    /// </summary>
    public bool CallDevTools(string method, string parametersJson, Action<int, string?> done)
    {
        OnThread();
        if (_webView == 0)
        {
            return false;
        }

        nint handler = WebViewHandler.Script(IidCallDevToolsProtocolMethodCompleted, done);
        try
        {
            return CallDevToolsProtocolMethod(_webView, method, parametersJson, handler) >= 0;
        }
        finally
        {
            WebViewHandler.Release(handler);
        }
    }

    /// <summary>
    /// The DevTools event <paramref name="name"/> to <paramref name="heard"/>, its parameters as JSON, for as long as the view lives (2026-12-23, the
    /// drive's page log); nothing comes until its domain is turned on. False before the view is made, or when it can't be had.
    /// </summary>
    public bool ListenDevTools(string name, Action<string> heard)
    {
        OnThread();
        if (_webView == 0)
        {
            return false;
        }

        nint handler = WebViewHandler.Event(IidDevToolsProtocolEventReceived, (_, args) =>
        {
            if (!_closed && DevToolsEventJson(args) is { } json)
            {
                heard(json);
            }
        });
        try
        {
            if (WebViewNative.ListenDevTools(_webView, name, handler, out nint receiver) < 0 || receiver == 0)
            {
                return false;
            }

            _receivers.Add(receiver);
            return true;
        }
        finally
        {
            WebViewHandler.Release(handler);
        }
    }

    /// <summary>The page printed to a PDF at <paramref name="path"/> with the default print settings; <paramref name="done"/> gets the HRESULT and whether it was written. False when it could not start.</summary>
    public bool PrintToPdf(string path, Action<int, bool> done)
    {
        OnThread();
        if (_webView == 0)
        {
            return false;
        }

        if (_webView7 == 0 && QueryInterface(_webView, IidWebView2_7, out _webView7) < 0)
        {
            return false;
        }

        nint handler = WebViewHandler.Flag(IidPrintToPdfCompleted, done);
        try
        {
            return WebViewNative.PrintToPdf(_webView7, path, handler) >= 0;
        }
        finally
        {
            WebViewHandler.Release(handler);
        }
    }

    /// <summary>
    /// Closes the view and lets every interface go; a completion still on its way finds the host closed. With
    /// <paramref name="browserExited"/>, the environment is held through <c>ICoreWebView2Environment5</c> until the browser's
    /// processes have exited and let the user data folder go (<c>BrowserProcessExited</c>, which arrives on this thread while it
    /// keeps pumping messages); then it is released and the callback runs. That is the documented way to delete a user data
    /// folder: the probe's temp one stayed locked for seconds after a plain close. Where the event cannot be had (closed already,
    /// an older runtime), the callback runs at once.
    /// </summary>
    public void Close(Action? browserExited = null)
    {
        OnThread();
        if (_closed)
        {
            browserExited?.Invoke();
            return;
        }

        _closed = true;
        nint environment5 = 0;
        if (browserExited is not null && _environment != 0 && QueryInterface(_environment, IidEnvironment5, out environment5) >= 0)
        {
            bool fired = false;
            nint handler = WebViewHandler.Event(IidBrowserProcessExited, (_, _) =>
            {
                if (!fired)
                {
                    fired = true;
                    WebViewNative.Release(environment5);
                    browserExited();
                }
            });
            try
            {
                if (AddBrowserProcessExited(environment5, handler) < 0)
                {
                    WebViewNative.Release(environment5);
                    environment5 = 0;
                }
            }
            finally
            {
                WebViewHandler.Release(handler);
            }
        }

        foreach (var download in _downloads.ToList())
        {
            download.Drop();
        }

        if (_controller != 0)
        {
            ControllerClose(_controller);
        }

        foreach (nint receiver in _receivers)
        {
            WebViewNative.Release(receiver);
        }

        _receivers.Clear();
        WebViewNative.Release(_profile2);
        WebViewNative.Release(_webView13);
        WebViewNative.Release(_webView7);
        WebViewNative.Release(_webView4);
        WebViewNative.Release(_webView3);
        WebViewNative.Release(_webView);
        WebViewNative.Release(_controller);
        WebViewNative.Release(_environment);
        _profile2 = _webView13 = _webView7 = _webView4 = _webView3 = _webView = _controller = _environment = 0;
        if (browserExited is not null && environment5 == 0)
        {
            browserExited();
        }
    }

    private void OnEnvironment(int hr, nint environment)
    {
        if (_closed)
        {
            return;
        }

        if (hr < 0 || environment == 0)
        {
            Fail(WebViewStep.Environment, hr);
            return;
        }

        AddRef(environment);
        _environment = environment;
        nint done = WebViewHandler.Completed(IidControllerCompleted, OnController);
        try
        {
            int made = CreateController(environment, _parent, done);
            if (made < 0)
            {
                Fail(WebViewStep.Controller, made);
            }
        }
        finally
        {
            WebViewHandler.Release(done);
        }
    }

    private void OnController(int hr, nint controller)
    {
        if (_closed)
        {
            return;
        }

        if (hr < 0 || controller == 0)
        {
            Fail(WebViewStep.Controller, hr);
            return;
        }

        AddRef(controller);
        _controller = controller;
        Resize();
        int step = GetCoreWebView2(controller, out _webView);
        if (step < 0)
        {
            Fail(WebViewStep.View, step);
            return;
        }

        step = GetSettings(_webView, out nint settings);
        if (step >= 0)
        {
            step = _profile.LockedDown ? LockDown(settings) : AllowBrowsing(settings);
            WebViewNative.Release(settings);
        }

        if (step < 0)
        {
            Fail(WebViewStep.Settings, step);
            return;
        }

        if (_profile.HostName is { } hostName && _siteFolder is { } siteFolder)
        {
            step = QueryInterface(_webView, IidWebView2_3, out _webView3);
            step = step < 0 ? step : SetVirtualHostNameToFolderMapping(_webView3, hostName, siteFolder, HostAccessDeny);
            if (step < 0)
            {
                Fail(WebViewStep.VirtualHost, step);
                return;
            }
        }

        step = Subscribe(_webView, IidNavigationStarting, OnNavigationStarting, AddNavigationStarting);
        step = step < 0 ? step : Subscribe(_webView, IidWebMessageReceived, OnWebMessage, AddWebMessageReceived);
        step = step < 0 ? step : Subscribe(_webView, IidNewWindowRequested, OnNewWindow, AddNewWindowRequested);
        step = step < 0 ? step : Subscribe(_webView, IidContainsFullScreenElementChanged, OnFullScreen, AddContainsFullScreenElementChanged);
        step = step < 0 ? step : Subscribe(controller, IidAcceleratorKeyPressed, OnKey, AddAcceleratorKeyPressed);
        if (step >= 0 && _profile.Browsing)
        {
            step = Subscribe(_webView, IidNavigationCompleted, OnNavigationCompleted, AddNavigationCompleted);
            step = step < 0 ? step : Subscribe(_webView, IidDocumentTitleChanged, OnTitleChanged, AddDocumentTitleChanged);
            step = step < 0 ? step : Subscribe(_webView, IidSourceChanged, OnSourceChanged, AddSourceChanged);
            step = step < 0 ? step : Subscribe(_webView, IidHistoryChanged, OnHistoryChanged, AddHistoryChanged);
            step = step < 0 ? step : Subscribe(_webView, IidNavigationStarting, OnFrameNavigationStarting, AddFrameNavigationStarting);
            step = step < 0 ? step : QueryInterface(_webView, IidWebView2_4, out _webView4);
            step = step < 0 ? step : Subscribe(_webView4, IidDownloadStarting, OnDownloadStarting, AddDownloadStarting);
        }

        if (step < 0)
        {
            Fail(WebViewStep.Subscribe, step);
            return;
        }

        DownloadFolder?.Invoke(PutDownloadFolder);
        step = WebViewNative.Navigate(_webView, _url);
        if (step < 0)
        {
            Fail(WebViewStep.Navigate, step);
            return;
        }

        Created?.Invoke();
    }

    private static int Subscribe(nint source, Guid iid, Action<nint, nint> invoke, Func<nint, nint, int> add)
    {
        nint handler = WebViewHandler.Event(iid, invoke);
        try
        {
            return add(source, handler);
        }
        finally
        {
            WebViewHandler.Release(handler);
        }
    }

    private void OnNavigationStarting(nint sender, nint args)
    {
        string? uri = NavigationUri(args);
        if (!_profile.Allows(uri))
        {
            CancelNavigation(args);
            DiagnosticLog.Info(_profile.Category, _profile.Browsing
                ? $"A navigation to {uri} was refused: the Browser window goes to web pages only."
                : $"A navigation to {uri} was refused: the video window shows its own page only.");
            if (!_closed)
            {
                Refused?.Invoke(uri ?? "");
            }
        }
        else if (!_closed && _profile.Browsing)
        {
            if (DriveGate is { } gate && !gate(uri ?? "", NavigationIsRedirected(args)))
            {
                CancelNavigation(args);
                return;
            }

            NavigationBegan?.Invoke(uri ?? "");
        }
    }

    // A frame's load in the Browser window: the drive's gate only (2026-12-10, review #5); the profile's own filter is the top-level's.
    private void OnFrameNavigationStarting(nint sender, nint args)
    {
        if (!_closed && DriveFrameGate is { } gate && !gate(NavigationUri(args) ?? ""))
        {
            CancelNavigation(args);
        }
    }

    private void OnHistoryChanged(nint sender, nint args)
    {
        if (!_closed)
        {
            HistoryChanged?.Invoke();
        }
    }

    private void OnWebMessage(nint sender, nint args)
    {
        if (!_closed && WebMessageString(args) is { } text)
        {
            Message?.Invoke(text);
        }
    }

    private void OnKey(nint sender, nint args)
    {
        if (!_closed && KeyGoingDown(args) is { } key && Key?.Invoke(key, KeyRepeats(args)) == true)
        {
            HandleKey(args);
        }
    }

    private void OnFullScreen(nint sender, nint args)
    {
        if (!_closed && _webView != 0)
        {
            FullScreen?.Invoke(ContainsFullScreenElement(_webView));
        }
    }

    /// <summary>Takes the page out of its own full screen (the window's Esc while the player fills it); nothing when it is not.</summary>
    public void LeavePageFullScreen() =>
        RunScript("if (document.fullscreenElement) { document.exitFullscreen(); }", (_, _) => { });

    private void OnNewWindow(nint sender, nint args)
    {
        string? uri = NewWindowUri(args);
        HandleNewWindow(args);
        if (_closed || string.IsNullOrEmpty(uri))
        {
            return;
        }

        if (_profile.Browsing)
        {
            // A browser's new window opens in place: one window, the check's or the user's (a window.opener flow loses its opener).
            if (_profile.Allows(uri) && _webView != 0)
            {
                WebViewNative.Navigate(_webView, uri);
            }

            return;
        }

        Popup?.Invoke(uri);
    }

    private void OnNavigationCompleted(nint sender, nint args)
    {
        if (!_closed)
        {
            NavigationDone?.Invoke(NavigationSucceeded(args), NavigationStatus(args));
        }
    }

    private void OnTitleChanged(nint sender, nint args)
    {
        if (!_closed && _webView != 0 && DocumentTitle(_webView) is { } title)
        {
            TitleChanged?.Invoke(title);
        }
    }

    private void OnSourceChanged(nint sender, nint args)
    {
        if (!_closed && _webView != 0 && WebViewNative.Source(_webView) is { } source)
        {
            SourceChanged?.Invoke(source);
        }
    }

    private void OnDownloadStarting(nint sender, nint args)
    {
        if (_closed || DownloadStarting is not { } starting)
        {
            return;
        }

        if (WebViewDownload.Of(args, d => _downloads.Remove(d)) is not { } download)
        {
            CancelDownload(args);   // one that can't be looked at goes nowhere
            DiagnosticLog.Warn(_profile.Category, "A download was canceled: the runtime gave no operation for it.");
            return;
        }

        _downloads.Add(download);
        starting(download);
    }

    private readonly List<WebViewDownload> _downloads = [];

    // The folder downloads go to, on the profile (2026-12-31): asked before the first page, so no download can start without it.
    private bool PutDownloadFolder(string folder)
    {
        if ((_webView13 == 0 && QueryInterface(_webView, IidWebView2_13, out _webView13) < 0) || GetProfile(_webView13, out nint profile) < 0 || profile == 0)
        {
            return false;
        }

        int hr = PutDefaultDownloadFolder(profile, folder);
        WebViewNative.Release(profile);
        if (hr < 0)
        {
            DiagnosticLog.Warn(_profile.Category, $"The downloads folder could not be set (0x{hr.ToString("X8", CultureInfo.InvariantCulture)}): {folder}");
        }

        return hr >= 0;
    }

    private bool Fail(WebViewStep step, int hr)
    {
        DiagnosticLog.Warn(_profile.Category, $"WebView2 failed at {step} (0x{hr.ToString("X8", CultureInfo.InvariantCulture)}){(hr == EInvalidState ? ": its user data folder is in use by a browser started with other options" : "")}.");
        Close();
        Failed?.Invoke(step, hr);
        return false;
    }

    private void OnThread()
    {
        if (Environment.CurrentManagedThreadId != _thread)
        {
            throw new InvalidOperationException("A WebView2 is used from the thread that made it only.");
        }
    }

    // ── The smoke's probe ────────────────────────────────────────────────────

    private const string ProbeEcho = "neon";
    private static readonly Lock s_probeGate = new();
    private static IntPtr s_probeClass;
    private static ushort s_probeAtom;

    [ThreadStatic]
    private static ProbeRun? t_probe;

    /// <summary>
    /// <c>video:webview2</c>: the whole chain in the published binary against a hidden window — the runtime's version read,
    /// the environment, controller and view made over a temp user data folder of its own (never the user's: one folder, one
    /// browser, so a probe beside a running app would fail or join its browser), the page written and served from the virtual
    /// host, its first message received, an echo posted and answered (web messages both ways), a script's answer read (the
    /// third handler shape), and a script's <c>location.href</c> off the host refused. No network: the page speaks before it
    /// loads YouTube's script. Then (2026-11-12, the video-files plan) the host moves to the video file page (<c>file.html</c>, a
    /// <c>file:</c> page, <c>file-core.js</c> put in at its marker): its first message as the file kind, an echo both ways, the page's
    /// protocol read, and a script's move to another <c>file:</c> address refused. No video plays: none ships. Skipped (and passed)
    /// where no WebView2 Runtime is installed, which the app says in a sentence; a missing loader fails.
    /// </summary>
    public static (bool Ok, string Detail) Probe(TimeSpan timeout)
    {
        string? version;
        int hr;
        try
        {
            version = RuntimeVersion(out hr);
        }
        catch (DllNotFoundException)
        {
            return (false, LoaderFileName + " did not load");
        }

        if (version is null)
        {
            return hr == ENoRuntime
                ? (true, "skipped: no WebView2 Runtime installed")
                : (false, $"the runtime's version was not read (0x{hr.ToString("X8", CultureInfo.InvariantCulture)})");
        }

        string root = Path.Combine(Path.GetTempPath(), "NeonSidekick-webview2-" + Guid.NewGuid().ToString("N"));
        var result = (Ok: false, Detail: "the probe's thread did not finish");
        var thread = new Thread(() => result = ProbeOnThread(root, version, timeout)) { IsBackground = true, Name = "WebView2 probe" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join(timeout + TimeSpan.FromSeconds(15));   // the run, then up to 10 s for the browser to exit
        DeleteProbeFolder(root);
        return result;
    }

    private static (bool Ok, string Detail) ProbeOnThread(string root, string version, TimeSpan timeout)
    {
        SetThreadDpiAwarenessContext(PerMonitorAwareV2);
        int ole = OleInitialize(IntPtr.Zero);
        IntPtr hwnd = IntPtr.Zero;
        string site = Path.Combine(root, VideoPage.SiteFolderName);
        var run = new ProbeRun(version, timeout, site);
        t_probe = run;
        try
        {
            IntPtr instance = GetModuleHandle(IntPtr.Zero);
            if (!EnsureProbeClass(instance, out string? failure))
            {
                return (false, failure!);
            }

            hwnd = CreateWindowExW(0, s_probeClass, IntPtr.Zero, WsOverlappedWindow, 0, 0, 320, 180, IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero);
            if (hwnd == IntPtr.Zero)
            {
                return (false, $"CreateWindowExW failed ({Marshal.GetLastPInvokeError()})");
            }

            VideoPage.Write(site);
            run.Host = new WebViewHost(hwnd);
            run.Host.Message = run.OnMessage;
            run.Host.Refused = run.OnRefused;
            run.Host.Failed = (step, hr) => run.Finish(false, $"failed at {step} (0x{hr.ToString("X8", CultureInfo.InvariantCulture)})");
            SetTimer(hwnd, 1, 100, IntPtr.Zero);
            if (run.Host.Start(Path.Combine(root, VideoPage.FolderName), site, VideoPage.Url, WebViewProfile.VideoFor(site)))
            {
                Pump(() => run.Done);
            }

            return (run.Ok, run.Detail);
        }
        catch (Exception ex)
        {
            return (false, $"{ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            if (run.Host is { } host)
            {
                // The browser lets the temp profile go only after it exits; its event comes through this thread's queue.
                run.AwaitExit();
                host.Close(run.OnBrowserExited);
                Pump(() => run.Exited);
            }

            if (hwnd != IntPtr.Zero)
            {
                DestroyWindow(hwnd);
            }

            t_probe = null;
            if (ole >= 0)
            {
                OleUninitialize();
            }
        }
    }

    /// <summary>Pumps the thread's messages until <paramref name="done"/>; the probe's 100 ms timer keeps <c>GetMessageW</c> waking.</summary>
    private static void Pump(Func<bool> done)
    {
        Msg msg;
        while (!done() && GetMessageW(&msg, IntPtr.Zero, 0, 0) > 0)
        {
            TranslateMessage(&msg);
            DispatchMessageW(&msg);
        }
    }

    private static bool EnsureProbeClass(IntPtr instance, out string? failure)
    {
        failure = null;
        lock (s_probeGate)
        {
            if (s_probeAtom != 0)
            {
                return true;
            }

            if (s_probeClass == IntPtr.Zero)
            {
                s_probeClass = Marshal.StringToHGlobalUni("NeonSidekick.WebViewProbe");
            }

            var wc = new WndClassEx
            {
                cbSize = (uint)sizeof(WndClassEx),
                lpfnWndProc = &ProbeProcedure,
                hInstance = instance,
                lpszClassName = s_probeClass,
            };
            s_probeAtom = RegisterClassExW(&wc);
            if (s_probeAtom == 0)
            {
                failure = $"RegisterClassExW failed ({Marshal.GetLastPInvokeError()})";
                return false;
            }

            return true;
        }
    }

    [UnmanagedCallersOnly]
    private static IntPtr ProbeProcedure(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (message == WmTimer)
            {
                t_probe?.Tick();
                return IntPtr.Zero;
            }
        }
        catch (Exception ex)
        {
            DiagnosticLog.Error("Video", "The WebView2 probe's window failed.", ex);
        }

        return DefWindowProcW(hwnd, message, wParam, lParam);
    }

    private static void DeleteProbeFolder(string root)
    {
        // The browser's processes let the folder go a moment after the view closes.
        for (int attempt = 0; attempt < 20 && Directory.Exists(root); attempt++)
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException) when (attempt < 19)
            {
                Thread.Sleep(250);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                DiagnosticLog.Info("Video", $"The WebView2 probe's temp folder {root} was not removed: {ex.Message}");
                return;
            }
        }
    }

    /// <summary>The probe's steps, run on its thread as the page answers.</summary>
    private sealed class ProbeRun(string version, TimeSpan timeout, string site)
    {
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private Stopwatch? _exitClock;
        private long _pageAt = -1;
        private bool _echoed;
        private bool _scripted;

        // The file page's run (2026-11-12): moved to once the YouTube page passed, its own first message, echo and script.
        private bool _toFile;
        private bool _onFile;
        private long _filePageAt = -1;
        private long _fileStartedAt;
        private bool _fileEchoed;
        private bool _fileScripted;

        public WebViewHost? Host { get; set; }

        public bool Done { get; private set; }

        public bool Ok { get; private set; }

        public string Detail { get; private set; } = "no answer";

        public void OnMessage(string text)
        {
            using var doc = JsonDocument.Parse(text);
            string? ev = doc.RootElement.TryGetProperty("ev", out var e) ? e.GetString() : null;
            if (_onFile)
            {
                OnFileMessage(doc.RootElement, ev, text);
                return;
            }

            if (ev == "page" && _pageAt < 0)
            {
                _pageAt = _clock.ElapsedMilliseconds;
                Host!.Post("{\"cmd\":\"echo\",\"value\":\"" + ProbeEcho + "\"}");
            }
            else if (ev == "echo" && !_echoed)
            {
                _echoed = doc.RootElement.TryGetProperty("value", out var v) && v.GetString() == ProbeEcho;
                if (!_echoed)
                {
                    Finish(false, "the echo came back wrong: " + text);
                    return;
                }

                Host!.RunScript("location.host", (hr, json) =>
                {
                    if (hr < 0 || json != "\"" + VideoPage.HostName + "\"")
                    {
                        Finish(false, $"the script answered {json} (0x{hr.ToString("X8", CultureInfo.InvariantCulture)})");
                        return;
                    }

                    _scripted = true;
                    Host!.RunScript("location.href = 'https://example.com/'; 'sent'", (_, _) => { });
                });
            }
        }

        public void OnRefused(string uri)
        {
            if (!_onFile && _scripted && uri.StartsWith("https://example.com", StringComparison.Ordinal))
            {
                // Noted here, navigated from Tick (2026-11-13, the review's fix): a navigation from inside the refusal's own callback re-enters WebView2.
                _toFile = true;
            }
            else if (_fileScripted && uri.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
            {
                Finish(true, $"runtime {version}; the page on {VideoPage.HostName} in {_pageAt.ToString(CultureInfo.InvariantCulture)} ms; web messages both ways, a script's answer, a navigation off the host refused; "
                    + $"the file page in {(_filePageAt - _fileStartedAt).ToString(CultureInfo.InvariantCulture)} ms, its echo, a move to another file refused");
            }
        }

        // The file page: its first message names the file kind, its echo comes back, its protocol is file:, and its move to another file is refused.
        private void OnFileMessage(JsonElement root, string? ev, string text)
        {
            if (ev == "page" && _filePageAt < 0)
            {
                if (!root.TryGetProperty("kind", out var kind) || kind.GetString() != VideoMessages.FileKind)
                {
                    Finish(false, "the file page's first message named no file kind: " + text);
                    return;
                }

                _filePageAt = _clock.ElapsedMilliseconds;
                Host!.Post("{\"cmd\":\"echo\",\"value\":\"" + ProbeEcho + "\"}");
            }
            else if (ev == "echo" && !_fileEchoed)
            {
                _fileEchoed = root.TryGetProperty("value", out var v) && v.GetString() == ProbeEcho;
                if (!_fileEchoed)
                {
                    Finish(false, "the file page's echo came back wrong: " + text);
                    return;
                }

                Host!.RunScript("location.protocol", (hr, json) =>
                {
                    if (hr < 0 || json != "\"file:\"")
                    {
                        Finish(false, $"the file page's script answered {json} (0x{hr.ToString("X8", CultureInfo.InvariantCulture)})");
                        return;
                    }

                    _fileScripted = true;
                    string other = VideoPage.FileSrc(Path.Combine(site, "other.html"));
                    Host!.RunScript("location.href = '" + other + "'; 'sent'", (_, _) => { });
                });
            }
        }

        /// <summary>The browser has exited, or the wait for it gave up.</summary>
        public bool Exited { get; private set; }

        public void AwaitExit() => _exitClock = Stopwatch.StartNew();

        public void OnBrowserExited() => Exited = true;

        public void Tick()
        {
            if (_toFile && !_onFile && !Done)
            {
                _onFile = true;
                _fileStartedAt = _clock.ElapsedMilliseconds;
                Host!.Navigate(VideoPage.FileUrl(site));
            }

            if (!Done && _clock.Elapsed > timeout)
            {
                Finish(false, _pageAt < 0 ? $"the page did not speak within {timeout.TotalSeconds.ToString(CultureInfo.InvariantCulture)} s"
                    : !_echoed ? "the echo did not come back"
                    : !_onFile ? "the navigation off the host was not refused"
                    : _filePageAt < 0 ? "the file page did not speak"
                    : !_fileEchoed ? "the file page's echo did not come back"
                    : "the file page's move to another file was not refused");
            }

            if (_exitClock is { Elapsed.TotalSeconds: > 10 } && !Exited)
            {
                DiagnosticLog.Info("Video", "The WebView2 probe's browser did not exit within 10 s of its close.");
                Exited = true;
            }
        }

        /// <summary>Records the outcome; the pump stops at its next message (the timer's within 100 ms), no quit message posted.</summary>
        public void Finish(bool ok, string detail)
        {
            if (Done)
            {
                return;
            }

            Ok = ok;
            Detail = detail;
            Done = true;
        }
    }
}

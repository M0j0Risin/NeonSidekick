using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using NeonSidekick.Diagnostics;
using NeonSidekick.Llm;
using NeonSidekick.Plans;
using NeonSidekick.Settings;
using NeonSidekick.UI;
using NeonSidekick.WebUi;

namespace NeonSidekick.App;

// ── The Web UI (2026-10-14, the user's ask) ─────────────────────────────────
// A browser front end the app hosts for the loaded profile: the chat as it happens, a draft line of its own, the panes that ask
// answered there or here (the first answer wins), and the shopping list. The server (WebUi/WebUiHost) only turns HTTP into calls on
// the session (WebUi/WebUiSession), which outlives its restarts; this part feeds the session and takes from it on the screen's own
// tasks — a message from the page is sent from the idle line, a notice printed there or by the turn's act drain, never from a
// Kestrel thread.

internal sealed partial class ChatScreen
{
    private const string WebUiCategory = "WebUi";

    /// <summary>The app's side of the Web UI: the feed, the asks, the page's messages and notices waiting.</summary>
    private readonly WebUiSession _webUi;

    /// <summary>Starts, stops and restarts the server as the settings say.</summary>
    private readonly WebUiController _webUiController;

    /// <summary>The token as the profile stores it (encrypted) and as the server compares it; read again only when the stored value changes.</summary>
    private string? _webUiTokenStored;
    private string _webUiTokenPlain = "";

    /// <summary>The state last handed to the controller: the idle line's backstop asks again only when the settings say otherwise.</summary>
    private WebUiWanted? _webUiAsked;

    /// <summary>
    /// The pane's one-time link for a public HTTPS address (2026-11-02, review P12-5), kept while it's unused and within its minute, so a pass
    /// after a button shows the same code the phone may be scanning; minting on every pass would push it out past the eight held.
    /// </summary>
    private string? _webUiPaneOnce;

    /// <summary>
    /// The HTTPS entry's link for <see cref="WebUiController.Links"/>: null (the token's) unless <see cref="WebUiText.OnceOnly"/>, else a one-time
    /// link, the pane's kept one unless <paramref name="fresh"/> (a copy mints its own). 2026-11-02, review P12-5.
    /// </summary>
    private string? WebUiHttpsLink(WebUiHttps? https, WebUiAudience audience, bool fresh)
    {
        if (https is null || !WebUiText.OnceOnly(https, audience))
        {
            return null;
        }

        if (fresh)
        {
            return _webUiController.OneTimeLinkAt(https.Address);
        }

        if (_webUiPaneOnce is not { } held || !held.StartsWith(https.Address.TrimEnd('/') + "/", StringComparison.Ordinal) || !_webUiController.OneTimeLinkGood(held))
        {
            _webUiPaneOnce = _webUiController.OneTimeLinkAt(https.Address);
        }

        return _webUiPaneOnce;
    }

    /// <summary>
    /// <see cref="WebUiController.Links"/> with <see cref="WebUiHttpsLink"/>'s entry; when a one-time link is due and none could be minted, the
    /// HTTPS entry is left out, never the token's link in its place (2026-11-02, review P12-5).
    /// </summary>
    private IReadOnlyList<WebUiLink> WebUiLinksNow(WebUiHttps? https, WebUiAudience audience, bool fresh)
    {
        string? once = WebUiHttpsLink(https, audience, fresh);
        var links = _webUiController.Links(WebUiTokenNow(mint: false), https, once);
        return once is null && WebUiText.OnceOnly(https, audience) ? [.. links.Where(l => l.Kind != WebUiLinkKind.Https)] : links;
    }

    /// <summary>The line sent last came from the page (2026-10-14): withdrawn, it goes back to the page's draft, never the PC's row.</summary>
    private bool _sentFromWeb;

    /// <summary>
    /// Tailscale Serve's rules for a port (2026-10-31): the detector in the app on Windows, a fake in tests, null elsewhere. The detector keeps
    /// the answer and writes the log (2026-11-01, the review's P2-9: the screen's own cache is gone).
    /// </summary>
    private readonly Func<int, CancellationToken, Task<TailscaleServeResult?>>? _tailscaleServe;

    /// <summary>
    /// The HTTPS address <c>/webui</c> offers first (2026-10-31, the user's ask) and the hint line beside it (2026-11-01, the review's P5-7), only
    /// while serving (P1-5: a typed address too): <i>WebUI › HTTPS address</i> <c>off</c> none; a typed address as typed, never checked (the
    /// setting is the PC's, and its row says to type only one that reaches this computer); <c>auto</c>, Tailscale Serve's rule for the port asked
    /// through <see cref="_tailscaleServe"/>, with a hint for a rule elsewhere, a failed ask, or a saved value that is no word and no address (P4-3).
    /// No adapter up (Tailscale not in use): no hint. A cancel of <paramref name="cancellationToken"/> throws. With <paramref name="setup"/>
    /// (2026-12-23, the pane's passes alone, never <c>/webui copy</c> or a drive's refresh) a detect that found nothing also says how far
    /// Tailscale is (<see cref="_tailscaleSetup"/>), for the Set up HTTPS tab.
    /// </summary>
    private async Task<WebUiHttpsState> WebUiHttpsAsync(AppSettingsData effective, CancellationToken cancellationToken, bool setup = false)
    {
        string? saved = effective.WebUiHttpsAddress;
        if (WebUiHttpsSetting.IsOff(saved) || !_webUiController.Serving)
        {
            return WebUiHttpsState.None;
        }

        if (WebUiHttpsSetting.Address(saved) is { } typed)
        {
            return new WebUiHttpsState(new WebUiHttps(typed, Detected: false, Public: false), null);
        }

        string? broken = WebUiHttpsSetting.IsAuto(saved) ? null : WebUiText.HttpsSettingBrokenHint;
        int port = _webUiController.Port;
        var found = _tailscaleServe is { } ask ? await ask(port, cancellationToken).ConfigureAwait(false) : null;
        if (found?.Address is { } address)
        {
            return new WebUiHttpsState(new WebUiHttps(address, Detected: true, found.Public), broken);
        }

        string? hint = found is null ? null
            : found.Failure is { } failure ? WebUiText.ServeAskFailedHint(failure)
            : found.SubPath is { } path ? WebUiText.ServeSubPathHint(path, port, found.FreeServePort)
            : found.InUse ? WebUiText.ServeNoRuleHint(port, found.FreeServePort)
            : null;
        var state = new WebUiHttpsState(null, broken is null ? hint : hint is null ? broken : broken + "\n" + hint);
        return !setup ? state : state with
        {
            Setup = _tailscaleSetup is { } look ? await look(found, cancellationToken).ConfigureAwait(false) : TailscaleSetup.Unknown,
            ServePort = found is null or { Failure: not null } ? TailscaleServe.SuggestedServePorts[0] : found.FreeServePort,   // no rules read: 443, the short command
        };
    }

    /// <summary>How far Tailscale is, from the rules' answer (2026-12-23, <see cref="TailscaleSetupCheck"/>): the app's on Windows, a fake in tests, null elsewhere.</summary>
    private readonly Func<TailscaleServeResult?, CancellationToken, Task<TailscaleSetup>>? _tailscaleSetup;

    /// <summary>
    /// A double-click on the Set up HTTPS tab's line with Tailscale's download page opens that page and nothing else (2026-12-23): never through
    /// <see cref="OpenLinkLine"/>, whose link carries the sign-in token.
    /// </summary>
    private void OpenTailscaleDownload(string line, INoticeSink sink)
    {
        if (!line.Contains(WebUiText.TailscaleDownloadUrl, StringComparison.Ordinal))
        {
            return;
        }

        string answer = OpenInDefaultBrowser(new Uri(WebUiText.TailscaleDownloadUrl));
        if (answer.StartsWith(ErrorLead, StringComparison.Ordinal))
        {
            sink.Error(answer[ErrorLead.Length..]);
        }
    }

    /// <summary>Builds the session and the controller, and wires the feed (from the constructor, before the first draw).</summary>
    private (WebUiSession Session, WebUiController Controller) CreateWebUi(Func<IWebUiBackend, IWebUiHost>? webUiHost)
    {
        var session = new WebUiSession(WebStateNow, WebStop, () => _shopping, HomeShoppingChanged, _time)
        {
            Nudge = WebNudge,
            CommandSettings = WebCommandSettingsNow,
            HeldForPc = HeldWebLines,
            QueuedAtPc = QueuedWebLoad,
            JoinsPcQueue = PageLineJoinsQueue,
            // What the page did, on the hint row for a moment (2026-10-15): handed over on a pool thread, never a request's.
            FlashOnPc = text => _pane.Flash(text),
            // The page's status row (2026-10-15): the PC's spinner and usage, read without waiting on the pane's lock.
            StatusNow = WebStatusNow,
            UsageNow = () => WebUsageView.Of(_session.Usage, _session.ContextLength, PlanLimitRows()),
            // The Home tab (2026-10-15): its side, and its lease's end checked on the session's 1-second tick.
            Home = new HomeSide(this),
            // The Video tab's player (2026-10-16), and its chores on the same tick: a hold's expiry, a video stopped once the tab is off.
            Video = _webVideo,
            Tick = () => { HomeWebTick(); WebVideoTick(); WebVoiceTick(); WebFavoritesTick(); },
            // The Chat tab's voice (2026-11-13, the webui-voice plan): ChatScreen.WebVoice.cs.
            Voice = this,
            VoiceSnapshot = WebVoiceSnapshot,
            // The pages wear the profile's theme (2026-10-15), per request.
            ProfileTheme = () => _effective().WebUiProfileTheme,
            // Each tab only while its controls are on (later on 2026-10-15), per request.
            TabsNow = WebTabsNow,
            // The PC's picture strip in the page's drawer (later on 2026-10-15).
            StripKey = WebStripKey,
            StripView = WebStripNow,
            StripHolds = _pictureStrip.Holds,
            StripSelect = WebStripSelect,
            // The picture the PC's own hand moved to (later on 2026-10-15): the page's open view follows it.
            PointNow = PcPointNow,
            // The overlay's 🗑️ (later on 2026-10-15): the screen's own path for the id, File › Delete to Recycle bin read now.
            PictureDelete = WebDeletePicture,
            // The page's picture favorites (2026-11-29, phase 7): ChatScreen.WebFavorites.cs.
            FavoriteToggle = WebToggleFavorite,
            FavoriteCategorySet = WebSetFavoriteCategory,
            FavoritesNow = WebFavoritesView,
            FavoritePictureOf = WebFavoritePicture,
            FavoritesAttachNow = WebAttachFavorites,
            FavoritesClearNow = WebClearFavorites,
            FavoriteMarksNow = WebFavoriteMarksNow,
            // The page's saved prompts, a tab of its 🗂️ sheet (later on 2026-10-15): the loaded profile's, read at each opening; with their ids since 2026-10-16.
            PromptsNow = () => SavedPromptsNow().List(),
            // The sheet's ⇪ and 🗑️, its 💾 and 🕘 tabs, and ↑/↓ on the page (2026-10-16): ChatScreen.WebLists.cs.
            PromptSave = WebSavePrompt,
            PromptDelete = WebDeletePrompt,
            MemoriesNow = WebMemoriesNow,
            MemorySave = WebSaveMemory,
            MemoryDelete = WebDeleteMemory,
            MemoryEdit = WebEditMemory,
            MemoryToggle = WebToggleMemory,
            HistoryNow = WebHistoryNow,
            HistoryClear = WebClearHistory,
            // The status row's 🧠 (2026-10-17): the reflection canceled from the page, as Ctrl+L does.
            LearnCancel = WebCancelLearn,
            // /loop end and /loop kill from the page (2026-12-18), done on the request's thread, never queued.
            LoopWordNow = WebLoopWord,
            // The status row's ⏭️ (2026-11-12): ESC's step in a botchat, pressed through the watcher.
            BotSkip = WebSkip,
            // Its 👥 (2026-11-14): the last botchat carried on, as Ctrl+Alt+B does, its line run as a chord.
            BotResume = WebResumeBot,
            // The header's model and reasoning level (2026-12-27): their pickers, as the typed commands open them, run as a chord.
            PickerOpen = WebOpenPicker,
            // The queue held after a cancel (2026-10-17): the page's lines from before it wait for the hold to lift, its Resume lifts it.
            CancelHoldNow = () => _queue.Held,
            QueueResume = WebResumeQueue,
            // The Queue panel (⏳ in the draft's bar since 2026-12-27; a sheet's tab until then) (2026-11-16, #42): ChatScreen.WebQueue.cs, on Kestrel threads, never printing.
            QueueNow = WebQueueNow,
            QueueRemove = WebRemoveQueued,
            QueueSend = WebSendQueued,
            QueueModeSet = WebSetQueueMode,
            QueueCancelSet = WebSetQueueCancelMode,
            // Its Sessions tab (2026-11-16, #40): ChatScreen.WebSessions.cs, the same rules.
            SessionsNow = WebSessionsNow,
            SessionResume = WebResumeSession,
            // Its Files tab (2026-11-16, #41): ChatScreen.WebFiles.cs.
            FilesNow = WebFilesNow,
            MadeFileOf = WebMadeFileOf,
            // The Video tab's saved list (later on 2026-10-16): ChatScreen.WebSaved.cs; none without a web player.
            SavedVideosNow = () => _webVideo is null ? null : WebSavedNow(),
            SavedPlay = WebPlaySaved,
            SavedRemove = WebRemoveSaved,
            SavedClear = WebClearSaved,
            SavedMove = WebMoveSaved,
            SavedSave = WebSaveCurrent,
            SavedSaveList = WebSaveCurrentList,
            // A bot check card's picture of the Browser window and its input (2026-10-17): ChatScreen.BotCheckWeb.cs.
            BotCheckFrame = WebBotCheckFrameAsync,
            BotCheckInput = WebBotCheckInputAsync,
            // A line the page sent joins the message history as the page sends it, as Enter does a typed one (the history's lock allows it).
            Accepted = text => _input.Remember(text),
        };
        session.Events.PageJoined = OnVoicePageJoined;
        session.Events.PageLeft = OnVoicePageLeft;
        return (session, new WebUiController(webUiHost, session));
    }

    /// <summary>The transcript recorded for the pages from the start: the renderer's lines and the sent lines.</summary>
    private void WireWebUiFeed()
    {
        _transcript.Feed = _webUi.Feed;
        // The page folds a tool run as the pane does (2026-10-15): Tool collapse count, read as each run opens.
        _webUi.Feed.ToolKeep = () => _effective().ToolCollapseCount;
        _transcript.WebPicture = WebPictureOf;
        // The PC's spinner on the page's status row (2026-10-15): every start, rename and end, sent at once (throttled).
        _pane.BusyChanged += _webUi.StatusNudge;
        _webUi.PictureSource = WebPictureSourceOf;
        _webUi.Feed.PictureReleased += ForgetWebPicture;
        // The strip's every change to the page's drawer (later on 2026-10-15), throttled and deduped by the session.
        _pictureStrip.Changed += _webUi.StripNudge;
        _pane.Committed = text => _webUi.Feed.Add(FeedKind.User, text);
    }

    /// <summary>
    /// A pane opening (later on 2026-10-14): one a command from the page opened with no ask on the page leaves the page waiting on the PC — the
    /// safety net <see cref="WaitingAtPc"/> names it on the page; the log says so, and the tests fail on it (<see cref="WebPaneWithoutAskForTests"/>).
    /// </summary>
    /// <remarks>
    /// Also while a turn the page started runs (2026-10-17, the user's question: a turn's panes run on the watcher, which reads as the PC's, so
    /// the camera's PC-only shutter went unseen): a page line sent (<see cref="_sentFromWeb"/>) or a page command dispatching
    /// (<see cref="_webDispatching"/>). A pane the user opens at the PC under such a turn trips it too (a Debug line; only tests listen). Its blind
    /// spot, kept: "no ask open" is any ask, so a PC-only pane opened while an unrelated ask waits on the page goes unrecorded.
    /// </remarks>
    /// <remarks><c>/webui</c>'s pane coming back (2026-12-18) is the user's own, opened before the page's line: never recorded.</remarks>
    private void PaneOpening(string title)
    {
        if (_webUiPaneReturned)
        {
            return;
        }

        bool fromWeb = FromWebNow || (_turnRunning && (_sentFromWeb || _webDispatching));
        if (fromWeb && _webUi.Asks.OpenAsks().Count == 0)
        {
            DiagnosticLog.Debug(WebUiCategory, "Web UI: a command from the page opened \"" + title + "\" at the PC with nothing on the page.");
            WebPaneWithoutAskForTests?.Invoke(title);
        }
    }

    /// <summary>For the tests: told a pane's title when a command from the page opens one with no ask on the page.</summary>
    internal Action<string>? WebPaneWithoutAskForTests { get; set; }

    // ── The page's pictures (later on 2026-10-14) ───────────────────────────

    /// <summary>A registered picture as the feed's entry carries it: its addresses, its name and size, and whether its file is over the server's decode.</summary>
    private WebPicture? WebPictureOf(int id)
    {
        PictureSource? source;
        lock (_pictures)
        {
            source = id >= 0 && id < _pictures.Count ? _pictures[id] : null;
        }

        if (source is null)
        {
            return null;
        }

        // An <img> cannot read a status code, so a file over the thumbnail's decode is marked when the entry is made.
        bool tooLarge = source.Bytes is null && source.FullPath is { } path && FileLength(path) > PictureServer.MaxDecodeBytes;
        // Its file's key and whether the page may delete it (later on 2026-10-15): a picture with bytes only has neither.
        string? key = source.FullPath is { } full ? WebPictureKey.Of(full) : null;
        return _webUi.Describe(id, source.Name, source.Width, source.Height, tooLarge, key, deletable: source.FullPath is not null && !source.WebOnly, markable: Markable(source.FullPath, source.WebOnly));
    }

    private static long FileLength(string path)
    {
        try
        {
            return new FileInfo(path).Length;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    /// <summary>A registered picture for the page's server (a Kestrel thread; the session asks only for an id the feed holds).</summary>
    private WebPictureSource? WebPictureSourceOf(int id)
    {
        lock (_pictures)
        {
            return id >= 0 && id < _pictures.Count && !_webDeleted.Contains(id) && _pictures[id] is var source
                ? new WebPictureSource(source.Name, source.FullPath, source.Bytes, source.MediaType)
                : null;
        }
    }

    /// <summary>
    /// The page's transcript let go of picture <paramref name="id"/> (a trim, a new conversation, a rewind): a picture only the page had keeps no
    /// bytes after it, so the registered list stays small however many rewinds replay a picture-heavy session. One the PC drew keeps them.
    /// </summary>
    private void ForgetWebPicture(int id)
    {
        lock (_pictures)
        {
            if (id >= 0 && id < _pictures.Count && _pictures[id] is { WebOnly: true, Bytes: not null } source)
            {
                _pictures[id] = source with { Bytes = null };
            }
        }
    }

    // ── The page's picture strip (later on 2026-10-15) ──────────────────────

    /// <summary>Each strip picture's addresses, built once: an id's describe never changes, so a highlight move re-sends with no file read.</summary>
    private readonly ConcurrentDictionary<int, WebPicture> _stripWebPictures = new();

    private int _webStripPick = -1;
    private int _webStripPicking;

    /// <summary>The strip's key: the setting, its version and whether it holds any, read with no file access (the session's tick reads it each second).</summary>
    private string WebStripKey() =>
        (_effective().ComfyPictureStrip ? "on" : "off") + "|" + _pictureStrip.Version.ToString(CultureInfo.InvariantCulture) + "|" + (_pictureStrip.Count > 0 ? "some" : "none");

    /// <summary>
    /// The strip as the page's drawer shows it (any thread): its pictures newest first and the PC's highlight, or null while <i>ComfyUI › Picture strip</i>
    /// is off or it holds none. The PC's × is the PC's own: the page's drawer follows the setting alone.
    /// </summary>
    private WebStrip? WebStripNow()
    {
        var (ids, selected) = _pictureStrip.Snapshot();
        if (ids.Count == 0)
        {
            _stripWebPictures.Clear();
            return null;
        }

        if (!_effective().ComfyPictureStrip)
        {
            return null;
        }

        var pictures = new List<WebPicture>(ids.Count);
        foreach (int id in ids)
        {
            if (_stripWebPictures.TryGetValue(id, out var known))
            {
                pictures.Add(known);
            }
            else if (WebPictureOf(id) is { } made)
            {
                _stripWebPictures[id] = made;
                pictures.Add(made);
            }
        }

        if (_stripWebPictures.Count > ids.Count * 2)
        {
            var held = ids.ToHashSet();
            foreach (int gone in _stripWebPictures.Keys.Where(k => !held.Contains(k)).ToList())
            {
                _stripWebPictures.TryRemove(gone, out _);
            }
        }

        return pictures.Count == 0 ? null : new WebStrip(pictures, selected);
    }

    /// <summary>
    /// A strip picture picked on the page (a Kestrel thread): checked here, then handed to a pool thread, the latest pick winning, so a request never
    /// waits on the pane or a viewer. False while <i>ComfyUI › Picture strip</i> is off or the strip no longer holds it.
    /// </summary>
    private bool WebStripSelect(int id)
    {
        if (!_effective().ComfyPictureStrip || !_pictureStrip.Holds(id))
        {
            return false;
        }

        Volatile.Write(ref _webStripPick, id);
        if (Interlocked.Exchange(ref _webStripPicking, 1) == 0)
        {
            ThreadPool.QueueUserWorkItem(_ => DrainWebStripPicks());
        }

        return true;
    }

    private void DrainWebStripPicks()
    {
        while (true)
        {
            int id = Interlocked.Exchange(ref _webStripPick, -1);
            if (id >= 0)
            {
                try
                {
                    SelectStripFromWeb(id);
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    DiagnosticLog.Warn(WebUiCategory, WebUiText.StripPickFailedLogLine(e.Message));
                }
            }

            Volatile.Write(ref _webStripPicking, 0);
            if (Volatile.Read(ref _webStripPick) < 0 || Interlocked.Exchange(ref _webStripPicking, 1) != 0)
            {
                return;
            }
        }
    }

    /// <summary>
    /// The page's pick on the PC (a pool thread): the tile highlighted as a click on the strip highlights it, and an open viewer and thumbnail
    /// browser moved to it — always, unlike the PC's own click, which moves nothing on the tile already highlighted: a viewer opened since follows too.
    /// </summary>
    private void SelectStripFromWeb(int id)
    {
        if (_pictureStrip.Highlight(entry => entry == id))
        {
            _pane.RedrawStrip();
        }

        FollowInViewer();
    }

    // ── The page's 🗑️ (later on 2026-10-15, the user's ask) ──────────────────
    // A picture deleted from the page's full view, as the PC's viewer deletes one: the id's own registered file (never a path from the page), to
    // the Recycle bin under File › Delete to Recycle bin, else directly. The deleted file's every id stops being served (the server checks a file
    // before its cache, but a picture registered with its bytes too would still draw), the strip drops it, the PC's hint row flashes, and an
    // audit line names the picture alone. The viewer and the thumbnail browser see it leave through their watchers, which make no point.

    /// <summary>How long a page's delete waits for the PC: the bin's call is quick, its cap is not.</summary>
    internal static TimeSpan WebDeleteWait { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>The ids whose file the page deleted (under <c>_pictures</c>' lock): no longer served.</summary>
    private readonly HashSet<int> _webDeleted = [];

    private WebReply WebDeletePicture(int id, IPAddress? remote)
    {
        string? path;
        string name;
        lock (_pictures)
        {
            if (id < 0 || id >= _pictures.Count || _webDeleted.Contains(id))
            {
                return new WebReply(WebOutcome.NotFound, WebUiText.PictureNotHere);
            }

            var source = _pictures[id];
            path = source.WebOnly ? null : source.FullPath;
            name = source.Name;
        }

        if (path is null)
        {
            return new WebReply(WebOutcome.NotFound, WebUiText.PictureHasNoFile);
        }

        if (!File.Exists(path))
        {
            return new WebReply(WebOutcome.NotFound, WebUiText.PictureNotHere);
        }

        switch (FavoritesSnapshotNow().Guard(path))
        {
            case Favorites.FavoriteGuard.Favorite:
                return new WebReply(WebOutcome.Refused, WebUiText.PictureIsFavorite);   // 2026-11-29: a favorite is unmarked first
            case Favorites.FavoriteGuard.Unsure:
                return new WebReply(WebOutcome.Refused, WebUiText.FavoritesUnreadable);   // review #32: it might be one
        }

        var bin = _effective().FileDeletesToRecycleBin ? _recycleBin : null;
        var work = Task.Run(() => Files.FileDeletes.Remove(path, isDirectory: false, isLink: false, bin));

        // The aftermath rides the delete, not the request (2026-10-19, the review): a delete slower than the wait (the bin's cap is 30 s) still
        // leaves its audit line, its flash and the strip, and one that fails after the page stopped waiting says so in the log.
        int abandoned = 0;
        var settled = work.ContinueWith(
            t =>
            {
                if (t.IsCompletedSuccessfully)
                {
                    DeletedFromWeb(path, name, t.Result, remote);
                }
                else if (Volatile.Read(ref abandoned) == 1)
                {
                    DiagnosticLog.Warn(WebUiCategory, WebUiText.PictureDeleteFailedLogLine(name, Inner(t.Exception).Message, remote));
                }
            },
            CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        if (!settled.Wait(WebDeleteWait))
        {
            Volatile.Write(ref abandoned, 1);
            if (work.IsFaulted && !settled.IsCompleted)
            {
                // Faulted in the gap: the continuation may have read the flag before it was set; say it here (at worst twice).
                DiagnosticLog.Warn(WebUiCategory, WebUiText.PictureDeleteFailedLogLine(name, Inner(work.Exception).Message, remote));
            }

            return new WebReply(WebOutcome.Refused, WebUiText.StillDeleting(name));
        }

        // Any failure is a refusal with its sentence (the review: an ArgumentException or NotSupportedException was a 500).
        return work.IsCompletedSuccessfully
            ? new WebReply(WebOutcome.Ok, WebUiText.PictureDeleted(name, work.Result))
            : new WebReply(WebOutcome.Refused, WebUiText.PictureDeleteFailed(name, Inner(work.Exception).Message));

        static Exception Inner(AggregateException? e) => e?.InnerException ?? (Exception?)e ?? new OperationCanceledException();
    }

    /// <summary>A page's delete done (any thread, whether or not the request still waits): the strip, the PC's flash and the audit line.</summary>
    private void DeletedFromWeb(string path, string name, Files.DeleteWay way, IPAddress? remote)
    {
        ForgetDeletedFile(path);
        _webUi.FlashPc(WebUiText.PictureDeletedFlash(name, way));
        DiagnosticLog.Info(WebUiCategory, WebUiText.PictureDeletedLogLine(name, way, remote));
    }

    /// <summary>
    /// Every id registered for <paramref name="path"/> no longer served, and the strip without them. Called on a request's thread: the strip is
    /// redrawn on the pool (2026-10-19, the review: the redraw takes the pane's lock and writes to the console, and a stalled console — a mouse
    /// selection in the terminal — must not hold a phone's request, as <see cref="WebUiSession.FlashPc"/> has it).
    /// </summary>
    private void ForgetDeletedFile(string path)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var ids = new HashSet<int>();
        lock (_pictures)
        {
            for (int i = 0; i < _pictures.Count; i++)
            {
                if (_pictures[i].FullPath is { } full && string.Equals(full, path, comparison))
                {
                    ids.Add(i);
                    _webDeleted.Add(i);
                }
            }
        }

        foreach (int id in ids)
        {
            _stripWebPictures.TryRemove(id, out _);
        }

        if (_pictureStrip.Remove(ids.Contains))
        {
            _ = Task.Run(_pane.RedrawStrip);
        }
    }

    // ── The PC's point (later on 2026-10-15, the user's ask) ──────────────────
    // The page's selection follows the PC's as the PC's follows the page's: a picture the PC's own hand moves to (a click or an arrow on the strip,
    // the viewer's keys, a pick in the thumbnail browser, the viewer opened on a picture) is a point; the page's open full view follows it by the
    // file's key. The page's own pick (SelectStripFromWeb) is no point, so the page never chases its own echo. The sequence lives as long as the
    // screen, never reset: a page holding a higher one would otherwise ignore every point until the counter passed it.

    private readonly object _pcPointGate = new();
    private WebPoint? _pcPoint;
    private long _pcPointSeq;

    /// <summary>The PC pointed at <paramref name="fullPath"/> (any thread): the point recorded and the pages nudged. Null points at nothing.</summary>
    private void PointAt(string? fullPath)
    {
        if (fullPath is null)
        {
            return;
        }

        string key;
        try
        {
            key = WebPictureKey.Of(fullPath);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return;
        }

        lock (_pcPointGate)
        {
            _pcPoint = new WebPoint(key, ++_pcPointSeq);
        }

        _webUi.PointNudge();
    }

    /// <summary>The strip picture <paramref name="id"/>'s file, pointed at; nothing for an id with none.</summary>
    private void PointAtPicture(int id)
    {
        string? path;
        lock (_pictures)
        {
            path = id >= 0 && id < _pictures.Count ? _pictures[id].FullPath : null;
        }

        PointAt(path);
    }

    private WebPoint? PcPointNow()
    {
        lock (_pcPointGate)
        {
            return _pcPoint;
        }
    }

    /// <summary>For the tests: the PC's last point.</summary>
    internal WebPoint? PcPointForTests => PcPointNow();

    /// <summary>For the tests: the bytes picture <paramref name="id"/> keeps, or null.</summary>
    internal byte[]? PictureBytesForTests(int id)
    {
        lock (_pictures)
        {
            return id >= 0 && id < _pictures.Count ? _pictures[id].Bytes : null;
        }
    }

    /// <summary>A message or a notice waits: the idle read ends, and a turn's (or a botchat's) wait wakes to drain the notices.</summary>
    private void WebNudge()
    {
        SignalAlert();
        Volatile.Read(ref _actSignal).TrySetResult();
    }

    // ── The server's life ─────────────────────────────────────────────────

    /// <summary>
    /// The server as the settings say, now (the screen's start, a settings change, a profile switch, <c>/webui</c>) or at the idle line's
    /// backstop: started, stopped, restarted or left. A token is minted here, on the screen's task, when the profile has none it can
    /// read. The start itself runs behind the line (it is not awaited), its notices queued for the line.
    /// </summary>
    /// <param name="retry">A failed start is tried again (2026-12-19, <c>/webui</c>'s own forms: the port may have been freed since), never by the backstop.</param>
    /// <param name="quiet">A retry that fails again says nothing: the pane and <c>/webui browser</c> show why.</param>
    /// <returns>Whether a start, a stop or a restart was begun.</returns>
    private bool ReconcileWebUi(bool retry = false, bool quiet = false)
    {
        if (!_webUiController.Available)
        {
            return false;
        }

        var wanted = WebUiWantedNow();
        bool again = retry && wanted.On && !_webUiController.Serving && _webUiController.Problem != WebUiPortProblem.None && _webUiReconciling is not { IsCompleted: false };
        if (wanted == _webUiAsked && !again)
        {
            return false;
        }

        _webUiAsked = wanted;
        if (!wanted.On)
        {
            StopWebVoice();   // the server going takes the pages' voice with it (2026-11-13, the webui-voice plan)
        }

        // On the pool (2026-12-02, the startup-hangs plan's #6): the Kestrel build and its start ran on the loop up to their first real await,
        // at the start and on every settings change. Its notices go through the page's queue, never the transcript, so any thread will do.
        // Chained after the last one, so an on then an off land in the order asked.
        var before = _webUiReconciling ?? Task.CompletedTask;
        _webUiReconciling = Task.Run(async () =>
        {
            await before.ConfigureAwait(false);   // never throws: its own catch logs
            await ReconcileWebUiQuietlyAsync(wanted, again, quiet).ConfigureAwait(false);
        });
        return true;
    }

    /// <summary>A failed start tried again for a form that shows the outcome itself, waited for no longer than <see cref="BrowserServerWait"/> (2026-12-19).</summary>
    private async Task RetryWebUiAsync(CancellationToken cancellationToken)
    {
        if (_webUiController.Problem != WebUiPortProblem.None && ReconcileWebUi(retry: true, quiet: true))
        {
            await WaitForWebUiAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>The server's start or stop in flight waited for, at most <see cref="BrowserServerWait"/>; one that takes longer is shown as it stands.</summary>
    private async Task WaitForWebUiAsync(CancellationToken cancellationToken)
    {
        if (_webUiReconciling is { IsCompleted: false } pending)
        {
            try
            {
                await pending.WaitAsync(BrowserServerWait, cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                // Still starting.
            }
        }
    }

    private async Task ReconcileWebUiQuietlyAsync(WebUiWanted wanted, bool retry = false, bool quiet = false)
    {
        try
        {
            await _webUiController.ReconcileAsync(wanted, retry, quiet).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            DiagnosticLog.Error(WebUiCategory, "Web UI: the server could not be started or stopped: " + e.Message, e);
            _webUi.Notice("Web UI: " + e.Message, error: true);
        }
    }

    /// <summary>What the server should be doing for the settings in force.</summary>
    private WebUiWanted WebUiWantedNow()
    {
        var effective = _effective();
        if (!effective.WebUi)
        {
            return WebUiWanted.Off;
        }

        int port = Math.Clamp(effective.WebUiPort, AppSettingsData.MinWebUiPort, AppSettingsData.MaxWebUiPort);
        return new WebUiWanted(true, port, WebUiReach.Resolve(effective), WebUiTokenNow(mint: true));
    }

    /// <summary>
    /// The profile's sign-in token, plain: decrypted once per stored value; with <paramref name="mint"/>, a new one made and saved when there
    /// is none this machine can read (a fresh profile, or a profile.json copied from another machine — then the notice says the browsers
    /// sign in again). Never empty when minted.
    /// </summary>
    private string WebUiTokenNow(bool mint)
    {
        string stored = _settings.Current.WebUiToken ?? "";
        if (stored != _webUiTokenStored)
        {
            _webUiTokenStored = stored;
            _webUiTokenPlain = SettingsSecrets.Reveal(stored) ?? "";
        }

        if (!mint || WebUiAuth.IsWellFormed(_webUiTokenPlain))
        {
            return _webUiTokenPlain;
        }

        return MintWebUiToken(announce: stored.Trim().Length > 0);
    }

    /// <summary>A new token, saved encrypted; every browser signed in with the old one is signed out.</summary>
    private string MintWebUiToken(bool announce)
    {
        string fresh = WebUiAuth.NewToken();
        string saved = SettingsSecrets.Protect(fresh, out string? error);
        if (error is not null)
        {
            DiagnosticLog.Warn(WebUiCategory, "Web UI: the sign-in token stays unencrypted: " + error + ".");
        }

        _settings.Update(d => d.WebUiToken = saved);
        _webUiTokenStored = _settings.Current.WebUiToken;
        _webUiTokenPlain = fresh;
        if (announce)
        {
            // Queued for the screen's task (later on 2026-10-15): the /webui pane mints here from the watcher under a reply too.
            _webUi.Notice(WebUiText.TokenMintedNotice);
        }

        return fresh;
    }

    /// <summary>The queued notices, on the screen's task: the idle line's top and the turn's act drain.</summary>
    private void PrintWebNotices()
    {
        foreach (var (text, error) in _webUi.TakeNotices())
        {
            if (error)
            {
                _transcript.Error(text);
            }
            else
            {
                _transcript.Notice(text);
            }
        }
    }

    /// <summary>
    /// The MCP session's queued notices (2026-11-19, feature idea #30: a drop, a reconnect, a changed tool list), on the screen's task at
    /// the idle line's top and the turn's act drain, as <see cref="PrintWebNotices"/>; a server that didn't come back as an error. The
    /// transcript's feed mirrors them to the page.
    /// </summary>
    private void PrintMcpNotices()
    {
        foreach (var (text, error) in _mcp.TakeNotices())
        {
            if (error)
            {
                _transcript.Error(text);
            }
            else
            {
                _transcript.Notice(text);
            }
        }
    }

    // ── The page's state and Stop ─────────────────────────────────────────

    /// <summary>The page's header and composer, read on the sampler's timer thread (reads only).</summary>
    private WebState WebStateNow()
    {
        var effective = _effective();
        var (working, loading) = ScopesNow();
        var ghost = WebGhostNow(effective);
        string model = PageModelLabel();
        // The level in force on this model, not the one saved, as the terminal's mark after the name (2026-12-27, the user's ask).
        string reasoning = string.IsNullOrEmpty(_session.ShownModelId) ? "" : ReasoningShown(effective.LlmReasoning);
        return new WebState(
            _settings.ProfileName,
            effective.ModelAvatar ?? "",
            effective.UserAvatar ?? "",
            model,
            working,
            loading,
            _plan.Active,
            // What the PC's upper rule shows (2026-12-26, the user's ask: the name on the page's upper rule too; the raw title until then), a
            // slug as words, under Show name, a botchat's cast. An older title may hold a saved picture's path (2026-11-16).
            PasteBlocks.WithoutSavedPaths(UpperRuleTitle(_botChatCast, _sessionTitle, ShowNameDisplay(effective))),
            [.. QueuedWebLabels(), .. _webUi.Waiting],   // the page's in the PC's queue first (2026-12-26): they came before
            WaitingAtPc(working),
            WebUiText.Version,
            WebUiAssets.Current,
            // The theme's name (2026-10-15): a /theme at the PC re-links the page's sheet; empty while the pages keep their own look.
            // Its name and a hash of its sheet since 2026-11-16 (WebTheme.Key), so an edit under the same name re-links it too.
            effective.WebUiProfileTheme ? WebTheme.Key(Theme.Current, Theme.RuleGradientOn) : "",
            // The tabs on (later on 2026-10-15): the page hides the others' links, and leaves a tab that went off.
            effective.WebUiChatControls,
            effective.WebUiHomeControls,
            effective.WebUiShoppingControls,
            // The Video tab (2026-10-16), and the banner's words while a video waits for it.
            YouTubeTab: WebTabsNow().YouTube,
            Watch: _webVideo?.Waiting == true ? WebUiText.WatchBanner : null,
            // The held queue's banner (2026-10-17): while the hold stands and something waits behind it, the PC's queue or the page's held lines.
            QueueHeld: QueueHoldShown && (_queue.Count > 0 || _webUi.CancelHeldCount > 0) ? WebUiText.QueueHeld : null,
            // User line style (2026-10-21): the page draws the user's lines as the transcript does.
            UserLine: UserLineStyle.Resolve(effective.UserLineStyle),
            // A botchat's ladder stands (2026-11-12): the status row offers ⏭️. Volatile, as the kill switch reads it off the screen's task.
            BotChat: Volatile.Read(ref _botLadder) is not null,
            // A stopped one the page can carry on (2026-11-14): the status row offers 👥 where ⏭️ stood.
            BotResume: WebBotResumeOffered,
            // The Chat tab's 🎤 and 🔊 (2026-11-13, the webui-voice plan): null when not offered, "" when ready, else why not.
            VoiceListen: WebVoiceListenState(effective),
            VoiceSpeak: WebVoiceSpeakState(effective),
            // The Queue panel (⏳ in the draft's bar since 2026-12-27; a sheet's tab until then) re-reads when this moves (2026-11-16, #42).
            QueueTag: WebQueueTagNow(),
            // Its Files tab re-reads when this moves (2026-11-16, #41), and its Sessions tab when this one does (the review's #78).
            FilesTag: WebFilesTagNow(),
            SessionsTag: WebSessionsTagNow(),
            // The private stretch's id (2026-11-25): the header's 🕶️, and a page that kept another drops its draft and its ↑ list.
            Private: _private.StretchId,
            // A message held behind a pane that only shows something (2026-12-18): which to close.
            ClosePane: ClosePaneAtPc(),
            // The working directory (2026-12-26, the user's ask: it had no place on the page), as the PC's own bars show it.
            Folder: WorkingDirectoryLabel(effective),
            Ghost: ghost.Lead,
            GhostCommands: ghost.Commands,
            Reasoning: reasoning,
            ReasoningMark: reasoning.Length == 0 ? "" : ReasoningLevel.Glyph(reasoning),
            // A tap on the level or the model's name opens its picker only then.
            Commands: effective.WebUiCommands);
    }

    /// <summary>
    /// The page's ghost text (2026-12-26, the user's pick: the terminal's, made of what the page can run): the lead, and the commands the page
    /// shows as many of as fit; plan mode's own while planning, nothing with <i>Interface › Input ghost</i> off, no commands with <i>WebUI ›
    /// Commands</i> off. Any thread.
    /// </summary>
    private (string Lead, IReadOnlyList<string> Commands) WebGhostNow(AppSettingsData effective)
    {
        if (!effective.InputGhost)
        {
            return ("", []);
        }

        if (_plan.Active)
        {
            bool talking = _plan.Talking;
            return (talking ? PlanText.TalkingPlaceholderLead : PlanText.PlaceholderLead,
                !effective.WebUiCommands ? [] : talking ? ["/plan ready", "/plan cancel"] : ["/plan approve", "/plan cancel"]);
        }

        return (WebUiText.GhostLead, WebGhostCommands(effective));
    }

    // WebCommands.GhostPool over the settings it hangs on, kept until one of them moves: the state is read every second. The custom commands' and
    // the advisor templates' names are left out (a folder listing each): the pool's words are the app's own, bare.
    private IReadOnlyList<string> WebGhostCommands(AppSettingsData effective)
    {
        var settings = new WebCommandSettings(effective.WebUiCommands, effective.FileTools, effective.ObsidianTools, effective.WebUiShoppingControls,
            WebTabsNow().YouTube, HomeTab: effective.WebUiHomeControls);
        if (_webGhost is { } kept && kept.Settings == settings)
        {
            return kept.Commands;
        }

        var commands = WebCommands.GhostPool(settings);
        _webGhost = new WebGhostCache(settings, commands);
        return commands;
    }

    private sealed record WebGhostCache(WebCommandSettings Settings, IReadOnlyList<string> Commands);

    private volatile WebGhostCache? _webGhost;

    /// <summary>
    /// The Web UI's tabs on now (later on 2026-10-15, the user's call: a tab exists only while its controls are on): <i>WebUI › Chat</i>,
    /// <i>Home</i>, <i>Shopping</i>, and (2026-10-16) <i>WebUI › Video</i> where there is a web player, whatever
    /// <i>YouTube › Open links in</i> says. Any thread.
    /// </summary>
    private WebTabs WebTabsNow()
    {
        var effective = _effective();
        return new WebTabs(effective.WebUiChatControls, effective.WebUiHomeControls, effective.WebUiShoppingControls,
            YouTube: _webVideo is not null && effective.WebUiYouTubeControls);
    }

    /// <summary>
    /// The Video tab's chores on the session's 1-second tick (2026-10-16): a request held too long dropped, and the tab's video stopped
    /// (its place saved) once the tab is off (<i>WebUI › Video</i> off, or the Web UI not serving). Not on <i>YouTube › Open links in</i>
    /// alone: the tab plays its saved list under <c>youtube-window</c> too, and a play in the video window closes the tab's through the router's
    /// switch. A playing PC window is left alone the other way round, until the next play.
    /// </summary>
    private void WebVideoTick()
    {
        if (_webVideo is not { } web)
        {
            return;
        }

        web.Tick();
        if (!_effective().WebUiYouTubeControls || !_webUiController.Serving)
        {
            web.Forget();
        }
    }

    /// <summary>
    /// The page's status row (2026-10-15), read on a timer or a request's thread (reads only, no lock of the pane's): the PC's spinner label and its
    /// clocks (the step's only while the PC shows it), and the usage the PC's Status bar shows — the busy row's figures while a spinner runs (none
    /// during a /botchat turn), the idle row's otherwise, whatever the Status bar's Usage item says. The key leaves out the running clocks.
    /// </summary>
    private (WebStatus Status, string Key) WebStatusNow()
    {
        var busy = _pane.BusyNow();
        bool step = busy is not null && _turnRunning && _toolStage;
        var parts = busy is null
            ? UsageText.HintParts(_session.Usage, _session.ContextLength)
            : _botTurnRunning ? null
            : UsageText.BusyHintParts(_session.Usage, _session.ContextLength, MidTurnUsageMode.TryParse(_effective().LlmMidTurnUsage, out var mode) ? mode : MidTurnUsageMode.DefaultMode, _session.Meter.Read());
        // The reflection's 🧠 (2026-10-17, the user's ask): the PC's strip shows it while one runs, so the page does too.
        bool learning = _session.IsLearning;
        // A Ralph loop's place (2026-10-18): one volatile string the screen's task publishes, read here off a request's thread.
        string? loop = LoopItemText();   // the lower rule's loop item (2026-11-23): 🔁, 🔎 or ⟳, with its ending tail
        var status = new WebStatus(
            busy?.Label,
            busy is { } running ? (long)running.Elapsed.TotalMilliseconds : null,
            step ? (long)busy!.Value.Step.TotalMilliseconds : null,
            parts is null ? null : new WebUsage(parts.Tokens, parts.Percent, parts.Speed),
            learning,
            loop);
        string key = (busy is { } r ? r.Label + "\n" + r.Since.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\n" + (step ? r.StageSince : 0).ToString(System.Globalization.CultureInfo.InvariantCulture) : "")
            + "\n" + parts?.Joined + (learning ? "\n🧠" : "") + (loop is null ? "" : "\n" + loop);
        return (status, key);
    }

    /// <summary>
    /// What the PC waits on that the page cannot answer (2026-10-14): the open pane's title while a turn runs or a message from the page
    /// waits, and no ask is open on the page (an ask open there is the page's to answer).
    /// </summary>
    private string? WaitingAtPc(bool working)
    {
        if (!(working || _webUi.WaitingCount > 0 || _webDispatching) || _webUi.Asks.OpenAsks().Count > 0)
        {
            return null;
        }

        return _menuPane.OpenTitle is { Length: > 0 } title ? title : null;
    }

    /// <summary>
    /// The page's line for a message held behind a pane that only shows something (2026-12-18, the user's pick: the page says which to close): <c>/help</c>,
    /// <c>/about</c>… at the idle line, or over a reply that has ended (2026-12-19: the turn waits for the pane to close, so the page's next message does too).
    /// Null while a reply runs, where such a pane holds nothing up, with an ask open on the page, with nothing waiting (lines
    /// held after a cancel have a banner of their own), and for a <c>/webui</c> pane, which steps aside by itself.
    /// </summary>
    private string? ClosePaneAtPc()
    {
        if ((_turnRunning && !Volatile.Read(ref _replyEnded).IsCancellationRequested) || !(_webUi.LinesReady || _webDispatching) || _webUi.Asks.OpenAsks().Count > 0
            || Volatile.Read(ref _webUiPaneAside) is not null || _menuPane.OpenTitle is { Length: > 0 })
        {
            return null;
        }

        return _info.OpenTitle is { Length: > 0 } title ? WebUiText.ClosePaneAtPc(title) : null;
    }

    /// <summary>
    /// The page's Stop (a Kestrel thread): speech stopped and the model's work cancelled — a reply, a compact, a botchat, an advisor,
    /// <c>/comfy imagine</c>, <c>/bench</c>, <c>/loop</c>'s wait — never the user's own editor and never a model's load (Ctrl+C's at the PC).
    /// Before the reply's first event it withdraws the message, as ESC does.
    /// The scopes to cancel are taken here, on the request's thread, and only those are cancelled on the pool (2026-10-19, the review: the
    /// pool's cancel read the scopes again after <c>_speech.Stop()</c>, by when the stopped turn could have ended and a queued message's
    /// turn begun, and that turn was cancelled and withdrawn instead). Each one is marked (<see cref="KillScope.WebStopped"/>) for the turn
    /// that owns it to read, never a flag on the screen a later turn could find set.
    /// </summary>
    private WebReply WebStop(IPAddress? remote)
    {
        var (working, loading) = ScopesNow();
        var targets = StopTargetsNow();
        if (!working || (targets.Ladder is null && targets.Scopes.Count == 0))
        {
            return new WebReply(WebOutcome.Conflict, loading ? WebUiText.LoadingNoStop : WebUiText.NothingToStop);
        }

        DiagnosticLog.Info(WebUiCategory, "Web UI: Stop from " + (remote?.ToString() ?? "an unknown address") + ".");
        foreach (var scope in targets.Scopes)
        {
            scope.WebStopped = true;
        }

        _ = Task.Run(() =>
        {
            CancelTargets(targets);
            _speech.Stop();
            if (targets.Ladder is not null)
            {
                Post(static () => { });   // a botchat's pause between bots woken, as RequestBotEnd wakes it (2026-12-18): it ran its clock out first
            }
        });
        return WebReply.Ok;
    }

    /// <summary>
    /// <c>/loop end</c> or <c>/loop kill</c> from the page (2026-12-18, a Kestrel thread): what it says goes through the session's notices, or the wait
    /// that answers loop words (2026-12-19).
    /// </summary>
    private void WebLoopWord(LoopWord word)
    {
        if (LoopWordNow(word) is { } notice && !QueueLoopWord(notice))
        {
            _webUi.Notice(notice);
        }
    }

    /// <summary>
    /// The status row's 🧠, tapped twice (2026-10-17, the user's ask: a reflection could hold the server with no sign on the page): Ctrl+L's
    /// cancel (<see cref="CancelLearnNow"/>, safe on a Kestrel thread), the audit line, the PC's hint row. The canceled notice reaches the page
    /// through the transcript. Conflict when nothing runs or waits paused.
    /// </summary>
    private WebReply WebCancelLearn(IPAddress? remote)
    {
        if (!CancelLearnNow())
        {
            return new WebReply(WebOutcome.Conflict, WebUiText.NoReflection);
        }

        DiagnosticLog.Info(WebUiCategory, WebUiText.LearnCancelledLogLine(remote));
        _webUi.FlashPc(WebUiText.LearnCancelledFlash);
        return WebReply.Ok;
    }

    /// <summary>
    /// The status row's ⏭️ during a botchat (2026-11-12, plan what-would-it-take-tingly-ullman; a Kestrel thread): ESC pressed through the
    /// watcher (<see cref="KeySource.PressCancel"/>), so it means what ESC means at that moment — the voice, then the bot, then the chat; over a
    /// picture's spinner, the picture alone. The audit line and the PC's hint row; the ladder's own notices reach the page through the
    /// transcript. Conflict with no botchat or between its waits, and while a question or a pane has the keys (but <c>/webui</c>'s, which steps aside for it
    /// since 2026-12-18).
    /// </summary>
    private WebReply WebSkip(IPAddress? remote)
    {
        if (Volatile.Read(ref _botLadder) is null)
        {
            return new WebReply(WebOutcome.Conflict, WebUiText.NothingToSkip);
        }

        if (_webUi.Asks.OpenAsks().Count > 0)
        {
            return new WebReply(WebOutcome.Conflict, WebUiText.AnswerFirst);
        }

        switch (_keys.PressCancel(StepWebUiPaneAside))
        {
            case CancelPress.InPhase:
                return new WebReply(WebOutcome.Conflict, WebUiText.AnswerFirst);
            case CancelPress.NoWatch:
                return new WebReply(WebOutcome.Conflict, WebUiText.NothingToSkip);
        }

        DiagnosticLog.Info(WebUiCategory, WebUiText.BotSkipLogLine(remote));
        _webUi.FlashPc(WebUiText.BotSkippedFlash);
        return WebReply.Ok;
    }

    /// <summary>
    /// One page chord waits at a time (2026-11-14 for the 👥; since 2026-11-16 a session resume too, #40, sharing it: any chord's end frees it):
    /// set as its line is queued, cleared once that line has run (or was dropped with the page's lines, or failed to queue). A second tap meanwhile — or one in the moment before the chat's flag flips — would queue a resume that waited for
    /// the chat's end and carried it on again. Interlocked: the taps come on Kestrel's threads. The waiting line itself since 2026-12-28 (the last-10
    /// review's #8; a flag until then): a second tap of the same button is nothing, another's says that one is still waiting.
    /// </summary>
    private string? _webChordInFlight;

    /// <summary>
    /// Whether the page's status row offers 👥 (2026-11-14, the user's ask: the PC's 👥 on the page): the PC's own (<see cref="BotChatResumable"/>),
    /// no 👥 of the page's already on its way, and <c>/botchat --resume</c> allowed from the page (not under <i>WebUI › Commands</i> off). Any thread.
    /// </summary>
    private bool WebBotResumeOffered =>
        BotChatResumable && Volatile.Read(ref _webChordInFlight) is null
        && WebCommands.Check(SlashCommand.BotChat, BotChat.ResumeSwitch, BotChat.ResumeLine, WebCommandSettingsNow()).Allowed;

    /// <summary>
    /// The status row's 👥 (2026-11-14, the user's ask; a Kestrel thread): <see cref="BotChat.ResumeLine"/> queued as a chord from the page, so
    /// it runs under the page's origin — its voices on that page under its 🔊, no webcam — with no › row and nothing in the history, as the
    /// PC's 👥 and Ctrl+Alt+B run it. The audit line and the PC's hint row stand in for the row. Ok and nothing queued while one is on its way
    /// or a chat runs (a stale tap); the typed line's refusals with nothing to resume or a chat from another profile; the page's command rule.
    /// </summary>
    private WebReply WebResumeBot(WebBotResume request, IPAddress? remote)
    {
        if (_botChatRunning)
        {
            return WebReply.Ok;
        }

        if (Volatile.Read(ref _webChordInFlight) is { } waiting)
        {
            return ChordReply(waiting, BotChat.ResumeLine);
        }

        if (Volatile.Read(ref _lastBotChat) is not { } saved)
        {
            return new WebReply(WebOutcome.Conflict, BotChat.NothingToResumeError);
        }

        // The profile first, then private, as the PC checks them (2026-11-26, the review's #87).
        if (!Profiles.NameEquals(saved.Starter, _settings.ProfileName))
        {
            return new WebReply(WebOutcome.Conflict, BotChat.ResumeOtherProfileError(saved.Starter));
        }

        if (saved.Private.Length == 0 && _private.IsPrivate)
        {
            return new WebReply(WebOutcome.Conflict, PrivateText.BotResumeRefused);   // 2026-11-25
        }

        var verdict = WebCommands.Check(SlashCommand.BotChat, BotChat.ResumeSwitch, BotChat.ResumeLine, WebCommandSettingsNow());
        if (!verdict.Allowed)
        {
            return new WebReply(WebOutcome.Refused, verdict.Reason);
        }

        // A tap on another thread that got there first is a quiet OK.
        return QueueWebChord(BotChat.ResumeLine, remote, request.Page, request.Speak, profile: null, again: true,
            WebUiText.BotResumeLogLine(remote), WebUiText.BotResumedFlash);
    }

    /// <summary>What a tap gets while <paramref name="waiting"/> waits: nothing more for the same button's, else that one is still waiting.</summary>
    private static WebReply ChordReply(string waiting, string line) =>
        string.Equals(waiting, line, StringComparison.Ordinal) ? WebReply.Ok : new WebReply(WebOutcome.Conflict, WebUiText.ChordWaiting);

    /// <summary>
    /// The Chat header's model name or reasoning level tapped (2026-12-27, the user's ask; a Kestrel thread): <c>/model</c> or <c>/reasoning</c> queued
    /// as a chord from the page, so its card opens there and at the PC with no › row and nothing in the history, as a double-click on the terminal's.
    /// It waits behind a running reply as any command does; Ok and nothing queued while one is on its way or its picker is open; the page's
    /// command rule. Refused while a Ralph loop, code audit or gap review runs, which it would wait behind to its end; behind a reply it stops
    /// none of them, being no message (2026-12-28, the last-10 review's #25).
    /// </summary>
    private WebReply WebOpenPicker(WebPickerRequest request, IPAddress? remote)
    {
        string? line = request.What switch
        {
            WebPickerRequest.Model => SlashCommands.ModelWord,
            WebPickerRequest.Reasoning => SlashCommands.ReasoningWord,
            _ => null,
        };
        if (line is null)
        {
            return new WebReply(WebOutcome.Refused, WebUiText.NoSuchPicker);
        }

        var verdict = WebCommands.Check(line, WebCommandSettingsNow());
        if (!verdict.Allowed)
        {
            return new WebReply(WebOutcome.Refused, verdict.Reason);
        }

        if (WebLoopRunning)
        {
            return new WebReply(WebOutcome.Conflict, WebUiText.ResumeNotUnderLoop);
        }

        return QueueWebChord(line, remote, request.Page, request.Speak, profile: null, again: true,
            WebUiText.PickerLogLine(line, remote), WebUiText.PickerFlash(line), speaks: false);
    }

    /// <summary>
    /// A chord line from the page queued for the idle line (2026-11-16, the review's #55: the botchat's resume and a session's shared the steps):
    /// one at a time (<c>_webChordInFlight</c>; while one waits <see cref="ChordReply"/>, or with <paramref name="again"/> false always the sentence),
    /// the flag let go when the queue refused it, then the audit line, the PC's hint row and the state. <paramref name="speaks"/> false: a picker's,
    /// which no loop reads as the user speaking (<see cref="WebUiSession.LinesAdded"/>).
    /// </summary>
    private WebReply QueueWebChord(string line, IPAddress? remote, string? page, bool? speak, string? profile, bool again, string logLine, string flash, bool speaks = true)
    {
        if (Interlocked.CompareExchange(ref _webChordInFlight, line, null) is { } waiting)
        {
            return again ? ChordReply(waiting, line) : new WebReply(WebOutcome.Conflict, WebUiText.ChordWaiting);
        }

        var queued = _webUi.QueueChord(line, remote, page, speak, profile, speaks);
        if (queued.Outcome != WebOutcome.Ok)
        {
            Interlocked.Exchange(ref _webChordInFlight, null);
            return queued;
        }

        DiagnosticLog.Info(WebUiCategory, logLine);
        _webUi.FlashPc(flash);
        _webUi.PublishState();
        return WebReply.Ok;
    }

    /// <summary>
    /// The held queue's Resume (2026-10-17, the user's question: under Queue cancel mode hold the page could never release it): the hold lifted
    /// as a reply ending on its own lifts it, the idle line woken to send the next, the audit line, the PC's hint row; nothing in the transcript.
    /// Conflict when nothing is held. <c>MessageQueue.Held</c> is lock-guarded, so a Kestrel thread may clear it.
    /// </summary>
    private WebReply WebResumeQueue(IPAddress? remote)
    {
        if (!_queue.Held)
        {
            return new WebReply(WebOutcome.Conflict, WebUiText.NotHeld);
        }

        _queue.Held = false;
        DiagnosticLog.Info(WebUiCategory, WebUiText.QueueResumedLogLine(remote));
        _webUi.FlashPc(WebUiText.QueueResumedFlash);
        _webUi.PublishState();
        WebNudge();
        return WebReply.Ok;
    }

    // ── The page's messages ───────────────────────────────────────────────

    /// <summary>
    /// The next message from the page as the idle line sends it: its text alone, never through the PC's paste store. With <paramref name="named"/> the
    /// next of those alone (<see cref="QueueWaitingWebLines"/>).
    /// </summary>
    private SubmittedLine? TakeWebLine(IReadOnlySet<long>? named = null)
    {
        // A hold after a cancel (Queue cancel mode hold) keeps the lines that waited behind the reply, never one sent since: the page's next
        // message goes as the PC's typed one does (2026-10-17, the user's question); the session sets the held ones apart.
        if (!_webUi.TryTakeLine(out var line, named))
        {
            return null;
        }

        var built = Taken(line);
        // The phone's pictures and PDFs (2026-11-16, plan lucid-roaming-lantern #39): saved and attached as the line goes; nothing left, the next line.
        return line.Attachments is { Count: > 0 } attachments ? PhoneLine(built, attachments, line.Page) ?? TakeWebLine(named) : built;
    }

    /// <summary>A page's line off the session's list, with what a hand-back needs of it; its uploads aside.</summary>
    private static SubmittedLine Taken(WebLine line) => WebLine(line) with { WebKey = line.Key, WebProfile = line.Profile, WebEpoch = line.Epoch };

    /// <summary>A page's waiting line as the idle line would send it, its uploads aside.</summary>
    private static SubmittedLine WebLine(WebLine line) =>
        WebLine(line.Text, line.AsText, line.Remote, line.Page is { } page ? new WebPageRef(page, line.Speak) : null, line.Chord) with { Spoken = line.Spoken };

    /// <summary>
    /// Whether a page's line would join the PC's queue (<c>Queue mode</c> manual) rather than go at once, before it is taken (2026-12-26, the last-10
    /// review's #1 and #22): the idle line's own rule, with one uploads alone make a message. Any thread.
    /// </summary>
    private bool PageLineJoinsQueue(WebLine line, bool attached)
    {
        var built = WebLine(line);
        return WebJoinsQueue(attached && built.Label.Trim().Length == 0 ? built with { Label = "📎" } : built);
    }

    /// <summary>A line's label on one row: its line breaks as spaces (2026-11-16, the review's #56: a page's line and a phone line's shared it).</summary>
    private static string OneRow(string text) => text.Replace("\r\n", " ", StringComparison.Ordinal).Replace('\n', ' ').Replace('\r', ' ');

    /// <summary>
    /// A page's line from its text alone (2026-10-16, out of <see cref="TakeWebLine"/> for a saved prompt the page's <c>/prompts &lt;n&gt;</c>
    /// sends): never through the PC's paste store, its label one row, routed back to the page when withdrawn.
    /// </summary>
    private static SubmittedLine WebLine(string text, bool asText, System.Net.IPAddress? remote, WebPageRef? page, bool chord = false)
    {
        return new SubmittedLine(text, text.TrimEnd(), [], OneRow(text)) { FromWeb = true, AsText = asText, Remote = remote, WebPage = page?.Page, Speak = page?.Speak == true, Chord = chord };
    }

    /// <summary>
    /// A message from the page, withdrawn before the model answered: back to the page's draft, its attachments (2026-11-16, #39) held again under
    /// their own page, their saved files kept.
    /// </summary>
    private void WithdrawWebLine(string text, IReadOnlyList<WebHeldAttachment>? attachments = null) => _webUi.Withdrawn(text, attachments, _sentWebEpoch);

    // ── /webui ─────────────────────────────────────────────────────────────

    /// <summary>The words <c>/webui</c> takes, with their notes for the completion list.</summary>
    public static readonly IReadOnlyList<CompletionItem> WebUiWords =
    [
        new("on", "start the Web UI for this profile"),
        new("off", "stop it"),
        new("copy", "copy the sign-in link to the clipboard"),
        new("reset", "a new sign-in token: every browser signs in again"),
        new("browser", "open the Web UI on this PC"),
    ];

    /// <summary><c>/webui browser</c>'s flag's note for the completion list.</summary>
    public const string ExternalNote = "in the default browser, ignoring Web › Browser open";

    /// <summary>
    /// <c>/webui [on|off|copy|reset]</c> (2026-10-14): bare, the pane with the state and the sign-in links (an info pane, so the token stays
    /// out of the transcript; printed as notices where there is no pane); <c>on</c>/<c>off</c> the switch, reconciled at once; <c>copy</c>
    /// the first link to the clipboard; <c>reset</c> a new token after a yes.
    /// </summary>
    private async Task WebUiCommandAsync(string args, CancellationToken cancellationToken, INoticeSink? flow = null)
    {
        var sink = flow ?? _transcript;
        if (!_webUiController.Available)
        {
            sink.Error(WebUiText.NotAvailableError);
            return;
        }

        if (WebUiBrowserArgs(args) is { } external)
        {
            await OpenWebUiHereAsync(baseAddress: null, external, sink).ConfigureAwait(false);
            return;
        }

        switch (args.Trim().ToLowerInvariant())
        {
            case "":
                await ShowWebUiAsync(_transcript, onWatcher: false, cancellationToken, stepsAside: true).ConfigureAwait(false);
                return;
            case "on":
            case "off":
                bool on = args.Trim().Equals("on", StringComparison.OrdinalIgnoreCase);
                bool voiceBefore = WebVoiceMode.Wanted(_effective());
                _settings.Update(d => d.WebUi = on);
                _transcript.Notice(SettingsMenu.SavedNotice(SettingsField.WebUi, _settings.Current, _settings.ProfileDirectory));
                ReconcileWebUi(retry: on);
                await WebVoiceWantedChangedAsync(voiceBefore, cancellationToken).ConfigureAwait(false);
                return;
            case "copy":
                // The first link: the HTTPS one when there is one (2026-10-31), else Tailscale's, else the home network's.
                var copyEffective = _effective();
                var copyHttps = (await WebUiHttpsAsync(copyEffective, cancellationToken).ConfigureAwait(false)).Https;
                var copyAudience = WebUiReach.Resolve(copyEffective);
                bool copyOnce = WebUiText.OnceOnly(copyHttps, copyAudience);
                if (WebUiLinksNow(copyHttps, copyAudience, fresh: true) is not [var link, ..])
                {
                    sink.Error(WebUiText.NoLinkError);
                    return;
                }

                bool copied = _copy(link.Url);
                sink.Notice(!copied ? WebUiText.CopyFailedError : copyOnce && link.Kind == WebUiLinkKind.Https ? WebUiText.OnceCopiedNotice : WebUiText.CopiedNoticeFor(link));
                // Funnel's safety fact after the HTTPS link (2026-11-01, the review's P3-1), as its tab says it.
                if (copied && link.Kind == WebUiLinkKind.Https && WebUiText.FunnelNoteFor(copyHttps, copyAudience) is { } funnel)
                {
                    sink.Notice(funnel);
                }

                return;
            case "reset":
                if (await ResetWebUiTokenAsync(_transcript, cancellationToken).ConfigureAwait(false))
                {
                    ReconcileWebUi();
                }

                return;
            default:
                _transcript.Error(WebUiText.UsageError);
                return;
        }
    }

    /// <summary>For the tests: the flow sink, a notice from any thread.</summary>
    internal INoticeSink FlowForTests => _flow;

    /// <summary>
    /// A double-click on <paramref name="line"/> of an address's tab: when the line is the link (or, wrapped, a piece of it), or since
    /// 2026-10-20 a row of the QR code above it (the user's ask: the bigger target, <see cref="QrView.IsQrRow"/>), that address opened on
    /// this PC, behind the pane, which stays open. Signed in as the tab says since 2026-12-30 (the review's #16): <paramref name="once"/>, on the internet
    /// (<see cref="WebUiText.OnceOnly"/>), makes the HTTPS tab's a one-time link, where the token's own went out through Funnel.
    /// </summary>
    internal void OpenLinkLine(WebUiLink shown, bool once, string line, INoticeSink sink)
    {
        string url = shown.Url;
        string piece = line.Trim();
        bool link = piece.Length >= 8 && url.Contains(piece, StringComparison.Ordinal);
        if (!(link || QrView.IsQrRow(line)) || !Uri.TryCreate(url, UriKind.Absolute, out var parsed))
        {
            return;
        }

        // The tab's base address (2026-10-31; for every tab since 2026-11-01, the review's P1-11): the HTTPS tab opens https here too, at its own
        // host and port, and the others at theirs.
        bool https = shown.Kind == WebUiLinkKind.Https;
        _ = OpenWebUiQuietlyAsync(parsed.GetLeftPart(UriPartial.Authority), sink, https, once && https);
    }

    private async Task OpenWebUiQuietlyAsync(string? baseAddress, INoticeSink sink, bool https = false, bool once = false)
    {
        try
        {
            await OpenWebUiHereAsync(baseAddress, external: false, sink, https, once).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // Said once (2026-10-19, the review: a Warn reaches the transcript too, and the failure was printed twice); the log keeps it at Debug.
            DiagnosticLog.Debug(WebUiCategory, WebUiText.BrowserOpenFailed(e.Message));
            sink.Error(WebUiText.BrowserOpenFailed(e.Message));
        }
    }

    /// <summary><c>/webui browser [--external]</c>'s arguments: whether <c>--external</c> is given; null for any other form. Pure.</summary>
    public static bool? WebUiBrowserArgs(string args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var words = args.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0 || !string.Equals(words[0], "browser", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return words.Length switch
        {
            1 => false,
            2 when string.Equals(words[1], WebUiText.ExternalFlag, StringComparison.OrdinalIgnoreCase) => true,
            _ => null,
        };
    }

    /// <summary>The server's reconcile in flight, if any: <c>/webui browser</c> just after <c>/webui on</c> waits for it.</summary>
    private Task? _webUiReconciling;

    /// <summary>How long <c>/webui browser</c> waits for a server still starting.</summary>
    internal static TimeSpan BrowserServerWait { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>Whether the Web UI answers at an address (2026-12-28, <see cref="WebUiPortCheck.AnswersAsync"/>); the tests' own, so none asks a network.</summary>
    internal Func<string, string, Task<bool>> WebUiAnswers { get; set; } = WebUiPortCheck.AnswersAsync;

    /// <summary>
    /// The HTTPS address <c>/webui browser</c> opens at (2026-12-28, the user's ask: Ctrl+W took 127.0.0.1 while Tailscale Serve's was up): the one
    /// <c>/webui</c> offers first, once the Web UI answered there. Null for 127.0.0.1, the reason in the log: none (the setting <c>off</c>, no Serve
    /// rule, Tailscale down), no answer, or Funnel's under <c>lan</c>, whose requests the app refuses. Never throws.
    /// </summary>
    private async Task<WebUiHttps?> WebUiHttpsToOpenAsync(AppSettingsData effective)
    {
        string why;
        try
        {
            var https = (await WebUiHttpsAsync(effective, CancellationToken.None).ConfigureAwait(false)).Https;
            if (https is null)
            {
                why = WebUiText.BrowserNoHttpsLogLine;
            }
            else if (https.Public && WebUiReach.Resolve(effective) != WebUiAudience.Local)
            {
                why = WebUiText.BrowserHttpsFunnelLogLine(https.Address);
            }
            else if (await WebUiAnswers(https.Address, _webUiController.RunId).ConfigureAwait(false))
            {
                DiagnosticLog.Debug(WebUiCategory, WebUiText.BrowserAtHttpsLogLine(https.Address));
                return https;
            }
            else
            {
                why = WebUiText.BrowserHttpsSilentLogLine(https.Address);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            why = WebUiText.BrowserHttpsFailedLogLine(ex.Message);
        }

        DiagnosticLog.Debug(WebUiCategory, why);
        return null;
    }

    /// <summary>
    /// The Web UI opened on this PC at <paramref name="baseAddress"/> (later on 2026-10-15, the user's ask; a base address since 2026-11-01, the
    /// review's P1-11): <c>/webui browser</c> (null: its HTTPS address when it answers there, <see cref="WebUiHttpsToOpenAsync"/>, else 127.0.0.1 at
    /// the port served, read once the server is up) and a double-click on the pane's
    /// link (its tab's <c>http://host:port</c> or <c>https://host[:port]</c>). <i>Web › Browser open</i> <c>browser-window</c> (and not <paramref name="external"/>) opens
    /// the app's Browser window with the usual sign-in link, or a one-time link under <i>Web › Browser privacy</i> <c>keep-history</c>, whose kept
    /// history would hold the token; a window that can't take it now, and <c>default-browser</c>, go to the default browser, signed in as
    /// <i>WebUI › Sign-in mode</i> says. The notice and the log name where, never the link; the window hands none of its cookies over.
    /// <paramref name="httpsTab"/> and <paramref name="onceOnly"/> are the pane's word on a <paramref name="baseAddress"/> it gives (2026-12-30, the review's #16).
    /// </summary>
    private async Task OpenWebUiHereAsync(string? baseAddress, bool external, INoticeSink sink, bool httpsTab = false, bool onceOnly = false)
    {
        var effective = _effective();
        if (!effective.WebUi)
        {
            sink.Error(WebUiText.BrowserWebUiOff);
            return;
        }

        if (!_webUiController.Serving)
        {
            await WaitForWebUiAsync(CancellationToken.None).ConfigureAwait(false);
            await RetryWebUiAsync(CancellationToken.None).ConfigureAwait(false);
        }

        if (!_webUiController.Serving)
        {
            sink.Error(WebUiText.BrowserNotServing(effective.WebUiPort, _webUiController.Problem));
            return;
        }

        bool window = !external && Web.OpenLinksIn.UsesWindow(Web.OpenLinksIn.Resolve(effective)) && _browserWindow is { } browser && browser.Unavailable() is null;
        bool once = window
            ? Viewer.BrowserPrivacy.Resolve(effective) == Viewer.BrowserPrivacyKind.KeepHistory
            : Web.WebSignInMode.Resolve(effective) == Web.WebSignInModeKind.OneTimeLink;
        once |= onceOnly;
        if (httpsTab)
        {
            // Another copy may hold the address (2026-12-31, the last-10 review's #20): its link would go to the wrong Web UI, so no link and no code is made.
            if (baseAddress is null || !await WebUiAnswers(baseAddress, _webUiController.RunId).ConfigureAwait(false))
            {
                sink.Error(WebUi.WebUiText.BrowserHttpsNotOurs(baseAddress ?? ""));
                return;
            }

            _ownHttpsAddress = baseAddress;   // as below: a Tailscale Serve address is in no setting, so nothing else tells the page is the app's own
        }

        if (baseAddress is null)
        {
            if (await WebUiHttpsToOpenAsync(effective).ConfigureAwait(false) is { } https)
            {
                baseAddress = https.Address;
                once |= WebUiText.OnceOnly(https, WebUiReach.Resolve(effective));   // on the internet the token's own link never goes out
                _ownHttpsAddress = https.Address;   // the page in the window is the Web UI's own, never the model's to drive
            }
            else
            {
                baseAddress = WebUiAuth.BaseAddress(WebUiText.LoopbackHost, _webUiController.Port);
            }
        }

        string? link = once ? _webUiController.OneTimeLinkAt(baseAddress) : WebUiAuth.SignInLinkAt(baseAddress, WebUiTokenNow(mint: false));
        if (link is null || !Uri.TryCreate(link, UriKind.Absolute, out var url))
        {
            sink.Error(WebUiText.BrowserNotServing(_webUiController.Port));
            return;
        }

        if (window)
        {
            OpenInBrowser(url, sink: null);   // its own line would name the link; the notice below names where
        }
        else
        {
            try
            {
                _web.OpenUrl(link);
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException or PlatformNotSupportedException)
            {
                // A sentence, as OpenInDefaultBrowser gives one (2026-10-19, the review: it reached the command's dispatcher), never naming the link.
                sink.Error(WebUiText.BrowserOpenFailed(e.Message));
                return;
            }
        }

        sink.Notice(WebUiText.BrowserOpened(window));
        DiagnosticLog.Info(WebUiCategory, WebUiText.BrowserOpenedLogLine(window, once));
    }

    /// <summary>
    /// <c>/webui reset</c> and the pane's reset button (later on 2026-10-14): after a yes, a new token and its notice (true); on a no, kept (false).
    /// The caller reconciles, so the server signs in with the new one.
    /// </summary>
    private async Task<bool> ResetWebUiTokenAsync(INoticeSink sink, CancellationToken cancellationToken)
    {
        if (!await ConfirmAsync(WebUiText.ResetQuestion, cancellationToken).ConfigureAwait(false))
        {
            sink.Notice(KeptNotice);
            return false;
        }

        MintWebUiToken(announce: false);
        sink.Notice(WebUiText.ResetNotice);
        return true;
    }

    /// <summary>
    /// A tab's QR code for <paramref name="url"/>, or, when no code holds it, <see cref="WebUiText.QrTooLongNote"/> (2026-11-01, the review's P8-1:
    /// a detected ts.net name isn't capped as a typed address is; the link is still shown below it).
    /// </summary>
    private static Spectre.Console.Rendering.IRenderable QrOrNote(string url)
    {
        try
        {
            return new QrView(QrCode.Encode(url));
        }
        catch (ArgumentException)
        {
            return new Spectre.Console.Text(WebUiText.QrTooLongNote);
        }
    }

    /// <summary>
    /// <c>/webui</c>'s pane over a reply (later on 2026-10-15, the user's ask: it waited for the reply's end), on the watcher: as at the idle line,
    /// its buttons acting at once (the server restarted under the reply; the user's pick), its lines through <paramref name="sink"/> (posted to the
    /// turn task) and the server's own notices left to the turn's act drain. Without a server in this build, the idle line's error, through the sink.
    /// </summary>
    private async Task ShowWebUiMidTurnAsync(INoticeSink sink, CancellationToken cancellationToken)
    {
        if (!_webUiController.Available)
        {
            sink.Error(WebUiText.NotAvailableError);
            return;
        }

        await ShowWebUiAsync(sink, onWatcher: true, cancellationToken, stepsAside: true).ConfigureAwait(false);
    }

    /// <summary>
    /// <c>/webui</c>'s pane over <c>/settings</c> › Client › WebUI (2026-12-18, the user's ask: Alt+W there), at the idle line or over a reply. The
    /// server is first brought in step with what the tab just changed, as closing the settings does (<see cref="ReconcileWebUi"/>: a <i>Web UI</i> turned
    /// off ends the pages' voice too), so the links are live and not "off"; one that takes longer than <see cref="BrowserServerWait"/> shows as it stands.
    /// Its lines go through the flow sink, which finds the right task; the settings are drawn again under it when it closes.
    /// </summary>
    private async Task ShowWebUiOverSettingsAsync(CancellationToken cancellationToken)
    {
        ReconcileWebUi();
        await WaitForWebUiAsync(cancellationToken).ConfigureAwait(false);
        await ShowWebUiAsync(_flow, onWatcher: _turnRunning, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// <c>/webui</c>'s pane: on or off, the port, the reach and a tab per address with its QR code and link (the token in them, never in the
    /// transcript but without a pane). Three buttons lead the strip (2026-10-14, the user's ask, <see cref="InfoAction"/>): <c>enabled</c>/<c>disabled</c>
    /// switches <i>Web UI</i>, <c>lan</c>/<c>local</c> <i>WebUI › Reach</i>, and <c>reset</c> makes a new token after a yes (<c>/webui reset</c>);
    /// pressed, the setting is saved, the server starts, stops or restarts on it, and the pane opens again on what changed. Its lines go through
    /// <paramref name="sink"/>; <paramref name="onWatcher"/> (over a reply, later on 2026-10-15) leaves the server's queued notices to the turn
    /// task's act drain, the transcript's one writer under a reply.
    ///
    /// <para><paramref name="stepsAside"/> (2026-12-18, the user's ask: a phone's first message hung behind the very pane it was signed in from): the pane
    /// hands the keys and the loop back when work waits for them (a page's line, a reply's end, a question under the reply), keeps where it stood
    /// (<see cref="_webUiPaneBack"/>) and is opened again there by whoever runs next. Closed by the user it stays closed. Not over <c>/settings</c>, which holds
    /// the loop itself.</para>
    /// </summary>
    private async Task ShowWebUiAsync(INoticeSink sink, bool onWatcher, CancellationToken cancellationToken, bool stepsAside = false)
    {
        var stay = stepsAside ? Interlocked.Exchange(ref _webUiPaneBack, null) : null;
        _webUiPaneReturned = stay is not null;
        if (stay is null)
        {
            await RetryWebUiAsync(cancellationToken).ConfigureAwait(false);   // opened by the user, never as it comes back by itself
        }

        // One visit across the passes and the reset question (2026-12-20, the user's ask: reset dropped the tall pane to a short yes/no and its answer
        // threw it back up): the question opens at the pane's height, and a closed pane stays drawn while a notice is written, Tailscale is asked or the
        // server restarts, so no frame of the bare input line shows between. Over /settings (Alt+W) the hold keeps /settings too and hands it back at its
        // own height as it ends. Closing the pane, or its stepping aside, ends it.
        using var held = _pane.HoldVisit(keepShown: true);
        try
        {
            await ShowWebUiPassesAsync(sink, onWatcher, stepsAside, stay, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _webUiPaneReturned = false;
        }
    }

    /// <summary><see cref="ShowWebUiAsync"/>'s passes: the pane opened again after each button, until the user closes it or it steps aside.</summary>
    private async Task ShowWebUiPassesAsync(INoticeSink sink, bool onWatcher, bool stepsAside, WebUiStay? stay, CancellationToken cancellationToken)
    {
        // The shown tab by its title (2026-10-31): the HTTPS tab can come or go between two passes, so an index would land on another address.
        string? shownTitle = stay?.Tab;
        while (true)
        {
            var effective = _effective();
            var audience = WebUiReach.Resolve(effective);
            // What the address rests on, read before the ask (2026-12-19: read as the pane stepped aside, a server that came up meanwhile passed for the one
            // the ask was made under, and the pane came back on an address of the old port).
            bool askedServing = _webUiController.Serving;
            int askedPort = _webUiController.Port;
            // A pane coming back keeps the HTTPS address it had (2026-12-18), sparing Tailscale's ask at every message, while what it rests on stands.
            var state = stay is not null && stay.Holds(effective, _webUiController) ? stay.Https : await WebUiHttpsAsync(effective, cancellationToken, setup: _pane.Enabled).ConfigureAwait(false);
            stay = null;
            var (https, serveHint) = (state.Https, state.ServeHint);
            bool once = WebUiText.OnceOnly(https, audience);
            var links = WebUiLinksNow(https, audience, fresh: false);
            bool serving = _webUiController.Serving;
            // The Set up HTTPS tab (2026-12-23), after the addresses it is about: none listed, no tab.
            var setup = links.Count > 0 ? state.Setup : null;
            int port = serving ? _webUiController.Port : effective.WebUiPort;
            // One set of status lines a pass (2026-11-01, the review's P8-4), for the plain lines and every tab.
            var statusLines = WebUiText.StatusLines(effective.WebUi, serving, port, audience, https, serveHint, _webUiController.Problem,
                _pane.Enabled, setup is not null, links.Any(l => l.Kind == WebUiLinkKind.Tailscale));
            var lines = WebUiText.PaneLines(statusLines, serving, audience, links, https);
            if (!_pane.Enabled)
            {
                foreach (string line in lines.Where(l => l.Length > 0))
                {
                    sink.Notice(line);
                }

                return;
            }

            // The pane's buttons (2026-10-14, the user's ask): after the address tabs since 2026-12-06 (the user's call: one rule for every pane, the
            // tabs first; ahead of them until then): 📱 Web UI │ 192.168.1.217 · … │ enabled │ lan │ reset │ copy, copy there while an address is listed.
            InfoAction[] buttons =
            [
                new(WebUiText.EnabledButton(effective.WebUi), WebUiText.EnabledKey, WebUiText.EnabledWord) { Lit = effective.WebUi },
                new(WebUiText.ReachButton(audience), WebUiText.ReachKey, WebUiText.ReachWord),
                new(WebUiText.ResetButton, WebUiText.ResetKey, WebUiText.ResetWord),
                .. (links.Count == 0 ? Array.Empty<InfoAction>() : new[] { new InfoAction(WebUiText.CopyButton, WebUiText.CopyKey, WebUiText.CopyWord) }),
                // Tailscale asked again (2026-12-23), while the setup tab stands and there is something to ask.
                .. (setup is null || _tailscaleServe is null ? Array.Empty<InfoAction>() : new[] { new InfoAction(WebUiText.CheckButton, WebUiText.CheckKey, WebUiText.CheckWord) }),
            ];
            IReadOnlyList<InfoTab> tabs;
            if (links.Count == 0)
            {
                string text = string.Join("\n", lines);
                tabs = [new InfoTab(WebUiText.PaneTitle, () => new Spectre.Console.Text(text))];
            }
            else
            {
                // One tab per address (2026-10-14, the user's ask): its QR code for the phone's camera, then the link itself; Tailscale's
                // headed by its note (later that day, the user's ask).
                string status = string.Join("\n", statusLines);
                // A double-click on the link opens it on this PC (later on 2026-10-15, the user's ask), as /webui browser does, at that tab's host;
                // on the QR code too since 2026-10-20 (OpenLinkLine). The localhost tab has no QR code (2026-11-08, the user's call): a phone that
                // scans it opens its own localhost.
                tabs = [.. links.Select(link => new InfoTab(WebUiText.LinkTabTitle(link), () =>
                {
                    bool qr = !WebUiText.IsLocalhostTab(link);
                    var text = new Spectre.Console.Text(WebUiText.LinkTabText(status, link.Kind, https, audience));
                    string warning = once && link.Kind == WebUiLinkKind.Https ? WebUiText.OnceLinkPaneNote : qr ? WebUiText.TokenWarning : WebUiText.LinkTokenWarning;
                    // The text's last line break is the blank row before the link where no code stands between (review P3-2).
                    var rest = new Spectre.Console.Text((qr ? "\n" : "") + link.Url + "\n\n" + warning + "\n" + (qr ? WebUiText.LinkOpenHint : WebUiText.LinkOnlyOpenHint));
                    return qr ? new Spectre.Console.Rows(text, QrOrNote(link.Url), rest) : new Spectre.Console.Rows(text, rest);
                })
                {
                    LineDoubleClicked = text => OpenLinkLine(link, once, text, sink),
                })];
                if (setup is { } far)
                {
                    string steps = WebUiText.SetupTabText(far, state.ServePort, port, OperatingSystem.IsMacOS());
                    tabs = [.. tabs, new InfoTab(WebUiText.SetupTabTitle, () => new Spectre.Console.Text(steps)) { LineDoubleClicked = text => OpenTailscaleDownload(text, sink) }];
                }
            }

            int shownTab = 0;
            for (int i = 0; i < tabs.Count; i++)
            {
                if (tabs[i].Title == shownTitle)
                {
                    shownTab = i;
                    break;
                }
            }

            if (!stepsAside)
            {
                await _info.ShowAsync(WebUiText.PaneTitle, tabs, shownTab, cancellationToken, buttons).ConfigureAwait(false);
            }
            else
            {
                using var aside = ArmWebUiPane(onWatcher);
                try
                {
                    bool shown = !aside.IsCancellationRequested;   // work already waiting: aside at once, nothing drawn
                    if (shown)
                    {
                        using var read = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, aside.Token);
                        await _info.ShowAsync(WebUiText.PaneTitle, tabs, shownTab, read.Token, buttons).ConfigureAwait(false);
                    }

                    if (aside.IsCancellationRequested && (!shown || _info.CutShort))
                    {
                        int at = shown ? _info.LastTab : shownTab;
                        Volatile.Write(ref _webUiPaneBack, new WebUiStay(at < tabs.Count ? tabs[at].Title : null, state, askedPort, effective.WebUiHttpsAddress, askedServing));
                        return;
                    }
                }
                finally
                {
                    DisarmWebUiPane(onWatcher);
                }
            }

            if (!_info.CutShort)
            {
                _timers.Acknowledge();   // a key of the user's (2026-12-19): opened again by the app, the pane has no typed line of its own to silence a timer
            }

            shownTab = _info.LastTab;
            shownTitle = shownTab < tabs.Count ? tabs[shownTab].Title : null;
            switch (_info.Pressed?.Key)
            {
                case WebUiText.CopyKey:
                    // The shown tab's link (later on 2026-10-15, the user's ask), as /webui copy's; the pane opens again on the same tab.
                    // A one-time HTTPS link copied is a fresh one (2026-11-02, review P12-5), so the QR's code stays for the phone.
                    if (shownTab < links.Count)
                    {
                        bool copyOnce = once && links[shownTab].Kind == WebUiLinkKind.Https;
                        string? url = copyOnce ? WebUiHttpsLink(https, audience, fresh: true) : links[shownTab].Url;
                        sink.Notice(url is not null && _copy(url) ? copyOnce ? WebUiText.OnceCopiedNotice : WebUiText.CopiedNoticeFor(links[shownTab]) : WebUiText.CopyFailedError);
                    }
                    else if (setup is not null)
                    {
                        // The setup tab, the one after the links: its command (2026-12-23). Shown and copied, never run by the app.
                        sink.Notice(_copy(WebUiText.SetupCommand(state.ServePort, port)) ? WebUiText.SetupCopiedNotice : WebUiText.CopyFailedError);
                    }

                    continue;
                case WebUiText.CheckKey:
                    // Asked again by the pass itself; an address found drops this tab, so the pane opens on the first, the HTTPS one.
                    continue;
                case WebUiText.EnabledKey:
                    bool on = !effective.WebUi;
                    bool voiceBefore = WebVoiceMode.Wanted(_effective());
                    _settings.Update(d => d.WebUi = on);
                    sink.Notice(SettingsMenu.SavedNotice(SettingsField.WebUi, _settings.Current, _settings.ProfileDirectory));
                    await WebVoiceWantedChangedAsync(voiceBefore, cancellationToken).ConfigureAwait(false);
                    break;
                case WebUiText.ReachKey:
                    string next = WebUiReach.Name(audience == WebUiAudience.Local ? WebUiAudience.LocalAreaNetwork : WebUiAudience.Local);
                    _settings.Update(d => d.WebUiReach = next);
                    sink.Notice(SettingsMenu.SavedNotice(SettingsField.WebUiReach, _settings.Current, _settings.ProfileDirectory));
                    break;
                case WebUiText.ResetKey:
                    // A no keeps the token and the server as they are; the pane opens again either way, unless a chord closed the question (2026-12-20:
                    // under the visit's hold its dismissal outlives the close, so the chord runs once everything is closed, /webui not opened again first).
                    if (!await ResetWebUiTokenAsync(sink, cancellationToken).ConfigureAwait(false))
                    {
                        if (_pane.DismissedByChord)
                        {
                            return;
                        }

                        continue;
                    }

                    break;
                default:
                    return;
            }

            // The start, stop or restart before the pane opens again, so its tabs are the addresses served now.
            var wanted = WebUiWantedNow();
            _webUiAsked = wanted;
            await ReconcileWebUiQuietlyAsync(wanted).ConfigureAwait(false);
            if (!onWatcher)
            {
                PrintWebNotices();
            }
        }
    }

    // ── The pane steps aside and comes back (2026-12-18, the user's ask: the page's chat froze while /webui's pane was open) ──

    /// <summary>Where a <c>/webui</c> pane that stepped aside stood: its tab, and its HTTPS address with what that rests on.</summary>
    private sealed record WebUiStay(string? Tab, WebUiHttpsState Https, int Port, string? Address, bool Serving)
    {
        public bool Holds(AppSettingsData effective, WebUiController controller) =>
            Serving == controller.Serving && Port == controller.Port && string.Equals(Address, effective.WebUiHttpsAddress, StringComparison.Ordinal);
    }

    // The stay to come back to: written as the pane steps aside, taken as it opens again (the idle loop, or the next reply's first pane). Never set by a pane the user closed.
    private WebUiStay? _webUiPaneBack;

    // The open pane's own signal to step aside; null with none open that can. Cancelled off other threads (a page's line, a question asked under the reply).
    private CancellationTokenSource? _webUiPaneAside;

    // The running watch is over (EndWatchAsync): a fresh one per watch (BeginReplyRun). Not _replyEnded, which never fires under a botchat or a load.
    private CancellationTokenSource _watchOver = new();

    // Whether the open pane came back by itself: PaneOpening records none of its opens.
    private volatile bool _webUiPaneReturned;

    // What a pane coming back under the running watch is run with: the turn it may cancel (through a chord) and the panes' close token.
    private (CancellationTokenSource Cts, CancellationToken PaneToken) _webUiPaneReturns;

    /// <summary>
    /// The open pane's signal, armed before its read (and again at each pass): at the idle line it is the line's own alert, so whatever ends an idle read
    /// steps the pane aside; under a watch it follows the watch's end, and <see cref="StepWebUiPaneAside"/> fires it for a question. Work that came before the
    /// arm fires it at once.
    /// </summary>
    private CancellationTokenSource ArmWebUiPane(bool onWatcher)
    {
        var aside = onWatcher ? CancellationTokenSource.CreateLinkedTokenSource(_watchOver.Token) : new CancellationTokenSource();
        Volatile.Write(ref _webUiPaneAside, aside);
        if (!onWatcher)
        {
            Volatile.Write(ref _alertSignal, aside);
        }

        if (onWatcher ? _keys.PaneAskWaits : IdleWorkWaits)
        {
            aside.Cancel();
        }

        return aside;
    }

    private void DisarmWebUiPane(bool onWatcher)
    {
        Volatile.Write(ref _webUiPaneAside, null);
        if (!onWatcher)
        {
            Volatile.Write(ref _alertSignal, null);
        }
    }

    /// <summary>The open <c>/webui</c> pane, if one can, steps aside now; false with none. From any thread.</summary>
    private bool StepWebUiPaneAside()
    {
        if (Volatile.Read(ref _webUiPaneAside) is not { } aside)
        {
            return false;
        }

        VoiceSession.SafeCancel(aside);
        return true;
    }

    /// <summary>The pane that stepped aside, as the first phase of the watch starting now; null when none did.</summary>
    private Func<Task>? WebUiPaneReturn() => _pane.Enabled && Volatile.Read(ref _webUiPaneBack) is not null ? ReturnWebUiPaneAsync : null;

    /// <summary>
    /// The pane again, on the watcher, through <see cref="PanePhaseAsync"/> as a typed <c>/webui</c> is: another pane a chord or a double-click off it names opens
    /// in its place, and a chord that names none is offered as the live row's is.
    /// </summary>
    private async Task ReturnWebUiPaneAsync()
    {
        if (Volatile.Read(ref _webUiPaneBack) is null)
        {
            return;   // opened again by hand meanwhile
        }

        var (cts, paneToken) = _webUiPaneReturns;
        if ((await PanePhaseAsync(SlashCommand.WebUi, "", typed: false, paneToken).ConfigureAwait(false)).Chord is { } chord)
        {
            await OnMidTurnLineAsync(KeySource.ChordLine(chord), cts, paneToken).ConfigureAwait(false);
        }
    }

    /// <summary>A pane that stepped aside for a question under the reply is queued behind it; at the watch's end it waits for the idle line or the next reply.</summary>
    private void WebUiPaneAfterAsk()
    {
        if (Volatile.Read(ref _webUiPaneBack) is not null && !_watchOver.IsCancellationRequested)
        {
            _ = _keys.RequestPaneAsync(ReturnWebUiPaneAsync, ownPane: true);
        }
    }

    /// <summary>For the tests: whether a <c>/webui</c> pane that can step aside is open.</summary>
    internal bool WebUiPaneOpenForTests => Volatile.Read(ref _webUiPaneAside) is not null;

    /// <summary>For the tests: the open pane's title; null with none open.</summary>
    internal string? OpenPaneTitleForTests => _menuPane.OpenTitle ?? _info.OpenTitle;

    /// <summary>For the tests: the session the fake server drives.</summary>
    internal WebUiSession WebUiSessionForTests => _webUi;

    /// <summary>For the tests: the PC's ↑ history, which the page's lines join as the page sends them (2026-10-16).</summary>
    internal IReadOnlyList<string> InputHistoryForTests => _input.History;

    /// <summary>For the tests: a line added to the ↑ history as a spoken one is (2026-10-16: a paste's token, which a test can't type).</summary>
    internal void RememberForTests(string line) => _input.Remember(line);
}

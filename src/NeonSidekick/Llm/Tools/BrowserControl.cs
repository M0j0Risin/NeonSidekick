using System.Globalization;
using System.Text;
using NeonSidekick.Diagnostics;
using NeonSidekick.Files;
using NeonSidekick.Viewer;
using NeonSidekick.Web;

namespace NeonSidekick.Llm.Tools;

/// <summary>
/// What the screen gives the Browser window's driving (2026-12-09, the twinkling-stream plan's Items #1 to #4): the driver, the gate, and the asks.
/// Each ask answers null to go on, else the refusal the tool answers with.
/// </summary>
public sealed class BrowserControlHooks
{
    public required IBrowserDriver Driver { get; init; }

    /// <summary>The gate a drive runs under (<see cref="BrowserDriveGate"/>): the page's own loads.</summary>
    public required Func<BrowserDriveGate> Gate { get; init; }

    /// <summary>A page the model loads itself (<c>open_url</c>, a link a click follows): the network mode, a local page's ask (Item #2).</summary>
    public required Func<Uri, CancellationToken, Task<string?>> Admit { get; init; }

    /// <summary>Opens the model's page in the window (without taking the keyboard); why it can't now (a bot check waiting), else null.</summary>
    public required Func<Uri, string?> Open { get; init; }

    /// <summary>The user's own page (Item #3): may the model see and use it? The host.</summary>
    public required Func<Uri, CancellationToken, Task<string?>> UserPage { get; init; }

    /// <summary>
    /// The first act on a host for the session (a click, a key, typing): the page, and the act in the question's words with its target
    /// (<see cref="BrowserControlText.ClickWhat"/>, 2026-12-23): the user's question alone, never the log.
    /// </summary>
    public required Func<Uri, string, CancellationToken, Task<string?>> Act { get; init; }

    /// <summary>Typing into a password or card field, asked every time: the page, the field's kind, and its name (the question's alone, never the log's).</summary>
    public required Func<Uri, string, string, CancellationToken, Task<string?>> Secret { get; init; }

    /// <summary>
    /// <c>browser_fetch</c>'s first read of a site (2026-12-23, Item #11): the page, and the address in the question's words. Apart from
    /// <see cref="Act"/>: neither covers the other.
    /// </summary>
    public required Func<Uri, string, CancellationToken, Task<string?>> Fetch { get; init; }

    /// <summary>
    /// A recorded answer from another site than the page's (2026-12-24, the review's #11), before <c>browser_response</c> shows it: its address by the
    /// network mode, one on this machine or the LAN asked about. Null to show it.
    /// </summary>
    public required Func<Uri, CancellationToken, Task<string?>> Response { get; init; }

    /// <summary>A screenshot saved as the screen's are (in a private conversation, a temp file, Item #4): the attachment, or null with why in the log.</summary>
    public required Func<BrowserShot, CancellationToken, Task<ImageAttachment?>> SaveShot { get; init; }

    /// <summary>Why the window can't be driven now (a bot check waiting in it), else null.</summary>
    public required Func<string?> Unavailable { get; init; }

    public required TimeProvider Time { get; init; }

    /// <summary>
    /// The app's own addresses read again before a drive begins (2026-12-10, review #62: the Web UI's HTTPS address and Tailscale Serve's are found
    /// by asking, which <see cref="BrowserControl.OwnPage"/> can't do). Null: nothing to refresh.
    /// </summary>
    public Func<CancellationToken, Task>? RefreshOwnPages { get; init; }

    /// <summary>
    /// An open over a page the user took over (2026-12-23, the drive plan's Item #6): that page, then the one to open. What they typed there may be
    /// lost, so it asks whatever the session allows for the site.
    /// </summary>
    public required Func<Uri, Uri, CancellationToken, Task<string?>> OverKept { get; init; }

    /// <summary>The user ended the drive in the window (<see cref="IBrowserDriver.Stopped"/>), once this has noted it: on the window's thread, so it returns at once.</summary>
    public Action<BrowserDriveStop>? Stopped { get; init; }
}

/// <summary>
/// The model driving the Browser window (2026-12-09, the twinkling-stream plan's Item #1): what each <c>browser_*</c> tool does, over
/// <see cref="IBrowserDriver"/>. A call first makes sure a drive is on (on the page the window shows), the page is the model's or the user let it
/// see theirs (Item #3), no bot check shows and it isn't one of the app's own pages. An act finds its element again by number and fingerprint, asks
/// what its host needs asked, sends trusted input, waits for the page to settle (<see cref="BrowserSettle"/>) and answers with the page as it is
/// now. Every answer that carries the page starts with <see cref="BrowserControlText.PageMarker"/> (Item #4). Typed text and element names never
/// reach the log.
/// <para>
/// Since 2026-12-10 (the review of the last ten commits): an element is read without touching the page, the act asked about, and only then found
/// again, scrolled to, focused and its place read (review #22, #35); a number no list gave is refused (review #65); the input goes only while the
/// page is on the site and the load read before the ask (review #34); the act's target is let through once (review #3, #33); the act's window
/// closes when its settle ends (review #7); the settled page is checked as a call's first page is before it is shown (review #1); a key or typing
/// that went partly says so (review #61).
/// </para>
/// <para>
/// Since 2026-12-23 (the drive plan): what an act is about to touch is ringed while the user is asked and for a moment before it
/// (<see cref="IBrowserDriver.Mark"/>), and found once more after that moment, so the pause can't land it on something that moved. <i>Take over</i>,
/// or the window closed mid-drive, holds until the turn's end (<see cref="End"/>): every call is refused, an open question closes, and a call under
/// way answers what it had done and that the user took the window (<see cref="RunAsync"/>).
/// </para>
/// </summary>
public sealed class BrowserControl
{
    /// <summary>The widest screenshot sent.</summary>
    public const int ShotWidth = 1280;

    /// <summary>How long the ring shows before a click or typing.</summary>
    public static readonly TimeSpan RingPause = TimeSpan.FromMilliseconds(250);

    /// <summary>How often a ring held through a question is put back where its element is: the user may scroll the page meanwhile.</summary>
    public static readonly TimeSpan RingFollow = TimeSpan.FromMilliseconds(400);

    /// <summary>The least time between two reads of a site (<c>browser_fetch</c>).</summary>
    public static readonly TimeSpan FetchPause = TimeSpan.FromSeconds(1);

    private static readonly TimeSpan s_fetchLook = TimeSpan.FromMilliseconds(150);

    private readonly BrowserControlHooks _hooks;
    private readonly Lock _gate = new();

    // The last screenshot that was saved: its size and the page it was of (2026-12-10, review #45), so a point is never clicked on another page.
    private (int Width, int Height, string Url, int Navigations)? _lastShot;
    private string _keysUrl = "";
    private Dictionary<int, string> _keys = [];

    // The turn (2026-12-23): on from its first call to End, what the user stopped it with, and the tokens its questions run under, let go at its end
    // alone since the window's own page-load questions go on holding the last call's.
    private bool _turn;
    private string? _stopped;
    private CancellationTokenSource _hold = new();
    private readonly List<CancellationTokenSource> _links = [];
    private bool _ringed;

    // The reads: their number, when the last went, and what it gave, so going on through a long one asks the site once.
    private int _fetches;
    private long _fetchedAt;
    private (string Url, BrowserFetched Read)? _fetched;

    public BrowserControl(BrowserControlHooks hooks)
    {
        _hooks = hooks ?? throw new ArgumentNullException(nameof(hooks));
        _hooks.Driver.Stopped += OnStopped;
    }

    public IBrowserDriver Driver => _hooks.Driver;

    /// <summary>Whether the user took the window over, or closed it, in this turn: the model leaves it alone until the turn's end.</summary>
    public bool Stopped
    {
        get
        {
            lock (_gate)
            {
                return _stopped is not null;
            }
        }
    }

    /// <summary>The turn's end: the drive over, the window the user's, and a take-over's hold lifted.</summary>
    public void End()
    {
        List<CancellationTokenSource> over;
        lock (_gate)
        {
            _turn = false;
            _stopped = null;
            _fetched = null;
            _lastShot = null;   // the page is the user's until the next reply: its points are a new screenshot's (2026-12-24, the review's #14)
            over = [.. _links, _hold];
            _links.Clear();
            _hold = new CancellationTokenSource();
        }

        _hooks.Driver.End();
        foreach (var source in over)
        {
            source.Dispose();
        }
    }

    // On the window's thread: noted before any call can see the drive gone; the questions' cancel runs on the pool's.
    private void OnStopped(BrowserDriveStop how)
    {
        lock (_gate)
        {
            if (!_turn)
            {
                return;   // a click that crossed the turn's end
            }

            _stopped ??= how == BrowserDriveStop.TakenOver ? BrowserControlText.TakenOver : BrowserControlText.ClosedByUser;
            _lastShot = null;
            _ = _hold.CancelAsync();   // begun under the gate, so End can't have let it go
        }

        _hooks.Stopped?.Invoke(how);
    }

    /// <summary>What a call under way has done to the page so far, for an answer the user's take-over cuts short.</summary>
    private sealed class DriveCall
    {
        public string? Did { get; set; }
    }

    /// <summary>
    /// One call (2026-12-23, Item #5): refused while the user has the window; else run under a token their take-over cancels too, so a question open
    /// then closes as if denied; and once they have taken it, whatever the call was going to say gives way to what it had done and that. The turn's
    /// own stop throws on as before.
    /// </summary>
    private async Task<T> RunAsync<T>(Func<DriveCall, CancellationToken, Task<T>> act, CancellationToken cancellationToken) where T : class
    {
        CancellationToken token;
        lock (_gate)
        {
            _turn = true;
            if (_stopped is { } held)
            {
                return (T)(object)held;
            }

            var link = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _hold.Token);
            _links.Add(link);
            token = link.Token;
        }

        var call = new DriveCall();
        T? answer = null;
        try
        {
            answer = await act(call, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && Stopped)
        {
        }
        finally
        {
            Unring();
        }

        string? stopped;
        lock (_gate)
        {
            stopped = _stopped;
        }

        return stopped is null ? answer! : (T)(object)(call.Did is { } did ? UntrustedText.WithNote(did.TrimEnd(' ', ';', '.') + ".\n" + stopped) : stopped);
    }

    // ── The marks (2026-12-23, Item #3) ─────────────────────────────────────

    private void Ring(BrowserTarget? target)
    {
        _ringed = true;
        _hooks.Driver.Mark(new BrowserMark(BrowserMarkKind.Hold, target is { Ok: true } ? target.Box : null));
    }

    // The act went: the ring fades on its own.
    private void Acted(BrowserMarkKind kind = BrowserMarkKind.Act, BrowserTarget? target = null, double? x = null, double? y = null)
    {
        _ringed = false;
        _hooks.Driver.Mark(new BrowserMark(kind, target is { Ok: true } ? target.Box : null, x, y));
    }

    private void Unring()
    {
        if (_ringed)
        {
            _ringed = false;
            _hooks.Driver.Mark(BrowserMark.None);
        }
    }

    /// <summary>The ring on what the act is about to touch, for a moment; false with nothing to ring (then nothing is waited for).</summary>
    private async Task<bool> RingFirstAsync(BrowserTarget target, CancellationToken cancellationToken)
    {
        Ring(target);
        if (target.Box is not { Shows: true })
        {
            return false;
        }

        await Task.Delay(RingPause, _hooks.Time, cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// A question with its target ringed: while it is open the element is looked for again by <paramref name="look"/> now and then, since the page
    /// may move under the ring. The page is left untouched: a target out of view isn't ringed.
    /// </summary>
    private async Task<string?> AskRingedAsync(Task<string?> asking, BrowserTarget? target, string look, CancellationToken cancellationToken)
    {
        var box = target?.Box;
        while (!asking.IsCompleted)
        {
            using var asked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            if (await Task.WhenAny(asking, Task.Delay(RingFollow, _hooks.Time, asked.Token)).ConfigureAwait(false) == asking || cancellationToken.IsCancellationRequested)
            {
                await asked.CancelAsync().ConfigureAwait(false);
                break;
            }

            try
            {
                var now = BrowserElements.ParseTarget(await _hooks.Driver.EvaluateAsync(look, cancellationToken).ConfigureAwait(false));
                if (now is not null && now.Box != box)
                {
                    box = now.Box;
                    Ring(now);
                }
            }
            catch (OperationCanceledException)
            {
                break;   // the question itself says how it ended
            }
        }

        return await asking.ConfigureAwait(false);
    }

    /// <summary>
    /// <c>open_url</c> under <c>browser-control</c> (Item #3): the page judged before anything opens (a refusal or a no opens nothing anywhere),
    /// the drive begun on the model's own open, the page opened without taking the keyboard, then its element list once it settles.
    /// </summary>
    public Task<string> OpenAsync(Uri url, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(url);
        return RunAsync((call, token) => OpenAsync(url, call, token), cancellationToken);
    }

    private async Task<string> OpenAsync(Uri url, DriveCall call, CancellationToken cancellationToken)
    {
        if (_hooks.Unavailable() is { } busy)
        {
            return busy == BrowserText.BotCheckWaiting ? BrowserControlText.CheckWaiting : busy;
        }

        await RefreshOwnPagesAsync(cancellationToken).ConfigureAwait(false);
        if (await _hooks.Admit(url, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return BrowserControlText.NotOpened(url.AbsoluteUri, refused);
        }

        // Over a page the user took over (2026-12-23, Item #6): theirs to lose, so they are asked first.
        if (Uri.TryCreate(_hooks.Driver.KeptPage, UriKind.Absolute, out var kept) && kept.Scheme is "http" or "https")
        {
            if (await _hooks.OverKept(kept!, url, cancellationToken).ConfigureAwait(false) is { } keeping)
            {
                return BrowserControlText.NotOpened(url.AbsoluteUri, keeping);
            }

            // Theirs still until the load over it goes (2026-12-24, the review's #29: released here, a bot check or a failed open left it in the
            // window with nothing guarding it): the window forgets it as the model's own load starts.
        }

        if (_hooks.Unavailable() is { } busyNow)
        {
            // A bot check came while the page was judged (2026-12-10, review #23): nothing begun, nothing opened.
            return busyNow == BrowserText.BotCheckWaiting ? BrowserControlText.CheckWaiting : busyNow;
        }

        if (!await BeginAsync(url).ConfigureAwait(false))
        {
            return BrowserControlText.Closed;
        }

        var before = await _hooks.Driver.StateAsync(cancellationToken).ConfigureAwait(false);
        if (_hooks.Open(url) is { } why)
        {
            _hooks.Driver.CancelOpen();   // the let-through and the page's ownership undone (review #23)
            return BrowserControlText.NotOpened(url.AbsoluteUri, why);
        }

        call.Did = BrowserControlText.Opened(url.AbsoluteUri);
        DiagnosticLog.Info(BrowserControlText.Category, BrowserControlText.AuditOpened(WebUi.WebUiAuth.Redacted(url.AbsoluteUri)));
        var end = await SettleAsync(before?.Navigations ?? 0, cancellationToken).ConfigureAwait(false);
        return await FinishActAsync(_ => BrowserControlText.Opened(url.AbsoluteUri), end, url, cancellationToken).ConfigureAwait(false);
    }

    /// <summary><c>browser_read</c>: the elements in view (or every one with <paramref name="all"/>, from <paramref name="offset"/>), or the page's text.</summary>
    public Task<string> ReadAsync(bool text, bool all, int offset, CancellationToken cancellationToken) =>
        RunAsync((_, token) => ReadCoreAsync(text, all, offset, token), cancellationToken);

    private async Task<string> ReadCoreAsync(bool text, bool all, int offset, CancellationToken cancellationToken)
    {
        var (state, refusal) = await ReadyAsync(cancellationToken).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        Acted();
        if (!text)
        {
            return await ListAnswerAsync(BrowserControlText.Read(UntrustedText.Fenced(state!.Url)), all, offset, cancellationToken, reading: true).ConfigureAwait(false);
        }

        var html = BrowserElements.ParseHtml(await _hooks.Driver.EvaluateAsync(BrowserScripts.Html(), cancellationToken).ConfigureAwait(false));
        if (html is null)
        {
            return BrowserControlText.DialogMaybe;
        }

        // The page as the HTML read it, checked again (2026-12-11, review #28): a load between the state's look and this read is no page to show.
        Uri.TryCreate(html.Url, UriKind.Absolute, out var page);
        if (html.Ours || (page is not null && OwnPage?.Invoke(page) == true))
        {
            return BrowserControlText.Refused(UntrustedText.Fenced(page?.Host ?? html.Url), BrowserControlText.OwnPage);
        }

        if (html.Gate)
        {
            return BrowserControlText.CheckWaiting;
        }

        var converted = HtmlToMarkdown.Convert(html.Html, page);
        var result = new FetchResult(FetchOutcome.Ok, html.Url, html.Url, 200, "text/html", converted, html.Html, WebText.WindowEngine, "", Truncated: false);
        var sb = new StringBuilder(BrowserControlText.Read(UntrustedText.Fenced(html.Url))).Append('\n').Append(WebFetchTool.Format(result, offset));
        await AppendEventsAsync(sb, reading: true, cancellationToken).ConfigureAwait(false);
        return UntrustedText.WithNote(sb.ToString());
    }

    /// <summary><c>browser_screenshot</c>: a picture of what the window shows, saved as a screenshot is; its size, since x and y are its pixels.</summary>
    public Task<object> ScreenshotAsync(CancellationToken cancellationToken) =>
        RunAsync((_, token) => ScreenshotCoreAsync(token), cancellationToken);

    private async Task<object> ScreenshotCoreAsync(CancellationToken cancellationToken)
    {
        var (state, refusal) = await ReadyAsync(cancellationToken).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        Acted();
        if (await _hooks.Driver.ScreenshotAsync(ShotWidth, cancellationToken).ConfigureAwait(false) is not { } shot)
        {
            return BrowserControlText.DialogMaybe;
        }

        // A load while the picture was taken makes it another page's (2026-12-11, review #28): not kept, never shown.
        if (await _hooks.Driver.StateAsync(cancellationToken).ConfigureAwait(false) is not { Closed: false } after
            || !string.Equals(after.Url, state!.Url, StringComparison.Ordinal) || after.Navigations != state.Navigations)
        {
            return BrowserControlText.ShotMoved;
        }

        if (await _hooks.SaveShot(shot, cancellationToken).ConfigureAwait(false) is not { } picture)
        {
            return BrowserControlText.ShotNotSaved;   // review #45: a picture the model never got is no picture to click on
        }

        lock (_gate)
        {
            _lastShot = (shot.Width, shot.Height, state!.Url, state.Navigations);
        }

        string text = BrowserControlText.Shot(shot.Width, shot.Height) + "\nTitle: " + UntrustedText.QuoteOr(state!.Title, "(none)") + "\nURL: " + UntrustedText.Fenced(state.Url);
        return new ToolImageResult(UntrustedText.WithNote(text), [picture]);
    }

    /// <summary><c>browser_log</c> (2026-12-23, Item #10): the page's errors and warnings, or its requests, as recorded while driven.</summary>
    public Task<string> LogAsync(bool requests, string filter, int offset, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        return RunAsync((_, token) => LogCoreAsync(requests, filter, offset, token), cancellationToken);
    }

    private async Task<string> LogCoreAsync(bool requests, string filter, int offset, CancellationToken cancellationToken)
    {
        var (state, refusal) = await ReadyAsync(cancellationToken).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        Acted();
        // What a page never caught is told only by a switch some sites watch for (the spike, 2026-12-23), so it is read where a developer tests their
        // own: this machine and the LAN, by the address alone.
        bool uncaught = !requests && LanPolicy.SpelledLan(new Uri(state!.Url).Host);
        if (await _hooks.Driver.RecordAsync(uncaught, cancellationToken).ConfigureAwait(false) is not { } view)
        {
            return BrowserControlText.DialogMaybe;
        }

        return await SamePageAsync(state!, cancellationToken).ConfigureAwait(false) ? requests
                ? BrowserRecordText.Requests(view, state!.Url, filter, offset)
                : BrowserRecordText.Errors(view, state!.Url, filter, offset, uncaught)
            : BrowserRecordText.Moved;
    }

    // Still the page the checks were about: a load during the read makes what it gave another page's.
    private async Task<bool> SamePageAsync(BrowserDriveState state, CancellationToken cancellationToken) =>
        await _hooks.Driver.StateAsync(cancellationToken).ConfigureAwait(false) is { Closed: false } after
        && string.Equals(after.Url, state.Url, StringComparison.Ordinal) && after.Navigations == state.Navigations;

    /// <summary><c>browser_response</c> (Item #10): the text request <paramref name="request"/> got back.</summary>
    public Task<string> ResponseAsync(int request, int offset, string find, CancellationToken cancellationToken) =>
        RunAsync((_, token) => ResponseCoreAsync(request, offset, find, token), cancellationToken);

    private async Task<string> ResponseCoreAsync(int request, int offset, string find, CancellationToken cancellationToken)
    {
        var (state, refusal) = await ReadyAsync(cancellationToken).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        Acted();
        if (await _hooks.Driver.BodyAsync(request, cancellationToken).ConfigureAwait(false) is not { } body)
        {
            return BrowserControlText.DialogMaybe;
        }

        if (body is { Text: not null, Request: { } from } && await ResponseRefusalAsync(from.Url, new Uri(state!.Url), cancellationToken).ConfigureAwait(false) is { } kept)
        {
            return kept;
        }

        if (!await SamePageAsync(state!, cancellationToken).ConfigureAwait(false))
        {
            return BrowserRecordText.Moved;
        }

        return body is { Text: { } text, Request: { } asked }
            ? BrowserRecordText.Body(BrowserRecordText.ResponseLead(asked), asked.Url, asked.Mime, text, body.Cut, offset, find)
            : UntrustedText.WithNote(BrowserRecordText.NoBody(request, body));
    }

    /// <summary>
    /// Why the answer from <paramref name="address"/> isn't shown (2026-12-24, the review's #11: the page was judged, the address its request went to
    /// never was, so a page could hand the model an answer from the LAN or from the app's own pages); null to show it. The page's own site and what it
    /// made itself (<c>blob:</c>) need no asking.
    /// </summary>
    private async Task<string?> ResponseRefusalAsync(string address, Uri page, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var url))
        {
            return UntrustedText.WithNote(BrowserRecordText.NotShown(ToolRedaction.Address(address), BrowserRecordText.AddressUnread));
        }

        if (url.Scheme == "blob")
        {
            return null;
        }

        string? why = url.Scheme is not ("http" or "https") ? BrowserControlText.NotWeb(url.Scheme)
            : OwnPage?.Invoke(url) == true ? BrowserControlText.OwnPage
            : SameSite(url, page) ? null
            : await _hooks.Response(url, cancellationToken).ConfigureAwait(false);
        return why is null ? null : UntrustedText.WithNote(BrowserRecordText.NotShown(url.Authority.Length > 0 ? url.Authority : url.Scheme + ":", why));
    }

    /// <summary>
    /// <c>browser_fetch</c> (Item #11): a GET of one address of the page's own origin (<see cref="SiteKey"/>, so <c>api.example.com</c> is another site)
    /// from inside the page, asked about once a site in a question of its own. The page's site is checked again as it is sent.
    /// </summary>
    public Task<string> FetchAsync(string url, int offset, string find, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(url);
        return RunAsync((_, token) => FetchCoreAsync(url, offset, find, token), cancellationToken);
    }

    private async Task<string> FetchCoreAsync(string url, int offset, string find, CancellationToken cancellationToken)
    {
        var (state, refusal) = await ReadyAsync(cancellationToken).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        var page = new Uri(state!.Url);
        if (!Uri.TryCreate(page, url, out var target) || target.Scheme is not ("http" or "https") || !SameSite(target, page))
        {
            string site = target is null ? url : target.Host.Length > 0 ? target.GetLeftPart(UriPartial.Authority) : target.Scheme + ":";
            return UntrustedText.WithNote(BrowserRecordText.OtherSite(site, page.GetLeftPart(UriPartial.Authority), _hooks.Driver.Bodies));
        }

        if (target.UserInfo.Length > 0)
        {
            return BrowserRecordText.UrlNeeded;   // a password in the address: the browser refuses it, and the question would show it
        }

        if (OwnPage?.Invoke(target) == true)
        {
            return BrowserControlText.Refused(UntrustedText.Fenced(target.Host), BrowserControlText.OwnPage);
        }

        string address = target.GetComponents(UriComponents.AbsoluteUri & ~UriComponents.Fragment, UriFormat.UriEscaped);
        BrowserFetched? read = null;
        lock (_gate)
        {
            if (offset > 0 && _fetched is { } held && held.Url == address)
            {
                read = held.Read;
            }
        }

        if (read is null)
        {
            if (await _hooks.Fetch(page, target.PathAndQuery, cancellationToken).ConfigureAwait(false) is { } denied)
            {
                return denied;
            }

            Acted();
            read = await ReadSiteAsync(address, page.GetLeftPart(UriPartial.Authority), cancellationToken).ConfigureAwait(false);
            if (read is null)
            {
                return BrowserControlText.DialogMaybe;
            }

            DiagnosticLog.Info(BrowserControlText.Category, BrowserRecordText.AuditFetched(page.Host));
            if (read.Why is not null)
            {
                return UntrustedText.WithNote(BrowserRecordText.NotFetched(read));
            }

            lock (_gate)
            {
                _fetched = (address, read);
            }
        }

        return BrowserRecordText.Body(BrowserRecordText.FetchLead(read.Status, read.Type), read.Url, read.Type, read.Body, read.Cut, offset, find);
    }

    // One read, begun and then asked for until it is in. A stop leaves it: nobody asking, it ends itself in the page.
    private async Task<BrowserFetched?> ReadSiteAsync(string address, string origin, CancellationToken cancellationToken)
    {
        int id;
        TimeSpan wait;
        lock (_gate)
        {
            id = ++_fetches;
            wait = _fetchedAt == 0 ? TimeSpan.Zero : FetchPause - _hooks.Time.GetElapsedTime(_fetchedAt);
        }

        if (wait > TimeSpan.Zero)
        {
            await Task.Delay(wait, _hooks.Time, cancellationToken).ConfigureAwait(false);
        }

        lock (_gate)
        {
            _fetchedAt = _hooks.Time.GetTimestamp();
        }

        var read = BrowserElements.ParseFetched(await _hooks.Driver.EvaluateAsync(BrowserScripts.FetchStart(id, address, origin), cancellationToken).ConfigureAwait(false));
        long begun = _hooks.Time.GetTimestamp();
        while (read is { Pending: true })
        {
            if (_hooks.Time.GetElapsedTime(begun) > TimeSpan.FromMilliseconds(BrowserScripts.FetchMilliseconds + 5000))
            {
                return read with { Pending = false, Why = "late" };
            }

            await Task.Delay(s_fetchLook, _hooks.Time, cancellationToken).ConfigureAwait(false);
            read = BrowserElements.ParseFetched(await _hooks.Driver.EvaluateAsync(BrowserScripts.FetchTake(id), cancellationToken).ConfigureAwait(false));
        }

        return read;
    }

    /// <summary><c>browser_click</c>: element <paramref name="index"/>, or the point (<paramref name="x"/>, <paramref name="y"/>) of the last screenshot.</summary>
    public Task<string> ClickAsync(int? index, double? x, double? y, CancellationToken cancellationToken) =>
        RunAsync((call, token) => ClickAsync(index, x, y, call, token), cancellationToken);

    private async Task<string> ClickAsync(int? index, double? x, double? y, DriveCall call, CancellationToken cancellationToken)
    {
        var (state, refusal) = await ReadyAsync(cancellationToken).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        var page = new Uri(state!.Url);
        int navigations = state.Navigations;
        double fx;
        double fy;
        string what;
        BrowserTarget? clicked = null;
        List<Uri> leads = [];
        if (index is { } n)
        {
            var first = await PrepareAsync(n, cancellationToken).ConfigureAwait(false);
            if (first.Refusal is not null)
            {
                return first.Refusal;
            }

            var t = first.Target!;
            if (t.Field == "file")
            {
                return BrowserControlText.FileField;
            }

            if (t.Disabled)
            {
                return BrowserControlText.Disabled(n);
            }

            Ring(t);

            // Where it goes, judged before the click and let through once (a form's POST would otherwise be judged as the GET the gate re-sends).
            (string? no, leads) = await AdmitTargetsAsync(page, [(t.Href, "get"), (t.Submits ? t.Action : "", t.Method)], cancellationToken).ConfigureAwait(false);
            if (no is not null)
            {
                return no;
            }

            what = BrowserElements.Describe(n, t);
            if (await AskRingedAsync(_hooks.Act(page, BrowserControlText.ClickWhat(t.Role, t.Name), cancellationToken), t, BrowserScripts.Resolve(n, Key(n), touch: false), cancellationToken).ConfigureAwait(false) is { } denied)
            {
                return denied;
            }

            // Found again now the question is answered, scrolled into view, and its place read then (review #35); ringed for a moment there, and
            // found once more after it, the page untouched, since it may have moved meanwhile (2026-12-23).
            BrowserTarget now;
            ForgetShot();   // it may scroll the page: the screenshot's points move (2026-12-24, the review's #24)
            for (bool touch = true; ; touch = false)
            {
                var again = await ResolveAsync(n, Key(n), focus: false, clear: false, touch, cancellationToken).ConfigureAwait(false);
                if (again.Refusal is not null)
                {
                    return again.Refusal;
                }

                now = again.Target!;
                if (now.Disabled)
                {
                    return BrowserControlText.Disabled(n);
                }

                // The same target the question was about (2026-12-13, review #33): a file field now never opens its chooser, and another link or
                // form than the one admitted is listed again, never clicked.
                if (now.Field == "file")
                {
                    return BrowserControlText.FileField;
                }

                if (!SameTarget(t, now))
                {
                    return UntrustedText.WithNote(BrowserControlText.Changed + "\n" + await ListTextAsync(all: false, 0, cancellationToken).ConfigureAwait(false));
                }

                if (now.Covered)
                {
                    return BrowserControlText.Covered(n);
                }

                if (!touch || !await RingFirstAsync(now, cancellationToken).ConfigureAwait(false))
                {
                    break;
                }
            }

            clicked = now;
            (fx, fy) = (now.X, now.Y);
        }
        else if (x is { } px && y is { } py)
        {
            (int Width, int Height, string Url, int Navigations)? shot;
            lock (_gate)
            {
                shot = _lastShot;
            }

            if (shot is not { } size || !string.Equals(size.Url, state.Url, StringComparison.Ordinal) || size.Navigations != navigations)
            {
                return BrowserControlText.NoShot;   // none, or one of another page (review #45)
            }

            if (px < 0 || py < 0 || px > size.Width || py > size.Height || size.Width <= 0 || size.Height <= 0)
            {
                return BrowserControlText.OffShot(size.Width, size.Height);
            }

            (fx, fy) = (px / size.Width, py / size.Height);
            what = "the point " + px.ToString("0", CultureInfo.InvariantCulture) + "," + py.ToString("0", CultureInfo.InvariantCulture);

            // What the point would click, judged as an element's is (2026-12-11, review #18): a file field's chooser never opened, another site's
            // link or a posting form admitted first. Nothing interactive there (a frame's inside): left to the gate.
            if (BrowserElements.ParseTarget(await _hooks.Driver.EvaluateAsync(BrowserScripts.AtPoint(fx, fy), cancellationToken).ConfigureAwait(false)) is not { } there)
            {
                return BrowserControlText.DialogMaybe;
            }

            if (there.Ok)
            {
                if (there.Field == "file")
                {
                    return BrowserControlText.FileField;
                }

                Ring(there);
                (string? no, leads) = await AdmitTargetsAsync(page, [(there.Href, "get"), (there.Submits ? there.Action : "", there.Method)], cancellationToken).ConfigureAwait(false);
                if (no is not null)
                {
                    return no;
                }
            }

            string look = BrowserScripts.AtPoint(fx, fy);
            if (await AskRingedAsync(_hooks.Act(page, there.Ok ? BrowserControlText.ClickWhat(there.Role, there.Name) : BrowserControlText.ClickPoint, cancellationToken), there, look, cancellationToken).ConfigureAwait(false) is { } denied)
            {
                return denied;
            }

            if (there.Ok)
            {
                await RingFirstAsync(there, cancellationToken).ConfigureAwait(false);
            }

            // Read again now the question is answered (2026-12-13, review #33): what is at the point then is what gets clicked.
            if (BrowserElements.ParseTarget(await _hooks.Driver.EvaluateAsync(BrowserScripts.AtPoint(fx, fy), cancellationToken).ConfigureAwait(false)) is not { } after)
            {
                return BrowserControlText.DialogMaybe;
            }

            if (after.Ok && after.Field == "file")
            {
                return BrowserControlText.FileField;
            }

            if (!SameTarget(there, after))
            {
                return BrowserControlText.PointChanged;
            }

            clicked = after;
        }
        else
        {
            return BrowserControlText.ElementOrPoint;
        }

        Arm(leads);
        if (await SendAsync(call, BrowserControlText.MayHave(BrowserControlText.ClickedAct(what, page.Host)), BrowserControlText.Clicked(what, page.Host, ""),
            _hooks.Driver.InputAsync(new BrowserInput(BrowserInputKind.Tap, fx, fy), SiteKey(page), navigations, cancellationToken)).ConfigureAwait(false) is { } failed)
        {
            return await NotSentAsync(failed, cancellationToken).ConfigureAwait(false);
        }

        Acted(target: clicked, x: fx, y: fy);
        DiagnosticLog.Info(BrowserControlText.Category, BrowserControlText.AuditAct("clicked", page.Host));
        var end = await SettleAsync(navigations, cancellationToken).ConfigureAwait(false);
        return await FinishActAsync(where => BrowserControlText.Clicked(what, page.Host, where), end, page, cancellationToken).ConfigureAwait(false);
    }

    /// <summary><c>browser_type</c>: <paramref name="text"/> into element <paramref name="index"/> or the focused field; its contents replaced with <paramref name="clear"/>; Enter after with <paramref name="submit"/>.</summary>
    public Task<string> TypeAsync(string text, int? index, bool clear, bool submit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        return RunAsync((call, token) => TypeAsync(text, index, clear, submit, call, token), cancellationToken);
    }

    private async Task<string> TypeAsync(string text, int? index, bool clear, bool submit, DriveCall call, CancellationToken cancellationToken)
    {
        var (state, refusal) = await ReadyAsync(cancellationToken).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        var page = new Uri(state!.Url);
        int navigations = state.Navigations;
        if (BrowserRemote.Check(new BrowserInput(BrowserInputKind.Text, Text: text), BrowserInputLimits.Model) is { } bad)
        {
            return bad;
        }

        BrowserTarget field;
        string what;
        if (index is { } n)
        {
            var target = await PrepareAsync(n, cancellationToken).ConfigureAwait(false);
            if (target.Refusal is not null)
            {
                return target.Refusal;
            }

            field = target.Target!;
            if (field.Disabled)
            {
                return BrowserControlText.Disabled(n);
            }

            what = BrowserElements.Describe(n, field);
        }
        else
        {
            // Read without selecting anything: the question comes first (review #22).
            if (BrowserElements.ParseFocus(await _hooks.Driver.EvaluateAsync(BrowserScripts.Focused(false), cancellationToken).ConfigureAwait(false)) is not { Ok: true } focused)
            {
                return BrowserControlText.NoFocus;
            }

            field = focused;
            what = "the focused " + UntrustedText.Name(field.Role) + " " + UntrustedText.QuoteOr(field.Name, "(no name)");
        }

        switch (field.Field)
        {
            case "file":
                return BrowserControlText.FileField;
            case "" or "frame":
                return BrowserControlText.NotAField;   // a frame's field can't be seen from here (2026-12-11, review #10)
        }

        Ring(field);
        if (await AskRingedAsync(AskForFieldAsync(page, field.Field, field.Name, BrowserControlText.TypeWhat(field.Role, field.Name), cancellationToken), field,
            index is { } at ? BrowserScripts.Resolve(at, Key(at), touch: false) : BrowserScripts.Focused(false), cancellationToken).ConfigureAwait(false) is { } no)
        {
            return no;
        }

        List<Uri> leads = [];
        if (submit)
        {
            (string? refusedAction, leads) = await AdmitTargetsAsync(page, [(field.Action, field.Method)], cancellationToken).ConfigureAwait(false);
            if (refusedAction is not null)
            {
                return refusedAction;
            }
        }

        ForgetShot();   // the page may scroll to the field (2026-12-24, the review's #24)
        // Scrolled to and ringed for a moment first (2026-12-23); then the field is focused and its contents selected, after the question (review
        // #22), as the last thing before the text goes, so nothing the page does meanwhile can take the focus from it.
        if (index is { } m)
        {
            var asked = field;
            for (bool ring = true; ; ring = false)
            {
                var again = await ResolveAsync(m, Key(m), focus: !ring, clear: clear && !ring, touch: true, cancellationToken).ConfigureAwait(false);
                if (again.Refusal is not null)
                {
                    return again.Refusal;
                }

                field = again.Target!;
                if (field.Disabled)
                {
                    return BrowserControlText.Disabled(m);
                }

                // The field the question was about, as a click's target is held to (2026-12-24, the review's #3): one that became a password field, or
                // moved into another form, meanwhile gets no text.
                if (!SameFocus(asked, field))
                {
                    return UntrustedText.WithNote(BrowserControlText.Changed + "\n" + await ListTextAsync(all: false, 0, cancellationToken).ConfigureAwait(false));
                }

                if (!ring)
                {
                    break;
                }

                await RingFirstAsync(field, cancellationToken).ConfigureAwait(false);
            }
        }
        else
        {
            await RingFirstAsync(field, cancellationToken).ConfigureAwait(false);

            // The focus read again now the questions are answered (2026-12-11, review #3: a focus that moved to a password field while the act's
            // question was open went unasked), its contents selected with clear: another field, or another form, is no field to type into.
            var reread = BrowserElements.ParseFocus(await _hooks.Driver.EvaluateAsync(BrowserScripts.Focused(clear), cancellationToken).ConfigureAwait(false));
            if (!SameFocus(field, reread))
            {
                return BrowserControlText.NoFocus;
            }
        }

        if (await SendAsync(call, BrowserControlText.MayHave(BrowserControlText.TypedAct(text.Length, what)), BrowserControlText.Typed(text.Length, what, submitted: false),
            _hooks.Driver.InputAsync(new BrowserInput(BrowserInputKind.Text, Text: text), SiteKey(page), navigations, cancellationToken)).ConfigureAwait(false) is { } failed)
        {
            return await NotSentAsync(failed, cancellationToken).ConfigureAwait(false);
        }

        Acted(target: field);
        if (submit)
        {
            Arm(leads);
        }

        string? enterFailed = submit
            ? await SendAsync(call, BrowserControlText.TypedMaybeSubmitted(text.Length, what), BrowserControlText.Typed(text.Length, what, submitted: true),
                _hooks.Driver.InputAsync(new BrowserInput(BrowserInputKind.Key, Key: "Enter"), SiteKey(page), navigations, cancellationToken)).ConfigureAwait(false)
            : null;
        DiagnosticLog.Info(BrowserControlText.Category, BrowserControlText.AuditTyped(text.Length, page.Host));
        var end = await SettleAsync(navigations, cancellationToken).ConfigureAwait(false);
        string answer = await FinishActAsync(where => BrowserControlText.Typed(text.Length, what, submit && enterFailed is null) + where, end, page, cancellationToken).ConfigureAwait(false);
        return enterFailed is null ? answer : UntrustedText.BeforeNote(answer, BrowserControlText.RestNotSent(enterFailed));
    }

    /// <summary><c>browser_key</c>: one of <see cref="BrowserRemote.ModelKeys"/>, <paramref name="times"/> times.</summary>
    public Task<string> KeyAsync(string name, int times, CancellationToken cancellationToken) =>
        RunAsync((call, token) => KeyAsync(name, times, call, token), cancellationToken);

    private async Task<string> KeyAsync(string name, int times, DriveCall call, CancellationToken cancellationToken)
    {
        if (BrowserRemote.ModelKey(name) is not { } key)
        {
            return BrowserText.RemoteNoSuchModelKey;
        }

        var (state, refusal) = await ReadyAsync(cancellationToken).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        var page = new Uri(state!.Url);
        int navigations = state.Navigations;

        // The focused field decides the question, as typing's does (2026-12-10, review #56): a key that edits or submits a password or card field
        // asks every time; a file field's chooser is never opened.
        var focused = BrowserElements.ParseFocus(await _hooks.Driver.EvaluateAsync(BrowserScripts.Focused(false), cancellationToken).ConfigureAwait(false));
        string field = focused is { Ok: true } f ? f.Field : "";
        bool edits = key is "Enter" or "Space" or "Backspace" or "Delete";
        if (field == "file" && key is "Enter" or "Space")
        {
            return BrowserControlText.FileField;
        }

        Ring(focused);
        if (await AskRingedAsync(AskForFieldAsync(page, edits ? field : "", focused?.Name ?? "",
            focused is { Ok: true } on ? BrowserControlText.PressWhat(key, times, on.Role, on.Name) : BrowserControlText.PressWhat(key, times), cancellationToken),
            focused, BrowserScripts.Focused(false), cancellationToken).ConfigureAwait(false) is { } denied)
        {
            return denied;
        }

        // Enter submits a form, and so does Space on its submit button (2026-12-11, review #29).
        List<Uri> leads = [];
        if (focused is { Ok: true } form && (key == "Enter" || (key == "Space" && form.Submits)))
        {
            (string? refusedAction, leads) = await AdmitTargetsAsync(page, [(form.Action, form.Method)], cancellationToken).ConfigureAwait(false);
            if (refusedAction is not null)
            {
                return refusedAction;
            }
        }

        // The focus read again now the questions are answered (review #3): a key that edits or submits goes only to the field they were about.
        if (edits && !SameFocus(focused, BrowserElements.ParseFocus(await _hooks.Driver.EvaluateAsync(BrowserScripts.Focused(false), cancellationToken).ConfigureAwait(false))))
        {
            return BrowserControlText.FocusMoved;
        }

        ForgetShot();   // a key may scroll (2026-12-24, the review's #24)
        Arm(leads);
        int sent = 0;
        string? failed = null;
        for (int i = 0; i < times; i++)
        {
            failed = await SendAsync(call, BrowserControlText.MayHave(BrowserControlText.PressedAct(key, i + 1)), BrowserControlText.Pressed(key, i + 1, ""),
                _hooks.Driver.InputAsync(new BrowserInput(BrowserInputKind.Key, Key: key), SiteKey(page), navigations, cancellationToken)).ConfigureAwait(false);
            if (failed is not null)
            {
                break;
            }

            sent++;
            if (sent == 1)
            {
                Acted(target: focused);
            }
        }

        if (sent == 0 && failed is not null)
        {
            return await NotSentAsync(failed, cancellationToken).ConfigureAwait(false);
        }

        DiagnosticLog.Info(BrowserControlText.Category, BrowserControlText.AuditAct("pressed " + key, page.Host));
        var end = await SettleAsync(navigations, cancellationToken).ConfigureAwait(false);
        string answer = await FinishActAsync(where => BrowserControlText.Pressed(key, sent, where), end, page, cancellationToken).ConfigureAwait(false);
        return failed is null ? answer : UntrustedText.BeforeNote(answer, BrowserControlText.RestNotSent(failed));
    }

    /// <summary><c>browser_scroll</c>: <paramref name="pages"/> screens up or down, or element <paramref name="index"/> brought into view.</summary>
    public Task<string> ScrollAsync(bool up, int pages, int? index, CancellationToken cancellationToken) =>
        RunAsync((call, token) => ScrollAsync(up, pages, index, call, token), cancellationToken);

    private async Task<string> ScrollAsync(bool up, int pages, int? index, DriveCall call, CancellationToken cancellationToken)
    {
        var (state, refusal) = await ReadyAsync(cancellationToken).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        ForgetShot();   // the screenshot's points are no longer where they were (review #45)
        if (index is { } n)
        {
            if (Key(n) is null)
            {
                return await NotListedAsync(n, cancellationToken).ConfigureAwait(false);
            }

            var target = await ResolveAsync(n, Key(n), focus: false, clear: false, touch: true, cancellationToken).ConfigureAwait(false);
            if (target.Refusal is not null)
            {
                return target.Refusal;
            }

            Acted(target: target.Target);
        }
        else if (BrowserElements.ParseScroll(await _hooks.Driver.EvaluateAsync(BrowserScripts.Scroll((up ? -1 : 1) * pages * 0.85), cancellationToken).ConfigureAwait(false)) is null)
        {
            return BrowserControlText.DialogMaybe;
        }
        else
        {
            Acted(up ? BrowserMarkKind.ScrollUp : BrowserMarkKind.ScrollDown);
        }

        call.Did = BrowserControlText.Scrolled("");
        var end = await SettleAsync((await _hooks.Driver.StateAsync(cancellationToken).ConfigureAwait(false))?.Navigations ?? 0, cancellationToken).ConfigureAwait(false);
        return await FinishActAsync(BrowserControlText.Scrolled, end, new Uri(state!.Url), cancellationToken).ConfigureAwait(false);
    }

    /// <summary><c>browser_back</c>: the window's Back; the page it reaches judged by the drive's gate, and checked before it is shown.</summary>
    public Task<string> BackAsync(CancellationToken cancellationToken) => RunAsync(BackAsync, cancellationToken);

    private async Task<string> BackAsync(DriveCall call, CancellationToken cancellationToken)
    {
        var (state, refusal) = await ReadyAsync(cancellationToken).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        ForgetShot();
        var before = await _hooks.Driver.StateAsync(cancellationToken).ConfigureAwait(false);
        if (await SendAsync(call, BrowserControlText.MayHave("gone back"), BrowserControlText.WentBack(""), _hooks.Driver.BackAsync(cancellationToken)).ConfigureAwait(false) is { } failed)
        {
            _hooks.Driver.EndAct();
            return failed;
        }

        Acted();
        var end = await SettleAsync(before?.Navigations ?? 0, cancellationToken).ConfigureAwait(false);
        return await FinishActAsync(BrowserControlText.WentBack, end, new Uri(state!.Url), cancellationToken).ConfigureAwait(false);
    }

    // ── The shared steps ────────────────────────────────────────────────────

    /// <summary>
    /// A drive begun (<see cref="IBrowserDriver.BeginAsync"/>), never over a take-over (2026-12-25, the review's #17: one that landed between a call's
    /// look for a drive and its begin was undone by it, and the model drove on in the page the user had just taken): looked for before, and again
    /// after, where the drive is let go. Then the call ends as a canceled one, which <see cref="RunAsync"/> answers with who has the window.
    /// </summary>
    private async Task<bool> BeginAsync(Uri? opening)
    {
        if (Stopped)
        {
            throw new OperationCanceledException();
        }

        bool begun = await _hooks.Driver.BeginAsync(_hooks.Gate(), opening).ConfigureAwait(false);
        if (!Stopped)
        {
            return begun;
        }

        if (begun)
        {
            if (opening is not null)
            {
                _hooks.Driver.CancelOpen();
            }

            _hooks.Driver.End();
        }

        throw new OperationCanceledException();
    }

    /// <summary>
    /// A drive on the page the window shows, and the page fit to drive: none open, closed, a bot check, the app's own page, the user's page they
    /// didn't let the model use (a no ends the drive, 2026-12-10, review #7). The state, or the refusal.
    /// </summary>
    private async Task<(BrowserDriveState? State, string? Refusal)> ReadyAsync(CancellationToken cancellationToken)
    {
        if (_hooks.Unavailable() is { } busy)
        {
            return (null, busy == BrowserText.BotCheckWaiting ? BrowserControlText.CheckWaiting : busy);
        }

        if (!_hooks.Driver.Driving)
        {
            await RefreshOwnPagesAsync(cancellationToken).ConfigureAwait(false);
            if (!await BeginAsync(null).ConfigureAwait(false))
            {
                return (null, BrowserControlText.NothingOpen);
            }
        }

        var state = await _hooks.Driver.StateAsync(cancellationToken).ConfigureAwait(false);
        if (state is null)
        {
            return (null, BrowserControlText.NothingOpen);
        }

        if (state.Closed)
        {
            return (null, BrowserControlText.Closed);
        }

        if (!Uri.TryCreate(state.Url, UriKind.Absolute, out var page) || page.Scheme is not ("http" or "https"))
        {
            return (null, BrowserControlText.NothingOpen);
        }

        return await PageRefusalAsync(state, page, cancellationToken).ConfigureAwait(false) is { } refused ? (null, refused) : (state, null);
    }

    /// <summary>
    /// The page's own checks, as a call's first page and an act's settled page get them (2026-12-10, review #1): the app's own page by its address
    /// and by its mark, the user's page asked about (a no ends the drive), a bot check. Null: the model may see and use it.
    /// </summary>
    private async Task<string?> PageRefusalAsync(BrowserDriveState state, Uri page, CancellationToken cancellationToken)
    {
        if (OwnPage?.Invoke(page) == true)
        {
            return BrowserControlText.Refused(UntrustedText.Fenced(page.Host), BrowserControlText.OwnPage);
        }

        if (!state.OpenedByModel && await _hooks.UserPage(page, cancellationToken).ConfigureAwait(false) is { } no)
        {
            _hooks.Driver.End();   // the user's page stays theirs: the drive is over (review #7)
            return no;
        }

        var look = BrowserElements.ParseState(await _hooks.Driver.EvaluateAsync(BrowserScripts.State(), cancellationToken).ConfigureAwait(false));
        if (look is null)
        {
            return BrowserControlText.DialogMaybe;
        }

        if (look.Ours)
        {
            return BrowserControlText.Refused(UntrustedText.Fenced(page.Host), BrowserControlText.OwnPage);
        }

        return look.Gate ? BrowserControlText.CheckWaiting : null;
    }

    /// <summary>Whether an address is one of the app's own pages (the Web UI, its sign-in link, a staged PDF).</summary>
    public Func<Uri, bool>? OwnPage { get; init; }

    private async Task RefreshOwnPagesAsync(CancellationToken cancellationToken)
    {
        if (_hooks.RefreshOwnPages is { } refresh)
        {
            await refresh(cancellationToken).ConfigureAwait(false);
        }
    }

    // The fingerprint a list gave element index, or null for a number no list read gave.
    private string? Key(int index)
    {
        lock (_gate)
        {
            return _keys.TryGetValue(index, out var key) ? key : null;
        }
    }

    private void ForgetShot()
    {
        lock (_gate)
        {
            _lastShot = null;
        }
    }

    /// <summary>
    /// Element <paramref name="index"/> read without touching the page (2026-12-10, review #22, #35, #65): a number no list gave is refused with the
    /// list, since its fingerprint can't be checked; the element's kind, state and targets for the questions. Scrolling, focus and its place come after.
    /// </summary>
    private async Task<(BrowserTarget? Target, string? Refusal)> PrepareAsync(int index, CancellationToken cancellationToken)
    {
        if (Key(index) is not { } key)
        {
            return (null, await NotListedAsync(index, cancellationToken).ConfigureAwait(false));
        }

        return await ResolveAsync(index, key, focus: false, clear: false, touch: false, cancellationToken).ConfigureAwait(false);
    }

    private async Task<string> NotListedAsync(int index, CancellationToken cancellationToken) =>
        UntrustedText.WithNote(BrowserControlText.NotListed(index) + "\n" + await ListTextAsync(all: false, 0, cancellationToken).ConfigureAwait(false));

    private async Task<(BrowserTarget? Target, string? Refusal)> ResolveAsync(int index, string? key, bool focus, bool clear, bool touch, CancellationToken cancellationToken)
    {
        var target = BrowserElements.ParseTarget(await _hooks.Driver.EvaluateAsync(BrowserScripts.Resolve(index, key, focus, clear, touch), cancellationToken).ConfigureAwait(false));
        if (target is null)
        {
            return (null, BrowserControlText.DialogMaybe);
        }

        if (!target.Ok)
        {
            string lead = target.Why == "changed" ? BrowserControlText.Changed : BrowserControlText.NoSuchElement(index);
            return (null, UntrustedText.WithNote(lead + "\n" + await ListTextAsync(all: false, 0, cancellationToken).ConfigureAwait(false)));
        }

        return (target, null);
    }

    /// <summary>
    /// A field's question: a password or card field's every time, any other act's once a site (one rule for typing and keys, review #56); a field
    /// inside a frame is asked about every time too, since what it is can't be seen (2026-12-11, review #10).
    /// </summary>
    private Task<string?> AskForFieldAsync(Uri page, string field, string name, string what, CancellationToken cancellationToken) =>
        field is "password" or "card" or "frame" ? _hooks.Secret(page, field, name, cancellationToken) : _hooks.Act(page, what, cancellationToken);

    /// <summary>
    /// Where an act leads, judged before it (2026-12-10, review #3, #4, #33, #38): another site's link or form, and a form that posts on this one,
    /// go through the network mode and its ask; those it lets through are the leads, armed by <see cref="Arm"/> right before the act's input
    /// (2026-12-11, review #1, #30: armed here, an act its own question then refused left one standing), so the load keeps its POST body and the
    /// question isn't asked twice. A same-site link needs neither. The refusal, or null and the leads.
    /// </summary>
    private async Task<(string? Refusal, List<Uri> Leads)> AdmitTargetsAsync(Uri page, IEnumerable<(string Url, string Method)> targets, CancellationToken cancellationToken)
    {
        var admitted = new List<Uri>();
        foreach (var (next, method) in targets)
        {
            if (!Uri.TryCreate(next, UriKind.Absolute, out var leads) || leads.Scheme is not ("http" or "https"))
            {
                continue;
            }

            bool posts = string.Equals(method, "post", StringComparison.OrdinalIgnoreCase);
            if (SameSite(leads, page) && !posts)
            {
                continue;
            }

            if (await _hooks.Admit(leads, cancellationToken).ConfigureAwait(false) is { } no)
            {
                return (BrowserControlText.Refused(UntrustedText.Fenced(leads.AbsoluteUri), no), []);
            }

            admitted.Add(leads);
        }

        return (null, admitted);
    }

    /// <summary>The act's leads let through once, right before its input: the driver keeps the two in order, so only the act's own load takes them.</summary>
    private void Arm(List<Uri> leads)
    {
        foreach (var lead in leads)
        {
            _hooks.Driver.AdmitOnce(lead);
        }
    }

    /// <summary>
    /// An act given to the driver, and what the call has done said all the while (2026-12-24, the review's #17 and #18: a take-over while the page's
    /// answer was awaited said nothing had been done, though the click had gone): <paramref name="maybe"/> until the driver answers and after a timeout,
    /// <paramref name="done"/> once it went, what was said before when it didn't.
    /// </summary>
    private static async Task<string?> SendAsync(DriveCall call, string maybe, string done, Task<string?> sending)
    {
        string? before = call.Did;
        call.Did = maybe;
        string? failed = await sending.ConfigureAwait(false);
        call.Did = failed is null ? done : failed == BrowserControlText.DialogMaybe ? maybe : before;
        return failed;
    }

    /// <summary>
    /// The same target as before the question (2026-12-13, review #33): found or not alike, and found, the same field kind, link, submit and form,
    /// and since 2026-12-24 (the review's #25) the role and name the question gave: a button that reads <i>Delete</i> now is not the one allowed.
    /// </summary>
    private static bool SameTarget(BrowserTarget before, BrowserTarget now) =>
        before.Ok == now.Ok
        && (!before.Ok || (before.Field == now.Field && before.Href == now.Href && before.Submits == now.Submits && before.Action == now.Action && before.Method == now.Method
            && before.Role == now.Role && before.Name == now.Name));

    /// <summary>The same field as before the questions: of the same kind, role and name, in the same form.</summary>
    private static bool SameFocus(BrowserTarget? before, BrowserTarget? now) =>
        before is not null && now is not null && before.Ok == now.Ok
        && (!before.Ok || (before.Field == now.Field && before.Role == now.Role && before.Name == now.Name && before.Action == now.Action && before.Method == now.Method));

    /// <summary>An input that didn't go: the act's window closed, a page that moved meanwhile listed again (review #34); any other reason as it is.</summary>
    private async Task<string> NotSentAsync(string failed, CancellationToken cancellationToken)
    {
        _hooks.Driver.EndAct();
        return BrowserControlText.Moved(failed) ? await ListAnswerAsync(BrowserControlText.PageMarker + failed, all: false, 0, cancellationToken).ConfigureAwait(false) : failed;
    }

    private async Task<SettleEnd> SettleAsync(int navigationsBefore, CancellationToken cancellationToken) =>
        await BrowserSettle.WaitAsync(async token =>
        {
            var state = await _hooks.Driver.StateAsync(token).ConfigureAwait(false);
            if (state is null || state.Closed)
            {
                return null;
            }

            var look = BrowserElements.ParseState(await _hooks.Driver.EvaluateAsync(BrowserScripts.State(), token).ConfigureAwait(false));
            return look is null ? null : new SettleLook(state.Navigations, state.Loading || look.ReadyState == "loading", look.Dom, state.Pending);
        }, navigationsBefore, _hooks.Time, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// An act's answer once its page settled: the act's window closed (review #7); the page it reached checked as a first page is (review #1) — a
    /// refusal answers what the act did and why the page isn't shown, with no address and no list; else where it went and the list.
    /// </summary>
    private async Task<string> FinishActAsync(Func<string, string> first, SettleEnd end, Uri was, CancellationToken cancellationToken)
    {
        _hooks.Driver.EndAct();
        if (end == SettleEnd.NoAnswer)
        {
            return first("") + "\n" + BrowserControlText.DialogMaybe;
        }

        if (await _hooks.Driver.StateAsync(cancellationToken).ConfigureAwait(false) is { Closed: false } now && Uri.TryCreate(now.Url, UriKind.Absolute, out var reached)
            && reached.Scheme is "http" or "https" && await PageRefusalAsync(now, reached, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return first(BrowserControlText.ReachedNotShown) + "\n" + refused;
        }

        string where = await WhereAsync(end, was, cancellationToken).ConfigureAwait(false);
        return await ListAnswerAsync(first(where), all: false, 0, cancellationToken).ConfigureAwait(false);
    }

    private async Task<string> WhereAsync(SettleEnd end, Uri was, CancellationToken cancellationToken)
    {
        var now = await _hooks.Driver.StateAsync(cancellationToken).ConfigureAwait(false);
        return end switch
        {
            SettleEnd.NoAnswer => "",
            _ when now is { Closed: false } && !string.Equals(now.Url, was.AbsoluteUri, StringComparison.Ordinal) => BrowserControlText.WentTo(UntrustedText.Fenced(now.Url)),
            SettleEnd.TimedOut when now?.Loading == true => BrowserControlText.StillLoading,
            _ => BrowserControlText.Stayed,
        };
    }

    private async Task<string> ListAnswerAsync(string first, bool all, int offset, CancellationToken cancellationToken, bool reading = false)
    {
        var sb = new StringBuilder(first).Append('\n').Append(await ListTextAsync(all, offset, cancellationToken).ConfigureAwait(false));
        await AppendEventsAsync(sb, reading, cancellationToken).ConfigureAwait(false);
        return UntrustedText.WithNote(sb.ToString());
    }

    /// <summary>How long an answer waits for a download the page started (2026-12-31): most are over by then, and a longer one is reported by a later answer.</summary>
    internal static readonly TimeSpan DownloadWait = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan s_downloadLook = TimeSpan.FromMilliseconds(250);

    // The model knows of a download still coming: its next acts don't wait for it, only its reads.
    private bool _downloadTold;

    private readonly List<WebSource> _saved = [];

    /// <summary>The files the last answers named as saved, for the 📥 beside the reply; taken once, by the tool that answers.</summary>
    public WebSource? TakeSaved()
    {
        lock (_gate)
        {
            var saved = WebSource.With(null, [.. _saved]);
            _saved.Clear();
            return saved;
        }
    }

    // The refused loads and the page's downloads, taken once here (review #40: the settle's looks emptied them before an answer could show them).
    private async Task AppendEventsAsync(StringBuilder sb, bool reading, CancellationToken cancellationToken)
    {
        var state = await _hooks.Driver.StateAsync(cancellationToken).ConfigureAwait(false);
        long began = _hooks.Time.GetTimestamp();
        while (state is { Downloading: true } && (reading || !_downloadTold) && _hooks.Time.GetElapsedTime(began) < DownloadWait)
        {
            await Task.Delay(s_downloadLook, _hooks.Time, cancellationToken).ConfigureAwait(false);
            state = await _hooks.Driver.StateAsync(cancellationToken).ConfigureAwait(false);
        }

        _downloadTold = state is { Downloading: true };
        var events = await _hooks.Driver.TakeEventsAsync(cancellationToken).ConfigureAwait(false);
        foreach (string refused in events.Refused)
        {
            sb.Append('\n').Append(BrowserControlText.Refused(UntrustedText.Fenced(refused), "Web › Browser network mode"));
        }

        if (events.Downloads.Count > 0)
        {
            sb.Append('\n').Append(WebText.PageDownloads(events.Downloads));
            if (state is { Closed: false } && Uri.TryCreate(state.Url, UriKind.Absolute, out var page))
            {
                lock (_gate)
                {
                    _saved.AddRange(WebSource.Saved(events.Downloads, WebFetcher.PageKey(page.AbsoluteUri)));
                }
            }
        }
    }

    private async Task<string> ListTextAsync(bool all, int offset, CancellationToken cancellationToken)
    {
        var list = BrowserElements.ParseList(await _hooks.Driver.EvaluateAsync(BrowserScripts.List(all), cancellationToken).ConfigureAwait(false));
        if (list is null)
        {
            return BrowserControlText.DialogMaybe;
        }

        if (list.Ours || list.Gate)
        {
            // Checked before any number is kept (2026-12-11, review #31): the app's own page or a bot check gives the model nothing to act on.
            lock (_gate)
            {
                _keys = [];
                _keysUrl = "";
            }

            return list.Ours ? BrowserControlText.OwnPage : BrowserControlText.CheckWaiting;
        }

        lock (_gate)
        {
            if (!string.Equals(_keysUrl, list.Url, StringComparison.Ordinal))
            {
                _keys = [];
                _keysUrl = list.Url;
            }

            foreach (var item in list.Items)
            {
                _keys[item.Index] = item.Key;
            }
        }

        return BrowserElements.Format(list, all, offset);
    }

    /// <summary>The same site: one origin (a link within a page needs no second judgement).</summary>
    private static bool SameSite(Uri a, Uri b) => string.Equals(SiteKey(a), SiteKey(b), StringComparison.Ordinal);

    /// <summary>
    /// The one key every browser allow set is kept by (2026-12-09, Items #1 to #3): the origin, <c>scheme://host:port</c> with the host in lower
    /// case, so a Session allow on one local dev server never covers another port, nor a site's http service its https one (2026-12-11, review #38).
    /// </summary>
    public static string SiteKey(Uri url)
    {
        ArgumentNullException.ThrowIfNull(url);
        return url.Scheme.ToLowerInvariant() + "://" + url.IdnHost.ToLowerInvariant() + ":" + url.Port.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Whether a top-level load takes the act's one let-through (<see cref="IBrowserDriver.AdmitOnce"/>, 2026-12-11, review #30): only a load to the
    /// admitted site, so another site's load, refused or held, leaves it for the act's own; the act's end clears what's left.
    /// </summary>
    public static bool TakesAdmission(string? once, Uri url) => once is not null && string.Equals(once, SiteKey(url), StringComparison.Ordinal);
}

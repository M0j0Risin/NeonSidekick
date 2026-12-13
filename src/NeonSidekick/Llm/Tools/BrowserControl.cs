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

    /// <summary>The first act on a host for the session (a click, a key, typing): the page, and what the act is.</summary>
    public required Func<Uri, string, CancellationToken, Task<string?>> Act { get; init; }

    /// <summary>Typing into a password or card field, asked every time: the page, and the field's kind.</summary>
    public required Func<Uri, string, CancellationToken, Task<string?>> Secret { get; init; }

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
/// </summary>
public sealed class BrowserControl
{
    /// <summary>The widest screenshot sent.</summary>
    public const int ShotWidth = 1280;

    private readonly BrowserControlHooks _hooks;
    private readonly Lock _gate = new();

    // The last screenshot that was saved: its size and the page it was of (2026-12-10, review #45), so a point is never clicked on another page.
    private (int Width, int Height, string Url, int Navigations)? _lastShot;
    private string _keysUrl = "";
    private Dictionary<int, string> _keys = [];

    public BrowserControl(BrowserControlHooks hooks)
    {
        _hooks = hooks ?? throw new ArgumentNullException(nameof(hooks));
    }

    public IBrowserDriver Driver => _hooks.Driver;

    /// <summary>The turn's end: the drive over, the window the user's.</summary>
    public void End() => _hooks.Driver.End();

    /// <summary>
    /// <c>open_url</c> under <c>browser-control</c> (Item #3): the page judged before anything opens (a refusal or a no opens nothing anywhere),
    /// the drive begun on the model's own open, the page opened without taking the keyboard, then its element list once it settles.
    /// </summary>
    public async Task<string> OpenAsync(Uri url, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (_hooks.Unavailable() is { } busy)
        {
            return busy == BrowserText.BotCheckWaiting ? BrowserControlText.CheckWaiting : busy;
        }

        await RefreshOwnPagesAsync(cancellationToken).ConfigureAwait(false);
        if (await _hooks.Admit(url, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return BrowserControlText.NotOpened(url.AbsoluteUri, refused);
        }

        if (_hooks.Unavailable() is { } busyNow)
        {
            // A bot check came while the page was judged (2026-12-10, review #23): nothing begun, nothing opened.
            return busyNow == BrowserText.BotCheckWaiting ? BrowserControlText.CheckWaiting : busyNow;
        }

        if (!await _hooks.Driver.BeginAsync(_hooks.Gate(), url).ConfigureAwait(false))
        {
            return BrowserControlText.Closed;
        }

        var before = await _hooks.Driver.StateAsync(cancellationToken).ConfigureAwait(false);
        if (_hooks.Open(url) is { } why)
        {
            _hooks.Driver.CancelOpen();   // the let-through and the page's ownership undone (review #23)
            return BrowserControlText.NotOpened(url.AbsoluteUri, why);
        }

        DiagnosticLog.Info(BrowserControlText.Category, BrowserControlText.AuditOpened(WebUi.WebUiAuth.Redacted(url.AbsoluteUri)));
        var end = await SettleAsync(before?.Navigations ?? 0, cancellationToken).ConfigureAwait(false);
        return await FinishActAsync(_ => BrowserControlText.Opened(url.AbsoluteUri), end, url, cancellationToken).ConfigureAwait(false);
    }

    /// <summary><c>browser_read</c>: the elements in view (or every one with <paramref name="all"/>, from <paramref name="offset"/>), or the page's text.</summary>
    public async Task<string> ReadAsync(bool text, bool all, int offset, CancellationToken cancellationToken)
    {
        var (state, refusal) = await ReadyAsync(cancellationToken).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        if (!text)
        {
            return await ListAnswerAsync(BrowserControlText.Read(UntrustedText.Fenced(state!.Url)), all, offset, cancellationToken).ConfigureAwait(false);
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
        return UntrustedText.WithNote(BrowserControlText.Read(UntrustedText.Fenced(html.Url)) + "\n" + WebFetchTool.Format(result, offset));
    }

    /// <summary><c>browser_screenshot</c>: a picture of what the window shows, saved as a screenshot is; its size, since x and y are its pixels.</summary>
    public async Task<object> ScreenshotAsync(CancellationToken cancellationToken)
    {
        var (state, refusal) = await ReadyAsync(cancellationToken).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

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

    /// <summary><c>browser_click</c>: element <paramref name="index"/>, or the point (<paramref name="x"/>, <paramref name="y"/>) of the last screenshot.</summary>
    public async Task<string> ClickAsync(int? index, double? x, double? y, CancellationToken cancellationToken)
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

            // Where it goes, judged before the click and let through once (a form's POST would otherwise be judged as the GET the gate re-sends).
            (string? no, leads) = await AdmitTargetsAsync(page, [(t.Href, "get"), (t.Submits ? t.Action : "", t.Method)], cancellationToken).ConfigureAwait(false);
            if (no is not null)
            {
                return no;
            }

            what = BrowserElements.Describe(n, t);
            if (await _hooks.Act(page, "click", cancellationToken).ConfigureAwait(false) is { } denied)
            {
                return denied;
            }

            // Found again now the question is answered, scrolled into view, and its place read then (review #35).
            var again = await ResolveAsync(n, Key(n), focus: false, clear: false, touch: true, cancellationToken).ConfigureAwait(false);
            if (again.Refusal is not null)
            {
                return again.Refusal;
            }

            var now = again.Target!;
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

                (string? no, leads) = await AdmitTargetsAsync(page, [(there.Href, "get"), (there.Submits ? there.Action : "", there.Method)], cancellationToken).ConfigureAwait(false);
                if (no is not null)
                {
                    return no;
                }
            }

            if (await _hooks.Act(page, "click", cancellationToken).ConfigureAwait(false) is { } denied)
            {
                return denied;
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
        }
        else
        {
            return BrowserControlText.ElementOrPoint;
        }

        Arm(leads);
        if (await _hooks.Driver.InputAsync(new BrowserInput(BrowserInputKind.Tap, fx, fy), SiteKey(page), navigations, cancellationToken).ConfigureAwait(false) is { } failed)
        {
            return await NotSentAsync(failed, cancellationToken).ConfigureAwait(false);
        }

        DiagnosticLog.Info(BrowserControlText.Category, BrowserControlText.AuditAct("clicked", page.Host));
        var end = await SettleAsync(navigations, cancellationToken).ConfigureAwait(false);
        return await FinishActAsync(where => BrowserControlText.Clicked(what, page.Host, where), end, page, cancellationToken).ConfigureAwait(false);
    }

    /// <summary><c>browser_type</c>: <paramref name="text"/> into element <paramref name="index"/> or the focused field; its contents replaced with <paramref name="clear"/>; Enter after with <paramref name="submit"/>.</summary>
    public async Task<string> TypeAsync(string text, int? index, bool clear, bool submit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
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

        if (await AskForFieldAsync(page, field.Field, "type", cancellationToken).ConfigureAwait(false) is { } no)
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

        // Now the field is focused and its contents selected, after the question (review #22).
        if (index is { } m)
        {
            var again = await ResolveAsync(m, Key(m), focus: true, clear, touch: true, cancellationToken).ConfigureAwait(false);
            if (again.Refusal is not null)
            {
                return again.Refusal;
            }

            if (again.Target!.Disabled)
            {
                return BrowserControlText.Disabled(m);
            }
        }
        else
        {
            // The focus read again now the questions are answered (2026-12-11, review #3: a focus that moved to a password field while the act's
            // question was open went unasked), its contents selected with clear: another field, or another form, is no field to type into.
            var reread = BrowserElements.ParseFocus(await _hooks.Driver.EvaluateAsync(BrowserScripts.Focused(clear), cancellationToken).ConfigureAwait(false));
            if (!SameFocus(field, reread))
            {
                return BrowserControlText.NoFocus;
            }
        }

        if (await _hooks.Driver.InputAsync(new BrowserInput(BrowserInputKind.Text, Text: text), SiteKey(page), navigations, cancellationToken).ConfigureAwait(false) is { } failed)
        {
            return await NotSentAsync(failed, cancellationToken).ConfigureAwait(false);
        }

        if (submit)
        {
            Arm(leads);
        }

        string? enterFailed = submit
            ? await _hooks.Driver.InputAsync(new BrowserInput(BrowserInputKind.Key, Key: "Enter"), SiteKey(page), navigations, cancellationToken).ConfigureAwait(false)
            : null;
        DiagnosticLog.Info(BrowserControlText.Category, BrowserControlText.AuditTyped(text.Length, page.Host));
        var end = await SettleAsync(navigations, cancellationToken).ConfigureAwait(false);
        string answer = await FinishActAsync(where => BrowserControlText.Typed(text.Length, what, submit && enterFailed is null) + where, end, page, cancellationToken).ConfigureAwait(false);
        return enterFailed is null ? answer : UntrustedText.BeforeNote(answer, BrowserControlText.RestNotSent(enterFailed));
    }

    /// <summary><c>browser_key</c>: one of <see cref="BrowserRemote.ModelKeys"/>, <paramref name="times"/> times.</summary>
    public async Task<string> KeyAsync(string name, int times, CancellationToken cancellationToken)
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

        if (await AskForFieldAsync(page, edits ? field : "", "press keys", cancellationToken).ConfigureAwait(false) is { } denied)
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

        Arm(leads);
        int sent = 0;
        string? failed = null;
        for (int i = 0; i < times; i++)
        {
            failed = await _hooks.Driver.InputAsync(new BrowserInput(BrowserInputKind.Key, Key: key), SiteKey(page), navigations, cancellationToken).ConfigureAwait(false);
            if (failed is not null)
            {
                break;
            }

            sent++;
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
    public async Task<string> ScrollAsync(bool up, int pages, int? index, CancellationToken cancellationToken)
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
        }
        else if (BrowserElements.ParseScroll(await _hooks.Driver.EvaluateAsync(BrowserScripts.Scroll((up ? -1 : 1) * pages * 0.85), cancellationToken).ConfigureAwait(false)) is null)
        {
            return BrowserControlText.DialogMaybe;
        }

        var end = await SettleAsync((await _hooks.Driver.StateAsync(cancellationToken).ConfigureAwait(false))?.Navigations ?? 0, cancellationToken).ConfigureAwait(false);
        return await FinishActAsync(BrowserControlText.Scrolled, end, new Uri(state!.Url), cancellationToken).ConfigureAwait(false);
    }

    /// <summary><c>browser_back</c>: the window's Back; the page it reaches judged by the drive's gate, and checked before it is shown.</summary>
    public async Task<string> BackAsync(CancellationToken cancellationToken)
    {
        var (state, refusal) = await ReadyAsync(cancellationToken).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        ForgetShot();
        var before = await _hooks.Driver.StateAsync(cancellationToken).ConfigureAwait(false);
        if (await _hooks.Driver.BackAsync(cancellationToken).ConfigureAwait(false) is { } failed)
        {
            _hooks.Driver.EndAct();
            return failed;
        }

        var end = await SettleAsync(before?.Navigations ?? 0, cancellationToken).ConfigureAwait(false);
        return await FinishActAsync(BrowserControlText.WentBack, end, new Uri(state!.Url), cancellationToken).ConfigureAwait(false);
    }

    // ── The shared steps ────────────────────────────────────────────────────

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
            if (!await _hooks.Driver.BeginAsync(_hooks.Gate(), null).ConfigureAwait(false))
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
    private Task<string?> AskForFieldAsync(Uri page, string field, string what, CancellationToken cancellationToken) =>
        field is "password" or "card" or "frame" ? _hooks.Secret(page, field, cancellationToken) : _hooks.Act(page, what, cancellationToken);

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
    /// The same target as before the question (2026-12-13, review #33): found or not alike, and found, the same field kind, link, submit and form.
    /// </summary>
    private static bool SameTarget(BrowserTarget before, BrowserTarget now) =>
        before.Ok == now.Ok
        && (!before.Ok || (before.Field == now.Field && before.Href == now.Href && before.Submits == now.Submits && before.Action == now.Action && before.Method == now.Method));

    /// <summary>The same focused field as before the questions: still focused, of the same kind and role, in the same form.</summary>
    private static bool SameFocus(BrowserTarget? before, BrowserTarget? now) =>
        before is not null && now is not null && before.Ok == now.Ok
        && (!before.Ok || (before.Field == now.Field && before.Role == now.Role && before.Action == now.Action && before.Method == now.Method));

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

    private async Task<string> ListAnswerAsync(string first, bool all, int offset, CancellationToken cancellationToken)
    {
        var sb = new StringBuilder(first).Append('\n').Append(await ListTextAsync(all, offset, cancellationToken).ConfigureAwait(false));
        // The refused loads and cancelled downloads, taken once here (review #40: the settle's looks emptied them before an answer could show them).
        var events = await _hooks.Driver.TakeEventsAsync(cancellationToken).ConfigureAwait(false);
        foreach (string refused in events.Refused)
        {
            sb.Append('\n').Append(BrowserControlText.Refused(UntrustedText.Fenced(refused), "Web › Browser network mode"));
        }

        if (events.DownloadsCancelled > 0)
        {
            sb.Append('\n').Append(BrowserControlText.DownloadsCancelled(events.DownloadsCancelled));
        }

        return UntrustedText.WithNote(sb.ToString());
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

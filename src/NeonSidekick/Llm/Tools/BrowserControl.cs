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
}

/// <summary>
/// The model driving the Browser window (2026-12-09, the twinkling-stream plan's Item #1): what each <c>browser_*</c> tool does, over
/// <see cref="IBrowserDriver"/>. A call first makes sure a drive is on (on the page the window shows), the page is the model's or the user let it
/// see theirs (Item #3), no bot check shows and it isn't one of the app's own pages. An act finds its element again by number and fingerprint, asks
/// what its host needs asked, sends trusted input, waits for the page to settle (<see cref="BrowserSettle"/>) and answers with the page as it is
/// now. Every answer that carries the page starts with <see cref="BrowserControlText.PageMarker"/> (Item #4). Typed text and element names never
/// reach the log.
/// </summary>
public sealed class BrowserControl
{
    /// <summary>The widest screenshot sent.</summary>
    public const int ShotWidth = 1280;

    private readonly BrowserControlHooks _hooks;
    private readonly Lock _gate = new();
    private (int Width, int Height)? _lastShot;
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

        if (await _hooks.Admit(url, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return BrowserControlText.NotOpened(url.AbsoluteUri, refused);
        }

        if (!await _hooks.Driver.BeginAsync(_hooks.Gate(), url).ConfigureAwait(false))
        {
            return BrowserControlText.Closed;
        }

        var before = await _hooks.Driver.StateAsync(cancellationToken).ConfigureAwait(false);
        if (_hooks.Open(url) is { } why)
        {
            return BrowserControlText.NotOpened(url.AbsoluteUri, why);
        }

        DiagnosticLog.Info(BrowserControlText.Category, BrowserControlText.AuditOpened(WebUi.WebUiAuth.Redacted(url.AbsoluteUri)));
        var end = await SettleAsync(before?.Navigations ?? 0, cancellationToken).ConfigureAwait(false);
        return await AnswerAsync(BrowserControlText.Opened(url.AbsoluteUri), end, cancellationToken).ConfigureAwait(false);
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
            return await ListAnswerAsync(BrowserControlText.Read(state!.Url), all, offset, cancellationToken).ConfigureAwait(false);
        }

        var html = BrowserElements.ParseHtml(await _hooks.Driver.EvaluateAsync(BrowserScripts.Html(), cancellationToken).ConfigureAwait(false));
        if (html is null)
        {
            return BrowserControlText.DialogMaybe;
        }

        Uri.TryCreate(html.Url, UriKind.Absolute, out var page);
        var converted = HtmlToMarkdown.Convert(html.Html, page);
        var result = new FetchResult(FetchOutcome.Ok, html.Url, html.Url, 200, "text/html", converted, html.Html, WebText.WindowEngine, "", Truncated: false);
        return UntrustedText.WithNote(BrowserControlText.Read(html.Url) + "\n" + WebFetchTool.Format(result, offset));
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

        lock (_gate)
        {
            _lastShot = (shot.Width, shot.Height);
        }

        if (await _hooks.SaveShot(shot, cancellationToken).ConfigureAwait(false) is not { } picture)
        {
            return BrowserControlText.DialogMaybe;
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
        string host = page.Host;
        double fx;
        double fy;
        string what;
        if (index is { } n)
        {
            var target = await ResolveAsync(n, focus: false, clear: false, cancellationToken).ConfigureAwait(false);
            if (target.Refusal is not null)
            {
                return target.Refusal;
            }

            var t = target.Target!;
            if (t.Field == "file")
            {
                return BrowserControlText.FileField;
            }

            if (t.Disabled)
            {
                return BrowserControlText.Disabled(n);
            }

            if (t.Covered)
            {
                return BrowserControlText.Covered(n);
            }

            // Where it goes, judged before the click (a form's POST would otherwise be judged as the GET the gate sees).
            foreach (string next in new[] { t.Href, t.Action })
            {
                if (Uri.TryCreate(next, UriKind.Absolute, out var leads) && leads.Scheme is "http" or "https" && !SameSite(leads, page)
                    && await _hooks.Admit(leads, cancellationToken).ConfigureAwait(false) is { } no)
                {
                    return BrowserControlText.Refused(UntrustedText.Fenced(leads.AbsoluteUri), no);
                }
            }

            (fx, fy) = (t.X, t.Y);
            what = BrowserElements.Describe(n, t);
        }
        else if (x is { } px && y is { } py)
        {
            (int Width, int Height)? shot;
            lock (_gate)
            {
                shot = _lastShot;
            }

            if (shot is not { } size)
            {
                return BrowserControlText.NoShot;
            }

            if (px < 0 || py < 0 || px > size.Width || py > size.Height || size.Width <= 0 || size.Height <= 0)
            {
                return BrowserControlText.OffShot(size.Width, size.Height);
            }

            (fx, fy) = (px / size.Width, py / size.Height);
            what = "the point " + px.ToString("0", CultureInfo.InvariantCulture) + "," + py.ToString("0", CultureInfo.InvariantCulture);
        }
        else
        {
            return BrowserControlText.ElementOrPoint;
        }

        if (await _hooks.Act(page, "click", cancellationToken).ConfigureAwait(false) is { } denied)
        {
            return denied;
        }

        var before = await _hooks.Driver.StateAsync(cancellationToken).ConfigureAwait(false);
        if (await _hooks.Driver.InputAsync(new BrowserInput(BrowserInputKind.Tap, fx, fy), host, cancellationToken).ConfigureAwait(false) is { } failed)
        {
            return failed;
        }

        DiagnosticLog.Info(BrowserControlText.Category, BrowserControlText.AuditAct("clicked", host));
        var end = await SettleAsync(before?.Navigations ?? 0, cancellationToken).ConfigureAwait(false);
        return await AnswerAsync(BrowserControlText.Clicked(what, host, await WhereAsync(end, page, cancellationToken).ConfigureAwait(false)), end, cancellationToken).ConfigureAwait(false);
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
        string host = page.Host;
        if (BrowserRemote.Check(new BrowserInput(BrowserInputKind.Text, Text: text), BrowserInputLimits.Model) is { } bad)
        {
            return bad;
        }

        BrowserTarget field;
        string what;
        if (index is { } n)
        {
            var target = await ResolveAsync(n, focus: true, clear, cancellationToken).ConfigureAwait(false);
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
            if (BrowserElements.ParseFocus(await _hooks.Driver.EvaluateAsync(BrowserScripts.Focused(clear), cancellationToken).ConfigureAwait(false)) is not { Ok: true } focused)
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
            case "":
                return BrowserControlText.NotAField;
            case "password" or "card":
                if (await _hooks.Secret(page, field.Field, cancellationToken).ConfigureAwait(false) is { } no)
                {
                    return no;
                }

                break;
            default:
                if (await _hooks.Act(page, "type", cancellationToken).ConfigureAwait(false) is { } denied)
                {
                    return denied;
                }

                break;
        }

        if (submit && Uri.TryCreate(field.Action, UriKind.Absolute, out var action) && action.Scheme is "http" or "https" && !SameSite(action, page)
            && await _hooks.Admit(action, cancellationToken).ConfigureAwait(false) is { } refusedAction)
        {
            return BrowserControlText.Refused(UntrustedText.Fenced(action.AbsoluteUri), refusedAction);
        }

        var before = await _hooks.Driver.StateAsync(cancellationToken).ConfigureAwait(false);
        if (await _hooks.Driver.InputAsync(new BrowserInput(BrowserInputKind.Text, Text: text), host, cancellationToken).ConfigureAwait(false) is { } failed)
        {
            return failed;
        }

        if (submit && await _hooks.Driver.InputAsync(new BrowserInput(BrowserInputKind.Key, Key: "Enter"), host, cancellationToken).ConfigureAwait(false) is { } enterFailed)
        {
            return enterFailed;
        }

        DiagnosticLog.Info(BrowserControlText.Category, BrowserControlText.AuditTyped(text.Length, host));
        var end = await SettleAsync(before?.Navigations ?? 0, cancellationToken).ConfigureAwait(false);
        return await AnswerAsync(BrowserControlText.Typed(text.Length, what, submit) + await WhereAsync(end, page, cancellationToken).ConfigureAwait(false), end, cancellationToken).ConfigureAwait(false);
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
        if (await _hooks.Act(page, "press keys", cancellationToken).ConfigureAwait(false) is { } denied)
        {
            return denied;
        }

        var before = await _hooks.Driver.StateAsync(cancellationToken).ConfigureAwait(false);
        for (int i = 0; i < times; i++)
        {
            if (await _hooks.Driver.InputAsync(new BrowserInput(BrowserInputKind.Key, Key: key), page.Host, cancellationToken).ConfigureAwait(false) is { } failed)
            {
                return failed;
            }
        }

        DiagnosticLog.Info(BrowserControlText.Category, BrowserControlText.AuditAct("pressed " + key, page.Host));
        var end = await SettleAsync(before?.Navigations ?? 0, cancellationToken).ConfigureAwait(false);
        return await AnswerAsync(BrowserControlText.Pressed(key, times, await WhereAsync(end, page, cancellationToken).ConfigureAwait(false)), end, cancellationToken).ConfigureAwait(false);
    }

    /// <summary><c>browser_scroll</c>: <paramref name="pages"/> screens up or down, or element <paramref name="index"/> brought into view.</summary>
    public async Task<string> ScrollAsync(bool up, int pages, int? index, CancellationToken cancellationToken)
    {
        var (state, refusal) = await ReadyAsync(cancellationToken).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        if (index is { } n)
        {
            var target = await ResolveAsync(n, focus: false, clear: false, cancellationToken).ConfigureAwait(false);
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
        return await AnswerAsync(BrowserControlText.Scrolled(await WhereAsync(end, new Uri(state!.Url), cancellationToken).ConfigureAwait(false)), end, cancellationToken).ConfigureAwait(false);
    }

    /// <summary><c>browser_back</c>: the window's Back; the page it reaches judged by the drive's gate.</summary>
    public async Task<string> BackAsync(CancellationToken cancellationToken)
    {
        var (state, refusal) = await ReadyAsync(cancellationToken).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        var before = await _hooks.Driver.StateAsync(cancellationToken).ConfigureAwait(false);
        if (await _hooks.Driver.BackAsync(cancellationToken).ConfigureAwait(false) is { } failed)
        {
            return failed;
        }

        var end = await SettleAsync(before?.Navigations ?? 0, cancellationToken).ConfigureAwait(false);
        return await AnswerAsync(BrowserControlText.WentBack(await WhereAsync(end, new Uri(state!.Url), cancellationToken).ConfigureAwait(false)), end, cancellationToken).ConfigureAwait(false);
    }

    // ── The shared steps ────────────────────────────────────────────────────

    /// <summary>
    /// A drive on the page the window shows, and the page fit to drive: none open, closed, a bot check, the app's own page, the user's page they
    /// didn't let the model use. The state, or the refusal.
    /// </summary>
    private async Task<(BrowserDriveState? State, string? Refusal)> ReadyAsync(CancellationToken cancellationToken)
    {
        if (_hooks.Unavailable() is { } busy)
        {
            return (null, busy == BrowserText.BotCheckWaiting ? BrowserControlText.CheckWaiting : busy);
        }

        if (!_hooks.Driver.Driving && !await _hooks.Driver.BeginAsync(_hooks.Gate(), null).ConfigureAwait(false))
        {
            return (null, BrowserControlText.NothingOpen);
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

        if (OwnPage?.Invoke(page) == true)
        {
            return (null, BrowserControlText.Refused(UntrustedText.Fenced(page.Host), BrowserControlText.OwnPage));
        }

        if (!state.OpenedByModel && await _hooks.UserPage(page, cancellationToken).ConfigureAwait(false) is { } no)
        {
            return (null, no);
        }

        var look = BrowserElements.ParseState(await _hooks.Driver.EvaluateAsync(BrowserScripts.State(), cancellationToken).ConfigureAwait(false));
        if (look is null)
        {
            return (null, BrowserControlText.DialogMaybe);
        }

        if (look.Ours)
        {
            return (null, BrowserControlText.Refused(UntrustedText.Fenced(page.Host), BrowserControlText.OwnPage));
        }

        if (look.Gate)
        {
            return (null, BrowserControlText.CheckWaiting);
        }

        return (state, null);
    }

    /// <summary>Whether an address is one of the app's own pages (the Web UI, its sign-in link, a staged PDF).</summary>
    public Func<Uri, bool>? OwnPage { get; init; }

    private async Task<(BrowserTarget? Target, string? Refusal)> ResolveAsync(int index, bool focus, bool clear, CancellationToken cancellationToken)
    {
        string? key;
        lock (_gate)
        {
            key = _keys.TryGetValue(index, out var k) ? k : null;
        }

        var target = BrowserElements.ParseTarget(await _hooks.Driver.EvaluateAsync(BrowserScripts.Resolve(index, key, focus, clear), cancellationToken).ConfigureAwait(false));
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

    private async Task<SettleEnd> SettleAsync(int navigationsBefore, CancellationToken cancellationToken) =>
        await BrowserSettle.WaitAsync(async token =>
        {
            var state = await _hooks.Driver.StateAsync(token).ConfigureAwait(false);
            if (state is null || state.Closed)
            {
                return null;
            }

            var look = BrowserElements.ParseState(await _hooks.Driver.EvaluateAsync(BrowserScripts.State(), token).ConfigureAwait(false));
            return look is null ? null : new SettleLook(state.Navigations, state.Loading || look.ReadyState == "loading", look.Dom);
        }, navigationsBefore, _hooks.Time, cancellationToken).ConfigureAwait(false);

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

    private async Task<string> AnswerAsync(string first, SettleEnd end, CancellationToken cancellationToken)
    {
        if (end == SettleEnd.NoAnswer)
        {
            return first + "\n" + BrowserControlText.DialogMaybe;
        }

        return await ListAnswerAsync(first, all: false, 0, cancellationToken).ConfigureAwait(false);
    }

    private async Task<string> ListAnswerAsync(string first, bool all, int offset, CancellationToken cancellationToken)
    {
        var sb = new StringBuilder(first).Append('\n').Append(await ListTextAsync(all, offset, cancellationToken).ConfigureAwait(false));
        if (await _hooks.Driver.StateAsync(cancellationToken).ConfigureAwait(false) is { Closed: false } state)
        {
            foreach (string refused in state.Refused)
            {
                sb.Append('\n').Append(BrowserControlText.Refused(UntrustedText.Fenced(refused), "Web browser network mode"));
            }

            if (state.DownloadsCancelled > 0)
            {
                sb.Append('\n').Append(BrowserControlText.DownloadsCancelled(state.DownloadsCancelled));
            }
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

        return list.Ours ? BrowserControlText.OwnPage : BrowserElements.Format(list, all, offset);
    }

    /// <summary>The same site: one host (a link within a page needs no second judgement).</summary>
    private static bool SameSite(Uri a, Uri b) => string.Equals(SiteKey(a), SiteKey(b), StringComparison.Ordinal);

    /// <summary>
    /// The one key every browser allow set is kept by (2026-12-09, Items #1 to #3): the host in lower case, and its port when not the scheme's
    /// own, so a Session allow on one local dev server never covers another port.
    /// </summary>
    public static string SiteKey(Uri url)
    {
        ArgumentNullException.ThrowIfNull(url);
        string host = url.IdnHost.ToLowerInvariant();
        return url.IsDefaultPort ? host : host + ":" + url.Port.ToString(CultureInfo.InvariantCulture);
    }
}

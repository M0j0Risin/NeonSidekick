using NeonSidekick.Diagnostics;
using NeonSidekick.Files;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Settings;
using NeonSidekick.Viewer;
using NeonSidekick.Web;

namespace NeonSidekick.App;

/// <summary>
/// The model driving the Browser window on the screen (2026-12-09, the twinkling-stream plan's Items #1 to #4): the drive's hooks, the asks — the
/// first act on each host, a password or card field every time, the user's own page, a local page under <c>internet</c> (Item #2) — through
/// <see cref="AllowWithSessionAsync"/> (the PC's pane and the Web UI's page at once), the network gate, and a screenshot saved as a screenshot is
/// (a temp file in a private conversation, Item #4). The sets are this conversation's: <see cref="ForgetAllows"/> lets them go. Every set is kept
/// by <see cref="BrowserControl.SiteKey"/>.
/// </summary>
internal sealed partial class ChatScreen
{
    /// <summary>Hosts the model may act on for the session.</summary>
    private readonly HashSet<string> _browserSites = new(StringComparer.Ordinal);

    /// <summary>Local hosts the model may load for the session under <c>internet</c> (Item #2).</summary>
    private readonly HashSet<string> _browserLocalSites = new(StringComparer.Ordinal);

    /// <summary>Hosts of the user's own pages the model may see and use for the session (Item #3).</summary>
    private readonly HashSet<string> _browserUserPages = new(StringComparer.Ordinal);

    /// <summary>
    /// Hosts of the user's own pages allowed once (2026-12-23, the drive plan's Item #6): until the reply ends, since one look at a time asked again
    /// at the next read. Seeing and using the page alone: the first act on the site still asks.
    /// </summary>
    private readonly HashSet<string> _browserTurnPages = new(StringComparer.Ordinal);

    /// <summary>Sites the model may read data from for the session (<c>browser_fetch</c>, 2026-12-23): apart from acting on them, both ways.</summary>
    private readonly HashSet<string> _browserFetchSites = new(StringComparer.Ordinal);

    /// <summary>The token the drive's own asks run under (the window's gate asks off a tool call): the latest browser tool call's.</summary>
    private CancellationToken _browserAskToken;

    private BrowserNavigationGate? _browserNavigation;

    /// <summary>The drive, made with the web tools when the window can be driven; null elsewhere (headless, no window).</summary>
    private BrowserControl? _browserControl;

    /// <summary>The drive for the web tools (null: none): the window's driver, the gate and the asks.</summary>
    private BrowserControl? MakeBrowserControl()
    {
        if (_browserWindow?.Driver is not { } driver)
        {
            return null;
        }

        // The fetcher's judgement with its addresses (2026-12-10, review #14): a lookup that failed is told from one that passed.
        _browserNavigation = new BrowserNavigationGate(() => NetworkMode.Resolve(_effective()),
            (host, reach, token) => _web.Fetcher.AdmitAsync(host, WebAccess.Options(_effective()) with { Reach = reach }, token),
            IsOwnPage, () => _webUiController.Port, _time);   // a name on the Web UI's port looked up in every mode (2026-12-11, review #9)
        return new BrowserControl(new BrowserControlHooks
        {
            Driver = driver,
            Gate = DriveGate,
            Admit = AdmitBrowserPageAsync,
            Open = url => OpenForTool(url, activate: false),
            UserPage = AllowUserPageAsync,
            Act = AllowBrowserActAsync,
            Secret = AllowBrowserSecretAsync,
            Fetch = AllowBrowserFetchAsync,
            Response = AllowBrowserResponseAsync,
            SaveShot = SaveBrowserShotAsync,
            Unavailable = () => _browserWindow?.Unavailable(),
            Time = _time,
            RefreshOwnPages = RefreshOwnPagesAsync,
            OverKept = OpenOverKeptAsync,
            Stopped = OnBrowserDriveStopped,
        })
        {
            OwnPage = IsOwnPage,
        };
    }

    /// <summary>
    /// Whether the <c>browser_*</c> tools are offered now (Item #3): <c>Web › Browser open</c> is <c>browser-control</c>, <c>Web tools</c> is on, the
    /// window can be driven, and the pane is there to ask on.
    /// </summary>
    private bool BrowserControlOffered(AppSettingsData effective) =>
        effective.WebTools && OpenLinksIn.Resolve(effective) == OpenLinksInKind.BrowserControl && _browserControl is not null && _pane.Enabled;

    /// <summary>
    /// Why the <c>browser_*</c> tools aren't offered now, the first reason (2026-12-13, the user's question: the Offered tab drew them bright
    /// under <c>browser-window</c>), or null while they are, and with <i>Web tools</i> off, whose group says it itself.
    /// </summary>
    private string? BrowserControlNote(AppSettingsData effective) =>
        BrowserControlOffered(effective) || !effective.WebTools ? null
        : OpenLinksIn.Resolve(effective) != OpenLinksInKind.BrowserControl ? Help.HelpToolCatalog.NeedReason(SettingsField.WebOpenLinksIn)
        : _browserControl is null ? BrowserControlText.NoWindowHere
        : SystemPromptSummary.NoPaneSuffix;

    /// <summary>The turn's end: the drive over, the window the user's (Item #1).</summary>
    private void EndBrowserDrive()
    {
        _browserControl?.End();
        ForgetTurnPages();
    }

    // The user stopped the drive in the window (2026-12-23, Item #5), told on the window's thread: the line is queued for the screen's own, as the
    // shell's are. A close needs none: the window's going is what the user did.
    private void OnBrowserDriveStopped(Viewer.BrowserDriveStop how)
    {
        ForgetTurnPages();
        if (how == Viewer.BrowserDriveStop.TakenOver)
        {
            QueueShellNotice(BrowserControlText.TakenOverNotice);
        }
    }

    private void ForgetTurnPages()
    {
        lock (_browserTurnPages)
        {
            _browserTurnPages.Clear();
        }
    }

    /// <summary>
    /// Why what the model sends to the Browser window without driving it (a video, a link under <c>browser-window</c>) goes to the default browser now:
    /// the user took the window over in this reply, or keeps a page they took over in an earlier one (2026-12-24, the user's call: an open over it is
    /// asked about only while driving, and these ask nothing). Null: the window is free.
    /// </summary>
    private string? BrowserHeldByUser() => _browserControl?.Stopped == true ? BrowserControlText.TakenOverReason : KeptPageNow() is not null ? BrowserControlText.KeepingPage : null;

    /// <summary>The page the user took over and still has, with something on it to lose.</summary>
    private Uri? KeptPageNow() =>
        Uri.TryCreate(_browserControl?.Driver.KeptPage, UriKind.Absolute, out var kept) && kept.Scheme is "http" or "https" ? kept : null;

    /// <summary>
    /// The model's open over a page the user took over (Item #6): a yes or no, whatever the session allows for either site, since it is about losing
    /// the page. A no, or nobody to ask: the user is keeping it.
    /// </summary>
    private async Task<string?> OpenOverKeptAsync(Uri kept, Uri opening, CancellationToken cancellationToken)
    {
        _browserAskToken = cancellationToken;
        if (BarredAsk() is not null)
        {
            return BrowserControlText.KeepingPage;
        }

        bool? yes = await ConfirmBothAsync(BrowserControlText.OverKeptQuestion(opening.Authority, kept.Authority), "The browser ask failed: ", cancellationToken).ConfigureAwait(false);
        DiagnosticLog.Info(BrowserControlText.Category, yes == true
            ? BrowserControlText.AuditAllowed("opening over the user's page on", kept.Host, "once", "asked")
            : BrowserControlText.AuditDenied("opening over the user's page on", kept.Host));
        return yes == true ? null : BrowserControlText.KeepingPage;
    }

    /// <summary>
    /// Whether <paramref name="url"/> is one of the app's own pages: the Web UI (its port here), its sign-in link, a staged PDF, and since 2026-12-10
    /// (review #62) the Web UI's HTTPS address, typed or found at Tailscale Serve (<see cref="RefreshOwnPagesAsync"/>), while it serves.
    /// </summary>
    internal bool IsOwnPage(Uri url)
    {
        if (WebUi.WebUiAuth.IsSignInUrl(url.AbsoluteUri) || PdfView.IsOurs(url.AbsoluteUri))
        {
            return true;
        }

        int port = _webUiController.Port;
        if (port > 0 && url.Port == port && (LanPolicy.IsPrivateHost(url.Host) || LanPolicy.SpelledLan(url.Host)))
        {
            return true;
        }

        if (!_webUiController.Serving)
        {
            return false;
        }

        foreach (string? address in new[] { WebUi.WebUiHttpsSetting.Address(_effective().WebUiHttpsAddress), _ownHttpsAddress })
        {
            // The host, and the port unless both are their scheme's own: the address's http twin is the Web UI too (SiteKey carries the scheme since
            // 2026-12-11, review #38).
            if (address is not null && Uri.TryCreate(address, UriKind.Absolute, out var https) && string.Equals(https.IdnHost, url.IdnHost, StringComparison.OrdinalIgnoreCase)
                && (https.Port == url.Port || (https.IsDefaultPort && url.IsDefaultPort)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The Web UI's HTTPS address the last refresh found (a typed one, or Tailscale Serve's); null with none.</summary>
    private volatile string? _ownHttpsAddress;

    /// <summary>
    /// The Web UI's HTTPS address read again as a drive begins (2026-12-10, review #62): <see cref="IsOwnPage"/> is asked on the window's thread and
    /// can't ask Tailscale, so what this finds is kept for it. Nothing while the Web UI doesn't serve; a failed ask keeps the last answer.
    /// </summary>
    private async Task RefreshOwnPagesAsync(CancellationToken cancellationToken)
    {
        if (!_webUiController.Serving)
        {
            _ownHttpsAddress = null;
            return;
        }

        try
        {
            _ownHttpsAddress = (await WebUiHttpsAsync(_effective(), cancellationToken).ConfigureAwait(false)).Https?.Address ?? _ownHttpsAddress;
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
        {
            DiagnosticLog.Debug(BrowserControlText.Category, "The Web UI's HTTPS address wasn't read: " + ex.Message);
        }
    }

    /// <summary>The gate a drive runs under: the network gate's verdict, a local host already allowed for the session let through.</summary>
    private BrowserDriveGate DriveGate() => new(
        url =>
        {
            var verdict = _browserNavigation!.JudgeNow(url);
            return verdict == NavigationVerdict.AskLocal && Held(_browserLocalSites, url) ? NavigationVerdict.Go : verdict;
        },
        async (url, verdict, _) => await AdmitBrowserPageAsync(url, _browserAskToken).ConfigureAwait(false) is null,
        async (url, token) => await _browserNavigation!.AdmitAsync(url, token).ConfigureAwait(false),   // a frame's host looked up, nobody asked (review #5)
        PageSavesNow);   // what the page downloads goes to the profile's folder, or is refused with why (2026-12-31)

    /// <summary>A page the model loads: refused by the network mode, asked for when local under <c>internet</c> (Item #2); null to go.</summary>
    private async Task<string?> AdmitBrowserPageAsync(Uri url, CancellationToken cancellationToken)
    {
        _browserAskToken = cancellationToken;
        var (verdict, why) = await _browserNavigation!.AdmitAsync(url, cancellationToken).ConfigureAwait(false);
        switch (verdict)
        {
            case NavigationVerdict.Go:
                return null;
            case NavigationVerdict.AskLocal:
                if (Held(_browserLocalSites, url))
                {
                    return null;   // allowed for the session: no question, unattended passes too (2026-12-10, review #49)
                }

                if (BarredAsk() is { } barred)
                {
                    return barred;
                }

                var allow = await AllowWithSessionAsync(_browserLocalSites, BrowserControl.SiteKey(url), BrowserControlText.LocalTitle,
                    BrowserControlText.LocalCaption(url.Authority), null, cancellationToken).ConfigureAwait(false);
                return Answered(allow, "local", url, alsoActs: true);
            default:
                DiagnosticLog.Info(BrowserControlText.Category, BrowserControlText.AuditRefusedLoad(WebUi.WebUiAuth.Redacted(url.AbsoluteUri), why ?? ""));
                return why ?? BrowserControlText.OwnPage;
        }
    }

    private async Task<string?> AllowUserPageAsync(Uri page, CancellationToken cancellationToken)
    {
        _browserAskToken = cancellationToken;
        if (Held(_browserUserPages, page) || Held(_browserTurnPages, page))
        {
            return null;   // review #49, as an act's allow is read first
        }

        if (BarredAsk() is { } barred)
        {
            return barred;
        }

        var allow = await AllowWithSessionAsync(_browserUserPages, BrowserControl.SiteKey(page), BrowserControlText.TakeTitle,
            BrowserControlText.TakeCaption(page.Authority), null, cancellationToken, new AllowRows(Once: BrowserControlText.TakeOnceRow)).ConfigureAwait(false);
        if (allow == AllowSession.Session)
        {
            _browserControl?.Driver.ReleaseKept();   // the user gave the page to the model: an open over it asks no more (2026-12-23)
        }
        else if (allow == AllowSession.Once)
        {
            // Until the reply ends it is only lent (2026-12-24, the user's call): what they typed there is still theirs to lose, so an open over it asks.
            lock (_browserTurnPages)
            {
                _browserTurnPages.Add(BrowserControl.SiteKey(page));
            }
        }

        return Answered(allow, "the user's page on", page, alsoActs: true);
    }

    private async Task<string?> AllowBrowserActAsync(Uri page, string what, CancellationToken cancellationToken)
    {
        _browserAskToken = cancellationToken;
        if (Held(_browserSites, page))
        {
            return null;
        }

        if (BarredAsk() is { } barred)
        {
            return barred;
        }

        var allow = await AllowWithSessionAsync(_browserSites, BrowserControl.SiteKey(page), BrowserControlText.ActTitle,
            BrowserControlText.ActCaption(page.Authority, what), null, cancellationToken, new AllowRows(Session: BrowserControlText.ActSessionRow)).ConfigureAwait(false);
        return Answered(allow, "acting on", page, alsoActs: false);
    }

    private async Task<string?> AllowBrowserFetchAsync(Uri page, string address, CancellationToken cancellationToken)
    {
        _browserAskToken = cancellationToken;
        if (Held(_browserFetchSites, page))
        {
            return null;
        }

        if (BarredAsk() is { } barred)
        {
            return barred;
        }

        var allow = await AllowWithSessionAsync(_browserFetchSites, BrowserControl.SiteKey(page), BrowserRecordText.FetchTitle,
            BrowserRecordText.FetchCaption(page.Authority, address), null, cancellationToken).ConfigureAwait(false);
        return Answered(allow, "reading data from", page, alsoActs: false);
    }

    /// <summary>
    /// A recorded answer from another site (2026-12-24, the review's #11): the network mode's verdict on its address. One on this machine or the LAN
    /// asks under <c>internet</c>, for reading alone: the sites <c>browser_fetch</c> may read, never the ones the model may act on.
    /// </summary>
    private async Task<string?> AllowBrowserResponseAsync(Uri from, CancellationToken cancellationToken)
    {
        _browserAskToken = cancellationToken;
        var (verdict, why) = await _browserNavigation!.AdmitAsync(from, cancellationToken).ConfigureAwait(false);
        if (verdict == NavigationVerdict.Go)
        {
            return null;
        }

        if (verdict != NavigationVerdict.AskLocal)
        {
            return why ?? BrowserControlText.OwnPage;
        }

        if (Held(_browserLocalSites, from) || Held(_browserFetchSites, from))
        {
            return null;
        }

        if (BarredAsk() is { } barred)
        {
            return barred;
        }

        var allow = await AllowWithSessionAsync(_browserFetchSites, BrowserControl.SiteKey(from), BrowserRecordText.FetchTitle,
            BrowserRecordText.ResponseCaption(from.Authority), null, cancellationToken).ConfigureAwait(false);
        return Answered(allow, "reading data from", from, alsoActs: false);
    }

    private async Task<string?> AllowBrowserSecretAsync(Uri page, string field, string name, CancellationToken cancellationToken)
    {
        _browserAskToken = cancellationToken;
        if (BarredAsk() is { } barred)
        {
            return barred;
        }

        // The question names the field (2026-12-23); the log of an answer from the page doesn't.
        bool? yes = await ConfirmBothAsync(BrowserControlText.SecretQuestion(page.Authority, field, name), "The browser ask failed: ", cancellationToken,
            logTitle: BrowserControlText.SecretQuestion(page.Authority, field)).ConfigureAwait(false);
        if (yes is null)
        {
            return BrowserControlText.NotAsked;
        }

        DiagnosticLog.Info(BrowserControlText.Category, yes.Value
            ? BrowserControlText.AuditAllowed("typing into a " + field + " field on", page.Host, "once", "asked")
            : BrowserControlText.AuditDenied("typing into a " + field + " field on", page.Host));
        return yes.Value ? null : BrowserControlText.Denied;
    }

    /// <summary>An unattended pass asks nobody: a Ralph pass, a gap or audit pass that may not ask (Item #1's "Unattended passes").</summary>
    private string? BarredAsk() => RalphAsksBarred() || GapAsksBarred(_effective()) ? BrowserControlText.Unattended : null;

    private static bool Held(HashSet<string> allowed, Uri url)
    {
        lock (allowed)
        {
            return allowed.Contains(BrowserControl.SiteKey(url));
        }
    }

    /// <summary>
    /// An allow's answer as a refusal or null, audited; a Session answer to the local page or the user's page also counts as the per-host acting
    /// allow (<paramref name="alsoActs"/>: one ask for a local test site, not two).
    /// </summary>
    private string? Answered(AllowSession allow, string what, Uri url, bool alsoActs)
    {
        switch (allow)
        {
            case AllowSession.NeverAsked:
                return BrowserControlText.NotAsked;
            case AllowSession.Denied:
                DiagnosticLog.Info(BrowserControlText.Category, BrowserControlText.AuditDenied(what, url.Host));
                return BrowserControlText.Denied;
            case AllowSession.Session when alsoActs:
                lock (_browserSites)
                {
                    _browserSites.Add(BrowserControl.SiteKey(url));
                }

                break;
        }

        if (allow is AllowSession.Once or AllowSession.Session)
        {
            DiagnosticLog.Info(BrowserControlText.Category, BrowserControlText.AuditAllowed(what, url.Host, allow == AllowSession.Session ? "for the session" : "once", "asked"));
        }

        return null;
    }

    /// <summary>
    /// A screenshot of the driven page kept as a screenshot is (Item #1): in the Screen output folder under the profile's <c>images</c> as
    /// <c>browser-yyyyMMdd-HHmmss.jpg</c>, marked as the screen's; in a private conversation a temp file instead, deleted at its end whatever
    /// <c>Private pictures</c> says (Item #4). Through <see cref="_images"/>, as <c>screen_capture</c>'s (2026-12-10, the user's catch: it went
    /// through the working folder's sandbox, so the shots landed in <c>&lt;working folder&gt;\screen</c>).
    /// </summary>
    private Task<ImageAttachment?> SaveBrowserShotAsync(BrowserShot shot, CancellationToken cancellationToken)
    {
        string stem = BrowserShotStem + Camera.CameraCapture.Stem(TimeZoneInfo.ConvertTime(_time.GetUtcNow(), _time.LocalTimeZone));
        try
        {
            string full;
            if (_private.IsPrivate)
            {
                Directory.CreateDirectory(PictureTempFolder);
                full = Path.Combine(PictureTempFolder, stem + ".jpg");
                for (int n = 2; File.Exists(full); n++)
                {
                    full = Path.Combine(PictureTempFolder, stem + "-" + n.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".jpg");
                }

                File.WriteAllBytes(full, shot.Jpeg);
                _private.TrackTemp(full);
            }
            else
            {
                string relative = Camera.CameraCapture.Under(Camera.CameraCapture.OutputFolder(Settings.AppSettingsData.ScreenFolderName), stem);
                var (written, error) = MadeFiles.Unlisted(() => Images.ImageOutput.WriteNumbered(_images, relative, ".jpg", shot.Jpeg));
                if (error is not null)
                {
                    DiagnosticLog.Warn(BrowserControlText.Category, "The browser screenshot was not saved: " + error);
                    return Task.FromResult<ImageAttachment?>(null);
                }

                _ = _images.Resolve(written.Relative, forWrite: false, out full);
            }

            return Task.FromResult<ImageAttachment?>(new ImageAttachment(full, shot.Jpeg, ImageFile.Jpeg, shot.Width, shot.Height) { Screen = true });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Warn(BrowserControlText.Category, "The browser screenshot was not saved: " + ex.Message);
            return Task.FromResult<ImageAttachment?>(null);
        }
    }

    /// <summary>How a browser screenshot's file name starts (Item #4: an older one is told by it, <c>ConversationCompactor.StubSupersededBrowserPages</c>).</summary>
    public const string BrowserShotStem = BrowserControlText.ShotStem;

    /// <summary>The browser allows let go (<see cref="ForgetAllows"/>).</summary>
    private void ForgetBrowserAllows()
    {
        foreach (var set in new[] { _browserSites, _browserLocalSites, _browserUserPages, _browserTurnPages, _browserFetchSites })
        {
            lock (set)
            {
                set.Clear();
            }
        }
    }
}

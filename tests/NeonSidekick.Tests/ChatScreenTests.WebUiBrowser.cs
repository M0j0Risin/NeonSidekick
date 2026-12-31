using NeonSidekick.App;
using NeonSidekick.Diagnostics;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/webui browser [--external]</c> and the pane's link (later on 2026-10-15, the user's asks): where it opens (<i>Web › Browser open</i>, the
/// window unavailable, <c>--external</c>), how it signs in (<i>WebUI › Sign-in mode</i>; the window's usual link, or a one-time one under
/// <c>keep-history</c>), no token in the transcript or the log, the refusals, a server still starting, under a reply at once, the pane's copy
/// button and a double-click on the pane's link.
/// </summary>
public partial class ChatScreenTests
{
    private string Token => SettingsSecrets.Reveal(_settings.Current.WebUiToken) ?? "";

    private async Task<string> BrowserRunAsync(Action<NeonSidekick.Settings.AppSettingsData> set, params string[] lines)
    {
        _webUiHost = _ => new RecordingHost();
        _settings.Update(d => { d.TtsOutput = false; d.WebUi = true; d.WebUiReach = "local"; set(d); });
        foreach (string line in lines)
        {
            PushLine(line);
        }

        PushLine("/exit");
        return await RunAsync();
    }

    [Fact]
    public async Task WebUiBrowser_DefaultBrowser_OneTimeLink_OnLoopback_AndNoTokenAnywhere()
    {
        var log = new List<string>();
        void Collect(DiagnosticEvent e) { lock (log) { log.Add(e.Message); } }
        DiagnosticLog.Emitted += Collect;
        try
        {
            string output = await BrowserRunAsync(d => d.WebOpenLinksIn = NeonSidekick.Web.OpenLinksIn.DefaultBrowser, "/webui browser");

            string url = Assert.Single(_openedUrls);
            Assert.StartsWith("http://127.0.0.1:", url, StringComparison.Ordinal);
            Assert.Contains("/signin?once=code1", url, StringComparison.Ordinal);
            Assert.Contains(WebUiText.BrowserOpened(window: false), output);
            Assert.DoesNotContain(Token, output, StringComparison.Ordinal);
            Assert.DoesNotContain("once=", output, StringComparison.Ordinal);
            lock (log)
            {
                Assert.DoesNotContain(log, l => l.Contains(Token, StringComparison.Ordinal) || l.Contains("code1", StringComparison.Ordinal));
            }
        }
        finally
        {
            DiagnosticLog.Emitted -= Collect;
        }
    }

    /// <summary>Whether the Web UI answers at an address, for the screen: no test asks a network. Yes by default.</summary>
    private Func<string, string, Task<bool>> _webUiAnswers = (_, _) => Task.FromResult(true);

    /// <summary>
    /// 2026-12-28 (the user's ask): <c>/webui browser</c> opens the HTTPS address <c>/webui</c> offers first once it answers there, asked once with the
    /// address alone; else 127.0.0.1, with no word about it. A funneled one only under <c>local</c>, and then always with a one-time link.
    /// </summary>
    [Theory]
    [InlineData("auto", "local", true, false, true, true, false)]
    [InlineData("auto", "lan", true, false, true, true, false)]
    [InlineData("auto", "local", true, false, false, false, false)]    // no answer there
    [InlineData("auto", "local", false, false, true, false, false)]    // no Serve rule
    [InlineData("off", "local", true, false, true, false, false)]
    [InlineData("https://neon.example.com:8443", "local", false, false, true, true, false)]
    [InlineData("auto", "local", true, true, true, true, true)]        // Funnel: one-time
    [InlineData("auto", "lan", true, true, true, false, false)]        // Funnel under lan: the app refuses its requests
    public async Task WebUiBrowser_OpensTheHttpsAddress_OnceItAnswers(string setting, string reach, bool rule, bool funnel, bool answers, bool https, bool once)
    {
        string address = setting.StartsWith("https", StringComparison.Ordinal) ? setting : ServeAddress;
        var asked = new List<string>();
        _webUiAnswers = (at, run) => { asked.Add(at); return Task.FromResult(answers && run == "run-1"); };   // this server's own id (2026-12-30, the review's #8)
        ServeAnswers(_ => new TailscaleServeResult(rule ? ServeAddress : null, funnel, []));
        var log = new List<string>();
        void Collect(DiagnosticEvent e) { lock (log) { log.Add(e.Message); } }
        DiagnosticLog.Emitted += Collect;
        try
        {
            string output = await BrowserRunAsync(
                d =>
                {
                    d.WebUiReach = reach;
                    d.WebUiHttpsAddress = setting;
                    d.WebOpenLinksIn = NeonSidekick.Web.OpenLinksIn.DefaultBrowser;
                    d.WebBrowserSignInMode = NeonSidekick.Web.WebSignInMode.UrlWithToken;
                },
                "/webui browser", "/webui browser --external");

            Assert.Equal(2, _openedUrls.Count);
            Assert.All(_openedUrls, url => Assert.StartsWith(https ? address + "/signin?" : "http://127.0.0.1:", url, StringComparison.Ordinal));
            Assert.All(_openedUrls, url => Assert.Equal(once, url.Contains("?" + WebUiAuth.OnceQuery + "=", StringComparison.Ordinal)));
            Assert.All(asked, at => Assert.Equal(address, at));
            Assert.Equal((setting == "off" || (!rule && setting == "auto") || (funnel && reach == "lan")) ? 0 : 2, asked.Count);
            Assert.DoesNotContain(Token, output, StringComparison.Ordinal);
            Assert.DoesNotContain("HTTPS address", output, StringComparison.Ordinal);   // the reason is the log's
            lock (log)
            {
                Assert.DoesNotContain(log, l => l.Contains(Token, StringComparison.Ordinal));
            }
        }
        finally
        {
            DiagnosticLog.Emitted -= Collect;
        }
    }

    /// <summary>Tailscale failing outright opens 127.0.0.1 as before.</summary>
    [Fact]
    public async Task WebUiBrowser_WhenTheHttpsAddressCantBeRead_OpensLoopback()
    {
        _tailscaleServe = (_, _) => throw new InvalidOperationException("no tailscale");
        string output = await BrowserRunAsync(d => d.WebOpenLinksIn = NeonSidekick.Web.OpenLinksIn.DefaultBrowser, "/webui browser");

        Assert.StartsWith("http://127.0.0.1:", Assert.Single(_openedUrls), StringComparison.Ordinal);
        Assert.Contains(WebUiText.BrowserOpened(window: false), output);
        Assert.DoesNotContain("no tailscale", output);
    }

    /// <summary>
    /// The window's close names only the hosts whose cookies went over (2026-12-28, the user's screenshot: it named the Web UI's own page, whose
    /// sign-in cookie never does).
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheBrowserWindowsClose_NamesOnlyTheHostsWhoseCookiesWentOver(bool site)
    {
        var window = new FakeBrowserWindow();
        _browserWindow = window;
        _web = new NeonSidekick.Web.WebAccess(new HttpClient(_http), _browser, _time, (_, _) => Task.FromResult(new[] { System.Net.IPAddress.Parse("93.184.216.34") }), _openedUrls.Add, new System.Net.CookieContainer());   // a jar to hand them to
        var own = new NeonSidekick.Web.BrowserCookie(WebUiAuth.CookiePrefix + "8765", "secret", "hoopdiethink.tail9511ae.ts.net", "/", -1, true, true);
        var theirs = new NeonSidekick.Web.BrowserCookie("sid", "1", ".example.com", "/", -1, true, false);
        window.Visit = new NeonSidekick.Viewer.BrowserVisit(site ? [own, theirs] : [own], site ? ["hoopdiethink.tail9511ae.ts.net", "www.example.com"] : ["hoopdiethink.tail9511ae.ts.net"], NeonSidekick.Web.BrowserIdentity.Fallback);

        string output = await BrowserRunAsync(d => d.WebOpenLinksIn = NeonSidekick.Web.OpenLinksIn.BrowserWindow, "/webui browser");

        Assert.Contains(NeonSidekick.Web.BotCheckText.Closed(site ? 1 : 0, ["www.example.com"]), output.Replace("\r", "").Replace("\n    ", " "));
        Assert.DoesNotContain("tail9511ae", output);
    }

    /// <summary>The page opened at its HTTPS address is the app's own there too, so the model never drives it; and Ctrl+W under a reply opens it at once.</summary>
    [Fact]
    public async Task TheHttpsPage_IsTheAppsOwn_AndCtrlWUnderAReplyOpensIt()
    {
        ServeAnswers(_ => new TailscaleServeResult(ServeAddress, false, []));
        _webUiHost = _ => new RecordingHost();
        bool? own = null;
        WebUiUnderAReply(i =>
        {
            if (i == 0)
            {
                _scripted!.Push(Keys.CtrlW);
            }
            else if (i == 2)
            {
                own = _running!.IsOwnPage(new Uri(ServeAddress + "/")) && !_running.IsOwnPage(new Uri("https://example.com/"));
            }
        }, webUi: true);
        _settings.Update(d => { d.WebUiReach = "local"; d.WebUiHttpsAddress = "auto"; d.WebOpenLinksIn = NeonSidekick.Web.OpenLinksIn.DefaultBrowser; });

        await RunAsync();

        Assert.StartsWith(ServeAddress + "/signin?", Assert.Single(_openedUrls), StringComparison.Ordinal);
        Assert.True(own);
        AssertReplyWhole();
    }

    [Fact]
    public async Task WebUiBrowser_UrlWithToken_OpensTheUsualLink()
    {
        await BrowserRunAsync(d => d.WebBrowserSignInMode = NeonSidekick.Web.WebSignInMode.UrlWithToken, "/webui browser");

        Assert.EndsWith("/signin?t=" + Token, Assert.Single(_openedUrls), StringComparison.Ordinal);
    }

    [Fact]
    public async Task WebUiBrowser_BrowserWindow_TheUsualLink_OrAOneTimeOneUnderKeepHistory_AndExternalTheDefault()
    {
        var window = new FakeBrowserWindow();
        _browserWindow = window;
        string output = await BrowserRunAsync(d => d.WebOpenLinksIn = NeonSidekick.Web.OpenLinksIn.BrowserWindow, "/webui browser", "/webui browser --external");

        Assert.EndsWith("/signin?t=" + Token, Assert.Single(window.Browses)!.AbsoluteUri, StringComparison.Ordinal);
        Assert.Contains("/signin?once=", Assert.Single(_openedUrls), StringComparison.Ordinal);   // --external: the default browser, one-time
        Assert.Contains(WebUiText.BrowserOpened(window: true), output);
        Assert.DoesNotContain(Token, output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WebUiBrowser_InTheWindowUnderKeepHistory_IsAOneTimeLink_AndAWindowUnavailable_TheDefaultBrowser()
    {
        var window = new FakeBrowserWindow();
        _browserWindow = window;
        await BrowserRunAsync(d => { d.WebOpenLinksIn = NeonSidekick.Web.OpenLinksIn.BrowserWindow; d.BrowserPrivacy = NeonSidekick.Viewer.BrowserPrivacy.KeepHistory; }, "/webui browser");
        Assert.Contains("/signin?once=", Assert.Single(window.Browses)!.AbsoluteUri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WebUiBrowser_TheWindowUnavailable_GoesToTheDefaultBrowser()
    {
        _browserWindow = new FakeBrowserWindow { UnavailableReason = "a bot check is waiting" };
        string output = await BrowserRunAsync(d => d.WebOpenLinksIn = NeonSidekick.Web.OpenLinksIn.BrowserWindow, "/webui browser");

        Assert.Single(_openedUrls);
        Assert.Contains(WebUiText.BrowserOpened(window: false), output);
    }

    [Fact]
    public async Task WebUiBrowser_Off_IsTheError_AndABadFormTheUsage()
    {
        _webUiHost = _ => new RecordingHost();
        _settings.Update(d => { d.TtsOutput = false; d.WebUi = false; });
        PushLine("/webui browser");
        PushLine("/webui browser --nope");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains("  ✗ " + WebUiText.BrowserWebUiOff, output);
        Assert.Contains("  ✗ " + WebUiText.UsageError, output);
        Assert.Empty(_openedUrls);
        Assert.Equal((bool?)true, ChatScreen.WebUiBrowserArgs(" BROWSER --External "));
        Assert.Equal((bool?)false, ChatScreen.WebUiBrowserArgs("browser"));
        Assert.Null(ChatScreen.WebUiBrowserArgs("browse"));
        Assert.Equal(MidTurnClass.Quick, ChatScreen.MidTurnPolicy(SlashCommand.WebUi, "browser --external"));
    }

    [Fact]
    public async Task WebUiBrowser_RightAfterWebUiOn_WaitsForTheServer()
    {
        _webUiHost = _ => new RecordingHost { StartDelay = TimeSpan.FromMilliseconds(300) };
        _settings.Update(d => { d.TtsOutput = false; d.WebUi = false; d.WebUiReach = "local"; });
        PushLine("/webui on");
        PushLine("/webui browser");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Single(_openedUrls);
        Assert.DoesNotContain(WebUiText.BrowserNotServing(_settings.Current.WebUiPort), output);
    }

    [Fact]
    public async Task WebUiBrowser_UnderAReply_OpensAtOnce()
    {
        _webUiHost = _ => new RecordingHost();
        int openedDuringTheReply = -1;
        WebUiUnderAReply(i =>
        {
            if (i == 0)
            {
                PushLine("/webui browser");
            }
            else if (i == 2)
            {
                openedDuringTheReply = _openedUrls.Count;
            }
        }, webUi: true);

        await RunAsync();

        Assert.Equal(1, openedDuringTheReply);
        AssertReplyWhole();
    }

    [Fact]
    public async Task ThePanesCopy_CopiesTheShownLink_AndTheLinksLine_OpensItsHost_AnotherLineNothing()
    {
        _webUiHost = _ => new RecordingHost();
        _settings.Update(d => { d.TtsOutput = false; d.WebUi = true; d.WebUiReach = "local"; });
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        string link = "";
        var input = WhenIdle(
            i =>
            {
                PushLine(i, "/webui");
                i.Push(Keys.Alt(WebUiText.CopyKey), Keys.Escape);   // c copies the link; the pane opens again, ESC closes it
            },
            i =>
            {
                link = Assert.Single(_copied);
                _running!.OpenLinkLine(new WebUiLink(link, WebUiLinkKind.Localhost), once: false, WebUiText.TokenWarning, _running.FlowForTests);   // not the link: nothing
                _running.OpenLinkLine(new WebUiLink(link, WebUiLinkKind.Localhost), once: false, link[..30], _running.FlowForTests);              // a wrapped piece of it: opened
                WaitUntil(() => _openedUrls.Count == 1);
                PushLine(i, "/exit");
            });

        string output = await RunAsync(input);

        Assert.Contains("/signin?t=", link, StringComparison.Ordinal);
        Assert.Contains(WebUiText.LocalCopiedNotice, output);   // localhost under local (2026-11-08)
        Assert.StartsWith("http://localhost:", Assert.Single(_openedUrls), StringComparison.Ordinal);   // the tab's host
        Assert.Contains("/signin?once=", _openedUrls[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task AQrCodeRow_OpensTheTabsHost_ABlankOrMixedLineNothing()
    {
        // 2026-10-20, the user's ask: a double-click anywhere on the QR code opens the link, as one on the link does. On the HTTPS tab since
        // 2026-11-08, when the localhost tab lost its code (not lan: a machine with no private address has no tabs then).
        HttpsReady();
        ServeAnswers(_ => new TailscaleServeResult(ServeAddress, false, []));
        string link = "";
        var input = WhenIdle(
            i =>
            {
                PushLine(i, "/webui");
                i.Push(Keys.Alt(WebUiText.CopyKey), Keys.Escape);
            },
            i =>
            {
                link = Assert.Single(_copied);
                _running!.OpenLinkLine(new WebUiLink(link, WebUiLinkKind.Https), once: false, "   ", _running.FlowForTests);                                  // blank: nothing
                _running.OpenLinkLine(new WebUiLink(link, WebUiLinkKind.Https), once: false, new string(QrView.Cell, 20) + " x", _running.FlowForTests);   // not all cells: nothing
                _running.OpenLinkLine(new WebUiLink(link, WebUiLinkKind.Https), once: false, "  " + new string(QrView.Cell, 41) + "  ", _running.FlowForTests);   // a row of the code: opened
                WaitUntil(() => _openedUrls.Count == 1);
                PushLine(i, "/exit");
            });

        await RunAsync(input);

        Assert.StartsWith(ServeAddress + "/", Assert.Single(_openedUrls), StringComparison.Ordinal);
    }

    /// <summary>
    /// A double-click on the HTTPS tab's link signs in as its tab says (2026-12-30, the review's #16): on the internet (Funnel) once, never with the token,
    /// and the page at an address Serve gave is the app's own, so the model never drives it. Another tab's link stays as <i>Sign-in mode</i> has it.
    /// </summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task ADoubleClickOnATabsLink_SignsInAsTheTabSays(bool https, bool funnel)
    {
        HttpsReady();
        _settings.Update(d => { d.WebOpenLinksIn = NeonSidekick.Web.OpenLinksIn.DefaultBrowser; d.WebBrowserSignInMode = NeonSidekick.Web.WebSignInMode.UrlWithToken; });
        ServeAnswers(_ => new TailscaleServeResult(ServeAddress, funnel, []));
        string address = https ? ServeAddress : "http://localhost:8765";
        bool? own = null;
        var input = WhenIdle(
            i =>
            {
                var link = new WebUiLink(address + "/signin?once=shown", https ? WebUiLinkKind.Https : WebUiLinkKind.Localhost);
                _running!.OpenLinkLine(link, once: funnel, link.Url, _running.FlowForTests);
                WaitUntil(() => _openedUrls.Count == 1);
                own = _running.IsOwnPage(new Uri(ServeAddress + "/"));
                PushLine(i, "/exit");
            });

        await RunAsync(input);

        string opened = Assert.Single(_openedUrls);
        Assert.StartsWith(address + "/signin?", opened, StringComparison.Ordinal);
        Assert.Equal(https && funnel, opened.Contains("?" + WebUiAuth.OnceQuery + "=", StringComparison.Ordinal));
        Assert.Equal(!(https && funnel), opened.Contains(Token, StringComparison.Ordinal));
        Assert.Equal(https, own);
    }

    /// <summary>
    /// The HTTPS tab's double-click where another copy of the app answers (2026-12-31, the last-10 review's #20: its Web UI was sent this one's link): nothing opens,
    /// no one-time code is made, and one line says so.
    /// </summary>
    [Fact]
    public async Task ADoubleClickOnTheHttpsTabsLink_OpensNothing_WhereAnotherCopyAnswers()
    {
        HttpsReady();
        ServeAnswers(_ => new TailscaleServeResult(ServeAddress, false, []));
        string? asked = null;
        _webUiAnswers = (address, _) => { asked = address; return Task.FromResult(false); };
        bool? own = null;
        var input = WhenIdle(
            i =>
            {
                var link = new WebUiLink(ServeAddress + "/signin?once=shown", WebUiLinkKind.Https);
                _running!.OpenLinkLine(link, once: true, link.Url, _running.FlowForTests);
                WaitUntil(() => _console.Output.Contains("doesn't answer at", StringComparison.Ordinal));
                own = _running.IsOwnPage(new Uri(ServeAddress + "/"));
                PushLine(i, "/exit");
            });

        string output = await RunAsync(input);

        Assert.Empty(_openedUrls);
        Assert.Equal(ServeAddress, asked);
        Assert.False(own);
        Assert.Equal(1, Count(output, "doesn't answer at"));
        Assert.DoesNotContain("?" + WebUiAuth.OnceQuery + "=", output, StringComparison.Ordinal);
    }

    /// <summary>
    /// The localhost tab under <c>local</c> has no QR code (2026-11-08, the user's call: a phone that scans it opens its own localhost), but keeps its
    /// link and the note on how a phone gets in; the HTTPS tab beside it keeps its code.
    /// </summary>
    [Fact]
    public async Task TheLocalhostTab_HasNoQrCode_TheHttpsTabKeepsIts()
    {
        _webUiHost = _ => new RecordingHost();
        _settings.Update(d => { d.TtsOutput = false; d.WebUi = true; d.WebUiReach = "local"; });
        _console.Profile.Width = 160;
        _console.Profile.Height = 60;
        _geometry = new ScreenGeometry(() => null);
        var input = WhenIdle(
            i =>
            {
                PushLine(i, "/webui");
                i.Push(Keys.Escape);
            },
            i => PushLine(i, "/exit"));

        string output = await RunAsync(input);

        Assert.DoesNotContain(output.Split('\n'), QrView.IsQrRow);
        Assert.Contains("http://localhost:", output, StringComparison.Ordinal);
        Assert.Contains(WebUiText.LocalPaneNote + WebUiText.LocalSetupPointer, output);   // the pane's own words since 2026-12-23
        Assert.DoesNotContain(WebUiText.LocalOnlyNote, output);
        Assert.Contains(WebUiText.LinkOnlyOpenHint, output);
        Assert.DoesNotContain(WebUiText.ScanHint, output);
        Assert.Contains(WebUiText.LocalLinkHint, output);       // review P1-5
        Assert.Contains(WebUiText.LinkTokenWarning, output);    // review P2-1: no code to name
        Assert.DoesNotContain(WebUiText.TokenWarning, output);
        // One blank row between the hint and the link, as on the other tabs (review P3-2).
        string[] rows = output.Split('\n').Select(r => r.TrimEnd()).ToArray();
        int link = Array.FindIndex(rows, r => r.StartsWith("http://localhost:", StringComparison.Ordinal));
        Assert.True(link >= 2, output);
        Assert.Equal("", rows[link - 1]);
        Assert.Equal(WebUiText.LocalLinkHint, rows[link - 2].Trim());
    }

    [Fact]
    public async Task UnderLocal_TheHttpsTab_KeepsItsQrCode()
    {
        HttpsReady();
        ServeAnswers(_ => new TailscaleServeResult(ServeAddress, false, []));
        _console.Profile.Width = 160;
        _console.Profile.Height = 90;
        var input = WhenIdle(
            i =>
            {
                PushLine(i, "/webui");   // opens on the HTTPS tab, the first
                i.Push(Keys.Escape);
            },
            i => PushLine(i, "/exit"));

        string output = await RunAsync(input);

        Assert.Contains(output.Split('\n'), QrView.IsQrRow);
        Assert.Contains(WebUiText.LinkOpenHint, output);
        Assert.DoesNotContain(WebUiText.LocalPaneNote, output);   // the reach line names the HTTPS address instead
    }

    /// <summary>The copy notice names localhost's limit for its link alone (2026-11-08): a lan address, or the HTTPS link, keeps the plain one.</summary>
    [Fact]
    public void TheCopyNotice_SaysLocalhostsLimit_ForItsLinkAlone()
    {
        Assert.Equal("(📱 the sign-in link is on the clipboard: it holds the token, so paste it only where you trust. It's localhost, so only this computer opens it; a phone needs lan or Tailscale Serve)", WebUiText.LocalCopiedNotice);
        Assert.Equal(WebUiText.LocalCopiedNotice, WebUiText.CopiedNoticeFor(new WebUiLink("http://localhost:8765/signin?t=x", WebUiLinkKind.Localhost)));
        Assert.Equal(WebUiText.CopiedNotice, WebUiText.CopiedNoticeFor(new WebUiLink("http://192.168.1.217:8765/signin?t=x")));
        Assert.Equal(WebUiText.CopiedNotice, WebUiText.CopiedNoticeFor(new WebUiLink(ServeAddress + "/signin?t=x", WebUiLinkKind.Https)));
        Assert.Equal("Double-click the link to open it on this PC. Alt+C copies the link.", WebUiText.LinkOnlyOpenHint);   // a bare c starts a find
        Assert.Equal("Double-click the link or the QR code to open it on this PC. Alt+C copies the link.", WebUiText.LinkOpenHint);
    }
}

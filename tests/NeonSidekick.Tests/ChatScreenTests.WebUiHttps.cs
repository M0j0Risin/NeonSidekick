using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/webui</c>'s HTTPS address on the screen (2026-10-31, plan in-the-past-we-ve-iterative-seahorse): Tailscale Serve's address (a fake seam)
/// first, copied by <c>/webui copy</c> and the pane's copy, <c>off</c> and a typed address, the hints (another port, a failed ask, a broken saved
/// value), Funnel's note after a copy, and the shown tab kept by its title when the HTTPS tab comes between two passes. The 5 s reuse is the
/// detector's (2026-11-01, the review's P2-9: <c>TailscaleServeTests</c>); the fake here answers every pass.
/// </summary>
public partial class ChatScreenTests
{
    /// <summary>Tailscale Serve's rules for the screen; null (the default) = none (not Windows).</summary>
    private Func<int, CancellationToken, Task<TailscaleServeResult?>>? _tailscaleServe;

    private const string ServeAddress = "https://hoopdiethink.tail9511ae.ts.net";

    /// <summary>A Serve seam that answers <paramref name="answer"/> and counts its calls.</summary>
    private Func<int> ServeAnswers(Func<int, TailscaleServeResult?> answer)
    {
        int calls = 0;
        _tailscaleServe = (_, _) => Task.FromResult(answer(++calls));
        return () => calls;
    }

    private void HttpsReady(string address = WebUiHttpsSetting.Auto)
    {
        // local: the links are the HTTPS one and localhost's alone, whatever this machine's adapters.
        _settings.Update(d => { d.TtsOutput = false; d.WebUi = true; d.WebUiReach = "local"; d.WebUiHttpsAddress = address; });
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        _webUiHost = _ => new RecordingHost();
    }

    [Fact]
    public async Task WebUiCopy_CopiesTheHttpsLink_WhenServeForwardsToThePort()
    {
        HttpsReady();
        var calls = ServeAnswers(_ => new TailscaleServeResult(ServeAddress, false, []));
        var input = WhenIdle(i => PushLine(i, "/webui copy"), i => PushLine(i, "/webui copy"), i => PushLine(i, "/exit"));

        await RunAsync(input);

        Assert.Equal(2, _copied.Count);
        Assert.All(_copied, c => Assert.StartsWith(ServeAddress + "/signin?t=", c, StringComparison.Ordinal));
        Assert.Equal(2, calls());   // the screen keeps nothing: the detector does (2026-11-01)
    }

    /// <summary>
    /// A funneled address under <c>local</c> copies a one-time link, never the token's (2026-11-02, review P12-5, the user's call: the pin moved
    /// from <c>?t=</c>), and Funnel's note still follows.
    /// </summary>
    [Fact]
    public async Task WebUiCopy_OfAFunneledHttpsLink_SaysSoAfterTheCopy()
    {
        HttpsReady();
        ServeAnswers(_ => new TailscaleServeResult(ServeAddress, true, []));
        var input = WhenIdle(i => PushLine(i, "/webui copy"), i => PushLine(i, "/exit"));

        string output = await RunAsync(input);

        Assert.StartsWith(ServeAddress + "/signin?" + WebUiAuth.OnceQuery + "=", Assert.Single(_copied), StringComparison.Ordinal);
        Assert.Contains(WebUiText.OnceCopiedNotice, output);
        Assert.Contains(WebUiText.FunnelNote, output);   // local: Funnel's requests are let in
    }

    /// <summary>
    /// The pane's funneled HTTPS tab (2026-11-02, review P12-5): a one-time link, kept from one opening to the next while it's unused, a fresh one
    /// once it's used; a copy mints its own; no token link at that address anywhere. The tailnet's address keeps the token's link (the test above).
    /// </summary>
    [Fact]
    public async Task AFunneledHttpsLink_IsOneTime_ThePanesKeptWhileUnused_ACopyItsOwn()
    {
        HttpsReady();
        ServeAnswers(_ => new TailscaleServeResult(ServeAddress, true, []));
        _console.Profile.Width = 160;   // the note on one row, below the QR code
        _console.Profile.Height = 90;
        RecordingHost? host = null;
        _webUiHost = _ => host = new RecordingHost();
        string Once(int n) => WebUiAuth.OnceLinkAt(ServeAddress, "code" + n.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var input = WhenIdle(
            i =>
            {
                PushLine(i, "/webui");
                i.Push(Keys.Escape);
            },
            i =>
            {
                PushLine(i, "/webui");
                i.Push(Keys.Escape);
            },
            i =>
            {
                host!.SpendAll();
                PushLine(i, "/webui");
                i.Push(Keys.Escape);
            },
            i => PushLine(i, "/webui copy"),
            i => PushLine(i, "/exit"));

        string output = await RunAsync(input);

        Assert.DoesNotContain(ServeAddress + "/signin?t=", output);
        Assert.Contains(Once(1), output);
        Assert.Contains(Once(2), output);   // the third opening, after the first was used
        Assert.DoesNotContain(Once(4), output);
        Assert.Contains(WebUiText.OnceLinkPaneNote, output);   // the pane's own words since 2026-12-23
        Assert.DoesNotContain(WebUiText.OnceLinkNote, output);
        Assert.Equal(Once(3), Assert.Single(_copied));
        Assert.Contains(WebUiText.OnceCopiedNotice, output);
    }

    [Fact]
    public async Task ThePane_OpensOnTheHttpsTab_HeadedByServesNote_AndItsCopyCopiesTheHttpsLink()
    {
        HttpsReady();
        ServeAnswers(_ => new TailscaleServeResult(ServeAddress, false, []));
        var input = WhenIdle(
            i =>
            {
                PushLine(i, "/webui");
                i.Push(Keys.Alt(WebUiText.CopyKey), Keys.Escape);
            },
            i => PushLine(i, "/exit"));

        string output = await RunAsync(input);

        Assert.Contains(WebUiText.HttpsTabTitle + " · localhost", output);   // the HTTPS tab first
        Assert.Contains(WebUiText.HttpsDetectedNote, output);
        Assert.Contains("Reach: local — localhost only" + WebUiText.LocalPlusHttps, output);
        Assert.StartsWith(ServeAddress + "/signin?t=", Assert.Single(_copied), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Off_ShowsNoHttpsTab_AndATypedAddress_WinsWithoutAskingServe()
    {
        HttpsReady(WebUiHttpsSetting.Off);
        var calls = ServeAnswers(_ => new TailscaleServeResult(ServeAddress, false, []));
        var input = WhenIdle(
            i => PushLine(i, "/webui copy"),
            i =>
            {
                _settings.Update(d => d.WebUiHttpsAddress = "https://proxy.example:8443");
                PushLine(i, "/webui copy");
            },
            i => PushLine(i, "/exit"));

        await RunAsync(input);

        Assert.Equal(0, calls());
        Assert.StartsWith("http://localhost:", _copied[0], StringComparison.Ordinal);
        Assert.StartsWith("https://proxy.example:8443/signin?t=", _copied[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARuleForAnotherPort_IsNamedInThePanesStatus()
    {
        HttpsReady();
        ServeAnswers(_ => new TailscaleServeResult(null, false, [8766], FreeServePort: 443));
        var input = WhenIdle(
            i =>
            {
                PushLine(i, "/webui");
                i.Push(Keys.Escape);
            },
            i => PushLine(i, "/exit"));

        string output = await RunAsync(input);

        Assert.Contains(WebUiText.ServeNoRuleHint(AppSettingsData.DefaultWebUiPort, 443), output);
        Assert.Contains("Tailscale Serve has no rule for port 8765: tailscale serve --bg 8765 adds one.", output);
        Assert.DoesNotContain(WebUiText.HttpsTabTitle + " · ", output);
    }

    [Fact]
    public async Task AFailedAsk_AndABrokenSavedValue_AreHintedAt()
    {
        HttpsReady("htps:/oops");
        var calls = ServeAnswers(_ => new TailscaleServeResult(null, false, [], Failure: WebUiText.ServeFailureStatus(403)));
        var input = WhenIdle(
            i =>
            {
                PushLine(i, "/webui");
                i.Push(Keys.Escape);
            },
            i => PushLine(i, "/exit"));

        string output = await RunAsync(input);

        Assert.True(calls() >= 1);   // a broken value is detected as auto is
        Assert.Contains("Tailscale Serve couldn't be asked (HTTP 403): no HTTPS tab.", output);
        Assert.Contains(WebUiText.HttpsSettingBrokenHint, output);
    }

    [Fact]
    public async Task ATypedAddress_CountsOnlyWhileServing()
    {
        HttpsReady("https://proxy.example:8443");
        _settings.Update(d => d.WebUi = false);
        var input = WhenIdle(
            i =>
            {
                PushLine(i, "/webui");
                i.Push(Keys.Escape);
            },
            i => PushLine(i, "/exit"));

        string output = await RunAsync(input);

        Assert.Contains("Reach: local — localhost only", output);
        Assert.DoesNotContain(WebUiText.LocalPlusHttps, output);   // not serving: no HTTPS address, typed or found
    }

    // ── The Set up HTTPS tab (2026-12-23, the user's ask) ──

    /// <summary>How far Tailscale is, for the setup tab; null (the default) = can't tell, as off Windows.</summary>
    private Func<TailscaleServeResult?, CancellationToken, Task<TailscaleSetup>>? _tailscaleSetup;

    private Func<int> SetupAnswers(Func<TailscaleSetup> state)
    {
        int calls = 0;
        _tailscaleSetup = (_, _) => { calls++; return Task.FromResult(state()); };
        return () => calls;
    }

    /// <summary>The tab is after the addresses, never the one opened on; its steps follow the state, and Alt+C on it copies the command alone.</summary>
    [Theory]
    [InlineData(TailscaleSetup.NotInstalled)]
    [InlineData(TailscaleSetup.NotConnected)]
    [InlineData(TailscaleSetup.HttpsOff)]
    [InlineData(TailscaleSetup.HttpsOn)]
    public async Task TheSetupTab_ShowsTheStatesSteps_AndCopiesTheCommand(TailscaleSetup far)
    {
        HttpsReady();
        ServeAnswers(_ => far is TailscaleSetup.HttpsOff or TailscaleSetup.HttpsOn ? new TailscaleServeResult(null, false, [], FreeServePort: 8443) : null);
        SetupAnswers(() => far);
        var input = WhenIdle(
            i =>
            {
                PushLine(i, "/webui");
                i.Push(Keys.Alt(WebUiText.CopyKey), Keys.Right, Keys.Alt(WebUiText.CopyKey), Keys.Escape);
            },
            i => PushLine(i, "/exit"));

        string output = await RunAsync(input);

        int? servePort = far is TailscaleSetup.HttpsOff or TailscaleSetup.HttpsOn ? 8443 : 443;
        string command = WebUiText.ServeCommand(servePort.Value, AppSettingsData.DefaultWebUiPort);
        Assert.Contains("localhost · " + WebUiText.SetupTabTitle + " │", output);
        Assert.Contains("⧉  copy │ " + WebUiText.CheckButton, output);
        Assert.Contains(WebUiText.LocalPaneNote + WebUiText.LocalSetupPointer, output);
        foreach (string line in WebUiText.SetupTabText(far, servePort, AppSettingsData.DefaultWebUiPort, OperatingSystem.IsMacOS()).Split('\n').Where(l => l.Length > 0))
        {
            Assert.Contains(line.Trim(), output);
        }

        Assert.Equal(2, _copied.Count);
        Assert.StartsWith("http://localhost:", _copied[0], StringComparison.Ordinal);   // opened on the address, not on the steps
        Assert.Equal(command, _copied[1]);
        Assert.Contains(WebUiText.SetupCopiedNotice, output);
    }

    /// <summary>Alt+K asks Tailscale again: once Serve has the rule, the tab is gone and the pane opens on the HTTPS one.</summary>
    [Fact]
    public async Task TheSetupTabsCheck_FindsTheAddress_AndOpensOnTheHttpsTab()
    {
        HttpsReady();
        bool served = false;
        ServeAnswers(_ => served ? new TailscaleServeResult(ServeAddress, false, []) : new TailscaleServeResult(null, false, [], FreeServePort: 443));
        SetupAnswers(() => { served = true; return TailscaleSetup.HttpsOn; });   // the command is run while the tab is read
        var input = WhenIdle(
            i =>
            {
                PushLine(i, "/webui");
                i.Push(Keys.Right, Keys.Alt(WebUiText.CheckKey), Keys.Alt(WebUiText.CopyKey), Keys.Escape);
            },
            i => PushLine(i, "/exit"));

        string output = await RunAsync(input);

        Assert.StartsWith(ServeAddress + "/signin?t=", Assert.Single(_copied), StringComparison.Ordinal);
        string after = output[output.IndexOf(WebUiText.HttpsDetectedNote, StringComparison.Ordinal)..];
        Assert.DoesNotContain(WebUiText.SetupTabTitle, after);
        Assert.DoesNotContain(WebUiText.CheckButton, after);
    }

    /// <summary>No setup tab with HTTPS address off, typed or found, nor with the Web UI off; and /webui copy never asks how far Tailscale is.</summary>
    [Fact]
    public async Task TheSetupTab_IsThereOnlyWhileDetectingFoundNothing()
    {
        HttpsReady(WebUiHttpsSetting.Off);
        bool served = false;
        ServeAnswers(_ => served ? new TailscaleServeResult(ServeAddress, false, []) : null);
        var calls = SetupAnswers(() => TailscaleSetup.NotInstalled);
        void Look(ScriptedInput i)
        {
            PushLine(i, "/webui");
            i.Push(Keys.Escape);
        }

        var input = WhenIdle(
            Look,
            i =>
            {
                _settings.Update(d => d.WebUiHttpsAddress = "https://proxy.example:8443");
                Look(i);
            },
            i =>
            {
                served = true;
                _settings.Update(d => d.WebUiHttpsAddress = WebUiHttpsSetting.Auto);
                Look(i);
            },
            i =>
            {
                served = false;
                PushLine(i, "/webui copy");
            },
            i =>
            {
                PushLine(i, "/webui off");
                Look(i);
            },
            i => PushLine(i, "/exit"));

        string output = await RunAsync(input);

        Assert.Equal(0, calls());
        Assert.DoesNotContain(WebUiText.SetupTabTitle, output);
        Assert.Contains(WebUiText.LocalPaneNote, output);   // off: how a phone gets in, with no tab to point at
        Assert.Contains("Web UI: off (Alt+E turns it on)", output);
    }

    /// <summary>
    /// A double-click on step 1's line opens Tailscale's download page and nothing else: the address tabs' double-click opens the Web UI with the
    /// sign-in token on the link, which must never go to another site.
    /// </summary>
    [Fact]
    public async Task TheSetupTabsDownloadLine_OpensTheDownloadPageAlone()
    {
        HttpsReady();
        const int top = 100;
        _console.Profile.Height = 60;
        _geometry = new ScreenGeometry(() => null, () => top);
        ServeAnswers(_ => null);
        SetupAnswers(() => TailscaleSetup.NotInstalled);
        int line = Array.FindIndex(WebUiText.SetupTabText(TailscaleSetup.NotInstalled, 443, AppSettingsData.DefaultWebUiPort, OperatingSystem.IsMacOS()).Split('\n'),
            l => l.Contains(WebUiText.TailscaleDownloadUrl, StringComparison.Ordinal));
        Assert.True(line >= 0);
        int opened = -1;
        StepsWhenIdle(
            i => { PushLine(i, "/webui"); i.Push(Keys.Right); },
            i => { i.PushClick(8, top + 2 + line + 1); i.PushClick(8, top + 2 + line + 1); },   // the step under it: nothing
            i => { opened = _openedUrls.Count; i.PushClick(8, top + 2 + line); i.PushClick(8, top + 2 + line); },
            i => { i.Push(Keys.Escape); PushLine(i, "/exit"); });

        await RunAsync();

        Assert.Equal(0, opened);
        Assert.Equal("https://tailscale.com/download", Assert.Single(_openedUrls));
    }

    /// <summary>
    /// Pass 51: the HTTPS tab appears between two passes (Serve answered between them) while the localhost tab is shown, so the pane
    /// reopens on the localhost tab by its title, not on the index that now holds the HTTPS one; its copy copies localhost's link again.
    /// </summary>
    [Fact]
    public async Task TheShownTab_IsKeptByItsTitle_WhenTheHttpsTabComesBetweenTwoPasses()
    {
        HttpsReady();
        var calls = ServeAnswers(n => n == 1 ? null : new TailscaleServeResult(ServeAddress, false, []));
        var input = WhenIdle(
            i =>
            {
                PushLine(i, "/webui");
                i.Push(Keys.Alt(WebUiText.CopyKey), Keys.Alt(WebUiText.CopyKey), Keys.Escape);
            },
            i => PushLine(i, "/exit"));

        await RunAsync(input);

        Assert.True(calls() >= 2);
        Assert.Equal(2, _copied.Count);
        Assert.All(_copied, c => Assert.StartsWith("http://localhost:", c, StringComparison.Ordinal));
    }
}

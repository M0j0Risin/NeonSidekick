using NeonSidekick.App;
using NeonSidekick.Mcp;
using NeonSidekick.Settings;
using NeonSidekick.Speech;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using Spectre.Console;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

/// <summary>The <c>/mcp</c> pane (2026-09-20) over in-process pipe servers: the server flips that connect and disconnect, the tool flips, the edit rows, the reload, the Options tab, the refusals.</summary>
public partial class McpMenuTests : IAsyncDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
    private readonly TestConsole _console = new TestConsole().Interactive();
    /// <summary>The console's output with the strips' badges taken off (<see cref="TabStrips.Unbadged"/>, 2026-10-07): the fixture's own rows move them.</summary>
    private string Output => MenuLayout.Rows(TabStrips.Unbadged(_console.Output));
    private readonly AppSettings _settings;
    private readonly ManualTimeProvider _time = new();
    private readonly FakeSynthesizer _synth = new();
    private readonly SpeechSession _speech;
    private readonly InProcessMcpServers _servers = new();
    private readonly McpSession _session;
    private readonly List<string> _opened = [];

    public McpMenuTests()
    {
        _console.Profile.Width = 100;
        _settings = new AppSettings(_dir);
        _settings.Update(d => { d.TtsOutput = true; d.TtsSource = "http"; d.TtsHttpUrl = "http://localhost:8880/v1"; d.ToolsDisabled = []; d.McpServers = true; });
        _speech = new SpeechSession(_ => _synth, _ => new FakeAudioPlayback(), new ModelStore(Path.Combine(_dir, "models"), new HttpClient(new StubHttpMessageHandler())));
        _servers.Tools("chrome", ("navigate", "Opens a page."));
        _session = new McpSession(_settings, _servers.Transport, _time);
    }

    private const string FakeBrowserPath = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe";

    private const string Two = """{ "mcpServers": { "docker": { "command": "docker", "args": ["mcp", "gateway", "run"] }, "chrome": { "url": "http://localhost:9/mcp" } } }""";

    public async ValueTask DisposeAsync()
    {
        await _session.DisposeAsync();
        await _servers.DisposeAsync();
        _speech.Dispose();
        _settings.Dispose();
        _console.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    /// <summary>The profile file written and the session connected, so the pane opens on live rows.</summary>
    private async Task ConnectedAsync(string json = Two)
    {
        Directory.CreateDirectory(NeonSidekick.Settings.Profiles.ConfigsDirectory(_settings.ProfileDirectory));
        File.WriteAllText(McpConfigFile.ProfilePath(_settings.ProfileDirectory), json);
        await _session.ConnectAllAsync(_settings.Current, null, CancellationToken.None);
    }

    private McpFacts Facts()
    {
        var effective = _settings.Current;
        return new McpFacts(_session.Servers, _session.Problems, effective.McpServers, effective.LlmOfferTools, ToolsText.DisabledSet(effective.ToolsDisabled), _session.ProfilePath, _session.GlobalPath);
    }

    private void Push(params ConsoleKeyInfo[] keys)
    {
        foreach (var key in keys)
        {
            _console.Input.PushKey(key);
        }
    }

    private (McpMenu Menu, ScreenPane Pane, SettingsMenu Settings) PaneMenu()
    {
        _console.Profile.Height = 40;
        var pane = new ScreenPane(_console, new ScreenGeometry(() => null), new ManualTimeProvider()) { Hint = () => "idle" };
        var keys = new KeySource(_console.Input, TimeSpan.FromMilliseconds(1));
        var menuPane = new MenuPane(pane, keys);
        var settings = new SettingsMenu(new ConsoleWithInput(pane, keys), _settings, _ => null, new InputLine(pane, keys), new TranscriptRenderer(pane), _speech, menuPane, _ => FakeBrowserPath);
        var menu = new McpMenu(Facts, _session, _settings, settings, new TranscriptRenderer(pane), menuPane, _opened.Add, () => _settings.Current);
        pane.Show();
        return (menu, pane, settings);
    }

    private static string Rule(int width) => new(ScreenPane.RuleGlyph, width);

    /// <summary>A heading row as the pane prints it at the fixture's 100 columns (2026-10-03): <paramref name="text"/>, a space, the rule to the edge.</summary>
    private static string Heading(string text) => text + " " + Rule(100 - TextCells.Width(text) - 1);

    /// <summary>A tab's rows, then the blank rows that hold every tab at its pane's tallest tab's height (2026-10-01), then the rule under the list.</summary>
    private void AssertTabEnds(string rows, int width) =>
        Assert.Matches(new System.Text.RegularExpressions.Regex(System.Text.RegularExpressions.Regex.Escape(rows) + "(?:(?: |  [^\n]*)\n)*" + System.Text.RegularExpressions.Regex.Escape(Rule(width))), Output);

    private string Titled(string row) => row + new string(' ', _console.Profile.Width - 2 - TextCells.Width(row)) + ScreenPane.CloseGlyph;

    /// <summary>The Servers tab's headings (2026-10-10, the user's ask): the servers with their count, the files' rows after a gap.</summary>
    private static string ServersHeading(int count) => Heading("── Servers · " + count);

    private static readonly string FilesHeading = "  \n" + Heading("── Files");

    /// <summary>The strip as the pane prints it. Pinned.</summary>
    private const string Strip = McpText.Label + " │ Servers · Tools · Options ";

    /// <summary>The Tools tab's servers on the second strip (2026-10-10) as the pane prints it, the fixture's two connected.</summary>
    private static readonly string Servers = Markup.Remove(InfoPane.SubStripRows(McpText.Label, ["All", "docker", "chrome"], 0, 100)[0]);

    [Fact]
    public async Task OnThePane_OpensOnTheFirstServer_TheThreeTabsOnTheStrip()
    {
        await ConnectedAsync();
        var (menu, pane, settings) = PaneMenu();
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        Assert.Contains("\n" + Titled(Strip) + "\n \n" + ServersHeading(2) + "\n▸ docker      on   connected · 2 tools  stdio: docker mcp gateway run\n  chrome      on   connected · 1 tool  http: http://localhost:9/mcp\n" + FilesHeading + "\n  Edit profile mcp.json\n  Edit global mcp.json\n  Reload\n" + Rule(100) + "\n  " + McpText.StatusConnected(2) + ": ", Output);   // the cursor's server whole under the list (2026-10-07): its tools by name   // the footer's rule and blank slab (2026-10-04; the rule and slab 2026-10-05), then a blank row to the Tools tab's height
        Assert.Contains(MenuFilter.Fitted(McpText.ServersKeys, 99), Output);   // 118 cells since the s key (2026-11-21): at 100 columns its pieces go, Esc stays
        Assert.Equal(SettingsMenu.Title, settings.Root);
        Assert.False(pane.OverlayOpen);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_SpaceOnAServer_FlipsItOff_AndDisconnects_EnterFlipsItOn_AndConnects()
    {
        await ConnectedAsync();
        var (menu, pane, _) = PaneMenu();
        Push(Keys.Char(' '));                      // docker off
        Push(Keys.Enter);                          // docker on again
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Empty(_settings.Current.McpServersDisabled);
        // The status lines stack under the strip, a blank row over and under them (2026-12-30): the flip, then what the connect or disconnect did.
        Assert.Contains("\n" + Titled(Strip) + "\n \n  · 🔌 docker: off\n  · 🔌 docker: stopped\n \n" + ServersHeading(2) + "\n▸ docker      off  stdio: docker mcp gateway run\n", Output);
        Assert.Contains("\n" + Titled(Strip) + "\n \n  · 🔌 docker: on\n  · 🔌 connecting docker…\n  · 🔌 docker: connected, 2 tools\n \n" + ServersHeading(2) + "\n▸ docker      on   connected · 2 tools  stdio: docker mcp gateway run\n", Output);
        Assert.Equal(["docker", "chrome", "docker"], _servers.Requested.Select(r => r.Name));
        Assert.Equal(3, _session.Tools.Count);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_AFlipOff_IsSaved_AndStaysOffAtTheNextConnect()
    {
        await ConnectedAsync();
        var (menu, pane, _) = PaneMenu();
        Push(Keys.Down, Keys.Enter);               // chrome off
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(["chrome"], _settings.Current.McpServersDisabled);
        Assert.Contains("  · 🔌 chrome: stopped\n", Output);
        await _session.ConnectAllAsync(_settings.Current, null, CancellationToken.None);
        Assert.Equal([McpState.Connected, McpState.Off], _session.Servers.Select(s => s.State));
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_EnterOnAFailedServer_Retries()
    {
        _servers.Failing.Add("chrome");
        await ConnectedAsync();
        Assert.Equal(McpState.Failed, _session.Servers[1].State);
        _servers.Failing.Clear();
        var (menu, pane, _) = PaneMenu();
        Push(Keys.Down, Keys.Enter);               // chrome: retry, nothing saved
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Empty(_settings.Current.McpServersDisabled);
        Assert.Contains("  chrome      on   failed: no such command: http://localhost:9/mcp  http: http://localhost:9/mcp\n", Output);
        Assert.Contains("  · 🔌 chrome: connected, 1 tool\n", Output);
        Assert.Equal(McpState.Connected, _session.Servers[1].State);
        pane.Dispose();
    }

    /// <summary>The server dropped and its row marked (2026-11-19), waited for on the watcher's thread.</summary>
    private async Task DroppedAsync(string name)
    {
        await _servers.Drop(name);
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (_session.Servers.Single(s => s.Name == name).Dropped is null)
        {
            Assert.True(DateTime.UtcNow < deadline, name + " never marked dropped");
            await Task.Delay(10);
        }
    }

    [Fact]
    public async Task OnThePane_EnterOnADroppedServer_ReconnectsIt_FromTheConnectedConfig_SavingNothing()
    {
        await ConnectedAsync();
        File.WriteAllText(McpConfigFile.ProfilePath(_settings.ProfileDirectory), """{ "mcpServers": { "docker": { "command": "docker2" }, "chrome": { "url": "http://localhost:9/mcp" } } }""");
        await DroppedAsync("docker");
        var (menu, pane, _) = PaneMenu();
        Push(Keys.Enter);                          // docker: reconnect, not off
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Empty(_settings.Current.McpServersDisabled);
        Assert.Contains("▸ docker      on   " + McpText.StatusDropped, Output);
        Assert.Contains("  · 🔌 connecting docker…\n  · 🔌 docker: connected, 2 tools\n", Output);
        Assert.Equal(["docker", "chrome", "docker"], _servers.Requested.Select(r => r.Name));
        Assert.Equal("docker", _servers.Requested[^1].Config.Command);   // the connected config: the edit waits for a reload
        Assert.Null(_session.Servers[0].Dropped);
        Assert.Equal(McpState.Connected, _session.Servers[0].State);
        Assert.Empty(_session.TakeNotices());   // the pane said how it went
        pane.Dispose();
    }

    [Fact]
    public async Task MidTurn_EnterOnADroppedServer_IsRefused_AndReconnectsNothing()
    {
        await ConnectedAsync();
        await DroppedAsync("docker");
        var (menu, pane, _) = PaneMenu();
        Push(Keys.Enter);
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None, midTurn: true);

        PaneMessage.AssertOnRule(Output, SettingsMenu.NotWhileReplyRunsNotice);
        Assert.Equal(2, _servers.Requested.Count);
        Assert.NotNull(_session.Servers[0].Dropped);
        Assert.Empty(_settings.Current.McpServersDisabled);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_AFailedConnect_IsAnErrorOnTheStatusLine()
    {
        await ConnectedAsync();
        _settings.Update(d => d.McpServersDisabled = ["chrome"]);
        await _session.ConnectAllAsync(_settings.Current, null, CancellationToken.None);
        _servers.Failing.Add("chrome");
        var (menu, pane, _) = PaneMenu();
        Push(Keys.Down, Keys.Enter);               // chrome on: the connect fails
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Empty(_settings.Current.McpServersDisabled);
        Assert.Contains("\n \n  · 🔌 chrome: on\n  · 🔌 connecting chrome…\n  ✗ chrome failed: no such command: http://localhost:9/mcp\n \n" + ServersHeading(2) + "\n  docker      on   connected · 2 tools  stdio: docker mcp gateway run\n▸ chrome      on   failed: no such command: http://localhost:9/mcp", Output);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_MasterOff_EnterOrSpaceOnAServer_AnswersTheNotice_SavesNothing_NoReloadRow()
    {
        // Later on 2026-09-20 (the user's ask): with the master switch off the server rows are inert — the
        // Options tab is the way in — the reload row is left out, and the edit rows still work.
        await ConnectedAsync();
        _settings.Update(d => { d.McpServers = false; d.McpServersDisabled = ["docker"]; });
        await _session.ConnectAllAsync(_settings.Current, null, CancellationToken.None);
        var (menu, pane, _) = PaneMenu();
        Push(Keys.Enter);                          // docker: the notice, nothing saved
        Push(Keys.Char(' '));                      // Space the same
        Push(Keys.Down, Keys.Down, Keys.Enter);    // past chrome: edit profile mcp.json still opens
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(["docker"], _settings.Current.McpServersDisabled);
        PaneMessage.AssertOnRule(Output, McpText.OffNotice, " \n  " + McpText.OffLine + "\n" + ServersHeading(2) + "\n▸ docker      off  stdio: docker mcp gateway run\n  chrome      on   off  http: http://localhost:9/mcp\n" + FilesHeading + "\n  Edit profile mcp.json\n  Edit global mcp.json\n" + Rule(100) + "\n  ");
        Assert.Contains(" · stdio: docker mcp gateway run", Output);   // the footer's last line: the scope and the transport (2026-10-07)
        PaneMessage.AssertOnRule(Output, McpText.OffNotice, " \n  " + McpText.OffLine + "\n" + ServersHeading(2) + "\n  docker      off  stdio: docker mcp gateway run\n");   // Space's answer, then the cursor moved on under it
        Assert.DoesNotContain("docker: on", Output);
        Assert.DoesNotContain("connecting docker", Output);
        Assert.DoesNotContain("\n  reload\n", Output);
        Assert.Equal([_session.ProfilePath], _opened);
        Assert.Equal(McpState.Off, _session.Servers[0].State);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_TheEditRows_MakeTheFileWhenMissing_AndOpenIt()
    {
        var (menu, pane, _) = PaneMenu();
        Push(Keys.Enter);                          // nothing configured: the cursor opens on edit profile
        Push(Keys.Down, Keys.Enter);               // edit global
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal([_session.ProfilePath, _session.GlobalPath], _opened);
        Assert.Equal(McpConfigFile.EmptyText, File.ReadAllText(_session.ProfilePath));
        Assert.Equal(McpConfigFile.EmptyText, File.ReadAllText(_session.GlobalPath));
        PaneMessage.AssertOnRule(Output, "🔌 opened the profile's mcp.json");
        PaneMessage.AssertOnRule(Output, "🔌 opened the global mcp.json", " \n" + ServersHeading(0) + "\n  " + McpText.NoServersLine + "\n" + FilesHeading + "\n  Edit profile mcp.json\n▸ Edit global mcp.json\n  Reload\n");
        Assert.Contains(McpText.NoServersLine, Output);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_Reload_ReadsTheFileAgain()
    {
        await ConnectedAsync();
        var (menu, pane, _) = PaneMenu();
        File.WriteAllText(McpConfigFile.ProfilePath(_settings.ProfileDirectory), """{ "mcpServers": { "docker": { "command": "docker", "args": ["mcp", "gateway", "run"] }, "fs": { "command": "fs" } } }""");
        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // reload
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        PaneMessage.AssertOnRule(Output, "🔌 reloaded: 1 added, 1 removed, 1 kept");
        Assert.Equal(["docker", "fs"], _session.Servers.Select(s => s.Name));
        Assert.Contains("  fs          on   connected · 2 tools  stdio: fs\n", Output);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_TheToolsTab_FlipsAToolIntoToolsDisabled_ByItsPrefixedName()
    {
        await ConnectedAsync();
        var (menu, pane, _) = PaneMenu();
        Push(Keys.Right);                          // Tools: the cursor on docker__echo
        Push(Keys.Down, Keys.Enter);               // docker__fail off
        Push(Keys.Char(' '));                      // on again
        Push(Keys.Enter);                          // off again
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(["docker__fail"], _settings.Current.ToolsDisabled);
        // The servers' headings are rules with a gap between them (2026-10-03), the /tools look.
        // The band under the list says the cursor's tool whole (2026-10-05, the user's ask: it stood blank on this tab).
        // The Servers tab's headings (2026-10-10) make it the taller: the Tools tab is padded to it before the band.
        PaneMessage.AssertOnRule(Output, "🔌 docker__fail: off", "\n▸ docker__fail      off  asks  Always fails.\n");
        AssertTabEnds("\n" + Titled(Strip) + "\n" + Servers + "\n \n" + Heading("── docker · 1 of 2") + "\n  docker__echo      on   asks  Echoes the text back.\n▸ docker__fail      off  asks  Always fails.\n  \n" + Heading("── chrome · 1") + "\n  chrome__navigate  on   asks  Opens a page.\n", 100);
        Assert.Contains(MenuLayout.Footer(new MenuFooter("Always fails.", McpText.ToolAsksFooter), 100), Output);
        Assert.Contains("\n" + MenuLayout.Footer(new MenuFooter("Echoes the text back.", McpText.ToolAsksFooter), 100), Output);   // the first, before the move; the padding to the Servers tab's height under it (2026-10-10)
        PaneMessage.AssertOnRule(Output, "🔌 docker__fail: on", " \n" + Heading("── docker · 2") + "\n");
        Assert.Contains(ToolsText.OfferedKeys, Output);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_TheToolsTab_TypingFiltersIt_EnterFlipsTheToolShown_TheCursorOnTheFirstLeft()
    {
        // 2026-10-03 (the user's ask): /tools' Offered filter on the MCP tools.
        await ConnectedAsync();
        var (menu, pane, _) = PaneMenu();
        Push(Keys.Right);                          // Tools
        Push("navig".Select(Keys.Char).ToArray());
        Push(Keys.Enter);                          // chrome__navigate off
        Push(Keys.Escape, Keys.Escape);            // cleared, closed

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(["chrome__navigate"], _settings.Current.ToolsDisabled);
        Assert.Contains(MenuFilter.Caption("navig", 1, 3), Output);
        Assert.Contains("\n" + Heading("── chrome · 1") + "\n▸ chrome__navigate  on   asks  Opens a page.\n", Output);
        Assert.Contains(MenuFilter.Hint(ToolsText.OfferedKeys, "navig"), Output);
        pane.Dispose();
    }

    /// <summary>
    /// The Tools tab's servers (2026-10-10, the user's pick): all, then each connected server on the second strip; → walks onto one, its
    /// tools alone under it, and Enter flips the tool of the server shown — chrome's first here, not docker's; the filter runs on it too.
    /// </summary>
    [Fact]
    public async Task OnThePane_TheToolsTab_HoldsASubTabPerServer_AndEnterFlipsTheShownServersTool()
    {
        await ConnectedAsync();
        var (menu, pane, _) = PaneMenu();
        Push(Keys.Right, Keys.Right, Keys.Right);  // Tools: all, docker, chrome
        Push(Keys.Enter);                          // chrome__navigate off
        Push(Keys.Char('z'));                      // a filter nothing in chrome holds
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(["chrome__navigate"], _settings.Current.ToolsDisabled);
        Assert.EndsWith(" │ ↳ All · docker · chrome ", Servers);
        PaneMessage.AssertOnRule(Output, "🔌 chrome__navigate: off", "\n" + Titled(Strip) + "\n" + Servers + "\n \n" + Heading("── chrome · 0 of 1") + "\n▸ chrome__navigate  off  asks  Opens a page.\n");
        Assert.Contains("\n" + Titled(Strip) + "\n" + Servers + "\n \n" + Heading("── docker · 2") + "\n▸ docker__echo      on   asks  Echoes the text back.\n  docker__fail      on   asks  Always fails.\n", Output);   // docker's on the way
        Assert.Contains(MenuFilter.Caption("z", 0, 1), Output);   // the caption counts chrome's one tool
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_OneServerConnected_TheToolsTabIsPlain()
    {
        await ConnectedAsync();
        await _session.DisconnectServerAsync("chrome");
        var (menu, pane, _) = PaneMenu();
        Push(Keys.Right, Keys.Escape);             // Tools

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains("\n" + Titled(Strip) + "\n \n" + Heading("── docker · 2") + "\n", Output);
        Assert.DoesNotContain("↳", Output);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_TheOptionsTab_TheMasterSwitch_ReturnsTheFlag_TheTimeoutTypes()
    {
        await ConnectedAsync();
        var (menu, pane, _) = PaneMenu();
        Push(Keys.Tab, Keys.Tab);                  // Options (Tab past the Tools tab's servers since 2026-10-10)
        Push(Keys.Enter, Keys.Down, Keys.Enter);   // MCP servers: the page, off picked
        Push(Keys.Down, Keys.Enter);               // MCP connect timeout (s): typed over the 30 in the slot
        Push(Keys.Backspace, Keys.Backspace);
        foreach (char c in "45")
        {
            Push(Keys.Char(c));
        }

        Push(Keys.Enter);
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.Mcp, await menu.ShowAsync(CancellationToken.None));

        Assert.False(_settings.Current.McpServers);
        Assert.Equal(45, _settings.Current.McpConnectTimeoutSeconds);
        AssertTabEnds("\n" + Titled(Strip) + "\n \n" + Heading("── Servers") + "\n▸ MCP servers enabled   on\n  MCP connect timeout   30 seconds\n  \n" + Heading("── Pictures") + "\n  MCP keep in sessions  off\n", 100);
        Assert.Contains(McpText.Label + " › MCP servers", Output);
        Assert.Contains("no MCP server is started; the pane still lists the config", Output);
        PaneMessage.AssertOnRule(Output, "MCP servers enabled: off");
        PaneMessage.AssertOnRule(Output, "MCP connect timeout: 45 seconds");
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_TheTimeoutAlone_ReturnsNoFlag_AndABadValueIsRefused()
    {
        var (menu, pane, _) = PaneMenu();
        Push(Keys.Right, Keys.Right, Keys.Down, Keys.Enter);   // the timeout
        Push(Keys.Backspace, Keys.Backspace, Keys.Char('2'), Keys.Enter);          // below the floor
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        Assert.Equal(30, _settings.Current.McpConnectTimeoutSeconds);
        Assert.Contains("MCP connect timeout must be 5 to 300 seconds; keeping 30.", Output);
        Assert.Equal("must be 5 to 300 seconds", SettingsMenu.McpConnectTimeoutRangeError);
        pane.Dispose();
    }

    [Fact]
    public async Task MidTurn_AServerFlipAndTheReloadAreRefused_AToolFlipAndTheEditRowsWork_TheMasterSwitchRefused()
    {
        await ConnectedAsync();
        var (menu, pane, _) = PaneMenu();
        Push(Keys.Enter);                          // docker: refused
        Push(Keys.Down, Keys.Down, Keys.Enter);    // edit profile: fine
        Push(Keys.Down, Keys.Down, Keys.Enter);    // reload: refused
        Push(Keys.Right, Keys.Enter);              // docker__echo off: fine
        Push(Keys.Tab, Keys.Enter);                // MCP servers: refused (Tab past the Tools tab's servers since 2026-10-10)
        Push(Keys.Down, Keys.Enter, Keys.Backspace, Keys.Backspace, Keys.Char('9'), Keys.Char('0'), Keys.Enter);   // the timeout: fine
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None, midTurn: true));

        Assert.Empty(_settings.Current.McpServersDisabled);
        Assert.Equal(["docker__echo"], _settings.Current.ToolsDisabled);
        Assert.True(_settings.Current.McpServers);
        Assert.Equal(90, _settings.Current.McpConnectTimeoutSeconds);
        Assert.Equal([_session.ProfilePath], _opened);
        PaneMessage.AssertOnRule(Output, SettingsMenu.NotWhileReplyRunsNotice, " \n" + ServersHeading(2) + "\n▸ docker");
        PaneMessage.AssertOnRule(Output, SettingsMenu.NotWhileReplyRunsNotice, " \n" + ServersHeading(2) + "\n  docker");   // reload's refusal, the cursor on the reload row
        PaneMessage.AssertOnRule(Output, SettingsMenu.NotWhileReplyRunsNotice, " \n" + Heading("── Servers") + "\n▸ MCP servers");
        Assert.Equal(3, _session.Tools.Count);   // nothing stopped
        pane.Dispose();
    }

    [Fact]
    public async Task WithoutThePane_PrintsTheThreeTabsAsLines_ToTheTranscript()
    {
        await ConnectedAsync();
        _settings.Update(d => d.ToolsDisabled = ["docker__fail"]);
        var pane = new ScreenPane(_console, geometry: null, _time);
        var keys = new KeySource(_console.Input, TimeSpan.FromMilliseconds(1));
        var menuPane = new MenuPane(pane, keys);
        var settings = new SettingsMenu(_console, _settings, _ => null, new InputLine(_console, keys), new TranscriptRenderer(_console), _speech, menuPane, _ => FakeBrowserPath);
        var menu = new McpMenu(Facts, _session, _settings, settings, new TranscriptRenderer(_console), menuPane, _opened.Add, () => _settings.Current);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        Assert.Contains("  · Servers\n  ·   docker      on   connected · 2 tools  stdio: docker mcp gateway run\n  ·   chrome      on   connected · 1 tool  http: http://localhost:9/mcp\n  · Tools\n  ·   docker (1 of 2)\n  ·     docker__echo      on   asks  Echoes the text back.\n  ·     docker__fail      off  asks  Always fails.\n  ·   chrome (1)\n  ·     chrome__navigate  on   asks  Opens a page.\n  · Options\n  ·   MCP servers enabled: on\n  ·   MCP connect timeout: 30 seconds\n", Output);
        Assert.False(pane.OverlayOpen);
        pane.Dispose();
    }
}

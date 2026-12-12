using NeonSidekick.App;
using NeonSidekick.Mcp;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using Spectre.Console;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

/// <summary>The <c>/mcp</c> pane's rows (2026-09-20), pure over the facts.</summary>
public class McpRowsTests : IAsyncDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
    private readonly AppSettings _settings;
    private readonly InProcessMcpServers _servers = new();

    public McpRowsTests()
    {
        _settings = new AppSettings(_dir);
        _settings.Update(d => d.McpServers = true);   // off by default since 2026-09-21; these tests are about the connections
    }

    public async ValueTask DisposeAsync()
    {
        await _servers.DisposeAsync();
        _settings.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    /// <summary>A connected session over the profile file <paramref name="json"/>: docker (echo + fail) and chrome (navigate) unless the file says otherwise.</summary>
    private async Task<McpSession> ConnectedAsync(string json, params string[] failing)
    {
        Directory.CreateDirectory(NeonSidekick.Settings.Profiles.ConfigsDirectory(_settings.ProfileDirectory));
        File.WriteAllText(McpConfigFile.ProfilePath(_settings.ProfileDirectory), json);
        _servers.Tools("chrome", ("navigate", "Opens a page."));
        foreach (string name in failing)
        {
            _servers.Failing.Add(name);
        }

        var session = new McpSession(_settings, _servers.Transport);
        await session.ConnectAllAsync(_settings.Current, null, CancellationToken.None);
        return session;
    }

    private McpFacts Facts(McpSession session, bool enabled = true, bool toolsEnabled = true, IReadOnlyList<string>? disabled = null) =>
        new(session.Servers, session.Problems, enabled, toolsEnabled, ToolsText.DisabledSet(disabled ?? []), session.ProfilePath, session.GlobalPath);

    private const string Two = """{ "mcpServers": { "docker": { "command": "docker", "args": ["mcp", "gateway", "run"] }, "chrome": { "url": "http://localhost:9/mcp" } } }""";

    /// <summary>The markup rendered to plain text at a wide console.</summary>
    private static string Plain(string markup)
    {
        using var console = new TestConsole();
        console.Profile.Width = 400;
        console.Write(new Markup(markup));
        return console.Output.TrimEnd('\n');
    }

    [Fact]
    public void Strings_ArePinned()
    {
        Assert.Equal("🔌 MCP", McpText.Label);
        Assert.Equal(["Servers", "Tools", "Options"], McpText.TabTitles);
        Assert.Equal("🔌 MCP servers is off: switch it on under the Options tab first", McpText.OffNotice);
        Assert.Equal("connected · 14 tools", McpText.StatusConnected(14));
        Assert.Equal("failed: boom", McpText.StatusFailed("boom"));
        Assert.Equal("🔌 docker: on", McpText.ServerFlippedNotice("docker", true));
        Assert.Equal("🔌 docker: off", McpText.ServerFlippedNotice("docker", false));
        Assert.Equal("🔌 connecting docker…", McpText.ConnectingNotice("docker"));
        Assert.Equal("🔌 docker: connected, 3 tools", McpText.ConnectedNotice("docker", 3));
        Assert.Equal("docker failed: boom", McpText.FailedNotice("docker", "boom"));
        Assert.Equal("🔌 docker: stopped", McpText.StoppedNotice("docker"));
        Assert.Equal("🔌 reloaded: 1 added, 0 removed, 2 kept", McpText.ReloadedNotice(1, 0, 2));
        Assert.Equal("🔌 opened the profile's mcp.json", McpText.EditingNotice(profile: true));
        Assert.Equal("🔌 opened the global mcp.json", McpText.EditingNotice(profile: false));
        Assert.Equal(@"could not open C:\x\mcp.json: denied", McpText.EditFailedError(@"C:\x\mcp.json", "denied"));
        Assert.Equal(2, McpMenu.OptionsTab);
        Assert.Equal(40, McpRows.MaxNameWidth);
        Assert.Equal(12, McpRows.MinNameWidth);
        Assert.Equal(5, McpRows.StateWidth);
        Assert.Equal(12, McpRows.NameWidth(["docker"]));
        Assert.Equal(16, McpRows.NameWidth(["docker__echo_1"]));
        Assert.Equal(40, McpRows.NameWidth([new string('n', 60)]));
        Assert.Equal(12, McpRows.NameWidth([]));
    }

    [Fact]
    public async Task ServerRows_OneRowPerServer_ThenTheThreeActionRows()
    {
        await using var session = await ConnectedAsync(Two, "chrome");
        var rows = McpRows.ServerRows(Facts(session));

        // Since 2026-10-10 (the user's ask) the servers and the files' rows each under a heading, a gap between.
        Assert.Equal(8, rows.Count);
        Assert.Equal("── " + McpText.ServersHeading + " · 2", Plain(rows[0].Markup));
        Assert.Equal("docker      on   connected · 2 tools  stdio: docker mcp gateway run", Plain(rows[1].Markup));
        Assert.Equal("chrome      on   failed: no such command: http://localhost:9/mcp  http: http://localhost:9/mcp", Plain(rows[2].Markup));
        Assert.Equal(new McpRow.Server("docker") { Scope = McpScope.Profile }, rows[1].Row);   // the scope since 2026-11-20: a shadowed row and its shadow share a name
        Assert.Equal(new McpRow.Server("chrome") { Scope = McpScope.Profile }, rows[2].Row);
        Assert.Equal(("", false), (rows[3].Markup, rows[3].Heading));
        Assert.Equal("── " + McpText.FilesHeading, Plain(rows[4].Markup));
        Assert.Equal("edit profile mcp.json", Plain(rows[5].Markup));
        Assert.Equal(new McpRow.EditProfile(), rows[5].Row);
        Assert.Equal(new McpRow.EditGlobal(), rows[6].Row);
        Assert.Equal("reload", Plain(rows[7].Markup));
        Assert.Equal(new McpRow.Reload(), rows[7].Row);
        Assert.Equal(new HashSet<int> { 0, 4 }, McpRows.HeadingRows(rows));
        Assert.Equal(1, McpRows.FirstServerRow(rows));
        Assert.Contains(Theme.AccentSecondary.ToMarkup(), rows[1].Markup);
    }

    [Fact]
    public async Task ServerRows_OffLines_ShadowedAndGlobal_Problems()
    {
        Directory.CreateDirectory(NeonSidekick.Settings.Profiles.ConfigsDirectory(_settings.StorageDirectory));
        File.WriteAllText(McpConfigFile.GlobalPath(_settings.StorageDirectory), """{ "mcpServers": { "docker": { "command": "g" }, "gw": { "url": "http://h/mcp" }, "bad": {} } }""");
        _settings.Update(d => d.McpServersDisabled = ["gw"]);
        await using var session = await ConnectedAsync("""{ "mcpServers": { "docker": { "command": "docker" } } }""");
        var rows = McpRows.ServerRows(Facts(session, enabled: false, toolsEnabled: false));

        Assert.Equal(ToolsText.OffLine, Plain(rows[0].Markup));
        Assert.Equal(McpText.OffLine, Plain(rows[1].Markup));
        Assert.Null(rows[0].Row);
        Assert.Null(rows[1].Row);
        Assert.Equal("── " + McpText.ServersHeading + " · 3", Plain(rows[2].Markup));   // the off lines over the first heading
        Assert.Equal("docker      on   connected · 2 tools  stdio: docker", Plain(rows[3].Markup));
        Assert.Equal("docker      on   shadowed by the profile's (global)", Plain(rows[4].Markup));
        Assert.Equal("gw          off  off (global)  http: http://h/mcp", Plain(rows[5].Markup));
        Assert.Equal(3, McpRows.FirstServerRow(rows));
        // The master switch off: the two edit rows stand, the reload row is left out (later on 2026-09-20).
        Assert.Equal("── " + McpText.FilesHeading, Plain(rows[7].Markup));
        Assert.Equal(new McpRow.EditProfile(), rows[8].Row);
        Assert.Equal(new McpRow.EditGlobal(), rows[9].Row);
        Assert.DoesNotContain(rows, r => r.Row is McpRow.Reload);
        Assert.Equal("── " + McpText.ProblemsHeading + " · 1", Plain(rows[11].Markup));   // a heading with its count since 2026-10-10 ("Skipped:" until then)
        Assert.EndsWith(" › bad: names neither a command nor a url", Plain(rows[12].Markup));
        Assert.Null(rows[12].Row);
        Assert.Equal(13, rows.Count);
        Assert.Equal(new HashSet<int> { 2, 7, 11 }, McpRows.HeadingRows(rows));
        // Every row dim while the switches are off: the whole row in one dim span, no label colour.
        Assert.DoesNotContain(Theme.AccentSecondary.ToMarkup(), rows[3].Markup);

        // Model › Offer tools off alone: the reload row stays (the master switch is on).
        Assert.Contains(McpRows.ServerRows(Facts(session, toolsEnabled: false)), r => r.Row is McpRow.Reload);
    }

    [Fact]
    public async Task ServerRows_NothingConfigured_SaysSo_TheActionRowsStand()
    {
        await using var session = new McpSession(_settings, _servers.Transport);
        await session.ConnectAllAsync(_settings.Current, null, CancellationToken.None);
        var rows = McpRows.ServerRows(Facts(session));

        Assert.Equal(["── " + McpText.ServersHeading + " · 0", McpText.NoServersLine, "", "── " + McpText.FilesHeading, "edit profile mcp.json", "edit global mcp.json", "reload"], rows.Select(r => Plain(r.Markup)));
        Assert.Equal(4, McpRows.FirstServerRow(rows));   // the first row that does something
    }

    [Fact]
    public async Task ToolRows_AHeadingPerConnectedServer_TheDisabledCounted_FlipByPrefixedName()
    {
        await using var session = await ConnectedAsync(Two);
        var rows = McpRows.ToolRows(Facts(session, disabled: ["docker__fail", "read_file"]));

        Assert.Equal("── docker · 1 of 2", Plain(rows[0].Markup));   // a rule heading (2026-10-03), the /tools look
        Assert.Null(rows[0].Tool);
        Assert.True(rows[0].Heading);
        Assert.Equal("docker__echo      on   asks  Echoes the text back.", Plain(rows[1].Markup));
        Assert.Equal("docker__fail      off  asks  Always fails.", Plain(rows[2].Markup));
        Assert.Equal(("", (string?)null, false), rows[3]);   // the gap before the second server
        Assert.Equal("── chrome · 1", Plain(rows[4].Markup));
        Assert.Equal("chrome__navigate  on   asks  Opens a page.", Plain(rows[5].Markup));
        Assert.Equal([0, 4], ToolsText.HeadingRows(rows).Order());
        Assert.Equal(["docker__echo", "docker__fail", "chrome__navigate"], rows.Where(r => r.Tool is not null).Select(r => r.Tool));
        Assert.Equal(1, ToolsText.FirstToolRow(rows));
        Assert.Contains(Theme.SectionHeading.ToMarkup(), rows[0].Markup);
        Assert.DoesNotContain(Theme.AccentSecondary.ToMarkup(), rows[2].Markup);   // off: dim whole
    }

    [Fact]
    public async Task ToolRows_UnderAFilter_KeepTheMatches_AServerWithNoneGoes()
    {
        // 2026-10-03 (the user's ask): /tools' Offered shape — the name or the description, case folded; the heading counts the whole server.
        await using var session = await ConnectedAsync(Two);
        var facts = Facts(session, disabled: ["docker__fail"]);

        var rows = McpRows.ToolRows(facts, "PAGE");   // chrome__navigate's description
        Assert.Equal(["── chrome · 1", "chrome__navigate  on   asks  Opens a page."], rows.Select(r => Plain(r.Markup)));
        Assert.Equal([0], ToolsText.HeadingRows(rows));

        rows = McpRows.ToolRows(facts, "docker__");
        Assert.Equal(["── docker · 1 of 2", "docker__echo      on   asks  Echoes the text back.", "docker__fail      off  asks  Always fails."], rows.Select(r => Plain(r.Markup)));

        Assert.Equal([MenuFilter.NoMatchLine("zz")], McpRows.ToolRows(facts, "zz").Select(r => Plain(r.Markup)));
        Assert.Equal(McpRows.ToolRows(facts), McpRows.ToolRows(facts, ""));
    }

    /// <summary>The Tools tab's sub-tabs (2026-10-10, the user's pick): one server's section alone, its heading and the whole list's name column; all, then each connected server, only with two or more.</summary>
    [Fact]
    public async Task ToolRows_ForOneServer_KeepItsSection_AndToolTabsNeedTwoConnected()
    {
        await using var session = await ConnectedAsync(Two);
        var facts = Facts(session, disabled: ["docker__fail"]);

        Assert.Equal(["── chrome · 1", "chrome__navigate  on   asks  Opens a page."], McpRows.ToolRows(facts, "", "chrome").Select(r => Plain(r.Markup)));
        Assert.Equal(["── docker · 1 of 2", "docker__echo      on   asks  Echoes the text back."], McpRows.ToolRows(facts, "echo", "docker").Select(r => Plain(r.Markup)));
        Assert.Equal([MenuFilter.NoMatchLine("echo")], McpRows.ToolRows(facts, "echo", "chrome").Select(r => Plain(r.Markup)));
        Assert.Equal(McpRows.ToolRows(facts), McpRows.ToolRows(facts, "", null));

        Assert.Equal([null, "docker", "chrome"], McpRows.ToolTabs(facts));
        await session.DisconnectServerAsync("chrome");
        Assert.Empty(McpRows.ToolTabs(Facts(session)));

        Assert.Equal("all", McpRows.ToolTabTitle(null));
        Assert.Equal("docker", McpRows.ToolTabTitle("docker"));
        Assert.Equal("a b", McpRows.ToolTabTitle("a\nb"));
        Assert.Equal(new string('x', 23) + "…", McpRows.ToolTabTitle(new string('x', 30)));
        Assert.Equal(new string('x', 24), McpRows.ToolTabTitle(new string('x', 24)));
    }

    [Fact]
    public async Task ToolRows_NoneConnected_OrTheSwitchesOff()
    {
        await using var session = await ConnectedAsync(Two, "docker", "chrome");
        Assert.Equal([McpText.NoToolsLine], McpRows.ToolRows(Facts(session)).Select(r => Plain(r.Markup)));

        _servers.Failing.Clear();
        await using var live = await ConnectedAsync(Two);
        var rows = McpRows.ToolRows(Facts(live, enabled: false));
        Assert.Equal(McpText.OffLine, Plain(rows[0].Markup));
        Assert.Equal("── docker · 2", Plain(rows[1].Markup));
        Assert.Contains(Theme.SectionHeading.ToMarkup(), rows[1].Markup);   // the heading keeps its colour with the switch off (the /tools rule, later on 2026-09-20)
        Assert.DoesNotContain(Theme.AccentSecondary.ToMarkup(), rows[2].Markup);
    }

    [Fact]
    public async Task Lines_AreThePlainForm()
    {
        await using var session = await ConnectedAsync(Two, "chrome");
        var facts = Facts(session, disabled: ["docker__fail"]);

        Assert.Equal(
            [
                "docker      on   connected · 2 tools  stdio: docker mcp gateway run",
                "chrome      on   failed: no such command: http://localhost:9/mcp  http: http://localhost:9/mcp",
            ],
            McpRows.ServerLines(facts));
        Assert.Equal(
            [
                "docker (1 of 2)",
                "  docker__echo  on   asks  Echoes the text back.",
                "  docker__fail  off  asks  Always fails.",
            ],
            McpRows.ToolLines(facts));
        Assert.Equal([McpText.NoToolsLine], McpRows.ToolLines(Facts(await ConnectedAsync("""{ "mcpServers": {} }"""))));

        // A resource server: the built-in mcp_read first, as the pane lists it (2026-11-22, the review's #90).
        Assert.Equal(
            [
                SystemPromptSummary.GroupName(McpText.BuiltInSection, 1, 1),
                "  mcp_read      on         " + McpText.ReadRowDescription,
                "docker (1 of 2)",
                "  docker__echo  on   asks  Echoes the text back.",
                "  docker__fail  off  asks  Always fails.",
            ],
            McpRows.ToolLines(facts with { ResourceServers = ["docker"] }));
    }

    /// <summary>A dropped server (2026-11-19): still connected, so its tools still count, but its row and footer say it dropped.</summary>
    [Fact]
    public async Task ADroppedRow_SaysSoInItsStatusAndFooter_ALiveOneDoesnt()
    {
        await using var session = await ConnectedAsync(Two);
        var live = session.Servers.Single(s => s.Name == "docker");
        var dropped = live with { Dropped = "(exit code 1)" };
        var facts = new McpFacts([dropped], [], true, true, ToolsText.DisabledSet([]), session.ProfilePath, session.GlobalPath);

        Assert.StartsWith(McpText.StatusDropped, McpRows.StatusText(dropped), StringComparison.Ordinal);
        Assert.Equal(McpText.StatusDropped, McpRows.ServerFooter(facts, new McpRow.Server("docker"))!.Text);
        Assert.DoesNotContain(McpText.StatusDropped, McpRows.StatusText(live), StringComparison.Ordinal);
        Assert.Equal(2, dropped.Tools.Count);
    }
    /// <summary>
    /// The ask and the notes on <c>/mcp</c> (2026-11-19, feature ideas #28 and #59): a connected server's footer leads its last line with how it
    /// asks and its notes' length (or off); a tool that asks is tagged, and its footer says whether and why not.
    /// </summary>
    [Fact]
    public async Task TheFooters_SayHowAServerAsks_AndItsNotes_AndTheToolsTabTagsTheAskingTools()
    {
        _servers.ReadOnly("docker", "echo");
        _servers.Instructions("docker", "Use echo.");
        await using var session = await ConnectedAsync("""{ "mcpServers": { "docker": { "command": "docker" }, "chrome": { "url": "http://localhost:9/mcp", "ask": "never", "instructions": false } } }""");
        var facts = Facts(session);

        Assert.Equal(McpText.AskFooter(McpAskMode.Writes) + " · " + McpText.NotesFooter(9, null, false, true) + " · profile · ", McpRows.ServerFooter(facts, new McpRow.Server("docker"))!.Last![..^session.Servers.Single(s => s.Name == "docker").Transport.Length]);
        Assert.StartsWith(McpText.AskFooter(McpAskMode.Never) + " · " + McpText.NotesFooter(null, null, false, false) + " · profile · ", McpRows.ServerFooter(facts, new McpRow.Server("chrome"))!.Last, StringComparison.Ordinal);

        Assert.Equal(McpText.ToolReadOnlyFooter, McpRows.ToolFooter(facts, "docker__echo")!.Last);
        Assert.Equal(McpText.ToolAsksFooter, McpRows.ToolFooter(facts, "docker__fail")!.Last);
        Assert.Equal(McpText.ToolNeverFooter, McpRows.ToolFooter(facts, "chrome__navigate")!.Last);

        var lines = McpRows.ToolLines(facts).ToList();
        Assert.Contains(lines, l => l.Contains("docker__fail", StringComparison.Ordinal) && l.Contains(" " + McpText.AsksTag + "  ", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.Contains("docker__echo", StringComparison.Ordinal) && l.Contains(" " + McpText.AsksTag + "  ", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.Contains("chrome__navigate", StringComparison.Ordinal) && l.Contains(" " + McpText.AsksTag + "  ", StringComparison.Ordinal));

        var failed = session.Servers.Single(s => s.Name == "docker") with { State = McpState.Failed, Detail = "boom" };
        var off = new McpFacts([failed], [], true, true, ToolsText.DisabledSet([]), session.ProfilePath, session.GlobalPath);
        Assert.StartsWith("profile · ", McpRows.ServerFooter(off, new McpRow.Server("docker"))!.Last, StringComparison.Ordinal);   // only a connected row says how it asks
    }

    /// <summary>
    /// The mcp-ask review's #25, #73, #114 (2026-11-20): a held tool's footer says it's allowed for this session, the ask column fits its tag,
    /// and typing the tag keeps the tools that ask.
    /// </summary>
    [Fact]
    public async Task AHeldToolsFooter_SaysAllowed_TheColumnFitsTheTag_AndTheTagFilters()
    {
        _servers.ReadOnly("docker", "echo");
        await using var session = await ConnectedAsync("""{ "mcpServers": { "docker": { "command": "docker" } } }""");
        var held = Facts(session) with { Allowed = name => name == "docker__fail" };

        Assert.Equal(McpText.ToolAllowedFooter, McpRows.ToolFooter(held, "docker__fail")!.Last);
        Assert.Equal(McpText.ToolReadOnlyFooter, McpRows.ToolFooter(held with { Allowed = _ => true }, "docker__echo")!.Last);   // unasked stays unasked
        Assert.Equal(McpText.ToolAsksFooter, McpRows.ToolFooter(Facts(session), "docker__fail")!.Last);

        Assert.Equal(McpText.AsksTag.Length + 2, McpRows.AskWidth);
        var server = session.Servers.Single();
        Assert.Equal(McpRows.AskWidth, McpRows.AskColumn(server, server.Tools.Single(t => t.Name == "docker__fail")).Length);

        var tools = McpRows.ToolRows(Facts(session), McpText.AsksTag).Select(r => r.Tool).OfType<string>().ToList();
        Assert.Equal(["docker__fail"], tools);
    }
}

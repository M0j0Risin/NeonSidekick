using NeonSidekick.App;
using NeonSidekick.Claude;
using NeonSidekick.Docker;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Anthropic;
using NeonSidekick.Llm.OpenAIPlatform;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/server</c>'s headed sections (2026-12-06, plan sparkling-pnueli #4, the user's asks): Embedded, Self-hosted, Docker and Frontier in that
/// order, each kind under its heading when two or more show; the filter buttons and the legend rows of Embedded; with nothing in use the cursor
/// opens on a Self-hosted or Frontier row, never an embedded model; the Claude Code row counts its models, its description on the band.
/// </summary>
public partial class SettingsMenuTests
{
    private static LlmServer EmbeddedRow(string id) => new(EmbeddedEndpoint.BaseUrl, EmbeddedEndpoint.ServerName, new ProbeResult(true, [id], "installed"));

    private static LlmServer DockerRow(string name) => new(DockerEndpoint.BaseUrl(name), name, new ProbeResult(true, [], "docker"));

    private static LlmServer ClaudeCodeRow() =>
        new(ClaudeCliEndpoint.BaseUrl, ClaudeCliEndpoint.ServerName, new ProbeResult(true, ClaudeCliEndpoint.Models, LlmEndpointProbe.ChatModels(ClaudeCliEndpoint.Models.Count)));

    [Fact]
    public void ServerSection_SortsEachKind_TheOrderKeepsEachSectionsOwn_AndTheOpeningRowIsNoModel()
    {
        var anthropic = new LlmServer(ClaudeApi.BaseUrl, "Anthropic API", new ProbeResult(true, ["claude"], "1 chat model"));
        var openAi = new LlmServer(OpenAIApi.BaseUrl, "OpenAI API", new ProbeResult(true, ["gpt"], "1 chat model"));
        var servers = new[] { Server(1234, "LM Studio", "lm"), DockerRow("vllm"), EmbeddedRow("b"), anthropic, Server(8000, "vLLM", "v"), EmbeddedRow("a"), ClaudeCodeRow(), openAi };

        Assert.Equal([1, 2, 0, 3, 1, 0, 3, 3], servers.Select(SettingsMenu.ServerSection));
        Assert.Equal([2, 5, 0, 4, 1, 3, 6, 7], SettingsMenu.SectionOrder(servers));   // each section in the order it had
        Assert.Equal(["Embedded", "Endpoints", "Docker", "Frontier"], SettingsMenu.ServerSectionTitles);
        Assert.Equal(0, SettingsMenu.OpeningServerRow(servers));   // the first Self-hosted row
        Assert.Equal(3, SettingsMenu.OpeningServerRow([EmbeddedRow("a"), DockerRow("x"), EmbeddedRow("b"), anthropic]));   // Frontier, over the models and Docker
        Assert.Equal(0, SettingsMenu.OpeningServerRow([DockerRow("x"), EmbeddedRow("a")]));   // neither: the first row in section order
        Assert.Equal(1, SettingsMenu.OpeningServerRow([SettingsMenu.LeadServerRow, EmbeddedRow("a")]));   // never the lead row while a server is listed

        Assert.Equal("1 chat model", LlmEndpointProbe.ChatModels(1));
        Assert.Equal("14 chat models", LlmEndpointProbe.ChatModels(14));
    }

    [Fact]
    public void TheClaudeCodeRow_CountsItsModels_ItsBandSaysWhatItIs_AndMcpStillFindsIt()
    {
        var claude = ClaudeCodeRow();
        Assert.Equal(LlmEndpointProbe.ChatModels(ClaudeCliEndpoint.Models.Count), claude.Result.Detail);
        Assert.StartsWith(ClaudeCliText.BandDetail, SettingsMenu.ServerFooter(claude).Last);
        Assert.True(SettingsMenu.ServerMatches("mcp", claude));
        Assert.False(SettingsMenu.ServerMatches("mcp", Server(1234, "LM Studio", "lm")));
        Assert.StartsWith("1 chat model", SettingsMenu.ServerFooter(Server(1234, "LM Studio", "lm")).Last);
    }

    [Fact]
    public async Task Server_OnThePane_TheRowsSitUnderTheirHeadings_TheButtonsUnderEmbedded_NoLegend()
    {
        _console.Profile.Width = 240;
        _console.Profile.Height = 50;
        var (menu, pane) = PaneMenu();
        var claude = ClaudeCodeRow();
        var servers = new[] { Server(1234, "LM Studio", "lm"), DockerRow("vllm"), EmbeddedRow("gemma-4-e2b"), new LlmServer(ClaudeApi.BaseUrl, "Anthropic API", new ProbeResult(true, ["claude"], "1 chat model")), claude };

        Push(Keys.Enter);                       // nothing in use: opened on LM Studio, not the model listed first
        Assert.Same(servers[0], await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));
        int embedded = Output.IndexOf("── Embedded", StringComparison.Ordinal);
        int buttons = Output.IndexOf("📏 size: any · ", StringComparison.Ordinal);
        int settingsRow = Output.IndexOf(EmbeddedLlmText.KvButtonGlyph + " KV: ", StringComparison.Ordinal);
        int model = Output.IndexOf("Gemma 4 E2B", StringComparison.Ordinal);   // the row shows the display name
        int selfHosted = Output.IndexOf("── Endpoints", StringComparison.Ordinal);
        int studio = Output.IndexOf("LM Studio", StringComparison.Ordinal);
        int docker = Output.IndexOf("── Docker", StringComparison.Ordinal);
        int frontier = Output.IndexOf("── Frontier", StringComparison.Ordinal);
        // Under the heading (2026-12-10, Item #7, the user's pick): the settings and filter buttons on one control row, │ between them, then the rows; no
        // legend under them since 2026-12-29 (the user's ask): the cursor is on LM Studio, so nothing says a model's marks.
        Assert.True(embedded >= 0 && embedded < settingsRow && settingsRow < buttons && buttons < model && model < selfHosted, Output);
        Assert.DoesNotContain(EmbeddedLlmText.CapabilityLegendOf([EmbeddedModelCatalog.Find("gemma-4-e2b")!])!, Output);
        string controlRow = Output[settingsRow..Output.IndexOf('\n', settingsRow)];
        Assert.Contains(" │ 📏 size: any · ", controlRow);
        Assert.DoesNotContain(EmbeddedLlmText.VramBudgetButtonGlyph, controlRow);   // left /server on 2026-12-29 (the user's ask)
        Assert.DoesNotContain("Embedded       Gemma", Output);   // under its heading the row has no Embedded name (2026-12-06)
        Assert.True(selfHosted < studio && studio < docker && docker < frontier, Output);
        Assert.True(Output.IndexOf("Claude Code", frontier, StringComparison.Ordinal) > frontier);

        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // ⚙️ Manage servers… (+ Type a URL… went 2026-12-10), then past the heading and the blank: vllm, Anthropic API, Claude Code
        Assert.Same(claude, await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));
        Assert.Contains(ClaudeCliText.BandDetail, Output);   // on the band under its row

        Push(Keys.Up, Keys.Enter);              // up from LM Studio, past its heading and the blank: the model
        Assert.Same(servers[2], await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));
        Assert.Contains(EmbeddedLlmText.CapabilityLegendOf([EmbeddedModelCatalog.Find("gemma-4-e2b")!])!, Output);   // the model's own words, in the box
        pane.Dispose();
    }

    /// <summary>
    /// 🐳 Manage LLM containers… (2026-12-10, the user's ask, as the catalog's and the servers' Manage rows): it ends the Docker section after a blank row,
    /// before Frontier, its band says what it opens, and Enter returns it for the screen to open the checklist; the rows show the container's name,
    /// no <c>docker:</c>. Not without Docker servers offered, nor on the startup picker.
    /// </summary>
    [Fact]
    public async Task Server_ManageContainers_EndsTheDockerSection_AndEnterReturnsIt()
    {
        _console.Profile.Width = 200;
        _console.Profile.Height = 50;
        var (menu, pane) = PaneMenu();
        var anthropic = new LlmServer(ClaudeApi.BaseUrl, "Anthropic API", new ProbeResult(true, ["claude"], "1 chat model"));
        var servers = new[] { Server(1234, "LM Studio", "lm"), DockerRow("sglang_a"), DockerRow("vllm_b"), anthropic };

        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // from LM Studio: Manage servers…, sglang_a, vllm_b, then 🐳 Manage LLM containers…
        Assert.Same(SettingsMenu.ManageContainersRow, await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None, dockerOffered: true));

        int docker = Output.IndexOf("── Docker", StringComparison.Ordinal);
        int last = Output.IndexOf("vllm_b", docker, StringComparison.Ordinal);
        int row = Output.IndexOf(DockerServerText.ManageContainersRow, docker, StringComparison.Ordinal);
        int frontier = Output.IndexOf("── Frontier", docker, StringComparison.Ordinal);
        Assert.True(docker >= 0 && last > docker && row > last && frontier > row, Output);
        Assert.DoesNotContain("docker:sglang_a", Output);
        Assert.Contains("\n  sglang_a ", Output);
        Assert.Contains(DockerServerText.ManageContainersBand, Output);
        Assert.Equal("🐳 Manage LLM containers…", DockerServerText.ManageContainersRow);
        Assert.Equal("⚙️ Settings › Local › Docker server containers", SettingsMenu.DockerContainersCrumb);

        int mark = Output.Length;
        Push(Keys.Escape);
        Assert.Null(await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));   // not offered: no row
        Push(Keys.Escape);
        Assert.Null(await menu.PickServerAsync(servers, null, SettingsMenu.StartupServerTitle, CancellationToken.None, dockerOffered: true));
        Assert.DoesNotContain(DockerServerText.ManageContainersRow, Output[mark..]);
        pane.Dispose();
    }

    /// <summary>
    /// With Docker servers on and no container chosen (2026-12-10, the user's pick): the Docker heading over a dim note and 🐳 Manage LLM containers…;
    /// a typed filter matching no container drops both.
    /// </summary>
    [Fact]
    public async Task Server_NoContainerChosen_TheDockerHeadingKeepsTheNoteAndTheRow_AFilterDropsThem()
    {
        _console.Profile.Width = 200;
        _console.Profile.Height = 50;
        var (menu, pane) = PaneMenu();
        var servers = new[] { Server(1234, "LM Studio", "lm") };

        Push(Keys.Down, Keys.Down, Keys.Enter);   // from LM Studio: Manage servers…, then past the note: 🐳 Manage LLM containers…
        Assert.Same(SettingsMenu.ManageContainersRow, await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None, dockerOffered: true));
        int docker = Output.IndexOf("── Docker", StringComparison.Ordinal);
        int note = Output.IndexOf(DockerServerText.NoContainersLabel, StringComparison.Ordinal);
        Assert.True(docker >= 0 && note > docker && Output.IndexOf(DockerServerText.ManageContainersRow, note, StringComparison.Ordinal) > note, Output);

        int mark = Output.Length;
        _console.Input.PushText("lm");
        Push(Keys.Escape, Keys.Escape);
        Assert.Null(await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None, dockerOffered: true));
        int typedFrom = Output.IndexOf("Filter: lm", mark, StringComparison.Ordinal);
        string typed = Output[Output.LastIndexOf("LLM server", typedFrom, StringComparison.Ordinal)..typedFrom];
        Assert.DoesNotContain(DockerServerText.NoContainersLabel, typed);
        Assert.DoesNotContain(DockerServerText.ManageContainersRow, typed);
        pane.Dispose();
    }

    /// <summary>
    /// <c>/server</c>'s control row (2026-12-10, Item #7, the user's pick): the settings buttons │ the filter buttons on one row when their widest titles
    /// fit, two rows in a narrow window; a size press never changes which.
    /// </summary>
    [Theory]
    [InlineData(240, true)]
    [InlineData(50, false)]   // 60 until 2026-12-29: the row has no budget button now
    public async Task Server_OnThePane_OneControlRowWhenItFits_TwoWhenNarrow_APressNeverChangesIt(int width, bool joined)
    {
        _console.Profile.Width = width;
        _console.Profile.Height = 50;
        var (menu, pane) = PaneMenu();
        var servers = new[] { Server(1234, "LM Studio", "lm"), EmbeddedRow("gemma-4-e2b") };

        Push(Keys.Alt('s'), Keys.Alt('s'), Keys.Alt('s'), Keys.Escape);   // 8GB, 16GB, any
        Assert.Null(await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));

        var kvLines = Output.Split('\n').Where(l => l.Contains(EmbeddedLlmText.KvButtonGlyph + " KV: ", StringComparison.Ordinal)).ToList();
        Assert.True(kvLines.Count >= 4, "the open and each press");
        Assert.All(kvLines, l => Assert.Equal(joined, l.Contains(" │ 📏 size: ", StringComparison.Ordinal)));
        Assert.All(kvLines, l => Assert.StartsWith("  " + EmbeddedLlmText.KvButtonGlyph, l));   // 🎚️ in the rows' first column, as "Gemma" under it (2026-12-10)
        Assert.Contains("\n  Gemma 4 E2B", Output);
        Assert.Contains("📏 size: 16GB · ", Output);
        pane.Dispose();
    }

    [Fact]
    public async Task Server_OnThePane_DAndXType_IntoTheFilter_WithNoDrafterButton_AndNoUncensoredBuildListed()
    {
        // 2026-12-06 (the user's asks): /server's drafter button went; uncensored's only while an uncensored build is listed.
        _console.Profile.Width = 240;
        _console.Profile.Height = 40;
        var (menu, pane) = PaneMenu();
        var servers = new[] { Server(1234, "LM Studio", "lm"), EmbeddedRow("gemma-4-e2b") };
        Push(Keys.Char('d'), Keys.Char('x'), Keys.Escape, Keys.Escape);
        Assert.Null(await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));
        Assert.Contains("Filter: dx · ", Output);   // the two keys may fold into one rebuild: the caption holds both, no filter lit
        Assert.DoesNotContain(EmbeddedModelFilter.DrafterButton, Output);
        Assert.DoesNotContain("uncensored", Output);
        pane.Dispose();
    }

    /// <summary>
    /// Only uncensored models installed and a self-hosted server in use (2026-12-07, review #51): the default filter hides them, yet the section,
    /// its buttons, the no-match row and the legend still show, so the filter can be pressed off.
    /// </summary>
    [Fact]
    public async Task Server_OnThePane_OnlyUncensoredModels_KeepsTheEmbeddedSection()
    {
        using var yours = FixtureCatalog.AsYours();   // the uncensored builds are your catalog's since 2026-12-12
        _console.Profile.Width = 240;
        _console.Profile.Height = 40;
        var (menu, pane) = PaneMenu();
        var servers = new[] { Server(1234, "LM Studio", "lm"), EmbeddedRow("gemma-4-12b-qat-uncensored") };

        Push(Keys.Enter);
        Assert.Same(servers[0], await menu.PickServerAsync(servers, servers[0].BaseUrl, SettingsMenu.ServerTitle, CancellationToken.None));
        string last = Output[Output.LastIndexOf("── Embedded", StringComparison.Ordinal)..];
        Assert.Contains("📏 size: ", last);
        Assert.Contains("🌗 all", last);   // all since 2026-12-31: aligned left the section empty
        Assert.DoesNotContain(EmbeddedLlmText.NoFilterMatch, last);
        Assert.Contains("Gemma 4 12B", last);
        Assert.Contains("── Endpoints", last);
        pane.Dispose();
    }

    /// <summary>An IPv6 server URL on a row not in use shows its brackets once (2026-12-07, review #71: they were escaped twice).</summary>
    [Fact]
    public void ServerLabel_AnIpv6Url_ShowsItsBracketsOnce()
    {
        var server = new LlmServer(new Uri("http://[::1]:8080/v1"), "vLLM", new ProbeResult(true, ["v"], "1 chat model"));
        string shown = Spectre.Console.Markup.Remove(SettingsMenu.ServerLabel(server, 30, 12));

        Assert.Contains("http://[::1]:8080/v1", shown);
        Assert.DoesNotContain("[[", shown);
    }

    /// <summary>
    /// A pane-less pick is one list (2026-12-07, review #69): a URL row's and an embedded row's detail columns start at one cell (an embedded
    /// row's size right-aligned in it, a URL row's detail left-aligned).
    /// </summary>
    [Fact]
    public void ServerLabels_Unheaded_LineUpTheDetails_AcrossKinds()
    {
        var servers = new[] { Server(1234, "LM Studio", "lm"), EmbeddedRow("gemma-4-e2b") };
        var labels = SettingsMenu.ServerLabels(servers, headed: false);
        int detailWidth = servers.Max(s => TextCells.Width(s.Result.Detail));

        int Column(int i, bool rightAligned)
        {
            string plain = Spectre.Console.Markup.Remove(labels[i]);
            string detail = servers[i].Result.Detail;
            int at = plain.IndexOf(detail, StringComparison.Ordinal);
            Assert.True(at > 0, plain);
            return TextCells.Width(plain[..at]) - (rightAligned ? detailWidth - TextCells.Width(detail) : 0);
        }

        Assert.Equal(Column(0, rightAligned: false), Column(1, rightAligned: true));
    }

    [Fact]
    public async Task Server_OnThePane_ALitFilterWithNoModel_KeepsEmbedded_AndOneKindHasNoHeading()
    {
        _console.Profile.Width = 240;
        _console.Profile.Height = 40;
        var (menu, pane) = PaneMenu();
        var servers = new[] { Server(1234, "LM Studio", "lm"), EmbeddedRow("gemma-4-31b") };

        Push(Keys.Alt('s'), Keys.Enter);       // 8GB (no GPU read): no model passes, the section and its buttons stay to press it off
        Assert.Same(servers[0], await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));
        Assert.Contains(EmbeddedLlmText.NoFilterMatch, Output);
        string last = Output[Output.LastIndexOf("── Embedded", StringComparison.Ordinal)..];
        Assert.Contains("📏 size: 8GB · ⇅ sort (name) ", last);
        Assert.DoesNotContain("uncensored", last);   // no uncensored build listed: no button (2026-12-06)
        Assert.DoesNotContain("⚡ drafter", last);   // no row shown: no legend (2026-12-09, Item #6)
        Assert.Contains("── Endpoints", last);
        Assert.Contains(EmbeddedModelFilter.ServerAltKeys(uncensored: false, settings: true), Output);
        Assert.DoesNotContain("x uncensored", Output);

        int mark = Output.Length;
        var docker = new[] { DockerRow("a"), DockerRow("b") };
        Push(Keys.Down, Keys.Enter);            // the Docker rows, with /server's Self-hosted action row (2026-12-09, Item #6) under its own heading
        Assert.Same(docker[1], await menu.PickServerAsync(docker, null, SettingsMenu.ServerTitle, CancellationToken.None));
        Assert.Contains("── Docker", Output[mark..]);
        Assert.Contains(LlmServerText.ManageRow, Output[mark..]);
        Assert.DoesNotContain("Type a URL", Output[mark..]);   // gone 2026-12-10 (the user's ask)
        mark = Output.Length;
        Push(Keys.Down, Keys.Enter);            // one kind on a picker that isn't /server's own (no action rows): a plain list
        Assert.Same(docker[1], await menu.PickServerAsync(docker, null, SettingsMenu.StartupServerTitle, CancellationToken.None));
        Assert.DoesNotContain("── Docker", Output[mark..]);
        pane.Dispose();
    }
}

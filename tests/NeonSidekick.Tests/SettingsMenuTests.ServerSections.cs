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
        Assert.Equal(["Embedded", "Self-hosted", "Docker", "Frontier"], SettingsMenu.ServerSectionTitles);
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
    public async Task Server_OnThePane_TheRowsSitUnderTheirHeadings_TheButtonsAndLegendUnderEmbedded()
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
        int legend = Output.IndexOf(EmbeddedLlmText.CapabilityLegendFor(false), StringComparison.Ordinal);
        int model = Output.IndexOf("Gemma 4 E2B", StringComparison.Ordinal);   // the row shows the display name
        int selfHosted = Output.IndexOf("── Self-hosted", StringComparison.Ordinal);
        int studio = Output.IndexOf("LM Studio", StringComparison.Ordinal);
        int docker = Output.IndexOf("── Docker", StringComparison.Ordinal);
        int frontier = Output.IndexOf("── Frontier", StringComparison.Ordinal);
        Assert.True(embedded >= 0 && embedded < buttons && buttons < model && model < legend && legend < selfHosted, Output);   // the legend under the grid (2026-12-06)
        Assert.DoesNotContain("Embedded       Gemma", Output);   // under its heading the row has no Embedded name (2026-12-06)
        Assert.True(selfHosted < studio && studio < docker && docker < frontier, Output);
        Assert.True(Output.IndexOf("Claude Code", frontier, StringComparison.Ordinal) > frontier);

        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // past the heading and the blank: vllm, Anthropic API, Claude Code
        Assert.Same(claude, await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));
        Assert.Contains(ClaudeCliText.BandDetail, Output);   // on the band under its row

        Push(Keys.Up, Keys.Enter);              // up from LM Studio, past its heading, the blanks and the legend: the model
        Assert.Same(servers[2], await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));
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
        Assert.DoesNotContain("⇉ drafter", Output);
        Assert.DoesNotContain("uncensored", Output);
        pane.Dispose();
    }

    [Fact]
    public async Task Server_OnThePane_ALitFilterWithNoModel_KeepsEmbedded_AndOneKindHasNoHeading()
    {
        _console.Profile.Width = 240;
        _console.Profile.Height = 40;
        var (menu, pane) = PaneMenu();
        var servers = new[] { Server(1234, "LM Studio", "lm"), EmbeddedRow("gemma-4-31b") };

        Push(Keys.Char('s'), Keys.Enter);       // 8GB (no GPU read): no model passes, the section and its buttons stay to press it off
        Assert.Same(servers[0], await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));
        Assert.Contains(EmbeddedLlmText.NoFilterMatch, Output);
        string last = Output[Output.LastIndexOf("── Embedded", StringComparison.Ordinal)..];
        Assert.Contains("📏 size: 8GB · ⇅ sort (name) ", last);
        Assert.DoesNotContain("uncensored", last);   // no uncensored build listed: no button (2026-12-06)
        Assert.True(last.IndexOf(EmbeddedLlmText.NoFilterMatch, StringComparison.Ordinal) < last.IndexOf(EmbeddedLlmText.CapabilityLegendFor(false), StringComparison.Ordinal));   // the no-match row, then the legend
        Assert.Contains("── Self-hosted", last);
        Assert.Contains(EmbeddedModelFilter.KeysNoUncensored, Output);
        Assert.DoesNotContain("x = unc", Output);

        int mark = Output.Length;
        var docker = new[] { DockerRow("a"), DockerRow("b") };
        Push(Keys.Down, Keys.Enter);            // one kind: a plain list
        Assert.Same(docker[1], await menu.PickServerAsync(docker, null, SettingsMenu.ServerTitle, CancellationToken.None));
        Assert.DoesNotContain("── Docker", Output[mark..]);
        pane.Dispose();
    }
}

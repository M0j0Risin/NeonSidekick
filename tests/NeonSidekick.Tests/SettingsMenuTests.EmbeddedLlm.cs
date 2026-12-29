using NeonSidekick.App;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>The Embedded Model tab of <c>/settings</c> (2026-09-29): its live rows, the catalog door, the typed rows and the backend picker.</summary>
public partial class SettingsMenuTests
{
    private (SettingsMenu Menu, ScreenPane Pane, FakeEmbeddedLlm Embedded) EmbeddedPane(FakeEmbeddedLlm? embedded = null)
    {
        _console.Profile.Width = 240;
        var (menu, pane) = PaneMenu();
        embedded ??= new FakeEmbeddedLlm();
        menu.EmbeddedLlm = embedded;
        return (menu, pane, embedded);
    }

    /// <summary>
    /// A model's row in the catalog as a visit opens it: the normal builds alone, the uncensored ones left out by default
    /// (later on 2026-09-30, the user's ask), so the rows below count from the catalog rather than by hand.
    /// </summary>
    private static int NormalRow(string id) => EmbeddedModelCatalog.Models.Where(m => !m.Uncensored).ToList().FindIndex(m => m.Id == id);

    [Fact]
    public void TheTab_IsLocalsFirst_WithItsRows_AllButTheDownloadModeAndIdleUnloadReconnecting()
    {
        int tab = (int)SettingsTab.Embedded;
        Assert.Equal("Embedded", SettingsMenu.TabTitles[tab]);
        Assert.Equal((1, 0), SettingsMenu.PlaceOf(SettingsTab.Embedded));   // Local's first since 2026-12-06 (the user's ask)
        Assert.Equal("Mentions", SettingsMenu.TabTitles[tab - 1]);   // Layout until 2026-12-28; the Client group's last before it since 2026-12-06
        Assert.Equal("Endpoints", SettingsMenu.TabTitles[tab + 1]);   // before Self-hosted since 2026-12-06; after Self-hosted until then (Http until 2026-12-04; back after it later that day, the user's change of mind, right after Common for part of the day); third since 2026-10-04 (the user's order: LLM second); second from later on 2026-09-29, after STT until then
        Assert.Equal("Docker", SettingsMenu.TabTitles[tab + 2]);   // the Docker servers' tab (2026-10-02, the user's ask: next to Embedded; Self-hosted between since 2026-12-06)
        Assert.Equal("Common", SettingsMenu.TabTitles[tab + 3]);   // what every local server reads (2026-12-18)
        Assert.Equal("Anthropic", SettingsMenu.TabTitles[tab + 4]);   // the Anthropic ("Claude" until 2026-10-04) and OpenAI tabs after Docker since 2026-10-03
        // The switch first and MTP last (2026-09-29, the user's asks); the VRAM budget under the GPU layers (later that day), the HF
        // download type under the catalog (2026-09-30; under the filter type until it went, 2026-10-02), VRAM only under the budget (2026-10-01),
        // the idle unload under the download mode (2026-11-16, plan lucid-roaming-lantern #44); the warm-up under the idle unload, the KV cache
        // and the fit target under the context length (2026-12-02). Since 2026-12-04 (the user's headings): Server and models, Loading (the warm-up,
        // the idle unload), Context, GPU (the backend, VRAM only, the budget, the GPU layers and the shown CPU layers), Vision and drafting.
        Assert.Equal([SettingsField.EmbeddedLlmServer, SettingsField.EmbeddedModels, SettingsField.EmbeddedHfDownloadType, SettingsField.EmbeddedWarmup, SettingsField.EmbeddedIdleUnloadMinutes, SettingsField.EmbeddedContextSize, SettingsField.EmbeddedKvCache, SettingsField.EmbeddedBackend, SettingsField.EmbeddedVramOnly, SettingsField.EmbeddedVramBudget, SettingsField.EmbeddedGpuLayers, SettingsField.EmbeddedCpuLayers, SettingsField.EmbeddedVision, SettingsField.EmbeddedDrafter], SettingsMenu.TabFields[tab]);
        Assert.Equal(["Server and models", "Loading", "Context", "GPU", "Vision and drafting"], SettingsMenu.TabSections[SettingsTab.Embedded].Select(s => s.Title));
        var reconnecting = SettingsMenu.TabFields[tab].Where(f => f is not (SettingsField.EmbeddedHfDownloadType or SettingsField.EmbeddedIdleUnloadMinutes or SettingsField.EmbeddedWarmup or SettingsField.EmbeddedCpuLayers)).ToList();
        Assert.False(SettingsMenu.IsLlmField(SettingsField.EmbeddedWarmup));   // read at each connect: flipping it restarts nothing
        Assert.True(SettingsMenu.IsToggle(SettingsField.EmbeddedWarmup));
        Assert.False(SettingsMenu.IsToggle(SettingsField.EmbeddedKvCache));
        Assert.All(reconnecting, f => Assert.True(SettingsMenu.IsLlmField(f), f.ToString()));
        Assert.All(reconnecting, f => Assert.True(SettingsMenu.RefusedMidTurn(f), f.ToString()));
        Assert.False(SettingsMenu.IsLlmField(SettingsField.EmbeddedHfDownloadType));   // read as each download starts
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.EmbeddedHfDownloadType));
        Assert.False(SettingsMenu.IsLlmField(SettingsField.EmbeddedIdleUnloadMinutes));   // read at each arming
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.EmbeddedIdleUnloadMinutes));
        Assert.True(SettingsMenu.IsToggle(SettingsField.EmbeddedVision) && SettingsMenu.IsToggle(SettingsField.EmbeddedLlmServer) && SettingsMenu.IsToggle(SettingsField.EmbeddedDrafter) && SettingsMenu.IsToggle(SettingsField.EmbeddedVramOnly));
        Assert.False(SettingsMenu.IsToggle(SettingsField.EmbeddedBackend));
        Assert.Equal(["Embedded servers enabled", "Embedded catalog", "Embedded download mode", "Embedded warm-up", "Embedded idle unload", "Embedded context length", "Embedded KV cache", "Embedded backend", "Embedded VRAM only", "Embedded VRAM budget", "Embedded GPU layers", "Embedded CPU layers", "Embedded vision", "Embedded drafter"], SettingsMenu.TabFields[tab].Select(SettingsMenu.FieldName));
        var data = new AppSettingsData();
        Assert.True(!data.EmbeddedLlmServer && data.EmbeddedDrafter);   // the switch off by default since 2026-10-21 (the user's call), the drafter on
        Assert.Equal(("off", "on"), (SettingsMenu.FieldValue(SettingsField.EmbeddedLlmServer, data, "C:\\p"), SettingsMenu.FieldValue(SettingsField.EmbeddedDrafter, data, "C:\\p")));
        var copy = AppSettings.Copy(new AppSettingsData { EmbeddedLlmServer = false, EmbeddedDrafter = false, EmbeddedVramOnly = false });
        Assert.False(copy.EmbeddedLlmServer || copy.EmbeddedDrafter || copy.EmbeddedVramOnly);
        Assert.True(data.EmbeddedVramOnly);   // on by default since later on 2026-10-01 (the user's call; off until then)
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.EmbeddedVramOnly, data, "C:\\p"));
    }

    // The capability columns of a model with a drafter, vision and tools (2026-09-29: ⚡, then 👁️ and 🛠️), and of one without a drafter.
    private const string Marks = "  ⚡  👁️  🛠️";
    private const string NoDrafter = "      👁️  🛠️";

    [Fact]
    public void TheStaticValues_ArePinned()
    {
        var data = new AppSettingsData();
        Assert.Equal(SettingsMenu.EmbeddedModelsDoorLabel, SettingsMenu.FieldValue(SettingsField.EmbeddedModels, data, "C:\\p"));
        Assert.Equal("auto", SettingsMenu.FieldValue(SettingsField.EmbeddedBackend, data, "C:\\p"));
        // Fit by default since later on 2026-09-29 (the user's call; 32768 until then).
        Assert.Equal("fit", SettingsMenu.EmbeddedContextFitLabel);
        Assert.Equal(SettingsMenu.EmbeddedContextFitLabel, SettingsMenu.FieldValue(SettingsField.EmbeddedContextSize, data, "C:\\p"));
        Assert.Equal("32,768 tokens", SettingsMenu.FieldValue(SettingsField.EmbeddedContextSize, new AppSettingsData { EmbeddedContextSize = 32_768 }, "C:\\p"));
        Assert.Equal("fit", SettingsMenu.FieldValue(SettingsField.EmbeddedVramBudget, data, "C:\\p"));   // fit since 2026-12-11 (91 from 2026-12-02, 89 from 2026-11-12, 92 from 2026-11-06)
        Assert.Equal("off", SettingsMenu.FieldValue(SettingsField.EmbeddedVramBudget, new AppSettingsData { EmbeddedVramBudget = 0 }, "C:\\p"));
        Assert.Equal("92 %", SettingsMenu.FieldValue(SettingsField.EmbeddedVramBudget, new AppSettingsData { EmbeddedVramBudget = 92 }, "C:\\p"));
        Assert.Equal("auto", SettingsMenu.FieldValue(SettingsField.EmbeddedGpuLayers, data, "C:\\p"));
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.EmbeddedVision, data, "C:\\p"));
        Assert.Equal(EmbeddedLlmText.UrlDisplay, SettingsMenu.FieldValue(SettingsField.LlmUrl, new AppSettingsData { LlmUrl = "http://embedded.localhost/v1" }, "C:\\p"));
        Assert.Equal(EmbeddedLlmText.UrlDisplay, SettingsMenu.FieldValue(SettingsField.LlmUrl, new AppSettingsData { LlmUrl = "embedded" }, "C:\\p"));

        var e2b = EmbeddedModelCatalog.Find("gemma-4-e2b")!;
        // Its MTP drafter counts and shows as the drafter column (2026-09-29); the quantisation column fits COMPACT-LOW.
        Assert.Equal("Gemma 4 E2B                     [#9A8BB8]UD-Q4_K_XL   installed · 4.3 GB[/]" + Marks, SettingsMenu.EmbeddedModelLabel(e2b, EmbeddedModelState.Installed));
        Assert.Equal("Gemma 4 12B                     [#9A8BB8]BF16         download  · 24.5 GB[/]" + Marks, SettingsMenu.EmbeddedModelLabel(EmbeddedModelCatalog.Find("gemma-4-12b-bf16")!, EmbeddedModelState.Absent));   // the · under the installed rows' (2026-09-29)
        // No drafter: its slot is blank, vision and tools keep their columns (a fixture since 2026-12-13: every built-in has a drafter now).
        Assert.Equal("Qwen3.6 35B A3B Uncensored      [#9A8BB8]Q4_K_P       download  · 24.3 GB[/]" + NoDrafter + "  ⛓️‍💥", SettingsMenu.EmbeddedModelLabel(FixtureCatalog.Model("qwen3.6-35b-a3b-uncensored"), EmbeddedModelState.Absent));
        Assert.Equal("Qwen3.8 27B NVFP4               [#9A8BB8]COMPACT-LOW  download  · 16.1 GB[/]" + Marks, SettingsMenu.EmbeddedModelLabel(EmbeddedModelCatalog.Find("qwen3.8-27b-nvfp4-compact-low")!, EmbeddedModelState.Absent));   // the head in its weights
        // The list pads every detail to the widest, so the drafter column is one column down the list.
        var labels = SettingsMenu.EmbeddedModelLabels([e2b, EmbeddedModelCatalog.Find("gemma-4-e4b-qat")!], m => m == e2b ? EmbeddedModelState.Installed : new EmbeddedModelState(EmbeddedModelStateKind.Partial, 42));
        Assert.EndsWith("installed · 4.3 GB[/]      " + Marks, labels[0], StringComparison.Ordinal);
        Assert.EndsWith("partial   · 5.3 GB · 42%[/]" + Marks, labels[1], StringComparison.Ordinal);
        Assert.Equal(2, TextCells.Width(EmbeddedLlmText.DrafterGlyph));
        Assert.Equal(2, TextCells.Width(EmbeddedLlmText.VisionGlyph));   // 2026-09-29: the vision and tools columns
        Assert.Equal(2, TextCells.Width(EmbeddedLlmText.ToolsGlyph));
        Assert.Equal(12, TextCells.Width(Marks));
        Assert.Equal(12, TextCells.Width(NoDrafter));
        Assert.Equal("", EmbeddedLlmText.CapabilityColumns(null, "x", 10));   // a scanned server's row has none
        Assert.Equal(Marks, EmbeddedLlmText.CapabilityColumns(e2b, "", 0));
        Assert.Equal("  ⚡  " + EmbeddedLlmText.VisionGlyph, EmbeddedLlmText.CapabilityColumns(e2b with { ToolCalls = false }, "", 0));   // a blank last slot leaves no trailing blanks
        Assert.True(EmbeddedModelCatalog.Models.All(m => m.Vision && m.ToolCalls));   // every catalog model does both today
        Assert.Equal("Gemma 4 26B A4B QAT Uncensored  ", SettingsMenu.EmbeddedModelLabel(FixtureCatalog.Model("gemma-4-26b-a4b-qat-uncensored"), EmbeddedModelState.Absent)[..32]);   // the longest name, two to spare
        Assert.Equal(32, SettingsMenu.EmbeddedModelNameFloor);
        Assert.Equal("Remove (frees 4.3 GB)", SettingsMenu.RemoveRow(e2b));   // the model page's words since 2026-12-09 (Item #19)
        Assert.Equal("Install and use (download 4.3 GB + llama.cpp runtime 577 MB)", SettingsMenu.InstallRow(e2b, 577_081_932));
        Assert.Equal("vulkan  [#9A8BB8]any GPU: NVIDIA, AMD, Intel[/]", SettingsMenu.EmbeddedBackendLabel("vulkan"));
    }

    [Fact]
    public void AnEmbeddedServerRow_ShowsTheModel_WhereAUrlWouldBe()
    {
        var row = new Llm.LlmServer(EmbeddedEndpoint.BaseUrl, EmbeddedEndpoint.ServerName, new Llm.ProbeResult(false, ["gemma-4-e2b"], "download  · 4.2 GB"));

        // The name padded as the catalog pads it, the quantisation dim after it (2026-09-29: the 12B's builds share a name).
        Assert.Equal("Embedded       " + Theme.ColorMarkup(Theme.Ink, "Gemma 4 E2B".PadRight(SettingsMenu.EmbeddedModelNameFloor)) + Theme.DimMarkup("UD-Q4_K_XL  download  · 4.2 GB") + Marks, SettingsMenu.ServerLabel(row));
        // In a list each section's details are padded to its widest (2026-12-06: the embedded rows among themselves), the drafter column
        // after; a scanned server's row has none.
        var lm = new Llm.LlmServer(new Uri("http://127.0.0.1:1234/v1"), "LM Studio", new Llm.ProbeResult(true, ["m"], "1 chat model, and more"));
        var labels = SettingsMenu.ServerLabels([lm, row]);
        Assert.EndsWith("  1 chat model, and more[/]", labels[0], StringComparison.Ordinal);
        Assert.EndsWith("download  · 4.2 GB[/]" + Marks, labels[1], StringComparison.Ordinal);
        Assert.StartsWith("Embedded       ", labels[1], StringComparison.Ordinal);   // no heading: the name stays

        // Under the Embedded heading (2026-12-06, the user's asks): no Embedded name, the sizes right-aligned; the others keep theirs.
        var big = new Llm.LlmServer(EmbeddedEndpoint.BaseUrl, EmbeddedEndpoint.ServerName, new Llm.ProbeResult(true, ["gemma-4-12b"], "11.3 GB"));
        var small = new Llm.LlmServer(EmbeddedEndpoint.BaseUrl, EmbeddedEndpoint.ServerName, new Llm.ProbeResult(true, ["gemma-4-e2b"], "4.3 GB"));
        var headed = SettingsMenu.ServerLabels([lm, big, small], headed: true);
        Assert.StartsWith("LM Studio      ", headed[0], StringComparison.Ordinal);
        Assert.StartsWith(Theme.ColorMarkup(Theme.Ink, "Gemma 4 12B".PadRight(SettingsMenu.EmbeddedModelNameFloor)), headed[1], StringComparison.Ordinal);
        string Plain(string markup) => Spectre.Console.Markup.Remove(markup);
        int EndOf(string label, string size) => Plain(label).IndexOf(size, StringComparison.Ordinal) + size.Length;
        Assert.Equal(EndOf(headed[1], "11.3 GB"), EndOf(headed[2], "4.3 GB"));
        Assert.Contains("   4.3 GB", Plain(headed[2]));
        var marked = SettingsMenu.ServerLabels([lm, big], headed: true, inUse: 1);
        Assert.StartsWith(Theme.MarkedMarkup("") + Theme.MarkedMarkup("Gemma 4 12B".PadRight(SettingsMenu.EmbeddedModelNameFloor)), marked[1], StringComparison.Ordinal);   // the mark covers the model's name alone
        Assert.Equal("LLM servers: Embedded Gemma 4 E2B UD-Q4_K_XL", SettingsMenu.ServerListLine([row]));
    }

    /// <summary>
    /// Under the Docker heading a Docker row starts at its container's name, no <c>Docker</c> name (2026-12-09, Item #3, the user's ask) and no
    /// <c>docker:</c> before it (2026-12-10, the user's ask; the no-pane list keeps the address), and each
    /// headed section's columns are measured among its own rows; unheaded the name stays and one width spans every row; the in-use mark covers the address.
    /// </summary>
    [Fact]
    public void ADockerRow_UnderItsHeading_StartsAtItsAddress_ItsColumnsItsOwn()
    {
        var docker = new Llm.LlmServer(NeonSidekick.Docker.DockerEndpoint.BaseUrl("sglang_a"), "Docker", new Llm.ProbeResult(true, ["m"], "running"));
        var lm = new Llm.LlmServer(new Uri("http://127.0.0.1:1234/v1/a/long/path/for/width"), "LM Studio", new Llm.ProbeResult(true, ["m"], "1 chat model"));
        const string address = "sglang_a";
        Assert.Contains(NeonSidekick.Docker.DockerServerText.UrlDisplay("sglang_a"), SettingsMenu.ServerListLine([docker]), StringComparison.Ordinal);
        string Plain(string markup) => Spectre.Console.Markup.Remove(markup);

        var headed = SettingsMenu.ServerLabels([lm, docker], headed: true);
        Assert.StartsWith(Theme.ColorMarkup(Theme.Ink, address), headed[1], StringComparison.Ordinal);
        Assert.Equal(address.Length + 2, Plain(headed[1]).IndexOf("running", StringComparison.Ordinal));   // its own section's width: no pad to the long URL
        var unheaded = SettingsMenu.ServerLabels([lm, docker]);
        Assert.StartsWith("Docker", Plain(unheaded[1]), StringComparison.Ordinal);
        Assert.Equal(Plain(unheaded[0]).IndexOf("1 chat model", StringComparison.Ordinal), Plain(unheaded[1]).IndexOf("running", StringComparison.Ordinal));
        Assert.StartsWith(Theme.MarkedMarkup("") + Theme.MarkedMarkup(address), SettingsMenu.ServerLabels([lm, docker], headed: true, inUse: 1)[1], StringComparison.Ordinal);
    }

    /// <summary>
    /// A long name widens the embedded name column (2026-12-11, plan Item #9, the user's screenshot: your catalog's "OpenUncensored Qwen4 35B A3B Uncensored"
    /// ran into its quantization): the widest name plus two, 32 the floor and 48 the cap (a longer name cut with …); /server measures the rows listed,
    /// the catalog every row, so a filter never moves its columns.
    /// </summary>
    [Fact]
    public void ALongEmbeddedName_WidensTheColumn_TheQuantsInLine()
    {
        var gemma = EmbeddedModelCatalog.Find("gemma-4-12b")!;
        var longName = gemma with { Id = "openuncensored-qwen4-35b-a3b-uncensored-q2-k", Display = "OpenUncensored Qwen4 35B A3B Uncensored", Quant = "Q2_K", Yours = true };
        var tooLong = gemma with { Id = "x", Display = new string('n', 60) };
        Assert.Equal(32, SettingsMenu.EmbeddedNameColumn(EmbeddedModelCatalog.Models));
        Assert.Equal(41, SettingsMenu.EmbeddedNameColumn([gemma, longName]));
        Assert.Equal(48, SettingsMenu.EmbeddedNameColumn([tooLong]));
        Assert.Equal(new string('n', 45) + "…  ", SettingsMenu.EmbeddedNameCell(tooLong.Display, 48));
        Assert.Equal(32, SettingsMenu.EmbeddedModelNameFloor);
        Assert.Equal(48, SettingsMenu.EmbeddedModelNameCap);

        string Plain(string markup) => Spectre.Console.Markup.Remove(markup);
        EmbeddedModelCatalog.SetYours([longName]);
        try
        {
            var rows = new[] { gemma, longName }.Select(m => new Llm.LlmServer(EmbeddedEndpoint.BaseUrl, EmbeddedEndpoint.ServerName, new Llm.ProbeResult(true, [m.Id], EmbeddedLlmText.InstalledDetail(m)))).ToList();
            var labels = SettingsMenu.ServerLabels(rows, headed: true).Select(Plain).ToList();
            Assert.StartsWith("OpenUncensored Qwen4 35B A3B Uncensored  Q2_K", labels[1], StringComparison.Ordinal);
            Assert.Equal(41, labels[0].IndexOf(gemma.Quant, StringComparison.Ordinal));   // every row's quant in line
            Assert.Equal(41, labels[1].IndexOf("Q2_K", StringComparison.Ordinal));
            var alone = Plain(SettingsMenu.ServerLabels([rows[0]], headed: true)[0]);
            Assert.Equal(32, alone.IndexOf(gemma.Quant, StringComparison.Ordinal));   // without it listed, 32 as before
        }
        finally
        {
            EmbeddedModelCatalog.SetYours([]);
        }

        // The catalog measures every row, shown or not.
        var catalog = SettingsMenu.EmbeddedModelLabels([gemma, longName], _ => EmbeddedModelState.Absent).Select(Plain).ToList();
        Assert.Equal(41, catalog[0].IndexOf(gemma.Quant, StringComparison.Ordinal));
        Assert.Equal(41, catalog[1].IndexOf("Q2_K", StringComparison.Ordinal));
    }

    /// <summary>The catalog's model in use drawn marked (2026-12-09, Item #5): its name and quantization in the marked style, the columns where they were.</summary>
    [Fact]
    public void TheCatalogsModelInUse_IsMarked_NoColumnMoves()
    {
        var model = EmbeddedModelCatalog.Models[0];
        var state = new EmbeddedModelState(EmbeddedModelStateKind.Installed);
        string plain = SettingsMenu.EmbeddedModelLabel(model, state, 20);
        string marked = SettingsMenu.EmbeddedModelLabel(model, state, 20, inUse: true);
        Assert.StartsWith(Theme.MarkedMarkup(model.Display.PadRight(SettingsMenu.EmbeddedModelNameFloor)), marked, StringComparison.Ordinal);
        Assert.Equal(Spectre.Console.Markup.Remove(plain), Spectre.Console.Markup.Remove(marked));
        var labels = SettingsMenu.EmbeddedModelLabels([model, EmbeddedModelCatalog.Models[1]], _ => state, inUse: model);
        Assert.Contains(Theme.MarkedMarkup(model.Display.PadRight(SettingsMenu.EmbeddedModelNameFloor)), labels[0], StringComparison.Ordinal);
        Assert.DoesNotContain("bold", labels[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnThePane_TheRows_ReadTheDiskAndTheMachine()
    {
        var (menu, pane, _) = EmbeddedPane(new FakeEmbeddedLlm().Installed("gemma-4-e2b"));
        GoTo(SettingsTab.Embedded);
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains("1 of 51 installed (4.3 GB)", Output);
        Assert.Contains("auto (cuda: fake driver)", Output);
        pane.Dispose();
    }

    /// <summary>
    /// The catalog's control rows hold still (2026-12-12, the user's report: Item #31 pinned /server's embedded-only list, and Settings ›
    /// Embedded models' KV, budget and filter rows still scrolled off with the models): at the last model they are still drawn first.
    /// </summary>
    [Fact]
    public async Task OnThePane_TheCatalogsButtonRows_HoldStill_AtTheLastModel()
    {
        var (menu, pane, _) = EmbeddedPane();
        _console.Profile.Height = 40;           // short enough that the 50 models scroll
        GoTo(SettingsTab.Embedded);
        Push(Keys.Down, Keys.Enter);            // the catalog
        Push(Keys.End, Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);
        pane.Dispose();

        string output = Output;
        int more = output.LastIndexOf("▲ ", StringComparison.Ordinal);   // the last catalog frame, scrolled to its end
        Assert.True(more > 0, output);
        int top = output.LastIndexOf(SettingsMenu.EmbeddedCatalogCrumb, more, StringComparison.Ordinal);
        string frame = output[top..more];
        Assert.Contains(EmbeddedLlmText.KvButton(_settings.Current.EmbeddedKvCache, _settings.Current.EmbeddedFitContext), frame);
        Assert.Contains(EmbeddedLlmText.VramBudgetButton(_settings.Current.EmbeddedVramBudget), frame);
    }

    [Fact]
    public async Task OnThePane_UseNow_OnAnInstalledModel_ClosesThePane_AndHandsItOver()
    {
        var (menu, pane, embedded) = EmbeddedPane(new FakeEmbeddedLlm().Installed("gemma-4-e2b"));
        GoTo(SettingsTab.Embedded);
        Push(Keys.Down, Keys.Enter);            // Catalog (under the switch since 2026-09-29): the catalog, on Gemma 4 12B
        Down(NormalRow("gemma-4-e2b"));
        Push(Keys.Enter);                       // Gemma 4 E2B: its page
        Push(Keys.Enter);                       // Use now

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        Assert.Equal("gemma-4-e2b", menu.TakePendingEmbeddedModel()!.Id);
        Assert.Null(menu.TakePendingEmbeddedModel());   // taken once
        Assert.Contains(SettingsMenu.UseNowRow, Output);
        Assert.Contains(SettingsMenu.RemoveRow(EmbeddedModelCatalog.Find("gemma-4-e2b")!), Output);
        Assert.Equal("", _settings.Current.LlmUrl);   // the screen saves it, after an install if need be
        Assert.Empty(embedded.Removes);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_TheCatalogsFilters_ThinTheRows_ASizeAndUncensoredTogether()
    {
        // Later on 2026-09-29 (the user's ask): 8GB (the size button's first step, S since later on 2026-10-13; 1 before) and
        // uncensored (X since later on 2026-09-30) lit, the first row is the first catalog model at most 8 GB that is uncensored.
        var (menu, pane, _) = EmbeddedPane();
        GoTo(SettingsTab.Embedded);
        Push(Keys.Down, Keys.Enter);            // the catalog
        Push(Keys.Alt('s'), Keys.Alt('x'));
        Push(Keys.Enter);                       // the first row left: its page
        Push(Keys.Enter);                       // Install

        await menu.ShowAsync(CancellationToken.None);

        var filter = new EmbeddedModelFilter(8, true);
        var first = FixtureCatalog.WithBuiltIns.First(m => filter.Matches(m));   // the fake's catalog: the uncensored builds are fixtures since 2026-12-12
        Assert.True(first.Uncensored);
        Assert.Equal(first.Id, menu.TakePendingEmbeddedModel()!.Id);
        Assert.Contains(" 📏 size: any · ✓ show: all · ⇅ sort (name) · ⇉ drafter · ◌ uncensored ", Output);   // the catalog's show button after the size (one button each since later on 2026-10-13), uncensored last (later on 2026-09-30)
        Assert.Contains(" 📏 size: 8GB · ✓ show: all · ", Output);
        Assert.Contains(EmbeddedModelFilter.CatalogKeys, Output);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_SortSize_PutsTheSmallestModelFirst_AndPressedAgain_TheCatalogsOrder()
    {
        // 2026-09-30 (the user's ask): S sorts by size (O since later on 2026-10-13), the smallest model on top, and the button reads
        // sort (size) (2026-10-02: the order shown); again, the catalog's order, and it reads sort (name).
        var big = EmbeddedModelCatalog.Find("gemma-4-31b")!;
        var small = EmbeddedModelCatalog.Find("gemma-4-e2b")!;
        var (menu, pane, _) = EmbeddedPane(new FakeEmbeddedLlm { Catalog = [big, small] });
        GoTo(SettingsTab.Embedded);
        Push(Keys.Down, Keys.Enter);            // the catalog: 31B, then E2B
        Push(Keys.Alt('o'), Keys.Home);        // sort size: E2B, then 31B; the top row
        Push(Keys.Enter, Keys.Escape);          // E2B's page, closed
        Push(Keys.Alt('o'), Keys.Home);        // dark again: 31B on top
        Push(Keys.Enter);                       // 31B's page
        Push(Keys.Enter);                       // Install

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(big.Id, menu.TakePendingEmbeddedModel()!.Id);
        Assert.Contains(" › " + small.Display, Output);   // the sorted top row's page came first
        Assert.Contains(" ⇅ sort (name) · ⇉ drafter · ◌ uncensored ", Output);   // uncensored last (later on 2026-09-30)
        Assert.Contains(" ⇅ sort (size) · ⇉ drafter · ◌ uncensored ", Output);   // while sorted by size
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_Drafter_KeepsTheModelsThatDraft()
    {
        // Later on 2026-09-30 (the user's ask): D lights drafter, and HauhauCS's E2B, which has none, goes.
        var plain = FixtureCatalog.Model("gemma-4-e2b-uncensored");
        var drafted = EmbeddedModelCatalog.Find("gemma-4-e2b")!;
        Assert.False(plain.HasMtp);
        Assert.True(drafted.HasMtp);
        var (menu, pane, _) = EmbeddedPane(new FakeEmbeddedLlm { Catalog = [plain, drafted] });
        GoTo(SettingsTab.Embedded);
        Push(Keys.Down, Keys.Enter);            // the catalog: the uncensored E2B, then Unsloth's
        Push(Keys.Alt('d'), Keys.Home);        // drafter: Unsloth's alone; the top row
        Push(Keys.Enter);                       // its page
        Push(Keys.Enter);                       // Install

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(drafted.Id, menu.TakePendingEmbeddedModel()!.Id);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_InstalledAndUninstalled_AreARadioPair_OnTheDisksState()
    {
        // Later on 2026-09-29 (the user's ask): installed keeps the installed models, uninstalled the others; one show button on I since later on 2026-10-13 (I and U before).
        var (menu, pane, _) = EmbeddedPane(new FakeEmbeddedLlm().Installed("gemma-4-e2b"));
        GoTo(SettingsTab.Embedded);
        Push(Keys.Down, Keys.Enter);            // the catalog
        Push(Keys.Alt('i'));                   // installed: E2B alone, the cursor on it
        Push(Keys.Enter, Keys.Escape);          // its page (Use now, Remove, Back), closed
        Push(Keys.Alt('i'));                   // uninstalled: E2B gone, the first row the catalog's first
        Push(Keys.Enter);                       // Gemma 4 12B's page
        Push(Keys.Enter);                       // Install

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal("gemma-4-12b", menu.TakePendingEmbeddedModel()!.Id);
        Assert.Contains(SettingsMenu.UseNowRow, Output);   // the installed one's page came first
        pane.Dispose();
    }

    [Fact]
    public void TheUncensoredColumn_MarksEveryUncensoredBuild_ANormalModelBlank()
    {
        // Later on 2026-09-29 (the user's picks): ⛓️‍💥 an uncensored build after 🛠️; an aggressive one wore ⛓️‍💥⚔️ from 2026-10-02 (💢 until
        // then) until 2026-10-14 (the user's ask: one mark for every uncensored build).
        Assert.Equal("⛓️‍💥", EmbeddedLlmText.UncensoredGlyph);
        Assert.Equal(2, TextCells.Width(EmbeddedLlmText.UncensoredGlyph));   // one glyph in two cells, as Windows Terminal draws the ZWJ sequence
        var balanced = FixtureCatalog.Model("gemma-4-12b-qat-uncensored");
        var aggressive = FixtureCatalog.Model("gemma-4-e2b-uncensored");
        var normal = EmbeddedModelCatalog.Find("gemma-4-12b")!;
        Assert.Equal(Marks + "  ⛓️‍💥", EmbeddedLlmText.CapabilityColumns(balanced, "", 0));
        Assert.EndsWith("  👁️  🛠️  ⛓️‍💥", EmbeddedLlmText.CapabilityColumns(aggressive, "", 0));   // HauhauCS's "Aggressive" build: the one mark
        Assert.Equal(Marks, EmbeddedLlmText.CapabilityColumns(normal, "", 0));
        Assert.EndsWith("  ⛓️‍💥", SettingsMenu.EmbeddedModelLabel(aggressive, EmbeddedModelState.Absent));
        Assert.DoesNotContain("⚔️", SettingsMenu.EmbeddedModelLabel(aggressive, EmbeddedModelState.Absent));
    }

    [Fact]
    public async Task OnThePane_TheUncensoredBuilds_AreLeftOutByDefault_AndXShowsThemAlone()
    {
        // Later on 2026-09-30 (the user's ask): the normal E2B alone at first; X, the uncensored one alone; X again, the normal one.
        var normal = EmbeddedModelCatalog.Find("gemma-4-e2b")!;
        var uncensored = FixtureCatalog.Model("gemma-4-e2b-uncensored");
        var (menu, pane, _) = EmbeddedPane(new FakeEmbeddedLlm { Catalog = [uncensored, normal] });
        GoTo(SettingsTab.Embedded);
        Push(Keys.Down, Keys.Enter);            // the catalog: the normal E2B alone
        Push(Keys.Enter, Keys.Escape);          // its page, closed
        Push(Keys.Alt('x'), Keys.Home);        // uncensored: HauhauCS's E2B alone
        Push(Keys.Enter);                       // its page
        Push(Keys.Enter);                       // Install

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(uncensored.Id, menu.TakePendingEmbeddedModel()!.Id);
        Assert.Contains(" › " + normal.Display + " ", Output);   // the normal one's page came first
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_AnUncensoredModelInUse_OpensWithUncensoredLit_OnItsRow()
    {
        // Later on 2026-09-30 (the user's pick): the saved model is shown, and the cursor starts on it.
        _settings.Update(d =>
        {
            d.LlmUrl = "embedded";
            d.LlmModel = "gemma-4-e2b-uncensored";
        });
        var normal = EmbeddedModelCatalog.Find("gemma-4-e2b")!;
        var uncensored = FixtureCatalog.Model("gemma-4-e2b-uncensored");
        var (menu, pane, _) = EmbeddedPane(new FakeEmbeddedLlm { Catalog = [normal, uncensored] }.Installed(uncensored.Id));
        GoTo(SettingsTab.Embedded);
        Push(Keys.Down, Keys.Enter);            // the catalog: uncensored lit, on HauhauCS's E2B
        Push(Keys.Enter);                       // its page
        Push(Keys.Enter);                       // Use now

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(uncensored.Id, menu.TakePendingEmbeddedModel()!.Id);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_ASizePressedAgain_ShowsEveryModel_AndOneThatPassesNothingSaysSo()
    {
        var big = EmbeddedModelCatalog.Find("gemma-4-31b")!;
        var small = EmbeddedModelCatalog.Find("gemma-4-e2b")!;
        var (menu, pane, _) = EmbeddedPane(new FakeEmbeddedLlm { Catalog = [big, small] });
        GoTo(SettingsTab.Embedded);
        Push(Keys.Down, Keys.Enter);            // the catalog: 31B, then E2B
        Push(Keys.Alt('s'));                   // 8GB: E2B alone, the cursor on it
        Push(Keys.Alt('s'), Keys.Alt('s'));   // 16GB, then any: every model, the cursor kept on E2B
        Push(Keys.Alt('x'));                   // uncensored: neither is
        Push(Keys.Enter);                       // the no-match row: nothing opens
        Push(Keys.Alt('x'));                   // dark again: both, the cursor still on E2B
        Push(Keys.Enter);                       // E2B's page
        Push(Keys.Enter);                       // Install

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(small.Id, menu.TakePendingEmbeddedModel()!.Id);
        Assert.Contains(EmbeddedLlmText.NoFilterMatch, Output);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_Install_OnAMissingModel_ClosesThePane_AndHandsItOver()
    {
        var (menu, pane, embedded) = EmbeddedPane(new FakeEmbeddedLlm { RuntimeBytes = 577_081_932 });
        GoTo(SettingsTab.Embedded);
        Push(Keys.Down, Keys.Enter);            // the catalog, on Gemma 4 12B
        Down(NormalRow("gemma-4-e4b-qat"));
        Push(Keys.Enter);                       // Gemma 4 E4B QAT: its page
        Push(Keys.Enter);                       // Install

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal("gemma-4-e4b-qat", menu.TakePendingEmbeddedModel()!.Id);
        Assert.Contains(SettingsMenu.InstallRow(EmbeddedModelCatalog.Find("gemma-4-e4b-qat")!, 577_081_932), Output);
        Assert.Empty(embedded.Installs);   // the screen installs it, under the spinner
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_Remove_AsksFirst_ThenDeletes_AndStaysOnTheCatalog()
    {
        var (menu, pane, embedded) = EmbeddedPane(new FakeEmbeddedLlm().Installed("gemma-4-e2b"));
        GoTo(SettingsTab.Embedded);
        Push(Keys.Down, Keys.Enter);            // the catalog, on Gemma 4 12B
        Down(NormalRow("gemma-4-e2b"));
        Push(Keys.Enter);                       // Gemma 4 E2B
        Push(Keys.Down, Keys.Enter);            // Remove (4.2 GB)
        Push(Keys.Down, Keys.Enter);            // Yes (the cursor opens on No)
        Push(Keys.Escape, Keys.Escape);         // out of the catalog, then the settings

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(["gemma-4-e2b"], embedded.Removes);
        string question = EmbeddedLlmText.RemoveQuestion(EmbeddedModelCatalog.Find("gemma-4-e2b")!);
        Assert.Contains(question, Output);
        Assert.Contains(EmbeddedLlmText.Removed(EmbeddedModelCatalog.Find("gemma-4-e2b")!), Output);
        Assert.Null(menu.TakePendingEmbeddedModel());
        // The yes/no asked inside the visit (2026-10-14, ConfirmAsync's close: false): the pane never closed under it — the input
        // line comes back once, at the settings' own close, not between the question and the catalog.
        string after = Output[Output.IndexOf(question, StringComparison.Ordinal)..];
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(after, "\n› \n"));
        pane.Dispose();
    }

    /// <summary>
    /// A partly downloaded model offers Remove too (2026-09-29, the user's ask): after a yes the screen's hook runs first — it
    /// stops a download of that model under way — then the folder goes, and the catalog stays.
    /// </summary>
    [Fact]
    public async Task OnThePane_APartialModel_OffersRemove_TheHookFirst_ThenTheFolder()
    {
        var (menu, pane, embedded) = EmbeddedPane(new FakeEmbeddedLlm().Partial("gemma-4-e4b-qat", 40));
        var removesAtHook = new List<int>();
        menu.BeforeEmbeddedRemove = (model, _) =>
        {
            Assert.Equal("gemma-4-e4b-qat", model.Id);
            removesAtHook.Add(embedded.Removes.Count);
            return Task.CompletedTask;
        };
        GoTo(SettingsTab.Embedded);
        Push(Keys.Down, Keys.Enter);            // the catalog, on Gemma 4 12B
        Down(NormalRow("gemma-4-e4b-qat"));
        Push(Keys.Enter);                       // Gemma 4 E4B QAT: its page
        Push(Keys.Down, Keys.Enter);            // Remove (the partial download)
        Push(Keys.Down, Keys.Enter);            // Yes
        Push(Keys.Escape, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        Assert.Equal(["gemma-4-e4b-qat"], embedded.Removes);
        Assert.Equal([0], removesAtHook);       // the hook before the removal
        Assert.Contains(SettingsMenu.RemovePartialRow, Output);
        Assert.Contains(EmbeddedLlmText.RemovePartialQuestion(EmbeddedModelCatalog.Find("gemma-4-e4b-qat")!), Output);
        Assert.Null(menu.TakePendingEmbeddedModel());
        pane.Dispose();
    }

    /// <summary>
    /// Removing the model the saved LLM names (2026-09-29, the user's ask): the URL and model are cleared with a notice, and
    /// the menu reports an LLM change so the screen reconnects — to none. Another model's removal leaves them be.
    /// </summary>
    [Fact]
    public async Task OnThePane_RemovingTheModelInUse_ClearsTheLlmUrlAndModel_AndAsksForAReconnect()
    {
        _settings.Update(d =>
        {
            d.LlmUrl = "embedded";
            d.LlmModel = "gemma-4-e2b";
        });
        var (menu, pane, embedded) = EmbeddedPane(new FakeEmbeddedLlm().Installed("gemma-4-e2b"));
        GoTo(SettingsTab.Embedded);
        Push(Keys.Down, Keys.Enter);            // the catalog, on Gemma 4 E2B: the saved model (later on 2026-09-30)
        Push(Keys.Enter);                       // Gemma 4 E2B
        Push(Keys.Down, Keys.Enter);            // Remove
        Push(Keys.Down, Keys.Enter);            // Yes
        Push(Keys.Escape, Keys.Escape);

        Assert.Equal(SettingsChanges.Llm, await menu.ShowAsync(CancellationToken.None));

        Assert.Equal(["gemma-4-e2b"], embedded.Removes);
        Assert.Equal(("", ""), (_settings.Current.LlmUrl, _settings.Current.LlmModel));
        Assert.Contains(SettingsMenu.EmbeddedLlmClearedNotice, Output);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_RemovingAnotherModel_LeavesTheLlmBe()
    {
        _settings.Update(d =>
        {
            d.LlmUrl = "embedded";
            d.LlmModel = "gemma-4-12b";
        });
        var (menu, pane, embedded) = EmbeddedPane(new FakeEmbeddedLlm().Installed("gemma-4-e2b", "gemma-4-12b"));
        GoTo(SettingsTab.Embedded);
        Push(Keys.Down, Keys.Enter);            // the catalog, on the saved Gemma 4 12B
        Down(NormalRow("gemma-4-e2b") - NormalRow("gemma-4-12b"));
        Push(Keys.Enter);                       // Gemma 4 E2B
        Push(Keys.Down, Keys.Enter);
        Push(Keys.Down, Keys.Enter);
        Push(Keys.Escape, Keys.Escape);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        Assert.Equal(["gemma-4-e2b"], embedded.Removes);
        Assert.Equal(("embedded", "gemma-4-12b"), (_settings.Current.LlmUrl, _settings.Current.LlmModel));
        Assert.DoesNotContain(SettingsMenu.EmbeddedLlmClearedNotice, Output);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_TheTypedRows_CheckTheirRanges()
    {
        var (menu, pane, _) = EmbeddedPane();
        GoTo(SettingsTab.Embedded);
        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // Embedded idle unload (min) (2026-11-16, #44; under the warm-up, Loading, since 2026-12-04)
        Backspace(10);
        _console.Input.PushText("1441");
        Push(Keys.Enter);                       // refused
        Push(Keys.Enter);
        Backspace(10);
        _console.Input.PushText("20");
        Push(Keys.Enter);
        Push(Keys.Down, Keys.Enter); // Embedded context length, Context's first since 2026-12-04 (the switch first since 2026-09-29, the HF download type above since 2026-09-30; the filter type from later on 2026-09-29 to 2026-10-02; the warm-up above since 2026-12-02)
        Backspace(10);
        _console.Input.PushText("100");
        Push(Keys.Enter);                       // refused
        Push(Keys.Enter);
        Backspace(10);
        _console.Input.PushText("16384");
        Push(Keys.Enter);
        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // Embedded GPU layers (GPU's fourth since 2026-12-04; Show KV on tool bars above GPU until 2026-12-05: the backend, VRAM only and the budget above it; CPU layers hidden under VRAM only)
        Backspace(10);
        _console.Input.PushText("ALL");
        Push(Keys.Enter);                       // refused: all went on 2026-12-04, VRAM only's since
        Push(Keys.Enter);
        Backspace(10);
        _console.Input.PushText("40");
        Push(Keys.Enter);
        Push(Keys.Up, Keys.Enter);              // Embedded VRAM budget (%) (later on 2026-09-29; above the GPU layers since 2026-12-04)
        Backspace(10);
        _console.Input.PushText("9");
        Push(Keys.Enter);                       // refused: under 10 (2026-12-11; 50 until then)
        Push(Keys.Enter);
        Backspace(10);
        _console.Input.PushText("93 %");
        Push(Keys.Enter);
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.Llm, await menu.ShowAsync(CancellationToken.None));

        Assert.Equal(16_384, _settings.Current.EmbeddedContextSize);
        Assert.Equal(20, _settings.Current.EmbeddedIdleUnloadMinutes);
        Assert.Equal("20", SettingsMenu.EditableValue(SettingsField.EmbeddedIdleUnloadMinutes, _settings.Current));
        Assert.Contains("Embedded idle unload " + SettingsMenu.EmbeddedIdleUnloadMinutesRangeError + "; keeping 0.", Output);
        Assert.Equal("must be 0 (off) or 1 to 1440 minutes", SettingsMenu.EmbeddedIdleUnloadMinutesRangeError);
        Assert.Equal("40", _settings.Current.EmbeddedGpuLayers);
        Assert.Contains("Embedded GPU layers " + EmbeddedGpuLayers.Error + "; keeping auto.", Output);
        Assert.Equal(93, _settings.Current.EmbeddedVramBudget);
        Assert.Contains("Embedded context length " + EmbeddedContextSize.Error + "; keeping 0.", Output);   // fit, the default since later on 2026-09-29
        Assert.Contains("Embedded VRAM budget " + EmbeddedVramBudget.Error + "; keeping fit.", Output);   // the default since 2026-12-11 (91 from 2026-12-02)
        pane.Dispose();
    }

    /// <summary>
    /// The KV cache picker (2026-12-02; the fit target merged into it later that day, the user's call): the fit rows by target, then the fixed
    /// precisions, opening on the saved one. A fit row saves the target too; a fixed one keeps it for a later fit.
    /// </summary>
    [Fact]
    public async Task OnThePane_TheKvCacheRow_PicksAFitTarget_OrAPrecision()
    {
        var (menu, pane, _) = EmbeddedPane();
        GoTo(SettingsTab.Embedded);
        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // Embedded KV cache: opens on fit 128k (Context's second since 2026-12-04)
        Push(Keys.Up, Keys.Enter);                // fit 64k
        Push(Keys.Enter);                         // the picker again, on fit 64k
        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter);   // 192k, 256k, 16-bit, 8-bit … 8-bit
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.Llm, await menu.ShowAsync(CancellationToken.None));

        Assert.Equal(EmbeddedKvCache.Eight, _settings.Current.EmbeddedKvCache);
        Assert.Equal(65_536, _settings.Current.EmbeddedFitContext);   // kept for a later fit
        Assert.Contains("  · Embedded KV cache: fit 64k\n", Output);
        Assert.Contains("  · Embedded KV cache: 8-bit\n", Output);
        Assert.DoesNotContain("Embedded fit target", Output);
        pane.Dispose();
    }

    [Fact]
    public void TheKvCachePicker_ListsTheFitTargetsThenThePrecisions()
    {
        Assert.Equal(
            [("fit", 32_768), ("fit", 65_536), ("fit", 131_072), ("fit", 196_608), ("fit", 262_144), ("16-bit", null), ("8-bit", null), ("4-bit", null)],
            SettingsMenu.KvCacheChoices().Select(c => (c.Word, c.Target)));
        Assert.Equal("fit 128k  [#9A8BB8]the most precise cache that holds 128k[/]", SettingsMenu.EmbeddedKvCacheLabel("fit", 131_072));
        Assert.Equal("8-bit     [#9A8BB8]about half the memory, as fast[/]", SettingsMenu.EmbeddedKvCacheLabel("8-bit"));
    }

    /// <summary>
    /// GPU layers shows where the running model's layers went, and VRAM only's mark over a set count (2026-12-04, the user's ask; the
    /// "unused:" note of 2026-12-02 until then); CPU layers shows the rest, hidden while VRAM only is on.
    /// </summary>
    [Fact]
    public void TheGpuLayersNote_CountsTheRunningSplit_AndMarksACountVramOnlyOverrides()
    {
        var split = new LayerSplit(53, 65);
        Assert.Equal("53 of 65", EmbeddedLlmText.GpuLayersNote("auto", vramOnly: false, split));
        Assert.Null(EmbeddedLlmText.GpuLayersNote("auto", vramOnly: false, null));   // unknown: blank
        Assert.Null(EmbeddedLlmText.GpuLayersNote("auto", vramOnly: true, null));     // auto under VRAM only: nothing overridden
        Assert.Null(EmbeddedLlmText.GpuLayersNote(" auto", vramOnly: true, null));    // as the launch reads a hand edit (2026-12-05)
        Assert.Equal("65 of 65", EmbeddedLlmText.GpuLayersNote("auto", vramOnly: true, new LayerSplit(65, 65)));
        Assert.Equal("(VRAM only enabled)", EmbeddedLlmText.GpuLayersNote("50", vramOnly: true, null));   // before a load
        Assert.Equal("65 of 65 (VRAM only enabled)", EmbeddedLlmText.GpuLayersNote("50", vramOnly: true, new LayerSplit(65, 65)));
        Assert.Equal("12 of 65", EmbeddedLlmText.CpuLayersValue(split));
        Assert.Equal("", EmbeddedLlmText.CpuLayersValue(null));
        Assert.Equal("(VRAM only enabled)", EmbeddedLlmText.VramOnlyEnabledNote);
    }

    [Fact]
    public async Task OnThePane_GpuLayers_ShowsTheRunningSplit_AndCpuLayers_TheRest_WhileVramOnlyIsOff()
    {
        _settings.Update(d => d.EmbeddedVramOnly = false);
        var (menu, pane, embedded) = EmbeddedPane();
        embedded.SetRunning(new EmbeddedServerInfo(new Uri("http://127.0.0.1:1/v1"), 1, "k", LlamaBackend.Cuda, "m", false, null, new LayerSplit(53, 65)));
        GoTo(SettingsTab.Embedded);
        Push(Keys.Escape);
        await menu.ShowAsync(CancellationToken.None);
        Assert.Contains("auto  53 of 65", Output);
        Assert.Contains("CPU layers", Output);
        Assert.Contains("12 of 65", Output);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_VramOnly_HidesCpuLayers_AndMarksASetGpuLayerCount()
    {
        _settings.Update(d => d.EmbeddedGpuLayers = "50");   // VRAM only is on by default
        var (menu, pane, _) = EmbeddedPane();
        GoTo(SettingsTab.Embedded);
        Push(Keys.Escape);
        await menu.ShowAsync(CancellationToken.None);
        Assert.Contains("50  (VRAM only enabled)", Output);
        Assert.DoesNotContain("CPU layers", Output);
        pane.Dispose();
    }

    [Fact]
    public void CpuLayers_IsShownOnly_OffTheSearch_TheChangedCount_AndTheNoPaneList()
    {
        Assert.True(SettingsMenu.ShownOnly(SettingsField.EmbeddedCpuLayers));
        Assert.False(SettingsMenu.ShownOnly(SettingsField.EmbeddedGpuLayers));
        Assert.Equal("CPU layers", SettingsMenu.RowName(SettingsField.EmbeddedCpuLayers, "Embedded"));
        Assert.False(SettingsMenu.IsChanged(SettingsField.EmbeddedCpuLayers, new AppSettingsData(), "C:\\p"));
        Assert.False(SettingsMenu.IsToggle(SettingsField.EmbeddedCpuLayers));
        Assert.False(SettingsMenu.IsLlmField(SettingsField.EmbeddedCpuLayers));
        Assert.DoesNotContain(NeonSidekick.Help.NeonHelp.FindSettings("cpu layers"), r => r.Field == SettingsField.EmbeddedCpuLayers);
        Assert.Null(SettingsMenu.FieldFooter(SettingsField.EmbeddedCpuLayers).Last);   // no default line
        Assert.Equal(NeonSidekick.Help.HelpText.ShownOnlyDefault, NeonSidekick.Help.HelpLocation.Default(SettingsField.EmbeddedCpuLayers));
        int tab = (int)SettingsTab.Embedded;
        Assert.Contains(SettingsField.EmbeddedCpuLayers, SettingsMenu.ShownTabFields(tab, new AppSettingsData { EmbeddedVramOnly = false }));
        Assert.DoesNotContain(SettingsField.EmbeddedCpuLayers, SettingsMenu.ShownTabFields(tab, new AppSettingsData { EmbeddedVramOnly = true }));
        Assert.Equal(-1, SettingsMenu.RowOf(tab, SettingsField.EmbeddedCpuLayers, new AppSettingsData { EmbeddedVramOnly = true }));
        // VRAM only sits above the row that comes and goes, so a flip keeps the cursor on it
        Assert.Equal(SettingsMenu.RowOf(tab, SettingsField.EmbeddedVramOnly, new AppSettingsData { EmbeddedVramOnly = true }),
            SettingsMenu.RowOf(tab, SettingsField.EmbeddedVramOnly, new AppSettingsData { EmbeddedVramOnly = false }));
    }

    /// <summary>
    /// A row picked maps against the rows drawn (a review finding, 2026-12-05): VRAM only flipped from outside while the pane is up (the CPU
    /// layers row gone from a fresh read) still flips the row under the cursor, Vision, not the Drafter that a re-read would put there.
    /// </summary>
    [Fact]
    public async Task OnThePane_VramOnlyFlippedUnderThePane_ThePickIsTheDrawnRow()
    {
        _settings.Update(d => d.EmbeddedVramOnly = false);
        _console.Profile.Width = 240;
        var (menu, pane, input) = ClickablePaneMenu(cursorTop: 100);
        menu.EmbeddedLlm = new FakeEmbeddedLlm();
        bool vramOnly = false;
        menu.Effective = () =>
        {
            var data = AppSettings.Copy(_settings.Current);
            data.EmbeddedVramOnly = vramOnly;
            return data;
        };
        var before = _settings.Current;
        int vision = SettingsMenu.ShownTabFields((int)SettingsTab.Embedded, before).ToList().IndexOf(SettingsField.EmbeddedVision);
        input.Push([.. Enumerable.Repeat(Keys.Right, (int)SettingsTab.Embedded), .. Enumerable.Repeat(Keys.Down, vision)]);
        bool flipped = false;
        input.OnWait = () =>
        {
            if (!flipped)
            {
                // The queue ran out with the cursor on Vision: VRAM only turns on outside, then Space.
                flipped = true;
                vramOnly = true;
                input.Push(Keys.Char(' '), Keys.Escape);
            }
        };

        await menu.ShowAsync(CancellationToken.None);

        Assert.True(flipped);
        Assert.Equal(!before.EmbeddedVision, _settings.Current.EmbeddedVision);
        Assert.Equal(before.EmbeddedDrafter, _settings.Current.EmbeddedDrafter);
        pane.Dispose();
    }

    [Fact]
    public async Task EnterAndSpace_OnCpuLayers_DoNothing()
    {
        _settings.Update(d => d.EmbeddedVramOnly = false);
        var (menu, pane, _) = EmbeddedPane();
        var before = _settings.Current;
        GoTo(SettingsTab.Embedded);
        Down(SettingsMenu.ShownTabFields((int)SettingsTab.Embedded, _settings.Current).ToList().IndexOf(SettingsField.EmbeddedCpuLayers));
        Push(Keys.Enter);
        Push(Keys.Char(' '));
        Push(Keys.Escape);
        await menu.ShowAsync(CancellationToken.None);
        Assert.Equal(before.EmbeddedGpuLayers, _settings.Current.EmbeddedGpuLayers);
        Assert.False(_settings.Current.EmbeddedVramOnly);
        pane.Dispose();
    }

    [Fact]
    public void TheKvCacheRow_CarriesTheFitTarget()
    {
        Assert.Equal("fit 128k", SettingsMenu.FieldValue(SettingsField.EmbeddedKvCache, new AppSettingsData(), "C:\\p"));
        Assert.Equal("fit 64k", SettingsMenu.FieldValue(SettingsField.EmbeddedKvCache, new AppSettingsData { EmbeddedFitContext = 65_536 }, "C:\\p"));
        Assert.Equal("16-bit", SettingsMenu.FieldValue(SettingsField.EmbeddedKvCache, new AppSettingsData { EmbeddedKvCache = "16-bit", EmbeddedFitContext = 65_536 }, "C:\\p"));
        Assert.True(SettingsMenu.IsChanged(SettingsField.EmbeddedKvCache, new AppSettingsData { EmbeddedFitContext = 65_536 }, "C:\\p"));   // R resets the target too
        Assert.Equal("on", SettingsMenu.FieldValue(SettingsField.EmbeddedWarmup, new AppSettingsData(), "C:\\p"));
    }

    [Fact]
    public async Task OnThePane_TheBackendRow_IsAPicker()
    {
        var (menu, pane, _) = EmbeddedPane();
        GoTo(SettingsTab.Embedded);
        Push(Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Down, Keys.Enter); // Embedded backend: the page opens on auto (GPU's first since 2026-12-04, Loading and Context above it; one row nearer since Show KV on tool bars went, 2026-12-05)
        bool mac = OperatingSystem.IsMacOS();   // a Mac's picker is auto and metal (2026-10-07)
        Push(mac ? new[] { Keys.Down, Keys.Enter } : new[] { Keys.Down, Keys.Down, Keys.Enter }); // vulkan, or metal
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.Llm, await menu.ShowAsync(CancellationToken.None));

        Assert.Equal(mac ? "metal" : "vulkan", _settings.Current.EmbeddedBackend);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_TheHfDownloadTypeRow_IsAPicker_NeedingNoReconnect()
    {
        // 2026-09-30 (the user's ask): single or parallel, under the catalog (under the filter type until it went, 2026-10-02); read as each download starts.
        var (menu, pane, _) = EmbeddedPane();
        GoTo(SettingsTab.Embedded);
        Push(Keys.Down, Keys.Down, Keys.Enter); // Embedded download mode: the page opens on parallel
        Push(Keys.Up, Keys.Enter);              // single
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));

        Assert.Equal("single", _settings.Current.EmbeddedHfDownloadType);
        Assert.Contains("parallel  " + NeonSidekick.EmbeddedLlm.EmbeddedHfDownloadTypes.Describe("parallel"), Output);
        Assert.Equal("single", SettingsMenu.FieldValue(SettingsField.EmbeddedHfDownloadType, _settings.Current, "C:\\p"));
        pane.Dispose();
    }

    [Fact]
    public async Task Open_EmbeddedModels_StartsInTheCatalog_AnInstallClosingThePane()
    {
        // 2026-09-30 (the user's ask): the app's start with nothing to connect to opens the catalog itself.
        var (menu, pane, _) = EmbeddedPane();
        Push(Keys.Enter);                       // the catalog's first row: its page
        Push(Keys.Enter);                       // Install

        await menu.ShowAsync(CancellationToken.None, midTurn: false, SettingsField.EmbeddedModels);

        Assert.Equal(EmbeddedModelCatalog.Models[0].Id, menu.TakePendingEmbeddedModel()!.Id);
        pane.Dispose();
    }

    [Fact]
    public async Task Open_EmbeddedModels_Escape_LandsOnItsRow_OnTheEmbeddedTab()
    {
        var (menu, pane, _) = EmbeddedPane();
        Push(Keys.Escape);                      // out of the catalog: the settings list, on Catalog
        Push(Keys.Down, Keys.Enter);            // Embedded download mode, the row under it (the filter type's until 2026-10-02)
        Push(Keys.Up, Keys.Enter);              // single
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None, midTurn: false, SettingsField.EmbeddedModels));

        Assert.Equal("single", _settings.Current.EmbeddedHfDownloadType);
        Assert.Null(menu.TakePendingEmbeddedModel());
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_TheReasoningEstimateRow_IsAPicker_UnderPreserveThinking()
    {
        _console.Profile.Width = 240;
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.LocalCommon);   // Common since 2026-12-18
        Down(SettingsMenu.TabFields[(int)SettingsTab.LocalCommon].ToList().IndexOf(SettingsField.LlmReasoningEstimate));
        Push(Keys.Enter);                       // the page opens on tokenize, the default since 2026-12-07
        Push(Keys.Up, Keys.Enter);              // chars
        Push(Keys.Escape);

        Assert.Equal(SettingsChanges.None, await menu.ShowAsync(CancellationToken.None));   // read at each request: no reconnect

        Assert.Equal("chars", _settings.Current.LlmReasoningEstimate);
        Assert.Contains("  · 🖥️ Thinking estimate: chars", Output);
        pane.Dispose();
    }

    [Fact]
    public async Task WithNoEmbeddedModelOffered_TheCatalogSaysSo()
    {
        _console.Profile.Width = 240;
        var (menu, pane) = PaneMenu();
        GoTo(SettingsTab.Embedded);
        Push(Keys.Down, Keys.Enter);            // the catalog, under the switch
        Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(SettingsMenu.NoEmbeddedModelNotice, Output);
        Assert.Contains(SettingsMenu.EmbeddedModelsDoorLabel, Output);
        pane.Dispose();
    }
}

using NeonSidekick.App;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Llm;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// The fit marks in the pickers (2026-11-16, plan lucid-roaming-lantern #43): the catalog's rows marked with the legend as the caption (two
/// lines and a dim note since 2026-11-20, the capability legend over any embedded list), S
/// stopping at <c>size: fits</c> to keep the ones that fit; with no GPU read no mark, the caption saying why and S skipping the stop;
/// <c>/server</c>'s embedded rows marked, the highlighted one's marks in words in the details box (the legend until 2026-12-29); a row's mark pinned.
/// </summary>
public partial class SettingsMenuTests
{
    private const long TwelveGiB = 12L << 30;

    [Fact]
    public void AMarkedRow_LeadsItsCapabilityColumns_WithTheMark()
    {
        var e2b = EmbeddedModelCatalog.Find("gemma-4-e2b")!;
        var state = new EmbeddedModelState(EmbeddedModelStateKind.Absent);
        Assert.Equal(SettingsMenu.EmbeddedModelLabel(e2b, state, 0), SettingsMenu.EmbeddedModelLabel(e2b, state, 0, fit: null));
        Assert.EndsWith("  ✅" + Marks, SettingsMenu.EmbeddedModelLabel(e2b, state, 0, fit: FitMark.Fits), StringComparison.Ordinal);
        Assert.EndsWith("  🚫" + Marks, SettingsMenu.EmbeddedModelLabel(e2b, state, 0, fit: FitMark.WontFit), StringComparison.Ordinal);   // two cells: no pad

        var row = new LlmServer(EmbeddedEndpoint.BaseUrl, EmbeddedEndpoint.ServerName, new ProbeResult(false, ["gemma-4-e2b"], "installed"));
        Assert.EndsWith("installed[/]  🐢" + Marks, SettingsMenu.ServerLabel(row, 0, 0, FitMark.PartlyCpu), StringComparison.Ordinal);
        var lm = new LlmServer(new Uri("http://127.0.0.1:1234/v1"), "LM Studio", new ProbeResult(true, ["m"], "1 chat model"));
        Assert.Equal(SettingsMenu.ServerLabel(lm), SettingsMenu.ServerLabel(lm, 0, 0, FitMark.Fits));   // a network server has no columns
    }

    [Fact]
    public async Task OnThePane_TheCatalog_MarksEachModel_AndSizeFits_KeepsTheOnesThatFit()
    {
        var big = EmbeddedModelCatalog.Find("gemma-4-31b")!;
        var small = EmbeddedModelCatalog.Find("gemma-4-e2b")!;
        var (menu, pane, _) = EmbeddedPane(new FakeEmbeddedLlm { Catalog = [big, small], Gpu = TwelveGiB });
        GoTo(SettingsTab.Embedded);
        Push(Keys.Down, Keys.Enter);            // the catalog, opened on size: fits (2026-12-02, the user's ask): E2B (✅) alone, the 31B (🚫) left out
        Push(Keys.Home);
        Push(Keys.Enter);                       // its page
        Push(Keys.Enter);                       // Install

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal(small.Id, menu.TakePendingEmbeddedModel()!.Id);
        // The legend names only what the shown rows carry, on one line ending with the GPU's size (2026-12-09, Items #6 and #15), under the rows since
        // 2026-12-10 (Item #10): the E2B's ✅ and its glyphs; the hidden 31B's 🚫 not named. No 🐢 under Embedded VRAM only (on by default).
        string legend = EmbeddedLlmText.JoinParts(EmbeddedLlmText.FitMarksLegendOf([FitMark.Fits]), EmbeddedLlmText.CapabilityLegendOf([small]), HuggingFace.HfText.GpuPart(TwelveGiB))!;
        Assert.Contains(legend, Output);
        Assert.DoesNotContain("🚫 won't fit", Output);
        Assert.DoesNotContain("🐢 partly on the CPU", Output);
        Assert.DoesNotContain("⛓️‍💥 uncensored", Output);
        Assert.DoesNotContain("An estimate for this GPU", Output);
        Assert.True(Output.IndexOf(legend, StringComparison.Ordinal) > Output.IndexOf(small.Display + " ", StringComparison.Ordinal));
        Assert.Contains(EmbeddedLlmText.KvButtonGlyph + " KV: ", Output);   // the settings buttons with the filters (Item #15)
        Assert.Contains(" 📏 size: fits · 📦 show: all · ", Output);   // 📏 and ✓ since 2026-12-10 (Items #12, #13)
        Assert.DoesNotContain(" size: any · ", Output);   // the first draw is fits
        Assert.DoesNotContain("  🚫  ⚡", Output);         // the 31B never shown
        pane.Dispose();
    }

    /// <summary>
    /// The catalog's layout (2026-12-10, Item #10, the user's picks): one control row, the settings buttons │ the filters, when the widest titles fit
    /// the window, whatever the values shown (pressing show and size never splits it); two rows at 120 columns; the legend under the rows after a
    /// blank, the GPU size last, and no stop (End lands on the last model).
    /// </summary>
    [Theory]
    [InlineData(240, true)]
    [InlineData(120, false)]
    public async Task OnThePane_TheCatalog_OneControlRowWhenItFits_ThePressesNeverSplitIt_TheLegendUnderTheRows(int width, bool joined)
    {
        var big = EmbeddedModelCatalog.Find("gemma-4-31b")!;
        var small = EmbeddedModelCatalog.Find("gemma-4-e2b")!;
        var (menu, pane, _) = EmbeddedPane(new FakeEmbeddedLlm { Catalog = [small, big, FixtureCatalog.Model("gemma-4-e2b-uncensored")], Gpu = TwelveGiB });
        _console.Profile.Width = width;
        GoTo(SettingsTab.Embedded);
        Push(Keys.Down, Keys.Enter);                                       // the catalog, on fits
        Push(Keys.Alt('s'), Keys.Alt('i'), Keys.Alt('i'), Keys.Alt('i'));  // 8GB, then show installed, uninstalled, all
        Push(Keys.Alt('s'), Keys.Alt('s'));                                // 16GB, any: both rows
        Push(Keys.End, Keys.Enter);                                        // the last row's page, never the legend
        Push(Keys.Escape, Keys.Escape, Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        var kvLines = Output.Split('\n').Where(l => l.Contains(EmbeddedLlmText.KvButtonGlyph + " KV: ", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(kvLines);
        Assert.All(kvLines, l => Assert.Equal(joined, l.Contains(" │ 📏 size: ", StringComparison.Ordinal)));
        Assert.Contains("📏 size: 16GB · 📦 show: all", Output);
        string last = Output[Output.LastIndexOf(EmbeddedLlmText.KvButtonGlyph + " KV: ", StringComparison.Ordinal)..];
        int row = last.LastIndexOf(big.Display, StringComparison.Ordinal);
        int legend = last.IndexOf(HuggingFace.HfText.GpuPart(TwelveGiB), StringComparison.Ordinal);
        Assert.True(row >= 0 && legend > row, "the legend under the rows, the GPU size in it");
        Assert.Contains(big.Display + " " + big.Quant, Output);   // End, Enter: the 31B's page (its crumb)
        pane.Dispose();
    }

    /// <summary>
    /// A catalog longer than the pane (2026-12-10, the user's screenshot: "1–42 of 44", the legend out of reach): End brings the legend under the last
    /// row into view with it.
    /// </summary>
    [Fact]
    public async Task OnThePane_ALongCatalog_TheLastRowBringsTheLegendIntoView()
    {
        var (menu, pane, _) = EmbeddedPane(new FakeEmbeddedLlm { Catalog = [.. EmbeddedModelCatalog.Models.Where(m => !m.Uncensored)], Gpu = TwelveGiB });
        _console.Profile.Height = 24;
        GoTo(SettingsTab.Embedded);
        Push(Keys.Down, Keys.Enter);            // the catalog
        Push(Keys.Alt('s'), Keys.Alt('s'), Keys.Alt('s'));   // fits, 8GB, 16GB, any: every row, far more than the pane holds
        Push(Keys.End);
        Push(Keys.Escape, Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        string afterEnd = Output[Output.LastIndexOf(EmbeddedLlmText.KvButtonGlyph + " KV: ", StringComparison.Ordinal)..];
        Assert.Contains("▼", Output);   // the list runs past the pane
        Assert.Contains(HuggingFace.HfText.GpuPart(TwelveGiB), afterEnd);   // the legend's end, in view with the last row
        pane.Dispose();
    }

    /// <summary>
    /// The model in use marked 🚫 (2026-12-02, the user's call): the catalog opens on <c>size: any</c>, so its row shows with the cursor on it;
    /// S then goes to fits, as it always did.
    /// </summary>
    [Fact]
    public async Task OnThePane_TheCatalog_OpensOnAny_WhenTheModelInUseIsntMarkedToFit()
    {
        var big = EmbeddedModelCatalog.Find("gemma-4-31b")!;
        var small = EmbeddedModelCatalog.Find("gemma-4-e2b")!;
        _settings.Update(data =>
        {
            data.LlmUrl = "embedded";
            data.LlmModel = big.Id;
        });
        var (menu, pane, _) = EmbeddedPane(new FakeEmbeddedLlm { Catalog = [big, small], Gpu = TwelveGiB });
        GoTo(SettingsTab.Embedded);
        Push(Keys.Down, Keys.Enter);            // the catalog, on any: the 31B shows, the cursor on it
        Push(Keys.Escape, Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(" 📏 size: any · 📦 show: all · ", Output);
        Assert.DoesNotContain(" size: fits · ", Output);
        Assert.Contains("  🚫  ⚡", Output);
        pane.Dispose();
    }

    [Fact]
    public async Task OnThePane_WithNoGpuRead_TheCatalogSaysWhy_AndSizeSkipsFits()
    {
        var (menu, pane, _) = EmbeddedPane(new FakeEmbeddedLlm { Catalog = [EmbeddedModelCatalog.Find("gemma-4-e2b")!] });
        GoTo(SettingsTab.Embedded);
        Push(Keys.Down, Keys.Enter);            // the catalog
        Push(Keys.Alt('s'));                    // straight to 8GB
        Push(Keys.Home, Keys.Enter, Keys.Enter);

        await menu.ShowAsync(CancellationToken.None);

        // The note in the legend's place, the shown row's glyphs under it (2026-12-09, Item #15).
        string capabilities = EmbeddedLlmText.CapabilityLegendOf([EmbeddedModelCatalog.Find("gemma-4-e2b")!])!;
        Assert.Contains(EmbeddedLlmText.FitNoneCaption(FitNone.NoRead), Output);
        Assert.Contains(capabilities, Output);
        Assert.True(Output.IndexOf(EmbeddedLlmText.FitNoneCaption(FitNone.NoRead), StringComparison.Ordinal) < Output.IndexOf(capabilities, StringComparison.Ordinal));   // the reason over it
        Assert.DoesNotContain(EmbeddedLlmText.FitMarksLegendFor(partlyCpu: false), Output);
        Assert.Contains(" 📏 size: 8GB · 📦 show: all · ", Output);
        Assert.DoesNotContain("size: fits", Output);
        Assert.DoesNotContain("✅", Output);
        pane.Dispose();
    }

    [Fact]
    public async Task Server_OnThePane_TheEmbeddedRowsAreMarked_TheTypedFilterCountsInTheCaption()
    {
        _console.Profile.Width = 240;
        var (menu, pane) = PaneMenu();
        menu.EmbeddedLlm = new FakeEmbeddedLlm { Gpu = TwelveGiB };
        LlmServer Embedded(string id) => new(EmbeddedEndpoint.BaseUrl, EmbeddedEndpoint.ServerName, new ProbeResult(true, [id], "installed"));
        var servers = new[] { Server(1234, "LM Studio", "lm"), Embedded("gemma-4-31b"), Embedded("gemma-4-e2b") };

        Push(Keys.Alt('s'));                   // size: fits: the 31B goes, LM Studio stays
        Push(Keys.Up, Keys.Enter);              // opened on LM Studio (Self-hosted, 2026-12-06): up to E2B, Embedded's one row left
        Assert.Same(servers[2], await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));
        Assert.DoesNotContain("An estimate for this GPU", Output);   // /server's note went too (2026-12-02)
        // 2026-12-06 (the user's asks): no 🐢 under Embedded VRAM only (on by default), no ⛓️‍💥 (the button says it), no uncensored button
        // with no uncensored build listed. Since 2026-12-09 (Items #6 and #15) only what the shown rows carry, one line; the GPU's size on the
        // Embedded heading since 2026-12-10 (Item #7, the user's pick), the legend's end then.
        var e2bModel = EmbeddedModelCatalog.Find("gemma-4-e2b")!;
        // Since 2026-12-29 (the user's ask) in the details box, as the cursor reaches the model, never under the rows.
        string capabilities = EmbeddedLlmText.CapabilityLegendOf([e2bModel])!;
        Assert.Contains("installed · " + EmbeddedLlmText.FitMarksLegendOf([FitMark.Fits]) + " · " + capabilities, Output);
        Assert.DoesNotContain("\n  " + EmbeddedLlmText.FitMarksLegendOf([FitMark.Fits]) + " · ", Output);
        Assert.Contains("── Embedded · " + HuggingFace.HfText.GpuPart(TwelveGiB) + " ─", Output);
        Assert.DoesNotContain("🐢 partly on the CPU", Output);
        Assert.DoesNotContain("🛠️ tools · ⛓️‍💥 uncensored", Output);
        Assert.Contains("📏 size: any · ⇅ sort (name) ", Output);   // /server's list still opens on any
        Assert.Contains("📏 size: fits · ⇅ sort (name) ", Output);
        Assert.DoesNotContain("📏 size: any · ⇅ sort (name) · ", Output);

        _console.Input.PushText("e2b");         // typed: the filter's count the caption; the legend stays Embedded's rows (2026-12-06)
        Push(Keys.Enter);
        int mark = Output.Length;
        Assert.Same(servers[2], await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));
        Assert.Contains(MenuFilter.Caption("e2b", 1, 3), Output[mark..]);
        string last = Output[Output.LastIndexOf(MenuFilter.Caption("e2b", 1, 3), StringComparison.Ordinal)..];
        int buttons = last.IndexOf("📏 size: any · ", StringComparison.Ordinal);
        int model = last.IndexOf("Gemma 4 E2B", StringComparison.Ordinal);
        int legendAt = last.IndexOf(capabilities, StringComparison.Ordinal);
        Assert.True(buttons >= 0 && buttons < model && model < legendAt);   // the buttons, the row, then the box with its words (2026-12-29)
        Assert.DoesNotContain("── Embedded", last);   // one section left: no heading
        Assert.Contains(capabilities + " · " + HuggingFace.HfText.GpuPart(TwelveGiB), last);   // so the GPU's size ends the line
        pane.Dispose();
    }

    [Fact]
    public async Task Server_OnThePane_TheEmbeddedRows_SayTheContextEachWouldGet_TheRunningOneItsOwn()
    {
        // 2026-12-06 (the user's ask and answer): /hf's estimate from the weights' header on disk, by the fit mark; the running model's real one.
        _console.Profile.Width = 240;
        var (menu, pane) = PaneMenu();
        byte[] header = HfTestData.Qwen35().Bytes();
        var fake = new FakeEmbeddedLlm { Gpu = TwelveGiB }.Installed("gemma-4-e2b", "gemma-4-31b");
        fake.Headers["gemma-4-e2b"] = header;
        fake.Headers["gemma-4-31b"] = header;
        menu.EmbeddedLlm = fake;
        LlmServer Embedded(string id) => new(EmbeddedEndpoint.BaseUrl, EmbeddedEndpoint.ServerName, new ProbeResult(true, [id], "4.3 GB"));
        var servers = new[] { Server(1234, "LM Studio", "lm"), Embedded("gemma-4-e2b"), Embedded("gemma-4-31b") };
        var effective = _settings.Current;
        var e2b = EmbeddedModelCatalog.Find("gemma-4-e2b")!;
        var backend = fake.Backend(effective).Backend;
        var shape = HuggingFace.HfKv.Of(HfTestData.Qwen35().Header())!;
        // No ctx in the cell since 2026-12-08 (P8 Item #8, the user's ask: the column says Context); the ~ and the precision stay.
        string expected = HuggingFace.HfReport.ContextWords(HuggingFace.HfKv.Pick(shape, EmbeddedFit.Room(e2b, effective, TwelveGiB, backend)!.Value, 262144, effective), effective, ctxWord: false);
        Assert.StartsWith("~", expected);
        Assert.DoesNotContain("ctx", expected);

        Push(Keys.Enter);                       // size: any, so the 31B (🚫 on 12 GiB) shows too
        Assert.Same(servers[0], await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));
        Assert.Contains("  " + expected + " ", Output);
        Assert.Contains("  — ", Output);                                         // the 31B won't fit: a dash, as /hf's
        Assert.True(Output.IndexOf("4.3 GB  " + expected, StringComparison.Ordinal) >= 0, Output);   // after the size, before the marks

        menu.RunningContext = () => ("gemma-4-e2b", 135_000);
        int mark = Output.Length;
        Push(Keys.Enter);
        Assert.Same(servers[0], await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));
        Assert.Contains("4.3 GB  132k  ", Output[mark..]);                      // its own, no ~ and no ctx (P8 Item #8)
        Assert.DoesNotContain("132k ctx", Output[mark..]);
        Assert.DoesNotContain(expected, Output[mark..]);

        fake.Headers["gemma-4-e2b"] = [1, 2, 3];                                // garbage: no cell
        fake.Headers.Remove("gemma-4-31b");
        menu.RunningContext = null;
        mark = Output.Length;
        Push(Keys.Enter);
        Assert.Same(servers[0], await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));
        Assert.DoesNotMatch(@"~\d+k", Output[mark..]);                       // no context cell (no ctx to look for since P8 Item #8)
        Assert.DoesNotContain("  — ", Output[mark..]);
        pane.Dispose();
    }

    /// <summary>
    /// A file whose model keys come after its tokenizer (2026-12-11, plan Item #8, the user's screenshot: HauhauCS's Qwen3.8 rows had ✅ and no context)
    /// gets its context cell; and a model whose last load under this setup was measured shows that context, no ~ (Item #7), until the setup changes.
    /// </summary>
    [Fact]
    public async Task Server_KeysAfterTheTokenizer_GiveACell_AndAMeasuredLoad_ShowsItsOwn()
    {
        _console.Profile.Width = 240;
        var (menu, pane) = PaneMenu();
        byte[] late = new HfTestData.Gguf()
            .Str("general.architecture", "qwen35")
            .Str("tokenizer.ggml.pre", "qwen35")
            .Strings("tokenizer.ggml.tokens", [.. Enumerable.Range(0, 20_000).Select(i => "t" + i)])
            .U32("qwen35.block_count", 32)
            .U32("qwen35.context_length", 262144)
            .U32("qwen35.embedding_length", 4096)
            .U32("qwen35.attention.head_count", 16)
            .U32("qwen35.attention.head_count_kv", 4)
            .U32("qwen35.attention.key_length", 256)
            .U32("qwen35.attention.value_length", 256)
            .U32("qwen35.full_attention_interval", 4)
            .Bytes(tokenizer: false);
        Assert.True(late.Length > NeonSidekick.HuggingFace.GgufHeader.ReadBytes);   // the keys sit past the old 64 KB read
        var fake = new FakeEmbeddedLlm { Gpu = TwelveGiB }.Installed("gemma-4-e2b");
        fake.Headers["gemma-4-e2b"] = late;
        menu.EmbeddedLlm = fake;
        var servers = new[] { Server(1234, "LM Studio", "lm"), new LlmServer(EmbeddedEndpoint.BaseUrl, EmbeddedEndpoint.ServerName, new ProbeResult(true, ["gemma-4-e2b"], "4.3 GB")) };

        Push(Keys.Enter);
        Assert.Same(servers[0], await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));
        Assert.Matches(@"4\.3 GB  ~\d+k", Output);

        // Its last load under this setup got 381,440 (2026-12-11, Item #7): the row reads 381k, no ~.
        fake.FitMemory = EmbeddedFitMemory.Load(Path.Combine(_settings.ProfileDirectory));
        var effective = _settings.Current;
        var model = EmbeddedModelCatalog.Find("gemma-4-e2b")!;
        var setup = EmbeddedFitSetup.Of(model, effective, fake.Backend(effective).Backend, TwelveGiB);
        int setting = EmbeddedVramBudget.Effective(effective.EmbeddedVramBudget);
        fake.FitMemory.SaveContext(setup, setting, EmbeddedVramBudget.StartPercent(setting), 381_440, KvPrecision.Sixteen);
        int mark = Output.Length;
        Push(Keys.Enter);
        Assert.Same(servers[0], await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));
        Assert.Contains("4.3 GB  " + NeonSidekick.HuggingFace.HfRepo.ContextLabel(381_440), Output[mark..]);
        Assert.DoesNotMatch(@"4\.3 GB  ~", Output[mark..]);

        // Another budget is another setup: the estimate again.
        _settings.Update(d => d.EmbeddedVramBudget = 80);
        mark = Output.Length;
        Push(Keys.Enter);
        Assert.Same(servers[0], await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));
        Assert.Matches(@"4\.3 GB  ~\d+k", Output[mark..]);
        pane.Dispose();
    }

    /// <summary>A context cell's words (2026-12-11, plan Item #7): measured as is, with its precision under KV fit; else the estimate's; else none.</summary>
    [Fact]
    public void ContextCell_IsTheMeasured_ElseTheEstimate()
    {
        var fit = new NeonSidekick.Settings.AppSettingsData { EmbeddedKvCache = EmbeddedKvCache.Fit };
        var fixedKv = new NeonSidekick.Settings.AppSettingsData { EmbeddedKvCache = EmbeddedKvCache.Sixteen };
        string label = NeonSidekick.HuggingFace.HfRepo.ContextLabel(381_440);
        Assert.DoesNotContain("~", label);
        Assert.Equal(label + " 16-bit", NeonSidekick.HuggingFace.HfReport.ContextCell(381_440, "16-bit", null, fit));
        Assert.Equal(label, NeonSidekick.HuggingFace.HfReport.ContextCell(381_440, "16-bit", null, fixedKv));
        Assert.Equal("~354k", NeonSidekick.HuggingFace.HfReport.ContextCell(null, null, new NeonSidekick.HuggingFace.HfContextPick(KvPrecision.Sixteen, 354 * 1024), fixedKv));
        Assert.Null(NeonSidekick.HuggingFace.HfReport.ContextCell(null, null, null, fit));
    }

    /// <summary>
    /// An installed model whose header holds a KV cache too big for any context reads 🚫 and a dash on <c>/server</c>, never ✅ beside — (2026-12-07,
    /// review #23): the mark is the context cell's reconciled one.
    /// </summary>
    [Fact]
    public async Task Server_OnThePane_AFitTheHeaderContradicts_ReadsWontFit_AndADash()
    {
        _console.Profile.Width = 240;
        var (menu, pane) = PaneMenu();
        var fake = new FakeEmbeddedLlm { Gpu = TwelveGiB }.Installed("gemma-4-e2b");
        fake.Headers["gemma-4-e2b"] = HfTestData.HeavyKv().Bytes();
        menu.EmbeddedLlm = fake;
        var e2b = EmbeddedModelCatalog.Find("gemma-4-e2b")!;
        var effective = _settings.Current;
        Assert.Equal(FitMark.Fits, EmbeddedFit.Mark(e2b, effective, TwelveGiB, fake.Backend(effective).Backend));
        var servers = new[] { Server(1234, "LM Studio", "lm"), new LlmServer(EmbeddedEndpoint.BaseUrl, EmbeddedEndpoint.ServerName, new ProbeResult(true, ["gemma-4-e2b"], "4.3 GB")) };
        var reconciled = EmbeddedFit.CanBePartlyCpu(effective) ? FitMark.PartlyCpu : FitMark.WontFit;

        Push(Keys.Enter);
        Assert.Same(servers[0], await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));
        string row = Output.Split('\n').Last(l => l.Contains("4.3 GB", StringComparison.Ordinal));
        Assert.Contains(EmbeddedLlmText.FitGlyph(reconciled), row);
        Assert.DoesNotContain(EmbeddedLlmText.FitGlyph(FitMark.Fits), row);
        pane.Dispose();
    }

    /// <summary>
    /// Each installed model's header parsed once per open (2026-12-07, review #14): two filter presses in the catalog ask nothing again; a
    /// remove gives the row a fresh cell (none: it is no longer installed) rather than the cached one.
    /// </summary>
    [Fact]
    public async Task OnThePane_TheCatalog_ReadsEachHeaderOnce_AcrossFilterPresses_AndARemoveDropsItsCell()
    {
        _console.Profile.Width = 240;
        var e2b = EmbeddedModelCatalog.Find("gemma-4-e2b")!;
        var big = EmbeddedModelCatalog.Find("gemma-4-31b")!;
        var fake = new FakeEmbeddedLlm { Catalog = [e2b, big], Gpu = TwelveGiB }.Installed(e2b.Id, big.Id);
        byte[] header = HfTestData.Qwen35().Bytes();
        fake.Headers[e2b.Id] = header;
        fake.Headers[big.Id] = header;
        var (menu, pane, _) = EmbeddedPane(fake);
        GoTo(SettingsTab.Embedded);
        Push(Keys.Down, Keys.Enter);            // the catalog, on E2B
        Push(Keys.Alt('s'), Keys.Alt('s'));     // two filter presses
        Push(Keys.Enter);                       // E2B's page
        Push(Keys.Down, Keys.Enter);            // Remove
        Push(Keys.Down, Keys.Enter);            // Yes
        Push(Keys.Escape, Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal([e2b.Id], fake.Removes);
        Assert.Equal(1, fake.HeaderReads[e2b.Id]);
        Assert.Equal(1, fake.HeaderReads[big.Id]);
        string removed = EmbeddedLlmText.Removed(e2b);
        string after = Output[Output.LastIndexOf(removed, StringComparison.Ordinal)..];
        string e2bRow = after.Split('\n').Last(l => l.Contains(e2b.Display, StringComparison.Ordinal));
        Assert.DoesNotMatch(@"~\d+k", e2bRow);   // no context cell (no ctx to look for since 2026-12-08, P8 Item #8)
        pane.Dispose();
    }

    [Fact]
    public async Task Server_OnThePane_WithNoMark_SaysWhyUnderTheRows_AndTheModelsWordsInTheBox()
    {
        _console.Profile.Width = 240;
        var (menu, pane) = PaneMenu();
        menu.EmbeddedLlm = new FakeEmbeddedLlm { Gpu = TwelveGiB, Choice = new BackendChoice(LlamaBackend.Cpu, "no GPU") };
        var servers = new[] { Server(1234, "LM Studio", "lm"), new LlmServer(EmbeddedEndpoint.BaseUrl, EmbeddedEndpoint.ServerName, new ProbeResult(true, ["gemma-4-e2b"], "installed")) };

        Push(Keys.Alt('s'), Keys.Enter);       // the CPU backend: no fits stop, 8GB
        Assert.Same(servers[0], await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));
        Assert.DoesNotContain("An estimate for this GPU", Output);
        Assert.Contains("No fit marks: ", Output);   // why no marks (the CPU backend, or VRAM only on it), as the catalog and /hf say it (2026-12-09, Item #15)
        Assert.DoesNotContain(EmbeddedLlmText.FitMarksLegendFor(false), Output);
        string words = EmbeddedLlmText.CapabilityLegendOf([EmbeddedModelCatalog.Find("gemma-4-e2b")!])!;
        Assert.DoesNotContain(words, Output);   // on LM Studio the box says nothing of a model
        Assert.Contains("📏 size: 8GB · ", Output);

        int mark = Output.Length;
        Push(Keys.Up, Keys.Enter);              // the model: its words in the box, the reason still under the rows
        Assert.Same(servers[1], await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));
        string last = Output[Output.LastIndexOf("── Embedded", StringComparison.Ordinal)..];
        Assert.Contains("installed · " + words, Output[mark..]);
        int row = last.IndexOf("Gemma 4 E2B", StringComparison.Ordinal);
        int why = last.IndexOf("No fit marks: ", StringComparison.Ordinal);
        Assert.True(row >= 0 && why > row && why < last.IndexOf("── Endpoints", StringComparison.Ordinal), last);
        pane.Dispose();
    }
}

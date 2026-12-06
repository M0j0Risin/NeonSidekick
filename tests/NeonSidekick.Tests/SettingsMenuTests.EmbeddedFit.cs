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
/// <c>/server</c>'s embedded rows marked with the legend, the typed filter's caption over it while text is typed; a row's mark pinned.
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
        // The two legend lines, each on its own row (2026-11-20, the user's call); the estimate's note over them went 2026-12-02.
        Assert.Contains(EmbeddedLlmText.FitMarksLegend, Output);
        Assert.Contains(EmbeddedLlmText.CapabilityLegend, Output);
        Assert.DoesNotContain("An estimate for this GPU", Output);
        Assert.True(Output.IndexOf(EmbeddedLlmText.FitMarksLegend, StringComparison.Ordinal) < Output.IndexOf(EmbeddedLlmText.CapabilityLegend, StringComparison.Ordinal));
        Assert.Contains(" size: fits · show: all · ", Output);
        Assert.DoesNotContain(" size: any · ", Output);   // the first draw is fits
        Assert.DoesNotContain("  🚫  ⚡", Output);         // the 31B never shown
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

        Assert.Contains(" size: any · show: all · ", Output);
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
        Push(Keys.Char('s'));                   // straight to 8GB
        Push(Keys.Home, Keys.Enter, Keys.Enter);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(EmbeddedLlmText.FitNoneCaption(FitNone.NoRead), Output);
        Assert.Contains(EmbeddedLlmText.CapabilityLegend, Output);   // the columns' legend whatever the marks (2026-11-20)
        Assert.True(Output.IndexOf(EmbeddedLlmText.FitNoneCaption(FitNone.NoRead), StringComparison.Ordinal) < Output.IndexOf(EmbeddedLlmText.CapabilityLegend, StringComparison.Ordinal));   // the reason over it
        Assert.DoesNotContain(EmbeddedLlmText.FitMarksLegend, Output);
        Assert.Contains(" size: 8GB · show: all · ", Output);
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

        Push(Keys.Char('s'));                   // size: fits: the 31B goes, LM Studio stays
        Push(Keys.Up, Keys.Enter);              // opened on LM Studio (Self-hosted, 2026-12-06): up to E2B, Embedded's one row left
        Assert.Same(servers[2], await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));
        Assert.DoesNotContain("An estimate for this GPU", Output);   // /server's note went too (2026-12-02)
        Assert.Contains(EmbeddedLlmText.FitMarksLegend, Output);
        Assert.Contains(EmbeddedLlmText.CapabilityLegend, Output);
        Assert.Contains(" size: any · ⇅ sort (name) · ", Output);   // /server's list still opens on any
        Assert.Contains(" size: fits · ⇅ sort (name) · ", Output);

        _console.Input.PushText("e2b");         // typed: the filter's count the caption; the legend stays Embedded's rows (2026-12-06)
        Push(Keys.Enter);
        int mark = Output.Length;
        Assert.Same(servers[2], await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));
        Assert.Contains(MenuFilter.Caption("e2b", 1, 3), Output[mark..]);
        string last = Output[Output.LastIndexOf(MenuFilter.Caption("e2b", 1, 3), StringComparison.Ordinal)..];
        Assert.True(last.IndexOf(" size: any · ", StringComparison.Ordinal) < last.IndexOf(EmbeddedLlmText.CapabilityLegend, StringComparison.Ordinal));   // buttons, then the legend, still lead
        Assert.DoesNotContain("── Embedded", last);   // one section left: no heading
        pane.Dispose();
    }

    [Fact]
    public async Task Server_OnThePane_WithNoMark_ShowsTheCapabilityLegendAlone()
    {
        _console.Profile.Width = 240;
        var (menu, pane) = PaneMenu();
        menu.EmbeddedLlm = new FakeEmbeddedLlm { Gpu = TwelveGiB, Choice = new BackendChoice(LlamaBackend.Cpu, "no GPU") };
        var servers = new[] { Server(1234, "LM Studio", "lm"), new LlmServer(EmbeddedEndpoint.BaseUrl, EmbeddedEndpoint.ServerName, new ProbeResult(true, ["gemma-4-e2b"], "installed")) };

        Push(Keys.Char('s'), Keys.Enter);       // the CPU backend: no fits stop, 8GB
        Assert.Same(servers[0], await menu.PickServerAsync(servers, null, SettingsMenu.ServerTitle, CancellationToken.None));
        Assert.DoesNotContain("An estimate for this GPU", Output);
        Assert.DoesNotContain("No fit marks", Output);
        Assert.DoesNotContain(EmbeddedLlmText.FitMarksLegend, Output);
        Assert.Contains(EmbeddedLlmText.CapabilityLegend, Output);   // an embedded row is listed: its glyphs explained (2026-11-20)
        Assert.Contains(" size: 8GB · ", Output);
        pane.Dispose();
    }
}

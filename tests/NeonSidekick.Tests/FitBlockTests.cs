using NeonSidekick.EmbeddedLlm;
using NeonSidekick.HuggingFace;
using NeonSidekick.Llm;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// The fit panes' shared block (2026-12-09, Items #2, #6, #7, #10 and #15, the user's asks): the settings row's buttons, the legend of only what is
/// shown on one line ending with the GPU size, and <c>/hf</c>'s compare values (<see cref="HfFit.With"/>).
/// </summary>
public sealed class FitBlockTests
{
    [Fact]
    public void TheSettingsButtons_ShowTheValues_NeverLit_TheFirstStartsARow()
    {
        // KV and VRAM budget since 2026-12-10 (the user's asks: VRAM only off the fit panes, set in /settings).
        var data = new AppSettingsData { EmbeddedKvCache = "8-bit", EmbeddedVramOnly = true, EmbeddedVramBudget = 91 };
        var buttons = EmbeddedLlmText.SettingsButtons(data);

        Assert.Equal(["🎚️ KV: 8-bit", "🎯 VRAM budget: 91%"], buttons.Select(b => b.Title));
        Assert.Equal(new char?[] { 'k', 'b' }, buttons.Select(b => b.Key));
        Assert.All(buttons, b => Assert.False(b.On));
        Assert.True(buttons[0].RowStart);
        Assert.Equal(EmbeddedLlmText.SettingsButtonCount, buttons.Count);
        Assert.Equal(["🎚️ KV: 8-bit"], EmbeddedLlmText.SettingsButtons(data, budget: false).Select(b => b.Title));   // /server's (2026-12-29)
        Assert.Equal("🎯 VRAM budget: off", EmbeddedLlmText.VramBudgetButton(0));
        Assert.StartsWith("🎚️ KV: fit ", EmbeddedLlmText.KvButton("fit", 131072));
        Assert.All([EmbeddedLlmText.KvButtonGlyph, EmbeddedLlmText.VramBudgetButtonGlyph], g => Assert.Equal(2, TextCells.Width(g)));
        Assert.True(EmbeddedLlmText.SettingsButtons(data, (false, true))[1].On);   // /hf's compare value lit
        Assert.DoesNotContain(buttons, b => b.Title.Contains("🕳️", StringComparison.Ordinal));
    }

    [Fact]
    public void TheLegend_NamesOnlyWhatIsShown_InAFixedOrder_OneLine_BreakingOnceWhenTooWide()
    {
        Assert.Equal("✅ fits · 🚫 won't fit", EmbeddedLlmText.FitMarksLegendOf([FitMark.WontFit, FitMark.Fits, FitMark.Fits]));
        Assert.Null(EmbeddedLlmText.FitMarksLegendOf([]));
        var e2b = EmbeddedModelCatalog.Find("gemma-4-e2b")!;
        var uncensored = FixtureCatalog.Model("gemma-4-e2b-uncensored");
        Assert.Equal("⚡ drafter · 👁️ vision · 🛠️ tools", EmbeddedLlmText.CapabilityLegendOf([e2b]));
        Assert.EndsWith("⛓️‍💥 uncensored", EmbeddedLlmText.CapabilityLegendOf([uncensored]));
        Assert.Null(EmbeddedLlmText.CapabilityLegendOf([]));

        Assert.Equal(["✅ fits · ⚡ drafter · GPU 12.0 GiB"], EmbeddedLlmText.LegendLines("✅ fits", "⚡ drafter", "GPU 12.0 GiB", 120));
        Assert.Equal(["✅ fits", "⚡ drafter · GPU 12.0 GiB"], EmbeddedLlmText.LegendLines("✅ fits", "⚡ drafter", "GPU 12.0 GiB", 20));
        Assert.Equal(["GPU 12.0 GiB"], EmbeddedLlmText.LegendLines(null, null, "GPU 12.0 GiB", 120));   // no ` · ` before it
        Assert.Empty(EmbeddedLlmText.LegendLines(null, null, null, 120));
    }

    /// <summary>
    /// An embedded model's details line on <c>/server</c> (2026-12-29, the user's ask: the legend left the list): its size, <c>hf</c>, its context, its fit
    /// mark and its capabilities in the catalog legend's words, the GPU's size last when no heading says it; what it hasn't is left out.
    /// </summary>
    [Fact]
    public void TheServerFooter_SaysTheModelsMarksInWords()
    {
        static LlmServer Row(string id) => new(EmbeddedEndpoint.BaseUrl, EmbeddedEndpoint.ServerName, new ProbeResult(true, [id], "4.3 GB"));
        var e2b = Row("gemma-4-e2b");
        var full = NeonSidekick.App.SettingsMenu.ServerFooter(e2b, null, FitMark.Fits, "~168k");
        Assert.Equal("Embedded · gemma-4-e2b", full.Text);
        Assert.Equal("4.3 GB · context ~168k · ✅ fits · ⚡ drafter · 👁️ vision · 🛠️ tools", full.Last);
        Assert.Equal("4.3 GB · context ~256k 16-bit · ⚠️ small context only · ⚡ drafter · 👁️ vision · 🛠️ tools · GPU 12.0 GiB",
            NeonSidekick.App.SettingsMenu.ServerFooter(e2b, null, FitMark.SmallContext, "~256k 16-bit", "GPU 12.0 GiB").Last);
        Assert.Equal("4.3 GB · 🚫 won't fit · ⚡ drafter · 👁️ vision · 🛠️ tools", NeonSidekick.App.SettingsMenu.ServerFooter(e2b, null, FitMark.WontFit, HfReport.NoContext).Last);
        Assert.Equal("4.3 GB · ⚡ drafter · 👁️ vision · 🛠️ tools", NeonSidekick.App.SettingsMenu.ServerFooter(e2b).Last);   // no GPU read: no mark, no "1 model"
        Assert.Null(EmbeddedLlmText.ContextPart(null));
        Assert.Null(EmbeddedLlmText.ContextPart(HfReport.NoContext));
    }

    [Fact]
    public void HfsLegendRow_NamesTheRowsMarks_ThenTheGpu()
    {
        var fit = HfTestData.Fit(gpuGib: 32);
        Assert.Equal("✅ fits · " + HfText.GpuPart(fit.GpuBytes!.Value), HfReport.LegendRow(fit, new HashSet<FitMark> { FitMark.Fits }));
        Assert.Equal(HfText.GpuPart(fit.GpuBytes!.Value), HfReport.LegendRow(fit, new HashSet<FitMark>()));   // no mark on any row: the GPU alone
        Assert.Contains("won't fit", HfReport.LegendRow(fit));                                            // the tool's form, every mark
    }

    [Fact]
    public void HfFitWith_ComparesUnderOtherValues_LeavingTheSourceUntouched()
    {
        var effective = HfTestData.Effective();
        effective.EmbeddedKvCache = "16-bit";
        var fit = HfTestData.Fit(effective: effective);
        var four = fit.With("4-bit", null, budget: 85);

        Assert.Equal("4-bit", four.Effective.EmbeddedKvCache);
        Assert.Equal(85, four.Effective.EmbeddedVramBudget);
        Assert.Equal("16-bit", fit.Effective.EmbeddedKvCache);
        Assert.Equal(fit.GpuBytes, four.GpuBytes);
        Assert.Equal("Context (4-bit)", four.ContextHeading());   // no KV in the heading since 2026-12-09 (Item #10)
        Assert.Equal("Context (16-bit)", fit.ContextHeading());
    }
}

using NeonSidekick.EmbeddedLlm;
using NeonSidekick.HuggingFace;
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
        var data = new AppSettingsData { EmbeddedKvCache = "8-bit", EmbeddedVramOnly = true, EmbeddedVramBudget = 91 };
        var buttons = EmbeddedLlmText.SettingsButtons(data);

        Assert.Equal(["🎚️ KV: 8-bit", "🕳️ VRAM only: on", "🎯 VRAM budget: 91%"], buttons.Select(b => b.Title));
        Assert.Equal(new char?[] { 'k', 'v', 'b' }, buttons.Select(b => b.Key));
        Assert.All(buttons, b => Assert.False(b.On));
        Assert.True(buttons[0].RowStart);
        Assert.Equal(EmbeddedLlmText.SettingsButtonCount, buttons.Count);
        Assert.Equal("🎯 VRAM budget: off", EmbeddedLlmText.VramBudgetButton(0));
        Assert.Equal("🕳️ VRAM only: off", EmbeddedLlmText.VramOnlyButton(false));
        Assert.StartsWith("🎚️ KV: fit ", EmbeddedLlmText.KvButton("fit", 131072));
        Assert.All([EmbeddedLlmText.KvButtonGlyph, EmbeddedLlmText.VramOnlyButtonGlyph, EmbeddedLlmText.VramBudgetButtonGlyph], g => Assert.Equal(2, TextCells.Width(g)));
        Assert.True(EmbeddedLlmText.SettingsButtons(data, (false, true, false))[1].On);   // /hf's compare value lit
    }

    [Fact]
    public void TheLegend_NamesOnlyWhatIsShown_InAFixedOrder_OneLine_BreakingOnceWhenTooWide()
    {
        Assert.Equal("✅ fits · 🚫 won't fit", EmbeddedLlmText.FitMarksLegendOf([FitMark.WontFit, FitMark.Fits, FitMark.Fits]));
        Assert.Null(EmbeddedLlmText.FitMarksLegendOf([]));
        var e2b = EmbeddedModelCatalog.Find("gemma-4-e2b")!;
        var uncensored = EmbeddedModelCatalog.Find("gemma-4-e2b-uncensored")!;
        Assert.Equal("⚡ drafter · 👁️ vision · 🛠️ tools", EmbeddedLlmText.CapabilityLegendOf([e2b]));
        Assert.EndsWith("⛓️‍💥 uncensored", EmbeddedLlmText.CapabilityLegendOf([uncensored]));
        Assert.DoesNotContain("uncensored", EmbeddedLlmText.CapabilityLegendOf([uncensored], uncensored: false));
        Assert.Null(EmbeddedLlmText.CapabilityLegendOf([]));

        Assert.Equal(["✅ fits · ⚡ drafter · GPU 12.0 GiB"], EmbeddedLlmText.LegendLines("✅ fits", "⚡ drafter", "GPU 12.0 GiB", 120));
        Assert.Equal(["✅ fits", "⚡ drafter · GPU 12.0 GiB"], EmbeddedLlmText.LegendLines("✅ fits", "⚡ drafter", "GPU 12.0 GiB", 20));
        Assert.Equal(["GPU 12.0 GiB"], EmbeddedLlmText.LegendLines(null, null, "GPU 12.0 GiB", 120));   // no ` · ` before it
        Assert.Empty(EmbeddedLlmText.LegendLines(null, null, null, 120));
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
        var four = fit.With("4-bit", null, vramOnly: false, budget: 85);

        Assert.Equal("4-bit", four.Effective.EmbeddedKvCache);
        Assert.False(four.Effective.EmbeddedVramOnly);
        Assert.Equal(85, four.Effective.EmbeddedVramBudget);
        Assert.Equal("16-bit", fit.Effective.EmbeddedKvCache);
        Assert.Equal(fit.GpuBytes, four.GpuBytes);
        Assert.Equal("Context (4-bit)", four.ContextHeading());   // no KV in the heading since 2026-12-09 (Item #10)
        Assert.Equal("Context (16-bit)", fit.ContextHeading());
    }
}

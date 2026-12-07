using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Settings;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// Whether an embedded model fits, before the download (2026-11-16, plan lucid-roaming-lantern #43): each mark at its edges, the budget off
/// and on, vision and the drafter counted only when on, no mark on the CPU backend, with no read, a read of 0 or a layer count with
/// <i>Embedded VRAM only</i> off; <c>all</c> marks 🚫 (✗ until 2026-11-20) where <c>auto</c> marks 🐢; the legends; a 🚫 row's marks in the
/// columns a ✅ row's are. Since 2026-12-02 the allowances are the backend's working buffer plus a KV part scaled by <i>Embedded KV cache</i>, the
/// edges written from the constants, and under <c>fit</c> the best precision's mark; the estimate's note is gone.
/// </summary>
public class EmbeddedFitTests
{
    private const long GiB = 1L << 30;
    private const long MiB = 1L << 20;
    private const long Gpu = 24 * GiB;

    private static readonly EmbeddedSampling Sampling = new(1.0, 0.95, 64);

    private static EmbeddedModel Model(long weights, long mmproj = 1_000_000_000, long drafter = 0) =>
        new("m", "M", "Q4", "r/r", "c", new EmbeddedFile("m.gguf", weights, "0"), new EmbeddedFile("mmproj.gguf", mmproj, "0"), Sampling,
            drafter > 0 ? new EmbeddedFile("mtp.gguf", drafter, "0") : null);

    // The plain case: no budget, no projector, no drafter, every layer held on the GPU, a full cache (the default fit would take 4-bit's factor).
    private static AppSettingsData Plain(bool vramOnly = true, string layers = EmbeddedGpuLayers.Auto, string kv = EmbeddedKvCache.Sixteen) => new()
    {
        EmbeddedVramBudget = EmbeddedVramBudget.Off,
        EmbeddedVision = false,
        EmbeddedDrafter = false,
        EmbeddedVramOnly = vramOnly,
        EmbeddedGpuLayers = layers,
        EmbeddedKvCache = kv,
    };

    private static FitMark? Mark(long weights, AppSettingsData effective, long? gpu = Gpu, LlamaBackend backend = LlamaBackend.Cuda) =>
        EmbeddedFit.Mark(Model(weights), effective, gpu, backend);

    [Theory]
    [InlineData(LlamaBackend.Cuda)]
    [InlineData(LlamaBackend.Vulkan)]
    public void EachMark_AtItsEdges_WithTheBudgetOff(LlamaBackend backend)
    {
        // Usable: 24 GiB less llama.cpp's 1 GiB; the edges from the constants, so a change to one moves the test with it.
        long usable = 23 * GiB;
        Assert.Equal(usable, EmbeddedFit.Usable(Gpu, Plain()));
        long fits = usable - EmbeddedFit.WorkingBytes(backend, KvPrecision.Sixteen);
        long small = usable - EmbeddedFit.SmallBytes(backend, KvPrecision.Sixteen);
        Assert.Equal(FitMark.Fits, Mark(fits, Plain(), backend: backend));
        Assert.Equal(FitMark.SmallContext, Mark(fits + 1, Plain(), backend: backend));
        Assert.Equal(FitMark.SmallContext, Mark(small, Plain(), backend: backend));
        Assert.Equal(FitMark.WontFit, Mark(small + 1, Plain(), backend: backend));
        Assert.Equal(FitMark.PartlyCpu, Mark(small + 1, Plain(vramOnly: false), backend: backend));
    }

    /// <summary>
    /// The allowances (2026-12-02): CUDA's working buffer at <c>-ub 2048</c> is 1 GiB, the others' 0.25 GiB, so off CUDA a full cache's sums are
    /// the 3 GiB and 0.75 GiB the marks used before; the KV part scales by 1, 8.5 / 16 and 4.5 / 16 (EmbeddedKvCache.Factor).
    /// </summary>
    [Fact]
    public void TheAllowances_AreTheBuffer_PlusTheKvPartTimesThePrecision()
    {
        Assert.Equal(1 * GiB, EmbeddedFit.ComputeBytes(LlamaBackend.Cuda));
        Assert.Equal(256 * MiB, EmbeddedFit.ComputeBytes(LlamaBackend.Vulkan));
        Assert.Equal(256 * MiB, EmbeddedFit.ComputeBytes(LlamaBackend.Metal));
        Assert.Equal(3 * GiB, EmbeddedFit.WorkingBytes(LlamaBackend.Vulkan, KvPrecision.Sixteen));
        Assert.Equal(768 * MiB, EmbeddedFit.SmallBytes(LlamaBackend.Vulkan, KvPrecision.Sixteen));
        Assert.Equal(GiB + 2816 * MiB, EmbeddedFit.WorkingBytes(LlamaBackend.Cuda, KvPrecision.Sixteen));
        Assert.Equal(GiB + (long)Math.Ceiling(2816 * MiB * EmbeddedKvCache.Factor(KvPrecision.Eight)), EmbeddedFit.WorkingBytes(LlamaBackend.Cuda, KvPrecision.Eight));
        Assert.Equal(GiB + (long)Math.Ceiling(2816 * MiB * EmbeddedKvCache.Factor(KvPrecision.Four)), EmbeddedFit.WorkingBytes(LlamaBackend.Cuda, KvPrecision.Four));
        Assert.Equal(GiB + (long)Math.Ceiling(512 * MiB * EmbeddedKvCache.Factor(KvPrecision.Four)), EmbeddedFit.SmallBytes(LlamaBackend.Cuda, KvPrecision.Four));
    }

    /// <summary>The marks follow <i>Embedded KV cache</i>: a model a full cache marks ⚠️ is ✅ at 8-bit, and under <c>fit</c> the best precision's.</summary>
    [Fact]
    public void TheMarks_FollowTheKvCache_FitTakingTheBest()
    {
        long usable = 23 * GiB;
        long between = usable - EmbeddedFit.WorkingBytes(LlamaBackend.Cuda, KvPrecision.Eight);   // fits at 8-bit, not full
        Assert.Equal(FitMark.SmallContext, Mark(between, Plain(kv: EmbeddedKvCache.Sixteen)));
        Assert.Equal(FitMark.Fits, Mark(between, Plain(kv: EmbeddedKvCache.Eight)));
        Assert.Equal(FitMark.Fits, Mark(between, Plain(kv: EmbeddedKvCache.Four)));
        Assert.Equal(FitMark.Fits, Mark(between, Plain(kv: EmbeddedKvCache.Fit)));
        long fourOnly = usable - EmbeddedFit.WorkingBytes(LlamaBackend.Cuda, KvPrecision.Four);
        Assert.Equal(FitMark.SmallContext, Mark(fourOnly, Plain(kv: EmbeddedKvCache.Eight)));
        Assert.Equal(FitMark.Fits, Mark(fourOnly, Plain(kv: EmbeddedKvCache.Fit)));
        Assert.Equal(FitMark.Fits, Mark(fourOnly, Plain(kv: "bogus")));   // a bad value launches as fit
        Assert.Equal([KvPrecision.Sixteen, KvPrecision.Eight, KvPrecision.Four], EmbeddedFit.Precisions(new AppSettingsData()));   // fit by default
    }

    [Fact]
    public void TheBudget_LeavesTheLaunchsFitTarget()
    {
        var budget = Plain();
        budget.EmbeddedVramBudget = 89;
        long usable = (24576 - EmbeddedVramBudget.FitTargetMiB(Gpu, 89)) * MiB;   // 2703 MiB held back
        Assert.Equal(usable, EmbeddedFit.Usable(Gpu, budget));
        long working = EmbeddedFit.WorkingBytes(LlamaBackend.Cuda, KvPrecision.Sixteen);
        Assert.Equal(FitMark.Fits, Mark(usable - working, budget));
        Assert.Equal(FitMark.SmallContext, Mark(usable - working + 1, budget));

        budget.EmbeddedVramBudget = 7;   // a bad value is off, as the launch reads it
        Assert.Equal(23 * GiB, EmbeddedFit.Usable(Gpu, budget));
    }

    [Fact]
    public void VisionAndTheDrafter_CountOnlyWhenOn()
    {
        var model = Model(10 * GiB, mmproj: 1 * GiB, drafter: 2 * GiB);
        Assert.Equal(10 * GiB, EmbeddedFit.WeightBytes(model, Plain()));

        var vision = Plain();
        vision.EmbeddedVision = true;
        Assert.Equal(Files.ImageCodecs.Available ? 11 * GiB : 10 * GiB, EmbeddedFit.WeightBytes(model, vision));

        var drafter = Plain();
        drafter.EmbeddedDrafter = true;
        Assert.Equal(12 * GiB, EmbeddedFit.WeightBytes(model, drafter));
        Assert.Equal(10 * GiB, EmbeddedFit.WeightBytes(Model(10 * GiB, mmproj: 1 * GiB), drafter));   // no drafter to count

        // The drafter tips a model over: 18 GiB of weights and a working context fit 23, 20 with the drafter and its context (2026-12-02) only a small one.
        Assert.Equal(FitMark.Fits, EmbeddedFit.Mark(Model(18 * GiB, drafter: 2 * GiB), Plain(), Gpu, LlamaBackend.Cuda));
        Assert.Equal(FitMark.SmallContext, EmbeddedFit.Mark(Model(18 * GiB, drafter: 2 * GiB), drafter, Gpu, LlamaBackend.Cuda));
        Assert.Equal((long)LlamaArguments.DraftContextMiB << 20, EmbeddedFit.DraftContextBytes(Model(18 * GiB, drafter: 2 * GiB), drafter));
        Assert.Equal(0, EmbeddedFit.DraftContextBytes(Model(18 * GiB, drafter: 2 * GiB), Plain()));   // drafting off
    }

    [Fact]
    public void NoMark_OnTheCpu_WithNoRead_OrALayerCount_WithVramOnlyOff()
    {
        Assert.Null(Mark(1 * GiB, Plain(), backend: LlamaBackend.Cpu));
        Assert.Null(Mark(1 * GiB, Plain(), gpu: null));
        Assert.Null(Mark(1 * GiB, Plain(), gpu: 0));
        Assert.Null(Mark(1 * GiB, Plain(vramOnly: false, layers: "20")));
        Assert.Equal(FitNone.Cpu, EmbeddedFit.WhyNone(Plain(vramOnly: false), Gpu, LlamaBackend.Cpu));
        Assert.Equal(FitNone.VramOnlyOnCpu, EmbeddedFit.WhyNone(Plain(vramOnly: true), Gpu, LlamaBackend.Cpu));   // nothing launches: no "runs every model"
        Assert.Contains(EmbeddedLlmText.VramOnlyOnCpu, EmbeddedLlmText.FitNoneCaption(FitNone.VramOnlyOnCpu), StringComparison.Ordinal);
        Assert.Equal(FitNone.NoRead, EmbeddedFit.WhyNone(Plain(), -1, LlamaBackend.Vulkan));
        Assert.Equal(FitNone.LayerCount, EmbeddedFit.WhyNone(Plain(vramOnly: false, layers: "20"), Gpu, LlamaBackend.Cuda));


        // VRAM only passes all whatever the count, so the count takes no mark away; a bad value launches as auto.
        Assert.Equal(FitMark.WontFit, Mark(30 * GiB, Plain(vramOnly: true, layers: "20")));
        Assert.Equal(FitMark.PartlyCpu, Mark(30 * GiB, Plain(vramOnly: false, layers: "lots")));
        Assert.Null(EmbeddedFit.WhyNone(Plain(), Gpu, LlamaBackend.Metal));
    }

    [Fact]
    public void VramOnly_MarksWontFit_WhereAutoMarksPartlyOnTheCpu()
    {
        Assert.Equal(FitMark.WontFit, Mark(30 * GiB, Plain(vramOnly: true, layers: EmbeddedGpuLayers.Auto)));   // GPU layers' all until 2026-12-04
        Assert.Equal(FitMark.PartlyCpu, Mark(30 * GiB, Plain(vramOnly: false, layers: EmbeddedGpuLayers.Auto)));
    }

    [Fact]
    public void Room_IsUsableLessTheLoadTheProjectorsComputeAndTheWorkingBuffer_NullWithoutMarks()
    {
        // 2026-12-06 (/server's context cell): HfFit.Room's rule over a catalog model, the load as Mark reads it.
        var model = Model(8 * GiB);
        var plain = Plain();
        Assert.Equal(EmbeddedFit.Usable(Gpu, plain) - 8 * GiB - EmbeddedFit.ComputeBytes(LlamaBackend.Cuda), EmbeddedFit.Room(model, plain, Gpu, LlamaBackend.Cuda));
        Assert.Null(EmbeddedFit.Room(model, plain, null, LlamaBackend.Cuda));
        var vision = Plain();
        vision.EmbeddedVision = true;
        long? counted = EmbeddedFit.Room(model, vision, Gpu, LlamaBackend.Cuda);
        Assert.Equal(EmbeddedFit.Usable(Gpu, vision) - EmbeddedFit.WeightBytes(model, vision) - KvFitPicker.ProjectorComputeBytes - EmbeddedFit.ComputeBytes(LlamaBackend.Cuda), counted);
        Assert.Equal(NeonSidekick.Files.ImageCodecs.Available, EmbeddedFit.CountsProjector(vision));
        Assert.False(EmbeddedFit.CountsDrafter(plain));
    }

    [Fact]
    public void TheLegends()
    {
        // The legend in the user's two lines (2026-11-20, the user's ask; one sentence until then); the estimate's note under them went 2026-12-02.
        Assert.Equal("✅ fits · ⚠️ small context only · 🚫 won't fit · 🐢 partly on the CPU", EmbeddedLlmText.FitMarksLegend);
        Assert.Equal("⚡ drafter · 👁️ vision · 🛠️ tools · ⛓️‍💥 uncensored", EmbeddedLlmText.CapabilityLegend);
        // /server's (2026-12-06, the user's asks): no 🐢 while none can show, no ⛓️‍💥 (its lit button says it).
        Assert.Equal("✅ fits · ⚠️ small context only · 🚫 won't fit", EmbeddedLlmText.FitMarksLegendFor(partlyCpu: false));
        Assert.Equal(EmbeddedLlmText.FitMarksLegend, EmbeddedLlmText.FitMarksLegendFor(partlyCpu: true));
        Assert.Equal("⚡ drafter · 👁️ vision · 🛠️ tools", EmbeddedLlmText.CapabilityLegendFor(uncensored: false));
        Assert.False(EmbeddedFit.CanBePartlyCpu(Plain(vramOnly: true, layers: EmbeddedGpuLayers.Auto)));
        Assert.True(EmbeddedFit.CanBePartlyCpu(Plain(vramOnly: false, layers: EmbeddedGpuLayers.Auto)));

        Assert.All(Enum.GetValues<FitNone>(), why => Assert.StartsWith("No fit marks: ", EmbeddedLlmText.FitNoneCaption(why)));
        Assert.All(Enum.GetValues<FitMark>(), mark => Assert.Equal(2, TextCells.Width(EmbeddedLlmText.FitGlyph(mark))));   // every mark two cells since 🚫
    }

    [Fact]
    public void AWontFitRow_AndAFitsRow_KeepTheirMarksInOneColumn()
    {
        var model = Model(1 * GiB);
        string fits = EmbeddedLlmText.CapabilityColumns(model, "installed · 1 GB", 20, FitMark.Fits);
        string wont = EmbeddedLlmText.CapabilityColumns(model, "installed · 1 GB", 20, FitMark.WontFit);
        Assert.Equal(At(fits), At(wont));
        Assert.StartsWith(new string(' ', 4 + 2) + "✅", fits, StringComparison.Ordinal);
        Assert.Equal(EmbeddedLlmText.CapabilityColumns(model, "installed · 1 GB", 20), EmbeddedLlmText.CapabilityColumns(model, "installed · 1 GB", 20, null));

        static int At(string row) => TextCells.Width(row[..row.IndexOf(EmbeddedLlmText.VisionGlyph, StringComparison.Ordinal)]);
    }


    /// <summary>
    /// The bytes overload (2026-12-05, <c>/hf</c>'s fit marks): the model overload is it over <see cref="EmbeddedFit.LoadBytes"/>, so a Hugging Face
    /// quant is counted as a catalog model is, the projector under Embedded vision and the drafter plus its context under Embedded drafter.
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void TheBytesOverload_AgreesWithTheModelOverload(bool vision, bool drafter)
    {
        var effective = Plain();
        effective.EmbeddedVision = vision;
        effective.EmbeddedDrafter = drafter;
        foreach (long weights in new[] { 4 * GiB, 18 * GiB, 22 * GiB, 30 * GiB })
        {
            var model = Model(weights, mmproj: 900 * MiB, drafter: 600 * MiB);
            long load = EmbeddedFit.LoadBytes(model.Model.Bytes, model.Mmproj.Bytes, model.Drafter!.Bytes, effective);
            Assert.Equal(EmbeddedFit.Mark(model, effective, Gpu, LlamaBackend.Cuda), EmbeddedFit.Mark(load, effective, Gpu, LlamaBackend.Cuda));
        }
    }

    [Fact]
    public void LoadBytes_NoDrafter_AddsNoDraftContext()
    {
        var effective = Plain();
        effective.EmbeddedDrafter = true;
        Assert.Equal(5 * GiB, EmbeddedFit.LoadBytes(5 * GiB, 1 * GiB, null, effective));
        Assert.Equal(5 * GiB + 100 * MiB + ((long)LlamaArguments.DraftContextMiB << 20), EmbeddedFit.LoadBytes(5 * GiB, 1 * GiB, 100 * MiB, effective));
    }

    /// <summary><c>fits</c>' parameter ceiling (2026-12-05): the usable room less the working allowance, at IQ2_XXS's bits; none without marks.</summary>
    [Fact]
    public void TheFitsCeiling_IsLenient_AndNoneWithoutMarks()
    {
        var effective = Plain();
        var fit = new HuggingFace.HfFit(effective, Gpu, LlamaBackend.Cuda, service: true);
        long room = EmbeddedFit.Usable(Gpu, effective) - EmbeddedFit.SmallBytes(LlamaBackend.Cuda, KvPrecision.Four);
        Assert.Equal((long)Math.Ceiling(room * 8 / HuggingFace.HfQuants.BitsPerWeight["IQ2_XXS"]), fit.FitsCeiling);
        Assert.Null(new HuggingFace.HfFit(effective, null, LlamaBackend.Cpu, service: true).FitsCeiling);
        Assert.Null(new HuggingFace.HfFit(effective, Gpu, LlamaBackend.Cuda, service: false).FitsCeiling);
    }
}

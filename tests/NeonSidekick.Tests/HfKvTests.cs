using NeonSidekick.EmbeddedLlm;
using NeonSidekick.HuggingFace;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// The KV cache's bytes a token from a GGUF head, against hand sums (2026-12-05, the Hugging Face plan): standard, hybrid (qwen35's measured
/// 32 KiB at f16; the MTP head's 11 KV layers), SWA with per-layer heads and <c>_swa</c> lengths, MLA, and shapes left unknown; then the
/// context a room holds and the start's pick mirrored.
/// </summary>
public sealed class HfKvTests
{
    [Fact]
    public void Standard_IsTwoTimesLayersHeadsAndHeadDim()
    {
        var header = new HfTestData.Gguf()
            .Str("general.architecture", "llama")
            .U32("llama.block_count", 32)
            .U32("llama.embedding_length", 4096)
            .U32("llama.attention.head_count", 32)
            .U32("llama.attention.head_count_kv", 8)
            .Header();
        // 32 layers × 8 heads × (128 + 128) × 2 bytes.
        Assert.Equal(new HfKvShape(131_072, 0), HfKv.Of(header));
    }

    [Fact]
    public void Hybrid_Qwen35_IsThe32KiBMeasured()
    {
        // 32 layers, every 4th full attention: 8 × 4 heads × 512 × 2.
        Assert.Equal(new HfKvShape(32 * 1024, 0), HfKv.Of(HfTestData.Qwen35().Header()));
    }

    [Fact]
    public void Hybrid_TheMtpLayers_HoldNoKv_InTheMainContext()
    {
        // 41 blocks with 1 MTP: 40 main → 10 full attention = 10 × 2 heads × 512 × 2. The MTP layer's cache is the draft context's alone
        // (2026-12-11, plan Item #6: llama.cpp b13146 logs "10 layers" for Qwen4's 11; 11 counted until then, the layer twice).
        Assert.Equal(new HfKvShape(10 * 2048, 0), HfKv.Of(HfTestData.Qwen35MoeMtp().Header()));
    }

    /// <summary>
    /// Qwen4's shape (2026-12-11, plan Item #6), from its header's keys (neon-neon-20261211-095047.log): 10 attention layers of 2 KV heads × (256 + 256) × 2 B,
    /// plus the indexer's raw and pooled key, 128 × 2 × 2 B = 512 B a layer: 25,600 B a token at f16, as the log's 6,235 + 1,558.75 MiB at 319,232 cells;
    /// the indexer's scores add 8 KiB a token at any precision. The MTP layer (blk.40) holds none.
    /// </summary>
    [Fact]
    public void Qwen4_CountsTenLayers_AndTheIndexersCache()
    {
        var header = Qwen4Header();
        var shape = HfKv.Of(header)!;
        Assert.Equal(new HfKvShape(25_600, 0, 8192), shape);
        Assert.Contains("qwen4exp", HfKv.IntervalHybrids);
        Assert.Equal(25_600 + 8192, shape.PerToken(1.0));
        Assert.Equal((25_600 * 0.53125) + 8192, shape.PerToken(0.53125));   // q8_0's share scales the cache, never the compute

        // The log's cache at 319,232 cells: 6,235 MiB of KV and 1,558.75 MiB of indexer keys.
        Assert.Equal((6235.0 + 1558.75) * 1_048_576, 25_600.0 * 319_232);

        // Room for 11,433 MiB (the plan's sum at 97 % on 32,187 MiB) holds about 354k at f16.
        long? context = HfKv.Context(shape, 11_433L << 20, KvPrecision.Sixteen, 1_048_576);
        Assert.InRange(context!.Value, 350_000, 360_000);
        Assert.True(context <= 381_440);   // under what the load measured
    }

    /// <summary>
    /// Qwen3.8 27B's shape (2026-12-11, plan Item #6, neon-neon-20261210-225144.log: <c>qwen35</c>, 65 blocks, nextn 1, 246,528 cells, 16 layers,
    /// 8,185.50 MiB at q8_0): 16 layers holding KV, 2,176 B a layer a token at q8_0, so 4,096 at f16; 17 were counted until then.
    /// </summary>
    [Fact]
    public void Qwen38_CountsSixteenLayers_AsTheLogsCache()
    {
        var header = new HfTestData.Gguf()
            .Str("general.architecture", "qwen35")
            .U32("qwen35.block_count", 65)
            .U32("qwen35.nextn_predict_layers", 1)
            .U32("qwen35.full_attention_interval", 4)
            .U32("qwen35.attention.head_count", 24)
            .U32("qwen35.attention.head_count_kv", 4)
            .U32("qwen35.attention.key_length", 256)
            .U32("qwen35.attention.value_length", 256)
            .Header();
        var shape = HfKv.Of(header)!;
        Assert.Equal(16 * 4 * 512 * 2, shape.FullBytesPerToken);   // 16 layers
        Assert.Equal(8_185.50 * 1_048_576, 16 * 2_176.0 * 246_528);   // the log's q8_0 cache: 2,176 B a layer a token
        Assert.Equal(2_176.0, 4 * 512 * 2 * EmbeddedKvCache.Factor(KvPrecision.Eight));
    }

    /// <summary>Qwen4 35B A3B's header keys that shape its cache, as the user's UD-Q2_K_XL file has them.</summary>
    internal static GgufHeader Qwen4Header() => new HfTestData.Gguf()
        .Str("general.architecture", "qwen4exp")
        .U32("qwen4exp.block_count", 41)
        .U32("qwen4exp.context_length", 1_048_576)
        .U32("qwen4exp.embedding_length", 2048)
        .U32("qwen4exp.attention.head_count", 16)
        .U32("qwen4exp.attention.head_count_kv", 2)
        .U32("qwen4exp.attention.key_length", 256)
        .U32("qwen4exp.attention.value_length", 256)
        .U32("qwen4exp.nextn_predict_layers", 1)
        .U32("qwen4exp.full_attention_interval", 4)
        .Bools("qwen4exp.attention.recurrent_layers", [.. Enumerable.Range(0, 41).Select(i => i < 40 && (i + 1) % 4 != 0)])
        .U32("qwen4exp.attention.indexer.head_count", 4)
        .U32("qwen4exp.attention.indexer.key_length", 128)
        .U32("qwen4exp.attention.indexer.top_k", 2048)
        .U32s("qwen4exp.attention.compress_ratios", [.. Enumerable.Range(0, 41).Select(i => (uint)((i + 1) % 4 == 0 || i == 40 ? 4 : 0))])
        .Header();

    [Fact]
    public void Hybrid_RecurrentLayers_OverrideTheInterval()
    {
        var header = new HfTestData.Gguf()
            .Str("general.architecture", "qwen35")
            .U32("qwen35.block_count", 4)
            .U32("qwen35.attention.head_count_kv", 1)
            .U32("qwen35.attention.key_length", 64)
            .U32("qwen35.attention.value_length", 64)
            .Bools("qwen35.attention.recurrent_layers", true, false, false, true)
            .Header();
        Assert.Equal(new HfKvShape(2 * 1 * 128 * 2, 0), HfKv.Of(header));
    }

    [Fact]
    public void Swa_PerLayerHeads_SwaLengths_AndTheWindow()
    {
        var shape = HfKv.Of(HfTestData.Gemma4().Header());
        // Five sliding layers of 8 heads × (256 + 256) × 2 at a 1024-token window; one full layer of 2 heads × (512 + 512) × 2.
        Assert.Equal(new HfKvShape(4096, 5L * 8192 * 1024), shape);
    }

    [Fact]
    public void Swa_FromTheTableDefault_WhenTheHeaderHasNoPattern()
    {
        var header = new HfTestData.Gguf()
            .Str("general.architecture", "gemma3")
            .U32("gemma3.block_count", 12)
            .U32("gemma3.attention.head_count_kv", 1)
            .U32("gemma3.attention.key_length", 128)
            .U32("gemma3.attention.value_length", 128)
            .U32("gemma3.attention.sliding_window", 512)
            .Header();
        // Five of every six layers slide: 2 full, 10 sliding.
        Assert.Equal(new HfKvShape(2 * 512, 10L * 512 * 512), HfKv.Of(header));
    }

    [Fact]
    public void Swa_AnUnknownArchitecture_WithAWindowAndNoPattern_IsNull()
    {
        var header = new HfTestData.Gguf()
            .Str("general.architecture", "newarch")
            .U32("newarch.block_count", 4)
            .U32("newarch.attention.head_count_kv", 1)
            .U32("newarch.attention.key_length", 128)
            .U32("newarch.attention.value_length", 128)
            .U32("newarch.attention.sliding_window", 512)
            .Header();
        Assert.Null(HfKv.Of(header));
    }

    [Fact]
    public void Mla_OnlyWithTheMlaKey_HoldsKAlone()
    {
        var mla = new HfTestData.Gguf()
            .Str("general.architecture", "deepseek2")
            .U32("deepseek2.block_count", 2)
            .U32("deepseek2.attention.head_count_kv", 1)
            .U32("deepseek2.attention.key_length", 576)
            .U32("deepseek2.attention.value_length", 512)
            .U32("deepseek2.attention.kv_lora_rank", 512)
            .U32("deepseek2.attention.key_length_mla", 192)
            .Header();
        Assert.Equal(new HfKvShape(2 * 576 * 2, 0), HfKv.Of(mla));

        // An older conversion: kv_lora_rank alone runs as plain multi-head attention.
        var old = new HfTestData.Gguf()
            .Str("general.architecture", "deepseek2")
            .U32("deepseek2.block_count", 2)
            .U32("deepseek2.attention.head_count_kv", 16)
            .U32("deepseek2.attention.key_length", 192)
            .U32("deepseek2.attention.value_length", 128)
            .U32("deepseek2.attention.kv_lora_rank", 512)
            .Header();
        Assert.Equal(new HfKvShape(2 * 16 * 320 * 2, 0), HfKv.Of(old));
    }

    [Fact]
    public void AnUnknownHybrid_IsNull()
    {
        var header = new HfTestData.Gguf()
            .Str("general.architecture", "mamba2")
            .U32("mamba2.block_count", 8)
            .U32("mamba2.ssm.conv_kernel", 4)
            .U32("mamba2.attention.head_count_kv", 1)
            .U32("mamba2.attention.key_length", 64)
            .U32("mamba2.attention.value_length", 64)
            .Header();
        Assert.Null(HfKv.Of(header));
    }

    /// <summary>A hostile header (2026-12-07, review #53): a negative window, a window past any real one, a huge head count or length: no shape.</summary>
    [Fact]
    public void Of_AHostileHeader_GivesNoShape_NeverANegativeSize()
    {
        static HfTestData.Gguf Swa() => new HfTestData.Gguf()
            .Str("general.architecture", "gemma4")
            .U32("gemma4.block_count", 2)
            .U32("gemma4.context_length", 131072)
            .U32("gemma4.attention.head_count", 8)
            .U32("gemma4.attention.head_count_kv", 8)
            .U32("gemma4.attention.key_length", 256)
            .U32("gemma4.attention.value_length", 256)
            .Bools("gemma4.attention.sliding_window_pattern", true, false);

        Assert.NotNull(HfKv.Of(Swa().U32("gemma4.attention.sliding_window", 1024).Header()));
        Assert.Null(HfKv.Of(Swa().I32("gemma4.attention.sliding_window", -4096).Header()));
        Assert.Null(HfKv.Of(Swa().U64("gemma4.attention.sliding_window", long.MaxValue / 2).Header()));

        var huge = HfTestData.Qwen35().Header();
        Assert.NotNull(HfKv.Of(huge));
        Assert.Null(HfKv.Of(new HfTestData.Gguf()
            .Str("general.architecture", "qwen35")
            .U32("qwen35.block_count", 32)
            .U32("qwen35.context_length", 262144)
            .U32("qwen35.attention.head_count", 16)
            .U32("qwen35.attention.head_count_kv", 4)
            .U32("qwen35.attention.key_length", 1u << 20)
            .U32("qwen35.attention.value_length", 256)
            .U32("qwen35.full_attention_interval", 4).Header()));
        Assert.Null(HfKv.Of(new HfTestData.Gguf()
            .Str("general.architecture", "qwen35")
            .U32("qwen35.block_count", 32)
            .U32("qwen35.context_length", 262144)
            .U32("qwen35.attention.head_count", 16)
            .I32("qwen35.attention.head_count_kv", -4)
            .U32("qwen35.attention.key_length", 256)
            .U32("qwen35.attention.value_length", 256)
            .U32("qwen35.full_attention_interval", 4).Header()));
    }

    /// <summary>A model window under 1k is taken whole when it fits, else none (2026-12-07, review #70).</summary>
    [Fact]
    public void Context_AWindowUnder1k_IsTakenWhole_OrNone()
    {
        var shape = new HfKvShape(4096, 0);
        Assert.Equal(512, HfKv.Context(shape, 256L << 20, KvPrecision.Sixteen, 512));
        Assert.Null(HfKv.Context(shape, 4096L * 100, KvPrecision.Sixteen, 512));
    }

    [Fact]
    public void Context_IsTheRoomOverTheTokenCost_CappedAndInWholeK()
    {
        var shape = new HfKvShape(4096, 0);
        Assert.Equal(65_536, HfKv.Context(shape, 256L << 20, KvPrecision.Sixteen, 262_144));
        Assert.Equal(122_880, HfKv.Context(shape, 256L << 20, KvPrecision.Eight, 262_144));
        Assert.Equal(32_768, HfKv.Context(shape, 256L << 20, KvPrecision.Sixteen, 32_768));
        Assert.Null(HfKv.Context(shape, 1000, KvPrecision.Sixteen, 262_144));
        // A window's sliding cost comes off first.
        Assert.Equal(61_440, HfKv.Context(new HfKvShape(4096, 16L << 20), 256L << 20, KvPrecision.Sixteen, null));
    }

    [Fact]
    public void Context_UnderTheFitFloor_IsNone_ButASmallWindowKeepsItsOwn()
    {
        // 2026-12-06: llama.cpp's fit never starts under 4,096 tokens, so 2k of room is none (it read ~2k ctx).
        var shape = new HfKvShape(4096, 0);
        Assert.Equal(4096, HfKv.MinContext);
        Assert.Null(HfKv.Context(shape, 2048L * 4096, KvPrecision.Sixteen, 262_144));
        Assert.Null(HfKv.Context(shape, 4095L * 4096, KvPrecision.Sixteen, 262_144));
        Assert.Equal(4096, HfKv.Context(shape, 4096L * 4096, KvPrecision.Sixteen, 262_144));
        // A model whose own window is under the floor keeps its window.
        Assert.Equal(2048, HfKv.Context(shape, 256L << 20, KvPrecision.Sixteen, 2048));
    }

    [Fact]
    public void ForMark_WontFit_IsNone_PartlyCpu_IsBlank_ElseThePick()
    {
        var pick = new HfContextPick(KvPrecision.Eight, 65_536);
        Assert.Equal(pick with { Context = null }, HfKv.ForMark(FitMark.WontFit, () => pick));
        Assert.Null(HfKv.ForMark(FitMark.WontFit, () => null));
        Assert.Null(HfKv.ForMark(FitMark.PartlyCpu, () => pick));
        Assert.Equal(pick, HfKv.ForMark(FitMark.Fits, () => pick));
        Assert.Equal(pick, HfKv.ForMark(FitMark.SmallContext, () => pick));
        Assert.Equal(pick, HfKv.ForMark(null, () => pick));
    }

    /// <summary>
    /// A mark the real KV shape contradicts (2026-12-07, review #23): a ✅/⚠️ mark beside a shape that holds no context under the floor becomes
    /// 🐢 where the CPU may take layers, else 🚫; a pick with a context, no pick (no shape read) and the other marks stay as they are.
    /// </summary>
    [Fact]
    public void Reconcile_AFitThatHoldsNoContext_IsPartlyCpuOrWontFit_ElseTheMarkStands()
    {
        var none = new HfContextPick(KvPrecision.Four, null);
        var some = new HfContextPick(KvPrecision.Eight, 65_536);
        Assert.Equal(FitMark.WontFit, HfKv.Reconcile(FitMark.Fits, none, canPartlyCpu: false));
        Assert.Equal(FitMark.WontFit, HfKv.Reconcile(FitMark.SmallContext, none, canPartlyCpu: false));
        Assert.Equal(FitMark.PartlyCpu, HfKv.Reconcile(FitMark.Fits, none, canPartlyCpu: true));
        Assert.Equal(FitMark.Fits, HfKv.Reconcile(FitMark.Fits, some, canPartlyCpu: false));
        Assert.Equal(FitMark.SmallContext, HfKv.Reconcile(FitMark.SmallContext, null, canPartlyCpu: false));
        Assert.Equal(FitMark.PartlyCpu, HfKv.Reconcile(FitMark.PartlyCpu, none, canPartlyCpu: true));
        Assert.Equal(FitMark.WontFit, HfKv.Reconcile(FitMark.WontFit, none, canPartlyCpu: false));
        Assert.Null(HfKv.Reconcile(null, none, canPartlyCpu: false));
    }

    [Fact]
    public void RowFor_AFittingQuant_WhoseShapeHoldsNoContext_ReadsWontFitAndADash_OrPartlyCpuAndNothing()
    {
        var heavy = HfKv.FromHeader(HfTestData.HeavyKv().Header()).Shape!;
        var fit = HfTestData.Fit();
        var repo = HfTestData.Repo("a/b-GGUF", files: [new HfFile("b-Q2_K.gguf", 2_000_000_000)]);
        var quant = fit.Quants(repo).Single();
        Assert.Equal(FitMark.Fits, quant.Mark);   // the fixed allowance alone says it fits

        var (mark, pick) = fit.RowFor(repo, quant, heavy, 262_144);
        Assert.Equal(FitMark.WontFit, mark);
        Assert.NotNull(pick);
        Assert.Null(pick.Context);
        Assert.Equal("—", HfReport.ContextWords(pick, fit));
        Assert.Equal((quant.Mark, (HfContextPick?)null), fit.RowFor(repo, quant, null, 262_144));   // no header read yet: its own mark

        var cpu = HfTestData.Fit(effective: HfTestData.Effective(d => d.EmbeddedVramOnly = false));
        var slow = cpu.Quants(repo).Single();
        Assert.Equal((FitMark.PartlyCpu, (HfContextPick?)null), cpu.RowFor(repo, slow, heavy, 262_144));

        var light = new HfKvShape(4096, 0);
        Assert.Equal(FitMark.Fits, fit.RowFor(repo, quant, light, 262_144).Mark);
    }

    [Fact]
    public void ContextFor_AWontFitQuant_ReadsADash_APartlyCpuOne_Nothing_AFittingOne_ItsPick()
    {
        // 2026-12-06, the user's report: a 🚫 quant with ~0.1 GiB left read "~1k ctx". 100 MiB left is room for a context, under the mark's allowance (128 MiB at 4-bit).
        var shape = new HfKvShape(4096, 0);
        var fit = HfTestData.Fit();
        long bytes = fit.Usable!.Value - EmbeddedFit.ComputeBytes(LlamaBackend.Cuda) - (100L << 20);
        var repo = HfTestData.Repo("a/b-GGUF", files: [new HfFile("b-Q8_0.gguf", bytes), new HfFile("b-Q2_K.gguf", bytes / 3)]);
        var big = fit.Quants(repo).Single(q => q.Quant.Label == "Q8_0");
        Assert.Equal(FitMark.WontFit, big.Mark);
        Assert.NotNull(fit.Context(repo, big.Bytes, shape, 262_144)?.Context);   // the room alone would promise one
        var none = fit.ContextFor(repo, big, shape, 262_144);
        Assert.NotNull(none);
        Assert.Null(none.Context);
        Assert.Equal("—", HfReport.ContextWords(none, fit));

        var small = fit.Quants(repo).Single(q => q.Quant.Label == "Q2_K");
        Assert.Equal(FitMark.Fits, small.Mark);
        Assert.Equal(fit.Context(repo, small.Bytes, shape, 262_144), fit.ContextFor(repo, small, shape, 262_144));

        var cpu = HfTestData.Fit(effective: HfTestData.Effective(d => d.EmbeddedVramOnly = false));
        var slow = cpu.Quants(repo).Single(q => q.Quant.Label == "Q8_0");
        Assert.Equal(FitMark.PartlyCpu, slow.Mark);
        Assert.Null(cpu.ContextFor(repo, slow, shape, 262_144));
    }

    [Fact]
    public void Pick_UnderFit_WalksToThePrecisionThatReachesTheTarget()
    {
        var shape = new HfKvShape(4096, 0);
        // 16-bit 64k and 8-bit 120k fall short of 131,072 × 0.95; 4-bit's 227k reaches it.
        Assert.Equal(new HfContextPick(KvPrecision.Four, 232_448), HfKv.Pick(shape, 256L << 20, 262_144, HfTestData.Effective()));
        // The window reached: 4-bit gives no more than 8-bit, so the walk stops there.
        Assert.Equal(new HfContextPick(KvPrecision.Sixteen, 32_768), HfKv.Pick(shape, 256L << 20, 32_768, HfTestData.Effective()));
    }

    [Fact]
    public void Pick_AFixedPrecision_AndASetSize()
    {
        var shape = new HfKvShape(4096, 0);
        Assert.Equal(new HfContextPick(KvPrecision.Eight, 122_880),
            HfKv.Pick(shape, 256L << 20, 262_144, HfTestData.Effective(d => d.EmbeddedKvCache = EmbeddedKvCache.Eight)));
        Assert.Equal(new HfContextPick(KvPrecision.Sixteen, 32_768),
            HfKv.Pick(shape, 256L << 20, 262_144, HfTestData.Effective(d => d.EmbeddedContextSize = 32_768)));
        Assert.Equal(new HfContextPick(KvPrecision.Four, 200_000),
            HfKv.Pick(shape, 256L << 20, 262_144, HfTestData.Effective(d => d.EmbeddedContextSize = 200_000)));
        Assert.Equal(new HfContextPick(KvPrecision.Sixteen, null),
            HfKv.Pick(shape, 256L << 20, 262_144, HfTestData.Effective(d => d.EmbeddedContextSize = 250_000)));
    }

    /// <summary>
    /// A set size is held against the raw capacity (2026-12-08, review fix #133): not the 1k-rounded, floored context, so a size that fits reads
    /// as set. One past the model's window is held to it, as the launch does (2026-12-30; as set until then).
    /// </summary>
    [Fact]
    public void Pick_ASetSize_IsHeldByTheRawCapacity_AndToTheModelsWindow()
    {
        var shape = new HfKvShape(4096, 0);
        long room = 65_500L * 4096;   // 65,500 tokens at 16-bit: Context reads 64,512 (whole k)
        Assert.Equal(64_512, HfKv.Context(shape, room, KvPrecision.Sixteen, 262_144));
        Assert.Equal(new HfContextPick(KvPrecision.Sixteen, 65_000),
            HfKv.Pick(shape, room, 262_144, HfTestData.Effective(d => d.EmbeddedContextSize = 65_000)));
        // Past the model's 32k window: the window, with no window known the size as set.
        Assert.Equal(new HfContextPick(KvPrecision.Sixteen, 32_768),
            HfKv.Pick(shape, room, 32_768, HfTestData.Effective(d => d.EmbeddedContextSize = 40_000)));
        Assert.Equal(new HfContextPick(KvPrecision.Sixteen, 40_000),
            HfKv.Pick(shape, room, null, HfTestData.Effective(d => d.EmbeddedContextSize = 40_000)));
        // One too long for the room fits once held to the window.
        Assert.Equal(new HfContextPick(KvPrecision.Sixteen, 32_768),
            HfKv.Pick(shape, room, 32_768, HfTestData.Effective(d => { d.EmbeddedContextSize = 1_048_576; d.EmbeddedKvCache = EmbeddedKvCache.Sixteen; })));
        // A fixed precision takes the same test.
        Assert.Equal(new HfContextPick(KvPrecision.Sixteen, 65_000),
            HfKv.Pick(shape, room, 262_144, HfTestData.Effective(d => { d.EmbeddedContextSize = 65_000; d.EmbeddedKvCache = EmbeddedKvCache.Sixteen; })));
        Assert.True(HfKv.Holds(shape, room, KvPrecision.Sixteen, 65_500));
        Assert.False(HfKv.Holds(shape, room, KvPrecision.Sixteen, 65_501));
        Assert.False(HfKv.Holds(new HfKvShape(4096, room), room, KvPrecision.Sixteen, 1));   // the sliding layers take it all
        Assert.True(HfKv.Holds(new HfKvShape(0, 1024), room, KvPrecision.Sixteen, 1_000_000));   // every layer slides: no cost a token
    }

    /// <summary>A 1M-window model takes a set size past 262,144 (2026-12-30, the maximum until then).</summary>
    [Fact]
    public void Pick_ASetSizePast256k_OnAOneMillionWindow()
    {
        var (shape, window) = HfKv.FromHeader(Qwen4Header());
        Assert.Equal(1_048_576, window);
        Assert.Equal(new HfContextPick(KvPrecision.Sixteen, 300_000),
            HfKv.Pick(shape!, 11_433L << 20, window, HfTestData.Effective(d => d.EmbeddedContextSize = 300_000)));
    }

    /// <summary>A full-attention interval of 2^32 cast to int read 0 and divided by zero (2026-12-08, review fix #18): clamped to the layers now.</summary>
    [Fact]
    public void Hybrid_AnIntervalPastTheLayers_NeverDividesByZero()
    {
        var header = new HfTestData.Gguf()
            .Str("general.architecture", "qwen35")
            .U32("qwen35.block_count", 32)
            .U32("qwen35.attention.head_count_kv", 4)
            .U32("qwen35.attention.key_length", 256)
            .U32("qwen35.attention.value_length", 256)
            .U64("qwen35.full_attention_interval", 1UL << 32)
            .Header();
        // Clamped to 32: the last layer alone is full attention, 4 heads × 512 × 2.
        Assert.Equal(new HfKvShape(4096, 0), HfKv.Of(header));
    }

    /// <summary>An empty head_count array with no key length gives no shape, not a throw from Max (2026-12-08, review fix #54).</summary>
    [Fact]
    public void AnEmptyHeadCountArray_GivesNoShape_NeverThrows()
    {
        var header = new HfTestData.Gguf()
            .Str("general.architecture", "llama")
            .U32("llama.block_count", 4)
            .U32("llama.embedding_length", 4096)
            .U32s("llama.attention.head_count")
            .U32("llama.attention.head_count_kv", 8)
            .Header();
        Assert.Null(HfKv.Of(header));
    }

    /// <summary>A window past int's range (a u64 that reads negative) is no window (2026-12-08, review fix #19).</summary>
    [Fact]
    public void FromHeader_AWindowOutOfRange_IsNone()
    {
        Assert.Equal(262_144, HfKv.FromHeader(HfTestData.Qwen35().Header()).Window);
        var wrapped = new HfTestData.Gguf()
            .Str("general.architecture", "llama")
            .U32("llama.block_count", 4)
            .U32("llama.embedding_length", 4096)
            .U32("llama.attention.head_count", 32)
            .U64("llama.context_length", ulong.MaxValue)
            .Header();
        Assert.Null(HfKv.FromHeader(wrapped).Window);
        var huge = new HfTestData.Gguf()
            .Str("general.architecture", "llama")
            .U32("llama.block_count", 4)
            .U32("llama.embedding_length", 4096)
            .U32("llama.attention.head_count", 32)
            .U64("llama.context_length", (ulong)int.MaxValue + 1)
            .Header();
        Assert.Null(HfKv.FromHeader(huge).Window);
    }

    /// <summary>The cell under a Context heading drops ctx (2026-12-08, P8 Item #8): the ~ and the precision word stay; hf_repo's line keeps it.</summary>
    [Fact]
    public void ContextWords_WithoutTheCtxWord_KeepsTheTildeAndThePrecision()
    {
        var pick = new HfContextPick(KvPrecision.Eight, 110L * 1024);
        var effective = HfTestData.Effective();
        Assert.Equal("~110k ctx 8-bit", HfReport.ContextWords(pick, effective));
        Assert.Equal("~110k 8-bit", HfReport.ContextWords(pick, effective, ctxWord: false));
        Assert.Equal("—", HfReport.ContextWords(pick with { Context = null }, effective, ctxWord: false));
        var fixedEight = HfTestData.Effective(d => d.EmbeddedKvCache = EmbeddedKvCache.Eight);
        Assert.Equal("~110k", HfReport.ContextWords(pick, fixedEight, ctxWord: false));
    }

    [Fact]
    public void Swa_APatternOfZero_MakesEveryLayerSlide()
    {
        // Review #10: llama.cpp's set_swa_pattern reads 0 as every layer sliding; it read as none.
        var header = new HfTestData.Gguf()
            .Str("general.architecture", "gemma3")
            .U32("gemma3.block_count", 12)
            .U32("gemma3.attention.head_count_kv", 1)
            .U32("gemma3.attention.key_length", 128)
            .U32("gemma3.attention.value_length", 128)
            .U32("gemma3.attention.sliding_window", 512)
            .U32("gemma3.attention.sliding_window_pattern", 0)
            .Header();
        Assert.Equal(new HfKvShape(0, 12L * 512 * 512), HfKv.Of(header));
    }
}

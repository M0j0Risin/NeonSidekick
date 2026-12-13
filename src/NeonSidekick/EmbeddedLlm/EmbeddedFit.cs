using NeonSidekick.Settings;

namespace NeonSidekick.EmbeddedLlm;

/// <summary>A catalog row's fit mark (2026-11-16, plan lucid-roaming-lantern #43): whether the model's files and some context fit the GPU.</summary>
public enum FitMark
{
    /// <summary>✅ The files and a working context fit.</summary>
    Fits,

    /// <summary>⚠️ The files fit with a small context only, about llama.cpp's 4096-token floor.</summary>
    SmallContext,

    /// <summary>🚫 (✗ until 2026-11-20) Every layer is held on the GPU (<c>Embedded VRAM only</c>; <c>Embedded GPU layers</c> <c>all</c> too until 2026-12-04) and the files don't fit.</summary>
    WontFit,

    /// <summary>🐢 The files don't fit, so llama.cpp's fit puts some layers on the CPU: it runs, slower.</summary>
    PartlyCpu,
}

/// <summary>Why a list gives no fit marks (2026-11-16, #43): the caption says it in their place.</summary>
public enum FitNone
{
    /// <summary>The CPU backend: there is no GPU to fit.</summary>
    Cpu,

    /// <summary>
    /// The CPU backend with <c>Embedded VRAM only</c> on (2026-11-16, the review's #87): no model launches at all, as the launch's own refusal
    /// says, so "the CPU runs every model" would be untrue.
    /// </summary>
    VramOnlyOnCpu,

    /// <summary>No GPU memory was read (or a read of 0, a driver that reports nothing).</summary>
    NoRead,

    /// <summary><c>Embedded GPU layers</c> a count with <c>Embedded VRAM only</c> off: the count, not a fit, places the layers.</summary>
    LayerCount,
}

/// <summary>
/// Whether an embedded model fits, before the download (2026-11-16, plan lucid-roaming-lantern #43, the user's pick of a fixed allowance
/// over a per-build KV figure from each GGUF's header): the files a start would load — the weights, the projector when <c>Embedded vision</c>
/// is on and pictures are readable here, the drafter with <c>Embedded drafter</c> on — against the GPU's usable memory: its total less
/// llama.cpp's own 1 GiB margin, or under <c>Embedded VRAM budget</c> the share the launch's <c>--fit-target</c> leaves
/// (<see cref="EmbeddedVramBudget.FitTargetMiB"/>, so the two agree to the MiB). The read is the GPU's total, not what is free, so the
/// marks are for the GPU with nothing else on it (the recommended choice: what is in use now would count the app's own loaded model against
/// its replacement, reads nothing while the perf bar is off, and moves with every browser tab). The settings are read through the launch's
/// own helpers, so a hand-edited bad value marks as the default it launches with. Pure.
///
/// <para>Since 2026-12-02 (the user's ask: the marks follow <i>Embedded KV cache</i>) a context's allowance is split: the working buffer
/// (<see cref="ComputeBytes"/>, per backend: CUDA's <c>-ub 2048</c> takes about four times the others') plus a KV part of f16 cache
/// (<see cref="WorkingKvBytes"/>, <see cref="SmallKvBytes"/>) times the precision's size (<see cref="EmbeddedKvCache.Factor"/>). Under
/// <c>fit</c> the mark is the best any precision gives, as the start's pick would find it. Off CUDA the f16 sums equal the 3 GiB and
/// 0.75 GiB allowances the marks used before.</para>
/// </summary>
public static class EmbeddedFit
{
    /// <summary>
    /// The working buffer at <c>-ub 2048</c> on CUDA: 1 GiB. Measured 2026-12-02 on Qwen3.8 27B Q5 (RTX 5090, b12262): the running server's
    /// CUDA0 compute buffer was 242 MiB at the default 512 and 969 MiB at 2048 (the server started at each, 102,656 tokens, all layers on the GPU;
    /// <c>llama-fit-params</c> had projected 557 and 2,228 MiB, the same four times). b13146 (2026-12-10) measured 969 MiB again, same start. Pinned.
    /// </summary>
    public const long CudaComputeBytes = 1L << 30;

    /// <summary>The working buffer at llama.cpp's default micro-batch (Vulkan, Metal): 0.25 GiB, the 242 MiB of that day's log. Pinned.</summary>
    public const long DefaultComputeBytes = 256L << 20;

    /// <summary>A working context's KV part, in f16 cache: 2.75 GiB (about 45k tokens of Qwen3.8 27B, at 64 KiB a token). Pinned.</summary>
    public const long WorkingKvBytes = 2816L << 20;

    /// <summary>A small context's KV part, in f16 cache: 0.5 GiB, about llama.cpp's 4096-token fit floor with room. Pinned.</summary>
    public const long SmallKvBytes = 512L << 20;

    /// <summary>The working buffer the launch's batch takes on <paramref name="backend"/> (<see cref="LlamaArguments.BigBatch"/>).</summary>
    public static long ComputeBytes(LlamaBackend backend) => LlamaArguments.BigBatch(backend) ? CudaComputeBytes : DefaultComputeBytes;

    /// <summary>A working context's allowance on <paramref name="backend"/> with a <paramref name="precision"/> cache. Pure.</summary>
    public static long WorkingBytes(LlamaBackend backend, KvPrecision precision) =>
        ComputeBytes(backend) + (long)Math.Ceiling(WorkingKvBytes * EmbeddedKvCache.Factor(precision));

    /// <summary>A small context's allowance on <paramref name="backend"/> with a <paramref name="precision"/> cache. Pure.</summary>
    public static long SmallBytes(LlamaBackend backend, KvPrecision precision) =>
        ComputeBytes(backend) + (long)Math.Ceiling(SmallKvBytes * EmbeddedKvCache.Factor(precision));

    /// <summary>The precisions a mark weighs under <paramref name="effective"/>: the fixed one, or every one under <c>fit</c>.</summary>
    public static IReadOnlyList<KvPrecision> Precisions(AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        return EmbeddedKvCache.Fixed(effective.EmbeddedKvCache) is { } one ? [one] : EmbeddedKvCache.FitOrder;
    }

    /// <summary>llama.cpp's own fit margin per device with the budget off: 1 GiB.</summary>
    public const long LlamaMarginBytes = 1L << 30;

    /// <summary>
    /// Why no mark can be given under <paramref name="effective"/>, else null: the CPU backend, no GPU read (null, 0 or less, as the
    /// budget treats it), or a layer count with <c>Embedded VRAM only</c> off (on, the launch passes <c>all</c> whatever the count).
    /// </summary>
    public static FitNone? WhyNone(AppSettingsData effective, long? gpuBytes, LlamaBackend backend)
    {
        ArgumentNullException.ThrowIfNull(effective);
        if (backend == LlamaBackend.Cpu)
        {
            return effective.EmbeddedVramOnly ? FitNone.VramOnlyOnCpu : FitNone.Cpu;
        }

        if (gpuBytes is not > 0)
        {
            return FitNone.NoRead;
        }

        return Layers(effective) is EmbeddedGpuLayers.Auto or EmbeddedGpuLayers.All ? null : FitNone.LayerCount;
    }

    /// <summary>
    /// <paramref name="model"/>'s mark under <paramref name="effective"/> on a GPU of <paramref name="gpuBytes"/>; null where <see cref="WhyNone"/> says.
    /// <paramref name="cpuBytes"/>: the weights' bytes llama.cpp keeps in system memory (<see cref="WeightBytes"/>). <paramref name="savedBudget"/>: the
    /// model's measured <c>fit</c> budget for its setup, the percent its start begins at (<see cref="Usable"/>).
    /// </summary>
    public static FitMark? Mark(EmbeddedModel model, AppSettingsData effective, long? gpuBytes, LlamaBackend backend, long? cpuBytes = null, int? savedBudget = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        return Mark(WeightBytes(model, effective, cpuBytes) + DraftContextBytes(model, effective), effective, gpuBytes, backend, savedBudget);
    }

    /// <summary>
    /// Under this many tokens a measured context marks ⚠️ (2026-12-11, plan Item #7): twice llama.cpp's 4,096-token fit floor, about what the marks'
    /// small allowance holds. Pinned.
    /// </summary>
    public const long SmallContextTokens = 8192;

    /// <summary>The mark of a model whose last load got <paramref name="context"/> tokens (2026-12-11, Item #7): it loaded, so ✅, or ⚠️ under <see cref="SmallContextTokens"/>.</summary>
    public static FitMark MeasuredMark(long context) => context < SmallContextTokens ? FitMark.SmallContext : FitMark.Fits;

    /// <summary>
    /// The mark for a start that loads <paramref name="loadBytes"/> (<see cref="LoadBytes"/>: files plus the draft context) under
    /// <paramref name="effective"/>; null where <see cref="WhyNone"/> says. The model overload's math, shared with <c>/hf</c>'s quants (2026-12-05).
    /// </summary>
    public static FitMark? Mark(long loadBytes, AppSettingsData effective, long? gpuBytes, LlamaBackend backend, int? savedBudget = null)
    {
        if (WhyNone(effective, gpuBytes, backend) is not null)
        {
            return null;
        }

        long usable = Usable(gpuBytes!.Value, effective, savedBudget);
        long weights = loadBytes;
        var precisions = Precisions(effective);
        if (precisions.Any(precision => weights + WorkingBytes(backend, precision) <= usable))
        {
            return FitMark.Fits;
        }

        if (precisions.Any(precision => weights + SmallBytes(backend, precision) <= usable))
        {
            return FitMark.SmallContext;
        }

        return CanBePartlyCpu(effective) ? FitMark.PartlyCpu : FitMark.WontFit;
    }

    /// <summary>
    /// The room left for the KV cache for a catalog <paramref name="model"/> (2026-12-06, <c>/server</c>'s context cell, the user's ask): usable −
    /// what it loads (<see cref="WeightBytes"/> + <see cref="DraftContextBytes"/>, the sum <see cref="Mark(EmbeddedModel, AppSettingsData, long?, LlamaBackend)"/>
    /// reads) − the projector's compute buffer when it is counted (<see cref="CountsProjector"/>) − the working buffer; null where no mark is given.
    /// <c>HfFit.Room</c>'s rule over a repo's files.
    /// </summary>
    public static long? Room(EmbeddedModel model, AppSettingsData effective, long? gpuBytes, LlamaBackend backend, long? cpuBytes = null, int? savedBudget = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (WhyNone(effective, gpuBytes, backend) is not null)
        {
            return null;
        }

        long projector = CountsProjector(effective) && model.Vision ? KvFitPicker.ProjectorComputeBytes : 0;
        return Usable(gpuBytes!.Value, effective, savedBudget) - (WeightBytes(model, effective, cpuBytes) + DraftContextBytes(model, effective)) - projector - ComputeBytes(backend);
    }

    /// <summary>
    /// Whether a model can be marked 🐢 under <paramref name="effective"/> (2026-12-06, one rule for <see cref="Mark(long, AppSettingsData, long?, LlamaBackend)"/>
    /// and <c>/server</c>'s legend, the user's ask): not when the layers are <c>all</c>, which only <c>Embedded VRAM only</c> sets; a model too big is 🚫 then.
    /// </summary>
    public static bool CanBePartlyCpu(AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        return Layers(effective) != EmbeddedGpuLayers.All;
    }

    /// <summary>
    /// What a start may fill of <paramref name="totalBytes"/>: less the budget's <c>--fit-target</c> when it is on, else less llama.cpp's 1 GiB.
    /// <c>fit</c> reads as <see cref="EmbeddedVramBudget.FitStart"/>, where a start begins (2026-12-11, plan Item #3), or as <paramref name="savedBudget"/>,
    /// the model's measured budget, where its start begins (2026-12-13, review #24: <c>/server</c>'s fallback mark read 95 under a saved 86).
    /// </summary>
    public static long Usable(long totalBytes, AppSettingsData effective, int? savedBudget = null)
    {
        ArgumentNullException.ThrowIfNull(effective);
        int budget = EmbeddedVramBudget.StartPercent(effective.EmbeddedVramBudget, savedBudget);
        long margin = budget == EmbeddedVramBudget.Off ? LlamaMarginBytes : (long)EmbeddedVramBudget.FitTargetMiB(totalBytes, budget) << 20;
        return totalBytes - margin;
    }

    /// <summary>
    /// The files a start loads (the parts <see cref="EmbeddedModelCatalog.TotalBytes"/> sums): the weights; the projector with
    /// <c>Embedded vision</c> on where pictures are readable (<see cref="Files.ImageCodecs.Available"/>, as the launch decides); the drafter
    /// with <c>Embedded drafter</c> on. Since 2026-12-11 (plan Item #6) the weights less what llama.cpp keeps in system memory: its input embeddings
    /// (<paramref name="cpuBytes"/>, read from the file on disk; null → the catalog's <see cref="EmbeddedModel.CatalogCpuBytes"/>, else none, today's
    /// cautious rule). Qwen4's 11 GB of them turned a 370k context into 39k. Disk and download sizes stay the file's.
    /// </summary>
    public static long WeightBytes(EmbeddedModel model, AppSettingsData effective, long? cpuBytes = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        long weights = model.Model.Bytes - Math.Clamp(cpuBytes ?? model.CatalogCpuBytes ?? 0, 0, model.Model.Bytes);
        return FileBytes(weights, model.Mmproj?.Bytes ?? 0, model.HasMtp ? model.Drafter?.Bytes ?? 0 : null, effective);
    }

    /// <summary>
    /// What a start loads, files and draft context, for weights of <paramref name="model"/> bytes, a projector of <paramref name="mmproj"/>
    /// (0 for none) and a drafter of <paramref name="drafter"/> (null for a model that doesn't draft; 0 for heads built into the weights),
    /// counted as <see cref="WeightBytes"/> + <see cref="DraftContextBytes"/> count a catalog model (2026-12-05, shared with <c>/hf</c>). <paramref name="model"/>
    /// is the GPU's share, the bytes already less what stays in system memory (2026-12-11); <paramref name="draft"/> the drafter's kind, whose draft
    /// context it adds (<see cref="LlamaArguments.DraftContextMiB(DraftKind)"/>).
    /// </summary>
    public static long LoadBytes(long model, long mmproj, long? drafter, AppSettingsData effective, DraftKind draft = DraftKind.Mtp) =>
        FileBytes(model, mmproj, drafter, effective) + (CountsDrafter(effective) && drafter is not null ? (long)LlamaArguments.DraftContextMiB(draft) << 20 : 0);

    /// <summary>
    /// Whether a start loads the projector, so a fit counts it (2026-12-06, one home for the rule: the fit, <c>/hf</c>'s room and its
    /// <c>counted</c> note read it): <c>Embedded vision</c> on and the picture codecs there.
    /// </summary>
    public static bool CountsProjector(AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        return effective.EmbeddedVision && Files.ImageCodecs.Available;
    }

    /// <summary>Whether a start loads a drafting model's drafter and its draft context (2026-12-06, beside <see cref="CountsProjector"/>): <c>Embedded drafter</c> on.</summary>
    public static bool CountsDrafter(AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        return effective.EmbeddedDrafter;
    }

    /// <summary>The files alone: <see cref="WeightBytes"/>'s rule over plain sizes.</summary>
    private static long FileBytes(long model, long mmproj, long? drafter, AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        long bytes = model;
        if (CountsProjector(effective))
        {
            bytes += mmproj;
        }

        if (CountsDrafter(effective) && drafter is { } draft)
        {
            bytes += draft;
        }

        return bytes;
    }

    /// <summary>
    /// The draft context a start adds with <c>Embedded drafter</c> on for a model that drafts (2026-12-02): <see cref="LlamaArguments.DraftContextMiB(DraftKind)"/>
    /// by its kind (2026-12-11: DFlash's 2,048, MTP's 1,344), as the launch's margin counts it, its file being in <see cref="WeightBytes"/>.
    /// </summary>
    public static long DraftContextBytes(EmbeddedModel model, AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(effective);
        return CountsDrafter(effective) && model.HasMtp ? (long)LlamaArguments.DraftContextMiB(model.Draft) << 20 : 0;
    }

    /// <summary>The layers the launch passes: <c>all</c> under <c>Embedded VRAM only</c>, else the setting's effective value.</summary>
    private static string Layers(AppSettingsData effective) =>
        effective.EmbeddedVramOnly ? EmbeddedGpuLayers.All : EmbeddedGpuLayers.Effective(effective.EmbeddedGpuLayers);
}

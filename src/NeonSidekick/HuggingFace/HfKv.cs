using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Settings;

namespace NeonSidekick.HuggingFace;

/// <summary>
/// A model's KV cache cost, from its GGUF header (<see cref="GgufHeader"/>): <paramref name="FullBytesPerToken"/> for the layers that keep every
/// token, and <paramref name="SlidingBytes"/> for the sliding-window layers at their window (a constant once the context passes it). f16 bytes.
/// <paramref name="ComputeBytesPerToken"/> (2026-12-11, plan Item #6): what the compute buffer grows by per token of context, at any precision: an
/// indexer architecture's scores, <c>-ub</c> × 4 B (Qwen4's grew about 7 KiB a token, 2,451 MiB at 319k … 3,475 MiB at 465k); 0 for the rest.
/// </summary>
public sealed record HfKvShape(long FullBytesPerToken, long SlidingBytes, long ComputeBytesPerToken = 0)
{
    /// <summary>What a token of context costs at <paramref name="factor"/> (the precision's share of f16): the cache's part scaled, the compute's not.</summary>
    public double PerToken(double factor) => (FullBytesPerToken * factor) + ComputeBytesPerToken;
}

/// <summary>What a start would get for one quant: the KV precision and the context (null when even the smallest doesn't fit, or a set size doesn't hold).</summary>
public sealed record HfContextPick(KvPrecision Precision, long? Context);

/// <summary>
/// The KV cache math behind the Files tab's context column (2026-12-05), mirroring llama.cpp's own layer rules (checked in its source: the
/// hybrid layer rule in <c>src/models/qwen35moe.cpp</c>, <c>set_swa_pattern</c>, <c>is_mla()</c> in <c>llama-kv-cache.cpp</c>). Only shapes it
/// knows are counted; anything else gives null, never a guess. Flash attention is assumed (the launch passes no <c>-fa</c>, so llama.cpp's
/// <c>auto</c> applies). Pure.
/// </summary>
public static class HfKv
{
    /// <summary>llama.cpp's interval for a hybrid model whose header leaves it out.</summary>
    public const int DefaultFullAttentionInterval = 4;

    /// <summary>Hybrid architectures whose every <c>interval</c>-th layer holds KV, the rest being recurrent.</summary>
    public static readonly IReadOnlySet<string> IntervalHybrids = new HashSet<string>(StringComparer.Ordinal) { "qwen3next", "qwen35", "qwen35moe", "qwen4exp" };

    /// <summary>
    /// The indexer's scores per token of context (2026-12-11, plan Item #6): <c>-ub</c> × 4 B at CUDA's micro-batch of 2048, 8 KiB, the upper bound of the
    /// 7 KiB a token measured on Qwen4 (<c>neon-neon-20261211-095047.log</c>); the smaller micro-batch elsewhere is counted the same, cautious. Pinned.
    /// </summary>
    public const long IndexerComputeBytesPerToken = (long)LlamaArguments.CudaBatch * 4;

    /// <summary>
    /// llama.cpp's SWA patterns where a GGUF leaves the key out (every n-th layer is full, the rest slide). An architecture with
    /// <c>sliding_window</c> set but in neither this table nor the header gives null.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, int> SwaDefaults = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["gemma2"] = 2, ["gemma3"] = 6, ["cohere2"] = 4, ["gpt-oss"] = 2,
    };

    /// <summary>The bytes per token at f16, or null for a shape this can't count.</summary>
    public static long? FullBytesPerToken(GgufHeader header) => Of(header)?.FullBytesPerToken;

    /// <summary>The sliding layers' bytes at their window at f16 (0 with none), or null for a shape this can't count.</summary>
    public static long? SlidingBytes(GgufHeader header) => Of(header)?.SlidingBytes;

    /// <summary>
    /// The cache's shape and the model's window from one header (2026-12-06, one reading for <c>hf_repo</c>'s and <c>/server</c>'s): <see cref="Of"/>
    /// and its <c>context_length</c>; both null for a header with no architecture. The window is kept only in 1..<see cref="int.MaxValue"/>
    /// (2026-12-08, review fix #19): a u64 past <see cref="long.MaxValue"/> reads negative, and <see cref="Context"/> handed it back as the
    /// context of a model whose every layer slides.
    /// </summary>
    public static (HfKvShape? Shape, long? Window) FromHeader(GgufHeader header)
    {
        ArgumentNullException.ThrowIfNull(header);
        return (Of(header), header.ArchNumber("context_length") is { } window and > 0 and <= int.MaxValue ? window : null);
    }

    /// <summary>The cache's shape for <paramref name="header"/>, or null.</summary>
    public static HfKvShape? Of(GgufHeader header)
    {
        ArgumentNullException.ThrowIfNull(header);
        if (header.Architecture is not { } arch || header.ArchNumber("block_count") is not { } blocks || blocks <= 0 || blocks > 4096)
        {
            return null;
        }

        int layers = (int)blocks;
        int nextn = (int)Math.Clamp(header.ArchNumber("nextn_predict_layers") ?? 0, 0, layers);
        int main = layers - nextn;

        // Which layers hold KV at all: a hybrid's attention layers, every layer otherwise; never an MTP (nextn) layer since 2026-12-11 (plan Item #6):
        // llama.cpp b13146 keeps its cache in the draft context alone (filter_attn's il < n_layer()), measured "10 layers" for Qwen4's 11 and
        // "16 layers" for Qwen3.8 27B's 17 (neon-neon-20261210-225144.log, 8,185.50 MiB at 246,528 cells, q8_0), so they were counted twice.
        var holds = new bool[layers];
        bool[]? recurrent = header.ArchFlags("attention.recurrent_layers");
        long? interval = header.ArchNumber("full_attention_interval");
        if (recurrent is not null || interval is not null || IntervalHybrids.Contains(arch))
        {
            // Clamped to 1..layers before the cast (2026-12-08, review fix #18): a header's interval of 2^32 (or any multiple) cast to int read 0
            // and divided by zero below, throwing out of hf_repo, the Files tab and /server's rows. Past the layer count it means "none full" anyway.
            int every = (int)Math.Clamp(interval ?? DefaultFullAttentionInterval, 1, layers);
            for (int i = 0; i < layers; i++)
            {
                holds[i] = i < main && (recurrent is not null && i < recurrent.Length ? !recurrent[i] : (i + 1) % every == 0);
            }
        }
        else if (header.HasPrefix(arch + ".ssm."))
        {
            return null;   // another hybrid, whose layer rule this doesn't know
        }
        else
        {
            Array.Fill(holds, true);
            for (int i = main; i < layers; i++)
            {
                holds[i] = false;
            }
        }

        // Layers that reuse an earlier one's cache add none.
        long shared = Math.Clamp(header.ArchNumber("attention.shared_kv_layers") ?? 0, 0, main);
        for (long i = main - shared; i < main; i++)
        {
            holds[i] = false;
        }

        long[]? kvHeads = header.PerLayer("attention.head_count_kv", layers) ?? header.PerLayer("attention.head_count", layers);
        long[]? heads = header.PerLayer("attention.head_count", layers);
        long? embedding = header.ArchNumber("embedding_length");
        if (kvHeads is null || kvHeads.Length < layers || kvHeads.Any(h => h is < 0 or > MaxHeaderValue) || heads?.Any(h => h is < 0 or > MaxHeaderValue) == true)
        {
            return null;   // a hostile or broken header's counts (2026-12-07, review #53) give no shape, never a wrapped size
        }

        long? keyLength = header.ArchNumber("attention.key_length");
        long? valueLength = header.ArchNumber("attention.value_length");
        if (keyLength is null || valueLength is null)
        {
            // An empty head_count array gives no head count, not a throw from Max (2026-12-08, review fix #54).
            long maxHeads = heads is { Length: > 0 } ? heads.Max() : 0;
            if (embedding is not > 0 || maxHeads <= 0)
            {
                return null;
            }

            keyLength ??= embedding / maxHeads;
            valueLength ??= embedding / maxHeads;
        }

        if (!Length(keyLength.Value) || !Length(valueLength.Value))
        {
            return null;
        }

        // MLA only when the _mla key is there: the cache holds K alone (no V tensor).
        bool mla = header.Has(arch + ".attention.key_length_mla");

        // Sliding layers: the header's pattern (bools, or every n-th full), else the table's default.
        long window = header.ArchNumber("attention.sliding_window") ?? 0;
        if (window < 0)
        {
            return null;
        }

        bool[]? sliding = null;
        if (window > 0)
        {
            // A numeric pattern outside 0..layers would wrap in the (int) cast below (review #53).
            if (header.ArchFlags("attention.sliding_window_pattern") is null && header.ArchNumber("attention.sliding_window_pattern") is { } np && (np < 0 || np > layers))
            {
                return null;
            }

            sliding = header.ArchFlags("attention.sliding_window_pattern") is { } flags
                ? Enumerable.Range(0, layers).Select(i => i < flags.Length && flags[i]).ToArray()
                : (header.ArchNumber("attention.sliding_window_pattern") is { } n ? (int)n : SwaDefaults.TryGetValue(arch, out int d) ? d : (int?)null) is { } pattern
                    // llama.cpp's set_swa_pattern: a pattern of 0 makes every layer slide (2026-12-06, review #10: read as none).
                    ? Enumerable.Range(0, layers).Select(i => pattern == 0 || (pattern > 0 && i % pattern < pattern - 1)).ToArray()
                    : null;
            if (sliding is null)
            {
                return null;
            }
        }

        long keySwa = header.ArchNumber("attention.key_length_swa") ?? keyLength.Value;
        long valueSwa = header.ArchNumber("attention.value_length_swa") ?? valueLength.Value;
        if (!Length(keySwa) || !Length(valueSwa))
        {
            return null;
        }

        // The indexer's key cache (2026-12-11, plan Item #6): one key head of indexer.key_length per token on each layer holding KV, at the cache's
        // precision; qwen4exp keeps the raw and the pooled key side by side when it pools (compress_ratios set; src/models/qwen4exp.cpp's
        // indexer_kpool_row = 2, llama-memory-hybrid-idx.cpp's n_embd_head_k_full), so Qwen4's 128 × 2 × 2 B = 512 B a layer, as its log measured.
        long indexer = 0;
        if (header.ArchNumber("attention.indexer.key_length") is { } indexerKey)
        {
            if (!Length(indexerKey))
            {
                return null;
            }

            bool pooled = arch == "qwen4exp" && header.PerLayer("attention.compress_ratios", layers)?.Any(r => r > 1) == true;
            indexer = indexerKey * (pooled ? 2 : 1) * 2;   // f16
        }

        long full = 0;
        long slide = 0;
        try
        {
            checked
            {
                for (int i = 0; i < layers; i++)
                {
                    if (!holds[i])
                    {
                        continue;
                    }

                    bool slides = sliding is not null && sliding[i];
                    long k = slides ? keySwa : keyLength.Value;
                    long v = mla ? 0 : slides ? valueSwa : valueLength.Value;
                    long perToken = (kvHeads[i] * (k + v) * 2) + indexer;   // f16
                    if (slides)
                    {
                        slide += perToken * window;
                    }
                    else
                    {
                        full += perToken;
                    }
                }
            }
        }
        catch (OverflowException)
        {
            return null;   // a window past any real one (review #53): no shape, never a negative size
        }

        return full > 0 || slide > 0 ? new HfKvShape(full, slide, indexer > 0 ? IndexerComputeBytesPerToken : 0) : null;

        static bool Length(long value) => value is > 0 and <= MaxHeaderValue;
    }

    /// <summary>The most a head count or a key/value length may read before the header is taken as broken (2026-12-07, review #53): 65,536.</summary>
    private const long MaxHeaderValue = 1L << 16;

    /// <summary>
    /// The least context a row promises (2026-12-06, the user's ask: a 🚫 row read <c>~1k ctx</c>): llama.cpp's fit never starts under 4,096 tokens
    /// (<c>--fit-ctx</c>), so an estimate under it reads as none. A model whose own window is smaller keeps its window as the floor.
    /// </summary>
    public const long MinContext = 4096;

    /// <summary>
    /// The context <paramref name="roomBytes"/> holds at <paramref name="precision"/>: (room − sliding) ÷ per token, both at the precision's factor,
    /// capped at <paramref name="modelContext"/> and rounded down to a 1k step; null when it holds less than <see cref="MinContext"/> (or the
    /// model's own window, when that is smaller), so no row promises a context the server wouldn't start with (1k until 2026-12-06). A window
    /// under 1k is taken whole or not at all (2026-12-07, review #70: rounding read it as none).
    /// </summary>
    public static long? Context(HfKvShape shape, long roomBytes, KvPrecision precision, long? modelContext)
    {
        ArgumentNullException.ThrowIfNull(shape);
        double factor = EmbeddedKvCache.Factor(precision);
        double left = roomBytes - shape.SlidingBytes * factor;
        if (left <= 0 || shape.FullBytesPerToken <= 0)
        {
            return shape.FullBytesPerToken <= 0 && left > 0 ? modelContext : null;
        }

        double tokens = left / shape.PerToken(factor);
        if (modelContext is > 0 and < 1024)
        {
            return tokens >= modelContext ? modelContext : null;
        }

        long context = (long)Math.Min(tokens, modelContext is > 0 ? modelContext.Value : long.MaxValue / 2);
        context = context / 1024 * 1024;
        long floor = modelContext is > 0 ? Math.Min(MinContext, Math.Max(1024, modelContext.Value / 1024 * 1024)) : MinContext;
        return context >= floor ? context : null;
    }

    /// <summary>
    /// Whether <paramref name="roomBytes"/> holds a set <c>Embedded context size</c> of <paramref name="setContext"/> at <paramref name="precision"/>:
    /// the raw capacity (room − sliding) ÷ per token, both at the precision's factor, against the set size (2026-12-08, review fix #133). The set
    /// path compared the size to <see cref="Context"/>'s answer, rounded down to a 1k step and floored, so a set size that
    /// fits read <c>—</c> and turned the row's mark to 🐢 or 🚫. <see cref="Pick"/> holds a size past the model's window to it first, as the launch does.
    /// </summary>
    public static bool Holds(HfKvShape shape, long roomBytes, KvPrecision precision, long setContext)
    {
        ArgumentNullException.ThrowIfNull(shape);
        double factor = EmbeddedKvCache.Factor(precision);
        double left = roomBytes - shape.SlidingBytes * factor;
        if (left <= 0)
        {
            return false;
        }

        return shape.FullBytesPerToken <= 0 || left / shape.PerToken(factor) >= setContext;
    }

    /// <summary>
    /// The context a row shows, following its fit mark (2026-12-06, the user's ask: the mark and the column used two sums and could disagree):
    /// 🚫 <see cref="FitMark.WontFit"/> a pick with no context (<c>—</c>); 🐢 <see cref="FitMark.PartlyCpu"/> null (blank: llama.cpp moves layers
    /// to the CPU and keeps a context, so a GPU-room estimate means nothing there); ✅/⚠️ or no mark, <paramref name="pick"/>'s own. Shared by
    /// <c>/hf</c>'s Files tab, the <c>hf_repo</c> tool and <c>/server</c>'s embedded rows.
    /// </summary>
    public static HfContextPick? ForMark(FitMark? mark, Func<HfContextPick?> pick)
    {
        ArgumentNullException.ThrowIfNull(pick);
        return mark switch
        {
            FitMark.PartlyCpu => null,
            FitMark.WontFit => pick() is { } got ? got with { Context = null } : null,
            _ => pick(),
        };
    }

    /// <summary>
    /// A row's fit mark made to agree with its context (2026-12-07, review #23): <see cref="EmbeddedFit.Mark"/> allows a fixed small KV and no
    /// projector, while the column reads the real KV shape less the projector, so a row could read ⚠️ beside <c>—</c>. When the shape was read
    /// (<paramref name="pick"/> given) and holds under the floor (<see cref="HfContextPick.Context"/> null), a ✅ or ⚠️ becomes 🐢 when layers
    /// can move to the CPU (<paramref name="canPartlyCpu"/>), else 🚫; any other mark stays. Pure.
    /// </summary>
    public static FitMark? Reconcile(FitMark? mark, HfContextPick? pick, bool canPartlyCpu) =>
        pick is { Context: null } && mark is FitMark.Fits or FitMark.SmallContext
            ? canPartlyCpu ? FitMark.PartlyCpu : FitMark.WontFit
            : mark;

    /// <summary>
    /// The precision and context a start would take for one quant, mirroring the launch: a fixed <c>Embedded KV cache</c> takes that precision;
    /// a set <c>Embedded context size</c>, held to the model's window (<see cref="EmbeddedContextSize.Within"/>, 2026-12-30), the first precision
    /// in <see cref="EmbeddedKvCache.FitOrder"/> that holds it (16-bit and none when none does); <c>fit</c> walks the order keeping the best, and stops at the first that <see cref="KvFitPicker.Reaches"/> the fit target or
    /// gives no more context (the model's window reached). <see cref="KvFitPicker"/>'s rule, on estimates instead of a probe.
    /// </summary>
    public static HfContextPick Pick(HfKvShape shape, long roomBytes, long? modelContext, AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        int set = EmbeddedContextSize.Within(EmbeddedContextSize.Effective(effective.EmbeddedContextSize), modelContext);
        if (EmbeddedKvCache.Fixed(effective.EmbeddedKvCache) is { } fixedPrecision)
        {
            return new HfContextPick(fixedPrecision, set > 0
                ? Holds(shape, roomBytes, fixedPrecision, set) ? set : null
                : Context(shape, roomBytes, fixedPrecision, modelContext));
        }

        if (set > 0)
        {
            foreach (var precision in EmbeddedKvCache.FitOrder)
            {
                if (Holds(shape, roomBytes, precision, set))
                {
                    return new HfContextPick(precision, set);
                }
            }

            return new HfContextPick(KvPrecision.Sixteen, null);
        }

        int target = EmbeddedFitContext.Effective(effective.EmbeddedFitContext);
        HfContextPick? best = null;
        foreach (var precision in EmbeddedKvCache.FitOrder)
        {
            long? got = Context(shape, roomBytes, precision, modelContext);
            if (got is null)
            {
                continue;
            }

            if (best?.Context is { } before && got <= before)
            {
                break;   // no more from a lower precision: the model's window is reached
            }

            best = new HfContextPick(precision, got);
            if (KvFitPicker.Reaches((int)Math.Min(int.MaxValue, got.Value), target))
            {
                break;
            }
        }

        return best ?? new HfContextPick(KvPrecision.Sixteen, null);
    }
}

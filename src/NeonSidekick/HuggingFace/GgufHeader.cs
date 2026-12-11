using NeonSidekick.Gguf;

namespace NeonSidekick.HuggingFace;

/// <summary>
/// A GGUF file's metadata (2026-12-05, <c>/hf</c>'s context column), its keys read by <see cref="GgufReader"/>: every key since 2026-12-11 (plan Item #8,
/// the user's screenshot: HauhauCS's Qwen3.8 files put <c>embedding_length</c>, <c>head_count_kv</c> and <c>nextn_predict_layers</c> after the 10 MB
/// tokenizer arrays, where the read used to stop at the first <c>tokenizer.</c> key), <c>tokenizer.</c> values and string arrays skipped, never held.
/// v2 and v3 only. Numbers are kept as <see cref="long"/> or <see cref="double"/>, numeric and bool arrays as arrays. Pure.
/// </summary>
public sealed class GgufHeader
{
    private readonly IReadOnlyDictionary<string, object> _values;

    private GgufHeader(IReadOnlyDictionary<string, object> values, bool complete)
    {
        _values = values;
        Complete = complete;
    }

    /// <summary>
    /// Every key of the KV section was read (2026-12-11, plan Item #8): <see cref="Parse"/>'s always are; <see cref="ParsePartial"/>'s and
    /// <see cref="From"/>'s may not be, when the bytes ran out first.
    /// </summary>
    public bool Complete { get; }

    /// <summary>Every key read, for a test.</summary>
    public IReadOnlyDictionary<string, object> Values => _values;

    /// <summary><c>general.architecture</c>: <c>qwen35moe</c>, <c>gemma4</c>, <c>deepseek2</c>…</summary>
    public string? Architecture => String("general.architecture");

    /// <summary>A string value, or null.</summary>
    public string? String(string key) => _values.TryGetValue(key, out var value) && value is string text ? text : null;

    /// <summary>A whole number, or null (a float or array is not one).</summary>
    public long? Number(string key) => _values.TryGetValue(key, out var value) && value is long n ? n : null;

    /// <summary>A whole number under <c>&lt;arch&gt;.</c>.</summary>
    public long? ArchNumber(string suffix) => Architecture is { } arch ? Number(arch + "." + suffix) : null;

    /// <summary>A per-layer value under <c>&lt;arch&gt;.</c>: an array as is, a number for every layer, null when absent.</summary>
    public long[]? PerLayer(string suffix, int layers)
    {
        if (Architecture is not { } arch || !_values.TryGetValue(arch + "." + suffix, out var value))
        {
            return null;
        }

        return value switch
        {
            long n => Enumerable.Repeat(n, layers).ToArray(),
            long[] array => array,
            bool[] flags => flags.Select(f => f ? 1L : 0L).ToArray(),
            _ => null,
        };
    }

    /// <summary>A bool array under <c>&lt;arch&gt;.</c>, or null.</summary>
    public bool[]? ArchFlags(string suffix) =>
        Architecture is { } arch && _values.TryGetValue(arch + "." + suffix, out var value) && value is bool[] flags ? flags : null;

    /// <summary>Whether any key starts with <paramref name="prefix"/>.</summary>
    public bool HasPrefix(string prefix) => _values.Keys.Any(k => k.StartsWith(prefix, StringComparison.Ordinal));

    /// <summary>Whether <paramref name="key"/> was read at all.</summary>
    public bool Has(string key) => _values.ContainsKey(key);

    /// <summary>
    /// The bytes a first read asks for: 64 KB, which holds every model key of a file whose keys come first (1.6 KB in on <c>unsloth/Qwen3.5-9B-GGUF</c>,
    /// 2.2 KB on Gemma 4) for <see cref="ParsePartial"/>.
    /// </summary>
    public const int ReadBytes = 64 * 1024;

    /// <summary>
    /// The header in <paramref name="bytes"/> when they hold every key (2026-12-11: read past the tokenizer, no longer stopping at it); null when it
    /// isn't GGUF v2/v3 or the bytes run out before the last key, so a cut-short buffer is never taken for a whole header. Never throws.
    /// </summary>
    public static GgufHeader? Parse(ReadOnlySpan<byte> bytes) => ParsePartial(bytes) is { Complete: true } header ? header : null;

    /// <summary>
    /// The keys <paramref name="bytes"/> hold, whole or not (2026-12-11, plan Item #8): <see cref="Complete"/> says which. A file whose model keys come
    /// first still yields its shape from its first bytes. Null when it isn't GGUF v2/v3. Never throws.
    /// </summary>
    public static GgufHeader? ParsePartial(ReadOnlySpan<byte> bytes)
    {
        using var stream = new MemoryStream(bytes.ToArray(), writable: false);
        return GgufReader.Read(stream) is { } data ? From(data) : null;
    }

    /// <summary>The header of a <see cref="GgufReader"/> read (a file on disk, a streamed GET), complete when its keys were.</summary>
    public static GgufHeader From(GgufData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return new GgufHeader(data.Values, data.KeysComplete);
    }
}

using System.Buffers.Binary;
using System.Text;

namespace NeonSidekick.HuggingFace;

/// <summary>
/// A GGUF file's metadata, read from its first bytes (2026-12-05, <c>/hf</c>'s context column): a ranged read of 64 KB holds every key the
/// KV math needs, which sit before the first <c>tokenizer.</c> key (1.6 KB in on <c>unsloth/Qwen3.5-9B-GGUF</c>, 2.2 KB on Gemma 4). v2 and v3
/// only. Numbers are kept as <see cref="long"/> or <see cref="double"/>, numeric and bool arrays as arrays; string arrays are skipped. Pure.
/// </summary>
public sealed class GgufHeader
{
    private readonly Dictionary<string, object> _values;

    private GgufHeader(Dictionary<string, object> values) => _values = values;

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

    /// <summary>The bytes this reader asks for: 64 KB.</summary>
    public const int ReadBytes = 64 * 1024;

    /// <summary>
    /// The header in <paramref name="bytes"/>, stopping at the first <c>tokenizer.</c> key; null when it isn't GGUF v2/v3, or the bytes run out
    /// before that key (or before the last key, in a file with no tokenizer). Never throws on a short or odd buffer.
    /// </summary>
    public static GgufHeader? Parse(ReadOnlySpan<byte> bytes)
    {
        var reader = new Reader(bytes);
        if (!reader.TryU32(out uint magic) || magic != 0x46554747)   // "GGUF", little-endian
        {
            return null;
        }

        if (!reader.TryU32(out uint version) || version is not (2 or 3) || !reader.TryU64(out _) || !reader.TryU64(out ulong count))
        {
            return null;
        }

        var values = new Dictionary<string, object>(StringComparer.Ordinal);
        for (ulong i = 0; i < count; i++)
        {
            if (!reader.TryString(out string key))
            {
                return null;
            }

            if (key.StartsWith("tokenizer.", StringComparison.Ordinal))
            {
                return new GgufHeader(values);
            }

            if (!reader.TryU32(out uint type) || !reader.TryValue(type, out object? value))
            {
                return null;
            }

            if (value is not null)
            {
                values[key] = value;
            }
        }

        return new GgufHeader(values);
    }

    private ref struct Reader(ReadOnlySpan<byte> bytes)
    {
        private readonly ReadOnlySpan<byte> _bytes = bytes;
        private int _at;

        // Arrays longer than this are skipped, never held: a vocabulary is the only long one, and it sits under tokenizer.
        private const int MaxHeld = 4096;

        public bool TryU32(out uint value)
        {
            value = 0;
            if (_at + 4 > _bytes.Length)
            {
                return false;
            }

            value = BinaryPrimitives.ReadUInt32LittleEndian(_bytes[_at..]);
            _at += 4;
            return true;
        }

        public bool TryU64(out ulong value)
        {
            value = 0;
            if (_at + 8 > _bytes.Length)
            {
                return false;
            }

            value = BinaryPrimitives.ReadUInt64LittleEndian(_bytes[_at..]);
            _at += 8;
            return true;
        }

        public bool TryString(out string value)
        {
            value = "";
            if (!TryU64(out ulong length) || length > int.MaxValue || _at + (long)length > _bytes.Length)
            {
                return false;
            }

            value = Encoding.UTF8.GetString(_bytes.Slice(_at, (int)length));
            _at += (int)length;
            return true;
        }

        private bool Skip(long count)
        {
            if (count < 0 || _at + count > _bytes.Length)
            {
                return false;
            }

            _at += (int)count;
            return true;
        }

        private static int Width(uint type) => type switch
        {
            0 or 1 or 7 => 1,
            2 or 3 => 2,
            4 or 5 or 6 => 4,
            10 or 11 or 12 => 8,
            _ => 0,
        };

        private bool TryScalar(uint type, out object? value)
        {
            value = null;
            int width = Width(type);
            if (width == 0 || _at + width > _bytes.Length)
            {
                return false;
            }

            var span = _bytes.Slice(_at, width);
            value = type switch
            {
                0 => (long)span[0],
                1 => (long)(sbyte)span[0],
                2 => (long)BinaryPrimitives.ReadUInt16LittleEndian(span),
                3 => (long)BinaryPrimitives.ReadInt16LittleEndian(span),
                4 => (long)BinaryPrimitives.ReadUInt32LittleEndian(span),
                5 => (long)BinaryPrimitives.ReadInt32LittleEndian(span),
                6 => (double)BinaryPrimitives.ReadSingleLittleEndian(span),
                7 => span[0] != 0,
                10 => (long)BinaryPrimitives.ReadUInt64LittleEndian(span),
                11 => BinaryPrimitives.ReadInt64LittleEndian(span),
                _ => BinaryPrimitives.ReadDoubleLittleEndian(span),
            };
            _at += width;
            return true;
        }

        public bool TryValue(uint type, out object? value)
        {
            value = null;
            if (type == 8)
            {
                bool read = TryString(out string text);
                value = text;
                return read;
            }

            if (type != 9)
            {
                return TryScalar(type, out value);
            }

            if (!TryU32(out uint element) || !TryU64(out ulong count) || count > int.MaxValue)
            {
                return false;
            }

            if (element == 8)
            {
                for (ulong i = 0; i < count; i++)
                {
                    if (!TryString(out _))
                    {
                        return false;
                    }
                }

                return true;   // string arrays are not kept
            }

            int width = Width(element);
            if (width == 0)
            {
                return false;   // an array of arrays: no key the math reads
            }

            if ((long)count > MaxHeld)
            {
                return Skip((long)count * width);
            }

            if (element == 7)
            {
                var flags = new bool[count];
                for (int i = 0; i < flags.Length; i++)
                {
                    if (!TryScalar(element, out var one))
                    {
                        return false;
                    }

                    flags[i] = (bool)one!;
                }

                value = flags;
                return true;
            }

            if (element is 6 or 12)
            {
                return Skip((long)count * width);   // float arrays: no key the math reads
            }

            var numbers = new long[count];
            for (int i = 0; i < numbers.Length; i++)
            {
                if (!TryScalar(element, out var one))
                {
                    return false;
                }

                numbers[i] = (long)one!;
            }

            value = numbers;
            return true;
        }
    }
}

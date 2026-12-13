using System.Buffers.Binary;
using System.Text;

namespace NeonSidekick.Gguf;

/// <summary>
/// One tensor's entry in a GGUF file's table (2026-12-11, plan Item #6): its name, GGML type and dimensions. <see cref="Bytes"/> is its size by the
/// type's block (<see cref="GgufTypes"/>), null for a type the table doesn't know.
/// </summary>
public sealed record GgufTensorInfo(string Name, uint Type, long[] Dims)
{
    public long? Bytes => GgufTypes.Bytes(Type, Dims);
}

/// <summary>
/// What <see cref="GgufReader.Read"/> got from a GGUF file's start: the metadata keys (numbers as <see cref="long"/> or <see cref="double"/>, numeric
/// and bool arrays up to 4,096 long as arrays, strings; string arrays and every <c>tokenizer.</c> value skipped, never held), whether every key was
/// read, the tensor table, and whether it was read whole.
/// </summary>
public sealed class GgufData
{
    internal GgufData(Dictionary<string, object> values, bool keysComplete, List<GgufTensorInfo> tensors, bool tensorsComplete, long tableEnd)
    {
        Values = values;
        KeysComplete = keysComplete;
        Tensors = tensors;
        TensorsComplete = tensorsComplete;
        TableEnd = tableEnd;
    }

    public IReadOnlyDictionary<string, object> Values { get; }

    /// <summary>Every key of the KV section was read.</summary>
    public bool KeysComplete { get; }

    public IReadOnlyList<GgufTensorInfo> Tensors { get; }

    /// <summary>The whole tensor table was read.</summary>
    public bool TensorsComplete { get; }

    /// <summary>Where the read stopped: the table's end when <see cref="TensorsComplete"/>.</summary>
    public long TableEnd { get; }
}

/// <summary>
/// A GGUF file's metadata and tensor table, read from a stream (2026-12-11, plan Items #6 and #8): every key, not just those before the first
/// <c>tokenizer.</c> key (HauhauCS's Qwen3.8 files put their model keys after the 10 MB tokenizer arrays), the arrays skipped by seeking where the
/// stream can, and the tensor infos that follow, so the input layer llama.cpp keeps in system memory can be counted (<see cref="InputBytes"/>).
/// v2 and v3 only. Reads no further than <c>cap</c> bytes and stops at the table's end; a short, odd or failing stream gives what was read, never a throw.
/// Shared by the embedded service (a file on disk) and <c>/hf</c> (a streamed ranged GET), so it sits under neither. Pure over its stream.
/// </summary>
public static class GgufReader
{
    /// <summary>The magic, "GGUF" little-endian.</summary>
    private const uint Magic = 0x46554747;

    // Arrays longer than this are skipped, never held: a vocabulary's are the long ones, and they sit under tokenizer.
    private const int MaxHeld = 4096;

    // A single string past this is no metadata a reader wants (a chat template is about 10 KB); it is skipped.
    private const int MaxHeldString = 1 << 20;

    /// <summary>
    /// The metadata and tensor table at the start of <paramref name="stream"/>, read up to <paramref name="cap"/> bytes; null when it isn't GGUF v2 or v3.
    /// </summary>
    public static GgufData? Read(Stream stream, long cap = long.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var reader = new Reader(stream, cap);
        var values = new Dictionary<string, object>(StringComparer.Ordinal);
        var tensors = new List<GgufTensorInfo>();
        try
        {
            if (!reader.TryU32(out uint magic) || magic != Magic)
            {
                return null;
            }

            if (!reader.TryU32(out uint version) || version is not (2 or 3) || !reader.TryU64(out ulong tensorCount) || !reader.TryU64(out ulong keyCount))
            {
                return null;
            }

            for (ulong i = 0; i < keyCount; i++)
            {
                if (!reader.TryString(out string? key, MaxHeldString) || key is null || !reader.TryU32(out uint type))
                {
                    return new GgufData(values, false, tensors, false, reader.Position);
                }

                bool keep = !key.StartsWith("tokenizer.", StringComparison.Ordinal);
                if (!reader.TryValue(type, keep, out object? value))
                {
                    return new GgufData(values, false, tensors, false, reader.Position);
                }

                if (keep && value is not null)
                {
                    values[key] = value;
                }
            }

            for (ulong i = 0; i < tensorCount; i++)
            {
                if (!reader.TryString(out string? name, MaxHeldString) || name is null || !reader.TryU32(out uint dimCount) || dimCount > 8)
                {
                    return new GgufData(values, true, tensors, false, reader.Position);
                }

                var dims = new long[dimCount];
                for (int d = 0; d < dims.Length; d++)
                {
                    if (!reader.TryU64(out ulong dim) || dim > long.MaxValue)
                    {
                        return new GgufData(values, true, tensors, false, reader.Position);
                    }

                    dims[d] = (long)dim;
                }

                if (!reader.TryU32(out uint tensorType) || !reader.TryU64(out _))
                {
                    return new GgufData(values, true, tensors, false, reader.Position);
                }

                tensors.Add(new GgufTensorInfo(name, tensorType, dims));
            }

            return new GgufData(values, true, tensors, true, reader.Position);
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or NotSupportedException or InvalidOperationException or OperationCanceledException or System.Net.Http.HttpRequestException)
        {
            return reader.Position <= 8 ? null : new GgufData(values, false, tensors, false, reader.Position);
        }
    }

    /// <summary>
    /// The input layer's names, the tensors llama.cpp tags <c>LLM_TENSOR_LAYER_INPUT</c> and never offloads (checked in <c>src/llama-arch.cpp</c> at b13146,
    /// 2026-12-11): <c>token_embd</c>, <c>position_embd</c>, <c>token_types</c>, <c>value_embd</c>, <c>per_layer_token_embd</c>,
    /// <c>masked_embd_centroids</c>, <c>masked_embd_ordering</c> and <c>mask_embd</c>. (<c>token_embd_norm</c> is the first layer's since llama.cpp moved it.)
    /// </summary>
    public static readonly IReadOnlySet<string> InputTensors = new HashSet<string>(StringComparer.Ordinal)
    {
        "token_embd", "position_embd", "token_types", "value_embd", "per_layer_token_embd", "masked_embd_centroids", "masked_embd_ordering", "mask_embd",
    };

    /// <summary>
    /// The bytes of <paramref name="tensors"/> (every part's, for a split model) llama.cpp keeps in system memory: the input layer
    /// (<see cref="InputTensors"/>, <c>CPU_Mapped</c> in the load's log), except that in a file with no <c>output.weight</c> llama.cpp loads
    /// <c>token_embd</c> a second time as the output layer, on the GPU (<c>TENSOR_DUPLICATED</c>), so it stays counted there (2026-12-11, measured:
    /// Gemma 4 12B QAT's <c>CPU_Mapped 540.00 MiB</c> beside <c>CUDA0 6390.19 MiB</c> for a 6,405 MiB file). Null when a counted tensor's type is
    /// unknown (never a guess); 0 with none.
    /// </summary>
    public static long? InputBytes(IEnumerable<GgufTensorInfo> tensors)
    {
        ArgumentNullException.ThrowIfNull(tensors);
        var list = tensors.ToList();
        bool ownOutput = list.Any(t => t.Name == "output.weight");
        long sum = 0;
        foreach (var tensor in list)
        {
            if (tensor.Name.StartsWith("blk.", StringComparison.Ordinal))
            {
                continue;
            }

            int dot = tensor.Name.IndexOf('.', StringComparison.Ordinal);
            string base_ = dot < 0 ? tensor.Name : tensor.Name[..dot];
            if (!InputTensors.Contains(base_) || (base_ == "token_embd" && !ownOutput))
            {
                continue;
            }

            if (tensor.Bytes is not { } bytes)
            {
                return null;
            }

            sum += bytes;
        }

        return sum;
    }

    /// <summary>
    /// A forward-only reader over a stream that counts its place and keeps under its cap. It reads the stream in blocks of its own (2026-12-12, the
    /// user's ask: Settings › Embedded models' first open read 16 headers in 10.2 s), so the many small reads and skips of a vocabulary (a quarter
    /// million strings, each a length and its bytes) come out of memory; a skip past the block seeks where the stream can. Until then each skipped
    /// string asked the file its position and length and seeked, several calls into the system per vocabulary entry.
    /// </summary>
    private sealed class Reader(Stream stream, long cap)
    {
        private readonly byte[] _scratch = new byte[64 * 1024];

        // The block read ahead: bytes [_start, _end) are the stream's next, not yet consumed.
        private readonly byte[] _block = new byte[256 * 1024];
        private int _start;
        private int _end;

        public long Position { get; private set; }

        private bool Has(long count) => count >= 0 && count <= cap - Position;   // never Position + count, which a huge count overflows (2026-12-13, review #16)

        private int Buffered => _end - _start;

        // Reads the next block from the stream, never past the cap: false at the stream's end.
        private bool Refill()
        {
            _start = 0;
            _end = 0;
            long room = cap - Position;
            if (room <= 0)
            {
                return false;
            }

            int got = stream.Read(_block, 0, (int)Math.Min(_block.Length, room));
            if (got <= 0)
            {
                return false;
            }

            _end = got;
            return true;
        }

        private bool Fill(Span<byte> into)
        {
            if (!Has(into.Length))
            {
                return false;
            }

            int read = 0;
            while (read < into.Length)
            {
                if (Buffered == 0 && !Refill())
                {
                    return false;
                }

                int take = Math.Min(Buffered, into.Length - read);
                _block.AsSpan(_start, take).CopyTo(into[read..]);
                _start += take;
                read += take;
                Position += take;
            }

            return true;
        }

        public bool Skip(long count)
        {
            if (!Has(count))
            {
                return false;
            }

            int inBlock = (int)Math.Min(Buffered, count);
            _start += inBlock;
            Position += inBlock;
            count -= inBlock;
            if (count == 0)
            {
                return true;
            }

            // Past the block: seek where the stream can (it stands at the block's end, so at Position now), else read through.
            if (stream.CanSeek)
            {
                if (count > stream.Length - stream.Position)   // the overflow-free form (2026-12-13, review #16)
                {
                    return false;
                }

                stream.Seek(count, SeekOrigin.Current);
                Position += count;
                return true;
            }

            while (count > 0)
            {
                int got = stream.Read(_scratch, 0, (int)Math.Min(_scratch.Length, count));
                if (got <= 0)
                {
                    return false;
                }

                count -= got;
                Position += got;
            }

            return true;
        }

        public bool TryU32(out uint value)
        {
            Span<byte> bytes = stackalloc byte[4];
            bool ok = Fill(bytes);
            value = ok ? BinaryPrimitives.ReadUInt32LittleEndian(bytes) : 0;
            return ok;
        }

        public bool TryU64(out ulong value)
        {
            Span<byte> bytes = stackalloc byte[8];
            bool ok = Fill(bytes);
            value = ok ? BinaryPrimitives.ReadUInt64LittleEndian(bytes) : 0;
            return ok;
        }

        public bool TryString(out string? value, int maxHeld)
        {
            value = null;
            if (!TryU64(out ulong length) || length > long.MaxValue)
            {
                return false;
            }

            if (length > (ulong)maxHeld)
            {
                return Skip((long)length);
            }

            var bytes = length <= (ulong)_scratch.Length ? _scratch.AsSpan(0, (int)length) : new byte[length];
            if (!Fill(bytes))
            {
                return false;
            }

            value = Encoding.UTF8.GetString(bytes);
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
            if (width == 0)
            {
                return false;
            }

            Span<byte> span = stackalloc byte[8];
            span = span[..width];
            if (!Fill(span))
            {
                return false;
            }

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
            return true;
        }

        public bool TryValue(uint type, bool keep, out object? value)
        {
            value = null;
            if (type == 8)
            {
                bool read = TryString(out string? text, keep ? MaxHeldString : 0);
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
                    if (!TryString(out _, 0))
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

            if (!keep || (long)count > MaxHeld || element is 6 or 12)
            {
                return Skip((long)count * width);   // long arrays, float arrays and the tokenizer's: not held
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

/// <summary>
/// GGML's tensor types by id (2026-12-11, plan Item #6), as llama.cpp's <c>ggml.c</c> sizes them: values per block and bytes per block. A type not
/// here gives no size (null), never a guess.
/// </summary>
public static class GgufTypes
{
    private static readonly Dictionary<uint, (int Block, int Size)> Sizes = new()
    {
        [0] = (1, 4),       // F32
        [1] = (1, 2),       // F16
        [2] = (32, 18),     // Q4_0
        [3] = (32, 20),     // Q4_1
        [6] = (32, 22),     // Q5_0
        [7] = (32, 24),     // Q5_1
        [8] = (32, 34),     // Q8_0
        [9] = (32, 36),     // Q8_1
        [10] = (256, 84),   // Q2_K
        [11] = (256, 110),  // Q3_K
        [12] = (256, 144),  // Q4_K
        [13] = (256, 176),  // Q5_K
        [14] = (256, 210),  // Q6_K
        [15] = (256, 292),  // Q8_K
        [16] = (256, 66),   // IQ2_XXS
        [17] = (256, 74),   // IQ2_XS
        [18] = (256, 98),   // IQ3_XXS
        [19] = (256, 50),   // IQ1_S
        [20] = (32, 18),    // IQ4_NL
        [21] = (256, 110),  // IQ3_S
        [22] = (256, 82),   // IQ2_S
        [23] = (256, 136),  // IQ4_XS
        [24] = (1, 1),      // I8
        [25] = (1, 2),      // I16
        [26] = (1, 4),      // I32
        [27] = (1, 8),      // I64
        [28] = (1, 8),      // F64
        [29] = (256, 56),   // IQ1_M
        [30] = (1, 2),      // BF16
        [34] = (256, 54),   // TQ1_0
        [35] = (256, 66),   // TQ2_0
        [39] = (32, 17),    // MXFP4
    };

    /// <summary>A tensor's bytes: its values ÷ the type's block × the block's bytes; null for an unknown type or a shape that doesn't divide.</summary>
    public static long? Bytes(uint type, IReadOnlyList<long> dims)
    {
        ArgumentNullException.ThrowIfNull(dims);
        if (!Sizes.TryGetValue(type, out var size) || dims.Count == 0 || dims.Any(d => d <= 0))
        {
            return null;
        }

        try
        {
            long values = checked(dims.Aggregate(1L, (a, d) => checked(a * d)));
            return values % size.Block == 0 ? checked(values / size.Block * size.Size) : null;
        }
        catch (OverflowException)
        {
            return null;
        }
    }
}

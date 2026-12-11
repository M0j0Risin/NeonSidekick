using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.HuggingFace;
using NeonSidekick.Settings;

namespace NeonSidekick.Tests.Fakes;

/// <summary>
/// Hugging Face test data (2026-12-05): repos built in code, the API's JSON for one, and GGUF heads written key by key (the shapes the
/// captured heads of qwen35, a qwen35moe MTP head and gemma4 carry), so the parsers and the KV math are pinned without the network.
/// </summary>
internal static class HfTestData
{
    public static HfRepo Repo(string id, IReadOnlyList<HfFile>? files = null, long? parameters = null, long? context = null, bool? tools = true,
        string? pipeline = null, string? license = "apache-2.0", IReadOnlyList<string>? tags = null, bool gated = false, string? baseModel = null,
        long downloads = 1000, long likes = 10, bool imatrix = false, long? active = null) =>
        new(id, downloads, likes, new DateTimeOffset(2026, 11, 25, 0, 0, 0, TimeSpan.Zero), null, pipeline, tags ?? [], license, null, null, gated,
            files ?? [new HfFile("model-Q4_K_M.gguf", 5_000_000_000)], parameters, active, context, tools, baseModel, imatrix, false, "llama");

    public static HfFile File(string path, double gb) => new(path, (long)(gb * 1e9));

    /// <summary>A search answer's repo object, as the API writes it (no sizes).</summary>
    public static string RepoJson(string id, string[] files, string? pipeline = null, long total = 8_000_000_000, string arch = "qwen3",
        long contextLength = 40960, string template = "{% if tools %}", string? license = "apache-2.0", string gated = "false", string? extra = null) =>
        "{\"id\":\"" + id + "\",\"downloads\":1200,\"likes\":30,\"lastModified\":\"2026-11-25T10:00:00.000Z\""
        + (pipeline is null ? "" : ",\"pipeline_tag\":\"" + pipeline + "\"")
        + ",\"tags\":[\"gguf\"],\"gated\":" + gated
        + (license is null ? "" : ",\"cardData\":{\"license\":\"" + license + "\"}")
        + ",\"siblings\":[" + string.Join(',', files.Select(f => "{\"rfilename\":\"" + f + "\"}")) + "]"
        + ",\"gguf\":{\"total\":" + total.ToString(CultureInfo.InvariantCulture) + ",\"architecture\":\"" + arch + "\",\"context_length\":"
        + contextLength.ToString(CultureInfo.InvariantCulture) + ",\"chat_template\":\"" + template + "\"}"
        + (extra is null ? "" : "," + extra) + "}";

    /// <summary>Settings with no budget cut and the KV cache fixed at 8-bit, for figures worked by hand.</summary>
    public static AppSettingsData Effective(Action<AppSettingsData>? edit = null)
    {
        var data = new AppSettingsData();
        edit?.Invoke(data);
        return data;
    }

    /// <summary>A fit on a GPU of <paramref name="gpuGib"/> GiB, CUDA, the given catalog.</summary>
    public static HfFit Fit(double gpuGib = 32, AppSettingsData? effective = null, HfLocal? local = null) =>
        new(effective ?? Effective(), (long)(gpuGib * (1L << 30)), LlamaBackend.Cuda, service: true, local);

    /// <summary>A fit with no embedded service: no marks.</summary>
    public static HfFit NoService(AppSettingsData? effective = null) => new(effective ?? Effective(), null, LlamaBackend.Cpu, service: false);

    // ── GGUF heads ──────────────────────────────────────────────────────────

    /// <summary>A GGUF head written key by key: v3, no tensors, then a <c>tokenizer.</c> key the parse stops at.</summary>
    public sealed class Gguf
    {
        private readonly List<(string Key, uint Type, byte[] Value)> _entries = [];

        public uint Version { get; init; } = 3;

        public Gguf Str(string key, string value) => Add(key, 8, Utf8(value));

        public Gguf U32(string key, uint value)
        {
            var bytes = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
            return Add(key, 4, bytes);
        }

        /// <summary>A signed 32-bit value (GGUF type 5), for a hostile header's negative counts (2026-12-07, review #53).</summary>
        public Gguf I32(string key, int value)
        {
            var bytes = new byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
            return Add(key, 5, bytes);
        }

        public Gguf U64(string key, ulong value)
        {
            var bytes = new byte[8];
            BinaryPrimitives.WriteUInt64LittleEndian(bytes, value);
            return Add(key, 10, bytes);
        }

        public Gguf F32(string key, float value)
        {
            var bytes = new byte[4];
            BinaryPrimitives.WriteSingleLittleEndian(bytes, value);
            return Add(key, 6, bytes);
        }

        public Gguf Bools(string key, params bool[] values)
        {
            var bytes = new List<byte>();
            bytes.AddRange(U32Bytes(7));
            bytes.AddRange(U64Bytes((ulong)values.Length));
            bytes.AddRange(values.Select(v => v ? (byte)1 : (byte)0));
            return Add(key, 9, [.. bytes]);
        }

        public Gguf U32s(string key, params uint[] values)
        {
            var bytes = new List<byte>();
            bytes.AddRange(U32Bytes(4));
            bytes.AddRange(U64Bytes((ulong)values.Length));
            foreach (uint v in values)
            {
                bytes.AddRange(U32Bytes(v));
            }

            return Add(key, 9, [.. bytes]);
        }

        public Gguf Strings(string key, params string[] values)
        {
            var bytes = new List<byte>();
            bytes.AddRange(U32Bytes(8));
            bytes.AddRange(U64Bytes((ulong)values.Length));
            foreach (string v in values)
            {
                bytes.AddRange(Utf8(v));
            }

            return Add(key, 9, [.. bytes]);
        }

        public Gguf Floats(string key, params float[] values)
        {
            var bytes = new List<byte>();
            bytes.AddRange(U32Bytes(6));
            bytes.AddRange(U64Bytes((ulong)values.Length));
            foreach (float v in values)
            {
                var one = new byte[4];
                BinaryPrimitives.WriteSingleLittleEndian(one, v);
                bytes.AddRange(one);
            }

            return Add(key, 9, [.. bytes]);
        }

        private Gguf Add(string key, uint type, byte[] value)
        {
            _entries.Add((key, type, value));
            return this;
        }

        private readonly List<(string Name, uint Type, long[] Dims)> _tensors = [];

        /// <summary>A tensor table entry after the keys (2026-12-11, plan Item #6): its name, GGML type and dimensions.</summary>
        public Gguf Tensor(string name, uint type, params long[] dims)
        {
            _tensors.Add((name, type, dims));
            return this;
        }

        /// <summary>The head's bytes, a tokenizer key (with a long vocabulary) after the entries unless <paramref name="tokenizer"/> is false.</summary>
        public byte[] Bytes(bool tokenizer = true)
        {
            var all = new List<(string Key, uint Type, byte[] Value)>(_entries);
            if (tokenizer)
            {
                var vocab = new List<byte>();
                vocab.AddRange(U32Bytes(8));
                vocab.AddRange(U64Bytes(3));
                foreach (string t in new[] { "a", "b", "c" })
                {
                    vocab.AddRange(Utf8(t));
                }

                all.Add(("tokenizer.ggml.tokens", 9, [.. vocab]));
                all.Add(("after.tokenizer", 8, Utf8("read since 2026-12-11")));
            }

            var head = new List<byte>();
            head.AddRange(U32Bytes(0x46554747));
            head.AddRange(U32Bytes(Version));
            head.AddRange(U64Bytes((ulong)_tensors.Count));
            head.AddRange(U64Bytes((ulong)all.Count));
            foreach (var (key, type, value) in all)
            {
                head.AddRange(Utf8(key));
                head.AddRange(U32Bytes(type));
                head.AddRange(value);
            }

            foreach (var (name, type, dims) in _tensors)
            {
                head.AddRange(Utf8(name));
                head.AddRange(U32Bytes((uint)dims.Length));
                foreach (long dim in dims)
                {
                    head.AddRange(U64Bytes((ulong)dim));
                }

                head.AddRange(U32Bytes(type));
                head.AddRange(U64Bytes(0));
            }

            return [.. head];
        }

        public GgufHeader Header() => GgufHeader.Parse(Bytes()) ?? throw new InvalidOperationException("The head did not parse.");

        private static byte[] Utf8(string text)
        {
            byte[] body = Encoding.UTF8.GetBytes(text);
            return [.. U64Bytes((ulong)body.Length), .. body];
        }

        private static byte[] U32Bytes(uint value)
        {
            var bytes = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
            return bytes;
        }

        private static byte[] U64Bytes(ulong value)
        {
            var bytes = new byte[8];
            BinaryPrimitives.WriteUInt64LittleEndian(bytes, value);
            return bytes;
        }
    }

    /// <summary>qwen35's shape (measured: 32 layers, every 4th full attention, 4 KV heads × 256): 32 KiB a token at f16.</summary>
    public static Gguf Qwen35() => new Gguf()
        .Str("general.architecture", "qwen35")
        .U32("qwen35.block_count", 32)
        .U32("qwen35.context_length", 262144)
        .U32("qwen35.embedding_length", 4096)
        .U32("qwen35.attention.head_count", 16)
        .U32("qwen35.attention.head_count_kv", 4)
        .U32("qwen35.attention.key_length", 256)
        .U32("qwen35.attention.value_length", 256)
        .U32("qwen35.full_attention_interval", 4);

    /// <summary>
    /// A qwen35 shape far heavier than its weights (2026-12-07, review #23): 8 full layers of 1,024 KV heads × 8,192, 256 MiB a token at f16,
    /// so not even the 4,096-token floor fits beside any weights, though the fit mark's fixed small-KV allowance says ✅.
    /// </summary>
    public static Gguf HeavyKv() => new Gguf()
        .Str("general.architecture", "qwen35")
        .U32("qwen35.block_count", 32)
        .U32("qwen35.context_length", 262144)
        .U32("qwen35.embedding_length", 4096)
        .U32("qwen35.attention.head_count", 1024)
        .U32("qwen35.attention.head_count_kv", 1024)
        .U32("qwen35.attention.key_length", 8192)
        .U32("qwen35.attention.value_length", 8192)
        .U32("qwen35.full_attention_interval", 4);

    /// <summary>The qwen35moe MTP head's shape: 41 blocks of which 1 is the MTP layer, every 4th of the 40 main ones full attention.</summary>
    public static Gguf Qwen35MoeMtp() => new Gguf()
        .Str("general.architecture", "qwen35moe")
        .U32("qwen35moe.block_count", 41)
        .U32("qwen35moe.nextn_predict_layers", 1)
        .U32("qwen35moe.context_length", 262144)
        .U32("qwen35moe.attention.head_count", 16)
        .U32("qwen35moe.attention.head_count_kv", 2)
        .U32("qwen35moe.attention.key_length", 256)
        .U32("qwen35moe.attention.value_length", 256)
        .U32("qwen35moe.full_attention_interval", 4);

    /// <summary>gemma4's shape: per-layer KV heads, a bool SWA pattern, <c>_swa</c> lengths, no shared layers.</summary>
    public static Gguf Gemma4() => new Gguf()
        .Str("general.architecture", "gemma4")
        .U32("gemma4.block_count", 6)
        .U32("gemma4.context_length", 131072)
        .U32s("gemma4.attention.head_count", 16, 16, 16, 16, 16, 16)
        .U32s("gemma4.attention.head_count_kv", 8, 8, 8, 8, 8, 2)
        .U32("gemma4.attention.key_length", 512)
        .U32("gemma4.attention.value_length", 512)
        .U32("gemma4.attention.key_length_swa", 256)
        .U32("gemma4.attention.value_length_swa", 256)
        .U32("gemma4.attention.sliding_window", 1024)
        .Bools("gemma4.attention.sliding_window_pattern", true, true, true, true, true, false)
        .U32("gemma4.attention.shared_kv_layers", 0)
        .U32("gemma4.nextn_predict_layers", 0);
}

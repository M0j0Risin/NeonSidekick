using NeonSidekick.Gguf;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// The GGUF layout reader (2026-12-11, plan Items #6 and #8): past a long tokenizer to the tensor table, the input layer llama.cpp keeps in system
/// memory counted by each type's block (the tied-embedding rule), an unknown type or a cut read giving no number, a cap and a non-seekable stream kept to.
/// </summary>
public sealed class GgufReaderTests
{
    private const uint Q4K = 12, Q6K = 14, Q8_0 = 8, IQ4NL = 20;

    /// <summary>A model with a long tokenizer and three tensors: an input embedding at Q6_K, a per-layer one at Q4_K and a block weight.</summary>
    private static HfTestData.Gguf Model(bool output) =>
        new HfTestData.Gguf()
            .Str("general.architecture", "gemma4")
            .Strings("tokenizer.ggml.tokens", [.. Enumerable.Range(0, 50_000).Select(i => "t" + i)])
            .U32("gemma4.block_count", 1)
            .Tensor("token_embd.weight", Q6K, 2560, 262_144)
            .Tensor("per_layer_token_embd.weight", Q4K, 8960, 262_144)
            .Tensor("blk.0.attn_q.weight", Q4K, 2560, 2560)
            .Tensor(output ? "output.weight" : "output_norm.weight", output ? Q6K : 0u, output ? new long[] { 2560, 262_144 } : new long[] { 2560 });

    [Fact]
    public void TheTable_IsReadPastTheTokenizer_AndTheInputLayerCounted()
    {
        using var stream = new MemoryStream(Model(output: true).Bytes(tokenizer: false));
        var data = GgufReader.Read(stream)!;
        Assert.True(data.KeysComplete);
        Assert.True(data.TensorsComplete);
        Assert.Equal(4, data.Tensors.Count);
        Assert.Equal(stream.Length, data.TableEnd);
        Assert.False(data.Values.ContainsKey("tokenizer.ggml.tokens"));

        long tokenEmbd = 2560L * 262_144 / 256 * 210;
        long perLayer = 8960L * 262_144 / 256 * 144;
        Assert.Equal(tokenEmbd + perLayer, GgufReader.InputBytes(data.Tensors));
    }

    /// <summary>
    /// Tied embeddings (2026-12-11, measured on Gemma 4 12B QAT: <c>CPU_Mapped 540.00 MiB</c> beside <c>CUDA0 6390.19 MiB</c>): with no
    /// <c>output.weight</c>, llama.cpp loads <c>token_embd</c> again as the output on the GPU, so only the per-layer embeddings stay in system memory.
    /// </summary>
    [Fact]
    public void WithoutAnOutputWeight_TokenEmbd_StaysOnTheGpu()
    {
        using var stream = new MemoryStream(Model(output: false).Bytes(tokenizer: false));
        var data = GgufReader.Read(stream)!;
        Assert.Equal(8960L * 262_144 / 256 * 144, GgufReader.InputBytes(data.Tensors));
    }

    [Fact]
    public void AnUnknownType_OrACutRead_GivesNoNumber()
    {
        var unknown = new HfTestData.Gguf().Str("general.architecture", "x").Tensor("token_embd.weight", 99, 32, 32).Tensor("output.weight", Q8_0, 32, 32).Bytes(tokenizer: false);
        using (var stream = new MemoryStream(unknown))
        {
            Assert.Null(GgufReader.InputBytes(GgufReader.Read(stream)!.Tensors));
        }

        byte[] whole = Model(output: true).Bytes(tokenizer: false);
        using (var cut = new MemoryStream(whole[..(whole.Length - 5)]))
        {
            var data = GgufReader.Read(cut)!;
            Assert.True(data.KeysComplete);
            Assert.False(data.TensorsComplete);
        }

        using (var capped = new MemoryStream(whole))
        {
            var data = GgufReader.Read(capped, cap: 64 * 1024)!;
            Assert.False(data.KeysComplete);
            Assert.True(data.TableEnd <= 64 * 1024);
        }

        using var notGguf = new MemoryStream(new byte[64]);
        Assert.Null(GgufReader.Read(notGguf));
    }

    /// <summary>
    /// A string length near <see cref="long.MaxValue"/> stops the read as past the cap (2026-12-13, review #16: <c>Position + count</c> overflowed to a
    /// negative and passed the check); the keys read as incomplete, never a throw or a skip into nowhere. Seekable and forward-only.
    /// </summary>
    [Fact]
    public void AHugeStringLength_StopsAtTheCap()
    {
        byte[] head = [(byte)'G', (byte)'G', (byte)'U', (byte)'F', .. BitConverter.GetBytes(3u), .. BitConverter.GetBytes(0L), .. BitConverter.GetBytes(1L),
            .. BitConverter.GetBytes(4L), (byte)'k', (byte)'e', (byte)'y', (byte)'s', .. BitConverter.GetBytes(8u), .. BitConverter.GetBytes(long.MaxValue - 8),
            .. new byte[64]];
        using (var seekable = new MemoryStream(head))
        {
            Assert.False(GgufReader.Read(seekable)!.KeysComplete);
        }

        using var forward = new ForwardOnly(head);
        Assert.False(GgufReader.Read(forward)!.KeysComplete);
    }

    /// <summary>
    /// A stream that can't seek (the streamed GET) is read forward, skipping by reading; the read ends at the table's end, the stream taken at most
    /// one read-ahead block past it (2026-12-12: the reader's own 256 KiB blocks; to the byte until then), never the weights after it.
    /// </summary>
    [Fact]
    public void AForwardOnlyStream_IsReadToTheTableEnd_AndAtMostABlockFurther()
    {
        byte[] table = Model(output: true).Bytes(tokenizer: false);
        byte[] withWeights = [.. table, .. new byte[1_000_000]];
        using var stream = new ForwardOnly(withWeights);
        var data = GgufReader.Read(stream)!;
        Assert.True(data.TensorsComplete);
        Assert.Equal(table.Length, data.TableEnd);
        Assert.InRange(stream.Taken, table.Length, table.Length + 256 * 1024);
    }

    /// <summary>
    /// A vocabulary's quarter million strings cost a handful of calls into the stream (2026-12-12, the user's ask: Settings › Embedded models' first
    /// open read 16 headers in 10.2 s): the reader reads blocks of its own, so the strings it skips come out of memory. Until then each skipped string
    /// asked the file its position and length and seeked, about a million calls a file.
    /// </summary>
    [Fact]
    public void AVocabulary_IsSkippedInAFewStreamCalls()
    {
        byte[] bytes = new HfTestData.Gguf()
            .Str("general.architecture", "qwen35")
            .Strings("tokenizer.ggml.tokens", [.. Enumerable.Range(0, 250_000).Select(i => "tok" + i)])
            .U32("qwen35.block_count", 1)
            .Tensor("token_embd.weight", Q6K, 2560, 262_144)
            .Bytes(tokenizer: false);
        using var stream = new Counting(bytes);
        var data = GgufReader.Read(stream)!;
        Assert.True(data.TensorsComplete);
        Assert.Equal(bytes.Length, data.TableEnd);
        Assert.InRange(stream.Calls, 1, bytes.Length / (128 * 1024) + 8);   // a read per block or so, never one per string
    }

    /// <summary>A seekable stream that counts every call the reader makes into it (reads, seeks, position and length).</summary>
    private sealed class Counting(byte[] bytes) : Stream
    {
        private readonly MemoryStream _inner = new(bytes);

        public int Calls { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length
        {
            get
            {
                Calls++;
                return _inner.Length;
            }
        }

        public override long Position
        {
            get
            {
                Calls++;
                return _inner.Position;
            }

            set
            {
                Calls++;
                _inner.Position = value;
            }
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            Calls++;
            return _inner.Read(buffer, offset, count);
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            Calls++;
            return _inner.Seek(offset, origin);
        }

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            _inner.Dispose();
            base.Dispose(disposing);
        }
    }

    [Fact]
    public void TypeSizes_FollowGgml()
    {
        Assert.Equal(286_064_640, GgufTypes.Bytes(IQ4NL, [2048, 248_320]));   // Qwen4's token_embd at IQ4_NL: 272.81 MiB, as its load logs it
        Assert.Equal(34, GgufTypes.Bytes(Q8_0, [32]));
        Assert.Equal(210, GgufTypes.Bytes(Q6K, [256]));
        Assert.Null(GgufTypes.Bytes(Q6K, [100]));   // doesn't divide into blocks
        Assert.Null(GgufTypes.Bytes(77, [256]));
        Assert.Equal(2, GgufTypes.Bytes(30, [1]));   // BF16
    }

    private sealed class ForwardOnly(byte[] bytes) : Stream
    {
        private readonly MemoryStream _inner = new(bytes);

        public long Taken => _inner.Position;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            _inner.Dispose();
            base.Dispose(disposing);
        }
    }
}

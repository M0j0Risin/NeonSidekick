using NeonSidekick.HuggingFace;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>The GGUF head reader (2026-12-05): the keys the KV math reads, the stop at the tokenizer, a cut-short buffer, the versions.</summary>
public sealed class GgufHeaderTests
{
    [Fact]
    public void Parse_ReadsTheKeys_NumbersArraysAndFlags()
    {
        var header = HfTestData.Gemma4().Header();
        Assert.Equal("gemma4", header.Architecture);
        Assert.Equal(6, header.ArchNumber("block_count"));
        Assert.Equal([8L, 8, 8, 8, 8, 2], header.PerLayer("attention.head_count_kv", 6)!);
        Assert.Equal([true, true, true, true, true, false], header.ArchFlags("attention.sliding_window_pattern")!);
        Assert.Equal(0, header.ArchNumber("nextn_predict_layers"));
    }

    [Fact]
    public void Parse_AOneNumberKey_ReadsForEveryLayer()
    {
        var header = HfTestData.Qwen35().Header();
        Assert.Equal([4L, 4, 4], header.PerLayer("attention.head_count_kv", 3)!);
    }

    /// <summary>
    /// Every key is read, the tokenizer's skipped (2026-12-11, plan Item #8, the user's screenshot: HauhauCS's Qwen3.8 files put their model keys after
    /// the 10 MB tokenizer arrays, and the read stopped at the first tokenizer key): <c>after.tokenizer</c> is read, the vocabulary never held.
    /// </summary>
    [Fact]
    public void Parse_ReadsPastTheTokenizer()
    {
        var header = HfTestData.Qwen35().Header();
        Assert.Equal("read since 2026-12-11", header.String("after.tokenizer"));
        Assert.False(header.HasPrefix("tokenizer."));
        Assert.True(header.Complete);
    }

    /// <summary>
    /// A model's keys after a long tokenizer (2026-12-11, plan Item #8): <c>tokenizer.ggml.pre</c> third, a 2 MB vocabulary, then <c>head_count_kv</c>,
    /// <c>embedding_length</c> and <c>general.sampling.temp</c>: all read and the shape found. Cut before the last key, <see cref="GgufHeader.Parse"/>
    /// gives null and <see cref="GgufHeader.ParsePartial"/> the keys so far, flagged incomplete.
    /// </summary>
    [Fact]
    public void KeysAfterALongTokenizer_AreRead_AndACutReadIsPartial()
    {
        var vocabulary = Enumerable.Range(0, 200_000).Select(i => "token" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        byte[] bytes = new HfTestData.Gguf()
            .Str("general.architecture", "qwen35")
            .U32("qwen35.block_count", 4)
            .Str("tokenizer.ggml.pre", "qwen35")
            .Strings("tokenizer.ggml.tokens", vocabulary)
            .U32("qwen35.attention.head_count", 8)
            .U32("qwen35.attention.head_count_kv", 2)
            .U32("qwen35.embedding_length", 1024)
            .U32("qwen35.attention.key_length", 128)
            .U32("qwen35.attention.value_length", 128)
            .F32("general.sampling.temp", 0.6f)
            .Bytes(tokenizer: false);
        Assert.True(bytes.Length > 2_000_000);

        var header = GgufHeader.Parse(bytes)!;
        Assert.Equal(2, header.ArchNumber("attention.head_count_kv"));
        Assert.Equal(1024, header.ArchNumber("embedding_length"));
        Assert.Equal(0.6, (double)header.Values["general.sampling.temp"], 3);
        Assert.NotNull(HfKv.Of(header));
        Assert.False(header.Has("tokenizer.ggml.pre"));

        Assert.Null(GgufHeader.Parse(bytes.AsSpan(0, bytes.Length - 3)));
        var partial = GgufHeader.ParsePartial(bytes.AsSpan(0, 64 * 1024))!;
        Assert.False(partial.Complete);
        Assert.Equal(4, partial.ArchNumber("block_count"));
        Assert.Null(partial.ArchNumber("embedding_length"));

        // A keys-first file cut after its model keys still yields its shape.
        byte[] keysFirst = HfTestData.Qwen35().Strings("tokenizer.ggml.merges", vocabulary).Bytes(tokenizer: false);
        var first = GgufHeader.ParsePartial(keysFirst.AsSpan(0, 64 * 1024))!;
        Assert.False(first.Complete);
        Assert.NotNull(HfKv.Of(first));
    }

    [Fact]
    public void Parse_SkipsStringAndFloatArrays_AndKeepsGoing()
    {
        var header = new HfTestData.Gguf()
            .Str("general.architecture", "llama")
            .Strings("general.languages", "en", "fr")
            .Floats("llama.rope.freqs", 1f, 2f, 3f)
            .F32("llama.rope.freq_base", 10000f)
            .U64("llama.context_length", 131072)
            .Header();
        Assert.Equal(131072, header.ArchNumber("context_length"));
        Assert.False(header.Has("general.languages"));
    }

    [Fact]
    public void Parse_ACutShortBuffer_IsNull_NotAThrow()
    {
        byte[] whole = HfTestData.Qwen35().Bytes(tokenizer: false);
        Assert.NotNull(GgufHeader.Parse(whole));
        Assert.Null(GgufHeader.Parse(whole.AsSpan(0, whole.Length - 3)));
        Assert.Null(GgufHeader.Parse(whole.AsSpan(0, 10)));
        Assert.Null(GgufHeader.Parse([]));
    }

    [Fact]
    public void Parse_TakesV2AndV3_NotOthers_NorAnotherMagic()
    {
        var v2 = new HfTestData.Gguf { Version = 2 }.Str("general.architecture", "llama");
        Assert.Equal("llama", GgufHeader.Parse(v2.Bytes())?.Architecture);
        var v4 = new HfTestData.Gguf { Version = 4 }.Str("general.architecture", "llama");
        Assert.Null(GgufHeader.Parse(v4.Bytes()));
        byte[] notGguf = HfTestData.Qwen35().Bytes();
        notGguf[0] = (byte)'X';
        Assert.Null(GgufHeader.Parse(notGguf));
    }
}

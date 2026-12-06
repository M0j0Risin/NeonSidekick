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

    [Fact]
    public void Parse_StopsAtTheFirstTokenizerKey()
    {
        var header = HfTestData.Qwen35().Header();
        Assert.False(header.Has("after.tokenizer"));
        Assert.False(header.HasPrefix("tokenizer."));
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

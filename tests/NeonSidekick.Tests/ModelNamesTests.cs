using NeonSidekick.Llm;

namespace NeonSidekick.Tests;

/// <summary>An embedded model's alias as an id (2026-12-13, the user's ask: the status bar, the toolbar and /usage name it so).</summary>
public sealed class ModelNamesTests
{
    [Theory]
    [InlineData("Qwen3.8 27B TURBO Fable", "qwen3.8-27b-turbo-fable")]
    [InlineData("  Tiny   Gemma  ", "tiny-gemma")]
    [InlineData("Tiny\tGemma", "tiny-gemma")]
    [InlineData("acme / Tiny", "acme-tiny")]       // a path's / never cut by Short
    [InlineData(@"a\b", "a-b")]
    [InlineData("Q4_K.M+2", "q4_k.m+2")]           // every other character as typed
    public void AliasId_LowercasesAndJoinsTheWords(string alias, string id) => Assert.Equal(id, ModelNames.AliasId(alias));

    [Fact]
    public void Shown_TakesTheAlias_ElseTheShortId()
    {
        Assert.Equal("tiny-gemma", ModelNames.Shown("acme/gemma-4-e2b", "Tiny Gemma"));
        Assert.Equal("gemma-4-e2b", ModelNames.Shown("acme/gemma-4-e2b", ""));
        Assert.Equal("gemma-4-e2b", ModelNames.Shown("acme/gemma-4-e2b", "   "));
        Assert.Equal("gemma-4-e2b", ModelNames.Shown("acme/gemma-4-e2b", null));
        Assert.Equal("", ModelNames.Shown(null, null));
    }
}

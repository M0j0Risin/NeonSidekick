using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Llm;

using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// The built-in card table (2026-12-07, the user's asks and picks: sampling by <c>/reasoning</c>, with the cards' values): each family's id
/// spellings across servers, Qwen3.x never read as Qwen3, an unknown id with none, and every embedded model carded with the launch triple it
/// had before the table.
/// </summary>
public sealed class SamplingCardsTests
{
    [Theory]
    [InlineData("qwen/qwen3-8b", "Qwen3")]                     // LM Studio
    [InlineData("qwen3:8b", "Qwen3")]                          // Ollama
    [InlineData("Qwen/Qwen3-8B", "Qwen3")]                     // Hugging Face
    [InlineData("Qwen3-8B-Q4_K_M.gguf", "Qwen3")]              // a GGUF file name
    [InlineData(@"C:\models\Qwen3-30B-A3B-UD-Q4_K_XL.gguf", "Qwen3")]
    [InlineData("Qwen/Qwen3.5-27B", "Qwen3.5")]
    [InlineData("qwen3.6:35b", "Qwen3.6")]
    [InlineData("Qwen/Qwen3.6-35B-A3B", "Qwen3.6")]
    [InlineData("unsloth/Qwen3.8-27B-GGUF", "Qwen3.8")]
    [InlineData("HauhauCS/Qwen3.8-27B-Uncensored-HauhauCS-Aggressive", "Qwen3.8")]
    [InlineData("gemma4:e4b", "Gemma 4")]
    [InlineData("google/gemma-4-31B-it", "Gemma 4")]
    [InlineData("Gemma4-26B-A4B-Uncensored-HauhauCS-Balanced-Q4_K_P.gguf", "Gemma 4")]   // not a QAT build: Gemma 4's own values
    [InlineData("HauhauCS/Gemma4-12B-QAT-Uncensored-HauhauCS-Balanced", "Gemma 4")]   // its own card went with the uncensored builds (2026-12-12): Gemma 4's rule now
    [InlineData("unsloth/Muse-Glimmer-30B-GGUF", "Muse Glimmer")]
    [InlineData("unsloth/Qwen4-35B-A3B-GGUF", "Qwen4")]          // Qwen4's card (2026-12-13)
    [InlineData("qwen4-35b-a3b-q2", "Qwen4")]
    [InlineData("qwen3.6-35b-a3b-uncensored", "Qwen3.6")]       // still Qwen3.6's
    public void EachFamily_ReadsFromEveryServersSpelling(string id, string card) =>
        Assert.Equal(card, SamplingCards.For(id)?.Name);

    [Theory]
    [InlineData("mistral-7b")]
    [InlineData("qwen2.5-7b-instruct")]
    [InlineData("qwen3.10-coder")]   // no rule for it, and never Qwen3
    [InlineData("gemma-3-12b")]
    [InlineData("gpt-oss-20b")]      // its card names no sampling values, so no card
    [InlineData("")]
    [InlineData(null)]
    public void AnUnknownId_HasNoCard(string? id) => Assert.Null(SamplingCards.For(id));

    [Fact]
    public void TheCards_AreTheirModelCardsValues()
    {
        Assert.Equal((1.0, 0.95, 20, 0.0), Four(SamplingCards.Qwen38.Thinking));
        Assert.Equal((0.7, 0.8, 20, 0.0), Four(SamplingCards.Qwen38.NoThinking));
        Assert.Equal((1.0, 0.95, 20, 0.0), Four(SamplingCards.Qwen4.Thinking));   // Qwen/Qwen4-35B-A3B, read 2026-12-13
        Assert.Equal((0.7, 0.8, 20, 0.0), Four(SamplingCards.Qwen4.NoThinking));
        Assert.Equal((0.6, 0.95, 20, 0.0), Four(SamplingCards.Qwen3.Thinking));
        Assert.Equal((0.7, 0.8, 20, 0.0), Four(SamplingCards.Qwen3.NoThinking));
        Assert.Null(SamplingCards.ByName("HauhauCS Balanced"));   // gone with the uncensored builds (2026-12-12)
        Assert.Same(SamplingCards.Gemma4.Thinking, SamplingCards.Gemma4.NoThinking);   // one set, both modes
        Assert.Null(SamplingCards.Gemma4.Thinking.MinP);
        Assert.Null(SamplingCards.Qwen36.Thinking.PresencePenalty);                   // optional ranges, not carried
    }

    [Fact]
    public void EveryEmbeddedModel_HasACard_WhoseLaunchIsItsOldTriple()
    {
        foreach (var model in EmbeddedModelCatalog.Models)
        {
            Assert.NotNull(model.Card);
            Assert.Equal(model.Sampling, model.Card!.Launch);
            Assert.Same(model.Card, SamplingCards.For(model.Id));   // the catalog's own, never the name rules
        }

        Assert.Equal(new EmbeddedSampling(1.0, 0.95, 64), Card("gemma-4-12b").Launch);
        Assert.Equal(new EmbeddedSampling(1.0, 0.95, 64), Card("gemma-4-12b-qat-uncensored").Launch);   // a fixture on Gemma 4's card since 2026-12-12 (HauhauCS Balanced's 0.6/0.9/64 until its card left)
        Assert.Equal(new EmbeddedSampling(1.0, 0.95, 20), Card("qwen3.8-27b").Launch);
        Assert.Equal(new EmbeddedSampling(1.0, 0.95, 64), Card("muse-glimmer-30b").Launch);
        Assert.Equal("Muse Glimmer", Card("muse-glimmer-30b").Name);            // Gemma's triple, Muse's card
        Assert.Equal("Gemma 4", Card("gemma-4-26b-a4b-uncensored").Name);       // a HauhauCS Balanced build with Gemma's values
        Assert.Equal("Qwen3.6", Card("qwen3.6-35b-a3b-uncensored").Name);
    }

    /// <summary>#12: Qwen3's thinking-only and instruct or coder builds read their own one-set cards, ahead of the hybrid card.</summary>
    [Theory]
    [InlineData("Qwen/Qwen3-235B-A22B-Thinking-2507", "Qwen3 Thinking")]
    [InlineData("qwen3-30b-a3b-thinking-2507-q4_k_m.gguf", "Qwen3 Thinking")]
    [InlineData("Qwen/Qwen3-VL-8B-Thinking", "Qwen3 Thinking")]
    [InlineData("Qwen/Qwen3-30B-A3B-Instruct-2507", "Qwen3 Instruct")]
    [InlineData("qwen3-coder:30b", "Qwen3 Instruct")]
    [InlineData("Qwen/Qwen3-Next-80B-A3B-Instruct", "Qwen3 Instruct")]
    [InlineData("Qwen/Qwen3-VL-8B-Instruct", "Qwen3 Instruct")]
    [InlineData("Qwen/Qwen3-8B", "Qwen3")]                         // the hybrid stays the hybrid
    [InlineData("Qwen/Qwen3.6-35B-A3B-Instruct", "Qwen3.6")]      // a newer generation keeps its own card
    public void Qwen3Builds_ReadTheirOwnCard(string id, string card) => Assert.Equal(card, SamplingCards.For(id)?.Name);

    [Fact]
    public void Qwen3Builds_CardsHoldOneSet()
    {
        Assert.Equal((0.6, 0.95, 20, 0.0), Four(SamplingCards.Qwen3Thinking.NoThinking));
        Assert.Same(SamplingCards.Qwen3Thinking.Thinking, SamplingCards.Qwen3Thinking.NoThinking);
        Assert.Equal((0.7, 0.8, 20, 0.0), Four(SamplingCards.Qwen3Instruct.Thinking));
        Assert.Same(SamplingCards.Qwen3Instruct.Thinking, SamplingCards.Qwen3Instruct.NoThinking);
    }

    /// <summary>#61: an owner_ prefix (bartowski's file names) is read again from after its first underscore.</summary>
    [Theory]
    [InlineData("Qwen_Qwen3-8B-Q4_K_M.gguf", "Qwen3")]
    [InlineData("bartowski/google_gemma-4-31b-it-GGUF", "Gemma 4")]
    [InlineData("Qwen_Qwen3.6-35B-A3B-Q6_K_L.gguf", "Qwen3.6")]
    public void AnOwnerPrefix_IsReadPast(string id, string card) => Assert.Equal(card, SamplingCards.For(id)?.Name);

    [Fact]
    public void AnUnderscoreWithNoFamilyAfterIt_StillHasNoCard() => Assert.Null(SamplingCards.For("mistral_7b-instruct"));

    private static SamplingCard Card(string id) => EmbeddedModelCatalog.Find(id, FixtureCatalog.WithBuiltIns)!.Card!;   // the uncensored ids are fixtures since 2026-12-12

    private static (double?, double?, int?, double?) Four(Settings.LlmSamplingEntry set) => (set.Temperature, set.TopP, set.TopK, set.MinP);
}

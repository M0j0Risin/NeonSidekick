using NeonSidekick.App;
using NeonSidekick.Llm;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary><c>/sampling</c> on the screen (2026-09-28): the connected model's values set by the line, carried by the next turn; the completion.</summary>
public partial class ChatScreenTests
{
    [Fact]
    public async Task Sampling_TheLineSetsTheConnectedModels_AndTheNextTurnCarriesIt()
    {
        _settings.Update(d => d.TtsOutput = false);
        _chat.EnqueueText("One.");
        _chat.EnqueueText("Two.");
        PushLine("hi");
        PushLine("/sampling temperature 0.6");
        PushLine("/sampling top_k 20");
        PushLine("again");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Null(OpenAICompatibleChatClient.SamplingOf(_chat.Options[0]));
        var sampling = OpenAICompatibleChatClient.SamplingOf(_chat.Options[^1]);
        Assert.NotNull(sampling);
        Assert.Equal(0.6, sampling.Temperature);
        Assert.Equal(20, sampling.TopK);
        Assert.Equal(0.6f, _chat.Options[^1]!.Temperature);
        var entry = Assert.Single(_settings.Current.LlmSampling!);
        Assert.Equal(0.6, entry.Value.Temperature);
        Assert.Contains("Sampling for " + entry.Key + ": temperature 0.6", output);
    }

    /// <summary>
    /// Sampling by <c>/reasoning</c> (2026-12-07, the user's asks): a model the card table knows gets the card's no-thinking line under
    /// <c>none</c>, and after <c>/reasoning medium</c> (a session rebuild) its thinking line; a saved Thinking value then wins over the card.
    /// </summary>
    [Fact]
    public async Task Sampling_FollowsReasoning_TheCardByDefault_YourModeSetOverIt()
    {
        _http.Map("http://127.0.0.1:1234/v1/models", System.Net.HttpStatusCode.OK, Fakes.StubHttpMessageHandler.ModelsJson("qwen3-8b"));

        // The cards go to a local server alone (2026-12-08, review fix #13): this one answers /props as llama.cpp does.
        _http.Map("http://127.0.0.1:1234/props", System.Net.HttpStatusCode.OK, """{"default_generation_settings":{"n_ctx":8192,"params":{"temperature":0.8,"top_k":40}}}""");
        _settings.Update(d =>
        {
            d.TtsOutput = false;
            d.LlmModel = "qwen3-8b";
            d.LlmReasoning = "none";
            d.LlmSampling = new() { ["qwen3-8b"] = new() { Thinking = new() { TopK = 7 } } };
        });
        _chat.EnqueueText("One.");
        _chat.EnqueueText("Two.");
        PushLine("hi");
        PushLine("/reasoning medium");
        PushLine("again");
        PushLine("/exit");

        await RunAsync();

        var none = OpenAICompatibleChatClient.SamplingOf(_chat.Options[0])!;
        Assert.Equal((0.7, 0.8, 20, SamplingMode.NoThinking, "Qwen3"), (none.Temperature, none.TopP, none.TopK, none.Mode, none.Card));
        var thinking = OpenAICompatibleChatClient.SamplingOf(_chat.Options[^1])!;
        Assert.Equal((0.6, 0.95, 7, SamplingMode.Thinking), (thinking.Temperature, thinking.TopP, thinking.TopK, thinking.Mode));
    }

    [Fact]
    public void Sampling_CompletesTheFieldNames_ThenExtraAndClear()
    {
        var items = ChatScreen.ArgumentItems("/sampling", "", Sources());
        Assert.Equal([.. SamplingField.All.Select(f => f.Wire), SamplingText.ExtraWord, SamplingText.ClearWord, SamplingText.ThinkingWord, SamplingText.NoThinkingWord, SamplingText.CardWord, SamplingText.OffWord, SamplingText.OnWord], items.Select(i => i.Text));   // off and on (2026-11-27); the mode words and card (2026-12-07)
        Assert.Equal([new CompletionItem("top_p", "above 0, up to 1"), new CompletionItem("top_k", "a whole number from -1 to 100000")], ChatScreen.ArgumentItems("/sampling", "top", Sources()));

        // After a mode word (2026-12-07): the fields, extra and clear again, never off, on or card; then a field's clear.
        var set = ChatScreen.ArgumentItems("/sampling", "thinking ", Sources());
        Assert.Equal([.. SamplingField.All.Select(f => "thinking " + f.Wire), "thinking extra", "thinking clear"], set.Select(i => i.Text));
        Assert.Equal(SamplingText.ClearSetCompletionNote, set[^1].Note);
        Assert.Equal([new CompletionItem("nothinking top_k clear", SamplingText.ClearFieldCompletionNote)], ChatScreen.ArgumentItems("/sampling", "nothinking top_k ", Sources()));
    }
}

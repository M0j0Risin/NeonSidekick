using NeonSidekick.App;
using NeonSidekick.Llm;
using NeonSidekick.Tests.Fakes;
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

    /// <summary>
    /// 🌱 (2026-12-30, the user's idea) shows while a fixed seed is sent: not to a server that ignores sampling, nor to an OpenRouter model known not
    /// to take one.
    /// </summary>
    [Fact]
    public void TheSeedsRule_ShowsWhileASeedIsSent()
    {
        var sampling = new LlmSampling { Seed = 313 };
        static LlmEndpoint At(string url, string[]? parameters = null) => new(new Uri(url), "m", "k", "configured")
        {
            HostedFacts = parameters is null ? null : new Llm.Hosted.HostedModelFacts { Window = new ContextLength(1, "x"), Parameters = parameters.ToHashSet(StringComparer.Ordinal) },
        };
        var local = At("http://127.0.0.1:8080/v1");
        Assert.Equal("🌱 313", ChatScreen.SeedRuleText(local, sampling));
        Assert.Null(ChatScreen.SeedRuleText(local, LlmSampling.None));
        Assert.Null(ChatScreen.SeedRuleText(local, null));
        Assert.Null(ChatScreen.SeedRuleText(null, sampling));
        foreach (string url in new[] { "https://api.anthropic.com/v1", "https://api.openai.com/v1", "http://claude-code.localhost/v1", "https://generativelanguage.googleapis.com/v1beta/openai" })
        {
            Assert.Null(ChatScreen.SeedRuleText(At(url), sampling));
        }

        Assert.NotNull(ChatScreen.SeedRuleText(At("https://openrouter.ai/api/v1"), sampling));   // not known: it is sent, so shown
        Assert.NotNull(ChatScreen.SeedRuleText(At("https://openrouter.ai/api/v1", ["seed", "top_k"]), sampling));
        Assert.Null(ChatScreen.SeedRuleText(At("https://openrouter.ai/api/v1", ["top_k"]), sampling));
    }

    /// <summary>
    /// 🌱's double-click opens <c>/sampling</c> on the seed's row: at the idle line, over another pane (closed first), and over <c>/sampling</c> itself, however it
    /// was opened, it only closes. Clearing the seed, or switching the model's sampling off, takes the item away.
    /// </summary>
    [Fact]
    public async Task TheSeedsRule_ADoubleClick_OpensSamplingOnItsRow_AndOverItselfCloses()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Width = 120;
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null, () => 100);
        void Pair(ScriptedInput i, int y) { i.PushClick(116, y); i.PushClick(116, y); }
        void OverPane(ScriptedInput i)
        {
            var lines = Output.Split('\n');
            int top = Array.FindLastIndex(lines, l => l.EndsWith(ScreenPane.CloseGlyph, StringComparison.Ordinal));
            Pair(i, 100 + Array.FindIndex(lines, top, l => l.EndsWith("🌱 313 ─", StringComparison.Ordinal)) - top);
        }

        int mark = 0;
        var seen = new List<string>();
        void Take() { seen.Add(Output[mark..]); mark = Output.Length; }
        StepsWhenIdle(
            Line("/sampling seed 313"),
            i => { mark = Output.Length; Pair(i, 101); },
            i => { Take(); OverPane(i); },                       // over itself: closed
            i => { Take(); PushLine(i, "/sampling"); },          // as typed
            i => { Take(); OverPane(i); },                       // closed as well
            i => { Take(); PushLine(i, "/settings"); },
            i => { mark = Output.Length; OverPane(i); },          // over another: that one closed, the seed's row
            i => { Take(); i.Push(Keys.Escape); },
            Line("/sampling off"),
            i => { mark = Output.Length; PushLine(i, "/echo one"); },
            i => { Take(); PushLine(i, "/sampling on"); },
            i => { mark = Output.Length; PushLine(i, "/sampling seed clear"); },
            i => { Take(); PushLine(i, "/echo two"); },
            i => { Take(); PushLine(i, "/exit"); });

        string output = await RunAsync();

        Assert.Contains("🌱 313 ─", output);
        Assert.Contains("▸ seed", seen[0]);
        Assert.DoesNotContain("▸ ", seen[1]);
        Assert.Contains("▸ temperature", seen[2]);
        Assert.DoesNotContain("▸ ", seen[3]);
        Assert.Contains("▸ seed", seen[4]);
        Assert.DoesNotContain("🌱", seen[5]);
        Assert.Contains("🌱", seen[6]);
        Assert.DoesNotContain("🌱", seen[7]);
        Assert.DoesNotContain("› " + ChatScreen.SeedRowLine, output);
        Assert.Empty(_chat.Requests);
    }

    /// <summary>Under a reply 🌱 opens the pane over it, the reply running on.</summary>
    [Fact]
    public async Task TheSeedsRule_UnderAReply_OpensSamplingOnItsRow()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Width = 120;
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null, () => 100);
        _chat.EnqueueText("One ", "two.");
        int mark = 0;
        _chat.BeforeUpdate = async (n, ct) =>
        {
            if (n != 1)
            {
                return;
            }

            mark = Output.Length;
            var input = Scripted();
            for (int y = 101; y <= 103 && !Output[mark..].Contains("▸ seed", StringComparison.Ordinal); y++)
            {
                input.PushClick(116, y);
                input.PushClick(116, y);
                await UntilAsync(() => input.Queued == 0, ct);
            }

            await UntilAsync(() => Output[mark..].Contains("▸ seed", StringComparison.Ordinal), ct);
            input.Push(Keys.Escape);
            await UntilAsync(() => input.Queued == 0, ct);
        };
        LinesWhenIdle("/sampling seed 313", "hi", "/exit");

        string output = await RunAsync();

        Assert.Contains("▸ seed", output[mark..]);
        Assert.Single(_chat.Requests);
        Assert.Equal(313, _chat.Options[0]!.Seed);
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

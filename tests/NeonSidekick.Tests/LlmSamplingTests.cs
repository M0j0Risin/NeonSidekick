using System.Net;
using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Anthropic;
using NeonSidekick.Settings;
using NeonSidekick.Speech;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using Spectre.Console;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

/// <summary>
/// Sampling overrides per model (2026-09-28, the user's ask): the resolution (model, then <c>*</c>, then the server's),
/// the parsing and its refusals, the wire (the standard fields through the adapter, top_k, min_p, the repetition penalty
/// under both names and the extra body raw, <c>chat_template_kwargs</c> merged), the variable, the assistant's requests,
/// the Anthropic API left alone, and the <c>/sampling</c> pane.
/// </summary>
public sealed class LlmSamplingTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    /// <summary>A profile with these entries and the card table aside (2026-12-07: <c>qwen3</c> has a card), so a fact reads the entries alone; the card facts turn it on.</summary>
    private static AppSettingsData With(params (string Key, LlmSamplingEntry Entry)[] entries) => new()
    {
        LlmSampling = entries.ToDictionary(e => e.Key, e => e.Entry, StringComparer.Ordinal),
        LlmSamplingCards = false,
    };

    // ── Resolution ──────────────────────────────────────────────────────────

    [Fact]
    public void Resolve_NothingSaved_IsNone()
    {
        Assert.Same(LlmSampling.None, LlmSampling.Resolve(new AppSettingsData(), "mistral-7b", local: true));   // no card for it (2026-12-07)
        Assert.Same(LlmSampling.None, LlmSampling.Resolve(new AppSettingsData { LlmSamplingCards = false }, "qwen3", local: true));
        Assert.True(LlmSampling.None.IsEmpty);
        Assert.False(LlmSampling.None.HasRawFields);
        Assert.Same(LlmSampling.None, LlmSampling.Resolve(With(("gemma", new() { Temperature = 1 })), "qwen3", local: true));   // another model's entry says nothing here
    }

    [Fact]
    public void Resolve_TheModelsValue_ThenAnyModels_FieldByField_IgnoringCase()
    {
        var data = With(
            ("Qwen3-8B", new() { Temperature = 0.6, TopK = 20, Extra = new() { ["typical_p"] = Json("0.9"), ["seed"] = Json("1") } }),
            ("*", new() { Temperature = 0.7, MinP = 0.05, Extra = new() { ["seed"] = Json("42"), ["mirostat"] = Json("0") } }));

        var sampling = LlmSampling.Resolve(data, "qwen3-8b", local: true);
        Assert.Equal(0.6, sampling.Temperature);   // the model's own wins
        Assert.Equal(20, sampling.TopK);
        Assert.Equal(0.05, sampling.MinP);         // inherited from *
        Assert.Null(sampling.TopP);                // nobody set it: the server's
        Assert.Equal(1, sampling.Extra["seed"].GetInt32());   // the model's key wins
        Assert.Equal(0.9, sampling.Extra["typical_p"].GetDouble());
        Assert.Equal(0, sampling.Extra["mirostat"].GetInt32());

        var other = LlmSampling.Resolve(data, "gemma-3", local: true);
        Assert.Equal(0.7, other.Temperature);
        Assert.Null(other.TopK);
        Assert.Equal(42, other.Extra["seed"].GetInt32());
    }

    [Fact]
    public void Resolve_AHandEditedValueOutOfRange_IsSkipped_NeverClamped()
    {
        var data = With(
            ("m", new() { Temperature = 9, TopP = 0, Extra = new() { ["messages"] = Json("[]"), ["ok"] = Json("true") } }),
            ("*", new() { Temperature = 0.8 }));

        var sampling = LlmSampling.Resolve(data, "m", local: true);
        Assert.Equal(0.8, sampling.Temperature);   // the model's 9 is refused, so * stands
        Assert.Null(sampling.TopP);                // 0 is not above 0
        Assert.False(sampling.Extra.ContainsKey("messages"));
        Assert.True(sampling.Extra.ContainsKey("ok"));
    }

    [Fact]
    public void Describe_ListsTheSetFields_InWireNames_ExtraByName()
    {
        var sampling = LlmSampling.Resolve(With(("m", new() { Temperature = 0.6, TopK = 20, RepetitionPenalty = 1.05, Extra = new() { ["typical_p"] = Json("0.9") } })), "m", local: true);
        Assert.Equal("temperature 0.6 · top_k 20 · repetition_penalty 1.05 · typical_p", sampling.Describe());
        Assert.Equal("Sampling (no thinking): temperature 0.6 · top_k 20 · repetition_penalty 1.05 · typical_p", LlmSession.SamplingLogLine(sampling));   // the mode since 2026-12-07 (reasoning none by default)
        Assert.Equal("", LlmSampling.None.Describe());
    }

    // ── Fields and parsing ──────────────────────────────────────────────────

    [Fact]
    public void Fields_AreTheSevenInThePanesOrder_WithTheirRanges()
    {
        Assert.Equal(["temperature", "top_p", "top_k", "min_p", "presence_penalty", "frequency_penalty", "repetition_penalty"], SamplingField.All.Select(f => f.Wire));
        Assert.Equal("0 to 5", SamplingField.For(SamplingKey.Temperature).RangeText);
        Assert.Equal("above 0, up to 1", SamplingField.For(SamplingKey.TopP).RangeText);
        Assert.Equal("a whole number from -1 to 100000", SamplingField.For(SamplingKey.TopK).RangeText);
        Assert.Equal("-2 to 2", SamplingField.For(SamplingKey.PresencePenalty).RangeText);
        Assert.Same(SamplingField.For(SamplingKey.RepetitionPenalty), SamplingField.ByWire("REPEAT_PENALTY"));   // llama.cpp's name reads as the field
        Assert.Null(SamplingField.ByWire("typical_p"));

        var topK = SamplingField.For(SamplingKey.TopK);
        Assert.True(topK.TryParse("-1", out _));
        Assert.False(topK.TryParse("2.5", out _));
        Assert.True(SamplingField.For(SamplingKey.Temperature).TryParse("0.6", out double t));
        Assert.Equal(0.6, t);
        Assert.False(SamplingField.For(SamplingKey.Temperature).TryParse("0,6", out _));   // invariant culture only
        Assert.False(SamplingField.For(SamplingKey.MinP).TryParse("NaN", out _));
    }

    [Fact]
    public void TryParseEntry_NamedFieldsInRange_TheRestIsTheExtraBody()
    {
        Assert.True(LlmSampling.TryParseEntry("""{"temperature":0.6,"top_k":20,"repeat_penalty":1.1,"top_p":null,"typical_p":0.9}""", out var entry, out _));
        Assert.Equal(0.6, entry.Temperature);
        Assert.Equal(20, entry.TopK);
        Assert.Equal(1.1, entry.RepetitionPenalty);
        Assert.Null(entry.TopP);
        Assert.Equal(0.9, entry.Extra!["typical_p"].GetDouble());

        Assert.False(LlmSampling.TryParseEntry("""{"temperature":7}""", out _, out string range));
        Assert.Equal("temperature must be 0 to 5", range);
        Assert.False(LlmSampling.TryParseEntry("""{"top_k":"20"}""", out _, out _));
        Assert.False(LlmSampling.TryParseEntry("""{"stream":false}""", out _, out string reserved));
        Assert.Equal("stream " + LlmSampling.ReservedProblem, reserved);
        Assert.False(LlmSampling.TryParseEntry("[1]", out _, out string array));
        Assert.Equal(LlmSampling.NotAnObject, array);
        Assert.False(LlmSampling.TryParseEntry("{nope", out _, out string broken));
        Assert.StartsWith("is not JSON", broken, StringComparison.Ordinal);
    }

    [Fact]
    public void TryParseExtra_RefusesANamedField_AReservedOne_AndKwargsThatAreNoObject()
    {
        Assert.True(LlmSampling.TryParseExtra("""{"dry_multiplier":0.8,"chat_template_kwargs":{"thinking_budget":512}}""", out var extra, out _));
        Assert.Equal(2, extra!.Count);
        Assert.True(LlmSampling.TryParseExtra("{}", out var none, out _));
        Assert.Null(none);

        Assert.False(LlmSampling.TryParseExtra("""{"temperature":0.5}""", out _, out string named));
        Assert.Equal("temperature is a named field: set temperature itself", named);
        Assert.False(LlmSampling.TryParseExtra("""{"model":"x"}""", out _, out _));
        Assert.False(LlmSampling.TryParseExtra("""{"chat_template_kwargs":true}""", out _, out string kwargs));
        Assert.Equal("chat_template_kwargs " + LlmSampling.TemplateKwargsNotObject, kwargs);
    }

    // ── The wire ────────────────────────────────────────────────────────────

    private static async Task<JsonElement> BodyFor(ChatOptions options)
    {
        var stub = new StubHttpMessageHandler().Map("http://127.0.0.1:1234/v1/chat/completions", HttpStatusCode.OK, StubHttpMessageHandler.CompletionJson("pong", "my-model"));
        using var http = new HttpClient(stub);
        using var client = new OpenAICompatibleChatClient(new LlmEndpoint(new Uri("http://127.0.0.1:1234"), "my-model", "k", "test"), TimeSpan.FromSeconds(5), http);
        await client.GetResponseAsync([new ChatMessage(ChatRole.User, "ping")], options);
        string body = Assert.Single(stub.Requests).Body!;
        Assert.DoesNotContain("neonsidekick.", body);   // the keys never reach the server
        return Json(body);
    }

    private static ChatOptions Options(LlmSampling sampling, ReasoningEffort? effort = null)
    {
        var options = new ChatOptions { Reasoning = effort is { } e ? new ReasoningOptions { Effort = e } : null };
        sampling.ApplyTo(options);
        return options;
    }

    [Fact]
    public async Task EveryField_ReachesTheBody_TheRepetitionPenaltyUnderBothNames()
    {
        var sampling = new LlmSampling { Temperature = 0.6, TopP = 0.95, TopK = 20, MinP = 0.05, PresencePenalty = 0.5, FrequencyPenalty = -0.25, RepetitionPenalty = 1.05 };
        var body = await BodyFor(Options(sampling));

        Assert.Equal(0.6, body.GetProperty("temperature").GetDouble(), 5);
        Assert.Equal(0.95, body.GetProperty("top_p").GetDouble(), 5);
        Assert.Equal(0.5, body.GetProperty("presence_penalty").GetDouble(), 5);
        Assert.Equal(-0.25, body.GetProperty("frequency_penalty").GetDouble(), 5);
        Assert.Equal(20, body.GetProperty("top_k").GetInt32());
        Assert.Equal(0.05, body.GetProperty("min_p").GetDouble());
        Assert.Equal(1.05, body.GetProperty("repetition_penalty").GetDouble());
        Assert.Equal(1.05, body.GetProperty("repeat_penalty").GetDouble());
        Assert.Equal(1, body.EnumerateObject().Count(p => p.Name == "top_k"));   // the adapter writes no top_k of its own
        Assert.False(body.TryGetProperty("chat_template_kwargs", out _));
        Assert.Equal("ping", body.GetProperty("messages")[0].GetProperty("content").GetString());
    }

    [Fact]
    public async Task TheStandardFieldsAlone_NeedNoRawFields()
    {
        var sampling = new LlmSampling { Temperature = 0.2 };
        var options = Options(sampling);
        Assert.Null(OpenAICompatibleChatClient.WithRawFields(options)!.RawRepresentationFactory);

        var body = await BodyFor(options);
        Assert.Equal(0.2, body.GetProperty("temperature").GetDouble(), 5);
        Assert.False(body.TryGetProperty("top_k", out _));
        Assert.False(body.TryGetProperty("repeat_penalty", out _));
    }

    [Fact]
    public async Task TheExtraBody_GoesOutAsItIs_ItsKwargsMergedUnderTheAppsSwitches()
    {
        var sampling = new LlmSampling
        {
            Extra = new Dictionary<string, JsonElement>
            {
                ["dry_multiplier"] = Json("0.8"),
                ["stop"] = Json("""["</s>"]"""),
                ["chat_template_kwargs"] = Json("""{"thinking_budget":512,"enable_thinking":true}"""),
            },
        };
        var body = await BodyFor(Options(sampling, ReasoningEffort.None));

        Assert.Equal(0.8, body.GetProperty("dry_multiplier").GetDouble());
        Assert.Equal("</s>", body.GetProperty("stop")[0].GetString());
        var kwargs = body.GetProperty("chat_template_kwargs");
        Assert.Equal(512, kwargs.GetProperty("thinking_budget").GetInt32());
        Assert.False(kwargs.GetProperty("enable_thinking").GetBoolean());   // reasoning none wins over the extra body's switch
        Assert.Equal(2, kwargs.EnumerateObject().Count());
        Assert.Equal("none", body.GetProperty("reasoning_effort").GetString());
    }

    [Fact]
    public void RawFieldsJson_WithoutSampling_IsTheTemplateSwitchesAlone()
    {
        Assert.Equal("""{"chat_template_kwargs":{"enable_thinking":false}}""", System.Text.Encoding.UTF8.GetString(OpenAICompatibleChatClient.RawFieldsJson(true, false, null)));
        Assert.Equal("{}", System.Text.Encoding.UTF8.GetString(OpenAICompatibleChatClient.RawFieldsJson(false, false, LlmSampling.None)));
    }

    [Fact]
    public void ApplyTo_None_LeavesTheOptionsAlone()
    {
        var options = new ChatOptions();
        LlmSampling.None.ApplyTo(options);
        Assert.Null(options.AdditionalProperties);
        Assert.Null(options.Temperature);
    }

    [Fact]
    public void TheClaudeApi_IsNotAffected()
    {
        var options = Options(new LlmSampling { Temperature = 0.3, TopK = 5, Extra = new Dictionary<string, JsonElement> { ["typical_p"] = Json("0.9") } });
        string json = System.Text.Encoding.UTF8.GetString(AnthropicRequest.Write([new ChatMessage(ChatRole.User, "hi")], options, "claude-sonnet-5", 4096, false).ToArray());
        Assert.DoesNotContain("temperature", json);
        Assert.DoesNotContain("top_k", json);
        Assert.DoesNotContain("typical_p", json);
    }

    // ── The assistant ───────────────────────────────────────────────────────

    [Fact]
    public async Task EveryRequestOfTheAssistant_CarriesItsSampling()
    {
        var client = new FakeChatClient();
        var assistant = new Assistant(client, new ConversationHistory("sys"), new LlmTimeouts(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)));
        client.Enqueue(FakeChatClient.Text("one"));
        await foreach (var _ in assistant.RunTurnAsync("q")) { }
        Assert.Null(client.Options[^1]!.Temperature);

        var sampling = new LlmSampling { Temperature = 0.4, MinP = 0.1 };
        assistant.Sampling = sampling;
        client.Enqueue(FakeChatClient.Text("two"));
        await foreach (var _ in assistant.RunTurnAsync("q2")) { }
        Assert.Equal(0.4f, client.Options[^1]!.Temperature);
        Assert.Same(sampling, OpenAICompatibleChatClient.SamplingOf(client.Options[^1]));

        client.Enqueue(FakeChatClient.Text("side"));
        await assistant.RequestAsync([new ChatMessage(ChatRole.User, "go")], [], ReasoningEffort.None, CancellationToken.None);
        Assert.Same(sampling, OpenAICompatibleChatClient.SamplingOf(client.Options[^1]));

        client.Enqueue(FakeChatClient.Text("A summary."));
        await assistant.SummarizeAsync([new ChatMessage(ChatRole.User, "long talk")], null, CancellationToken.None);
        Assert.Same(sampling, OpenAICompatibleChatClient.SamplingOf(client.Options[^1]));
    }

    /// <summary>
    /// #38: a request sent with thinking off (a side request with effort None, a summary) carries the No thinking sampling the resolve
    /// put beside the turn's Thinking one; a request that thinks keeps the turn's.
    /// </summary>
    [Fact]
    public async Task ARequestWithThinkingOff_CarriesTheNoThinkingSampling()
    {
        var sampling = LlmSampling.Resolve(new AppSettingsData { LlmReasoning = "medium" }, "qwen3-8b", local: true);
        Assert.Equal(SamplingMode.Thinking, sampling.Mode);
        var side = Assert.IsType<LlmSampling>(sampling.WhenNoThinking);
        Assert.Equal((SamplingMode.NoThinking, 0.7), (side.Mode, side.Temperature));
        Assert.Null(LlmSampling.Resolve(new AppSettingsData { LlmReasoning = "none" }, "qwen3-8b", local: true).WhenNoThinking);   // already No thinking's
        Assert.Same(LlmSampling.None, LlmSampling.Resolve(new AppSettingsData { LlmReasoning = "medium" }, "mistral-7b", local: true));

        var client = new FakeChatClient();
        var assistant = new Assistant(client, new ConversationHistory("sys"), new LlmTimeouts(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10))) { Sampling = sampling };

        client.Enqueue(FakeChatClient.Text("side"));
        await assistant.RequestAsync([new ChatMessage(ChatRole.User, "go")], [], ReasoningEffort.None, CancellationToken.None);
        Assert.Same(side, OpenAICompatibleChatClient.SamplingOf(client.Options[^1]));

        client.Enqueue(FakeChatClient.Text("thinking side"));
        await assistant.RequestAsync([new ChatMessage(ChatRole.User, "go")], [], ReasoningEffort.Medium, CancellationToken.None);
        Assert.Same(sampling, OpenAICompatibleChatClient.SamplingOf(client.Options[^1]));

        client.Enqueue(FakeChatClient.Text("A summary."));
        await assistant.SummarizeAsync([new ChatMessage(ChatRole.User, "long talk")], null, CancellationToken.None);
        Assert.Same(side, OpenAICompatibleChatClient.SamplingOf(client.Options[^1]));
    }

    /// <summary>#13: the cards only on a local server; elsewhere only your own values go out.</summary>
    [Fact]
    public void TheCards_ApplyOnlyOnALocalServer()
    {
        var plain = new AppSettingsData { LlmReasoning = "low" };
        Assert.Equal(0.6, LlmSampling.Resolve(plain, "qwen3-8b", local: true).Temperature);
        Assert.Same(LlmSampling.None, LlmSampling.Resolve(plain, "qwen3-8b", local: false));

        var own = Carded("low", ("qwen3-8b", new() { Temperature = 0.3 }));
        var hosted = LlmSampling.Resolve(own, "qwen3-8b", local: false);
        Assert.Equal(0.3, hosted.Temperature);
        Assert.Null(hosted.TopK);            // the card's top_k not sent
        Assert.Null(hosted.Card);

        Assert.True(LlmSession.CardsApplyTo(EmbeddedLlm.EmbeddedEndpoint.BaseUrl, llamaCpp: false));
        Assert.True(LlmSession.CardsApplyTo(Docker.DockerEndpoint.BaseUrl("vllm_qwen"), llamaCpp: false));
        Assert.True(LlmSession.CardsApplyTo(new Uri("http://127.0.0.1:8080/v1"), llamaCpp: true));
        Assert.False(LlmSession.CardsApplyTo(new Uri("http://127.0.0.1:1234/v1"), llamaCpp: false));       // LM Studio, Ollama, vLLM by hand
        Assert.False(LlmSession.CardsApplyTo(new Uri("https://api.openai.com/v1"), llamaCpp: true));       // hosted, whatever it says
        Assert.False(LlmSession.CardsApplyTo(null, llamaCpp: true));
    }

    /// <summary>#13 on the pane: a card the server won't get says so, and its values aren't shown as sent.</summary>
    [Fact]
    public void ThePane_ACardOnAServerThatTakesNone_SaysLocalServersOnly()
    {
        var view = new SamplingMenu.View(SamplingMode.Thinking, "medium", Cards: true, Local: false);
        Assert.Equal("Card: Qwen3, not sent: local servers only.", SamplingText.CardCaption(SamplingCards.Qwen3, SamplingMode.Thinking, on: true, local: false));
        Assert.Equal("Card: Qwen3, off in Settings.", SamplingText.CardCaption(SamplingCards.Qwen3, SamplingMode.Thinking, on: false, local: false));
        var rows = SamplingMenu.Rows(null, "qwen3-8b", null, SamplingMode.Both, view).Select(Markup.Remove).ToList();
        Assert.DoesNotContain(rows, r => r.Contains(SamplingText.FromCard, StringComparison.Ordinal));
        Assert.Contains(SamplingMenu.Rows(null, "qwen3-8b", null, SamplingMode.Both, view with { Local = true }).Select(Markup.Remove), r => r.Contains(SamplingText.FromCard, StringComparison.Ordinal));
    }

    /// <summary>#41: clearing the sampling to nothing logs the server's defaults once; nothing to nothing logs nothing.</summary>
    [Fact]
    public void ClearingTheSampling_LogsTheServersDefaults()
    {
        var lines = new List<string>();
        void Seen(Diagnostics.DiagnosticEvent e) => lines.Add(e.Message);
        Diagnostics.DiagnosticLog.Emitted += Seen;
        try
        {
            LlmSession.LogSamplingChange(new LlmSampling { Temperature = 0.4 }, LlmSampling.None);
            LlmSession.LogSamplingChange(LlmSampling.None, LlmSampling.None);
            LlmSession.LogSamplingChange(null, LlmSampling.None);
        }
        finally
        {
            Diagnostics.DiagnosticLog.Emitted -= Seen;
        }

        Assert.Equal([LlmSession.SamplingClearedLogLine], lines.Where(l => l.StartsWith("Sampling", StringComparison.Ordinal)));
        Assert.Equal("Sampling: the server's defaults", LlmSession.SamplingClearedLogLine);
    }

    /// <summary>#39: on Both the mode set in force's extra body shows, marked, beside Both's own or alone.</summary>
    [Fact]
    public void TheExtraRow_OnBoth_ShowsTheModeSetInForce()
    {
        var entry = new LlmSamplingEntry { Thinking = new() { Extra = new() { ["seed"] = Json("7") } } };
        Assert.Equal("{\"seed\":7} " + SamplingText.FromSet(SamplingMode.Thinking), SamplingText.ExtraValue(entry, null, anyTab: false, SamplingMode.Both, SamplingMode.Thinking));
        Assert.Equal("(none)", SamplingText.ExtraValue(entry, null, anyTab: false, SamplingMode.Both, SamplingMode.NoThinking));

        entry.Extra = new() { ["typical_p"] = Json("0.9") };
        Assert.Equal("{\"typical_p\":0.9} · {\"seed\":7} (from Thinking)", SamplingText.ExtraValue(entry, null, anyTab: false, SamplingMode.Both, SamplingMode.Thinking));
        Assert.Equal("{\"seed\":7}", SamplingText.ExtraValue(entry, null, anyTab: false, SamplingMode.Thinking, SamplingMode.Thinking));
    }

    /// <summary>#40: Hugging Face's plan lists only the values Apply writes, and the mode sets that keep winning over them.</summary>
    [Fact]
    public void PlanCard_HuggingFace_ListsOnlyWhatItWrites_AndTheSetsThatStillWin()
    {
        var server = new ServerSampling(new Dictionary<SamplingKey, double> { [SamplingKey.Temperature] = 0.6, [SamplingKey.TopP] = 7 }, ServerSamplingSource.HuggingFace, "Qwen/Qwen3-8B");
        var entry = new LlmSamplingEntry { Temperature = 1.0, TopP = 0.5, Thinking = new() { Temperature = 0.9 } };

        var plan = SamplingMenu.PlanCard(entry, null, server)!;

        Assert.Equal([SamplingText.CardChange(SamplingMode.Both, "temperature", 1.0, 0.6)], plan.Changes);   // top_p 7 is out of range: never written, never listed
        Assert.Equal([SamplingText.SetShadows(SamplingMode.Thinking, "temperature", 0.9)], plan.Shadowed);
        Assert.Equal("Thinking's temperature 0.9 still applies there over Both's", plan.Shadowed[0]);
        plan.Apply(entry);
        Assert.Equal((0.6, 0.5), (entry.Temperature, entry.TopP));
    }

    // ── The variable ────────────────────────────────────────────────────────

    [Fact]
    public void TheVariable_OverlaysEveryEntryAndAnyModel_TheSavedRestKept()
    {
        var env = new EnvironmentOverrides(name => name == EnvironmentOverrides.LlmSamplingVariable ? """{"temperature":0.2,"seed":7}""" : null);
        var saved = With(("qwen3", new() { Temperature = 0.6, TopK = 20 }));

        var effective = env.ApplyTo(saved);
        Assert.Equal(0.2, LlmSampling.Resolve(effective, "qwen3", local: true).Temperature);
        Assert.Equal(20, LlmSampling.Resolve(effective, "qwen3", local: true).TopK);
        Assert.Equal(0.2, LlmSampling.Resolve(effective, "anything", local: true).Temperature);
        Assert.Equal(7, LlmSampling.Resolve(effective, "anything", local: true).Extra["seed"].GetInt32());
        Assert.Equal(0.6, saved.LlmSampling!["qwen3"].Temperature);   // the saved snapshot is not touched
        Assert.Contains(EnvironmentOverrides.LlmSamplingVariable, env.ActiveVariables());

        var bad = new EnvironmentOverrides(name => name == EnvironmentOverrides.LlmSamplingVariable ? """{"temperature":99}""" : null);
        Assert.Null(bad.LlmSampling);
        Assert.Empty(bad.ActiveVariables());
        Assert.Null(bad.ApplyTo(new AppSettingsData()).LlmSampling);
    }

    // ── The data and the pane ───────────────────────────────────────────────

    [Fact]
    public void Mutate_ReusesTheStoredSpelling_AndDropsAnEntryThatSaysNothing()
    {
        var data = With(("Qwen3", new() { Temperature = 0.6 }));
        SamplingMenu.Mutate(data, "qwen3", e => e.TopK = 20);
        Assert.Equal(["Qwen3"], data.LlmSampling!.Keys);
        Assert.Equal(20, data.LlmSampling["Qwen3"].TopK);

        SamplingMenu.Mutate(data, "QWEN3", e => { e.Temperature = null; e.TopK = null; });
        Assert.Null(data.LlmSampling);
    }

    [Fact]
    public void Copy_IsDeep()
    {
        var source = With(("m", new() { Temperature = 0.5, Extra = new() { ["a"] = Json("1") } }));
        var copy = AppSettings.Copy(source);
        copy.LlmSampling!["m"].Temperature = 1;
        copy.LlmSampling["m"].Extra!["b"] = Json("2");
        Assert.Equal(0.5, source.LlmSampling!["m"].Temperature);
        Assert.Single(source.LlmSampling["m"].Extra!);
    }

    [Fact]
    public void TabKeys_TheConnectedModelFirst_ThenAnyModel_ThenTheRestAToZ()
    {
        var map = With(("zeta", new() { TopK = 1 }), ("*", new() { TopK = 2 }), ("Alpha", new() { TopK = 3 }), ("qwen3", new() { TopK = 4 })).LlmSampling;
        Assert.Equal(["qwen3", "*", "Alpha", "zeta"], SamplingMenu.TabKeys(map, "QWEN3"));
        Assert.Equal(["new-model", "*", "Alpha", "qwen3", "zeta"], SamplingMenu.TabKeys(map, "new-model"));
        Assert.Equal(["*"], SamplingMenu.TabKeys(null, null));
        Assert.Equal(SamplingText.AnyModelTabTitle, SamplingText.TabTitle("*"));
    }

    [Fact]
    public void Summary_NamesTheModelsWithOverrides_AnyModelFirst()
    {
        Assert.Equal(SamplingText.ServerDefaults, SamplingText.Summary(null));
        Assert.Equal("*, gemma, qwen3", SamplingText.Summary(With(("qwen3", new() { TopK = 1 }), ("gemma", new() { TopK = 1 }), ("*", new() { TopK = 1 }), ("empty", new())).LlmSampling));
        Assert.Equal("*, gemma, qwen3", SettingsMenu.FieldValue(SettingsField.LlmSampling, With(("qwen3", new() { TopK = 1 }), ("gemma", new() { TopK = 1 }), ("*", new() { TopK = 1 })), ""));
        Assert.Equal("LLM sampling", SettingsMenu.FieldName(SettingsField.LlmSampling));
        Assert.Contains(SettingsField.LlmSampling, SettingsMenu.TabFields[(int)SettingsTab.SelfHosted]);   // the Http tab since 2026-10-10, the LLM tab before
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.LlmSampling));
    }

    [Fact]
    public void Lines_ShowOwnInheritedAndDefaultValues()
    {
        var map = With(("mistral", new() { Temperature = 0.6 }), ("*", new() { Temperature = 0.7, TopP = 0.9, Extra = new() { ["seed"] = Json("1") } })).LlmSampling;
        var lines = SamplingMenu.Lines(map, "mistral").ToList();
        int w = SamplingText.LabelWidth;
        Assert.Equal("mistral", lines[0]);
        Assert.Equal("  " + "temperature".PadRight(w) + "0.6", lines[1]);
        Assert.Equal("  " + "top_p".PadRight(w) + "0.9 (from *)", lines[2]);
        Assert.Equal("  " + "top_k".PadRight(w) + SamplingText.ServerDefault, lines[3]);
        Assert.Equal("  " + SamplingText.ExtraRowName.PadRight(w) + """{"seed":1} (from *)""", lines[8]);
        Assert.Equal(SamplingText.AnyModelTabTitle, lines[9]);
        Assert.Equal("  " + "temperature".PadRight(w) + "0.7", lines[10]);
    }

    // ── The pane, scripted ──────────────────────────────────────────────────

    private sealed class Rig : IDisposable
    {
        public readonly TestConsole Console = new TestConsole().Interactive();
        public readonly AppSettings Settings;
        public readonly SpeechSession Speech;
        public readonly ScreenPane Pane;
        public readonly SamplingMenu Menu;
        public int Refreshed;

        public Rig(string dir, LlmEndpoint? endpoint, string? overriddenBy = null)
        {
            Console.Profile.Width = 120;
            Console.Profile.Height = 40;
            Settings = new AppSettings(dir);
            Speech = new SpeechSession(_ => new FakeSynthesizer(), _ => new FakeAudioPlayback(), new ModelStore(Path.Combine(dir, "models"), new HttpClient(new StubHttpMessageHandler())));
            Pane = new ScreenPane(Console, new ScreenGeometry(() => null), new ManualTimeProvider()) { Hint = () => "idle" };
            var keys = new KeySource(Console.Input, TimeSpan.FromMilliseconds(1));
            var menuPane = new MenuPane(Pane, keys);
            var input = new InputLine(Pane, keys);
            var settings = new SettingsMenu(new ConsoleWithInput(Pane, keys), Settings, _ => null, input, new TranscriptRenderer(Pane), Speech, menuPane, _ => null);
            Menu = new SamplingMenu(Settings, settings, new TranscriptRenderer(Pane), menuPane, input, () => endpoint, () => overriddenBy, () => Refreshed++);
            Pane.Show();
        }

        public void Push(params ConsoleKeyInfo[] keys)
        {
            foreach (var key in keys)
            {
                Console.Input.PushKey(key);
            }
        }

        public void Type(string text)
        {
            foreach (char c in text)
            {
                Push(Keys.Char(c));
            }
        }

        public void Dispose()
        {
            Pane.Dispose();
            Speech.Dispose();
            Settings.Dispose();
            Console.Dispose();
        }
    }

    private static readonly LlmEndpoint Qwen = new(new Uri("http://127.0.0.1:8000/v1"), "mistral-7b", "k", "configured");

    [Fact]
    public async Task OnThePane_EnterTypesAValue_ForTheConnectedModel_ABadOneRefused_BlankClears()
    {
        using var rig = new Rig(_dir, Qwen);
        rig.Push(Keys.Enter);                  // temperature, empty
        rig.Type("9");
        rig.Push(Keys.Enter);                  // refused
        rig.Push(Keys.Enter);
        rig.Type("0.6");
        rig.Push(Keys.Enter);                  // saved
        rig.Push(Keys.Down, Keys.Down, Keys.Enter);
        rig.Type("20");
        rig.Push(Keys.Enter);                  // top_k
        rig.Push(Keys.Up, Keys.Up, Keys.Enter, Keys.Backspace, Keys.Backspace, Keys.Backspace, Keys.Enter);   // temperature blank: cleared
        rig.Push(Keys.Escape);

        await rig.Menu.ShowAsync(CancellationToken.None);

        var entry = Assert.Single(rig.Settings.Current.LlmSampling!);
        Assert.Equal("mistral-7b", entry.Key);
        Assert.Null(entry.Value.Temperature);
        Assert.Equal(20, entry.Value.TopK);
        Assert.Contains(SamplingText.RangeError(SamplingField.For(SamplingKey.Temperature), SamplingText.ServerDefault), rig.Console.Output);
        Assert.Contains(SamplingText.SavedNotice("mistral-7b", "temperature", "0.6"), rig.Console.Output);
        Assert.Contains(SamplingText.ClearedNotice("mistral-7b", "temperature"), rig.Console.Output);
        Assert.Equal(3, rig.Refreshed);
    }

    [Fact]
    public async Task OnThePane_TheAnyModelTab_AndTheExtraBody_AndClearAfterAYes()
    {
        using var rig = new Rig(_dir, Qwen);
        rig.Push(Keys.Tab);                                        // any model (*): Tab, since → walks the sub-tabs (2026-12-07)
        for (int i = 0; i < SamplingMenu.ExtraRow; i++)
        {
            rig.Push(Keys.Down);
        }

        rig.Push(Keys.Enter);
        rig.Type("""{"model":"x"}""");
        rig.Push(Keys.Enter);                                      // refused: reserved
        rig.Push(Keys.Enter);
        rig.Type("""{"seed":7}""");
        rig.Push(Keys.Enter);                                      // saved
        rig.Push(Keys.Down, Keys.Down, Keys.Enter, Keys.Char('y'), Keys.Enter);   // past the turn-off row: clear, yes
        rig.Push(Keys.Escape);

        await rig.Menu.ShowAsync(CancellationToken.None);

        Assert.Null(rig.Settings.Current.LlmSampling);
        Assert.Contains(SamplingText.SavedNotice("*", SamplingText.ExtraRowName, """{"seed":7}"""), rig.Console.Output);
        Assert.Contains(SamplingText.ClearedAllNotice("*"), rig.Console.Output);
        Assert.Contains(SamplingText.AnyModelTabTitle, rig.Console.Output);
    }

    [Fact]
    public void Quick_SetsTheConnectedModels_ClearsAField_OrTheWholeEntry()
    {
        using var rig = new Rig(_dir, Qwen, overriddenBy: EnvironmentOverrides.LlmSamplingVariable);
        Assert.True(rig.Menu.Quick("temperature 0.6"));
        Assert.True(rig.Menu.Quick("REPEAT_PENALTY 1.1"));
        Assert.True(rig.Menu.Quick("extra {\"seed\":3}"));
        var entry = rig.Settings.Current.LlmSampling!["mistral-7b"];
        Assert.Equal(0.6, entry.Temperature);
        Assert.Equal(1.1, entry.RepetitionPenalty);
        Assert.Equal(3, entry.Extra!["seed"].GetInt32());
        Assert.Contains(SettingsMenu.OverrideNotice(EnvironmentOverrides.LlmSamplingVariable), rig.Console.Output);

        Assert.True(rig.Menu.Quick("temperature clear"));
        Assert.Null(rig.Settings.Current.LlmSampling!["mistral-7b"].Temperature);
        Assert.False(rig.Menu.Quick("top_p 2"));
        Assert.False(rig.Menu.Quick("typical_p 0.9"));
        Assert.False(rig.Menu.Quick("temperature"));
        Assert.Contains(SamplingText.UsageError[..40], rig.Console.Output);   // the line wraps at the fixture's width

        Assert.True(rig.Menu.Quick("clear"));
        Assert.Null(rig.Settings.Current.LlmSampling);
    }

    [Fact]
    public void Quick_WithNothingConnected_SaysSo()
    {
        using var rig = new Rig(_dir, endpoint: null);
        Assert.False(rig.Menu.Quick("temperature 0.6"));
        Assert.Contains(SamplingText.NoModelError, rig.Console.Output);
        Assert.Null(rig.Settings.Current.LlmSampling);
    }

    [Fact]
    public void Sampling_IsASlashCommand_QuickWithArguments_APaneWithout()
    {
        Assert.Equal((SlashCommand.Sampling, "temperature 0.6"), SlashCommands.Parse("/sampling temperature 0.6"));
        Assert.Equal(MidTurnClass.Quick, ChatScreen.MidTurnPolicy(SlashCommand.Sampling, hasArgs: true));
        Assert.Equal(MidTurnClass.Pane, ChatScreen.MidTurnPolicy(SlashCommand.Sampling, hasArgs: false));
        Assert.Contains("/sampling", SlashCommands.Words);
    }

    // ── Off (2026-11-27, the user's ask) ───────────────────────────────────

    [Fact]
    public void Resolve_AnOffModelEntry_IsNone_AndAnOffAnyLendsNothing()
    {
        var off = With(("mistral", new() { Temperature = 0.6, Off = true }), ("*", new() { TopK = 20 }));
        Assert.Same(LlmSampling.None, LlmSampling.Resolve(off, "mistral", local: true));          // not even *'s
        Assert.Equal(20, LlmSampling.Resolve(off, "gemma", local: true).TopK);                  // another model still gets *

        var anyOff = With(("mistral", new() { Temperature = 0.6 }), ("*", new() { TopK = 20, Off = true }));
        var sampling = LlmSampling.Resolve(anyOff, "mistral", local: true);
        Assert.Equal(0.6, sampling.Temperature);
        Assert.Null(sampling.TopK);
        Assert.Same(LlmSampling.None, LlmSampling.Resolve(anyOff, "gemma", local: true));
    }

    [Fact]
    public void TheVariable_TurnsAnOffEntryBackOnForTheLaunch()
    {
        var env = new EnvironmentOverrides(name => name == EnvironmentOverrides.LlmSamplingVariable ? """{"temperature":0.2}""" : null);
        var saved = With(("mistral", new() { TopK = 20, Off = true }));

        var effective = env.ApplyTo(saved);
        Assert.Equal(0.2, LlmSampling.Resolve(effective, "mistral", local: true).Temperature);
        Assert.Equal(20, LlmSampling.Resolve(effective, "mistral", local: true).TopK);
        Assert.True(saved.LlmSampling!["mistral"].Off);   // the saved snapshot keeps it
    }

    [Fact]
    public void Off_IsWrittenOnlyWhenTrue_CopyKeepsIt_AndAnOffEntryIsNotEmpty()
    {
        string on = JsonSerializer.Serialize(With(("mistral", new() { Temperature = 0.6 })), SettingsJsonContext.Default.AppSettingsData);
        Assert.DoesNotContain('"' + nameof(LlmSamplingEntry.Off) + '"', on, StringComparison.Ordinal);
        string off = JsonSerializer.Serialize(With(("mistral", new() { Off = true })), SettingsJsonContext.Default.AppSettingsData);
        Assert.True(JsonSerializer.Deserialize(off, SettingsJsonContext.Default.AppSettingsData)!.LlmSampling!["mistral"].Off);
        Assert.True(new LlmSamplingEntry { Off = true }.Copy().Off);
        Assert.False(new LlmSamplingEntry { Off = true }.IsEmpty);
        Assert.True(new LlmSamplingEntry().IsEmpty);
        Assert.Equal("*, mistral" + SamplingText.OffMark, SamplingText.Summary(new() { ["mistral"] = new() { Off = true }, ["*"] = new() { TopK = 1 } }));
    }

    [Fact]
    public void TheRows_UnderAnOffAny_ShowTheServerDefault_AndAnOffModelTab_ShowsNoInheritedValue()
    {
        var anyOff = With(("*", new() { Temperature = 0.7, Off = true }));
        Assert.Contains(SamplingText.ServerDefault, SamplingMenu.Rows(anyOff.LlmSampling, "mistral")[0], StringComparison.Ordinal);
        var modelOff = With(("mistral", new() { Off = true }), ("*", new() { Temperature = 0.7 }));
        Assert.DoesNotContain("(from *)", SamplingMenu.Rows(modelOff.LlmSampling, "mistral")[0], StringComparison.Ordinal);
        Assert.Contains(SamplingText.TurnOnRowName, SamplingMenu.Rows(modelOff.LlmSampling, "mistral")[SamplingMenu.ToggleRow], StringComparison.Ordinal);
        Assert.Contains(SamplingText.TurnOffRowName, SamplingMenu.Rows(null, "mistral")[SamplingMenu.ToggleRow], StringComparison.Ordinal);

        var lines = SamplingMenu.Lines(modelOff.LlmSampling, "mistral").ToList();
        Assert.Equal(SamplingText.TabTitle("mistral") + SamplingText.OffMark, lines[0]);
        Assert.Equal("  " + SamplingText.OffCaption(anyTab: false), lines[1]);
    }

    [Fact]
    public async Task OnThePane_SpaceSwitchesTheTabOff_EnterOnTheToggleRowBackOn_AndAnEditKeepsItOff()
    {
        using var rig = new Rig(_dir, Qwen);
        rig.Push(Keys.Char(' '));                                    // off, from the first row
        rig.Push(Keys.Enter);
        rig.Type("0.6");
        rig.Push(Keys.Enter);                                        // temperature edited while off
        rig.Push(Keys.Escape);

        await rig.Menu.ShowAsync(CancellationToken.None);

        var entry = rig.Settings.Current.LlmSampling!["mistral-7b"];
        Assert.True(entry.Off);
        Assert.Equal(0.6, entry.Temperature);
        Assert.Contains(SamplingText.OffNotice("mistral-7b"), rig.Console.Output);
        Assert.Contains(SamplingText.TabTitle("mistral-7b") + SamplingText.OffMark, rig.Console.Output);
        Assert.Contains(SamplingText.OffCaption(anyTab: false), rig.Console.Output);

        rig.Push([.. Enumerable.Repeat(Keys.Down, SamplingMenu.ExtraRow + 1), Keys.Enter]);   // past the rule: the toggle row
        rig.Push(Keys.Escape);
        await rig.Menu.ShowAsync(CancellationToken.None);

        Assert.False(rig.Settings.Current.LlmSampling!["mistral-7b"].Off);
        Assert.Contains(SamplingText.OnNotice("mistral-7b"), rig.Console.Output);
    }

    [Fact]
    public void Quick_OffAndOn_SwitchTheConnectedModel_AWordAfterThemIsAUsageError()
    {
        using var rig = new Rig(_dir, Qwen, overriddenBy: EnvironmentOverrides.LlmSamplingVariable);
        Assert.True(rig.Menu.Quick("OFF"));
        Assert.True(rig.Settings.Current.LlmSampling!["mistral-7b"].Off);   // an off-only entry is kept
        Assert.Contains(SettingsMenu.OverrideNotice(EnvironmentOverrides.LlmSamplingVariable), rig.Console.Output);
        Assert.True(rig.Menu.Quick("on"));
        Assert.Null(rig.Settings.Current.LlmSampling);                    // the empty entry dropped
        Assert.Contains(SamplingText.OnNotice("mistral-7b"), rig.Console.Output);
        Assert.False(rig.Menu.Quick("off now"));
        Assert.Null(rig.Settings.Current.LlmSampling);

        Assert.True(rig.Menu.Quick("off"));
        Assert.True(rig.Menu.Quick("clear"));                              // clear all drops the off too
        Assert.Null(rig.Settings.Current.LlmSampling);

        using var none = new Rig(Path.Combine(_dir, "none"), endpoint: null);
        Assert.False(none.Menu.Quick("off"));
        Assert.Contains(SamplingText.NoModelError, none.Console.Output);
    }

    // ── Sampling by /reasoning, with the cards (2026-12-07, the user's asks and picks) ─────────

    private static AppSettingsData Carded(string reasoning, params (string Key, LlmSamplingEntry Entry)[] entries)
    {
        var data = With(entries);
        data.LlmSamplingCards = true;
        data.LlmReasoning = reasoning;
        return data;
    }

    private static readonly LlmEndpoint Carded8b = new(new Uri("http://127.0.0.1:8000/v1"), "qwen3-8b", "k", "configured");

    [Fact]
    public void Resolve_EachStepWinsOverTheNext_InBothModes()
    {
        (string, LlmSamplingEntry)[] entries =
        [
            ("qwen3-8b", new() { Temperature = 0.9, TopP = 0.5, Thinking = new() { Temperature = 0.1 }, NoThinking = new() { TopK = 5 } }),
            ("*", new() { PresencePenalty = 0.3, Thinking = new() { MinP = 0.2 }, NoThinking = new() { FrequencyPenalty = 0.4 } }),
        ];

        var thinking = LlmSampling.Resolve(Carded("medium", entries), "qwen3-8b", local: true);
        Assert.Equal(SamplingMode.Thinking, thinking.Mode);
        Assert.Equal(0.1, thinking.Temperature);         // the model's mode set over its Both
        Assert.Equal(0.5, thinking.TopP);                // the model's Both over the card
        Assert.Equal(20, thinking.TopK);                 // the card's thinking line
        Assert.Equal(0.2, thinking.MinP);                // *'s mode set over the card
        Assert.Equal(0.3, thinking.PresencePenalty);     // *'s Both
        Assert.Null(thinking.FrequencyPenalty);          // *'s no-thinking set is not this mode's
        Assert.Equal("Qwen3", thinking.Card);

        var none = LlmSampling.Resolve(Carded("none", entries), "qwen3-8b", local: true);
        Assert.Equal(SamplingMode.NoThinking, none.Mode);
        Assert.Equal(0.9, none.Temperature);             // no mode value: Both
        Assert.Equal(5, none.TopK);
        Assert.Equal(0.0, none.MinP);                    // the card's no-thinking line
        Assert.Equal(0.4, none.FrequencyPenalty);
        Assert.Null(none.RepetitionPenalty);             // nobody names it: the server's
    }

    [Fact]
    public void Resolve_TheExtraBodies_MergeAnyBoth_AnyMode_ModelBoth_ModelMode()
    {
        var data = Carded("high",
            ("m", new() { Extra = new() { ["c"] = Json("3"), ["d"] = Json("3") }, Thinking = new() { Extra = new() { ["d"] = Json("4") } } }),
            ("*", new() { Extra = new() { ["a"] = Json("1"), ["b"] = Json("1"), ["c"] = Json("1"), ["d"] = Json("1") }, Thinking = new() { Extra = new() { ["b"] = Json("2"), ["c"] = Json("2"), ["d"] = Json("2") } } }));
        var extra = LlmSampling.Resolve(data, "m", local: true).Extra;
        Assert.Equal([1, 2, 3, 4], new[] { "a", "b", "c", "d" }.Select(k => extra[k].GetInt32()));
    }

    [Fact]
    public void TheCard_ByDefault_OffWhenTheTabIsOff_KeptUnderAnOffAny_NoneWithTheSettingOff_AndTheLogLineNamesIt()
    {
        var card = LlmSampling.Resolve(new AppSettingsData { LlmReasoning = "low" }, "qwen3-8b", local: true);   // nothing saved, the setting on by default
        Assert.Equal(0.6, card.Temperature);
        Assert.Equal("Sampling (thinking, card Qwen3): temperature 0.6 · top_p 0.95 · top_k 20 · min_p 0", LlmSession.SamplingLogLine(card));
        Assert.Equal("Sampling (no thinking, card Qwen3): temperature 0.7 · top_p 0.8 · top_k 20 · min_p 0",
            LlmSession.SamplingLogLine(LlmSampling.Resolve(new AppSettingsData(), "qwen3-8b", local: true)));

        Assert.Same(LlmSampling.None, LlmSampling.Resolve(Carded("low", ("qwen3-8b", new() { Off = true })), "qwen3-8b", local: true));   // an off tab sends no card
        Assert.Equal(0.6, LlmSampling.Resolve(Carded("low", ("*", new() { Temperature = 2, Off = true })), "qwen3-8b", local: true).Temperature);   // an off * lends nothing; the card stands
        Assert.Same(LlmSampling.None, LlmSampling.Resolve(new AppSettingsData { LlmSamplingCards = false }, "qwen3-8b", local: true));
        Assert.Null(LlmSampling.Resolve(Carded("low", ("qwen3-8b", new() { Temperature = 0.3, TopP = 0.5, TopK = 1, MinP = 0.1 })), "qwen3-8b", local: true).Card);   // your own on every field the card names
    }

    [Fact]
    public void AnOldProfile_ReadsAsBoth_BothBeatsTheCard_AndTheSetsAreWrittenOnlyWhenSet()
    {
        string json = JsonSerializer.Serialize(With(("qwen3-8b", new() { Temperature = 0.3 })), SettingsJsonContext.Default.AppSettingsData);
        Assert.DoesNotContain('"' + nameof(LlmSamplingEntry.Thinking) + '"', json, StringComparison.Ordinal);
        Assert.DoesNotContain('"' + nameof(LlmSamplingEntry.NoThinking) + '"', json, StringComparison.Ordinal);
        var read = JsonSerializer.Deserialize(json, SettingsJsonContext.Default.AppSettingsData)!;
        read.LlmSamplingCards = true;
        read.LlmReasoning = "medium";
        var sampling = LlmSampling.Resolve(read, "qwen3-8b", local: true);
        Assert.Equal(0.3, sampling.Temperature);   // Both over the card
        Assert.Equal(0.95, sampling.TopP);         // the card where Both is silent

        var nested = With(("m", new() { Thinking = new() { TopK = 4, Extra = new() { ["seed"] = Json("1") } }, NoThinking = new() { TopK = 6 } }));
        var back = JsonSerializer.Deserialize(JsonSerializer.Serialize(nested, SettingsJsonContext.Default.AppSettingsData), SettingsJsonContext.Default.AppSettingsData)!;
        Assert.Equal(4, back.LlmSampling!["m"].Thinking!.TopK);
        Assert.Equal(6, back.LlmSampling["m"].NoThinking!.TopK);

        var copy = nested.LlmSampling!["m"].Copy();
        Assert.NotSame(nested.LlmSampling["m"].Thinking, copy.Thinking);
        Assert.Equal(1, copy.Thinking!.Extra!["seed"].GetInt32());
        Assert.False(new LlmSamplingEntry { NoThinking = new() { TopK = 1 } }.IsEmpty);
        Assert.True(new LlmSamplingEntry { NoThinking = new() }.IsEmpty);
    }

    [Fact]
    public void ThePage_HasTheSubStrip_TheModeInForceGlyphed_AndTheCaptionNamesTheCard()
    {
        var server = new ServerSampling(new Dictionary<SamplingKey, double> { [SamplingKey.TopK] = 40 }, ServerSamplingSource.LlamaProps);
        var view = new SamplingMenu.View(SamplingMode.Thinking, "medium", Cards: true);
        var page = SamplingMenu.Page(null, SamplingMenu.TabKeys(null, "qwen3-8b"), 0, claudeApi: false, server, view: view);
        var subs = page.Tabs![0].SubTabs!;
        Assert.Equal(["Both", "Thinking ◑", "No thinking"], subs.Select(s => s.Title));
        Assert.Equal("Card: Qwen3, thinking in use. Defaults from llama.cpp's /props.", subs[1].Caption);
        Assert.Equal(["Both", "Thinking", "No thinking ○"], SamplingMenu.Page(null, ["qwen3-8b"], 0, false, view: view with { InForce = SamplingMode.NoThinking, Reasoning = "none" }).Tabs![0].SubTabs!.Select(s => s.Title));
        Assert.Equal("Card: Qwen3, off in Settings.", SamplingMenu.Page(null, ["qwen3-8b"], 0, false, view: view with { Cards = false }).Tabs![0].Caption);
        Assert.Null(SamplingMenu.Page(null, ["mistral-7b"], 0, false, view: view).Tabs![0].Caption);   // no card, no server: no caption
        Assert.Null(page.Tabs[1].Caption);                                                              // * has no card
    }

    [Fact]
    public void TheRows_ShowWhatWouldBeSent_DimWithItsSource()
    {
        var view = new SamplingMenu.View(SamplingMode.Thinking, "medium", Cards: true);
        var map = With(("qwen3-8b", new() { Temperature = 0.9, Thinking = new() { TopK = 7 } }), ("*", new() { MinP = 0.1 })).LlmSampling;
        var thinking = SamplingMenu.Rows(map, "qwen3-8b", null, SamplingMode.Thinking, view).Select(Markup.Remove).ToList();
        Assert.EndsWith("0.9 " + SamplingText.FromBoth, thinking[0], StringComparison.Ordinal);
        Assert.EndsWith("0.95 " + SamplingText.FromCard, thinking[1], StringComparison.Ordinal);
        Assert.EndsWith("7", thinking[2], StringComparison.Ordinal);                     // its own
        Assert.EndsWith("0.1 (from *)", thinking[3], StringComparison.Ordinal);
        Assert.EndsWith(SamplingText.ServerDefault, thinking[4], StringComparison.Ordinal);
        Assert.Equal(SamplingText.ApplyCardRowName, thinking[SamplingMenu.ApplyRow]);
        Assert.Equal(SamplingText.TurnOffRowName, thinking[SamplingMenu.ToggleRowOf(apply: true)]);
        Assert.Equal("clear all on Thinking", thinking[SamplingMenu.ClearRowOf(apply: true)]);

        var both = SamplingMenu.Rows(map, "qwen3-8b", null, SamplingMode.Both, view).Select(Markup.Remove).ToList();
        Assert.EndsWith("7 " + SamplingText.FromSet(SamplingMode.Thinking), both[2], StringComparison.Ordinal);   // the mode in force's set, seen from Both
        Assert.Equal(SamplingText.ClearRowName, both[SamplingMenu.ClearRowOf(apply: true)]);

        var server = new ServerSampling(new Dictionary<SamplingKey, double> { [SamplingKey.TopK] = 40 }, ServerSamplingSource.LlamaProps);
        Assert.EndsWith("40 (server)", Markup.Remove(SamplingMenu.Rows(null, "mistral-7b", server, SamplingMode.NoThinking, view)[2]), StringComparison.Ordinal);
        Assert.False(SamplingMenu.HasApply("*", null));
        Assert.False(SamplingMenu.HasApply("mistral-7b", server));
        Assert.True(SamplingMenu.HasApply("mistral-7b", server with { Source = ServerSamplingSource.HuggingFace }));
    }

    [Fact]
    public void PlanCard_FillsTheModeSets_NeverBoth_ListingWhatItReplaces_AndWhatItShadows()
    {
        var entry = new LlmSamplingEntry { TopP = 0.9, Thinking = new() { Temperature = 0.5 } };
        var plan = SamplingMenu.PlanCard(entry, SamplingCards.Qwen3, null)!;
        Assert.Equal([SamplingText.CardChange(SamplingMode.Thinking, "temperature", 0.5, 0.6)], plan.Changes);
        Assert.Equal([SamplingText.CardShadows("top_p", 0.9)], plan.Shadowed);
        Assert.Equal("Both's top_p 0.9 stops applying here; the card names top_p", plan.Shadowed[0]);
        plan.Apply(entry);
        Assert.Equal(0.6, entry.Thinking!.Temperature);
        Assert.Equal(0.7, entry.NoThinking!.Temperature);
        Assert.Equal(0.9, entry.TopP);                    // Both untouched
        Assert.Null(SamplingMenu.PlanCard(null, null, null));
    }

    [Fact]
    public async Task OnThePane_ApplyCardValues_AsksOverYourOwn_AndTheClearRowClearsTheSubTabOnShow()
    {
        using var rig = new Rig(_dir, Carded8b);
        Assert.True(rig.Menu.Quick("thinking temperature 0.5"));
        Assert.True(rig.Menu.Quick("temperature 0.9"));
        rig.Push([.. Enumerable.Repeat(Keys.Down, SamplingMenu.ExtraRow + 1), Keys.Enter, Keys.Char('y'), Keys.Enter]);   // past the rule: apply, yes
        rig.Push(Keys.Escape);

        await rig.Menu.ShowAsync(CancellationToken.None);

        var entry = rig.Settings.Current.LlmSampling!["qwen3-8b"];
        Assert.Equal(0.6, entry.Thinking!.Temperature);
        Assert.Equal(0.7, entry.NoThinking!.Temperature);
        Assert.Equal(0.9, entry.Temperature);
        Assert.Contains("Apply the card's values to qwen3-8b?", rig.Console.Output, StringComparison.Ordinal);

        rig.Push(Keys.Right);                                                                       // the Thinking sub-tab
        rig.Push([.. Enumerable.Repeat(Keys.Down, SamplingMenu.ExtraRow + 3), Keys.Enter, Keys.Char('y'), Keys.Enter]);   // its clear row, yes
        rig.Push(Keys.Escape);
        await rig.Menu.ShowAsync(CancellationToken.None);

        entry = rig.Settings.Current.LlmSampling!["qwen3-8b"];
        Assert.Null(entry.Thinking);
        Assert.NotNull(entry.NoThinking);
        Assert.Equal(0.9, entry.Temperature);
        Assert.Contains(SamplingText.ClearedAllNotice("qwen3-8b (thinking)"), rig.Console.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Quick_TheModeWords_AndCard()
    {
        using var rig = new Rig(_dir, Carded8b);
        Assert.True(rig.Menu.Quick("thinking temperature 0.5"));
        Assert.Contains(SamplingText.SavedNotice("qwen3-8b (thinking)", "temperature", "0.5"), rig.Console.Output, StringComparison.Ordinal);
        Assert.True(rig.Menu.Quick("NOTHINKING extra {\"seed\":1}"));
        Assert.Equal(1, rig.Settings.Current.LlmSampling!["qwen3-8b"].NoThinking!.Extra!["seed"].GetInt32());
        Assert.True(rig.Menu.Quick("nothinking clear"));
        Assert.Null(rig.Settings.Current.LlmSampling!["qwen3-8b"].NoThinking);
        Assert.False(rig.Menu.Quick("thinking off"));    // off and on act on the whole tab
        Assert.False(rig.Menu.Quick("thinking"));

        Assert.True(rig.Menu.Quick("card"));
        var entry = rig.Settings.Current.LlmSampling!["qwen3-8b"];
        Assert.Equal(0.6, entry.Thinking!.Temperature);
        Assert.Equal(0.8, entry.NoThinking!.TopP);
        Assert.Contains(SamplingText.CardAppliedNotice("qwen3-8b", "Qwen3 card", [SamplingText.CardChange(SamplingMode.Thinking, "temperature", 0.5, 0.6)]), rig.Console.Output, StringComparison.Ordinal);

        using var unknown = new Rig(Path.Combine(_dir, "unknown"), Qwen);
        Assert.False(unknown.Menu.Quick("card"));
        Assert.Contains(SamplingText.NoCardError("mistral-7b"), unknown.Console.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void TheVariable_BeatsASavedModeValue_ItsModeSetsLandOnEveryEntry_AndTheirNamesAreNoExtraFields()
    {
        var env = new EnvironmentOverrides(name => name == EnvironmentOverrides.LlmSamplingVariable
            ? """{"temperature":0.2,"when_thinking":{"top_k":5},"when_not_thinking":{"top_p":0.5}}""" : null);
        var saved = With(("qwen3-8b", new() { Thinking = new() { Temperature = 0.9 } }));
        saved.LlmReasoning = "medium";
        var effective = env.ApplyTo(saved);
        var thinking = LlmSampling.Resolve(effective, "qwen3-8b", local: true);
        Assert.Equal(0.2, thinking.Temperature);   // the variable's Both beats the saved Thinking value
        Assert.Equal(5, thinking.TopK);
        Assert.Equal(5, effective.LlmSampling!["*"].Thinking!.TopK);
        effective.LlmReasoning = "none";
        Assert.Equal(0.5, LlmSampling.Resolve(effective, "qwen3-8b", local: true).TopP);
        Assert.Equal(0.9, saved.LlmSampling!["qwen3-8b"].Thinking!.Temperature);   // the saved snapshot untouched

        Assert.False(LlmSampling.TryParseEntry("""{"when_thinking":3}""", out _, out string notObject));
        Assert.Contains(LlmSampling.NotAnObject, notObject, StringComparison.Ordinal);
        Assert.False(LlmSampling.TryParseEntry("""{"when_thinking":{"when_not_thinking":{}}}""", out _, out string nested));
        Assert.Contains(LlmSampling.ModeSetProblem, nested, StringComparison.Ordinal);
        Assert.False(LlmSampling.TryParseExtra("""{"when_thinking":{}}""", out _, out string extra));
        Assert.Contains(LlmSampling.ModeSetProblem, extra, StringComparison.Ordinal);
        Assert.True(LlmSampling.TryParseEntry("""{"thinking":{"type":"enabled"}}""", out var glm, out _));   // GLM's and DeepSeek's own field passes
        Assert.True(glm.Extra!.ContainsKey("thinking"));
    }
}

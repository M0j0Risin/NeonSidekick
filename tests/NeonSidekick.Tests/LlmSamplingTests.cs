using System.Net;
using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Diagnostics;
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
            ("Qwen3-8B", new() { Temperature = 0.6, TopK = 20, Extra = new() { ["typical_p"] = Json("0.9"), ["mirostat"] = Json("1") } }),
            ("*", new() { Temperature = 0.7, MinP = 0.05, Extra = new() { ["mirostat"] = Json("42"), ["top_a"] = Json("0") } }));

        var sampling = LlmSampling.Resolve(data, "qwen3-8b", local: true);
        Assert.Equal(0.6, sampling.Temperature);   // the model's own wins
        Assert.Equal(20, sampling.TopK);
        Assert.Equal(0.05, sampling.MinP);         // inherited from *
        Assert.Null(sampling.TopP);                // nobody set it: the server's
        Assert.Equal(1, sampling.Extra["mirostat"].GetInt32());   // the model's key wins
        Assert.Equal(0.9, sampling.Extra["typical_p"].GetDouble());
        Assert.Equal(0, sampling.Extra["top_a"].GetInt32());

        var other = LlmSampling.Resolve(data, "gemma-3", local: true);
        Assert.Equal(0.7, other.Temperature);
        Assert.Null(other.TopK);
        Assert.Equal(42, other.Extra["mirostat"].GetInt32());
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
    public void Fields_AreTheEightInThePanesOrder_WithTheirRanges()
    {
        Assert.Equal(["temperature", "top_p", "top_k", "min_p", "presence_penalty", "frequency_penalty", "repetition_penalty", "seed"], SamplingField.All.Select(f => f.Wire));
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

    // ── The seed (2026-12-30, the user's ask) ───────────────────────────────

    /// <summary>0 to 4294967294: one short of what llama.cpp reads as "random" and reports when none is set.</summary>
    [Fact]
    public void TheSeed_IsAWholeNumber_ShortOfLlamaCppsRandom()
    {
        var seed = SamplingField.For(SamplingKey.Seed);
        Assert.Equal("a whole number from 0 to 4294967294", seed.RangeText);
        Assert.All(new[] { "0", "313", "4294967294" }, text => Assert.True(seed.TryParse(text, out _)));
        Assert.All(new[] { "-1", "4294967295", "1.5" }, text => Assert.False(seed.TryParse(text, out _)));
        var entry = new LlmSamplingEntry();
        seed.Set(entry, 4294967294);
        Assert.Equal(4294967294L, entry.Seed);
        Assert.False(entry.IsEmpty);
        Assert.Equal(4294967294L, entry.Copy().Seed);
    }

    [Fact]
    public void TheSeed_ResolvesAsAnyField_AndGoesOutAsTheOptionsOwn()
    {
        var data = With(("m", new() { Seed = 42, Thinking = new() { Seed = 7 } }), ("*", new() { Seed = 1 }));
        Assert.Equal(7, LlmSampling.Resolve(data, "m", local: true, SamplingMode.Thinking).Seed);
        Assert.Equal(1, LlmSampling.Resolve(data, "other", local: true, SamplingMode.Thinking).Seed);
        var sampling = LlmSampling.Resolve(data, "m", local: true, SamplingMode.NoThinking);
        Assert.Equal(42, sampling.Seed);
        Assert.False(sampling.IsEmpty);
        Assert.False(sampling.HasRawFields);
        Assert.Equal("seed 42", sampling.Describe());
        var options = new ChatOptions();
        sampling.ApplyTo(options);
        Assert.Equal(42, options.Seed);

        Assert.False(LlmSampling.TryParseEntry("""{"seed":"soon"}""", out _, out string range));
        Assert.Equal("seed must be a whole number from 0 to 4294967294", range);
        var env = new EnvironmentOverrides(name => name == EnvironmentOverrides.LlmSamplingVariable ? """{"seed":9}""" : null);
        Assert.Equal(9, LlmSampling.Resolve(env.ApplyTo(data), "m", local: true, SamplingMode.Thinking).Seed);
    }

    /// <summary>
    /// A seed no field takes, "a new one each time" to llama.cpp (2026-12-30, the last-15 review's #3), is left out of <c>NEONSIDEKICK_LLM_SAMPLING</c> with a
    /// warning; the whole variable was thrown away for it.
    /// </summary>
    [Theory]
    [InlineData("-1")]
    [InlineData("4294967295")]
    [InlineData("1.5")]
    [InlineData("1e999")]
    public void ASeedOutOfRange_IsLeftOut_AndTheRestKept(string seed)
    {
        var warned = new List<string>();
        void Heard(DiagnosticEvent entry) => warned.Add(entry.Message);
        DiagnosticLog.Emitted += Heard;
        try
        {
            Assert.True(LlmSampling.TryParseEntry("{\"temperature\":0.2,\"seed\":" + seed + ",\"when_thinking\":{\"top_k\":5,\"seed\":" + seed + "}}", out var entry, out string problem), problem);
            Assert.Equal((0.2, (long?)null, 5, (long?)null), (entry.Temperature, entry.Seed, entry.Thinking!.TopK, entry.Thinking.Seed));
            Assert.Null(entry.Extra);
        }
        finally
        {
            DiagnosticLog.Emitted -= Heard;
        }

        Assert.Equal(2, warned.Count(m => m.Contains("seed " + seed, StringComparison.Ordinal)));
    }

    [Fact]
    public void Quick_TheSeed_SetClearedAndForAMode_NeverInTheExtraBody()
    {
        using var rig = new Rig(_dir, Qwen);
        Assert.True(rig.Menu.Quick("seed 42"));
        Assert.True(rig.Menu.Quick("thinking seed 7"));
        var entry = rig.Settings.Current.LlmSampling!["mistral-7b"];
        Assert.Equal((42L, 7L), (entry.Seed, entry.Thinking!.Seed));
        Assert.False(rig.Menu.Quick("seed 4294967295"));
        Assert.False(rig.Menu.Quick("extra {\"seed\":1}"));
        Assert.Null(rig.Settings.Current.LlmSampling!["mistral-7b"].Extra);
        Assert.True(rig.Menu.Quick("seed clear"));
        Assert.Null(rig.Settings.Current.LlmSampling!["mistral-7b"].Seed);
    }

    /// <summary>
    /// A field alone (2026-12-30, the user's pick: "Show the seed"): the value that is sent and where it comes from, the mode in force's own set before Both, and
    /// nothing saved.
    /// </summary>
    [Theory]
    [InlineData("Both", "none", "seed", "mistral-7b: seed 42")]
    [InlineData("Both", "none", "temperature", "mistral-7b: temperature (server default)")]
    [InlineData("Thinking", "medium", "seed", "mistral-7b: seed 7 (from Thinking)")]
    [InlineData("Thinking", "none", "seed", "mistral-7b: seed (server default)")]
    [InlineData("Both,Thinking", "medium", "seed", "mistral-7b: seed 7 (from Thinking)")]
    [InlineData("Both,Thinking", "none", "seed", "mistral-7b: seed 42")]
    [InlineData("Both,Thinking", "none", "thinking seed", "mistral-7b (thinking): seed 7")]
    [InlineData("Any", "medium", "seed", "mistral-7b: seed 1 (from Any model)")]
    [InlineData("Both,Off", "none", "seed", "mistral-7b: off, so seed is the server's default")]
    [InlineData("", "none", "seed", "mistral-7b: seed (server default)")]
    public void Quick_AFieldAlone_ShowsWhatIsInEffect_SavingNothing(string set, string reasoning, string args, string says)
    {
        using var rig = new Rig(_dir, Qwen);
        string[] sets = set.Split(',');
        rig.Settings.Update(d =>
        {
            d.LlmReasoning = reasoning;
            d.LlmSampling = new()
            {
                ["mistral-7b"] = new()
                {
                    Seed = sets.Contains("Both") ? 42 : null,
                    Thinking = sets.Contains("Thinking") ? new() { Seed = 7 } : null,
                    Off = sets.Contains("Off"),
                },
                ["*"] = new() { Seed = sets.Contains("Any") ? 1 : null },
            };
        });

        Assert.False(rig.Menu.Quick(args));

        Assert.Contains("Sampling for " + says + "\n", rig.Console.Output.Replace("\r", "").Replace(" \n", "\n"), StringComparison.Ordinal);
        Assert.Equal(0, rig.Refreshed);
    }

    [Fact]
    public void Quick_AFieldAlone_SaysWhenItIsntWhatIsSent()
    {
        using (var rig = new Rig(_dir, Qwen, overriddenBy: EnvironmentOverrides.LlmSamplingVariable))
        {
            Assert.False(rig.Menu.Quick("seed"));
            Assert.Contains(SettingsMenu.OverrideNotice(EnvironmentOverrides.LlmSamplingVariable), rig.Console.Output);
        }

        using var ignoring = new Rig(_dir, new LlmEndpoint(new Uri("https://api.openai.com/v1"), "gpt", "k", "configured"));
        Assert.False(ignoring.Menu.Quick("seed"));
        Assert.Contains(SamplingText.OpenAIApiCaption[..40], ignoring.Console.Output);
        Assert.False(ignoring.Menu.Quick("extra"));   // no field: the usage line, as ever
        Assert.Contains(SamplingText.UsageError[..40], ignoring.Console.Output);
    }

    /// <summary>Where 🌱's double-click lands (2026-12-30): the tab and set the seed in effect comes from; This model › Both when no tab holds it.</summary>
    [Fact]
    public void PlaceOf_IsWhereTheValueInEffectIsSet()
    {
        var seed = SamplingField.For(SamplingKey.Seed);
        static (SamplingMenu.SamplingTab, SamplingMode) Of(SamplingMenu.Current current, SamplingMode mode, params (string, LlmSamplingEntry)[] entries) =>
            SamplingMenu.PlaceOf(With(entries).LlmSampling, current, SamplingField.For(SamplingKey.Seed), mode);
        var m = new SamplingMenu.Current("m");
        Assert.Equal((SamplingMenu.SamplingTab.This, SamplingMode.Both), Of(m, SamplingMode.Thinking, ("m", new() { Seed = 1 }), ("*", new() { Seed = 2 })));
        Assert.Equal((SamplingMenu.SamplingTab.This, SamplingMode.Thinking), Of(m, SamplingMode.Thinking, ("M", new() { Seed = 1, Thinking = new() { Seed = 3 } })));
        Assert.Equal((SamplingMenu.SamplingTab.This, SamplingMode.Both), Of(m, SamplingMode.NoThinking, ("m", new() { Seed = 1, Thinking = new() { Seed = 3 } })));
        Assert.Equal((SamplingMenu.SamplingTab.Any, SamplingMode.Both), Of(m, SamplingMode.Thinking, ("*", new() { Seed = 2 })));
        Assert.Equal((SamplingMenu.SamplingTab.Any, SamplingMode.Thinking), Of(m, SamplingMode.Thinking, ("m", new() { TopK = 1 }), ("*", new() { Seed = 2, Thinking = new() { Seed = 4 } })));
        Assert.Equal((SamplingMenu.SamplingTab.This, SamplingMode.Both), Of(m, SamplingMode.Thinking));
        Assert.Equal((SamplingMenu.SamplingTab.This, SamplingMode.Both), Of(m with { OwnOnly = true }, SamplingMode.Thinking, ("*", new() { Seed = 2 })));
        Assert.Equal((SamplingMenu.SamplingTab.This, SamplingMode.Both), Of(m with { OverriddenBy = "X" }, SamplingMode.Thinking, ("*", new() { Seed = 2 })));
    }

    [Fact]
    public async Task OnThePane_OpenedOnTheSeed_TheCursorIsOnItsRow_WhereItIsSet()
    {
        using var rig = new Rig(_dir, Qwen);
        rig.Settings.Update(d => { d.LlmReasoning = "medium"; d.LlmSampling = With(("*", new() { Thinking = new() { Seed = 5 } })).LlmSampling; });
        rig.Push(Keys.Enter, Keys.Backspace);
        rig.Type("6");
        rig.Push(Keys.Enter, Keys.Escape);

        await rig.Menu.ShowAsync(SamplingField.For(SamplingKey.Seed), CancellationToken.None);

        Assert.Equal(6, rig.Settings.Current.LlmSampling!["*"].Thinking!.Seed);
        Assert.Contains("▸ seed", rig.Console.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("▸ temperature", rig.Console.Output, StringComparison.Ordinal);

        int mark = rig.Console.Output.Length;
        rig.Push(Keys.Escape);
        await rig.Menu.ShowAsync(CancellationToken.None);   // as typed: its first row
        Assert.Contains("▸ temperature", rig.Console.Output[mark..], StringComparison.Ordinal);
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

    // The card's line of the caption on show (2026-12-29): the second.
    private static string CardLineOf(MenuPage page) => page.Caption!.Split('\n')[1];

    /// <summary>#13 on the pane: a card the server won't get says so, and its values aren't shown as sent.</summary>
    [Fact]
    public void ThePane_ACardOnAServerThatTakesNone_SaysLocalServersOnly()
    {
        var view = new SamplingMenu.View(SamplingMode.Thinking, Cards: true, Local: false);
        Assert.Equal("✗ Card     not in use: cards go to local servers only · Qwen3", CardLineOf(SamplingMenu.Page(null, new("qwen3-8b"), view: view)));
        Assert.Equal("✗ Card     not in use: cards go to local servers only · Qwen3", CardLineOf(SamplingMenu.Page(null, new("qwen3-8b"), view: view with { Cards = false })));   // the switch would change nothing there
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
        var entry = new LlmSamplingEntry { Thinking = new() { Extra = new() { ["mirostat"] = Json("7") } } };
        Assert.Equal("{\"mirostat\":7} " + SamplingText.FromSet(SamplingMode.Thinking), SamplingText.ExtraValue(entry, null, anyTab: false, SamplingMode.Both, SamplingMode.Thinking));
        Assert.Equal("(none)", SamplingText.ExtraValue(entry, null, anyTab: false, SamplingMode.Both, SamplingMode.NoThinking));

        entry.Extra = new() { ["typical_p"] = Json("0.9") };
        Assert.Equal("{\"typical_p\":0.9} · {\"mirostat\":7} (from Thinking)", SamplingText.ExtraValue(entry, null, anyTab: false, SamplingMode.Both, SamplingMode.Thinking));
        Assert.Equal("{\"mirostat\":7} · {\"typical_p\":0.9} (from Both)", SamplingText.ExtraValue(entry, null, anyTab: false, SamplingMode.Thinking, SamplingMode.Thinking));   // Both's goes out too (the last-10 review's #65)
    }

    // ── The variable ────────────────────────────────────────────────────────

    [Fact]
    public void TheVariable_OverlaysEveryEntryAndAnyModel_TheSavedRestKept()
    {
        var env = new EnvironmentOverrides(name => name == EnvironmentOverrides.LlmSamplingVariable ? """{"temperature":0.2,"mirostat":7}""" : null);
        var saved = With(("qwen3", new() { Temperature = 0.6, TopK = 20 }));

        var effective = env.ApplyTo(saved);
        Assert.Equal(0.2, LlmSampling.Resolve(effective, "qwen3", local: true).Temperature);
        Assert.Equal(20, LlmSampling.Resolve(effective, "qwen3", local: true).TopK);
        Assert.Equal(0.2, LlmSampling.Resolve(effective, "anything", local: true).Temperature);
        Assert.Equal(7, LlmSampling.Resolve(effective, "anything", local: true).Extra["mirostat"].GetInt32());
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
    public void TheTabs_AreRoles_TheOthersCounted_AToZ_AndThereOnlyWhileSomeHoldSomething()
    {
        var map = With(("zeta", new() { TopK = 1 }), ("*", new() { TopK = 2 }), ("Alpha", new() { TopK = 3 }), ("qwen3", new() { TopK = 4 }), ("empty", new())).LlmSampling;
        Assert.Equal(["Alpha", "zeta"], SamplingMenu.OtherKeys(map, "QWEN3"));   // ignoring case; an entry that says nothing is no entry
        Assert.Equal(["Alpha", "qwen3", "zeta"], SamplingMenu.OtherKeys(map, "new-model"));
        Assert.Equal(["This model", "Any model", "Other models²"], Titles(map, "QWEN3"));
        Assert.Equal(["This model", "Any model"], Titles(null, "qwen3"));
        Assert.Equal(["Any model", "Other models³"], Titles(map, null));        // nothing connected: no tab for it
        Assert.Equal(["Any model"], Titles(null, null));

        // The last other model cleared while its tab was on show: any model's.
        Assert.Equal(1, SamplingMenu.Page(null, new("qwen3"), SamplingMenu.SamplingTab.Others).Tab);
        Assert.Equal(0, SamplingMenu.Page(null, new(null)).Tab);

        static IEnumerable<string> Titles(Dictionary<string, LlmSamplingEntry>? map, string? model) =>
            SamplingMenu.Page(map, new(model)).Tabs!.Select(t => t.Title + t.Badge);
    }

    [Fact]
    public void TheOtherModels_AreARowEach_SayingWhatIsSet_AndWhichAreOff()
    {
        var map = With(
            ("inkling-2-mini", new() { Thinking = new() { Temperature = 1 }, NoThinking = new() { Temperature = 1 } }),
            ("[b]", new() { TopK = 20, Extra = new() { ["mirostat"] = Json("1") }, Off = true }),
            ("idle", new() { Off = true })).LlmSampling;
        var tab = SamplingMenu.Page(map, new("qwen3", Ignored: SamplingText.ClaudeApiCaption), SamplingMenu.SamplingTab.Others).Tabs![^1];
        Assert.Equal(
            ["idle (off)", "inkling-2-mini   Thinking: temperature 1 · No thinking: temperature 1", "[b] (off)        top_k 20 · mirostat"],
            tab.Rows.Select(Markup.Remove));
        Assert.Equal(SamplingText.OthersCaption, tab.Caption);   // its own, whatever the server
        Assert.Equal(SamplingText.OthersKeys, tab.Hint);
        Assert.True(tab.Removes);

        var values = SamplingMenu.Page(map, new("qwen3"));
        Assert.False(values.Removes);                            // Delete does nothing on a value row
        Assert.Equal(SamplingText.Keys, values.Hint);
    }

    [Fact]
    public void AnotherModelsPage_HasTheSetsAsItsTabs_AndNeverSaysInUse()
    {
        var map = With(("qwen3-8b", new() { Thinking = new() { TopK = 7 } }), ("*", new() { PresencePenalty = 0.3 })).LlmSampling;
        var view = new SamplingMenu.View(SamplingMode.Thinking, Cards: true, Local: false);   // the server there now takes no cards: not this page's business
        var page = SamplingMenu.ModelPage(map, "qwen3-8b", 0, view);
        Assert.Equal("🎲 Sampling › qwen3-8b", page.Title);
        Assert.Equal("🎲 Sampling › " + new string('m', 31) + "…", SamplingText.ModelTitle(new string('m', 40)));
        Assert.Equal(["Both", "Thinking", "No thinking"], page.Tabs!.Select(t => t.Title));
        Assert.All(page.Tabs!, t => Assert.Null(t.SubTabs));
        Assert.Equal("  Model    qwen3-8b, not the current model; applies when you switch to it\n◐ Card     partly applies for thinking, all but top_k · Qwen3", page.Caption);
        Assert.Equal(["", .. page.Caption!.Split('\n')], MenuPane.CaptionLines(page, 119, MenuPane.CaptionMaxRows).Select(l => l.Text));   // set off from the tabs, as the pane's own
        Assert.Equal(SamplingText.ModelKeys, page.Hint);
        Assert.True(page.SpaceToggles);
        var rows = page.Rows.Select(Markup.Remove).ToList();
        Assert.EndsWith("0.6 (card)", rows[0], StringComparison.Ordinal);
        Assert.EndsWith("0.3 (from Any model)", rows[4], StringComparison.Ordinal);
        Assert.Equal("Turn this model off", rows[SamplingMenu.ToggleRowOf(apply: true)]);
        Assert.Equal("Clear all for this model", rows[SamplingMenu.ClearRowOf(apply: true)]);
        Assert.Equal("Clear all on Thinking", Markup.Remove(page.Tabs![1].Rows[SamplingMenu.ClearRowOf(apply: true)]));

        Assert.Equal("✓ Card     applies for no thinking · Qwen3", CardLineOf(SamplingMenu.ModelPage(map, "qwen3-8b", 2, view)));
        Assert.Equal("✗ Card     doesn't apply: Model cards is off (/settings › Local › Sampling) · Qwen3", CardLineOf(SamplingMenu.ModelPage(map, "qwen3-8b", 0, view with { Cards = false })));
        var off = SamplingMenu.ModelPage(With(("qwen3-8b", new() { Off = true })).LlmSampling, "qwen3-8b", 0, view);
        Assert.Equal([SamplingText.OtherModelLine("qwen3-8b"), "✗ Card     doesn't apply: this model is off · Qwen3", "  " + SamplingText.OffCaption(anyTab: false)], off.Caption!.Split('\n'));
        Assert.Equal("Turn this model on", Markup.Remove(off.Rows[SamplingMenu.ToggleRowOf(apply: true)]));
    }

    [Fact]
    public void TheSetLeftOut_IsDim_OnlyWhereTheTabsValuesAreSent()
    {
        var view = new SamplingMenu.View(SamplingMode.Thinking, Cards: false);
        Assert.Equal((true, true), InUse(null, new("m")));
        Assert.Equal((false, false), InUse(null, new(null)));                                                   // nothing connected
        Assert.Equal((false, false), InUse(null, new("m", Ignored: SamplingText.OpenAIApiCaption)));
        Assert.Equal((true, false), InUse(null, new("m", OwnOnly: true)));                                      // OpenRouter
        Assert.Equal((false, false), InUse(With(("m", new() { Off = true })).LlmSampling, new("m")));           // an off model gets no * either
        Assert.Equal((true, false), InUse(With(("*", new() { Off = true })).LlmSampling, new("m")));

        (bool This, bool Any) InUse(Dictionary<string, LlmSamplingEntry>? map, SamplingMenu.Current current)
        {
            var tabs = SamplingMenu.Page(map, current, view: view).Tabs!;
            return (Says("This"), Says("Any"));
            bool Says(string role)
            {
                var subs = tabs.FirstOrDefault(t => t.Title.StartsWith(role, StringComparison.Ordinal))?.SubTabs;
                Assert.False(subs?[0].Off ?? false);   // Both goes with either
                Assert.False(subs?[1].Off ?? false);   // the mode in force
                return subs?[2].Off ?? false;
            }
        }
    }

    [Theory]
    [InlineData("https://api.anthropic.com/v1", SamplingText.ClaudeApiCaption, false)]
    [InlineData("https://api.openai.com/v1", SamplingText.OpenAIApiCaption, false)]
    [InlineData("http://claude-code.localhost/v1", SamplingText.ClaudeCodeCaption, false)]
    [InlineData("https://generativelanguage.googleapis.com/v1beta/openai", SamplingText.GeminiCaption, false)]
    [InlineData("https://openrouter.ai/api/v1", null, true)]
    [InlineData("http://127.0.0.1:8000/v1", null, false)]
    public void TheServer_DecidesWhatIsIgnored_AndWhetherOnlyTheModelsOwnGoOut(string url, string? ignored, bool ownOnly)
    {
        var current = SamplingMenu.Current.Of(new LlmEndpoint(new Uri(url), "m", "k", "configured"), null);
        Assert.Equal(new SamplingMenu.Current("m", null, ignored, ownOnly), current);
        var tabs = SamplingMenu.Page(null, current).Tabs!;
        Assert.Equal("  Model    m\n" + (ignored is null ? "– Card     none known for this model" : "  " + ignored), tabs[0].Caption);
        Assert.Equal(ignored ?? (ownOnly ? SamplingText.OpenRouterAnyCaption : SamplingText.AnyModelCaption), tabs[1].Caption);
    }

    [Fact]
    public void OnOpenRouter_ThisModelsRows_ShowNoValueOfAnyModels()
    {
        // 2026-12-26: they read as sent, and only the model's own are (LlmSampling.Resolve's ownOnly).
        var map = With(("m", new() { TopK = 5 }), ("*", new() { Temperature = 0.7, Extra = new() { ["mirostat"] = Json("1") } })).LlmSampling;
        var sent = SamplingMenu.Page(map, new("m", OwnOnly: true)).Rows.Select(Markup.Remove).ToList();
        Assert.EndsWith(SamplingText.ServerDefault, sent[0], StringComparison.Ordinal);
        Assert.EndsWith("5", sent[2], StringComparison.Ordinal);
        Assert.EndsWith("(none)", sent[SamplingMenu.ExtraRow], StringComparison.Ordinal);
        Assert.DoesNotContain(SamplingMenu.Lines(map, new("m", OwnOnly: true)), l => l.Contains(SamplingText.FromAny, StringComparison.Ordinal));
        Assert.EndsWith("0.7 (from Any model)", Markup.Remove(SamplingMenu.Page(map, new("m")).Rows[0]), StringComparison.Ordinal);
    }

    [Fact]
    public void Summary_NamesTheModelsWithOverrides_AnyModelFirst()
    {
        Assert.Equal(SamplingText.ServerDefaults, SamplingText.Summary(null));
        Assert.Equal("Any model, gemma, qwen3", SamplingText.Summary(With(("qwen3", new() { TopK = 1 }), ("gemma", new() { TopK = 1 }), ("*", new() { TopK = 1 }), ("empty", new())).LlmSampling));
        Assert.Equal("Any model, gemma, qwen3", SettingsMenu.FieldValue(SettingsField.LlmSampling, With(("qwen3", new() { TopK = 1 }), ("gemma", new() { TopK = 1 }), ("*", new() { TopK = 1 })), ""));
        Assert.Equal("Your values", SettingsMenu.FieldName(SettingsField.LlmSampling));
        Assert.Contains(SettingsField.LlmSampling, SettingsMenu.TabFields[(int)SettingsTab.LocalSampling]);   // Common from 2026-12-18 until 2026-12-30
        Assert.False(SettingsMenu.RefusedMidTurn(SettingsField.LlmSampling));
    }

    [Fact]
    public void Lines_ShowOwnInheritedAndDefaultValues()
    {
        var map = With(("mistral", new() { Temperature = 0.6 }), ("*", new() { Temperature = 0.7, TopP = 0.9, Extra = new() { ["mirostat"] = Json("1") } })).LlmSampling;
        var lines = SamplingMenu.Lines(map, new("mistral")).ToList();
        int w = SamplingText.LabelWidth;
        Assert.Equal("This model: mistral", lines[0]);
        Assert.Equal("    Model    mistral", lines[1]);
        Assert.Equal("  – Card     none known for this model", lines[2]);
        Assert.Equal("  " + "temperature".PadRight(w) + "0.6", lines[3]);
        Assert.Equal("  " + "top_p".PadRight(w) + "0.9 (from Any model)", lines[4]);
        Assert.Equal("  " + "top_k".PadRight(w) + SamplingText.ServerDefault, lines[5]);
        Assert.Equal("  " + SamplingText.ExtraRowName.PadRight(w) + """{"mirostat":1} (from Any model)""", lines[11]);   // seed over it since 2026-12-30
        Assert.Equal(SamplingText.AnyModelTabTitle, lines[12]);
        Assert.Equal("  " + SamplingText.AnyModelCaption, lines[13]);
        Assert.Equal("  " + "temperature".PadRight(w) + "0.7", lines[14]);
    }

    [Fact]
    public void Lines_AnotherModelWithACard_IsNotSaidToBeInUse()
    {
        var map = With(("qwen3-8b", new() { TopK = 5 })).LlmSampling;
        var lines = SamplingMenu.Lines(map, new("mistral"), new(SamplingMode.Thinking, Cards: true, Local: false)).ToList();
        int other = lines.IndexOf("Other model: qwen3-8b");
        Assert.Equal("    Model    qwen3-8b, not the current model; applies when you switch to it", lines[other + 1]);
        Assert.Equal("  ◐ Card     partly applies for thinking, all but top_k · Qwen3", lines[other + 2]);
        Assert.EndsWith("0.6 (card)", lines[other + 3], StringComparison.Ordinal);
        Assert.DoesNotContain(lines, l => l.Contains("in use", StringComparison.Ordinal));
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
        Assert.Contains(SamplingText.ClearedNotice("mistral-7b", "temperature", SamplingText.ServerDefault), rig.Console.Output);
        Assert.Equal(3, rig.Refreshed);
    }

    [Fact]
    public async Task OnThePane_TheAnyModelTab_AndTheExtraBody_AndClearAfterAYes()
    {
        using var rig = new Rig(_dir, Qwen);
        rig.Push(Keys.Tab);                                        // any model: Tab, since → walks the sub-tabs (2026-12-07)
        for (int i = 0; i < SamplingMenu.ExtraRow; i++)
        {
            rig.Push(Keys.Down);
        }

        rig.Push(Keys.Enter);
        rig.Type("""{"model":"x"}""");
        rig.Push(Keys.Enter);                                      // refused: reserved
        rig.Push(Keys.Enter);
        rig.Type("""{"mirostat":7}""");
        rig.Push(Keys.Enter);                                      // saved
        rig.Push(Keys.Down, Keys.Down, Keys.Enter, Keys.Char('y'), Keys.Enter);   // past the turn-off row: clear, yes
        rig.Push(Keys.Escape);

        await rig.Menu.ShowAsync(CancellationToken.None);

        Assert.Null(rig.Settings.Current.LlmSampling);
        Assert.Contains(SamplingText.SavedNotice("*", SamplingText.ExtraRowName, """{"mirostat":7}"""), rig.Console.Output);
        Assert.Contains(SamplingText.ClearedAllNotice("*"), rig.Console.Output);
        Assert.Contains("the Any model tab", rig.Console.Output, StringComparison.Ordinal);   // never "for *"
        Assert.Contains(SamplingText.AnyModelTabTitle, rig.Console.Output);
    }

    [Fact]
    public async Task OnThePane_AnotherModel_OpensFromTheList_IsEdited_AndEscGoesBackToItsRow()
    {
        using var rig = new Rig(_dir, Qwen);
        rig.Settings.Update(d => d.LlmSampling = With(("alpha", new() { TopK = 1 }), ("beta", new() { TopK = 2 })).LlmSampling);
        rig.Push(Keys.Tab, Keys.Tab, Keys.Down, Keys.Enter);        // the list, beta
        rig.Push(Keys.Right, Keys.Enter);                           // its Thinking tab, temperature
        rig.Type("0.5");
        rig.Push(Keys.Enter, Keys.Escape, Keys.Char(' '), Keys.Escape);   // back on beta's row: Space switches it off

        await rig.Menu.ShowAsync(CancellationToken.None);

        var map = rig.Settings.Current.LlmSampling!;
        Assert.Equal(0.5, map["beta"].Thinking!.Temperature);
        Assert.True(map["beta"].Off);
        Assert.False(map["alpha"].Off);
        Assert.False(map.ContainsKey("mistral-7b"));
        Assert.Contains("Other models²", rig.Console.Output, StringComparison.Ordinal);
        Assert.Contains(SamplingText.ModelTitle("beta"), rig.Console.Output, StringComparison.Ordinal);
        Assert.Contains(SamplingText.SavedNotice("beta (thinking)", "temperature", "0.5"), rig.Console.Output, StringComparison.Ordinal);
    }

    // ── The last-10 review's fixes (2026-12-26) ─────────────────────────────

    [Fact]
    public void OnOpenRouter_AnotherModelsPage_ShowsItsOwnValuesAlone()   // #8
    {
        var map = With(("qwen3-8b", new() { TopP = 0.9 }), ("*", new() { TopK = 7, Extra = new() { ["mirostat"] = Json("1") } })).LlmSampling;
        var current = new SamplingMenu.Current("m", OwnOnly: true);
        var view = new SamplingMenu.View(SamplingMode.Thinking, Cards: true, Local: false);
        var page = SamplingMenu.ModelPage(map, "qwen3-8b", 0, view, current);
        var rows = page.Rows.Select(Markup.Remove).ToList();
        Assert.EndsWith(SamplingText.ServerDefault, rows[0], StringComparison.Ordinal);   // neither the card's
        Assert.EndsWith("0.9", rows[1], StringComparison.Ordinal);
        Assert.EndsWith(SamplingText.ServerDefault, rows[2], StringComparison.Ordinal);   // nor Any model's
        Assert.EndsWith(SamplingText.NoExtra, rows[SamplingMenu.ExtraRow], StringComparison.Ordinal);
        Assert.Equal("✗ Card     doesn't apply: cards go to local servers only · Qwen3", CardLineOf(page));
        var lines = SamplingMenu.Lines(map, current, view).SkipWhile(l => l != "Other model: qwen3-8b").ToList();
        Assert.DoesNotContain(lines, l => l.Contains(SamplingText.FromAny, StringComparison.Ordinal) || l.Contains(SamplingText.FromCard, StringComparison.Ordinal));
    }

    [Fact]
    public void AnotherModel_ShowsTheModeReasoningAsksFor_NotTheCurrentModelsLevels()   // #47
    {
        var effective = With(("other", new() { Thinking = new() { TopK = 1 }, NoThinking = new() { TopK = 2 } }));
        effective.LlmReasoning = "medium";
        var view = SamplingMenu.View.Of(effective, local: true, ReasoningChoices.NoneOnly);   // the current model never thinks
        Assert.Equal(SamplingMode.NoThinking, view.InForce);
        Assert.EndsWith("1 " + SamplingText.FromSet(SamplingMode.Thinking), Markup.Remove(SamplingMenu.ModelPage(effective.LlmSampling, "other", 0, view).Rows[2]), StringComparison.Ordinal);
        Assert.Contains(SamplingMenu.Lines(effective.LlmSampling, new("m"), view), l => l.EndsWith("1 " + SamplingText.FromSet(SamplingMode.Thinking), StringComparison.Ordinal));
    }

    [Fact]
    public void WhileTheVariableRules_NothingIsInUse_AndEachCaptionSaysSo()   // #53
    {
        var map = With(("m", new() { Temperature = 0.7, Off = true }), ("other", new() { TopK = 1 })).LlmSampling;
        var current = new SamplingMenu.Current("m", OverriddenBy: EnvironmentOverrides.LlmSamplingVariable);
        string says = SamplingText.OverriddenCaption(EnvironmentOverrides.LlmSamplingVariable);
        var tabs = SamplingMenu.Page(map, current).Tabs!;
        Assert.Equal([SamplingText.ModelLine("m") + "\n  " + says, says], tabs.Take(2).Select(t => t.Caption));
        Assert.All(tabs.Take(2).SelectMany(t => t.SubTabs!), t => Assert.False(t.Off));
        Assert.Equal(SamplingText.OtherModelLine("other") + "\n  " + says, SamplingMenu.ModelPage(map, "other", 0, SamplingMenu.View.Plain, current).Caption);
        Assert.Equal(SamplingText.OpenAIApiCaption, SamplingMenu.Page(map, current with { Ignored = SamplingText.OpenAIApiCaption }).Tabs![1].Caption);   // sent nothing, the variable included
    }

    [Fact]
    public async Task OnThePane_TheVariable_IsNamedInTheCaption()   // #53
    {
        using var rig = new Rig(_dir, Qwen, EnvironmentOverrides.LlmSamplingVariable);
        rig.Push(Keys.Escape);
        await rig.Menu.ShowAsync(CancellationToken.None);
        Assert.Contains(EnvironmentOverrides.LlmSamplingVariable + " is what is sent", rig.Console.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnTheList_ASecondSpace_SwitchesTheSameModel_ThoughTheFirstEmptiedIt()   // #32
    {
        using var rig = new Rig(_dir, Qwen);
        rig.Settings.Update(d => d.LlmSampling = With(("alpha", new() { Off = true }), ("beta", new() { Temperature = 0.6 })).LlmSampling);
        rig.Push(Keys.Tab, Keys.Tab, Keys.Char(' '), Keys.Char(' '), Keys.Escape);

        await rig.Menu.ShowAsync(CancellationToken.None);

        Assert.True(rig.Settings.Current.LlmSampling!["alpha"].Off);
        Assert.False(rig.Settings.Current.LlmSampling["beta"].Off);
    }

    [Fact]
    public async Task OnTheList_TheLastOneTurnedOn_StaysToBeTurnedOff_AndDelLetsItGo()   // #32
    {
        using var rig = new Rig(_dir, Qwen);
        rig.Settings.Update(d => d.LlmSampling = With(("alpha", new() { Off = true })).LlmSampling);
        rig.Push(Keys.Tab, Keys.Tab, Keys.Char(' '), Keys.Delete);   // on: nothing left of it, still listed; Del: gone, Any model on show
        rig.Push(Keys.Enter);
        rig.Type("0.3");
        rig.Push(Keys.Enter, Keys.Escape);

        await rig.Menu.ShowAsync(CancellationToken.None);

        Assert.Equal(0.3, Assert.Single(rig.Settings.Current.LlmSampling!, p => p.Key == "*").Value.Temperature);
        Assert.Single(rig.Settings.Current.LlmSampling!);
    }

    [Fact]
    public void TheExtraBodysRow_ListsEveryLayerThatAddsAKey()   // #65
    {
        var any = new LlmSamplingEntry { Extra = new() { ["mirostat"] = Json("1"), ["typical_p"] = Json("0.5") }, Thinking = new() { Extra = new() { ["mirostat"] = Json("2") } } };
        var entry = new LlmSamplingEntry { Extra = new() { ["top_a"] = Json("0.2") }, Thinking = new() { Extra = new() { ["typical_p"] = Json("0.9") } } };
        Assert.Equal("""{"top_a":0.2} · {"typical_p":0.9} (from Thinking) · {"mirostat":2} (from Any model)""", SamplingText.ExtraValue(entry, any, anyTab: false));
        Assert.Equal("""{"typical_p":0.9} · {"top_a":0.2} (from Both) · {"mirostat":2} (from Any model)""", SamplingText.ExtraValue(entry, any, anyTab: false, SamplingMode.Thinking));
        Assert.Equal("""{"top_a":0.2} (from Both) · {"mirostat":1,"typical_p":0.5} (from Any model)""", SamplingText.ExtraValue(entry, any, anyTab: false, SamplingMode.NoThinking));
        Assert.Equal(SamplingText.NoExtra, SamplingText.ExtraValue(null, null, anyTab: false));

        // What the row says is what goes out.
        var sent = LlmSampling.Resolve(With(("m", entry), ("*", any)), "m", local: true, SamplingMode.Thinking).Extra;
        Assert.Equal(["mirostat 2", "top_a 0.2", "typical_p 0.9"], sent.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + " " + p.Value.GetRawText()));
    }

    [Theory]
    [InlineData("mistral-7b", SamplingMode.Both, "temperature cleared, now 0.7 (from Any model)")]
    [InlineData("mistral-7b", SamplingMode.Thinking, "temperature cleared, now 0.4 (from Both)")]
    [InlineData("qwen3-8b", SamplingMode.Both, "temperature cleared, now 0.7 (from Any model)")]
    [InlineData("*", SamplingMode.Both, "temperature cleared")]
    public void AClearedValue_AndARefusedOne_NameWhatFillsTheRow(string key, SamplingMode sub, string says)   // #45, #67
    {
        using var rig = new Rig(_dir, Qwen);
        rig.Settings.Update(d => d.LlmSampling = With(("mistral-7b", new() { Temperature = 0.4, Thinking = new() { Temperature = 0.5 }, Off = false }), ("qwen3-8b", new() { Temperature = 0.6 }), ("*", new() { Temperature = 0.7 })).LlmSampling);
        if (sub == SamplingMode.Both)
        {
            rig.Settings.Update(d => d.LlmSampling!["mistral-7b"].Thinking = null);
        }

        var field = SamplingField.For(SamplingKey.Temperature);
        Assert.True(rig.Menu.SetField(key, field, "", sub));
        Assert.Contains(SamplingText.Named(key, sub) + ": " + says + (says.EndsWith("cleared", StringComparison.Ordinal) ? "\n" : ""), rig.Console.Output.Replace("\r", "").Replace(" \n", "\n"), StringComparison.Ordinal);

        Assert.False(rig.Menu.SetField(key, field, "9", sub));
        string keeping = says.Contains("now ", StringComparison.Ordinal) ? says[(says.IndexOf("now ", StringComparison.Ordinal) + 4)..] : SamplingText.ServerDefault;
        Assert.Contains("keeping " + keeping, rig.Console.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void AClearedValue_OnOpenRouter_FallsBackToTheServer_NeverToAnyModels()   // #45, #8
    {
        using var rig = new Rig(_dir, new LlmEndpoint(new Uri("https://openrouter.ai/api/v1"), "m", "k", "configured"));
        rig.Settings.Update(d => d.LlmSampling = With(("m", new() { Temperature = 0.4 }), ("*", new() { Temperature = 0.7 })).LlmSampling);
        Assert.True(rig.Menu.Quick("temperature clear"));
        Assert.Contains(SamplingText.ClearedNotice("m", "temperature", SamplingText.ServerDefault), rig.Console.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnThePane_AModelClearedOnItsPage_KeepsItOpen_ForANewValue()
    {
        using var rig = new Rig(_dir, Qwen);
        rig.Settings.Update(d => d.LlmSampling = With(("alpha", new() { TopK = 1 })).LlmSampling);
        rig.Push(Keys.Tab, Keys.Tab, Keys.Enter);
        rig.Push([.. Enumerable.Repeat(Keys.Down, SamplingMenu.ExtraRow + 2), Keys.Enter, Keys.Char('y'), Keys.Enter]);   // its clear row, yes
        rig.Push(Keys.Home, Keys.Enter);
        rig.Type("0.4");
        rig.Push(Keys.Enter, Keys.Escape, Keys.Escape);

        await rig.Menu.ShowAsync(CancellationToken.None);

        var entry = Assert.Single(rig.Settings.Current.LlmSampling!);
        Assert.Equal("alpha", entry.Key);
        Assert.Null(entry.Value.TopK);
        Assert.Equal(0.4, entry.Value.Temperature);
    }

    [Fact]
    public async Task OnThePane_DelOnTheList_Asks_AndTheLastOneGone_ShowsAnyModel()
    {
        using var rig = new Rig(_dir, Qwen);
        rig.Settings.Update(d => d.LlmSampling = With(("alpha", new() { TopK = 1 }), ("beta", new() { Thinking = new() { TopK = 2 } })).LlmSampling);
        rig.Push(Keys.Delete);                                                     // on a value row: nothing
        rig.Push(Keys.Tab, Keys.Tab, Keys.Delete, Keys.Enter);                     // the question's cursor is on No
        rig.Push(Keys.Delete, Keys.Char('y'), Keys.Enter);                         // alpha gone, the cursor on beta
        rig.Push(Keys.Delete, Keys.Char('y'), Keys.Enter);                         // beta gone, and the tab with it
        rig.Push(Keys.Enter);
        rig.Type("0.3");
        rig.Push(Keys.Enter, Keys.Escape);                                         // Any model's temperature

        await rig.Menu.ShowAsync(CancellationToken.None);

        var entry = Assert.Single(rig.Settings.Current.LlmSampling!);
        Assert.Equal("*", entry.Key);
        Assert.Equal(0.3, entry.Value.Temperature);
        Assert.Contains(SamplingText.ClearQuestion("alpha"), rig.Console.Output, StringComparison.Ordinal);
        Assert.Contains(SamplingText.ClearWithSetsQuestion("beta"), rig.Console.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Quick_SetsTheConnectedModels_ClearsAField_OrTheWholeEntry()
    {
        using var rig = new Rig(_dir, Qwen, overriddenBy: EnvironmentOverrides.LlmSamplingVariable);
        Assert.True(rig.Menu.Quick("temperature 0.6"));
        Assert.True(rig.Menu.Quick("REPEAT_PENALTY 1.1"));
        Assert.True(rig.Menu.Quick("extra {\"mirostat\":3}"));
        var entry = rig.Settings.Current.LlmSampling!["mistral-7b"];
        Assert.Equal(0.6, entry.Temperature);
        Assert.Equal(1.1, entry.RepetitionPenalty);
        Assert.Equal(3, entry.Extra!["mirostat"].GetInt32());
        Assert.Contains(SettingsMenu.OverrideNotice(EnvironmentOverrides.LlmSamplingVariable), rig.Console.Output);

        Assert.True(rig.Menu.Quick("temperature clear"));
        Assert.Null(rig.Settings.Current.LlmSampling!["mistral-7b"].Temperature);
        Assert.False(rig.Menu.Quick("top_p 2"));
        Assert.False(rig.Menu.Quick("typical_p 0.9"));
        Assert.False(rig.Menu.Quick("temperature"));   // its value, since 2026-12-30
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
        // 🌱's own line (2026-12-30) opens the pane; it and a bare /sampling are one line, so either over the pane only closes it.
        Assert.Equal("/sampling row:seed", ChatScreen.SeedRowLine);
        Assert.Equal(MidTurnClass.Pane, ChatScreen.MidTurnPolicy(SlashCommand.Sampling, "row:seed"));
        Assert.Equal(MidTurnClass.Quick, ChatScreen.MidTurnPolicy(SlashCommand.Sampling, "seed"));
        Assert.True(ChatScreen.SameLine(SlashCommand.Sampling, "row:seed", SlashCommand.Sampling, ""));
        Assert.True(ChatScreen.SameLine(SlashCommand.Sampling, "", SlashCommand.Sampling, "row:seed"));
        Assert.False(ChatScreen.SameLine(SlashCommand.Sampling, "seed", SlashCommand.Sampling, ""));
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
        Assert.Equal("Any model, mistral" + SamplingText.OffMark, SamplingText.Summary(new() { ["mistral"] = new() { Off = true }, ["*"] = new() { TopK = 1 } }));
    }

    [Fact]
    public void TheRows_UnderAnOffAny_ShowTheServerDefault_AndAnOffModelTab_ShowsNoInheritedValue()
    {
        var anyOff = With(("*", new() { Temperature = 0.7, Off = true }));
        Assert.Contains(SamplingText.ServerDefault, SamplingMenu.Rows(anyOff.LlmSampling, "mistral")[0], StringComparison.Ordinal);
        var modelOff = With(("mistral", new() { Off = true }), ("*", new() { Temperature = 0.7 }));
        Assert.DoesNotContain(SamplingText.FromAny, SamplingMenu.Rows(modelOff.LlmSampling, "mistral")[0], StringComparison.Ordinal);
        Assert.Contains(SamplingText.TurnOnRowName, SamplingMenu.Rows(modelOff.LlmSampling, "mistral")[SamplingMenu.ToggleRow], StringComparison.Ordinal);
        Assert.Contains(SamplingText.TurnOffRowName, SamplingMenu.Rows(null, "mistral")[SamplingMenu.ToggleRow], StringComparison.Ordinal);

        var lines = SamplingMenu.Lines(modelOff.LlmSampling, new("mistral")).ToList();
        Assert.Equal("This model: mistral" + SamplingText.OffMark, lines[0]);
        Assert.Equal("  " + SamplingText.ModelLine("mistral"), lines[1]);
        Assert.Equal("    " + SamplingText.OffCaption(anyTab: false), lines[3]);   // after the card's line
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
        Assert.Contains(SamplingText.ThisModelTabTitle + SamplingText.OffMark, rig.Console.Output);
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

        var nested = With(("m", new() { Thinking = new() { TopK = 4, Extra = new() { ["mirostat"] = Json("1") } }, NoThinking = new() { TopK = 6 } }));
        var back = JsonSerializer.Deserialize(JsonSerializer.Serialize(nested, SettingsJsonContext.Default.AppSettingsData), SettingsJsonContext.Default.AppSettingsData)!;
        Assert.Equal(4, back.LlmSampling!["m"].Thinking!.TopK);
        Assert.Equal(6, back.LlmSampling["m"].NoThinking!.TopK);

        var copy = nested.LlmSampling!["m"].Copy();
        Assert.NotSame(nested.LlmSampling["m"].Thinking, copy.Thinking);
        Assert.Equal(1, copy.Thinking!.Extra!["mirostat"].GetInt32());
        Assert.False(new LlmSamplingEntry { NoThinking = new() { TopK = 1 } }.IsEmpty);
        Assert.True(new LlmSamplingEntry { NoThinking = new() }.IsEmpty);
    }

    [Fact]
    public void ThePage_HasTheSubStrip_TheSetLeftOutDim_AndTheCaptionNamesTheCard()
    {
        var server = new ServerSampling(new Dictionary<SamplingKey, double> { [SamplingKey.TopK] = 40 }, ServerSamplingSource.LlamaProps);
        var view = new SamplingMenu.View(SamplingMode.Thinking, Cards: true);
        var page = SamplingMenu.Page(null, new("qwen3-8b", server), view: view);
        var subs = page.Tabs![0].SubTabs!;
        Assert.Equal([("Both", false), ("Thinking", false), ("No thinking", true)], subs.Select(s => (s.Title, s.Off)));
        Assert.Equal("  Model    qwen3-8b\n✓ Card     in use for thinking · Qwen3\n  Server   llama.cpp's /props gives the values marked (server)", subs[1].Caption);
        Assert.Equal("✓ Card     applies for no thinking · Qwen3", subs[2].Caption!.Split('\n')[1]);   // each sub-tab says its own mode's, "in use" the one in force alone
        var other = SamplingMenu.Page(null, new("qwen3-8b"), view: view with { InForce = SamplingMode.NoThinking }).Tabs![0].SubTabs!;
        Assert.Equal([("Both", false), ("Thinking", true), ("No thinking", false)], other.Select(s => (s.Title, s.Off)));   // the same titles, so no tab moves with the mode
        Assert.Equal(["✓ Card     applies for thinking · Qwen3", "✓ Card     in use for no thinking · Qwen3"], other.Skip(1).Select(s => s.Caption!.Split('\n')[1]));
        Assert.All(SamplingMenu.ModelPage(null, "qwen3-8b", 0, view).Tabs!, t => Assert.False(t.Off));   // another model's sets: none is sent, none left out
        Assert.Equal("✗ Card     not in use: Model cards is off (/settings › Local › Sampling) · Qwen3", CardLineOf(SamplingMenu.Page(null, new("qwen3-8b"), view: view with { Cards = false })));
        Assert.Equal("  Model    mistral-7b\n– Card     none known for this model", SamplingMenu.Page(null, new("mistral-7b"), view: view).Tabs![0].Caption);   // no card, no server
        Assert.Equal(SamplingText.AnyModelCaption, page.Tabs[1].Caption);                                                              // * has no card
        Assert.Equal("", MenuPane.CaptionLines(page, 119, MenuPane.CaptionMaxRows)[0].Text);                                                // a blank row over it (2026-12-27, the user's ask)
    }

    /// <summary>
    /// The card's state (2026-12-29, the user's ask: whether a card is applied was not plain), from the values in effect: your copy, the server's own
    /// defaults, part of it, or none and why.
    /// </summary>
    [Fact]
    public void TheCardLine_SaysHowMuchOfTheCardIsInEffect_AndWhy()
    {
        var qwen = SamplingCards.Qwen3;
        string Line(LlmSamplingEntry? entry = null, LlmSamplingEntry? any = null, ServerSampling? server = null, SamplingMode mode = SamplingMode.Thinking, bool on = true, bool local = true, bool off = false) =>
            SamplingText.CardLine(qwen, SamplingText.StateOf(qwen, entry, any, server, mode, on, local, off), mode, current: true);
        var copied = new LlmSamplingEntry();
        SamplingMenu.PlanCard(copied, qwen)!.Apply(copied);
        static ServerSampling Reported(double temperature, double topP, double topK, double minP) => new(new Dictionary<SamplingKey, double>
        {
            [SamplingKey.Temperature] = temperature, [SamplingKey.TopP] = topP, [SamplingKey.TopK] = topK, [SamplingKey.MinP] = minP,
        }, ServerSamplingSource.LlamaProps);

        Assert.Equal("✓ Card     in use for thinking · Qwen3", Line());
        Assert.Equal("✓ Card     in use for no thinking · Qwen3", Line(mode: SamplingMode.NoThinking));
        Assert.Equal("✓ Card     in use for thinking, from your saved copy · Qwen3", Line(copied));
        Assert.Equal("✓ Card     in use for thinking, from your saved copy · Qwen3", Line(copied, on: false));            // the switch says nothing of your own sets
        Assert.Equal("✓ Card     in use for thinking, as the server's own defaults · Qwen3", Line(server: Reported(0.6, 0.95, 20, 0), on: false));   // the embedded launch
        Assert.Equal("✓ Card     in use for thinking, as the server's own defaults · Qwen3", Line(copied, server: Reported(0.6, 0.95, 20, 0), off: true));   // an off tab sends none of its own
        Assert.Equal("◐ Card     partly in use for thinking, all but min_p · Qwen3", Line(server: Reported(0.6, 0.95, 20, 0.05), on: false));
        Assert.Equal("◐ Card     partly in use for thinking, all but min_p · Qwen3", Line(server: new(new Dictionary<SamplingKey, double>
        {
            [SamplingKey.Temperature] = 0.6, [SamplingKey.TopP] = 0.95, [SamplingKey.TopK] = 20,
        }, ServerSamplingSource.OllamaShow), on: false));   // the card's 0 is not an unset field
        Assert.Equal("◐ Card     partly in use for thinking, all but temperature and top_p · Qwen3", Line(new() { Temperature = 1, TopP = 0.5 }));
        Assert.Equal("◐ Card     partly in use for thinking, all but temperature · Qwen3", Line(any: new() { Temperature = 1 }));   // Any model's is yours too
        Assert.Equal("✗ Card     not in use: your own values replace it · Qwen3", Line(new() { Temperature = 1, TopP = 0.5, TopK = 1, MinP = 0.5 }));
        Assert.Equal("✗ Card     not in use: your own values replace it · Qwen3", Line(new() { Temperature = 1, TopP = 0.5, TopK = 1, MinP = 0.5 }, on: false));
        Assert.Equal("✗ Card     not in use: Model cards is off (/settings › Local › Sampling) · Qwen3", Line(on: false));
        Assert.Equal("✗ Card     not in use: cards go to local servers only · Qwen3", Line(local: false));
        Assert.Equal("✗ Card     not in use: this tab is off · Qwen3", Line(copied, off: true));
        Assert.Contains("(/settings › Local › " + SettingsMenu.TabTitles[(int)SettingsTab.LocalSampling] + ")", SamplingText.CardsOffWhy, StringComparison.Ordinal);
        Assert.EndsWith(" › Local", SettingsMenu.GroupCrumb(SettingsTab.LocalSampling), StringComparison.Ordinal);
        Assert.StartsWith(SettingsMenu.FieldName(SettingsField.LlmSamplingCards), SamplingText.CardsOffWhy, StringComparison.Ordinal);

        // A mode's set over Both, as they are sent, though Both's row leads with its own value.
        Assert.Equal("✓ Card     in use for thinking, from your saved copy · Qwen3", Line(new() { Temperature = 0.1, Thinking = copied.Thinking, NoThinking = copied.NoThinking }));

        // A one-set card reads the same in both modes, and copied means both of your sets.
        var one = new SamplingCard("One", new() { Temperature = 1 }, new() { Temperature = 1 });
        Assert.All(new[] { SamplingMode.Thinking, SamplingMode.NoThinking }, m => Assert.Equal(SamplingText.CardUse.InUse, SamplingText.StateOf(one, null, null, null, m, true, true, false).Use));
        Assert.True(SamplingMenu.CardCopied(copied, qwen));
        Assert.False(SamplingMenu.CardCopied(new() { Thinking = copied.Thinking }, qwen));
        Assert.False(SamplingMenu.CardCopied(null, qwen));
        Assert.False(SamplingMenu.CardCopied(copied, null));
        Assert.Equal("Card values copied ✓", SamplingText.CardCopiedRowName);
        Assert.Equal("Copy card values", SamplingText.ApplyCardRowName);
    }

    /// <summary>
    /// The caption's lines as drawn (2026-12-29): each on its own row with its columns kept, cut where the window ends, the ✓ in the good color; Both says the mode in
    /// force's; a page without <see cref="MenuPage.CaptionColumns"/> folds the blanks as before; <i>Any model</i>'s sentence still wraps.
    /// </summary>
    [Theory]
    [InlineData(119)]
    [InlineData(40)]
    public void TheCaptionsLines_KeepTheirColumns_CutAtTheWindow(int width)
    {
        var view = new SamplingMenu.View(SamplingMode.NoThinking, Cards: true);
        var page = SamplingMenu.Page(null, new("qwen3-8b"), view: view);
        Assert.Equal("✓ Card     in use for no thinking · Qwen3", CardLineOf(page));   // Both: the mode in force
        var drawn = MenuPane.CaptionLines(page, width, MenuPane.CaptionMaxRows).Select(l => l.Text).ToList();
        Assert.Equal(3, drawn.Count);   // the gap, the model, the card
        Assert.Equal("  Model    qwen3-8b", drawn[1]);
        Assert.StartsWith("✓ Card     in use for no thinking", drawn[2], StringComparison.Ordinal);
        Assert.True(TextCells.Width(drawn[2]) <= width);
        Assert.Equal(width < 41, drawn[2].EndsWith('…'));
        Assert.Equal("✓", page.CaptionGoodMark);
        Assert.DoesNotContain(MenuPane.CaptionLines(page with { CaptionColumns = false }, 119, MenuPane.CaptionMaxRows), l => l.Text.Contains("Card     ", StringComparison.Ordinal));
        var any = SamplingMenu.Page(null, new("qwen3-8b"), SamplingMenu.SamplingTab.Any, view: view);
        Assert.Equal(width < 45 ? 3 : 2, MenuPane.CaptionLines(any, width, MenuPane.CaptionMaxRows).Count);
    }

    /// <summary>Enter on <c>Card values copied ✓</c> saves nothing and asks nothing (2026-12-29).</summary>
    [Fact]
    public async Task OnThePane_TheCopiedRow_DoesNothing()
    {
        using var rig = new Rig(_dir, Carded8b);
        Assert.True(rig.Menu.Quick("card"));
        int refreshed = rig.Refreshed;
        rig.Push([.. Enumerable.Repeat(Keys.Down, SamplingMenu.ExtraRow + 1), Keys.Enter]);
        rig.Push(Keys.Escape);
        await rig.Menu.ShowAsync(CancellationToken.None);
        Assert.Equal(refreshed, rig.Refreshed);
        Assert.Contains(SamplingText.CardCopiedRowName, rig.Console.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("Copy the card's values", rig.Console.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void TheRows_ShowWhatWouldBeSent_DimWithItsSource()
    {
        var view = new SamplingMenu.View(SamplingMode.Thinking, Cards: true);
        var map = With(("qwen3-8b", new() { Temperature = 0.9, Thinking = new() { TopK = 7 } }), ("*", new() { MinP = 0.1 })).LlmSampling;
        var thinking = SamplingMenu.Rows(map, "qwen3-8b", null, SamplingMode.Thinking, view).Select(Markup.Remove).ToList();
        Assert.EndsWith("0.9 " + SamplingText.FromBoth, thinking[0], StringComparison.Ordinal);
        Assert.EndsWith("0.95 " + SamplingText.FromCard, thinking[1], StringComparison.Ordinal);
        Assert.EndsWith("7", thinking[2], StringComparison.Ordinal);                     // its own
        Assert.EndsWith("0.1 (from Any model)", thinking[3], StringComparison.Ordinal);
        Assert.EndsWith(SamplingText.ServerDefault, thinking[4], StringComparison.Ordinal);
        Assert.Equal(SamplingText.ApplyCardRowName, thinking[SamplingMenu.ApplyRow]);
        Assert.Equal(SamplingText.TurnOffRowName, thinking[SamplingMenu.ToggleRowOf(apply: true)]);
        Assert.Equal("Clear all on Thinking", thinking[SamplingMenu.ClearRowOf(apply: true)]);

        var both = SamplingMenu.Rows(map, "qwen3-8b", null, SamplingMode.Both, view).Select(Markup.Remove).ToList();
        Assert.EndsWith("7 " + SamplingText.FromSet(SamplingMode.Thinking), both[2], StringComparison.Ordinal);   // the mode in force's set, seen from Both
        Assert.Equal(SamplingText.ClearRowName, both[SamplingMenu.ClearRowOf(apply: true)]);

        var server = new ServerSampling(new Dictionary<SamplingKey, double> { [SamplingKey.TopK] = 40 }, ServerSamplingSource.LlamaProps);
        Assert.EndsWith("40 (server)", Markup.Remove(SamplingMenu.Rows(null, "mistral-7b", server, SamplingMode.NoThinking, view)[2]), StringComparison.Ordinal);
        Assert.False(SamplingMenu.HasApply("*"));
        Assert.False(SamplingMenu.HasApply("mistral-7b"));   // the server's values are never applied: a card only (2026-12-11)
        Assert.True(SamplingMenu.HasApply("qwen3-8b"));
    }

    [Fact]
    public void PlanCard_FillsTheModeSets_NeverBoth_ListingWhatItReplaces_AndWhatItShadows()
    {
        var entry = new LlmSamplingEntry { TopP = 0.9, Thinking = new() { Temperature = 0.5 } };
        var plan = SamplingMenu.PlanCard(entry, SamplingCards.Qwen3)!;
        Assert.Equal([SamplingText.CardChange(SamplingMode.Thinking, "temperature", 0.5, 0.6)], plan.Changes);
        Assert.Equal([SamplingText.CardShadows("top_p", 0.9)], plan.Shadowed);
        Assert.Equal("Both's top_p 0.9 stops applying here; the card names top_p", plan.Shadowed[0]);
        plan.Apply(entry);
        Assert.Equal(0.6, entry.Thinking!.Temperature);
        Assert.Equal(0.7, entry.NoThinking!.Temperature);
        Assert.Equal(0.9, entry.TopP);                    // Both untouched
        Assert.Null(SamplingMenu.PlanCard(null, null));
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
        Assert.Contains(SamplingText.CardCopiedRowName, rig.Console.Output, StringComparison.Ordinal);   // the row once copied (2026-12-29)
        Assert.Contains("Copy the card's values to qwen3-8b?", rig.Console.Output, StringComparison.Ordinal);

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
        Assert.True(rig.Menu.Quick("NOTHINKING extra {\"mirostat\":1}"));
        Assert.Equal(1, rig.Settings.Current.LlmSampling!["qwen3-8b"].NoThinking!.Extra!["mirostat"].GetInt32());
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

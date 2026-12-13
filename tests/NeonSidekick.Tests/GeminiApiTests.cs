using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Anthropic;
using NeonSidekick.Llm.Gemini;
using NeonSidekick.Llm.Hosted;
using NeonSidekick.Llm.OpenAIPlatform;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// Gemini's own client over the Interactions API (2026-12-11, the hosted-providers plan's section 11): the request steps, the reasoning rows, the
/// stream read as it came live, the one retry and the two resends, and the error lines.
/// </summary>
public class GeminiApiTests
{
    private static string Event(string type, string json) => "event: " + type + "\ndata: " + json + "\n\n";

    private static string Created => Event("interaction.created", "{\"interaction\":{\"model\":\"gemini-3.5-flash-lite\"},\"event_type\":\"interaction.created\"}");

    private static string Completed(string status, string usage = "{\"total_tokens\":711,\"total_input_tokens\":17,\"total_output_tokens\":23,\"total_thought_tokens\":671}") =>
        Event("interaction.completed", "{\"interaction\":{\"status\":\"" + status + "\",\"usage\":" + usage + "},\"event_type\":\"interaction.completed\"}") + "event: done\ndata: [DONE]\n\n";

    private static string Text(int index, string text) =>
        Event("step.start", "{\"index\":" + index + ",\"step\":{\"type\":\"model_output\"},\"event_type\":\"step.start\"}")
        + Event("step.delta", "{\"index\":" + index + ",\"delta\":{\"text\":" + JsonEncodedText.Encode(text).Value.Insert(0, "\"") + "\",\"type\":\"text\"},\"event_type\":\"step.delta\"}")
        + Event("step.stop", "{\"index\":" + index + ",\"event_type\":\"step.stop\"}");

    private static string Thought(int index, string signature, string? summary = null) =>
        Event("step.start", "{\"index\":" + index + ",\"step\":{\"type\":\"thought\"},\"event_type\":\"step.start\"}")
        + (summary is null ? "" : Event("step.delta", "{\"index\":" + index + ",\"delta\":{\"content\":{\"text\":\"" + summary + "\",\"type\":\"text\"},\"type\":\"thought_summary\"},\"event_type\":\"step.delta\"}"))
        + Event("step.delta", "{\"index\":" + index + ",\"delta\":{\"signature\":\"" + signature + "\",\"type\":\"thought_signature\"},\"event_type\":\"step.delta\"}")
        + Event("step.stop", "{\"index\":" + index + ",\"event_type\":\"step.stop\"}");

    private static string Call(int index, string id, string name, string arguments) =>
        Event("step.start", "{\"index\":" + index + ",\"step\":{\"id\":\"" + id + "\",\"type\":\"function_call\",\"name\":\"" + name + "\",\"arguments\":{}},\"event_type\":\"step.start\"}")
        + Event("step.delta", "{\"index\":" + index + ",\"delta\":{\"arguments\":" + JsonEncodedText.Encode(arguments).Value.Insert(0, "\"") + "\",\"type\":\"arguments_delta\"},\"event_type\":\"step.delta\"}")
        + Event("step.stop", "{\"index\":" + index + ",\"event_type\":\"step.stop\"}");

    private static (GeminiChatClient Client, StubHttpMessageHandler Stub, List<string?> Keys) Client(Func<int, HttpResponseMessage> answer, string model = "gemini-3.5-flash-lite", ManualTimeProvider? time = null)
    {
        int n = 0;
        var keys = new List<string?>();
        var stub = new StubHttpMessageHandler().Map("https://generativelanguage.googleapis.com/v1/interactions", (request, _) =>
        {
            keys.Add(request.Headers.TryGetValues("x-goog-api-key", out var values) ? values.Single() : null);
            return Task.FromResult(answer(n++));
        });
        var endpoint = new LlmEndpoint(HostedProviders.Gemini.BaseUrl, model, "AIza-test", "configured");
        return (new GeminiChatClient(endpoint, TimeSpan.FromSeconds(30), new HttpClient(stub), time), stub, keys);
    }

    private static HttpResponseMessage Sse(string body) => StubHttpMessageHandler.Json(HttpStatusCode.OK, body, "text/event-stream");

    private static async Task<List<ChatResponseUpdate>> Stream(GeminiChatClient client, IEnumerable<ChatMessage>? messages = null, ChatOptions? options = null)
    {
        var updates = new List<ChatResponseUpdate>();
        await foreach (var update in client.GetStreamingResponseAsync(messages ?? [new ChatMessage(ChatRole.User, "hi")], options))
        {
            updates.Add(update);
        }

        return updates;
    }

    private static JsonElement Body(StubHttpMessageHandler stub, int index = 0) => JsonDocument.Parse(stub.Requests[index].Body!).RootElement;

    private static List<JsonElement> Steps(StubHttpMessageHandler stub, int index = 0) => Body(stub, index).GetProperty("input").EnumerateArray().ToList();

    [Theory]
    [InlineData("gemini-4-neon", ReasoningEffort.None, "low")]
    [InlineData("gemini-4-neon", ReasoningEffort.ExtraHigh, "xhigh")]
    [InlineData("gemini-4-argon", ReasoningEffort.ExtraHigh, "high")]
    [InlineData("gemini-3.8-flash", ReasoningEffort.None, "low")]
    [InlineData("gemini-3.5-flash-lite", ReasoningEffort.None, "minimal")]
    [InlineData("gemini-3.1-flash-lite-preview", ReasoningEffort.None, "minimal")]   // a preview on its base's row
    [InlineData("gemini-2.5-flash-preview-09-2025", ReasoningEffort.None, "low")]    // a dated id on its base's row
    [InlineData("gemini-2.5-flash-lite", ReasoningEffort.None, null)]                // its own row, never 2.5 Flash's
    [InlineData("gemini-flash-latest", ReasoningEffort.Medium, "medium")]            // an alias: the unknown row
    public void TheThinkingLevel_FollowsTheModelsRow(string model, ReasoningEffort effort, string? expected)
    {
        Assert.Equal(expected, GeminiModelRules.For(model).Level(effort));
    }

    [Fact]
    public async Task TheRequest_IsStateless_KeyInItsHeader_ThoughtsEveryTurn_FirstInATurn()
    {
        var (client, stub, keys) = Client(_ => Sse(Created + Text(0, "ok") + Completed("completed")));
        var earlier = new ChatMessage(ChatRole.Assistant, [
            new TextContent("Let me check."),                                                                // text before its thought
            new TextReasoningContent("pondering"), new TextReasoningContent("") { ProtectedData = GeminiRequest.ThoughtPrefix + "sig1" },
            new FunctionCallContent("c1", "mcp server__look", new Dictionary<string, object?> { ["q"] = "x" }),
        ]);
        var messages = new List<ChatMessage>
        {
            new(ChatRole.System, "be terse"),
            new(ChatRole.User, "go"),
            earlier,
            new(ChatRole.Tool, [new FunctionResultContent("c1", "found")]),
            new(ChatRole.Assistant, "done"),
            new(ChatRole.User, "again"),   // a new turn: the earlier turn's thought still goes back
        };

        await Stream(client, messages, new ChatOptions { Reasoning = new ReasoningOptions { Effort = ReasoningEffort.Medium } });

        var body = Body(stub);
        Assert.False(body.GetProperty("store").GetBoolean());
        Assert.True(body.GetProperty("stream").GetBoolean());
        Assert.Equal("be terse", body.GetProperty("system_instruction").GetString());
        Assert.Equal("medium", body.GetProperty("generation_config").GetProperty("thinking_level").GetString());
        Assert.False(body.TryGetProperty("max_output_tokens", out _));
        Assert.Equal("AIza-test", Assert.Single(keys));
        Assert.Null(stub.Requests[0].Authorization);
        Assert.DoesNotContain("key=", stub.Requests[0].Uri.Query, StringComparison.Ordinal);
        var steps = Steps(stub);
        Assert.Equal(["user_input", "thought", "model_output", "function_call", "function_result", "model_output", "user_input"], steps.Select(s => s.GetProperty("type").GetString()));
        Assert.Equal("sig1", steps[1].GetProperty("signature").GetString());
        Assert.Equal("pondering", steps[1].GetProperty("summary")[0].GetProperty("text").GetString());
        Assert.Equal(AnthropicRequest.ToolName("mcp server__look"), steps[3].GetProperty("name").GetString());
        Assert.Equal("x", steps[3].GetProperty("arguments").GetProperty("q").GetString());
        Assert.Equal("found", steps[4].GetProperty("result").GetString());
        Assert.False(steps[4].TryGetProperty("is_error", out _));
    }

    [Fact]
    public async Task AnUnsignedCall_GoesAsText_AReceivedOne_AsACall_AndAMissingResult_IsAnError()
    {
        var (client, stub, _) = Client(_ => Sse(Created + Text(0, "ok") + Completed("completed")));
        var received = new FunctionCallContent("c2", "get_time", new Dictionary<string, object?>()) { AdditionalProperties = new() { [GeminiRequest.ReceivedKey] = true } };
        var messages = new List<ChatMessage>
        {
            new(ChatRole.User, "go"),
            new(ChatRole.Assistant, [new FunctionCallContent("c1", "recall_memory", new Dictionary<string, object?> { ["q"] = "a" })]),   // restored: no signature
            new(ChatRole.Tool, [new FunctionResultContent("c1", "nothing")]),
            new(ChatRole.Assistant, [received]),   // thinking off: marked received, no result (a cut turn)
            new(ChatRole.User, "and?"),
        };

        await Stream(client, messages);

        var steps = Steps(stub);
        Assert.DoesNotContain(steps, s => s.GetProperty("type").GetString() == "function_call" && s.GetProperty("id").GetString() == "c1");
        Assert.Contains(steps, s => s.GetProperty("type").GetString() == "user_input"
            && s.GetProperty("content")[0].GetProperty("text").GetString()!.Contains("Tool call: recall_memory {\"q\":\"a\"}\nTool result: nothing", StringComparison.Ordinal));
        Assert.Contains(steps, s => s.GetProperty("type").GetString() == "function_call" && s.GetProperty("id").GetString() == "c2");
        var missing = steps.Single(s => s.GetProperty("type").GetString() == "function_result");
        Assert.Equal(AnthropicRequest.MissingResult, missing.GetProperty("result").GetString());
        Assert.True(missing.GetProperty("is_error").GetBoolean());
    }

    private static List<JsonElement> Written(IReadOnlyList<ChatMessage> messages, bool withoutThinking = false) =>
        JsonDocument.Parse(GeminiRequest.Write(messages, null, "gemini-3.5-flash-lite", withoutThinking)).RootElement.GetProperty("input").EnumerateArray().ToList();

    private static FunctionCallContent Received(string id) =>
        new(id, "get_time", new Dictionary<string, object?>()) { AdditionalProperties = new() { [GeminiRequest.ReceivedKey] = true } };

    /// <summary>A call whose step never stopped before interaction.completed (2026-12-12 review #4): stopped at the finish, never dropped.</summary>
    [Fact]
    public async Task ACallStillOpen_AtTheFinish_IsStillACall()
    {
        string open = Event("step.start", "{\"index\":0,\"step\":{\"id\":\"c1\",\"type\":\"function_call\",\"name\":\"get_time\",\"arguments\":{}},\"event_type\":\"step.start\"}")
            + Event("step.delta", "{\"index\":0,\"delta\":{\"arguments\":\"{\\\"zone\\\":\\\"UTC\\\"}\",\"type\":\"arguments_delta\"},\"event_type\":\"step.delta\"}");
        var (client, _, _) = Client(_ => Sse(Created + open + Completed("requires_action")));

        var reply = (await Stream(client, options: new ChatOptions { Tools = [AIFunctionFactoryless.Named("get_time")] })).ToChatResponse();

        var call = Assert.Single(reply.Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>());
        Assert.Equal(("c1", "get_time"), (call.CallId, call.Name));
        Assert.Equal("UTC", call.Arguments!["zone"]?.ToString());
        Assert.Equal(ChatFinishReason.ToolCalls, reply.FinishReason);
    }

    /// <summary>A result past a user's text (2026-12-12 review #8): its call already answered as missing, the late result goes as text, never twice.</summary>
    [Fact]
    public void AResult_AfterItsCallWasClosed_GoesAsText()
    {
        var steps = Written(
        [
            new(ChatRole.User, "go"),
            new(ChatRole.Assistant, [Received("cA")]),
            new(ChatRole.User, "meanwhile"),
            new(ChatRole.Tool, [new FunctionResultContent("cA", "late")]),
        ]);

        var result = Assert.Single(steps, s => s.GetProperty("type").GetString() == "function_result");
        Assert.Equal(AnthropicRequest.MissingResult, result.GetProperty("result").GetString());
        Assert.Contains(steps, s => s.GetProperty("type").GetString() == "user_input"
            && s.GetProperty("content").EnumerateArray().Any(p => p.GetProperty("text").GetString() == "Tool result: late"));
    }

    /// <summary>
    /// The resend without thinking (2026-12-12 review #10): an earlier turn's received call goes as text, as Write's rule says, and as a call in a
    /// normal request; the turn in flight keeps its received call a call either way.
    /// </summary>
    [Fact]
    public void AReceivedCall_GoesAsText_OnTheResend_ButInTheTurnInFlight()
    {
        List<ChatMessage> earlier =
        [
            new(ChatRole.User, "go"),
            new(ChatRole.Assistant, [Received("c1")]),
            new(ChatRole.Tool, [new FunctionResultContent("c1", "noon")]),
            new(ChatRole.Assistant, "noon"),
            new(ChatRole.User, "again"),
        ];
        static bool AsCall(List<JsonElement> steps, string id) => steps.Any(s => s.GetProperty("type").GetString() == "function_call" && s.GetProperty("id").GetString() == id);

        Assert.True(AsCall(Written(earlier), "c1"));
        var resent = Written(earlier, withoutThinking: true);
        Assert.False(AsCall(resent, "c1"));
        Assert.Contains(resent, s => s.GetProperty("type").GetString() == "user_input"
            && s.GetProperty("content")[0].GetProperty("text").GetString()!.Contains("Tool call: get_time {}\nTool result: noon", StringComparison.Ordinal));

        List<ChatMessage> inFlight =
        [
            new(ChatRole.User, "go"),
            new(ChatRole.Assistant, [Received("c2")]),
            new(ChatRole.Tool, [new FunctionResultContent("c2", "noon")]),
        ];
        Assert.True(AsCall(Written(inFlight, withoutThinking: true), "c2"));
    }

    [Fact]
    public async Task TheStream_ReadsThoughts_ParallelCalls_AndCountsThinkingAsOutput()
    {
        string stream = Created + Thought(0, "sigA", "Weighing it") + Call(1, "c1", "get_time", "{\"zone\":\"UTC\"}") + Call(2, "c2", "get_weather", "{\"city\":\"Paris\"}")
            + Completed("requires_action");
        var (client, _, _) = Client(_ => Sse(stream));

        var updates = await Stream(client, options: new ChatOptions { Tools = [AIFunctionFactoryless.Named("get_time"), AIFunctionFactoryless.Named("get_weather")] });

        var reply = updates.ToChatResponse();
        Assert.Equal(ChatFinishReason.ToolCalls, reply.FinishReason);
        var reasoning = reply.Messages.SelectMany(m => m.Contents).OfType<TextReasoningContent>().ToList();
        Assert.Equal("Weighing it", string.Concat(reasoning.Select(r => r.Text)));
        Assert.Contains(reasoning, r => r.ProtectedData == GeminiRequest.ThoughtPrefix + "sigA");
        var calls = reply.Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>().ToList();
        Assert.Equal(["get_time", "get_weather"], calls.Select(c => c.Name));
        Assert.Equal("Paris", ((JsonElement)calls[1].Arguments!["city"]!).GetString());
        Assert.True(calls[0].AdditionalProperties!.ContainsKey(GeminiRequest.ReceivedKey));
        var usage = Assert.Single(updates.SelectMany(u => u.Contents).OfType<UsageContent>()).Details;
        Assert.Equal(17, usage.InputTokenCount);
        Assert.Equal(694, usage.OutputTokenCount);   // 23 + 671: thinking outside output on Gemini, inside it in the app
        Assert.Equal(671, usage.ReasoningTokenCount);
        Assert.Contains(updates, StreamProgress.IsMarker);
    }

    [Fact]
    public async Task ACutStream_IsACut_AndAnErrorEvent_AfterText_IsRaised()
    {
        var (cut, _, _) = Client(_ => Sse(Created + Text(0, "half")));
        Assert.Equal(GeminiApiText.StreamCut, (await Assert.ThrowsAsync<IOException>(() => Stream(cut))).Message);

        var (failed, stub, _) = Client(_ => Sse(Created + Text(0, "half") + Event("error", "{\"error\":{\"code\":\"https://errors/too_many_requests\",\"message\":\"busy\"},\"event_type\":\"error\"}")));
        var error = await Assert.ThrowsAsync<GeminiApiException>(() => Stream(failed));
        Assert.Equal("too_many_requests", error.ErrorType);
        Assert.Single(stub.Requests);   // something streamed first: never resent
    }

    [Theory]
    [InlineData("incomplete")]
    [InlineData("requires_continuation")]
    public async Task ACutShortReply_IsLength(string status)
    {
        var (client, _, _) = Client(_ => Sse(Created + Text(0, "part") + Completed(status)));
        Assert.Equal(ChatFinishReason.Length, (await Stream(client)).ToChatResponse().FinishReason);
    }

    [Fact]
    public async Task A503_IsTriedOnce_After20sAtMost_AndA429ToTheDailyReset_Never()
    {
        var time = new ManualTimeProvider();
        var (client, stub, _) = Client(n =>
        {
            if (n > 0)
            {
                return Sse(Created + Text(0, "ok") + Completed("completed"));
            }

            var busy = StubHttpMessageHandler.Json(HttpStatusCode.ServiceUnavailable, "{\"error\":{\"code\":503,\"message\":\"high demand\",\"status\":\"UNAVAILABLE\"}}");
            busy.Headers.TryAddWithoutValidation("Retry-After", "30");
            return busy;
        }, time: time);

        var task = Stream(client);
        for (int i = 0; i < 100 && stub.Requests.Count < 2; i++)
        {
            time.Advance(TimeSpan.FromSeconds(5));
            await Task.Delay(10);
        }

        Assert.Equal("ok", (await task).ToChatResponse().Text);
        Assert.Equal(2, stub.Requests.Count);

        var (spent, spentStub, _) = Client(_ =>
        {
            var quota = StubHttpMessageHandler.Json((HttpStatusCode)429, "{\"error\":{\"code\":429,\"message\":\"quota\",\"status\":\"RESOURCE_EXHAUSTED\"}}");
            quota.Headers.TryAddWithoutValidation("Retry-After", "83247");
            return quota;
        });
        var error = await Assert.ThrowsAsync<GeminiApiException>(() => Stream(spent));
        Assert.Equal("quota_exceeded", error.ErrorType);
        Assert.False(error.IsTransient);
        Assert.Single(spentStub.Requests);
    }

    // A 429's body as Google documents it (google.rpc details; the shapes are not proven live): a QuotaFailure and a RetryInfo.
    private static string QuotaBody(string quotaId, string retryDelay) =>
        "{\"error\":{\"code\":429,\"message\":\"You exceeded your current quota.\",\"status\":\"RESOURCE_EXHAUSTED\",\"details\":["
        + "{\"@type\":\"type.googleapis.com/google.rpc.QuotaFailure\",\"violations\":[{\"quotaMetric\":\"generativelanguage.googleapis.com/generate_requests\",\"quotaId\":\""
        + quotaId + "\"}]},{\"@type\":\"type.googleapis.com/google.rpc.RetryInfo\",\"retryDelay\":\"" + retryDelay + "\"}]}}";

    /// <summary>
    /// A spent day read from the body (2026-12-13, review #8): a PerDay quota is never retried and reads as the spent-quota line, over HTTP and as a
    /// stream's error event; a per-minute limit waits its RetryInfo when within 20 s, and past it isn't retried nor called spent.
    /// </summary>
    [Fact]
    public async Task AQuotaInTheBody_PerDayIsSpent_PerMinuteWaitsItsRetryInfo()
    {
        var (daily, dailyStub, _) = Client(_ => StubHttpMessageHandler.Json((HttpStatusCode)429, QuotaBody("GenerateRequestsPerDayPerProjectPerModel-FreeTier", "41s")));
        var spent = await Assert.ThrowsAsync<GeminiApiException>(() => Stream(daily));
        Assert.Equal("quota_exceeded", spent.ErrorType);
        Assert.Single(dailyStub.Requests);
        Assert.Equal(GeminiApiText.QuotaSpent("You exceeded your current quota."), ModelErrorText.Readable(spent));

        string body = QuotaBody("GenerateRequestsPerDayPerProjectPerModel-FreeTier", "41s");
        var (streamed, streamedStub, _) = Client(_ => Sse(Created + Event("error", body[..^1] + ",\"event_type\":\"error\"}")));
        Assert.Equal("quota_exceeded", (await Assert.ThrowsAsync<GeminiApiException>(() => Stream(streamed))).ErrorType);
        Assert.Single(streamedStub.Requests);

        var time = new ManualTimeProvider();
        var (minute, minuteStub, _) = Client(n => n > 0
            ? Sse(Created + Text(0, "ok") + Completed("completed"))
            : StubHttpMessageHandler.Json((HttpStatusCode)429, QuotaBody("GenerateRequestsPerMinutePerProjectPerModel-FreeTier", "3s")), time: time);
        var task = Stream(minute);
        for (int i = 0; i < 100 && minuteStub.Requests.Count < 1; i++)
        {
            await Task.Delay(10);
        }

        time.Advance(TimeSpan.FromSeconds(2));
        await Task.Delay(50);
        Assert.Single(minuteStub.Requests);   // the 3 s aren't up
        for (int i = 0; i < 100 && minuteStub.Requests.Count < 2; i++)
        {
            time.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(10);
        }

        Assert.Equal("ok", (await task).ToChatResponse().Text);

        var (pastCap, longStub, _) = Client(_ => StubHttpMessageHandler.Json((HttpStatusCode)429, QuotaBody("GenerateRequestsPerMinutePerProjectPerModel-FreeTier", "41s")));
        var busy = await Assert.ThrowsAsync<GeminiApiException>(() => Stream(pastCap));
        Assert.NotEqual("quota_exceeded", busy.ErrorType);
        Assert.Equal(TimeSpan.FromSeconds(41), busy.RetryDelay);
        Assert.Single(longStub.Requests);
    }

    [Fact]
    public async Task ARefusedLevel_AndARefusedSignature_EachResendOnce()
    {
        var (client, stub, _) = Client(n => n switch
        {
            0 => StubHttpMessageHandler.Json(HttpStatusCode.BadRequest, "{\"error\":{\"code\":\"invalid_request\",\"message\":\"Thinking level THINKING_LEVEL_XHIGH is not supported for this model\"}}"),
            1 => StubHttpMessageHandler.Json(HttpStatusCode.BadRequest, "{\"error\":{\"code\":\"invalid_request\",\"message\":\"Invalid thought signature.\"}}"),
            _ => Sse(Created + Text(0, "ok") + Completed("completed")),
        });
        var messages = new List<ChatMessage>
        {
            new(ChatRole.User, "go"),
            new(ChatRole.Assistant, [new TextReasoningContent("") { ProtectedData = GeminiRequest.ThoughtPrefix + "old" }, new FunctionCallContent("c1", "get_time", new Dictionary<string, object?>())]),
            new(ChatRole.Tool, [new FunctionResultContent("c1", "noon")]),
            new(ChatRole.Assistant, "noon"),
            new(ChatRole.User, "again"),
        };

        Assert.Equal("ok", (await Stream(client, messages, new ChatOptions { Reasoning = new ReasoningOptions { Effort = ReasoningEffort.ExtraHigh } })).ToChatResponse().Text);

        Assert.Equal(3, stub.Requests.Count);
        Assert.True(Body(stub, 0).GetProperty("generation_config").TryGetProperty("thinking_level", out _));
        Assert.False(Body(stub, 1).GetProperty("generation_config").TryGetProperty("thinking_level", out _));
        Assert.Contains(Steps(stub, 1), s => s.GetProperty("type").GetString() == "thought");
        Assert.DoesNotContain(Steps(stub, 2), s => s.GetProperty("type").GetString() is "thought" or "function_call");   // earlier thinking gone, its call as text

        await Stream(client);
        Assert.False(Body(stub, 3).GetProperty("generation_config").TryGetProperty("thinking_level", out _));   // none from then on
    }

    [Fact]
    public void TheErrorLines_NameGeminisTab_AndGooglesWords()
    {
        var badKey = GeminiChatClient.Failure(400, "[{\"error\":{\"code\":400,\"message\":\"API key not valid. Please pass a valid API key.\",\"status\":\"INVALID_ARGUMENT\",\"details\":[{\"reason\":\"API_KEY_INVALID\"}]}}]");
        Assert.True(badKey.KeyRefused);
        Assert.Equal(GeminiApiText.KeyRefused("API key not valid. Please pass a valid API key."), ModelErrorText.Readable(badKey));
        Assert.Equal(GeminiApiText.NoFreeQuota, ModelErrorText.Readable(new GeminiApiException(429, "too_many_requests", "Quota exceeded, limit: 0, model x on Free Tier")));
        Assert.False(new GeminiApiException(429, "too_many_requests", "Quota exceeded, limit: 0, model x on Free Tier").IsTransient);
        Assert.True(ModelErrorText.IsTransient(new GeminiApiException(503, "UNAVAILABLE", "high demand")));
        Assert.Equal(GeminiApiText.Blocked("safety"), ModelErrorText.Readable(new GeminiApiException(400, "safety", "blocked")));
        Assert.Contains("/v1beta", ModelErrorText.Readable(new GeminiApiException(404, "NOT_FOUND", "no such model"))!, StringComparison.Ordinal);
        Assert.True(Assistant.LooksLikeOversizedRequest(new GeminiApiException(400, "INVALID_ARGUMENT", "Request payload size exceeds the limit: 20971520 bytes.")));
    }

    [Fact]
    public void EveryWire_SkipsTheOthersKeptReasoning()
    {
        var reply = new ChatMessage(ChatRole.Assistant, [
            new TextReasoningContent("a") { ProtectedData = GeminiRequest.ThoughtPrefix + "g" },
            new TextReasoningContent("b") { ProtectedData = OpenAIRequest.EncryptedPrefix + "o" },
            new TextReasoningContent("c") { ProtectedData = OpenAICompatibleChatClient.DetailsPrefix + "m\n[]" },
            new TextContent("done"),
        ]);
        var messages = new List<ChatMessage> { new(ChatRole.User, "go"), reply, new(ChatRole.User, "more") };

        string gemini = Encoding.UTF8.GetString(GeminiRequest.Write(messages, null, "gemini-3.8-flash"));
        Assert.Contains("\"signature\":\"g\"", gemini, StringComparison.Ordinal);
        Assert.DoesNotContain("\"o\"", gemini, StringComparison.Ordinal);
        Assert.DoesNotContain("openrouter-details", gemini, StringComparison.Ordinal);
        Assert.All(AnthropicRequest.ForeignPrefixes, p => Assert.True(AnthropicRequest.IsForeign(p + "x")));
        Assert.False(AnthropicRequest.IsForeign("EqQBCqEB-a-claude-signature"));
    }

    [Fact]
    public void AProviderCap_LowersThePictureMegabytes_OnlyOnItsHost()
    {
        var data = new Settings.AppSettingsData { LlmPictureMegabytes = 0 };
        Assert.Equal(16, PictureBudget.MegabytesFor(data, HostedProviders.Gemini.BaseUrl));
        Assert.Equal(0, PictureBudget.MegabytesFor(data, HostedProviders.OpenRouter.BaseUrl));
        data.LlmPictureMegabytes = 8;
        Assert.Equal(8, PictureBudget.MegabytesFor(data, HostedProviders.Gemini.BaseUrl));
        data.LlmPictureMegabytes = 40;
        Assert.Equal(16, PictureBudget.MegabytesFor(data, "https://generativelanguage.googleapis.com/v1beta"));
        Assert.Equal(40, PictureBudget.MegabytesFor(data, new Uri("http://127.0.0.1:8080/v1")));
    }
}

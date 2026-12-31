using System.Net;
using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Anthropic;
using NeonSidekick.Llm.Hosted;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// OpenRouter over the compatible client's hosted wire (2026-12-11, the hosted-providers plan's sections 6 to 9): the request body as a strict
/// provider takes it, the stream repaired as it is read, one retry, the resends, the reasoning details sent back and the cost.
/// </summary>
public class HostedWireTests
{
    private const string Head = "data: {\"id\":\"g1\",\"object\":\"chat.completion.chunk\",\"created\":1,\"model\":\"m\",";

    private static string Chunk(string choices, string? usage = null) =>
        Head + "\"choices\":[" + choices + "]" + (usage is null ? "" : ",\"usage\":" + usage) + "}\n\n";

    private static string Text(string text, string? finish = null) =>
        Chunk("{\"index\":0,\"delta\":{\"role\":\"assistant\",\"content\":" + JsonEncodedText.Encode(text).Value.Insert(0, "\"") + "\"" + "},\"finish_reason\":" + (finish is null ? "null" : "\"" + finish + "\"") + "}");

    private static string Finish(string reason) => Chunk("{\"index\":0,\"delta\":{},\"finish_reason\":\"" + reason + "\"}");

    private const string Done = "data: [DONE]\n\n";

    private static HostedModelFacts Facts(bool reasons = true, bool mandatory = false, string[]? efforts = null, string[]? parameters = null) => new()
    {
        Window = new ContextLength(131_072, ContextLengthProbe.ProviderDefaultSource),
        Reasons = reasons,
        Mandatory = mandatory,
        Efforts = efforts ?? [],
        Parameters = parameters?.ToHashSet(StringComparer.Ordinal),
    };

    private static (OpenAICompatibleChatClient Client, StubHttpMessageHandler Stub) Client(Func<int, HttpResponseMessage> answer, string model = "x/model", HostedModelFacts? facts = null, Func<bool>? isPrivate = null,
        Func<int>? stretch = null)
    {
        int n = 0;
        var stub = new StubHttpMessageHandler().Map("https://openrouter.ai/api/v1/chat/completions", (_, _) => Task.FromResult(answer(n++)));
        var endpoint = new LlmEndpoint(HostedProviders.OpenRouter.BaseUrl, model, "sk-or", "configured") { HostedFacts = facts ?? Facts() };
        var client = new OpenAICompatibleChatClient(endpoint, TimeSpan.FromSeconds(30), new HttpClient(stub), hosted: new HostedShape(HostedProviders.OpenRouter, isPrivate ?? (() => false), stretch ?? (() => 0)));
        return (client, stub);
    }

    private static HttpResponseMessage Sse(string body) => StubHttpMessageHandler.Json(HttpStatusCode.OK, body, "text/event-stream");

    private static async Task<List<ChatResponseUpdate>> Stream(OpenAICompatibleChatClient client, IEnumerable<ChatMessage>? messages = null, ChatOptions? options = null)
    {
        var updates = new List<ChatResponseUpdate>();
        await foreach (var update in client.GetStreamingResponseAsync(messages ?? [new ChatMessage(ChatRole.User, "hi")], options ?? new ChatOptions()))
        {
            updates.Add(update);
        }

        return updates;
    }

    private static JsonElement Body(StubHttpMessageHandler stub, int index = 0) => JsonDocument.Parse(stub.Requests[index].Body!).RootElement;

    [Theory]
    [InlineData(ReasoningEffort.None, false, new string[0], "none")]
    [InlineData(ReasoningEffort.None, true, new[] { "max", "low", "minimal" }, "minimal")]   // a mandatory model's lowest
    [InlineData(ReasoningEffort.None, true, new string[0], "low")]                           // mandatory, no list
    [InlineData(ReasoningEffort.Medium, false, new[] { "high", "low" }, "low")]              // a tie goes down
    [InlineData(ReasoningEffort.ExtraHigh, false, new[] { "high", "medium" }, "high")]
    [InlineData(ReasoningEffort.Low, false, new string[0], "low")]                           // no list: the word as is
    [InlineData(ReasoningEffort.Low, false, new[] { "none", "high" }, "high")]               // never "none" for a level
    public void TheReasoningWord_FollowsTheModelsFacts(ReasoningEffort asked, bool mandatory, string[] efforts, string expected)
    {
        Assert.Equal(expected, HostedShape.OpenRouterEffort(Facts(mandatory: mandatory, efforts: efforts), asked));
        Assert.Null(HostedShape.OpenRouterEffort(Facts(reasons: false), asked));   // no reasoning fact: no field
        Assert.Null(HostedShape.OpenRouterEffort(null, asked));
    }

    [Fact]
    public async Task TheRequest_CarriesNoTemplateSwitches_TheReasoningOnce_AndOneSessionId()
    {
        var sampling = new LlmSampling
        {
            TopK = 40, MinP = 0.05, RepetitionPenalty = 1.1, Temperature = 0.7,
            Extra = new Dictionary<string, JsonElement>
            {
                ["reasoning"] = JsonDocument.Parse("{\"effort\":\"high\"}").RootElement,
                ["chat_template_kwargs"] = JsonDocument.Parse("{\"x\":1}").RootElement,
                ["provider"] = JsonDocument.Parse("{\"order\":[\"a\"],\"zdr\":false}").RootElement,
                ["transforms"] = JsonDocument.Parse("[]").RootElement,
            },
        };
        var options = new ChatOptions { Reasoning = new ReasoningOptions { Effort = ReasoningEffort.None }, MaxOutputTokens = 99, Seed = 313, AdditionalProperties = new() { [OpenAICompatibleChatClient.PreserveThinkingKey] = true, [OpenAICompatibleChatClient.SamplingKey] = sampling } };
        var (client, stub) = Client(_ => Sse(Text("ok") + Finish("stop") + Done), "anthropic/claude-haiku-5.5", Facts(parameters: ["top_k"]), isPrivate: () => true);

        await Stream(client, options: options);
        await Stream(client, options: options);

        var body = Body(stub);
        string json = stub.Requests[0].Body!;
        Assert.DoesNotContain("chat_template_kwargs", json, StringComparison.Ordinal);
        Assert.DoesNotContain("enable_thinking", json, StringComparison.Ordinal);
        Assert.DoesNotContain("reasoning_effort", json, StringComparison.Ordinal);
        Assert.DoesNotContain("max_tokens", json, StringComparison.Ordinal);
        Assert.DoesNotContain("max_completion_tokens", json, StringComparison.Ordinal);
        Assert.DoesNotContain("repeat_penalty", json, StringComparison.Ordinal);
        Assert.False(body.TryGetProperty("min_p", out _));   // not among the model's parameters
        Assert.Equal(40, body.GetProperty("top_k").GetInt32());
        Assert.Equal(313, body.GetProperty("seed").GetInt32());   // 2026-12-30
        Assert.Equal("none", body.GetProperty("reasoning").GetProperty("effort").GetString());   // written once, the extra body's dropped
        Assert.Equal("ephemeral", body.GetProperty("cache_control").GetProperty("type").GetString());
        Assert.Equal("deny", body.GetProperty("provider").GetProperty("data_collection").GetString());
        Assert.True(body.GetProperty("provider").GetProperty("zdr").GetBoolean());   // the app's two fields win while private
        Assert.Equal("a", body.GetProperty("provider").GetProperty("order")[0].GetString());   // the user's merged
        Assert.True(body.TryGetProperty("transforms", out _));
        Assert.Equal(body.GetProperty("session_id").GetString(), Body(stub, 1).GetProperty("session_id").GetString());   // one provider per conversation
        Assert.Equal("Bearer sk-or", stub.Requests[0].Authorization);
    }

    [Fact]
    public async Task TheConversation_IsShapedForAStrictProvider()
    {
        var calls = new ChatMessage(ChatRole.Assistant, [
            new FunctionCallContent("call:1", "mcp server__do it", new Dictionary<string, object?>()),
            new FunctionCallContent("call:1", "get_current_time", new Dictionary<string, object?>()),
        ]);
        var messages = new List<ChatMessage>
        {
            new(ChatRole.Assistant, "earlier reply"),                                   // a trimmed history starting with the model's
            new(ChatRole.User, "go"),
            calls,
            new(ChatRole.Tool, [new FunctionResultContent("call:1", "")]),              // the first answered, blank; the second never
            new(ChatRole.Assistant, "   "),                                             // neither text nor calls: not sent
            new(ChatRole.Tool, [new FunctionResultContent("orphan", "lost")]),
            new(ChatRole.User, "and?"),
        };
        var tool = AIFunctionFactoryless.Named("mcp server__do it");
        var (client, stub) = Client(_ => Sse(Text("ok") + Finish("stop") + Done));

        await Stream(client, messages, new ChatOptions { Tools = [tool] });

        var sent = Body(stub).GetProperty("messages").EnumerateArray().ToList();
        Assert.Equal("user", sent[0].GetProperty("role").GetString());
        Assert.Equal(AnthropicRequest.ContinuedPlaceholder, sent[0].GetProperty("content").GetString());
        var toolCalls = sent.First(m => m.TryGetProperty("tool_calls", out _)).GetProperty("tool_calls").EnumerateArray().ToList();
        Assert.Equal(AnthropicRequest.ToolName("mcp server__do it"), toolCalls[0].GetProperty("function").GetProperty("name").GetString());
        string first = toolCalls[0].GetProperty("id").GetString()!, second = toolCalls[1].GetProperty("id").GetString()!;
        Assert.StartsWith(HostedMessages.RewrittenIdPrefix, first);   // "call:1" isn't an id every provider takes
        Assert.NotEqual(first, second);                                // and the second use of it is another id
        var results = sent.Where(m => m.GetProperty("role").GetString() == "tool").ToList();
        Assert.Contains(results, r => r.GetProperty("tool_call_id").GetString() == first && r.GetProperty("content").GetString() == AnthropicRequest.EmptyResult);
        Assert.Contains(results, r => r.GetProperty("tool_call_id").GetString() == second && r.GetProperty("content").GetString() == AnthropicRequest.MissingResult);
        Assert.DoesNotContain(sent, m => m.GetProperty("role").GetString() == "assistant" && m.TryGetProperty("content", out var c) && c.ValueKind == JsonValueKind.String && c.GetString()!.Trim().Length == 0 && !m.TryGetProperty("tool_calls", out _));
        Assert.Contains(sent, m => m.GetProperty("role").GetString() == "user" && m.GetProperty("content").ToString().Contains("Tool result: lost", StringComparison.Ordinal));
        Assert.Equal(AnthropicRequest.ToolName("mcp server__do it"), Body(stub).GetProperty("tools")[0].GetProperty("function").GetProperty("name").GetString());
        Assert.Equal("call:1", ((FunctionCallContent)calls.Contents[0]).CallId);   // the history's own messages untouched
    }

    [Fact]
    public async Task TheStream_IsRepaired_AsItIsRead()
    {
        string stream =
            ": OPENROUTER PROCESSING\n\n"
            + Chunk("{\"index\":0,\"delta\":{\"role\":\"\",\"refusal\":\"No.\"},\"finish_reason\":null}")
            + Chunk("{\"index\":0,\"delta\":{\"tool_calls\":[{\"index\":0,\"id\":\"a\",\"type\":\"\",\"function\":{\"name\":\"get_current_time\",\"arguments\":\"\"}}]},\"finish_reason\":null}")
            + Chunk("{\"index\":0,\"delta\":{\"tool_calls\":[{\"index\":0,\"id\":\"b\",\"type\":\"function\",\"function\":{\"name\":\"recall_memory\",\"arguments\":\"{\\\"q\\\":\"}}]},\"finish_reason\":null}")
            + Chunk("{\"index\":0,\"delta\":{\"tool_calls\":[{\"index\":0,\"function\":{\"arguments\":\"1}\"}}]},\"finish_reason\":null}")
            + Chunk("{\"index\":0,\"delta\":{},\"finish_reason\":\"tool_calls\"}", "{\"prompt_tokens\":5,\"completion_tokens\":null,\"total_tokens\":7,\"cost\":0.000123}")
            + Done;
        var (client, _) = Client(_ => Sse(stream));

        var updates = await Stream(client);

        var response = updates.ToChatResponse();
        Assert.Equal("No.", response.Text);   // the refusal's words are the reply's
        var calls = response.Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>().ToList();
        Assert.Equal(["get_current_time", "recall_memory"], calls.Select(c => c.Name));   // two ids on index 0: two calls, never merged
        Assert.Empty(calls[0].Arguments!);   // no argument text: {}
        Assert.Equal(1L, ((JsonElement)calls[1].Arguments!["q"]!).GetInt64());
        var usage = Assert.Single(updates.SelectMany(u => u.Contents).OfType<UsageContent>());
        Assert.Equal(123_000L, usage.Details.AdditionalCounts![AnthropicStream.CostKey]);   // the account's figure, in billionths
        Assert.Equal(ChatFinishReason.ToolCalls, response.FinishReason);
    }

    /// <summary>Id-less calls at one index (2026-12-12 review #2): a new name after a whole argument object is another call; a name repeated in each chunk is one.</summary>
    [Fact]
    public async Task IdlessCalls_AtOneIndex_SplitOnANewName_AfterWholeArguments()
    {
        string two =
            Chunk("{\"index\":0,\"delta\":{\"tool_calls\":[{\"index\":0,\"function\":{\"name\":\"get_current_time\",\"arguments\":\"{}\"}}]},\"finish_reason\":null}")
            + Chunk("{\"index\":0,\"delta\":{\"tool_calls\":[{\"index\":0,\"function\":{\"name\":\"recall_memory\",\"arguments\":\"{\\\"q\\\":1}\"}}]},\"finish_reason\":null}")
            + Finish("tool_calls") + Done;
        var (client, _) = Client(_ => Sse(two));
        var calls = (await Stream(client)).ToChatResponse().Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>().ToList();
        Assert.Equal(["get_current_time", "recall_memory"], calls.Select(c => c.Name));
        Assert.Empty(calls[0].Arguments!);
        Assert.Equal(1L, ((JsonElement)calls[1].Arguments!["q"]!).GetInt64());
        Assert.NotEqual(calls[0].CallId, calls[1].CallId);

        string repeated =
            Chunk("{\"index\":0,\"delta\":{\"tool_calls\":[{\"index\":0,\"function\":{\"name\":\"recall_memory\",\"arguments\":\"{\\\"q\\\":\"}}]},\"finish_reason\":null}")
            + Chunk("{\"index\":0,\"delta\":{\"tool_calls\":[{\"index\":0,\"function\":{\"name\":\"recall_memory\",\"arguments\":\"2}\"}}]},\"finish_reason\":null}")
            + Chunk("{\"index\":0,\"delta\":{\"tool_calls\":[{\"index\":0,\"function\":{\"name\":\"recall_memory\",\"arguments\":\"\"}}]},\"finish_reason\":null}")
            + Finish("tool_calls") + Done;
        var (again, _) = Client(_ => Sse(repeated));
        var one = Assert.Single((await Stream(again)).ToChatResponse().Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>());
        Assert.Equal(2L, ((JsonElement)one.Arguments!["q"]!).GetInt64());

        // One tool twice, its name and arguments in separate chunks (2026-12-13, review #7): a name-less {...} after a whole object is another call.
        string twice =
            Chunk("{\"index\":0,\"delta\":{\"tool_calls\":[{\"index\":0,\"function\":{\"name\":\"recall_memory\"}}]},\"finish_reason\":null}")
            + Chunk("{\"index\":0,\"delta\":{\"tool_calls\":[{\"index\":0,\"function\":{\"arguments\":\"{\\\"q\\\":1}\"}}]},\"finish_reason\":null}")
            + Chunk("{\"index\":0,\"delta\":{\"tool_calls\":[{\"index\":0,\"function\":{\"name\":\"recall_memory\"}}]},\"finish_reason\":null}")
            + Chunk("{\"index\":0,\"delta\":{\"tool_calls\":[{\"index\":0,\"function\":{\"arguments\":\"{\\\"q\\\":2}\"}}]},\"finish_reason\":null}")
            + Finish("tool_calls") + Done;
        var (both, _) = Client(_ => Sse(twice));
        var split = (await Stream(both)).ToChatResponse().Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>().ToList();
        Assert.Equal(["recall_memory", "recall_memory"], split.Select(c => c.Name));
        Assert.Equal([1L, 2L], split.Select(c => ((JsonElement)c.Arguments!["q"]!).GetInt64()));
        Assert.NotEqual(split[0].CallId, split[1].CallId);
    }

    /// <summary>
    /// A call's name that comes after its first chunk is its name (2026-12-14, review #10: said again later, it split the call, the second run with
    /// <c>{}</c>); and a different tool's name opens another call even before the first has arguments (review #21: the two merged, the wrong tool
    /// run with the other's arguments).
    /// </summary>
    [Fact]
    public async Task IdlessCalls_ALateName_KeepsOneCall_AndANewToolBeforeAnyArguments_OpensAnother()
    {
        string late =
            Chunk("{\"index\":0,\"delta\":{\"tool_calls\":[{\"index\":0,\"id\":\"c1\",\"type\":\"function\",\"function\":{\"arguments\":\"\"}}]},\"finish_reason\":null}")
            + Chunk("{\"index\":0,\"delta\":{\"tool_calls\":[{\"index\":0,\"function\":{\"name\":\"delete_file\",\"arguments\":\"{\\\"path\\\":\\\"a\\\"}\"}}]},\"finish_reason\":null}")
            + Chunk("{\"index\":0,\"delta\":{\"tool_calls\":[{\"index\":0,\"function\":{\"name\":\"delete_file\",\"arguments\":\"\"}}]},\"finish_reason\":null}")
            + Finish("tool_calls") + Done;
        var (client, _) = Client(_ => Sse(late));
        var one = Assert.Single((await Stream(client)).ToChatResponse().Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>());
        Assert.Equal("delete_file", one.Name);
        Assert.Equal("a", ((JsonElement)one.Arguments!["path"]!).GetString());

        string two =
            Chunk("{\"index\":0,\"delta\":{\"tool_calls\":[{\"index\":0,\"function\":{\"name\":\"get_time\",\"arguments\":\"\"}}]},\"finish_reason\":null}")
            + Chunk("{\"index\":0,\"delta\":{\"tool_calls\":[{\"index\":0,\"function\":{\"name\":\"read_file\",\"arguments\":\"{\\\"path\\\":\\\"a\\\"}\"}}]},\"finish_reason\":null}")
            + Finish("tool_calls") + Done;
        var (other, _) = Client(_ => Sse(two));
        var calls = (await Stream(other)).ToChatResponse().Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>().ToList();
        Assert.Equal(["get_time", "read_file"], calls.Select(c => c.Name));
        Assert.Empty(calls[0].Arguments!);
        Assert.Equal("a", ((JsonElement)calls[1].Arguments!["path"]!).GetString());
    }

    /// <summary>
    /// A name that comes after a call's whole arguments, <c>{}</c> in its first chunk with the id, names that call (2026-12-14, review #10 of the
    /// series over 906496a9^..ce6dae73): it opened a second call and left the first nameless.
    /// </summary>
    [Fact]
    public async Task IdlessCalls_ALateNameAfterWholeArguments_NamesTheOneCall()
    {
        string late =
            Chunk("{\"index\":0,\"delta\":{\"tool_calls\":[{\"index\":0,\"id\":\"c1\",\"type\":\"function\",\"function\":{\"arguments\":\"{}\"}}]},\"finish_reason\":null}")
            + Chunk("{\"index\":0,\"delta\":{\"tool_calls\":[{\"index\":0,\"function\":{\"name\":\"get_time\"}}]},\"finish_reason\":null}")
            + Finish("tool_calls") + Done;
        var (client, _) = Client(_ => Sse(late));
        var one = Assert.Single((await Stream(client)).ToChatResponse().Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>());
        Assert.Equal("get_time", one.Name);
        Assert.Empty(one.Arguments!);
    }

    /// <summary>
    /// A name with arguments of its own after a nameless call's whole <c>{}</c> opens another call (2026-12-15, review #2 of the series over
    /// 3135cec9^..cf93067a): read as the late name, the two merged into <c>{}{"path":"x"}</c>, which parsed as nothing.
    /// </summary>
    [Fact]
    public async Task IdlessCalls_ANameWithItsOwnArgumentsAfterWholeOnes_OpensAnother()
    {
        string stream =
            Chunk("{\"index\":0,\"delta\":{\"tool_calls\":[{\"index\":0,\"id\":\"c1\",\"type\":\"function\",\"function\":{\"arguments\":\"{}\"}}]},\"finish_reason\":null}")
            + Chunk("{\"index\":0,\"delta\":{\"tool_calls\":[{\"index\":0,\"function\":{\"name\":\"read_file\",\"arguments\":\"{\\\"path\\\":\\\"x\\\"}\"}}]},\"finish_reason\":null}")
            + Finish("tool_calls") + Done;
        var (client, _) = Client(_ => Sse(stream));
        var calls = (await Stream(client)).ToChatResponse().Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>().ToList();
        var read = Assert.Single(calls, c => c.Name == "read_file");
        Assert.Equal("x", ((JsonElement)read.Arguments!["path"]!).GetString());
        Assert.All(calls, c => Assert.Null(c.Exception));
    }

    /// <summary>
    /// A chunk that says the call's whole arguments again opens no second call (2026-12-13, review #13: <c>delete_file</c> ran twice), with the
    /// name or without it; and a long call in id-less chunks streams as one (review #4: each chunk parsed everything so far).
    /// </summary>
    [Fact]
    public async Task IdlessCalls_TheWholeArgumentsAgain_OpenNothing_AndALongCallStreamsAsOne()
    {
        string Call(string? name, string arguments) => Chunk("{\"index\":0,\"delta\":{\"tool_calls\":[{\"index\":0,\"function\":{"
            + (name is null ? "" : "\"name\":\"" + name + "\",") + "\"arguments\":\"" + JsonEncodedText.Encode(arguments).Value + "\"}}]},\"finish_reason\":null}");

        foreach (string? again in (string?[])[null, "delete_file"])
        {
            string stream = Call("delete_file", "{\"path\":\"a\"}") + Call(again, "{\"path\":\"a\"}") + Call(again, " { \"path\" : \"a\" } ") + Finish("tool_calls") + Done;
            var (client, _) = Client(_ => Sse(stream));
            var one = Assert.Single((await Stream(client)).ToChatResponse().Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>());
            Assert.Equal("a", ((JsonElement)one.Arguments!["path"]!).GetString());
        }

        var chunks = new System.Text.StringBuilder(Call("recall_memory", "{\"q\":\""));
        for (int i = 0; i < 2000; i++)
        {
            chunks.Append(Call(null, "a"));
        }

        chunks.Append(Call(null, "\"}")).Append(Finish("tool_calls")).Append(Done);
        var (longClient, _) = Client(_ => Sse(chunks.ToString()));
        var single = Assert.Single((await Stream(longClient)).ToChatResponse().Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>());
        Assert.Equal(2000, ((JsonElement)single.Arguments!["q"]!).GetString()!.Length);
    }

    /// <summary>A private stretch sends its own session id even when the extra body names one (2026-12-13, review #3); a normal request the user's.</summary>
    [Fact]
    public async Task APrivateStretch_KeepsItsOwnSessionId_OverTheExtraBodys()
    {
        var sampling = new LlmSampling { Extra = new Dictionary<string, JsonElement> { ["session_id"] = JsonDocument.Parse("\"mine\"").RootElement } };
        var options = new ChatOptions { AdditionalProperties = new() { [OpenAICompatibleChatClient.SamplingKey] = sampling } };
        bool isPrivate = true;
        var (client, stub) = Client(_ => Sse(Text("ok") + Finish("stop") + Done), isPrivate: () => isPrivate, stretch: () => 3);

        await Stream(client, options: options);
        isPrivate = false;
        await Stream(client, options: options);

        string privateId = Body(stub, 0).GetProperty("session_id").GetString()!;
        Assert.NotEqual("mine", privateId);
        Assert.Equal(2, stub.Requests[0].Body!.Split("session_id").Length);   // written once
        Assert.Equal("mine", Body(stub, 1).GetProperty("session_id").GetString());
    }

    /// <summary>A result past a user's message (2026-12-12 review #5): its call answered by the placeholder in the run after it, the late result as text.</summary>
    [Fact]
    public async Task AResult_PastAUsersMessage_GoesAsText_ItsCallAnsweredByThePlaceholder()
    {
        var messages = new List<ChatMessage>
        {
            new(ChatRole.User, "go"),
            new(ChatRole.Assistant, [new FunctionCallContent("c1", "get_current_time", new Dictionary<string, object?>())]),
            new(ChatRole.User, "wait"),
            new(ChatRole.Tool, [new FunctionResultContent("c1", "late")]),
        };
        var (client, stub) = Client(_ => Sse(Text("ok") + Finish("stop") + Done));

        await Stream(client, messages);

        var sent = Body(stub).GetProperty("messages").EnumerateArray().ToList();
        int call = sent.FindIndex(m => m.TryGetProperty("tool_calls", out _));
        var results = sent.Where(m => m.GetProperty("role").GetString() == "tool").ToList();
        var result = Assert.Single(results);
        Assert.Equal("c1", result.GetProperty("tool_call_id").GetString());
        Assert.Equal(AnthropicRequest.MissingResult, result.GetProperty("content").GetString());
        Assert.Equal("tool", sent[call + 1].GetProperty("role").GetString());
        int wait = sent.FindIndex(m => m.GetProperty("role").GetString() == "user" && m.GetProperty("content").ToString().Contains("wait", StringComparison.Ordinal));
        int late = sent.FindIndex(m => m.GetProperty("role").GetString() == "user" && m.GetProperty("content").ToString().Contains("Tool result: late", StringComparison.Ordinal));
        Assert.True(late >= wait && wait > call, $"wait {wait}, late {late}");
    }

    /// <summary>Two calls under one clean id (2026-12-12 review #6): the second renamed, the results paired in call order, the kept id first.</summary>
    [Fact]
    public async Task TwoCallsUnderOneId_PairTheirResults_InCallOrder()
    {
        var messages = new List<ChatMessage>
        {
            new(ChatRole.User, "go"),
            new(ChatRole.Assistant, [
                new FunctionCallContent("call_0", "get_current_time", new Dictionary<string, object?>()),
                new FunctionCallContent("call_0", "recall_memory", new Dictionary<string, object?>()),
            ]),
            new(ChatRole.Tool, [new FunctionResultContent("call_0", "one")]),
            new(ChatRole.Tool, [new FunctionResultContent("call_0", "two")]),
        };
        var (client, stub) = Client(_ => Sse(Text("ok") + Finish("stop") + Done));

        await Stream(client, messages);

        var sent = Body(stub).GetProperty("messages").EnumerateArray().ToList();
        var ids = sent.First(m => m.TryGetProperty("tool_calls", out _)).GetProperty("tool_calls").EnumerateArray().Select(c => c.GetProperty("id").GetString()).ToList();
        Assert.Equal("call_0", ids[0]);
        Assert.StartsWith(HostedMessages.RewrittenIdPrefix, ids[1]);
        var results = sent.Where(m => m.GetProperty("role").GetString() == "tool").Select(m => (m.GetProperty("tool_call_id").GetString(), m.GetProperty("content").GetString())).ToList();
        Assert.Equal([("call_0", "one"), (ids[1], "two")], results);
    }

    /// <summary>A cache-write count that isn't a number (2026-12-12 review #7) is skipped; the cost still records.</summary>
    [Theory]
    [InlineData("null")]
    [InlineData("\"3\"")]
    public async Task ACacheWriteCount_ThatIsntANumber_IsSkipped(string written)
    {
        string stream = Text("ok") + Chunk("{\"index\":0,\"delta\":{},\"finish_reason\":\"stop\"}",
            "{\"prompt_tokens\":5,\"completion_tokens\":2,\"total_tokens\":7,\"cost\":0.000123,\"prompt_tokens_details\":{\"cache_write_tokens\":" + written + "}}") + Done;
        var (client, _) = Client(_ => Sse(stream));

        var usage = Assert.Single((await Stream(client)).SelectMany(u => u.Contents).OfType<UsageContent>());

        Assert.Equal(123_000L, usage.Details.AdditionalCounts![AnthropicStream.CostKey]);
        Assert.False(usage.Details.AdditionalCounts.ContainsKey(AnthropicStream.CacheWriteKey));
    }

    [Theory]
    [InlineData("model_length", "length")]
    [InlineData("eos", "stop")]
    public async Task AFinishWord_TheSdkDoesntKnow_IsRead(string sent, string read)
    {
        var (client, _) = Client(_ => Sse(Text("hi") + Finish(sent) + Done));
        var response = (await Stream(client)).ToChatResponse();
        Assert.Equal(new ChatFinishReason(read), response.FinishReason);
    }

    [Theory]
    [InlineData("{\"error\":{\"code\":502,\"message\":\"Provider returned error\",\"metadata\":{\"raw\":\"{\\\"error\\\":{\\\"message\\\":\\\"upstream down\\\"}}\",\"error_type\":\"provider_unavailable\"}}}", "upstream down")]
    [InlineData("{\"id\":\"g\",\"choices\":[{\"index\":0,\"delta\":{},\"finish_reason\":\"error\",\"error\":{\"message\":\"boom\"}}]}", "boom")]
    public async Task AnErrorInsideA200_IsRaised(string chunk, string words)
    {
        var (client, stub) = Client(_ => Sse(Text("partial") + "data: " + chunk + "\n\n"));

        var failure = await Assert.ThrowsAsync<HostedApiException>(() => Stream(client));

        Assert.Contains(words, failure.Message, StringComparison.Ordinal);
        Assert.Equal("openrouter", failure.ProviderId);
        Assert.Single(stub.Requests);   // something streamed first: never resent
    }

    [Fact]
    public async Task AnErrorAsTheFirstChunk_WhenTransient_IsTriedOnce()
    {
        string failed = ": OPENROUTER PROCESSING\n\ndata: {\"error\":{\"code\":503,\"message\":\"all providers failed\",\"metadata\":{\"error_type\":\"provider_overloaded\"}}}\n\n";
        var (client, stub) = Client(n => Sse(n == 0 ? failed : Text("ok") + Finish("stop") + Done));

        var response = (await Stream(client)).ToChatResponse();

        Assert.Equal("ok", response.Text);
        Assert.Equal(2, stub.Requests.Count);
    }

    [Fact]
    public async Task AFilteredReply_WithNoText_IsRaised_AndACutStream_IsACut()
    {
        var (filtered, _) = Client(_ => Sse(Finish("content_filter") + Done));
        Assert.Equal(HostedRepairStream.FilteredMessage, (await Assert.ThrowsAsync<HostedApiException>(() => Stream(filtered))).Detail);

        var (cut, _) = Client(_ => Sse(Text("half")));
        Assert.Equal(HostedRepairStream.StreamCutMessage, (await Assert.ThrowsAsync<IOException>(() => Stream(cut))).Message);
    }

    [Fact]
    public async Task ANoneAMandatoryModelRefuses_IsSentOnceMore_AtItsLowest()
    {
        const string Mandatory = "{\"error\":{\"code\":400,\"message\":\"Reasoning is mandatory for this endpoint and cannot be disabled.\"}}";
        var (client, stub) = Client(n => n == 0 ? StubHttpMessageHandler.Json(HttpStatusCode.BadRequest, Mandatory) : Sse(Text("ok") + Finish("stop") + Done),
            facts: Facts(mandatory: false, efforts: ["low", "high"]));

        var response = (await Stream(client, options: new ChatOptions { Reasoning = new ReasoningOptions { Effort = ReasoningEffort.None } })).ToChatResponse();

        Assert.Equal("ok", response.Text);
        Assert.Equal("none", Body(stub, 0).GetProperty("reasoning").GetProperty("effort").GetString());   // a borrowed or unlisted model's facts may be wrong
        Assert.Equal("low", Body(stub, 1).GetProperty("reasoning").GetProperty("effort").GetString());
    }

    [Fact]
    public async Task A429_IsTriedOnce_And402AndTheFreeDayLimit_Never()
    {
        var (client, stub) = Client(n => n == 0 ? WithHeader(StubHttpMessageHandler.Json((HttpStatusCode)429, "{\"error\":{\"code\":429,\"message\":\"slow down\"}}"), "Retry-After", "0") : Sse(Text("ok") + Finish("stop") + Done));
        Assert.Equal("ok", (await Stream(client)).ToChatResponse().Text);
        Assert.Equal(2, stub.Requests.Count);

        var (busy, busyStub) = Client(_ => WithHeader(StubHttpMessageHandler.Json(HttpStatusCode.ServiceUnavailable, "{\"error\":{\"code\":503,\"message\":\"down\"}}"), "Retry-After", "0"));
        await Assert.ThrowsAnyAsync<Exception>(() => Stream(busy));
        Assert.Equal(2, busyStub.Requests.Count);   // one retry, never a loop

        var (credit, creditStub) = Client(_ => StubHttpMessageHandler.Json(HttpStatusCode.PaymentRequired, "{\"error\":{\"code\":402,\"message\":\"Insufficient credits\"}}"));
        await Assert.ThrowsAnyAsync<Exception>(() => Stream(credit));
        Assert.Single(creditStub.Requests);

        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var day = HostedRefusal.Parse(429, "{\"error\":{\"message\":\"Rate limit exceeded: free-models-per-day.\",\"metadata\":{\"headers\":{\"X-RateLimit-Remaining\":\"0\",\"X-RateLimit-Reset\":\"1800050000000\"}}}}", null, null);
        Assert.False(HostedRetry.Decide(day, now, TimeSpan.FromSeconds(1)));
        var minute = HostedRefusal.Parse(429, "{\"error\":{\"message\":\"Rate limit exceeded: free-models-per-min.\",\"metadata\":{\"limit_source\":\"openrouter_free_tier_per_minute\"}}}", null, null);
        Assert.True(minute.FreeMinute);
        Assert.True(HostedRetry.Decide(minute, now, TimeSpan.FromSeconds(5)));
        Assert.False(HostedRetry.Decide(minute, now, null));   // resets past the cap
        var pool = HostedRefusal.Parse(429, "{\"error\":{\"message\":\"Provider returned error\",\"metadata\":{\"limit_source\":\"upstream_provider_shared_pool\",\"raw\":\"rate limited upstream\"}}}", null, null);
        Assert.True(pool.SharedPool);
        Assert.Equal("rate limited upstream", pool.Message);
        Assert.True(HostedRetry.Decide(pool, now, TimeSpan.FromSeconds(20)));
        Assert.True(HostedRetry.Decide(HostedRefusal.Parse(402, "{\"error\":{\"metadata\":{\"error_type\":\"in_flight_budget_exhausted\"}}}", null, null), now, TimeSpan.Zero));
        Assert.False(HostedRetry.Decide(HostedRefusal.Parse(429, "{\"error\":{\"type\":\"insufficient_quota\"}}", null, null), now, TimeSpan.Zero));
    }

    /// <summary>
    /// Out-of-range numbers never throw out of a refusal or a retry (2026-12-13, review #10, #14): a reset past DateTimeOffset's range reads as none,
    /// a NaN or 1e30 Retry-After on a 402 is one request and the server's own error.
    /// </summary>
    [Theory]
    [InlineData("NaN")]
    [InlineData("1e30")]
    [InlineData("Infinity")]
    public async Task AnOutOfRangeReset_OrRetryAfter_NeverThrows(string after)
    {
        Assert.Null(HostedRefusal.Parse(429, "{\"error\":{\"metadata\":{\"headers\":{\"X-RateLimit-Reset\":\"99999999999999999\"}}}}", null, null).Reset);
        Assert.Null(HostedRefusal.Parse(429, "{}", "99999999999999999", null).Reset);

        var (credit, stub) = Client(_ => WithHeader(StubHttpMessageHandler.Json(HttpStatusCode.PaymentRequired, "{\"error\":{\"code\":402,\"message\":\"Insufficient credits\"}}"), "Retry-After", after));
        var thrown = await Assert.ThrowsAnyAsync<Exception>(() => Stream(credit));
        Assert.IsNotAssignableFrom<ArgumentException>(thrown);
        Assert.IsNotType<OverflowException>(thrown);
        Assert.Single(stub.Requests);
    }

    /// <summary>
    /// A private stretch has a session_id of its own (2026-12-13, review #12): never the stored conversation's, the same across the stretch, new for
    /// the next stretch, and the stored conversation's again after.
    /// </summary>
    [Fact]
    public async Task APrivateStretch_HasASessionIdOfItsOwn()
    {
        bool isPrivate = false;
        int stretch = 0;
        var (client, stub) = Client(_ => Sse(Text("ok") + Finish("stop") + Done), isPrivate: () => isPrivate, stretch: () => stretch);
        var steps = new (bool Private, int Stretch)[] { (false, 0), (true, 1), (true, 1), (true, 2), (false, 2) };
        foreach (var (p, n) in steps)
        {
            (isPrivate, stretch) = (p, n);
            await Stream(client);
        }

        var ids = Enumerable.Range(0, steps.Length).Select(i => Body(stub, i).GetProperty("session_id").GetString()).ToList();
        Assert.NotEqual(ids[0], ids[1]);
        Assert.Equal(ids[1], ids[2]);
        Assert.NotEqual(ids[1], ids[3]);
        Assert.NotEqual(ids[0], ids[3]);
        Assert.Equal(ids[0], ids[4]);
        Assert.Equal("deny", Body(stub, 1).GetProperty("provider").GetProperty("data_collection").GetString());
    }

    /// <summary>The free tier's day inside a 200 (2026-12-12 review #9) is a spent quota: raised, never sent again.</summary>
    [Fact]
    public async Task TheFreeDayLimit_AsTheFirstChunk_IsNeverResent()
    {
        string failed = "data: {\"error\":{\"code\":429,\"message\":\"Rate limit exceeded: free-models-per-day.\"}}\n\n";
        var (client, stub) = Client(n => Sse(n == 0 ? failed : Text("ok") + Finish("stop") + Done));

        await Assert.ThrowsAsync<HostedApiException>(() => Stream(client));

        Assert.Single(stub.Requests);
    }

    /// <summary>Each request's retry waits its own Retry-After (2026-12-12 review #13): the wait rides on the message, not the shared policy.</summary>
    [Fact]
    public async Task EachRetry_WaitsItsOwnRequestsDelay()
    {
        var lines = new List<string>();
        void Seen(NeonSidekick.Diagnostics.DiagnosticEvent entry)
        {
            lock (lines)
            {
                lines.Add(entry.Message);
            }
        }

        var (client, stub) = Client(n => n switch
        {
            0 => WithHeader(StubHttpMessageHandler.Json((HttpStatusCode)429, "{\"error\":{\"code\":429,\"message\":\"slow down\"}}"), "Retry-After", "0"),
            2 => WithHeader(StubHttpMessageHandler.Json((HttpStatusCode)429, "{\"error\":{\"code\":429,\"message\":\"slow down\"}}"), "Retry-After", "1"),
            _ => Sse(Text("ok") + Finish("stop") + Done),
        });
        NeonSidekick.Diagnostics.DiagnosticLog.Emitted += Seen;
        try
        {
            Assert.Equal("ok", (await Stream(client)).ToChatResponse().Text);
            Assert.Equal("ok", (await Stream(client)).ToChatResponse().Text);
        }
        finally
        {
            NeonSidekick.Diagnostics.DiagnosticLog.Emitted -= Seen;
        }

        Assert.Equal(4, stub.Requests.Count);
        string first = HostedText.Retrying(HostedProviders.OpenRouter, 429, TimeSpan.Zero), second = HostedText.Retrying(HostedProviders.OpenRouter, 429, TimeSpan.FromSeconds(1));
        Assert.Equal([first, second], lines.Where(l => l == first || l == second));
    }

    private static HttpResponseMessage WithHeader(HttpResponseMessage response, string name, string value)
    {
        response.Headers.TryAddWithoutValidation(name, value);
        return response;
    }

    [Fact]
    public async Task TheReasoningDetails_AreShown_Kept_AndSentBack_InTheTurnInFlight_ToTheSameModel()
    {
        string details = "[{\"type\":\"reasoning.text\",\"text\":\"Let me \",\"index\":0},{\"type\":\"reasoning.text\",\"text\":\"think\",\"signature\":\"sig\",\"index\":0},{\"type\":\"reasoning.encrypted\",\"data\":\"\",\"index\":0}]";
        string stream =
            Chunk("{\"index\":0,\"delta\":{\"role\":\"assistant\",\"reasoning_details\":" + details + "},\"finish_reason\":null}")
            + Chunk("{\"index\":0,\"delta\":{\"tool_calls\":[{\"index\":0,\"id\":\"t1\",\"type\":\"function\",\"function\":{\"name\":\"get_current_time\",\"arguments\":\"{}\"}}]},\"finish_reason\":null}")
            + Finish("tool_calls") + Done;
        var (client, stub) = Client(n => Sse(n == 0 ? stream : Text("done") + Finish("stop") + Done), "google/gemini-3.8-flash");

        var updates = await Stream(client);
        var reply = updates.ToChatResponse().Messages.Single();
        Assert.Contains(updates.SelectMany(u => u.Contents).OfType<TextReasoningContent>(), r => r.Text == "Let me think");   // shown
        var kept = Assert.Single(reply.Contents.OfType<TextReasoningContent>(), r => r.ProtectedData is not null);
        Assert.StartsWith(OpenAICompatibleChatClient.DetailsPrefix + "google/gemini-3.8-flash\n", kept.ProtectedData);

        var next = new List<ChatMessage> { new(ChatRole.User, "time?"), reply, new(ChatRole.Tool, [new FunctionResultContent("t1", "noon")]) };
        await Stream(client, next);

        var sent = Body(stub, 1).GetProperty("messages").EnumerateArray().Single(m => m.GetProperty("role").GetString() == "assistant");
        var back = sent.GetProperty("reasoning_details").EnumerateArray().ToList();
        Assert.Equal("Let me think", Assert.Single(back).GetProperty("text").GetString());   // joined; the encrypted entry with no data left out
        Assert.Equal("sig", back[0].GetProperty("signature").GetString());
        Assert.False(sent.TryGetProperty("reasoning_content", out _));

        // Another model is never sent them.
        var (other, otherStub) = Client(_ => Sse(Text("x") + Finish("stop") + Done), "anthropic/claude-haiku-5.5");
        await Stream(other, next);
        Assert.False(Body(otherStub).GetProperty("messages").EnumerateArray().Single(m => m.GetProperty("role").GetString() == "assistant").TryGetProperty("reasoning_details", out _));
    }

    [Fact]
    public async Task DeepSeeksModels_GetReasoningContent_OnEveryAssistantMessage_EveryTurn()
    {
        var (client, stub) = Client(_ => Sse(Text("ok") + Finish("stop") + Done), "deepseek/deepseek-v4.1-flash");
        var messages = new List<ChatMessage>
        {
            new(ChatRole.User, "one"),
            new(ChatRole.Assistant, [new TextReasoningContent("thought"), new TextContent("first")]),
            new(ChatRole.User, "two"),
            new(ChatRole.Assistant, "second"),
            new(ChatRole.User, "three"),
        };

        await Stream(client, messages);

        var assistants = Body(stub).GetProperty("messages").EnumerateArray().Where(m => m.GetProperty("role").GetString() == "assistant").ToList();
        Assert.Equal(["thought", ""], assistants.Select(a => a.GetProperty("reasoning_content").GetString()));
        Assert.True(client.SendsThinkingEveryTurn);
    }
}

/// <summary>A minimal tool for the wire tests, no reflection.</summary>
internal static class AIFunctionFactoryless
{
    public static AIFunction Named(string name) => new Tool(name);

    private sealed class Tool(string name) : AIFunction
    {
        public override string Name => name;
        public override string Description => "a test tool";
        public override JsonElement JsonSchema { get; } = JsonDocument.Parse("{\"type\":\"object\",\"properties\":{}}").RootElement;

        protected override ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken) => ValueTask.FromResult<object?>("ok");
    }
}

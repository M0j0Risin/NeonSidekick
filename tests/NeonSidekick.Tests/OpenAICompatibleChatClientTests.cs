using System.Net;
using Microsoft.Extensions.AI;
using NeonSidekick.Llm;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

public class OpenAICompatibleChatClientTests
{
    private static LlmEndpoint Endpoint(string url = "http://127.0.0.1:1234", string model = "my-model", string key = "k") =>
        new(new Uri(url), model, key, "test");

    [Fact]
    public void Endpoint_IsNormalised_AndBlankKeyBecomesEmpty()
    {
        using var client = new OpenAICompatibleChatClient(Endpoint("http://127.0.0.1:1234/v1/", key: " "), TimeSpan.FromSeconds(5));
        Assert.Equal("http://127.0.0.1:1234/v1", client.Endpoint.BaseUrl.AbsoluteUri);
        Assert.Equal("empty", client.Endpoint.ApiKey);
        Assert.Equal("my-model", client.Endpoint.ModelId);
    }

    /// <summary>
    /// The setting has to reach the transport, not merely be saved.
    /// </summary>
    [Fact]
    public void RequestTimeout_ReachesTheOwnedTransport()
    {
        using var client = new OpenAICompatibleChatClient(Endpoint(), TimeSpan.FromSeconds(210));
        Assert.Equal(TimeSpan.FromSeconds(210), client.AppliedRequestTimeout);
        Assert.True(client.OwnsTransport);
    }

    [Fact]
    public void CallerSuppliedTransport_IsNotOwned_AndNotDisposed()
    {
        var stub = new StubHttpMessageHandler().Map("http://127.0.0.1:1234/v1/models", HttpStatusCode.OK, "{}");
        using var http = new HttpClient(stub);

        var client = new OpenAICompatibleChatClient(Endpoint(), TimeSpan.FromSeconds(5), http);
        Assert.False(client.OwnsTransport);
        Assert.Equal(TimeSpan.FromSeconds(5), client.AppliedRequestTimeout);
        client.Dispose();

        // Still usable after the client that borrowed it is gone.
        var ex = Record.Exception(() => http.GetAsync("http://127.0.0.1:1234/v1/models").GetAwaiter().GetResult().Dispose());
        Assert.Null(ex);
    }

    [Fact]
    public void GetService_IChatClient_ReturnsTheWrapper()
    {
        using var client = new OpenAICompatibleChatClient(Endpoint(), TimeSpan.FromSeconds(5));
        Assert.Same(client, client.GetService(typeof(IChatClient)));
    }

    [Fact]
    public void Constructor_RejectsBlankModel_AndNonPositiveTimeout()
    {
        Assert.Throws<ArgumentException>(() => new OpenAICompatibleChatClient(Endpoint(model: " "), TimeSpan.FromSeconds(5)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new OpenAICompatibleChatClient(Endpoint(), TimeSpan.Zero));
        Assert.Throws<ArgumentNullException>(() => new OpenAICompatibleChatClient(null!, TimeSpan.FromSeconds(5)));
    }

    /// <summary>
    /// One attempt per request. The SDK's default three retries would multiply the request
    /// ceiling past the turn budget and repeat a refused connection four times over.
    /// </summary>
    [Fact]
    public async Task FailedRequest_IsNotRetried()
    {
        var stub = new StubHttpMessageHandler(); // nothing mapped: every request is refused
        using var http = new HttpClient(stub);
        using var client = new OpenAICompatibleChatClient(Endpoint(), TimeSpan.FromSeconds(5), http);

        await Assert.ThrowsAnyAsync<Exception>(() => client.GetResponseAsync(new[] { new ChatMessage(ChatRole.User, "ping") }));

        Assert.Single(stub.Requests);
    }

    [Fact]
    public async Task GetResponseAsync_PostsToChatCompletions_WithModelAndBearer()
    {
        var stub = new StubHttpMessageHandler()
            .Map("http://127.0.0.1:1234/v1/chat/completions", HttpStatusCode.OK, StubHttpMessageHandler.CompletionJson("pong", "my-model"));
        using var http = new HttpClient(stub);
        using var client = new OpenAICompatibleChatClient(Endpoint(key: "sekrit"), TimeSpan.FromSeconds(5), http);

        var response = await client.GetResponseAsync(new[] { new ChatMessage(ChatRole.User, "ping") });

        Assert.Equal("pong", response.Text);
        var request = Assert.Single(stub.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("http://127.0.0.1:1234/v1/chat/completions", request.Uri.AbsoluteUri);
        Assert.Equal("Bearer sekrit", request.Authorization);
        Assert.Contains("\"model\":\"my-model\"", request.Body);
        Assert.Contains("ping", request.Body);
        Assert.DoesNotContain("\"tools\"", request.Body);
        Assert.DoesNotContain("reasoning_effort", request.Body);       // no level asked for: the server decides
        Assert.DoesNotContain("chat_template_kwargs", request.Body);
    }

    /// <summary>
    /// The carrier a <c>view_image</c> result is followed by: on the wire it is a user message with
    /// a text part and an <c>image_url</c> data URL, and its tag never leaves the process. The tool
    /// message ahead of it goes out as text alone — the adapter has no other shape for one.
    /// </summary>
    [Fact]
    public async Task ACarrierMessage_GoesOutAsAnImageUrlPart_WithoutTheTag()
    {
        var stub = new StubHttpMessageHandler().Map("http://127.0.0.1:1234/v1/chat/completions", HttpStatusCode.OK, StubHttpMessageHandler.CompletionJson("a square", "my-model"));
        using var http = new HttpClient(stub);
        using var client = new OpenAICompatibleChatClient(Endpoint(), TimeSpan.FromSeconds(5), http);
        var history = new ConversationHistory("sys");
        history.AddUser("look");
        history.AddMessage(new ChatMessage(ChatRole.Assistant, [new FunctionCallContent("c1", "view_image", new Dictionary<string, object?> { ["path"] = "pic.png" })]));
        history.AddToolResults([new FunctionResultContent("c1", "pic.png (2×2 image/png, 70 B): the picture is in the next message")]);
        history.AddToolImages([new NeonSidekick.Files.ImageAttachment("pic.png", [0x89, 0x50, 0x4E, 0x47], NeonSidekick.Files.ImageFile.Png, 2, 2)]);

        await client.GetResponseAsync(history.BuildRequest());

        string body = Assert.Single(stub.Requests).Body!;
        Assert.Contains("\"role\":\"tool\"", body);
        Assert.Contains("\"image_url\"", body);
        Assert.Contains("data:image/png;base64,iVBORw==", body);
        Assert.Contains(ConversationHistory.ImageCarrierText(["pic.png"]), body);
        Assert.DoesNotContain(ConversationHistory.CarrierKey, body);
        Assert.True(body.LastIndexOf("\"role\":\"tool\"", StringComparison.Ordinal) < body.IndexOf("image_url", StringComparison.Ordinal));
    }

    // ── Reasoning effort on the wire ────────────────────────────────────────

    private static async Task<string> BodyFor(ChatOptions? options)
    {
        var stub = new StubHttpMessageHandler().Map("http://127.0.0.1:1234/v1/chat/completions", HttpStatusCode.OK, StubHttpMessageHandler.CompletionJson("pong", "my-model"));
        using var http = new HttpClient(stub);
        using var client = new OpenAICompatibleChatClient(Endpoint(), TimeSpan.FromSeconds(5), http);

        await client.GetResponseAsync(new[] { new ChatMessage(ChatRole.User, "ping") }, options);

        return Assert.Single(stub.Requests).Body!;
    }

    /// <summary>
    /// <c>none</c> is the level that has to reach two kinds of server: <c>reasoning_effort</c>
    /// for the ones that map it, and the Qwen template switch for the ones that do not.
    /// </summary>
    [Fact]
    public async Task ReasoningNone_SendsTheEffort_AndTheQwenTemplateSwitch()
    {
        string body = await BodyFor(new ChatOptions { Reasoning = new ReasoningOptions { Effort = ReasoningEffort.None } });

        Assert.Contains("\"reasoning_effort\":\"none\"", body);
        Assert.Contains("\"chat_template_kwargs\":{\"enable_thinking\":false}", body);
        Assert.Contains("ping", body);                    // the messages survived the pre-built options
        Assert.Contains("\"model\":\"my-model\"", body);
    }

    [Theory]
    [InlineData(ReasoningEffort.Low, "low")]
    [InlineData(ReasoningEffort.Medium, "medium")]
    [InlineData(ReasoningEffort.High, "high")]
    [InlineData(ReasoningEffort.ExtraHigh, "xhigh")]
    public async Task OtherLevels_SendOnlyTheEffort(ReasoningEffort effort, string wire)
    {
        string body = await BodyFor(new ChatOptions { Reasoning = new ReasoningOptions { Effort = effort } });

        Assert.Contains($"\"reasoning_effort\":\"{wire}\"", body);
        Assert.DoesNotContain("chat_template_kwargs", body);
    }

    [Fact]
    public async Task Streaming_ShapesTheRequestTheSameWay()
    {
        var stub = new StubHttpMessageHandler().Map("http://127.0.0.1:1234/v1/chat/completions", HttpStatusCode.OK, StubHttpMessageHandler.CompletionJson("pong", "my-model"));
        using var http = new HttpClient(stub);
        using var client = new OpenAICompatibleChatClient(Endpoint(), TimeSpan.FromSeconds(5), http);

        // The stub answers with a non-streamed body; the adapter may fail to parse it as SSE, which is not what this test is about.
        try
        {
            await foreach (var _ in client.GetStreamingResponseAsync(new[] { new ChatMessage(ChatRole.User, "ping") }, new ChatOptions { Reasoning = new ReasoningOptions { Effort = ReasoningEffort.None } })) { }
        }
        catch (Exception) { /* see above */ }

        string body = Assert.Single(stub.Requests).Body!;
        Assert.Contains("\"reasoning_effort\":\"none\"", body);
        Assert.Contains("\"chat_template_kwargs\":{\"enable_thinking\":false}", body);
    }

    /// <summary>
    /// A server that validates the level answers 400 with a reason (SGLang + Qwen3.8 rejects
    /// <c>high</c>: "Supported types are xhigh (default), medium, and low"); the turn's notice
    /// must carry that reason, not the SDK's "Service request failed".
    /// </summary>
    [Fact]
    public async Task RejectedRequest_ExplainsWithTheServersMessage()
    {
        const string body = "{\"object\":\"error\",\"message\":\"Unexpected reasoning effort high. Supported types are xhigh (default), medium, and low.\",\"type\":\"BadRequestError\",\"param\":null,\"code\":400}";
        var stub = new StubHttpMessageHandler().Map("http://127.0.0.1:1234/v1/chat/completions", HttpStatusCode.BadRequest, body);
        using var http = new HttpClient(stub);
        using var client = new OpenAICompatibleChatClient(Endpoint(), TimeSpan.FromSeconds(5), http);
        var assistant = new Assistant(client, new ConversationHistory("sys"), new LlmTimeouts(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)), reasoning: ReasoningEffort.High);

        var events = new List<TurnEvent>();
        await foreach (var evt in assistant.RunTurnAsync("hi")) events.Add(evt);

        var notice = Assert.IsType<TurnEvent.Notice>(Assert.Single(events));
        Assert.True(notice.IsError);
        Assert.Equal("Model error: ClientResultException: HTTP 400 (Bad Request): Unexpected reasoning effort high. Supported types are xhigh (default), medium, and low.", notice.Text);
        Assert.Contains("\"reasoning_effort\":\"high\"", Assert.Single(stub.Requests).Body);
    }

    /// <summary>
    /// A model whose chat template renders no <c>tool</c> role (Dolphin-Mistral-24B-Venice on SGLang,
    /// 2026-09-14) answers the opening call/result pairs with 400 and the template's own sentence; the
    /// notice names the setting that talks to it anyway.
    /// </summary>
    [Fact]
    public async Task ToolRoleRejected_NamesTheLlmToolsSetting()
    {
        const string body = "{\"object\":\"error\",\"message\":\"Only user, system and assistant roles are supported!\",\"type\":\"BadRequestError\",\"param\":null,\"code\":400}";
        var stub = new StubHttpMessageHandler().Map("http://127.0.0.1:1234/v1/chat/completions", HttpStatusCode.BadRequest, body);
        using var http = new HttpClient(stub);
        using var client = new OpenAICompatibleChatClient(Endpoint(), TimeSpan.FromSeconds(5), http);
        var assistant = new Assistant(client, new ConversationHistory("sys"), new LlmTimeouts(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)), tools: [new EchoTool()]);

        var events = new List<TurnEvent>();
        await foreach (var evt in assistant.RunTurnAsync("hi")) events.Add(evt);

        var notice = Assert.IsType<TurnEvent.Notice>(Assert.Single(events));
        Assert.True(notice.IsError);
        Assert.Equal(
            "Model error: ClientResultException: HTTP 400 (Bad Request): Only user, system and assistant roles are supported! — this model's chat template accepts no tool messages; turn the setting Model › Offer tools off (/settings › Client › Model) to talk to it without tools",
            notice.Text);
    }

    [Fact]
    public void WithRawFields_LeavesEveryOtherCaseAlone()
    {
        Assert.Null(OpenAICompatibleChatClient.WithRawFields(null));

        var plain = new ChatOptions();
        Assert.Same(plain, OpenAICompatibleChatClient.WithRawFields(plain));

        var high = new ChatOptions { Reasoning = new ReasoningOptions { Effort = ReasoningEffort.High } };
        Assert.Same(high, OpenAICompatibleChatClient.WithRawFields(high));

        Func<IChatClient, object?> mine = _ => null;
        var supplied = new ChatOptions { Reasoning = new ReasoningOptions { Effort = ReasoningEffort.None }, RawRepresentationFactory = mine };
        Assert.Same(supplied, OpenAICompatibleChatClient.WithRawFields(supplied));   // a caller's factory wins

        var none = new ChatOptions { Reasoning = new ReasoningOptions { Effort = ReasoningEffort.None }, Tools = new List<AITool>() };
        var shaped = OpenAICompatibleChatClient.WithRawFields(none)!;
        Assert.NotSame(none, shaped);
        Assert.Null(none.RawRepresentationFactory);              // the caller's instance is not mutated
        Assert.NotNull(shaped.RawRepresentationFactory);
        Assert.Equal(ReasoningEffort.None, shaped.Reasoning!.Effort);
        Assert.NotNull(shaped.Tools);
    }

    /// <summary>The preserve key is taken off the options, the caller's instance and its other properties left alone; a caller's factory still wins.</summary>
    [Fact]
    public void WithRawFields_TakesThePreserveKeyOff()
    {
        var options = new ChatOptions { AdditionalProperties = new AdditionalPropertiesDictionary { [OpenAICompatibleChatClient.PreserveThinkingKey] = true, ["other"] = 1 } };
        var shaped = OpenAICompatibleChatClient.WithRawFields(options)!;
        Assert.False(shaped.AdditionalProperties!.ContainsKey(OpenAICompatibleChatClient.PreserveThinkingKey));
        Assert.Equal(1, shaped.AdditionalProperties["other"]);
        Assert.True(options.AdditionalProperties.ContainsKey(OpenAICompatibleChatClient.PreserveThinkingKey));
        Assert.NotNull(shaped.RawRepresentationFactory);

        Func<IChatClient, object?> mine = _ => null;
        var supplied = new ChatOptions { RawRepresentationFactory = mine, AdditionalProperties = new AdditionalPropertiesDictionary { [OpenAICompatibleChatClient.PreserveThinkingKey] = true } };
        var kept = OpenAICompatibleChatClient.WithRawFields(supplied)!;
        Assert.Same(mine, kept.RawRepresentationFactory);
        Assert.Null(kept.AdditionalProperties);

        var offKey = new ChatOptions { AdditionalProperties = new AdditionalPropertiesDictionary { [OpenAICompatibleChatClient.PreserveThinkingKey] = false } };
        var plain = OpenAICompatibleChatClient.WithRawFields(offKey)!;
        Assert.Null(plain.RawRepresentationFactory);
        Assert.Null(plain.AdditionalProperties);
    }

    // ── Thinking sent back (2026-09-28) ─────────────────────────────────────

    private static ChatOptions Preserving(ReasoningEffort? effort = null) => new()
    {
        Reasoning = effort is { } e ? new ReasoningOptions { Effort = e } : null,
        AdditionalProperties = new AdditionalPropertiesDictionary { [OpenAICompatibleChatClient.PreserveThinkingKey] = true },
    };

    private static async Task<string> BodyFor(IEnumerable<ChatMessage> messages, ChatOptions? options = null)
    {
        var stub = new StubHttpMessageHandler().Map("http://127.0.0.1:1234/v1/chat/completions", HttpStatusCode.OK, StubHttpMessageHandler.CompletionJson("pong", "my-model"));
        using var http = new HttpClient(stub);
        using var client = new OpenAICompatibleChatClient(Endpoint(), TimeSpan.FromSeconds(5), http);

        await client.GetResponseAsync(messages, options);

        return Assert.Single(stub.Requests).Body!;
    }

    /// <summary>An earlier turn (thinking + text) and the turn in flight (thinking + a call, its result).</summary>
    private static List<ChatMessage> TwoTurns() =>
    [
        new(ChatRole.System, "sys"),
        new(ChatRole.User, "first question"),
        new(ChatRole.Assistant, [new TextReasoningContent("old musing"), new TextContent("first answer")]),
        new(ChatRole.User, "second question"),
        new(ChatRole.Assistant, [new TextReasoningContent("fresh musing"), new FunctionCallContent("c1", "echo", new Dictionary<string, object?> { ["text"] = "hi" })]),
        new(ChatRole.Tool, [new FunctionResultContent("c1", "hi")]),
    ];

    [Fact]
    public async Task TheTurnInFlight_SendsItsThinkingBack_WithItsCallsIntact()
    {
        var messages = TwoTurns();
        string body = await BodyFor(messages);

        using var document = System.Text.Json.JsonDocument.Parse(body);
        var wire = document.RootElement.GetProperty("messages");
        var inFlight = wire[4];
        Assert.Equal("assistant", inFlight.GetProperty("role").GetString());
        Assert.Equal("fresh musing", inFlight.GetProperty("reasoning_content").GetString());
        var call = Assert.Single(inFlight.GetProperty("tool_calls").EnumerateArray());
        Assert.Equal("c1", call.GetProperty("id").GetString());
        Assert.Equal("echo", call.GetProperty("function").GetProperty("name").GetString());
        Assert.Equal("{\"text\":\"hi\"}", call.GetProperty("function").GetProperty("arguments").GetString());
        Assert.Equal("tool", wire[5].GetProperty("role").GetString());

        // The earlier turn goes as it always did, and nothing asks the template to keep it.
        Assert.False(wire[2].TryGetProperty("reasoning_content", out _));
        Assert.DoesNotContain("old musing", body);
        Assert.DoesNotContain("chat_template_kwargs", body);

        // The history's own messages are not touched.
        Assert.All(messages, m => Assert.Null(m.RawRepresentation));
    }

    [Fact]
    public async Task PreserveThinking_SendsEveryTurnsThinking_AndAsksTheTemplateToKeepIt()
    {
        string body = await BodyFor(TwoTurns(), Preserving());

        using var document = System.Text.Json.JsonDocument.Parse(body);
        var wire = document.RootElement.GetProperty("messages");
        Assert.Equal("old musing", wire[2].GetProperty("reasoning_content").GetString());
        Assert.Equal("first answer", wire[2].GetProperty("content").GetString());
        Assert.Equal("fresh musing", wire[4].GetProperty("reasoning_content").GetString());
        Assert.Contains("\"chat_template_kwargs\":{\"preserve_thinking\":true,\"clear_thinking\":false}", body);
        Assert.DoesNotContain(OpenAICompatibleChatClient.PreserveThinkingKey, body);
    }

    [Fact]
    public async Task PreserveThinking_WithReasoningNone_SendsBothSwitchesInOneObject()
    {
        string body = await BodyFor([new ChatMessage(ChatRole.User, "ping")], Preserving(ReasoningEffort.None));

        Assert.Contains("\"reasoning_effort\":\"none\"", body);
        Assert.Contains("\"chat_template_kwargs\":{\"enable_thinking\":false,\"preserve_thinking\":true,\"clear_thinking\":false}", body);
    }

    // ── A call that never parsed goes out as {} (2026-10-18) ────────────────

    /// <summary>A call M.E.AI kept with null arguments after its JSON failed to parse (the reply was cut off mid-way).</summary>
    private static FunctionCallContent BrokenCall(string id = "bad") =>
        new(id, "present_plan", null) { Exception = new System.Text.Json.JsonException("cut off") };

    /// <summary>The arguments string of the call with <paramref name="id"/> in <paramref name="body"/>'s messages.</summary>
    private static string WireArguments(string body, string id)
    {
        using var document = System.Text.Json.JsonDocument.Parse(body);
        foreach (var message in document.RootElement.GetProperty("messages").EnumerateArray())
        {
            if (message.TryGetProperty("tool_calls", out var calls))
            {
                foreach (var call in calls.EnumerateArray())
                {
                    if (call.GetProperty("id").GetString() == id)
                    {
                        return call.GetProperty("function").GetProperty("arguments").GetString()!;
                    }
                }
            }
        }

        throw new Xunit.Sdk.XunitException("No call " + id + " in the body.");
    }

    /// <summary>SGLang's 400 ("function.arguments must be a JSON object"): a broken call in a settled turn, thinking beside it, the next message after.</summary>
    [Fact]
    public async Task ACallThatNeverParsed_InAnEarlierTurn_GoesOutAsAnEmptyObject()
    {
        var broken = BrokenCall();
        List<ChatMessage> messages =
        [
            new(ChatRole.System, "sys"),
            new(ChatRole.User, "plan it"),
            new(ChatRole.Assistant, [new TextReasoningContent("writing the plan"), broken]),
            new(ChatRole.Tool, [new FunctionResultContent("bad", "Error: the arguments for 'present_plan' could not be parsed")]),
            new(ChatRole.Assistant, "done"),
            new(ChatRole.User, "next"),
        ];

        string body = await BodyFor(messages);

        Assert.Equal("{}", WireArguments(body, "bad"));
        Assert.DoesNotContain("\"arguments\":\"null\"", body);

        // The history's call keeps its null arguments and its parse error.
        Assert.Null(broken.Arguments);
        Assert.NotNull(broken.Exception);
        Assert.Same(broken, messages[2].Contents[1]);
    }

    /// <summary>In the turn in flight, with thinking (the raw message path) and without it (the adapter's), through both entry points.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task ACallThatNeverParsed_InTheTurnInFlight_GoesOutAsAnEmptyObject(bool thinking, bool streaming)
    {
        List<AIContent> reply = thinking ? [new TextReasoningContent("musing"), BrokenCall()] : [BrokenCall()];
        List<ChatMessage> messages =
        [
            new(ChatRole.User, "plan it"),
            new(ChatRole.Assistant, reply),
            new(ChatRole.Tool, [new FunctionResultContent("bad", "Error")]),
        ];

        var stub = new StubHttpMessageHandler().Map("http://127.0.0.1:1234/v1/chat/completions", HttpStatusCode.OK, StubHttpMessageHandler.CompletionJson("pong", "my-model"));
        using var http = new HttpClient(stub);
        using var client = new OpenAICompatibleChatClient(Endpoint(), TimeSpan.FromSeconds(5), http);
        if (streaming)
        {
            // The stub answers with a non-streamed body; the adapter may fail to parse it as SSE, which is not what this test is about.
            try
            {
                await foreach (var _ in client.GetStreamingResponseAsync(messages)) { }
            }
            catch (Exception) { /* see above */ }
        }
        else
        {
            await client.GetResponseAsync(messages);
        }

        string body = Assert.Single(stub.Requests).Body!;
        Assert.Equal("{}", WireArguments(body, "bad"));
        if (thinking)
        {
            Assert.Contains("\"reasoning_content\":\"musing\"", body);
        }
    }

    [Fact]
    public void WithCallArguments_LeavesAListWithNoBrokenCallAlone()
    {
        List<ChatMessage> messages =
        [
            new(ChatRole.User, "q"),
            new(ChatRole.Assistant, [new FunctionCallContent("c1", "echo", new Dictionary<string, object?> { ["text"] = "hi" })]),
            new(ChatRole.Tool, [new FunctionResultContent("c1", "hi")]),
        ];

        Assert.Same(messages, OpenAICompatibleChatClient.WithCallArguments(messages));
    }

    [Fact]
    public void WithCallArguments_CopiesOnlyTheBrokenCallsMessage_WithNoRawMessage()
    {
        var good = new FunctionCallContent("c1", "echo", new Dictionary<string, object?> { ["text"] = "hi" });
        var broken = BrokenCall();
        var assistant = new ChatMessage(ChatRole.Assistant, [new TextContent("both"), good, broken]) { RawRepresentation = new object() };
        var user = new ChatMessage(ChatRole.User, "q");
        List<ChatMessage> messages = [user, assistant];

        var sent = OpenAICompatibleChatClient.WithCallArguments(messages).ToList();

        Assert.Same(user, sent[0]);
        Assert.NotSame(assistant, sent[1]);
        Assert.Null(sent[1].RawRepresentation);
        Assert.NotSame(assistant.Contents, sent[1].Contents);
        Assert.Same(good, sent[1].Contents[1]);
        var fixedCall = Assert.IsType<FunctionCallContent>(sent[1].Contents[2]);
        Assert.Equal("bad", fixedCall.CallId);
        Assert.Equal("present_plan", fixedCall.Name);
        Assert.Empty(fixedCall.Arguments!);

        // The history's own message is unchanged.
        Assert.Same(broken, assistant.Contents[2]);
        Assert.Null(broken.Arguments);
        Assert.NotNull(assistant.RawRepresentation);
    }

    /// <summary>A message with no thinking, or only the Anthropic API's signed thinking, goes through the adapter as before.</summary>
    [Fact]
    public void WithReasoningBack_LeavesMessagesWithoutThinkingAlone()
    {
        List<ChatMessage> messages =
        [
            new(ChatRole.User, "q"),
            new(ChatRole.Assistant, [new TextContent("plain")]),
            new(ChatRole.Assistant, [new TextReasoningContent("signed") { ProtectedData = "sig" }, new TextContent("claude")]),
        ];

        Assert.Same(messages, OpenAICompatibleChatClient.WithReasoningBack(messages, preserveAll: true));
    }

    /// <summary>
    /// A reply that was only thinking goes out with an empty content beside its thinking (2026-11-30, the log: llama.cpp refuses an assistant
    /// message holding neither <c>content</c> nor <c>tool_calls</c>); calls alone still carry no content.
    /// </summary>
    [Fact]
    public void AssistantWithThinking_ThinkingOnly_HasAnEmptyContent_CallsOnlyNone()
    {
        static string Json(OpenAI.Chat.ChatMessage raw)
        {
            var buffer = new System.Buffers.ArrayBufferWriter<byte>();
            using (var writer = new System.Text.Json.Utf8JsonWriter(buffer))
            {
                ((System.ClientModel.Primitives.IJsonModel<OpenAI.Chat.ChatMessage>)raw).Write(writer, System.ClientModel.Primitives.ModelReaderWriterOptions.Json);
            }

            return System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
        }

        string thinkingOnly = Json(OpenAICompatibleChatClient.AssistantWithThinking(new ChatMessage(ChatRole.Assistant, [new TextReasoningContent("t")]), "t"));
        Assert.Contains("\"content\":\"\"", thinkingOnly);
        Assert.Contains("\"reasoning_content\":\"t\"", thinkingOnly);
        Assert.DoesNotContain("tool_calls", thinkingOnly);

        string callsOnly = Json(OpenAICompatibleChatClient.AssistantWithThinking(
            new ChatMessage(ChatRole.Assistant, [new TextReasoningContent("t"), new FunctionCallContent("c1", "read_file", new Dictionary<string, object?>())]), "t"));
        Assert.Contains("tool_calls", callsOnly);
        Assert.DoesNotContain("\"content\":\"\"", callsOnly);
    }

    [Fact]
    public void AssistantWithThinking_TextOnly_HasNoToolCalls()
    {
        var raw = OpenAICompatibleChatClient.AssistantWithThinking(new ChatMessage(ChatRole.Assistant, [new TextReasoningContent("t"), new TextContent("answer")]), "t");
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        using (var writer = new System.Text.Json.Utf8JsonWriter(buffer))
        {
            ((System.ClientModel.Primitives.IJsonModel<OpenAI.Chat.ChatMessage>)raw).Write(writer, System.ClientModel.Primitives.ModelReaderWriterOptions.Json);
        }

        string json = System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
        Assert.Contains("\"reasoning_content\":\"t\"", json);
        Assert.Contains("answer", json);
        Assert.DoesNotContain("tool_calls", json);
    }

    // ── Context overflow over the real client (2026-11-09) ─────────────────

    /// <summary>llama-server's real overflow body: the numbers in the message and in the token fields.</summary>
    private const string LlamaOverflow = "{\"error\":{\"code\":400,\"message\":\"request (518 tokens) exceeds the available context size (512 tokens), try increasing it\",\"type\":\"exceed_context_size_error\",\"n_prompt_tokens\":518,\"n_ctx\":512}}";

    private const string ChunkHead = "data: {\"id\":\"c1\",\"object\":\"chat.completion.chunk\",\"created\":1,\"model\":\"my-model\",";

    private static string DoneStream() =>
        ChunkHead + "\"choices\":[{\"index\":0,\"delta\":{\"role\":\"assistant\",\"content\":\"done\"},\"finish_reason\":null}]}\n\n"
        + ChunkHead + "\"choices\":[{\"index\":0,\"delta\":{},\"finish_reason\":\"stop\"}]}\n\n"
        + "data: [DONE]\n\n";

    /// <summary>A history whose older turn holds a 3,000-character read the overflow's prune can stub.</summary>
    private static ConversationHistory WithAnOlderRead()
    {
        var history = new ConversationHistory("sys");
        history.AddMessage(new ChatMessage(ChatRole.User, "read it"));
        history.AddMessage(new ChatMessage(ChatRole.Assistant, [new FunctionCallContent("o1", "read_file", new Dictionary<string, object?> { ["path"] = "a.txt" })]));
        history.AddMessage(new ChatMessage(ChatRole.Tool, [new FunctionResultContent("o1", new string('x', 3000))]));
        history.AddMessage(new ChatMessage(ChatRole.Assistant, "read"));
        return history;
    }

    private static async Task<(List<TurnEvent> Events, StubHttpMessageHandler Stub, Assistant Assistant)> OverflowTurn(
        Func<int, HttpResponseMessage> answer, Assistant.TurnContextGuard? guard)
    {
        int sent = 0;
        var stub = new StubHttpMessageHandler().Map("http://127.0.0.1:1234/v1/chat/completions", (_, _) => Task.FromResult(answer(sent++)));
        using var http = new HttpClient(stub);
        using var client = new OpenAICompatibleChatClient(Endpoint(), TimeSpan.FromSeconds(5), http);
        var assistant = new Assistant(client, WithAnOlderRead(), new LlmTimeouts(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10))) { ContextGuard = guard };

        var events = new List<TurnEvent>();
        await foreach (var evt in assistant.RunTurnAsync("hi")) events.Add(evt);
        return (events, stub, assistant);
    }

    /// <summary>
    /// llama-server's 400 (its token fields are in the raw body, not in what <c>ServerDetail</c> keeps): the older turn is pruned, the
    /// smaller window raised, and the request sent again and answered.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ContextOverflow_IsShrunk_AndSentAgain(bool padded)
    {
        string body = padded
            ? LlamaOverflow.Replace("try increasing it", "try increasing it" + new string('.', 400), StringComparison.Ordinal)
            : LlamaOverflow;
        var (events, stub, assistant) = await OverflowTurn(
            n => n == 0 ? StubHttpMessageHandler.Json(HttpStatusCode.BadRequest, body) : StubHttpMessageHandler.Json(HttpStatusCode.OK, DoneStream(), "text/event-stream"),
            new Assistant.TurnContextGuard(1000, 80, ToolCompactMode.Prune));

        Assert.DoesNotContain(events.OfType<TurnEvent.Notice>(), n => n.IsError);
        Assert.Equal(512, Assert.Single(events.OfType<TurnEvent.ServerLimit>()).Tokens);
        Assert.Contains(events.OfType<TurnEvent.Notice>(), n => n.Text == TurnText.OverflowNotice(new ContextOverflow("", 518, 512, null)));
        Assert.Single(events.OfType<TurnEvent.Compacted>());
        Assert.Equal(2, stub.Requests.Count);
        Assert.Contains(new string('x', 3000), stub.Requests[0].Body);
        Assert.DoesNotContain(new string('x', 3000), stub.Requests[1].Body);
        Assert.Equal(1000, assistant.ContextGuard!.WindowTokens);   // the turn judged the rest by 512 in a local (P3-10); the host keeps the server's figure
    }

    [Fact]
    public async Task ContextOverflow_Twice_EndsWithTheContextWindowError()
    {
        var (events, stub, _) = await OverflowTurn(_ => StubHttpMessageHandler.Json(HttpStatusCode.BadRequest, LlamaOverflow), new Assistant.TurnContextGuard(1000, 80, ToolCompactMode.Prune));

        Assert.Equal(2, stub.Requests.Count);
        var error = Assert.IsType<TurnEvent.Notice>(events[^1]);
        Assert.True(error.IsError);
        Assert.Equal(ModelErrorText.TooLong(new ContextOverflow("llama-server fields", 518, 512, null), ToolCompactMode.Prune), error.Text);
    }

    /// <summary>LM Studio wraps llama-server's error in a 500, its fields escaped inside the outer message: the context-window text, not "failed on its side".</summary>
    [Fact]
    public async Task LmStudiosWrappedOverflow_ReadsAsTheContextWindowError()
    {
        const string body = "{\"error\":{\"code\":\"unknown\",\"message\":\"Engine protocol predict request returned 400: {\\\"error\\\":{\\\"code\\\":400,\\\"message\\\":\\\"the request exceeds the available context size, try increasing it\\\",\\\"type\\\":\\\"exceed_context_size_error\\\",\\\"n_prompt_tokens\\\":518,\\\"n_ctx\\\":512}}\",\"type\":\"internal_error\"}}";
        var (events, stub, _) = await OverflowTurn(_ => StubHttpMessageHandler.Json(HttpStatusCode.InternalServerError, body), guard: null);

        Assert.Single(stub.Requests);
        Assert.Equal(512, Assert.Single(events.OfType<TurnEvent.ServerLimit>()).Tokens);
        var error = Assert.IsType<TurnEvent.Notice>(events[^1]);
        Assert.StartsWith("The request was too long for the model's context window (518 of 512 tokens). ", error.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APlain500_StillReadsAsTheServerFailing()
    {
        var (events, _, _) = await OverflowTurn(_ => StubHttpMessageHandler.Json(HttpStatusCode.InternalServerError, "{\"error\":{\"message\":\"CUDA out of memory\"}}"), guard: null);

        var error = Assert.IsType<TurnEvent.Notice>(Assert.Single(events));
        Assert.StartsWith("The LLM server failed on its side (", error.Text, StringComparison.Ordinal);
        Assert.Empty(events.OfType<TurnEvent.ServerLimit>());
    }

    /// <summary>A refused key (2026-10-04, the UI review): one line with the way on, never the exception chain.</summary>
    [Fact]
    public async Task RefusedKey_IsOneLineWithTheWayOn()
    {
        var stub = new StubHttpMessageHandler().Map("http://127.0.0.1:1234/v1/chat/completions", HttpStatusCode.Unauthorized, "{\"error\":{\"message\":\"bad key\"}}");
        using var http = new HttpClient(stub);
        using var client = new OpenAICompatibleChatClient(Endpoint(), TimeSpan.FromSeconds(5), http);
        var assistant = new Assistant(client, new ConversationHistory("sys"), new LlmTimeouts(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)));

        var events = new List<TurnEvent>();
        await foreach (var evt in assistant.RunTurnAsync("hi")) events.Add(evt);

        var notice = Assert.IsType<TurnEvent.Notice>(Assert.Single(events));
        Assert.True(notice.IsError);
        Assert.StartsWith("The LLM server refused the key (HTTP 401", notice.Text);
        Assert.EndsWith(ModelErrorText.KeyNextStep, notice.Text);
    }
}

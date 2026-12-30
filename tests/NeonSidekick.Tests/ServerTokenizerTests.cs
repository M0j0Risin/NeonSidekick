using System.Net;
using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// The server's own tokenizer put to use (2026-12-25, the user's ask): which servers may be asked, a level as vLLM's and SGLang's template takes it, the
/// mid-turn guard's round counted instead of guessed, and the next request counted for <c>/usage</c>.
/// </summary>
public class ServerTokenizerTests
{
    private const string Root = "http://127.0.0.1:1234";

    private readonly StubHttpMessageHandler _http = new();

    private OpenAICompatibleChatClient Client(string? ownedBy = null, bool llamaCpp = false, string url = Root) =>
        new(new LlmEndpoint(new Uri(url), "my-model", "k", "test") { OwnedBy = ownedBy }, TimeSpan.FromSeconds(5), new HttpClient(_http)) { LlamaCpp = llamaCpp };

    private List<string> Bodies(string path) => [.. _http.Requests.Where(r => r.Uri.AbsolutePath == path).Select(r => r.Body!)];

    [Fact]
    public void OnlyServersKnownToBeTheUsersOwnKind_MayBeAsked()
    {
        Assert.True(Client("vllm").OwnTokenizer);
        Assert.True(Client("sglang").OwnTokenizer);
        Assert.True(Client(llamaCpp: true).OwnTokenizer);
        Assert.True(Client(url: "http://docker.localhost/vllm_a").OwnTokenizer);
        Assert.False(Client().OwnTokenizer);                                                 // not recognized
        Assert.False(Client("organization_owner").OwnTokenizer);                             // LM Studio
        Assert.False(Client("library").OwnTokenizer);                                        // Ollama
        Assert.False(Client("vllm", url: "https://api.openai.com").OwnTokenizer);            // hosted, whatever its list says
    }

    /// <summary>A <c>/tokenize</c> that renders as the user's Qwen3.8 on SGLang did: one id per level, <c>high</c> a 400.</summary>
    private void MapQwen38() => _http.Map(Root + "/tokenize", async (request, ct) =>
    {
        using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
        string? effort = null;
        bool off = false;
        if (body.RootElement.TryGetProperty("chat_template_kwargs", out var kwargs))
        {
            effort = kwargs.TryGetProperty("reasoning_effort", out var word) ? word.GetString() : null;
            off = kwargs.TryGetProperty("enable_thinking", out var on) && !on.GetBoolean();
        }

        return effort == "high" ? StubHttpMessageHandler.Json(HttpStatusCode.BadRequest, "{}")
            : StubHttpMessageHandler.Json(HttpStatusCode.OK, "{\"tokens\":[1," + (off ? 2 : effort switch { "low" => 3, "medium" => 4, _ => 5 }) + "]}");
    });

    /// <summary>The failure this fixes: <c>high</c> on SGLang's Qwen3.8 was a 400 on every turn. The levels are asked once for the client's life.</summary>
    [Fact]
    public async Task SgLang_ALevelTheTemplateRefuses_GoesOutAsTheNearestItTakes_AskedOnce()
    {
        MapQwen38();
        _http.Map(Root + "/v1/chat/completions", HttpStatusCode.OK, StubHttpMessageHandler.CompletionJson("pong", "my-model"));
        using var client = Client("sglang");

        Assert.Null(client.ReasoningChoices);
        await client.GetResponseAsync([new ChatMessage(ChatRole.User, "ping")], new ChatOptions { Reasoning = new ReasoningOptions { Effort = ReasoningEffort.High } });
        int asked = Bodies("/tokenize").Count;
        await client.GetResponseAsync([new ChatMessage(ChatRole.User, "ping")], new ChatOptions { Reasoning = new ReasoningOptions { Effort = ReasoningEffort.Low } });

        var chats = Bodies("/v1/chat/completions");
        Assert.Contains("\"reasoning_effort\":\"xhigh\"", chats[0], StringComparison.Ordinal);
        Assert.Contains("\"reasoning_effort\":\"low\"", chats[1], StringComparison.Ordinal);
        Assert.Equal(asked, Bodies("/tokenize").Count);
        Assert.Equal("none, low, medium or xhigh", client.ReasoningChoices!.Words);
    }

    [Fact]
    public async Task ASgLangWithoutTheRoute_KeepsAllFive_AndSendsTheLevelAsAsked()
    {
        _http.Map(Root + "/v1/chat/completions", HttpStatusCode.OK, StubHttpMessageHandler.CompletionJson("pong", "my-model"));
        using var client = Client("sglang");
        await client.GetResponseAsync([new ChatMessage(ChatRole.User, "ping")], new ChatOptions { Reasoning = new ReasoningOptions { Effort = ReasoningEffort.High } });
        Assert.Contains("\"reasoning_effort\":\"high\"", Assert.Single(Bodies("/v1/chat/completions")), StringComparison.Ordinal);
        Assert.Null(client.ReasoningChoices);
    }

    /// <summary>
    /// A template that doesn't think unless told to, with levels of its own (2026-12-26, the review's #14): each is asked with the switch on, as a turn sends
    /// it, or they all render as off. A switch question that got no answer is no answer for the connection either: the next turn asks again.
    /// </summary>
    [Fact]
    public async Task ATemplateOffByDefault_IsAskedItsLevelsWithTheSwitchOn_AndAFailedSwitchIsAskedAgain()
    {
        bool fails = true;
        _http.Map(Root + "/tokenize", async (request, ct) =>
        {
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            string? effort = null;
            bool on = false;
            if (body.RootElement.TryGetProperty("chat_template_kwargs", out var kwargs))
            {
                effort = kwargs.TryGetProperty("reasoning_effort", out var word) ? word.GetString() : null;
                on = kwargs.TryGetProperty("enable_thinking", out var thinking) && thinking.GetBoolean();
            }

            return fails && on && effort is null ? StubHttpMessageHandler.Json(HttpStatusCode.ServiceUnavailable, "{}")
                : StubHttpMessageHandler.Json(HttpStatusCode.OK, "{\"tokens\":[1," + (!on ? 2 : effort switch { "low" => 3, "high" or "xhigh" => 5, _ => 4 }) + "]}");
        });
        _http.Map(Root + "/v1/chat/completions", HttpStatusCode.OK, StubHttpMessageHandler.CompletionJson("pong", "my-model"));
        using var client = Client("vllm");

        Assert.Null(await client.LearnReasoningAsync(CancellationToken.None));
        Assert.False(client.ReasoningFinal);

        fails = false;
        Assert.Equal("none, low, medium or xhigh", (await client.LearnReasoningAsync(CancellationToken.None))!.Words);
        Assert.True(client.ReasoningFinal);
        await client.GetResponseAsync([new ChatMessage(ChatRole.User, "ping")], new ChatOptions { Reasoning = new ReasoningOptions { Effort = ReasoningEffort.Low } });
        string chat = Assert.Single(Bodies("/v1/chat/completions"));
        Assert.Contains("\"reasoning_effort\":\"low\"", chat, StringComparison.Ordinal);
        Assert.Contains("\"enable_thinking\":true", chat, StringComparison.Ordinal);
    }

    /// <summary>
    /// The levels someone else learned (2026-12-30, the review's #6: LM Studio's own answer, or a measurement) stand while the template says nothing, and
    /// give way to its own word.
    /// </summary>
    [Fact]
    public async Task ToldLevels_StandUntilTheTemplateSpeaks()
    {
        bool answers = false;
        _http.Map(Root + "/tokenize", async (request, ct) =>
        {
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            string? effort = body.RootElement.TryGetProperty("chat_template_kwargs", out var kwargs) && kwargs.TryGetProperty("reasoning_effort", out var word) ? word.GetString() : null;
            return !answers ? StubHttpMessageHandler.Json(HttpStatusCode.ServiceUnavailable, "{}")
                : StubHttpMessageHandler.Json(HttpStatusCode.OK, "{\"tokens\":[1," + (effort switch { "low" => 3, "high" or "xhigh" => 5, _ => 4 }) + "]}");
        });
        using var client = Client("vllm");
        var told = ReasoningChoices.OnOff;

        Assert.Null(client.ReasoningChoices);
        client.TellReasoning(told);
        Assert.Same(told, client.ReasoningChoices);
        Assert.Same(told, await client.LearnReasoningAsync(CancellationToken.None));   // asked, and no answer

        answers = true;
        var own = await client.LearnReasoningAsync(CancellationToken.None);
        Assert.NotNull(own);
        Assert.Equal(own.Words, client.ReasoningChoices!.Words);
        Assert.NotEqual(told.Words, own.Words);
    }

    /// <summary>Thinking off asked of a template that can't (2026-12-26, the review's #7): the level it comes out as is what goes out.</summary>
    [Fact]
    public async Task OffOnATemplateThatAlwaysThinks_GoesOutAsTheLevelItIs()
    {
        _http.Map(Root + "/tokenize", async (request, ct) =>
        {
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            string? effort = body.RootElement.TryGetProperty("chat_template_kwargs", out var kwargs) && kwargs.TryGetProperty("reasoning_effort", out var word) ? word.GetString() : null;
            return StubHttpMessageHandler.Json(HttpStatusCode.OK, "{\"tokens\":[1," + (effort switch { "low" => 3, "high" or "xhigh" => 5, _ => 4 }) + "]}");
        });
        _http.Map(Root + "/v1/chat/completions", HttpStatusCode.OK, StubHttpMessageHandler.CompletionJson("pong", "my-model"));
        using var client = Client("sglang");

        await client.GetResponseAsync([new ChatMessage(ChatRole.User, "ping")], new ChatOptions { Reasoning = new ReasoningOptions { Effort = ReasoningEffort.None } });

        string chat = Assert.Single(Bodies("/v1/chat/completions"));
        Assert.Contains("\"reasoning_effort\":\"medium\"", chat, StringComparison.Ordinal);
        Assert.DoesNotContain("\"enable_thinking\":false", chat, StringComparison.Ordinal);
        Assert.Equal("low, medium or xhigh", client.ReasoningChoices!.Words);
    }

    // ── The mid-turn guard ──────────────────────────────────────────────────

    private static string LongText(int length) => new('x', length);

    /// <summary>Two echo rounds over a 1,000-token window at 80%, the second leaving <paramref name="used"/> tokens counted; the server counts <paramref name="tokens"/> for any text.</summary>
    private async Task<(List<TurnEvent> Events, int Asked)> Loop(long used, int? tokens, HttpStatusCode status = HttpStatusCode.OK, bool own = true)
    {
        _http.Map(Root + "/tokenize", status, "{\"tokens\":[" + string.Join(',', Enumerable.Repeat("1", tokens ?? 0)) + "]}");
        using var counter = Client(llamaCpp: own);
        var fake = new FakeChatClient { Inner = counter };
        fake.Enqueue(FakeChatClient.Call("c1", "echo", new Dictionary<string, object?> { ["text"] = LongText(300) }), FakeChatClient.Usage(99, 1));
        fake.Enqueue(FakeChatClient.Call("c2", "echo", new Dictionary<string, object?> { ["text"] = LongText(300) }), FakeChatClient.Usage(used - 1, 1));
        fake.EnqueueText("done");
        var assistant = new Assistant(fake, new ConversationHistory("sys"), new LlmTimeouts(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)))
        {
            Tools = [new EchoTool()],
            ContextGuard = new Assistant.TurnContextGuard(1000, 80, ToolCompactMode.Prune),
        };
        var events = new List<TurnEvent>();
        await foreach (var evt in assistant.RunTurnAsync("go"))
        {
            events.Add(evt);
        }

        return (events, _http.Requests.Count(r => r.Uri.AbsolutePath == "/tokenize"));
    }

    /// <summary>720 used and a 306-character result: 102 tokens by the guess, past the share; 60 by the count, under it.</summary>
    [Fact]
    public async Task Guard_AProseRound_TheGuessWouldCompact_GoesOnByTheCount()
    {
        var (events, asked) = await Loop(720, 60);
        Assert.Empty(events.OfType<TurnEvent.Notice>());
        Assert.Equal(1, asked);   // the first round, 100 used, couldn't trip even at a token a character
    }

    /// <summary>600 used: 102 by the guess goes on; 300 by the count (numbers, JSON) is past the share.</summary>
    [Fact]
    public async Task Guard_ADenseRound_TheGuessWouldPass_CompactsByTheCount()
    {
        var (events, _) = await Loop(600, 300);
        Assert.Single(events.OfType<TurnEvent.Notice>());
    }

    [Fact]
    public async Task Guard_WithNoAnswer_OrAServerNeverAsked_GuessesAtThree()
    {
        var (events, asked) = await Loop(720, null, HttpStatusCode.ServiceUnavailable);
        Assert.Single(events.OfType<TurnEvent.Notice>());
        Assert.Equal(1, asked);

        _http.Requests.Clear();
        (events, asked) = await Loop(720, 60, own: false);
        Assert.Single(events.OfType<TurnEvent.Notice>());
        Assert.Equal(0, asked);
    }

    /// <summary>The cut at the round's own figure: dense text is cut further for the same budget, prose less; no figure is three as before.</summary>
    [Fact]
    public void TheCut_FollowsTheMeasuredFigure()
    {
        List<ChatMessage> messages =
        [
            new(ChatRole.User, "go"),
            new(ChatRole.Assistant, [new FunctionCallContent("c1", "read_file")]),
            new(ChatRole.Tool, [new FunctionResultContent("c1", LongText(30_000))]),
        ];
        int After(double? perToken) => Assert.Single((perToken is { } p
            ? ConversationCompactor.CutLatestResults(messages, 6_000, protectSkills: true, charsPerToken: p)
            : ConversationCompactor.CutLatestResults(messages, 6_000, protectSkills: true)).Cuts).After;

        Assert.Equal(After(null), After(3));
        Assert.InRange(After(null), 17_500, 18_300);
        Assert.InRange(After(1), 5_500, 6_300);
        Assert.InRange(After(4), 23_500, 24_300);
    }

    // ── The next request counted ────────────────────────────────────────────

    private static readonly ChatMessage[] Conversation = [new(ChatRole.System, "sys"), new(ChatRole.User, ".")];

    private static ChatOptions Options() => new() { Tools = [new EchoTool()], Reasoning = new ReasoningOptions { Effort = ReasoningEffort.None } };

    /// <summary>llama.cpp gets the very body the chat would send: the same client, the same writer.</summary>
    [Fact]
    public async Task CountRequest_OnLlamaCpp_SendsTheChatsOwnBody_AndGeneratesNothing()
    {
        _http.Map(Root + "/v1/chat/completions/input_tokens", HttpStatusCode.OK, "{\"object\":\"response.input_tokens\",\"input_tokens\":1234}");
        _http.Map(Root + "/v1/chat/completions", HttpStatusCode.OK, StubHttpMessageHandler.CompletionJson("pong", "my-model"));
        using var client = Client(llamaCpp: true);

        Assert.Equal((1234L, true), await client.CountRequestAsync(Conversation, Options(), CancellationToken.None));
        Assert.Empty(Bodies("/v1/chat/completions"));
        await client.GetResponseAsync(Conversation, Options());
        Assert.Equal(Assert.Single(Bodies("/v1/chat/completions")), Assert.Single(Bodies("/v1/chat/completions/input_tokens")));
    }

    [Fact]
    public async Task CountRequest_OnVLlm_AsksTokenize_WithTheToolsAndTheEffortAmongTheKwargs()
    {
        _http.Map(Root + "/tokenize", HttpStatusCode.OK, "{\"tokens\":[1,2,3]}");
        using var client = Client("vllm");

        Assert.Equal((3L, true), await client.CountRequestAsync(Conversation, Options(), CancellationToken.None));
        using var body = JsonDocument.Parse(Bodies("/tokenize")[^1]);
        var root = body.RootElement;
        Assert.Equal(2, root.GetProperty("messages").GetArrayLength());
        Assert.Equal(1, root.GetProperty("tools").GetArrayLength());
        Assert.True(root.GetProperty("add_generation_prompt").GetBoolean());
        Assert.False(root.TryGetProperty("reasoning_effort", out _));
        Assert.Equal("none", root.GetProperty("chat_template_kwargs").GetProperty("reasoning_effort").GetString());
        Assert.False(root.GetProperty("chat_template_kwargs").GetProperty("enable_thinking").GetBoolean());
    }

    /// <summary>SGLang's count leaves pictures out, so their estimate is added and the figure isn't exact; a server without the route is asked once.</summary>
    [Fact]
    public async Task CountRequest_SgLangsPictures_AreEstimated_AndAMissingRouteIsAskedOnce()
    {
        _http.Map(Root + "/tokenize", HttpStatusCode.OK, "{\"tokens\":[1,2,3]}");
        using var sglang = Client("sglang");
        ChatMessage[] pictured = [new(ChatRole.User, [new TextContent("look"), new DataContent(new byte[] { 1, 2, 3 }, "image/png")])];
        var counted = await sglang.CountRequestAsync(pictured, null, CancellationToken.None);
        Assert.Equal((3L + ConversationCompactor.PictureTokens, false), counted);

        _http.Map(Root + "/v1/chat/completions/input_tokens", HttpStatusCode.NotFound, "{}");
        using var old = Client(llamaCpp: true);   // a llama.cpp from before the route
        Assert.Null(await old.CountRequestAsync(Conversation, null, CancellationToken.None));
        Assert.Null(await old.CountRequestAsync(Conversation, null, CancellationToken.None));
        Assert.Single(Bodies("/v1/chat/completions/input_tokens"));

        using var other = Client();
        Assert.Null(await other.CountRequestAsync(Conversation, null, CancellationToken.None));
    }

    private static ContextFacts Facts(long text) =>
        new(new ContextLength(32_768, "n_ctx on /props"), 0, [("Rules", 1_000)], [], null, new ConversationCompactor.TokenEstimate(text, 0, 0, 0, 0, 0), 0, false);

    [Fact]
    public void CountedAhead_ShowsTheCount_WithNoLast_AndTheEstimateOnceSomethingChanged()
    {
        var facts = UsageText.CountedAhead(Facts(0), 1_500, 1_000, exact: true);
        string lines = string.Join('\n', UsageText.ContextLines(facts));
        Assert.Contains("Context: 1,500 of 32,768 tokens", lines, StringComparison.Ordinal);
        Assert.DoesNotContain("last", lines, StringComparison.Ordinal);
        Assert.DoesNotContain(UsageText.NothingSentYet, lines, StringComparison.Ordinal);

        // The previous model's count doesn't show either, and a part that changed since scales, with its mark and no "last".
        var changed = string.Join('\n', UsageText.ContextLines(UsageText.CountedAhead(Facts(4_000) with { LastCounted = 9_000, PreviousModel = true }, 1_500, 1_000, exact: true)));
        Assert.Contains("Context: ~3,000 of", changed, StringComparison.Ordinal);
        Assert.DoesNotContain("last", changed, StringComparison.Ordinal);

        Assert.Contains("Context: ~1,500 of", string.Join('\n', UsageText.ContextLines(UsageText.CountedAhead(Facts(0), 1_500, 1_000, exact: false))), StringComparison.Ordinal);
        Assert.Contains(UsageText.NothingSentYet, string.Join('\n', UsageText.ContextLines(Facts(0))), StringComparison.Ordinal);
    }
}

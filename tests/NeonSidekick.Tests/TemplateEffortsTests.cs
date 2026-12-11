using System.Net;
using Microsoft.Extensions.AI;
using NeonSidekick.Llm;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// A chat template's reasoning efforts (2026-12-10, the user's Qwen4 35B A3B on llama.cpp b13146 answered <c>reasoning_effort "medium"</c> with a
/// 400: "supported levels: low, high, xhigh").
/// </summary>
public class TemplateEffortsTests
{
    /// <summary>The <c>chat_template_caps</c> of b13146's <c>/props</c> for Qwen4 35B A3B, trimmed to the efforts.</summary>
    private const string Qwen4Props =
        """{"chat_template_caps":{"supports_tools":true,"reasoning_effort_levels":["low","high","xhigh"],"reasoning_effort_rejected":["minimal","medium","max"]},"model_path":"x.gguf"}""";

    [Fact]
    public void Parse_ReadsTheLevels_AndNothingFromOtherBodies()
    {
        var efforts = TemplateEfforts.Parse(Qwen4Props)!;
        Assert.Equal(["low", "high", "xhigh"], efforts.Levels);
        Assert.Equal(["minimal", "medium", "max"], efforts.Rejected);

        Assert.Empty(TemplateEfforts.Parse("""{"chat_template_caps":{"reasoning_effort_levels":[]}}""")!.Rejected);
        Assert.Null(TemplateEfforts.Parse("""{"chat_template_caps":{"supports_tools":true}}"""));   // an older llama.cpp
        Assert.Null(TemplateEfforts.Parse("""{"default_generation_settings":{}}"""));
        Assert.Null(TemplateEfforts.Parse("not json"));
        Assert.Null(TemplateEfforts.Parse("[1]"));
        Assert.Null(TemplateEfforts.Parse(null));
    }

    /// <summary>A rejected effort goes up to the nearest level the template takes, else down; one it takes, and thinking off, as asked.</summary>
    [Fact]
    public void Snap_RoundsUp_ElseDown_AndLeavesTakenLevelsAlone()
    {
        var qwen4 = TemplateEfforts.Parse(Qwen4Props)!;
        Assert.Equal(ReasoningEffort.High, qwen4.Snap(ReasoningEffort.Medium));
        Assert.Equal(ReasoningEffort.Low, qwen4.Snap(ReasoningEffort.Low));
        Assert.Equal(ReasoningEffort.ExtraHigh, qwen4.Snap(ReasoningEffort.ExtraHigh));
        Assert.Equal(ReasoningEffort.None, qwen4.Snap(ReasoningEffort.None));

        var lowOnly = new TemplateEfforts(["low", "medium"], ["high", "xhigh"]);
        Assert.Equal(ReasoningEffort.Medium, lowOnly.Snap(ReasoningEffort.ExtraHigh));   // nothing above: the highest below

        var unsayable = new TemplateEfforts(["minimal", "max"], ["low", "medium", "high", "xhigh"]);
        Assert.Equal(ReasoningEffort.Medium, unsayable.Snap(ReasoningEffort.Medium));   // nothing the request can say: as asked
        Assert.Equal("xhigh", TemplateEfforts.Word(ReasoningEffort.ExtraHigh));
        Assert.Null(TemplateEfforts.Word(ReasoningEffort.None));

        Assert.Equal("The chat template takes no reasoning effort medium (it takes low, high, xhigh), so high goes out.",
            TurnText.EffortSnapped("medium", qwen4.Levels, "high"));
    }

    private static LlmEndpoint Endpoint() => new(new Uri("http://127.0.0.1:1234"), "my-model", "k", "test");

    private static StubHttpMessageHandler Server(string props) => new StubHttpMessageHandler()
        .Map("http://127.0.0.1:1234/props", HttpStatusCode.OK, props)
        .Map("http://127.0.0.1:1234/v1/chat/completions", HttpStatusCode.OK, StubHttpMessageHandler.CompletionJson("pong", "my-model"));

    private static Task<ChatResponse> Ask(OpenAICompatibleChatClient client, ReasoningEffort effort) =>
        client.GetResponseAsync([new ChatMessage(ChatRole.User, "ping")], new ChatOptions { Reasoning = new ReasoningOptions { Effort = effort } });

    /// <summary>On llama.cpp the request carries the level the template takes, <c>/props</c> asked once for the client's life.</summary>
    [Fact]
    public async Task OnLlamaCpp_ARejectedEffort_GoesOutAsTheNearestTaken_PropsAskedOnce()
    {
        var stub = Server(Qwen4Props);
        using var http = new HttpClient(stub);
        using var client = new OpenAICompatibleChatClient(Endpoint(), TimeSpan.FromSeconds(5), http) { LlamaCpp = true };

        await Ask(client, ReasoningEffort.Medium);
        await Ask(client, ReasoningEffort.Low);

        var chats = stub.Requests.Where(r => r.Uri.AbsolutePath == "/v1/chat/completions").ToList();
        Assert.Contains("\"reasoning_effort\":\"high\"", chats[0].Body, StringComparison.Ordinal);
        Assert.Contains("\"reasoning_effort\":\"low\"", chats[1].Body, StringComparison.Ordinal);
        Assert.Single(stub.Requests, r => r.Uri.AbsolutePath == "/props");
    }

    /// <summary>Another server is never asked <c>/props</c> and gets the effort as asked; thinking off asks nothing either.</summary>
    [Fact]
    public async Task OffLlamaCpp_OrThinkingOff_TheEffortGoesAsAsked_AndPropsIsNeverAsked()
    {
        var stub = Server(Qwen4Props);
        using var http = new HttpClient(stub);
        using var other = new OpenAICompatibleChatClient(Endpoint(), TimeSpan.FromSeconds(5), http);
        await Ask(other, ReasoningEffort.Medium);
        Assert.Contains("\"reasoning_effort\":\"medium\"", Assert.Single(stub.Requests).Body, StringComparison.Ordinal);

        using var off = new OpenAICompatibleChatClient(Endpoint(), TimeSpan.FromSeconds(5), http) { LlamaCpp = true };
        await Ask(off, ReasoningEffort.None);
        Assert.DoesNotContain(stub.Requests, r => r.Uri.AbsolutePath == "/props");
    }

    /// <summary>A <c>/props</c> without the template's efforts (an older llama.cpp): the effort as asked, and the answer kept (2026-12-11, review #6).</summary>
    [Fact]
    public async Task APropsWithoutEfforts_SendsTheEffortAsAsked()
    {
        var stub = Server("""{"default_generation_settings":{"n_ctx":4096}}""");
        using var http = new HttpClient(stub);
        using var client = new OpenAICompatibleChatClient(Endpoint(), TimeSpan.FromSeconds(5), http) { LlamaCpp = true };

        await Ask(client, ReasoningEffort.Medium);
        await Ask(client, ReasoningEffort.Medium);

        Assert.All(stub.Requests.Where(r => r.Uri.AbsolutePath == "/v1/chat/completions"), r => Assert.Contains("\"reasoning_effort\":\"medium\"", r.Body, StringComparison.Ordinal));
        Assert.Single(stub.Requests, r => r.Uri.AbsolutePath == "/props");
    }

    /// <summary>A <c>/props</c> that failed for now (a 503) isn't kept (2026-12-11, review #6): the next turn asks again and snaps.</summary>
    [Fact]
    public async Task AFailedPropsRead_IsAskedAgain_TheNextTurn()
    {
        int reads = 0;
        var stub = new StubHttpMessageHandler()
            .Map("http://127.0.0.1:1234/props", (_, _) => Task.FromResult(++reads == 1
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Qwen4Props) }))
            .Map("http://127.0.0.1:1234/v1/chat/completions", HttpStatusCode.OK, StubHttpMessageHandler.CompletionJson("pong", "my-model"));
        using var http = new HttpClient(stub);
        using var client = new OpenAICompatibleChatClient(Endpoint(), TimeSpan.FromSeconds(5), http) { LlamaCpp = true };

        await Ask(client, ReasoningEffort.Medium);
        await Ask(client, ReasoningEffort.Medium);
        await Ask(client, ReasoningEffort.Medium);

        var chats = stub.Requests.Where(r => r.Uri.AbsolutePath == "/v1/chat/completions").ToList();
        Assert.Contains("\"reasoning_effort\":\"medium\"", chats[0].Body, StringComparison.Ordinal);
        Assert.Contains("\"reasoning_effort\":\"high\"", chats[1].Body, StringComparison.Ordinal);
        Assert.Equal(2, reads);   // the good answer kept
    }
}

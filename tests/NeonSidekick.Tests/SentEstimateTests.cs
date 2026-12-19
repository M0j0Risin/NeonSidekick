using Microsoft.Extensions.AI;
using NeonSidekick.Llm;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// What the Assistant says it sent (2026-11-02, the review: the <c>/usage</c> Context tab mid-reply and the mid-turn guard): the history's
/// estimate published before each request, the new message in it and none of the last turn's before the first; an earlier turn's thinking
/// counted only where the wire sends it back (<c>Common › Preserve thinking</c> on the OpenAI-compatible wire, never on the Anthropic or OpenAI API).
/// </summary>
public class SentEstimateTests
{
    private static Assistant NewAssistant(FakeChatClient client, bool publish = true) =>
        new(client, new ConversationHistory("sys"), new LlmTimeouts(TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5)), [], new ManualTimeProvider())
        {
            PublishSentEstimate = publish,
        };

    /// <summary>An assistant that isn't the chat session's (a bot's, an advisor's) publishes nothing (2026-11-02, review P1-11).</summary>
    [Fact]
    public async Task ABotsAssistant_LeavesLastSentEstimateNull()
    {
        var client = new FakeChatClient();
        var assistant = NewAssistant(client, publish: false);
        client.EnqueueText("Hi.");
        await foreach (var _ in assistant.RunTurnAsync("first", []))
        {
        }

        Assert.Null(assistant.LastSentEstimate);
    }

    [Fact]
    public async Task LastSentEstimate_IsPublishedBeforeEachRequest_WithTheNewMessage_AndNoneOfTheLastTurnsBeforeIt()
    {
        var client = new FakeChatClient();
        var assistant = NewAssistant(client);
        client.EnqueueText("Hi.").EnqueueText("Again.");
        await foreach (var _ in assistant.RunTurnAsync("first", []))
        {
        }

        Assert.NotNull(assistant.LastSentEstimate);
        string message = new('m', 400);
        ConversationCompactor.TokenEstimate? seen = null;
        ConversationCompactor.TokenEstimate? atStart = assistant.LastSentEstimate;
        client.BeforeUpdate = (i, _) =>
        {
            seen ??= assistant.LastSentEstimate;
            return Task.CompletedTask;
        };
        var turn = assistant.RunTurnAsync(message, []).GetAsyncEnumerator();
        try
        {
            Assert.True(await turn.MoveNextAsync());   // the first event: the request is out
            Assert.NotNull(seen);
            Assert.True(seen.Value.TextChars >= "first".Length + "Hi.".Length + message.Length);
            Assert.NotEqual(atStart, seen);
            while (await turn.MoveNextAsync())
            {
            }
        }
        finally
        {
            await turn.DisposeAsync();
        }
    }

    /// <summary>
    /// The counted pair (2026-11-29, the review of 48472034's #1): published with the usage it reports, the estimate it was sent at, and
    /// a later request still in flight doesn't replace it until its own count comes in.
    /// </summary>
    [Fact]
    public async Task LastCounted_IsPublishedWithItsUsage_AndAnInFlightRequestDoesNotReplaceIt()
    {
        var client = new FakeChatClient();
        var assistant = NewAssistant(client);
        client.Enqueue(FakeChatClient.Text("Hi."), FakeChatClient.Usage(120, 7));
        await foreach (var _ in assistant.RunTurnAsync("first", []))
        {
        }

        var counted = assistant.LastCounted;
        Assert.NotNull(counted);
        Assert.Equal(120, counted.Usage.Input);
        Assert.Equal(assistant.LastSentFrame, counted.Frame);
        Assert.Equal(assistant.LastSentEstimate, counted.History);

        Assistant.CountedRequest? midRequest = null;
        client.BeforeUpdate = (i, _) =>
        {
            midRequest ??= assistant.LastCounted;
            return Task.CompletedTask;
        };
        client.Enqueue(FakeChatClient.Text("Again."), FakeChatClient.Usage(300, 9));
        await foreach (var _ in assistant.RunTurnAsync(new string('m', 400), []))
        {
        }

        Assert.Same(counted, midRequest);   // the new turn's request is out, its count not in: the last pair holds
        Assert.Equal(300, assistant.LastCounted!.Usage.Input);
        Assert.True(assistant.LastCounted.History.TextChars > counted.History.TextChars);
    }

    [Theory]
    [InlineData("http://localhost:8080/v1", null, Assistant.ThinkingWire.Setting)]
    [InlineData("https://api.anthropic.com/v1", null, Assistant.ThinkingWire.InFlightOnly)]
    [InlineData("https://api.openai.com/v1", null, Assistant.ThinkingWire.InFlightOnly)]
    [InlineData("https://openrouter.ai/api/v1", "google/gemini-3.8-flash", Assistant.ThinkingWire.InFlightOnly)]
    [InlineData("https://openrouter.ai/api/v1", "deepseek/deepseek-v4.1-flash", Assistant.ThinkingWire.EveryTurn)]
    [InlineData("https://generativelanguage.googleapis.com/v1", "gemini-3.8-flash", Assistant.ThinkingWire.EveryTurn)]
    public void TheThinkingWire_IsTheServersAndModels(string url, string? model, Assistant.ThinkingWire expected)
    {
        Assert.Equal(expected, Assistant.ThinkingWireFor(new Uri(url), model));
        Assert.Equal(expected != Assistant.ThinkingWire.Setting, Assistant.SignedWire(new Uri(url)));
        Assert.Equal(expected == Assistant.ThinkingWire.EveryTurn || (expected == Assistant.ThinkingWire.Setting), Assistant.EarlierThinkingSentFor(new Uri(url), model, preserve: true));
        var assistant = NewAssistant(new FakeChatClient());
        assistant.PreserveThinking = false;
        assistant.SetWire(new Uri(url), model);
        Assert.Equal(expected == Assistant.ThinkingWire.EveryTurn, assistant.EarlierThinkingSent);   // an every-turn wire whatever the setting says
    }

    [Fact]
    public void SentEstimate_AnEarlierTurnsThinking_OnlyWhereTheWireSendsItBack()
    {
        var assistant = NewAssistant(new FakeChatClient());
        string thought = new('t', 4_000);
        List<ChatMessage> messages =
        [
            new(ChatRole.User, "q1"),
            new(ChatRole.Assistant, [new TextReasoningContent(thought), new TextContent("a1")]),
            new(ChatRole.User, "q2"),
        ];
        long without = assistant.SentEstimate(messages);

        assistant.PreserveThinking = true;
        Assert.True(assistant.EarlierThinkingSent);
        Assert.Equal(without + thought.Length / ConversationCompactor.CharsPerToken, assistant.SentEstimate(messages));

        assistant.ThinkingInFlightOnly = true;   // the Claude API's signed blocks go back in the turn in flight alone
        Assert.False(assistant.EarlierThinkingSent);
        Assert.Equal(without, assistant.SentEstimate(messages));
    }
}

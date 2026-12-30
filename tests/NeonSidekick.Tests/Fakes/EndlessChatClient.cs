using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;

namespace NeonSidekick.Tests.Fakes;

/// <summary>A client that answers every request the same way (2026-12-28, for <c>/bench missing</c>, whose batches ask dozens): each request and its options kept.</summary>
public sealed class EndlessChatClient : IChatClient, NeonSidekick.Llm.IReasoningClient
{
    /// <summary>The levels told (2026-12-30); null, as the app's own client's are, until something says. A factory that hands the same client out again clears them.</summary>
    public NeonSidekick.Llm.ReasoningChoices? ReasoningChoices { get; set; }

    public Task<NeonSidekick.Llm.ReasoningChoices?> LearnReasoningAsync(CancellationToken cancellationToken) => Task.FromResult(ReasoningChoices);

    public void TellReasoning(NeonSidekick.Llm.ReasoningChoices choices) => ReasoningChoices = choices;

    public List<(string Text, ReasoningEffort? Effort, float? Temperature)> Requests { get; } = [];

    /// <summary>The reply to the request at an index (from 0) and its options; throwing fails it.</summary>
    public Func<int, ChatOptions?, IReadOnlyList<ChatResponseUpdate>> Answer { get; set; } = (_, _) => [FakeChatClient.Text("drawer"), FakeChatClient.Usage(90, 2)];

    /// <summary>Awaited before each reply.</summary>
    public Func<int, CancellationToken, Task>? Before { get; set; }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        int at = Requests.Count;
        Requests.Add((string.Join("\n", messages.Select(m => m.Text)), options?.Reasoning?.Effort, options?.Temperature));
        if (Before is { } before)
        {
            await before(at, cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        foreach (var update in Answer(at, options))
        {
            yield return update;
        }
    }

    public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        await GetStreamingResponseAsync(messages, options, cancellationToken).ToChatResponseAsync(cancellationToken);

    public object? GetService(Type serviceType, object? serviceKey = null) => serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;

    public void Dispose()
    {
    }
}

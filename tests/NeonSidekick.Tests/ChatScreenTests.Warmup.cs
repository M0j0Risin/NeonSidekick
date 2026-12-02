using NeonSidekick.App;
using NeonSidekick.Llm;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// The embedded model's first-prompt warm-up on the screen (2026-12-02, the user's yes, plan shiny-frolicking-globe): after the embedded connect
/// one request carries the next turn's system prompt and tools with a one-character line and a one-token cap; the first message sends the same
/// prefix, after the warm-up when one runs; nothing with the setting off or on another server. The fixture turns it off; these turn it on.
/// </summary>
public partial class ChatScreenTests
{
    /// <summary>The fixture on the embedded E2B with the warm-up on.</summary>
    private FakeEmbeddedLlm OnTheEmbeddedE2bWarming()
    {
        var embedded = OnTheEmbeddedE2b();
        _settings.Update(d => d.EmbeddedWarmup = true);
        return embedded;
    }

    [Fact]
    public async Task Warmup_AfterTheEmbeddedConnect_ReadsTheNextTurnsPrefix_AndTheTurnSendsTheSame()
    {
        OnTheEmbeddedE2bWarming();
        _chat.Enqueue(FakeChatClient.Text("x"), FakeChatClient.Usage(44_000, 1));   // the warm-up's answer
        _chat.EnqueueText("Hi.");
        StepsWhenIdle(Line("hello"), Line("/exit"));

        string output = await RunAsync();

        Assert.Equal(2, _chat.Requests.Count);
        var warm = _chat.Requests[0];
        Assert.Equal([Microsoft.Extensions.AI.ChatRole.System, Microsoft.Extensions.AI.ChatRole.User], warm.Select(m => m.Role));
        Assert.Equal(Assistant.WarmUserText, warm[1].Text);
        Assert.Equal(1, _chat.Options[0]!.MaxOutputTokens);
        Assert.Equal(warm[0].Text, _chat.Requests[1][0].Text);   // the same system prompt
        Assert.Equal(_chat.Options[1]!.Tools?.Select(t => t.Name), _chat.Options[0]!.Tools?.Select(t => t.Name));   // the same tools, in order
        Assert.DoesNotContain(_chat.Requests[1], m => m.Text == Assistant.WarmUserText);   // nothing of it in the history
        Assert.Contains("● Hi.", output);
        Assert.DoesNotContain("● x", output);   // its token never shown
    }

    /// <summary>A message sent while the warm-up reads waits for it, then goes: the warm-up's read isn't thrown away.</summary>
    [Fact]
    public async Task Warmup_AMessageDuringIt_WaitsForIt_ThenGoes()
    {
        OnTheEmbeddedE2bWarming();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var order = new List<string>();
        _chat.BeforeUpdateOf = async (request, _, ct) =>
        {
            if (request == 0)
            {
                await release.Task.WaitAsync(ct);
                lock (order)
                {
                    order.Add("warm");
                }
            }
            else
            {
                lock (order)
                {
                    order.Add("turn");
                }
            }
        };
        _chat.Enqueue(FakeChatClient.Text("x"));
        _chat.EnqueueText("Hi.");
        StepsWhenIdle(
            input =>
            {
                PushLine(input, "hello");
                _ = Task.Run(async () =>
                {
                    await Task.Delay(300);
                    release.TrySetResult();
                });
            },
            Line("/exit"));

        string output = await RunAsync();

        Assert.Equal(2, _chat.Requests.Count);
        Assert.Equal("warm", order[0]);
        Assert.Contains("turn", order);
        Assert.Contains("● Hi.", output);
    }

    [Fact]
    public async Task Warmup_Off_SendsNothingAhead()
    {
        OnTheEmbeddedE2b();   // the fixture's off
        _chat.EnqueueText("Hi.");
        StepsWhenIdle(Line("hello"), Line("/exit"));

        await RunAsync();

        Assert.Equal("hello", Assert.Single(_chat.Requests)[^1].Text);
    }

    [Fact]
    public async Task Warmup_OnAnotherServer_SendsNothingAhead()
    {
        _settings.Update(d => d.EmbeddedWarmup = true);   // the fixture's own server: not embedded, so nothing is warmed (a hosted API would bill)
        _chat.EnqueueText("Hi.");
        StepsWhenIdle(Line("hello"), Line("/exit"));

        await RunAsync();

        Assert.Equal("hello", Assert.Single(_chat.Requests)[^1].Text);
    }

    [Fact]
    public void Warmup_Words_ArePinned()
    {
        Assert.Equal("44,112 tokens read in 14.8 s", ChatScreen.WarmupLogLine(44_112, TimeSpan.FromMilliseconds(14_800)));
        Assert.Equal("prompt read in 0.4 s", ChatScreen.WarmupLogLine(null, TimeSpan.FromMilliseconds(400)));
        Assert.Equal(".", Assistant.WarmUserText);
        Assert.Equal("warming up the model…", BackgroundJobText.WaitingForWarmup);
        Assert.StartsWith(BackgroundJobText.WarmupGlyph, BackgroundJobText.WarmupCancelled, StringComparison.Ordinal);
    }
}

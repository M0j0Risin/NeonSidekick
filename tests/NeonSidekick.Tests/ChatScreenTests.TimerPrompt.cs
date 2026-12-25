using NeonSidekick.App;
using NeonSidekick.Diagnostics;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.Timers;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// Timers that send a prompt when they end (2026-11-29, the user's ask: <c>/timer 20m pasta -- tell me how to drain it</c>): checked
/// when set, sent at the idle line or after the reply, by <i>Timers › Command priority</i> and <i>Timers › Loop priority</i>; never under
/// another profile or after the private conversation it was set in.
/// </summary>
public partial class ChatScreenTests
{
    private const string PastaPrompt = "tell me how to drain it";

    private Action<ScriptedInput> AdvanceBy(TimeSpan by) => _ => _time.Advance(by);

    [Theory]
    [InlineData("20m pasta -- x  y", TimerActionKind.Start, 1200, "pasta", "x  y")]
    [InlineData("20m -- x", TimerActionKind.Start, 1200, "", "x")]
    [InlineData("1h 30m tea -- /compact", TimerActionKind.Start, 5400, "tea", "/compact")]
    [InlineData("20m pasta --", TimerActionKind.Start, 1200, "pasta", "")]
    [InlineData("stopwatch -- x", TimerActionKind.Stopwatch, 0, "stopwatch", "x")]
    [InlineData("20m a-b --x", TimerActionKind.Start, 1200, "a-b --x", null)]   // neither is a whole -- token
    [InlineData("20m a--b", TimerActionKind.Start, 1200, "a--b", null)]
    [InlineData("stop pasta -- x", TimerActionKind.Stop, 0, "pasta -- x", null)]   // the stop forms ignore it
    [InlineData("-- x", TimerActionKind.Invalid, 0, "", null)]
    [InlineData("20m pasta", TimerActionKind.Start, 1200, "pasta", null)]
    public void ParseTimerArgs_TakesThePromptAfterTheFirstSeparator(string args, TimerActionKind kind, int seconds, string name, string? prompt)
    {
        var action = ChatScreen.ParseTimerArgs(args);

        Assert.Equal(kind, action.Kind);
        Assert.Equal(TimeSpan.FromSeconds(seconds), action.Duration);
        Assert.Equal(name, action.Name);
        Assert.Equal(prompt, action.Prompt);
    }

    [Fact]
    public async Task TimerPrompt_AtTheIdleLine_SendsThePromptAsAUserTurn()
    {
        _settings.Update(d => d.TtsOutput = false);
        _chat.EnqueueText("Tip the pot.");
        StepsWhenIdle(
            Line("/timer 10m pasta -- " + PastaPrompt),
            AdvanceBy(TimeSpan.FromMinutes(10)),
            Line("/timer"),
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains("(⏰ started the pasta timer: 10 minutes, done at 14:15; then sends \"" + PastaPrompt + "\")", output);
        Assert.Contains("pasta timer done — sending: " + PastaPrompt, output);
        Assert.Equal(PastaPrompt, LastUserText(Assert.Single(_chat.Requests)));
        Assert.Contains(ChatScreen.NoTimersNotice, output);   // removed as it ended: no repeats
    }

    [Fact]
    public async Task TimerPrompt_TheListShowsThePrompt()
    {
        StepsWhenIdle(Line("/timer 10m pasta -- " + PastaPrompt), Line("/timer"), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains("⏰ pasta: 10 minutes left of 10 minutes (done at 14:15) → " + PastaPrompt, output);
    }

    [Fact]
    public async Task TimerPrompt_ASlashPrompt_RunsTheCommand()
    {
        StepsWhenIdle(
            Line("/timer 1s -- /loop end"),
            AdvanceBy(TimeSpan.FromSeconds(1)),
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(LoopText.NoLoopNotice, output);
        Assert.Empty(_chat.Requests);
    }

    // 2026-12-23 (the user's call, the completion review's #1): a ring never sets the next timer nor starts a loop; /loop end and kill still run.
    [Fact]
    public async Task TimerPrompt_AnotherTimerOrALoop_IsRefusedWhenSet()
    {
        StepsWhenIdle(
            Line("/timer 10m -- /timer 5m tea"),
            Line("/timer 10m -- /loop 3 /read notes.txt"),
            Line("/timer 10m -- /loop"),
            Line("/timer"),
            Line("/exit"));

        string output = await RunAsync();

        Assert.Equal(3, output.Split(TimerText.PromptNoTimerOrLoop).Length - 1);
        Assert.Contains(ChatScreen.NoTimersNotice, output);
    }

    [Fact]
    public async Task TimerPrompt_AnUnknownCommand_AnEmptyPrompt_AndAStopwatch_AreRefusedWhenSet()
    {
        StepsWhenIdle(
            Line("/timer 10m -- /bogus"),
            Line("/timer 10m pasta --"),
            Line("/timer stopwatch -- x"),
            Line("/timer"),
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(TimerText.PromptUnknownCommand(ChatScreen.UnknownCommandError("/bogus")), output);
        Assert.Contains(TimerText.PromptEmpty, output);
        Assert.Contains(TimerText.StopwatchNoPrompt, output);
        Assert.Contains(ChatScreen.NoTimersNotice, output);
    }

    [Fact]
    public async Task TimerPrompt_QueueHonor_UnderManualQueueing_IsQueued()
    {
        _settings.Update(d => { d.TtsOutput = false; d.QueueMode = "manual"; d.TimerCommandPriority = TimerCommandPriority.QueueHonor; });
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        StepsWhenIdle(
            Line("/timer 10m pasta -- " + PastaPrompt),
            AdvanceBy(TimeSpan.FromMinutes(10)),
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(ChatScreen.QueuedRulePart(1), output);
        Assert.Empty(_chat.Requests);
    }

    [Fact]
    public async Task TimerPrompt_QueueBypass_UnderManualQueueing_IsSent()
    {
        _settings.Update(d => { d.TtsOutput = false; d.QueueMode = "manual"; });
        _chat.EnqueueText("Tip the pot.");
        StepsWhenIdle(
            Line("/timer 10m pasta -- " + PastaPrompt),
            AdvanceBy(TimeSpan.FromMinutes(10)),
            Line("/exit"));

        await RunAsync();

        Assert.Equal(TimerCommandPriority.QueueBypass, _settings.Current.TimerCommandPriority);
        Assert.Equal(PastaPrompt, LastUserText(Assert.Single(_chat.Requests)));
    }

    [Fact]
    public async Task TimerPrompt_EndingUnderAReply_IsSentAfterIt()
    {
        _settings.Update(d => d.TtsOutput = false);
        _chat.EnqueueText("One. ", "Two.").EnqueueText("Drained.");
        _chat.BeforeUpdate = (i, _) =>
        {
            if (i == 1 && _chat.Requests.Count == 1)
            {
                _time.Advance(TimeSpan.FromMinutes(10));
            }

            return Task.CompletedTask;
        };
        LinesWhenIdle("/timer 10m pasta -- " + PastaPrompt, "hi", "/exit");

        string output = await RunAsync();

        Assert.Contains("pasta timer done — sending: " + PastaPrompt, output);
        Assert.Equal(2, _chat.Requests.Count);
        Assert.Equal("hi", LastUserText(_chat.Requests[0]));
        Assert.Equal(PastaPrompt, LastUserText(_chat.Requests[1]));
    }

    [Fact]
    public async Task TimerPrompt_SetInAPrivateConversation_IsDroppedWithIt_AndTheTimerStillRings()
    {
        _settings.Update(d => d.TtsOutput = false);
        StepsWhenIdle(
            Line("/private"),
            Line("/timer 10m pasta -- " + PastaPrompt),
            Line("/private off"),
            Key(Keys.Down),
            Key(Keys.Enter),
            AdvanceBy(TimeSpan.FromMinutes(10)),
            Line("/exit"));

        try
        {
            string output = await RunAsync();

            Assert.Contains(TimerText.PromptsDroppedLine(1), output);
            Assert.Contains("pasta timer done (10 minutes)", output);
            Assert.DoesNotContain("sending:", output);
            Assert.Empty(_chat.Requests);
        }
        finally
        {
            PrivateMode.Active = false;
            PrivateMode.HideLog = false;
            PrivateMode.HidAtExit = false;
        }
    }

    /// <summary>
    /// A prompt set in a private conversation survives <c>/clear</c> there (2026-11-30, the user's call: private stays on, and a timer set in a normal
    /// conversation survives <c>/clear</c> too): it is sent into the fresh private conversation, and nothing is saved.
    /// </summary>
    [Fact]
    public async Task TimerPrompt_SetInAPrivateConversation_SurvivesClear_AndIsSent()
    {
        _settings.Update(d => d.TtsOutput = false);
        _chat.EnqueueText("Drained.");
        StepsWhenIdle(
            Line("/private"),
            Line("/timer 10m pasta -- " + PastaPrompt),
            Line("/clear"),
            AdvanceBy(TimeSpan.FromMinutes(10)),
            Line("/exit"));

        try
        {
            string output = await RunAsync();

            Assert.Contains("sending:", output);
            Assert.Equal(PastaPrompt, LastUserText(Assert.Single(_chat.Requests)));
            Assert.DoesNotContain(TimerText.PromptsDroppedLine(1), output);
            using var store = OpenSessions();
            Assert.Equal(0, store.Count);
        }
        finally
        {
            PrivateMode.Active = false;
            PrivateMode.HideLog = false;
            PrivateMode.HidAtExit = false;
        }
    }

    [Fact]
    public async Task TimerPrompt_SetBeforePrivate_FiresIntoThePrivateConversation()
    {
        _settings.Update(d => d.TtsOutput = false);
        _chat.EnqueueText("Tip the pot.");
        StepsWhenIdle(
            Line("/timer 10m pasta -- " + PastaPrompt),
            Line("/private"),
            AdvanceBy(TimeSpan.FromMinutes(10)),
            Line("/exit"));

        try
        {
            await RunAsync();

            Assert.Equal(PastaPrompt, LastUserText(Assert.Single(_chat.Requests)));
        }
        finally
        {
            PrivateMode.Active = false;
            PrivateMode.HideLog = false;
            PrivateMode.HidAtExit = false;
        }
    }

    [Fact]
    public async Task TimerPrompt_EndingUnderAnotherProfile_IsNotSent()
    {
        WorkProfile();
        string start = _settings.ProfileName;
        StepsWhenIdle(
            Line("/timer 10m pasta -- " + PastaPrompt),
            Line("/profile work"),
            AdvanceBy(TimeSpan.FromMinutes(10)),
            Line("/exit"));

        string output = await RunAsync();

        Assert.Equal("work", _settings.ProfileName);
        // The ring line names no prompt that won't be sent (2026-12-03, the review's #62): the plain done line, then the skip.
        Assert.Contains("pasta timer done (10 minutes)", output);
        Assert.DoesNotContain("sending: " + PastaPrompt, output);
        Assert.Contains(TimerText.PromptSkipped("pasta", start), output);
        Assert.Empty(_chat.Requests);
    }

    /// <summary>A prompt that ends during a /loop's first pass: held to the loop's end (loop-wait), or the loop ends after the pass (loop-pause).</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TimerPrompt_DuringALoop_WaitsForIt_OrEndsItAfterThePass(bool pause)
    {
        _settings.Update(d => { d.TtsOutput = false; d.TimerLoopPriority = pause ? TimerLoopPriority.LoopPause : TimerLoopPriority.LoopWait; });
        _chat.EnqueueText("One.").EnqueueText("Two.").EnqueueText("Three.").EnqueueText("Drained.");
        _chat.BeforeUpdate = (i, _) =>
        {
            if (i == 0 && _chat.Requests.Count == 1)
            {
                _time.Advance(TimeSpan.FromMinutes(10));
            }

            return Task.CompletedTask;
        };
        StepsWhenIdle(Line("/timer 10m pasta -- " + PastaPrompt), Line("/loop 3 hi"), Line("/exit"));

        string output = await RunAsync();

        var asked = _chat.Requests.Select(LastUserText).ToList();
        Assert.Equal(pause ? ["hi", PastaPrompt] : ["hi", "hi", "hi", PastaPrompt], asked);
        Assert.Equal(pause, output.Contains(TimerText.LoopEndedForTimer("pasta"), StringComparison.Ordinal));
    }

    [Fact]
    public void TimerText_PromptStrings_ArePinned()
    {
        Assert.Equal("--", TimerText.PromptSeparator);
        Assert.Equal("➤", TimerText.PromptMark);
        Assert.Equal(" → ", TimerText.PromptArrow);
        Assert.Equal("1 timer's prompt dropped with the private conversation", TimerText.PromptsDroppedLine(1));
        Assert.Equal("2 timers' prompts dropped with the private conversation", TimerText.PromptsDroppedLine(2));
        Assert.Equal("(⏰ pasta's prompt not sent: it was set under profile \"A\")", TimerText.PromptSkipped("pasta", "A"));
        Assert.Equal(new string('a', 59) + "…", TimerText.ShortPrompt(new string('a', 80)));
        Assert.Equal("a b", TimerText.ShortPrompt("a \n b"));
        Assert.Equal("queue-bypass", TimerCommandPriority.Default);
        Assert.Equal("loop-wait", TimerLoopPriority.Default);
        Assert.Equal(["queue-bypass", "queue-honor"], TimerCommandPriority.Names);
        Assert.Equal(["loop-wait", "loop-pause"], TimerLoopPriority.Names);
    }
}

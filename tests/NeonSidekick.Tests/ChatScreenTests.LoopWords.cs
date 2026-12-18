using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Audits;
using NeonSidekick.Plans;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/loop end</c> and <c>/loop kill</c> (2026-12-18, the user's ask): the lower rule's double-click and Esc as commands, done the moment they are
/// sent, on every loop, from the PC and the page, never queued and never counted as the user speaking.
/// </summary>
public partial class ChatScreenTests
{
    [Theory]
    [InlineData("end", LoopWord.End)]
    [InlineData(" END ", LoopWord.End)]
    [InlineData("Kill", LoopWord.Kill)]
    [InlineData("end x", null)]
    [InlineData("kill it", null)]
    [InlineData("3 end", null)]
    [InlineData("", null)]
    public void LoopWordOf_TakesTheWordAlone(string args, LoopWord? word) => Assert.Equal(word, LoopText.WordOf(args));

    [Fact]
    public void LoopWords_LeaveTheLoopsOwnGrammar_AndAreQuick()
    {
        Assert.False(ChatScreen.TryParseLoopArgs("end x", out _, out _, out _));   // the usage error, as before
        Assert.True(ChatScreen.TryParseLoopArgs("3 end", out int? count, out _, out string message));
        Assert.Equal((3, "end"), (count, message));
        Assert.Equal(MidTurnClass.Quick, ChatScreen.MidTurnPolicy(SlashCommand.Loop, "end"));
        Assert.Equal(MidTurnClass.Quick, ChatScreen.MidTurnPolicy(SlashCommand.Loop, "kill"));
        Assert.Equal(MidTurnClass.Deferred, ChatScreen.MidTurnPolicy(SlashCommand.Loop, "3 hi"));
        Assert.Equal("(loop ends after this pass; /loop end again keeps it going)", LoopText.EndAskedNotice);
        Assert.Equal("(loop goes on)", LoopText.EndTakenBackNotice);
        Assert.Equal("(no loop is running)", LoopText.NoLoopNotice);
    }

    [Fact]
    public async Task LoopWords_WithNoLoop_SayThat_AndSendNothing()
    {
        _settings.Update(d => d.TtsOutput = false);
        LinesWhenIdle("/loop end", "/loop kill", "/exit");

        string output = await RunAsync();

        Assert.Equal(2, CountOf(output, "  · " + LoopText.NoLoopNotice + "\n"));
        Assert.Empty(_chat.Requests);
    }

    /// <summary>During pass 2 of 3: end (ends after it), end twice (goes on), and the click taking a typed end back; whatever the queue mode.</summary>
    [Theory]
    [InlineData("automatic", 1, false)]
    [InlineData("manual", 1, false)]
    [InlineData("disabled", 1, false)]
    [InlineData("automatic", 2, false)]
    [InlineData("automatic", 1, true)]
    public async Task LoopEnd_UnderAReply_EndsAfterThePass_AgainKeepsItGoing(string queueMode, int ends, bool thenClick)
    {
        _settings.Update(d => { d.TtsOutput = false; d.QueueMode = queueMode; });
        _console.Profile.Width = 80;
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null, () => 100);   // the lower rule at 101
        bool stops = ends == 1 && !thenClick;
        _chat.EnqueueText("One.");
        _chat.EnqueueText("Two. ", "more");
        _chat.EnqueueText("Three.");
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (_chat.Requests.Count != 2 || i != 1)
            {
                return;
            }

            for (int n = 1; n <= ends; n++)
            {
                string said = n % 2 == 1 ? LoopText.EndAskedNotice : LoopText.EndTakenBackNotice;
                PushLine(Scripted(), "/loop end");
                await UntilAsync(() => Output.Contains(said, StringComparison.Ordinal), ct);
            }

            if (thenClick)
            {
                _time.Advance(ScreenPane.Tick);
                int at = Output.Length;
                Scripted().PushClick(78, 101);
                Scripted().PushClick(78, 101);
                await UntilAsync(() =>
                {
                    _time.Advance(ScreenPane.Tick);
                    return Output.IndexOf(ScreenPane.RuleWithTitle(LoopText.RuleTitle(2, 3), 80), at, StringComparison.Ordinal) >= 0;
                }, ct);
            }
        };
        PushLine(Scripted(), "/loop 3 hi");
        PushLine(Scripted(), "/exit");

        string output = await RunAsync();

        Assert.Equal(stops ? 2 : 3, _chat.Requests.Count);
        Assert.Equal(stops, output.Contains(LoopText.EndedNotice(2), StringComparison.Ordinal));
        Assert.Equal(!stops, output.Contains(ChatScreen.LoopDoneNotice(3), StringComparison.Ordinal));
        Assert.Contains("Two.", output);   // the rest after the notice it was cut by
        Assert.Contains("more", output);
        Assert.DoesNotContain(ChatScreen.MidTurnDeferredNotice("/loop"), output);
        Assert.DoesNotContain(_chat.Requests, r => LastUserText(r) != "hi");
    }

    /// <summary>In the wait between passes: end ends the loop there with its own notice alone, kill as Esc would.</summary>
    [Theory]
    [InlineData("/loop end")]
    [InlineData("/loop kill")]
    public async Task LoopWords_InAWait_StopTheLoopThere(string word)
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        _chat.EnqueueText("One.");
        _chat.EnqueueText("never");
        PushLine(Scripted(), "/loop infinite 1m hi");
        PushLine(Scripted(), "/exit");
        using var done = new CancellationTokenSource();
        var type = Task.Run(async () =>
        {
            await WaitUntilAsync(() => done.IsCancellationRequested || Output.Contains(ChatScreen.LoopWaitNotice(TimeSpan.FromMinutes(1)), StringComparison.Ordinal));
            PushLine(Scripted(), word);
        });

        string output = await RunAsync();
        await done.CancelAsync();
        await type;

        Assert.Single(_chat.Requests);
        Assert.Contains("  · " + (word == "/loop end" ? LoopText.EndedNotice(1) : ChatScreen.LoopStoppedNotice(1)) + "\n", output);
        Assert.DoesNotContain(LoopText.EndAskedNotice, output);
        Assert.DoesNotContain(ChatScreen.LoopTurnNotice(2, null), output);
    }

    /// <summary>Kill under a reply, before its first word and after it: the reply is canceled and the loop stopped, whatever the queue mode.</summary>
    [Theory]
    [InlineData(0, "automatic")]
    [InlineData(1, "automatic")]
    [InlineData(1, "manual")]
    [InlineData(1, "disabled")]
    public async Task LoopKill_UnderAReply_StopsAtOnce(int update, string queueMode)
    {
        _settings.Update(d => { d.TtsOutput = false; d.QueueMode = queueMode; });
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        _chat.EnqueueText("One ", "never seen");
        _chat.EnqueueText("never");
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (_chat.Requests.Count == 1 && i == update)
            {
                PushLine(Scripted(), "/loop kill");
                await Task.Delay(Timeout.Infinite, ct);   // the kill alone ends it
            }
        };
        StepsWhenIdle(Line("/loop 3 hi"), input => input.Push(Keys.CtrlC, Keys.CtrlC));

        string output = await RunAsync();

        Assert.Single(_chat.Requests);
        Assert.DoesNotContain("never seen", output);
        Assert.Contains("  · " + ChatScreen.LoopStoppedNotice(1) + "\n", output);
        Assert.DoesNotContain(LoopText.NoLoopNotice, output);
    }

    /// <summary>An audit: end counts as no message, so the same again lets it go on; once, it stops after its pass; kill stops it now.</summary>
    [Theory]
    [InlineData("end", 1)]
    [InlineData("end", 2)]
    [InlineData("kill", 1)]
    public async Task LoopWords_OnACodeAudit(string word, int times)
    {
        _settings.Update(d => d.CodeAuditCleanPasses = 1);
        AuditFixture(Line("/code audit src security"), Line("/exit"));
        _chat.BeforeUpdateOf = async (request, update, ct) =>
        {
            if (request != 0 || update != 0)
            {
                return;
            }

            for (int n = 1; n <= times; n++)
            {
                PushLine(Scripted(), "/loop " + word);
                if (word == "kill")
                {
                    await Task.Delay(Timeout.Infinite, ct);
                }

                await UntilAsync(() => Output.Contains(n % 2 == 1 ? LoopText.EndAskedNotice : LoopText.EndTakenBackNotice, StringComparison.Ordinal), ct);
            }
        };
        _chat.Enqueue(ReadCall("r1"));        // 0
        _chat.Enqueue(FindingCall("a1"));     // 1
        _chat.EnqueueText("Pass 1 done.");    // 2
        _chat.EnqueueText("Pass 2 talks.");   // 3: only when it goes on
        _chat.EnqueueText("And again.");

        string output = await RunAsync();

        if (word == "kill")
        {
            Assert.Single(_chat.Requests);
            Assert.DoesNotContain("as asked", output);
        }
        else if (times == 1)
        {
            Assert.Equal(3, _chat.Requests.Count);
            Assert.Contains("Code audit stopped after 1 pass, as asked.", output);
        }
        else
        {
            Assert.True(_chat.Requests.Count > 3, output);
            Assert.DoesNotContain("as asked", output);
            Assert.DoesNotContain("for your message", output);
        }

        Assert.Equal(AuditStatus.Stopped, AuditReportNow.Header.Status);
    }

    [Theory]
    [InlineData("end")]
    [InlineData("kill")]
    public async Task LoopWords_OnARalphLoop(string word)
    {
        RalphPlan();
        RalphFixture(Line("/plan ralph add-guide"), Yes, Line("/exit"));
        _chat.BeforeUpdateOf = async (request, update, ct) =>
        {
            if (request == 0 && update == 0)
            {
                PushLine(Scripted(), "/loop " + word);
                if (word == "kill")
                {
                    await Task.Delay(Timeout.Infinite, ct);
                }

                await UntilAsync(() => Output.Contains(LoopText.EndAskedNotice, StringComparison.Ordinal), ct);
            }
        };
        RalphPass("1");

        string output = await RunAsync();

        Assert.Equal(word == "end" ? 2 : 1, _chat.Requests.Count);
        Assert.Equal(word == "end", output.Contains("Ralph loop paused after this pass, as asked", StringComparison.Ordinal));
        Assert.Contains(word == "end" ? "- [x] One" : "- [ ] One", RalphPlanText);
    }

    /// <summary>A gap review: end says what stops it and changes nothing; kill stops it as Esc does.</summary>
    [Fact]
    public async Task LoopWords_OnAGapReview_OnlyKillStopsIt()
    {
        _settings.Update(d => d.PlanGapCleanPasses = 1);
        PlanFixture([[Keys.Char('g'), Keys.Enter], [Keys.Char('c'), Keys.Enter]], "/plan Add a guide", "/exit");
        _chat.Enqueue(PresentPlanCall());         // 0
        _chat.EnqueueText("Closing the gaps.");   // 1
        _chat.EnqueueText("never");               // 2: pass 1
        _chat.BeforeUpdateOf = async (request, update, ct) =>
        {
            if (request == 2 && update == 0)
            {
                PushLine(Scripted(), "/loop end");
                await UntilAsync(() => Output.Contains(LoopText.GapEndNotice, StringComparison.Ordinal), ct);
                PushLine(Scripted(), "/loop kill");
                await Task.Delay(Timeout.Infinite, ct);
            }
        };

        string output = await RunAsync();

        Assert.Equal(3, _chat.Requests.Count);
        Assert.Contains(PlanText.GapStopNotice(PlanGapStop.Stopped, 1, 0), output);
        Assert.DoesNotContain(PlanText.GapsPausedNotice(1), output);
    }

    /// <summary>
    /// From the page under an audit's reply: the end is asked at once, its retried post (one id) never takes it back, and the line itself stops
    /// nothing: taken back by a second one, the audit goes on.
    /// </summary>
    [Fact]
    public async Task LoopEnd_FromThePage_ActsAtOnce_OnceAnId_AndCountsAsNoLine()
    {
        AuditFixture(Line("/code audit src security"), Line("/exit"));
        _settings.Update(d => d.WebUiCommands = true);
        _chat.BeforeUpdateOf = async (request, update, ct) =>
        {
            if (request == 0 && update == 0)
            {
                Assert.Equal(WebOutcome.Ok, Web.Send(new WebSendRequest { Id = "e1", Text = "/loop end" }, null).Outcome);
                Assert.Equal(WebOutcome.Ok, Web.Send(new WebSendRequest { Id = "e1", Text = "/loop end" }, null).Outcome);
                Assert.Equal(0, Web.WaitingCount);
                await UntilAsync(() => Output.Contains(LoopText.EndAskedNotice, StringComparison.Ordinal), ct);
                Assert.DoesNotContain(LoopText.EndTakenBackNotice, Output);
                Assert.Equal(WebOutcome.Ok, Web.Send(new WebSendRequest { Id = "e2", Text = "/loop end" }, null).Outcome);
                await UntilAsync(() => Output.Contains(LoopText.EndTakenBackNotice, StringComparison.Ordinal), ct);
            }
        };
        _chat.Enqueue(ReadCall("r1"));
        _chat.Enqueue(FindingCall("a1"));
        _chat.EnqueueText("Pass 1 done.");
        _chat.EnqueueText("Pass 2 talks.");
        _chat.EnqueueText("And again.");

        string output = await RunAsync();

        Assert.True(_chat.Requests.Count > 3, output);   // no line came and no end stands: pass 2
        Assert.DoesNotContain("for your message", output);
    }

    [Fact]
    public async Task LoopKill_FromThePage_StopsTheLoopNow()
    {
        _settings.Update(d => { d.TtsOutput = false; d.WebUiCommands = true; });
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        _chat.EnqueueText("One ", "never seen");
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (i == 1)
            {
                Assert.Equal(WebOutcome.Ok, Web.Send(new WebSendRequest { Text = "/loop kill" }, null).Outcome);
                await Task.Delay(Timeout.Infinite, ct);
            }
        };
        LinesWhenIdle("/loop infinite hi", "/exit");

        string output = await RunAsync();

        Assert.Single(_chat.Requests);
        Assert.Contains(ChatScreen.LoopStoppedNotice(1), output);
    }

    /// <summary>Ctrl+Alt+F (2026-12-18, the user's ask): the favorites pane as typed, no transcript row, the draft kept; again over itself closes it.</summary>
    [Fact]
    public async Task CtrlAltF_OpensTheFavorites_AgainClosesThem_TheDraftKept()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        var chord = new ConsoleKeyInfo('\x06', ConsoleKey.F, false, true, true);
        _chat.EnqueueText("one");
        StepsWhenIdle(
            input => { input.Push("keep".Select(Keys.Char).ToArray()); input.Push(chord); },
            Key(chord),
            Key(Keys.Enter),
            Line("/settings"),
            Key(chord),            // over another pane: switches
            Key(Keys.Escape),
            Line("/exit"));

        string output = await RunAsync();

        Assert.Equal(2, CountOf(output, "\n" + Favorites.FavoritesText.PaneTitle + " │ "));
        Assert.DoesNotContain("› /favorites", output);
        Assert.Equal("keep", UserText(Assert.Single(_chat.Requests)));
    }

    [Fact]
    public async Task MidTurn_CtrlAltF_OpensTheFavorites_OverTheReply()
    {
        MidTurnFixture(i =>
        {
            if (i == 1)
            {
                Scripted().Push(new ConsoleKeyInfo('\x06', ConsoleKey.F, false, true, true), Keys.Escape);
            }
        });

        string output = await RunAsync();

        Assert.Contains("\n" + Favorites.FavoritesText.PaneTitle + " │ ", output);
        Assert.Contains("One two three.", output);
        Assert.Single(_chat.Requests);
    }
}

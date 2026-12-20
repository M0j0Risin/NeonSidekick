using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Audits;
using NeonSidekick.Files;
using NeonSidekick.Llm;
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

    // ── Where a loop word reaches since 2026-12-19 ──────────────────────────

    /// <summary>While a loop's model loads: kill cancels the load, end gives the start up once it is there, end twice lets it go on.</summary>
    [Theory]
    [InlineData("kill", 1)]
    [InlineData("end", 1)]
    [InlineData("end", 2)]
    public async Task LoopWords_WhileTheModelLoads_StopTheLoopBeforeItBegins(string word, int times)
    {
        var embedded = OnTheEmbeddedE2bUnloadingAt20();
        LoadOnThePane();
        _chat.EnqueueText("One.").EnqueueText("Two.");
        bool begins = word == "end" && times == 2;
        StepsWhenIdle(
            _ => _time.Advance(IdleTwenty),
            input =>
            {
                embedded.StartGate = async ct =>
                {
                    embedded.StartGate = null;
                    for (int n = 1; n <= times; n++)
                    {
                        PushLine(input, "/loop " + word);
                        if (word == "kill")
                        {
                            await Task.Delay(TimeSpan.FromSeconds(10), ct);
                        }

                        await UntilAsync(() => Output.Contains(n == 1 ? LoopText.StartEndAskedNotice : LoopText.StartEndTakenBackNotice, StringComparison.Ordinal), ct);
                    }
                };
                PushLine(input, "/loop 2 hi");
            },
            Line("/exit"));

        string output = await RunAsync();

        Assert.Equal(begins ? 2 : 0, _chat.Requests.Count);
        Assert.Equal(begins, output.Contains(ChatScreen.LoopTurnNotice(1, 2), StringComparison.Ordinal));
        Assert.Equal(word == "end" && !begins, output.Contains(LoopText.NotStartedNotice, StringComparison.Ordinal));
        Assert.DoesNotContain(LoopText.NoLoopNotice, output);
    }

    /// <summary>In the compaction ahead of a pass: the pass it made room for is not sent, where the kill stopped the compaction alone.</summary>
    [Fact]
    public async Task LoopKill_InTheCompactionBeforeAPass_SendsNothingMore()
    {
        _settings.Update(d => { d.TtsOutput = false; d.LlmCompactKeepRecent = 1; d.LlmAutoCompactPercent = 50; });
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        LmStudioWindow();
        ReplyWithUsage(input: 45);
        _chat.EnqueueText("two");
        _chat.EnqueueText("A summary.");   // the compaction's, before pass 3
        _chat.EnqueueText("never");
        _chat.BeforeUpdateOf = async (request, update, ct) =>
        {
            if (request == 2 && update == 0)
            {
                PushLine(Scripted(), "/loop kill");
                await Task.Delay(Timeout.Infinite, ct);
            }
        };
        StepsWhenIdle(Line("/loop 5 hi"), input => input.Push(Keys.CtrlC, Keys.CtrlC));

        string output = await RunAsync();

        Assert.Equal(3, _chat.Requests.Count);
        Assert.Equal(ConversationCompactor.SummaryInstruction, _chat.Requests[2][0].Text);
        Assert.Contains(CompactionText.Cancelled, output);
        Assert.Contains("  · " + ChatScreen.LoopStoppedNotice(3) + "\n", output);
    }

    /// <summary>While Ralph's first checks run: nothing starts, the plan's lock goes and the plan stays as it was.</summary>
    [Fact]
    public async Task LoopKill_InRalphsFirstChecks_StartsNothing_AndLetsThePlanGo()
    {
        RalphPlan();
        RalphFixture(Line("/plan ralph add-guide"), Yes, Line("/exit"));
        _ralphVerifier.HoldRun = 1;
        _ralphVerifier.Holding = () => PushLine(Scripted(), "/loop kill");

        string output = await RunAsync();

        Assert.Empty(_chat.Requests);
        Assert.DoesNotContain(LoopText.NoLoopNotice, output);
        Assert.False(File.Exists(RalphLockFile));
        Assert.Equal(PlanStatus.Incomplete, PlanFileStatus);
    }

    /// <summary>At a question of Ralph's, from the page: the start's, which then starts nothing, and the checkpoint's, which reads as its Stop and never as Keep.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LoopKill_AtRalphsQuestion_StopsTheLoop(bool atTheStart)
    {
        RalphPlan();
        _settings.Update(d => { d.WebUiCommands = true; d.RalphLoopCheckpoint = 1; });
        Action<ScriptedInput> kill = _ => Assert.Equal(WebOutcome.Ok, Web.Send(new WebSendRequest { Text = "/loop kill" }, null).Outcome);
        if (atTheStart)
        {
            RalphFixture(Line("/plan ralph add-guide"), kill, Line("/exit"));
        }
        else
        {
            RalphFixture(Line("/plan ralph add-guide"), Yes, kill, Line("/exit"));
        }

        RalphPass("1");
        RalphPass("2");

        string output = await RunAsync();

        Assert.Equal(atTheStart ? 0 : 2, _chat.Requests.Count);
        Assert.Equal(!atTheStart, output.Contains(RalphText.CheckpointTitle, StringComparison.Ordinal));
        if (atTheStart)
        {
            Assert.Empty(_ralphVerifier.Commands);
            Assert.Contains(ChatScreen.KeptNotice, output);
        }
        else
        {
            Assert.Equal(["stop"], RalphLog.Parse(File.ReadAllText(RalphLogFile)).Entries.Select(e => e.Checkpoint));
        }
    }

    /// <summary>A MIDI button at the checkpoint acts there: run by closing the pane, it was read as Keep and the loop went on.</summary>
    [Fact]
    public async Task LoopKill_FromAMidiButton_AtRalphsCheckpoint_StopsTheLoop()
    {
        var fake = MidiFixture(pane: true);
        MidiBind(Fs80, "/loop kill");
        RalphPlan();
        _settings.Update(d => d.RalphLoopCheckpoint = 1);
        RalphFixture();
        // Gated on what is shown: the press wakes the question's own read, which an ungated step would take for the next wait.
        GatedSteps(
            Now(Line("/plan ralph add-guide")),
            Now(Yes),
            Shown(RalphText.CheckpointTitle, _ => { Until(() => fake.IsOpen("FS-4")); Assert.True(fake.Send("FS-4", MidiDown80)); }),
            (() => AtTheLine && Output.Contains(RalphText.CheckpointTitle, StringComparison.Ordinal), Line("/exit")));
        RalphPass("1");
        RalphPass("2");

        await RunAsync();

        Assert.Equal(2, _chat.Requests.Count);
        Assert.Equal(["stop"], RalphLog.Parse(File.ReadAllText(RalphLogFile)).Entries.Select(e => e.Checkpoint));
    }

    /// <summary>Between two waits, as a pass begins with no work under way yet: the pass's reply is canceled as it opens, and its check never runs.</summary>
    [Fact]
    public async Task LoopKill_BetweenTwoWaits_CancelsWhatRalphDoesNext()
    {
        RalphPlan();
        RalphFixture(Line("/plan ralph add-guide"), Yes, Line("/exit"));
        _settings.Update(d => d.WebUiCommands = true);
        RalphPass("1");
        RalphPass("2");
        int killed = 0;
        void AsThePassBegins(Diagnostics.DiagnosticEvent e)
        {
            if (e.Message.StartsWith("ralph: pass 1, step", StringComparison.Ordinal) && Interlocked.Exchange(ref killed, 1) == 0)
            {
                Assert.Equal(WebOutcome.Ok, Web.Send(new WebSendRequest { Text = "/loop kill" }, null).Outcome);
            }
        }

        Diagnostics.DiagnosticLog.Emitted += AsThePassBegins;
        try
        {
            await RunAsync();
        }
        finally
        {
            Diagnostics.DiagnosticLog.Emitted -= AsThePassBegins;
        }

        Assert.Equal(1, killed);
        Assert.True(_chat.Requests.Count <= 1);
        Assert.Equal([RalphVerify], _ralphVerifier.Commands);   // the baseline alone
        Assert.Contains("- [ ] One", RalphPlanText);
    }

    /// <summary>A looped reading: end is answered while it is heard, not once the loop is over, and the loop ends after it.</summary>
    [Fact]
    public async Task LoopEnd_WhileALoopedReadingIsHeard_IsAnsweredThere()
    {
        _playback.HoldBytes = true;
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        WriteNotes();
        var input = LoopScript("/loop 5 /read notes.txt", "/exit");
        using var done = new CancellationTokenSource();
        bool answered = false;
        var type = Task.Run(async () =>
        {
            await WaitUntilAsync(() => done.IsCancellationRequested || _playback.Writes.Count >= 2);
            PushLine(input, "/loop end");
            await WaitUntilAsync(() => done.IsCancellationRequested || Output.Contains(LoopText.EndAskedNotice, StringComparison.Ordinal));
            answered = Output.Contains(LoopText.EndAskedNotice, StringComparison.Ordinal) && !Output.Contains(LoopText.CommandEndedNotice(1), StringComparison.Ordinal);
            _playback.HoldBytes = false;
        });

        string output = await RunLoopAsync();
        await done.CancelAsync();
        await type;

        Assert.True(answered, output);
        Assert.Contains("  · " + LoopText.CommandEndedNotice(1), output);
        Assert.DoesNotContain(ChatScreen.LoopTurnNotice(2, 5), output);
    }

    /// <summary>
    /// An end typed ahead, its keys there as the reading's wait begins (2026-12-19, a gate flake): the watch reads them before that wait is reached,
    /// and what it says still comes in the wait, not at the idle line after the loop.
    /// </summary>
    [Fact]
    public async Task LoopEnd_TypedAheadOfALoopedReadingsWait_IsAnsweredInIt()
    {
        _playback.HoldBytes = true;
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        WriteNotes();
        var input = LoopScript("/loop 5 /read notes.txt", "/exit");
        var script = input.OnWait!;
        bool first = true;
        input.OnWait = () =>
        {
            script();
            if (first)
            {
                first = false;
                PushLine(input, "/loop end");   // right behind the loop's own line
            }
        };
        using var done = new CancellationTokenSource();
        var release = Task.Run(async () =>
        {
            await WaitUntilAsync(() => done.IsCancellationRequested || Output.Contains(LoopText.EndAskedNotice, StringComparison.Ordinal));
            _playback.HoldBytes = false;
        });

        string output = await RunLoopAsync();
        await done.CancelAsync();
        await release;

        int said = output.IndexOf(LoopText.EndAskedNotice, StringComparison.Ordinal);
        int ended = output.IndexOf(LoopText.CommandEndedNotice(1), StringComparison.Ordinal);
        Assert.True(said >= 0 && ended > said, $"said at {said}, ended at {ended}\n{output}");
    }

    private void WriteNotes()
    {
        string files = Path.Combine(_settings.ProfileDirectory, WorkingDirectory.DefaultFolderName);
        Directory.CreateDirectory(files);
        File.WriteAllText(Path.Combine(files, "notes.txt"), "One. Two.");
    }

    /// <summary>A timer's loop word during a looped reading, which drains no alert: done as it rings, whatever <i>Loop priority</i> says.</summary>
    [Theory]
    [InlineData("kill")]
    [InlineData("end")]
    public async Task ATimersLoopWord_DuringALoopedReading_ActsAsItRings(string word)
    {
        _playback.HoldBytes = true;
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        WriteNotes();
        bool rung = false;
        StepsWhenIdle(Line("/timer 10m stopper -- /loop " + word), Line("/loop infinite /read notes.txt"), Line("/exit"));
        using var done = new CancellationTokenSource();
        var clock = Task.Run(async () =>
        {
            await WaitUntilAsync(() => done.IsCancellationRequested || _playback.Writes.Count >= 2);
            _time.Advance(TimeSpan.FromMinutes(10));
            rung = true;
            if (word == "end")
            {
                await WaitUntilAsync(() => done.IsCancellationRequested || Output.Contains(LoopText.EndAskedNotice, StringComparison.Ordinal));
            }

            _playback.HoldBytes = false;
        });

        string output = await RunAsync();
        await done.CancelAsync();
        await clock;

        Assert.True(rung);
        Assert.Contains("  · " + (word == "kill" ? ChatScreen.LoopCommandStoppedNotice(1) : LoopText.CommandEndedNotice(1)), output);
        Assert.Contains("stopper timer done", output);
        Assert.DoesNotContain("sending: /loop", output);
        Assert.DoesNotContain(LoopText.NoLoopNotice, output);
        Assert.Empty(_chat.Requests);
    }

    /// <summary>A kill that ended one gap review never drops the next one, chosen in the very next turn.</summary>
    [Fact]
    public async Task LoopKill_OfOneGapReview_LeavesTheNextAlone()
    {
        _settings.Update(d => d.PlanGapCleanPasses = 1);
        PlanFixture([[Keys.Char('g'), Keys.Enter], [Keys.Char('g'), Keys.Enter], [Keys.Char('c'), Keys.Enter]], "/plan Add a guide", "present it again", "/exit");
        _chat.Enqueue(PresentPlanCall());         // 0
        _chat.EnqueueText("Closing the gaps.");   // 1
        _chat.EnqueueText("never");               // 2: pass 1, killed
        _chat.Enqueue(PresentPlanCall());         // 3
        _chat.EnqueueText("Closing them now.");   // 4
        _chat.EnqueueText("Pass 1 of the second review.");   // 5
        _chat.EnqueueText("Nothing reported.");   // 6
        _chat.BeforeUpdateOf = async (request, update, ct) =>
        {
            if (request == 2 && update == 0)
            {
                PushLine(Scripted(), "/loop kill");
                await Task.Delay(Timeout.Infinite, ct);
            }
        };

        string output = await RunAsync();

        Assert.DoesNotContain(PlanText.GapsDroppedNotice, output);
        Assert.True(_chat.Requests.Count >= 6, output);
    }

    /// <summary>A saved prompt that is a loop word, sent by its number under the loop's reply: as the line typed.</summary>
    [Fact]
    public async Task ASavedLoopEnd_SentByItsNumber_EndsTheLoop()
    {
        _settings.Update(d => d.TtsOutput = false);
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        _chat.EnqueueText("One ", "two.").EnqueueText("never");
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (_chat.Requests.Count == 1 && i == 1)
            {
                PushLine(Scripted(), "/prompts 1");
                await UntilAsync(() => Output.Contains(LoopText.EndAskedNotice, StringComparison.Ordinal), ct);
            }
        };
        StepsWhenIdle(Line("/prompts save /loop end"), Line("/loop 3 hi"), Line("/exit"));

        string output = await RunAsync();

        Assert.Single(_chat.Requests);
        Assert.Contains("  · " + LoopText.EndedNotice(1) + "\n", output);
    }
}

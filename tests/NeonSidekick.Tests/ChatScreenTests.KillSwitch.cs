using NeonSidekick.App;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// The embedded model's kill switch, Ctrl+Alt+Z (2026-10-01, the user's ask: "immediately unload an embedded model if one is
/// loaded; if using an external LLM server, the command will simply do nothing"): at the idle line, under a reply, in a pane
/// and under a load. Two presses in a row since later that day (the user's ask: a safeguard against a stray one): the first
/// armed it and showed the alert, the second inside the window killed. Since 2026-12-30 (the user's ask) the first puts the model to sleep, as the idle
/// unload does but at once, and the second unloads it for good; Ctrl+Alt+X until then, which is <c>/splash</c> now.
/// </summary>
public partial class ChatScreenTests
{
    private static readonly string KilledE2b = EmbeddedLlmText.KilledNotice(["Gemma 4 E2B"]);

    private static readonly string AsleepE2b = EmbeddedLlmText.AsleepNotice(EmbeddedModelCatalog.Find("gemma-4-e2b")!);

    /// <summary>
    /// A script whose <paramref name="steps"/> run one per idle read (a pane's or the line's, <see cref="ScriptedInput.OnWait"/>):
    /// keys pushed before the run would be read ahead by the startup connect's watcher, a kill landing before the model is up.
    /// </summary>
    private static ScriptedInput WhenIdle(params Action<ScriptedInput>[] steps)
    {
        var input = new ScriptedInput();
        int step = 0;
        input.OnWait = () =>
        {
            if (step < steps.Length)
            {
                steps[step++](input);
            }
        };
        return input;
    }

    /// <summary>The fixture on the saved embedded model, Gemma 4 E2B, speech off.</summary>
    private FakeEmbeddedLlm OnTheEmbeddedE2b()
    {
        _settings.Update(d => { d.TtsOutput = false; d.LlmUrl = "embedded"; d.LlmModel = "gemma-4-e2b"; });
        return UseEmbedded(new FakeEmbeddedLlm().Installed("gemma-4-e2b"));
    }

    [Fact]
    public void KilledNotice_IsPinned()
    {
        Assert.Equal("Embedded model unloaded: Gemma 4 E2B. /server loads it again.", KilledE2b);
        Assert.Equal("Embedded model unloaded: A, B. /server loads it again.", EmbeddedLlmText.KilledNotice(["A", "B"]));
        Assert.Equal("Kill switch (Ctrl+Alt+Z): stopped llama-server for gemma-4-e2b.", EmbeddedLlmText.KilledLog(["gemma-4-e2b"]));
        Assert.Equal("Gemma 4 E2B was unloaded (Ctrl+Alt+Z) before it finished loading", EmbeddedLlmText.KilledStart(EmbeddedModelCatalog.Find("gemma-4-e2b")!));
        Assert.Equal("Press Ctrl+Alt+Z again to unload the embedded model", EmbeddedLlmText.KillArmedHint);
        Assert.Equal("Kill switch (Ctrl+Alt+Z): armed; a second press within two seconds unloads the embedded model.", EmbeddedLlmText.KillArmedLog);
        Assert.Equal(TimeSpan.FromSeconds(2), ChatScreen.KillSwitchConfirmWindow);
        Assert.Equal("🦙 Gemma 4 E2B is asleep; the next message loads it again", AsleepE2b);
        Assert.Equal("Put gemma-4-e2b to sleep (Ctrl+Alt+Z).", EmbeddedLlmText.AsleepLogLine("gemma-4-e2b"));
    }

    [WindowsFact]
    public async Task KillSwitch_AtTheIdleLine_UnloadsTheModel_AndTheNextMessageAsksForAServer()
    {
        var embedded = OnTheEmbeddedE2b();
        var input = WhenIdle(i =>
        {
            i.Push(Keys.CtrlAlt(ConsoleKey.Z), Keys.CtrlAlt(ConsoleKey.Z));
            PushLine(i, "hello");
            PushLine(i, "/exit");
        });

        string output = await RunAsync(input);

        Assert.Equal(1, embedded.Kills);
        Assert.Null(embedded.Running);
        Assert.Contains(KilledE2b, output);
        Assert.Null(_session.Assistant);
        Assert.Null(_session.Endpoint);   // the hint row's model name goes with it
        Assert.Contains("✗ " + ChatScreen.NoAssistantError, output);
        Assert.Empty(_chat.Requests);
        Assert.Equal("embedded", _settings.Current.LlmUrl);   // the saved URL stays: /server or the next start loads it again
    }

    [Fact]
    public async Task KillSwitch_OnAnExternalServer_DoesNothing()
    {
        _settings.Update(d => d.TtsOutput = false);
        var embedded = UseEmbedded(new FakeEmbeddedLlm().Installed("gemma-4-e2b"));
        var input = WhenIdle(i =>
        {
            i.Push(Keys.CtrlAlt(ConsoleKey.Z), Keys.CtrlAlt(ConsoleKey.Z));
            PushLine(i, "/exit");
        });

        string output = await RunAsync(input);

        Assert.Equal(0, embedded.Kills);
        Assert.DoesNotContain("Embedded model unloaded", output);
        Assert.DoesNotContain(EmbeddedLlmText.KillArmedHint, output);   // nothing to unload: not even armed
        Assert.NotNull(_session.Assistant);
        Assert.Equal("http://127.0.0.1:1234/v1", _session.Endpoint?.BaseUrl.AbsoluteUri);
    }

    [WindowsFact]
    public async Task KillSwitch_UnderAReply_CancelsIt_ThenUnloads()
    {
        var embedded = OnTheEmbeddedE2b();
        _chat.EnqueueText("One. ", "Two.");
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (i == 1)
            {
                _console.Input.PushKey(Keys.CtrlAlt(ConsoleKey.Z));
                _console.Input.PushKey(Keys.CtrlAlt(ConsoleKey.Z));
                while (!ct.IsCancellationRequested)
                {
                    await Task.Delay(5, CancellationToken.None);
                }

                PushLine("/exit");
            }
        };
        PushLine("hi");

        string output = await RunAsync();

        Assert.Contains("● One.\n  · " + ChatScreen.CancelledNotice, output);
        Assert.Contains(KilledE2b, output);
        Assert.True(output.IndexOf(KilledE2b, StringComparison.Ordinal) > output.IndexOf(ChatScreen.CancelledNotice, StringComparison.Ordinal));   // after the reply wound down
        Assert.Equal(1, embedded.Kills);
        Assert.Null(_session.Assistant);
    }

    [WindowsFact]
    public async Task KillSwitch_WithAModelParkedBehindAnotherServer_LeavesItsReplyGoing_AndSaysTheServerStays()
    {
        // 2026-11-11 (the review of the one-local-model change): Model › One local model off kept Gemma loaded behind the external server; the
        // kill unloads it alone, and the reply from the server in use runs to its end.
        _settings.Update(d => { d.TtsOutput = false; d.LlmOneLocalModel = false; d.EmbeddedLlmServer = true; });
        var embedded = UseEmbedded(new FakeEmbeddedLlm().Installed("gemma-4-e2b"));
        await embedded.StartAsync(EmbeddedModelCatalog.Find("gemma-4-e2b")!, new Settings.AppSettingsData(), null, CancellationToken.None);
        _chat.EnqueueText("One. ", "Two.");
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (i == 1)
            {
                _console.Input.PushKey(Keys.CtrlAlt(ConsoleKey.Z));   // one press is all it takes since 2026-12-30: nothing is left to forget
                for (int waited = 0; embedded.Kills == 0 && waited < 500; waited++)
                {
                    await Task.Delay(10, CancellationToken.None);
                }

                PushLine("/exit");
            }
        };
        PushLine("hi");

        string output = await RunAsync();

        Assert.Equal(1, embedded.Kills);
        Assert.Null(embedded.Running);
        Assert.Contains("Two.", output);   // the reply's last part: it ran to its end
        Assert.DoesNotContain(ChatScreen.CancelledNotice, output);
        Assert.Contains(EmbeddedLlmText.KilledParkedNotice(["Gemma 4 E2B"]), output);
        Assert.DoesNotContain(KilledE2b, output);
        Assert.DoesNotContain(EmbeddedLlmText.KillArmedHint, output);
        Assert.NotNull(_session.Assistant);
        Assert.Equal("http://127.0.0.1:1234/v1", _session.Endpoint?.BaseUrl.AbsoluteUri);
    }

    [WindowsFact]
    public async Task TheScreen_HandsTheSessionItsLiveSettings_ForOneLocalModel()
    {
        // #41: a bot's load reads the setting as it stands now, through the screen's own delegate.
        _settings.Update(d => d.TtsOutput = false);
        PushLine("/exit");
        await RunAsync();

        Assert.True(_session.SettingsNow!().LlmOneLocalModel);
        _settings.Update(d => d.LlmOneLocalModel = false);
        Assert.False(_session.SettingsNow!().LlmOneLocalModel);
    }

    [WindowsFact]
    public async Task KillSwitch_InAPane_UnloadsAndLeavesThePaneOpen()
    {
        var embedded = OnTheEmbeddedE2b();
        UsePane();
        var input = WhenIdle(
            i => PushLine(i, "/help"),
            i => i.Push(Keys.CtrlAlt(ConsoleKey.Z), Keys.CtrlAlt(ConsoleKey.Z), Keys.Escape),   // in /help: ESC closes it, still open after the kill
            i => PushLine(i, "/exit"));

        string output = await RunAsync(input);

        Assert.Equal(1, embedded.Kills);
        Assert.Contains(KilledE2b, output);
        Assert.Null(_session.Assistant);
    }

    [WindowsFact]
    public async Task KillSwitch_UnderALoad_CancelsTheConnect_AndUnloads()
    {
        var embedded = OnTheEmbeddedE2b();
        embedded.StartGate = async ct =>
        {
            _console.Input.PushKey(Keys.CtrlAlt(ConsoleKey.Z));
            _console.Input.PushKey(Keys.CtrlAlt(ConsoleKey.Z));
            await Task.Delay(Timeout.Infinite, ct);
        };
        PushLine("/exit");

        string output = await RunAsync();

        Assert.InRange(embedded.Kills, 1, 2);   // the second press may still find the stopped load winding down
        Assert.Null(embedded.Running);
        Assert.Contains(KilledE2b, output);
        Assert.Null(_session.Assistant);
    }

    /// <summary>
    /// One press at the idle line (2026-12-30, the user's ask: the idle unload, at once and whatever its setting says): 💤, the hint for a second press,
    /// and the next message loads it again.
    /// </summary>
    [WindowsFact]
    public async Task KillSwitch_OnePress_PutsTheModelToSleep_AndTheNextMessageReloadsIt()
    {
        var embedded = OnTheEmbeddedE2b();
        _settings.Update(d => d.EmbeddedIdleUnloadMinutes = 0);
        LoadOnThePane();
        _chat.EnqueueText("Back.");
        bool asleep = false;
        StepsWhenIdle(
            Key(Keys.CtrlAlt(ConsoleKey.Z)),
            input => { asleep = _session.ShownUnloaded && embedded.Running is null; PushLine(input, "hello"); },
            Line("/exit"));

        string output = await RunAsync();

        Assert.True(asleep);
        Assert.Equal(1, embedded.Kills);
        Assert.Equal(1, Count(output, AsleepE2b));
        Assert.Contains(EmbeddedLlmText.KillArmedHint, output);
        Assert.DoesNotContain(KilledE2b, output);
        Assert.Contains(ScreenPane.TrailerText("gemma-4-e2b", ChatScreen.ModelMark("gemma-4-e2b", _settings.Current.LlmReasoning, unloaded: true)), output);
        Assert.Equal(["gemma-4-e2b", "gemma-4-e2b"], embedded.Starts);
        Assert.Contains("● Back.", output);
        Assert.NotNull(_session.Assistant);
    }

    [WindowsFact]
    public async Task KillSwitch_ASecondPressAfterTheWindow_LeavesItAsleep()
    {
        var embedded = OnTheEmbeddedE2b();
        StepsWhenIdle(
            Key(Keys.CtrlAlt(ConsoleKey.Z)),
            input =>
            {
                _time.Advance(ChatScreen.KillSwitchConfirmWindow + TimeSpan.FromMilliseconds(1));
                input.Push(Keys.CtrlAlt(ConsoleKey.Z));
            },
            Line("/exit"));

        string output = await RunAsync();

        Assert.Equal(1, embedded.Kills);
        Assert.Equal(1, Count(output, AsleepE2b));
        Assert.DoesNotContain(KilledE2b, output);
        Assert.True(_session.ShownUnloaded);
    }

    /// <summary>A model the idle unload put to sleep: one press only offers the second.</summary>
    [WindowsFact]
    public async Task KillSwitch_OnePress_OverAnUnloadedModel_LeavesItAsleep()
    {
        var embedded = OnTheEmbeddedE2bUnloadingAt20();
        UsePane();
        StepsWhenIdle(_ => _time.Advance(IdleTwenty), Key(Keys.CtrlAlt(ConsoleKey.Z)), Line("/exit"));

        string output = await RunAsync();

        Assert.Equal(0, embedded.Kills);
        Assert.Contains(EmbeddedLlmText.KillArmedHint, output);
        Assert.DoesNotContain(KilledE2b, output);
        Assert.True(_session.ShownUnloaded);
    }

    /// <summary>A reply on the embedded model that presses the key at its second piece, then runs until it is stopped; <paramref name="stopped"/> after that.</summary>
    private void PressUnderTheReply(int presses, Func<Task>? stopped = null)
    {
        _chat.EnqueueText("One. ", "Two.");
        _chat.BeforeUpdateOf = async (request, update, ct) =>
        {
            if (request == 0 && update == 1)
            {
                for (int i = 0; i < presses; i++)
                {
                    _scripted!.Push(Keys.CtrlAlt(ConsoleKey.Z));
                }

                while (!ct.IsCancellationRequested)
                {
                    await Task.Delay(5, CancellationToken.None);
                }

                await (stopped?.Invoke() ?? Task.CompletedTask);
            }
        };
    }

    [WindowsFact]
    public async Task KillSwitch_OnePress_UnderAReply_StopsIt_ThenSleeps()
    {
        var embedded = OnTheEmbeddedE2b();
        PressUnderTheReply(1);
        StepsWhenIdle(Line("hi"), Line("/exit"));

        string output = await RunAsync();

        Assert.True(output.IndexOf(AsleepE2b, StringComparison.Ordinal) > output.IndexOf(ChatScreen.CancelledNotice, StringComparison.Ordinal));   // after the reply wound down
        Assert.DoesNotContain("Two.", output);
        Assert.DoesNotContain(KilledE2b, output);
        Assert.Equal(1, embedded.Kills);
        Assert.Single(embedded.Starts);
        Assert.True(_session.ShownUnloaded);
    }

    /// <summary>The second press while the stopped reply still winds down: unloaded for good, never asleep.</summary>
    [WindowsFact]
    public async Task KillSwitch_ASecondPress_WhileTheReplyWindsDown_UnloadsForGood()
    {
        var embedded = OnTheEmbeddedE2b();
        PressUnderTheReply(1, async () =>
        {
            await WaitUntilAsync(() => embedded.Running is null);
            _scripted!.Push(Keys.CtrlAlt(ConsoleKey.Z));
            await WaitUntilAsync(() => _scripted.Queued == 0);
            await Task.Delay(60);   // the watcher acts on it
        });
        StepsWhenIdle(Line("hi"), Line("/exit"));

        string output = await RunAsync();

        Assert.Equal(1, Count(output, KilledE2b));
        Assert.DoesNotContain(AsleepE2b, output);
        Assert.Null(_session.IdleUnloaded);
        Assert.Null(_session.Endpoint);
    }

    /// <summary>A reasoning level changed under the reply is owed as a reconnect, which would load the model again: the next message's reload has it.</summary>
    [WindowsFact]
    public async Task KillSwitch_OnePress_WithAReconnectOwed_StaysAsleep_AndTheReloadHasTheSetting()
    {
        var embedded = OnTheEmbeddedE2b();
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        _chat.EnqueueText("One. ", "Two.");
        _chat.EnqueueText("Back.");
        _chat.BeforeUpdateOf = async (request, update, ct) =>
        {
            if (request == 0 && update == 1)
            {
                PushLine(Scripted(), "/reasoning high");
                await WaitUntilAsync(() => _settings.Current.LlmReasoning == "high");
                _scripted!.Push(Keys.CtrlAlt(ConsoleKey.Z));
                await Task.Delay(Timeout.Infinite, ct);
            }
        };
        int starts = 0;
        StepsWhenIdle(Line("hi"), input => { starts = embedded.Starts.Count; Assert.True(_session.ShownUnloaded); PushLine(input, "hello"); }, Line("/exit"));

        string output = await RunAsync();

        Assert.Equal((1, 2), (starts, embedded.Starts.Count));
        Assert.Equal("high", embedded.StartSettings[^1].LlmReasoning);
        Assert.Contains("● Back.", output);
    }

    /// <summary>A queued message under <c>Queue cancel mode</c> <c>drain</c>: held, or sending it would wake the model at once.</summary>
    [WindowsFact]
    public async Task KillSwitch_OnePress_HoldsTheQueue_UnderDrain()
    {
        var embedded = OnTheEmbeddedE2b();
        _settings.Update(d => d.QueueCancelMode = "drain");
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        _chat.EnqueueText("One. ", "Two.");
        _chat.EnqueueText("never");
        _chat.BeforeUpdateOf = async (request, update, ct) =>
        {
            if (request == 0 && update == 1)
            {
                PushLine(Scripted(), "and then?");
                await WaitUntilAsync(() => Output.Contains(ChatScreen.QueuedRulePart(1), StringComparison.Ordinal));
                _scripted!.Push(Keys.CtrlAlt(ConsoleKey.Z));
                await Task.Delay(Timeout.Infinite, ct);
            }
        };
        StepsWhenIdle(Line("hi"), input => input.Push(Keys.CtrlC, Keys.CtrlC));

        await RunAsync();

        Assert.Single(_chat.Requests);
        Assert.Single(embedded.Starts);
        Assert.True(_session.ShownUnloaded);
    }

    /// <summary>Under a load, the start's or a reload's: stopped, and the same model comes back with the next message.</summary>
    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task KillSwitch_OnePress_UnderALoad_Sleeps_AndTheNextMessageLoadsIt(bool reload)
    {
        var embedded = OnTheEmbeddedE2bUnloadingAt20();
        LoadOnThePane();
        _chat.EnqueueText("Back.");
        bool pressed = false;
        async Task Press(CancellationToken ct)
        {
            if (!pressed)
            {
                pressed = true;
                _scripted!.Push(Keys.CtrlAlt(ConsoleKey.Z));
                await Task.Delay(Timeout.Infinite, ct);
            }
        }

        Action<ScriptedInput> last = input => { Assert.True(pressed && _session.ShownUnloaded); input.Push(Keys.Ctrl(ConsoleKey.A), Keys.Backspace); PushLine(input, "hello"); };
        if (reload)
        {
            StepsWhenIdle(input => { _time.Advance(IdleTwenty); embedded.StartGate = Press; }, Line("hello"), last, Line("/exit"));
        }
        else
        {
            embedded.StartGate = Press;
            StepsWhenIdle(last, Line("/exit"));
        }

        // The load's own watcher reads too, maybe before the press: the line after it waits for the sleep.
        var step = _scripted!.OnWait!;
        int free = reload ? 2 : 0;
        bool slept = false;
        _scripted.OnWait = () =>
        {
            slept |= pressed && _session.ShownUnloaded;
            if (slept || free-- > 0)
            {
                step();
            }
        };

        string output = await RunAsync();

        Assert.Contains(AsleepE2b, output);
        Assert.DoesNotContain(KilledE2b, output);
        Assert.Contains("● Back.", output);
        Assert.All(embedded.Starts, id => Assert.Equal("gemma-4-e2b", id));
        Assert.NotNull(_session.Assistant);
    }

    /// <summary>A load from the Connect a model page: the page doesn't open again over the sleeping model.</summary>
    [WindowsFact]
    public async Task KillSwitch_OnePress_UnderTheConnectPagesLoad_EndsThePage()
    {
        _settings.Update(d => { d.TtsOutput = false; d.LlmServers = []; d.LlmUrl = ""; d.EmbeddedLlmServer = false; });
        UsePane();
        var embedded = UseEmbedded(new FakeEmbeddedLlm().Installed(EmbeddedModelCatalog.Models[0].Id));
        var input = new ScriptedInput();
        embedded.StartGate = async ct =>
        {
            input.Push(Keys.CtrlAlt(ConsoleKey.Z));
            await Task.Delay(Timeout.Infinite, ct);
        };
        input.Push(Keys.Down, Keys.Enter);   // Download an embedded model: the catalog
        input.Push(Keys.Enter, Keys.Enter);  // the first model's page, its first button: use it
        bool idle = false;
        input.OnWait = () =>
        {
            if (!idle && embedded.Starts.Count > 0)
            {
                idle = true;
                PushLine(input, "/exit");
            }
        };

        string output = await RunAsync(input);

        string asleep = EmbeddedLlmText.AsleepNotice(EmbeddedModelCatalog.Models[0]);
        Assert.Contains(asleep, output);
        Assert.DoesNotContain(ChatScreen.ConnectTitle, output[output.IndexOf(asleep, StringComparison.Ordinal)..]);
        Assert.True(_session.ShownUnloaded);
    }

    /// <summary>Between two passes of a loop: no further pass, which would wake the model.</summary>
    [WindowsFact]
    public async Task KillSwitch_OnePress_BetweenTwoPasses_EndsTheLoop()
    {
        var embedded = OnTheEmbeddedE2b();
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        _chat.EnqueueText("One.");
        _chat.EnqueueText("never");
        StepsWhenIdle(Line("/loop infinite 1m hi"), Line("/exit"));
        using var done = new CancellationTokenSource();
        var press = Task.Run(async () =>
        {
            await WaitUntilAsync(() => done.IsCancellationRequested || Output.Contains(ChatScreen.LoopWaitNotice(TimeSpan.FromMinutes(1)), StringComparison.Ordinal));
            Scripted().Push(Keys.CtrlAlt(ConsoleKey.Z));
        });

        string output = await RunAsync();
        await done.CancelAsync();
        await press;

        Assert.Single(_chat.Requests);
        Assert.Single(embedded.Starts);
        Assert.Contains("  · " + ChatScreen.LoopStoppedNotice(1) + "\n", output);
        Assert.Contains(AsleepE2b, output);
        Assert.True(_session.ShownUnloaded);
    }

    /// <summary>The user's own editor isn't the model's work: one press leaves <c>/draft</c> open and what was written still arrives; two stop it, as before.</summary>
    [WindowsTheory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task KillSwitch_WithTheDraftsEditorOpen_LeavesItOpen_OrStopsItOnTwo(int presses)
    {
        var embedded = OnTheEmbeddedE2b();
        _chat.EnqueueText("Drafted, noted.");
        _editDraft = async (path, _, ct) =>
        {
            for (int i = 0; i < presses; i++)
            {
                _scripted!.Push(Keys.CtrlAlt(ConsoleKey.Z));
            }

            if (presses == 2)
            {
                await Task.Delay(Timeout.Infinite, ct);
            }

            await WaitUntilAsync(() => embedded.Running is null);
            Assert.False(ct.IsCancellationRequested);
            File.WriteAllText(path, "Hello from the draft\r\n");
        };
        StepsWhenIdle(Line("/draft"), Line("/exit"));

        string output = await RunAsync();

        Assert.Equal(1, embedded.Kills);
        Assert.Equal(presses == 1, output.Contains(AsleepE2b, StringComparison.Ordinal));
        Assert.Equal(presses == 2, output.Contains(KilledE2b, StringComparison.Ordinal));
        if (presses == 1)
        {
            Assert.Equal("Hello from the draft", UserText(Assert.Single(_chat.Requests)));   // sent, so the model is loaded again
            Assert.Equal(2, embedded.Starts.Count);
        }
        else
        {
            Assert.Empty(_chat.Requests);
        }
    }

    /// <summary>In the compaction ahead of a message: the message goes back to the line. It went on with its closed client until 2026-12-30.</summary>
    [WindowsTheory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task KillSwitch_UnderAnAutoCompaction_PutsTheMessageBack(int presses)
    {
        var embedded = OnTheEmbeddedE2b();
        _settings.Update(d => { d.LlmContextLength = 100; d.LlmCompactKeepRecent = 1; d.LlmAutoCompactPercent = 50; });
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        ReplyWithUsage(input: 45);
        _chat.EnqueueText("two");
        _chat.EnqueueText("A summary.");
        _chat.EnqueueText("Back.");
        _chat.BeforeUpdateOf = async (request, update, ct) =>
        {
            if (request == 2 && update == 0)
            {
                for (int i = 0; i < presses; i++)
                {
                    _scripted!.Push(Keys.CtrlAlt(ConsoleKey.Z));
                }

                await Task.Delay(Timeout.Infinite, ct);
            }
        };
        bool asleep = false;
        int before = 0;
        StepsWhenIdle(Line("a"), Line("b"), Line("the third"),
            input => { asleep = _session.ShownUnloaded; before = _chat.Requests.Count; input.Push(Keys.Enter); },   // the line as it came back
            input => { input.Push(Keys.Ctrl(ConsoleKey.A), Keys.Backspace); PushLine(input, "/exit"); });

        string output = await RunAsync();

        Assert.Contains(CompactionText.Cancelled, output);
        Assert.Equal((presses == 1, 3), (asleep, before));
        if (presses == 1)
        {
            Assert.Equal("the third", LastUserText(_chat.Requests[^1]));   // sent as it stood, the model loaded again
            Assert.Equal(2, embedded.Starts.Count);
        }
        else
        {
            Assert.Contains("✗ " + ChatScreen.NoAssistantError, output);
            Assert.Single(embedded.Starts);
        }
    }
}

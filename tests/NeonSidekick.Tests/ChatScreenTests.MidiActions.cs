using NeonSidekick.App;
using NeonSidekick.Midi;
using NeonSidekick.Shell;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// MIDI buttons bound to the app's actions (2026-12-26): talk and a held talk at the idle line and in a <c>/botchat</c>, <c>esc</c>, <c>send</c>,
/// the scrolls and <c>play-pause</c>. Most press through <see cref="KeySource.PostButton"/>, as the board does; the first go the whole way
/// from the pedal.
/// </summary>
public partial class ChatScreenTests
{
    private static readonly byte[] MidiUp80 = [0xB0, 80, 0];

    private void MidiBind(MidiTrigger trigger, ButtonAction action) => new MidiBindings(_settings.ProfileDirectory).Bind(trigger, action);

    private Action<ScriptedInput> Button(ButtonAction action, CancellationToken released = default) => _ => _keys!.PostButton(action, released);

    /// <summary>A buffer heard as the microphone opens, then <paramref name="then"/>; the VAD never ends it.</summary>
    private void HearThen(Action then)
    {
        _vad.EndAfterBuffers = 0;
        _capture.OnStart = (c, _) =>
        {
            c.Deliver(c.Silence(50), 1600);
            then();
            return Task.CompletedTask;
        };
    }

    [Fact]
    public async Task MidiAction_Talk_PressedTwiceOnThePedal_Sends()
    {
        var fake = MidiFixture(pane: false);
        VoiceOn();
        MidiBind(Fs80, ButtonAction.Talk);
        HearThen(() => { fake.Send("FS-4", MidiUp80); fake.Send("FS-4", MidiDown80); });
        _chat.EnqueueText("Hi there.");
        GatedSteps(
            Now(_ => Press(fake, MidiDown80)),
            Shown("Hi there.", Line("/exit")));

        string output = await RunAsync();

        Assert.Contains("› hello", output);
        Assert.Equal("hello", UserText(Assert.Single(_chat.Requests)));
        Assert.Equal(new[] { "start", "stop" }, _capture.Log);
    }

    [Fact]
    public async Task MidiAction_TalkHold_ThePedalsRelease_Sends_AndThePauseDidNot()
    {
        var fake = MidiFixture(pane: false);
        VoiceOn();
        MidiBind(Fs80, ButtonAction.TalkHold);
        _capture.OnStart = (c, _) =>
        {
            for (int i = 0; i < 4; i++)
            {
                c.Deliver(c.Silence(50), 1600);
            }

            fake.Send("FS-4", MidiUp80);
            return Task.CompletedTask;
        };
        _vad.EndAfterBuffers = 2;   // a pause after the second
        _chat.EnqueueText("Hi there.");
        GatedSteps(
            Now(_ => Press(fake, MidiDown80)),
            Shown("Hi there.", Line("/exit")));

        string output = await RunAsync();

        Assert.Equal("hello", UserText(Assert.Single(_chat.Requests)));
        Assert.Equal(4 * 1600, _recognizer.Received[0].Length);
        Assert.DoesNotContain(ChatScreen.HeardNothingNotice, output);
    }

    [Fact]
    public async Task MidiAction_TalkHold_LetGoBeforeTheListen_ListensToNothing_AndSaysNothing()
    {
        MidiFixture(pane: false);
        VoiceOn();
        using var held = new CancellationTokenSource();
        GatedSteps(
            Now(_ => { held.Cancel(); _keys!.PostButton(ButtonAction.TalkHold, held.Token); }),
            (() => _keys!.PendingCommands == 0, Line("/exit")));

        string output = await RunAsync();

        Assert.Empty(_capture.Log);
        Assert.Empty(_chat.Requests);
        Assert.DoesNotContain(ChatScreen.HeardNothingNotice, output);
    }

    /// <summary>With text on the line: a flash under <i>STT destination</i> <c>chat</c>, a listen that joins it under <c>draft</c>.</summary>
    [Theory]
    [InlineData("chat")]
    [InlineData("draft")]
    public async Task MidiAction_Talk_OverADraft_GoesByTheDestination(string destination)
    {
        MidiFixture(pane: true);
        VoiceOn();
        _settings.Update(d => d.SttDestination = destination);
        SpeakTwoBuffers();
        _chat.EnqueueText("Done.");
        bool draft = destination == "draft";
        GatedSteps(
            Now(input => { foreach (char c in "fix this") { input.Push(Keys.Char(c)); } }),
            Shown("fix this", Button(ButtonAction.Talk)),
            Shown(draft ? "fix this hello" : MidiText.TalkOverDraft, Button(ButtonAction.Send)),
            Shown("Done.", Line("/exit")));

        string output = await RunAsync();

        Assert.Equal(draft ? "fix this hello" : "fix this", UserText(Assert.Single(_chat.Requests)));
        Assert.Equal(draft ? 1 : 0, _capture.Started);
        Assert.Equal(!draft, output.Contains(MidiText.TalkOverDraft, StringComparison.Ordinal));
    }

    [Fact]
    public async Task MidiAction_Talk_VoiceOff_SaysHowToTurnItOn()
    {
        MidiFixture(pane: false);
        GatedSteps(Now(Button(ButtonAction.Talk)), Shown(ChatScreen.VoiceOffHint, Line("/exit")));

        await RunAsync();

        Assert.Empty(_capture.Log);
    }

    /// <summary>Under a reply a talk only says it waits, and the scrolls move the transcript; the reply runs on.</summary>
    [Fact]
    public async Task MidiAction_UnderAReply_TalkFlashes_AndAScrollMovesTheTranscript()
    {
        MidiFixture(pane: true);
        VoiceOn();
        bool scrolled = false, back = false;
        _chat.EnqueueText(string.Join("\n\n", Enumerable.Range(1, 60).Select(i => "Row " + i)));
        _chat.EnqueueText("One. ", "The end.");
        _chat.BeforeUpdate = async (i, _) =>
        {
            if (i == 1 && _chat.Requests.Count == 2)
            {
                var pane = _running!.PaneForTests;
                _keys!.PostButton(ButtonAction.TalkHold);
                await PolledAsync(() => Output.Contains(MidiText.TalkWaits(reply: true), StringComparison.Ordinal));
                _keys.PostButton(ButtonAction.PageUp);
                scrolled = await PolledAsync(() => pane.Scrolled);
                _keys.PostButton(ButtonAction.Bottom);
                back = await PolledAsync(() => !pane.Scrolled);
            }
        };
        LinesWhenIdle("count", "go on", "/exit");

        string output = await RunAsync();

        Assert.True(scrolled);
        Assert.True(back);
        Assert.Contains(MidiText.TalkWaits(reply: true), output);
        Assert.Contains("The end.", output);
        Assert.Empty(_capture.Log);
        Assert.DoesNotContain(ChatScreen.CancelledNotice, output);
    }

    [Fact]
    public async Task MidiAction_Esc_UnderAReply_CancelsIt()
    {
        MidiFixture(pane: true);
        _chat.EnqueueText("One. ", "Two.");
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (i == 1)
            {
                _keys!.PostButton(ButtonAction.Esc);
                await PolledAsync(() => ct.IsCancellationRequested);
            }
        };
        LinesWhenIdle("tell me", "/exit");

        Assert.Contains(ChatScreen.CancelledNotice, await RunAsync());
    }

    /// <summary>At the idle line the button never clears the draft and never opens <c>/rewind</c>, as the key would.</summary>
    [Fact]
    public async Task MidiAction_Esc_KeepsTheDraft_AndOpensNoRewind()
    {
        MidiFixture(pane: true);
        _chat.EnqueueText("First.");
        _chat.EnqueueText("Second.");
        bool opened = false;
        GatedSteps(
            Now(Line("one")),
            Shown("First.", input => { _keys!.PostButton(ButtonAction.Esc); _keys.PostButton(ButtonAction.Esc); }),
            (() => _keys!.PendingCommands == 0, input =>
            {
                opened = _running!.PaneForTests.OverlayOpen;
                foreach (char c in "kept") { input.Push(Keys.Char(c)); }
            }),
            Now(input => { _keys!.PostButton(ButtonAction.Esc); _keys.PostButton(ButtonAction.Esc); _keys.PostButton(ButtonAction.Send); }),
            Shown("Second.", Line("/exit")));

        await RunAsync();

        Assert.False(opened);
        Assert.Equal(2, _chat.Requests.Count);
        Assert.Equal("kept", _chat.Requests[1].Last(Llm.ConversationHistory.IsTurnStart).Text);
    }

    /// <summary>A ringing timer is silenced by the button, and the line read afresh: an Enter on it then does nothing.</summary>
    [Fact]
    public async Task MidiAction_Esc_SilencesARingingTimer_AndTheDraftIsKept()
    {
        MidiFixture(pane: true);
        _chat.EnqueueText("Done.");
        GatedSteps(
            Now(Line("/timer 1m tea")),
            Now(input => { foreach (char c in "kep") { input.Push(Keys.Char(c)); } }),
            Now(_ => _time.Advance(TimeSpan.FromMinutes(1))),
            Shown("tea timer done", Button(ButtonAction.Esc)),
            (() => _keys!.PendingCommands == 0, input => input.Push(Keys.Char('t'), Keys.Char(' '), Keys.Char('i'), Keys.Char('t'))),
            Now(_ => { _time.Advance(TimeSpan.FromMinutes(5)); _keys!.PostButton(ButtonAction.Send); }),   // silenced: it never rings again
            Shown("Done.", Line("/exit")));

        string output = await RunAsync();

        Assert.DoesNotContain("tea timer still ringing", output);
        Assert.Equal("kept it", UserText(Assert.Single(_chat.Requests)));
    }

    /// <summary>The button closes the app's own pane.</summary>
    [Fact]
    public async Task MidiAction_Esc_ClosesAPane()
    {
        MidiFixture(pane: true);
        bool open = false;
        GatedSteps(
            Now(Line("/settings")),
            (() => _running!.PaneForTests.OverlayOpen, _ => { open = true; _keys!.PostButton(ButtonAction.Esc); }),
            (() => !_running!.PaneForTests.OverlayOpen, Line("/exit")));

        await RunAsync();

        Assert.True(open);
    }

    /// <summary>A shell approval is never answered by a button: Esc there would be a deny.</summary>
    [WindowsFact]
    public async Task MidiAction_Esc_LeavesAnApprovalOpen()
    {
        ShellFixture([], "It said hi.");
        var input = _scripted!;
        var idle = input.OnWait!;
        int step = 0;
        input.OnWait = () =>
        {
            if (_keys is { PendingLine.IsCompleted: false } && Output.Contains(ShellText.ApprovalTitle, StringComparison.Ordinal))
            {
                if (step++ == 0)
                {
                    foreach (var action in ButtonActions.All)
                    {
                        _keys.PostButton(action);
                    }
                }
                else if (step > 1 && _keys.PendingCommands == 0)
                {
                    step = int.MinValue;
                    input.Push(Keys.Down, Keys.Enter);   // still there: Allow once
                }

                return;
            }

            idle();
        };

        string output = await RunAsync();

        Assert.Contains("exit 0", output);
        Assert.Contains("It said hi.", output);
    }

    /// <summary>With the completion list open, send closes it and sends the line as typed; on an empty line it is nothing.</summary>
    [Fact]
    public async Task MidiAction_Send_WithAListOpen_SendsTheLineAsTyped()
    {
        MidiFixture(pane: true);
        GatedSteps(
            Now(Button(ButtonAction.Send)),
            (() => _keys!.PendingCommands == 0, input => { foreach (char c in "/tim") { input.Push(Keys.Char(c)); } }),
            Shown("/timer", Button(ButtonAction.Send)),
            Shown("Unknown command", Line("/exit")));

        string output = await RunAsync();

        Assert.Contains("/tim", output);
        Assert.Empty(_chat.Requests);
    }

    [Fact]
    public async Task MidiAction_PlayPause_PausesAReading_AndPlaysItOn()
    {
        var input = ReadingKeysScript("notes.txt", "One. Two. Three.", async _ =>
        {
            await SpokenAsync(3, 3);
            _playback.Release(4800 + 10);   // into Two
            _keys!.PostButton(ButtonAction.PlayPause);
            await PolledAsync(() => Output.Contains(ChatScreen.SpeechStoppedNotice, StringComparison.Ordinal));
            _keys.PostButton(ButtonAction.PlayPause);
            await SpokenAsync(5);
            _playback.Release();
        });

        await RunAsync(input);

        Assert.Equal(new[] { "One.", "Two.", "Three.", "Two.", "Three." }, _synth.SpokenText);
    }

    /// <summary>In a <c>/botchat</c> a held talk cuts the bot short and its release is the end of the listen; let go at once, nothing is listened to.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MidiAction_TalkHold_InABotChat(bool letGoAtOnce)
    {
        BotChatFixture();
        MidiFixture(pane: false);
        VoiceOn();
        using var held = new CancellationTokenSource();
        HearThen(held.Cancel);
        _chat.EnqueueText("Hello ", "from ", "Neon.");
        _chat.EnqueueText("Hello from Ada.");
        _chat.EnqueueText("Neon ", "again");
        PushToTalkUnderTheFirstBot(() =>
        {
            _keys!.PostButton(ButtonAction.TalkHold, held.Token);
            if (letGoAtOnce)
            {
                held.Cancel();
            }
        });
        PushLine("/botchat");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Equal(letGoAtOnce ? 0 : 1, _capture.Started);
        Assert.Equal(!letGoAtOnce, _chat.Requests[1][^1].Text.Contains(BotChat.UserName + ": hello", StringComparison.Ordinal));
        Assert.DoesNotContain(ChatScreen.HeardNothingNotice, output);
    }

    [Fact]
    public async Task MidiAction_Talk_InABotChat_WithVoiceOff_GivesTheHint_AndTheChatGoesOn()
    {
        BotChatFixture();
        MidiFixture(pane: false);
        _chat.EnqueueText("Hello ", "from ", "Neon.");
        _chat.EnqueueText("Hello from Ada.");
        _chat.EnqueueText("Neon ", "again");
        PushToTalkUnderTheFirstBot(() => _keys!.PostButton(ButtonAction.Talk), waits: false);
        PushLine("/botchat");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(ChatScreen.VoiceOffHint, output);
        Assert.Contains("Neon.", output);
        Assert.Equal(3, _chat.Requests.Count);
        Assert.Empty(_capture.Log);
    }

    [Fact]
    public async Task Midi_Learn_AnActionPicked_OrNamed_SavesIt()
    {
        var fake = MidiFixture(pane: true);
        GatedSteps(
            Now(Line("/midi learn")),
            Shown(MidiText.LearnWaiting, _ => Assert.True(SendWhenOpen(fake, MidiDown80))),
            Shown(MidiText.PickTitle(Fs80), input => { foreach (char c in "held") { input.Push(Keys.Char(c)); } }),
            Shown("Filter: held", input => input.Push(Keys.Enter)),
            Shown(MidiText.Bound(new MidiBinding(Fs80, ButtonAction.TalkHold)), input => input.Push(Keys.Escape)),
            Now(Line("/midi learn esc")),
            (() => Count(Output, MidiText.LearnWaiting) >= 1 && !_running!.PaneForTests.Dismissed && _running.PaneForTests.OverlayOpen, _ => Assert.True(SendWhenOpen(fake, MidiDown81))),
            Shown(MidiText.Bound(new MidiBinding(Fs81, ButtonAction.Esc)), Line("/midi list")),
            Shown(MidiText.ListLine(2, new MidiBinding(Fs81, ButtonAction.Esc)), Line("/exit")));

        string output = await RunAsync();

        Assert.Equal([new MidiBinding(Fs80, ButtonAction.TalkHold), new MidiBinding(Fs81, ButtonAction.Esc)], new MidiBindings(_settings.ProfileDirectory).Load().Bindings);
        Assert.Contains("→ Talk while held", output);
        Assert.Empty(_capture.Log);
    }

    /// <summary>Whether <paramref name="done"/> came true within ten seconds.</summary>
    private static async Task<bool> PolledAsync(Func<bool> done)
    {
        for (int i = 0; i < 2000 && !done(); i++)
        {
            await Task.Delay(5, CancellationToken.None);
        }

        return done();
    }
}

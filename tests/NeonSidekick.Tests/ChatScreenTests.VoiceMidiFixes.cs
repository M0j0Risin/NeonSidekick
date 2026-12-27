using System.Net;
using NeonSidekick.App;
using NeonSidekick.Midi;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// The last-10 review of 2026-12-26 on voice and MIDI: a talk pressed again in a <c>/botchat</c> (#5) or under a transcription (#101), a question no pedal
/// answers (#12), <c>/midi learn</c>'s result said once (#84) with the file's unusable entries kept (#97), and a page's listen that stalled while the page
/// was away (#85).
/// </summary>
public partial class ChatScreenTests
{
    /// <summary>#5: a tap let go, then a hold: the hold is listened to, though the first talk was still being waited for.</summary>
    [Fact]
    public async Task MidiAction_TalkHold_InABotChat_PressedAgain_ListensForTheNewPress()
    {
        BotChatFixture();
        MidiFixture(pane: false);
        VoiceOn();
        using var tapped = new CancellationTokenSource();
        using var held = new CancellationTokenSource();
        HearThen(held.Cancel);
        _chat.EnqueueText("Hello ", "from ", "Neon.");
        _chat.EnqueueText("Hello from Ada.");
        _chat.EnqueueText("Neon ", "again");
        PushToTalkUnderTheFirstBot(() =>
        {
            _keys!.PostButton(ButtonAction.TalkHold, tapped.Token);
            tapped.Cancel();
            _keys.PostButton(ButtonAction.TalkHold, held.Token);
        });
        PushLine("/botchat");
        PushLine("/exit");

        await RunAsync();

        Assert.Equal(1, _capture.Started);
        Assert.Contains(BotChat.UserName + ": hello", _chat.Requests[1][^1].Text, StringComparison.Ordinal);
    }

    /// <summary>#101: with the last phrase being transcribed a talk is said not to be heard; it did nothing, silently.</summary>
    [Theory]
    [InlineData(ButtonAction.Talk)]
    [InlineData(ButtonAction.TalkHold)]
    public async Task MidiAction_ATalkUnderTheTranscription_SaysItWaits(ButtonAction action)
    {
        MidiFixture(pane: true);
        VoiceOn();
        using var held = new CancellationTokenSource();
        HearThen(held.Cancel);
        _recognizer.OnTranscribe = async (_, _) =>
        {
            _keys!.PostButton(action);
            Assert.True(await PolledAsync(() => _keys.PendingCommands == 0));
            await PolledAsync(() => Output.Contains(MidiText.TalkWaits(false), StringComparison.Ordinal));
        };
        _chat.EnqueueText("Hi there.");
        GatedSteps(
            Now(Button(ButtonAction.TalkHold, held.Token)),
            Shown("Hi there.", Line("/exit")));

        string output = await RunAsync();

        Assert.Contains(MidiText.TalkWaits(false), output);
        Assert.Equal("hello", UserText(Assert.Single(_chat.Requests)));
        Assert.Equal(1, _capture.Started);
    }

    /// <summary>#101 in a <c>/botchat</c>: held again under the transcription, it is listened to next, before the next bot.</summary>
    [Fact]
    public async Task MidiAction_TalkHold_InABotChat_UnderTheTranscription_ListensNext()
    {
        BotChatFixture();
        MidiFixture(pane: false);
        VoiceOn();
        using var first = new CancellationTokenSource();
        using var second = new CancellationTokenSource();
        HearThen(() => (_capture.Started == 1 ? first : second).Cancel());
        _recognizer.OnTranscribe = async (_, _) =>
        {
            if (_capture.Started == 1)
            {
                _keys!.PostButton(ButtonAction.TalkHold, second.Token);
                Assert.True(await PolledAsync(() => _keys.PendingCommands == 0));
                await Task.Delay(50, CancellationToken.None);
            }
        };
        _chat.EnqueueText("Hello ", "from ", "Neon.");
        _chat.EnqueueText("Hello from Ada.");
        _chat.EnqueueText("Neon ", "again");
        PushToTalkUnderTheFirstBot(() => _keys!.PostButton(ButtonAction.TalkHold, first.Token));
        PushLine("/botchat");
        PushLine("/exit");

        await RunAsync();

        Assert.Equal(2, _capture.Started);
        Assert.Equal(2, Count(_chat.Requests[1][^1].Text, BotChat.UserName + ": hello"));
    }

    /// <summary>#12: every page that asks is one a pedal can't answer; a list with hotkeys of its own is not.</summary>
    [Fact]
    public void EveryQuestionPage_Asks_AndAListWithHotkeysDoesNot()
    {
        MenuPage[] asking =
        [
            RalphCheckpointMenu.Page("a step"),
            RalphCheckpointMenu.Page("a check", RalphAskKind.ByHand),
            CameraMenu.AllowPage("a photo?"),
            VaultInitMenu.Page(["a vault"]),
            new MenuPage("Sure?", SettingsMenu.ConfirmRows, SettingsMenu.ConfirmKeys) { Hotkeys = SettingsMenu.ConfirmHotkeys },
        ];

        Assert.All(asking, page => Assert.True(page.Asks, page.Title));
        Assert.False(new MenuPage("A list", ["one", "two"], "") { Hotkeys = new Dictionary<char, int> { ['n'] = 0, ['y'] = 1 } }.Asks);
    }

    /// <summary>#12 at the idle line: neither the Esc button nor a bound command answers the question; the keyboard's Esc still does.</summary>
    [Fact]
    public async Task MidiAction_Esc_AndACommand_LeaveAQuestionOpen()
    {
        MidiFixture(pane: true);
        _chat.EnqueueText("Hidden.");
        bool stayed = false;
        GatedSteps(
            Now(Line("/private")),
            Now(Line("a private line")),
            Shown("Hidden.", Line("/private off")),
            (() => _running!.PaneForTests.OverlayOpen, _ =>
            {
                _keys!.PostButton(ButtonAction.Esc);
                _keys.PostCommand("/echo the pedal spoke");
            }),
            (() => _keys!.PendingCommands == 0, input =>
            {
                stayed = _running!.PaneForTests.OverlayOpen && _running.PaneForTests.PedalOff;
                input.Push(Keys.Escape);
            }),
            (() => !_running!.PaneForTests.OverlayOpen, Line("/exit")));

        try
        {
            string output = await RunAsync();

            Assert.True(stayed);
            Assert.DoesNotContain("the pedal spoke", output);
            Assert.False(_running!.PaneForTests.PedalOff);
        }
        finally
        {
            EndPrivateMode();
        }
    }

    /// <summary>#84 and #97: a learn over a bound button says how it went once, and leaves the entries it never showed.</summary>
    [Fact]
    public async Task Midi_Learn_OverABoundButton_SaysItOnce_AndKeepsTheUnusableEntries()
    {
        var fake = MidiFixture(pane: true);
        string path = new MidiBindings(_settings.ProfileDirectory).FilePath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, """
            { "version": 1, "bindings": [
              { "device": "FS-4", "kind": "cc", "channel": 1, "number": 80, "command": "/tts" },
              { "device": "FS-4", "kind": "pitch", "channel": 1, "number": 81, "command": "/typo" } ] }
            """);
        string bound = MidiText.Bound(new MidiBinding(Fs80, "/tts toggle"));
        IReadOnlyList<(MenuPane.NoticeKind, string)>? left = null;
        GatedSteps(
            Now(Line("/midi learn /tts toggle")),
            Shown(MidiText.LearnWaiting, _ => Assert.True(SendWhenOpen(fake, MidiDown80))),
            (() => _running!.PaneForTests.PedalOff, input => input.Push(Keys.Down, Keys.Enter)),
            Shown(bound, input =>
            {
                left = [.. _running!.MenuPaneForTests.Status];
                PushLine(input, "/exit");
            }));

        await RunAsync();

        Assert.Empty(left!);
        var set = new MidiBindings(_settings.ProfileDirectory).Load();
        Assert.Equal([new MidiBinding(Fs80, "/tts toggle")], set.Bindings);
        Assert.Equal([MidiText.SkippedKind("pitch")], set.Skipped);
    }

    /// <summary>#85: the page's stream drops as its chunks stop, and comes back after the stall was judged: the listen still ends.</summary>
    [Fact]
    public async Task AStalledListen_WhosePageWasAwayThen_EndsOnceItIsBack()
    {
        WebVoiceOn();
        _recognizer.Text = "after the stall";
        _chat.EnqueueText("Heard you.");
        bool sent = false;
        var input = WhenIdle(
            _ =>
            {
                Assert.True(SpinWait.SpinUntil(() => Web.Snapshot().State.VoiceListen == "", TimeSpan.FromSeconds(20)), "the voice models never got ready");
                var voice = Web.Voice!;
                using (Web.Events.Subscribe(PhonePage, PhoneLoad))
                {
                    Assert.Equal(WebOutcome.Ok, voice.Start(new WebVoiceStart { Page = PhonePage, Listen = PhoneListen }, IPAddress.Loopback).Outcome);
                    Assert.Equal(WebOutcome.Ok, voice.Chunk(new WebVoiceChunk { Page = PhonePage, Listen = PhoneListen, Seq = 0, Pcm = Convert.ToBase64String(new byte[3200]) }, IPAddress.Loopback).Outcome);
                    Assert.True(SpinWait.SpinUntil(() => _vad.Fed > 0, TimeSpan.FromSeconds(10)), "the listen never started");
                }

                _time.Advance(TimeSpan.FromSeconds(3));   // judged with the page away
                Thread.Sleep(50);
                using var stream = Web.Events.Subscribe(PhonePage, PhoneLoad);
                _time.Advance(TimeSpan.FromSeconds(3));
                sent = SpinWait.SpinUntil(() => _recognizer.Received.Count == 1, TimeSpan.FromSeconds(5));
            },
            i => PushLine(i, "/exit"));

        await RunAsync(input);

        Assert.True(sent, "the listen never ended");
        Assert.Equal("after the stall", LastUser(_chat.Requests[0]));
    }
}

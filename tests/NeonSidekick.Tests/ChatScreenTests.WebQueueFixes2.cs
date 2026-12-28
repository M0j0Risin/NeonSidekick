using System.Net;
using NeonSidekick.App;
using NeonSidekick.Midi;
using NeonSidekick.Plans;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// The last-10 review of 2026-12-27 (b) on the queue: the header's pickers behind a canceled reply and under a loop (#8, #25), a saved prompt that
/// belongs to its profile (#1), the order a clear under a reply hands the page's messages back in (#43), a page's photo sent before a chat of bots (#68),
/// and a pedal learned over its twin's binding (#52).
/// </summary>
public partial class ChatScreenTests
{
    private static readonly WebPickerRequest TheLevel = new() { What = WebPickerRequest.Reasoning };

    /// <summary>#8: a picker tapped under a reply opens once it has stopped, whatever the cancel does to the messages, with no Resume banner; it works again after.</summary>
    [Theory]
    [InlineData("hold", false)]
    [InlineData("empty", false)]
    [InlineData("drain", false)]
    [InlineData("hold", true)]
    [InlineData("empty", true)]
    public async Task APicker_TappedUnderAReply_OpensOnceItIsStopped(string cancelMode, bool manual)
    {
        _settings.Update(d => { d.TtsOutput = false; d.WebUiCommands = true; d.LlmReasoning = "none"; d.QueueCancelMode = cancelMode; d.QueueMode = manual ? "manual" : "automatic"; });
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        _chat.EnqueueText("One. ", "Two.");
        WebReply first = default, again = default, model = default, last = default;
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (i == 1 && _chat.Requests.Count == 1)
            {
                first = Web.OpenPicker(TheLevel, IPAddress.Loopback);
                again = Web.OpenPicker(TheLevel, IPAddress.Loopback);
                model = Web.OpenPicker(new WebPickerRequest { What = WebPickerRequest.Model }, IPAddress.Loopback);
                Assert.Equal(WebOutcome.Ok, Web.Stop(null).Outcome);
                await Task.Delay(TimeSpan.FromSeconds(30), ct);
            }
        };
        var banners = new List<string?>();
        var levels = new Queue<string>(["high", "low"]);
        Action<ScriptedInput>[] typed = manual ? [Line("hi"), Line("/queue send")] : [Line("hi")];
        var input = WebSteps(
            ask =>
            {
                banners.Add(Web.Snapshot().State!.QueueHeld);
                return ItemId(ask, levels.Dequeue());
            },
            [.. typed, _ => last = Web.OpenPicker(TheLevel, IPAddress.Loopback), Line("/exit")]);

        await RunAsync(input);

        Assert.Equal((WebOutcome.Ok, WebOutcome.Ok), (first.Outcome, again.Outcome));
        Assert.Equal((WebOutcome.Conflict, WebUiText.ChordWaiting), (model.Outcome, model.Message));   // it was a quiet OK, and nothing opened
        Assert.Equal(WebOutcome.Ok, last.Outcome);
        Assert.Equal([null, null], banners);
        Assert.Equal("low", _settings.Current.LlmReasoning);
    }

    /// <summary>#25: a picker tapped while a Ralph loop runs is refused in words, and the loop goes on; it was read as the user's message and stopped it.</summary>
    [Fact]
    public async Task APicker_TappedUnderARalphLoop_IsRefused_AndTheLoopGoesOn()
    {
        RalphPlan();
        RalphFixture(Line("/plan ralph add-guide"), Yes, Line("/exit"));
        _settings.Update(d => d.WebUiCommands = true);
        WebReply tapped = default;
        _chat.BeforeUpdateOf = (request, update, _) =>
        {
            if (request == 0 && update == 0)
            {
                tapped = Web.OpenPicker(TheLevel, IPAddress.Loopback);
            }

            return Task.CompletedTask;
        };
        RalphPass("1");
        RalphPass("2");

        await RunAsync();

        Assert.Equal((WebOutcome.Conflict, WebUiText.ResumeNotUnderLoop), (tapped.Outcome, tapped.Message));
        Assert.Equal(4, _chat.Requests.Count);
        Assert.Contains("- [x] Two", RalphPlanText);
    }

    /// <summary>#1: a saved prompt sent from the page waits as its own line does, so a profile switch lets it go: it turned up in the next profile's box.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASavedPrompt_FromThePage_NeverComesBack_UnderAnotherProfile(bool switched)
    {
        ManualQueueFixture();
        WorkProfile();
        _settings.Update(d => d.WebUiCommands = true);
        WebEventHub.Subscription? page = null;
        int queued = -1;
        StepsWhenIdle(
            _ =>
            {
                page = Web.Events.Subscribe();
                SendFromPage("/prompts save tell me a joke");
            },
            _ => SendFromPage("/prompts 1"),
            i =>
            {
                queued = _running!.QueuedCount;
                PushLine(i, switched ? "/profile work" : "/queue clear");
            },
            Line("/exit"));

        await RunAsync();
        using var subscription = page!;

        Assert.Equal(1, queued);
        Assert.Equal(switched ? [] : [("dropped", "tell me a joke")], TextBacks(subscription));
    }

    /// <summary>#43: /clear typed under a reply hands back what waited in the PC's queue and in the page's in one order, the newest first; /undo leaves the page's to run.</summary>
    [Theory]
    [InlineData("/clear")]
    [InlineData("/new")]
    public async Task Manual_AClearUnderAReply_HandsThePagesMessagesBack_InTheirOrder(string command)
    {
        ManualQueueFixture();
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        _chat.EnqueueText("One. ", "Two.");
        WebEventHub.Subscription? page = null;
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (i == 1)
            {
                page = Web.Events.Subscribe();
                _running!.EnqueueForTests(new SubmittedLine("first", "first", [], "first") { FromWeb = true });
                SendFromPage("second");
                PushLine(Scripted(), command);
                await Task.Delay(TimeSpan.FromSeconds(30), ct);
            }
        };
        StepsWhenIdle(Line("hi"), Line("/queue send"), Line("/exit"));

        await RunAsync();
        using var subscription = page!;

        Assert.Equal([("dropped", "second"), ("dropped", "first")], TextBacks(subscription));
        Assert.Equal(0, _running!.QueuedCount);
    }

    /// <summary>The review of the fixes: /rewind left with Esc loses nothing that waits, the PC's nor the page's.</summary>
    [Fact]
    public async Task Manual_ARewindLeftWithEsc_KeepsWhatWaits()
    {
        ManualQueueFixture();
        _chat.EnqueueText("Zero.");
        _chat.EnqueueText("One. ", "Two.");
        WebEventHub.Subscription? page = null;
        var kept = (Pc: -1, Page: -1);
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (_chat.Requests.Count == 2 && i == 1)
            {
                page = Web.Events.Subscribe();
                _running!.EnqueueForTests(new SubmittedLine("first", "first", [], "first") { FromWeb = true });
                SendFromPage("second");
                PushLine(Scripted(), "/rewind");
                await Task.Delay(TimeSpan.FromSeconds(30), ct);
            }
        };
        StepsWhenIdle(Line("hi"), Line("/queue send"), Line("again"), Line("/queue send"), Key(Keys.Escape), i => { kept = (_running!.QueuedCount, Web.WaitingCount); PushLine(i, "/exit"); }, Line("/exit"));

        await RunAsync();
        using var subscription = page!;

        Assert.Equal(2, kept.Pc + kept.Page);
    }

    /// <summary>The review of the fixes: a private /clear under a reply gives the fresh private conversation none of the waiting message's photos.</summary>
    [Fact]
    public async Task Manual_APrivateClearUnderAReply_HandsNoPhotoOn()
    {
        ManualQueueFixture();
        _chat.EnqueueText("One. ", "Two.");
        WebEventHub.Subscription? page = null;
        int chips = -1;
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (i == 1)
            {
                page = Web.Events.Subscribe();
                Assert.Equal(WebOutcome.Ok, PhoneSend("look", PhoneUpload(ImageFixtures.ExifJpeg())).Outcome);
                PushLine(Scripted(), "/clear");
                await Task.Delay(TimeSpan.FromSeconds(30), ct);
            }
        };
        StepsWhenIdle(Line("/private"), Line("hi"), Line("/queue send"), i => { chips = Web.HeldCount; PushLine(i, "/exit"); }, Line("/exit"));
        try
        {
            await RunAsync();
            using var subscription = page!;

            Assert.Equal((0, 0), (chips, Web.WaitingCount));
            Assert.Empty(TextBacks(subscription));
        }
        finally
        {
            EndPrivateMode();
        }
    }

    /// <summary>#68: a photo sent from the page before a chat of bots waits for the model by itself; what the page says during the chat reaches the bots.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ABotChat_GoesPastAPagesPhoto_SentBeforeIt(bool during)
    {
        _webUiHost = _ => new RecordingHost();
        _settings.Update(d => { d.TtsOutput = false; d.WebUi = true; d.WebUiReach = "local"; });
        _chat.EnqueueText("One. ", "Two.");
        _chat.BeforeUpdate = (i, _) =>
        {
            if (i == 1)
            {
                if (!during)
                {
                    Assert.Equal(WebOutcome.Ok, PhoneSend("what is this", PhoneUpload(ImageFixtures.ExifJpeg())).Outcome);
                }

                _running!.PendForTests(new SubmittedLine("/botchat --turns 2 the best pizza", "/botchat --turns 2 the best pizza", [], "/botchat --turns 2 the best pizza"));
            }

            return Task.CompletedTask;
        };
        UnderTheFirstBot(before: 1, () =>
        {
            if (during)
            {
                Assert.Equal(WebOutcome.Ok, PhoneSend("what is this", PhoneUpload(ImageFixtures.ExifJpeg())).Outcome);
            }

            SendFromPage("and olives");
        });
        _chat.EnqueueText("A test card.");
        _chat.EnqueueText("Olives are fine.");
        StepsWhenIdle(Line("hi"), Line("/exit"));

        await RunAsync();

        int model = _chat.Requests.ToList().FindIndex(r => r[^1].Text.Contains("what is this", StringComparison.Ordinal));
        string told = string.Join("\n", _chat.Requests.Skip(1).Take(model - 1).SelectMany(r => r).Select(m => m.Text));
        Assert.DoesNotContain("what is this", told, StringComparison.Ordinal);
        Assert.Equal(!during, told.Contains("and olives", StringComparison.Ordinal));
    }

    /// <summary>#52: a press that would run a twin's binding asks before it is learned anew, and the yes replaces that one.</summary>
    [Fact]
    public async Task Midi_Learn_OnALoneInput_AsksAboutItsTwinsBinding_AndReplacesIt()
    {
        var fake = MidiFixture(pane: true);
        MidiBind(Fs80 with { Occurrence = 1 }, "/voice");
        GatedSteps(
            Now(Line("/midi learn /tts toggle")),
            Shown(MidiText.LearnWaiting, _ => Assert.True(SendWhenOpen(fake, MidiDown80))),
            Shown("Replace it?", input => input.Push(Keys.Char('y'), Keys.Enter)),
            Now(Line("/exit")));

        await RunAsync();

        Assert.Equal([new MidiBinding(Fs80, "/tts toggle")], new MidiBindings(_settings.ProfileDirectory).Load().Bindings);
    }
}

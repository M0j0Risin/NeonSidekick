using System.Net;
using NeonSidekick.App;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// A photo still uploading as the page's listen ends (2026-12-28, the last-10 review's #50): the message waits for it on the page's word, and goes
/// without it once the page has been away for <see cref="ChatScreen.VoiceGrace"/> or after <see cref="ChatScreen.ChipsWait"/>. A listen that only waits
/// leaves 🎤 to the other pages.
/// </summary>
public sealed partial class ChatScreenTests
{
    private const string OtherPage = "other-0123456789abcdef";

    /// <summary>The review of the fixes: the microphone is off, so a chat of bots goes on while the photo is awaited.</summary>
    [Fact]
    public async Task AChatOfBots_GoesOn_WhileAPhotoIsAwaited()
    {
        BotChatFixture();
        WebVoiceOn();
        _recognizer.Text = "what is this";
        for (int n = 0; n < 6; n++)
        {
            _chat.EnqueueText("Bot line " + n + ".");
        }

        bool heard = false, wentOn = false, late = false;
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (_chat.Requests.Count == 2 && i == 0 && !heard)
            {
                heard = true;
                await Task.Run(HearWithAPhotoOnItsWay, CancellationToken.None);
                _ = Task.Run(() =>
                {
                    if (!SpinWait.SpinUntil(() => wentOn, TimeSpan.FromSeconds(15)))
                    {
                        late = true;   // held: let go, or the chat never ends
                        Web.Voice!.End(new WebVoiceEnd { Page = PhonePage, Listen = PhoneListen, How = "cancel" }, IPAddress.Loopback);
                    }
                }, CancellationToken.None);
            }
            else if (_chat.Requests.Count > 2 && !wentOn)
            {
                wentOn = true;
                Web.Voice!.End(new WebVoiceEnd { Page = PhonePage, Listen = PhoneListen, How = "cancel" }, IPAddress.Loopback);
            }
        };
        WebEventHub.Subscription? stream = null;
        var input = WhenIdle(
            i =>
            {
                stream = Web.Events.Subscribe(PhonePage, PhoneLoad);
                Assert.True(SpinWait.SpinUntil(() => Web.Snapshot().State.VoiceListen == "", TimeSpan.FromSeconds(20)), "the voice models never got ready");
                PushLine(i, "/botchat --turns 4 the best pizza");
            },
            i => PushLine(i, "/exit"));

        await RunAsync(input);
        stream?.Dispose();

        Assert.Equal((true, true, false), (heard, wentOn, late));
    }

    /// <summary>The phone's listen run to its wait: it heard what it will send, and its page has said one more photo is on its way.</summary>
    private void HearWithAPhotoOnItsWay()
    {
        Assert.True(SpinWait.SpinUntil(() => Web.Snapshot().State.VoiceListen == "", TimeSpan.FromSeconds(20)), "the voice models never got ready");
        _vad.EndAfterBuffers = 1;   // silence ends it, with no second tap
        Assert.Equal(WebOutcome.Ok, Web.Voice!.Start(new WebVoiceStart { Page = PhonePage, Listen = PhoneListen, Attachments = [] }, IPAddress.Loopback).Outcome);
        Assert.Equal(WebOutcome.Ok, Web.Voice!.Chunk(new WebVoiceChunk
        {
            Page = PhonePage, Listen = PhoneListen, Seq = 0, Pcm = Convert.ToBase64String(new byte[3200]), Attachments = [], Settling = true,
        }, IPAddress.Loopback).Outcome);
        Assert.True(SpinWait.SpinUntil(() => _recognizer.Received.Count > 0, TimeSpan.FromSeconds(20)), "nothing was transcribed");
        Thread.Sleep(300);
    }

    /// <summary>What the phone's stream has said of its listen so far, until <paramref name="phase"/> comes.</summary>
    private static WebVoicePhase PhaseOn(WebEventHub.Subscription stream, string phase)
    {
        var seen = new List<WebEvent>();
        Assert.True(SpinWait.SpinUntil(() =>
        {
            while (stream.Reader.TryRead(out var item))
            {
                seen.Add(item);
            }

            return VoicePhasesOf(seen).Any(p => p.Phase == phase);
        }, TimeSpan.FromSeconds(20)), "no " + phase + ": " + string.Join(", ", VoicePhasesOf(seen).Select(p => p.Phase)));
        return VoicePhasesOf(seen).Last();
    }

    [Fact]
    public async Task APhotoStillUploading_GoesWithWhatWasSaid()
    {
        WebVoiceOn();
        _recognizer.Text = "what is this";
        _chat.EnqueueText("A photo.");
        WebVoicePhase? end = null;
        string? busy = null;
        WebOutcome other = default;
        int left = -1;
        var input = WhenIdle(
            _ =>
            {
                using var stream = Web.Events.Subscribe(PhonePage, PhoneLoad);
                using var elsewhere = Web.Events.Subscribe(OtherPage, "load-9876543210fedcba");
                HearWithAPhotoOnItsWay();
                Assert.Equal(0, Web.WaitingCount);   // it waits

                busy = Web.Voice!.Start(new WebVoiceStart { Page = PhonePage, Listen = "again-0123456789abcdef" }, IPAddress.Loopback).Message;
                other = Web.Voice!.Start(new WebVoiceStart { Page = OtherPage, Listen = "theirs-0123456789abcde" }, IPAddress.Loopback).Outcome;
                Web.Voice!.End(new WebVoiceEnd { Page = OtherPage, Listen = "theirs-0123456789abcde", How = "cancel" }, IPAddress.Loopback);

                var chip = Web.Attach(PhonePage, ImageFixtures.ExifJpeg(), Web.AttachEpoch, IPAddress.Loopback).Chip!;
                Assert.Equal(WebOutcome.Ok, Web.Voice!.End(new WebVoiceEnd { Page = PhonePage, Listen = PhoneListen, How = "chips", Attachments = [chip.Id] }, IPAddress.Loopback).Outcome);
                end = PhaseOn(stream, "sent");
                left = Web.ChipsOf(PhonePage).Count;
            },
            i => PushLine(i, "/exit"));

        await RunAsync(input);

        Assert.Equal((null, 0), (end!.Detail, left));   // it went along: nothing left off, and none held anymore
        Assert.Equal((WebUiText.VoiceBusy, WebOutcome.Ok), (busy, other));
        Assert.Contains("what is this", LastUser(_chat.Requests[0]), StringComparison.Ordinal);
        Assert.Single(_chat.Requests[0][^1].Contents.OfType<Microsoft.Extensions.AI.DataContent>());
    }

    /// <summary>
    /// A reply that begins while the page's listen only waits for its photo (2026-12-30, the last-15 review's #13): nothing records any more, so its voice isn't
    /// held. A page that never plays it is given up on, as ever; held, it was owed for good, and the turn's voice with it.
    /// </summary>
    [Fact]
    public async Task AReplyDuringTheWaitForAPhoto_SpeaksUnheld()
    {
        WebVoiceOn();
        _recognizer.Text = "what is this";
        _chat.EnqueueText("One.");
        var seen = new List<WebEvent>();
        var input = WebSteps(
            _ =>
            {
                WaitSpeakReady();
                _phoneStream = Web.Events.Subscribe(PhonePage, PhoneLoad);
                HearWithAPhotoOnItsWay();
                SendFromPhone("hi", speak: true);
            },
            i =>
            {
                Assert.True(SpinWait.SpinUntil(() =>
                {
                    _time.Advance(TimeSpan.FromMilliseconds(50));
                    DrainInto(_phoneStream!, seen);
                    return ClipsOf(seen).Count > 0;
                }, TimeSpan.FromSeconds(20)), "no clip reached the page");
                _time.Advance(WebAudioPlayback.SilentAfter + TimeSpan.FromSeconds(1));
                Assert.True(SpinWait.SpinUntil(() => Web.Snapshot(PhonePage).Speaking is null, TimeSpan.FromSeconds(10)), "the voice is still held");
                Web.Voice!.End(new WebVoiceEnd { Page = PhonePage, Listen = PhoneListen, How = "cancel" }, IPAddress.Loopback);
                PushLine(i, "/exit");
            });

        await RunAsync(input);
        _phoneStream?.Dispose();
    }

    [Theory]
    [InlineData(true)]    // the phone went out of reach
    [InlineData(false)]   // an upload that never lands
    public async Task AWaitForAPhoto_Ends_AndTheWordsGoWithoutIt(bool away)
    {
        WebVoiceOn();
        _recognizer.Text = "what is this";
        _chat.EnqueueText("Which photo?");
        var input = WhenIdle(
            _ =>
            {
                using var stream = Web.Events.Subscribe(PhonePage, PhoneLoad);
                HearWithAPhotoOnItsWay();
                Assert.Equal(0, Web.WaitingCount);
                if (away)
                {
                    stream.Dispose();
                }

                _time.Advance(away ? ChatScreen.VoiceGrace : ChatScreen.ChipsWait);
                Assert.True(SpinWait.SpinUntil(() => Web.WaitingCount > 0, TimeSpan.FromSeconds(10)), "the words never went");
            },
            i => PushLine(i, "/exit"));

        await RunAsync(input);

        Assert.Equal("what is this", LastUser(_chat.Requests[0]));
    }

    [Fact]
    public async Task ACancelDuringTheWaitForAPhoto_SendsNothing()
    {
        WebVoiceOn();
        _recognizer.Text = "never mind";
        WebVoicePhase? end = null;
        var input = WhenIdle(
            i =>
            {
                using var stream = Web.Events.Subscribe(PhonePage, PhoneLoad);
                HearWithAPhotoOnItsWay();
                Web.Voice!.End(new WebVoiceEnd { Page = PhonePage, Listen = PhoneListen, How = "cancel" }, IPAddress.Loopback);
                end = PhaseOn(stream, "canceled");
                PushLine(i, "/exit");
            });

        await RunAsync(input);

        Assert.Equal("canceled", end!.Phase);
        Assert.Empty(_chat.Requests);
    }
}

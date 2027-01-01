using System.Net;
using NeonSidekick.App;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// The last-10 review of 2026-12-26 on the queue: what a cancel holds under <c>Queue mode</c> manual (#1), what a <c>/botchat</c> takes from the queue
/// (#2, #17, #20), a draft queued (#19), an attach read on the chat line (#18), the page's cap (#22), the order texts go back in (#7), and a private
/// conversation's end, which hands nothing back and lets the uploads go (#16, #34).
/// </summary>
public partial class ChatScreenTests
{
    /// <summary>#1: a reply canceled under manual and hold sets apart what would not join the queue; it went at once.</summary>
    [Fact]
    public async Task Manual_Hold_APagesCommand_BehindACanceledReply_WaitsForResume()
    {
        ManualQueueFixture();
        _settings.Update(d => { d.QueueCancelMode = "hold"; d.WebUiCommands = true; d.MemoryMode = "read-write"; });
        _chat.EnqueueText("One. ", "Two.");
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (i == 1)
            {
                SendFromPage("/memory read-only");
                SendFromPage("a message");
                Assert.Equal(WebOutcome.Ok, Web.Stop(null).Outcome);
                await Task.Delay(TimeSpan.FromSeconds(30), ct);
            }
        };
        string? mode = null, banner = null;
        WebReply resumed = default;
        StepsWhenIdle(
            Line("hi"),
            Line("/queue send"),
            _ =>
            {
                mode = _settings.Current.MemoryMode;
                banner = Web.Snapshot().State!.QueueHeld;
                resumed = Web.ResumeQueue(IPAddress.Loopback);
            },
            Line("/exit"));

        await RunAsync();

        Assert.Equal("read-write", mode);
        Assert.Equal(WebUiText.QueueHeld, banner);
        Assert.Equal(WebOutcome.Ok, resumed.Outcome);
        Assert.Equal("read-only", _settings.Current.MemoryMode);
        Assert.Equal(1, _running!.QueuedCount);   // the message joined the queue all the same
        Assert.Single(_chat.Requests);
    }

    /// <summary>#22: the messages waiting in the PC's queue never keep a command or a spoken message from going.</summary>
    [Fact]
    public async Task Manual_AFullQueue_StillTakesACommand()
    {
        ManualQueueFixture();
        _settings.Update(d => { d.WebUiCommands = true; d.MemoryMode = "read-write"; });
        WebReply over = default, command = default;
        StepsWhenIdle(
            _ =>
            {
                for (int i = 0; i < WebUiSession.MaxWaiting; i++)
                {
                    _running!.EnqueueForTests(new SubmittedLine("m", "m", [], "m") { FromWeb = true });
                }

                over = Web.Send(new WebSendRequest { Text = "one more" }, null);
                command = Web.Send(new WebSendRequest { Text = "/memory read-only" }, null);
                Web.Nudge!.Invoke();
            },
            Line("/exit"));

        await RunAsync();

        Assert.Equal((WebOutcome.TooMany, WebOutcome.Ok), (over.Outcome, command.Outcome));
        Assert.Equal("read-only", _settings.Current.MemoryMode);
    }

    /// <summary>#7 and #16: a clear hands the queued messages back the newest first, to a connected page or the next one to connect.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Manual_AClear_HandsTheMessagesBack_TheNewestFirst(bool connected)
    {
        ManualQueueFixture();
        WebEventHub.Subscription? page = null;
        IReadOnlyList<string>? kept = null;
        StepsWhenIdle(
            _ =>
            {
                page = connected ? Web.Events.Subscribe() : null;
                SendFromPage("first");
            },
            _ => SendFromPage("second"),
            Line("/clear"),
            i =>
            {
                kept = Web.Snapshot().Drafts;
                PushLine(i, "/exit");
            });

        await RunAsync();
        using var subscription = page;

        if (connected)
        {
            Assert.Equal([("dropped", "second"), ("dropped", "first")], TextBacks(subscription!));
            Assert.Null(kept);
        }
        else
        {
            Assert.Equal(["second", "first"], kept);
        }
    }

    /// <summary>#16 and #34: a private conversation's messages never come back after it, nor its uploads; /clear's fresh private one keeps the uploads.</summary>
    [Theory]
    [InlineData("/private off", true)]
    [InlineData("/private off", false)]
    [InlineData("/clear", true)]
    [InlineData("/clear", false)]
    public async Task APrivateEnd_HandsNothingBack_AndLetsTheUploadsGo(string end, bool connected)
    {
        ManualQueueFixture();
        WebEventHub.Subscription? page = null;
        IReadOnlyList<string>? kept = null;
        int held = -1, heldAfter = -1;
        StepsWhenIdle(
            Line("/private"),
            _ =>
            {
                page = connected ? Web.Events.Subscribe() : null;
                PhoneUpload(PhonePdf());
                held = Web.HeldCount;
                SendFromPage("a private word");
            },
            i =>
            {
                PushLine(i, end);
                if (end == "/private off")
                {
                    i.Push(Keys.Down, Keys.Enter);
                }
            },
            i =>
            {
                kept = Web.Snapshot().Drafts;
                heldAfter = Web.HeldCount;
                PushLine(i, "/exit");
            });

        try
        {
            string output = await RunAsync();
            using var subscription = page;

            Assert.Equal((1, end == "/clear" ? 1 : 0), (held, heldAfter));
            Assert.Null(kept);
            Assert.True(!connected || TextBacks(subscription!).Count == 0);
            Assert.Equal(0, _running!.QueuedCount);
            Assert.Contains(ChatScreen.QueueDroppedNotice(1), output);
        }
        finally
        {
            EndPrivateMode();
        }
    }

    /// <summary>#16: what a page away from its stream said in a private conversation is not waiting for it once that has ended, a new private one begun or not.</summary>
    [Theory]
    [InlineData("/private off")]
    [InlineData("/clear")]
    [InlineData(null)]
    public async Task WhatAnAwayPageSaid_IsGoneWithItsPrivateConversation(string? end)
    {
        WebVoiceOn(destination: "draft");
        _recognizer.Text = "a private word";
        WebHeard? heard = null;
        List<Action<ScriptedInput>> steps =
        [
            Line("/private"),
            i =>
            {
                Assert.True(SpinWait.SpinUntil(() => Web.Snapshot().State.VoiceListen == "", TimeSpan.FromSeconds(20)), "the voice models never got ready");
                _vad.EndAfterBuffers = 1;
                using (Web.Events.Subscribe(PhonePage, PhoneLoad))
                {
                    Assert.Equal(WebOutcome.Ok, Web.Voice!.Start(new WebVoiceStart { Page = PhonePage, Listen = PhoneListen }, IPAddress.Loopback).Outcome);
                }

                Assert.Equal(WebOutcome.Ok, Web.Voice!.Chunk(new WebVoiceChunk { Page = PhonePage, Listen = PhoneListen, Seq = 0, Pcm = Convert.ToBase64String(new byte[3200]) }, IPAddress.Loopback).Outcome);
                Assert.True(SpinWait.SpinUntil(() => _recognizer.Received.Count == 1 && Web.Snapshot().State.VoiceListen == "", TimeSpan.FromSeconds(20)), "the listen never ended");
                Thread.Sleep(100);   // the text is held just after
                PushLine(i, end ?? "/exit");
                if (end == "/private off")
                {
                    i.Push(Keys.Down, Keys.Enter);
                }
                else if (end is null)
                {
                    heard = Web.Snapshot(PhonePage).Heard;
                }
            },
        ];
        if (end is not null)
        {
            steps.Add(i =>
            {
                heard = Web.Snapshot(PhonePage).Heard;
                PushLine(i, "/exit");
            });
        }

        StepsWhenIdle([.. steps]);
        try
        {
            await RunAsync();

            Assert.Equal(end is null ? "a private word" : null, heard?.Text);
        }
        finally
        {
            EndPrivateMode();
        }
    }

    /// <summary>
    /// #20, #17 and #2: under manual a chat of bots takes only what was queued since it began, a message sent as one whatever it reads, and stops at a
    /// page's photo, which waits with the page's lines behind it.
    /// </summary>
    [Fact]
    public async Task Manual_ABotChat_TakesOnlyWhatWasQueuedSince_AndStopsAtAPhoto()
    {
        BotChatFixture();
        ManualQueueFixture();
        _chat.EnqueueText("Hello from Neon.");
        _chat.EnqueueText("Hello from Ada.");
        _chat.BeforeUpdate = (i, _) =>
        {
            if (_chat.Requests.Count == 1 && i == 0)
            {
                _running!.EnqueueForTests(new SubmittedLine("/etc/hosts looks wrong", "/etc/hosts looks wrong", [], "/etc/hosts looks wrong") { FromWeb = true, AsText = true });
                var photo = new WebHeldAttachment("photo-0123456789ab", WebAttachKind.Pdf, PhonePdf(), null, null, AttachingPage);
                _running.EnqueueForTests(new SubmittedLine("the photo", "the photo", [], "the photo") { FromWeb = true, WebAttachments = [photo] });
                _running.EnqueueForTests(new SubmittedLine("behind the photo", "behind the photo", [], "behind the photo") { FromWeb = true });
            }

            return Task.CompletedTask;
        };
        int left = -1;
        StepsWhenIdle(
            Line("waits for its send"),
            Line("/botchat --turns 2 the best pizza"),
            i =>
            {
                left = _running!.QueuedCount;
                PushLine(i, "/exit");
            });

        await RunAsync();

        string told = string.Join("\n", _chat.Requests.SelectMany(r => r).Select(m => m.Text));
        Assert.Contains("/etc/hosts looks wrong", told, StringComparison.Ordinal);
        Assert.DoesNotContain("waits for its send", told, StringComparison.Ordinal);
        Assert.DoesNotContain("the photo", told, StringComparison.Ordinal);
        Assert.Equal(3, left);
    }

    /// <summary>
    /// #19: a draft queued under manual is still a message when it is sent, whatever it reads; the line typed after it is its own, a command run as one
    /// (it was taken for a draft too, and queued).
    /// </summary>
    [Fact]
    public async Task Manual_ADraftThatReadsLikeACommand_IsSentAsAMessage()
    {
        ManualQueueFixture();
        _chat.EnqueueText("That lists the commands.");
        _editDraft = (path, _, _) => { File.WriteAllText(path, "/help"); return Task.CompletedTask; };
        StepsWhenIdle(Line("/draft"), Line("/queue send"), Line("/exit"));

        await RunAsync();

        Assert.Equal("/help", UserText(Assert.Single(_chat.Requests)));
    }

    /// <summary>#18: a picture attached to the idle line, and what is typed after it, outlive a read something else ended.</summary>
    [WindowsFact]
    public async Task AnAttachedPicture_StaysOnTheLine_WhenSomethingElseEndsTheRead()
    {
        _settings.Update(d => d.TtsOutput = false);
        string files = Path.Combine(_settings.ProfileDirectory, Files.WorkingDirectory.DefaultFolderName);
        Directory.CreateDirectory(files);
        string picture = Path.Combine(files, "square.bmp");
        File.WriteAllBytes(picture, SmokeChecks.SolidBmp(4, 4));
        _chat.EnqueueText("A square.");
        StepsWhenIdle(
            _ => _running!.AttachPicture(picture),
            i =>
            {
                foreach (char c in "what is")
                {
                    i.Push(Keys.Char(c));
                }
            },
            _ => Web.Notice("(something from the page)"),
            Line(" this?"),
            Line("/exit"));

        await RunAsync();

        Assert.StartsWith(PasteBlocks.FileLabel(1, picture) + " what is this?", UserText(Assert.Single(_chat.Requests)));
    }

    // ── The last-10 review of 2026-12-27 ──

    /// <summary>Two bots, two turns: the first bot's reply runs <paramref name="under"/> as it begins, after <paramref name="before"/> earlier requests.</summary>
    private void UnderTheFirstBot(int before, Action under)
    {
        BotChatFixture();
        _chat.EnqueueText("Hello from Neon.");
        _chat.EnqueueText("Hello from Ada.");
        var earlier = _chat.BeforeUpdate;
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (_chat.Requests.Count == before + 1 && i == 0)
            {
                under();
            }
            else if (_chat.Requests.Count <= before && earlier is not null)
            {
                await earlier(i, ct);
            }
        };
    }

    private string ToldTheBots(int before) =>
        string.Join("\n", _chat.Requests.Skip(before).SelectMany(r => r).Select(m => m.Text));

    private void EnqueueTyped(string text) => _running!.EnqueueForTests(new SubmittedLine(text, text, [], text));

    /// <summary>
    /// #11: a reply canceled with nothing waiting holds nothing, so what is typed under a later chat of bots reaches them; with a line held, that one
    /// stays held and the new one still joins.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Hold_AfterACanceledReply_ABotChat_StillTakesWhatIsTypedUnderIt(bool waiting)
    {
        _webUiHost = _ => new RecordingHost();
        _settings.Update(d => { d.TtsOutput = false; d.WebUi = true; d.WebUiReach = "local"; d.QueueCancelMode = "hold"; });
        _chat.EnqueueText("One. ", "Two.");
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (i == 1)
            {
                if (waiting)
                {
                    EnqueueTyped("waited behind the reply");
                }

                Assert.Equal(WebOutcome.Ok, Web.Stop(null).Outcome);
                await Task.Delay(TimeSpan.FromSeconds(30), ct);
            }
        };
        UnderTheFirstBot(before: 1, () => EnqueueTyped("what about anchovies"));
        int left = -1;
        StepsWhenIdle(
            Line("hi"),
            Line("/botchat --turns 2 the best pizza"),
            i =>
            {
                left = _running!.QueuedCount;
                PushLine(i, "/exit");
            });

        await RunAsync();

        string told = ToldTheBots(1);
        Assert.Contains("what about anchovies", told, StringComparison.Ordinal);
        Assert.DoesNotContain("waited behind the reply", told, StringComparison.Ordinal);
        Assert.Equal(waiting ? 1 : 0, left);
    }

    /// <summary>#22: a line of the PC's with a picture waits for the model, with what is behind it: the bots got its words alone and the picture was gone.</summary>
    [Fact]
    public async Task ABotChat_StopsAtAPicture_OfThePcs()
    {
        ManualQueueFixture();
        UnderTheFirstBot(before: 0, () =>
        {
            EnqueueTyped("before the picture");
            _running!.EnqueueForTests(new SubmittedLine("what is this", "what is this", [new Files.ImageAttachment("a.png", [1, 2, 3], Files.ImageFile.Png, 1, 1)], "what is this"));
            EnqueueTyped("behind the picture");
        });
        int left = -1;
        StepsWhenIdle(
            Line("/botchat --turns 2 the best pizza"),
            i =>
            {
                left = _running!.QueuedCount;
                PushLine(i, "/exit");
            });

        await RunAsync();

        string told = ToldTheBots(0);
        Assert.Contains("before the picture", told, StringComparison.Ordinal);
        Assert.DoesNotContain("what is this", told, StringComparison.Ordinal);
        Assert.DoesNotContain("behind the picture", told, StringComparison.Ordinal);
        Assert.Equal(2, left);
    }

    /// <summary>One sent before the chat of bots began was never theirs (the fixes' own review): it waits by itself, what is typed to them goes past it.</summary>
    [Fact]
    public async Task ABotChat_GoesPastAPicture_QueuedBeforeIt()
    {
        _webUiHost = _ => new RecordingHost();
        _settings.Update(d => { d.TtsOutput = false; d.WebUi = true; d.WebUiReach = "local"; });
        _chat.EnqueueText("One. ", "Two.");
        _chat.BeforeUpdate = (i, _) =>
        {
            if (i == 1)
            {
                _running!.EnqueueForTests(new SubmittedLine("what is this", "what is this", [new Files.ImageAttachment("a.png", [1, 2, 3], Files.ImageFile.Png, 1, 1)], "what is this"));
                _running!.PendForTests(new SubmittedLine("/botchat --turns 2 the best pizza", "/botchat --turns 2 the best pizza", [], "/botchat --turns 2 the best pizza"));
            }

            return Task.CompletedTask;
        };
        UnderTheFirstBot(before: 1, () =>
        {
            EnqueueTyped("what about anchovies");
            SendFromPage("and olives");
        });
        StepsWhenIdle(Line("hi"), Line("/exit"));

        await RunAsync();

        int model = _chat.Requests.ToList().FindIndex(r => r[^1].Text.Contains("what is this", StringComparison.Ordinal));
        string told = string.Join("\n", _chat.Requests.Skip(1).Take(model - 1).SelectMany(r => r).Select(m => m.Text));
        Assert.Contains("what about anchovies", told, StringComparison.Ordinal);
        Assert.Contains("and olives", told, StringComparison.Ordinal);
        Assert.DoesNotContain("what is this", told, StringComparison.Ordinal);
    }

    /// <summary>A message moved below such a picture in /queue (2027-01-01) still reaches the bots: the take goes by place, not by the queue's numbers.</summary>
    [Fact]
    public async Task ABotChat_TakesAMessageMovedBelowAPicture()
    {
        _settings.Update(d => d.TtsOutput = false);
        _chat.EnqueueText("One. ", "Two.");
        _chat.BeforeUpdate = (i, _) =>
        {
            if (i == 1)
            {
                EnqueueTyped("typed first");
                _running!.EnqueueForTests(new SubmittedLine("what is this", "what is this", [new Files.ImageAttachment("a.png", [1, 2, 3], Files.ImageFile.Png, 1, 1)], "what is this"));
                _running!.MoveQueuedForTests(0, 1);
                _running!.PendForTests(new SubmittedLine("/botchat --turns 2 the best pizza", "/botchat --turns 2 the best pizza", [], "/botchat --turns 2 the best pizza"));
            }

            return Task.CompletedTask;
        };
        UnderTheFirstBot(before: 1, () => { });
        StepsWhenIdle(Line("hi"), Line("/exit"));

        await RunAsync();

        int model = _chat.Requests.ToList().FindIndex(r => r[^1].Text.Contains("what is this", StringComparison.Ordinal));
        Assert.Contains("typed first", string.Join("\n", _chat.Requests.Skip(1).Take(model - 1).SelectMany(r => r).Select(m => m.Text)), StringComparison.Ordinal);
    }

    /// <summary>
    /// #28: under manual a page's message that waited behind the reply before a chat of bots joins the PC's queue, as at the idle line; one sent during
    /// the chat reaches the bots, and a command waits where it was.
    /// </summary>
    [Fact]
    public async Task Manual_ABotChat_RightAfterAReply_LeavesThePagesMessagesForTheModel()
    {
        ManualQueueFixture();
        _settings.Update(d => { d.WebUiCommands = true; d.MemoryMode = "read-write"; });
        _chat.EnqueueText("One. ", "Two.");
        _chat.BeforeUpdate = (i, _) =>
        {
            if (i == 1)
            {
                SendFromPage("/memory read-only");
                SendFromPage("summarize the report");
                _running!.PendForTests(new SubmittedLine("/botchat --turns 2 the best pizza", "/botchat --turns 2 the best pizza", [], "/botchat --turns 2 the best pizza"));
            }

            return Task.CompletedTask;
        };
        UnderTheFirstBot(before: 1, () => SendFromPage("more cheese please"));
        IReadOnlyList<WebQueuePcLine>? left = null;
        StepsWhenIdle(
            Line("hi"),
            Line("/queue send"),
            i =>
            {
                left = Web.Queue()!.Pc;
                PushLine(i, "/exit");
            });

        await RunAsync();

        string told = ToldTheBots(1);
        Assert.Contains("more cheese please", told, StringComparison.Ordinal);
        Assert.DoesNotContain("summarize the report", told, StringComparison.Ordinal);
        Assert.Equal(("summarize the report", true), (Assert.Single(left!).Label, left![0].FromPage));
        Assert.Equal("read-only", _settings.Current.MemoryMode);
    }

    /// <summary>#4: a phone still listening as its private conversation ends is canceled; what it heard was sent into the next, saved one.</summary>
    [Fact]
    public async Task APrivateEnd_CancelsAPhonesListen()
    {
        WebVoiceOn();
        _recognizer.Text = "a private word";
        _chat.EnqueueText("Heard you.");
        WebEventHub.Subscription? stream = null;
        WebReply finished = default;
        StepsWhenIdle(
            Line("/private"),
            i =>
            {
                Assert.True(SpinWait.SpinUntil(() => Web.Snapshot().State.VoiceListen == "", TimeSpan.FromSeconds(20)), "the voice models never got ready");
                _vad.EndAfterBuffers = int.MaxValue;
                stream = Web.Events.Subscribe(PhonePage, PhoneLoad);
                Assert.Equal(WebOutcome.Ok, Web.Voice!.Start(new WebVoiceStart { Page = PhonePage, Listen = PhoneListen }, IPAddress.Loopback).Outcome);
                Assert.Equal(WebOutcome.Ok, Web.Voice!.Chunk(new WebVoiceChunk { Page = PhonePage, Listen = PhoneListen, Seq = 0, Pcm = Convert.ToBase64String(new byte[3200]) }, IPAddress.Loopback).Outcome);
                Assert.True(SpinWait.SpinUntil(() => _vad.Fed > 0, TimeSpan.FromSeconds(10)), "the listen never started");
                PushLine(i, "/private off");
                i.Push(Keys.Down, Keys.Enter);
            },
            i =>
            {
                finished = Web.Voice!.End(new WebVoiceEnd { Page = PhonePage, Listen = PhoneListen, How = "finish" }, IPAddress.Loopback);
                SpinWait.SpinUntil(() => Web.LinesReady, TimeSpan.FromMilliseconds(500));
                PushLine(i, "/exit");
            });

        try
        {
            await RunAsync();
            using var subscription = stream!;
            List<WebEvent> seen = [];
            while (subscription.Reader.TryRead(out var item))
            {
                seen.Add(item);
            }

            Assert.Equal("canceled", VoicePhasesOf(seen)[^1].Phase);
            Assert.Empty(_recognizer.Received);
            Assert.Empty(_chat.Requests);
        }
        finally
        {
            EndPrivateMode();
        }
    }
}

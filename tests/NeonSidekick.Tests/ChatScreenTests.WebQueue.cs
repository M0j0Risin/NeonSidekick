using NeonSidekick.App;
using NeonSidekick.Audits;
using NeonSidekick.Settings;
using NeonSidekick.UI;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// The 🗂️ sheet's Queue tab (a 📣 sheet's from 2026-11-21 to 2026-12-26) on the screen (2026-11-16, plan lucid-roaming-lantern #42): the view lists the PC's queue and the page's lines;
/// a ✕ takes a PC line out (a stale label refused) with the PC's notice, or a page line back to the page's draft; ➤ Send now sends the front
/// PC line from the idle line (refused when the queue sends itself); a mode set from the page is saved with the settings row's notice; the
/// page's messages wait for a send under manual too (2026-12-26), its commands and spoken ones go; the queue tag moves with each change.
/// </summary>
public partial class ChatScreenTests
{
    [Fact]
    public async Task TheQueueTab_ListsThePcsLines_AndRemovesOne_ButNeverTwice()
    {
        ManualQueueFixture();
        WebQueueView? before = null;
        WebReply stale = default, removed = default;
        string? tag = null;
        StepsWhenIdle(
            Line("first"),
            Line("second"),
            _ =>
            {
                before = Web.Queue();
                tag = Web.Snapshot().State!.QueueTag;
                removed = Web.RemoveQueued(new WebQueueRemoveRequest(before!.Pc[0].Id), null);
                stale = Web.RemoveQueued(new WebQueueRemoveRequest(before.Pc[0].Id), null);
            },
            Line("/exit"));

        string output = await RunAsync();

        Assert.Equal([new WebQueuePcLine(1, "first", 0), new WebQueuePcLine(2, "second", 0)], before!.Pc);
        Assert.Equal(("manual", true), (before.Mode, before.SendOffered));
        Assert.Equal((WebOutcome.Conflict, WebUiText.LineGone), (stale.Outcome, stale.Message));
        Assert.Equal(WebOutcome.Ok, removed.Outcome);
        Assert.Equal(1, _running!.QueuedCount);
        Assert.NotEqual(tag, Web.Snapshot().State!.QueueTag);
        Assert.Contains(QueueMenu.RemovedNotice("first"), output);
        Assert.Empty(_chat.Requests);
    }

    [Fact]
    public async Task TheQueueTabsSendNow_SendsTheFrontPcLine_FromTheIdleLine()
    {
        ManualQueueFixture();
        _chat.EnqueueText("First.");
        WebReply sent = default;
        StepsWhenIdle(
            Line("first"),
            Line("second"),
            _ => sent = Web.SendQueued(null),
            Line("/exit"));

        await RunAsync();

        Assert.Equal((WebOutcome.Ok, null), (sent.Outcome, sent.Message));
        Assert.Single(_chat.Requests);
        Assert.Equal("first", UserText(_chat.Requests[0]));
        Assert.Equal(1, _running!.QueuedCount);   // second waits for the next send
    }

    [Fact]
    public async Task TheQueueTabsSendNow_IsRefused_WhenNothingWaits_OrTheQueueSendsItself()
    {
        _settings.Update(d => d.TtsOutput = false);
        WebReply empty = default;
        WebQueueView? view = null;
        StepsWhenIdle(
            i =>
            {
                empty = Web.SendQueued(null);
                view = Web.Queue();
                PushLine(i, "/exit");   // a refusal wakes nothing
            });

        await RunAsync();

        Assert.Equal((WebOutcome.Conflict, QueueMenu.EmptyNotice), (empty.Outcome, empty.Message));
        Assert.False(view!.SendOffered);
        Assert.Equal(QueueMode.Names, view.Modes);
        Assert.Equal(QueueCancelMode.Names, view.CancelModes);
    }

    [Fact]
    public async Task AModeSetFromTheQueueTab_IsSaved_WithTheSettingsRowsNotice()
    {
        _settings.Update(d => d.TtsOutput = false);
        WebReply mode = default, cancel = default, same = default;
        StepsWhenIdle(
            _ =>
            {
                mode = Web.SetQueueMode(Queueing.Manual, null);
                cancel = Web.SetQueueCancelMode(QueueCancel.Drain, null);
                same = Web.SetQueueCancelMode(QueueCancel.Drain, null);
            },
            Line("/exit"));

        string output = await RunAsync();

        Assert.Equal((WebOutcome.Ok, WebOutcome.Ok, WebOutcome.Ok), (mode.Outcome, cancel.Outcome, same.Outcome));
        Assert.Equal(("manual", "drain"), (_settings.Current.QueueMode, _settings.Current.QueueCancelMode));
        Assert.Contains(SettingsMenu.SavedNotice(SettingsField.QueueMode, new AppSettingsData { QueueMode = "manual" }, _settings.ProfileDirectory), output);
        Assert.Contains(SettingsMenu.SavedNotice(SettingsField.QueueCancelMode, new AppSettingsData { QueueCancelMode = "drain" }, _settings.ProfileDirectory), output);
    }

    [Fact]
    public async Task APageLine_UnderManual_JoinsThePcsQueue_AndSendNowSendsIt()
    {
        // 2026-12-26, the user's report: under manual a page's message went at once.
        ManualQueueFixture();
        _chat.EnqueueText("Phone.");
        WebQueueView? view = null;
        IReadOnlyList<string>? waiting = null;
        int asked = -1;
        WebReply sent = default;
        StepsWhenIdle(
            _ => SendFromPage("from the phone"),
            Line("typed after"),
            _ =>
            {
                asked = _chat.Requests.Count;
                view = Web.Queue();
                waiting = Web.Snapshot().State!.Queued;
                sent = Web.SendQueued(null);
            },
            Line("/exit"));

        await RunAsync();

        Assert.Equal(0, asked);
        Assert.Equal([new WebQueuePcLine(1, "from the phone", 0, FromPage: true), new WebQueuePcLine(2, "typed after", 0)], view!.Pc);
        Assert.Empty(view.Page);
        Assert.True(view.SendOffered);
        Assert.Equal(["from the phone"], waiting);
        Assert.Equal(WebOutcome.Ok, sent.Outcome);
        Assert.Equal("from the phone", UserText(Assert.Single(_chat.Requests)));
        Assert.Equal(1, _running!.QueuedCount);
    }

    [Fact]
    public async Task APageLine_SentUnderAReply_UnderManual_WaitsAfterItToo_HoldOrNot()
    {
        ManualQueueFixture();
        _settings.Update(d => d.QueueCancelMode = "hold");
        _chat.EnqueueText("One. ", "Two.");
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (i == 1)
            {
                SendFromPage("behind it");
                Assert.Equal(WebOutcome.Ok, Web.Stop(null).Outcome);
                await Task.Delay(TimeSpan.FromSeconds(30), ct);
            }
        };
        WebQueueView? view = null;
        string? banner = "unread";
        StepsWhenIdle(
            Line("hi"),
            Line("/queue send"),
            i =>
            {
                view = Web.Queue();
                banner = Web.Snapshot().State!.QueueHeld;
                PushLine(i, "/exit");
            });

        await RunAsync();

        Assert.Equal([new WebQueuePcLine(2, "behind it", 0, FromPage: true)], view!.Pc);
        Assert.False(view.Held);   // Resume would send nothing
        Assert.Null(banner);
        Assert.Single(_chat.Requests);
    }

    [Fact]
    public async Task Manual_APagesCommand_AndASpokenMessage_GoAtOnce()
    {
        ManualQueueFixture();
        _settings.Update(d => { d.WebUiCommands = true; d.MemoryMode = "read-write"; });
        _chat.EnqueueText("Heard.");
        StepsWhenIdle(
            _ => SendFromPage("/memory read-only"),
            _ => Assert.Equal(WebOutcome.Ok, Web.Send(new WebSendRequest { Text = "said aloud", AsText = true }, null, spoken: true).Outcome),
            Line("/exit"));

        await RunAsync();

        Assert.Equal("read-only", _settings.Current.MemoryMode);
        Assert.Equal("said aloud", UserText(Assert.Single(_chat.Requests)));
        Assert.Equal(0, _running!.QueuedCount);
    }

    /// <summary>A page's message in the PC's queue that leaves unsent goes back to the page's draft: by its ✕ (its place, or the key it had before it moved) and by a clear at the PC.</summary>
    [Theory]
    [InlineData("place")]
    [InlineData("key")]
    [InlineData("/queue clear")]
    [InlineData("/clear")]
    public async Task Manual_APagesQueuedMessage_LeavingUnsent_GoesBackToTheDraft(string way)
    {
        ManualQueueFixture();
        WebEventHub.Subscription? page = null;
        long key = 0;
        StepsWhenIdle(
            _ =>
            {
                page = Web.Events.Subscribe();
                SendFromPage("not yet");
                key = Web.WaitingLines.FirstOrDefault()?.Key ?? 1;   // the first line's, unless the idle line took it already
            },
            i =>
            {
                Assert.Equal(1, _running!.QueuedCount);
                if (way.StartsWith('/'))
                {
                    PushLine(i, way);
                    return;
                }

                Assert.Equal(WebOutcome.Ok, Web.RemoveQueued(way == "key" ? new WebQueueRemoveRequest(Key: key) : new WebQueueRemoveRequest(Web.Queue()!.Pc[0].Id), null).Outcome);
            },
            Line("/exit"));

        await RunAsync();
        using var subscription = page!;

        Assert.Equal([("dropped", "not yet")], TextBacks(subscription));
        Assert.Equal(0, _running!.QueuedCount);
        Assert.Empty(_chat.Requests);
    }

    [Fact]
    public async Task Manual_ThePagesQueuedMessages_CountTowardItsCap()
    {
        ManualQueueFixture();
        WebReply over = default;
        StepsWhenIdle(
            input =>
            {
                for (int i = 0; i < WebUiSession.MaxWaiting; i++)
                {
                    _running!.EnqueueForTests(new SubmittedLine("m", "m", [], "m") { FromWeb = true });
                }

                over = Web.Send(new WebSendRequest { Text = "one more" }, null);
                PushLine(input, "/exit");   // a refusal wakes nothing
            });

        await RunAsync();

        Assert.Equal((WebOutcome.TooMany, WebUiText.QueueFull(WebUiSession.MaxWaiting)), (over.Outcome, over.Message));
    }

    [Fact]
    public async Task APageLine_TakenBackUnderAReply_GoesToTheDraft()
    {
        _settings.Update(d => d.TtsOutput = false);
        _chat.EnqueueText("Phone.");
        WebEventHub.Subscription? page = null;
        WebReply back = default;
        IReadOnlyList<WebQueueLine>? waiting = null;
        _chat.BeforeUpdate = (i, ct) =>
        {
            if (i == 0 && _chat.Requests.Count == 1)
            {
                // Under the reply: one more page line waits, and the page takes it back.
                Assert.Equal(WebOutcome.Ok, Web.Send(new WebSendRequest { Text = "never mind" }, null).Outcome);
                waiting = Web.Queue()!.Page;
                back = Web.RemoveQueued(new WebQueueRemoveRequest(Key: waiting.Single().Key), null);
            }

            return Task.CompletedTask;
        };
        StepsWhenIdle(
            _ =>
            {
                page = Web.Events.Subscribe();
                Assert.Equal(WebOutcome.Ok, Web.Send(new WebSendRequest { Text = "from the phone" }, null).Outcome);
            },
            Line("/exit"));

        await RunAsync();
        using var subscription = page!;

        Assert.Single(_chat.Requests);
        Assert.Equal("from the phone", UserText(_chat.Requests[0]));
        Assert.Equal("never mind", Assert.Single(waiting!).Text);
        Assert.Equal(WebOutcome.Ok, back.Outcome);
        Assert.Contains(("withdrawn", "never mind"), TextBacks(subscription));
        Assert.Empty(Web.Queue()!.Page);
    }

    [Fact]
    public async Task APcLineSentNow_WaitingAtTheScreen_IsListedAtThePc_WithNoRemove()
    {
        // 2026-11-16, the review's #114: a PC line sent now under a reply waits in the screen's queue; the tab lists it first, with no ✕.
        _settings.Update(d => d.TtsOutput = false);
        WebQueueView? view = null;
        SubmittedLine? taken = null;
        StepsWhenIdle(
            i =>
            {
                var screen = _running!;
                screen.PendForTests(new SubmittedLine("later", "later", [], "later"));
                view = Web.Queue();
                taken = screen.TakePendingLineForTests();   // so the idle line sends nothing
                PushLine(i, "/exit");
            });

        await RunAsync();

        Assert.Equal([new WebQueuePcLine(0, "later", 0, Removable: false)], view!.Pc);
        Assert.Empty(view.Page);
        Assert.Equal("later", taken?.Draft);
    }

    /// <summary>
    /// A page line pended at the screen (as a command under a botchat is): listed with its key; the first claim owns it, so a removal that wins
    /// hands it back and the idle line's take skips it, and a take that wins leaves the removal a Conflict.
    /// </summary>
    [Fact]
    public async Task APageLinePendedAtTheScreen_IsListed_AndTheFirstClaimOwnsIt()
    {
        _settings.Update(d => d.TtsOutput = false);
        WebEventHub.Subscription? page = null;
        IReadOnlyList<WebQueueLine>? listed = null;
        WebReply back = default, late = default;
        SubmittedLine? skipped = null, taken = null;
        StepsWhenIdle(
            i =>
            {
                var screen = _running!;
                page = Web.Events.Subscribe();
                screen.PendForTests(new SubmittedLine("/clear", "/clear", [], "/clear") { FromWeb = true, WebKey = 41 });
                listed = Web.Queue()!.Page;
                back = Web.RemoveQueued(new WebQueueRemoveRequest(Key: 41), null);   // the removal wins
                skipped = screen.TakePendingLineForTests();

                screen.PendForTests(new SubmittedLine("/new", "/new", [], "/new") { FromWeb = true, WebKey = 42 });
                taken = screen.TakePendingLineForTests();   // the take wins
                late = Web.RemoveQueued(new WebQueueRemoveRequest(Key: 42), null);
                PushLine(i, "/exit");
            });

        await RunAsync();

        Assert.Equal([new WebQueueLine(41, "/clear", false)], listed);
        Assert.Equal(WebOutcome.Ok, back.Outcome);
        Assert.Null(skipped);
        Assert.Equal("/new", taken?.Draft);
        Assert.Equal((WebOutcome.Conflict, WebUiText.LineGone), (late.Outcome, late.Message));
        using var subscription = page!;
        Assert.Equal([("withdrawn", "/clear")], TextBacks(subscription));
    }

    /// <summary>
    /// <c>/queue send</c> asks the send's refusal before the line leaves the queue (2026-12-15, review #4 of the series over 3135cec9^..cf93067a): a
    /// <c>/code audit diff</c> under a running <c>/botchat</c> stays queued with the audit's error, where it was taken off and dropped.
    /// </summary>
    [Fact]
    public async Task QueueSend_ALineTheSendWouldRefuse_StaysQueued_WithTheReason()
    {
        ManualQueueFixture();
        const string Audit = "/code audit diff";
        int queued = -1;
        StepsWhenIdle(
            i =>
            {
                _running!.EnqueueForTests(new SubmittedLine(Audit, Audit, [], Audit));
                _running.BotChatRunningForTests(true);
                PushLine(i, "/queue send");
            },
            i =>
            {
                queued = _running!.QueuedCount;
                _running.BotChatRunningForTests(false);
                PushLine(i, "/exit");
            });

        string output = await RunAsync();

        Assert.Equal(1, queued);
        Assert.Contains(AuditText.BotChatError, output);
        Assert.Empty(_chat.Requests);
    }

    /// <summary>
    /// A page's line queued under a reply and sent with <c>/queue send</c> still goes after an Esc under <c>Queue cancel mode</c> <c>empty</c>, as the
    /// PC's does (2026-12-15, review #5 of the series over 3135cec9^..cf93067a: the page's lines' drop took it); a <c>/clear</c> drops it.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Manual_APageLineSentUnderAReply_GoesAfterAnEscUnderEmpty_ButNotAfterAClear(bool clear)
    {
        ManualQueueFixture();
        _settings.Update(d => d.QueueCancelMode = "empty");
        _chat.EnqueueText("One ", "two ", "three.");
        _chat.EnqueueText("Later.");
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (_chat.Requests.Count != 1 || i != 1)
            {
                return;
            }

            _running!.EnqueueForTests(new SubmittedLine("from the phone", "from the phone", [], "from the phone") { FromWeb = true });
            PushLine("and later");
            await UntilAsync(() => _running!.QueuedCount == 2, CancellationToken.None);
            PushLine("/queue send");
            await UntilAsync(() => _running!.QueuedCount == 1, CancellationToken.None);
            if (clear)
            {
                PushLine("/clear");
            }
            else
            {
                _scripted!.Push(Keys.Escape);
            }

            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(5, CancellationToken.None);
            }
        };
        StepsWhenIdle(Line("hi"), Line("/queue send"), Line("/exit"));   // hi is queued too: sent by the command

        await RunAsync();

        Assert.Equal(0, _running!.QueuedCount);
        if (clear)
        {
            Assert.Single(_chat.Requests);
        }
        else
        {
            Assert.Equal(2, _chat.Requests.Count);
            Assert.Equal("from the phone", _chat.Requests[1][^1].Text);
        }

        Assert.DoesNotContain(_chat.Requests, r => r.Any(m => m.Text == "and later"));
    }
}

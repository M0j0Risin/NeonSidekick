using System.Net;
using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// The <c>/webui</c> pane steps aside for the page's work and comes back (2026-12-18, the user's ask: the page's chat froze while the pane was open, which is
/// when a phone signs in): messages, commands, a timer's prompt and the queue run with no key pressed at the PC; a question under the reply is asked ahead of
/// it; closed by the user it stays closed. Any other pane still holds the page's messages, and the page says which to close.
/// </summary>
public partial class ChatScreenTests
{
    /// <summary>One step of a script: run at the first wait for a key where <paramref name="When"/> holds.</summary>
    private sealed record PaneStep(Func<bool> When, Action<ScriptedInput> Do);

    private bool WebPaneUp => _running!.WebUiPaneOpenForTests;

    private string? PaneTitle => _running!.OpenPaneTitleForTests;

    /// <summary>A wait at the chat line: no pane open.</summary>
    private bool AtTheLine => PaneTitle is null && _keys is not { PendingLine.IsCompleted: false };

    /// <summary>The <c>/webui</c> pane open at the idle line after <paramref name="turns"/> whole turns.</summary>
    private Func<bool> PaneAfter(int turns) => () => WebPaneUp && _session.History.TurnCount == turns && _keys is not { PendingLine.IsCompleted: false };

    private void StepsAsideReady()
    {
        _settings.Update(d => { d.TtsOutput = false; d.WebUi = true; d.WebUiReach = "local"; d.WebUiCommands = true; });
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        _webUiHost = _ => new RecordingHost();
    }

    /// <summary>The steps, each once, in order; every wait is seen by <paramref name="onWait"/> first. A script that runs dry fails with its own message.</summary>
    private ScriptedInput PaneScript(Action? onWait, params PaneStep[] steps)
    {
        var input = Scripted();
        int next = 0;
        input.OnWait = () =>
        {
            if (_running is null)
            {
                return;
            }

            _running.WebPaneWithoutAskForTests ??= title => { lock (_pcOnlyPanes) { _pcOnlyPanes.Add(title); } };
            onWait?.Invoke();
            if (next < steps.Length && steps[next].When())
            {
                steps[next++].Do(input);
            }
        };
        return input;
    }

    private PaneStep OpenThePane => new(() => AtTheLine, i => PushLine(i, "/webui"));

    private PaneStep Leave => new(() => AtTheLine, i => PushLine(i, "/exit"));

    private static Action<ScriptedInput> Esc => i => i.Push(Keys.Escape);

    [Fact]
    public async Task WebUiPane_TwoMessagesFromThePage_AreAnswered_AndThePaneIsBackOnItsTab()
    {
        StepsAsideReady();
        _settings.Update(d => d.WebUiHttpsAddress = WebUiHttpsSetting.Auto);
        var asked = ServeAnswers(_ => new TailscaleServeResult(ServeAddress, false, []));
        _chat.EnqueueText("First answer.").EnqueueText("Second answer.");
        bool second = false;

        // The second tab (localhost), then both messages with no key pressed at the PC.
        string output = await RunAsync(PaneScript(null,
            OpenThePane,
            new(PaneAfter(0), i => i.Push(Keys.Key(ConsoleKey.RightArrow))),
            new(PaneAfter(0), _ => SendFromPage("one")),
            new(PaneAfter(1), _ => SendFromPage("two")),
            new(PaneAfter(2), i => { second = true; i.Push(Keys.Alt(WebUiText.CopyKey), Keys.Escape); }),
            Leave));

        Assert.True(second);
        Assert.Equal(["one", "two"], _chat.Requests.Select(LastUserText));
        Assert.Contains("First answer.", output);
        Assert.Contains("Second answer.", output);
        Assert.Contains("localhost", Assert.Single(_copied), StringComparison.Ordinal);   // still the tab it was left on, not the HTTPS one
        Assert.Equal(2, asked());   // the open and the pass after the copy: no return asked Tailscale again
        Assert.Empty(_pcOnlyPanes);
    }

    [Fact]
    public async Task WebUiPane_EscUnderThePagesReply_ClosesItForGood_AndTheReplyEndsAsWritten()
    {
        StepsAsideReady();
        _chat.EnqueueText("One ", "two ", "three.");
        bool escaped = false;
        bool backAfter = false;
        _chat.BeforeUpdate = async (i, _) =>
        {
            for (int wait = 0; i == 1 && wait < 1000 && (!escaped || WebPaneUp); wait++)
            {
                await Task.Delay(5, CancellationToken.None);
            }
        };

        await RunAsync(PaneScript(() => backAfter |= escaped && WebPaneUp,
            OpenThePane,
            new(() => WebPaneUp, _ => SendFromPage("count")),
            new(() => WebPaneUp && _chat.Requests.Count <= 1 && _session.History.TurnCount == 0, i => { escaped = true; i.Push(Keys.Escape); }),
            new(() => AtTheLine && _session.History.TurnCount == 1, i => PushLine(i, "/exit"))));

        Assert.True(escaped);
        Assert.False(backAfter);
        AssertReplyWhole();
    }

    [Fact]
    public async Task WebUiPane_ACommandFromThePage_Runs_AndThePaneComesBack()
    {
        StepsAsideReady();
        _settings.Update(d => d.MemoryMode = "read-write");
        _chat.EnqueueText("Hello.");

        await RunAsync(PaneScript(null,
            OpenThePane,
            new(PaneAfter(0), _ => SendFromPage("/memory read-only")),
            new(() => PaneAfter(0)() && _settings.Current.MemoryMode == "read-only", _ => SendFromPage("hi")),
            new(PaneAfter(1), _ => SendFromPage("/new")),
            new(PaneAfter(0), Esc),
            Leave));

        Assert.Equal("read-only", _settings.Current.MemoryMode);
        Assert.Single(_chat.Requests);
        Assert.Empty(_pcOnlyPanes);
    }

    [Fact]
    public async Task WebUiPane_AMessageDuringItsResetQuestion_WaitsForTheAnswer_ThenRuns()
    {
        StepsAsideReady();
        _chat.EnqueueText("Hello.");
        int requestsAtTheQuestion = -1;

        string output = await RunAsync(PaneScript(null,
            OpenThePane,
            new(PaneAfter(0), i => i.Push(Keys.Alt(WebUiText.ResetKey))),
            new(() => !WebPaneUp && !AtTheLine, i =>
            {
                SendFromPage("hi");
                requestsAtTheQuestion = _chat.Requests.Count;
                i.Push(Keys.Char('n'), Keys.Enter);
            }),
            new(PaneAfter(1), Esc),
            Leave));

        Assert.Equal(0, requestsAtTheQuestion);
        Assert.Contains(ChatScreen.KeptNotice, output);
        Assert.Single(_chat.Requests);
    }

    [Fact]
    public async Task WebUiPane_AQuestionUnderThePagesReply_IsAskedAheadOfIt_AndThePaneComesBack()
    {
        StepsAsideReady();
        _chat.Enqueue(FakeChatClient.Call("c1", AskUserTool.ToolName, new Dictionary<string, object?> { [AskUserTool.QuestionsArgument] = TwoQuestionsJson }));
        _chat.EnqueueText("Blue it is.");

        string output = await RunAsync(PaneScript(null,
            OpenThePane,
            new(PaneAfter(0), _ => SendFromPage("pizza")),
            // A read of a pane that is not /webui's with the question open: it is up at the PC too. The page answers.
            new(() => !WebPaneUp && Web.Asks.OpenAsks().Count == 1, _ => Web.Answer(new WebAnswerRequest { AskId = Web.Asks.OpenAsks()[0].Id, Questions = [new() { Picked = [1] }, new() { Picked = [0, 1] }] }, IPAddress.Loopback)),
            new(PaneAfter(1), Esc),
            Leave));

        var result = Assert.Single(_chat.Requests[1][^1].Contents.OfType<FunctionResultContent>());
        Assert.Equal("Which color? — blue\nToppings? — cheese, olives", result.Result);
        Assert.Contains("Blue it is.", output);
    }

    [Fact]
    public async Task WebUiPane_ThePagesStop_EndsTheReply_AndThePaneComesBack()
    {
        StepsAsideReady();
        _chat.EnqueueText("One ", "two ", "three.");
        bool stopped = false;
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (i == 2)
            {
                stopped = Web.Stop(IPAddress.Loopback).Outcome == WebOutcome.Ok;
                await Task.Delay(TimeSpan.FromSeconds(30), ct);   // the Stop ends it long before
            }
        };
        bool back = false;

        await RunAsync(PaneScript(null,
            OpenThePane,
            new(PaneAfter(0), _ => SendFromPage("count")),
            new(() => WebPaneUp && stopped && _keys is not { PendingLine.IsCompleted: false }, i => { back = true; i.Push(Keys.Escape); }),
            Leave));

        Assert.True(back);
        Assert.Single(_chat.Requests);
    }

    [Fact]
    public async Task WebUiPane_ABotChatFromThePage_IsNotHeldByIt()
    {
        BotChatFixture();
        StepsAsideReady();
        _chat.EnqueueText("Hello from Neon.").EnqueueText("Hello from Ada.").EnqueueText("Neon ", "again").EnqueueText("never");
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if ((_chat.Requests.Count == 3 && i == 1) || (_chat.Requests.Count == 4 && i == 0))
            {
                SkipWhenTaken();   // the pane is up: it steps aside for the press
                for (int wait = 0; wait < 2000 && !ct.IsCancellationRequested; wait++)
                {
                    await Task.Delay(5, CancellationToken.None);
                }
            }
        };
        bool underABot = false;
        bool back = false;

        await RunAsync(PaneScript(() => underABot |= WebPaneUp && _keys is { PendingLine.IsCompleted: false },
            OpenThePane,
            new(() => WebPaneUp, _ => SendFromPage("/botchat the best pizza")),
            new(() => WebPaneUp && _chat.Requests.Count == 4 && _keys is not { PendingLine.IsCompleted: false }, i => { back = true; i.Push(Keys.Escape); }),
            Leave));

        Assert.Equal(4, _chat.Requests.Count);
        Assert.True(underABot);
        Assert.True(back);
        Assert.Empty(_pcOnlyPanes);
    }

    /// <summary>The wait between two bots (the pause here, a voice's the same way): the pane is back in it, and the page's Stop there ends the chat and brings it to the idle line.</summary>
    [Fact]
    public async Task WebUiPane_ThePagesStop_InTheWaitAfterABot_EndsTheChat_AndThePaneComesBack()
    {
        BotChatFixture();
        StepsAsideReady();
        _settings.Update(d => d.BotChatNonTtsDelaySeconds = 5);   // the manual clock never ends it
        _chat.EnqueueText("Hello from Neon.").EnqueueText("never");
        bool replied = false;
        _chat.AfterLastUpdate = async _ =>
        {
            await Task.Delay(100, CancellationToken.None);
            replied = true;
        };
        WebReply stopped = default;
        bool back = false;

        await RunAsync(PaneScript(null,
            OpenThePane,
            new(() => WebPaneUp, _ => SendFromPage("/botchat")),
            new(() => WebPaneUp && replied && _keys is { PendingLine.IsCompleted: false }, _ => stopped = Web.Stop(IPAddress.Loopback)),
            new(() => WebPaneUp && _keys is not { PendingLine.IsCompleted: false }, i => { back = true; i.Push(Keys.Escape); }),
            Leave));

        Assert.Equal(WebOutcome.Ok, stopped.Outcome);
        Assert.True(back);
        Assert.Single(_chat.Requests);   // ada never spoke
    }

    [Fact]
    public async Task WebUiPane_ATimersPrompt_GoesOff_AndItsReplyRuns()
    {
        StepsAsideReady();
        _chat.EnqueueText("Tip the pot.");

        string output = await RunAsync(PaneScript(null,
            new(() => AtTheLine, i => PushLine(i, "/timer 10m pasta -- " + PastaPrompt)),
            OpenThePane,
            new(PaneAfter(0), _ => _time.Advance(TimeSpan.FromMinutes(10))),
            new(PaneAfter(1), Esc),
            Leave));

        Assert.Contains("Tip the pot.", output);
        Assert.Equal(PastaPrompt, LastUserText(Assert.Single(_chat.Requests)));
    }

    [Fact]
    public async Task WebUiPane_ThePagesSendNow_SendsThePcsQueuedLine()
    {
        ManualQueueFixture();
        StepsAsideReady();
        _chat.EnqueueText("First.");
        WebReply sent = default;

        await RunAsync(PaneScript(null,
            new(() => AtTheLine, i => PushLine(i, "first")),
            OpenThePane,
            new(PaneAfter(0), _ => sent = Web.SendQueued(null)),
            new(PaneAfter(1), Esc),
            Leave));

        Assert.Equal(WebOutcome.Ok, sent.Outcome);
        Assert.Equal("first", UserText(Assert.Single(_chat.Requests)));
    }

    /// <summary>Lines held after a cancel (<c>Queue cancel mode</c> hold) wait for Resume: the pane opens once on them and stays, named nowhere, and Resume sends them.</summary>
    [Fact]
    public async Task WebUiPane_OverLinesHeldAfterACancel_Stays_AndResumeSendsThem()
    {
        StepsAsideReady();
        _settings.Update(d => d.QueueCancelMode = "hold");
        _chat.EnqueueText("One. ", "Two.").EnqueueText("Next.");
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (i == 1 && _chat.Requests.Count == 1)
            {
                SendFromPage("after the reply");
                Assert.Equal(WebOutcome.Ok, Web.Stop(null).Outcome);
                await Task.Delay(TimeSpan.FromSeconds(30), ct);
            }
        };
        int waits = 0;
        int waitsLater = -1;
        string? named = "unread";
        Task? resume = null;

        bool Held() => WebPaneUp && Web.Snapshot().State.QueueHeld is not null && _keys is not { PendingLine.IsCompleted: false };
        await RunAsync(PaneScript(() => waits++,
            OpenThePane,
            new(() => WebPaneUp, _ => SendFromPage("start")),
            new(Held, _ =>
            {
                int at = waits;
                resume = Task.Run(async () =>
                {
                    await Task.Delay(300);
                    waitsLater = waits - at;
                    named = Web.Snapshot().State.ClosePane;
                    Web.ResumeQueue(null);
                });
            }),
            new(() => WebPaneUp && _chat.Requests.Count == 2 && Web.WaitingCount == 0 && _keys is not { PendingLine.IsCompleted: false }, Esc),
            Leave));
        await resume!;

        Assert.Equal(0, waitsLater);   // one read, no spin
        Assert.Null(named);
        Assert.Equal(["start", "after the reply"], _chat.Requests.Select(LastUserText));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WebUiPane_ComeBack_TakesItsChords(bool underTheReply)
    {
        StepsAsideReady();
        _chat.EnqueueText("One ", "two ", "three.");
        bool chorded = false;
        string? opened = null;
        _chat.BeforeUpdate = async (i, _) =>
        {
            for (int wait = 0; underTheReply && i == 1 && wait < 1000 && opened is null; wait++)
            {
                await Task.Delay(5, CancellationToken.None);
            }
        };

        await RunAsync(PaneScript(null,
            OpenThePane,
            new(() => WebPaneUp, _ => SendFromPage("count")),
            new(() => WebPaneUp && (underTheReply || PaneAfter(1)()), i => { chorded = true; i.Push(Keys.CtrlAlt(ConsoleKey.S)); }),
            new(() => !WebPaneUp && PaneTitle is not null, i => { opened = PaneTitle; i.Push(Keys.Escape); }),
            new(() => AtTheLine && _session.History.TurnCount == 1, i => PushLine(i, "/exit"))));

        Assert.True(chorded);
        Assert.Contains("Skills", opened, StringComparison.Ordinal);
        AssertReplyWhole();
        lock (_pcOnlyPanes)
        {
            _pcOnlyPanes.Clear();   // /skills, opened on purpose at the PC under the page's turn: the fixture's end asserts none
        }
    }

    /// <summary>The wake phrase over the page's reply closes every pane for the listen; the <c>/webui</c> one is back once the heard request's reply is done.</summary>
    [Fact]
    public async Task WebUiPane_TheWakePhraseOverAReply_IsHeard_AndThePaneComesBack()
    {
        InterruptOn();
        StepsAsideReady();
        _settings.Update(d => d.TtsOutput = true);
        _playback.HoldBytes = true;
        _wake.FinalAfterBuffers = 2;
        _synth.OnSynthesize = SayThePhraseWhileSpeaking(delayMs: 0, firstListenerOnly: true);
        _chat.AfterLastUpdate = async _ =>
        {
            for (int i = 0; i < 500 && _playback.Stopped == 0; i++)
            {
                await Task.Delay(10, CancellationToken.None);
            }

            await Task.Delay(100, CancellationToken.None);
        };
        FollowUpHears("go on", _ => { _playback.HoldBytes = false; _chat.AfterLastUpdate = null; });
        _chat.EnqueueText("One. ", "Two.").EnqueueText("Three.");
        bool back = false;

        string output = await RunAsync(PaneScript(null,
            OpenThePane,
            new(() => WebPaneUp, _ => SendFromPage("hi")),
            new(() => WebPaneUp && _chat.Requests.Count == 2 && _keys is not { PendingLine.IsCompleted: false }, i => { back = true; i.Push(Keys.Escape); }),
            Leave));

        Assert.True(back);
        Assert.Contains("› go on", output);
        Assert.Contains("Three.", output);
    }

    // ── Any other pane: the page says which to close ────────────────────────

    [Fact]
    public async Task HelpAtThePc_WithAMessageWaiting_IsNamedOnThePage_AndOnlyThen()
    {
        StepsAsideReady();
        _chat.EnqueueText("Hello.");
        string? before = "unread", waiting = null, pulse = null;

        await RunAsync(PaneScript(null,
            new(() => AtTheLine, i => PushLine(i, "/help")),
            new(() => !AtTheLine, i =>
            {
                before = Web.Snapshot().State.ClosePane;
                SendFromPage("hi");
                waiting = Web.Snapshot().State.ClosePane;
                pulse = Web.Pulse().ClosePane;
                i.Push(Keys.Escape);
            }),
            new(() => AtTheLine && _session.History.TurnCount == 1, i => PushLine(i, "/exit"))));

        Assert.Null(before);
        Assert.Equal("⏸ Waiting for the PC: close Help there.", waiting);
        Assert.Equal(waiting, pulse);
        Assert.Null(Web.Snapshot().State.ClosePane);
    }

    [Fact]
    public async Task HelpOverAReply_HoldsNothingUp_AndIsNotNamed()
    {
        StepsAsideReady();
        _chat.EnqueueText("One ", "two ", "three.").EnqueueText("Later.");
        string? named = "unread";
        _chat.BeforeUpdate = async (i, _) =>
        {
            if (i == 0 && _chat.Requests.Count == 1)
            {
                PushLine("/help");
            }

            for (int wait = 0; i == 1 && _chat.Requests.Count == 1 && wait < 1000 && named == "unread"; wait++)
            {
                await Task.Delay(5, CancellationToken.None);
            }
        };

        await RunAsync(PaneScript(null,
            new(() => AtTheLine, i => PushLine(i, "count")),
            new(() => PaneTitle is not null, i =>
            {
                SendFromPage("later");
                named = Web.Snapshot().State.ClosePane;
                i.Push(Keys.Escape);
            }),
            new(() => AtTheLine && _session.History.TurnCount == 2, i => PushLine(i, "/exit"))));

        Assert.Null(named);
    }

    [Theory]
    [InlineData("❓ Help", "⏸ Waiting for the PC: close Help there.")]
    [InlineData("ℹ️ About", "⏸ Waiting for the PC: close About there.")]
    [InlineData("Update", "⏸ Waiting for the PC: close Update there.")]
    [InlineData("Key check", "⏸ Waiting for the PC: close Key check there.")]
    public void ClosePaneAtPc_DropsTheGlyph(string title, string expected) => Assert.Equal(expected, WebUiText.ClosePaneAtPc(title));
}

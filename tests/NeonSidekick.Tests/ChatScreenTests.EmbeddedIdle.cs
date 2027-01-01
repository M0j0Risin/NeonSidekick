using NeonSidekick.App;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// The embedded model's idle unload on the screen (2026-11-16, plan lucid-roaming-lantern #44): the notice at the idle line after the minutes,
/// 💤 on the Status bar meanwhile, the next message reloading it first; a reload cancelled with Esc or failing puts the message back and keeps
/// the model for the next try; a crash marks it for the same reload; the kill switch forgets it, so the next message asks for a server.
/// </summary>
public partial class ChatScreenTests
{
    private static readonly TimeSpan IdleTwenty = TimeSpan.FromMinutes(20);

    private static string UnloadedE2b => EmbeddedLlmText.IdleUnloadedNotice(EmbeddedModelCatalog.Find("gemma-4-e2b")!, IdleTwenty, null, reloads: true);

    /// <summary>The fixture on the embedded E2B with the idle unload at 20 minutes.</summary>
    private FakeEmbeddedLlm OnTheEmbeddedE2bUnloadingAt20()
    {
        var embedded = OnTheEmbeddedE2b();
        _settings.Update(d => d.EmbeddedIdleUnloadMinutes = 20);
        return embedded;
    }

    [Fact]
    public void UnloadedMark_IsPinned()
    {
        Assert.Equal("💤", ChatScreen.UnloadedGlyph);
        Assert.Equal(ChatScreen.ModelMark("m", "medium") + " 💤", ChatScreen.ModelMark("m", "medium", unloaded: true));
        Assert.Equal("", ChatScreen.ModelMark(null, "medium", unloaded: true));
    }

    [Fact]
    public async Task IdleUnload_SaysSo_ShowsTheSleepMark_AndTheNextMessageReloadsIt()
    {
        var embedded = OnTheEmbeddedE2bUnloadingAt20();
        LoadOnThePane();
        _chat.EnqueueText("Back.");
        bool sleeping = false;
        StepsWhenIdle(
            _ => _time.Advance(IdleTwenty),
            input => { sleeping = _session.ShownUnloaded; PushLine(input, "hello"); },
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(UnloadedE2b, output);
        Assert.True(sleeping);
        Assert.Contains(ScreenPane.TrailerText("gemma-4-e2b", ChatScreen.ModelMark("gemma-4-e2b", _settings.Current.LlmReasoning, unloaded: true)), output);
        Assert.Equal(["gemma-4-e2b", "gemma-4-e2b"], embedded.Starts);
        Assert.Equal(1, embedded.Stops);
        Assert.Contains("● Back.", output);
        Assert.Single(_chat.Requests);
        Assert.Null(_session.IdleUnloaded);
        Assert.NotNull(embedded.Running);
        Assert.Equal("embedded", _settings.Current.LlmUrl);
    }

    /// <summary>💤's double-click (2026-12-31): settings on Idle unload with nothing loaded; the icon beside it still opens the reasoning picker.</summary>
    [Theory]
    [InlineData(102, true)]   // the status bar
    [InlineData(103, true)]   // the toolbar
    [InlineData(102, false)]
    [InlineData(103, false)]
    public async Task ADoubleClickOnTheSleepMark_OpensIdleUnload_AndOneOnTheIcon_Reasoning(int row, bool sleep)
    {
        var embedded = OnTheEmbeddedE2bUnloadingAt20();
        if (row == 103)
        {
            _settings.Update(d => { d.StatusBarItems = StatusBarWithoutTheModel; d.ToolbarItems = [ToolbarItems.Settings, ToolbarItems.Model]; });
        }

        LoadOnThePane();
        int x = sleep ? 238 : 235;   // "gemma-4-e2b ◕ 💤": the icon on 235, 💤 on 237–238
        StepsWhenIdle(
            _ => _time.Advance(IdleTwenty),
            input =>
            {
                _time.Advance(ScreenPane.Tick);
                input.PushClick(x, row);
                input.PushClick(x, row);
            },
            input => input.Push(Keys.Escape),
            Line("/exit"));

        string output = await RunAsync();

        string cursor = "▸ " + SettingsMenu.RowName(SettingsField.EmbeddedIdleUnloadMinutes, "Embedded");
        if (sleep)
        {
            Assert.Contains(cursor, output);
        }
        else
        {
            Assert.DoesNotContain(cursor, output);
            Assert.Contains("low", output);   // the picker's levels
        }

        Assert.DoesNotContain("› " + ChatScreen.IdleUnloadRowLine, output);
        Assert.Single(embedded.Starts);
    }

    [Fact]
    public async Task OneClickOnTheToolbarsSleepMark_FlashesItsNote()
    {
        OnTheEmbeddedE2bUnloadingAt20();
        _settings.Update(d => { d.StatusBarItems = StatusBarWithoutTheModel; d.ToolbarItems = [ToolbarItems.Settings, ToolbarItems.Model]; });
        LoadOnThePane();
        StepsWhenIdle(
            _ => _time.Advance(IdleTwenty),
            input =>
            {
                _time.Advance(ScreenPane.Tick);
                input.PushClick(238, 103);
            },
            Line("/exit"));

        string output = await RunAsync();

        Assert.Equal("Embedded idle unload: 20 minutes · " + ToolbarItems.DoubleClickNote, ToolbarItems.IdleUnloadNote(20));
        Assert.Contains(ToolbarItems.IdleUnloadNote(20), output);
    }

    /// <summary>
    /// A redraw while the model is only unloaded prints no "no server set" (2026-12-30, the user's find), and loads nothing; the next message does.
    /// </summary>
    [Fact]
    public async Task IdleUnload_ThenClear_SaysNothingAboutAServer_AndTheNextMessageReloads()
    {
        var embedded = OnTheEmbeddedE2bUnloadingAt20();
        _chat.EnqueueText("Back.");
        StepsWhenIdle(
            _ => _time.Advance(IdleTwenty),
            input => { Assert.True(_session.ShownUnloaded); PushLine(input, "/clear"); },
            input => { Assert.True(_session.ShownUnloaded); Assert.Single(embedded.Starts); PushLine(input, "hello"); },
            Line("/exit"));

        string output = await RunAsync();

        Assert.Equal(1, Refreshes(output));
        Assert.DoesNotContain(LlmSession.NoServerLine, output);
        Assert.Contains("● Back.", output);
        Assert.Equal(2, embedded.Starts.Count);
    }

    /// <summary>The same after the embedded server crashed (2026-12-30).</summary>
    [Fact]
    public async Task ACrash_ThenClear_SaysNothingAboutAServer_AndTheNextMessageRestarts()
    {
        var embedded = OnTheEmbeddedE2b();
        _chat.EnqueueText("Back.");
        StepsWhenIdle(
            _ => embedded.Crash(),
            input => { Assert.True(_session.ShownUnloaded); PushLine(input, "/clear"); },
            Line("hello"),
            Line("/exit"));

        string output = await RunAsync();

        Assert.Equal(1, Refreshes(output));
        Assert.DoesNotContain(LlmSession.NoServerLine, output);
        Assert.Contains("● Back.", output);
        Assert.Equal(2, embedded.Starts.Count);
    }

    /// <summary>A model unloaded for good is no server: a redraw still says so (2026-12-30).</summary>
    [WindowsFact]
    public async Task KillSwitch_AfterAnIdleUnload_ThenClear_StillSaysNoServer()
    {
        OnTheEmbeddedE2bUnloadingAt20();
        StepsWhenIdle(
            _ => _time.Advance(IdleTwenty),
            input => input.Push(Keys.CtrlAlt(ConsoleKey.Z), Keys.CtrlAlt(ConsoleKey.Z)),
            Line("/clear"),
            Line("/exit"));

        string output = await RunAsync();

        Assert.Equal(1, Refreshes(output));
        Assert.Contains(LlmSession.NoServerLine, output);
        Assert.False(_session.ShownUnloaded);
    }

    [Fact]
    public void IdleRuleText_ShowsTheLastMinuteAlone()
    {
        Assert.Null(ChatScreen.IdleRuleText(null));
        Assert.Null(ChatScreen.IdleRuleText(TimeSpan.FromSeconds(60)));
        Assert.Equal("💤 00:59", ChatScreen.IdleRuleText(TimeSpan.FromSeconds(59)));
        Assert.Equal("💤 00:01", ChatScreen.IdleRuleText(TimeSpan.FromSeconds(1)));
        Assert.Null(ChatScreen.IdleRuleText(TimeSpan.Zero));
        Assert.Null(ChatScreen.IdleRuleText(TimeSpan.FromSeconds(-3)));
    }

    /// <summary>The last minute on the lower rule (2026-12-30, the user's ask), gone once the model is unloaded.</summary>
    [Fact]
    public async Task IdleUnload_TheLastMinute_CountsDownOnTheLowerRule()
    {
        var embedded = OnTheEmbeddedE2bUnloadingAt20();
        LoadOnThePane();
        int unloaded = 0;
        StepsWhenIdle(
            input =>
            {
                _time.Advance(TimeSpan.FromMinutes(19));
                Assert.DoesNotContain("💤 0", Output);
                _time.Advance(TimeSpan.FromSeconds(3));
                Assert.Contains("💤 00:57 ─", Output);
                _time.Advance(TimeSpan.FromSeconds(57));
            },
            input => { Assert.True(_session.ShownUnloaded); unloaded = Output.Length; PushLine(input, "/echo one"); },
            Line("/exit"));

        string output = await RunAsync();

        Assert.Equal(1, embedded.Stops);
        Assert.DoesNotContain("💤 0", output[unloaded..]);
    }

    /// <summary>A double-click on 💤 keeps the model loaded (2026-12-30): the full minutes start again.</summary>
    [Fact]
    public async Task IdleUnload_ADoubleClickOnTheLastMinute_StartsTheFullMinutesAgain()
    {
        var embedded = OnTheEmbeddedE2bUnloadingAt20();
        LoadOnThePane();
        int clicked = 0;
        StepsWhenIdle(
            input =>
            {
                _time.Advance(TimeSpan.FromMinutes(19) + TimeSpan.FromSeconds(3));
                input.PushClick(234, 101);
                input.PushClick(234, 101);
            },
            input =>
            {
                Assert.Equal(IdleTwenty, _session.IdleLeft);
                clicked = Output.Length;
                _time.Advance(TimeSpan.FromMinutes(19));   // well past the first 20
                PushLine(input, "/echo one");
            },
            Line("/exit"));

        string output = await RunAsync();

        Assert.DoesNotContain("💤 0", output[clicked..]);
        Assert.Equal(0, embedded.Stops);
        Assert.False(_session.ShownUnloaded);
    }

    /// <summary>
    /// A botchat's extras kept past the chat (<c>Botchat stop extra servers</c> off) unload by the same setting (2026-12-05, feature idea #27),
    /// one line each, never while the chat runs.
    /// </summary>
    [Fact]
    public async Task IdleUnload_ABotchatsKeptExtras_UnloadToo_OneLineEach()
    {
        var embedded = EmbeddedBotsFixture("multi-server");
        _settings.Update(d => { d.BotChatMultiEmbeddedKill = false; d.EmbeddedIdleUnloadMinutes = 20; });
        int kept = -1;
        StepsWhenIdle(
            Line("/botchat"),
            _ => { kept = embedded.Extras.Count; _time.Advance(IdleTwenty); },
            Line("/exit"));

        string output = await RunAsync();

        Assert.Equal(2, kept);
        Assert.Empty(embedded.Extras);
        Assert.Equal(2, embedded.StopExtraCalls.Count);
        foreach (string id in embedded.StopExtraCalls)
        {
            Assert.Single(output.Split(EmbeddedLlmText.IdleUnloadedExtraNotice(EmbeddedModelCatalog.Find(id)?.Display ?? id, IdleTwenty)).Skip(1));
        }
    }

    [Fact]
    public async Task IdleUnload_Off_KeepsTheModel()
    {
        var embedded = OnTheEmbeddedE2b();
        StepsWhenIdle(input => { _time.Advance(TimeSpan.FromDays(1)); PushLine(input, "/exit"); });

        string output = await RunAsync();

        Assert.DoesNotContain("🦙 Unloaded", output);
        Assert.Equal(0, embedded.Stops);
        Assert.NotNull(embedded.Running);
    }

    [Fact]
    public async Task IdleUnload_AFailedReload_PutsTheMessageBack_AndKeepsTheModelForTheNextTry()
    {
        var embedded = OnTheEmbeddedE2bUnloadingAt20();
        _chat.EnqueueText("Back.");
        StepsWhenIdle(
            _ => _time.Advance(IdleTwenty),
            input => { embedded.StartFailure = "out of memory"; PushLine(input, "hello"); },
            input =>
            {
                Assert.True(_session.ShownUnloaded);
                Assert.Empty(_chat.Requests);
                embedded.StartFailure = null;
                input.Push(Keys.Enter);   // the message back on the line: Enter tries again
            },
            Line("/exit"));

        string output = await RunAsync();

        Assert.Contains("out of memory", output);
        Assert.Equal(3, embedded.Starts.Count);
        Assert.Contains("● Back.", output);
        Assert.Equal("hello", _chat.Requests.Single()[^1].Text);
        Assert.Null(_session.IdleUnloaded);
    }

    [Fact]
    public async Task IdleUnload_EscDuringTheReload_PutsTheMessageBack()
    {
        var embedded = OnTheEmbeddedE2bUnloadingAt20();
        LoadOnThePane();
        StepsWhenIdle(
            _ => _time.Advance(IdleTwenty),
            input =>
            {
                embedded.StartGate = async ct =>
                {
                    input.Push(Keys.Escape);
                    await Task.Delay(TimeSpan.FromSeconds(10), ct);   // the cancel ends it; without one the load lands and the asserts fail
                };
                PushLine(input, "hello");
            },
            input =>
            {
                Assert.Contains("hello", _console.Output[_console.Output.LastIndexOf(ChatScreen.ConnectCancelledNotice(NoticeGlyphs.Llm), StringComparison.Ordinal)..]);   // back on the row
                embedded.StartGate = null;
                input.Push(Keys.Ctrl(ConsoleKey.A), Keys.Backspace);
                PushLine(input, "/exit");
            });

        string output = await RunAsync();

        Assert.Contains(ChatScreen.ConnectCancelledNotice(NoticeGlyphs.Llm), output);
        Assert.Empty(_chat.Requests);
        Assert.True(_session.ShownUnloaded);
        Assert.Equal("gemma-4-e2b", _session.IdleUnloaded!.Model.Id);
        Assert.Null(embedded.Running);
    }

    [Fact]
    public async Task ACrash_MarksTheModelUnloaded_AndTheNextMessageRestartsIt()
    {
        var embedded = OnTheEmbeddedE2b();
        _chat.EnqueueText("Back.");
        StepsWhenIdle(
            _ => embedded.Crash(),
            Line("hello"),
            Line("/exit"));

        string output = await RunAsync();

        Assert.DoesNotContain("🦙 Unloaded", output);   // the host's error line said it
        Assert.Equal(["gemma-4-e2b", "gemma-4-e2b"], embedded.Starts);
        Assert.Contains("● Back.", output);
        Assert.Null(_session.IdleUnloaded);
    }

    [Fact]
    public async Task IdleUnload_EmbeddedTurnedOff_ForgetsTheModel_AndReloadsNothing()
    {
        // 2026-11-16, the review's #3: no reload once embedded servers are off; the message is refused as with no model.
        var embedded = OnTheEmbeddedE2bUnloadingAt20();
        StepsWhenIdle(
            _ => _time.Advance(IdleTwenty),
            input => { _settings.Update(d => d.EmbeddedLlmServer = false); PushLine(input, "hello"); },
            input => { input.Push(Keys.Ctrl(ConsoleKey.A), Keys.Backspace); PushLine(input, "/exit"); });

        string output = await RunAsync();

        Assert.Contains("✗ " + ChatScreen.NoAssistantError, output);
        Assert.Single(embedded.Starts);
        Assert.Null(_session.IdleUnloaded);
        Assert.Empty(_chat.Requests);
    }

    [Fact]
    public async Task IdleUnload_TheModelRemoved_IsForgotten_NeverReloaded()
    {
        // 2026-11-16, the review's #76: a removed model is forgotten, not reloaded and restored on every message.
        var embedded = OnTheEmbeddedE2bUnloadingAt20();
        StepsWhenIdle(
            _ => _time.Advance(IdleTwenty),
            input => { embedded.Remove(EmbeddedModelCatalog.Find("gemma-4-e2b")!); PushLine(input, "hello"); },
            input => { input.Push(Keys.Ctrl(ConsoleKey.A), Keys.Backspace); PushLine(input, "/exit"); });

        string output = await RunAsync();

        Assert.Contains("✗ " + ChatScreen.NoAssistantError, output);
        Assert.Single(embedded.Starts);
        Assert.Null(_session.IdleUnloaded);
    }

    [Fact]
    public async Task IdleUnload_LearnWithNoTurnYet_RefusesWithoutAReload()
    {
        // 2026-11-16, the review's #11: the refusals that need no model come before the reload.
        var embedded = OnTheEmbeddedE2bUnloadingAt20();
        _settings.Update(d => { d.AgentSkills = true; d.LlmOfferTools = true; });
        StepsWhenIdle(_ => _time.Advance(IdleTwenty), Line("/learn"), Line("/exit"));

        string output = await RunAsync();

        Assert.Contains(ChatScreen.LearnNoTurnError, output);
        Assert.Single(embedded.Starts);
        Assert.True(_session.ShownUnloaded);
    }

    [Fact]
    public async Task IdleUnload_EscDuringAHelpAsksReload_PutsTheTypedHelpLineBack()
    {
        // 2026-11-16, the review's #18: an app-marked message sent for a typed line (/help ask) still puts that line back.
        var embedded = OnTheEmbeddedE2bUnloadingAt20();
        LoadOnThePane();
        StepsWhenIdle(
            _ => _time.Advance(IdleTwenty),
            input =>
            {
                embedded.StartGate = async ct =>
                {
                    input.Push(Keys.Escape);
                    await Task.Delay(TimeSpan.FromSeconds(10), ct);
                };
                PushLine(input, "/help claude");
            },
            input =>
            {
                Assert.Contains("/help claude", _console.Output[_console.Output.LastIndexOf(ChatScreen.ConnectCancelledNotice(NoticeGlyphs.Llm), StringComparison.Ordinal)..]);
                embedded.StartGate = null;
                input.Push(Keys.Ctrl(ConsoleKey.A), Keys.Backspace);
                PushLine(input, "/exit");
            });

        await RunAsync();

        Assert.Empty(_chat.Requests);
        Assert.True(_session.ShownUnloaded);
    }

    [Fact]
    public async Task IdleUnload_AMarkSetWhileUnloaded_ReachesTheRow()
    {
        // 2026-11-16, the review's #109: the save reads the session's own history, which outlives the client.
        _settings.Update(d => d.TtsOutput = false);
        OnTheEmbeddedE2bUnloadingAt20();
        _chat.EnqueueText("Hello.");
        StepsWhenIdle(
            Line("hi"),
            _ => _time.Advance(IdleTwenty),
            input => { Assert.True(_session.ShownUnloaded); PushLine(input, "/mark blue"); },
            Line("/exit"));

        await RunAsync();

        Assert.Equal("blue", NewestRowMark());
    }

    [WindowsFact]
    public async Task KillSwitch_DuringTheReload_StaysAKill()
    {
        // 2026-11-16, the review's #2: the reload cancelled by the kill switch never puts the model back.
        var embedded = OnTheEmbeddedE2bUnloadingAt20();
        LoadOnThePane();
        StepsWhenIdle(
            _ => _time.Advance(IdleTwenty),
            input =>
            {
                embedded.StartGate = async ct =>
                {
                    input.Push(Keys.CtrlAlt(ConsoleKey.Z), Keys.CtrlAlt(ConsoleKey.Z));
                    await Task.Delay(TimeSpan.FromSeconds(10), ct);
                };
                PushLine(input, "hello");
            },
            input =>
            {
                embedded.StartGate = null;
                input.Push(Keys.Ctrl(ConsoleKey.A), Keys.Backspace);
                PushLine(input, "/exit");
            });

        await RunAsync();

        Assert.Empty(_chat.Requests);
        Assert.Null(_session.IdleUnloaded);
        Assert.False(_session.ShownUnloaded);
    }

    [WindowsFact]
    public async Task KillSwitch_AfterAnIdleUnload_ForgetsTheModel_AndTheNextMessageAsksForAServer()
    {
        var embedded = OnTheEmbeddedE2bUnloadingAt20();
        StepsWhenIdle(
            _ => _time.Advance(IdleTwenty),
            input => input.Push(Keys.CtrlAlt(ConsoleKey.Z), Keys.CtrlAlt(ConsoleKey.Z)),
            Line("hello"),
            input => { input.Push(Keys.Ctrl(ConsoleKey.A), Keys.Backspace); PushLine(input, "/exit"); });

        string output = await RunAsync();

        Assert.Contains(UnloadedE2b, output);
        Assert.Contains(KilledE2b, output);
        Assert.Contains("✗ " + ChatScreen.NoAssistantError, output);
        Assert.Single(embedded.Starts);
        Assert.Null(_session.IdleUnloaded);
        Assert.Empty(_chat.Requests);
    }
}

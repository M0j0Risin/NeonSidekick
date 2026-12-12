using NeonSidekick.App;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// The embedded model's kill switch, Ctrl+Alt+X (2026-10-01, the user's ask: "immediately unload an embedded model if one is
/// loaded; if using an external LLM server, the command will simply do nothing"): at the idle line, under a reply, in a pane
/// and under a load. Two presses in a row since later that day (the user's ask: a safeguard against a stray one): the first
/// arms it and shows the alert, the second inside the window kills.
/// </summary>
public partial class ChatScreenTests
{
    private static readonly string KilledE2b = EmbeddedLlmText.KilledNotice(["Gemma 4 E2B"]);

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
        Assert.Equal("Kill switch (Ctrl+Alt+X): stopped llama-server for gemma-4-e2b.", EmbeddedLlmText.KilledLog(["gemma-4-e2b"]));
        Assert.Equal("Gemma 4 E2B was unloaded (Ctrl+Alt+X) before it finished loading", EmbeddedLlmText.KilledStart(EmbeddedModelCatalog.Find("gemma-4-e2b")!));
        Assert.Equal("Press Ctrl+Alt+X again to unload the embedded model", EmbeddedLlmText.KillArmedHint);
        Assert.Equal("Kill switch (Ctrl+Alt+X): armed; a second press within two seconds unloads the embedded model.", EmbeddedLlmText.KillArmedLog);
        Assert.Equal(TimeSpan.FromSeconds(2), ChatScreen.KillSwitchConfirmWindow);
    }

    [WindowsFact]
    public async Task KillSwitch_AtTheIdleLine_UnloadsTheModel_AndTheNextMessageAsksForAServer()
    {
        var embedded = OnTheEmbeddedE2b();
        var input = WhenIdle(i =>
        {
            i.Push(Keys.CtrlAlt(ConsoleKey.X), Keys.CtrlAlt(ConsoleKey.X));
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
            i.Push(Keys.CtrlAlt(ConsoleKey.X), Keys.CtrlAlt(ConsoleKey.X));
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
                _console.Input.PushKey(Keys.CtrlAlt(ConsoleKey.X));
                _console.Input.PushKey(Keys.CtrlAlt(ConsoleKey.X));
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
                _console.Input.PushKey(Keys.CtrlAlt(ConsoleKey.X));
                _console.Input.PushKey(Keys.CtrlAlt(ConsoleKey.X));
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
            i => i.Push(Keys.CtrlAlt(ConsoleKey.X), Keys.CtrlAlt(ConsoleKey.X), Keys.Escape),   // in /help: ESC closes it, still open after the kill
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
            _console.Input.PushKey(Keys.CtrlAlt(ConsoleKey.X));
            _console.Input.PushKey(Keys.CtrlAlt(ConsoleKey.X));
            await Task.Delay(Timeout.Infinite, ct);
        };
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Equal(1, embedded.Kills);
        Assert.Null(embedded.Running);
        Assert.Contains(KilledE2b, output);
        Assert.Null(_session.Assistant);
    }

    [WindowsFact]
    public async Task KillSwitch_OnePress_OnlyArms_AndShowsTheAlert()
    {
        // Later on 2026-10-01 (the user's ask): a stray press unloads nothing; the hint row says what a second would do.
        var embedded = OnTheEmbeddedE2b();
        UsePane();
        var input = WhenIdle(
            i => i.Push(Keys.CtrlAlt(ConsoleKey.X)),
            i => PushLine(i, "/exit"));

        string output = await RunAsync(input);

        Assert.Equal(0, embedded.Kills);
        Assert.DoesNotContain(KilledE2b, output);
        Assert.Contains(EmbeddedLlmText.KillArmedHint, output);
        Assert.NotNull(_session.Assistant);
    }

    [WindowsFact]
    public async Task KillSwitch_ASecondPressAfterTheWindow_OnlyArmsAgain()
    {
        var embedded = OnTheEmbeddedE2b();
        var input = WhenIdle(
            i => i.Push(Keys.CtrlAlt(ConsoleKey.X)),
            i =>
            {
                _time.Advance(ChatScreen.KillSwitchConfirmWindow + TimeSpan.FromMilliseconds(1));
                i.Push(Keys.CtrlAlt(ConsoleKey.X));
            },
            i => PushLine(i, "/exit"));

        string output = await RunAsync(input);

        Assert.Equal(0, embedded.Kills);
        Assert.DoesNotContain(KilledE2b, output);
        Assert.NotNull(_session.Assistant);
    }
}

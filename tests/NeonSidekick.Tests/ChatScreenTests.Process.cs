using NeonSidekick.App;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Shell;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.Viewer;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>/process</c> on the screen (2026-10-05): the list (none yet, then a started process's row), the window's seam called with the
/// session an id prefix names, the stop it is handed ending in the chat's "stopped by you" line, the errors, and the argument list.
/// Real <c>cmd.exe</c> children started by the model's <c>run_command</c> under yolo, as the shell tests do.
/// </summary>
public partial class ChatScreenTests
{
    [Fact]
    public async Task Process_WithNone_SaysSo_AndAnUnknownIdOrTwoWordsAreErrors()
    {
        int opened = 0;
        _openProcessWindow = (_, _) => opened++;
        PushLine("/process");
        PushLine("/process proc_9");
        PushLine("/process a b");
        PushLine("/help");
        PushLine("/exit");

        string output = await RunAsync();

        Assert.Contains(ProcessWindowText.NoneYet, output);
        Assert.Contains("  ✗ " + ProcessWindowText.NoMatchError("proc_9"), output);
        Assert.Contains("  ✗ " + ProcessWindowText.UsageError("a b"), output);
        Assert.Equal(0, opened);
        Assert.Contains(SlashCommands.HelpEntries.Single(e => e.Command == "/process").Summary, output);
        Assert.Contains(ChatScreen.CommandItems(), i => i.Text == "/process");
        Assert.Empty(_chat.Requests);
    }

    /// <summary><see cref="ProcessFixture"/>'s Unix twin (2026-10-06, the macOS build): the background child a zsh <c>sleep</c>.</summary>
    private void ProcessFixtureUnix(Func<int, string?> lines)
    {
        _settings.Update(d => { d.TtsOutput = false; d.ShellCommandPolicy = "yolo"; });
        _chat.Enqueue(FakeChatClient.Call("c1", RunCommandTool.ToolName, new Dictionary<string, object?> { ["command"] = "sleep 30", ["shell"] = "zsh", ["background"] = true }));
        _chat.EnqueueText("Started.");
        var input = Scripted();
        int step = 0;
        input.OnWait = () =>
        {
            if (_keys is { PendingLine.IsCompleted: false })
            {
                return;
            }

            string? line = step == 0 ? "start it" : lines(step);
            if (line is null)
            {
                return;
            }

            step++;
            PushLine(input, line);
        };
    }

    /// <summary>The model starts a quiet background child; then the script runs <paramref name="lines"/> at the idle line, one each wait.</summary>
    private void ProcessFixture(Func<int, string?> lines)
    {
        _settings.Update(d => { d.TtsOutput = false; d.ShellCommandPolicy = "yolo"; });
        _chat.Enqueue(FakeChatClient.Call("c1", RunCommandTool.ToolName, new Dictionary<string, object?> { ["command"] = "ping -n 30 127.0.0.1 >nul", ["shell"] = "cmd", ["background"] = true }));
        _chat.EnqueueText("Started.");
        var input = Scripted();
        int step = 0;
        input.OnWait = () =>
        {
            if (_keys is { PendingLine.IsCompleted: false })
            {
                return;
            }

            string? line = step == 0 ? "start it" : lines(step);
            if (line is null)
            {
                return;   // waiting for something on the screen
            }

            step++;
            PushLine(input, line);
        };
    }

    [WindowsFact]
    public async Task Process_ListsAStartedOne_OpensItsWindow_AndItsStopIsTheChatsLine()
    {
        ProcessSession? shown = null;
        _openProcessWindow = (session, acts) =>
        {
            shown = session;
            acts.Stop(session);   // Ctrl+K twice in the window, at once
        };
        ProcessFixture(step => step switch
        {
            1 => "/process",
            2 => "/process PROC_",   // the one session's unique prefix, any case
            // The kill lands, the registry's signal ends the read and the alert prints; then the list again shows it stopped.
            3 => Output.Contains("was stopped by you", StringComparison.Ordinal) ? "/process" : null,
            4 => "/exit",
            _ => null,
        });

        string output = await RunAsync();

        Assert.NotNull(shown);
        string id = shown!.Id;
        Assert.Contains("1 process (1 running)", output);
        Assert.Contains(id + "  running ", output);
        Assert.Contains(ProcessWindowText.ListHint, output);
        Assert.Contains("  · " + ProcessWindowText.OpenedNotice(id), output);
        Assert.Contains("  ⚡ " + id + " was stopped by you after ", output);
        Assert.Contains(id + "  stopped by you ", output);
        Assert.True(shown.StoppedByUser);
    }

    /// <summary>The Unix twin of <see cref="Process_ListsAStartedOne_OpensItsWindow_AndItsStopIsTheChatsLine"/> (2026-10-06, the macOS build): a zsh child, not cmd.exe.</summary>
    [UnixFact]
    public async Task Process_ListsAStartedOne_OpensItsWindow_AndItsStopIsTheChatsLine_Unix()
    {
        ProcessSession? shown = null;
        _openProcessWindow = (session, acts) =>
        {
            shown = session;
            acts.Stop(session);   // Ctrl+K twice in the window, at once
        };
        ProcessFixtureUnix(step => step switch
        {
            1 => "/process",
            2 => "/process PROC_",   // the one session's unique prefix, any case
            // The kill lands, the registry's signal ends the read and the alert prints; then the list again shows it stopped.
            3 => Output.Contains("was stopped by you", StringComparison.Ordinal) ? "/process" : null,
            4 => "/exit",
            _ => null,
        });

        string output = await RunAsync();

        Assert.NotNull(shown);
        string id = shown!.Id;
        Assert.Contains("1 process (1 running)", output);
        Assert.Contains(id + "  running ", output);
        Assert.Contains(ProcessWindowText.ListHint, output);
        Assert.Contains("  · " + ProcessWindowText.OpenedNotice(id), output);
        Assert.Contains("  ⚡ " + id + " was stopped by you after ", output);
        Assert.Contains(id + "  stopped by you ", output);
        Assert.True(shown.StoppedByUser);
    }

    /// <summary>
    /// With the pane (later on 2026-10-05, the user's ask) the bare <c>/process</c> is <see cref="ProcessMenu"/>: Enter opens the
    /// highlighted one through the window's seam, the kill key asks, Yes stops it, and the exit is the chat's "stopped by you" line.
    /// </summary>
    [WindowsFact]
    public async Task Process_WithThePane_EnterOpens_TheKillKeyAsks_YesStops()
    {
        var shown = new List<ProcessSession>();
        _openProcessWindow = (session, _) => shown.Add(session);
        _settings.Update(d => { d.TtsOutput = false; d.ShellCommandPolicy = "yolo"; });
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        _chat.Enqueue(FakeChatClient.Call("c1", RunCommandTool.ToolName, new Dictionary<string, object?> { ["command"] = "ping -n 30 127.0.0.1 >nul", ["shell"] = "cmd", ["background"] = true }));
        _chat.EnqueueText("Started.");
        var steps = new (Func<bool> Ready, Action<ScriptedInput> Act)[]
        {
            (() => true, Line("start it")),
            (() => true, Line("/process")),
            (() => Output.Contains(ProcessMenu.Title, StringComparison.Ordinal), Key(Keys.Enter)),
            (() => true, Key(Keys.Char('k'))),
            (() => true, Key(Keys.Char('y'))),
            (() => true, Key(Keys.Enter)),
            (() => true, Key(Keys.Escape)),
            (() => Output.Contains("was stopped by you", StringComparison.Ordinal), Line("/exit")),
        };
        var input = Scripted();
        int next = 0;
        input.OnWait = () =>
        {
            if (next < steps.Length && steps[next].Ready())
            {
                steps[next++].Act(input);
            }
        };

        string output = await RunAsync();

        var session = Assert.Single(shown);
        Assert.Contains("1 process (1 running)", output);
        Assert.Contains(ProcessMenu.KillPrompt(session), output);
        Assert.Contains(ProcessMenu.StoppingNotice(session.Id), output);
        Assert.Contains("  ⚡ " + session.Id + " was stopped by you after ", output);
        Assert.True(session.StoppedByUser);
        Assert.DoesNotContain(ProcessWindowText.ListHint, output);   // the pane's keys say it now
    }

    /// <summary>
    /// The running processes' count on the lower rule (2026-10-12, the user's ask): no title before the model starts one, <c>⚡ 1</c>
    /// at the right of the rule under the draft line while it runs, and a double-click there opens <c>/process</c>'s pane.
    /// </summary>
    [WindowsFact]
    public async Task Process_TheCountOnTheLowerRule_ADoubleClickOpensTheList()
    {
        _openProcessWindow = (_, _) => { };
        _settings.Update(d => { d.TtsOutput = false; d.ShellCommandPolicy = "yolo"; });
        _console.Profile.Width = 80;
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null, () => 100);   // the input row at 100, the lower rule at 101
        _chat.Enqueue(FakeChatClient.Call("c1", RunCommandTool.ToolName, new Dictionary<string, object?> { ["command"] = "ping -n 30 127.0.0.1 >nul", ["shell"] = "cmd", ["background"] = true }));
        _chat.EnqueueText("Started.");
        string counted = ScreenPane.RuleWithTitle(ProcessWindowText.RuleTitle(1), 80);
        bool bareFirst = false;
        var steps = new (Func<bool> Ready, Action<ScriptedInput> Act)[]
        {
            (() => true, i => { bareFirst = !Output.Contains(" " + ProcessWindowText.RuleTitle(1) + " ", StringComparison.Ordinal); PushLine(i, "start it"); }),
            (() => Output.Contains(counted, StringComparison.Ordinal), i => { i.PushClick(76, 101); i.PushClick(76, 101); }),   // ⚡ 1 at columns 74–77
            (() => Output.Contains(ProcessMenu.Title, StringComparison.Ordinal), Key(Keys.Escape)),
            (() => true, Line("/exit")),
        };
        var input = Scripted();
        int next = 0;
        input.OnWait = () =>
        {
            if (next < steps.Length && steps[next].Ready())
            {
                steps[next++].Act(input);
            }
        };

        string output = await RunAsync();

        Assert.True(bareFirst);
        Assert.Equal(Rule80() + " ⚡ 1 ─", counted);
        Assert.Contains(ProcessMenu.Title, output);
        Assert.Contains("1 process (1 running)", output);

        static string Rule80() => new('─', 73);
    }

    /// <summary>
    /// A lower-rule double-click is paired by when it was pressed (2026-12-11, the user's report: during downloads a quick pair on 📥 was handled
    /// over half a second apart and opened nothing): pressed 200 ms apart, the second read 900 ms after the first, it still opens the list.
    /// </summary>
    [WindowsFact]
    public async Task Process_ADoubleClickReadLate_PairsByItsPressTime()
    {
        _openProcessWindow = (_, _) => { };
        _settings.Update(d => { d.TtsOutput = false; d.ShellCommandPolicy = "yolo"; });
        _console.Profile.Width = 80;
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null, () => 100);
        _chat.Enqueue(FakeChatClient.Call("c1", RunCommandTool.ToolName, new Dictionary<string, object?> { ["command"] = "ping -n 30 127.0.0.1 >nul", ["shell"] = "cmd", ["background"] = true }));
        _chat.EnqueueText("Started.");
        string counted = ScreenPane.RuleWithTitle(ProcessWindowText.RuleTitle(1), 80);
        long pressed = 0;
        var steps = new (Func<bool> Ready, Action<ScriptedInput> Act)[]
        {
            (() => true, i => PushLine(i, "start it")),
            (() => Output.Contains(counted, StringComparison.Ordinal), i => { pressed = _time.GetTimestamp() + 1; i.PushClick(76, 101, at: pressed); }),   // one tick ahead of the clock: read as now, never as no stamp
            (() => true, i =>
            {
                _time.Advance(TimeSpan.FromMilliseconds(900));   // the loop busy: the second click read late
                i.PushClick(76, 101, at: Math.Max(1, pressed - 1) + TimeSpan.FromMilliseconds(200).Ticks);
            }),
            (() => Output.Contains(ProcessMenu.Title, StringComparison.Ordinal), Key(Keys.Escape)),
            (() => true, Line("/exit")),
        };
        var input = Scripted();
        int next = 0;
        input.OnWait = () =>
        {
            if (next < steps.Length && steps[next].Ready())
            {
                steps[next++].Act(input);
            }
        };

        string output = await RunAsync();

        Assert.Contains(ProcessMenu.Title, output);
    }

    /// <summary>The Unix twin of <see cref="Process_WithThePane_EnterOpens_TheKillKeyAsks_YesStops"/> (2026-10-06, the macOS build): a zsh child, not cmd.exe.</summary>
    [UnixFact]
    public async Task Process_WithThePane_EnterOpens_TheKillKeyAsks_YesStops_Unix()
    {
        var shown = new List<ProcessSession>();
        _openProcessWindow = (session, _) => shown.Add(session);
        _settings.Update(d => { d.TtsOutput = false; d.ShellCommandPolicy = "yolo"; });
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        _chat.Enqueue(FakeChatClient.Call("c1", RunCommandTool.ToolName, new Dictionary<string, object?> { ["command"] = "sleep 30", ["shell"] = "zsh", ["background"] = true }));
        _chat.EnqueueText("Started.");
        var steps = new (Func<bool> Ready, Action<ScriptedInput> Act)[]
        {
            (() => true, Line("start it")),
            (() => true, Line("/process")),
            (() => Output.Contains(ProcessMenu.Title, StringComparison.Ordinal), Key(Keys.Enter)),
            (() => true, Key(Keys.Char('k'))),
            (() => true, Key(Keys.Char('y'))),
            (() => true, Key(Keys.Enter)),
            (() => true, Key(Keys.Escape)),
            (() => Output.Contains("was stopped by you", StringComparison.Ordinal), Line("/exit")),
        };
        var input = Scripted();
        int next = 0;
        input.OnWait = () =>
        {
            if (next < steps.Length && steps[next].Ready())
            {
                steps[next++].Act(input);
            }
        };

        string output = await RunAsync();

        var session = Assert.Single(shown);
        Assert.Contains("1 process (1 running)", output);
        Assert.Contains(ProcessMenu.KillPrompt(session), output);
        Assert.Contains(ProcessMenu.StoppingNotice(session.Id), output);
        Assert.Contains("  ⚡ " + session.Id + " was stopped by you after ", output);
        Assert.True(session.StoppedByUser);
        Assert.DoesNotContain(ProcessWindowText.ListHint, output);   // the pane's keys say it now
    }

    /// <summary>The toolbar's ⚡ (2026-10-05, the user's ask): a double-click runs the bare <c>/process</c>, none yet its line.</summary>
    [Fact]
    public async Task Process_TheToolbarsHourglass_RunsTheBareCommand()
    {
        _settings.Update(d => { d.TtsOutput = false; d.ToolbarItems = [ToolbarItems.Process]; });
        _geometry = new ScreenGeometry(() => null, () => 100);   // the toolbar at 103, ⚡ at 0
        StepsWhenIdle(input => input.PushClick(0, 103), input => input.PushClick(1, 103), Key(Keys.Escape), Line("/exit"));   // none yet is the pane's one row (2026-10-07)

        string output = await RunAsync();

        Assert.Contains("▸ " + ProcessWindowText.NoneYet + "\n", output);
    }

    [WindowsFact]
    public async Task Process_WithNoWindowHere_SaysSo()
    {
        ProcessFixture(step => step switch
        {
            1 => "/process proc_",
            2 => "/exit",
            _ => null,
        });

        string output = await RunAsync();

        Assert.Contains("  ✗ " + ProcessWindowText.UnavailableHere, output);
    }

    /// <summary>The Unix twin of <see cref="Process_WithNoWindowHere_SaysSo"/> (2026-10-06, the macOS build): a zsh child, not cmd.exe.</summary>
    [UnixFact]
    public async Task Process_WithNoWindowHere_SaysSo_Unix()
    {
        ProcessFixtureUnix(step => step switch
        {
            1 => "/process proc_",
            2 => "/exit",
            _ => null,
        });

        string output = await RunAsync();

        Assert.Contains("  ✗ " + ProcessWindowText.UnavailableHere, output);
    }

    [WindowsFact]
    public async Task Process_AWindowThatFails_IsItsError()
    {
        _openProcessWindow = (_, _) => throw new InvalidOperationException("no thread");
        ProcessFixture(step => step switch
        {
            1 => "/process proc_",
            2 => "/exit",
            _ => null,
        });

        string output = await RunAsync();

        Assert.Contains("  ✗ " + ProcessWindowText.WindowFailedError("no thread"), output);
        Assert.DoesNotContain("in the process window", output);
    }

    /// <summary>The Unix twin of <see cref="Process_AWindowThatFails_IsItsError"/> (2026-10-06, the macOS build): a zsh child, not cmd.exe.</summary>
    [UnixFact]
    public async Task Process_AWindowThatFails_IsItsError_Unix()
    {
        _openProcessWindow = (_, _) => throw new InvalidOperationException("no thread");
        ProcessFixtureUnix(step => step switch
        {
            1 => "/process proc_",
            2 => "/exit",
            _ => null,
        });

        string output = await RunAsync();

        Assert.Contains("  ✗ " + ProcessWindowText.WindowFailedError("no thread"), output);
        Assert.DoesNotContain("in the process window", output);
    }

    /// <summary>
    /// A model's run streamed in the transcript (2026-12-07, review #1): the view's lines arrive on the tool's flow while the turn task drains
    /// them as posted acts, and the fold lands before the reply's next words, with no failed act.
    /// </summary>
    [WindowsFact]
    public async Task TranscriptCommandOutput_AModelRun_IsPostedToTheTurnTask_AndFoldsBeforeTheReply()
    {
        _settings.Update(d => { d.TtsOutput = false; d.ShellCommandPolicy = "yolo"; d.TranscriptCommandOutput = true; });
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        _chat.Enqueue(FakeChatClient.Call("c1", RunCommandTool.ToolName, new Dictionary<string, object?> { ["command"] = "for /L %i in (1,1,300) do @echo line %i", ["shell"] = "cmd" }));
        _chat.EnqueueText("Counted.");
        var steps = new (Func<bool> Ready, Action<ScriptedInput> Act)[]
        {
            (() => true, Line("count")),
            (() => Output.Contains("Counted.", StringComparison.Ordinal), Line("/exit")),
        };
        var input = Scripted();
        int next = 0;
        input.OnWait = () =>
        {
            if (next < steps.Length && steps[next].Ready())
            {
                steps[next++].Act(input);
            }
        };

        string output = await RunAsync();

        string fold = ShellText.OutputFoldSummary(300, "cmd", expanded: false);
        int folded = output.IndexOf(fold, StringComparison.Ordinal);
        Assert.True(folded >= 0, output);
        Assert.True(output.IndexOf("Counted.", folded, StringComparison.Ordinal) > folded);
        Assert.DoesNotContain("A mid-turn command failed", output);
    }

    /// <summary>
    /// A background run the model's process wait holds the turn on streams too (2026-12-07, the user's ask): from the lines it hasn't polled,
    /// cut with the note that names /process (it spills nothing), folded to the lines printed since before the reply's next words.
    /// </summary>
    [WindowsFact]
    public async Task TranscriptCommandOutput_AWaitedBackgroundRun_StreamsAndFolds()
    {
        _settings.Update(d => { d.TtsOutput = false; d.ShellCommandPolicy = "yolo"; d.TranscriptCommandOutput = true; d.ShellOutputMaxChars = NeonSidekick.Settings.AppSettingsData.MinShellOutputMaxChars; });
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        _chat.Enqueue(FakeChatClient.Call("c1", RunCommandTool.ToolName, new Dictionary<string, object?> { ["command"] = "for /L %i in (1,1,300) do @echo line %i", ["shell"] = "cmd", ["background"] = true }));
        _chat.Enqueue(FakeChatClient.Call("c2", ProcessTool.ToolName, new Dictionary<string, object?> { ["action"] = "wait", ["session_id"] = "proc_", ["timeout"] = 60 }));
        _chat.EnqueueText("Counted.");
        var steps = new (Func<bool> Ready, Action<ScriptedInput> Act)[]
        {
            (() => true, Line("count")),
            (() => Output.Contains("Counted.", StringComparison.Ordinal), Line("/exit")),
        };
        var input = Scripted();
        int next = 0;
        input.OnWait = () =>
        {
            if (next < steps.Length && steps[next].Ready())
            {
                steps[next++].Act(input);
            }
        };

        string output = await RunAsync();

        Assert.Contains(ShellText.CmdOutputCutWaited(NeonSidekick.Settings.AppSettingsData.MinShellOutputMaxChars), output);
        string fold = ShellText.OutputFoldSummary(300, "cmd", expanded: false);
        int folded = output.IndexOf(fold, StringComparison.Ordinal);
        Assert.True(folded >= 0, output);
        Assert.True(output.IndexOf("Counted.", folded, StringComparison.Ordinal) > folded);
        Assert.DoesNotContain("A mid-turn command failed", output);
    }

    /// <summary>The Unix twin of <see cref="TranscriptCommandOutput_AModelRun_IsPostedToTheTurnTask_AndFoldsBeforeTheReply"/> (2026-12-08, review #58): zsh's loop.</summary>
    [UnixFact]
    public async Task TranscriptCommandOutput_AModelRun_IsPostedToTheTurnTask_AndFoldsBeforeTheReply_Unix()
    {
        _settings.Update(d => { d.TtsOutput = false; d.ShellCommandPolicy = "yolo"; d.TranscriptCommandOutput = true; });
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        _chat.Enqueue(FakeChatClient.Call("c1", RunCommandTool.ToolName, new Dictionary<string, object?> { ["command"] = "for i in {1..300}; do echo line $i; done", ["shell"] = "zsh" }));
        _chat.EnqueueText("Counted.");
        var steps = new (Func<bool> Ready, Action<ScriptedInput> Act)[]
        {
            (() => true, Line("count")),
            (() => Output.Contains("Counted.", StringComparison.Ordinal), Line("/exit")),
        };
        var input = Scripted();
        int next = 0;
        input.OnWait = () =>
        {
            if (next < steps.Length && steps[next].Ready())
            {
                steps[next++].Act(input);
            }
        };

        string output = await RunAsync();

        string fold = ShellText.OutputFoldSummary(300, "zsh", expanded: false);
        int folded = output.IndexOf(fold, StringComparison.Ordinal);
        Assert.True(folded >= 0, output);
        Assert.True(output.IndexOf("Counted.", folded, StringComparison.Ordinal) > folded);
        Assert.DoesNotContain("A mid-turn command failed", output);
    }

    /// <summary>The Unix twin of <see cref="TranscriptCommandOutput_AWaitedBackgroundRun_StreamsAndFolds"/> (2026-12-08, review #58).</summary>
    [UnixFact]
    public async Task TranscriptCommandOutput_AWaitedBackgroundRun_StreamsAndFolds_Unix()
    {
        _settings.Update(d => { d.TtsOutput = false; d.ShellCommandPolicy = "yolo"; d.TranscriptCommandOutput = true; d.ShellOutputMaxChars = NeonSidekick.Settings.AppSettingsData.MinShellOutputMaxChars; });
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        _chat.Enqueue(FakeChatClient.Call("c1", RunCommandTool.ToolName, new Dictionary<string, object?> { ["command"] = "for i in {1..300}; do echo line $i; done", ["shell"] = "zsh", ["background"] = true }));
        _chat.Enqueue(FakeChatClient.Call("c2", ProcessTool.ToolName, new Dictionary<string, object?> { ["action"] = "wait", ["session_id"] = "proc_", ["timeout"] = 60 }));
        _chat.EnqueueText("Counted.");
        var steps = new (Func<bool> Ready, Action<ScriptedInput> Act)[]
        {
            (() => true, Line("count")),
            (() => Output.Contains("Counted.", StringComparison.Ordinal), Line("/exit")),
        };
        var input = Scripted();
        int next = 0;
        input.OnWait = () =>
        {
            if (next < steps.Length && steps[next].Ready())
            {
                steps[next++].Act(input);
            }
        };

        string output = await RunAsync();

        Assert.Contains(ShellText.CmdOutputCutWaited(NeonSidekick.Settings.AppSettingsData.MinShellOutputMaxChars), output);
        string fold = ShellText.OutputFoldSummary(300, "zsh", expanded: false);
        int folded = output.IndexOf(fold, StringComparison.Ordinal);
        Assert.True(folded >= 0, output);
        Assert.True(output.IndexOf("Counted.", folded, StringComparison.Ordinal) > folded);
        Assert.DoesNotContain("A mid-turn command failed", output);
    }

    /// <summary>
    /// The list card and the argument list read both lists at once (2026-12-07, review #41): every run once, the foreground first.
    /// </summary>
    [WindowsFact]
    public async Task Process_ListedRuns_NamesEachRunOnce_TheForegroundFirst()
    {
        var interpreters = new Interpreters(_ => null);
        ProcessLaunch Launch() => ShellCommandLine.For(ShellKind.Cmd, "ping -n 30 127.0.0.1 >nul", interpreters.Locate(ShellKind.Cmd)!, Path.GetTempPath());
        var runner = new ShellRunner(TimeProvider.System);
        using var registry = new ProcessRegistry(runner, new Random(5), () => { });
        await using var foreground = runner.Start(Launch(), "run_0a0b0c", owner: ForegroundOwner.RunCommand);
        var background = registry.Start(Launch(), notify: false);
        try
        {
            Assert.Equal(new[] { foreground, background }, ChatScreen.ListedRuns(registry));
        }
        finally
        {
            registry.StopByUser(background);
            foreground.Kill();
        }
    }

    /// <summary>The Unix twin of <see cref="Process_ListedRuns_NamesEachRunOnce_TheForegroundFirst"/> (2026-12-08, review #58): zsh's <c>sleep</c>.</summary>
    [UnixFact]
    public async Task Process_ListedRuns_NamesEachRunOnce_TheForegroundFirst_Unix()
    {
        var interpreters = new Interpreters(_ => null);
        ProcessLaunch Launch() => ShellCommandLine.For(ShellKind.Zsh, "sleep 30", interpreters.Locate(ShellKind.Zsh)!, Path.GetTempPath());
        var runner = new ShellRunner(TimeProvider.System);
        using var registry = new ProcessRegistry(runner, new Random(5), () => { });
        await using var foreground = runner.Start(Launch(), "run_0a0b0c", owner: ForegroundOwner.RunCommand);
        var background = registry.Start(Launch(), notify: false);
        try
        {
            Assert.Equal(new[] { foreground, background }, ChatScreen.ListedRuns(registry));
        }
        finally
        {
            registry.StopByUser(background);
            foreground.Kill();
        }
    }

    [Fact]
    public void Process_ArgumentList_OffersTheIds_WithTheirNotes()
    {
        var sources = new ChatScreen.ArgumentSources(() => [], "default", [], _ => [], _ => new Files.MentionResult(Files.FileOutcome.Ok, [], false), _ => new Files.MentionResult(Files.FileOutcome.Ok, [], false),
            Processes: () => [new("proc_3f2a1b", "running · npm run dev"), new("proc_aa0001", "exited 0 · npm test")]);

        Assert.Equal(["proc_3f2a1b", "proc_aa0001"], ChatScreen.ArgumentItems("/process", "", sources).Select(i => i.Text));
        var one = Assert.Single(ChatScreen.ArgumentItems("/process", "proc_3", sources));
        Assert.Equal(new CompletionItem("proc_3f2a1b", "running · npm run dev"), one);
        Assert.Empty(ChatScreen.ArgumentItems("/process", "proc_3f2a1b x", sources));
        Assert.Empty(ChatScreen.ArgumentItems("/process", "", sources with { Processes = null }));
    }
}

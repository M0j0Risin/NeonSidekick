using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Settings;
using NeonSidekick.Shell;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.Viewer;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

/// <summary>
/// The runner, the registry, the <c>process</c> tool and the <c>/process</c> pane over real <c>zsh</c> children (2026-10-06, the
/// macOS build): the Unix twins of <see cref="ShellRunnerTests"/>, <see cref="ProcessToolTests"/>, <see cref="ProcessMenuTests"/>
/// and <see cref="ProcessWindowTests"/>' registry parts, which run <c>cmd.exe</c> lines and are Windows-only. The same shapes, a
/// Unix shell's words; skipped on Windows.
/// </summary>
public sealed class ProcessUnixTests : IDisposable
{
    private const string Sleeper = "sleep 30";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
    private readonly ManualTimeProvider _time = new();
    private readonly AppSettingsData _settings = new();
    private readonly Interpreters _interpreters = new(_ => null);
    private readonly ShellRunner _runner;
    private readonly ProcessRegistry _registry;
    private readonly ProcessTool _tool;
    private readonly CommandGate _gate;
    private readonly Files.WorkingDirectory _files;
    private int _signals;

    public ProcessUnixTests()
    {
        Directory.CreateDirectory(_dir);
        _gate = new CommandGate(() => _settings, new CommandAllowList(() => [], _ => { }), null);
        _runner = new ShellRunner(_time);
        _registry = new ProcessRegistry(_runner, new Random(7), () => Interlocked.Increment(ref _signals));
        _files = new Files.WorkingDirectory(() => _dir, _time);
        _tool = new ProcessTool(_registry, _files, () => _settings, _gate);
    }

    public void Dispose()
    {
        _registry.Dispose();
        GitAccessTests.DeleteTree(_dir);
    }

    private ProcessLaunch Zsh(string command) => ShellCommandLine.For(ShellKind.Zsh, command, _interpreters.Locate(ShellKind.Zsh)!, _dir);

    private ProcessSession Start(string command, bool notify = false) => _registry.Start(Zsh(command), notify);

    private static AIFunctionArguments Args(params (string Name, object? Value)[] pairs) => new(pairs.ToDictionary(p => p.Name, p => p.Value));

    private async Task<string> Invoke(params (string Name, object? Value)[] pairs) => (string)(await _tool.InvokeAsync(Args(pairs)))!;

    private static async Task Exit(ProcessSession session)
    {
        await session.Exited.WaitAsync(TimeSpan.FromSeconds(60));
        await session.Watched.WaitAsync(TimeSpan.FromSeconds(60));   // the registry's watcher, done
    }

    // ── ShellRunner ─────────────────────────────────────────────────────────

    [UnixFact]
    public async Task Runner_Echo_ExitCode_Stderr_AndUtf8_ComeThrough()
    {
        using var session = _runner.Start(Zsh("echo ü; echo err >&2; exit 3"), "run_000001");
        session.CloseInput();

        Assert.Equal(3, await session.Exited.WaitAsync(TimeSpan.FromSeconds(60)));
        Assert.Equal(["ü"], session.Output.Lines().Where(l => !l.IsError).Select(l => l.Text));
        Assert.Equal(["err"], session.Output.Lines().Where(l => l.IsError).Select(l => l.Text));
        Assert.Equal("zsh", session.Kind);
        Assert.True(session.Pid > 0);
        Assert.False(session.Killed);
    }

    /// <summary>The Unix twin of <see cref="ShellRunnerTests.WatchAsync_AnExitedRun_ReturnsTrue_EvenWithACancelledToken"/> (2026-12-07, review #58).</summary>
    [UnixFact]
    public async Task Runner_WatchAsync_AnExitedRun_ReturnsTrue_EvenWithACancelledToken()
    {
        using var session = _runner.Start(Zsh("echo hi"), "run_000015");
        session.CloseInput();
        await session.Exited.WaitAsync(TimeSpan.FromSeconds(60));
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        int draws = 0;

        Assert.True(await session.WatchAsync(TimeSpan.FromSeconds(10), ProcessSession.DrawInterval, () => draws++, cts.Token));
        Assert.Equal(1, draws);
    }

    [UnixFact]
    public async Task Runner_ReadsStdin_UntilItIsClosed()
    {
        using var session = _runner.Start(Zsh("read name; echo hello $name"), "run_000002");
        Assert.True(await session.WriteAsync("world\n", CancellationToken.None));
        session.CloseInput();

        Assert.Equal(0, await session.Exited.WaitAsync(TimeSpan.FromSeconds(60)));
        Assert.Equal("hello world", session.Output.Lines()[^1].Text);
        Assert.False(await session.WriteAsync("late\n", CancellationToken.None));
    }

    [UnixFact]
    public async Task Runner_Kill_EndsAWaitingChild_AndDisposeKillsARunningOne()
    {
        using var session = _runner.Start(Zsh(Sleeper), "run_000003");
        session.CloseInput();
        var wait = session.WaitAsync(TimeSpan.FromSeconds(10), CancellationToken.None);
        _time.Advance(TimeSpan.FromSeconds(11));
        Assert.False(await wait.WaitAsync(TimeSpan.FromSeconds(30)));
        session.Kill();
        await session.Exited.WaitAsync(TimeSpan.FromSeconds(60));
        Assert.True(session.Killed);
        Assert.NotEqual(0, session.ExitCode);

        var disposed = _runner.Start(Zsh(Sleeper), "run_000004");
        disposed.Dispose();
        Assert.True(disposed.Killed);
        Assert.NotEqual(0, await disposed.Exited.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    // ── The process tool ────────────────────────────────────────────────────

    [UnixFact]
    public async Task List_Poll_AndClose_FollowAChild()
    {
        var session = Start("echo one; echo two");
        await Exit(session);

        Assert.Equal("1 process (0 running)\n" + session.Id + "  exit 0    0.0 s     zsh        echo one; echo two", await Invoke(("action", "list")));
        Assert.Equal(session.Id + " exited 0 after 0.0 s (zsh): echo one; echo two — 2 new lines\none\ntwo", await Invoke(("action", "poll"), ("session_id", session.Id[..7])));
        Assert.Equal("closed " + session.Id + " (exit 0, 2 lines forgotten)", await Invoke(("action", "close"), ("session_id", session.Id)));
        Assert.Empty(_registry.List());
    }

    [UnixFact]
    public async Task Log_IsANumberedWindow_AndPollKeepsHeadAndTail()
    {
        const string Lines = "for i in {1..6000}; do echo line $i; done";
        var session = Start(Lines);
        await Exit(session);
        Assert.Equal(session.Id + " lines 5,999-6,000 of 6,000 (exit 0): " + Lines + "\n(lines 1-1,000 are gone: the log keeps the last 5,000)\nline 5999\nline 6000",
            await Invoke(("action", "log"), ("session_id", session.Id), ("limit", 2)));

        _settings.ShellOutputMaxChars = 2000;
        const string Fewer = "for i in {1..400}; do echo line $i; done";
        var capped = Start(Fewer);
        await Exit(capped);
        string poll = await Invoke(("action", "poll"), ("session_id", capped.Id));
        Assert.StartsWith(capped.Id + " exited 0 after 0.0 s (zsh): " + Fewer + " — 400 new lines — output cut\nline 1\n", poll);
        Assert.EndsWith("\nline 400", poll);
    }

    [UnixFact]
    public async Task Wait_Kill_Write_AndSubmit_OverARunningChild_ThePoliceReadingUnixPaths()
    {
        const string ReadLine = "read name; echo hello $name";
        var session = Start(ReadLine);
        Assert.Equal("sent 3 characters to " + session.Id, await Invoke(("action", "write"), ("session_id", session.Id), ("data", "wor")));
        Assert.Equal("sent a line to " + session.Id, await Invoke(("action", "submit"), ("session_id", session.Id), ("data", "ld")));
        Assert.Equal(session.Id + " exited 0 after 0.0 s (zsh): " + ReadLine + " — 1 new line\nhello world", await Invoke(("action", "wait"), ("session_id", session.Id), ("timeout", 30)));

        var typed = Start(ReadLine);
        Assert.Equal("Error: outside the working directory: '/etc' — a command or a script may only name paths under it. Do not try another way to reach it; tell the user it was refused.", await Invoke(("action", "submit"), ("session_id", typed.Id), ("data", "cd /etc")));
        Assert.Equal("Error: outside the working directory: '..' — a command or a script may only name paths under it. Do not try another way to reach it; tell the user it was refused.", await Invoke(("action", "write"), ("session_id", typed.Id), ("data", "cd ..")));
        Assert.Equal("sent a line to " + typed.Id, await Invoke(("action", "submit"), ("session_id", typed.Id), ("data", "sub")));
        Assert.Equal(typed.Id + " exited 0 after 0.0 s (zsh): " + ReadLine + " — 1 new line\nhello sub", await Invoke(("action", "wait"), ("session_id", typed.Id), ("timeout", 30)));
        Assert.Equal(["cd /etc", "cd .."], _gate.Refusals);

        var sleeper = Start(Sleeper);
        var wait = _tool.InvokeAsync(Args(("action", "wait"), ("session_id", sleeper.Id), ("timeout", 5)));
        await Task.Delay(100);
        _time.Advance(TimeSpan.FromSeconds(6));
        Assert.Equal(sleeper.Id + " still running after 5 s (zsh): " + Sleeper + " — no new output\n(no output)", (string)(await wait.AsTask().WaitAsync(TimeSpan.FromSeconds(30)))!);
        Assert.Matches("^killed " + sleeper.Id + " \\(zsh, pid [0-9]+\\) after 6\\.0 s: sleep 30$", await Invoke(("action", "kill"), ("session_id", sleeper.Id)));
        Assert.True(sleeper.Killed);
    }

    [UnixFact]
    public async Task Notify_AmbiguousIds_Eviction_AndTheRunningCap()
    {
        var a = Start("echo a");
        var loud = Start("echo l; exit 3", notify: true);
        await Exit(a);
        await Exit(loud);
        Assert.Equal("Error: 'proc_' matches 2 processes: " + a.Id + ", " + loud.Id, await Invoke(("action", "poll"), ("session_id", "proc_")));
        Assert.True(_registry.TryTakeAlert(out var alert));
        Assert.Equal(loud.Id + " exited 3 after 0.0 s: echo l; exit 3", ShellText.AlertLine(alert));
        Assert.Equal([loud.Id], _registry.PeekNotes());   // a peek leaves the note for the turn (2026-11-24, review #58)
        Assert.Equal([loud.Id], _registry.TakeNotes());
        Assert.Empty(_registry.PeekNotes());

        for (int i = 0; i < ProcessRegistry.MaxKept; i++)
        {
            await Exit(Start("exit 0"));
        }

        Assert.DoesNotContain(a, _registry.List());

        var sleepers = new List<ProcessSession>();
        for (int i = 0; i < ProcessRegistry.MaxRunning; i++)
        {
            sleepers.Add(Start(Sleeper));
        }

        Assert.Equal("Error: too many background processes (16); kill or close one", Assert.Throws<ShellStartException>(() => Start("echo no")).Message);
        _registry.Dispose();
        foreach (var sleeper in sleepers)
        {
            Assert.True(sleeper.Killed);
            await sleeper.Exited.WaitAsync(TimeSpan.FromSeconds(15));
        }
    }

    /// <summary>The Unix twin of <see cref="ProcessToolTests.Poll_ShowsAPromptWithoutItsNewline"/> (2026-10-12): zsh's <c>printf</c> and <c>read -r</c>.</summary>
    [UnixFact]
    public async Task Poll_ShowsAPromptWithoutItsNewline_Unix()
    {
        const string Prompt = "printf 'Name? '; read -r name; echo hello $name";
        var session = Start(Prompt);
        var until = DateTime.UtcNow.AddSeconds(30);
        while (session.Output.Unfinished().Count == 0 && DateTime.UtcNow < until)
        {
            await Task.Delay(20);
        }

        Assert.Equal(session.Id + " running for 0.0 s (zsh): " + Prompt + " — 1 new line\nName? ", await Invoke(("action", "poll"), ("session_id", session.Id)));
        Assert.EndsWith("\nName? ", await Invoke(("action", "log"), ("session_id", session.Id)));
        Assert.Equal("sent a line to " + session.Id, await Invoke(("action", "submit"), ("session_id", session.Id), ("data", "bob")));
        Assert.Equal(session.Id + " exited 0 after 0.0 s (zsh): " + Prompt + " — 1 new line\nName? hello bob", await Invoke(("action", "wait"), ("session_id", session.Id), ("timeout", 30)));
    }

    /// <summary>The Unix twin of <see cref="ProcessToolTests.Dispose_KillsEveryRunningChild_AndWaitsForThemTogether"/> (2026-10-12).</summary>
    [UnixFact]
    public void Dispose_KillsEveryRunningChild_AndWaitsForThemTogether_Unix()
    {
        var sessions = Enumerable.Range(0, 4).Select(_ => Start("sleep 60")).ToList();
        var clock = System.Diagnostics.Stopwatch.StartNew();

        _registry.Dispose();

        Assert.All(sessions, s => Assert.True(s.HasExited && s.Killed));
        Assert.True(clock.Elapsed < ProcessSession.DisposeGrace, clock.Elapsed.ToString());
        Assert.Empty(_registry.List());
    }

    /// <summary>The Unix twin of <see cref="ProcessToolTests.Wait_Until_ReturnsWhenALineHoldsTheText"/> (2026-10-12): <c>sleep</c> for cmd's <c>ping</c>, <c>read -r</c> for <c>set /p</c>.</summary>
    [UnixFact]
    public async Task Wait_Until_ReturnsWhenALineHoldsTheText_Unix()
    {
        const string Server = "echo starting; sleep 1; echo Listening on 8080; sleep 60";
        var session = Start(Server);
        Assert.Equal(
            session.Id + " running for 0.0 s, 'LISTENING' seen (zsh): " + Server + " — 2 new lines\nstarting\nListening on 8080",
            await Invoke(("action", "wait"), ("session_id", session.Id), ("timeout", 60), ("until", "LISTENING")));
        Assert.False(session.HasExited);

        // Seen, but not polled yet: the next wait for it returns at once; once polled, it is not new.
        var early = Start("echo ready; sleep 60");
        while (early.Output.TotalLines == 0)
        {
            await Task.Delay(20);
        }

        Assert.Contains("'ready' seen", await Invoke(("action", "wait"), ("session_id", early.Id), ("until", "ready")));
        var again = _tool.InvokeAsync(Args(("action", "wait"), ("session_id", early.Id), ("timeout", 5), ("until", "ready")));
        await Task.Delay(100);
        Assert.False(again.IsCompleted);
        _time.Advance(TimeSpan.FromSeconds(6));
        Assert.StartsWith(early.Id + " still running after 5 s", (string)(await again.AsTask().WaitAsync(TimeSpan.FromSeconds(30)))!);

        // A prompt with no newline is matched too.
        const string Prompt = "printf 'Your name? '; read -r name; echo hello $name";
        var prompt = Start(Prompt);
        Assert.EndsWith("'name?' seen (zsh): " + Prompt + " — 1 new line\nYour name? ", await Invoke(("action", "wait"), ("session_id", prompt.Id), ("timeout", 60), ("until", "name?")));
        Assert.Equal("Error: timeout must be 1 to 600 for wait", await Invoke(("action", "wait"), ("session_id", prompt.Id), ("timeout", 0), ("until", "x")));
        foreach (var running in new[] { session, early, prompt })
        {
            running.Kill();
        }
    }

    /// <summary>The Unix twin of <see cref="ProcessToolTests.Wait_StreamsFromThePollCursor_WithoutMovingIt"/> (2026-12-07): <c>sleep</c> for cmd's <c>ping</c>.</summary>
    [UnixFact]
    public async Task Wait_StreamsFromThePollCursor_WithoutMovingIt_Unix()
    {
        var session = Start("echo one; sleep 1; echo two; echo three");
        while (session.Output.TotalLines == 0)
        {
            await Task.Delay(20);
        }

        Assert.Contains("one", await Invoke(("action", "poll"), ("session_id", session.Id)));
        var view = new FakeShellRunView();
        var calls = new List<(long Start, bool Waiting)>();
        var tool = new ProcessTool(_registry, _files, () => _settings, _gate) { Watching = (s, start) => { calls.Add((start, s.ModelWaiting)); return view; } };
        string waited = (string)(await tool.InvokeAsync(Args(("action", "wait"), ("session_id", session.Id), ("timeout", 60))))!;

        Assert.Equal([(1L, true)], calls);
        Assert.Equal(["two", "three"], view.Lines);
        Assert.Equal(1, view.Ended);
        Assert.False(view.LinesAfterEnd);
        Assert.Equal(["two", "three"], waited.Split('\n').Skip(1));
        Assert.False(session.ModelWaiting);
    }

    /// <summary>
    /// The Unix twin of <see cref="ProcessToolTests.Wait_DrawsTheUnfinishedPrompt_AndTellsTheViewOfDroppedLines"/> (2026-12-08, review #58):
    /// <c>printf</c> for <c>set /p</c>, <c>seq</c> for the <c>for /L</c> loop.
    /// </summary>
    [UnixFact]
    public async Task Wait_DrawsTheUnfinishedPrompt_AndTellsTheViewOfDroppedLines_Unix()
    {
        var session = Start("printf 'ready? '; sleep 60");
        var view = new FakeShellRunView();
        var tool = new ProcessTool(_registry, _files, () => _settings, _gate) { Watching = (_, _) => view };
        Assert.Contains("'ready?' seen", (string)(await tool.InvokeAsync(Args(("action", "wait"), ("session_id", session.Id), ("timeout", 60), ("until", "ready?"))))!);
        Assert.Equal(["ready?"], view.Lines.Select(l => l.Trim()));
        Assert.Equal(0, view.Gaps);
        session.Kill();

        var chatty = Start("seq 1 " + (OutputBuffer.DefaultMaxLines + 50).ToString(System.Globalization.CultureInfo.InvariantCulture));
        await chatty.Exited.WaitAsync(TimeSpan.FromSeconds(120));
        var dropped = new FakeShellRunView();
        var reader = new ProcessTool(_registry, _files, () => _settings, _gate) { Watching = (_, _) => dropped };
        await reader.InvokeAsync(Args(("action", "wait"), ("session_id", chatty.Id), ("timeout", 5)));
        Assert.Equal(chatty.Output.FirstKeptLine - 1, dropped.Gaps);
        Assert.True(dropped.Gaps >= 50);
        Assert.Equal(OutputBuffer.DefaultMaxLines, dropped.Lines.Count);
    }

    /// <summary>The Unix twin of <see cref="ProcessToolTests.Wait_EndsItsViewAndItsFlag_OnTimeoutUntilAndCancel"/> (2026-12-08, review #58).</summary>
    [UnixFact]
    public async Task Wait_EndsItsViewAndItsFlag_OnTimeoutUntilAndCancel_Unix()
    {
        var session = Start("echo ready; sleep 60");
        var view = new FakeShellRunView();
        var tool = new ProcessTool(_registry, _files, () => _settings, _gate) { Watching = (_, _) => view };

        Assert.Contains("'ready' seen", (string)(await tool.InvokeAsync(Args(("action", "wait"), ("session_id", session.Id), ("timeout", 60), ("until", "ready"))))!);
        Assert.Equal(1, view.Ended);
        Assert.False(session.ModelWaiting);

        var timed = tool.InvokeAsync(Args(("action", "wait"), ("session_id", session.Id), ("timeout", 5)));
        await Task.Delay(100);
        Assert.True(session.ModelWaiting);
        _time.Advance(TimeSpan.FromSeconds(6));
        Assert.StartsWith(session.Id + " still running after 5 s", (string)(await timed.AsTask().WaitAsync(TimeSpan.FromSeconds(30)))!);
        Assert.Equal(2, view.Ended);
        Assert.False(session.ModelWaiting);

        using var esc = new CancellationTokenSource();
        var cancelled = tool.InvokeAsync(Args(("action", "wait"), ("session_id", session.Id), ("timeout", 60)), esc.Token);
        await Task.Delay(100);
        esc.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled.AsTask().WaitAsync(TimeSpan.FromSeconds(30)));
        Assert.Equal(3, view.Ended);
        Assert.False(session.ModelWaiting);
        Assert.False(session.HasExited);
        Assert.False(view.LinesAfterEnd);
        session.Kill();
    }

    /// <summary>The Unix twin of <see cref="ProcessToolTests.ASeenEnding_SeedsNoPoll_AndOneNotReadWhole_StillDoes"/> (2026-12-07).</summary>
    [UnixFact]
    public async Task ASeenEnding_SeedsNoPoll_AndOneNotReadWhole_StillDoes_Unix()
    {
        var waited = Start("echo w; exit 2", notify: true);
        Assert.StartsWith(waited.Id + " exited 2", await Invoke(("action", "wait"), ("session_id", waited.Id), ("timeout", 60)));
        await Exit(waited);
        Assert.Empty(_registry.TakeNotes());
        Assert.True(_registry.TryTakeAlert(out _));

        var logged = Start("echo l", notify: true);
        await Exit(logged);
        await Invoke(("action", "log"), ("session_id", logged.Id));
        var killed = Start(Sleeper, notify: true);
        Assert.StartsWith("killed " + killed.Id, await Invoke(("action", "kill"), ("session_id", killed.Id)));
        await Exit(killed);
        Assert.Equal([logged.Id, killed.Id], _registry.TakeNotes());

        var raced = Start(Sleeper, notify: true);
        _registry.Seen(raced);
        raced.Kill();
        await Exit(raced);
        Assert.Empty(_registry.TakeNotes());
    }

    // ── ProcessRegistry.StopByUser ──────────────────────────────────────────

    [UnixFact]
    public async Task StopByUser_AlertsAndNotes_InTheUsersWords_AndRefusesAnotherRegistrysSession()
    {
        var session = Start(Sleeper);
        Assert.True(_registry.StopByUser(session));
        await Exit(session);

        Assert.True(session.StoppedByUser);
        Assert.True(_registry.TryTakeAlert(out var alert));
        Assert.True(alert.ByUser);
        Assert.Equal(session.Id + " was stopped by you after 0.0 s: " + Sleeper, ShellText.AlertLine(alert));
        Assert.Equal(session.Id + "  stopped by you 0 s       zsh        " + Sleeper, ProcessWindowText.Row(session));
        Assert.False(_registry.StopByUser(session));

        using var other = new ProcessRegistry(new ShellRunner(_time), new Random(3), () => { });
        var foreign = other.Start(Zsh(Sleeper), notify: false);
        Assert.False(_registry.StopByUser(foreign));
        Assert.False(foreign.HasExited);
    }

    /// <summary>
    /// zsh exits at once while the sleep it left in the background holds the output pipe open (ProcessWindowTests' cmd case, where
    /// Windows refuses the stop). On a Mac the leader is kept unreaped while its group has members (GroupChild), so the user's stop
    /// still reaches what it left (the code review, 2026-10-12: such a command could not be stopped at all); the exit stays the
    /// command's own, and the alert says the user stopped it.
    /// </summary>
    [UnixFact]
    public async Task StopByUser_AChildGoneWhileItsOutputDrains_StopsWhatItLeft()
    {
        var session = Start("sleep 60 & echo $!; exit 3");
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while ((!session.ChildHasExited || session.Output.TotalLines == 0) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20);
        }

        int left = int.Parse(session.Output.Lines()[0].Text, System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(session.ChildHasExited);
        Assert.False(session.HasExited);
        Assert.True(_registry.StopByUser(session));
        Assert.True(session.Notify);

        await Exit(session);
        Assert.True(session.StoppedByUser);
        Assert.Equal(3, session.ExitCode);
        Assert.Null(EmbeddedLlm.LlamaRecords.StartTicks(left));
        Assert.True(_registry.TryTakeAlert(out var alert));
        Assert.True(alert.ByUser);
    }

    // ── The /process pane ───────────────────────────────────────────────────

    [UnixFact]
    public async Task ThePane_ListsTheRows_TheKillKeyAsksFirst_AndAnEndedOneSaysSo()
    {
        using var console = new TestConsole();
        console.Interactive();
        console.Profile.Width = 120;
        console.Profile.Height = 40;
        var opened = new List<ProcessSession>();
        var done = Start("exit 3");
        await Exit(done);
        var running = Start(Sleeper);
        Assert.Equal("2 processes (1 running)", ProcessMenu.Caption(_registry.List()));

        var pane = new ScreenPane(console, new ScreenGeometry(() => null, () => 100), _time) { Hint = () => "idle" };
        var input = new ScriptedInput();
        var menu = new ProcessMenu(_registry, new TranscriptRenderer(pane), new MenuPane(pane, new KeySource(input, TimeSpan.FromMilliseconds(1))), (session, sink) =>
        {
            opened.Add(session);
            return true;
        }, _time);
        pane.Show();
        // It opens on running while one runs (2026-12-05), so the steps are running → ended → all.
        input.Push(Keys.Char('f'));
        input.Push(Keys.Char('k'));      // the one ended row
        input.Push(Keys.Char('f'));      // every row again, the cursor still on the ended one
        input.Push(Keys.Down);
        input.Push(Keys.Char('k'));
        input.Push(Keys.Char('y'));
        input.Push(Keys.Enter);          // Yes
        input.Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains("  · " + ProcessMenu.EndedNotice(done), console.Output);
        Assert.Contains(ProcessMenu.KillPrompt(running), console.Output);
        Assert.Contains("  · " + ProcessMenu.StoppingNotice(running.Id), console.Output);
        await running.Exited.WaitAsync(TimeSpan.FromSeconds(60));
        Assert.True(running.StoppedByUser);
        Assert.Empty(opened);
        pane.Dispose();
    }
}

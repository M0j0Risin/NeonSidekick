using NeonSidekick.App;
using NeonSidekick.Shell;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.Viewer;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

/// <summary>
/// The 2026-12-05 batch's <c>/process</c> items: foreground runs listed and stopped (Item #1), moved to the background (Item #2), the pane
/// opening on running (Item #3), its live times (Item #17) and its band of output (Item #18). Real <c>cmd.exe</c> children where a process is
/// needed, as <see cref="ProcessMenuTests"/>; the texts and the pure parts without one.
/// </summary>
public sealed class ProcessForegroundTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
    private readonly TestConsole _console = new();
    private readonly ManualTimeProvider _time = new();
    private readonly Interpreters _interpreters = new(_ => null);
    private readonly ShellRunner _runner;
    private readonly ProcessRegistry _registry;
    private readonly List<ProcessSession> _opened = [];
    private int _signals;

    public ProcessForegroundTests()
    {
        Directory.CreateDirectory(_dir);
        _console.Interactive();
        _console.Profile.Width = 140;
        _console.Profile.Height = 40;
        _runner = new ShellRunner(_time);
        _registry = new ProcessRegistry(_runner, new Random(17), () => Interlocked.Increment(ref _signals));
    }

    public void Dispose()
    {
        _registry.Dispose();
        _console.Dispose();
        GitAccessTests.DeleteTree(_dir);
    }

    private ProcessLaunch Launch(string command) => ShellCommandLine.For(ShellKind.Cmd, command, _interpreters.Locate(ShellKind.Cmd)!, _dir);

    private ProcessSession Foreground(string command, ForegroundOwner owner, string id = "run_0a0b0c") =>
        _runner.Start(Launch(command), id, owner: owner);

    private (ProcessMenu Menu, ScreenPane Pane, ScriptedInput Input) PaneMenu()
    {
        var pane = new ScreenPane(_console, new ScreenGeometry(() => null, () => 100), _time) { Hint = () => "idle" };
        var input = new ScriptedInput();
        var menu = new ProcessMenu(_registry, new TranscriptRenderer(pane), new MenuPane(pane, new KeySource(input, TimeSpan.FromMilliseconds(1))), (session, sink) =>
        {
            _opened.Add(session);
            return true;
        }, _time);
        pane.Show();
        return (menu, pane, input);
    }

    private static async Task Until(Func<bool> condition)
    {
        for (int i = 0; i < 600 && !condition(); i++)
        {
            await Task.Delay(50);
        }

        Assert.True(condition());
    }

    // ── Item #1: foreground runs ─────────────────────────────────────────────

    [WindowsFact]
    public async Task AnOwnedRun_IsListedUntilItExits_AnUnownedOneNever()
    {
        await using var owned = Foreground("ping -n 30 127.0.0.1 >nul", ForegroundOwner.RunCommand);
        await using var plain = _runner.Start(Launch("ping -n 30 127.0.0.1 >nul"), "doctor0a0b0c");

        Assert.Equal(new[] { owned }, _runner.Foreground());
        Assert.Equal(ForegroundOwner.RunCommand, owned.Owner);
        Assert.Null(plain.Owner);

        owned.Kill();
        await owned.Exited.WaitAsync(TimeSpan.FromSeconds(60));
        await Until(() => _runner.Foreground().Count == 0);
    }

    [WindowsFact]
    public async Task TheRegistry_FindsAForegroundRun_ForTheUserAlone()
    {
        await using var run = Foreground("ping -n 30 127.0.0.1 >nul", ForegroundOwner.RunCommand, "run_123456");

        Assert.Equal(new[] { run }, _registry.Foreground());
        Assert.Equal(FindOutcome.Found, _registry.Find("run_12", out var found, out _));
        Assert.Same(run, found);
        Assert.Equal(FindOutcome.None, _registry.FindForModel("run_12", out _, out _));
        Assert.Empty(_registry.ListForModel());
        Assert.Empty(_registry.List());
    }

    [WindowsFact]
    public async Task StopForeground_MarksAndKills_AlertingNothing_AndTheHeaderSaysTheUser()
    {
        await using var run = Foreground("ping -n 30 127.0.0.1 >nul", ForegroundOwner.RunCommand);

        Assert.True(_registry.StopForeground(run));
        await run.Exited.WaitAsync(TimeSpan.FromSeconds(60));

        Assert.True(run.StoppedByUser);
        Assert.False(_registry.HasAlerts);
        Assert.StartsWith("stopped by the user after ", ShellText.EndHeader(run, "cmd", "ping"));
        Assert.StartsWith("stopped by the user after ", ShellText.EndOutcome(run));
        Assert.False(_registry.StopForeground(run));   // ended: nothing to stop
    }

    /// <summary>
    /// A second stop right after the first (2026-12-07, review #7): it finds the first one's kill and returns false, and the run still reads
    /// stopped by the user, whichever way the exit races.
    /// </summary>
    [WindowsFact]
    public async Task StopForeground_ASecondStop_IsFalse_AndTheFirstStands()
    {
        await using var run = Foreground("ping -n 30 127.0.0.1 >nul", ForegroundOwner.RunCommand);

        Assert.True(_registry.StopForeground(run));
        Assert.False(_registry.StopForeground(run));
        await run.Exited.WaitAsync(TimeSpan.FromSeconds(60));

        Assert.True(run.StoppedByUser);
    }

    /// <summary>
    /// A stop's claim upgraded by the waiter (2026-12-07, review #36): the stop's failed kill gives back nothing, so the run can't be moved
    /// to the background under the waiter that now owns its end.
    /// </summary>
    [WindowsFact]
    public async Task AStopsClaim_UpgradedByTheWaiter_IsNotGivenBack()
    {
        await using var run = Foreground("ping -n 30 127.0.0.1 >nul", ForegroundOwner.RunCommand);

        Assert.True(run.TryClaimEndFresh(out bool mine));
        Assert.True(mine);
        Assert.True(run.TryClaimEnd());   // the waiter's timeout upgrades it
        run.ReleaseEnd();                 // the stop's kill failed
        Assert.False(run.TryDetach());
        Assert.True(run.TryClaimEndFresh(out bool again));
        Assert.False(again);              // a later stop finds the waiter's claim
        run.Kill();
    }

    [WindowsFact]
    public async Task TheCount_TakesAForegroundRun_AfterTwoSeconds()
    {
        await using var run = Foreground("ping -n 30 127.0.0.1 >nul", ForegroundOwner.Cmd);

        _time.Advance(TimeSpan.FromMilliseconds(1900));
        Assert.Equal(0, _registry.Running);
        _time.Advance(TimeSpan.FromMilliseconds(100));
        Assert.Equal(1, _registry.Running);
    }

    [WindowsFact]
    public async Task TheFooter_NamesWhoWaits()
    {
        await using var run = Foreground("ping -n 30 127.0.0.1 >nul", ForegroundOwner.RunCommand);
        await using var cmd = Foreground("ping -n 30 127.0.0.1 >nul", ForegroundOwner.Cmd, "cmd_0a0b0c");
        await using var code = Foreground("ping -n 30 127.0.0.1 >nul", ForegroundOwner.ExecuteCode, "code_0a0b0c");
        await using var check = Foreground("ping -n 30 127.0.0.1 >nul", ForegroundOwner.Verify, "verify_0a0b0c");

        Assert.Equal(" · the model's run_command waits on it", ProcessWindowText.Clause(run));
        Assert.Equal(" · your /cmd waits on it", ProcessWindowText.Clause(cmd));
        Assert.Equal(" · the model's execute_code waits on it", ProcessWindowText.Clause(code));
        Assert.Equal(" · the Ralph check waits on it", ProcessWindowText.Clause(check));
        Assert.Equal("pid " + run.Pid.ToString(System.Globalization.CultureInfo.InvariantCulture) + " · the model's run_command waits on it", ProcessWindowText.PidLine(run));
    }

    [Fact]
    public void TheNewWords_ArePinned()
    {
        Assert.Equal("No processes running or kept yet: the model's run_command and your /cmd start them.", ProcessWindowText.NoneYet);
        Assert.Equal("Foreground", ProcessWindowText.ForegroundHeading);
        Assert.Equal("Background", ProcessWindowText.BackgroundHeading);
        Assert.Equal("Press B again to move run_7c1e09 to the background", ProcessWindowText.BackgroundPrompt("run_7c1e09"));
        Assert.Equal("(⚡ cmd_a41f02 moved to the background; /process shows it)", ProcessWindowText.CmdMovedNotice("cmd_a41f02"));
        Assert.Equal("(⚡ run_7c1e09 kept in the foreground)", ProcessMenu.KeptForegroundNotice("run_7c1e09"));
        Assert.Equal("stopped by the user after 1.2 s (powershell): dotnet test", ShellText.UserStoppedHeader("powershell", TimeSpan.FromSeconds(1.2), "dotnet test"));
        Assert.Equal(
            "moved to the background by the user after 52.0 s as run_7c1e09 (powershell, pid 18244): dotnet test\nIt keeps running; you will be told when it ends if your turn ends first. Use process (wait, poll, log or kill) with session_id \"run_7c1e09\".",
            ShellText.MovedToBackground("run_7c1e09", "powershell", TimeSpan.FromSeconds(52), 18244, "dotnet test"));
    }

    // ── Item #2: moving one to the background ────────────────────────────────

    [WindowsFact]
    public async Task Background_AdoptsTheModelsRun_NotifiedAndListed()
    {
        var run = Foreground("ping -n 30 127.0.0.1 >nul", ForegroundOwner.RunCommand);

        Assert.Equal(BackgroundOutcome.Moved, _registry.Background(run));

        Assert.True(run.Detached.IsCompleted);
        Assert.True(run.Moved);
        Assert.True(run.Notify);
        Assert.False(run.Mine);
        Assert.Empty(_registry.Foreground());
        Assert.Contains(run, _registry.ListForModel());
        Assert.False(run.TryClaimEnd());   // the waiter loses: no kill, no dispose
        Assert.Equal(BackgroundOutcome.AlreadyBackground, _registry.Background(run));
        Assert.Equal(" · moved to the background; the model hears when it ends", ProcessWindowText.Clause(run));

        Assert.True(_registry.StopByUser(run));
        await run.Watched.WaitAsync(TimeSpan.FromSeconds(60));
        Assert.True(_registry.HasAlerts);   // its end is told
    }

    /// <summary>
    /// The model's process wait on a running background run (2026-12-07, the user's ask): named ahead of the move, on the pid line too; gone
    /// with the wait, and never on an ended run.
    /// </summary>
    [WindowsFact]
    public async Task TheFooter_NamesTheModelsWait_AheadOfTheMove()
    {
        var run = Foreground("ping -n 30 127.0.0.1 >nul", ForegroundOwner.RunCommand);
        Assert.Equal(BackgroundOutcome.Moved, _registry.Background(run));

        run.ModelWaiting = true;
        Assert.Equal(" · the model's process wait waits on it", ProcessWindowText.Clause(run));
        Assert.Equal("pid " + run.Pid.ToString(System.Globalization.CultureInfo.InvariantCulture) + " · the model's process wait waits on it", ProcessWindowText.PidLine(run));
        run.ModelWaiting = false;
        Assert.Equal(" · moved to the background; the model hears when it ends", ProcessWindowText.Clause(run));

        // Two parallel waits (2026-12-08, review fix #29): the first to end leaves the other named; an extra end never goes below none.
        run.ModelWaiting = true;
        run.ModelWaiting = true;
        run.ModelWaiting = false;
        Assert.True(run.ModelWaiting);
        run.ModelWaiting = false;
        run.ModelWaiting = false;
        Assert.False(run.ModelWaiting);

        run.ModelWaiting = true;
        Assert.True(_registry.StopByUser(run));
        await run.Watched.WaitAsync(TimeSpan.FromSeconds(60));
        // Ended (2026-12-08, review fix #135): the wait is not named, and the clause says what the model knows of the end.
        Assert.Equal(" · moved to the background; the model hears of it next turn", ProcessWindowText.Clause(run));
        _registry.Seen(run);
        Assert.Equal(" · moved to the background; the model read its end", ProcessWindowText.Clause(run));
    }

    [WindowsFact]
    public async Task Background_KeepsTheUsersCmd_Theirs()
    {
        var cmd = Foreground("ping -n 30 127.0.0.1 >nul", ForegroundOwner.Cmd, "cmd_0a0b0c");

        Assert.Equal(BackgroundOutcome.Moved, _registry.Background(cmd));

        Assert.True(cmd.Mine);
        Assert.DoesNotContain(cmd, _registry.ListForModel());
        Assert.Contains(cmd, _registry.List());
        Assert.Equal(" · moved to the background by you", ProcessWindowText.Clause(cmd));
        await Task.CompletedTask;
    }

    [WindowsFact]
    public async Task Background_RefusesAChecksAScriptsAndAnEndedOne()
    {
        await using var check = Foreground("ping -n 30 127.0.0.1 >nul", ForegroundOwner.Verify, "verify_0a0b0c");
        await using var code = Foreground("ping -n 30 127.0.0.1 >nul", ForegroundOwner.ExecuteCode, "code_0a0b0c");
        await using var claimed = Foreground("ping -n 30 127.0.0.1 >nul", ForegroundOwner.RunCommand);

        Assert.Equal(BackgroundOutcome.RalphCheck, _registry.Background(check));
        Assert.Equal(BackgroundOutcome.Script, _registry.Background(code));
        Assert.True(claimed.TryClaimEnd());   // the timeout won the claim first
        Assert.Equal(BackgroundOutcome.Ended, _registry.Background(claimed));
        Assert.False(claimed.Detached.IsCompleted);
        Assert.Equal("(⚡ verify_0a0b0c can't move: the Ralph check waits for its result)", ProcessMenu.BackgroundNotice(BackgroundOutcome.RalphCheck, check));
        Assert.Equal("(⚡ code_0a0b0c can't move: execute_code's script folder goes when it ends)", ProcessMenu.BackgroundNotice(BackgroundOutcome.Script, code));
    }

    [WindowsFact]
    public async Task Background_AfterTheRegistryIsDisposed_Refuses_AndTheWaiterKeepsIt()
    {
        await using var run = Foreground("ping -n 30 127.0.0.1 >nul", ForegroundOwner.RunCommand);
        _registry.Dispose();

        Assert.Equal(BackgroundOutcome.ShuttingDown, _registry.Background(run));
        Assert.True(run.TryClaimEnd());   // its waiter's kill ends it, as it would have
    }

    // ── Item #3: the filter it opens on ──────────────────────────────────────

    [WindowsFact]
    public async Task ThePane_OpensOnRunning_WhileOneRuns_ElseOnAll()
    {
        var done = _registry.Start(Launch("exit 0"), notify: false);
        await done.Exited.WaitAsync(TimeSpan.FromSeconds(60));
        Assert.Null(ProcessMenu.OpeningFilter([done]));

        var running = _registry.Start(Launch("ping -n 30 127.0.0.1 >nul"), notify: false);
        Assert.True(ProcessMenu.OpeningFilter([done, running]));
    }

    [WindowsFact]
    public async Task TheRows_HeadBothLists_OnlyWhenBothHaveRows()
    {
        await using var front = Foreground("ping -n 30 127.0.0.1 >nul", ForegroundOwner.RunCommand);
        var back = _registry.Start(Launch("ping -n 30 127.0.0.1 >nul"), notify: false);

        Assert.Equal(new ProcessSession?[] { null, front, null, back }, ProcessMenu.Rows([front], [back], running: null));
        Assert.Equal(new ProcessSession?[] { front }, ProcessMenu.Rows([front], [], running: null));
        Assert.Equal(new ProcessSession?[] { back }, ProcessMenu.Rows([], [back], running: null));
        Assert.Empty(ProcessMenu.Rows([front], [], running: false));   // ended: background only
        Assert.Equal(3, ProcessMenu.CursorAfter(ProcessMenu.Rows([front], [back], null), back, 0));
    }

    // ── Item #17: live times ─────────────────────────────────────────────────

    [Fact]
    public void ElapsedWhole_TruncatesLikeAClock()
    {
        Assert.Equal("0 s", ShellText.ElapsedWhole(TimeSpan.FromSeconds(0.4)));
        Assert.Equal("59 s", ShellText.ElapsedWhole(TimeSpan.FromSeconds(59.9)));
        Assert.Equal("1 m 0 s", ShellText.ElapsedWhole(TimeSpan.FromSeconds(60)));
        Assert.Equal("1 h 2 m", ShellText.ElapsedWhole(TimeSpan.FromMinutes(62)));
        Assert.Equal("0 s", ShellText.ElapsedWhole(TimeSpan.FromSeconds(-3)));
    }

    [WindowsFact]
    public async Task TheRows_LineUp_AcrossIdLengths()
    {
        await using var front = Foreground("ping -n 30 127.0.0.1 >nul", ForegroundOwner.RunCommand, "run_0a0b0c");
        var back = _registry.Start(Launch("ping -n 30 127.0.0.1 >nul"), notify: false);
        int cells = ProcessMenu.IdCells([front, back]);

        Assert.Equal(11, cells);
        Assert.Equal(ProcessWindowText.Row(front, cells).IndexOf("running", StringComparison.Ordinal), ProcessWindowText.Row(back, cells).IndexOf("running", StringComparison.Ordinal));
        Assert.Equal(ShellText.ListRow(back), ShellText.SessionRow(back, ShellText.ModelState(back), 9, back.Label));   // the model's list unchanged
    }

    [WindowsFact]
    public async Task ThePane_Ticks_ARunStartedMeanwhileShows_AndOpeningOnNoneStaysOpen()
    {
        var (menu, pane, input) = PaneMenu();
        var shown = menu.ShowAsync(CancellationToken.None);
        await Until(() => _console.Output.Contains(ProcessWindowText.NoneYet, StringComparison.Ordinal));

        var run = _registry.Start(Launch("ping -n 30 127.0.0.1 >nul"), notify: false);
        _time.Advance(ProcessMenu.Tick);
        await Until(() => _console.Output.Contains(run.Id, StringComparison.Ordinal));
        Assert.True(pane.OverlayOpen);

        input.Push(Keys.Escape);
        await shown.WaitAsync(TimeSpan.FromSeconds(60));
        Assert.Empty(_opened);   // a refresh never opens the window
        pane.Dispose();
    }

    // ── Item #18: the band ───────────────────────────────────────────────────

    [Fact]
    public void BandLine_DropsWhatWouldGarbleTheTerminal()
    {
        Assert.Equal("ok", ProcessWindowText.BandLine("\u001b[32mok\u001b[0m"));
        Assert.Equal("", ProcessWindowText.BandLine("\u001b]0;title\u0007"));
        Assert.Equal("a   b", ProcessWindowText.BandLine("a\tb"));
        Assert.Equal("ab", ProcessWindowText.BandLine("a\u0007b\u001b"));
        Assert.Equal("ab", ProcessWindowText.BandLine("a\rb\n"));
        Assert.Equal("plain 漢字", ProcessWindowText.BandLine("plain 漢字"));
    }

    [Fact]
    public void PinPid_PutsThePidOnTop_WithTheNewestLinesUnder()
    {
        Assert.Equal(0, ProcessWindowText.PinPid(3, 0, 5));
        Assert.Equal(96, ProcessWindowText.PinPid(100, 0, 5));
        Assert.Equal(97, ProcessWindowText.PinPid(100, 1, 5));
    }

    [WindowsFact]
    public async Task LogTail_StreamsThePidThenTheOutput_AndThePidScrollsOff()
    {
        await using var run = Foreground("ping -n 30 127.0.0.1 >nul", ForegroundOwner.RunCommand);
        string pid = ProcessWindowText.PidLine(run);
        Assert.Equal(pid + "\n" + ProcessWindowText.Empty, ProcessWindowText.LogTail(run, 5));

        for (int i = 1; i <= 4; i++)
        {
            run.Output.Append("line " + i, isError: false);
        }

        // ping wrote nothing here (its output goes to nul), so the buffer is ours alone.
        Assert.Equal(string.Join("\n", pid, "line 1", "line 2", "line 3", "line 4"), ProcessWindowText.LogTail(run, 5));
        run.Output.Append("line 5", isError: false);
        Assert.Equal(string.Join("\n", "line 1", "line 2", "line 3", "line 4", "line 5"), ProcessWindowText.LogTail(run, 5));
        Assert.Equal(string.Join("\n", pid, "line 2", "line 3", "line 4", "line 5"), ProcessWindowText.LogTail(run, 5, ProcessWindowText.PinPid(5, 0, 5)));
        Assert.Equal(string.Join("\n", "line 4", "line 5"), ProcessWindowText.LogTail(run, 2));
    }

    [WindowsFact]
    public async Task TheFooter_IsTheBand_WhileItRuns_AndTheDetailsOnceEnded()
    {
        await using var run = Foreground("ping -n 30 127.0.0.1 >nul", ForegroundOwner.RunCommand);
        var footer = ProcessWindowText.Footer(run);
        Assert.True(footer.KeepLines);
        Assert.NotNull(footer.Layout);
        Assert.Null(footer.Last);

        var done = _registry.Start(Launch("exit 0"), notify: false);
        await done.Exited.WaitAsync(TimeSpan.FromSeconds(60));
        var ended = ProcessWindowText.Footer(done);
        Assert.Null(ended.Layout);
        Assert.StartsWith(done.Id + " · exited 0 · ran 0 s · pid ", ended.Last);
    }
}

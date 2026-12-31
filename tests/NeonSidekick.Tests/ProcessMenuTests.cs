using NeonSidekick.App;
using NeonSidekick.Shell;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.Viewer;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

/// <summary>
/// The bare <c>/process</c> pane (2026-10-05, the user's ask): the rows, Enter or a double-click handing the highlighted session to
/// the window's opener, the kill button (a click or <c>k</c>) asking first and stopping through the registry, an ended one refused
/// with its state. Real <c>cmd.exe</c> children, as <see cref="ProcessWindowTests"/> has.
/// </summary>
public sealed class ProcessMenuTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
    private readonly TestConsole _console = new();
    private readonly ManualTimeProvider _time = new();
    private readonly Interpreters _interpreters = new(_ => null);
    private readonly ProcessRegistry _registry;
    private readonly List<ProcessSession> _opened = [];

    public ProcessMenuTests()
    {
        Directory.CreateDirectory(_dir);
        _console.Interactive();
        _console.Profile.Width = 120;
        _console.Profile.Height = 40;
        _registry = new ProcessRegistry(new ShellRunner(_time), new Random(13), () => { });
    }

    public void Dispose()
    {
        _registry.Dispose();
        _console.Dispose();
        GitAccessTests.DeleteTree(_dir);
    }

    private ProcessSession Start(string command) =>
        _registry.Start(ShellCommandLine.For(ShellKind.Cmd, command, _interpreters.Locate(ShellKind.Cmd)!, _dir), notify: false);

    /// <summary>The menu over a pane whose cursor row the geometry reports (the click's frame) and a scripted source that carries clicks and keys.</summary>
    private (ProcessMenu Menu, ScreenPane Pane, ScriptedInput Input) PaneMenu(int cursorTop = 100)
    {
        var pane = new ScreenPane(_console, new ScreenGeometry(() => null, () => cursorTop), _time) { Hint = () => "idle" };
        var input = new ScriptedInput();
        var keys = new KeySource(input, TimeSpan.FromMilliseconds(1));
        var menu = new ProcessMenu(_registry, new TranscriptRenderer(pane), new MenuPane(pane, keys), (session, sink) =>
        {
            _opened.Add(session);
            sink.Notice(ProcessWindowText.OpenedNotice(session.Id));
            return true;
        }, _time);
        pane.Show();
        return (menu, pane, input);
    }

    [Fact]
    public void Strings_ArePinned()
    {
        Assert.Equal("⚡ Process", ProcessMenu.Title);
        Assert.Equal("Enter = open window · k = kill · b = background · f = filter · Esc = close", ProcessMenu.Keys);   // f since later on 2026-10-13, b since 2026-12-05
        Assert.Equal("✖  kill", ProcessMenu.KillButton);
        Assert.Equal('k', ProcessMenu.KillKey);
        Assert.Equal("⇣ background", ProcessMenu.BackgroundButton);
        Assert.Equal('b', ProcessMenu.BackgroundKey);
        Assert.Equal("show: all", ProcessMenu.AllButton);
        Assert.Equal("● running", ProcessMenu.RunningButton);
        Assert.Equal("○ ended", ProcessMenu.EndedButton);
        Assert.Equal('f', ProcessMenu.FilterKey);
        Assert.Equal("No running processes.", ProcessMenu.NoMatchLine(running: true));
        Assert.Equal("No ended processes.", ProcessMenu.NoMatchLine(running: false));
        Assert.Equal(ChatScreen.KeptNotice, ProcessMenu.KeptNotice);
        Assert.Equal("(⚡ stopping proc_3f2a1b)", ProcessMenu.StoppingNotice("proc_3f2a1b"));
    }

    [WindowsFact]
    public async Task TheRows_AreTheListsRows_AnEndedOneDim_UnderTheCount()
    {
        var done = Start("exit 0");
        await done.Exited.WaitAsync(TimeSpan.FromSeconds(60));
        var running = Start("ping -n 30 127.0.0.1 >nul");

        Assert.Equal(Spectre.Console.Markup.Escape(ProcessWindowText.Row(running)), ProcessMenu.RowMarkup(running));
        Assert.Equal(Theme.DimMarkup(ProcessWindowText.Row(done)), ProcessMenu.RowMarkup(done));
        Assert.Equal("2 processes (1 running)", ProcessMenu.Caption(_registry.List()));
        Assert.Equal("⚡ Stop " + running.Id + " (" + ProcessWindowText.Label(running.Label) + ")?", ProcessMenu.KillPrompt(running));
        Assert.Equal("(⚡ " + done.Id + " has ended: exited 0)", ProcessMenu.EndedNotice(done));
    }

    [Fact]
    public void TheFilterButton_StepsAllRunningEnded_AfterKill()
    {
        // 2026-10-11, the user's ask, as a radio pair; one cycling button since later on 2026-10-13 (the user's call), lit while it filters.
        // The background button between them since 2026-12-05.
        Assert.Equal([ProcessMenu.KillButton, ProcessMenu.BackgroundButton, "show: all"], ProcessMenu.ButtonsFor(null).Select(b => b.Title));
        Assert.Equal([ProcessMenu.KillButton, ProcessMenu.BackgroundButton, "● running"], ProcessMenu.ButtonsFor(true).Select(b => b.Title));
        Assert.Equal([ProcessMenu.KillButton, ProcessMenu.BackgroundButton, "○ ended"], ProcessMenu.ButtonsFor(false).Select(b => b.Title));
        Assert.DoesNotContain(ProcessMenu.ButtonsFor(null), b => b.On);
        Assert.Equal([false, false, true], ProcessMenu.ButtonsFor(true).Select(b => b.On));
        Assert.Equal([false, false, true], ProcessMenu.ButtonsFor(false).Select(b => b.On));
        Assert.Equal(['k', 'b', 'f'], ProcessMenu.ButtonsFor(null).Select(b => b.Key!.Value));
        Assert.Equal(0, ProcessMenu.KillIndex);
        Assert.Equal(1, ProcessMenu.BackgroundIndex);
        Assert.Equal(2, ProcessMenu.FilterIndex);

        Assert.True(ProcessMenu.Next(null));
        Assert.False(ProcessMenu.Next(true));
        Assert.Null(ProcessMenu.Next(false));
    }

    [WindowsFact]
    public async Task Matches_KeepsTheRunningOrTheEnded_OrEvery()
    {
        var done = Start("exit 0");
        await done.Exited.WaitAsync(TimeSpan.FromSeconds(60));
        var running = Start("ping -n 30 127.0.0.1 >nul");

        Assert.True(ProcessMenu.Matches(null, done));
        Assert.True(ProcessMenu.Matches(null, running));
        Assert.True(ProcessMenu.Matches(true, running));
        Assert.False(ProcessMenu.Matches(true, done));
        Assert.True(ProcessMenu.Matches(false, done));
        Assert.False(ProcessMenu.Matches(false, running));
    }

    [WindowsFact]
    public async Task TheFilterKey_ThinsTheRows_AndAThirdPressShowsAll()
    {
        var done = Start("exit 0");
        await done.Exited.WaitAsync(TimeSpan.FromSeconds(60));
        await done.Watched.WaitAsync(TimeSpan.FromSeconds(60));   // the registry's watcher, done
        var running = Start("ping -n 30 127.0.0.1 >nul");
        var (menu, pane, input) = PaneMenu();
        // It opens on running while one runs (2026-12-05), so the steps are running → ended → all.
        input.Push(Keys.Enter);          // the one running row
        input.Push(Keys.Char('f'));
        input.Push(Keys.Enter);          // the one ended row
        input.Push(Keys.Char('f'));
        input.Push(Keys.Down);
        input.Push(Keys.Enter);          // every row again: the second is the running one
        input.Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal([running, done, running], _opened);
        Assert.Contains("2 processes (1 running)", MenuLayout.Rows(_console.Output));   // the count stays the whole list's
        Assert.False(pane.OverlayOpen);
        pane.Dispose();
    }

    [WindowsFact]
    public async Task AFilterLeavingNothing_ShowsTheNoMatchRow_EnterOpensNothing_ThePaneStays()
    {
        var done = Start("exit 0");
        await done.Exited.WaitAsync(TimeSpan.FromSeconds(60));
        await Task.Delay(50);
        var (menu, pane, input) = PaneMenu();
        input.Push(Keys.Char('f'));
        input.Push(Keys.Enter);          // the no-match row (running)
        input.Push(Keys.Char('k'));      // nothing to stop
        input.Push(Keys.Char('f'), Keys.Char('f'));
        input.Push(Keys.Enter);          // ended, then every row again
        input.Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(ProcessMenu.NoMatchLine(running: true), MenuLayout.Rows(_console.Output));
        Assert.DoesNotContain(ProcessMenu.EndedNotice(done), MenuLayout.Rows(_console.Output));
        Assert.Equal([done], _opened);
        pane.Dispose();
    }

    [WindowsFact]
    public async Task CursorAfter_FollowsTheProcess_WhenTheRowsShift_AndKeepsTheRowOnceItIsGone()
    {
        // The registry's eviction drops the oldest from the front: the cursor stays on the process, not the row (2026-10-05, the code review).
        var a = Start("exit 0");
        var b = Start("exit 0");
        var c = Start("exit 0");
        await Task.WhenAll(a.Exited, b.Exited, c.Exited).WaitAsync(TimeSpan.FromSeconds(60));

        Assert.Equal(0, ProcessMenu.CursorAfter([b, c], b, 1));   // a went: b moved up a row
        Assert.Equal(1, ProcessMenu.CursorAfter([a, c], b, 1));   // b went: the row it stood on
        Assert.Equal(1, ProcessMenu.CursorAfter([a, c], b, 5));   // in range
        Assert.Equal(0, ProcessMenu.CursorAfter([], b, 3));

        // A gone run's row now a heading (2026-12-08, review fix #111): the nearest run, the one below first.
        Assert.Equal(1, ProcessMenu.CursorAfter([null, a, null, c], b, 0));
        Assert.Equal(3, ProcessMenu.CursorAfter([null, a, null, c], b, 2));
        Assert.Equal(1, ProcessMenu.CursorAfter([null, a, null], b, 2));
    }

    [WindowsFact]
    public async Task Enter_OpensTheHighlightedOne_ThePaneStaysOpen()
    {
        var first = Start("ping -n 30 127.0.0.1 >nul");
        var second = Start("ping -n 31 127.0.0.1 >nul");
        var (menu, pane, input) = PaneMenu();
        input.Push(Keys.Down);
        input.Push(Keys.Enter);
        input.Push(Keys.Up);
        input.Push(Keys.Enter);
        input.Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal([second, first], _opened);
        Assert.Contains(ProcessMenu.Title, MenuLayout.Rows(_console.Output));
        Assert.Contains("2 processes (2 running)", MenuLayout.Rows(_console.Output));
        PaneMessage.AssertOnRule(MenuLayout.Rows(_console.Output), ProcessWindowText.OpenedNotice(second.Id), whole: false);   // on the status line
        Assert.False(pane.OverlayOpen);
        Assert.False(first.HasExited || second.HasExited);
        pane.Dispose();
    }

    [WindowsFact]
    public async Task ADoubleClickOnARow_OpensIt_AsEnterWould()
    {
        Start("ping -n 30 127.0.0.1 >nul");
        var second = Start("ping -n 31 127.0.0.1 >nul");
        var (menu, pane, input) = PaneMenu();
        input.Push(Keys.Escape);
        await menu.ShowAsync(CancellationToken.None);   // once to find the second row's line on the screen

        string[] lines = MenuLayout.Rows(_console.Output).Split('\n');
        int top = Array.FindLastIndex(lines, l => l.Contains(ProcessMenu.Title, StringComparison.Ordinal));
        int row = Array.FindIndex(lines, top, l => l.Contains(second.Id, StringComparison.Ordinal)) - top;
        Assert.True(row > 0);

        input.PushClick(4, 100 + row);
        input.PushClick(6, 100 + row);
        input.Push(Keys.Escape);
        await menu.ShowAsync(CancellationToken.None);

        Assert.Equal([second], _opened);
        pane.Dispose();
    }

    [WindowsFact]
    public async Task TheKillKey_AsksFirst_NoKeepsIt_YesStopsIt()
    {
        var running = Start("ping -n 30 127.0.0.1 >nul");
        var (menu, pane, input) = PaneMenu();
        input.Push(Keys.Char('k'));
        input.Push(Keys.Enter);          // the cursor on No
        input.Push(Keys.Char('k'));
        input.Push(Keys.Char('y'));
        input.Push(Keys.Enter);          // Yes
        input.Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains(ProcessMenu.KillPrompt(running), MenuLayout.Rows(_console.Output));
        PaneMessage.AssertOnRule(MenuLayout.Rows(_console.Output), ProcessMenu.KeptNotice, whole: false);
        PaneMessage.AssertOnRule(MenuLayout.Rows(_console.Output), ProcessMenu.StoppingNotice(running.Id), whole: false);
        await running.Exited.WaitAsync(TimeSpan.FromSeconds(60));
        Assert.True(running.StoppedByUser);
        Assert.Empty(_opened);
        pane.Dispose();
    }

    [WindowsFact]
    public async Task TheKillButton_OnAnEndedOne_SaysSo_AndAsksNothing()
    {
        var done = Start("exit 3");
        await done.Exited.WaitAsync(TimeSpan.FromSeconds(60));
        await done.Watched.WaitAsync(TimeSpan.FromSeconds(60));   // the registry's watcher, done
        var (menu, pane, input) = PaneMenu();
        input.Push(Keys.Char('k'));
        input.Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        PaneMessage.AssertOnRule(MenuLayout.Rows(_console.Output), ProcessMenu.EndedNotice(done), whole: false);
        Assert.DoesNotContain(ProcessMenu.KillPrompt(done), MenuLayout.Rows(_console.Output));
        Assert.False(done.StoppedByUser);
        pane.Dispose();
    }

    [Fact]
    public async Task WithNone_ThePaneOpens_OnTheNoneYetLine()
    {
        // The pane opens with nothing started too (2026-10-07, the consistency pass), the line its one dim row.
        var (menu, pane, input) = PaneMenu();
        input.Push(Keys.Escape);

        await menu.ShowAsync(CancellationToken.None);

        Assert.Contains("▸ " + ProcessWindowText.NoneYet + "\n", MenuLayout.Rows(_console.Output));
        Assert.Contains(ProcessMenu.Title, MenuLayout.Rows(_console.Output));
        Assert.Contains("\n" + MenuPane.EmptyKeys + "\n", MenuLayout.Rows(_console.Output));
        Assert.False(pane.OverlayOpen);
        pane.Dispose();
    }
}

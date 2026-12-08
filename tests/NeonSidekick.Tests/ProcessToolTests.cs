using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Settings;
using NeonSidekick.Shell;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>The registry and the <c>process</c> tool over real <c>cmd.exe</c> children (2026-09-21): every action's header, the cursor, the log window and its eviction note, the caps, the alerts and the notes, the pinned refusals.</summary>
public sealed class ProcessToolTests : IDisposable
{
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

    public ProcessToolTests()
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

    private ProcessSession Start(string command, bool notify = false, bool mine = false) => _registry.Start(ShellCommandLine.For(ShellKind.Cmd, command, _interpreters.Locate(ShellKind.Cmd)!, _dir), notify, mine);

    /// <summary>
    /// The user's own /cmd --bg run (2026-10-11): /process's views have it, the model's tool never does (list, poll, kill, write all
    /// read it as no process), and its exit is alerted, marked Mine, without a seeded poll — a stop from /process's window too.
    /// </summary>
    [WindowsFact]
    public async Task AUsersRun_IsHiddenFromTheModel_AndAlertedWithoutANote()
    {
        var model = Start("echo m");
        var mine = Start("ping -n 30 127.0.0.1 >nul", mine: true);
        Assert.True(mine.Mine);
        Assert.Equal([model.Id, mine.Id], _registry.List().Select(s => s.Id));
        Assert.Equal([model.Id], _registry.ListForModel().Select(s => s.Id));
        Assert.Equal(FindOutcome.Found, _registry.Find(mine.Id, out _, out _));
        Assert.Equal(FindOutcome.None, _registry.FindForModel(mine.Id, out _, out _));
        Assert.Equal(FindOutcome.Found, _registry.FindForModel("proc_", out var only, out _));   // the one prefix match the model can see
        Assert.Same(model, only);

        Assert.DoesNotContain(mine.Id, await Invoke(("action", "list")), StringComparison.Ordinal);
        foreach (string action in new[] { "poll", "log", "kill", "close" })
        {
            Assert.Equal(ShellText.NoProcess(mine.Id), await Invoke(("action", action), ("session_id", mine.Id)));
        }

        Assert.Equal(ShellText.NoProcess(mine.Id), await Invoke(("action", "write"), ("session_id", mine.Id), ("data", "x")));
        Assert.False(mine.HasExited);

        Assert.True(_registry.StopByUser(mine));
        await Exit(mine);
        await Exit(model);
        Assert.True(_registry.TryTakeAlert(out var alert));
        Assert.True(alert.Mine);
        Assert.True(alert.ByUser);
        Assert.Equal(mine.Id, alert.Id);
        Assert.False(_registry.TryTakeAlert(out _));   // the model's run was not notified
        Assert.Empty(_registry.TakeNotes());

        var quick = Start("echo q", mine: true);
        await Exit(quick);
        Assert.True(_registry.TryTakeAlert(out var quickAlert));
        Assert.True(quickAlert.Mine);
        Assert.False(quickAlert.Killed);
        Assert.Equal(0, quickAlert.ExitCode);
        Assert.Empty(_registry.TakeNotes());
    }

    private static AIFunctionArguments Args(params (string Name, object? Value)[] pairs) => new(pairs.ToDictionary(p => p.Name, p => p.Value));

    private async Task<string> Invoke(params (string Name, object? Value)[] pairs) => (string)(await _tool.InvokeAsync(Args(pairs)))!;

    private static async Task Exit(ProcessSession session)
    {
        await session.Exited.WaitAsync(TimeSpan.FromSeconds(60));
        await session.Watched.WaitAsync(TimeSpan.FromSeconds(60));   // the registry's watcher, done: no fixed wait (2026-10-24, the CI-like run)
    }

    /// <summary>Only log reads limit (2026-11-15, the tool-arguments review's #153): on any other action it is refused, never dropped silently.</summary>
    [Fact]
    public async Task Limit_OnAnActionButLog_IsRefused()
    {
        string answer = await Invoke(("action", "list"), ("limit", 5));
        Assert.Equal(ArgumentText.NotReadBy("limit", "list", "log"), answer);
        Assert.DoesNotContain(ShellText.ListHeader(0, 0), answer, StringComparison.Ordinal);
    }

    [Fact]
    public void Name_Schema_AndDescription_ArePinned()
    {
        Assert.Equal("process", _tool.Name);
        Assert.Equal("The background processes run_command started: list them, poll or wait for one, read its log, send it input, kill it or forget it. wait holds your turn until it exits (until for a ready line); poll returns only what arrived since your last poll; log a numbered window of its lines.", _tool.Description);
        var schema = _tool.JsonSchema;
        Assert.Equal(["action", "session_id", "data", "timeout", "until", "offset", "limit"], schema.GetProperty("properties").EnumerateObject().Select(p => p.Name));
        Assert.Equal(["action"], schema.GetProperty("required").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(["list", "poll", "log", "wait", "kill", "write", "submit", "close"], schema.GetProperty("properties").GetProperty("action").GetProperty("enum").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(["list", "poll", "log", "wait", "kill", "write", "submit", "close"], ProcessTool.Actions);
        Assert.Equal("For wait: seconds to block, 1 to 600 (default 60); what arrived so far comes back on a timeout.", schema.GetProperty("properties").GetProperty("timeout").GetProperty("description").GetString());
        Assert.Equal("For log: how many lines, 1 to 2000 (default 200).", schema.GetProperty("properties").GetProperty("limit").GetProperty("description").GetString());
        foreach (var property in schema.GetProperty("properties").EnumerateObject())
        {
            Assert.False(string.IsNullOrWhiteSpace(property.Value.GetProperty("description").GetString()), property.Name);
        }

        Assert.Equal(new Dictionary<string, object?> { ["action"] = "poll", ["session_id"] = "proc_1" }, ProcessTool.PollArguments("proc_1"));
    }

    [WindowsFact]
    public async Task List_Poll_AndClose_FollowAChild()
    {
        Assert.Equal("0 processes", await Invoke(("action", "list")));
        var session = Start("echo one & echo two");
        Assert.Matches("^proc_[0-9a-f]{6}$", session.Id);
        await Exit(session);

        string list = await Invoke(("action", "LIST"));
        Assert.Equal("1 process (0 running)\n" + session.Id + "  exit 0    0.0 s     cmd        echo one & echo two", list);

        string poll = await Invoke(("action", "poll"), ("session_id", session.Id[..7]));   // a unique prefix
        Assert.Equal(session.Id + " exited 0 after 0.0 s (cmd): echo one & echo two — 2 new lines\none \ntwo", poll);
        Assert.Equal(session.Id + " exited 0 after 0.0 s (cmd): echo one & echo two — no new output\n(no output)", await Invoke(("action", "poll"), ("session_id", session.Id)));

        Assert.Equal("closed " + session.Id + " (exit 0, 2 lines forgotten)", await Invoke(("action", "close"), ("session_id", session.Id)));
        Assert.Equal("Error: no process matches '" + session.Id + "'", await Invoke(("action", "poll"), ("session_id", session.Id)));
        Assert.Empty(_registry.List());
    }

    [WindowsFact]
    public async Task Log_IsANumberedWindow_AndSaysWhenTheOldestAreGone()
    {
        var session = Start("for /l %i in (1,1,6000) do @echo line %i");
        await Exit(session);

        string tail = await Invoke(("action", "log"), ("session_id", session.Id), ("limit", 2));
        Assert.Equal(session.Id + " lines 5,999-6,000 of 6,000 (exit 0): for /l %i in (1,1,6000) do @echo line %i\n(lines 1-1,000 are gone: the log keeps the last 5,000)\nline 5999\nline 6000", tail);
        string window = await Invoke(("action", "log"), ("session_id", session.Id), ("offset", 1001), ("limit", 3));
        Assert.Equal(session.Id + " lines 1,001-1,003 of 6,000 (exit 0): for /l %i in (1,1,6000) do @echo line %i\nline 1001\nline 1002\nline 1003", window);
        string early = await Invoke(("action", "log"), ("session_id", session.Id), ("offset", 5), ("limit", 1));
        Assert.StartsWith(session.Id + " lines 1,001-1,001 of 6,000 (exit 0): for /l %i in (1,1,6000) do @echo line %i\n(lines 1-1,000 are gone: the log keeps the last 5,000)\nline 1001", early);
        string past = await Invoke(("action", "log"), ("session_id", session.Id), ("offset", 9000));
        Assert.Equal(session.Id + " no lines (exit 0): for /l %i in (1,1,6000) do @echo line %i\n(no output)", past);
        Assert.Equal("Error: limit must be 1 to 2000", await Invoke(("action", "log"), ("session_id", session.Id), ("limit", 0)));
        Assert.Equal("Error: offset must be 1 or more", await Invoke(("action", "log"), ("session_id", session.Id), ("offset", 0)));
    }

    [WindowsFact]
    public async Task Poll_OverTheCap_KeepsHeadAndTail_WithoutASpill()
    {
        _settings.ShellOutputMaxChars = 2000;
        var session = Start("for /l %i in (1,1,400) do @echo line %i");
        await Exit(session);

        string poll = await Invoke(("action", "poll"), ("session_id", session.Id));
        Assert.StartsWith(session.Id + " exited 0 after 0.0 s (cmd): for /l %i in (1,1,400) do @echo line %i — 400 new lines — output cut\nline 1\n", poll);
        Assert.Contains("\n… (", poll);
        Assert.Contains(" characters cut) …\n", poll);
        Assert.EndsWith("\nline 400", poll);
        Assert.False(Directory.Exists(Path.Combine(_dir, ShellText.SpillFolderName)));
    }

    /// <summary>
    /// A prompt with no newline (2026-10-12, the shell review): the poll ends with it, so the model sees what a submit answers; once
    /// the newline comes it is a line like any other, the answer's output after it on the same line, as a terminal shows it.
    /// </summary>
    [WindowsFact]
    public async Task Poll_ShowsAPromptWithoutItsNewline()
    {
        var session = Start("set /p name=Name? && call echo hello %name%");
        var until = DateTime.UtcNow.AddSeconds(30);
        while (session.Output.Unfinished().Count == 0 && DateTime.UtcNow < until)
        {
            await Task.Delay(20);
        }

        Assert.Equal(session.Id + " running for 0.0 s (cmd): set /p name=Name? && call echo hello %name% — 1 new line\nName? ", await Invoke(("action", "poll"), ("session_id", session.Id)));
        Assert.EndsWith("\nName? ", await Invoke(("action", "log"), ("session_id", session.Id)));
        Assert.Equal("sent a line to " + session.Id, await Invoke(("action", "submit"), ("session_id", session.Id), ("data", "bob")));
        Assert.Equal(session.Id + " exited 0 after 0.0 s (cmd): set /p name=Name? && call echo hello %name% — 1 new line\nName? hello bob", await Invoke(("action", "wait"), ("session_id", session.Id), ("timeout", 30)));
    }

    /// <summary>The app's exit (2026-10-12, the shell review): every running child killed at once and gone by the time Dispose returns.</summary>
    [WindowsFact]
    public void Dispose_KillsEveryRunningChild_AndWaitsForThemTogether()
    {
        var sessions = Enumerable.Range(0, 4).Select(_ => Start("ping -n 60 127.0.0.1 >nul")).ToList();
        var clock = System.Diagnostics.Stopwatch.StartNew();

        _registry.Dispose();

        Assert.All(sessions, s => Assert.True(s.HasExited && s.Killed));
        Assert.True(clock.Elapsed < ProcessSession.DisposeGrace, clock.Elapsed.ToString());
        Assert.Empty(_registry.List());
    }

    /// <summary>
    /// wait's until (2026-10-12, the shell review): it returns as soon as a line not yet polled holds the text, case ignored, the
    /// child still running; one already there and not polled returns at once; a prompt counts; one never seen waits out the timeout.
    /// </summary>
    [WindowsFact]
    public async Task Wait_Until_ReturnsWhenALineHoldsTheText()
    {
        const string Server = "echo starting& ping -n 2 127.0.0.1 >nul& echo Listening on 8080& ping -n 60 127.0.0.1 >nul";
        var session = Start(Server);
        Assert.Equal(
            session.Id + " running for 0.0 s, 'LISTENING' seen (cmd): " + Server + " — 2 new lines\nstarting\nListening on 8080",
            await Invoke(("action", "wait"), ("session_id", session.Id), ("timeout", 60), ("until", "LISTENING")));
        Assert.False(session.HasExited);

        // Seen, but not polled yet: the next wait for it returns at once; once polled, it is not new.
        var early = Start("echo ready& ping -n 60 127.0.0.1 >nul");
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
        var prompt = Start("set /p name=Your name? && call echo hello %name%");
        Assert.EndsWith("'name?' seen (cmd): set /p name=Your name? && call echo hello %name% — 1 new line\nYour name? ", await Invoke(("action", "wait"), ("session_id", prompt.Id), ("timeout", 60), ("until", "name?")));
        Assert.Equal("Error: timeout must be 1 to 600 for wait", await Invoke(("action", "wait"), ("session_id", prompt.Id), ("timeout", 0), ("until", "x")));

        // Shown once, a prompt is no match for the next wait (2026-10-19, the second shell review); one drawn again after an answer is.
        var shown = _tool.InvokeAsync(Args(("action", "wait"), ("session_id", prompt.Id), ("timeout", 5), ("until", "name?")));
        await Task.Delay(100);
        Assert.False(shown.IsCompleted);
        _time.Advance(TimeSpan.FromSeconds(6));
        Assert.StartsWith(prompt.Id + " still running after 5 s", (string)(await shown.AsTask().WaitAsync(TimeSpan.FromSeconds(30)))!);
        var twice = Start("set /p a=Pass? && set /p b=Pass? && echo done");
        Assert.Contains("'Pass?' seen", await Invoke(("action", "wait"), ("session_id", twice.Id), ("timeout", 60), ("until", "Pass?")));
        await Invoke(("action", "submit"), ("session_id", twice.Id), ("data", "x"));
        Assert.Contains("'Pass?' seen", await Invoke(("action", "wait"), ("session_id", twice.Id), ("timeout", 60), ("until", "Pass?")));
        foreach (var running in new[] { session, early, prompt, twice })
        {
            running.Kill();
        }
    }

    [WindowsFact]
    public async Task Wait_Kill_Write_AndSubmit_OverARunningChild()
    {
        // A write and a submit split one line, so the child must read a whole line (2026-09-22, the v0.3.2 release run): cmd's set /p takes
        // whatever one ReadFile returns, and on the runner it was already blocked when "wor" was flushed and echoed "hello wor".
        const string ReadLine = "powershell -NoProfile -Command \"'hello ' + [Console]::In.ReadLine()\"";
        var session = Start(ReadLine);
        Assert.Equal("sent 3 characters to " + session.Id, await Invoke(("action", "write"), ("session_id", session.Id), ("data", "wor")));
        Assert.Equal("sent a line to " + session.Id, await Invoke(("action", "submit"), ("session_id", session.Id), ("data", "ld")));
        string waited = await Invoke(("action", "wait"), ("session_id", session.Id), ("timeout", 30));
        Assert.Equal(session.Id + " exited 0 after 0.0 s (cmd): " + ReadLine + " — 1 new line\nhello world", waited);
        Assert.Equal("Error: " + session.Id + " has exited; kill needs a running process", await Invoke(("action", "kill"), ("session_id", session.Id)));
        Assert.Equal("Error: " + session.Id + " has exited; write needs a running process", await Invoke(("action", "write"), ("session_id", session.Id), ("data", "x")));

        // The police reads what goes to stdin (Shell police, 2026-09-22): a line naming an outside path is refused and nothing is sent; off, it goes.
        var typed = Start("set /p name=&& call echo hello %name%");
        Assert.Equal(@"Error: outside the working directory: 'C:\' — a command or a script may only name paths under it. Do not try another way to reach it; tell the user it was refused.", await Invoke(("action", "submit"), ("session_id", typed.Id), ("data", @"cd C:\")));
        Assert.Equal("Error: outside the working directory: '..' — a command or a script may only name paths under it. Do not try another way to reach it; tell the user it was refused.", await Invoke(("action", "write"), ("session_id", typed.Id), ("data", "cd ..")));   // relative to where it started: the root
        Assert.Equal("sent a line to " + typed.Id, await Invoke(("action", "submit"), ("session_id", typed.Id), ("data", "sub")));
        Assert.Equal(typed.Id + " exited 0 after 0.0 s (cmd): set /p name=&& call echo hello %name% — 1 new line\nhello sub", await Invoke(("action", "wait"), ("session_id", typed.Id), ("timeout", 30)));
        _settings.ShellPolice = false;
        var loose = Start("set /p name=&& call echo hello %name%");
        Assert.Equal("sent a line to " + loose.Id, await Invoke(("action", "submit"), ("session_id", loose.Id), ("data", @"C:\")));
        Assert.Equal(loose.Id + " exited 0 after 0.0 s (cmd): set /p name=&& call echo hello %name% — 1 new line\nhello C:\\", await Invoke(("action", "wait"), ("session_id", loose.Id), ("timeout", 30)));
        _settings.ShellPolice = true;
        Assert.Equal([@"cd C:\", "cd .."], _gate.Refusals);   // the two policed writes, noted on the gate (2026-09-26)

        // A forbidden string in what goes to stdin (2026-10-03): refused, nothing sent, noted on the gate; the user's line names it.
        _settings.ShellPoliceForbiddenStrings = ["shutdown"];
        var guarded = Start("set /p name=&& call echo hello %name%");
        var shown = Assert.IsType<ToolShownResult>(await _tool.InvokeAsync(Args(("action", "submit"), ("session_id", guarded.Id), ("data", "SHUTDOWN /s"))));
        Assert.Equal(ShellText.Forbidden, shown.Text);
        Assert.Equal(ShellText.ForbiddenShown("shutdown"), shown.Shown);

        // The SQLite police (2026-10-05): what goes to stdin reaching SQLite is refused while the SQLite tools are on, nothing sent.
        _files.Databases = () => Files.DatabaseGuard.ByExtension;
        var policed = Assert.IsType<ToolShownResult>(await _tool.InvokeAsync(Args(("action", "submit"), ("session_id", guarded.Id), ("data", "sqlite3 shop.db"))));
        Assert.Equal(ShellText.SqlitePoliced, policed.Text);
        Assert.Equal("SQLite: 'sqlite3' — not run", policed.Shown);
        _files.Databases = null;

        // The server-database police (2026-10-05): stdin that reaches a family whose tools are on.
        _files.ServerDatabases = () => new Shell.ServerDatabaseGuard([new("PostgreSQL", "postgres_query", "postgres_execute", Shell.ServerDatabasePolice.PostgresWords, ["pg01"])]);
        policed = Assert.IsType<ToolShownResult>(await _tool.InvokeAsync(Args(("action", "submit"), ("session_id", guarded.Id), ("data", "psql -h pg01"))));
        Assert.StartsWith(ShellText.ServerDatabaseHead, policed.Text);
        Assert.Equal("PostgreSQL: 'psql' — not run", policed.Shown);
        _files.ServerDatabases = null;

        Assert.Equal("sent a line to " + guarded.Id, await Invoke(("action", "submit"), ("session_id", guarded.Id), ("data", "sub")));
        Assert.Equal(guarded.Id + " exited 0 after 0.0 s (cmd): set /p name=&& call echo hello %name% — 1 new line\nhello sub", await Invoke(("action", "wait"), ("session_id", guarded.Id), ("timeout", 30)));
        Assert.Equal([@"cd C:\", "cd ..", "SHUTDOWN /s", "sqlite3 shop.db", "psql -h pg01"], _gate.Refusals);
        _settings.ShellPoliceForbiddenStrings = [];

        var sleeper = Start("ping -n 30 127.0.0.1 >nul");
        var wait = _tool.InvokeAsync(Args(("action", "wait"), ("session_id", sleeper.Id), ("timeout", 5)));
        await Task.Delay(100);
        _time.Advance(TimeSpan.FromSeconds(6));
        Assert.Equal(sleeper.Id + " still running after 5 s (cmd): ping -n 30 127.0.0.1 >nul — no new output\n(no output)", (string)(await wait.AsTask().WaitAsync(TimeSpan.FromSeconds(30)))!);
        Assert.Equal("Error: " + sleeper.Id + " is still running; kill it first", await Invoke(("action", "close"), ("session_id", sleeper.Id)));
        Assert.Equal("Error: data is required for write and submit", await Invoke(("action", "write"), ("session_id", sleeper.Id)));
        Assert.Equal("Error: timeout must be 1 to 600 for wait", await Invoke(("action", "wait"), ("session_id", sleeper.Id), ("timeout", 601)));
        string killed = await Invoke(("action", "kill"), ("session_id", sleeper.Id));
        Assert.Matches("^killed " + sleeper.Id + " \\(cmd, pid [0-9]+\\) after 6\\.0 s: ping -n 30 127\\.0\\.0\\.1 >nul$", killed);
        Assert.True(sleeper.Killed);
        Assert.Contains("5 processes (0 running)", await Invoke(("action", "list")));   // the two typed-at ones above too (2026-09-22), and the forbidden string's (2026-10-03)
    }

    [WindowsFact]
    public async Task Refusals_ArePinned()
    {
        Assert.Equal("Error: 'dance' is not one of list, poll, log, wait, kill, write, submit, close for 'action'", await Invoke(("action", "dance")));
        Assert.Equal("Error: session_id is required for every action but list", await Invoke(("action", "poll")));
        Assert.Equal("Error: no process matches 'proc_9'", await Invoke(("action", "poll"), ("session_id", "proc_9")));
        var a = Start("echo a");
        var b = Start("echo b");
        await Exit(a);
        await Exit(b);
        Assert.Equal("Error: 'proc_' matches 2 processes: " + a.Id + ", " + b.Id, await Invoke(("action", "poll"), ("session_id", "proc_")));
    }

    [WindowsFact]
    public async Task Notify_QueuesAnAlertAndANote_OncePerExit_AndTheCapsHold()
    {
        var quiet = Start("echo q");
        var loud = Start("echo l & exit /b 3", notify: true);
        await Exit(quiet);
        await Exit(loud);

        Assert.True(_registry.HasAlerts);
        Assert.True(_registry.TryTakeAlert(out var alert));
        Assert.Equal(loud.Id + " exited 3 after 0.0 s: echo l & exit /b 3", ShellText.AlertLine(alert));
        Assert.False(_registry.TryTakeAlert(out _));
        Assert.Equal(1, _signals);
        Assert.Equal([loud.Id], _registry.PeekNotes());   // a peek leaves the note for the turn (2026-11-24, review #58)
        Assert.Equal([loud.Id], _registry.PeekNotes());
        Assert.Equal([loud.Id], _registry.TakeNotes());
        Assert.Empty(_registry.TakeNotes());
        Assert.Empty(_registry.PeekNotes());

        var killed = Start("ping -n 30 127.0.0.1 >nul", notify: true);
        killed.Kill();
        await Exit(killed);
        Assert.True(_registry.TryTakeAlert(out var killedAlert));
        Assert.Equal(killed.Id + " was killed after 0.0 s: ping -n 30 127.0.0.1 >nul", ShellText.AlertLine(killedAlert));
        Assert.Equal([killed.Id], _registry.TakeNotes());

        // Closed before the note was taken: the note goes with it.
        var closed = Start("echo c", notify: true);
        await Exit(closed);
        Assert.True(_registry.Close(closed));
        Assert.Empty(_registry.TakeNotes());
        Assert.True(_registry.TryTakeAlert(out _));   // the alert was already queued at the exit

        Assert.Equal(16, ProcessRegistry.MaxRunning);
        Assert.Equal(64, ProcessRegistry.MaxKept);
        Assert.Equal(5, ProcessRegistry.MaxNotesPerTurn);

        // A peek caps at what one turn takes.
        for (int i = 0; i <= ProcessRegistry.MaxNotesPerTurn; i++)
        {
            await Exit(Start("echo n", notify: true));
        }

        Assert.Equal(ProcessRegistry.MaxNotesPerTurn, _registry.PeekNotes().Count);
        Assert.Equal(_registry.PeekNotes(), _registry.TakeNotes());
        Assert.Single(_registry.PeekNotes());
    }

    /// <summary>A tool whose wait streams into <paramref name="view"/>, noting the start cursor it was given and whether the footer's flag was up.</summary>
    private ProcessTool Watched(FakeShellRunView view, List<(long Start, bool Waiting)> calls) =>
        new(_registry, _files, () => _settings, _gate) { Watching = (session, start) => { calls.Add((start, session.ModelWaiting)); return view; } };

    /// <summary>
    /// process wait streams into a view (2026-12-07, the user's ask): from the lines the model hasn't polled, on the view's own cursor (the
    /// model's answer still holds them), the view ended once before the result, the footer's flag up for the wait alone.
    /// </summary>
    [WindowsFact]
    public async Task Wait_StreamsFromThePollCursor_WithoutMovingIt()
    {
        var session = Start("echo one& ping -n 2 127.0.0.1 >nul& echo two& echo three");
        while (session.Output.TotalLines == 0)
        {
            await Task.Delay(20);
        }

        Assert.Contains("one", await Invoke(("action", "poll"), ("session_id", session.Id)));
        var view = new FakeShellRunView();
        var calls = new List<(long Start, bool Waiting)>();
        string waited = (string)(await Watched(view, calls).InvokeAsync(Args(("action", "wait"), ("session_id", session.Id), ("timeout", 60))))!;

        Assert.Equal([(1L, true)], calls);
        Assert.Equal(["two", "three"], view.Lines.Select(l => l.Trim()));
        Assert.Equal(1, view.Ended);
        Assert.False(view.LinesAfterEnd);
        Assert.StartsWith(session.Id + " exited 0", waited);
        Assert.Equal(["two", "three"], waited.Split('\n').Skip(1).Select(l => l.Trim()));   // the model's cursor never moved with the view's
        Assert.False(session.ModelWaiting);
    }

    /// <summary>
    /// The wait's last draw shows a prompt with no newline (2026-12-08, review fix #69), as the model's answer does; and lines the buffer dropped
    /// before the wait could draw them are told to the view, never passed over (review fix #32).
    /// </summary>
    [WindowsFact]
    public async Task Wait_DrawsTheUnfinishedPrompt_AndTellsTheViewOfDroppedLines()
    {
        var session = Start("set /p =ready? <nul& ping -n 60 127.0.0.1 >nul");
        var view = new FakeShellRunView();
        var calls = new List<(long Start, bool Waiting)>();
        Assert.Contains("'ready?' seen", (string)(await Watched(view, calls).InvokeAsync(Args(("action", "wait"), ("session_id", session.Id), ("timeout", 60), ("until", "ready?"))))!);
        Assert.Equal(["ready?"], view.Lines.Select(l => l.Trim()));
        Assert.Equal(0, view.Gaps);
        session.Kill();

        var chatty = Start("for /L %i in (1,1," + (OutputBuffer.DefaultMaxLines + 50).ToString(System.Globalization.CultureInfo.InvariantCulture) + ") do @echo %i");
        await chatty.Exited.WaitAsync(TimeSpan.FromSeconds(120));
        var dropped = new FakeShellRunView();
        await Watched(dropped, calls).InvokeAsync(Args(("action", "wait"), ("session_id", chatty.Id), ("timeout", 5)));
        Assert.Equal(chatty.Output.FirstKeptLine - 1, dropped.Gaps);
        Assert.True(dropped.Gaps >= 50);
        Assert.Equal(OutputBuffer.DefaultMaxLines, dropped.Lines.Count);
    }

    /// <summary>A wait's view ends, and the footer's flag drops, on a timeout, an until match and a cancel too (2026-12-07); the run keeps going.</summary>
    [WindowsFact]
    public async Task Wait_EndsItsViewAndItsFlag_OnTimeoutUntilAndCancel()
    {
        var session = Start("echo ready& ping -n 60 127.0.0.1 >nul");
        var view = new FakeShellRunView();
        var calls = new List<(long Start, bool Waiting)>();
        var tool = Watched(view, calls);

        Assert.Contains("'ready' seen", (string)(await tool.InvokeAsync(Args(("action", "wait"), ("session_id", session.Id), ("timeout", 60), ("until", "ready"))))!);
        Assert.Equal(1, view.Ended);
        Assert.False(session.ModelWaiting);

        var timed = tool.InvokeAsync(Args(("action", "wait"), ("session_id", session.Id), ("timeout", 5)));
        await Task.Delay(100);
        Assert.True(session.ModelWaiting);
        Assert.Equal(" · the model's process wait waits on it", NeonSidekick.Viewer.ProcessWindowText.Clause(session));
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

    /// <summary>
    /// An ending the model read whole, through wait or poll, seeds no poll next turn (2026-12-07, the user's call); the user's alert still comes.
    /// One met only through log, its own kill or a write's error is still seeded: those answers don't carry the exit and every unread line.
    /// </summary>
    [WindowsFact]
    public async Task ASeenEnding_SeedsNoPoll_AndOneNotReadWhole_StillDoes()
    {
        var waited = Start("echo w& exit /b 2", notify: true);
        Assert.StartsWith(waited.Id + " exited 2", await Invoke(("action", "wait"), ("session_id", waited.Id), ("timeout", 60)));
        await Exit(waited);
        Assert.True(waited.ExitSeen);
        Assert.Empty(_registry.TakeNotes());
        Assert.True(_registry.TryTakeAlert(out var alert));
        Assert.Equal(waited.Id, alert.Id);

        var polled = Start("echo p", notify: true);
        await Exit(polled);
        Assert.Equal([polled.Id], _registry.PeekNotes());
        Assert.StartsWith(polled.Id + " exited 0", await Invoke(("action", "poll"), ("session_id", polled.Id)));
        Assert.Empty(_registry.TakeNotes());

        var logged = Start("echo l", notify: true);
        await Exit(logged);
        await Invoke(("action", "log"), ("session_id", logged.Id));
        var written = Start("echo x", notify: true);
        await Exit(written);
        Assert.StartsWith("Error: ", await Invoke(("action", "write"), ("session_id", written.Id), ("data", "y")));
        var killed = Start("ping -n 30 127.0.0.1 >nul", notify: true);
        Assert.StartsWith("killed " + killed.Id, await Invoke(("action", "kill"), ("session_id", killed.Id)));
        await Exit(killed);
        Assert.Equal([logged.Id, written.Id, killed.Id], _registry.TakeNotes());

        // A running poll reads nothing as seen.
        var running = Start("ping -n 30 127.0.0.1 >nul", notify: true);
        await Invoke(("action", "poll"), ("session_id", running.Id));
        Assert.False(running.ExitSeen);

        // Seen ahead of the watch's note (the race: the exit task can complete before the watch adds it): the note never comes.
        _registry.Seen(running);
        running.Kill();
        await Exit(running);
        Assert.Empty(_registry.TakeNotes());
    }

    [WindowsFact]
    public async Task Eviction_KeepsTheNewestFinished()
    {
        var first = Start("echo first");
        await Exit(first);
        for (int i = 0; i < ProcessRegistry.MaxKept; i++)
        {
            await Exit(Start("echo " + i.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        Assert.Equal(ProcessRegistry.MaxKept, _registry.List().Count);
        Assert.DoesNotContain(first, _registry.List());
        Assert.Equal(FindOutcome.None, _registry.Find(first.Id, out _, out _));
    }

    [WindowsFact]
    public async Task TooManyRunning_IsRefused_AndDisposeKillsThemAll()
    {
        var sleepers = new List<ProcessSession>();
        for (int i = 0; i < ProcessRegistry.MaxRunning; i++)
        {
            sleepers.Add(Start("ping -n 30 127.0.0.1 >nul"));
        }

        var ex = Assert.Throws<ShellStartException>(() => Start("echo no"));
        Assert.Equal("Error: too many background processes (16); kill or close one", ex.Message);
        Assert.Equal(16, _registry.Running);
        // The cap is each owner's (2026-10-11, the review): the model's sixteen leave the user's own /cmd --bg free, and the other way round.
        sleepers.Add(Start("ping -n 30 127.0.0.1 >nul", mine: true));
        Assert.Equal(17, _registry.Running);

        _registry.Dispose();
        foreach (var sleeper in sleepers)
        {
            Assert.True(sleeper.Killed);
            await sleeper.Exited.WaitAsync(TimeSpan.FromSeconds(15));   // Dispose waited for each kill to land (2026-09-22): the exits are in, or nearly
        }

        Assert.Empty(_registry.List());
        Assert.Throws<ObjectDisposedException>(() => Start("echo after"));
    }

    [Fact]
    public void PendingCallId_IsNineChars_AndOpeningByRule()
    {
        Assert.Equal("neonp2a1b", Llm.Assistant.PendingCallId("proc_3f2a1b"));
        Assert.Equal("neonp00ab", Llm.Assistant.PendingCallId("ab"));
        Assert.True(Llm.Assistant.IsOpeningCallId("neonp2a1b"));
        Assert.False(Llm.Assistant.IsOpeningCallId("neonp2a1bx"));
        Assert.False(Llm.Assistant.IsOpeningCallId("call_1"));
        Assert.True(Llm.Assistant.IsOpeningCallId(Llm.Assistant.OpeningClockCallId));
    }
}

using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Settings;
using NeonSidekick.Shell;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary><c>run_command</c> over a temp sandbox and real <c>cmd.exe</c> children (2026-09-21): the pinned schema, every refusal, the gate in front, the result text, the cut and its spill file.</summary>
public sealed class RunCommandToolTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
    private readonly string _root;
    private readonly ManualTimeProvider _time = new();
    private readonly AppSettingsData _settings = new() { ShellCommandPolicy = "yolo", ShellDefault = "cmd" };
    private readonly Files.WorkingDirectory _files;
    private readonly Interpreters _interpreters;
    private readonly List<CommandRequest> _asked = new();
    private CommandChoice? _answer = CommandChoice.Deny;
    private readonly ProcessRegistry _registry;
    private readonly ShellRunner _runner;
    private int _signals;
    private readonly RunCommandTool _tool;
    private readonly CommandGate _gate;

    public RunCommandToolTests()
    {
        _root = Path.Combine(_dir, "files");
        Directory.CreateDirectory(_root);
        _files = new Files.WorkingDirectory(() => _root, _time);
        _interpreters = new Interpreters(_ => null);
        var list = new CommandAllowList(() => _settings.ShellCommandAllowed, merged => _settings.ShellCommandAllowed = [.. merged]);
        _gate = new CommandGate(() => _settings, list, (request, _) => { _asked.Add(request); return Task.FromResult(_answer); });
        var runner = new ShellRunner(_time);
        _runner = runner;
        _registry = new ProcessRegistry(runner, new Random(1), () => Interlocked.Increment(ref _signals));
        _tool = App.ChatScreen.ShellTools(runner, _registry, _files, _gate, _interpreters, () => _settings, new Random(1)).OfType<RunCommandTool>().Single();
    }

    /// <summary>
    /// A foreground run streams into a view (2026-12-06, Item #9): its lines in order, the view ended once, before the result comes back; with
    /// none the tool waits as before.
    /// </summary>
    [WindowsFact]
    public async Task AWatchedRun_StreamsItsLines_AndEndsTheViewBeforeTheResult()
    {
        var view = new FakeShellRunView();
        var tool = new RunCommandTool(_runner, _registry, _files, _gate, _interpreters, () => _settings, new Random(1)) { Watching = _ => view };
        string result = (string)(await tool.InvokeAsync(Args(("command", "echo one& echo two& echo three"))))!;

        Assert.Contains("three", result);
        Assert.Equal(["one", "two", "three"], view.Lines.Select(l => l.Trim()));
        Assert.Equal(1, view.Ended);
        Assert.False(view.LinesAfterEnd);
        Assert.Contains("one", await Invoke(("command", "echo one")));   // no view: as before
    }

    public void Dispose()
    {
        _registry.Dispose();
        GitAccessTests.DeleteTree(_dir);
    }

    /// <summary>
    /// Under <c>custom</c> (2026-12-24) without its firewall rules, or with an entry that can't be read, nothing runs and the model is told what the
    /// user does about it.
    /// </summary>
    [WindowsFact]
    public async Task UnderCustom_WithoutItsRules_NothingRuns()
    {
        _settings.ShellCommandPolicy = "yolo";
        _settings.ShellIsolation = true;
        _settings.ShellIsolationNetwork = "custom";
        _settings.ShellIsolationHosts = ["192.168.1.1:443"];
        string profile = Path.Combine(_dir, "profile");
        Directory.CreateDirectory(Path.Combine(profile, "configs"));
        var files = new Files.WorkingDirectory(() => _root, _time) { ProfileDirectory = () => profile };
        using var container = new ShellContainer(new FakeShellContainerSystem(Path.Combine(_dir, "packages")),
            new ShellContainerOptions { Firewall = new FakeFirewallSystem(), LiveJobs = _ => 0, TerminateJobs = _ => 0 });
        var tool = new RunCommandTool(_runner, _registry, files, _gate, _interpreters, () => _settings, new Random(1)) { Container = container };

        var here = ShellHost.Here;
        try
        {
            ShellHost.Here = here with { AppHome = () => Path.Combine(_dir, "home") };   // the tests' process sets none
            Assert.Equal(ShellText.IsolationFirewallRefusal(FirewallState.RulesDiffer), (await tool.InvokeAsync(Args(("command", "echo hi"), ("shell", "cmd"))))!.ToString());
            _settings.ShellIsolationHosts = ["nas"];
            Assert.Equal(ShellText.IsolationHostsUnreadable(ShellText.HostUnreadable("nas", ShellText.HostNotAddress("nas"))), (await tool.InvokeAsync(Args(("command", "echo hi"), ("shell", "cmd"))))!.ToString());
        }
        finally
        {
            ShellHost.Here = here;
        }

        Assert.Empty(_registry.List());
    }

    private static AIFunctionArguments Args(params (string Name, object? Value)[] pairs) => new(pairs.ToDictionary(p => p.Name, p => p.Value));

    private async Task<string> Invoke(params (string Name, object? Value)[] pairs) => (string)(await _tool.InvokeAsync(Args(pairs)))!;

    /// <summary>A NUL in the command is refused before anything is asked or started, under every shell (2026-12-24): the line would end there.</summary>
    [Theory]
    [InlineData("cmd")]
    [InlineData("powershell")]
    [InlineData("bash")]
    public async Task ANulInTheCommand_IsRefused_NothingAskedOrStarted(string shell)
    {
        _settings.ShellCommandPolicy = "ask";
        Assert.Equal(ShellText.CommandHasNul, await Invoke(("command", "echo a\0 & echo b"), ("shell", shell)));
        Assert.Empty(_asked);
        Assert.Empty(_registry.List());
    }

    [WindowsFact]
    public void Name_Schema_AndDescription_ArePinned()
    {
        Assert.Equal("run_command", _tool.Name);
        Assert.Equal(["run_command", "process", "execute_code"], ShellToolNames.All);
        // The description follows Shell police (2026-09-22): on, the command stays under the working directory; off, it starts there and nothing more — neither says "not confined".
        Assert.Equal(
            "Runs a command line in a shell on the user's computer and returns its exit code and output. " +
            "It runs in the working directory and may only name paths under it (relative, or absolute under it); the user approves a command before it runs and may deny it. " +
            "Use it for a program, a build, a test or a script the user asks for, never for what another tool does (files, git, the web, SQL); a denied or refused command must not be retried or worked around. " +
            "Use background for a server or a long job and the process tool to read it.",
            _tool.Description);
        Assert.Equal(RunCommandTool.DescriptionPoliced, _tool.Description);
        _settings.ShellPolice = false;
        Assert.Equal(
            "Runs a command line in a shell on the user's computer and returns its exit code and output. " +
            "It starts in the working directory; the user approves a command before it runs and may deny it. " +
            "Use it for a program, a build, a test or a script the user asks for, never for what another tool does (files, git, the web, SQL); a denied command must not be retried or worked around. " +
            "Use background for a server or a long job and the process tool to read it.",
            _tool.Description);
        Assert.Equal(RunCommandTool.DescriptionUnpoliced, _tool.Description);
        Assert.DoesNotContain("confined", RunCommandTool.DescriptionUnpoliced);
        Assert.DoesNotContain("under it", RunCommandTool.DescriptionUnpoliced);
        _settings.ShellPolice = true;
        var schema = _tool.JsonSchema;
        Assert.Equal("object", schema.GetProperty("type").GetString());
        Assert.Equal(["command", "shell", "workdir", "timeout", "background", "notify"], schema.GetProperty("properties").EnumerateObject().Select(p => p.Name));
        Assert.Equal("boolean", schema.GetProperty("properties").GetProperty("background").GetProperty("type").GetString());
        Assert.Equal("boolean", schema.GetProperty("properties").GetProperty("notify").GetProperty("type").GetString());
        Assert.Equal(["command"], schema.GetProperty("required").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(["powershell", "cmd"], schema.GetProperty("properties").GetProperty("shell").GetProperty("enum").EnumerateArray().Select(e => e.GetString()));   // no PATH: bash is not found
        Assert.Equal("The shell that runs it; leave it out for the user's default (cmd).", schema.GetProperty("properties").GetProperty("shell").GetProperty("description").GetString());
        Assert.Equal("integer", schema.GetProperty("properties").GetProperty("timeout").GetProperty("type").GetString());
        Assert.Equal("Seconds to wait before the command is stopped, 1 to 3600; leave it out for the user's default. Over 600 the command runs in the background instead.", schema.GetProperty("properties").GetProperty("timeout").GetProperty("description").GetString());
        foreach (var property in schema.GetProperty("properties").EnumerateObject())
        {
            Assert.False(string.IsNullOrWhiteSpace(property.Value.GetProperty("description").GetString()), property.Name + " has a description");
        }

        // The schema follows the settings: the default named, the cap quoted, one parse per change.
        _settings.ShellDefault = "powershell";
        _settings.ShellForegroundCapSeconds = 60;
        Assert.Equal("The shell that runs it; leave it out for the user's default (powershell).", _tool.JsonSchema.GetProperty("properties").GetProperty("shell").GetProperty("description").GetString());
        Assert.Contains("Over 60 the command", _tool.JsonSchema.GetProperty("properties").GetProperty("timeout").GetProperty("description").GetString());
        Assert.Equal(["powershell", "cmd"], _tool.AvailableShells);
        Assert.Equal("powershell", _tool.DefaultShell);
        Assert.Equal(600, RunCommandTool.ForegroundCap(new AppSettingsData()));
        Assert.Equal(3600, RunCommandTool.ForegroundCap(new AppSettingsData { ShellForegroundCapSeconds = 99999 }));
    }

    [WindowsFact]
    public async Task Police_RefusesAnOutsidePath_BeforeTheGate_AndOffLetsItThrough()
    {
        // Shell police (2026-09-22): under ask, a line naming a path outside the sandbox is refused with the 👮 sentence and the asker is never called.
        _settings.ShellCommandPolicy = "ask";
        Directory.CreateDirectory(Path.Combine(_root, "sub"));
        Assert.Equal(@"Error: outside the working directory: 'C:\Windows\win.ini' — a command or a script may only name paths under it. Do not try another way to reach it; tell the user it was refused.", await Invoke(("command", @"type C:\Windows\win.ini")));
        Assert.Equal(@"Error: outside the working directory: '..\..' — a command or a script may only name paths under it. Do not try another way to reach it; tell the user it was refused.", await Invoke(("command", @"cd ..\.."), ("workdir", "sub")));   // relative to the workdir: sub\..\.. leaves the root
        Assert.Equal("Error: outside the working directory: '~' — a command or a script may only name paths under it. Do not try another way to reach it; tell the user it was refused.", await Invoke(("command", "dir ~")));
        Assert.Equal("Error: outside the working directory: '%USERPROFILE%' — a command or a script may only name paths under it. Do not try another way to reach it; tell the user it was refused.", await Invoke(("command", "dir %USERPROFILE%\\Desktop")));
        Assert.Empty(_asked);
        // A line under the root is put to the gate as before (the asker denies here).
        Assert.Equal("Error: the command was denied by the user: dir " + _root + "; do not retry it or work around the refusal", await Invoke(("command", "dir " + _root)));
        Assert.Equal("Error: the command was denied by the user: cd ..; do not retry it or work around the refusal", await Invoke(("command", "cd .."), ("workdir", "sub")));   // sub\.. is the root
        Assert.Equal(2, _asked.Count);
        // Off: the same line reaches the gate.
        _settings.ShellPolice = false;
        Assert.Equal(@"Error: the command was denied by the user: type C:\Windows\win.ini; do not retry it or work around the refusal", await Invoke(("command", @"type C:\Windows\win.ini")));
        Assert.Equal(3, _asked.Count);

        // Every one of them is in the gate's record (2026-09-26): the police's four, then the three denials.
        Assert.Equal([@"type C:\Windows\win.ini", @"cd ..\..", "dir ~", "dir %USERPROFILE%\\Desktop", "dir " + _root, "cd ..", @"type C:\Windows\win.ini"], _gate.Refusals);
    }

    [Fact]
    public async Task ForbiddenStrings_AreRefusedBeforeTheGate_EvenUnderYolo_TheModelNeverToldWhich()
    {
        // Shell › Police forbidden (2026-10-03): case and spacing ignored, refused before the gate (yolo here, so nothing would ask anyway).
        _settings.ShellPoliceForbiddenStrings = ["rd /s", "format"];
        var answer = await _tool.InvokeAsync(Args(("command", "RD   /S /Q build")));
        var shown = Assert.IsType<ToolShownResult>(answer);
        Assert.Equal(ShellText.Forbidden, shown.Text);
        Assert.Equal("forbidden string 'rd /s' — not run", shown.Shown);
        Assert.DoesNotContain("rd", shown.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(["RD   /S /Q build"], _gate.Refusals);   // counted: headless's exit 3

        // Under ask the pane is never put to it; a line with none of them still is (denied here).
        _settings.ShellCommandPolicy = "ask";
        Assert.IsType<ToolShownResult>(await _tool.InvokeAsync(Args(("command", "echo x & format build"))));
        Assert.Empty(_asked);
        Assert.StartsWith("Error: the command was denied by the user", await Invoke(("command", "echo fine")));
        Assert.Single(_asked);

        // Under the police's own switch (the user's call): off, the line goes to the gate.
        _settings.ShellPolice = false;
        Assert.StartsWith("Error: the command was denied by the user", await Invoke(("command", "format build")));
        Assert.Equal(2, _asked.Count);

        // An empty list refuses nothing.
        _settings.ShellPolice = true;
        _settings.ShellPoliceForbiddenStrings = [];
        Assert.StartsWith("Error: the command was denied by the user", await Invoke(("command", "format build")));
        Assert.Equal(3, _asked.Count);
    }

    [Fact]
    public async Task SqlitePolice_RefusesALineOrItsScriptFile_EvenUnderYolo_WhileTheSqliteToolsAreOn()
    {
        // 2026-10-05: a model under yolo wrote a script that inserted into a database SQLite mode kept read-only.
        _files.Databases = () => Files.DatabaseGuard.ByExtension;
        var shown = Assert.IsType<ToolShownResult>(await _tool.InvokeAsync(Args(("command", "sqlite3 shop.db \"DELETE FROM t\""))));
        Assert.Equal(ShellText.SqlitePoliced, shown.Text);
        Assert.Equal("SQLite: 'sqlite3' — not run", shown.Shown);

        File.WriteAllText(Path.Combine(_root, "insert.py"), "import sqlite3\nsqlite3.connect('shop.db').execute('INSERT INTO t VALUES (1)')\n");
        shown = Assert.IsType<ToolShownResult>(await _tool.InvokeAsync(Args(("command", "python insert.py"))));
        Assert.Equal("SQLite: 'sqlite3' in insert.py — not run", shown.Shown);
        Assert.Equal(["sqlite3 shop.db \"DELETE FROM t\"", "python insert.py"], _gate.Refusals);   // counted: headless's exit 3

        // A line with nothing of SQLite runs (yolo).
        Assert.Contains("fine", await Invoke(("command", "echo fine")));

        // Under Shell police (the user's call): off, the line goes to the gate (yolo runs it; no sqlite3 here, so it fails as a command).
        _settings.ShellPolice = false;
        Assert.False(ShellText.IsPoliced(await Invoke(("command", "sqlite3 shop.db .tables"))));
        _settings.ShellPolice = true;

        // The SQLite tools off: no guard, nothing refused.
        _files.Databases = () => null;
        Assert.False(ShellText.IsPoliced(await Invoke(("command", "sqlite3 shop.db .tables"))));
        Assert.Equal(2, _gate.Refusals.Count);
    }

    [Fact]
    public async Task ServerDatabasePolice_RefusesALineOrItsScriptFile_EvenUnderYolo_WhileAFamilysToolsAreOn()
    {
        // 2026-10-05, SQLite's rule mirrored: a client, a driver or a configured host of a family whose tools are on.
        _files.ServerDatabases = () => new Shell.ServerDatabaseGuard([new("PostgreSQL", "postgres_query", "postgres_execute", Shell.ServerDatabasePolice.PostgresWords, ["pg01"])]);
        var shown = Assert.IsType<ToolShownResult>(await _tool.InvokeAsync(Args(("command", "psql -h pg01 -c \"DROP TABLE t\""))));
        Assert.StartsWith(ShellText.ServerDatabaseHead + ": while the PostgreSQL tools are on", shown.Text);
        Assert.Equal("PostgreSQL: 'psql' — not run", shown.Shown);

        File.WriteAllText(Path.Combine(_root, "load.py"), "import psycopg\npsycopg.connect('host=pg01')\n");
        shown = Assert.IsType<ToolShownResult>(await _tool.InvokeAsync(Args(("command", "python load.py"))));
        Assert.Equal("PostgreSQL: 'psycopg' in load.py — not run", shown.Shown);
        Assert.Equal(["psql -h pg01 -c \"DROP TABLE t\"", "python load.py"], _gate.Refusals);
        Assert.Contains("fine", await Invoke(("command", "echo fine")));

        _settings.ShellPolice = false;
        Assert.False(ShellText.IsPoliced(await Invoke(("command", "echo pg01"))));
        _settings.ShellPolice = true;
        _files.ServerDatabases = () => null;
        Assert.False(ShellText.IsPoliced(await Invoke(("command", "echo pg01"))));
        Assert.Equal(2, _gate.Refusals.Count);
        _files.ServerDatabases = null;
    }

    [WindowsFact]
    public async Task PreferNative_SendsALineBackToItsTool_OnceATurn_BeforeTheGate()
    {
        // Shell › Prefer native tools (2026-09-26): under ask, a line a tool the turn offers covers comes back not run, and the asker is never called.
        _settings.ShellCommandPolicy = "ask";
        _tool.BeginTurn([ReadFileTool.ToolName, SearchFilesTool.ToolName, GitStatusTool.ToolName, RunCommandTool.ToolName]);
        string back = "Not run: 'type' has a tool of its own — call read_file instead. If read_file cannot do this, say why and call run_command again with the same command; the user will be asked.";
        Assert.Equal(back, await Invoke(("command", "type notes.txt")));
        Assert.Equal(ShellText.UseNative("dir", SearchFilesTool.ToolName), await Invoke(("command", "dir /s *.cs")));
        Assert.Equal(ShellText.UseNative("git status", GitStatusTool.ToolName), await Invoke(("command", "git status --short")));
        Assert.Empty(_asked);
        Assert.Empty(_gate.Refusals);   // not a refusal: headless's exit 3 does not count it

        // The same line again in the turn goes on to the gate: a real need still reaches the user.
        Assert.StartsWith("Error: the command was denied by the user: type notes.txt", await Invoke(("command", "type notes.txt")));
        Assert.Single(_asked);
        // A tool not offered, a compound line, a verb with no tool: the gate, as before.
        await Invoke(("command", "curl http://example.com"));
        await Invoke(("command", "type a.txt | find \"x\""));
        await Invoke(("command", "git push"));
        Assert.Equal(4, _asked.Count);

        // A new turn starts over.
        _tool.BeginTurn([ReadFileTool.ToolName]);
        Assert.Equal(back, await Invoke(("command", "type notes.txt")));
        Assert.Equal(4, _asked.Count);
    }

    [WindowsFact]
    public async Task PreferNative_Off_OrAnOutsidePathWithThePoliceOff_GoesToTheGate()
    {
        _settings.ShellCommandPolicy = "ask";
        _tool.BeginTurn([ReadFileTool.ToolName]);
        _settings.ShellPreferNative = false;
        Assert.StartsWith("Error: the command was denied by the user", await Invoke(("command", "type notes.txt")));
        // On, but the line names a path no native tool reaches (the police off): the shell's alone.
        _settings.ShellPreferNative = true;
        _settings.ShellPolice = false;
        Assert.StartsWith("Error: the command was denied by the user", await Invoke(("command", @"type C:\Windows\win.ini")));
        Assert.Equal(2, _asked.Count);
        // … and a line under the root still goes back to read_file.
        Assert.Equal(ShellText.UseNative("type", ReadFileTool.ToolName), await Invoke(("command", "type notes.txt")));
        Assert.Equal(2, _asked.Count);
    }

    [WindowsFact]
    public async Task Echo_UnderYolo_IsTheHeaderAndTheOutput()
    {
        string result = await Invoke(("command", "echo hi"));

        Assert.Equal("exit 0 in 0.0 s (cmd): echo hi\nhi", result);   // the manual clock: no time passes
        Assert.Empty(_asked);
    }

    [WindowsFact]
    public async Task ExitCode_Stderr_AndTheShellArgument_ComeThrough()
    {
        Assert.Equal("exit 4 in 0.0 s (cmd): echo out & echo err 1>&2 & exit /b 4\nout \n\n--- stderr ---\nerr  ", await Invoke(("command", "echo out & echo err 1>&2 & exit /b 4"), ("shell", "cmd")));
        Assert.Equal("exit 0 in 0.0 s (cmd): exit /b 0\n(no output)", await Invoke(("command", "exit /b 0"), ("shell", " CMD ")));
        Assert.Equal("exit 5 in 0.0 s (powershell): exit 5\n(no output)", await Invoke(("command", "exit 5"), ("shell", "powershell")));
    }

    /// <summary>
    /// A native program's stderr under PowerShell (2026-12-01, the isolation hand run: git status's warning made "exit 1" and 5.1's NativeCommandError
    /// block): its bare text under stderr, the program's own exit code kept, 0 or not; a cmdlet's error still fails the run.
    /// </summary>
    [WindowsFact]
    public async Task UnderPowerShell_ANativeProgramsStderr_IsItsText_AndItsExitCodeStands()
    {
        string warned = await Invoke(("command", "cmd /c \"echo out & echo warn 1>&2\""), ("shell", "powershell"));
        Assert.StartsWith("exit 0 in 0.0 s (powershell): ", warned, StringComparison.Ordinal);
        Assert.Contains("--- stderr ---\nwarn", warned, StringComparison.Ordinal);
        Assert.DoesNotContain("NativeCommandError", warned, StringComparison.Ordinal);
        Assert.DoesNotContain("At line", warned, StringComparison.Ordinal);

        Assert.StartsWith("exit 3 in 0.0 s (powershell): ", await Invoke(("command", "cmd /c \"echo bad 1>&2 & exit /b 3\""), ("shell", "powershell")), StringComparison.Ordinal);
        Assert.StartsWith("exit 1 in 0.0 s (powershell): ", await Invoke(("command", "Write-Error nope"), ("shell", "powershell")), StringComparison.Ordinal);
    }

    [WindowsFact]
    public async Task Workdir_IsUnderTheSandbox_AndSetsWhereTheCommandStarts()
    {
        Directory.CreateDirectory(Path.Combine(_root, "sub"));
        Assert.Equal("exit 0 in 0.0 s (cmd): cd\n" + Path.Combine(_root, "sub"), await Invoke(("command", "cd"), ("workdir", "sub")));
        Assert.Equal("exit 0 in 0.0 s (cmd): cd\n" + _root, await Invoke(("command", "cd")));
        Assert.Equal("Error: workdir '..' is outside the working directory", await Invoke(("command", "cd"), ("workdir", "..")));
        Assert.Equal("Error: workdir 'nope' is not a folder", await Invoke(("command", "cd"), ("workdir", "nope")));
    }

    [WindowsFact]
    public async Task Refusals_ArePinned()
    {
        Assert.Equal("Error: command is required", await Invoke());
        Assert.Equal("Error: command is required", await Invoke(("command", "   ")));
        Assert.Equal("Error: 'fish' is not one of powershell, cmd, bash for 'shell'", await Invoke(("command", "ls"), ("shell", "fish")));
        Assert.Equal("Error: bash is not installed (no bash.exe found)", await Invoke(("command", "ls"), ("shell", "bash")));
        Assert.Equal("Error: timeout must be 1 to 3600", await Invoke(("command", "dir"), ("timeout", 0)));
        Assert.Equal("Error: timeout must be 1 to 3600", await Invoke(("command", "dir"), ("timeout", 3601)));
        Assert.Equal("Error: timeout must be 1 to 3600", await Invoke(("command", "dir"), ("timeout", "soon")));
        Assert.Equal("Error: 'maybe' is not one of true, false for 'background'", await Invoke(("command", "dir"), ("background", "maybe")));
        Assert.Equal("Error: '2' is not one of true, false for 'notify'", await Invoke(("command", "dir"), ("notify", 2)));
        Assert.Equal("Error: the command is longer than 8,000 characters; put it in a script file and run that", await Invoke(("command", new string('x', 8001)), ("shell", "powershell")));
        _settings.ShellCommandPolicy = "off";
        Assert.Equal("Error: Shell policy is off: no command runs", await Invoke(("command", "dir")));
    }

    [WindowsFact]
    public async Task Ask_TheGateDecides_AndADenialIsTheSentence()
    {
        _settings.ShellCommandPolicy = "ask";
        _answer = CommandChoice.Deny;
        Assert.Equal("Error: the command was denied by the user: echo no; do not retry it or work around the refusal", await Invoke(("command", "echo no")));
        var request = Assert.Single(_asked);
        Assert.Equal("cmd", request.Kind);
        Assert.Equal("echo no", request.Command);
        Assert.Equal(["echo"], request.Prefixes);
        Assert.False(request.IsScript);

        _answer = CommandChoice.Permanent;
        Assert.Equal("exit 0 in 0.0 s (cmd): echo yes\nyes", await Invoke(("command", "echo yes")));
        Assert.Equal(["echo"], _settings.ShellCommandAllowed);
        Assert.Equal("exit 0 in 0.0 s (cmd): echo again\nagain", await Invoke(("command", "echo again")));
        Assert.Equal(2, _asked.Count);   // the second echo was on the list

        _answer = null;   // never asked
        Assert.StartsWith("Error: the command was not run: there was no screen to ask the user on", await Invoke(("command", "dir")));
    }

    [WindowsFact]
    public async Task Timeout_KillsTheChild_AndSaysSo()
    {
        var run = _tool.InvokeAsync(Args(("command", "ping -n 30 127.0.0.1 >nul"), ("timeout", 2)));
        await Task.Delay(200);   // the child is up and waiting
        _time.Advance(TimeSpan.FromSeconds(3));

        string result = (string)(await run.AsTask().WaitAsync(TimeSpan.FromSeconds(60)))!;
        Assert.Equal("timed out after 2.0 s (cmd, killed): ping -n 30 127.0.0.1 >nul\n(no output)", result);
    }

    [WindowsFact]
    public async Task TheSettingTimeout_IsTheDefault_CappedByTheForegroundCap()
    {
        _settings.ShellTimeoutSeconds = 5000;   // hand-edited over the range: clamped, then capped
        _settings.ShellForegroundCapSeconds = 1;
        var run = _tool.InvokeAsync(Args(("command", "ping -n 30 127.0.0.1 >nul")));
        await Task.Delay(200);
        _time.Advance(TimeSpan.FromSeconds(11));

        string result = (string)(await run.AsTask().WaitAsync(TimeSpan.FromSeconds(60)))!;
        Assert.StartsWith("timed out after 10.0 s (cmd, killed): ping", result);   // the cap's own floor is 10
    }

    [WindowsFact]
    public async Task AMoveToTheBackground_ReturnsAtOnce_AndTheRunLivesOn()
    {
        // 2026-12-05, the user's ask: /process's b (or the window's B twice) ends the model's wait; the registry owns the run from then on.
        var run = _tool.InvokeAsync(Args(("command", "ping -n 30 127.0.0.1 >nul")));
        for (int i = 0; i < 200 && _registry.Foreground().Count == 0; i++)
        {
            await Task.Delay(25);
        }

        var session = Assert.Single(_registry.Foreground());
        Assert.Equal(BackgroundOutcome.Moved, _registry.Background(session));

        string result = (string)(await run.AsTask().WaitAsync(TimeSpan.FromSeconds(60)))!;
        Assert.StartsWith("moved to the background by the user after ", result);
        Assert.Contains("as " + session.Id + " (cmd, pid ", result);
        Assert.False(session.HasExited);   // the tool returned without a kill or a dispose
        Assert.Contains(session, _registry.ListForModel());
        Assert.True(_registry.StopByUser(session));
        await session.Exited.WaitAsync(TimeSpan.FromSeconds(60));
    }

    /// <summary>
    /// A move mid-stream (2026-12-07, review #40): the poll cursor comes from the same read as the lines the result shows, so the
    /// <c>process</c> tool's next read starts on the line after the result's last. The race can't be forced; the invariant it breaks is checked.
    /// </summary>
    [WindowsFact]
    public async Task AMoveMidStream_ThePollCursor_IsTheResultsLastLine()
    {
        var run = _tool.InvokeAsync(Args(("command", "for /L %i in (1,1,10000000) do @echo %i")));
        for (int i = 0; i < 200 && (_registry.Foreground().Count == 0 || _registry.Foreground()[0].Output.TotalLines < 50); i++)
        {
            await Task.Delay(25);
        }

        var session = Assert.Single(_registry.Foreground());
        Assert.Equal(BackgroundOutcome.Moved, _registry.Background(session));
        string result = (string)(await run.AsTask().WaitAsync(TimeSpan.FromSeconds(60)))!;
        long cursor = session.PollCursor;
        Assert.True(_registry.StopByUser(session) || session.HasExited);
        await session.Exited.WaitAsync(TimeSpan.FromSeconds(60));

        string last = result.Split('\n').Select(l => l.Trim()).Last(l => l.Length > 0 && l.All(char.IsAsciiDigit));
        Assert.Equal(long.Parse(last, System.Globalization.CultureInfo.InvariantCulture), cursor);
    }

    [WindowsFact]
    public async Task AForegroundRunStoppedFromTheList_SaysTheUserStoppedIt()
    {
        var run = _tool.InvokeAsync(Args(("command", "ping -n 30 127.0.0.1 >nul")));
        for (int i = 0; i < 200 && _registry.Foreground().Count == 0; i++)
        {
            await Task.Delay(25);
        }

        Assert.True(_registry.StopForeground(Assert.Single(_registry.Foreground())));
        string result = (string)(await run.AsTask().WaitAsync(TimeSpan.FromSeconds(60)))!;
        Assert.StartsWith("stopped by the user after ", result);
    }

    [WindowsFact]
    public async Task Cancellation_KillsTheChild_AndThrows()
    {
        using var cts = new CancellationTokenSource();
        var run = _tool.InvokeAsync(Args(("command", "ping -n 30 127.0.0.1 >nul")), cts.Token);
        await Task.Delay(200);
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.AsTask().WaitAsync(TimeSpan.FromSeconds(60)));
    }

    [WindowsFact]
    public async Task OutputOverTheCap_KeepsHeadAndTail_AndSpillsTheWholeText()
    {
        _settings.ShellOutputMaxChars = 2000;
        string result = await Invoke(("command", "for /l %i in (1,1,400) do @echo line %i"));

        Assert.StartsWith("exit 0 in 0.0 s (cmd): for /l %i in (1,1,400) do @echo line %i — output cut\nline 1\nline 2\n", result);
        Assert.EndsWith("\nline 399\nline 400", result);
        Assert.Contains("\n… (", result);
        Assert.Contains(@" characters cut; the whole output is in .neon\shell\run_", result);
        Assert.True(result.Length < 2400);
        string spill = Assert.Single(Directory.GetFiles(Path.Combine(_root, ShellText.SpillFolderName), "run_*.log"));
        string whole = File.ReadAllText(spill);
        Assert.StartsWith("line 1\nline 2\n", whole);
        Assert.EndsWith("line 400", whole);
        Assert.Equal(400, whole.Split('\n').Length);
    }

    /// <summary>
    /// A run longer than the buffer keeps (2026-10-12, the shell review): the result and the spill both open with the dropped-lines
    /// line, as <c>/cmd</c>'s have since 2026-10-11, so neither claims to be the whole output.
    /// </summary>
    [WindowsFact]
    public async Task OutputOverTheBuffer_SaysHowManyLinesWereNotKept_InTheResultAndTheSpill()
    {
        _settings.ShellOutputMaxChars = 2000;
        string result = await Invoke(("command", "for /l %i in (1,1,5100) do @echo line %i"));

        Assert.Contains("\n" + ShellText.DroppedLine(100) + "\n", result);
        Assert.EndsWith("\nline 5100", result);
        Assert.DoesNotContain("the whole output is in", result);
        Assert.Contains(@"the output kept is in .neon\shell\run_", result);
        string whole = File.ReadAllText(Assert.Single(Directory.GetFiles(Path.Combine(_root, ShellText.SpillFolderName), "run_*.log")));
        Assert.StartsWith(ShellText.DroppedLine(100) + "\nline 101\n", whole);
    }

    [Fact]
    public void Schema_Parses_ForAnyShellSet()
    {
        var schema = RunCommandTool.SchemaFor(["cmd"], "cmd", 1, 3600, 30);
        Assert.Equal(JsonValueKind.Object, schema.ValueKind);
        Assert.Equal(["cmd"], schema.GetProperty("properties").GetProperty("shell").GetProperty("enum").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(["powershell", "cmd", "bash"], RunCommandTool.SchemaFor(["powershell", "cmd", "bash"], "bash", 1, 3600, 600).GetProperty("properties").GetProperty("shell").GetProperty("enum").EnumerateArray().Select(e => e.GetString()));
    }

    /// <summary>Background (2026-09-21): the gate first, then the registry's id at once, the poll hint; with notify the exit is an alert and a note.</summary>
    [WindowsFact]
    public async Task Background_StartsUnderTheRegistry_AndAnswersTheIdAtOnce()
    {
        string result = await Invoke(("command", "echo bg"), ("background", true));

        Assert.Matches("^started proc_[0-9a-f]{6} \\(cmd, pid [0-9]+\\): echo bg\n" + "wait for it with process\\(action: \"wait\", session_id: \"(proc_[0-9a-f]{6})\"\\) \\(up to 600 s a call\\) or poll it with process\\(action: \"poll\", session_id: \"\\1\"\\)\\.$", result);
        var session = Assert.Single(_registry.List());
        Assert.False(session.Notify);
        await session.Exited.WaitAsync(TimeSpan.FromSeconds(60));
        Assert.Equal(["bg"], session.Output.Lines().Select(l => l.Text));
        Assert.False(_registry.TryTakeAlert(out _));
        Assert.Empty(_registry.TakeNotes());

        string notified = await Invoke(("command", "echo done"), ("background", "true"), ("notify", true));
        Assert.EndsWith("; you will be told when it exits if your turn ends first.", notified);
        var second = _registry.List().Single(s => s.Label == "echo done");
        Assert.True(second.Notify);
        await second.Exited.WaitAsync(TimeSpan.FromSeconds(60));
        await second.Watched.WaitAsync(TimeSpan.FromSeconds(60));   // the registry's watcher, done
        Assert.True(_registry.TryTakeAlert(out var alert));
        Assert.Equal((second.Id, "echo done", "cmd", 0, false), (alert.Id, alert.Label, alert.Kind, alert.ExitCode, alert.Killed));
        Assert.Equal([second.Id], _registry.TakeNotes());
        Assert.Equal(1, _signals);
    }

    [WindowsFact]
    public async Task ATimeoutOverTheCap_PromotesToTheBackground()
    {
        _settings.ShellForegroundCapSeconds = 10;
        string result = await Invoke(("command", "echo long"), ("timeout", 11));

        Assert.Matches("^started proc_[0-9a-f]{6} in the background \\(timeout 11 s is over the 10 s foreground cap; cmd, pid [0-9]+\\): echo long\n", result);
        Assert.Single(_registry.List());
    }

    [Fact]
    public async Task Background_TheGateStillDecides()
    {
        _settings.ShellCommandPolicy = "ask";
        _answer = CommandChoice.Deny;
        Assert.StartsWith("Error: the command was denied by the user: echo bg", await Invoke(("command", "echo bg"), ("background", true)));
        Assert.Empty(_registry.List());
    }
}

using System.Collections.Concurrent;
using NeonSidekick.Shell;

namespace NeonSidekick.Tests;

/// <summary>
/// <see cref="ShellDoctor.ProbeToolsAsync"/> (2026-12-03, plan we-re-going-to-start-reactive-taco item #1): each ✓ tool found started through the
/// probes' launch, at once, each up to its timeout. A real <see cref="ShellRunner"/> with no containment (the container's own behavior is a hand
/// run); the launch picks each tool's line by the program the doctor names, and records what it was handed.
/// </summary>
public sealed class ShellDoctorToolProbeTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "neon-tool-probe-" + Guid.NewGuid().ToString("N"));
    private readonly ConcurrentBag<string> _lines = [];

    public ShellDoctorToolProbeTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => GitAccessTests.DeleteTree(_dir);

    /// <summary>A tool's path under the folder: names with letters outside hex, so the folder's GUID never holds one.</summary>
    private string Exe(string name) => Path.Combine(_dir, name + (OperatingSystem.IsWindows() ? ".exe" : ""));

    /// <summary>The tools: one that answers, one that fails on stderr, one that never answers, one refused, one not found, one judged as another program.</summary>
    private List<ShellDoctorTool> Tools() =>
    [
        new("git", Exe("answers"), new ShellProgramVerdict(ShellMark.Good, "")),
        new("python", Exe("fails"), new ShellProgramVerdict(ShellMark.Good, "")),
        new("node", Exe("hangs"), null),
        new("npm", Exe("refused"), new ShellProgramVerdict(ShellMark.Bad, ShellText.DoctorNeedsFolder)),
        new("dotnet", null),
        new("powershell", Exe("store"), new ShellProgramVerdict(ShellMark.Good, ShellText.DoctorStoreFallback, Judged: Exe("answers"))),
    ];

    /// <summary>The launch: the line's program says which script runs, through cmd on Windows and sh elsewhere.</summary>
    private ProcessLaunch Launch(string line)
    {
        _lines.Add(line);
        bool windows = OperatingSystem.IsWindows();
        string script = line.Contains("fails", StringComparison.Ordinal) ? (windows ? "echo boom 1>&2 & exit 3" : "echo boom >&2; exit 3")
            : line.Contains("hangs", StringComparison.Ordinal) ? (windows ? "ping -n 30 127.0.0.1 >nul" : "sleep 30")
            : "exit 0";
        return windows
            ? ShellCommandLine.For(ShellKind.Cmd, script, Path.Combine(Environment.SystemDirectory, "cmd.exe"), _dir)
            : new ProcessLaunch("/bin/sh", ["-c", script], null, _dir, script, "sh");
    }

    [Fact]
    public async Task EachGoodTool_IsStarted_ARefusedOrMissingOneNever_AndEachReadsItsOutcome()
    {
        var runner = new ShellRunner(TimeProvider.System);

        var tools = await ShellDoctor.ProbeToolsAsync(runner, Launch, Tools(), OperatingSystem.IsWindows(), TimeSpan.FromSeconds(3), CancellationToken.None);

        Assert.Equal((true, (string?)null), (tools[0].Ran, tools[0].RunNote));             // exited 0: ran
        Assert.Equal((false, "boom"), (tools[1].Ran, tools[1].RunNote));                  // exit 3: its first error line
        Assert.Equal((false, ShellText.DoctorToolNoAnswer), (tools[2].Ran, tools[2].RunNote));   // past the timeout: no answer
        Assert.Null(tools[3].Ran);                                                         // refused: never started
        Assert.Null(tools[4].Ran);                                                         // not found
        Assert.True(tools[5].Ran);                                                         // the judged program started, not the found one
        Assert.Equal(4, _lines.Count);
        Assert.DoesNotContain(_lines, line => line.Contains("refused", StringComparison.Ordinal) || line.Contains("store", StringComparison.Ordinal));
        Assert.Contains(_lines, line => line.StartsWith(OperatingSystem.IsWindows() ? "\"" + Exe("answers") + "\" -NoProfile" : "'" + Exe("answers") + "' -NoProfile", StringComparison.Ordinal));
    }

    /// <summary>
    /// Isolation off (2026-12-03, the user's pick: prove each tool runs now): every tool found is started as you, a refused one too, the Store's
    /// pwsh at its own path rather than the 5.1 judged; a missing one still never.
    /// </summary>
    [Fact]
    public async Task Unisolated_EveryFoundTool_IsStarted_AtItsOwnPath()
    {
        var runner = new ShellRunner(TimeProvider.System);
        var list = Tools().Where(tool => tool.Label != "node").ToList();   // no hang: nothing here waits on the timeout

        var tools = await ShellDoctor.ProbeToolsAsync(runner, Launch, list, OperatingSystem.IsWindows(), TimeSpan.FromSeconds(3), CancellationToken.None, isolated: false);

        Assert.True(tools.Single(tool => tool.Label == "npm").Ran);       // refused isolated, started as you
        Assert.Null(tools.Single(tool => tool.Label == "dotnet").Ran);    // not found
        Assert.True(tools.Single(tool => tool.Label == "powershell").Ran);
        Assert.Equal(4, _lines.Count);
        Assert.Contains(_lines, line => line.Contains("refused", StringComparison.Ordinal));
        Assert.Contains(_lines, line => line.Contains("store", StringComparison.Ordinal) && line.Contains("-NoProfile", StringComparison.Ordinal));
        Assert.DoesNotContain(_lines, line => line.Contains("answers", StringComparison.Ordinal) && line.Contains("-NoProfile", StringComparison.Ordinal));
    }

    /// <summary>A launch of the doctor's own write line, as you: cmd on Windows, sh elsewhere, in <paramref name="folder"/>.</summary>
    private static ProcessLaunch WriteLaunch(string line, string folder) => OperatingSystem.IsWindows()
        ? ShellCommandLine.For(ShellKind.Cmd, line, Path.Combine(Environment.SystemDirectory, "cmd.exe"), folder)
        : new ProcessLaunch("/bin/sh", ["-c", line], null, folder, line, "sh");

    /// <summary>
    /// The inside write factored out (2026-12-03, so it also runs as you with isolation off): the file lands, is deleted again, and comes back
    /// named; a folder that isn't there never reads as written, and never throws.
    /// </summary>
    [Fact]
    public async Task WriteInside_WritesTheProbeFile_AndDeletesIt()
    {
        var runner = new ShellRunner(TimeProvider.System);
        string name = ShellDoctor.ProbeFileName();

        var wrote = await ShellDoctor.WriteInsideAsync(runner, line => WriteLaunch(line, _dir), _dir, name, OperatingSystem.IsWindows(), CancellationToken.None);

        Assert.Equal(new ShellInsideWrite(name, true, null, Deleted: true), wrote);
        Assert.StartsWith(".neon-doctor-", wrote.File, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(_dir, name)));

        string missing = Path.Combine(_dir, "gone");
        var none = await ShellDoctor.WriteInsideAsync(runner, line => WriteLaunch(line, missing), missing, name, OperatingSystem.IsWindows(), CancellationToken.None);
        Assert.NotEqual(true, none.Wrote);
    }
}

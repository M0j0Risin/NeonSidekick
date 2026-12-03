using NeonSidekick.Shell;

namespace NeonSidekick.Tests;

/// <summary>
/// The descendant watch's table and its port messages (2026-12-03, the review's #5), through its internal seams: <see cref="ShellWatch.Join"/>
/// with a fake associate, <see cref="ShellWatch.OnMessage"/> and a fake <see cref="IWatchProcesses"/>. No Windows call is made: the job handle is
/// never terminated or read (every line here is harmless), so the made-up handle value never reaches the system.
/// </summary>
public sealed class ShellWatchTests : IDisposable
{
    private static readonly nint Job = unchecked((nint)0x5EED_0001);
    private readonly IWatchProcesses? _before = ShellWatch.Processes;
    private readonly Reads _reads = new();

    public ShellWatchTests() => ShellWatch.Processes = _reads;

    public void Dispose()
    {
        ShellWatch.Forget(Job);
        ShellWatch.Processes = _before;
    }

    private sealed class Reads : IWatchProcesses
    {
        public List<int> Seen { get; } = [];

        public WatchedProcess Read(int pid, nint job)
        {
            Seen.Add(pid);
            return new WatchedProcess(@"C:\tools\tool.exe", "tool.exe --version", "");
        }
    }

    private static long Joined()
    {
        var containment = new ShellContainment
        {
            Watch = new ShellWatchPolice(["diskpart"], null, null, null, null),
            Request = new CommandRequest("cmd", "build", []),
        };
        long key = 0;
        Assert.Null(ShellWatch.Join(Job, containment, "shell_test", (_, k) => { key = k; return null; }));
        return key;
    }

    /// <summary>
    /// The shell named by its pid before the assign: a grandchild's message arriving first is read and judged, and the shell's own is skipped,
    /// where the first message used to be taken for the shell's.
    /// </summary>
    [Fact]
    public void TheShellsPid_IsSkipped_WhateverArrivesFirst()
    {
        long key = Joined();
        ShellWatch.SetShell(Job, 100);

        ShellWatch.OnMessage(ShellWatch.MessageNewProcess, key, 200);
        ShellWatch.OnMessage(ShellWatch.MessageNewProcess, key, 100);
        ShellWatch.OnMessage(ShellWatch.MessageNewProcess, key, 300);

        Assert.Equal([200, 300], _reads.Seen);
        Assert.Null(ShellWatch.Of(Job).Hit);
    }

    /// <summary>With no pid named (the fallback start), the first message is still taken for the shell's.</summary>
    [Fact]
    public void NoPidNamed_TheFirstMessageIsTheShells()
    {
        long key = Joined();

        ShellWatch.OnMessage(ShellWatch.MessageNewProcess, key, 200);
        ShellWatch.OnMessage(ShellWatch.MessageNewProcess, key, 300);

        Assert.Equal([300], _reads.Seen);
    }
}

using NeonSidekick.Shell;

namespace NeonSidekick.Tests.Fakes;

/// <summary>
/// A child that never runs (2026-12-07, review #7): empty streams, never exited, and a kill that lands until <see cref="KillThrows"/> is set,
/// then throws as a child already gone does. <see cref="ProcessSession"/>'s internal constructor takes it with no side effects, so a kill
/// that fails can be made on demand, which a real child can't.
/// </summary>
internal sealed class FakeShellChild : ShellChild
{
    private readonly StreamWriter _input = new(new MemoryStream());
    private readonly StreamReader _output = new(new MemoryStream());
    private readonly StreamReader _error = new(new MemoryStream());

    /// <summary>The next kill throws <see cref="InvalidOperationException"/>.</summary>
    public bool KillThrows { get; set; }

    /// <summary>The kills asked for, thrown or not.</summary>
    public int Kills { get; private set; }

    public override int Pid => 4242;

    public override StreamWriter StandardInput => _input;

    public override StreamReader StandardOutput => _output;

    public override StreamReader StandardError => _error;

    public override bool HasExited => false;

    public override int ExitCode => throw new InvalidOperationException("still running");

    public override Task WaitForExitAsync() => Task.Delay(Timeout.Infinite);

    public override bool WaitForExit(int milliseconds) => false;

    public override void Kill()
    {
        Kills++;
        if (KillThrows)
        {
            throw new InvalidOperationException("no process is associated with this object");
        }
    }

    public override void Dispose()
    {
        _input.Dispose();
        _output.Dispose();
        _error.Dispose();
    }
}

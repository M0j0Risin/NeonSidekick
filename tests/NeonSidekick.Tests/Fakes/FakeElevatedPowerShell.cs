using NeonSidekick.Shell;

namespace NeonSidekick.Tests.Fakes;

/// <summary><see cref="IElevatedPowerShell"/> in memory (2026-12-25): the lines it was asked to run, and how each ends (at once with 0, unless set).</summary>
internal sealed class FakeElevatedPowerShell : IElevatedPowerShell
{
    public List<string> Ran { get; } = [];

    public Func<string, Task<ElevatedRun>> Answer { get; set; } = _ => Task.FromResult(new ElevatedRun(ElevatedOutcome.Ran));

    public Task<ElevatedRun> RunAsync(string command)
    {
        Ran.Add(command);
        return Answer(command);
    }
}

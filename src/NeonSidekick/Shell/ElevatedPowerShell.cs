using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using NeonSidekick.Diagnostics;

namespace NeonSidekick.Shell;

/// <summary>How an administrator's PowerShell ended (2026-12-25).</summary>
public enum ElevatedOutcome
{
    /// <summary>It ran to its end, whatever its exit code.</summary>
    Ran,

    /// <summary>The administrator prompt was declined.</summary>
    Declined,

    /// <summary>It couldn't be started.</summary>
    NotStarted,

    /// <summary>The app wouldn't ask: something still needs what the command takes away.</summary>
    Refused,
}

/// <summary>One run's end: its exit code when it <see cref="ElevatedOutcome.Ran"/>, the reason (a clause) when it wasn't started or was refused.</summary>
public sealed record ElevatedRun(ElevatedOutcome Outcome, int ExitCode = 0, string? Reason = null);

/// <summary>Runs one PowerShell line as administrator, Windows asking first (2026-12-25); <see cref="WindowsElevatedPowerShell"/>, a fake in the tests.</summary>
public interface IElevatedPowerShell
{
    /// <summary>
    /// The task ends when the PowerShell does, or the prompt is declined: an open prompt can't be taken back, so there is no token here and whoever
    /// stops waiting (<see cref="Task.WaitAsync(CancellationToken)"/>) leaves it to end on its own. Never faults for a start that failed.
    /// </summary>
    Task<ElevatedRun> RunAsync(string command);
}

/// <summary>
/// The start of an administrator's PowerShell as data (2026-12-25, the user's ask: isolation's firewall rules set and removed from the hosts page
/// instead of by a pasted line). Readable <c>-Command</c> text in an ordinary window, never encoded and never hidden: the user sees what runs.
/// </summary>
public static class ElevatedPowerShell
{
    /// <summary>
    /// In front of every line: modules come from Windows' own folder alone. The user's Documents is on the module path too, and what an unelevated
    /// program planted there would load as administrator. Pinned.
    /// </summary>
    public const string ModulePath = "$env:PSModulePath = $PSHOME + '\\Modules'; ";

    /// <summary>
    /// The start for <paramref name="command"/>, one of the app's own lines (<see cref="IsolationHosts"/>): numbers, a SID and an id, so never a double
    /// quote, which would end the argument early and is refused here. <c>runas</c> is what raises the prompt, and needs the shell's own start. Pure.
    /// </summary>
    public static ProcessStartInfo StartInfo(string command)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(command);
        if (command.Contains('"', StringComparison.Ordinal))
        {
            throw new ArgumentException("the line holds a double quote", nameof(command));
        }

        return new ProcessStartInfo(ShellContainment.WindowsPowerShellPath())
        {
            Arguments = "-NoProfile -Command \"" + ModulePath + command + "\"",
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Normal,
            WorkingDirectory = Environment.SystemDirectory,
        };
    }
}

/// <summary>
/// <see cref="IElevatedPowerShell"/> over Windows' own prompt (2026-12-25), a process-start site of its own: only a key on the hosts page gets here,
/// never the model or a setting. On a thread of its own, since the start blocks for as long as the prompt is up. The log says that it ran and how it
/// ended, never the addresses. Excluded from coverage: it needs an administrator to say yes.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsElevatedPowerShell : IElevatedPowerShell
{
    /// <summary>ERROR_CANCELLED: the prompt was declined.</summary>
    private const int Declined = 1223;

    /// <inheritdoc/>
    public Task<ElevatedRun> RunAsync(string command) =>
        Task.Factory.StartNew(() => Run(ElevatedPowerShell.StartInfo(command)), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    private static ElevatedRun Run(ProcessStartInfo start)
    {
        DiagnosticLog.Info(ShellKinds.Category, "administrator prompt: asking to run PowerShell for the isolation firewall rules");
        try
        {
            using var process = Process.Start(start);
            if (process is null)
            {
                return NotStarted("Windows started nothing");
            }

            process.WaitForExit();
            int code = process.ExitCode;
            DiagnosticLog.Info(ShellKinds.Category, "administrator prompt: PowerShell ended with exit code " + code.ToString(CultureInfo.InvariantCulture));
            return new ElevatedRun(ElevatedOutcome.Ran, code);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == Declined)
        {
            DiagnosticLog.Info(ShellKinds.Category, "administrator prompt: declined");
            return new ElevatedRun(ElevatedOutcome.Declined);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException or NotSupportedException)
        {
            return NotStarted(ex.Message);
        }
    }

    private static ElevatedRun NotStarted(string why)
    {
        DiagnosticLog.Warn(ShellKinds.Category, "administrator prompt: PowerShell couldn't be started: " + why);
        return new ElevatedRun(ElevatedOutcome.NotStarted, Reason: why.TrimEnd('.', ' '));
    }
}

using System.Globalization;
using NeonSidekick.Diagnostics;
using NeonSidekick.Files;
using NeonSidekick.Settings;
using NeonSidekick.Shell;

namespace NeonSidekick.Plans;

/// <summary>How a Ralph check ended (2026-10-18).</summary>
public enum RalphCheckKind
{
    Passed,
    Failed,
    TimedOut,

    /// <summary>Esc, the page's Stop, the kill switch.</summary>
    Cancelled,

    /// <summary>It could not start: its shell is not installed, the police refused it, the start failed.</summary>
    NotRun,

    /// <summary>
    /// The app would not run it when it was due (2026-10-19, the fourth review): the police, the policy turned off, a shell gone, or headless's allow
    /// list. It came back as <see cref="Cancelled"/> before, so the loop stopped as if the user had stopped it, and the stop tone stayed silent.
    /// </summary>
    Refused,

    /// <summary>
    /// A script the line runs isn't there yet, so the line wasn't run (2026-10-24, the user's report: a plan whose step writes the script its check
    /// runs). A failed check in the loop, skipped at the baseline (<see cref="RalphVerifier.NotThereYet"/>).
    /// </summary>
    NotThereYet,
}

/// <summary>
/// A check's result: how it ended, its exit code, the last lines of its output (at most <see cref="RalphLog.TailLines"/>), how long it ran, and for
/// <see cref="RalphCheckKind.NotThereYet"/> the missing script's name.
/// </summary>
public sealed record RalphCheckResult(RalphCheckKind Kind, int? ExitCode, string Tail, TimeSpan Elapsed, string? Script = null)
{
    public bool Passed => Kind == RalphCheckKind.Passed;

    /// <summary>What the log says of it (<see cref="RalphText.CheckWord"/>).</summary>
    public string Word => RalphText.CheckWord(Kind, ExitCode);
}

/// <summary>Runs a Ralph loop's check command (2026-10-18): the screen's and headless's seam, <see cref="RalphVerifier"/> for real, a fake in the tests.</summary>
public interface IRalphVerifier
{
    /// <summary>
    /// <paramref name="command"/> run in <paramref name="shell"/> in <paramref name="workdir"/>, killed past <paramref name="timeout"/> or on
    /// <paramref name="cancellationToken"/>; never throws for the command's own failure. <paramref name="containment"/> (2026-11-30, the shell
    /// sandboxing plan) is what the check runs under, built by the caller from the settings (<see cref="RalphVerifier.ContainmentFor"/>); null runs
    /// it in today's job alone.
    /// </summary>
    Task<RalphCheckResult> RunAsync(string command, ShellKind shell, string workdir, TimeSpan timeout, ShellContainment? containment, CancellationToken cancellationToken);
}

/// <summary>
/// The Ralph loop's check runner (2026-10-18, the user's pick: an app-run verify command is the most foolproof check there is): <c>/cmd</c>'s launch
/// (<see cref="ShellCommandLine.For"/> on the shell snapshotted at approval, started by <see cref="ShellRunner.Start"/> — <b>no new process-start
/// site</b>), an id <c>verify_…</c>, the timeout and Esc killing it with <c>run_command</c>'s grace for the pumps to drain, the result its exit code
/// and its last <see cref="RalphLog.TailLines"/> lines. The approval of the plan is the command's consent, under <c>Shell policy</c> ask and
/// yolo alike (no approval pane); <see cref="Refusal"/> holds the police and the policy (<c>off</c> runs nothing: the steps go unchecked).
/// </summary>
public sealed class RalphVerifier : IRalphVerifier
{
    /// <summary>The id prefix of a check run.</summary>
    public const string IdPrefix = "verify_";

    private readonly ShellRunner _runner;
    private readonly Func<ShellKind, string?> _locate;
    private readonly Random _random;

    public RalphVerifier(ShellRunner runner, Func<ShellKind, string?> locate, Random? random = null)
    {
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        _locate = locate ?? throw new ArgumentNullException(nameof(locate));
        _random = random ?? Random.Shared;
    }

    /// <summary>
    /// Why <paramref name="command"/> may not run as a check: <c>Shell policy</c> off (null result in <paramref name="off"/>: no check, the
    /// steps unchecked), the police's refusal, a shell that is not installed, or a PowerShell command too long to pass; null when it may.
    /// <paramref name="missingScriptsPass"/> is the start's pre-check alone (<see cref="ShellPoliceChecks.ScriptChecks"/>): nothing runs there.
    /// </summary>
    public static string? Refusal(string command, ShellKind shell, string workdir, WorkingDirectory files, AppSettingsData effective, Func<ShellKind, string?> locate, out bool off, bool missingScriptsPass = false)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(effective);
        ArgumentNullException.ThrowIfNull(locate);
        off = CommandPolicy.Resolve(effective) == CommandPolicyMode.Off;
        if (off)
        {
            return null;
        }

        if (locate(shell) is null)
        {
            return ShellText.ShellNotInstalled(shell);
        }

        // As run_command and /cmd refuse it (2026-10-20, a review: a model-written check past the encoded command line's room failed to start, read as
        // a failed check, and the baseline asked "start anyway?" instead of saying why).
        if (shell == ShellKind.PowerShell && command.Length > ShellCommandLine.MaxCommandChars)
        {
            return ShellText.CommandTooLong(ShellCommandLine.MaxCommandChars);
        }

        var request = new CommandRequest(ShellKinds.Name(shell), command, CommandPrefix.All(command, shell));
        return ShellPoliceChecks.Judge(request, command, workdir, files, effective, missingScriptsPass) is { } policed ? policed.Shown ?? ShellText.Note(policed.ModelText) : null;
    }

    /// <summary>The first script <paramref name="command"/> runs that isn't in the working directory yet (<see cref="SqlitePolice.MissingScripts"/>), whatever the police; null when none.</summary>
    /// <remarks><paramref name="shell"/> (2026-12-14, review #8): the shell the check runs in reads its substitutions, quotes and escapes kept.</remarks>
    public static string? MissingScript(string command, ShellKind shell, WorkingDirectory files)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(files);
        return SqlitePolice.MissingScripts(command, files.Root, files.Root, shell) is [var name, ..] ? name : null;
    }

    /// <summary>
    /// A check that isn't run because a script it runs isn't there yet (2026-10-24): under the police, which would refuse the line (review L4), a
    /// <see cref="RalphCheckKind.NotThereYet"/> result, logged, so the loop counts it as failed rather than stopping. Null with the police off (the line
    /// runs and fails as it does), with the policy off (the caller's refusal says so), or when every script is there. Asked before the full refusal,
    /// so a script written between the two is read by the police before it runs.
    /// </summary>
    public static RalphCheckResult? NotThereYet(string command, ShellKind shell, WorkingDirectory files, AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(effective);
        if (!effective.ShellPolice || CommandPolicy.Resolve(effective) == CommandPolicyMode.Off || MissingScript(command, shell, files) is not { } name)
        {
            return null;
        }

        DiagnosticLog.Info(ShellKinds.Category, $"ralph check: script not there yet ('{name}') — {ShellKinds.Name(shell)} {command}");
        return new RalphCheckResult(RalphCheckKind.NotThereYet, null, RalphText.ScriptNotThereTail(name), TimeSpan.Zero, name);
    }

    /// <summary>The log line a check's start writes (the approval it rides on).</summary>
    public static string ApprovedLogLine(string command, ShellKind shell) =>
        ShellText.ApprovedLogLine(new CommandRequest(ShellKinds.Name(shell), command, CommandPrefix.All(command, shell)), "approved with the plan");

    /// <summary>Shell › Isolation's Windows side (2026-11-30): prepares the container before an isolated check; null where there is none.</summary>
    public ShellContainer? Container { get; init; }

    /// <summary>The status while a first grant or a wait has real work (headless's grants notice); null for none. The screen's busy label covers the wait.</summary>
    public Func<string, IDisposable>? Preparing { get; init; }

    /// <summary>The containment a check of <paramref name="command"/> runs under, as <c>run_command</c>'s would (2026-11-30): the callers' one build.</summary>
    public static ShellContainment ContainmentFor(string command, ShellKind shell, WorkingDirectory files, AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ShellContainment.From(effective, new CommandRequest(ShellKinds.Name(shell), command, CommandPrefix.All(command, shell)), files);
    }

    public async Task<RalphCheckResult> RunAsync(string command, ShellKind shell, string workdir, TimeSpan timeout, ShellContainment? containment, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(workdir);
        if (_locate(shell) is not { } executable)
        {
            return new RalphCheckResult(RalphCheckKind.NotRun, null, ShellText.ShellNotInstalled(shell), TimeSpan.Zero);
        }

        // An isolated check's container prepared first, under the loop's stop; a refusal is NotRun, which stops the loop as a refusal does.
        if (containment is not null && await ShellContainer.PrepareOrRefuseAsync(Container, containment, Preparing, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            // A stop while it set up is the loop's stop (2026-12-03, the review's #54), not a refusal that ends it as one.
            return new RalphCheckResult(cancellationToken.IsCancellationRequested ? RalphCheckKind.Cancelled : RalphCheckKind.NotRun, null, refused, TimeSpan.Zero);
        }

        DiagnosticLog.Info(ShellKinds.Category, ApprovedLogLine(command, shell));
        ProcessSession session;
        try
        {
            session = _runner.Start(ShellCommandLine.For(shell, command, executable, workdir) with { Containment = containment }, ShellRunner.NewId(_random, IdPrefix), owner: ForegroundOwner.Verify);
        }
        catch (ShellStartException ex)
        {
            return new RalphCheckResult(RalphCheckKind.NotRun, null, ex.Message, TimeSpan.Zero);
        }

        await using (session.ConfigureAwait(false))
        {
            session.CloseInput();
            bool exited = false;
            bool cancelled = false;
            using var timer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timer.CancelAfter(timeout);
            try
            {
                await session.Exited.WaitAsync(timer.Token).ConfigureAwait(false);
                exited = true;
            }
            catch (OperationCanceledException)
            {
                cancelled = cancellationToken.IsCancellationRequested;
            }

            if (!exited)
            {
                session.TryClaimEnd();   // never moved: a check returns its result (ProcessRegistry.Background refuses it)
                session.Kill();
                await session.WaitAsync(Llm.Tools.RunCommandTool.KillGrace, CancellationToken.None).ConfigureAwait(false);
            }

            var lines = session.Output.Snapshot(out _);
            string tail = string.Join('\n', lines.Skip(Math.Max(0, lines.Count - RalphLog.TailLines)).Select(l => l.Text));
            // A check the watch stopped is the police's kind (2026-11-30), which stops the loop, its text the hit's 👮 line; a limit leaves the kind
            // to the exit code and names the limit in the tail.
            // The user's stop from /process (2026-12-05) is Esc's kind: the loop stops as the user's, never judged failed and run again.
            var kind = cancelled || session.StoppedByUser ? RalphCheckKind.Cancelled
                : session.WatchHit is not null ? RalphCheckKind.Refused
                : !exited ? RalphCheckKind.TimedOut
                : session.ExitCode == 0 ? RalphCheckKind.Passed
                : RalphCheckKind.Failed;
            if (session.WatchHit is { } hit)
            {
                tail = hit.Shown;
            }
            else if (session.LimitHit is { } limit)
            {
                tail = tail.Length == 0 ? ShellText.LimitNote(limit) : tail + "\n" + ShellText.LimitNote(limit);
            }

            string outcome = session.WatchHit is not null ? ShellText.StoppedByPoliceWords
                : kind == RalphCheckKind.Failed ? "exit " + (session.ExitCode ?? -1).ToString(CultureInfo.InvariantCulture) : kind.ToString().ToLowerInvariant();
            DiagnosticLog.Info(ShellKinds.Category, ShellText.Tagged($"ralph check: {outcome} in {ShellText.Elapsed(session.Elapsed)} — {ShellKinds.Name(shell)} {command}", session.Isolated));
            return new RalphCheckResult(kind, exited ? session.ExitCode : null, ShellText.Tagged(tail, session.Isolated && tail.Length > 0), session.Elapsed);
        }
    }
}

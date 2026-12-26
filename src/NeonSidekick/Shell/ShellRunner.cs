using System.Diagnostics;
using System.Globalization;
using System.Text;
using NeonSidekick.Diagnostics;

namespace NeonSidekick.Shell;

/// <summary>
/// Who waits on a foreground run (2026-12-05, the user's ask: <c>/process</c> lists them): the model's <c>run_command</c> or <c>execute_code</c>,
/// the user's <c>/cmd</c>, or the Ralph loop's check.
/// </summary>
public enum ForegroundOwner
{
    RunCommand,
    ExecuteCode,
    Cmd,
    Verify,
}

/// <summary>A child that could not be started: the sentence names the executable and Windows' reason.</summary>
public sealed class ShellStartException(string message) : Exception(message);

/// <summary>
/// The one place the shell tools start a process (2026-09-21) — the fourth counted process-start
/// site after <c>PersonaFile</c>, <c>HeadlessBrowser</c> and the MCP SDK's stdio transport; the code
/// tool builds a <see cref="ProcessLaunch"/> and comes through here too. The
/// <c>HeadlessBrowser.RunAsync</c> shape: no shell-execute, no window (the child gets a hidden
/// console of its own, so the TUI's Ctrl+C — a key here — never reaches it and its own never
/// reaches us), the three streams redirected as UTF-8, the environment from
/// <see cref="ChildEnvironment"/>. Both output pumps start before anything waits (reading one
/// stream to its end before the other deadlocks a child that fills the other pipe), each line
/// landing in the session's <see cref="OutputBuffer"/> tagged by stream; the session completes
/// once the process is gone and both pumps have drained.
///
/// <para>On a Mac the same site starts the child with libc's <c>posix_spawnp</c> rather than <c>Process.Start</c> (2026-10-12, the
/// user's call: <see cref="GroupChild"/>), as the leader of a session of its own, so a kill ends its whole process group — a grandchild
/// launchd adopted too, which the tree walk misses. Elsewhere <see cref="ProcessChild"/>, as before.</para>
/// </summary>
public sealed class ShellRunner
{
    private readonly TimeProvider _time;
    private readonly object _foregroundLock = new();
    private readonly List<ProcessSession> _foreground = new();
    private int _adminDropped;

    public ShellRunner(TimeProvider time)
    {
        _time = time ?? throw new ArgumentNullException(nameof(time));
    }

    /// <summary>
    /// Whether the app's token is elevated (2026-11-30, the shell sandboxing plan's §3): read once from the process's token; tests set their
    /// own. Elevated, every Windows start drops to a normal-user token at Medium, and the <c>Process.Start</c> fallback is refused.
    /// </summary>
    internal Func<bool> Elevated { get; init; } = () => OperatingSystem.IsWindows() && EmbeddedLlm.ShellToken.IsElevated;

    /// <summary>
    /// Raised once per runner, the first time an elevated app starts a shell under a dropped token, with <see cref="ShellText.AdminDroppedNote"/>:
    /// the screen and headless queue it (handlers run on the starting thread and must not block). The runner stays settings- and screen-blind.
    /// </summary>
    public event Action<string>? AdminDropped;

    /// <summary>A fresh id: <paramref name="prefix"/> and six lower hex digits (<c>proc_3f2a1b</c>, <c>run_9c04e1</c>).</summary>
    public static string NewId(Random random, string prefix)
    {
        ArgumentNullException.ThrowIfNull(random);
        // Never one still remembered (2026-10-22, review F5: two parallel runs could share an id and one spill log). Only the most recent
        // MaxRememberedIds are kept (the shell-review fixes, same day): the set was never pruned and grew for the life of the process; the
        // cap is far above the ids ever live at once, so a live id is never forgotten and reissued.
        lock (s_issued)
        {
            while (true)
            {
                string id = prefix + random.Next(0, 0x1000000).ToString("x6", CultureInfo.InvariantCulture);
                if (s_issued.Add(id))
                {
                    s_recent.Enqueue(id);
                    while (s_recent.Count > MaxRememberedIds)
                    {
                        s_issued.Remove(s_recent.Dequeue());
                    }

                    return id;
                }
            }
        }
    }

    /// <summary>How many recent ids <see cref="NewId"/> keeps to stop two live runs sharing one; well above any count ever live at once.</summary>
    private const int MaxRememberedIds = 4096;

    private static readonly HashSet<string> s_issued = new(StringComparer.Ordinal);
    private static readonly Queue<string> s_recent = new();

    /// <summary>
    /// Starts <paramref name="launch"/> as <paramref name="id"/>; the session is the caller's to wait on, kill and dispose. On Windows
    /// the child runs in a job of its own (2026-10-12, the shell review), so a kill ends everything it started; with <paramref name="tiedToApp"/>
    /// (a background command, the user's call) the job is kill-on-close, so the app's end, a crash too, and the session's dispose end
    /// what is left of it. Without it (a foreground command: <c>run_command</c>, <c>execute_code</c>, <c>/cmd</c>, the Ralph check) the job
    /// is kill-on-close too since 2026-10-22 (review F1/F2, the fix plan's D9: F1 wins, at exit only): the dispose keeps it
    /// (<see cref="EmbeddedLlm.ChildJob.KeepUntilExit"/>), so a program the command opened outlives the command, as before, and ends with
    /// the app or its crash; before, it outlived the app too, untracked by <c>/process</c>. It is started suspended inside the job (2026-10-19, the third shell review, <see cref="EmbeddedLlm.ChildJob.StartPiped"/>),
    /// so nothing it starts is born outside; only where that cannot be done (.NET's process-start lock not found, an executable that is
    /// not a full path) is it put in one right after <c>Process.Start</c>, as before (<see cref="EmbeddedLlm.ChildJob.CreateOwn"/>). On a Mac the child
    /// leads a session of its own instead (<see cref="GroupChild"/>): a kill ends its group, and with <paramref name="tiedToApp"/> the
    /// session's dispose ends what is left of it; a crash does not. A foreground command's group stays tracked after its leader is reaped
    /// while anything in it runs (2026-10-22, review F2), so the app's exit kill reaches it.
    /// </summary>
    /// <remarks>
    /// <paramref name="owner"/> (2026-12-05, the user's ask): a foreground run, listed in <see cref="Foreground"/> from its start until its exit
    /// (a dispose completes it too) or until <see cref="ProcessRegistry.Background"/> adopts it, so <c>/process</c> shows it and can stop it.
    /// </remarks>
    /// <exception cref="ShellStartException">The program could not be started (missing, refused, not a program).</exception>
    public ProcessSession Start(ProcessLaunch launch, string id, bool tiedToApp = false, ForegroundOwner? owner = null)
    {
        ArgumentNullException.ThrowIfNull(launch);
        ArgumentNullException.ThrowIfNull(id);
        launch = CheckContainment(launch);
        ShellChild child = OperatingSystem.IsMacOS() ? GroupChild.Start(launch, tiedToApp) : StartProcess(launch, id, tiedToApp);
        var session = new ProcessSession(id, launch, child, _time) { Owner = owner };
        DiagnosticLog.Debug(ShellKinds.Category, $"{id}: started pid {child.Pid.ToString(CultureInfo.InvariantCulture)} ({launch.Kind}) {launch.Label}");
        if (owner is not null)
        {
            lock (_foregroundLock)
            {
                _foreground.Add(session);
            }

            _ = session.Exited.ContinueWith(_ => Leave(session), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }

        _ = PumpAndCompleteAsync(session, child);
        return session;
    }

    /// <summary>The foreground runs still running (2026-12-05), oldest first: <c>/process</c>'s Foreground rows.</summary>
    public IReadOnlyList<ProcessSession> Foreground()
    {
        lock (_foregroundLock)
        {
            return _foreground.ToList();
        }
    }

    /// <summary>Whether <paramref name="session"/> is one of <see cref="Foreground"/>'s.</summary>
    internal bool InForeground(ProcessSession session)
    {
        lock (_foregroundLock)
        {
            return _foreground.Contains(session);
        }
    }

    /// <summary><paramref name="session"/> off the foreground list: its exit, or the registry's adoption. False when it wasn't there.</summary>
    internal bool Leave(ProcessSession session)
    {
        lock (_foregroundLock)
        {
            return _foreground.Remove(session);
        }
    }

    /// <summary>
    /// The refusals a launch's containment makes before anything starts (2026-11-30, the shell sandboxing plan): isolation wanted but not to be
    /// had here; an AppContainer whose folder was judged refused, or that no start site prepared (a site that forgot <c>PrepareAsync</c> fails
    /// closed); a program the container can't run (outside the system folders and every read folder, or a Store alias). Each a
    /// <see cref="ShellStartException"/> with the sentence, so every start site's catch reports it unchanged. Returns the launch to start: the
    /// same one, or (2026-12-01) one moved off the Store's pwsh onto Windows PowerShell 5.1 (<see cref="ShellContainment.StoreFallback"/>).
    /// </summary>
    internal static ProcessLaunch CheckContainment(ProcessLaunch launch) => CheckContainment(launch, File.Exists);

    /// <summary><see cref="CheckContainment(ProcessLaunch)"/> over a file-exists seam (the tests').</summary>
    internal static ProcessLaunch CheckContainment(ProcessLaunch launch, Func<string, bool> exists)
    {
        if (launch.Containment is not { } containment)
        {
            return launch;
        }

        if (containment.Unavailable is { } why)
        {
            DiagnosticLog.Warn(ShellKinds.Category, "Shell isolation unavailable: " + why);
            throw new ShellStartException(ShellText.IsolationUnavailable);
        }

        if (containment.Isolation is not { } want)
        {
            return launch;
        }

        // A folder judged too broad, on the network or holding credentials is refused on both systems.
        if (want.Refusal is { } refusal)
        {
            throw new ShellStartException(refusal);
        }

        if (containment.Backend != ShellBackend.AppContainer)
        {
            return launch;
        }

        if (containment.Prepared is null)
        {
            DiagnosticLog.Warn(ShellKinds.Category, "Shell isolation: the container wasn't prepared before the start");
            throw new ShellStartException(ShellText.IsolationUnavailable);
        }

        if (ShellContainment.StoreFallback(launch.Executable, ShellContainment.WindowsPowerShellPath(), exists) is { } fallback)
        {
            if (Interlocked.Exchange(ref s_storeFallbackLogged, 1) == 0)
            {
                DiagnosticLog.Info(ShellKinds.Category, "Shell isolation: " + launch.Executable + " is the Store's pwsh, which can't run isolated; isolated commands use " + fallback + " instead.");
            }

            launch = launch with { Executable = fallback };
        }

        if (ShellContainment.ProgramRefusal(launch.Executable, want, ShellContainment.SystemFolders(), access: ShellHost.Here.Access, programFiles: ShellContainment.ProgramFilesFolders()) is { } program)
        {
            throw new ShellStartException(program);
        }

        // A line that hands a URL or file to the Windows shell (2026-12-02): refused before it can raise a modal box and wait.
        if (ShellKinds.TryParse(launch.Kind, out var shell) && ShellContainment.ShellOpenRefusal(launch.Label, shell) is { } open)
        {
            throw new ShellStartException(open);
        }

        return launch;
    }

    private static int s_storeFallbackLogged;

    private ProcessChild StartProcess(ProcessLaunch launch, string id, bool tiedToApp)
    {
        var containment = launch.Containment;
        bool isolated = containment?.Backend == ShellBackend.AppContainer;
        bool elevated = OperatingSystem.IsWindows() && Elevated();
        if (OperatingSystem.IsWindows() && Path.IsPathFullyQualified(launch.Executable))
        {
            nint token = 0;
            ContainerStart? container = null;
            try
            {
                if (elevated)
                {
                    (token, string tokenError) = EmbeddedLlm.ShellToken.NormalUser();
                    if (token == 0)
                    {
                        DiagnosticLog.Warn(ShellKinds.Category, "Couldn't drop the admin rights: " + tokenError);
                        throw new ShellStartException(ShellText.CouldNotDropAdmin(tokenError));
                    }
                }

                var started = launch;
                if (isolated && containment!.Prepared is { } prepared)
                {
                    // TEMP and TMP the container's own (§4), on a copy of the launch's variables, never in their place (execute_code's PYTHONPATH rides there).
                    var variables = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var (name, value) in launch.Environment ?? new Dictionary<string, string>())
                    {
                        variables[name] = value;
                    }

                    variables["TEMP"] = prepared.TempFolder;
                    variables["TMP"] = prepared.TempFolder;
                    // A small git config in the container's folder, the short list of keys the app reads: it can't read your user folder (2026-12-01, the user's call).
                    var want = containment.Isolation;
                    foreach (var (name, value) in IsolatedGitConfig.Mirror(prepared.ContainerFolder, want?.UserFolder ?? "", want?.GitName ?? "", want?.GitEmail ?? "",
                        Git.GitGlobalConfig.Read(IsolatedGitConfig.ReadKeys, want?.UserFolder ?? "", want?.Home, want?.XdgConfigHome), want?.Home, want?.XdgConfigHome))
                    {
                        variables[name] = value;
                    }

                    // Package caches and tool folders in the container's folder (2026-12-01, the user's call): never over a variable the launch sets itself.
                    foreach (var (name, value) in IsolatedToolFolders.For(prepared.ContainerFolder, containment.Isolation?.WorkingFolder ?? "", containment.Isolation?.ToolVariables ?? new Dictionary<string, string>()))
                    {
                        variables.TryAdd(name, value);
                    }

                    // Node's flags (later on 2026-12-03, the user's hand run): no container may read C:\, where Node's loader starts a script's real path.
                    variables[IsolatedNodeOptions.Variable] = IsolatedNodeOptions.For(variables.TryGetValue(IsolatedNodeOptions.Variable, out string? launchOwn) ? launchOwn
                        : containment.Isolation?.ToolVariables?.GetValueOrDefault(IsolatedNodeOptions.Variable));
                    // Python's startup file first on PYTHONPATH (2026-12-09, the user's call): tempfile's folders inherit the container Temp's entries.
                    if (IsolatedPythonStartup.Write(prepared.ContainerFolder, containment.Isolation?.WorkingFolder ?? "") is { } pythonFolder)
                    {
                        variables[ChildEnvironment.PythonPathVariable] = IsolatedPythonStartup.PathFor(pythonFolder, variables.GetValueOrDefault(ChildEnvironment.PythonPathVariable));
                    }

                    started = launch with { Environment = variables };
                    (container, string containerError) = ContainerStart.For(prepared.Sid, prepared.Network);
                    if (container is null)
                    {
                        DiagnosticLog.Warn(ShellKinds.Category, "Shell isolation: " + containerError);
                        throw new ShellStartException(ShellText.IsolationUnavailable);
                    }
                }

                var environment = new ProcessStartInfo();
                // An isolated launch goes without every secret-named variable (2026-12-03, the review's #105).
                ChildEnvironment.Apply(environment, started, isolated);
                var options = containment is null && token == 0
                    ? null
                    : new EmbeddedLlm.PipedOptions(
                        containment?.Limits,
                        RequireJob: isolated,
                        JoinJob: containment is null ? null : job => ShellWatch.JoinHere(job, containment, id),
                        Token: token,
                        SecurityCapabilities: container?.Capabilities ?? 0,
                        ShellStarted: containment is null ? null : ShellWatch.SetShell);
                EmbeddedLlm.PipedChild? piped;
                string error;
                bool uncontained;
                using (HoldStart(isolated ? containment!.Prepared : null))
                {
                    piped = EmbeddedLlm.ChildJob.StartPiped(launch.Executable, WindowsCommandLine(started), launch.WorkingDirectory, environment.Environment, killOnClose: true, options, out error, out uncontained);
                }

                if (piped is not null)
                {
                    if (token != 0 && Interlocked.Exchange(ref _adminDropped, 1) == 0)
                    {
                        DiagnosticLog.Info(ShellKinds.Category, ShellText.AdminDroppedNote);
                        AdminDropped?.Invoke(ShellText.AdminDroppedNote);
                    }

                    return new ProcessChild(piped, keepUntilExit: !tiedToApp);
                }

                if (uncontained)
                {
                    DiagnosticLog.Warn(ShellKinds.Category, "Shell isolation: " + error);
                    throw new ShellStartException(ShellText.IsolationUnavailable);
                }

                if (error.Length > 0)
                {
                    throw new ShellStartException(ShellText.CouldNotStart(Path.GetFileName(launch.Executable), error));
                }
            }
            finally
            {
                container?.Dispose();
                if (token != 0)
                {
                    EmbeddedLlm.ShellToken.Close(token);
                }
            }
        }

        // The Process.Start fallback can't drop the token or start in a container: refused while either is wanted, never run uncontained.
        if (isolated)
        {
            DiagnosticLog.Warn(ShellKinds.Category, "Shell isolation: the program can't be started in its container (" + launch.Executable + ")");
            throw new ShellStartException(ShellText.IsolationUnavailable);
        }

        if (elevated)
        {
            throw new ShellStartException(ShellText.CouldNotDropAdmin(ShellText.DroppedTokenStartFailed));
        }


        var start = new ProcessStartInfo(launch.Executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false),
            WorkingDirectory = launch.WorkingDirectory,
        };
        if (launch.ArgumentList is { } list)
        {
            foreach (string argument in list)
            {
                start.ArgumentList.Add(argument);
            }
        }
        else
        {
            start.Arguments = launch.Arguments ?? "";
        }

        ChildEnvironment.Apply(start, launch);

        Process? process;
        try
        {
            process = Process.Start(start);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            throw new ShellStartException(ShellText.CouldNotStart(Path.GetFileName(launch.Executable), ex.Message));
        }

        if (process is null)
        {
            throw new ShellStartException(ShellText.CouldNotStart(Path.GetFileName(launch.Executable), "no process"));
        }

        return new ProcessChild(process, keepUntilExit: !tiedToApp, containment, id);
    }

    /// <summary>
    /// A container's start announced (<see cref="ShellWatch.Starting"/>; 2026-12-26, the review's #1) and then its last check asked
    /// (<see cref="ShellPrepared.StartRefusal"/>, thrown as the refusal), in that order, so a removal of the firewall rules either sees this start or is
    /// seen by it. Disposed once the process is in its job, where <see cref="ShellWatch.JobsOf"/> finds it. Null with no container.
    /// </summary>
    internal static IDisposable? HoldStart(ShellPrepared? prepared)
    {
        if (prepared is null)
        {
            return null;
        }

        var hold = ShellWatch.Starting(prepared.ContainerId);
        try
        {
            return prepared.StartRefusal?.Invoke() is { } refusal ? throw new ShellStartException(refusal) : hold;
        }
        catch
        {
            hold.Dispose();
            throw;
        }
    }

    /// <summary>The command line <c>Process.Start</c> would give <paramref name="launch"/>: the executable quoted, then its argument list or its raw arguments.</summary>
    internal static string WindowsCommandLine(ProcessLaunch launch)
    {
        if (launch.ArgumentList is { } list)
        {
            return EmbeddedLlm.ChildJob.CommandLine(launch.Executable, list);
        }

        string arguments = launch.Arguments ?? "";
        string executable = launch.Executable.StartsWith('"') ? launch.Executable : "\"" + launch.Executable + "\"";
        return arguments.Length == 0 ? executable : executable + " " + arguments;
    }

    private static async Task PumpAndCompleteAsync(ProcessSession session, ShellChild child)
    {
        var stdout = PumpAsync(child.StandardOutput, session.Output, isError: false);
        var stderr = PumpAsync(child.StandardError, session.Output, isError: true);
        int code;
        try
        {
            await child.WaitForExitAsync().ConfigureAwait(false);
            await Task.WhenAll(stdout, stderr).ConfigureAwait(false);
            code = child.ExitCode;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException or System.ComponentModel.Win32Exception)
        {
            // Disposed under us (the app's exit): the code is whatever a killed child gives.
            code = -1;
        }

        DiagnosticLog.Debug(ShellKinds.Category, $"{session.Id}: exit {code.ToString(CultureInfo.InvariantCulture)} after {session.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s, {session.Output.TotalLines.ToString(CultureInfo.InvariantCulture)} lines");
        session.Complete(code);
    }

    /// <summary>How many chars one read of a stream takes.</summary>
    internal const int PumpChunk = 4096;

    /// <summary>
    /// One stream into the buffer, a chunk at a time (2026-10-12, the shell review; <c>ReadLineAsync</c> until then). A line ends at
    /// <c>\n</c> or <c>\r\n</c>. A lone <c>\r</c> starts the line over, as a terminal draws it, so a progress bar (pip, npm, curl)
    /// is the one line it ends as rather than a line per redraw pushing the real output out of the ring. A line is held to
    /// <see cref="OutputBuffer.MaxLineChars"/> as it arrives and the rest of it dropped, so a single line of hundreds of MB (a
    /// minified file, a binary typed) never sits whole in memory as it did. What a read leaves without its newline is the stream's
    /// unfinished line (<see cref="OutputBuffer.SetUnfinished"/>): a prompt waiting for input is seen; the end of the stream appends it.
    /// </summary>
    internal static async Task PumpAsync(TextReader reader, OutputBuffer output, bool isError)
    {
        var chunk = new char[PumpChunk];
        var line = new StringBuilder();
        bool carriage = false;
        try
        {
            int read;
            while ((read = await reader.ReadAsync(chunk.AsMemory(), CancellationToken.None).ConfigureAwait(false)) > 0)
            {
                // Whether this read changed the unfinished line: a line past its cap, all of it dropped, is told once, not rebuilt and
                // compared after every read (the fourth shell review, 2026-10-19: a huge line with no newline made ~16 KB of strings per 4 KB).
                bool changed = false;
                for (int i = 0; i < read; i++)
                {
                    char c = chunk[i];
                    if (carriage)
                    {
                        carriage = false;
                        if (c != '\n' && c != '\r')
                        {
                            // A second \r keeps the carriage pending and leaves the line: Python on Windows writes \r\n
                            // to a text-mode stdout as \r\r\n (the csv module does by default), and clearing here on the
                            // second \r lost every such line's text (the code review, 2026-10-19). A real redraw (\r then
                            // text) still clears, as a terminal overwrites the line.
                            changed |= line.Length > 0;
                            line.Clear();
                        }
                    }

                    if (c == '\n')
                    {
                        output.Append(line.ToString(), isError);
                        changed = true;
                        line.Clear();
                    }
                    else if (c == '\r')
                    {
                        carriage = true;
                    }
                    else if (line.Length <= OutputBuffer.MaxLineChars)
                    {
                        // One past the cap, so Append cuts it with the mark; the rest of the line is dropped as it comes.
                        line.Append(c);
                        changed = true;
                    }
                }

                if (changed)
                {
                    output.SetUnfinished(line.Length > 0 ? line.ToString() : null, isError);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
        {
            // The pipe went with the process (a kill, a dispose): what arrived is kept.
        }

        output.SetUnfinished(null, isError);
        if (line.Length > 0)
        {
            output.Append(line.ToString(), isError);
        }
    }
}

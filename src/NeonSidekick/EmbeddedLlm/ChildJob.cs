using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32.SafeHandles;
using NeonSidekick.Diagnostics;

namespace NeonSidekick.EmbeddedLlm;

/// <summary>
/// Ties a child process's life to the app's (2026-09-29, the embedded model's <c>llama-server</c>: gigabytes of VRAM that
/// must not outlive a crash). The app's other children rely on <c>Kill(entireProcessTree)</c> at dispose, which a
/// crashed, killed or <c>Environment.FailFast</c>ed process never reaches; a Windows job object with
/// <c>KILL_ON_JOB_CLOSE</c> does not need the app's help — the kernel closes the job's one handle when the process
/// ends, however it ends, and kills everything in the job.
///
/// <para>One job for the whole app, created on first use and never closed by hand (closing it is what kills). Nested
/// jobs are fine since Windows 8, so a terminal that runs the app inside its own job does not stop the assignment.
/// A failure is logged and the child simply runs unjobbed — no worse than every other child. A no-op off Windows.</para>
///
/// <para>Two ways in: <see cref="Assign"/> for a process already started (<c>llama-server</c>, the Claude Code server: what they start
/// comes later, born in the job), and <see cref="Start"/> (2026-10-11, code review of the headless browser), which starts one suspended inside
/// the job so nothing it ever starts is outside it.</para>
/// </summary>
public static partial class ChildJob
{
    private const string Category = "EmbeddedLlm";
    private static readonly Lock Gate = new();
    private static nint _job;

    /// <summary>Puts <paramref name="process"/> in the app's kill-on-close job. False (logged) when that could not be done.</summary>
    public static bool Assign(Process process)
    {
        ArgumentNullException.ThrowIfNull(process);
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        lock (Gate)
        {
            nint job = Job();
            return job != 0 && AssignTo(job, process);
        }
    }

    /// <summary>
    /// Starts <paramref name="executable"/> with <paramref name="arguments"/> inside the app's kill-on-close job from its first
    /// instruction (2026-10-11, code review of the headless browser: <c>Process.Start</c> hands back a process already running, so a
    /// child it started before the assignment — Edge's crash handler, a copy relaunched of itself — was outside the job, outliving
    /// the app holding the profile folder; a snapshot swept in after still missed what those started in turn). Created suspended,
    /// assigned, then let run: every process it ever starts is born in the job. No window; stdin and stdout on <c>NUL</c>, stderr
    /// into <paramref name="stderrPath"/> (opened, or made when missing), and those the only handles it inherits
    /// (<c>PROC_THREAD_ATTRIBUTE_HANDLE_LIST</c>, so it takes none of the app's). They are inheritable only under
    /// <see cref="ProcessStartLock"/>, so no <c>Process.Start</c> elsewhere in the app takes them either; without that lock stderr goes to
    /// <c>NUL</c> as well and the file stays as it was. Null with <paramref name="error"/> when it could not start; <paramref name="inJob"/> false (logged) when it runs
    /// outside the job. The headless browser's own process-start site, moved here from its <c>Process.Start</c>.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static Process? Start(string executable, IReadOnlyList<string> arguments, string stderrPath, out bool inJob, out string error)
    {
        lock (Gate)
        {
            return Start(Job(), executable, arguments, stderrPath, out inJob, out error);
        }
    }

    /// <summary><see cref="Start(string, IReadOnlyList{string}, string, out bool, out string)"/> into <paramref name="job"/> (0 = none; the tests' own, so closing it shows who was in it).</summary>
    [SupportedOSPlatform("windows")]
    internal static unsafe Process? Start(nint job, string executable, IReadOnlyList<string> arguments, string stderrPath, out bool inJob, out string error)
    {
        ArgumentNullException.ThrowIfNull(executable);
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(stderrPath);
        inJob = false;
        SafeFileHandle nul;
        SafeFileHandle log;
        try
        {
            nul = File.OpenHandle("NUL", FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = "no NUL device (" + ex.Message + ")";
            return null;
        }

        // Without .NET's process-start lock stderr goes to NUL as well and the file is never handed over (code review, later on 2026-10-11:
        // its write handle inheritable unguarded is the race below; a NUL handle another child takes costs nothing).
        object? processStart = ProcessStartLock();
        try
        {
            // OpenOrCreate: the caller may hold the file already, delete-on-close (the headless browser's, so it never stays behind); emptied,
            // since Create's truncation went with Create (code review, later on 2026-10-11: a file reused kept the last run's tail after the new).
            log = processStart is null
                ? File.OpenHandle("NUL", FileMode.Open, FileAccess.Write, FileShare.ReadWrite)
                : File.OpenHandle(stderrPath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            if (processStart is not null)
            {
                RandomAccess.SetLength(log, 0);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            nul.Dispose();
            error = "could not create " + stderrPath + " (" + ex.Message + ")";
            return null;
        }

        nint list = 0;
        bool listMade = false;
        bool locked = false;
        try
        {
            nint* handles = stackalloc nint[2];
            handles[0] = nul.DangerousGetHandle();
            handles[1] = log.DangerousGetHandle();

            // The handles are inheritable only while .NET's own process-start lock is held, and made private again before it is let go
            // (code review, later on 2026-10-11): Process.Start passes bInheritHandles=TRUE with no handle list, so a run_command, an MCP
            // server or llama-server starting on another thread in that window took the stderr file's write handle for its whole life.
            if (processStart is not null)
            {
                Monitor.Enter(processStart, ref locked);
            }

            if (!JobObjectNative.SetHandleInformation(handles[0], JobObjectNative.HandleFlagInherit, JobObjectNative.HandleFlagInherit)
                || !JobObjectNative.SetHandleInformation(handles[1], JobObjectNative.HandleFlagInherit, JobObjectNative.HandleFlagInherit))
            {
                error = LastError("SetHandleInformation");
                return null;
            }

            nint size = 0;
            JobObjectNative.InitializeProcThreadAttributeList(0, 1, 0, ref size);   // fails, saying how big the list is
            list = Marshal.AllocHGlobal(size);
            listMade = JobObjectNative.InitializeProcThreadAttributeList(list, 1, 0, ref size);
            if (!listMade || !JobObjectNative.UpdateProcThreadAttribute(list, 0, JobObjectNative.ProcThreadAttributeHandleList, (nint)handles, 2 * sizeof(nint), 0, 0))
            {
                error = LastError(listMade ? "UpdateProcThreadAttribute" : "InitializeProcThreadAttributeList");
                return null;
            }

            var startup = new JobObjectNative.StartupInfoEx { AttributeList = list };
            startup.StartupInfo.Size = (uint)sizeof(JobObjectNative.StartupInfoEx);
            startup.StartupInfo.Flags = JobObjectNative.StartfUseStdHandles;
            startup.StartupInfo.StdInput = handles[0];
            startup.StartupInfo.StdOutput = handles[0];
            startup.StartupInfo.StdError = handles[1];
            char[] line = (CommandLine(executable, arguments) + "\0").ToCharArray();   // CreateProcessW may write to it
            // The app's environment less its secrets (later on 2026-10-19, the third shell review: the headless browser inherited every API key).
            char[] block = EnvironmentBlock(Shell.ChildEnvironment.WithoutSecrets());
            JobObjectNative.ProcessInformation started;
            bool made;
            fixed (char* text = line)
            fixed (char* env = block)
            {
                made = JobObjectNative.CreateProcess(executable, text, 0, 0, true, JobObjectNative.CreateSuspended | JobObjectNative.CreateNoWindow | JobObjectNative.ExtendedStartupInfoPresent | JobObjectNative.CreateUnicodeEnvironment, (nint)env, null, ref startup, out started);
            }

            if (!made)
            {
                error = LastError("CreateProcess");
                return null;
            }

            Private(handles[0], handles[1]);
            if (locked)
            {
                Monitor.Exit(processStart!);
                locked = false;
            }

            return Launch(job, started, out inJob, out error);
        }
        finally
        {
            if (locked)
            {
                Private(nul.DangerousGetHandle(), log.DangerousGetHandle());
                Monitor.Exit(processStart!);
            }

            if (listMade)
            {
                JobObjectNative.DeleteProcThreadAttributeList(list);
            }

            if (list != 0)
            {
                Marshal.FreeHGlobal(list);
            }

            nul.Dispose();
            log.Dispose();
        }
    }

    /// <summary>
    /// The suspended <paramref name="started"/> put in <paramref name="job"/>, held as a <see cref="Process"/> and let run; killed and null
    /// when it cannot be held. With <paramref name="requireJob"/> (isolation, 2026-11-30, the shell sandboxing plan's §4) a failed assign
    /// terminates the still-suspended child and returns the error before the resume, never letting it run outside the job.
    /// </summary>
    [SupportedOSPlatform("windows")]
    private static Process? Launch(nint job, JobObjectNative.ProcessInformation started, out bool inJob, out string error, bool requireJob = false, Action<nint, int>? shellStarted = null)
    {
        error = "";
        inJob = false;
        try
        {
            if (job != 0)
            {
                shellStarted?.Invoke(job, unchecked((int)started.ProcessId));
                inJob = JobObjectNative.AssignProcessToJobObject(job, started.Process);
                if (!inJob)
                {
                    string why = LastError("AssignProcessToJobObject");
                    if (requireJob)
                    {
                        JobObjectNative.TerminateProcess(started.Process, 1);
                        error = why;
                        return null;
                    }

                    DiagnosticLog.Warn(Category, "The child process runs outside the job object: " + why);
                }
            }
            else if (requireJob)
            {
                JobObjectNative.TerminateProcess(started.Process, 1);
                error = "no job object";
                return null;
            }

            Process? process = null;
            try
            {
                process = Process.GetProcessById((int)started.ProcessId);
                _ = process.Handle;   // opened while it cannot have exited, so its exit code and the waits hold after it ends
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                process?.Dispose();   // found but its handle refused (code review, 2026-10-11): not left to the finalizer
                JobObjectNative.TerminateProcess(started.Process, 1);
                error = "could not hold the started process (" + ex.Message + ")";
                return null;
            }

            if (JobObjectNative.ResumeThread(started.Thread) == uint.MaxValue)
            {
                error = LastError("ResumeThread");
                JobObjectNative.TerminateProcess(started.Process, 1);
                process.Dispose();
                return null;
            }

            return process;
        }
        finally
        {
            JobObjectNative.CloseHandle(started.Thread);
            JobObjectNative.CloseHandle(started.Process);
        }
    }

    /// <summary>Takes the inherit flag off handles made inheritable for one start.</summary>
    [SupportedOSPlatform("windows")]
    private static void Private(nint first, nint second)
    {
        JobObjectNative.SetHandleInformation(first, JobObjectNative.HandleFlagInherit, 0);
        JobObjectNative.SetHandleInformation(second, JobObjectNative.HandleFlagInherit, 0);
    }

    /// <summary>
    /// <see cref="Process"/>'s private <c>s_createProcessLock</c>, which every <c>Process.Start</c> on Windows holds around its handles and
    /// <c>CreateProcess</c> (checked in .NET 10.0.11), reached through an <see cref="UnsafeAccessorAttribute"/> (no reflection; it binds
    /// under AOT). Null (logged once) where a runtime no longer has it: the start then hands the browser no file, only <c>NUL</c> (code
    /// review, later on 2026-10-11: running unlocked brought the race back unseen), and the test suite's pin of it fails first
    /// (<c>Start_IntoAHeldDeleteOnCloseFile_UnderTheProcessStartLock</c>, a plain Windows fact).
    /// </summary>
    internal static object? ProcessStartLock()
    {
        try
        {
            return CreateProcessLock(null);
        }
        catch (MissingMemberException ex)
        {
            if (!_lockMissingLogged)
            {
                _lockMissingLogged = true;
                DiagnosticLog.Warn(Category, "No process-start lock to share with Process.Start: " + ex.Message);
            }

            return null;
        }
    }

    private static bool _lockMissingLogged;

    [UnsafeAccessor(UnsafeAccessorKind.StaticField, Name = "s_createProcessLock")]
    private static extern ref object CreateProcessLock(Process? process);

    /// <summary>
    /// The command line for <paramref name="executable"/> and <paramref name="arguments"/> as <c>ProcessStartInfo.ArgumentList</c> writes
    /// it: the executable quoted, each argument as the C runtime splits it back — quoted when blank or holding a space or a quote,
    /// a quote escaped, the backslashes before a quote or the closing one doubled. Pure.
    /// </summary>
    internal static string CommandLine(string executable, IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(executable);
        ArgumentNullException.ThrowIfNull(arguments);
        var line = new StringBuilder().Append('"').Append(executable).Append('"');
        foreach (string argument in arguments)
        {
            line.Append(' ');
            if (argument.Length > 0 && !argument.Any(c => char.IsWhiteSpace(c) || c == '"'))
            {
                line.Append(argument);
                continue;
            }

            line.Append('"');
            for (int i = 0; i < argument.Length; i++)
            {
                int slashes = 0;
                while (i < argument.Length && argument[i] == '\\')
                {
                    slashes++;
                    i++;
                }

                if (i == argument.Length)
                {
                    line.Append('\\', slashes * 2);
                }
                else if (argument[i] == '"')
                {
                    line.Append('\\', (slashes * 2) + 1).Append('"');
                }
                else
                {
                    line.Append('\\', slashes).Append(argument[i]);
                }
            }

            line.Append('"');
        }

        return line.ToString();
    }

    /// <summary>
    /// What <see cref="Start(string, IReadOnlyList{string}, string, out bool, out string)"/> needs before <c>CreateProcessW</c>, short of
    /// starting anything — the smoke check's proof that it binds under AOT: .NET's process-start lock reached (<see cref="ProcessStartLock"/>),
    /// a handle made inheritable and read back so and private again, <c>STARTUPINFOEXW</c> at its Windows size, and the attribute list made,
    /// given that handle and deleted. <c>CreateProcessW</c> itself, the job and the resume are proven by the browser probes, which start
    /// one through it (code review, later on 2026-10-11: this said more than it checked). False and why when a step fails, and always off Windows.
    /// </summary>
    internal static unsafe (bool Ok, string Error) ProbeAttributeList()
    {
        if (!OperatingSystem.IsWindows())
        {
            return (false, "not Windows");
        }

        if (ProcessStartLock() is null)
        {
            return (false, "no process-start lock (Process.s_createProcessLock)");
        }

        int expected = IntPtr.Size == 8 ? 112 : 72;
        if (sizeof(JobObjectNative.StartupInfoEx) != expected)
        {
            return (false, string.Create(CultureInfo.InvariantCulture, $"STARTUPINFOEXW is {sizeof(JobObjectNative.StartupInfoEx)} bytes, expected {expected}"));
        }

        using var nul = File.OpenHandle("NUL", FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        nint handle = nul.DangerousGetHandle();
        // A call that fails says why by its Win32 error; a flag read back wrong has no error to give (code review, later on 2026-10-11:
        // it printed "The operation completed successfully").
        if (!JobObjectNative.SetHandleInformation(handle, JobObjectNative.HandleFlagInherit, JobObjectNative.HandleFlagInherit))
        {
            return (false, LastError("SetHandleInformation (inherit)"));
        }

        if (!JobObjectNative.GetHandleInformation(handle, out uint flags))
        {
            return (false, LastError("GetHandleInformation"));
        }

        if ((flags & JobObjectNative.HandleFlagInherit) == 0)
        {
            return (false, "the inherit flag read back unset after SetHandleInformation set it");
        }

        Private(handle, handle);
        if (!JobObjectNative.GetHandleInformation(handle, out flags))
        {
            return (false, LastError("GetHandleInformation"));
        }

        if ((flags & JobObjectNative.HandleFlagInherit) != 0)
        {
            return (false, "the inherit flag read back still set after SetHandleInformation took it off");
        }

        nint size = 0;
        JobObjectNative.InitializeProcThreadAttributeList(0, 1, 0, ref size);
        if (size <= 0)
        {
            return (false, LastError("InitializeProcThreadAttributeList (size)"));
        }

        nint list = Marshal.AllocHGlobal(size);
        try
        {
            if (!JobObjectNative.InitializeProcThreadAttributeList(list, 1, 0, ref size))
            {
                return (false, LastError("InitializeProcThreadAttributeList"));
            }

            bool updated = JobObjectNative.UpdateProcThreadAttribute(list, 0, JobObjectNative.ProcThreadAttributeHandleList, (nint)(&handle), sizeof(nint), 0, 0);
            string why = updated ? "" : LastError("UpdateProcThreadAttribute");
            JobObjectNative.DeleteProcThreadAttributeList(list);
            return (updated, why);
        }
        finally
        {
            Marshal.FreeHGlobal(list);
        }
    }

    /// <summary>The app's job, made on first use; 0 (logged) when it cannot be. The caller holds <see cref="Gate"/>.</summary>
    private static nint Job()
    {
        if (_job == 0)
        {
            var (job, error) = CreateKillOnClose();
            if (job == 0)
            {
                DiagnosticLog.Warn(Category, "No job object for child processes: " + error);
                return 0;
            }

            _job = job;
        }

        return _job;
    }

    /// <summary>A new job that kills its processes when its last handle closes, or 0 and why not.</summary>
    internal static (nint Job, string Error) CreateKillOnClose() => Create(killOnClose: true);

    /// <summary>
    /// A job of one child's own (2026-10-12, the shell tools: <c>ShellRunner</c> puts each command in one): ended whole by
    /// <see cref="Terminate"/> — a grandchild whose parent already exited, which <c>Kill(entireProcessTree)</c>'s walk of parent ids
    /// never finds, goes with it — and, with <paramref name="killOnClose"/> (a background command, the user's call), by the kernel when
    /// <see cref="Close"/> or the app's end, a crash too, closes its handle. Without it, closing leaves what runs in it alone, so a
    /// program a command opened (<c>start notepad</c>, <c>code .</c>) outlives the command. 0 off Windows or when it could not be made
    /// (logged); the caller then kills by the tree walk alone, as before.
    /// </summary>
    public static nint CreateOwn(Process process, bool killOnClose) => CreateOwn(process, killOnClose, limits: null, join: null);

    /// <summary>
    /// <see cref="CreateOwn(Process, bool)"/> with a shell job's caps (2026-11-30, the shell sandboxing plan's §1: the <c>Process.Start</c>
    /// fallback) and <paramref name="join"/>, the watch's port joined late (it may miss the first grandchildren). A cap or a join that fails is
    /// logged and the job kept as it is: this path never runs under isolation or elevation, which refuse it.
    /// </summary>
    internal static nint CreateOwn(Process process, bool killOnClose, Shell.ShellJobLimits? limits, Func<nint, string?>? join)
    {
        ArgumentNullException.ThrowIfNull(process);
        if (!OperatingSystem.IsWindows())
        {
            return 0;
        }

        var (job, error, missing) = CreateShell(killOnClose, limits);
        if (job == 0)
        {
            DiagnosticLog.Warn(Category, "No job object for the command: " + error);
            return 0;
        }

        if (missing.Length > 0)
        {
            DiagnosticLog.Warn(Category, "The command's job runs without " + missing);
        }

        if (!AssignTo(job, process))
        {
            JobObjectNative.CloseHandle(job);
            return 0;
        }

        if (join?.Invoke(job) is { } why)
        {
            DiagnosticLog.Warn(Category, "The command's job runs without the watch: " + why);
        }

        return job;
    }

    /// <summary>
    /// A shell command's job (2026-11-30, the shell sandboxing plan's §1): <see cref="Create(bool)"/>, then <paramref name="limits"/> as a
    /// second <c>SetInformationJobObject</c>, never folded into the first, whose failure closes the job: a cap Windows rejected must not cost
    /// today's containment. The second call sends kill-on-close again with the caps (the extended struct is set whole), then the memory
    /// notice and, with <see cref="Shell.ShellJobLimits.UiLimits"/>, the UI limits. <c>Missing</c> names what couldn't be set ("" when all
    /// was); the job is kept either way, the caller deciding (isolation refuses, otherwise a warning). A failed notice is only logged: it
    /// reports a hit, it doesn't hold one.
    /// </summary>
    internal static (nint Job, string Error, string Missing) CreateShell(bool killOnClose, Shell.ShellJobLimits? limits)
    {
        var (job, error) = Create(killOnClose);
        if (job == 0 || limits is null || !OperatingSystem.IsWindows())
        {
            return (job, error, "");
        }

        var missing = new List<string>();
        var info = new JobObjectNative.JobObjectExtendedLimitInformationStruct();
        info.BasicLimitInformation.LimitFlags = killOnClose ? limits.LimitFlags : limits.LimitFlags & ~Shell.ShellJobLimits.KillOnJobClose;
        info.BasicLimitInformation.ActiveProcessLimit = limits.ActiveProcessLimit;
        info.JobMemoryLimit = (nuint)(limits.JobMemoryBytes ?? 0);
        if (!JobObjectNative.SetInformationJobObject(job, JobObjectNative.JobObjectExtendedLimitInformation, ref info, (uint)Unsafe.SizeOf<JobObjectNative.JobObjectExtendedLimitInformationStruct>()))
        {
            missing.Add("the limits (" + LastError("SetInformationJobObject") + ")");
        }
        else if (limits.MemoryNoticeBytes is { } notice)
        {
            var near = new JobObjectNative.JobObjectNotificationLimitInformationStruct
            {
                JobMemoryLimit = notice,
                LimitFlags = Shell.ShellJobLimits.LimitJobMemory,
                RateControlTolerance = JobObjectNative.ToleranceLow,
                RateControlToleranceInterval = JobObjectNative.ToleranceLow,
            };
            if (!JobObjectNative.SetInformationJobObject(job, JobObjectNative.JobObjectNotificationLimitInformation, ref near, (uint)Unsafe.SizeOf<JobObjectNative.JobObjectNotificationLimitInformationStruct>()))
            {
                DiagnosticLog.Debug(Category, "No memory notice on the command's job: " + LastError("SetInformationJobObject"));
            }
        }

        if (limits.UiLimits)
        {
            var ui = new JobObjectNative.JobObjectBasicUiRestrictionsStruct { UiRestrictionsClass = Shell.ShellJobLimits.UiRestrictions };
            if (!JobObjectNative.SetInformationJobObject(job, JobObjectNative.JobObjectBasicUiRestrictions, ref ui, (uint)Unsafe.SizeOf<JobObjectNative.JobObjectBasicUiRestrictionsStruct>()))
            {
                missing.Add("the UI limits (" + LastError("SetInformationJobObject") + ")");
            }
        }

        return (job, "", string.Join(", ", missing));
    }

    /// <summary>
    /// Whether the app itself runs inside a job (2026-11-30, the shell sandboxing plan's §4): a UI-limited job can't nest under it, so
    /// isolation's job leaves the UI limits off there. Read once; false off Windows or when it can't be read.
    /// </summary>
    internal static bool AppInJob => s_appInJob.Value;

    private static readonly Lazy<bool> s_appInJob = new(() =>
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        if (JobObjectNative.IsProcessInJob(JobObjectNative.GetCurrentProcess(), 0, out bool inJob))
        {
            return inJob;
        }

        DiagnosticLog.Debug(Category, LastError("IsProcessInJob"));
        return false;
    });

    /// <summary>Ends every process in <paramref name="job"/> with <paramref name="exitCode"/>; false (logged) when that failed. A no-op for 0 and off Windows.</summary>
    public static bool Terminate(nint job, int exitCode)
    {
        if (job == 0 || !OperatingSystem.IsWindows())
        {
            return false;
        }

        if (JobObjectNative.TerminateJobObject(job, unchecked((uint)exitCode)))
        {
            return true;
        }

        DiagnosticLog.Debug(Category, LastError("TerminateJobObject"));
        return false;
    }

    /// <summary>
    /// Whether <paramref name="job"/> still holds a running process (2026-10-19, the second shell review: an empty job read as holding
    /// leftovers, so a child gone on its own was reported killed). False for 0, off Windows, and when the count could not be read (logged).
    /// </summary>
    public static bool HoldsProcesses(nint job)
    {
        if (job == 0 || !OperatingSystem.IsWindows())
        {
            return false;
        }

        var info = new JobObjectNative.JobObjectBasicAccountingInformationStruct();
        if (JobObjectNative.QueryInformationJobObject(job, JobObjectNative.JobObjectBasicAccountingInformation, ref info, (uint)Unsafe.SizeOf<JobObjectNative.JobObjectBasicAccountingInformationStruct>(), out _))
        {
            return info.ActiveProcesses > 0;
        }

        DiagnosticLog.Debug(Category, LastError("QueryInformationJobObject"));
        return false;
    }

    private static (nint Job, string Error) Create(bool killOnClose)
    {
        if (!OperatingSystem.IsWindows())
        {
            return (0, "not Windows");
        }

        nint job = JobObjectNative.CreateJobObject(0, null);
        if (job == 0)
        {
            return (0, LastError("CreateJobObject"));
        }

        if (!killOnClose)
        {
            return (job, "");
        }

        var info = new JobObjectNative.JobObjectExtendedLimitInformationStruct();
        info.BasicLimitInformation.LimitFlags = JobObjectNative.JobObjectLimitKillOnJobClose;
        if (!JobObjectNative.SetInformationJobObject(job, JobObjectNative.JobObjectExtendedLimitInformation, ref info, (uint)Unsafe.SizeOf<JobObjectNative.JobObjectExtendedLimitInformationStruct>()))
        {
            string error = LastError("SetInformationJobObject");
            JobObjectNative.CloseHandle(job);
            return (0, error);
        }

        return (job, "");
    }

    /// <summary>Puts <paramref name="process"/> in <paramref name="job"/>; false (logged) on failure.</summary>
    internal static bool AssignTo(nint job, Process process)
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        string why;
        try
        {
            if (JobObjectNative.AssignProcessToJobObject(job, process.Handle))
            {
                return true;
            }

            why = LastError("AssignProcessToJobObject");
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            why = ex.Message;
        }

        // Gone already, it runs nowhere: a debug line, not a warning that it runs outside (code review, 2026-10-11).
        if (HasExited(process))
        {
            DiagnosticLog.Debug(Category, "The child process exited before it could join the job object: " + why);
        }
        else
        {
            DiagnosticLog.Warn(Category, "The child process runs outside the job object: " + why);
        }

        return false;
    }

    private static bool HasExited(Process process)
    {
        try
        {
            return process.HasExited;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>The limit flags <paramref name="job"/> carries, read back — the smoke check's proof that the struct crossed intact.</summary>
    internal static (bool Ok, uint Flags, string Error) QueryFlags(nint job)
    {
        if (!OperatingSystem.IsWindows())
        {
            return (false, 0, "not Windows");
        }

        var info = new JobObjectNative.JobObjectExtendedLimitInformationStruct();
        uint size = (uint)Unsafe.SizeOf<JobObjectNative.JobObjectExtendedLimitInformationStruct>();
        if (!JobObjectNative.QueryInformationJobObject(job, JobObjectNative.JobObjectExtendedLimitInformation, ref info, size, out uint returned))
        {
            return (false, 0, LastError("QueryInformationJobObject"));
        }

        return returned == size ? (true, info.BasicLimitInformation.LimitFlags, "") : (false, 0, string.Create(CultureInfo.InvariantCulture, $"returned {returned} bytes, expected {size}"));
    }

    /// <summary>
    /// <see cref="QueryFlags"/> with the caps' values (2026-11-30, the shell sandboxing plan's §1): the flags, the active-process cap and the
    /// job memory cap read back, and the UI restrictions, so a live fact checks they equal <see cref="Shell.ShellJobLimits"/>'.
    /// </summary>
    internal static (bool Ok, uint Flags, uint ActiveProcessLimit, ulong JobMemoryLimit, uint UiRestrictions, string Error) QueryLimits(nint job)
    {
        if (!OperatingSystem.IsWindows())
        {
            return (false, 0, 0, 0, 0, "not Windows");
        }

        var info = new JobObjectNative.JobObjectExtendedLimitInformationStruct();
        uint size = (uint)Unsafe.SizeOf<JobObjectNative.JobObjectExtendedLimitInformationStruct>();
        if (!JobObjectNative.QueryInformationJobObject(job, JobObjectNative.JobObjectExtendedLimitInformation, ref info, size, out _))
        {
            return (false, 0, 0, 0, 0, LastError("QueryInformationJobObject"));
        }

        var ui = new JobObjectNative.JobObjectBasicUiRestrictionsStruct();
        if (!JobObjectNative.QueryInformationJobObject(job, JobObjectNative.JobObjectBasicUiRestrictions, ref ui, (uint)Unsafe.SizeOf<JobObjectNative.JobObjectBasicUiRestrictionsStruct>(), out _))
        {
            return (false, 0, 0, 0, 0, LastError("QueryInformationJobObject (UI)"));
        }

        return (true, info.BasicLimitInformation.LimitFlags, info.BasicLimitInformation.ActiveProcessLimit, info.JobMemoryLimit, ui.UiRestrictionsClass, "");
    }

    /// <summary>
    /// Closes a job handle made by <see cref="CreateKillOnClose"/> — which kills what is in it — or by <see cref="CreateOwn"/>, whose kill-on-close
    /// ones the same. A no-op for 0 and off Windows. The watch's entry goes first (2026-11-30, the shell sandboxing plan's §2), so a handle value
    /// Windows reuses never meets a stale entry.
    /// </summary>
    internal static void Close(nint job)
    {
        if (OperatingSystem.IsWindows() && job != 0)
        {
            Shell.ShellWatch.Forget(job);
            JobObjectNative.CloseHandle(job);
        }
    }

    private static readonly object s_keptLock = new();
    private static readonly List<nint> s_kept = [];

    /// <summary>
    /// Holds a foreground command's kill-on-close job until the app ends (2026-10-22, review F1/F2, the fix plan's D9): what the command
    /// left running — <c>code .</c>, a <c>start</c>ed server — outlives the command as before, and ends with the app, a crash too, when the
    /// kernel closes the handle. A job already empty is closed at once, and each call closes the kept jobs that have emptied since, so the
    /// handles kept are only those of jobs still holding something.
    /// </summary>
    internal static void KeepUntilExit(nint job)
    {
        if (!OperatingSystem.IsWindows() || job == 0)
        {
            return;
        }

        lock (s_keptLock)
        {
            for (int i = s_kept.Count - 1; i >= 0; i--)
            {
                if (!HoldsProcesses(s_kept[i]))
                {
                    Close(s_kept[i]);
                    s_kept.RemoveAt(i);
                }
            }

            if (HoldsProcesses(job))
            {
                s_kept.Add(job);
            }
            else
            {
                Close(job);
            }
        }
    }

    /// <summary>The jobs <see cref="KeepUntilExit"/> holds now (the tests').</summary>
    internal static int KeptCount
    {
        get
        {
            lock (s_keptLock)
            {
                return s_kept.Count;
            }
        }
    }

    /// <summary>Closes every kept job, ending what runs in them, as the app's end does (the tests' stand-in for an exit).</summary>
    internal static void CloseKept()
    {
        lock (s_keptLock)
        {
            foreach (nint job in s_kept)
            {
                Close(job);
            }

            s_kept.Clear();
        }
    }

    private static string LastError(string call) =>
        string.Create(CultureInfo.InvariantCulture, $"{call} failed (error {Marshal.GetLastPInvokeError()})");
}

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32.SafeHandles;
using NeonSidekick.Diagnostics;

namespace NeonSidekick.EmbeddedLlm;

/// <summary>A child <see cref="ChildJob.StartPiped"/> started: the process, its own job (0 for none), and the app's ends of its stdin, stdout and stderr pipes.</summary>
internal sealed record PipedChild(Process Process, nint Job, SafeFileHandle Input, SafeFileHandle Output, SafeFileHandle Error);

/// <summary>
/// What a shell start asks of <see cref="ChildJob.StartPiped"/> beyond the pipes (2026-11-30, the shell sandboxing plan).
/// </summary>
/// <param name="Limits">The job's caps (§1); null for none, today's job.</param>
/// <param name="RequireJob">Isolation (§4): a job that couldn't be made whole (no job, a cap or the UI limits refused, the watch not joined, the assign failed) refuses the start rather than running outside it.</param>
/// <param name="JoinJob">Joins the watch's port (§2) while the job is still empty, before the child is made; null on success, else why.</param>
/// <param name="Token">A normal-user token to start with (§3, the admin drop) through <c>CreateProcessAsUserW</c>; 0 for the app's own.</param>
/// <param name="SecurityCapabilities">A <c>SECURITY_CAPABILITIES</c> the start puts the child in an AppContainer with (§4); 0 for none.</param>
/// <param name="ShellStarted">Called with the job and the suspended child's pid just before the assign (2026-12-03, the review's #5: the watch skips the shell by id).</param>
internal sealed record PipedOptions(Shell.ShellJobLimits? Limits = null, bool RequireJob = false, Func<nint, string?>? JoinJob = null, nint Token = 0, nint SecurityCapabilities = 0, Action<nint, int>? ShellStarted = null);

public static partial class ChildJob
{
    /// <summary>
    /// Starts a shell command inside a job of its own from its first instruction (2026-10-19, the third shell review: <c>ShellRunner</c>
    /// put the child in its job only after <c>Process.Start</c> returned it running, so what a background <c>cmd</c> line started in that
    /// instant — <c>chcp</c>, an inner <c>cmd</c>, a detached server — ran outside the kill-on-close job and outlived the app's exit or
    /// crash). <see cref="Start(string, IReadOnlyList{string}, string, out bool, out string)"/>'s shape with three pipes: made private,
    /// the child's ends inheritable only under .NET's process-start lock and named in the handle list as the only handles it takes;
    /// <c>CreateProcessW</c> suspended with a hidden console (<c>CREATE_NO_WINDOW</c>, as <c>Process.Start</c>'s <c>CreateNoWindow</c>) and
    /// <paramref name="environment"/> as its block; the job (kill-on-close with <paramref name="killOnClose"/>) assigned; then let run.
    /// Still <c>ShellRunner</c>'s one process-start site, moved here as the headless browser's was. <paramref name="executable"/> is a full
    /// path. Null with an empty <paramref name="error"/> when .NET's lock cannot be reached (the caller starts it as before, with
    /// <c>Process.Start</c>); null with <paramref name="error"/> Windows' reason when it could not start. A job that could not be made or
    /// assigned leaves it running outside one (logged), the record's <see cref="PipedChild.Job"/> 0.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static PipedChild? StartPiped(string executable, string commandLine, string? workingDirectory, IDictionary<string, string?> environment, bool killOnClose, out string error)
        => StartPiped(executable, commandLine, workingDirectory, environment, killOnClose, null, out error, out _);

    /// <summary>
    /// <see cref="StartPiped(string, string, string?, IDictionary{string, string?}, bool, out string)"/> with <paramref name="options"/>
    /// (2026-11-30, the shell sandboxing plan): the job's caps, the watch joined before the child exists, a normal-user token, an
    /// AppContainer. <paramref name="uncontained"/> says the failure was the job's (only with <see cref="PipedOptions.RequireJob"/>),
    /// not Windows refusing the program, so the caller can say isolation is unavailable rather than that the program wouldn't start.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static unsafe PipedChild? StartPiped(string executable, string commandLine, string? workingDirectory, IDictionary<string, string?> environment, bool killOnClose, PipedOptions? options, out string error, out bool uncontained)
    {
        ArgumentNullException.ThrowIfNull(executable);
        ArgumentNullException.ThrowIfNull(commandLine);
        ArgumentNullException.ThrowIfNull(environment);
        error = "";
        uncontained = false;
        object? processStart = ProcessStartLock();
        if (processStart is null)
        {
            return null;
        }

        bool requireJob = options?.RequireJob == true;
        var (job, jobError, missing) = CreateShell(killOnClose, options?.Limits);
        if (job == 0)
        {
            if (requireJob)
            {
                error = jobError;
                uncontained = true;
                return null;
            }

            DiagnosticLog.Warn(Category, "No job object for the command: " + jobError);
        }
        else
        {
            // The watch's port joins while the job is still empty, before the child exists (the docs warn messages are missed otherwise).
            if (options?.JoinJob?.Invoke(job) is { } joinError)
            {
                missing = missing.Length == 0 ? "the watch (" + joinError + ")" : missing + ", the watch (" + joinError + ")";
            }

            if (missing.Length > 0)
            {
                if (requireJob)
                {
                    Close(job);
                    error = "the job runs without " + missing;
                    uncontained = true;
                    return null;
                }

                DiagnosticLog.Warn(Category, "The command's job runs without " + missing);
            }
        }

        SafeFileHandle? inRead = null, inWrite = null, outRead = null, outWrite = null, errRead = null, errWrite = null;
        nint list = 0;
        bool listMade = false;
        bool locked = false;
        bool handedOver = false;
        nint* handles = stackalloc nint[3];
        new Span<nint>(handles, 3).Clear();
        try
        {
            if (!JobObjectNative.CreatePipe(out inRead, out inWrite, 0, 0)
                || !JobObjectNative.CreatePipe(out outRead, out outWrite, 0, 0)
                || !JobObjectNative.CreatePipe(out errRead, out errWrite, 0, 0))
            {
                error = Win32Message();
                return null;
            }

            handles[0] = inRead.DangerousGetHandle();
            handles[1] = outWrite.DangerousGetHandle();
            handles[2] = errWrite.DangerousGetHandle();
            char[] block = EnvironmentBlock(environment);
            char[] line = (commandLine + "\0").ToCharArray();   // CreateProcessW may write to it

            // Inheritable only while the lock is held, private again before it is let go: no Process.Start elsewhere takes them.
            Monitor.Enter(processStart, ref locked);
            for (int i = 0; i < 3; i++)
            {
                if (!JobObjectNative.SetHandleInformation(handles[i], JobObjectNative.HandleFlagInherit, JobObjectNative.HandleFlagInherit))
                {
                    error = Win32Message();
                    return null;
                }
            }

            // A second attribute for an AppContainer start (2026-11-30, the shell sandboxing plan's §4): its SECURITY_CAPABILITIES.
            nint capabilities = options?.SecurityCapabilities ?? 0;
            int attributes = capabilities != 0 ? 2 : 1;
            nint size = 0;
            JobObjectNative.InitializeProcThreadAttributeList(0, attributes, 0, ref size);   // fails, saying how big the list is
            list = Marshal.AllocHGlobal(size);
            listMade = JobObjectNative.InitializeProcThreadAttributeList(list, attributes, 0, ref size);
            if (!listMade || !JobObjectNative.UpdateProcThreadAttribute(list, 0, JobObjectNative.ProcThreadAttributeHandleList, (nint)handles, 3 * sizeof(nint), 0, 0))
            {
                error = Win32Message();
                return null;
            }

            if (capabilities != 0 && !JobObjectNative.UpdateProcThreadAttribute(list, 0, JobObjectNative.ProcThreadAttributeSecurityCapabilities, capabilities, Shell.AppContainerNative.SecurityCapabilitiesSize, 0, 0))
            {
                error = Win32Message();
                uncontained = requireJob;
                return null;
            }

            var startup = new JobObjectNative.StartupInfoEx { AttributeList = list };
            startup.StartupInfo.Size = (uint)sizeof(JobObjectNative.StartupInfoEx);
            startup.StartupInfo.Flags = JobObjectNative.StartfUseStdHandles;
            startup.StartupInfo.StdInput = handles[0];
            startup.StartupInfo.StdOutput = handles[1];
            startup.StartupInfo.StdError = handles[2];
            JobObjectNative.ProcessInformation started;
            bool made;
            uint flags = JobObjectNative.CreateSuspended | JobObjectNative.CreateNoWindow | JobObjectNative.ExtendedStartupInfoPresent | JobObjectNative.CreateUnicodeEnvironment;
            string? folder = string.IsNullOrEmpty(workingDirectory) ? null : workingDirectory;
            nint token = options?.Token ?? 0;
            fixed (char* text = line)
            fixed (char* env = block)
            {
                // The admin drop (2026-11-30, the shell sandboxing plan's §3): a restricted copy of the app's own token needs no
                // SE_ASSIGNPRIMARYTOKEN, and SE_INCREASE_QUOTA, which an elevated admin holds, is enabled by the call itself.
                made = token != 0
                    ? TokenNative.CreateProcessAsUser(token, executable, text, 0, 0, true, flags, (nint)env, folder, ref startup, out started)
                    : JobObjectNative.CreateProcess(executable, text, 0, 0, true, flags, (nint)env, folder, ref startup, out started);
            }

            if (!made)
            {
                error = Win32Message();
                return null;
            }

            MakePrivate(handles);
            Monitor.Exit(processStart);
            locked = false;

            var process = Launch(job, started, out bool inJob, out error, requireJob, options?.ShellStarted);
            if (process is null)
            {
                uncontained = requireJob && !inJob;
                return null;
            }

            if (!inJob && job != 0)
            {
                Close(job);
                job = 0;
            }

            handedOver = true;
            return new PipedChild(process, job, inWrite, outRead, errRead);
        }
        finally
        {
            if (locked)
            {
                MakePrivate(handles);
                Monitor.Exit(processStart);
            }

            if (listMade)
            {
                JobObjectNative.DeleteProcThreadAttributeList(list);
            }

            if (list != 0)
            {
                Marshal.FreeHGlobal(list);
            }

            // The child's ends always go (it holds its own copies); the app's only when nothing was handed over.
            inRead?.Dispose();
            outWrite?.Dispose();
            errWrite?.Dispose();
            if (!handedOver)
            {
                inWrite?.Dispose();
                outRead?.Dispose();
                errRead?.Dispose();
                Close(job);
            }
        }
    }

    [SupportedOSPlatform("windows")]
    private static unsafe void MakePrivate(nint* handles)
    {
        for (int i = 0; i < 3; i++)
        {
            if (handles[i] != 0)
            {
                JobObjectNative.SetHandleInformation(handles[i], JobObjectNative.HandleFlagInherit, 0);
            }
        }
    }

    private static string Win32Message() => new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError()).Message;

    /// <summary>
    /// <paramref name="environment"/> as <c>CreateProcessW</c>'s UTF-16 block, the way <c>Process.Start</c> writes it: each
    /// <c>NAME=value</c> ended by a NUL, sorted ordinal and case-blind, the block ended by one more. Pure.
    /// </summary>
    internal static char[] EnvironmentBlock(IDictionary<string, string?> environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        var names = environment.Keys.ToArray();
        Array.Sort(names, StringComparer.OrdinalIgnoreCase);
        var block = new StringBuilder();
        foreach (string name in names)
        {
            block.Append(name).Append('=').Append(environment[name]).Append('\0');
        }

        if (block.Length == 0)
        {
            block.Append('\0');
        }

        return block.Append('\0').ToString().ToCharArray();
    }
}

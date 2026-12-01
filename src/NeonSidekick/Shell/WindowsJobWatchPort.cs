using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using NeonSidekick.Diagnostics;
using NeonSidekick.EmbeddedLlm;

namespace NeonSidekick.Shell;

/// <summary>
/// The descendant watch's Windows side (2026-11-30, the shell sandboxing plan's §2): one IO completion port, made at the first shell job and
/// never torn down (the process's end closes it), one background thread waiting on it and handing each message to
/// <see cref="ShellWatch.OnMessage"/>, and <see cref="IWatchProcesses"/> over the real calls: open the reported pid limited first and, when
/// the command line's class answers access-denied, again with <c>PROCESS_QUERY_INFORMATION</c>; check <c>IsProcessInJob</c> against our job
/// (Microsoft's page: a message's id can't be trusted to be that process without an open handle); read the image and the command line. A
/// process gone before it opens, or that refuses both, is logged as unread, never judged. Excluded from coverage; proven by the live canary.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsJobWatchPort : IWatchProcesses
{
    private static readonly Lock s_gate = new();
    private static nint s_port;

    /// <summary>Which open the last read used ("limited" or "query"): the live fact's log line.</summary>
    internal static string LastOpen { get; private set; } = "";

    /// <summary>
    /// Joins <paramref name="job"/> to the port under <paramref name="key"/>, making the port and its thread at the first call; null when done,
    /// else why. <see cref="ShellWatch.Join"/>'s associate step.
    /// </summary>
    internal static string? Associate(nint job, long key)
    {
        nint port;
        lock (s_gate)
        {
            if (s_port == 0)
            {
                nint made = JobWatchNative.CreateIoCompletionPort(-1, 0, 0, 1);
                if (made == 0)
                {
                    return LastError("CreateIoCompletionPort");
                }

                s_port = made;
                ShellWatch.Processes ??= new WindowsJobWatchPort();
                var thread = new Thread(() => Pump(made)) { IsBackground = true, Name = "Shell watch" };
                thread.Start();
            }

            port = s_port;
        }

        var info = new JobWatchNative.JobObjectAssociateCompletionPort { CompletionKey = (nint)key, CompletionPort = port };
        return JobWatchNative.SetInformationJobObject(job, JobWatchNative.JobObjectAssociateCompletionPortInformation, ref info, (uint)Marshal.SizeOf<JobWatchNative.JobObjectAssociateCompletionPort>())
            ? null
            : LastError("SetInformationJobObject (completion port)");
    }

    private static void Pump(nint port)
    {
        while (true)
        {
            if (!JobWatchNative.GetQueuedCompletionStatus(port, out uint message, out nuint key, out nint value, JobWatchNative.Infinite))
            {
                DiagnosticLog.Debug(ShellKinds.Category, LastError("GetQueuedCompletionStatus"));
                Thread.Sleep(100);
                continue;
            }

            try
            {
                ShellWatch.OnMessage(message, (long)key, unchecked((int)value));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                DiagnosticLog.Warn(ShellKinds.Category, "The shell watch failed on a message: " + ex.Message, ex);
            }
        }
    }

    /// <inheritdoc/>
    public WatchedProcess Read(int pid, nint job)
    {
        nint process = JobWatchNative.OpenProcess(JobWatchNative.ProcessQueryLimitedInformation, false, (uint)pid);
        if (process == 0)
        {
            return new WatchedProcess(null, null, LastError("OpenProcess"));
        }

        try
        {
            if (!JobObjectNative.IsProcessInJob(process, job, out bool inJob) || !inJob)
            {
                return new WatchedProcess(null, null, "id reused: not in the job");
            }

            string? image = Image(process);
            var (line, status) = CommandLine(process);
            LastOpen = "limited";
            if (line is null && status == JobWatchNative.StatusAccessDenied)
            {
                nint fuller = JobWatchNative.OpenProcess(JobWatchNative.ProcessQueryInformation, false, (uint)pid);
                if (fuller != 0)
                {
                    try
                    {
                        (line, status) = CommandLine(fuller);
                        LastOpen = "query";
                    }
                    finally
                    {
                        JobObjectNative.CloseHandle(fuller);
                    }
                }
            }

            return image is null || line is null
                ? new WatchedProcess(null, null, string.Create(CultureInfo.InvariantCulture, $"status 0x{status:X8}"))
                : new WatchedProcess(image, line, "");
        }
        finally
        {
            JobObjectNative.CloseHandle(process);
        }
    }

    private static unsafe string? Image(nint process)
    {
        char* name = stackalloc char[1024];
        uint size = 1024;
        return JobWatchNative.QueryFullProcessImageName(process, 0, name, ref size) ? new string(name, 0, (int)size) : null;
    }

    private static (string? Line, int Status) CommandLine(nint process)
    {
        uint length = 1024;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            nint buffer = Marshal.AllocHGlobal((int)length);
            try
            {
                int status = JobWatchNative.NtQueryInformationProcess(process, JobWatchNative.ProcessCommandLineInformation, buffer, length, out uint needed);
                if (status is JobWatchNative.StatusInfoLengthMismatch or JobWatchNative.StatusBufferTooSmall && needed > length)
                {
                    length = needed;
                    continue;
                }

                if (status < 0)
                {
                    return (null, status);
                }

                // A UNICODE_STRING: its byte length, then (after padding) a pointer to the text, which sits in the same buffer.
                int bytes = (ushort)Marshal.ReadInt16(buffer);
                nint text = Marshal.ReadIntPtr(buffer, IntPtr.Size);
                return (bytes == 0 || text == 0 ? "" : Marshal.PtrToStringUni(text, bytes / 2), 0);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        return (null, JobWatchNative.StatusInfoLengthMismatch);
    }

    private static string LastError(string call) =>
        string.Create(CultureInfo.InvariantCulture, $"{call} failed (error {Marshal.GetLastPInvokeError()})");
}

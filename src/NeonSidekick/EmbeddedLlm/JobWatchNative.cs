using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace NeonSidekick.EmbeddedLlm;

/// <summary>
/// The kernel32 and ntdll calls the shell's descendant watch needs (2026-11-30, the shell sandboxing plan's §2): one IO completion port every
/// shell job is associated with (<c>JobObjectAssociateCompletionPortInformation</c>), the port's wait, and opening and reading a process a job
/// reported (its image, its command line through <c>NtQueryInformationProcess</c> class 60, Windows 8.1+). Blittable, source-generated;
/// <see cref="Shell.WindowsJobWatchPort"/> is the way in. Excluded from coverage.
/// </summary>
[SupportedOSPlatform("windows")]
internal static partial class JobWatchNative
{
    /// <summary><c>JOBOBJECTINFOCLASS.JobObjectAssociateCompletionPortInformation</c>.</summary>
    internal const int JobObjectAssociateCompletionPortInformation = 7;

    /// <summary><c>JOBOBJECT_ASSOCIATE_COMPLETION_PORT</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct JobObjectAssociateCompletionPort
    {
        public nint CompletionKey;
        public nint CompletionPort;
    }

    /// <summary><c>PROCESS_QUERY_LIMITED_INFORMATION</c>.</summary>
    internal const uint ProcessQueryLimitedInformation = 0x1000;

    /// <summary><c>PROCESS_QUERY_INFORMATION</c>: the second try when class 60 refuses the limited right (never <c>PROCESS_VM_READ</c>: no PEB reading).</summary>
    internal const uint ProcessQueryInformation = 0x400;

    /// <summary><c>ProcessCommandLineInformation</c>.</summary>
    internal const int ProcessCommandLineInformation = 60;

    /// <summary><c>STATUS_INFO_LENGTH_MISMATCH</c>.</summary>
    internal const int StatusInfoLengthMismatch = unchecked((int)0xC0000004);

    /// <summary><c>STATUS_BUFFER_TOO_SMALL</c>.</summary>
    internal const int StatusBufferTooSmall = unchecked((int)0xC0000023);

    /// <summary><c>STATUS_ACCESS_DENIED</c>.</summary>
    internal const int StatusAccessDenied = unchecked((int)0xC0000022);

    /// <summary><c>INFINITE</c>.</summary>
    internal const uint Infinite = 0xFFFFFFFF;

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetInformationJobObject(nint job, int infoClass, ref JobObjectAssociateCompletionPort info, uint length);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    internal static partial nint CreateIoCompletionPort(nint fileHandle, nint existingPort, nuint completionKey, uint threads);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetQueuedCompletionStatus(nint port, out uint bytes, out nuint key, out nint overlapped, uint milliseconds);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    internal static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint pid);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static unsafe partial bool QueryFullProcessImageName(nint process, uint flags, char* name, ref uint size);

    [LibraryImport("ntdll.dll")]
    internal static partial int NtQueryInformationProcess(nint process, int infoClass, nint buffer, uint length, out uint returnLength);
}

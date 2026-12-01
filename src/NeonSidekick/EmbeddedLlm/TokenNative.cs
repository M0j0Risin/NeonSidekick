using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace NeonSidekick.EmbeddedLlm;

/// <summary>
/// The advapi32 and kernel32 token calls the shell's admin drop needs (2026-11-30, the shell sandboxing plan's §3): whether the app's
/// token is elevated, a normal-user copy of it (Safer's <c>NORMALUSER</c> level), its integrity label set to Medium by hand (Safer keeps
/// the caller's High label), the label read back, and <c>CreateProcessAsUserW</c> over the same <see cref="JobObjectNative.StartupInfoEx"/>
/// as <see cref="JobObjectNative.CreateProcess"/>. Source-generated, blittable, beside <see cref="JobObjectNative"/>; <see cref="ShellToken"/>
/// is the guarded way in. Excluded from coverage, proven by the Windows facts and the smoke.
/// </summary>
[SupportedOSPlatform("windows")]
internal static partial class TokenNative
{
    /// <summary><c>TOKEN_ASSIGN_PRIMARY</c>.</summary>
    internal const uint TokenAssignPrimary = 0x1;

    /// <summary><c>TOKEN_DUPLICATE</c>.</summary>
    internal const uint TokenDuplicate = 0x2;

    /// <summary><c>TOKEN_QUERY</c>.</summary>
    internal const uint TokenQuery = 0x8;

    /// <summary><c>TOKEN_ADJUST_DEFAULT</c>.</summary>
    internal const uint TokenAdjustDefault = 0x80;

    /// <summary><c>TOKEN_INFORMATION_CLASS.TokenElevationType</c>.</summary>
    internal const int TokenElevationType = 18;

    /// <summary><c>TOKEN_INFORMATION_CLASS.TokenElevation</c>.</summary>
    internal const int TokenElevation = 20;

    /// <summary><c>TOKEN_INFORMATION_CLASS.TokenIntegrityLevel</c>.</summary>
    internal const int TokenIntegrityLevel = 25;

    /// <summary><c>TOKEN_INFORMATION_CLASS.TokenIsAppContainer</c>.</summary>
    internal const int TokenIsAppContainer = 29;

    /// <summary><c>SAFER_SCOPEID_USER</c>.</summary>
    internal const uint SaferScopeIdUser = 2;

    /// <summary><c>SAFER_LEVELID_NORMALUSER</c>.</summary>
    internal const uint SaferLevelIdNormalUser = 0x20000;

    /// <summary><c>SAFER_LEVEL_OPEN</c>.</summary>
    internal const uint SaferLevelOpen = 1;

    /// <summary><c>WELL_KNOWN_SID_TYPE.WinMediumLabelSid</c>.</summary>
    internal const int WinMediumLabelSid = 67;

    /// <summary><c>SE_GROUP_INTEGRITY</c>.</summary>
    internal const uint SeGroupIntegrity = 0x20;

    /// <summary><c>SECURITY_MANDATORY_MEDIUM_RID</c>.</summary>
    internal const uint MediumRid = 0x2000;

    /// <summary><c>SECURITY_MAX_SID_SIZE</c>.</summary>
    internal const int MaxSidSize = 68;

    /// <summary><c>SID_AND_ATTRIBUTES</c>: a pointer and a <c>uint</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct SidAndAttributes
    {
        public nint Sid;
        public uint Attributes;
    }

    /// <summary><c>TOKEN_MANDATORY_LABEL</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct TokenMandatoryLabel
    {
        public SidAndAttributes Label;
    }

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool OpenProcessToken(nint process, uint desiredAccess, out nint token);

    /// <summary>A fixed-size answer (<c>TOKEN_ELEVATION</c>, <c>TOKEN_ELEVATION_TYPE</c>, <c>TokenIsAppContainer</c>: each one <c>DWORD</c>).</summary>
    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetTokenInformation(nint token, int infoClass, ref uint info, uint length, out uint returnLength);

    /// <summary>A variable-size answer into a buffer (<c>TOKEN_MANDATORY_LABEL</c> and the SID after it).</summary>
    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetTokenInformation(nint token, int infoClass, nint buffer, uint length, out uint returnLength);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetTokenInformation(nint token, int infoClass, ref TokenMandatoryLabel info, uint length);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SaferCreateLevel(uint scopeId, uint levelId, uint openFlags, out nint levelHandle, nint reserved);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SaferComputeTokenFromLevel(nint levelHandle, nint inAccessToken, out nint outAccessToken, uint flags, nint reserved);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SaferCloseLevel(nint levelHandle);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool CreateWellKnownSid(int wellKnownSidType, nint domainSid, nint sid, ref uint size);

    /// <summary>A pointer to the SID's sub-authority at <paramref name="index"/>.</summary>
    [LibraryImport("advapi32.dll")]
    internal static partial nint GetSidSubAuthority(nint sid, uint index);

    /// <summary>A pointer to the SID's sub-authority count (one byte).</summary>
    [LibraryImport("advapi32.dll")]
    internal static partial nint GetSidSubAuthorityCount(nint sid);

    [LibraryImport("advapi32.dll")]
    internal static partial uint GetLengthSid(nint sid);

    [LibraryImport("advapi32.dll", EntryPoint = "CreateProcessAsUserW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static unsafe partial bool CreateProcessAsUser(nint token, string? applicationName, char* commandLine, nint processAttributes, nint threadAttributes, [MarshalAs(UnmanagedType.Bool)] bool inheritHandles, uint creationFlags, nint environment, string? currentDirectory, ref JobObjectNative.StartupInfoEx startupInfo, out JobObjectNative.ProcessInformation processInformation);
}

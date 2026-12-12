using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace NeonSidekick.Shell;

/// <summary>
/// The userenv, advapi32, kernel32 and ole32 calls the shell's isolation needs on Windows (2026-11-30, the shell sandboxing plan's §4):
/// an AppContainer profile per app profile (made, found, deleted, its folder), its capabilities, the inheritable entries granted on the
/// working folder and the read folders (<c>SetEntriesInAclW</c> over the folder's current DACL, propagated by
/// <c>TreeSetNamedSecurityInfoW</c> with a progress callback that gathers each node it couldn't set), and a volume's type and flags.
/// Its own <c>LocalFree</c> and <c>CoTaskMemFree</c>, as <c>DownloadsFolder</c> and <c>WindowsCredentials</c> each declare theirs.
/// Source-generated, blittable; <see cref="WindowsShellContainerSystem"/> is the guarded way in. Excluded from coverage.
/// </summary>
[SupportedOSPlatform("windows")]
internal static partial class AppContainerNative
{
    /// <summary><c>SECURITY_CAPABILITIES</c>: the container's SID, its capability SIDs and their count.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct SecurityCapabilities
    {
        public nint AppContainerSid;
        public nint Capabilities;
        public uint CapabilityCount;
        public uint Reserved;
    }

    /// <summary>The size <c>UpdateProcThreadAttribute</c> is given for <see cref="SecurityCapabilities"/>.</summary>
    internal static unsafe nint SecurityCapabilitiesSize => sizeof(SecurityCapabilities);

    /// <summary><c>SID_AND_ATTRIBUTES</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct SidAndAttributes
    {
        public nint Sid;
        public uint Attributes;
    }

    /// <summary><c>SE_GROUP_ENABLED</c>: a capability is granted enabled.</summary>
    internal const uint SeGroupEnabled = 0x4;

    /// <summary>
    /// <c>WinCapabilityInternetClientSid</c>: <c>S-1-15-3-1</c>. 85, not 86 (2026-12-01, the hand run: 86 is <c>internetClientServer</c>, which also let
    /// a container accept connections from the internet; <c>ShellContainmentTests</c> pins the SID each makes).
    /// </summary>
    internal const int WinCapabilityInternetClientSid = 85;

    /// <summary>
    /// <c>WinCapabilityPrivateNetworkClientServerSid</c>: <c>S-1-15-3-3</c>. 87, not 88 (2026-12-01: 88 is <c>picturesLibrary</c>, so <c>lan</c> and
    /// <c>both</c> opened the user's Pictures library and no local network; <c>CheckNetIsolation Debug</c> reported the capability missing).
    /// </summary>
    internal const int WinCapabilityPrivateNetworkClientServerSid = 87;

    /// <summary><c>HRESULT_FROM_WIN32(ERROR_ALREADY_EXISTS)</c>.</summary>
    internal const int AlreadyExists = unchecked((int)0x800700B7);

    [LibraryImport("userenv.dll", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int CreateAppContainerProfile(string name, string displayName, string description, nint capabilities, uint capabilityCount, out nint sid);

    [LibraryImport("userenv.dll", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int DeriveAppContainerSidFromAppContainerName(string name, out nint sid);

    [LibraryImport("userenv.dll", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int DeleteAppContainerProfile(string name);

    /// <summary>The container's local app data folder, freed with <see cref="CoTaskMemFree"/>; takes the SID as a string.</summary>
    [LibraryImport("userenv.dll", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int GetAppContainerFolderPath(string sidString, out nint path);

    [LibraryImport("advapi32.dll")]
    internal static partial nint FreeSid(nint sid);

    [LibraryImport("advapi32.dll", EntryPoint = "ConvertSidToStringSidW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool ConvertSidToStringSid(nint sid, out nint text);

    [LibraryImport("advapi32.dll", EntryPoint = "ConvertStringSidToSidW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool ConvertStringSidToSid(string text, out nint sid);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool CreateWellKnownSid(int wellKnownSidType, nint domainSid, nint sid, ref uint size);

    [LibraryImport("advapi32.dll")]
    internal static partial uint GetLengthSid(nint sid);

    [LibraryImport("kernel32.dll")]
    internal static partial nint LocalFree(nint memory);

    // A handle's own path (2026-12-10, review #17: the container's startup files were written by path after its links were taken out, so a
    // link planted in between carried the write out; ContainerFileWrite checks the open handle's final path instead).

    [LibraryImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", SetLastError = true)]
    private static unsafe partial uint GetFinalPathNameByHandle(SafeHandle file, char* path, uint length, uint flags);

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial Microsoft.Win32.SafeHandles.SafeFileHandle OpenFolderHandle(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    /// <summary>The final path of an open handle, <c>\\?\</c> taken off (<c>\\?\UNC\</c> back to <c>\\</c>); null on a failure.</summary>
    internal static unsafe string? FinalPath(SafeHandle handle)
    {
        const uint normalized = 0;
        char[] buffer = new char[1024];
        for (int attempt = 0; attempt < 2; attempt++)
        {
            uint length;
            fixed (char* chars = buffer)
            {
                length = GetFinalPathNameByHandle(handle, chars, (uint)buffer.Length, normalized);
            }

            if (length == 0)
            {
                return null;
            }

            if (length < buffer.Length)
            {
                string path = new(buffer, 0, (int)length);
                return path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase) ? @"\\" + path[8..]
                    : path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path[4..] : path;
            }

            buffer = new char[length + 1];
        }

        return null;
    }

    /// <summary>
    /// A file opened to read and write, made when missing, without following a link at its own name (2026-12-11, review #8: a link planted at
    /// the name between the links' removal and the open carried a new, empty file out of the container's folder). A name that is a link, or a
    /// file that won't open, is an <see cref="IOException"/>; nothing is made through a link. Shared for reading and writing (2026-12-12 review #11:
    /// an exclusive open met another launch's own open, or a running Python reading the file, and that launch ran without it), never for delete.
    /// </summary>
    internal static Microsoft.Win32.SafeHandles.SafeFileHandle OpenFileNoFollow(string path)
    {
        const uint readWrite = 0x80000000 | 0x40000000, shareReadWrite = 0x1 | 0x2, openAlways = 4, openReparsePoint = 0x00200000;
        var handle = OpenFolderHandle(path, readWrite, shareReadWrite, 0, openAlways, openReparsePoint, 0);
        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastPInvokeError();
            handle.Dispose();
            throw new IOException("the file didn't open: " + Path.GetFileName(path) + " (" + Marshal.GetPInvokeErrorMessage(error) + ")");
        }

        if ((File.GetAttributes(handle) & FileAttributes.ReparsePoint) != 0)
        {
            handle.Dispose();
            throw new IOException("the file is a link: " + Path.GetFileName(path));
        }

        return handle;
    }

    /// <summary>The final path of a folder (opened for no access, links followed); null on a failure.</summary>
    internal static string? FinalFolderPath(string folder)
    {
        const uint shareAll = 0x7, openExisting = 3, backupSemantics = 0x02000000;
        using var handle = OpenFolderHandle(folder, 0, shareAll, 0, openExisting, backupSemantics, 0);
        return handle.IsInvalid ? null : FinalPath(handle);
    }

    [LibraryImport("ole32.dll")]
    internal static partial void CoTaskMemFree(nint memory);

    // The grants.

    /// <summary><c>SE_FILE_OBJECT</c>.</summary>
    internal const int SeFileObject = 1;

    /// <summary><c>DACL_SECURITY_INFORMATION</c>.</summary>
    internal const uint DaclSecurityInformation = 0x4;

    /// <summary><c>TREE_SEC_INFO_SET</c>.</summary>
    internal const uint TreeSecInfoSet = 1;

    /// <summary><c>PROG_INVOKE_SETTING.ProgressInvokeOnError</c>.</summary>
    internal const int ProgressInvokeOnError = 3;

    /// <summary><c>ACCESS_MODE.GRANT_ACCESS</c>.</summary>
    internal const int GrantAccess = 1;

    /// <summary><c>ACCESS_MODE.REVOKE_ACCESS</c>: every entry naming the trustee goes.</summary>
    internal const int RevokeAccess = 4;

    /// <summary><c>SUB_CONTAINERS_AND_OBJECTS_INHERIT</c>.</summary>
    internal const uint SubContainersAndObjectsInherit = 3;

    /// <summary><c>TRUSTEE_IS_SID</c>.</summary>
    internal const int TrusteeIsSid = 0;

    /// <summary><c>TRUSTEE_IS_WELL_KNOWN_GROUP</c>.</summary>
    internal const int TrusteeIsWellKnownGroup = 5;

    /// <summary>Modify: read, write, execute and delete (<c>FILE_GENERIC_READ | FILE_GENERIC_WRITE | FILE_GENERIC_EXECUTE | DELETE</c>).</summary>
    internal const uint ModifyAccess = 0x1301BF;

    /// <summary>Read and execute (<c>FILE_GENERIC_READ | FILE_GENERIC_EXECUTE</c>).</summary>
    internal const uint ReadExecuteAccess = 0x1200A9;

    /// <summary><c>TRUSTEE_W</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct Trustee
    {
        public nint MultipleTrustee;
        public int MultipleTrusteeOperation;
        public int TrusteeForm;
        public int TrusteeType;
        public nint Name;
    }

    /// <summary><c>EXPLICIT_ACCESS_W</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct ExplicitAccess
    {
        public uint AccessPermissions;
        public int AccessMode;
        public uint Inheritance;
        public Trustee Trustee;
    }

    [LibraryImport("advapi32.dll", EntryPoint = "SetEntriesInAclW")]
    internal static partial uint SetEntriesInAcl(uint count, ref ExplicitAccess entries, nint oldAcl, out nint newAcl);

    [LibraryImport("advapi32.dll", EntryPoint = "GetNamedSecurityInfoW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial uint GetNamedSecurityInfo(string name, int objectType, uint securityInfo, nint owner, nint group, out nint dacl, nint sacl, out nint securityDescriptor);

    [LibraryImport("advapi32.dll", EntryPoint = "SetNamedSecurityInfoW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial uint SetNamedSecurityInfo(string name, int objectType, uint securityInfo, nint owner, nint group, nint dacl, nint sacl);

    /// <summary><c>TreeSetNamedSecurityInfoW</c> with an unmanaged progress callback (<c>FN_PROGRESS</c>): no delegate marshalling, AOT-safe.</summary>
    [LibraryImport("advapi32.dll", EntryPoint = "TreeSetNamedSecurityInfoW", StringMarshalling = StringMarshalling.Utf16)]
    internal static unsafe partial uint TreeSetNamedSecurityInfo(string name, int objectType, uint securityInfo, nint owner, nint group, nint dacl, nint sacl, uint action, delegate* unmanaged<nint, uint, int*, nint, int, void> progress, int invokeSetting, nint args);

    // Whether this user may change a folder's permissions (2026-12-01).

    /// <summary><c>WRITE_DAC</c>.</summary>
    internal const uint WriteDac = 0x00040000;

    /// <summary><c>FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE</c>.</summary>
    internal const uint ShareAll = 7;

    /// <summary><c>OPEN_EXISTING</c>.</summary>
    internal const uint OpenExisting = 3;

    /// <summary><c>FILE_FLAG_BACKUP_SEMANTICS</c>: needed to open a folder.</summary>
    internal const uint BackupSemantics = 0x02000000;

    /// <summary><c>ERROR_ACCESS_DENIED</c>.</summary>
    internal const int ErrorAccessDenied = 5;

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    internal static partial nint CreateFile(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool CloseHandle(nint handle);

    [LibraryImport("advapi32.dll")]
    internal static partial uint GetSecurityDescriptorLength(nint descriptor);

    // Volumes.

    /// <summary><c>DRIVE_NO_ROOT_DIR</c>: no volume at that root (an unplugged drive).</summary>
    internal const uint DriveNoRootDir = 1;

    /// <summary><c>DRIVE_REMOTE</c>.</summary>
    internal const uint DriveRemote = 4;

    /// <summary><c>FILE_PERSISTENT_ACLS</c>.</summary>
    internal const uint FilePersistentAcls = 0x8;

    [LibraryImport("kernel32.dll", EntryPoint = "GetDriveTypeW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial uint GetDriveType(string rootPath);

    [LibraryImport("kernel32.dll", EntryPoint = "GetVolumeInformationW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetVolumeInformation(string rootPath, nint volumeName, uint volumeNameSize, out uint serialNumber, out uint maximumComponentLength, out uint fileSystemFlags, nint fileSystemName, uint fileSystemNameSize);
}

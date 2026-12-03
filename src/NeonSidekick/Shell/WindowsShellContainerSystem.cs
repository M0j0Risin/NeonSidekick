using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace NeonSidekick.Shell;

/// <summary>
/// <see cref="IShellContainerSystem"/> over the real calls (2026-11-30, the shell sandboxing plan's §4). Grants go through
/// <c>TreeSetNamedSecurityInfoW(TREE_SEC_INFO_SET)</c> over an ACL <c>SetEntriesInAclW</c> builds from the root's current DACL plus the entry
/// (the call attaches the given DACL to the root, so never the entry alone), its progress callback an <c>[UnmanagedCallersOnly]</c> function
/// pointer gathering each node it couldn't set (<c>ProgressInvokeOnError</c>) so the walk goes on past a protected subtree, which is left as
/// the user set it. Paths go in their extended form (<c>\\?\</c>): the app ships no long-path manifest and a <c>node_modules</c> tree passes 260
/// characters easily. Excluded from coverage; proven by the live facts and the <c>shell:appcontainer</c> smoke.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsShellContainerSystem : IShellContainerSystem
{
    /// <inheritdoc/>
    public (string? Sid, string Error) CreateOrFind(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        int result = AppContainerNative.CreateAppContainerProfile(name, name, "NeonSidekick's isolated shell", 0, 0, out nint sid);
        if (result == AppContainerNative.AlreadyExists)
        {
            result = AppContainerNative.DeriveAppContainerSidFromAppContainerName(name, out sid);
        }

        if (result < 0 || sid == 0)
        {
            return (null, Hresult("CreateAppContainerProfile", result));
        }

        try
        {
            return SidText(sid) is { } text ? (text, "") : (null, LastError("ConvertSidToStringSid"));
        }
        finally
        {
            AppContainerNative.FreeSid(sid);
        }
    }

    /// <inheritdoc/>
    public (string? Sid, string? Folder, string Error) Find(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        int result = AppContainerNative.DeriveAppContainerSidFromAppContainerName(name, out nint sid);
        if (result < 0 || sid == 0)
        {
            return (null, null, Hresult("DeriveAppContainerSidFromAppContainerName", result));
        }

        string? text;
        try
        {
            text = SidText(sid);
        }
        finally
        {
            AppContainerNative.FreeSid(sid);
        }

        if (text is null)
        {
            return (null, null, LastError("ConvertSidToStringSid"));
        }

        // The SID derives from the name alone; the folder is there only while the container's profile is.
        var (folder, error) = FolderOf(text);
        return (text, folder, error);
    }

    /// <inheritdoc/>
    public string? Delete(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        int result = AppContainerNative.DeleteAppContainerProfile(name);
        return result < 0 ? Hresult("DeleteAppContainerProfile", result) : null;
    }

    /// <inheritdoc/>
    public (string? Folder, string Error) FolderOf(string sid)
    {
        ArgumentNullException.ThrowIfNull(sid);
        int result = AppContainerNative.GetAppContainerFolderPath(sid, out nint path);
        if (result < 0 || path == 0)
        {
            return (null, Hresult("GetAppContainerFolderPath", result));
        }

        try
        {
            return (Marshal.PtrToStringUni(path), "");
        }
        finally
        {
            AppContainerNative.CoTaskMemFree(path);
        }
    }

    /// <inheritdoc/>
    public TreeResult Grant(string folder, string sid, bool modify) =>
        Apply(folder, sid, modify ? AppContainerNative.ModifyAccess : AppContainerNative.ReadExecuteAccess, AppContainerNative.GrantAccess);

    /// <inheritdoc/>
    public TreeResult Revoke(string folder, string sid) => Apply(folder, sid, 0, AppContainerNative.RevokeAccess);

    /// <inheritdoc/>
    public ShellVolume Volume(string folder) => VolumeOf(folder);

    /// <summary>The volume <paramref name="folder"/> is on: remote (a UNC path or a mapped drive), keeping no permissions, or missing.</summary>
    public static ShellVolume VolumeOf(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        if (!OperatingSystem.IsWindows())
        {
            return ShellVolume.Local;
        }

        string? root = Path.GetPathRoot(Path.GetFullPath(folder));
        if (string.IsNullOrEmpty(root))
        {
            return ShellVolume.Local;
        }

        if (root.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return new ShellVolume(true, false, false);
        }

        if (!root.EndsWith('\\'))
        {
            root += "\\";
        }

        uint type = AppContainerNative.GetDriveType(root);
        if (type == AppContainerNative.DriveNoRootDir)
        {
            return new ShellVolume(false, false, true);
        }

        if (type == AppContainerNative.DriveRemote)
        {
            return new ShellVolume(true, false, false);
        }

        bool noAcls = AppContainerNative.GetVolumeInformation(root, 0, 0, out _, out _, out uint flags, 0, 0) && (flags & AppContainerNative.FilePersistentAcls) == 0;
        return new ShellVolume(false, noAcls, false);
    }

    /// <inheritdoc/>
    public ShellFolderAccess Access(string folder) => AccessOf(folder);

    /// <summary>
    /// <paramref name="folder"/>'s access for isolation (2026-12-01): whether its DACL lets <c>ALL APPLICATION PACKAGES</c> read and run the folder
    /// and, inheritably, the files in it (a deny entry for it wins), read from the descriptor's bytes; and whether this user may change its
    /// permissions, by opening it for <c>WRITE_DAC</c> alone (an access-denied open is no; any other failure leaves the grant to say why).
    /// </summary>
    public static ShellFolderAccess AccessOf(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        string path = Extended(folder);
        bool? read = AppPackagesRead(path);
        return new ShellFolderAccess(read ?? false, CanChangePermissions(path), Known: read is not null);
    }

    private static bool CanChangePermissions(string path)
    {
        nint handle = AppContainerNative.CreateFile(path, AppContainerNative.WriteDac, AppContainerNative.ShareAll, 0, AppContainerNative.OpenExisting, AppContainerNative.BackupSemantics, 0);
        if (handle == -1)
        {
            return Marshal.GetLastPInvokeError() != AppContainerNative.ErrorAccessDenied;
        }

        AppContainerNative.CloseHandle(handle);
        return true;
    }

    /// <summary>Whether every app container may read and run <paramref name="path"/>; null when its permissions couldn't be read (2026-12-01, gap review 9).</summary>
    private static bool? AppPackagesRead(string path)
    {
        uint read = AppContainerNative.GetNamedSecurityInfo(path, AppContainerNative.SeFileObject, AppContainerNative.DaclSecurityInformation, 0, 0, out nint dacl, 0, out nint descriptor);
        if (read != 0)
        {
            return null;
        }

        try
        {
            if (dacl == 0)
            {
                return true;   // a null DACL lets everyone in
            }

            byte[] bytes = new byte[AppContainerNative.GetSecurityDescriptorLength(descriptor)];
            Marshal.Copy(descriptor, bytes, 0, bytes.Length);
            var acl = new System.Security.AccessControl.RawSecurityDescriptor(bytes, 0).DiscretionaryAcl;
            return acl is not null && AppPackagesReadIn(acl);
        }
        finally
        {
            AppContainerNative.LocalFree(descriptor);
        }
    }

    /// <summary>The well-known SID of <c>ALL APPLICATION PACKAGES</c>.</summary>
    internal const string AllApplicationPackages = "S-1-15-2-1";

    /// <summary>
    /// Whether <paramref name="acl"/> lets <c>ALL APPLICATION PACKAGES</c> read and run the folder itself (an entry that isn't inherit-only) and the
    /// files under it (an object-inheriting entry); a deny entry for it naming any of those rights wins. Generic rights read as the file rights they map to.
    /// </summary>
    internal static bool AppPackagesReadIn(System.Security.AccessControl.RawAcl acl)
    {
        ArgumentNullException.ThrowIfNull(acl);
        var packages = new System.Security.Principal.SecurityIdentifier(AllApplicationPackages);
        uint here = 0;
        uint inherited = 0;
        foreach (var ace in acl.OfType<System.Security.AccessControl.CommonAce>())
        {
            if (!ace.SecurityIdentifier.Equals(packages))
            {
                continue;
            }

            uint mask = FileRights(unchecked((uint)ace.AccessMask));
            if (ace.AceQualifier == System.Security.AccessControl.AceQualifier.AccessDenied)
            {
                if ((mask & AppContainerNative.ReadExecuteAccess) != 0)
                {
                    return false;
                }

                continue;
            }

            if (ace.AceQualifier != System.Security.AccessControl.AceQualifier.AccessAllowed)
            {
                continue;
            }

            if ((ace.AceFlags & System.Security.AccessControl.AceFlags.InheritOnly) == 0)
            {
                here |= mask;
            }

            if ((ace.AceFlags & System.Security.AccessControl.AceFlags.ObjectInherit) != 0)
            {
                inherited |= mask;
            }
        }

        const uint readExecute = AppContainerNative.ReadExecuteAccess;
        return (here & readExecute) == readExecute && (inherited & readExecute) == readExecute;
    }

    /// <summary>A mask's generic rights as the file rights they map to (<c>FILE_GENERIC_*</c>), the rest kept.</summary>
    private static uint FileRights(uint mask)
    {
        uint rights = mask & 0x0FFFFFFF;
        if ((mask & 0x80000000) != 0)
        {
            rights |= 0x120089;   // GENERIC_READ
        }

        if ((mask & 0x40000000) != 0)
        {
            rights |= 0x120116;   // GENERIC_WRITE
        }

        if ((mask & 0x20000000) != 0)
        {
            rights |= 0x1200A0;   // GENERIC_EXECUTE
        }

        if ((mask & 0x10000000) != 0)
        {
            rights |= 0x1F01FF;   // GENERIC_ALL
        }

        return rights;
    }

    /// <summary><paramref name="path"/> in the extended form the raw calls need past 260 characters.</summary>
    internal static string Extended(string path)
    {
        string full = Path.GetFullPath(path);
        return full.StartsWith(@"\\?\", StringComparison.Ordinal) || full.StartsWith(@"\\", StringComparison.Ordinal) ? full : @"\\?\" + full;
    }

    private static unsafe TreeResult Apply(string folder, string sidText, uint access, int mode)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(sidText);
        string path = Extended(folder);
        uint read = AppContainerNative.GetNamedSecurityInfo(path, AppContainerNative.SeFileObject, AppContainerNative.DaclSecurityInformation, 0, 0, out nint dacl, 0, out nint descriptor);
        if (read != 0)
        {
            return Missing(folder, read);
        }

        nint sid = 0;
        nint newAcl = 0;
        var skipped = new List<(string Path, uint Error)>();
        var handle = GCHandle.Alloc(skipped);
        try
        {
            if (!AppContainerNative.ConvertStringSidToSid(sidText, out sid))
            {
                return new TreeResult(LastError("ConvertStringSidToSid"), false, false, []);
            }

            var entry = new AppContainerNative.ExplicitAccess
            {
                AccessPermissions = access,
                AccessMode = mode,
                Inheritance = AppContainerNative.SubContainersAndObjectsInherit,
                Trustee = new AppContainerNative.Trustee { TrusteeForm = AppContainerNative.TrusteeIsSid, TrusteeType = AppContainerNative.TrusteeIsWellKnownGroup, Name = sid },
            };
            uint built = AppContainerNative.SetEntriesInAcl(1, ref entry, dacl, out newAcl);
            if (built != 0)
            {
                return new TreeResult(Win32("SetEntriesInAcl", built), false, false, []);
            }

            uint set = AppContainerNative.TreeSetNamedSecurityInfo(path, AppContainerNative.SeFileObject, AppContainerNative.DaclSecurityInformation, 0, 0, newAcl, 0,
                AppContainerNative.TreeSecInfoSet, &Progress, AppContainerNative.ProgressInvokeOnError, GCHandle.ToIntPtr(handle));
            // A node below the root lands in the list and the walk goes on; the root's own failure, in the list or as the call's
            // answer with nothing gathered, fails the grant.
            var below = skipped.Where(node => !SamePath(node.Path, path)).ToList();
            if (skipped.FirstOrDefault(node => SamePath(node.Path, path)) is { Path: not null } root)
            {
                return new TreeResult(Win32("TreeSetNamedSecurityInfo", root.Error), false, false, below);
            }

            return set != 0 && below.Count == 0 ? new TreeResult(Win32("TreeSetNamedSecurityInfo", set), false, false, []) : new TreeResult(null, false, false, below);
        }
        finally
        {
            handle.Free();
            if (newAcl != 0)
            {
                AppContainerNative.LocalFree(newAcl);
            }

            if (sid != 0)
            {
                AppContainerNative.LocalFree(sid);
            }

            AppContainerNative.LocalFree(descriptor);
        }
    }

    /// <summary>The <c>FN_PROGRESS</c> callback: a node that failed is added to the list the walk's args point at, and the walk goes on.</summary>
    [UnmanagedCallersOnly]
    private static unsafe void Progress(nint objectName, uint status, int* invokeSetting, nint args, int securitySet)
    {
        if (status != 0 && GCHandle.FromIntPtr(args).Target is List<(string Path, uint Error)> skipped)
        {
            skipped.Add((Marshal.PtrToStringUni(objectName) ?? "", status));
        }

        *invokeSetting = AppContainerNative.ProgressInvokeOnError;
    }

    private static bool SamePath(string a, string b) => string.Equals(Plain(a), Plain(b), StringComparison.OrdinalIgnoreCase);

    private static string Plain(string path) => (path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path[4..] : path).TrimEnd('\\');

    private const uint ErrorFileNotFound = 2;
    private const uint ErrorPathNotFound = 3;

    private static TreeResult Missing(string folder, uint error)
    {
        if (error is ErrorFileNotFound or ErrorPathNotFound)
        {
            bool driveGone = VolumeOf(folder).Missing;
            return new TreeResult(Win32("GetNamedSecurityInfo", error), !driveGone, driveGone, []);
        }

        return new TreeResult(Win32("GetNamedSecurityInfo", error), false, false, []);
    }

    private static string? SidText(nint sid)
    {
        if (!AppContainerNative.ConvertSidToStringSid(sid, out nint text))
        {
            return null;
        }

        try
        {
            return Marshal.PtrToStringUni(text);
        }
        finally
        {
            AppContainerNative.LocalFree(text);
        }
    }

    private static string Win32(string call, uint error) => string.Create(CultureInfo.InvariantCulture, $"{call} failed: {new System.ComponentModel.Win32Exception((int)error).Message}");

    private static string Hresult(string call, int result) => string.Create(CultureInfo.InvariantCulture, $"{call} failed (0x{result:X8})");

    private static string LastError(string call) => string.Create(CultureInfo.InvariantCulture, $"{call} failed (error {Marshal.GetLastPInvokeError()})");
}

/// <summary>
/// The native start arguments for one AppContainer launch (2026-11-30, the shell sandboxing plan's §4): the container's SID and its
/// capability SIDs from <see cref="ShellJobLimits"/>' network mode, laid out as a <c>SECURITY_CAPABILITIES</c> for
/// <c>PROC_THREAD_ATTRIBUTE_SECURITY_CAPABILITIES</c>; freed on dispose, after the start.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class ContainerStart : IDisposable
{
    private readonly List<nint> _owned = [];
    private nint _sid;

    private ContainerStart()
    {
    }

    /// <summary>The <c>SECURITY_CAPABILITIES</c>'s address.</summary>
    public nint Capabilities { get; private set; }

    /// <summary>The arguments for <paramref name="sidText"/> under <paramref name="network"/>; null and why when a SID couldn't be made.</summary>
    public static unsafe (ContainerStart? Start, string Error) For(string sidText, IsolationNetwork network)
    {
        var start = new ContainerStart();
        if (!AppContainerNative.ConvertStringSidToSid(sidText, out start._sid))
        {
            return (null, "ConvertStringSidToSid failed (error " + Marshal.GetLastPInvokeError().ToString(CultureInfo.InvariantCulture) + ")");
        }

        var kinds = new List<int>();
        if (IsolationNetworks.Internet(network))
        {
            kinds.Add(AppContainerNative.WinCapabilityInternetClientSid);
        }

        if (IsolationNetworks.Lan(network))
        {
            kinds.Add(AppContainerNative.WinCapabilityPrivateNetworkClientServerSid);
        }

        nint array = 0;
        if (kinds.Count > 0)
        {
            array = start.Own(sizeof(AppContainerNative.SidAndAttributes) * kinds.Count);
            for (int i = 0; i < kinds.Count; i++)
            {
                nint capability = start.Own(68);
                uint size = 68;
                if (!AppContainerNative.CreateWellKnownSid(kinds[i], 0, capability, ref size))
                {
                    start.Dispose();
                    return (null, "CreateWellKnownSid failed (error " + Marshal.GetLastPInvokeError().ToString(CultureInfo.InvariantCulture) + ")");
                }

                ((AppContainerNative.SidAndAttributes*)array)[i] = new AppContainerNative.SidAndAttributes { Sid = capability, Attributes = AppContainerNative.SeGroupEnabled };
            }
        }

        start.Capabilities = start.Own(sizeof(AppContainerNative.SecurityCapabilities));
        *(AppContainerNative.SecurityCapabilities*)start.Capabilities = new AppContainerNative.SecurityCapabilities
        {
            AppContainerSid = start._sid,
            Capabilities = array,
            CapabilityCount = (uint)kinds.Count,
        };
        return (start, "");
    }

    private unsafe nint Own(int bytes)
    {
        nint memory = Marshal.AllocHGlobal(bytes);
        new Span<byte>((void*)memory, bytes).Clear();
        _owned.Add(memory);
        return memory;
    }

    public void Dispose()
    {
        foreach (nint memory in _owned)
        {
            Marshal.FreeHGlobal(memory);
        }

        _owned.Clear();
        if (_sid != 0)
        {
            AppContainerNative.LocalFree(_sid);
            _sid = 0;
        }
    }
}

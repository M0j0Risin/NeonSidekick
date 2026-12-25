using NeonSidekick.Files;
using NeonSidekick.Settings;

namespace NeonSidekick.Shell;

/// <summary>Which isolation backend a containment wants (2026-11-30, the shell sandboxing plan), set by <see cref="ShellContainment.From"/> per system.</summary>
public enum ShellBackend
{
    /// <summary>No isolation.</summary>
    None,

    /// <summary>Windows: an AppContainer per profile, prepared (granted) before the start.</summary>
    AppContainer,

    /// <summary>macOS: <c>sandbox-exec</c> with a Seatbelt profile, a pure wrap inside <see cref="GroupChild.Start"/>; nothing prepared.</summary>
    Seatbelt,
}

/// <summary>
/// What a folder's permissions allow isolation (2026-12-01, the first hand run: <c>C:\Git</c>, put there by an administrator, inherits
/// <c>C:\</c>'s entries, so its user may write in it but can't change its permissions, and the grant failed at the first command):
/// <see cref="AppPackagesRead"/> when Windows already lets every app container read and run it (as most of Program Files does, <c>ALL APPLICATION
/// PACKAGES</c>), so no grant is needed; <see cref="CanChangePermissions"/> when this user may add an entry to it. <see cref="Known"/> is false
/// when the folder's permissions couldn't be read at all (2026-12-01, gap review 9: an unread DACL reads as closed), so the program check fails
/// open on it and Windows' own error says the rest.
/// </summary>
public sealed record ShellFolderAccess(bool AppPackagesRead, bool CanChangePermissions, bool Known = true)
{
    /// <summary>Nothing known (off Windows, or a host without the fact): no grant skipped, nothing refused ahead.</summary>
    public static readonly ShellFolderAccess Unknown = new(false, true, Known: false);
}

/// <summary>What a volume is, for isolation's judgments (2026-11-30): on the network, keeping no permissions (FAT32/exFAT), or missing (an unplugged drive).</summary>
public sealed record ShellVolume(bool Remote, bool NoPersistentAcls, bool Missing)
{
    /// <summary>An ordinary local volume that keeps permissions.</summary>
    public static readonly ShellVolume Local = new(false, false, false);
}

/// <summary>
/// The facts <see cref="ShellContainment.From"/> reads past the settings (2026-11-30, the shell sandboxing plan): the system's backends, a
/// file-exists seam (<c>/usr/bin/sandbox-exec</c>), the job limits, whether the app runs in a job, the user folder, the app's home and install
/// folder (<see cref="WriteGuard"/>'s facts, never an environment read) and a volume's kind. <see cref="Here"/> reads this machine; tests build
/// their own, so every judgment stays data.
/// </summary>
public sealed record ShellHost(
    ShellBackends Backends,
    bool Windows,
    Func<string, bool> FileExists,
    Func<bool, ShellJobLimits> Limits,
    string UserFolder,
    Func<string?> AppHome,
    Func<string?> InstallFolder,
    Func<string, ShellVolume> Volume,
    Func<string, string?>? Variable = null,
    Func<string, ShellFolderAccess>? Access = null,
    Func<string, string>? RealPath = null,
    Func<string, string?>? ReadFile = null)
{
    /// <summary>Where a Mac's Seatbelt wrapper lives.</summary>
    public const string SandboxExec = "/usr/bin/sandbox-exec";

    /// <summary>This machine; <c>Program</c> hands it the one environment reader (<see cref="Variable"/>, <c>DOCKER_HOST</c> on a Mac) at start.</summary>
    public static ShellHost Here { get; internal set; } = new(
        ShellBackends.Here,
        OperatingSystem.IsWindows(),
        File.Exists,
        ui => ShellJobLimits.Here with { UiLimits = ui && !EmbeddedLlm.ChildJob.AppInJob },
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        WriteGuard.HomeFolder,
        WriteGuard.InstallFolder,
        folder => OperatingSystem.IsWindows() ? WindowsShellContainerSystem.VolumeOf(folder) : ShellVolume.Local,
        Access: folder => OperatingSystem.IsWindows() ? WindowsShellContainerSystem.AccessOf(folder) : ShellFolderAccess.Unknown,
        RealPath: path => OperatingSystem.IsWindows() ? WorkingDirectory.FinalPath(path) : SeatbeltPaths.RealPath(path),
        ReadFile: ReadFileHere);

    /// <summary>A file's text, or null when it is missing or can't be read (2026-12-03, the review's #96: a Docker context's files).</summary>
    private static string? ReadFileHere(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}

/// <summary>
/// The police snapshot the descendant watch judges with (2026-11-30, the shell sandboxing plan's §2), taken at launch on the caller's thread so
/// the watch's thread never calls back into settings or <see cref="WorkingDirectory"/>: the forbidden list and the three guards as
/// <see cref="ShellPoliceChecks.Judge"/> gets them (a null guard skips its family), and the trusted files' guard with the command's folder as
/// its base, read for the app's home and the install folder alone.
/// </summary>
public sealed record ShellWatchPolice(
    IReadOnlyList<string> Forbidden,
    DatabaseGuard? Databases,
    ServerDatabaseGuard? Servers,
    AdminGuard? Admin,
    TrustedFilesPolice.Guard? Trusted);

/// <summary>
/// What isolation wants for one launch (2026-11-30, the shell sandboxing plan's Tier 2): the network mode, the working folder (the command's
/// folder's root: the grant is the whole working directory), the read folders, the profile folder the record and the container's id live in,
/// the app's home, and <see cref="Refusal"/>, the pure judgment's sentence when the folder can't be granted. <see cref="DeniedSockets"/> are a
/// Mac's sockets its profile refuses (Docker's, the SSH agent's); <see cref="Home"/> and <see cref="XdgConfigHome"/> your <c>HOME</c> and
/// <c>XDG_CONFIG_HOME</c> as set (2026-12-03, the review's #37: git reads its global files there), null when unset. <see cref="Hosts"/> are
/// <c>hosts</c>'s (2026-12-24; null in every other mode), <see cref="HostsProblem"/> the entry of its list that can't be read,
/// and <see cref="HostsInternet"/> whether the internet is open too (2026-12-25; false in every other mode).
/// </summary>
public sealed record ShellIsolationWant(
    IsolationNetwork Network,
    string WorkingFolder,
    IReadOnlyList<string> ReadFolders,
    string? ProfileFolder,
    string? AppHome,
    string UserFolder,
    string? Refusal,
    bool NoPersistentAcls = false,
    IReadOnlyList<string>? DeniedSockets = null,
    string GitName = "",
    string GitEmail = "",
    IReadOnlyDictionary<string, string>? ToolVariables = null,
    string? Home = null,
    string? XdgConfigHome = null,
    IReadOnlyList<IsolationHost>? Hosts = null,
    string? HostsProblem = null,
    bool HostsInternet = false);

/// <summary>
/// The containment one shell launch runs under (2026-11-30, the shell sandboxing plan): the job's caps (<see cref="Limits"/>, Windows), the
/// descendant watch's police (<see cref="Watch"/>, Windows, while <i>Shell › Police</i> is <c>detective</c>), isolation
/// (<see cref="Isolation"/>, while <i>Shell › Isolation</i> is on) and the request for the log lines. Built by the pure <see cref="From"/> at each
/// start site on its own thread; <see cref="Prepared"/> is set by <c>ShellContainer.PrepareAsync</c> for an AppContainer, never inside
/// <see cref="ShellRunner.Start"/>, which only reads it. A launch with none (tests, old call shapes) runs as before.
/// </summary>
public sealed record ShellContainment
{
    /// <summary>
    /// Whether isolation's reconcile holds (2026-12-01, the user's pick): <i>Shell policy</i> off, so no shell command can run; the grants
    /// are neither added ahead nor taken out (<see cref="ShellContainer.Loaded"/>), and the toolbar's Isolation item goes dark.
    /// </summary>
    public static bool Holds(AppSettingsData effective) => CommandPolicy.Resolve(effective) == CommandPolicyMode.Off;

    /// <summary>
    /// Whether isolated commands can run now (2026-12-03, the review's #102: <c>/claude</c> skips the project's settings then): Shell isolation on,
    /// <i>Shell policy</i> not off, and a backend here.
    /// </summary>
    public static bool InForce(AppSettingsData effective, ShellHost? host = null)
    {
        ArgumentNullException.ThrowIfNull(effective);
        return effective.ShellIsolation && !Holds(effective) && Unavailability(host ?? ShellHost.Here) is null;
    }

    /// <summary>The job's caps; null off Windows.</summary>
    public ShellJobLimits? Limits { get; init; }

    /// <summary>The watch's police; null while the watch is off.</summary>
    public ShellWatchPolice? Watch { get; init; }

    /// <summary>What isolation wants; null while it is off.</summary>
    public ShellIsolationWant? Isolation { get; init; }

    /// <summary>The command as the police saw it, for the watch's log lines.</summary>
    public CommandRequest? Request { get; init; }

    /// <summary>Which backend isolation uses here; <see cref="ShellBackend.None"/> while it is off or unavailable.</summary>
    public ShellBackend Backend { get; init; }

    /// <summary>Why isolation is wanted but can't be had here (no backend, no <c>sandbox-exec</c>, no profile folder, no app home): the start is refused, logged with this.</summary>
    public string? Unavailable { get; init; }

    /// <summary>The AppContainer's prepared result, set by <c>ShellContainer.PrepareAsync</c>; null until then and for every other backend.</summary>
    public ShellPrepared? Prepared { get; set; }

    /// <summary>Whether isolation is wanted for this launch.</summary>
    public bool Isolated => Isolation is not null || Unavailable is not null;

    /// <summary>
    /// The containment <paramref name="effective"/> asks for a command run from <paramref name="files"/>'s root (pure but for the host's facts):
    /// on Windows the job limits always, the watch while it and the police are on, and isolation while it is on, each judged here so a refusal
    /// is data before anything starts.
    /// </summary>
    public static ShellContainment From(AppSettingsData effective, CommandRequest? request, WorkingDirectory files, ShellHost? host = null)
    {
        ArgumentNullException.ThrowIfNull(effective);
        ArgumentNullException.ThrowIfNull(files);
        host ??= ShellHost.Here;
        bool isolation = effective.ShellIsolation;
        string root = files.Root;
        ShellWatchPolice? watch = null;
        if (host.Backends.HasFlag(ShellBackends.Watch) && effective.ShellPoliceWatch && effective.ShellPolice)
        {
            // Only what's in the police's jurisdiction (2026-12-04, the user's ask): the watch skips an empty list and a null guard.
            bool databases = ShellPoliceChecks.Covers(effective, PoliceJurisdiction.Databases);
            watch = new ShellWatchPolice(
                ShellPoliceChecks.Covers(effective, PoliceJurisdiction.Strings) ? [.. effective.ShellPoliceForbiddenStrings] : [],
                databases ? files.Databases?.Invoke() : null,
                databases ? files.ServerDatabases?.Invoke() : null,
                ShellPoliceChecks.Covers(effective, PoliceJurisdiction.Admin) ? files.AdminFamilies?.Invoke() : null,
                host.AppHome() is { } home ? new TrustedFilesPolice.Guard(home, root, host.InstallFolder(), root) : null);
        }

        var containment = new ShellContainment
        {
            Limits = host.Windows ? host.Limits(isolation) : null,
            Watch = watch,
            Request = request,
        };
        if (!isolation)
        {
            return containment;
        }

        if (Unavailability(host) is { } missing)
        {
            return containment with { Unavailable = missing };
        }

        string? profile = files.ProfileDirectory?.Invoke();
        string? appHome = host.AppHome();
        if (string.IsNullOrEmpty(appHome))
        {
            return containment with { Unavailable = "the app's home isn't known" };
        }

        if (host.Windows && string.IsNullOrEmpty(profile))
        {
            return containment with { Unavailable = "no profile folder for the container" };
        }

        var volume = host.Volume(root);
        string? refusal = JudgeFolder(root, host, volume);
        var network = IsolationNetworks.Resolve(effective, host.Windows);
        var (hosts, hostsProblem) = network == IsolationNetwork.Hosts ? IsolationHosts.Read(effective.ShellIsolationHosts) : (null, null);
        var want = new ShellIsolationWant(
            network,
            root,
            host.Windows ? ReadFoldersOf(effective.ShellIsolationReadFolders, host) : [],
            profile,
            appHome,
            host.UserFolder,
            refusal,
            NoPersistentAcls: host.Windows && volume.NoPersistentAcls,
            DeniedSockets: host.Windows ? null : DeniedSocketsOf(effective, host),
            GitName: effective.GitLibName ?? "",
            GitEmail: effective.GitLibEmail ?? "",
            // Both systems since 2026-12-03 (the review's #34): a Mac's own cache inside the working folder is kept too.
            ToolVariables: ToolVariablesOf(host),
            Home: Blank(host.Variable?.Invoke("HOME")),
            XdgConfigHome: Blank(host.Variable?.Invoke("XDG_CONFIG_HOME")),
            Hosts: hosts,
            HostsProblem: hostsProblem,
            HostsInternet: network == IsolationNetwork.Hosts && effective.ShellIsolationHostsInternet);
        return containment with { Isolation = want, Backend = host.Windows ? ShellBackend.AppContainer : ShellBackend.Seatbelt };
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    /// <summary>
    /// The read folders a launch may be granted (2026-12-03, the review's #41/#99): a blank or relative entry dropped first (it would resolve
    /// against the app's own current folder), then each judged as the working folder is (<see cref="FolderReason"/>, its real path too), a
    /// refused one logged and dropped (an import, a hand edit, a profile copy); the rest by their real path, the one the grant lands on. A
    /// missing folder passes here: the grant skips it with a notice.
    /// </summary>
    internal static IReadOnlyList<string> ReadFoldersOf(IEnumerable<string> saved, ShellHost host)
    {
        var folders = new List<string>();
        foreach (string read in saved ?? [])
        {
            if (string.IsNullOrWhiteSpace(read) || !Path.IsPathFullyQualified(read))
            {
                Diagnostics.DiagnosticLog.Warn(ShellKinds.Category, $"isolation: read folder '{read}' isn't a full path; skipped");
                continue;
            }

            string? reason;
            try
            {
                reason = FolderReason(read, host);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                reason = ex.Message;
            }

            if (reason is not null)
            {
                Diagnostics.DiagnosticLog.Warn(ShellKinds.Category, $"isolation: read folder {read} refused ({reason}); skipped");
                continue;
            }

            folders.Add(host.RealPath is { } real ? real(read) : read);
        }

        return folders;
    }

    /// <summary>
    /// The values you set for <see cref="IsolatedToolFolders"/>' variables (2026-12-01), read through the host's one environment reader, only
    /// those set: a full path inside the working folder is kept at the launch, anything else replaced. Both systems since 2026-12-03. Your
    /// <c>NODE_OPTIONS</c> too (later on 2026-12-03): an isolated launch on Windows adds Node's flags after it (<see cref="IsolatedNodeOptions"/>).
    /// And your <c>PYTHONPATH</c> (2026-12-09), for <c>/shell env</c>'s row: the launch puts <see cref="IsolatedPythonStartup"/>'s folder before it.
    /// </summary>
    internal static IReadOnlyDictionary<string, string> ToolVariablesOf(ShellHost host)
    {
        var set = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (host.Variable is not { } read)
        {
            return set;
        }

        foreach (string name in IsolatedToolFolders.Names.Append(IsolatedNodeOptions.Variable).Append(ChildEnvironment.PythonPathVariable))
        {
            if (read(name) is { Length: > 0 } value)
            {
                set[name] = value;
            }
        }

        return set;
    }

    /// <summary>
    /// The sockets a Mac's profile refuses by path (2026-11-30, §5): the usual <c>/var/run/docker.sock</c>, every other usual place an engine's
    /// socket is (<see cref="Docker.DockerSocket.UsualPlaces"/>: OrbStack's, Colima's, Rancher Desktop's; 2026-12-03, the review's #96), the CLI's
    /// current context's socket, <i>Docker engine pipe</i> and <c>DOCKER_HOST</c> when they name a <c>unix://</c> path or a path, and the SSH
    /// agent's (<c>SSH_AUTH_SOCK</c>, the review's #97). Pure over the host.
    /// </summary>
    internal static IReadOnlyList<string> DeniedSocketsOf(AppSettingsData effective, ShellHost host)
    {
        var sockets = new List<string> { "/var/run/docker.sock" };
        if (host.UserFolder.Length > 0)
        {
            foreach (string usual in Docker.DockerSocket.UsualPlaces)
            {
                string place = Docker.DockerSocket.Expand(usual, host.UserFolder);
                if (!sockets.Contains(place, StringComparer.Ordinal))
                {
                    sockets.Add(place);
                }
            }

            if (host.ReadFile is { } readFile
                && Docker.DockerSocket.ContextSocket(name => host.Variable?.Invoke(name), host.UserFolder, readFile) is { Path: { } context }
                && context.StartsWith('/') && !sockets.Contains(context, StringComparer.Ordinal))
            {
                sockets.Add(context);
            }
        }

        foreach (string? named in new[] { effective.DockerEnginePipe, host.Variable?.Invoke("DOCKER_HOST"), host.Variable?.Invoke("SSH_AUTH_SOCK") })
        {
            string value = (named ?? "").Trim();
            if (value.StartsWith("unix://", StringComparison.OrdinalIgnoreCase))
            {
                value = value["unix://".Length..];
            }

            if (value.StartsWith('/') && !sockets.Contains(value, StringComparer.Ordinal))
            {
                sockets.Add(value);
            }
        }

        return sockets;
    }

    /// <summary>
    /// Whether isolation could run here at all (2026-11-30, the fourth gap review): a backend on this system, and on a Mac <c>sandbox-exec</c>
    /// present. Read by <c>ShellOffered</c>, so isolation on with no backend withholds the shell tools rather than offering tools that refuse
    /// every call. True while isolation is off.
    /// </summary>
    public static bool Available(AppSettingsData effective, ShellHost? host = null)
    {
        ArgumentNullException.ThrowIfNull(effective);
        return !effective.ShellIsolation || Unavailability(host ?? ShellHost.Here) is null;
    }

    /// <summary>
    /// Whether isolation is on here with Windows' containers, which grant their entries on the user's files (2026-12-13, the user's ask): read
    /// at a run's start, so a run that starts with isolation already in force never says the grants notice (a Mac's Seatbelt grants nothing).
    /// </summary>
    public static bool GrantsHere(AppSettingsData effective, ShellHost host)
    {
        ArgumentNullException.ThrowIfNull(effective);
        ArgumentNullException.ThrowIfNull(host);
        return effective.ShellIsolation && host.Windows && host.Backends.HasFlag(ShellBackends.Isolation) && Available(effective, host);
    }

    /// <summary>Why this system has no isolation backend (none at all, or a Mac without <c>sandbox-exec</c>), else null. Pure over the host.</summary>
    internal static string? Unavailability(ShellHost host)
    {
        if (!host.Backends.HasFlag(ShellBackends.Isolation))
        {
            return "no isolation backend on this system";
        }

        return !host.Windows && !host.FileExists(ShellHost.SandboxExec) ? ShellHost.SandboxExec + " not found" : null;
    }

    /// <summary>
    /// The refusal for granting <paramref name="folder"/> to an isolated command, or null when it may be (2026-11-30, the shell sandboxing plan's
    /// §4, both systems): on the network; a drive's root; the user folder itself; a folder holding the app's home or install folder; a
    /// credential folder or one holding one; inside the app's home anywhere but a profile's <c>files</c> folder; inside the install folder.
    /// Pure but for the host's facts. <c>/cwd</c>'s notice asks it too (<see cref="FolderReason"/>).
    /// </summary>
    public static string? JudgeFolder(string folder, ShellHost host, ShellVolume? volume = null)
    {
        string? reason = FolderReason(folder, host, volume);
        return reason switch
        {
            null => null,
            ShellText.FolderNetwork => ShellText.IsolationNetworkFolder,
            _ => ShellText.IsolationFolderTooBroad(reason),
        };
    }

    /// <summary>
    /// <see cref="JudgeFolder"/>'s reason alone (one of <see cref="ShellText"/>'s <c>Folder…</c> words), or null. Judged as spelled and, when the
    /// host follows links (<see cref="ShellHost.RealPath"/>), as the folder it really is (2026-12-03, the review's #99: a junction to <c>~/.ssh</c>).
    /// </summary>
    public static string? FolderReason(string folder, ShellHost host, ShellVolume? volume = null)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(host);
        if (SpelledReason(folder, host, volume) is { } reason)
        {
            return reason;
        }

        if (host.RealPath?.Invoke(folder) is { Length: > 0 } real && !SameFolder(Trim(Path.GetFullPath(real)), Trim(Path.GetFullPath(folder))))
        {
            return SpelledReason(real, host, null);
        }

        return null;
    }

    private static string? SpelledReason(string folder, ShellHost host, ShellVolume? volume)
    {
        string full = Trim(Path.GetFullPath(folder));
        if (full.StartsWith(@"\\", StringComparison.Ordinal) || (volume ?? host.Volume(full)).Remote)
        {
            return ShellText.FolderNetwork;
        }

        if (Path.GetPathRoot(full) is { } driveRoot && SameFolder(Trim(driveRoot), full))
        {
            return ShellText.FolderDriveRoot;
        }

        if (host.UserFolder.Length > 0 && SameFolder(Trim(host.UserFolder), full))
        {
            return ShellText.FolderUserFolder;
        }

        string? home = host.AppHome();
        string? install = host.InstallFolder();
        if (Holds(full, home) || Holds(full, install))
        {
            return ShellText.FolderHoldsApp;
        }

        if (host.UserFolder.Length > 0 && CredentialFolders.Under(host.UserFolder, host.Windows).Any(credential => Holds(full, credential) || Inside(credential, full)))
        {
            return ShellText.FolderCredential;
        }

        if (!string.IsNullOrEmpty(install) && Inside(install, full))
        {
            return ShellText.FolderAppFiles;
        }

        return !string.IsNullOrEmpty(home) && Inside(home, full) && !InProfileFiles(home, full) ? ShellText.FolderAppFiles : null;
    }

    /// <summary>
    /// The read-folders editor's refusal for <paramref name="folder"/> (2026-11-30, the shell sandboxing plan), or null to add it: not an existing
    /// absolute folder; already readable (under Windows' own folders or Program Files, or on a drive that keeps no permissions); and every
    /// working-folder reason (the network, a drive's root, the user folder, the app's files, a credential folder); and on Windows a folder whose
    /// permissions this user can't change (an administrator's install outside Program Files) unless every app container may read it already, the
    /// reason naming the one command an administrator runs to open it (2026-12-01, the first hand run). Under Windows' folders or Program Files
    /// it counts as readable only when the host doesn't know or says every app container reads it (2026-12-01, the headless hand run: Node.js's
    /// installer gives <c>C:\Program Files\nodejs</c> its own permissions without <c>ALL APPLICATION PACKAGES</c>, so isolated <c>node</c> wasn't
    /// found and the editor refused the folder as already readable). Pure but for the host's facts.
    /// </summary>
    public static string? ReadFolderReason(string folder, ShellHost host, IReadOnlyList<string> systemFolders, Func<string, bool> isFolder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(systemFolders);
        ArgumentNullException.ThrowIfNull(isFolder);
        if (!Path.IsPathFullyQualified(folder) || !isFolder(folder))
        {
            return ShellText.ReadFolderNotAFolder;
        }

        string full = Trim(Path.GetFullPath(folder));
        var access = host.Windows && host.Access is { } read ? read(full) : null;
        if (systemFolders.Any(system => system.Length > 0 && Inside(system, full)) && access is not { AppPackagesRead: false })
        {
            return ShellText.ReadFolderAlreadyReadable;
        }

        var volume = host.Volume(full);
        if (volume.NoPersistentAcls && !volume.Remote)
        {
            return ShellText.ReadFolderAlreadyReadable;
        }

        if (FolderReason(full, host, volume) is { } reason)
        {
            return reason;
        }

        return access is { AppPackagesRead: false, CanChangePermissions: false } ? ShellText.ReadFolderNeedsAdmin : null;
    }

    /// <summary>Whether <paramref name="full"/> is a profile's <c>files</c> folder or under one: <c>&lt;home&gt;/profiles/&lt;name&gt;/files/…</c>.</summary>
    internal static bool InProfileFiles(string home, string full)
    {
        string relative = Path.GetRelativePath(Trim(home), full);
        var parts = relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        var comparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        return parts.Length >= 3 && string.Equals(parts[0], "profiles", comparison) && string.Equals(parts[2], "files", comparison);
    }

    /// <summary>Whether <paramref name="folder"/> is <paramref name="target"/> or above it.</summary>
    private static bool Holds(string folder, string? target) => !string.IsNullOrEmpty(target) && Inside(folder, Trim(Path.GetFullPath(target)));

    /// <summary>Whether <paramref name="path"/> is <paramref name="folder"/> or under it.</summary>
    private static bool Inside(string folder, string path) => WorkingDirectory.IsInside(Trim(Path.GetFullPath(folder)), path);

    private static bool SameFolder(string a, string b) => string.Equals(a, b, OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);

    internal static string Trim(string path) => path.Length > 3 ? path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) : path;

    /// <summary>
    /// <see cref="ShellText.IsolationShellOpen"/> when a segment of <paramref name="line"/> hands a URL or file to the Windows shell to open in
    /// its app, which no app container may (2026-12-02, the user's hand run: cmd's <c>start "" https://…</c> raised a modal "cannot access" box
    /// and waited for its OK), else null. Read as the police read a line (<see cref="CommandPrefix.Segments"/>, its tokens): cmd's <c>start</c>
    /// and PowerShell's <c>Start-Process</c>/<c>start</c>/<c>saps</c> on a URL or a document (anything but a program's <c>.exe</c>, <c>.com</c>,
    /// <c>.bat</c>, <c>.cmd</c>; a bare name runs a program), <c>Invoke-Item</c>/<c>ii</c>, <c>explorer</c> with an argument, <c>rundll32</c>
    /// through <c>url.dll</c> or <c>shell32</c>, and a URL alone as a cmd command. A text check, as the police: a line that builds its target
    /// gets past it, and then Windows still refuses. Bash is refused before this (MSYS2 can't start isolated). Pure.
    /// </summary>
    public static string? ShellOpenRefusal(string line, ShellKind shell) => ShellOpenRefusal(line, shell, 0);

    // 2026-12-03 (the review's #4/#58/#59): the program by its bare name (a path or .exe spelling no way past), cmd's carets dropped outside
    // quotes and a switch glued to the command's name cut off (start/b), and a nested shell's own line read in its own shell, as the police
    // read it (CommandPrefix.NestedScript, up to CommandPrefix.MaxDepth).
    private static string? ShellOpenRefusal(string line, ShellKind shell, int depth)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (shell == ShellKind.Bash || depth > CommandPrefix.MaxDepth)
        {
            return null;
        }

        foreach (string segment in CommandPrefix.Segments(line, shell))
        {
            if (CommandPrefix.NestedScript(segment, shell) is { Script: { } script } nested && ShellOpenRefusal(script, nested.Shell, depth + 1) is { } inner)
            {
                return inner;
            }

            var tokens = CommandPrefix.Tokens(segment, shell, out _);
            if (tokens.Count == 0)
            {
                continue;
            }

            if (shell == ShellKind.Cmd)
            {
                tokens = tokens.Select(Uncaret).ToList();
                if (GluedSwitch(tokens[0]) is { } cut)
                {
                    tokens = [tokens[0][..cut], tokens[0][cut..], .. tokens.Skip(1)];
                }
            }

            string program = CommandPrefix.Program(tokens[0]);
            program = program[(program.LastIndexOf('/') + 1)..];
            var rest = tokens.Skip(1).Select(token => token.Trim('"', '\'')).ToList();
            bool opens = program switch
            {
                "start" when shell == ShellKind.Cmd => CmdStartTarget(tokens.Skip(1).ToList()) is { } target && OpensInApp(target),
                "start" or "start-process" or "saps" when shell == ShellKind.PowerShell => StartProcessTarget(rest) is { } target && OpensInApp(target),
                "invoke-item" or "ii" when shell == ShellKind.PowerShell => rest.Count > 0,
                "explorer" => rest.Count > 0,
                "rundll32" => rest.Any(word => word.StartsWith("url.dll", StringComparison.OrdinalIgnoreCase) || word.StartsWith("shell32", StringComparison.OrdinalIgnoreCase)),
                _ => shell == ShellKind.Cmd && IsBareUrl(tokens[0].Trim('"', '\'')),
            };
            if (opens)
            {
                return ShellText.IsolationShellOpen;
            }
        }

        return null;
    }

    /// <summary>A cmd word with its carets (cmd's escape) dropped outside double quotes, as cmd reads it: <c>st^art</c> is <c>start</c>.</summary>
    private static string Uncaret(string word)
    {
        if (!word.Contains('^', StringComparison.Ordinal))
        {
            return word;
        }

        var text = new System.Text.StringBuilder(word.Length);
        bool quoted = false;
        for (int i = 0; i < word.Length; i++)
        {
            char c = word[i];
            if (c == '"')
            {
                quoted = !quoted;
            }
            else if (c == '^' && !quoted)
            {
                if (i + 1 < word.Length)
                {
                    text.Append(word[++i]);
                }

                continue;
            }

            text.Append(c);
        }

        return text.ToString();
    }

    /// <summary>Where a <c>/switch</c> glued to a cmd command's bare name starts (<c>start/b</c>, <c>explorer/e,…</c>); null for none or a path.</summary>
    private static int? GluedSwitch(string word)
    {
        int slash = word.IndexOf('/', StringComparison.Ordinal);
        return slash > 0 && word[..slash].All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-') ? slash : null;
    }

    /// <summary>
    /// cmd's <c>start</c> target from its raw words: past its <c>/x</c> options (and the value after <c>/D</c>, <c>/node</c> and <c>/affinity</c>)
    /// and the title (the first quoted word), the next word, unquoted; null for none.
    /// </summary>
    private static string? CmdStartTarget(IReadOnlyList<string> words)
    {
        bool titled = false;
        for (int i = 0; i < words.Count; i++)
        {
            string word = words[i];
            if (word.StartsWith('/'))
            {
                if (word.Equals("/d", StringComparison.OrdinalIgnoreCase) || word.Equals("/node", StringComparison.OrdinalIgnoreCase)
                    || word.Equals("/affinity", StringComparison.OrdinalIgnoreCase))
                {
                    i++;   // the option's value
                }

                continue;
            }

            if (!titled && word.StartsWith('"'))
            {
                titled = true;   // start's first quoted word is the window's title
                continue;
            }

            string target = word.Trim('"');
            return target.Length == 0 ? null : target;
        }

        return null;
    }

    // Start-Process' switches that take no value (each a prefix PowerShell accepts, or an alias).
    private static readonly string[] StartProcessSwitches = ["wait", "nonewwindow", "passthru", "usenewenvironment", "loaduserprofile"];

    /// <summary>
    /// <c>Start-Process</c>'s file: <c>-FilePath</c>'s value (or <c>-Path</c>, <c>-PSPath</c>, a prefix of either; glued as <c>-FilePath:x</c> too),
    /// else the first word that isn't a parameter or a parameter's value. Null for none.
    /// </summary>
    private static string? StartProcessTarget(IReadOnlyList<string> words)
    {
        for (int i = 0; i < words.Count; i++)
        {
            string word = words[i];
            if (!word.StartsWith('-'))
            {
                return word;
            }

            string name = word.TrimStart('-').ToLowerInvariant();
            string? glued = null;
            int colon = name.IndexOf(':', StringComparison.Ordinal);
            if (colon >= 0)
            {
                glued = word[(word.IndexOf(':', StringComparison.Ordinal) + 1)..];
                name = name[..colon];
            }

            bool file = name.Length > 0 && ("filepath".StartsWith(name, StringComparison.Ordinal) || name is "path" or "pspath");
            if (file)
            {
                return glued is { Length: > 0 } ? glued.Trim('"', '\'') : i + 1 < words.Count ? words[i + 1] : null;
            }

            bool isSwitch = name.Length > 0 && (name is "lup" or "nnw" || StartProcessSwitches.Any(known => known.StartsWith(name, StringComparison.Ordinal)));
            if (!isSwitch && glued is null)
            {
                i++;   // a parameter with a value: its value isn't the file
            }
        }

        return null;
    }

    /// <summary>Whether <paramref name="target"/> opens in an app rather than running as a program: a URL, or a file whose extension isn't a program's.</summary>
    private static bool OpensInApp(string target)
    {
        if (IsUrl(target))
        {
            return true;
        }

        string extension = Path.GetExtension(target.TrimEnd('\\', '/'));
        return extension.Length > 1 && !(extension.Equals(".exe", StringComparison.OrdinalIgnoreCase) || extension.Equals(".com", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".bat", StringComparison.OrdinalIgnoreCase) || extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A URL: a scheme of two or more letters and a colon (<c>https:</c>, <c>mailto:</c>, <c>ms-settings:</c>), never a drive (<c>C:</c>).</summary>
    private static bool IsUrl(string word)
    {
        int colon = word.IndexOf(':', StringComparison.Ordinal);
        return colon >= 2 && char.IsAsciiLetter(word[0]) && word[..colon].All(c => char.IsAsciiLetterOrDigit(c) || c is '+' or '-' or '.');
    }

    // The schemes a bare cmd word opens without "//" (2026-12-03, the review's #58); any ms-… too.
    private static readonly string[] BareSchemes = ["mailto", "tel", "callto", "sms", "magnet", "news"];

    /// <summary>
    /// A URL standing alone as a cmd command (2026-12-03, the review's #58): <see cref="IsUrl"/> with <c>://</c> after the scheme, or a scheme on a
    /// short list that needs none (<c>mailto:</c>, <c>ms-settings:</c>), so cmd's <c>echo:</c>, <c>goto:</c> and <c>call:</c> forms still run.
    /// </summary>
    private static bool IsBareUrl(string word)
    {
        if (!IsUrl(word))
        {
            return false;
        }

        int colon = word.IndexOf(':', StringComparison.Ordinal);
        string scheme = word[..colon];
        return word.AsSpan(colon).StartsWith("://", StringComparison.Ordinal)
            || BareSchemes.Contains(scheme, StringComparer.OrdinalIgnoreCase)
            || scheme.StartsWith("ms-", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The refusal for running <paramref name="executable"/> isolated on Windows (2026-11-30, the shell sandboxing plan's §4), or null: a Store
    /// app's execution alias (under a <c>WindowsApps</c> folder) can't be granted; a program outside Windows' own folders and Program Files
    /// (which grant <c>ALL APPLICATION PACKAGES</c> read), the working folder and every read folder is refused naming its folder, rather than
    /// failing as a bare access-denied start. An MSYS2 or Cygwin program (Git Bash and its tools) is refused ahead of the folder check (2026-12-01,
    /// the second hand run, then a probe in a throwaway container: every one exits 0xC0000142 at its runtime's start, even <c>ls --version</c>,
    /// with its folder readable, while Git's native <c>git.exe</c> runs), since adding its folder wouldn't help. A program reachable only through
    /// Program Files (<paramref name="programFiles"/>) whose folder <paramref name="access"/> knows no app container may read (2026-12-01, the
    /// headless hand run: Node.js's installer gives <c>C:\Program Files\nodejs</c> its own permissions) is refused with the administrator's
    /// command; never asked for a program under Windows' own folder (the shell itself lives in System32), and an unread folder fails open.
    /// Pure over <paramref name="exists"/> and <paramref name="access"/>.
    /// </summary>
    public static string? ProgramRefusal(string executable, ShellIsolationWant want, IReadOnlyList<string> systemFolders, Func<string, bool>? exists = null,
        Func<string, ShellFolderAccess>? access = null, IReadOnlyList<string>? programFiles = null)
    {
        ArgumentNullException.ThrowIfNull(executable);
        ArgumentNullException.ThrowIfNull(want);
        ArgumentNullException.ThrowIfNull(systemFolders);
        exists ??= File.Exists;
        string full = Path.GetFullPath(executable);
        string? folder = Path.GetDirectoryName(full);
        if (folder is null)
        {
            return null;
        }

        if (full.Split(Path.DirectorySeparatorChar).Any(part => string.Equals(part, "WindowsApps", StringComparison.OrdinalIgnoreCase)))
        {
            return ShellText.IsolationStoreApp(Path.GetFileNameWithoutExtension(full));
        }

        if (OnMsys(full, folder, exists))
        {
            return ShellText.IsolationMsys(Path.GetFileNameWithoutExtension(full));
        }

        static bool Under(string? allowed, string path) => !string.IsNullOrEmpty(allowed) && WorkingDirectory.IsInside(Trim(Path.GetFullPath(allowed)), path);
        bool reachable = systemFolders.Concat([want.WorkingFolder]).Concat(want.ReadFolders).Any(allowed => Under(allowed, full));
        if (!reachable)
        {
            return ShellText.IsolationNeedsFolder(folder);
        }

        // Reachable only through Program Files: its folder may have its own permissions (Node.js's), which the access fact reads.
        if (access is not null && programFiles is not null && programFiles.Any(allowed => Under(allowed, full))
            && !systemFolders.Except(programFiles).Concat([want.WorkingFolder]).Concat(want.ReadFolders).Any(allowed => Under(allowed, full))
            && access(folder) is { Known: true, AppPackagesRead: false })
        {
            return ShellText.IsolationReadFolderNeedsAdmin(folder);
        }

        return null;
    }

    /// <summary>
    /// Whether <paramref name="program"/> in <paramref name="folder"/> runs on MSYS2's or Cygwin's runtime: the runtime's DLL beside it
    /// (<c>usr\bin</c>), or, for Git's <c>bin\bash.exe</c> and <c>bin\sh.exe</c> launchers, which start <c>usr\bin</c>'s, beside that. Only those
    /// two names: Git's <c>bin\git.exe</c> and <c>cmd\git.exe</c> sit just as near <c>usr\bin</c> and are native.
    /// </summary>
    private static bool OnMsys(string program, string folder, Func<string, bool> exists)
    {
        static bool Runtime(string dir, Func<string, bool> exists) => exists(Path.Combine(dir, "msys-2.0.dll")) || exists(Path.Combine(dir, "cygwin1.dll"));
        if (Runtime(folder, exists))
        {
            return true;
        }

        string name = Path.GetFileNameWithoutExtension(program);
        bool launcher = string.Equals(name, "bash", StringComparison.OrdinalIgnoreCase) || string.Equals(name, "sh", StringComparison.OrdinalIgnoreCase);
        return launcher && Path.GetDirectoryName(folder) is { } parent && Runtime(Path.Combine(parent, "usr", "bin"), exists);
    }

    /// <summary>
    /// Where an isolated command runs instead of <paramref name="executable"/> (2026-12-01, the user's first hand test: every <c>/cmd</c> line was
    /// refused): the Store's <c>pwsh.exe</c>, an execution alias under <c>WindowsApps</c> that a container can't run, gives way to Windows
    /// PowerShell 5.1 at <paramref name="windowsPowerShell"/> when that is there, as the shell picker's "pwsh when installed, else Windows
    /// PowerShell 5.1" promises; anything else, or no 5.1, is null and <see cref="ProgramRefusal"/> refuses as before. Pure over the seam.
    /// </summary>
    public static string? StoreFallback(string executable, string windowsPowerShell, Func<string, bool> exists)
    {
        ArgumentNullException.ThrowIfNull(executable);
        ArgumentNullException.ThrowIfNull(windowsPowerShell);
        ArgumentNullException.ThrowIfNull(exists);
        bool storeAlias = executable.Split('\\', '/').Any(part => string.Equals(part, "WindowsApps", StringComparison.OrdinalIgnoreCase));
        bool pwsh = string.Equals(Path.GetFileName(executable.Replace('\\', '/').Split('/')[^1]), "pwsh.exe", StringComparison.OrdinalIgnoreCase);
        return storeAlias && pwsh && exists(windowsPowerShell) ? windowsPowerShell : null;
    }

    /// <summary>Windows PowerShell 5.1, which every Windows has under System32.</summary>
    public static string WindowsPowerShellPath() => Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");

    /// <summary>
    /// Windows' own folder and Program Files (both views): most programs there are readable by every AppContainer, but a folder an installer gave
    /// its own permissions isn't (<see cref="ProgramFilesFolders"/>).
    /// </summary>
    public static IReadOnlyList<string> SystemFolders() =>
    [
        .. new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
        }.Where(folder => folder.Length > 0),
    ];

    /// <summary>Program Files (both views), the part of <see cref="SystemFolders"/> whose programs' folders <see cref="ProgramRefusal"/> reads (2026-12-01, gap review 9).</summary>
    public static IReadOnlyList<string> ProgramFilesFolders() =>
    [
        .. new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
        }.Where(folder => folder.Length > 0),
    ];
}

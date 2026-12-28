using NeonSidekick.App;
using NeonSidekick.Files;
using NeonSidekick.Help;
using NeonSidekick.Settings;
using NeonSidekick.Shell;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// What a launch's containment says, as data (2026-11-30, the shell sandboxing plan): <see cref="ShellContainment.From"/> per settings and
/// system over a fake <see cref="ShellHost"/>, the folder judgments both systems refuse, the Mac's Docker sockets, and the rows, lines and
/// variables each system shows (<see cref="ToolsText.ShownFields(int, bool)"/>, <see cref="ToolsMenu.WatchLine"/>, <see cref="HelpStartup.Variables"/>).
/// </summary>
public sealed class ShellContainmentTests : IDisposable
{
    private readonly string _base = Path.Combine(Path.GetTempPath(), "neon-containment-" + Guid.NewGuid().ToString("N"));
    private readonly string _user;
    private readonly string _home;
    private readonly string _profile;

    public ShellContainmentTests()
    {
        _user = Path.Combine(_base, "user");
        _home = Path.Combine(_user, ".neonsidekick");
        _profile = Path.Combine(_home, "profiles", "p");
    }

    public void Dispose() => WorkingDirectory.DeleteDirectoryQuietly(_base);

    private ShellHost Host(bool windows, ShellBackends? backends = null, bool sandboxExec = true, Func<string, string?>? variable = null, Func<string, ShellFolderAccess>? access = null) => new(
        backends ?? ShellBackends.For(windows),
        windows,
        path => sandboxExec || path != ShellHost.SandboxExec,
        ui => ShellJobLimits.For(16L << 30, ui),
        _user,
        () => _home,
        () => Path.Combine(_base, "install"),
        _ => ShellVolume.Local,
        variable,
        access);

    private WorkingDirectory Files(string root, string? profile = null)
    {
        var files = new WorkingDirectory(() => root, TimeProvider.System);
        files.ProfileDirectory = () => profile ?? _profile;
        return files;
    }

    private static AppSettingsData Settings(bool isolation = false, bool watch = false, bool police = true) =>
        new() { ShellIsolation = isolation, ShellPoliceWatch = watch, ShellPolice = police, ShellPoliceForbiddenStrings = ["canary"] };

    /// <summary>
    /// Whether a run that starts now stays quiet about the grants (2026-12-13, the user's ask): only isolation on with Windows' containers,
    /// which grant entries on the user's files; never a Mac's Seatbelt, a system with no backend, or isolation off.
    /// </summary>
    [Fact]
    public void GrantsHere_OnlyWindowsIsolationOn_WithItsBackend()
    {
        Assert.True(ShellContainment.GrantsHere(Settings(isolation: true), Host(windows: true)));
        Assert.False(ShellContainment.GrantsHere(Settings(isolation: false), Host(windows: true)));
        Assert.False(ShellContainment.GrantsHere(Settings(isolation: true), Host(windows: false)));
        Assert.False(ShellContainment.GrantsHere(Settings(isolation: true), Host(windows: true, backends: ShellBackends.None)));
    }

    [Fact]
    public void IsolationOff_HasTheLimitsOnWindows_AndNoBackend()
    {
        var windows = ShellContainment.From(Settings(), null, Files(_base), Host(windows: true));
        Assert.NotNull(windows.Limits);
        Assert.False(windows.Limits!.UiLimits);
        Assert.Null(windows.Isolation);
        Assert.Equal(ShellBackend.None, windows.Backend);
        Assert.False(windows.Isolated);

        var mac = ShellContainment.From(Settings(), null, Files(_base), Host(windows: false));
        Assert.Null(mac.Limits);
    }

    [Fact]
    public void TheWatch_NeedsItsSwitch_ThePolice_AndAWindowsBackend()
    {
        var on = ShellContainment.From(Settings(watch: true), null, Files(_base), Host(windows: true));
        Assert.Equal(["canary"], on.Watch!.Forbidden);
        Assert.Null(ShellContainment.From(Settings(watch: true, police: false), null, Files(_base), Host(windows: true)).Watch);
        Assert.Null(ShellContainment.From(Settings(watch: false), null, Files(_base), Host(windows: true)).Watch);
        Assert.Null(ShellContainment.From(Settings(watch: true), null, Files(_base), Host(windows: false)).Watch);
    }

    /// <summary>
    /// The watch's snapshot holds only what's in the police's jurisdiction (2026-12-04, the user's ask): Strings off empties the list, Databases
    /// off nulls both database guards, Admin off the admin guard; the trusted files stay.
    /// </summary>
    [Fact]
    public void TheWatch_HoldsOnlyThePolicesJurisdiction()
    {
        var files = Files(_base);
        files.Databases = () => DatabaseGuard.ByExtension;
        files.ServerDatabases = () => new ServerDatabaseGuard([new("PostgreSQL", "postgres_query", "postgres_execute", ServerDatabasePolice.PostgresWords, ["pg01"])]);
        files.AdminFamilies = () => new AdminGuard(true, true, true);

        var all = ShellContainment.From(Settings(watch: true), null, files, Host(windows: true)).Watch!;
        Assert.Equal(["canary"], all.Forbidden);
        Assert.NotNull(all.Databases);
        Assert.NotNull(all.Servers);
        Assert.NotNull(all.Admin);

        var strings = Settings(watch: true);
        strings.ShellPoliceStrings = false;
        var noStrings = ShellContainment.From(strings, null, files, Host(windows: true)).Watch!;
        Assert.Empty(noStrings.Forbidden);
        Assert.NotNull(noStrings.Databases);

        var databases = Settings(watch: true);
        databases.ShellPoliceDatabases = false;
        var noDatabases = ShellContainment.From(databases, null, files, Host(windows: true)).Watch!;
        Assert.Null(noDatabases.Databases);
        Assert.Null(noDatabases.Servers);
        Assert.NotNull(noDatabases.Admin);
        Assert.Equal(["canary"], noDatabases.Forbidden);

        var admin = Settings(watch: true);
        admin.ShellPoliceAdmin = false;
        var noAdmin = ShellContainment.From(admin, null, files, Host(windows: true)).Watch!;
        Assert.Null(noAdmin.Admin);
        Assert.NotNull(noAdmin.Databases);
    }

    [Fact]
    public void IsolationOn_InTheProfilesFiles_IsAnAppContainer_WithTheUiLimitsAsked()
    {
        string root = Path.Combine(_profile, "files");
        var containment = ShellContainment.From(Settings(isolation: true), null, Files(root), Host(windows: true));
        Assert.Equal(ShellBackend.AppContainer, containment.Backend);
        Assert.Null(containment.Isolation!.Refusal);
        Assert.Equal(IsolationNetwork.None, containment.Isolation.Network);
        Assert.Equal(_profile, containment.Isolation.ProfileFolder);
        Assert.True(containment.Limits!.UiLimits);
        Assert.Null(containment.Isolation.DeniedSockets);
        Assert.Null(containment.Prepared);
    }

    [Fact]
    public void TheAppsOwnFiles_TheUserFolder_ACredentialFolder_AndARoot_AreRefused()
    {
        var host = Host(windows: true);
        string? Refusal(string root) => ShellContainment.From(Settings(isolation: true), null, Files(root), host).Isolation!.Refusal;

        Assert.Equal(ShellText.IsolationFolderTooBroad(ShellText.FolderAppFiles), Refusal(Path.Combine(_home, "configs")));
        Assert.Equal(ShellText.IsolationFolderTooBroad(ShellText.FolderAppFiles), Refusal(_profile));
        Assert.Equal(ShellText.IsolationFolderTooBroad(ShellText.FolderHoldsApp), Refusal(_base));
        Assert.Equal(ShellText.IsolationFolderTooBroad(ShellText.FolderUserFolder), Refusal(_user));
        Assert.Equal(ShellText.IsolationFolderTooBroad(ShellText.FolderCredential), Refusal(Path.Combine(_user, ".ssh")));
        Assert.Equal(ShellText.IsolationFolderTooBroad(ShellText.FolderCredential), Refusal(Path.Combine(_user, ".aws", "x")));
        Assert.Equal(ShellText.IsolationFolderTooBroad(ShellText.FolderDriveRoot), Refusal(Path.GetPathRoot(_base)!));
        Assert.Null(Refusal(Path.Combine(_profile, "files", "x")));
        Assert.Null(Refusal(Path.Combine(_user, "repo")));
    }

    [Fact]
    public void ANetworkFolder_IsRefused_AsSuch()
    {
        var host = Host(windows: true) with { Volume = _ => new ShellVolume(Remote: true, false, false) };
        Assert.Equal(ShellText.IsolationNetworkFolder, ShellContainment.JudgeFolder(Path.Combine(_user, "repo"), host));
        Assert.Equal(ShellText.FolderNetwork, ShellContainment.FolderReason(Path.Combine(_user, "repo"), host));
    }

    [Fact]
    public void NoBackend_NoSandboxExec_OrNoProfileFolder_IsUnavailable_NeverUnisolated()
    {
        string root = Path.Combine(_user, "repo");
        var none = ShellContainment.From(Settings(isolation: true), null, Files(root), Host(windows: false, backends: ShellBackends.None));
        Assert.NotNull(none.Unavailable);
        Assert.True(none.Isolated);
        Assert.Equal(ShellBackend.None, none.Backend);

        var noSandbox = ShellContainment.From(Settings(isolation: true), null, Files(root), Host(windows: false, sandboxExec: false));
        Assert.Contains(ShellHost.SandboxExec, noSandbox.Unavailable, StringComparison.Ordinal);
        Assert.False(ShellContainment.Available(Settings(isolation: true), Host(windows: false, sandboxExec: false)));
        Assert.True(ShellContainment.Available(Settings(isolation: false), Host(windows: false, sandboxExec: false)));

        var files = new WorkingDirectory(() => root, TimeProvider.System);   // no profile folder delegate
        Assert.NotNull(ShellContainment.From(Settings(isolation: true), null, files, Host(windows: true)).Unavailable);
    }

    [Fact]
    public void AMac_IsSeatbelt_WithNoReadFolders_AndItsDeniedSockets()
    {
        var settings = Settings(isolation: true);
        settings.ShellIsolationReadFolders = [_base];
        settings.DockerEnginePipe = "unix:///opt/docker.sock";
        var host = Host(windows: false, variable: name => name switch
        {
            "DOCKER_HOST" => "unix:///run/user/docker.sock",
            "SSH_AUTH_SOCK" => "/private/tmp/com.apple.launchd.abc/Listeners",
            _ => null,
        });
        var containment = ShellContainment.From(settings, null, Files(Path.Combine(_user, "repo")), host);
        Assert.Equal(ShellBackend.Seatbelt, containment.Backend);
        Assert.Empty(containment.Isolation!.ReadFolders);
        // Every usual place an engine's socket is (2026-12-03, the review's #96) and the SSH agent's (#97).
        Assert.Equal(
            [
                "/var/run/docker.sock",
                .. NeonSidekick.Docker.DockerSocket.UsualPlaces.Select(place => NeonSidekick.Docker.DockerSocket.Expand(place, _user)).Where(place => place != "/var/run/docker.sock"),
                "/opt/docker.sock", "/run/user/docker.sock", "/private/tmp/com.apple.launchd.abc/Listeners",
            ],
            containment.Isolation.DeniedSockets);
    }

    /// <summary>The Docker CLI's current context names its socket (2026-12-03, the review's #96): read through the host's file reader.</summary>
    [Fact]
    public void AMac_DeniesTheDockerContextsSocket()
    {
        string config = _user.TrimEnd('/') + "/.docker";
        string hash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("lima")));
        var files = new Dictionary<string, string>
        {
            [config + "/config.json"] = "{\"currentContext\":\"lima\"}",
            [config + "/contexts/meta/" + hash + "/meta.json"] = "{\"Endpoints\":{\"docker\":{\"Host\":\"unix:///Users/a/.lima/docker.sock\"}}}",
        };
        var host = Host(windows: false) with { ReadFile = path => files.TryGetValue(path, out string? text) ? text : null };

        var containment = ShellContainment.From(Settings(isolation: true), null, Files(Path.Combine(_user, "repo")), host);

        Assert.Contains("/Users/a/.lima/docker.sock", containment.Isolation!.DeniedSockets!);
    }

    [Fact]
    public void ARefusedFolder_IsRefusedAtTheStart_OnBothSystems()
    {
        foreach (bool windows in new[] { true, false })
        {
            var containment = ShellContainment.From(Settings(isolation: true), null, Files(_user), Host(windows));
            var launch = new ProcessLaunch("x", ["y"], null, _user, "x", ShellKinds.Category, Containment: containment);
            var ex = Assert.Throws<ShellStartException>(() => ShellRunner.CheckContainment(launch));
            Assert.Equal(ShellText.IsolationFolderTooBroad(ShellText.FolderUserFolder), ex.Message);
        }
    }

    /// <summary>
    /// The Store's pwsh under isolation (2026-12-01, the user's first hand test refused every <c>/cmd</c> line): Windows PowerShell 5.1 runs
    /// instead when it's there; without it, or for any other Store app, the refusal stands. A pwsh from its own installer is left alone.
    /// </summary>
    [Fact]
    public void TheStoresPwsh_GivesWayToWindowsPowerShell_WhenItIsThere()
    {
        const string store = @"C:\Users\a\AppData\Local\Microsoft\WindowsApps\pwsh.exe";
        const string desktop = @"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe";
        Assert.Equal(desktop, ShellContainment.StoreFallback(store, desktop, _ => true));
        Assert.Equal(desktop, ShellContainment.StoreFallback(@"C:\Users\a\AppData\Local\Microsoft\WindowsApps\PWSH.EXE", desktop, _ => true));
        Assert.Null(ShellContainment.StoreFallback(store, desktop, _ => false));   // no 5.1: refused as before
        Assert.Null(ShellContainment.StoreFallback(@"C:\Users\a\AppData\Local\Microsoft\WindowsApps\python.exe", desktop, _ => true));
        Assert.Null(ShellContainment.StoreFallback(@"C:\Program Files\PowerShell\7\pwsh.exe", desktop, _ => true));
    }

    /// <summary>The fallback at the start (2026-12-01): a prepared container's launch moves off the Store's pwsh, its arguments kept.</summary>
    [WindowsFact]
    public void APreparedLaunch_OnTheStoresPwsh_StartsWindowsPowerShell()
    {
        string root = Path.Combine(_profile, "files");
        var containment = ShellContainment.From(Settings(isolation: true), null, Files(root), Host(windows: true));
        containment.Prepared = new ShellPrepared("id", "S-1-15-2-1", Path.Combine(_profile, "container"), IsolationNetwork.Internet);
        string store = Path.Combine(Path.GetTempPath(), "WindowsApps", "pwsh.exe");
        var launch = new ProcessLaunch(store, ["-NoProfile", "-Command", "dir"], null, root, "dir", ShellKinds.Category, Containment: containment);

        var started = ShellRunner.CheckContainment(launch, _ => true);
        Assert.Equal(ShellContainment.WindowsPowerShellPath(), started.Executable);
        Assert.Equal(["-NoProfile", "-Command", "dir"], started.ArgumentList);

        var ex = Assert.Throws<ShellStartException>(() => ShellRunner.CheckContainment(launch, _ => false));
        Assert.Equal(ShellText.IsolationStoreApp("pwsh"), ex.Message);
    }

    /// <summary>
    /// What the model is told while isolation is on (fifth gap review, pass 18; 2026-12-01): the sentence, the network clause per system, and on
    /// Windows what a container can't do whatever is granted (cmd's dir, vol and tree, and ping), with what works instead.
    /// </summary>
    [Fact]
    public void TheModelsSentence_NamesTheNetwork_AndWindowsLimits()
    {
        Assert.Equal(" " + ShellText.IsolatedSentence + " It has no network access." + ShellText.IsolatedLimitsSentence, ShellText.IsolatedDescription(true, IsolationNetwork.None));
        Assert.Equal(" " + ShellText.IsolatedSentence + " It can reach the internet but not a local network Windows marks Private." + ShellText.IsolatedLimitsSentence, ShellText.IsolatedDescription(true, IsolationNetwork.Internet));
        Assert.Equal(" " + ShellText.IsolatedSentence + " It can reach a local network Windows marks Private, but not the internet." + ShellText.IsolatedLimitsSentence, ShellText.IsolatedDescription(true, IsolationNetwork.Lan));
        Assert.Equal(" " + ShellText.IsolatedSentence + ShellText.IsolatedLimitsSentence, ShellText.IsolatedDescription(true, IsolationNetwork.Both));
        Assert.Equal(" " + ShellText.IsolatedSentenceMac + " It has no network access.", ShellText.IsolatedDescription(false, IsolationNetwork.None));
        Assert.Equal(" " + ShellText.IsolatedSentenceMac, ShellText.IsolatedDescription(false, IsolationNetwork.Internet));   // SBPL can't split the rest
        // hosts (2026-12-24): what it opens, never the notes; the first 20, then how many more; nothing listed or a list that can't be read is no network.
        var two = IsolationHosts.Read(["192.168.1.20:5432 Postgres on the NAS", "192.168.1.0/24:631"]).Hosts;
        Assert.Equal(" On the network it can reach only 192.168.1.20:5432, 192.168.1.0/24:631 (a port is TCP).", ShellText.IsolatedNetworkClause(IsolationNetwork.Hosts, true, two));
        var many = IsolationHosts.Read(Enumerable.Range(1, 23).Select(i => "10.0.0." + i)).Hosts;
        Assert.EndsWith(", 10.0.0.20 and 3 more (a port is TCP).", ShellText.IsolatedNetworkClause(IsolationNetwork.Hosts, true, many), StringComparison.Ordinal);
        Assert.Equal(" It has no network access.", ShellText.IsolatedNetworkClause(IsolationNetwork.Hosts, true, []));
        // Beyond this list (2026-12-25): the internet first; alone it reads as that mode's.
        Assert.Equal(" It can reach the internet, but on the local network only 192.168.1.20:5432, 192.168.1.0/24:631 (a port is TCP).",
            ShellText.IsolatedNetworkClause(IsolationNetwork.Hosts, true, two, internet: true));
        Assert.Equal(ShellText.IsolatedNetworkClause(IsolationNetwork.Internet, true), ShellText.IsolatedNetworkClause(IsolationNetwork.Hosts, true, [], internet: true));
        Assert.Equal(" It has no network access.", ShellText.IsolatedNetworkClause(IsolationNetwork.Hosts, false, two, internet: true));
        Assert.Equal(" It has no network access.", ShellText.IsolatedNetworkClause(IsolationNetwork.Hosts, true));
        Assert.Equal(" It has no network access.", ShellText.IsolatedNetworkClause(IsolationNetwork.Hosts, false, two));
        Assert.Contains("Get-ChildItem", ShellText.IsolatedLimitsSentence, StringComparison.Ordinal);
        Assert.Contains("Test-NetConnection", ShellText.IsolatedLimitsSentence, StringComparison.Ordinal);   // WMI is closed to a container (2026-12-01, the hand run)
        Assert.Contains("Git Bash", ShellText.IsolatedLimitsSentence, StringComparison.Ordinal);   // MSYS2 doesn't start in one (the second hand run)
        Assert.Contains("Work:\\", ShellText.IsolatedLimitsSentence, StringComparison.Ordinal);   // Windows PowerShell's location line (gap review 9)
        Assert.Contains("-LiteralPath (Convert-Path x)", ShellText.IsolatedLimitsSentence, StringComparison.Ordinal);   // Remove/Move/Rename-Item through Work: (2026-12-09)
    }

    /// <summary>
    /// A program reachable only through Program Files whose folder no app container may read (2026-12-01, the headless hand run: Node.js's own
    /// permissions): refused with the administrator's command; open, unread (fails open) or reached another way, not; never asked under Windows' folder.
    /// </summary>
    [Fact]
    public void AProgramInAClosedProgramFilesFolder_GetsTheAdministratorsCommand()
    {
        string windowsFolder = Path.Combine(_base, "Windows");
        string programFiles = Path.Combine(_base, "Program Files");
        string node = Path.Combine(programFiles, "nodejs");
        var want = new ShellIsolationWant(IsolationNetwork.Internet, Path.Combine(_profile, "files"), [], null, null, "", null);
        var asked = new List<string>();
        string? Judge(string exe, ShellFolderAccess access, ShellIsolationWant? with = null) => ShellContainment.ProgramRefusal(exe, with ?? want, [windowsFolder, programFiles], _ => false,
            folder => { asked.Add(folder); return access; }, [programFiles]);

        Assert.Equal(ShellText.IsolationReadFolderNeedsAdmin(node), Judge(Path.Combine(node, "node.exe"), new ShellFolderAccess(false, false)));
        Assert.Null(Judge(Path.Combine(node, "node.exe"), new ShellFolderAccess(true, false)));
        Assert.Null(Judge(Path.Combine(node, "node.exe"), new ShellFolderAccess(false, false, Known: false)));   // an unread DACL fails open
        Assert.Null(Judge(Path.Combine(node, "node.exe"), new ShellFolderAccess(false, false), want with { ReadFolders = [node] }));   // a read folder reaches it
        asked.Clear();
        Assert.Null(Judge(Path.Combine(windowsFolder, "System32", "cmd.exe"), new ShellFolderAccess(false, false)));
        Assert.Empty(asked);
        Assert.Null(ShellContainment.ProgramRefusal(Path.Combine(node, "node.exe"), want, [windowsFolder, programFiles], _ => false));   // no access fact: as before
        Assert.False(ShellFolderAccess.Unknown.Known);
    }

    /// <summary>
    /// The values you set for the isolated tool folders' variables (2026-12-01): snapshotted from the host's reader, only those set,
    /// on both systems since 2026-12-03 (the review's #34).
    /// </summary>
    [Fact]
    public void From_SnapshotsTheToolVariablesYouSet_OnBothSystems()
    {
        string root = Path.Combine(_profile, "files");
        string? Variable(string name) => name switch
        {
            "NUGET_PACKAGES" => Path.Combine(root, "pkgs"),
            "PIP_CACHE_DIR" => "",
            _ => null,
        };

        var windows = ShellContainment.From(Settings(isolation: true), null, Files(root), Host(windows: true, variable: Variable));
        var set = Assert.IsAssignableFrom<IReadOnlyDictionary<string, string>>(windows.Isolation!.ToolVariables);
        Assert.Equal(Path.Combine(root, "pkgs"), Assert.Single(set).Value);
        Assert.Equal("NUGET_PACKAGES", Assert.Single(set).Key);

        // A Mac's too since 2026-12-03 (the review's #34): its own cache inside the working folder is kept as on Windows.
        var mac = ShellContainment.From(Settings(isolation: true), null, Files(root), Host(windows: false, variable: Variable));
        Assert.Equal(set, mac.Isolation!.ToolVariables);
    }

    /// <summary>
    /// Git Bash and its MSYS2 tools under isolation (2026-12-01, the second hand run: every one exits 0xC0000142 in the container): refused by
    /// name ahead of the folder check, whether its folder is readable or not; Git's native git.exe in <c>cmd</c> and <c>bin</c> isn't, nor a
    /// bash elsewhere with no runtime beside it.
    /// </summary>
    [WindowsFact]
    public void AnMsysProgram_IsRefusedByName_GitItselfIsNot()
    {
        const string git = @"C:\Git";
        var want = new ShellIsolationWant(IsolationNetwork.Internet, Path.Combine(_profile, "files"), [git], null, null, "", null);
        bool Exists(string path) => string.Equals(path, @"C:\Git\usr\bin\msys-2.0.dll", StringComparison.OrdinalIgnoreCase)
            || string.Equals(path, @"C:\cygwin64\bin\cygwin1.dll", StringComparison.OrdinalIgnoreCase);
        string? Judge(string exe) => ShellContainment.ProgramRefusal(exe, want, [], Exists);

        Assert.Equal(ShellText.IsolationMsys("bash"), Judge(@"C:\Git\usr\bin\bash.exe"));
        Assert.Equal(ShellText.IsolationMsys("ls"), Judge(@"C:\Git\usr\bin\ls.exe"));
        Assert.Equal(ShellText.IsolationMsys("bash"), Judge(@"C:\Git\bin\bash.exe"));   // the launcher, beside usr\bin
        Assert.Equal(ShellText.IsolationMsys("sh"), Judge(@"C:\Git\bin\sh.exe"));
        Assert.Equal(ShellText.IsolationMsys("bash"), Judge(@"C:\cygwin64\bin\bash.exe"));   // folder not readable: still named, not the folder
        Assert.Null(Judge(@"C:\Git\cmd\git.exe"));
        Assert.Null(Judge(@"C:\Git\bin\git.exe"));
        Assert.Equal(ShellText.IsolationNeedsFolder(@"C:\Tools\bin"), Judge(@"C:\Tools\bin\bash.exe"));   // no runtime: the folder check as before
        Assert.StartsWith("Error: ", ShellText.IsolationMsys("bash"), StringComparison.Ordinal);
    }

    [Fact]
    public void AnAppContainer_NobodyPrepared_FailsClosed_ASeatbeltNeedsNoPrepare()
    {
        string root = Path.Combine(_profile, "files");
        var windows = ShellContainment.From(Settings(isolation: true), null, Files(root), Host(windows: true));
        var ex = Assert.Throws<ShellStartException>(() => ShellRunner.CheckContainment(new ProcessLaunch("x", ["y"], null, root, "x", ShellKinds.Category, Containment: windows)));
        Assert.Equal(ShellText.IsolationUnavailable, ex.Message);

        var mac = ShellContainment.From(Settings(isolation: true), null, Files(root), Host(windows: false));
        ShellRunner.CheckContainment(new ProcessLaunch("x", ["y"], null, root, "x", ShellKinds.Category, Containment: mac));   // no throw
        ShellRunner.CheckContainment(new ProcessLaunch("x", ["y"], null, root, "x", ShellKinds.Category));   // none: today's behavior
    }

    [Fact]
    public void TheShellRows_EachSystemShows()
    {
        int shell = ToolsText.MenuIndex(ToolsText.ShellTabTitle);
        var windows = ToolsText.ShownFields(shell, windows: true);
        Assert.Equal(SettingsMenu.ToolsTabFields[shell], windows);
        int forbidden = windows.ToList().IndexOf(SettingsField.ShellPoliceForbiddenStrings);
        Assert.Equal(
            [SettingsField.ShellIsolation, SettingsField.ShellIsolationNetwork, SettingsField.ShellIsolationHosts, SettingsField.ShellIsolationReadFolders, SettingsField.ShellPreferNative],
            windows.Skip(forbidden + 1).Take(5));   // the watch a value of Shell police since 2026-12-02, no row of its own

        var mac = ToolsText.ShownFields(shell, windows: false);
        Assert.DoesNotContain(SettingsField.ShellIsolationReadFolders, mac);
        Assert.DoesNotContain(SettingsField.ShellIsolationHosts, mac);   // 2026-12-24: no hosts mode there
        Assert.Contains(SettingsField.ShellIsolation, mac);
        Assert.Contains(SettingsField.ShellIsolationNetwork, mac);

        var linux = ToolsText.ShownFields(shell, windows: false, ShellBackends.None);
        Assert.DoesNotContain(SettingsField.ShellIsolation, linux);
        Assert.DoesNotContain(SettingsField.ShellIsolationNetwork, linux);
        // With no isolation row the Isolation heading has nowhere to sit, so it isn't drawn.
        Assert.Equal((2 * (SettingsMenu.ToolsMenuSections[shell].Count - 1)) - 1, SettingsMenu.SectionedRows(linux, SettingsMenu.ToolsMenuSections[shell]).Count(r => r is null));   // the headings drawn, a gap before each but the first (2026-12-02)

        // Every other menu is its complete list, untouched.
        Assert.Same(SettingsMenu.ToolsTabFields[0], ToolsText.ShownFields(0, windows: false));
    }

    /// <summary>
    /// Shell police's three values from its two stored switches (2026-12-02, the user's names): off, on, strict, strict only where the watch can run;
    /// a pick sets both switches.
    /// </summary>
    [Fact]
    public void ThePolice_ReadsOffOnOrWatch_FromItsTwoSwitches()
    {
        Assert.Equal("off", ShellText.PoliceMode(police: false, watch: true, watchHere: true));
        Assert.Equal("patrol", ShellText.PoliceMode(police: true, watch: false, watchHere: true));
        Assert.Equal("detective", ShellText.PoliceMode(police: true, watch: true, watchHere: true));
        Assert.Equal("patrol", ShellText.PoliceMode(police: true, watch: true, watchHere: false));   // a Mac: no watch
        Assert.Equal(["off", "patrol", "detective"], ShellText.PoliceModes(watchHere: true));   // off, on, strict until later on 2026-12-02
        Assert.Equal(["off", "patrol"], ShellText.PoliceModes(watchHere: false));
        Assert.Equal("patrol", SettingsMenu.FieldValue(SettingsField.ShellPolice, new AppSettingsData(), "C:\\p"));   // the default

        foreach (var (mode, police, watch) in new[] { ("off", false, false), ("patrol", true, false), ("detective", true, true) })
        {
            var data = new AppSettingsData { ShellPolice = !police, ShellPoliceWatch = !watch };
            SettingsMenu.SetPolice(data, mode);
            Assert.Equal((police, watch), (data.ShellPolice, data.ShellPoliceWatch));
        }

        Assert.Equal(ShellHost.Here.Backends.HasFlag(ShellBackends.Watch) ? "Police: detective" : "Police: patrol", ToolsMenu.PoliceLine(new AppSettingsData { ShellPoliceWatch = true }));
        Assert.Equal("🥷 off       [#9A8BB8]shell police disabled[/]", SettingsMenu.ShellPoliceLabel("off"));   // the toolbar's glyph first (2026-12-02)
    }

    /// <summary>The isolation network picker's descriptions are dim, as its siblings' are (2026-12-19, the user's catch: as bright as the names until then).</summary>
    [Fact]
    public void TheIsolationNetworkPicker_DimsItsDescriptions()
    {
        Assert.Equal("🧱 none     [#9A8BB8]no network at all[/]", SettingsMenu.IsolationNetworkLabel("none"));
        Assert.All(IsolationNetworks.Names, name =>
            Assert.EndsWith(Theme.DimMarkup(IsolationNetworks.Describe(name, !OperatingSystem.IsMacOS())), SettingsMenu.IsolationNetworkLabel(name), StringComparison.Ordinal));
    }

    /// <summary><c>hosts</c> (2026-12-24) is Windows' alone: the names per system, and a Mac's file that says it reads as none.</summary>
    [Fact]
    public void Hosts_IsWindowsAlone()
    {
        Assert.Equal(["none", "internet", "lan", "both", "hosts"], IsolationNetworks.NamesFor(windows: true));
        Assert.Equal(["none", "internet", "lan", "both"], IsolationNetworks.NamesFor(windows: false));
        var settings = new AppSettingsData { ShellIsolationNetwork = "hosts", ShellIsolationHosts = ["192.168.1.1"] };
        Assert.Equal((IsolationNetwork.Hosts, IsolationNetwork.None), (IsolationNetworks.Resolve(settings, windows: true), IsolationNetworks.Resolve(settings, windows: false)));
        Assert.Equal((true, false), (IsolationNetworks.Lan(IsolationNetwork.Hosts), IsolationNetworks.Internet(IsolationNetwork.Hosts)));
        Assert.Equal("🛡️", IsolationNetworks.Glyph("hosts"));
    }

    [Fact]
    public void TheStartupVariables_LeaveOutTheWatch_OffWindows()
    {
        Assert.Contains(EnvironmentOverrides.ShellWatchVariable, HelpStartup.Variables(windows: true));
        Assert.Contains(EnvironmentOverrides.ShellIsolationVariable, HelpStartup.Variables(windows: true));
        Assert.DoesNotContain(EnvironmentOverrides.ShellWatchVariable, HelpStartup.Variables(windows: false));
        Assert.Contains(EnvironmentOverrides.ShellIsolationVariable, HelpStartup.Variables(windows: false));
        Assert.DoesNotContain(EnvironmentOverrides.ShellWatchVariable, HelpStartup.List(windows: false), StringComparison.Ordinal);
    }

    [Fact]
    public void TheShellGroupsReason_IsIsolationWithNoBackend_OnlyWithThePolicyOn()
    {
        var on = new AppSettingsData { ShellCommandPolicy = "ask", ShellIsolation = true };
        string? reason = ChatScreen.GroupOffReasonFor(SettingsField.ShellCommandPolicy, on, true, true, true, true, () => 0);
        Assert.Equal(ShellContainment.Available(on) ? null : ToolsText.ShellIsolationUnavailableReason, reason);
        Assert.Equal(ShellContainment.Available(on), ChatScreen.ShellOffered(on));
        Assert.Null(ChatScreen.GroupOffReasonFor(SettingsField.ShellCommandPolicy, new AppSettingsData { ShellCommandPolicy = "off", ShellIsolation = true }, true, true, true, true, () => 0));
    }

    /// <summary>
    /// The read-folders editor and a folder only an administrator can change (2026-12-01, the first hand run: <c>C:\Git</c> was accepted and its
    /// grant failed at the first command): refused with the command that opens it, unless every app container reads it already; a folder this
    /// user can change is added as before, and off Windows the fact isn't asked.
    /// </summary>
    [Fact]
    public void TheReadFoldersEditor_RefusesAFolderOnlyAnAdministratorCanChange_UnlessContainersReadItAlready()
    {
        string tool = Path.Combine(_base, "tool");
        string? Judge(bool windows, ShellFolderAccess access) =>
            ShellContainment.ReadFolderReason(tool, Host(windows, access: _ => access), [], _ => true);

        Assert.Equal(ShellText.ReadFolderNeedsAdmin, Judge(true, new ShellFolderAccess(AppPackagesRead: false, CanChangePermissions: false)));
        Assert.Null(Judge(true, new ShellFolderAccess(AppPackagesRead: true, CanChangePermissions: false)));
        Assert.Null(Judge(true, new ShellFolderAccess(AppPackagesRead: false, CanChangePermissions: true)));
        Assert.Null(Judge(false, new ShellFolderAccess(AppPackagesRead: false, CanChangePermissions: false)));
        Assert.Null(ShellContainment.ReadFolderReason(tool, Host(true), [], _ => true));   // a host without the fact: nothing refused ahead

        // Under Program Files (2026-12-01, the headless hand run: Node.js's folder is closed to app containers): readable only when it is.
        string programs = Path.Combine(_base, "Program Files");
        string node = Path.Combine(programs, "nodejs");
        string? UnderPrograms(ShellHost host) => ShellContainment.ReadFolderReason(node, host, [programs], _ => true);
        Assert.Equal(ShellText.ReadFolderNeedsAdmin, UnderPrograms(Host(true, access: _ => new ShellFolderAccess(AppPackagesRead: false, CanChangePermissions: false))));
        Assert.Equal(ShellText.ReadFolderAlreadyReadable, UnderPrograms(Host(true, access: _ => new ShellFolderAccess(AppPackagesRead: true, CanChangePermissions: false))));
        Assert.Equal(ShellText.ReadFolderAlreadyReadable, UnderPrograms(Host(true)));   // no fact: Program Files is taken as open
        Assert.Equal(ShellText.ReadFolderAlreadyReadable, UnderPrograms(Host(false, access: _ => new ShellFolderAccess(AppPackagesRead: false, CanChangePermissions: false))));

        Assert.Equal("icacls \"" + tool + "\" /grant \"*S-1-15-2-1:(OI)(CI)RX\"", ShellText.OpenToContainersCommand(tool));
        Assert.EndsWith(":\n" + ShellText.OpenToContainersCommand(tool), ShellText.IsolationReadFolderNeedsAdmin(tool), StringComparison.Ordinal);   // the command alone on the last line
        Assert.StartsWith("Error: ", ShellText.IsolationReadFolderNeedsAdmin(tool), StringComparison.Ordinal);
    }

    /// <summary>Whether a DACL opens a folder to every app container: Program Files' shape and the command's both do; the folder alone, the files alone or a deny don't.</summary>
    [WindowsFact]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public void AppPackagesRead_NeedsTheFolderAndItsFiles_AndADenyWins()
    {
        var packages = new System.Security.Principal.SecurityIdentifier(WindowsShellContainerSystem.AllApplicationPackages);
        var users = new System.Security.Principal.SecurityIdentifier("S-1-5-32-545");
        const int readExecute = 0x1200A9;
        const int genericReadExecute = unchecked((int)0xA0000000);
        const System.Security.AccessControl.AceFlags inherit = System.Security.AccessControl.AceFlags.ObjectInherit | System.Security.AccessControl.AceFlags.ContainerInherit;
        System.Security.AccessControl.CommonAce Allow(System.Security.Principal.SecurityIdentifier sid, int mask, System.Security.AccessControl.AceFlags flags) =>
            new(flags, System.Security.AccessControl.AceQualifier.AccessAllowed, mask, sid, false, null);
        bool Opens(params System.Security.AccessControl.CommonAce[] aces)
        {
            var acl = new System.Security.AccessControl.RawAcl(System.Security.AccessControl.RawAcl.AclRevision, aces.Length);
            foreach (var ace in aces)
            {
                acl.InsertAce(acl.Count, ace);
            }

            return WindowsShellContainerSystem.AppPackagesReadIn(acl);
        }

        Assert.True(Opens(Allow(packages, readExecute, 0), Allow(packages, genericReadExecute, inherit | System.Security.AccessControl.AceFlags.InheritOnly)));   // Program Files
        Assert.True(Opens(Allow(packages, readExecute, inherit)));   // the command's entry
        Assert.False(Opens(Allow(packages, readExecute, 0)));   // the folder, not its files
        Assert.False(Opens(Allow(packages, readExecute, inherit | System.Security.AccessControl.AceFlags.InheritOnly)));   // the files, not the folder
        Assert.False(Opens(Allow(users, readExecute, inherit)));   // C:\Git's: Users, never the containers
        Assert.False(Opens(
            new System.Security.AccessControl.CommonAce(0, System.Security.AccessControl.AceQualifier.AccessDenied, 0x20, packages, false, null),
            Allow(packages, readExecute, inherit)));
    }

    /// <summary>
    /// The capability numbers make the SIDs their names say (2026-12-01, the hand run: 86 and 88 were <c>internetClientServer</c> and
    /// <c>picturesLibrary</c>, so <c>lan</c> reached no local network and opened the Pictures library).
    /// </summary>
    [WindowsFact]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public void TheNetworkCapabilities_AreInternetClientAndPrivateNetworkClientServer()
    {
        static string SidOf(int kind)
        {
            nint sid = System.Runtime.InteropServices.Marshal.AllocHGlobal(68);
            try
            {
                uint size = 68;
                Assert.True(AppContainerNative.CreateWellKnownSid(kind, 0, sid, ref size));
                Assert.True(AppContainerNative.ConvertSidToStringSid(sid, out nint text));
                try
                {
                    return System.Runtime.InteropServices.Marshal.PtrToStringUni(text)!;
                }
                finally
                {
                    AppContainerNative.LocalFree(text);
                }
            }
            finally
            {
                System.Runtime.InteropServices.Marshal.FreeHGlobal(sid);
            }
        }

        Assert.Equal("S-1-15-3-1", SidOf(AppContainerNative.WinCapabilityInternetClientSid));   // internetClient
        Assert.Equal("S-1-15-3-3", SidOf(AppContainerNative.WinCapabilityPrivateNetworkClientServerSid));   // privateNetworkClientServer
    }

    /// <summary>The real reading: Program Files is open to every app container; a folder this run made is one its user may change.</summary>
    [WindowsFact]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public void AccessOf_ReadsProgramFilesAsOpen_AndAFolderOfOurOwnAsChangeable()
    {
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        Assert.True(WindowsShellContainerSystem.AccessOf(programFiles).AppPackagesRead);
        string mine = Directory.CreateDirectory(Path.Combine(_base, "mine")).FullName;
        Assert.True(WindowsShellContainerSystem.AccessOf(mine).CanChangePermissions);
    }
}

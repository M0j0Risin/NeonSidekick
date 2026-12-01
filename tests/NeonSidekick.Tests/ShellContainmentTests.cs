using NeonSidekick.App;
using NeonSidekick.Files;
using NeonSidekick.Help;
using NeonSidekick.Settings;
using NeonSidekick.Shell;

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

    private ShellHost Host(bool windows, ShellBackends? backends = null, bool sandboxExec = true, Func<string, string?>? variable = null) => new(
        backends ?? ShellBackends.For(windows),
        windows,
        path => sandboxExec || path != ShellHost.SandboxExec,
        ui => ShellJobLimits.For(16L << 30, ui),
        _user,
        () => _home,
        () => Path.Combine(_base, "install"),
        _ => ShellVolume.Local,
        variable);

    private WorkingDirectory Files(string root, string? profile = null)
    {
        var files = new WorkingDirectory(() => root, TimeProvider.System);
        files.ProfileDirectory = () => profile ?? _profile;
        return files;
    }

    private static AppSettingsData Settings(bool isolation = false, bool watch = false, bool police = true) =>
        new() { ShellIsolation = isolation, ShellPoliceWatch = watch, ShellPolice = police, ShellPoliceForbiddenStrings = ["canary"] };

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

    [Fact]
    public void IsolationOn_InTheProfilesFiles_IsAnAppContainer_WithTheUiLimitsAsked()
    {
        string root = Path.Combine(_profile, "files");
        var containment = ShellContainment.From(Settings(isolation: true), null, Files(root), Host(windows: true));
        Assert.Equal(ShellBackend.AppContainer, containment.Backend);
        Assert.Null(containment.Isolation!.Refusal);
        Assert.Equal(IsolationNetwork.Internet, containment.Isolation.Network);
        Assert.Equal(_profile, containment.Isolation.ProfileFolder);
        Assert.True(containment.Limits!.UiLimits);
        Assert.Null(containment.Isolation.DockerSockets);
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
    public void AMac_IsSeatbelt_WithNoReadFolders_AndItsDockerSockets()
    {
        var settings = Settings(isolation: true);
        settings.ShellIsolationReadFolders = [_base];
        settings.DockerEnginePipe = "unix:///opt/docker.sock";
        var host = Host(windows: false, variable: name => name == "DOCKER_HOST" ? "unix:///run/user/docker.sock" : null);
        var containment = ShellContainment.From(settings, null, Files(Path.Combine(_user, "repo")), host);
        Assert.Equal(ShellBackend.Seatbelt, containment.Backend);
        Assert.Empty(containment.Isolation!.ReadFolders);
        Assert.Equal(
            ["/var/run/docker.sock", Path.Combine(_user, ".docker", "run", "docker.sock"), "/opt/docker.sock", "/run/user/docker.sock"],
            containment.Isolation.DockerSockets);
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
            [SettingsField.ShellPoliceWatch, SettingsField.ShellIsolation, SettingsField.ShellIsolationNetwork, SettingsField.ShellIsolationReadFolders, SettingsField.ShellPreferNative],
            windows.Skip(forbidden + 1).Take(5));

        var mac = ToolsText.ShownFields(shell, windows: false);
        Assert.DoesNotContain(SettingsField.ShellPoliceWatch, mac);
        Assert.DoesNotContain(SettingsField.ShellIsolationReadFolders, mac);
        Assert.Contains(SettingsField.ShellIsolation, mac);
        Assert.Contains(SettingsField.ShellIsolationNetwork, mac);

        var linux = ToolsText.ShownFields(shell, windows: false, ShellBackends.None);
        Assert.DoesNotContain(SettingsField.ShellIsolation, linux);
        Assert.DoesNotContain(SettingsField.ShellIsolationNetwork, linux);
        // With no isolation row the Isolation heading has nowhere to sit, so it isn't drawn.
        Assert.Equal(SettingsMenu.ToolsMenuSections[shell].Count - 1, SettingsMenu.SectionedRows(linux, SettingsMenu.ToolsMenuSections[shell]).Count(r => r is null));

        // Every other menu is its complete list, untouched.
        Assert.Same(SettingsMenu.ToolsTabFields[0], ToolsText.ShownFields(0, windows: false));
        Assert.Null(ToolsText.TabAndSubOf(SettingsField.ShellPoliceWatch, windows: false));
        Assert.NotNull(ToolsText.TabAndSubOf(SettingsField.ShellPoliceWatch, windows: true));
    }

    [Fact]
    public void TheWatchLine_PrintsWhereTheWatchIs()
    {
        Assert.Equal("Shell police watch: on", ToolsMenu.WatchLine(new AppSettingsData { ShellPoliceWatch = true }, ShellBackends.Watch | ShellBackends.Isolation));
        Assert.Equal("Shell police watch: off", ToolsMenu.WatchLine(new AppSettingsData(), ShellBackends.Watch));
        Assert.Null(ToolsMenu.WatchLine(new AppSettingsData { ShellPoliceWatch = true }, ShellBackends.Isolation));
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
}

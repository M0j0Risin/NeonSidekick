using NeonSidekick.Files;
using NeonSidekick.Settings;
using NeonSidekick.Shell;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// <see cref="ShellContainer"/> over <see cref="FakeShellContainerSystem"/> (2026-12-01, the <c>/shell</c> item's verification): a prepare makes
/// the container and grants the working folder; <see cref="ShellContainer.Status"/> reads it back; <see cref="ShellContainer.Purge"/> revokes,
/// deletes and forgets, refuses while another live copy holds the profile, and reports a container it couldn't delete; the next prepare makes a
/// new one. A Windows host is faked, so this runs on both legs.
/// </summary>
public sealed class ShellContainerTests : IDisposable
{
    private readonly string _base = Path.Combine(Path.GetTempPath(), "neon-container-" + Guid.NewGuid().ToString("N"));
    private readonly string _user;
    private readonly string _home;
    private readonly string _profile;
    private readonly string _work;
    private readonly FakeShellContainerSystem _system;
    private readonly HashSet<int> _alive = [1];
    private readonly ShellContainer _container;

    public ShellContainerTests()
    {
        _user = Path.Combine(_base, "user");
        _home = Path.Combine(_user, ".neonsidekick");
        _profile = Path.Combine(_home, "profiles", "p");
        _work = Path.Combine(_base, "repo");
        Directory.CreateDirectory(_work);
        Directory.CreateDirectory(Path.Combine(_profile, "configs"));
        _system = new FakeShellContainerSystem(Path.Combine(_base, "packages"));
        _container = new ShellContainer(_system, new ShellContainerOptions
        {
            Self = () => (1, 1),
            IsAlive = (pid, _) => _alive.Contains(pid),
            LiveJobs = _ => 0,
            TerminateJobs = _ => 0,
        });
    }

    public void Dispose()
    {
        _container.Dispose();
        WorkingDirectory.DeleteDirectoryQuietly(_base);
    }

    private ShellHost Host => new(
        ShellBackends.For(windows: true),
        true,
        _ => true,
        ui => ShellJobLimits.For(16L << 30, ui),
        _user,
        () => _home,
        () => Path.Combine(_base, "install"),
        _ => ShellVolume.Local,
        null,
        _ => new ShellFolderAccess(AppPackagesRead: false, CanChangePermissions: true));

    private async Task<ShellContainment> PrepareAsync()
    {
        var files = new WorkingDirectory(() => _work, TimeProvider.System) { ProfileDirectory = () => _profile };
        var containment = ShellContainment.From(new AppSettingsData { ShellIsolation = true }, null, files, Host);
        Assert.Equal(ShellBackend.AppContainer, containment.Backend);
        await _container.PrepareAsync(containment, null, CancellationToken.None);
        await _container.Idle();
        return containment;
    }

    [Fact]
    public void NoRecord_IsNoContainer_AndNothingToPurge()
    {
        Assert.Same(ShellIsolationStatus.None, _container.Status(_profile));

        var result = _container.Purge(_profile);

        Assert.Equal(new ShellPurgeResult(null, false, null), result);
        Assert.Empty(_system.Deleted);
    }

    [Fact]
    public async Task Prepare_MakesTheContainer_AndStatusReadsIt()
    {
        var containment = await PrepareAsync();

        Assert.NotNull(containment.Prepared);
        var status = _container.Status(_profile);
        Assert.Equal(containment.Prepared!.ContainerName, status.ContainerName);
        Assert.NotNull(status.ContainerFolder);
        var grant = Assert.Single(status.Grants);
        Assert.Equal(_work, grant.Folder, ignoreCase: true);
        Assert.True(grant.Modify);
        Assert.False(grant.Pending);
        var holder = Assert.Single(status.Holders);
        Assert.True(holder.Self);
        Assert.Contains(_system.Grants, g => string.Equals(g.Folder, _work, StringComparison.OrdinalIgnoreCase) && g.Modify);
    }

    [Fact]
    public async Task Purge_RevokesDeletesAndForgets_ThenThePrepareMakesANewOne()
    {
        var first = (await PrepareAsync()).Prepared!.ContainerName;

        var result = _container.Purge(_profile);

        Assert.Equal(new ShellPurgeResult(null, true, null), result);
        Assert.Contains(_system.Revokes, r => string.Equals(r.Folder, _work, StringComparison.OrdinalIgnoreCase));
        Assert.Equal([first], _system.Deleted);
        var after = _container.Status(_profile);
        Assert.Null(after.ContainerName);
        Assert.Empty(after.Grants);

        var second = (await PrepareAsync()).Prepared!.ContainerName;
        Assert.NotEqual(first, second);
        Assert.Contains(_system.Grants, g => string.Equals(g.Folder, _work, StringComparison.OrdinalIgnoreCase) && g.Sid != _system.Grants[0].Sid);
    }

    /// <summary>Another live copy holding the profile refuses the purge, touching nothing; once it's gone the purge goes ahead.</summary>
    [Fact]
    public async Task Purge_AnotherLiveCopy_Refuses()
    {
        await PrepareAsync();
        var other = new ShellContainer(_system, new ShellContainerOptions
        {
            Self = () => (2, 2),
            IsAlive = (pid, _) => _alive.Contains(pid),
            LiveJobs = _ => 0,
            TerminateJobs = _ => 0,
        });
        try
        {
            _alive.Add(2);
            var files = new WorkingDirectory(() => _work, TimeProvider.System) { ProfileDirectory = () => _profile };
            await other.PrepareAsync(ShellContainment.From(new AppSettingsData { ShellIsolation = true }, null, files, Host), null, CancellationToken.None);

            var refused = _container.Purge(_profile);

            Assert.Equal(ShellText.IsolationProfileInUse, refused.Refusal);
            Assert.Empty(_system.Deleted);
            Assert.Empty(_system.Revokes);

            _alive.Remove(2);
            Assert.True(_container.Purge(_profile).Removed);
        }
        finally
        {
            other.Dispose();
        }
    }

    /// <summary>A container that won't delete is tried twice, then named as left behind; the record forgets it anyway.</summary>
    [Fact]
    public async Task Purge_ADeleteThatFailsTwice_IsALeftover()
    {
        string name = (await PrepareAsync()).Prepared!.ContainerName;
        _system.FailDeletes = -1;

        var result = _container.Purge(_profile);

        Assert.True(result.Removed);
        Assert.Equal(name, result.Leftover);
        Assert.Equal([name, name], _system.Deleted);
        Assert.Null(_container.Status(_profile).ContainerName);
    }

    /// <summary>One failed delete and a working retry is no leftover.</summary>
    [Fact]
    public async Task Purge_ADeleteThatFailsOnce_IsRetried()
    {
        await PrepareAsync();
        _system.FailDeletes = 1;

        var result = _container.Purge(_profile);

        Assert.Null(result.Leftover);
        Assert.Equal(2, _system.Deleted.Count);
    }

    private ShellIsolationWant Want(string work)
    {
        var files = new WorkingDirectory(() => work, TimeProvider.System) { ProfileDirectory = () => _profile };
        return ShellContainment.From(new AppSettingsData { ShellIsolation = true }, null, files, Host).Isolation!;
    }

    /// <summary>The policy off (2026-12-01, the user's pick) holds: on a fresh profile nothing is made or granted ahead.</summary>
    [Fact]
    public async Task Hold_OnAFreshProfile_GrantsNothing()
    {
        await _container.Loaded(_profile, Want(_work), hold: true);
        await _container.Idle();

        Assert.Empty(_system.Created);
        Assert.Empty(_system.Grants);
        Assert.Null(_container.Status(_profile).ContainerName);
    }

    /// <summary>Held, isolation off takes nothing out; the reconcile after the hold ends does.</summary>
    [Fact]
    public async Task Hold_KeepsTheGrants_UntilItEnds()
    {
        await PrepareAsync();

        await _container.Loaded(_profile, null, hold: true);
        await _container.Idle();
        Assert.Empty(_system.Revokes);
        Assert.Single(_container.Status(_profile).Grants);

        await _container.Loaded(_profile, null);
        await _container.Idle();
        Assert.Contains(_system.Revokes, r => string.Equals(r.Folder, _work, StringComparison.OrdinalIgnoreCase));
        Assert.Empty(_container.Status(_profile).Grants);
    }

    /// <summary>A working folder moved while held is caught up when the hold ends: the old one out, the new one granted.</summary>
    [Fact]
    public async Task Hold_AMoveWhileHeld_IsCaughtUpAfter()
    {
        await PrepareAsync();
        string moved = Path.Combine(_base, "other");
        Directory.CreateDirectory(moved);
        int granted = _system.Grants.Count;

        await _container.Loaded(_profile, Want(moved), hold: true);
        await _container.Idle();
        Assert.Equal(granted, _system.Grants.Count);
        Assert.Empty(_system.Revokes);

        await _container.Loaded(_profile, Want(moved));
        await _container.Idle();
        Assert.Contains(_system.Revokes, r => string.Equals(r.Folder, _work, StringComparison.OrdinalIgnoreCase));
        Assert.Contains(_system.Grants, g => string.Equals(g.Folder, moved, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Holds_IsThePolicyOff()
    {
        Assert.True(ShellContainment.Holds(new AppSettingsData { ShellCommandPolicy = "off" }));
        Assert.False(ShellContainment.Holds(new AppSettingsData { ShellCommandPolicy = "ask" }));
        Assert.False(ShellContainment.Holds(new AppSettingsData { ShellCommandPolicy = "yolo" }));
    }

    [Fact]
    public void FolderBytes_CountsTheFiles_AndAMissingFolderIsZero()
    {
        string folder = Path.Combine(_base, "sized");
        Directory.CreateDirectory(Path.Combine(folder, "sub"));
        File.WriteAllBytes(Path.Combine(folder, "a.bin"), new byte[100]);
        File.WriteAllBytes(Path.Combine(folder, "sub", "b.bin"), new byte[23]);

        Assert.Equal(123, ShellContainer.FolderBytes(folder));
        Assert.Equal(0, ShellContainer.FolderBytes(Path.Combine(_base, "gone")));
        Assert.Equal(0, ShellContainer.FolderBytes(null));
    }
}

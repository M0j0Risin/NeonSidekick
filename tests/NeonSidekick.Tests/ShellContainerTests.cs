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
    private readonly FakeFirewallSystem _firewall = new();
    private readonly HashSet<string> _busy = [];   // containers with a live job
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
            LiveJobs = id => _busy.Contains(id) ? 1 : 0,
            TerminateJobs = _ => 0,
            Firewall = _firewall,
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

    /// <summary>2026-12-25, the user's log: the pages read the record while the reconcile a settings change queues saves it.</summary>
    [Fact]
    public async Task Read_WhileTheReconcileSaves_IsNeverRefusedOrEmpty()
    {
        var containment = await PrepareAsync();
        string id = containment.Prepared!.ContainerId;
        using var done = new CancellationTokenSource();
        var reads = Task.Run(() =>
        {
            int count = 0;
            for (; !done.IsCancellationRequested; count++)
            {
                Assert.Equal(id, ShellContainer.Read(_profile).ContainerId);
            }

            return count;
        });

        for (int i = 0; i < 150 && !reads.IsCompleted; i++)
        {
            await _container.Loaded(_profile, containment.Isolation);
        }

        await done.CancelAsync();
        Assert.True(await reads > 0);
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

    /// <summary>
    /// 2026-12-09 (the isolated pip run): deleting the profile left its package folder, with temp folders the container couldn't open; the purge
    /// takes the whole <c>&lt;name&gt;</c> folder out, a read-only file too.
    /// </summary>
    [Fact]
    public async Task Purge_RemovesTheContainersFolder_TheProfileDeleteLeft()
    {
        string acFolder = (await PrepareAsync()).Prepared!.ContainerFolder;
        string stuck = Path.Combine(acFolder, "Temp", "pip-x");
        Directory.CreateDirectory(stuck);
        string readOnly = Path.Combine(stuck, "f.txt");
        File.WriteAllText(readOnly, "x");
        File.SetAttributes(readOnly, FileAttributes.ReadOnly);

        Assert.True(_container.Purge(_profile).Removed);

        Assert.False(Directory.Exists(Path.GetDirectoryName(acFolder)));
    }

    /// <summary>A container still there (both deletes failed) keeps its folder.</summary>
    [Fact]
    public async Task Purge_ThatCouldntDelete_KeepsTheFolder()
    {
        string acFolder = (await PrepareAsync()).Prepared!.ContainerFolder;
        Directory.CreateDirectory(Path.Combine(acFolder, "Temp"));
        _system.FailDeletes = -1;

        _container.Purge(_profile);

        Assert.True(Directory.Exists(Path.Combine(acFolder, "Temp")));
    }

    /// <summary>A folder not named <c>…\&lt;name&gt;\AC</c> is never deleted.</summary>
    [Fact]
    public async Task Purge_AFolderNotTheContainers_IsLeftAlone()
    {
        await PrepareAsync();
        string other = Path.Combine(_base, "elsewhere", "AC");
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(other, "keep.txt"), "x");
        _system.FolderOverride = other;

        Assert.True(_container.Purge(_profile).Removed);

        Assert.True(File.Exists(Path.Combine(other, "keep.txt")));
    }

    /// <summary>A junction the container planted is taken out, never followed: what it points at stays.</summary>
    [WindowsFact]
    public async Task Purge_NeverFollowsALink()
    {
        string acFolder = (await PrepareAsync()).Prepared!.ContainerFolder;
        string outside = Path.Combine(_base, "outside");
        Directory.CreateDirectory(outside);
        string precious = Path.Combine(outside, "precious.txt");
        File.WriteAllText(precious, "x");
        Directory.CreateDirectory(Path.Combine(acFolder, "Temp"));
        Junction.Make(Path.Combine(acFolder, "Temp", "link"), outside);

        Assert.True(_container.Purge(_profile).Removed);

        Assert.False(Directory.Exists(Path.GetDirectoryName(acFolder)));
        Assert.True(File.Exists(precious));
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

    // ── The review since 8f0a7ddb (2026-12-03) ───────────────────────────────

    private async Task<ShellContainment> PrepareWithAsync(AppSettingsData settings, string? work = null)
    {
        var files = new WorkingDirectory(() => work ?? _work, TimeProvider.System) { ProfileDirectory = () => _profile };
        var containment = ShellContainment.From(settings, null, files, Host);
        await _container.PrepareAsync(containment, null, CancellationToken.None);
        await _container.Idle();
        return containment;
    }

    /// <summary>#1: a record that is there but can't be read refuses the start, never reads as "none" (which would make a new container).</summary>
    [Fact]
    public async Task AnUnreadableRecord_RefusesTheStart_AndMakesNoContainer()
    {
        await PrepareAsync();
        int created = _system.Created.Count;
        using (new FileStream(ShellContainer.RecordPath(_profile), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var files = new WorkingDirectory(() => _work, TimeProvider.System) { ProfileDirectory = () => _profile };
            var fresh = new ShellContainer(_system, new ShellContainerOptions { Self = () => (1, 1), IsAlive = (pid, _) => _alive.Contains(pid), LiveJobs = _ => 0, TerminateJobs = _ => 0 });
            try
            {
                var refused = await ShellContainer.PrepareOrRefuseAsync(fresh, ShellContainment.From(new AppSettingsData { ShellIsolation = true }, null, files, Host), null, CancellationToken.None);
                Assert.StartsWith("Error: Shell isolation couldn't read its record", refused, StringComparison.Ordinal);
                Assert.Equal(created, _system.Created.Count);
                Assert.Same(ShellIsolationStatus.None, fresh.Status(_profile));   // the status says none, logged, never throws
            }
            finally
            {
                fresh.Dispose();
            }
        }
    }

    /// <summary>#91/#93: null lists and blank entries in a hand-edited record read as empty.</summary>
    [Fact]
    public void ARecordWithNullsAndBlanks_ReadsAsEmpty()
    {
        File.WriteAllText(ShellContainer.RecordPath(_profile), "{\"ContainerId\":\"abc\",\"Grants\":[{\"Folder\":\"\"},null],\"Holders\":[{\"Pid\":1,\"Folders\":null}]}");

        var record = ShellContainer.Read(_profile);

        Assert.Empty(record.Grants);
        Assert.Empty(Assert.Single(record.Holders).Folders);
    }

    /// <summary>#39: a forget that fails on the record refuses the purge as a clause, never reads as done.</summary>
    [Fact]
    public async Task APurgeWhoseRecordCantBeRead_Refuses()
    {
        await PrepareAsync();
        using (new FileStream(ShellContainer.RecordPath(_profile), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var result = _container.Purge(_profile);
            Assert.False(result.Removed);
            Assert.StartsWith("the isolation record couldn't be read or written: ", result.Refusal, StringComparison.Ordinal);
        }

        Assert.Empty(_system.Deleted);
    }

    /// <summary>#40: a read folder that isn't there is skipped with one notice; the working folder is still granted.</summary>
    [Fact]
    public async Task AMissingReadFolder_IsSkippedWithANotice()
    {
        string gone = Path.Combine(_base, "tools");
        _system.MissingFolders.Add(gone);
        var notices = new List<string>();
        _container.Notice += notices.Add;

        var containment = await PrepareWithAsync(new AppSettingsData { ShellIsolation = true, ShellIsolationReadFolders = [gone] });

        Assert.NotNull(containment.Prepared);
        Assert.Equal([ShellText.IsolationReadFolderMissing(gone)], notices);
        var grant = Assert.Single(_container.Status(_profile).Grants);
        Assert.Equal(_work, grant.Folder, ignoreCase: true);
    }

    /// <summary>#41: a relative or blank read folder is dropped before anything judges or grants it.</summary>
    [Fact]
    public void RelativeAndBlankReadFolders_AreDropped()
    {
        var files = new WorkingDirectory(() => _work, TimeProvider.System) { ProfileDirectory = () => _profile };
        string tools = Path.Combine(_base, "tools");
        var want = ShellContainment.From(new AppSettingsData { ShellIsolation = true, ShellIsolationReadFolders = ["", "relative" + Path.DirectorySeparatorChar + "bin", tools, _user] }, null, files, Host).Isolation!;

        Assert.Equal([tools], want.ReadFolders);   // the user folder itself is refused too
    }

    /// <summary>#42: a read folder inside the working folder isn't granted on its own; the working folder's modify entry covers it.</summary>
    [Fact]
    public async Task AReadFolderInsideTheWorkingFolder_IsNotGranted()
    {
        string inside = Path.Combine(_work, "bin");
        Directory.CreateDirectory(inside);

        await PrepareWithAsync(new AppSettingsData { ShellIsolation = true, ShellIsolationReadFolders = [inside] });

        Assert.DoesNotContain(_system.Grants, g => string.Equals(g.Folder, inside, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>#42: revoking a folder that holds the working folder strips the working folder's entry too, so the reconcile grants it again.</summary>
    [Fact]
    public async Task RevokingAFolderAboveTheWorkingFolder_GrantsTheWorkingFolderAgain()
    {
        string outer = Path.Combine(_base, "outer");
        string work = Path.Combine(outer, "repo");
        Directory.CreateDirectory(work);
        await PrepareWithAsync(new AppSettingsData { ShellIsolation = true, ShellIsolationReadFolders = [outer] }, work);
        int workGrants = _system.Grants.Count(g => string.Equals(g.Folder, work, StringComparison.OrdinalIgnoreCase));

        await _container.Loaded(_profile, Want(work));   // the read folder taken off the list
        await _container.Idle();

        Assert.Contains(_system.Revokes, r => string.Equals(r.Folder, outer, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(workGrants + 1, _system.Grants.Count(g => string.Equals(g.Folder, work, StringComparison.OrdinalIgnoreCase)));
        Assert.Contains(_container.Status(_profile).Grants, g => string.Equals(g.Folder, work, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>#43: while another live copy holds the profile, an entry no one wants stays pending rather than coming out under its jobs.</summary>
    [Fact]
    public async Task AnotherLiveCopy_KeepsAnUnwantedEntryPending()
    {
        await PrepareAsync();
        var other = new ShellContainer(_system, new ShellContainerOptions { Self = () => (2, 2), IsAlive = (pid, _) => _alive.Contains(pid), LiveJobs = _ => 0, TerminateJobs = _ => 0 });
        try
        {
            _alive.Add(2);
            string elsewhere = Path.Combine(_base, "elsewhere");
            Directory.CreateDirectory(elsewhere);
            var files = new WorkingDirectory(() => elsewhere, TimeProvider.System) { ProfileDirectory = () => _profile };
            await other.PrepareAsync(ShellContainment.From(new AppSettingsData { ShellIsolation = true }, null, files, Host), null, CancellationToken.None);

            await _container.Loaded(_profile, null);   // this copy wants nothing now
            await _container.Idle();

            Assert.DoesNotContain(_system.Revokes, r => string.Equals(r.Folder, _work, StringComparison.OrdinalIgnoreCase));
            Assert.Contains(_container.Status(_profile).Grants, g => string.Equals(g.Folder, _work, StringComparison.OrdinalIgnoreCase) && g.Pending);
        }
        finally
        {
            other.Dispose();
        }
    }

    /// <summary>#15: the status finds the container, never makes one: after the container is gone behind the record, none is made.</summary>
    [Fact]
    public async Task Status_FindsTheContainer_NeverMakesOne()
    {
        string name = (await PrepareAsync()).Prepared!.ContainerName;
        var fresh = new ShellContainer(_system, new ShellContainerOptions { Self = () => (1, 1), IsAlive = (pid, _) => _alive.Contains(pid), LiveJobs = _ => 0, TerminateJobs = _ => 0 });
        try
        {
            _system.Delete(name);   // gone behind the record's back
            int created = _system.Created.Count;

            var status = fresh.Status(_profile);

            Assert.Equal(name, status.ContainerName);
            Assert.Null(status.ContainerFolder);
            Assert.Equal(created, _system.Created.Count);
            Assert.Contains(name, _system.Found);
        }
        finally
        {
            fresh.Dispose();
        }
    }

    // ── The hosts mode, a container of its own (2026-12-24) ──────────────────────────

    private static AppSettingsData Hosts(params string[] hosts) =>
        new() { ShellIsolation = true, ShellIsolationNetwork = IsolationNetworks.HostsWord, ShellIsolationHosts = [.. hosts] };

    /// <summary><see cref="Hosts"/> with <i>Beyond this list</i> on (2026-12-25).</summary>
    private static AppSettingsData HostsAndInternet(params string[] hosts)
    {
        var settings = Hosts(hosts);
        settings.ShellIsolationHostsInternet = true;
        return settings;
    }

    private ShellIsolationWant WantOf(AppSettingsData settings) =>
        ShellContainment.From(settings, null, new WorkingDirectory(() => _work, TimeProvider.System) { ProfileDirectory = () => _profile }, Host).Isolation!;

    /// <summary>What an administrator does with the copied command: the rules for <paramref name="hosts"/> on the hosts mode's container.</summary>
    private string ApplyRules(params string[] hosts) => ApplyRules(false, hosts);

    private string ApplyRules(bool internet, params string[] hosts)
    {
        var list = IsolationHosts.Read(hosts).Hosts;
        var (command, error) = _container.RulesCommand(_profile, list, internet, CancellationToken.None);
        Assert.Null(error);
        string id = ShellContainer.Read(_profile, forHosts: true).ContainerId!;
        Assert.Contains(IsolationHosts.Group(id), command, StringComparison.Ordinal);
        _firewall.Apply(id, _system.SidOf(ShellContainer.NamePrefix + id), list, internet);
        return id;
    }

    private async Task<string> RefusedAsync(AppSettingsData settings) =>
        (await Assert.ThrowsAsync<ShellStartException>(() => PrepareWithAsync(settings))).Message;

    [Fact]
    public async Task Hosts_IsRefusedUntilItsRulesAreSet_ThenHasTheLanAlone()
    {
        Assert.Equal(ShellText.IsolationFirewallRefusal(FirewallState.RulesDiffer), await RefusedAsync(Hosts("192.168.1.1:443")));
        Assert.Empty(_system.Grants);

        string id = ApplyRules("192.168.1.1:443");
        var prepared = (await PrepareWithAsync(Hosts("192.168.1.1:443"))).Prepared!;

        Assert.Equal((id, IsolationNetwork.Hosts), (prepared.ContainerId, prepared.Network));
        Assert.Equal((true, false), (IsolationNetworks.Lan(prepared.Network), IsolationNetworks.Internet(prepared.Network)));
        Assert.Equal(FirewallState.Match, _container.RulesState(_profile, IsolationHosts.Read(["192.168.1.1:443 a note"]).Hosts, false));
    }

    /// <summary>
    /// The rules are read for every launch, ahead of the prepared cache, and again after a launch that had to grant: one changed in between refuses
    /// the next command.
    /// </summary>
    [Fact]
    public async Task Hosts_ReadsTheRulesOnEveryLaunch()
    {
        ApplyRules("192.168.1.1");
        await PrepareWithAsync(Hosts("192.168.1.1"));
        Assert.Equal(2, _firewall.Reads);
        await PrepareWithAsync(Hosts("192.168.1.1"));
        Assert.Equal(3, _firewall.Reads);   // cached, with nothing to wait on

        _firewall.Lines!.Clear();
        Assert.Equal(ShellText.IsolationFirewallRefusal(FirewallState.RulesDiffer), await RefusedAsync(Hosts("192.168.1.1")));
        ApplyRules("192.168.1.1");
        _firewall.Charge = FirewallState.Off;
        Assert.Equal(ShellText.IsolationFirewallRefusal(FirewallState.Off), await RefusedAsync(Hosts("192.168.1.1")));
    }

    /// <summary>Rules taken out while the first launch grants its folders refuse it (2026-12-24, the review's #4): the check at the top is minutes old then.</summary>
    [Fact]
    public async Task Hosts_RulesGoneDuringTheGrant_RefuseTheFirstStart()
    {
        ApplyRules("192.168.1.1");
        _firewall.OnRead = () =>
        {
            if (_firewall.Reads == 2)
            {
                Assert.NotEmpty(_system.Grants);
                _firewall.Lines!.Clear();
            }
        };

        Assert.Equal(ShellText.IsolationFirewallRefusal(FirewallState.RulesDiffer), await RefusedAsync(Hosts("192.168.1.1")));
        Assert.Equal(2, _firewall.Reads);
    }

    /// <summary>A container of this copy whose record lock is <paramref name="takeLock"/>'s.</summary>
    private ShellContainer Locked(Func<Func<bool>, bool, IDisposable?> takeLock) => new(_system, new ShellContainerOptions
    {
        Self = () => (1, 1),
        IsAlive = (pid, _) => _alive.Contains(pid),
        LiveJobs = _ => 0,
        TerminateJobs = _ => 0,
        Firewall = _firewall,
        TakeLock = (_, wait, stop) => takeLock(stop, wait > TimeSpan.Zero),
    });

    private sealed class Held(Action? disposed = null) : IDisposable
    {
        public void Dispose() => disposed?.Invoke();
    }

    /// <summary>The same for rules taken out while a launch waits on a reconcile under way.</summary>
    [Fact]
    public async Task Hosts_RulesGoneWhileTheWorkerRuns_RefuseTheStart()
    {
        ApplyRules("192.168.1.1");
        using var gate = new ManualResetEventSlim();
        using var container = Locked((_, _) =>
        {
            gate.Wait(TimeSpan.FromSeconds(10));
            return new Held();
        });
        var worker = container.Loaded(_profile, WantOf(Hosts("192.168.1.1")));
        var files = new WorkingDirectory(() => _work, TimeProvider.System) { ProfileDirectory = () => _profile };
        var containment = ShellContainment.From(Hosts("192.168.1.1"), null, files, Host);
        using var checkedOnce = new ManualResetEventSlim();
        _firewall.OnRead = () =>
        {
            if (_firewall.Reads == 2)
            {
                _firewall.Lines!.Clear();
            }

            checkedOnce.Set();
        };

        var start = container.PrepareAsync(containment, null, CancellationToken.None);
        Assert.True(checkedOnce.Wait(TimeSpan.FromSeconds(10)));
        Assert.False(start.IsCompleted);
        gate.Set();

        Assert.Equal(ShellText.IsolationFirewallRefusal(FirewallState.RulesDiffer), (await Assert.ThrowsAsync<ShellStartException>(() => start)).Message);
        Assert.Null(containment.Prepared);
        await worker;
    }

    /// <summary>A cancel leaves a firewall that hangs (2026-12-24, the review's #8): the read ends on its own behind.</summary>
    [Fact]
    public async Task Hosts_AFirewallThatHangs_IsLeftOnACancel()
    {
        ApplyRules("192.168.1.1");
        using var gate = new ManualResetEventSlim();
        using var reading = new ManualResetEventSlim();
        using var ended = new ManualResetEventSlim();
        _firewall.OnRead = () =>
        {
            reading.Set();
            gate.Wait(TimeSpan.FromSeconds(20));
            ended.Set();
        };
        using var cancel = new CancellationTokenSource();
        var files = new WorkingDirectory(() => _work, TimeProvider.System) { ProfileDirectory = () => _profile };
        var containment = ShellContainment.From(Hosts("192.168.1.1"), null, files, Host);

        var start = ShellContainer.PrepareOrRefuseAsync(_container, containment, null, cancel.Token);
        Assert.True(reading.Wait(TimeSpan.FromSeconds(10)));
        await cancel.CancelAsync();

        Assert.Equal(ShellText.IsolationPrepareCancelled, await start.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.False(ended.IsSet);
        gate.Set();
        Assert.True(ended.Wait(TimeSpan.FromSeconds(10)));
    }

    /// <summary>The copy's command, waiting on another copy's lock, ends on a cancel (2026-12-24, the review's #5).</summary>
    [Fact]
    public async Task RulesCommand_WaitingOnTheLock_EndsOnACancel()
    {
        using var waiting = new ManualResetEventSlim();
        using var container = Locked((stop, waits) =>
        {
            if (waits)
            {
                waiting.Set();
                SpinWait.SpinUntil(stop, TimeSpan.FromSeconds(10));
            }

            return null;
        });
        using var cancel = new CancellationTokenSource();
        var hosts = IsolationHosts.Read(["192.168.1.1"]).Hosts;

        var made = Task.Run(() => container.RulesCommand(_profile, hosts, false, cancel.Token));
        Assert.True(waiting.Wait(TimeSpan.FromSeconds(10)));
        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => made);
        Assert.Empty(_system.Created);
    }

    /// <summary>A lock taken as the cancel lands is given back, not left to the collector with the file still locked.</summary>
    [Fact]
    public void ALockTakenAsTheCancelLands_IsGivenBack()
    {
        using var cancel = new CancellationTokenSource();
        int given = 0;
        using var container = Locked((_, waits) =>
        {
            if (!waits)
            {
                return null;
            }

            cancel.Cancel();
            return new Held(() => given++);
        });

        Assert.ThrowsAny<OperationCanceledException>(() => container.RulesCommand(_profile, IsolationHosts.Read(["192.168.1.1"]).Hosts, false, cancel.Token));
        Assert.Equal(1, given);
    }

    [Fact]
    public async Task Hosts_AnEntryThatCantBeRead_RefusesTheCommand()
    {
        string message = await RefusedAsync(Hosts("192.168.1.1", "nas:80"));

        Assert.Equal(ShellText.IsolationHostsUnreadable(ShellText.HostUnreadable("nas:80", ShellText.HostNotAddress("nas"))), message);
        Assert.Equal(0, _firewall.Reads);
    }

    /// <summary>
    /// An empty list needs no rules and opens nothing. A launch with hosts still being prepared as the list is emptied leaves its answer in the
    /// cache after the change cleared it: the next launch must not take it.
    /// </summary>
    [Fact]
    public async Task Hosts_WithNoHosts_AsksNoRules_AndHasNoNetwork()
    {
        Assert.Equal(IsolationNetwork.None, (await PrepareWithAsync(Hosts())).Prepared!.Network);
        Assert.Equal(0, _firewall.Reads);

        ApplyRules("192.168.1.1");
        await _container.Loaded(_profile, WantOf(Hosts()));
        await _container.Idle();
        Assert.Equal(IsolationNetwork.Hosts, (await PrepareWithAsync(Hosts("192.168.1.1"))).Prepared!.Network);   // the late one's answer
        Assert.Equal(IsolationNetwork.None, (await PrepareWithAsync(Hosts())).Prepared!.Network);
    }

    /// <summary>
    /// <i>Beyond this list</i> (2026-12-25): the internet's capability beside the list's, alone with nothing listed, and a flip that never takes the other
    /// state's prepared answer, refused until its own rules are set.
    /// </summary>
    [Fact]
    public async Task Hosts_WithTheInternet_HasBoth_AndAFlipIsRefusedUntilItsRulesAreSet()
    {
        async Task<IsolationNetwork> Of(AppSettingsData settings) => (await PrepareWithAsync(settings)).Prepared!.Network;
        string id = ApplyRules("192.168.1.1");
        Assert.Equal(IsolationNetwork.Hosts, await Of(Hosts("192.168.1.1")));
        Assert.Equal(ShellText.IsolationFirewallRefusal(FirewallState.RulesDiffer), await RefusedAsync(HostsAndInternet("192.168.1.1")));

        Assert.Equal(id, ApplyRules(true, "192.168.1.1"));
        Assert.Equal(IsolationNetwork.Both, await Of(HostsAndInternet("192.168.1.1")));
        Assert.Equal(ShellText.IsolationFirewallRefusal(FirewallState.RulesDiffer), await RefusedAsync(Hosts("192.168.1.1")));

        // Nothing listed: no local network, so no rules are asked about, whatever is left of them.
        int reads = _firewall.Reads;
        Assert.Equal(IsolationNetwork.Internet, await Of(HostsAndInternet()));
        Assert.Equal(IsolationNetwork.None, await Of(Hosts()));
        Assert.Equal(IsolationNetwork.Internet, await Of(HostsAndInternet()));
        Assert.Equal(reads, _firewall.Reads);

        // The switch means nothing in the other modes.
        var lan = HostsAndInternet("192.168.1.1");
        lan.ShellIsolationNetwork = "lan";
        Assert.Equal(IsolationNetwork.Lan, await Of(lan));
        Assert.EndsWith("network hosts + internet", ShellText.IsolationLogLine("c", "f", IsolationNetwork.Hosts, hostsInternet: true), StringComparison.Ordinal);
        Assert.EndsWith("network lan", ShellText.IsolationLogLine("c", "f", IsolationNetwork.Lan, hostsInternet: true), StringComparison.Ordinal);
    }

    // ── The rules' commands run as administrator (2026-12-25) ────────────────

    private (ShellContainer Container, FakeElevatedPowerShell Elevated) Elevating()
    {
        var elevated = new FakeElevatedPowerShell();
        return (new ShellContainer(_system, new ShellContainerOptions
        {
            Self = () => (1, 1),
            IsAlive = (pid, _) => _alive.Contains(pid),
            LiveJobs = id => _busy.Contains(id) ? 1 : 0,
            TerminateJobs = _ => 0,
            Firewall = _firewall,
            Elevated = elevated,
        }), elevated);
    }

    /// <summary>While the prompt to remove the rules is open they still match, but a command started now would run on without them: refused until it ends.</summary>
    [Theory]
    [InlineData(ElevatedOutcome.Declined)]
    [InlineData(ElevatedOutcome.NotStarted)]
    public async Task AnOpenPromptToRemoveTheRules_RefusesHostsCommands_UntilItEnds(ElevatedOutcome end)
    {
        Assert.False(_container.CanRunRules);
        ApplyRules("192.168.1.1");
        var (container, elevated) = Elevating();
        using var _ = container;
        Assert.True(container.CanRunRules);
        var open = new TaskCompletionSource<ElevatedRun>();
        elevated.Answer = _ => open.Task;
        var files = new WorkingDirectory(() => _work, TimeProvider.System) { ProfileDirectory = () => _profile };
        Task Start(AppSettingsData settings) => container.PrepareAsync(ShellContainment.From(settings, null, files, Host), null, CancellationToken.None);

        var run = container.RunRulesAsync(_profile, "remove", removes: true);
        Assert.True(container.RulesGoing(_profile));
        Assert.Equal(ShellText.IsolationRulesGoingRefusal, (await Assert.ThrowsAsync<ShellStartException>(() => Start(Hosts("192.168.1.1")))).Message);
        Assert.False(container.RulesGoing(_profile + "-other"));   // another profile's commands go on
        await Start(Hosts());   // no local network to lose the rules of

        open.SetResult(new ElevatedRun(end, Reason: "x"));
        Assert.Equal(end, (await run).Outcome);
        Assert.False(container.RulesGoing(_profile));
        await Start(Hosts("192.168.1.1"));
        Assert.Equal(["remove"], elevated.Ran);
    }

    [Fact]
    public async Task AnOpenPromptToSetTheRules_RefusesNothingItself()
    {
        var (container, elevated) = Elevating();
        using var _ = container;
        elevated.Answer = _ => Task.FromResult(new ElevatedRun(container.RulesGoing(_profile) ? ElevatedOutcome.NotStarted : ElevatedOutcome.Ran, 3));

        Assert.Equal(new ElevatedRun(ElevatedOutcome.Ran, 3), await container.RunRulesAsync(_profile, "set", removes: false));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _container.RunRulesAsync(_profile, "set", removes: false));   // nothing to ask with
    }

    /// <summary>A command still running keeps the local network's capability, so the rules stay while one does, here or in another copy; setting them needs no check.</summary>
    [Fact]
    public async Task RemovingTheRules_IsRefused_WhileTheContainerIsInUse()
    {
        string id = ApplyRules("192.168.1.1");
        var (container, elevated) = Elevating();
        using var _ = container;
        Assert.Null(container.RulesInUse(_profile));

        _busy.Add(id);
        Assert.Equal(new ElevatedRun(ElevatedOutcome.Refused, Reason: ShellText.HostsRulesJobRunning), await container.RunRulesAsync(_profile, "remove", removes: true));
        Assert.False(container.RulesGoing(_profile));
        await container.RunRulesAsync(_profile, "set", removes: false);
        _busy.Clear();

        using var other = new ShellContainer(_system, new ShellContainerOptions { Self = () => (2, 2), IsAlive = (pid, _) => _alive.Contains(pid), LiveJobs = _ => 0, TerminateJobs = _ => 0, Firewall = _firewall });
        _alive.Add(2);
        var files = new WorkingDirectory(() => _work, TimeProvider.System) { ProfileDirectory = () => _profile };
        await other.PrepareAsync(ShellContainment.From(Hosts("192.168.1.1"), null, files, Host), null, CancellationToken.None);
        Assert.Equal(ShellText.IsolationProfileInUse, container.RulesInUse(_profile));
        _alive.Remove(2);
        Assert.Null(container.RulesInUse(_profile));
        Assert.Equal(["set"], elevated.Ran);
    }

    private ShellContainment ContainmentOf(AppSettingsData settings) =>
        ShellContainment.From(settings, null, new WorkingDirectory(() => _work, TimeProvider.System) { ProfileDirectory = () => _profile }, Host);

    /// <summary>
    /// 2026-12-26 (the review's #1): a removal's prompt that opens while a start reads the firewall refuses it, though the rules it read still match; one
    /// that opened and ended inside that read has them read again.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARemovalDuringTheFirewallRead_RefusesTheStart(bool ends)
    {
        ApplyRules("192.168.1.1");
        var (container, elevated) = Elevating();
        using var _ = container;
        var open = new TaskCompletionSource<ElevatedRun>();
        elevated.Answer = _ => open.Task;
        Task<ElevatedRun>? run = null;
        await container.PrepareAsync(ContainmentOf(Hosts("192.168.1.1")), null, CancellationToken.None);   // made before: a start that waits for that reads twice anyway
        int before = _firewall.Reads;
        // The rules are read after this, so what the first read answers is set by hand: they match until the removal ran.
        _firewall.OnRead = () =>
        {
            if (run is null)
            {
                run = container.RunRulesAsync(_profile, "remove", removes: true);
                if (ends)
                {
                    open.SetResult(new ElevatedRun(ElevatedOutcome.Ran));
                    Assert.True(SpinWait.SpinUntil(() => run.IsCompleted, TimeSpan.FromSeconds(10)));
                    _afterFirst = () => _firewall.Lines!.Clear();
                }
            }
            else
            {
                _afterFirst?.Invoke();
            }
        };

        var refused = await Assert.ThrowsAsync<ShellStartException>(() => container.PrepareAsync(ContainmentOf(Hosts("192.168.1.1")), null, CancellationToken.None));

        Assert.Equal(ends ? ShellText.IsolationFirewallRefusal(FirewallState.RulesDiffer) : ShellText.IsolationRulesGoingRefusal, refused.Message);
        Assert.Equal(ends ? 2 : 1, _firewall.Reads - before);
        open.TrySetResult(new ElevatedRun(ElevatedOutcome.Declined));
        await run!;
    }

    private Action? _afterFirst;

    /// <summary>
    /// 2026-12-26 (the review's #1): the prepared answer's last check, asked by the runner right before the process. A removal open then refuses; one
    /// that began and ended since the prepare has the rules read again, and a cached answer's next start asks for itself.
    /// </summary>
    [Fact]
    public async Task ARemovalBetweenThePrepareAndTheStart_IsSeenByTheStart()
    {
        ApplyRules("192.168.1.1");
        var (container, elevated) = Elevating();
        using var _ = container;
        var first = ContainmentOf(Hosts("192.168.1.1"));
        await container.PrepareAsync(first, null, CancellationToken.None);
        int reads = _firewall.Reads;
        Assert.Null(first.Prepared!.StartRefusal!());
        Assert.Equal(reads, _firewall.Reads);   // nothing began: nothing is read again

        var open = new TaskCompletionSource<ElevatedRun>();
        elevated.Answer = _ => open.Task;
        var run = container.RunRulesAsync(_profile, "remove", removes: true);
        Assert.Equal(ShellText.IsolationRulesGoingRefusal, first.Prepared.StartRefusal());
        open.SetResult(new ElevatedRun(ElevatedOutcome.Declined));
        await run;
        Assert.Null(first.Prepared.StartRefusal());   // declined: they are still there

        _firewall.Lines!.Clear();   // the next one ran
        Assert.Equal(ShellText.IsolationFirewallRefusal(FirewallState.RulesDiffer), first.Prepared.StartRefusal());

        ApplyRules("192.168.1.1");
        var second = ContainmentOf(Hosts("192.168.1.1"));
        await container.PrepareAsync(second, null, CancellationToken.None);
        reads = _firewall.Reads;
        Assert.Null(second.Prepared!.StartRefusal!());
        Assert.Equal(reads, _firewall.Reads);

        var none = ContainmentOf(Hosts());
        await container.PrepareAsync(none, null, CancellationToken.None);
        Assert.Null(none.Prepared!.StartRefusal);   // no rules hold it
    }

    /// <summary>A start under way counts as a job for the removal, and lets go when it is over or refused (2026-12-26, the review's #1).</summary>
    [Fact]
    public async Task AStartUnderWay_KeepsTheRules()
    {
        string id = ApplyRules("192.168.1.1");
        var prepared = (await PrepareWithAsync(Hosts("192.168.1.1"))).Prepared!;
        using (ShellRunner.HoldStart(prepared))
        {
            using (ShellRunner.HoldStart(prepared))
            {
                Assert.Equal(2, ShellWatch.StartsOf(id));
            }

            Assert.Equal(ShellText.HostsRulesJobRunning, _container.RulesInUse(_profile));
        }

        Assert.Equal(0, ShellWatch.StartsOf(id));
        Assert.Null(_container.RulesInUse(_profile));
        int during = 0;
        var refused = Assert.Throws<ShellStartException>(() => ShellRunner.HoldStart(prepared with
        {
            StartRefusal = () =>
            {
                during = ShellWatch.StartsOf(id);   // the hold first, then the question
                return "no";
            },
        }));
        Assert.Equal(("no", 1, 0), (refused.Message, during, ShellWatch.StartsOf(id)));
        Assert.Null(ShellRunner.HoldStart(null));
    }

    /// <summary>A job in the container a broken record left keeps its rules too, and a purge or a delete, which offer them for removal, end it (2026-12-26, the review's #2).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AJobOfABrokenRecordsContainer_KeepsTheRules_AndAPurgeEndsIt(bool purge)
    {
        string old = ApplyRules("192.168.1.1");
        string path = ShellContainer.RecordPath(_profile, forHosts: true);
        File.WriteAllText(path, File.ReadAllText(path)[..^20]);
        var ended = new List<string>();
        using var container = new ShellContainer(_system, new ShellContainerOptions
        {
            Self = () => (1, 1),
            IsAlive = (pid, _) => _alive.Contains(pid),
            LiveJobs = id => _busy.Contains(id) ? 1 : 0,
            TerminateJobs = id =>
            {
                ended.Add(id);
                return 1;
            },
            Firewall = _firewall,
        });
        Assert.Null(container.RulesInUse(_profile));
        _busy.Add(old);
        Assert.Equal(ShellText.HostsRulesJobRunning, container.RulesInUse(_profile));

        Assert.Null(purge ? container.Purge(_profile).Refusal : container.ForgetProfile(_profile).Refusal);
        Assert.Equal([old], ended);
    }

    /// <summary>
    /// 2026-12-26 (the review's #5): on a drive that keeps no permissions there is no folder to want, and the copy is a holder all the same, so another
    /// can neither remove the rules nor purge under its commands; it leaves when isolation goes off.
    /// </summary>
    [Fact]
    public async Task ACopyWithNoFolderToGrant_IsAHolderToo()
    {
        ApplyRules("192.168.1.1");
        using var other = new ShellContainer(_system, new ShellContainerOptions { Self = () => (2, 2), IsAlive = (pid, _) => _alive.Contains(pid), LiveJobs = _ => 0, TerminateJobs = _ => 0, Firewall = _firewall });
        _alive.Add(2);
        var bare = WantOf(Hosts("192.168.1.1")) with { NoPersistentAcls = true };
        var containment = ContainmentOf(Hosts("192.168.1.1")) with { Isolation = bare };
        await other.PrepareAsync(containment, null, CancellationToken.None);

        void HeldByTheOther()
        {
            var holder = Assert.Single(ShellContainer.Read(_profile, forHosts: true).Holders);
            Assert.Equal(2, holder.Pid);
            Assert.Empty(holder.Folders);
            Assert.Equal(ShellText.IsolationProfileInUse, _container.RulesInUse(_profile));
            Assert.Equal(ShellText.IsolationProfileInUse, _container.Purge(_profile).Refusal);
        }

        HeldByTheOther();
        await other.Loaded(_profile, bare);
        await other.Idle();
        HeldByTheOther();

        await other.Loaded(_profile, null);
        await other.Idle();
        Assert.Empty(ShellContainer.Read(_profile, forHosts: true).Holders);
        Assert.Null(_container.RulesInUse(_profile));
    }

    /// <summary>A folder judged refused while a job still runs keeps this copy's one entry, never a second (2026-12-26).</summary>
    [Fact]
    public async Task ARefusalWithAJobRunning_LeavesOneHolder()
    {
        string id = (await PrepareWithAsync(Hosts())).Prepared!.ContainerId;
        _busy.Add(id);

        await _container.Loaded(_profile, WantOf(Hosts()) with { Refusal = "too broad" });
        await _container.Idle();

        Assert.Equal(1, Assert.Single(ShellContainer.Read(_profile, forHosts: true).Holders).Pid);
    }

    /// <summary>Two containers, each with its own grants: a switch takes the left one's out, once its jobs end.</summary>
    [Fact]
    public async Task ASwitchToHostsAndBack_MovesTheGrants_WhenTheJobsEnd()
    {
        string lan = (await PrepareAsync()).Prepared!.ContainerId;
        string forHosts = (await PrepareWithAsync(Hosts())).Prepared!.ContainerId;
        Assert.NotEqual(lan, forHosts);

        _busy.Add(lan);
        await _container.Loaded(_profile, WantOf(Hosts()));
        await _container.Idle();
        var status = _container.Status(_profile, forHosts: true);
        Assert.Equal((ShellContainer.NamePrefix + forHosts, ShellContainer.NamePrefix + lan), (status.ContainerName, status.Other!.ContainerName));
        Assert.False(Assert.Single(status.Grants).Pending);
        Assert.True(Assert.Single(status.Other.Grants).Pending);

        _busy.Clear();
        await _container.Loaded(_profile, WantOf(Hosts()));
        await _container.Idle();
        Assert.Empty(_container.Status(_profile, forHosts: true).Other!.Grants);
        Assert.Equal([_system.SidOf(ShellContainer.NamePrefix + lan)], _system.Revokes.Select(r => r.Sid));

        await _container.Loaded(_profile, Want(_work));
        await _container.Idle();
        Assert.Equal(_system.SidOf(ShellContainer.NamePrefix + forHosts), _system.Revokes[^1].Sid);
        Assert.Single(_container.Status(_profile).Grants);
        Assert.Empty(_container.Status(_profile).Other!.Grants);
    }

    /// <summary>A purge takes both containers but keeps the hosts mode's id for its rules: the next one takes it back and needs no administrator.</summary>
    [Fact]
    public async Task Purge_TakesBoth_AndTheRulesStillFitTheNextContainer()
    {
        string lan = (await PrepareAsync()).Prepared!.ContainerName;
        string id = ApplyRules("192.168.1.1");
        string forHosts = (await PrepareWithAsync(Hosts("192.168.1.1"))).Prepared!.ContainerName;

        Assert.Equal(new ShellPurgeResult(null, true, null), _container.Purge(_profile));
        Assert.Equal([lan, forHosts], _system.Deleted);
        Assert.False(_container.Status(_profile).AnyContainer);
        Assert.Equal((null, id), (ShellContainer.Read(_profile, forHosts: true).ContainerId, ShellContainer.Read(_profile, forHosts: true).RulesId));
        Assert.Equal(FirewallState.Match, _container.RulesState(_profile, IsolationHosts.Read(["192.168.1.1"]).Hosts, false));

        Assert.False(_container.Purge(_profile).Removed);   // nothing left to take, and the id still kept
        Assert.Equal(id, (await PrepareWithAsync(Hosts("192.168.1.1"))).Prepared!.ContainerId);
        Assert.Null(ShellContainer.Read(_profile, forHosts: true).RulesId);
    }

    /// <summary>A live copy holding either container refuses the purge and the delete, with neither touched.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Purge_ACopyHoldingEither_RefusesWithNeitherTouched(bool holdsHosts)
    {
        await PrepareAsync();
        await PrepareWithAsync(Hosts());
        using var other = new ShellContainer(_system, new ShellContainerOptions { Self = () => (2, 2), IsAlive = (pid, _) => _alive.Contains(pid), LiveJobs = _ => 0, TerminateJobs = _ => 0 });
        _alive.Add(2);
        var files = new WorkingDirectory(() => _work, TimeProvider.System) { ProfileDirectory = () => _profile };
        await other.PrepareAsync(ShellContainment.From(holdsHosts ? Hosts() : new AppSettingsData { ShellIsolation = true }, null, files, Host), null, CancellationToken.None);

        Assert.Equal(ShellText.IsolationProfileInUse, _container.Purge(_profile).Refusal);
        Assert.Equal((ShellText.IsolationProfileInUse, (string?)null), _container.ForgetProfile(_profile));
        Assert.Empty(_system.Deleted);
        Assert.Empty(_system.Revokes);
        Assert.True(_container.Status(_profile).HeldElsewhere);
    }

    /// <summary>The way back (2026-12-24, the user's ask): the command that takes the rules out, only while there are any, and after a purge too.</summary>
    [Fact]
    public async Task RulesRemoval_OnlyWhileThereAreRules_AndAfterAPurge()
    {
        Assert.Null(_container.RulesRemoval(_profile));
        await PrepareWithAsync(Hosts());
        Assert.Null(_container.RulesRemoval(_profile));

        string id = ApplyRules("192.168.1.1");
        Assert.Equal(IsolationHosts.RemoveCommand(id), _container.RulesRemoval(_profile));
        _container.Purge(_profile);
        Assert.Equal(IsolationHosts.RemoveCommand(id), _container.RulesRemoval(_profile));

        _firewall.Lines!.Clear();
        Assert.Null(_container.RulesRemoval(_profile));
        _firewall.Lines = null;   // unreadable: nothing is offered on a guess
        Assert.Null(_container.RulesRemoval(_profile));
    }

    /// <summary>
    /// A profile delete takes both containers; its rules, which only an administrator can remove, are answered with the line that does and never said
    /// from here, since the delete can still stop (2026-12-25, the review's #2).
    /// </summary>
    [Fact]
    public async Task ForgetProfile_TakesBoth_AndAnswersTheRulesLeft()
    {
        var notices = new List<string>();
        _container.Notice += notices.Add;
        await PrepareAsync();
        await PrepareWithAsync(Hosts());
        string id = ApplyRules("192.168.1.1");

        Assert.Equal(((string?)null, IsolationHosts.RemoveCommand(id)), _container.ForgetProfile(_profile));

        Assert.Equal(2, _system.Deleted.Count);
        Assert.Empty(notices);
    }

    [Fact]
    public async Task ForgetProfile_WithNoRules_SaysNothing()
    {
        var notices = new List<string>();
        _container.Notice += notices.Add;
        await PrepareWithAsync(Hosts());

        Assert.Equal(((string?)null, (string?)null), _container.ForgetProfile(_profile));
        Assert.Empty(notices);
    }

    private static readonly TreeResult Unplugged = new("no such drive", false, DriveMissing: true, []);

    /// <summary>
    /// 2026-12-25 (the review's #3): a grant a purge couldn't take out stays on the folder under the hosts mode's SID, which the next container takes
    /// back, so the record keeps it: named once, seen by the status, and retried by the next purge without making a container.
    /// </summary>
    [Fact]
    public async Task Purge_AFolderItCouldntReach_StaysInTheHostsRecord_AndTheNextPurgeRetries()
    {
        var notices = new List<string>();
        _container.Notice += notices.Add;
        string id = (await PrepareWithAsync(Hosts())).Prepared!.ContainerId;
        _system.RevokeResults[_work] = Unplugged;

        Assert.True(_container.Purge(_profile).Removed);

        var record = ShellContainer.Read(_profile, forHosts: true);
        Assert.Equal((null, id), (record.ContainerId, record.RulesId));
        Assert.True(Assert.Single(record.Grants).Pending);
        Assert.Equal([ShellText.IsolationRevokeFailedNotice(_work)], notices);
        Assert.True(_container.Status(_profile).AnyContainer);
        Assert.True(_container.Status(_profile, forHosts: true).AnyContainer);

        int created = _system.Created.Count;
        Assert.False(_container.Purge(_profile).Removed);   // still unplugged
        _system.RevokeResults.Clear();
        Assert.True(_container.Purge(_profile).Removed);

        Assert.Equal(_system.SidOf(ShellContainer.NamePrefix + id), _system.Revokes[^1].Sid);
        Assert.Empty(ShellContainer.Read(_profile, forHosts: true).Grants);
        Assert.Equal(id, ShellContainer.Read(_profile, forHosts: true).RulesId);
        Assert.False(_container.Status(_profile).AnyContainer);
        Assert.Equal(created, _system.Created.Count);
    }

    /// <summary>The other modes' next container has a new SID, so a purge has nothing to remember there.</summary>
    [Fact]
    public async Task Purge_OfTheOtherModes_ForgetsAFolderItCouldntReach()
    {
        await PrepareAsync();
        _system.RevokeResults[_work] = Unplugged;

        Assert.True(_container.Purge(_profile).Removed);

        Assert.Empty(ShellContainer.Read(_profile).Grants);
        Assert.False(_container.Status(_profile).AnyContainer);
    }

    /// <summary>
    /// 2026-12-25 (the review's #9): a copy that wants nothing any more but still runs a job stays a holder until the job ends, so another copy
    /// neither takes its folder out nor purges under it.
    /// </summary>
    [Fact]
    public async Task ACopyWithARunningJob_StaysAHolder_UntilTheJobEnds()
    {
        string id = (await PrepareAsync()).Prepared!.ContainerId;
        using var other = new ShellContainer(_system, new ShellContainerOptions { Self = () => (2, 2), IsAlive = (pid, _) => _alive.Contains(pid), LiveJobs = _ => 0, TerminateJobs = _ => 0 });
        _alive.Add(2);
        _busy.Add(id);

        await _container.Loaded(_profile, null);
        await _container.Idle();
        Assert.Equal(1, Assert.Single(ShellContainer.Read(_profile).Holders).Pid);
        Assert.True(Assert.Single(ShellContainer.Read(_profile).Grants).Pending);   // wanted by no one, its job still running

        await other.ReconcileProfileAsync(_profile);
        Assert.Empty(_system.Revokes);
        Assert.Equal(ShellText.IsolationProfileInUse, other.Purge(_profile).Refusal);

        _busy.Clear();
        await _container.Loaded(_profile, null);
        await _container.Idle();
        Assert.Empty(ShellContainer.Read(_profile).Holders);
        Assert.Single(_system.Revokes);
    }

    /// <summary>
    /// 2026-12-25 (the review's #18): a hosts record whose JSON broke starts a new container, and the rules made for the old one are still offered for
    /// removal, before and after a purge.
    /// </summary>
    [Fact]
    public async Task ABrokenHostsRecord_StillOffersItsRulesForRemoval()
    {
        string old = ApplyRules("192.168.1.1");
        string path = ShellContainer.RecordPath(_profile, forHosts: true);
        File.WriteAllText(path, File.ReadAllText(path)[..^20]);
        Assert.Equal(IsolationHosts.RemoveCommand(old), _container.RulesRemoval(_profile));

        string id = (await PrepareWithAsync(Hosts())).Prepared!.ContainerId;
        Assert.NotEqual(old, id);
        Assert.Equal(IsolationHosts.RemoveCommand(old), _container.RulesRemoval(_profile));

        ApplyRules("192.168.1.2");
        string both = IsolationHosts.RemoveCommand(id) + "; " + IsolationHosts.RemoveCommand(old);
        Assert.Equal(both, _container.RulesRemoval(_profile));
        _container.Purge(_profile);
        Assert.Equal(both, _container.RulesRemoval(_profile));

        File.WriteAllText(path, "{\"ContainerId\": \"" + old[..12]);   // cut inside the id: nothing to find
        Assert.Null(_container.RulesRemoval(_profile));
        File.WriteAllText(ShellContainer.RecordPath(_profile), "{\"ContainerId\": \"" + old + "\", x");
        Assert.Null(ShellContainer.Read(_profile).ContainerId);
    }

    /// <summary>The command makes the hosts mode's container when there is none, never the other modes'.</summary>
    [Fact]
    public void RulesCommand_MakesTheHostsContainerAlone()
    {
        var hosts = IsolationHosts.Read(["192.168.1.1:443"]).Hosts;
        Assert.Equal(FirewallState.RulesDiffer, _container.RulesState(_profile, hosts, false));
        Assert.Empty(_system.Created);

        string id = ApplyRules("192.168.1.1:443");

        Assert.Equal([ShellContainer.NamePrefix + id], _system.Created);
        Assert.Null(_container.Status(_profile).ContainerName);
        Assert.False(File.Exists(ShellContainer.RecordPath(_profile)));
    }
}

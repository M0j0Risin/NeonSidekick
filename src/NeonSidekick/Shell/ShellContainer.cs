using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using NeonSidekick.Diagnostics;
using NeonSidekick.Files;

namespace NeonSidekick.Shell;

/// <summary>An AppContainer prepared for a launch (2026-11-30, the shell sandboxing plan's §4): its id (the name's tail), its SID as a string, its own folder, and the network mode its capabilities follow.</summary>
public sealed record ShellPrepared(string ContainerId, string Sid, string ContainerFolder, IsolationNetwork Network)
{
    /// <summary>The container's name: <see cref="ShellContainer.NamePrefix"/> and the id.</summary>
    public string ContainerName => ShellContainer.NamePrefix + ContainerId;

    /// <summary>The container's <c>Temp</c>, which <c>TEMP</c>/<c>TMP</c> point at and <c>execute_code</c>'s runs go under.</summary>
    public string TempFolder => Path.Combine(ContainerFolder, "Temp");

    /// <summary>
    /// Asked by <see cref="ShellRunner"/> as the last step before the process, once its hold is up (<see cref="ShellWatch.Starting"/>): the refusal, or
    /// null to go on (2026-12-26, the review's #1). A removal of the <c>hosts</c> rules may have begun since the prepare, and <c>execute_code</c> writes its
    /// files in between. Each prepare's own, never the cached one's; null where no rules hold the container.
    /// </summary>
    public Func<string?>? StartRefusal { get; init; }
}

/// <summary>The facts <see cref="ShellContainer"/> reads about processes, its lock and its time (2026-11-30): real ones by default, the tests' fakes otherwise.</summary>
public sealed record ShellContainerOptions
{
    /// <summary>This copy's identity: its process id and start time (UTC ticks), so a reused id never passes for it.</summary>
    public Func<(int Pid, long Started)> Self { get; init; } = SelfHere;

    /// <summary>Whether a holder (id, start ticks) is still running.</summary>
    public Func<int, long, bool> IsAlive { get; init; } = AliveHere;

    /// <summary>How many of this copy's jobs of a container still hold a process (<see cref="ShellWatch.JobsOf"/>).</summary>
    public Func<string, int> LiveJobs { get; init; } = id => ShellWatch.JobsOf(id).Count;

    /// <summary>How many starts of a container this copy is in the middle of (<see cref="ShellWatch.StartsOf"/>): not a job with a process yet.</summary>
    public Func<string, int> Starts { get; init; } = ShellWatch.StartsOf;

    /// <summary>Ends a container's jobs before its profile is deleted (<see cref="ShellWatch.TerminateJobsOf"/>).</summary>
    public Func<string, int> TerminateJobs { get; init; } = ShellWatch.TerminateJobsOf;

    /// <summary>Takes the record's lock at a path: null when another copy held it past the wait (or the wait was stopped).</summary>
    public Func<string, TimeSpan, Func<bool>, IDisposable?> TakeLock { get; init; } = TakeLockHere;

    /// <summary>Windows Firewall, for <c>hosts</c>'s rules (2026-12-24); null reads as unreadable, so <c>hosts</c> with hosts listed refuses.</summary>
    public IFirewallSystem? Firewall { get; init; }

    /// <summary>Runs the rules' command as administrator (2026-12-25); null where nothing can, and the hosts page then only copies it.</summary>
    public IElevatedPowerShell? Elevated { get; init; }

    /// <summary>How long a start waits on another copy's lock before <see cref="ShellText.IsolationBusy"/>.</summary>
    public TimeSpan LockWait { get; init; } = ShellContainer.LockWait;

    private static (int Pid, long Started) SelfHere()
    {
        using var self = Process.GetCurrentProcess();
        return (self.Id, self.StartTime.ToUniversalTime().Ticks);
    }

    private static bool AliveHere(int pid, long started)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return Math.Abs(process.StartTime.ToUniversalTime().Ticks - started) < TimeSpan.TicksPerSecond;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            return false;
        }
    }

    private static IDisposable? TakeLockHere(string path, TimeSpan limit, Func<bool> stop) =>
        Updates.UpdateLock.TryExclusiveRetrying(path, limit, Thread.Sleep, out _, stop);
}

/// <summary>A granted folder as the status shows it: the path (absolute), modify or read, and whether its removal waits on a running job.</summary>
public sealed record ShellStatusGrant(string Folder, bool Modify, bool Pending);

/// <summary>
/// Shell isolation's Windows machinery (2026-11-30, the shell sandboxing plan's §4): one instance per process, built by <c>Program</c> over
/// <see cref="WindowsShellContainerSystem"/> (null off Windows), its reconcile worker and caches fields, so each test builds its own over fakes.
/// <list type="bullet">
/// <item><see cref="PrepareAsync"/>, awaited by each start site before <see cref="ShellRunner.Start"/>, never inside it: makes or finds the
/// profile's container, grants the working folder (modify) and the read folders (read and execute), writing the record before each entry, and
/// sets <see cref="ShellContainment.Prepared"/>. Cancellable; a grant already begun finishes on its own (the record names it).</item>
/// <item>Reconciling, not events: at start, a profile switch, a settings change, a reset and a container's last job ending, the record is
/// compared with what every live copy wants and the extra entries are removed, a folder a live job of the container may still use kept
/// pending.</item>
/// <item><c>hosts</c> (2026-12-24) is a second container with a record of its own, held to <i>Isolation hosts</i> by firewall rules that only an
/// administrator can make: they are read before every start, ahead of the prepared cache, and a mismatch refuses, never falling back to <c>lan</c>.
/// Every reconcile runs both records, the mode in use with its want and the other with none.</item>
/// <item>Two copies on one profile: the record lists its holders, and every read-modify-write runs under <c>shell-isolation.lock</c>
/// (a lock file, not a <c>Local\</c> mutex, which is per logon session), in <c>Task.Run</c>, up to <see cref="LockWait"/>.</item>
/// </list>
/// </summary>

/// <summary>A live copy holding the profile's isolation: its pid and whether it is this copy.</summary>
public sealed record ShellStatusHolder(int Pid, bool Self);

/// <summary>
/// What the profile's isolation holds now (2026-12-01, the <c>/shell</c> item: the isolation page's footer and <c>/shell doctor</c>'s head): the
/// container (null for none yet), its folder when known, the grants and the live holders. Read from the record without the lock file.
/// <paramref name="Other"/> (2026-12-24) is the container of the modes not in use when there is one: <c>hosts</c> has its own.
/// </summary>
public sealed record ShellIsolationStatus(string? ContainerName, string? ContainerFolder, IReadOnlyList<ShellStatusGrant> Grants, IReadOnlyList<ShellStatusHolder> Holders,
    ShellIsolationStatus? Other = null)
{
    /// <summary>Folders a purge couldn't take its entry out of, with no container now (2026-12-25, the review's #3): the next purge tries them again.</summary>
    public bool KeptGrants => ContainerName is null && Grants.Count > 0;

    /// <summary>Whether a purge has anything to take.</summary>
    public bool AnyContainer => ContainerName is not null || KeptGrants || Other is not null;

    /// <summary>Whether another live copy holds either container, which refuses a purge.</summary>
    public bool HeldElsewhere => Holders.Any(holder => !holder.Self) || Other?.HeldElsewhere == true;

    /// <summary>No record, or one naming no container.</summary>
    public static readonly ShellIsolationStatus None = new(null, null, [], []);
}

/// <summary><see cref="ShellContainer.Purge"/>'s outcome: the refusal (another copy holds it), whether a container was there, and a leftover's name.</summary>
public sealed record ShellPurgeResult(string? Refusal, bool Removed, string? Leftover);

public sealed partial class ShellContainer : IDisposable
{
    /// <summary>The container name's prefix; the profile's id follows (names are at most 64 characters of <c>[-_. A-Za-z0-9]</c>).</summary>
    public const string NamePrefix = "NeonSidekick.Shell.";

    /// <summary>The record's file name under a profile's <c>configs</c>.</summary>
    public const string RecordName = "shell-isolation.json";

    /// <summary><c>hosts</c>'s record beside it (2026-12-24), under the same lock.</summary>
    public const string HostsRecordName = "shell-isolation-hosts.json";

    /// <summary>The lock's file name beside it; never deleted.</summary>
    public const string LockName = "shell-isolation.lock";

    /// <summary>How long a start waits on another copy's lock: past a large first grant.</summary>
    public static readonly TimeSpan LockWait = TimeSpan.FromMinutes(5);

    private readonly IShellContainerSystem _system;
    private readonly ShellContainerOptions _options;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Lock _state = new();
    private readonly Dictionary<string, (string Sid, string Folder)> _containers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ShellPrepared> _prepared = new(StringComparer.OrdinalIgnoreCase);
    private Task _worker = Task.CompletedTask;
    private (string Profile, ShellIsolationWant? Want, bool Hold)? _loaded;
    private readonly HashSet<string> _missingNoticed = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _rulesGoing = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _removalsBegun = new(StringComparer.OrdinalIgnoreCase);
    private bool _disposed;

    public ShellContainer(IShellContainerSystem system, ShellContainerOptions? options = null)
    {
        _system = system ?? throw new ArgumentNullException(nameof(system));
        _options = options ?? new ShellContainerOptions();
        ShellWatch.ContainerEmptied += OnContainerEmptied;
    }

    /// <summary>Notices for the user (a grant that couldn't reach part of a tree, an entry that couldn't be taken out): the screen queues them. Raised on the worker's or a launch's thread.</summary>
    public event Action<string>? Notice;

    /// <summary>The lower rule's status while the worker grants ahead (a <c>/cwd</c>'s new folder); null for none.</summary>
    public Func<string, IDisposable>? Preparing { get; set; }

    /// <summary>
    /// The start sites' one call (2026-11-30): <paramref name="containment"/>'s AppContainer prepared, or the refusal's sentence. Nothing to do
    /// for any other backend; with no <paramref name="container"/> (a host that built none) nothing is prepared and <see cref="ShellRunner.Start"/>
    /// refuses, failing closed. A cancel while it waits returns <see cref="ShellText.IsolationPrepareCancelled"/>; a grant already begun finishes
    /// on its own, the record naming it.
    /// </summary>
    public static async Task<string?> PrepareOrRefuseAsync(ShellContainer? container, ShellContainment containment, Func<string, IDisposable>? preparing, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(containment);
        if (containment.Backend != ShellBackend.AppContainer || container is null)
        {
            return null;
        }

        try
        {
            await container.PrepareAsync(containment, preparing, cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (ShellStartException ex)
        {
            return ex.Message;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return ShellText.IsolationPrepareCancelled;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // 2026-12-03 (the review's #1): a record that exists but can't be read refuses, never reads as "none" (a new container).
            DiagnosticLog.Warn(ShellKinds.Category, "isolation: the record couldn't be read or written: " + ex.Message);
            return ShellText.IsolationRecordUnreadable(ex.Message);
        }
    }

    /// <summary>The record's path for <paramref name="profileFolder"/>, or <c>hosts</c>'s.</summary>
    public static string RecordPath(string profileFolder, bool forHosts = false) => Path.Combine(profileFolder, "configs", forHosts ? HostsRecordName : RecordName);

    /// <summary>The lock's path for <paramref name="profileFolder"/>.</summary>
    public static string LockPath(string profileFolder) => Path.Combine(profileFolder, "configs", LockName);

    /// <summary>
    /// Prepares <paramref name="containment"/>'s AppContainer (a no-op for any other backend): waits on a pending reconcile, then under the
    /// record's lock makes or finds the container and grants what the launch wants, holding <paramref name="preparing"/>'s status while there is
    /// real work (a first grant, a wait on another copy's lock). Throws <see cref="ShellStartException"/> with the refusal's sentence.
    /// </summary>
    public async Task PrepareAsync(ShellContainment containment, Func<string, IDisposable>? preparing, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(containment);
        if (containment.Backend != ShellBackend.AppContainer || containment.Isolation is not { } want)
        {
            return;
        }

        if (want.Refusal is { } refusal)
        {
            throw new ShellStartException(refusal);
        }

        string profile = want.ProfileFolder ?? throw new ShellStartException(ShellText.IsolationUnavailable);
        if (want.HostsProblem is { } problem)
        {
            throw new ShellStartException(ShellText.IsolationHostsUnreadable(problem));
        }

        // The hosts mode's rules on every start, ahead of the cached answer (2026-12-24): an administrator's prompt can change them at any time, and the
        // container's capability opens the whole local network without them.
        int removals = await RefuseUnlessHeldAsync(want, profile, cancellationToken).ConfigureAwait(false);

        Task pending;
        lock (_state)
        {
            pending = _worker;
        }

        bool waited = !pending.IsCompleted;
        if (waited)
        {
            using var _ = preparing?.Invoke(ShellText.IsolationPreparing(want.WorkingFolder));
            await pending.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        string key = CacheKey(want);
        ShellPrepared? prepared;
        lock (_state)
        {
            _prepared.TryGetValue(key, out prepared);
        }

        if (prepared is null)
        {
            waited = true;
            prepared = await Task.Run(() => PrepareLocked(want, profile, key, preparing, cancellationToken), cancellationToken).ConfigureAwait(false);
        }

        // Again as the last step after any wait (2026-12-24, the review's #4): another copy's lock and a large grant take minutes, and the rules can go
        // in between. A cached start with nothing to wait on keeps its one read.
        if (waited)
        {
            removals = await RefuseUnlessHeldAsync(want, profile, cancellationToken).ConfigureAwait(false);
        }

        // On a copy: the cached answer serves later starts, whose rules were read at another moment.
        containment.Prepared = want.Hosts is { Count: > 0 } hosts
            ? prepared with { StartRefusal = () => StartRefusal(profile, hosts, want.HostsInternet, removals) }
            : prepared;
    }

    /// <summary>
    /// Throws the refusal unless the firewall holds <paramref name="want"/>'s hosts now; nothing to hold without any. While a prompt to remove the rules
    /// is open (2026-12-25) they still match, but a command started now would be running when they go. The read is slow enough for a whole removal to
    /// begin and end inside it, its answer then a match that is over (2026-12-26, the review's #1), so one begun meanwhile has them read again. Answers
    /// the removals begun before the read, which <see cref="StartRefusal"/> compares.
    /// </summary>
    private async Task<int> RefuseUnlessHeldAsync(ShellIsolationWant want, string profile, CancellationToken cancellationToken)
    {
        if (want.Hosts is not { Count: > 0 } hosts)
        {
            return 0;
        }

        while (true)
        {
            var (going, begun) = Removals(profile);
            if (going)
            {
                throw new ShellStartException(ShellText.IsolationRulesGoingRefusal);
            }

            var state = await RulesStateAsync(profile, hosts, want.HostsInternet, cancellationToken).ConfigureAwait(false);
            var (goingNow, begunNow) = Removals(profile);
            if (goingNow)
            {
                throw new ShellStartException(ShellText.IsolationRulesGoingRefusal);
            }

            if (begunNow != begun)
            {
                continue;
            }

            return state == FirewallState.Match ? begun : throw new ShellStartException(ShellText.IsolationFirewallRefusal(state));
        }
    }

    /// <summary>
    /// <see cref="ShellPrepared.StartRefusal"/>: refused while a removal's prompt is open, and after one that began since <paramref name="removals"/> was
    /// counted unless the rules still match. The start's hold is up already, so a removal begun from here on finds it (<see cref="RulesInUse"/>): the
    /// removal marks itself and then looks for starts, the start holds and then looks for the mark, and one of the two always sees the other.
    /// </summary>
    private string? StartRefusal(string profile, IReadOnlyList<IsolationHost> hosts, bool internet, int removals)
    {
        var (going, begun) = Removals(profile);
        if (going)
        {
            return ShellText.IsolationRulesGoingRefusal;
        }

        return begun != removals && RulesState(profile, hosts, internet) is not FirewallState.Match and var state ? ShellText.IsolationFirewallRefusal(state) : null;
    }

    /// <summary>Whether a removal's prompt is open for <paramref name="profileFolder"/>, and how many removals have begun, read together.</summary>
    private (bool Going, int Begun) Removals(string profileFolder)
    {
        string profile = Full(profileFolder);
        lock (_state)
        {
            return (_rulesGoing.Contains(profile), _removalsBegun.GetValueOrDefault(profile));
        }
    }

    /// <summary>
    /// The mode whose capabilities <paramref name="want"/>'s container gets. Under <c>hosts</c>: the local network only with hosts listed (2026-12-24: an
    /// empty list needs no rules then), the internet only with <i>Beyond this list</i> on (2026-12-25), each on its own.
    /// </summary>
    private static IsolationNetwork Capabilities(ShellIsolationWant want) => (want.Network, want.Hosts is { Count: > 0 }, want.HostsInternet) switch
    {
        (not IsolationNetwork.Hosts, _, _) => want.Network,
        (_, true, true) => IsolationNetwork.Both,
        (_, true, false) => IsolationNetwork.Hosts,
        (_, false, true) => IsolationNetwork.Internet,
        _ => IsolationNetwork.None,
    };

    private ShellPrepared PrepareLocked(ShellIsolationWant want, string profile, string key, Func<string, IDisposable>? preparing, CancellationToken cancellationToken)
    {
        IDisposable? status = null;
        try
        {
            _gate.Wait(cancellationToken);
            try
            {
                using var held = Lock(profile, () => status ??= preparing?.Invoke(ShellText.IsolationPreparing(want.WorkingFolder)), cancellationToken);
                bool forHosts = want.Network == IsolationNetwork.Hosts;
                var record = Read(profile, forHosts);
                var (sid, folder) = Container(IdOf(record, profile, forHosts));
                // A link the container planted where the app writes is taken out first (2026-12-03, the review's #51): the app's writes never follow it.
                try
                {
                    ContainerLinks.Unlink(Path.Combine(folder, "Temp"));
                }
                catch (IOException ex)
                {
                    throw new ShellStartException(ShellText.IsolationGrantFailed(Path.Combine(folder, "Temp"), ex.Message));
                }

                Directory.CreateDirectory(Path.Combine(folder, "Temp"));
                // The package caches and tool folders isolated launches point at (2026-12-01, IsolatedToolFolders; per working folder since
                // 2026-12-03): made here, never in Start.
                IsolatedToolFolders.Ensure(folder, want.WorkingFolder);
                var wanted = Wanted(want);
                SetSelf(record, profile, wanted);
                foreach (var (path, modify) in wanted)
                {
                    GrantIfMissing(record, profile, forHosts, record.ContainerId!, sid, path, modify, () => status ??= preparing?.Invoke(ShellText.IsolationPreparing(path)));
                }

                Write(profile, record, forHosts);
                var prepared = new ShellPrepared(record.ContainerId!, sid, folder, Capabilities(want));
                DiagnosticLog.Info(ShellKinds.Category, ShellText.IsolationLogLine(prepared.ContainerName, want.WorkingFolder, want.Network, want.HostsInternet));
                lock (_state)
                {
                    _prepared[key] = prepared;
                }

                return prepared;
            }
            finally
            {
                _gate.Release();
            }
        }
        finally
        {
            status?.Dispose();
        }
    }

    /// <summary>The record's container id, made and written first when there is none; <c>hosts</c>'s takes back the id its firewall rules were made for.</summary>
    private static string IdOf(ShellIsolationRecord record, string profile, bool forHosts)
    {
        if (record.ContainerId is null)
        {
            record.ContainerId = record.RulesId ?? Guid.NewGuid().ToString("N");
            record.RulesId = null;
            Write(profile, record, forHosts);
        }

        return record.ContainerId;
    }

    // ── The hosts mode's firewall rules (2026-12-24) ─────────────────────────────────

    /// <summary>
    /// Whether Windows Firewall holds <c>hosts</c>'s container to <paramref name="hosts"/> now, the internet with them or not. Reads the service, COM and the registry (some tens
    /// of milliseconds), so callers run it off the screen's thread. A record that can't be read is a mismatch.
    /// </summary>
    public FirewallState RulesState(string profileFolder, IReadOnlyList<IsolationHost> hosts, bool internet)
    {
        ArgumentNullException.ThrowIfNull(profileFolder);
        ArgumentNullException.ThrowIfNull(hosts);
        try
        {
            string? id = RulesIdOf(Read(profileFolder, forHosts: true));
            return FirewallRules.Check(_options.Firewall, id, id is null ? null : _system.Find(NamePrefix + id).Sid, hosts, internet);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Warn(ShellKinds.Category, "isolation: the record of the hosts rules couldn't be read: " + ex.Message);
            return FirewallState.RulesDiffer;
        }
    }

    /// <summary>
    /// <see cref="RulesState"/> off the caller's thread, left at once on a cancel (2026-12-24, the review's #8): the read itself can't be stopped, so it
    /// ends on its own behind.
    /// </summary>
    public Task<FirewallState> RulesStateAsync(string profileFolder, IReadOnlyList<IsolationHost> hosts, bool internet, CancellationToken cancellationToken) =>
        Task.Run(() => RulesState(profileFolder, hosts, internet), CancellationToken.None).WaitAsync(cancellationToken);

    /// <summary>
    /// The PowerShell that sets the rules for <paramref name="hosts"/> (<see cref="IsolationHosts.AdminCommand"/>), <c>hosts</c>'s container made when
    /// there is none, since the rules name it; null and why when that failed. Off the screen's thread: it can wait on another copy's lock, which a
    /// cancel ends (<see cref="OperationCanceledException"/>).
    /// </summary>
    public (string? Command, string? Error) RulesCommand(string profileFolder, IReadOnlyList<IsolationHost> hosts, bool internet, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profileFolder);
        ArgumentNullException.ThrowIfNull(hosts);
        _gate.Wait(cancellationToken);
        try
        {
            using var held = Lock(profileFolder, () => null, cancellationToken);
            var record = Read(profileFolder, forHosts: true);
            string id = IdOf(record, profileFolder, forHosts: true);
            return (IsolationHosts.AdminCommand(id, Container(id).Sid, hosts, internet), null);
        }
        catch (Exception ex) when (ex is ShellStartException or IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Warn(ShellKinds.Category, "isolation: the firewall command couldn't be made: " + ex.Message);
            return (null, ex is ShellStartException ? ShellCheck.StripError(ex.Message).TrimEnd('.') : ShellText.IsolationForgetFailed(ex.Message));
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// The PowerShell that takes <c>hosts</c>'s firewall rules out (<see cref="IsolationHosts.RemoveCommand"/>), or null when none are there: found by
    /// the container's group, whatever the list says now, and after a purge by the id kept for them (2026-12-24, the user's ask: a way back). Those of a
    /// record that broke too (2026-12-25, the review's #18). Reads the registry, so callers run it off the screen's thread.
    /// </summary>
    public string? RulesRemoval(string profileFolder)
    {
        ArgumentNullException.ThrowIfNull(profileFolder);
        try
        {
            return RulesRemovalOf(Read(profileFolder, forHosts: true));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Warn(ShellKinds.Category, "isolation: the record of the hosts rules couldn't be read: " + ex.Message);
            return null;
        }
    }

    /// <summary>
    /// Why <c>hosts</c>'s rules can't be taken out now, as a clause, or null (2026-12-25): a command still running in its container keeps the local
    /// network's capability, and without the rules all of it would be open to that command; another copy may be running one. Every container the removal
    /// covers counts (2026-12-26, the review's #2), and a start still on its way (#1), looked for before the jobs, as it turns into one. A record whose
    /// JSON broke forgets the other copies until each saves it again, so their commands go unseen meanwhile. Off the screen's thread.
    /// </summary>
    public string? RulesInUse(string profileFolder)
    {
        ArgumentNullException.ThrowIfNull(profileFolder);
        try
        {
            var record = Read(profileFolder, forHosts: true);
            return record.Holders.Any(holder => !IsSelf(holder) && _options.IsAlive(holder.Pid, holder.Started)) ? ShellText.IsolationProfileInUse
                : RuleIdsOf(record).Any(id => _options.Starts(id) > 0 || _options.LiveJobs(id) > 0) ? ShellText.HostsRulesJobRunning
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Warn(ShellKinds.Category, "isolation: the record of the hosts rules couldn't be read: " + ex.Message);
            return ShellText.IsolationForgetFailed(ex.Message);
        }
    }

    /// <summary>Whether <see cref="RunRulesAsync"/> has a way to ask an administrator.</summary>
    public bool CanRunRules => _options.Elevated is not null;

    /// <summary>
    /// Runs one of the rules' commands as administrator (2026-12-25, the user's ask), the task ending when it has. One that <paramref name="removes"/> them
    /// is refused while they are in use (<see cref="RulesInUse"/>), and for as long as its prompt is open <c>hosts</c> commands of this profile are
    /// refused (<see cref="RulesGoing"/>), marked before the check so none starts between the two. The mark is this copy's alone: another copy, or this
    /// one started again, doesn't know of the prompt; accepted, as a pasted remove command has the same limit.
    /// </summary>
    public async Task<ElevatedRun> RunRulesAsync(string profileFolder, string command, bool removes)
    {
        ArgumentNullException.ThrowIfNull(profileFolder);
        var elevated = _options.Elevated ?? throw new InvalidOperationException("nothing here asks an administrator");
        if (!removes)
        {
            return await elevated.RunAsync(command).ConfigureAwait(false);
        }

        string profile = Full(profileFolder);
        lock (_state)
        {
            _rulesGoing.Add(profile);
            _removalsBegun[profile] = _removalsBegun.GetValueOrDefault(profile) + 1;
        }

        try
        {
            return await Task.Run(() => RulesInUse(profileFolder)).ConfigureAwait(false) is { } why
                ? new ElevatedRun(ElevatedOutcome.Refused, Reason: why)
                : await elevated.RunAsync(command).ConfigureAwait(false);
        }
        finally
        {
            lock (_state)
            {
                _rulesGoing.Remove(profile);
            }
        }
    }

    /// <summary>Whether a prompt to remove <paramref name="profileFolder"/>'s rules is open in this copy.</summary>
    public bool RulesGoing(string profileFolder)
    {
        ArgumentNullException.ThrowIfNull(profileFolder);
        return Removals(profileFolder).Going;
    }

    private static string? RulesIdOf(ShellIsolationRecord record) => record.ContainerId ?? record.RulesId;

    /// <summary>Every id whose rules a removal takes out: the container's (or the one a purge kept for it) and those a broken record left.</summary>
    private static List<string> RuleIdsOf(ShellIsolationRecord record) =>
        [.. new[] { RulesIdOf(record) }.Concat(record.LeftRules ?? []).OfType<string>().Distinct(StringComparer.Ordinal)];

    /// <summary>One line taking out the rules of every id <paramref name="record"/> names that has any, or null.</summary>
    private string? RulesRemovalOf(ShellIsolationRecord record)
    {
        var ids = RuleIdsOf(record);
        if (ids.Count == 0)
        {
            return null;
        }

        var rules = _options.Firewall?.Rules();
        var left = ids.Where(id => FirewallRules.AnyOf(rules, id)).Select(IsolationHosts.RemoveCommand).ToList();
        return left.Count == 0 ? null : string.Join("; ", left);
    }

    /// <summary>
    /// The folders <paramref name="want"/> needs granted, each with its access: the working folder (modify) unless its volume keeps no
    /// permissions (nothing to grant, and nothing there is held back from a container either), and each read folder (read and execute) unless
    /// every app container may read it already (2026-12-01: an administrator's install opened once with
    /// <see cref="ShellText.OpenToContainersCommand"/>, which its user couldn't have granted).
    /// </summary>
    private List<(string Path, bool Modify)> Wanted(ShellIsolationWant want)
    {
        var wanted = new List<(string Path, bool Modify)>();
        string working = Full(want.WorkingFolder);
        if (!want.NoPersistentAcls)
        {
            wanted.Add((working, true));
        }

        foreach (string read in want.ReadFolders)
        {
            if (string.IsNullOrWhiteSpace(read) || _system.Volume(read).NoPersistentAcls)
            {
                continue;
            }

            // 2026-12-03 (the review's #42): the working folder's modify entry covers a read folder equal to it or inside it.
            if (WorkingDirectory.IsInside(working, Full(read)))
            {
                continue;
            }

            if (_system.Access(read).AppPackagesRead)
            {
                DiagnosticLog.Debug(ShellKinds.Category, $"isolation: {read} is open to every app container already; no grant");
                continue;
            }

            wanted.Add((Full(read), false));
        }

        return wanted;
    }

    /// <summary>
    /// Grants <paramref name="path"/> when the record lacks it: the entry written first, then the entry set; a failure takes the entry out again and
    /// refuses the start. A read folder that isn't there (2026-12-03, the review's #40: deleted, or its drive unplugged) is skipped with a notice
    /// once per folder instead; the working folder's still refuses.
    /// </summary>
    private void GrantIfMissing(ShellIsolationRecord record, string profile, bool forHosts, string containerId, string sid, string path, bool modify, Func<IDisposable?> showStatus)
    {
        var (folder, relative) = KeyOf(profile, path);
        var existing = record.Grants.FirstOrDefault(entry => entry.Modify == modify && SameKey(entry, folder, relative));
        if (existing is not null)
        {
            existing.Pending = false;
            return;
        }

        showStatus();
        var entry = new ShellGrantEntry { Folder = folder, Relative = relative, Modify = modify };
        record.Grants.Add(entry);
        Write(profile, record, forHosts);
        var result = _system.Grant(path, sid, modify);
        if (!result.Ok)
        {
            record.Grants.Remove(entry);
            Write(profile, record, forHosts);
            if (!modify && (result.RootMissing || result.DriveMissing))
            {
                DiagnosticLog.Info(ShellKinds.Category, $"isolation: read folder {path} isn't there; skipped");
                bool first;
                lock (_state)
                {
                    first = _missingNoticed.Add(path);
                }

                if (first)
                {
                    Notice?.Invoke(ShellText.IsolationReadFolderMissing(path));
                }

                return;
            }

            throw new ShellStartException(!modify && !_system.Access(path).CanChangePermissions
                ? ShellText.IsolationReadFolderNeedsAdmin(path)
                : ShellText.IsolationGrantFailed(path, result.RootError ?? "unknown"));
        }

        DiagnosticLog.Info(ShellKinds.Category, $"isolation: granted {(modify ? "modify" : "read")} on {path} to container {NamePrefix}{containerId}");
        if (result.Skipped.Count > 0)
        {
            DiagnosticLog.Warn(ShellKinds.Category, $"isolation: {result.Skipped.Count.ToString(CultureInfo.InvariantCulture)} items under {path} not granted, first: {string.Join(", ", result.Skipped.Take(3).Select(node => node.Path))}");
            Notice?.Invoke(ShellText.IsolationGrantSkipped(result.Skipped.Count, path, result.Skipped[0].Path));
        }
    }

    // ── Reconciling ──────────────────────────────────────────────────────────

    /// <summary>
    /// Records the loaded profile and what isolation wants there (null while it is off), and queues its reconcile: the screen's and headless's
    /// call at start and on every settings change (an <c>AppSettings.Changed</c> handler, which only queues). A switch passes the old profile too,
    /// which is reconciled for this copy's leaving. <paramref name="hold"/> (2026-12-01, the user's pick: <i>Shell policy</i> off, when no
    /// shell command can run) leaves the loaded profile's record as it is: nothing granted ahead, nothing taken out, so an off-and-on of the
    /// policy never walks the tree twice; the reconcile after the policy comes back on catches up.
    /// </summary>
    public Task Loaded(string profileFolder, ShellIsolationWant? want, string? previousProfile = null, bool hold = false)
    {
        ArgumentNullException.ThrowIfNull(profileFolder);
        lock (_state)
        {
            _loaded = (profileFolder, want, hold);
            foreach (string stale in _prepared.Keys.ToList())
            {
                _prepared.Remove(stale);
            }
        }

        if (previousProfile is not null && !string.Equals(Full(previousProfile), Full(profileFolder), StringComparison.OrdinalIgnoreCase))
        {
            _ = Queue(previousProfile, null);
        }

        return hold ? Queue(profileFolder, want, hold: true) : Queue(profileFolder, want);
    }

    /// <summary>
    /// Reconciles another profile now (a <c>/profile reset &lt;name&gt;</c> of a profile that isn't loaded): its record against its live holders,
    /// this copy holding nothing there.
    /// </summary>
    public Task ReconcileProfileAsync(string profileFolder) => Queue(profileFolder, null);

    private Task Queue(string profileFolder, ShellIsolationWant? want, bool hold = false)
    {
        lock (_state)
        {
            _worker = _worker.ContinueWith(_ => ReconcileNow(profileFolder, want, hold), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
            return _worker;
        }
    }

    /// <summary>The worker's step: a profile's two records in turn, the mode in use with its want, the other with none, so a switch to or from
    /// <c>hosts</c> takes the left container's grants out once its jobs end (2026-12-24).</summary>
    private void ReconcileNow(string profileFolder, ShellIsolationWant? want, bool hold)
    {
        bool forHosts = want?.Network == IsolationNetwork.Hosts;
        ReconcileRecord(profileFolder, !forHosts, null, hold);
        ReconcileRecord(profileFolder, forHosts, want, hold);
    }

    /// <summary>One record's reconcile under the profile's lock; every failure logged, never thrown.</summary>
    private void ReconcileRecord(string profileFolder, bool forHosts, ShellIsolationWant? want, bool hold)
    {
        if (_disposed || hold || !File.Exists(RecordPath(profileFolder, forHosts)) && want is null)
        {
            if (hold && !_disposed)
            {
                DiagnosticLog.Debug(ShellKinds.Category, "isolation: held for " + profileFolder + " (Shell policy is off)");
            }

            return;
        }

        IDisposable? status = null;
        try
        {
            _gate.Wait();
            try
            {
                using var held = Lock(profileFolder, () => null, CancellationToken.None);
                var record = Read(profileFolder, forHosts);
                // 2026-12-26 (the review's #5): a copy whose drive keeps no permissions wants no folder at all and is still a holder, its isolated
                // commands running under this record; only one with isolation off here, or refused, is leaving.
                var wanted = want is null || want.Refusal is not null ? null : Wanted(want);
                // 2026-12-25 (the review's #9): a copy that wants nothing here any more but still runs a job stays a holder until the job ends
                // (OnContainerEmptied queues the reconcile that drops it), or another copy would revoke or purge under the job. Its own folders
                // aren't kept for it: they read as pending.
                bool ownJobs = record.ContainerId is { } id && _options.LiveJobs(id) > 0;
                bool leaving = wanted is null;
                SetSelf(record, profileFolder, wanted, keepOwn: leaving && ownJobs);
                // 2026-12-03 (the review's #43): another live copy may run jobs of the container too (SetSelf left only live holders), so an
                // unheld entry stays pending while one runs; the copy that reconciles after it revokes.
                bool liveJobs = record.ContainerId is not null && (ownJobs || record.Holders.Any(holder => !IsSelf(holder)));
                var keep = new HashSet<string>(record.Holders.Where(holder => !leaving || !IsSelf(holder)).SelectMany(holder => holder.Folders), StringComparer.OrdinalIgnoreCase);
                foreach (var entry in record.Grants.ToList())
                {
                    if (!record.Grants.Contains(entry))
                    {
                        continue;   // taken out with an overlapping revoke (Revoke)
                    }

                    if (keep.Contains(HolderKey(entry.Modify, entry.Folder, entry.Relative)))
                    {
                        entry.Pending = false;
                        continue;
                    }

                    if (liveJobs)
                    {
                        entry.Pending = true;
                        continue;
                    }

                    Revoke(record, profileFolder, forHosts, entry);
                }

                if (record.ContainerId is not null && wanted is { Count: > 0 })
                {
                    var (sid, _) = Container(record.ContainerId);
                    foreach (var (path, modify) in wanted)
                    {
                        try
                        {
                            GrantIfMissing(record, profileFolder, forHosts, record.ContainerId, sid, path, modify, () => status ??= Preparing?.Invoke(ShellText.IsolationPreparing(path)));
                        }
                        catch (ShellStartException ex)
                        {
                            // Granted ahead only: the launch asks again and refuses with this sentence.
                            DiagnosticLog.Warn(ShellKinds.Category, ex.Message);
                        }
                    }
                }

                Write(profileFolder, record, forHosts);
            }
            finally
            {
                _gate.Release();
            }
        }
        catch (Exception ex) when (ex is ShellStartException or IOException or UnauthorizedAccessException or JsonException)
        {
            DiagnosticLog.Warn(ShellKinds.Category, "isolation: reconcile of " + profileFolder + " failed: " + ex.Message);
        }
        finally
        {
            status?.Dispose();
            lock (_state)
            {
                foreach (string key in _prepared.Keys.Where(key => key.StartsWith(Full(profileFolder) + "|", StringComparison.OrdinalIgnoreCase)).ToList())
                {
                    _prepared.Remove(key);
                }
            }
        }
    }

    /// <summary>
    /// Takes <paramref name="entry"/> out of its folder: done → out of the record; the folder gone on a volume that's there → out of the record, its
    /// entries went with it (or moved along unseen), logged; the drive gone → kept quietly for when it's back; refused → kept, logged, and a notice.
    /// A done revoke (2026-12-03, the review's #42) also takes out of the record every other entry whose folder overlaps it (equal, inside or
    /// holding it): the tree revoke stripped their entries too, and the grants after it make the still-wanted ones again.
    /// With no container but <c>hosts</c>'s kept id (2026-12-25, the review's #3) the SID is found by its name, never by making the container again.
    /// <paramref name="sayDrive"/> (a purge's) names a folder whose drive is gone too.
    /// </summary>
    private void Revoke(ShellIsolationRecord record, string profileFolder, bool forHosts, ShellGrantEntry entry, bool sayDrive = false)
    {
        string? sid = record.ContainerId is { } id ? Container(id).Sid : RulesIdOf(record) is { } kept ? _system.Find(NamePrefix + kept).Sid : null;
        if (sid is null)
        {
            if (RulesIdOf(record) is null)
            {
                record.Grants.Remove(entry);   // no container it could name
            }

            return;
        }

        string path = PathOf(profileFolder, entry);
        var result = _system.Revoke(path, sid);
        if (result.Ok)
        {
            record.Grants.Remove(entry);
            record.Grants.RemoveAll(other => Overlaps(Full(PathOf(profileFolder, other)), Full(path)));
            Write(profileFolder, record, forHosts);
            DiagnosticLog.Info(ShellKinds.Category, $"isolation: took the entry out of {path}");
            if (result.Skipped.Count > 0)
            {
                Notice?.Invoke(ShellText.IsolationRevokeFailedNotice(path));
            }
        }
        else if (result.RootMissing)
        {
            record.Grants.Remove(entry);
            Write(profileFolder, record, forHosts);
            DiagnosticLog.Info(ShellKinds.Category, $"isolation: {path} is gone; its entries went with it (a folder moved on the same volume carries them along)");
        }
        else if (result.DriveMissing)
        {
            DiagnosticLog.Info(ShellKinds.Category, $"isolation: {path}'s drive isn't there; its entry waits for it");
            if (sayDrive)
            {
                Notice?.Invoke(ShellText.IsolationRevokeFailedNotice(path));
            }
        }
        else
        {
            DiagnosticLog.Warn(ShellKinds.Category, $"isolation: couldn't take the entry out of {path}: {result.RootError}");
            Notice?.Invoke(ShellText.IsolationRevokeFailedNotice(path));
        }
    }

    /// <summary>
    /// Before a profile is deleted (both <c>Profiles.Delete</c> callers): its jobs ended, its entries taken out, its container deleted (one retry,
    /// then a logged leftover). With another live copy holding it, nothing is deleted and <see cref="ShellText.IsolationProfileInUse"/> is
    /// returned for the caller to refuse the delete. Synchronous: the record goes with the folder. The second answer is the line that takes its
    /// <c>hosts</c> firewall rules out, null for none (only an administrator can): the caller says it once the profile is really gone (2026-12-25, the
    /// review's #2: said from here, a delete that stopped after it left a profile whose rules had been called left over).
    /// </summary>
    public (string? Refusal, string? RulesRemoval) ForgetProfile(string profileFolder)
    {
        string? rules = null;
        string? refusal = Forget(profileFolder, writeBack: false, record => rules = RulesRemovalOf(record)).Refusal;
        return (refusal, refusal is null ? rules : null);
    }

    /// <summary>
    /// <c>/shell isolation purge</c> (2026-12-01, the user's ask): <see cref="ForgetProfile"/>'s steps (refused while another live copy holds the
    /// profile; this copy's isolated jobs ended, every grant revoked, the container deleted with one retry), then the record written back with
    /// no container and no grants, the holders kept, and the prepared cache cleared, so the next isolated command makes a new container and
    /// grants again. <c>hosts</c>'s record keeps the folders it couldn't reach (2026-12-25, the review's #3): its next container has the same SID.
    /// Synchronous and slow (the grants' walks): callers run it off the screen's thread.
    /// </summary>
    public ShellPurgeResult Purge(string profileFolder) => Forget(profileFolder, writeBack: true);

    /// <summary>
    /// The container's package folder, which deleting the profile can leave (2026-12-09, the isolated pip run: failed builds left temp folders only
    /// your account could open, so <c>%LOCALAPPDATA%\Packages\neonsidekick.shell.&lt;id&gt;</c> stayed with its caches; the user's call: the purge
    /// takes it out). Only when <paramref name="acFolder"/> is <c>…\&lt;name&gt;\AC</c>, so a strange path never deletes anything else; never
    /// a refusal (the container is gone already): what stays is logged.
    /// </summary>
    private static void DeletePackageFolder(string name, string acFolder)
    {
        string trimmed = Path.TrimEndingDirectorySeparator(acFolder);
        string? parent = Path.GetDirectoryName(trimmed);
        if (parent is null || !string.Equals(Path.GetFileName(trimmed), "AC", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(Path.GetFileName(parent), name, StringComparison.OrdinalIgnoreCase))
        {
            DiagnosticLog.Warn(ShellKinds.Category, $"isolation: {acFolder} isn't container {name}'s folder; left alone");
            return;
        }

        if (ContainerLinks.DeleteTree(parent) > 0)
        {
            DiagnosticLog.Warn(ShellKinds.Category, $"isolation: container {name}'s folder {parent} couldn't be removed whole");
        }
    }

    private ShellPurgeResult Forget(string profileFolder, bool writeBack, Action<ShellIsolationRecord>? readHosts = null)
    {
        ArgumentNullException.ThrowIfNull(profileFolder);
        if (!File.Exists(RecordPath(profileFolder)) && !File.Exists(RecordPath(profileFolder, forHosts: true)))
        {
            return new ShellPurgeResult(null, false, null);
        }

        _gate.Wait();
        try
        {
            using var held = Lock(profileFolder, () => null, CancellationToken.None);
            // Both containers judged before either is touched (2026-12-24), so a refusal leaves both whole.
            var record = Read(profileFolder);
            var hostsRecord = Read(profileFolder, forHosts: true);
            if (record.Holders.Concat(hostsRecord.Holders).Any(holder => !IsSelf(holder) && _options.IsAlive(holder.Pid, holder.Started)))
            {
                return new ShellPurgeResult(ShellText.IsolationProfileInUse, false, null);
            }

            readHosts?.Invoke(hostsRecord);
            var (removed, leftover) = ForgetContainer(record, profileFolder, forHosts: false, writeBack);
            var (removedHosts, leftoverHosts) = ForgetContainer(hostsRecord, profileFolder, forHosts: true, writeBack);
            return new ShellPurgeResult(null, removed || removedHosts, leftover is null || leftoverHosts is null ? leftover ?? leftoverHosts : leftover + ", " + leftoverHosts);
        }
        catch (Exception ex) when (ex is ShellStartException or IOException or UnauthorizedAccessException or JsonException)
        {
            // 2026-12-03 (the review's #39): a failure refuses the delete or purge (a clause, as IsolationProfileInUse), never reads as done.
            DiagnosticLog.Warn(ShellKinds.Category, (writeBack ? "isolation: purging " : "isolation: forgetting ") + profileFolder + " failed: " + ex.Message);
            string refusal = ex is ShellStartException ? ShellCheck.StripError(ex.Message).TrimEnd('.') : ShellText.IsolationForgetFailed(ex.Message);
            return new ShellPurgeResult(refusal, false, null);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// One record's container taken out: its jobs ended, its grants revoked, itself and its folder deleted; written back empty for a purge, but for the
    /// folders <c>hosts</c>'s couldn't reach. With no container those are tried again (2026-12-25, the review's #3), true when one came out. The jobs of
    /// the containers a broken record left end too (2026-12-26, the review's #2): what the caller says last is how to take their firewall rules out.
    /// </summary>
    private (bool Removed, string? Leftover) ForgetContainer(ShellIsolationRecord record, string profileFolder, bool forHosts, bool writeBack)
    {
        void RevokeAll()
        {
            foreach (var entry in record.Grants.ToList().Where(record.Grants.Contains))
            {
                Revoke(record, profileFolder, forHosts, entry, sayDrive: forHosts && writeBack);
            }
        }

        foreach (string left in record.LeftRules ?? [])
        {
            _options.TerminateJobs(left);
        }

        if (record.ContainerId is not { } id)
        {
            int kept = record.Grants.Count;
            RevokeAll();
            return (record.Grants.Count < kept && RulesIdOf(record) is not null, null);
        }

        _options.TerminateJobs(id);
        RevokeAll();

        string name = NamePrefix + id;
        // Its folder, read before the delete: it can't be once the profile is gone (2026-12-09).
        var (_, acFolder, _) = _system.Find(name);
        string? leftover = null;
        if (_system.Delete(name) is not null && _system.Delete(name) is { } error)
        {
            DiagnosticLog.Warn(ShellKinds.Category, $"isolation: container {name} left behind: {error}");
            leftover = name;
        }
        else if (acFolder is not null)
        {
            DeletePackageFolder(name, acFolder);
        }

        lock (_state)
        {
            _containers.Remove(id);
            foreach (string key in _prepared.Keys.Where(key => key.StartsWith(Full(profileFolder) + "|", StringComparison.OrdinalIgnoreCase)).ToList())
            {
                _prepared.Remove(key);
            }
        }

        if (writeBack)
        {
            // A grant that couldn't come out stays on disk under the old SID, logged and noticed by Revoke; the record forgets it with the container.
            // The hosts mode's id waits for its next container (2026-12-24): the firewall rules were made for it. So does such a grant there
            // (2026-12-25, the review's #3): the next container has the same SID, and the folder would be open to it with nothing saying so.
            record.RulesId = forHosts ? id : null;
            record.ContainerId = null;
            if (forHosts)
            {
                record.Grants.ForEach(entry => entry.Pending = true);
            }
            else
            {
                record.Grants.Clear();
            }

            Write(profileFolder, record, forHosts);
            DiagnosticLog.Info(ShellKinds.Category, $"isolation: purged container {name} of {profileFolder}");
        }

        return (true, leftover);
    }

    /// <summary>
    /// What the profile's isolation holds now (2026-12-01, the <c>/shell</c> item): read from the record without the lock file (<see cref="ContendedFile.ReadText"/>),
    /// so the page never waits on another copy's grant; the container's folder from the cache, else found by name (the record says it exists);
    /// only live holders. Callers run it off the screen's thread, as the folder's lookup may call into Windows. The container is the one of the mode
    /// in use (<paramref name="hosts"/>), the other in <see cref="ShellIsolationStatus.Other"/> when it exists (2026-12-24).
    /// </summary>
    public ShellIsolationStatus Status(string profileFolder, bool forHosts = false)
    {
        ArgumentNullException.ThrowIfNull(profileFolder);
        var other = StatusOf(profileFolder, !forHosts);
        var status = StatusOf(profileFolder, forHosts);
        return other.AnyContainer ? status with { Other = other } : status;
    }

    private ShellIsolationStatus StatusOf(string profileFolder, bool forHosts)
    {
        ShellIsolationRecord record;
        try
        {
            record = Read(profileFolder, forHosts);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Warn(ShellKinds.Category, "isolation: the status couldn't read the record: " + ex.Message);
            return ShellIsolationStatus.None;
        }

        var grants = record.Grants
            .Select(entry => new ShellStatusGrant(PathOf(profileFolder, entry), entry.Modify, entry.Pending))
            .ToList();
        if (record.ContainerId is not { } id)
        {
            return grants.Count > 0 && RulesIdOf(record) is not null ? ShellIsolationStatus.None with { Grants = grants } : ShellIsolationStatus.None;
        }

        // 2026-12-03 (the review's #15): found, never made: a container deleted behind the record shows without its folder.
        string? folder;
        lock (_state)
        {
            folder = _containers.TryGetValue(id, out var known) ? known.Folder : null;
        }

        if (folder is null)
        {
            var found = _system.Find(NamePrefix + id);
            folder = found.Folder;
            if (folder is null)
            {
                DiagnosticLog.Debug(ShellKinds.Category, "isolation: the status couldn't read the container's folder: " + found.Error);
            }
        }

        var holders = record.Holders
            .Where(holder => _options.IsAlive(holder.Pid, holder.Started))
            .Select(holder => new ShellStatusHolder(holder.Pid, IsSelf(holder)))
            .ToList();
        return new ShellIsolationStatus(NamePrefix + id, folder, grants, holders);
    }

    /// <summary>
    /// The bytes under <paramref name="folder"/>, best effort (a file or folder that can't be read counts nothing): the container's caches can be
    /// gigabytes, so callers walk it in the background (2026-12-01, the <c>/shell</c> item). Zero for a missing folder.
    /// </summary>
    public static long FolderBytes(string? folder)
    {
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
        {
            return 0;
        }

        long total = 0;
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        try
        {
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", options))
            {
                try
                {
                    total += file.Length;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // gone or unreadable mid-walk: counts nothing
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Debug(ShellKinds.Category, "isolation: the container's size walk stopped: " + ex.Message);
        }

        return total;
    }

    /// <summary>Waits for the queued reconciles (the tests', and an exit that wants them done).</summary>
    public Task Idle()
    {
        lock (_state)
        {
            return _worker;
        }
    }

    private void OnContainerEmptied(string containerId, string? profileFolder)
    {
        if (profileFolder is null || _disposed)
        {
            return;
        }

        ShellIsolationWant? want = null;
        bool hold = false;
        lock (_state)
        {
            if (_loaded is { } loaded && string.Equals(Full(loaded.Profile), Full(profileFolder), StringComparison.OrdinalIgnoreCase))
            {
                (want, hold) = (loaded.Want, loaded.Hold);
            }
        }

        _ = Queue(profileFolder, want, hold);
    }

    public void Dispose()
    {
        _disposed = true;
        ShellWatch.ContainerEmptied -= OnContainerEmptied;
    }

    // ── The record ───────────────────────────────────────────────────────────

    /// <summary>The record's lock, waited for when another copy holds it; one taken just as the cancel landed is given back (2026-12-24).</summary>
    private IDisposable Lock(string profileFolder, Func<IDisposable?> waiting, CancellationToken cancellationToken)
    {
        string path = LockPath(profileFolder);
        if (_options.TakeLock(path, TimeSpan.Zero, () => false) is { } quick)
        {
            return quick;
        }

        waiting();
        var held = _options.TakeLock(path, _options.LockWait, () => cancellationToken.IsCancellationRequested);
        if (cancellationToken.IsCancellationRequested)
        {
            held?.Dispose();
            cancellationToken.ThrowIfCancellationRequested();
        }

        return held ?? throw new ShellStartException(ShellText.IsolationBusy);
    }

    /// <summary>
    /// The record for <paramref name="profileFolder"/>, empty when there is none (or its JSON is broken, logged). A file that is there but can't be
    /// read throws (<see cref="IOException"/>, <see cref="UnauthorizedAccessException"/>; 2026-12-03, the review's #1): never "no record", which
    /// would make a new container. Null lists read as empty and blank entries are dropped (a hand edit). A broken <c>hosts</c> record's ids are read
    /// out of its text into <see cref="ShellIsolationRecord.LeftRules"/> (2026-12-25, the review's #18), never back as the container's: its grants are
    /// forgotten, and the same SID would open them again unseen.
    /// </summary>
    public static ShellIsolationRecord Read(string profileFolder, bool forHosts = false)
    {
        string path = RecordPath(profileFolder, forHosts);
        if (ContendedFile.ReadText(path, RecordFile) is not { } text)
        {
            return new ShellIsolationRecord();
        }

        try
        {
            var record = JsonSerializer.Deserialize(text, ShellJsonContext.Default.ShellIsolationRecord) ?? new ShellIsolationRecord();
            record.Grants ??= [];
            record.Holders ??= [];
            record.LeftRules?.RemoveAll(id => id is null || !ContainerIdText().IsMatch("\"" + id + "\""));   // it goes into a command
            record.Grants.RemoveAll(entry => entry is null || string.IsNullOrWhiteSpace(entry.Folder));
            record.Holders.RemoveAll(holder => holder is null);
            foreach (var holder in record.Holders)
            {
                holder.Folders ??= [];
            }

            return record;
        }
        catch (JsonException ex)
        {
            DiagnosticLog.Warn(ShellKinds.Category, $"isolation: {path} unreadable ({ex.Message}); starting a new record");
            return new ShellIsolationRecord { LeftRules = forHosts ? LeftIds(text) : null };
        }
    }

    /// <summary>
    /// Held for one read or one save of a record file, never while anything else is waited for. The pages and the firewall's check read without the
    /// profile's lock (2026-12-25, the user's log: a switch to <c>hosts</c> read the record 2 ms into the reconcile's save, and the firewall rules read as
    /// not matching), so this copy's reads and saves take turns, and another copy's save is waited out (<see cref="ContendedFile.ReadText"/>).
    /// </summary>
    private static readonly Lock RecordFile = new();

    /// <summary>The container ids quoted in a broken record's text; null for none.</summary>
    private static List<string>? LeftIds(string text)
    {
        var ids = ContainerIdText().Matches(text).Select(match => match.Groups[1].Value).Distinct(StringComparer.Ordinal).ToList();
        return ids.Count == 0 ? null : ids;
    }

    [System.Text.RegularExpressions.GeneratedRegex("\"([0-9a-f]{32})\"")]
    private static partial System.Text.RegularExpressions.Regex ContainerIdText();

    private static void Write(string profileFolder, ShellIsolationRecord record, bool forHosts)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(record, ShellJsonContext.Default.ShellIsolationRecord);
        lock (RecordFile)
        {
            WriteGuard.AsApp(() => WorkingDirectory.WriteAtomically(RecordPath(profileFolder, forHosts), bytes));
        }
    }

    private (string Sid, string Folder) Container(string id)
    {
        lock (_state)
        {
            if (_containers.TryGetValue(id, out var known))
            {
                return known;
            }
        }

        var (sid, error) = _system.CreateOrFind(NamePrefix + id);
        if (sid is null)
        {
            throw new ShellStartException(ShellText.IsolationGrantFailed(NamePrefix + id, error));
        }

        var (folder, folderError) = _system.FolderOf(sid);
        if (folder is null)
        {
            throw new ShellStartException(ShellText.IsolationGrantFailed(NamePrefix + id, folderError));
        }

        lock (_state)
        {
            _containers[id] = (sid, folder);
        }

        return (sid, folder);
    }

    /// <summary>Whether <paramref name="holder"/> is this copy.</summary>
    private bool IsSelf(ShellHolder holder)
    {
        var self = _options.Self();
        return holder.Pid == self.Pid && holder.Started == self.Started;
    }

    /// <summary>This copy's holder entry set to <paramref name="wanted"/>, which may be no folder at all (null takes it out; left as it was with <paramref name="keepOwn"/>), and every dead holder dropped.</summary>
    private void SetSelf(ShellIsolationRecord record, string profileFolder, List<(string Path, bool Modify)>? wanted, bool keepOwn = false)
    {
        var self = _options.Self();
        record.Holders.RemoveAll(holder => IsSelf(holder) ? !keepOwn : !_options.IsAlive(holder.Pid, holder.Started));
        if (wanted is not null)
        {
            record.Holders.Add(new ShellHolder
            {
                Pid = self.Pid,
                Started = self.Started,
                Folders = [.. wanted.Select(item => { var (folder, relative) = KeyOf(profileFolder, item.Path); return HolderKey(item.Modify, folder, relative); })],
            });
        }
    }

    /// <summary>A folder as the record keys it: relative to the profile folder when inside it (a rename moves both), else absolute.</summary>
    internal static (string Folder, bool Relative) KeyOf(string profileFolder, string path)
    {
        string full = Full(path);
        string profile = Full(profileFolder);
        return WorkingDirectory.IsInside(profile, full) && !string.Equals(full, profile, StringComparison.OrdinalIgnoreCase)
            ? (Path.GetRelativePath(profile, full), true)
            : (full, false);
    }

    private static string PathOf(string profileFolder, ShellGrantEntry entry) =>
        entry.Relative ? Path.GetFullPath(Path.Combine(profileFolder, entry.Folder)) : entry.Folder;

    private static bool Overlaps(string one, string other) => WorkingDirectory.IsInside(one, other) || WorkingDirectory.IsInside(other, one);

    private static string HolderKey(bool modify, string folder, bool relative) => (modify ? "m|" : "r|") + (relative ? "~|" : "") + folder;

    private static bool SameKey(ShellGrantEntry entry, string folder, bool relative) =>
        entry.Relative == relative && string.Equals(entry.Folder, folder, StringComparison.OrdinalIgnoreCase);

    /// <summary>What a prepared answer is kept under; whether <c>hosts</c> lists hosts and opens the internet too (2026-12-24, 2026-12-25): a launch prepared as the list was emptied stores its answer after the settings change cleared these, and the next must not take that one's capability.</summary>
    private static string CacheKey(ShellIsolationWant want) =>
        Full(want.ProfileFolder ?? "") + "|" + Full(want.WorkingFolder) + "|" + string.Join(";", want.ReadFolders) + "|" + IsolationNetworks.Name(want.Network) + "|" + want.NoPersistentAcls.ToString()
        + (want.Hosts is { Count: > 0 } ? "|hosts" : "") + (want.HostsInternet ? "|internet" : "");

    private static string Full(string path) => path.Length == 0 ? path : Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
}

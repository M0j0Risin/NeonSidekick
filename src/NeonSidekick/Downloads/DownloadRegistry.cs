namespace NeonSidekick.Downloads;

/// <summary>What a download is (2026-12-07, the <c>/downloads</c> plan): its glyph on the pane and on the lower rule.</summary>
public enum DownloadKind
{
    /// <summary>An embedded model's install: its weights, projector and drafter, one row.</summary>
    Model,

    /// <summary>A shared file on its own: a projector or a drafter fetched at a start.</summary>
    Shared,

    /// <summary>The llama.cpp runtime.</summary>
    Runtime,

    /// <summary>A voice model: Whisper, Silero, Vosk, Kokoro.</summary>
    Voice,

    /// <summary>The app's update.</summary>
    Update,

    /// <summary>The model's <c>download_file</c>.</summary>
    File,

    /// <summary>The model's <c>docker_pull</c>: an image's layers.</summary>
    Image,
}

/// <summary>Where a download stands.</summary>
public enum DownloadState
{
    Queued,
    Running,
    Verifying,
    Paused,
    Done,
    Failed,
    Cancelled,
}

/// <summary>
/// One download as the pane shows it (2026-12-07): an immutable copy, read off <see cref="DownloadRegistry.Snapshot"/>. <see cref="Rate"/> is
/// bytes a second over the last few seconds; <see cref="Detail"/> the band's extra word (the file under way, <c>layers n/m</c>, what it waits for).
/// </summary>
public sealed record DownloadEntry(int Id, string Name, DownloadKind Kind, DownloadState State)
{
    public string Host { get; init; } = "";

    public string Target { get; init; } = "";

    public long Received { get; init; }

    public long? Total { get; init; }

    public double Rate { get; init; }

    public bool Resumable { get; init; }

    /// <summary>Whether something can stop it: an owner's cancel was given (a row without one shows no ⏸ or ✕).</summary>
    public bool CanStop { get; init; }

    /// <summary>A download that is only ever cancelled, never paused (the update's: <c>/update cancel</c> is its stop).</summary>
    public bool CancelOnly { get; init; }

    /// <summary>A cancel was asked and the work hasn't stopped yet: <c>cancelling…</c>.</summary>
    public bool Stopping { get; init; }

    public DateTimeOffset Started { get; init; }

    public DateTimeOffset? Ended { get; init; }

    public string? Error { get; init; }

    public string? Detail { get; init; }

    /// <summary>Callers waiting on the same file (<c>+1 waiting</c>), each making no row of its own.</summary>
    public int Waiting { get; init; }

    /// <summary>The file being written now (a child's under an install), for the partials scan to keep away from.</summary>
    public string? Current { get; init; }

    public bool Active => State is DownloadState.Running or DownloadState.Verifying;

    public bool Finished => State is DownloadState.Done or DownloadState.Failed or DownloadState.Cancelled;

    public bool CanPause => Active && Resumable && CanStop && !CancelOnly && !Stopping;

    public bool CanCancel => (Active || State == DownloadState.Queued) && CanStop && !Stopping;

    /// <summary>How far it is, 0 to 1; null without a total.</summary>
    public double? Fraction => Total is > 0 ? Math.Clamp(Received / (double)Total.Value, 0, 1) : null;

    /// <summary>
    /// The longest <see cref="Eta"/> told (2026-12-08, review fix #57): a crawling download's seconds left overflowed
    /// <see cref="TimeSpan.FromSeconds(double)"/> and broke the row's draw; past this it reads as no ETA at all.
    /// </summary>
    public static readonly TimeSpan MaxEta = TimeSpan.FromDays(99);

    /// <summary>How long the rest takes at <see cref="Rate"/>; null without a rate or a total, or past <see cref="MaxEta"/>.</summary>
    public TimeSpan? Eta => Active && Rate > 0 && Total is { } total && total > Received && (total - Received) / Rate is var seconds && seconds <= MaxEta.TotalSeconds
        ? TimeSpan.FromSeconds(seconds)
        : null;
}

/// <summary>
/// Every download of this run (2026-12-07, the user's ask: a download showed only as a spinner label, and a finished one left nothing): the models,
/// runtime and voice files <c>ModelStore</c> fetches, the update's stage and the model's <c>download_file</c> and <c>docker_pull</c>, one row per
/// thing asked for, never one per file. Process-wide (<see cref="Current"/>), as <c>DiagnosticLog</c> is: <c>ModelStore</c> is built in four
/// places, and threading an instance through each would touch every constructor; the tests swap it with <see cref="Use"/>.
/// <para>Nesting: an install sets its row as the ambient <see cref="Parent"/>, and each <c>ModelStore</c> call under it reports into that row (its
/// bytes added, the file under way named) rather than making one. The owner's cancel (<see cref="Owner"/>, set by whoever starts the work: a
/// background job, a tool call) is what ⏸ and ✕ call, never a token inside the store, so every caller's own end runs as it always did.</para>
/// <para>Thread-safe: one lock, <see cref="Snapshot"/> returns copies. <see cref="Changed"/> runs on the producer's thread and must not block;
/// a progress report raises it at most every <see cref="ProgressThrottle"/>. Nothing is saved: a restart lists only the partials left on disk.</para>
/// </summary>
public sealed class DownloadRegistry
{
    private static DownloadRegistry s_current = new();
    private static readonly AsyncLocal<DownloadHandle?> s_parent = new();
    private static readonly AsyncLocal<Action?> s_owner = new();

    /// <summary>How often a progress report may raise <see cref="Changed"/>; a state change always does.</summary>
    public static readonly TimeSpan ProgressThrottle = TimeSpan.FromMilliseconds(250);

    /// <summary>The window the rate is read over.</summary>
    public static readonly TimeSpan RateWindow = TimeSpan.FromSeconds(5);

    private readonly Lock _gate = new();
    private readonly List<DownloadHandle> _rows = [];
    private readonly TimeProvider _time;
    private long _lastRaise;
    private int _next;

    public DownloadRegistry(TimeProvider? time = null)
    {
        _time = time ?? TimeProvider.System;
    }

    /// <summary>The process's registry; a test's own while its <see cref="Use"/> scope is open.</summary>
    public static DownloadRegistry Current => Volatile.Read(ref s_current);

    /// <summary>Makes <paramref name="registry"/> the process's until the returned scope is disposed (a test's, as <c>ThemeScope</c> is).</summary>
    public static IDisposable Use(DownloadRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        return new Restore(Interlocked.Exchange(ref s_current, registry));
    }

    /// <summary>The row a nested download reports into (an install's); flows with the work, as an <see cref="AsyncLocal{T}"/>.</summary>
    public static DownloadHandle? Parent
    {
        get => s_parent.Value;
        set => s_parent.Value = value;
    }

    /// <summary>The stop of whoever started the work (a job's own cancel, a tool call's): the next row made takes it.</summary>
    public static Action? Owner
    {
        get => s_owner.Value;
        set => s_owner.Value = value;
    }

    /// <summary>Raised on any change, on the producer's thread; must not block.</summary>
    public event Action? Changed;

    internal TimeProvider Time => _time;

    /// <summary>
    /// A download starts: a row of its own, or, under a <see cref="Parent"/> of this registry still running, a child that reports into it (no row).
    /// <paramref name="owner"/> defaults to the ambient <see cref="Owner"/>. <paramref name="queued"/> makes a row that waits (an embedded pick behind
    /// another) until <see cref="DownloadHandle.Start"/>; a queued row never nests. A nested archive set's <paramref name="files"/> add to its
    /// root's count (2026-12-08, review fix #125: an install or the update begun with none showed no <c>file n of m</c> for the set's parts).
    /// </summary>
    public DownloadHandle Begin(string name, DownloadKind kind, string target, long? total, bool resumable, string host = "", bool cancelOnly = false,
        Action? owner = null, bool queued = false, int files = 0, bool deletesOnCancel = true)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!queued && Parent is { } parent && ReferenceEquals(parent.Registry, this) && !parent.Ended)
        {
            return parent.Child(name, target, files);
        }

        var handle = new DownloadHandle(this, Interlocked.Increment(ref _next), name, kind, target, total, resumable, host, cancelOnly, owner ?? Owner, queued, files, deletesOnCancel, _time.GetUtcNow());
        lock (_gate)
        {
            _rows.Add(handle);
        }

        Raise(force: true);
        return handle;
    }

    /// <summary>Every row, oldest first, as copies.</summary>
    public IReadOnlyList<DownloadEntry> Snapshot()
    {
        lock (_gate)
        {
            return [.. _rows.Select(r => r.Entry())];
        }
    }

    /// <summary>The row <paramref name="id"/>'s handle, or null.</summary>
    public DownloadHandle? Find(int id)
    {
        lock (_gate)
        {
            return _rows.FirstOrDefault(r => r.Id == id);
        }
    }

    /// <summary>The finished rows taken off; how many went.</summary>
    public int ClearFinished()
    {
        int removed;
        lock (_gate)
        {
            removed = _rows.RemoveAll(r => r.Entry().Finished);
        }

        if (removed > 0)
        {
            Raise(force: true);
        }

        return removed;
    }

    /// <summary>A queued row taken off (its pick dropped); true when it was there.</summary>
    public bool Remove(int id)
    {
        bool removed;
        lock (_gate)
        {
            removed = _rows.RemoveAll(r => r.Id == id) > 0;
        }

        if (removed)
        {
            Raise(force: true);
        }

        return removed;
    }

    /// <summary>
    /// The rows <paramref name="drop"/> answers true for taken off (2026-12-08, review fixes #121 and #22: a removed model's Paused rows, and the
    /// Paused rows 🧹 clear finds with nothing left to resume); how many went.
    /// </summary>
    public int RemoveWhere(Func<DownloadEntry, bool> drop)
    {
        ArgumentNullException.ThrowIfNull(drop);
        int removed;
        lock (_gate)
        {
            removed = _rows.RemoveAll(r => drop(r.Entry()));
        }

        if (removed > 0)
        {
            Raise(force: true);
        }

        return removed;
    }

    /// <summary>⏸: the row's owner stops it, the partial kept. False when it can't pause.</summary>
    public bool Pause(int id) => Find(id) is { } row && row.Stop(cancel: false);

    /// <summary>✕: the row's owner stops it; a resumable one's partial is deleted once the work has stopped. False when it can't.</summary>
    public bool Cancel(int id) => Find(id) is { } row && row.Stop(cancel: true);

    /// <summary>
    /// What the running downloads on <paramref name="root"/>'s volume (<see cref="VolumeOf"/>) still have to write, but
    /// <paramref name="except"/>'s own: the disk checks take it off the free space, so two that each pass alone can't fill a drive together.
    /// </summary>
    public long PendingBytesOn(string root, DownloadHandle? except = null)
    {
        ArgumentNullException.ThrowIfNull(root);
        return ActiveOn(root, except).Sum(e => Math.Max(0, e.Total!.Value - e.Received));
    }

    /// <summary>
    /// What the running and the queued downloads on <paramref name="root"/>'s volume still have to write (2026-12-29, <c>/downloads</c>' "to come"); one
    /// with no known total adds nothing. The disk checks keep <see cref="PendingBytesOn"/>: a queued one is checked when it starts. Reads the drive.
    /// </summary>
    public long BytesToComeOn(string root)
    {
        ArgumentNullException.ThrowIfNull(root);
        return RowsOn(root, null, e => e.Active || e.State == DownloadState.Queued).Sum(e => Math.Max(0, e.Total!.Value - e.Received));
    }

    /// <summary>The name of a running download on <paramref name="root"/>'s volume, but <paramref name="except"/>'s, for a disk refusal to name.</summary>
    public string? OtherOn(string root, DownloadHandle? except = null) => ActiveOn(root, except).FirstOrDefault()?.Name;

    // The running rows with a total on root's volume, but except's: copied under the lock, the volumes worked out outside it (2026-12-08, review
    // #30: SameRoot reads the drive, a network share's slowly, and every row's progress waited on it).
    private List<DownloadEntry> ActiveOn(string root, DownloadHandle? except) => RowsOn(root, except, e => e.Active);

    private List<DownloadEntry> RowsOn(string root, DownloadHandle? except, Func<DownloadEntry, bool> which)
    {
        List<DownloadEntry> active;
        lock (_gate)
        {
            active = [.. _rows.Where(r => !ReferenceEquals(r, except) && !ReferenceEquals(r, except?.Root)).Select(r => r.Entry()).Where(e => e.Total is > 0 && which(e))];
        }

        return active.FindAll(e => SameRoot(e.Target, root));
    }

    /// <summary>
    /// Whether <paramref name="path"/> is being written now: a running row's target or the file under way (the partials scan keeps away), or a
    /// folder holding the file under way (2026-12-08, review fix #138: the runtime's <c>.parts</c> folder while an install fetches an archive into
    /// it was listed as a deletable partial, its target the model's folder and the file under way inside it).
    /// </summary>
    public bool IsRunning(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        lock (_gate)
        {
            return _rows.Select(r => r.Entry()).Any(e => (e.Active || e.State == DownloadState.Queued)
                && (Covers(e.Target, path) || (e.Current is { } current && (Covers(current, path) || Covers(path, current)))));
        }
    }

    /// <summary>
    /// A caller waits on another's download of <paramref name="path"/> (the per-file gate): <c>+1 waiting</c> on the row writing it, or, under a
    /// <see cref="Parent"/>, <c>waiting for &lt;file&gt;</c> on that install's band. Disposed when the gate opens.
    /// </summary>
    public IDisposable Waiting(string path, string display)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (Parent is { } parent && ReferenceEquals(parent.Registry, this) && !parent.Ended)
        {
            parent.Root.SetWaitingFor(display);
            return new Undo(() => parent.Root.SetWaitingFor(null));
        }

        DownloadHandle? writer;
        lock (_gate)
        {
            writer = _rows.FirstOrDefault(r => r.Entry() is { Active: true } e && (Covers(e.Target, path) || e.Current is { } c && Covers(c, path)));
        }

        if (writer is null)
        {
            return new Undo(() => { });
        }

        writer.AddWaiting(1);
        return new Undo(() => writer.AddWaiting(-1));
    }

    internal void Raise(bool force)
    {
        if (!force)
        {
            long now = _time.GetTimestamp();
            long last = Interlocked.Read(ref _lastRaise);
            if (_time.GetElapsedTime(last, now) < ProgressThrottle || Interlocked.CompareExchange(ref _lastRaise, now, last) != last)
            {
                return;
            }
        }
        else
        {
            Interlocked.Exchange(ref _lastRaise, _time.GetTimestamp());
        }

        try
        {
            Changed?.Invoke();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Diagnostics.DiagnosticLog.Warn("Downloads", "A downloads listener failed: " + ex.Message);
        }
    }

    private static bool SameRoot(string target, string root)
    {
        try
        {
            return string.Equals(VolumeOf(target), VolumeOf(root), OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// The volume <paramref name="path"/> is on, for the disk checks: its drive's root on Windows; elsewhere the mount point holding its nearest
    /// existing folder, the longest <see cref="DriveInfo"/> root over it (2026-12-08, review fix #28: <see cref="Path.GetPathRoot"/> is <c>/</c> for
    /// every path on a Mac, so an external disk's downloads counted against the system disk's free space). The walk up is
    /// <c>ModelStore.FreeBytesOn</c>'s.
    /// </summary>
    internal static string? VolumeOf(string path)
    {
        string full = Path.GetFullPath(path);
        if (OperatingSystem.IsWindows())
        {
            return Path.GetPathRoot(full);
        }

        string? folder = full;
        while (folder is not null && !Directory.Exists(folder))
        {
            folder = Path.GetDirectoryName(folder);
        }

        folder ??= full;
        var comparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        string best = Path.GetPathRoot(full) ?? "/";
        foreach (var drive in DriveInfo.GetDrives())
        {
            string mount = drive.RootDirectory.FullName;
            string bare = mount.TrimEnd('/');
            bool holds = bare.Length == 0
                || string.Equals(folder.TrimEnd('/'), bare, comparison)
                || (folder.StartsWith(bare, comparison) && folder.Length > bare.Length && folder[bare.Length] == '/');
            if (holds && mount.Length > best.Length)
            {
                best = mount;
            }
        }

        return best;
    }

    // A target covers a path when it is the path, or a folder holding it (a runtime's install folder, an install's model folder).
    internal static bool Covers(string target, string path)
    {
        if (target.Length == 0)
        {
            return false;
        }

        string t = target.TrimEnd('\\', '/');
        return path.StartsWith(t, StringComparison.OrdinalIgnoreCase)
            && (path.Length == t.Length || path[t.Length] is '\\' or '/' or '.');
    }

    private sealed class Restore(DownloadRegistry previous) : IDisposable
    {
        private int _done;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _done, 1) == 0)
            {
                Volatile.Write(ref s_current, previous);
            }
        }
    }

    private sealed class Undo(Action undo) : IDisposable
    {
        private int _done;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _done, 1) == 0)
            {
                undo();
            }
        }
    }
}

/// <summary>
/// A download's side of its row (2026-12-07): its progress (<see cref="Wrap(IProgress{ValueTuple{long, Nullable{long}}}?)"/>), its verify, its
/// end. A child (one file of an install) has no row: it reports into its root's, its bytes added to what the files before it brought.
/// </summary>
public sealed class DownloadHandle
{
    private readonly Lock _gate = new();
    private readonly Queue<(long Stamp, long Received)> _samples = new();
    private readonly DownloadHandle? _parent;
    private DownloadState _state;
    private long _received;
    private long? _total;
    private double _rate;
    private Action? _owner;
    private bool _stopping;
    private bool _pauseAsked;
    private bool _cancelAsked;
    private DateTimeOffset? _ended;
    private string? _error;
    private string? _detail;
    private string? _waitingFor;
    private int _waiting;
    private string? _current;

    // The root's files: those done (their bytes) and how many began, for "file 2 of 3". The count grows when an archive set nests (#125) and
    // is set again when a queued pick starts (#64).
    private long _doneBytes;
    private int _filesBegun;
    private int _files;

    // The newest progress sample's stamp, once there is one: a rate older than the window reads 0 (2026-12-08, review fix #59).
    private long _lastSample;
    private bool _sampled;

    // A child's own.
    private long _childReceived;
    private long _childTotal;
    private bool _childEnded;

    internal DownloadHandle(DownloadRegistry registry, int id, string name, DownloadKind kind, string target, long? total, bool resumable, string host,
        bool cancelOnly, Action? owner, bool queued, int files, bool deletesOnCancel, DateTimeOffset started)
    {
        Registry = registry;
        Id = id;
        Name = name;
        Kind = kind;
        Target = target;
        _total = total;
        Resumable = resumable;
        Host = host;
        CancelOnly = cancelOnly;
        DeletesOnCancel = deletesOnCancel;
        _owner = owner;
        _state = queued ? DownloadState.Queued : DownloadState.Running;
        _files = files;
        Started = started;
    }

    // A child's: no row, its root's registry.
    private DownloadHandle(DownloadHandle parent, string name, string target)
    {
        _parent = parent;
        Registry = parent.Registry;
        Id = parent.Id;
        Name = name;
        Kind = parent.Kind;
        Target = target;
        Host = parent.Host;
        Started = parent.Started;
        _state = DownloadState.Running;
    }

    public DownloadRegistry Registry { get; }

    public int Id { get; }

    public string Name { get; }

    public DownloadKind Kind { get; }

    public string Target { get; }

    public string Host { get; }

    public bool Resumable { get; }

    public bool CancelOnly { get; }

    public bool DeletesOnCancel { get; }

    public DateTimeOffset Started { get; }

    /// <summary>The handle owning the row: itself, or a child's root.</summary>
    public DownloadHandle Root => _parent?.Root ?? this;

    public bool IsChild => _parent is not null;

    public bool Ended
    {
        get
        {
            lock (_gate)
            {
                return _ended is not null || _childEnded;
            }
        }
    }

    /// <summary>A ✕ asked of the row (a child reads its root's): a resumable download deletes its partial once its work has stopped.</summary>
    public bool CancelAsked
    {
        get
        {
            var root = Root;
            lock (root._gate)
            {
                return root._cancelAsked;
            }
        }
    }

    /// <summary>Whether the stopped work deletes what it wrote: a ✕ on a row that deletes on cancel (not the update's, whose cancel drops its own).</summary>
    public bool DeletesPartial => CancelAsked && Root.DeletesOnCancel;

    /// <summary>
    /// A ⏸ asked of the row, from the pane or a start now (a child reads its root's): its end is the user's pause, which holds the embedded queue
    /// (2026-12-08, review fix #49).
    /// </summary>
    public bool PauseAsked
    {
        get
        {
            var root = Root;
            lock (root._gate)
            {
                return root._pauseAsked;
            }
        }
    }

    /// <summary>
    /// The row as the pane reads it. Its rate is 0 once no progress came for <see cref="DownloadRegistry.RateWindow"/> (2026-12-08, review fix #59:
    /// a stalled download kept its last speed and ETA, the rate recomputed only when bytes came).
    /// </summary>
    public DownloadEntry Entry()
    {
        long now = Registry.Time.GetTimestamp();
        lock (_gate)
        {
            bool fresh = _sampled && Registry.Time.GetElapsedTime(_lastSample, now) <= DownloadRegistry.RateWindow;
            return new DownloadEntry(Id, Name, Kind, _state)
            {
                Host = Host,
                Target = Target,
                Received = _received,
                Total = _total,
                Rate = _state is DownloadState.Running && fresh ? _rate : 0,
                Resumable = Resumable,
                CanStop = _owner is not null,
                CancelOnly = CancelOnly,
                Stopping = _stopping && _ended is null,
                Started = Started,
                Ended = _ended,
                Error = _error,
                Detail = _waitingFor is { } waiting ? DownloadText.WaitingFor(waiting) : _detail,
                Waiting = _waiting,
                Current = _current,
            };
        }
    }

    /// <summary>
    /// <paramref name="inner"/> with this download's reports taken first: the bytes, the total, the rate. A child adds its bytes to what its
    /// root's earlier files brought.
    /// </summary>
    public IProgress<(long Received, long? Total)> Wrap(IProgress<(long Received, long? Total)>? inner) => new Reporter(this, inner);

    /// <summary><paramref name="inner"/> with the row going to Verifying first.</summary>
    public Action Wrap(Action? inner) => () =>
    {
        SetState(DownloadState.Verifying);
        inner?.Invoke();
    };

    /// <summary>
    /// The band's word: the file under way, <c>layers n/m</c>; null for none. The same word again changes nothing (2026-12-08, review fix #74: a
    /// pull set it on every chunk, each a forced raise past <see cref="DownloadRegistry.ProgressThrottle"/>).
    /// </summary>
    public void SetDetail(string? detail)
    {
        var root = Root;
        lock (root._gate)
        {
            if (string.Equals(root._detail, detail, StringComparison.Ordinal))
            {
                return;
            }

            root._detail = detail;
        }

        Registry.Raise(force: true);
    }

    /// <summary>
    /// How many files the row's work fetches, for <c>file n of m</c> (2026-12-08, review fix #64: a queued pick's count is taken again as it
    /// starts, since the pick ahead may have brought some of them). A child's is its root's.
    /// </summary>
    public void SetFiles(int files)
    {
        var root = Root;
        lock (root._gate)
        {
            root._files = Math.Max(0, files);
        }

        Registry.Raise(force: false);
    }

    /// <summary>
    /// A file of the work found whole on disk (2026-12-08, review fix #107: an archive part already there from a stopped download): its bytes
    /// credited to the row, counted as a begun file, so the percent, <c>file n of m</c> and the disk checks' pending bytes stay right.
    /// </summary>
    public void AddDone(long bytes)
    {
        var root = Root;
        lock (root._gate)
        {
            root._doneBytes += Math.Max(0, bytes);
            root._filesBegun++;
            root._received = Math.Max(root._received, root._doneBytes);
        }

        Registry.Raise(force: false);
    }

    /// <summary>A grown or learned total (a pull's layers appearing; a response's length).</summary>
    public void SetTotal(long? total)
    {
        if (_parent is not null)
        {
            return;   // an install's total is the catalog's sizes, set at the pick
        }

        lock (_gate)
        {
            _total = total;
        }

        Registry.Raise(force: false);
    }

    /// <summary>
    /// A queued row starts: running, stopped from now on by <paramref name="owner"/>. A stop asked of it while queued is forgotten (2026-12-08,
    /// review #2): it was the queue's, and the running work starts with ⏸ and ✕ free.
    /// </summary>
    public void Start(Action? owner)
    {
        lock (_gate)
        {
            _state = DownloadState.Running;
            _owner = owner ?? _owner;
            _stopping = false;
            _pauseAsked = false;
            _cancelAsked = false;
        }

        Registry.Raise(force: true);
    }

    /// <summary>The stop a ⏸ or ✕ calls from now on.</summary>
    public void SetOwner(Action? owner)
    {
        lock (_gate)
        {
            _owner = owner;
        }

        Registry.Raise(force: true);
    }

    /// <summary>
    /// The end (a child's ends only itself: its bytes kept in its root's). A cancel asked turns a would-be Paused into Cancelled, a pause asked a
    /// would-be Cancelled into Paused. Later ends are ignored.
    /// </summary>
    public void End(DownloadState state, string? error = null)
    {
        if (_parent is { } parent)
        {
            lock (_gate)
            {
                if (_childEnded)
                {
                    return;
                }

                _childEnded = true;
            }

            parent.ChildEnded(this, state == DownloadState.Done);
            return;
        }

        lock (_gate)
        {
            if (_ended is not null)
            {
                return;
            }

            // A stop reads what was asked: ✕ is a cancel, ⏸ a pause; unasked (the app's own stop), a resumable download pauses.
            if (state is DownloadState.Paused or DownloadState.Cancelled)
            {
                state = _cancelAsked ? DownloadState.Cancelled
                    : _pauseAsked ? DownloadState.Paused
                    : state == DownloadState.Paused && Resumable && !CancelOnly ? DownloadState.Paused : DownloadState.Cancelled;
            }

            _state = state;
            _error = state == DownloadState.Failed ? error : null;
            _ended = Registry.Time.GetUtcNow();
            _waitingFor = null;
            _current = null;
            if (state == DownloadState.Done && _total is { } total)
            {
                _received = Math.Max(_received, total);
            }
        }

        Registry.Raise(force: true);
    }

    /// <summary>The end of a <c>ModelStore</c> call: ok is Done, a failure Failed with its words.</summary>
    public void End(bool ok, string? error) => End(ok ? DownloadState.Done : DownloadState.Failed, error);

    // A nested download: a file (counted as begun), or an archive set (setFiles > 0) whose parts each begin their own, its count added (#125).
    internal DownloadHandle Child(string name, string target, int setFiles = 0)
    {
        var child = new DownloadHandle(this.Root, name, target);
        var root = Root;
        lock (root._gate)
        {
            if (setFiles > 0)
            {
                root._files += setFiles;
            }
            else
            {
                root._filesBegun++;
            }

            root._current = target;
            root._detail = root._files > 1 && setFiles == 0 ? DownloadText.FileOf(root._filesBegun, root._files, name) : name;
            if (root._state == DownloadState.Verifying)
            {
                root._state = DownloadState.Running;
            }
        }

        Registry.Raise(force: true);
        return child;
    }

    internal bool Stop(bool cancel)
    {
        Action? owner;
        lock (_gate)
        {
            bool queued = _state == DownloadState.Queued;
            bool active = _state is DownloadState.Running or DownloadState.Verifying;
            if (_owner is null || _stopping || !(active || (queued && cancel)) || (!cancel && (!Resumable || CancelOnly)))
            {
                return false;
            }

            _stopping = true;
            if (cancel)
            {
                _cancelAsked = true;
            }
            else
            {
                _pauseAsked = true;
            }

            owner = _owner;
        }

        Registry.Raise(force: true);
        try
        {
            owner();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Nothing stopped (2026-12-08, review fix #114): the row goes back to as it was, so ⏸ and ✕ work again, and the pane says nothing.
            Diagnostics.DiagnosticLog.Warn("Downloads", "Stopping " + Name + " failed: " + ex.Message);
            lock (_gate)
            {
                _stopping = false;
                _pauseAsked = false;
                _cancelAsked = false;
            }

            Registry.Raise(force: true);
            return false;
        }

        return true;
    }

    internal void SetWaitingFor(string? display)
    {
        lock (_gate)
        {
            _waitingFor = display;
        }

        Registry.Raise(force: true);
    }

    internal void AddWaiting(int by)
    {
        lock (_gate)
        {
            _waiting = Math.Max(0, _waiting + by);
        }

        Registry.Raise(force: true);
    }

    private void SetState(DownloadState state)
    {
        var root = Root;
        lock (root._gate)
        {
            if (root._ended is null && root._state is DownloadState.Running or DownloadState.Verifying)
            {
                root._state = state;
            }
        }

        Registry.Raise(force: true);
    }

    private void ChildEnded(DownloadHandle child, bool done)
    {
        lock (_gate)
        {
            if (done)
            {
                _doneBytes += Math.Max(child._childReceived, child._childTotal);   // a file done is its whole size, its last report or not
            }

            _received = _doneBytes;
            _current = null;
            if (_state == DownloadState.Verifying)
            {
                _state = DownloadState.Running;
            }
        }

        Registry.Raise(force: true);
    }

    private void Report(long received, long? total)
    {
        if (_parent is not null)
        {
            var root = Root;
            lock (_gate)
            {
                _childReceived = received;
                _childTotal = total ?? _childTotal;
            }

            root.Progressed(root.DoneBytes() + received, null);
            return;
        }

        Progressed(received, total);
    }

    private long DoneBytes()
    {
        lock (_gate)
        {
            return _doneBytes;
        }
    }

    private void Progressed(long received, long? total)
    {
        long stamp = Registry.Time.GetTimestamp();
        lock (_gate)
        {
            if (_ended is not null)
            {
                return;
            }

            _received = received;
            if (total is > 0 && _files == 0)
            {
                _total = total;
            }

            _samples.Enqueue((stamp, received));
            _lastSample = stamp;
            _sampled = true;
            while (_samples.Count > 2 && Registry.Time.GetElapsedTime(_samples.Peek().Stamp, stamp) > DownloadRegistry.RateWindow)
            {
                _samples.Dequeue();
            }

            var (firstStamp, firstReceived) = _samples.Peek();
            var span = Registry.Time.GetElapsedTime(firstStamp, stamp);
            _rate = span > TimeSpan.Zero ? Math.Max(0, received - firstReceived) / span.TotalSeconds : _rate;
        }

        Registry.Raise(force: false);
    }

    private sealed class Reporter(DownloadHandle handle, IProgress<(long Received, long? Total)>? inner) : IProgress<(long Received, long? Total)>
    {
        public void Report((long Received, long? Total) value)
        {
            handle.Report(value.Received, value.Total);
            inner?.Report(value);
        }
    }
}

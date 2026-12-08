using System.Collections.Concurrent;
using NeonSidekick.Diagnostics;

namespace NeonSidekick.Shell;

/// <summary>
/// One exit to tell the user about: printed as an alert line, and carried to the model as a seeded <c>process poll</c> pair.
/// <paramref name="ByUser"/> (2026-10-05): the user stopped it from <c>/process</c>'s window (<see cref="ProcessRegistry.StopByUser"/>).
/// <paramref name="Mine"/> (2026-10-11): the user's own <c>/cmd --bg</c> run (<see cref="ProcessSession.Mine"/>), reported by the screen in full, never polled for the model.
/// <paramref name="StoppedBy"/>, <paramref name="WatchHit"/>, <paramref name="LimitHit"/> and <paramref name="Isolated"/> (2026-11-30, the shell
/// sandboxing plan): the descendant watch's stop and what tripped it, a job cap reached, and whether it ran isolated.
/// </summary>
public readonly record struct ProcessAlert(
    string Id,
    string Label,
    string Kind,
    int ExitCode,
    TimeSpan Elapsed,
    bool Killed,
    bool ByUser = false,
    bool Mine = false,
    ShellStop StoppedBy = ShellStop.None,
    WatchHit? WatchHit = null,
    ShellLimitHit? LimitHit = null,
    bool Isolated = false);

/// <summary>How <see cref="ProcessRegistry.Background"/> went (2026-12-05): the pane and the window turn it into a notice.</summary>
public enum BackgroundOutcome
{
    /// <summary>Adopted: listed, tied to the app, its waiter returned.</summary>
    Moved,

    /// <summary>It runs in the background already.</summary>
    AlreadyBackground,

    /// <summary>A Ralph check: the loop waits for its result.</summary>
    RalphCheck,

    /// <summary>An <c>execute_code</c> run: its script folder goes when the call ends.</summary>
    Script,

    /// <summary>It has ended, or its waiter claimed its end first.</summary>
    Ended,

    /// <summary>The owner's background cap is reached.</summary>
    AtCap,

    /// <summary>The registry was disposed (the app's exit).</summary>
    ShuttingDown,
}

/// <summary>How <see cref="ProcessRegistry.Find"/> read a session id.</summary>
public enum FindOutcome
{
    Found,
    None,
    Ambiguous,
}

/// <summary>
/// The background processes <c>run_command</c> started (2026-09-21): one board per screen, alive
/// for the process like the <see cref="Timers.TimerBoard"/> — nothing is persisted, and a child
/// still running when the app closes is killed by <see cref="Dispose"/> (a crash leaves it to
/// Windows). Ids are <c>proc_</c> and six hex digits, or a moved foreground run's own <c>run_</c>/<c>cmd_</c> (2026-12-05, <see cref="Background"/>); any unique prefix finds one. At most
/// <see cref="MaxRunning"/> of the model's and as many of the user's own run at once and the newest <see cref="MaxKept"/> finished ones stay for
/// <c>poll</c> / <c>log</c> until <c>close</c> or eviction. A session started with <c>notify</c>
/// queues a <see cref="ProcessAlert"/> when it exits and calls <c>signal</c> (the screen's, which
/// ends an idle read; never writes) — the shape of the timer board — and its id waits in
/// <see cref="TakeNotes"/> for the next turn's seeded poll, unless the model already read the ending (<see cref="Seen"/>, 2026-12-07).
/// Thread-safe: exits land from the pool.
/// </summary>
public sealed class ProcessRegistry : IDisposable
{
    public const int MaxRunning = 16;
    public const int MaxKept = 64;
    public const string IdPrefix = "proc_";

    /// <summary>The most exits one turn is told about through seeded polls; the rest stay listable.</summary>
    public const int MaxNotesPerTurn = 5;

    private readonly ShellRunner _runner;
    private readonly Random _random;
    private readonly Action _signal;
    private readonly object _lock = new();
    private readonly List<ProcessSession> _sessions = new();
    private readonly ConcurrentQueue<ProcessAlert> _alerts = new();
    private readonly List<string> _notes = new();
    private readonly List<string> _starting = new();   // ids reserved by a Start between its two locks
    private readonly int[] _startingCount = new int[2];   // [model, mine]: those Starts, counted against the cap
    private bool _disposed;

    /// <param name="signal">Runs after an alert was queued, on the pool. Must not block or write.</param>
    public ProcessRegistry(ShellRunner runner, Random random, Action signal)
    {
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        _random = random ?? throw new ArgumentNullException(nameof(random));
        _signal = signal ?? throw new ArgumentNullException(nameof(signal));
    }

    public bool HasAlerts => !_alerts.IsEmpty;

    /// <summary>
    /// How long a foreground run must have run before <see cref="Running"/> counts it (2026-12-05, the user's pick): a long one shows <c>⚡ 1</c>,
    /// a quick <c>git status</c> never blinks the rule.
    /// </summary>
    public static readonly TimeSpan ForegroundCountAfter = TimeSpan.FromSeconds(2);

    /// <summary>
    /// How many are still running; the performance bar's PROC and the lower rule's <c>⚡ n</c> read it at the pane's tick (2026-10-05). The
    /// foreground runs too since 2026-12-05, once they have run <see cref="ForegroundCountAfter"/>.
    /// </summary>
    public int Running
    {
        get
        {
            var foreground = _runner.Foreground();
            lock (_lock)
            {
                // A run mid-move is in both lists for a moment (2026-12-06, review #51): counted once, as Find reads them.
                return _sessions.Count(s => !s.HasExited)
                    + foreground.Count(s => !s.HasExited && s.Elapsed >= ForegroundCountAfter && !_sessions.Contains(s));
            }
        }
    }

    /// <summary>
    /// The foreground runs still running (2026-12-05, the runner's list), oldest first: <c>/process</c>'s Foreground rows. The model's
    /// <c>run_command</c>/<c>execute_code</c> runs, the user's <c>/cmd</c> runs and Ralph checks (2026-12-07, review #44); the model's
    /// <c>process</c> tool doesn't list them.
    /// </summary>
    public IReadOnlyList<ProcessSession> Foreground() => _runner.Foreground();

    /// <summary>
    /// Both lists at once, a run mid-move in the background's alone (2026-12-06, review #51: read in two calls, it could show twice):
    /// <c>/process</c>'s rows.
    /// </summary>
    public (IReadOnlyList<ProcessSession> Foreground, IReadOnlyList<ProcessSession> Background) Snapshot()
    {
        var foreground = _runner.Foreground();
        lock (_lock)
        {
            var background = _sessions.ToList();
            return ([.. foreground.Where(f => !background.Contains(f))], background);
        }
    }

    /// <summary>
    /// Starts <paramref name="launch"/> as a background session; stdin stays open for <c>write</c>. <paramref name="mine"/> (2026-10-11):
    /// the user's own <c>/cmd --bg</c> run, hidden from the model and always alerted (<see cref="ProcessSession.Mine"/>). The child starts
    /// outside the lock, so the first lock reserves its slot and id and the second takes them back (later on 2026-10-19, the third shell
    /// review: two Starts at <see cref="MaxRunning"/> - 1 both passed the cap, and one racing <see cref="Dispose"/> added a session that
    /// was never killed); a dispose in between is seen by the second lock, and the new session is killed here, never added.
    /// </summary>
    /// <exception cref="ShellStartException">Too many are running, or the program could not start.</exception>
    /// <exception cref="ObjectDisposedException">The registry was disposed, before the start or while it ran.</exception>
    public ProcessSession Start(ProcessLaunch launch, bool notify, bool mine = false)
    {
        ArgumentNullException.ThrowIfNull(launch);
        string id;
        int owner = mine ? 1 : 0;
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            // The cap is each owner's (2026-10-11, the review): the user's own runs, which the model's process tool never lists, counted
            // against the model's background run_command, refused with a count its process list could not explain.
            if (_sessions.Count(s => !s.HasExited && s.Mine == mine) + _startingCount[owner] >= MaxRunning)
            {
                throw new ShellStartException(ShellText.TooManyProcesses(MaxRunning));
            }

            do
            {
                id = ShellRunner.NewId(_random, IdPrefix);
            }
            while (_sessions.Any(s => string.Equals(s.Id, id, StringComparison.Ordinal)) || _starting.Contains(id, StringComparer.Ordinal));

            _starting.Add(id);
            _startingCount[owner]++;
        }

        ProcessSession session;
        try
        {
            // Tied to the app (2026-10-12, the user's call): a crash, the app's exit, or the session's close or eviction ends what it started, even detached.
            session = _runner.Start(launch, id, tiedToApp: true);
        }
        catch
        {
            lock (_lock)
            {
                Unreserve(id, owner);
            }

            throw;
        }

        session.Notify = notify;
        session.Mine = mine;
        bool disposed;
        lock (_lock)
        {
            Unreserve(id, owner);
            disposed = _disposed;
            if (!disposed)
            {
                _sessions.Add(session);
                Evict();
            }
        }

        if (disposed)
        {
            DiagnosticLog.Info(ShellKinds.Category, $"{session.Id}: killed at exit as it started ({session.Kind}) {session.Label}");
            session.Dispose();
            throw new ObjectDisposedException(nameof(ProcessRegistry));
        }

        session.Watched = WatchAsync(session);
        return session;
    }

    /// <summary>Takes back what <see cref="Start"/>'s first lock reserved. Under the lock.</summary>
    private void Unreserve(string id, int owner)
    {
        _starting.Remove(id);
        _startingCount[owner]--;
    }

    private async Task WatchAsync(ProcessSession session)
    {
        int code = await session.Exited.ConfigureAwait(false);
        bool tell;
        lock (_lock)
        {
            // Closed (or disposed) before it exited: nothing to tell. The user's own run is always told, to the user alone (no seeded poll).
            tell = (session.Notify || session.Mine) && !_disposed && _sessions.Contains(session);
            // An ending the model already read (Seen, 2026-12-07) seeds no poll; the user's alert still comes.
            if (tell && !session.Mine && !session.ExitSeen)
            {
                _notes.Add(session.Id);
            }

            Evict();
        }

        if (tell)
        {
            _alerts.Enqueue(new ProcessAlert(session.Id, session.Label, session.Kind, code, session.Elapsed, session.Killed, session.StoppedByUser, session.Mine, session.StoppedBy, session.WatchHit, session.LimitHit, session.Isolated));
            _signal();
        }
    }

    /// <summary>The oldest finished sessions beyond <see cref="MaxKept"/> go, their pipes with them. Under the lock.</summary>
    private void Evict()
    {
        var finished = _sessions.Where(s => s.HasExited).ToList();
        for (int i = 0; finished.Count - i > MaxKept; i++)
        {
            _sessions.Remove(finished[i]);
            _notes.Remove(finished[i].Id);
            finished[i].Dispose();
            DiagnosticLog.Debug(ShellKinds.Category, $"{finished[i].Id}: evicted (the registry keeps the newest {MaxKept.ToString(System.Globalization.CultureInfo.InvariantCulture)} finished)");
        }
    }

    /// <summary>
    /// The session whose id starts with <paramref name="prefix"/> (trimmed, case-insensitive), unique; <paramref name="matches"/> names the candidates
    /// when several do. The user's: a foreground run is found too (2026-12-05).
    /// </summary>
    public FindOutcome Find(string prefix, out ProcessSession? session, out IReadOnlyList<string> matches) => Find(prefix, includeMine: true, out session, out matches);

    /// <summary><see cref="Find"/> for the model's <c>process</c> tool (2026-10-11): the user's own runs (<see cref="ProcessSession.Mine"/>) are not there.</summary>
    public FindOutcome FindForModel(string prefix, out ProcessSession? session, out IReadOnlyList<string> matches) => Find(prefix, includeMine: false, out session, out matches);

    private FindOutcome Find(string prefix, bool includeMine, out ProcessSession? session, out IReadOnlyList<string> matches)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        string wanted = prefix.Trim();
        var foreground = includeMine ? _runner.Foreground() : [];
        lock (_lock)
        {
            var found = wanted.Length == 0 ? [] : _sessions.Concat(foreground.Where(f => !_sessions.Contains(f)))
                .Where(s => (includeMine || !s.Mine) && s.Id.StartsWith(wanted, StringComparison.OrdinalIgnoreCase)).ToList();
            matches = found.Select(s => s.Id).ToList();
            session = found.Count == 1 ? found[0] : null;
            return found.Count switch { 0 => FindOutcome.None, 1 => FindOutcome.Found, _ => FindOutcome.Ambiguous };
        }
    }

    /// <summary>
    /// The user's own stop (2026-10-05, Ctrl+K twice in <c>/process</c>'s window): the session marked <see cref="ProcessSession.StoppedByUser"/>
    /// and notified whatever the model asked, then killed, so its exit goes the way of every notified one — an alert line in the
    /// chat and a seeded poll on the next turn that tells the model, unless the model already read the ending (<see cref="Seen"/>, 2026-12-07:
    /// a stop under the model's <c>wait</c> is read there). Called on the window's thread: it never writes, the alert's
    /// <c>signal</c> wakes the screen. False when it is not this registry's, or has exited already — the child gone on its own while
    /// its pumps still drain too (2026-10-05, the code review: the kill was a no-op there, yet the session was notified, so the model
    /// got an alert it never asked for whose poll said "exited N" under the menu's "stopping"). The kill is sent under the lock and the
    /// session marked only when it landed: <see cref="WatchAsync"/> reads <see cref="ProcessSession.Notify"/> under the same lock, so
    /// an exit racing the stop sees the flags either before or after, never half set.
    /// </summary>
    public bool StopByUser(ProcessSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        lock (_lock)
        {
            if (_disposed || session.HasExited || !_sessions.Contains(session) || !session.Kill())
            {
                return false;
            }

            session.MarkUserStop();
            session.Notify = true;
        }

        DiagnosticLog.Info(ShellKinds.Category, $"{session.Id}: stopped by the user ({session.Kind}) {session.Label}");
        return true;
    }

    /// <summary>
    /// The user's stop of a foreground run (2026-12-05, <c>/process</c>'s kill and the window's Ctrl+K twice on one): marked
    /// <see cref="ProcessSession.StoppedByUser"/> and killed, nothing alerted — the waiting caller reports it ("stopped by the user").
    /// The end claimed first, so a run moved to the background meanwhile is the registry's (<see cref="StopByUser"/> then). False when
    /// it isn't a foreground run, has ended, or the kill didn't land, or another stop already landed (2026-12-07, review #7).
    /// </summary>
    public bool StopForeground(ProcessSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.HasExited || !_runner.InForeground(session) || !session.TryClaimEndFresh(out bool mine))
        {
            return false;
        }

        if (!mine && session.Killed)
        {
            return false;   // another stop already landed (review #7): this one must not undo its kill or its mark
        }

        bool marked = session.UserStopMarked;
        session.MarkUserStop();
        if (!session.Kill())
        {
            // A kill that failed leaves the run as it was (2026-12-06, review #15): its user mark cleared (unless an earlier stop set it, review #7),
            // and the claim given back when it was this stop's own, so /process b can still move it; never the waiter's.
            if (!marked)
            {
                session.MarkUserStop(false);
            }

            if (mine)
            {
                session.ReleaseEnd();
            }

            return false;
        }

        DiagnosticLog.Info(ShellKinds.Category, $"{session.Id}: stopped by the user in the foreground ({session.Kind}) {session.Label}");
        return true;
    }

    /// <summary>The user's stop, wherever the run is: <see cref="StopForeground"/> for a foreground one, else <see cref="StopByUser"/>.</summary>
    public bool Stop(ProcessSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return _runner.InForeground(session) ? StopForeground(session) : StopByUser(session);
    }

    /// <summary>
    /// A foreground run moved to the background (2026-12-05, the user's ask: <c>/process</c>'s <c>b</c>, the window's B twice): only a
    /// <c>run_command</c> or <c>/cmd</c> run still running. Under the lock, as <see cref="Start"/>: refused once disposed, the owner's cap
    /// counted with the starts under way, then the run's detach claimed (its waiter's end claim loses from here, and the reverse), the
    /// model's run notified (<see cref="ProcessSession.Notify"/>) or the user's kept as theirs (<see cref="ProcessSession.Mine"/>), its child
    /// tied to the app, listed and watched. The waiter then returns without a kill.
    /// </summary>
    public BackgroundOutcome Background(ProcessSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        lock (_lock)
        {
            if (_sessions.Contains(session))
            {
                return BackgroundOutcome.AlreadyBackground;
            }

            switch (session.Owner)
            {
                case ForegroundOwner.Verify:
                    return BackgroundOutcome.RalphCheck;
                case ForegroundOwner.ExecuteCode:
                    return BackgroundOutcome.Script;
                case null:
                    // A background run that has left the list (evicted once it ended) has ended, not stayed in the background (2026-12-08, review fix #66).
                    return session.HasExited ? BackgroundOutcome.Ended : BackgroundOutcome.AlreadyBackground;
            }

            if (session.HasExited || !_runner.InForeground(session))
            {
                return BackgroundOutcome.Ended;
            }

            if (_disposed)
            {
                return BackgroundOutcome.ShuttingDown;
            }

            bool mine = session.Owner == ForegroundOwner.Cmd;
            if (_sessions.Count(s => !s.HasExited && s.Mine == mine) + _startingCount[mine ? 1 : 0] >= MaxRunning)
            {
                return BackgroundOutcome.AtCap;
            }

            if (!session.TryDetach())
            {
                return BackgroundOutcome.Ended;
            }

            session.Notify = !mine;
            session.Mine = mine;
            session.Moved = true;
            session.TieToApp();
            _runner.Leave(session);
            _sessions.Add(session);
            Evict();
        }

        session.Watched = WatchAsync(session);
        DiagnosticLog.Info(ShellKinds.Category, $"{session.Id}: moved to the background by the user after {ShellText.Elapsed(session.Elapsed)} ({session.Kind}) {session.Label}");
        return BackgroundOutcome.Moved;
    }

    /// <summary>Every session, oldest first.</summary>
    public IReadOnlyList<ProcessSession> List()
    {
        lock (_lock)
        {
            return _sessions.ToList();
        }
    }

    /// <summary><see cref="List"/> for the model's <c>process</c> tool (2026-10-11): without the user's own runs (<see cref="ProcessSession.Mine"/>).</summary>
    public IReadOnlyList<ProcessSession> ListForModel()
    {
        lock (_lock)
        {
            return _sessions.Where(s => !s.Mine).ToList();
        }
    }

    /// <summary>Forgets a finished session (its output with it); false while it runs.</summary>
    public bool Close(ProcessSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        lock (_lock)
        {
            if (!session.HasExited || !_sessions.Remove(session))
            {
                return false;
            }

            _notes.Remove(session.Id);
        }

        session.Dispose();
        return true;
    }

    public bool TryTakeAlert(out ProcessAlert alert) => _alerts.TryDequeue(out alert);

    /// <summary>
    /// The model read <paramref name="session"/>'s whole ending, its exit and every unread line (2026-12-07, the user's call: a notified run the
    /// model waited out in its turn was told again by the next turn's seeded poll): marked <see cref="ProcessSession.ExitSeen"/> and its note
    /// taken back, so no seeded poll repeats it. Under the lock, and <see cref="WatchAsync"/> reads the mark under it too: the exit task can
    /// complete before <see cref="WatchAsync"/>'s continuation adds the note, so a bare removal here could run first and miss it. Only for
    /// a session that has exited (<c>process</c>' <c>poll</c> and <c>wait</c>); the user's alert line is untouched.
    /// </summary>
    public void Seen(ProcessSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        lock (_lock)
        {
            session.ExitSeen = true;
            _notes.Remove(session.Id);
        }
    }

    /// <summary>The ids of notified exits not yet carried to the model, oldest first, at most <see cref="MaxNotesPerTurn"/>; taken once.</summary>
    public IReadOnlyList<string> TakeNotes()
    {
        lock (_lock)
        {
            int count = Math.Min(MaxNotesPerTurn, _notes.Count);
            var taken = _notes.Take(count).ToList();
            _notes.RemoveRange(0, count);
            return taken;
        }
    }

    /// <summary>
    /// The ids <see cref="TakeNotes"/> would take, left in place (2026-11-24, review #58): what <c>/usage sysprompt</c> says the next request carries.
    /// </summary>
    public IReadOnlyList<string> PeekNotes()
    {
        lock (_lock)
        {
            return _notes.Take(Math.Min(MaxNotesPerTurn, _notes.Count)).ToList();
        }
    }

    /// <summary>
    /// Kills what still runs and forgets everything: the app's exit. Every kill is sent first and the exits awaited together under
    /// one <see cref="ProcessSession.DisposeGrace"/> (2026-10-12, the shell review: each session's own dispose waited its grace in
    /// turn, so 16 children slow to die held the exit for 80 s), then each handle goes with no wait left.
    /// </summary>
    public void Dispose()
    {
        List<ProcessSession> all;
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            all = _sessions.ToList();
            _sessions.Clear();
            _notes.Clear();
        }

        foreach (var session in all)
        {
            if (!session.HasExited)
            {
                DiagnosticLog.Info(ShellKinds.Category, $"{session.Id}: killed at exit ({session.Kind}) {session.Label}");
                session.Kill();
            }
        }

        Task.WaitAll(all.Select(s => (Task)s.Exited).ToArray(), ProcessSession.DisposeGrace);
        foreach (var session in all)
        {
            session.Dispose(TimeSpan.Zero);
        }
    }
}

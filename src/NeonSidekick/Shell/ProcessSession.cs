using NeonSidekick.Diagnostics;

namespace NeonSidekick.Shell;

/// <summary>
/// One child the runner started (2026-09-21): its output as it arrives (<see cref="Output"/>, both
/// streams tagged, pumped on the pool by <see cref="ShellRunner"/>), its exit
/// (<see cref="Exited"/> completes with the code once the process is gone <em>and</em> both pumps
/// have drained — a result never misses a trailing line), its stdin (<see cref="WriteAsync"/>,
/// <see cref="CloseInput"/>) and its kill (<see cref="Kill"/>, the whole tree, parent first as .NET
/// does it, and on Windows its job, on a Mac its process group: <see cref="ShellChild"/>; <see cref="Dispose"/> kills and waits for the exit before the handle goes). Time is the
/// <see cref="TimeProvider"/>'s: <see cref="Elapsed"/> freezes at exit, and
/// <see cref="WaitAsync"/> races the exit against <c>Task.Delay</c> on the same clock, so a manual
/// clock drives a timeout in tests. A foreground run and a background one are the same object;
/// only the registry's bookkeeping (<see cref="Notify"/>, <see cref="PollCursor"/>) differs.
/// </summary>
public sealed class ProcessSession : IDisposable, IAsyncDisposable
{
    private readonly ShellChild _child;
    private readonly TimeProvider _time;
    private readonly long _started;
    /// <summary>How long <see cref="Dispose"/> waits for a killed child to be gone before its handle goes; the tools' kill grace.</summary>
    public static readonly TimeSpan DisposeGrace = TimeSpan.FromSeconds(5);

    private readonly TaskCompletionSource<int> _exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private long _ended;
    private bool _inputClosed;
    private bool _disposed;
    private bool _userStop;
    private int _hold;   // HoldForeground, HoldEnding, HoldDetached (2026-12-05) or HoldStopping (2026-12-07, review #36): who owns the run's end
    private readonly TaskCompletionSource _detached = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private const int HoldForeground = 0;
    private const int HoldEnding = 1;
    private const int HoldDetached = 2;
    private const int HoldStopping = 3;   // a stop's claim, given back if its kill fails, unless a waiter upgraded it to HoldEnding

    internal ProcessSession(string id, ProcessLaunch launch, ShellChild child, TimeProvider time)
    {
        Id = id ?? throw new ArgumentNullException(nameof(id));
        Launch = launch ?? throw new ArgumentNullException(nameof(launch));
        _child = child ?? throw new ArgumentNullException(nameof(child));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _started = time.GetTimestamp();
        Pid = child.Pid;
        Output = new OutputBuffer();
    }

    /// <summary>The registry's id (<c>proc_3f2a1b</c>) or a foreground run's (<c>run_…</c>): the spill file's name.</summary>
    public string Id { get; }

    public ProcessLaunch Launch { get; }

    /// <summary>The command as the model sent it.</summary>
    public string Label => Launch.Label;

    /// <summary>The header's word: the shell or the language.</summary>
    public string Kind => Launch.Kind;

    public int Pid { get; }

    public OutputBuffer Output { get; }

    /// <summary>
    /// Whether the user (and the model) are told when it exits; the registry's flag. The model's seeded poll is skipped when it already read
    /// the ending (<see cref="ExitSeen"/>, 2026-12-07).
    /// </summary>
    public bool Notify { get; set; }

    /// <summary>
    /// The user's own run (2026-10-11, <c>/cmd --bg</c>, the user's call): <c>/process</c> and its window show it, the model's
    /// <c>process</c> tool never does (<see cref="ProcessRegistry.ListForModel"/>, <see cref="ProcessRegistry.FindForModel"/>), and its
    /// exit is always alerted (<see cref="ProcessAlert.Mine"/>) for the screen's report, never a seeded poll. Set before the watch starts.
    /// </summary>
    public bool Mine { get; internal set; }

    /// <summary>
    /// Who waits on a foreground run (2026-12-05, the user's ask: <c>/process</c> lists foreground runs too), set by <see cref="ShellRunner.Start"/>
    /// and kept after the run leaves its list: the footer's waiter clause, and which runs <see cref="ProcessRegistry.Background"/> may move.
    /// Null for a run the registry started, and for the doctor's probes.
    /// </summary>
    public ForegroundOwner? Owner { get; internal set; }

    /// <summary>Whether <see cref="ProcessRegistry.Background"/> moved it from the foreground (2026-12-05): the footer says so while it stays listed.</summary>
    public bool Moved { get; internal set; }

    /// <summary>Completes once <see cref="TryDetach"/> won (2026-12-05): the waiter's wait ends there, and it returns without a kill.</summary>
    public Task Detached => _detached.Task;

    /// <summary>
    /// The waiter's claim before it kills the run (a timeout, Esc, the user's stop): false once the run was moved to the background, which
    /// then owns it (2026-12-05, review #2 pass 11: a move landing as the timeout fired would adopt a run the tool then killed). True again
    /// for a second claim. It also upgrades a stop's claim (<see cref="TryClaimEndFresh"/>, 2026-12-07, review #36), so a stop whose kill
    /// fails can no longer give it back.
    /// </summary>
    public bool TryClaimEnd()
    {
        while (true)
        {
            int was = Volatile.Read(ref _hold);
            if (was == HoldDetached)
            {
                return false;
            }

            if (was == HoldEnding || Interlocked.CompareExchange(ref _hold, HoldEnding, was) == was)
            {
                return true;
            }
        }
    }

    /// <summary>
    /// A stop's claim (2026-12-06, review #15; Stopping since 2026-12-07, review #36): <paramref name="mine"/> when this call took it, not a
    /// claim already made (the waiter's, or another stop's), so a stop whose kill fails gives back its own claim alone.
    /// </summary>
    internal bool TryClaimEndFresh(out bool mine)
    {
        int was = Interlocked.CompareExchange(ref _hold, HoldStopping, HoldForeground);
        mine = was == HoldForeground;
        return was != HoldDetached;
    }

    /// <summary>
    /// A stop's claim (<see cref="TryClaimEndFresh"/>) given back after a kill that failed (review #15): the run can be moved again. Only a
    /// claim no waiter has upgraded (review #36).
    /// </summary>
    internal void ReleaseEnd() => Interlocked.CompareExchange(ref _hold, HoldForeground, HoldStopping);

    /// <summary>The registry's claim before it adopts the run: false once its end was claimed (or it was moved already). Sets <see cref="Detached"/>.</summary>
    internal bool TryDetach()
    {
        if (Interlocked.CompareExchange(ref _hold, HoldDetached, HoldForeground) != HoldForeground)
        {
            return false;
        }

        _detached.TrySetResult();
        return true;
    }

    /// <summary>The child tied to the app from now on (<see cref="ShellChild.TieToApp"/>): a moved run ends with the registry, as a background start does.</summary>
    internal void TieToApp() => _child.TieToApp();

    /// <summary>How many lines the last <c>poll</c> had seen; the registry's cursor into <see cref="Output"/>.</summary>
    public long PollCursor { get; set; }

    /// <summary>The streams' unfinished lines that poll showed as it set <see cref="PollCursor"/> (2026-10-19, the second shell review): what <c>wait</c>'s <c>until</c> passes over.</summary>
    public IReadOnlyList<OutputLine> ShownUnfinished { get; set; } = [];

    /// <summary>
    /// The model read its whole ending (2026-12-07, <see cref="ProcessRegistry.Seen"/>): no seeded poll repeats it. Set and read under the
    /// registry's lock, so an exit racing the read can't add the note after it was taken back.
    /// </summary>
    public bool ExitSeen { get; internal set; }

    /// <summary>
    /// The model's <c>process wait</c> holds its turn on this run (2026-12-07, the user's ask): <c>/process</c>' footer says so while it runs.
    /// Set for the wait's span, cleared before the wait's result is built. A count of the waits since 2026-12-08 (review fix #29): of two
    /// parallel waits, the first to end no longer clears it for the other. Setting true or false begins or ends one wait.
    /// </summary>
    public bool ModelWaiting
    {
        get => Volatile.Read(ref _modelWaiters) > 0;
        internal set
        {
            if (value)
            {
                Interlocked.Increment(ref _modelWaiters);
                return;
            }

            // Never below none: an end with no wait begun is nothing.
            int was;
            do
            {
                was = Volatile.Read(ref _modelWaiters);
            }
            while (was > 0 && Interlocked.CompareExchange(ref _modelWaiters, was - 1, was) != was);
        }
    }

    private int _modelWaiters;

    /// <summary>Whether <see cref="Kill"/> ended it (a timeout, a <c>kill</c>, the app's exit) rather than its own exit.</summary>
    public bool Killed { get; private set; }

    /// <summary>
    /// Whether the user stopped it by hand (2026-10-05, Ctrl+K twice in <c>/process</c>'s window, <see cref="ProcessRegistry.StopByUser"/>):
    /// the alert and the model's poll say "stopped by you" / "stopped by the user" rather than a bare kill. Only when the kill
    /// landed: a child that exited on its own just before the stop keeps its own exit.
    /// </summary>
    public bool StoppedByUser => Killed && Volatile.Read(ref _userStop);

    /// <summary>The user's stop asked for (<see cref="ProcessRegistry.StopByUser"/>), before the kill; <paramref name="on"/> false clears it after a kill that failed (review #15).</summary>
    internal void MarkUserStop(bool on = true) => Volatile.Write(ref _userStop, on);

    /// <summary>Whether a user's stop was asked for already, landed or not (2026-12-07, review #7): a second stop leaves the first one's mark.</summary>
    internal bool UserStopMarked => Volatile.Read(ref _userStop);

    /// <summary>
    /// Whether the child runs in a job of its own (2026-10-12, the shell review; Windows, <see cref="ProcessChild"/>): <see cref="Kill"/>
    /// ends it whole, and <see cref="Dispose()"/> closes it — which, for a background command's kill-on-close job, ends what is left in it.
    /// </summary>
    public bool InJob => _child.InJob;

    /// <summary>
    /// Who stopped it besides a kill (2026-11-30, the shell sandboxing plan's §2): <see cref="ShellStop.Watch"/> when the descendant watch ended
    /// its job over a program it started. The watch ends the job with <c>ChildJob.Terminate</c>, never <see cref="Kill"/>, so <see cref="Killed"/>
    /// stays false; every header reads this before the exit code. Kept after <see cref="Dispose()"/>.
    /// </summary>
    public ShellStop StoppedBy => _child.WatchStop is null ? ShellStop.None : ShellStop.Watch;

    /// <summary>What the watch stopped it over, for the user's 👮 line and the model's text; null unless <see cref="StoppedBy"/> is the watch.</summary>
    public WatchHit? WatchHit => _child.WatchStop;

    /// <summary>
    /// Which of the job's caps it reached (§1), null for none. A limit doesn't stop the command, so this is a note after the real exit. A
    /// message that lands after a foreground result was built misses that result but is logged and kept for later views.
    /// </summary>
    public ShellLimitHit? LimitHit => _child.LimitHit;

    /// <summary>Whether it ran isolated (an AppContainer or Seatbelt): a refused start never makes a session, so the launch's backend says it.</summary>
    public bool Isolated => Launch.Containment is { Backend: not ShellBackend.None };

    /// <summary>
    /// Whether the child itself has exited, its pumps perhaps still draining (2026-10-12): on a Mac a background command's leader
    /// stays a zombie while its group has members (<see cref="GroupChild"/>), so its pid is no way to ask.
    /// </summary>
    internal bool ChildHasExited => _child.HasExited;

    /// <summary>Completes with the exit code once the process is gone and both pumps have drained.</summary>
    public Task<int> Exited => _exited.Task;

    /// <summary>
    /// The registry's watch of this session (<c>ProcessRegistry.WatchAsync</c>): done once its exit is noted, alerted and evicted as it will be
    /// (2026-10-24, the CI-like run: a test waited a fixed 50 ms after the exit for it, and on two busy cores the alert was not there yet).
    /// </summary>
    internal Task Watched { get; set; } = Task.CompletedTask;

    public bool HasExited => _exited.Task.IsCompleted;

    /// <summary>The exit code, or null while running.</summary>
    public int? ExitCode => _exited.Task.IsCompletedSuccessfully ? _exited.Task.Result : null;

    /// <summary>Since the start, to the exit once there is one.</summary>
    public TimeSpan Elapsed => _time.GetElapsedTime(_started, Volatile.Read(ref _ended) is var end && end != 0 ? end : _time.GetTimestamp());

    /// <summary>Called by the runner once the process has exited and both pumps are done.</summary>
    internal void Complete(int exitCode)
    {
        Volatile.Write(ref _ended, _time.GetTimestamp());
        _exited.TrySetResult(exitCode);
    }

    /// <summary>
    /// True once it exited within <paramref name="timeout"/> — or <paramref name="orWhen"/> completed (2026-10-12, <c>process wait</c>'s
    /// <c>until</c>: a line that matched); false on the timeout. The token's cancellation throws.
    /// </summary>
    public async Task<bool> WaitAsync(TimeSpan timeout, CancellationToken cancellationToken, Task? orWhen = null)
    {
        if (HasExited || orWhen?.IsCompleted == true)
        {
            return true;
        }

        using var stop = new CancellationTokenSource();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stop.Token, cancellationToken);
        var delay = Task.Delay(timeout, _time, linked.Token);
        var done = await (orWhen is null ? Task.WhenAny(_exited.Task, delay) : Task.WhenAny(_exited.Task, orWhen, delay)).ConfigureAwait(false);
        if (done == delay)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return false;
        }

        stop.Cancel();
        return true;
    }

    /// <summary>
    /// How often a watched run's view is drawn without a new line (2026-12-06, Item #9: <c>/cmd</c>'s private interval until then, shared now
    /// with <c>run_command</c> and <c>execute_code</c>), so a header's time ticks.
    /// </summary>
    public static readonly TimeSpan DrawInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// <see cref="WaitAsync"/> that draws as the run prints (2026-12-06, Item #9; <c>/cmd</c>'s loop until then): <paramref name="draw"/> on the
    /// caller's own flow (never a pump thread) at each new line and every <paramref name="interval"/>, on this session's clock. True once it
    /// exited (drawn once more, the pumps drained) or <paramref name="orWhen"/> completed; false on the timeout; the token's cancellation throws,
    /// unless the run has already exited (2026-12-07, review #58: the exit is checked first, as <see cref="WaitAsync"/> does).
    /// One wait of each kind at a time, all ended with the loop.
    /// </summary>
    public async Task<bool> WatchAsync(TimeSpan timeout, TimeSpan interval, Action draw, CancellationToken cancellationToken, Task? orWhen = null)
    {
        ArgumentNullException.ThrowIfNull(draw);
        using var appended = new SemaphoreSlim(0);
        bool closed = false;   // set before the unsubscribe (review #67): a raise already under way never touches the disposed semaphore
        void Wake()
        {
            if (!Volatile.Read(ref closed) && appended.CurrentCount == 0)
            {
                appended.Release();
            }
        }

        Output.Appended += Wake;
        long started = _time.GetTimestamp();
        using var waits = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Task? line = null;
        Task? tick = null;
        try
        {
            while (true)
            {
                if (HasExited || orWhen?.IsCompleted == true)
                {
                    draw();
                    return true;
                }

                cancellationToken.ThrowIfCancellationRequested();

                var left = timeout - _time.GetElapsedTime(started);
                if (left <= TimeSpan.Zero)
                {
                    return false;
                }

                line ??= appended.WaitAsync(waits.Token);
                tick ??= Task.Delay(interval < left ? interval : left, _time, waits.Token);
                await (orWhen is null ? Task.WhenAny(Exited, line, tick) : Task.WhenAny(Exited, orWhen, line, tick)).ConfigureAwait(false);
                line = line.IsCompleted ? null : line;
                tick = tick.IsCompleted ? null : tick;
                draw();
            }
        }
        finally
        {
            Volatile.Write(ref closed, true);
            Output.Appended -= Wake;
            waits.Cancel();
        }
    }

    /// <summary>Text to the child's stdin, as sent (a <c>submit</c> adds its own newline); a closed or exited child is a no-op that returns false.</summary>
    public async Task<bool> WriteAsync(string data, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (_inputClosed || HasExited)
        {
            return false;
        }

        try
        {
            await _child.StandardInput.WriteAsync(data.AsMemory(), cancellationToken).ConfigureAwait(false);
            await _child.StandardInput.FlushAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
        {
            // The child closed its end: what was sent is lost, as on a terminal.
            DiagnosticLog.Debug(ShellKinds.Category, $"{Id}: stdin write failed ({ex.Message})");
            return false;
        }
    }

    /// <summary>Closes the child's stdin (a read there sees end of input); a foreground run does this at once.</summary>
    public void CloseInput()
    {
        if (_inputClosed)
        {
            return;
        }

        _inputClosed = true;
        try
        {
            _child.StandardInput.Close();
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
        {
            // Already gone.
        }
    }

    /// <summary>
    /// Ends the process and everything it started, parent first; a no-op once it has exited. True when the kill was sent
    /// (2026-10-05, the code review: <see cref="ProcessRegistry.StopByUser"/> reads it, since a child gone on its own while its pumps
    /// still drain is not <see cref="HasExited"/> yet but is past killing).
    /// </summary>
    public bool Kill()
    {
        bool was = Killed;
        try
        {
            // On a Mac also after the child's own exit while what it left is still running and its output still drains (the code review,
            // 2026-10-12: a background `server & exit` could not be stopped): the group kill reaches it.
            if (!_child.HasExited || (!HasExited && _child.HoldsLeftovers))
            {
                // Set before the kill: the exit watch reads it as the exit lands, so set after it a fast kill would read as "exited N".
                Killed = true;
                _child.Kill();
                return true;
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException or AggregateException)
        {
            // Already gone, or not ours to kill: the wait ends either way. Not killed by us (2026-12-06, review #15: a kill that threw left
            // Killed set, so a later end read "stopped by the user"). A kill that landed before stays (2026-12-07, review #7).
            Killed = was;
        }

        return false;
    }

    /// <summary>
    /// Kills what still runs, then waits for the kill to land before the handle goes (2026-09-22):
    /// <c>TerminateProcess</c> returns before the process is gone, and the exit is noticed by a wait
    /// on the handle whose callback runs on the pool. <c>Process.Dispose</c> unregisters that wait,
    /// and a callback already queued then returns without raising <c>Exited</c> — so the runner's
    /// <c>WaitForExitAsync</c> never completes and <see cref="Exited"/> stays pending for good. CI
    /// lost that race (a starved pool under 16 sessions: <c>ProcessToolTests</c> timed out after
    /// 60 s). <c>Process.WaitForExit(int)</c> raises <c>Exited</c> itself when it finds the process
    /// gone, so the pump completes first; a child that ignores the kill past <see cref="DisposeGrace"/>
    /// is completed here as <c>-1</c>, the code a killed child gives, so a dispose never leaves a
    /// pending exit.
    /// </summary>
    public void Dispose() => Dispose(DisposeGrace);

    /// <summary>
    /// <see cref="Dispose()"/> without blocking a thread on the grace (2026-10-12, the shell review: a tool's ESC and timeout paths
    /// disposed on the turn's thread, up to <see cref="DisposeGrace"/> blocked there for a child slow to die): the kill, then the
    /// exit awaited (the pumps drained too) for up to the grace on the real clock, then the handle — <see cref="Dispose(TimeSpan)"/>
    /// with no wait left, whose <c>WaitForExit(0)</c> still raises a missed exit as the comment above needs.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        Kill();
        CloseInput();
        if (!HasExited)
        {
            // The grace's timer let go as soon as the child is gone (2026-10-22, review F6: each dispose left a 5 s timer behind).
            using var grace = new CancellationTokenSource();
            var delay = Task.Delay(DisposeGrace, grace.Token);
            await Task.WhenAny(_exited.Task, delay).ConfigureAwait(false);
            grace.Cancel();
        }

        Dispose(TimeSpan.Zero);
    }

    /// <summary><see cref="Dispose()"/> with <paramref name="grace"/> for the kill to land: <see cref="ProcessRegistry.Dispose"/> kills all, waits for all at once, then disposes each with none.</summary>
    internal void Dispose(TimeSpan grace)
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Kill();
        CloseInput();
        if (!HasExited)
        {
            try
            {
                _child.WaitForExit((int)grace.TotalMilliseconds);
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // Already gone: the handle is invalid, the wait moot.
            }
        }

        _child.Dispose();
        if (!HasExited)
        {
            DiagnosticLog.Debug(ShellKinds.Category, $"{Id}: still running after the kill's grace; completed as -1");   // or its pumps still draining
            Complete(-1);
        }
    }
}

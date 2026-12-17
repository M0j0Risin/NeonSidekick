using System.Globalization;
using System.Text.RegularExpressions;
using NeonSidekick.UI;

namespace NeonSidekick.App;

/// <summary>The long connects that run behind the input line (2026-09-29): one slot each.</summary>
public enum BackgroundJobKind
{
    /// <summary>An embedded model's download (and the llama.cpp runtime it needs).</summary>
    EmbeddedDownload,

    /// <summary>The MCP servers' connect wave.</summary>
    Mcp,

    /// <summary>Voice input's setup: the Whisper, Silero and Vosk downloads and loads.</summary>
    Voice,

    /// <summary>Speech output's setup: the TTS server's probe, or Kokoro's download and load.</summary>
    Speech,

    /// <summary>
    /// The embedded model's first-prompt warm-up (2026-12-02, the user's yes): the next turn's system prompt and tools read ahead, so the
    /// first message reads only its own lines. Last, so the strip shows it after the setups.
    /// </summary>
    Warmup,
}

/// <summary>How a background job ended.</summary>
public enum JobEnd
{
    Ok,
    Cancelled,
    Failed,
}

/// <summary>A background job's end, with the exception it failed with.</summary>
public readonly record struct JobOutcome(JobEnd End, Exception? Error = null);

/// <summary>
/// The long connects the screen runs behind the input line (2026-09-29, the user's ask: nothing on the line worked while an
/// embedded model downloaded — the download ran inside <c>/server</c> under a watcher that honoured Ctrl+C alone and held
/// every other key; the MCP wave and the voice and speech setups, whose first run downloads models, did the same). One slot
/// per <see cref="BackgroundJobKind"/>, the reflection job's shape (<c>ChatScreen.StartLearn</c>):
///
/// <para><see cref="StartAsync"/> runs on the idle loop. A job of the same kind still running is cancelled and awaited first,
/// and its end dropped — so a session never connects twice at once (voice's <c>Unload</c> would dispose a recognizer the other
/// is loading). The work is called on the loop's own thread, not <c>Task.Run</c>, so each session's synchronous prefix (its
/// unload, its flags) runs where it always did, with the microphone disarmed.</para>
///
/// <para>A job that ends within <see cref="Grace"/> of its start never goes behind the line: its end runs in line, before
/// <see cref="StartAsync"/> returns, as the connect's report did before — a TTS server's probe, a quick MCP wave, a voice
/// setup whose models are on disk. Only a longer one leaves the line to the user. The grace runs on the screen's clock, so a
/// test's manual clock keeps every job in line unless the test moves it.</para>
///
/// <para>The work's <c>phase</c> labels are kept (<see cref="Progress"/> reads the percentage or count off them) for the hint
/// row's strip (<see cref="Strip"/>), read per draw and on the tick from any thread. The end is queued from the pool and the
/// screen's alert signal nudges the idle read; <see cref="DrainAsync"/> runs the queued ends on the loop, at its top — never
/// under a reply, so an embedded model's connect never replaces the client a turn streams from. Nothing here writes.</para>
/// </summary>
public sealed partial class BackgroundJobs
{
    private static readonly BackgroundJobKind[] Kinds = Enum.GetValues<BackgroundJobKind>();

    private readonly Job?[] _slots = new Job?[Kinds.Length];
    // The job with its end (2026-12-03, the review's #52): a stop after the end was queued (its slot already free) drops it here, never delivered.
    // A list under its own lock, not a queue (2026-12-08, review #64): DrainAsync(kind) takes one kind's ends out and keeps the rest in order.
    private readonly List<(Job Job, JobOutcome Outcome)> _done = [];
    private readonly Lock _doneGate = new();
    private readonly Action _signal;
    private readonly TimeProvider _time;

    /// <summary>How long <see cref="StartAsync"/> waits for a job before leaving it behind the line: half a second, short enough not to feel held.</summary>
    public static readonly TimeSpan Grace = TimeSpan.FromMilliseconds(500);

    private const string Category = "Jobs";

    /// <param name="signal">Ends the idle read so the loop top drains (the screen's <c>SignalAlert</c>); called from the pool.</param>
    /// <param name="time">The screen's clock, for <see cref="Grace"/>.</param>
    public BackgroundJobs(Action signal, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(time);
        _signal = signal;
        _time = time;
    }

    /// <summary>
    /// Starts <paramref name="work"/> as <paramref name="kind"/>'s job, superseding one still running (cancelled, awaited, its
    /// end dropped), and waits up to <paramref name="grace"/> (<see cref="Grace"/> when null) for it: ended by then,
    /// <paramref name="onDone"/> runs here; else it runs on the loop at a later <see cref="DrainAsync"/>. The token handed to the work
    /// is linked to <paramref name="appToken"/>; an end the app token caused is dropped. True when the job is left running behind the line.
    /// A zero <paramref name="grace"/> (2026-12-02, the startup's and a profile switch's setups, whose ends are quiet) returns as soon as
    /// the work's synchronous start has run, so the loop reads keys at once; the end still comes at a later drain. Every end is logged with
    /// the job's time (<see cref="BackgroundJobText.EndLogLine"/>), so a log shows what each setup cost.
    /// </summary>
    public async Task<bool> StartAsync(BackgroundJobKind kind, Func<Action<string>, CancellationToken, Task> work, Func<JobOutcome, Task> onDone, CancellationToken appToken,
        TimeSpan? grace = null)
    {
        ArgumentNullException.ThrowIfNull(work);
        ArgumentNullException.ThrowIfNull(onDone);
        await StopAsync(kind).ConfigureAwait(false);
        var job = new Job(kind, CancellationTokenSource.CreateLinkedTokenSource(appToken), onDone, appToken, _time.GetTimestamp());
        Volatile.Write(ref _slots[(int)kind], job);
        Task task;
        // A download the work starts is stopped from /downloads by this job's own cancel (2026-12-07), never Cancel(kind): a later start of the
        // same kind supersedes this one, and a stale row's ⏸ must not cancel its successor. Its end comes as JobEnd.Cancelled, as Cancel's does.
        var outerOwner = Downloads.DownloadRegistry.Owner;
        Downloads.DownloadRegistry.Owner = () => CancelJob(job);
        try
        {
            task = work(job.SetLabel, job.Cts.Token);
        }
        catch (Exception e)
        {
            task = Task.FromException(e);
        }
        finally
        {
            Downloads.DownloadRegistry.Owner = outerOwner;
        }

        job.Task = task;
        var wait = grace ?? Grace;
        if (!task.IsCompleted && wait > TimeSpan.Zero)
        {
            using var waiting = new CancellationTokenSource();
            await Task.WhenAny(task, Task.Delay(wait, _time, waiting.Token)).ConfigureAwait(false);
            waiting.Cancel();
        }

        if (task.IsCompleted)
        {
            // In line: no continuation was attached, so nothing else sees this end.
            Interlocked.CompareExchange(ref _slots[(int)kind], null, job);
            var outcome = Outcome(job, task);
            LogEnd(job, outcome.End, dropped: false);
            job.Cts.Dispose();
            if (!appToken.IsCancellationRequested)
            {
                await onDone(outcome).ConfigureAwait(false);
            }

            return false;
        }

        // Attached only now, so an end during the grace was the branch above's alone.
        _ = task.ContinueWith(static (t, state) => ((Job)state!).Owner!.Complete((Job)state!, t), job.WithOwner(this), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        return true;
    }

    /// <summary>
    /// A task that ends when <paramref name="kind"/>'s running job does (2026-12-02, a turn waiting out the warm-up), or a completed one when
    /// none runs; never throws the job's error. A cancel of <paramref name="cancellationToken"/> ends the wait (as a cancelled task), not the job.
    /// </summary>
    public Task WhenEndedAsync(BackgroundJobKind kind, CancellationToken cancellationToken)
    {
        if (Volatile.Read(ref _slots[(int)kind])?.Task is not { } task || task.IsCompleted)
        {
            return Task.CompletedTask;
        }

        // The job's own end, its error swallowed; the caller's token cuts the wait alone.
        var ended = task.ContinueWith(static _ => { }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        return ended.WaitAsync(cancellationToken);
    }

    /// <summary>Whether <paramref name="kind"/>'s job is running. Any thread.</summary>
    public bool Running(BackgroundJobKind kind) => Volatile.Read(ref _slots[(int)kind]) is not null;

    /// <summary>The last label <paramref name="kind"/>'s job reported, or null. Any thread.</summary>
    public string? Label(BackgroundJobKind kind) => Volatile.Read(ref _slots[(int)kind])?.Label;

    /// <summary>
    /// Cancels <paramref name="kind"/>'s job, if one runs (the strip's double-click, a profile switch); its end is still
    /// delivered — <see cref="JobEnd.Cancelled"/> — so its owner says so. True when one was running.
    /// </summary>
    public bool Cancel(BackgroundJobKind kind)
    {
        if (Volatile.Read(ref _slots[(int)kind]) is not { } job || job.Task is { IsCompleted: true })
        {
            return false;   // one that ended already isn't cancelled (2026-12-03, the review's #52): its end is on its way
        }

        VoiceSession.SafeCancel(job.Cts);
        return true;
    }

    // A job's own cancel, only while it still holds its slot and runs (2026-12-07, the downloads pane's ⏸ and ✕).
    private void CancelJob(Job job)
    {
        if (ReferenceEquals(Volatile.Read(ref _slots[(int)job.Kind]), job) && job.Task is not { IsCompleted: true })
        {
            VoiceSession.SafeCancel(job.Cts);
        }
    }

    /// <summary>Whether an end waits for <see cref="DrainAsync"/>: the idle read's arm-time check, so one queued before the read armed is not lost.</summary>
    public bool HasCompletions
    {
        get
        {
            lock (_doneGate)
            {
                return _done.Count > 0;
            }
        }
    }

    /// <summary>Runs the queued ends on the caller's thread (the loop), oldest first.</summary>
    public Task DrainAsync() => DrainWhereAsync(null);

    /// <summary>
    /// Runs only <paramref name="kind"/>'s queued ends, oldest first, the others left in order for the loop top (2026-12-08, review #64: the
    /// downloads pane moves the embedded line on while it holds the screen).
    /// </summary>
    public Task DrainAsync(BackgroundJobKind kind) => DrainWhereAsync(kind);

    // One end taken under the lock per round, its OnDone run outside it.
    private async Task DrainWhereAsync(BackgroundJobKind? kind)
    {
        while (true)
        {
            (Job Job, JobOutcome Outcome) done;
            lock (_doneGate)
            {
                int at = kind is { } only ? _done.FindIndex(d => d.Job.Kind == only) : (_done.Count > 0 ? 0 : -1);
                if (at < 0)
                {
                    return;
                }

                done = _done[at];
                _done.RemoveAt(at);
            }

            if (done.Job.Dropped)
            {
                continue;
            }

            await done.Job.OnDone(done.Outcome).ConfigureAwait(false);
        }
    }

    /// <summary>Cancels and awaits every job, their ends dropped (the screen's exit): nothing is left touching a session being disposed.</summary>
    public async Task CancelAllAsync()
    {
        foreach (var kind in Kinds)
        {
            await StopAsync(kind).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The hint row's part (2026-09-29): each running job's glyph (<see cref="BackgroundJobText.Glyph"/>), with its
    /// <see cref="Progress"/> after a space when the label carries one — <c>⠋ 📥 42% ⠋ 🔌 1/3</c>; empty with none. Any thread. Pinned.
    /// Every job carries a spinner left of its glyph since 2026-11-30 (the user's picks: the spinner sits left of the thing it's doing,
    /// and the MCP, voice and speech set-ups stand still as long as a download), one frame for the whole rule (<see cref="SpinnerNow"/>),
    /// so two jobs never show two frames. The download's had it after its glyph from 2026-10-01 (the user's ask: a multi-GB file's
    /// percentage stands still for long stretches) to keep the 📥 the shared strip's first cells for its click; the lower rule takes
    /// each kind as its own item now, so nothing rests on that. The frame turns with the clock, so the pane's tick redraws the row.
    /// <paramref name="which"/> (2026-11-23) keeps only the kinds it answers true for: the lower rule takes each kind as its own item
    /// (the status bar took all but the download until 2026-11-25). Null keeps every kind.
    /// </summary>
    public string Strip(Func<BackgroundJobKind, bool>? which = null)
    {
        var parts = new List<string>(Kinds.Length);
        foreach (var kind in Kinds)
        {
            if ((which is null || which(kind)) && Volatile.Read(ref _slots[(int)kind]) is { } job)
            {
                string glyph = SpinnerNow(_time) + " " + BackgroundJobText.Glyph(kind);
                parts.Add(Progress(job.Label) is { } progress ? glyph + " " + progress : glyph);
            }
        }

        return string.Join(" ", parts);
    }

    /// <summary>
    /// The strip spinner's frame <paramref name="elapsed"/> into a job: the reply spinner's frames (<see cref="Theme.SpinnerFrames"/>,
    /// each one cell, so the row never shifts) at the pane's own rate, one per <see cref="ScreenPane.Tick"/>. Pinned.
    /// </summary>
    public static string SpinnerFrame(TimeSpan elapsed) =>
        Theme.SpinnerFrames[(int)(Math.Max(0, elapsed.Ticks) / ScreenPane.Tick.Ticks % Theme.SpinnerFrames.Length)];

    /// <summary>
    /// The lower rule's one spinner frame now (2026-11-30, the user's asks): read from the clock against timestamp 0, an origin every caller
    /// shares, so the jobs, the reflection's 🧠 and the update's 📦 turn in step. Pinned.
    /// </summary>
    public static string SpinnerNow(TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        return SpinnerFrame(time.GetElapsedTime(0));
    }

    /// <summary>
    /// What a label says of the progress: its trailing percentage (a download's <c>downloading X (6.1 GB)… 42%</c>), or an
    /// MCP wave's count (<c>connecting MCP servers (1 of 3)</c> reads <c>1/3</c>); null for anything else. Pinned.
    /// </summary>
    public static string? Progress(string? label)
    {
        if (string.IsNullOrEmpty(label))
        {
            return null;
        }

        var percent = PercentPattern().Match(label);
        if (percent.Success)
        {
            return percent.Groups[1].Value + "%";
        }

        var count = CountPattern().Match(label);
        return count.Success
            ? int.Parse(count.Groups[1].Value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture) + "/" + int.Parse(count.Groups[2].Value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)
            : null;
    }

    /// <summary>
    /// <paramref name="strip"/> with its last percentage (<c>⠋ 📥 42%</c>) replaced by <paramref name="percent"/>; unchanged with none
    /// (2026-12-17: the lower rule's 📥 gives the whole install's percent in place of the file's). Pinned.
    /// </summary>
    public static string WithPercent(string strip, string percent) =>
        StripPercentPattern().Replace(strip, percent, 1);

    [GeneratedRegex(@"(\d{1,3})%\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex PercentPattern();

    [GeneratedRegex(@"\d{1,3}%(?!.*\d%)", RegexOptions.CultureInvariant)]
    private static partial Regex StripPercentPattern();

    [GeneratedRegex(@"\((\d+) of (\d+)\)\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex CountPattern();

    /// <summary>Cancels and awaits <paramref name="kind"/>'s job with its end dropped: a job superseded, or the screen's exit, a switch turned off.</summary>
    public async Task StopAsync(BackgroundJobKind kind)
    {
        // An end already queued for this kind is dropped too (2026-12-03, the review's #52): Complete frees the slot right after queueing it.
        lock (_doneGate)
        {
            foreach (var (queued, _) in _done)
            {
                if (queued.Kind == kind)
                {
                    queued.Dropped = true;
                }
            }
        }

        if (Volatile.Read(ref _slots[(int)kind]) is not { } job)
        {
            return;
        }

        job.Dropped = true;
        VoiceSession.SafeCancel(job.Cts);
        try
        {
            if (job.Task is { } task)
            {
                await task.ConfigureAwait(false);
            }
        }
        catch (Exception)
        {
            // Its end is dropped: a cancel or a failure of work nobody waits for any more.
        }

        Interlocked.CompareExchange(ref _slots[(int)kind], null, job);
    }

    /// <summary>
    /// The job's task ended (on the pool): its end queued, its slot freed and the read nudged — unless it was dropped. The end is queued before the
    /// slot frees (2026-12-02, a gate flake: <see cref="Running"/> read false while <see cref="DrainAsync"/> found nothing yet), so "not running"
    /// always means its end is there to drain.
    /// </summary>
    private void Complete(Job job, Task task)
    {
        var outcome = Outcome(job, task);
        if (job.Dropped || job.AppToken.IsCancellationRequested)
        {
            Interlocked.CompareExchange(ref _slots[(int)job.Kind], null, job);
            LogEnd(job, outcome.End, dropped: true);
            job.Cts.Dispose();
            return;
        }

        LogEnd(job, outcome.End, dropped: false);
        job.Cts.Dispose();
        lock (_doneGate)
        {
            _done.Add((job, outcome));
        }

        Interlocked.CompareExchange(ref _slots[(int)job.Kind], null, job);
        _signal();
    }

    /// <summary>The job's end in the log with its time since its start (2026-12-02): what each setup cost, the voice's included.</summary>
    private void LogEnd(Job job, JobEnd end, bool dropped) =>
        Diagnostics.DiagnosticLog.Debug(Category, BackgroundJobText.EndLogLine(job.Kind, end, dropped, _time.GetElapsedTime(job.Started)));

    /// <summary>
    /// How <paramref name="task"/> ended. A session may swallow the cancel into a result (the LLM probes do; speech sets
    /// "cancelled" and rethrows), so the token is read, not only the task's state.
    /// </summary>
    private static JobOutcome Outcome(Job job, Task task) =>
        job.Cts.IsCancellationRequested || task.IsCanceled
            ? new JobOutcome(JobEnd.Cancelled)
            : task.IsFaulted
                ? new JobOutcome(JobEnd.Failed, task.Exception!.InnerExceptions.Count == 1 ? task.Exception.InnerException : task.Exception)
                : new JobOutcome(JobEnd.Ok);

    private sealed class Job(BackgroundJobKind kind, CancellationTokenSource cts, Func<JobOutcome, Task> onDone, CancellationToken appToken, long started)
    {
        private string? _label;

        public BackgroundJobKind Kind { get; } = kind;

        /// <summary>The clock's timestamp at the start, for the end's log line.</summary>
        public long Started { get; } = started;

        public CancellationTokenSource Cts { get; } = cts;

        public Func<JobOutcome, Task> OnDone { get; } = onDone;

        public CancellationToken AppToken { get; } = appToken;

        public Task? Task { get; set; }

        public BackgroundJobs? Owner { get; private set; }

        private volatile bool _dropped;

        public bool Dropped
        {
            get => _dropped;
            set => _dropped = value;
        }

        public string? Label => Volatile.Read(ref _label);

        public void SetLabel(string label) => Volatile.Write(ref _label, label);

        public Job WithOwner(BackgroundJobs owner)
        {
            Owner = owner;
            return this;
        }
    }
}

using NeonSidekick.Diagnostics;

namespace NeonSidekick.Perf;

/// <summary>
/// The performance bar's clock (2026-09-29): while the bar is on it reads its <see cref="IPerfSource"/> once every
/// <see cref="Interval"/> on a timer of the injected <see cref="TimeProvider"/> and keeps the latest reading (the last ten
/// too, for the spark look's sparklines, until 2026-10-12, when spark went); off, the timer stops and the source is disposed, so an
/// unused bar costs nothing — NVML or PDH is opened only while it shows. The pane asks <see cref="Read"/> from its own
/// tick, under its own lock; the sampling never runs there.
/// <para>Since 2026-12-02 (the startup-hangs plan's #8) neither does the source's open: <see cref="Ensure(bool)"/>, called from the pane's draw
/// under its lock, only starts the timer, and the first <see cref="Tick"/> opens the source on the timer's thread (the bar shows no reading until
/// then, as before its first sample). A stop hands the source's dispose to the pool; <see cref="Dispose"/> (the exit) still closes it before
/// it returns, waiting out an open in progress, so NVML is never left open at the exit (the 2026-10-24 hang).</para>
/// </summary>
public sealed class PerfSampler : IDisposable
{
    /// <summary>How often the machine is read. Pinned.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    private const string Category = "Perf";

    private readonly Func<IPerfSource> _factory;
    private readonly TimeProvider _time;
    private readonly object _gate = new();

    // Held while the source samples and while a stop disposes it: a tick in flight never samples a disposed source.
    private readonly object _sampleGate = new();

    /// <summary>A stop's close on the pool (under <c>_gate</c>), so <see cref="Dispose"/> waits it out too (2026-12-03, the review's #6): the exit never leaves a source closing.</summary>
    private Task _closing = Task.CompletedTask;
    private IPerfSource? _source;
    private ITimer? _timer;
    private PerfSnapshot _latest;
    private long _version;
    private bool _warned;
    private bool _disposed;
    private PerfReads _reads = PerfReads.All;

    // Moves with every start and stop: an open that finishes after a stop (or a stop and a start) sees it changed and closes what it opened.
    private long _generation;

    public PerfSampler(Func<IPerfSource> factory, TimeProvider time)
    {
        _factory = factory ?? throw new ArgumentNullException(nameof(factory));
        _time = time ?? throw new ArgumentNullException(nameof(time));
    }

    /// <summary>Whether the timer runs.</summary>
    public bool Running
    {
        get { lock (_gate) { return _timer is not null; } }
    }

    /// <summary>
    /// Samples what <paramref name="reads"/> asks for (later on 2026-09-30: the checked meters' readers alone), from the next
    /// reading on; <see cref="PerfReads.None"/> stops the sampling.
    /// </summary>
    public void Ensure(PerfReads reads)
    {
        lock (_gate)
        {
            _reads = reads;
        }

        Ensure(reads != PerfReads.None);
    }

    /// <summary>
    /// Starts the sampling (the first reading at once) or stops it; the same state again does nothing. After <see cref="Dispose"/>
    /// a start does nothing (2026-10-24, the leftover process: the screen's teardown disposed the sampler and its last draws
    /// started it again, so <c>/exit</c> ended with NVML open and its timer sampling, the state an exit can hang in).
    /// </summary>
    public void Ensure(bool on) => Ensure(on, closeNow: false);

    private void Ensure(bool on, bool closeNow)
    {
        IPerfSource? stopped = null;
        lock (_gate)
        {
            if (on && _timer is null && !_disposed)
            {
                _generation++;
                _timer = _time.CreateTimer(_ => Tick(), null, TimeSpan.Zero, Interval);   // the source opens on the first tick
            }
            else if (!on && _timer is not null)
            {
                _timer.Dispose();
                _timer = null;
                _generation++;
                stopped = _source;
                _source = null;
                _latest = PerfSnapshot.None;
                _version++;
            }
        }

        if (closeNow)
        {
            // The exit: a tick opening or sampling now is waited out (it closes its own open, the generation having moved), then the source closes here.
            lock (_sampleGate)
            {
                stopped?.Dispose();
            }

            return;
        }

        if (stopped is not null)
        {
            var close = Task.Run(() =>
            {
                lock (_sampleGate)
                {
                    stopped.Dispose();
                }
            });
            lock (_gate)
            {
                _closing = Task.WhenAll(_closing, close);
            }
        }
    }

    /// <summary>The source on the timer's thread, opened on the first tick after a start; null when none is wanted now. Under <c>_sampleGate</c>.</summary>
    private IPerfSource? SourceToSample(out PerfReads reads)
    {
        long generation;
        lock (_gate)
        {
            reads = _reads;
            if (_source is not null || _timer is null || _disposed)
            {
                return _source;
            }

            generation = _generation;
        }

        IPerfSource opened;
        try
        {
            opened = _factory();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            WarnOnce($"The performance bar's source did not open ({ex.GetType().Name}: {ex.Message}); it shows nothing.");
            opened = new NullPerfSource();
        }

        lock (_gate)
        {
            if (generation == _generation && _timer is not null && !_disposed && _source is null)
            {
                _source = opened;
                return opened;
            }
        }

        opened.Dispose();   // stopped (or stopped and started again) while it opened
        return null;
    }

    /// <summary>The latest reading and a version that moves with each reading.</summary>
    public (PerfSnapshot Latest, long Version) Read()
    {
        lock (_gate)
        {
            return (_latest, _version);
        }
    }

    private void Tick()
    {
        lock (_sampleGate)
        {
            if (SourceToSample(out var reads) is not { } source)
            {
                return;
            }

            PerfSnapshot reading;
            try
            {
                reading = source.Sample(reads);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                WarnOnce($"The performance bar could not read the machine ({ex.GetType().Name}: {ex.Message}).");
                reading = PerfSnapshot.None;
            }

            lock (_gate)
            {
                if (!ReferenceEquals(source, _source))
                {
                    return;   // stopped (or stopped and started again) while it sampled
                }

                _latest = reading;
                _version++;
            }
        }
    }

    private void WarnOnce(string message)
    {
        if (!_warned)
        {
            _warned = true;
            DiagnosticLog.Warn(Category, message);
        }
    }

    /// <summary>
    /// Stops the sampling for good: a later <see cref="Ensure(bool)"/> opens no source (as <c>HaLive</c> refuses after its own). Synchronous: the
    /// source is closed before it returns, an open in progress waited out.
    /// </summary>
    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
        }

        Ensure(false, closeNow: true);
        Task closing;
        lock (_gate)
        {
            closing = _closing;
        }

        try
        {
            closing.Wait();
        }
        catch (AggregateException ex)
        {
            DiagnosticLog.Debug(Category, "a stopped source's close failed: " + ex.InnerException?.Message);
        }
    }
}

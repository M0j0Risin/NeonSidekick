using NeonSidekick.UI;

namespace NeonSidekick.Midi;

/// <summary>
/// A held button's line scroll (2026-12-26, the user's pick: it repeats while the pedal is down). A press always steps once; one of
/// <c>line-up</c>/<c>line-down</c> with a release to wait for then steps again after <see cref="Delay"/> and every <see cref="Every"/>, until
/// its token fires (the release, a pulled cable, MIDI input off, a profile switch, the MIDI pane) or another scroll is pressed. A step is only
/// posted; the keys drop a repeat while the one before it waits, so a busy screen skips steps and never scrolls on to catch up. Any thread.
/// </summary>
public sealed class ButtonRepeat : IDisposable
{
    /// <summary>How long a button is held before it repeats.</summary>
    public static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(400);

    /// <summary>How often it repeats then.</summary>
    public static readonly TimeSpan Every = TimeSpan.FromMilliseconds(100);

    private readonly TimeProvider _time;
    private readonly Action<ButtonAction> _repeat;
    private readonly Lock _gate = new();
    private ITimer? _timer;
    private bool _disposed;

    /// <param name="time">The repeats' clock.</param>
    /// <param name="repeat">One more step of a held button, called on the clock's thread: it must only queue.</param>
    public ButtonRepeat(TimeProvider time, Action<ButtonAction> repeat)
    {
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _repeat = repeat ?? throw new ArgumentNullException(nameof(repeat));
    }

    /// <summary><paramref name="action"/> pressed (its first step is the caller's): another scroll's repeat ends, and its own starts when it has one.</summary>
    public void Press(ButtonAction action, CancellationToken released)
    {
        if (!ButtonActions.Scrolls(action))
        {
            return;
        }

        lock (_gate)
        {
            _timer?.Dispose();
            _timer = null;
            if (_disposed || !ButtonActions.Repeats(action) || !released.CanBeCanceled || released.IsCancellationRequested)
            {
                return;
            }

            var held = new Held(action, released);
            held.Timer = _timer = _time.CreateTimer(state => Tick((Held)state!), held, Delay, Every);
        }
    }

    private void Tick(Held held)
    {
        lock (_gate)
        {
            if (_timer is null || !ReferenceEquals(_timer, held.Timer))
            {
                return;   // another press took over, or this one ended
            }

            if (held.Released.IsCancellationRequested)
            {
                _timer.Dispose();
                _timer = null;
                return;
            }
        }

        _repeat(held.Action);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _timer?.Dispose();
            _timer = null;
        }
    }

    private sealed class Held(ButtonAction action, CancellationToken released)
    {
        public ButtonAction Action { get; } = action;

        public CancellationToken Released { get; } = released;

        public ITimer? Timer { get; set; }
    }
}

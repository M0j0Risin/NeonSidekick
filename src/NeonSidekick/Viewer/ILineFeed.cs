using NeonSidekick.Diagnostics;
using NeonSidekick.Shell;

namespace NeonSidekick.Viewer;

/// <summary>
/// What a line window (<see cref="LogWindowThread"/>) shows (2026-10-05, when <c>/process</c>'s window came to share the log
/// window's engine): the lines, a word when there are more, the title and the empty line, and a key of its own. The window
/// owns its feed and disposes it as it closes. <see cref="DiagnosticFeed"/> is <c>/log</c>'s, <see cref="ProcessFeed"/> a
/// background process's.
/// </summary>
internal interface ILineFeed : IDisposable
{
    /// <summary><see cref="DiagnosticBuffer.CopySince"/>'s contract: the lines from <paramref name="from"/> on, and the oldest <see cref="LogLine.Seq"/> held.</summary>
    long CopySince(long from, List<LogLine> into);

    /// <summary>Raised when there are lines to read or the title may have changed; outside any lock, never to block.</summary>
    event Action? Appended;

    /// <summary>The window's title; compared as a string, so a change the feed makes (an exit, an armed key) reaches it.</summary>
    string Title(bool following);

    /// <summary>The line the window shows with nothing held.</summary>
    string Empty { get; }

    /// <summary>
    /// A key the window has no use for, on its thread, before it goes to the terminal (<see cref="TerminalHandoff"/>). True when
    /// the feed took it; the window then reads the title again. <paramref name="repeat"/> is the keyboard's auto-repeat
    /// (<see cref="ViewerState.IsAutoRepeat"/>): a feed's two-press key counts only fresh presses, though it still takes the repeat.
    /// </summary>
    bool Key(int virtualKey, bool control, bool repeat);
}

/// <summary><c>/log</c>'s feed: the run's <see cref="DiagnosticBuffer"/>, exactly as the log window read it before the feed came (2026-10-05).</summary>
internal sealed class DiagnosticFeed(DiagnosticBuffer buffer) : ILineFeed
{
    public event Action? Appended
    {
        add => buffer.Appended += value;
        remove => buffer.Appended -= value;
    }

    public long CopySince(long from, List<LogLine> into) => buffer.CopySince(from, into);

    public string Title(bool following) => LogViewText.TitleFor(following);

    public string Empty => LogViewText.Empty;

    public bool Key(int virtualKey, bool control, bool repeat) => false;

    public void Dispose()
    {
        // The buffer is the run's, not the window's.
    }
}

/// <summary>
/// A background process's output as a line feed (2026-10-05, <c>/process</c>'s window): each line's <see cref="LogLine.Seq"/>
/// is its <see cref="OutputBuffer"/> number, stable across drops; stdout reads as <see cref="DiagnosticLevel.Info"/> and stderr as
/// <see cref="DiagnosticLevel.Warning"/>, so stderr takes the warning colour. <see cref="Appended"/> is raised for every line
/// (<see cref="OutputBuffer.Appended"/>, on the pump's thread), at the exit, and when an armed kill key lapses, so the title
/// follows. Ctrl+K twice (<see cref="ProcessKillArm"/>) calls <c>stop</c> on the window's thread; B twice (2026-12-05, the user's ask) calls
/// <c>background</c> while the run is a foreground <c>run_command</c> or <c>/cmd</c> one, and a press of either key drops the other's arm.
/// </summary>
internal sealed class ProcessFeed : ILineFeed
{
    /// <summary>Ctrl+K's virtual-key code.</summary>
    public const int VkK = 0x4B;

    /// <summary>B's virtual-key code (2026-12-05), taken without Control: Ctrl+B is the chat's <c>/browser</c>.</summary>
    public const int VkB = 0x42;

    private readonly ProcessSession _session;
    private readonly Action<ProcessSession> _stop;
    private readonly Action<ProcessSession>? _background;
    private readonly TimeProvider _time;
    private readonly ProcessKillArm _arm = new();
    private readonly ProcessKillArm _backArm = new();
    private readonly List<OutputLine> _scratch = [];
    private readonly Lock _gate = new();
    private readonly CancellationTokenSource _closed = new();
    private ITimer? _lapse;
    private volatile bool _disposed;

    public ProcessFeed(ProcessSession session, Action<ProcessSession> stop, TimeProvider time, Action<ProcessSession>? background = null)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _stop = stop ?? throw new ArgumentNullException(nameof(stop));
        _background = background;
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _session.Output.Appended += Raise;
        // Cancelled as the window closes (2026-10-05, the code review): a pending continuation held the feed for the life of the
        // process, one more per reopen of a long-running one.
        _ = _session.Exited.ContinueWith(_ => Raise(), _closed.Token, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    public event Action? Appended;

    /// <summary>The session shown.</summary>
    public ProcessSession Session => _session;

    public long CopySince(long from, List<LogLine> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        lock (_gate)
        {
            return Copy(_session.Output, from, _scratch, into);
        }
    }

    /// <summary>
    /// <paramref name="buffer"/>'s lines from number <paramref name="from"/> on as log lines (their numbers the <c>Seq</c>, stderr a
    /// warning) added to <paramref name="into"/>, through <paramref name="scratch"/>; returns the oldest number kept. Pure over the buffer.
    /// </summary>
    internal static long Copy(OutputBuffer buffer, long from, List<OutputLine> scratch, List<LogLine> into)
    {
        scratch.Clear();
        long first = buffer.CopyFrom(from, scratch);
        long number = Math.Max(from, first);
        foreach (var line in scratch)
        {
            into.Add(new LogLine(number++, line.IsError ? DiagnosticLevel.Warning : DiagnosticLevel.Info, line.Text));
        }

        return first;
    }

    public string Title(bool following)
    {
        var now = _time.GetUtcNow();
        return ProcessWindowText.Title(_session, following, _arm.IsArmed(now), _backArm.IsArmed(now));
    }

    /// <summary>Whether B may move the run (2026-12-05): a foreground <c>run_command</c> or <c>/cmd</c> run still running, not moved yet.</summary>
    private bool Movable => _background is not null && !_session.HasExited && !_session.Moved && _session.Owner is ForegroundOwner.RunCommand or ForegroundOwner.Cmd;

    public string Empty => ProcessWindowText.Empty;

    public bool Key(int virtualKey, bool control, bool repeat)
    {
        if (virtualKey == VkB && !control)
        {
            return BackgroundKey(repeat);
        }

        if (virtualKey != VkK || !control)
        {
            return false;
        }

        _backArm.Disarm();

        if (_session.HasExited)
        {
            // Nothing left to stop (2026-10-05, the code review): the key goes on to the chat as it did before the window took it,
            // rather than vanishing without a word. The arm is dropped, so the title loses its prompt.
            _arm.Press(_time.GetUtcNow(), exited: true);
            return false;
        }

        if (repeat)
        {
            return true;   // a held Ctrl+K is one press (2026-10-05, the code review): taken, so it never reaches the chat, but no second
        }

        switch (_arm.Press(_time.GetUtcNow(), exited: false))
        {
            case KillPress.Armed:
                // The title goes back once the window lapses: a tick just past it raises Appended, and the title is read again.
                _lapse?.Dispose();
                _lapse = _time.CreateTimer(_ => Raise(), null, ProcessKillArm.Window + TimeSpan.FromMilliseconds(50), Timeout.InfiniteTimeSpan);
                break;
            case KillPress.Fire:
                _lapse?.Dispose();
                _lapse = null;
                _stop(_session);
                break;
        }

        return true;
    }

    /// <summary>B pressed (2026-12-05): taken only while <see cref="Movable"/>; the first arms it (the title asks), a second within the window moves it.</summary>
    private bool BackgroundKey(bool repeat)
    {
        if (!Movable)
        {
            _backArm.Disarm();
            return false;
        }

        if (repeat)
        {
            return true;   // a held B is one press
        }

        _arm.Disarm();
        switch (_backArm.Press(_time.GetUtcNow(), exited: false))
        {
            case KillPress.Armed:
                _lapse?.Dispose();
                _lapse = _time.CreateTimer(_ => Raise(), null, ProcessKillArm.Window + TimeSpan.FromMilliseconds(50), Timeout.InfiniteTimeSpan);
                break;
            case KillPress.Fire:
                _lapse?.Dispose();
                _lapse = null;
                _background!(_session);
                break;
        }

        Raise();
        return true;
    }

    private void Raise()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            Appended?.Invoke();
        }
        catch
        {
            // A reader that fails must not take the pump down with it.
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _session.Output.Appended -= Raise;
        _closed.Cancel();
        _closed.Dispose();
        _lapse?.Dispose();
    }
}

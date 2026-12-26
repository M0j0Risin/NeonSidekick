using Spectre.Console;

namespace NeonSidekick.UI;

/// <summary>A mouse button the input area answers to.</summary>
public enum MouseButton
{
    Left,
    Right,
}

/// <summary>One thing the user did at the console: a key, a paste, a click, a drag, a release, or a wheel notch.</summary>
public abstract record InputEvent
{
    private InputEvent()
    {
    }

    /// <summary>A key press, as <c>Console.ReadKey</c> would report it.</summary>
    public sealed record Key(ConsoleKeyInfo Info) : InputEvent;

    /// <summary>
    /// A burst of characters that arrived together — the terminal's paste — as one block, line
    /// breaks as <c>'\n'</c>, tabs as <c>'\t'</c> (<see cref="PasteBurst"/> decides what is a burst).
    /// It is never a key: no Enter inside it submits anything.
    /// </summary>
    public sealed record Paste(string Text) : InputEvent
    {
        /// <summary>
        /// The next chunk of the paste before it (2026-11-29, the line's undo): set by <see cref="PasteBurst.Coalesce"/> on a joined run's
        /// first paste, so the editor folds it into that paste's undo step. The app's own pastes (a photo's path, a draft file) leave it false.
        /// </summary>
        public bool Continues { get; init; }
    }

    /// <summary>
    /// A mouse button pressed at a cell; <see cref="X"/> / <see cref="Y"/> are screen-buffer coordinates, 0-based. <see cref="Opener"/>
    /// (2026-11-01, clickable links and paths): a left click with the OS's link chord held, Ctrl on Windows, Option or Shift on a Mac
    /// (<see cref="LinkText.Chord"/>); a right click never carries it. <see cref="At"/> (2026-11-07, the code review): when the reader queued it, a
    /// <see cref="TimeProvider.System"/> timestamp (<see cref="Stamped"/>), so a click read late is judged by when it was pressed
    /// (<see cref="ScreenPane.ClickIsStale"/>); 0 for one that was never stamped (the parser's, a test's).
    /// </summary>
    public sealed record Click(int X, int Y, MouseButton Button, bool Opener = false, long At = 0) : InputEvent;

    /// <summary>
    /// <paramref name="input"/> as a reader queues it (2026-11-07): a <see cref="Click"/> stamped with <paramref name="now"/>, unless it carries a time
    /// already; anything else as it is. Pure.
    /// </summary>
    public static InputEvent Stamped(InputEvent input, long now) =>
        input is Click { At: 0 } click ? click with { At = now } : input;

    /// <summary>
    /// The mouse moved to a cell with the left button held (a selection being dragged); the same
    /// coordinates as <see cref="Click"/>. Only the left button drags: a move with the right
    /// button held is nothing.
    /// </summary>
    public sealed record Drag(int X, int Y) : InputEvent;

    /// <summary>
    /// The left button let go at a cell (2026-09-28, for a picture dragged onto the chat line: the drop); the same
    /// coordinates as <see cref="Click"/>. The right button's release is nothing. Every reader that has no use for one
    /// lets it pass as nothing, as it lets a <see cref="Drag"/> pass.
    /// </summary>
    public sealed record Release(int X, int Y) : InputEvent;

    /// <summary>
    /// The wheel turned at a cell; <see cref="Notches"/> is signed, positive away from the user
    /// (up), one record's worth (a plain wheel is ±1; a fine-resolution one may report more or, for
    /// a fraction of a notch, still 1). Reaches the app only while a pane holds the wheel
    /// (<c>WindowsConsoleInput.HoldWheel</c>); otherwise a notch hands the mouse back to the terminal.
    /// </summary>
    public sealed record Wheel(int X, int Y, int Notches) : InputEvent;

    /// <summary>
    /// A command line a click made (2026-10-12, the home bar: a chip's pane, its confirm, the picker), read as a command chord
    /// is — the idle line runs it, a pane does it in place or closes for it, the watch under a reply hands it to the screen —
    /// so the hook that made it never opens a pane itself. Every reader that has no use for one lets it pass as nothing.
    /// <see cref="Midi"/> (2026-11-12, the MIDI plan): a learned MIDI button's line (<see cref="KeySource.PostCommand"/>), flashed as it runs.
    /// </summary>
    public sealed record Command(string Line, bool Midi = false) : InputEvent;

    /// <summary>
    /// A learned MIDI button's action (2026-12-26, <see cref="KeySource.PostButton"/>): the idle line, a pane and the watch under a reply each do
    /// what theirs is, and every other reader lets it pass as nothing. <see cref="At"/>: when it was pressed, on the key source's clock, so one
    /// nobody could read in time is dropped rather than done late. <see cref="Released"/>: fires as the button is let go, for the actions that
    /// last while it is held (<see cref="ButtonActions.Holds"/>); it is the press's own, so another button's release ends nothing of this one's,
    /// and one let go before anybody read it says so.
    /// </summary>
    public sealed record ButtonPress(ButtonAction Action, long At, CancellationToken Released = default) : InputEvent;

    /// <summary>
    /// The window changed size while an overlay is open (2026-11-02, review P7-3: an open info, menu, folder or approval pane laid itself out
    /// only on a key, so after a resize it kept the old width's lines and hit tests until one came). Posted by the pane's tick once it has
    /// rebuilt the screen (<see cref="KeySource.Post"/>); the panes show themselves again on it, every other reader lets it pass as nothing,
    /// and one read with no overlay open is dropped.
    /// </summary>
    public sealed record Resize : InputEvent;
}

/// <summary>
/// The stream <see cref="KeySource"/> reads: keys, clicks, drags, releases and wheel notches in the order they happened. The
/// contracts every source keeps: <see cref="ReadAsync"/> returns null <em>only</em> on cancellation
/// (a Spectre prompt loops on a null and would spin on one from a dead source), and both
/// <see cref="IsAvailable"/> and <see cref="ReadAsync"/> throw <see cref="InvalidOperationException"/>
/// once there is no keyboard — a redirected stdin, or a scripted console that ran dry.
/// </summary>
public interface IInputEvents
{
    /// <summary>An event is queued and <see cref="Read"/> will return it at once.</summary>
    bool IsAvailable { get; }

    /// <summary>The queued event <see cref="Read"/> would return next is a mouse event — a click, a drag, a release or a wheel notch, never a key or a paste (false when none is queued).</summary>
    bool NextIsMouse { get; }

    /// <summary>The next queued event, or null when none is queued. Never blocks.</summary>
    InputEvent? Read();

    /// <summary>The next event, waiting for one; null when <paramref name="cancellationToken"/> fires first.</summary>
    Task<InputEvent?> ReadAsync(CancellationToken cancellationToken);
}

/// <summary>
/// An <see cref="IAnsiConsoleInput"/> (Spectre's <c>DefaultInput</c>, a <c>TestConsoleInput</c>) as
/// an <see cref="IInputEvents"/>: keys only.
///
/// <para>Spectre's real console throws <see cref="TaskCanceledException"/> from its <c>ReadKeyAsync</c>
/// when the token fires (its poll loop is a <c>Task.Delay</c> on it), so that is caught here and
/// turned into the null the interface promises. The wake word's first live run crashed the
/// published exe through exactly that path. <b>[scar]</b></para>
/// </summary>
public sealed class KeyEvents : IInputEvents
{
    private readonly IAnsiConsoleInput _input;

    public KeyEvents(IAnsiConsoleInput input)
    {
        _input = input ?? throw new ArgumentNullException(nameof(input));
    }

    public bool IsAvailable => _input.IsKeyAvailable();

    public bool NextIsMouse => false;

    public InputEvent? Read() => _input.IsKeyAvailable() && _input.ReadKey(true) is { } key ? new InputEvent.Key(key) : null;

    public async Task<InputEvent?> ReadAsync(CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        try
        {
            return await _input.ReadKeyAsync(true, cancellationToken).ConfigureAwait(false) is { } key ? new InputEvent.Key(key) : null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }
}

/// <summary>
/// What the home bar's hook made of a click (<see cref="KeySource.HomeBarClick"/>, 2026-10-12): not its own
/// (<see cref="NotOurs"/>), done (<see cref="Spent"/>), or a command line to run as a chord would (<see cref="Run"/>).
/// </summary>
public readonly record struct HomeClick(bool Taken, string? Line)
{
    public static readonly HomeClick NotOurs = default;

    public static readonly HomeClick Spent = new(true, null);

    public static HomeClick Run(string line) => new(true, line);
}

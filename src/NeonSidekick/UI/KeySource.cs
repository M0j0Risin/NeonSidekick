using NeonSidekick.Diagnostics;
using Spectre.Console;

namespace NeonSidekick.UI;

/// <summary>What the interrupt watcher saw while a turn was running.</summary>
public enum Interrupt
{
    None,
    /// <summary>ESC: the turn's token was cancelled.</summary>
    Cancel,

    /// <summary>An accept key (push-to-talk again, or Enter) cancelled the accept token; the watcher then ran to its stop.</summary>
    Accept,
}

/// <summary>
/// The only reader of <see cref="IAnsiConsoleInput"/> in the interactive shell, with a type-ahead
/// buffer so keys pressed while a reply streams are kept for the next input line rather than lost.
/// The input is read as <see cref="IInputEvents"/> — keys and mouse clicks in order — when the
/// source is one (<see cref="WindowsConsoleInput"/>), else through the <see cref="KeyEvents"/>
/// adapter; only <see cref="ReadInputAsync"/> (the input line and the two panes) ever sees a click, every other
/// read drops them.
///
/// <para>During a turn <see cref="WatchAsync"/> polls for keys: ESC cancels the turn (unless the
/// caller's soft-cancel hook spends it first — the screen's stop of a reply being read aloud),
/// everything else — a key, a paste — is buffered. It polls <see cref="IAnsiConsoleInput.IsKeyAvailable"/> rather than
/// awaiting <see cref="IAnsiConsoleInput.ReadKeyAsync"/>: a scripted console that has run dry throws
/// from the latter, which would kill the watcher before a later key arrived. A real console with
/// redirected stdin throws from <c>IsKeyAvailable</c> itself, which means "no keyboard" and the
/// watcher simply waits to be stopped. Two things borrow the keys from the watcher, each run on
/// its task with the poll paused and the buffer set aside: a completed line's hook (a mid-turn
/// command's pane) and a pane request (<see cref="RequestPaneAsync"/>: the <c>ask_user</c> tool,
/// which runs on the turn task and must not read keys itself).</para>
///
    /// <para>Given the chat line's editor (<see cref="InputLine.Editor"/>, 2026-09-25, the user's ask: under <c>/botchat</c>
/// the arrows, the history, the lists and the mouse did nothing until the turn ended), the watcher buffers nothing: every
/// key, paste, drag and input-row click edits the draft exactly as the idle line would, Enter hands the edited line to the
/// line hook, and the draft outlives the watch. Without one (no pane) the keys are type-ahead as before.</para>
///
/// <para>It is itself an <see cref="IAnsiConsoleInput"/> that serves the buffer first, so a Spectre
/// prompt shown on a <see cref="ConsoleWithInput"/> over it sees type-ahead too.</para>
///
/// <para>Windows assumption: <c>Console.ReadKey</c> decodes key events, so an ESC keypress is
/// unambiguous. On a raw VT stream ESC is also the first byte of every terminal reply and would
/// need a disambiguation timeout.</para>
/// </summary>
public sealed class KeySource : IAnsiConsoleInput
{
    public static readonly TimeSpan DefaultPollInterval = TimeSpan.FromMilliseconds(15);

    private readonly IInputEvents _events;
    private readonly TimeSpan _poll;
    private readonly Queue<InputEvent> _buffer = new();
    private Task _pendingLine = Task.CompletedTask;

    // Events posted from another thread (2026-11-02, review P7-3: the pane's resize), and the waiting read's wake: a post cancels it, and
    // the read takes the posted event next.
    private readonly System.Collections.Concurrent.ConcurrentQueue<InputEvent> _posted = new();

    /// <summary>
    /// MIDI buttons' lines (2026-11-12, the MIDI plan) and actions (2026-12-26), in the order pressed: their own queue, so the watcher under a
    /// reply drains them without taking a pane's posted <see cref="InputEvent.Resize"/>.
    /// </summary>
    private readonly System.Collections.Concurrent.ConcurrentQueue<InputEvent> _commands = new();

    /// <summary>
    /// How long a button's action waits to be read (2026-12-26): one nobody could read by then (a blocking step, the gap between turns) is
    /// dropped, so the microphone never opens by surprise. A command waits as long as it takes.
    /// </summary>
    public static readonly TimeSpan ButtonStaleAfter = TimeSpan.FromSeconds(1.5);

    private readonly TimeProvider _time;
    private readonly object _wakeGate = new();
    private CancellationTokenSource? _wake;

    // The chords that reached the app from the console this session (2026-12-08, the user's ask and pick: the key check's "held · passed").
    private readonly HashSet<Hotkeys.KeyChord> _arrived = [];
    private readonly Lock _arrivedGate = new();

    /// <summary>
    /// Whether <paramref name="chord"/> reached the app from the console this session (2026-12-08, the user's ask and pick: <c>/keycheck</c> called
    /// Ctrl+Alt+S held, though it has always opened <c>/skills</c>; a program that registered a chord may still pass the key on). Only a real
    /// keystroke counts: a posted event (the Web UI's, a pane's) and a home-bar click never do. Safe from any thread.
    /// </summary>
    public bool Arrived(Hotkeys.KeyChord chord)
    {
        lock (_arrivedGate)
        {
            return _arrived.Contains(chord);
        }
    }

    /// <summary>
    /// The source's next event, noted for <see cref="Arrived"/> (2026-12-08, review #33): every raw read goes through here, so a chord read by
    /// <see cref="TakeQueued"/>, <see cref="ReadKey"/> or a drop of typed keys still counts as having reached the app.
    /// </summary>
    private InputEvent? ReadSource()
    {
        var e = _events.Read();
        NoteArrived(e);
        return e;
    }

    /// <summary>
    /// Notes a console event for <see cref="Arrived"/>: a key with Ctrl or Alt held, or a bare key that can be push-to-talk
    /// (<see cref="App.SettingsMenu.PushToTalkKeys"/>), the only keys the check asks about. Called where the console's events are read:
    /// <see cref="ReadInputAsync"/> and <see cref="WatchAsync"/>.
    /// </summary>
    private void NoteArrived(InputEvent? e)
    {
        if (e is not InputEvent.Key { Info: var info })
        {
            return;
        }

        bool ctrl = (info.Modifiers & ConsoleModifiers.Control) != 0;
        bool alt = (info.Modifiers & ConsoleModifiers.Alt) != 0;
        bool shift = (info.Modifiers & ConsoleModifiers.Shift) != 0;
        if (!ctrl && !alt && (shift || !App.SettingsMenu.IsPushToTalkCandidate(info.Key)))
        {
            return;
        }

        lock (_arrivedGate)
        {
            _arrived.Add(new Hotkeys.KeyChord(ctrl, alt, shift, info.Key));
        }
    }

    // The pane requests (RequestPaneAsync), posted from the turn task and served by the watcher:
    // the queue, the signal the no-keyboard wait wakes on, and whether a watcher runs at all.
    private readonly object _requestGate = new();
    private readonly Queue<PaneRequest> _requests = new();
    private TaskCompletionSource _requestSignal = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _watching;

    // The Web UI's ⏭️ (2026-11-12, plan what-would-it-take-tingly-ullman, PressCancel), under _requestGate: whether the running watch takes ESC
    // as a cancel, the one-shot press, the signal the no-keyboard wait wakes on, and how many watcher phases run now (a Kestrel thread can't
    // read the AsyncLocal s_inPhase).
    private bool _watchEscCancels;
    private bool _pressed;

    // The press was made through a pane that steps aside for it (2026-12-18): its phase's end keeps it, and the pane's return waits behind it.
    private bool _pressKept;
    private TaskCompletionSource _pressSignal = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _phases;

    // A MIDI line posted (2026-11-14, the review's #5), under _requestGate: what wakes the no-keyboard wait, as _pressSignal does for ⏭️.
    private TaskCompletionSource _commandSignal = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>ESC as the watch's cancel predicate sees it, for <see cref="PressCancel"/>.</summary>
    private static readonly ConsoleKeyInfo s_escape = new('\u001b', ConsoleKey.Escape, shift: false, alt: false, control: false);

    /// <summary>Set while a watcher's phase runs (a pane request, a line's hook), on the phase's own flow (later on 2026-10-14).</summary>
    private static readonly AsyncLocal<bool> s_inPhase = new();

    /// <summary>Whether a watcher runs now (a reply, a spinner, a load): a pane request is served (later on 2026-10-14).</summary>
    public bool Watching
    {
        get
        {
            lock (_requestGate)
            {
                return _watching;
            }
        }
    }

    /// <summary>
    /// Whether the code running now is a watcher's own phase (later on 2026-10-14): a pane it wants must run here, since a request would wait for
    /// the phase that posts it.
    /// </summary>
    public static bool InPhase => s_inPhase.Value;

    /// <summary>Runs first in every watch, on the watch's own flow (later on 2026-10-14: the screen marks what the watcher does as the PC's hand).</summary>
    public Action? OnWatch { get; set; }

    /// <param name="time">The clock a button's action is judged late by (<see cref="ButtonStaleAfter"/>); the system's by default.</param>
    public KeySource(IAnsiConsoleInput input, TimeSpan? pollInterval = null, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        _events = input as IInputEvents ?? new KeyEvents(input);
        _poll = pollInterval ?? DefaultPollInterval;
        _time = time ?? TimeProvider.System;
        if (_poll <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(pollInterval));
        }
    }

    /// <summary>Keys and pastes the watcher set aside for the next read.</summary>
    public int Buffered => _buffer.Count;

    private static bool IsPress(InputEvent e) => e is InputEvent.Key or InputEvent.Click;

    /// <summary>
    /// Drops the keys and clicks given so far, from the type-ahead and the console's own queue (2026-11-04, reviews P3-8, P10-6): what a pane with buttons must not read as a press after a wait the user typed or clicked through. Only when no reader is running.
    /// </summary>
    public void DropTypedKeys()
    {
        for (int left = _buffer.Count; left > 0; left--)
        {
            var e = _buffer.Dequeue();
            if (!IsPress(e))
            {
                _buffer.Enqueue(e);
            }
        }

        try
        {
            while (_events.IsAvailable && ReadSource() is { } queued)
            {
                if (!IsPress(queued))
                {
                    _buffer.Enqueue(queued);
                }
            }
        }
        catch (InvalidOperationException)
        {
            // Redirected stdin: no keyboard, so nothing was typed.
        }
    }

    /// <summary>
    /// The line hook still running after <see cref="WatchAsync(CancellationTokenSource, CancellationToken, Func{ConsoleKeyInfo, bool}?, CancellationTokenSource?, Func{string, Task{bool}}?)"/>
    /// returned (its <c>stop</c> fired while a pane the hook opened was reading the keys); a
    /// completed task when none. The hook owns the keys until it completes: await this before
    /// the next reader (the input line, a listen) starts.
    /// </summary>
    public Task PendingLine => _pendingLine;

    /// <summary>
    /// The text a run of typed-ahead events reads as, as one line: printable characters in order,
    /// Backspace taking the last one back; null when the run holds a paste (a pasted line is
    /// never a mid-turn command — it is type-ahead for the input line, which lays a paste out) or a
    /// typed line break (Ctrl+Enter, 2026-09-22, or Shift+Enter, 2026-12-06: a message of several lines is no command either).
    /// The Enter that ends the run is not part of it. Pinned.
    /// A run holding the line's undo or redo (Ctrl+Z, Ctrl+Y; 2026-11-29) is null too: it is replayed whole at the idle line, where
    /// the editor applies it, so "/clear", Ctrl+Z, "help" is never run as "/clearhelp".
    /// </summary>
    public static string? LineText(IEnumerable<InputEvent> events)
    {
        ArgumentNullException.ThrowIfNull(events);
        var text = new System.Text.StringBuilder();
        foreach (var e in events)
        {
            if (e is InputEvent.Paste || (e is InputEvent.Key { Info: var b } && (Keys.IsLineBreak(b) || InputLine.Editor.UndoKey(b) is not null)))
            {
                return null;
            }

            if (e is not InputEvent.Key { Info: var k })
            {
                continue;
            }

            if (k.KeyChar != '\0' && !char.IsControl(k.KeyChar))
            {
                text.Append(k.KeyChar);
            }
            else if (k.Key == ConsoleKey.Backspace && text.Length > 0)
            {
                text.Length -= char.IsLowSurrogate(text[^1]) && text.Length > 1 ? 2 : 1;
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// Where the watcher shows what was typed ahead: after every key it buffers, the text the
    /// buffer will read as goes to <see cref="ScreenPane.PreviewInput"/>, so a line typed during a
    /// reply is seen on the input row while it waits. Null (the default) shows nothing.
    /// </summary>
    public ScreenPane? Mirror { get; set; }

    /// <summary>
    /// Work for the live row (2026-12-07, the user's asks: the picture menu's <i>Attach to the chat</i> and <i>Use as ComfyUI input</i> while a
    /// reply runs): <see cref="RowWork.Events"/>, a replay fed to the live row as if typed, one undo step; or <see cref="RowWork.Phase"/>, a pane
    /// phase run as a tool's question is (the chords suppressed, the keys set aside, the row redrawn after).
    /// </summary>
    public abstract record RowWork
    {
        private RowWork()
        {
        }

        /// <summary>Events for the live row, as if typed (a picture's path pastes).</summary>
        public sealed record Events(IReadOnlyList<InputEvent> Replay) : RowWork;

        /// <summary>A pane phase over the reply (the ComfyUI input's workflow picker, then its fill of the row).</summary>
        public sealed record Phase(Func<Task> Run) : RowWork;
    }

    /// <summary>
    /// Where the watch under a reply asks for <see cref="RowWork"/> (2026-12-07), once a pass while it has a live row (<c>editor</c>), after the
    /// line commands and outside any pane phase; set once by the screen, as <see cref="Mirror"/> is. Null (the default, headless, the pane off):
    /// nothing is asked, and such work waits for the idle line. On the reading task: it must not block.
    /// </summary>
    public Func<RowWork?>? TakeRowWork { get; set; }

    /// <summary>
    /// The embedded model's kill switch (2026-10-01, the user's ask: Ctrl+Alt+Z since 2026-12-30, <see cref="Keys.IsKillSwitch"/>): run for the
    /// key wherever it is read — the idle line, a pane, a Spectre prompt, the watch under a reply or a spinner — and the key is
    /// spent there, never type-ahead, never part of a line. On the reading task: it must not block, and never throws. Null
    /// (the default, headless) and the key passes as any other. Every press goes to the hook: the screen's puts the model to sleep on the first
    /// and unloads it for good on a second inside its window (2026-12-30).
    /// </summary>
    public Action? KillSwitch { get; set; }

    /// <summary>
    /// The background learning's cancel (2026-10-04, the user's ask: Ctrl+L, <see cref="Keys.IsLearnCancel"/>): run for the key
    /// wherever it is read, <see cref="KillSwitch"/>'s contract — spent there, never type-ahead, on the reading task, must not
    /// block, never throws. Null (the default, headless) and the key passes as any other.
    /// </summary>
    public Action? LearnCancel { get; set; }

    /// <summary>
    /// A posted <see cref="InputEvent.Resize"/> read with no overlay open (2026-12-26, the welcome splash fitted again to a resized window):
    /// run on the reading task, then the event is dropped as ever. Set around the idle line's read alone, so it never runs inside a
    /// Spectre prompt. Never throws (<see cref="RunHook"/>). Null (the default): dropped.
    /// </summary>
    public Action? IdleResize { get; set; }

    /// <summary>
    /// The emoji picker over a reply (2026-12-05, the user's ask): run in a phase when the live row's ☺ is clicked or Ctrl+J pressed
    /// (<see cref="EditOutcome.EmojiPick"/>), the reply streaming on under it; the pick (null: none) lands at the live draft's cursor.
    /// The screen picks the token it closes on. Null (the default, headless): the click and the key do nothing under a reply.
    /// </summary>
    public Func<Task<string?>>? EmojiPick { get; set; }

    /// <summary>
    /// Whether a watch is feeding a live row now (2026-12-05): the input row's buttons show under the reply's spinner then
    /// (<see cref="ScreenPane.LiveRow"/>). Read by the draw thread.
    /// </summary>
    public bool LiveRow => Volatile.Read(ref _editor) is not null;

    /// <summary>
    /// The home bar's clicks (2026-10-12, the user's ask: a bar of Home Assistant chips under the perf bar): asked with every
    /// click wherever it is read — the idle line, a pane, the watch under a reply — ahead of every reader, so a chip acts
    /// without closing the pane open over it, and a right-click on one never reaches the line's paste. It answers
    /// <see cref="HomeClick.NotOurs"/> (the click goes on as read), <see cref="HomeClick.Spent"/> (done, nothing more) or a
    /// line (<see cref="HomeClick.Run"/>), which reads as an <see cref="InputEvent.Command"/>: a command chord's way.
    /// <see cref="KillSwitch"/>'s contract: on the reading task, must not block, never throws. Null (the default, headless):
    /// every click passes. Since 2026-10-13 the screen's hook answers a right-click on a toolbar glyph the same way (its double-click's line),
    /// and one on a bar's open space (the blanks' <c>/settings</c>, later that day).
    /// </summary>
    public Func<InputEvent.Click, HomeClick>? HomeBarClick { get; set; }

    /// <summary>
    /// Whether <paramref name="e"/> is a hooked chord's key and its hook took it: the kill switch's (<see cref="KillSwitch"/>) or
    /// the learning's cancel (<see cref="LearnCancel"/>, 2026-10-04; the method was the kill switch's alone until then).
    /// </summary>
    private bool SpentOnHook(InputEvent? e)
    {
        if (e is not InputEvent.Key { Info: var key })
        {
            return false;
        }

        var (hook, name) = Keys.IsKillSwitch(key) ? (KillSwitch, "kill switch")
            : Keys.IsLearnCancel(key) ? (LearnCancel, "learning's cancel")
            : (null, "");
        if (hook is null)
        {
            return false;
        }

        RunHook(hook, name);
        return true;
    }

    /// <summary>A hook run on the reading task: one that throws is a Debug line, never the read's end.</summary>
    private static void RunHook(Action hook, string name)
    {
        try
        {
            hook();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DiagnosticLog.Debug("Keys", "The " + name + " failed: " + ex.Message);
        }
    }

    /// <summary>
    /// <paramref name="e"/> as the home bar's hook (<see cref="HomeBarClick"/>) leaves it: unchanged when it is no click or
    /// not the bar's; null with <paramref name="spent"/> when the hook took it; an <see cref="InputEvent.Command"/> for the
    /// line it made.
    /// </summary>
    private InputEvent? OnHomeBar(InputEvent? e, out bool spent)
    {
        spent = false;
        if (e is not InputEvent.Click click || HomeBarClick is not { } hook)
        {
            return e;
        }

        HomeClick taken;
        try
        {
            taken = hook(click);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DiagnosticLog.Debug("Keys", "The home bar's click failed: " + ex.Message);
            return e;
        }

        if (!taken.Taken)
        {
            return e;
        }

        if (taken.Line is { } line)
        {
            return new InputEvent.Command(line);
        }

        spent = true;
        return null;
    }

    /// <summary>
    /// What a run of typed-ahead events reads as: printable characters in order, Backspace taking
    /// the last one back, and only the text after the last Enter (the lines before it are sent
    /// first, one per read); a Ctrl+Enter or Shift+Enter is a <c>'\n'</c> in the line, never its end (2026-09-22, 2026-12-06). A paste is its normalised text when the line will show it as text,
    /// else <see cref="PastePreview"/>-shaped (<c>[📋 +49 lines]</c>: the line numbers it
    /// when it lands), unbreakable as on the line (<paramref name="labels"/> says where those
    /// stand); Backspace takes a whole paste back. Pinned.
    /// </summary>
    public static string PreviewText(IEnumerable<InputEvent> events, out IReadOnlyList<(int Start, int Length)> labels)
    {
        ArgumentNullException.ThrowIfNull(events);
        var text = new System.Text.StringBuilder();
        // Each element's start and length in the text: a character (or pair) or a whole paste.
        var elements = new List<(int Start, int Length, bool Label)>();
        foreach (var e in events)
        {
            if (e is InputEvent.Paste paste)
            {
                string block = PasteText.Normalize(paste.Text);
                if (block.Length == 0)
                {
                    continue;
                }

                bool collapses = PasteBlocks.Collapses(block);
                string shown = collapses ? PasteBlocks.Unbreakable(PastePreview(block)) : block;
                elements.Add((text.Length, shown.Length, collapses));
                text.Append(shown);
                continue;
            }

            if (e is not InputEvent.Key { Info: var k })
            {
                continue;
            }

            if (k.KeyChar != '\0' && !char.IsControl(k.KeyChar))
            {
                if (elements.Count > 0 && !elements[^1].Label && char.IsLowSurrogate(k.KeyChar) && text.Length > 0 && char.IsHighSurrogate(text[^1]))
                {
                    elements[^1] = (elements[^1].Start, elements[^1].Length + 1, false);
                }
                else
                {
                    elements.Add((text.Length, 1, false));
                }

                text.Append(k.KeyChar);
            }
            else if (Keys.IsLineBreak(k))
            {
                elements.Add((text.Length, 1, false));
                text.Append('\n');
            }
            else if (k.Key == ConsoleKey.Enter)
            {
                text.Clear();
                elements.Clear();
            }
            else if (k.Key == ConsoleKey.Backspace && elements.Count > 0)
            {
                text.Length = elements[^1].Start;
                elements.RemoveAt(elements.Count - 1);
            }
        }

        labels = elements.Where(x => x.Label).Select(x => (x.Start, x.Length)).ToList();
        return text.ToString();
    }

    /// <summary>What a long paste reads as while it waits: the line's label without the number it will get. Pinned.</summary>
    public static string PastePreview(string block)
    {
        ArgumentNullException.ThrowIfNull(block);
        int lines = PasteBlocks.Lines(block);
        return $"[{PasteBlocks.TextGlyph} +{lines} {(lines == 1 ? "line" : "lines")}]";
    }

    /// <summary>
    /// A line the watcher offers to its line hook (2026-09-18): <see cref="Events"/> are the line's
    /// events with its Enter last (what the buffer held since the previous Enter), <see cref="Text"/>
    /// is <see cref="LineText"/> of them — null when the line holds a paste, which is never a
    /// command — and <see cref="Label"/> what the line reads as on a pane row (<see cref="LineLabel"/>).
    /// The events are what the screen keeps to send the line later, through the input line again. <see cref="Chord"/> is a
    /// command chord's line (<see cref="ChordLine"/>, later on 2026-10-02), never a typed one.
    /// </summary>
    public sealed record WatchedLine(string? Text, IReadOnlyList<InputEvent> Events, SubmittedLine? Line = null, bool Chord = false)
    {
        /// <summary>The line as a pane row shows it.</summary>
        public string Label => Line?.Label ?? LineLabel(Events);
    }

    /// <summary>
    /// A command chord's line (<see cref="Keys.ShortcutLine"/>) as the line hook is offered it: its bare command as the text, no
    /// events, and a <see cref="SubmittedLine"/> so the screen can leave it for the idle line or open its pane. The watcher's
    /// chord and, since 2026-10-01, one pressed in a pane under a reply (the screen's re-offer) are the same line.
    /// <see cref="WatchedLine.Chord"/> marks it (later on 2026-10-02): a window chord pressed again closes its window, where
    /// the typed command brings it forward.
    /// </summary>
    public static WatchedLine ChordLine(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return new WatchedLine(line, [], new SubmittedLine(line, line, [], line), Chord: true);
    }

    /// <summary>
    /// What a line's events read as on one row: <see cref="PreviewText"/> over them without the
    /// Enter that ends the run — printable characters, Backspace taking a character or a whole
    /// paste back, a collapsing paste as <c>[📋 +N lines]</c>, an inline paste as its
    /// text — with every line break folded to one space and the label's unbreakable blanks plain again, so a queue row stays one row. Pinned.
    /// </summary>
    public static string LineLabel(IReadOnlyList<InputEvent> line)
    {
        ArgumentNullException.ThrowIfNull(line);
        int count = line.Count > 0 && line[^1] is InputEvent.Key { Info: var last } && Keys.IsSend(last) ? line.Count - 1 : line.Count;
        string text = PreviewText(line.Take(count), out _);
        return text.Replace("\r\n", " ", StringComparison.Ordinal).Replace('\n', ' ').Replace('\r', ' ').Replace(' ', ' ');
    }

    /// <summary>
    /// The next event: a key or a paste from the type-ahead buffer first, then whatever the console has —
    /// a key, a paste, a click or a wheel notch. Returns <c>null</c> when <paramref name="cancellationToken"/> is
    /// cancelled; throws <see cref="InvalidOperationException"/> when there is no keyboard
    /// (redirected stdin, or a scripted console that ran dry). The input line, the menu pane and the
    /// info pane read here; they are the only readers that answer a click, the two panes the only
    /// ones that answer the wheel.
    ///
    /// <para>A source may throw <see cref="OperationCanceledException"/> when the token fires
    /// (Spectre's real console does, from a <c>Task.Delay</c> poll loop) or return null; both are
    /// the null this method promises. The wake word's first live run crashed the published exe
    /// through the throwing shape. <b>[scar]</b></para>
    /// </summary>
    public async Task<InputEvent?> ReadInputAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            InputEvent? e;
            if (_buffer.Count > 0)
            {
                e = _buffer.Dequeue();
            }
            else if (_posted.TryDequeue(out var posted))
            {
                e = posted;
            }
            else if (_commands.TryDequeue(out var pressed))
            {
                if (IsStale(pressed))
                {
                    continue;
                }

                e = pressed;
            }
            else
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return null;
                }

                using var wake = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                lock (_wakeGate)
                {
                    _wake = wake;
                }

                // Woken by a post, not cancelled: the posted event is read next. A null the source itself gives (its input gone, a cancel it
                // reads as null) goes to the caller as before, never read again in a loop.
                bool woken = false;
                try
                {
                    if (_posted.IsEmpty && _commands.IsEmpty)
                    {
                        e = await _events.ReadAsync(wake.Token).ConfigureAwait(false);
                        NoteArrived(e);
                    }
                    else
                    {
                        e = null;   // a post that came between the look above and the wake set: taken at once
                        woken = true;
                    }
                }
                catch (OperationCanceledException) when (wake.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                {
                    e = null;
                    woken = true;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    return null;
                }
                finally
                {
                    lock (_wakeGate)
                    {
                        if (ReferenceEquals(_wake, wake))
                        {
                            _wake = null;
                        }
                    }
                }

                // A source gives null when its token fires (IInputEvents.ReadAsync's contract), so a wake reaches it as a null too.
                if (woken || (e is null && wake.IsCancellationRequested && !cancellationToken.IsCancellationRequested))
                {
                    continue;
                }
            }

            if (e is InputEvent.Resize && Mirror?.OverlayOpen != true)
            {
                if (IdleResize is { } resized)
                {
                    RunHook(resized, "idle resize");
                }

                continue;   // a resize for an overlay that closed meanwhile (2026-11-02, review P7-3): the chat line never sees one
            }

            if (SpentOnHook(e))
            {
                continue;
            }

            // The home bar's clicks (2026-10-12): spent here, or made a command line.
            e = OnHomeBar(e, out bool spent);
            if (!spent)
            {
                return e;
            }
        }
    }

    /// <summary>
    /// <paramref name="e"/> queued from any thread (2026-11-02, review P7-3: the pane's <see cref="InputEvent.Resize"/>, from its tick): a
    /// waiting <see cref="ReadInputAsync"/> wakes and returns it; one not waiting reads it next. Never blocks.
    /// </summary>
    public void Post(InputEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);
        _posted.Enqueue(e);
        lock (_wakeGate)
        {
            _wake?.Cancel();
        }
    }

    /// <summary>
    /// A MIDI button's command line (2026-11-12, the MIDI plan), queued from the board's pump thread: it is read as a command chord is —
    /// the idle read returns it as an <see cref="InputEvent.Command"/> (<c>Midi</c> set), a pane does it in place or closes for it, and the
    /// watcher under a reply hands it to the screen's line hook (<see cref="ChordLine"/>), where the mid-reply rules decide. Where chords
    /// aren't read it is dropped, as a chord is. Never blocks.
    /// </summary>
    public void PostCommand(string line)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(line);
        PostPress(new InputEvent.Command(line, Midi: true));
    }

    /// <summary>
    /// A MIDI button's action (2026-12-26), queued from the board's pump thread behind whatever was pressed before it and stamped with now
    /// (<see cref="ButtonStaleAfter"/>); <paramref name="released"/> as <see cref="InputEvent.ButtonPress.Released"/>. <paramref name="repeat"/>: one
    /// more step of a held button, dropped while a step of that action still waits, so a busy screen never scrolls on to catch up. Never blocks.
    /// </summary>
    public void PostButton(ButtonAction action, CancellationToken released = default, bool repeat = false)
    {
        if (repeat && _commands.Any(e => e is InputEvent.ButtonPress waiting && waiting.Action == action))
        {
            return;
        }

        PostPress(new InputEvent.ButtonPress(action, _time.GetTimestamp(), released));
    }

    private bool IsStale(InputEvent e) => e is InputEvent.ButtonPress button && _time.GetElapsedTime(button.At) > ButtonStaleAfter;

    private void PostPress(InputEvent e)
    {
        _commands.Enqueue(e);
        lock (_requestGate)
        {
            _commandSignal.TrySetResult();   // the no-keyboard wait's wake (2026-11-14, the review's #5)
        }

        lock (_wakeGate)
        {
            _wake?.Cancel();
        }
    }

    /// <summary>What serving the MIDI presses came to (2026-12-26): the watch goes on, a phase outlived it, or an Esc button cancels.</summary>
    private enum Served
    {
        GoOn,
        Ended,
        Cancel,
    }

    /// <summary>
    /// What the running watch makes of a button's action (2026-12-26): its own keys' hooks. <paramref name="Accept"/> is null with no accept key;
    /// <paramref name="AcceptOver"/> says there is nothing left to accept (a listen being transcribed).
    /// </summary>
    private sealed record WatchButtons(bool EscCancels, Func<bool>? SoftCancel, Action? Accept, Func<bool>? AcceptOver, InputLine.Editor? Editor);

    /// <summary>
    /// The MIDI presses queued: each line (2026-11-12, the MIDI plan) run a command chord's way, the mid-reply rules deciding, dropped with no
    /// hook; each action (2026-12-26) as <see cref="ServeButtonAsync"/> has it, hook or none.
    /// The signal is re-armed before the drain (2026-11-14, the review's #5, as <see cref="TakePress"/>): a line posted after the drain
    /// completes the signal the next wait sees.
    /// </summary>
    private async Task<Served> ServeCommandsAsync(Func<WatchedLine, Task<bool>>? onLine, WatchButtons buttons, CancellationToken stop)
    {
        lock (_requestGate)
        {
            if (_commandSignal.Task.IsCompleted)
            {
                _commandSignal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }

        while (_commands.TryDequeue(out var pressed))
        {
            if (pressed is InputEvent.ButtonPress button)
            {
                if (!IsStale(button) && await ServeButtonAsync(button, onLine, buttons, stop).ConfigureAwait(false) is not Served.GoOn and var served)
                {
                    return served;
                }

                continue;
            }

            if (onLine is null || pressed is not InputEvent.Command { Line: var midi })
            {
                continue;
            }

            MidiTaken?.Invoke(midi);
            if (!await ServiceAsync(LinePhase(onLine, ChordLine(midi), []), stop, null).ConfigureAwait(false))
            {
                return Served.Ended;
            }
        }

        return Served.GoOn;
    }

    /// <summary>
    /// A button's action under a watch (2026-12-26). <c>esc</c> takes the Esc key's own order (the soft cancel, an open list on the live row, the
    /// cancel), and only where Esc cancels: under a connect's spinner it is nothing. <c>talk</c> and <c>send</c> are the accept key where there is
    /// one (a listen: done), and a held talk is nothing there, since the listen has its own way to end; once the recording is over both talks are the
    /// screen's (the last-10 review's #101: pressed under the transcription they did nothing, and said nothing). Else <c>send</c> is Enter on the live
    /// row's text, and the rest is the screen's (<see cref="OnButton"/>).
    /// </summary>
    private async Task<Served> ServeButtonAsync(InputEvent.ButtonPress button, Func<WatchedLine, Task<bool>>? onLine, WatchButtons buttons, CancellationToken stop)
    {
        switch (button.Action)
        {
            case ButtonAction.Esc:
                return !buttons.EscCancels || buttons.SoftCancel?.Invoke() == true || buttons.Editor?.TryCloseList() == true ? Served.GoOn : Served.Cancel;

            case ButtonAction.Talk or ButtonAction.TalkHold when buttons.Accept is not null && buttons.AcceptOver?.Invoke() == true:
                goto default;

            case ButtonAction.Talk or ButtonAction.Send when buttons.Accept is { } accept:
                accept();
                return Served.GoOn;

            case ButtonAction.TalkHold when buttons.Accept is not null:
                return Served.GoOn;

            case ButtonAction.Send:
                if (buttons.Editor is not { } editor || string.IsNullOrWhiteSpace(editor.Text))
                {
                    return Served.GoOn;
                }

                editor.TryCloseList();   // Enter would apply its row
                return await FeedAsync(editor, new InputEvent.Key(Keys.Enter), onLine, stop).ConfigureAwait(false) ? Served.GoOn : Served.Ended;

            default:
                if (OnButton is { } hook)
                {
                    RunHook(() => hook(button.Action, button.Released), "MIDI button");
                }

                return Served.GoOn;
        }
    }

    /// <summary>
    /// A MIDI button's scroll, talk or play/pause read by a watch (2026-12-26), with the token its release cancels; set once by the screen. On the
    /// reading task: it must not block. Null (the default, headless): nothing.
    /// </summary>
    public Action<ButtonAction, CancellationToken>? OnButton { get; set; }

    private Task CommandSignal()
    {
        lock (_requestGate)
        {
            return _commandSignal.Task;
        }
    }

    /// <summary>
    /// ESC pressed from another thread (2026-11-12, plan what-would-it-take-tingly-ullman: the Web UI's ⏭️ during a botchat). The running watch takes
    /// it within one poll and runs its cancel key's own path, <c>softCancel</c> then the turn's cancel, so it means what ESC means at that moment
    /// (the botchat's ladder: the voice, the bot, the chat). Never the live row's copy or list close, and never type-ahead. Refused with
    /// <see cref="CancelPress.NoWatch"/> when no watch runs or its cancel keys leave ESC out (a connect's spinner), and with
    /// <see cref="CancelPress.InPhase"/> while a phase holds the keys (a pane). The press is one-shot: cleared as a watch or a phase starts and
    /// ends, so it never lands on a later wait, behind a pane or on the idle line; presses made before the watch takes one are one press, so a
    /// double tap never skips two rungs. A press made as a pane opens may be dropped. Never blocks.
    ///
    /// <para><paramref name="stepAside"/> (2026-12-18): asked while a phase holds the keys, to have its pane step aside for the press (the user's own
    /// <c>/webui</c>, which comes back after it). False, or null, is <see cref="CancelPress.InPhase"/> as before. A second press while the first one's pane is
    /// still closing is that same press (2026-12-19): it took the first one back, and neither did anything.</para>
    /// </summary>
    public CancelPress PressCancel(Func<bool>? stepAside = null)
    {
        bool waiting;
        lock (_requestGate)
        {
            if (!_watching || !_watchEscCancels)
            {
                return CancelPress.NoWatch;
            }

            if (_phases > 0 && stepAside is null)
            {
                return CancelPress.InPhase;
            }

            waiting = _pressed && _pressKept;
            _pressed = true;
            _pressKept = _phases > 0;
            _pressSignal.TrySetResult();
            if (!_pressKept)
            {
                return CancelPress.Taken;
            }
        }

        // Outside the gate: the pane's read ends on this call.
        if (stepAside!() || waiting)
        {
            return CancelPress.Taken;
        }

        lock (_requestGate)
        {
            _pressed = _pressKept = false;
            return CancelPress.InPhase;
        }
    }

    /// <summary>The press, taken (cleared) by the watch; the signal re-armed for the next one.</summary>
    private bool TakePress()
    {
        lock (_requestGate)
        {
            if (_pressSignal.Task.IsCompleted)
            {
                _pressSignal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            bool pressed = _pressed;
            _pressed = _pressKept = false;
            return pressed;
        }
    }

    private Task PressSignal()
    {
        lock (_requestGate)
        {
            return _pressSignal.Task;
        }
    }

    /// <summary>A phase begins (<paramref name="delta"/> 1) or ends (-1): a press left now is dropped, never read behind or after the pane.</summary>
    private void PhaseStep(int delta)
    {
        lock (_requestGate)
        {
            _phases += delta;
            if (delta > 0 || !_pressKept)
            {
                _pressed = _pressKept = false;
            }
        }
    }

    /// <summary>The MIDI lines and actions queued and not yet taken (the tests wait on it).</summary>
    internal int PendingCommands => _commands.Count;

    /// <summary>
    /// The live row's text under a reply, null with none (2026-12-08, review #21: a test waits for an attach to land on it, never a fixed delay).
    /// Read off the row's thread, so a read that races an edit gives null rather than throw.
    /// </summary>
    internal string? LiveRowTextForTests
    {
        get
        {
            try
            {
                return Volatile.Read(ref _editor)?.Text;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IndexOutOfRangeException)
            {
                return null;
            }
        }
    }

    /// <summary>A MIDI line as a pane or the watcher takes it to run (the screen flashes it); the idle line's flashes from its <c>Shortcut</c>.</summary>
    public Action<string>? MidiTaken { get; set; }

    /// <summary>
    /// The next event when it is already waiting and <paramref name="match"/> takes it; else null, nothing taken, never waiting
    /// (2026-10-03, the user's ask: a held arrow queued presses faster than a long pane drew them, and the pane went on
    /// scrolling after the key was let go). A pane folds the queued run of its scroll keys into one move and draws once. An
    /// event that does not match stays the next one read, in order; the kill switch's and the learning cancel's keys are spent here as anywhere. Without
    /// a keyboard, null: the reader's own next read is what says so.
    /// </summary>
    public InputEvent? TakeQueued(Func<InputEvent, bool> match)
    {
        ArgumentNullException.ThrowIfNull(match);
        try
        {
            while (true)
            {
                bool buffered = _buffer.Count > 0;
                var e = buffered ? _buffer.Peek() : _events.IsAvailable ? ReadSource() : null;
                if (e is null)
                {
                    return null;
                }

                bool spent = SpentOnHook(e);
                if (!spent && !match(e))
                {
                    // Not wanted: left at the buffer's head, or put there when it came off the source (the buffer was empty),
                    // so it is still the next event read.
                    if (!buffered)
                    {
                        _buffer.Enqueue(e);
                    }

                    return null;
                }

                if (buffered)
                {
                    _buffer.Dequeue();
                }

                if (!spent)
                {
                    return e;
                }
            }
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// <see cref="ReadInputAsync"/> for a reader under an open pane (the menu, the info pane, the folder picker, a typed value
    /// under its menu): a command chord (<see cref="Keys.ShortcutLine"/>) goes to <paramref name="pane"/>'s
    /// <see cref="ScreenPane.Chord"/> — done in place or ignored, and the next event read; or the whole stack dismissed, and
    /// the ESC key returned, so the reader backs out by its own ESC path, hooks and all. With no overlay open every event
    /// passes as read. The one place the chords are read in a pane (2026-10-01, the review's finding: the block was copied
    /// into each reader, and a new one would have missed it).
    /// A MIDI button's <c>esc</c> (2026-12-26) is the ESC key there, but never over a question (<see cref="ScreenPane.PedalOff"/>), where its
    /// command is nothing either unless it acts with the pane open (<c>/loop kill</c> by its name, a window opened): a pedal never answers one (the
    /// last-10 review's #12). Its other actions are nothing over a pane.
    /// </summary>
    public async Task<InputEvent?> ReadPaneInputAsync(ScreenPane pane, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pane);
        while (true)
        {
            var input = await ReadInputAsync(cancellationToken).ConfigureAwait(false);
            if (input is InputEvent.ButtonPress button && pane.OverlayOpen)
            {
                if (button.Action == ButtonAction.Esc && !pane.PedalOff)
                {
                    return new InputEvent.Key(Keys.Escape);
                }

                continue;
            }

            if (input is InputEvent.Command { Midi: true } pressed && pane.OverlayOpen && pane.PedalOff)
            {
                if (pane.ChordHere(pressed.Line))
                {
                    MidiTaken?.Invoke(pressed.Line);
                }

                continue;
            }

            string? line = input switch
            {
                InputEvent.Key { Info: var key } => Keys.ShortcutLine(key),
                InputEvent.Command command => command.Line,   // a home bar click's line (2026-10-12): a chord's way
                _ => null,
            };
            if (line is null || !pane.OverlayOpen)
            {
                return input;
            }

            if (input is InputEvent.Command { Midi: true })
            {
                MidiTaken?.Invoke(line);
            }

            if (!pane.Chord(line))
            {
                return new InputEvent.Key(Keys.Escape);
            }
        }
    }

    /// <summary>
    /// The next key, clicks dropped: <see cref="ReadInputAsync"/> for whatever reads keys only (the
    /// Spectre prompts through <see cref="IAnsiConsoleInput"/>). Same contract: null on cancellation,
    /// <see cref="InvalidOperationException"/> without a keyboard.
    /// </summary>
    public async Task<ConsoleKeyInfo?> ReadKeyAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            var e = await ReadInputAsync(cancellationToken).ConfigureAwait(false);
            if (e is null)
            {
                return null;
            }

            if (e is InputEvent.Key key)
            {
                return key.Info;
            }
        }
    }

    /// <inheritdoc/>
    public bool IsKeyAvailable()
    {
        // A Spectre prompt reads keys: a typed-ahead paste means nothing to it.
        while (_buffer.Count > 0 && _buffer.Peek() is not InputEvent.Key)
        {
            _buffer.Dequeue();
        }

        if (_buffer.Count > 0)
        {
            return true;
        }

        DropMouse();
        return _events.IsAvailable;
    }

    /// <inheritdoc/>
    public ConsoleKeyInfo? ReadKey(bool intercept)
    {
        while (_buffer.Count > 0)
        {
            if (_buffer.Dequeue() is InputEvent.Key buffered && !SpentOnHook(buffered))
            {
                return buffered.Info;
            }
        }

        while (true)
        {
            DropMouse();
            var e = ReadSource();
            if (!SpentOnHook(e))
            {
                return e is InputEvent.Key key ? key.Info : null;
            }
        }
    }

    /// <summary>Mouse events (clicks, drags, wheel notches) at the head of the source are nobody's but the line's and the panes'; every other reader skips them.</summary>
    private void DropMouse()
    {
        while (_events.NextIsMouse)
        {
            _events.Read();
        }
    }

    /// <inheritdoc/>
    Task<ConsoleKeyInfo?> IAnsiConsoleInput.ReadKeyAsync(bool intercept, CancellationToken cancellationToken) => ReadKeyAsync(cancellationToken);

    /// <summary>
    /// Watches the keyboard while a turn runs. ESC or Ctrl+C (<see cref="IsTurnCancel"/>) cancels
    /// <paramref name="turnCts"/> and returns <see cref="Interrupt.Cancel"/>; any other key, and a
    /// paste, is buffered. Returns <see cref="Interrupt.None"/> once <paramref name="stop"/> is
    /// cancelled. Never throws.
    /// </summary>
    public Task<Interrupt> WatchAsync(CancellationTokenSource turnCts, CancellationToken stop) =>
        WatchAsync(turnCts, stop, null, null);

    /// <summary>The turn's cancel keys: ESC (<see cref="Keys.IsCancel"/>) and Ctrl+C (<see cref="Keys.IsInterrupt"/>, since 2026-09-17), one path.</summary>
    public static bool IsTurnCancel(ConsoleKeyInfo key) => Keys.IsCancel(key) || Keys.IsInterrupt(key);

    /// <summary>
    /// <see cref="WatchAsync(CancellationTokenSource, CancellationToken)"/> with an accept key:
    /// the first key <paramref name="accept"/> matches cancels <paramref name="acceptCts"/>
    /// (push-to-talk's "done") and the watcher keeps polling, so ESC can still discard during
    /// transcription; later accept keys are dropped rather than buffered. Returns
    /// <see cref="Interrupt.Accept"/> when stopped after an accept.
    ///
    /// <para><paramref name="onLine"/> is the mid-turn line hook: after every Enter it buffers, the
    /// line the Enter ended (a <see cref="WatchedLine"/>: the events since the previous Enter, and
    /// their <see cref="LineText"/> — null when one is a paste, since 2026-09-18; before that a
    /// pasted line was never offered) is offered to it on this task. It returns true to consume the
    /// line — its events are taken off the buffer's tail, everything before them stays type-ahead —
    /// or false to leave it. While it runs the poll pauses and the buffer is set aside, so a pane the hook opens reads
    /// the keys through <see cref="ReadInputAsync"/> without eating earlier type-ahead; the mirror is
    /// redrawn after. Should <paramref name="stop"/> fire meanwhile, the watcher returns at once and
    /// the hook runs on as <see cref="PendingLine"/>. Null (the default): every line is type-ahead.</para>
    ///
    /// <para><paramref name="softCancel"/> is asked before a cancel key cancels the turn, on this task: true
    /// means the key was spent on something else (the screen stops the reply's speech with it) and
    /// the watch goes on, so the next one is the cancel; false or null cancels
    /// <paramref name="turnCts"/> as before. It never touches the console and never throws; the watch itself draws only through
    /// <see cref="Mirror"/> (the live row and its ☺ and ✕, at its start and when it hands an outer watch's live row back).</para>
    ///
    /// <para><paramref name="cancel"/> names the cancel keys: null is <see cref="IsTurnCancel"/> (ESC
    /// or Ctrl+C, the turn's pair); a connect's spinner passes <see cref="Keys.IsInterrupt"/> alone,
    /// so an ESC typed under it stays type-ahead for the picker or the line after it, as it always has.</para>
    ///
    /// <para><paramref name="spend"/> is asked for every other key ahead of the buffer, and for a
    /// wheel notch ahead of the drop, on this task: true means the event was spent (the screen
    /// scrolls the transcript with PgUp/PgDn and the wheel) — it is never type-ahead, never part
    /// of a line, never mirrored. A pane repaint under the pane's lock, the class of the mirror's
    /// own; it never throws. A drag is nobody's whatever the hook.</para>
    ///
    /// <para><paramref name="onClick"/> is asked for every click ahead of the drop, on this task
    /// (2026-09-18): a line text it answers is offered to <paramref name="onLine"/> exactly as a
    /// typed line would be — the same phase, nothing to hand back — so the pane that hook opens
    /// runs here under the pane's lock (the screen answers <c>/queue</c> to a double-click on the
    /// lower rule's queued count, the hint row's until 2026-11-26, pairing the clicks itself on the pane's clock); null, or no
    /// <paramref name="onLine"/>, and the click is nobody's as before. The hook is asked with or
    /// without <paramref name="onLine"/> (later on 2026-09-18): a pair on the scroll's hint is
    /// spent inside it — the bottom again, a pane repaint on this task, <paramref name="spend"/>'s
    /// class — and answers nothing. It never throws.</para>
    ///
    /// <para><paramref name="editor"/> (2026-09-25) is the live row: set, the keys, pastes, drags and releases that are not a cancel,
    /// an accept or spent go to it instead of the buffer, a click to it first (the input rows' caret and selection, a
    /// right-click paste) and to <paramref name="onClick"/> when it declines; a line it hands back is offered to
    /// <paramref name="onLine"/> as a <see cref="WatchedLine"/> with its <see cref="SubmittedLine"/> — taken, the row empties;
    /// kept, the draft stays. A cancel key is spent first on the row where it means something there: Ctrl+C over a selection
    /// copies it, and ESC — after <paramref name="softCancel"/> — closes an open list; the draft itself is never cleared
    /// under a reply. A bare ESC the row declines (under a watch whose cancel key is Ctrl+C alone) is type-ahead as ever.</para>
    ///
    /// <para><paramref name="firstPane"/> (2026-12-18) is a pane of the user's own that stepped aside and comes back: run ahead of the first key read, so a
    /// key typed for it meanwhile (an ESC) reaches it and never the live row, where it would cancel the reply.</para>
    ///
    /// <para><paramref name="acceptOver"/> (2026-12-26) says there is nothing left to accept: a MIDI button's talk is the screen's then
    /// (<see cref="OnButton"/>). Null: never.</para>
    /// </summary>
    public async Task<Interrupt> WatchAsync(CancellationTokenSource turnCts, CancellationToken stop, Func<ConsoleKeyInfo, bool>? accept, CancellationTokenSource? acceptCts, Func<WatchedLine, Task<bool>>? onLine = null, Func<bool>? softCancel = null, Func<InputEvent, bool>? spend = null, Func<ConsoleKeyInfo, bool>? cancel = null, Func<InputEvent.Click, string?>? onClick = null, InputLine.Editor? editor = null,
        Func<Task>? firstPane = null, Func<bool>? acceptOver = null)
    {
        ArgumentNullException.ThrowIfNull(turnCts);
        OnWatch?.Invoke();
        cancel ??= IsTurnCancel;
        bool accepted = false;
        // An accept key, or a MIDI button's talk or send (2026-12-26): the first one counts, the watch goes on.
        void Accept()
        {
            if (!accepted && acceptCts is not null)
            {
                accepted = true;
                Cancel(acceptCts);
            }
        }

        var buttons = new WatchButtons(cancel(s_escape), softCancel, accept is null ? null : Accept, acceptOver, editor);
        // An outer watch this one runs inside (2026-12-08, review #10: the load's wait under a turn): its state comes back at the end, so a
        // request posted after the inner one ended still finds a watcher.
        bool outerWatching;
        bool outerEscCancels;
        lock (_requestGate)
        {
            outerWatching = _watching;
            outerEscCancels = _watchEscCancels;
            _watching = true;
            _watchEscCancels = cancel(s_escape);
            _pressed = _pressKept = false;
        }

        var previous = _editor;
        try
        {
            // Inside the try (2026-12-05, review #37): a throw from the refresh still puts the editor back and clears the watch.
            Volatile.Write(ref _editor, editor);
            editor?.BeginLive();
            Mirror?.RefreshInputButtons();   // the ☺ and the ✕ come with the live row (2026-12-05)
            if (firstPane is not null && !stop.IsCancellationRequested)
            {
                var first = new PaneRequest(firstPane, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously), OwnPane: true);
                if (!await ServiceAsync(RequestPhase(first), stop, first.Done).ConfigureAwait(false))
                {
                    return Interrupt.None;
                }
            }

            while (!stop.IsCancellationRequested)
            {
                // A pane request (a tool asking the user) is served ahead of the keys: the phase
                // runs here with them, exactly as a line's hook does.
                while (TryTakeRequest(out var request))
                {
                    if (!await ServiceAsync(RequestPhase(request), stop, request.Done).ConfigureAwait(false))
                    {
                        return accepted ? Interrupt.Accept : Interrupt.None;
                    }
                }

                switch (await ServeCommandsAsync(onLine, buttons, stop).ConfigureAwait(false))
                {
                    case Served.Ended:
                        return accepted ? Interrupt.Accept : Interrupt.None;
                    case Served.Cancel:
                        Cancel(turnCts);
                        return Interrupt.Cancel;
                }

                // Work for the live row (2026-12-07): a picture's attach or a ComfyUI input under the reply, onto the line being typed.
                if (editor is not null && TakeRowWork?.Invoke() is { } work && !await DoRowWorkAsync(editor, work, onLine, stop).ConfigureAwait(false))
                {
                    return accepted ? Interrupt.Accept : Interrupt.None;
                }

                // The Web UI's ⏭️ (2026-11-12, PressCancel): ESC's own cancel path.
                if (TakePress())
                {
                    if (softCancel is not null && softCancel())
                    {
                        continue;
                    }

                    Cancel(turnCts);
                    return Interrupt.Cancel;
                }

                bool available;
                try
                {
                    available = _events.IsAvailable;
                }
                catch (InvalidOperationException)
                {
                    // No keyboard. Nothing can interrupt this turn; wait for it to end — a pane
                    // request still runs its phase (its reads run dry at once, so the pane answers nothing).
                    while (!stop.IsCancellationRequested)
                    {
                        while (TryTakeRequest(out var request))
                        {
                            if (!await ServiceAsync(RequestPhase(request), stop, request.Done).ConfigureAwait(false))
                            {
                                return accepted ? Interrupt.Accept : Interrupt.None;
                            }
                        }

                        // A MIDI button's line reaches a turn with no keyboard too (2026-11-14, the review's #5): it wakes this wait.
                        switch (await ServeCommandsAsync(onLine, buttons, stop).ConfigureAwait(false))
                        {
                            case Served.Ended:
                                return accepted ? Interrupt.Accept : Interrupt.None;
                            case Served.Cancel:
                                Cancel(turnCts);
                                return Interrupt.Cancel;
                        }

                        // The Web UI's ⏭️ (2026-11-12) still reaches a turn with no keyboard: it wakes this wait.
                        if (TakePress())
                        {
                            if (softCancel is not null && softCancel())
                            {
                                continue;
                            }

                            Cancel(turnCts);
                            return Interrupt.Cancel;
                        }

                        await Task.WhenAny(WaitForStopAsync(stop), RequestSignal(), PressSignal(), CommandSignal()).ConfigureAwait(false);
                    }

                    return accepted ? Interrupt.Accept : Interrupt.None;
                }

                if (available)
                {
                    InputEvent? e;
                    try
                    {
                        e = ReadSource();
                    }
                    catch (InvalidOperationException)
                    {
                        e = null;
                    }

                    if (SpentOnHook(e))
                    {
                        // The kill switch (2026-10-01) and the learning's cancel (2026-10-04): spent here, under a reply or a spinner, ahead of every other key.
                        continue;
                    }

                    if (e is InputEvent.Click)
                    {
                        // The home bar (2026-10-12): a chip acts under a reply too; the line a click makes (a pane, a confirm)
                        // is a command chord's, handed to the line hook the same way.
                        var home = OnHomeBar(e, out bool homeSpent);
                        if (homeSpent)
                        {
                            continue;
                        }

                        if (home is InputEvent.Command command)
                        {
                            if (onLine is not null
                                && !await ServiceAsync(LinePhase(onLine, ChordLine(command.Line), []), stop, null).ConfigureAwait(false))
                            {
                                return accepted ? Interrupt.Accept : Interrupt.None;
                            }

                            continue;
                        }
                    }

                    if (e is InputEvent.Key { Info: var k })
                    {
                        if (Keys.ShortcutLine(k) is { } shortcut)
                        {
                            // A command chord (2026-09-30, the user's ask): /clear, /new, /splash or a pane's word offered to the
                            // line hook as a line sent from the row would be — with a SubmittedLine, so the screen can leave it for
                            // the idle line as it cancels the reply, or open its pane over it — the draft untouched. With no hook it is dropped, never type-ahead that would
                            // fire at the next idle line.
                            if (onLine is not null
                                && !await ServiceAsync(LinePhase(onLine, ChordLine(shortcut), []), stop, null).ConfigureAwait(false))
                            {
                                return accepted ? Interrupt.Accept : Interrupt.None;
                            }

                            continue;
                        }

                        if (cancel(k))
                        {
                            if (editor is not null && Keys.IsInterrupt(k) && editor.TryCopySelection())
                            {
                                // Ctrl+C over a selection on the live row (2026-09-25): the copy, as at the idle line.
                                continue;
                            }

                            if (softCancel is not null && softCancel())
                            {
                                // The key was spent (the speech stopped); the next one cancels.
                                continue;
                            }

                            if (editor is not null && Keys.IsCancel(k) && editor.TryCloseList())
                            {
                                // ESC over an open list on the live row (2026-09-25): the list goes, the reply runs on.
                                continue;
                            }

                            Cancel(turnCts);
                            return Interrupt.Cancel;
                        }

                        if (accept is not null && accept(k))
                        {
                            Accept();
                            continue;
                        }

                        if (spend is not null && spend(e))
                        {
                            // Spent on the screen (a page of the transcript): never type-ahead.
                            continue;
                        }
                    }

                    if (editor is not null && e is not (null or InputEvent.Click) && (e is not InputEvent.Wheel || editor.ListOpen))
                    {
                        // The live row (2026-09-25): a key, a paste, a drag or a release (2026-09-28) edits the draft as at the idle line; a
                        // wheel notch too while its completion list is open (2026-10-14: over the list it moves the highlight, off it the transcript scrolls).
                        if (!await FeedAsync(editor, e, onLine, stop).ConfigureAwait(false))
                        {
                            return accepted ? Interrupt.Accept : Interrupt.None;
                        }

                        continue;
                    }

                    if (e is InputEvent.Key)
                    {
                        // Type-ahead, below.
                    }
                    else if (e is InputEvent.Wheel)
                    {
                        // The wheel scrolls the transcript under a reply (the hook); with none it is nobody's.
                        _ = spend?.Invoke(e);
                        continue;
                    }
                    else if (e is InputEvent.Click click)
                    {
                        // The live row's own clicks first (2026-09-25): the caret, a selection's anchor, a right-click paste on the row,
                        // the ✕ and the ☺ (2026-12-05). Fed here, not through FeedAsync: a declined click goes on to onClick, never type-ahead.
                        if (editor is not null)
                        {
                            var outcome = await editor.FeedAsync(click, stop).ConfigureAwait(false);
                            if (outcome == EditOutcome.EmojiPick)
                            {
                                if (!await PickOnRowAsync(editor, stop).ConfigureAwait(false))
                                {
                                    return accepted ? Interrupt.Accept : Interrupt.None;
                                }

                                continue;
                            }

                            if (outcome != EditOutcome.Declined)
                            {
                                continue;
                            }
                        }

                        // A click during a reply is nobody's — the reply owns the screen — unless
                        // the hook makes a line of it (a double-click on the queued count): that
                        // line runs the line hook as a typed one would, nothing to hand back. The
                        // hook is asked with or without a line hook (it spends a pair on the scroll's
                        // hint itself); a line it answers with none to run it is dropped.
                        if (onClick?.Invoke(click) is { } clicked && onLine is not null
                            && !await ServiceAsync(LinePhase(onLine, new WatchedLine(clicked, []), [], editor), stop, null).ConfigureAwait(false))
                        {
                            return accepted ? Interrupt.Accept : Interrupt.None;
                        }

                        continue;
                    }
                    else if (e is not InputEvent.Paste)
                    {
                        // A drag is nobody's.
                        continue;
                    }

                    _buffer.Enqueue(e);
                    Preview();
                    if (onLine is not null && e is InputEvent.Key { Info: var sent } && Keys.IsSend(sent))
                    {
                        var line = TakeLastLine();
                        if (!await ServiceAsync(LinePhase(onLine, new WatchedLine(LineText(line), line), line), stop, null).ConfigureAwait(false))
                        {
                            // The turn ended under a pane the hook opened: the hook keeps the keys until it closes.
                            return accepted ? Interrupt.Accept : Interrupt.None;
                        }
                    }

                    continue;
                }

                try
                {
                    await Task.Delay(_poll, stop).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }

            return accepted ? Interrupt.Accept : Interrupt.None;
        }
        finally
        {
            // First (2026-12-08, review fix #34, reopening review #37): a throw from the row's calls below must never leave the watch standing,
            // or an ask_user request posted after it would wait for a watcher that is gone.
            lock (_requestGate)
            {
                // A request the watcher never reached is cancelled, never left for the next turn; so is a press (2026-11-12). Under an outer
                // watch (review #10) both stay for it, and its state comes back.
                _watching = outerWatching;
                _watchEscCancels = outerEscCancels;
                _pressed = _pressKept = false;
                while (!outerWatching && _requests.TryDequeue(out var request))
                {
                    request.Done.TrySetCanceled();
                }
            }

            try
            {
                // The list does not outlive the watch; the draft does (the idle read draws it again).
                editor?.CloseList();
            }
            finally
            {
                // The buttons are left to the spinner's end (EndBusy lays the row out again): a turn's watch ends just before its spinner, and
                // a refresh here would take the ☺ off only for that end to bring it back, a blink. A click on them meanwhile waits for the idle read.
                Volatile.Write(ref _editor, previous);
                if (previous is not null && !ReferenceEquals(previous, editor))
                {
                    // An outer watch's live row handed back (2026-12-05, review #4: the load's wait under a turn, no editor of its own, hid the
                    // buttons at its start and left them hidden): they come back with it.
                    Mirror?.RefreshInputButtons();
                }
            }
        }
    }

    // ── The pane request ────────────────────────────────────────────────────

    /// <summary>
    /// A pane phase for the running watcher (the <c>ask_user</c> tool: it runs on the turn task and
    /// must not read keys itself). The watcher runs <paramref name="phase"/> on its own task at its
    /// next poll with the keys — the buffer set aside, <see cref="PendingLine"/> published first,
    /// the poll paused — exactly as a mid-turn line's hook is run, so the phase reads through
    /// <see cref="ReadInputAsync"/>. The task completes once the phase has ended and the buffer
    /// is restored; a phase that throws is swallowed like a hook that does. It is <em>cancelled</em>
    /// when no watcher is running or the watcher ends before reaching it: the phase never ran.
    /// A request posted while a line's hook holds the keys (a pane the user opened) runs after it.
    /// <paramref name="ownPane"/> (2026-12-18): the phase is a pane of the user's own coming back, not a question: the command chords work in it, and
    /// neither <see cref="PaneAsked"/> nor <see cref="PaneAskWaits"/> tells of it.
    /// </summary>
    public Task RequestPaneAsync(Func<Task> phase, bool ownPane = false)
    {
        ArgumentNullException.ThrowIfNull(phase);
        var request = new PaneRequest(phase, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously), ownPane);
        lock (_requestGate)
        {
            if (!_watching)
            {
                request.Done.TrySetCanceled();
                return request.Done.Task;
            }

            _requests.Enqueue(request);
            _requestSignal.TrySetResult();
        }

        if (!ownPane)
        {
            PaneAsked?.Invoke();
        }

        return request.Done.Task;
    }

    /// <summary>A question was queued for the watcher (2026-12-18): an open pane that can step aside lets it run. On the asking task; never throws.</summary>
    public Action? PaneAsked { get; set; }

    /// <summary>Whether a question waits for the keys now: one queued before the pane that could step aside was listening.</summary>
    public bool PaneAskWaits
    {
        get
        {
            lock (_requestGate)
            {
                return _requests.Any(r => !r.OwnPane);
            }
        }
    }

    private sealed record PaneRequest(Func<Task> Phase, TaskCompletionSource Done, bool OwnPane = false);

    /// <summary>
    /// <paramref name="work"/> on the live row (2026-12-07): events fed through the watch's own per-event path (<see cref="FeedAsync"/>, a declined
    /// key type-ahead as if typed) as one undo step; a phase run as a pane request. False when <paramref name="stop"/> fired under it: a phase
    /// then runs on as <see cref="PendingLine"/>, which the idle line awaits, so its pick still lands once.
    /// </summary>
    private async Task<bool> DoRowWorkAsync(InputLine.Editor editor, RowWork work, Func<WatchedLine, Task<bool>>? onLine, CancellationToken stop)
    {
        if (work is RowWork.Phase phase)
        {
            var request = new PaneRequest(phase.Run, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
            return await ServiceAsync(RequestPhase(request), stop, request.Done).ConfigureAwait(false);
        }

        var replay = ((RowWork.Events)work).Replay;
        editor.BeginQuietReplay();
        try
        {
            foreach (var e in replay)
            {
                if (!await FeedAsync(editor, e, onLine, stop).ConfigureAwait(false))
                {
                    return false;
                }
            }
        }
        finally
        {
            editor.EndQuietReplay();
        }

        return true;
    }

    /// <summary>The next request, if any; with none the signal is re-armed so the no-keyboard wait sees the next one.</summary>
    private bool TryTakeRequest(out PaneRequest request)
    {
        lock (_requestGate)
        {
            if (_pressed && _requests.TryPeek(out var next) && next.OwnPane)
            {
                // The press the pane stepped aside for goes first (2026-12-18); the pane's return is served on the next pass.
                request = null!;
                return false;
            }

            if (_requests.TryDequeue(out request!))
            {
                return true;
            }

            if (_requestSignal.Task.IsCompleted)
            {
                _requestSignal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            return false;
        }
    }

    private Task RequestSignal()
    {
        lock (_requestGate)
        {
            return _requestSignal.Task;
        }
    }

    /// <summary>A request's phase for <see cref="ServiceAsync"/>: nothing goes back on the buffer, a throw is swallowed.</summary>
    private Func<Task<IReadOnlyList<InputEvent>>> RequestPhase(PaneRequest request) => async () =>
    {
        // A tool's question ignores the command chords while it is open (2026-10-01, the user's call): a chord must never
        // answer it — deny a command, skip a question — by accident (ScreenPane.SuppressChords).
        // Not a pane of the user's own that came back (2026-12-18): its chords work as they did before it stepped aside.
        using var chords = request.OwnPane ? null : Mirror?.SuppressChords();
        try
        {
            await request.Phase().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The phase's own business (a pane that failed): the keys come back either way.
        }

        return [];
    };

    /// <summary>
    /// A line's hook for <see cref="ServiceAsync"/>: <paramref name="line"/> (the events the Enter
    /// ended, taken off the buffer's tail) goes back on it when the hook declined the line or
    /// failed — a hook that fails leaves the line as type-ahead.
    /// </summary>
    private static Func<Task<IReadOnlyList<InputEvent>>> LinePhase(Func<WatchedLine, Task<bool>> onLine, WatchedLine offered, IReadOnlyList<InputEvent> line, InputLine.Editor? editor = null) => async () =>
    {
        bool consumed;
        try
        {
            consumed = await onLine(offered).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            consumed = false;
        }

        editor?.TakeLater();   // a clicked path's 🌳 mention (2026-12-05): no line on the row to wait for
        return consumed ? [] : line;
    };

    /// <summary>
    /// Runs <paramref name="phase"/> on this task with the keys: <see cref="PendingLine"/> is
    /// published BEFORE the phase starts (it runs synchronously into its first wait — a pane's key
    /// read — and whoever that wait tells must already see it pending), the buffer is set aside
    /// while it runs and restored after — what was held, then what the phase hands back, then
    /// what its reader left, in the order typed — and the mirror redrawn; <paramref name="done"/>
    /// (a request's) completes with the restore. True when the phase ended; false when
    /// <paramref name="stop"/> fired first — the phase runs on as <see cref="PendingLine"/>.
    /// </summary>
    private async Task<bool> ServiceAsync(Func<Task<IReadOnlyList<InputEvent>>> phase, CancellationToken stop, TaskCompletionSource? done)
    {
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingLine = pending.Task;
        var aside = RunAsideAsync(phase);
        _ = aside.ContinueWith(static (_, state) =>
        {
            var (pending, done) = ((TaskCompletionSource, TaskCompletionSource?))state!;
            pending.TrySetResult();
            done?.TrySetResult();
        }, (pending, done), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        var ended = await Task.WhenAny(aside, WaitForStopAsync(stop)).ConfigureAwait(false);
        if (ended != aside)
        {
            return false;
        }

        _pendingLine = Task.CompletedTask;
        await aside.ConfigureAwait(false);
        return true;
    }

    private async Task RunAsideAsync(Func<Task<IReadOnlyList<InputEvent>>> phase)
    {
        var held = _buffer.ToArray();
        _buffer.Clear();
        // A live row's list closes while a pane reads the keys (2026-09-25); the row is drawn again after.
        var editor = _editor;
        editor?.Suspend();
        s_inPhase.Value = true;
        IReadOnlyList<InputEvent> back;
        PhaseStep(1);
        try
        {
            back = await phase().ConfigureAwait(false);
        }
        finally
        {
            // Lowered by the phase's own end (2026-11-12), so a phase that outlives its watch keeps PressCancel refused while its pane is up.
            PhaseStep(-1);
        }

        // What the phase's reader left (nothing, normally: a pane reads until ESC) comes after
        // what was set aside, in the order it was typed.
        var after = _buffer.ToArray();
        _buffer.Clear();
        foreach (var e in held)
        {
            _buffer.Enqueue(e);
        }

        foreach (var e in back)
        {
            _buffer.Enqueue(e);
        }

        foreach (var e in after)
        {
            _buffer.Enqueue(e);
        }

        if (editor is not null)
        {
            // A 🌳 mention left by any phase (2026-12-06, review #5: a MIDI, home-bar, chord or click phase left it waiting for an unrelated later
            // line), put in before the row is drawn again; FeedAsync's and LinePhase's own takes stay, and it lands once.
            editor.TakeLater();

            // The pane's own slot emptied the row; the watch may have ended meanwhile, and the draft is still the session's.
            editor.Redraw();
        }
        else
        {
            Preview();
        }
    }

    /// <summary>The editor the running watch feeds (2026-09-25); null with none, or no watch.</summary>
    private InputLine.Editor? _editor;

    /// <summary>
    /// One event on the live row (2026-09-25): the editor's, and a line it hands back (Enter) is offered to
    /// <paramref name="onLine"/> as a <see cref="WatchedLine"/> — taken, the editor empties the row and remembers it
    /// (<see cref="InputLine.Editor.Accept"/>); kept, the draft stays (the hook may have put another there). With no hook
    /// the Enter is nothing: the draft waits for the idle line. A key the editor declines (a bare ESC under a watch whose
    /// cancel key is Ctrl+C alone) is type-ahead as ever. False when <paramref name="stop"/> fired under the hook's pane.
    /// </summary>
    private async Task<bool> FeedAsync(InputLine.Editor editor, InputEvent e, Func<WatchedLine, Task<bool>>? onLine, CancellationToken stop)
    {
        var outcome = await editor.FeedAsync(e, stop).ConfigureAwait(false);
        if (outcome == EditOutcome.Declined)
        {
            if (e is InputEvent.Key)
            {
                _buffer.Enqueue(e);
            }

            return true;
        }

        if (outcome == EditOutcome.EmojiPick)
        {
            return await PickOnRowAsync(editor, stop).ConfigureAwait(false);   // Ctrl+J on the live row (2026-12-05)
        }

        if (outcome is not EditOutcome.Submit { Line: var line } || onLine is null)
        {
            return true;
        }

        async Task<IReadOnlyList<InputEvent>> Phase()
        {
            bool taken;
            try
            {
                taken = await onLine(new WatchedLine(line.CommandText, [], line)).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // A hook that fails keeps the line on the row.
                taken = false;
            }

            if (taken)
            {
                editor.Accept(line);
            }

            editor.TakeLater();   // a mention the line's pane left (2026-12-05), after the line has gone
            return [];
        }

        return await ServiceAsync(Phase, stop, null).ConfigureAwait(false);
    }

    /// <summary>
    /// The live row's emoji pick (2026-12-05, <see cref="EditOutcome.EmojiPick"/>): <see cref="EmojiPick"/> in a phase, as a mid-turn pane runs, the
    /// pick put at <paramref name="editor"/>'s cursor (the phase's end draws the row again). With no hook, nothing. False when
    /// <paramref name="stop"/> fired under the picker: it runs on as <see cref="PendingLine"/>, so the idle line gets the pick.
    /// </summary>
    private async Task<bool> PickOnRowAsync(InputLine.Editor editor, CancellationToken stop)
    {
        if (EmojiPick is not { } pick)
        {
            return true;
        }

        async Task<IReadOnlyList<InputEvent>> Phase()
        {
            string? emoji;
            try
            {
                emoji = await pick().ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                emoji = null;   // the picker closed under it (the turn's panes closing): no pick
            }

            if (emoji is not null)
            {
                editor.InsertAtCursor(emoji);
            }

            return [];
        }

        return await ServiceAsync(Phase, stop, null).ConfigureAwait(false);
    }

    /// <summary>The buffer's last line — the events after the last Enter before the tail's Enter, that Enter included — taken off the tail.</summary>
    private List<InputEvent> TakeLastLine()
    {
        var all = _buffer.ToArray();
        int start = all.Length - 1;
        while (start > 0 && !(all[start - 1] is InputEvent.Key { Info: var ended } && Keys.IsSend(ended)))
        {
            start--;
        }

        var line = new List<InputEvent>(all.Length - start);
        for (int i = start; i < all.Length; i++)
        {
            line.Add(all[i]);
        }

        _buffer.Clear();
        for (int i = 0; i < start; i++)
        {
            _buffer.Enqueue(all[i]);
        }

        return line;
    }

    private void Preview()
    {
        string preview = PreviewText(_buffer, out var labels);
        Mirror?.PreviewInput(preview, labels);
    }

    private static void Cancel(CancellationTokenSource turnCts)
    {
        try
        {
            turnCts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The turn finished as we asked it to stop.
        }
    }

    private static async Task WaitForStopAsync(CancellationToken stop)
    {
        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, stop).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Stopped.
        }
    }
}

/// <summary>What <see cref="KeySource.PressCancel"/> came to (2026-11-12).</summary>
public enum CancelPress
{
    /// <summary>The running watch takes it as ESC.</summary>
    Taken,

    /// <summary>No watch runs, or its cancel keys leave ESC out: nothing was pressed.</summary>
    NoWatch,

    /// <summary>A phase holds the keys (a pane): nothing was pressed.</summary>
    InPhase,
}

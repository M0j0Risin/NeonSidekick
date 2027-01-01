using NeonSidekick.UI;

using NeonSidekick.Diagnostics;

namespace NeonSidekick.App;

/// <summary>
/// One message waiting in the <see cref="MessageQueue"/> (2026-09-18): the line the live row handed back
/// (<see cref="SubmittedLine"/> — its token form, its expansion and pictures) and the label a pane row shows
/// (a paste as <c>[📋 #1 +N lines]</c>). Until 2026-09-25 it held the watcher's buffered key events and was
/// replayed through the input line; the row has been the idle line's editor under a reply since, so the line is
/// whole when it is queued and <see cref="InputLine.Send"/> commits it when its turn comes.
/// </summary>
public sealed record QueuedMessage(string Label, SubmittedLine Line)
{
    /// <summary>
    /// The queue's own number for it (2026-12-26, the last-10 review's #89), stamped by <see cref="MessageQueue.Enqueue"/>, rising and never reused:
    /// what a removal names. Until then a row was named by its place and label, and photos without a word all read alike, so a ✕ on an older view
    /// took another one out.
    /// </summary>
    public long Id { get; init; }
}

/// <summary>What <see cref="MessageQueue.TryTake"/>'s caller says of one entry (2027-01-01): left and the next one asked about, taken, or the look ended with nothing taken.</summary>
public enum QueueTake
{
    Skip,
    Take,
    Stop,
}

/// <summary>
/// The messages sent while a reply runs, waiting to be sent one by one (2026-09-18, behind
/// <c>Queue mode</c>, the switch <c>Queue messages</c> until 2026-10-09; under <c>manual</c> every typed message, each sent by the
/// <c>/queue</c> pane's send). One leaf lock: <see cref="Enqueue"/> runs on the watcher task (the line
/// hook), <see cref="TryDequeue"/> and <see cref="Held"/> on the idle loop, <see cref="Remove"/>
/// on whichever task shows the <c>/queue</c> pane, <see cref="Count"/> on the pane's tick thread
/// under its own gate. No sentences here: <see cref="ChatScreen"/> and <see cref="QueueMenu"/>
/// own the wording.
/// </summary>
public sealed class MessageQueue
{
    private readonly object _gate = new();
    private readonly List<QueuedMessage> _entries = [];
    private bool _held;

    /// <summary>How many messages wait.</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _entries.Count;
            }
        }
    }

    /// <summary>
    /// A cancelled reply under <c>Queue cancel mode</c> <c>hold</c> sets this: nothing is sent by
    /// itself until the next reply ends normally, which clears it. Inert with nothing queued;
    /// <see cref="Clear"/> resets it too, unless told to keep it.
    /// </summary>
    public bool Held
    {
        get
        {
            lock (_gate)
            {
                return _held;
            }
        }

        set
        {
            lock (_gate)
            {
                _version += _held != value ? 1 : 0;
                _held = value;
            }
        }
    }

    /// <summary>
    /// Told each message that left unsent (<see cref="Remove"/>, <see cref="Clear"/>; 2026-12-26, the user's report: <c>Queue mode</c> manual holds the
    /// Web UI's messages here too), so the screen hands a page's back to its draft; false: its attachments are let go (a profile switch).
    /// Called outside the lock, on the remover's thread, the newest first (the last-10 review's #7): a page puts each text above the last.
    /// </summary>
    public Action<SubmittedLine, bool>? GivenUp { get; set; }

    private long _added;

    /// <summary>
    /// How many messages were ever added (2026-10-20, a review: the Ralph loop paused on lines queued before it began, and never on one typed under
    /// <c>Queue mode</c> manual): a reader compares it with what it read before.
    /// </summary>
    public long Added
    {
        get
        {
            lock (_gate)
            {
                return _added;
            }
        }
    }

    private long _version;

    /// <summary>
    /// Bumped by every change to the entries or the hold (2026-11-16, #42): the Web UI's state carries it in its queue tag, so the
    /// Queue panel (⏳ in the draft's bar since 2026-12-27; a sheet's tab until then) re-reads only when something moved.
    /// </summary>
    public long Version
    {
        get
        {
            lock (_gate)
            {
                return _version;
            }
        }
    }

    /// <summary>Adds <paramref name="message"/> at the back.</summary>
    public void Enqueue(QueuedMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        int count;
        lock (_gate)
        {
            _entries.Add(message with { Id = ++_added });
            _version++;
            count = _entries.Count;
        }

        DiagnosticLog.Debug(Category, QueuedLogLine(count, message.Label));
    }

    /// <summary>The log category of the queue's lines.</summary>
    public const string Category = "App";

    /// <summary><c>Queued message 2: "…"</c> — its place in the queue and its label (the text, or a paste token). Pinned.</summary>
    public static string QueuedLogLine(int position, string label) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Queued message {position}: {LogText.Quoted(label)}");

    /// <summary><c>Dequeued message: "…" (1 waiting)</c>. Pinned.</summary>
    public static string DequeuedLogLine(string label, int waiting) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Dequeued message: {LogText.Quoted(label)} ({waiting} waiting)");

    /// <summary><c>Removed queued message: "…"</c> — the pane's Enter. Pinned.</summary>
    public static string RemovedLogLine(string label) => "Removed queued message: " + LogText.Quoted(label);

    /// <summary><c>Edited queued message: "…"</c> — the new label (2027-01-01). Pinned.</summary>
    public static string EditedLogLine(string label) => "Edited queued message: " + LogText.Quoted(label);

    /// <summary><c>Moved queued message to 2: "…"</c> — its new place (2027-01-01). Pinned.</summary>
    public static string MovedLogLine(int position, string label) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Moved queued message to {position}: {LogText.Quoted(label)}");

    /// <summary><c>Queue dropped (2 messages)</c> — nothing logged for an empty one. Pinned.</summary>
    public static string DroppedLogLine(int dropped) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Queue dropped ({dropped} message{(dropped == 1 ? "" : "s")})");

    /// <summary><c>Queue dropped 1 sent message waiting for the reply's end</c> (2026-12-14) — a queue send's line a clear caught. Pinned.</summary>
    public static string DroppedSentLogLine(int dropped) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Queue dropped {dropped} sent message{(dropped == 1 ? "" : "s")} waiting for the reply's end");

    /// <summary>Takes the front entry; false with nothing queued.</summary>
    public bool TryDequeue([System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out QueuedMessage message)
    {
        int waiting;
        lock (_gate)
        {
            if (_entries.Count == 0)
            {
                message = null;
                return false;
            }

            message = _entries[0];
            _entries.RemoveAt(0);
            _version++;
            waiting = _entries.Count;
        }

        DiagnosticLog.Debug(Category, DequeuedLogLine(message.Label, waiting));
        return true;
    }

    /// <summary>
    /// Takes the first entry <paramref name="judge"/> says to take, asked front to back; the ones it skips stay, and a stop takes nothing (2026-12-26,
    /// the last-10 review's #2 and #20: a bot chat under <c>Queue mode</c> manual takes only what was typed since it began). By place, never by
    /// <see cref="QueuedMessage.Id"/> alone since 2027-01-01: a message moved in the <c>/queue</c> pane (<see cref="Move"/>) leaves the numbers out of order.
    /// </summary>
    public bool TryTake(Func<QueuedMessage, QueueTake> judge, [System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out QueuedMessage message)
    {
        ArgumentNullException.ThrowIfNull(judge);
        message = null;
        int waiting;
        lock (_gate)
        {
            for (int at = 0; at < _entries.Count && message is null; at++)
            {
                var verdict = judge(_entries[at]);
                if (verdict == QueueTake.Stop)
                {
                    return false;
                }

                if (verdict == QueueTake.Take)
                {
                    message = _entries[at];
                    _entries.RemoveAt(at);
                    _version++;
                }
            }

            if (message is null)
            {
                return false;
            }

            waiting = _entries.Count;
        }

        DiagnosticLog.Debug(Category, DequeuedLogLine(message.Label, waiting));
        return true;
    }

    /// <summary>
    /// Puts <paramref name="message"/> in the place of the entry of <paramref name="id"/>, which keeps its number (2027-01-01, the user's ask: a queued
    /// message edited before it is sent); false when it is gone, sent meanwhile. Nothing is handed back (<see cref="GivenUp"/>): it still waits.
    /// </summary>
    public bool Replace(long id, QueuedMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        lock (_gate)
        {
            int at = _entries.FindIndex(m => m.Id == id);
            if (at < 0)
            {
                return false;
            }

            _entries[at] = message with { Id = id };
            _version++;
        }

        DiagnosticLog.Debug(Category, EditedLogLine(message.Label));
        return true;
    }

    /// <summary>
    /// Moves the entry of <paramref name="id"/> by <paramref name="delta"/> places (2027-01-01, the user's ask), <see cref="int.MinValue"/> to the front
    /// and <see cref="int.MaxValue"/> to the back, held at the ends (<see cref="YouTube.YouTubeLibrary.MovedTo"/>); false when it is gone.
    /// </summary>
    public bool Move(long id, int delta)
    {
        QueuedMessage moved;
        int to;
        lock (_gate)
        {
            int at = _entries.FindIndex(m => m.Id == id);
            if (at < 0)
            {
                return false;
            }

            to = YouTube.YouTubeLibrary.MovedTo(at, delta, _entries.Count);
            if (to == at)
            {
                return true;
            }

            moved = _entries[at];
            _entries.RemoveAt(at);
            _entries.Insert(to, moved);
            _version++;
        }

        DiagnosticLog.Debug(Category, MovedLogLine(to + 1, moved.Label));
        return true;
    }

    /// <summary>
    /// Removes the entry of <paramref name="id"/> (<see cref="QueuedMessage.Id"/>) — the pane's rows are a snapshot, and the loop may have sent it
    /// since: false then.
    /// </summary>
    public bool Remove(long id, [System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out QueuedMessage removed)
    {
        lock (_gate)
        {
            int at = _entries.FindIndex(m => m.Id == id);
            if (at < 0)
            {
                removed = null;
                return false;
            }

            removed = _entries[at];
            _entries.RemoveAt(at);
            _version++;
        }

        DiagnosticLog.Debug(Category, RemovedLogLine(removed.Label));
        GivenUp?.Invoke(removed.Line, true);
        return true;
    }

    /// <summary>The entries in order, a copy.</summary>
    public IReadOnlyList<QueuedMessage> Snapshot()
    {
        lock (_gate)
        {
            return _entries.ToArray();
        }
    }

    /// <summary>
    /// Drops every entry and, unless <paramref name="keepHold"/>, the hold; returns how many were dropped. <c>/queue clear</c> and its
    /// pane's button keep it (2026-10-19, the code review): the Web UI's lines held after a cancel are not theirs to drop, and lifting
    /// the hold sent them at the next idle read. Inert with nothing queued, so keeping it costs the PC nothing.
    /// <paramref name="giveBack"/> goes to <see cref="GivenUp"/>; null: nothing is handed back at all (a private conversation's end).
    /// </summary>
    public int Clear(bool keepHold = false, bool? giveBack = true)
    {
        int dropped;
        QueuedMessage[] gone;
        lock (_gate)
        {
            gone = [.. _entries];
            dropped = gone.Length;
            _version += dropped > 0 || (_held && !keepHold) ? 1 : 0;
            _entries.Clear();
            _held &= keepHold;
        }

        if (dropped > 0)
        {
            DiagnosticLog.Debug(Category, DroppedLogLine(dropped));
        }

        if (giveBack is { } attachments)
        {
            foreach (var message in gone.Reverse())
            {
                GivenUp?.Invoke(message.Line, attachments);
            }
        }

        return dropped;
    }
}

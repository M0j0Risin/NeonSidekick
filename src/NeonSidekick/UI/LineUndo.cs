namespace NeonSidekick.UI;

/// <summary>
/// The input line's undo and redo (2026-11-29, the user's picks: Ctrl+Z undoes and Ctrl+Y redoes on every input line, idle or under a
/// reply, and in a pane's typed value). Two stacks of the draft as it was, each capped at <see cref="MaxSteps"/>, the oldest step dropped
/// first. A typed word is one step, not one per letter: a <see cref="StepKind.Typing"/> or deleting step joins the one before when it is
/// the same kind, starts where that one left the cursor, and crosses no word boundary (a blank after a non-blank starts a new step).
/// Steps depend on the text alone, never on how fast it was typed, so no clock is needed. A letter typed over a selection always starts
/// a run of its own, so one undo brings the selected word back. Pure: no console, so it is pinned on its own (<c>LineUndoTests</c>).
///
/// <para>Memory stays small: long pastes and pictures are one token character in the draft. Besides the step cap, the snapshots of
/// both stacks together keep within <see cref="MaxChars"/> characters (about 2 MB), the oldest steps dropped first: a long saved prompt
/// or <c>/rewind</c> message edited for a while is the only draft that reaches it. Each stack is a fixed ring, so dropping the oldest
/// step costs nothing, and <see cref="Detach"/> / <see cref="Attach"/> move references.</para>
/// </summary>
internal sealed class LineUndo
{
    /// <summary>The steps each way (2026-11-29, the user's pick: word steps use up about 100 in a 300-word draft).</summary>
    public const int MaxSteps = 500;

    /// <summary>The characters both stacks' snapshots may hold together before the oldest steps go.</summary>
    public const int MaxChars = 1_000_000;

    private Ring _undo = new();
    private Ring _redo = new();
    // The undo top may not take the next step into it: set by an undo, a redo and an attach, cleared by the next record.
    private bool _sealed;
    // The last character the top step typed or deleted, for the word boundary.
    private char _lastChar;

    /// <summary>What an edit was, which decides whether it joins the step before.</summary>
    public enum StepKind
    {
        /// <summary>Anything else: a step of its own (a cut, a word delete, a completion, Esc's clear…).</summary>
        Other,

        /// <summary>Typed characters (a short paste burst too).</summary>
        Typing,

        /// <summary>A plain Backspace of one element, no selection: the cursor moves left.</summary>
        DeletingBack,

        /// <summary>A plain Delete of one element, no selection: the cursor stays.</summary>
        DeletingForward,

        /// <summary>A paste: one of its own, joined only by the chunks of the same paste (<c>InputEvent.Paste.Continues</c>).</summary>
        Paste,
    }

    /// <summary>The draft at one moment: its text, cursor and the selection's other end (−1 when nothing was selected).</summary>
    public readonly record struct Snapshot(string Text, int Cursor, int Anchor);

    /// <summary>
    /// One step: the draft it restores, and <paramref name="Remembered"/>, a draft the step put in the history in memory alone (Esc's
    /// clear, a saved prompt over a draft), which an undo takes back and a redo remembers again.
    /// </summary>
    public readonly record struct Step(Snapshot State, StepKind Kind, int CursorAfter, string? Remembered);

    /// <summary>The stacks set aside by <see cref="Detach"/>, for <see cref="Attach"/>.</summary>
    public sealed class Stacks
    {
        internal Stacks(Ring undo, Ring redo)
        {
            Undo = undo;
            Redo = redo;
        }

        internal Ring Undo { get; }

        internal Ring Redo { get; }
    }

    /// <summary>Whether there is a step to undo.</summary>
    public bool CanUndo => _undo.Count > 0;

    /// <summary>Whether there is a step to redo.</summary>
    public bool CanRedo => _redo.Count > 0;

    /// <summary>The steps on the undo stack.</summary>
    public int UndoCount => _undo.Count;

    /// <summary>The steps on the redo stack.</summary>
    public int RedoCount => _redo.Count;

    /// <summary>The characters both stacks hold.</summary>
    public long Chars => _undo.Chars + _redo.Chars;

    /// <summary>
    /// An edit that changed the draft from <paramref name="before"/>, the cursor at <paramref name="cursorAfter"/> after it. Redo is
    /// cleared. A typing or deleting step joins the last one when it is the same kind, <paramref name="before"/>'s cursor is where that
    /// one left it, <paramref name="startsRun"/> is false (a letter typed over a selection) and no boundary is crossed: a blank
    /// <paramref name="first"/> after a non-blank last character. <paramref name="last"/> is the step's own last character (a burst's).
    /// A <see cref="StepKind.Paste"/> joins only when <paramref name="continues"/> (the next chunk of one paste) and it starts where the
    /// paste before it ended.
    /// </summary>
    public void Record(Snapshot before, StepKind kind, int cursorAfter, char first = '\0', char last = '\0', bool startsRun = false, bool continues = false, string? remembered = null)
    {
        ArgumentNullException.ThrowIfNull(before.Text);
        _redo.Clear();
        bool joins = !_sealed && remembered is null && !startsRun && _undo.Count > 0 && _undo.Peek().CursorAfter == before.Cursor
            && (_undo.Peek().Kind, kind) switch
            {
                (StepKind.Paste, StepKind.Typing) => continues,   // a paste's short tail (review #27)
                var (top, now) when top != now => false,
                (_, StepKind.Typing or StepKind.DeletingBack or StepKind.DeletingForward) => !(char.IsWhiteSpace(first) && !char.IsWhiteSpace(_lastChar) && _lastChar != '\0'),
                (_, StepKind.Paste) => continues,
                _ => false,
            };
        _sealed = false;
        _lastChar = last != '\0' ? last : first;
        if (joins)
        {
            var top = _undo.Pop();
            _undo.Push(top with { CursorAfter = cursorAfter });
            return;
        }

        _undo.Push(new Step(before, kind, cursorAfter, remembered));
        Trim();
    }

    /// <summary>The last step undone: <paramref name="step"/> holds the draft to restore; <paramref name="current"/> goes onto redo.</summary>
    public bool TryUndo(Snapshot current, out Step step)
    {
        if (_undo.Count == 0)
        {
            step = default;
            return false;
        }

        step = _undo.Pop();
        _redo.Push(step with { State = current });
        _sealed = true;
        Trim();
        return true;
    }

    /// <summary>The last undo redone: <paramref name="step"/> holds the draft to restore; <paramref name="current"/> goes back onto undo.</summary>
    public bool TryRedo(Snapshot current, out Step step)
    {
        if (_redo.Count == 0)
        {
            step = default;
            return false;
        }

        step = _redo.Pop();
        _undo.Push(step with { State = current });
        _sealed = true;
        Trim();
        return true;
    }

    /// <summary>The undo top's history mark dropped: its redo could not remember the draft again (the same line was newest already).</summary>
    public void UnmarkTop()
    {
        if (_undo.Count > 0)
        {
            var top = _undo.Pop();
            _undo.Push(top with { Remembered = null });
        }
    }

    /// <summary>Both stacks emptied (the draft sent, taken, or forgotten).</summary>
    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
        _sealed = false;
        _lastChar = '\0';
    }

    /// <summary>Both stacks handed back as one value, this one left empty (the history walk sets the draft's aside).</summary>
    public Stacks Detach()
    {
        var aside = new Stacks(_undo, _redo);
        _undo = new Ring();
        _redo = new Ring();
        _sealed = false;
        _lastChar = '\0';
        return aside;
    }

    /// <summary>The stacks <see cref="Detach"/> set aside put back in place of these (↓ back to the draft).</summary>
    public void Attach(Stacks stacks)
    {
        ArgumentNullException.ThrowIfNull(stacks);
        _undo = stacks.Undo;
        _redo = stacks.Redo;
        _sealed = true;
        _lastChar = '\0';
    }

    // The character budget: the oldest undo steps go first, then the farthest redo ones. The newest step always stays.
    private void Trim()
    {
        while (_undo.Chars + _redo.Chars > MaxChars && _undo.Count + _redo.Count > 1)
        {
            if (_undo.Count > (_redo.Count > 0 ? 0 : 1))
            {
                _undo.DropOldest();
            }
            else
            {
                _redo.DropOldest();
            }
        }
    }

    /// <summary>A fixed ring of <see cref="MaxSteps"/> steps: a push past it drops the oldest, at no cost.</summary>
    internal sealed class Ring
    {
        private Step[]? _items;
        private int _start;

        public int Count { get; private set; }

        public long Chars { get; private set; }

        public void Push(Step step)
        {
            _items ??= new Step[MaxSteps];
            if (Count == MaxSteps)
            {
                DropOldest();
            }

            _items[(_start + Count) % MaxSteps] = step;
            Count++;
            Chars += step.State.Text.Length;
        }

        public Step Peek() => _items![(_start + Count - 1) % MaxSteps];

        public Step Pop()
        {
            int at = (_start + Count - 1) % MaxSteps;
            var step = _items![at];
            _items[at] = default;
            Count--;
            Chars -= step.State.Text.Length;
            return step;
        }

        public void DropOldest()
        {
            var step = _items![_start];
            _items[_start] = default;
            _start = (_start + 1) % MaxSteps;
            Count--;
            Chars -= step.State.Text.Length;
        }

        public void Clear()
        {
            if (_items is not null)
            {
                Array.Clear(_items);
            }

            _start = 0;
            Count = 0;
            Chars = 0;
        }
    }
}

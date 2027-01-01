using System.Text;
using NeonSidekick.Files;
using Spectre.Console;

namespace NeonSidekick.UI;

/// <summary>
/// A line sent from the live editor while a reply ran (2026-09-25, the user's ask: the input row is the idle line's editor
/// under every reply): <see cref="Draft"/> is its token form — what the history recalls, a collapsed paste or a picture
/// as its token —, <see cref="Text"/> what the model is sent (the tokens expanded, trailing whitespace trimmed) and
/// <see cref="Images"/> the pictures its labels name, in the order they stand; <see cref="Label"/> is what a pane row shows
/// (the tokens as their labels, every line break one space). Nothing is committed to the transcript until
/// <see cref="InputLine.SendAsync"/> sends it at the idle line.
/// </summary>
public sealed record SubmittedLine(string Draft, string Text, IReadOnlyList<ImageAttachment> Images, string Label)
{
    /// <summary>
    /// The line as a command would read it: the trimmed draft when it holds no paste token and no line break (a
    /// collapsed paste, a picture or a multi-line message is never a command, the watcher's old rule), else null.
    /// </summary>
    public string? CommandText => Draft.Contains('\n', StringComparison.Ordinal) || Draft.Any(PasteBlocks.IsToken) ? null : Draft.Trim();

    /// <summary>
    /// A message the Web UI's page sent (2026-10-14): built from its text alone, never through the PC's paste store, and routed back to the
    /// page — not to the PC's row — when it is withdrawn.
    /// </summary>
    public bool FromWeb { get; init; }

    /// <summary>A page's line that reads as a command, sent as a message (later on 2026-10-14: the page's <i>Send as a message</i>).</summary>
    public bool AsText { get; init; }

    /// <summary>Where a page's line came from (the dispatch guard's log).</summary>
    public System.Net.IPAddress? Remote { get; init; }

    /// <summary>The page id a page's line came from (2026-11-13, the webui-voice plan): its reply may speak there; null from the PC or an old page.</summary>
    public string? WebPage { get; init; }

    /// <summary>The page's 🔊 as the line carried it (2026-11-13); the page's latest, read as the turn begins, wins when it has one.</summary>
    public bool Speak { get; init; }

    /// <summary>Said into the page's 🎤 (2026-12-26): sent at once under <c>Queue mode</c> manual, as a spoken request at the PC is.</summary>
    public bool Spoken { get; init; }

    /// <summary>
    /// A page's button standing for a command (2026-11-14, the status row's 👥): the app's own line, run at the idle line as the PC's chord runs
    /// its line — under the page's origin, but with no › row (the history never had it), and never handed back to the page's draft.
    /// </summary>
    public bool Chord { get; init; }

    /// <summary>
    /// A line a queue send took off the queue (the pane's ➤ send, <c>/queue send</c>, Ctrl+Alt+Q, the Queue panel's Send now), waiting for the idle
    /// line: a queue clear drops it with the queued ones (2026-12-14, the user's ask: one sent under a reply survived the clear and went).
    /// </summary>
    public bool FromQueue { get; init; }

    /// <summary>A page line's key in the Web UI's session (2026-11-16, #42): what the Queue panel's ✕ names it by; 0 for any other line.</summary>
    public long WebKey { get; init; }

    /// <summary>The profile a page's chord was queued under (2026-11-16, #40: a session resume names ids of one profile); null for any other line.</summary>
    public string? WebProfile { get; init; }

    /// <summary>
    /// What the › row commits instead of the draft's display (2026-11-16, plan lucid-roaming-lantern #39): a phone line's bare attachment labels then
    /// its typed text, with its line breaks, since its draft is the typed text alone. Null for every other line.
    /// </summary>
    public string? Shown { get; init; }

    /// <summary>
    /// A phone line's uploads (2026-11-16, #39), each with its saved path once saved: what a withdraw, a drop or a Queue panel's ✕ hands back to its
    /// own page as chips, beside <see cref="Draft"/>. Null for every other line.
    /// </summary>
    public IReadOnlyList<WebUi.WebHeldAttachment>? WebAttachments { get; init; }

    /// <summary>
    /// The session's epoch a page's line was sent under (2026-12-26, the last-10 review's #16, <see cref="WebUi.WebLine.Epoch"/>): its text is kept for
    /// a page that is away only while that still holds, never past a profile switch or a private conversation's end. Null for any other line.
    /// </summary>
    public long? WebEpoch { get; init; }

    /// <summary>
    /// A page's line with <paramref name="typed"/> for its words (2027-01-01, the <c>/queue</c> pane's edit): its attachments' labels, which stand
    /// before the old words in <see cref="Text"/> and <see cref="Shown"/>, are kept as they are — a PDF's can't be made again without reading its file.
    /// </summary>
    public SubmittedLine WithTyped(string typed)
    {
        ArgumentNullException.ThrowIfNull(typed);
        string was = Draft.TrimEnd();
        string words = typed.TrimEnd();
        string? shown = Shown is null ? null : JoinLabels(LabelsOf(Shown), words);
        return this with { Draft = typed, Text = JoinLabels(LabelsOf(Text), words), Shown = shown, Label = OneRow(shown ?? typed) };

        string LabelsOf(string whole) => (whole.EndsWith(was, StringComparison.Ordinal) ? whole[..^was.Length] : whole).TrimEnd();
    }

    /// <summary>A phone line's attachment labels ahead of what was typed (2026-11-16, #39; shared with <see cref="WithTyped"/> since 2027-01-01).</summary>
    public static string JoinLabels(string labels, string typed) =>
        labels.Length == 0 ? typed : typed.Length == 0 ? labels : labels + " " + typed;

    /// <summary>A line's label on one row: its line breaks as spaces (2026-11-16, the review's #56).</summary>
    public static string OneRow(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Replace("\r\n", " ", StringComparison.Ordinal).Replace('\n', ' ').Replace('\r', ' ');
    }
}

/// <summary>What one event did to an <see cref="InputLine.Editor"/> (2026-09-25).</summary>
public abstract record EditOutcome
{
    private EditOutcome()
    {
    }

    /// <summary>The event was the editor's: the draft, the cursor, the list or nothing moved.</summary>
    public static readonly EditOutcome Handled = new HandledOutcome();

    /// <summary>A live editor would not take the event (a bare ESC with no list open, a click off the input rows): the caller's.</summary>
    public static readonly EditOutcome Declined = new DeclinedOutcome();

    /// <summary>
    /// A live editor's ☺ click or Ctrl+J (2026-12-05, the user's ask: the emoji picker under a reply): the watcher opens the picker over the
    /// reply and puts the pick at this editor's cursor (<see cref="KeySource.EmojiPick"/>). The draft, its cursor and the row stay; the list is closed.
    /// </summary>
    public static readonly EditOutcome EmojiPick = new EmojiPickOutcome();

    private sealed record HandledOutcome : EditOutcome;

    private sealed record DeclinedOutcome : EditOutcome;

    private sealed record EmojiPickOutcome : EditOutcome;

    /// <summary>Enter on a live editor with something to send: nothing committed, remembered or cleared yet (<see cref="InputLine.Editor.Accept"/>).</summary>
    public sealed record Submit(SubmittedLine Line) : EditOutcome;

    /// <summary>An idle read's end, as <see cref="InputLine.ReadAsync"/> returns it.</summary>
    public sealed record End(InputResult Result) : EditOutcome;
}

public sealed partial class InputLine
{
    /// <summary>
    /// What one read asks of the editor: <see cref="ReadAsync"/>'s flags and hooks, and <see cref="Live"/> — the editor
    /// fed by the key watcher while a reply runs (2026-09-25), where Enter hands the line back (<see cref="EditOutcome.Submit"/>)
    /// and every idle-only hook is off.
    /// </summary>
    internal sealed record ReadOptions(
        bool Live = false,
        bool Remember = true,
        bool AllowEmpty = false,
        ConsoleKey? PushToTalk = null,
        bool EscapeCancels = false,
        bool Multiline = false,
        MentionFolderAction? Mentions = null,
        int PastePreview = 0,
        Func<bool>? SoftEscape = null,
        Func<bool>? Interrupt = null,
        Func<string, CancellationToken, Task<string?>>? Intercept = null,
        Action? BeforeCommit = null,
        Func<int, bool>? EmptyArrow = null,
        bool Mask = false,
        Func<bool, bool>? EmptyDelete = null,
        Func<bool>? EmptyEnter = null,
        bool Shortcuts = false,
        bool PushToTalkOverDraft = false,
        Func<bool>? EmptySpace = null,
        Func<SubmittedLine, bool>? Take = null,
        Func<ButtonAction, bool>? Button = null,
        Action? RefuseAttachment = null);

    /// <summary>
    /// The input line's editing state and its keys, pulled out of <see cref="ReadAsync"/> on 2026-09-25 (the user's ask:
    /// under <c>/botchat</c> — every reply, as it turned out — the arrows, the history, the lists and the mouse did nothing
    /// until the turn ended, the watcher only buffering keys). The draft, the cursor, the selection's anchor, the history walk
    /// and the completion list live here; <see cref="FeedAsync"/> is one event, exactly as the read's loop handled it.
    ///
    /// <para>The chat line's editor is one for the session (<see cref="Chat"/>): the idle read feeds it, and while a reply
    /// runs the key watcher does (<see cref="KeySource.WatchAsync(CancellationTokenSource, CancellationToken, Func{ConsoleKeyInfo, bool}?, CancellationTokenSource?, Func{KeySource.WatchedLine, Task{bool}}?, Func{bool}?, Func{InputEvent, bool}?, Func{ConsoleKeyInfo, bool}?, Func{InputEvent.Click, string?}?, Editor?)"/>),
    /// so the draft, its cursor and its tokens carry from one to the other. Never two feeders at once: the watcher is joined
    /// (and its pending line awaited) before the idle read starts, and the idle read has ended before a turn's watcher starts.
    /// The history and the pastes belong to whoever feeds it. Every other read (a settings value, a question's own answer)
    /// gets an editor of its own, so a pane opened under a reply never touches the chat draft.</para>
    /// </summary>
    public sealed class Editor
    {
        private readonly InputLine _line;
        private readonly StringBuilder _text;
        private int _cursor;
        // The selection's other end; −1 = none. There is a selection only while it differs from the cursor.
        private int _anchor = -1;
        // The walk, as lines back from the newest (0 = the draft's own row). Counted from the end since 2026-10-19 (the code review):
        // an index into the history taken at the read's start went stale when a Web UI line was remembered meanwhile, so the next Up
        // never set the typed draft aside and Down brought back an empty one.
        private int _historyBack;
        private string _recalled = "";   // the line the walk last put in the box: other text there is the user's own
        // The drafts the walk set aside (2026-12-27, the last-10 review's #10; one until then, so a recalled line changed, or cleared by Esc, lost
        // the draft typed before it): newer and older than the one on the row, the nearest last, each with its own undo. A recalled line changed
        // since is a draft too, older than those it was recalled over. Up goes older, then into the history; Down back.
        private readonly List<(string Text, LineUndo.Stacks? Undo)> _newer = [];
        private readonly List<(string Text, LineUndo.Stacks? Undo)> _older = [];
        // The Up/Down row moves (2026-09-21): the cell column of the run's first press, kept while the
        // arrows repeat so a short row in between does not lose it; and whether the last arrow recalled
        // a history line, in which case the next one walks on rather than climbing the recalled rows.
        // Any other input ends both.
        private int _goalCol = -1;
        private bool _walking;
        // The last event was an empty Delete that emptyDelete spent (2026-09-24): the next one's repeat flag.
        private bool _deleteSpent;
        // The word a double-click selected, while its second press is held (2026-09-30): a drag then moves by words.
        private (int Start, int End)? _heldWord;
        // A picture dragged toward the line (2026-09-28): the id a left press on a picture caught (−1 = none), the cell
        // it was pressed at, and whether a drag has left that cell yet (the hint row says so while it has).
        private int _pressedPicture = -1;
        private (int X, int Y) _pressedAt;
        private bool _draggingPicture;
        // The completion list (@-mention, command, argument, #skill, $tool, %connection, ^share, *workflow): open while `_list` is
        // set; `_dismissed` is the word ESC closed it on, so a cursor move over the same word does not bring it straight back.
        private MentionList? _list;
        // How many matches the drawn list shows (2026-10-14, the mouse on the list): its rows from the overlay's first, then the more row.
        private int _listShown;
        private (int Start, string Query)? _dismissed;
        private ReadOptions _o = new();
        // The empty-line hooks a live read keeps (2026-09-28, SetLiveHooks): the picture strip's keys under a reply.
        private Func<int, bool>? _liveEmptyArrow;
        private Func<bool>? _liveEmptyEnter;
        private bool _completing, _commanding, _arguing, _hashing, _dollaring, _percenting, _careting, _starring;
        // The line's undo and redo (2026-11-29, the user's picks, LineUndo): made at the first recorded step, so an editor never edited
        // allocates none. A draft the history walk sets aside takes its stacks along (_newer, _older). The epoch bumps wherever the stacks are emptied or swapped mid-event (a submit, a take, a walk step), so the event's
        // wrapper never records the sent, taken or set-aside draft back. The history entry Esc's clear added, for its step's mark.
        private LineUndo? _undo;
        private int _undoEpoch;
        private string? _rememberedNow;

        internal Editor(InputLine line, string initialText)
        {
            _line = line;
            _text = new StringBuilder(initialText);
            _cursor = _text.Length;
        }

        /// <summary>The draft in its token form.</summary>
        public string Text => _text.ToString();

        /// <summary>The cursor, a UTF-16 index into <see cref="Text"/>.</summary>
        public int Cursor => _cursor;

        /// <summary>Whether a stretch is selected.</summary>
        public bool HasSelection => _anchor >= 0 && _anchor != _cursor;

        /// <summary>Whether a completion list is open over the row.</summary>
        public bool ListOpen => _list is not null;

        /// <summary>Whether this editor has made its undo stacks yet (2026-11-29): only at its first recorded step, so the tests pin a drag making none.</summary>
        internal bool HasUndo => _undo is not null;

        /// <summary>The walk's held line forgotten (2026-11-25, a private conversation's end): the walk at the bottom again, the line it set aside gone.</summary>
        internal void ForgetWalk()
        {
            // The stacks hold the private draft and its paste tokens, which PasteBlocks.BlankFrom empties (2026-11-29): they go too.
            DropUndo();
        }

        /// <summary>
        /// A read starts: its options; the draft, cursor and selection kept, and the history walk with the drafts it set aside (2026-12-28, the last-10
        /// review's #13: a timer, a Web UI notice or a reply's start begins a read, and the draft behind a recalled line was gone). The walk ends as the
        /// line is sent, taken or forgotten (<see cref="DropUndo"/>), and at a profile switch (<see cref="InputLine.DropWalk"/>).
        /// </summary>
        internal void Begin(ReadOptions options)
        {
            _o = options;
            bool onPane = options.Mentions is not null && _line._pane.Enabled;
            _completing = onPane && _line._mentions is not null;
            _commanding = onPane && _line._commands is not null;
            _arguing = onPane && _line._arguments is not null;
            _hashing = onPane && _line._skills is not null;
            _dollaring = onPane && _line._tools is not null;
            _percenting = onPane && _line._connections is not null;
            _careting = onPane && _line._shares is not null;
            _starring = onPane && _line._workflows is not null;
            _goalCol = -1;
            _walking = false;
            _deleteSpent = false;
            _dismissed = null;
            _anchor = Math.Min(_anchor, _text.Length);
            _cursor = Math.Clamp(_cursor, 0, _text.Length);
        }

        /// <summary>
        /// The watcher takes the keys (2026-09-25): the last idle read's line options (the paste rule, the lists, the
        /// preview, the history) with every idle-only hook off — no push-to-talk, no splash keys, no intercept, no hint or
        /// toolbar results — and Enter handing the line back. The <see cref="SetLiveHooks"/> pair is kept (2026-09-28, the
        /// user's report: the picture strip's arrows did nothing under a reply). A draft is drawn again at once: the sent
        /// line's commit emptied the row it stands on.
        /// </summary>
        public void BeginLive()
        {
            Begin(new ReadOptions(Live: true, Remember: _o.Remember, Multiline: true, Mentions: _o.Mentions, PastePreview: _o.PastePreview,
                EmptyArrow: _liveEmptyArrow, EmptyEnter: _liveEmptyEnter));
            if (_text.Length > 0)
            {
                Redraw();
            }
        }

        /// <summary>
        /// The empty-line hooks <see cref="BeginLive"/> keeps (2026-09-28): a plain Left or Right, and an Enter, over an empty
        /// draft while a reply runs — the chat line's picture strip. Called on the watcher's thread, as the editor's keys are.
        /// </summary>
        public void SetLiveHooks(Func<int, bool>? emptyArrow, Func<bool>? emptyEnter)
        {
            _liveEmptyArrow = emptyArrow;
            _liveEmptyEnter = emptyEnter;
        }

        /// <summary>
        /// The line options <see cref="BeginLive"/> takes from the last idle read — the completion lists' folder action and the paste
        /// preview — set ahead of any read (2026-10-14, the user's report: the startup's embedded load runs its live row before the
        /// first idle read, so the row had no lists and no preview). Every idle read sets them again; a setting changed under the
        /// load reaches the row at the next one, as under a reply.
        /// </summary>
        public void SetLineOptions(MentionFolderAction mentions, int pastePreview)
        {
            _o = _o with { Mentions = mentions, PastePreview = pastePreview };
        }

        /// <summary>Ctrl+C under a reply (2026-09-25): the selection copied, as at idle — true when there was one (a failed copy says so); false with none.</summary>
        public bool TryCopySelection()
        {
            if (!HasSelection)
            {
                return false;
            }

            CopySelection();
            return true;
        }

        /// <summary>ESC under a reply (2026-09-25), after the voice: an open list closes and the word is dismissed; false with none.</summary>
        public bool TryCloseList()
        {
            if (_list is not { } open)
            {
                return false;
            }

            _dismissed = (open.Start, open.Query);
            CloseList();
            return true;
        }

        /// <summary>A live line taken (queued, run as a command, left for the idle line): remembered as the idle Enter remembers, the row emptied.</summary>
        public void Accept(SubmittedLine line)
        {
            ArgumentNullException.ThrowIfNull(line);
            if (_o.Remember)
            {
                _line.Remember(line.Draft);
            }

            DropUndo();   // the line is gone: nothing to undo back to (2026-11-29)
            _text.Clear();
            _cursor = 0;
            _anchor = -1;
            _dismissed = null;
            Redraw();
        }

        /// <summary>
        /// <paramref name="draft"/> on the row, the cursor at its end (a replacement the typo intercept offers, a withdrawn
        /// line coming back). <paramref name="prependToCurrent"/> puts it ahead of what is there, a line break between.
        /// Not drawn: the next read, or <see cref="Redraw"/>, draws it.
        /// One undo step when the text changes (2026-11-29, the line's undo): dictation, a saved prompt, <c>/rewind</c>'s message, the
        /// typo check's replacement and a line put back can each be undone. <paramref name="rememberedOld"/> marks the step when the
        /// caller remembered the old draft in the history (<see cref="InputLine.RememberDraft"/>): its undo takes that entry back.
        /// </summary>
        public void Load(string draft, bool prependToCurrent = false, bool rememberedOld = false)
        {
            ArgumentNullException.ThrowIfNull(draft);
            var before = Snap();
            string current = before.Text;
            string value = prependToCurrent && current.Length > 0 ? draft + "\n" + current : draft;
            _text.Clear().Append(value);
            _cursor = prependToCurrent && current.Length > 0 ? draft.Length : _text.Length;
            _anchor = -1;
            _dismissed = null;
            RecordChange(before, rememberedOld ? current : null);
        }

        /// <summary>
        /// <paramref name="text"/> at the cursor, in place of the selection, the cursor after it (2026-10-11, the emoji button's pick):
        /// as typed, but not drawn — the next read, or <see cref="Redraw"/>, draws it.
        /// </summary>
        public void InsertAtCursor(string text)
        {
            ArgumentNullException.ThrowIfNull(text);
            var before = Snap();
            DeleteSelection();
            _cursor = Math.Clamp(_cursor, 0, _text.Length);
            _text.Insert(_cursor, text);
            _cursor += text.Length;
            _dismissed = null;
            RecordChange(before, null);   // the emoji pick, one undo step (2026-11-29)
        }

        /// <summary>
        /// Text for the cursor once the line the watcher is running is taken (2026-12-05, 🌳's mention under a reply: <see cref="Accept"/> empties
        /// the row after the command returns, so an insert before it would go with the line). <see cref="TakeLater"/> puts it in.
        /// </summary>
        public void InsertLater(string text)
        {
            ArgumentNullException.ThrowIfNull(text);
            Volatile.Write(ref _later, text);
        }

        /// <summary><see cref="InsertLater"/>'s text at the cursor, once; nothing when none waits.</summary>
        public void TakeLater()
        {
            if (Interlocked.Exchange(ref _later, null) is { } text)
            {
                InsertAtCursor(text);
            }
        }

        private string? _later;

        /// <summary>The keys go to a pane (a mid-turn command's, a tool's question): the list closes; <see cref="Redraw"/> brings the row back after.</summary>
        public void Suspend() => CloseList();

        /// <summary>The draft on the row again (the pane's own input slot wiped it), the list with it where the word still has one.</summary>
        public void Redraw()
        {
            string draft = _text.ToString();
            if (_o.Mask)
            {
                // A secret (later on 2026-09-23): one glyph per character, so the cursor and the selection keep their columns.
                _line._pane.ShowInput(new string(MaskGlyph, draft.Length), _cursor, _anchor);
                return;
            }

            var pastes = _line._pastes;
            _line._pane.ShowInput(pastes.Display(draft, unbreakable: true), pastes.ToDisplayIndex(draft, _cursor), _anchor < 0 ? -1 : pastes.ToDisplayIndex(draft, _anchor), pastes.LabelRanges(draft));
            RefreshList();
            // A custom command's argument hint on the Hints bar while no list is open (2026-12-23, #23).
            _line._pane.SetArgumentHint(_list is null && _commanding && draft.StartsWith('/') ? _line.ArgumentHint?.Invoke(draft[.._cursor]) : null);
        }

        /// <summary>The row emptied on the screen (a read's end); the draft itself stays, the argument hint goes.</summary>
        internal void EndRow()
        {
            _line._pane.ClearInput();
            _line._pane.SetArgumentHint(null);
        }

        /// <summary>
        /// The draft cleared, as Esc clears it at the idle line, and the row drawn again (pulled out 2026-12-05 for the ✕, which does
        /// exactly this, a reply's live row included). The cleared draft goes to the history first (2026-10-04, the UI review): Up brings
        /// back what it took. In memory alone (2026-10-05): never stored by Interface › Message history.
        /// </summary>
        private void ClearDraft()
        {
            if (_o.Remember && !_o.Mask)
            {
                // The entry it added marks the clear's undo step (2026-11-29), whose undo takes it back.
                string cleared = _text.ToString();
                if (_line.RememberDraft(cleared))
                {
                    _rememberedNow = cleared;
                }

                // The walk starts past it, so the next Up is the line just cleared; the drafts set aside stay a Down away, the older ones too, which
                // would stand before it (2026-12-27, the last-10 review's #10).
                _historyBack = 0;
                _newer.AddRange(_older);
                _older.Clear();
                _walking = false;
            }

            _text.Clear();
            _cursor = 0;
            _anchor = -1;
            Redraw();
        }

        /// <summary>The completion list gone, overlay and all (every exit of a read, and a watcher's end).</summary>
        internal void CloseList()
        {
            if (_list is null)
            {
                return;
            }

            _list = null;
            _line._pane.CloseOverlay();
        }

        /// <summary>
        /// One event. Idle (<see cref="ReadOptions.Live"/> off), exactly <see cref="ReadAsync"/>'s loop body before
        /// 2026-09-25: an <see cref="EditOutcome.End"/> ends the read. Live, Enter on a line with something to send is
        /// <see cref="EditOutcome.Submit"/>, a bare ESC with no list and a click off the input rows are
        /// <see cref="EditOutcome.Declined"/>, and the idle-only hooks never run. A null key event is the read's own
        /// business (the wake, the alert, the end of the keyboard): never passed here.
        ///
        /// <para>The line's undo (2026-11-29, the user's picks): one central hook rather than an edit at each of the ~20 places the draft
        /// changes. Before an event that can edit (a key, a paste, a click of either button, a release) the draft is taken, and when the
        /// event changed its text, that is one step (<see cref="LineUndo"/>), its kind from the event. Drags, wheel notches and resizes
        /// take nothing. Ctrl+Z and Ctrl+Y (Control alone) undo and redo here, ahead of every other key; a masked field has neither and
        /// records nothing, so no copy of a secret is kept.</para>
        /// </summary>
        public async ValueTask<EditOutcome> FeedAsync(InputEvent input, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(input);
            if (_o.Mask || input is not (InputEvent.Key or InputEvent.Paste or InputEvent.Click or InputEvent.Release))
            {
                return await FeedCoreAsync(input, cancellationToken).ConfigureAwait(false);
            }

            if (input is InputEvent.Key { Info: var key } && UndoKey(key) is { } redo)
            {
                StepUndo(redo);
                return EditOutcome.Handled;
            }

            if (_quiet is not null)
            {
                return await FeedCoreAsync(input, cancellationToken).ConfigureAwait(false);   // a replay as one step (review #101)
            }

            var before = Snap();
            var (kind, first, last, startsRun, continues) = StepOf(input);
            int epoch = _undoEpoch;
            _rememberedNow = null;
            var outcome = await FeedCoreAsync(input, cancellationToken).ConfigureAwait(false);
            if (epoch == _undoEpoch && !_text.Equals(before.Text.AsSpan()))
            {
                Undo.Record(before, kind, _cursor, first, last, startsRun, continues, _rememberedNow);
            }

            _rememberedNow = null;
            return outcome;
        }

        /// <summary>
        /// Whether <paramref name="k"/> is the line's undo (false) or redo (true): Ctrl+Z or Ctrl+Y with neither Alt nor Shift; else null. The
        /// character must be the chord's own (the console's SUB or EM, or none), as the chords' arms in <see cref="Keys.ShortcutLine"/> match
        /// it: a key that types a letter is typing (2026-11-29, the gate: Spectre's test console sends a capital letter with Control set).
        /// </summary>
        internal static bool? UndoKey(ConsoleKeyInfo k) =>
            (k.Modifiers & (ConsoleModifiers.Control | ConsoleModifiers.Alt | ConsoleModifiers.Shift)) != ConsoleModifiers.Control ? null
            : (k.Key, k.KeyChar) switch
            {
                (ConsoleKey.Z, '\0' or '\x1a') => false,
                (ConsoleKey.Y, '\0' or '\x19') => true,
                _ => null,
            };

        // A replay fed as one step (review #101, 2026-11-29): the draft before its first event and the undo epoch then.
        private (LineUndo.Snapshot Before, int Epoch)? _quiet;

        /// <summary>The events fed from here on are one undo step, recorded at <see cref="EndQuietReplay"/> (a /draft file's or a photo's replay).</summary>
        internal void BeginQuietReplay()
        {
            if (!_o.Mask && _quiet is null)
            {
                _quiet = (Snap(), _undoEpoch);
            }
        }

        /// <summary>The quiet replay's one step, when it changed the draft and no undo or a draft's end came meanwhile.</summary>
        internal void EndQuietReplay()
        {
            if (_quiet is { } quiet)
            {
                _quiet = null;
                if (quiet.Epoch == _undoEpoch)
                {
                    RecordChange(quiet.Before, null);
                }
            }
        }

        // The draft as it stands, for a step: the anchor only while something is selected.
        private LineUndo.Snapshot Snap() => new(_text.ToString(), _cursor, HasSelection ? _anchor : -1);

        private LineUndo Undo => _undo ??= new LineUndo();

        // A change made outside an event (Load, the emoji pick): one step of its own when the text changed.
        private void RecordChange(LineUndo.Snapshot before, string? remembered)
        {
            if (!_o.Mask && !_text.Equals(before.Text.AsSpan()))
            {
                Undo.Record(before, LineUndo.StepKind.Other, _cursor, remembered: remembered);
            }
        }

        // The stacks and the set-aside drafts gone: the draft ended (sent, taken, accepted, forgotten).
        private void DropUndo()
        {
            _undo?.Clear();
            DropWalk();
            _undoEpoch++;
        }

        // The walk's place among the lines as they are now (2026-12-28, the last-10 review's #13): the row's text no longer what it recalled is a draft
        // (2026-12-26, the last-10 review's #33), set aside like any other, not lost; the recalled line somewhere else, as another was remembered since,
        // is found again by its text, the nearest and of two the older; gone, the walk goes on from the bottom. The page's takeLines does the same.
        private int PlaceIn(IReadOnlyList<string> history)
        {
            if (_historyBack == 0 || _text.ToString() != _recalled)
            {
                return 0;
            }

            for (int off = 0; off < history.Count + _historyBack; off++)
            {
                foreach (int back in off == 0 ? [_historyBack] : new[] { _historyBack + off, _historyBack - off })
                {
                    if (back >= 1 && back <= history.Count && string.Equals(history[^back], _recalled, StringComparison.Ordinal))
                    {
                        return back;
                    }
                }
            }

            return 0;
        }

        // The walk at the bottom again, every draft it set aside gone.
        internal void DropWalk()
        {
            _historyBack = 0;
            _newer.Clear();
            _older.Clear();
        }

        // The row's draft set aside with its undo (2026-11-29, the user's pick). Of blank ones standing together only the last is kept.
        private void SetAside(List<(string Text, LineUndo.Stacks? Undo)> drafts)
        {
            string text = _text.ToString();
            if (drafts.Count > 0 && string.IsNullOrWhiteSpace(text) && string.IsNullOrWhiteSpace(drafts[^1].Text))
            {
                drafts.RemoveAt(drafts.Count - 1);
            }

            drafts.Add((text, _undo?.Detach()));
        }

        // The nearest of them back on the row, its own undo with it; the caller has set the row's aside, or is done with it.
        private void BringBack(List<(string Text, LineUndo.Stacks? Undo)> drafts)
        {
            var (text, undo) = drafts[^1];
            drafts.RemoveAt(drafts.Count - 1);
            _undo?.Clear();
            if (undo is not null)
            {
                Undo.Attach(undo);
            }

            _undoEpoch++;
            _historyBack = 0;
            Replace(text);
            _walking = true;
        }

        // What step the event would be, judged before it runs. A printable key is typing (over a selection, a run of its own); a plain
        // Backspace or Delete of one element with nothing selected is a deleting step, one kind per direction (Backspace moves the
        // cursor, Delete leaves it, so a change of direction starts a new step); a paste of at most three characters with no line
        // break, tab or token that continues no paste is typing (Windows Terminal hands fast typing over as a paste, PasteBurst), the
        // burst judged by its first character as one typed key would be; a continuing paste joins the paste before it; anything else
        // is a step of its own.
        private (LineUndo.StepKind Kind, char First, char Last, bool StartsRun, bool Continues) StepOf(InputEvent input)
        {
            bool selected = HasSelection;
            switch (input)
            {
                case InputEvent.Key { Info: var k }:
                {
                    bool alt = (k.Modifiers & ConsoleModifiers.Alt) != 0;
                    bool control = (k.Modifiers & ConsoleModifiers.Control) != 0;
                    bool shift = (k.Modifiers & ConsoleModifiers.Shift) != 0;
                    if (k.KeyChar != '\0' && !char.IsControl(k.KeyChar) && !(alt && !control))
                    {
                        return (LineUndo.StepKind.Typing, k.KeyChar, k.KeyChar, selected, false);
                    }

                    if (!selected && !control && !alt && k.Key == ConsoleKey.Backspace && _cursor > 0 && _cursor <= _text.Length)
                    {
                        return (LineUndo.StepKind.DeletingBack, _text[_cursor - 1], _text[_cursor - 1], false, false);
                    }

                    if (!selected && !control && !alt && !shift && k.Key == ConsoleKey.Delete && _cursor < _text.Length)
                    {
                        return (LineUndo.StepKind.DeletingForward, _text[_cursor], _text[_cursor], false, false);
                    }

                    break;
                }

                // Fast typing comes as short bursts, the later ones continuing (review #27, 2026-11-29): typing still, joined by the typing rule,
                // or onto a paste's step when it is a paste's short tail (LineUndo.Record).
                case InputEvent.Paste { Text: { Length: > 0 and <= 3 } burst } paste when !burst.Any(c => c is '\n' or '\r' or '\t' || PasteBlocks.IsToken(c)):
                    return (LineUndo.StepKind.Typing, burst[0], burst[^1], selected && !paste.Continues, paste.Continues);

                case InputEvent.Paste paste when paste.Continues:
                    return (LineUndo.StepKind.Paste, '\0', '\0', false, true);

                case InputEvent.Paste:
                    return (LineUndo.StepKind.Paste, '\0', '\0', false, false);
            }

            return (LineUndo.StepKind.Other, '\0', '\0', false, false);
        }

        // Ctrl+Z or Ctrl+Y: the step's draft restored, its cursor and its selection with it (a cut, a deleted selection or typing over one
        // comes back selected); the list follows the draft, so an undone completion puts the partial word back with its list open over it.
        // A step that remembered a draft in the history takes it back on undo and remembers it again on redo. Nothing to undo: nothing.
        private void StepUndo(bool redo)
        {
            if (_undo is null)
            {
                return;
            }

            var now = Snap();
            if (!(redo ? _undo.TryRedo(now, out var step) : _undo.TryUndo(now, out step)))
            {
                return;
            }

            if (step.Remembered is { } remembered)
            {
                if (!redo)
                {
                    _line.TakeBackDraft(remembered);
                }
                else if (!_line.RememberDraft(remembered))
                {
                    _undo.UnmarkTop();
                }
            }

            _text.Clear().Append(step.State.Text);
            _cursor = Math.Clamp(step.State.Cursor, 0, _text.Length);
            _anchor = step.State.Anchor >= 0 ? Math.Min(step.State.Anchor, _text.Length) : -1;
            _dismissed = null;
            _goalCol = -1;
            _walking = false;
            _deleteSpent = false;
            _line._hintClicks.Reset();
            Redraw();
        }

        // One event, as FeedAsync was before the undo's hook (2026-11-29).
        private async ValueTask<EditOutcome> FeedCoreAsync(InputEvent input, CancellationToken cancellationToken)
        {
            if (input is InputEvent.Resize)
            {
                // A value typed under a menu (2026-11-02, review P7-3): the draft and its pairs as they were; the menu behind it is laid out at
                // the new width when the value is done and it shows again.
                return EditOutcome.Handled;
            }

            var pane = _line._pane;
            var hintClicks = _line._hintClicks;
            if (input is not InputEvent.Drag)
            {
                // A double-click's word is held only while its second press is (2026-09-30): the drags that follow it.
                _heldWord = null;
            }

            if (input is InputEvent.Release release)
            {
                // The left button let go (2026-09-28): the drop of a picture dragged here, else nothing. It ends no pair
                // and moves no cursor — it falls between the two presses of every double-click.
                return await DropAsync(release).ConfigureAwait(false);
            }

            if (input is not (InputEvent.Drag or InputEvent.Click))
            {
                // A key, a paste or a wheel notch ends a picture's drag whose release never came (the pointer left the window).
                EndPictureDrag();
            }

            if (input is not InputEvent.Key)
            {
                _goalCol = -1;
                _walking = false;
            }

            // Whether the event before this one was an empty Delete the screen spent (2026-09-24):
            // any event at all in between — a key, a click, a paste, a wheel notch — ends the pair.
            bool deleteRepeat = _deleteSpent;
            _deleteSpent = false;

            if (input is InputEvent.Paste paste)
            {
                // The terminal's paste: one block on the line, never a submission.
                hintClicks.Reset();
                await InsertPasteAsync(paste.Text).ConfigureAwait(false);
                return EditOutcome.Handled;
            }

            if (!_o.Live && input is InputEvent.Click { Button: MouseButton.Left } close && pane.TryHitClose(close.X, close.Y))
            {
                // The × at an overlay's corner (a typed settings value under its menu, 2026-09-18)
                // is the ESC key: the same path, hooks and all.
                input = new InputEvent.Key(Keys.Escape);
            }
            else if (!_o.Live && input is InputEvent.Click { Button: MouseButton.Left } outside && pane.TryHitOutside(outside.X, outside.Y))
            {
                // Off the pane under a typed value (later on 2026-09-18): the second click within
                // the interval closes every level (ScreenPane.Dismiss) through the ESC key's own
                // path; the first is nothing. Ahead of the click branch, whose miss resets the pair.
                // The pair is per part (later on 2026-09-21, ScreenPane.OutsideKey): two on the
                // same toolbar glyph, say, and the dismiss remembers it for the screen's switch.
                _anchor = -1;
                if (!hintClicks.Second(pane.OutsideKey(outside.X, outside.Y), outside.At))
                {
                    return EditOutcome.Handled;
                }

                pane.Dismiss(outside.X, outside.Y);
                input = new InputEvent.Key(Keys.Escape);
            }

            if (input is InputEvent.Click click)
            {
                return await ClickAsync(click).ConfigureAwait(false);
            }

            if (input is InputEvent.Drag drag)
            {
                if (_pressedPicture >= 0)
                {
                    // A picture on its way to the line (2026-09-28): the first move off the pressed cell puts the hint
                    // up; the draft, the cursor and the pairs are left alone until the release.
                    if (!_draggingPicture && (drag.X, drag.Y) != _pressedAt)
                    {
                        _draggingPicture = true;
                        pane.SetDragHint(DropOnLineHint);
                    }

                    return EditOutcome.Handled;
                }

                // The button is still down from a click on the area: the cursor follows, the anchor
                // stays. Off the rows, or after a click that missed, the drag is nothing. After a double-click the
                // selection moves by whole words and always keeps the word the double-click took (2026-09-30, as Windows'
                // edit controls do): a jitter of the second press inside it leaves it whole.
                if (_anchor >= 0 && pane.TryHitInput(drag.X, drag.Y, out int to, out int toUnder))
                {
                    int anchor = _anchor;
                    int at = DraftIndex(to);
                    if (_heldWord is { } held)
                    {
                        var over = WordUnder(_text.ToString(), toUnder);
                        (anchor, at) = over.Start < held.Start ? (held.End, over.Start)
                            : over.End > held.End ? (held.Start, over.End)
                            : (held.Start, held.End);
                    }

                    if (at != _cursor || anchor != _anchor)
                    {
                        _anchor = anchor;
                        _cursor = at;
                        Redraw();
                    }
                }

                return EditOutcome.Handled;
            }

            // Anything but a click or a drag ends a hint-row pair: the next click there is a first again.
            hintClicks.Reset();
            if (input is InputEvent.Wheel wheel)
            {
                // The wheel scrolls the transcript region (the app holds the mouse for the
                // screen, 2026-09-17), the draft untouched — unless a pane is open
                // over the line (a settings slot under a menu: the pane is modal, the notch is
                // nothing there). Never the cancel the null key below means. Over an open completion list it moves the
                // highlight a row a notch, never wrapping, and off it the transcript scrolls, as a menu's wheel does (2026-10-14,
                // the user's ask; the list counted as a pane until then, and the notch was nothing).
                if (_list is { } listed && pane.TryHitOverlay(wheel.X, wheel.Y, out _))
                {
                    _list = listed.Step(-wheel.Notches);
                    ShowList();
                }
                else if (_list is not null || !pane.OverlayOpen)
                {
                    pane.ScrollWheel(wheel.Notches);
                }

                return EditOutcome.Handled;
            }

            if (input is InputEvent.Command command)
            {
                // A home bar click's line (2026-10-12): a command chord's way, the draft back after; nothing where chords are not read.
                if (_o.Shortcuts && !_o.Live)
                {
                    EndRow();
                    return new EditOutcome.End(new InputResult.Shortcut(_text.ToString(), command.Line, command.Midi));
                }

                return EditOutcome.Handled;
            }

            if (input is InputEvent.ButtonPress button)
            {
                // A MIDI button's action (2026-12-26): the chat line's own idle read alone; elsewhere it is nothing.
                if (!_o.Shortcuts || _o.Live)
                {
                    return EditOutcome.Handled;
                }

                switch (button.Action)
                {
                    case ButtonAction.Talk or ButtonAction.TalkHold:
                        // Let go before the line could read it: nothing to listen to. Over a draft the hook says whether the transcript has a place.
                        if (button.Released.IsCancellationRequested || (_text.Length > 0 && _o.Button?.Invoke(button.Action) != true))
                        {
                            return EditOutcome.Handled;
                        }

                        EndRow();
                        return new EditOutcome.End(new InputResult.PushToTalk(button.Released));

                    case ButtonAction.Esc:
                        // The voice, then an open list, then a ringing timer (the hook), each spending the press. Never the draft and never
                        // /rewind, as the key would: a stray foot must not cost a draft.
                        if (_o.SoftEscape?.Invoke() != true && !TryCloseList())
                        {
                            _o.Button?.Invoke(button.Action);
                        }

                        return EditOutcome.Handled;

                    case ButtonAction.Send when !string.IsNullOrWhiteSpace(_text.ToString()):
                        TryCloseList();   // Enter would apply its row
                        input = new InputEvent.Key(Keys.Enter);
                        break;

                    case ButtonAction.PlayPause:
                        _o.Button?.Invoke(button.Action);
                        return EditOutcome.Handled;

                    default:
                        ButtonActions.Scroll(pane, button.Action);
                        return EditOutcome.Handled;
                }
            }

            if (input is not InputEvent.Key { Info: var k })
            {
                // No other event reaches a read; nothing to do with one that did.
                return EditOutcome.Handled;
            }

            if (k.Key is not (ConsoleKey.UpArrow or ConsoleKey.DownArrow))
            {
                _goalCol = -1;
                _walking = false;
            }

            // A click's anchor lives for the drag that may follow it; once a key arrives, an anchor
            // on the cursor is no selection (a Backspace or a plain arrow would otherwise move the
            // cursor off it and leave it behind as a phantom selection — past the text's end after a
            // click at the end, where the next edit threw out of the read).
            if (_anchor == _cursor)
            {
                _anchor = -1;
            }

            bool alt = (k.Modifiers & ConsoleModifiers.Alt) != 0;
            bool control = (k.Modifiers & ConsoleModifiers.Control) != 0;
            // Printable characters first, before any key is matched by name. A key event that
            // carries a printable character IS that character: a scripted '.' arrives as
            // ConsoleKey.Delete.
            // The one exception is a chord with Alt alone, which the console reports with the
            // letter in it (Alt+V is 'v' + Alt): that is a chord, never typing. AltGr is Ctrl+Alt
            // and still types, and an Alt+NumPad character arrives on the Alt release, Alt up.
            // A plain Space over an empty draft is the emptySpace hook's first (2026-10-09, the /read reading's play and pause):
            // true spends it, false or null types the space as ever.
            if (k.KeyChar == ' ' && k.Modifiers == 0 && _text.Length == 0 && _o.EmptySpace is not null && _o.EmptySpace())
            {
                return EditOutcome.Handled;
            }

            if (k.KeyChar != '\0' && !char.IsControl(k.KeyChar) && !(alt && !control))
            {
                DeleteSelection();
                _text.Insert(_cursor, _line._pastes.Literal(k.KeyChar));   // a typed private-use glyph is a literal token (2026-10-04)
                _cursor++;
                Redraw();
                return EditOutcome.Handled;
            }

            // Only from an empty line: with text on the row the key is just ignored (pinned) — unless the read lets it listen
            // over a draft (2026-10-02, STT destination draft: the transcript is appended to the draft, which stays here).
            if (_o.PushToTalk is { } ptt && k.Key == ptt && (_text.Length == 0 || _o.PushToTalkOverDraft))
            {
                EndRow();
                return new EditOutcome.End(new InputResult.PushToTalk());
            }

            // ESC's first job is silence: the hook is asked ahead of the list and the draft.
            if (k.Key == ConsoleKey.Escape && _o.SoftEscape is not null && _o.SoftEscape())
            {
                // The key was spent (the tail stopped); the draft and the list stay.
                return EditOutcome.Handled;
            }

            // With the list open five keys are its: the arrows move the highlight, Enter and Tab
            // apply it, ESC closes it. Everything else edits the line as ever, and the redraw
            // refreshes the list from the draft.
            if (_list is { } open)
            {
                switch (k.Key)
                {
                    case ConsoleKey.UpArrow:
                        _list = open.Move(-1);
                        ShowList();
                        return EditOutcome.Handled;

                    case ConsoleKey.DownArrow:
                        _list = open.Move(+1);
                        ShowList();
                        return EditOutcome.Handled;

                    case ConsoleKey.Enter:
                    case ConsoleKey.Tab:
                        ApplyMention(open);
                        return EditOutcome.Handled;

                    case ConsoleKey.Escape:
                        _dismissed = (open.Start, open.Query);
                        CloseList();
                        return EditOutcome.Handled;
                }
            }

            if (_o.Shortcuts && !_o.Live && Keys.ShortcutLine(k) is { } shortcut)
            {
                // A command chord (2026-09-30, the user's ask): /clear, /new, /splash or a pane's word, run by the screen as typed; the draft
                // comes back after. An AltGr key that types a character was typed above and never reaches here.
                EndRow();
                return new EditOutcome.End(new InputResult.Shortcut(_text.ToString(), shortcut));
            }

            if ((_o.Shortcuts || _o.Live) && ReferenceEquals(this, _line._chat) && Keys.IsEmojiPicker(k))
            {
                // Ctrl+J (2026-10-12, the user's ask): the draft row's ☺ from the keyboard — the read ends for the screen's picker, the
                // draft and its cursor kept in this editor for the pick to land at, as the click's. Whether the ☺ shows has no say.
                // Under a reply too (2026-12-05, the user's ask): the watcher opens the picker over it, the row kept.
                _anchor = -1;
                if (_o.Live)
                {
                    CloseList();
                    return EditOutcome.EmojiPick;
                }

                EndRow();
                return new EditOutcome.End(new InputResult.EmojiButton(_text.ToString()));
            }

            bool shift = (k.Modifiers & ConsoleModifiers.Shift) != 0;
            switch (k.Key)
            {
                case ConsoleKey.Enter when _o.Multiline && Keys.IsLineBreak(k):
                    // Ctrl+Enter (2026-09-22) or Shift+Enter (2026-12-06): a line break in the draft, as a pasted one is.
                    Insert("\n");
                    break;

                case ConsoleKey.Enter:
                {
                    // The draft keeps its tokens (the history recalls them); what is sent has the
                    // blocks in their place; the transcript keeps the labels.
                    string draftText = _text.ToString().TrimEnd();
                    string submitted = _line._pastes.Expand(draftText).TrimEnd();
                    if (submitted.Length == 0 && !_o.AllowEmpty)
                    {
                        if (_text.Length == 0 && _o.EmptyEnter is not null && _o.EmptyEnter())
                        {
                            return EditOutcome.Handled;
                        }

                        // Nothing to send; a row of spaces is not worth keeping either.
                        _text.Clear();
                        _cursor = 0;
                        _anchor = -1;
                        Redraw();
                        break;
                    }

                    if (_o.Live)
                    {
                        // Under a reply (2026-09-25): the line goes back to the watcher's hook, which decides.
                        return new EditOutcome.Submit(_line.Line(draftText));
                    }

                    // The typo intercept's chance (2026-09-18): a replacement is the new draft and
                    // the line was never sent — nothing committed, nothing remembered.
                    if (_o.Intercept is not null && await _o.Intercept(submitted, cancellationToken).ConfigureAwait(false) is { } replacement)
                    {
                        _text.Clear().Append(replacement);
                        _cursor = _text.Length;
                        _anchor = -1;
                        _dismissed = null;
                        Redraw();
                        break;
                    }

                    // The take hook's chance (2026-10-09, Queue mode manual): a line it takes is remembered and gone from the
                    // row, never committed — the screen queued it — and the read goes on.
                    if (_o.Take is not null && !_o.Mask && _o.Take(_line.Line(draftText)))
                    {
                        if (_o.Remember)
                        {
                            _line.Remember(draftText);
                        }

                        DropUndo();
                        _text.Clear();
                        _cursor = 0;
                        _anchor = -1;
                        _dismissed = null;
                        Redraw();
                        break;
                    }

                    // The row becomes a normal markup line: it may wrap now, and it is what
                    // the transcript keeps — with the start of each collapsed paste under it.
                    _o.BeforeCommit?.Invoke();
                    // A masked line is committed as its glyphs (later on 2026-09-23): the flow keeps the row, never the secret.
                    pane.CommitInput(_o.Mask ? new string(MaskGlyph, draftText.Length) : _line._pastes.Display(draftText), _o.Mask ? "" : PreviewText(_line._pastes.Previews(draftText, _o.PastePreview)));
                    if (_o.Remember && !_o.Mask)
                    {
                        _line.Remember(draftText);
                    }

                    _line.LastSubmittedDraft = _o.Mask ? null : draftText;
                    var images = _line._pastes.ImagesIn(draftText);
                    // The chat line's draft is the session's (2026-09-25): sent, the row starts empty, with nothing to undo (2026-11-29).
                    DropUndo();
                    _text.Clear();
                    _cursor = 0;
                    _anchor = -1;
                    _dismissed = null;
                    return new EditOutcome.End(new InputResult.Submitted(submitted, images));
                }

                case ConsoleKey.Escape:
                    if (_o.Live)
                    {
                        // Under a reply the draft stays (2026-09-25, the user's call): the key is the watcher's.
                        return EditOutcome.Declined;
                    }

                    if (_text.Length == 0 || _o.EscapeCancels)
                    {
                        EndRow();
                        return new EditOutcome.End(new InputResult.Cancelled());
                    }

                    ClearDraft();
                    break;

                case ConsoleKey.Backspace:
                {
                    if (HasSelection)
                    {
                        DeleteSelection();
                        Redraw();
                        break;
                    }

                    if (control || (alt && OperatingSystem.IsMacOS()))
                    {
                        // Ctrl+Backspace (2026-10-04): the word before the cursor and the blanks after it, as Ctrl+← would cross them.
                        // On a Mac (2026-10-07) Option+Delete too, the Mac's own word delete: a Mac terminal's Ctrl+Delete sends BS,
                        // which is Ctrl+H (/help) since that day.
                        int from = DraftWords.PreviousStart(_text.ToString(), _cursor);
                        _text.Remove(from, _cursor - from);
                        _cursor = from;
                        Redraw();
                        break;
                    }

                    int len = TextCells.ElementLengthBefore(_text.ToString(), _cursor);
                    if (len > 0)
                    {
                        _text.Remove(_cursor - len, len);
                        _cursor -= len;
                        Redraw();
                    }

                    break;
                }

                case ConsoleKey.Delete:
                    // A plain Delete over an empty draft has nothing to remove: the screen may spend
                    // it on the splash picture (2026-09-24), told whether the key before was one too.
                    if (_text.Length == 0 && !shift && !control && !alt && _o.EmptyDelete is not null && _o.EmptyDelete(deleteRepeat))
                    {
                        _deleteSpent = true;
                        return EditOutcome.Handled;
                    }

                    if (HasSelection)
                    {
                        DeleteSelection();
                        Redraw();
                        break;
                    }

                    if (_cursor < _text.Length)
                    {
                        // Ctrl+Delete (2026-10-04): up to the next word's start, as Ctrl+→ would go; else one element.
                        int len = control ? DraftWords.NextStart(_text.ToString(), _cursor) - _cursor : 0;
                        if (len <= 0)
                        {
                            TextCells.ElementWidth(_text.ToString(), _cursor, out len);
                        }

                        _text.Remove(_cursor, len);
                        Redraw();
                    }

                    break;

                case ConsoleKey.LeftArrow when control || (alt && OperatingSystem.IsMacOS()):
                    // Ctrl+← (2026-10-04, the UI review): the start of the word, a word back past blanks; with Shift, selecting. On a Mac
                    // Option+← too (2026-11-02, the review), the Mac's own word move, as Option+Delete deletes one.
                    _anchor = shift ? Anchor() : -1;
                    _cursor = DraftWords.PreviousStart(_text.ToString(), _cursor);
                    Redraw();
                    break;

                case ConsoleKey.RightArrow when control || (alt && OperatingSystem.IsMacOS()):
                    // Ctrl+→ (2026-10-04): the next word's start; with Shift, selecting. Option+→ on a Mac (2026-11-02).
                    _anchor = shift ? Anchor() : -1;
                    _cursor = DraftWords.NextStart(_text.ToString(), _cursor);
                    Redraw();
                    break;

                case ConsoleKey.B when IsMetaWordKey(k, 'b'):
                    // Option+← in Terminal.app (2026-11-02, the Mac pass): its built-in key map sends ESC b for it, never an arrow (iTerm2
                    // sends the arrow), so the parser gives B with Alt, readline's meta-b, which nothing else reads. The word back, no selecting.
                    _anchor = -1;
                    _cursor = DraftWords.PreviousStart(_text.ToString(), _cursor);
                    Redraw();
                    break;

                case ConsoleKey.F when IsMetaWordKey(k, 'f'):
                    // Option+→ in Terminal.app (2026-11-02): ESC f, readline's meta-f. The next word's start.
                    _anchor = -1;
                    _cursor = DraftWords.NextStart(_text.ToString(), _cursor);
                    Redraw();
                    break;

                case ConsoleKey.LeftArrow:
                    // A plain arrow over an empty draft has nothing to move: the screen may spend
                    // it on the welcome splash (2026-09-19).
                    if (_text.Length == 0 && !shift && !control && !alt && _o.EmptyArrow is not null && _o.EmptyArrow(-1))
                    {
                        return EditOutcome.Handled;
                    }

                    if (shift)
                    {
                        Anchor();
                        _cursor -= TextCells.ElementLengthBefore(_text.ToString(), _cursor);
                    }
                    else if (HasSelection)
                    {
                        // Collapse onto the selection's start, as every editor does.
                        _cursor = Math.Min(_anchor, _cursor);
                        _anchor = -1;
                    }
                    else
                    {
                        _cursor -= TextCells.ElementLengthBefore(_text.ToString(), _cursor);
                    }

                    Redraw();
                    break;

                case ConsoleKey.RightArrow:
                    if (_text.Length == 0 && !shift && !control && !alt && _o.EmptyArrow is not null && _o.EmptyArrow(+1))
                    {
                        return EditOutcome.Handled;
                    }

                    if (!shift && HasSelection)
                    {
                        _cursor = Math.Max(_anchor, _cursor);
                        _anchor = -1;
                        Redraw();
                    }
                    else if (_cursor < _text.Length)
                    {
                        if (shift)
                        {
                            Anchor();
                        }

                        TextCells.ElementWidth(_text.ToString(), _cursor, out int len);
                        _cursor += len;
                        Redraw();
                    }

                    break;

                case ConsoleKey.Home when control:
                    // Ctrl+Home (2026-09-18): the transcript's first rows; the draft, cursor and
                    // selection untouched. Nothing on a transcript that fits.
                    pane.ScrollToTop();
                    break;

                case ConsoleKey.Home:
                    _anchor = shift ? Anchor() : -1;
                    _cursor = LineHome(_text.ToString(), _cursor);
                    Redraw();
                    break;

                case ConsoleKey.O when Keys.IsToolToggle(k):
                    // Ctrl+O (2026-09-22): every tool run in the transcript unfolded or folded;
                    // the draft, cursor and selection untouched.
                    pane.ToggleToolGroups();
                    break;

                case ConsoleKey.End when control:
                    // Ctrl+End (2026-09-17): the scrolled transcript back to the bottom, so the
                    // rows arriving show again; the draft, cursor and selection untouched. Nothing
                    // while not scrolled.
                    pane.ScrollToEnd();
                    break;

                case ConsoleKey.End:
                    _anchor = shift ? Anchor() : -1;
                    _cursor = LineEnd(_text.ToString(), _cursor);
                    Redraw();
                    break;

                case ConsoleKey.PageUp:
                    // The transcript region, a page back; the pane clamps (nothing on a
                    // short transcript). A push-to-talk PgUp took the empty line above.
                    pane.ScrollPage(-1);
                    break;

                case ConsoleKey.PageDown:
                    pane.ScrollPage(1);
                    break;

                case ConsoleKey.A when control:
                    // Select all (the terminal's own select-all is Ctrl+Shift+A, so this one arrives).
                    if (_text.Length > 0)
                    {
                        _anchor = 0;
                        _cursor = _text.Length;
                        Redraw();
                    }

                    break;

                case ConsoleKey.C when control && !alt:
                    // Ctrl+C (2026-09-17): the selection copied first — the terminal's own copy
                    // never sees a plain drag, so this is it — and kept, as a terminal keeps
                    // one; success is silent, the highlight is the feedback. Without one the
                    // screen's hook decides (the tail stopped, the exit armed) and a decline is
                    // the exit; a read with no hook (a settings field) treats the key as ESC.
                    // Ctrl+Alt+C is AltGr+C, a character on some layouts, typed above.
                    if (HasSelection)
                    {
                        CopySelection();
                        break;
                    }

                    if (_o.Live)
                    {
                        // The watcher's cancel key: it only comes here under a watcher that does not cancel with it.
                        return EditOutcome.Declined;
                    }

                    if (_o.Interrupt is null)
                    {
                        goto case ConsoleKey.Escape;
                    }

                    if (_o.Interrupt())
                    {
                        break;
                    }

                    EndRow();
                    return new EditOutcome.End(new InputResult.Exit());

                case ConsoleKey.X when control && !alt:
                    // Ctrl+X (2026-09-25, the user's ask): the selection cut — copied, then removed as
                    // Backspace would. A failed copy (a masked field, no clipboard writer) says so and
                    // keeps the text, so nothing is lost. Nothing without a selection; the same on the
                    // live row under a reply, where the key is no watcher's. Ctrl+Alt+X with a character is AltGr+X, typed above.
                    if (HasSelection && CopySelection())
                    {
                        DeleteSelection();
                        Redraw();
                    }

                    break;

                case ConsoleKey.V when control ^ alt:
                    // The line's own paste. Ctrl+V arrives only where the terminal lets it through
                    // (Windows Terminal keeps it and pastes text as key records instead); Alt+V is
                    // the chord that always does. Ctrl+Alt+V is AltGr+V, a character on some layouts.
                    await PasteFromClipboardAsync().ConfigureAwait(false);
                    break;

                case ConsoleKey.UpArrow when Keys.IsMessageJump(k):
                case ConsoleKey.DownArrow when Keys.IsMessageJump(k):
                    // Ctrl+Up/Down (Option+Up/Down on a Mac, where Mission Control holds Ctrl's by default; 2026-11-01, message jumps): the
                    // transcript to the previous or next message's start, at the idle line and under a reply alike. Only the view moves: the
                    // draft, its cursor, a selection and a history walk stay as they were. With Shift the chord stays the selecting row move.
                    pane.JumpMessage(k.Key == ConsoleKey.UpArrow ? -1 : +1);
                    break;

                case ConsoleKey.UpArrow:
                case ConsoleKey.DownArrow:
                {
                    // A row move first (2026-09-21): the pane answers while the draft wraps and the
                    // target row is there; a line just recalled walks on instead. Else the history.
                    int delta = k.Key == ConsoleKey.UpArrow ? -1 : +1;
                    if (!_walking && pane.TryStepInputRow(delta, _goalCol, out int at, out int col))
                    {
                        _goalCol = col;
                        if (shift)
                        {
                            Anchor();
                        }
                        else
                        {
                            _anchor = -1;
                        }

                        _cursor = DraftIndex(at);
                        Redraw();
                        break;
                    }

                    // A copy (2026-10-16): the Web UI's request threads may add a line meanwhile.
                    var history = _line.HistorySnapshot();
                    _historyBack = PlaceIn(history);

                    if (delta < 0)
                    {
                        if (_historyBack == 0 && _older.Count > 0)
                        {
                            SetAside(_newer);
                            BringBack(_older);
                        }
                        else if (_historyBack < history.Count)
                        {
                            if (_historyBack == 0)
                            {
                                SetAside(_newer);
                            }

                            _undo?.Clear();   // a recalled line starts with none, and the recall is never a step itself
                            _undoEpoch++;
                            _historyBack++;
                            _recalled = history[^_historyBack];
                            Replace(_recalled);
                            _walking = true;
                        }
                    }
                    else if (_historyBack > 1)
                    {
                        _historyBack--;
                        _undo?.Clear();
                        _undoEpoch++;
                        _recalled = history[^_historyBack];
                        Replace(_recalled);
                        _walking = true;
                    }
                    else if (_historyBack == 1)
                    {
                        BringBack(_newer);   // the draft the walk left from: there is one for as long as a recalled line shows
                    }
                    else
                    {
                        // On from a draft to the one set aside before it, past the blank ones; none, and the key does nothing.
                        while (_newer.Count > 0 && string.IsNullOrWhiteSpace(_newer[^1].Text))
                        {
                            _newer.RemoveAt(_newer.Count - 1);
                        }

                        if (_newer.Count > 0)
                        {
                            if (_text.Length > 0)
                            {
                                SetAside(_older);   // Up brings it back
                            }

                            BringBack(_newer);
                        }
                    }

                    break;
                }

                default:
                    // Function keys, Tab, Ctrl chords: nothing to type.
                    break;
            }

            return EditOutcome.Handled;
        }

        private async ValueTask<EditOutcome> ClickAsync(InputEvent.Click click)
        {
            var pane = _line._pane;
            var hintClicks = _line._hintClicks;
            EndPictureDrag();
            if (_list is { } open && pane.TryHitOverlay(click.X, click.Y, out int listRow))
            {
                return ClickList(open, listRow, click);
            }

            // A left click on the area puts the cursor under it and anchors a selection there
            // (a drag extends it); a right click on the input row pastes at the caret, over the selection if any.
            // Neither is typing: the draft, the history and the push-to-talk rule see nothing.
            // A second left click on the hint row within the interval ends the read (2026-09-18).
            // Since 2026-10-16 (the user's call: the transcript's right-clicks freed for later) the paste is the input row's
            // alone — the draft's rows and their prompt-glyph gutter, or a pane's edit slot. Since 2026-12-01 (the user's ask) a
            // right-click on a closed code block in the transcript copies it, and one on a /shell doctor row its path or command;
            // anywhere else it does nothing, still ending a pending double-click pair. Under a reply it is declined to the watcher's
            // hook, which does that copy too. Where the pane cannot place a click at all (no pane, no cursor row) it pastes as before:
            // there is no transcript click to free, and refusing would leave right-click paste dead.
            if (click.Button != MouseButton.Left)
            {
                hintClicks.Reset();
                if (pane.TryHitInput(click.X, click.Y, out _) || !pane.CanPlaceClicks)
                {
                    await PasteFromClipboardAsync().ConfigureAwait(false);
                    return EditOutcome.Handled;
                }

                // Not under a reply: there the live editor declines, and the watcher's HintClickLine copies, as for the ⧉'s left click.
                if (!_o.Live && click.Button == MouseButton.Right && _line.CopyCode is { } rightCopy
                    && pane.TryHitRightClickCopy(click.X, click.Y, out string copied, out bool copiedRow))
                {
                    rightCopy(copied, copiedRow);
                    return EditOutcome.Handled;
                }

                return _o.Live ? EditOutcome.Declined : EditOutcome.Handled;
            }

            if (ReferenceEquals(this, _line._chat) && pane.TryHitClearButton(click.X, click.Y))
            {
                // The draft row's clear button (2026-12-05, the user's ask): the draft cleared as Esc clears it, one undo step (the click's),
                // under a reply too, the reply running on. Ahead of the row's own hit.
                hintClicks.Reset();
                ClearDraft();   // no list to close: the ✕ is never drawn under an overlay
                return EditOutcome.Handled;
            }

            if (ReferenceEquals(this, _line._chat) && pane.TryHitEmojiButton(click.X, click.Y))
            {
                // The draft row's emoji button (2026-10-11): one click ends the read for the screen's picker, the draft and its
                // cursor kept in this editor for the pick to land at. Ahead of the row's own hit, which would move the cursor.
                // Under a reply (2026-12-05, the user's ask) the watcher opens it over the reply, the row kept.
                _anchor = -1;
                hintClicks.Reset();
                if (_o.Live)
                {
                    CloseList();
                    return EditOutcome.EmojiPick;
                }

                EndRow();
                return new EditOutcome.End(new InputResult.EmojiButton(_text.ToString()));
            }

            if (pane.TryHitInput(click.X, click.Y, out int at, out int under))
            {
                _cursor = DraftIndex(at);
                _anchor = _cursor;

                // A second click on the gutter — the prompt glyph or a continuation row's indent — selects the whole draft
                // (2026-10-12, the user's ask), Ctrl+A's selection; the word pairing below stays the text's.
                if (click.X < TextCells.Width(PromptGlyph))
                {
                    if (hintClicks.Second(DraftGutterPairKey, click.At) && _text.Length > 0)
                    {
                        _anchor = 0;
                        _cursor = _text.Length;
                    }

                    Redraw();
                    return EditOutcome.Handled;
                }

                // A second click on the same word within the interval selects it (2026-09-30, the user's ask): paired by the
                // word's start, so the two presses may land on different letters of it. The word is the one under the
                // pointer, not the caret's side of it: the whole of a paste's label is its token, and past a row's end
                // it is the row's last word, never the space a wrap dropped there.
                var word = WordUnder(_text.ToString(), under);
                if (hintClicks.Second(DraftWordPairKey(word.Start), click.At) && word.End > word.Start)
                {
                    _anchor = word.Start;
                    _cursor = word.End;
                    _heldWord = word;
                }

                Redraw();
                return EditOutcome.Handled;
            }

            if (_o.Multiline && !_o.Mask && _line.PictureFile is not null && pane.PictureAt(click.X, click.Y) is int pressed)
            {
                // A press on a picture — a strip tile or one in the transcript — may start a drag onto the line
                // (2026-09-28); the click itself goes on to its pairing below (or the watcher's, under a reply) as ever.
                _pressedPicture = pressed;
                _pressedAt = (click.X, click.Y);
            }

            if (_o.Live)
            {
                // Under a reply the rest of the screen is the watcher's click hook's (2026-09-25).
                _anchor = -1;
                return EditOutcome.Declined;
            }

            if (pane.TryHitHint(click.X, click.Y, out var hit))
            {
                // Paired per part: two clicks on different glyphs, or one on the model
                // and one on the row, are two firsts.
                _anchor = -1;
                if (hintClicks.Second(HintPairKey(hit), click.At))
                {
                    if (hit.Zone == ScreenPane.HintZone.Scrolled)
                    {
                        // The scroll's hint: the bottom again, as Ctrl+End — the read
                        // goes on with the draft and the cursor where they were.
                        pane.ScrollToEnd();
                        return EditOutcome.Handled;
                    }

                    EndRow();
                    return new EditOutcome.End(new InputResult.HintRow(_text.ToString(), hit));
                }
            }
            else if (pane.TryHitToolbar(click.X, click.Y, out var tool))
            {
                // The toolbar (2026-09-21): a glyph, the path or the blanks (a pair
                // there since later that day: the screen's /settings, as the hint
                // row's blanks), paired per part like the hint row's.
                _anchor = -1;
                if (hintClicks.Second(ToolbarPairKey(tool), click.At))
                {
                    EndRow();
                    return new EditOutcome.End(new InputResult.ToolbarRow(_text.ToString(), tool));
                }

                if (tool.Zone is ScreenPane.ToolbarZone.Glyph or ScreenPane.ToolbarZone.Model or ScreenPane.ToolbarZone.Mark or ScreenPane.ToolbarZone.Kv or ScreenPane.ToolbarZone.Unloaded)
                {
                    // One click says what the glyph is (2026-10-04, the UI review): its note on the hint row; the model's name too (2026-10-12).
                    _line.ToolbarNote?.Invoke(tool);
                }
            }
            else if (pane.TryHitStripClose(click.X, click.Y))
            {
                // The strip's close × (2026-09-28): one click puts the strip away until the 🎞️ brings it back.
                _anchor = -1;
                hintClicks.Reset();
                _line.CloseStrip?.Invoke();
            }
            else if (pane.TryHitStripArrow(click.X, click.Y, out int stripStep))
            {
                // The strip's ‹ / › (2026-10-10): one click steps the highlight, as ← / → on an empty line do.
                _anchor = -1;
                hintClicks.Reset();
                _line.StepStrip?.Invoke(stripStep);
            }
            else if (pane.TryHitStripToggle(click.X, click.Y))
            {
                // The upper rule's 🎞️ (2026-10-03; a toggle since 2026-11-25): one click closes the strip, or brings the closed one back.
                _anchor = -1;
                hintClicks.Reset();
                _line.ToggleStrip?.Invoke();
            }
            else if (pane.TryHitFoldButton(click.X, click.Y))
            {
                // The upper rule's ⤡ (2026-09-28 as ↘️ / ↖️; one button since 2026-09-29, the user's call): one click is
                // Ctrl+O — everything unfolded when anything is folded, else everything folded.
                _anchor = -1;
                hintClicks.Reset();
                pane.ToggleToolGroups();
            }
            else if (pane.TryHitRuleTitle(click.X, click.Y))
            {
                // The session's name on the upper rule (2026-09-28, the user's ask): a double-click opens the rename box,
                // as a bare /sessions title does; the draft comes back after, as the toolbar's.
                _anchor = -1;
                if (hintClicks.Second(RuleTitlePairKey, click.At))
                {
                    EndRow();
                    return new EditOutcome.End(new InputResult.RuleTitle(_text.ToString()));
                }
            }
            else if (pane.LowerRuleItemAt(click.X, click.Y) is { } ruleItem)
            {
                // The lower rule's jobs group (2026-11-23, the user's ask; the processes' count since 2026-10-12, the update's marker since
                // 2026-11-04): a double-click hands the item to the screen, the draft back after, as the session's name above.
                _anchor = -1;
                if (hintClicks.Second(LowerRulePairKey(ruleItem), click.At))
                {
                    EndRow();
                    return new EditOutcome.End(new InputResult.LowerRuleItem(ruleItem, _text.ToString()));
                }
            }
            else if (pane.PictureAt(click.X, click.Y) is int picture)
            {
                // A picture in the transcript (later on 2026-09-24, the user's ask): a double-click
                // opens it in the image editor; the draft is untouched. One on the strip is highlighted
                // at the first click too (2026-09-28, SelectPicture), so a double-click highlights and opens.
                _anchor = -1;
                if (pane.TryHitStrip(click.X, click.Y, out _))
                {
                    _line.SelectPicture?.Invoke(picture);
                }

                if (hintClicks.Second(PicturePairKey(picture), click.At))
                {
                    _line.OpenPicture?.Invoke(picture);
                }
            }
            else if (click.Opener && pane.TryHitLink(click.X, click.Y, out string target) && TryOpenLink(target) is { } browse)
            {
                // A link chord-clicked (2026-11-01, clickable links and paths), ahead of the fold toggle so one in a run's summary opens
                // rather than folds: a web address opened at once, the draft untouched; a path ends the read for /tree, the draft back after.
                _anchor = -1;
                hintClicks.Reset();
                if (browse.Length > 0)
                {
                    EndRow();
                    return new EditOutcome.End(new InputResult.BrowsePath(browse, _text.ToString()));
                }
            }
            else if (_line.CopyCode is { } copyCode && pane.TryHitCopyGlyph(click.X, click.Y, out string code, out bool codeRow))
            {
                // A code block's ⧉ (2026-11-01, copy a code block), ahead of the fold toggle: the block copied, the draft untouched; a
                // /shell doctor row's ⧉ the same way (2026-12-01), and the value after it (2026-12-24, the user's ask).
                _anchor = -1;
                hintClicks.Reset();
                copyCode(code, codeRow);
            }
            else if (pane.TryHitRowAction(click.X, click.Y, out string rowLine))
            {
                // The doctor's + note (2026-12-03, plan reactive-taco item #2): one click ends the chat line's read with its /shell isolation folders
                // line, run as a typed command, the draft back after; in any other read (a pane's edit) the click is spent. Since 2026-12-03
                // its 🗑️ line answers /shell isolation purge the same way (it asks first).
                _anchor = -1;
                hintClicks.Reset();
                if (_o.Shortcuts && !_o.Live && ReferenceEquals(this, _line._chat))
                {
                    EndRow();
                    return new EditOutcome.End(new InputResult.RunLine(rowLine, _text.ToString()));
                }
            }
            else
            {
                // A tool run's summary in the transcript (2026-09-22): one click unfolds
                // or folds it; the draft is untouched. Any other row ends a pair.
                pane.TryToggleToolGroupAt(click.X, click.Y);
                hintClicks.Reset();
                _anchor = -1;
            }

            return EditOutcome.Handled;
        }

        /// <summary>
        /// A link's chord-click (2026-11-01): a web address handed to <see cref="InputLine.OpenLink"/> (<c>""</c>, the click spent), a
        /// path's full form while this is the chat line's own read with its shortcuts (the screen browses it), <c>""</c> for a path in
        /// any other read (the click spent, the read open), null with no opener (the click goes on as a plain one would).
        /// </summary>
        private string? TryOpenLink(string target)
        {
            if (LinkText.IsPath(target))
            {
                return _o.Shortcuts && !_o.Live && ReferenceEquals(this, _line._chat) ? LinkText.PathOf(target) : "";
            }

            if (_line.OpenLink is not { } open)
            {
                return null;
            }

            open(target);
            return "";
        }

        private void Replace(string value)
        {
            _text.Clear().Append(value);
            _cursor = _text.Length;
            _anchor = -1;
            Redraw();
        }

        // The anchor for a Shift+move: where the cursor is now unless a selection already has one.
        private int Anchor() => _anchor = _anchor < 0 ? _cursor : _anchor;

        // The selection copied, kept; a failure says so (false). A masked draft never reaches the clipboard.
        private bool CopySelection()
        {
            int start = Math.Min(Math.Min(_anchor, _cursor), _text.Length);
            int end = Math.Min(Math.Max(_anchor, _cursor), _text.Length);
            string copied = _line._pastes.Expand(_text.ToString(start, end - start));
            if (_o.Mask || _line._copy is null || !_line._copy(copied))
            {
                _line._notices?.Notice(CopyFailedNotice);
                return false;
            }

            // The copy says so on the hint row a moment (2026-10-04, the UI review: it was silent).
            _line._pane.Flash(CopiedFlash(copied.Length));
            return true;
        }

        // The selected stretch removed, the cursor at its start; nothing without a selection.
        private void DeleteSelection()
        {
            if (HasSelection)
            {
                // Both ends held to the text: a selection can never reach past it, and a removal
                // that could must not take the read down.
                int start = Math.Min(Math.Min(_anchor, _cursor), _text.Length);
                int end = Math.Min(Math.Max(_anchor, _cursor), _text.Length);
                _text.Remove(start, end - start);
                _cursor = start;
            }

            _anchor = -1;
        }

        // A click on the open completion list (2026-10-14, the user's ask: it took no click, the draft's paste or nothing): a left one on a
        // match is the arrows' move, a second on the same match within the interval its pick (Enter's), as a menu's rows are; one on the
        // more row pages (MenuPane.MoreStep); the truncated note, a right click (no paste over the list) and anything else are nothing.
        // Idle and under a reply alike: ahead of the live read's decline.
        private EditOutcome ClickList(MentionList open, int row, InputEvent.Click click)
        {
            var hintClicks = _line._hintClicks;
            _anchor = -1;
            if (click.Button == MouseButton.Left && row < _listShown)
            {
                if (_line._pane.DropsStaleClick(click, row, hintClicks))
                {
                    return EditOutcome.Handled;
                }

                int index = open.First + row;
                _list = open with { Cursor = index };
                ShowList();
                if (hintClicks.Second(ListPairKey(index), click.At))
                {
                    ApplyMention(_list);
                }

                return EditOutcome.Handled;
            }

            hintClicks.Reset();
            if (click.Button == MouseButton.Left && row == _listShown && MenuPane.MoreStep(click.X, MenuPane.NoPointer, open.First, _listShown, open.Matches.Count) is int page)
            {
                _list = open.Step(page * Math.Max(1, _listShown));
                ShowList();
            }

            return EditOutcome.Handled;
        }

        // The line's own paste (a right click, Ctrl+V, Alt+V): the picture on the clipboard first,
        // on the chat line only; else its text through the paste rule; nothing when it holds neither.
        private async Task PasteFromClipboardAsync()
        {
            if (_o.Multiline && _line._clipboardImage?.Invoke() is { } picture)
            {
                await InsertClipboardImageAsync(picture).ConfigureAwait(false);
            }
            else if (_line._clipboard?.Invoke() is { } clip)
            {
                await InsertPasteAsync(clip).ConfigureAwait(false);
            }
        }

        // A picture off the clipboard becomes one image token at the cursor, read like a dropped
        // file (off the thread, the hint row busy) and numbered with them; one that cannot be
        // attached is one notice and nothing on the line — there is no path to leave behind.
        private Task InsertClipboardImageAsync(byte[] picture) =>
            InsertImageAsync(null, picture, ImageFile.ClipboardName(_line._pastes.ImageCount + 1));

        // One picture as one image token at the cursor, read off the thread with the hint row busy: a file as a dropped
        // one is read and kept by its path, else bytes as a clipboard picture's are, kept beside it (later still on
        // 2026-09-24: generate_image's input at full size). One that cannot be attached is one notice and nothing on the
        // line. The clipboard's picture and a picture dragged off the screen (2026-09-28) share it.
        private async Task InsertImageAsync(string? path, byte[] bytes, string name)
        {
            if (RefusesAttachment())
            {
                return;
            }

            var pastes = _line._pastes;
            string? error = null;
            ImageAttachment? image;
            using (_line._pane.BeginBusy(ReadingImage))
            {
                image = await Task.Run(() => path is not null ? ImageFile.Load(path, out error) : ImageFile.Load(bytes, name, out error)).ConfigureAwait(false);
            }

            if (image is null)
            {
                if (error is not null)
                {
                    _line._notices?.Notice(error);
                }

                return;
            }

            Insert((path is not null ? pastes.AddImage(image, sourcePath: path) : pastes.AddImage(image, original: bytes)).ToString());
        }

        // The left button let go (2026-09-28): a picture dragged off the strip or the transcript and let go on the input
        // rows lands at the cursor as if its file had been dropped on the window (or, with no file, as a clipboard
        // picture); let go anywhere else, or with no drag under way, it is nothing. The drag ends either way.
        private async ValueTask<EditOutcome> DropAsync(InputEvent.Release release)
        {
            int id = _pressedPicture;
            bool dragging = _draggingPicture;
            EndPictureDrag();
            if (!dragging || !_line._pane.TryHitInput(release.X, release.Y, out _) || _line.PictureFile?.Invoke(id) is not { } picture)
            {
                return EditOutcome.Handled;
            }

            // The press that started the drag was a first click on the picture: a drop is no half of a double-click.
            _line._hintClicks.Reset();
            await InsertImageAsync(picture.Path, picture.Bytes, picture.Name).ConfigureAwait(false);
            return EditOutcome.Handled;
        }

        // A picture's drag over: the press forgotten and the hint row given back.
        private void EndPictureDrag()
        {
            _pressedPicture = -1;
            if (_draggingPicture)
            {
                _draggingPicture = false;
                _line._pane.SetDragHint(null);
            }
        }

        // What a paste becomes on the line, in place of the selection: the chat line keeps the
        // block's line breaks, holds a long block behind a token and reads a dropped image file
        // into one; a field takes one paragraph.
        private async Task InsertPasteAsync(string pasted)
        {
            if (_o.RefuseAttachment is not null && ImageFile.TryPastedPaths(PasteText.Normalize(pasted), out _, _line.DocumentLoader is not null) && RefusesAttachment())
            {
                return;
            }

            string inserted = await _line.PasteBlockAsync(pasted, _o.Multiline, command: _text.ToString().TrimStart().StartsWith('/')).ConfigureAwait(false);
            if (inserted.Length > 0)
            {
                Insert(inserted);
            }
        }

        // A line that takes no picture or PDF (2027-01-01, a phone message edited in /queue: its attachments have numbers of their own): the
        // reader says so, and nothing lands on the row.
        private bool RefusesAttachment()
        {
            if (_o.RefuseAttachment is not { } refuse)
            {
                return false;
            }

            refuse();
            Redraw();
            return true;
        }

        // Typed-in-one-go text at the cursor, in place of the selection.
        private void Insert(string inserted)
        {
            DeleteSelection();
            _text.Insert(_cursor, inserted);
            _cursor += inserted.Length;
            Redraw();
        }

        // A click's index comes from the drawn (display) rows; the draft's index is behind the labels.
        private int DraftIndex(int displayIndex) => Math.Clamp(_line._pastes.ToDraftIndex(_text.ToString(), displayIndex), 0, _text.Length);

        // The word a double-click at display element `under` takes (2026-09-30, DraftWords): a masked value whole, its
        // words' edges never shown.
        private (int Start, int End) WordUnder(string draft, int under) =>
            _o.Mask ? (0, draft.Length) : DraftWords.At(draft, _line._pastes.ToDraftElement(draft, under));

        // The list follows the draft: the word under the cursor — a command at the start, its
        // argument after it, else an @word — is looked up when it changes, and the list goes
        // when there is none (or nothing matches, or ESC dismissed this very word).
        private void RefreshList()
        {
            if (!_completing && !_commanding && !_arguing && !_hashing && !_dollaring && !_percenting && !_careting && !_starring)
            {
                return;
            }

            // Where the word under the cursor stands and its list, through the router the Web UI's dropdown asks too (later on 2026-10-14):
            // a command at the start, its argument after it, else a mention; an argument source narrows itself and may answer paths.
            string draft = _text.ToString();
            if (CompletionQuery.Route(draft, _cursor, Lists, _line.PathArgument) is not { } route)
            {
                // The dismissal stands: the cursor may come back over the same word.
                CloseList();
                return;
            }

            var (start, end, query) = (route.Start, route.End, route.Query);
            if (_dismissed is { } gone && gone.Start == start && gone.Query == query)
            {
                CloseList();
                return;
            }

            _dismissed = null;
            if (_list is { } open && open.Start == start && open.Query == query)
            {
                _list = open with { End = end };
                return;
            }

            if (CompletionQuery.Fetch(route, Sources) is not { } answer)
            {
                CloseList();
                return;
            }

            _list = new MentionList(start, end, query, answer.Matches, answer.Truncated, 0, 0) { Notes = answer.Notes, Prefix = answer.Prefix };
            ShowList();
        }

        /// <summary>The lists this line completes, as its options and sources say.</summary>
        private CompletionLists Lists => new(_commanding, _arguing, _completing, _hashing, _dollaring, _percenting, _careting, _starring);

        /// <summary>The line's sources; a list switched off is never asked, so a missing one is never read.</summary>
        private CompletionSources Sources => new(
            () => _line._commands!(),
            (command, typed) => _line._arguments!(command, typed),
            () => _line._skills!(),
            () => _line._tools!(),
            () => _line._connections!(),
            () => _line._workflows!(),
            () => _line._shares!(),
            typed => _line._mentions!(typed));

        private void ShowList()
        {
            var pane = _line._pane;
            int height = pane.Profile.Height > 0 ? pane.LayoutHeight : MenuPane.DefaultHeight;   // less the toolbar's row (2026-09-21)
            int capacity = Math.Min(MentionCompleter.MaxRows, ScreenPane.MaxOverlayRows(height, pane.InputRows));
            _listShown = MentionCompleter.View(_list!, capacity).Shown;
            if (_list!.IsWordList)
            {
                // A command or skill row is cut at the edge with an ellipsis, never wrapped.
                var (fitted, at) = MentionCompleter.WordRows(_list, capacity);
                _list = _list with { First = at };
                pane.ShowOverlay(new Rows(fitted), MentionCompleter.Hint, input: true, aim: ListAim(_list));
                return;
            }

            var (rows, first) = MentionCompleter.Rows(_list, capacity);
            _list = _list with { First = first };
            // One row per match whatever its length (FittedMarkup, 2026-10-14, as the menus' rows): a path with a space wrapped onto a second
            // row before, and a click on the list then landed a row off.
            int cursorRow = _list.Cursor - first;
            pane.ShowOverlay(new Rows(rows.Select((r, i) => new FittedMarkup(r, i == cursorRow ? Theme.MenuHighlight : (Style?)null))), MentionCompleter.Hint, input: true, aim: ListAim(_list));
        }

        // What the list has on show (2026-11-07): each match in view, across the window.
        private OverlayAim ListAim(MentionList list)
        {
            int width = Math.Max(1, _line._pane.Profile.Width);
            var targets = new List<OverlayTarget>(_listShown);
            for (int i = 0; i < _listShown; i++)
            {
                int index = list.First + i;
                targets.Add(new OverlayTarget(i, 0, width - 1, list.Matches[index], index == list.Cursor));
            }

            return new OverlayAim(list.Prefix, targets);
        }

        // The highlighted word in place of the typed one — a command or a skill name with a space
        // after it, a path as @path (@"my path" with a blank in it, 2026-12-29), a skill mention as #name; the redraw then closes the list (a word and a space, a file,
        // or a folder under folder-apply) or re-lists the folder (folder-remain). A command applied
        // as /skill lands the cursor on its argument, so the skill list opens on the same redraw.
        private void ApplyMention(MentionList open)
        {
            string pick = open.Matches[open.Cursor];
            // A folder ends in '/', or in '\' on /cwd's list of any drive's folders (2026-10-05).
            bool remain = !open.IsWordList && (pick.EndsWith('/') || pick.EndsWith('\\')) && _o.Mentions == MentionFolderAction.Remain;
            (string replaced, int at) = MentionCompleter.Apply(_text.ToString(), open.Start, open.End, MentionCompleter.Written(open.Prefix, pick), !remain && MentionCompleter.TakesSpace(pick, open.IsWordList));
            _text.Clear().Append(replaced);
            _cursor = at;
            _anchor = -1;
            _dismissed = null;
            Redraw();
        }

        /// <summary>
        /// Option alone with b or f on a Mac (2026-11-02, the Mac pass): what Terminal.app's built-in key map sends for Option+←/→ (ESC b,
        /// ESC f), readline's meta-b and meta-f. The lower-case letter only, so Option+Shift+B (ESC B) stays out, as do Ctrl and every
        /// other OS (Option is a Mac's word key, Ctrl elsewhere).
        /// </summary>
        internal static bool IsMetaWordKey(ConsoleKeyInfo k, char letter) =>
            OperatingSystem.IsMacOS()
            && k.KeyChar == letter
            && (k.Modifiers & (ConsoleModifiers.Alt | ConsoleModifiers.Control | ConsoleModifiers.Shift)) == ConsoleModifiers.Alt;
    }
}

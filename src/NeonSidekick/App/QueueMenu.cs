using System.Globalization;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// The <c>/queue</c> screen (2026-09-18): one row per message waiting in the <see cref="MessageQueue"/>
/// (its number, then its label — a paste as <c>[📋 +N lines]</c>), Enter or a double-click removes the highlighted one and shows the
/// list again (Delete too since 2026-10-16, the user's ask, <see cref="MenuPage.Removes"/>: the same question, the same stale-row check), the <see cref="ClearAllButton"/> on the title row (a click, or <see cref="QueueClearAllKey"/>;
/// 2026-09-21, the user's ask, the folder pane's collapse-all shape) drops every one and closes
/// with the transcript's dropped notice — what <c>/queue clear</c> prints —, ESC / Ctrl+C / the <c>×</c> back out. A list in the bottom pane (<see cref="MenuPane"/>,
/// the removal notice on its status line above the re-shown rows), the <see cref="MemoryMenu"/>
/// shape — with no prompt fallback: a message is queued only from the pane's mid-turn line hook, so
/// a console without the pane never holds one and <c>/queue</c> there prints <see cref="EmptyNotice"/>.
/// Opens mid-turn on the watcher task (a <c>Pane</c>-class command) and at the idle line over a held
/// queue; the rows are a snapshot and the removal checks the text, so a row the loop sent meanwhile
/// is not taken for another.
/// <para>The <see cref="SendButton"/> (2026-10-05, the user's ask) sends the front message now, while the queue is held (<c>Queue
/// cancel mode</c> <c>hold</c>, after a cancelled reply) and the pane is at the idle line: the pane closes and the line comes back
/// to the caller, which leaves it for the idle loop ahead of the hold (<c>ChatScreen.Pend</c>) — as if the user had sent it, so
/// hold's own rule follows: its reply's normal end releases the hold and the rest drains, a cancel holds it again. Not offered
/// under a reply (nothing can start a turn until it ends, and a normal end releases the hold anyway) nor over a queue that
/// drains by itself.</para>
/// <para>Under <c>Queue mode</c> <c>manual</c> (2026-10-09, the user's ask) the send is always offered, under a reply too: nothing
/// leaves that queue by itself, so each press sends the front message and the next waits for the next press. Under a reply the
/// line waits for the idle loop, which sends it first once the reply ends. The caller says when (<c>canSend</c>).</para>
/// <para>The two mode buttons (2026-10-13, the user's ask, with the toolbar's ⏳): <see cref="ModeButton"/> steps <c>Queue mode</c> and
/// <see cref="CancelButton"/> <c>Queue cancel mode</c> to the next word (wrapping), saved with the rows' own notice on the status line,
/// and the list shows again; on the empty queue too, whose pane is a one-row list carrying them (Memory's empty page).</para>
/// <para>Since 2027-01-01 (the user's asks) <c>e</c>, or ✎ edit, puts the highlighted message on the input row and saves it in its place
/// (<see cref="Edited"/>), and Shift+↑/↓ move it (<see cref="MenuPage.Moves"/>): the order of the rows is the order they are sent in. No Alt keys: the
/// user wants this pane simple. A reply's end waits for the pane, so nothing goes out half edited.</para>
/// </summary>
internal sealed class QueueMenu
{
    // The label and the key hints: the pane shows the label as its title and the keys in its hint row. Pinned.
    public const string Title = ChatScreen.QueueToolGlyph + " Queue";
    public const string Keys = "Enter = remove · Shift+↑/↓ = move · e = edit · m = mode · c = cancel mode · x = clear all · Esc = close";   // close since 2026-10-07: the pane's top level; m 2026-10-13; c and x 2026-11-23, the move and e 2027-01-01, the user's asks

    /// <summary>The key hints with the <see cref="SendButton"/> on the title row (2026-10-05). Pinned.</summary>
    public const string KeysWithSend = "Enter = remove · Shift+↑/↓ = move · e = edit · s = send · m = mode · c = cancel mode · x = clear all · Esc = close";   // c and x 2026-11-23, the move and e 2027-01-01, the user's asks

    /// <summary>The key hints over the empty queue (2026-10-13): the mode buttons alone. Pinned.</summary>
    public const string EmptyKeys = "m = mode · c = cancel mode · Esc = close";   // c 2026-11-23, the user's ask

    /// <summary>
    /// The key hints over the empty queue while a line ➤ send took off it waits for the reply's end (2026-12-14, review #1 of the series over
    /// 906496a9^..ce6dae73): the clear-all button stays to drop it. Pinned.
    /// </summary>
    public const string EmptyKeysWithClear = "m = mode · c = cancel mode · x = clear all · Esc = close";

    /// <summary>The empty list's row (2026-12-20: a sentence, as every pane's; <see cref="EmptyNotice"/> is the printed line). Pinned.</summary>
    public const string EmptyRow = "Nothing is queued.";

    public const string EmptyNotice = "(" + NoticeGlyphs.Queue + "nothing queued)";   // the hourglass since 2026-09-22

    /// <summary>The empty queue's row while sent lines wait for the reply's end (2026-12-14, review #1): <c>(⏳nothing queued; 1 sent message waits for the reply's end)</c>. Pinned.</summary>
    public static string SentWaitingNotice(int count) =>
        "(" + NoticeGlyphs.Queue + "nothing queued; " + count.ToString(CultureInfo.InvariantCulture)
        + (count == 1 ? " sent message waits" : " sent messages wait") + " for the reply's end)";

    /// <summary>The one button on the title row (2026-09-21), drawn as a dim tab: every queued message dropped.</summary>
    public const string ClearAllButton = "⊠ clear all";

    /// <summary>The key that is the button, in the other panes that share it (<c>/prompts</c>, <c>/browser links</c>, <c>/youtube list</c>, a skill's revert page).</summary>
    public const char ClearAllKey = 'c';

    /// <summary>
    /// The queue's own key for the button (2026-11-23, the user's ask): <c>x</c>, after the ⊠, since <c>c</c> is the cancel mode's here. The
    /// other panes keep <see cref="ClearAllKey"/>: they have no cancel mode.
    /// </summary>
    public const char QueueClearAllKey = 'x';

    /// <summary>The button that sends the front message now (2026-10-05), first on the title row while the queue is held at the idle line, and always under <c>Queue mode</c> <c>manual</c> (2026-10-09).</summary>
    public const string SendButton = "➤ send";

    /// <summary>The key that is the send button.</summary>
    public const char SendKey = 's';

    /// <summary>The key of the edit button (2027-01-01, the user's ask; <see cref="Prompts.SavedPromptText.EditButton"/>, as <c>/prompts</c> has it).</summary>
    public const char EditKey = 'e';

    /// <summary>The hint while a message is edited (2027-01-01): Ctrl+Enter alone, which a Mac's terminal sends too. Pinned.</summary>
    public const string EditKeys = "Enter = save · Ctrl+Enter = new line · Esc = back";

    /// <summary>A picture or PDF pasted or dropped while a phone message is edited (2027-01-01). Pinned.</summary>
    public const string NoAttachments = "Nothing can be attached to a message from the phone here: what it came with stays.";

    /// <summary>The edit where there is no input row to type on (2027-01-01). Pinned.</summary>
    public const string NeedsInput = "Editing a message needs the input row.";

    /// <summary>An edit saved after its message left the queue (2027-01-01): the page's <i>Send now</i>, or a <c>/botchat</c>, took it meanwhile. Pinned.</summary>
    public const string AlreadySent = "That message had already left the queue. Your edit is in the input history (↑).";

    /// <summary>The key of the Queue mode button (2026-10-13).</summary>
    public const char ModeKey = 'm';

    /// <summary>The key of the Queue cancel mode button (2026-10-13; <c>c</c> for cancel since 2026-11-23, the user's ask, <c>k</c> until then).</summary>
    public const char CancelKey = 'c';

    /// <summary>The Queue mode button (2026-10-13, the user's ask): the word in force, <c>mode: automatic</c>; a press steps to the next. Pinned.</summary>
    public static string ModeButton(Queueing mode) => "mode: " + QueueMode.Name(mode);

    /// <summary>The Queue cancel mode button (2026-10-13, the user's ask): the word in force, <c>cancel: empty</c>; a press steps to the next. Pinned.</summary>
    public static string CancelButton(QueueCancel mode) => "cancel: " + QueueCancelMode.Name(mode);

    /// <summary>The Queue mode after <paramref name="mode"/> in <see cref="QueueMode.Names"/>' order, the last wrapping to the first. Pure.</summary>
    public static Queueing NextMode(Queueing mode)
    {
        int at = Array.IndexOf(QueueMode.Names, QueueMode.Name(mode));
        QueueMode.TryParse(QueueMode.Names[(at + 1) % QueueMode.Names.Length], out var next);
        return next;
    }

    /// <summary>The Queue cancel mode after <paramref name="mode"/> in <see cref="QueueCancelMode.Names"/>' order, the last wrapping to the first. Pure.</summary>
    public static QueueCancel NextCancel(QueueCancel mode)
    {
        int at = Array.IndexOf(QueueCancelMode.Names, QueueCancelMode.Name(mode));
        QueueCancelMode.TryParse(QueueCancelMode.Names[(at + 1) % QueueCancelMode.Names.Length], out var next);
        return next;
    }

    /// <summary>
    /// The title row's buttons: send while it is offered, edit (2027-01-01), the two mode buttons while <paramref name="modes"/> names them (2026-10-13),
    /// then clear all; over the <paramref name="empty"/> queue neither edit nor clear all. Without <paramref name="edit"/>, clear all alone (a sent line waiting over the empty queue).
    /// </summary>
    public static IReadOnlyList<MenuButton> Buttons(bool send, (Queueing Mode, QueueCancel Cancel)? modes, bool empty = false, bool edit = true) =>
    [
        .. send ? new[] { new MenuButton(SendButton, SendKey) } : [],
        .. empty || !edit ? [] : new[] { new MenuButton(Prompts.SavedPromptText.EditButton, EditKey) },
        .. modes is { } m ? new[] { new MenuButton(ModeButton(m.Mode), ModeKey), new MenuButton(CancelButton(m.Cancel), CancelKey) } : [],
        .. empty ? [] : new[] { new MenuButton(ClearAllButton, QueueClearAllKey) },
    ];

    private readonly MessageQueue _queue;
    private readonly INoticeSink _transcript;
    private readonly MenuPane _pane;
    private readonly Func<Queueing>? _queueMode;
    private readonly Func<Queueing, bool>? _setQueueMode;
    private readonly Func<QueueCancel>? _cancelMode;
    private readonly Func<QueueCancel, bool>? _setCancelMode;
    private readonly Func<int>? _dropSent;
    private readonly Func<int>? _sentWaiting;
    private readonly Func<SubmittedLine, string?>? _refusal;
    private readonly InputLine? _input;
    private readonly Func<SubmittedLine, bool>? _isCommand;

    /// <param name="transcript">Where the lines outside the pane go: the screen's deferring sink, since the list may open while a reply runs.</param>
    /// <param name="pane">The menu host in the bottom pane.</param>
    /// <param name="queueMode">The saved Queue mode (2026-10-13): with the three others, the mode buttons on the title row; null, none.</param>
    /// <param name="setQueueMode">Sets Queue mode, saving and saying so (<see cref="SettingsMenu.SetQueueMode"/>).</param>
    /// <param name="cancelMode">The saved Queue cancel mode.</param>
    /// <param name="setCancelMode">Sets Queue cancel mode, saving and saying so (<see cref="SettingsMenu.SetQueueCancelMode"/>).</param>
    /// <param name="dropSent">
    /// Drops the lines a send took off the queue and left for the idle line, returning how many (2026-12-14, the user's ask): the clear-all
    /// button drops them with the queued ones. Null, none.
    /// </param>
    /// <param name="sentWaiting">
    /// How many such lines wait now (2026-12-14, review #1 of the series over 906496a9^..ce6dae73): over the empty queue the clear-all button
    /// stays while any do, with <see cref="SentWaitingNotice"/> as its row. Null, none.
    /// </param>
    /// <param name="refusal">
    /// Why the send would refuse the front message now, or null (2026-12-15, review #4 of the series over 3135cec9^..cf93067a): asked before
    /// <see cref="SendButton"/> takes it off the queue, so a refused message stays queued and the reason closes the pane as an error; until then
    /// it left the queue and the send dropped it. Null, never refused.
    /// </param>
    /// <param name="input">The input row a message is edited on (2027-01-01); null, the edit says it needs one.</param>
    /// <param name="isCommand">Whether a line's words read as a command (2027-01-01), for <see cref="Edited"/>; null, none do.</param>
    public QueueMenu(MessageQueue queue, INoticeSink transcript, MenuPane pane, Func<Queueing>? queueMode = null, Func<Queueing, bool>? setQueueMode = null, Func<QueueCancel>? cancelMode = null, Func<QueueCancel, bool>? setCancelMode = null, Func<int>? dropSent = null, Func<int>? sentWaiting = null, Func<SubmittedLine, string?>? refusal = null, InputLine? input = null, Func<SubmittedLine, bool>? isCommand = null)
    {
        _queue = queue ?? throw new ArgumentNullException(nameof(queue));
        _transcript = transcript ?? throw new ArgumentNullException(nameof(transcript));
        _pane = pane ?? throw new ArgumentNullException(nameof(pane));
        _queueMode = queueMode;
        _setQueueMode = setQueueMode;
        _cancelMode = cancelMode;
        _setCancelMode = setCancelMode;
        _dropSent = dropSent;
        _sentWaiting = sentWaiting;
        _refusal = refusal;
        _input = input;
        _isCommand = isCommand;
    }

    /// <summary>The two modes in force while the buttons are wired, else null (2026-10-13).</summary>
    private (Queueing Mode, QueueCancel Cancel)? Modes =>
        _queueMode is { } mode && _setQueueMode is not null && _cancelMode is { } cancel && _setCancelMode is not null ? (mode(), cancel()) : null;

    /// <summary>A mode button pressed (2026-10-13): the setting stepped to its next word, the rows' own notice said. False for another button.</summary>
    private bool PressMode(MenuButton button)
    {
        if (button.Key == ModeKey && _queueMode is { } mode && _setQueueMode is { } setMode)
        {
            setMode(NextMode(mode()));
            return true;
        }

        if (button.Key == CancelKey && _cancelMode is { } cancel && _setCancelMode is { } setCancel)
        {
            setCancel(NextCancel(cancel()));
            return true;
        }

        return false;
    }

    /// <summary>Where a notice goes: the pane's status line while the list is open there, else the transcript.</summary>
    private INoticeSink Sink => _pane.IsOpen ? _pane : _transcript;

    // ── Pinned statics ──────────────────────────────────────────────────────

    public static string RemovedNotice(string text) => $"({NoticeGlyphs.Queue}removed: {text})";

    /// <summary>The question before a message's removal (2026-10-07, every list's remove asks): <c>⏳ Remove "fix the tests" from the queue?</c> Pinned.</summary>
    public static string RemovePrompt(string text) => $"{NoticeGlyphs.Queue}Remove \"{text}\" from the queue?";

    /// <summary>
    /// The footer under the list for the message at <paramref name="index"/> of <paramref name="count"/> (2026-10-07, the user's ask:
    /// the row cut a long message at the edge): its whole label, then <c>2 of 5 · 1 picture</c>. Pinned.
    /// </summary>
    public static MenuFooter Footer(QueuedMessage entry, int index, int count)
    {
        ArgumentNullException.ThrowIfNull(entry);
        string place = (index + 1).ToString(CultureInfo.InvariantCulture) + " of " + count.ToString(CultureInfo.InvariantCulture);
        int pictures = entry.Line.Images.Count;
        return new MenuFooter(entry.Label, pictures == 0 ? place : place + " · " + pictures.ToString(CultureInfo.InvariantCulture) + (pictures == 1 ? " picture" : " pictures"));
    }

    /// <summary>
    /// <paramref name="was"/> with what was typed over it (2027-01-01, the user's ask). A phone message keeps its page and its attachments
    /// (<see cref="SubmittedLine.WithTyped"/>), its words as text, since its draft never went through the PC's pastes. A message stays one: edited to
    /// read as a command it is sent as text. A command that waits stays a command, and runs as edited.
    /// </summary>
    public static SubmittedLine Edited(SubmittedLine was, SubmittedLine typed, Func<SubmittedLine, bool>? isCommand)
    {
        ArgumentNullException.ThrowIfNull(was);
        ArgumentNullException.ThrowIfNull(typed);
        var line = was.FromWeb ? was.WithTyped(typed.Text) : was with { Draft = typed.Draft, Text = typed.Text, Images = typed.Images, Label = typed.Label };
        bool message = was.AsText || isCommand?.Invoke(was) != true;
        return message && isCommand?.Invoke(line) == true ? line with { AsText = true } : line;
    }

    /// <summary>One menu row as markup: the position (1-based) dimmed, two spaces, the text escaped; the pane cuts it at the edge.</summary>
    public static string RowMarkup(int index, string text) =>
        Theme.DimMarkup((index + 1).ToString(CultureInfo.InvariantCulture)) + "  " + Markup.Escape(text);

    // ── Screen ──────────────────────────────────────────────────────────────

    /// <summary>
    /// The pane, until it closes. <paramref name="canSend"/>, asked at each showing of the list, offers the <see cref="SendButton"/>
    /// while it says so (the idle line's while the queue is held, and under <c>Queue mode</c> <c>manual</c> anywhere, 2026-10-09);
    /// its press takes the front message off the queue and returns its line for the caller to send. Null otherwise.
    /// </summary>
    public async Task<SubmittedLine?> ShowAsync(CancellationToken cancellationToken, Func<bool>? canSend = null)
    {
        var entries = _queue.Snapshot();
        if (!_pane.Enabled)
        {
            _transcript.Notice(EmptyNotice);
            return null;
        }

        if (entries.Count == 0)
        {
            // The pane opens on the empty queue too (2026-10-07, the consistency pass), with the mode buttons since 2026-10-13.
            if (Modes is null)
            {
                await _pane.ShowEmptyAsync(Title, EmptyRow, cancellationToken).ConfigureAwait(false);
                return null;
            }

            return await ShowEmptyAsync(cancellationToken, canSend).ConfigureAwait(false);
        }

        // What ends the visit is said after the pane has closed, so it lands in the transcript
        // rather than on a status line the close forgets.
        string? closingNotice = null;
        string? closingError = null;
        int cursor = 0;
        try
        {
            while (true)
            {
                bool send = canSend?.Invoke() == true;
                var buttons = Buttons(send, Modes);
                var shownEntries = entries;
                var page = new MenuPage(Title, entries.Select((entry, i) => RowMarkup(i, entry.Label)).ToList(), send ? KeysWithSend : Keys)
                {
                    Buttons = buttons,
                    Footer = (_, row) => row < shownEntries.Count ? Footer(shownEntries[row], row, shownEntries.Count) : null,   // the whole message (2026-10-07)
                    Moves = true,   // the order they are sent in (2027-01-01, the user's ask); Delete is Enter's removal below (2026-10-16), its pick carrying no button
                };
                var picked = await _pane.PickAsync(page, cursor, cancellationToken).ConfigureAwait(false);
                if (picked is not { Row: var row })
                {
                    return null;
                }

                if (picked.Value.Button >= 0 && PressMode(buttons[picked.Value.Button]))
                {
                    // A mode button (2026-10-13): saved and said; the list again from a fresh snapshot, the cursor kept.
                    entries = _queue.Snapshot();
                    if (entries.Count == 0)
                    {
                        return await ShowEmptyAsync(cancellationToken, canSend).ConfigureAwait(false);   // the loop took the last meanwhile
                    }

                    cursor = Math.Min(row, entries.Count - 1);
                    continue;
                }

                long id = entries[row].Id;   // never its place and words: photos sent without a word all read alike (2026-12-26, the last-10 review's #89)
                if (picked.Value.Move != 0 || (picked.Value.Button >= 0 && buttons[picked.Value.Button].Key == EditKey))
                {
                    // Moved silently, or edited in place (2027-01-01); the list again with the cursor on that message. One sent meanwhile is only gone.
                    bool lost = false;
                    if (picked.Value.Move != 0)
                    {
                        _queue.Move(id, picked.Value.Move);
                    }
                    else
                    {
                        lost = await EditAsync(page, row, entries[row], cancellationToken).ConfigureAwait(false);
                    }

                    entries = _queue.Snapshot();
                    if (entries.Count == 0)
                    {
                        closingNotice = lost ? AlreadySent : EmptyNotice;
                        return null;
                    }

                    int at = entries.ToList().FindIndex(m => m.Id == id);
                    cursor = at >= 0 ? at : Math.Min(row, entries.Count - 1);
                    continue;
                }

                if (picked.Value.Button >= 0 && buttons[picked.Value.Button].Title == SendButton)
                {
                    // Send: the front message off the queue and back to the caller (nothing queued by now is the empty notice); one the
                    // send would refuse stays queued, the reason said (2026-12-15).
                    if (_refusal is { } refusal && _queue.Snapshot() is [var front, ..] && refusal(front.Line) is { } refused)
                    {
                        closingError = refused;
                        return null;
                    }

                    if (_queue.TryDequeue(out var next))
                    {
                        return next.Line;
                    }

                    closingNotice = EmptyNotice;
                    return null;
                }

                if (picked.Value.Button >= 0)
                {
                    // The button: every message goes, the loop's own drop notice says how many
                    // (nothing queued by now — the loop took the last — is the empty notice).
                    int dropped = _queue.Clear(keepHold: true) + (_dropSent?.Invoke() ?? 0);   // /queue clear's: the page's held lines stay held; a sent one goes (2026-12-14)
                    closingNotice = dropped > 0 ? ChatScreen.QueueDroppedNotice(dropped) : EmptyNotice;
                    return null;
                }

                string label = entries[row].Label;
                var now = _queue.Snapshot();
                if (!now.Any(m => m.Id == id))
                {
                    // The loop sent it while the list was up: no question about a message already gone, the list re-shows.
                    entries = now;
                    if (entries.Count == 0)
                    {
                        closingNotice = EmptyNotice;
                        return null;
                    }

                    cursor = Math.Min(row, entries.Count - 1);
                    continue;
                }

                var question = new MenuPage(RemovePrompt(label), SettingsMenu.ConfirmRows, SettingsMenu.ConfirmKeys) { Hotkeys = SettingsMenu.ConfirmHotkeys };
                if (await _pane.PickAsync(question, 0, cancellationToken).ConfigureAwait(false) is not { Row: 1 })
                {
                    // Kept; the list re-shows from a fresh snapshot all the same, since the loop may have sent meanwhile.
                    Sink.Notice(ChatScreen.KeptNotice);
                }
                else if (_queue.Remove(id, out _))
                {
                    Sink.Notice(RemovedNotice(label));
                }

                entries = _queue.Snapshot();
                if (entries.Count == 0)
                {
                    closingNotice = EmptyNotice;
                    return null;
                }

                cursor = Math.Min(row, entries.Count - 1);
            }
        }
        finally
        {
            _pane.Close();
            if (closingNotice is not null)
            {
                _transcript.Notice(closingNotice);
            }

            if (closingError is not null)
            {
                _transcript.Error(closingError);
            }
        }
    }

    /// <summary>
    /// The message edited on the input row under the list (2027-01-01, the user's ask), saved in its place. True when it had left the queue by then: said,
    /// and what was typed kept in the input history, in memory alone as a cleared draft is.
    /// </summary>
    private async Task<bool> EditAsync(MenuPage page, int row, QueuedMessage entry, CancellationToken cancellationToken)
    {
        if (_input is null)
        {
            _pane.Error(NeedsInput);
            return false;
        }

        // A phone message's words never went through the PC's pastes, so a private-use character in them is a character here, no token.
        string initial = entry.Line.FromWeb ? _input.Pastes.Literals(entry.Line.Draft) : entry.Line.Draft;
        string? noAttachments = entry.Line.FromWeb ? NoAttachments : null;
        if (await _pane.EditMessageAsync(page with { Hint = EditKeys }, row, _input, initial, noAttachments, cancellationToken).ConfigureAwait(false) is not { } typed
            || typed.Draft == initial)
        {
            return false;
        }

        var line = Edited(entry.Line, typed, _isCommand);
        if (_queue.Replace(entry.Id, new QueuedMessage(line.Label.Trim(), line)))
        {
            return false;
        }

        _input.RememberDraft(typed.Draft);
        _pane.Notice(AlreadySent);
        return true;
    }

    /// <summary>
    /// The empty queue's pane with the mode buttons (2026-10-13): one dim <see cref="EmptyRow"/> row, Enter on it nothing, a mode
    /// button saved and the page again, until ESC. A message queued meanwhile (a reply's) turns it into the list.
    /// <para>Since 2026-12-14 (review #1 of the series over 906496a9^..ce6dae73): while a line ➤ send took off the queue waits for the reply's end
    /// the row says so (<see cref="SentWaitingNotice"/>) and the clear-all button stays, dropping it with the list's notice; it closes the pane.</para>
    /// </summary>
    private async Task<SubmittedLine?> ShowEmptyAsync(CancellationToken cancellationToken, Func<bool>? canSend)
    {
        string? closingNotice = null;
        try
        {
            while (_queue.Count == 0 && Modes is { } modes)
            {
                int waiting = _dropSent is null ? 0 : _sentWaiting?.Invoke() ?? 0;
                var buttons = Buttons(send: false, modes, empty: waiting == 0, edit: false);
                var page = new MenuPage(Title, [Theme.DimMarkup(waiting > 0 ? SentWaitingNotice(waiting) : EmptyRow)], waiting > 0 ? EmptyKeysWithClear : EmptyKeys)
                {
                    Buttons = buttons,
                    Placeholder = true,
                };
                var picked = await _pane.PickAsync(page, 0, cancellationToken).ConfigureAwait(false);
                if (picked is null)
                {
                    return null;
                }

                if (picked.Value.Button >= 0 && buttons[picked.Value.Button].Title == ClearAllButton)
                {
                    // The sent lines go (none by now: the reply ended and sent them while the pane was up, the empty notice), and anything queued meanwhile.
                    int dropped = _queue.Clear(keepHold: true) + (_dropSent?.Invoke() ?? 0);
                    closingNotice = dropped > 0 ? ChatScreen.QueueDroppedNotice(dropped) : EmptyNotice;
                    return null;
                }

                if (picked.Value.Button >= 0)
                {
                    PressMode(buttons[picked.Value.Button]);
                }
            }
        }
        finally
        {
            _pane.Close();
            if (closingNotice is not null)
            {
                _transcript.Notice(closingNotice);
            }
        }

        return await ShowAsync(cancellationToken, canSend).ConfigureAwait(false);
    }
}

using NeonSidekick.Files;
using NeonSidekick.Sessions;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// The sessions' rows and pages (2026-09-18, the bare <c>/sessions</c> screen until 2026-12-04, when the user folded its list into the
/// <c>/usage</c> pane as the Sessions tab, <c>ChatScreen.UsageSessions.cs</c>): the list's row (<see cref="RowMarkup"/>, the id, the last turn's
/// moment and the turn count dim, then the title, the conversation on screen marked), the box under it (<see cref="Footer"/>), the filter's
/// match, and the row page (<see cref="RowPageAsync"/>, <see cref="RowTitle"/>) the tab's Enter opens on the menu pane: <c>restore</c> hands
/// the id back to the screen, <c>rename</c> reads a new title in the pane's input slot (<see cref="MenuPane.EditAsync"/>), <c>export</c> asks
/// Markdown or HTML and writes the session into the working folder (2026-10-30, the user's ask; <c>/sessions export</c>'s writer), <c>purge</c>
/// removes the row after a yes/no confirmation kept under the row page. Without the pane the list prints as numbered lines
/// (<see cref="ListLines"/>).
/// <para>The rename box stands alone too (<see cref="RenameAsync"/>, 2026-09-28, the user's ask): a double-click on the
/// session's name at the upper rule's right edge, or the bare <c>/sessions title</c>, opens the <c>rename</c> row on its
/// own with the title in the slot — under a reply as at idle.</para>
/// </summary>
internal sealed class SessionsMenu
{
    // The key hints. Pinned.
    public const string Title = ChatScreen.SessionsToolGlyph + " Sessions";   // the glyph the toolbar wears for the pane too (later on 2026-09-21)
    public const string Keys = "Enter = open · " + MenuFilter.TypeAndCloseKeys;   // type to filter since 2026-10-07
    public const string RowKeys = SettingsMenu.PickKeys;

    /// <summary>The empty list's row (2026-12-20: a sentence, as every pane's; <see cref="EmptyNotice"/> is the printed line). Pinned.</summary>
    public const string EmptyRow = "No sessions yet.";

    public const string EmptyNotice = "(" + NoticeGlyphs.Session + "no sessions)";   // the balloon since 2026-09-22

    /// <summary>The dim note after the row of the conversation on screen.</summary>
    public const string CurrentNote = "this conversation";

    /// <summary><c>/sessions here</c>'s title (2026-11-21, feature idea #4), and the no-pane list's first line, so a short list is never taken for the whole store.</summary>
    public const string HereTitle = Title + " · " + SessionText.HereMark;

    /// <summary>The no-pane list's title, naming the folder (2026-11-22, the review's #119): <c>Sessions · C:\Repo\X</c>.</summary>
    public static string HereTitleFor(string? folder) => string.IsNullOrWhiteSpace(folder) ? HereTitle : Title + " · " + folder;

    public const string RestoreWord = "restore";
    public const string RenameWord = "rename";
    public const string ExportWord = "export";
    public const string PurgeWord = "purge";

    // The export's format page (2026-10-30). Pinned.
    public static readonly IReadOnlyList<string> FormatWords = [.. SessionExport.Kinds.Select(kind => kind.Row)];

    /// <summary>What a declined confirmation says on the status line: the transcript's word.</summary>
    public const string KeptNotice = ChatScreen.KeptNotice;

    /// <summary>The row page's rows, in order; the picked index is read against it.</summary>
    public static readonly IReadOnlyList<string> RowWords = [RestoreWord, RenameWord, ExportWord, PurgeWord];

    private readonly SessionStore _store;
    private readonly INoticeSink _transcript;
    private readonly MenuPane _pane;
    private readonly InputLine _input;
    private readonly Action<long> _purged;
    private readonly Func<long, SessionExportFormat, CancellationToken, Task<(string? Notice, string? Error)>> _export;

    /// <param name="store">The profile's store: the row page's rename and purge, the rename box's title.</param>
    /// <param name="transcript">Where the rename box's lines go: the screen's deferring sink, since it may open while a reply runs.</param>
    /// <param name="pane">The menu host in the bottom pane.</param>
    /// <param name="input">The line the rename is typed on, in the pane's slot.</param>
    /// <param name="purged">Told the id of every session purged here, so the screen can forget the current one.</param>
    /// <param name="export">Writes a session to a file: the screen's <c>/sessions export</c> without its spinner; its notice or error goes on the status line.</param>
    /// <remarks>The list's own facts (the session on screen, the clock, the working folder) went with the list on 2026-12-04: the Sessions tab reads its own.</remarks>
    public SessionsMenu(SessionStore store, INoticeSink transcript, MenuPane pane, InputLine input, Action<long> purged,
        Func<long, SessionExportFormat, CancellationToken, Task<(string? Notice, string? Error)>> export)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _transcript = transcript ?? throw new ArgumentNullException(nameof(transcript));
        _pane = pane ?? throw new ArgumentNullException(nameof(pane));
        _input = input ?? throw new ArgumentNullException(nameof(input));
        _purged = purged ?? throw new ArgumentNullException(nameof(purged));
        _export = export ?? throw new ArgumentNullException(nameof(export));
    }

    /// <summary>Where a notice goes: the pane's status line while the list is open there, else the transcript.</summary>
    private INoticeSink Sink => _pane.IsOpen ? _pane : _transcript;

    // ── Pinned statics ──────────────────────────────────────────────────────

    /// <summary>The row page's title: <c>Sessions › #12 Title</c>.</summary>
    public static string RowTitle(SessionSummary session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return Title + " › " + SessionText.Id(session.Id) + " " + session.Title;
    }

    /// <summary>
    /// A list row: <c>#12  2026-09-18 14:05  12 turns</c> dim, the title, and <see cref="CurrentNote"/>
    /// dim after the conversation on screen. The id and the turns label are padded to
    /// <paramref name="idWidth"/> and <paramref name="turnsWidth"/> — the widest in the list shown
    /// (<see cref="Widths"/>) — so <c>#3</c> and <c>1 turn</c> line up under <c>#12</c> and <c>5 turns</c>. <paramref name="elsewhere"/> (2026-12-20)
    /// adds <see cref="Memory.MemoryText.OtherFolderMark"/> dim for a session of another folder: most are this folder's, which said so on each until then.
    /// </summary>
    public static string RowMarkup(SessionSummary session, bool current, TimeZoneInfo zone, int idWidth = 0, int turnsWidth = 0, bool elsewhere = false)
    {
        ArgumentNullException.ThrowIfNull(session);
        string row = Theme.DimMarkup(SessionText.Id(session.Id).PadRight(idWidth) + "  " + SessionText.Moment(session.UpdatedAt, zone) + "  " + SessionText.Turns(session.Turns).PadRight(turnsWidth)) + "  " + Markup.Escape(SessionText.DisplayTitle(session));
        row = current ? row + "  " + Theme.DimMarkup(CurrentNote) : row;
        return elsewhere ? row + "  " + Theme.DimMarkup("· " + Memory.MemoryText.OtherFolderMark) : row;
    }

    /// <summary>The two column widths of a list: the widest id and the widest turns label in it.</summary>
    public static (int Id, int Turns) Widths(IReadOnlyList<SessionSummary> sessions)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        return sessions.Count == 0 ? (0, 0) : (sessions.Max(s => SessionText.Id(s.Id).Length), sessions.Max(s => SessionText.Turns(s.Turns).Length));
    }

    /// <summary>
    /// The footer under the list for <paramref name="session"/> (2026-10-07): its whole title, then
    /// <c>started 2026-10-07 09:12 · last 2026-10-07 14:40 · 14 turns · qwen3 · this conversation</c>, the model left out when none
    /// was stored. The facts are an export's facts line without its id (<see cref="SessionExport.Facts"/>, 2026-10-30, review F68). Pinned.
    /// A session with a folder (2026-11-21) names it on a line under the title; one saved before has none.
    /// </summary>
    public static MenuFooter Footer(SessionSummary session, bool current, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(session);
        string facts = SessionExport.Facts(session, zone, withId: false);
        string last = current ? facts + " · " + CurrentNote : facts;
        return session.Cwd is { Length: > 0 } folder
            ? new MenuFooter(SessionText.DisplayTitle(session) + "\n" + SessionText.FolderFooter(folder), last) { KeepLines = true }
            : new MenuFooter(SessionText.DisplayTitle(session), last);
    }

    /// <summary>Whether <paramref name="session"/> stays under <paramref name="filter"/>: its title or its model holds it (2026-10-07).</summary>
    public static bool Matches(string filter, SessionSummary session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return MenuFilter.Matches(filter, SessionText.DisplayTitle(session), session.Model);
    }

    /// <summary>The row page's rows: each word padded to nine, what it does dim after it.</summary>
    public static string RowPageRow(string word) => Markup.Escape(word.PadRight(9)) + Theme.DimMarkup(word switch
    {
        RestoreWord => "load it into the transcript and go on from there",
        RenameWord => "give it a new title",
        ExportWord => SessionText.ExportRowNote,
        _ => "remove it and its turns for good",
    });

    /// <summary>The export's format page rows (2026-10-30): the word padded to nine, the file it makes dim after it.</summary>
    public static string FormatRow(string word) => Markup.Escape(word.PadRight(9)) + Theme.DimMarkup(SessionExport.Kinds.First(kind => kind.Row == word).Note);

    /// <summary>The no-pane fallback: <c>1. #12 · 2026-09-18 14:05 · 12 turns · Title</c> per session.</summary>
    public static IReadOnlyList<string> ListLines(IReadOnlyList<SessionSummary> sessions, long? current, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        var lines = new List<string>(sessions.Count);
        for (int i = 0; i < sessions.Count; i++)
        {
            lines.Add((i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + ". " + SessionText.Label(sessions[i], zone) + (sessions[i].Id == current ? " (" + CurrentNote + ")" : ""));
        }

        return lines;
    }

    public static string PurgePrompt(SessionSummary session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return NoticeGlyphs.Session + "Purge session " + SessionText.Id(session.Id) + " \"" + session.Title + "\" (" + SessionText.Turns(session.Turns) + ")?";
    }

    public static string PurgedNotice(long id) => "(" + ChatScreen.TrashGlyph + "purged session " + SessionText.Id(id) + ")";

    public static string PurgeFailedError(long id) => "Could not purge session " + SessionText.Id(id) + "; it may be gone already";

    public static string RenamedNotice(string title) => "(" + NoticeGlyphs.Session + "renamed: " + title + ")";

    public static string RenameFailedError(long id) => "Could not rename session " + SessionText.Id(id) + "; it may be gone already";

    /// <summary>The row page's <c>restore</c> on the conversation already on screen.</summary>
    public const string CurrentNotice = "(" + NoticeGlyphs.Session + "that is this conversation)";

    // ── Screen ──────────────────────────────────────────────────────────────
    // The list loop (ShowAsync, 2026-09-18) went on 2026-12-04: the /usage pane's Sessions tab lists the sessions now.

    /// <summary>
    /// The rename box alone (2026-09-28, the user's ask: a double-click on the upper rule's session name, or the bare
    /// <c>/sessions title</c>): the row page's <c>rename</c> row with the title of session <paramref name="id"/> in the
    /// pane's input slot, then the pane closed. True when the title changed. The caller checks the pane is enabled;
    /// mid-turn is fine, the store holding its own lock.
    /// </summary>
    public async Task<bool> RenameAsync(long id, CancellationToken cancellationToken)
    {
        if (_store.Summary(id) is not { } session)
        {
            _transcript.Error(RenameFailedError(id));
            return false;
        }

        try
        {
            var page = new MenuPage(RowTitle(session), [RowPageRow(RenameWord)], RowKeys);
            return await EditTitleAsync(page, 0, session, cancellationToken, closeFirst: true).ConfigureAwait(false) == true;
        }
        finally
        {
            _pane.Close();
        }
    }

    /// <summary>
    /// Reads a new title for <paramref name="session"/> on row <paramref name="row"/> of <paramref name="page"/>, its old
    /// one in the slot, and stores it as the user's: null when nothing was submitted (ESC, a blank), true when it landed,
    /// false when the store refused it (the session gone) — the notice or the error said so. With
    /// <paramref name="closeFirst"/> the pane closes before the store is asked, so the line lands in the transcript, not on
    /// a status line about to go.
    /// </summary>
    private async Task<bool?> EditTitleAsync(MenuPage page, int row, SessionSummary session, CancellationToken cancellationToken, bool closeFirst = false, INoticeSink? notices = null)
    {
        var typed = await _pane.EditAsync(page with { Hint = SettingsMenu.EditKeys }, row, _input, session.Title, allowEmpty: false, cancellationToken).ConfigureAwait(false);
        if (closeFirst)
        {
            _pane.Close();
        }

        if (typed is not InputResult.Submitted { Text: var text } || string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        string title = SessionText.FirstLineTitle(text);
        var sink = notices ?? Sink;
        if (_store.SetTitle(session.Id, title, TitleSource.User))
        {
            sink.Notice(RenamedNotice(title));
            return true;
        }

        sink.Error(RenameFailedError(session.Id));
        return false;
    }

    /// <summary>What a row page did (2026-12-04, the Sessions tab's): nothing the list shows, a rename or purge it must read again, or a restore.</summary>
    public enum RowOutcome
    {
        Nothing,
        Changed,
        Restore,
    }

    /// <summary>
    /// The row page for <paramref name="session"/> (the list's until 2026-12-04, the Sessions tab's Enter since), then the act; its lines to
    /// <paramref name="notices"/> (the tab's, which the reopened <c>/usage</c> pane shows), the export's at-work line to the pane's own status
    /// line. <see cref="RowOutcome.Changed"/> when the list is stale. The pane is closed on every path, so the tab reopens over none.
    /// </summary>
    public async Task<RowOutcome> RowPageAsync(SessionSummary session, bool current, INoticeSink notices, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(notices);
        try
        {
            var page = new MenuPage(RowTitle(session), RowWords.Select(RowPageRow).ToList(), RowKeys);
            var picked = await _pane.PickAsync(page, 0, cancellationToken).ConfigureAwait(false);
            if (picked is not { Row: var row })
            {
                return RowOutcome.Nothing;
            }

            switch (RowWords[Math.Clamp(row, 0, RowWords.Count - 1)])
            {
                case RestoreWord:
                    if (current)
                    {
                        notices.Notice(CurrentNotice);
                        return RowOutcome.Nothing;
                    }

                    return RowOutcome.Restore;

                case RenameWord:
                    return await EditTitleAsync(page, row, session, cancellationToken, notices: notices).ConfigureAwait(false) is null ? RowOutcome.Nothing : RowOutcome.Changed;

                case ExportWord:
                    await ExportAsync(session, notices, cancellationToken).ConfigureAwait(false);
                    return RowOutcome.Nothing;

                case PurgeWord:
                default:
                    if (!await ConfirmAsync(PurgePrompt(session), cancellationToken).ConfigureAwait(false))
                    {
                        notices.Notice(KeptNotice);
                        return RowOutcome.Nothing;
                    }

                    if (_store.Purge(session.Id))
                    {
                        _purged(session.Id);
                        notices.Notice(PurgedNotice(session.Id));
                    }
                    else
                    {
                        notices.Error(PurgeFailedError(session.Id));
                    }

                    return RowOutcome.Changed;
            }
        }
        finally
        {
            _pane.Close();
        }
    }

    /// <summary>
    /// The row page's <c>export</c> (2026-10-30): the formats on a page under the row's, then the screen's writer awaited and the path or
    /// the error said (to <paramref name="notices"/> since 2026-12-04). Esc on the format page writes nothing. The "Exporting…" status line went
    /// with the list (2026-12-04): the pane draws its status only at its next show, which was the list's after the export, so it never showed
    /// while the export ran.
    /// </summary>
    private async Task ExportAsync(SessionSummary session, INoticeSink notices, CancellationToken cancellationToken)
    {
        var page = new MenuPage(RowTitle(session) + " › " + ExportWord, FormatWords.Select(FormatRow).ToList(), RowKeys);
        var picked = await _pane.PickAsync(page, 0, cancellationToken).ConfigureAwait(false);
        if (picked is not { Row: var row })
        {
            return;
        }

        var kind = SessionExport.Kinds[Math.Clamp(row, 0, SessionExport.Kinds.Count - 1)];
        var (notice, error) = kind.Slow
            ? await ExportSlowlyAsync(session, kind, cancellationToken).ConfigureAwait(false)
            : await _export(session.Id, kind.Format, cancellationToken).ConfigureAwait(false);
        if (error is not null)
        {
            notices.Error(error);
        }
        else if (notice is not null)
        {
            notices.Notice(notice);
        }
    }

    /// <summary>
    /// A PDF's or a Word document's export (2026-12-23): it takes seconds, and the pane showed nothing meanwhile, so an "Exporting…" page stands
    /// until it is done. Esc on it cancels the export, which then leaves no file and says so (2026-12-25, the review's #5), or names the one that
    /// landed anyway; Enter does nothing. The export is over before this returns, however the page ended: it runs on this method's own tokens.
    /// </summary>
    private async Task<(string? Notice, string? Error)> ExportSlowlyAsync(SessionSummary session, SessionExportKind kind, CancellationToken cancellationToken)
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var landed = new CancellationTokenSource();
        var work = ExportThenAsync();
        var page = new MenuPage(RowTitle(session) + " › " + ExportWord + " › " + kind.Row, [Theme.DimMarkup(SessionText.ExportingRow)], SessionText.ExportingKeys);
        bool stopped = false;
        (string? Notice, string? Error) result;
        try
        {
            while (!work.IsCompleted)
            {
                if (await _pane.PickAsync(page, 0, cancellationToken, stale: landed.Token).ConfigureAwait(false) is null)
                {
                    stopped = !landed.IsCancellationRequested;
                    break;
                }
            }
        }
        finally
        {
            // Still running here: the Esc, or the pane's end.
            if (!work.IsCompleted)
            {
                await cancel.CancelAsync().ConfigureAwait(false);
            }

            result = await work.ConfigureAwait(false);
        }

        return stopped && result is (null, null) && !cancellationToken.IsCancellationRequested ? (SessionText.ExportStoppedNotice(session.Id), null) : result;

        async Task<(string? Notice, string? Error)> ExportThenAsync()
        {
            try
            {
                return await _export(session.Id, kind.Format, cancel.Token).ConfigureAwait(false);
            }
            finally
            {
                await landed.CancelAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>The yes/no page kept under the row page (<see cref="SettingsMenu.ConfirmAsync"/>'s rows, keys and hotkeys, the cursor on No): true for Enter on Yes alone.</summary>
    private async Task<bool> ConfirmAsync(string question, CancellationToken cancellationToken)
    {
        var page = new MenuPage(question, SettingsMenu.ConfirmRows, SettingsMenu.ConfirmKeys) { Hotkeys = SettingsMenu.ConfirmHotkeys };
        var picked = await _pane.PickAsync(page, 0, cancellationToken).ConfigureAwait(false);
        return picked is { Row: 1 };
    }
}

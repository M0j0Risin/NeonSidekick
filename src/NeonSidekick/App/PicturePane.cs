using NeonSidekick.Favorites;
using NeonSidekick.UI;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace NeonSidekick.App;

/// <summary>
/// What the Favorites pane and the picture folders' pane share (2026-12-19, out of <see cref="FavoritesMenu"/>): a list whose picks are shown again
/// when its preview comes in or its pictures change, the preview column, the more page and the questions before a copy, an album or a delete. Knows
/// no list of its own: each pane builds its pages and calls <see cref="Begin"/> before it reads what they show.
/// </summary>
internal sealed class PicturePane : IDisposable
{
    /// <summary>
    /// The rows the preview column asks for (<see cref="MenuPage.SideRows"/>): every row the pane may have, <c>Menus max height</c> and the window capping it
    /// (2026-12-20, the user's ask: a portrait picture stopped at 20 rows with the pane twice that; 20 was both the ask and the most it took until then). The
    /// pane opens at that height for a short list too, so the picture doesn't shrink as a filter narrows the list.
    /// </summary>
    public const int SideRows = 1000;

    /// <summary>The fewest rows the picture is drawn in: a shorter column shows nothing and reads nothing (2026-12-20, the user's call), as a narrow window does.</summary>
    public const int MinPreviewRows = 4;

    private readonly MenuPane _pane;
    private readonly PicturePreviews _previews;

    // What the pane shows changed since it last read it, and what ends the pick waiting now, null between two.
    private int _changed;
    private Action? _stale;

    // What the last draw showed beside the list: what a click there is on.
    private PicturePreview _drawn = PicturePreview.Reading;

    public PicturePane(MenuPane pane, TimeProvider time)
    {
        _pane = pane ?? throw new ArgumentNullException(nameof(pane));
        _previews = new PicturePreviews(picture => _pane.Lines(picture.ToCanvas(), picture.Width), time);
    }

    /// <summary>Called before the pane reads what its next page shows: a change after it is seen by that page's pick.</summary>
    public void Begin() => Interlocked.Exchange(ref _changed, 0);

    /// <summary>
    /// What the pane shows changed (any thread). The pick is ended from the pool, since a cancel runs what waits on it where it is called; the flag is for a
    /// change between the pane's read and its pick.
    /// </summary>
    public void Changed()
    {
        Interlocked.Exchange(ref _changed, 1);
        if (Volatile.Read(ref _stale) is { } stale)
        {
            _ = Task.Run(stale);
        }
    }

    /// <summary>The highlighted picture's file was written: the next draw reads it again, where the same picture asked for twice reads nothing.</summary>
    public void ReadAgain() => _previews.Leave();

    /// <summary>
    /// A pick on a page with a preview: shown again (<see cref="MenuPick.Refresh"/>) when one comes in or the pictures change. Either after the pick
    /// ended is dropped, its source gone or going (<c>/process</c>' BandWatch).
    /// </summary>
    public async Task<MenuPick?> PickAsync(MenuPage page, int cursor, CancellationToken cancellationToken)
    {
        using var stale = new CancellationTokenSource();
        int ended = 0;
        void Stale()
        {
            if (Volatile.Read(ref ended) != 0)
            {
                return;
            }

            try
            {
                stale.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // The pick ended and its source went.
            }
        }

        _previews.Ready = Stale;
        Interlocked.Exchange(ref _stale, Stale);
        if (Volatile.Read(ref _changed) != 0)
        {
            stale.Cancel();   // changed since the page was built: drawn and built again at once
        }

        try
        {
            return await _pane.PickAsync(page, cursor, cancellationToken, stale: stale.Token).ConfigureAwait(false);
        }
        finally
        {
            Volatile.Write(ref ended, 1);
            _previews.Ready = null;
            Interlocked.Exchange(ref _stale, null);
        }
    }

    /// <summary>The side column for the row it is drawn beside, so opening, a tab, a filter, a resize and an arrow key all ask for its picture one way. Null: no picture there.</summary>
    public IReadOnlyList<IRenderable> Preview(string? path, int width, int rows)
    {
        if (path is null || rows < MinPreviewRows)
        {
            _previews.Leave();
            _drawn = PicturePreview.Reading;
            return [];
        }

        // Every row the column has, no cap since 2026-12-20: the column starts at the list's first row (MenuPage.SideAtList) and is padded to the pane's room,
        // so a status line coming and going, or a filter narrowing the list, asks for no other size; the window, the bars and Menus max height do.
        var preview = _drawn = _previews.Get(path, width, rows);
        return preview.State switch
        {
            PreviewState.Missing => [new Markup(Theme.DimMarkup(FavoritesText.PreviewMissing))],
            PreviewState.Unreadable => [new Markup(Theme.DimMarkup(FavoritesText.PreviewUnreadable))],
            PreviewState.CloudOnly => [new Markup(Theme.DimMarkup(FavoritesText.PreviewCloudOnly))],
            _ => preview.Lines,
        };
    }

    /// <summary>
    /// Whether the cell at column <paramref name="x"/>, row <paramref name="y"/> of the preview column is on the picture as last drawn
    /// (<see cref="MenuPage.SideHit"/>, 2026-12-20): never the blank beside or under it, nor a line said in its place.
    /// </summary>
    public bool OnPicture(int x, int y) => _drawn.State == PreviewState.Picture && x >= 0 && x < _drawn.Width && y >= 0 && y < _drawn.Lines.Count;

    // ── The more page ──

    /// <summary>A row of a more page: its button's index on the page, what it's called, what it does and the key that presses it from the list too.</summary>
    internal sealed record MoreRow(int Button, string Label, string Note, string Key);

    /// <summary>
    /// <paramref name="groups"/>' rows in three columns: the label, then dim what it does and its key. Where <paramref name="cells"/> can't hold all
    /// three the notes go first, then the keys; a label is never cut for them (as <see cref="ProfileText.SeedRows"/>). Pure.
    /// </summary>
    internal static IReadOnlyList<IReadOnlyList<(string Label, string Dim)>> MoreRows(IReadOnlyList<IReadOnlyList<MoreRow>> groups, int cells)
    {
        var all = groups.SelectMany(g => g).ToList();
        int labels = all.Max(r => TextCells.Width(r.Label)) + 4;
        int notes = all.Max(r => TextCells.Width(r.Note)) + 4;
        int keys = all.Max(r => TextCells.Width(r.Key));
        bool withNotes = labels + notes + keys <= cells;
        bool withKeys = withNotes || labels + keys <= cells;
        (string Label, string Dim) Row(MoreRow r) =>
            (withKeys ? TextCells.Cell(r.Label, labels) : r.Label, (withNotes ? TextCells.Cell(r.Note, notes) : "") + (withKeys ? r.Key : ""));
        return [.. groups.Select(g => (IReadOnlyList<(string Label, string Dim)>)[.. g.Select(Row)])];
    }

    /// <summary>
    /// The more page: the button picked by its row or its key, or null for Esc. <paramref name="buttons"/> are the list's own, so every key presses here
    /// too; the more button itself (<paramref name="more"/>) does nothing.
    /// </summary>
    public static async Task<int?> MoreAsync(MenuPane pane, string title, IReadOnlyList<IReadOnlyList<MoreRow>> groups, IReadOnlyList<string?> headings,
        IReadOnlyList<MenuButton> buttons, int more, CancellationToken cancellationToken)
    {
        var picks = groups.SelectMany(g => g).Select(r => r.Button).ToList();
        int cursor = 0;   // an item, not a page row
        while (true)
        {
            var rows = MoreRows(groups, pane.ListWidth(side: false) - TextCells.Width(MenuPane.NoPointer));
            var ruled = RuledRows.Of(
                [.. rows.Select(g => (IReadOnlyList<string>)[.. g.Select(r => Markup.Escape(r.Label) + (r.Dim.Length == 0 ? "" : Theme.DimMarkup(r.Dim)))])],
                headings);
            var page = new MenuPage(title, ruled.Rows, FavoritesText.MorePageKeys)
            {
                Headings = ruled.Headings,
                Buttons = [.. buttons.Select(b => b with { Hidden = true })],
                SizedRows = true,
            };
            if (await pane.PickAsync(page, ruled.RowOf(cursor), cancellationToken).ConfigureAwait(false) is not { } pick)
            {
                return null;
            }

            int item = ruled.ItemOf(pick.Row);
            cursor = Math.Max(0, item);
            if (pick.Button >= 0 && pick.Button != more)
            {
                return pick.Button;
            }

            if (!pick.Refresh && pick.Button < 0 && item >= 0 && item < picks.Count)
            {
                return picks[item];
            }
        }
    }

    // ── Questions ──

    /// <summary>The album's kind, or null for Esc.</summary>
    public static async Task<FavoritesAlbum?> AskAlbumAsync(MenuPane pane, CancellationToken cancellationToken)
    {
        var page = new MenuPage(FavoritesText.AlbumTitle, [Markup.Escape(FavoritesText.AlbumPdfRow), Markup.Escape(FavoritesText.AlbumDocxRow)], FavoritesText.ActionKeys);
        return await pane.PickAsync(page, 0, cancellationToken).ConfigureAwait(false) switch
        {
            { Row: 0 } => FavoritesAlbum.Pdf,
            { Row: 1 } => FavoritesAlbum.Docx,
            _ => null,
        };
    }

    /// <summary>
    /// The set copy's question, before the pane closes: <paramref name="question"/> about the working folder as it is now, which the pick carries (the
    /// yes is for that one alone). Null for no, said.
    /// </summary>
    public static async Task<FavoritesPick?> AskCopyAsync(MenuPane pane, FavoritesPick copy, string? into, string? home, Func<string, string> question, CancellationToken cancellationToken)
    {
        string asked = question(into is null ? FavoritesText.TheWorkingFolder : ScreenPane.HomeTilde(into, home));
        if (await ConfirmAsync(pane, asked, cancellationToken, FavoritesText.CopySetNote).ConfigureAwait(false))
        {
            return copy with { Into = into };
        }

        pane.Notice(ChatScreen.KeptNotice);
        return null;
    }

    public static async Task<bool> ConfirmAsync(MenuPane pane, string question, CancellationToken cancellationToken, string? caption = null)
    {
        var page = new MenuPage(question, SettingsMenu.ConfirmRows, SettingsMenu.ConfirmKeys) { Hotkeys = SettingsMenu.ConfirmHotkeys, Caption = caption, CaptionGrows = caption is not null };
        return await pane.PickAsync(page, 0, cancellationToken).ConfigureAwait(false) is { Row: 1 };
    }

    public void Dispose() => _previews.Dispose();
}

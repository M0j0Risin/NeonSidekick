using NeonSidekick.Favorites;
using NeonSidekick.UI;
using NeonSidekick.Viewer;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// A picture folder's pane (2026-12-19, the user's ask: <c>/favorites</c>' pane "for all the other images types as well"): bare <c>/view</c> on the
/// working directory, <c>/view &lt;picture or folder&gt;</c>, and <c>browse</c> on <c>/comfy</c>, <c>/render</c>, <c>/screen</c>, <c>/camera</c>,
/// <c>/pasted</c>, <c>/splash</c> and <c>/ha stills</c>. One list, newest first, with a big preview beside it; the same buttons and more page as the
/// favorites', without the tabs and what only a favorite has. A window opens over the pane, which stays; what works on a set (attach, copy, pin,
/// collage, album) takes the rows shown, so a typed filter narrows it. The folder is followed while the pane is open (<see cref="PictureFolderList"/>).
/// </summary>
internal sealed class PicturesMenu
{
    private const int MoreButton = 3;

    private readonly PictureFolderList _list;
    private readonly Func<PictureFavorites> _store;
    private readonly MenuPane _pane;
    private readonly string _label;

    // What each of the page's buttons does, in the order drawn (null: the more page); the hidden ones last, so a click's index (drawn ones alone) and a
    // key's (all) are the same button's.
    private readonly List<(FavoritesAct? Act, MenuButton Button)> _buttons;

    private string _filter = "";
    private string? _onPath;
    private PicturePane? _shown;

    /// <summary>Whether there is a copy at all (its button, key and row): not where the folder is the working directory or inside it.</summary>
    public bool Copies { get; }

    /// <summary>The working folder now, named by the copy's question; null: it says the working folder.</summary>
    public Func<string>? WorkingFolder { get; init; }

    /// <summary>The user's home folder, shown as <c>~</c> in a path.</summary>
    public string? Home { get; init; }

    /// <summary>The clock the preview rests by, and the zone the dates are in.</summary>
    public TimeProvider Time { get; init; } = TimeProvider.System;

    /// <summary>A window opened over the pane, the keyboard left in it (<see cref="FavoritesMenu.Open"/>'s shape); null: no window here.</summary>
    public Func<FavoritesPick, string?>? Open { get; init; }

    private readonly Func<string, Task<string?>>? _reveal;

    /// <summary>
    /// The highlighted picture shown in the system's file browser (2026-12-20, the user's ask), by its path; returns why it could not, or null. Null
    /// here: no desktop to show it on, and its button, key and rows are left out.
    /// </summary>
    public Func<string, Task<string?>>? Reveal
    {
        get => _reveal;
        init
        {
            _reveal = value;
            if (value is not null)
            {
                _buttons.Add((FavoritesAct.Reveal, new(FavoritesText.RevealButton, 'e') { Hidden = true }));   // last, so no other button's index moves
            }
        }
    }

    /// <summary>Whether a row offers Use as ComfyUI input.</summary>
    public bool ComfyOffered { get; init; }

    /// <summary>Whether the conversation is private: a mark made in one outlives it, said with the mark.</summary>
    public Func<bool>? IsPrivate { get; init; }

    /// <summary>Said over an empty folder's one row (<c>/splash</c>: the built-in pictures aren't in it); null for none.</summary>
    public string? EmptyNote { get; init; }

    /// <param name="list">The folder, opened (<see cref="PictureFolderList.OpenAsync"/>) and closed by the caller.</param>
    /// <param name="label">The folder's name in the title and the lines (<see cref="PicturesText.Label"/>).</param>
    /// <param name="store">The loaded profile's favorites: ★ on the rows, the mark, the delete's refusal.</param>
    /// <param name="pane">The menu host.</param>
    /// <param name="copies"><see cref="Copies"/>.</param>
    public PicturesMenu(PictureFolderList list, string label, Func<PictureFavorites> store, MenuPane pane, bool copies)
    {
        _list = list ?? throw new ArgumentNullException(nameof(list));
        _label = label ?? throw new ArgumentNullException(nameof(label));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _pane = pane ?? throw new ArgumentNullException(nameof(pane));
        Copies = copies;

        // The favorites' titles and letters, so a hand that knows one pane knows the other.
        _buttons =
        [
            (FavoritesAct.AttachSet, new(FavoritesText.AttachButton, 'a') { RowStart = true }),
            (FavoritesAct.OpenViewer, new(FavoritesText.ViewButton, 'v')),
            (FavoritesAct.OpenThumbs, new(FavoritesText.ThumbsButton, 't')),
            (null, new(FavoritesText.MoreButton, 'm')),
            (FavoritesAct.ShowSet, new(FavoritesText.ShowButton, 's') { Hidden = true }),
        ];
        if (copies)
        {
            _buttons.Add((FavoritesAct.CopySet, new(FavoritesText.CopyButton, 'y') { Hidden = true }));
        }

        _buttons.Add((FavoritesAct.PinSet, new(FavoritesText.PinButton, 'p') { Hidden = true }));
        _buttons.Add((FavoritesAct.CollageSet, new(FavoritesText.CollageButton, 'o') { Hidden = true }));
        _buttons.Add((FavoritesAct.AlbumSet, new(FavoritesText.AlbumButton, 'b') { Hidden = true }));
    }

    /// <summary>The page's buttons.</summary>
    internal IReadOnlyList<MenuButton> Buttons => [.. _buttons.Select(b => b.Button)];

    /// <summary>The pane until Esc (null) or a pick (the pane closed); <paramref name="select"/> is the picture the cursor starts on, else the newest.</summary>
    public async Task<FavoritesPick?> ShowAsync(string? select, CancellationToken cancellationToken)
    {
        _onPath = select;
        using var shown = new PicturePane(_pane, Time);
        _shown = shown;
        void MarksChanged(string path)
        {
            if (string.Equals(path, _store().FilePath, StringComparison.OrdinalIgnoreCase))
            {
                shown.Changed();
            }
        }

        _list.Changed = shown.Changed;
        PictureFavorites.Changed += MarksChanged;
        try
        {
            int onRow = 0;   // where the cursor stood, for a picture that went meanwhile: the one after it
            while (true)
            {
                shown.Begin();
                var snapshot = _store().Snapshot();
                var all = _list.Pictures;
                string filter = _filter;
                var pictures = all.Where(p => FavoritesText.Matches(filter, p.Name)).ToList();
                int at = _onPath is null ? -1 : pictures.FindIndex(p => string.Equals(p.Path, _onPath, StringComparison.OrdinalIgnoreCase));
                int cursor = at >= 0 ? at : Math.Clamp(onRow, 0, Math.Max(0, pictures.Count - 1));
                if (pictures.Count > 0 && _list.TakeWritten(pictures[cursor].Path))
                {
                    shown.ReadAgain();
                }

                string title = PicturesText.PaneTitle(_label, pictures.Count, all.Count);
                if (await shown.PickAsync(Page(title, all.Count == 0, pictures, snapshot, filter), cursor, cancellationToken).ConfigureAwait(false) is not { } pick)
                {
                    return null;
                }

                onRow = Math.Max(0, pick.Row);
                if (pick.Filter is { } typed)
                {
                    _filter = typed;
                    _onPath = null;
                    onRow = 0;
                    continue;
                }

                var picture = pick.Row >= 0 && pick.Row < pictures.Count ? pictures[pick.Row] : null;
                _onPath = picture?.Path;
                if (pick.Refresh)
                {
                    continue;   // a preview came in, the folder or the marks changed, or the window changed size: built again where it stood
                }

                var result = pick.OnSide ? picture is null ? null : OpenHere(FavoritesAct.OpenViewer, picture)   // a double-click on the preview (2026-12-20)
                    : pick.Button >= 0 ? await ActAsync(pick.Button, title, pictures, picture, cancellationToken).ConfigureAwait(false)
                    : picture is null ? null
                    : pick.Remove ? await DeleteAsync(picture, cancellationToken).ConfigureAwait(false)
                    : await RowAsync(picture, cancellationToken).ConfigureAwait(false);
                if (result is not null)
                {
                    return result;
                }
            }
        }
        finally
        {
            PictureFavorites.Changed -= MarksChanged;
            _list.Changed = null;
            _shown = null;
            _pane.Close();
        }
    }

    // The list's page: one tab, left off the strip (HideLoneTab), since a page with no tabs has no row of its own for the buttons.
    private MenuPage Page(string title, bool empty, List<FolderPicture> pictures, FavoritesSnapshot snapshot, string filter)
    {
        int width = _pane.ListWidth(side: !empty) - TextCells.Width(MenuPane.NoPointer);
        List<string> rows = empty ? [Theme.DimMarkup(PicturesText.NoPictures)]
            : pictures.Count == 0 ? [MenuFilter.NoMatchNameRow(filter)]
            : [.. pictures.Select(p => Markup.Escape(PicturesText.PaneRow(p.Name, snapshot.IsFavorite(p.Path), width)))];
        var tab = new MenuTab(_label, rows)
        {
            Filter = empty ? null : filter,
            Placeholder = pictures.Count == 0,
            Removes = pictures.Count > 0,
            Hint = MenuFilter.Hint(PicturesText.PaneKeys, filter),
            Caption = empty ? EmptyNote : null,
        };
        FolderPicture? At(int row) => row >= 0 && row < pictures.Count ? pictures[row] : null;
        var page = MenuPage.Tabbed(title, [tab], 0, PicturesText.PaneKeys) with
        {
            Buttons = Buttons,
            TabButtons = true,
            HideLoneTab = true,
            SizedRows = true,
        };
        return empty ? page : page with   // an empty folder has no column beside it: its note needs the width
        {
            Footer = (_, row) => At(row) is { } picture ? Footer(picture, MenuPane.BandTextWidth(_pane.ListWidth(side: true))) : null,
            Side = (row, columns, lines) => _shown?.Preview(At(row)?.Path, columns, lines) ?? [],
            SideHit = (x, y) => _shown?.OnPicture(x, y) == true,
            SideRows = PicturePane.SideRows,
            SideAtList = true,   // the picture's top in line with the list's (2026-12-20)
        };
    }

    private MenuFooter Footer(FolderPicture picture, int width)
    {
        string Band(int rows) => PicturesText.Band(picture.Size, TimeZoneInfo.ConvertTime(Created(picture), Time.LocalTimeZone), ScreenPane.HomeTilde(picture.Path, Home), width, rows);
        return new MenuFooter(Band(MenuPane.FooterRows)) { KeepLines = true, Layout = Band };
    }

    private static DateTimeOffset Created(FolderPicture picture) => new(picture.CreatedUtc, TimeSpan.Zero);

    // ── The buttons ──

    /// <summary>
    /// What button <paramref name="button"/> does: the one way for a click, its key and a row of the more page. A pick closes the pane; null stays in
    /// it, a window opened over it or whatever was refused said.
    /// </summary>
    private async Task<FavoritesPick?> ActAsync(int button, string title, IReadOnlyList<FolderPicture> pictures, FolderPicture? picture, CancellationToken cancellationToken)
    {
        if (button >= _buttons.Count)
        {
            return null;
        }

        if (pictures.Count == 0)
        {
            _pane.Error(FavoritesText.NothingInSet);
            return null;
        }

        switch (_buttons[button].Act)
        {
            case null:
                return await MoreAsync(title, cancellationToken).ConfigureAwait(false) is { } chosen
                    ? await ActAsync(chosen, title, pictures, picture, cancellationToken).ConfigureAwait(false) : null;
            case FavoritesAct.OpenViewer or FavoritesAct.OpenThumbs or FavoritesAct.ShowSet:
                return OpenHere(_buttons[button].Act!.Value, picture ?? pictures[0]);   // the whole folder, held on the picture under the cursor
            case FavoritesAct.Reveal:
                return await RevealAsync(picture ?? pictures[0]).ConfigureAwait(false);
            case FavoritesAct.CopySet:
                return await PicturePane.AskCopyAsync(_pane, Set(FavoritesAct.CopySet, pictures), WorkingFolder?.Invoke(), Home,
                    folder => PicturesText.CopySetQuestion(_label, pictures.Count, folder), cancellationToken).ConfigureAwait(false);
            case FavoritesAct.AlbumSet:
                return await PicturePane.AskAlbumAsync(_pane, cancellationToken).ConfigureAwait(false) is { } kind
                    ? Set(FavoritesAct.AlbumSet, pictures) with { Album = kind } : null;
            case { } act:
                return Set(act, pictures);
        }
    }

    // The rows shown, fixed as they are now: a file that comes while the pick waits for a reply is no part of it.
    private FavoritesPick Set(FavoritesAct act, IReadOnlyList<FolderPicture> pictures) =>
        new(act, null) { Set = new PictureSet(_label, null, [.. pictures.Select(Item)]) { Folder = true } };

    private FavoritesPick One(FavoritesAct act, FolderPicture picture) => Set(act, [picture]) with { Item = Item(picture) };

    private static FavoriteItem Item(FolderPicture picture) => PictureSet.OfFile(picture.Path, picture.Size, Created(picture));

    // The window opened, or why not said; null always, so the pane stays where it stood.
    private FavoritesPick? OpenHere(FavoritesAct act, FolderPicture picture)
    {
        if ((Open is { } open ? open(One(act, picture)) : FavoritesMenu.UnavailableFor(act)) is { } error)
        {
            _pane.Error(error);
        }

        return null;
    }

    // The picture in the file browser, or why not said; null always, so the pane stays where it stood.
    private async Task<FavoritesPick?> RevealAsync(FolderPicture picture)
    {
        if (Reveal is { } reveal && await reveal(picture.Path).ConfigureAwait(false) is { } error)
        {
            _pane.Error(error);
        }

        return null;
    }

    private Task<int?> MoreAsync(string title, CancellationToken cancellationToken) =>
        PicturePane.MoreAsync(_pane, PicturesText.MoreTitle(title), MoreGroups(), [null, FavoritesText.MoreUseHeading], Buttons, MoreButton, cancellationToken);

    /// <summary>The more page's rows: the slide show and the file browser (2026-12-20), then what uses the pictures; every hidden button, in their order.</summary>
    internal IReadOnlyList<IReadOnlyList<PicturePane.MoreRow>> MoreGroups()
    {
        List<PicturePane.MoreRow> show = [], use = [];
        for (int i = 0; i < _buttons.Count; i++)
        {
            var (act, button) = _buttons[i];
            if (button.Hidden)
            {
                (act is FavoritesAct.ShowSet or FavoritesAct.Reveal ? show : use).Add(new(i, button.Title, NoteOf(act), "Alt+" + char.ToUpperInvariant(button.Key!.Value)));
            }
        }

        return [show, use];
    }

    private static string NoteOf(FavoritesAct? act) => act switch
    {
        FavoritesAct.ShowSet => FavoritesText.ShowNote,
        FavoritesAct.Reveal => FavoritesText.RevealNote,
        FavoritesAct.CopySet => FavoritesText.CopyRowNote,
        FavoritesAct.PinSet => FavoritesText.PinRowNote,
        FavoritesAct.CollageSet => FavoritesText.CollageNote,
        FavoritesAct.AlbumSet => FavoritesText.AlbumNote,
        _ => "",
    };

    // ── A row's actions ──

    private async Task<FavoritesPick?> RowAsync(FolderPicture picture, CancellationToken cancellationToken)
    {
        var actions = new List<(string Label, Func<Task<FavoritesPick?>> Run)>
        {
            (FavoritesText.OpenInViewerRow, () => Task.FromResult(OpenHere(FavoritesAct.OpenViewer, picture))),
            (FavoritesText.OpenInThumbsRow, () => Task.FromResult(OpenHere(FavoritesAct.OpenThumbs, picture))),
        };
        if (Reveal is not null)
        {
            actions.Add((PictureMenuText.ShowInFolderHere, () => RevealAsync(picture)));
        }

        actions.Add((FavoritesText.AttachOneRow, () => Task.FromResult<FavoritesPick?>(One(FavoritesAct.AttachOne, picture))));
        if (Copies)
        {
            actions.Add((FavoritesText.CopyOneRow, () => Task.FromResult<FavoritesPick?>(One(FavoritesAct.CopyOne, picture))));
        }

        if (ComfyOffered)
        {
            actions.Add((FavoritesText.ComfyInputRow, () => Task.FromResult<FavoritesPick?>(One(FavoritesAct.ComfyInput, picture))));
        }

        actions.Add((_store().Snapshot().IsFavorite(picture.Path) ? FavoritesText.RemoveRow : PicturesText.MarkRow, () => Task.FromResult(Mark(picture))));
        actions.Add((PicturesText.DeleteRow, () => DeleteAsync(picture, cancellationToken)));
        var page = new MenuPage(PicturesText.RowTitle(picture.Name), [.. actions.Select(a => Markup.Escape(a.Label))], FavoritesText.ActionKeys)
        {
            Footer = (_, _) => new MenuFooter(picture.Path),
        };
        return await _pane.PickAsync(page, 0, cancellationToken).ConfigureAwait(false) is { Row: >= 0 } pick && pick.Row < actions.Count
            ? await actions[pick.Row].Run().ConfigureAwait(false) : null;
    }

    // Marked or unmarked through the store and said in the pane: the windows' way (PictureMenu.ToggleFavorite) says it in the chat, which the pane covers.
    private FavoritesPick? Mark(FolderPicture picture)
    {
        if (!PictureMenu.Markable(picture.Path))
        {
            _pane.Error(FavoritesText.TemporaryCopy(picture.Name));
            return null;
        }

        var store = _store();
        var outcome = store.Toggle(picture.Path, out bool favorite);
        if (FavoritesText.Refusal(outcome, picture.Name) is { } refused)
        {
            _pane.Error(refused);
            return null;
        }

        _pane.Notice(favorite ? FavoritesText.Marked(picture.Name) + (IsPrivate?.Invoke() == true ? " " + FavoritesText.PrivateMarkNote : "") : FavoritesText.Unmarked(picture.Name));
        _ = store.FillLater();
        return null;
    }

    // Del, or the row's Delete…: refused on a favorite before anything is asked, then asked, then done off the screen's thread (a share can stall).
    private async Task<FavoritesPick?> DeleteAsync(FolderPicture picture, CancellationToken cancellationToken)
    {
        var guard = _store().Snapshot().Guard(picture.Path);
        if (guard != FavoriteGuard.None)
        {
            _pane.Error(FavoritesText.DeleteGuardLine(guard, picture.Name));
            return null;
        }

        bool toBin = PictureDeletes.ToRecycleBin?.Invoke() == true && PictureDeletes.Bin is not null;
        if (!await PicturePane.ConfirmAsync(_pane, PicturesText.DeleteQuestion(picture.Name, toBin), cancellationToken).ConfigureAwait(false))
        {
            _pane.Notice(ChatScreen.KeptNotice);
            return null;
        }

        try
        {
            // No token past the yes: a reply that ends now closes the pane after the delete is done and said, never in the middle of it.
            var way = await Task.Run(() => PictureDeletes.Delete(picture.Path), CancellationToken.None).ConfigureAwait(false);
            Diagnostics.DiagnosticLog.Info("Viewer", $"Deleted {picture.Path}{PictureDeletes.LogTail(way)}.");
            _pane.Notice(PicturesText.Deleted(picture.Name, way));
        }
        catch (FavoriteDeleteRefusedException ex)
        {
            _pane.Error(ex.Message);   // marked since it was asked
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _pane.Error(PicturesText.DeleteFailed(picture.Name, ex.Message));
        }

        await _list.ReadAsync(CancellationToken.None).ConfigureAwait(false);   // gone from the list at once, the watcher's word not waited for
        return null;
    }
}

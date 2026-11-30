using System.Globalization;
using NeonSidekick.Favorites;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>What the Favorites pane hands back for the screen to do once it closes (2026-11-29, the picture favorites plan's phase 4).</summary>
public enum FavoritesAct
{
    AttachSet,
    ViewSet,
    ThumbsSet,
    ShowSet,
    PinSet,
    CollageSet,
    CopySet,
    AlbumSet,
    OpenViewer,
    OpenThumbs,
    AttachOne,
    CopyOne,
    ComfyInput,
}

/// <summary>One picture's suggested categories (gap review #6 Y1).</summary>
public sealed record FavoriteSuggestion(FavoriteItem Item, IReadOnlyList<string> Categories);

/// <summary>The suggestion run's answer: what it found, and why it stopped early or found nothing (null when it ran through).</summary>
public sealed record FavoriteSuggestions(IReadOnlyList<FavoriteSuggestion> Found, string? Error);

/// <summary>A pick off the pane: the act, the set's category (null: every favorite), the one picture for a row's act, an album's kind.</summary>
public sealed record FavoritesPick(FavoritesAct Act, string? Category, FavoriteItem? Item = null, FavoritesAlbum Album = FavoritesAlbum.Pdf);

/// <summary>
/// <c>/favorites</c>' pane (2026-11-29, the picture favorites plan's phase 4; <see cref="SavedPromptsMenu"/>'s shape): tabs <c>All (n)</c>, one
/// per category while the strip has room (the rest under <c>More (k)</c>, gap review #2 R3), <c>Missing (k)</c> and <c>Duplicates (k)</c> when
/// there are any. A row is a favorite (its name, folder and categories; a missing one dimmed, its existence read once per open off the
/// screen's thread); the footer its full path, size, date and note. Typing filters. Del unmarks after a yes; on a category's tab
/// Shift+↑↓ (and Home/End) set its order. Enter opens the row's actions (on Duplicates it keeps that one, on More it opens the category); the
/// set buttons act on All's and the categories' tabs only. The Categories page
/// (<see cref="CategoriesAsync"/>) makes, renames, merges, orders, notes and deletes categories.
/// </summary>
internal sealed class FavoritesMenu
{
    /// <summary>The buttons in the order drawn.</summary>
    public static readonly IReadOnlyList<MenuButton> Buttons =
    [
        new(FavoritesText.AttachButton, 'a'),
        new(FavoritesText.ViewButton, 'v'),
        new(FavoritesText.ThumbsButton, 't'),
        new(FavoritesText.ShowButton, 's'),
        new(FavoritesText.PinButton, 'p'),
        new(FavoritesText.CollageButton, 'o'),
        new(FavoritesText.CopyButton, 'y'),
        new(FavoritesText.AlbumButton, 'b'),
        new(FavoritesText.CategoriesButton, 'c'),
        new(FavoritesText.FindMissingButton, 'f'),
        new(FavoritesText.RemoveMissingButton, 'x'),
        new(FavoritesText.SuggestButton, 'g'),
        // 2026-11-29 (/favorites clear, the user's pick): Shift+Del, no letter; last, so no index above moves.
        new(FavoritesText.ClearButton, null) { NamedKey = ConsoleKey.Delete, NamedModifiers = ConsoleModifiers.Shift },
    ];

    private const int AttachButton = 0;
    private const int ViewButton = 1;
    private const int ThumbsButton = 2;
    private const int ShowButton = 3;
    private const int PinButton = 4;
    private const int CollageButton = 5;
    private const int CopyButton = 6;
    private const int AlbumButton = 7;
    private const int CategoriesButton = 8;
    private const int FindMissingButton = 9;
    private const int RemoveMissingButton = 10;
    private const int SuggestButton = 11;
    private const int ClearButton = 12;

    /// <summary>The most category tabs before the rest fold into <c>More (k)</c>.</summary>
    public const int MaxCategoryTabs = 8;

    private readonly Func<PictureFavorites> _store;
    private readonly MenuPane _pane;
    private readonly InputLine? _input;
    private readonly Func<string, bool> _exists;
    private readonly Func<CancellationToken, Task<string>>? _findMissing;
    private readonly bool _comfyOffered;
    private readonly TimeZoneInfo _zone;

    /// <summary>A category renamed or merged away here (from, to): the screen moves a live pin's name with it (gap review #17 K1), and the windows showing its set follow it (review #41).</summary>
    public Action<string, string>? Renamed { get; init; }

    /// <summary>A category deleted (review #41, 2026-11-29): the windows showing its set show every favorite.</summary>
    public Action<string>? Deleted { get; init; }

    /// <summary>The vision suggestions' request (the screen's, gap review #6 Y1); null: the Suggest button says it can't.</summary>
    public Func<IReadOnlyList<FavoriteItem>, CancellationToken, Task<FavoriteSuggestions>>? Suggest { get; init; }

    /// <summary>The pane over the loaded profile's favorites.</summary>
    /// <param name="store">The loaded profile's favorites, read at each step.</param>
    /// <param name="pane">The menu host.</param>
    /// <param name="input">The input row names and notes are typed on; null: those say so.</param>
    /// <param name="exists">Whether a file is there (read off the screen's thread at each open).</param>
    /// <param name="findMissing">Find missing's search (the screen's: the working and images folders, under its watch); null: the button says it can't.</param>
    /// <param name="comfyOffered">Whether a row offers Use as ComfyUI input (a server and a workflow that takes a picture, gap review #14 N1).</param>
    /// <param name="zone">The zone the footer's dates are in.</param>
    public FavoritesMenu(Func<PictureFavorites> store, MenuPane pane, InputLine? input, Func<string, bool>? exists = null, Func<CancellationToken, Task<string>>? findMissing = null, bool comfyOffered = false, TimeZoneInfo? zone = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _pane = pane ?? throw new ArgumentNullException(nameof(pane));
        _input = input;
        _exists = exists ?? File.Exists;
        _findMissing = findMissing;
        _comfyOffered = comfyOffered;
        _zone = zone ?? TimeZoneInfo.Local;
    }

    // One tab's kind and its rows' favorites.
    private sealed record TabView(string Title, string? Category, IReadOnlyList<FavoriteItem> Items, TabKind Kind, IReadOnlyList<FavoriteCategory>? More = null);

    private enum TabKind
    {
        All,
        Category,
        More,
        Missing,
        Duplicates,
    }

    /// <summary>
    /// The pane until Esc (null) or a pick (the pane closed). <paramref name="category"/> opens on that category's tab; <paramref name="categories"/>
    /// opens the Categories page first.
    /// </summary>
    public async Task<FavoritesPick?> ShowAsync(string? category, bool categories, CancellationToken cancellationToken)
    {
        string filter = "";
        string? onId = null;
        // The tab to land on (2026-11-29, review #10): a category's by name, any other by its kind (Missing, Duplicates, More), else All.
        string? onTab = category;
        TabKind? onKind = category is null ? null : TabKind.Category;
        HashSet<string> missing = await MissingAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (categories && await CategoriesAsync(cancellationToken).ConfigureAwait(false) is { } shown)
            {
                onTab = shown;
                onKind = TabKind.Category;
            }

            // The size and fingerprint of marks that have none (the windows write them without), as the pane opens (gap review G21).
            _ = _store().FillLater();
            while (true)
            {
                var snapshot = _store().Snapshot();
                var tabs = Tabs(snapshot, missing);
                if (onTab is not null && snapshot.Category(onTab) is not null && !tabs.Exists(t => t.Kind == TabKind.Category && string.Equals(t.Category, onTab, StringComparison.OrdinalIgnoreCase)))
                {
                    // A category folded under More (review #40: /favorites <name>, Show its pictures) opens on its own page, as More's row does;
                    // Esc there lands on More.
                    if (await RowsOfCategoryAsync(onTab, missing, cancellationToken).ConfigureAwait(false) is { } folded)
                    {
                        return folded;
                    }

                    onTab = null;
                    onKind = TabKind.More;
                    filter = "";
                    continue;
                }

                int tab = TabIndex(tabs, onKind, onTab);
                var menuTabs = tabs.Select(t => Tab(t, snapshot, missing, filter)).ToList();
                var view = tabs[tab];
                var shownItems = Shown(view, filter);
                int at = onId is null ? -1 : shownItems.FindIndex(i => i.Id == onId);
                // TabButtons (2026-11-29, the line-undo plan's §7 first step): without it a tabbed page neither draws its buttons nor
                // presses them, so the strip and its letters never worked here.
                var page = MenuPage.Tabbed(FavoritesText.PaneTitle, menuTabs, tab, FavoritesText.PaneKeys) with
                {
                    Buttons = Buttons,
                    TabButtons = true,
                    Footer = (t, row) => Footer(tabs[Math.Clamp(t, 0, tabs.Count - 1)], filter, row, missing),
                };
                if (await _pane.PickAsync(page, Math.Max(0, at), cancellationToken).ConfigureAwait(false) is not { } pick)
                {
                    return null;
                }

                view = tabs[Math.Clamp(pick.Tab, 0, tabs.Count - 1)];
                onTab = view.Category;
                onKind = view.Kind;
                if (pick.Filter is { } typed)
                {
                    filter = typed;
                    onId = null;
                    continue;
                }

                shownItems = Shown(view, filter);
                if (view.Kind == TabKind.More)
                {
                    // A folded category's row opens its pictures, as its own tab would.
                    var folded = view.More!.Where(c => FavoritesText.Matches(filter, c.Name)).ToList();
                    if (pick.Button < 0 && pick.Row >= 0 && pick.Row < folded.Count)
                    {
                        filter = "";
                        if (await RowsOfCategoryAsync(folded[pick.Row].Name, missing, cancellationToken).ConfigureAwait(false) is { } fromMore)
                        {
                            return fromMore;
                        }

                        onTab = null;   // back to More (review #104)
                        continue;
                    }
                }

                var item = pick.Row >= 0 && pick.Row < shownItems.Count ? shownItems[pick.Row] : null;
                onId = item?.Id ?? onId;
                // A refused set button (said) keeps the pane open on its tab (review #22), never closes it as an Esc would.
                FavoritesAct? setAct = pick.Button switch
                {
                    AttachButton => FavoritesAct.AttachSet,
                    ViewButton => FavoritesAct.ViewSet,
                    ThumbsButton => FavoritesAct.ThumbsSet,
                    ShowButton => FavoritesAct.ShowSet,
                    CollageButton => FavoritesAct.CollageSet,
                    CopyButton => FavoritesAct.CopySet,
                    PinButton when view.Kind is TabKind.All or TabKind.Category => FavoritesAct.PinSet,
                    _ => null,
                };
                if (setAct is { } chosenAct)
                {
                    if (Set(chosenAct, view, shownItems) is { } setPick)
                    {
                        return setPick;
                    }

                    continue;
                }

                switch (pick.Button)
                {
                    case PinButton:
                        _pane.Error(FavoritesText.PinNeedsATab);
                        continue;
                    case ClearButton when view.Kind is TabKind.All or TabKind.Category:
                        // The tab's whole set (2026-11-29), not the rows a find shows: the question names how many.
                        await ClearAsync(view.Kind == TabKind.All ? null : view.Category, cancellationToken).ConfigureAwait(false);
                        onId = null;
                        continue;
                    case ClearButton:
                        _pane.Error(FavoritesText.ClearNeedsATab);
                        continue;
                    case AlbumButton:
                        // The tab is checked before the kind is asked (review #22), so the question is never asked only to be refused.
                        if (SetRefusal(view, shownItems) is null && await AskAlbumAsync(cancellationToken).ConfigureAwait(false) is { } kind && Set(FavoritesAct.AlbumSet, view, shownItems) is { } album)
                        {
                            return album with { Album = kind };
                        }

                        if (SetRefusal(view, shownItems) is { } albumRefused)
                        {
                            _pane.Error(albumRefused);
                        }

                        continue;
                    case CategoriesButton:
                        if (await CategoriesAsync(cancellationToken).ConfigureAwait(false) is { } chosen)
                        {
                            onTab = chosen;
                            onKind = TabKind.Category;
                            filter = "";
                            onId = null;
                        }

                        continue;
                    case FindMissingButton:
                        if (_findMissing is null)
                        {
                            _pane.Error(FavoritesText.FindMissingUnavailable);
                        }
                        else
                        {
                            _pane.Close();
                            _pane.Notice(await _findMissing(cancellationToken).ConfigureAwait(false));
                            missing = await MissingAsync(cancellationToken).ConfigureAwait(false);
                        }

                        continue;
                    case RemoveMissingButton:
                        await RemoveMissingAsync(missing, cancellationToken).ConfigureAwait(false);
                        missing = await MissingAsync(cancellationToken).ConfigureAwait(false);
                        continue;
                    case SuggestButton:
                        await SuggestAsync(view.Kind == TabKind.All ? shownItems.Where(i => i.Favorite.Categories.Count == 0) : shownItems, missing, cancellationToken).ConfigureAwait(false);
                        continue;
                }

                if (item is null)
                {
                    continue;
                }

                if (pick.Move != 0 && view.Kind == TabKind.Category && filter.Length == 0)
                {
                    var moved = _store().MoveInCategory(view.Category!, item.Id, pick.Move);
                    if (moved is not (FavoriteOutcome.Done or FavoriteOutcome.Unchanged or FavoriteOutcome.NotFound))
                    {
                        _pane.Error(FavoritesText.Refusal(moved, view.Category!) ?? moved.ToString());
                    }

                    continue;
                }

                if (pick.Remove)
                {
                    await RemoveAsync(item, cancellationToken).ConfigureAwait(false);
                    onId = null;
                    continue;
                }

                if (view.Kind == TabKind.Duplicates)
                {
                    await KeepOneAsync(item, view.Items, missing, cancellationToken).ConfigureAwait(false);
                    continue;
                }

                if (await RowAsync(item, missing.Contains(item.Id), cancellationToken).ConfigureAwait(false) is { } act)
                {
                    return act;
                }
            }
        }
        finally
        {
            _pane.Close();
        }
    }

    // A More tab's category opened on a page of its own (its rows as on a tab, Enter the row's actions), read again after each step until Esc
    // (review #104: a row's tag or note came back to it, not to the pane); null back to the pane, or when the category went meanwhile.
    private async Task<FavoritesPick?> RowsOfCategoryAsync(string category, HashSet<string> missing, CancellationToken cancellationToken)
    {
        int cursor = 0;
        while (true)
        {
            var snapshot = _store().Snapshot();
            if (snapshot.Set(category) is not { } set)
            {
                return null;
            }

            var rows = set.Count == 0 ? [Theme.DimMarkup(FavoritesText.EmptyCategory(category))] : set.Select(i => Row(i, snapshot, missing.Contains(i.Id))).ToList();
            var page = new MenuPage(FavoritesText.CategoryTitle(category), rows, FavoritesText.FoldedKeys) { Buttons = Buttons.Take(4).ToList() };
            if (await _pane.PickAsync(page, Math.Min(cursor, Math.Max(0, rows.Count - 1)), cancellationToken).ConfigureAwait(false) is not { } pick)
            {
                return null;
            }

            cursor = Math.Max(0, pick.Row);
            var view = new TabView(category, category, set, TabKind.Category);
            var result = pick.Button switch
            {
                AttachButton => Set(FavoritesAct.AttachSet, view, set),
                ViewButton => Set(FavoritesAct.ViewSet, view, set),
                ThumbsButton => Set(FavoritesAct.ThumbsSet, view, set),
                ShowButton => Set(FavoritesAct.ShowSet, view, set),
                _ => pick.Row >= 0 && pick.Row < set.Count ? await RowAsync(set[pick.Row], missing.Contains(set[pick.Row].Id), cancellationToken).ConfigureAwait(false) : null,
            };
            if (result is not null)
            {
                return result;
            }
        }
    }

    // A set's pick, or null (said) when the tab is no set's (review #22: Missing, Duplicates, More) or shows nothing to act on.
    private FavoritesPick? Set(FavoritesAct act, TabView view, IReadOnlyList<FavoriteItem> shown)
    {
        if (SetRefusal(view, shown) is { } refused)
        {
            _pane.Error(refused);
            return null;
        }

        return new FavoritesPick(act, view.Kind == TabKind.Category ? view.Category : null);
    }

    // Why a set button can't act on this tab, or null.
    private static string? SetRefusal(TabView view, IReadOnlyList<FavoriteItem> shown) =>
        view.Kind is not (TabKind.All or TabKind.Category) ? FavoritesText.SetNeedsATab
        : shown.Count == 0 ? FavoritesText.NothingInSet
        : null;

    // The tab to land on: a category's by name, else the first of a kind (Missing, Duplicates, More), else All (review #10).
    private static int TabIndex(List<TabView> tabs, TabKind? kind, string? category)
    {
        if (category is not null)
        {
            int named = tabs.FindIndex(t => t.Kind == TabKind.Category && string.Equals(t.Category, category, StringComparison.OrdinalIgnoreCase));
            if (named >= 0)
            {
                return named;
            }
        }

        if (kind is { } k and not TabKind.Category)
        {
            int at = tabs.FindIndex(t => t.Kind == k);
            if (at >= 0)
            {
                return at;
            }
        }

        return 0;
    }

    // The tabs: All, the categories (the first MaxCategoryTabs, the rest in More), Missing and Duplicates when there are any.
    private static List<TabView> Tabs(FavoritesSnapshot snapshot, HashSet<string> missing)
    {
        var tabs = new List<TabView> { new(FavoritesText.AllTab(snapshot.Count), null, snapshot.Items, TabKind.All) };
        var categories = snapshot.Categories;
        foreach (var c in categories.Take(MaxCategoryTabs))
        {
            var set = snapshot.Set(c.Name) ?? [];
            tabs.Add(new TabView(FavoritesText.CategoryTab(c.Name, set.Count), c.Name, set, TabKind.Category));
        }

        if (categories.Count > MaxCategoryTabs)
        {
            var more = categories.Skip(MaxCategoryTabs).ToList();
            tabs.Add(new TabView(FavoritesText.MoreTab(more.Count), null, [], TabKind.More, more));
        }

        var gone = snapshot.Items.Where(i => missing.Contains(i.Id)).ToList();
        if (gone.Count > 0)
        {
            tabs.Add(new TabView(FavoritesText.MissingTab(gone.Count), null, gone, TabKind.Missing));
        }

        var twins = Duplicates(snapshot.Items);
        if (twins.Count > 0)
        {
            tabs.Add(new TabView(FavoritesText.DuplicatesTab(twins.Count), null, twins, TabKind.Duplicates));
        }

        return tabs;
    }

    /// <summary>The favorites that share a size and fingerprint with another, grouped together (gap review G21: only those with one). Pure.</summary>
    public static IReadOnlyList<FavoriteItem> Duplicates(IReadOnlyList<FavoriteItem> items) =>
        items.Where(i => i.Favorite.Fingerprint is not null)
            .GroupBy(i => (i.Favorite.Size, i.Favorite.Fingerprint))
            .Where(g => g.Count() > 1)
            .SelectMany(g => g)
            .ToList();

    private MenuTab Tab(TabView view, FavoritesSnapshot snapshot, HashSet<string> missing, string filter)
    {
        if (view.Kind == TabKind.More)
        {
            var folded = view.More!.Where(c => FavoritesText.Matches(filter, c.Name)).ToList();
            var moreRows = folded.Count == 0 ? [MenuFilter.NoMatchRow(filter)]
                : folded.Select(c => Markup.Escape(FavoritesText.CategoryRow(c.Name, snapshot.Set(c.Name)?.Count ?? 0, c.Note))).ToList();
            return new MenuTab(view.Title, moreRows) { Filter = filter, Placeholder = folded.Count == 0, Hint = MenuFilter.Hint(FavoritesText.MoreKeys, filter) };
        }

        var shown = Shown(view, filter);
        bool empty = view.Items.Count == 0;
        List<string> rows = empty ? [Theme.DimMarkup(view.Kind == TabKind.All ? FavoritesText.NoneYet : FavoritesText.EmptyCategory(view.Category ?? ""))]
            : shown.Count == 0 ? [MenuFilter.NoMatchRow(filter)]
            : shown.Select(i => Row(i, snapshot, missing.Contains(i.Id))).ToList();
        string keys = view.Kind switch
        {
            TabKind.Category => FavoritesText.CategoryKeys,
            TabKind.Duplicates => FavoritesText.DuplicatesKeys,
            _ => FavoritesText.PaneKeys,
        };
        return new MenuTab(view.Title, rows)
        {
            Filter = empty ? null : filter,
            Placeholder = empty || shown.Count == 0,
            Moves = view.Kind == TabKind.Category && filter.Length == 0 && !empty,
            Removes = !empty && shown.Count > 0,
            Hint = MenuFilter.Hint(keys, filter),
            Caption = view.Kind == TabKind.Category && snapshot.Category(view.Category)?.Note is { } note ? note : null,   // plain text: the pane escapes it (review #42)
        };
    }

    private static List<FavoriteItem> Shown(TabView view, string filter) =>
        view.Items.Where(i => FavoritesText.Matches(filter, i.Name) || (i.Favorite.Note is { } n && FavoritesText.Matches(filter, n))).ToList();

    private static string Row(FavoriteItem item, FavoritesSnapshot snapshot, bool missing)
    {
        string text = Markup.Escape(FavoritesText.PaneRow(item, snapshot.CategoriesOf(item.FullPath), missing));
        return missing ? Theme.DimMarkup(FavoritesText.PaneRow(item, snapshot.CategoriesOf(item.FullPath), missing)) : text;
    }

    private MenuFooter? Footer(TabView view, string filter, int row, HashSet<string> missing)
    {
        if (view.Kind == TabKind.More)
        {
            return null;
        }

        var shown = Shown(view, filter);
        if (row < 0 || row >= shown.Count)
        {
            return null;
        }

        var item = shown[row];
        return new MenuFooter(FavoritesText.Footer(item, missing.Contains(item.Id), item.Favorite.Added.ToOffset(_zone.GetUtcOffset(item.Favorite.Added))));
    }

    // Which favorites are missing (by id), read off the screen's thread: a share that answers slowly never holds the pane's key loop.
    private async Task<HashSet<string>> MissingAsync(CancellationToken cancellationToken)
    {
        var items = _store().Snapshot().Items;
        var exists = _exists;
        try
        {
            return await Task.Run(() => items.Where(i => !exists(i.FullPath)).Select(i => i.Id).ToHashSet(StringComparer.Ordinal), cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return [];
        }
    }

    // ── A row's actions ──

    private async Task<FavoritesPick?> RowAsync(FavoriteItem item, bool missing, CancellationToken cancellationToken)
    {
        while (true)
        {
            var actions = new List<(string Label, Func<Task<FavoritesPick?>> Run, bool Closes)>();
            if (!missing)
            {
                actions.Add((FavoritesText.OpenInViewerRow, () => Task.FromResult<FavoritesPick?>(new(FavoritesAct.OpenViewer, null, item)), true));
                actions.Add((FavoritesText.OpenInThumbsRow, () => Task.FromResult<FavoritesPick?>(new(FavoritesAct.OpenThumbs, null, item)), true));
                actions.Add((FavoritesText.AttachOneRow, () => Task.FromResult<FavoritesPick?>(new(FavoritesAct.AttachOne, null, item)), true));
                actions.Add((FavoritesText.CopyOneRow, () => Task.FromResult<FavoritesPick?>(new(FavoritesAct.CopyOne, null, item)), true));
                if (_comfyOffered)
                {
                    actions.Add((FavoritesText.ComfyInputRow, () => Task.FromResult<FavoritesPick?>(new(FavoritesAct.ComfyInput, null, item)), true));
                }
            }

            actions.Add((FavoritesText.CategoriesRow, async () => { await TagAsync(item, cancellationToken).ConfigureAwait(false); return null; }, false));
            actions.Add((FavoritesText.EditNoteRow, async () => { await NoteAsync(item, cancellationToken).ConfigureAwait(false); return null; }, false));
            actions.Add((FavoritesText.RemoveRow, async () => { await RemoveAsync(item, cancellationToken).ConfigureAwait(false); return null; }, false));
            var page = new MenuPage(FavoritesText.RowTitle(item.Name, missing), actions.Select(a => Markup.Escape(a.Label)).ToList(), FavoritesText.ActionKeys)
            {
                Footer = (_, _) => new MenuFooter(item.FullPath),
            };
            if (await _pane.PickAsync(page, 0, cancellationToken).ConfigureAwait(false) is not { Row: >= 0 } pick || pick.Row >= actions.Count)
            {
                return null;
            }

            var chosen = actions[pick.Row];
            var result = await chosen.Run().ConfigureAwait(false);
            if (chosen.Closes || result is not null)
            {
                return result;
            }

            if (chosen.Label == FavoritesText.RemoveRow && _store().Snapshot().ById(item.Id) is null)
            {
                return null;   // unmarked: back to the list
            }

            item = _store().Snapshot().ById(item.Id) ?? item;
        }
    }

    // Suggest (Y1): the set's present pictures to the screen's request, then a page per picture to take the suggestions (all checked to start;
    // a new name made only when taken). Esc stops the rest.
    private async Task SuggestAsync(IEnumerable<FavoriteItem> set, HashSet<string> missing, CancellationToken cancellationToken)
    {
        if (Suggest is null)
        {
            _pane.Error(FavoritesText.SuggestUnavailable);
            return;
        }

        var asked = set.Where(i => !missing.Contains(i.Id)).ToList();
        if (asked.Count == 0)
        {
            _pane.Error(FavoritesText.SuggestNothing);
            return;
        }

        _pane.Close();
        var got = await Suggest(asked, cancellationToken).ConfigureAwait(false);
        if (got.Found.Count == 0)
        {
            _pane.Error(got.Error ?? FavoritesText.SuggestNone);
            return;
        }

        int taken = 0;
        int made = 0;
        bool stopped = false;
        for (int at = 0; at < got.Found.Count && !stopped; at++)
        {
            var (item, names) = (got.Found[at].Item, got.Found[at].Categories);
            var checks = names.Select(_ => true).ToArray();
            int cursor = names.Count;
            while (true)
            {
                var existing = _store().Snapshot();
                var rows = names.Select((n, i) => Markup.Escape((checks[i] ? FavoritesText.CheckOn : FavoritesText.CheckOff) + n + (existing.Category(n) is null ? FavoritesText.SuggestNewMark : ""))).ToList();
                rows.Add(Markup.Escape(FavoritesText.SuggestAcceptRow));
                var page = new MenuPage(FavoritesText.SuggestTitle(item.Name, at + 1, got.Found.Count), rows, FavoritesText.SuggestKeys) { SpaceToggles = true };
                if (await _pane.PickAsync(page, cursor, cancellationToken).ConfigureAwait(false) is not { Row: >= 0 } pick)
                {
                    stopped = true;
                    break;
                }

                cursor = pick.Row;
                if (pick.Row < names.Count)
                {
                    checks[pick.Row] = !checks[pick.Row];
                    continue;
                }

                bool any = false;
                for (int i = 0; i < names.Count; i++)
                {
                    if (!checks[i])
                    {
                        continue;
                    }

                    if (_store().Snapshot().Category(names[i]) is null)
                    {
                        var outcome = _store().AddCategory(names[i]);
                        if (outcome != FavoriteOutcome.Done)
                        {
                            _pane.Error(FavoritesText.Refusal(outcome, names[i]) ?? outcome.ToString());
                            continue;
                        }

                        made++;
                    }

                    any |= _store().SetCategory(item.FullPath, names[i], on: true) is FavoriteOutcome.Done or FavoriteOutcome.Unchanged;
                }

                taken += any ? 1 : 0;
                break;
            }
        }

        _pane.Close();
        _pane.Notice(FavoritesText.SuggestDone(taken, made, stopped));
    }

    // The checkbox page of categories for one picture (Space toggles; Enter on "+ New category…" makes one and checks it).
    private async Task TagAsync(FavoriteItem item, CancellationToken cancellationToken)
    {
        int cursor = 0;
        while (true)
        {
            var snapshot = _store().Snapshot();
            var on = snapshot.CategoriesOf(item.FullPath);
            var names = snapshot.Categories.Select(c => c.Name).ToList();
            var rows = names.Select(n => Markup.Escape((on.Contains(n, StringComparer.OrdinalIgnoreCase) ? FavoritesText.CheckOn : FavoritesText.CheckOff) + n)).ToList();
            rows.Add(Markup.Escape(FavoritesText.NewCategoryRow));
            var page = new MenuPage(FavoritesText.TagTitle(item.Name), rows, FavoritesText.TagKeys) { SpaceToggles = true };
            if (await _pane.PickAsync(page, cursor, cancellationToken).ConfigureAwait(false) is not { Row: >= 0 } pick)
            {
                return;
            }

            cursor = pick.Row;
            if (pick.Row == names.Count)
            {
                if (await TypeAsync(page, pick.Row, "", FavoritesText.NewCategoryTitle, cancellationToken).ConfigureAwait(false) is { Length: > 0 } typed)
                {
                    var made = _store().AddCategory(typed);
                    if (made != FavoriteOutcome.Done)
                    {
                        _pane.Error(FavoritesText.Refusal(made, typed.Trim()) ?? made.ToString());
                        continue;
                    }

                    Say(_store().SetCategory(item.FullPath, typed.Trim(), on: true), typed.Trim());
                }

                continue;
            }

            if (pick.Row < names.Count && (pick.Toggle || pick.Button < 0))
            {
                string name = names[pick.Row];
                bool now = !on.Contains(name, StringComparer.OrdinalIgnoreCase);
                Say(_store().SetCategory(item.FullPath, name, now), name);
                if (!pick.Toggle)
                {
                    continue;
                }
            }
        }
    }

    private async Task NoteAsync(FavoriteItem item, CancellationToken cancellationToken)
    {
        var page = new MenuPage(FavoritesText.NoteTitle(item.Name), [Markup.Escape(item.Favorite.Note ?? "")], SettingsMenu.EditKeys);
        if (await TypeAsync(page, 0, item.Favorite.Note ?? "", FavoritesText.NoteTitle(item.Name), cancellationToken, allowEmpty: true).ConfigureAwait(false) is { } typed)
        {
            var outcome = _store().SetNote(item.Id, typed);
            if (outcome is FavoriteOutcome.Done or FavoriteOutcome.Unchanged)
            {
                _pane.Notice(FavoritesText.NoteSaved(item.Name, PictureFavorites.CleanNote(typed) ?? ""));
            }
            else
            {
                _pane.Error(FavoritesText.Refusal(outcome, item.Name) ?? outcome.ToString());
            }
        }
    }

    private async Task RemoveAsync(FavoriteItem item, CancellationToken cancellationToken)
    {
        if (await ConfirmAsync(FavoritesText.RemovePrompt(item.Name), cancellationToken).ConfigureAwait(false))
        {
            var outcome = _store().Remove(item.Id);
            if (outcome == FavoriteOutcome.Done)
            {
                _pane.Notice(FavoritesText.Unmarked(item.Name));
            }
            else
            {
                _pane.Error(FavoritesText.Refusal(outcome, item.Name) ?? outcome.ToString());
            }
        }
        else
        {
            _pane.Notice(ChatScreen.KeptNotice);
        }
    }

    private async Task RemoveMissingAsync(HashSet<string> missing, CancellationToken cancellationToken)
    {
        if (missing.Count == 0)
        {
            _pane.Notice(FavoritesText.NoneMissing);
            return;
        }

        if (!await ConfirmAsync(FavoritesText.RemoveMissingPrompt(missing.Count), cancellationToken).ConfigureAwait(false))
        {
            _pane.Notice(ChatScreen.KeptNotice);
            return;
        }

        var outcome = _store().RemoveMissing(missing, out int removed);
        _pane.Notice(outcome is FavoriteOutcome.Done or FavoriteOutcome.Unchanged ? FavoritesText.RemovedMissing(removed) : FavoritesText.Refusal(outcome, "") ?? outcome.ToString());
    }

    // Duplicates: Enter on one keeps it, folding the others' categories and notes in and unmarking them (no file deleted).
    private async Task KeepOneAsync(FavoriteItem item, IReadOnlyList<FavoriteItem> duplicates, HashSet<string> missing, CancellationToken cancellationToken)
    {
        var twins = duplicates.Where(d => d.Id != item.Id && d.Favorite.Size == item.Favorite.Size && d.Favorite.Fingerprint == item.Favorite.Fingerprint).ToList();
        if (twins.Count == 0)
        {
            return;
        }

        if (missing.Contains(item.Id) && twins.Exists(t => !missing.Contains(t.Id)))
        {
            _pane.Error(FavoritesText.KeepOneMissing);   // review #98: the gone one would be kept and the one there unmarked
            return;
        }

        if (await ConfirmAsync(FavoritesText.KeepOnePrompt(item.Name, twins.Count), cancellationToken).ConfigureAwait(false))
        {
            var outcome = _store().KeepOne(item.Id, twins.Select(t => t.Id).ToList());
            _pane.Notice(outcome == FavoriteOutcome.Done ? FavoritesText.KeptOne(item.Name, twins.Count) : FavoritesText.Refusal(outcome, item.Name) ?? outcome.ToString());
        }
    }

    private async Task<FavoritesAlbum?> AskAlbumAsync(CancellationToken cancellationToken)
    {
        var page = new MenuPage(FavoritesText.AlbumTitle, [Markup.Escape(FavoritesText.AlbumPdfRow), Markup.Escape(FavoritesText.AlbumDocxRow)], FavoritesText.ActionKeys);
        return await _pane.PickAsync(page, 0, cancellationToken).ConfigureAwait(false) switch
        {
            { Row: 0 } => FavoritesAlbum.Pdf,
            { Row: 1 } => FavoritesAlbum.Docx,
            _ => null,
        };
    }

    // ── The Categories page ──

    /// <summary>
    /// The Categories page: <c>+ New category…</c> first, then a row per category (its count and note) in the user's order, which
    /// Shift+↑↓ sets. Del deletes after a yes; Enter: Rename…, Edit note…, Show its pictures, Merge into…, Delete. Returns the category
    /// to show (Show its pictures), or null back to the pane.
    /// </summary>
    public async Task<string?> CategoriesAsync(CancellationToken cancellationToken)
    {
        int cursor = 0;
        while (true)
        {
            var snapshot = _store().Snapshot();
            var categories = snapshot.Categories;
            var rows = new List<string> { Markup.Escape(FavoritesText.NewCategoryRow) };
            rows.AddRange(categories.Select(c => Markup.Escape(FavoritesText.CategoryRow(c.Name, snapshot.Set(c.Name)?.Count ?? 0, c.Note))));
            var page = new MenuPage(FavoritesText.CategoriesTitle, rows, FavoritesText.CategoriesKeys)
            {
                Moves = categories.Count > 1,
                Removes = categories.Count > 0,
                Footer = (_, row) => row >= 1 && row <= categories.Count ? new MenuFooter(FavoritesText.CategoryFooter(snapshot, categories[row - 1].Name)) : null,
            };
            if (await _pane.PickAsync(page, cursor, cancellationToken).ConfigureAwait(false) is not { } pick)
            {
                return null;
            }

            cursor = Math.Max(0, pick.Row);
            if (pick.Row == 0)
            {
                if (pick.Move == 0 && !pick.Remove && await TypeAsync(page, 0, "", FavoritesText.NewCategoryTitle, cancellationToken).ConfigureAwait(false) is { Length: > 0 } typed)
                {
                    var outcome = _store().AddCategory(typed);
                    if (outcome == FavoriteOutcome.Done)
                    {
                        _pane.Notice(FavoritesText.CategoryMade(typed.Trim()));
                        cursor = _store().Snapshot().Categories.Count;
                    }
                    else
                    {
                        _pane.Error(FavoritesText.Refusal(outcome, typed.Trim()) ?? outcome.ToString());
                    }
                }

                continue;
            }

            if (pick.Row < 1 || pick.Row > categories.Count)
            {
                continue;
            }

            var category = categories[pick.Row - 1];
            if (pick.Move != 0)
            {
                if (_store().MoveCategory(category.Name, pick.Move) == FavoriteOutcome.Done)
                {
                    cursor = Math.Clamp(PictureFavoritesIndex(category.Name) + 1, 1, categories.Count);
                }

                continue;
            }

            if (pick.Remove)
            {
                await DeleteCategoryAsync(category.Name, cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (await CategoryActionsAsync(page, pick.Row, category, cancellationToken).ConfigureAwait(false) is { } show)
            {
                return show;
            }
        }
    }

    private int PictureFavoritesIndex(string name) =>
        _store().Snapshot().Categories.Select((c, i) => (c, i)).FirstOrDefault(x => string.Equals(x.c.Name, name, StringComparison.OrdinalIgnoreCase)).i;

    // A category action's row (2026-11-29: named, as TaskConfigFile.EditRow is, when Clear its pictures… went in before Delete).
    private const int RenameAction = 0;
    private const int NoteAction = 1;
    private const int ShowAction = 2;
    private const int MergeAction = 3;
    private const int ClearAction = 4;
    private const int DeleteAction = 5;

    /// <summary>A category's actions in their rows' order (<see cref="RenameAction"/> … <see cref="DeleteAction"/>).</summary>
    internal static readonly IReadOnlyList<string> CategoryActionLabels =
        [FavoritesText.RenameRow, FavoritesText.EditNoteRow, FavoritesText.ShowPicturesRow, FavoritesText.MergeRow, FavoritesText.ClearPicturesRow, FavoritesText.DeleteCategoryRow];

    // A category's actions: Rename…, Edit note…, Show its pictures, Merge into…, Clear its pictures… (2026-11-29), Delete. The category to
    // show, or null.
    private async Task<string?> CategoryActionsAsync(MenuPage parent, int row, FavoriteCategory category, CancellationToken cancellationToken)
    {
        var page = new MenuPage(FavoritesText.CategoryTitle(category.Name), CategoryActionLabels.Select(Markup.Escape).ToList(), FavoritesText.ActionKeys);
        if (await _pane.PickAsync(page, 0, cancellationToken).ConfigureAwait(false) is not { Row: >= 0 } pick || pick.Row >= CategoryActionLabels.Count)
        {
            return null;
        }

        switch (pick.Row)
        {
            case RenameAction:
                if (await TypeAsync(parent, row, category.Name, FavoritesText.RenameTitle(category.Name), cancellationToken).ConfigureAwait(false) is { Length: > 0 } typed)
                {
                    string to = typed.Trim();
                    var outcome = _store().RenameCategory(category.Name, to);
                    if (outcome == FavoriteOutcome.Duplicate)
                    {
                        // The other went meanwhile (review #44): said, never a null dereference.
                        if (_store().Snapshot().Category(to)?.Name is { } other)
                        {
                            await MergeAsync(category.Name, other, cancellationToken).ConfigureAwait(false);
                        }
                        else
                        {
                            _pane.Error(FavoritesText.CategoryGone(to));
                        }
                    }
                    else if (outcome == FavoriteOutcome.Done)
                    {
                        Renamed?.Invoke(category.Name, to);
                        _pane.Notice(FavoritesText.Renamed(category.Name, to));
                    }
                    else if (outcome != FavoriteOutcome.Unchanged)
                    {
                        _pane.Error(FavoritesText.Refusal(outcome, to) ?? outcome.ToString());
                    }
                }

                return null;
            case NoteAction:
                if (await TypeAsync(parent, row, category.Note ?? "", FavoritesText.NoteTitle(category.Name), cancellationToken, allowEmpty: true).ConfigureAwait(false) is { } note)
                {
                    var outcome = _store().SetCategoryNote(category.Name, note);
                    if (outcome is not (FavoriteOutcome.Done or FavoriteOutcome.Unchanged))
                    {
                        _pane.Error(FavoritesText.Refusal(outcome, category.Name) ?? outcome.ToString());
                    }
                }

                return null;
            case ShowAction:
                return category.Name;
            case MergeAction:
            {
                var others = _store().Snapshot().Categories.Where(c => !string.Equals(c.Name, category.Name, StringComparison.OrdinalIgnoreCase)).Select(c => c.Name).ToList();
                if (others.Count == 0)
                {
                    _pane.Error(FavoritesText.NothingToMergeInto);
                    return null;
                }

                var into = new MenuPage(FavoritesText.MergeTitle(category.Name), others.Select(Markup.Escape).ToList(), FavoritesText.ActionKeys);
                if (await _pane.PickAsync(into, 0, cancellationToken).ConfigureAwait(false) is { Row: >= 0 } chosen && chosen.Row < others.Count)
                {
                    await MergeAsync(category.Name, others[chosen.Row], cancellationToken).ConfigureAwait(false);
                }

                return null;
            }

            case ClearAction:
                await ClearAsync(category.Name, cancellationToken).ConfigureAwait(false);
                return null;
            case DeleteAction:
            default:
                await DeleteCategoryAsync(category.Name, cancellationToken).ConfigureAwait(false);
                return null;
        }
    }

    /// <summary>
    /// <c>/favorites clear</c> in the pane (2026-11-29, the user's ask): the tab's set (null: every favorite) or a category's, asked with its
    /// counts first (<see cref="PictureFavorites.ClearCounts"/>), then cleared in one write and said with what the clear itself did. Nothing to
    /// clear is said with no question; a No is <see cref="ChatScreen.KeptNotice"/>.
    /// </summary>
    private async Task ClearAsync(string? category, CancellationToken cancellationToken)
    {
        var counts = PictureFavorites.ClearCounts(_store().Snapshot(), category);
        if (counts is not { } c)
        {
            _pane.Error(FavoritesText.CategoryGone(category!));
            return;
        }

        if (c.Unmarked + c.Kept == 0)
        {
            _pane.Notice(FavoritesText.NothingToClear(category));
            return;
        }

        if (!await ConfirmAsync(FavoritesText.ClearQuestion(category, c.Unmarked, c.Kept), cancellationToken).ConfigureAwait(false))
        {
            _pane.Notice(ChatScreen.KeptNotice);
            return;
        }

        int unmarked, kept = 0;
        var outcome = category is null ? _store().ClearAll(out unmarked) : _store().ClearCategory(category, out unmarked, out kept);
        if (outcome is FavoriteOutcome.Done or FavoriteOutcome.Unchanged)
        {
            _pane.Notice(outcome == FavoriteOutcome.Done ? FavoritesText.Cleared(category, unmarked, kept) : FavoritesText.NothingToClear(category));
        }
        else
        {
            _pane.Error(FavoritesText.Refusal(outcome, category ?? FavoritesCommand.AllWord) ?? outcome.ToString());
        }
    }

    private async Task MergeAsync(string from, string into, CancellationToken cancellationToken)
    {
        int count = _store().Snapshot().Set(from)?.Count ?? 0;
        if (!await ConfirmAsync(FavoritesText.MergePrompt(from, into, count), cancellationToken).ConfigureAwait(false))
        {
            _pane.Notice(ChatScreen.KeptNotice);
            return;
        }

        var outcome = _store().MergeCategory(from, into);
        if (outcome == FavoriteOutcome.Done)
        {
            Renamed?.Invoke(from, into);
            _pane.Notice(FavoritesText.Merged(from, into));
        }
        else
        {
            _pane.Error(FavoritesText.Refusal(outcome, from) ?? outcome.ToString());
        }
    }

    private async Task DeleteCategoryAsync(string name, CancellationToken cancellationToken)
    {
        var snapshot = _store().Snapshot();
        var set = snapshot.Set(name) ?? [];
        int alone = set.Count(i => i.Favorite.Categories.Count == 1);
        if (!await ConfirmAsync(FavoritesText.DeleteCategoryPrompt(name, set.Count, alone), cancellationToken).ConfigureAwait(false))
        {
            _pane.Notice(ChatScreen.KeptNotice);
            return;
        }

        var outcome = _store().DeleteCategory(name);
        if (outcome == FavoriteOutcome.Done)
        {
            Deleted?.Invoke(name);
            _pane.Notice(FavoritesText.CategoryDeleted(name));
        }
        else
        {
            _pane.Error(FavoritesText.Refusal(outcome, name) ?? outcome.ToString());
        }
    }

    // ── Shared ──

    private void Say(FavoriteOutcome outcome, string name)
    {
        if (outcome is not (FavoriteOutcome.Done or FavoriteOutcome.Unchanged))
        {
            _pane.Error(FavoritesText.Refusal(outcome, name) ?? outcome.ToString());
        }
    }

    private async Task<string?> TypeAsync(MenuPage page, int row, string initial, string title, CancellationToken cancellationToken, bool allowEmpty = false)
    {
        if (_input is null)
        {
            _pane.Error(FavoritesText.NeedsInput);
            return null;
        }

        var typed = await _pane.EditAsync(page with { Title = title, Hint = SettingsMenu.EditKeys }, row, _input, initial, allowEmpty, cancellationToken).ConfigureAwait(false);
        return typed is InputResult.Submitted { Text: var text } ? text.Trim() : null;
    }

    private async Task<bool> ConfirmAsync(string question, CancellationToken cancellationToken)
    {
        var page = new MenuPage(question, SettingsMenu.ConfirmRows, SettingsMenu.ConfirmKeys) { Hotkeys = SettingsMenu.ConfirmHotkeys };
        var picked = await _pane.PickAsync(page, 0, cancellationToken).ConfigureAwait(false);
        return picked is { Row: 1 };
    }

    /// <summary>The plain list without a pane: <see cref="FavoritesCommand.Printed"/>.</summary>
    public static IReadOnlyList<string> Lines(FavoritesSnapshot snapshot, string? category) => FavoritesCommand.Printed(snapshot, category);

    internal static string Count(int n) => n.ToString(CultureInfo.InvariantCulture);
}

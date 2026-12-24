using NeonSidekick.Shopping;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// <c>/shopping</c>'s pane (2026-10-11, the user's ask: a checklist to shop from): the list walked through the active store on a
/// <see cref="MenuPane"/> page — each aisle or zone a heading (<see cref="SectionRule"/>) over its lines in the store's order, the
/// unplaced after, the ticked last and dim. Enter or Space ticks or unticks the highlighted line; the buttons (a click or their key)
/// add lines (typed, or the recently bought, <see cref="AddAsync"/>), place the highlighted one (<see cref="PlaceAsync"/>), rename it,
/// remove it, tick (or untick) every line, clear the ticked lines and open the stores' manager; + and - change its quantity. Nothing
/// asks: a line removed is added again, a bought one is ticked. The list is read again after every act (the model may change it
/// meanwhile), the cursor kept on the same line. An empty list shows its one dim row with the same bar, so add works on it. Delete is
/// remove (2026-10-16, the user's ask, <see cref="MenuPage.Removes"/>), unasked as remove is; on the add page it forgets a bought line. The
/// <see cref="YouTubeSavedMenu"/> shape; without the pane the screen prints the list instead.
/// </summary>
internal sealed class ShoppingMenu
{
    /// <summary>
    /// The page's buttons, in the order drawn, each with its glyph (2026-10-11, the user's asks and picks): add, place, rename, del, tick
    /// all (<c>☐  none</c> once every line is ticked, <paramref name="anyOpen"/> false: one key, <c>a</c>, either way), clear, the stores.
    /// + and - change the quantity with no button drawn (<see cref="MenuButton.Hidden"/>, last: the title row ran out of room). Pinned.
    /// </summary>
    public static IReadOnlyList<MenuButton> ButtonsFor(bool anyOpen) =>
    [
        new(ShoppingText.AddButton, ShoppingText.AddKey),
        new(ShoppingText.PlaceButton, ShoppingText.PlaceKey),
        new(ShoppingText.RenameButton, ShoppingText.RenameKey),
        new(ShoppingText.RemoveButton, null),   // Del alone removes (2026-11-29); the button a click
        new(anyOpen ? ShoppingText.TickAllButton : ShoppingText.UntickAllButton, ShoppingText.TickAllKey),
        new(ShoppingText.ClearButton, ShoppingText.ClearKey),
        new(ShoppingText.StoreButton, ShoppingText.StoreKey),
        new(ShoppingText.MoreButton, ShoppingText.MoreKey) { Hidden = true },
        new(ShoppingText.LessButton, ShoppingText.LessKey) { Hidden = true },
    ];

    private const int Add = 0;
    private const int Place = 1;
    private const int Rename = 2;
    private const int Remove = 3;
    private const int TickAll = 4;
    private const int ClearTicked = 5;
    private const int Store = 6;
    private const int More = 7;
    private const int Less = 8;

    /// <summary>The add page's button: forget a line bought before. Pinned.</summary>
    public static readonly IReadOnlyList<MenuButton> AddButtons = [new(ShoppingText.ForgetButton, ShoppingText.ForgetKey)];

    private readonly ShoppingList _list;
    private readonly MenuPane _pane;
    private readonly Func<CancellationToken, Task<bool>>? _manageStores;
    private readonly bool _closeWhenDone;
    private readonly InputLine? _input;
    private readonly TimeZoneInfo _zone;
    private readonly TimeProvider? _time;

    /// <summary>How often an open list looks for a change made elsewhere (2026-10-15).</summary>
    public static readonly TimeSpan WatchEvery = TimeSpan.FromSeconds(1);

    /// <param name="list">The list's operations over the loaded profile's store.</param>
    /// <param name="pane">The menu host in the bottom pane.</param>
    /// <param name="manageStores">The stores' manager the store button opens (2026-10-11, <see cref="SettingsMenu.ManageShoppingStoresAsync"/>); null: a plain picker of the stores.</param>
    /// <param name="closeWhenDone">Whether ESC closes the pane (the <c>/shopping</c> pane's own); false under a host that drew it, the <c>Shopping list</c> row of <c>/tools</c> (2026-10-11), whose page comes back.</param>
    /// <param name="input">The input row a rename or a new item is typed on (2026-10-11); null: they say so.</param>
    /// <param name="zone">The zone the recently bought's dates are shown in.</param>
    /// <param name="time">
    /// The clock the open list is re-read on (2026-10-15): once a second it compares the store and the list with what it drew, and on a change from
    /// elsewhere (the Web UI's page, the model's tools) draws again where it stood. Null watches nothing.
    /// </param>
    public ShoppingMenu(ShoppingList list, MenuPane pane, Func<CancellationToken, Task<bool>>? manageStores = null, bool closeWhenDone = true, InputLine? input = null, TimeZoneInfo? zone = null, TimeProvider? time = null)
    {
        _time = time;
        _input = input;
        _manageStores = manageStores;
        _closeWhenDone = closeWhenDone;
        _zone = zone ?? TimeZoneInfo.Local;
        _list = list ?? throw new ArgumentNullException(nameof(list));
        _pane = pane ?? throw new ArgumentNullException(nameof(pane));
    }

    /// <summary>
    /// What the open list shows, as a key (2026-10-15): the active store, its placements and every line's state; another means it changed elsewhere.
    /// The placements since 2026-11-06 (the user's call): a place made elsewhere moves a line without changing the line itself, so the Web UI's ⌖ place
    /// and the model's <c>shopping_place</c> left an open pane drawn as it was. A fact's term and kind decide which lines it places, so they count too.
    /// Since 2026-11-07 (the code review) everything else the pane draws from the file: the store's name (the pane's label), its locations and
    /// sections (the headings and their walk order) and each line's note.
    /// </summary>
    private string ListKey()
    {
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        var store = _list.Store;
        var active = store.ActiveStore();
        var key = new System.Text.StringBuilder();
        if (active is not null)
        {
            key.Append(invariant, $"{active.Id}:{active.Name}|");
            foreach (var p in store.Placements(active.Id))
            {
                key.Append(invariant, $"{p.Id}:{p.Term}:{p.Kind}:{p.LocationId}:{p.SectionId}:{p.Source},");
            }

            key.Append('|');
            foreach (var l in store.Locations(active.Id))
            {
                key.Append(invariant, $"{l.Id}:{l.Label}:{l.SectionId}:{l.Walk},");
            }

            key.Append('|');
            foreach (var s in store.Sections(active.Id))
            {
                key.Append(invariant, $"{s.Id}:{s.Name},");
            }
        }

        key.Append('|');
        foreach (var i in store.Items())
        {
            key.Append(invariant, $"{i.Id}{(i.Checked ? "+" : "-")}{i.Quantity}:{i.Name}:{i.Note},");
        }

        return key.ToString();
    }

    /// <summary>
    /// Watches the file every <see cref="WatchEvery"/> while a pick waits, and ends it (the page's <c>stale</c> token) when the key differs from
    /// <paramref name="drawn"/>; nothing without a clock. Ends quietly with the pick. The key is built only when the store's
    /// <see cref="ShoppingStore.ChangeStamp"/> (or the store itself, a profile switch) moved from <paramref name="seen"/>, read before
    /// <paramref name="drawn"/> was, so a write in between still redraws (2026-11-07, the code review: it read the whole list each second).
    /// </summary>
    private async Task Watch(string drawn, (ShoppingStore Store, (long, long)? Stamp) seen, CancellationTokenSource stale, CancellationToken cancellationToken)
    {
        if (_time is null)
        {
            return;
        }

        try
        {
            using var both = CancellationTokenSource.CreateLinkedTokenSource(stale.Token, cancellationToken);
            while (true)
            {
                await Task.Delay(WatchEvery, _time, both.Token).ConfigureAwait(false);
                var now = Seen();
                if (ReferenceEquals(now.Store, seen.Store) && Equals(now.Stamp, seen.Stamp))
                {
                    continue;
                }

                seen = now;
                if (!string.Equals(ListKey(), drawn, StringComparison.Ordinal))
                {
                    await stale.CancelAsync().ConfigureAwait(false);
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The pick ended, or the change was found.
        }
    }

    /// <summary>The store on show and its change stamp, for <see cref="Watch"/>.</summary>
    private (ShoppingStore Store, (long, long)? Stamp) Seen()
    {
        var store = _list.Store;
        return (store, store.ChangeStamp());
    }

    /// <summary>The page's rows over <paramref name="view"/>: markup, the headings' indexes, and the line each row stands for (null on a heading).</summary>
    public static (List<string> Rows, HashSet<int> Headings, List<ShopItem?> Items) Rows(ShopView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        var rows = new List<string>();
        var headings = new HashSet<int>();
        var items = new List<ShopItem?>();
        void Gap()
        {
            // A blank row over a heading that follows rows (2026-12-20), no stop as the headings are none.
            if (rows.Count > 0)
            {
                rows.Add("");
                items.Add(null);
            }
        }

        foreach (var group in view.Groups)
        {
            Gap();
            headings.Add(rows.Count);
            rows.Add(SectionRule.Markup(ShoppingText.Heading(group)));
            items.Add(null);
            foreach (var placed in group.Items)
            {
                rows.Add(Markup.Escape(ShoppingText.PaneRow(placed.Item, placed.Place.IsGuess)));
                items.Add(placed.Item);
            }
        }

        if (view.Ticked.Count > 0)
        {
            Gap();
            headings.Add(rows.Count);
            rows.Add(SectionRule.Markup(ShoppingText.TickedHeading));
            items.Add(null);
            foreach (var item in view.Ticked)
            {
                rows.Add(Theme.DimMarkup(ShoppingText.PaneRow(item, guess: false)));
                items.Add(item);
            }
        }

        return (rows, headings, items);
    }

    /// <summary>Shows the list until ESC.</summary>
    public async Task ShowAsync(CancellationToken cancellationToken)
    {
        long? on = null;
        try
        {
            while (true)
            {
                // The key before the view (2026-10-19, the review: taken after, a change made in between counted as drawn and never redrew): a
                // change in between now costs one redraw at most. The watch's stamp before the key (2026-11-07), for the same reason.
                var seen = Seen();
                string drawn = ListKey();
                var shop = _list.StoreFor(null, out _);
                var view = _list.View(shop);
                var (rows, headings, items) = Rows(view);
                bool empty = rows.Count == 0;
                if (empty)
                {
                    // The empty list: one dim row and the same bar, so add (and the stores) work on it (2026-10-11).
                    rows = [Theme.DimMarkup(ShoppingText.EmptyList)];
                    items = [null];
                }

                int cursor = on is { } id ? items.FindIndex(i => i?.Id == id) : -1;
                cursor = cursor >= 0 ? cursor : Math.Max(0, items.FindIndex(i => i is not null));
                int guesses = view.Groups.Sum(g => g.Items.Count(p => p.Place.IsGuess));
                var page = new MenuPage(ShoppingText.PaneLabel(shop), rows, ShoppingText.PaneKeys)
                {
                    Buttons = ButtonsFor(view.Groups.Count > 0),
                    Headings = headings,
                    SpaceToggles = true,
                    Caption = ShoppingText.PaneCaption(view.Groups.Sum(g => g.Items.Count), view.Ticked.Count, guesses),
                    Removes = items.Any(i => i is not null),   // Delete is remove (2026-10-16); a heading is never a stop
                    Placeholder = empty,   // the empty list's one line
                };
                MenuPick? picked;
                using (var stale = new CancellationTokenSource())
                {
                    var watching = Watch(drawn, seen, stale, cancellationToken);
                    try
                    {
                        picked = await _pane.PickAsync(page, cursor, cancellationToken, stale: stale.Token).ConfigureAwait(false);
                    }
                    finally
                    {
                        await stale.CancelAsync().ConfigureAwait(false);
                        await watching.ConfigureAwait(false);
                    }
                }

                if (picked is not { } pick)
                {
                    return;
                }

                var item = pick.Row >= 0 && pick.Row < items.Count ? items[pick.Row] : null;
                if (pick.Refresh)
                {
                    on = item?.Id ?? on;   // changed elsewhere: drawn again where it stood
                    continue;
                }

                on = item?.Id ?? on;
                switch (pick.Remove ? Remove : pick.Button)   // Delete is remove, before a no-button pick ticks
                {
                    case Add:
                        await AddAsync(cancellationToken).ConfigureAwait(false);
                        break;
                    case Place when item is not null:
                        await PlaceAsync(shop, item, cancellationToken).ConfigureAwait(false);
                        break;
                    case TickAll:
                    {
                        // Tick all while a line is left open, untick all once none is (the button's title said which).
                        bool tick = view.Groups.Count > 0;
                        Say(_list.CheckAll(tick) is { } changed ? ShoppingText.CheckedAll(changed, tick) : "Error: " + ShoppingText.WriteFailed);
                        break;
                    }

                    case ClearTicked:
                        Say(_list.Clear(all: false) is { } cleared ? ShoppingText.Cleared(cleared, all: false) : "Error: " + ShoppingText.WriteFailed);
                        break;
                    case Store when _manageStores is not null:
                        await _manageStores(cancellationToken).ConfigureAwait(false);
                        break;
                    case Store:
                        await PickStoreAsync(shop, cancellationToken).ConfigureAwait(false);
                        break;
                    case More or Less when item is not null:
                        // In long (2026-10-19, the code review): a stored int.MaxValue wrapped round to 1 on +.
                        int quantity = (int)Math.Clamp((long)item.Quantity + (pick.Button == More ? 1 : -1), 1, int.MaxValue);
                        Say(_list.SetQuantity(item, quantity) ? ShoppingText.Line(item with { Quantity = quantity }) : "Error: " + ShoppingText.WriteFailed);
                        break;
                    case Rename when item is not null:
                        if (await TypeAsync(page, pick.Row, item.Name, cancellationToken).ConfigureAwait(false) is { } renamed && renamed != item.Name)
                        {
                            Say(_list.RenameItem(item, renamed));
                        }

                        break;
                    case Remove when item is not null:
                        Say(_list.Remove(item) ? ShoppingText.Removed(item) : "Error: " + ShoppingText.WriteFailed);
                        // The cursor to the line after it (or before, at the end).
                        int next = items.FindIndex(pick.Row + 1, i => i is not null);
                        on = next >= 0 ? items[next]!.Id : items.Take(pick.Row).LastOrDefault(i => i is not null)?.Id;
                        break;
                    case < 0 when item is not null:
                        Say(_list.Check(item, !item.Checked) ? ShoppingText.Checked(item, !item.Checked) : "Error: " + ShoppingText.WriteFailed);
                        break;
                }
            }
        }
        finally
        {
            if (_closeWhenDone)
            {
                _pane.Close();
            }
        }
    }

    /// <summary>
    /// The add page (2026-10-11, the user's ask: re-add what is bought every week): <see cref="ShoppingText.AddItemRow"/> types new lines
    /// (commas between, a quantity leading or trailing), then what was bought before and is not on the list now, the most often first,
    /// filtered by typing; Enter adds the line at its last quantity and the page stays, ESC back. The forget button drops a bought line.
    /// <c>/shopping add</c> with nothing after opens it straight. The pane stays open for the caller.
    /// </summary>
    public async Task AddAsync(CancellationToken cancellationToken)
    {
        string filter = "";
        int cursor = 0;
        while (true)
        {
            var shop = _list.StoreFor(null, out _);
            var bought = _list.Bought();
            List<int> Holding(string text) => Enumerable.Range(0, bought.Count).Where(i => text.Length == 0 || bought[i].Name.Contains(text, StringComparison.OrdinalIgnoreCase)).ToList();
            var shown = Holding(filter);
            List<string> lines = [.. shown.Select(i => Markup.Escape(ShoppingText.BoughtRow(bought[i], _zone)))];
            if (shown.Count == 0 && filter.Length > 0)
            {
                lines.Add(MenuFilter.NoMatchRow(filter));
            }

            // A rule between the add row and the bought lines (2026-11-24, the user's ask), kept while a filter leaves the no-match row so
            // it doesn't flicker as you type; the cursor and the picks stay items.
            var ruled = RuledRows.Of([[Markup.Escape(ShoppingText.AddItemRow)], lines]);
            var page = new MenuPage(ShoppingText.AddTitle, ruled.Rows, MenuFilter.HintBeforeEsc(ShoppingText.AddKeys, filter))
            {
                Headings = ruled.Headings,
                Buttons = AddButtons,
                Filter = filter,
                Caption = bought.Count == 0 ? ShoppingText.NothingBoughtYet : ShoppingText.BoughtCaption(bought.Count),
                Removes = shown.Count > 0,   // Delete forgets a bought line (2026-10-16); the new-item row is skipped below
            };
            if (await _pane.PickAsync(page, ruled.RowOf(cursor), cancellationToken).ConfigureAwait(false) is not { } pick)
            {
                return;
            }

            if (pick.Filter is { } typed)
            {
                filter = typed;
                cursor = Holding(typed).Count > 0 ? 1 : 0;   // by the text just typed (2026-12-23, the review series' #11), not the rows before it
                continue;
            }

            int item = ruled.ItemOf(pick.Row);
            if (item < 0)
            {
                continue;
            }

            cursor = item;
            var line = item > 0 && item - 1 < shown.Count ? bought[shown[item - 1]] : null;
            if (pick.Button == 0 || pick.Remove)
            {
                if (line is not null)
                {
                    Say(_list.ForgetBought(line));
                }

                continue;
            }

            if (line is not null)
            {
                Say(_list.Add(line.Name, line.Quantity, shop) is { } one ? ShoppingText.AddedForUser([one], shop) : "Error: " + ShoppingText.WriteFailed);
                continue;
            }

            if (item == 0 && await TypeAsync(page, 0, filter, cancellationToken).ConfigureAwait(false) is { } text)
            {
                var added = new List<ShopAdded>();
                foreach (string entry in ShoppingCommand.Items(text))
                {
                    var (name, quantity) = ShoppingList.ParseLine(entry);
                    if (_list.Add(name, quantity, shop) is { } a)
                    {
                        added.Add(a);
                    }
                }

                Say(added.Count > 0 ? ShoppingText.AddedForUser(added, shop) : "Error: " + ShoppingText.WriteFailed);
                filter = "";
            }
        }
    }

    /// <summary>
    /// The place picker (2026-10-11, the user's ask: a misplaced line fixed without the model): the active store's locations in walk order,
    /// then its sections alone, then <see cref="ShoppingText.ForgetPlaceRow"/> when an item fact of the line's name exists; the cursor on
    /// where the line is now, typing filters. The pick records an item fact of the line's name (the user's), so it lands there now and every
    /// time (<see cref="ShoppingList.PlaceItem"/>).
    /// </summary>
    private async Task PlaceAsync(ShopStore? shop, ShopItem item, CancellationToken cancellationToken)
    {
        if (shop is null)
        {
            Say(ShoppingText.NoStore);
            return;
        }

        var store = _list.Store;
        var locations = store.Locations(shop.Id);
        var sections = store.Sections(shop.Id);
        if (locations.Count == 0 && sections.Count == 0)
        {
            _pane.Notice(ShoppingText.NoLayoutYet(shop));
            return;
        }

        var now = _list.PlaceOf(item.Name, shop);
        var choices = new List<(string Label, ShopLocation? Location, ShopSection? Section, bool Forget)>();
        var places = ShoppingList.PlaceChoices(locations, sections);
        choices.AddRange(places.Select(c => (c.Label, c.Location, c.Section, false)));
        if (_list.ItemFacts(shop, item.Name).Count > 0)
        {
            choices.Add((ShoppingText.ForgetPlaceRow, null, null, true));
        }

        string filter = "";
        int cursor = Math.Max(0, ShoppingList.PlaceChoiceIndex(places, sections, now.Location?.Id, now.Section?.Id));
        while (true)
        {
            var shown = Enumerable.Range(0, choices.Count).Where(i => filter.Length == 0 || choices[i].Label.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();
            List<string> rows = shown.Count > 0 ? shown.Select(i => Markup.Escape(choices[i].Label)).ToList() : [MenuFilter.NoMatchRow(filter)];
            var page = new MenuPage(ShoppingText.PlaceTitle(item), rows, MenuFilter.Hint(SettingsMenu.PickKeys, filter)) { Filter = filter };
            if (await _pane.PickAsync(page, Math.Max(0, shown.IndexOf(cursor)), cancellationToken).ConfigureAwait(false) is not { } pick)
            {
                return;
            }

            if (pick.Filter is { } typed)
            {
                filter = typed;
                cursor = -1;
                continue;
            }

            if (pick.Row < 0 || pick.Row >= shown.Count)
            {
                continue;
            }

            var choice = choices[shown[pick.Row]];
            Say(choice.Forget ? _list.ForgetItem(shop, item) : _list.PlaceItem(shop, item, choice.Location, choice.Section));
            return;
        }
    }

    /// <summary>Text typed on the input row under the list (<paramref name="initial"/> to start from); null on ESC or a blank line, or with no input row (said so).</summary>
    private async Task<string?> TypeAsync(MenuPage page, int row, string initial, CancellationToken cancellationToken)
    {
        if (_input is null)
        {
            _pane.Error(ShoppingText.RenameNeedsInput);
            return null;
        }

        var typed = await _pane.EditAsync(page with { Hint = SettingsMenu.EditKeys }, row, _input, initial, allowEmpty: false, cancellationToken).ConfigureAwait(false);
        return typed is InputResult.Submitted { Text: var text } && text.Trim().Length > 0 ? text.Trim() : null;
    }

    /// <summary>The stores on a picker, the active one under the cursor; a pick makes it the list's store. None set up says so.</summary>
    private async Task PickStoreAsync(ShopStore? active, CancellationToken cancellationToken)
    {
        var stores = _list.Store.Stores();
        if (stores.Count == 0)
        {
            _pane.Notice(ShoppingText.NoStoresYet);
            return;
        }

        var page = new MenuPage(ShoppingText.StorePickTitle, stores.Select(s => Markup.Escape(s.Name)).ToList(), SettingsMenu.PickKeys);
        int at = Math.Max(0, stores.ToList().FindIndex(s => s.Id == active?.Id));
        if (await _pane.PickAsync(page, at, cancellationToken).ConfigureAwait(false) is { Row: >= 0 } picked && picked.Row < stores.Count)
        {
            Say(_list.UseStore(stores[picked.Row]));
        }
    }

    private const string ErrorPrefix = "Error: ";

    /// <summary>An answer on the pane's status line: an error as one, anything else a notice.</summary>
    private void Say(string result)
    {
        if (result.StartsWith(ErrorPrefix, StringComparison.Ordinal))
        {
            _pane.Error(result[ErrorPrefix.Length..]);
        }
        else
        {
            _pane.Notice(result);
        }
    }
}

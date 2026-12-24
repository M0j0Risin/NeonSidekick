using NeonSidekick.Settings;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// The Hint bar's and the Tool bar's checklists in two groups (2026-10-13, the user's ask: "any item for the bar can be freely
/// assigned to pin left or right … within either the left or right group, the sort applies freely"): a heading, the items pinned
/// left in their order, a heading, the items pinned right in theirs (<see cref="ItemOrder.Sided"/>). Shift+←/→ pins the cursor's item
/// to the other side (to the right group's start, the left group's end: next to the gap); Shift+↑↓ moves it within its group,
/// crossing into the other at the group's edge; Shift+Home/End to the top or the bottom of its group. The checks, Delete and the
/// title row's buttons are the checklists' as before; <c>⊡ default</c> puts back the sides with the checks and the order. Since 2026-11-07
/// (the user's ask) the Tool bar's and the Performance bar's end with <see cref="ShowBarButton"/>, which hides or shows the bar. The rows'
/// helpers also lay out an order in three groups (later on 2026-10-13, the home bar's On the bar tab, <see cref="PinnedCenterHeading"/>),
/// and the Performance bar's checklist is one in three (later still that day, <see cref="PerfBarChecklist"/>): Shift+←/→ a group over.
/// </summary>
internal sealed partial class SettingsMenu
{
    /// <summary>The checklist's first heading (2026-10-13). Pinned.</summary>
    public const string PinnedLeftHeading = "Pinned left";

    /// <summary>The checklist's second heading (2026-10-13). Pinned.</summary>
    public const string PinnedRightHeading = "Pinned right";

    /// <summary>The middle heading of an order in three groups (later on 2026-10-13, the home bar's picker). Pinned.</summary>
    public const string PinnedCenterHeading = "Pinned center";

    /// <summary>The note on a group's heading while nothing is pinned there (2026-10-13). Pinned.</summary>
    public static string EmptySideNote(bool right) => "none: Shift+" + (right ? "→" : "←") + " pins the item under the cursor here";

    /// <summary>The note on the center's heading while nothing is pinned there (later on 2026-10-13). Pinned.</summary>
    public const string EmptyCenterNote = "none: Shift+← or Shift+→ moves the item under the cursor here";

    /// <summary>The notice when + divider is pressed while a filter is typed (2026-12-23, the review series' #2). Pinned.</summary>
    public const string DividerWaitsNotice = "Clear the filter first (Esc), then add the divider.";

    /// <summary>
    /// The rows of a checklist in groups: <see cref="PinnedLeftHeading"/>'s rule, a <paramref name="label"/> row per left item, then
    /// <see cref="PinnedCenterHeading"/>'s and the center's where there is one (later on 2026-10-13), then <see cref="PinnedRightHeading"/>'s
    /// and the right items'; the headings' indices. Each heading counts its group, and an empty group's says so (<see cref="EmptySideNote"/>,
    /// <see cref="EmptyCenterNote"/>). Pure.
    /// </summary>
    public static (List<string> Rows, HashSet<int> Headings) SidedRows(ItemOrder.Sided groups, Func<string, string> label)
    {
        ArgumentNullException.ThrowIfNull(label);
        var rows = new List<string>(groups.All.Count + 3);
        var headings = new HashSet<int>();
        foreach (var (title, items, empty) in SidedHeadings(groups))
        {
            if (rows.Count > 0)
            {
                rows.Add("");   // a blank row over each heading but the first (2026-12-20)
            }

            headings.Add(rows.Count);
            rows.Add(SectionRule.Markup(title, items.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), items.Count == 0 ? empty : null));
            rows.AddRange(items.Select(label));
        }

        return (rows, headings);
    }

    /// <summary>Each group's heading, items and empty note, left to right (the center's only where there is one). Pure.</summary>
    public static IEnumerable<(string Title, IReadOnlyList<string> Items, string EmptyNote)> SidedHeadings(ItemOrder.Sided groups)
    {
        yield return (PinnedLeftHeading, groups.Left, EmptySideNote(right: false));
        if (groups.Center is { } center)
        {
            yield return (PinnedCenterHeading, center, EmptyCenterNote);
        }

        yield return (PinnedRightHeading, groups.Right, EmptySideNote(right: true));
    }

    /// <summary>The item (an index into <see cref="ItemOrder.Sided.All"/>) on page row <paramref name="row"/> of <see cref="SidedRows"/>; −1 on a heading. Pure.</summary>
    public static int SidedItemAt(ItemOrder.Sided groups, int row)
    {
        int before = 0;
        int top = 0;
        foreach (var items in groups.Groups)
        {
            if (row > top && row <= top + items.Count)
            {
                return before + row - top - 1;
            }

            top += items.Count + 2;   // its heading and the blank row after it
            before += items.Count;
        }

        return -1;
    }

    /// <summary>The page row of <see cref="SidedRows"/> that shows item <paramref name="index"/> (into <see cref="ItemOrder.Sided.All"/>). Pure.</summary>
    public static int SidedRowOf(ItemOrder.Sided groups, int index)
    {
        int headings = 1;
        int before = 0;
        foreach (var items in groups.Groups)
        {
            if (index < before + items.Count)
            {
                break;
            }

            before += items.Count;
            headings++;
        }

        headings = Math.Min(headings, groups.Groups.Count);
        return index + headings + headings - 1;   // a blank row between two groups
    }

    /// <summary>
    /// What a sided checklist reads and writes: the field it saves under, its ids and labels, and its three saved lists; the ids that
    /// are always on and the notice when one is asked to go (2026-10-13, the hint bar's spinner). <paramref name="Shown"/> and
    /// <paramref name="FlipShown"/> (2026-11-07, the user's ask) put <see cref="ShowBarButton"/> on the title row: whether the bar shows, and
    /// the bare command's toggle; null on the Status bar, whose spinner is always on, so it can't be hidden. Since 2026-11-08 (the review)
    /// <paramref name="Shown"/> gets the menu, as <paramref name="Here"/> does: the Tool bar's reads <see cref="ToolbarDrawsFor"/>.
    /// <paramref name="Kept"/> and <paramref name="SaveKept"/> (2026-11-21, the user's ask, the home bar's shape) read and write the items a
    /// hide keeps: while the shown items are none and the kept ones some, the page checks the kept ones, dim, and its check edits save to
    /// them, the bar staying hidden. Null on the Status bar.
    /// </summary>
    private sealed record SidedChecklist(
        SettingsField Field,
        string Hint,
        IReadOnlyList<string> Names,
        IReadOnlyList<string> Defaults,
        Func<AppSettingsData, IReadOnlySet<string>> On,
        Func<AppSettingsData, ItemOrder.Sided> Sides,
        Func<string, bool, string> Label,
        Action<AppSettingsData, IReadOnlySet<string>> SaveOn,
        Action<AppSettingsData, ItemOrder.Sided> SaveSides,
        Action<AppSettingsData> Reset,
        Func<AppSettingsData, bool> IsDefault,
        IReadOnlySet<string>? Fixed = null,
        string? FixedNotice = null,
        bool Dividers = false,
        bool Look = false,
        Func<SettingsMenu, string, bool>? Here = null,
        Func<SettingsMenu, AppSettingsData, bool>? Shown = null,
        Action<AppSettingsData>? FlipShown = null,
        Func<AppSettingsData, IReadOnlySet<string>>? Kept = null,
        Action<AppSettingsData, IReadOnlySet<string>>? SaveKept = null);

    /// <summary>
    /// Which Tool bar items show here (2026-10-22, the user's ask): <see cref="App.ToolbarItems.IsHere(string)"/> unless the screen hands its
    /// own (<see cref="ChatScreen.ToolbarItemHere"/>, read at each call). The checklist lists only these; the others keep their checks,
    /// their places and their sides.
    /// </summary>
    public Func<string, bool> ToolbarItemHere { get; set; } = App.ToolbarItems.IsHere;

    /// <summary>
    /// Whether the tool bar row draws anything under the settings it's given (2026-11-08, the review): the screen's own answer
    /// (<see cref="ChatScreen"/>'s toolbar parts), so the Tool bar page's <b>bar:</b> reads hidden when only items that draw nothing are checked.
    /// Null without a screen: <see cref="ToolbarDrawsFor"/> works it out.
    /// </summary>
    public Func<AppSettingsData, bool>? ToolbarDrawn { get; set; }

    /// <summary>
    /// <see cref="ToolbarDrawn"/>, or without it the same reading from the settings alone (2026-11-08, the review): an item checked and shown
    /// here (<see cref="ToolbarItemHere"/>) is the path, the model name or a glyph the strip draws, so 🧩 and 📅 alone on a Mac read hidden
    /// (🔒 and 👮 draw under <c>Shell policy</c> <c>off</c> since 2026-11-23, on the slab). The KV cache alone (2026-12-05) reads hidden too:
    /// whether it draws is the running server's, which only the screen's <see cref="ToolbarDrawn"/> sees.
    /// </summary>
    private bool ToolbarDrawsFor(AppSettingsData d)
    {
        if (ToolbarDrawn is { } drawn)
        {
            return drawn(d);
        }

        var items = App.ToolbarItems.Resolve(d.ToolbarItems).Where(ToolbarItemHere).ToHashSet(StringComparer.Ordinal);
        return items.Contains(App.ToolbarItems.Path) || items.Contains(App.ToolbarItems.Model) || ChatScreen.ToolbarStripFor(items, d).Strip.Length > 0;
    }

    /// <summary>The Tool bar's checklist (<see cref="EditToolbarItemsAsync"/>).</summary>
    private static readonly SidedChecklist ToolbarChecklist = new(
        SettingsField.ToolbarItems,
        ToolbarToggleKeys,
        App.ToolbarItems.Names,
        App.ToolbarItems.Defaults,
        d => App.ToolbarItems.Resolve(d.ToolbarItems),
        d => App.ToolbarItems.Sides(d.ToolbarOrder, d.ToolbarRight),
        App.ToolbarItems.Label,
        (d, on) => d.ToolbarItems = App.ToolbarItems.Save(on),
        (d, sides) => { d.ToolbarOrder = App.ToolbarItems.SaveOrder(sides.All); d.ToolbarRight = App.ToolbarItems.SaveRight(sides.Right); },
        d => { d.ToolbarItems = null; d.ToolbarOrder = null; d.ToolbarRight = null; },
        d => App.ToolbarItems.Resolve(d.ToolbarItems).SetEquals(App.ToolbarItems.Defaults)
            && App.ToolbarItems.SaveOrder(App.ToolbarItems.Sides(d.ToolbarOrder, d.ToolbarRight).All) is null
            && App.ToolbarItems.SaveRight(App.ToolbarItems.ResolveRight(d.ToolbarRight)) is null,
        Dividers: true,
        Here: (menu, id) => menu.ToolbarItemHere(id),   // a Mac lists no 🧩 or 📅 (2026-10-22)
        Shown: (menu, d) => menu.ToolbarDrawsFor(d),   // what the row draws (2026-11-08, the review), not what is checked
        // /toolbar's own toggle (2026-11-07): never null for no word. Checked items that draw nothing read hidden, and a press still hides
        // them into the last items, as /toolbar does (the user's pick, 2026-11-08).
        FlipShown: d => App.ToolbarItems.Toggle("", d.ToolbarItems, d.ToolbarLastItems)!.Value.SaveTo(d),
        // The items a hide keeps (2026-11-21): null reads as the defaults, which is what a show brings back.
        Kept: d => App.ToolbarItems.Resolve(d.ToolbarLastItems),
        SaveKept: (d, on) => d.ToolbarLastItems = App.ToolbarItems.Save(on));

    /// <summary>The Status bar's checklist (<see cref="EditStatusBarAsync"/>; the Hint bar's until 2026-10-14).</summary>
    private static readonly SidedChecklist StatusBarChecklist = new(
        SettingsField.StatusBarItems,
        StatusBarToggleKeys,
        App.StatusBarItems.Names,
        App.StatusBarItems.Defaults,
        d => App.StatusBarItems.Resolve(d.StatusBarItems),
        d => App.StatusBarItems.Sides(d.StatusBarOrder, d.StatusBarRight),
        App.StatusBarItems.Label,
        (d, on) => d.StatusBarItems = App.StatusBarItems.Save(on),
        (d, sides) => { d.StatusBarOrder = App.StatusBarItems.SaveOrder(sides.All); d.StatusBarRight = App.StatusBarItems.SaveRight(sides.Right); },
        d => { d.StatusBarItems = null; d.StatusBarOrder = null; d.StatusBarRight = null; },
        d => App.StatusBarItems.Resolve(d.StatusBarItems).SetEquals(App.StatusBarItems.Defaults)
            && App.StatusBarItems.SaveOrder(App.StatusBarItems.Sides(d.StatusBarOrder, d.StatusBarRight).All) is null
            && App.StatusBarItems.SaveRight(App.StatusBarItems.ResolveRight(d.StatusBarRight)) is null,
        App.StatusBarItems.Fixed,
        App.StatusBarItems.SpinnerFixedNotice);

    /// <summary>
    /// The Performance bar's checklist (<see cref="EditPerfBarAsync"/>; later on 2026-10-13, in three groups, center the default):
    /// <c>⊡ default</c> checks the default meters (saved, as the page always did), and puts the order and the sides back.
    /// </summary>
    private static readonly SidedChecklist PerfBarChecklist = new(
        SettingsField.ShowPerformanceBar,
        PerfBarToggleKeys,
        PerfBarItems.Names,
        PerfBarItems.Defaults,
        d => PerfBarItems.Resolve(d.PerformanceBarItems),
        d => PerfBarItems.Sides(d.PerformanceBarOrder, d.PerformanceBarLeft, d.PerformanceBarRight),
        PerfBarItems.Label,
        (d, on) => d.PerformanceBarItems = PerfBarItems.Save(on),
        (d, sides) => { d.PerformanceBarOrder = PerfBarItems.SaveOrder(sides.All); d.PerformanceBarLeft = PerfBarItems.SaveSide(sides.Left); d.PerformanceBarRight = PerfBarItems.SaveSide(sides.Right); },
        d => { d.PerformanceBarItems = PerfBarItems.Save(PerfBarItems.Defaults.ToHashSet(StringComparer.Ordinal)); d.PerformanceBarOrder = null; d.PerformanceBarLeft = null; d.PerformanceBarRight = null; },
        d => PerfBarItems.Resolve(d.PerformanceBarItems).SetEquals(PerfBarItems.Defaults)
            && PerfBarItems.Sides(d.PerformanceBarOrder, d.PerformanceBarLeft, d.PerformanceBarRight) is var sides
            && sides.Left.Count == 0 && sides.Right.Count == 0 && PerfBarItems.SaveOrder(sides.All) is null,
        Look: true,
        Shown: (_, d) => PerfBarItems.Resolve(d.PerformanceBarItems).Count > 0,
        // /perfbar's own toggle (2026-11-07): never null for no word; the look comes back as it was.
        FlipShown: d => PerfBarMode.Toggle("", d.PerformanceBarItems, d.PerformanceBarLastItems, d.PerformanceBarLook)!.SaveTo(d),
        // The meters a hide keeps (2026-11-21): null reads as the defaults, which is what a show brings back.
        Kept: d => PerfBarItems.Resolve(d.PerformanceBarLastItems),
        SaveKept: (d, on) => d.PerformanceBarLastItems = PerfBarItems.Save(on));

    /// <summary>
    /// A checklist in two groups (or three, the performance bar's) under the settings list (2026-10-13): Enter or Space flips the cursor's item and saves at once, the
    /// move keys and Shift+←/→ (<see cref="MenuPage.Sides"/>) reorder it and save, Delete unchecks it, the title row's select all,
    /// select none and default, the tool bar's divider or the performance bar's look, and since 2026-11-07 (the user's ask) the show/hide
    /// button last (<see cref="ShowBarButton"/>, <c>h</c>); re-shown until ESC, the bar redrawing under it. Since 2026-11-21 (the user's ask)
    /// a hidden bar's page checks its kept items (<see cref="SidedChecklist.Kept"/>), each row dim, and a check edit or <c>d</c> changes them
    /// with the bar left hidden; shown, an edit that leaves nothing checked empties the kept items too, so a later show brings the defaults.
    /// True when anything changed.
    /// </summary>
    private async Task<bool> EditSidedChecklistAsync(SidedChecklist list, CancellationToken cancellationToken)
    {
        bool changed = false;
        int index = 0;
        var filter = new ChecklistFilter();   // typed to narrow the items by their labels (2026-12-23); moves, sides and dividers wait for it to clear
        while (true)
        {
            var saved = _settings.Current;
            var shownOn = list.On(saved);
            // Hidden (2026-11-21): none shown, some kept; the kept ones are the checks, and the check edits save to them.
            bool hidden = list.Kept is { } kept && list.SaveKept is not null && shownOn.Count == 0 && kept(saved).Count > 0;
            var on = hidden ? list.Kept!(saved) : shownOn;
            var whole = list.Sides(saved);
            // The items this system shows (2026-10-22, the Tool bar's on a Mac): the rows, indexes and moves are theirs; every save of sides
            // puts the others back where they were (Back), so a hidden item keeps its place and its side. A divider always shows.
            Func<string, bool>? here = list.Here is { } isHere ? id => ItemOrder.IsDivider(id) || isHere(this, id) : null;
            var sides = here is null ? whole : ItemOrder.Only(whole, here);
            ItemOrder.Sided Back(ItemOrder.Sided edited) => here is null ? edited : ItemOrder.Reinsert(whole, edited, here);
            var all = sides.All;
            var (rows, headings) = SidedRows(sides, id => hidden ? Theme.DimMarkup(Markup.Remove(list.Label(id, on.Contains(id)))) : list.Label(id, on.Contains(id)));
            var blanks = Enumerable.Range(0, rows.Count).Where(i => !headings.Contains(i) && SidedItemAt(sides, i) < 0).ToHashSet();
            var page = new MenuPage(Crumb(QualifiedName(list.Field)), rows, OwnKeys(list.Hint)) { SpaceToggles = true, Headings = headings, Notes = blanks.Count == 0 ? null : blanks };
            // A divider has nothing to match: shown only while nothing is typed (empty, never null, which would show it always).
            var matches = Enumerable.Range(0, rows.Count).Select(i => SidedItemAt(sides, i) is var item and >= 0 && !ItemOrder.IsDivider(all[item]) ? (string?)RowText(rows[i]) : "").ToList();
            IReadOnlyList<MenuButton> buttons = list.Dividers ? DividerChecklistButtons
                : list.Look ? [.. DefaultChecklistButtons, new(PerfBarMode.LookButton(PerfBarMode.Parse(saved.PerformanceBarLook)), PerfBarMode.LookKey)]
                : DefaultChecklistButtons;
            int showBarIndex = -1;
            if (list.Shown is { } isShown)
            {
                showBarIndex = buttons.Count;   // last (2026-11-07); its index from the count (2026-11-08, the review), not a constant
                buttons = [.. buttons, new(ShowBarButton(isShown(this, saved)), ShowBarKey)];
            }

            var picked = await PickFilteredChecklistAsync(page, matches, SidedRowOf(sides, Math.Clamp(index, 0, all.Count - 1)), filter, cancellationToken, buttons, moves: true, sides: true).ConfigureAwait(false);
            if (picked is not { } pick)
            {
                return changed;
            }

            int at = pick.Row >= 0 ? SidedItemAt(sides, pick.Row) : -1;
            if (pick.Button == DefaultsIndex)
            {
                // Hidden (2026-11-21): judged on the kept checks, and the reset's checks go to the kept items, the bar left hidden.
                var judged = saved;
                if (hidden)
                {
                    judged = AppSettings.Copy(saved);
                    list.SaveOn(judged, on);
                }

                if (!list.IsDefault(judged))
                {
                    Apply(list.Field, hidden
                        ? d =>
                        {
                            list.Reset(d);
                            list.SaveKept!(d, list.On(d));
                            list.SaveOn(d, new HashSet<string>(StringComparer.Ordinal));
                        }
                        : list.Reset);
                    changed = true;
                }

                continue;   // the default checks, order and sides already: nothing to save
            }

            if (pick.Button == LookIndex && list.Look)
            {
                // The look button (2026-10-14, the user's ask, the Queue pane's mode button): the next look, saved with the row's notice.
                Apply(list.Field, d => d.PerformanceBarLook = PerfBarMode.Name(PerfBarMode.Next(PerfBarMode.Parse(d.PerformanceBarLook))));
                changed = true;
                continue;
            }

            if (pick.Button == showBarIndex && list.FlipShown is { } flip)
            {
                // The show/hide button (2026-11-07, the user's ask): the bare command's toggle, so hiding keeps the items; the row's notice.
                Apply(list.Field, flip);
                changed = true;
                continue;
            }

            if (pick.Button == DividerIndex && list.Dividers)
            {
                if (filter.Text.Length > 0)
                {
                    // A divider has nothing to match, so the new one would be out of sight (the review series' #2), and a silent key gets pressed again.
                    index = at < 0 ? index : at;
                    Sink.Notice(DividerWaitsNotice);
                    continue;
                }

                // + divider (2026-10-13, the user's ask): a new one right after the cursor's item, on its side, the cursor on it.
                var (added, landed) = ItemOrder.AddDivider(sides, at < 0 ? index : at);
                Apply(list.Field, d => list.SaveSides(d, Back(added)));
                index = landed;
                changed = true;
                continue;
            }

            if (pick.Button < 0 && at < 0)
            {
                continue;   // a heading (the prompt without the pane lists them too): nothing there
            }

            index = Math.Max(0, at);
            if (pick.Move != 0 || pick.Side != 0)
            {
                var (moved, landed) = pick.Side != 0 ? ItemOrder.ToSide(sides, at, toRight: pick.Side > 0) : ItemOrder.MoveInGroups(sides, at, pick.Move);
                index = landed;
                if (!moved.SameAs(sides))
                {
                    Apply(list.Field, d => list.SaveSides(d, Back(moved)));
                    changed = true;
                }

                continue;
            }

            string row = all[index];
            if (pick.Button < 0 && ItemOrder.IsDivider(row))
            {
                // A divider (2026-10-13) has no check: Delete takes it out, Enter and Space do nothing.
                if (pick.Remove)
                {
                    var without = new ItemOrder.Sided(sides.Left.Where(id => id != row).ToList(), sides.Right.Where(id => id != row).ToList(), sides.Center?.Where(id => id != row).ToList());
                    Apply(list.Field, d => list.SaveSides(d, Back(without)));
                    index = Math.Min(index, Math.Max(0, without.All.Count - 1));
                    changed = true;
                }

                continue;
            }

            var fixedIds = list.Fixed ?? new HashSet<string>(StringComparer.Ordinal);
            if (pick.Button < 0 && fixedIds.Contains(row))
            {
                // An always-on item (2026-10-13, the hint bar's spinner): Enter, Space and Delete leave it, and say how it moves.
                Sink.Notice(list.FixedNotice ?? UnchangedNotice);
                continue;
            }

            // All and none act on the items the filter shows (2026-12-23); an always-on item stays.
            var pressed = pick.Shown.Select(r => SidedItemAt(sides, r)).Where(i => i >= 0).Select(i => all[i]).ToHashSet(StringComparer.Ordinal);
            var next = pick.Button == SelectAllIndex ? list.Names.Where(n => on.Contains(n) || pressed.Contains(n)).ToHashSet(StringComparer.Ordinal)
                : pick.Button == SelectNoneIndex ? list.Names.Where(n => fixedIds.Contains(n) || on.Contains(n) && !pressed.Contains(n)).ToHashSet(StringComparer.Ordinal)
                : pick.Remove ? list.Names.Where(n => on.Contains(n) && n != row).ToHashSet(StringComparer.Ordinal)
                : list.Names.Where(n => on.Contains(n) != (n == row)).ToHashSet(StringComparer.Ordinal);
            if (next.SetEquals(on))
            {
                continue;   // select all with every item on, none with none, Delete on an unchecked row: nothing to save
            }

            Apply(list.Field, d =>
            {
                if (hidden)
                {
                    list.SaveKept!(d, next);   // the bar stays hidden (2026-11-21)
                    return;
                }

                list.SaveOn(d, next);
                if (next.Count == 0)
                {
                    list.SaveKept?.Invoke(d, next);   // none checked: no stale kept list to read as hidden (2026-11-21)
                }
            });
            changed = true;
        }
    }

}

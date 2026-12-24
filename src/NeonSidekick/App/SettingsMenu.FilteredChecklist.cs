using NeonSidekick.UI;

namespace NeonSidekick.App;

/// <summary>
/// Every settings checklist filters as you type (2026-12-23, the user's ask: "these lists can get quite large in the real world", the database
/// and ComfyUI offered lists first, then the Botchat checklists, then "all of them"): the house pattern of the <c>/memory</c> pane and the
/// Offered tabs, in one place. Typing narrows the rows to those whose text holds it (<see cref="MenuFilter.Matches"/>), the caption counts them
/// (<see cref="MenuFilter.Caption"/>), the first Esc clears it, and the title row's buttons answer Alt+letter alone, so every letter types. All
/// and none act on the rows shown; a default ignores the filter. A move or a side waits until the filter is cleared, as on the saved lists.
/// </summary>
internal sealed partial class SettingsMenu
{
    /// <summary>The filter a checklist keeps across its passes (a pick that saves draws the page again with the same text).</summary>
    private sealed class ChecklistFilter
    {
        public string Text { get; set; } = "";
    }

    /// <summary>
    /// A filtered checklist's pick: the row in the page as given (−1 for none: the no-match row), the button, Space's toggle, Delete, a move and
    /// a side (only while nothing is typed), and the rows the filter shows that can be picked (for all and none).
    /// </summary>
    private readonly record struct FilteredPick(int Row, int Button, bool Toggle, bool Remove, int Move, int Side, IReadOnlyList<int> Shown);

    /// <summary>Each row's own text as a filter reads it (<see cref="RowText"/>): what a typed word is found in on most lists.</summary>
    private static IReadOnlyList<string?> PlainRows(IEnumerable<string> rows) => [.. rows.Select(r => (string?)RowText(r))];

    /// <summary>
    /// A row's text as a filter reads it (2026-12-23, the review series' #12): its markup taken off, then its tick (<c>[x] </c> or <c>[ ] </c>).
    /// With the tick in, a typed <c>x</c> kept every ticked row, and Space on one unticked it and hid it under the cursor. Pure.
    /// </summary>
    internal static string RowText(string row)
    {
        string text = Spectre.Console.Markup.Remove(row);
        return text.StartsWith("[x] ", StringComparison.Ordinal) || text.StartsWith("[ ] ", StringComparison.Ordinal) ? text[4..] : text;
    }

    /// <summary>
    /// The ticks after <paramref name="pick"/> on a list whose rows are <paramref name="names"/> one for one (2026-12-23): all ticks the rows the
    /// filter shows and none unticks them, the rest kept; a row's press flips it. In <paramref name="names"/>' order. Pure.
    /// </summary>
    private static List<T> ChecklistNext<T>(IReadOnlyList<T> names, IReadOnlySet<T> on, FilteredPick pick, IEqualityComparer<T>? comparer = null)
    {
        comparer ??= EqualityComparer<T>.Default;
        var pressed = pick.Shown.Where(i => i >= 0 && i < names.Count).Select(i => names[i]).ToHashSet(comparer);
        bool picked = pick.Row >= 0 && pick.Row < names.Count;
        return pick.Button switch
        {
            SelectAllIndex => [.. names.Where(n => on.Contains(n) || pressed.Contains(n))],
            SelectNoneIndex => [.. names.Where(n => on.Contains(n) && !pressed.Contains(n))],
            _ => [.. names.Where(n => on.Contains(n) != (picked && comparer.Equals(n, names[pick.Row])))],
        };
    }

    /// <summary>The page as a filter shows it: the rows kept (each the page's own index), how many rows match and could, and whether the no-match row stands.</summary>
    internal sealed record FilteredView(MenuPage Page, IReadOnlyList<int> Kept, IReadOnlyList<int> Matching, int Total, bool NoMatch);

    /// <summary>
    /// <paramref name="page"/>'s rows under <paramref name="filter"/>: each row's <paramref name="matches"/> text holds it (null = a row that
    /// always shows: an add row, Continue; empty = a row with nothing to match, a divider, shown only while nothing is typed); a heading shows
    /// while a row under it (to the next heading) is shown by a match, and a blank note row with the heading after it. With nothing typed every
    /// row shows. A filter that keeps nothing, on a page with no row that always shows, leaves <see cref="MenuFilter.NoMatchRow"/> alone, a
    /// placeholder. Pure.
    /// </summary>
    internal static FilteredView FilterRows(MenuPage page, IReadOnlyList<string?> matches, string filter)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(matches);
        int count = page.Rows.Count;
        bool typed = filter.Length > 0;
        var headings = page.Headings ?? new HashSet<int>();
        var notes = page.Notes ?? new HashSet<int>();
        bool Matchable(int i) => i < matches.Count && matches[i] is { Length: > 0 };
        bool Always(int i) => i >= matches.Count || matches[i] is null;
        bool Shows(int i) => Always(i) || !typed || Matchable(i) && MenuFilter.Matches(filter, matches[i]!, null);

        var keep = new bool[count];
        for (int i = 0; i < count; i++)
        {
            keep[i] = !headings.Contains(i) && !notes.Contains(i) && Shows(i);
        }

        for (int i = count - 1; i >= 0; i--)
        {
            if (headings.Contains(i))
            {
                bool any = !typed;
                for (int j = i + 1; j < count && !headings.Contains(j) && !any; j++)
                {
                    any = keep[j] && !notes.Contains(j) && !Always(j);
                }

                keep[i] = any;
            }
            else if (notes.Contains(i))
            {
                keep[i] = !typed || (i + 1 < count && headings.Contains(i + 1) && keep[i + 1]);
            }
        }

        // A note row never leads the list (its heading's group may be the first one shown).
        int first = Array.FindIndex(keep, k => k);
        if (first >= 0 && notes.Contains(first))
        {
            keep[first] = false;
        }

        var kept = Enumerable.Range(0, count).Where(i => keep[i]).ToList();
        var matching = kept.Where(i => !headings.Contains(i) && !notes.Contains(i) && Matchable(i)).ToList();
        int total = Enumerable.Range(0, count).Count(i => !headings.Contains(i) && !notes.Contains(i) && Matchable(i));
        bool noMatch = typed && matching.Count == 0 && !kept.Any(Always);
        if (noMatch)
        {
            return new FilteredView(page with { Rows = [MenuFilter.NoMatchRow(filter)], Headings = null, Notes = null, Footer = null, HintAt = null, Placeholder = true,
                Filter = filter, Caption = MenuFilter.Caption(filter, 0, total), Hint = MenuFilter.Hint(page.Hint, filter) }, [], [], total, true);
        }

        var at = new Dictionary<int, int>();
        for (int n = 0; n < kept.Count; n++)
        {
            at[kept[n]] = n;
        }

        HashSet<int>? Remap(IReadOnlySet<int>? rows)
        {
            if (rows is null)
            {
                return null;
            }

            var mapped = rows.Where(at.ContainsKey).Select(r => at[r]).ToHashSet();
            return mapped.Count == 0 ? null : mapped;
        }

        var footer = page.Footer;
        var hintAt = page.HintAt;
        var shownPage = page with
        {
            Rows = [.. kept.Select(i => page.Rows[i])],
            Headings = Remap(page.Headings),
            Notes = Remap(page.Notes),
            Footer = footer is null ? null : (tab, row) => row >= 0 && row < kept.Count ? footer(tab, kept[row]) : null,
            HintAt = hintAt is null ? null : row => row >= 0 && row < kept.Count && hintAt(kept[row]) is { } own ? MenuFilter.Hint(own, filter) : null,
            Filter = filter,
            Caption = typed ? MenuFilter.Caption(filter, matching.Count, total) : page.Caption,
            Hint = MenuFilter.Hint(page.Hint, filter),
        };
        return new FilteredView(shownPage, kept, matching, total, false);
    }

    /// <summary>
    /// A checklist's pick with the filter (2026-12-23): <paramref name="page"/> with every row, <paramref name="matches"/> each row's text
    /// (<see cref="FilterRows"/>), <paramref name="cursor"/> a row of the page as given, <paramref name="filter"/> kept by the caller across its
    /// passes. Typing and Backspace are handled here, the cursor kept on its row while the filter shows it, else on the first match; a row that always
    /// shows (Continue) never keeps it across an edit (the review series' #5: a typo left it there, and Enter went on past the match). With
    /// <paramref name="moves"/> (and <paramref name="sides"/>) the page moves its rows while nothing is typed; while a filter shows rows Delete
    /// still comes back (<see cref="MenuPage.Removes"/>, which a moving page's Delete is otherwise part of). Without the pane, the plain pick, no
    /// filter, no buttons. Null on Esc.
    /// </summary>
    private async Task<FilteredPick?> PickFilteredChecklistAsync(MenuPage page, IReadOnlyList<string?> matches, int cursor, ChecklistFilter filter,
        CancellationToken cancellationToken, IReadOnlyList<MenuButton>? buttons = null, bool moves = false, bool sides = false)
    {
        if (!_pane.Enabled)
        {
            var all = Enumerable.Range(0, page.Rows.Count).Where(i => i < matches.Count && matches[i] is { Length: > 0 }).ToList();
            return await PickAsync(page, cursor, cancellationToken).ConfigureAwait(false) is { } row ? new FilteredPick(row, -1, false, false, 0, 0, all) : null;
        }

        while (true)
        {
            var view = FilterRows(page, matches, filter.Text);
            bool typed = filter.Text.Length > 0;
            int at = view.Kept is List<int> list ? list.IndexOf(cursor) : -1;
            if (at < 0 || page.Headings?.Contains(cursor) == true)
            {
                at = view.Matching.Count > 0 ? ((List<int>)view.Kept).IndexOf(view.Matching[0]) : 0;
            }

            var shown = view.Page with
            {
                Buttons = buttons ?? ChecklistButtons,
                Moves = moves && !typed,
                Sides = sides && !typed,
                Removes = page.Removes ? !view.NoMatch : moves && typed && !view.NoMatch,
            };
            if (await _pane.PickAsync(shown, Math.Max(0, at), cancellationToken).ConfigureAwait(false) is not { } pick)
            {
                return null;
            }

            int row = !view.NoMatch && pick.Row >= 0 && pick.Row < view.Kept.Count ? view.Kept[pick.Row] : -1;
            if (pick.Filter is { } edited)
            {
                filter.Text = edited;
                bool Always(int i) => i >= matches.Count || i >= 0 && matches[i] is null;
                cursor = row >= 0 && !Always(row) ? row : Always(cursor) ? -1 : cursor;
                continue;
            }

            return new FilteredPick(row, pick.Button, pick.Toggle, pick.Remove, pick.Move, pick.Side, view.Matching);
        }
    }
}

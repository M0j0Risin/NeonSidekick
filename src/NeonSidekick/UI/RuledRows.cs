namespace NeonSidekick.UI;

/// <summary>
/// A page's rows in groups with a bare rule (<see cref="SectionRule.Bare"/>) between each two that have rows (2026-11-24, the
/// user's ask, from a screenshot of the UNC add/edit page: the pages that run several kinds of rows together get the rules the
/// advisor page, the skill page and <c>/usage</c> › Models gained on 2026-11-23). An empty group leaves no rule, so there is never a
/// rule at the top or bottom or two in a row. The groups come in as markup, each row escaped as its page escapes it;
/// <see cref="Rows"/> is never escaped again (a rule is markup). A page keeps its cursor and its picks as items (the rows less the
/// rules): <see cref="RowOf"/> turns an item into its page row and <see cref="ItemOf"/> a picked row back. Since 2026-12-06 (<c>/server</c>'s
/// sections, the user's asks) a group may lead with blocks of plain rows under its heading and the headings may have a blank row before them,
/// all of them <see cref="Notes"/>, no items either (<see cref="Of(IReadOnlyList{IReadOnlyList{string}}, IReadOnlyList{string?}?, IReadOnlyList{IReadOnlyList{IReadOnlyList{string}}?}?, bool)"/>). Pure.
/// </summary>
internal sealed class RuledRows
{
    private readonly List<int> _itemRows = [];

    private readonly Dictionary<(int Group, int Block), int> _blockRows;

    private RuledRows(List<string> rows, HashSet<int> rules, HashSet<int>? notes = null, Dictionary<(int Group, int Block), int>? blockRows = null)
    {
        Rows = rows;
        Headings = rules.Count == 0 ? null : rules;
        Notes = notes is { Count: > 0 } ? notes : null;
        _blockRows = blockRows ?? [];
        for (int r = 0; r < rows.Count; r++)
        {
            if (!rules.Contains(r) && notes?.Contains(r) != true)
            {
                _itemRows.Add(r);
            }
        }
    }

    /// <summary>The blank rows and the groups' lead blocks (2026-12-06), for <see cref="MenuPage.Notes"/>; null when there are none.</summary>
    public IReadOnlySet<int>? Notes { get; }

    /// <summary>The page row of group <paramref name="group"/>'s lead block <paramref name="block"/>'s first row (2026-12-06); null when it isn't drawn.</summary>
    public int? BlockRow(int group, int block) => _blockRows.TryGetValue((group, block), out int row) ? row : null;

    /// <summary>The page's rows: the groups' rows with the rules between them.</summary>
    public IReadOnlyList<string> Rows { get; }

    /// <summary>The rule rows, for <see cref="MenuPage.Headings"/>; null when there are none.</summary>
    public IReadOnlySet<int>? Headings { get; }

    /// <summary>How many items (rows that aren't rules) there are.</summary>
    public int Items => _itemRows.Count;

    /// <summary><paramref name="groups"/>' rows, a <see cref="SectionRule.Bare"/> between each two non-empty groups.</summary>
    public static RuledRows Of(IReadOnlyList<IReadOnlyList<string>> groups) => Of(groups, null);

    /// <summary>
    /// <see cref="Of(IReadOnlyList{IReadOnlyList{string}})"/> with a heading (<see cref="SectionRule.Markup(string, string?, string?)"/>) in place of
    /// the bare rule before each group <paramref name="headings"/> names (2026-11-25, the ComfyUI workflows list's <c>Skipped</c>); a named first
    /// group gets its heading at the top. A null or missing heading is a bare rule, as before; an empty group still leaves nothing.
    /// </summary>
    public static RuledRows Of(IReadOnlyList<IReadOnlyList<string>> groups, IReadOnlyList<string?>? headings)
    {
        ArgumentNullException.ThrowIfNull(groups);
        var rows = new List<string>();
        var rules = new HashSet<int>();
        var notes = new HashSet<int>();
        for (int g = 0; g < groups.Count; g++)
        {
            var group = groups[g];
            if (group is null || group.Count == 0)
            {
                continue;
            }

            string? heading = headings is not null && g < headings.Count ? headings[g] : null;
            if (rows.Count > 0 && heading is not null)
            {
                // A blank row over a named heading (2026-12-20, every pane's headings), a note, never an item; a bare rule keeps its place.
                notes.Add(rows.Count);
                rows.Add("");
            }

            if (rows.Count > 0 || heading is not null)
            {
                rules.Add(rows.Count);
                rows.Add(heading is null ? SectionRule.Bare : SectionRule.Markup(heading));
            }

            rows.AddRange(group);
        }

        return new RuledRows(rows, rules, notes);
    }

    /// <summary>
    /// The groups under headings with lead blocks and gaps (2026-12-06, the user's asks: <c>/server</c>'s Embedded, Endpoints, Docker and Frontier
    /// sections, a blank row between them, the Embedded section's filter buttons and legend under its heading with a blank row around each).
    /// <paramref name="leads"/>[g] are group g's blocks, each a list of rows, drawn after its heading: a blank row above the first (none at the list's
    /// top), one between two, and one after the last when the group has rows; an empty block is left out with its blank. A group with no rows but a
    /// block is still drawn. <paramref name="gap"/> puts a blank row before every heading after the list's first row. A null heading draws nothing
    /// here, no bare rule: the blank rows set the groups apart. <paramref name="tails"/>[g] (2026-12-06, the user's ask: <c>/server</c>'s legend
    /// under the grid) are group g's blocks drawn after its rows, each with one blank row above it; a tail never makes a group show by itself. The
    /// blocks, tails and blanks are <see cref="Notes"/>, never items.
    /// </summary>
    /// <param name="spaced">
    /// Groups with no heading that still get one blank row before them (2026-12-09, Item #6: <c>/server</c>'s Endpoints action rows under their servers,
    /// the user's ask), a note, never an item.
    /// </param>
    public static RuledRows Of(IReadOnlyList<IReadOnlyList<string>> groups, IReadOnlyList<string?>? headings, IReadOnlyList<IReadOnlyList<IReadOnlyList<string>>?>? leads, bool gap,
        IReadOnlyList<IReadOnlyList<IReadOnlyList<string>>?>? tails = null, IReadOnlySet<int>? spaced = null)
    {
        ArgumentNullException.ThrowIfNull(groups);
        var rows = new List<string>();
        var rules = new HashSet<int>();
        var notes = new HashSet<int>();
        var blockRows = new Dictionary<(int Group, int Block), int>();
        for (int g = 0; g < groups.Count; g++)
        {
            var group = groups[g] ?? [];
            var blocks = leads is not null && g < leads.Count && leads[g] is { } held ? held : [];
            bool anyBlock = blocks.Any(b => b is { Count: > 0 });
            if (group.Count == 0 && !anyBlock)
            {
                continue;
            }

            if (headings is not null && g < headings.Count && headings[g] is { } heading)
            {
                if (gap && rows.Count > 0)
                {
                    notes.Add(rows.Count);
                    rows.Add("");
                }

                rules.Add(rows.Count);
                rows.Add(SectionRule.Markup(heading));
            }
            else if (spaced?.Contains(g) == true && rows.Count > 0)
            {
                notes.Add(rows.Count);
                rows.Add("");
            }

            bool firstBlock = true;
            for (int b = 0; b < blocks.Count; b++)
            {
                if (blocks[b] is not { Count: > 0 } block)
                {
                    continue;
                }

                if (!firstBlock || rows.Count > 0)
                {
                    notes.Add(rows.Count);
                    rows.Add("");
                }

                firstBlock = false;
                blockRows[(g, b)] = rows.Count;
                foreach (string line in block)
                {
                    notes.Add(rows.Count);
                    rows.Add(line);
                }
            }

            if (anyBlock && group.Count > 0)
            {
                notes.Add(rows.Count);
                rows.Add("");
            }

            rows.AddRange(group);
            var ends = tails is not null && g < tails.Count && tails[g] is { } after ? after : [];
            foreach (var tail in ends)
            {
                if (tail is not { Count: > 0 })
                {
                    continue;
                }

                notes.Add(rows.Count);
                rows.Add("");
                foreach (string line in tail)
                {
                    notes.Add(rows.Count);
                    rows.Add(line);
                }
            }
        }

        return new RuledRows(rows, rules, notes, blockRows);
    }

    /// <summary>The item a page row stands for: -1 for a rule or a note (2026-12-06); a negative row (Esc, no pick) is itself.</summary>
    public int ItemOf(int row)
    {
        if (row < 0)
        {
            return row;
        }

        if ((Headings is { } rules && rules.Contains(row)) || (Notes is { } notes && notes.Contains(row)))
        {
            return -1;
        }

        int item = _itemRows.BinarySearch(row);
        return item >= 0 ? item : _itemRows.Count == 0 ? row : row - (Rows.Count - _itemRows.Count);
    }

    /// <summary>
    /// The page row of <paramref name="item"/>, clamped: past the last item gives the last item's row, a negative one the first's, so a
    /// cursor kept from before a removal never lands on a rule or off the page. 0 with no items, as the pane's own empty page.
    /// </summary>
    public int RowOf(int item) => _itemRows.Count == 0 ? 0 : _itemRows[Math.Clamp(item, 0, _itemRows.Count - 1)];

    /// <summary>The same keys as <paramref name="byItem"/>, each at its item's page row.</summary>
    public IReadOnlyDictionary<char, int> Hotkeys(IReadOnlyDictionary<char, int> byItem)
    {
        ArgumentNullException.ThrowIfNull(byItem);
        return byItem.ToDictionary(p => p.Key, p => RowOf(p.Value));
    }
}

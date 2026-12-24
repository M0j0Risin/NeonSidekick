using System.Globalization;
using System.Text;
using NeonSidekick.Llm;
using NeonSidekick.Sessions;
using NeonSidekick.UI;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace NeonSidekick.App;

// ── The Context tab, merged (2026-11-27, the user's calls) ─────────────────────────────────────────────────────────────────────────────
// One tab, titled Context, opens on the meter (the window's pieces in their colors, the headline at its right), the legend and the reference
// line with no rule, then the breakdown's rows (a bar each, the cursor's stops), then Trend (a table of the newest replies' figures, 2026-11-28; four sparklines until then),
// Tokens (the three scopes as one table), Records (this conversation's bests beside the model's and any model's) and Side runs (Other runs until 2026-11-29). Every line is
// one line (cut, never wrapped), so a row's index is its line and the info pane's cursor can stop on it.

public static partial class UsageText
{
    /// <summary>The meter's cells (2026-11-27): a piece's share filled, what is free empty.</summary>
    public const char MeterFull = '▰';

    public const char MeterEmpty = '▱';

    /// <summary>The cells between the meter and the headline at its right.</summary>
    public const int MeterGap = 3;

    /// <summary>
    /// The fewest meter cells worth drawing (2026-11-27, the last-3 review's #30): with less room beside the headline the meter is left out and
    /// the headline drawn alone, cut to the line.
    /// </summary>
    public const int MeterMinCells = 8;

    /// <summary>The legend's words, in the meter's order.</summary>
    public const string LegendPrompt = "prompt";
    public const string LegendTools = "tools";
    public const string LegendHistory = "history";
    public const string LegendPictures = "pictures";
    public const string LegendThinking = "thinking";
    public const string LegendFree = "free";
    public const string LegendOver = "over";

    /// <summary>Between the legend's parts on the pane.</summary>
    public const string LegendGap = "   ";

    /// <summary>A row bar's cells (2026-11-27): scaled to the largest row's tokens, Free and Over left out.</summary>
    public const int RowBarCells = 20;

    /// <summary>Below this body width the bar column goes, before any note is cut.</summary>
    public const int RowBarMinWidth = 90;

    /// <summary>
    /// A row bar's whole cell and its half (2026-11-28, Item #17, the user's pick from solid, thin lines and half-height): a heavy line, and a heavy
    /// line over the cell's left half. Both one cell. Solid blocks with eighths (<c>█</c>, <c>▏</c>…<c>▉</c>) until then.
    /// </summary>
    public const char RowBarFull = '━';

    public const char RowBarHalf = '╸';

    /// <summary>A group switched off from the tab during the visit: its note.</summary>
    public const string GroupOff = "off";

    /// <summary>
    /// Space on a group whose switch is more than on and off (2026-11-27): <c>Docker has more than on and off; set it in /tools</c>. Reworded
    /// on 2026-11-28 (Item #5 of the /usage cleanup): Enter opens the group in place now, so "Enter opens it in /tools" was no longer true.
    /// </summary>
    public static string NotASwitchNotice(string group) => group + " has more than on and off; set it in /tools";

    /// <summary>Space on a group with no switch of its own: <c>Clock has no switch of its own; see /tools</c> (or <c>/mcp</c>, for mcp_read's; reworded 2026-11-28).</summary>
    public static string NoSwitchNotice(string group, string where) => group + " has no switch of its own; see " + where;

    /// <summary>
    /// Space on a group a mode alone offers, or on one of its tools (2026-11-29, the review of 48472034's #13): <c>Ralph is offered while the
    /// loop runs; it has no switch</c>. <paramref name="mode"/> is one of the mode words below.
    /// </summary>
    public static string NoSwitchHereNotice(string name, string mode) => name + " is offered while " + mode + " runs; it has no switch";

    /// <summary>The modes that offer a group of their own (<see cref="NoSwitchHereNotice"/>). Pinned.</summary>
    public const string PlanModeWord = "plan mode";
    public const string RalphModeWord = "the loop";
    public const string AuditModeWord = "the audit";
    public const string ProjectInitModeWord = "/code init";

    /// <summary>History's Enter (2026-11-27): the question before <c>/compact</c>.</summary>
    public const string CompactQuestion = "Compact the conversation now?";

    /// <summary>The command words Enter's jumps name.</summary>
    public const string ToolsCommand = "/tools";
    public const string McpCommand = "/mcp";
    public const string CompactCommand = "/compact";

    /// <summary>A group's note (2026-11-27, the user's ask: "off saves 4%" was overkill): its share of the window, <c>&lt;1%</c> for a sliver.</summary>
    public static string GroupShare(int percent) => percent < 1 ? "<1%" : PercentText(percent);

    /// <summary>
    /// A row's bar (2026-11-27): <see cref="RowBarFull"/> per whole cell of <paramref name="cells"/>, <see cref="RowBarHalf"/> when the rest is
    /// half a cell or more, scaled to <paramref name="largest"/> (no track: the meter shows the window); at least the half for a row over zero,
    /// empty for zero. A thin line since 2026-11-28 (the user's pick), exact to half a cell. Pure.
    /// </summary>
    public static string RowBar(long tokens, long largest, int cells)
    {
        if (tokens <= 0 || largest <= 0 || cells <= 0)
        {
            return "";
        }

        long halves = Math.Max(1, (long)Math.Round(Math.Min(tokens, largest) * cells * 2d / largest));
        return new string(RowBarFull, (int)(halves / 2)) + (halves % 2 > 0 ? RowBarHalf.ToString() : "");
    }

    // ── Trend ──────────────────────────────────────────────────────────────

    public const string TrendHeading = "Trend";

    /// <summary>The measures' labels, their units in them since the table (2026-11-28, Item #16), so the cells hold bare figures.</summary>
    public const string TrendSpeedLabel = "Speed (tok/s)";

    public const string TrendFirstTokenLabel = "First token (s)";
    public const string TrendContextLabel = "Context";
    public const string TrendOutputLabel = "Output";

    /// <summary>Before a reply whose model differs from the one before.</summary>
    public const char ModelChangeMark = '│';

    /// <summary>Before a reply a compaction or a <c>/rewind</c> came before.</summary>
    public const char CompactedMark = '┆';

    /// <summary>A reply with no figure for a measure (an untimed reply), dim in the pane.</summary>
    public const string TrendNoFigure = "—";

    /// <summary>
    /// The marks' line's parts (2026-11-30, the user's ask: the mark already sits where it happened, so the line names the marks only;
    /// <c>┆ compacted before reply 4</c> and <c>│ model switch before reply 6</c> until then). Pinned.
    /// </summary>
    public const string CompactedNote = "┆ compacted";

    public const string ModelSwitchNote = "│ model switch";

    /// <summary>
    /// The conversation's reply count for the rule (2026-11-27, the last-3 review's #6): the newest point's number, which counts the replies
    /// dropped off <see cref="TokenTally.ReplyCap"/> too; the list's length when the points carry no number.
    /// </summary>
    private static int TrendTotal(IReadOnlyList<ReplyPoint> replies) => Math.Max(replies.Count, replies[^1].Number);

    /// <summary>The rule's count: <c>31 replies</c>, or <c>last 9 of 31</c> when only the newest fit.</summary>
    public static string TrendCount(int shown, int total) => shown < total
        ? "last " + N0(shown) + " of " + N0(total)
        : Plural(total, "reply", "replies");

    private sealed record Measure(string Label, Func<ReplyPoint, double?> Value, Color Color, Func<double, string> Format);

    private static IReadOnlyList<Measure> Measures() =>
    [
        new(TrendSpeedLabel, p => p.TokensPerSecond, Theme.Secondary, x => x.ToString("F0", CultureInfo.InvariantCulture)),
        new(TrendFirstTokenLabel, p => p.FirstToken?.TotalSeconds, Theme.Highlight, x => x.ToString("F1", CultureInfo.InvariantCulture)),
        new(TrendContextLabel, p => p.Context, Theme.Tertiary, x => CompactNumber((long)x)),
        new(TrendOutputLabel, p => p.Output, Theme.Primary, x => N0((long)x)),
    ];

    /// <summary>The mark before reply <paramref name="i"/>: a model change, else a compaction, else none.</summary>
    private static char? MarkBefore(IReadOnlyList<ReplyPoint> replies, int i)
    {
        if (i == 0)
        {
            return null;
        }

        if (replies[i].Model is { } now && replies[i - 1].Model is { } before && !string.Equals(now, before, StringComparison.OrdinalIgnoreCase))
        {
            return ModelChangeMark;
        }

        return replies[i].Marked ? CompactedMark : null;
    }

    /// <summary>A column's number: the reply's own (the one Records cite), its place in the list when the point carries none.</summary>
    private static int ReplyNumber(IReadOnlyList<ReplyPoint> replies, int i) => replies[i].Number > 0 ? replies[i].Number : i + 1;

    /// <summary>The cells between two columns: two, or <c>  ┆ </c> (four) around a mark.</summary>
    private const int TrendGap = 2;

    private const int TrendMarkGap = 4;

    /// <summary>
    /// The trend as a table's cells (2026-11-28, Item #16, the user's pick over the sparklines): a column per reply from <paramref name="first"/>,
    /// its header the reply's number, a row per measure, <see cref="TrendNoFigure"/> where a reply has none, and the mark before each column
    /// (none before the first shown). Pure.
    /// </summary>
    private sealed record TrendTable(IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<string>> Rows, IReadOnlyList<char?> Marks, IReadOnlyList<int> Widths);

    private static TrendTable TableOf(IReadOnlyList<ReplyPoint> replies, int first)
    {
        var measures = Measures();
        var headers = new List<string>();
        var marks = new List<char?>();
        for (int i = first; i < replies.Count; i++)
        {
            headers.Add(ReplyNumber(replies, i).ToString(CultureInfo.InvariantCulture));
            marks.Add(i == first ? null : MarkBefore(replies, i));
        }

        var rows = measures.Select(m => (IReadOnlyList<string>)[.. replies.Skip(first).Select(p => m.Value(p) is { } v ? m.Format(v) : TrendNoFigure)]).ToList();
        var widths = headers.Select((h, c) => Math.Max(TextCells.Width(h), rows.Max(r => TextCells.Width(r[c])))).ToList();
        return new TrendTable(headers, rows, marks, widths);
    }

    /// <summary>
    /// The newest replies whose columns fit <paramref name="room"/> cells after the label column, at least one (2026-11-28): each column is its
    /// widest cell plus the gap before it, four cells where a mark sits between it and the one before. Pure, the pane's fitting; the plain lines
    /// take <see cref="PlainTrendReplies"/>.
    /// </summary>
    private static int FirstShown(IReadOnlyList<ReplyPoint> replies, int room)
    {
        var measures = Measures();
        int Width(int i) => Math.Max(TextCells.Width(ReplyNumber(replies, i).ToString(CultureInfo.InvariantCulture)),
            measures.Max(m => TextCells.Width(m.Value(replies[i]) is { } v ? m.Format(v) : TrendNoFigure)));
        int last = replies.Count - 1;
        int used = TrendGap + Width(last);
        for (int i = last - 1; i >= 0; i--)
        {
            int need = Width(i) + (MarkBefore(replies, i + 1) is not null ? TrendMarkGap : TrendGap);
            if (used + need > room)
            {
                return i + 1;
            }

            used += need;
        }

        return 0;
    }

    /// <summary>
    /// The marks' line (2026-11-28): one part a kind shown, compacted first; null with none shown. It named the replies after each mark until
    /// 2026-11-30 (the user's ask: <c>┆ compacted</c> is enough, the mark sits where it happened).
    /// </summary>
    private static string? MarksLine(IReadOnlyList<ReplyPoint> replies, int first)
    {
        bool compacted = false;
        bool switched = false;
        for (int i = first + 1; i < replies.Count; i++)
        {
            switch (MarkBefore(replies, i))
            {
                case CompactedMark: compacted = true; break;
                case ModelChangeMark: switched = true; break;
            }
        }

        var parts = new List<string>(2);
        if (compacted)
        {
            parts.Add(CompactedNote);
        }

        if (switched)
        {
            parts.Add(ModelSwitchNote);
        }

        return parts.Count > 0 ? string.Join(Sep, parts) : null;
    }

    /// <summary>
    /// The Trend section's lines: none with fewer than 2 replies. A table since 2026-11-28 (Item #16, the user's pick: the sparklines, each scaled
    /// to its own low and high, read 120 → 99 tok/s as a crash): a header of reply numbers, a row per measure with its unit in the label, each
    /// column right-aligned to its widest cell by <see cref="TextCells.Width"/>, the newest column in its measure's color, a dim mark between two
    /// columns on every row, and a dim line naming the marks. The newest replies that fit after the indent and the labels.
    /// </summary>
    private static List<IRenderable> TrendSection(IReadOnlyList<ReplyPoint> replies, int width)
    {
        var lines = new List<IRenderable>();
        if (replies.Count < 2)
        {
            return lines;
        }

        var measures = Measures();
        int labelWidth = measures.Max(m => TextCells.Width(m.Label));
        int first = FirstShown(replies, Math.Max(1, width - SystemPromptSummary.BodyIndent - labelWidth));
        var table = TableOf(replies, first);
        lines.Add(new SectionRule(SectionRule.Markup(TrendHeading, TrendCount(table.Headers.Count, TrendTotal(replies)))));
        string dimMarkup = Theme.DimText.ToMarkup();
        string indent = new(' ', SystemPromptSummary.BodyIndent);

        string Row(string label, IReadOnlyList<string> cells, Func<int, string, string> paint)
        {
            var line = new StringBuilder(indent).Append(label).Append(new string(' ', labelWidth - TextCells.Width(Markup.Remove(label))));
            for (int c = 0; c < cells.Count; c++)
            {
                line.Append(table.Marks[c] is { } mark ? "  [" + dimMarkup + "]" + mark + "[/] " : new string(' ', TrendGap));
                line.Append(new string(' ', table.Widths[c] - TextCells.Width(cells[c]))).Append(paint(c, cells[c]));
            }

            return line.ToString();
        }

        string Dim(string text) => "[" + dimMarkup + "]" + Markup.Escape(text) + "[/]";
        lines.Add(new FittedMarkup(Row("", table.Headers, (_, h) => Dim(h))));
        for (int m = 0; m < measures.Count; m++)
        {
            string bright = new Style(measures[m].Color).ToMarkup();
            int newest = table.Headers.Count - 1;
            string label = "[" + Theme.AccentSecondary.ToMarkup() + "]" + Markup.Escape(measures[m].Label) + "[/]";
            lines.Add(new FittedMarkup(Row(label, table.Rows[m], (c, cell) => cell == TrendNoFigure ? Dim(cell)
                : c == newest ? "[" + bright + "]" + Markup.Escape(cell) + "[/]" : Markup.Escape(cell))));
        }

        if (MarksLine(replies, first) is { } marks)
        {
            lines.Add(new FittedMarkup(indent + Dim(marks)));
        }

        return lines;
    }

    /// <summary>
    /// The trend as plain lines (no pane), the table's content a row a line since 2026-11-28 (Item #16): <c>trend (4 replies): 1, 2, 3 ┆ 4</c>,
    /// then <c>speed (tok/s): 120, 122, 125 ┆ 99</c> a measure, then the marks' line. None with fewer than 2 replies. The newest
    /// <see cref="PlainTrendReplies"/>.
    /// </summary>
    public static IReadOnlyList<string> TrendLines(IReadOnlyList<ReplyPoint> replies)
    {
        ArgumentNullException.ThrowIfNull(replies);
        if (replies.Count < 2)
        {
            return [];
        }

        int first = Math.Max(0, replies.Count - PlainTrendReplies);
        var table = TableOf(replies, first);
        string Joined(IReadOnlyList<string> cells)
        {
            var line = new StringBuilder();
            for (int c = 0; c < cells.Count; c++)
            {
                line.Append(c == 0 ? "" : table.Marks[c] is { } mark ? " " + mark + " " : ", ").Append(cells[c]);
            }

            return line.ToString();
        }

        var lines = new List<string>(6) { TrendHeading.ToLowerInvariant() + " (" + TrendCount(table.Headers.Count, TrendTotal(replies)) + "): " + Joined(table.Headers) };
        var measures = Measures();
        for (int m = 0; m < measures.Count; m++)
        {
            lines.Add(measures[m].Label.ToLowerInvariant() + ": " + Joined(table.Rows[m]));
        }

        if (MarksLine(replies, first) is { } marks)
        {
            lines.Add(marks);
        }

        return lines;
    }

    /// <summary>The replies the plain trend lines take at most (2026-11-28; 60 sparkline cells until then).</summary>
    public const int PlainTrendReplies = 10;

    // ── Tokens ─────────────────────────────────────────────────────────────

    public const string TokensHeading = "Tokens";
    public const string LastReplyColumn = "Last reply";

    /// <summary>
    /// The Tokens table's two summed columns (2026-11-30, Item #10, the user's pick: <c>Last reply · This run · This session</c>;
    /// <c>Conversation</c> and <c>Since launch</c> until then). This run is since launch, the last <c>/clear</c>, <c>/new</c> or a restore; This
    /// session adds a restored session's earlier launches. Records' first column is <see cref="ThisSessionColumn"/> too. Since 2026-12-24 (the
    /// user's pick) This run shows only with such an earlier part (<see cref="TokenTally.HasEarlier"/>): without one the two are the same. Pinned.
    /// </summary>
    public const string ThisRunColumn = "This run";

    public const string ThisSessionColumn = "This session";

    /// <summary>
    /// A cell whose column repeats the one to its right (2026-11-30, Item #3, the user's pick of four: a dim middle dot), and a cell with no
    /// figure (a dim dash), so no cell is ever blank. Pinned.
    /// </summary>
    public const string RepeatsCell = "·";

    public const string NoFigureCell = "—";

    /// <summary>A scope's note under the table: <c>This run: 1 reply reported no usage</c>.</summary>
    public static string ScopeNote(string column, string note) => column + ": " + note;

    /// <summary>The rows This session can't show while a restored session's earlier part is in (2026-11-30): the store keeps none of them.</summary>
    private static readonly HashSet<string> NotStoredRows = ["Requests", CacheReadLabel, CacheWriteLabel, CostLabel];

    /// <summary>
    /// The Tokens section's lines (2026-11-27): one table of the three scopes, the notes under it.
    /// </summary>
    /// <remarks>
    /// From 2026-11-28 (Item #2 of the /usage cleanup) a column whose every figure equalled the next one's joined it under one heading; since
    /// 2026-11-30 (Item #3, the user's pick: the space where the joined columns stood read as blank) the three columns always stand, each
    /// under its own heading, and a column that repeats the next one (<see cref="MergedScopes"/>' rule, per column) shows a dim
    /// <see cref="RepeatsCell"/> in each cell, the figures once in the run's right-most column; a cell with no figure a dim
    /// <see cref="NoFigureCell"/>. The columns are Last reply, This run and This session (Item #10), the cache's two rows by flags over the
    /// three (Item #12), and This session's unstored rows a dash while an earlier part is in. Since 2026-12-24 (the user's pick, seen in a private
    /// session: a column of dots under a meter named after it) This run is in the table only once a session was restored; else the meter and the
    /// notes are This session's, whose figures are the same.
    /// </remarks>
    private static List<IRenderable> TokensSection(TokenTally tally)
    {
        var lines = new List<IRenderable> { new SectionRule(SectionRule.Markup(TokensHeading)) };
        string runScope = RunScope(tally);
        // The cache meter (2026-12-05, the user's pick): This run's prompt read from the cache against the rest, over the table; only with a cache
        // read (This session's is a dash after a restore, so it's This run's; the same figures without one). Its pieces sum to its window, so no
        // cell reads free.
        var cache = CachePieces(tally.Conversation);
        if (cache.Count > 0)
        {
            lines.Add(new ContextMeter(cache, cache.Sum(p => p.Tokens), CacheHeadline(tally.Conversation, runScope), SystemPromptSummary.BodyIndent));
            lines.Add(new ContextLegend(CacheLegend(cache), SystemPromptSummary.BodyIndent));
        }

        var usages = new[] { tally.LastReply, tally.Conversation, tally.WholeSession };
        bool cacheRead = usages.Any(u => (u.CacheRead ?? 0) > 0);
        bool cacheWrite = usages.Any(u => (u.CacheWrite ?? 0) > 0);
        IReadOnlyList<(string Label, string Value)> Of(TokenUsage usage, bool averaged) =>
            usage.IsEmpty ? [] : Rows(usage, averaged, cacheRead, cacheWrite);
        var whole = Of(tally.WholeSession, averaged: true);
        if (tally.HasEarlier)
        {
            whole = [.. whole.Select(r => NotStoredRows.Contains(r.Label) ? (r.Label, NoFigureCell) : r)];
        }

        var last = (LastReplyColumn, Of(tally.LastReply, averaged: false));
        (string Head, IReadOnlyList<(string Label, string Value)> Rows)[] all = tally.HasEarlier
            ? [last, (ThisRunColumn, Of(tally.Conversation, averaged: true)), (ThisSessionColumn, whole)]
            : [last, (ThisSessionColumn, whole)];
        // Which columns repeat the next: every column of a run but its last (an empty column never joins one).
        var repeats = new bool[all.Length];
        int at = 0;
        foreach (var run in MergedScopes(all, s => string.Join('\n', s.Rows.Select(r => r.Label + '\t' + r.Value))))
        {
            for (int k = 0; k < run.Count - 1; k++)
            {
                repeats[at + k] = true;
            }

            at += run.Count;
        }

        // The rows' order is Rows' own over This session; a label only another column has keeps its place among them.
        var order = Rows(tally.WholeSession, averaged: true, cacheRead, cacheWrite).Select(r => r.Label).ToList();
        var labels = all.SelectMany(s => s.Rows.Select(r => r.Label)).Distinct().OrderBy(l => order.IndexOf(l) is int i and >= 0 ? i : int.MaxValue).ToList();
        int labelWidth = labels.Select(TextCells.Width).DefaultIfEmpty(0).Max();

        // Each row's cell per column: the figure, else the dot where the column repeats the next and the next has the row, else the dash.
        (string Text, bool Figure) Cell(int column, string label)
        {
            if (repeats[column])
            {
                int next = column + 1;
                while (next < all.Length && repeats[next])
                {
                    next++;
                }

                return all[next].Rows.Any(r => r.Label == label) ? (RepeatsCell, false) : (NoFigureCell, false);
            }

            return all[column].Rows.FirstOrDefault(r => r.Label == label).Value is { } value && value != NoFigureCell ? (value, true) : (NoFigureCell, false);
        }

        var widths = all.Select((s, i) => Math.Max(TextCells.Width(s.Head), labels.Select(l => TextCells.Width(Cell(i, l).Text)).DefaultIfEmpty(0).Max())).ToList();
        string indent = new(' ', SystemPromptSummary.BodyIndent);
        string gap = new(' ', SlashCommands.HelpColumnGap * 2);
        static string Right(string text, int cells) => new string(' ', Math.Max(0, cells - TextCells.Width(text))) + text;
        var head = new StringBuilder(indent + new string(' ', labelWidth));
        for (int i = 0; i < all.Length; i++)
        {
            head.Append(gap).Append(Right(all[i].Head, widths[i]));
        }

        lines.Add(new FittedMarkup("[" + Theme.DimText.ToMarkup() + "]" + Markup.Escape(head.ToString()) + "[/]"));
        string bold = new Style(Theme.Body.Foreground, decoration: Decoration.Bold).ToMarkup();
        foreach (string label in labels)
        {
            var line = new StringBuilder(indent).Append('[').Append(Theme.AccentSecondary.ToMarkup()).Append(']')
                .Append(Markup.Escape(label + new string(' ', labelWidth - TextCells.Width(label)))).Append("[/]");
            for (int i = 0; i < all.Length; i++)
            {
                var (text, figure) = Cell(i, label);
                string style = !figure ? Theme.DimText.ToMarkup() : i == 0 ? bold : Theme.Body.ToMarkup();
                line.Append(gap).Append('[').Append(style).Append(']').Append(Markup.Escape(Right(text, widths[i]))).Append("[/]");
            }

            lines.Add(new FittedMarkup(line.ToString()));
        }

        foreach (string note in TokenNotes(tally))
        {
            lines.Add(new FittedMarkup(indent + Theme.DimMarkup(note)));
        }

        return lines;
    }

    /// <summary>What the figures since launch are called (2026-12-24): <see cref="ThisRunColumn"/> once a session was restored, else <see cref="ThisSessionColumn"/>.</summary>
    private static string RunScope(TokenTally tally) => tally.HasEarlier ? ThisRunColumn : ThisSessionColumn;

    /// <summary>The scopes' notes under the table, in the columns' order.</summary>
    /// <remarks>Since 2026-11-30 (Item #10) the Last reply note only once This run counted something: just after a restore no reply was asked for yet.</remarks>
    private static IEnumerable<string> TokenNotes(TokenTally tally)
    {
        if (tally.LastReply.IsEmpty && !tally.Conversation.IsEmpty)
        {
            yield return ScopeNote(LastReplyColumn, NoReportNote);
        }

        if (tally.UnreportedReplies > 0)
        {
            yield return ScopeNote(RunScope(tally), Unreported(tally.UnreportedReplies));
        }
    }

    // ── Records ────────────────────────────────────────────────────────────

    // The rule reads Records alone since 2026-11-28 (Item #2 of the /usage cleanup, the user's ask): its "this conversation · all time" note
    // went, the column headings saying which is which.
    public const string RecordsHeading = "Records";

    /// <summary>
    /// The model column (2026-11-28, the user's call, after weighing "&lt;model&gt; all"): the model in use now, across every conversation the
    /// store holds; the status bar names it. "&lt;model&gt; ever" until then.
    /// </summary>
    public const string ThisModelColumn = "This model";

    /// <summary>The any-model column, the pair to <see cref="ThisModelColumn"/> ("Any model ever" until 2026-11-28).</summary>
    public const string AnyModelColumn = "Any model";
    public const string FastestLabel = "Fastest reply";
    public const string LongestLabel = "Longest answer";
    public const string SlowestLabel = "Slowest start";
    public const string WrittenLabel = "Written";

    /// <summary>
    /// The best this conversation holds when it is the model's best too, right after the figure (2026-11-28: <c>126 tok/s ★</c>); in the
    /// model's column when this run made it. Its "★ new" form went then: the star alone says it is a record.
    /// </summary>
    public const string RecordStar = "★";

    /// <summary>A rough page of prose, in tokens (2026-11-27): the Written row's pages, always shown with <c>≈</c>.</summary>
    public const int TokensPerPage = 650;

    /// <summary><c>reply 3</c>.</summary>
    public static string ReplyRef(int number) => "reply " + number.ToString(CultureInfo.InvariantCulture);

    /// <summary><c>≈ 19 pages</c>.</summary>
    public static string Pages(long tokens) => "≈ " + Plural((long)Math.Round(tokens / (double)TokensPerPage), "page", "pages");

    /// <summary>
    /// The Written cell: <c>8,512 tokens · ≈ 13 pages</c>, the pages left off while they would round to 0 (2026-11-28, the user's ask:
    /// <c>104 tokens</c>, not <c>104 tokens · ≈ 0 pages</c>).
    /// </summary>
    public static string WrittenCell(string tokens, long count) =>
        Math.Round(count / (double)TokensPerPage) >= 1 ? tokens + Sep + Pages(count) : tokens;

    /// <summary>Slowest start's context (2026-11-28, the user's ask): <c>at 34.8k context</c>.</summary>
    public static string AtContext(long tokens) => "at " + CompactNumber(tokens) + " context";

    /// <summary><paramref name="figure"/> and the star when <paramref name="star"/> (2026-11-28: the star always right after the figure).</summary>
    private static string Starred(string figure, bool star) => star ? figure + " " + RecordStar : figure;

    /// <summary>The widest a model's name is in the Records' heads and cells, cut in the middle past it.</summary>
    public const int RecordModelCap = 28;

    private static string Tps(double speed) => speed.ToString("F0", CultureInfo.InvariantCulture) + " tok/s";

    private static string Tokens(long tokens) => N0(tokens) + " tokens";

    private static string Secs(long ms) => (ms / 1000d).ToString("F1", CultureInfo.InvariantCulture) + " s";

    /// <summary>A conversation column with no figure in the plain lines (2026-11-27, the last-3 review's #39). Pinned.</summary>
    public const string NoRecordYet = "none yet";

    /// <summary>
    /// The replies the conversation column counts (2026-11-27, the last-3 review's #8 and #38): the ones <paramref name="model"/> answered
    /// (ignoring case), so another model's reply or a bot on another model never holds the model's record; all of them with no model.
    /// </summary>
    private static List<ReplyPoint> OwnReplies(IReadOnlyList<ReplyPoint> replies, string? model) => model is null
        ? [.. replies]
        : [.. replies.Where(r => string.Equals(r.Model, model, StringComparison.OrdinalIgnoreCase))];

    /// <summary>
    /// The saved bests with this conversation's replies folded in (2026-11-27, the last-3 review's #10 and #15): the store holds only what
    /// it saved, so a reply it won't hold (<see cref="ReplyPoint.Unsaved"/>) or a model with no saved best yet would show a record short of
    /// the conversation's. Speed, longest and slowest start are the higher of the two; Written adds the unsaved replies' output (the saved
    /// ones are in the store's sum already). The model's column from the replies <paramref name="model"/> answered, a new best when the
    /// store has none; any model's from every reply, each its own model as holder. <see cref="ModelBests.None"/> (no store) stays as it is,
    /// so the all-time columns still show only with saved figures. Pure.
    /// </summary>
    internal static ModelBests Merged(IReadOnlyList<ReplyPoint> replies, ModelBests bests, string? model)
    {
        ArgumentNullException.ThrowIfNull(replies);
        ArgumentNullException.ThrowIfNull(bests);
        if (!bests.Any)
        {
            return bests;
        }

        var mine = bests.ThisModel;
        if (model is not null)
        {
            var own = OwnReplies(replies, model);
            if (own.Count > 0)
            {
                mine = Folded(mine ?? new ModelBest(model, null, null, null, null, 0), own);
            }
        }

        var speed = bests.Speed;
        var longest = bests.LongestOutput;
        var slowest = bests.SlowestStart;
        long written = bests.Written;
        foreach (var r in replies)
        {
            if (r.Model is not { } holder || SessionText.IsSideTurnModel(holder))
            {
                continue;
            }

            if (r.TokensPerSecond is { } tps && (speed is null || tps > speed.Value.Value))
            {
                speed = (tps, holder);
            }

            if (r.Output is { } output and > 0 && (longest is null || output > longest.Value.Value))
            {
                longest = (output, holder);
            }

            if (r.FirstToken is { } wait && (slowest is null || (long)wait.TotalMilliseconds > slowest.Value.Ms))
            {
                slowest = ((long)wait.TotalMilliseconds, r.Context, holder);
            }

            if (r.Unsaved)
            {
                written += r.Output ?? 0;
            }
        }

        return new ModelBests(mine, speed, longest, slowest, written);
    }

    /// <summary>One model's saved best with its replies in this conversation folded in (<see cref="Merged"/>'s model column).</summary>
    private static ModelBest Folded(ModelBest best, IReadOnlyList<ReplyPoint> own)
    {
        double? speed = best.Speed;
        long? longest = best.LongestOutput;
        long? slowestMs = best.SlowestStartMs;
        long? slowestContext = best.SlowestStartContext;
        long written = best.Written;
        foreach (var r in own)
        {
            if (r.TokensPerSecond is { } tps && (speed is null || tps > speed))
            {
                speed = tps;
            }

            if (r.Output is { } output and > 0 && (longest is null || output > longest))
            {
                longest = output;
            }

            if (r.FirstToken is { } wait && (slowestMs is null || (long)wait.TotalMilliseconds > slowestMs))
            {
                (slowestMs, slowestContext) = ((long)wait.TotalMilliseconds, r.Context);
            }

            if (r.Unsaved)
            {
                written += r.Output ?? 0;
            }
        }

        return best with { Speed = speed, LongestOutput = longest, SlowestStartMs = slowestMs, SlowestStartContext = slowestContext, Written = written };
    }

    /// <summary>
    /// The Records' cells (2026-11-27): a row each, this conversation's, the model's and any model's (null where there is none). Pure. Since
    /// the last-3 review (2026-11-27): the conversation's from the replies the model answered (#8, #38), the model's and any model's from
    /// <see cref="Merged"/> (#10, #15), and "★ new" only for a best this run made, not one a restored conversation brought back (#36).
    /// </summary>
    internal static IReadOnlyList<(string Label, string? Conversation, string? Model, string? Any)> RecordCells(IReadOnlyList<ReplyPoint> replies, ModelBests bests, string? model)
    {
        ArgumentNullException.ThrowIfNull(replies);
        ArgumentNullException.ThrowIfNull(bests);
        return Cells(OwnReplies(replies, model), Merged(replies, bests, model));
    }

    private static List<(string Label, string? Conversation, string? Model, string? Any)> Cells(List<ReplyPoint> own, ModelBests merged)
    {
        var mine = merged.ThisModel;
        const double Tolerance = 0.05;
        var rows = new List<(string, string?, string?, string?)>(4);

        ReplyPoint? fastest = Best(own, r => r.TokensPerSecond);
        bool speedBest = fastest?.TokensPerSecond is { } f && mine?.Speed is { } ms && f >= ms - Tolerance;
        bool speedNew = speedBest && !fastest!.Value.Seeded;
        rows.Add((FastestLabel,
            fastest is { TokensPerSecond: { } fs } ? Starred(Tps(fs), speedBest) + Sep + ReplyRef(fastest.Value.Number) : null,
            mine?.Speed is { } msp ? Starred(Tps(msp), speedNew) : null,
            merged.Speed is { } any ? Tps(any.Value) + Sep + CutMiddle(any.Model, RecordModelCap) : null));

        ReplyPoint? longest = Best(own, r => r.Output is > 0 ? r.Output : null);
        bool longBest = longest?.Output is { } lo && mine?.LongestOutput is { } ml && lo >= ml;
        bool longNew = longBest && !longest!.Value.Seeded;
        rows.Add((LongestLabel,
            longest is { Output: { } lt } ? Starred(Tokens(lt), longBest) + Sep + ReplyRef(longest.Value.Number) : null,
            mine?.LongestOutput is { } mlg ? Starred(Tokens(mlg), longNew) : null,
            merged.LongestOutput is { } anyLong ? Tokens(anyLong.Value) + Sep + CutMiddle(anyLong.Model, RecordModelCap) : null));

        ReplyPoint? slowest = Best(own, r => r.FirstToken?.TotalMilliseconds);
        rows.Add((SlowestLabel,
            slowest is { FirstToken: { } st } ? Secs((long)st.TotalMilliseconds) + Sep + ReplyRef(slowest.Value.Number) + (slowest.Value.Context is { } c ? Sep + AtContext(c) : "") : null,
            mine?.SlowestStartMs is { } sm ? Secs(sm) + (mine.SlowestStartContext is { } sc ? Sep + AtContext(sc) : "") : null,
            merged.SlowestStart is { } anySlow ? Secs(anySlow.Ms) + Sep + CutMiddle(anySlow.Model, RecordModelCap) : null));

        long written = own.Sum(r => r.Output ?? 0);
        rows.Add((WrittenLabel,
            written > 0 ? WrittenCell(Tokens(written), written) : null,
            mine is { Written: > 0 } ? WrittenCell(CompactNumber(mine.Written) + " tokens", mine.Written) : null,
            merged.Written > 0 ? WrittenCell(CompactNumber(merged.Written) + " tokens", merged.Written) : null));
        return rows;
    }

    /// <summary>The reply with the highest <paramref name="value"/>, the earliest on a tie; null when none has one.</summary>
    private static ReplyPoint? Best<T>(IReadOnlyList<ReplyPoint> replies, Func<ReplyPoint, T?> value) where T : struct, IComparable<T>
    {
        ReplyPoint? best = null;
        T top = default;
        foreach (var reply in replies)
        {
            if (value(reply) is { } v && (best is null || v.CompareTo(top) > 0))
            {
                (best, top) = (reply, v);
            }
        }

        return best;
    }

    /// <summary>
    /// Whether the Records show (2026-11-28, Item #2 of the /usage cleanup, the user's call: one reply compared with itself said nothing): from
    /// the second reply the model answered, or once the store holds another conversation's figures to compare against, its written tokens (the
    /// model's or any model's) more than this conversation's own. The store saves this conversation's turns as they happen, so "the store has
    /// data" alone would hold after reply 1.
    /// </summary>
    internal static bool RecordsShow(IReadOnlyList<ReplyPoint> replies, ModelBests bests, string? model)
    {
        ArgumentNullException.ThrowIfNull(replies);
        ArgumentNullException.ThrowIfNull(bests);
        var own = OwnReplies(replies, model);
        return own.Count >= 2
            || (bests.ThisModel?.Written ?? 0) > own.Sum(r => r.Output ?? 0)
            || bests.Written > replies.Sum(r => r.Output ?? 0);
    }

    /// <summary>Whether any model's column says something the model's doesn't: its holder another model, or its figure another.</summary>
    private static bool AnyDiffers(ModelBests bests, string? model) =>
        (bests.Speed is { } s && (!string.Equals(s.Model, model, StringComparison.OrdinalIgnoreCase)))
        || (bests.LongestOutput is { } l && (!string.Equals(l.Model, model, StringComparison.OrdinalIgnoreCase)))
        || (bests.SlowestStart is { } w && (!string.Equals(w.Model, model, StringComparison.OrdinalIgnoreCase)))
        || (bests.ThisModel is { } mine && bests.Written != mine.Written);

    /// <summary>
    /// The Records section's lines (2026-11-27): three columns, two when narrow or the any-model column says nothing new; none with nothing to
    /// show. The columns read <see cref="Merged"/>'s bests (the last-3 review's #18: a model with no saved best gets its column from this
    /// conversation's replies).
    /// </summary>
    private static List<IRenderable> RecordsSection(IReadOnlyList<ReplyPoint> replies, ModelBests bests, string? model, int width)
    {
        var lines = new List<IRenderable>();
        var merged = Merged(replies, bests, model);
        var cells = Cells(OwnReplies(replies, model), merged);
        if (cells.All(c => c.Conversation is null && c.Model is null) || !RecordsShow(replies, bests, model))
        {
            return lines;
        }

        // ThisConversationColumn ("This conversation") until 2026-11-30 (Item #10, the user's pick: one name for one span, the seeded replies
        // spanning the whole session).
        var heads = new List<string> { ThisSessionColumn };
        bool withModel = model is not null && merged.ThisModel is not null;
        if (withModel)
        {
            heads.Add(ThisModelColumn);
        }

        bool withAny = withModel && merged.Any && AnyDiffers(merged, model);
        if (withAny)
        {
            heads.Add(AnyModelColumn);
        }

        int labelWidth = cells.Max(c => TextCells.Width(c.Label));
        string gap = new(' ', SlashCommands.HelpColumnGap * 2);
        List<int> Widths(int columns) => [.. Enumerable.Range(0, columns).Select(i => Math.Max(TextCells.Width(heads[i]),
            cells.Max(c => TextCells.Width((i == 0 ? c.Conversation : i == 1 ? c.Model : c.Any) ?? ""))))];
        int columns = heads.Count;
        while (columns > 1 && SystemPromptSummary.BodyIndent + labelWidth + Widths(columns).Sum(w => w + gap.Length) > width)
        {
            columns--;
        }

        var widths = Widths(columns);
        lines.Add(new SectionRule(SectionRule.Markup(RecordsHeading)));
        string indent = new(' ', SystemPromptSummary.BodyIndent);
        static string Pad(string text, int cells) => text + new string(' ', Math.Max(0, cells - TextCells.Width(text)));
        var head = new StringBuilder(indent + new string(' ', labelWidth));
        for (int i = 0; i < columns; i++)
        {
            head.Append(gap).Append(Pad(heads[i], widths[i]));
        }

        lines.Add(new FittedMarkup(Theme.DimMarkup(head.ToString().TrimEnd())));
        foreach (var c in cells)
        {
            var line = new StringBuilder(indent).Append('[').Append(Theme.AccentSecondary.ToMarkup()).Append(']').Append(Markup.Escape(Pad(c.Label, labelWidth))).Append("[/]");
            for (int i = 0; i < columns; i++)
            {
                string cell = (i == 0 ? c.Conversation : i == 1 ? c.Model : c.Any) ?? "";
                line.Append(gap).Append(Markup.Escape(Pad(cell, widths[i])));
            }

            lines.Add(new FittedMarkup(line.ToString().TrimEnd()));
        }

        return lines;
    }

    /// <summary>
    /// The records as plain lines (2026-11-27, no pane): <c>fastest reply: 187 tok/s · reply 3 (this model 187 tok/s · any model 412 tok/s · Qwen-4B)</c>
    /// (the column words since Item #2 of the /usage cleanup, the user's call); the all-time parts only with saved figures. None with nothing to show.
    /// </summary>
    public static IReadOnlyList<string> RecordLines(IReadOnlyList<ReplyPoint> replies, ModelBests bests, string? model)
    {
        ArgumentNullException.ThrowIfNull(replies);
        ArgumentNullException.ThrowIfNull(bests);
        var merged = Merged(replies, bests, model);
        var cells = Cells(OwnReplies(replies, model), merged);
        if (cells.All(c => c.Conversation is null && c.Model is null) || !RecordsShow(replies, bests, model))
        {
            return [];
        }

        bool withAny = merged.Any && AnyDiffers(merged, model);
        var lines = new List<string>(4);
        foreach (var c in cells)
        {
            var extra = new List<string>(2);
            if (c.Model is { } m && model is not null)
            {
                extra.Add(ThisModelColumn.ToLowerInvariant() + " " + m);
            }

            if (withAny && c.Any is { } a)
            {
                extra.Add(AnyModelColumn.ToLowerInvariant() + " " + a);
            }

            lines.Add(c.Label.ToLowerInvariant() + ": " + (c.Conversation ?? NoRecordYet) + (extra.Count > 0 ? " (" + string.Join(Sep, extra) + ")" : ""));
        }

        return lines;
    }

    // ── Side runs ──────────────────────────────────────────────────────────

    /// <summary>The section of what ran apart from this chat's figures (skill learning, <c>/claude</c>, the bots, the advisors).</summary>
    /// <remarks>"Side runs" since 2026-11-29 (the user's pick; "Other runs" until then): the ones in the totals first (skill learning,
    /// compaction, the Ralph reviewer, the category suggestions, the skill drafts), then the ones apart (<c>/claude</c>, the bots, the advisors).</remarks>
    public const string SideRunsHeading = "Side runs";

    private static List<(string Label, string Value)> SideRows(TokenTally tally)
    {
        var rows = InTotalsRows(tally);
        rows.AddRange(ApartRows(tally));
        return rows;
    }

    // ── The tab ────────────────────────────────────────────────────────────

    /// <summary>
    /// The merged tab and its stops (2026-11-27): the content, the line of each row the cursor visits (every breakdown row but Free and Over),
    /// those rows, and the stop the cursor starts on (the first tool group, else the first stop; -1 with none).
    /// </summary>
    public sealed record StatisticsLayoutResult(IRenderable Content, IReadOnlyList<int> Stops, IReadOnlyList<ContextRow> StopRows, int InitialStop);

    /// <summary>The merged Context tab's renderable (<see cref="StatisticsLayout"/>'s).</summary>
    public static IRenderable StatisticsTab(TokenTally tally, ContextFacts facts, IReadOnlyList<ReplyPoint> replies, ModelBests bests, string? model, int width) =>
        StatisticsLayout(tally, facts, replies, bests, model, width).Content;

    /// <summary>
    /// The merged tab (2026-11-27, G7): the top and the breakdown (<see cref="ContextParts"/>) with no rule, then, once anything was counted
    /// or a restored conversation brought replies, Trend, Tokens and Records; with nothing counted the Tokens rule over <see cref="NothingCounted"/>
    /// (alone with no replies either); Side runs last when any ran.
    /// <paramref name="width"/> is the body's cells, its indent included. Since 2026-11-29 (the user's ask and picks) <paramref name="models"/>
    /// adds the Models section (the Bench tab's In use until then) right under the tree, above Trend, on every path; null leaves it out.
    /// Since 2026-11-30 (the user's ask) that place held the one-model copy (headed Model), left out with no model connected; the full table is
    /// Bench's again. Since 2026-12-05 (the user's pick) the copy is gone: the model line above the meter names the model (<see cref="ContextFacts.ModelId"/>).
    /// </summary>
    public static StatisticsLayoutResult StatisticsLayout(TokenTally tally, ContextFacts facts, IReadOnlyList<ReplyPoint> replies, ModelBests bests, string? model, int width)
    {
        ArgumentNullException.ThrowIfNull(tally);
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(replies);
        ArgumentNullException.ThrowIfNull(bests);
        var (lines, stops, stopRows) = ContextParts(facts, width);
        void Section(List<IRenderable> section)
        {
            if (section.Count > 0)
            {
                lines.Add(new Text(" "));
                lines.AddRange(section);
            }
        }

        // A restored conversation brings its replies with nothing counted since launch (2026-11-27, the last-3 review's #27): its trend and
        // records still show, the Tokens rule over "nothing counted" between them.
        var nothing = new List<IRenderable> { new SectionRule(SectionRule.Markup(TokensHeading)), new FittedMarkup(new string(' ', SystemPromptSummary.BodyIndent) + Theme.DimMarkup(NothingCounted)) };
        // "Nothing counted" by This session since 2026-11-30 (Item #10): just after a restore the earlier launches' figures show.
        if (tally.WholeSession.IsEmpty && replies.Count == 0)
        {
            Section(nothing);
        }
        else
        {
            Section(TrendSection(replies, width));
            Section(tally.WholeSession.IsEmpty ? nothing : TokensSection(tally));
            Section(RecordsSection(replies, bests, model, width));
        }

        // The Claude Code plan's limits (2026-12-11, the user's ask): after Tokens and Records, before Side runs.
        Section(LabeledSection(global::NeonSidekick.Claude.ClaudeCliText.PlanLimitsHeading, facts.PlanLimits));

        var other = SideRows(tally);
        if (other.Count > 0)
        {
            int labels = other.Max(r => TextCells.Width(r.Label));
            var section = new List<IRenderable> { new SectionRule(SectionRule.Markup(SideRunsHeading)) };
            foreach (var (label, value) in other)
            {
                section.Add(new FittedMarkup(new string(' ', SystemPromptSummary.BodyIndent) + "[" + Theme.AccentSecondary.ToMarkup() + "]"
                    + Markup.Escape(label + new string(' ', labels - TextCells.Width(label))) + "[/]" + new string(' ', SlashCommands.HelpColumnGap) + Markup.Escape(value)));
            }

            Section(section);
        }

        int initial = stopRows.Count == 0 ? -1 : Math.Max(0, stopRows.ToList().FindIndex(r => r.Kind == ContextRowKind.Group));
        return new StatisticsLayoutResult(new Rows(lines), stops, stopRows, initial);
    }

    /// <summary>A section of label and value rows under its rule, the labels as wide as the widest (2026-12-11, Plan limits); none with no rows.</summary>
    private static List<IRenderable> LabeledSection(string heading, IReadOnlyList<(string Label, string Value)> rows)
    {
        if (rows.Count == 0)
        {
            return [];
        }

        int labels = rows.Max(r => TextCells.Width(r.Label));
        var section = new List<IRenderable> { new SectionRule(SectionRule.Markup(heading)) };
        foreach (var (label, value) in rows)
        {
            section.Add(new FittedMarkup(new string(' ', SystemPromptSummary.BodyIndent) + "[" + Theme.AccentSecondary.ToMarkup() + "]"
                + Markup.Escape(label + new string(' ', labels - TextCells.Width(label))) + "[/]" + new string(' ', SlashCommands.HelpColumnGap) + Markup.Escape(value)));
        }

        return section;
    }

    /// <summary>
    /// The top and the breakdown as lines (2026-11-27): the meter with the headline at its right (the headline alone without a window), the
    /// legend, the reference line, a blank line, then a line per row; the stops are the rows' lines. The Claude Code server's one line instead.
    /// </summary>
    private static (List<IRenderable> Lines, List<int> Stops, List<ContextRow> StopRows) ContextParts(ContextFacts facts, int width)
    {
        string indent = new(' ', SystemPromptSummary.BodyIndent);
        // A blank line, then the model line (2026-12-05, the user's picks), neither a stop; neither with no model.
        var lines = new List<IRenderable>();
        if (facts.ModelId is { Length: > 0 } id)
        {
            string tail = ModelLineTail(facts);
            string cut = CutMiddle(id, Math.Max(8, width - SystemPromptSummary.BodyIndent - TextCells.Width(tail)));
            lines.Add(new Text(" "));
            lines.Add(new FittedMarkup(indent + "[" + Theme.Body.ToMarkup() + "]" + Markup.Escape(cut) + "[/]" + (tail.Length > 0 ? Theme.DimMarkup(tail) : "")));
        }

        lines.AddRange(
        [
            facts.Window is { } window
                ? new ContextMeter(BarPieces(facts), window.Tokens, ContextHeadline(facts), SystemPromptSummary.BodyIndent)
                : new FittedMarkup(indent + "[" + Theme.Body.ToMarkup() + "]" + Markup.Escape(ContextHeadline(facts)) + "[/]"),
            new ContextLegend(LegendParts(facts), SystemPromptSummary.BodyIndent),
        ]);
        if (ContextReference(facts) is { } reference)
        {
            lines.Add(new FittedMarkup(indent + Theme.DimMarkup(reference)));
        }

        lines.Add(new Text(" "));
        var rows = ContextRows(facts);
        // The share in a column of its own (2026-11-29, the user's ask and pick; left out with no window), Details after it. Column headings
        // and a rule under them came that day; the rule and the label heading went on 2026-11-30 (the user's pick, option B of three), and the
        // headings line itself on 2026-12-07 (the user's ask: the meter's legend names the pieces and the values read for themselves). Each
        // column as wide as its widest cell.
        int labels = Math.Max(1, Math.Min(LabelCap, rows.Select(r => TextCells.Width(RowLabel(r))).DefaultIfEmpty(0).Max()));
        int values = Math.Max(1, rows.Select(r => TextCells.Width(r.Value)).DefaultIfEmpty(0).Max());
        bool shareColumn = facts.Window is not null;
        int shares = shareColumn ? Math.Max(1, rows.Select(r => TextCells.Width(r.Share ?? "")).DefaultIfEmpty(0).Max()) : 0;
        bool bars = width >= RowBarMinWidth;
        long largest = rows.Where(r => r.Piece is not (ContextPiece.Free or ContextPiece.Over) && !r.Off).Select(r => r.Tokens).DefaultIfEmpty(0).Max();
        string gap = new(' ', SlashCommands.HelpColumnGap);
        int noteRoom = Math.Max(1, width - SystemPromptSummary.BodyIndent - labels - values - 2 * gap.Length - (bars ? RowBarCells + gap.Length : 0)
            - (shareColumn ? shares + gap.Length : 0));
        var stops = new List<int>();
        var stopRows = new List<ContextRow>();
        foreach (var row in rows)
        {
            string label = CutToCells(RowLabel(row), labels);
            var labelStyle = row.Off ? Theme.DimText : row.Sub ? Theme.Body : PieceStyle(row.Piece);
            var valueStyle = row.Off ? Theme.DimText : row.Piece == ContextPiece.Over ? new Style(Theme.Warn) : Theme.Body;
            var line = new StringBuilder(indent)
                .Append('[').Append(labelStyle.ToMarkup()).Append(']').Append(Markup.Escape(label + new string(' ', labels - TextCells.Width(label)))).Append("[/]")
                .Append(gap)
                .Append('[').Append(valueStyle.ToMarkup()).Append(']').Append(Markup.Escape(new string(' ', values - TextCells.Width(row.Value)) + row.Value)).Append("[/]");
            if (bars)
            {
                string bar = row.Off || row.Piece is ContextPiece.Free or ContextPiece.Over ? "" : RowBar(row.Tokens, largest, RowBarCells);
                line.Append(gap);
                if (bar.Length > 0)
                {
                    line.Append('[').Append(new Style(PieceColor(row.Piece)).ToMarkup()).Append(']').Append(bar).Append("[/]");
                }

                line.Append(new string(' ', RowBarCells - TextCells.Width(bar)));
            }

            if (shareColumn)
            {
                string share = row.Share ?? "";
                line.Append(gap).Append('[').Append((row.Off ? Theme.DimText : Theme.Body).ToMarkup()).Append(']')
                    .Append(Markup.Escape(new string(' ', shares - TextCells.Width(share)) + share)).Append("[/]");
            }

            string detail = shareColumn ? row.Detail : row.Note;
            if (detail.Length > 0)
            {
                line.Append(gap).Append(Theme.DimMarkup(TextCells.Cut(detail, noteRoom)));
            }

            if (row.Piece is not (ContextPiece.Free or ContextPiece.Over))
            {
                stops.Add(lines.Count);
                stopRows.Add(row);
            }

            lines.Add(new FittedMarkup(line.ToString()));
        }

        if (facts.ClaudeCode)
        {
            // The breakdown on the Claude Code server since 2026-12-11 (the user's ask), the conversation's note under it.
            lines.Add(new Text(" "));
            lines.Add(new FittedMarkup(indent + Theme.DimMarkup(ClaudeCodeContext)));
        }

        return (lines, stops, stopRows);
    }

    /// <summary>The top and the breakdown alone (the merged tab's start), at <paramref name="width"/> cells.</summary>
    public static IRenderable ContextTab(ContextFacts facts, int width)
    {
        ArgumentNullException.ThrowIfNull(facts);
        return new Rows(ContextParts(facts, width).Lines);
    }

    /// <summary>The legend's parts in the meter's order: a piece, its word and its figure; pictures only when there are some, free or over with a window.</summary>
    public static IReadOnlyList<(ContextPiece Piece, string Word, string Value)> LegendParts(ContextFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var parts = new List<(ContextPiece, string, string)>(6)
        {
            (ContextPiece.Prompt, LegendPrompt, CompactNumber(facts.Scaled(facts.PromptTokens))),
            (ContextPiece.Tools, LegendTools, CompactNumber(facts.Scaled(facts.ToolTokens))),
            (ContextPiece.History, LegendHistory, CompactNumber(facts.Scaled(facts.HistoryTokens ?? 0))),
        };
        if (facts.History is { } history)
        {
            if (history.Pictures > 0)
            {
                parts.Add((ContextPiece.Pictures, LegendPictures, CompactNumber(facts.Scaled(history.PictureTokenCount))));
            }

            parts.Add((ContextPiece.Thinking, LegendThinking, CompactNumber(facts.Scaled(history.ThinkingTokens))));
        }

        if (facts.Window is { } window)
        {
            long free = window.Tokens - facts.ShownEstimate;   // scaled with the pieces (2026-11-28)
            parts.Add(free >= 0 ? (ContextPiece.Free, LegendFree, CompactNumber(free)) : (ContextPiece.Over, LegendOver, CompactNumber(-free)));
        }

        return parts;
    }

    /// <summary>The plain legend (no pane): <c>prompt 4.1k · tools 24.7k · history 155 · thinking 0 · free 122.5k</c>, no marks.</summary>
    public static string PlainLegend(ContextFacts facts) => string.Join(Sep, LegendParts(facts).Select(p => p.Word + " " + p.Value));
}

/// <summary>
/// The Context tab's meter (2026-11-27): <c>▰</c> per piece in its color (<see cref="UsageText.BarCells"/>), <c>▱</c> in the dimmer color for
/// what is free, the warning cell past the window, then the headline at its right. With no color each piece keeps its own shade
/// (<see cref="UsageText.PieceGlyph"/>) and free reads <c>░</c>, since <c>▰</c> has none. One line, indented <paramref name="indent"/>.
/// </summary>
internal sealed class ContextMeter(IReadOnlyList<(ContextPiece Piece, long Tokens)> pieces, long window, string headline, int indent) : IRenderable
{
    public Measurement Measure(RenderOptions options, int maxWidth) => new(1, maxWidth);

    public IEnumerable<Segment> Render(RenderOptions options, int maxWidth)
    {
        // The indent taken off once (2026-11-27, the last-3 review's #11: twice left the meter short of the line); with too little room the
        // headline alone, still one line (#30: the Context tab's stops count a line a renderable).
        int headWidth = TextCells.Width(headline);
        int width = maxWidth - indent - UsageText.MeterGap - headWidth;
        if (width < UsageText.MeterMinCells)
        {
            return [new Segment(new string(' ', Math.Min(indent, maxWidth))), new Segment(TextCells.Cut(headline, Math.Max(0, maxWidth - indent)), Theme.Body)];
        }

        var cells = UsageText.BarCells(pieces, window, width);
        bool over = pieces.Sum(p => p.Tokens) > window;
        bool noColor = !Theme.HasBackgrounds(options);
        var segments = new List<Segment>(pieces.Count + 5) { new(new string(' ', indent)) };
        int used = 0;
        for (int i = 0; i < pieces.Count; i++)
        {
            if (cells[i] > 0)
            {
                char glyph = noColor ? UsageText.PieceGlyph(pieces[i].Piece, noColor: true) : UsageText.MeterFull;
                segments.Add(new Segment(new string(glyph, cells[i]), new Style(UsageText.PieceColor(pieces[i].Piece))));
                used += cells[i];
            }
        }

        if (over && used < width)
        {
            segments.Add(new Segment(noColor ? "!" : UsageText.MeterFull.ToString(), new Style(Theme.Warn)));
            used++;
        }

        if (used < width)
        {
            segments.Add(new Segment(new string(noColor ? '░' : UsageText.MeterEmpty, width - used), new Style(Theme.Dimmer)));
        }

        segments.Add(new Segment(new string(' ', UsageText.MeterGap) + headline, Theme.Body));
        return segments;
    }
}

/// <summary>
/// The Context tab's legend (2026-11-27): each piece's mark in its color then its word and figure, <c>▱</c> for free; with no color the marks
/// are the meter's shades, so each word still names its cells. One line, cut to the room.
/// </summary>
internal sealed class ContextLegend(IReadOnlyList<(ContextPiece Piece, string Word, string Value)> parts, int indent) : IRenderable
{
    public Measurement Measure(RenderOptions options, int maxWidth) => new(1, maxWidth);

    public IEnumerable<Segment> Render(RenderOptions options, int maxWidth)
    {
        bool noColor = !Theme.HasBackgrounds(options);
        var markup = new StringBuilder(new string(' ', indent));
        for (int i = 0; i < parts.Count; i++)
        {
            var (piece, word, value) = parts[i];
            char mark = piece is ContextPiece.Free ? (noColor ? '░' : UsageText.MeterEmpty)
                : noColor ? piece == ContextPiece.Over ? '!' : UsageText.PieceGlyph(piece, noColor: true)
                : UsageText.MeterFull;
            markup.Append(i > 0 ? UsageText.LegendGap : "")
                .Append('[').Append(new Style(UsageText.PieceColor(piece)).ToMarkup()).Append(']').Append(mark).Append("[/] ")
                .Append(Markup.Escape(word + " " + value));
        }

        return ((IRenderable)new FittedMarkup(markup.ToString())).Render(options, maxWidth);
    }
}

using NeonSidekick.Sql;
using NeonSidekick.Web;

namespace NeonSidekick.Pdf;

/// <summary>A page rebuilt with its tables (2026-12-05, Item #24): its text (null when no table was found: the page's own text stands), the tables found, and the table-like blocks left as text.</summary>
public sealed record PdfTableRebuild(string? Text, int Tables, int Unsure);

/// <summary>
/// Clearly aligned tables found in a page's text items (2026-12-05, Item #24, feature idea #35), pure C# over
/// <see cref="BrowserPdfReader.ItemsExpression"/>'s items, so it is tested without a browser:
/// <list type="bullet">
/// <item>items on one baseline (within half the median line height) make a row; within a row, items closer than about half a line height
/// join into a run (a word split into font subsets, or pdf.js's own space items), whitespace alone dropped;</item>
/// <item>a table is three or more rows of two or more runs close together, whose runs fall into the same columns (the runs' spans merged
/// across those rows) with no two runs of a row in one column, and at least two columns aligned (left edges, or right edges for figures,
/// within <see cref="AlignPoints"/>); runs as wide as prose (two columns of a page's text) are not a table;</item>
/// <item>the first row is the header, as Word's tables read; a row with cells under only some columns, closer to the row above than the
/// table's row gap, is a wrapped cell joined to the cell above; otherwise a row with blanks;</item>
/// <item>a block that looks like a table but fails (a run that spans two columns) stays text and is counted as unsure.</item>
/// </list>
/// A page with a table is written again: the items outside every table in pdf.js's own order, a line ending where an item ends one (as the
/// page's own text reads, so two columns of prose stay two columns: 2026-12-06, review #18, rows read left to right ran across them), and
/// each table as Markdown at the place of its first item, its cells made safe as <see cref="SqlText.TableCell"/> makes Word's. Rotated items
/// are kept as text and never join a table.
/// </summary>
public static class PdfTables
{
    /// <summary>How far apart two edges may be and still line up, in points.</summary>
    public const double AlignPoints = 2;

    private sealed record Run(double Left, double Right, string Text);

    /// <summary>A row: its baseline, its runs left to right, whether rotated, and the indexes of its items in pdf.js's order.</summary>
    private sealed record Row(double Y, List<Run> Runs, bool Rotated, List<int> Items);

    /// <summary>The page's text rebuilt around its tables, or no text when none was found.</summary>
    public static PdfTableRebuild Rebuild(IReadOnlyList<PdfTextItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var rows = Rows(items, out double line);
        var tablesAt = new Dictionary<int, List<string>>();
        var inTable = new HashSet<int>();
        int tables = 0, unsure = 0, unsureThrough = 0;
        // Whether the last unsure block's count still stands to be withdrawn (2026-12-08, review #32): a table found inside it was that block's
        // answer, so it isn't unsure after all, once, however many tables it holds.
        bool blockOpen = false;
        for (int i = 0; i < rows.Count;)
        {
            if (Table(rows, i, line, out int end, out var table) is { } found)
            {
                if (!found)
                {
                    // 2026-12-08, review fix #35: an unsure block is tried again from its next row, so a real table under a misaligned
                    // caption row is still found; the block is counted once, however many of its rows are tried.
                    if (i >= unsureThrough)
                    {
                        unsure++;
                        blockOpen = true;
                    }

                    unsureThrough = Math.Max(unsureThrough, end);
                    i++;
                    continue;
                }

                tables++;
                if (i < unsureThrough && blockOpen)
                {
                    unsure--;
                    blockOpen = false;
                }

                var indexes = rows.Skip(i).Take(end - i).SelectMany(r => r.Items).ToList();
                inTable.UnionWith(indexes);
                tablesAt[indexes.Min()] = table!;
                i = end;
                continue;
            }

            i++;
        }

        if (tables == 0)
        {
            return new PdfTableRebuild(null, 0, unsure);
        }

        var text = new System.Text.StringBuilder();
        for (int n = 0; n < items.Count; n++)
        {
            if (tablesAt.TryGetValue(n, out var table))
            {
                text.Append('\n').AppendJoin('\n', table).Append('\n');
            }

            if (!inTable.Contains(n))
            {
                text.Append(items[n].Text);
                if (items[n].LineEnd)
                {
                    text.Append('\n');
                }
            }
        }

        return new PdfTableRebuild(BrowserPdfReader.TidyText(text.ToString()), tables, unsure);
    }

    /// <summary>The rows top to bottom, each its runs left to right; <paramref name="line"/> the median item height.</summary>
    private static List<Row> Rows(IReadOnlyList<PdfTextItem> items, out double line)
    {
        var heights = items.Where(i => i.H > 0 && i.Text.Trim().Length > 0).Select(i => i.H).Order().ToList();
        line = heights.Count > 0 ? heights[heights.Count / 2] : 10;
        double tolerance = line / 2;
        var rows = new List<(double Y, List<(PdfTextItem Item, int Index)> Items, bool Rotated)>();
        foreach (var (item, index) in items.Select((item, index) => (item, index)).Where(p => p.item.Text.Trim().Length > 0).OrderByDescending(p => p.item.Y))
        {
            int at = rows.FindIndex(r => !r.Rotated && !item.Rotated && Math.Abs(r.Y - item.Y) <= tolerance);
            if (at < 0)
            {
                rows.Add((item.Y, [(item, index)], item.Rotated));
            }
            else
            {
                rows[at].Items.Add((item, index));
            }
        }

        double join = line * 0.6;
        var result = new List<Row>(rows.Count);
        foreach (var (y, list, rotated) in rows)
        {
            var runs = new List<Run>();
            var sorted = rotated ? list.Select(p => p.Item) : list.Select(p => p.Item).OrderBy(i => i.X);
            foreach (var item in sorted)
            {
                string text = item.Text.Trim();
                double left = item.X, right = item.X + Math.Max(0, item.W);
                if (runs.Count > 0 && !rotated && left - runs[^1].Right < join)
                {
                    var last = runs[^1];
                    string sep = left - last.Right > line * 0.1 || item.Text.StartsWith(' ') ? " " : "";
                    runs[^1] = new Run(last.Left, Math.Max(last.Right, right), last.Text + sep + text);
                }
                else
                {
                    runs.Add(new Run(left, right, text));
                }
            }

            result.Add(new Row(y, runs, rotated, [.. list.Select(p => p.Index)]));
        }

        return result;
    }

    /// <summary>
    /// Whether a table starts at row <paramref name="start"/>: null for no table-like block there; true with its Markdown lines; false for a
    /// block left as text (unsure). <paramref name="end"/> is the first row after the block.
    /// </summary>
    private static bool? Table(List<Row> rows, int start, double line, out int end, out List<string>? table)
    {
        end = start + 1;
        table = null;
        if (rows[start].Rotated || rows[start].Runs.Count < 2)
        {
            return null;
        }

        // The block: rows close together, none rotated; a row of one run only between rows of more.
        int last = start;
        for (int j = start + 1; j < rows.Count && !rows[j].Rotated && rows[j - 1].Y - rows[j].Y <= 2.5 * line; j++)
        {
            if (rows[j].Runs.Count >= 2)
            {
                last = j;
            }
        }

        var block = rows.GetRange(start, last - start + 1);
        var full = block.Where(r => r.Runs.Count >= 2).ToList();
        if (full.Count < 3)
        {
            return null;
        }

        // The columns: the full rows' runs' spans merged.
        var spans = full.SelectMany(r => r.Runs).OrderBy(r => r.Left).ToList();
        var columns = new List<(double Left, double Right)>();
        foreach (var run in spans)
        {
            if (columns.Count > 0 && run.Left <= columns[^1].Right + 1)
            {
                columns[^1] = (columns[^1].Left, Math.Max(columns[^1].Right, run.Right));
            }
            else
            {
                columns.Add((run.Left, run.Right));
            }
        }

        double width = columns[^1].Right - columns[0].Left;
        if (columns.Count < 2 || width <= 0 || full.SelectMany(r => r.Runs).Average(r => r.Right - r.Left) > 0.4 * width)
        {
            return null;   // one column, or prose in a page's columns
        }

        int ColumnOf(Run run) => columns.FindIndex(c => run.Left >= c.Left - 0.5 && run.Right <= c.Right + 0.5);
        end = last + 1;
        foreach (var row in block)
        {
            var at = row.Runs.Select(ColumnOf).ToList();
            if (at.Contains(-1) || at.Distinct().Count() != at.Count)
            {
                return false;   // a run across two columns, or two in one
            }
        }

        // At least two columns line up by their left or right edges, the header aside.
        int aligned = 0;
        for (int c = 0; c < columns.Count; c++)
        {
            var cells = full.Skip(1).SelectMany(r => r.Runs.Where(run => ColumnOf(run) == c)).ToList();
            if (cells.Count >= 2 && (cells.Max(r => r.Left) - cells.Min(r => r.Left) <= AlignPoints || cells.Max(r => r.Right) - cells.Min(r => r.Right) <= AlignPoints))
            {
                aligned++;
            }
        }

        if (aligned < 2)
        {
            return false;
        }

        // The rows: a partial row closer than the full rows' gap joins the cells above (a wrapped cell), else it is a row with blanks.
        var gaps = new List<double>();
        for (int j = 1; j < block.Count; j++)
        {
            if (block[j].Runs.Count >= 2 && block[j - 1].Runs.Count >= 2)
            {
                gaps.Add(block[j - 1].Y - block[j].Y);
            }
        }

        double rowGap = gaps.Count > 0 ? gaps.Order().ElementAt(gaps.Count / 2) : line * 1.5;
        var cellsOf = new List<string[]>();
        for (int j = 0; j < block.Count; j++)
        {
            var row = block[j];
            var cells = new string[columns.Count];
            foreach (var run in row.Runs)
            {
                cells[ColumnOf(run)] = run.Text;
            }

            if (j > 0 && cellsOf.Count > 0 && row.Runs.Count < columns.Count && block[j - 1].Y - row.Y < 0.8 * rowGap)
            {
                var above = cellsOf[^1];
                for (int c = 0; c < cells.Length; c++)
                {
                    if (cells[c] is { } more)
                    {
                        above[c] = above[c] is { Length: > 0 } before ? before + " " + more : more;
                    }
                }

                continue;
            }

            cellsOf.Add(cells);
        }

        table = [];
        string Line(string?[] cells) => "| " + string.Join(" | ", cells.Select(c => SqlText.TableCell(c ?? ""))) + " |";
        table.Add(Line(cellsOf[0]));
        table.Add("| " + string.Join(" | ", columns.Select(_ => "---")) + " |");
        table.AddRange(cellsOf.Skip(1).Select(Line));
        return true;
    }
}

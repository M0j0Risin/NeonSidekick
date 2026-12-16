using Spectre.Console.Rendering;

namespace NeonSidekick.UI;

/// <summary>
/// The blank an overlay row needs after a glyph the terminal draws one cell wide and paints over the next (2026-12-16, the user's iTerm2
/// screenshots: <c>⚙️Manage servers…</c> on <c>/server</c>, <c>✏️persona</c>; <see cref="TextCells.NarrowSelectorSequences"/>). The titles,
/// hints, toolbar and transcript had it already (<see cref="TextCells.Spaced"/>); a pane's rows, captions, notes and bands did not, and each
/// new pane brought the fault back, so it is done where every overlay is drawn (<see cref="ScreenPane"/>), over the row's segments.
/// <para>A glyph followed by two blanks or more is left alone, so a text already spaced, or padded to its column, stays as it is and the pass
/// changes nothing a second time. The cell a blank adds is taken back from the next run of blanks in the row, so the columns after the glyph
/// stay where they were laid out. A blank the row has no room for is left out: the glyph stays tight, but no text is ever cut for it.</para>
/// </summary>
internal static class NarrowGaps
{
    /// <summary><paramref name="line"/> with the blanks it needs, within <paramref name="width"/> cells; the list itself where none is. Pure but for the terminal's switch.</summary>
    public static IReadOnlyList<Segment> Apply(IReadOnlyList<Segment> line, int width)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (!TextCells.NarrowSelectorSequences || !line.Any(s => !s.IsControlCode && s.Text.Contains('️', StringComparison.Ordinal)))
        {
            return line;
        }

        string text = string.Concat(line.Where(s => !s.IsControlCode).Select(s => s.Text));
        var (added, dropped) = Edits(text, width);
        if (added.Count == 0)
        {
            return line;
        }

        var result = new List<Segment>(line.Count);
        int at = 0;
        foreach (var segment in line)
        {
            if (segment.IsControlCode)
            {
                result.Add(segment);
                continue;
            }

            var spaced = new System.Text.StringBuilder(segment.Text.Length + 2);
            for (int i = 0; i < segment.Text.Length; i++, at++)
            {
                if (!dropped.Contains(at))
                {
                    spaced.Append(segment.Text[i]);
                }

                // After the glyph's last character, so the blank wears the glyph's own style and a highlight runs through it.
                if (added.Contains(at + 1))
                {
                    spaced.Append(' ');
                }
            }

            if (spaced.Length > 0)
            {
                result.Add(new Segment(spaced.ToString(), segment.Style, segment.Link));
            }
        }

        return result;
    }

    // Where a blank goes in (before the character at each index) and which blanks give their cell back.
    private static (HashSet<int> Added, HashSet<int> Dropped) Edits(string text, int width)
    {
        var added = new List<int>();
        var dropped = new HashSet<int>();
        int owed = 0;
        int i = 0;
        while (i < text.Length)
        {
            if (text[i] == ' ')
            {
                int run = Blanks(text, i);
                int spare = i + run == text.Length ? run : run - 1;   // a gap keeps a blank; the padding at the row's end can give them all
                for (int n = Math.Min(owed, spare); n > 0; n--, owed--)
                {
                    dropped.Add(i + n - 1);
                }

                i += run;
                continue;
            }

            int cells = TextCells.ClusterWidth(text, i, out int length);
            int end = i + length;
            if (cells != 1 || text.IndexOf('️', i, length) < 0)
            {
                i = end;
                continue;
            }

            int blanks = Blanks(text, end);
            // One blank before closing punctuation is the one given here: no text is written "⚙️ )" of itself.
            bool spaced = blanks >= 2 || (blanks == 1 && end + 1 < text.Length && text[end + 1] is (')' or ']' or ',' or '.' or ';' or ':'));
            if (!spaced && end + blanks < text.Length)
            {
                added.Add(end);
                owed++;
            }

            i = end + blanks;   // the glyph's own gap is no column gap: it gives nothing back
        }

        // What no gap gave back has to fit the row; the last ones added go first.
        int room = Math.Max(0, width - TextCells.Width(text));
        int over = Math.Min(added.Count, Math.Max(0, owed - room));
        added.RemoveRange(added.Count - over, over);
        return ([.. added], dropped);
    }

    private static int Blanks(string text, int from)
    {
        int end = from;
        while (end < text.Length && text[end] == ' ')
        {
            end++;
        }

        return end - from;
    }
}

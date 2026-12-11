using System.Text;
using System.Text.RegularExpressions;
using NeonSidekick.Git;

namespace NeonSidekick.Files;

/// <summary>
/// Two versions of a document compared sentence by sentence (2026-12-05, Item #21, feature idea #34: "what changed" was two whole reads
/// compared in the model's head, costly and unreliable on a local model). Pure, so a later web page's diff can reuse it.
/// <list type="bullet">
/// <item>The units are sentences, not lines: a PDF's lines break where its page does, so a line diff would mark rewrapped text as changed.
/// Each side is cleaned (NFC, a word hyphenated across a line joined, runs of whitespace one space; a Word side's Markdown marks taken off),
/// then split after <c>. ! ? : ;</c> before a capital or a digit. When both sides are the same kind of text (two Word bodies, two text
/// files), a paragraph's end splits too (a blank line in a text file, every line of a Word body). A PDF carries no paragraph ends, and a Word
/// body's and a text file's differ (2026-12-06, review #25: a .docx against its own .txt read as changed), so in any other pairing a
/// heading joins the sentence after it on both sides and a soft break is a space either way.</item>
/// <item>Each unit keeps where it began: a PDF's page, the heading above it in a Word body (<see cref="CompareText.Start"/> before the first),
/// a text file's line.</item>
/// <item>The diff is <see cref="UnifiedDiff.Hunks"/> over the two sentence lists, one sentence a "line", with one sentence of context; null
/// (too many distinct sentences, or its step cap) is "too different".</item>
/// </list>
/// </summary>
public static partial class DocumentCompare
{
    /// <summary>The most characters of one side compared: the rest is left out and the header says so.</summary>
    public const int MaxChars = 2_000_000;

    /// <summary>Unchanged sentences shown on each side of a change.</summary>
    public const int Context = 1;

    /// <summary>A piece of one side as it is read: a page, a line of a Word body, a line of a text file; <paramref name="Break"/> ends a paragraph after it.</summary>
    public readonly record struct Piece(string Text, string Where, bool Break = false);

    /// <summary>One sentence and where it began.</summary>
    public readonly record struct Unit(string Text, string Where);

    /// <summary>One change: where it sits on each side, and its lines (<c>"  "</c> context, <c>"- "</c> removed, <c>"+ "</c> added).</summary>
    public sealed record Hunk(string OldWhere, string NewWhere, IReadOnlyList<string> Lines);

    /// <summary>The changes, and how many sentences were removed and added across them.</summary>
    public sealed record Result(IReadOnlyList<Hunk> Hunks, int Removed, int Added);

    /// <summary>A PDF's pages as units, each sentence placed on the page where it begins; a sentence running over a page's end stays one.</summary>
    public static IReadOnlyList<Unit> FromPages(IEnumerable<(int Page, string Text)> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        return Split(pages.Select(p => new Piece(p.Text, CompareText.Page(p.Page))));
    }

    /// <summary>
    /// A Word body's Markdown as units: headings, list markers, table pipes and separators and links' targets taken off, each sentence placed
    /// under the heading above it. <paramref name="paragraphs"/> ends a sentence at every line (a Word body on the other side too).
    /// <paramref name="fence"/> wraps a heading's words where they place a sentence (<see cref="CompareText.Heading"/>); null = as they are.
    /// </summary>
    public static IReadOnlyList<Unit> FromMarkdown(string markdown, bool paragraphs, Func<string, string>? fence = null)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        var pieces = new List<Piece>();
        string where = CompareText.Start;
        foreach (string raw in markdown.ReplaceLineEndings("\n").Split('\n'))
        {
            string line = raw.Trim();
            if (TableSeparator().IsMatch(line))
            {
                continue;
            }

            // 2026-12-08, review fix #91: only a link's text is unescaped (the reader escapes nothing else in a line), so a UNC path's
            // backslashes and a literal "\[" stay as they are; a table row's cells are unescaped once, by Cells, never twice.
            if (Heading().Match(line) is { Success: true } heading)
            {
                line = LinkText(heading.Groups[1].Value.Trim());
                where = CompareText.Heading(line, fence);
            }
            else if (line.StartsWith('|'))
            {
                line = Cells(Link().Replace(line, "$1"));
            }
            else
            {
                line = LinkText(ListMarker().Replace(line, ""));
            }

            pieces.Add(new Piece(line, where, paragraphs));
        }

        return Split(pieces);
    }

    /// <summary>A text file as units, each placed on its line; <paramref name="paragraphs"/> ends a sentence at a blank line (a text file on the other side too).</summary>
    public static IReadOnlyList<Unit> FromText(string text, bool paragraphs)
    {
        ArgumentNullException.ThrowIfNull(text);
        string[] lines = text.ReplaceLineEndings("\n").Split('\n');
        var pieces = new List<Piece>(lines.Length);
        for (int i = 0; i < lines.Length; i++)
        {
            bool blankNext = i + 1 < lines.Length && lines[i + 1].Trim().Length == 0;
            pieces.Add(new Piece(lines[i], CompareText.Line(i + 1), paragraphs && blankNext));
        }

        return Split(pieces);
    }

    /// <summary>
    /// The changes turning <paramref name="old"/> into <paramref name="new"/>: empty when their sentences are the same, null when too different to
    /// compare. The diff runs on each sentence's <see cref="Key"/>, which drops the hyphens a line's end may have made or taken; a pair the keys
    /// call the same but whose words differ by a hyphen is still a change (2026-12-08, review #4: <c>re-sign</c> to <c>resign</c> read as no
    /// change), unless one side's word was joined over a line's end (its <see cref="SoftHyphen"/>), which is all the key forgives.
    /// </summary>
    public static Result? Compare(IReadOnlyList<Unit> old, IReadOnlyList<Unit> @new)
    {
        ArgumentNullException.ThrowIfNull(old);
        ArgumentNullException.ThrowIfNull(@new);
        // Diffed on each sentence's Key, shown as written (review fix #51): a line's text below is the side's own sentence, by its index.
        var a = new UnifiedDiff.Text([.. old.Select(u => Key(u.Text))], true);
        var b = new UnifiedDiff.Text([.. @new.Select(u => Key(u.Text))], true);
        if (UnifiedDiff.Hunks(a, b, Context) is not { } hunks)
        {
            return null;
        }

        var result = new List<Hunk>(hunks.Count);
        int removed = 0, added = 0;
        int pi = 0, pj = 0;

        // The pairs between the hunks, the same by their keys: one whose words differ by a hyphen is a hunk of its own.
        void Between(int oldEnd, int newEnd)
        {
            for (; pi < oldEnd && pj < newEnd; pi++, pj++)
            {
                if (HyphenChange(old, pi, @new, pj))
                {
                    result.Add(new Hunk(WhereOf(old, pi), WhereOf(@new, pj), ["- " + TextOf(old, pi, ""), "+ " + TextOf(@new, pj, "")]));
                    removed++;
                    added++;
                }
            }
        }

        foreach (var hunk in hunks)
        {
            Between(hunk.OldStart - 1, hunk.NewStart - 1);
            int i = hunk.OldStart - 1;
            int j = hunk.NewStart - 1;
            string? oldWhere = null, newWhere = null;
            string? oldContext = null, newContext = null;
            var lines = new List<string>(hunk.Lines.Count);
            foreach (string line in hunk.Lines)
            {
                switch (line[0])
                {
                    case ' ' when HyphenChange(old, i, @new, j):
                        oldWhere ??= WhereOf(old, i);
                        newWhere ??= WhereOf(@new, j);
                        lines.Add("- " + TextOf(old, i, line));
                        lines.Add("+ " + TextOf(@new, j, line));
                        removed++;
                        added++;
                        i++;
                        j++;
                        break;
                    case ' ':
                        oldContext ??= WhereOf(old, i);
                        newContext ??= WhereOf(@new, j);
                        lines.Add("  " + TextOf(@new, j, line));
                        i++;
                        j++;
                        break;
                    case '-':
                        oldWhere ??= WhereOf(old, i);
                        lines.Add("- " + TextOf(old, i, line));
                        removed++;
                        i++;
                        break;
                    case '+':
                        newWhere ??= WhereOf(@new, j);
                        lines.Add("+ " + TextOf(@new, j, line));
                        added++;
                        j++;
                        break;
                }
            }

            // A side with nothing removed (or added) is placed by its context sentence, else where the change falls.
            result.Add(new Hunk(oldWhere ?? oldContext ?? WhereOf(old, hunk.OldStart - 1), newWhere ?? newContext ?? WhereOf(@new, hunk.NewStart - 1), lines));
            pi = i;
            pj = j;
        }

        Between(old.Count, @new.Count);
        return new Result(result, removed, added);
    }

    /// <summary>
    /// What a join over a line's end leaves in place of the hyphen it dropped (2026-12-08, review #4): the sentence keeps the mark that a hyphen
    /// was there, the key and the shown text drop it. A source's own soft hyphen means the same, and counts as a join.
    /// </summary>
    public const char SoftHyphen = '\u00AD';

    // Two sentences the keys match whose words still differ by a hyphen (review #4). Word by word since 2026-12-10 (review #59: a join anywhere in
    // the sentence forgave every other word's hyphen): a pair of words that differ is forgiven only when one of the two was joined over a line's end.
    private static bool HyphenChange(IReadOnlyList<Unit> old, int i, IReadOnlyList<Unit> @new, int j)
    {
        if (i < 0 || i >= old.Count || j < 0 || j >= @new.Count || string.Equals(old[i].Text, @new[j].Text, StringComparison.Ordinal))
        {
            return false;
        }

        string[] before = old[i].Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        string[] after = @new[j].Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (before.Length != after.Length)
        {
            return true;
        }

        for (int k = 0; k < before.Length; k++)
        {
            if (!string.Equals(before[k], after[k], StringComparison.Ordinal) && !before[k].Contains(SoftHyphen) && !after[k].Contains(SoftHyphen))
            {
                return true;
            }
        }

        return false;
    }

    // The sentence as its side wrote it, by its index, a join's mark left out; the diff line's own (the key) should the index ever fall outside.
    private static string TextOf(IReadOnlyList<Unit> units, int index, string line) =>
        index >= 0 && index < units.Count ? units[index].Text.Replace(SoftHyphen.ToString(), "", StringComparison.Ordinal) : line.Length > 0 ? line[1..] : "";

    private static string WhereOf(IReadOnlyList<Unit> units, int index) =>
        units.Count == 0 ? CompareText.Start : units[Math.Clamp(index, 0, units.Count - 1)].Where;

    /// <summary>
    /// The pieces cleaned and joined, then cut into sentences; each placed where its first character came from. A sentence cut off moves
    /// <c>head</c> on rather than removing it from the builder, and the builder is shortened once a piece (2026-12-06, review #24: a
    /// <c>Remove(0, …)</c> per sentence was quadratic on a long one-line text).
    /// </summary>
    private static List<Unit> Split(IEnumerable<Piece> pieces)
    {
        var units = new List<Unit>();
        var sb = new StringBuilder();
        string where = CompareText.Start;
        int scanFrom = 0;

        void Flush()
        {
            string text = sb.ToString().Trim();
            if (text.Length > 0)
            {
                units.Add(new Unit(text, where));
            }

            sb.Clear();
            scanFrom = 0;
        }

        foreach (var piece in pieces)
        {
            string text = Clean(piece.Text);
            if (text.Length > 0)
            {
                if (sb.Length == 0)
                {
                    where = piece.Where;
                }
                else if (sb.Length >= 2 && sb[^1] == '-' && char.IsLetter(sb[^2]) && char.IsLower(text[0]))
                {
                    sb[^1] = SoftHyphen;   // a word hyphenated over a page's or a line's end, the join marked (review #4)
                }
                else
                {
                    sb.Append(' ');
                }

                int start = sb.Length;
                sb.Append(text);
                int head = 0;
                int i = scanFrom;
                while (i < sb.Length)
                {
                    if (sb[i] is not ('.' or '!' or '?' or ':' or ';'))
                    {
                        i++;
                        continue;
                    }

                    int j = i + 1;
                    while (j < sb.Length && sb[j] is '"' or '\'' or '”' or '’' or ')' or ']')
                    {
                        j++;
                    }

                    if (j + 1 < sb.Length && sb[j] == ' ' && StartsSentence(sb[j + 1]))
                    {
                        units.Add(new Unit(sb.ToString(head, j - head).Trim(), where));
                        head = j + 1;
                        if (start <= head)
                        {
                            where = piece.Where;
                        }

                        i = head;
                        continue;
                    }

                    i = j;
                }

                if (head > 0)
                {
                    sb.Remove(0, head);
                }

                // A sentence's end at the very end is decided by the next piece's first letter: looked at again then.
                scanFrom = Math.Max(0, sb.Length - 4);
            }

            if (piece.Break)
            {
                Flush();
            }
        }

        Flush();
        return units;
    }

    private static bool StartsSentence(char c) => char.IsUpper(c) || char.IsDigit(c) || c is '"' or '“' or '‘' or '(' or '[';

    /// <summary>NFC, a hyphenated word joined over a line's end, whitespace one space, trimmed.</summary>
    private static string Clean(string text)
    {
        if (text.Length == 0)
        {
            return "";
        }

        string normalized = text.IsNormalized(NormalizationForm.FormC) ? text : text.Normalize(NormalizationForm.FormC);
        normalized = Hyphenated().Replace(normalized, "$1" + SoftHyphen + "$2");
        return Spaces().Replace(normalized, " ").Trim();
    }

    /// <summary>A Markdown table row's cells as words: the pipes gone, the cells' escapes undone.</summary>
    private static string Cells(string row)
    {
        var sb = new StringBuilder(row.Length);
        for (int i = 0; i < row.Length; i++)
        {
            char c = row[i];
            if (c == '\\' && i + 1 < row.Length)
            {
                char next = row[++i];
                sb.Append(next == 'n' ? ' ' : next);
            }
            else
            {
                sb.Append(c == '|' ? ' ' : c);
            }
        }

        return sb.ToString();
    }

    /// <summary>A link's text's escapes undone (<c>\[</c>, <c>\]</c>, <c>\\</c>).</summary>
    private static string Unmark(string text) =>
        text.Replace("\\[", "[", StringComparison.Ordinal).Replace("\\]", "]", StringComparison.Ordinal).Replace("\\\\", "\\", StringComparison.Ordinal);

    /// <summary>Each link in <paramref name="line"/> as its text, that text's escapes undone; the rest of the line as it is (review fix #91).</summary>
    private static string LinkText(string line) => Link().Replace(line, m => Unmark(m.Groups[1].Value));

    /// <summary>
    /// A sentence as the diff compares it (2026-12-08, review fix #51): a hyphen between two letters dropped, so a compound one side joined
    /// over a line's end (<c>self-</c> + <c>contained</c>, read <c>selfcontained</c>) matches the other's <c>self-contained</c>; a join's
    /// <see cref="SoftHyphen"/> dropped too. Every such hyphen, a run of them included (review #3: <c>a-b-c</c> read <c>ab-c</c>, the matches
    /// overlapping). Each side is still shown as written.
    /// </summary>
    internal static string Key(string text) => IntraWordHyphen().Replace(text.Replace(SoftHyphen.ToString(), "", StringComparison.Ordinal), "");

    [GeneratedRegex(@"(?<=\p{L})-(?=\p{L})", RegexOptions.CultureInvariant)]
    private static partial Regex IntraWordHyphen();

    [GeneratedRegex(@"^#{1,6}\s+(.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex Heading();

    [GeneratedRegex(@"^(?:[-*+]|\d+[.)])\s+", RegexOptions.CultureInvariant)]
    private static partial Regex ListMarker();

    [GeneratedRegex(@"^\|(?:\s*:?-{3,}:?\s*\|)+$", RegexOptions.CultureInvariant)]
    private static partial Regex TableSeparator();

    [GeneratedRegex(@"(?<!\\)\[((?:\\.|[^\[\]\\])*)\]\([^)\s]*\)", RegexOptions.CultureInvariant)]
    private static partial Regex Link();

    [GeneratedRegex(@"(\p{L})-[ \t]*\n[ \t]*(\p{Ll})", RegexOptions.CultureInvariant)]
    private static partial Regex Hyphenated();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Spaces();
}

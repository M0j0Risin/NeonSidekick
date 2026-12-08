using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace NeonSidekick.HuggingFace;

/// <summary>
/// A model card made readable (2026-12-05): the YAML front matter removed and the HTML that model cards are full of turned into Markdown or
/// dropped, since the app's Markdown pipeline disables HTML and would show the tags as text. Pure.
/// </summary>
public static partial class HfCard
{
    /// <summary>Under this many characters of prose (images, HTML and link-only lines gone), a card is thin and the base model's follows.</summary>
    public const int ThinChars = 600;

    /// <summary>The card cap the tools send: about 24k characters.</summary>
    public const int ToolChars = 24_000;

    /// <summary>The README read's cap: a cut card is still useful.</summary>
    public const int MaxReadBytes = 512 * 1024;

    [GeneratedRegex(@"<img\b[^>]*?\balt\s*=\s*[""']([^""']*)[""'][^>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ImgWithAlt();

    [GeneratedRegex(@"<img\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Img();

    [GeneratedRegex(@"<a\b[^>]*?\bhref\s*=\s*[""']([^""']*)[""'][^>]*>(.*?)</a\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Anchor();

    [GeneratedRegex(@"<br\s*/?>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Break();

    [GeneratedRegex(@"</?[A-Za-z][^>]*>", RegexOptions.CultureInvariant)]
    private static partial Regex Tag();

    [GeneratedRegex(@"^\s*(?:</?[A-Za-z][^>]*>\s*)+$", RegexOptions.CultureInvariant)]
    private static partial Regex TagsOnly();

    [GeneratedRegex(@"!\[[^\]]*\]\([^)]*\)", RegexOptions.CultureInvariant)]
    private static partial Regex MarkdownImage();

    [GeneratedRegex(@"^\s*\[[^\]]*\]\([^)]*\)\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex LinkOnly();

    // "\n{3,}" escaped (2026-12-06): the verbatim string with a literal line break it was read "\r\n{3,}" in a CRLF
    // checkout and never matched, so the blank runs stayed.
    [GeneratedRegex("\n{3,}", RegexOptions.CultureInvariant)]
    private static partial Regex Blanks();

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Comment();

    /// <summary>
    /// The README without its <c>---</c> front matter. The closing fence is searched from index 3, so an empty front matter
    /// (<c>---\n---\n</c>) closes at once, and it must be a whole <c>---</c> line (trailing blanks allowed), so a <c>----</c> rule or a
    /// <c>---x</c> line inside the YAML doesn't close it (2026-12-08, review fix #103: from index 4 an empty one cut the card at its next rule).
    /// </summary>
    public static string WithoutFrontMatter(string readme)
    {
        string text = (readme ?? "").Replace("\r\n", "\n", StringComparison.Ordinal);
        if (!text.StartsWith("---\n", StringComparison.Ordinal))
        {
            return text;
        }

        for (int end = text.IndexOf("\n---", 3, StringComparison.Ordinal); end >= 0; end = text.IndexOf("\n---", end + 1, StringComparison.Ordinal))
        {
            int after = text.IndexOf('\n', end + 4);
            string rest = after < 0 ? text[(end + 4)..] : text[(end + 4)..after];
            if (rest.Trim(' ', '\t').Length == 0)
            {
                return after < 0 ? "" : text[(after + 1)..];
            }
        }

        return text;
    }

    /// <summary>
    /// The card cleaned: front matter gone; lines that are only tags dropped; <c>&lt;img alt="x"&gt;</c> becomes <c>x</c> (nothing without an alt);
    /// <c>&lt;a href="u"&gt;t&lt;/a&gt;</c> becomes <c>[t](u)</c>, <c>&lt;br&gt;</c> a line break; every other tag stripped, its text kept;
    /// entities decoded. A code block (<c>```</c> or <c>~~~</c>) passes through untouched (2026-12-06, review #53: a chat template's
    /// <c>&lt;start_of_turn&gt;</c> and <c>&lt;think&gt;</c> were stripped as HTML, and its comments too), its blank lines included: runs of
    /// blanks collapse in the prose alone (2026-12-07, review #32).
    /// </summary>
    public static string Clean(string readme)
    {
        var lines = new StringBuilder();
        foreach (var (fenced, segment) in Segments(WithoutFrontMatter(readme)))
        {
            if (fenced)
            {
                foreach (string line in segment)
                {
                    lines.Append(line).Append('\n');
                }
            }
            else
            {
                // Runs of blank lines left by the dropped markup become one, in the prose alone.
                var prose = new StringBuilder();
                CleanProse(Comment().Replace(string.Join('\n', segment), ""), prose);
                lines.Append(Blanks().Replace(prose.ToString(), "\n\n"));
            }
        }

        return lines.ToString().Trim('\n');
    }

    /// <summary>
    /// The text cut into runs of lines outside and inside code blocks, a block's fence lines with it (a fence: three or more backticks or
    /// tildes after up to three spaces, closed by at least as many of the same; <c>NoteScanner.IsFence</c>'s rule, private there). A block
    /// never closed runs to the end. An HTML comment open on the lines outside a block (2026-12-07, review #34) keeps a fence from opening
    /// until the line holding its <c>--&gt;</c>, so a commented-out block stays prose and the comment's removal takes it whole; a block's own
    /// <c>&lt;!--</c> is never scanned.
    /// </summary>
    private static List<(bool Fenced, List<string> Lines)> Segments(string text)
    {
        var segments = new List<(bool, List<string>)>();
        List<string>? current = null;
        bool inFence = false;
        char fenceChar = '`';
        int fenceLength = 0;
        bool inComment = false;
        foreach (string line in text.Split('\n'))
        {
            string trimmed = line.TrimStart(' ');
            int run = line.Length - trimmed.Length <= 3 && trimmed.Length >= 3 && trimmed[0] is '`' or '~' ? trimmed.TakeWhile(c => c == trimmed[0]).Count() : 0;
            bool opens = !inFence && !inComment && run >= 3;
            if (!inFence && !opens)
            {
                inComment = CommentOpenAfter(line, inComment);
            }

            bool closes = inFence && run >= fenceLength && trimmed[0] == fenceChar && trimmed[run..].Trim().Length == 0;
            if (opens)
            {
                inFence = true;
                fenceChar = trimmed[0];
                fenceLength = run;
                current = null;
            }

            if (current is null || segments[^1].Item1 != inFence)
            {
                current = [];
                segments.Add((inFence, current));
            }

            current.Add(line);
            if (closes)
            {
                inFence = false;
                current = null;
            }
        }

        return segments;
    }

    /// <summary>Whether an HTML comment is open after <paramref name="line"/>: its <c>&lt;!--</c> and <c>--&gt;</c> walked in order from <paramref name="open"/>.</summary>
    private static bool CommentOpenAfter(string line, bool open)
    {
        int at = 0;
        while (true)
        {
            int next = line.IndexOf(open ? "-->" : "<!--", at, StringComparison.Ordinal);
            if (next < 0)
            {
                return open;
            }

            at = next + (open ? 3 : 4);
            open = !open;
        }
    }

    private static void CleanProse(string text, StringBuilder lines)
    {
        foreach (string line in text.Split('\n'))
        {
            if (TagsOnly().IsMatch(line) && !Img().IsMatch(line) && !Anchor().IsMatch(line))
            {
                continue;
            }

            string done = ImgWithAlt().Replace(line, m => m.Groups[1].Value.Trim());
            done = Img().Replace(done, "");
            done = Anchor().Replace(done, m => Link(m.Groups[2].Value, m.Groups[1].Value));
            done = Break().Replace(done, "\n");
            done = Tag().Replace(done, "");
            done = WebUtility.HtmlDecode(done);
            if (done.Trim().Length == 0 && line.Trim().Length > 0)
            {
                continue;   // a line that held only markup
            }

            lines.Append(done.TrimEnd()).Append('\n');
        }

        static string Link(string inner, string href)
        {
            string label = WebUtility.HtmlDecode(Tag().Replace(inner, "")).Trim();
            return label.Length == 0 ? "" : href.Length == 0 ? label : "[" + label + "](" + href + ")";
        }
    }

    /// <summary>The prose a card holds once images, HTML and link-only lines are gone: under <see cref="ThinChars"/> it is thin.</summary>
    public static int ProseChars(string cleaned) =>
        (cleaned ?? "").Split('\n')
            .Select(line => MarkdownImage().Replace(line, ""))
            .Where(line => !LinkOnly().IsMatch(line))
            .Sum(line => line.Trim().TrimStart('#', '>', '-', '*', '|', ' ').Length);

    /// <summary>Whether a cleaned card is thin.</summary>
    public static bool IsThin(string cleaned) => ProseChars(cleaned) < ThinChars;
}

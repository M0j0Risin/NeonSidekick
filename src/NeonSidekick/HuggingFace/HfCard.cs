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

    /// <summary>The README without its <c>---</c> front matter.</summary>
    public static string WithoutFrontMatter(string readme)
    {
        string text = (readme ?? "").Replace("\r\n", "\n", StringComparison.Ordinal);
        if (!text.StartsWith("---\n", StringComparison.Ordinal))
        {
            return text;
        }

        int end = text.IndexOf("\n---", 4, StringComparison.Ordinal);
        if (end < 0)
        {
            return text;
        }

        int after = text.IndexOf('\n', end + 4);
        return after < 0 ? "" : text[(after + 1)..];
    }

    /// <summary>
    /// The card cleaned: front matter gone; lines that are only tags dropped; <c>&lt;img alt="x"&gt;</c> becomes <c>x</c> (nothing without an alt);
    /// <c>&lt;a href="u"&gt;t&lt;/a&gt;</c> becomes <c>[t](u)</c>, <c>&lt;br&gt;</c> a line break; every other tag stripped, its text kept;
    /// entities decoded.
    /// </summary>
    public static string Clean(string readme)
    {
        string text = Comment().Replace(WithoutFrontMatter(readme), "");
        var lines = new StringBuilder();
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

        // Runs of blank lines left by the dropped markup become one.
        return Blanks().Replace(lines.ToString(), "\n\n").Trim('\n');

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

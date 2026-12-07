using System.Globalization;

namespace NeonSidekick.Files;

/// <summary>
/// Every string <c>compare_documents</c> shows the model (2026-12-05, Item #21; the house rule: an area's text in its <c>…Text</c> class).
/// Model-facing and pinned.
/// </summary>
public static class CompareText
{
    /// <summary>Where a Word body's sentences sit before its first heading, and where a side with no sentences is placed.</summary>
    public const string Start = "start";

    /// <summary>A PDF sentence's place.</summary>
    public static string Page(int page) => "p. " + N(page);

    /// <summary>A text file sentence's place.</summary>
    public static string Line(int line) => "line " + N(line);

    /// <summary>
    /// A Word sentence's place: the heading above it, quoted, a long one cut. <paramref name="fence"/> wraps the heading's words inside the
    /// quotes (a side from the web: the heading is the document's own text, 2026-12-06, review #13); null = as it is.
    /// </summary>
    public static string Heading(string heading, Func<string, string>? fence = null)
    {
        string cut = heading.Length <= 60 ? heading : TextCut.Safe(heading, 60) + "…";
        return "\"" + (fence is null ? cut : fence(cut)) + "\"";
    }

    /// <summary>A side read as pages.</summary>
    public static string Pages(int count) => Count(count, "page");

    /// <summary>A side read as text.</summary>
    public static string Characters(int count) => Count(count, "character");

    /// <summary>The answer's first line: the two files and their sizes, then the counts.</summary>
    public static string Header(string oldPath, string oldSize, string newPath, string newSize, int changes, int removed, int added) =>
        $"{oldPath} ({oldSize}) → {newPath} ({newSize}): {Count(changes, "change")} ({Count(removed, "sentence")} removed, {N(added)} added)";

    /// <summary>One change's heading: its number and place, one place when both sides agree.</summary>
    public static string HunkHeading(int number, string oldWhere, string newWhere) =>
        $"## {N(number)} · {oldWhere}" + (oldWhere == newWhere ? "" : $" → {newWhere}");

    /// <summary>No change in the sentences. Pinned.</summary>
    public static string Same(string oldPath, string newPath) =>
        $"{oldPath} and {newPath}: no differences in their text (formatting isn't compared)";

    /// <summary>The changes shown when they run past one answer, and the <c>from_char</c> for the rest. Pinned.</summary>
    public static string Part(int start, int end, int total) =>
        $"(changes from character {N(start)} to {N(end)} of {N(total)}; from_char {end.ToString(CultureInfo.InvariantCulture)} reads on)";

    /// <summary>A <c>from_char</c> past the comparison's end, worded as <c>read_office</c>'s <c>PastTheText</c>. Pinned.</summary>
    public static string PastTheEnd(int length, int fromChar) =>
        $"Error: the comparison has {Count(length, "character")}; from_char {fromChar.ToString(CultureInfo.InvariantCulture)} is past its end";

    /// <summary>A PDF side read short (past the page cap, or the browser's time limit): only its pages from 1 on were compared. Pinned.</summary>
    public static string ComparedPages(int read, int count, string path, string other) =>
        $"(compared {N(read)} of {N(count)} pages of {path}; what follows in {other} may be on its unread pages)";

    /// <summary>A side past <see cref="DocumentCompare.MaxChars"/>. Pinned.</summary>
    public static string ComparedChars(int max, string path) => $"(compared the first {N(max)} characters of {path})";

    /// <summary>
    /// A Word side whose read stopped early (damage past a point, a part too large: <paramref name="note"/> is <c>read_office</c>'s own note),
    /// so its sentences after that point read as removed or added (2026-12-06, review #23). Pinned.
    /// </summary>
    public static string ReadStopped(string path, string note) =>
        $"({path} was compared only up to where its read stopped, so changes after that point may not be real) {note}";

    /// <summary>
    /// A PDF side with no text on any page read (2026-12-07, review #66): a scan or pictures only, so every sentence of the other side would read
    /// as added or removed. Pinned.
    /// </summary>
    public static string NoText(string path) =>
        $"Error: '{path}': it has no text (a scan or pictures only); read_pdf with pictures: true shows its pages";

    /// <summary>
    /// A PDF side with some pages blank (2026-12-07, review #66): their pictures aren't compared. The pages as runs (<c>2–4, 7</c>). Pinned.
    /// </summary>
    public static string BlankPages(string path, IReadOnlyList<int> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        var runs = new List<string>();
        for (int i = 0; i < pages.Count;)
        {
            int j = i;
            while (j + 1 < pages.Count && pages[j + 1] == pages[j] + 1)
            {
                j++;
            }

            runs.Add(j == i ? N(pages[i]) : N(pages[i]) + "\u2013" + N(pages[j]));
            i = j + 1;
        }

        return $"({(pages.Count == 1 ? "page" : "pages")} {string.Join(", ", runs)} of {path} {(pages.Count == 1 ? "has" : "have")} no text (a scan or pictures only), so nothing on {(pages.Count == 1 ? "it" : "them")} was compared)";
    }

    /// <summary>A workbook or a deck. Pinned.</summary>
    public static string NotComparable(string path) =>
        $"Error: '{path}': compare_documents compares PDF, Word and text files; read_office reads a workbook or deck";

    /// <summary>Two texts the sentence matcher gives up on. Pinned.</summary>
    public static string TooDifferent(string oldPath, string newPath) =>
        $"Error: '{oldPath}' and '{newPath}' are too different to compare sentence by sentence; read them with read_pdf, read_office or read_file";

    /// <summary>A side on a UNC share: copied in first, with <c>unc_fetch</c> while a share is offered. Pinned.</summary>
    public static string OnShare(string path, bool offered) =>
        $"Error: compare_documents reads files in the working directory; copy '{path}' " + (offered ? "here with unc_fetch first" : "into it first");

    private static string Count(int count, string what) => N(count) + " " + what + (count == 1 ? "" : "s");

    private static string N(int value) => value.ToString("N0", CultureInfo.InvariantCulture);
}

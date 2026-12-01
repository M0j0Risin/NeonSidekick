namespace NeonSidekick.UI;

/// <summary>
/// The banner's twin over a transcript block (2026-12-01, lifted out of <c>BenchText.HeadingAt</c> for <c>/shell doctor</c>, <c>check</c> and
/// <c>env</c>, the user's ask: their output in the app's look): a spaced title in the gradient, a dim left part, and a dim right part at the right
/// edge. Narrow, the right part drops first (under the banner's eight cells of room, <c>SidekickApp.BannerPathMinCells</c>), then the left part
/// is cut in the middle. Pure; the colors are taken when the factory is made, so a resize lays it out again in the colors it was drawn with.
/// </summary>
public static class TranscriptHeadings
{
    /// <summary>The cells between the title and the left part, and between the left part and the right.</summary>
    public const int Gap = 3;

    /// <summary>A title as the banner spaces it, with its two-cell margin: <c>SHELL DOCTOR</c> → <c>  S H E L L   D O C T O R</c>. Pure.</summary>
    public static string Title(string words)
    {
        ArgumentNullException.ThrowIfNull(words);
        return "  " + string.Join("   ", words.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(word => string.Join(' ', word.ToCharArray())));
    }

    /// <summary>
    /// The heading for any width: <paramref name="title"/> (spaced already, <see cref="Title"/>), <paramref name="left"/> and <paramref name="right"/> dim;
    /// <paramref name="leftTail"/> follows the left part and is never cut (the bench's <c> · low</c>). <paramref name="keepRight"/> (<c>/shell check</c>'s
    /// outcome) cuts the left part to keep the right one rather than dropping it.
    /// </summary>
    public static Func<int, string> At(string title, string left, string right, string leftTail = "", bool keepRight = false)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        string titleMarkup = Theme.GradientMarkup(title);
        int titleCells = TextCells.Width(title);
        var dim = Theme.DimText;
        return width =>
        {
            string gap = new(' ', Gap);
            int leftCells = titleCells + (left.Length == 0 ? 0 : Gap + TextCells.Width(left) + TextCells.Width(leftTail));
            int room = width - leftCells - Gap;
            if (right.Length > 0 && room >= Math.Max(TextCells.Width(right), App.SidekickApp.BannerPathMinCells))
            {
                return titleMarkup + (left.Length == 0 ? "" : Theme.StyleMarkup(dim, gap + left + leftTail)) + new string(' ', width - leftCells - TextCells.Width(right))
                    + Theme.StyleMarkup(dim, right);
            }

            if (keepRight && right.Length > 0)
            {
                int cut = Math.Max(1, width - titleCells - Gap - TextCells.Width(leftTail) - Gap - TextCells.Width(right));
                string kept = App.UsageText.CutMiddle(left, cut) + leftTail;
                int pad = Math.Max(Gap, width - titleCells - Gap - TextCells.Width(kept) - TextCells.Width(right));
                return titleMarkup + Theme.StyleMarkup(dim, gap + kept) + new string(' ', pad) + Theme.StyleMarkup(dim, right);
            }

            if (left.Length == 0)
            {
                return titleMarkup;
            }

            int leftRoom = Math.Max(1, width - titleCells - Gap - TextCells.Width(leftTail));
            return titleMarkup + Theme.StyleMarkup(dim, gap + App.UsageText.CutMiddle(left, leftRoom) + leftTail);
        };
    }
}

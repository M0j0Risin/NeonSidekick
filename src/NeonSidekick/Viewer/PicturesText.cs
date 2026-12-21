using System.Globalization;
using NeonSidekick.App;
using NeonSidekick.Favorites;
using NeonSidekick.Files;
using NeonSidekick.UI;

namespace NeonSidekick.Viewer;

/// <summary>The picture folders' pane's words (2026-12-19, the user's ask: <c>/favorites</c>' pane for every picture folder).</summary>
public static class PicturesText
{
    /// <summary>
    /// The pane's glyph. One code point, no variation selector, so the one space after it stays one cell on every terminal (as <see cref="FavoritesText.PaneGlyph"/>).
    /// </summary>
    public const string PaneGlyph = "🌄";

    /// <summary>The word after a picture folder's command that opens the pane on it: <c>/comfy browse</c>.</summary>
    public const string BrowseWord = "browse";

    /// <summary><see cref="BrowseWord"/>'s note on <c>/comfy</c>'s argument list.</summary>
    public const string ComfyBrowseNote = "the generated pictures in a pane: a list with a preview";

    public const string Checking = "Checking the pictures…";

    /// <summary>The pane's hint; its end is the one <see cref="MenuFilter.Hint"/> swaps while a filter is typed.</summary>
    public const string PaneKeys = "Enter = actions · Alt+letter = button · Del = delete · " + MenuFilter.TypeAndCloseKeys;

    /// <summary>The one dim row of a folder with no pictures.</summary>
    public const string NoPictures = "No pictures here yet.";

    public const string MarkRow = "Mark as favorite";

    public const string DeleteRow = "Delete…";

    /// <summary>A folder's name in the titles and lines; the whole path where it has none (a drive's root).</summary>
    public static string Label(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
        return name.Length == 0 ? folder : name;
    }

    /// <summary><c>🌄 Pictures › comfy (381)</c>, or <c>(12 of 381)</c> while a filter is typed.</summary>
    public static string PaneTitle(string label, int shown, int count) =>
        $"{PaneGlyph} Pictures › {label} ({(shown == count ? Count(count) : Count(shown) + " of " + Count(count))})";

    public static string MoreTitle(string paneTitle) => paneTitle + " › more";

    public static string RowTitle(string name) => PaneGlyph + " " + name;

    /// <summary>A picture's row: ★ before a favorite's name, the name cut in its middle to fit <paramref name="cells"/> (generated names differ at their ends).</summary>
    public static string PaneRow(string name, bool favorite, int cells)
    {
        string lead = favorite ? FavoritesText.Star + " " : "";
        return lead + UsageText.CutMiddle(name, Math.Max(1, cells - TextCells.Width(lead)));
    }

    /// <summary>The band under the list: the size and date, then the whole path (<c>~</c> for the home folder) wrapped.</summary>
    public static string Band(long size, DateTimeOffset created, string path, int width, int rows)
    {
        var lines = new List<string> { ScreenPane.Fit(FavoritesText.SizeText(size) + " · " + created.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), width) };
        lines.AddRange(MenuPane.CaptionRows(path, width, Math.Max(0, rows - lines.Count)));
        return string.Join("\n", lines.Take(Math.Max(0, rows)));
    }

    /// <summary>The set copy's question: <c>Copy 12 pictures from comfy into ~\…\files?</c>.</summary>
    public static string CopySetQuestion(string label, int count, string folder) =>
        $"Copy {Pictures(count)} from {label} into {folder}?";

    public static string AllGone(int count) => count == 1 ? "the picture's file is gone" : $"all {Count(count)} pictures' files are gone";

    /// <summary>The delete's question, in <c>/delete</c>'s words: it says whether the file can come back.</summary>
    public static string DeleteQuestion(string name, bool toBin) =>
        ChatScreen.TrashGlyph + "Delete " + name + "? " + (toBin ? "It goes to the " + FileText.RecycleBinName + "." : "It is deleted for good.");

    /// <summary>Where the file went: a drive with no bin deletes for good though the question said otherwise.</summary>
    public static string Deleted(string name, DeleteWay way) => name + way switch
    {
        DeleteWay.Recycled => " moved to the " + FileText.RecycleBinName,
        DeleteWay.DeletedNoBin => " deleted for good (no " + FileText.RecycleBinName + " on that drive)",
        _ => " deleted for good",
    };

    public static string DeleteFailed(string name, string detail) => $"Could not delete {name}: {detail}";

    /// <summary>A command's <c>browse</c> where there is no pane to draw.</summary>
    public static string NeedsScreen(string command) => command + " " + BrowseWord + " needs the screen: its pane is the interactive app's.";

    public static string FolderFailed(string folder, string detail) => $"Could not open {folder}: {detail}";

    /// <summary>A pick on the pane made under a reply.</summary>
    public const string AfterTheReply = PaneGlyph + " that runs when the reply ends";

    /// <summary>A resumed session's folder pin none of whose files is there.</summary>
    public static string PinGone(string label) => $"📌 {label}'s pinned pictures are gone; nothing pinned";

    /// <summary>A resumed session's folder pin whose folder can't be reached (2026-12-20, the review series' #5): the session keeps it. Pinned.</summary>
    public static string PinUnreachable(string label) =>
        $"📌 {label} isn't pinned yet: its folder can't be reached (the session keeps the pin; resume it again once the folder is back)";

    private static string Pictures(int n) => Count(n) + (n == 1 ? " picture" : " pictures");

    private static string Count(int n) => n.ToString(CultureInfo.InvariantCulture);
}

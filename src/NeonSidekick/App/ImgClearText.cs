using System.Globalization;
using NeonSidekick.Files;
using NeonSidekick.UI;

namespace NeonSidekick.App;

/// <summary>
/// <c>/clear pictures</c>' words (2026-12-13, the user's ask, <c>/imgclear</c> until 2026-12-14: one command, one question, the six picture folders' purges at once, favorites kept,
/// <c>splash</c> untouched). Pinned; every line fits 119 cells.
/// </summary>
public static class ImgClearText
{
    public const string Word = SlashCommands.ClearPicturesWord;

    /// <summary>The help line and the completion's note. Pinned.</summary>
    public const string HelpSummary = "clear picture folders, keeping favorites";

    /// <summary>The spinner's label while the six folders are listed. Pinned.</summary>
    public const string Counting = "Counting the picture folders' items";

    /// <summary>An argument: the command takes none. Pinned.</summary>
    public const string Usage = "Usage: /clear pictures (it takes no argument; it asks before it clears)";

    /// <summary>Headless: the question is the interactive app's. Pinned.</summary>
    public const string NeedsScreen = "/clear pictures needs the screen: its question is the interactive app's.";

    /// <summary>What the folders hold, as the purges count it: files, folders, size.</summary>
    public static string Contents(int files, int folders, long bytes) =>
        FileText.Count(files, "file", "files") + ", " + FileText.Count(folders, "folder", "folders") + ", " + FileText.Size(bytes);

    /// <summary>The question's title: the totals, to the bin or for good. Pinned.</summary>
    public static string Title(int files, int folders, long bytes, bool toBin) =>
        toBin
            ? $"{ChatScreen.TrashGlyph}Clear the picture folders: send {Contents(files, folders, bytes)} to the {FileText.RecycleBinName}?"
            : $"{ChatScreen.TrashGlyph}Clear the picture folders: delete {Contents(files, folders, bytes)} for good?";

    /// <summary>The caption's line naming where the folders are. Pinned.</summary>
    public static string In(string imagesRoot) => "in " + imagesRoot;

    /// <summary>One caption row per folder with something in it: the name padded to <paramref name="width"/>, what it holds. Pinned.</summary>
    public static string Row(string name, int width, int files, int folders, long bytes) =>
        "  " + name.PadRight(width) + "  " + Contents(files, folders, bytes);

    /// <summary>The caption's closing row: the favorites kept, the folders already empty, and splash left alone. Pinned.</summary>
    public static string Closing(int spared, IReadOnlyList<string> empty)
    {
        var parts = new List<string>();
        if (spared > 0)
        {
            parts.Add(Favorites(spared) + (spared == 1 ? " is kept" : " are kept"));
        }

        if (empty.Count > 0)
        {
            parts.Add(string.Join(", ", empty) + (empty.Count == 1 ? " is empty" : " are empty"));
        }

        parts.Add("splash isn't touched");
        return string.Join("; ", parts);
    }

    /// <summary>Nothing to clear: no question asked. Pinned.</summary>
    public static string Nothing(int spared) =>
        $"({ChatScreen.TrashGlyph}nothing in the picture folders" + (spared > 0 ? "; " + Favorites(spared) + (spared == 1 ? " is kept" : " are kept") : "") + ")";

    /// <summary>The done line: what went to the bin, what was deleted for good, the favorites kept. Pinned.</summary>
    public static string Cleared(int binFiles, int binFolders, long binBytes, int goodFiles, int goodFolders, long goodBytes, int spared)
    {
        var parts = new List<string>();
        if (binFiles + binFolders > 0)
        {
            parts.Add(Contents(binFiles, binFolders, binBytes) + " to the " + FileText.RecycleBinName);
        }

        if (goodFiles + goodFolders > 0)
        {
            parts.Add(Contents(goodFiles, goodFolders, goodBytes) + " deleted for good");
        }

        if (parts.Count == 0)
        {
            parts.Add("nothing went");
        }

        if (spared > 0)
        {
            parts.Add(Favorites(spared) + " kept");
        }

        return $"({ChatScreen.TrashGlyph}cleared the picture folders: " + string.Join("; ", parts) + ")";
    }

    private static string Favorites(int n) => n.ToString("N0", CultureInfo.InvariantCulture) + (n == 1 ? " favorite" : " favorites");
}

using System.Globalization;

namespace NeonSidekick.Viewer;

/// <summary>
/// The thumbnail browser's words (2026-10-04, <c>/view --thumbs</c> — <c>/thumbs</c> until later that day — and <c>/comfy thumbs</c>): the window's title, the line it shows with
/// nothing to show, and the chat's lines. Pinned.
/// </summary>
public static class ThumbsText
{
    /// <summary>What the window's title ends with, and its whole title before the folder has a picture. Pinned.</summary>
    public const string AppTitle = "NeonSidekick thumbnails";

    /// <summary>The <c>/comfy</c> argument that opens the window on the output folder, <see cref="ViewerText.ViewWord"/>'s twin. Pinned.</summary>
    public const string ThumbsWord = "thumbs";

    /// <summary>The argument-list note for <see cref="ThumbsWord"/>. Pinned.</summary>
    public const string ThumbsNote = "open a window of the output folder's pictures as thumbnails";

    /// <summary>
    /// The window's title: the selected picture, where it stands (the oldest 1, the grid's order) and the count —
    /// <c>0001.png — 3/12 · NeonSidekick thumbnails</c>; with none selected the folder and the count; with no picture the app's
    /// title and the folder. While a Del has armed the selected picture (<paramref name="deleteArmed"/>, 2026-10-05), the viewer's
    /// <see cref="ViewerText.DeleteArmedHint"/> takes the app title's place, as in the viewer's title. Pinned.
    /// </summary>
    public static string Title(string folder, int count, string? name, int position, bool deleteArmed = false, bool favorite = false, bool deleteRefused = false, bool refusedUnsure = false)
    {
        ArgumentNullException.ThrowIfNull(folder);
        if (count == 0)
        {
            return $"{AppTitle} — {folder}";
        }

        // ★ and the refused Del's hint as in the viewer's title (2026-11-29).
        string shown = favorite && name is not null ? Favorites.FavoritesText.Star + " " + name : name ?? "";
        string tail = deleteRefused ? (refusedUnsure ? Favorites.FavoritesText.DeleteUnsure : Favorites.FavoritesText.DeleteRefused) : deleteArmed ? ViewerText.DeleteArmedHint : AppTitle;
        return name is null
            ? $"{folder} — {Pictures(count)} · {AppTitle}"
            : $"{shown} — {position.ToString(CultureInfo.InvariantCulture)}/{count.ToString(CultureInfo.InvariantCulture)} · {tail}";
    }

    /// <summary>A tile's caption (2026-11-29): the file's name, ★ before it on a favorite.</summary>
    public static string Caption(string name, bool favorite) => favorite ? Favorites.FavoritesText.Star + " " + name : name;

    /// <summary>What the window says in its middle while the folder has no picture. Pinned.</summary>
    public static string Empty(string folder) => $"No pictures in {folder} yet";

    /// <summary>What a tile shows when its picture could not be read. Pinned.</summary>
    public const string Unreadable = "×";

    /// <summary>The transcript's line after the window opened (or was brought forward), <see cref="Keys"/> under it. Pinned.</summary>
    public static string Opened(string folder) => $"(🖼️ thumbnails of {folder})";

    /// <summary>The window's keys and mouse, the line under <see cref="Opened"/>. Pinned.</summary>
    public const string Keys = "(click selects, an open viewer follows · double-click or Enter opens the viewer · arrows move · right-click for the picture menu · + − or Ctrl+wheel size · F favorite · Del twice deletes · F5 refresh · F11 full screen · Tab terminal · Esc close)";

    /// <summary>
    /// The browser's keys on a Mac (2026-10-07, phase 2): ⌘ for the size beside + −, a pinch, ⌫ for Del, ⌃⌘F for full screen (F11 is
    /// macOS's Show Desktop), ⌘W beside ESC; Control-click is a right-click; TAB to the terminal since phase 4. Pinned.
    /// </summary>
    public const string KeysMac = "(click selects, an open viewer follows · double-click or Enter opens the viewer · arrows move · right-click for the picture menu · + − ⌘+wheel or pinch size · F favorite · ⌫ twice deletes · F5 refresh · ⌃⌘F full screen · Tab terminal · Esc or ⌘W close)";

    /// <summary>The keys line for this system: <see cref="KeysMac"/> on a Mac, <see cref="Keys"/> elsewhere.</summary>
    public static string KeysHere => OperatingSystem.IsMacOS() ? KeysMac : Keys;

    /// <summary>The transcript's line after a MIDI button's second press closed the window (2026-10-04, the toolbar's 🪟 until 2026-12-29), <see cref="ViewerText.Closed"/>'s twin. Pinned.</summary>
    public const string Closed = "(🖼️ thumbnails closed)";

    /// <summary>The transcript's error when there is no window to open (neither Windows nor a Mac). Pinned.</summary>
    public const string Unavailable = "The thumbnail browser needs Windows or a Mac.";

    /// <summary>The same error on a Mac (2026-10-07): the browser works there, but only with a window server. Pinned.</summary>
    public const string UnavailableMac = "The thumbnail browser needs the Mac's desktop: there is no window server here (over SSH, say).";

    /// <summary>The error for this system: <see cref="UnavailableMac"/> on a Mac, <see cref="Unavailable"/> elsewhere.</summary>
    public static string UnavailableHere => OperatingSystem.IsMacOS() ? UnavailableMac : Unavailable;

    /// <summary>The transcript's error when the folder could not be opened. Pinned.</summary>
    public static string Failed(string folder, string detail) => $"Could not open the thumbnail browser on {folder}: {detail}";

    private static string Pictures(int count) => count == 1 ? "1 picture" : count.ToString(CultureInfo.InvariantCulture) + " pictures";
}

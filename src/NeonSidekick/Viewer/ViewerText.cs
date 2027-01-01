using System.Globalization;

namespace NeonSidekick.Viewer;

/// <summary>
/// The picture viewer's words (2026-09-27): the window's title, the line it shows with nothing to show, the strip's
/// button and <c>/comfy view</c>'s lines. Pinned.
/// </summary>
public static class ViewerText
{
    /// <summary>What the window's title opens with, and its whole title before the folder has a picture. Pinned.</summary>
    public const string AppTitle = "NeonSidekick pictures";

    /// <summary>The upper rule's button that closes or opens the picture strip (a toggle since 2026-11-25; it opened the window from the
    /// strip's own rule before that), and the toolbar's glyph for the window. The glyph alone since 2026-09-28; it carries
    /// U+FE0F so Windows Terminal draws it as the two-cell emoji <c>TextCells</c> counts. Pinned.</summary>
    public const string StripButton = "🎞️";

    /// <summary>The <c>/comfy</c> argument that opens the window, as Ctrl+Alt+U does. Pinned.</summary>
    public const string ViewWord = "view";

    /// <summary>The argument-list note for <see cref="ViewWord"/>. Pinned.</summary>
    public const string ViewNote = "open a window that shows the output folder's newest picture and follows new ones";

    /// <summary>
    /// The window's title: the picture's name, where it stands in the folder (the newest 1, as the picture strip counts, since
    /// 2026-10-03), and <c>(live)</c> while the window follows the newest picture — <c>0012.png — 1/12 (live) · NeonSidekick pictures</c>.
    /// An older one says nothing (2027-01-01, the user's ask: <c>(paused)</c> read as if something had stopped; only live matters).
    /// With no picture, the app's title and the folder. While a Del has armed the picture (<paramref name="deleteArmed"/>),
    /// <see cref="DeleteArmedHint"/> takes the app title's place, so it is not cut off a narrow title bar; while the slide
    /// show runs (<paramref name="slideSeconds"/> not null), <see cref="SlideShowTail"/> does. Pinned.
    /// </summary>
    public static string Title(string? name, int position, int count, bool live, string folder, bool deleteArmed = false, int? slideSeconds = null, bool shuffle = false, bool favorite = false, bool deleteRefused = false, bool set = false, bool refusedUnsure = false)
    {
        ArgumentNullException.ThrowIfNull(folder);
        if (name is null || count == 0)
        {
            return $"{AppTitle} — {folder}";
        }

        // A favorite's name wears ★ (2026-11-29); a Del refused on one says how to unmark it in the tail's place.
        string tail = deleteRefused ? (refusedUnsure ? Favorites.FavoritesText.DeleteUnsure : Favorites.FavoritesText.DeleteRefused) : deleteArmed ? DeleteArmedHint : slideSeconds is int seconds ? SlideShowTail(seconds, shuffle) : AppTitle;
        string shown = favorite ? Favorites.FavoritesText.Star + " " + name : name;
        // A favorites set (2026-11-29) names itself where a folder says live: it has no arrivals to follow.
        string where = set ? " · " + folder : live ? " (live)" : "";
        return $"{shown} — {position.ToString(CultureInfo.InvariantCulture)}/{count.ToString(CultureInfo.InvariantCulture)}{where} · {tail}";
    }

    /// <summary>The title's tail while the slide show runs (later on 2026-09-27): <c>▶ 3 s</c>, <c>▶ 3 s · random</c>. Pinned.</summary>
    public static string SlideShowTail(int seconds, bool shuffle) =>
        $"▶ {seconds.ToString(CultureInfo.InvariantCulture)} s{(shuffle ? " · random" : "")}";

    /// <summary>The title's tail after the first Del (2026-09-27): a second one deletes the picture. Pinned.</summary>
    public const string DeleteArmedHint = "Del again to delete";

    /// <summary>The log's line when a double-Del'd picture could not be deleted.</summary>
    public static string DeleteFailed(string name, string detail) => $"Could not delete {name}: {detail}";

    /// <summary>The log's line when the shown picture could not be dragged out of the viewer (2026-09-28).</summary>
    public static string DragFailed(string name, string detail) => $"Could not drag {name} out: {detail}";

    /// <summary>What the window says in its middle while the folder has no picture. Pinned.</summary>
    public static string Waiting(string folder) => $"Waiting for pictures in {folder}";

    /// <summary>The live window before the camera's first frame (2026-10-02). Pinned.</summary>
    public const string LiveWaiting = "Waiting for the camera…";

    /// <summary>What the window says in its middle when the shown picture could not be read. Pinned.</summary>
    public static string Unreadable(string name) => $"{name} could not be read as a picture";

    /// <summary>
    /// The transcript's line after the window opened (or was brought forward), <see cref="Keys"/> under it. The glyph carries
    /// U+FE0F (later on 2026-09-27, the user's catch): a bare 🖼 defaults to text presentation, which Windows Terminal draws two
    /// cells wide in one, so it ran into "picture" (<c>NoticeGlyphs</c>' rule). The keys moved to their own line the same day,
    /// so the path line no longer wraps mid-sentence. Pinned.
    /// </summary>
    public static string Opened(string folder) => $"(🖼️ picture viewer on {folder})";

    /// <summary>Ctrl+Alt+U's notice when it closes the open viewer (later on 2026-10-02, the user's ask: the chord toggles). Pinned.</summary>
    public const string Closed = "(🖼️ picture viewer closed)";

    /// <summary><c>/view</c> of a PDF in the Browser window (2026-10-14, the PDF plan's phase 4a). Pinned.</summary>
    public static string PdfOpened(string file) => $"(📄 {file} in the Browser window)";

    /// <summary><c>/view</c> of a PDF the Browser window could not take: it went to its own program, and why. Pinned.</summary>
    public static string PdfInDefaultApp(string file, string why) => $"(📄 {file} opened in its own program: {why.Trim().TrimEnd('.')})";

    /// <summary>
    /// Why a PDF goes to its own program where there is no Browser window at all. A Mac read "the Browser window needs Windows" until
    /// 2026-10-15 (no message tells a Mac user that something needs Windows, 2026-10-11, the user's ask). Pinned.
    /// </summary>
    public const string NoBrowserWindow = "no Browser window here";

    /// <summary>The viewer's keys, the line under <see cref="Opened"/> (later on 2026-09-27): newest at the left since 2026-10-03,
    /// TAB back to the terminal; the wheel and the right-click menu since 2026-10-04. Pinned.</summary>
    public const string Keys = "(← or wheel up newer · → or wheel down older · Home newest · End oldest · right-click picture menu · F9 slide show · F10 random · ↑ ↓ slide time · F favorite · F11 full screen · Del twice delete · Tab terminal · Esc close)";

    /// <summary>
    /// The viewer's keys on a Mac (2026-10-07, the viewer over AppKit): the Mac's extras in (⌫ for Del, ⌘W beside ESC, and ⌃⌘F for
    /// full screen in F11's place: macOS keeps F11 for Show Desktop unless the user frees it, which still works then) and, since
    /// phase 4, TAB to the terminal as on Windows. Pinned.
    /// </summary>
    public const string KeysMac = "(← or wheel up newer · → or wheel down older · Home newest · End oldest · right-click picture menu · F9 slide show · F10 random · ↑ ↓ slide time · F favorite · ⌃⌘F full screen · ⌫ twice delete · Tab terminal · Esc or ⌘W close)";

    /// <summary>The keys line for this system: <see cref="KeysMac"/> on a Mac, <see cref="Keys"/> elsewhere.</summary>
    public static string KeysHere => OperatingSystem.IsMacOS() ? KeysMac : Keys;

    /// <summary>
    /// The <c>Image viewer</c> setting's word for the app Windows registers (2026-09-27, the user's call): an empty setting
    /// opens a double-clicked picture in this viewer, this word in the registered editor or viewer as before, any other text
    /// runs as a command. Matched ignoring case. Pinned.
    /// </summary>
    public const string SystemViewerWord = "system";

    /// <summary>The transcript's error when there is no window to open (neither Windows nor a Mac). Pinned.</summary>
    public const string Unavailable = "The picture viewer needs Windows or a Mac.";

    /// <summary>
    /// The same error on a Mac (2026-10-07: the viewer works there over AppKit, but only with a window server — not over SSH, not
    /// on a headless box). Pinned.
    /// </summary>
    public const string UnavailableMac = "The picture viewer needs the Mac's desktop: there is no window server here (over SSH, say).";

    /// <summary>The error for this system: <see cref="UnavailableMac"/> on a Mac, <see cref="Unavailable"/> elsewhere.</summary>
    public static string UnavailableHere => OperatingSystem.IsMacOS() ? UnavailableMac : Unavailable;

    /// <summary>The transcript's error when the output folder could not be made or opened. Pinned.</summary>
    public static string Failed(string folder, string detail) => $"Could not open the picture viewer on {folder}: {detail}";
}

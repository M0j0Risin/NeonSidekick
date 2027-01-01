using System.Globalization;

namespace NeonSidekick.Favorites;

/// <summary>The picture favorites' words (2026-11-29, the picture favorites plan): the menus, the windows' lines, the store's refusals.</summary>
public static class FavoritesText
{
    /// <summary>The mark on a favorite: titles, captions, rows.</summary>
    public const string Star = "★";

    /// <summary>The page's and a row's mark for a picture that isn't one.</summary>
    public const string OpenStar = "☆";

    // ── The picture menu (both windows) ──

    /// <summary>The menu's mark row, checked on a favorite.</summary>
    public const string MenuFavorite = "★ Favorite";

    /// <summary>The menu's categories submenu.</summary>
    public const string MenuCategories = "Categories";

    /// <summary>The submenu's one greyed row with no categories yet.</summary>
    public const string MenuNoCategories = "Make categories in /favorites";

    /// <summary>The most category rows the submenu shows; the rest are named by a greyed row.</summary>
    public const int MenuMaxCategories = 20;

    /// <summary>The greyed row past <see cref="MenuMaxCategories"/>.</summary>
    public static string MenuMoreCategories(int more) => "… " + more.ToString(CultureInfo.InvariantCulture) + " more: /favorites";

    /// <summary>The greyed mark row on a temporary copy (gap review G23).</summary>
    public const string MenuTemporary = "★ Favorite (save the picture first)";

    /// <summary>
    /// The greyed mark row while favorites.json can't be changed (review #53, 2026-11-29: a broken, newer or unreadable file), checked on a
    /// favorite so the mark still shows.
    /// </summary>
    public const string MenuUnwritable = "★ Favorite (favorites.json can't be changed: /favorites)";

    // ── What a mark did, for the chat ──

    public static string Marked(string name) => $"({Star} {name} is a favorite)";

    public static string Unmarked(string name) => $"({OpenStar} {name} is no longer a favorite)";

    public static string Tagged(string name, string category) => $"({Star} {name} is in {category})";

    public static string Untagged(string name, string category) => $"({Star} {name} is no longer in {category}; still a favorite)";

    /// <summary>A category row clicked after its category went (gap review G34).</summary>
    public static string CategoryGone(string category) => $"{category} is no longer a category: the menu was older than the change";

    /// <summary>F or the menu on a picture with no lasting file (gap review G23).</summary>
    public static string TemporaryCopy(string name) => $"{name} is a temporary copy: save it first to make it a favorite";

    /// <summary>The windows' hint when Del meets a favorite (the delete is refused).</summary>
    public const string DeleteRefused = "★ a favorite: F unmarks it first";

    /// <summary>The page's and the menu's word for a favorite's refused delete.</summary>
    public static string DeleteRefusedLine(string name) => $"{name} is a favorite: unmark it before deleting it";

    /// <summary>The windows' hint when Del is refused because the favorites couldn't be read (2026-11-29, review #32).</summary>
    public const string DeleteUnsure = "★ the favorites couldn't be read: not deleted";

    /// <summary>The menu's and the tools' word for a delete refused because the favorites couldn't be read (review #32).</summary>
    public static string DeleteUnsureLine(string name) => $"{name} was not deleted: the favorites couldn't be read, so it might be one";

    /// <summary>A tool result's lead for a refusal (as every tool's "Error: ").</summary>
    public const string ToolError = "Error: ";

    /// <summary>The model's delete of a folder holding a favorite (2026-11-29, review #38), as the purges spare such a folder.</summary>
    public static string DeleteFolderRefusedLine(string name) => $"{name} holds a favorite picture: unmark it (or move it out) before deleting the folder";

    /// <summary>The model's move with overwrite onto a favorite (review #38): the favorite would be gone.</summary>
    public static string MoveOverRefusedLine(FavoriteGuard guard, string name) => guard == FavoriteGuard.Unsure
        ? $"{name} was not replaced: the favorites couldn't be read, so it might be one"
        : $"{name} is a favorite: it can't be replaced by a move; unmark it first";

    /// <summary>A delete's refusal by its guard: a favorite's, or the unsure one's.</summary>
    public static string DeleteGuardLine(FavoriteGuard guard, string name) => guard == FavoriteGuard.Unsure ? DeleteUnsureLine(name) : DeleteRefusedLine(name);

    /// <summary>A purge refused while the favorites can't be read (2026-11-29, review #32): it can't tell what to spare.</summary>
    public const string FavoritesUnreadable = "The favorites couldn't be read, so nothing was purged (a favorite might have gone): try again, or fix favorites.json";

    // ── Purges, deletes, the private end (phase 3) ──

    /// <summary>The purge question's clause (a favorite, and a folder holding one, are left).</summary>
    public static string PurgeSpared(int count) => count == 1 ? "1 favorite is kept" : count.ToString(CultureInfo.InvariantCulture) + " favorites are kept";

    /// <summary>A purge where everything left is a favorite or holds one: nothing asked, nothing gone.</summary>
    public static string PurgeAllFavoritesNotice(string path, int count) =>
        $"({Star} nothing to purge in {path}: what's there is {(count == 1 ? "a favorite" : "favorites")} or holds one)";

    /// <summary>The private end's clause (gap review G6): its favorites stay.</summary>
    public static string PrivateKept(int count) => count == 1 ? "1 favorite kept" : count.ToString(CultureInfo.InvariantCulture) + " favorites kept";

    /// <summary>The private end's pictures kept because the favorites couldn't be read for certain (2026-11-29, review #32).</summary>
    public static string PrivateKeptUnsure(int count) => (count == 1 ? "1 picture" : count.ToString(CultureInfo.InvariantCulture) + " pictures") + " kept: the favorites couldn't be read";

    /// <summary>An undo that removed favorites the model had made (gap review G5): they show as missing.</summary>
    public static string UndoRemoved(int count) =>
        "(" + Star + " " + (count == 1 ? "1 was a favorite; it shows as missing" : count.ToString(CultureInfo.InvariantCulture) + " were favorites; they show as missing") + ")";   // the whole line (review #90)

    // ── /favorites (phase 4) ──

    public const string Usage = "Usage: /favorites [list|attach|view|thumbs|show|collage|splash|random [<category>]] · add [<path>|last] [<category>] · pin all|<category> · unpin · clear all|<category> · copy [<category>] [<folder>] · album pdf|docx [<category>] · categories";

    public const string AddUsage = "Usage: /favorites add [<path>|last] [<category>] (quote a name or path with a space)";

    public const string CopyUsage = "Usage: /favorites copy [<category>] [<folder>] (quote a name or folder with a space)";

    public const string AlbumUsage = "Usage: /favorites album pdf|docx [<category>]";

    /// <summary>The log's category for the favorites (headless's <c>--allow favorites</c> logs under it).</summary>
    public const string Category = "Favorites";

    public const string PinNeedsCategory = "Usage: /favorites pin <category> (or /favorites pin all)";

    /// <summary>A bare <c>/favorites clear</c> (2026-11-29, the user's pick: clearing everything takes the word all). Pinned.</summary>
    public const string ClearNeedsTarget = "Usage: /favorites clear <category> (or /favorites clear all)";

    /// <summary>A clear with nothing in its set: said, no question asked.</summary>
    public static string NothingToClear(string? category) => category is null ? "(no favorites)" : $"({category} has no pictures)";

    /// <summary>
    /// The clear's question (2026-11-29), naming the counts first: for a category how many stop being favorites and how many stay in their
    /// other categories; for all, that the categories stay. The files always stay.
    /// </summary>
    public static string ClearQuestion(string? category, int unmarked, int kept) => category is null
        ? $"Unmark all {Pictures(unmarked, "favorite")}? The categories stay, empty. The files stay."
        : $"Clear {Pictures(unmarked + kept, "picture")} from {category}? {Count(unmarked)} stop being favorites; {Count(kept)} stay in their other categories. The files stay.";

    /// <summary>What a clear did, from the store's own counts.</summary>
    public static string Cleared(string? category, int unmarked, int kept) => category is null
        ? $"({Pictures(unmarked, "favorite")} unmarked)"
        : $"({category} cleared: {Count(unmarked)} unmarked, {Count(kept)} kept in other categories)";

    private static string Pictures(int n, string noun) => Count(n) + " " + noun + (n == 1 ? "" : "s");

    /// <summary>Headless: every form but the list (gap review G8).</summary>
    public const string NeedsScreen = "that /favorites form needs the screen; headless has /favorites list";

    public const string NoneYet = "(★ no favorites yet: F in the picture viewer or thumbnails marks one)";

    /// <summary>The pane's rows where a tab is empty (2026-12-20: a sentence, as every pane's; <see cref="NoneYet"/> and <see cref="EmptyCategory"/> are the printed lines). Pinned.</summary>
    public const string NoneYetRow = "No favorites yet: F in the picture viewer or thumbnails marks one.";

    public static string EmptyCategoryRow(string category) => $"Nothing in {category} yet.";

    public static string EmptyCategory(string category) => $"(★ nothing in {category} yet)";

    public static string NoSuchCategory(string category, IReadOnlyList<string> known) =>
        known.Count == 0 ? $"{category} is not a category: there are none yet (/favorites categories makes one)"
            : $"{category} is not a category: {string.Join(", ", known.Take(12))}{(known.Count > 12 ? ", …" : "")}";

    public static string ListHeading(string? category, int count) =>
        $"{Star} {(category ?? "All favorites")} ({count.ToString(CultureInfo.InvariantCulture)})";

    /// <summary>A printed row: number, name, folder, categories, note; a missing file says so.</summary>
    public static string ListRow(int number, int width, FavoriteItem item, IReadOnlyList<string> categories, bool exists) =>
        $"  {number.ToString(CultureInfo.InvariantCulture).PadLeft(width)}. {item.Name} — {Path.GetDirectoryName(item.FullPath)}"
        + (categories.Count > 0 ? " · " + string.Join(", ", categories) : "")
        + (item.Favorite.Note is { } note ? " · " + note : "")
        + (exists ? "" : " · " + MissingWord);

    public const string MissingWord = "(missing)";

    public static string MoreListed(int more) => $"  … {more.ToString(CultureInfo.InvariantCulture)} more: /favorites opens them all";

    // ── The Favorites pane (phase 4) ──

    /// <summary>
    /// The pane's glyph (2026-11-29, the user's ask: 💖 heads the /favorites pane and its pages, and is the toolbar item that opens it). One code
    /// point, no variation selector, so the one space after it stays one cell on every terminal. ★ stays the mark on a picture.
    /// </summary>
    public const string PaneGlyph = "💖";

    /// <summary>The pane's title: the glyph, one space, the word (the user's ask: "💖 Favorites").</summary>
    public const string PaneTitle = PaneGlyph + " Favorites";

    /// <summary>A category's own page in the pane (a folded category's rows, its actions).</summary>
    public static string CategoryTitle(string name) => PaneGlyph + " " + name;

    /// <summary>A set's label in the viewer's and thumbnails' titles: ★ and its category, or All favorites.</summary>
    public static string SetLabel(string? category) => Star + " " + (category ?? "All favorites");


    public const string AttachButton = "⊕ attach";
    public const string ViewButton = "▣ view";
    public const string ThumbsButton = "▦ thumbs";

    /// <summary>The fourth button (2026-12-19, the user's pick: four drawn and the rest behind it, over thirteen on the strip).</summary>
    public const string MoreButton = "⋯ more";

    // The more page's rows (2026-12-19; buttons on the strip until then), grouped under its three headings, the slide show over them.
    public const string ShowButton = "slide show";

    /// <summary>The highlighted picture in the file browser (2026-12-20, the user's ask): <c>show in Explorer</c>, or Finder, the picture menu's row in the page's lower case.</summary>
    public static readonly string RevealButton = char.ToLowerInvariant(Viewer.PictureMenuText.ShowInFolderHere[0]) + Viewer.PictureMenuText.ShowInFolderHere[1..];
    public const string PinButton = "pin";
    public const string CollageButton = "collage";
    public const string CopyButton = "copy";
    public const string AlbumButton = "album";
    public const string CategoriesButton = "categories";
    public const string SuggestButton = "suggest";
    public const string FindMissingButton = "find missing";
    public const string RemoveMissingButton = "remove missing";

    /// <summary>Clear (2026-11-29, the user's ask): no letter, Shift+Del (<c>FavoritesMenu.Buttons</c>' named key).</summary>
    public const string ClearButton = "clear";

    public const string MoreUseHeading = "Use";
    public const string MoreOrganizeHeading = "Organize";
    public const string MoreCleanUpHeading = "Clean up";

    // What each does, dim after it.
    public const string ShowNote = "play them in the viewer";
    public const string RevealNote = "the highlighted picture, in its folder";
    public const string PinRowNote = "keep them in front of the model";
    public const string CollageNote = "one picture made of all of them";
    public const string CopyRowNote = "to the working folder (asks first)";
    public const string AlbumNote = "a PDF or Word file";
    public const string CategoriesNote = "make, rename, order, merge or delete them";
    public const string SuggestNote = "let the model suggest categories";
    public const string FindMissingNote = "look for files that moved";
    public const string RemoveMissingNote = "unmark the ones that are gone (asks first)";
    public const string ClearNote = "unmark all in this set (asks first)";   // "every picture" until 2026-12-20: beside the file browser's label the notes no longer fit 80 columns

    /// <summary>The more page's title: <c>💖 Favorites › astronomy (10)</c>, the tab it acts on.</summary>
    public static string MoreTitle(string tab) => PaneTitle + " › " + tab;

    public const string MorePageKeys = "Enter = choose · Esc = back";

    /// <summary>
    /// The pane's hint (gap review #11 Q2: the buttons' letters show on the strip, as <c>/prompts</c>'). Each drawn button starts with its letter
    /// after the glyph; the more page names the rest's keys (2026-12-19; the titles carried them until then). Clear's Shift+Del is a named key,
    /// which no title shows, so the hint names it.
    /// </summary>
    public const string PaneKeys = "Enter = actions · Alt+letter = button · Del = remove · Shift+Del = clear · " + UI.MenuFilter.TypeAndCloseKeys;

    /// <summary>A category tab's hint: its order moves too. Without Shift+Del since 2026-12-19, to fit 119 cells: the more page names it.</summary>
    public const string CategoryKeys = "Enter = actions · Shift+↑/↓ = move · Alt+letter = button · Del = remove · " + UI.MenuFilter.TypeAndCloseKeys;

    public const string DuplicatesKeys = "Enter = keep this one · Alt+letter = button · Del = remove · " + UI.MenuFilter.TypeAndCloseKeys;

    public const string MoreKeys = "Enter = its pictures · Alt+letter = button · " + UI.MenuFilter.TypeAndCloseKeys;

    /// <summary>A folded category's page: every button since 2026-12-19, and typing filters as on a tab.</summary>
    public const string FoldedKeys = "Enter = actions · Alt+letter = button · " + UI.MenuFilter.TypeKeys + " · Esc = back";

    public const string ActionKeys = "Enter = choose · Esc = back";

    public const string TagKeys = "Enter / Space = check · Esc = back";

    // ── Vision-suggested categories (gap review #6 Y1) ──

    /// <summary>The answer tool's description (never offered to the conversation's model).</summary>
    public const string SuggestToolDescription = "Answer with the categories that fit each picture you were shown, by its number.";

    /// <summary>The one-off request's system prompt.</summary>
    public const string SuggestSystem =
        "You sort a person's favorite pictures into categories. Look at each numbered picture and answer by calling suggest_categories once, "
        + "with one to three short category names for each picture. Prefer the existing categories where one fits; suggest a short new name "
        + "(a word or two, lower case) only when none does. Never answer in prose.";

    /// <summary>The request's text before the pictures.</summary>
    public static string SuggestRequest(IReadOnlyList<string> existing, int pictures) =>
        (existing.Count == 0 ? "There are no categories yet." : "The existing categories: " + string.Join(", ", existing) + ".")
        + $" {(pictures == 1 ? "1 picture follows" : Count(pictures) + " pictures follow")}, each after its number.";

    /// <summary>A picture's label in the request: "Picture 2: biscuit.png (our beagle)".</summary>
    public static string SuggestPictureLabel(int number, string name, string? note) =>
        $"Picture {Count(number)}: {name}" + (string.IsNullOrWhiteSpace(note) ? "" : $" ({note})");

    public const string Suggesting = "Asking the model for categories (Esc stops)";
    public const string SuggestNotConnected = "No model is connected to ask.";
    public const string SuggestUnavailable = "Suggest can't run here";
    public const string SuggestNothing = "nothing to suggest for: on All, every present favorite is in a category already";
    public const string SuggestNone = "the model suggested no categories";

    public static string SuggestFailed(string reason) => "the suggestion request failed: " + reason;

    /// <summary>The accept page's title: "Suggested for biscuit.png (2 of 9)".</summary>
    public static string SuggestTitle(string name, int at, int of) => $"Suggested for {name} ({Count(at)} of {Count(of)})";

    public const string SuggestKeys = "Space = check · Enter on Accept = take the checked · Esc = stop";
    public const string SuggestNewMark = " (new)";
    public const string SuggestAcceptRow = "✓ Accept";

    /// <summary>The run's end: "suggestions taken for 6 pictures; 2 new categories".</summary>
    public static string SuggestDone(int pictures, int made, bool stopped) =>
        $"suggestions taken for {(pictures == 1 ? "1 picture" : Count(pictures) + " pictures")}"
        + (made == 0 ? "" : $"; {(made == 1 ? "1 new category" : Count(made) + " new categories")}")
        + (stopped ? " (stopped)" : "");

    public const string CategoriesKeys = "Enter = actions · Shift+↑/↓ = move · Del = delete · Esc = back";

    // The tabs' titles; their counts are raised badges since 2026-12-20, as every pane's are ("All (12)" until then).
    public const string AllTab = "All";
    public const string MoreTab = "More";
    public const string MissingTab = "Missing";
    public const string DuplicatesTab = "Duplicates";

    /// <summary>
    /// A favorite's row (2026-12-19, the user's ask: no big long names and paths): its name in <paramref name="cells"/>, cut in the middle when
    /// longer (generated names differ at their ends), a missing one saying so whole. The band under the list has the rest.
    /// </summary>
    public static string PaneRow(FavoriteItem item, bool missing, int cells)
    {
        string tail = missing ? " " + MissingWord : "";
        return App.UsageText.CutMiddle(item.Name, Math.Max(1, cells - UI.TextCells.Width(tail))) + tail;
    }

    /// <summary>
    /// The band under the list (2026-12-19), <paramref name="rows"/> lines of <paramref name="width"/> cells: the categories and the size and date
    /// on a line each, then the note, then the whole path (<paramref name="path"/>, <c>~</c> for the home folder) wrapped, so a long note or path never
    /// pushes out the first two, and a note leaves the path two lines.
    /// </summary>
    public static string Band(FavoriteItem item, IReadOnlyList<string> categories, bool missing, DateTimeOffset added, string path, int width, int rows)
    {
        var lines = new List<string>();
        if (categories.Count > 0)
        {
            lines.Add(UI.ScreenPane.Fit(string.Join(", ", categories), width));
        }

        lines.Add(UI.ScreenPane.Fit((item.Favorite.Size is long size ? SizeText(size) + " · " : "")
            + "added " + added.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + (missing ? " · " + MissingWord : ""), width));
        var whole = UI.MenuPane.CaptionRows(path, width, int.MaxValue);
        if (item.Favorite.Note is { } note)
        {
            lines.AddRange(UI.MenuPane.CaptionRows(note, width, Math.Max(1, rows - lines.Count - Math.Min(2, whole.Count))));
        }

        lines.AddRange(UI.MenuPane.CaptionRows(path, width, Math.Max(0, rows - lines.Count)));
        return string.Join("\n", lines.Take(Math.Max(0, rows)));
    }

    // The preview column's one line where there is no picture to draw (2026-12-19).
    public const string PreviewMissing = "(the file is missing)";
    public const string PreviewUnreadable = "(this picture can't be read)";
    public const string PreviewCloudOnly = "(online only: no preview)";

    /// <summary>A file's size in KB or MB.</summary>
    public static string SizeText(long bytes) =>
        bytes >= 1024 * 1024 ? string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024.0 * 1024.0):0.0} MB")
            : string.Create(CultureInfo.InvariantCulture, $"{Math.Max(1, (bytes + 1023) / 1024)} KB");

    /// <summary>The page's Attach when no picture of the set would load (review #33, 2026-11-29).</summary>
    public const string NoneReadable = "none of those pictures could be read";

    /// <summary>The page's Attach when every picture is over what the page may still hold (review #33).</summary>
    public static string PageAttachTooLarge(int count) =>
        count == 1 ? "that picture is larger than the page can still hold; send what's held first" : $"those {Count(count)} pictures are larger than the page can still hold; send what's held first";

    /// <summary>The page's <c>/favorites</c> forms (review #82, 2026-11-29): the list as a card, the sheet for the rest, clear asked on both.</summary>
    public const string PageForms = "/favorites [list|attach|random [<category>]] · clear all|<category>";

    /// <summary><c>/favorites categories</c> printed with the pane off (review #36, 2026-11-29): the heading over the rows.</summary>
    public static string CategoriesHeading(int count) => $"{Star} Categories ({count.ToString(CultureInfo.InvariantCulture)})";

    /// <summary><c>/favorites categories</c> printed with none made yet.</summary>
    public const string NoCategoriesYet = "(★ no categories yet: /favorites categories in the pane makes one, or /favorites add <path> <category>)";

    // ── The command's completion notes (review #39, 2026-11-29: out of FavoritesCommand, so the strings live here) ──

    public const string NoteAttach = "put a set on the line as pictures: /favorites attach [<category>]";
    public const string NoteList = "print the favorites: /favorites list [<category>]";
    public const string NoteAdd = "mark a picture: /favorites add [<path>|last] [<category>]";
    public const string NoteView = "a set in the picture viewer";
    public const string NoteThumbs = "a set in the thumbnail browser";
    public const string NoteShow = "a set as a slide show";
    public const string NoteCategories = "make, rename, order and delete categories";
    public const string NoteCollage = "a set as one captioned picture, attached";
    public const string NotePin = "send a set with every request of this conversation: /favorites pin all|<category>";
    public const string NoteUnpin = "drop the pinned set";
    /// <summary>A folder's note on <c>/favorites copy &lt;category&gt;</c>'s list (2026-12-23). Pinned.</summary>
    public const string NoteFolder = "copy the set into this folder";

    public const string NoteCopy = "copy a set into the working folder: /favorites copy [<category>] [<folder>]";
    public const string NoteAlbum = "a set as a PDF or Word album: /favorites album pdf|docx [<category>]";
    public const string NoteSplash = "copy a set into the welcome splash pictures";
    public const string NoteRandom = "attach one favorite of a set at random";
    public const string NoteClear = "unmark a set's pictures, after a yes: /favorites clear all|<category>";
    public const string NotePdf = "a PDF album";
    public const string NoteDocx = "a Word album";
    public const string NoteLast = "the newest picture in the conversation";
    public const string NoteTagHighlighted = "tag the highlighted picture";
    public const string NoteAll = "every favorite";
    public const string NoteCategory = "a category";

    /// <summary>A category printed (<c>/favorites list</c>): name, count, note.</summary>
    public static string CategoryRow(string name, int count, string? note) =>
        $"{name} · {CategoryCount(count)}" + (note is null ? "" : " · " + note);

    private static string CategoryCount(int count) => $"{Count(count)} {(count == 1 ? "picture" : "pictures")}";

    /// <summary>The widest a list pads its category names to (2026-12-20); a longer one prints whole. Pinned.</summary>
    internal const int CategoryNameCap = 32;

    /// <summary>The More tab's rows and the Categories page's (2026-12-20): the name, the count and the note in columns, by cells. Plain text: the pane escapes it. Pure.</summary>
    public static IReadOnlyList<string> CategoryRows(IReadOnlyList<(string Name, int Count, string? Note)> categories)
    {
        ArgumentNullException.ThrowIfNull(categories);
        static string Pad(string text, int cells) => text + new string(' ', Math.Max(0, cells - UI.TextCells.Width(text)));
        int names = Math.Min(categories.Select(c => UI.TextCells.Width(c.Name)).DefaultIfEmpty(0).Max(), CategoryNameCap);
        int counts = categories.Select(c => CategoryCount(c.Count).Length).DefaultIfEmpty(0).Max();
        return [.. categories.Select(c => (Pad(c.Name, names) + "  " + Pad(CategoryCount(c.Count), counts) + (c.Note is null ? "" : "  " + c.Note)).TrimEnd())];
    }

    public static string CategoryFooter(FavoritesSnapshot snapshot, string name)
    {
        var set = snapshot.Set(name) ?? [];
        int alone = set.Count(i => i.Favorite.Categories.Count == 1);
        return $"{Count(set.Count)} {(set.Count == 1 ? "picture" : "pictures")} · {Count(alone)} in no other category";
    }

    /// <summary>Whether a typed filter matches a name or note (case-blind).</summary>
    public static bool Matches(string filter, string text) =>
        filter.Length == 0 || text.Contains(filter, StringComparison.OrdinalIgnoreCase);

    public const string NothingInSet = "nothing to act on here";

    public const string PinNeedsATab = "pin a set from All or a category's tab";

    /// <summary>The clear button on Missing, Duplicates or More (2026-11-29), as the pin's.</summary>
    public const string ClearNeedsATab = "clear a set from All or a category's tab";

    /// <summary>A set button on Missing, Duplicates or More (2026-11-29, review #22): the sets are All's and the categories'.</summary>
    public const string SetNeedsATab = "act on a set from All or a category's tab";

    /// <summary>Keep this one on a missing duplicate while a twin is there (review #98): the kept one would be the gone one.</summary>
    public const string KeepOneMissing = "this one is missing: keep a twin that is there instead";

    public const string FindMissingUnavailable = "Find missing can't run here";

    public const string NeedsInput = "there is no input line to type on here";

    public const string OpenInViewerRow = "Open in the viewer";
    public const string OpenInThumbsRow = "Open in the thumbnails";
    public const string AttachOneRow = "Attach this picture";
    public const string CopyOneRow = "Copy to the working folder";
    public const string ComfyInputRow = "Use as ComfyUI input…";
    public const string CategoriesRow = "Categories…";
    public const string EditNoteRow = "Edit note…";
    public const string RemoveRow = "Remove from favorites";

    public static string RowTitle(string name, bool missing) => PaneGlyph + " " + name + (missing ? " " + MissingWord : "");

    public static string TagTitle(string name) => $"{PaneGlyph} {name}: categories";

    public const string CheckOn = "[x] ";
    public const string CheckOff = "[ ] ";

    public const string NewCategoryRow = "+ New category…";

    /// <summary>The band on <see cref="NewCategoryRow"/> (2026-12-20). Pinned.</summary>
    public const string NewCategoryFooter = "Makes an empty category: type its name. Enter on a picture in the favorites pane puts it in one.";

    public const string NewCategoryTitle = "New category: type its name";

    public static string NoteTitle(string name) => $"Note for {name} (empty clears it)";

    public static string NoteSaved(string name, string note) => note.Length == 0 ? $"{name}: note cleared" : $"{name}: note saved";

    public static string RemovePrompt(string name) => $"Remove {name} from the favorites? The file stays.";

    public const string NoneMissing = "every favorite is there";

    public static string RemoveMissingPrompt(int count) => $"Remove {Count(count)} missing {(count == 1 ? "favorite" : "favorites")} from the list?";

    public static string RemovedMissing(int count) => $"{Count(count)} missing {(count == 1 ? "favorite" : "favorites")} removed";

    public static string KeepOnePrompt(string name, int others) =>
        $"Keep {name} and unmark its {Count(others)} {(others == 1 ? "twin" : "twins")}? Their categories and notes fold in; no file is deleted.";

    public static string KeptOne(string name, int others) => $"{name} kept; {Count(others)} {(others == 1 ? "twin" : "twins")} unmarked";

    public const string AlbumTitle = "Album: which kind?";
    public const string AlbumPdfRow = "PDF";
    public const string AlbumDocxRow = "Word (.docx)";

    public const string CategoriesTitle = PaneGlyph + " Favorites › Categories";

    public static string CategoryMade(string name) => $"{name} made";

    public const string RenameRow = "Rename…";
    public const string ShowPicturesRow = "Show its pictures";
    public const string MergeRow = "Merge into…";
    public const string ClearPicturesRow = "Clear its pictures…";   // 2026-11-29, /favorites clear's category action
    public const string DeleteCategoryRow = "Delete";

    public static string RenameTitle(string name) => $"Rename {name} to";

    public static string Renamed(string from, string to) => $"{from} is now {to}";

    public const string NothingToMergeInto = "there is no other category to merge into";

    public static string MergeTitle(string name) => $"Merge {name} into";

    public static string MergePrompt(string from, string into, int count) =>
        $"Merge {from} into {into}? {Count(count)} {(count == 1 ? "picture" : "pictures")}, {from} goes.";

    public static string Merged(string from, string into) => $"{from} merged into {into}";

    public static string DeleteCategoryPrompt(string name, int count, int alone) =>
        $"Delete {name}? {Count(count)} {(count == 1 ? "picture" : "pictures")} lose it; {Count(alone)} will be in no category (they stay favorites).";

    public static string CategoryDeleted(string name) => $"{name} deleted";

    // ── The screen's acts (phases 4b, 5 and the improvements) ──

    public const string AllFavorites = "All favorites";

    public const string AfterTheReply = "★ that runs when the reply ends";

    public const string NoneYetError = "there are no favorites yet: F in the picture viewer or thumbnails marks one";

    public const string NoPictureToAdd = "there is no picture with a file in this conversation to mark: /favorites add <path>";

    public static string NewestIsTemporary(string name) => $"the newest picture, {name}, is only a temporary copy: save it first, or /favorites add <path>";

    public static string MarkedInto(string name, string category) => $"{Star} {name} marked, in {category}";

    public static string AlreadyFavorite(string name) => $"{Star} {name} is a favorite already";

    public const string PrivateMarkNote = "(a favorite outlives this private conversation)";

    public static string OpenFailed(string detail) => $"Could not open the window: {detail}";

    public const string ModelCantSee = "this model can't see pictures: they go as their names";

    public static string AllMissing(int count) => count == 1 ? "the favorite's file is missing" : $"all {Count(count)} favorites' files are missing";

    public const string Checking = "Checking the favorites…";

    /// <summary>The text put on the line before a set's pictures: the category and its note (G7). Null for none.</summary>
    public static string? AttachHeading(string? category, string? note) =>
        category is null ? null : Star + " " + (note is null ? category + ":" : $"{category} ({note}):");

    /// <summary>The notice after an attach: how many went on the line, how many were missing, how many the cap left out.</summary>
    public static string Attached(string? category, int put, int missing, int capped, int cap, string mark = Star)
    {
        string what = $"{mark} {(category ?? AllFavorites)}: {Count(put)} {(put == 1 ? "picture" : "pictures")} on the line";
        if (missing > 0)
        {
            what += $", {Count(missing)} missing";
        }

        if (capped > 0)
        {
            what += $"; {Count(capped)} left out (File view image max (per call) is {Count(cap)})";
        }

        return what;
    }

    public static string RandomPicked(string name) => $"{Star} {name} on the line";

    public const string Stopped = "(stopped)";

    public const string Copying = "Copying…";

    public const string Drawing = "Drawing…";

    public const string MakingAlbum = "Making the album…";

    public const string Searching = "Looking for the missing…";

    public const string TheWorkingFolder = "the working folder";

    /// <summary>The copy's summary: "pets: 9 copied to art/refs, 2 already there, 1 renamed, 1 missing".</summary>
    public static string CopySummary(string? category, string? one, int copied, int already, int renamed, int missing, string folder, int noName = 0, string mark = Star)
    {
        string head = one ?? category ?? AllFavorites;
        var parts = new List<string> { $"{Count(copied)} copied to {folder}" };
        if (already > 0)
        {
            parts.Add($"{Count(already)} already there");
        }

        if (renamed > 0)
        {
            parts.Add($"{Count(renamed)} renamed");
        }

        if (missing > 0)
        {
            parts.Add($"{Count(missing)} missing");
        }

        if (noName > 0)
        {
            parts.Add($"{Count(noName)} left out: every numbered name was taken");   // review #20, 2026-11-29: not "missing"
        }

        return $"{mark} {head}: {string.Join(", ", parts)}";
    }

    /// <summary>The splash copy's summary (gap review #12 P1).</summary>
    public static string SplashSummary(string? category, int added, int already, int notShown, int missing, bool replaces, bool robot)
    {
        var parts = new List<string> { $"{Count(added)} added to the splash images" };
        if (already > 0)
        {
            parts.Add($"{Count(already)} already there");
        }

        if (notShown > 0)
        {
            parts.Add($"{Count(notShown)} not a picture the splash shows");
        }

        if (missing > 0)
        {
            parts.Add($"{Count(missing)} missing or unread");
        }

        string line = $"{Star} {(category ?? AllFavorites)}: {string.Join(", ", parts)}";
        if (replaces)
        {
            line += "; they replace the built-in ones";
        }

        return robot && added > 0 ? line + " (the splash is the robot now: Welcome splash mode shows pictures)" : line;
    }

    public const string NeedsBrowser = "a collage needs a browser (Edge, Chrome or Brave), as render_collage does";

    public static string CollageMade(string? category, int put, int missing, int capped, string path, string mark = Star) =>
        $"{mark} {(category ?? AllFavorites)}: a collage of {Count(put)} on the line, saved as {path}"
        + (missing > 0 ? $"; {Count(missing)} missing" : "")
        + (capped > 0 ? $"; {Count(capped)} left out (a collage holds 48)" : "");

    public static string AlbumTail(int put, int missing, int cut, int unread = 0) =>
        $" ({Count(put)} {(put == 1 ? "picture" : "pictures")}"
        + (missing > 0 ? $", {Count(missing)} missing" : "")
        + (unread > 0 ? $", {Count(unread)} couldn't be read" : "")
        + (cut > 0 ? $", {Count(cut)} left out past 64 MB" : "") + ")";

    /// <summary>An album with no picture in it because none fit the 64 MB the converters take (review #26, 2026-11-29).</summary>
    public static string AlbumNoneFit(int cut) => cut == 1 ? "the picture is too large for an album" : $"none of the {Count(cut)} pictures fit an album's 64 MB";

    /// <summary>An album with no picture in it because none could be read or decoded (review #26).</summary>
    public static string AlbumNoneRead(int count) => count == 1 ? "the picture couldn't be read" : $"none of the {Count(count)} pictures could be read";

    /// <summary>A collage with nothing drawn (review #34, 2026-11-29): every picture skipped; the skips follow.</summary>
    public const string CollageNoneDrawn = "no picture could be drawn.";

    /// <summary>A collage's skip reason for a file not read (review #34, #100): gone, too large, offline, or refused.</summary>
    public const string SkipUnreadable = "couldn't be read";

    public static string PinnedHeading(string? category, string? note) =>
        $"[Pinned pictures: {(category ?? AllFavorites)}{(note is null ? "" : " — " + note)}. They come with every message of this conversation.]";

    public static string PinnedPictureLabel(string name, string? note) => note is null ? $"[{name}]" : $"[{name}: {note}]";

    public static string PinTooLarge(string? category, int pictures, string megabytes, int keep, int maxMegabytes) =>
        $"{(category ?? AllFavorites)} is too large to pin: {Count(pictures)} pictures, {megabytes}, over half of Model › Max images ({Count(keep)}) or Model › Max images size ({Count(maxMegabytes)})";

    public static string Pinned(string? category, int put, int missing, string? replaced) =>
        $"📌 {(category ?? AllFavorites)} pinned: {Count(put)} {(put == 1 ? "picture goes" : "pictures go")} with every message of this conversation"
        + (missing > 0 ? $" ({Count(missing)} missing)" : "")
        + (replaced is null ? "" : $"; {replaced} unpinned");

    public const string NothingPinned = "nothing is pinned";

    /// <summary>The page's Attach (G22): "4 of 12 attached: the page holds 4 pictures for a message".</summary>
    public static string PageAttached(int taken, int of) =>
        taken >= of ? $"{Star} {Count(taken)} attached" : $"{Star} {Count(taken)} of {Count(of)} attached: the page holds {Count(WebUi.WebUiSession.MaxHeldPerPage)} pictures for a message";

    /// <summary>The <c>/usage</c> Context tab's row for a pinned set (S3): <c>📌 pets · 12 pictures</c>.</summary>
    public static string UsagePinned(string? category, int count) => $"📌 {(category ?? AllFavorites)} · {Count(count)} {(count == 1 ? "picture" : "pictures")}";

    /// <summary>The session export's facts part for a pinned set (T4).</summary>
    public static string ExportPinned(string? category) => $"📌 {(category ?? AllFavorites)} pinned";

    public static string PinnedCount(string? category, int count) => $"{(category ?? AllFavorites)}, {Count(count)} {(count == 1 ? "picture" : "pictures")}";

    /// <summary>The lower rule's pin item: <c>📌 pets 12</c>, with "not sent" or "sent once" after it when so.</summary>
    public static string PinRule(string? category, int count, bool unseen, bool once) =>
        $"📌 {(category ?? "all")} {Count(count)}" + (unseen ? " not sent" : once ? " sent once" : "");

    /// <summary>📌's tail while an unpin waits for the reply's end (2026-11-30, the user's pick, as the loop's <c>· ending</c>). Pinned.</summary>
    public const string UnpinningTail = " · unpinning";

    public static string PinGone(string category) => $"📌 {category} is no longer a category; nothing pinned";

    /// <summary>A resumed pin while favorites.json can't be read (review #11, 2026-11-29): its name kept with the session, nothing sent.</summary>
    public static string PinUnrestored(string? category) =>
        $"📌 {(category ?? AllFavorites)} isn't pinned yet: the favorites couldn't be read (the session keeps the pin; resume it again once favorites.json reads)";

    /// <summary>A resumed pin none of whose pictures' folders can be reached (2026-12-24): the session keeps it, as a picture folder's. Pinned.</summary>
    public static string PinUnreachable(string? category) =>
        $"📌 {(category ?? AllFavorites)} isn't pinned yet: its pictures' folders can't be reached (the session keeps the pin; resume it again once they are back)";

    /// <summary>A resumed pin whose load Esc stopped (2026-12-20): the session keeps it. Pinned.</summary>
    public static string PinRestoreStopped(string label) =>
        $"📌 {label} isn't pinned yet: the load was stopped (the session keeps the pin; resume it again to load it)";

    public static string Unpinned(string? category) => $"📌 {(category ?? AllFavorites)} unpinned";

    public static string PinNotSent(string? category) => $"📌 {(category ?? AllFavorites)} isn't sent: this model can't see pictures";

    /// <summary>
    /// A pin that no longer fits (review #92, 2026-11-29: a picture limit lowered since it was taken): kept, not sent, said once, naming the
    /// limits it must be at most half of.
    /// </summary>
    public static string PinNotSentTooLarge(string? category, int keep, int megabytes) =>
        $"📌 {(category ?? AllFavorites)} isn't sent: it's over half of Model › Max images ({Limit(keep)}) or Model › Max images size ({Limit(megabytes)}) now";

    /// <summary>A pin refused before every picture was loaded (2026-12-19): past half of Model › Max images (MB) already, so its full size isn't known.</summary>
    public static string PinTooManyMegabytes(string? category, int maxMegabytes) =>
        $"{(category ?? AllFavorites)} is too large to pin: over half of Model › Max images size ({Count(maxMegabytes)})";

    /// <summary>The wait while a pin's pictures load (2026-12-19): hundreds take seconds.</summary>
    public const string Pinning = "Loading the pictures…";

    /// <summary>A pin refused before every picture was loaded (review #6, 2026-11-29): more than half of Model › Max images already.</summary>
    public static string PinTooManyPictures(string? category, int keep) =>
        $"{(category ?? AllFavorites)} is too large to pin: over half of Model › Max images ({Count(keep)}) pictures";

    public static string FoundMissing(int found, int still) =>
        $"{Count(found)} found and relinked; {Count(still)} still missing" + (still > 0 ? " (only favorites with a fingerprint can be found)" : "");

    public const string NoComfyInput = "no ComfyUI workflow here takes a picture (or ComfyUI › URL is empty)";

    /// <summary>
    /// Use as ComfyUI input on a picture whose path holds <c>"</c> (2026-12-06, review #33): the draft's <c>--image "…"</c> can't hold it. Pinned.
    /// </summary>
    public static string ComfyInputQuote(string name) => "can't use " + name + " as ComfyUI input: its path holds a \" (rename it first)";

    public static string ComfyPickTitle(string name) => $"{name}: which workflow?";

    public static string ComfyMoreImages(string workflow, int count) => $"{workflow} takes {Count(count)} pictures: add --image2{(count > 2 ? " and --image3" : "")} yourself";

    // ── The model's tools (phase 6) ──

    public const string PicturesToolDescription =
        "The user's favorite pictures, which they mark and sort into categories. action list: the favorites (or one category's), numbered, with their categories, notes and whether each is there; " +
        "action view: look at favorites by those numbers (or the set's first ones) — only those in the working directory, the images folder or the downloads folder; for any other, ask the user to /favorites attach it. Nothing opens on the user's screen.";

    public const string EditToolDescription =
        "Marks a picture the user's favorite (action add, with path; with category it is also tagged), or puts favorites into or takes them out of one of the user's existing categories " +
        "(action tag or untag, with numbers from favorite_pictures' list of every favorite). Never makes a category: the user does that in /favorites. Only when the user asks.";

    public const string CopyToolDescription =
        "Copies the user's favorite pictures (a category's, or chosen by number) into the working directory, or a folder in it, so other tools can use them; asks the user every time. " +
        "Never overwrites: a taken name gets -2, -3; the same file already there is skipped.";

    public static string BadAction(string action, string known) => $"Error: action must be one of {known}{(action.Length == 0 ? "" : $", not \"{action}\"")}";

    public const string ToolNoneYet = "The user has no favorite pictures yet.";

    public static string ToolNoSuchCategory(string category, IReadOnlyList<string> known) =>
        $"Error: \"{category}\" is not a category" + (known.Count == 0 ? "; the user has none" : "; the categories are: " + string.Join(", ", known));

    public static string ToolEmptyCategory(string category) => $"The category {category} is empty.";

    public static string ToolListHeading(string? category, int count, string? note) =>
        $"{(category ?? AllFavorites)}: {Count(count)} {(count == 1 ? "favorite" : "favorites")}" + (note is null ? "" : $" ({note})");

    public static string ToolListRow(int number, string name, IReadOnlyList<string> categories, string? note, string state) =>
        $"{Count(number)}. {name}" + (categories.Count > 0 ? " [" + string.Join(", ", categories) + "]" : "") + (note is null ? "" : " — " + note) + (state.Length == 0 ? "" : " (" + state + ")");

    /// <summary>The list cut short (review #71, 2026-11-29): where the next page starts.</summary>
    public static string ToolMoreListed(int more, int next) => $"… {Count(more)} more: list again with from={Count(next)}, or pass a category";

    /// <summary>A <c>from</c> past the set's end (review #71).</summary>
    public static string ToolFromPastEnd(int from, int count) => $"Error: from={Count(from)} is past the list's end ({Count(count)} favorites)";

    /// <summary>
    /// The <c>names</c> given with the numbers don't match the favorites at those numbers now (review #102, 2026-11-29): the list moved.
    /// </summary>
    public const string ToolListChanged = "Error: the favorites changed since your list; list again and use the new numbers";

    public const string ToolOk = "";

    public const string ToolMissing = "missing";

    public const string ToolOutOfReach = "out of reach: ask the user to /favorites attach it";

    public static string ToolViewCapped(int limit) => $"(at most {Count(limit)} pictures per call: call again for the rest)";

    /// <summary>The view cut short, naming the numbers left (review #72, 2026-11-29), at most twenty of them, the rest counted.</summary>
    public static string ToolViewCappedRest(int limit, IReadOnlyList<int> rest)
    {
        ArgumentNullException.ThrowIfNull(rest);
        const int named = 20;
        string list = string.Join(", ", rest.Take(named).Select(Count)) + (rest.Count > named ? $" and {Count(rest.Count - named)} more" : "");
        return $"(at most {Count(limit)} pictures per call; not shown yet: {list}: call again with those numbers)";
    }

    public static string ToolViewMissing(int number, string name) => $"{Count(number)}. {name}: the file is missing";

    public static string ToolViewOutOfReach(int number, string name) => $"{Count(number)}. {name}: out of reach; ask the user to /favorites attach it";

    public static string ToolViewLine(int number, string line, string? note) => $"{Count(number)}. {line}" + (note is null ? "" : " — " + note);

    public static string ToolBadNumbers(string raw) => $"Error: numbers must be whole numbers from the list, not {raw}";

    public static string ToolNumberOutOfRange(int number, int count) => $"Error: {Count(number)} is not in the list (1 to {Count(count)})";

    public static string ToolNewCategoryRefused(string category, IReadOnlyList<string> known) =>
        $"Error: \"{category}\" is not one of the user's categories; only the user makes categories, in /favorites" + (known.Count == 0 ? "" : ". The categories are: " + string.Join(", ", known));

    public const string ToolTagNeedsCategory = "Error: tag and untag need a category";

    public const string ToolTagNeedsNumbers = "Error: tag and untag need numbers from favorite_pictures' list of every favorite";

    public const string ToolAddNeedsPath = "Error: add needs the picture's path";

    public static string ToolNotAPicture(string path) => $"Error: {path} is not a picture file";

    public static string ToolTemporary(string name) => $"Error: {name} is only a temporary copy; the user has to save it first";

    public static string ToolAdded(string name, string? category) => $"{Star} {name} is a favorite now" + (category is null ? "" : $", in {category}");

    public static string ToolAlready(string name, string? category) => $"{Star} {name} was a favorite already" + (category is null ? "" : $" (already in {category})");

    /// <summary>A tag or untag stopped by a refusal after some changed (review #7, 2026-11-29): what changed, then why it stopped.</summary>
    public static string ToolTaggedThenRefused(string tagged, string refusal) => $"{tagged}; then it stopped: {refusal}";

    public static string ToolTagged(string category, int changed, int already, bool on) =>
        $"{Star} {Count(changed)} {(on ? "put into" : "taken out of")} {category}" + (already > 0 ? $", {Count(already)} {(on ? "already in it" : "weren't in it")}" : "");

    /// <summary>
    /// The pane's question before it copies a set (2026-12-19, the user's ask): <c>Copy 10 favorites from astronomy into ~\…\files?</c>, no
    /// category on All.
    /// </summary>
    public static string CopySetQuestion(string? category, int count, string folder) => CopyWhat(category, count) + $" into {folder}?";

    /// <summary>Its caption.</summary>
    public const string CopySetNote = "A file already there is never overwritten.";

    /// <summary>A yes given under a reply whose copy isn't made: the working folder changed before it could run (2026-12-19).</summary>
    public static string CopyFolderChanged(string folder) => $"not copied: the working folder is no longer {folder}";

    private static string CopyWhat(string? category, int count) =>
        $"Copy {Count(count)} {(count == 1 ? "favorite" : "favorites")}" + (category is null ? "" : $" from {category}");

    public static string CopyQuestion(string category, int count, string folder, int outOfReach) =>
        CopyWhat(category, count) + $" into {folder}?" + (outOfReach > 0 ? $" {Count(outOfReach)} {(outOfReach == 1 ? "is" : "are")} outside the model's reach until copied." : "");

    public const string CopyNotAsked = "Error: the copy needs the user's yes, and nobody could be asked.";

    public const string CopyDeclined = "The user said no to the copy.";

    private static string Count(int n) => n.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// The size check (the plan's Size check): "pets: 12 pictures, 9.8 MB after fitting; all fit the picture limits (20, 24 MB)", or "… 4 older
    /// pictures will be taken out of later requests". The limits named by their menu names.
    /// </summary>
    public static string FitNote(string? category, int pictures, string megabytes, int takenOut, int keep, int maxMegabytes, int pinned = 0)
    {
        string head = $"{(category ?? AllFavorites)}: {(pictures == 1 ? "1 picture" : Count(pictures) + " pictures")}, {megabytes} after fitting; ";
        string limits = $"{App.SettingsMenu.QualifiedName(App.SettingsField.LlmPictureKeep)} {Limit(keep)}, {App.SettingsMenu.QualifiedName(App.SettingsField.LlmPictureMegabytes)} {Limit(maxMegabytes)}"
            + (pinned > 0 ? FitPinShare(pinned) : "");
        return takenOut == 0
            ? head + $"all fit the picture limits ({limits})"
            : head + $"{(takenOut == 1 ? "1 older picture" : Count(takenOut) + " older pictures")} will be taken out of later requests ({limits})";
    }

    private static string Limit(int n) => n <= 0 ? "no limit" : Count(n);

    /// <summary>The size check's clause with a pin held (review #80, 2026-11-29): the pinned set's share of the limits named before it.</summary>
    public static string FitPinShare(int pictures) => $"; the pinned set takes {(pictures == 1 ? "1" : Count(pictures))} of them";

    // ── The store's refusals ──

    /// <summary>A refusal in words; null for an outcome that is no refusal.</summary>
    public static string? Refusal(FavoriteOutcome outcome, string name) => outcome switch
    {
        FavoriteOutcome.NotFound => $"{name} is not a favorite",
        FavoriteOutcome.CategoryNotFound => CategoryGone(name),
        FavoriteOutcome.BadName => BadNameError,
        FavoriteOutcome.ReservedName => ReservedName(name),
        FavoriteOutcome.Duplicate => $"There is a category named {name} already",
        FavoriteOutcome.TooMany => string.Create(CultureInfo.InvariantCulture, $"The favorites hold {PictureFavorites.MaxFavorites:N0} pictures already: remove some first"),
        FavoriteOutcome.TooManyCategories => string.Create(CultureInfo.InvariantCulture, $"There are {PictureFavorites.MaxCategories} categories already: delete one first"),
        FavoriteOutcome.NotAPicture => $"{name} is not a picture the app reads",
        FavoriteOutcome.Missing => $"{name} is not there",
        FavoriteOutcome.Newer => NewerError,
        FavoriteOutcome.Broken => BrokenError,
        FavoriteOutcome.Failed => FailedError,
        _ => null,
    };

    public static readonly string BadNameError = string.Create(CultureInfo.InvariantCulture, $"A category name is 1 to {PictureFavorites.MaxCategoryName} characters, with no control characters, /, \\ or \"");

    public static string ReservedName(string name) => $"{name} is a word /favorites keeps (all, last, categories): pick another name";

    public const string NewerError = "favorites.json is from a newer NeonSidekick: the favorites can't be changed here";

    public const string FailedError = "Could not save the favorites (the log says why)";

    /// <summary>A change refused while favorites.json is broken (2026-11-29, review #59): the file is left alone, never written over.</summary>
    public const string BrokenError = "favorites.json can't be read (a hand edit?): fix it or move it away; until then the favorites can't be changed";
}

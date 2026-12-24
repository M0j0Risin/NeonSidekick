using System.Globalization;
using NeonSidekick.UI;

namespace NeonSidekick.Favorites;

/// <summary>What a <c>/favorites</c> line asks for (<see cref="FavoritesCommand.Parse"/>).</summary>
public enum FavoritesVerb
{
    /// <summary>The line is wrong: <see cref="FavoritesCommandLine.Error"/> says why.</summary>
    Unknown,

    /// <summary>The pane (printed without one).</summary>
    Pane,

    /// <summary>The set printed, numbered.</summary>
    List,

    /// <summary>The Categories page.</summary>
    Categories,

    /// <summary>A picture marked: <see cref="FavoritesCommandLine.Path"/> (null: the strip's highlighted one, else the newest), tagged <see cref="FavoritesCommandLine.Category"/>.</summary>
    Add,

    /// <summary>The set on the input line as pictures, with its notes.</summary>
    Attach,

    /// <summary>The set in the picture viewer.</summary>
    View,

    /// <summary>The set in the thumbnail browser.</summary>
    Thumbs,

    /// <summary>The set in the viewer, its slide show running.</summary>
    Show,

    /// <summary>One captioned picture of the set, attached.</summary>
    Collage,

    /// <summary>The set pinned to the conversation.</summary>
    Pin,

    /// <summary>The pin dropped.</summary>
    Unpin,

    /// <summary>The set copied into the working folder (<see cref="FavoritesCommandLine.Folder"/>, the root by default).</summary>
    Copy,

    /// <summary>The set as a PDF or Word album (<see cref="FavoritesCommandLine.Album"/>).</summary>
    Album,

    /// <summary>The set copied into the profile's splash pictures.</summary>
    Splash,

    /// <summary>One picture of the set at random, attached.</summary>
    Random,

    /// <summary>A set's pictures unmarked after a yes (2026-11-29, the user's ask): a category's, or every favorite for null.</summary>
    Clear,
}

/// <summary>An album's kind (<c>/favorites album pdf|docx</c>).</summary>
public enum FavoritesAlbum
{
    Pdf,
    Docx,
}

/// <summary>
/// A parsed <c>/favorites</c> line: the verb, the category (null: every favorite), a path or <c>last</c> for <c>add</c>, a folder for <c>copy</c>,
/// the album's kind, or the error to show.
/// </summary>
public sealed record FavoritesCommandLine(FavoritesVerb Verb, string? Category = null, string? Path = null, string? Folder = null, FavoritesAlbum Album = FavoritesAlbum.Pdf, bool Last = false, string? Error = null);

/// <summary>
/// <c>/favorites</c>' words (2026-11-29, the picture favorites plan's forms table; gap review #2 R2, #15 M1), pure. No category means every favorite,
/// and <c>all</c> says so too. A one-argument form takes the whole rest as the category's name, spaces and all; <c>add</c> and <c>copy</c> take
/// two, so a name or path with a space is quoted there (<see cref="CustomCommands.CustomCommandTemplate.SplitWords"/>).
/// </summary>
public static class FavoritesCommand
{
    public const string Word = "/favorites";

    public const string ListWord = "list";
    public const string CategoriesWord = "categories";
    public const string AddWord = "add";
    public const string AttachWord = "attach";
    public const string ViewWord = "view";
    public const string ThumbsWord = "thumbs";
    public const string ShowWord = "show";
    public const string CollageWord = "collage";
    public const string PinWord = "pin";
    public const string UnpinWord = "unpin";

    /// <summary>The whole line 📌's double-click runs (2026-11-30, the user's ask). Pinned.</summary>
    public const string UnpinLine = Word + " " + UnpinWord;
    public const string CopyWord = "copy";
    public const string AlbumWord = "album";
    public const string SplashWord = "splash";
    public const string RandomWord = "random";
    public const string ClearWord = "clear";   // 2026-11-29, the user's ask

    /// <summary>The word for every favorite, accepted where a category goes.</summary>
    public const string AllWord = "all";

    /// <summary><c>add</c>'s word for the transcript's newest picture with a lasting file.</summary>
    public const string LastWord = "last";

    public const string PdfWord = "pdf";
    public const string DocxWord = "docx";

    /// <summary>The most rows <c>/favorites list</c> and the model's list print (gap review #15 M2); the rest are counted.</summary>
    public const int MaxListed = 100;

    /// <summary>The forms the page runs (review #81, 2026-11-29): its completion offers only these.</summary>
    public static readonly IReadOnlyList<string> PageWords = [ListWord, AttachWord, RandomWord, ClearWord];

    /// <summary>The words in the order the completion offers them, with their notes.</summary>
    public static readonly IReadOnlyList<(string Word, string Note)> Words =
    [
        (AttachWord, FavoritesText.NoteAttach),
        (ListWord, FavoritesText.NoteList),
        (AddWord, FavoritesText.NoteAdd),
        (ViewWord, FavoritesText.NoteView),
        (ThumbsWord, FavoritesText.NoteThumbs),
        (ShowWord, FavoritesText.NoteShow),
        (CategoriesWord, FavoritesText.NoteCategories),
        (CollageWord, FavoritesText.NoteCollage),
        (PinWord, FavoritesText.NotePin),
        (UnpinWord, FavoritesText.NoteUnpin),
        (CopyWord, FavoritesText.NoteCopy),
        (AlbumWord, FavoritesText.NoteAlbum),
        (SplashWord, FavoritesText.NoteSplash),
        (RandomWord, FavoritesText.NoteRandom),
        (ClearWord, FavoritesText.NoteClear),
    ];

    public static FavoritesCommandLine Parse(string? args)
    {
        string text = (args ?? "").Trim();
        if (text.Length == 0)
        {
            return new FavoritesCommandLine(FavoritesVerb.Pane);
        }

        int gap = 0;
        while (gap < text.Length && !char.IsWhiteSpace(text[gap]))
        {
            gap++;
        }

        string first = text[..gap].ToLowerInvariant();
        string rest = text[gap..].Trim();
        switch (first)
        {
            case ListWord:
                return new FavoritesCommandLine(FavoritesVerb.List, CategoryOf(rest));
            case CategoriesWord when rest.Length == 0:
                return new FavoritesCommandLine(FavoritesVerb.Categories);
            case UnpinWord when rest.Length == 0:
                return new FavoritesCommandLine(FavoritesVerb.Unpin);
            case PinWord when rest.Length == 0:
                return Error(FavoritesText.PinNeedsCategory);
            case ClearWord when rest.Length == 0:
                // A bare clear names nothing (2026-11-29, the user's pick): clearing everything takes the word all.
                return Error(FavoritesText.ClearNeedsTarget);
            case ClearWord:
                return new FavoritesCommandLine(FavoritesVerb.Clear, CategoryOf(rest));
            case PinWord:
                return new FavoritesCommandLine(FavoritesVerb.Pin, CategoryOf(rest));
            case AttachWord:
                return new FavoritesCommandLine(FavoritesVerb.Attach, CategoryOf(rest));
            case ViewWord:
                return new FavoritesCommandLine(FavoritesVerb.View, CategoryOf(rest));
            case ThumbsWord:
                return new FavoritesCommandLine(FavoritesVerb.Thumbs, CategoryOf(rest));
            case ShowWord:
                return new FavoritesCommandLine(FavoritesVerb.Show, CategoryOf(rest));
            case CollageWord:
                return new FavoritesCommandLine(FavoritesVerb.Collage, CategoryOf(rest));
            case SplashWord:
                return new FavoritesCommandLine(FavoritesVerb.Splash, CategoryOf(rest));
            case RandomWord:
                return new FavoritesCommandLine(FavoritesVerb.Random, CategoryOf(rest));
            case AddWord:
                return ParseAdd(rest);
            case CopyWord:
                return ParseCopy(rest);
            case AlbumWord:
                return ParseAlbum(rest);
            default:
                return Error(FavoritesText.Usage);
        }
    }

    // add [<path>|last] [<category>]: a lone word is a path when it names a picture (a dot and an extension), else a category; quotes group.
    private static FavoritesCommandLine ParseAdd(string rest)
    {
        var words = CustomCommands.CustomCommandTemplate.SplitWords(rest);
        if (words.Count > 2)
        {
            return Error(FavoritesText.AddUsage);
        }

        string? target = words.Count > 0 ? words[0] : null;
        string? category = words.Count > 1 ? words[1] : null;
        if (words.Count == 1 && !LooksLikePath(words[0]) && !string.Equals(words[0], LastWord, StringComparison.OrdinalIgnoreCase))
        {
            target = null;
            category = words[0];
        }

        bool last = target is not null && string.Equals(target, LastWord, StringComparison.OrdinalIgnoreCase);
        return new FavoritesCommandLine(FavoritesVerb.Add, category is null ? null : CategoryOf(category), last ? null : target, Last: last);
    }

    // copy [<category>] [<folder>]: one word is a folder when it looks like one (a separator, or . or ..), else a category.
    private static FavoritesCommandLine ParseCopy(string rest)
    {
        var words = CustomCommands.CustomCommandTemplate.SplitWords(rest);
        if (words.Count > 2)
        {
            return Error(FavoritesText.CopyUsage);
        }

        if (words.Count == 1 && LooksLikeFolder(words[0]))
        {
            return new FavoritesCommandLine(FavoritesVerb.Copy, Folder: words[0]);
        }

        return new FavoritesCommandLine(FavoritesVerb.Copy, words.Count > 0 ? CategoryOf(words[0]) : null, Folder: words.Count > 1 ? words[1] : null);
    }

    // album pdf|docx [<category>]: the kind first, then the rest whole as the category.
    private static FavoritesCommandLine ParseAlbum(string rest)
    {
        int gap = 0;
        while (gap < rest.Length && !char.IsWhiteSpace(rest[gap]))
        {
            gap++;
        }

        string kind = rest[..gap].ToLowerInvariant();
        string category = rest[gap..].Trim();
        return kind switch
        {
            PdfWord => new FavoritesCommandLine(FavoritesVerb.Album, CategoryOf(category), Album: FavoritesAlbum.Pdf),
            DocxWord => new FavoritesCommandLine(FavoritesVerb.Album, CategoryOf(category), Album: FavoritesAlbum.Docx),
            _ => Error(FavoritesText.AlbumUsage),
        };
    }

    /// <summary>A typed category: null for none or <c>all</c>, the quotes taken off.</summary>
    public static string? CategoryOf(string? text)
    {
        string name = (text ?? "").Trim();
        if (name.Length >= 2 && name[0] == '"' && name[^1] == '"')
        {
            name = name[1..^1].Trim();
        }

        return name.Length == 0 || string.Equals(name, AllWord, StringComparison.OrdinalIgnoreCase) ? null : name;
    }

    private static bool LooksLikePath(string word) =>
        word.IndexOfAny(['/', '\\']) >= 0 || (System.IO.Path.HasExtension(word) && Files.ImageFile.IsImagePath(word));

    private static bool LooksLikeFolder(string word) =>
        word is "." or ".." || word.IndexOfAny(['/', '\\']) >= 0;

    private static FavoritesCommandLine Error(string error) => new(FavoritesVerb.Unknown, Error: error);

    /// <summary>
    /// The input line's list after <c>/favorites </c>: the words while the first is typed, then the categories (quoted when they hold a space)
    /// after a word that takes one. <paramref name="categories"/> is asked only then. Pure.
    /// </summary>
    public static IReadOnlyList<CompletionItem> Complete(string argText, Func<IReadOnlyList<string>> categories, IReadOnlyList<string>? only = null, Func<string, IReadOnlyList<string>>? folders = null)
    {
        ArgumentNullException.ThrowIfNull(argText);
        ArgumentNullException.ThrowIfNull(categories);
        int space = argText.IndexOf(' ', StringComparison.Ordinal);
        if (space < 0)
        {
            return MentionCompleter.Matches(Words.Where(w => only is null || only.Contains(w.Word)).Select(w => new CompletionItem(w.Word, w.Note)).ToList(), argText);
        }

        string word = argText[..space].ToLowerInvariant();
        if (only is not null && !only.Contains(word))
        {
            return [];   // a form the caller doesn't run (the page's, #81)
        }

        string head = argText[..(space + 1)];
        if (word == AlbumWord)
        {
            string after = argText[(space + 1)..];
            int second = after.IndexOf(' ', StringComparison.Ordinal);
            if (second < 0)
            {
                return MentionCompleter.Matches([new(head + PdfWord, FavoritesText.NotePdf), new(head + DocxWord, FavoritesText.NoteDocx)], argText);
            }

            head = argText[..(space + 1 + second + 1)];
        }
        else if (word is not (ListWord or AttachWord or ViewWord or ThumbsWord or ShowWord or CollageWord or PinWord or SplashWord or RandomWord or CopyWord or AddWord or ClearWord))
        {
            return [];
        }

        if (word == AddWord)
        {
            // Review #55 (2026-11-29): the first word may be quoted and hold spaces (a category with a space, or a path), and the second word,
            // after a path, is a category: both are offered the categories.
            string after = argText[(space + 1)..];
            int end = FirstWordEnd(after);
            if (end < 0)
            {
                var items = new List<CompletionItem>();
                if (!after.StartsWith('"'))
                {
                    items.Add(new(head + LastWord, FavoritesText.NoteLast));
                }

                items.AddRange(categories().Select(c => new CompletionItem(head + Quoted(c), FavoritesText.NoteTagHighlighted)));
                return MentionCompleter.Matches(items, argText);
            }

            string second = after[(end + 1)..];
            if (FirstWordEnd(second) >= 0)
            {
                return [];   // a third word: add takes two
            }

            string head2 = argText[..(space + 1 + end + 1)];
            return MentionCompleter.Matches(categories().Select(c => new CompletionItem(head2 + Quoted(c), FavoritesText.NoteCategory)).ToList(), argText);
        }

        // copy <category> then the working folder's folders (2026-12-23, the completion review's #30: "into the working folder").
        if (word == CopyWord && folders is not null)
        {
            string after = argText[(space + 1)..];
            int end = FirstWordEnd(after);
            if (end >= 0)
            {
                string folderHead = argText[..(space + 1 + end + 1)];
                string typed = after[(end + 1)..];
                return FirstWordEnd(typed) >= 0 ? []
                    : CompletionWord.Narrow(folderHead, typed, folders(typed.Trim('"')).Select(f => new CompletionItem(CompletionWord.Quoted(f), FavoritesText.NoteFolder)));
            }
        }

        // Review #57 (2026-11-29): pin takes all too (Parse has always read "pin all" as every favorite).
        return MentionCompleter.Matches([new CompletionItem(head + AllWord, FavoritesText.NoteAll), .. categories().Select(c => new CompletionItem(head + Quoted(c), FavoritesText.NoteCategory))], argText);
    }

    // Where a typed word ends: the index of the space after it, or -1 while it is still being typed (a quoted word runs to its closing quote).
    private static int FirstWordEnd(string text)
    {
        if (text.StartsWith('"'))
        {
            int close = text.IndexOf('"', 1);
            return close < 0 || close + 1 >= text.Length ? -1 : text[close + 1] == ' ' ? close + 1 : -1;
        }

        return text.IndexOf(' ', StringComparison.Ordinal);
    }

    /// <summary>
    /// <c>/favorites categories</c> printed (review #36, 2026-11-29: with the pane off it printed the favorites): a heading, then a row per
    /// category in the user's order (name, count, note), or the none-yet line.
    /// </summary>
    public static IReadOnlyList<string> PrintedCategories(FavoritesSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.Categories.Count == 0)
        {
            return [FavoritesText.NoCategoriesYet];
        }

        var lines = new List<string> { FavoritesText.CategoriesHeading(snapshot.Categories.Count) };
        lines.AddRange(snapshot.Categories.Select(c => "  " + FavoritesText.CategoryRow(c.Name, snapshot.Set(c.Name)?.Count ?? 0, c.Note)));
        return lines;
    }

    /// <summary>A category as typed: quoted when it holds a space (gap review #2 R2).</summary>
    public static string Quoted(string name) => name.Contains(' ', StringComparison.Ordinal) ? "\"" + name + "\"" : name;

    /// <summary>One favorite of the set at random (gap review #18 J1: the caller's <paramref name="random"/>, so tests can seed it); null for none.</summary>
    public static FavoriteItem? Pick(IReadOnlyList<FavoriteItem> set, Random random)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(random);
        return set.Count == 0 ? null : set[random.Next(set.Count)];
    }

    /// <summary>
    /// The set as printed lines: its heading and count, then a numbered row each (name, categories, note, missing), at most
    /// <see cref="MaxListed"/>, the rest counted. Null category: every favorite. An unknown category says so.
    /// </summary>
    public static IReadOnlyList<string> Printed(FavoritesSnapshot snapshot, string? category, Func<string, bool>? exists = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        exists ??= File.Exists;
        if (snapshot.Set(category) is not { } set)
        {
            return ["Error: " + FavoritesText.NoSuchCategory(category!, snapshot.Categories.Select(c => c.Name).ToList())];
        }

        if (set.Count == 0)
        {
            return [category is null ? FavoritesText.NoneYet : FavoritesText.EmptyCategory(snapshot.Category(category)!.Name)];
        }

        var lines = new List<string> { FavoritesText.ListHeading(category is null ? null : snapshot.Category(category)!.Name, set.Count) };
        if (category is not null && snapshot.Category(category)?.Note is { } note)
        {
            lines.Add("  " + note);
        }

        int width = set.Count.ToString(CultureInfo.InvariantCulture).Length;
        for (int i = 0; i < Math.Min(set.Count, MaxListed); i++)
        {
            lines.Add(FavoritesText.ListRow(i + 1, width, set[i], snapshot.CategoriesOf(set[i].FullPath), exists(set[i].FullPath)));
        }

        if (set.Count > MaxListed)
        {
            lines.Add(FavoritesText.MoreListed(set.Count - MaxListed));
        }

        return lines;
    }

    /// <summary>
    /// A <c>/favorites</c> line headless (gap review G8, G29): the bare word and <c>list</c> print; every other form is an <c>[error]</c> naming
    /// the screen, so none reaches the model as a message. The lines to print, an error's led by <c>Error: </c>.
    /// </summary>
    public static IReadOnlyList<string> Headless(FavoritesSnapshot snapshot, string? args)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var line = Parse(args);
        if (line.Error is { } error)
        {
            return ["Error: " + error];
        }

        return line.Verb is FavoritesVerb.Pane or FavoritesVerb.List
            ? Printed(snapshot, line.Category)
            : ["Error: " + FavoritesText.NeedsScreen];
    }
}

using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using NeonSidekick.Diagnostics;
using NeonSidekick.Files;

namespace NeonSidekick.Favorites;

/// <summary>
/// One favorite picture (2026-11-29, the picture favorites plan): a reference to a file, never a copy. <see cref="Path"/> is full, or relative
/// to the profile folder with forward slashes when <see cref="Base"/> is <see cref="PictureFavorites.ProfileBase"/> (so a profile rename keeps
/// it). <see cref="Categories"/> are names as <see cref="FavoriteCategory.Name"/> spells them; <see cref="Size"/> and <see cref="Fingerprint"/>
/// (SHA-256, lowercase hex) are filled off the window threads (<see cref="PictureFavorites.FillFingerprints"/>) and find a moved file again.
/// </summary>
public sealed record PictureFavorite(string Id, string Path, IReadOnlyList<string> Categories, DateTimeOffset Added)
{
    public string? Base { get; init; }

    public string? Note { get; init; }

    public long? Size { get; init; }

    public string? Fingerprint { get; init; }
}

/// <summary>A category (2026-11-29): its name, its note, and its pictures' order (favorite ids; one tagged later goes last).</summary>
public sealed record FavoriteCategory(string Name)
{
    public string? Note { get; init; }

    public IReadOnlyList<string> Order { get; init; } = [];
}

/// <summary>The profile's <c>favorites.json</c>: a version, the categories in the user's order, the favorites by date added.</summary>
public sealed class PictureFavoritesFile
{
    public int Version { get; set; } = PictureFavorites.Version;

    public List<FavoriteCategory> Categories { get; set; } = [];

    public List<PictureFavorite> Favorites { get; set; } = [];
}

/// <summary>What a change of the favorites did.</summary>
public enum FavoriteOutcome
{
    /// <summary>Done.</summary>
    Done,

    /// <summary>Nothing needed writing (a mark already there, a note it had).</summary>
    Unchanged,

    /// <summary>No favorite has that id or path.</summary>
    NotFound,

    /// <summary>No category has that name (a menu row whose category went since it opened: never made again here).</summary>
    CategoryNotFound,

    /// <summary>A category name that is blank, too long or holds a control character.</summary>
    BadName,

    /// <summary>A category name the commands keep (<see cref="PictureFavorites.ReservedNames"/>).</summary>
    ReservedName,

    /// <summary>A category of that name (any case) is there already.</summary>
    Duplicate,

    /// <summary>The list holds <see cref="PictureFavorites.MaxFavorites"/> favorites already.</summary>
    TooMany,

    /// <summary>The list holds <see cref="PictureFavorites.MaxCategories"/> categories already.</summary>
    TooManyCategories,

    /// <summary>The file is not a picture the app reads (<see cref="ImageFile.IsImagePath"/>).</summary>
    NotAPicture,

    /// <summary>The file is not there.</summary>
    Missing,

    /// <summary>The file is from a newer NeonSidekick: left alone, nothing written.</summary>
    Newer,

    /// <summary>The file isn't valid (a hand edit?): left alone, nothing written until it is fixed or moved away (2026-11-29, review #59).</summary>
    Broken,

    /// <summary>The file could not be read or written (logged); nothing changed.</summary>
    Failed,
}

/// <summary>
/// The profile's favorite pictures and their categories (2026-11-29, the picture favorites plan), in <see cref="FileName"/> under the profile's
/// <c>configs</c>: <see cref="SavedPrompts"/>' shape (read on each change under one static lock, a temp file moved over the old one, a broken
/// file or a newer version's left alone and refusing writes, a failure logged and reported, never thrown). Reads for
/// the windows and the page go through <see cref="Snapshot"/>, cached by the file's stamp (<see cref="Computers.ConfigCache"/>) and dropped
/// by every save, so a window's thread can ask "is this a favorite?" on each paint. <see cref="Changed"/> is raised after each save, outside
/// the lock. A hand edit is seen at the next read (the stamp), not at once.
/// <para>A favorite is matched by its full path, case-blind unless the folder is case-sensitive (<see cref="CaseRule"/>), and is stored as the
/// disk spells it. A category is matched by name, case-blind; renaming retags every favorite in the one save.</para>
/// </summary>
public sealed class PictureFavorites
{
    public const string FileName = "favorites.json";

    /// <summary>The file's version; a higher one is a newer NeonSidekick's and is left alone.</summary>
    public const int Version = 1;

    /// <summary>The most favorites kept.</summary>
    public const int MaxFavorites = 5000;

    /// <summary>The most categories kept.</summary>
    public const int MaxCategories = 100;

    /// <summary>The longest category name.</summary>
    public const int MaxCategoryName = 40;

    /// <summary>The longest note, on a favorite or a category (a longer one is cut; line breaks become spaces).</summary>
    public const int MaxNote = 200;

    /// <summary><see cref="PictureFavorite.Base"/>'s word for a path under the profile folder.</summary>
    public const string ProfileBase = "profile";

    /// <summary>Names the commands keep for themselves (<c>/favorites attach all</c>, <c>add last</c>, <c>categories</c>), refused for a category.</summary>
    public static readonly IReadOnlyList<string> ReservedNames = ["all", "last", "categories"];

    private const string Category = "Favorites";

    private static readonly Lock s_gate = new();

    private readonly TimeProvider _time;

    /// <summary>Raised after every save with the file's path, outside the lock (the windows repaint, the page republishes).</summary>
    public static event Action<string>? Changed;

    /// <param name="profileDirectory">The profile's directory; the file is <see cref="FileName"/> under its <c>configs</c>.</param>
    public PictureFavorites(string profileDirectory, TimeProvider? time = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(profileDirectory);
        ProfileDirectory = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(profileDirectory));
        FilePath = Settings.Profiles.ConfigPath(ProfileDirectory, FileName);
        _time = time ?? TimeProvider.System;
    }

    /// <summary>The profile folder paths are kept relative to; the screen makes a new store when it moves.</summary>
    public string ProfileDirectory { get; }

    public string FilePath { get; }

    /// <summary>The favorites as of the file's stamp, cached (safe from any thread).</summary>
    public FavoritesSnapshot Snapshot() => Snapshot(ProfileDirectory);

    /// <summary>The snapshot of the store under <paramref name="profileDirectory"/>, for the window hooks that hold only the path.</summary>
    public static FavoritesSnapshot Snapshot(string profileDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(profileDirectory);
        string directory = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(profileDirectory));
        string path = Settings.Profiles.ConfigPath(directory, FileName);
        var snapshot = Computers.ConfigCache.Get("favorites", path, () =>
        {
            // Read under the lock, built after it (2026-11-29, review #93): each item's key may probe a folder's case rule, and a slow first
            // probe must not hold up a window's F or the page's mark.
            Loaded loaded;
            lock (s_gate)
            {
                loaded = Load(path, directory);
            }

            return new FavoritesSnapshot(directory, loaded.File, writable: loaded.State == FileState.Ok, sure: loaded.State == FileState.Ok)
            {
                Unreadable = loaded.State == FileState.Unreadable,
            };
        });

        // An unreadable file (locked by a sync tool, a passing share error) isn't cached (review #58): the next read tries again, where a
        // broken or newer file stays as it is until its stamp moves.
        if (snapshot.Unreadable)
        {
            Computers.ConfigCache.Invalidate(path);
        }

        return snapshot;
    }

    // ── Marks ────────────────────────────────────────────────────────────

    /// <summary>
    /// The picture at <paramref name="fullPath"/> marked, or unmarked when it is one (the windows' F, the menu's ★ row, the page's ☆).
    /// <paramref name="favorite"/> says what it is after.
    /// </summary>
    public FavoriteOutcome Toggle(string fullPath, out bool favorite)
    {
        favorite = false;
        bool now = false;
        var outcome = Change(file =>
        {
            int at = IndexOf(file, fullPath);
            if (at >= 0)
            {
                RemoveAt(file, at);
                return FavoriteOutcome.Done;
            }

            var added = Added(file, fullPath, null, out var refused);
            now = added is not null;
            return refused ?? FavoriteOutcome.Done;
        });
        favorite = now;
        return outcome;
    }

    /// <summary>
    /// The picture marked, tagged <paramref name="category"/> when given (an existing category only). A favorite already keeps its place
    /// and gains the tag (<see cref="FavoriteOutcome.Unchanged"/> when it had it).
    /// </summary>
    public FavoriteOutcome Add(string fullPath, string? category, out PictureFavorite? favorite)
    {
        PictureFavorite? made = null;
        var outcome = Change(file =>
        {
            string? name = null;
            if (category is not null && (name = FindCategory(file, category)?.Name) is null)
            {
                return FavoriteOutcome.CategoryNotFound;
            }

            int at = IndexOf(file, fullPath);
            if (at >= 0)
            {
                made = file.Favorites[at];
                if (name is null || HasTag(made, name))
                {
                    return FavoriteOutcome.Unchanged;
                }

                made = Tagged(file, at, name, on: true);
                return FavoriteOutcome.Done;
            }

            made = Added(file, fullPath, name, out var refused);
            return refused ?? FavoriteOutcome.Done;
        });
        favorite = made;
        return outcome;
    }

    /// <summary>The favorite <paramref name="id"/> unmarked (the file stays).</summary>
    public FavoriteOutcome Remove(string id) => Change(file =>
    {
        int at = file.Favorites.FindIndex(f => f.Id == id);
        if (at < 0)
        {
            return FavoriteOutcome.NotFound;
        }

        RemoveAt(file, at);
        return FavoriteOutcome.Done;
    });

    /// <summary>
    /// <paramref name="category"/> on or off the picture at <paramref name="fullPath"/> (the menu's rows, the page's checklist): on marks it a
    /// favorite first; off leaves it one. A category gone since the menu opened is <see cref="FavoriteOutcome.CategoryNotFound"/>, never made.
    /// </summary>
    public FavoriteOutcome SetCategory(string fullPath, string category, bool on) => Change(file =>
    {
        if (FindCategory(file, category) is not { } found)
        {
            return FavoriteOutcome.CategoryNotFound;
        }

        int at = IndexOf(file, fullPath);
        if (at < 0)
        {
            if (!on)
            {
                return FavoriteOutcome.Unchanged;
            }

            return Added(file, fullPath, found.Name, out var refused) is null ? refused!.Value : FavoriteOutcome.Done;
        }

        if (HasTag(file.Favorites[at], found.Name) == on)
        {
            return FavoriteOutcome.Unchanged;
        }

        Tagged(file, at, found.Name, on);
        return FavoriteOutcome.Done;
    });

    /// <summary>The favorite <paramref name="id"/>'s categories set to <paramref name="categories"/> (the pane's checkbox page), unknown names dropped.</summary>
    public FavoriteOutcome SetCategories(string id, IReadOnlyCollection<string> categories) => Change(file =>
    {
        int at = file.Favorites.FindIndex(f => f.Id == id);
        if (at < 0)
        {
            return FavoriteOutcome.NotFound;
        }

        var wanted = file.Categories.Where(c => categories.Contains(c.Name, StringComparer.OrdinalIgnoreCase)).Select(c => c.Name).ToList();
        var favorite = file.Favorites[at];
        if (wanted.Count == favorite.Categories.Count && wanted.All(w => HasTag(favorite, w)))
        {
            return FavoriteOutcome.Unchanged;
        }

        foreach (var c in file.Categories.Select(c => c.Name).ToList())
        {
            bool on = wanted.Contains(c, StringComparer.Ordinal);
            if (HasTag(file.Favorites[at], c) != on)
            {
                Tagged(file, at, c, on);
            }
        }

        return FavoriteOutcome.Done;
    });

    /// <summary>The note of the favorite <paramref name="id"/> (<see cref="CleanNote"/>; blank clears it).</summary>
    public FavoriteOutcome SetNote(string id, string? note) => Change(file =>
    {
        int at = file.Favorites.FindIndex(f => f.Id == id);
        if (at < 0)
        {
            return FavoriteOutcome.NotFound;
        }

        string? clean = CleanNote(note);
        if (file.Favorites[at].Note == clean)
        {
            return FavoriteOutcome.Unchanged;
        }

        file.Favorites[at] = file.Favorites[at] with { Note = clean };
        return FavoriteOutcome.Done;
    });

    /// <summary>
    /// The favorite at <paramref name="from"/> pointed at <paramref name="to"/> (an edit that replaced its file: a convert over the original),
    /// its tags, note and place kept and its fingerprint dropped (the bytes changed). <see cref="FavoriteOutcome.NotFound"/> when no favorite
    /// is at <paramref name="from"/>. When <paramref name="to"/> is a favorite already (2026-11-29, review #8) the old entry is folded into it
    /// (<see cref="KeepOne"/>'s rule) and the target's fingerprint dropped, so neither its categories nor the file's new bytes are lost.
    /// </summary>
    public FavoriteOutcome Repoint(string from, string to) => Change(file =>
    {
        int at = IndexOf(file, from);
        if (at < 0)
        {
            return FavoriteOutcome.NotFound;
        }

        int target = IndexOf(file, to);
        if (target == at)
        {
            return FavoriteOutcome.Unchanged;
        }

        if (target >= 0)
        {
            string keepId = file.Favorites[target].Id;
            FoldInto(file, keepId, file.Favorites[at]);
            int kept = file.Favorites.FindIndex(f => f.Id == keepId);
            file.Favorites[kept] = file.Favorites[kept] with { Size = null, Fingerprint = null };
            return FavoriteOutcome.Done;
        }

        var (path, baseWord) = Stored(OnDiskSpelling(System.IO.Path.GetFullPath(to)));
        file.Favorites[at] = file.Favorites[at] with { Path = path, Base = baseWord, Size = null, Fingerprint = null };
        return FavoriteOutcome.Done;
    });

    /// <summary>
    /// A file moved (2026-11-29, review #56: the model's <c>move</c>): the favorite at <paramref name="from"/> pointed at <paramref name="to"/>,
    /// its fingerprint kept (the bytes are the same). <see cref="FavoriteOutcome.NotFound"/> when no favorite is at <paramref name="from"/>;
    /// a favorite already at <paramref name="to"/> takes the old one in (<see cref="Repoint"/>'s fold).
    /// </summary>
    public FavoriteOutcome Follow(string from, string to) => Change(file =>
    {
        int at = IndexOf(file, from);
        if (at < 0)
        {
            return FavoriteOutcome.NotFound;
        }

        int target = IndexOf(file, to);
        if (target == at)
        {
            return FavoriteOutcome.Unchanged;
        }

        if (target >= 0)
        {
            FoldInto(file, file.Favorites[target].Id, file.Favorites[at]);
            return FavoriteOutcome.Done;
        }

        var (path, baseWord) = Stored(OnDiskSpelling(System.IO.Path.GetFullPath(to)));
        file.Favorites[at] = file.Favorites[at] with { Path = path, Base = baseWord };
        return FavoriteOutcome.Done;
    });

    /// <summary>
    /// A moved file found again (<c>Find missing</c>): the favorite <paramref name="id"/> pointed at <paramref name="to"/>, its fingerprint kept
    /// (the bytes are the same).
    /// </summary>
    public FavoriteOutcome Relink(string id, string to) => Change(file =>
    {
        int at = file.Favorites.FindIndex(f => f.Id == id);
        if (at < 0)
        {
            return FavoriteOutcome.NotFound;
        }

        if (IndexOf(file, to) >= 0)
        {
            return FavoriteOutcome.Unchanged;
        }

        var (path, baseWord) = Stored(OnDiskSpelling(System.IO.Path.GetFullPath(to)));
        file.Favorites[at] = file.Favorites[at] with { Path = path, Base = baseWord };
        return FavoriteOutcome.Done;
    });

    /// <summary>
    /// The favorites <paramref name="ids"/> unmarked (the pane's Remove missing, which found them gone); how many went. By id, never by a
    /// callback (2026-11-29, review #85): a callback reading a snapshot under the store's lock could deadlock against a window's read.
    /// </summary>
    public FavoriteOutcome RemoveMissing(IReadOnlySet<string> ids, out int removed)
    {
        ArgumentNullException.ThrowIfNull(ids);
        int count = 0;
        var outcome = Change(file =>
        {
            for (int i = file.Favorites.Count - 1; i >= 0; i--)
            {
                if (ids.Contains(file.Favorites[i].Id))
                {
                    RemoveAt(file, i);
                    count++;
                }
            }

            return count == 0 ? FavoriteOutcome.Unchanged : FavoriteOutcome.Done;
        });
        removed = outcome == FavoriteOutcome.Done ? count : 0;
        return outcome;
    }

    /// <summary>
    /// Duplicates folded into one (the Duplicates tab's Keep this one): <paramref name="id"/> gains the others' categories and, with none of its
    /// own, the first note found; the others are unmarked. No file is deleted.
    /// </summary>
    public FavoriteOutcome KeepOne(string id, IReadOnlyCollection<string> others) => Change(file =>
    {
        int at = file.Favorites.FindIndex(f => f.Id == id);
        if (at < 0)
        {
            return FavoriteOutcome.NotFound;
        }

        var gone = file.Favorites.Where(f => f.Id != id && others.Contains(f.Id)).ToList();
        if (gone.Count == 0)
        {
            return FavoriteOutcome.Unchanged;
        }

        foreach (var other in gone)
        {
            FoldInto(file, id, other);
        }

        return FavoriteOutcome.Done;
    });

    // `other` folded into the favorite `keepId`: its categories it lacks, its note when it has none; `other` unmarked (RemoveAt strips its id
    // from every order). KeepOne's and Repoint's (review #8).
    private static void FoldInto(PictureFavoritesFile file, string keepId, PictureFavorite other)
    {
        int keep = file.Favorites.FindIndex(f => f.Id == keepId);
        foreach (string c in other.Categories)
        {
            if (!HasTag(file.Favorites[keep], c))
            {
                Tagged(file, keep, c, on: true);
            }
        }

        if (file.Favorites[keep].Note is null && other.Note is { } note)
        {
            file.Favorites[keep] = file.Favorites[keep] with { Note = note };
        }

        RemoveAt(file, file.Favorites.FindIndex(f => f.Id == other.Id));
    }

    /// <summary>
    /// The sizes and fingerprints of many favorites in one save (2026-11-29, review #3; <see cref="FillFingerprints"/>): id → (size, hash).
    /// Ids gone meanwhile are skipped.
    /// </summary>
    public FavoriteOutcome SetFingerprints(IReadOnlyDictionary<string, (long Size, string Hash)> prints)
    {
        ArgumentNullException.ThrowIfNull(prints);
        return Change(file =>
        {
            bool any = false;
            for (int i = 0; i < file.Favorites.Count; i++)
            {
                var f = file.Favorites[i];
                if (prints.TryGetValue(f.Id, out var print) && (f.Size != print.Size || f.Fingerprint != print.Hash))
                {
                    file.Favorites[i] = f with { Size = print.Size, Fingerprint = print.Hash };
                    any = true;
                }
            }

            return any ? FavoriteOutcome.Done : FavoriteOutcome.Unchanged;
        });
    }

    /// <summary>
    /// The favorite at <paramref name="fullPath"/> loses its size and fingerprint (2026-11-29, review #13): its file was written in place, so
    /// the old hash would find the wrong file. A no-op unless a favorite is there.
    /// </summary>
    public FavoriteOutcome ForgetFingerprint(string fullPath) => Change(file =>
    {
        int at = IndexOf(file, fullPath);
        if (at < 0)
        {
            return FavoriteOutcome.NotFound;
        }

        if (file.Favorites[at].Size is null && file.Favorites[at].Fingerprint is null)
        {
            return FavoriteOutcome.Unchanged;
        }

        file.Favorites[at] = file.Favorites[at] with { Size = null, Fingerprint = null };
        return FavoriteOutcome.Done;
    });

    /// <summary>
    /// Every favorite under the folder <paramref name="fromDirectory"/> pointed under <paramref name="toDirectory"/> (2026-11-29, review #56: the
    /// model's <c>move</c> of a folder), in one save; fingerprints kept (the bytes are the same). A favorite already at the new place keeps it.
    /// </summary>
    public FavoriteOutcome RepointUnder(string fromDirectory, string toDirectory) => Change(file =>
    {
        string from = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(fromDirectory)) + System.IO.Path.DirectorySeparatorChar;
        string to = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(toDirectory)) + System.IO.Path.DirectorySeparatorChar;
        var comparison = CaseRule.Comparison(from);
        bool any = false;
        for (int i = 0; i < file.Favorites.Count; i++)
        {
            string full = FullPathOf(file.Favorites[i], ProfileDirectory);
            if (!full.StartsWith(from, comparison))
            {
                continue;
            }

            string moved = to + full[from.Length..];
            if (IndexOf(file, moved) >= 0)
            {
                continue;
            }

            var (path, baseWord) = Stored(moved);
            file.Favorites[i] = file.Favorites[i] with { Path = path, Base = baseWord };
            any = true;
        }

        return any ? FavoriteOutcome.Done : FavoriteOutcome.Unchanged;
    });

    /// <summary>
    /// The favorite <paramref name="id"/> moved in <paramref name="category"/>'s order: <paramref name="delta"/> places (negative up),
    /// <see cref="int.MinValue"/> to the top, <see cref="int.MaxValue"/> to the bottom.
    /// </summary>
    public FavoriteOutcome MoveInCategory(string category, string id, int delta) => Change(file =>
    {
        if (FindCategoryIndex(file, category) is not { } c)
        {
            return FavoriteOutcome.CategoryNotFound;
        }

        var order = OrderOf(file, file.Categories[c]).ToList();
        int at = order.IndexOf(id);
        if (at < 0)
        {
            return FavoriteOutcome.NotFound;
        }

        int to = YouTube.YouTubeLibrary.MovedTo(at, delta, order.Count);
        if (to == at)
        {
            return FavoriteOutcome.Unchanged;
        }

        order.RemoveAt(at);
        order.Insert(to, id);
        file.Categories[c] = file.Categories[c] with { Order = order };
        return FavoriteOutcome.Done;
    });

    // ── Categories ───────────────────────────────────────────────────────

    /// <summary>A new category, last (<see cref="NameRefusal"/> first).</summary>
    public FavoriteOutcome AddCategory(string name) => Change(file =>
    {
        string clean = (name ?? "").Trim();
        if (NameRefusal(clean) is { } refused)
        {
            return refused;
        }

        if (FindCategory(file, clean) is not null)
        {
            return FavoriteOutcome.Duplicate;
        }

        if (file.Categories.Count >= MaxCategories)
        {
            return FavoriteOutcome.TooManyCategories;
        }

        file.Categories.Add(new FavoriteCategory(clean));
        return FavoriteOutcome.Done;
    });

    /// <summary>
    /// The category renamed, every favorite retagged in the one save. A name another category has is <see cref="FavoriteOutcome.Duplicate"/>
    /// (the pane offers <see cref="MergeCategory"/>); a change of case alone is a rename.
    /// </summary>
    public FavoriteOutcome RenameCategory(string from, string to) => Change(file =>
    {
        string clean = (to ?? "").Trim();
        if (FindCategoryIndex(file, from) is not { } c)
        {
            return FavoriteOutcome.CategoryNotFound;
        }

        if (NameRefusal(clean) is { } refused)
        {
            return refused;
        }

        string old = file.Categories[c].Name;
        if (old == clean)
        {
            return FavoriteOutcome.Unchanged;
        }

        if (FindCategoryIndex(file, clean) is { } other && other != c)
        {
            return FavoriteOutcome.Duplicate;
        }

        file.Categories[c] = file.Categories[c] with { Name = clean };
        for (int i = 0; i < file.Favorites.Count; i++)
        {
            var f = file.Favorites[i];
            if (HasTag(f, old))
            {
                file.Favorites[i] = f with { Categories = f.Categories.Select(n => string.Equals(n, old, StringComparison.OrdinalIgnoreCase) ? clean : n).ToList() };
            }
        }

        return FavoriteOutcome.Done;
    });

    /// <summary>
    /// <paramref name="from"/> folded into <paramref name="into"/> (a rename onto an existing name, said first): its pictures gain
    /// <paramref name="into"/>, keeping their order after <paramref name="into"/>'s own, and <paramref name="from"/> goes. No favorite is unmarked.
    /// </summary>
    public FavoriteOutcome MergeCategory(string from, string into) => Change(file =>
    {
        if (FindCategoryIndex(file, from) is not { } c || FindCategoryIndex(file, into) is not { } target)
        {
            return FavoriteOutcome.CategoryNotFound;
        }

        if (c == target)
        {
            return FavoriteOutcome.Unchanged;
        }

        string gone = file.Categories[c].Name;
        string kept = file.Categories[target].Name;
        var order = OrderOf(file, file.Categories[target]).ToList();
        foreach (string id in OrderOf(file, file.Categories[c]))
        {
            if (!order.Contains(id))
            {
                order.Add(id);
            }
        }

        for (int i = 0; i < file.Favorites.Count; i++)
        {
            var f = file.Favorites[i];
            if (HasTag(f, gone))
            {
                var names = f.Categories.Where(n => !string.Equals(n, gone, StringComparison.OrdinalIgnoreCase)).ToList();
                if (!names.Contains(kept, StringComparer.OrdinalIgnoreCase))
                {
                    names.Add(kept);
                }

                file.Favorites[i] = f with { Categories = names };
            }
        }

        file.Categories[target] = file.Categories[target] with { Order = order };
        file.Categories.RemoveAt(c);
        return FavoriteOutcome.Done;
    });

    /// <summary>The category gone; its pictures stay favorites (in no category, or in their others).</summary>
    public FavoriteOutcome DeleteCategory(string name) => Change(file =>
    {
        if (FindCategoryIndex(file, name) is not { } c)
        {
            return FavoriteOutcome.CategoryNotFound;
        }

        string gone = file.Categories[c].Name;
        file.Categories.RemoveAt(c);
        for (int i = 0; i < file.Favorites.Count; i++)
        {
            var f = file.Favorites[i];
            if (HasTag(f, gone))
            {
                file.Favorites[i] = f with { Categories = f.Categories.Where(n => !string.Equals(n, gone, StringComparison.OrdinalIgnoreCase)).ToList() };
            }
        }

        return FavoriteOutcome.Done;
    });

    /// <summary>
    /// What <c>/favorites clear</c> would do, for its question (2026-11-29, the user's ask): for a category, how many of its pictures would stop
    /// being favorites (in no other category) and how many stay in their others; for null (all), every favorite unmarked. Null for a name
    /// that is no category. Pure over <paramref name="snapshot"/>: the clear itself reports what it did, which may differ after a change.
    /// </summary>
    public static (int Unmarked, int Kept)? ClearCounts(FavoritesSnapshot snapshot, string? category)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (category is null)
        {
            return (snapshot.Count, 0);
        }

        if (snapshot.Category(category) is not { } found)
        {
            return null;
        }

        var others = snapshot.Categories.Where(c => !string.Equals(c.Name, found.Name, StringComparison.OrdinalIgnoreCase)).Select(c => c.Name).ToList();
        int unmarked = 0, kept = 0;
        foreach (var item in snapshot.Items.Where(i => HasTag(i.Favorite, found.Name)))
        {
            if (item.Favorite.Categories.Any(n => others.Contains(n, StringComparer.OrdinalIgnoreCase)))
            {
                kept++;
            }
            else
            {
                unmarked++;
            }
        }

        return (unmarked, kept);
    }

    /// <summary>
    /// Every picture out of category <paramref name="name"/> (2026-11-29, <c>/favorites clear</c>, the user's pick): one in no other category
    /// stops being a favorite (<paramref name="unmarked"/>), one in another stays there (<paramref name="kept"/>). The category stays, empty,
    /// with its note. One write. Files are never touched. <see cref="FavoriteOutcome.Unchanged"/> when it held nothing.
    /// </summary>
    public FavoriteOutcome ClearCategory(string name, out int unmarked, out int kept)
    {
        ArgumentNullException.ThrowIfNull(name);
        // A lambda can't set the out parameters: counted in locals, copied after.
        int gone = 0, stayed = 0;
        var outcome = Change(file =>
        {
            if (FindCategoryIndex(file, name) is not { } c)
            {
                return FavoriteOutcome.CategoryNotFound;
            }

            string cleared = file.Categories[c].Name;
            var others = file.Categories.Where(k => !string.Equals(k.Name, cleared, StringComparison.OrdinalIgnoreCase)).Select(k => k.Name).ToList();
            for (int i = file.Favorites.Count - 1; i >= 0; i--)
            {
                var f = file.Favorites[i];
                if (!HasTag(f, cleared))
                {
                    continue;
                }

                var left = f.Categories.Where(n => !string.Equals(n, cleared, StringComparison.OrdinalIgnoreCase)).ToList();
                if (left.Any(n => others.Contains(n, StringComparer.OrdinalIgnoreCase)))
                {
                    file.Favorites[i] = f with { Categories = left };
                    stayed++;
                }
                else
                {
                    RemoveAt(file, i);
                    gone++;
                }
            }

            if (gone + stayed == 0)
            {
                return FavoriteOutcome.Unchanged;
            }

            file.Categories[c] = file.Categories[c] with { Order = [] };
            return FavoriteOutcome.Done;
        });
        unmarked = gone;
        kept = stayed;
        return outcome;
    }

    /// <summary>
    /// Every favorite unmarked (2026-11-29, <c>/favorites clear all</c>): the categories stay, empty, with their notes. One write; files are
    /// never touched. <see cref="FavoriteOutcome.Unchanged"/> with none.
    /// </summary>
    public FavoriteOutcome ClearAll(out int unmarked)
    {
        int gone = 0;
        var outcome = Change(file =>
        {
            gone = file.Favorites.Count;
            if (gone == 0)
            {
                return FavoriteOutcome.Unchanged;
            }

            file.Favorites.Clear();
            for (int c = 0; c < file.Categories.Count; c++)
            {
                file.Categories[c] = file.Categories[c] with { Order = [] };
            }

            return FavoriteOutcome.Done;
        });
        unmarked = outcome == FavoriteOutcome.Done ? gone : 0;
        return outcome;
    }

    /// <summary>The category moved in the order (the tabs' and menus' order): <see cref="MoveInCategory"/>'s deltas.</summary>
    public FavoriteOutcome MoveCategory(string name, int delta) => Change(file =>
    {
        if (FindCategoryIndex(file, name) is not { } c)
        {
            return FavoriteOutcome.CategoryNotFound;
        }

        int to = YouTube.YouTubeLibrary.MovedTo(c, delta, file.Categories.Count);
        if (to == c)
        {
            return FavoriteOutcome.Unchanged;
        }

        var category = file.Categories[c];
        file.Categories.RemoveAt(c);
        file.Categories.Insert(to, category);
        return FavoriteOutcome.Done;
    });

    /// <summary>The category's note (<see cref="CleanNote"/>; blank clears it).</summary>
    public FavoriteOutcome SetCategoryNote(string name, string? note) => Change(file =>
    {
        if (FindCategoryIndex(file, name) is not { } c)
        {
            return FavoriteOutcome.CategoryNotFound;
        }

        string? clean = CleanNote(note);
        if (file.Categories[c].Note == clean)
        {
            return FavoriteOutcome.Unchanged;
        }

        file.Categories[c] = file.Categories[c] with { Note = clean };
        return FavoriteOutcome.Done;
    });

    // ── Fingerprints ─────────────────────────────────────────────────────

    /// <summary>
    /// The size and SHA-256 of every favorite that has none yet (marks from the windows' threads are written without them), off the caller's
    /// thread: a file in the cloud only (<see cref="WorkingDirectory.IsOffline"/>) or missing is skipped. How many were filled. Hashed first,
    /// then written <see cref="FillBatch"/> at a time (2026-11-29, review #3): one save and one <see cref="Changed"/> per batch, not per
    /// picture, so a cancel loses at most a batch.
    /// </summary>
    public int FillFingerprints(CancellationToken cancellationToken)
    {
        int filled = 0;
        var batch = new Dictionary<string, (long Size, string Hash)>(StringComparer.Ordinal);
        foreach (var item in Snapshot().Items.Where(i => i.Favorite.Fingerprint is null))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Fingerprint(item.FullPath, cancellationToken) is { } print)
            {
                batch[item.Id] = print;
                if (batch.Count >= FillBatch)
                {
                    filled += Flush(batch);
                }
            }
        }

        return filled + Flush(batch);
    }

    /// <summary>How many fingerprints <see cref="FillFingerprints"/> writes per save.</summary>
    public const int FillBatch = 100;

    private int Flush(Dictionary<string, (long Size, string Hash)> batch)
    {
        if (batch.Count == 0)
        {
            return 0;
        }

        int count = SetFingerprints(batch) == FavoriteOutcome.Done ? batch.Count : 0;
        batch.Clear();
        return count;
    }

    // One fill per profile's file at a time (review #3): the windows make a new store per call, so the gate is keyed by the file's path. A
    // FillLater while one runs marks it to go round once more on a fresh snapshot.
    private static readonly Dictionary<string, (bool Again, Task Running)> s_filling = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Lock s_fillGate = new();

    /// <summary>
    /// <see cref="FillFingerprints"/> on a pool task (after a mark, a repoint or an in-place edit): one per profile at a time; a call while one
    /// runs makes it go round once more, so a favorite marked meanwhile is filled. Either way the task returned ends when the profile's fill
    /// does (its last round included). Never throws.
    /// </summary>
    public Task FillLater()
    {
        lock (s_fillGate)
        {
            if (s_filling.TryGetValue(FilePath, out var running))
            {
                s_filling[FilePath] = (true, running.Running);
                return running.Running;
            }

            var task = new Task(FillRounds);
            s_filling[FilePath] = (false, task);
            task.Start(TaskScheduler.Default);
            return task;
        }
    }

    /// <summary>
    /// Waits, up to <paramref name="timeout"/>, for every profile's fill running now (the tests, before they delete a profile folder a fill
    /// may still be writing in). True when all ended.
    /// </summary>
    internal static bool WaitForFills(TimeSpan timeout)
    {
        Task[] running;
        lock (s_fillGate)
        {
            running = [.. s_filling.Values.Select(v => v.Running)];
        }

        return running.Length == 0 || Task.WaitAll(running, timeout);
    }

    // The fill's rounds: again while a FillLater came in during the last one.
    private void FillRounds()
    {
        while (true)
        {
            try
            {
                FillFingerprints(CancellationToken.None);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                DiagnosticLog.Warn(Category, $"The fingerprints could not be filled: {ex.Message}");
            }

            lock (s_fillGate)
            {
                var state = s_filling[FilePath];
                if (!state.Again)
                {
                    s_filling.Remove(FilePath);
                    return;
                }

                s_filling[FilePath] = (false, state.Running);
            }
        }
    }

    /// <summary>A file's size and SHA-256 (lowercase hex), or null for a missing, unreadable or cloud-only one. Never throws.</summary>
    public static (long Size, string Hash)? Fingerprint(string fullPath, CancellationToken cancellationToken = default)
    {
        try
        {
            var info = new FileInfo(fullPath);
            if (!info.Exists || WorkingDirectory.IsOffline(fullPath, info.Attributes))
            {
                return null;
            }

            using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan);
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[1 << 16];
            int read;
            while ((read = stream.Read(buffer)) > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                sha.AppendData(buffer, 0, read);
            }

            return (info.Length, Convert.ToHexStringLower(sha.GetHashAndReset()));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    // ── Rules ────────────────────────────────────────────────────────────

    /// <summary>
    /// Why <paramref name="name"/> (trimmed) can't be a new category, or null: blank, over <see cref="MaxCategoryName"/>, a control character,
    /// a <c>/</c>, <c>\</c> or <c>"</c> (2026-11-29, review #43: a slash makes a heading read as a command, a quote can't be typed back in a
    /// <c>/favorites</c> form), reserved. Pure. A name already in the file is kept (<see cref="Cleaned"/> checks only <see cref="CleanName"/>).
    /// </summary>
    public static FavoriteOutcome? NameRefusal(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (CleanName(name) is { } refused)
        {
            return refused;
        }

        if (name.IndexOfAny(['/', '\\', '"']) >= 0)
        {
            return FavoriteOutcome.BadName;
        }

        return ReservedNames.Contains(name, StringComparer.OrdinalIgnoreCase) ? FavoriteOutcome.ReservedName : null;
    }

    // The rule a name in the file must keep: not blank, not too long, no control character, not reserved.
    private static FavoriteOutcome? CleanName(string name)
    {
        if (name.Length == 0 || name.Length > MaxCategoryName || name.Any(char.IsControl))
        {
            return FavoriteOutcome.BadName;
        }

        return ReservedNames.Contains(name, StringComparer.OrdinalIgnoreCase) ? FavoriteOutcome.ReservedName : null;
    }

    /// <summary>A note as kept: line breaks and tabs folded to spaces, other control characters dropped, trimmed, cut to <see cref="MaxNote"/>; blank is null. Pure.</summary>
    public static string? CleanNote(string? note)
    {
        if (note is null)
        {
            return null;
        }

        var chars = note.Select(c => c is '\r' or '\n' or '\t' ? ' ' : c).Where(c => !char.IsControl(c)).ToArray();
        string clean = string.Join(' ', new string(chars).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (clean.Length > MaxNote)
        {
            clean = TextCut.Safe(clean, MaxNote).TrimEnd();
        }

        return clean.Length == 0 ? null : clean;
    }

    /// <summary>
    /// The key two paths are matched by: the full path, folded to upper case unless its folder is case-sensitive (<see cref="CaseRule"/>).
    /// Pure but for the folder's probe, which is cached.
    /// </summary>
    public static string Key(string fullPath)
    {
        ArgumentNullException.ThrowIfNull(fullPath);
        string full;
        try
        {
            full = System.IO.Path.GetFullPath(fullPath);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            full = fullPath;
        }

        string folder = System.IO.Path.GetDirectoryName(full) ?? full;
        return CaseRule.IsSensitive(folder) ? full : full.ToUpperInvariant();
    }

    /// <summary>A favorite's full path: <see cref="PictureFavorite.Path"/> itself, or joined to <paramref name="profileDirectory"/> under <see cref="ProfileBase"/>.</summary>
    public static string FullPathOf(PictureFavorite favorite, string profileDirectory)
    {
        ArgumentNullException.ThrowIfNull(favorite);
        if (favorite.Base == ProfileBase)
        {
            return System.IO.Path.GetFullPath(System.IO.Path.Combine(profileDirectory, favorite.Path.Replace('/', System.IO.Path.DirectorySeparatorChar)));
        }

        return favorite.Path;
    }

    /// <summary>
    /// <paramref name="fullPath"/> as the disk spells it (2026-11-29, gap review G24): on a case-blind folder the name is looked up in its
    /// folder, so <c>Cat.PNG</c> typed for <c>cat.png</c> is kept as <c>cat.png</c> and every key matches the page's. Never throws.
    /// </summary>
    public static string OnDiskSpelling(string fullPath)
    {
        try
        {
            string? folder = System.IO.Path.GetDirectoryName(fullPath);
            string name = System.IO.Path.GetFileName(fullPath);
            if (folder is null || name.Length == 0 || CaseRule.IsSensitive(folder) || name.IndexOfAny(['*', '?']) >= 0)
            {
                return fullPath;
            }

            return new DirectoryInfo(folder).EnumerateFiles(name).FirstOrDefault()?.FullName ?? fullPath;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            return fullPath;
        }
    }

    // ── The file ─────────────────────────────────────────────────────────

    // The stored form of a full path: relative under the profile, else full.
    private (string Path, string? Base) Stored(string full)
    {
        string root = ProfileDirectory + System.IO.Path.DirectorySeparatorChar;
        if (full.StartsWith(root, CaseRule.Comparison(ProfileDirectory)))
        {
            return (full[root.Length..].Replace(System.IO.Path.DirectorySeparatorChar, '/'), ProfileBase);
        }

        return (full, null);
    }

    private int IndexOf(PictureFavoritesFile file, string fullPath)
    {
        string key = Key(fullPath);
        return file.Favorites.FindIndex(f => Key(FullPathOf(f, ProfileDirectory)) == key);
    }

    // A new favorite at the end (tagged name when given), or the refusal: too many, not a picture, missing.
    private PictureFavorite? Added(PictureFavoritesFile file, string fullPath, string? name, out FavoriteOutcome? refused)
    {
        refused = null;
        string full = System.IO.Path.GetFullPath(fullPath);
        if (!ImageFile.IsImagePath(full))
        {
            refused = FavoriteOutcome.NotAPicture;
            return null;
        }

        if (!File.Exists(full))
        {
            refused = FavoriteOutcome.Missing;
            return null;
        }

        if (file.Favorites.Count >= MaxFavorites)
        {
            refused = FavoriteOutcome.TooMany;
            return null;
        }

        var (path, baseWord) = Stored(OnDiskSpelling(full));
        var favorite = new PictureFavorite(Guid.NewGuid().ToString("N"), path, name is null ? [] : [name], _time.GetUtcNow()) { Base = baseWord };
        file.Favorites.Add(favorite);
        if (name is not null && FindCategoryIndex(file, name) is { } c)
        {
            file.Categories[c] = file.Categories[c] with { Order = [.. OrderOf(file, file.Categories[c]).Where(id => id != favorite.Id), favorite.Id] };
        }

        return favorite;
    }

    private static void RemoveAt(PictureFavoritesFile file, int at)
    {
        string id = file.Favorites[at].Id;
        file.Favorites.RemoveAt(at);
        for (int c = 0; c < file.Categories.Count; c++)
        {
            if (file.Categories[c].Order.Contains(id))
            {
                file.Categories[c] = file.Categories[c] with { Order = file.Categories[c].Order.Where(o => o != id).ToList() };
            }
        }
    }

    // The favorite at `at` with `name` added or taken off; the category's order follows (new ones last).
    private static PictureFavorite Tagged(PictureFavoritesFile file, int at, string name, bool on)
    {
        var f = file.Favorites[at];
        var names = f.Categories.Where(n => !string.Equals(n, name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (on)
        {
            names.Add(name);
        }

        file.Favorites[at] = f with { Categories = names };
        if (FindCategoryIndex(file, name) is { } c)
        {
            // From the category's whole order (review #103), not only the ids it names: a picture tagged by a hand edit and never placed keeps
            // its place by date when another is tagged after it.
            var order = OrderOf(file, file.Categories[c]).Where(id => id != f.Id).ToList();
            if (on)
            {
                order.Add(f.Id);
            }

            file.Categories[c] = file.Categories[c] with { Order = order };
        }

        return file.Favorites[at];
    }

    private static bool HasTag(PictureFavorite favorite, string name) => favorite.Categories.Contains(name, StringComparer.OrdinalIgnoreCase);

    private static FavoriteCategory? FindCategory(PictureFavoritesFile file, string name) =>
        FindCategoryIndex(file, name) is { } c ? file.Categories[c] : null;

    private static int? FindCategoryIndex(PictureFavoritesFile file, string name)
    {
        string clean = (name ?? "").Trim();
        int at = file.Categories.FindIndex(c => string.Equals(c.Name, clean, StringComparison.OrdinalIgnoreCase));
        return at < 0 ? null : at;
    }

    /// <summary>
    /// A category's pictures in its order: the ids its order names that are tagged with it, then the tagged ones it doesn't name, by date
    /// added. Pure.
    /// </summary>
    public static IEnumerable<string> OrderOf(PictureFavoritesFile file, FavoriteCategory category)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(category);
        var tagged = file.Favorites.Where(f => HasTag(f, category.Name)).ToList();
        var ids = tagged.Select(f => f.Id).ToHashSet(StringComparer.Ordinal);
        var named = category.Order.Where(ids.Contains).Distinct(StringComparer.Ordinal).ToList();
        return named.Concat(tagged.Where(f => !named.Contains(f.Id)).OrderBy(f => f.Added).Select(f => f.Id));
    }

    // Load, change, save when it changed, then raise Changed outside the lock. Nothing calls Snapshot() under s_gate (review #85): Snapshot
    // takes the cache's slot lock, then s_gate, so a change callback that read a snapshot could deadlock against a reader.
    private FavoriteOutcome Change(Func<PictureFavoritesFile, FavoriteOutcome> change)
    {
        FavoriteOutcome outcome;
        lock (s_gate)
        {
            var loaded = Load(FilePath, ProfileDirectory);
            if (loaded.State == FileState.Newer)
            {
                return FavoriteOutcome.Newer;
            }

            // A broken file is never written over (2026-11-29, review #59): the user's hand edit stays to be fixed, not moved aside and lost
            // behind an empty list.
            if (loaded.State == FileState.Broken)
            {
                return FavoriteOutcome.Broken;
            }

            if (loaded.State == FileState.Unreadable)
            {
                return FavoriteOutcome.Failed;
            }

            outcome = change(loaded.File);
            if (outcome != FavoriteOutcome.Done)
            {
                return outcome;
            }

            if (!Save(loaded))
            {
                return FavoriteOutcome.Failed;
            }
        }

        Changed?.Invoke(FilePath);
        return outcome;
    }

    private enum FileState
    {
        Ok,
        Broken,
        Newer,
        Unreadable,
    }

    private sealed record Loaded(PictureFavoritesFile File, FileState State);

    // The file as it stands: none for a missing file; empty, logged, for a broken or newer one; bad entries dropped. Caller holds the lock.
    private static Loaded Load(string path, string profileDirectory)
    {
        if (!File.Exists(path))
        {
            return new Loaded(new PictureFavoritesFile(), FileState.Ok);
        }

        try
        {
            var file = JsonSerializer.Deserialize(File.ReadAllText(path), FavoritesJsonContext.Default.PictureFavoritesFile);
            if (file is null)
            {
                DiagnosticLog.Warn(Category, $"{FileName} is empty or null; no favorites are shown and it is left alone: fix or remove it.");
                return new Loaded(new PictureFavoritesFile(), FileState.Broken);
            }

            if (file.Version > Version)
            {
                DiagnosticLog.Warn(Category, $"{FileName} is version {file.Version.ToString(CultureInfo.InvariantCulture)}, from a newer NeonSidekick; it is left alone and the favorites cannot be changed here.");
                return new Loaded(new PictureFavoritesFile(), FileState.Newer);
            }

            return new Loaded(Cleaned(file, profileDirectory), FileState.Ok);
        }
        catch (JsonException ex)
        {
            DiagnosticLog.Warn(Category, $"Could not read {FileName}; no favorites are shown and it is left alone: fix or remove it: {ex.Message}", ex);
            return new Loaded(new PictureFavoritesFile(), FileState.Broken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Warn(Category, $"Could not read {FileName}: {ex.Message}", ex);
            return new Loaded(new PictureFavoritesFile(), FileState.Unreadable);
        }
    }

    // A hand-edited file made sound: categories unique, named and capped; favorites with an id and a path, once each; tags only of known
    // categories, spelled as the category is; notes one line. Paths are matched by their full path's key (review #19), so a relative entry
    // follows the case rule and a relative and a full spelling of one file merge.
    private static PictureFavoritesFile Cleaned(PictureFavoritesFile file, string profileDirectory)
    {
        var categories = new List<FavoriteCategory>();
        foreach (var c in file.Categories ?? [])
        {
            string name = (c?.Name ?? "").Trim();
            if (c is null || CleanName(name) is not null || categories.Exists(k => string.Equals(k.Name, name, StringComparison.OrdinalIgnoreCase)) || categories.Count >= MaxCategories)
            {
                continue;
            }

            categories.Add(c with { Name = name, Note = CleanNote(c.Note), Order = c.Order ?? [] });
        }

        var favorites = new List<PictureFavorite>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var paths = new HashSet<string>(StringComparer.Ordinal);
        foreach (var f in file.Favorites ?? [])
        {
            if (f is null || string.IsNullOrEmpty(f.Id) || string.IsNullOrWhiteSpace(f.Path) || !ids.Add(f.Id) || favorites.Count >= MaxFavorites)
            {
                continue;
            }

            if (f.Base is not null && f.Base != ProfileBase)
            {
                continue;
            }

            if (f.Base is null && !System.IO.Path.IsPathFullyQualified(f.Path))
            {
                continue;
            }

            string key;
            try
            {
                key = Key(FullPathOf(f, profileDirectory));
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                continue;
            }

            if (!paths.Add(key))
            {
                continue;
            }

            var tags = (f.Categories ?? []).Select(n => categories.Find(c => string.Equals(c.Name, n?.Trim(), StringComparison.OrdinalIgnoreCase))?.Name).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
            favorites.Add(f with { Categories = tags, Note = CleanNote(f.Note) });
        }

        return new PictureFavoritesFile { Version = Version, Categories = categories, Favorites = favorites };
    }

    // The file written (temp then move), the cache dropped. Only an Ok load is saved (a broken file is refused in Change). Caller holds the lock.
    private bool Save(Loaded loaded)
    {
        string tempPath = $"{FilePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(FilePath)!);
            var file = loaded.File;
            file.Version = Version;
            File.WriteAllText(tempPath, JsonSerializer.Serialize(file, FavoritesJsonContext.Default.PictureFavoritesFile));
            File.Move(tempPath, FilePath, overwrite: true);
            // A retag is often the same size within one timestamp tick (gap review #3, S1): the cached read goes at once.
            Computers.ConfigCache.Invalidate(FilePath);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(tempPath); } catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { /* best effort */ }
            DiagnosticLog.Error(Category, $"Could not write {FileName}: {ex.Message}", ex);
            return false;
        }
    }
}

/// <summary>
/// What a delete must make of a file (2026-11-29, review #32): nothing to keep (<see cref="None"/>), a favorite (<see cref="Favorite"/>), or
/// kept because the favorites couldn't be read for certain (<see cref="Unsure"/>).
/// </summary>
public enum FavoriteGuard
{
    None,
    Favorite,
    Unsure,
}

/// <summary>A favorite and its full path, as a snapshot holds it.</summary>
public sealed record FavoriteItem(PictureFavorite Favorite, string FullPath)
{
    public string Id => Favorite.Id;

    /// <summary>The file's name, for lists and captions.</summary>
    public string Name => Path.GetFileName(FullPath);
}

/// <summary>
/// The favorites as of one read (2026-11-29): safe to share across threads (nothing in it changes). <see cref="Items"/> by date added;
/// <see cref="Set"/> a category's pictures in its order.
/// </summary>
public sealed class FavoritesSnapshot
{
    private readonly Dictionary<string, FavoriteItem> _byKey;
    private readonly Dictionary<string, FavoriteItem> _byId;
    private readonly PictureFavoritesFile _file;

    internal FavoritesSnapshot(string profileDirectory, PictureFavoritesFile file, bool writable, bool sure)
    {
        _file = file;
        Writable = writable;
        Sure = sure;
        Items = file.Favorites.OrderBy(f => f.Added).Select(f => new FavoriteItem(f, PictureFavorites.FullPathOf(f, profileDirectory))).ToList();
        _byKey = new Dictionary<string, FavoriteItem>(StringComparer.Ordinal);
        _byId = new Dictionary<string, FavoriteItem>(StringComparer.Ordinal);
        foreach (var item in Items)
        {
            _byKey.TryAdd(PictureFavorites.Key(item.FullPath), item);
            _byId.TryAdd(item.Id, item);
        }
    }

    /// <summary>An empty snapshot (no store: a test, a headless line before a profile). Sure: there are none.</summary>
    public static FavoritesSnapshot Empty { get; } = new("", new PictureFavoritesFile(), writable: false, sure: true);

    /// <summary>
    /// An empty snapshot that knows nothing (2026-11-29, review #32): the store couldn't be read at all. Not <see cref="Sure"/>, so every
    /// delete guard keeps the file.
    /// </summary>
    public static FavoritesSnapshot Unknown { get; } = new("", new PictureFavoritesFile(), writable: false, sure: false);

    /// <summary>Every favorite, by date added.</summary>
    public IReadOnlyList<FavoriteItem> Items { get; }

    /// <summary>The categories in the user's order.</summary>
    public IReadOnlyList<FavoriteCategory> Categories => _file.Categories;

    /// <summary>Whether changes can be written (false while the file is a newer version's, broken or can't be read).</summary>
    public bool Writable { get; }

    /// <summary>
    /// Whether these are the favorites for certain (2026-11-29, review #32): true for a read file, a missing one (none) and <see cref="Empty"/>;
    /// false for a broken, newer or unreadable file, each read as empty. The deletes keep every file while it is false.
    /// </summary>
    public bool Sure { get; }

    // The file couldn't be read (a lock, a share error): the store doesn't cache it (review #58).
    internal bool Unreadable { get; init; }

    public int Count => Items.Count;

    /// <summary>The favorite at <paramref name="fullPath"/>, or null.</summary>
    public FavoriteItem? Find(string? fullPath) =>
        string.IsNullOrEmpty(fullPath) ? null : _byKey.GetValueOrDefault(PictureFavorites.Key(fullPath));

    /// <summary>The favorite <paramref name="id"/>, or null.</summary>
    public FavoriteItem? ById(string? id) => id is null ? null : _byId.GetValueOrDefault(id);

    public bool IsFavorite(string? fullPath) => Find(fullPath) is not null;

    /// <summary>Whether a delete must keep <paramref name="fullPath"/>: it is a favorite, or the favorites aren't known for certain.</summary>
    public bool Protects(string? fullPath) => !Sure || IsFavorite(fullPath);

    /// <summary>Why a delete must keep <paramref name="fullPath"/>, or <see cref="FavoriteGuard.None"/>.</summary>
    public FavoriteGuard Guard(string? fullPath) => IsFavorite(fullPath) ? FavoriteGuard.Favorite : Sure ? FavoriteGuard.None : FavoriteGuard.Unsure;

    /// <summary>The categories the picture is in, in the categories' order; none for a picture that isn't a favorite.</summary>
    public IReadOnlyList<string> CategoriesOf(string? fullPath) =>
        Find(fullPath) is { } item ? Categories.Select(c => c.Name).Where(n => item.Favorite.Categories.Contains(n, StringComparer.OrdinalIgnoreCase)).ToList() : [];

    /// <summary>The category named <paramref name="name"/> (any case), or null.</summary>
    public FavoriteCategory? Category(string? name) =>
        name is null ? null : Categories.FirstOrDefault(c => string.Equals(c.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// A set: every favorite by date added for null (or <c>all</c>), else the category's pictures in its order; null for a name that is no
    /// category.
    /// </summary>
    public IReadOnlyList<FavoriteItem>? Set(string? category)
    {
        if (category is null || string.Equals(category.Trim(), "all", StringComparison.OrdinalIgnoreCase))
        {
            return Items;
        }

        if (Category(category) is not { } found)
        {
            return null;
        }

        return PictureFavorites.OrderOf(_file, found).Select(ById).OfType<FavoriteItem>().ToList();
    }

    /// <summary>The favorites in no category, by date added.</summary>
    public IReadOnlyList<FavoriteItem> Untagged() => Items.Where(i => i.Favorite.Categories.Count == 0).ToList();
}

/// <summary>
/// What the picture menu shows of a picture's favorite state (2026-11-29): whether it is one, whether it is a temporary copy, whether the
/// store can be written (review #53, 2026-11-29: the two reasons a row is greyed are told apart, so the menu says which), and every
/// category in order with whether the picture is in it.
/// </summary>
public sealed record FavoriteMark(bool IsFavorite, bool Temporary, bool StoreWritable, IReadOnlyList<(string Name, bool On)> Categories)
{
    /// <summary>Whether the picture can be marked or tagged now: a lasting file and a writable store.</summary>
    public bool Markable => !Temporary && StoreWritable;
}

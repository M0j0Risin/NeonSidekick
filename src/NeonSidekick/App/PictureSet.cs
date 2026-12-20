using NeonSidekick.Favorites;
using NeonSidekick.Viewer;

namespace NeonSidekick.App;

/// <summary>
/// The pictures an act takes together (2026-12-19, the picture folders' pane): a favorites set, named by its category (null: every favorite), or the
/// rows a folder's pane showed, named by the folder. The attach, copy, collage, album and pin are the same code for both; what they say follows
/// <see cref="Folder"/>, so nothing from a folder calls itself a favorite, to the user or to the model.
/// </summary>
/// <param name="Name">The category's name or the folder's label; null for every favorite.</param>
/// <param name="Note">The category's note; a folder has none.</param>
/// <param name="Items">The pictures, in the set's order. A folder's are <see cref="OfFile"/>s.</param>
public sealed record PictureSet(string? Name, string? Note, IReadOnlyList<FavoriteItem> Items)
{
    /// <summary>A folder's pictures, not a favorites set.</summary>
    public bool Folder { get; init; }

    /// <summary>What a line about the set opens with: ★, or the picture pane's glyph.</summary>
    public string Mark => Folder ? PicturesText.PaneGlyph : FavoritesText.Star;

    /// <summary>The set's name where one must stand.</summary>
    public string Title => Name ?? FavoritesText.AllFavorites;

    /// <summary>Every file of the set is gone.</summary>
    public string AllMissing => Folder ? PicturesText.AllGone(Items.Count) : FavoritesText.AllMissing(Items.Count);

    /// <summary>The set holds nothing.</summary>
    public string Empty => Folder ? FavoritesText.NothingInSet : Name is null ? FavoritesText.NoneYetError : FavoritesText.EmptyCategory(Name);

    /// <summary>The wait while the files are looked for.</summary>
    public string Checking => Folder ? PicturesText.Checking : FavoritesText.Checking;

    /// <summary>The set's name in an album's file name, not yet made safe for one.</summary>
    public string FileStem => Folder ? Title : "favorites-" + (Name ?? "all");

    /// <summary>A folder's picture as the set actions read one: a favorite that is never saved, with the path, size and date and nothing else.</summary>
    public static FavoriteItem OfFile(string path, long? size = null, DateTimeOffset created = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        return new FavoriteItem(new PictureFavorite(path, path, [], created) { Size = size }, path);
    }
}

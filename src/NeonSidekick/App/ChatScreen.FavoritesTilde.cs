using NeonSidekick.Favorites;
using NeonSidekick.UI;

namespace NeonSidekick.App;

/// <summary>
/// The <c>~</c> completion list (2026-11-29, the picture favorites plan's G19): the categories (<c>~pets</c>, the set) and each favorite
/// (<c>~pets/biscuit.png</c>, one; a favorite in no category by its name alone). In a message a pick takes the <c>~word</c> away and queues the
/// set's attach, as the pane's Attach does (the idle line puts it on the line with its notes); inside a slash command
/// (<c>/imagine wf --image ~…</c>) a single favorite's quoted full path takes its place. No setting: an empty store lists nothing.
/// </summary>
internal sealed partial class ChatScreen
{
    // The last list's words and what each stands for, so a pick resolves to what was shown (two favorites of one name in different folders
    // keep the first). The screen's thread only (the line's editor asks and picks there).
    private Dictionary<string, (string? Category, FavoriteItem? Item)> _tildeWords = new(StringComparer.OrdinalIgnoreCase);

    private IReadOnlyList<CompletionItem> TildeChoices()
    {
        var snapshot = FavoritesSnapshotNow();
        var words = new Dictionary<string, (string? Category, FavoriteItem? Item)>(StringComparer.OrdinalIgnoreCase);
        var items = new List<CompletionItem>();
        foreach (var category in snapshot.Categories)
        {
            int count = snapshot.Set(category.Name)?.Count ?? 0;
            if (count > 0 && words.TryAdd(category.Name, (category.Name, null)))
            {
                items.Add(new CompletionItem(category.Name, FavoritesText.TildeSetNote(count, category.Note)));
            }
        }

        foreach (var item in snapshot.Items)
        {
            string? first = snapshot.CategoriesOf(item.FullPath).FirstOrDefault();
            string word = first is null ? item.Name : first + "/" + item.Name;
            if (words.TryAdd(word, (null, item)))
            {
                items.Add(new CompletionItem(word, item.Favorite.Note ?? Path.GetDirectoryName(item.FullPath) ?? ""));
            }
        }

        _tildeWords = words;
        return items;
    }

    /// <summary>A <c>~</c> pick: <c>""</c> when the attach was queued, the quoted path inside a command, null to write the word as typed.</summary>
    private string? TildePicked(string word, bool inCommand)
    {
        if (!_tildeWords.TryGetValue(word, out var picked))
        {
            return null;
        }

        if (inCommand)
        {
            return picked.Item is { } one ? "\"" + one.FullPath + "\"" : null;
        }

        _favoritesDeferred.Enqueue(picked.Item is { } item
            ? new FavoritesPick(FavoritesAct.AttachOne, null, item)
            : new FavoritesPick(FavoritesAct.AttachSet, picked.Category));
        return "";
    }
}

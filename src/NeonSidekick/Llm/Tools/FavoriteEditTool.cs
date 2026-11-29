using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Favorites;
using NeonSidekick.Files;

namespace NeonSidekick.Llm.Tools;

/// <summary>
/// <c>favorite_edit(action, path?, numbers?, category?)</c> (2026-11-29, the picture favorites plan's "Model can add", gap review G25): marks a
/// picture the model can reach (the working folder or the images folder) a favorite, or tags and untags favorites with one of the user's
/// existing categories; a new category name is refused, pointing at <c>/favorites</c>. Changes the app's list, no file (checkpoints'
/// <c>NoFiles</c>); mutating in plan mode. <see cref="Marked"/> tells the screen what it did, so a notice names it (a private conversation's
/// too: a favorite outlives it).
/// </summary>
public sealed class FavoriteEditTool : FileTool
{
    public const string ToolName = "favorite_edit";

    private readonly Func<PictureFavorites> _store;

    public FavoriteEditTool(WorkingDirectory files, Func<PictureFavorites> store, WorkingDirectory? images = null) : base(files, images)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
    }

    /// <summary>Told each change made (the result's line), on the call's thread; the screen queues a notice.</summary>
    public Action<string>? Marked { get; init; }

    public override string Name => ToolName;

    public override string Description => FavoritesText.EditToolDescription;

    public override JsonElement JsonSchema { get; } = ToolSchema.Parse(
        "{ \"type\": \"object\", \"properties\": { " +
        "\"action\": { \"type\": \"string\", \"enum\": [\"add\", \"tag\", \"untag\"], \"description\": \"add: mark a picture a favorite (with category, also tags it); tag/untag: put favorites in or take them out of a category.\" }, " +
        "\"path\": { \"type\": \"string\", \"description\": \"add: the picture, relative to the working directory or its full saved path.\" }, " +
        "\"numbers\": { \"type\": \"array\", \"items\": { \"type\": \"integer\" }, \"description\": \"tag/untag: favorites by their numbers in favorite_pictures' list of every favorite (no category).\" }, " +
        "\"category\": { \"type\": \"string\", \"description\": \"One of the user's existing categories (never a new name).\" } " +
        "}, \"required\": [\"action\"] }");

    protected override ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        string action = ToolArguments.ReadString(arguments, FavoritePicturesTool.ActionArgument).Trim().ToLowerInvariant();
        string? category = FavoriteToolArguments.Category(arguments);
        var store = _store();
        var snapshot = store.Snapshot();
        string? named = null;
        if (category is not null)
        {
            if (snapshot.Category(category) is not { } found)
            {
                return new(FavoritesText.ToolNewCategoryRefused(category, snapshot.Categories.Select(c => c.Name).ToList()));
            }

            named = found.Name;
        }

        string result = action switch
        {
            "add" => Add(store, ReadPath(arguments), named),
            "tag" or "untag" when named is null => FavoritesText.ToolTagNeedsCategory,
            "tag" or "untag" => Tag(store, snapshot, arguments, named!, action == "tag"),
            _ => FavoritesText.BadAction(action, "add, tag, untag"),
        };
        if (!result.StartsWith("Error", StringComparison.Ordinal))
        {
            Marked?.Invoke(result);
        }

        return new(result);
    }

    private string Add(PictureFavorites store, string path, string? category)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return FavoritesText.ToolAddNeedsPath;
        }

        var files = FilesFor(path);
        var found = files.Resolve(path, forWrite: false, out string full);
        if (found != FileOutcome.Ok)
        {
            return FileText.Error(found, path, "mark");
        }

        if (!File.Exists(full) || !ImageFile.IsImagePath(full))
        {
            return FavoritesText.ToolNotAPicture(path);
        }

        if (full.StartsWith(App.ChatScreen.PictureTempFolder, StringComparison.OrdinalIgnoreCase))
        {
            return FavoritesText.ToolTemporary(Path.GetFileName(full));
        }

        var outcome = store.Add(full, category, out _);
        return outcome switch
        {
            FavoriteOutcome.Done => FavoritesText.ToolAdded(Path.GetFileName(full), category),
            FavoriteOutcome.Unchanged => FavoritesText.ToolAlready(Path.GetFileName(full), category),
            _ => "Error: " + (FavoritesText.Refusal(outcome, Path.GetFileName(full)) ?? outcome.ToString()),
        };
    }

    private static string Tag(PictureFavorites store, FavoritesSnapshot snapshot, AIFunctionArguments arguments, string category, bool on)
    {
        var all = snapshot.Set(null) ?? [];
        if (!FavoriteToolArguments.TryNumbers(arguments, FavoritePicturesTool.NumbersArgument, all.Count, out var numbers, out string? bad))
        {
            return bad!;
        }

        if (numbers.Count == 0)
        {
            return FavoritesText.ToolTagNeedsNumbers;
        }

        int changed = 0;
        foreach (int number in numbers.Distinct())
        {
            var outcome = store.SetCategory(all[number - 1].FullPath, category, on);
            if (outcome == FavoriteOutcome.Done)
            {
                changed++;
            }
            else if (outcome != FavoriteOutcome.Unchanged)
            {
                return "Error: " + (FavoritesText.Refusal(outcome, category) ?? outcome.ToString());
            }
        }

        return FavoritesText.ToolTagged(category, changed, numbers.Distinct().Count() - changed, on);
    }
}

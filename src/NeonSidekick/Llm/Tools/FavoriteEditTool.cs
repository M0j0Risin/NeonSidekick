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

    /// <summary>
    /// Told each call that changed something (the result's line, and whether it marked or tagged one on: review #67, 2026-11-29, so a private
    /// conversation's note goes only with those), on the call's thread; the screen queues a notice. Never for a call that changed nothing.
    /// </summary>
    public Action<string, bool>? Marked { get; init; }

    public override string Name => ToolName;

    public override string Description => FavoritesText.EditToolDescription;

    public override JsonElement JsonSchema { get; } = ToolSchema.Parse(
        "{ \"type\": \"object\", \"properties\": { " +
        "\"action\": { \"type\": \"string\", \"enum\": [\"add\", \"tag\", \"untag\"], \"description\": \"add: mark a picture a favorite (with category, also tags it); tag/untag: put favorites in or take them out of a category.\" }, " +
        "\"path\": { \"type\": \"string\", \"description\": \"add: the picture, relative to the working directory or its full saved path.\" }, " +
        "\"numbers\": { \"type\": \"array\", \"items\": { \"type\": \"integer\" }, \"description\": \"tag/untag: favorites by their numbers in favorite_pictures' list of every favorite (no category).\" }, " +
        "\"names\": { \"type\": \"array\", \"items\": { \"type\": \"string\" }, \"description\": \"Optional, beside numbers: each one's file name from that list, in the same order, so a list that changed since is caught.\" }, " +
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

        var (result, changed, turnedOn) = action switch
        {
            "add" => Add(store, ReadPath(arguments), named),
            "tag" or "untag" when named is null => (FavoritesText.ToolTagNeedsCategory, 0, false),
            "tag" or "untag" => Tag(store, snapshot, arguments, named!, action == "tag"),
            _ => (FavoritesText.BadAction(action, "add, tag, untag"), 0, false),
        };
        if (changed > 0)
        {
            Marked?.Invoke(result, turnedOn);
        }

        return new(result);
    }

    private (string Text, int Changed, bool TurnedOn) Add(PictureFavorites store, string path, string? category)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return (FavoritesText.ToolAddNeedsPath, 0, false);
        }

        var files = FilesFor(path);
        var found = files.Resolve(path, forWrite: false, out string full);
        if (found != FileOutcome.Ok)
        {
            return (FileText.Error(found, files.Named(found, path), "mark"), 0, false);
        }

        if (!File.Exists(full) || !ImageFile.IsImagePath(full))
        {
            return (FavoritesText.ToolNotAPicture(path), 0, false);
        }

        if (!Viewer.PictureMenu.Markable(full))   // review #18: the temp folder by InTree, not a bare prefix
        {
            return (FavoritesText.ToolTemporary(Path.GetFileName(full)), 0, false);
        }

        var outcome = store.Add(full, category, out _);
        if (outcome == FavoriteOutcome.Done)
        {
            _ = store.FillLater();   // review #86: its fingerprint, as a mark at the PC gets
        }

        return outcome switch
        {
            FavoriteOutcome.Done => (FavoritesText.ToolAdded(Path.GetFileName(full), category), 1, true),
            FavoriteOutcome.Unchanged => (FavoritesText.ToolAlready(Path.GetFileName(full), category), 0, false),
            _ => ("Error: " + (FavoritesText.Refusal(outcome, Path.GetFileName(full)) ?? outcome.ToString()), 0, false),
        };
    }

    private static (string Text, int Changed, bool TurnedOn) Tag(PictureFavorites store, FavoritesSnapshot snapshot, AIFunctionArguments arguments, string category, bool on)
    {
        var all = snapshot.Set(null) ?? [];
        if (!FavoriteToolArguments.TryNumbers(arguments, FavoritePicturesTool.NumbersArgument, all.Count, out var numbers, out string? bad)
            || !FavoriteToolArguments.NamesMatch(arguments, numbers, all, out bad))
        {
            return (bad!, 0, false);
        }

        if (numbers.Count == 0)
        {
            return (FavoritesText.ToolTagNeedsNumbers, 0, false);
        }

        int changed = 0;
        var distinct = numbers.Distinct().ToList();
        for (int i = 0; i < distinct.Count; i++)
        {
            var outcome = store.SetCategory(all[distinct[i] - 1].FullPath, category, on);
            if (outcome == FavoriteOutcome.Done)
            {
                changed++;
            }
            else if (outcome != FavoriteOutcome.Unchanged)
            {
                string refusal = FavoritesText.Refusal(outcome, category) ?? outcome.ToString();
                // Review #7 (2026-11-29): the ones changed before it are saved, so said, not hidden behind the error.
                return changed == 0
                    ? ("Error: " + refusal, 0, false)
                    : (FavoritesText.ToolTaggedThenRefused(FavoritesText.ToolTagged(category, changed, i - changed, on), refusal), changed, on);
            }
        }

        return (FavoritesText.ToolTagged(category, changed, distinct.Count - changed, on), changed, on);
    }
}

using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Favorites;
using NeonSidekick.Files;

namespace NeonSidekick.Llm.Tools;

/// <summary>
/// <c>favorite_copy(category?, numbers?, folder?)</c> (2026-11-29, the picture favorites plan's "Model copy", gap review G25, G9): copies
/// favorites into the working folder (its root, or a folder there, made when missing), by the rules <c>/favorites copy</c> keeps (one flat
/// folder, a taken name numbered <c>cat-2.png</c> unless the same file is already there, nothing overwritten, <c>WriteGuard</c> on every
/// write). It asks every call (<see cref="_confirm"/>: the pane and the page at the screen, <c>--allow favorites</c> headless), naming the
/// count, the folder and how many are out of the model's reach today, since this is the one way such a favorite enters the sandbox. Refused
/// in a private conversation. A checkpointed write (<c>/undo</c> takes it back).
/// </summary>
public sealed class FavoriteCopyTool : FileTool
{
    public const string ToolName = "favorite_copy";
    public const string FolderArgument = "folder";

    private readonly Func<PictureFavorites> _store;
    private readonly Func<string, CancellationToken, Task<bool?>>? _confirm;
    private readonly Func<bool>? _isPrivate;

    /// <param name="confirm">The ask: true goes on, false is a no, null nobody could be asked; null itself refuses every call.</param>
    /// <param name="isPrivate">Whether the conversation is private now (refused then, as <c>copy_file</c> out of the images folder is).</param>
    public FavoriteCopyTool(WorkingDirectory files, Func<PictureFavorites> store, Func<string, CancellationToken, Task<bool?>>? confirm, WorkingDirectory? images = null, Func<bool>? isPrivate = null) : base(files, images)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _confirm = confirm;
        _isPrivate = isPrivate;
    }

    /// <summary>Appended to the "nobody could be asked" answer (headless: the <c>--allow</c> entry that allows it).</summary>
    public string NotAskedTail { get; init; } = "";

    public override string Name => ToolName;

    public override string Description => FavoritesText.CopyToolDescription;

    public override JsonElement JsonSchema { get; } = ToolSchema.Parse(
        "{ \"type\": \"object\", \"properties\": { " +
        "\"category\": { \"type\": \"string\", \"description\": \"One of the user's categories; leave out for every favorite.\" }, " +
        "\"numbers\": { \"type\": \"array\", \"items\": { \"type\": \"integer\" }, \"description\": \"Only these favorites, by their numbers in favorite_pictures' list of the same category.\" }, " +
        "\"names\": { \"type\": \"array\", \"items\": { \"type\": \"string\" }, \"description\": \"Optional, beside numbers: each one's file name from that list, in the same order, so a list that changed since is caught.\" }, " +
        "\"folder\": { \"type\": \"string\", \"description\": \"A folder in the working directory to copy into (made when missing); leave out for its root.\" } " +
        "} }");

    protected override async ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        if (_isPrivate?.Invoke() == true)
        {
            return FileText.CopyPrivatePicture;
        }

        string? category = FavoriteToolArguments.Category(arguments);
        var snapshot = _store().Snapshot();
        if (FavoriteToolArguments.SetOf(snapshot, category, out string? refusal) is not { } set)
        {
            return refusal;
        }

        if (!FavoriteToolArguments.TryNumbers(arguments, FavoritePicturesTool.NumbersArgument, set.Count, out var numbers, out string? bad)
            || !FavoriteToolArguments.NamesMatch(arguments, numbers, set, out bad))
        {
            return bad;
        }

        var chosen = numbers.Count > 0 ? numbers.Distinct().Select(n => set[n - 1]).ToList() : set.ToList();
        string asked = MentionName.Unquoted(ToolArguments.ReadString(arguments, FolderArgument));   // "Trips" in plain quotes is Trips
        if (Files.MentionRefusal(asked, FolderArgument) is { } mentioned)
        {
            return mentioned;   // before the trim below takes @"my docs"'s quotes off
        }

        string folder = asked.Trim().Trim('"').Replace('\\', '/').TrimEnd('/');
        folder = folder is "." ? "" : folder;
        if (folder.Length > 0 && Files.Resolve(folder, forWrite: true, out _) is var where && where != FileOutcome.Ok)
        {
            return FileText.Error(where, Files.Named(where, folder), "copy into");
        }

        var (present, outOfReach) = await Task.Run(() =>
        {
            var there = chosen.Where(i => File.Exists(i.FullPath)).ToList();
            int far = there.Count(i => FilesFor(i.FullPath).Resolve(i.FullPath, forWrite: false, out _) != FileOutcome.Ok);
            return (there, far);
        }, cancellationToken).ConfigureAwait(false);
        int missing = chosen.Count - present.Count;
        if (present.Count == 0)
        {
            return "Error: " + FavoritesText.AllMissing(chosen.Count);
        }

        string name = category is null ? FavoritesText.AllFavorites : snapshot.Category(category)?.Name ?? category;
        string shown = folder.Length == 0 ? FavoritesText.TheWorkingFolder : folder;
        if (_confirm is null || await _confirm(FavoritesText.CopyQuestion(name, present.Count, shown, outOfReach), cancellationToken).ConfigureAwait(false) is not { } answer)
        {
            return FavoritesText.CopyNotAsked + NotAskedTail;
        }

        if (!answer)
        {
            return FavoritesText.CopyDeclined;
        }

        var result = await Task.Run(() => App.ChatScreen.CopyInto(Files, folder, present, cancellationToken), cancellationToken).ConfigureAwait(false);
        return result.Error ?? FavoritesText.CopySummary(name, null, result.Copied, result.Already, result.Renamed, missing + result.Unread, shown, result.NoName);
    }
}

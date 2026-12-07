using NeonSidekick.Files;

namespace NeonSidekick.Favorites;

/// <summary>
/// The favorites as the model's <c>delete</c> and <c>move</c> see them (2026-11-29, review #38 and #56): a delete refuses a favorite, a folder
/// holding one, and everything while the favorites can't be read; a move refuses to replace a favorite and takes a moved favorite's mark along.
/// The screen builds it over its store, headless over its own; null (a bot, a test) leaves the tools as they were.
/// </summary>
/// <param name="Snapshot">The favorites now (the screen's <c>FavoritesSnapshotNow</c>: <see cref="FavoritesSnapshot.Unknown"/> when unreadable).</param>
/// <param name="Store">The store a move repoints, or null when there is none.</param>
public sealed record FavoriteFileHooks(Func<FavoritesSnapshot> Snapshot, Func<PictureFavorites?> Store)
{
    /// <summary>
    /// The refusal a delete of <paramref name="full"/> meets (2026-12-06, review #12: the model's delete refused a favorite, <c>/delete</c> and the
    /// tree's Del didn't): a favorite, a folder holding one, or anything while the favorites can't be read; the bare line, null to go ahead (a
    /// path that is neither file nor folder too). The tool adds its own prefix.
    /// </summary>
    public string? DeleteRefusal(string full)
    {
        ArgumentNullException.ThrowIfNull(full);
        bool folder = Directory.Exists(full);
        if (!folder && !File.Exists(full))
        {
            return null;
        }

        var guard = Guard(full, folder);
        if (guard == FavoriteGuard.None)
        {
            return null;
        }

        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(full));
        return folder && guard == FavoriteGuard.Favorite ? FavoritesText.DeleteFolderRefusedLine(name) : FavoritesText.DeleteGuardLine(guard, name);
    }

    /// <summary>What a delete of the file or folder at <paramref name="fullPath"/> must keep. Never throws.</summary>
    public FavoriteGuard Guard(string fullPath, bool isDirectory)
    {
        FavoritesSnapshot snapshot;
        try
        {
            snapshot = Snapshot();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Diagnostics.DiagnosticLog.Warn(FavoritesText.Category, $"The favorites could not be read: {ex.Message}");
            return FavoriteGuard.Unsure;
        }

        if (!isDirectory)
        {
            return snapshot.Guard(fullPath);
        }

        if (!snapshot.Sure)
        {
            return FavoriteGuard.Unsure;
        }

        string folder = Path.TrimEndingDirectorySeparator(fullPath) + Path.DirectorySeparatorChar;
        var comparison = CaseRule.Comparison(fullPath);
        return snapshot.Items.Any(i => i.FullPath.StartsWith(folder, comparison)) ? FavoriteGuard.Favorite : FavoriteGuard.None;
    }

    /// <summary>A move done: a moved favorite (or every favorite under a moved folder) points at its new place. Never throws.</summary>
    public void Moved(string fromFull, string toFull, bool isDirectory)
    {
        try
        {
            if (Store() is not { } store)
            {
                return;
            }

            var outcome = isDirectory ? store.RepointUnder(fromFull, toFull) : store.Follow(fromFull, toFull);
            if (outcome is not (FavoriteOutcome.Done or FavoriteOutcome.Unchanged or FavoriteOutcome.NotFound))
            {
                Diagnostics.DiagnosticLog.Warn(FavoritesText.Category, $"A moved favorite could not follow its file: {outcome}");
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Diagnostics.DiagnosticLog.Warn(FavoritesText.Category, $"A moved favorite could not follow its file: {ex.Message}");
        }
    }
}

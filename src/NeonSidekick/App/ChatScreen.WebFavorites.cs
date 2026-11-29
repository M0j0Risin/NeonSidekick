using System.Net;
using NeonSidekick.Favorites;
using NeonSidekick.Files;
using NeonSidekick.WebUi;

namespace NeonSidekick.App;

/// <summary>
/// The page's side of the picture favorites (2026-11-29, the picture favorites plan's phase 7): the overlay's ☆/★ and 🏷️ by the screen's own
/// path for an id (a picture it holds) or a key (a favorite the store holds), the Favorites sheet's rows and tiles, its Attach (G22: only the
/// page's free places), and the marks the snapshot and the <c>favorites</c> event carry (G13, X2), published from the session's tick when they
/// changed. A Kestrel thread for the requests; the store is locked and the snapshot cached, so none of it waits on the screen.
/// </summary>
internal sealed partial class ChatScreen
{
    // The last marks published: their keys and categories joined, so the tick sends only a change.
    private string? _webFavoritesSent;

    /// <summary>Whether a picture the screen holds may be marked from the page (G28): a lasting file, not page-only, not a temporary copy.</summary>
    private static bool Markable(string? fullPath, bool webOnly) =>
        fullPath is not null && !webOnly && !fullPath.StartsWith(PictureTempFolder, StringComparison.OrdinalIgnoreCase);

    /// <summary>The marks now (any thread): every favorite's key, the categories in order, and each favorite's categories by key.</summary>
    private WebFavoriteMarks WebFavoriteMarksNow()
    {
        var snapshot = FavoritesSnapshotNow();
        var tags = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var item in snapshot.Items)
        {
            tags.TryAdd(WebPictureKey.Of(item.FullPath), item.Favorite.Categories);
        }

        return new WebFavoriteMarks([.. tags.Keys], [.. snapshot.Categories.Select(c => c.Name)], tags);
    }

    /// <summary>The session's tick: the marks published when they changed (a mark at the PC, a window's F, a hand edit, a profile switch).</summary>
    private void WebFavoritesTick()
    {
        WebFavoriteMarks marks;
        try
        {
            marks = WebFavoriteMarksNow();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return;
        }

        string key = string.Join("|", marks.Categories) + "#" + string.Join(",", marks.Tags.Select(t => t.Key + ":" + string.Join("/", t.Value)));
        if (key == Volatile.Read(ref _webFavoritesSent))
        {
            return;
        }

        Volatile.Write(ref _webFavoritesSent, key);
        _webUi.PublishFavorites();
    }

    // The path behind a page's id (a picture the screen holds) or key (a favorite); null with a reason when there is none to mark.
    private string? WebFavoritePath(int id, string? key, out string? refusal)
    {
        refusal = null;
        if (key is not null)
        {
            var found = FavoritesSnapshotNow().Items.FirstOrDefault(i => WebPictureKey.Of(i.FullPath) == key);
            refusal = found is null ? WebUiText.PictureNotHere : null;
            return found?.FullPath;
        }

        lock (_pictures)
        {
            if (id < 0 || id >= _pictures.Count || _webDeleted.Contains(id))
            {
                refusal = WebUiText.PictureNotHere;
                return null;
            }

            var source = _pictures[id];
            if (!Markable(source.FullPath, source.WebOnly))
            {
                refusal = WebUiText.PictureNotMarkable;
                return null;
            }

            return source.FullPath;
        }
    }

    private WebReply WebToggleFavorite(WebFavoriteToggle request, IPAddress? remote)
    {
        if (WebFavoritePath(request.Id, request.Key, out string? refusal) is not { } path)
        {
            return new WebReply(WebOutcome.NotFound, refusal);
        }

        var outcome = FavoritesNow().Toggle(path, out bool favorite);
        if (outcome is not (FavoriteOutcome.Done or FavoriteOutcome.Unchanged))
        {
            return new WebReply(WebOutcome.Refused, FavoritesText.Refusal(outcome, Path.GetFileName(path)) ?? outcome.ToString());
        }

        WebFavoritesTick();
        string said = favorite ? FavoritesText.Marked(Path.GetFileName(path)) : FavoritesText.Unmarked(Path.GetFileName(path));
        Diagnostics.DiagnosticLog.Info(WebUiCategory, WebUiText.FavoriteLogLine(said, remote));
        return new WebReply(WebOutcome.Ok, said);
    }

    private WebReply WebSetFavoriteCategory(WebFavoriteCategory request, IPAddress? remote)
    {
        if (WebFavoritePath(request.Id, request.Key, out string? refusal) is not { } path)
        {
            return new WebReply(WebOutcome.NotFound, refusal);
        }

        // An existing category only (G34): a vanished name says so, never made again.
        var outcome = FavoritesNow().SetCategory(path, request.Name.Trim(), request.On);
        if (outcome is not (FavoriteOutcome.Done or FavoriteOutcome.Unchanged))
        {
            return new WebReply(outcome == FavoriteOutcome.NotFound ? WebOutcome.NotFound : WebOutcome.Refused, FavoritesText.Refusal(outcome, request.Name) ?? outcome.ToString());
        }

        WebFavoritesTick();
        return new WebReply(WebOutcome.Ok, request.On ? FavoritesText.Tagged(Path.GetFileName(path), request.Name.Trim()) : FavoritesText.Untagged(Path.GetFileName(path), request.Name.Trim()));
    }

    /// <summary>The sheet's rows (R5): no bytes; a missing file is read once here, off the screen's thread.</summary>
    private WebFavoritesView WebFavoritesView()
    {
        var snapshot = FavoritesSnapshotNow();
        var categories = snapshot.Categories.Select(c => new WebFavoriteCategoryView(c.Name, c.Note, snapshot.Set(c.Name)?.Count ?? 0)).ToList();
        var items = new List<WebFavoriteItem>(snapshot.Items.Count);
        foreach (var item in snapshot.Set(null) ?? [])
        {
            string key = WebPictureKey.Of(item.FullPath);
            items.Add(new WebFavoriteItem(key, item.Name, item.Favorite.Categories, item.Favorite.Note, !File.Exists(item.FullPath),
                WebUiSession.FavoritePictureAddress(key, "thumb"), WebUiSession.FavoritePictureAddress(key, "mid")));
        }

        return new WebFavoritesView(categories, items);
    }

    private WebPictureSource? WebFavoritePicture(string key)
    {
        var found = FavoritesSnapshotNow().Items.FirstOrDefault(i => WebPictureKey.Of(i.FullPath) == key);
        return found is null || !File.Exists(found.FullPath) ? null : new WebPictureSource(found.Name, found.FullPath, null, Pdf.PdfHtml.ImageMediaType(found.FullPath) ?? "application/octet-stream");
    }

    /// <summary>
    /// The sheet's Clear (2026-11-29, <c>/favorites clear</c>): the page's two taps are its yes, so it clears at once (Kestrel's thread; nothing
    /// written to the transcript, as the history's clear). The page reads the notice; the PC gets a flash and the log who asked. The windows'
    /// marks and the sheet follow from the store's <c>Changed</c>.
    /// </summary>
    private WebReply WebClearFavorites(WebFavoritesClear request, IPAddress? remote)
    {
        var store = FavoritesNow();
        var snapshot = store.Snapshot();
        string? category = request.Category?.Trim();
        if (category is not null)
        {
            if (snapshot.Category(category) is not { } found)
            {
                return new WebReply(WebOutcome.NotFound, FavoritesText.NoSuchCategory(category, snapshot.Categories.Select(c => c.Name).ToList()));
            }

            category = found.Name;
        }

        int unmarked, kept = 0;
        var outcome = category is null ? store.ClearAll(out unmarked) : store.ClearCategory(category, out unmarked, out kept);
        if (outcome == FavoriteOutcome.Unchanged)
        {
            return new WebReply(WebOutcome.Ok, FavoritesText.NothingToClear(category));
        }

        if (outcome != FavoriteOutcome.Done)
        {
            return new WebReply(WebOutcome.Refused, FavoritesText.Refusal(outcome, category ?? FavoritesCommand.AllWord) ?? outcome.ToString());
        }

        string said = FavoritesText.Cleared(category, unmarked, kept);
        _webUi.FlashPc(WebUiText.FavoritesClearedFlash(said));
        Diagnostics.DiagnosticLog.Info(WebUiCategory, WebUiText.FavoriteLogLine(said, remote));
        return new WebReply(WebOutcome.Ok, said);
    }

    /// <summary>
    /// The sheet's Attach (G22, L1): the set's present pictures loaded and held for the page's next message, as many as it has places for; the
    /// reply says how many of how many. <c>random</c> holds one at random.
    /// </summary>
    private WebReply WebAttachFavorites(WebFavoritesAttach request, IPAddress? remote)
    {
        var snapshot = FavoritesSnapshotNow();
        IReadOnlyList<FavoriteItem> set;
        if (request.Key is { } key)
        {
            set = snapshot.Items.Where(i => WebPictureKey.Of(i.FullPath) == key).ToList();
        }
        else
        {
            string? category = string.IsNullOrWhiteSpace(request.Category) ? null : request.Category.Trim();
            if (category is not null && snapshot.Category(category) is null)
            {
                return new WebReply(WebOutcome.NotFound, FavoritesText.NoSuchCategory(category, snapshot.Categories.Select(c => c.Name).ToList()));
            }

            set = snapshot.Set(category) ?? [];
        }

        var present = set.Where(i => File.Exists(i.FullPath)).ToList();
        if (request.Random && FavoritesCommand.Pick(present, Random.Shared) is { } one)
        {
            present = [one];
        }

        if (present.Count == 0)
        {
            return new WebReply(WebOutcome.NotFound, set.Count == 0 ? FavoritesText.NoneYetError : FavoritesText.AllMissing(set.Count));
        }

        var loaded = new List<(string Path, ImageAttachment Picture)>(Math.Min(present.Count, WebUiSession.MaxHeldPerPage));
        foreach (var item in present)
        {
            if (loaded.Count >= WebUiSession.MaxHeldPerPage)
            {
                break;
            }

            if (ImageFile.Load(item.FullPath, out _) is { } picture)
            {
                loaded.Add((item.FullPath, picture));
            }
        }

        int taken = _webUi.HoldFavorites(request.Page, loaded);
        Diagnostics.DiagnosticLog.Info(WebUiCategory, WebUiText.FavoriteLogLine(FavoritesText.PageAttached(taken, present.Count), remote));
        return taken == 0
            ? new WebReply(WebOutcome.Refused, WebUiText.AttachFull)
            : new WebReply(WebOutcome.Ok, FavoritesText.PageAttached(taken, present.Count));
    }
}

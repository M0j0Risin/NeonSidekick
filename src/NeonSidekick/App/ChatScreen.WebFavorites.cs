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
    /// <summary>
    /// The page's view of one snapshot (review #66/#47, 2026-11-29): its marks and each favorite by key, built once per snapshot instance. The
    /// store's cache hands back the same instance until a save or a hand edit, so any change (a note, an order, a tag) is a new one.
    /// </summary>
    private sealed record WebFavoritesCache(FavoritesSnapshot Snapshot, WebFavoriteMarks Marks, IReadOnlyDictionary<string, FavoriteItem> ByKey);

    private WebFavoritesCache? _webFavoritesCache;

    // The snapshot the tick last published, so it sends only a change.
    private FavoritesSnapshot? _webFavoritesSent;

    // Keys the sheet has served and their paths (review #68, 2026-11-29): an unmarked picture still open in the page's overlay resolves for its
    // Open original and a mark again. Only paths the sheet served; bounded, and kept per profile.
    private readonly Dictionary<string, string> _webServedKeys = new(StringComparer.Ordinal);
    private string? _webServedProfile;
    private const int MaxServedKeys = 4096;

    /// <summary>Whether a picture the screen holds may be marked from the page (G28): a lasting file, not page-only, not a temporary copy.</summary>
    private static bool Markable(string? fullPath, bool webOnly) =>
        fullPath is not null && !webOnly && Viewer.PictureMenu.Markable(fullPath);   // review #18: the temp folder by InTree, not a bare prefix

    /// <summary>The page's view of the favorites now (any thread), from the cache while the snapshot is the same instance.</summary>
    private WebFavoritesCache WebFavoritesNow()
    {
        var snapshot = FavoritesSnapshotNow();
        if (Volatile.Read(ref _webFavoritesCache) is { } cached && ReferenceEquals(cached.Snapshot, snapshot))
        {
            return cached;
        }

        var byKey = new Dictionary<string, FavoriteItem>(StringComparer.Ordinal);
        var tags = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var item in snapshot.Items)
        {
            string key = WebPictureKey.Of(item.FullPath);
            if (byKey.TryAdd(key, item))
            {
                tags[key] = item.Favorite.Categories;
            }
        }

        var fresh = new WebFavoritesCache(snapshot, new WebFavoriteMarks([.. tags.Keys], [.. snapshot.Categories.Select(c => c.Name)], tags), byKey);
        Volatile.Write(ref _webFavoritesCache, fresh);
        return fresh;
    }

    /// <summary>The marks now (any thread): every favorite's key, the categories in order, and each favorite's categories by key.</summary>
    private WebFavoriteMarks WebFavoriteMarksNow() => WebFavoritesNow().Marks;

    /// <summary>
    /// The session's tick: the marks published when the snapshot changed (a mark at the PC, a window's F, a hand edit, a profile switch); no
    /// hashing while idle (review #66). A snapshot that isn't sure (an unreadable file) is never published: it would read as none.
    /// </summary>
    private void WebFavoritesTick()
    {
        WebFavoritesCache view;
        try
        {
            view = WebFavoritesNow();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return;
        }

        if (!view.Snapshot.Sure || ReferenceEquals(view.Snapshot, Volatile.Read(ref _webFavoritesSent)))
        {
            return;
        }

        Volatile.Write(ref _webFavoritesSent, view.Snapshot);
        _webUi.PublishFavorites();
    }

    // A key's path: a favorite's, else one the sheet served this profile (#68).
    private string? WebKeyPath(string key)
    {
        if (WebFavoritesNow().ByKey.TryGetValue(key, out var item))
        {
            return item.FullPath;
        }

        lock (_webServedKeys)
        {
            return _webServedProfile == _settings.ProfileDirectory && _webServedKeys.TryGetValue(key, out string? path) ? path : null;
        }
    }

    // The keys the sheet serves, remembered for #68.
    private void RememberServed(IEnumerable<(string Key, string Path)> served)
    {
        lock (_webServedKeys)
        {
            if (_webServedProfile != _settings.ProfileDirectory || _webServedKeys.Count > MaxServedKeys)
            {
                _webServedKeys.Clear();
                _webServedProfile = _settings.ProfileDirectory;
            }

            foreach (var (key, path) in served)
            {
                _webServedKeys[key] = path;
            }
        }
    }

    // The path behind a page's id (a picture the screen holds) or key (a favorite); null with a reason when there is none to mark.
    private string? WebFavoritePath(int id, string? key, out string? refusal)
    {
        refusal = null;
        if (key is not null)
        {
            string? path = WebKeyPath(key);
            refusal = path is null || !File.Exists(path) ? WebUiText.PictureNotHere : null;
            return refusal is null ? path : null;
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

        var store = FavoritesNow();
        var outcome = store.Toggle(path, out bool favorite);
        if (outcome is not (FavoriteOutcome.Done or FavoriteOutcome.Unchanged))
        {
            return new WebReply(WebOutcome.Refused, FavoritesText.Refusal(outcome, Path.GetFileName(path)) ?? outcome.ToString());
        }

        WebFavoritesTick();
        if (favorite && outcome == FavoriteOutcome.Done)
        {
            _ = store.FillLater();   // review #86: its fingerprint, as a mark at the PC gets
        }

        string said = favorite ? FavoritesText.Marked(Path.GetFileName(path)) : FavoritesText.Unmarked(Path.GetFileName(path));
        if (favorite && _private.IsPrivate)
        {
            said += " " + FavoritesText.PrivateMarkNote;   // review #21, as the PC says it
        }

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
        var store = FavoritesNow();
        var outcome = store.SetCategory(path, request.Name.Trim(), request.On);
        if (outcome is not (FavoriteOutcome.Done or FavoriteOutcome.Unchanged))
        {
            return new WebReply(outcome == FavoriteOutcome.NotFound ? WebOutcome.NotFound : WebOutcome.Refused, FavoritesText.Refusal(outcome, request.Name) ?? outcome.ToString());
        }

        WebFavoritesTick();
        if (request.On && outcome == FavoriteOutcome.Done)
        {
            _ = store.FillLater();   // review #86
        }

        string said = request.On ? FavoritesText.Tagged(Path.GetFileName(path), request.Name.Trim()) : FavoritesText.Untagged(Path.GetFileName(path), request.Name.Trim());
        return new WebReply(WebOutcome.Ok, request.On && _private.IsPrivate ? said + " " + FavoritesText.PrivateMarkNote : said);   // review #21
    }

    /// <summary>The sheet's rows (R5): no bytes; a missing file is read once here, off the screen's thread.</summary>
    private WebFavoritesView WebFavoritesView()
    {
        var snapshot = FavoritesSnapshotNow();
        var categories = snapshot.Categories.Select(c => new WebFavoriteCategoryView(c.Name, c.Note, snapshot.Set(c.Name)?.Count ?? 0)).ToList();
        var items = new List<WebFavoriteItem>(snapshot.Items.Count);
        var served = new List<(string, string)>(snapshot.Items.Count);
        foreach (var item in snapshot.Set(null) ?? [])
        {
            string key = WebPictureKey.Of(item.FullPath);
            items.Add(new WebFavoriteItem(key, item.Name, item.Favorite.Categories, item.Favorite.Note, !File.Exists(item.FullPath),
                WebUiSession.FavoritePictureAddress(key, "thumb"), WebUiSession.FavoritePictureAddress(key, "mid"), WebUiSession.FavoritePictureAddress(key, "full")));
            served.Add((key, item.FullPath));
        }

        RememberServed(served);
        return new WebFavoritesView(categories, items);
    }

    private WebPictureSource? WebFavoritePicture(string key)
    {
        string? path = WebKeyPath(key);   // #68: an unmarked one the sheet served still opens
        return path is null || !File.Exists(path) ? null : new WebPictureSource(Path.GetFileName(path), path, null, Pdf.PdfHtml.ImageMediaType(path) ?? "application/octet-stream");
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
        var view = WebFavoritesNow();
        var snapshot = view.Snapshot;
        IReadOnlyList<FavoriteItem> set;
        string? category = null;
        if (request.Key is { } key)
        {
            set = view.ByKey.TryGetValue(key, out var item) ? [item] : [];
        }
        else
        {
            category = string.IsNullOrWhiteSpace(request.Category) ? null : request.Category.Trim();
            if (category is not null && snapshot.Category(category) is not { } found)
            {
                return new WebReply(WebOutcome.NotFound, FavoritesText.NoSuchCategory(category, snapshot.Categories.Select(c => c.Name).ToList()));
            }
            else if (category is not null)
            {
                category = snapshot.Category(category)!.Name;
            }

            set = snapshot.Set(category) ?? [];
        }

        var present = set.Where(i => File.Exists(i.FullPath)).ToList();
        // Random.Shared, not the screen's seeded _random: this is a Kestrel thread, and a Random isn't thread-safe (review #76).
        if (request.Random && FavoritesCommand.Pick(present, Random.Shared) is { } one)
        {
            present = [one];
        }

        if (present.Count == 0)
        {
            // Review #64 (2026-11-29): the reason that fits what was asked for.
            string reason = set.Count > 0 ? FavoritesText.AllMissing(set.Count)
                : request.Key is not null ? WebUiText.PictureNotHere
                : category is not null ? FavoritesText.EmptyCategory(category)
                : FavoritesText.NoneYetError;
            return new WebReply(WebOutcome.NotFound, reason);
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

        if (loaded.Count == 0)
        {
            return new WebReply(WebOutcome.Refused, FavoritesText.NoneReadable);   // review #33: none would load
        }

        int taken = _webUi.HoldFavorites(request.Page, loaded, out int tooLarge);
        Diagnostics.DiagnosticLog.Info(WebUiCategory, WebUiText.FavoriteLogLine(FavoritesText.PageAttached(taken, present.Count), remote));
        return taken > 0 ? new WebReply(WebOutcome.Ok, FavoritesText.PageAttached(taken, present.Count))
            : tooLarge > 0 ? new WebReply(WebOutcome.Refused, FavoritesText.PageAttachTooLarge(tooLarge))
            : new WebReply(WebOutcome.Refused, WebUiText.AttachFull);
    }
}

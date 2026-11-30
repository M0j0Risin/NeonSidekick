using System.Net;
using System.Text.Json;
using NeonSidekick.Diagnostics;
using NeonSidekick.Files;

namespace NeonSidekick.WebUi;

/// <summary>
/// The page's picture favorites (2026-11-29, the picture favorites plan's phase 7): the overlay's ☆/★ and 🏷️, the Favorites sheet and its
/// Attach. The screen fills the hooks; every path stays the screen's (an id the feed or strip holds, or a key the store holds).
/// </summary>
public sealed partial class WebUiSession
{
    /// <summary>The screen's ☆/★ for a picture it holds or a favorite's key; null: no marks.</summary>
    public Func<WebFavoriteToggle, IPAddress?, WebReply>? FavoriteToggle { get; set; }

    /// <summary>The screen's 🏷️ for a picture or favorite; null: no categories.</summary>
    public Func<WebFavoriteCategory, IPAddress?, WebReply>? FavoriteCategorySet { get; set; }

    /// <summary>The sheet's rows; null: no sheet.</summary>
    public Func<WebFavoritesView?>? FavoritesNow { get; set; }

    /// <summary>A favorite's picture by key; null: none served.</summary>
    public Func<string, WebPictureSource?>? FavoritePictureOf { get; set; }

    /// <summary>The sheet's Attach; null: none.</summary>
    public Func<WebFavoritesAttach, IPAddress?, WebReply>? FavoritesAttachNow { get; set; }

    /// <summary>The sheet's Clear (2026-11-29); null: none.</summary>
    public Func<WebFavoritesClear, IPAddress?, WebReply>? FavoritesClearNow { get; set; }

    /// <summary>The marks the snapshot and the <c>favorites</c> event carry (G13, X2); null: none.</summary>
    public Func<WebFavoriteMarks?>? FavoriteMarksNow { get; set; }

    /// <summary>The address a favorite's tile is served at: <c>/api/favorites/picture/&lt;run&gt;/&lt;key&gt;/&lt;size&gt;</c>.</summary>
    public static string FavoritePictureAddress(string key, string size) =>
        WebUiHost.FavoritePicturePrefix + s_pictureRun + "/" + key + "/" + size;

    public WebReply ToggleFavorite(WebFavoriteToggle request, IPAddress? remote)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (FavoriteToggle is not { } toggle || !Known(request.Id, request.Key))
        {
            return new WebReply(WebOutcome.NotFound, WebUiText.PictureNotHere);
        }

        return toggle(request, remote);
    }

    public WebReply SetFavoriteCategory(WebFavoriteCategory request, IPAddress? remote)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (FavoriteCategorySet is not { } set || !Known(request.Id, request.Key) || string.IsNullOrWhiteSpace(request.Name))
        {
            return new WebReply(WebOutcome.NotFound, WebUiText.PictureNotHere);
        }

        return set(request, remote);
    }

    public WebFavoritesView? Favorites()
    {
        try
        {
            return FavoritesNow?.Invoke();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            DiagnosticLog.Debug(Category, "Web UI: the favorites could not be read: " + e.Message);
            return null;
        }
    }

    public WebPictureSource? FavoritePicture(string key) => WebPictureKey.IsKey(key) ? FavoritePictureOf?.Invoke(key) : null;

    public WebReply AttachFavorites(WebFavoritesAttach request, IPAddress? remote)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!WebVideoPlayer.IsId(request.Page) || FavoritesAttachNow is not { } attach)
        {
            return new WebReply(WebOutcome.NotFound, WebUiText.BadRequest);
        }

        return attach(request, remote);
    }

    /// <summary>
    /// The sheet's Clear (2026-11-29): a given category must be a non-blank name of at most the store's length (the screen checks it is one);
    /// null or absent is every favorite.
    /// </summary>
    public WebReply ClearFavorites(WebFavoritesClear request, IPAddress? remote)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (FavoritesClearNow is not { } clear
            || (request.Category is { } named && (string.IsNullOrWhiteSpace(named) || named.Length > NeonSidekick.Favorites.PictureFavorites.MaxCategoryName || named.Any(char.IsControl))))
        {
            return new WebReply(WebOutcome.NotFound, WebUiText.BadRequest);
        }

        return clear(request, remote);
    }

    /// <summary>The favorites changed (the store's <c>Changed</c>, any thread): every page's marks replaced whole.</summary>
    public void PublishFavorites()
    {
        if (FavoriteMarksNow?.Invoke() is not { } marks)
        {
            return;
        }

        Events.Publish(new WebEvent("favorites", new Lazy<string>(JsonSerializer.Serialize(marks, WebUiJsonContext.Default.WebFavoriteMarks))));
    }

    /// <summary>
    /// A page's favorites held as chips for its next message (G22, L1): only the places it has free (its own photos never pushed out) and the
    /// bytes left under <see cref="MaxHeldBytes"/>; each sent as "from &lt;path&gt;". The count taken; the page gets its chips. A picture over
    /// the bytes left is passed over, not the end (review #33, 2026-11-29: a smaller one after it still fits), and counted in
    /// <paramref name="tooLarge"/>.
    /// </summary>
    public int HoldFavorites(string page, IReadOnlyList<(string Path, ImageAttachment Picture)> pictures, out int tooLarge)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        ExpireHeld();
        int taken = 0;
        tooLarge = 0;
        long expires = Later();
        lock (_linesGate)
        {
            foreach (var (path, picture) in pictures)
            {
                if (_held.Count(h => h.Page == page) >= MaxHeldPerPage)
                {
                    break;
                }

                if (HeldBytesLocked() + picture.Bytes.LongLength > MaxHeldBytes)
                {
                    tooLarge++;
                    continue;
                }

                _held.Add(new WebHeldAttachment(WebVideoPlayer.NewId(), WebAttachKind.Picture, picture.Bytes, picture with { Path = path }, WebAttachSniff.Thumb(picture), page)
                {
                    Expires = expires,
                    MediaType = picture.MediaType,
                    Epoch = _heldEpoch,
                    Saved = path,
                    Favorite = true,
                });
                taken++;
            }
        }

        PublishChips(page);
        return taken;
    }

    // An id the feed or strip holds, or a well-formed key (the screen looks it up in the store).
    private bool Known(int id, string? key) =>
        key is not null ? WebPictureKey.IsKey(key) : id >= 0 && (Feed.Holds(id) || (StripHolds?.Invoke(id) ?? false));
}

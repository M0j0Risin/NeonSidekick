using System.Security.Cryptography;
using System.Text;

namespace NeonSidekick.WebUi;

/// <summary>
/// A picture's file as the page knows it (later on 2026-10-15, the user's ask: the page follows the picture the PC points at): the first 16 hex
/// characters of SHA-256 over its full path folded as the favorites match paths (<see cref="Favorites.PictureFavorites.Key"/>: by the folder's
/// own case rule, review #48, 2026-11-29; it was upper-cased on Windows alone), so the page matches the strip's picture, the transcript's, the
/// viewer's and a favorite by file without ever seeing a path. Pure but for the case rule's cached probe.
/// </summary>
public static class WebPictureKey
{
    public static string Of(string fullPath)
    {
        ArgumentNullException.ThrowIfNull(fullPath);
        string path = Favorites.PictureFavorites.Key(fullPath);

        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(Encoding.UTF8.GetBytes(path), hash);
        return Convert.ToHexStringLower(hash[..8]);
    }

    /// <summary>Whether <paramref name="text"/> has a key's shape (16 lower-case hex characters), as a page sends one back (2026-11-29).</summary>
    public static bool IsKey(string? text) =>
        text is { Length: 16 } && text.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}

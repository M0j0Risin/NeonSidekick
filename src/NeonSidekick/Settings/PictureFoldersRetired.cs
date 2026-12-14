using System.Text.Json;
using NeonSidekick.Images;

namespace NeonSidekick.Settings;

/// <summary>
/// The five picture-folder settings retired on 2026-12-13 (Item #2 of 2b13ccb0: the folders fixed as <c>camera</c>, <c>screen</c>, <c>pasted</c>,
/// <c>render</c> and <c>comfy</c>), read off a profile.json's own text once (2026-12-14, review #11): a profile that had set one elsewhere, or empty
/// (the images folder itself), keeps its old pictures there, where <i>Keep in sessions</i> and the purges no longer look. Each such folder is said
/// once, as a start notice; no file is moved. The next save drops the retired key, so the notice never comes back. Read only: the data is untouched.
/// </summary>
public static class PictureFoldersRetired
{
    /// <summary>Each retired key, the fixed folder it became and what it holds (the notice's words). Pinned by the keys' names.</summary>
    public static readonly IReadOnlyList<(string Key, string Folder, string What)> Keys =
    [
        ("CameraOutputFolder", AppSettingsData.CameraFolderName, ImageText.RetiredCameraWhat),
        ("ScreenOutputFolder", AppSettingsData.ScreenFolderName, ImageText.RetiredScreenWhat),
        ("PastedImagesFolder", AppSettingsData.PastedFolderName, ImageText.RetiredPastedWhat),
        ("RenderOutputFolder", AppSettingsData.RenderFolderName, ImageText.RetiredRenderWhat),
        ("ComfyOutputFolder", AppSettingsData.ComfyFolderName, ImageText.RetiredComfyWhat),
    ];

    /// <summary>
    /// The notices for <paramref name="json"/> (a profile.json's text) of <paramref name="profile"/>: one per retired key whose value names a folder
    /// other than the fixed one, its segments compared as the settings compared them (trimmed, <c>\</c> as <c>/</c>, case ignored). None for a
    /// file that doesn't read, or holds none. Pure.
    /// </summary>
    public static IReadOnlyList<string> Notices(string json, string profile)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(profile);
        var lines = new List<string>();
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return lines;
            }

            foreach (var (key, folder, what) in Keys)
            {
                if (document.RootElement.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
                    && !string.Equals(Normalized(value.GetString() ?? ""), folder, StringComparison.OrdinalIgnoreCase))
                {
                    lines.Add(ImageText.RetiredPictureFolder(profile, what, Normalized(value.GetString() ?? ""), folder));
                }
            }
        }
        catch (JsonException)
        {
            // The load itself says why the file doesn't read.
        }

        return lines;
    }

    private static string Normalized(string value) =>
        string.Join('/', value.Split('/', '\\').Select(s => s.Trim()).Where(s => s.Length > 0 && s != "."));
}

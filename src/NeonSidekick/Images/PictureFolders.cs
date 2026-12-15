using NeonSidekick.Settings;

namespace NeonSidekick.Images;

/// <summary>
/// The app's fixed picture folders under the profile's images folder and the rule that keeps another folder off them (2026-12-14, review #5 of
/// the series over 906496a9^..ce6dae73: moved out of <c>SettingsMenu</c> so <c>image_edit</c> reads the same rule). The settings row refused
/// <c>camera/edits</c> only when it was saved, so a value saved before the rule still sent edits into a folder the camera's purge and
/// <c>/clear pictures</c> empty; the tool now refuses that value too.
/// </summary>
public static class PictureFolders
{
    /// <summary>
    /// The app's picture folders under the profile's images folder, each with the phrase that names its owner (2026-12-13, Item #2: fixed
    /// names since their settings went): camera, screen, pasted, render, comfy and the Home Assistant stills, in <c>/clear pictures</c>'s order.
    /// <c>splash</c> isn't one: it holds the splash pictures, never purged with the rest. Pinned.
    /// </summary>
    public static readonly IReadOnlyList<(string Name, string Owner)> Fixed =
    [
        (AppSettingsData.CameraFolderName, "the camera's photos (" + AppSettingsData.CameraFolderName + ")"),
        (AppSettingsData.ScreenFolderName, "the screenshots (" + AppSettingsData.ScreenFolderName + ")"),
        (AppSettingsData.PastedFolderName, "the pasted pictures (" + AppSettingsData.PastedFolderName + ")"),
        (AppSettingsData.RenderFolderName, "the rendered pictures (" + AppSettingsData.RenderFolderName + ")"),
        (AppSettingsData.ComfyFolderName, "the ComfyUI pictures (" + AppSettingsData.ComfyFolderName + ")"),
        (HomeAssistant.HaCamera.FolderName, HomeAssistant.HaText.StillsFolderOwner),
    ];

    /// <summary>A folder setting as a comparable key: its segments trimmed, blanks and <c>.</c> dropped, joined by <c>/</c> (empty: the images folder itself).</summary>
    public static string Key(string? value) =>
        string.Join('/', (value ?? "").Split('/', '\\').Select(s => s.Trim()).Where(s => s.Length > 0 && s != "."));

    /// <summary>
    /// The fixed folder <paramref name="value"/> is, or is inside (<c>Inside</c>), matched in any case; null when it is neither, or empty (the
    /// images folder itself, which each purge refuses). A folder inside one is refused too (2026-12-14, review #14: <c>camera/edits</c> was
    /// emptied, whole, with the camera's purge).
    /// </summary>
    public static (string Owner, bool Inside)? Problem(string? value)
    {
        string key = Key(value);
        if (key.Length == 0)
        {
            return null;
        }

        foreach (var (name, owner) in Fixed)
        {
            if (string.Equals(key, name, StringComparison.OrdinalIgnoreCase))
            {
                return (owner, false);
            }

            if (key.StartsWith(name + "/", StringComparison.OrdinalIgnoreCase))
            {
                return (owner, true);
            }
        }

        return null;
    }
}

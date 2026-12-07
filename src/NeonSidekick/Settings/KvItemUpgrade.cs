using System.Text.Json;
using NeonSidekick.App;

namespace NeonSidekick.Settings;

/// <summary>
/// The KV cache item's upgrade on load (2026-12-05, the user's ask: the embedded model's KV precision an item of its own on the Status bar
/// and the Tool bar, <see cref="StatusBarItems.Kv"/> and <see cref="ToolbarItems.Kv"/>, in place of <c>Embedded show KV on tool bars</c>, which
/// led the model's name with it from 2026-12-04). Run after <see cref="RetiredWords.Upgrade"/> wherever a profile file is read, so each
/// profile keeps what it showed. The retired key is read from the file's own text: profile.json saves every value, so a file holding it was
/// saved since 2026-12-04, before the item; a file saved by this build never holds it. Idempotent: <c>kv</c> joins only a list without it,
/// so a start that hasn't saved yet upgrades the same way again; the next save drops the key with the property gone.
/// </summary>
/// <remarks>
/// <para><b>Visibility</b> (the items lists alone). The key true: each saved items list holding <c>model</c> gains <c>kv</c>, the toolbar's
/// kept items (<see cref="AppSettingsData.ToolbarLastItems"/>) too; a null list is the defaults, which hold it on the status bar. The key
/// false: nothing gains it, and a null status bar list becomes the defaults without it, as they were.</para>
/// <para><b>Placement</b>, whatever the key says (no key at all for a profile saved before the setting existed): a saved order holding
/// <c>model</c> but no <c>kv</c> gets it just before <c>model</c>, where a new profile has it; <see cref="ItemOrder.Resolve"/> would put it
/// after its <c>Names</c> neighbour instead, the path, ahead of whatever the user moved between. A saved right list holding <c>model</c>
/// gains it there too when the key was in the file, that bar's order was just upgraded, or the file is from before this build (no
/// <see cref="MarkerKey"/>: a status bar's order is null until the user moves an item, so its right list was otherwise left behind; a
/// review finding, 2026-12-05); otherwise <see cref="ItemOrder.ResolveRight"/> would pin it left. An order always saves every id, so one
/// without <c>kv</c> was saved before the item; one with it is the user's.</para>
/// </remarks>
public static class KvItemUpgrade
{
    /// <summary>The retired setting's profile.json key (<c>EmbeddedKvOnToolbars</c>, 2026-12-04 until 2026-12-05). Pinned.</summary>
    public const string RetiredKey = "EmbeddedKvOnToolbars";

    /// <summary>
    /// A key every save since the KV item writes (<see cref="AppSettingsData.TranscriptThumbnails"/>, new in the same commit, b971aee2, never
    /// in a release before it): a file without it was saved before the item, so its right lists are upgraded whatever their order says. It
    /// marks a file saved by b971aee2 or later, not one saved after this upgrade: a profile saved by b971aee2 before 223c1eba (2026-12-05,
    /// a few hours, in no release) has the key and was never upgraded (2026-12-06, review #37; such profiles are fixed by hand, a listing and a
    /// question after the build, since a load-time rule can't tell them from a user who moved kv off the right).
    /// </summary>
    public const string MarkerKey = nameof(AppSettingsData.TranscriptThumbnails);

    /// <summary>Upgrades <paramref name="data"/>, read from <paramref name="json"/>, in place.</summary>
    public static void Apply(AppSettingsData data, string json)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(json);
        var (shown, marker) = Read(json);   // one parse for both (2026-12-07, review #55)
        bool fromBefore = !marker;
        if (shown == true)
        {
            data.StatusBarItems = BeforeModel(data.StatusBarItems, StatusBarItems.Kv, out _);
            data.ToolbarItems = BeforeModel(data.ToolbarItems, ToolbarItems.Kv, out _);
            data.ToolbarLastItems = BeforeModel(data.ToolbarLastItems, ToolbarItems.Kv, out _);
        }
        else if (shown == false)
        {
            data.StatusBarItems ??= [.. StatusBarItems.Defaults.Where(id => id != StatusBarItems.Kv)];
        }

        data.StatusBarOrder = BeforeModel(data.StatusBarOrder, StatusBarItems.Kv, out bool statusOrder);
        if (shown is not null || statusOrder || fromBefore)
        {
            data.StatusBarRight = BeforeModel(data.StatusBarRight, StatusBarItems.Kv, out _);
        }

        data.ToolbarOrder = BeforeModel(data.ToolbarOrder, ToolbarItems.Kv, out bool toolbarOrder);
        if (shown is not null || toolbarOrder || fromBefore)
        {
            data.ToolbarRight = BeforeModel(data.ToolbarRight, ToolbarItems.Kv, out _);
        }
    }

    /// <summary>The retired key's value in <paramref name="json"/>: null when it is not there (or not a bool, or the text no object).</summary>
    public static bool? RetiredValue(string json) =>
        Property(json, RetiredKey) switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null,
        };

    /// <summary>Whether <paramref name="json"/>'s top object holds <paramref name="key"/> (false for text that is no object).</summary>
    public static bool HasKey(string json, string key) => Property(json, key) is not null;

    /// <summary>
    /// <see cref="RetiredValue"/> and whether <see cref="MarkerKey"/> is there, from one parse (2026-12-07, review #55: <see cref="Apply"/> parsed
    /// the file twice more on every load); <c>(null, false)</c> for text that doesn't parse or is no object, as the two give each.
    /// </summary>
    private static (bool? Retired, bool Marker) Read(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return (null, false);
            }

            bool? retired = root.TryGetProperty(RetiredKey, out var value) ? value.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                _ => null,
            } : null;
            return (retired, root.TryGetProperty(MarkerKey, out _));
        }
        catch (JsonException)
        {
            return (null, false);
        }
    }

    /// <summary>The kind of <paramref name="key"/>'s value in <paramref name="json"/>'s top object: null when it is not there or the text no object.</summary>
    private static JsonValueKind? Property(string json, string key)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty(key, out var value) ? value.ValueKind : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// <paramref name="list"/> with <paramref name="kv"/> just before its <c>model</c> (<paramref name="added"/>), or as it was: null, no
    /// <c>model</c>, or <paramref name="kv"/> already in it. Ids compared trimmed and in any case, as the bars' readers do.
    /// </summary>
    private static List<string>? BeforeModel(List<string>? list, string kv, out bool added)
    {
        added = false;
        if (list is null || list.Exists(id => Is(id, kv)))
        {
            return list;
        }

        int model = list.FindIndex(id => Is(id, StatusBarItems.Model));
        if (model < 0)
        {
            return list;
        }

        added = true;
        return [.. list.Take(model), kv, .. list.Skip(model)];
    }

    private static bool Is(string? id, string word) => string.Equals(id?.Trim(), word, StringComparison.OrdinalIgnoreCase);
}

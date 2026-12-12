using System.Text.Json.Serialization;

namespace NeonSidekick.Settings;

/// <summary>
/// One hosted provider's switch and key in <see cref="AppSettingsData.HostedApis"/> (2026-12-11, the hosted-providers plan: Gemini and OpenRouter, one
/// table setting the Frontier tabs' rows read and write). <see cref="On"/>: whether the provider is offered in <c>/server</c> (with a key that reads).
/// <see cref="Key"/>: its own key, kept encrypted (<c>dpapi:</c>, or the Keychain's) by <see cref="SettingsSecrets.ProtectAtRest"/>; null for none.
/// A record, as <see cref="SelfHostedServer"/> is: a change replaces the entry whole (<see cref="HostedApis.With"/>).
/// </summary>
public sealed record HostedApiEntry(
    bool On = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] string? Key = null);

/// <summary>
/// Reads and writes <see cref="AppSettingsData.HostedApis"/> (2026-12-11): ids compare ignoring case, a null or blank entry (a hand edit) reads as
/// off with no key, and a change returns a new dictionary, never an edit in place (the settings' snapshots share their dictionaries until then).
/// </summary>
public static class HostedApis
{
    /// <summary>The entry for <paramref name="id"/> in <paramref name="apis"/>, or an off one with no key.</summary>
    public static HostedApiEntry Get(IReadOnlyDictionary<string, HostedApiEntry>? apis, string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (apis is null)
        {
            return Off;
        }

        if (apis.TryGetValue(id, out var exact))
        {
            return exact ?? Off;
        }

        foreach (var (key, entry) in apis)
        {
            if (string.Equals(key, id, StringComparison.OrdinalIgnoreCase))
            {
                return entry ?? Off;
            }
        }

        return Off;
    }

    /// <summary>An off entry with no key.</summary>
    public static readonly HostedApiEntry Off = new();

    /// <summary>
    /// <paramref name="apis"/> with <paramref name="id"/>'s entry set to <paramref name="entry"/>: a new dictionary (ignoring case), every other entry
    /// kept as it is (unknown ids too), the source untouched.
    /// </summary>
    public static Dictionary<string, HostedApiEntry> With(IReadOnlyDictionary<string, HostedApiEntry>? apis, string id, HostedApiEntry entry)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(entry);
        var copy = Copy(apis) ?? new Dictionary<string, HostedApiEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (string key in copy.Keys.Where(k => string.Equals(k, id, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            copy.Remove(key);
        }

        copy[id] = entry;
        return copy;
    }

    /// <summary>
    /// A new dictionary (ignoring case) over the same records, or null for null: what <see cref="AppSettings.Copy"/> and the profile's copies take, so
    /// no two snapshots share one. Ids differing only in case keep the last.
    /// </summary>
    public static Dictionary<string, HostedApiEntry>? Copy(IReadOnlyDictionary<string, HostedApiEntry>? apis)
    {
        if (apis is null)
        {
            return null;
        }

        var copy = new Dictionary<string, HostedApiEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, entry) in apis)
        {
            if (key is not null)
            {
                copy[key] = entry ?? Off;
            }
        }

        return copy;
    }
}

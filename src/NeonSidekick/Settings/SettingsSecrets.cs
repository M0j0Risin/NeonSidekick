using NeonSidekick.Diagnostics;
using NeonSidekick.Sql;

namespace NeonSidekick.Settings;

/// <summary>
/// The secrets a <c>profile.json</c> keeps — <see cref="AppSettingsData.LlmApiKey"/> (an older profile's, and the variable's), each
/// <see cref="AppSettingsData.LlmServers"/> entry's key and <see cref="AppSettingsData.LlmServersPendingKey"/> (2026-12-09, Item #6),
/// <see cref="AppSettingsData.AnthropicApiKey"/>, <see cref="AppSettingsData.OpenAIApiKey"/> (2026-10-03), <see cref="AppSettingsData.HomeAssistantToken"/>,
/// <see cref="AppSettingsData.YouTubeApiKey"/> (2026-10-05), <see cref="AppSettingsData.WebMetasearchBraveApiKey"/>, <see cref="AppSettingsData.HuggingFaceApiKey"/>
/// and <see cref="AppSettingsData.WebUiToken"/> (2026-10-14, the Web UI's sign-in token) — encrypted with DPAPI for this Windows user on this machine
/// (<see cref="WindowsCredentials.Protect"/>: <c>dpapi:</c> and the blob; on a Mac <c>keychain:</c>, under the app's key in the macOS Keychain,
/// 2026-11-03, the docs pass). The Claude key was first (2026-09-27), the Home
/// Assistant key next (2026-09-28); the LLM API key joined them the same day (the user's call: "since we've done it with all
/// the rest"), and with it <see cref="ProtectAtRest"/>, which encrypts a plain value of any of the three when the profile
/// loads (the user's call: all three, so a hand edit or a file from before is protected without retyping). A plain value
/// still reads — a variable, a hand edit, a machine where DPAPI failed — and the values are never logged.
/// </summary>
public static class SettingsSecrets
{
    private const string Category = "Settings";

    /// <summary>
    /// The secrets a person types in, with the value each goes back to when it can't be read (2026-11-13, the settings-transfer review's #13: the
    /// import's resets hand-copied this list; a test ties it to <see cref="ProtectAtRest"/>, which encrypts these and <see cref="AppSettingsData.WebUiToken"/>,
    /// the one the app mints).
    /// </summary>
    public static readonly IReadOnlyList<(string Key, string Default)> Keys =
    [
        (nameof(AppSettingsData.LlmApiKey), Llm.LlmEndpoint.DefaultApiKey),
        (nameof(AppSettingsData.AnthropicApiKey), ""),
        (nameof(AppSettingsData.OpenAIApiKey), ""),
        (nameof(AppSettingsData.HomeAssistantToken), ""),
        (nameof(AppSettingsData.YouTubeApiKey), ""),
        (nameof(AppSettingsData.WebMetasearchBraveApiKey), ""),
        (nameof(AppSettingsData.HuggingFaceApiKey), ""),
        (nameof(AppSettingsData.LlmServersPendingKey), ""),
    ];

    /// <summary>
    /// The secret, readable: null for none, a plain value as it is, a <c>dpapi:</c> one decrypted. Null too when the stored
    /// value cannot be read — another Windows user's or machine's profile — which the callers read as "not set".
    /// </summary>
    public static string? Reveal(string? stored)
    {
        string value = stored?.Trim() ?? "";
        if (value.Length == 0)
        {
            return null;
        }

        if (!WindowsCredentials.IsProtected(value))
        {
            return value;
        }

        var result = WindowsCredentials.Unprotect(value);
        return string.IsNullOrWhiteSpace(result.Value) ? null : result.Value;
    }

    /// <summary>
    /// The secret as the settings file keeps it: <paramref name="plain"/> encrypted (<see cref="WindowsCredentials.Protect"/>);
    /// empty for empty, an already encrypted value as it is. Where DPAPI is unavailable the plain value is kept and
    /// <paramref name="error"/> says why, so the caller can warn.
    /// </summary>
    public static string Protect(string plain, out string? error)
    {
        ArgumentNullException.ThrowIfNull(plain);
        error = null;
        string trimmed = plain.Trim();
        if (trimmed.Length == 0 || WindowsCredentials.IsProtected(trimmed))
        {
            return trimmed;
        }

        var result = WindowsCredentials.Protect(trimmed);
        if (result.Value is { } value)
        {
            return value;
        }

        error = result.Error;
        return trimmed;
    }

    /// <summary>
    /// Encrypts, in place, whichever of the secrets is stored plain; true when any changed, so the loader writes the
    /// file back. The LLM key's placeholder <see cref="Llm.LlmEndpoint.DefaultApiKey"/> stays as it is: it is no secret, and
    /// "not set" is told by comparing with it. Where DPAPI fails the values stay plain and one warning says so.
    /// </summary>
    public static bool ProtectAtRest(AppSettingsData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        string? error = null;
        bool changed = false;
        if (NeedsProtecting(data.LlmApiKey) && data.LlmApiKey.Trim() != Llm.LlmEndpoint.DefaultApiKey)
        {
            changed |= Swap(data.LlmApiKey, v => data.LlmApiKey = v, ref error);
        }

        if (NeedsProtecting(data.AnthropicApiKey))
        {
            changed |= Swap(data.AnthropicApiKey, v => data.AnthropicApiKey = v, ref error);
        }

        if (NeedsProtecting(data.OpenAIApiKey))
        {
            changed |= Swap(data.OpenAIApiKey, v => data.OpenAIApiKey = v, ref error);
        }

        if (NeedsProtecting(data.HomeAssistantToken))
        {
            changed |= Swap(data.HomeAssistantToken, v => data.HomeAssistantToken = v, ref error);
        }

        if (NeedsProtecting(data.YouTubeApiKey))
        {
            changed |= Swap(data.YouTubeApiKey, v => data.YouTubeApiKey = v, ref error);
        }

        if (NeedsProtecting(data.WebMetasearchBraveApiKey))
        {
            changed |= Swap(data.WebMetasearchBraveApiKey, v => data.WebMetasearchBraveApiKey = v, ref error);
        }

        if (NeedsProtecting(data.HuggingFaceApiKey))
        {
            changed |= Swap(data.HuggingFaceApiKey, v => data.HuggingFaceApiKey = v, ref error);
        }

        if (NeedsProtecting(data.WebUiToken))
        {
            changed |= Swap(data.WebUiToken, v => data.WebUiToken = v, ref error);
        }

        if (NeedsProtecting(data.LlmServersPendingKey))
        {
            changed |= Swap(data.LlmServersPendingKey, v => data.LlmServersPendingKey = v, ref error);
        }

        // The saved servers' own keys (2026-12-09, Item #6): a nested list, so beside Keys rather than in it; each entry replaced whole.
        if (data.LlmServers is { } servers)
        {
            for (int i = 0; i < servers.Count; i++)
            {
                var entry = servers[i];
                if (NeedsProtecting(entry.ApiKey) && entry.ApiKey!.Trim() != Llm.LlmEndpoint.DefaultApiKey)
                {
                    int at = i;
                    changed |= Swap(entry.ApiKey, v => servers[at] = entry with { ApiKey = v }, ref error);
                }
            }
        }

        // The hosted providers' keys (2026-12-11, the hosted-providers plan): a nested dictionary like the servers' list, unknown ids too; the
        // dictionary replaced whole, never edited in place (the snapshots share it).
        if (data.HostedApis is { } hosted)
        {
            foreach (var (id, entry) in hosted.ToList())
            {
                if (entry is not null && NeedsProtecting(entry.Key))
                {
                    changed |= Swap(entry.Key!, v => data.HostedApis = HostedApis.With(data.HostedApis, id, entry with { Key = v }), ref error);
                }
            }
        }

        if (error is not null)
        {
            DiagnosticLog.Warn(Category, $"A key in the profile stays unencrypted: {error}.");
        }

        return changed;
    }

    private static bool NeedsProtecting(string? stored) => !string.IsNullOrWhiteSpace(stored) && !WindowsCredentials.IsProtected(stored.Trim());

    private static bool Swap(string plain, Action<string> set, ref string? error)
    {
        string stored = Protect(plain, out string? failed);
        if (failed is not null)
        {
            error ??= failed;
            return false;
        }

        set(stored);
        return true;
    }
}

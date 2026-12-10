using NeonSidekick.Llm;

namespace NeonSidekick.Settings;

/// <summary>
/// The single <c>LLM API key</c>'s move into <see cref="AppSettingsData.LlmServers"/> on load (2026-12-09, the twinkling-stream plan's Item #6, the
/// user's call: the key row goes, migrated). Run wherever a profile file is read, right after <see cref="KvItemUpgrade.Apply"/> and before
/// <see cref="SettingsSecrets.ProtectAtRest"/>. A saved key other than <c>empty</c> moves as stored (still encrypted): with a self-hosted
/// <see cref="AppSettingsData.LlmUrl"/> onto that URL's entry (added if missing), with a <c>docker:</c> one onto that container's key-only entry,
/// else (embedded, Claude Code, a hosted API, blank) onto <see cref="AppSettingsData.LlmServersPendingKey"/>, which the first self-hosted server to
/// join takes (<see cref="TakePending"/>). <see cref="AppSettingsData.LlmApiKey"/> is then <c>empty</c>. Idempotent: an <c>empty</c> key does nothing,
/// and an entry that already has a key keeps it.
/// </summary>
public static class LlmServersUpgrade
{
    /// <summary>Moves <paramref name="data"/>'s single key in place; true when anything changed.</summary>
    public static bool Apply(AppSettingsData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        string key = data.LlmApiKey?.Trim() ?? "";
        if (key.Length == 0 || key == LlmEndpoint.DefaultApiKey)
        {
            if (key.Length == 0)
            {
                data.LlmApiKey = LlmEndpoint.DefaultApiKey;
            }

            return false;
        }

        if (Docker.DockerEndpoint.ContainerOf(data.LlmUrl) is { } container)
        {
            data.LlmServers = Find(data, data.LlmUrl) is { ApiKey.Length: > 0 } ? data.LlmServers : SelfHostedServers.KeyedDocker(data.LlmServers, container, key);
        }
        else if (SelfHostedServers.IsSelfHosted(data.LlmUrl))
        {
            var url = SelfHostedServers.Normalize(data.LlmUrl);
            if (Find(data, data.LlmUrl) is not { ApiKey.Length: > 0 })
            {
                var list = data.LlmServers is null ? new List<SelfHostedServer>() : [.. data.LlmServers];
                if (SelfHostedServers.Find(list, url) is { } there)
                {
                    list[list.IndexOf(there)] = there with { ApiKey = key };
                }
                else
                {
                    list.Add(new SelfHostedServer(SelfHostedServers.Spelled(url), ApiKey: key));
                }

                data.LlmServers = list;
            }
        }
        else if (string.IsNullOrWhiteSpace(data.LlmServersPendingKey))
        {
            data.LlmServersPendingKey = key;
        }

        data.LlmApiKey = LlmEndpoint.DefaultApiKey;
        return true;
    }

    private static SelfHostedServer? Find(AppSettingsData data, string? url) => SelfHostedServers.Find(data.LlmServers, url);

    /// <summary>
    /// The pending key (an older profile's, held since its URL wasn't self-hosted) given to the server at <paramref name="url"/> as it joins, when
    /// its entry has none: the entry's key set, the pending key cleared. True when it moved (the caller says so in one line).
    /// </summary>
    public static bool TakePending(AppSettingsData data, Uri url)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(url);
        string pending = data.LlmServersPendingKey?.Trim() ?? "";
        if (pending.Length == 0 || data.LlmServers is not { } list || SelfHostedServers.Find(list, url) is not { } entry || entry.ApiKey is { Length: > 0 }
            || SelfHostedServers.IsDockerEntry(entry))
        {
            return false;
        }

        var copy = new List<SelfHostedServer>(list);
        copy[copy.IndexOf(entry)] = entry with { ApiKey = pending };
        data.LlmServers = copy;
        data.LlmServersPendingKey = "";
        return true;
    }
}

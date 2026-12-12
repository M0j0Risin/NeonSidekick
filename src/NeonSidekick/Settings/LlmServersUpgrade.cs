using NeonSidekick.Llm;
using NeonSidekick.Llm.Hosted;

namespace NeonSidekick.Settings;

/// <summary>
/// The single <c>LLM API key</c>'s move into <see cref="AppSettingsData.LlmServers"/> on load (2026-12-09, the twinkling-stream plan's Item #6, the
/// user's call: the key row goes, migrated). Run wherever a profile file is read, right after <see cref="KvItemUpgrade.Apply"/> and before
/// <see cref="SettingsSecrets.ProtectAtRest"/>. A saved key other than <c>empty</c> moves as stored (still encrypted): with a self-hosted
/// <see cref="AppSettingsData.LlmUrl"/> onto that URL's entry (added if missing), with a <c>docker:</c> one onto that container's key-only entry,
/// else (embedded, Claude Code, a hosted API, blank) onto <see cref="AppSettingsData.LlmServersPendingKey"/>, which the first self-hosted server to
/// join takes (<see cref="TakePending"/>). <see cref="AppSettingsData.LlmApiKey"/> is then <c>empty</c>. Idempotent: an <c>empty</c> key does nothing,
/// and an entry that already has a key keeps it.
/// <para>Since 2026-12-11 (the hosted-providers plan) a second step, always run: a saved entry on a hosted provider's host (Gemini, OpenRouter) moves
/// its key to that provider's <see cref="AppSettingsData.HostedApis"/> entry and switches it on, unless that entry has a key already, and is dropped
/// either way; an <see cref="AppSettingsData.LlmUrl"/> there becomes the provider's own address. The single key's step gains the same move for a
/// hosted <see cref="AppSettingsData.LlmUrl"/>, ahead of the pending key (no longer a self-hosted URL, it would be offered to another server).</para>
/// </summary>
public static class LlmServersUpgrade
{
    /// <summary>
    /// Moves <paramref name="data"/>'s single key and its hosted providers' saved servers in place; true when anything changed. The providers a key or
    /// entry moved to are added to <paramref name="moved"/> (once each), for the load's notice.
    /// </summary>
    public static bool Apply(AppSettingsData data, ICollection<HostedProvider>? moved = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        // Two steps, OR'd (2026-12-11): the single key's returns early on most profiles (no key), so the entries' can't sit after its body.
        bool single = MoveSingleKey(data, moved);
        bool entries = MoveHostedEntries(data, moved);
        return single | entries;
    }

    private static bool MoveSingleKey(AppSettingsData data, ICollection<HostedProvider>? moved)
    {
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
        else if (HostedProviders.For(data.LlmUrl) is { } hosted)
        {
            MoveKey(data, hosted, key, moved);   // 2026-12-11: the provider's own entry, never the pending key
        }
        else if (string.IsNullOrWhiteSpace(data.LlmServersPendingKey))
        {
            data.LlmServersPendingKey = key;
        }

        data.LlmApiKey = LlmEndpoint.DefaultApiKey;
        return true;
    }

    /// <summary>The saved entries on a hosted provider's host: each key moved to the provider, each entry dropped; the LLM URL there made the provider's own.</summary>
    private static bool MoveHostedEntries(AppSettingsData data, ICollection<HostedProvider>? moved)
    {
        bool changed = false;
        if (data.LlmServers is { } servers && servers.Exists(entry => HostedProviders.For(entry.Url) is not null))
        {
            foreach (var entry in servers)
            {
                if (HostedProviders.For(entry.Url) is not { } hosted)
                {
                    continue;
                }

                if (entry.ApiKey?.Trim() is { Length: > 0 } key && key != LlmEndpoint.DefaultApiKey)
                {
                    MoveKey(data, hosted, key, moved);
                }
                else
                {
                    Note(moved, hosted);
                }
            }

            data.LlmServers = servers.Where(entry => HostedProviders.For(entry.Url) is null).ToList();
            changed = true;
        }

        if (HostedProviders.For(data.LlmUrl) is { } inUse && Uri.TryCreate(data.LlmUrl!.Trim(), UriKind.Absolute, out var url))
        {
            string own = HostedProviders.Normalize(inUse, url).AbsoluteUri;
            if (!string.Equals(own, data.LlmUrl, StringComparison.Ordinal))
            {
                data.LlmUrl = own;
                changed = true;
            }
        }

        return changed;
    }

    /// <summary><paramref name="key"/> (as stored) onto <paramref name="hosted"/>'s entry, switched on, unless that entry has a key already.</summary>
    private static void MoveKey(AppSettingsData data, HostedProvider hosted, string key, ICollection<HostedProvider>? moved)
    {
        var entry = HostedApis.Get(data.HostedApis, hosted.Id);
        if (string.IsNullOrWhiteSpace(entry.Key))
        {
            data.HostedApis = HostedApis.With(data.HostedApis, hosted.Id, new HostedApiEntry(true, key));
        }

        Note(moved, hosted);
    }

    private static void Note(ICollection<HostedProvider>? moved, HostedProvider hosted)
    {
        if (moved is not null && !moved.Contains(hosted))
        {
            moved.Add(hosted);
        }
    }

    private static SelfHostedServer? Find(AppSettingsData data, string? url) => SelfHostedServers.Find(data.LlmServers, url);

    /// <summary>
    /// The pending key (an older profile's, held since its URL wasn't self-hosted) accepted by the server at <paramref name="url"/> (2026-12-10, review
    /// #28, #68: until then it went to whichever server joined first, unasked): the server added or keyed with it, the pending key cleared, in one
    /// write. Offered only to a server that answered 401 or 403 with no key of its own, and saved only once it answered with it
    /// (<see cref="Llm.LlmEndpointProbe.TryPendingKeyAsync"/>).
    /// </summary>
    public static void Accept(AppSettingsData data, Uri url, string stored)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(url);
        ArgumentException.ThrowIfNullOrWhiteSpace(stored);
        if (SelfHostedServers.Added(data.LlmServers, url, stored) is { } list)
        {
            data.LlmServers = list;
        }

        data.LlmServersPendingKey = "";
    }
}

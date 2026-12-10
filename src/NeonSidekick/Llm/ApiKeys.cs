using NeonSidekick.Llm.Anthropic;
using NeonSidekick.Llm.OpenAIPlatform;
using NeonSidekick.Settings;

namespace NeonSidekick.Llm;

/// <summary>
/// Which key a request carries (2026-10-03, out of <c>ClaudeApi.KeyFor</c> when the OpenAI API joined): the Anthropic API's
/// own for its host, the OpenAI API's own for its host (each empty when none — the API then answers 401, which says so), and for
/// every other server its own <c>LLM servers</c> entry's key (2026-12-09, Item #6), else the <c>empty</c> placeholder.
/// <c>NEONSIDEKICK_LLM_API_KEY</c> (carried in <see cref="AppSettingsData.LlmApiKey"/>, which the load-time migration leaves <c>empty</c>
/// otherwise) goes only to the server in use (<see cref="AppSettingsData.LlmUrl"/>), so a scan never sends it to another host.
/// Switching servers must never send one's key to another.
/// </summary>
public static class ApiKeys
{
    /// <summary>The key a request to <paramref name="baseUrl"/> carries.</summary>
    public static string For(AppSettingsData effective, Uri? baseUrl)
    {
        ArgumentNullException.ThrowIfNull(effective);
        if (ClaudeApi.IsClaudeApi(baseUrl))
        {
            return ClaudeApi.Key(effective) ?? "";
        }

        if (OpenAIApi.IsOpenAIApi(baseUrl))
        {
            return OpenAIApi.Key(effective) ?? "";
        }

        string variable = effective.LlmApiKey?.Trim() ?? "";
        if (variable.Length > 0 && variable != LlmEndpoint.DefaultApiKey && (baseUrl is null || InUse(effective, baseUrl)))
        {
            return LlmEndpoint.KeyOf(variable, LlmServerText.ListName);
        }

        if (baseUrl is not null && SelfHostedServers.Find(effective.LlmServers, baseUrl) is { ApiKey.Length: > 0 } entry)
        {
            return LlmEndpoint.KeyOf(entry.ApiKey, entry.Name ?? baseUrl.Authority);
        }

        return LlmEndpoint.DefaultApiKey;
    }

    /// <summary>Whether <paramref name="baseUrl"/> is the server <see cref="AppSettingsData.LlmUrl"/> names (a container by its name, any other by its normalized URL).</summary>
    public static bool InUse(AppSettingsData effective, Uri baseUrl)
    {
        ArgumentNullException.ThrowIfNull(effective);
        ArgumentNullException.ThrowIfNull(baseUrl);
        if (Docker.DockerEndpoint.ContainerOf(baseUrl) is { } container)
        {
            return string.Equals(Docker.DockerEndpoint.ContainerOf(effective.LlmUrl), container, StringComparison.Ordinal);
        }

        return SelfHostedServers.TryNormalize(effective.LlmUrl) is { } inUse
            && string.Equals(inUse.AbsoluteUri.TrimEnd('/'), SelfHostedServers.TryNormalize(baseUrl.AbsoluteUri)?.AbsoluteUri.TrimEnd('/'), StringComparison.Ordinal);
    }

    /// <summary>Whether <paramref name="baseUrl"/> is a paid hosted API (the Anthropic API or the OpenAI API), not a local server.</summary>
    public static bool IsHostedApi(Uri? baseUrl) => ClaudeApi.IsClaudeApi(baseUrl) || OpenAIApi.IsOpenAIApi(baseUrl);
}

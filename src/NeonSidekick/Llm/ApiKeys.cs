using NeonSidekick.Llm.Anthropic;
using NeonSidekick.Llm.Hosted;
using NeonSidekick.Llm.OpenAIPlatform;
using NeonSidekick.Settings;

namespace NeonSidekick.Llm;

/// <summary>
/// Which key a request carries (2026-10-03, out of <c>ClaudeApi.KeyFor</c> when the OpenAI API joined): the Anthropic API's
/// own for its host, the OpenAI API's own for its host (each empty when none — the API then answers 401, which says so), and for
/// every other server its own <c>Saved servers</c> entry's key (2026-12-09, Item #6), else the <c>empty</c> placeholder.
/// <c>NEONSIDEKICK_LLM_API_KEY</c> (carried in <see cref="AppSettingsData.LlmApiKey"/>, which the load-time migration leaves <c>empty</c>
/// otherwise) goes only to the server in use (<see cref="AppSettingsData.LlmUrl"/>), so a scan never sends it to another host.
/// Switching servers must never send one's key to another.
/// </summary>
public static class ApiKeys
{
    /// <summary>
    /// The key a request to <paramref name="baseUrl"/> carries. <paramref name="chosen"/>: the endpoint being built is the one the connect settled on
    /// while Model › Server is blank (2026-12-10, review #36: a discovered server never got the variable, since nothing is "in use" before a URL is saved);
    /// a scan's probes never pass it, so the variable still goes to one server only.
    /// </summary>
    public static string For(AppSettingsData effective, Uri? baseUrl, bool chosen = false)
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

        // A hosted provider's host (2026-12-11, the hosted-providers plan): its own key, else none, so a 401 says it. The variable and the saved
        // servers' keys never reach it, even while its URL is in use.
        if (HostedProviders.For(baseUrl) is { } hosted)
        {
            return HostedProviders.Key(effective, hosted) ?? "";
        }

        string variable = effective.LlmApiKey?.Trim() ?? "";
        if (variable.Length > 0 && variable != LlmEndpoint.DefaultApiKey
            && (baseUrl is null || InUse(effective, baseUrl) || (chosen && string.IsNullOrWhiteSpace(effective.LlmUrl))))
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

    /// <summary>
    /// Whether <c>NEONSIDEKICK_LLM_API_KEY</c> is set (2026-12-10, review #32, the user's call: the variable wins for the server in use, so the 401
    /// question is skipped while it is, and a line says it is in force).
    /// </summary>
    public static bool VariableSet(AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        return effective.LlmApiKey?.Trim() is { Length: > 0 } variable && variable != LlmEndpoint.DefaultApiKey;
    }

    /// <summary>
    /// Whether two LLM URLs name one server (2026-12-10, review #51): equal as written, or equal once normalized as the saved list reads them
    /// (<c>http://host:8000</c> and <c>http://host:8000/v1/</c>), the rule <see cref="InUse"/> reads by.
    /// </summary>
    public static bool SameServer(string? a, string? b)
    {
        if (string.Equals(a, b, StringComparison.Ordinal))
        {
            return true;
        }

        return SelfHostedServers.TryNormalize(a) is { } x && SelfHostedServers.TryNormalize(b) is { } y
            && string.Equals(x.AbsoluteUri.TrimEnd('/'), y.AbsoluteUri.TrimEnd('/'), StringComparison.Ordinal);
    }

    /// <summary>
    /// Whether <paramref name="baseUrl"/> is a paid hosted API (the Anthropic API, the OpenAI API, or a <see cref="HostedProviders"/> row since
    /// 2026-12-11), not a local server.
    /// </summary>
    public static bool IsHostedApi(Uri? baseUrl) => ClaudeApi.IsClaudeApi(baseUrl) || OpenAIApi.IsOpenAIApi(baseUrl) || HostedProviders.For(baseUrl) is not null;

    /// <summary>Whether <paramref name="url"/> (a saved setting, possibly blank or malformed) names a paid hosted API.</summary>
    public static bool IsHostedApi(string? url) =>
        !string.IsNullOrWhiteSpace(url) && Uri.TryCreate(url.Trim(), UriKind.Absolute, out var parsed) && IsHostedApi(parsed);

    /// <summary>
    /// Whether <paramref name="baseUrl"/> takes a PDF as a document part (2026-12-11, the hosted-providers plan: out of <c>IsHostedApi</c>, since the
    /// compatible client OpenRouter runs on can't send one): the Anthropic API, the OpenAI API and Gemini.
    /// </summary>
    public static bool TakesDocuments(Uri? baseUrl) =>
        ClaudeApi.IsClaudeApi(baseUrl) || OpenAIApi.IsOpenAIApi(baseUrl) || HostedProviders.For(baseUrl) is { Wire: HostedWire.Gemini };
}

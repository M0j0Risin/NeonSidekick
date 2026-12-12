using NeonSidekick.App;
using NeonSidekick.Settings;

namespace NeonSidekick.Llm.Hosted;

/// <summary>Which client speaks to a hosted provider, and with which key header (2026-12-11).</summary>
public enum HostedWire
{
    /// <summary><see cref="OpenAICompatibleChatClient"/> with the hosted wire's shape; a Bearer key.</summary>
    Compatible,

    /// <summary>Gemini's own client over the Interactions API; an <c>x-goog-api-key</c> header.</summary>
    Gemini,
}

/// <summary>How a provider wants a model's earlier reasoning back (2026-12-11, the hosted-providers plan's section 8).</summary>
public enum HostedReplay
{
    /// <summary>The provider's own client keeps its signed thinking (Gemini's thought steps), every turn.</summary>
    Native,

    /// <summary>OpenRouter's <c>reasoning_details</c>, unreordered, in the turn in flight only, to the same model only.</summary>
    OpenRouterDetails,

    /// <summary>DeepSeek's models over OpenRouter: <c>reasoning_content</c> on every assistant message of every turn.</summary>
    ReasoningContentAllTurns,
}

/// <summary>
/// One hosted provider (2026-12-11, the hosted-providers plan, the user's ask: Gemini and OpenRouter as first-class Frontier servers): its host and
/// base URL, its <c>/settings</c> › Frontier tab and rows, its variables and its wire. One static row each in <see cref="HostedProviders.All"/>.
/// A base URL on <see cref="Host"/> is the provider, as one on api.openai.com is the OpenAI API: the URL alone tells.
/// </summary>
public sealed record HostedProvider
{
    /// <summary>The key of its <see cref="AppSettingsData.HostedApis"/> entry and its advisor kind: <c>gemini</c>, <c>openrouter</c>.</summary>
    public required string Id { get; init; }

    /// <summary>The API's host; a base URL on it is this provider (exact match, ignoring case).</summary>
    public required string Host { get; init; }

    /// <summary>The base URL <c>/server</c> saves, exact, ending in <c>/v1</c>; a typed address on <see cref="Host"/> is replaced by it.</summary>
    public required Uri BaseUrl { get; init; }

    /// <summary>Other version paths kept as typed (Gemini's <c>/v1beta</c>, for the previews and <c>-latest</c> aliases only it lists); none by default.</summary>
    public IReadOnlyList<string> AltPaths { get; init; } = [];

    /// <summary>The server picker's name for the row (fits <c>SettingsMenu.ServerNameWidth</c>). Pinned.</summary>
    public required string ServerName { get; init; }

    /// <summary>Its tab's title on <c>/settings</c> › Frontier, and the word <c>/usage</c> names its server by. Pinned.</summary>
    public required string Title { get; init; }

    /// <summary>Its <c>/settings</c> › Frontier tab.</summary>
    public required SettingsTab Tab { get; init; }

    /// <summary>Its tab's switch row.</summary>
    public required SettingsField EnabledField { get; init; }

    /// <summary>Its tab's key row.</summary>
    public required SettingsField KeyField { get; init; }

    /// <summary>Its on/off variable (<c>NEONSIDEKICK_&lt;ID&gt;_API</c>).</summary>
    public required string ApiVariable { get; init; }

    /// <summary>Its key variable (<c>NEONSIDEKICK_&lt;ID&gt;_API_KEY</c>), plain, never logged.</summary>
    public required string KeyVariable { get; init; }

    /// <summary>Which client speaks to it.</summary>
    public required HostedWire Wire { get; init; }

    /// <summary>The context window a model gets when its list gives none (source "provider default").</summary>
    public required int FallbackWindow { get; init; }

    /// <summary>The provider's own limit on a request's pictures, in megabytes (Gemini 16), or null where it has none (section 7).</summary>
    public int? MaxMegabytes { get; init; }

    /// <summary>The key's name in lines and notices: "Gemini API key".</summary>
    public string KeyName => Title + " API key";
}

/// <summary>
/// The hosted provider table (2026-12-11, the hosted-providers plan): Gemini, then OpenRouter (the user's call: Gemini first everywhere, so
/// <c>/server</c>'s Frontier rows, the tabs, the Connect rows, the variables, help and the docs follow this order). Every place that treats a hosted
/// API differently reads it, so a provider is one row, its tab and two fields.
/// </summary>
public static class HostedProviders
{
    /// <summary>Google's Gemini API, over its own Interactions API (the plan's section 11).</summary>
    public static readonly HostedProvider Gemini = new()
    {
        Id = "gemini",
        Host = "generativelanguage.googleapis.com",
        BaseUrl = new("https://generativelanguage.googleapis.com/v1"),
        AltPaths = ["/v1beta"],
        ServerName = "Google Gemini",
        Title = "Gemini",
        Tab = SettingsTab.Gemini,
        EnabledField = SettingsField.GeminiApi,
        KeyField = SettingsField.GeminiApiKey,
        ApiVariable = EnvironmentOverrides.GeminiApiVariable,
        KeyVariable = EnvironmentOverrides.GeminiApiKeyVariable,
        Wire = HostedWire.Gemini,
        FallbackWindow = 1_048_576,
        MaxMegabytes = 16,
    };

    /// <summary>OpenRouter, over the OpenAI-compatible client's hosted wire.</summary>
    public static readonly HostedProvider OpenRouter = new()
    {
        Id = "openrouter",
        Host = "openrouter.ai",
        BaseUrl = new("https://openrouter.ai/api/v1"),
        ServerName = "OpenRouter",
        Title = "OpenRouter",
        Tab = SettingsTab.OpenRouter,
        EnabledField = SettingsField.OpenRouterApi,
        KeyField = SettingsField.OpenRouterApiKey,
        ApiVariable = EnvironmentOverrides.OpenRouterApiVariable,
        KeyVariable = EnvironmentOverrides.OpenRouterApiKeyVariable,
        Wire = HostedWire.Compatible,
        FallbackWindow = 131_072,
    };

    /// <summary>Every row, in the order everything lists them: Gemini, then OpenRouter.</summary>
    public static readonly IReadOnlyList<HostedProvider> All = [Gemini, OpenRouter];

    /// <summary>The provider whose host <paramref name="baseUrl"/> is on (exact, ignoring case), or null.</summary>
    public static HostedProvider? For(Uri? baseUrl)
    {
        if (baseUrl is null || !baseUrl.IsAbsoluteUri)
        {
            return null;
        }

        foreach (var row in All)
        {
            if (string.Equals(baseUrl.Host, row.Host, StringComparison.OrdinalIgnoreCase))
            {
                return row;
            }
        }

        return null;
    }

    /// <summary>The provider <paramref name="url"/> (a saved setting, possibly blank or malformed) names, or null.</summary>
    public static HostedProvider? For(string? url) =>
        !string.IsNullOrWhiteSpace(url) && Uri.TryCreate(url.Trim(), UriKind.Absolute, out var parsed) ? For(parsed) : null;

    /// <summary>The row with id <paramref name="id"/> (ignoring case), or null.</summary>
    public static HostedProvider? ById(string? id) =>
        All.FirstOrDefault(row => string.Equals(row.Id, id?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>The row whose tab is <paramref name="tab"/>, or null.</summary>
    public static HostedProvider? ByTab(SettingsTab tab) => All.FirstOrDefault(row => row.Tab == tab);

    /// <summary>The row whose switch or key row is <paramref name="field"/>, or null.</summary>
    public static HostedProvider? ByField(SettingsField field) => All.FirstOrDefault(row => row.EnabledField == field || row.KeyField == field);

    /// <summary>Whether <paramref name="field"/> is a row's switch.</summary>
    public static bool IsEnabledField(SettingsField field) => All.Any(row => row.EnabledField == field);

    /// <summary>Whether <paramref name="field"/> is a row's key.</summary>
    public static bool IsKeyField(SettingsField field) => All.Any(row => row.KeyField == field);

    /// <summary>The row's entry in <paramref name="effective"/>.</summary>
    public static HostedApiEntry Entry(AppSettingsData effective, HostedProvider row)
    {
        ArgumentNullException.ThrowIfNull(effective);
        ArgumentNullException.ThrowIfNull(row);
        return HostedApis.Get(effective.HostedApis, row.Id);
    }

    /// <summary>
    /// The row's key, readable: a <c>dpapi:</c> value decrypted, a plain one as it is; null when none is set or the stored one can't be read (another
    /// user's or machine's profile), which reads as "no key".
    /// </summary>
    public static string? Key(AppSettingsData effective, HostedProvider row) => SettingsSecrets.Reveal(Entry(effective, row).Key);

    /// <summary>Whether the row is offered: its switch on and a key that reads.</summary>
    public static bool Offered(AppSettingsData effective, HostedProvider row) => Entry(effective, row).On && Key(effective, row) is not null;

    /// <summary>Whether any row is offered: something to look through even with the scan off.</summary>
    public static bool AnyOffered(AppSettingsData effective) => All.Any(row => Offered(effective, row));

    /// <summary>The row <paramref name="url"/> names when it isn't offered (off, or no key that reads), so the URL stands for nothing; else null.</summary>
    public static HostedProvider? NotOffered(AppSettingsData effective, string? url) =>
        For(url) is { } row && !Offered(effective, row) ? row : null;

    /// <summary><see cref="NotOffered(AppSettingsData, string?)"/> for a parsed URL.</summary>
    public static HostedProvider? NotOffered(AppSettingsData effective, Uri? url) =>
        For(url) is { } row && !Offered(effective, row) ? row : null;

    /// <summary>
    /// <paramref name="baseUrl"/> as the row's own address: its <see cref="HostedProvider.BaseUrl"/>, or that host with one of its
    /// <see cref="HostedProvider.AltPaths"/> when the path is that one (a trailing slash ignored); always <c>https</c>, so a key never goes out in the clear.
    /// </summary>
    public static Uri Normalize(HostedProvider row, Uri baseUrl)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(baseUrl);
        string path = baseUrl.AbsolutePath.TrimEnd('/');
        foreach (string alt in row.AltPaths)
        {
            if (string.Equals(path, alt, StringComparison.OrdinalIgnoreCase))
            {
                return new Uri("https://" + row.Host + alt);
            }
        }

        return row.BaseUrl;
    }
}

using System.Globalization;

namespace NeonSidekick.Llm;

/// <summary>
/// One OpenAI-compatible server the probe found: where it is, what to call it, and what its
/// <c>/v1/models</c> said. The server picker's row and the endpoint's raw material.
/// </summary>
/// <param name="BaseUrl">The base URL, ending in <c>/v1</c>.</param>
/// <param name="Name">A product name (<see cref="NameFor"/>), never parsed.</param>
/// <param name="Result">The probe's answer; <see cref="ProbeResult.Exists"/> is true for a discovered server.</param>
public sealed record LlmServer(Uri BaseUrl, string Name, ProbeResult Result)
{
    /// <summary>
    /// The loopback ports a running Docker container's row answers on (2026-11-23, hand check 4: an advisor saved with the container's
    /// <c>http://localhost:30000</c> opened Change the server on the first row, since the scan drops that loopback row for the container's
    /// own). Empty for every other row. The same ports <c>LlmSession.WithoutDockerPorts</c> drops, so the two can't disagree.
    /// </summary>
    public IReadOnlyList<int> HostPorts { get; init; } = [];

    /// <summary>What lives on each candidate port by convention.</summary>
    public static readonly IReadOnlyDictionary<int, string> PortNames = new Dictionary<int, string>
    {
        [1234] = "LM Studio",
        [8000] = "vLLM",
        [30000] = "SGLang",
        [8080] = "llama.cpp",
        [11434] = "Ollama",
        [8888] = "Unsloth",
    };

    /// <summary>
    /// The <c>owned_by</c> each server writes into its own model list — what names a server on a
    /// port that is not its usual one.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> OwnerNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["organization_owner"] = "LM Studio",
        ["vllm"] = "vLLM",
        ["sglang"] = "SGLang",
        ["llamacpp"] = "llama.cpp",
        ["library"] = "Ollama",
    };

    /// <summary>SGLang's <c>owned_by</c>: its <c>/tokenize</c> counts a picture short (2026-12-25, 18 tokens for 81).</summary>
    public const string SgLangOwner = "sglang";

    /// <summary>Whether <paramref name="ownedBy"/> is vLLM's or SGLang's (2026-12-25): both tokenize a whole conversation at <c>/tokenize</c>.</summary>
    public static bool TokenizesMessages(string? ownedBy) =>
        ownedBy?.Trim() is { } owner && (owner.Equals("vllm", StringComparison.OrdinalIgnoreCase) || owner.Equals(SgLangOwner, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether <paramref name="ownedBy"/> is llama.cpp's (2026-12-25).</summary>
    public static bool IsLlamaCpp(string? ownedBy) => string.Equals(ownedBy?.Trim(), "llamacpp", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The server's own <c>owned_by</c> when it is one we recognise, else the port's conventional
    /// owner, else <c>host:port</c>. A saved name (<paramref name="savedName"/>, its <c>Saved servers</c> entry's, 2026-12-09, Item #6) wins for a
    /// self-hosted URL: an SGLang on :1234 named "SGLang" shows as SGLang, not LM Studio. Pinned by tests.
    /// </summary>
    public static string NameFor(Uri baseUrl, string? ownedBy, string? savedName = null)
    {
        ArgumentNullException.ThrowIfNull(baseUrl);
        if (savedName is { Length: > 0 } && SelfHostedServers.IsSelfHosted(baseUrl))
        {
            return savedName;
        }

        if (Anthropic.ClaudeApi.IsClaudeApi(baseUrl))
        {
            return Anthropic.ClaudeApi.ServerName;
        }

        if (OpenAIPlatform.OpenAIApi.IsOpenAIApi(baseUrl))
        {
            return OpenAIPlatform.OpenAIApi.ServerName;
        }

        if (Hosted.HostedProviders.For(baseUrl) is { } hosted)
        {
            return hosted.ServerName;   // 2026-12-11, the hosted-providers plan
        }

        if (Claude.ClaudeCliEndpoint.IsClaudeCli(baseUrl))
        {
            return Claude.ClaudeCliEndpoint.ServerName;
        }

        if (Docker.DockerEndpoint.IsDocker(baseUrl))
        {
            return Docker.DockerEndpoint.ServerName;
        }

        if (ownedBy is not null && OwnerNames.TryGetValue(ownedBy.Trim(), out var byOwner))
        {
            return byOwner;
        }

        if (PortNames.TryGetValue(baseUrl.Port, out var byPort))
        {
            return byPort;
        }

        return baseUrl.Host + ":" + baseUrl.Port.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>A server from a probe answer, named by <see cref="NameFor"/> (a saved name first).</summary>
    public static LlmServer From(Uri baseUrl, ProbeResult result, string? savedName = null) => new(baseUrl, NameFor(baseUrl, result.OwnedBy, savedName), result);
}

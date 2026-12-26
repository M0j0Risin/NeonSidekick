namespace NeonSidekick.Llm;

/// <summary>
/// Where the chat client posts: an OpenAI-compatible base URL ending in <c>/v1</c>, the model id
/// sent with every request, and the bearer token. <see cref="Source"/> is a human phrase for the
/// status line ("configured", "first listed", "probed http://127.0.0.1:1234/v1"), never parsed.
/// <see cref="PublishedContextLength"/> is the model's context window when the server's
/// <c>/v1/models</c> list carried one (vLLM's and SGLang's <c>max_model_len</c>), else null and
/// <see cref="ContextLengthProbe"/> asks the native endpoints.
/// </summary>
public sealed record LlmEndpoint(Uri BaseUrl, string ModelId, string ApiKey, string Source, ContextLength? PublishedContextLength = null)
{
    /// <summary>
    /// The model id sent when neither the settings nor the server named one. llama.cpp ignores
    /// the name; a server that routes on it (LM Studio, Ollama, vLLM) answers "model not found",
    /// which is at least a clear message.
    /// </summary>
    public const string FallbackModelId = "local-model";

    /// <summary>The key sent when the configured one is blank; keyless local servers accept anything non-empty.</summary>
    public const string DefaultApiKey = "empty";

    /// <summary>
    /// Where requests really go when <see cref="BaseUrl"/> is a sentinel (2026-09-29, the embedded model: its base URL is
    /// <see cref="EmbeddedLlm.EmbeddedEndpoint.BaseUrl"/>, which names it everywhere the user sees it, while the server runs on
    /// a loopback port chosen at each start). Null for every other server.
    /// </summary>
    public Uri? LiveUrl { get; init; }

    /// <summary>
    /// The server answered 401 or 403 when the endpoint was built (2026-12-10, review #50): the start's and a profile switch's connect ask for its
    /// key once (<c>ChatScreen.AskKeyAfterConnectAsync</c>), as a <c>/server</c> pick does.
    /// </summary>
    public bool NeedsKey { get; init; }

    /// <summary>
    /// What a hosted provider's model list says of <see cref="ModelId"/> (2026-12-11, the hosted-providers plan's section 5): its reasoning facts,
    /// whether it takes pictures, its price and parameters, read from the same body as <see cref="PublishedContextLength"/>. Null for every other server.
    /// </summary>
    public Hosted.HostedModelFacts? HostedFacts { get; init; }

    /// <summary>The server's own <c>owned_by</c> from its model list (2026-12-25), or null: what tells a vLLM or SGLang, whose tokenizer may be asked.</summary>
    public string? OwnedBy { get; init; }

    /// <summary>The base URL requests are posted to: <see cref="LiveUrl"/> when set, else <see cref="BaseUrl"/>.</summary>
    public Uri WireUrl => LiveUrl ?? BaseUrl;

    /// <summary>
    /// One stored LLM server key as a request carries it (2026-09-28, the key kept DPAPI-encrypted in the profile like the other two, the user's call;
    /// one value per saved server since 2026-12-09, Item #6): a <c>dpapi:</c> or Keychain value decrypted (<see cref="Settings.SettingsSecrets.Reveal"/>), a
    /// plain one — a variable, the <see cref="DefaultApiKey"/> placeholder, a machine where DPAPI failed — as it is, blank as
    /// <see cref="DefaultApiKey"/>. An encrypted key this user cannot read (another's profile) is <see cref="DefaultApiKey"/>, said in the log naming
    /// <paramref name="whose"/>: the server's 401 then says the rest.
    /// </summary>
    public static string KeyOf(string? stored, string whose)
    {
        ArgumentNullException.ThrowIfNull(whose);
        string value = stored?.Trim() ?? "";
        if (value.Length == 0)
        {
            return DefaultApiKey;
        }

        if (!Sql.WindowsCredentials.IsProtected(value))
        {
            return value;
        }

        if (Settings.SettingsSecrets.Reveal(value) is { } key)
        {
            return key;
        }

        Diagnostics.DiagnosticLog.Warn("Llm", LlmServerText.KeyNotDecrypted(whose));
        return DefaultApiKey;
    }

    /// <summary>
    /// Parses and normalises a user-supplied base URL. Requires an absolute http(s) URI:
    /// <c>UriBuilder</c> happily parses <c>localhost:8080</c> with <c>localhost</c> as the scheme
    /// and produces a nonsense endpoint. Throws <see cref="ArgumentException"/> on anything else.
    /// </summary>
    public static Uri NormalizeBaseUrl(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            throw new ArgumentException("Base URL must not be empty.", nameof(raw));
        }

        var trimmed = raw.Trim();
        if (string.Equals(trimmed, EmbeddedLlm.EmbeddedEndpoint.Alias, StringComparison.OrdinalIgnoreCase))
        {
            // The embedded model (2026-09-29): "embedded" wherever a URL is typed stands for its sentinel.
            return EmbeddedLlm.EmbeddedEndpoint.BaseUrl;
        }

        if (string.Equals(trimmed, Claude.ClaudeCliEndpoint.Alias, StringComparison.OrdinalIgnoreCase))
        {
            // The Claude CLI (2026-09-30): "claude-code" stands for its sentinel the same way.
            return Claude.ClaudeCliEndpoint.BaseUrl;
        }

        if (trimmed.StartsWith(Docker.DockerEndpoint.AliasPrefix, StringComparison.OrdinalIgnoreCase))
        {
            // A chosen Docker container (2026-10-02): "docker:<name>" stands for its sentinel — read before the URL parse, which
            // would take it for a URL of scheme "docker".
            return Docker.DockerEndpoint.ContainerOf(trimmed) is { } container
                ? Docker.DockerEndpoint.BaseUrl(container)
                : throw new ArgumentException($"'{trimmed}' does not name a Docker container (docker:<name>).", nameof(raw));
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var parsed)
            || (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException($"Base URL must be an absolute http or https URI. Received: '{trimmed}'.", nameof(raw));
        }

        return NormalizeBaseUrl(parsed);
    }

    /// <summary>
    /// Returns <paramref name="parsed"/> with its path ending in exactly one <c>/v1</c>.
    ///
    /// <para>Shared by the client and the probe so the two cannot disagree.</para>
    /// </summary>
    public static Uri NormalizeBaseUrl(Uri parsed)
    {
        ArgumentNullException.ThrowIfNull(parsed);

        // A hosted provider's host (2026-12-11, the hosted-providers plan): its own base URL, exact (OpenRouter's is /api/v1, which "/v1" appended
        // to a bare address never finds), or its other version path where one was typed (Gemini's /v1beta); always https, so a key never goes in clear.
        if (Hosted.HostedProviders.For(parsed) is { } hosted)
        {
            return Hosted.HostedProviders.Normalize(hosted, parsed);
        }

        // Trim the trailing slash *before* the check — "/v1/" would otherwise fail
        // EndsWith("/v1") and yield "/v1/v1", 404ing every request.
        var builder = new UriBuilder(parsed);
        var path = builder.Path.TrimEnd('/');
        if (!path.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
        {
            path += "/v1";
        }

        builder.Path = path;
        return builder.Uri;
    }

    /// <summary>
    /// <c>{v1}/models</c>, built with an explicit slash. A relative <see cref="Uri"/> resolved
    /// against a base of <c>/v1</c> <em>replaces</em> the last segment and asks for <c>/models</c>.
    /// </summary>
    public static Uri ModelsUrl(Uri v1Base)
    {
        ArgumentNullException.ThrowIfNull(v1Base);
        return new Uri(v1Base.AbsoluteUri.TrimEnd('/') + "/models");
    }

    /// <summary>
    /// The server root above a <c>/v1</c> base — where LM Studio's <c>/api/v0</c>, llama.cpp's
    /// <c>/props</c> and Ollama's <c>/api</c> live. Everything else about the URI is kept.
    /// </summary>
    public static Uri RootUrl(Uri v1Base)
    {
        ArgumentNullException.ThrowIfNull(v1Base);
        var builder = new UriBuilder(v1Base);
        var path = builder.Path.TrimEnd('/');
        if (path.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
        {
            path = path[..^3];
        }

        builder.Path = path.Length == 0 ? "/" : path;
        return builder.Uri;
    }
}

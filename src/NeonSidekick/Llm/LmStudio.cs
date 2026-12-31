using System.Text;
using System.Text.Json;
using NeonSidekick.Diagnostics;

namespace NeonSidekick.Llm;

/// <summary>
/// One chat model of LM Studio's own list (2026-12-28): its <paramref name="Key"/>, the instances of it loaded now, and its reasoning levels, null when
/// the list doesn't say.
/// </summary>
public sealed record LmStudioModel(string Key, IReadOnlyList<string> Instances, ReasoningChoices? Levels)
{
    /// <summary>Whether <paramref name="id"/> is this model: its key, or a loaded instance's name.</summary>
    public bool Is(string id) => string.Equals(Key, id, StringComparison.OrdinalIgnoreCase) || Instances.Contains(id, StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// LM Studio's native API (2026-12-28, <c>/bench missing</c>), for what its OpenAI side doesn't say: with nothing loaded <c>/v1/models</c> is empty, while
/// <c>GET /api/v1/models</c> lists every downloaded model and the reasoning options it takes. Parsed by hand, no serializer.
/// <para>Loading sends the model alone, so LM Studio's own load settings hold; unloading takes the instance the load answered with, never the key.
/// A model already loaded is never unloaded by the app.</para>
/// </summary>
public sealed class LmStudio
{
    private const string Category = "Llm";

    /// <summary>LM Studio's <c>owned_by</c>, on its models alone: an empty list names nobody.</summary>
    public const string Owner = "organization_owner";

    /// <summary>How long a load may take: a large model off a slow disk; Esc ends the wait before.</summary>
    public static readonly TimeSpan LoadLimit = TimeSpan.FromMinutes(20);

    private static readonly TimeSpan UnloadLimit = TimeSpan.FromSeconds(30);

    private readonly HttpClient _http;
    private readonly HttpClient _loads;

    /// <param name="http">The probes' transport.</param>
    /// <param name="loads">The loads' (a client with no timeout of its own, or .NET's 100 seconds end a long load); <paramref name="http"/> when null.</param>
    public LmStudio(HttpClient http, HttpClient? loads = null)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _loads = loads ?? http;
    }

    /// <summary>Whether a server listing <paramref name="result"/> may be LM Studio: its owner says so, or an empty or nameless list says nothing.</summary>
    public static bool MayBe(ProbeResult result) =>
        result.Exists && !result.NeedsKey && (string.IsNullOrWhiteSpace(result.OwnedBy) || string.Equals(result.OwnedBy.Trim(), Owner, StringComparison.OrdinalIgnoreCase));

    /// <summary>The chat models at <paramref name="baseUrl"/>, or null when it isn't an LM Studio with this API.</summary>
    public async Task<IReadOnlyList<LmStudioModel>?> ModelsAsync(Uri baseUrl, string? apiKey, CancellationToken cancellationToken) =>
        await NativeRequest.TextAsync(_http, Url(baseUrl, "api/v1/models"), apiKey, LlmEndpointProbe.DefaultTimeout, Category, cancellationToken).ConfigureAwait(false) is { } body
            ? Parse(body)
            : null;

    /// <summary>
    /// Loads <paramref name="key"/> with LM Studio's own settings: the instance's id, or null and why. <c>Refused</c> (2026-12-30, the last-15 review's #4) is
    /// a status that says it won't: nothing of it loads later. No answer, an answer without an instance and a status that only gave up waiting (408, 502, 503,
    /// 504) don't say so.
    /// </summary>
    public async Task<(string? Instance, string? Problem, bool Refused)> LoadAsync(Uri baseUrl, string? apiKey, string key, CancellationToken cancellationToken)
    {
        var reply = await NativeRequest.ReadAsync(_loads, Url(baseUrl, "api/v1/models/load"), apiKey, LoadLimit, Category, cancellationToken, Body("model", key)).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return reply.Text is null ? (null, reply.Status is { } status ? "LM Studio answered " + status.ToString(System.Globalization.CultureInfo.InvariantCulture) : "LM Studio didn't answer",
                reply.Status is not (null or 408 or 502 or 503 or 504))
            : InstanceOf(reply.Text) is { } instance ? (instance, null, false)
            : (null, "LM Studio didn't say what it loaded", false);
    }

    /// <summary>Unloads <paramref name="instance"/>; false (logged) when it wouldn't.</summary>
    public async Task<bool> UnloadAsync(Uri baseUrl, string? apiKey, string instance, CancellationToken cancellationToken)
    {
        bool done = (await NativeRequest.ReadAsync(_loads, Url(baseUrl, "api/v1/models/unload"), apiKey, UnloadLimit, Category, cancellationToken, Body("instance_id", instance)).ConfigureAwait(false)).Text is not null;
        if (!done)
        {
            DiagnosticLog.Warn(Category, "LM Studio didn't unload " + instance + "; unload it there to free its memory.");
        }

        return done;
    }

    private static Uri Url(Uri baseUrl, string path) => ContextLengthProbe.Under(LlmEndpoint.RootUrl(LlmEndpoint.NormalizeBaseUrl(baseUrl)), path);

    private static string Body(string name, string value)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString(name, value);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>The list's chat models (<c>type</c> <c>llm</c>); null when it isn't this API's: no <c>models</c>, or entries with no <c>type</c> and <c>key</c>. Pure.</summary>
    public static IReadOnlyList<LmStudioModel>? Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("models", out var list) || list.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var models = new List<LmStudioModel>();
            bool any = false;
            foreach (var entry in list.EnumerateArray())
            {
                if (Text(entry, "type") is not { } type || Text(entry, "key") is not { } key)
                {
                    continue;
                }

                any = true;
                if (type != "llm")
                {
                    continue;   // an embedding model can't chat
                }

                var instances = new List<string>();
                if (entry.TryGetProperty("loaded_instances", out var loaded) && loaded.ValueKind == JsonValueKind.Array)
                {
                    instances.AddRange(loaded.EnumerateArray().Select(i => Text(i, "id")).OfType<string>());
                }

                models.Add(new LmStudioModel(key, instances, LevelsOf(entry)));
            }

            return any ? models : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // capabilities.reasoning.allowed_options: off is the app's none.
    private static ReasoningChoices? LevelsOf(JsonElement entry)
    {
        if (!entry.TryGetProperty("capabilities", out var capabilities) || capabilities.ValueKind != JsonValueKind.Object
            || !capabilities.TryGetProperty("reasoning", out var reasoning) || reasoning.ValueKind != JsonValueKind.Object
            || !reasoning.TryGetProperty("allowed_options", out var options) || options.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var words = options.EnumerateArray().Where(o => o.ValueKind == JsonValueKind.String).Select(o => o.GetString() is "off" ? "none" : o.GetString()!).ToHashSet(StringComparer.Ordinal);
        return ReasoningChoices.FromWords(words);
    }

    private static string? InstanceOf(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return Text(document.RootElement, "instance_id");
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text ? text : null;
}

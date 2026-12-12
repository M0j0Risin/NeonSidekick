using System.Globalization;
using System.Text.Json;
using NeonSidekick.Diagnostics;

namespace NeonSidekick.Llm;

/// <summary>Where <see cref="ServerSampling"/>'s values were read.</summary>
public enum ServerSamplingSource
{
    /// <summary>llama.cpp's <c>GET /props</c>: <c>default_generation_settings.params</c>.</summary>
    LlamaProps,

    /// <summary>Ollama's <c>POST /api/show</c>: the Modelfile's <c>parameters</c> lines.</summary>
    OllamaShow,
}

/// <summary>
/// The sampling a server applies when a request says nothing (2026-09-28, the user's question: "is there a way to know
/// what the server default settings are?"): the fields it named, in range, and where they were read. Display only: nothing
/// is sent because of it.
/// </summary>
public sealed record ServerSampling(IReadOnlyDictionary<SamplingKey, double> Values, ServerSamplingSource Source)
{
    /// <summary>The value of <paramref name="key"/>, or null when the server named none.</summary>
    public double? Value(SamplingKey key) => Values.TryGetValue(key, out double value) ? value : null;

    /// <summary>The values in wire names for the log: <c>temperature 0.8 · top_k 40</c>.</summary>
    public string Describe() =>
        string.Join(LlmSampling.DescribeSeparator, SamplingField.All.Where(f => Values.ContainsKey(f.Key)).Select(f => f.Wire + " " + SamplingField.Format(Values[f.Key])));
}

/// <summary>
/// Asks the connected server what sampling it applies by default (2026-09-28), for the <c>/sampling</c> pane's
/// <c>(server)</c> values. Only some servers say: llama.cpp's <c>/props</c> (<c>default_generation_settings.params</c>)
/// and Ollama's <c>/api/show</c> (the Modelfile's <c>parameters</c>); vLLM, SGLang and LM Studio expose none over their
/// API. The model card's <c>generation_config.json</c> on Hugging Face (a switch of its own, off by default) was read
/// too until 2026-12-11, when the setting was retired (the user's call: the built-in sampling cards cover the known
/// families and send their values); the file's parser stays for <c>/hf</c>'s install (<see cref="GenerationConfigValues"/>).
/// The tiers in order, the first with a value wins; never throws; null means unknown.
/// </summary>
public sealed class ServerSamplingProbe
{
    private const string Category = "Llm";

    private readonly HttpClient _http;

    /// <param name="http">The transport; tests pass one over a stub handler.</param>
    /// <param name="timeout">Per-call ceiling; defaults to <see cref="LlmEndpointProbe.DefaultTimeout"/>.</param>
    public ServerSamplingProbe(HttpClient http, TimeSpan? timeout = null)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        Timeout = timeout ?? LlmEndpointProbe.DefaultTimeout;
        if (Timeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), Timeout, "The probe timeout must be positive.");
        }
    }

    /// <summary>The per-call ceiling in force.</summary>
    public TimeSpan Timeout { get; }

    /// <summary>The defaults for <paramref name="modelId"/>: <c>/props</c>, then <c>/api/show</c>. One log line either way.</summary>
    public async Task<ServerSampling?> DetectAsync(Uri baseUrl, string modelId, string? apiKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(baseUrl);
        ArgumentNullException.ThrowIfNull(modelId);
        var root = LlmEndpoint.RootUrl(LlmEndpoint.NormalizeBaseUrl(baseUrl));

        var found = ParseLlamaProps(await NativeRequest.TextAsync(_http, ContextLengthProbe.Under(root, "props"), apiKey, Timeout, Category, cancellationToken).ConfigureAwait(false))
            ?? ParseOllamaShow(await NativeRequest.TextAsync(_http, ContextLengthProbe.Under(root, "api/show"), apiKey, Timeout, Category, cancellationToken, ContextLengthProbe.ShowBody(modelId)).ConfigureAwait(false));

        DiagnosticLog.Info(Category, found is { } server
            ? $"Server sampling defaults for {modelId}: {server.Describe()} ({SourceWord(server.Source)})."
            : $"Server sampling defaults for {modelId}: none found.");
        return found;
    }

    /// <summary>
    /// Whether the server at <paramref name="baseUrl"/> is llama.cpp (2026-12-08, review fixes #13 and #7): its <c>/props</c> reads as
    /// llama.cpp's (<see cref="ParseLlamaProps"/>, <see cref="ServerSamplingSource.LlamaProps"/>). One short GET with the server's own key;
    /// never throws; false on anything else.
    /// </summary>
    public async Task<bool> IsLlamaCppAsync(Uri baseUrl, string? apiKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(baseUrl);
        var root = LlmEndpoint.RootUrl(LlmEndpoint.NormalizeBaseUrl(baseUrl));
        return ParseLlamaProps(await NativeRequest.TextAsync(_http, ContextLengthProbe.Under(root, "props"), apiKey, Timeout, Category, cancellationToken).ConfigureAwait(false)) is not null;
    }

    /// <summary>The log's word for a source.</summary>
    private static string SourceWord(ServerSamplingSource source) => source switch
    {
        ServerSamplingSource.LlamaProps => "/props",
        _ => "/api/show",
    };

    // ── Parsers: JsonDocument (no serializer context), each null on anything unexpected or with no value ──

    /// <summary>llama.cpp: <c>default_generation_settings.params</c>, else the settings object itself (older builds). Rounded to 6 places: the server reports float32.</summary>
    public static ServerSampling? ParseLlamaProps(string? json) => Parse(json, root =>
    {
        if (!root.TryGetProperty("default_generation_settings", out var settings) || settings.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var values = Numbers(settings.TryGetProperty("params", out var parameters) && parameters.ValueKind == JsonValueKind.Object ? parameters : settings);
        return values.Count > 0 ? new ServerSampling(values, ServerSamplingSource.LlamaProps) : null;
    });

    /// <summary>Ollama: the <c>parameters</c> string, one <c>key value</c> per line (padded); a key that is no field (<c>stop</c>, <c>num_ctx</c>) skipped.</summary>
    public static ServerSampling? ParseOllamaShow(string? json) => Parse(json, root =>
    {
        if (!root.TryGetProperty("parameters", out var parameters) || parameters.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var values = new Dictionary<SamplingKey, double>();
        foreach (var line in parameters.GetString()!.Split('\n'))
        {
            var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && SamplingField.ByWire(parts[0]) is { } field
                && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
            {
                Add(values, field, value);
            }
        }

        return values.Count > 0 ? new ServerSampling(values, ServerSamplingSource.OllamaShow) : null;
    });

    /// <summary>
    /// A model card's <c>generation_config.json</c>: its top-level numeric sampling fields, rounded and in range as a server's are; null with none.
    /// <c>/hf</c>'s install reads a repository's file through it (<see cref="HuggingFace.HfInstall.FromGenerationConfig"/>).
    /// </summary>
    internal static IReadOnlyDictionary<SamplingKey, double>? GenerationConfigValues(string? json) => Parse(json, root =>
    {
        var values = Numbers(root);
        return values.Count > 0 ? values : null;
    });

    private static T? Parse<T>(string? json, Func<JsonElement, T?> read)
        where T : class
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object ? read(document.RootElement) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Every numeric property of <paramref name="element"/> that names a sampling field.</summary>
    private static Dictionary<SamplingKey, double> Numbers(JsonElement element)
    {
        var values = new Dictionary<SamplingKey, double>();
        foreach (var property in element.EnumerateObject())
        {
            if (property.Value.ValueKind == JsonValueKind.Number && SamplingField.ByWire(property.Name) is { } field && property.Value.TryGetDouble(out double value))
            {
                Add(values, field, value);
            }
        }

        return values;
    }

    /// <summary>The value rounded to 6 places (float32 noise: <c>0.949999988079071</c> is 0.95), kept only in its field's range; the first of a key wins.</summary>
    private static void Add(Dictionary<SamplingKey, double> values, SamplingField field, double value)
    {
        double rounded = Math.Round(value, 6);
        if (field.Accepts(rounded))
        {
            values.TryAdd(field.Key, rounded);
        }
    }
}

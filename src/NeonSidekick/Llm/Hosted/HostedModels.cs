using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NeonSidekick.Llm.Hosted;

/// <summary>
/// What a hosted provider's model list says of one model (2026-12-11, the hosted-providers plan's section 5): its context window and where that came
/// from, its reasoning facts (OpenRouter's <c>reasoning.mandatory</c> and <c>supported_efforts</c>), whether it takes pictures, its price and the
/// parameters it takes. Null or empty where the list says nothing: unknown, never guessed.
/// </summary>
public sealed record HostedModelFacts
{
    /// <summary>The window, from the list or the row's fallback.</summary>
    public required ContextLength Window { get; init; }

    /// <summary>Whether the model's list entry carried a <c>reasoning</c> object: no fact, no reasoning field sent.</summary>
    public bool Reasons { get; init; }

    /// <summary>Reasoning can't be switched off (a <c>none</c> is a 400).</summary>
    public bool Mandatory { get; init; }

    /// <summary>The effort words the model takes; empty when the list gives none.</summary>
    public IReadOnlyList<string> Efforts { get; init; } = [];

    /// <summary>Whether it takes pictures: true or false from <c>architecture.input_modalities</c>, null when the list doesn't say.</summary>
    public bool? Pictures { get; init; }

    /// <summary>Dollars per input token (<c>pricing.prompt</c>), or null; −1 when the router's model sets it.</summary>
    public decimal? PromptPrice { get; init; }

    /// <summary>Dollars per output token (<c>pricing.completion</c>), or null.</summary>
    public decimal? CompletionPrice { get; init; }

    /// <summary>The model's <c>supported_parameters</c>, or null when the list gives none (Gemini, a borrowed id).</summary>
    public IReadOnlySet<string>? Parameters { get; init; }

    /// <summary>When the model was listed (OpenRouter's <c>created</c>, Unix seconds; 2026-12-13, Item #1's newest order), or null.</summary>
    public DateTimeOffset? Created { get; init; }

    /// <summary>Whether a parameter is known to be taken: a listed one, never one of an unknown list.</summary>
    public bool Takes(string parameter) => Parameters?.Contains(parameter) == true;
}

/// <summary>
/// The hosted providers' model lists (2026-12-11, the hosted-providers plan's section 5): which URL, which key header, which entries are chat models
/// the app can drive, in which order, and what each says of its model. OpenRouter's <c>/models/user</c> (the account's view, which a wrong key can't
/// pass) and Gemini's <c>models</c> pages joined into one <c>{"models":[…]}</c> body, read with <see cref="JsonDocument"/>, no serializer context.
/// </summary>
public static class HostedModels
{
    /// <summary>OpenRouter's routers kept whatever their fields say (2026-11-26): the free one and the automatic one.</summary>
    public static readonly IReadOnlyList<string> KeptRouters = ["openrouter/auto", "openrouter/free"];

    /// <summary>OpenRouter's automatic router, first in its list: what the picker opens on and what a run with no model uses.</summary>
    public const string AutoModel = "openrouter/auto";

    /// <summary>The Chat Completions route an OpenRouter entry must list, when it lists its routes.</summary>
    public const string ChatRoute = "/api/v1/chat/completions";

    /// <summary>Gemini's list ids carry this prefix; a model id never does.</summary>
    public const string GeminiPrefix = "models/";

    /// <summary>Gemini's media and special models, never a chat model (2026-11-26, the live list).</summary>
    private static readonly Regex GeminiDropped = new("-image|nano-banana|-tts|-live|native-audio|transcribe|omni|embedding|robotics|decision|computer-use", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary>A plain Flash id: <c>gemini-3.8-flash</c>.</summary>
    private static readonly Regex PlainFlash = new(@"^gemini-(\d+(?:\.\d+)?)-flash$", RegexOptions.CultureInvariant);

    /// <summary>The model list's URL for <paramref name="row"/> at <paramref name="v1"/>; <paramref name="pageToken"/> for Gemini's next page.</summary>
    public static Uri ListUrl(HostedProvider row, Uri v1, string? pageToken = null)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(v1);
        string root = v1.AbsoluteUri.TrimEnd('/');
        return row.Wire == HostedWire.Gemini
            ? new Uri(root + "/models?pageSize=1000" + (pageToken is { Length: > 0 } ? "&pageToken=" + Uri.EscapeDataString(pageToken) : ""))
            : new Uri(root + "/models/user");
    }

    /// <summary>The path a line names for the list (<c>/api/v1/models/user</c>, <c>/v1/models</c>).</summary>
    public static string ListPath(HostedProvider row, Uri v1) => ListUrl(row, v1).AbsolutePath;

    /// <summary>The key on a request to <paramref name="row"/>: Gemini's <c>x-goog-api-key</c> (never <c>?key=</c>), else a Bearer token.</summary>
    public static void AddKey(HttpRequestMessage request, HostedProvider row, string? apiKey)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(row);
        if (string.IsNullOrWhiteSpace(apiKey) || apiKey.Trim() == LlmEndpoint.DefaultApiKey)
        {
            return;
        }

        if (row.Wire == HostedWire.Gemini)
        {
            request.Headers.TryAddWithoutValidation("x-goog-api-key", apiKey.Trim());
        }
        else
        {
            request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + apiKey.Trim());
        }
    }

    /// <summary>The next page's token in a Gemini page, or null.</summary>
    public static string? NextPageToken(string page)
    {
        try
        {
            using var document = JsonDocument.Parse(page);
            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("nextPageToken"u8, out var token)
                && token.ValueKind == JsonValueKind.String && token.GetString() is { Length: > 0 } next ? next : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Gemini's pages joined as one <c>{"models":[…]}</c> body, so everything reading the kept list sees one. A page that isn't JSON adds nothing.</summary>
    public static string JoinPages(IEnumerable<string> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteStartArray("models");
            foreach (string page in pages)
            {
                try
                {
                    using var document = JsonDocument.Parse(page);
                    if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("models"u8, out var models) && models.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var model in models.EnumerateArray())
                        {
                            model.WriteTo(writer);
                        }
                    }
                }
                catch (JsonException)
                {
                }
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>
    /// The chat models of <paramref name="row"/>'s list, in the order the picker shows them. OpenRouter: entries that take <c>tools</c>, answer in text
    /// only and, when they list routes, list <see cref="ChatRoute"/>; no <c>:batch</c> id; of the <c>openrouter/</c> routers only
    /// <see cref="KeptRouters"/>; <see cref="AutoModel"/> first. Gemini: <c>gemini-*</c> that <c>generateContent</c>, the media and special kinds
    /// dropped, ids without <c>models/</c>, the newest plain Flash first.
    /// </summary>
    public static IReadOnlyList<string> ChatModels(HostedProvider row, string body)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (string.IsNullOrWhiteSpace(body))
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            return row.Wire == HostedWire.Gemini ? GeminiChatModels(document.RootElement) : OpenRouterChatModels(document.RootElement);
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static List<string> OpenRouterChatModels(JsonElement root)
    {
        var ids = new List<string>();
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("data"u8, out var data) || data.ValueKind != JsonValueKind.Array)
        {
            return ids;
        }

        foreach (var entry in data.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object || Text(entry, "id") is not { Length: > 0 } id || ids.Contains(id, StringComparer.Ordinal))
            {
                continue;
            }

            if (KeptRouters.Contains(id, StringComparer.Ordinal))
            {
                ids.Add(id);
                continue;
            }

            if (id.EndsWith(":batch", StringComparison.Ordinal) || id.StartsWith("openrouter/", StringComparison.Ordinal))
            {
                continue;
            }

            if (!Strings(entry, "supported_parameters").Contains("tools", StringComparer.Ordinal))
            {
                continue;
            }

            if (entry.TryGetProperty("architecture"u8, out var architecture) && architecture.ValueKind == JsonValueKind.Object
                && Strings(architecture, "output_modalities") is { Count: > 0 } outputs && outputs.Any(o => o != "text"))
            {
                continue;
            }

            if (entry.TryGetProperty("endpoints"u8, out var endpoints) && endpoints.ValueKind == JsonValueKind.Array
                && !Strings(entry, "endpoints").Contains(ChatRoute, StringComparer.Ordinal))
            {
                continue;
            }

            ids.Add(id);
        }

        if (ids.Remove(AutoModel))
        {
            ids.Insert(0, AutoModel);
        }

        return ids;
    }

    private static List<string> GeminiChatModels(JsonElement root)
    {
        var ids = new List<string>();
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("models"u8, out var models) || models.ValueKind != JsonValueKind.Array)
        {
            return ids;
        }

        foreach (var entry in models.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object || Text(entry, "name") is not { } name || !name.StartsWith(GeminiPrefix + "gemini-", StringComparison.Ordinal))
            {
                continue;
            }

            string id = name[GeminiPrefix.Length..];
            if (GeminiDropped.IsMatch(id) || !Strings(entry, "supportedGenerationMethods").Contains("generateContent", StringComparer.Ordinal) || ids.Contains(id, StringComparer.Ordinal))
            {
                continue;
            }

            ids.Add(id);
        }

        // The newest plain Flash first (2026-11-26): Google's order may start with a retiring or a costly model.
        string? flash = ids.Select(id => (Id: id, Match: PlainFlash.Match(id)))
            .Where(p => p.Match.Success && decimal.TryParse(p.Match.Groups[1].Value, NumberStyles.Number, CultureInfo.InvariantCulture, out _))
            .OrderByDescending(p => decimal.Parse(p.Match.Groups[1].Value, NumberStyles.Number, CultureInfo.InvariantCulture))
            .Select(p => p.Id).FirstOrDefault();
        if (flash is not null && ids.Remove(flash))
        {
            ids.Insert(0, flash);
        }

        return ids;
    }

    /// <summary>
    /// The model picker's line for each id <paramref name="row"/>'s list names (2026-12-11, the user's call on 2026-11-26: price and window under the
    /// highlighted row), read once for the whole list: an id the list lacks (a typed one) has none, and keeps the plain footer.
    /// </summary>
    public static Func<string, string?> Notes(HostedProvider row, string body)
    {
        var facts = AllFacts(row, body);   // one parse (2026-12-13: a projection over AllFacts)
        return id => facts.TryGetValue(id, out var found) ? HostedText.ModelNote(row, found) : null;
    }

    /// <summary>
    /// Every model <paramref name="row"/>'s list (<paramref name="body"/>) names with what its entry says (2026-12-13, Item #1: the OpenRouter picker's
    /// buttons read them), keyed as the picker lists the ids; one parse. A body that isn't JSON gives none.
    /// </summary>
    public static IReadOnlyDictionary<string, HostedModelFacts> AllFacts(HostedProvider row, string body)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(body);
        var facts = new Dictionary<string, HostedModelFacts>(StringComparer.Ordinal);
        try
        {
            using var document = JsonDocument.Parse(body);
            bool gemini = row.Wire == HostedWire.Gemini;
            var fallback = new HostedModelFacts { Window = new ContextLength(row.FallbackWindow, ContextLengthProbe.ProviderDefaultSource) };
            if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty(gemini ? "models" : "data", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (var entry in list.EnumerateArray())
                {
                    if (entry.ValueKind == JsonValueKind.Object && Text(entry, gemini ? "name" : "id") is { Length: > 0 } id)
                    {
                        string key = gemini && id.StartsWith(GeminiPrefix, StringComparison.Ordinal) ? id[GeminiPrefix.Length..] : id;
                        facts.TryAdd(key, Read(row, entry, fallback));
                    }
                }
            }
        }
        catch (JsonException)
        {
        }

        return facts;
    }

    /// <summary>
    /// What <paramref name="row"/>'s list (<paramref name="body"/>, as <see cref="ProbeResult.ModelsJson"/> keeps it) says of <paramref name="modelId"/>:
    /// the exact entry, else, on OpenRouter, the entry of the id before a routing suffix (<c>:nitro</c>, <c>:floor</c>, <c>:exacto</c> aren't listed;
    /// an exact <c>:free</c> always wins). Never another model's entry: an id the list lacks gets the row's fallback window and no facts.
    /// </summary>
    public static HostedModelFacts Facts(HostedProvider row, string? body, string modelId)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(modelId);
        var fallback = new HostedModelFacts { Window = new ContextLength(row.FallbackWindow, ContextLengthProbe.ProviderDefaultSource) };
        if (string.IsNullOrWhiteSpace(body))
        {
            return fallback;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            var entry = Entry(row, document.RootElement, modelId);
            if (entry is null && row.Wire == HostedWire.Compatible && modelId.LastIndexOf(':') is > 0 and var colon)
            {
                entry = Entry(row, document.RootElement, modelId[..colon]);
            }

            return entry is { } found ? Read(row, found, fallback) : fallback;
        }
        catch (JsonException)
        {
            return fallback;
        }
    }

    private static JsonElement? Entry(HostedProvider row, JsonElement root, string modelId)
    {
        bool gemini = row.Wire == HostedWire.Gemini;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(gemini ? "models" : "data", out var list) || list.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var entry in list.EnumerateArray())
        {
            if (entry.ValueKind == JsonValueKind.Object && Text(entry, gemini ? "name" : "id") is { } id
                && string.Equals(gemini && id.StartsWith(GeminiPrefix, StringComparison.Ordinal) ? id[GeminiPrefix.Length..] : id, modelId, StringComparison.Ordinal))
            {
                return entry.Clone();
            }
        }

        return null;
    }

    private static HostedModelFacts Read(HostedProvider row, JsonElement entry, HostedModelFacts fallback)
    {
        if (row.Wire == HostedWire.Gemini)
        {
            return fallback with
            {
                Window = Positive(entry, "inputTokenLimit") is { } input ? new ContextLength(input, ContextLengthProbe.InputTokenLimitSource) : fallback.Window,
                Reasons = entry.TryGetProperty("thinking"u8, out var thinking) && thinking.ValueKind == JsonValueKind.True,
            };
        }

        // OpenRouter: context_length, or top_provider's when smaller (the provider it routes to may serve less).
        var window = fallback.Window;
        int? listed = Positive(entry, "context_length");
        int? provider = entry.TryGetProperty("top_provider"u8, out var top) && top.ValueKind == JsonValueKind.Object ? Positive(top, "context_length") : null;
        if (provider is { } p && (listed is null || p < listed))
        {
            window = new ContextLength(p, ContextLengthProbe.TopProviderContextSource);
        }
        else if (listed is { } l)
        {
            window = new ContextLength(l, ContextLengthProbe.ContextLengthSource);
        }

        string id = Text(entry, "id") ?? "";
        if (KeptRouters.Contains(id, StringComparer.Ordinal))
        {
            window = fallback.Window;   // a router's figure is its widest model's (2,000,000), not the one it picks
        }

        bool reasons = entry.TryGetProperty("reasoning"u8, out var reasoning) && reasoning.ValueKind == JsonValueKind.Object;
        bool? pictures = entry.TryGetProperty("architecture"u8, out var architecture) && architecture.ValueKind == JsonValueKind.Object
            && architecture.TryGetProperty("input_modalities"u8, out var inputs) && inputs.ValueKind == JsonValueKind.Array
            ? Strings(architecture, "input_modalities").Contains("image", StringComparer.Ordinal)
            : null;
        decimal? prompt = null, completion = null;
        if (entry.TryGetProperty("pricing"u8, out var pricing) && pricing.ValueKind == JsonValueKind.Object)
        {
            prompt = Price(pricing, "prompt");
            completion = Price(pricing, "completion");
        }

        return fallback with
        {
            Window = window,
            Reasons = reasons,
            Mandatory = reasons && reasoning.TryGetProperty("mandatory"u8, out var mandatory) && mandatory.ValueKind == JsonValueKind.True,
            Efforts = reasons ? Strings(reasoning, "supported_efforts") : [],
            Pictures = pictures,
            PromptPrice = prompt,
            CompletionPrice = completion,
            // created through UnixTime (Part 1's D1): an out-of-range number is no date, never a throw.
            Created = entry.TryGetProperty("created"u8, out var created) && created.ValueKind == JsonValueKind.Number && created.TryGetInt64(out long seconds)
                ? Platform.UnixTime.FromSeconds(seconds)
                : null,
            Parameters = entry.TryGetProperty("supported_parameters"u8, out var parameters) && parameters.ValueKind == JsonValueKind.Array
                ? Strings(entry, "supported_parameters").ToHashSet(StringComparer.Ordinal)
                : null,
        };
    }

    private static decimal? Price(JsonElement pricing, string name) =>
        Text(pricing, name) is { } text && decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal value) ? value : null;

    private static string? Text(JsonElement entry, string name) =>
        entry.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static List<string> Strings(JsonElement entry, string name) =>
        entry.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.String).Select(v => v.GetString()!).ToList()
            : [];

    private static int? Positive(JsonElement entry, string name) =>
        entry.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long n) && n > 0 && n <= int.MaxValue ? (int)n : null;
}

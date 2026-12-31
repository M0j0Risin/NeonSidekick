using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Diagnostics;
using NeonSidekick.Settings;

namespace NeonSidekick.Llm;

/// <summary>
/// The sampling a request carries (2026-09-28, the user's ask): <see cref="AppSettingsData.LlmSampling"/> resolved for
/// one model — each field from the model's own entry, else the <see cref="AnyModel"/> entry, else null, which sends
/// nothing and leaves the server's default. <see cref="ApplyTo"/> puts it on a request's <see cref="ChatOptions"/>:
/// the standard fields as the options' own properties, and the whole of it under <see cref="OpenAICompatibleChatClient.SamplingKey"/>
/// for the fields the OpenAI schema has no slot for (top_k, min_p, the repetition penalty, the extra body), which the
/// OpenAI-compatible client writes into the request as it does <c>chat_template_kwargs</c>. The Anthropic API client reads
/// none of it.
/// </summary>
public sealed record LlmSampling
{
    /// <summary>The key of the entry every model without a value of its own falls back to.</summary>
    public const string AnyModel = "*";

    private const string Category = "Llm";

    // Before None: static initialisers run in declaration order, and None's Extra reads this.
    private static readonly IReadOnlyDictionary<string, JsonElement> NoExtra = new Dictionary<string, JsonElement>(StringComparer.Ordinal);

    /// <summary>Nothing set: every field the server's.</summary>
    public static LlmSampling None { get; } = new();

    public double? Temperature { get; init; }

    public double? TopP { get; init; }

    public int? TopK { get; init; }

    public double? MinP { get; init; }

    public double? PresencePenalty { get; init; }

    public double? FrequencyPenalty { get; init; }

    public double? RepetitionPenalty { get; init; }

    /// <summary>A fixed seed (2026-12-30), sent as the standard <c>seed</c> field; null, the server's own, normally random.</summary>
    public long? Seed { get; init; }

    /// <summary>The extra body's top-level fields, the model's entry's winning a key over <see cref="AnyModel"/>'s.</summary>
    public IReadOnlyDictionary<string, JsonElement> Extra { get; init; } = NoExtra;

    /// <summary>The mode this was resolved in (2026-12-07, <see cref="SamplingMode"/>); <see cref="SamplingMode.Both"/> on <see cref="None"/>.</summary>
    public SamplingMode Mode { get; init; }

    /// <summary>The card's name when one of its values is in this sampling (2026-12-07, <see cref="SamplingCards"/>), else null.</summary>
    public string? Card { get; init; }

    /// <summary>
    /// The same model's sampling for No thinking (2026-12-08, review fix #38), beside a Thinking or Both resolve: what a request sent with
    /// thinking off carries (<see cref="For"/>). Null when this one is already No thinking's, or was resolved for one mode alone.
    /// </summary>
    public LlmSampling? WhenNoThinking { get; init; }

    /// <summary>
    /// The sampling a request with <paramref name="effort"/> carries (2026-12-08, review fix #38): <see cref="WhenNoThinking"/> when the
    /// effort is <see cref="ReasoningEffort.None"/> and there is one, else this.
    /// </summary>
    public LlmSampling For(ReasoningEffort? effort) => effort == ReasoningEffort.None && WhenNoThinking is { } side ? side : this;

    /// <summary>True when nothing is set.</summary>
    public bool IsEmpty => SamplingField.All.All(f => Value(f.Key) is null) && Extra.Count == 0;

    /// <summary>True when something needs the request's raw fields: top_k, min_p, the repetition penalty or the extra body.</summary>
    public bool HasRawFields => TopK is not null || MinP is not null || RepetitionPenalty is not null || Extra.Count > 0;

    /// <summary>The value of <paramref name="key"/>, or null.</summary>
    public double? Value(SamplingKey key) => key switch
    {
        SamplingKey.Temperature => Temperature,
        SamplingKey.TopP => TopP,
        SamplingKey.TopK => TopK,
        SamplingKey.MinP => MinP,
        SamplingKey.PresencePenalty => PresencePenalty,
        SamplingKey.FrequencyPenalty => FrequencyPenalty,
        SamplingKey.RepetitionPenalty => RepetitionPenalty,
        SamplingKey.Seed => Seed,
        _ => null,
    };

    /// <summary>The separator of <see cref="Describe"/>'s parts.</summary>
    public const string DescribeSeparator = " · ";

    /// <summary>
    /// The set fields in wire names, for the log and the <c>Sampling › Your values</c> row: <c>temperature 0.6 · top_k 20 · typical_p</c>
    /// — an extra field by its name alone. Empty when nothing is set.
    /// </summary>
    public string Describe()
    {
        var parts = new List<string>();
        foreach (var field in SamplingField.All)
        {
            if (Value(field.Key) is { } value)
            {
                parts.Add(field.Wire + " " + SamplingField.Format(value));
            }
        }

        parts.AddRange(Extra.Keys.Order(StringComparer.Ordinal));
        return string.Join(DescribeSeparator, parts);
    }

    /// <summary>
    /// The sampling for <paramref name="modelId"/> under <paramref name="effective"/>, in the mode in force (2026-12-07,
    /// <see cref="SamplingModes.For"/>: <c>/reasoning</c> none is No thinking, the rest Thinking): field by field, the first with a value of
    /// the model's mode set, the model's Both (its entry's own fields; its key compared ignoring case), <see cref="AnyModel"/>'s mode set,
    /// <see cref="AnyModel"/>'s Both, then the card's set for the mode (<see cref="SamplingCards.For"/>, only while <c>Sampling › Model cards</c>
    /// is on, and only on a local server: <paramref name="local"/>), else nothing (the server's own). The extra body merges <c>*</c> Both, <c>*</c> mode, model Both, model mode, the later
    /// winning a key. A saved value out of its field's range, or an extra key <see cref="ExtraProblem"/> refuses — only a hand-edited
    /// profile holds one — warns and is skipped (the next layer's value, or none, stands); never clamped. An off model entry is
    /// <see cref="None"/>, the card's values too, and an off <see cref="AnyModel"/> entry lends nothing (2026-11-27, the off switch) while
    /// the card still applies. A model with a card and no entries gets the card's (2026-12-07: until then no map was no sampling).
    /// </summary>
    /// <param name="local">Whether the server is one the cards are for (2026-12-08, review fix #13, the user's call): the embedded server, a
    /// Docker server, or a self-hosted server detected as llama.cpp (<c>LlmSession.CardsApply</c>). False, a hosted or other server gets no
    /// card values, only your own.</param>
    /// <remarks>
    /// 2026-12-08, review fix #38: the result carries <see cref="WhenNoThinking"/>, the same model's sampling resolved for No thinking, so a
    /// side request sent with thinking off (a summary, a compaction, a title) carries that mode's values, not the turn's Thinking card.
    /// </remarks>
    /// <param name="ownOnly">A hosted provider (2026-12-11, the hosted-providers plan's section 6): only the model's own entry, none when it is
    /// off, never <see cref="AnyModel"/>'s or a card's; <c>NEONSIDEKICK_LLM_SAMPLING</c> still applies (<see cref="AppSettingsData.LlmSamplingVariable"/>).</param>
    /// <param name="choices">The model's reasoning levels (2026-12-25), so the mode follows the level in force; null while they aren't known.</param>
    public static LlmSampling Resolve(AppSettingsData effective, string? modelId, bool local, bool ownOnly = false, ReasoningChoices? choices = null)
    {
        ArgumentNullException.ThrowIfNull(effective);
        var mode = SamplingModes.For(effective, choices);
        var inForce = Resolve(effective, modelId, local, mode, ownOnly);
        if (mode == SamplingMode.NoThinking)
        {
            return inForce;
        }

        var side = Resolve(effective, modelId, local, SamplingMode.NoThinking, ownOnly);
        return ReferenceEquals(inForce, None) && ReferenceEquals(side, None) ? None : inForce with { WhenNoThinking = side };
    }

    /// <summary>
    /// The sampling for <paramref name="modelId"/> in <paramref name="mode"/>, whatever <c>/reasoning</c> says (2026-12-08, review fix #38):
    /// <see cref="Resolve(AppSettingsData, string?, bool, bool, ReasoningChoices?)"/>'s rules for that one mode, with no <see cref="WhenNoThinking"/>.
    /// </summary>
    public static LlmSampling Resolve(AppSettingsData effective, string? modelId, bool local, SamplingMode mode, bool ownOnly = false)
    {
        ArgumentNullException.ThrowIfNull(effective);
        var map = effective.LlmSampling is { Count: > 0 } saved ? saved : null;
        string? modelKey = map is null || string.IsNullOrWhiteSpace(modelId) ? null : KeyFor(map, modelId);
        var model = modelKey is null || modelKey == AnyModel ? null : map![modelKey];
        if (model is { Off: true })
        {
            return None;   // the server's own defaults, the * values and the card's too
        }

        var any = ownOnly
            ? effective.LlmSamplingVariable
            : map is not null && KeyFor(map, AnyModel) is { } anyKey && map[anyKey] is { Off: false } anyEntry ? anyEntry : null;
        var card = effective.LlmSamplingCards && local && !ownOnly ? SamplingCards.For(modelId) : null;
        if (model is null && any is null && card is null)
        {
            return None;
        }

        var cardSet = card?.For(mode);
        bool fromCard = false;
        var values = new double?[SamplingField.All.Count];
        foreach (var field in SamplingField.All)
        {
            var value = Checked(field, model?.Set(mode), modelKey) ?? Checked(field, model, modelKey)
                ?? Checked(field, any?.Set(mode), AnyModel) ?? Checked(field, any, AnyModel);
            if (value is null && field.Get(cardSet) is { } fromTheCard)
            {
                value = fromTheCard;
                fromCard = true;
            }

            values[(int)field.Key] = value;
        }

        var extra = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        Merge(extra, any?.Extra, AnyModel);
        Merge(extra, any?.Set(mode)?.Extra, AnyModel);
        Merge(extra, model?.Extra, modelKey);
        Merge(extra, model?.Set(mode)?.Extra, modelKey);
        return new LlmSampling
        {
            Mode = mode,
            Card = fromCard ? card!.Name : null,
            Temperature = values[(int)SamplingKey.Temperature],
            TopP = values[(int)SamplingKey.TopP],
            TopK = values[(int)SamplingKey.TopK] is { } k ? (int)k : null,
            MinP = values[(int)SamplingKey.MinP],
            PresencePenalty = values[(int)SamplingKey.PresencePenalty],
            FrequencyPenalty = values[(int)SamplingKey.FrequencyPenalty],
            RepetitionPenalty = values[(int)SamplingKey.RepetitionPenalty],
            Seed = values[(int)SamplingKey.Seed] is { } s ? (long)s : null,
            Extra = extra.Count > 0 ? extra : NoExtra,
        };
    }

    private static double? Checked(SamplingField field, LlmSamplingEntry? entry, string? key)
    {
        if (field.Get(entry) is not { } value)
        {
            return null;
        }

        if (field.Accepts(value))
        {
            return value;
        }

        DiagnosticLog.Warn(Category, $"Sampling for {key}: {field.Wire}={SamplingField.Format(value)} is not {field.RangeText}. Not sending it.");
        return null;
    }

    private static void Merge(Dictionary<string, JsonElement> into, Dictionary<string, JsonElement>? from, string? key)
    {
        if (from is null)
        {
            return;
        }

        foreach (var (name, value) in from)
        {
            if (ExtraProblem(name, value) is { } problem)
            {
                DiagnosticLog.Warn(Category, $"Sampling for {key}: the extra body's {name} {problem}. Not sending it.");
                continue;
            }

            into[name] = value;
        }
    }

    /// <summary>The key <paramref name="map"/> stores <paramref name="modelId"/> under, compared ignoring case, or null.</summary>
    public static string? KeyFor(IReadOnlyDictionary<string, LlmSamplingEntry>? map, string modelId)
    {
        if (map is null)
        {
            return null;
        }

        if (map.ContainsKey(modelId))
        {
            return modelId;
        }

        foreach (var key in map.Keys)
        {
            if (string.Equals(key, modelId, StringComparison.OrdinalIgnoreCase))
            {
                return key;
            }
        }

        return null;
    }

    /// <summary>
    /// The request fields the app writes itself, never taken from the extra body: the conversation, the tools, the
    /// stream, the effort. Pinned.
    /// </summary>
    public static IReadOnlyList<string> ReservedFields { get; } =
        ["model", "messages", "tools", "tool_choice", "parallel_tool_calls", "functions", "function_call", "stream", "stream_options", "n", "reasoning_effort"];

    /// <summary>What the extra body may not say about <c>chat_template_kwargs</c>: it must be an object, merged under the app's switches. Pinned.</summary>
    public const string TemplateKwargsNotObject = "must be a JSON object";

    /// <summary>The refusal of a reserved field. Pinned.</summary>
    public const string ReservedProblem = "is the app's to set";

    /// <summary>
    /// The variable's per-mode sets (2026-12-07, <c>NEONSIDEKICK_LLM_SAMPLING</c>): objects read into <see cref="LlmSamplingEntry.Thinking"/>
    /// and <see cref="LlmSamplingEntry.NoThinking"/>, never an extra body's fields. Not <c>thinking</c>: some OpenAI-compatible APIs take a
    /// top-level <c>thinking</c> object (GLM's, DeepSeek's), so reserving it would block a real field. Pinned.
    /// </summary>
    public static IReadOnlyList<string> ModeSetFields { get; } = ["when_thinking", "when_not_thinking"];

    /// <summary>The refusal of a <see cref="ModeSetFields"/> name as an extra body field (2026-12-07). Pinned.</summary>
    public const string ModeSetProblem = "is the app's per-mode set: use /sampling thinking|nothinking";

    /// <summary>
    /// Why the extra body may not carry <paramref name="name"/>, or null when it may: a reserved field
    /// (<see cref="ReservedFields"/>), a named sampling field (it has its own row), or a
    /// <c>chat_template_kwargs</c> that is not an object (merged with the app's, which win a shared key).
    /// </summary>
    public static string? ExtraProblem(string name, JsonElement value)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "is not a field name";
        }

        if (ReservedFields.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            return ReservedProblem;
        }

        if (ModeSetFields.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            return ModeSetProblem;
        }

        if (SamplingField.ByWire(name) is { } field)
        {
            return $"is a named field: set {field.Wire} itself";
        }

        if (string.Equals(name, OpenAICompatibleChatClient.TemplateKwargsField, StringComparison.Ordinal) && value.ValueKind != JsonValueKind.Object)
        {
            return TemplateKwargsNotObject;
        }

        return null;
    }

    /// <summary>
    /// An extra body typed in: a JSON object whose every key <see cref="ExtraProblem"/> passes; an empty object is none.
    /// False with the reason otherwise.
    /// </summary>
    public static bool TryParseExtra(string text, out Dictionary<string, JsonElement>? extra, out string problem)
    {
        extra = null;
        if (!TryParseObject(text, out var root, out problem))
        {
            return false;
        }

        var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in root.EnumerateObject())
        {
            if (ExtraProblem(property.Name, property.Value) is { } refused)
            {
                problem = $"{property.Name} {refused}";
                return false;
            }

            fields[property.Name] = property.Value.Clone();
        }

        extra = fields.Count > 0 ? fields : null;
        return true;
    }

    /// <summary>The refusal of text that is JSON but no object. Pinned.</summary>
    public const string NotAnObject = "must be a JSON object, {\"field\": value}";

    /// <summary><paramref name="text"/> as a JSON object (cloned: it outlives the document), or false with the reason.</summary>
    private static bool TryParseObject(string text, out JsonElement root, out string problem)
    {
        root = default;
        problem = "";
        try
        {
            using var document = JsonDocument.Parse(text);
            root = document.RootElement.Clone();
        }
        catch (JsonException ex)
        {
            problem = "is not JSON (" + ex.Message + ")";
            return false;
        }

        if (root.ValueKind != JsonValueKind.Object)
        {
            problem = NotAnObject;
            return false;
        }

        return true;
    }

    /// <summary>
    /// A whole entry in wire names (<c>NEONSIDEKICK_LLM_SAMPLING</c>): <c>{"temperature":0.6,"top_k":20,"typical_p":0.9}</c>
    /// — a named field (<see cref="SamplingField.ByWire"/>) must be a number in its range or null (unset), any other key
    /// joins the extra body under <see cref="ExtraProblem"/>'s rule. False with the reason otherwise. Since 2026-12-07
    /// <c>"when_thinking": {…}</c> and <c>"when_not_thinking": {…}</c> (<see cref="ModeSetFields"/>; an object or null) are read by the same
    /// rules into the entry's mode sets; one nested inside another is refused, as any extra key named so is. A seed that is a number but none the field takes
    /// (-1, or 4294967295, "a new one each time" to llama.cpp) is left out with a warning (2026-12-30, the last-15 review's #3), as the saved ones are
    /// (<c>SamplingSeedUpgrade</c>): it went through in the extra body before the seed was a field, and the whole variable was thrown away after.
    /// </summary>
    public static bool TryParseEntry(string text, out LlmSamplingEntry entry, out string problem)
    {
        entry = new LlmSamplingEntry();
        if (!TryParseObject(text, out var root, out problem))
        {
            return false;
        }

        return TryReadEntry(root, entry, topLevel: true, out problem);
    }

    private static bool TryReadEntry(JsonElement root, LlmSamplingEntry entry, bool topLevel, out string problem)
    {
        problem = "";
        foreach (var property in root.EnumerateObject())
        {
            int set = topLevel ? IndexOf(ModeSetFields, property.Name) : -1;
            if (set >= 0)
            {
                if (property.Value.ValueKind == JsonValueKind.Null)
                {
                    continue;
                }

                if (property.Value.ValueKind != JsonValueKind.Object)
                {
                    problem = $"{property.Name} {NotAnObject}";
                    return false;
                }

                var nested = set == 0 ? entry.Thinking ??= new LlmSamplingEntry() : entry.NoThinking ??= new LlmSamplingEntry();
                if (!TryReadEntry(property.Value, nested, topLevel: false, out problem))
                {
                    return false;
                }

                entry.TrimSets();
                continue;
            }

            if (SamplingField.ByWire(property.Name) is { } field)
            {
                if (property.Value.ValueKind == JsonValueKind.Null)
                {
                    continue;
                }

                if (property.Value.ValueKind != JsonValueKind.Number || !property.Value.TryGetDouble(out double value) || !field.Accepts(value))
                {
                    if (field.Key == SamplingKey.Seed && property.Value.ValueKind == JsonValueKind.Number)
                    {
                        DiagnosticLog.Warn(EnvironmentOverrides.Category, $"{EnvironmentOverrides.LlmSamplingVariable}: left out {field.Wire} {property.Value.GetRawText()}; a seed is {field.RangeText}.");
                        continue;
                    }

                    problem = $"{field.Wire} must be {field.RangeText}";
                    return false;
                }

                field.Set(entry, value);
                continue;
            }

            if (ExtraProblem(property.Name, property.Value) is { } refused)
            {
                problem = $"{property.Name} {refused}";
                return false;
            }

            (entry.Extra ??= new Dictionary<string, JsonElement>(StringComparer.Ordinal))[property.Name] = property.Value.Clone();
        }

        return true;
    }

    private static int IndexOf(IReadOnlyList<string> names, string name)
    {
        for (int i = 0; i < names.Count; i++)
        {
            if (string.Equals(names[i], name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// Puts this sampling on <paramref name="options"/>: temperature, top_p, top_k, the two OpenAI penalties and the seed as the
    /// options' own properties (the MEAI adapter writes the five OpenAI ones; top_k it has no field for), and, when
    /// anything is set, this record under <see cref="OpenAICompatibleChatClient.SamplingKey"/> for the raw fields.
    /// </summary>
    public void ApplyTo(ChatOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (IsEmpty)
        {
            return;
        }

        options.Temperature = (float?)Temperature;
        options.TopP = (float?)TopP;
        options.TopK = TopK;
        options.PresencePenalty = (float?)PresencePenalty;
        options.FrequencyPenalty = (float?)FrequencyPenalty;
        options.Seed = Seed;
        (options.AdditionalProperties ??= [])[OpenAICompatibleChatClient.SamplingKey] = this;
    }
}

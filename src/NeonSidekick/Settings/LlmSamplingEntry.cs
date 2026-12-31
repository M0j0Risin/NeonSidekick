using System.Text.Json;
using System.Text.Json.Serialization;

namespace NeonSidekick.Settings;

/// <summary>
/// One model's sampling overrides (2026-09-28, the user's ask: "LLM sampling settings like temperature, top_p, top_k,
/// min_p, presence_penalty and repetition_penalty … override the model defaults if desired"), a value of
/// <see cref="AppSettingsData.LlmSampling"/>. Every field is optional: null is "the server's own default", and a null
/// is not written to <c>profile.json</c>, so an entry holds only what was set. The ranges and the wire names are
/// <see cref="Llm.SamplingField"/>'s; the resolved form a request carries is <see cref="Llm.LlmSampling"/>.
/// </summary>
public sealed class LlmSamplingEntry
{
    /// <summary><c>temperature</c>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? Temperature { get; set; }

    /// <summary><c>top_p</c>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? TopP { get; set; }

    /// <summary><c>top_k</c>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? TopK { get; set; }

    /// <summary><c>min_p</c>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? MinP { get; set; }

    /// <summary><c>presence_penalty</c>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? PresencePenalty { get; set; }

    /// <summary><c>frequency_penalty</c>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? FrequencyPenalty { get; set; }

    /// <summary><c>repetition_penalty</c>, sent as <c>repeat_penalty</c> too (llama.cpp's and LM Studio's name).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? RepetitionPenalty { get; set; }

    /// <summary><c>seed</c> (2026-12-30, the user's ask): the same one usually repeats a reply. In the extra body until then (<see cref="SamplingSeedUpgrade"/>).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? Seed { get; set; }

    /// <summary>
    /// The extra body: top-level request fields written as they are (<c>typical_p</c>, <c>dry_multiplier</c>,
    /// <c>mirostat</c>, …), for what a server knows and the named fields do not cover. The keys
    /// <see cref="Llm.LlmSampling.ExtraProblem"/> refuses never get here from the pane or the variable.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, JsonElement>? Extra { get; set; }

    /// <summary>
    /// Switched off (2026-11-27, the user's ask): the server's own defaults for this model, its values kept. An off model entry sends
    /// nothing, not even the <c>*</c> entry's; an off <c>*</c> entry lends nothing to any model. Written only when true, so an older
    /// <c>profile.json</c> reads as on.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Off { get; set; }

    /// <summary>
    /// The set used while the model thinks (2026-12-07, the user's asks: a card's thinking line), over this entry's own
    /// fields, which are the Both set (<see cref="Llm.SamplingMode"/>). Its own <see cref="Off"/> and nested sets are unused. Written only
    /// when it holds something, so an older <c>profile.json</c> reads as Both alone.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LlmSamplingEntry? Thinking { get; set; }

    /// <summary>The set used under <c>/reasoning none</c> (2026-12-07), as <see cref="Thinking"/> is for thinking.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LlmSamplingEntry? NoThinking { get; set; }

    /// <summary>
    /// True when nothing is set: an entry that says nothing is removed rather than saved. An off entry says something with no values
    /// of its own (2026-11-27): the connected model's tab off drops the <c>*</c> values. A mode set holding something counts (2026-12-07).
    /// </summary>
    [JsonIgnore]
    public bool IsEmpty => !Off && OwnEmpty && Thinking is not { OwnEmpty: false } && NoThinking is not { OwnEmpty: false };

    /// <summary>True when this entry's own fields, the Both set, hold nothing (its off switch and mode sets aside).</summary>
    [JsonIgnore]
    public bool OwnEmpty =>
        Temperature is null && TopP is null && TopK is null && MinP is null && PresencePenalty is null
        && FrequencyPenalty is null && RepetitionPenalty is null && Seed is null && Extra is not { Count: > 0 };

    /// <summary>The set for <paramref name="mode"/>: this entry for Both, else its mode set, or null when it has none.</summary>
    public LlmSamplingEntry? Set(Llm.SamplingMode mode) => mode switch
    {
        Llm.SamplingMode.Thinking => Thinking,
        Llm.SamplingMode.NoThinking => NoThinking,
        _ => this,
    };

    /// <summary>The set for <paramref name="mode"/>, made when absent (Both is this entry). A save's way in (<c>SamplingMenu.Mutate</c>).</summary>
    public LlmSamplingEntry SetFor(Llm.SamplingMode mode) => mode switch
    {
        Llm.SamplingMode.Thinking => Thinking ??= new LlmSamplingEntry(),
        Llm.SamplingMode.NoThinking => NoThinking ??= new LlmSamplingEntry(),
        _ => this,
    };

    /// <summary>Drops a mode set that holds nothing, so an emptied set is not saved (2026-12-07).</summary>
    public void TrimSets()
    {
        if (Thinking is { OwnEmpty: true })
        {
            Thinking = null;
        }

        if (NoThinking is { OwnEmpty: true })
        {
            NoThinking = null;
        }
    }

    /// <summary>A deep copy: <see cref="JsonElement"/>s are cloned so the copy outlives any document; the mode sets too (2026-12-07).</summary>
    public LlmSamplingEntry Copy() => new()
    {
        Temperature = Temperature,
        TopP = TopP,
        TopK = TopK,
        MinP = MinP,
        PresencePenalty = PresencePenalty,
        FrequencyPenalty = FrequencyPenalty,
        RepetitionPenalty = RepetitionPenalty,
        Seed = Seed,
        Extra = Extra?.ToDictionary(p => p.Key, p => p.Value.Clone(), StringComparer.Ordinal),
        Off = Off,
        Thinking = Thinking?.Copy(),
        NoThinking = NoThinking?.Copy(),
    };

    /// <summary>A deep copy of a whole <see cref="AppSettingsData.LlmSampling"/> map, or null.</summary>
    public static Dictionary<string, LlmSamplingEntry>? CopyAll(Dictionary<string, LlmSamplingEntry>? source) =>
        source?.ToDictionary(p => p.Key, p => p.Value?.Copy() ?? new LlmSamplingEntry(), StringComparer.Ordinal);
}

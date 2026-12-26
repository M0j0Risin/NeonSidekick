using System.Text.Json;
using Microsoft.Extensions.AI;

namespace NeonSidekick.Llm;

/// <summary>What a chat template's own text says of thinking (2026-12-25), for one that lists no reasoning levels.</summary>
public enum TemplateThinking
{
    /// <summary>Not known: no template text, or one that mentions thinking without a switch the app knows.</summary>
    Unknown,

    /// <summary>It has <c>enable_thinking</c>: thinking is on or off (Gemma 4, Qwen3.6).</summary>
    Switch,

    /// <summary>It never mentions thinking or reasoning: the model doesn't think.</summary>
    Never,
}

/// <summary>
/// The reasoning efforts a chat template takes (2026-12-10, the user's Qwen4 35B A3B on b13146: "reasoning_effort "medium" is not
/// supported by the chat template, supported levels: low, high, xhigh", a 400 on every turn under <i>Model › Reasoning</i> <c>medium</c>).
/// llama.cpp's <c>GET /props</c> lists them under <c>chat_template_caps</c>: <c>reasoning_effort_levels</c>, lowest to highest, and
/// <c>reasoning_effort_rejected</c>, the ones the template raises on. Since 2026-12-25 vLLM's and SGLang's come from their <c>/tokenize</c>
/// (<see cref="TokenizedEfforts"/>), and a level the template doesn't list goes out as the nearest it does (<see cref="Snap"/>), rejected or not,
/// so the picker, the icon and the request agree (<see cref="Choices"/>). A server that doesn't say gets the effort as asked.
/// </summary>
public sealed record TemplateEfforts(IReadOnlyList<string> Levels, IReadOnlyList<string> Rejected, TemplateThinking Thinking = TemplateThinking.Unknown)
{
    /// <summary>The efforts the request can say, in order (<see cref="ReasoningEffort.None"/> is thinking off).</summary>
    private static readonly (ReasoningEffort Effort, string Word)[] Sayable =
    [
        (ReasoningEffort.Low, "low"), (ReasoningEffort.Medium, "medium"), (ReasoningEffort.High, "high"), (ReasoningEffort.ExtraHigh, "xhigh"),
    ];

    /// <summary>Thinking off goes out as <c>enable_thinking=false</c> alone (2026-12-25): the template refuses <c>none</c> as an effort, as Qwen4's does.</summary>
    public bool OffWithoutWord { get; init; }

    /// <summary>A thinking level needs <c>enable_thinking=true</c> beside it (2026-12-25): thinking is off by default, as in Gemma 4's template on vLLM and SGLang.</summary>
    public bool OnNeedsSwitch { get; init; }

    /// <summary>
    /// The level thinking off comes out as (2026-12-26, the review's #7), for a template that can't switch it off: <c>none</c> renders what
    /// <c>enable_thinking=true</c> and that level do. Null, the usual case: off is off.
    /// </summary>
    public string? OffIs { get; init; }

    /// <summary>The wire word of <paramref name="effort"/>, as the OpenAI adapter writes it, or null for one it doesn't write.</summary>
    public static string? Word(ReasoningEffort effort) => Array.FindIndex(Sayable, s => s.Effort == effort) is int i and >= 0 ? Sayable[i].Word : null;

    /// <summary>
    /// <c>/props</c>' template efforts, or null when the body isn't JSON or has no <c>chat_template_caps.reasoning_effort_levels</c>
    /// (an older llama.cpp, or another server). A missing <c>reasoning_effort_rejected</c> reads as none. <c>chat_template</c>'s text says the rest
    /// (<see cref="ThinkingOf"/>). Pure.
    /// </summary>
    public static TemplateEfforts? Parse(string? props)
    {
        if (string.IsNullOrWhiteSpace(props))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(props);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("chat_template_caps"u8, out var caps) || caps.ValueKind != JsonValueKind.Object
                || !caps.TryGetProperty("reasoning_effort_levels"u8, out var levels) || levels.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            string? template = document.RootElement.TryGetProperty("chat_template"u8, out var text) && text.ValueKind == JsonValueKind.String ? text.GetString() : null;
            return new TemplateEfforts(Words(levels), caps.TryGetProperty("reasoning_effort_rejected"u8, out var rejected) ? Words(rejected) : [], ThinkingOf(template));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>What <paramref name="template"/> says of thinking; <see cref="TemplateThinking.Unknown"/> for no text. Pure.</summary>
    public static TemplateThinking ThinkingOf(string? template) =>
        string.IsNullOrWhiteSpace(template) ? TemplateThinking.Unknown
        : template.Contains("enable_thinking", StringComparison.Ordinal) ? TemplateThinking.Switch
        : template.Contains("think", StringComparison.OrdinalIgnoreCase) || template.Contains("reason", StringComparison.OrdinalIgnoreCase) ? TemplateThinking.Unknown
        : TemplateThinking.Never;

    private static string[] Words(JsonElement array) => array.ValueKind != JsonValueKind.Array ? []
        : [.. array.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!)];

    /// <summary>
    /// The sayable levels the template takes, as indexes into <see cref="Sayable"/>: those listed and not rejected, and <c>xhigh</c> where only
    /// <c>max</c> is listed and <c>xhigh</c> isn't rejected (Inkling 2 Mini).
    /// </summary>
    private List<int> Taken()
    {
        bool Has(IReadOnlyList<string> words, string word) => words.Contains(word, StringComparer.Ordinal);
        return [.. Enumerable.Range(0, Sayable.Length).Where(i => !Has(Rejected, Sayable[i].Word)
            && (Has(Levels, Sayable[i].Word) || (Sayable[i].Effort == ReasoningEffort.ExtraHigh && Has(Levels, "max"))))];
    }

    /// <summary>
    /// The effort to send for <paramref name="asked"/>: itself when the template takes it; else the lowest level it takes at or above it, else the
    /// highest below, so <c>medium</c> with <c>low, high, xhigh</c> is <c>high</c> (2026-12-10: rounding up keeps the thinking the user asked for).
    /// Listed or rejected both count since 2026-12-25: Qwen3.8 lists no <c>high</c>, so it goes out as the <c>xhigh</c> it is. With no level listed,
    /// itself, but <see cref="ReasoningEffort.None"/> for a template that never mentions thinking. Thinking off is itself but where it can't be
    /// (<see cref="OffIs"/>). Pure.
    /// </summary>
    public ReasoningEffort Snap(ReasoningEffort asked)
    {
        if (asked == ReasoningEffort.None && Array.FindIndex(Sayable, s => s.Word == OffIs) is int off and >= 0)
        {
            return Sayable[off].Effort;
        }

        int rank = Array.FindIndex(Sayable, s => s.Effort == asked);
        if (rank < 0)
        {
            return asked;
        }

        var taken = Taken();
        if (taken.Count == 0)
        {
            return Thinking == TemplateThinking.Never ? ReasoningEffort.None : asked;
        }

        int pick = taken.Where(i => i >= rank).DefaultIfEmpty(taken[^1]).First();
        return Sayable[pick].Effort;
    }

    /// <summary>
    /// The pickers' choices (2026-12-25): <c>none</c> and the levels it takes; with none listed, <c>none</c> and <c>on</c> for a template with
    /// <c>enable_thinking</c>, <c>none</c> alone for one that never mentions thinking, else null, not known. Built from <see cref="Snap"/>, so a pick
    /// and its request can't disagree.
    /// </summary>
    public ReasoningChoices? Choices() =>
        Taken().Count > 0 ? ReasoningChoices.From(effort => Word(Snap(effort)))   // off, which has no word, reads as none
        : Thinking switch
        {
            TemplateThinking.Switch => ReasoningChoices.OnOff,
            TemplateThinking.Never => ReasoningChoices.NoneOnly,
            _ => null,
        };
}

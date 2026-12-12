using System.Text.Json;
using Microsoft.Extensions.AI;

namespace NeonSidekick.Llm;

/// <summary>
/// The reasoning efforts a llama.cpp chat template takes (2026-12-10, the user's Qwen4 35B A3B on b13146: "reasoning_effort "medium" is not
/// supported by the chat template, supported levels: low, high, xhigh", a 400 on every turn under <i>Model › Reasoning</i> <c>medium</c>).
/// llama.cpp's <c>GET /props</c> lists them under <c>chat_template_caps</c>: <c>reasoning_effort_levels</c>, lowest to highest, and
/// <c>reasoning_effort_rejected</c>, the ones the template raises on. A rejected effort goes out as the nearest the template takes
/// (<see cref="Snap"/>); a template that rejects nothing, or a server that doesn't say, gets the effort as asked.
/// </summary>
public sealed record TemplateEfforts(IReadOnlyList<string> Levels, IReadOnlyList<string> Rejected)
{
    /// <summary>The efforts the request can say, in order (<see cref="ReasoningEffort.None"/> is thinking off, never snapped).</summary>
    private static readonly (ReasoningEffort Effort, string Word)[] Sayable =
    [
        (ReasoningEffort.Low, "low"), (ReasoningEffort.Medium, "medium"), (ReasoningEffort.High, "high"), (ReasoningEffort.ExtraHigh, "xhigh"),
    ];

    /// <summary>The wire word of <paramref name="effort"/>, as the OpenAI adapter writes it, or null for one it doesn't write.</summary>
    public static string? Word(ReasoningEffort effort) => Array.FindIndex(Sayable, s => s.Effort == effort) is int i and >= 0 ? Sayable[i].Word : null;

    /// <summary>
    /// <c>/props</c>' template efforts, or null when the body isn't JSON or has no <c>chat_template_caps.reasoning_effort_levels</c>
    /// (an older llama.cpp, or another server). A missing <c>reasoning_effort_rejected</c> reads as none. Pure.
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

            return new TemplateEfforts(Words(levels), caps.TryGetProperty("reasoning_effort_rejected"u8, out var rejected) ? Words(rejected) : []);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string[] Words(JsonElement array) => array.ValueKind != JsonValueKind.Array ? []
        : [.. array.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!)];

    /// <summary>
    /// The effort to send for <paramref name="asked"/>: itself unless the template rejects it; else the lowest level the template takes at or
    /// above it, else the highest below (a sayable one, by <see cref="Sayable"/>'s order), so <c>medium</c> with <c>low, high, xhigh</c> is
    /// <c>high</c> (2026-12-10: rounding up keeps the thinking the user asked for). Itself when no level is sayable. Pure.
    /// </summary>
    public ReasoningEffort Snap(ReasoningEffort asked)
    {
        int rank = Array.FindIndex(Sayable, s => s.Effort == asked);
        if (rank < 0 || !Rejected.Contains(Sayable[rank].Word, StringComparer.Ordinal))
        {
            return asked;
        }

        var taken = Enumerable.Range(0, Sayable.Length)
            .Where(i => Levels.Contains(Sayable[i].Word, StringComparer.Ordinal) && !Rejected.Contains(Sayable[i].Word, StringComparer.Ordinal))
            .ToList();
        if (taken.Count == 0)
        {
            return asked;
        }

        int pick = taken.Where(i => i >= rank).DefaultIfEmpty(taken[^1]).First();
        return Sayable[pick].Effort;
    }
}

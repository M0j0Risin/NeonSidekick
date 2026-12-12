using Microsoft.Extensions.AI;

namespace NeonSidekick.Llm.Gemini;

/// <summary>
/// Gemini's <c>thinking_level</c> per model (2026-11-26, read live and confirmed 2026-12-11; the hosted-providers plan's section 11): <c>none</c>
/// can't be honored on Gemini 3 and 4, so it sends the model's lowest level; <c>xhigh</c> only where the model takes it. An id takes the row of the
/// longest name it equals or starts with followed by <c>-</c> (a <c>-preview</c> or dated id its base's row; <c>gemini-2.5-flash-lite</c> its
/// own, never <c>gemini-2.5-flash</c>'s). An unknown id takes <see cref="Unknown"/>; a wrong guess is a "Thinking level" 400 the client resends
/// once without the level, and the model's default stands from then on.
/// </summary>
public sealed record GeminiModelRules(string? NoneWord, bool TakesXHigh)
{
    /// <summary>Gemini 4 (other than Neon and Hydrogen), 3.8 Flash, 3.1 Pro and every id no row names: <c>low</c> for none, <c>high</c> for xhigh.</summary>
    public static readonly GeminiModelRules Unknown = new("low", false);

    private static readonly (string Name, GeminiModelRules Rules)[] Rows =
    [
        ("gemini-4-neon", new("low", true)),
        ("gemini-4-hydrogen", new("low", true)),
        ("gemini-3.6-flash", new("minimal", false)),
        ("gemini-3.5-flash-lite", new("minimal", false)),
        ("gemini-3.1-flash-lite", new("minimal", false)),
        ("gemini-3-flash-preview", new("minimal", false)),
        ("gemini-2.5-flash-lite", new(null, false)),   // off is its default: no level for none
        ("gemini-2.5-flash", new("low", false)),
        ("gemini-2.5-pro", new("low", false)),
    ];

    /// <summary>The row for <paramref name="modelId"/> (the class summary's match).</summary>
    public static GeminiModelRules For(string modelId)
    {
        ArgumentNullException.ThrowIfNull(modelId);
        string id = modelId.StartsWith("models/", StringComparison.Ordinal) ? modelId["models/".Length..] : modelId;
        (string Name, GeminiModelRules Rules)? best = null;
        foreach (var row in Rows)
        {
            bool matches = id == row.Name || id.StartsWith(row.Name + "-", StringComparison.Ordinal);
            if (matches && (best is null || row.Name.Length > best.Value.Name.Length))
            {
                best = row;
            }
        }

        return best?.Rules ?? Unknown;
    }

    /// <summary>The <c>thinking_level</c> for <paramref name="effort"/>, or null to send none (the model's default).</summary>
    public string? Level(ReasoningEffort? effort) => effort switch
    {
        null or ReasoningEffort.None => NoneWord,
        ReasoningEffort.Low => "low",
        ReasoningEffort.Medium => "medium",
        ReasoningEffort.High => "high",
        _ => TakesXHigh ? "xhigh" : "high",
    };
}

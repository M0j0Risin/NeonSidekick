using System.Globalization;

namespace NeonSidekick.Llm.Gemini;

/// <summary>The Gemini client's own words (2026-12-11, the hosted-providers plan's section 11). Pinned.</summary>
public static class GeminiApiText
{
    /// <summary>What a stream that ended before <c>interaction.completed</c> says. Pinned.</summary>
    public const string StreamCut = "The Gemini API stream ended before the reply did.";

    /// <summary>The log line of the resend without earlier thinking. Pinned.</summary>
    public const string ThoughtsDropped = "Gemini refused the thinking sent back; sending again without earlier thinking, its calls as text.";

    /// <summary>The log line of the resend without a thinking level. Pinned.</summary>
    public static string LevelDropped(string modelId) => $"{modelId} refused its thinking level; sending again at the model's default from now on.";

    /// <summary>The log line as the one retry waits.</summary>
    public static string Retrying(int status, TimeSpan wait) =>
        $"Gemini answered {status.ToString(CultureInfo.InvariantCulture)}; trying once more in {LlmTimeouts.Format(wait)}.";

    /// <summary>The warning for a reply cut short by its status.</summary>
    public static string Incomplete(string modelId, string status) => $"The Gemini reply ({modelId}) ended early: {status}.";

    /// <summary>A refused key. Pinned.</summary>
    public static string KeyRefused(string detail) => $"Google refused the key ({detail}). /settings › Frontier › Gemini sets it.";

    /// <summary>A 403: as often the key's project as the key. Pinned.</summary>
    public static string Forbidden(string detail) => $"Google refused this request ({detail}); check the key's project in Google AI Studio.";

    /// <summary>A model with no free quota. Pinned.</summary>
    public const string NoFreeQuota = "This model isn't on Google's free tier; /model picks another, or use a paid project's key.";

    /// <summary>A day's quota spent, or a wait past the retry's cap. Pinned.</summary>
    public static string QuotaSpent(string detail) => $"Google's quota for this model is spent ({detail}); /model picks another.";

    /// <summary>A busy model (Google's 503 "high demand"). Pinned.</summary>
    public static string Busy(string detail) => $"Google's model is busy ({detail}); send again, or /model picks another.";

    /// <summary>A model the list shows but the key can't use (a preview on v1, a retired model). Pinned.</summary>
    public static string NoModel(string detail) => $"Google has no such model for this key ({detail}). /model picks another; type /v1beta after the address for the previews.";

    /// <summary>A blocked reply. Pinned.</summary>
    public static string Blocked(string kind) => $"Google blocked the reply ({kind}).";

    /// <summary>A refused tool schema, with <c>/mcp</c> when MCP tools were offered. Pinned.</summary>
    public static string SchemaRefused(string detail) => $"Google refused a tool's schema ({detail}). /tools or /mcp turns it off.";

    /// <summary>
    /// The one notice of a private stretch handed to Gemini (2026-11-25, the user's call; the hosted-providers plan's section 9a). Pinned.
    /// </summary>
    public const string PrivateNotice =
        "Private: Gemini still gets these messages. Google keeps them 55 days to check for abuse, and with an unpaid key may use them to improve its products.";
}

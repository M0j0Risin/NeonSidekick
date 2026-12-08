using System.Text.RegularExpressions;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Settings;

namespace NeonSidekick.Llm;

/// <summary>
/// One model family's card sampling (2026-12-07, the user's asks and picks): its <see cref="Thinking"/> set (<c>/reasoning</c> low to
/// xhigh) and its <see cref="NoThinking"/> set (<c>none</c>), each the temperature, top_p, top_k and min_p the card gives. A one-set card
/// has the same set in both. The sets are shared: read them, never change them (<see cref="LlmSamplingEntry.Copy"/> first).
/// </summary>
public sealed record SamplingCard(string Name, LlmSamplingEntry Thinking, LlmSamplingEntry NoThinking)
{
    /// <summary>The set for <paramref name="mode"/>: <see cref="NoThinking"/> for that mode, else <see cref="Thinking"/>.</summary>
    public LlmSamplingEntry For(SamplingMode mode) => mode == SamplingMode.NoThinking ? NoThinking : Thinking;

    /// <summary>
    /// The embedded launch's defaults (<c>--temp/--top-p/--top-k</c>, <see cref="EmbeddedModel.Sampling"/>): the Thinking set's three, the
    /// numbers the catalog passed before the cards (a request's own values still override them).
    /// </summary>
    public EmbeddedSampling Launch => new(Thinking.Temperature ?? 1.0, Thinking.TopP ?? 1.0, Thinking.TopK ?? 0);
}

/// <summary>
/// The built-in card table (2026-12-07, the user's pick: "a built-in table of known families, both sets each"): every family the
/// embedded catalog holds, and the Qwen generations matched by id alone. Each value was read off the family's Hugging Face card that day:
/// <list type="bullet">
/// <item>Qwen3.5 / Qwen3.6 / Qwen3.8 (<c>Qwen/Qwen3.5-27B</c>, <c>Qwen/Qwen3.6-35B-A3B</c>, <c>Qwen/Qwen3.8-27B</c>): thinking "temperature=1.0,
/// top_p=0.95, top_k=20, min_p=0.0" (the general line; 3.5 and 3.6 also give 0.6 for precise coding), instruct "temperature=0.7, top_p=0.80,
/// top_k=20, min_p=0.0". Their presence penalties (1.5 or 0.0) are optional ranges and not carried.</item>
/// <item>Qwen3, the 2025 series (<c>Qwen/Qwen3-8B</c>): thinking "Temperature=0.6, TopP=0.95, TopK=20, and MinP=0", non-thinking
/// "Temperature=0.7, TopP=0.8, TopK=20, and MinP=0".</item>
/// <item>Gemma 4 (<c>google/gemma-4-31B-it</c>): one "standardized sampling configuration across all use cases", temperature 1.0, top_p 0.95,
/// top_k 64; thinking is a prompt token there, not other values.</item>
/// <item>HauhauCS's Gemma 4 QAT Balanced builds: 0.6, 0.9, 64 and min_p 0.05, one set (their repeat penalty 1.1 not carried).</item>
/// <item>Muse Glimmer: Meta's card, 1.0, 0.95, 64, one set.</item>
/// </list>
/// gpt-oss was planned and left out: its card (<c>openai/gpt-oss-20b</c>) names no sampling values, only the reasoning level.
/// </summary>
public static partial class SamplingCards
{
    private static LlmSamplingEntry Set(double temperature, double topP, int topK, double? minP) =>
        new() { Temperature = temperature, TopP = topP, TopK = topK, MinP = minP };

    private static SamplingCard OneSet(string name, LlmSamplingEntry set) => new(name, set, set);

    /// <summary>Google's Gemma 4 card. Pinned.</summary>
    public static SamplingCard Gemma4 { get; } = OneSet("Gemma 4", Set(1.0, 0.95, 64, null));

    /// <summary>HauhauCS's Gemma 4 QAT Balanced builds. Pinned.</summary>
    public static SamplingCard HauhauBalanced { get; } = OneSet("HauhauCS Balanced", Set(0.6, 0.9, 64, 0.05));

    /// <summary>Meta's Muse Glimmer card. Pinned.</summary>
    public static SamplingCard Muse { get; } = OneSet("Muse Glimmer", Set(1.0, 0.95, 64, null));

    private static SamplingCard QwenNew(string name) => new(name, Set(1.0, 0.95, 20, 0.0), Set(0.7, 0.8, 20, 0.0));

    /// <summary>Qwen3.5's card. Pinned.</summary>
    public static SamplingCard Qwen35 { get; } = QwenNew("Qwen3.5");

    /// <summary>Qwen3.6's card. Pinned.</summary>
    public static SamplingCard Qwen36 { get; } = QwenNew("Qwen3.6");

    /// <summary>Qwen3.8's card. Pinned.</summary>
    public static SamplingCard Qwen38 { get; } = QwenNew("Qwen3.8");

    /// <summary>Qwen3's card (the 2025 series, the hybrid models that think or not by the prompt). Pinned.</summary>
    public static SamplingCard Qwen3 { get; } = new("Qwen3", Set(0.6, 0.95, 20, 0.0), Set(0.7, 0.8, 20, 0.0));

    /// <summary>
    /// Qwen3's thinking-only builds (2026-12-08, review fix #12: <c>Qwen3-235B-A22B-Thinking-2507</c>, <c>Qwen3-VL-8B-Thinking</c>): they
    /// always think, so their card's one set, the hybrid card's thinking values, in both modes. Pinned.
    /// </summary>
    public static SamplingCard Qwen3Thinking { get; } = OneSet("Qwen3 Thinking", Set(0.6, 0.95, 20, 0.0));

    /// <summary>
    /// Qwen3's non-thinking builds (2026-12-08, review fix #12: <c>Qwen3-30B-A3B-Instruct-2507</c>, <c>Qwen3-Coder-…</c>, the VL and Next
    /// instructs): they never think, so their card's one set, 0.7/0.8/20/0, in both modes. Pinned.
    /// </summary>
    public static SamplingCard Qwen3Instruct { get; } = OneSet("Qwen3 Instruct", Set(0.7, 0.8, 20, 0.0));

    /// <summary>
    /// The id rules, first match wins, over <see cref="Normalize"/>'s form: the HauhauCS QAT Balanced builds before Gemma 4, every Qwen
    /// generation before Qwen3 (whose rules refuse a dot or digit after <c>qwen3</c>, so <c>qwen3.6</c> is never Qwen3), and Qwen3's
    /// thinking-only and instruct or coder builds before its hybrid card (2026-12-08, review fix #12).
    /// </summary>
    private static readonly IReadOnlyList<(Regex Rule, SamplingCard Card)> Rules =
    [
        (HauhauBalancedRule(), HauhauBalanced),
        (Gemma4Rule(), Gemma4),
        (MuseRule(), Muse),
        (Qwen35Rule(), Qwen35),
        (Qwen36Rule(), Qwen36),
        (Qwen38Rule(), Qwen38),
        (Qwen3ThinkingRule(), Qwen3Thinking),
        (Qwen3InstructRule(), Qwen3Instruct),
        (Qwen3Rule(), Qwen3),
    ];

    [GeneratedRegex(@"^qwen3(?![.\d]).*-thinking(?:[-_.]|$)", RegexOptions.CultureInvariant)]
    private static partial Regex Qwen3ThinkingRule();

    [GeneratedRegex(@"^qwen3(?![.\d]).*(?:instruct|coder)", RegexOptions.CultureInvariant)]
    private static partial Regex Qwen3InstructRule();

    [GeneratedRegex(@"^gemma-?4.*qat.*hauhaucs-balanced", RegexOptions.CultureInvariant)]
    private static partial Regex HauhauBalancedRule();

    [GeneratedRegex(@"^gemma-?4(?!\d)", RegexOptions.CultureInvariant)]
    private static partial Regex Gemma4Rule();

    [GeneratedRegex(@"^muse-?glimmer", RegexOptions.CultureInvariant)]
    private static partial Regex MuseRule();

    [GeneratedRegex(@"^qwen3\.5(?!\d)", RegexOptions.CultureInvariant)]
    private static partial Regex Qwen35Rule();

    [GeneratedRegex(@"^qwen3\.6(?!\d)", RegexOptions.CultureInvariant)]
    private static partial Regex Qwen36Rule();

    [GeneratedRegex(@"^qwen3\.8(?!\d)", RegexOptions.CultureInvariant)]
    private static partial Regex Qwen38Rule();

    [GeneratedRegex(@"^qwen3(?![.\d])", RegexOptions.CultureInvariant)]
    private static partial Regex Qwen3Rule();

    /// <summary>
    /// An id as the rules read it: lower-cased, its owner or path cut (<c>Qwen/Qwen3-8B</c>, <c>C:\models\x.gguf</c>), a <c>.gguf</c> end cut.
    /// LM Studio's <c>qwen/qwen3-8b</c>, Ollama's <c>qwen3:8b</c>, Hugging Face's <c>Qwen/Qwen3-8B</c> and a GGUF file name all read
    /// <c>qwen3…</c>; the quant after the name never matters, since every rule reads the start.
    /// </summary>
    public static string Normalize(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        string name = id.Trim().ToLowerInvariant();
        int cut = Math.Max(name.LastIndexOf('/'), name.LastIndexOf('\\'));
        if (cut >= 0)
        {
            name = name[(cut + 1)..];
        }

        return name.EndsWith(".gguf", StringComparison.Ordinal) ? name[..^5] : name;
    }

    /// <summary>
    /// The card for <paramref name="modelId"/>, or null: an embedded model's own (<see cref="EmbeddedModel.Card"/>, so it never rests on the
    /// name rules), else the first rule that matches.
    /// </summary>
    public static SamplingCard? For(string? modelId)
    {
        if (string.IsNullOrWhiteSpace(modelId))
        {
            return null;
        }

        if (EmbeddedModelCatalog.Find(modelId)?.Card is { } embedded)
        {
            return embedded;
        }

        // 2026-12-08, review fix #61: a GGUF named owner_model (bartowski's Qwen_Qwen3-8B-…, google_gemma-4-…) is read again from after
        // its first underscore when the whole name matched nothing.
        string name = Normalize(modelId);
        int owner = name.IndexOf('_', StringComparison.Ordinal);
        return Match(name) ?? (owner > 0 ? Match(name[(owner + 1)..]) : null);

        static SamplingCard? Match(string name)
        {
            foreach (var (rule, card) in Rules)
            {
                if (rule.IsMatch(name))
                {
                    return card;
                }
            }

            return null;
        }
    }
}

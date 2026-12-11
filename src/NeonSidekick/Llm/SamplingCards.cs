using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using NeonSidekick.Diagnostics;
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

/// <summary>The cards file's form (2026-12-09, Item #17): <c>{"cards": [...]}</c>.</summary>
public sealed class SamplingCardsFile
{
    public List<SamplingCardEntry> Cards { get; set; } = [];
}

/// <summary>
/// One card in <c>assets/models/sampling-cards.json</c>: its name, its id rules (over <see cref="SamplingCards.Normalize"/>'s form, first match
/// wins across the file), the thinking set and, for a two-set card, the not-thinking set; <see cref="Source"/> is a note the app never reads.
/// </summary>
public sealed class SamplingCardEntry
{
    public string Name { get; set; } = "";

    public List<string> Match { get; set; } = [];

    public LlmSamplingEntry? Thinking { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LlmSamplingEntry? NoThinking { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Source { get; set; }
}

/// <summary>The cards file's source-generated JSON, camelCase.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true)]
[JsonSerializable(typeof(SamplingCardsFile))]
public sealed partial class SamplingCardsJsonContext : JsonSerializerContext;

/// <summary>
/// The built-in card table (2026-12-07, the user's pick: "a built-in table of known families, both sets each"), read from
/// <c>assets/models/sampling-cards.json</c> since 2026-12-09 (Item #17, the user's ask: a family added by a file edit): every family the
/// embedded catalog holds, and the Qwen generations matched by id alone, each card's source noted in the file. The rules run in the file's
/// order, first match wins: the HauhauCS QAT Balanced builds before Gemma 4, every Qwen generation before Qwen3, Qwen3's thinking-only and
/// instruct builds before its hybrid card. A card that breaks a rule (a name taken, a pattern that won't compile, a value out of range) is left
/// out with a warning, never fatal. gpt-oss was planned and left out: its card names no sampling values, only the reasoning level.
/// </summary>
public static class SamplingCards
{
    /// <summary>The cards file's manifest name.</summary>
    public const string ResourceName = "models/sampling-cards.json";

    private static readonly Lazy<(IReadOnlyList<SamplingCard> Cards, IReadOnlyList<(Regex Rule, SamplingCard Card)> Rules)> BuiltIn = new(LoadBuiltIn);

    /// <summary>The built-in cards in the file's order.</summary>
    public static IReadOnlyList<SamplingCard> All => BuiltIn.Value.Cards;

    /// <summary>The built-in card named <paramref name="name"/> (any case), or null.</summary>
    public static SamplingCard? ByName(string? name) =>
        string.IsNullOrWhiteSpace(name) ? null : All.FirstOrDefault(c => string.Equals(c.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Google's Gemma 4 card. Pinned.</summary>
    public static SamplingCard Gemma4 => ByName("Gemma 4")!;

    /// <summary>HauhauCS's Gemma 4 QAT Balanced builds. Pinned.</summary>
    public static SamplingCard HauhauBalanced => ByName("HauhauCS Balanced")!;

    /// <summary>Meta's Muse Glimmer card. Pinned.</summary>
    public static SamplingCard Muse => ByName("Muse Glimmer")!;

    /// <summary>Qwen3.5's card. Pinned.</summary>
    public static SamplingCard Qwen35 => ByName("Qwen3.5")!;

    /// <summary>Qwen3.6's card. Pinned.</summary>
    public static SamplingCard Qwen36 => ByName("Qwen3.6")!;

    /// <summary>Qwen3.8's card. Pinned.</summary>
    public static SamplingCard Qwen38 => ByName("Qwen3.8")!;

    /// <summary>Qwen3's card (the 2025 series, the hybrid models that think or not by the prompt). Pinned.</summary>
    public static SamplingCard Qwen3 => ByName("Qwen3")!;

    /// <summary>Qwen3's thinking-only builds (2026-12-08, review fix #12): one set, the hybrid card's thinking values. Pinned.</summary>
    public static SamplingCard Qwen3Thinking => ByName("Qwen3 Thinking")!;

    /// <summary>Qwen3's non-thinking builds (2026-12-08, review fix #12): one set, 0.7/0.8/20/0. Pinned.</summary>
    public static SamplingCard Qwen3Instruct => ByName("Qwen3 Instruct")!;

    private static (IReadOnlyList<SamplingCard>, IReadOnlyList<(Regex, SamplingCard)>) LoadBuiltIn()
    {
        using var stream = typeof(SamplingCards).Assembly.GetManifestResourceStream(ResourceName);
        string json = stream is null ? "{}" : new StreamReader(stream).ReadToEnd();
        var (cards, rules, problems) = Load(json);
        foreach (string problem in problems)
        {
            DiagnosticLog.Warn("Sampling", "cards: " + problem);
        }

        return (cards, rules);
    }

    /// <summary>
    /// <paramref name="json"/> as cards in the file's order, their compiled rules (first match wins) and the problems: a card whose name is taken,
    /// a pattern that won't compile or a value out of range (temperature 0–2, top_p 0–1, top_k at least 0, min_p 0–1) is left out with one. Pure.
    /// </summary>
    public static (IReadOnlyList<SamplingCard> Cards, IReadOnlyList<(Regex Rule, SamplingCard Card)> Rules, IReadOnlyList<string> Problems) Load(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        var cards = new List<SamplingCard>();
        var rules = new List<(Regex, SamplingCard)>();
        var problems = new List<string>();
        SamplingCardsFile? file;
        try
        {
            file = JsonSerializer.Deserialize(json, SamplingCardsJsonContext.Default.SamplingCardsFile);
        }
        catch (JsonException ex)
        {
            return ([], [], ["not a cards file (" + ex.Message + ")"]);
        }

        foreach (var entry in file?.Cards ?? [])
        {
            string name = entry.Name.Trim();
            if (name.Length == 0 || cards.Any(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                problems.Add((name.Length == 0 ? "a card" : name) + ": no name, or the name is taken");
                continue;
            }

            if (entry.Thinking is not { } thinking)
            {
                problems.Add(name + ": no thinking set");
                continue;
            }

            if ((RangeProblem(thinking) ?? (entry.NoThinking is { } other ? RangeProblem(other) : null)) is { } range)
            {
                problems.Add(name + ": " + range);
                continue;
            }

            var compiled = new List<Regex>();
            string? broken = null;
            foreach (string pattern in entry.Match)
            {
                try
                {
                    compiled.Add(new Regex(pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250)));
                }
                catch (ArgumentException)
                {
                    broken = pattern;
                    break;
                }
            }

            if (broken is not null)
            {
                problems.Add(name + ": the pattern " + broken + " won't compile");
                continue;
            }

            var card = new SamplingCard(name, thinking, entry.NoThinking ?? thinking);
            cards.Add(card);
            rules.AddRange(compiled.Select(rule => (rule, card)));
        }

        return (cards, rules, problems);
    }

    /// <summary>Why a set's values are out of the cards' ranges, or null (internal since 2026-12-10, review #63: your catalog's own cards are held to them too).</summary>
    internal static string? RangeProblem(LlmSamplingEntry set) =>
        Out(SamplingKey.Temperature, set.Temperature) ? "temperature must be 0 to 2"
        : Out(SamplingKey.TopP, set.TopP) ? "top_p must be 0 to 1"
        : Out(SamplingKey.TopK, set.TopK) ? "top_k must be 0 or more"
        : Out(SamplingKey.MinP, set.MinP) ? "min_p must be 0 to 1"
        : null;

    private static bool Out(SamplingKey key, double? value) => value is { } v && InCardRange(key, v) != v;

    /// <summary>
    /// <paramref name="value"/> as a card may hold it (2026-12-11, review #13: an <c>/hf</c> install saved what the wider server ranges took, and the
    /// catalog then refused its own file): in range as it is; <c>top_k</c> -1 as 0 (both mean off); anything else (temperature over 2, NaN) null, dropped.
    /// </summary>
    internal static double? InCardRange(SamplingKey key, double value) => key switch
    {
        SamplingKey.Temperature => value is >= 0 and <= 2 ? value : null,
        SamplingKey.TopP or SamplingKey.MinP => value is >= 0 and <= 1 ? value : null,
        SamplingKey.TopK => value == -1 ? 0 : value >= 0 ? value : null,
        _ => double.IsFinite(value) ? value : null,
    };

    /// <summary>A card's four values held to <see cref="InCardRange"/> in place (none of its others are a card's). Idempotent; null is left alone.</summary>
    internal static void ClampToCard(LlmSamplingEntry? set)
    {
        if (set is null)
        {
            return;
        }

        set.Temperature = set.Temperature is { } t ? InCardRange(SamplingKey.Temperature, t) : null;
        set.TopP = set.TopP is { } p ? InCardRange(SamplingKey.TopP, p) : null;
        set.TopK = set.TopK is { } k && InCardRange(SamplingKey.TopK, k) is { } kept ? (int)kept : null;
        set.MinP = set.MinP is { } m ? InCardRange(SamplingKey.MinP, m) : null;
    }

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
            foreach (var (rule, card) in BuiltIn.Value.Rules)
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

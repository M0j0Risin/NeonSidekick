using Microsoft.Extensions.AI;
using NeonSidekick.Llm.Anthropic;
using NeonSidekick.Llm.Gemini;
using NeonSidekick.Llm.Hosted;
using NeonSidekick.Llm.OpenAIPlatform;

namespace NeonSidekick.Llm;

/// <summary>One row of the reasoning pickers: the word the model gets, and the saved level a pick of it writes (one of <see cref="ReasoningLevel.Levels"/>).</summary>
public sealed record ReasoningRow(string Word, string Saves);

/// <summary>A chat client that can say which reasoning levels its model takes (2026-12-25), reached through <c>GetService</c> as a wrapper hides the client.</summary>
public interface IReasoningClient
{
    /// <summary>The levels as known now, from memory alone (the icon asks on every frame); null while they aren't known.</summary>
    ReasoningChoices? ReasoningChoices { get; }

    /// <summary>The levels, the server asked when it can say and hasn't yet; null when they can't be known. Never throws but for a cancel.</summary>
    Task<ReasoningChoices?> LearnReasoningAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Whether what <see cref="LearnReasoningAsync"/> just answered is the last word (2026-12-26, the review's #3): a null after a timeout isn't, and is
    /// asked again rather than remembered. True for a client that goes by rules.
    /// </summary>
    bool ReasoningFinal => true;

    /// <summary>
    /// The levels another source gave for this client's model (2026-12-30, the review's #6: LM Studio's own API, or <c>/bench missing</c> asking the model),
    /// so the sampling's mode, a side request and a saved run go by what the pickers show. Kept only by a client whose own server may say nothing, and only
    /// while it does; what goes on the wire doesn't change.
    /// </summary>
    void TellReasoning(ReasoningChoices choices)
    {
    }
}

/// <summary>
/// The reasoning levels one model really has (2026-12-25, the user's ask: "an honest picker ... the choices be limited to those which are actually
/// available to the model"). Each of the five saved levels maps to the word the model gets, and levels that get the same word are one row. The saved
/// values stay the five words, so profiles, variables and exports don't change: <see cref="On"/> and <see cref="Minimal"/> are display words only, and
/// picking the row already in force keeps the level saved (<see cref="LevelFor"/>), so <c>medium</c> shown as <c>on</c> under Gemma is <c>medium</c>
/// again on the next model. A model whose levels aren't known has none of these: every caller then shows <see cref="All"/>.
/// </summary>
public sealed class ReasoningChoices
{
    /// <summary>Thinking that is only on or off, on. Pinned.</summary>
    public const string On = "on";

    /// <summary>The least thinking of a model that can't stop (GPT-5, some of Gemini's and OpenRouter's). Pinned.</summary>
    public const string Minimal = "minimal";

    private const string None = "none";

    /// <summary>The row of each saved level, in <see cref="ReasoningLevel.Levels"/>' order.</summary>
    private readonly ReasoningRow[] _byLevel;

    private ReasoningChoices(IReadOnlyList<string> words, string modelName = "")
    {
        ModelName = modelName;
        var rows = new List<ReasoningRow>();
        _byLevel = new ReasoningRow[ReasoningLevel.Levels.Length];
        for (int i = 0; i < _byLevel.Length; i++)
        {
            var row = rows.Find(r => r.Word == words[i]);
            if (row is null)
            {
                row = new ReasoningRow(words[i], Saved(words, words[i]));
                rows.Add(row);
            }

            _byLevel[i] = row;
        }

        // By the level each saves, not by the first that leads there (2026-12-26): none leads to medium where thinking can't be switched off, and low is still less.
        Rows = [.. rows.OrderBy(r => Array.IndexOf(ReasoningLevel.Levels, r.Saves))];
    }

    /// <summary>The word each of the five saved levels leads to, in <see cref="ReasoningLevel.Levels"/>' order (2026-12-28): what a saved bench run keeps.</summary>
    public IReadOnlyList<string> ByLevel => [.. _byLevel.Select(r => r.Word)];

    /// <summary>The choices whose <see cref="ByLevel"/> is <paramref name="words"/>; null for a list that isn't five words (a file edited by hand).</summary>
    public static ReasoningChoices? FromByLevel(IReadOnlyList<string>? words) =>
        words is { Count: var count } && count == ReasoningLevel.Levels.Length && words.All(w => !string.IsNullOrWhiteSpace(w)) ? new ReasoningChoices(words) : null;

    /// <summary>
    /// The choices of a model whose server lists the words it takes, <c>none</c> for off (2026-12-28, LM Studio's <c>allowed_options</c>): each level the
    /// nearest listed word, <see cref="On"/> for any thinking where that is all there is. Null for an empty list.
    /// </summary>
    public static ReasoningChoices? FromWords(IReadOnlyCollection<string> offered)
    {
        ArgumentNullException.ThrowIfNull(offered);
        string[] order = [None, Minimal, "low", "medium", "high", "xhigh"];
        var known = order.Where(offered.Contains).ToList();
        bool on = offered.Contains(On);
        if (known.Count == 0 && !on)
        {
            return null;
        }

        string Nearest(string level)
        {
            if (known.Contains(level))
            {
                return level;
            }

            var thinking = known.Where(w => w != None).ToList();
            if (level == None)
            {
                return thinking.Count > 0 ? thinking[0] : On;   // it can't stop thinking: its least
            }

            if (on && thinking.Count == 0)
            {
                return On;
            }

            int at = Array.IndexOf(order, level);
            return thinking.Count == 0 ? None : thinking.MinBy(w => (Math.Abs(Array.IndexOf(order, w) - at), -Array.IndexOf(order, w)))!;
        }

        return new ReasoningChoices([.. ReasoningLevel.Levels.Select(Nearest)]);
    }

    /// <summary>The rows, least thinking first.</summary>
    public IReadOnlyList<ReasoningRow> Rows { get; }

    /// <summary>The model's short name for <see cref="TypedError"/>; empty when nobody named it.</summary>
    public string ModelName { get; }

    /// <summary>All five levels, each its own: a server or model whose levels aren't known.</summary>
    public static ReasoningChoices All { get; } = new(ReasoningLevel.Levels);

    /// <summary><c>none</c> alone: a model that never thinks.</summary>
    public static ReasoningChoices NoneOnly { get; } = new([None, None, None, None, None]);

    /// <summary><c>none</c> and <see cref="On"/>: a model whose thinking is only on or off (Gemma 4, Qwen3.6).</summary>
    public static ReasoningChoices OnOff { get; } = new([None, On, On, On, On]);

    /// <summary>
    /// The choices of a model that gets <paramref name="word"/> of each level: null or empty (no word sent) is <c>none</c>, and OpenRouter's
    /// <c>max</c> is <c>xhigh</c>, the saved level that leads to it.
    /// </summary>
    public static ReasoningChoices From(Func<ReasoningEffort, string?> word)
    {
        ArgumentNullException.ThrowIfNull(word);
        return new ReasoningChoices([.. ReasoningLevel.Levels.Select(level =>
        {
            ReasoningLevel.TryParse(level, out var effort);
            return word(effort) switch
            {
                null or "" => None,
                "max" => "xhigh",
                { } sent => sent,
            };
        })]);
    }

    /// <summary>These choices with the model's short name on them.</summary>
    public ReasoningChoices Named(string modelName) => new([.. _byLevel.Select(r => r.Word)], modelName);

    /// <summary>
    /// The level a pick of <paramref name="word"/> saves: the one it is named after when that leads there; <see cref="On"/> saves <c>medium</c>; else
    /// (<see cref="Minimal"/>, or a word no level of its name leads to) the first level that does, so GPT-5's <c>minimal</c> is <c>none</c>, and
    /// <c>low</c> on a model that can also turn thinking off.
    /// </summary>
    private static string Saved(IReadOnlyList<string> words, string word)
    {
        int own = Array.IndexOf(ReasoningLevel.Levels, word == On ? "medium" : word);
        if (own >= 0 && words[own] == word)
        {
            return ReasoningLevel.Levels[own];
        }

        for (int i = 0; i < words.Count; i++)
        {
            if (words[i] == word)
            {
                return ReasoningLevel.Levels[i];
            }
        }

        return ReasoningLevel.Default;
    }

    /// <summary>The row <paramref name="savedLevel"/> leads to; a word that is none of the five reads as <see cref="ReasoningLevel.Default"/>, as <see cref="ReasoningLevel.Resolve"/> has it.</summary>
    public ReasoningRow InForce(string? savedLevel) => _byLevel[Index(savedLevel)];

    /// <summary>The index of <see cref="InForce"/>'s row in <see cref="Rows"/>.</summary>
    public int CursorOf(string? savedLevel)
    {
        var row = InForce(savedLevel);
        for (int i = 0; i < Rows.Count; i++)
        {
            if (ReferenceEquals(Rows[i], row))
            {
                return i;
            }
        }

        return 0;
    }

    /// <summary>The level to save for a pick of <paramref name="row"/>: the one saved already when that row is in force, else the row's own.</summary>
    public string LevelFor(ReasoningRow row, string? savedLevel)
    {
        ArgumentNullException.ThrowIfNull(row);
        return InForce(savedLevel) == row ? ReasoningLevel.Levels[Index(savedLevel)] : row.Saves;
    }

    /// <summary>The row a typed <paramref name="word"/> names (any case), or null when the model has none.</summary>
    public ReasoningRow? Find(string? word)
    {
        string asked = (word ?? "").Trim();
        return Rows.FirstOrDefault(r => string.Equals(r.Word, asked, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Whether <paramref name="effort"/> thinks on this model, as an effort: <see cref="ReasoningEffort.None"/> when it leads to no thinking, some
    /// thinking level when it doesn't (a model that always thinks). What the sampling's mode goes by, never what is sent.
    /// </summary>
    public ReasoningEffort? EffortInForce(ReasoningEffort? effort)
    {
        if (effort is not { } asked)
        {
            return null;
        }

        bool off = InForce(ReasoningLevel.Name(asked)).Word == None;
        return off ? ReasoningEffort.None : asked == ReasoningEffort.None ? ReasoningEffort.Low : asked;
    }

    /// <summary>The words in a sentence: <c>none</c>, <c>none or on</c>, <c>none, low, high or xhigh</c>. Pinned.</summary>
    public string Words => Rows.Count == 1 ? Rows[0].Word : string.Join(", ", Rows.Take(Rows.Count - 1).Select(r => r.Word)) + " or " + Rows[^1].Word;

    /// <summary>What <c>/reasoning &lt;word&gt;</c> answers to a word this model lacks: <c>Qwen4 35B A3B takes none, low, high or xhigh.</c> Pinned.</summary>
    public string TypedError => (ModelName.Length == 0 ? "This model" : ModelName) + " takes " + Words + ".";

    private static int Index(string? savedLevel) =>
        ReasoningLevel.TryParse(savedLevel, out var effort) ? Array.IndexOf(ReasoningLevel.Levels, ReasoningLevel.Name(effort)) : Array.IndexOf(ReasoningLevel.Levels, ReasoningLevel.Default);

    // ── Hosted models: the rules each client already shapes its requests by, no second table ──

    /// <summary>OpenAI's, by <see cref="OpenAIModelRules.EffortWord"/>.</summary>
    public static ReasoningChoices Of(OpenAIModelRules rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return From(effort => rules.EffortWord(effort));
    }

    /// <summary>Claude's: <c>none</c> where thinking can be switched off, else the lowest effort; the budget family keeps <c>xhigh</c>, which has its own budget.</summary>
    public static ReasoningChoices Of(ClaudeModelRules rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return From(effort => effort == ReasoningEffort.None && rules.CanDisableThinking ? None
            : rules.Family == ThinkingFamily.Budget ? ReasoningLevel.Name(effort)
            : rules.EffortWord(effort));
    }

    /// <summary>Gemini's, by <see cref="GeminiModelRules.Level"/>.</summary>
    public static ReasoningChoices Of(GeminiModelRules rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return From(effort => rules.Level(effort));
    }

    /// <summary>
    /// OpenRouter's, by <see cref="HostedShape.OpenRouterEffort"/>; null when its list said nothing of the model (no facts, or an id the list lacks,
    /// which carries no parameters).
    /// </summary>
    public static ReasoningChoices? OfOpenRouter(HostedModelFacts? facts, bool noneRefused = false) =>
        facts is null || (!facts.Reasons && facts.Parameters is null) ? null : From(effort => HostedShape.OpenRouterEffort(facts, effort, noneRefused));

    /// <summary>
    /// The choices of <paramref name="modelId"/> on the hosted API at <paramref name="baseUrl"/>, read from the rules alone; null for any other
    /// server, and for an OpenRouter model <paramref name="facts"/> doesn't describe.
    /// </summary>
    public static ReasoningChoices? ForHosted(Uri? baseUrl, string? modelId, HostedModelFacts? facts)
    {
        if (baseUrl is null || string.IsNullOrWhiteSpace(modelId))
        {
            return null;
        }

        return ClaudeApi.IsClaudeApi(baseUrl) ? Of(ClaudeModelRules.For(modelId))
            : OpenAIApi.IsOpenAIApi(baseUrl) ? Of(OpenAIModelRules.For(modelId))
            : HostedProviders.For(baseUrl) is not { } row ? null
            : row.Wire == HostedWire.Gemini ? Of(GeminiModelRules.For(modelId))
            : OfOpenRouter(facts);
    }
}

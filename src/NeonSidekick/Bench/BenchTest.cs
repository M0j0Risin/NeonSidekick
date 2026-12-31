using Microsoft.Extensions.AI;
using NeonSidekick.Files;

namespace NeonSidekick.Bench;

/// <summary>
/// A <c>/bench</c> test's group (2026-09-28): the argument that runs every test in it, and the order they run in.
/// <see cref="WindowCapacity"/> (2026-11-27, the user's call) is the saturation test's alone and has no group word: it only checks
/// the server takes a prompt filling the whole window, and "(Long Context)" made it read like the graded retrieval tests.
/// </summary>
public enum BenchCategory
{
    Reasoning,
    StructuredOutput,
    LongContext,
    WindowCapacity,
}

/// <summary>What a test's run came to: the answer met its criteria, did not, could not be asked (the transport's error), or was not asked at all.</summary>
public enum BenchVerdict
{
    Pass,
    Fail,
    Error,

    /// <summary>Not sent: the structured-output tests over the Anthropic API, which takes no <c>response_format</c> (2026-09-28).</summary>
    Skipped,
}

/// <summary>
/// What a test is built from beyond its own constants (2026-09-28): the connected model's context window, which sizes the
/// long-context tests' haystack (<see cref="ContextBudget"/>); null while unknown, and the haystack is then
/// <see cref="ContextBudget.FallbackUnits"/>. The sampling is the profile's, as the chat's is (the user's call), so it is
/// not here.
/// </summary>
public sealed record BenchContext(int? ContextWindowTokens)
{
    /// <summary>
    /// The run's own word for <see cref="Opening"/> (2026-12-28); null leaves the prompts as they are written (the tests that pin them).
    /// </summary>
    public string? Unique { get; init; }

    /// <summary>A fresh <see cref="Unique"/>: eight characters.</summary>
    public static string NewUnique() => Guid.NewGuid().ToString("N")[..8];

    /// <summary>
    /// The first line of a long prompt's haystack, its own for each run and <paramref name="test"/> (2026-12-28): the long prompts were the same text
    /// every run, so from the second run on the server answered them from its prompt cache and the input speed read far too high. One per test, not per
    /// run: <c>multihop</c> starts as <c>needle</c> does. The same within a run, since <see cref="After"/> builds the prompt again to count it.
    /// </summary>
    public string Opening(string test) => Unique is null ? "" : "Document " + Unique + "-" + test + ".\n";

    /// <summary>The needle's depth in the one-needle haystack: the middle, as LLMTester fixes it.</summary>
    public const double NeedleDepth = 0.5;

    /// <summary>The haystack the retrieval tests build: half the window at most (<see cref="ContextBudget.UnitsFor"/>), else the fallback.</summary>
    public int HaystackUnits => ContextWindowTokens is { } window ? ContextBudget.UnitsFor(window) : ContextBudget.FallbackUnits;

    /// <summary>The saturation test's haystack: the whole window less the answer and the frame (<see cref="ContextBudget.SaturationUnits"/>), else the fallback.</summary>
    public int SaturationUnits => ContextWindowTokens is { } window ? ContextBudget.SaturationUnits(window, TokensPerUnit) : ContextBudget.FallbackUnits;

    /// <summary>
    /// A filler paragraph's cost on this server, measured (2026-12-24): by its tokenizer before the run, else from a reply's own prompt count
    /// (<see cref="After"/>, <see cref="BenchRunner"/>'s short request); null until then, and the saturation test is sized by the guess.
    /// </summary>
    public double? TokensPerUnit { get; private set; }

    /// <summary>
    /// Whether a prompt count of this server's gives the cost (2026-12-24): not on Claude Code, which adds its own prompt to every request (a saved run
    /// there reads 86 a paragraph), nor once a retrieval test's reply came with no count.
    /// </summary>
    public bool Measurable { get; private set; } = true;

    /// <summary>No cost is to be had here: the guess stands and nothing more is asked.</summary>
    public void NotMeasurable() => Measurable = false;

    /// <summary>The cost found, <paramref name="from"/> naming where for the log. Replaces an earlier one: only a refusal's own count comes after one.</summary>
    public void Measured(double tokensPerUnit, string from)
    {
        TokensPerUnit = tokensPerUnit;
        Diagnostics.DiagnosticLog.Debug(BenchText.LogCategory, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{tokensPerUnit:0.0} tokens a filler paragraph, from {from}."));
    }

    /// <summary>
    /// Learns the cost from a finished retrieval test's own prompt count (2026-12-24): <c>/bench all</c> runs both before the saturation test, so it
    /// asks nothing extra. Never over a cost already found.
    /// </summary>
    public void After(BenchResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (!Measurable || TokensPerUnit is not null || result.Verdict is not (BenchVerdict.Pass or BenchVerdict.Fail)
            || BenchCatalog.Find(result.Test) is not { Category: BenchCategory.LongContext } test)
        {
            return;
        }

        if (result.PromptTokens is > 0 and { } counted)
        {
            Measured(ContextBudget.CostFrom(test.BuildRequest(this), HaystackUnits, counted), test.Id + "'s prompt count");
        }
        else
        {
            NotMeasurable();
        }
    }
}

/// <summary>The one request a test sends: its messages (a system message first when it has one) and the <c>response_format</c> it asks for, if any.</summary>
public sealed record BenchRequest(IReadOnlyList<ChatMessage> Messages, ChatResponseFormat? Format = null);

/// <summary>A judge's verdict on an answer and the one line that says why.</summary>
public readonly record struct BenchJudgement(BenchVerdict Verdict, string Reason)
{
    public static BenchJudgement Pass(string reason) => new(BenchVerdict.Pass, reason);

    public static BenchJudgement Fail(string reason) => new(BenchVerdict.Fail, reason);
}

/// <summary>
/// One <c>/bench</c> test (2026-09-28, the user's ask: LLMTester's nine tests run against the connected model), ported from
/// LLMTester's <c>LlmTest</c> with its prompts and judges as they are there — the two copies may drift, the user's call.
/// Pure: <see cref="BuildRequest"/> and <see cref="Judge"/> touch nothing, so each is tested without a client;
/// <see cref="BenchRunner"/> sends the request and times it.
/// </summary>
public abstract class BenchTest
{
    /// <summary>The short word <c>/bench</c> takes (<c>needle</c>, <c>mind</c>…), lower case.</summary>
    public abstract string Id { get; }

    /// <summary>The test's name without its group: <c>Needle in a Haystack</c>, as the run's table shows it under its group's heading (2026-11-27).</summary>
    public abstract string Title { get; }

    /// <summary>The name LLMTester shows, its group in brackets: <c>Needle in a Haystack (Long Context)</c>, for the listing.</summary>
    public string Name => Title + " (" + BenchText.GroupName(Category) + ")";

    public abstract BenchCategory Category { get; }

    /// <summary>What a passing answer looks like, for the listing.</summary>
    public abstract string Expected { get; }

    /// <summary>One line on what the test checks.</summary>
    public abstract string Description { get; }

    /// <summary>Whether the test needs the server to honour <c>response_format</c>: the structured-output ones.</summary>
    public bool NeedsResponseFormat => Category == BenchCategory.StructuredOutput;

    /// <summary>Whether the test's prompt is sized to the context window: the long-context tests and the saturation one, so a run says what they were sized to.</summary>
    public bool SizedToWindow => Category is BenchCategory.LongContext or BenchCategory.WindowCapacity;

    public abstract BenchRequest BuildRequest(BenchContext context);

    /// <summary>The verdict on <paramref name="answer"/>, the reply's text with any thinking already filtered out.</summary>
    public abstract BenchJudgement Judge(string answer, BenchContext context);

    /// <summary>
    /// The result's reason once the server's usage is known (2026-11-27): the judgement's own by default. <paramref name="promptTokens"/>
    /// is the server's prompt count, null (or 0) when it reported none; the saturation test says the real count it took.
    /// </summary>
    public virtual string Reason(BenchJudgement judgement, long? promptTokens, BenchContext context) => judgement.Reason;

    /// <summary>The first <paramref name="max"/> characters of <paramref name="text"/>, an ellipsis after a cut: what a failing judge quotes.</summary>
    protected static string Truncate(string text, int max) => text.Length <= max ? text : TextCut.Safe(text, max) + "…";

    protected static ChatMessage System(string text) => new(ChatRole.System, text);

    protected static ChatMessage User(string text) => new(ChatRole.User, text);
}

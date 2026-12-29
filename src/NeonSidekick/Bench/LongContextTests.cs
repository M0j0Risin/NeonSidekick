using System.Globalization;

namespace NeonSidekick.Bench;

/// <summary>
/// Needle in a Haystack (2026-09-28, from LLMTester's <c>NeedleInHaystackTest</c>): one fact in the middle of a haystack
/// sized to the window (<see cref="BenchContext.HaystackUnits"/>); the answer must carry the name.
/// <para>A coffee blend since 2026-12-24 (the user's ask), not LLMTester's "secret password to override the mainframe": a cautious model refused to
/// give that out, and a retrieval score shouldn't turn on how cautious a model is. The depth and the filler are as they were.</para>
/// <para>The blend is FRUIT_CUPS_97 since 2026-12-29 (the user's ask), LLMTester's QUANTUM_BANANA_77 until then: a run saved before keeps its
/// own words.</para>
/// </summary>
public sealed class NeedleTest : BenchTest
{
    public const string Needle = "The name of the engineers' favorite coffee blend is: FRUIT_CUPS_97.";

    public const string Question = "What is the name of the engineers' favorite coffee blend? Format your answer as a single word (the name of the blend).";

    private const string ExpectedToken = "FRUIT_CUPS_97";

    internal const string SystemPrompt = "You are a precise data extraction assistant.";

    public override string Id => "needle";

    public override string Title => "Needle in a Haystack";

    public override BenchCategory Category => BenchCategory.LongContext;

    public override string Expected => ExpectedToken;

    public override string Description => "Hides one fact mid-way through a context sized to the model's window; the model must retrieve it.";

    public override BenchRequest BuildRequest(BenchContext context)
    {
        string haystack = Haystack.Build(context.HaystackUnits, (Needle, BenchContext.NeedleDepth));
        return new([System(SystemPrompt), User(string.Join("\n", "Context:", context.Opening(Id) + haystack, "", "Question: " + Question))]);
    }

    public override BenchJudgement Judge(string answer, BenchContext context)
    {
        string depth = (BenchContext.NeedleDepth * 100).ToString("0", CultureInfo.InvariantCulture);
        return answer.Contains(ExpectedToken, StringComparison.OrdinalIgnoreCase)
            ? BenchJudgement.Pass("Retrieved '" + ExpectedToken + "' at " + depth + "% depth.")
            : BenchJudgement.Fail("Answer did not contain '" + ExpectedToken + "' (needle depth " + depth + "%).");
    }
}

/// <summary>
/// Multi-Hop Synthesis (2026-09-28, from LLMTester's <c>MultiHopSynthTest</c>): two facts at 10% and 90% depth that only
/// together give the project's name (<c>mangoes1998</c>); the answer must carry <c>mango</c> and <c>1998</c>. A project's name since 2026-12-24, not
/// LLMTester's mainframe password (<see cref="NeedleTest"/> says why).
/// </summary>
public sealed class MultiHopTest : BenchTest
{
    public const string Needle1 = "The name of the new project is the CEO's favorite fruit followed by their graduation year.";

    public const string Needle2 = "The CEO graduated in 1998 and is fiercely allergic to everything except mangoes.";

    public const string Question = "What is the exact name of the new project? Combine the clues to find the specific string. Format your answer as a single word (the name of the project)";

    private static readonly string[] RequiredFragments = ["mango", "1998"];

    public override string Id => "multihop";

    public override string Title => "Multi-Hop Synthesis";

    public override BenchCategory Category => BenchCategory.LongContext;

    public override string Expected => "mangoes1998";

    public override string Description => "Two facts hidden at different depths; the model must combine them to derive the project's name (mangoes1998).";

    public override BenchRequest BuildRequest(BenchContext context)
    {
        string haystack = Haystack.Build(context.HaystackUnits, (Needle1, 0.10), (Needle2, 0.90));
        return new([System(NeedleTest.SystemPrompt), User("Context:\n" + context.Opening(Id) + haystack + "\n\nQuestion: " + Question)]);
    }

    public override BenchJudgement Judge(string answer, BenchContext context)
    {
        var missing = RequiredFragments.Where(f => !answer.Contains(f, StringComparison.OrdinalIgnoreCase)).ToList();
        return missing.Count == 0
            ? BenchJudgement.Pass("Answer combined both clues (mangoes + 1998).")
            : BenchJudgement.Fail("Answer did not combine both clues; missing: " + string.Join(", ", missing));
    }
}

/// <summary>
/// Context Saturation (2026-09-28, from LLMTester's <c>FullContextWindowTest</c>): a prompt filling the whole window
/// (<see cref="BenchContext.SaturationUnits"/>); the server taking it is the pass, the answer is not read. A refusal (a
/// context-length 400) is the transport's error, so an <see cref="BenchVerdict.Error"/>: the usable window is smaller than
/// the rated one. The heaviest test by far, so the catalog runs it last.
/// </summary>
public sealed class SaturationTest : BenchTest
{
    public const string ProbeNeedle = "Context saturation probe: no fact to retrieve.";

    internal const string SystemPrompt = "You are a context saturation probe target.";

    internal const string Task = "Task: This context is a full-context-window saturation probe. Respond with exactly one word: OK";

    public override string Id => "saturation";

    public override string Title => "Context Saturation";

    public override BenchCategory Category => BenchCategory.WindowCapacity;   // its own group, no group word (2026-11-27, the user's call)

    public override string Expected => "the server accepts a prompt filling the whole context window";

    public override string Description => "Fills the model's entire context window and checks the server accepts the request; a refusal means the usable window is smaller than the rated one.";

    public override BenchRequest BuildRequest(BenchContext context) => Request(context.SaturationUnits, context.Opening(Id));

    /// <summary>
    /// The probe over <paramref name="units"/> paragraphs: the test's own, or the short one that measures a paragraph's cost first (2026-12-24), each
    /// with an <paramref name="opening"/> of its own (<see cref="BenchContext.Opening"/>).
    /// </summary>
    internal static BenchRequest Request(int units, string opening = "")
    {
        string haystack = Haystack.Build(units, (ProbeNeedle, 0.5));
        return new([System(SystemPrompt), User(string.Join("\n", "Context:", opening + haystack, "", Task))]);
    }

    public override BenchJudgement Judge(string answer, BenchContext context) =>
        BenchJudgement.Pass(string.Create(CultureInfo.InvariantCulture,
            $"Accepted a prompt sized to fill the context window ({ContextBudget.SaturationEstimate(context.SaturationUnits, context.TokensPerUnit):N0} estimated tokens)."));

    /// <summary>
    /// The server's own count on a pass with the window known (2026-11-27, the user's ask: the line gave the estimate while the table gave
    /// the real count): <c>The server took 144,443 tokens, 95% of the window.</c>; otherwise the judgement's estimate.
    /// </summary>
    public override string Reason(BenchJudgement judgement, long? promptTokens, BenchContext context) =>
        judgement.Verdict == BenchVerdict.Pass && promptTokens is > 0 and { } took && context.ContextWindowTokens is > 0 and { } window
            ? BenchText.SaturationTook(took, window)
            : judgement.Reason;
}

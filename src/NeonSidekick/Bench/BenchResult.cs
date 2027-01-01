namespace NeonSidekick.Bench;

/// <summary>
/// One test's outcome (2026-09-28): the verdict and its reason, the answer as it came, the request's wall time and the
/// usage the server reported. Also the saved shape in <c>tests.json</c> (<see cref="BenchHistory"/>), hence the plain
/// settable properties.
/// </summary>
public sealed class BenchResult
{
    /// <summary>The test's id (<see cref="BenchTest.Id"/>).</summary>
    public string Test { get; set; } = "";

    public BenchVerdict Verdict { get; set; }

    public string Reason { get; set; } = "";

    /// <summary>The reply's text, thinking filtered out; empty for an error or a skip.</summary>
    public string Answer { get; set; } = "";

    /// <summary>From the request sent to the stream's end, in seconds; 0 for a skip.</summary>
    public double Seconds { get; set; }

    public long? PromptTokens { get; set; }

    public long? CompletionTokens { get; set; }

    public long? ReasoningTokens { get; set; }

    /// <summary>Whether <see cref="ReasoningTokens"/> is the app's characters guess, not a count (2026-09-29; an answered <c>/tokenize</c> count is not marked since 2026-12-07).</summary>
    public bool ReasoningEstimated { get; set; }

    /// <summary>Completion tokens per second of streaming (<see cref="Llm.TokenUsage.TokensPerSecond"/>): the decode speed, not LLMTester's end-to-end rate.</summary>
    public double? TokensPerSecond { get; set; }
}

/// <summary>One <c>/bench</c> run as <c>tests.json</c> keeps it (2026-09-28): when, against what, and each test's result in the run's order.</summary>
public sealed class BenchRun
{
    public DateTimeOffset At { get; set; }

    /// <summary>The model id as the server reported it.</summary>
    public string Model { get; set; } = "";

    /// <summary>The endpoint's base URL.</summary>
    public string Server { get; set; } = "";

    /// <summary>The context window the long-context tests were sized to; null when it was unknown.</summary>
    public int? ContextWindow { get; set; }

    /// <summary>
    /// The reasoning the requests went out with (2026-09-28, the user's ask): a level's name (<c>none</c> … <c>xhigh</c>),
    /// <see cref="BenchText.ReasoningDefault"/> when none was sent; null in a run saved before the field was.
    /// </summary>
    public string? Reasoning { get; set; }

    /// <summary>
    /// The sampling the requests went out with (2026-09-28, the user's ask): <c>temperature 0.6 · top_k 20 · seed=7</c>
    /// (<see cref="BenchText.SamplingWords"/>), empty for the server's defaults; null in a run saved before the field was.
    /// </summary>
    public string? Sampling { get; set; }

    /// <summary>
    /// The word each of the five saved levels led to on the model (2026-12-28, <c>/bench missing</c>: <see cref="Llm.ReasoningChoices.ByLevel"/>), so the
    /// next checklist knows a model's levels without loading it; null when they weren't known, and in a run saved before the field was.
    /// </summary>
    public List<string>? Levels { get; set; }

    /// <summary>
    /// The Docker container's id when the model ran in one (2026-12-28, <c>/bench missing</c>): the same id serves the same model, a container made again
    /// has another. Null for any other server, and for a run <c>/bench missing</c> neither made nor judged.
    /// </summary>
    public string? ContainerId { get; set; }

    /// <summary>
    /// <see cref="ContainerId"/>'s levels where another server made the run (2026-12-30, the review's #7): written over <see cref="Levels"/>, they became
    /// that server's own. Null when the container made the run itself, and in a run noted before the field was.
    /// </summary>
    public List<string>? ContainerLevels { get; set; }

    /// <summary>True when ESC stopped the run: <see cref="Results"/> holds the tests that finished.</summary>
    public bool Cancelled { get; set; }

    public List<BenchResult> Results { get; set; } = new();

    /// <summary>
    /// The run's level as the model has it (2027-01-01, the user's ask: <c>/bench missing</c> saved Gemma's thinking as <c>medium</c> and a plain <c>/bench</c> as
    /// <c>xhigh</c>, one setting in two rows): <see cref="Reasoning"/> through <see cref="Levels"/>, so both are <c>on</c>. What is shown, grouped and
    /// compared; never saved, as <see cref="Passed"/>. A run with no levels known keeps its own word.
    /// </summary>
    public string? Level => BenchText.LevelWord(Reasoning, Llm.ReasoningChoices.FromByLevel(Levels));

    /// <summary>How many results passed.</summary>
    public int Passed => Results.Count(r => r.Verdict == BenchVerdict.Pass);

    /// <summary>How many results were graded or failed to be asked — every result but a skip.</summary>
    public int Counted => Results.Count(r => r.Verdict != BenchVerdict.Skipped);
}

/// <summary>The file: the runs, oldest first.</summary>
public sealed class BenchHistoryFile
{
    public List<BenchRun> Runs { get; set; } = new();
}

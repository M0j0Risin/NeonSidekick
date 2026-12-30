using NeonSidekick.Llm;

namespace NeonSidekick.Bench;

/// <summary>Where a <c>/bench missing</c> model runs (2026-12-28).</summary>
public enum BenchTargetKind
{
    Embedded,
    Docker,
    Saved,
}

/// <summary>
/// One local model <c>/bench missing</c> found (2026-12-28): where it runs, the URL and id a connect names it by, the name its row shows, and its levels, null
/// when they are read once it loads.
/// </summary>
/// <param name="Kind">The embedded server, a Docker container or a saved server.</param>
/// <param name="Group">The heading its row stands under: <c>Embedded</c>, <c>Docker containers</c>, or the saved server's own name.</param>
/// <param name="Url">The base URL, a sentinel for the first two.</param>
/// <param name="Model">The model id its runs are saved under; empty for a container whose model isn't known before it runs.</param>
/// <param name="Name">The name its row shows.</param>
/// <param name="Levels">The levels it offers; null: read when it loads.</param>
public sealed record BenchTarget(BenchTargetKind Kind, string Group, Uri Url, string Model, string Name, ReasoningChoices? Levels)
{
    /// <summary>The levels with no full run, in the picker's order; empty while <see cref="Levels"/> aren't known.</summary>
    public IReadOnlyList<ReasoningRow> Missing { get; init; } = [];

    /// <summary>The container's id, for a <see cref="BenchTargetKind.Docker"/> one.</summary>
    public string? ContainerId { get; init; }

    /// <summary>Whether the container was running when it was found: the batch then didn't start it.</summary>
    public bool Active { get; init; }

    /// <summary>LM Studio's entry, when its own API lists the model.</summary>
    public LmStudioModel? LmStudio { get; init; }

    /// <summary>Why its row isn't ticked (a server off the local network may be a paid one); null for a ticked one.</summary>
    public string? NotTicked { get; init; }
}

/// <summary>What <c>/bench missing</c> found: the models with a level to run, how many need nothing, and what is to be said over the list.</summary>
public sealed record BenchMissingList(IReadOnlyList<BenchTarget> Targets, int Complete, IReadOnlyList<string> Notes)
{
    /// <summary>The targets ticked at the start, and all the page and headless run.</summary>
    public IReadOnlyList<BenchTarget> Ticked => [.. Targets.Where(t => t.NotTicked is null)];
}

/// <summary>
/// What asking a model at each level told (2026-12-30, the review's #18 and #19): its <paramref name="Levels"/>; or, with null, that nothing could be told, and all
/// five are tried; or <paramref name="Refused"/>, why the server refused every one, so there is nothing to run.
/// </summary>
public sealed record MeasuredReasoning(ReasoningChoices? Levels, string? Refused = null);

/// <summary>
/// What <c>/bench missing</c> counts (2026-12-28, the user's ask: <c>/bench all</c> in one batch on every local model, at every level it offers, that has no
/// full run saved). Pure: what a full run is, which level a saved run covers, and a model's missing ones.
/// </summary>
public static class BenchMissing
{
    /// <summary>
    /// Whether <paramref name="run"/> is a full one: not canceled, a result for every test (a skip counts), with an error in it at least one graded
    /// (2026-12-30, the review's #11: errors and skips alone passed for one), and not from a hosted API or Claude Code, whose model of the same name is another.
    /// </summary>
    public static bool IsFull(BenchRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var ran = run.Results.Select(r => r.Test).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return !run.Cancelled && BenchCatalog.All.All(t => ran.Contains(t.Id))
            && (run.Results.All(r => r.Verdict != BenchVerdict.Error) || run.Results.Any(r => r.Verdict is BenchVerdict.Pass or BenchVerdict.Fail))
            && !ApiKeys.IsHostedApi(run.Server) && !Claude.ClaudeCliEndpoint.IsClaudeCli(run.Server);
    }

    /// <summary>
    /// The levels of <paramref name="levels"/> no full run of a model named in <paramref name="names"/> (ignoring case, as the Bench grid is) covers. A run
    /// covers the row its level leads to, so Gemma's <c>medium</c> covers <c>on</c>; one with no level, or <c>default</c>, covers nothing.
    /// </summary>
    public static IReadOnlyList<ReasoningRow> Of(IReadOnlyList<BenchRun> runs, IReadOnlyCollection<string> names, ReasoningChoices levels)
    {
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(levels);
        var covered = runs.Where(r => names.Contains(r.Model, StringComparer.OrdinalIgnoreCase) && ReasoningLevel.TryParse(r.Reasoning, out _) && IsFull(r))
            .Select(r => levels.InForce(r.Reasoning).Word).ToHashSet(StringComparer.Ordinal);
        return [.. levels.Rows.Where(row => !covered.Contains(row.Word))];
    }

    /// <summary>The newest saved word on a container's model and levels: a run made in, or judged for, the very same container; null for none.</summary>
    public static (string Model, ReasoningChoices Levels)? OfContainer(IReadOnlyList<BenchRun> runs, string containerId)
    {
        ArgumentNullException.ThrowIfNull(runs);
        for (int i = runs.Count - 1; i >= 0; i--)
        {
            if (runs[i].ContainerId == containerId && ReasoningChoices.FromByLevel(runs[i].ContainerLevels ?? runs[i].Levels) is { } levels)
            {
                return (runs[i].Model, levels);
            }
        }

        return null;
    }

    /// <summary>
    /// The levels the newest run of one of <paramref name="names"/> on <paramref name="server"/> kept; null for none. A run noted for a container before
    /// 2026-12-30 holds the container's in their place, so it is asked last (the review's #7).
    /// </summary>
    public static ReasoningChoices? SavedLevels(IReadOnlyList<BenchRun> runs, IReadOnlyCollection<string> names, Uri server)
    {
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(server);
        var kept = runs.Reverse().Where(r => names.Contains(r.Model, StringComparer.OrdinalIgnoreCase) && ApiKeys.SameServer(r.Server, server.AbsoluteUri)
            && ReasoningChoices.FromByLevel(r.Levels) is not null).ToList();
        return ReasoningChoices.FromByLevel((kept.Find(r => !NotedTheOldWay(r)) ?? kept.FirstOrDefault())?.Levels);
    }

    private static bool NotedTheOldWay(BenchRun run) => run.ContainerId is not null && run.ContainerLevels is null && !Docker.DockerEndpoint.IsDocker(run.Server);

    /// <summary>
    /// The levels a model showed when each was asked the same short question (<paramref name="answers"/>, in <see cref="ReasoningLevel.Levels"/>' order:
    /// the prompt's tokens and the reply, null for a level the server refused). A refused level isn't offered; levels with the same tokens and the same
    /// reply are one, named by the first that thinks. Tokens alone won't do: a template may only swap a word. A reply <c>Cut</c> at the cap is like no other
    /// (2026-12-30, the review's #3): thinking that only began the same isn't the same level, and one level too many costs a run where one too few never
    /// runs. Null when every one was refused.
    /// </summary>
    public static ReasoningChoices? Measured(IReadOnlyList<(long? Tokens, string Reply, bool Cut)?> answers)
    {
        ArgumentNullException.ThrowIfNull(answers);
        var words = new string?[ReasoningLevel.Levels.Length];
        for (int i = 0; i < words.Length; i++)
        {
            if (answers[i] is not { } answer)
            {
                continue;
            }

            int same = answer.Cut ? -1 : Enumerable.Range(0, i).FirstOrDefault(j => answers[j] is { } earlier && earlier == answer, -1);
            words[i] = same >= 0 ? words[same] : ReasoningLevel.Levels[i];
        }

        if (words.All(w => w is null))
        {
            return null;
        }

        // Every thinking level alike and none apart: on or off.
        if (words[0] == ReasoningLevel.Levels[0] && words.Skip(1).All(w => w is not null) && words.Skip(1).Distinct().Count() == 1 && words[1] != words[0])
        {
            return ReasoningChoices.OnOff;
        }

        for (int i = 0; i < words.Length; i++)
        {
            // A refused level leads to the nearest one that isn't, the higher first.
            words[i] ??= Enumerable.Range(0, words.Length).Where(j => answers[j] is not null).OrderBy(j => Math.Abs(j - i)).ThenByDescending(j => j).Select(j => words[j]).First();
        }

        return ReasoningChoices.FromByLevel(words!);
    }

    /// <summary>The order a batch runs in: what is in use first, so nothing loads twice, then the embedded models, the containers, the saved servers. Pure.</summary>
    public static IReadOnlyList<BenchTarget> Order(IEnumerable<BenchTarget> targets, Uri? inUse, string? model)
    {
        ArgumentNullException.ThrowIfNull(targets);
        bool First(BenchTarget t) => t.Kind != BenchTargetKind.Saved && inUse is not null && t.Url == inUse
            && (t.Kind == BenchTargetKind.Docker || string.Equals(t.Model, model, StringComparison.OrdinalIgnoreCase));
        return [.. targets.OrderBy(t => First(t) ? 0 : 1).ThenBy(t => t.Kind)];
    }
}

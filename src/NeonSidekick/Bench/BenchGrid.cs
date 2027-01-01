using NeonSidekick.Llm;

namespace NeonSidekick.Bench;

/// <summary>
/// One row of the Bench tab's grid (2026-11-27, the user's call): a model at one reasoning level, each test's latest verdict among that
/// model's runs at that level (a skip never replacing one), and that level's newest run's time. <see cref="Reasoning"/> is <see cref="BenchRun.Level"/>
/// (2027-01-01; the saved word until then); null is the runs saved before the level was.
/// </summary>
public sealed record BenchGridRow(string Model, string? Reasoning, IReadOnlyDictionary<string, (BenchResult Result, DateTimeOffset At)> Latest, DateTimeOffset LastRun)
{
    /// <summary>Passes over the tests with a verdict.</summary>
    public int Passed => Latest.Values.Count(v => v.Result.Verdict == BenchVerdict.Pass);

    /// <summary>The tests with a verdict.</summary>
    public int Counted => Latest.Count;
}

/// <summary>
/// The grid's rows from one read of the saved runs (2026-11-27), so the tab doesn't read the file a row at a time: one row per model and
/// level, a model's rows together. Models match ignoring case, as the server reported them; levels as the model has them (<see cref="BenchRun.Level"/>), ignoring case. Since 2026-12-29
/// (the user's ask: by the newest run, the order until then, looked random) the models go A to Z and a model's levels from least thinking to most.
/// </summary>
public static class BenchGrid
{
    /// <summary>
    /// Whether <paramref name="run"/> is one of the grid row of <paramref name="model"/> at <paramref name="level"/> (2026-11-28, Item #8 of
    /// the /usage cleanup, review 2, pass 3): the model and <c>Level ?? ""</c>, both ignoring case, the keys <see cref="Rows"/> groups by
    /// (<see cref="LevelKey"/>), so a row's delete removes exactly the runs that make it up.
    /// </summary>
    public static bool SameRow(BenchRun run, string model, string? level)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(model);
        return run.Model.Equals(model, StringComparison.OrdinalIgnoreCase) && LevelKey(run.Level).Equals(LevelKey(level), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A row's level key: the level's word, or empty for a run saved before the level was (shown <c>—</c>).</summary>
    private static string LevelKey(string? level) => level ?? "";

    /// <summary>
    /// Where a level key goes among its model's rows (2026-12-29): from least thinking to most, <c>minimal</c> after none and <c>on</c> beside medium, the
    /// level it saves (2027-01-01), then
    /// <see cref="BenchText.ReasoningDefault"/> (the server chose), a word that is neither (a file edited by hand), and last a run saved without one.
    /// </summary>
    private static int LevelRank(string level)
    {
        string[] order = ["none", ReasoningChoices.Minimal, "low", "medium", "high", "xhigh"];
        int known = order.Length;
        string word = level.Equals(ReasoningChoices.On, StringComparison.OrdinalIgnoreCase) ? "medium" : level;
        return Array.FindIndex(order, o => o.Equals(word, StringComparison.OrdinalIgnoreCase)) is var at and >= 0 ? at
            : level.Equals(BenchText.ReasoningDefault, StringComparison.OrdinalIgnoreCase) ? known
            : level.Length > 0 ? known + 1
            : known + 2;
    }

    public static IReadOnlyList<BenchGridRow> Rows(IReadOnlyList<BenchRun> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);
        var rows = new List<BenchGridRow>();
        foreach (var model in runs.GroupBy(r => r.Model, StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            foreach (var level in model.GroupBy(r => LevelKey(r.Level), StringComparer.OrdinalIgnoreCase)
                .OrderBy(g => LevelRank(g.Key)).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
            {
                var newest = level.MaxBy(r => r.At)!;
                rows.Add(new BenchGridRow(newest.Model, newest.Level, BenchHistory.LatestOf(level.OrderBy(r => r.At)), newest.At));
            }
        }

        return rows;
    }

    /// <summary>
    /// What a run ran, for the recent runs (2026-11-27): <c>all</c>, a group's word, or its test ids; read from its results, since a run saves
    /// no command words. A canceled run always lists the ids it finished, then <c>(canceled)</c>: a group word would name a command nobody typed.
    /// </summary>
    public static string WhatRan(BenchRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var ids = run.Results.Select(r => r.Test).ToList();
        string list = string.Join(", ", ids);
        if (run.Cancelled)
        {
            return list + " " + BenchText.CanceledMark;
        }

        bool Same(IEnumerable<BenchTest> tests) => tests.Select(t => t.Id).ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(ids) && ids.Count == tests.Count();
        if (Same(BenchCatalog.All))
        {
            return BenchCatalog.AllWord;
        }

        foreach (var (word, category) in BenchCatalog.CategoryWords)
        {
            if (Same(BenchCatalog.All.Where(t => t.Category == category)))
            {
                return word;
            }
        }

        // A run from before saturation stood alone as Window Capacity (2026-11-27, the last-3 review's #40): its long group held it.
        if (Same(BenchCatalog.All.Where(t => t.Category is BenchCategory.LongContext or BenchCategory.WindowCapacity)))
        {
            return BenchCatalog.CategoryWords.First(c => c.Category == BenchCategory.LongContext).Word;
        }

        return list;
    }
}

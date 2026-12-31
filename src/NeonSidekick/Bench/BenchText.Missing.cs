using System.Globalization;
using System.Text;

namespace NeonSidekick.Bench;

/// <summary>The words of <c>/bench missing</c> (2026-12-28): its checklist, its question, a batch's steps and its closing table.</summary>
public static partial class BenchText
{
    /// <summary>The word: every test on each local model and level with no full run. Pinned.</summary>
    public const string MissingWord = "missing";

    /// <summary>Its note in the completion and the run picker.</summary>
    public const string MissingNote = "every test on each local model and level with no full run";

    /// <summary>Whether <paramref name="args"/> is <see cref="MissingWord"/> alone, in any case.</summary>
    public static bool IsMissingWord(string args) => string.Equals((args ?? "").Trim(), MissingWord, StringComparison.OrdinalIgnoreCase);

    /// <summary>The containers' heading.</summary>
    public const string MissingDockerGroup = "Docker containers";

    /// <summary>The checklist's title.</summary>
    public const string MissingTitle = "📊 Usage › Bench › Missing";

    public const string MissingStartRow = "▷ Start";

    /// <summary>The checklist's hint.</summary>
    public const string MissingKeys = "Enter / Space = start or on/off · Alt + a all · n none · " + UI.MenuFilter.TypeAndBackKeys;

    /// <summary>The checklist's lines under its rows.</summary>
    public const string MissingFooter = "Every test on each ticked model, one model loaded at a time. This can take hours.\nYour own model is loaded again at the end.";

    /// <summary>A row's levels when nobody knows them yet.</summary>
    public const string MissingLevelsLater = "levels read when it loads";

    /// <summary>Why a server off the local network isn't ticked.</summary>
    public const string MissingNotLocal = "not on the local network, so it may be a paid service";

    public const string MissingNothingTicked = "Tick a model first.";

    /// <summary>Said in place of the checklist when every local model has every level.</summary>
    public const string MissingNone = "Every local model has a full run at each of its levels.";

    /// <summary>Said when there is no local model at all.</summary>
    public const string MissingNoModels = "No local model to run: install an embedded one with /catalog, or add a server in Saved servers.";

    /// <summary>While the models are looked up.</summary>
    public const string MissingLooking = "looking for local models";

    public static string MissingNoDocker(string error) => "Docker isn't answering, so its containers are left out: " + error.TrimEnd('.') + ".";

    public static string MissingNoContainer(string name) => "The container " + name + " no longer exists.";

    public static string MissingNoAnswer(string server) => server + " isn't answering.";

    public static string MissingNeedsKey(string server) => server + " wants a key; add it in Saved servers.";

    /// <summary>Models LM Studio holds already: they are used as they are, and stay loaded.</summary>
    public static string MissingLeftLoaded(string server, IReadOnlyList<string> loaded) =>
        server + " has " + string.Join(", ", loaded) + " loaded, which stays loaded and takes GPU memory the other models need.";

    /// <summary>A row's levels: the missing ones' words, or <see cref="MissingLevelsLater"/>; its reason first when it isn't ticked.</summary>
    public static string MissingLevels(BenchTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        string levels = target.Levels is null ? MissingLevelsLater : string.Join(", ", target.Missing.Select(r => r.Word));
        return target.NotTicked is { } why ? levels + LevelSeparator + why : levels;
    }

    /// <summary>
    /// The count over the list, of the <paramref name="ticked"/> models: <c>14 runs on 5 models, and 2 more models whose levels are read when they load. 3 models
    /// have every level.</c>
    /// </summary>
    public static string MissingCount(IReadOnlyCollection<BenchTarget> ticked, int complete)
    {
        ArgumentNullException.ThrowIfNull(ticked);
        int known = ticked.Count(t => t.Levels is not null);
        int later = ticked.Count - known;
        int runs = ticked.Sum(t => t.Missing.Count);
        string text = known == 0 && later == 0 ? "Nothing ticked."
            : known == 0 ? Models(later) + (later == 1 ? " whose levels are read when it loads." : " whose levels are read when they load.")
            : Counted(runs, "run") + " on " + Models(known) + (later == 0 ? "."
                : ", and " + later.ToString(CultureInfo.InvariantCulture) + (later == 1 ? " more model whose levels are read when it loads." : " more models whose levels are read when they load."));
        return complete == 0 ? text : text + " " + Models(complete) + (complete == 1 ? " has every level." : " have every level.");
    }

    private static string Models(int count) => Counted(count, "model");

    private static string Counted(int count, string word) => count.ToString("N0", CultureInfo.InvariantCulture) + " " + word + (count == 1 ? "" : "s");

    /// <summary>The yes/no where the checklist can't show: the page, and a console without panes.</summary>
    public static string MissingQuestion(BenchMissingList list)
    {
        ArgumentNullException.ThrowIfNull(list);
        return "Run every test on each? " + MissingCount(list.Ticked, list.Complete) + " One model loads at a time, and it can take hours.";
    }

    /// <summary>A server's models left out of a run nobody ticks, a line per server.</summary>
    public static IReadOnlyList<string> MissingLeftOut(BenchMissingList list)
    {
        ArgumentNullException.ThrowIfNull(list);
        return [.. list.Targets.Where(t => t.NotTicked is not null).GroupBy(t => (t.Group, t.NotTicked)).Select(g => g.Key.Group + " is left out: " + g.Key.NotTicked + ".")];
    }

    /// <summary>Headless's line per model: <c>Embedded › gemma-4-31b-q5: none, on</c>.</summary>
    public static string MissingLine(BenchTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return target.Group + " › " + target.Name + ": " + MissingLevels(target);
    }

    public static string MissingLoading(string name) => "loading " + name;

    /// <summary>The next level of a model that is loaded already.</summary>
    public static string MissingSwitching(string name, string level) => "setting " + name + " to " + level;

    public static string MissingUnloading(string name) => "unloading " + name;

    public static string MissingMeasuring(string name) => "finding the reasoning levels of " + name;

    /// <summary>What the batch runs now: <c>3 of 12 · gemma-4-31b-q5 · none</c>, a <c>+</c> while a later model's levels aren't known.</summary>
    public static string MissingAt(int run, int total, bool more, string name, string level) =>
        string.Create(CultureInfo.InvariantCulture, $"{run} of {Math.Max(run, total)}{(more ? "+" : "")}") + LevelSeparator + name + LevelSeparator + level;

    public static string MissingComplete(string name) => name + " has a full run at each of its levels.";

    public static string MissingNotLoaded(string name, string? why) => name + " didn't load, so it is skipped" + (string.IsNullOrWhiteSpace(why) ? "." : ": " + why.TrimEnd('.') + ".");

    /// <summary>The saved runs couldn't be read between two models (2026-12-30, the review's #12): what is missing can't be told, so the model is left out.</summary>
    public static string MissingUnread(string name, string? reason) => name + " is skipped. " + RunsUnread(reason);

    /// <summary>A model whose server refused the short question at every level (2026-12-30, the review's #19): each of its runs would be all errors.</summary>
    public static string MissingRefused(string name, string why) => name + " refuses every request, so it is skipped: " + why.TrimEnd('.') + ".";

    /// <summary>The step before an exit (2026-12-30): the batch's model let go, the containers that ran before started again.</summary>
    public const string MissingEnding = "letting the last model go";

    /// <summary>The step that connects again to a server that stopped answering under a run (2026-12-30).</summary>
    public static string MissingAgain(string server) => "connecting again to " + server;

    /// <summary>The containers the batch had stopped, started again at its end (2026-12-30).</summary>
    public static string MissingStartedAgain(IReadOnlyList<string> names) =>
        "Started again, since " + (names.Count == 1 ? "it" : "they") + " ran before: " + string.Join(", ", names) + ".";

    public static string MissingGone(string name, string server) => server + " stopped answering, so the rest of " + name + " is skipped.";

    /// <summary>What LM Studio wouldn't let go, named at the batch's end (2026-12-30, the last-15 review's #37): it holds GPU memory nobody asked it to.</summary>
    public static string MissingStillLoaded(string server, string instance) => server + " didn't unload " + instance + "; unload it there to free its memory.";

    /// <summary>The line after Esc.</summary>
    public const string MissingStopped = "Stopped. What finished is saved; /bench missing goes on from there.";

    /// <summary>A run's one line at its end: <c>8/9 passed in 1m 48s</c>.</summary>
    public static string MissingScore(BenchRun run) => ResultSummary(run).Replace("**", "", StringComparison.Ordinal) + ".";

    /// <summary>The batch's table, markdown: a row per run, then what was skipped.</summary>
    public static string MissingSummary(IReadOnlyList<BenchRun> runs, IReadOnlyList<string> skipped)
    {
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(skipped);
        var md = new StringBuilder();
        if (runs.Count > 0)
        {
            md.Append("| Model | Level | Score | in t/s | out t/s | Time |\n|---|---|---:|---:|---:|---:|\n");
            foreach (var run in runs)
            {
                var (input, output) = GridSpeeds(run.Results);
                string level = Llm.ReasoningChoices.FromByLevel(run.Levels)?.InForce(run.Reasoning).Word ?? run.Reasoning ?? NoFigure;
                md.Append("| ").Append(run.Model).Append(" | ").Append(level)
                    .Append(" | ").Append(string.Create(CultureInfo.InvariantCulture, $"{run.Passed}/{run.Counted}")).Append(run.Cancelled ? " " + CanceledMark : "")
                    .Append(" | ").Append(input ?? NoFigure).Append(" | ").Append(output ?? NoFigure)
                    .Append(" | ").Append(Elapsed(run.Results.Sum(r => r.Seconds))).Append(" |\n");
            }
        }

        if (skipped.Count > 0)
        {
            md.Append(runs.Count > 0 ? "\n" : "").Append("**Skipped**\n\n");
            foreach (string line in skipped)
            {
                md.Append("- ").Append(line).Append('\n');
            }
        }

        return md.ToString().TrimEnd('\n');
    }
}

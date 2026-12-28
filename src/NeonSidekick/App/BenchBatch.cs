using NeonSidekick.Bench;
using NeonSidekick.Diagnostics;
using NeonSidekick.Docker;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Llm;
using NeonSidekick.Settings;

namespace NeonSidekick.App;

/// <summary>Where a <see cref="BenchBatch"/> runs (2026-12-28): the screen, or headless.</summary>
internal interface IBenchBatchHost
{
    /// <summary>The effective settings as they stand now: an edit made while the batch runs lands at its next level.</summary>
    AppSettingsData Settings { get; }

    /// <summary>One step under a spinner saying <paramref name="label"/>, which the step may change.</summary>
    Task StepAsync(string label, Func<Action<string>, Task> step);

    /// <summary>Between two steps: the level that runs now (its row's word, null between models), and what a load left to say (the VRAM fit, stopped containers, the log).</summary>
    Task BetweenAsync(string? level);

    void Notice(string text);

    void Error(string text);

    /// <summary>A run's heading, before its first test.</summary>
    void Heading(BenchRun run, IReadOnlyList<BenchTest> tests, BenchContext context);

    /// <summary>One finished test.</summary>
    void Result(BenchResult result, IReadOnlyList<BenchTest> tests);

    /// <summary>A run's end: its score, and whether it was saved.</summary>
    void Ended(BenchRun run, bool saved);
}

/// <summary>
/// <c>/bench missing</c>'s run (2026-12-28, the user's ask), for the screen and headless alike: every test on each model given, at each level with no full run
/// saved, one model loaded at a time and all of its levels before the next. It connects the session with a copy of the settings, so nothing in the profile
/// changes; the host connects the user's own model again at the end (<see cref="LeaveAsync"/> first).
/// <para>The variable's key and a typed context window belong to the server and model in use, so the copy leaves them out for every other. A run is saved as it
/// ends, so Esc keeps what finished and the next <c>/bench missing</c> goes on from there.</para>
/// </summary>
internal sealed class BenchBatch(LlmSession session, BenchHistory history, TimeProvider time, IBenchBatchHost host)
{
    private readonly string? _modelBefore = session.ShownModelId;
    private int _done;
    private int _total;
    private bool _more;
    private string? _container;
    private bool _embedded;

    /// <summary>The runs that ended, in order; a canceled one too when it has results.</summary>
    public List<BenchRun> Runs { get; } = [];

    /// <summary>What was left out, a sentence each.</summary>
    public List<string> Skipped { get; } = [];

    /// <summary>Whether Esc, a stop or the kill switch ended it.</summary>
    public bool Stopped { get; private set; }

    /// <summary>Runs <paramref name="targets"/> in order; never throws for <paramref name="cancellationToken"/>, <see cref="Stopped"/> says it.</summary>
    public async Task RunAsync(IReadOnlyList<BenchTarget> targets, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(targets);
        _total = targets.Sum(t => t.Missing.Count);
        try
        {
            for (int i = 0; i < targets.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _more = targets.Skip(i + 1).Any(t => t.Levels is null);
                await RunModelAsync(targets[i], cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Stopped = true;
        }

        await host.BetweenAsync(null).ConfigureAwait(false);
    }

    /// <summary>
    /// Lets the last model it started go, unless it is <paramref name="saved"/>'s own (<see cref="LlmSession.LeaveAsync"/>), so a connect that leaves the
    /// GPU alone doesn't leave a model on it nobody picked.
    /// </summary>
    public async Task LeaveAsync(AppSettingsData saved, bool always, Action<string>? phase, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(saved);
        string? container = _container is { } name && (always || DockerEndpoint.ContainerOf(saved.LlmUrl) != name) ? name : null;
        bool embedded = _embedded && (always || !EmbeddedEndpoint.IsEmbedded(saved.LlmUrl));
        if (container is not null || embedded || always)
        {
            await session.LeaveAsync(saved, container, embedded, phase, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task RunModelAsync(BenchTarget target, CancellationToken cancellationToken)
    {
        string level = target.Missing.Count > 0 ? target.Missing[0].Saves : host.Settings.LlmReasoning;
        string id = target.Model;
        string? loaded = null;
        var entry = target.LmStudio;
        int planned = target.Missing.Count;
        try
        {
            if (!await ConnectAsync(target, id, level, cancellationToken).ConfigureAwait(false))
            {
                return;
            }

            if (entry is not null)
            {
                // The connect came first: it is what frees the GPU. Loaded by now is used as it is, and left alone.
                string key = ApiKeys.For(CopyFor(target, id, level), target.Url);
                entry = (await session.LmStudio.ModelsAsync(target.Url, key, cancellationToken).ConfigureAwait(false))?.FirstOrDefault(m => m.Key == target.Model) ?? entry;
                if (entry.Instances.Count == 0)
                {
                    string? problem = null;
                    try
                    {
                        await host.StepAsync(BenchText.MissingLoading(target.Name), async _ => (loaded, problem) = await session.LmStudio.LoadAsync(target.Url, key, target.Model, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
                    }
                    finally
                    {
                        if (loaded is null && cancellationToken.IsCancellationRequested)
                        {
                            // Stopped before the load answered: an instance that is there now is the batch's, unloaded below. One LM Studio lists only later stays.
                            loaded = (await session.LmStudio.ModelsAsync(target.Url, key, CancellationToken.None).ConfigureAwait(false))?.FirstOrDefault(m => m.Key == target.Model)?.Instances.FirstOrDefault();
                        }
                    }

                    cancellationToken.ThrowIfCancellationRequested();
                    if (loaded is null)
                    {
                        Skip(BenchText.MissingNotLoaded(target.Name, problem));
                        return;
                    }
                }

                id = loaded ?? entry.Instances[0];
                if (!await ConnectAsync(target, id, level, cancellationToken).ConfigureAwait(false))   // again: the window it got
                {
                    return;
                }
            }

            string model = target.Kind == BenchTargetKind.Docker ? session.Endpoint!.ModelId : target.Model;
            var levels = await LevelsAsync(target, entry, id, level, cancellationToken).ConfigureAwait(false);
            IReadOnlyCollection<string> names = entry is null ? [model] : [model, id, .. entry.Instances];
            var missing = BenchMissing.Of(history.Runs(), names, levels);   // worked out again: a guess gone stale never reruns a level
            _total += missing.Count - planned;
            planned = 0;
            if (missing.Count == 0)
            {
                host.Notice(BenchText.MissingComplete(target.Name));
                if (target.ContainerId is { } container)
                {
                    history.NoteContainer(model, container, levels.ByLevel);
                }

                return;
            }

            for (int i = 0; i < missing.Count; i++)
            {
                if (missing[i].Saves != level || i > 0)
                {
                    level = missing[i].Saves;
                    if (!await ConnectAsync(target, id, level, cancellationToken, BenchText.MissingSwitching(target.Name, missing[i].Word)).ConfigureAwait(false))
                    {
                        _total -= missing.Count - i;
                        return;
                    }
                }

                await host.BetweenAsync(missing[i].Word).ConfigureAwait(false);
                if (!await RunLevelAsync(target, model, missing[i], levels, cancellationToken).ConfigureAwait(false))
                {
                    _total -= missing.Count - i - 1;
                    Skip(BenchText.MissingGone(target.Name, target.Group));
                    return;
                }
            }
        }
        finally
        {
            _total -= planned;
            if (loaded is not null)
            {
                // On Esc too, so under no token of the batch's: only what the batch loaded, by the instance the load answered with.
                string instance = loaded;
                await host.StepAsync(BenchText.MissingUnloading(target.Name), _ => session.LmStudio.UnloadAsync(target.Url, ApiKeys.For(CopyFor(target, id, level), target.Url), instance, CancellationToken.None)).ConfigureAwait(false);
            }
        }
    }

    // The levels once the model runs: what its server says, what a saved run kept, else measured; all five when nothing tells.
    private async Task<ReasoningChoices> LevelsAsync(BenchTarget target, LmStudioModel? entry, string id, string level, CancellationToken cancellationToken)
    {
        if ((entry?.Levels ?? session.ReasoningChoicesFor(CopyFor(target, id, level)) ?? target.Levels) is { } known)
        {
            return known;
        }

        ReasoningChoices? measured = null;
        if (target.Kind != BenchTargetKind.Embedded)
        {
            await host.StepAsync(BenchText.MissingMeasuring(target.Name), async _ => measured = await session.MeasureReasoningAsync(cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
        }

        return measured ?? ReasoningChoices.All;
    }

    // One level's run, saved as it ends; false when the server went away under it.
    private async Task<bool> RunLevelAsync(BenchTarget target, string model, ReasoningRow row, ReasoningChoices levels, CancellationToken cancellationToken)
    {
        var assistant = session.Assistant!;
        var endpoint = session.Endpoint!;
        var tests = BenchCatalog.All;
        var context = new BenchContext(session.ContextLength?.Tokens) { Unique = BenchContext.NewUnique() };
        var run = BenchRunner.NewRun(assistant, endpoint, context, time);
        run.Model = model;
        run.Levels = [.. levels.ByLevel];
        run.ContainerId = target.ContainerId;
        string at = BenchText.MissingAt(++_done, _total, _more, target.Name, row.Word);
        bool gone = false;
        try
        {
            await host.StepAsync(at + BenchText.LevelSeparator + BenchText.MeasuringLabel, _ => BenchRunner.MeasureAsync(assistant, endpoint, tests, context, cancellationToken)).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            host.Heading(run, tests, context);
            await host.StepAsync(at, async setLabel => await BenchRunner.RunAsync(
                assistant, tests, context, BenchText.NoResponseFormat(endpoint), time,
                (index, count, test) => setLabel(at + BenchText.LevelSeparator + BenchText.Label(index, count, test)),
                result =>
                {
                    run.Results.Add(result);
                    host.Result(result, tests);
                },
                cancellationToken, session.AnswersAsync).ConfigureAwait(false)).ConfigureAwait(false);
            gone = run.Results.Count < tests.Count;
            run.Cancelled = gone;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            run.Cancelled = true;
        }

        if (run.Results.Count > 0)
        {
            Runs.Add(run);
            host.Ended(run, history.Append(run));
        }

        DiagnosticLog.Info(BenchText.LogCategory, $"/bench {BenchText.MissingWord}: {run.Passed}/{run.Counted} passed on {run.Model} at {row.Word}{(run.Cancelled ? ", canceled" : "")}.");
        cancellationToken.ThrowIfCancellationRequested();
        return !gone;
    }

    // One connect, straight through the session: the screen's own would save a container's model in the profile.
    private async Task<bool> ConnectAsync(BenchTarget target, string id, string level, CancellationToken cancellationToken, string? label = null)
    {
        var settings = CopyFor(target, id, level);
        // What it starts is its to let go; a container that ran already, before any of its own, isn't.
        bool ranBefore = target.Active && _container is null && Runs.Count == 0 && !_embedded;
        await host.BetweenAsync(null).ConfigureAwait(false);
        try
        {
            await host.StepAsync(label ?? BenchText.MissingLoading(target.Name), setLabel => session.ConnectAsync(settings, setLabel, cancellationToken)).ConfigureAwait(false);
        }
        finally
        {
            switch (target.Kind)
            {
                case BenchTargetKind.Docker when !ranBefore:
                    (_container, _embedded) = (target.Name, false);
                    break;
                case BenchTargetKind.Embedded:
                    (_container, _embedded) = (null, true);
                    break;
            }

            await host.BetweenAsync(null).ConfigureAwait(false);
        }

        cancellationToken.ThrowIfCancellationRequested();
        bool up = session is { Assistant: not null, Endpoint: { } endpoint } && endpoint.Source != LlmEndpointProbe.NotAnsweringSource && !endpoint.NeedsKey
            && (target.Kind == BenchTargetKind.Saved || endpoint.LiveUrl is not null);
        if (!up)
        {
            Skip(BenchText.MissingNotLoaded(target.Name, target.Kind == BenchTargetKind.Saved ? BenchText.MissingNoAnswer(target.Group).TrimEnd('.') : null));
        }

        return up;
    }

    private void Skip(string why)
    {
        Skipped.Add(why);
        host.Error(why);
    }

    /// <summary>The settings one connect goes by: the profile's as they stand, on this model and level, one local model and one container at a time.</summary>
    internal AppSettingsData CopyFor(BenchTarget target, string id, string level)
    {
        var live = host.Settings;
        var copy = AppSettings.Copy(live);
        bool own = ApiKeys.InUse(live, target.Url) || (target.Kind == BenchTargetKind.Embedded && EmbeddedEndpoint.IsEmbedded(live.LlmUrl));
        string? model = string.IsNullOrWhiteSpace(live.LlmModel) ? _modelBefore : live.LlmModel.Trim();
        bool ownModel = own && (target.Kind == BenchTargetKind.Docker || target.LmStudio?.Is(model ?? "") == true || string.Equals(model, target.Model, StringComparison.OrdinalIgnoreCase));
        copy.LlmUrl = target.Url.AbsoluteUri;
        copy.LlmModel = id;
        copy.LlmReasoning = level;
        copy.LlmOneLocalModel = true;
        copy.DockerServerOneAtATime = true;
        if (!own)
        {
            copy.LlmApiKey = "";   // NEONSIDEKICK_LLM_API_KEY is the server in use's own
        }

        if (!ownModel)
        {
            copy.LlmContextLength = 0;   // typed for the profile's own model: every other prompt fits the window its server reports
        }

        return copy;
    }
}

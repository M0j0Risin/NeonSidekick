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
/// changes; the host connects the user's own model again at the end (<see cref="LeaveAsync"/> first, <see cref="StartAgainAsync"/> after), or, with nothing
/// connected again, calls <see cref="ExitAsync"/>.
/// <para>The variable's key and a typed context window belong to the server and model in use, so the copy leaves them out for every other. A run is saved as it
/// ends, so Esc keeps what finished and the next <c>/bench missing</c> goes on from there.</para>
/// </summary>
internal sealed class BenchBatch(LlmSession session, BenchHistory history, TimeProvider time, IBenchBatchHost host)
{
    // How often in a row one run connects again to a server or a model that stopped answering (2026-12-30; 4 in all until later that day, the last-15 review's
    // #36, which ended a good run for tests that each failed on their own). A graded result starts the count again.
    private const int Reconnects = 8;

    private readonly string? _modelBefore = session.ShownModelId;
    private readonly Action<IReadOnlyCollection<string>, IReadOnlyCollection<string>> _containersAsBefore = session.MarkContainers();

    // What LM Studio may still hold of the batch's (2026-12-30): a load that never answered with an instance (the review's #20), and an instance it didn't
    // unload (the last-15 review's #37), which is looked for by its own id alone.
    private readonly List<(BenchTarget Target, string Key, string? Instance)> _owed = [];

    // The chosen containers that held memory as the batch began: the user's, never the batch's to let go, and started again after it.
    private IReadOnlyList<DockerContainer> _ranBefore = [];
    private string? _ownContainer;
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
            _ranBefore = await session.ActiveContainersAsync(host.Settings, cancellationToken).ConfigureAwait(false);
            for (int i = 0; i < targets.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _more = targets.Skip(i + 1).Any(t => t.Levels is null);
                await UnloadOwedAsync().ConfigureAwait(false);
                await RunModelAsync(targets[i], cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Stopped = true;
        }

        await UnloadOwedAsync().ConfigureAwait(false);
        foreach (var (target, _, instance) in _owed)
        {
            if (instance is not null)
            {
                host.Error(BenchText.MissingStillLoaded(target.Group, instance));
            }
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

        (_container, _embedded) = (null, false);
    }

    /// <summary>Whether <see cref="StartOwnAsync"/> has a container to start.</summary>
    public bool HasOwn(AppSettingsData saved) => LlmSession.ContainerAt(saved, _ranBefore) is not null;

    /// <summary>
    /// The container that is <paramref name="saved"/>'s own server by its typed address, started and waited for (2026-12-30, the review's #1): the batch
    /// stopped it, and the reconnect that follows would find nobody there. It stops no other. Nothing when no container that ran before is that server.
    /// </summary>
    public async Task StartOwnAsync(AppSettingsData saved, Action<string>? phase, CancellationToken cancellationToken)
    {
        if (LlmSession.ContainerAt(saved, _ranBefore) is not { } own)
        {
            return;
        }

        var beside = AppSettings.Copy(saved);
        beside.DockerServerOneAtATime = false;
        _ownContainer = own;
        var result = await session.DockerServers!.SwitchToAsync(own, beside, freed: true, phase, cancellationToken).ConfigureAwait(false);
        if (!result.Ok)
        {
            DiagnosticLog.Warn(BenchText.LogCategory, result.Error!);
        }
    }

    /// <summary>
    /// The containers that ran before the batch, started again once the profile's own model is connected (2026-12-30, the user's call on the review's #25);
    /// no model is waited for. Not when that connect would have stopped them, nor after the kill switch (<paramref name="killed"/>). With
    /// <paramref name="exiting"/> no connect was made, so only <c>Docker containers stop on exit</c> keeps them stopped. A container unticked meanwhile
    /// stays as it is. The session's list of its own containers is then what it was.
    /// </summary>
    public async Task StartAgainAsync(AppSettingsData saved, bool exiting, bool killed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(saved);
        var again = new HashSet<string>(StringComparer.Ordinal);
        if (_ownContainer is not null)
        {
            again.Add(_ownContainer);
        }

        try
        {
            string[] names = [.. _ranBefore.Select(c => c.Name).Where(name => DockerEndpoint.Offers(saved, name))];
            if (names.Length > 0 && (exiting ? !saved.DockerServerStopOnExit : !killed && session.LeavesContainers(saved)))
            {
                var result = await session.DockerServers!.StartAsync(names, saved, cancellationToken).ConfigureAwait(false);
                again.UnionWith(result.Running);
                if (result.Started.Count > 0)
                {
                    host.Notice(BenchText.MissingStartedAgain(result.Started));
                }

                foreach (string error in result.Errors)
                {
                    DiagnosticLog.Warn(BenchText.LogCategory, error);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            DiagnosticLog.Warn(BenchText.LogCategory, "The containers that ran before weren't all started again: it took too long.");
        }
        finally
        {
            _containersAsBefore([.. _ranBefore.Select(c => c.Name)], again);
        }
    }

    /// <summary>
    /// The end with nothing connected again (2026-12-30, the review's #10): headless Ctrl+C, a queued <c>/exit</c>, the app closing. The batch's model goes,
    /// then the containers that ran before come back, each step under a deadline of its own, since the app's token may be the one that ended it. Once.
    /// </summary>
    public async Task ExitAsync(AppSettingsData saved, Action<string>? phase)
    {
        if (Exited)
        {
            return;
        }

        Exited = true;
        using (var stops = new CancellationTokenSource(DockerServerHost.ExitBudget(saved)))
        {
            try
            {
                await LeaveAsync(saved, always: true, phase, stops.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stops.IsCancellationRequested)
            {
                DiagnosticLog.Warn(BenchText.LogCategory, "The model the batch had loaded may still be running: its stop took too long.");
            }
        }

        using var starts = new CancellationTokenSource(DockerServerHost.ExitBudget(saved));
        await StartAgainAsync(saved, exiting: true, killed: false, starts.Token).ConfigureAwait(false);
    }

    /// <summary>Whether <see cref="ExitAsync"/> ran.</summary>
    public bool Exited { get; private set; }

    // Every instance of an owed load that LM Studio lists by now, unloaded; one it lists only later is looked for again. An instance it wouldn't let go is
    // tried again, by its id alone, until it isn't listed. Under no token of the batch's.
    private async Task UnloadOwedAsync()
    {
        foreach (var owed in _owed.ToList())
        {
            var (target, key, instance) = owed;
            if (await session.LmStudio.ModelsAsync(target.Url, key, CancellationToken.None).ConfigureAwait(false) is not { } models)
            {
                continue;   // it doesn't say what it holds
            }

            var there = models.FirstOrDefault(m => m.Key == target.Model)?.Instances ?? [];
            if (instance is null ? there.Count > 0 : !there.Contains(instance, StringComparer.Ordinal))
            {
                _owed.Remove(owed);
            }

            foreach (string id in there.Where(id => instance is null || id == instance))
            {
                _owed.Remove((target, key, id));
                await UnloadAsync(target, key, id).ConfigureAwait(false);
            }
        }
    }

    // One instance of the batch's own let go; owed when LM Studio wouldn't.
    private async Task UnloadAsync(BenchTarget target, string key, string instance)
    {
        bool done = false;
        await host.StepAsync(BenchText.MissingUnloading(target.Name), async _ => done = await session.LmStudio.UnloadAsync(target.Url, key, instance, CancellationToken.None).ConfigureAwait(false)).ConfigureAwait(false);
        if (!done)
        {
            _owed.Add((target, key, instance));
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
                    bool refused = false;
                    _owed.Add((target, key, null));   // nothing of it was loaded before this, so what turns up is the batch's
                    try
                    {
                        await host.StepAsync(BenchText.MissingLoading(target.Name), async _ => (loaded, problem, refused) = await session.LmStudio.LoadAsync(target.Url, key, target.Model, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
                    }
                    finally
                    {
                        if (loaded is not null || refused)   // refused: one that turns up later is the user's own load (2026-12-30, the last-15 review's #4)
                        {
                            _owed.Remove((target, key, null));
                        }
                        else
                        {
                            await UnloadOwedAsync().ConfigureAwait(false);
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
            if (await LevelsAsync(target, entry, id, level, cancellationToken).ConfigureAwait(false) is not var (levels, told))
            {
                return;
            }

            IReadOnlyCollection<string> names = entry is null ? [model] : [model, id, .. entry.Instances];
            if (!history.TryRuns(out var saved, out string? unread))
            {
                Skip(BenchText.MissingUnread(target.Name, unread));   // every level would look missing
                return;
            }

            var missing = BenchMissing.Of(saved, names, levels);   // worked out again: a guess gone stale never reruns a level
            _total += missing.Count - planned;
            planned = 0;
            if (missing.Count == 0)
            {
                host.Notice(BenchText.MissingComplete(target.Name));
                if (told && target.ContainerId is { } container)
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
                if (!await RunLevelAsync(target, id, model, missing[i], told ? levels : null, cancellationToken).ConfigureAwait(false))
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
                await UnloadAsync(target, ApiKeys.For(CopyFor(target, id, level), target.Url), loaded).ConfigureAwait(false);
            }
        }
    }

    // The levels once the model runs: what its server says, what a saved run kept, else measured; all five when nothing tells, and then Told is false: a run
    // that kept them made one busy answer the last word on the model (2026-12-30, the last-15 review's #38). An embedded model's are what the app knows. Null
    // (said) when the server refused the question at each of them.
    private async Task<(ReasoningChoices Levels, bool Told)?> LevelsAsync(BenchTarget target, LmStudioModel? entry, string id, string level, CancellationToken cancellationToken)
    {
        var copy = CopyFor(target, id, level);
        if (entry?.Levels is null && session.ReasoningChoicesFor(copy) is { } said)
        {
            return (said, true);
        }

        if (target.Kind == BenchTargetKind.Embedded)
        {
            return (target.Levels ?? ReasoningChoices.All, true);
        }

        if ((entry?.Levels ?? target.Levels) is { } known)
        {
            session.UseLevels(copy, session.Endpoint!, known);   // its requests too, not the rows alone
            return (known, true);
        }

        MeasuredReasoning? measured = null;
        await host.StepAsync(BenchText.MissingMeasuring(target.Name), async _ => measured = await session.MeasureReasoningAsync(copy, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (measured?.Refused is { } why)
        {
            Skip(BenchText.MissingRefused(target.Name, why));
            return null;
        }

        return measured?.Levels is { } found ? (found, true) : (ReasoningChoices.All, false);
    }

    // One level's run, saved as it ends; false when the server or its model went away under it. One that comes back is connected to again and the run goes on
    // from the test it was lost on (2026-12-30, the review's #21); a second loss on the same test is that test's error, since it is what takes the server down.
    private async Task<bool> RunLevelAsync(BenchTarget target, string id, string model, ReasoningRow row, ReasoningChoices? levels, CancellationToken cancellationToken)
    {
        var tests = BenchCatalog.All;
        var context = new BenchContext(session.ContextLength?.Tokens) { Unique = BenchContext.NewUnique() };
        var run = BenchRunner.NewRun(session.Assistant!, session.Endpoint!, context, time);
        run.Model = model;
        run.Levels = levels is null ? null : [.. levels.ByLevel];
        run.ContainerId = target.ContainerId;
        string at = BenchText.MissingAt(++_done, _total, _more, target.Name, row.Word);
        bool gone = false;
        int reconnects = 0;
        try
        {
            await host.StepAsync(at + BenchText.LevelSeparator + BenchText.MeasuringLabel, _ => BenchRunner.MeasureAsync(session.Assistant!, session.Endpoint!, tests, context, cancellationToken)).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            host.Heading(run, tests, context);
            int from = 0, lostBefore = -1;
            for (; ; reconnects++)
            {
                (int At, BenchResult Error)? lost = null;
                await host.StepAsync(at, async setLabel => await BenchRunner.RunAsync(
                    session.Assistant!, tests, context, BenchText.NoResponseFormat(session.Endpoint!), time,
                    (index, count, test) => setLabel(at + BenchText.LevelSeparator + BenchText.Label(index, count, test)),
                    Done, cancellationToken, token => StillAnswersAsync(target, id, token), from, (index, error) => lost = (index, error)).ConfigureAwait(false)).ConfigureAwait(false);
                if (lost is not { } loss)
                {
                    break;
                }

                gone = reconnects == Reconnects || !await ConnectAgainAsync(target, id, row, cancellationToken).ConfigureAwait(false);
                if (gone)
                {
                    break;
                }

                from = loss.At;
                if (lostBefore == loss.At)
                {
                    Done(loss.Error);
                    from++;
                }

                lostBefore = loss.At;
            }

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

        void Done(BenchResult result)
        {
            if (result.Verdict is BenchVerdict.Pass or BenchVerdict.Fail)
            {
                reconnects = 0;
            }

            run.Results.Add(result);
            host.Result(result, tests);
        }
    }

    // The same model and level again after its server stopped answering; false, unsaid, when it isn't back. It may be back without the
    // model, and then every later test would be an error.
    private async Task<bool> ConnectAgainAsync(BenchTarget target, string id, ReasoningRow row, CancellationToken cancellationToken)
    {
        if (!await ConnectAsync(target, id, row.Saves, cancellationToken, BenchText.MissingAgain(target.Group), quiet: true).ConfigureAwait(false))
        {
            return false;
        }

        if (!await StillAnswersAsync(target, id, cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            return false;
        }

        await host.BetweenAsync(row.Word).ConfigureAwait(false);   // the connect cleared the level the bars show
        return true;
    }

    // Whether the model itself still answers after an error (2026-12-30, the last-15 review's #1 and #39), not only its server: LM Studio and a router in front
    // of llama.cpp go on listing a model whose process died, and every later test was then an error in a run that counted as full. LM Studio is asked first
    // whether the instance is still loaded: a question to one that isn't would load it again.
    private async Task<bool> StillAnswersAsync(BenchTarget target, string id, CancellationToken cancellationToken)
    {
        if (!await session.AnswersAsync(cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        if (target.LmStudio is not null)
        {
            string key = ApiKeys.For(CopyFor(target, id, host.Settings.LlmReasoning), target.Url);
            var there = (await session.LmStudio.ModelsAsync(target.Url, key, cancellationToken).ConfigureAwait(false))?.FirstOrDefault(m => m.Key == target.Model);
            if (there?.Instances.Contains(id, StringComparer.Ordinal) != true)
            {
                return false;
            }
        }

        return await session.RepliesAsync(cancellationToken).ConfigureAwait(false);
    }

    // One connect, straight through the session: the screen's own would save a container's model in the profile.
    private async Task<bool> ConnectAsync(BenchTarget target, string id, string level, CancellationToken cancellationToken, string? label = null, bool quiet = false)
    {
        var settings = CopyFor(target, id, level);
        // What it starts is its to let go; a container that ran before the batch is the user's.
        bool ranBefore = _ranBefore.Any(c => string.Equals(c.Name, target.Name, StringComparison.Ordinal));
        await host.BetweenAsync(null).ConfigureAwait(false);
        try
        {
            await host.StepAsync(label ?? BenchText.MissingLoading(target.Name), setLabel => session.ConnectAsync(settings, setLabel, cancellationToken)).ConfigureAwait(false);
        }
        finally
        {
            switch (target.Kind)
            {
                case BenchTargetKind.Docker:
                    (_container, _embedded) = (ranBefore ? null : target.Name, false);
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
        if (!up && !quiet)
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

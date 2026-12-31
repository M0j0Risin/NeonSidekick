using Microsoft.Extensions.AI;
using NeonSidekick.Bench;
using NeonSidekick.Diagnostics;
using NeonSidekick.Docker;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Llm;
using NeonSidekick.Settings;

namespace NeonSidekick.App;

/// <summary>
/// What <c>/bench missing</c> asks of the session (2026-12-28, the user's ask): the local models and their levels before anything loads, a loaded model's
/// levels measured where its server can't say, and the batch's last model let go.
/// </summary>
internal sealed partial class LlmSession
{
    private readonly LmStudio? _lmStudio;

    /// <summary>LM Studio's own API; over the context probe's transport unless the app hands one in, whose loads have no 100-second limit.</summary>
    public LmStudio LmStudio
    {
        get => _lmStudio ?? new LmStudio(_contextProbe.Http);
        init => _lmStudio = value;
    }

    /// <summary>
    /// The local models with a level no full run in <paramref name="runs"/> covers (<see cref="BenchMissing"/>): the installed embedded models, the chosen
    /// containers and the saved servers' models. Nothing loads and nothing starts: a model whose levels nobody knows yet is listed with none, to be judged
    /// once it runs. Never Claude Code or a hosted API.
    /// </summary>
    public async Task<BenchMissingList> FindBenchMissingAsync(AppSettingsData effective, IReadOnlyList<BenchRun> runs, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(effective);
        ArgumentNullException.ThrowIfNull(runs);
        var found = new List<BenchTarget>();
        var notes = new List<string>();
        if (_embedded is { } embedded && EmbeddedEndpoint.Offered && effective.EmbeddedLlmServer)
        {
            // IsInstalled alone: an outdated copy is listed by /server too, and starts only once it is updated.
            foreach (var model in embedded.Catalog.Where(m => embedded.State(m).IsInstalled))
            {
                var levels = embedded.ReasoningLevels?.Get(model)?.Choices()
                    ?? (embedded.ReasoningLevels?.Loaded(model) == true ? ReasoningChoices.All : BenchMissing.SavedLevels(runs, [model.Id], EmbeddedEndpoint.BaseUrl));
                found.Add(Judged(new BenchTarget(BenchTargetKind.Embedded, EmbeddedEndpoint.ServerName, EmbeddedEndpoint.BaseUrl, model.Id, model.Id, levels), runs, [model.Id]));
            }
        }

        DockerServerList? docker = null;
        if (DockerOffered(effective))
        {
            docker = await _docker!.ListAsync(effective, cancellationToken).ConfigureAwait(false);
            if (docker.Error is { } error)
            {
                notes.Add(BenchText.MissingNoDocker(error));
            }

            foreach (string gone in docker.Missing)
            {
                notes.Add(BenchText.MissingNoContainer(gone));
            }

            foreach (var container in docker.Error is null ? docker.Chosen : [])
            {
                var known = BenchMissing.OfContainer(runs, container.Id);
                found.Add(Judged(new BenchTarget(BenchTargetKind.Docker, BenchText.MissingDockerGroup, DockerEndpoint.BaseUrl(container.Name), known?.Model ?? "", container.Name, known?.Levels)
                {
                    ContainerId = container.Id,
                    Active = DockerServerHost.Active(container),
                }, runs, known is { } model ? [model.Model] : []));
            }
        }

        await FindSavedServersAsync(effective, runs, docker, found, notes, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return new BenchMissingList([.. found.Where(t => t.Levels is null || t.Missing.Count > 0)], found.Count(t => t.Levels is not null && t.Missing.Count == 0), notes);
    }

    private static BenchTarget Judged(BenchTarget target, IReadOnlyList<BenchRun> runs, IReadOnlyCollection<string> names) =>
        target.Levels is { } levels ? target with { Missing = BenchMissing.Of(runs, names, levels) } : target;

    // Each saved server asked at once, its models in the list's order; one that is a running container's port is that container's row.
    private async Task FindSavedServersAsync(AppSettingsData effective, IReadOnlyList<BenchRun> runs, DockerServerList? docker, List<BenchTarget> found, List<string> notes, CancellationToken cancellationToken)
    {
        var urls = (effective.LlmServers ?? []).Where(e => !SelfHostedServers.IsDockerEntry(e)).Select(e => SelfHostedServers.TryNormalize(e.Url)).OfType<Uri>()
            .Where(SelfHostedServers.IsSelfHosted).DistinctBy(u => u.IsLoopback ? "loopback:" + u.Port + u.AbsolutePath.TrimEnd('/') : u.AbsoluteUri.TrimEnd('/')).ToList();
        var asked = await Task.WhenAll(urls.Select(url => ProbeServerAsync(url, effective, cancellationToken))).ConfigureAwait(false);
        IReadOnlyList<LlmServer> servers = docker is { Error: null } ? WithoutDockerPorts(asked, docker) : asked;
        foreach (var server in servers)
        {
            string key = ApiKeys.For(effective, server.BaseUrl);
            string? notTicked = Web.LanPolicy.SpelledLan(server.BaseUrl.Host) ? null : BenchText.MissingNotLocal;
            if (!server.Result.Exists || server.Result.NeedsKey)
            {
                notes.Add(server.Result.NeedsKey ? BenchText.MissingNeedsKey(server.Name) : BenchText.MissingNoAnswer(server.Name));
                continue;
            }

            var own = LmStudio.MayBe(server.Result) ? await LmStudio.ModelsAsync(server.BaseUrl, key, cancellationToken).ConfigureAwait(false) : null;
            string group = own is not null && server.Result.OwnedBy is null && SelfHostedServers.Find(effective.LlmServers, server.BaseUrl)?.Name is not { Length: > 0 }
                ? LlmServer.OwnerNames[LmStudio.Owner] : server.Name;   // an empty list names nobody, on a port that isn't its usual one
            if (own is not null)
            {
                foreach (var model in own)
                {
                    IReadOnlyCollection<string> names = [model.Key, .. model.Instances];
                    found.Add(Judged(new BenchTarget(BenchTargetKind.Saved, group, server.BaseUrl, model.Key, model.Key, model.Levels ?? BenchMissing.SavedLevels(runs, names, server.BaseUrl))
                    {
                        LmStudio = model,
                        NotTicked = notTicked,
                    }, runs, names));
                }

                if (own.SelectMany(m => m.Instances).ToList() is { Count: > 0 } loaded)
                {
                    notes.Add(BenchText.MissingLeftLoaded(group, loaded));
                }

                continue;
            }

            foreach (string id in server.Result.ModelIds)
            {
                var named = AppSettings.Copy(effective);
                named.LlmModel = id;
                await AskReasoningAsync(named, server, cancellationToken).ConfigureAwait(false);
                found.Add(Judged(new BenchTarget(BenchTargetKind.Saved, group, server.BaseUrl, id, id, LevelsOf(server.BaseUrl, id) ?? BenchMissing.SavedLevels(runs, [id], server.BaseUrl))
                {
                    NotTicked = notTicked,
                }, runs, [id]));
            }
        }
    }

    /// <summary>Whether the connected server still lists its models: what tells a lost server from a request it refused.</summary>
    public async Task<bool> AnswersAsync(CancellationToken cancellationToken) =>
        Endpoint is { } endpoint && (await _probe.ProbeAsync(endpoint.WireUrl, KeyFor(endpoint), cancellationToken).ConfigureAwait(false)).Exists;

    /// <summary>How long the question of <see cref="RepliesAsync"/> may take: the session's own request limit is an hour by default.</summary>
    internal static readonly TimeSpan ReplyLimit = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Whether the connected model itself answers (2026-12-30, the last-15 review's #1): one very short question over the session's client. Any reply counts,
    /// thinking alone or a cut one too; an error, or none within <see cref="ReplyLimit"/>, doesn't. A server can list a model whose process died. It names no
    /// reasoning level, so a level the server refuses is that test's error and not a lost model.
    /// </summary>
    public async Task<bool> RepliesAsync(CancellationToken cancellationToken)
    {
        if (_client is not { } client)
        {
            return false;
        }

        using var limit = new CancellationTokenSource(ReplyLimit, _time);
        using var both = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
        try
        {
            await foreach (var update in client.GetStreamingResponseAsync([new ChatMessage(ChatRole.User, ReplyQuestion)], new ChatOptions { MaxOutputTokens = 16 }, both.Token).ConfigureAwait(false))
            {
                if (update.Contents.OfType<ErrorContent>().FirstOrDefault() is { } error)
                {
                    DiagnosticLog.Debug(Category, "The model didn't answer a short question: " + error.Message);
                    return false;
                }
            }

            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            cancellationToken.ThrowIfCancellationRequested();   // a failure as Esc was pressed is the cancel, which the batch catches
            DiagnosticLog.Debug(Category, "The model didn't answer a short question: " + Llm.Assistant.Explain(ex));
            return false;
        }
    }

    /// <summary>The question that tells a model that answers from a server that only lists it.</summary>
    internal const string ReplyQuestion = "Answer with the word OK alone.";

    /// <summary>The question every level is asked when they are measured: short, with one right answer.</summary>
    private const string LevelQuestion = "What is 17 + 26? Answer with the number alone.";

    /// <summary>The reply's cap (2026-12-30, the review's #3; 64 before): a model that thinks used all of it on words that begin alike at every level.</summary>
    private const int LevelReplyCap = 1024;

    /// <summary>
    /// The connected model's levels found by asking (2026-12-28, for <c>/bench missing</c> alone): one short question at each, at temperature 0 with a
    /// reply cap, over the session's client with options of its own (<see cref="BenchMissing.Measured"/> reads the answers). Kept for the run
    /// (<see cref="UseLevels"/>), so the picker and the bars show them too.
    /// <para>A 400 or 422 is a level refused. No status, a 408, a 429 or a server error says nothing of any level, and ends it (2026-12-30, the review's #18).
    /// Any other 4xx isn't about the level either, unless every one of the five was a 4xx: then the server refuses to chat at all (#19).</para>
    /// </summary>
    public async Task<MeasuredReasoning> MeasureReasoningAsync(AppSettingsData effective, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(effective);
        if (_client is not { } client || Endpoint is not { } endpoint)
        {
            return new MeasuredReasoning(null);
        }

        var answers = new List<(long?, string, bool)?>();
        string? refusal = null;
        bool another = false;
        foreach (string level in ReasoningLevel.Levels)
        {
            ReasoningLevel.TryParse(level, out var effort);
            var options = new ChatOptions { Temperature = 0, MaxOutputTokens = LevelReplyCap, Reasoning = new ReasoningOptions { Effort = effort } };
            try
            {
                var updates = new List<ChatResponseUpdate>();
                await foreach (var update in client.GetStreamingResponseAsync([new ChatMessage(ChatRole.User, LevelQuestion)], options, cancellationToken).ConfigureAwait(false))
                {
                    updates.Add(update);
                }

                var contents = updates.SelectMany(u => u.Contents).ToList();
                answers.Add((contents.OfType<UsageContent>().LastOrDefault()?.Details.InputTokenCount,
                    string.Concat(contents.OfType<TextReasoningContent>().Select(c => c.Text)) + "\n" + string.Concat(contents.OfType<TextContent>().Select(c => c.Text)),
                    updates.Any(u => u.FinishReason == ChatFinishReason.Length)));
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                int? status = Llm.Assistant.StatusOf(ex);
                if (status is not (>= 400 and < 500) or 408 or 429)
                {
                    DiagnosticLog.Debug(Category, "The reasoning levels weren't measured: " + Llm.Assistant.Explain(ex));
                    return new MeasuredReasoning(null);
                }

                refusal = Llm.Assistant.Explain(ex);
                another |= status is not (400 or 422);
                answers.Add(null);
            }
        }

        if (answers.TrueForAll(a => a is null))
        {
            DiagnosticLog.Info(Category, "The server refused the question at every reasoning level: " + refusal);
            return new MeasuredReasoning(null, refusal);
        }

        if (another || BenchMissing.Measured(answers) is not { } found)
        {
            DiagnosticLog.Debug(Category, "The reasoning levels weren't measured: " + refusal);
            return new MeasuredReasoning(null);
        }

        UseLevels(effective, endpoint, found);
        DiagnosticLog.Info(Category, "Reasoning levels: " + found.Words + " (measured).");
        return new MeasuredReasoning(found);
    }

    /// <summary>
    /// Levels a <c>/bench missing</c> measured, or a saved run kept of an earlier one, taken for the run (2026-12-30, the review's #6): a store of their own,
    /// since each connect asks the client again and "couldn't say" stood over them from the batch's second level on. The connected client and its sampling follow.
    /// </summary>
    public void UseLevels(AppSettingsData effective, LlmEndpoint endpoint, ReasoningChoices levels)
    {
        ArgumentNullException.ThrowIfNull(effective);
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(levels);
        _levelsMeasured[SeenKey(endpoint.BaseUrl, endpoint.ModelId)] = levels;
        KeepLevels(endpoint, named: true, levels);
        if (Endpoint == endpoint && _client is { } client)
        {
            Tell(client, levels);
            ResolveSamplingAgain(effective);
        }
    }

    /// <summary>The chosen containers that hold memory now (2026-12-30), as the engine lists them; none while Docker servers are off or the engine is down.</summary>
    public async Task<IReadOnlyList<DockerContainer>> ActiveContainersAsync(AppSettingsData effective, CancellationToken cancellationToken) =>
        DockerOffered(effective) ? [.. (await _docker!.ListAsync(effective, cancellationToken).ConfigureAwait(false)).Chosen.Where(DockerServerHost.Active)] : [];

    /// <summary>
    /// Which of <paramref name="containers"/> is the server <paramref name="effective"/>'s typed address names (2026-12-30): its port, on this computer.
    /// Null for another address, a scan, a sentinel, and a container no longer offered.
    /// </summary>
    public static string? ContainerAt(AppSettingsData effective, IReadOnlyList<DockerContainer> containers)
    {
        ArgumentNullException.ThrowIfNull(effective);
        ArgumentNullException.ThrowIfNull(containers);
        if (!TypedOnThisComputer(effective))
        {
            return null;
        }

        int port = LlmEndpoint.NormalizeBaseUrl(effective.LlmUrl).Port;
        return containers.FirstOrDefault(c => DockerEndpoint.Offers(effective, c.Name) && DockerServerHost.HostPortsOf(c).Contains(port))?.Name;
    }

    /// <summary>
    /// Whether a connect under <paramref name="effective"/> leaves the chosen containers that run beside it (2026-12-30): its own is a container and they
    /// may run side by side, or <see cref="StopsBefore"/> stops none for it.
    /// </summary>
    public bool LeavesContainers(AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        return DockerEndpoint.Chosen(effective) ? !effective.DockerServerOneAtATime : !effective.LlmOneLocalModel || KeepsDocker(effective);
    }

    /// <summary>
    /// Marks which containers this run believes its own (2026-12-30, the review's #1): what a batch switches to would count as this run's, and
    /// <c>Docker containers stop on exit</c> would stop one the user had started. The action given back puts the list as it was: of the containers that ran
    /// before (its first argument) only those that were this run's already, once they run again (its second), and always the one the session uses now.
    /// </summary>
    public Action<IReadOnlyCollection<string>, IReadOnlyCollection<string>> MarkContainers()
    {
        var before = Runs;
        string? inUse = _dockerInUse;
        return (ranBefore, runAgain) =>
        {
            string? own = DockerEndpoint.ContainerOf(Endpoint?.BaseUrl);
            lock (_dockerRunsLock)
            {
                var now = Runs;
                var next = before.Where(b => b.Name != own && (runAgain.Contains(b.Name) || now.Any(r => r.Name == b.Name)))
                    .Concat(now.Where(r => r.Name == own || (!ranBefore.Contains(r.Name) && !before.Any(b => b.Name == r.Name)))).ToArray();
                Volatile.Write(ref _dockerRuns, next);
                _dockerInUse = own is not null && next.Any(r => r.Name == own) ? own : next.Any(r => r.Name == inUse) ? inUse : null;
            }
        };
    }

    /// <summary>
    /// The model a batch started, let go (2026-12-28): <paramref name="container"/> stops, or the embedded model with <paramref name="embedded"/>, and the
    /// session has no server until the next connect. A connect to a hosted API, Claude Code or another computer leaves a container running, and with
    /// <c>Model › One local model</c> off an embedded model too, which nobody had picked.
    /// </summary>
    public async Task LeaveAsync(AppSettingsData effective, string? container, bool embedded, Action<string>? phase, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(effective);
        Reconnecting();
        if (container is not null && Runs.Any(run => string.Equals(run.Name, container, StringComparison.Ordinal)))
        {
            await ClearGpuAsync(effective, embedded: false, server: null, spareNames: [], settle: false, phase, resume: null, cancellationToken, only: [container]).ConfigureAwait(false);
        }

        if (embedded && _embedded?.Running is not null)
        {
            _embedded.Stop();
        }

        EmbeddedServer = null;
        Endpoint = null;
    }
}

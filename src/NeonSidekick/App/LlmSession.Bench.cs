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

    /// <summary>The question every level is asked when they are measured: short, with one right answer.</summary>
    private const string LevelQuestion = "What is 17 + 26? Answer with the number alone.";

    /// <summary>
    /// The connected model's levels found by asking (2026-12-28, for <c>/bench missing</c> alone): one short question at each, at temperature 0 with a small
    /// reply cap, over the session's client with options of its own (<see cref="BenchMissing.Measured"/> reads the answers). Kept for the run, so the
    /// picker and the bars show them too; null when nothing could be told.
    /// </summary>
    public async Task<ReasoningChoices?> MeasureReasoningAsync(CancellationToken cancellationToken)
    {
        if (_client is not { } client || Endpoint is not { } endpoint)
        {
            return null;
        }

        var answers = new List<(long?, string)?>();
        foreach (string level in ReasoningLevel.Levels)
        {
            ReasoningLevel.TryParse(level, out var effort);
            var options = new ChatOptions { Temperature = 0, MaxOutputTokens = 64, Reasoning = new ReasoningOptions { Effort = effort } };
            try
            {
                var updates = new List<ChatResponseUpdate>();
                await foreach (var update in client.GetStreamingResponseAsync([new ChatMessage(ChatRole.User, LevelQuestion)], options, cancellationToken).ConfigureAwait(false))
                {
                    updates.Add(update);
                }

                var contents = updates.SelectMany(u => u.Contents).ToList();
                answers.Add((contents.OfType<UsageContent>().LastOrDefault()?.Details.InputTokenCount,
                    string.Concat(contents.OfType<TextReasoningContent>().Select(c => c.Text)) + "\n" + string.Concat(contents.OfType<TextContent>().Select(c => c.Text))));
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                if (Llm.Assistant.StatusOf(ex) is not (>= 400 and < 500))
                {
                    DiagnosticLog.Debug(Category, "The reasoning levels weren't measured: " + Llm.Assistant.Explain(ex));
                    return null;   // no answer says nothing of a level
                }

                answers.Add(null);
            }
        }

        if (BenchMissing.Measured(answers) is not { } found)
        {
            return null;
        }

        KeepLevels(endpoint, named: true, found);
        DiagnosticLog.Info(Category, "Reasoning levels: " + found.Words + " (measured).");
        return found;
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

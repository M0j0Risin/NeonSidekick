using System.Collections.Concurrent;
using System.Globalization;
using Microsoft.Extensions.AI;
using NeonSidekick.Claude;
using NeonSidekick.Diagnostics;
using NeonSidekick.Docker;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Llm;
using NeonSidekick.Settings;

namespace NeonSidekick.App;

/// <summary>
/// Which reasoning levels a model really has (2026-12-25, the user's ask: "an honest picker"), for the pickers, the status bar's icon, the typed level
/// and the sampling's mode. A chat client knows its own model's (<see cref="IReasoningClient"/>); this is the lookup over them for a server and model
/// that may not be connected yet: the hosted rules, the embedded models' saved facts (<see cref="EmbeddedReasoningLevels"/>), and what a llama.cpp,
/// vLLM, SGLang or Docker server said this run. Everything but the two Ask/Learn methods reads memory only.
/// </summary>
internal sealed partial class LlmSession
{
    /// <summary>What each self-run server said of a model this run (a Docker container by its URL alone, it runs one); null: asked, and it couldn't say.</summary>
    private readonly ConcurrentDictionary<string, ReasoningChoices?> _levelsSeen = new(StringComparer.Ordinal);

    /// <summary>The levels <c>/bench missing</c> found by asking (<see cref="UseLevels"/>), for the run: asked last, after the client and LM Studio.</summary>
    private readonly ConcurrentDictionary<string, ReasoningChoices> _levelsMeasured = new(StringComparer.Ordinal);

    /// <summary>The Docker id each container had at its last pick: made again under its name it can hold another model (2026-12-26, the review's #3).</summary>
    private readonly ConcurrentDictionary<string, string> _containersPicked = new(StringComparer.Ordinal);

    /// <summary>
    /// The levels of the model <paramref name="saved"/>'s settings name, with its name on them, or null when they aren't known (all five then).
    /// <paramref name="linked"/>: an advisor's or a reflection's settings, which answer on the model <see cref="LinkedModelOf"/> says, not always the
    /// one they name.
    /// </summary>
    public ReasoningChoices? ReasoningChoicesFor(AppSettingsData saved, bool linked = false)
    {
        ArgumentNullException.ThrowIfNull(saved);
        string? model = linked ? LinkedModelOf(saved) : string.IsNullOrWhiteSpace(saved.LlmModel) ? null : saved.LlmModel.Trim();
        var url = string.IsNullOrWhiteSpace(saved.LlmUrl) ? ShownBaseUrl : UrlOf(saved.LlmUrl);
        return url is not null && LevelsOf(url, model) is { } choices ? choices.Named(LevelsName(url, model)) : null;
    }

    /// <summary>The word in force for <paramref name="savedLevel"/> on the model shown (<see cref="ShownModelId"/>): the icon's, asked on every frame.</summary>
    public string ReasoningInForce(string savedLevel) =>
        ShownBaseUrl is { } url && LevelsOf(url, ShownModelId) is { } choices ? choices.InForce(savedLevel).Word : savedLevel;

    /// <summary>
    /// Whether a pick of <paramref name="model"/> can ask for the reasoning level before it loads: it was loaded once before, so its levels are known
    /// (or known not to be). Its first load asks after it instead (2026-12-25, the user's pick).
    /// </summary>
    public bool ReasoningKnown(EmbeddedModel model) => _embedded?.ReasoningLevels is not { } levels || levels.Loaded(model);

    /// <summary>
    /// <see cref="ReasoningKnown(EmbeddedModel)"/> for a chosen container: seen this run, or running now and asked here. What was seen counts only for the
    /// container it was seen on (2026-12-26, the review's #3), so its id is noted at every pick and levels learned under another, or before any pick, go;
    /// a question that got no answer is asked again after the load.
    /// </summary>
    public async Task<bool> ReasoningKnownAsync(AppSettingsData effective, string container, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(effective);
        var url = DockerEndpoint.BaseUrl(container);
        if (_docker is null || await _docker.ListAsync(effective, cancellationToken).ConfigureAwait(false) is not { Error: null } list
            || list.Chosen.FirstOrDefault(c => string.Equals(c.Name, container, StringComparison.Ordinal)) is not { } listed)
        {
            return false;
        }

        string seen = SeenKey(url, null);
        if (!_containersPicked.TryGetValue(seen, out string? picked) || picked != listed.Id)
        {
            _levelsSeen.TryRemove(seen, out _);
            _levelsMeasured.TryRemove(seen, out _);
            _containersPicked[seen] = listed.Id;
        }

        if (_levelsSeen.ContainsKey(seen))
        {
            return true;
        }

        if (!DockerServerHost.Active(listed))
        {
            return false;
        }

        string key = ApiKeys.For(effective, url);
        foreach (int port in DockerServerHost.HostPortsOf(listed))
        {
            var live = new Uri(string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}/v1"));
            var result = await _probe.ProbeAsync(live, key, cancellationToken).ConfigureAwait(false);
            if (result.Exists && result.ModelIds.Count > 0)
            {
                await LearnApartAsync(new LlmEndpoint(url, result.ModelIds[0], key, DockerEndpoint.ServerName) { LiveUrl = live, OwnedBy = result.OwnedBy }, named: true, cancellationToken).ConfigureAwait(false);
                return _levelsSeen.ContainsKey(seen);
            }
        }

        return false;
    }

    /// <summary>
    /// Asks the picked server, running already, for the levels of the model <paramref name="effective"/> names now, before its reasoning picker opens:
    /// llama.cpp, vLLM, SGLang and, since 2026-12-30 (the last-15 review's #21: its picker offered five where the model takes two), LM Studio, by their model
    /// list's own word. Any other server is asked nothing.
    /// </summary>
    public async Task AskReasoningAsync(AppSettingsData effective, LlmServer server, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(effective);
        ArgumentNullException.ThrowIfNull(server);
        if (!server.Result.Exists || !(LlmServer.IsLlamaCpp(server.Result.OwnedBy) || LlmServer.TokenizesMessages(server.Result.OwnedBy) || IsLmStudio(server.Result.OwnedBy)) || !SelfHostedServers.IsSelfHosted(server.BaseUrl))
        {
            return;
        }

        string? model = string.IsNullOrWhiteSpace(effective.LlmModel) ? null : effective.LlmModel.Trim();
        await LearnApartAsync(LlmEndpointProbe.Endpoint(server, ApiKeys.For(effective, server.BaseUrl), model, configured: true), named: model is not null, cancellationToken).ConfigureAwait(false);
    }

    // A client of its own for the one question, over the session's own factory; gone right after.
    private async Task LearnApartAsync(LlmEndpoint endpoint, bool named, CancellationToken cancellationToken)
    {
        try
        {
            using var client = _factory(endpoint, Timeouts, new ChatClientFor(null, Linked: true));
            if (LlmServer.IsLlamaCpp(endpoint.OwnedBy) && client is OpenAICompatibleChatClient own)
            {
                own.LlamaCpp = true;
            }

            // The endpoint's own key (2026-12-31): KeyFor goes by the last connect's settings, and a server just picked isn't in them yet.
            await LearnAnywhereAsync(client, endpoint, endpoint.ApiKey, named, lmStudio: false, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            DiagnosticLog.Debug(Category, "The server's reasoning levels weren't read: " + Llm.Assistant.Explain(ex));
        }
    }

    /// <summary>
    /// A client's levels asked and remembered for the run; null when the client can't say, remembered too unless asking again may tell
    /// (<see cref="IReasoningClient.ReasoningFinal"/>). With the model not <paramref name="named"/> by the settings they are remembered for no name as well
    /// (2026-12-26, the review's #13): the lookup before a connect has none to go by, only the server.
    /// </summary>
    private async Task<ReasoningChoices?> LearnOnAsync(IChatClient client, LlmEndpoint endpoint, bool named, CancellationToken cancellationToken)
    {
        if (client.GetService(typeof(IReasoningClient)) is not IReasoningClient reasoning)
        {
            return null;
        }

        var choices = await reasoning.LearnReasoningAsync(cancellationToken).ConfigureAwait(false);
        if (!ApiKeys.IsHostedApi(endpoint.BaseUrl) && !EmbeddedEndpoint.IsEmbedded(endpoint.BaseUrl) && (choices is not null || reasoning.ReasoningFinal))
        {
            _levelsSeen[SeenKey(endpoint.BaseUrl, endpoint.ModelId)] = choices;
            if (!named)
            {
                _levelsSeen[SeenKey(endpoint.BaseUrl, null)] = choices;
            }
        }
        else if (!named)
        {
            // No answer this time (a timeout): the nameless entry may be another model's, the one the server ran before (the last-10 review's #6).
            _levelsSeen.TryRemove(SeenKey(endpoint.BaseUrl, null), out _);
        }

        return choices;
    }

    /// <summary>
    /// A connect's last question (2026-12-25), after <see cref="DetectLlamaCppAsync"/>, which leaves Docker, vLLM and SGLang out: the model's levels,
    /// and with them the sampling resolved again, whose mode goes by the level in force.
    /// </summary>
    private async Task LearnReasoningAsync(AppSettingsData effective, LlmEndpoint endpoint, CancellationToken cancellationToken)
    {
        bool named = !string.IsNullOrWhiteSpace(effective.LlmModel);
        if (_client is not { } client)
        {
            return;
        }

        bool lmStudio = _detectedContextLength?.Source is ContextLengthProbe.LmStudioLoadedSource or ContextLengthProbe.LmStudioMaxSource;
        if (await LearnAnywhereAsync(client, endpoint, KeyFor(endpoint), named, lmStudio, cancellationToken).ConfigureAwait(false) is not { } choices || Endpoint != endpoint)
        {
            return;
        }

        DiagnosticLog.Info(Category, "Reasoning levels: " + choices.Words + ".");
        ResolveSamplingAgain(effective);
    }

    private void ResolveSamplingAgain(AppSettingsData effective)
    {
        if (Assistant is not { } assistant)
        {
            return;
        }

        var next = ResolveSampling(effective);
        LogSamplingChange(assistant.Sampling, next);
        assistant.Sampling = next;
    }

    /// <summary>
    /// The levels of <paramref name="client"/>'s model from the first that says: the client (<see cref="LearnOnAsync"/>), LM Studio's own API, what a
    /// <c>/bench missing</c> found by asking. The client is told what it couldn't say (2026-12-30, the review's #6), so its requests, their sampling and a
    /// saved run go by it. For the connect and for an advisor's, a bot's or a reflection's link alike. <paramref name="lmStudio"/>: the window came from there.
    /// </summary>
    private async Task<ReasoningChoices?> LearnAnywhereAsync(IChatClient client, LlmEndpoint endpoint, string key, bool named, bool lmStudio, CancellationToken cancellationToken)
    {
        if (await LearnOnAsync(client, endpoint, named, cancellationToken).ConfigureAwait(false) is { } own)
        {
            return own;
        }

        var levels = lmStudio || IsLmStudio(endpoint.OwnedBy)
            ? await LearnFromLmStudioAsync(endpoint, key, cancellationToken).ConfigureAwait(false) : null;
        if (levels is null && !_levelsMeasured.TryGetValue(SeenKey(endpoint.BaseUrl, endpoint.ModelId), out levels))
        {
            return null;
        }

        KeepLevels(endpoint, named, levels);
        Tell(client, levels);
        return levels;
    }

    private static bool IsLmStudio(string? ownedBy) => string.Equals(ownedBy?.Trim(), LmStudio.Owner, StringComparison.OrdinalIgnoreCase);

    private static void Tell(IChatClient client, ReasoningChoices levels) => (client.GetService(typeof(IReasoningClient)) as IReasoningClient)?.TellReasoning(levels);

    /// <summary>
    /// LM Studio's own word on the model's levels (2026-12-28): its OpenAI side says nothing of them, so the pickers and the bars showed five where it takes
    /// two. Asked only where the owner or the window's own source says the server is LM Studio.
    /// </summary>
    private async Task<ReasoningChoices?> LearnFromLmStudioAsync(LlmEndpoint endpoint, string key, CancellationToken cancellationToken) =>
        (await LmStudio.ModelsAsync(endpoint.WireUrl, key, cancellationToken).ConfigureAwait(false))?.FirstOrDefault(m => m.Is(endpoint.ModelId))?.Levels;

    // What a self-run server's model takes, for the run; for no name too when the settings name none.
    private void KeepLevels(LlmEndpoint endpoint, bool named, ReasoningChoices levels)
    {
        _levelsSeen[SeenKey(endpoint.BaseUrl, endpoint.ModelId)] = levels;
        if (!named)
        {
            _levelsSeen[SeenKey(endpoint.BaseUrl, null)] = levels;
        }
    }

    /// <summary>The levels of <paramref name="model"/> (null: the server's one, or the connection's) on <paramref name="url"/>, from memory; null when not known.</summary>
    private ReasoningChoices? LevelsOf(Uri url, string? model)
    {
        bool docker = DockerEndpoint.IsDocker(url);
        bool embedded = EmbeddedEndpoint.IsEmbedded(url);
        if (Endpoint is { } at && (at.BaseUrl == url || ApiKeys.SameServer(at.BaseUrl.AbsoluteUri, url.AbsoluteUri))
            && (model is null || docker || string.Equals(model, at.ModelId, embedded ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)))
        {
            model = at.ModelId;
            if (docker && _levelsSeen.TryGetValue(SeenKey(url, null), out var latest))
            {
                // As new as this connection's or newer: a container made again under its name was asked at its pick (2026-12-26). "Couldn't say" stands
                // too (the last-10 review's #4), or this connection's client would answer with the old container's levels.
                return latest;
            }

            if (_client?.GetService(typeof(IReasoningClient)) is IReasoningClient client)
            {
                var own = client.ReasoningChoices;
                if (own is not null || ApiKeys.IsHostedApi(url))
                {
                    return own;   // a hosted model that refused its level on this connection is not known, whatever the rules say
                }
            }
        }

        if (embedded)
        {
            return _embedded is { } files && (model is null ? EmbeddedModelFor(null) : EmbeddedModelCatalog.Find(model, files.Catalog)) is { } found ? files.ReasoningLevels?.Get(found)?.Choices() : null;
        }

        if (ApiKeys.IsHostedApi(url))
        {
            // The provider's last list says what an OpenRouter model takes: /server's look-around, /model's list and the connect all read it.
            var facts = model is not null && Llm.Hosted.HostedProviders.For(url) is { } hosted && _probe.LastList(hosted) is { } list ? Llm.Hosted.HostedModels.Facts(hosted, list, model) : null;
            return ReasoningChoices.ForHosted(url, model, facts);
        }

        return !ClaudeCliEndpoint.IsClaudeCli(url) && _levelsSeen.TryGetValue(SeenKey(url, model), out var seen) ? seen : null;
    }

    private static string SeenKey(Uri url, string? model) => url.AbsoluteUri.TrimEnd('/') + "|" + (DockerEndpoint.IsDocker(url) ? "" : model);

    /// <summary>The model's name for a typed level's refusal: an embedded model's own, else the id's last part; empty when there is none to name.</summary>
    private string LevelsName(Uri url, string? model)
    {
        string? id = model ?? (Endpoint is { } at && at.BaseUrl == url ? at.ModelId : null);
        return EmbeddedEndpoint.IsEmbedded(url) && _embedded is { } files && (id is null ? EmbeddedModelFor(null) : EmbeddedModelCatalog.Find(id, files.Catalog)) is { } found ? found.Display : ModelNames.Short(id);
    }

    private static Uri? UrlOf(string saved)
    {
        try
        {
            return LlmEndpoint.NormalizeBaseUrl(saved);
        }
        catch (Exception ex) when (ex is ArgumentException or UriFormatException)
        {
            return null;
        }
    }
}

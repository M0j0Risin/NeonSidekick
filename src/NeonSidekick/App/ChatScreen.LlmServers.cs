using NeonSidekick.Diagnostics;
using NeonSidekick.Docker;
using NeonSidekick.Llm;
using NeonSidekick.Settings;

namespace NeonSidekick.App;

/// <summary>
/// The saved LLM servers on the screen (2026-12-09, the twinkling-stream plan's Item #6): <c>/server</c>'s two Self-hosted action rows
/// (<see cref="LlmServerText.TypeUrlRow"/>, <see cref="LlmServerText.ManageRow"/>), the 401 question (a key asked, tried, and saved on the server's
/// entry only once accepted), a server joining the list once used, an older profile's pending key reaching the first one that joins, and
/// <c>LLM URL</c>'s Enter opening the picker from the settings pane.
/// </summary>
internal sealed partial class ChatScreen
{
    /// <summary>The crumb of the list opened from <c>/server</c>. Pinned.</summary>
    public const string ServerListCrumb = SettingsMenu.ServerTitle + " › " + LlmServerText.ListName;

    /// <summary>The settings pane's hooks for the saved servers: the editor's probe and <c>LLM URL</c>'s Enter.</summary>
    private void WireLlmServers()
    {
        _menu.LlmServerProbe = (url, key, token) => _session.ProbeWithKeyAsync(url, key ?? ApiKeys.For(_effective(), url), token);
        _menu.ServerPickerRun = ServerFromSettingsAsync;
    }

    /// <summary>
    /// <c>LLM URL</c>'s Enter (2026-12-09, the user's call): <c>/server</c>'s rows over the settings pane, which comes back after. A pick is saved as
    /// <c>/server</c> saves it (the model and reasoning asked for a URL), and the pane's close reconnects. True when anything was saved.
    /// </summary>
    private async Task<bool> ServerFromSettingsAsync(CancellationToken cancellationToken)
    {
        bool changed = false;
        while (true)
        {
            var effective = _effective();
            Uri? inUse = _session.ShownBaseUrl ?? (BlankLlmUrl(effective) || !Uri.TryCreate(effective.LlmUrl, UriKind.Absolute, out var saved) ? null : saved);
            var servers = await _transcript.WithSpinnerAsync(SearchLabel(effective, ServerSearchLabel), () => _session.ProbeServersAsync(effective, inUse, cancellationToken)).ConfigureAwait(false);
            DrainDiagnostics();
            var choice = await _menu.PickServerAsync(servers, _session.ShownBaseUrl, SettingsMenu.ServerTitle, cancellationToken, _session.ShownModelId, close: false).ConfigureAwait(false);
            if (choice is null)
            {
                return changed;
            }

            if (ReferenceEquals(choice, SettingsMenu.ManageServersRow))
            {
                changed |= await _menu.EditLlmServersAsync(cancellationToken, ServerListCrumb).ConfigureAwait(false);
                continue;   // back to the picker, re-listed
            }

            if (EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(choice.BaseUrl))
            {
                if (choice.Result.ModelIds.Count > 0)
                {
                    _menu.SaveEmbeddedModel(choice.Result.ModelIds[0]);
                    return true;
                }

                continue;
            }

            if (DockerEndpoint.ContainerOf(choice.BaseUrl) is { } container)
            {
                _menu.SaveServer(DockerEndpoint.BaseUrl(container));
                return true;
            }

            if (await ResolveServerPickAsync(choice, cancellationToken).ConfigureAwait(false) is not { } picked)
            {
                continue;
            }

            _menu.SaveServer(picked.BaseUrl);
            await _menu.PickModelFromListAsync(picked.Result, _settings.Current.LlmModel, cancellationToken).ConfigureAwait(false);
            await _menu.PickReasoningAsync("", _effective().LlmReasoning, cancellationToken).ConfigureAwait(false);
            return true;
        }
    }

    /// <summary>
    /// A <c>/server</c> pick made ready to connect (2026-12-09, Item #6): <see cref="LlmServerText.TypeUrlRow"/> reads a URL (its rules and port search)
    /// and asks it; a self-hosted server that answered 401 or 403 asks for its key (<see cref="AskKeyForAsync"/>). Null when the user backed out:
    /// nothing saved, the server in use kept.
    /// </summary>
    private async Task<LlmServer?> ResolveServerPickAsync(LlmServer choice, CancellationToken cancellationToken)
    {
        var picked = choice;
        if (ReferenceEquals(choice, SettingsMenu.TypeUrlServerRow))
        {
            if (await _menu.ReadServerUrlAsync(cancellationToken).ConfigureAwait(false) is not { } url)
            {
                return null;
            }

            picked = await _transcript.WithSpinnerAsync(ServerSearchLabel, () => _session.ProbeServerAsync(url, _effective(), cancellationToken)).ConfigureAwait(false);
            DrainDiagnostics();
            if (!picked.Result.Exists)
            {
                _transcript.Warning(SettingsMenu.ServerNotAnsweringWarning(picked.BaseUrl, picked.Result.Detail));
            }
        }

        return picked.Result.NeedsKey && SelfHostedServers.IsSelfHosted(picked.BaseUrl)
            ? await AskKeyForAsync(picked, cancellationToken).ConfigureAwait(false)
            : picked;
    }

    /// <summary>
    /// The 401 question for a self-hosted <paramref name="server"/> (2026-12-09, Item #6, the user's call): the key asked (masked) and tried; once the
    /// server accepts it, the server joins the list with it, encrypted, and the accepted answer stands for the row. Null on Esc.
    /// </summary>
    private async Task<LlmServer?> AskKeyForAsync(LlmServer server, CancellationToken cancellationToken)
    {
        ProbeResult accepted = default;
        string? stored = await _menu.AskServerKeyAsync(server.Name, server.BaseUrl.AbsoluteUri, async (key, token) =>
        {
            var result = await _session.ProbeWithKeyAsync(server.BaseUrl, key, token).ConfigureAwait(false);
            if (result.Exists && !result.NeedsKey)
            {
                accepted = result;
            }

            return result;
        }, cancellationToken).ConfigureAwait(false);
        if (stored is null)
        {
            _transcript.Notice(SettingsMenu.UnchangedNotice);
            return null;
        }

        bool was = SelfHostedServers.Find(_settings.Current.LlmServers, server.BaseUrl) is not null;
        if (SelfHostedServers.Added(_settings.Current.LlmServers, server.BaseUrl, stored) is { } list)
        {
            _settings.Update(d => d.LlmServers = list);
            if (!was)
            {
                _transcript.Notice(LlmServerText.AddedNotice(server.Name));
            }
        }

        return LlmServer.From(server.BaseUrl, accepted, SelfHostedServers.Find(_settings.Current.LlmServers, server.BaseUrl)?.Name);
    }

    /// <summary>
    /// A Docker container that answers 401 or 403 once loaded (2026-12-09, Item #6, the user's pick): its key asked, tried on the container's own address,
    /// and saved on its key-only <c>docker:&lt;name&gt;</c> entry once accepted; then one more connect with it. Nothing when the container needs none.
    /// </summary>
    private async Task AskDockerKeyAsync(string name, CancellationToken cancellationToken)
    {
        if (_session.Endpoint is not { LiveUrl: { } live } endpoint || DockerEndpoint.ContainerOf(endpoint.BaseUrl) != name)
        {
            return;
        }

        var probe = await _session.ProbeWithKeyAsync(live, endpoint.ApiKey, cancellationToken).ConfigureAwait(false);
        if (!probe.NeedsKey)
        {
            return;
        }

        if (await _menu.AskServerKeyAsync(name, DockerEndpoint.AliasPrefix + name, (key, token) => _session.ProbeWithKeyAsync(live, key, token), cancellationToken).ConfigureAwait(false) is not { } stored)
        {
            return;
        }

        _settings.Update(d => d.LlmServers = SelfHostedServers.KeyedDocker(d.LlmServers, name, stored));
        await ConnectLlmAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// A self-hosted server used joins the list (2026-12-09, Item #6, the user's ask): after a connect to it by any path, unless the URL is an
    /// override's (<c>--url</c>, the variable: overrides never write the profile) or the server didn't answer. An older profile's pending key goes to
    /// the first one that joins, said in one line. Quiet otherwise (the log says it).
    /// </summary>
    private void JoinUsedServer()
    {
        if (_session.Endpoint is not { } endpoint || endpoint.Source == LlmEndpointProbe.NotAnsweringSource || !SelfHostedServers.IsSelfHosted(endpoint.BaseUrl)
            || _overriddenBy(SettingsField.LlmUrl) is not null)
        {
            return;
        }

        var url = endpoint.BaseUrl;
        if (SelfHostedServers.Added(_settings.Current.LlmServers, url) is { } list)
        {
            _settings.Update(d => d.LlmServers = list);
            DiagnosticLog.Info("Llm", LlmServerText.AddedNotice(url.Authority));
        }

        if (string.IsNullOrWhiteSpace(_settings.Current.LlmServersPendingKey))
        {
            return;
        }

        string? name = null;
        _settings.Update(d =>
        {
            if (LlmServersUpgrade.TakePending(d, url))
            {
                name = SelfHostedServers.Find(d.LlmServers, url)?.Name ?? url.Authority;
            }
        });
        if (name is not null)
        {
            _transcript.Notice(LlmServerText.PendingKeyAttached(name));
        }
    }
}

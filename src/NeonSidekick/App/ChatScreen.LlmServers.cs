using NeonSidekick.Claude;
using NeonSidekick.Diagnostics;
using NeonSidekick.Docker;
using NeonSidekick.Llm;
using NeonSidekick.Settings;

namespace NeonSidekick.App;

/// <summary>
/// The saved LLM servers on the screen (2026-12-09, the twinkling-stream plan's Item #6): <c>/server</c>'s Self-hosted action row
/// (<see cref="LlmServerText.ManageRow"/>; <c>+ Type a URL…</c> went 2026-12-10, the user's ask: the manager's Add reads one), the 401 question (a key asked, tried, and saved on the server's
/// entry only once accepted), a server joining the list once used, an older profile's pending key reaching the first one that joins, and
/// <c>Model › Server</c>'s Enter opening the picker from the settings pane.
/// </summary>
internal sealed partial class ChatScreen
{
    /// <summary>The crumb of the list opened from <c>/server</c>. Pinned.</summary>
    public const string ServerListCrumb = SettingsMenu.ServerTitle + " › " + LlmServerText.ListName;

    /// <summary>The settings pane's hooks for the saved servers: the editor's probe and <c>Model › Server</c>'s Enter.</summary>
    private void WireLlmServers()
    {
        _menu.LlmServerProbe = (url, key, token) => _session.ProbeWithKeyAsync(url, key ?? ApiKeys.For(_effective(), url), token);
        _menu.LlmServerScan = (scope, token) => _session.ScanServersAsync(_effective(), scope, token);   // the list's scan rows (2026-12-11)
        _menu.ServerPickerRun = ServerFromSettingsAsync;
        _menu.ModelPickerRun = ModelFromSettingsAsync;   // Model › Model ID's Enter (2026-12-12)
    }

    /// <summary>
    /// <c>Model › Model ID</c>'s Enter (2026-12-12), over the pane, which stays open (2026-12-13, review #1). After a Server change in the same visit
    /// (review #9) the session still holds the old server, so a self-hosted or hosted URL saved is asked itself; any other (an embedded model, a
    /// container, the Claude CLI) says its models list once the pane closes.
    /// </summary>
    private async Task<bool> ModelFromSettingsAsync(CancellationToken cancellationToken)
    {
        if (!_menu.ServerMovedThisVisit)
        {
            return await _menu.PickModelAsync(_session, "", cancellationToken, firstListedRow: true, close: false).ConfigureAwait(false);
        }

        var effective = _effective();
        if (Uri.TryCreate((effective.LlmUrl ?? "").Trim(), UriKind.Absolute, out var saved) && (saved.Scheme == Uri.UriSchemeHttp || saved.Scheme == Uri.UriSchemeHttps)
            && !EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(saved) && DockerEndpoint.ContainerOf(saved) is null && !ClaudeCliEndpoint.IsClaudeCli(saved))
        {
            Uri target = saved;
            var probed = await _transcript.WithSpinnerAsync(SettingsMenu.ListingModelsLabel, () => _session.ProbeServerAsync(target, effective, cancellationToken)).ConfigureAwait(false);
            return await _menu.PickModelFromListAsync(probed.Result, _settings.Current.LlmModel, cancellationToken, probed.BaseUrl, firstListedRow: true, close: false).ConfigureAwait(false);
        }

        _menu.Notice(LlmServerText.ModelListAfterClose);
        return false;
    }

    /// <summary>
    /// <c>Model › Server</c>'s Enter (2026-12-09, the user's call): <c>/server</c>'s rows over the settings pane, which comes back after. A pick is saved as
    /// <c>/server</c> saves it (the model and reasoning asked for a URL), and the pane's close reconnects. True when anything was saved.
    /// </summary>
    private async Task<bool> ServerFromSettingsAsync(CancellationToken cancellationToken)
    {
        bool changed = false;
        // A change to the embedded settings made from the picker's settings row is folded into the answer on every return (2026-12-10, review #26):
        // the pane's close reconnects for it, as /server applies it at once.
        bool Done(bool result) => _menu.TakeEmbeddedChangedOnServer() | result;
        while (true)
        {
            var effective = _effective();
            Uri? inUse = _session.ShownBaseUrl ?? (BlankLlmUrl(effective) || !Uri.TryCreate(effective.LlmUrl, UriKind.Absolute, out var saved) ? null : saved);
            var servers = await _transcript.WithSpinnerAsync(ServerSearchLabel, () => _session.ProbeServersAsync(effective, inUse, cancellationToken)).ConfigureAwait(false);
            DrainDiagnostics();
            var choice = await _menu.PickServerAsync(servers, _session.ShownBaseUrl, SettingsMenu.ServerTitle, cancellationToken, _session.ShownModelId, close: false,
                dockerOffered: DockerServersOffered(effective)).ConfigureAwait(false);
            if (choice is null)
            {
                return Done(changed);
            }

            if (ReferenceEquals(choice, SettingsMenu.ManageContainersRow))
            {
                await _menu.EditDockerServerContainersAsync(cancellationToken, SettingsMenu.DockerContainersCrumb).ConfigureAwait(false);
                continue;   // back to the picker, re-listed (2026-12-10)
            }

            if (ReferenceEquals(choice, SettingsMenu.ManageServersRow))
            {
                var before = _menu.ServerInUse();   // a change counts only for the server in use (review #18)
                await _menu.EditLlmServersAsync(cancellationToken, ServerListCrumb).ConfigureAwait(false);
                changed |= _menu.ServerInUse() != before;
                continue;   // back to the picker, re-listed
            }

            if (EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(choice.BaseUrl))
            {
                if (choice.Result.ModelIds.Count > 0)
                {
                    _menu.SaveEmbeddedModel(choice.Result.ModelIds[0]);
                    return Done(true);
                }

                continue;
            }

            if (KeepsServerInUse(choice))
            {
                return Done(changed);
            }

            if (DockerEndpoint.ContainerOf(choice.BaseUrl) is { } container)
            {
                _menu.SaveServer(DockerEndpoint.BaseUrl(container));
                return Done(true);   // its key asked after the pane's reconnect (ApplySettingsChangesAsync, 2026-12-11, review #12), as the start's (review #50)
            }

            if (await ResolveServerPickAsync(choice, cancellationToken).ConfigureAwait(false) is not { } picked)
            {
                continue;
            }

            _menu.SaveServer(picked.BaseUrl);
            if (_overriddenBy(SettingsField.LlmUrl) is null)
            {
                // The model and reasoning asked only when the saved URL is the one in force (review #53), as /server does.
                await _menu.PickModelFromListAsync(picked.Result, _settings.Current.LlmModel, cancellationToken, picked.BaseUrl, close: false).ConfigureAwait(false);
                await _menu.PickReasoningAsync("", _effective().LlmReasoning, cancellationToken, close: false).ConfigureAwait(false);   // the pane stays (review #1)
            }

            return Done(true);
        }
    }

    /// <summary>
    /// Whether a pick keeps the server in use as it is (2026-12-10, review #53, one rule for <c>/server</c> and Model › Server's picker): the row the cursor
    /// opened on for a saved loopback address on a running container's port (2026-11-24, the last-7 review's #54); Enter there keeps the address and
    /// the model, as an Esc would, said with the unchanged notice. <c>/server docker</c> and <c>/server docker:&lt;name&gt;</c> still move it on.
    /// </summary>
    private bool KeepsServerInUse(LlmServer choice)
    {
        if (SettingsMenu.DockerRowOnPort([choice], _session.ShownBaseUrl) is null)
        {
            return false;
        }

        _transcript.Notice(SettingsMenu.UnchangedNotice);
        return true;
    }

    /// <summary>
    /// A <c>/server</c> pick made ready to connect (2026-12-09, Item #6): a self-hosted server that answered 401 or 403 asks for its key
    /// (<see cref="AskKeyForAsync"/>). Null when the user backed out: nothing saved, the server in use kept.
    /// </summary>
    private async Task<LlmServer?> ResolveServerPickAsync(LlmServer choice, CancellationToken cancellationToken)
    {
        var picked = choice;
        if (!picked.Result.NeedsKey || !SelfHostedServers.IsSelfHosted(picked.BaseUrl))
        {
            return picked;
        }

        var effective = _effective();
        if (ApiKeys.VariableSet(effective))
        {
            // The variable wins for the server in use (2026-12-10, review #32, the user's call): a key typed here would never be sent.
            _transcript.Notice(LlmServerText.VariableInForce);
            return picked;
        }

        if (await _session.TryPendingKeyAsync(effective, picked.BaseUrl, picked.Result, cancellationToken).ConfigureAwait(false) is { } taken)
        {
            // An older profile's key, accepted by this server and saved on its entry (review #28, #68).
            string? name = SelfHostedServers.Find(_settings.Current.LlmServers, picked.BaseUrl)?.Name;
            _transcript.Notice(LlmServerText.PendingKeyAttached(name ?? picked.BaseUrl.Authority));
            return LlmServer.From(picked.BaseUrl, taken.Result, name);
        }

        return await AskKeyForAsync(picked, cancellationToken).ConfigureAwait(false);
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
    /// Whether the question (or the variable's notice) was put (2026-12-11, review #12: a container with no live address yet was marked asked, so
    /// its 401 was never asked about that run).
    /// </summary>
    private async Task<bool> AskDockerKeyAsync(string name, CancellationToken cancellationToken)
    {
        if (_session.Endpoint is not { LiveUrl: { } live } endpoint || DockerEndpoint.ContainerOf(endpoint.BaseUrl) != name)
        {
            return false;
        }

        var probe = await _session.ProbeWithKeyAsync(live, endpoint.ApiKey, cancellationToken).ConfigureAwait(false);
        if (!probe.NeedsKey)
        {
            return false;
        }

        if (ApiKeys.VariableSet(_effective()))
        {
            _transcript.Notice(LlmServerText.VariableInForce);   // the variable goes to the container in use too (2026-12-10, review #32)
            return true;
        }

        if (await _menu.AskServerKeyAsync(name, DockerEndpoint.AliasPrefix + name, (key, token) => _session.ProbeWithKeyAsync(live, key, token), cancellationToken).ConfigureAwait(false) is not { } stored)
        {
            _menuPane.Close();
            return true;
        }

        _menuPane.Close();   // before the connect's lines and the idle line, as AskKeyAfterConnectAsync's (2026-12-16)

        _settings.Update(d => d.LlmServers = SelfHostedServers.KeyedDocker(d.LlmServers, name, stored));
        await ConnectLlmAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// The 401 question after the start's or a profile switch's connect (2026-12-10, review #50: only a <c>/server</c> pick asked, though
    /// SETTINGS.md says a saved server's 401 asks): a self-hosted server in use that answered 401 or 403, or a container in use that does, has its key
    /// asked once per server per run, then one reconnect. Never without menus, nor while the variable is set (it is the key then).
    /// </summary>
    private async Task AskKeyAfterConnectAsync(CancellationToken cancellationToken)
    {
        var effective = _effective();
        if (!_menu.CanShowMenus() || ApiKeys.VariableSet(effective) || _session.Endpoint is not { } endpoint)
        {
            return;
        }

        if (DockerEndpoint.ContainerOf(endpoint.BaseUrl) is { } container)
        {
            // Marked asked only once the question was put (review #12): a container not live yet, or one that needs no key, is looked at again.
            string alias = DockerEndpoint.AliasPrefix + container;
            if (!_keyAsked.Contains(alias) && await AskDockerKeyAsync(container, cancellationToken).ConfigureAwait(false))
            {
                _keyAsked.Add(alias);
            }

            return;
        }

        if (!endpoint.NeedsKey || !SelfHostedServers.IsSelfHosted(endpoint.BaseUrl) || !_keyAsked.Add(endpoint.BaseUrl.AbsoluteUri))
        {
            return;
        }

        var wanting = new ProbeResult(true, Array.Empty<string>(), "") { NeedsKey = true };
        var server = LlmServer.From(endpoint.BaseUrl, wanting, SelfHostedServers.Find(effective.LlmServers, endpoint.BaseUrl)?.Name);
        LlmServer? keyed;
        try
        {
            keyed = await AskKeyForAsync(server, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            // An edit leaves its pane to the host, and no menu is under this one (2026-12-16, the user's report: the question stayed drawn
            // after its answer, over an idle line whose first message was never echoed). A /server pick's goes on to the model's page.
            _menuPane.Close();
        }

        if (keyed is not null)
        {
            await ConnectLlmAsync(cancellationToken, quiet: true).ConfigureAwait(false);
        }
    }

    /// <summary>The servers whose key <see cref="AskKeyAfterConnectAsync"/> asked for this run: an Esc isn't asked again at every reconnect.</summary>
    private readonly HashSet<string> _keyAsked = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// A self-hosted server used joins the list (2026-12-09, Item #6, the user's ask): after a connect to it by any path, unless the URL is an
    /// override's (<c>--url</c>, the variable: overrides never write the profile) or the server didn't answer. Quiet (the log says it). An older
    /// profile's pending key no longer goes to the first one that joins (2026-12-10, review #28, #68): it is offered where the endpoint is chosen,
    /// to a server that wants a key, and saved only once accepted.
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
    }
}

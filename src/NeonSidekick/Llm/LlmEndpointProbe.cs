using System.Globalization;
using System.Net;
using System.Text.Json;
using NeonSidekick.Diagnostics;
using NeonSidekick.Llm.Anthropic;
using NeonSidekick.Llm.OpenAIPlatform;
using NeonSidekick.Settings;

namespace NeonSidekick.Llm;

/// <summary>What one <c>GET /v1/models</c> found.</summary>
/// <param name="Exists">An OpenAI-compatible API answered (200, or 401/403 asking for a key).</param>
/// <param name="ModelIds">Chat-capable model ids the server listed; empty when it answered 401/403 or listed none.</param>
/// <param name="Detail">A human phrase for logs and the status line.</param>
/// <param name="OwnedBy">The first non-blank <c>owned_by</c> the list carried (what the server calls itself), else null.</param>
/// <param name="ModelsJson">The 200 body itself, for a second reader (<see cref="ContextLengthProbe.ParseModelsWindow"/>: vLLM and SGLang publish the context window on it); null when the server gave no list.</param>
public readonly record struct ProbeResult(bool Exists, IReadOnlyList<string> ModelIds, string Detail, string? OwnedBy = null, string? ModelsJson = null)
{
    /// <summary>The server answered 401 or 403 (2026-12-09, Item #6): it wants a key, which the picker and the key question read, never the detail's words.</summary>
    public bool NeedsKey { get; init; }

    public static ProbeResult Missing(string detail) => new(false, Array.Empty<string>(), detail);
}

/// <summary>
/// Finds the OpenAI-compatible server: the configured URL if there is one, otherwise the saved servers (<c>Saved servers</c>); and, for
/// <c>Saved servers</c>' scan rows alone (2026-12-11, the user's call: no automatic scanning, the scan setting
/// retired), the usual ports on this machine, on every other machine of the local network, or both (<see cref="ScanScope"/>,
/// <see cref="LanHosts"/>) — each asked for its model list.
///
/// <para><b>One HTTP request per candidate and deliberately no TCP pre-check.</b> A raw
/// <c>TcpClient</c> connect to <c>localhost</c> resolves to both <c>::1</c> and <c>127.0.0.1</c>
/// and does not fall back between them the way <see cref="HttpClient"/> does — LM Studio binds
/// IPv4 only, so the pre-check rejected a perfectly healthy server before the real request was
/// ever made. Connection-refused fails fast over HTTP anyway. The candidates name
/// <c>127.0.0.1</c> outright for the same reason. <b>[scar]</b></para>
///
/// <para>A TCP connect alone is also not enough: port 8080 is a popular default, so a dev server
/// on the same box answers the socket, the probe passes, and the first real chat throws. Asking
/// for <c>/v1/models</c> is what proves the thing on the port speaks the protocol.</para>
///
/// <para>Never throws. A server that dies after the probe still fails at request time; that
/// residual race is accepted.</para>
/// </summary>
public sealed class LlmEndpointProbe
{
    private const string Category = "Llm";

    /// <summary>
    /// Three seconds, not one: this is a real HTTP round trip, and a server that has just started
    /// or holds many models can take longer than a socket connect to answer. Paid once at startup,
    /// in parallel across the candidates, so the worst case is one timeout, not five.
    /// </summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(3);

    /// <summary>LM Studio, vLLM, SGLang, llama.cpp, Ollama, Unsloth — in the order they are preferred when several answer.</summary>
    public static readonly int[] CandidatePorts = { 1234, 8000, 30000, 8080, 11434, 8888 };

    /// <summary>The candidate base URLs, already normalised to <c>/v1</c>.</summary>
    public static readonly IReadOnlyList<Uri> CandidateBaseUrls =
        CandidatePorts.Select(p => new Uri("http://127.0.0.1:" + p.ToString(CultureInfo.InvariantCulture) + "/v1")).ToArray();

    private readonly HttpClient _http;
    private readonly HttpClient _hostedHttp;
    private readonly Func<LanHosts> _lanHosts;

    /// <param name="http">The transport; tests pass one over a stub handler. The probe applies its own per-call timeout.</param>
    /// <param name="timeout">Per-call ceiling; defaults to <see cref="DefaultTimeout"/>. Tests shorten it.</param>
    /// <param name="lanHosts">The other machines on the network, asked only under <see cref="ScanScope.Remote"/> / <see cref="ScanScope.Both"/>; defaults to <see cref="LanHosts.Discover"/>. Tests pass a fixed list.</param>
    /// <param name="hostedHttp">The transport for the hosted providers' lists (2026-12-11): one that follows no redirect, since Gemini's key rides a
    /// header .NET keeps on a redirect to another host. Defaults to <paramref name="http"/> (tests).</param>
    public LlmEndpointProbe(HttpClient http, TimeSpan? timeout = null, Func<LanHosts>? lanHosts = null, HttpClient? hostedHttp = null)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _hostedHttp = hostedHttp ?? http;
        _lanHosts = lanHosts ?? LanHosts.Discover;
        Timeout = timeout ?? DefaultTimeout;
        if (Timeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), Timeout, "The probe timeout must be positive.");
        }
    }

    /// <summary>The per-call ceiling in force.</summary>
    public TimeSpan Timeout { get; }

    /// <summary>The Anthropic API's model-list ceiling when <see cref="Timeout"/> is shorter (2026-09-27): a hosted API over the internet, not a local port.</summary>
    public static readonly TimeSpan ClaudeApiTimeout = TimeSpan.FromSeconds(10);

    /// <summary>The comma-separated port list, for the "nothing found" message.</summary>
    public static string CandidatePortList =>
        string.Join(", ", CandidatePorts.Select(p => p.ToString(CultureInfo.InvariantCulture)));

    /// <summary>The base URL of one candidate port on one host, normalised to <c>/v1</c>.</summary>
    public static Uri CandidateUrl(IPAddress host, int port)
    {
        ArgumentNullException.ThrowIfNull(host);
        return new Uri("http://" + host + ":" + port.ToString(CultureInfo.InvariantCulture) + "/v1");
    }

    /// <summary>
    /// The candidates under <paramref name="scope"/>: <see cref="CandidateBaseUrls"/> for
    /// <see cref="ScanScope.Local"/>; every <see cref="CandidatePorts"/> entry on every
    /// <see cref="LanHosts.Hosts"/> address, host-major (a machine's servers adjacent), for
    /// <see cref="ScanScope.Remote"/>; the local list first, then the network, for
    /// <see cref="ScanScope.Both"/>; nothing at all for <see cref="ScanScope.Disabled"/>. The network
    /// is read only when the scope includes it.
    /// </summary>
    public (IReadOnlyList<Uri> Urls, LanHosts Network) Candidates(ScanScope scope)
    {
        if (scope == ScanScope.Disabled)
        {
            return ([], LanHosts.None);
        }

        var network = ScanScopes.IncludesNetwork(scope) ? _lanHosts() : LanHosts.None;
        var urls = new List<Uri>();
        if (scope != ScanScope.Remote)
        {
            urls.AddRange(CandidateBaseUrls);
        }

        foreach (var host in network.Hosts)
        {
            foreach (int port in CandidatePorts)
            {
                urls.Add(CandidateUrl(host, port));
            }
        }

        return (urls, network);
    }

    /// <summary>The one log line a network scan leaves in place of a miss per host. Pinned.</summary>
    public static string ScanSummary(LanHosts network, int answered)
    {
        ArgumentNullException.ThrowIfNull(network);
        string where = network.Subnets.Count == 0 ? "no local network" : string.Join(", ", network.Subnets);
        return $"Scanned {network.Hosts.Count.ToString(CultureInfo.InvariantCulture)} hosts on {where} (ports {CandidatePortList}): {answered.ToString(CultureInfo.InvariantCulture)} answered.";
    }

    /// <summary>A listing server's row detail, <c>1 chat model</c> or <c>14 chat models</c> (2026-12-06: one phrase, the Claude Code server's row too). Pinned.</summary>
    public static string ChatModels(int count) => count == 1 ? "1 chat model" : count.ToString(CultureInfo.InvariantCulture) + " chat models";

    /// <summary>
    /// One <c>GET {v1}/models</c>. 200 → exists with the chat models it listed; 401/403 → exists
    /// (an API that wants a key is still an API); anything else, a timeout or a refused connection
    /// → does not exist, with the reason in <see cref="ProbeResult.Detail"/>. <paramref name="headers"/> go on the request
    /// as they are (the OpenAI API's organization and project, <see cref="OpenAIApi.HeadersFor"/>, 2026-10-03).
    /// </summary>
    public async Task<ProbeResult> ProbeAsync(Uri baseUrl, string? apiKey, CancellationToken cancellationToken, IReadOnlyList<KeyValuePair<string, string>>? headers = null)
    {
        ArgumentNullException.ThrowIfNull(baseUrl);
        var v1 = LlmEndpoint.NormalizeBaseUrl(baseUrl);
        if (Hosted.HostedProviders.For(v1) is { } hosted)
        {
            return await ProbeHostedAsync(hosted, v1, apiKey, cancellationToken).ConfigureAwait(false);
        }

        // The Anthropic API (2026-09-27): its own key headers and a page size that lists every model at once, and a
        // longer ceiling — it is across the internet, not on a port of this network. The OpenAI API (2026-10-03) takes the
        // same ceiling and a Bearer key as any server; its list is cut to the chat models and ordered newest first.
        bool claude = ClaudeApi.IsClaudeApi(v1);
        bool openAI = OpenAIApi.IsOpenAIApi(v1);
        var modelsUrl = claude ? ClaudeApi.ModelsUrl(v1) : LlmEndpoint.ModelsUrl(v1);

        try
        {
            // A per-call ceiling on a startup probe, not the turn budget; the linked-CTS rule
            // is about the turn path, where cancellation means barge-in.
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            budget.CancelAfter(CeilingFor(v1));

            using var request = new HttpRequestMessage(HttpMethod.Get, modelsUrl);
            if (claude)
            {
                ClaudeApi.AddHeaders(request, apiKey);
            }
            else if (!string.IsNullOrWhiteSpace(apiKey))
            {
                // TryAddWithoutValidation: a key with characters HttpHeaders would reject is the
                // server's problem, not a reason to skip the probe.
                request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + apiKey.Trim());
            }

            foreach (var (name, value) in headers ?? [])
            {
                request.Headers.TryAddWithoutValidation(name, value);
            }

            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, budget.Token).ConfigureAwait(false);

            if (response.IsSuccessStatusCode)
            {
                string body = await response.Content.ReadAsStringAsync(budget.Token).ConfigureAwait(false);
                var (ids, ownedBy) = openAI ? (OpenAIApi.ChatModels(body), null) : ParseModels(body);
                return new ProbeResult(true, ids, ChatModels(ids.Count), ownedBy, body);
            }

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return new ProbeResult(true, Array.Empty<string>(), claude
                    ? $"{(int)response.StatusCode} on /v1/models; check Anthropic API key"
                    : openAI
                        ? $"{(int)response.StatusCode} on /v1/models; {OpenAIApiText.KeyHint}"
                        : $"{(int)response.StatusCode} on /v1/models; the server wants a key") { NeedsKey = true };
            }

            return ProbeResult.Missing($"{(int)response.StatusCode} on /v1/models; not an OpenAI-compatible server");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return ProbeResult.Missing("canceled");
        }
        catch (OperationCanceledException)
        {
            return ProbeResult.Missing($"no answer within {LlmTimeouts.Format(CeilingFor(v1))}");
        }
        catch (Exception ex)
        {
            return ProbeResult.Missing(ex.Message);
        }
    }

    /// <summary>
    /// The model list's ceiling for <paramref name="v1"/>: <see cref="ClaudeApiTimeout"/> for a hosted API (across the internet, not a port of this
    /// network; every <see cref="ApiKeys.IsHostedApi"/> URL since 2026-12-11, the Anthropic and OpenAI APIs' until then) when <see cref="Timeout"/> is
    /// shorter, else <see cref="Timeout"/>.
    /// </summary>
    public TimeSpan CeilingFor(Uri v1) => ApiKeys.IsHostedApi(v1) && Timeout < ClaudeApiTimeout ? ClaudeApiTimeout : Timeout;

    /// <summary>Each hosted provider's last list body, by id (2026-12-11): a borrowed endpoint's other model reads its facts there.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _lastLists = new(StringComparer.Ordinal);

    /// <summary><paramref name="row"/>'s last model list this probe read, or null.</summary>
    public string? LastList(Hosted.HostedProvider row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return _lastLists.TryGetValue(row.Id, out string? body) ? body : null;
    }

    /// <summary>
    /// A hosted provider's model list (2026-12-11, the hosted-providers plan's section 5): its URL, key header and pages, filtered to the chat models
    /// (<see cref="Hosted.HostedModels.ChatModels"/>), the body kept for the facts. 401 and 403 (and Gemini's bad-key 400, <c>API_KEY_INVALID</c>)
    /// name the row's key setting; any other answer names the path asked, never "not an OpenAI-compatible server". No size cap: OpenRouter's list is
    /// about 0.9 MB, read once. Gemini's later pages that fail keep what came.
    /// </summary>
    private async Task<ProbeResult> ProbeHostedAsync(Hosted.HostedProvider row, Uri v1, string? apiKey, CancellationToken cancellationToken)
    {
        string path = Hosted.HostedModels.ListPath(row, v1);
        var ceiling = CeilingFor(v1);
        try
        {
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            budget.CancelAfter(ceiling);
            var pages = new List<string>();
            string? token = null;
            do
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, Hosted.HostedModels.ListUrl(row, v1, token));
                Hosted.HostedModels.AddKey(request, row, apiKey);
                HttpResponseMessage? sent = null;
                string body;
                try
                {
                    sent = await _hostedHttp.SendAsync(request, HttpCompletionOption.ResponseContentRead, budget.Token).ConfigureAwait(false);
                    body = await sent.Content.ReadAsStringAsync(budget.Token).ConfigureAwait(false);
                }
                catch (Exception ex) when (pages.Count > 0 && !cancellationToken.IsCancellationRequested
                    && ex is HttpRequestException or IOException or OperationCanceledException)
                {
                    sent?.Dispose();
                    break;   // a later page that throws keeps what came too (2026-12-13, review #18), as one that answers an error does
                }

                using var response = sent;
                if (!response.IsSuccessStatusCode)
                {
                    if (pages.Count > 0)
                    {
                        break;   // a later page failed: what came stands
                    }

                    if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                        || (response.StatusCode == HttpStatusCode.BadRequest && body.Contains("API_KEY_INVALID", StringComparison.Ordinal)))
                    {
                        return new ProbeResult(true, Array.Empty<string>(), Hosted.HostedText.ListWantsKey((int)response.StatusCode, path, row)) { NeedsKey = true };
                    }

                    return ProbeResult.Missing($"{((int)response.StatusCode).ToString(CultureInfo.InvariantCulture)} on {path}");
                }

                pages.Add(body);
                token = row.Wire == Hosted.HostedWire.Gemini ? Hosted.HostedModels.NextPageToken(body) : null;
            }
            while (token is not null && pages.Count < 20);

            string models = row.Wire == Hosted.HostedWire.Gemini ? Hosted.HostedModels.JoinPages(pages) : pages[0];
            _lastLists[row.Id] = models;
            var ids = Hosted.HostedModels.ChatModels(row, models);
            return new ProbeResult(true, ids, ChatModels(ids.Count), null, models);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return ProbeResult.Missing("canceled");
        }
        catch (OperationCanceledException)
        {
            return ProbeResult.Missing($"no answer within {LlmTimeouts.Format(ceiling)}");
        }
        catch (Exception ex)
        {
            return ProbeResult.Missing(ex.Message);
        }
    }

    /// <summary>
    /// Probes every candidate in parallel and returns the first <em>in list order</em> that
    /// exists, so a slow LM Studio still beats a fast Ollama. Null when nothing answered. What
    /// headless and a console without menus use; the chat screen asks <see cref="DiscoverAllAsync"/>
    /// and lets the user choose when several answer. Each server is asked with its own key (<paramref name="keyFor"/>, 2026-12-09, Item #6).
    /// </summary>
    public async Task<LlmEndpoint?> DiscoverAsync(Func<Uri, string> keyFor, ScanScope scope, CancellationToken cancellationToken, IReadOnlyList<SelfHostedServer>? saved = null,
        bool preferKeyed = false)
    {
        ArgumentNullException.ThrowIfNull(keyFor);
        var servers = await DiscoverAllAsync(keyFor, extra: null, scope, cancellationToken, saved).ConfigureAwait(false);
        return FirstUsable(servers, preferKeyed, saved) is { } first ? Endpoint(first, keyFor(first.BaseUrl), configuredModel: null, configured: false) : null;
    }

    /// <summary>
    /// The server a connect with no URL takes (2026-12-10, review #2, #47): the first that answered without wanting a key, else the first that
    /// answered at all (it wants one), else null. A saved server listed first but silent, or one that answered 401 or 403, no longer beats a working
    /// one after it.
    /// <para>
    /// With <paramref name="preferKeyed"/> (<c>NEONSIDEKICK_LLM_API_KEY</c> set and Model › Server blank, 2026-12-11, review #16) the first that wants a key
    /// and is one of <paramref name="saved"/> or on this machine wins: the variable is that server's key, and only that one server is sent it (a LAN
    /// device that answers 401 never is).
    /// </para>
    /// </summary>
    public static LlmServer? FirstUsable(IEnumerable<LlmServer> servers, bool preferKeyed = false, IReadOnlyList<SelfHostedServer>? saved = null)
    {
        ArgumentNullException.ThrowIfNull(servers);
        var list = servers as IReadOnlyList<LlmServer> ?? servers.ToList();
        if (preferKeyed && list.FirstOrDefault(s => s.Result.Exists && s.Result.NeedsKey
            && (SelfHostedServers.Find(saved, s.BaseUrl) is not null || s.BaseUrl.IsLoopback)) is { } keyed)
        {
            return keyed;
        }

        return list.FirstOrDefault(s => s.Result.Exists && !s.Result.NeedsKey) ?? list.FirstOrDefault(s => s.Result.Exists);
    }

    /// <summary>Whether a connect with no URL aims the variable at the server that wants a key (<see cref="FirstUsable"/>'s <c>preferKeyed</c>).</summary>
    public static bool PrefersKeyed(AppSettingsData effective) =>
        ApiKeys.VariableSet(effective) && string.IsNullOrWhiteSpace(effective.LlmUrl);

    /// <summary>
    /// The pending key's taker (2026-12-10, review #28, #68): handed the server's URL and the stored key once the server accepted it, to save it on
    /// the server's entry and clear it (<see cref="Settings.LlmServersUpgrade.Accept"/>). Null: never offered.
    /// </summary>
    public Action<Uri, string>? PendingKeyAccepted { get; set; }

    /// <summary>
    /// An older profile's pending key (<see cref="AppSettingsData.LlmServersPendingKey"/>) offered to <paramref name="url"/> (2026-12-10, review #28,
    /// #68): only to a self-hosted server that answered 401 or 403 (<paramref name="result"/>) with no key of its own, only while the variable isn't
    /// set and a taker is wired; tried, and handed to <see cref="PendingKeyAccepted"/> only once accepted. The key to send and the accepted answer;
    /// null when it wasn't offered or was refused. Never throws.
    /// </summary>
    public async Task<(string Key, ProbeResult Result)?> TryPendingKeyAsync(AppSettingsData effective, Uri url, ProbeResult result, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(effective);
        ArgumentNullException.ThrowIfNull(url);
        string stored = effective.LlmServersPendingKey?.Trim() ?? "";
        if (PendingKeyAccepted is not { } accepted || !result.NeedsKey || stored.Length == 0 || ApiKeys.VariableSet(effective)
            || !SelfHostedServers.IsSelfHosted(url) || SelfHostedServers.Find(effective.LlmServers, url) is { ApiKey.Length: > 0 })
        {
            return null;
        }

        string key = LlmEndpoint.KeyOf(stored, LlmServerText.ListName);
        var again = await ProbeAsync(url, key, cancellationToken).ConfigureAwait(false);
        if (!again.Exists || again.NeedsKey)
        {
            return null;
        }

        accepted(url, stored);
        return (key, again);
    }

    /// <summary>
    /// Probes every candidate of <paramref name="scope"/> (<see cref="Candidates"/>) in parallel
    /// and returns each one that exists, in list order — the rows of the server picker.
    /// <paramref name="extra"/> (the endpoint in use, which may sit on a port the list does not
    /// name) is probed alongside and appended last when it is not already a candidate and answers
    /// — never a loopback one under <see cref="ScanScope.Remote"/>: the scope's rule wins, and
    /// <c>remote</c> means this machine's servers stay out even when one of them is in use.
    /// Empty when nothing answered.
    ///
    /// <para>The saved servers (<paramref name="saved"/>, 2026-12-09, Item #6: <c>Saved servers</c>, Docker entries left out) are asked under any
    /// scope, <c>disabled</c> too (servers the user named, not a scan), and come first, in the list's order, answering or not: a silent one is a
    /// <see cref="ProbeResult.Missing"/> row with the probe's reason. The scan's finds and the extra merge with them by normalized URL
    /// (<see cref="SelfHostedServers.Normalize"/>), and a scanned loopback row on a saved loopback entry's port and path (<c>localhost</c> beside
    /// the scan's <c>127.0.0.1</c>, <see cref="SelfHostedServers.LoopbackTwin"/>) is dropped for the saved one. Since 2026-12-11 a connect passes
    /// the saved list and never scans, and <c>Saved servers</c>' scan passes none (it merges its finds itself). Each server is asked with its own key (<paramref name="keyFor"/>): a saved
    /// server's, else the <c>empty</c> placeholder, never another server's.</para>
    ///
    /// <para>A network scan is one wave: a /24 is 253 hosts × six ports, every request in flight at
    /// once under the per-call ceiling, so the whole thing costs one timeout (three or four seconds)
    /// rather than minutes — a strict network monitor may notice the burst; that is the price of a
    /// scan with no pre-check. A remote miss leaves no log line of its own (1,500 of them would bury
    /// the log); the scan leaves <see cref="ScanSummary"/> instead.</para>
    ///
    /// <para>Under <see cref="ScanScope.Disabled"/> nothing is scanned: <paramref name="extra"/> and the saved servers alone are asked (2026-10-22, a
    /// review: a bare <c>/server</c> hands it the server in use, and with the scan off — the default since 2026-10-21 — nothing was asked, so a typed
    /// URL in use met "no server set"); with neither, the answer is empty, no request, no log line.</para>
    /// </summary>
    public async Task<IReadOnlyList<LlmServer>> DiscoverAllAsync(Func<Uri, string> keyFor, Uri? extra, ScanScope scope, CancellationToken cancellationToken, IReadOnlyList<SelfHostedServer>? saved = null)
    {
        ArgumentNullException.ThrowIfNull(keyFor);
        bool scans = scope != ScanScope.Disabled;
        var savedUrls = new List<(Uri Url, string? Name)>();
        foreach (var entry in saved ?? [])
        {
            if (!SelfHostedServers.IsDockerEntry(entry) && SelfHostedServers.TryNormalize(entry.Url) is { } url && SelfHostedServers.IsSelfHosted(url)
                && !savedUrls.Any(s => Same(s.Url, url)))
            {
                savedUrls.Add((url, entry.Name));
            }
        }

        if (!scans && extra is null && savedUrls.Count == 0)
        {
            return [];
        }

        var (candidates, network) = Candidates(scope);
        var urls = new List<Uri>(candidates);
        int scanned = urls.Count;

        // The saved servers next, each asked.
        var savedAt = new int[savedUrls.Count];
        for (int i = 0; i < savedUrls.Count; i++)
        {
            var url = savedUrls[i].Url;
            int at = urls.FindIndex(u => Same(u, url));
            if (at < 0)
            {
                at = urls.Count;
                urls.Add(url);
            }

            savedAt[i] = at;
        }

        int extraAt = -1;
        if (extra is not null)
        {
            var v1 = LlmEndpoint.NormalizeBaseUrl(extra);

            // The Anthropic API is never scanned for: its row is the session's to add, with its own key (2026-09-27); nor the OpenAI
            // API's (2026-10-03). Nor is the embedded model's sentinel (2026-09-29), nor the Claude CLI's (2026-09-30): their rows
            // are the session's too, and a sentinel is no place to ask.
            if (!urls.Any(u => Same(u, v1)) && !(scope == ScanScope.Remote && v1.IsLoopback) && !ApiKeys.IsHostedApi(v1) && !EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(v1) && !Claude.ClaudeCliEndpoint.IsClaudeCli(v1) && !Docker.DockerEndpoint.IsDocker(v1))
            {
                extraAt = urls.Count;
                urls.Add(v1);
            }
        }

        var tasks = urls.Select(u => ProbeAsync(u, keyFor(u), cancellationToken)).ToArray();
        var results = await Task.WhenAll(tasks).ConfigureAwait(false);

        // The network's candidates sit after the local ones and before the saved and the extra: [remoteStart, remoteEnd).
        int remoteStart = !scans ? 0 : scope == ScanScope.Remote ? 0 : CandidateBaseUrls.Count;
        int remoteEnd = !scans ? 0 : remoteStart + network.Hosts.Count * CandidatePorts.Length;

        var found = new List<LlmServer>();
        var taken = new HashSet<int>();
        for (int i = 0; i < savedUrls.Count; i++)
        {
            var (url, name) = savedUrls[i];
            var result = results[savedAt[i]];
            taken.Add(savedAt[i]);
            Log(url, result, remote: false);

            found.Add(LlmServer.From(url, result, name));
        }

        int remoteAnswered = 0;
        for (int i = 0; i < scanned; i++)
        {
            bool remote = i >= remoteStart && i < remoteEnd;
            if (taken.Contains(i))
            {
                if (remote && results[i].Exists) remoteAnswered++;
                continue;
            }

            if (results[i].Exists)
            {
                if (remote) remoteAnswered++;
                if (SelfHostedServers.LoopbackTwin(saved, urls[i]))
                {
                    continue;   // the saved localhost entry stands for it
                }
            }

            Log(urls[i], results[i], remote);
            if (results[i].Exists)
            {
                found.Add(LlmServer.From(urls[i], results[i]));
            }
        }

        if (extraAt >= 0)
        {
            Log(urls[extraAt], results[extraAt], remote: false);
            if (results[extraAt].Exists)
            {
                found.Add(LlmServer.From(urls[extraAt], results[extraAt]));
            }
        }

        if (ScanScopes.IncludesNetwork(scope))
        {
            DiagnosticLog.Info(Category, ScanSummary(network, remoteAnswered));
        }

        return found;

        static void Log(Uri url, ProbeResult result, bool remote)
        {
            if (result.Exists)
            {
                DiagnosticLog.Info(Category, $"Found an OpenAI-compatible server at {url} ({result.Detail}).");
            }
            else if (!remote)
            {
                DiagnosticLog.Debug(Category, $"{url}: {result.Detail}");
            }
        }
    }

    /// <summary>Whether two base URLs name one server: equal once normalized (host case and the trailing slash aside).</summary>
    private static bool Same(Uri a, Uri b) =>
        string.Equals(a.AbsoluteUri.TrimEnd('/'), b.AbsoluteUri.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The endpoint for a probed server: the ONE place a probe answer becomes what the client
    /// talks to. The model is <paramref name="configuredModel"/> when given, else the first the
    /// server listed, else <see cref="LlmEndpoint.FallbackModelId"/>; the source phrase sits after
    /// the model on the status line and names where it came from: <c>configured</c> for a model
    /// the settings name, <c>first listed</c> for one the server's list supplied (the settings
    /// pane's own words), <c>configured, not answering</c> when the URL gave no list, and
    /// <c>probed &lt;url&gt;</c> for a discovered server. The context window the list published for
    /// the model, if any, rides along (<see cref="LlmEndpoint.PublishedContextLength"/>): the same
    /// payload read twice, no second request.
    /// </summary>
    /// <summary>The endpoint's source when the configured URL did not answer <c>/v1/models</c> and is used anyway. Pinned.</summary>
    public const string NotAnsweringSource = "configured, not answering";

    public static LlmEndpoint Endpoint(LlmServer server, string? apiKey, string? configuredModel, bool configured)
    {
        ArgumentNullException.ThrowIfNull(server);
        string source = configured
            ? !server.Result.Exists ? NotAnsweringSource : configuredModel is null ? "first listed" : "configured"
            : "probed " + server.BaseUrl;
        string modelId = configuredModel ?? FirstOrFallback(server.Result.ModelIds);
        if (Hosted.HostedProviders.For(server.BaseUrl) is { } hosted)
        {
            // A hosted provider (2026-12-11): its own list shape and window fields, the model's facts beside its window, never another model's entry;
            // a model the list lacks takes the row's fallback window.
            var facts = Hosted.HostedModels.Facts(hosted, server.Result.ModelsJson, modelId);
            return new LlmEndpoint(server.BaseUrl, modelId, NormalizeKey(apiKey), source, facts.Window) { NeedsKey = server.Result.NeedsKey, HostedFacts = facts };
        }

        var published = server.Result.ModelsJson is { } json ? ContextLengthProbe.ParseModelsWindow(json, modelId) : null;
        return new LlmEndpoint(server.BaseUrl, modelId, NormalizeKey(apiKey), source, published) { NeedsKey = server.Result.NeedsKey, OwnedBy = server.Result.OwnedBy };
    }

    /// <summary>
    /// The endpoint the app will talk to, from the effective settings. A configured URL is an
    /// instruction: it is probed once for its model list and used even when it does not answer
    /// (the first turn then reports the failure honestly), and no other URL is tried — probing
    /// elsewhere after a configured server fails would connect to one the user did not ask for.
    /// An empty URL asks the saved servers (no scan since 2026-12-11) — null with no request when none is saved. A configured model id always wins over a listed one.
    /// </summary>
    public async Task<LlmEndpoint?> ResolveAsync(AppSettingsData effective, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(effective);
        string? configuredModel = string.IsNullOrWhiteSpace(effective.LlmModel) ? null : effective.LlmModel.Trim();

        if (EmbeddedLlm.EmbeddedEndpoint.Chosen(effective))
        {
            // The embedded model's sentinel (2026-09-29) is started, not probed: LlmSession does that before it gets here.
            DiagnosticLog.Error(Category, "The LLM URL names the embedded model, which this mode cannot start.");
            return null;
        }

        if (Docker.DockerEndpoint.Chosen(effective))
        {
            // A chosen container's sentinel (2026-10-02) is switched to, not probed: LlmSession does that before it gets here.
            DiagnosticLog.Error(Category, "The LLM URL names a Docker container, which this mode cannot start.");
            return null;
        }

        if (Docker.DockerEndpoint.SwitchedOff(effective))
        {
            // Saved while the container was a Docker server (2026-10-02); the URL stands for nothing now, as the embedded model's below.
            DiagnosticLog.Warn(Category, Docker.DockerServerText.SwitchedOffWarning);
        }
        else if (EmbeddedLlm.EmbeddedEndpoint.SwitchedOff(effective))
        {
            // Saved while the embedded model was on (2026-09-29); switched off, the URL stands for nothing, like the Anthropic API's below.
            DiagnosticLog.Warn(Category, EmbeddedLlm.EmbeddedLlmText.SwitchedOffWarning);
        }
        else if (ClaudeApi.IsClaudeApi(effective.LlmUrl) && !ClaudeApi.Offered(effective))
        {
            // Saved while the Anthropic API was on (2026-09-27); with it off or keyless the URL stands for nothing, and the
            // settings' scan finds a server as a blank URL would.
            DiagnosticLog.Warn(Category, ClaudeApiText.NotOfferedWarning);
        }
        else if (OpenAIApi.IsOpenAIApi(effective.LlmUrl) && !OpenAIApi.Offered(effective))
        {
            // The OpenAI API's twin (2026-10-03): saved while it was on; off or keyless, the scan finds a server instead.
            DiagnosticLog.Warn(Category, OpenAIApiText.NotOfferedWarning);
        }
        else if (Hosted.HostedProviders.NotOffered(effective, effective.LlmUrl) is { } hostedOff)
        {
            // Gemini's and OpenRouter's (2026-12-11, the hosted-providers plan): off or keyless, the scan finds a server instead.
            DiagnosticLog.Warn(Category, Hosted.HostedText.NotOffered(hostedOff));
        }
        else if (!string.IsNullOrWhiteSpace(effective.LlmUrl))
        {
            Uri v1;
            try
            {
                v1 = LlmEndpoint.NormalizeBaseUrl(effective.LlmUrl);
            }
            catch (ArgumentException ex)
            {
                DiagnosticLog.Error(Category, $"The configured Model › Server is not usable: {ex.Message}");
                return null;
            }

            string key = ApiKeys.For(effective, v1);
            var result = await ProbeAsync(v1, key, cancellationToken, OpenAIApi.HeadersFor(effective, v1)).ConfigureAwait(false);
            if (await TryPendingKeyAsync(effective, v1, result, cancellationToken).ConfigureAwait(false) is { } pending)
            {
                (key, result) = pending;   // an older profile's key, accepted and saved on the server's entry (review #28, #68)
            }

            if (result.NeedsKey && SelfHostedServers.IsSelfHosted(v1))
            {
                // A keyed server with none saved for it (2026-12-09, Item #6): where to add it; headless says no more.
                DiagnosticLog.Warn(Category, LlmServerText.NeedsKeyWarning(v1.AbsoluteUri));
            }

            if (!result.Exists)
            {
                // The log's line (Info since 2026-10-04, the UI review: a yellow [Llm] line on the first screen); the screen says it as a
                // dim notice with the way on once connected (ChatScreen.ReportLlm, NotAnsweringSource).
                DiagnosticLog.Info(Category, $"{v1} did not answer /v1/models ({result.Detail}); using it anyway because it was configured.");
            }

            return Endpoint(LlmServer.From(v1, result, SelfHostedServers.Find(effective.LlmServers, v1)?.Name), key, configuredModel, configured: true);
        }

        var servers = await DiscoverAllAsync(url => ApiKeys.For(effective, url), extra: null, ScanScope.Disabled, cancellationToken, effective.LlmServers).ConfigureAwait(false);
        if (FirstUsable(servers, PrefersKeyed(effective), effective.LlmServers) is not { } first)
        {
            return null;
        }

        // The server settled on gets the variable (review #36) and, wanting a key it has none of, the pending one (review #28, #68).
        string firstKey = ApiKeys.For(effective, first.BaseUrl, chosen: true);
        if (await TryPendingKeyAsync(effective, first.BaseUrl, first.Result, cancellationToken).ConfigureAwait(false) is { } taken)
        {
            firstKey = taken.Key;
            first = LlmServer.From(first.BaseUrl, taken.Result, SelfHostedServers.Find(effective.LlmServers, first.BaseUrl)?.Name);
        }

        return Endpoint(first, firstKey, configuredModel, configured: false);
    }

    /// <summary>
    /// Chat-capable ids from an OpenAI <c>/v1/models</c> payload, in server order, distinct.
    /// Embedding models are skipped: they appear in the same list, cannot serve a chat completion,
    /// and picking one trades a clear "model not found" for a baffling failure mid-turn.
    /// <see cref="JsonDocument"/> parsing is not reflection-based, so this needs no serializer context.
    /// </summary>
    public static IReadOnlyList<string> ParseChatModelIds(string modelsJson) => ParseModels(modelsJson).Ids;

    /// <summary>
    /// <see cref="ParseChatModelIds"/> plus the first non-blank <c>owned_by</c> in the list — read
    /// from every entry, embeddings included, because it names the server, not the model.
    /// </summary>
    public static (IReadOnlyList<string> Ids, string? OwnedBy) ParseModels(string modelsJson)
    {
        var ids = new List<string>();
        string? ownedBy = null;
        if (string.IsNullOrWhiteSpace(modelsJson))
        {
            return (ids, ownedBy);
        }

        try
        {
            using var document = JsonDocument.Parse(modelsJson);
            if (!document.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            {
                return (ids, ownedBy);
            }

            foreach (var entry in data.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                if (ownedBy is null && entry.TryGetProperty("owned_by", out var owner) && owner.ValueKind == JsonValueKind.String
                    && !string.IsNullOrWhiteSpace(owner.GetString()))
                {
                    ownedBy = owner.GetString()!.Trim();
                }

                if (!entry.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String)
                {
                    continue;
                }

                var value = id.GetString();
                if (string.IsNullOrWhiteSpace(value)) continue;
                if (value.Contains("embed", StringComparison.OrdinalIgnoreCase)) continue;
                if (ids.Contains(value, StringComparer.Ordinal)) continue;
                ids.Add(value);
            }
        }
        catch (JsonException)
        {
            // A server that answers 200 with a non-JSON body still exists; it just listed nothing.
        }

        return (ids, ownedBy);
    }

    private static string FirstOrFallback(IReadOnlyList<string> ids) =>
        ids.Count > 0 ? ids[0] : LlmEndpoint.FallbackModelId;

    private static string NormalizeKey(string? apiKey) =>
        string.IsNullOrWhiteSpace(apiKey) ? LlmEndpoint.DefaultApiKey : apiKey.Trim();
}

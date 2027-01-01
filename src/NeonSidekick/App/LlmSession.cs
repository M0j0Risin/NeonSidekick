using Microsoft.Extensions.AI;
using NeonSidekick.Claude;
using NeonSidekick.Diagnostics;
using NeonSidekick.Docker;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Anthropic;
using NeonSidekick.Llm.OpenAIPlatform;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Settings;
using NeonSidekick.Skills;

namespace NeonSidekick.App;

/// <summary>
/// The endpoint, chat client and <see cref="Llm.Assistant"/> for one process, and the one
/// <see cref="ConversationHistory"/> that outlives them: changing the URL or model reconnects,
/// the conversation stays. Shared by the headless REPL and the chat screen so the two modes
/// cannot drift in how they find a server.
/// </summary>
internal sealed partial class LlmSession : IDisposable
{
    private const string Category = "App";

    /// <summary>
    /// The screen's line when no server is set and none is saved (2026-12-11: one line, no scope, since no connect scans; a scope each until then).
    /// One line, what happened and then the ways out, with no hint under it (2026-09-30, the user's call: the line and a hint beneath it said the
    /// same thing twice, and named an environment variable a TUI user never sets). Headless has its own (<see cref="HeadlessNoServerLine"/>).
    /// Pinned by tests.
    /// </summary>
    public const string NoServerLine = "LLM: no server set. Set Model › Server in /settings (or /server <url>), or add or scan for one in Saved servers.";

    /// <summary>
    /// <see cref="NoServerLine"/> for a headless run (2026-09-30): the same shape, the ways out a scripted run has — <c>--url</c>
    /// and <see cref="EnvironmentOverrides.LlmUrlVariable"/>; there is no <c>/settings</c> to open. Pinned by tests.
    /// </summary>
    public static readonly string HeadlessNoServerLine = $"LLM: no server set. Pass --url or set {EnvironmentOverrides.LlmUrlVariable}.";

    /// <summary>
    /// The screen's line when its server picker listed the installed embedded models alone and was closed with none picked
    /// (2026-09-30, the user's report: ESC there read that no URL was set and the scan was off, which named
    /// neither the cause nor the models on offer, and a hint under it said the same again). One line, no hint. Pinned.
    /// </summary>
    public const string NoServerPickedLine =
        "LLM: no server picked; /server lists the installed embedded models again, or set Model › Server in /settings or add one in Saved servers.";

    /// <summary>
    /// <see cref="NoServerLine"/> when the embedded models are offered and none is downloaded (2026-09-30): the embedded catalog is the third way
    /// out. The screen's alone; headless keeps its own line. One line, no hint (later that day, the user's call). Pinned.
    /// </summary>
    public const string NoEmbeddedLine =
        "LLM: no server set and no embedded model downloaded. Download one with /catalog, set Model › Server, or add one in Saved servers.";

    private readonly LlmEndpointProbe _probe;
    private readonly ContextLengthProbe _contextProbe;
    private readonly ServerSamplingProbe? _samplingProbe;
    private (string Key, ServerSampling? Found)? _serverSampling;
    private readonly Func<LlmEndpoint, LlmTimeouts, ChatClientFor, IChatClient> _factory;
    private readonly TimeProvider _time;
    private readonly IEmbeddedLlm? _embedded;
    private readonly IClaudeServerHost? _claudeServer;
    private readonly Func<AppSettingsData, bool> _claudeCliOffered;
    private readonly IDockerServers? _docker;

    // The chosen Docker container this session last switched to (2026-10-02): set before the switch, since a failed one may still
    // have started it; cleared when a clear stops or leaves it (another server picked under Model › One local model, a switch-off, the exit).
    // Null says nothing about the engine (2026-10-26, the user's report): a chosen container left running by an earlier run, or started by
    // hand, was never this run's; ClearGpuAsync asks the engine for every active one. Its run is the one in _dockerRuns of that name.
    private string? _dockerInUse;

    /// <summary>
    /// One container this run switched to and believes running (2026-11-11, the review of the one-local-model change: with Docker server one
    /// at a time off, several may): its name, the settings it was switched to under (a profile switch leaves it by the old profile's chosen
    /// list, stop timeout and post-stop delay, 2026-10-02) and its live endpoint once its switch succeeded, null before or after a failed one.
    /// <see cref="Kept"/> (2026-11-14, the user's call on the review's #30): an earlier profile's, kept running through a profile switch.
    /// </summary>
    private sealed record DockerRun(string Name, AppSettingsData Settings, LlmEndpoint? Live)
    {
        /// <summary>
        /// Started under a profile switched away from (<see cref="ProfileSwitched"/>): no switch-off stops it (<see cref="SwitchedOffRuns"/>),
        /// whatever the new profile offers, and with Docker containers one at a time off no container switch does either. A connect whose list
        /// offers it again makes it this profile's own (<see cref="Remember"/>). The exit's stop still reaches it, and Model › One local model's
        /// clears too (the VRAM rule).
        /// </summary>
        public bool Kept { get; init; }
    }

    // This run's containers, oldest first (2026-11-11, the review: one tracked container forgot the others kept beside it). Copy-on-write:
    // read with Volatile, swapped under _dockerRunsLock, since a bot's or an advisor's clear (StoppedOne) runs on a turn's task while the
    // window's close reads them on the console's thread.
    private DockerRun[] _dockerRuns = [];
    private readonly object _dockerRunsLock = new();

    // The last clear for a server on this computer that the engine answered (2026-10-26, the review of 12729c54: R11, R36, R44): the names
    // it went by and the server's URL. A /model or /reasoning reconnect to the same server asks the engine nothing again; a connect to
    // anything else, a Docker switch or another list asks again. An embedded load's clear (with Model › One local model on) always asks: a
    // container started by hand since must go. Dropped by any connect that isn't local or runs with the setting off.
    private (string Names, string Url)? _cleared;

    // Whether the connect under way stopped every chosen container, sparing none (the container in use left): a later clear in it asks
    // nothing more (the scan's clear, then the pick's). Reset as each connect starts and ends.
    private bool _clearedAll;

    // When the engine last answered nothing (2026-10-26, the review's R21: Docker Desktop not running costs a 2 s pipe wait): no clear
    // asks it again before EngineDownWait.
    private DateTimeOffset? _engineDownAt;

    // The chosen containers a clear stopped though this run never started them (2026-10-26, the user's call: a transcript line each),
    // kept until TakeLeftoverStopped: a bot's or an advisor's load stops some outside a connect. Locked: an advisor links on a turn's task.
    private readonly List<DockerLeftover> _leftoverStopped = [];

    private IChatClient? _client;
    private AppSettingsData _effective = new();
    private string _configuredUrl = "";
    private int _configuredContextLength;

    // The loaded profile's Embedded servers enabled at the last connect (2026-09-29): a bot's embedded link honours it.
    private bool _embeddedEnabled = true;

    // One embedded link at a time (later on 2026-09-29): the bots link in parallel, and each once saw no server running and
    // started its own model, stopping the one before — the earlier bots left on a dead port.
    private readonly SemaphoreSlim _embeddedLinks = new(1, 1);
    private ContextLength? _detectedContextLength;

    // A smaller window the server named in a too-long error (2026-11-09, NoteServerLimit), null for none: one immutable record swapped with
    // Volatile, so the status bar's and /usage's reads on another thread never see it half-written. Never cleared at a connect (2026-11-10,
    // D4): the getter applies it only to its own server and model, under the figures it was learned with.
    private ServerLimitRecord? _serverLimit;

    /// <summary>
    /// A window the server named (2026-11-10, D4): the endpoint's base URL and model id it was learned on, its figure, and the configured
    /// <c>Model › Context length</c> and the detected window it was learned under, so a change of either drops it.
    /// </summary>
    private sealed record ServerLimitRecord(Uri Url, string Model, int Tokens, int Configured, int? Detected);
    private CancellationTokenSource? _learningCts;
    private CancellationTokenSource? _titlingCts;

    /// <param name="contextProbe">Asks the connected server for the loaded model's context window after each connect.</param>
    /// <param name="time">The clock behind the assistant's turn deadline and its usage timings; tests pass a manual one.</param>
    /// <param name="samplingProbe">Asks the connected server for its sampling defaults when the <c>/sampling</c> pane wants them (<see cref="ServerSamplingAsync"/>); null asks nothing.</param>
    /// <param name="embedded">The embedded model (2026-09-29): its catalog's <c>/server</c> rows and the server an embedded URL starts; null offers none.</param>
    /// <param name="claudeServer">The Claude Code server's process (2026-09-30): stopped when another server is picked; null has none to stop.</param>
    /// <param name="claudeCliOffered">Whether the Claude CLI is offered for the settings (<see cref="ClaudeCliEndpoint.Offered"/>, which looks for the CLI); null offers it never.</param>
    /// <param name="dockerServers">The chosen Docker containers' switcher (2026-10-02): their <c>/server</c> rows and the switch a Docker URL makes; null offers none.</param>
    public LlmSession(LlmEndpointProbe probe, ContextLengthProbe contextProbe, Func<LlmEndpoint, LlmTimeouts, IChatClient> factory, TimeProvider? time = null, ServerSamplingProbe? samplingProbe = null, IEmbeddedLlm? embedded = null,
        IClaudeServerHost? claudeServer = null, Func<AppSettingsData, bool>? claudeCliOffered = null, IDockerServers? dockerServers = null)
        : this(probe, contextProbe, Wrap(factory), time, samplingProbe, embedded, claudeServer, claudeCliOffered, dockerServers)
    {
    }

    /// <summary>
    /// The session over a <paramref name="factory"/> that is told whose settings the client is for (2026-10-10, for the profile
    /// advisors): <see cref="ChatClientFor.Profile"/> null for the loaded profile (the main connect, and a link that borrows its
    /// server), else the linked profile — so a bot's or an advisor's client carries its own profile's output caps and headers, not
    /// the loaded one's. <see cref="ChatClientFor.Linked"/> (2026-10-13) tells a link's client from the main one's.
    /// </summary>
    public LlmSession(LlmEndpointProbe probe, ContextLengthProbe contextProbe, Func<LlmEndpoint, LlmTimeouts, ChatClientFor, IChatClient> factory, TimeProvider? time = null, ServerSamplingProbe? samplingProbe = null, IEmbeddedLlm? embedded = null,
        IClaudeServerHost? claudeServer = null, Func<AppSettingsData, bool>? claudeCliOffered = null, IDockerServers? dockerServers = null)
    {
        _embedded = embedded;
        _docker = dockerServers;
        _claudeServer = claudeServer;
        _claudeCliOffered = claudeCliOffered ?? (_ => false);
        _probe = probe ?? throw new ArgumentNullException(nameof(probe));
        _contextProbe = contextProbe ?? throw new ArgumentNullException(nameof(contextProbe));
        _samplingProbe = samplingProbe;
        _factory = factory ?? throw new ArgumentNullException(nameof(factory));
        _time = time ?? TimeProvider.System;
        Meter = new StreamMeter(_time);
    }

    private static Func<LlmEndpoint, LlmTimeouts, ChatClientFor, IChatClient> Wrap(Func<LlmEndpoint, LlmTimeouts, IChatClient> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        return (endpoint, timeouts, _) => factory(endpoint, timeouts);
    }

    /// <summary>The main assistant's request as it streams (2026-09-25): the busy row's <c>estimate</c> (<see cref="StreamMeter"/>); a botchat bot's assistant has none.</summary>
    public StreamMeter Meter { get; }

    /// <summary>The conversation; survives <see cref="ConnectAsync"/>.</summary>
    public ConversationHistory History { get; } = new(Llm.Assistant.DefaultSystemPrompt);

    /// <summary>The token tally; survives a reconnect as the conversation does, and its session scope outlives <c>/clear</c>.</summary>
    public TokenTally Usage { get; } = new();

    /// <summary>
    /// The Claude Code plan's limits for the run (2026-12-11, the user's ask): every Claude Code client the app builds and every <c>/claude</c>
    /// run writes the latest <c>rate_limit_event</c> here (the app hands its one store in), and <c>/usage</c> reads it.
    /// </summary>
    public ClaudePlanLimits PlanLimits { get; init; } = new();

    /// <summary>Where the last connect landed, even when the server did not answer; null when nothing was found.</summary>
    public LlmEndpoint? Endpoint { get; private set; }

    /// <summary>Non-null when a chat client exists.</summary>
    public Assistant? Assistant { get; private set; }

    /// <summary>
    /// The main chat's project-file allow (2026-10-22, review P1, the fix plan's D2), handed to each <see cref="Assistant"/> this session makes;
    /// null (headless, a test) refuses such a write. Linked clients (advisors, bots) never get it.
    /// </summary>
    public Func<string, CancellationToken, Task<bool?>>? ProjectFileAsk { get; set; }

    /// <summary>
    /// The main chat's hook for a result the mid-turn guard cut (2026-11-10, review P1-9, <see cref="Llm.Assistant.ResultCut"/>): set once by
    /// the host and handed to each <see cref="Assistant"/> this session makes, as <see cref="ProjectFileAsk"/> is, so a reconnect keeps it.
    /// Linked clients (advisors, bots) never get it.
    /// </summary>
    public Action<FunctionCallContent>? ResultCut { get; set; }

    /// <summary>
    /// The loaded profile's settings as they stand now (2026-11-10, the user's ask; a delegate of the screen's own since 2026-11-11, the
    /// review), for a bot's or an advisor's embedded load: its <c>Model › One local model</c> decides whether the load clears the GPU, and the bot
    /// profile's list names what is cleared. The setting reconnects nothing, so the copy a connect remembered may be stale; null (headless,
    /// whose settings don't change mid-run, and tests) reads that copy. Asked only when a clear could stop something.
    /// </summary>
    public Func<AppSettingsData>? SettingsNow { get; set; }

    /// <summary>The embedded model's catalog, installs and server (2026-09-29); null when this session offers none.</summary>
    public IEmbeddedLlm? Embedded => _embedded;

    /// <summary>The chosen Docker containers' switcher (2026-10-02); null when this session offers none.</summary>
    public IDockerServers? DockerServers => _docker;

    /// <summary>Whether Docker servers are offered for <paramref name="effective"/>: a switcher here, and <see cref="DockerEndpoint.Offered"/>.</summary>
    public bool DockerOffered(AppSettingsData effective) => _docker is not null && DockerEndpoint.Offered(effective);

    /// <summary>The embedded server the current endpoint runs on (2026-09-29); null for any other endpoint or when it did not start.</summary>
    public EmbeddedServerInfo? EmbeddedServer { get; private set; }

    // Embedded VRAM budget fit's notice of the main start (2026-12-11, plan Item #3), handed out once.
    private string? _fitNote;

    /// <summary>
    /// What Embedded VRAM budget <c>fit</c>'s retries said on the main server's last start (<see cref="EmbeddedServerInfo.FitNote"/>, one sentence a
    /// line), once: a later report never repeats it. A bot's or an advisor's start never sets it (logged only).
    /// </summary>
    public string? TakeFitNote() => Interlocked.Exchange(ref _fitNote, null);

    /// <summary>Why a known model can't start: not installed, or a copy the catalog has since replaced (2026-12-11, plan Item #5).</summary>
    private string NotInstalledOrOutdated(EmbeddedModel model) =>
        _embedded?.State(model).IsOutdated == true ? EmbeddedLlmText.Outdated(model) : EmbeddedLlmText.NotInstalled(model);

    /// <summary>
    /// Whether the model in use can see pictures (2026-10-18, a run's reference pictures; here since 2026-11-21, feature idea #31, so headless
    /// reads the same test): not the embedded model without its projector, and not without image codecs. Read at each turn, so a model
    /// switched mid-session is judged afresh. Not a hosted model whose list says it takes no picture (2026-12-11, the hosted-providers plan:
    /// OpenRouter's <c>input_modalities</c>); a list that says nothing is as before.
    /// </summary>
    public bool SeesPictures => Files.ImageCodecs.Available && EmbeddedServer is not { Vision: false } && !PicturesRefused
        && Endpoint?.HostedFacts is not { Pictures: false };

    // The server and model that refused pictures (2026-11-22, the review's #39), swapped with Volatile as the server limit is.
    private sealed record PictureRefusal(Uri Url, string Model);
    private PictureRefusal? _pictureRefusal;

    /// <summary>
    /// Whether the model in use refused a request's pictures this session (2026-11-22, the review's #39): held for that server and model, so a
    /// reconnect to the same pair keeps it and another model is judged afresh. <see cref="SeesPictures"/> is false while it holds.
    /// </summary>
    public bool PicturesRefused =>
        Volatile.Read(ref _pictureRefusal) is { } refused && Endpoint is { } endpoint
        && refused.Url == endpoint.BaseUrl && string.Equals(refused.Model, endpoint.ModelId, StringComparison.Ordinal);

    /// <summary>
    /// A refusal the turn loop recovered from (<see cref="Llm.TurnEvent.PicturesRefused"/>): marks this server and model, and returns
    /// <see cref="Llm.Assistant.PicturesRefusedNotice"/> the first time, null after (or with no endpoint).
    /// </summary>
    public string? NotePicturesRefused()
    {
        if (Endpoint is not { } endpoint || PicturesRefused)
        {
            return null;
        }

        Volatile.Write(ref _pictureRefusal, new PictureRefusal(endpoint.BaseUrl, endpoint.ModelId));
        return Llm.Assistant.PicturesRefusedNotice;
    }

    public LlmTimeouts Timeouts { get; private set; } = LlmTimeouts.Default;

    /// <summary>
    /// The loaded model's context window: the settings' figure when they name one
    /// (<see cref="AppSettingsData.LlmContextLength"/>, no request made, but on an embedded endpoint, whose loopback probe still runs for
    /// <see cref="DetectedContextLength"/>, 2026-12-07, review #65), else what the server's model
    /// list published (<see cref="LlmEndpoint.PublishedContextLength"/>) or the last connect's
    /// <see cref="ContextLengthProbe"/> found; null while unknown or disconnected. Since 2026-11-09 a smaller window the server named in a
    /// too-long error (<see cref="NoteServerLimit"/>) goes over any of them, with <see cref="ContextLengthProbe.ServerLimitSource"/>: since
    /// 2026-11-10 (D4) for that server and model — while the current endpoint's URL and model id are its own, and <c>Model › Context length</c> and
    /// the detected window are what they were when it was learned. A reconnect to the same pair (<c>/reasoning</c>, a settings reconnect)
    /// keeps it, another pair ignores it (and switching back restores it), and a changed setting or a server restarted with another window
    /// drops it, so the fix <see cref="Llm.ModelErrorText.TooLong"/> advises takes effect.
    /// </summary>
    public ContextLength? ContextLength
    {
        get
        {
            var known = _configuredContextLength > 0 ? Llm.ContextLength.Configured(_configuredContextLength) : DetectedNow;
            return Volatile.Read(ref _serverLimit) is { } limit && Applies(limit) && (known is not { } figure || limit.Tokens < figure.Tokens)
                ? new Llm.ContextLength(limit.Tokens, ContextLengthProbe.ServerLimitSource)
                : known;
        }
    }

    /// <summary>
    /// The window the server itself reported, whatever <c>Model › Context length</c> says (2026-12-07, review #65: the embedded server starts with
    /// <c>Embedded context size</c>, so a configured figure shown as its real one misled <c>/hf</c> and <c>/server</c>); null while unknown.
    /// </summary>
    public ContextLength? DetectedContextLength => _detectedContextLength;

    /// <summary>
    /// The detected window as it stands now: on the Claude Code server the one its CLI last reported for the model (2026-12-11, the user's
    /// ask, <see cref="ClaudeCliChatClient.ReportedWindow"/>; its client is never wrapped), else <see cref="DetectedContextLength"/>. A
    /// model switch builds a new client, so the default stands again until its first reply.
    /// </summary>
    private ContextLength? DetectedNow =>
        Volatile.Read(ref _client) is ClaudeCliChatClient { ReportedWindow: { } reported } ? new Llm.ContextLength(reported, ClaudeCliReportedSource) : _detectedContextLength;

    /// <summary>The source phrase of the window the Claude Code CLI reported (2026-12-11). Pinned.</summary>
    public const string ClaudeCliReportedSource = "reported by Claude Code";

    /// <summary>Whether <paramref name="limit"/> is this endpoint's, learned under today's figures (D4).</summary>
    private bool Applies(ServerLimitRecord limit) =>
        Endpoint is { } endpoint && limit.Url == endpoint.BaseUrl && string.Equals(limit.Model, endpoint.ModelId, StringComparison.Ordinal)
        && limit.Configured == _configuredContextLength && limit.Detected == _detectedContextLength?.Tokens;

    /// <summary>
    /// Remembers a window the server named in a too-long error (2026-11-09: llama-server's per-slot <c>n_ctx</c> can be smaller than its
    /// <c>--ctx-size</c>, and a setting can be wrong) for this server and model (2026-11-10, D4, <see cref="ContextLength"/>), when it is below
    /// <see cref="ContextLength"/> or none is known: the server's answer is the real limit, over a configured figure too. A later one replaces
    /// it; it is never saved. Logged when it is adopted (review P6-5). True when the window changed, so the host says so once.
    /// </summary>
    public bool NoteServerLimit(int tokens)
    {
        var before = ContextLength;
        if (tokens <= 0 || Endpoint is not { } endpoint || (before is { } known && tokens >= known.Tokens))
        {
            return false;
        }

        Volatile.Write(ref _serverLimit, new ServerLimitRecord(endpoint.BaseUrl, endpoint.ModelId, tokens, _configuredContextLength, _detectedContextLength?.Tokens));
        DiagnosticLog.Info(Category, string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"Context window {tokens} tokens for {endpoint.ModelId} at {endpoint.BaseUrl}, from the server's too-long error (was {(before is { } was ? was.Tokens.ToString(System.Globalization.CultureInfo.InvariantCulture) + " from " + was.Source : "unknown")})."));
        return true;
    }

    /// <summary>
    /// <see cref="NoteServerLimit"/> with the notice the host shows (2026-11-10, review P24-4: one helper for the screen and headless):
    /// <see cref="CompactionText.ServerLimitNotice"/> when the window changed, else null.
    /// </summary>
    public string? ServerLimitNoticeFor(int tokens) => NoteServerLimit(tokens) ? CompactionText.ServerLimitNotice(tokens) : null;

    /// <summary>
    /// The window a failed compact's summarizer request was refused under (2026-11-10, review P17-2): the auto compact's or <c>/compact</c>'s
    /// too-long error read with <see cref="ContextOverflowMatch.From"/>, its named limit noted as a turn's is. The notice, or null. The
    /// compact's own failure line stays an error: nothing was recovered.
    /// </summary>
    public string? ServerLimitNoticeFor(Exception failure) =>
        ContextOverflowMatch.From(failure) is { Limit: { } limit } ? ServerLimitNoticeFor((int)Math.Min(limit, int.MaxValue)) : null;

    /// <summary>The status line for a resolved endpoint.</summary>
    public static string ConnectedLine(LlmEndpoint endpoint)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        return $"LLM: {endpoint.BaseUrl} model={endpoint.ModelId} ({endpoint.Source})";
    }

    /// <summary>
    /// Drops the current client, resolves the endpoint for <paramref name="effective"/> (the
    /// configured URL, or the first local port that answers) and builds a new client and
    /// assistant. Returns true when an assistant is ready. A factory failure is logged as an
    /// error and leaves <see cref="Endpoint"/> set with no <see cref="Assistant"/>.
    /// </summary>
    public Task<bool> ConnectAsync(AppSettingsData effective, CancellationToken cancellationToken) =>
        ConnectAsync(effective, phase: null, cancellationToken);

    /// <summary>
    /// <see cref="ConnectAsync(AppSettingsData, CancellationToken)"/> with a word for the spinner (2026-09-29): an embedded
    /// URL starts the embedded server (<see cref="ResolveEmbeddedAsync"/>) — the llama.cpp runtime downloaded first when
    /// missing, then the model loaded — and <paramref name="phase"/> is told each step. Any other URL stops an embedded
    /// server this session had running, so its memory is free for whatever runs next. An embedded model about to load, or a
    /// server on this computer, stops the running chosen containers first, this run's or not (2026-10-26, <see cref="ClearGpuAsync"/>;
    /// <see cref="TakeLeftoverStopped"/> says which this run never started). With <c>Model › One local model</c> off (2026-11-10, the user's
    /// ask) neither of those stops happens: the models run side by side and the VRAM is the user's to manage. The switch-offs still stop
    /// what they name either way: a container no longer offered (<see cref="SwitchedOffRuns"/>; never one an earlier profile started, kept
    /// through a profile switch since 2026-11-14), and the embedded model with <c>Embedded servers enabled</c> off.
    /// </summary>
    public async Task<bool> ConnectAsync(AppSettingsData effective, Action<string>? phase, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(effective);
        Reconnecting();
        Remember(effective);
        DockerServedModel = null;
        ShownDockerEngine = null;
        _clearedAll = false;
        try
        {
            return await ConnectWithAsync(effective, phase, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _clearedAll = false;
            IdleFromNow();   // a load's end, or a model left parked behind the new server (2026-11-16, #44)
        }
    }

    private async Task<bool> ConnectWithAsync(AppSettingsData effective, Action<string>? phase, CancellationToken cancellationToken)
    {
        // Another server than a chosen container (2026-10-02, the user's call): the running one stops first, before an embedded
        // model loads, so the GPU never holds the two — and the GPU's memory is given the post-stop delay before that load.
        // Since 2026-10-10 (the user's call) only a server that would compete for this machine's GPU: the Claude Code server, the hosted
        // APIs and another machine's server leave the container running (KeepsDocker), a bot or an advisor still sharing it.
        // Since 2026-10-26 (the review's R3, R33) one clear of every chosen container, the profile's and the one before's, sparing none.
        // Since 2026-11-10 (the user's ask) only with Model › One local model on; since 2026-11-11 (the review) StopsBefore decides: else, and
        // behind a kept server too, only this run's containers no longer offered stop, that stop the switch's (the DockerServers doc).
        // The wait before an embedded load only when it really loads (a reconnect to the model running loads nothing). A server on this
        // computer typed as the URL is left to ConnectCoreAsync's clear under the setting (2026-11-11, the review): every chosen container
        // but the one that may serve that URL, the one in use too since 2026-11-14 (the review's #31), so a container on its port is spared.
        bool docker = _docker is not null && DockerEndpoint.Chosen(effective);
        bool embedded = EmbeddedEndpoint.Chosen(effective);
        bool freed = false;
        if (!docker && HasRuns && !(effective.LlmOneLocalModel && TypedOnThisComputer(effective))
            && StopsBefore(effective, KeepsDocker(effective)) is var stops && stops is not { Count: 0 })
        {
            _clearedAll = (await ClearGpuAsync(effective, embedded, server: null, spareNames: [], settle: embedded && !RunsModel(effective), phase, ConnectText.Connecting, cancellationToken, only: stops, switchedOff: stops ?? SwitchedOffRuns(effective)).ConfigureAwait(false)).All;
        }
        else if (docker && DockerEndpoint.ContainerOf(effective.LlmUrl) is { } target
            && Runs.Any(run => (effective.DockerServerOneAtATime || !run.Kept) && !DockerEndpoint.ChosenNames(effective).Contains(run.Name, StringComparer.Ordinal)))
        {
            // A run off the new list (2026-10-02, the user's ask): the switch stops only the ones its own list names, so a container
            // unticked, or another profile's, stops here first. One both lists name is the switch's to stop. Since 2026-11-11 (the review)
            // any run off the list counts, not only the one in use; with Docker containers one at a time off the list's containers are spared,
            // so they keep running side by side, and since 2026-11-14 (the user's call on the review's #30) so are the old profile's, kept
            // through the switch (DockerRun.Kept): only an untick within a profile stops one. With it on, starting a container stops the
            // others, the setting's own rule, kept or not. No settle here: the switch waits it, told the GPU was freed, only before a real start.
            IReadOnlyCollection<string> spare = effective.DockerServerOneAtATime ? [target]
                : [.. DockerEndpoint.ChosenNames(effective), .. Runs.Where(run => run.Kept).Select(run => run.Name)];
            freed = (await ClearGpuAsync(effective, embedded: false, server: null, spare, settle: false, phase, resume: null, cancellationToken).ConfigureAwait(false)).Any;
        }

        if (embedded)
        {
            // Its load clears the GPU first (2026-10-26, the user's report: a container left running by an earlier run sat beside it), only
            // when llama-server really loads and Model › One local model is on: a reconnect to the model running with the same launch asks nothing.
            Endpoint = await ResolveEmbeddedAsync(effective, phase, cancellationToken).ConfigureAwait(false);
            return Endpoint is { LiveUrl: not null } && await ConnectCoreAsync(effective, Endpoint, phase, cancellationToken).ConfigureAwait(false);
        }

        EmbeddedServer = null;
        freed |= StopEmbeddedUnlessKept(effective);
        if (!effective.EmbeddedLlmServer)
        {
            ForgetExtras(_embedded?.StopExtras() ?? []);   // the switch off (later on 2026-09-29): a multi-server botchat's extras go too, and an advisor's
        }

        if (docker)
        {
            // A chosen container (2026-10-02): started and its API waited for, after the embedded server let go (with Model › One local model on,
            // 2026-11-11, the review: off, it stays loaded behind); with Docker server one
            // at a time on the other chosen ones stop first. Whatever this connect freed is the switch's to settle (2026-11-11).
            Endpoint = await ResolveDockerAsync(effective, freed, phase, cancellationToken).ConfigureAwait(false);
            return Endpoint is { LiveUrl: not null } && await ConnectCoreAsync(effective, Endpoint, phase, cancellationToken).ConfigureAwait(false);
        }

        if (DockerEndpoint.IsDocker(effective.LlmUrl))
        {
            // Saved while the container was a Docker server; switched off or unticked, the URL stands for nothing, as the Claude CLI's.
            DiagnosticLog.Warn(Category, DockerServerText.SwitchedOffWarning);
            var blank = AppSettings.Copy(effective);
            blank.LlmUrl = "";
            blank.LlmModel = "";
            effective = blank;
        }

        if (ClaudeCliEndpoint.IsClaudeCli(effective.LlmUrl))
        {
            if (_claudeCliOffered(effective))
            {
                // The Claude CLI (2026-09-30) is asked nothing: its process starts at the first turn, with that turn's prompt and tools.
                Endpoint = ClaudeCliEndpointOf(effective.LlmModel);
                return await ConnectCoreAsync(effective, Endpoint, phase, cancellationToken).ConfigureAwait(false);
            }

            // Saved while it was offered; switched off (or the CLI gone) the URL stands for nothing, as the Anthropic API's.
            DiagnosticLog.Warn(Category, ClaudeCliText.NotOfferedWarning);
            var blank = AppSettings.Copy(effective);
            blank.LlmUrl = "";
            blank.LlmModel = "";
            effective = blank;
        }

        Endpoint = await _probe.ResolveAsync(effective, cancellationToken).ConfigureAwait(false);
        return Endpoint is not null && await ConnectCoreAsync(effective, Endpoint, phase, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// A server on this computer (2026-10-26): not a container's sentinel, not the embedded model, and not one that leaves this machine's GPU
    /// alone (<see cref="DockerEndpoint.LeavesTheGpuAlone"/>): loopback, <c>localhost</c>, a <c>.localhost</c> name, or this machine's name. A
    /// LAN address of this computer counts as another machine, as there.
    /// </summary>
    private static bool OnThisComputer(Uri baseUrl) =>
        !DockerEndpoint.IsDocker(baseUrl) && !EmbeddedEndpoint.IsEmbedded(baseUrl) && !DockerEndpoint.LeavesTheGpuAlone(baseUrl);

    /// <summary>
    /// Whether <paramref name="effective"/>'s URL is a server on this computer typed out (2026-11-11, the review): not blank (a scan), not a
    /// sentinel, and <see cref="OnThisComputer"/>. Its connect's clears spare the container that may be it.
    /// </summary>
    private static bool TypedOnThisComputer(AppSettingsData effective)
    {
        if (string.IsNullOrWhiteSpace(effective.LlmUrl) || DockerEndpoint.IsDocker(effective.LlmUrl) || EmbeddedEndpoint.IsEmbedded(effective.LlmUrl)
            || ClaudeCliEndpoint.IsClaudeCli(effective.LlmUrl))
        {
            return false;
        }

        try
        {
            return OnThisComputer(LlmEndpoint.NormalizeBaseUrl(effective.LlmUrl));
        }
        catch (Exception ex) when (ex is ArgumentException or UriFormatException)
        {
            return false;
        }
    }

    /// <summary>
    /// The embedded model's endpoint (2026-09-29): the catalog model <c>Model › Model ID</c> names, else the first installed one,
    /// started on the embedded server. The endpoint's base is the sentinel (<see cref="EmbeddedEndpoint.BaseUrl"/>, what the
    /// user sees), its <see cref="LlmEndpoint.LiveUrl"/> the loopback port it listens on and its key the start's own.
    /// A start that fails is logged as an error and leaves an endpoint with no live URL — the screen then knows which
    /// model was meant, and no client is built. Null when there is no embedded model to start at all.
    /// </summary>
    private async Task<LlmEndpoint?> ResolveEmbeddedAsync(AppSettingsData effective, Action<string>? phase, CancellationToken cancellationToken)
    {
        EmbeddedServer = null;
        if (_embedded is null || !EmbeddedEndpoint.Offered)
        {
            DiagnosticLog.Error(Category, EmbeddedUnavailable);
            return null;
        }

        var model = EmbeddedModelFor(effective.LlmModel);
        if (model is null)
        {
            string id = (effective.LlmModel ?? "").Trim();
            DiagnosticLog.Error(Category, id.Length == 0 ? EmbeddedLlmText.NoneInstalled
                : EmbeddedModelCatalog.Find(id, _embedded.Catalog) is { } known ? NotInstalledOrOutdated(known)
                : EmbeddedLlmText.UnknownModel(id));
            return null;
        }

        // Another model about to load (2026-09-30, the user's ask): the old one's name leaves the hint row now, not when the new
        // one is up. The trailer reads Endpoint live, and the connect's spinner redraws it each frame. The same model, a
        // /reasoning pick's quiet reconnect, keeps it, since that start returns at once. Since 2026-11-11 (the review) only when the hint
        // row shows that model: back from another server to a model kept loaded behind it, the other server's name goes too.
        if (!EmbeddedEndpoint.IsEmbedded(Endpoint?.BaseUrl) || !RunsModel(model))
        {
            Endpoint = null;
        }

        try
        {
            // The main session's load: every chosen container stops, the GPU's memory settles, then the spinner says the model again.
            // With Model › One local model off (2026-11-10) nothing is cleared: the containers run beside it.
            Func<CancellationToken, Task>? beforeLoad = !effective.LlmOneLocalModel ? null : token => _clearedAll ? Task.CompletedTask
                : ClearGpuAsync(effective, embedded: true, server: null, spareNames: [], settle: true, phase, EmbeddedLlmText.StartingLabel(model), token);
            var info = await _embedded.StartAsync(model, effective, phase, cancellationToken, beforeLoad).ConfigureAwait(false);
            EmbeddedServer = info;
            Volatile.Write(ref _fitNote, info.FitNote);
            return EmbeddedEndpointOf(info);
        }
        catch (EmbeddedLlmException ex)
        {
            // The kill switch's (2026-10-01) is the user's own act: said, never an error.
            DiagnosticLog.Write(ex.Killed ? DiagnosticLevel.Info : DiagnosticLevel.Error, Category, ex.Message);
            return new LlmEndpoint(EmbeddedEndpoint.BaseUrl, model.Id, LlmEndpoint.DefaultApiKey, EmbeddedNotRunningSource);
        }
    }

    /// <summary>
    /// A chosen container's endpoint (2026-10-02): every other chosen container stopped (with <c>Docker containers one at a time</c> on), this
    /// one started and waited for (<see cref="IDockerServers.SwitchToAsync"/>, told <paramref name="freed"/>: this connect freed the GPU).
    /// Its run is kept before the switch and its live endpoint only after one that succeeded (2026-11-11, the review); the runs the switch
    /// stopped are dropped. The base is the sentinel, its <see cref="LlmEndpoint.LiveUrl"/> the
    /// published port that answered; the model is <c>Model › Model ID</c> when the container lists it (or lists nothing), else the
    /// first it lists — a vLLM or SGLang container serves one — and the window is what the list published. A switch that
    /// fails is logged as an error and leaves an endpoint with no live URL, so no client is built.
    /// </summary>
    private async Task<LlmEndpoint> ResolveDockerAsync(AppSettingsData effective, bool freed, Action<string>? phase, CancellationToken cancellationToken)
    {
        string name = DockerEndpoint.ContainerOf(effective.LlmUrl)!;
        string? saved = string.IsNullOrWhiteSpace(effective.LlmModel) ? null : effective.LlmModel.Trim();
        if (!string.Equals(DockerEndpoint.ContainerOf(Endpoint?.BaseUrl), name, StringComparison.Ordinal))
        {
            // Another container about to load: the old one's name leaves the hint row now, as the embedded model's does. The hint row's
            // own container (2026-11-11, the review), not the one in use: back to one kept beside it, the other server's name goes too.
            Endpoint = null;
        }

        _dockerInUse = name;
        KeepRun(new DockerRun(name, effective, Live: null));
        _cleared = null;   // the switch changed what runs: the next local server's clear asks again
        var result = await _docker!.SwitchToAsync(name, effective, freed, phase, cancellationToken).ConfigureAwait(false);
        foreach (string stopped in result.Stopped)
        {
            ForgetRun(stopped);
        }

        if (!result.Ok)
        {
            DiagnosticLog.Error(Category, result.Error!);
            return new LlmEndpoint(DockerEndpoint.BaseUrl(name), saved ?? LlmEndpoint.FallbackModelId, KeyAt(DockerEndpoint.BaseUrl(name)), DockerServerText.NotRunningSource);
        }

        var listed = result.Models.ModelIds;
        DockerServedModel = listed.Count == 1 ? listed[0] : null;
        ShownDockerEngine = result.Engine;
        string model = saved is not null && (listed.Count == 0 || listed.Contains(saved, StringComparer.Ordinal)) ? saved
            : listed.Count > 0 ? listed[0] : saved ?? LlmEndpoint.FallbackModelId;
        var window = result.Models.ModelsJson is { } json ? ContextLengthProbe.ParseModelsWindow(json, model) : null;
        var live = new LlmEndpoint(DockerEndpoint.BaseUrl(name), model, KeyAt(DockerEndpoint.BaseUrl(name)), DockerServerText.Source(name, result.Port), window) { LiveUrl = result.LiveUrl, OwnedBy = result.Models.OwnedBy };
        KeepRun(new DockerRun(name, effective, live));
        return live;
    }

    /// <summary>
    /// Whether a connect under <paramref name="effective"/> keeps the chosen container in use running (2026-10-10, the user's call): its
    /// URL is a server that leaves this machine's GPU alone (<see cref="DockerEndpoint.LeavesTheGpuAlone"/>) and is offered — a Claude Code,
    /// Anthropic or OpenAI URL switched off connects as a blank URL does, and a blank URL scans this machine's ports, where the
    /// container's own would be found. It shields only the GPU's clear (2026-11-11, the review, <see cref="StopsBefore"/>): a container
    /// switched off or unticked still stops, and a pick of another container still stops it under <c>Docker containers one at a time</c>.
    /// </summary>
    private bool KeepsDocker(AppSettingsData effective)
    {
        if (string.IsNullOrWhiteSpace(effective.LlmUrl) || DockerEndpoint.IsDocker(effective.LlmUrl) || EmbeddedEndpoint.IsEmbedded(effective.LlmUrl))
        {
            return false;
        }

        if (ClaudeCliEndpoint.IsClaudeCli(effective.LlmUrl))
        {
            return _claudeCliOffered(effective);
        }

        Uri url;
        try
        {
            url = LlmEndpoint.NormalizeBaseUrl(effective.LlmUrl);
        }
        catch (Exception ex) when (ex is ArgumentException or UriFormatException)
        {
            return false;
        }

        return ClaudeApi.IsClaudeApi(url) ? ClaudeApi.Offered(effective)
            : OpenAIApi.IsOpenAIApi(url) ? OpenAIApi.Offered(effective)
            : Llm.Hosted.HostedProviders.For(url) is { } hosted ? Llm.Hosted.HostedProviders.Offered(effective, hosted)   // 2026-12-11: switched off, the URL counts as blank
            : DockerEndpoint.LeavesTheGpuAlone(url);
    }

    /// <summary>
    /// Whether a connect under <paramref name="effective"/> to another server keeps the embedded model loaded (2026-11-10, the user's ask):
    /// <c>Model › One local model</c> off and <c>Embedded servers enabled</c> on. The switch off still stops a running model (its row: "a
    /// running one stops"): that stop is the switch's, not the GPU's.
    /// </summary>
    private static bool KeepsEmbedded(AppSettingsData effective) => !effective.LlmOneLocalModel && effective.EmbeddedLlmServer;

    /// <summary>
    /// Stops the embedded model for a connect elsewhere unless <see cref="KeepsEmbedded"/> keeps it (2026-11-11, the review: one rule for the
    /// two sites). True when it stopped one, so the GPU was just freed.
    /// </summary>
    private bool StopEmbeddedUnlessKept(AppSettingsData effective)
    {
        if (_embedded?.Running is null || KeepsEmbedded(effective))
        {
            return false;
        }

        _embedded.Stop();
        return true;
    }

    /// <summary>
    /// Whether the embedded model <paramref name="model"/> is the one running (2026-11-11, the review: <see cref="ResolveEmbeddedAsync"/>'s
    /// same-model check, shared): a start of it loads nothing unless its launch changed.
    /// </summary>
    private bool RunsModel(EmbeddedModel? model) =>
        model is not null && _embedded?.Running?.ModelId is { } running && string.Equals(running, model.Id, StringComparison.OrdinalIgnoreCase);

    /// <summary><see cref="RunsModel(EmbeddedModel)"/> for the model <paramref name="effective"/>'s <c>Model › Model ID</c> names.</summary>
    private bool RunsModel(AppSettingsData effective) => RunsModel(EmbeddedModelFor(effective.LlmModel));

    /// <summary>This run's containers as they stand (<see cref="_dockerRuns"/>).</summary>
    private DockerRun[] Runs => Volatile.Read(ref _dockerRuns);

    /// <summary>Whether this run has any container it believes running.</summary>
    private bool HasRuns => Runs.Length > 0;

    /// <summary>The names of this run's containers with a live server: those a bot may link (<see cref="LinkAsync(AppSettingsData, CancellationToken)"/>'s set), so a bot's load spares them.</summary>
    private List<string> LinkableRuns() => [.. Runs.Where(run => run.Live is { LiveUrl: not null }).Select(run => run.Name)];

    /// <summary>The run of the container in use, or null.</summary>
    private DockerRun? InUseRun => _dockerInUse is { } inUse ? Runs.FirstOrDefault(run => string.Equals(run.Name, inUse, StringComparison.Ordinal)) : null;

    /// <summary>Adds <paramref name="run"/>, or replaces the run of its name where it stands.</summary>
    private void KeepRun(DockerRun run)
    {
        lock (_dockerRunsLock)
        {
            var runs = Runs;
            int at = Array.FindIndex(runs, r => string.Equals(r.Name, run.Name, StringComparison.Ordinal));
            var next = runs.ToArray();
            if (at >= 0)
            {
                next[at] = run;
            }
            else
            {
                next = [.. runs, run];
            }

            Volatile.Write(ref _dockerRuns, next);
        }
    }

    /// <summary>A container of this run is no more (stopped, or left whatever the engine says): its run goes, and the one in use with it.</summary>
    private void ForgetRun(string name)
    {
        lock (_dockerRunsLock)
        {
            Volatile.Write(ref _dockerRuns, Runs.Where(r => !string.Equals(r.Name, name, StringComparison.Ordinal)).ToArray());
            if (string.Equals(_dockerInUse, name, StringComparison.Ordinal))
            {
                _dockerInUse = null;
            }
        }
    }

    /// <summary>None of this run's containers runs any more (the engine answered nothing, the exit).</summary>
    private void ForgetRuns()
    {
        lock (_dockerRunsLock)
        {
            Volatile.Write(ref _dockerRuns, []);
            _dockerInUse = null;
        }
    }

    /// <summary>
    /// This run's containers <paramref name="effective"/> no longer offers (2026-11-10; every run, not only the one in use, since 2026-11-11):
    /// Docker servers switched off (or no switcher), or the container unticked. Their stop runs whatever <c>Model › One local model</c> says (the
    /// <c>DockerServers</c> doc: "Off while one is in use, the reconnect stops it"). On a Mac no run ever exists: nothing offers a container there.
    /// A run kept through a profile switch is none of these (2026-11-14, the user's call on the review's #30): the new profile's list, or its
    /// Docker servers off, never stops the old profile's containers.
    /// </summary>
    private IReadOnlyList<string> SwitchedOffRuns(AppSettingsData effective) =>
        Runs.Where(run => _docker is null || (!run.Kept && !DockerEndpoint.Offers(effective, run.Name))).Select(run => run.Name).ToList();

    /// <summary>
    /// Another profile was loaded (2026-11-14, the user's call on the review's #30): every container this run started is kept running through
    /// the switch, whatever the new profile uses or offers (<see cref="DockerRun.Kept"/>). The screen calls it before the new profile's
    /// connect, only for a real switch; a pull into the loaded profile or a reset of it is a settings change like any other.
    /// </summary>
    public void ProfileSwitched()
    {
        lock (_dockerRunsLock)
        {
            Volatile.Write(ref _dockerRuns, Runs.Select(run => run with { Kept = true }).ToArray());
        }
    }

    /// <summary>
    /// What a connect stops before it (2026-11-11, the review of the one-local-model change: one policy for its three sites): null for every
    /// chosen container (<c>Model › One local model</c> on, and the server not one <paramref name="keepsDocker"/> keeps them behind), else only
    /// <see cref="SwitchedOffRuns"/>, possibly none.
    /// </summary>
    private IReadOnlyList<string>? StopsBefore(AppSettingsData effective, bool keepsDocker) =>
        effective.LlmOneLocalModel && !keepsDocker ? null : SwitchedOffRuns(effective);

    /// <summary>
    /// What a clear did (2026-11-11, the review): <see cref="All"/> when it stopped every chosen container, sparing none, with no server's,
    /// no <c>only</c> and no failure (a connect then asks the engine nothing more, <see cref="_clearedAll"/>); <see cref="Any"/> when it
    /// stopped at least one, so the GPU was just freed.
    /// </summary>
    private readonly record struct GpuClear(bool All, bool Any);

    /// <summary>How long an engine that answered nothing goes unasked (2026-10-26, the review's R21): one pipe wait a minute at most.</summary>
    internal static readonly TimeSpan EngineDownWait = TimeSpan.FromSeconds(60);

    /// <summary>
    /// The one clear of the GPU (2026-10-26, the review of 12729c54, the user's call: it replaces the owned leave, which knew only the
    /// container this run switched to, and the leftover sweep, which listed the engine apart). Its callers decide what it stops
    /// (<see cref="StopsBefore"/>, the profile switch's spare, a bot's load under <c>Model › One local model</c>). Every active chosen container
    /// stops, from one list of the engine's (<see cref="IDockerServers.ClearAsync"/>): the names of the profile now (while Docker servers are
    /// offered) and of the settings each of this run's containers was switched to under (a profile switch's new list may not name it,
    /// 2026-10-02), so "only chosen containers are ever touched" still holds; with <paramref name="only"/> (2026-11-11, the review) only those
    /// names, none spared, and never "all". Spared: <paramref name="spareNames"/>, and for <paramref name="server"/>, a server on this
    /// computer, the container that may <i>be</i> it (publishing its port, or on the <c>host</c> network). <paramref name="settle"/> waits
    /// the post-stop delay when a model loads next. One of this run's containers, stopped, is logged as left (one <paramref name="switchedOff"/>
    /// names: because the settings no longer offer it, 2026-11-21, by name, so a <c>/profile reset --all</c> under <c>Model › One local model</c>,
    /// whose clear stops every chosen one, no longer says another server was picked); any other is kept for <see cref="TakeLeftoverStopped"/> as it stops, so an
    /// Esc keeps what happened. An engine that answers nothing (Docker Desktop not running: nothing on the GPU) is a debug line and goes unasked
    /// for <see cref="EngineDownWait"/>; a container that won't stop is a warning, and what called goes on. After it the spinner says
    /// <paramref name="resume"/> again, if the clear said anything.
    /// </summary>
    private async Task<GpuClear> ClearGpuAsync(AppSettingsData effective, bool embedded, Uri? server, IReadOnlyCollection<string> spareNames, bool settle, Action<string>? phase, string? resume, CancellationToken cancellationToken, IReadOnlyList<string>? only = null, IReadOnlyCollection<string>? switchedOff = null)
    {
        if (_docker is null)
        {
            return default;
        }

        var names = only?.ToList() ?? ClearNames(effective);
        if (names.Count == 0)
        {
            return default;
        }

        if (only is not null)
        {
            spareNames = [];
        }

        // The container in use, unspared, is left whatever the engine says (2026-10-02: the old leave's rule; an engine that answers nothing
        // runs no container); with only, when it is among them (2026-11-11), so a switch-off stop of a run kept beside it never forgets it.
        // The runs as the clear starts (2026-11-11): one a main session's switch adds meanwhile is never taken for this clear's own.
        var runs = Runs;
        string? owned = _dockerInUse;
        bool leaves = owned is not null && server is null && !spareNames.Contains(owned, StringComparer.Ordinal)
            && (only is null || only.Contains(owned, StringComparer.Ordinal));
        if (_engineDownAt is { } down && _time.GetUtcNow() - down < EngineDownWait)
        {
            if (leaves)
            {
                ForgetRuns();
            }

            return default;
        }

        string key = ClearKey(names);
        if (server is not null && _cleared is { } cleared && cleared.Names == key && cleared.Url == server.AbsoluteUri)
        {
            return default;
        }

        var leftovers = new List<string>();
        bool told = false;
        Action<string>? tell = phase is null ? null : text =>
        {
            told = true;
            phase(text);
        };

        var request = new DockerClear(names, InUseRun?.Settings ?? _effective, settle) { SpareNames = spareNames, SparePort = server?.Port };
        try
        {
            var result = await _docker.ClearAsync(request, tell, StoppedOne, cancellationToken).ConfigureAwait(false);
            if (result.EngineError is { } error)
            {
                // No engine, no container running: every run is gone (2026-11-11), as the one in use was before. A spared one is kept.
                if (leaves)
                {
                    ForgetRuns();
                }

                _engineDownAt = _time.GetUtcNow();
                DiagnosticLog.Debug(Category, DockerServerText.EngineDownLogLine(error));
                return default;
            }

            if (leaves && owned is not null)
            {
                ForgetRun(owned);   // left whatever the engine says; other runs it didn't list stay, and the next clear or the exit skips them
            }

            _engineDownAt = null;
            foreach (string failed in result.Errors)
            {
                DiagnosticLog.Warn(Category, failed);
            }

            if (server is not null)
            {
                _cleared = (key, server.AbsoluteUri);
            }

            return new GpuClear(All: only is null && server is null && spareNames.Count == 0 && result.Errors.Count == 0, Any: result.Stopped.Count > 0);
        }
        finally
        {
            if (leftovers.Count > 0)
            {
                DiagnosticLog.Info(Category, DockerServerText.LeftForThisComputer(leftovers, embedded));
                lock (_leftoverStopped)
                {
                    _leftoverStopped.Add(new DockerLeftover(leftovers, embedded));
                }
            }

            if (told && resume is not null)
            {
                phase!(resume);
            }
        }

        void StoppedOne(string name)
        {
            // One of this run's containers (as the clear started) is left, never a leftover (2026-11-11, the review), whichever it is.
            if (runs.Any(run => string.Equals(run.Name, name, StringComparison.Ordinal)))
            {
                ForgetRun(name);
                DiagnosticLog.Info(Category, switchedOff?.Contains(name, StringComparer.Ordinal) == true ? DockerServerText.SwitchedOffLeft([name]) : DockerServerText.Left([name]));
            }
            else
            {
                leftovers.Add(name);
            }
        }
    }

    /// <summary>
    /// A clear's names: those of <paramref name="effective"/> and of the loaded profile (a bot's load: its own profile's and the main one's)
    /// while Docker servers are offered under each, then the list each of this run's containers was switched to under (2026-11-11, the
    /// review: every run's, so a container kept beside the one in use is reached too).
    /// </summary>
    private List<string> ClearNames(AppSettingsData effective) =>
        (DockerOffered(effective) ? DockerEndpoint.ChosenNames(effective) : [])
            .Concat(DockerOffered(_effective) ? DockerEndpoint.ChosenNames(_effective) : [])
            .Concat(Runs.SelectMany(run => DockerEndpoint.ChosenNames(run.Settings)))
            .Distinct(StringComparer.Ordinal).ToList();

    private static string ClearKey(IEnumerable<string> names) => string.Join('\n', names);

    /// <summary>
    /// The chosen containers this run stopped though it never started them (2026-10-26, the user's call), each once: the screen and
    /// headless say them, then they are gone. A connect's, a bot's or an advisor's embedded load's, in the order they stopped; empty when none.
    /// </summary>
    public IReadOnlyList<DockerLeftover> TakeLeftoverStopped()
    {
        lock (_leftoverStopped)
        {
            var taken = _leftoverStopped.ToList();
            _leftoverStopped.Clear();
            return taken;
        }
    }

    /// <summary>The chosen container this session switched to and has not left (2026-10-02); null for none.</summary>
    public string? DockerInUse => _dockerInUse;

    /// <summary>
    /// This run's containers believed running, oldest first (2026-11-11, the review: with Docker containers one at a time off, several): what the
    /// exit stops and its spinner and close line name. Empty when none.
    /// </summary>
    public IReadOnlyList<string> DockerRunning => Runs.Select(run => run.Name).ToList();

    /// <summary>
    /// Whether the embedded model is loaded behind another server (2026-11-11, the review: one fact for the kill switch): running, while the
    /// session's endpoint isn't it. Only with <c>Model › One local model</c> off.
    /// </summary>
    public bool EmbeddedParked => EmbeddedServer is null && _embedded?.Running is not null && !EmbeddedEndpoint.IsEmbedded(Endpoint?.BaseUrl);

    /// <summary>
    /// The one model the chosen container listed at the last connect (2026-10-03, the user's ask): the screen saves it as
    /// <c>Model › Model ID</c>, so the setting names what the container serves rather than reading <c>(first listed)</c>. Null at
    /// the start of every connect, and after one to anything but a container that started and listed exactly one model (a
    /// failed switch, an empty list, several); the endpoint's own pick is unchanged by it.
    /// </summary>
    public string? DockerServedModel { get; private set; }

    /// <summary>
    /// The match word that made the connected Docker container a server (<c>sglang</c>, 2026-12-06, the user's ask), for /usage's model line;
    /// null at the start of every connect and on anything but a container that started.
    /// </summary>
    public string? ShownDockerEngine { get; private set; }

    /// <summary>
    /// The app's exit (2026-10-02): with <c>Docker containers stop on exit</c> on and this run having started a chosen container, the running
    /// ones stop. The names stopped; empty when the setting is off (the containers keep running, the default) or this run started none.
    /// </summary>
    public async Task<IReadOnlyList<string>> StopDockerAtExitAsync(AppSettingsData effective, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(effective);
        var runs = Runs;
        if (_docker is null || runs.Length == 0 || !effective.DockerServerStopOnExit)
        {
            return [];
        }

        // This run's containers, by the union of the lists each started under: the profile now loaded may not name them (2026-10-02), and a
        // leftover on those lists stops too. Every stop asked at once (2026-11-10): with Docker containers one at a time off several may run, and
        // the exit's budget covers one stop. The stops go by the caller's settings (2026-11-11, the review), so the timeout fits its budget.
        var names = runs.SelectMany(run => DockerEndpoint.ChosenNames(run.Settings)).Distinct(StringComparer.Ordinal).ToList();
        var left = await _docker.ClearAsync(new DockerClear(names, effective, Settle: false) { Together = true }, null, null, cancellationToken).ConfigureAwait(false);
        ForgetRuns();
        if (left.EngineError is { } down)
        {
            DiagnosticLog.Warn(Category, down);
        }

        foreach (string error in left.Errors)
        {
            DiagnosticLog.Warn(Category, error);
        }

        return left.Stopped;
    }

    /// <summary>
    /// The <c>/server</c> rows of the chosen containers (2026-10-02), in the chosen order, asked nothing but the engine's list:
    /// a stopped one is never probed. A name the engine no longer lists has a row too, its detail saying so. Pure.
    /// </summary>
    public static IReadOnlyList<LlmServer> DockerRows(DockerServerList list)
    {
        ArgumentNullException.ThrowIfNull(list);
        // An active container's row carries its host ports (2026-11-23), so a saved loopback address on one finds its row.
        return list.Chosen.Select(c => new LlmServer(DockerEndpoint.BaseUrl(c.Name), DockerEndpoint.ServerName, new ProbeResult(true, [], DockerServerText.RowDetail(c)))
            {
                HostPorts = DockerServerHost.Active(c) ? DockerServerHost.HostPortsOf(c) : [],
            })
            .Concat(list.Missing.Select(n => new LlmServer(DockerEndpoint.BaseUrl(n), DockerEndpoint.ServerName, new ProbeResult(false, [], DockerServerText.MissingDetail))))
            .ToList();
    }

    /// <summary>
    /// The scan's rows less the ones a running chosen container answers on (2026-10-02): its vLLM or SGLang port is found by the
    /// scan too, and its own row (the container's) is the one that switches to it and tracks it. Loopback rows only. Pure.
    /// </summary>
    public static IReadOnlyList<LlmServer> WithoutDockerPorts(IReadOnlyList<LlmServer> scanned, DockerServerList list)
    {
        ArgumentNullException.ThrowIfNull(scanned);
        ArgumentNullException.ThrowIfNull(list);
        var ports = list.Chosen.Where(DockerServerHost.Active).SelectMany(DockerServerHost.HostPortsOf).ToHashSet();
        return ports.Count == 0 ? scanned : scanned.Where(s => !(s.BaseUrl.IsLoopback && ports.Contains(s.BaseUrl.Port))).ToList();
    }

    /// <summary>
    /// The kill switch (Ctrl+Alt+Z, Ctrl+Alt+X until 2026-12-30; 2026-10-01, the user's ask): every embedded server killed at once
    /// (<see cref="IEmbeddedLlm.Kill"/>), from whatever task read the key — the session's own state is left for
    /// <see cref="EmbeddedUnloaded"/> on the screen's task. The ids of the models unloaded; empty when there were none (no
    /// embedded model here, or another server in use with none left loaded), and the screen then does nothing. With
    /// <c>Model › One local model</c> off (2026-11-10) the main model left loaded behind another server is among them.
    /// </summary>
    public IReadOnlyList<string> KillEmbedded()
    {
        var ids = _embedded?.Kill() ?? [];
        ForgetAllExtras();   // Kill names the starts, not the extras it stopped: every extra's clock goes (2026-12-05)
        return ids;
    }

    /// <summary>
    /// After <see cref="KillEmbedded"/>, on the screen's task: with the endpoint the embedded model's, the session lets it go
    /// — no endpoint (the hint row's model name goes), no assistant — so the next message says to pick a server, and
    /// <c>/server</c> loads a model again. The saved URL stays. Another endpoint (a botchat's extras were the ones killed, or,
    /// with <c>Model › One local model</c> off, the main model left loaded behind it, 2026-11-10) is left as it is.
    /// </summary>
    public void EmbeddedUnloaded()
    {
        if (Endpoint is not { } endpoint || !EmbeddedEndpoint.IsEmbedded(endpoint.BaseUrl))
        {
            return;
        }

        Reconnecting();
        EmbeddedServer = null;
        Endpoint = null;
    }

    /// <summary>
    /// The catalog model <paramref name="id"/> names when it is installed; with no id, the first installed one (so
    /// <c>--url embedded</c> alone runs something). Null when neither: an unknown id, a named model not installed, nothing installed.
    /// </summary>
    public EmbeddedModel? EmbeddedModelFor(string? id)
    {
        if (_embedded is null)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(id))
        {
            return EmbeddedModelCatalog.Find(id, _embedded.Catalog) is { } named && _embedded.State(named).IsInstalled ? named : null;
        }

        // The catalog files' own order (2026-12-11): an alias re-sorts the lists, never which model a blank Model › Model ID loads.
        return _embedded.Catalog.Where(m => _embedded.State(m).IsInstalled)
            .OrderBy(m => m.CatalogDisplay, StringComparer.Ordinal).ThenBy(m => m.Model.Bytes).FirstOrDefault();
    }

    /// <summary>
    /// The Claude CLI's endpoint (2026-09-30): the sentinel, the <c>--model</c> word (a blank one is
    /// <see cref="ClaudeCliEndpoint.DefaultModel"/>), no key, and the window every current model has until the CLI says its own.
    /// </summary>
    public static LlmEndpoint ClaudeCliEndpointOf(string? model) =>
        new(ClaudeCliEndpoint.BaseUrl, ClaudeCliEndpoint.ModelOf(model), "", ClaudeCliSource, new ContextLength(ClaudeCliEndpoint.DefaultContextWindow, ClaudeCliSource));

    /// <summary>Whether the Claude CLI is offered for <paramref name="effective"/> (2026-09-30): the switch on and the CLI found.</summary>
    public bool ClaudeCliOffered(AppSettingsData effective) => _claudeCliOffered(effective);

    /// <summary>The source phrase of the Claude CLI's endpoint and its window. Pinned.</summary>
    public const string ClaudeCliSource = "Claude Code";   // "Claude CLI" until 2026-10-09 (the user's ask)

    /// <summary>
    /// The Claude CLI's <c>/server</c> row (2026-09-30), asked nothing: its models are the <c>--model</c> aliases. None when
    /// it is not offered.
    /// </summary>
    public IReadOnlyList<LlmServer> ClaudeCliRows(AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        return _claudeCliOffered(effective)
            ? [new LlmServer(ClaudeCliEndpoint.BaseUrl, ClaudeCliEndpoint.ServerName, new ProbeResult(true, ClaudeCliEndpoint.Models, LlmEndpointProbe.ChatModels(ClaudeCliEndpoint.Models.Count)))]
            : [];
    }

    /// <summary>The source phrase of an embedded endpoint whose server did not start. Pinned.</summary>
    public const string EmbeddedNotRunningSource = "embedded, not running";

    /// <summary>The error when an embedded URL is set where no embedded model can run (another OS, a session without one). Pinned.</summary>
    public const string EmbeddedUnavailable = "The LLM URL names the embedded model, which is not available here (llama.cpp's Windows x64 builds only).";

    /// <summary>
    /// The <c>/server</c> rows of the embedded model (2026-09-29): one per installed catalog model, asked nothing — every
    /// catalog model, installed or not, until later that day, when the user asked for the installed ones alone: a download
    /// starts from the catalog on <c>/settings</c>' Embedded tab. None when no embedded model is offered — no service, not
    /// Windows x64, or <paramref name="effective"/>'s <c>Embedded servers enabled</c> off (2026-09-29) — or none is installed. A row's detail is
    /// its size alone (<see cref="EmbeddedLlmText.InstalledDetail"/>, 2026-12-06, the user's ask: every row is installed).
    /// </summary>
    public IReadOnlyList<LlmServer> EmbeddedRows(AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        if (_embedded is not { } embedded || !EmbeddedEndpoint.Offered || !effective.EmbeddedLlmServer)
        {
            return [];
        }

        // A copy the catalog has since replaced is listed too (2026-12-11, plan Item #5), its detail update and what the download takes.
        return embedded.Catalog.Where(model => embedded.State(model) is { IsInstalled: true } or { IsOutdated: true }).Select(model =>
        {
            var state = embedded.State(model);
            var result = new ProbeResult(true, [model.Id], state.IsOutdated
                ? EmbeddedLlmText.StateUpdate(embedded.BytesToDownload(model, effective.EmbeddedDrafter))
                : EmbeddedLlmText.InstalledDetail(model));
            return new LlmServer(EmbeddedEndpoint.BaseUrl, EmbeddedEndpoint.ServerName, result);
        }).ToList();
    }

    /// <summary>
    /// <see cref="Connect"/> over an endpoint already resolved, then — when neither the settings
    /// nor the server's model list named the window — the context probe's native tiers. What the
    /// screen's server pick and the session's own <see cref="ConnectAsync(AppSettingsData, CancellationToken)"/> both end in. With
    /// <c>Model › One local model</c> on, a server on this computer stops the running chosen containers first, the one that may be that server
    /// spared (2026-10-26, <see cref="ClearGpuAsync"/>; <see cref="TakeLeftoverStopped"/> says which this run never started); off
    /// (2026-11-10), only this run's containers no longer offered stop.
    /// </summary>
    public async Task<bool> ConnectAsync(AppSettingsData effective, LlmEndpoint endpoint, CancellationToken cancellationToken, Action<string>? phase = null)
    {
        // A scan's clear (DiscoverAsync) stopped them all: the pick's asks nothing more. Taken here, so it never outlives the pick.
        try
        {
            return await ConnectCoreAsync(effective, endpoint, phase, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _clearedAll = false;
        }
    }

    /// <summary>The endpoint connect's body (2026-10-26): the GPU's clear first, then the connect.</summary>
    private async Task<bool> ConnectCoreAsync(AppSettingsData effective, LlmEndpoint endpoint, Action<string>? phase, CancellationToken cancellationToken)
    {
        // An idle unload's stop still running behind the line (2026-12-02): the old server goes before anything connects.
        await IdleStopping.WaitAsync(cancellationToken).ConfigureAwait(false);
        ArgumentNullException.ThrowIfNull(endpoint);
        bool local = OnThisComputer(endpoint.BaseUrl);
        if (local && !_clearedAll)
        {
            // With Model › One local model off (2026-11-10), only this run's containers no longer offered stop first (2026-11-11, the review: the
            // /server pick's path too). Their servers run already: no settle. Not for a server that leaves the GPU alone (2026-10-10):
            // Claude Code, the hosted APIs, another machine's.
            if (!effective.LlmOneLocalModel && SwitchedOffRuns(effective) is { Count: > 0 } first)
            {
                await ClearGpuAsync(effective, embedded: false, server: null, spareNames: [], settle: false, phase, ConnectText.Connecting, cancellationToken, only: first, switchedOff: first).ConfigureAwait(false);
            }

            // With it on (2026-10-26, the user's call), every chosen container stops, the one in use too, unless it may be that server: a
            // side-by-side one serving the typed URL is spared (2026-11-11), and so is the one in use (2026-11-14, the user's call on the
            // review's #31: a scan row or a typed URL on its own port is that container; until then it stopped first, the row's own port
            // or not). One clear, sparing by port, so a stop of the one in use forgets it (StoppedOne). Once per server and list: a /model or
            // /reasoning reconnect to it asks nothing; coming back to it after another server asks again.
            if (effective.LlmOneLocalModel)
            {
                await ClearGpuAsync(effective, embedded: false, endpoint.BaseUrl, spareNames: [], settle: false, phase, ConnectText.Connecting, cancellationToken).ConfigureAwait(false);
            }
        }

        if (!local || !effective.LlmOneLocalModel)
        {
            // Off (2026-11-11, the review): turning the setting back on makes the next local connect ask the engine again.
            _cleared = null;
        }
        else if (_clearedAll && ClearNames(effective) is { Count: > 0 } names)
        {
            // A clear of them all in this connect (or the scan's before it) covers this server too: a reconnect to it asks nothing.
            _cleared = (ClearKey(names), endpoint.BaseUrl.AbsoluteUri);
        }

        if (!Connect(effective, endpoint))
        {
            return false;
        }

        DiagnosticLog.Info(Category, ConnectedLogLine(endpoint));
        if (Assistant?.Sampling is { IsEmpty: false } sampling)
        {
            DiagnosticLog.Info(Category, SamplingLogLine(sampling));
        }

        // The Anthropic API publishes its window on the model list or nowhere: none of the native tiers live on its host; the
        // OpenAI API's comes from the model table (2026-10-03, set at the connect). The Claude CLI's is the endpoint's own
        // (2026-09-30): no host to ask at all.
        // An embedded server is asked even with a configured figure (review #65): a loopback /props, its real n_ctx for /hf's and /server's rows.
        if ((_configuredContextLength <= 0 || EmbeddedEndpoint.IsEmbedded(endpoint.BaseUrl)) && _detectedContextLength is null
            && !ApiKeys.IsHostedApi(endpoint.BaseUrl) && !ClaudeCliEndpoint.IsClaudeCli(endpoint.BaseUrl))
        {
            _detectedContextLength = await _contextProbe.DetectAsync(endpoint.WireUrl, endpoint.ModelId, KeyFor(endpoint), cancellationToken).ConfigureAwait(false);
        }

        await DetectLlamaCppAsync(effective, endpoint, cancellationToken).ConfigureAwait(false);
        await LearnReasoningAsync(effective, endpoint, cancellationToken).ConfigureAwait(false);   // 2026-12-25: every server that can say, Docker, vLLM and SGLang too

        DiagnosticLog.Info(Category, ContextLength is { } window
            ? $"Context window: {window.Tokens.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} tokens ({window.Source})."
            : "Context window: unknown; /usage shows no percentage.");
        return true;
    }

    /// <summary>
    /// The discovery half of a connect for a blank URL, for a screen that lets the user choose:
    /// drops the current client and returns every server that answered under the settings' scan
    /// mode, in list order (<see cref="LlmEndpointProbe.DiscoverAllAsync"/>). <see cref="Endpoint"/>
    /// is null until <see cref="Connect"/> lands one. With <c>Model › One local model</c> on, the chosen containers stop before the scan
    /// (2026-10-02, the user's ask): a blank URL is another server, and after a profile switch the new list would not hide the old
    /// container's port — the scan would offer it, and the pick's own leave then stop the server just picked. Off (2026-11-10), only this
    /// run's containers no longer offered stop (<see cref="StopsBefore"/>).
    /// </summary>
    public async Task<IReadOnlyList<LlmServer>> DiscoverAsync(AppSettingsData effective, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(effective);
        Reconnecting();
        Endpoint = null;
        Remember(effective);
        _clearedAll = false;
        if (HasRuns && StopsBefore(effective, keepsDocker: false) is var stops && stops is not { Count: 0 })
        {
            // Its clear spares nothing: the pick's connect then asks the engine nothing more (_clearedAll, taken by that connect).
            // With Model › One local model off (2026-11-10) only this run's containers switched off or unticked stop here.
            _clearedAll = (await ClearGpuAsync(effective, embedded: false, server: null, spareNames: [], settle: false, phase: null, resume: null, cancellationToken, only: stops, switchedOff: stops ?? SwitchedOffRuns(effective)).ConfigureAwait(false)).All;
        }
        return await WithExtraRowsAsync(effective, _probe.DiscoverAllAsync(url => ApiKeys.For(effective, url), extra: null, ScanScope.Disabled, cancellationToken, effective.LlmServers), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// <c>/server</c>'s look-around: the saved servers that answer, plus <paramref name="extra"/> (the endpoint in use, when the list doesn't name
    /// it); no scan since 2026-12-11 (the user's call). The session stays as it is until a pick lands.
    /// </summary>
    public Task<IReadOnlyList<LlmServer>> ProbeServersAsync(AppSettingsData effective, Uri? extra, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(effective);
        return WithExtraRowsAsync(effective, _probe.DiscoverAllAsync(url => ApiKeys.For(effective, url), extra, ScanScope.Disabled, cancellationToken, effective.LlmServers), cancellationToken);
    }

    /// <summary>
    /// <c>Saved servers</c>' scan rows (2026-12-11, the user's ask: scanning is something you do there, never on its own): the usual ports under
    /// <paramref name="scope"/>, every server that answered (a 401 or 403 one too), in scan order, less the ports a running chosen Docker container
    /// answers on (<see cref="WithoutDockerPorts"/>: its own row is the one to use). No saved list goes in (the pane merges the finds itself), and
    /// the session is untouched.
    /// </summary>
    public async Task<IReadOnlyList<LlmServer>> ScanServersAsync(AppSettingsData effective, ScanScope scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(effective);
        var found = await _probe.DiscoverAllAsync(url => ApiKeys.For(effective, url), extra: null, scope, cancellationToken, saved: null).ConfigureAwait(false);
        if (DockerOffered(effective) && await _docker!.ListAsync(effective, cancellationToken).ConfigureAwait(false) is { Error: null } list)
        {
            found = WithoutDockerPorts(found, list);
        }

        return found;
    }

    /// <summary>
    /// The scan's servers, then the embedded model's rows (<see cref="EmbeddedRows"/>, 2026-09-29), then the Claude CLI's
    /// (<see cref="ClaudeCliRows"/>, 2026-09-30; last until 2026-12-18, the user's ask: first under Frontier, and so the one Esc at the startup
    /// picker lands on ahead of the APIs), then — while the Claude API is offered (<see cref="ClaudeApi.Offered"/>, 2026-09-27) — its row: asked for its model list with its own
    /// key alongside the scan, never scanned for, and listed whatever it answered (the row's detail then says why), so
    /// the switch and the key are all it takes to see it; then the OpenAI API's the same way (<see cref="OpenAIApi.Offered"/>,
    /// 2026-10-03), then Gemini's and OpenRouter's.
    /// </summary>
    private async Task<IReadOnlyList<LlmServer>> WithExtraRowsAsync(AppSettingsData effective, Task<IReadOnlyList<LlmServer>> scan, CancellationToken cancellationToken)
    {
        Task<ProbeResult>? claude = ClaudeApi.Offered(effective) ? _probe.ProbeAsync(ClaudeApi.BaseUrl, ClaudeApi.Key(effective), cancellationToken) : null;
        Task<ProbeResult>? openAI = OpenAIApi.Offered(effective)
            ? _probe.ProbeAsync(OpenAIApi.BaseUrl, OpenAIApi.Key(effective), cancellationToken, OpenAIApi.HeadersFor(effective, OpenAIApi.BaseUrl))
            : null;
        // Gemini, then OpenRouter (2026-12-11, the hosted-providers plan): each offered one asked with its own key alongside the scan, at the address in
        // use when that is one of its other version paths (Gemini's /v1beta), else at its own.
        var hosted = new List<(Llm.Hosted.HostedProvider Row, Uri Url, Task<ProbeResult> Probe)>();
        foreach (var row in Llm.Hosted.HostedProviders.All.Where(row => Llm.Hosted.HostedProviders.Offered(effective, row)))
        {
            Uri url = Llm.Hosted.HostedProviders.For(effective.LlmUrl) == row && SelfHostedServers.TryNormalize(effective.LlmUrl) is { } inUse ? inUse : row.BaseUrl;
            hosted.Add((row, url, _probe.ProbeAsync(url, Llm.Hosted.HostedProviders.Key(effective, row), cancellationToken)));
        }

        Task<DockerServerList>? docker = DockerOffered(effective) ? _docker!.ListAsync(effective, cancellationToken) : null;
        IReadOnlyList<LlmServer> scanned = await scan.ConfigureAwait(false);
        var dockerRows = new List<LlmServer>();
        if (docker is not null)
        {
            // The chosen containers (2026-10-02) after the scan's rows, the ports they answer on taken out of the scan's.
            var list = await docker.ConfigureAwait(false);
            if (list.Error is not null)
            {
                DiagnosticLog.Info(Category, "Docker servers: " + list.Error);
            }
            else
            {
                scanned = WithoutDockerPorts(scanned, list);
                dockerRows.AddRange(DockerRows(list));
            }
        }

        var servers = new List<LlmServer>(scanned);
        servers.AddRange(dockerRows);
        servers.AddRange(EmbeddedRows(effective));
        servers.AddRange(ClaudeCliRows(effective));
        if (claude is not null)
        {
            var result = await claude.ConfigureAwait(false);
            DiagnosticLog.Info(Category, $"{ClaudeApi.ServerName}: {result.Detail}.");
            servers.Add(LlmServer.From(ClaudeApi.BaseUrl, result));
        }

        if (openAI is not null)
        {
            var result = await openAI.ConfigureAwait(false);
            DiagnosticLog.Info(Category, $"{OpenAIApi.ServerName}: {result.Detail}.");
            servers.Add(LlmServer.From(OpenAIApi.BaseUrl, result));
        }

        foreach (var (row, url, probe) in hosted)
        {
            var result = await probe.ConfigureAwait(false);
            DiagnosticLog.Info(Category, $"{row.ServerName}: {result.Detail}.");
            servers.Add(LlmServer.From(url, result));
        }

        return servers;
    }

    /// <summary>
    /// One URL asked for its model list with <paramref name="key"/> (2026-12-09, Item #6): the editor's port search and the 401 question's try. Never
    /// throws.
    /// </summary>
    public Task<ProbeResult> ProbeWithKeyAsync(Uri url, string? key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(url);
        return _probe.ProbeAsync(url, key, cancellationToken);
    }

    /// <summary>The pending key offered to a server that wants one (<see cref="LlmEndpointProbe.TryPendingKeyAsync"/>, 2026-12-10, review #28, #68).</summary>
    public Task<(string Key, ProbeResult Result)?> TryPendingKeyAsync(AppSettingsData effective, Uri url, ProbeResult result, CancellationToken cancellationToken) =>
        _probe.TryPendingKeyAsync(effective, url, result, cancellationToken);

    /// <summary>One server asked by URL (<c>/server &lt;url&gt;</c>); the result says whether it answered.</summary>
    public async Task<LlmServer> ProbeServerAsync(Uri baseUrl, AppSettingsData effective, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(effective);
        var v1 = LlmEndpoint.NormalizeBaseUrl(baseUrl);
        var result = await _probe.ProbeAsync(v1, ApiKeys.For(effective, v1), cancellationToken, OpenAIApi.HeadersFor(effective, v1)).ConfigureAwait(false);
        return LlmServer.From(v1, result, SelfHostedServers.Find(effective.LlmServers, v1)?.Name);
    }

    /// <summary>
    /// The client half: builds the client and assistant over an endpoint already resolved (a
    /// picked or the first discovered server, through <see cref="LlmEndpointProbe.Endpoint"/>).
    /// Returns true when an assistant is ready; a factory failure is logged and leaves
    /// <see cref="Endpoint"/> set with no <see cref="Assistant"/>.
    /// </summary>
    public bool Connect(AppSettingsData effective, LlmEndpoint endpoint)
    {
        ArgumentNullException.ThrowIfNull(effective);
        ArgumentNullException.ThrowIfNull(endpoint);
        Reconnecting();
        Remember(effective);
        Endpoint = endpoint;

        // The Claude CLI's window is its models' (2026-09-30), whichever way its endpoint was built (a saved URL, a picked row);
        // the OpenAI API's the model table's (2026-10-03: its model list names none).
        _detectedContextLength = endpoint.PublishedContextLength
            ?? (ClaudeCliEndpoint.IsClaudeCli(endpoint.BaseUrl) ? new ContextLength(ClaudeCliEndpoint.DefaultContextWindow, ClaudeCliSource)
                : OpenAIApi.IsOpenAIApi(endpoint.BaseUrl) ? new ContextLength(OpenAIModelRules.ContextWindow(endpoint.ModelId), ContextLengthProbe.OpenAIModelTableSource)
                : Llm.Hosted.HostedProviders.For(endpoint.BaseUrl) is { } hosted ? new ContextLength(hosted.FallbackWindow, ContextLengthProbe.ProviderDefaultSource)   // 2026-12-11
                : null);
        if (!EmbeddedEndpoint.IsEmbedded(endpoint.BaseUrl))
        {
            // Another server picked (2026-09-29): the embedded one's memory is free again. With Model › One local model off (2026-11-10)
            // it stays loaded beside the new one; Ctrl+Alt+Z twice frees it. No switch follows here, so whether it stopped matters to no one.
            EmbeddedServer = null;
            StopEmbeddedUnlessKept(effective);
        }

        if (!ClaudeCliEndpoint.IsClaudeCli(endpoint.BaseUrl) && _claudeServer is { Running: true } claudeServer)
        {
            // Another server picked (2026-09-30): the Claude CLI's process goes; the session stays on disk for a pick back.
            claudeServer.Stop();
        }

        try
        {
            _client = _factory(Endpoint, Timeouts, default);
            if (EmbeddedEndpoint.IsEmbedded(endpoint.BaseUrl))
            {
                _client = new UseTracker(_client, _use);   // its requests are the idle unload's use (2026-11-16, #44)
            }

            Assistant = new Assistant(_client, History, Timeouts, time: _time, reasoning: ReasoningLevel.Resolve(effective)) { Meter = Meter, Sampling = ResolveSampling(effective), ProjectFileAsk = ProjectFileAsk, ResultCut = ResultCut, PublishSentEstimate = true };
            Assistant.SetWire(Endpoint?.BaseUrl, Endpoint?.ModelId);   // 2026-12-11: set where an assistant is made, so a bot's or an advisor's is right too
            IdleFromNow();
            return true;
        }
        catch (Exception ex)
        {
            DiagnosticLog.Error(Category, "Could not create the chat client: " + Llm.Assistant.Explain(ex));
            Disconnect();
            return false;
        }
    }

    /// <summary>
    /// A second assistant over this session's one client (<c>/botchat</c>, 2026-09-24, the user's call:
    /// every bot on the starting profile's server and model — <c>Botchat servers</c> <c>single</c> since 2026-09-25):
    /// <paramref name="history"/> its own, the timeouts and the reasoning effort the main assistant's as they stand, no
    /// tools yet (the caller sets a bot's, <see cref="BotChat.TurnTools"/>). Null while nothing is connected. The client stays this session's; nothing here is disposed with the assistant.
    /// </summary>
    public Assistant? CreateAssistant(ConversationHistory history)
    {
        ArgumentNullException.ThrowIfNull(history);
        if (_client is not { } client || Assistant is not { } main)
        {
            return null;
        }

        var made = new Assistant(client, history, Timeouts, time: _time, reasoning: main.Reasoning) { Sampling = main.Sampling };
        made.SetWire(Endpoint?.BaseUrl, Endpoint?.ModelId);
        return made;
    }

    /// <summary>
    /// An assistant for a side loop that answers through a tool (2026-12-11, the user's ask: the skill learner, the skill draft and the
    /// favorites suggestions got no answer on the Claude Code server, whose requests without a conversation id run as a one-shot with no
    /// tools). Off the Claude Code server it is <see cref="CreateAssistant(ConversationHistory)"/>'s, with no conversation id, and disposing it
    /// does nothing. On it, the assistant is over a client of its own (<see cref="ChatClientFor.Ephemeral"/>: a private process of its own,
    /// the tools offered over MCP) with the main assistant's reasoning and sampling, and a fresh conversation id for its requests
    /// (<see cref="Llm.Assistant.RequestAsync"/>'s <c>conversationId</c>); disposing it stops that process. Null while nothing is connected.
    /// </summary>
    public SideAssistant? CreateSideAssistant(ConversationHistory history)
    {
        ArgumentNullException.ThrowIfNull(history);
        if (_client is null || Assistant is not { } main || Endpoint is not { } endpoint)
        {
            return null;
        }

        if (!ClaudeCliEndpoint.IsClaudeCli(endpoint.BaseUrl))
        {
            return CreateAssistant(history) is { } shared ? new SideAssistant(shared, null, null) : null;
        }

        var client = _factory(endpoint, Timeouts, new ChatClientFor(null, Linked: true, Ephemeral: true));
        var made = new Assistant(client, history, Timeouts, time: _time, reasoning: main.Reasoning) { Sampling = main.Sampling };
        made.SetWire(endpoint.BaseUrl, endpoint.ModelId);
        return new SideAssistant(made, Guid.NewGuid().ToString("D"), client);
    }

    /// <summary>An assistant over a bot's own <paramref name="link"/> (<see cref="LinkAsync"/>): its client, timeouts, reasoning effort and sampling, no tools yet (the caller sets a bot's).</summary>
    public Assistant CreateAssistant(ConversationHistory history, BotLink link)
    {
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(link);
        var made = new Assistant(link.Client, history, link.Timeouts, time: _time, reasoning: link.Reasoning) { Sampling = link.Sampling };
        made.SetWire(link.Endpoint.BaseUrl, link.Endpoint.ModelId);
        return made;
    }

    /// <summary>
    /// A <c>/botchat</c> bot's own LLM (2026-09-25, the user's ask: <c>Botchat servers</c> <c>multi</c>) from its saved
    /// <paramref name="profile"/>: its URL, model, API key, timeouts and reasoning effort. A blank URL borrows the server
    /// this session is connected to (the user's call: no scan per bot) — with the profile's model, or this session's when
    /// that is blank too, and this session's API key while the profile keeps the default one — and asks it nothing. A URL
    /// of its own is asked for its model list once; one that does not answer (or is no URL) is a problem, and the bot sits
    /// the chat out (the user's call). Its model is the profile's, else the first its server lists. The caller disposes the link.
    /// </summary>
    public Task<(BotLink? Link, string? Problem)> LinkAsync(AppSettingsData profile, CancellationToken cancellationToken) =>
        LinkAsync(profile, BotEmbeddedMode.ParentServer, ExtraOwner.BotChat, cancellationToken);

    /// <summary>
    /// <see cref="LinkAsync(AppSettingsData, CancellationToken)"/> under <c>Botchat multi-embedded</c> (later on 2026-09-29, the
    /// user's ask): <paramref name="embeddedMode"/> says what a bot naming another embedded model than the running one gets —
    /// the running one, with <see cref="BotLink.SharedEmbedded"/> set for the warning, or an extra server of its own, held for
    /// <paramref name="owner"/> (2026-10-16: a botchat's end lets go of the bots' extras only, never an advisor's).
    /// <para>A reflection's link (2026-12-11, <c>Reflection › Profile</c>) sets two more. <paramref name="loadedModel"/>: on the chat's own local
    /// server (neither hosted nor Claude Code) the link takes the loaded model whatever the profile names — reflection never swaps models — and
    /// with the chat on the embedded server it asks for the chat's model, so a parked server reloads that one. <paramref name="ephemeral"/>:
    /// the client keeps no conversation (<see cref="ChatClientFor.Ephemeral"/>: on the Claude Code server a private process).</para>
    /// </summary>
    public async Task<(BotLink? Link, string? Problem)> LinkAsync(AppSettingsData profile, BotEmbeddedMode embeddedMode, ExtraOwner owner, CancellationToken cancellationToken, bool loadedModel = false, bool ephemeral = false)
    {
        ArgumentNullException.ThrowIfNull(profile);
        (string Wanted, string Running)? shared = null;
        bool borrowed = string.IsNullOrWhiteSpace(profile.LlmUrl);
        string? model = string.IsNullOrWhiteSpace(profile.LlmModel) ? null : profile.LlmModel.Trim();
        LlmEndpoint endpoint;
        if (string.IsNullOrWhiteSpace(profile.LlmUrl))
        {
            if (Endpoint is not { } starter)
            {
                return (null, BotLinkNoServer);
            }

            // The Anthropic API's key goes with its endpoint (2026-09-27): a borrowed Anthropic API is borrowed with it.
            // The profile's key decrypted first (2026-09-28): the file keeps it DPAPI-encrypted like the other two.
            // The embedded server's per-start key and its one model go with it too (2026-09-29). The profile's own key for that server is its own
            // LLM servers entry's (2026-12-09, Item #6), else the session's for it.
            string own = ApiKeys.For(profile, starter.BaseUrl);
            bool embedded = EmbeddedEndpoint.IsEmbedded(starter.BaseUrl);
            bool docker = DockerEndpoint.IsDocker(starter.BaseUrl);   // a chosen container (2026-10-02): its one model goes with it, as the embedded server's
            if ((embedded || docker) && starter.LiveUrl is null)
            {
                return (null, BotLinkNoServer);
            }

            string key = ApiKeys.IsHostedApi(starter.BaseUrl) || embedded ? starter.ApiKey
                : string.IsNullOrWhiteSpace(own) || own == LlmEndpoint.DefaultApiKey ? KeyAt(starter.BaseUrl) : own;
            bool local = !ApiKeys.IsHostedApi(starter.BaseUrl) && !ClaudeCliEndpoint.IsClaudeCli(starter.BaseUrl);
            string linkedModel = embedded || docker || (loadedModel && local) ? starter.ModelId : model ?? starter.ModelId;
            endpoint = starter with { ModelId = linkedModel, ApiKey = key, PublishedContextLength = null };
            if (Llm.Hosted.HostedProviders.For(starter.BaseUrl) is { } hosted)
            {
                // A borrowed hosted endpoint (2026-12-11, the hosted-providers plan): the starter's facts are its model's, so another model's come from
                // the provider's last list (none when it isn't in it), or an advisor's own reasoning level would be read against the wrong model.
                var facts = linkedModel == starter.ModelId && starter.HostedFacts is { } starterFacts ? starterFacts
                    : Llm.Hosted.HostedModels.Facts(hosted, _probe.LastList(hosted), linkedModel);
                endpoint = endpoint with { HostedFacts = facts, PublishedContextLength = facts.Window };
            }
        }
        else if (DockerEndpoint.IsDocker(profile.LlmUrl))
        {
            // A bot's own container (2026-10-02): only one this session runs is shared — bots and advisors never start or switch one.
            // Since 2026-11-11 (the review) any of this run's containers whose switch succeeded: the session's own server, one it kept running
            // behind a server that leaves the GPU alone (2026-10-10), or one kept beside it with Docker containers one at a time off.
            string wanted = DockerEndpoint.ContainerOf(profile.LlmUrl)!;
            var live = Runs.Where(run => run.Live is { LiveUrl: not null }).ToList();   // as LinkableRuns, which a bot's load spares
            if (live.Count == 0)
            {
                return (null, DockerServerText.BotNoneRunning);
            }

            if (live.FirstOrDefault(run => string.Equals(run.Name, wanted, StringComparison.Ordinal))?.Live is not { } running)
            {
                return (null, DockerServerText.BotOtherContainer(wanted, live.Select(run => run.Name).ToList()));
            }

            endpoint = running with { PublishedContextLength = null };
        }
        else if (ClaudeCliEndpoint.IsClaudeCli(profile.LlmUrl))
        {
            // A bot's own Claude CLI (2026-09-30): asked nothing, its requests asked beside the chat (one claude -p each).
            if (!_claudeCliOffered(profile))
            {
                return (null, ClaudeCliText.NotOfferedError);
            }

            endpoint = ClaudeCliEndpointOf(model);
        }
        else if (EmbeddedEndpoint.IsEmbedded(profile.LlmUrl))
        {
            // A reflection's link on the chat's own embedded server asks for the chat's model (2026-12-11): a parked server reloads it, never the profile's.
            string? wanted = loadedModel && Endpoint is { } chat && EmbeddedEndpoint.IsEmbedded(chat.BaseUrl) ? chat.ModelId : model;
            var (embedded, problem, sharing) = await LinkEmbeddedAsync(profile, wanted, embeddedMode, owner, cancellationToken).ConfigureAwait(false);
            if (embedded is null)
            {
                return (null, problem);
            }

            endpoint = embedded;
            shared = sharing;
        }
        else
        {
            Uri v1;
            try
            {
                v1 = LlmEndpoint.NormalizeBaseUrl(profile.LlmUrl);
            }
            catch (Exception ex) when (ex is ArgumentException or UriFormatException)
            {
                return (null, ex.Message);
            }

            string key = ApiKeys.For(profile, v1);
            var result = await _probe.ProbeAsync(v1, key, cancellationToken, OpenAIApi.HeadersFor(profile, v1)).ConfigureAwait(false);
            if (!result.Exists)
            {
                return (null, EmbeddedLlmText.DidNotAnswer(v1, result.Detail));
            }

            endpoint = LlmEndpointProbe.Endpoint(LlmServer.From(v1, result, SelfHostedServers.Find(profile.LlmServers, v1)?.Name), key, model, configured: true);
            if (loadedModel && Endpoint is { } chat && ReflectionProfile.UsesLoadedModel(endpoint, chat))
            {
                endpoint = endpoint with { ModelId = chat.ModelId };   // the chat's own local server: the loaded model (2026-12-11)
            }
        }

        var timeouts = LlmTimeouts.Resolve(profile);
        try
        {
            // The client is told the profile (2026-10-10): its own server takes its own caps and headers; a borrowed one the loaded profile's.
            // A link to the main host's own server (running, parked, or started by this link; never an extra, which has its own port) counts
            // its requests on the connection's one count, so the idle unload waits for them (2026-11-16, #44).
            var client = _factory(endpoint, timeouts, new ChatClientFor(borrowed ? null : profile, Linked: true, Ephemeral: ephemeral));
            if (EmbeddedEndpoint.IsEmbedded(endpoint.BaseUrl) && endpoint.LiveUrl is { } live)
            {
                if (_embedded?.Running is { } main && main.BaseUrl == live)
                {
                    client = new UseTracker(client, _use);
                }
                else if (_embedded?.Extras.FirstOrDefault(e => e.BaseUrl == live) is { } extra)
                {
                    client = new UseTracker(client, TrackExtra(extra));   // an extra's own count and clock (2026-12-05, feature idea #27)
                }
            }

            // The cards only on a local server (2026-12-08, review fix #13): the link's own URL, llama.cpp as detected when it is the main connection's
            // server; another self-hosted server is asked itself, with its own key (2026-12-11, review #7: a second llama-server never got the cards
            // nor the effort snap).
            bool onMain = Endpoint is { } mainEndpoint && mainEndpoint.WireUrl == endpoint.WireUrl;
            bool llama = onMain && LlamaCpp;
            if (!onMain && _samplingProbe is { } probe && !EmbeddedEndpoint.IsEmbedded(endpoint.BaseUrl) && !DockerEndpoint.IsDocker(endpoint.BaseUrl)
                && !ApiKeys.IsHostedApi(endpoint.BaseUrl) && !ClaudeCliEndpoint.IsClaudeCli(endpoint.BaseUrl))
            {
                llama = await probe.IsLlamaCppAsync(endpoint.WireUrl, endpoint.ApiKey, cancellationToken).ConfigureAwait(false);
            }

            if (llama && client is OpenAICompatibleChatClient linkClient)
            {
                linkClient.LlamaCpp = true;   // review fix #7: its reasoning estimate may ask /tokenize too
            }

            // The model's levels too (2026-12-25): the link's sampling mode, and the notices, go by the level in force.
            var levels = await LearnAnywhereAsync(client, endpoint, endpoint.ApiKey, named: !string.IsNullOrWhiteSpace(profile.LlmModel), lmStudio: false, cancellationToken).ConfigureAwait(false);
            return (new BotLink(client, endpoint, timeouts, ReasoningLevel.Resolve(profile),
                LlmSampling.Resolve(profile, endpoint.ModelId, CardsApplyTo(endpoint.BaseUrl, llama), ownOnly: Llm.Hosted.HostedProviders.For(endpoint.BaseUrl) is not null, levels)) { SharedEmbedded = shared }, null);
        }
        catch (Exception ex)
        {
            return (null, "could not create the chat client: " + Llm.Assistant.Explain(ex));
        }
    }

    /// <summary>
    /// A bot's link to the embedded server (2026-09-29): a bot whose profile names the running model, or none, uses the one
    /// running; with none running it starts the model its profile names (installed only: a botchat never downloads). A bot
    /// naming another model (refused until later on 2026-09-29, the user's ask) is <paramref name="mode"/>'s:
    /// <see cref="BotEmbeddedMode.ParentServer"/> gives it the running one and the pair for the warning,
    /// <see cref="BotEmbeddedMode.MultiServer"/> an extra server of its own (<see cref="IEmbeddedLlm.StartExtraAsync"/>). One
    /// link at a time (<see cref="_embeddedLinks"/>), so under parent-server the first embedded bot's model is the one that starts.
    /// </summary>
    private async Task<(LlmEndpoint? Endpoint, string? Problem, (string Wanted, string Running)? Shared)> LinkEmbeddedAsync(AppSettingsData profile, string? model, BotEmbeddedMode mode, ExtraOwner owner, CancellationToken cancellationToken)
    {
        // An idle unload's stop still running (2026-12-03, the review's #30, as ConnectCoreAsync waits): the old server goes before a link loads one.
        await IdleStopping.WaitAsync(cancellationToken).ConfigureAwait(false);
        if (_embedded is null || !EmbeddedEndpoint.Offered)
        {
            return (null, EmbeddedUnavailable, null);
        }

        if (!_embeddedEnabled)
        {
            // The loaded profile's switch governs the one server, whichever profile a bot comes from (2026-09-29).
            return (null, EmbeddedLlmText.SwitchedOffError, null);
        }

        await _embeddedLinks.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_embedded.Running is { } running)
            {
                if (model is null || string.Equals(model, running.ModelId, StringComparison.OrdinalIgnoreCase))
                {
                    return (EmbeddedEndpointOf(running), null, null);
                }

                if (mode == BotEmbeddedMode.ParentServer)
                {
                    return (EmbeddedEndpointOf(running), null, (DisplayOf(model), DisplayOf(running.ModelId)));
                }
            }

            var wanted = EmbeddedModelFor(model);
            if (wanted is null)
            {
                return (null, model is not null && EmbeddedModelCatalog.Find(model, _embedded.Catalog) is { } known ? NotInstalledOrOutdated(known) : EmbeddedLlmText.NoneInstalled, null);
            }

            try
            {
                // A bot's or an advisor's real load clears the GPU too (2026-10-26, the review's R14), under the loaded profile's list and the
                // bot's own, sparing every container of this run with a live server (2026-11-14, the review's #29): the main session still
                // talks to the one in use, and another bot may be linked to any of them (LinkAsync's set; no link is recorded). With LLM one
                // local model off (2026-11-10), as the loaded profile holds it now (the setting reconnects nothing), nothing is cleared. The live
                // settings are asked only when the clear could stop something (2026-11-11, the review): a switcher here and names to clear.
                Func<CancellationToken, Task>? clear = _docker is null || ClearNames(profile).Count == 0 || !(SettingsNow?.Invoke() ?? _effective).LlmOneLocalModel ? null : token =>
                    ClearGpuAsync(profile, embedded: true, server: null, spareNames: LinkableRuns(), settle: true, phase: null, resume: null, token);
                var info = mode == BotEmbeddedMode.MultiServer
                    ? await _embedded.StartExtraAsync(wanted, profile, owner, null, cancellationToken, clear).ConfigureAwait(false)
                    : await _embedded.StartAsync(wanted, profile, null, cancellationToken, clear).ConfigureAwait(false);
                return (EmbeddedEndpointOf(info), null, null);
            }
            catch (EmbeddedLlmException ex)
            {
                return (null, ex.Message, null);
            }
        }
        finally
        {
            _embeddedLinks.Release();
        }

        string DisplayOf(string id) => EmbeddedModelCatalog.Find(id, _embedded.Catalog)?.Display ?? id;
    }

    private static LlmEndpoint EmbeddedEndpointOf(EmbeddedServerInfo info) =>
        new(EmbeddedEndpoint.BaseUrl, info.ModelId, info.ApiKey, EmbeddedLlmText.Source(info)) { LiveUrl = info.BaseUrl };

    /// <summary>The key a probe of <paramref name="endpoint"/> carries: an embedded server's own per-start key, else the settings'.</summary>
    private string KeyFor(LlmEndpoint endpoint) => EmbeddedEndpoint.IsEmbedded(endpoint.BaseUrl) ? endpoint.ApiKey : KeyAt(endpoint.BaseUrl);

    /// <summary>
    /// The key a request to <paramref name="url"/> carries under the settings of the last connect: that server's own (2026-12-09, Item #6). The
    /// connected server is the chosen one (2026-12-11, review #14, #15): with Model › Server blank it carries the variable to its side requests too
    /// (<c>/props</c>, the model list), never another server.
    /// </summary>
    private string KeyAt(Uri url) =>
        ApiKeys.For(_effective, url, chosen: Endpoint is { } connected && ApiKeys.SameServer(connected.BaseUrl.AbsoluteUri, url.AbsoluteUri));

    /// <summary><see cref="LinkAsync"/>'s problem for a borrowed server while this session has none. Pinned.</summary>
    public const string BotLinkNoServer = "no LLM URL of its own and no server connected to borrow";

    /// <summary>What every later call needs from the settings a connect was made with.</summary>
    private void Remember(AppSettingsData effective)
    {
        // A kept run the list offers again is this profile's own from now on (2026-11-14, the review's #30): an untick, or Docker servers
        // turned off, after switching back stops it again.
        if (_docker is not null && Runs.Any(run => run.Kept && DockerEndpoint.Offers(effective, run.Name)))
        {
            lock (_dockerRunsLock)
            {
                Volatile.Write(ref _dockerRuns, Runs.Select(run => run.Kept && DockerEndpoint.Offers(effective, run.Name) ? run with { Kept = false } : run).ToArray());
            }
        }

        Timeouts = LlmTimeouts.Resolve(effective);
        _effective = effective;
        _configuredUrl = effective.LlmUrl ?? "";
        _configuredContextLength = effective.LlmContextLength;
        _embeddedEnabled = effective.EmbeddedLlmServer;
    }

    /// <summary>
    /// Asks the current endpoint (or the configured URL when nothing is connected) for its model
    /// list. Null when there is no URL to ask.
    /// </summary>
    public Task<ProbeResult?> ListModelsAsync(CancellationToken cancellationToken)
    {
        if (EmbeddedEndpoint.IsEmbedded(Endpoint?.BaseUrl) || (Endpoint is null && _embeddedEnabled && EmbeddedEndpoint.IsEmbedded(_configuredUrl)))
        {
            // The embedded model (2026-09-29): its list is the installed catalog models, asked of no server — a pick restarts
            // the one server with the other model.
            if (_embedded is not { } embedded)
            {
                return Task.FromResult<ProbeResult?>(null);
            }

            var installed = embedded.Catalog.Where(m => embedded.State(m).IsInstalled).Select(m => m.Id).ToList();
            string detail = EmbeddedLlmText.InstalledCount(installed.Count);
            return Task.FromResult<ProbeResult?>(new ProbeResult(installed.Count > 0, installed, detail));
        }

        if (ClaudeCliEndpoint.IsClaudeCli(Endpoint?.BaseUrl) || (Endpoint is null && _claudeCliOffered(_effective) && ClaudeCliEndpoint.IsClaudeCli(_configuredUrl)))
        {
            // The Claude CLI (2026-09-30): its list is the --model aliases, asked of no one.
            return Task.FromResult<ProbeResult?>(new ProbeResult(true, ClaudeCliEndpoint.Models, LlmEndpointProbe.ChatModels(ClaudeCliEndpoint.Models.Count)));
        }

        if (DockerEndpoint.IsDocker(Endpoint?.BaseUrl) || (Endpoint is null && DockerEndpoint.IsDocker(_configuredUrl)))
        {
            // A chosen container (2026-10-02): asked where it answered; not running, there is nothing to ask.
            // Its key is the docker:<name> entry's, not the live port's (2026-12-11, review #15): a keyed container listed its models with none.
            return Endpoint is { LiveUrl: { } live } container ? ProbeAsync(live, cancellationToken, KeyFor(container)) : Task.FromResult<ProbeResult?>(null);
        }

        Uri? url = Endpoint?.BaseUrl;
        if (url is null && !string.IsNullOrWhiteSpace(_configuredUrl) && !EmbeddedEndpoint.IsEmbedded(_configuredUrl) && !ClaudeCliEndpoint.IsClaudeCli(_configuredUrl))   // switched off: nothing to ask (2026-09-29)
        {
            try
            {
                url = LlmEndpoint.NormalizeBaseUrl(_configuredUrl);
            }
            catch (Exception ex) when (ex is ArgumentException or UriFormatException)
            {
                url = null;
            }
        }

        return url is null ? Task.FromResult<ProbeResult?>(null) : ProbeAsync(url, cancellationToken);
    }

    private async Task<ProbeResult?> ProbeAsync(Uri url, CancellationToken cancellationToken, string? key = null) =>
        await _probe.ProbeAsync(url, key ?? KeyAt(url), cancellationToken, OpenAIApi.HeadersFor(_effective, url)).ConfigureAwait(false);

    /// <summary>
    /// The models an advisor's <paramref name="saved"/> settings would answer on (2026-11-22, an advisor's Change the model, the user's
    /// ask), as <c>/model</c> lists the session's: <see cref="LinkAsync(AppSettingsData, BotEmbeddedMode, ExtraOwner, CancellationToken)"/>'s
    /// branches in its order, so the list is the link's. A blank URL borrows this session's server: its own list, unless it runs one model
    /// (embedded or a Docker container), which the advisor gets whatever it saves. Its own Docker container likewise. Claude Code's aliases;
    /// the installed embedded models; any other URL asked with the advisor's own key and headers. Never both halves null.
    /// </summary>
    public async Task<(ProbeResult? Listed, string? Problem)> ListModelsForAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(saved);
        if (string.IsNullOrWhiteSpace(saved.LlmUrl))
        {
            if (Endpoint is not { } starter)
            {
                return (null, BotLinkNoServer);
            }

            bool one = EmbeddedEndpoint.IsEmbedded(starter.BaseUrl) || DockerEndpoint.IsDocker(starter.BaseUrl);
            if (one)
            {
                return (null, starter.LiveUrl is null ? BotLinkNoServer : Advisors.AdvisorText.ModelListBorrowedOne);
            }

            return await ListModelsAsync(cancellationToken).ConfigureAwait(false) is { } listed ? (listed, null) : (null, BotLinkNoServer);
        }

        if (DockerEndpoint.IsDocker(saved.LlmUrl))
        {
            return (null, Advisors.AdvisorText.ModelListDockerOne);   // the link shares the running container as it is: nothing asked
        }

        if (ClaudeCliEndpoint.IsClaudeCli(saved.LlmUrl))
        {
            return _claudeCliOffered(saved)
                ? (new ProbeResult(true, ClaudeCliEndpoint.Models, LlmEndpointProbe.ChatModels(ClaudeCliEndpoint.Models.Count)), null)
                : (null, Advisors.AdvisorText.ModelListClaudeNotOffered);
        }

        if (EmbeddedEndpoint.IsEmbedded(saved.LlmUrl))
        {
            // Refused where LinkEmbeddedAsync refuses: none can run here, or the loaded profile's switch is off.
            if (_embedded is not { } embedded || !EmbeddedEndpoint.Offered)
            {
                return (null, Advisors.AdvisorText.ModelListNoEmbedded);
            }

            if (!_embeddedEnabled)
            {
                return (null, EmbeddedLlmText.SwitchedOffError);
            }

            var installed = embedded.Catalog.Where(m => embedded.State(m).IsInstalled).Select(m => m.Id).ToList();
            string detail = EmbeddedLlmText.InstalledCount(installed.Count);
            return (new ProbeResult(installed.Count > 0, installed, detail), null);
        }

        Uri v1;
        try
        {
            v1 = LlmEndpoint.NormalizeBaseUrl(saved.LlmUrl);
        }
        catch (Exception ex) when (ex is ArgumentException or UriFormatException)
        {
            return (null, ex.Message);
        }

        var result = await _probe.ProbeAsync(v1, ApiKeys.For(saved, v1), cancellationToken, OpenAIApi.HeadersFor(saved, v1)).ConfigureAwait(false);
        return result.Exists ? (result, null) : (null, EmbeddedLlmText.DidNotAnswer(v1, result.Detail));
    }

    /// <summary>
    /// The model an advisor's <paramref name="saved"/> settings would answer on, where that is known without asking a server (2026-11-22,
    /// the user's screenshot of a Docker advisor's <c>default model</c>): <see cref="LinkAsync(AppSettingsData, BotEmbeddedMode, ExtraOwner, CancellationToken)"/>'s
    /// branches, read and never acted on. Null where only a server could say (a URL with no model saved) or the link would fail: Claude Code
    /// its profile doesn't offer, or an embedded model that can't run here or is switched off (2026-11-23, review #36). A Docker advisor and a
    /// borrowed one-model server keep their running model: only their list can't be shown, the link works.
    /// </summary>
    public string? LinkedModelOf(AppSettingsData saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        string? model = string.IsNullOrWhiteSpace(saved.LlmModel) ? null : saved.LlmModel.Trim();
        if (string.IsNullOrWhiteSpace(saved.LlmUrl))
        {
            if (Endpoint is not { } starter)
            {
                return null;
            }

            bool one = EmbeddedEndpoint.IsEmbedded(starter.BaseUrl) || DockerEndpoint.IsDocker(starter.BaseUrl);
            return one ? (starter.LiveUrl is null ? null : starter.ModelId) : model ?? starter.ModelId;
        }

        if (DockerEndpoint.IsDocker(saved.LlmUrl))
        {
            string? wanted = DockerEndpoint.ContainerOf(saved.LlmUrl);
            return Runs.FirstOrDefault(run => run.Live is { LiveUrl: not null } && string.Equals(run.Name, wanted, StringComparison.Ordinal))?.Live?.ModelId;
        }

        if (ClaudeCliEndpoint.IsClaudeCli(saved.LlmUrl))
        {
            return _claudeCliOffered(saved) ? ClaudeCliEndpoint.ModelOf(model) : null;
        }

        if (EmbeddedEndpoint.IsEmbedded(saved.LlmUrl))
        {
            if (_embedded is null || !EmbeddedEndpoint.Offered || !_embeddedEnabled)
            {
                return null;
            }

            if (_embedded.Running is { } running)
            {
                // Under Advisors › Embedded mode parent-server (the default) the link shares the running model whatever is saved.
                BotChatMultiEmbedded.TryParse((SettingsNow?.Invoke() ?? _effective).AdvisorEmbedded, out var mode);
                return model is null || mode == BotEmbeddedMode.ParentServer ? running.ModelId : model;
            }

            return model ?? EmbeddedModelFor(null)?.Id;   // the one the link would start: the first installed
        }

        return model;
    }

    /// <summary>The skill-learning reflection now running, if one is (<see cref="StartLearning"/>); the screen never awaits it here.</summary>
    public Task<SkillLearnResult>? Learning { get; private set; }

    /// <summary>Whether a reflection is still running: one at a time, the next qualifying turn skips.</summary>
    public bool IsLearning => Learning is { IsCompleted: false };

    /// <summary>
    /// Starts <paramref name="job"/> over the current assistant in the background, under a token
    /// linked to <paramref name="appToken"/> that <see cref="Disconnect"/> (every reconnect, the
    /// dispose) cancels first — so a request never races the client's disposal. Null with no
    /// assistant or while one still runs (<see cref="IsLearning"/>). The task never faults:
    /// <see cref="SkillLearner.RunAsync"/> answers <see cref="SkillLearnOutcome.Cancelled"/> or
    /// <see cref="SkillLearnOutcome.Failed"/> instead.
    /// </summary>
    public Task<SkillLearnResult>? StartLearning(Func<Assistant, CancellationToken, Task<SkillLearnResult>> job, CancellationToken appToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        if (Assistant is not { } assistant || IsLearning)
        {
            return null;
        }

        _learningCts?.Dispose();
        var cts = CancellationTokenSource.CreateLinkedTokenSource(appToken);
        _learningCts = cts;
        Learning = Task.Run(() => job(assistant, cts.Token), CancellationToken.None);
        _ = Learning.ContinueWith(_ => IdleFromNow(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);   // a confirm ask held it, no request in flight (#44)
        return Learning;
    }

    /// <summary>Cancels the running reflection, if any, without waiting for it: the request aborts and the job answers cancelled.</summary>
    public void CancelLearning()
    {
        if (_learningCts is { } cts && IsLearning)
        {
            VoiceSession.SafeCancel(cts);
        }
    }

    /// <summary>The session-title request now running, if one is (<see cref="StartTitling"/>).</summary>
    public Task? Titling { get; private set; }

    /// <summary>Whether a title request is still running: one at a time, its own slot beside the reflection's.</summary>
    public bool IsTitling => Titling is { IsCompleted: false };

    /// <summary>
    /// <see cref="StartLearning"/>'s shape for the model-written session title (2026-09-18): the
    /// job runs over the current assistant under a token <see cref="Disconnect"/> cancels first,
    /// in its own slot so a reflection never blocks it or is blocked by it. Null with no assistant
    /// or while one still runs. The job must never fault: it writes the store or leaves the first
    /// line standing.
    /// </summary>
    public Task? StartTitling(Func<Assistant, CancellationToken, Task> job, CancellationToken appToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        if (Assistant is not { } assistant || IsTitling)
        {
            return null;
        }

        _titlingCts?.Dispose();
        var cts = CancellationTokenSource.CreateLinkedTokenSource(appToken);
        _titlingCts = cts;
        Titling = Task.Run(() => job(assistant, cts.Token), CancellationToken.None);
        return Titling;
    }

    public void CancelTitling()
    {
        if (_titlingCts is { } cts && IsTitling)
        {
            VoiceSession.SafeCancel(cts);
        }
    }

    /// <summary>
    /// A connect or a discovery drops the client it had: logged, then <see cref="Disconnect"/>. The
    /// exit's dispose drops one too, silently — the run's closing lines are the loop's, and headless
    /// has its console echo back by then.
    /// </summary>
    private void Reconnecting()
    {
        if (_client is not null && Endpoint is { } previous)
        {
            DiagnosticLog.Debug(Category, DisconnectedLogLine(previous));
        }

        Volatile.Write(ref _idleUnloaded, null);   // any connect, discovery or kill supersedes an unloaded model (2026-11-16, #44)
        Disconnect();
    }

    private void Disconnect()
    {
        RetireIdle();
        CancelLearning();
        CancelTitling();
        Assistant = null;
        _client?.Dispose();
        _client = null;
        _detectedContextLength = null;
        _serverSampling = null;
        LlamaCpp = false;
    }

    /// <summary>
    /// Whether the connected server was detected as llama.cpp (2026-12-08, review fixes #13 and #7): its <c>/props</c> answered as
    /// llama.cpp's (<see cref="ServerSamplingSource.LlamaProps"/>, asked once at the connect, or read with the context window's
    /// <see cref="ContextLengthProbe.LlamaPropsSource"/> or the <c>/sampling</c> pane's server defaults). False until then and after a reconnect.
    /// </summary>
    public bool LlamaCpp { get; private set; }

    /// <summary>
    /// Whether the built-in sampling cards apply to the connected server (2026-12-08, review fix #13, the user's call: local servers only):
    /// <see cref="CardsApplyTo"/> over the endpoint and <see cref="LlamaCpp"/>.
    /// </summary>
    public bool CardsApply => Endpoint is { } endpoint && CardsApplyTo(endpoint.BaseUrl, LlamaCpp);

    /// <summary>
    /// Whether the cards apply on <paramref name="baseUrl"/> (2026-12-08, review fix #13): the embedded server and a Docker server always
    /// (the app started both, the user's own models), a self-hosted server only when <paramref name="llamaCpp"/>; a hosted API never.
    /// </summary>
    public static bool CardsApplyTo(Uri? baseUrl, bool llamaCpp) =>
        baseUrl is not null && (EmbeddedEndpoint.IsEmbedded(baseUrl) || DockerEndpoint.IsDocker(baseUrl)
            || (llamaCpp && !ApiKeys.IsHostedApi(baseUrl) && !ClaudeCliEndpoint.IsClaudeCli(baseUrl)));

    /// <summary>The connected model's sampling under <paramref name="effective"/>, the cards only where <see cref="CardsApply"/> (2026-12-08, review fix #13).</summary>
    public LlmSampling ResolveSampling(AppSettingsData effective) =>
        LlmSampling.Resolve(effective, Endpoint?.ModelId, CardsApply, ownOnly: Llm.Hosted.HostedProviders.For(Endpoint?.BaseUrl) is not null, Assistant?.ReasoningChoices);

    // The llama.cpp check of a connect (2026-12-08, review fixes #13 and #7): a self-hosted server whose context window came from /props
    // is llama.cpp already; else /props is asked once (the sampling probe's tier). A hit re-resolves the sampling, so the card goes out
    // from the first turn, and lets the client ask /tokenize.
    private async Task DetectLlamaCppAsync(AppSettingsData effective, LlmEndpoint endpoint, CancellationToken cancellationToken)
    {
        if (EmbeddedEndpoint.IsEmbedded(endpoint.BaseUrl) || DockerEndpoint.IsDocker(endpoint.BaseUrl) || ApiKeys.IsHostedApi(endpoint.BaseUrl)
            || ClaudeCliEndpoint.IsClaudeCli(endpoint.BaseUrl))
        {
            return;
        }

        bool llama = _detectedContextLength?.Source == ContextLengthProbe.LlamaPropsSource
            || (_samplingProbe is { } probe && await probe.IsLlamaCppAsync(endpoint.WireUrl, KeyFor(endpoint), cancellationToken).ConfigureAwait(false));
        if (llama && Endpoint == endpoint)
        {
            MarkLlamaCpp(effective);
        }
    }

    // The server reads as llama.cpp: the session, its client and its assistant's sampling follow.
    private void MarkLlamaCpp(AppSettingsData effective)
    {
        if (LlamaCpp)
        {
            return;
        }

        LlamaCpp = true;
        DiagnosticLog.Debug(Category, "The server is llama.cpp (/props): the sampling cards apply and /tokenize may count the thinking.");
        if (_client is OpenAICompatibleChatClient client)
        {
            client.LlamaCpp = true;
        }

        if (Assistant is { } assistant)
        {
            var next = ResolveSampling(effective);
            LogSamplingChange(assistant.Sampling, next);
            assistant.Sampling = next;
        }
    }

    /// <summary>
    /// The connected model's sampling defaults as the server reports them (2026-09-28, for the <c>/sampling</c> pane's
    /// <c>(server)</c> values): asked once per endpoint and model and kept until a reconnect (<see cref="ServerSamplingProbe"/>). Null
    /// while nothing is connected, over the Anthropic API or the OpenAI API (no sampling goes there), with no probe, or when the server said
    /// nothing.
    /// </summary>
    public async Task<ServerSampling?> ServerSamplingAsync(AppSettingsData effective, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(effective);
        if (_samplingProbe is null || Endpoint is not { } endpoint || ApiKeys.IsHostedApi(endpoint.BaseUrl) || ClaudeCliEndpoint.IsClaudeCli(endpoint.BaseUrl))
        {
            return null;
        }

        string key = string.Join('|', endpoint.WireUrl.AbsoluteUri, endpoint.ModelId);
        if (_serverSampling is { } cached && cached.Key == key)
        {
            return cached.Found;
        }

        var found = await _samplingProbe.DetectAsync(endpoint.WireUrl, endpoint.ModelId, KeyFor(endpoint), cancellationToken).ConfigureAwait(false);
        if (!cancellationToken.IsCancellationRequested)
        {
            _serverSampling = (key, found);
        }

        if (found is { Source: ServerSamplingSource.LlamaProps } && Endpoint == endpoint)
        {
            MarkLlamaCpp(effective);   // 2026-12-08, review fix #13: the pane's /props read says llama.cpp too
        }

        return found;
    }

    /// <summary>The connect's line in the log: <c>Connected: LLM: http://… model=… (probed)</c> — <see cref="ConnectedLine"/> after the word. Pinned.</summary>
    public static string ConnectedLogLine(LlmEndpoint endpoint) => "Connected: " + ConnectedLine(endpoint);

    /// <summary>
    /// The log line after <see cref="ConnectedLogLine"/> when the connected model has sampling set (2026-09-28), and whenever the resolved
    /// sampling changes (2026-12-07): the mode and the card in parentheses, <c>Sampling (thinking, card Qwen3.8): temperature 1 · top_p 0.95 ·
    /// top_k 20</c>, or <c>Sampling (no thinking): …</c> with no card's value in it. Pinned.
    /// </summary>
    public static string SamplingLogLine(LlmSampling sampling)
    {
        ArgumentNullException.ThrowIfNull(sampling);
        string mode = SamplingModes.Words(sampling.Mode);
        string card = sampling.Card is { } name ? "card " + name : "";
        string head = string.Join(", ", new[] { mode, card }.Where(p => p.Length > 0));
        return "Sampling" + (head.Length > 0 ? " (" + head + ")" : "") + ": " + sampling.Describe();
    }

    /// <summary>The log line when the sampling is cleared to nothing (2026-12-08, review fix #41): every field the server's again. Pinned.</summary>
    public const string SamplingClearedLogLine = "Sampling: the server's defaults";

    /// <summary>
    /// Logs <see cref="SamplingLogLine"/> for <paramref name="next"/> when it reads differently from <paramref name="previous"/>'s
    /// (2026-12-07: a <c>/sampling</c> save, the cards' switch, a turn's resolve); compared as text, since the extra body's dictionary
    /// compares by reference. An empty sampling logs nothing, as at the connect, unless it clears one that held values
    /// (<see cref="SamplingClearedLogLine"/>, 2026-12-08).
    /// </summary>
    public static void LogSamplingChange(LlmSampling? previous, LlmSampling next)
    {
        ArgumentNullException.ThrowIfNull(next);
        if (next.IsEmpty)
        {
            // 2026-12-08, review fix #41: a sampling cleared to nothing says so once, so the log never leaves the old values standing.
            if (previous is { IsEmpty: false })
            {
                DiagnosticLog.Info(Category, SamplingClearedLogLine);
            }

            return;
        }

        string line = SamplingLogLine(next);
        if (previous is null || previous.IsEmpty || !string.Equals(SamplingLogLine(previous), line, StringComparison.Ordinal))
        {
            DiagnosticLog.Info(Category, line);
        }
    }

    /// <summary>The client a reconnect drops (a profile switch, <c>/server</c>, a switch that reconnects): <c>Disconnected from http://… model=…</c>; the exit's dispose says nothing. Pinned.</summary>
    public static string DisconnectedLogLine(LlmEndpoint endpoint) => $"Disconnected from {endpoint.BaseUrl} model={endpoint.ModelId}";

    public void Dispose()
    {
        if (_embedded is { } embedded)
        {
            embedded.MainExited -= OnMainExited;
        }

        ForgetAllExtras();   // the extras' timers (2026-12-05); the exit stops the servers themselves

        // An idle unload's stop behind the line (2026-12-02) finishes before the exit goes on; the kill-on-close job would end the server anyway.
        try
        {
            IdleStopping.Wait(TimeSpan.FromSeconds(10));
        }
        catch (AggregateException)
        {
            // Logged where it failed.
        }

        Disconnect();
        _embeddedLinks.Dispose();
        _learningCts?.Dispose();
        _learningCts = null;
        _titlingCts?.Dispose();
        _titlingCts = null;
    }
}

/// <summary>
/// Whom a chat client is built for (2026-10-13, the user's ask: a Claude Code advisor beside a chat on the Claude Code server).
/// <see cref="Profile"/>: the linked profile whose own server it is, its caps and headers the client's; null for the loaded
/// profile (the main connect, and a link that borrows its server). <see cref="Linked"/>: a link's client (an advisor, a
/// <c>/botchat</c> bot), never the main one — on the Claude Code server it gets a process of its own, so it never stops the
/// chat's (<see cref="SidekickApp.ClaudeHostFor"/>). A struct, so <c>default</c> is the main chat.
/// <para><see cref="Ephemeral"/> (2026-12-11, a side loop with a tool on the Claude Code server, a reflection's link there): a short-lived
/// client whose conversation is never kept — on the Claude Code server its process is private (<c>--no-session-persistence</c>), so nothing
/// lands in the chat's session or the user's Claude Code session list. It implies <see cref="Linked"/>: a process of its own.</para>
/// </summary>
internal readonly record struct ChatClientFor(AppSettingsData? Profile, bool Linked, bool Ephemeral = false);

/// <summary>
/// A side loop's assistant (<see cref="LlmSession.CreateSideAssistant"/>, 2026-12-11): the assistant, the conversation id its requests carry
/// (null off the Claude Code server) and the client it owns (null when it is the session's). Disposing it disposes that client, which stops
/// its process.
/// </summary>
internal sealed class SideAssistant(Assistant assistant, string? conversationId, IChatClient? owned) : IDisposable
{
    public Assistant Assistant { get; } = assistant;

    /// <summary>What <see cref="Llm.Assistant.RequestAsync"/>'s <c>conversationId</c> takes for every request of the loop.</summary>
    public string? ConversationId { get; } = conversationId;

    public void Dispose() => owned?.Dispose();
}

/// <summary>
/// A <c>/botchat</c> bot's own LLM (<see cref="LlmSession.LinkAsync"/>, 2026-09-25): the client over its endpoint, and the
/// timeouts, reasoning effort and sampling of its profile (the sampling for the bot's own model, 2026-09-28). Owned by
/// the chat that made it, disposed when that chat ends.
/// </summary>
internal sealed class BotLink(IChatClient client, LlmEndpoint endpoint, LlmTimeouts timeouts, ReasoningEffort reasoning, LlmSampling? sampling = null) : IDisposable
{
    public IChatClient Client { get; } = client;

    public LlmEndpoint Endpoint { get; } = endpoint;

    public LlmTimeouts Timeouts { get; } = timeouts;

    public ReasoningEffort Reasoning { get; } = reasoning;

    /// <summary>The level in force on the link's model, for its notice: <c>on</c> for a <c>medium</c> on Gemma 4 (2026-12-25).</summary>
    public string ReasoningInForce => ReasoningLevel.Name(Reasoning) is var level && (Client.GetService(typeof(IReasoningClient)) as IReasoningClient)?.ReasoningChoices is { } choices
        ? choices.InForce(level).Word : level;

    public LlmSampling? Sampling { get; } = sampling;

    /// <summary>
    /// The embedded model the bot's profile named and the one it got instead (later on 2026-09-29, <c>Botchat multi-embedded</c>
    /// <c>parent-server</c>): for the warning; null when it got its own.
    /// </summary>
    public (string Wanted, string Running)? SharedEmbedded { get; init; }

    public void Dispose() => Client.Dispose();
}

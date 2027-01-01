using System.Globalization;
using NeonSidekick.Diagnostics;
using NeonSidekick.Settings;
using NeonSidekick.Speech;

namespace NeonSidekick.EmbeddedLlm;

/// <summary>
/// The embedded model as the rest of the app sees it (2026-09-29): the catalog and each model's state, installing and
/// removing, and the one server — started for a model under the settings, reused while nothing it depends on changed,
/// stopped when another server is chosen (with <c>Model › One local model</c> on; off, 2026-11-10, it stays loaded behind the other
/// server until Ctrl+Alt+Z, and another embedded model still replaces it). <see cref="EmbeddedLlmService"/> is the real one; the tests fake it. Beside it,
/// later on 2026-09-29 (the user's ask: <c>Botchat multi-embedded</c> <c>multi-server</c>), the extra servers a botchat starts
/// for the bots' other embedded models, one per model (<see cref="StartExtraAsync"/>, <see cref="StopExtras()"/>), and since
/// 2026-10-10 an advisor's under <c>Advisors › Embedded mode</c> <c>multi-server</c>; each held by the <see cref="ExtraOwner"/>s using it.
/// </summary>
public interface IEmbeddedLlm : IAsyncDisposable
{
    IReadOnlyList<EmbeddedModel> Catalog { get; }

    /// <summary><c>&lt;home&gt;/models/llm</c>, for <c>/about</c>.</summary>
    string ModelsDirectory { get; }

    /// <summary><c>&lt;home&gt;/llama</c>, for <c>/about</c>.</summary>
    string LlamaDirectory { get; }

    EmbeddedModelState State(EmbeddedModel model);

    /// <summary>
    /// What installing <paramref name="model"/> would download: its files not already on disk (2026-10-06: a shared projector or drafter counts
    /// nothing), the drafter only with <paramref name="drafter"/> (<c>Embedded drafter</c>, as the install fetches it; 2026-12-08, review fix #23).
    /// </summary>
    long BytesToDownload(EmbeddedModel model, bool drafter);

    /// <summary>How many files installing <paramref name="model"/> would download, as <see cref="BytesToDownload"/> counts them (2026-12-08, review fix #64).</summary>
    int FilesToDownload(EmbeddedModel model, bool drafter);

    /// <summary>What removing <paramref name="model"/> frees: its weights and the shared files no other model holds.</summary>
    long FreedBytes(EmbeddedModel model);

    /// <summary>The running server; null when none is up.</summary>
    EmbeddedServerInfo? Running { get; }

    /// <summary>The backend a start under <paramref name="effective"/> would use, and why.</summary>
    BackendChoice Backend(AppSettingsData effective);

    /// <summary>The main server stopped on its own once ready (2026-11-16, #44; never an extra's); on the process's exit thread.</summary>
    event Action<EmbeddedServerInfo>? MainExited;

    /// <summary>Whether the screen restarts a crashed main server at its next message (2026-11-16, #44): its error line says so only then.</summary>
    bool RestartsAfterCrash { get; set; }

    /// <summary>
    /// The biggest GPU's dedicated memory in bytes, the budget's own read (Metal's working set on a Mac); null when none was read
    /// (2026-11-16, plan lucid-roaming-lantern #43: the pickers' fit marks, read once at each open).
    /// </summary>
    long? GpuBytes();

    /// <summary>
    /// The metadata and tensor table of <paramref name="model"/>'s weights on disk (a split model's first part), for <c>/server</c>'s context cell
    /// (2026-12-06, the user's ask; 64 KB of bytes until 2026-12-11, when the read went past the tokenizer, plan Item #8); null for a model not
    /// installed or a file that can't be read. Read once per file per run (by path, size and write time); never the network.
    /// </summary>
    Gguf.GgufData? Gguf(EmbeddedModel model);

    /// <summary>
    /// The bytes of <paramref name="model"/>'s weights on disk that llama.cpp keeps in system memory, its input layer over every part
    /// (<see cref="NeonSidekick.Gguf.GgufReader.InputBytes"/>, 2026-12-11, plan Item #6: Qwen4's 11 GB of embeddings never reach the GPU); null for a
    /// model not installed or a table that can't be read, so the fit falls back to the catalog's number or the whole file.
    /// </summary>
    long? CpuBytes(EmbeddedModel model);

    /// <summary>
    /// Reads every installed model's header ahead, on a pool thread, so <see cref="Gguf"/> and <see cref="CpuBytes"/> answer from memory later
    /// (2026-12-12, the user's report: the first <c>/server</c> after a start paused seconds while the fit marks read 24 models' headers one after
    /// another on the screen's thread). It only warms the cache: nothing waits on it, a cancel stops it before the next file, and it never throws.
    /// The fakes keep this no-op.
    /// </summary>
    Task ReadLayoutsAheadAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>
    /// The loaded profile's measurements (2026-12-11, plan Items #3 and #7): the <c>fit</c> budget that loaded clean and the context each load got, per
    /// model and setup. The service is one per run and knows no profile, so the screen sets it as it binds a profile (and headless at its start); null
    /// (a bare service, the tests') saves nothing and <c>fit</c> starts at <see cref="EmbeddedVramBudget.FitStart"/>.
    /// </summary>
    EmbeddedFitMemory? FitMemory { get; set; }

    /// <summary>Each model's reasoning levels as its loads taught them (2026-12-25), home-wide; null (a bare fake) knows none.</summary>
    EmbeddedReasoningLevels? ReasoningLevels => null;

    /// <summary>What a start under <paramref name="effective"/> would download for the llama.cpp runtime first: 0 when it is installed.</summary>
    long RuntimeBytesToDownload(AppSettingsData effective);

    /// <summary>What <paramref name="backend"/>'s runtime would download: 0 when it is installed (2026-12-08, review fix #44: a partial's own backend).</summary>
    long RuntimeBytesToDownload(LlamaBackend backend);

    /// <summary>Installs the runtime <paramref name="effective"/> needs and then <paramref name="model"/>; a result, never a throw but the caller's cancel.</summary>
    Task<ModelResult> InstallAsync(EmbeddedModel model, AppSettingsData effective, Action<string>? phase, CancellationToken cancellationToken);

    /// <summary>
    /// Installs the runtime <paramref name="effective"/> needs alone (2026-12-07, a partial of it resumed from <c>/downloads</c>), or
    /// <paramref name="backend"/>'s when given (2026-12-08, review fix #44: a partial resumes its own backend, not the one in force now).
    /// </summary>
    Task<ModelResult> EnsureRuntimeAsync(AppSettingsData effective, Action<string>? phase, CancellationToken cancellationToken, LlamaBackend? backend = null);

    /// <summary>
    /// The server for <paramref name="model"/> under <paramref name="effective"/>, started if need be. Throws <see cref="EmbeddedLlmException"/>.
    /// <paramref name="beforeLoad"/> runs just before llama-server really (re)loads — never for the one running with the same launch
    /// (2026-10-26, the review's R33/R43: the session's Docker clear, so a reload for a changed launch frees the GPU too).
    /// </summary>
    Task<EmbeddedServerInfo> StartAsync(EmbeddedModel model, AppSettingsData effective, Action<string>? phase, CancellationToken cancellationToken, Func<CancellationToken, Task>? beforeLoad = null);

    /// <summary>Deletes <paramref name="model"/>'s files, stopping the server first when it has them loaded. Null on success, else why not.</summary>
    string? Remove(EmbeddedModel model);

    /// <summary>Reads your catalog again (Item #18): after an install from <c>/hf</c> or a Forget. A fake's catalog stays as set.</summary>
    void ReloadCatalog()
    {
    }

    /// <summary>
    /// The old projector or drafter a switch on the model page left (2026-12-11, the per-build choice): deleted unless another model on disk uses it, or
    /// recorded to go at a later catalog read when a running server holds it (<see cref="EmbeddedModels.DropUnusedShared"/>).
    /// </summary>
    SharedDrop DropUnusedShared(EmbeddedFile file);

    /// <summary>Stops the server, if any.</summary>
    void Stop();

    /// <summary>The extra servers running, in the order they started (later on 2026-09-29); empty when none is.</summary>
    IReadOnlyList<EmbeddedServerInfo> Extras { get; }

    /// <summary>The extra servers <paramref name="owner"/> holds (2026-10-16): the botchat glyph counts only the bots'.</summary>
    IReadOnlyList<EmbeddedServerInfo> ExtrasOf(ExtraOwner owner);

    /// <summary>
    /// An extra server for <paramref name="model"/> under <paramref name="effective"/> (a bot's or an advisor's own profile), beside
    /// the main one, held for <paramref name="owner"/>: the running extra of that model whatever its launch (its owner added), else
    /// one started on a host of its own. Throws <see cref="EmbeddedLlmException"/>, <see cref="EmbeddedLlmText.NotInstalled"/> for
    /// a model not on disk. <paramref name="beforeLoad"/> as <see cref="StartAsync"/>'s: only when an extra really loads.
    /// </summary>
    Task<EmbeddedServerInfo> StartExtraAsync(EmbeddedModel model, AppSettingsData effective, ExtraOwner owner, Action<string>? phase, CancellationToken cancellationToken, Func<CancellationToken, Task>? beforeLoad = null);

    /// <summary>Stops every extra server, whoever holds it, never the main one; the ones that were running.</summary>
    IReadOnlyList<EmbeddedServerInfo> StopExtras();

    /// <summary>
    /// <paramref name="owner"/> lets go of its extra servers (2026-10-16, the user's call: a botchat's end stopped an advisor's
    /// too); the ones no other owner still holds stop. The ones that stopped.
    /// </summary>
    IReadOnlyList<EmbeddedServerInfo> StopExtras(ExtraOwner owner);

    /// <summary>
    /// <paramref name="modelId"/>'s extra server stopped, every owner's hold dropped (2026-12-05, the extras' idle unload): <c>(info, false)</c>
    /// stopped; <c>(null, false)</c> not running, or running at another address than <paramref name="liveUrl"/> (2026-12-06, review #4: a newer
    /// server of the same model, started since the countdown began, is never the one stopped), or already stopping; <c>(null, true)</c> a start
    /// holds the extras' gate, so try again later. Never waits on the gate: the screen's idle line calls it. Since 2026-12-07 (review #61) it
    /// returns at once and the process ends on the pool (a stop can take seconds); the server is no longer listed from the call on.
    /// </summary>
    (EmbeddedServerInfo? Stopped, bool Busy) StopExtra(string modelId, Uri liveUrl);

    /// <summary>Whether a start, main or extra, is in progress — the runtime's download included (2026-10-01, for the kill switch).</summary>
    bool Starting { get; }

    /// <summary>
    /// The kill switch (Ctrl+Alt+Z, 2026-10-01, the user's ask: "immediately unload an embedded model"): every server, the
    /// main one and the extras, killed at once without waiting for a start in progress, which then throws with
    /// <see cref="EmbeddedLlmException.Killed"/> — never a CUDA to Vulkan fallback. The ids of the models it unloaded, running
    /// or loading — a model left loaded behind another server too (<c>Model › One local model</c> off, 2026-11-10); empty when there was
    /// nothing, which the screen reads as "another server with no model behind it: do nothing".
    /// </summary>
    IReadOnlyList<string> Kill();
}

/// <summary>
/// Who an extra embedded server is for (2026-10-16, the user's call): a <c>multi-server</c> botchat's bots or an advisor. One
/// model's extra may serve both; a botchat's end (<c>Botchat stop extra servers</c>) and <c>/botchat --kill</c> let go of the
/// bots' hold only, so an advisor's server is kept for its later calls.
/// </summary>
public enum ExtraOwner
{
    BotChat,
    Advisor,
}

/// <summary>
/// <see cref="IEmbeddedLlm"/> over <see cref="EmbeddedModels"/> and a <see cref="ILlamaServerHost"/>. A start installs the
/// runtime its backend needs (small, pinned, checked; never the model — that is the user's choice to download), builds
/// the <see cref="LlamaLaunch"/> from the settings, and asks the host. When <c>auto</c> chose CUDA and CUDA does not
/// start (a driver present but broken, a GPU the build does not know), it says so and tries Vulkan — and remembers,
/// so later starts in this run go to Vulkan directly instead of failing CUDA again first. A CUDA runtime that could not
/// be downloaded is not such a failure: it is reported as it is, and the next start tries CUDA again. Nor is a load
/// Embedded VRAM only refused (2026-10-01): the model did not fit, which Vulkan would not change. Nor is a start the kill
/// switch took (Ctrl+Alt+Z, later that day, <see cref="Kill"/>): whatever such a start throws is the kill's
/// (<see cref="EmbeddedLlmException.Killed"/>), and CUDA is not marked failed by it.
/// </summary>
public sealed class EmbeddedLlmService : IEmbeddedLlm
{
    private const string Category = "EmbeddedLlm";

    /// <summary>
    /// The least dedicated memory a GPU may report for Embedded VRAM only on Vulkan, in MiB (2026-10-01): an Intel integrated
    /// GPU reports about 128 MiB and an AMD APU its default carve-out of 512 MiB, both refused; an APU carve-out the user
    /// raised past it is real dedicated memory and passes. Pinned.
    /// </summary>
    public const int MinDedicatedVramMiB = 1024;

    private readonly EmbeddedModels _files;
    private readonly ILlamaServerHost _host;
    private readonly Func<string?, BackendChoice> _choose;
    private readonly Func<long?> _totalVram;
    private readonly Func<ILlamaServerHost> _extraHost;
    private readonly Func<string, bool>? _vcLoads;
    private readonly Func<EmbeddedServerInfo, CancellationToken, Task<EmbeddedPropsFacts?>>? _readProps;
    private readonly List<ExtraServer> _extras = [];
    private readonly Lock _extrasLock = new();
    private readonly SemaphoreSlim _extrasGate = new(1, 1);
    private bool _cudaFailed;

    /// <summary>One model's extra host and who holds it (2026-10-16); the owners only mean something while it runs, and a start onto a stopped host begins them afresh. Under <see cref="_extrasLock"/>.</summary>
    private sealed record ExtraServer(string ModelId, ILlamaServerHost Host)
    {
        public HashSet<ExtraOwner> Owners { get; } = [];

        /// <summary>
        /// The idle stop running on the pool (2026-12-07, review #61), completed when none is; it never faults. A start, a stop of every extra
        /// and the dispose wait for it before they touch the host again; until it completes the server is not listed.
        /// </summary>
        public Task Stopping { get; set; } = Task.CompletedTask;
    }

    // The kill switch (2026-10-01): the starts in progress, by model id, and how many kills there were — a start that saw
    // one since it began is the kill's, whatever it then threw.
    private readonly List<string> _starting = [];
    private readonly Lock _startingLock = new();
    private int _kills;

    // Gguf's reads, by path, size and write time (2026-12-06; the metadata and tensor table since 2026-12-11): a replaced file is read again.
    private readonly Dictionary<(string Path, long Length, DateTime Written), Gguf.GgufData?> _layouts = [];
    private readonly Lock _layoutsLock = new();

    // One read per file (2026-12-12): a lookup that meets the read-ahead on a file waits for that read, then finds it cached, never reads it beside it.
    private readonly Lock _layoutReadLock = new();

    /// <summary>The most of a weights file a layout read takes (2026-12-11): the tables end within a few MB past the tokenizer.</summary>
    public const long LayoutCapBytes = 64L << 20;

    /// <param name="files">The files: catalog, installs, runtimes.</param>
    /// <param name="host">The process host.</param>
    /// <param name="choose">The backend for a <c>Embedded backend</c> setting; <see cref="LlamaBackendDetect.Choose(string?)"/> when null.</param>
    /// <param name="totalVram">The biggest GPU's dedicated memory in bytes, for the VRAM budget (later on 2026-09-29); <see cref="Perf.GpuMemory.DedicatedBytes"/> when null.</param>
    /// <param name="extraHost">A host for an extra server (later on 2026-09-29, multi-server botchats); a new <see cref="LlamaServerHost"/> when null.</param>
    /// <param name="vcLoads">Stands in for the Visual C++ runtime's loader in a test (<see cref="App.VcRuntime"/>, 2026-11-04).</param>
    /// <param name="readProps">
    /// What a started server's <c>/props</c> reports: its context (2026-12-11, plan Item #7: <c>n_ctx</c>), saved in <see cref="FitMemory"/> for the rows,
    /// and its template's reasoning levels (2026-12-25), saved in <see cref="ReasoningLevels"/>; null reads nothing and saves neither. <see cref="Create"/> passes a <see cref="Llm.ContextLengthProbe"/> over its own loopback client; tests pass a stub.
    /// </param>
    public EmbeddedLlmService(EmbeddedModels files, ILlamaServerHost host, Func<string?, BackendChoice>? choose = null, Func<long?>? totalVram = null, Func<ILlamaServerHost>? extraHost = null, Func<string, bool>? vcLoads = null, Func<EmbeddedServerInfo, CancellationToken, Task<EmbeddedPropsFacts?>>? readProps = null)
    {
        _readProps = readProps;
        _files = files ?? throw new ArgumentNullException(nameof(files));
        ReasoningLevels = new EmbeddedReasoningLevels(files.ModelsDirectory);
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _choose = choose ?? LlamaBackendDetect.Choose;
        _totalVram = totalVram ?? Perf.GpuMemory.DedicatedBytes;
        _extraHost = extraHost ?? (() => new LlamaServerHost());
        _vcLoads = vcLoads;
        _host.Exited += info => MainExited?.Invoke(info);
    }

    public event Action<EmbeddedServerInfo>? MainExited;

    public bool RestartsAfterCrash
    {
        get => _host.RestartsAfterCrash;
        set => _host.RestartsAfterCrash = value;
    }

    /// <summary>The app's service: the real catalog and runtimes under the two folders, a download client with no timeout (gigabytes), the real host.</summary>
    /// <remarks>On a Mac (2026-10-07) it also sweeps, off the start's path, the servers an app that is gone left running (<see cref="LlamaRecords.Sweep"/>).</remarks>
    /// <param name="hfToken">The Hugging Face access token in force, asked at each request that needs it (2026-12-31, gated models: <see cref="HuggingFace.HfTokenHandler"/>); null for none.</param>
    public static EmbeddedLlmService Create(string embeddedModelsDirectory, string llamaDirectory, Func<string?>? hfToken = null)
    {
        if (OperatingSystem.IsMacOS())
        {
            _ = Task.Run(() => LlamaRecords.Sweep(llamaDirectory));
        }

        // The started server's own context (2026-12-11, Item #7): one loopback GET of /props, a short ceiling.
        var probe = new Llm.ContextLengthProbe(new HttpClient { Timeout = Timeout.InfiniteTimeSpan }, TimeSpan.FromSeconds(5));
        return new(
            new EmbeddedModels(embeddedModelsDirectory, llamaDirectory, HuggingFace.HfTokenHandler.Client(new HttpClient { Timeout = Timeout.InfiniteTimeSpan }, hfToken ?? (() => null))),
            new LlamaServerHost(),
            readProps: async (info, cancellationToken) => await probe.LlamaPropsAsync(info.BaseUrl, info.ApiKey, cancellationToken).ConfigureAwait(false) is { } props
                ? new EmbeddedPropsFacts(props.Window?.Tokens, props.Template)
                : null);
    }

    /// <inheritdoc/>
    public EmbeddedFitMemory? FitMemory { get; set; }

    /// <inheritdoc/>
    public EmbeddedReasoningLevels? ReasoningLevels { get; }

    public IReadOnlyList<EmbeddedModel> Catalog => _files.Catalog;

    /// <inheritdoc/>
    public void ReloadCatalog() => _files.ReloadCatalog();

    /// <inheritdoc/>
    public SharedDrop DropUnusedShared(EmbeddedFile file) => _files.DropUnusedShared(file);

    public string ModelsDirectory => _files.ModelsDirectory;

    public string LlamaDirectory => _files.LlamaDirectory;

    public EmbeddedServerInfo? Running => _host.Running;

    public EmbeddedModelState State(EmbeddedModel model) => _files.State(model);

    public Gguf.GgufData? Gguf(EmbeddedModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return _files.State(model).IsInstalled ? Layout(_files.WeightsPath(model), model.Id) : null;
    }

    public long? CpuBytes(EmbeddedModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (!_files.State(model).IsInstalled)
        {
            return null;
        }

        var tensors = new List<Gguf.GgufTensorInfo>();
        foreach (var spec in EmbeddedModelCatalog.WeightSpecs(_files.ModelsDirectory, model))
        {
            if (Layout(spec.Path, model.Id) is not { TensorsComplete: true } layout)
            {
                return null;
            }

            tensors.AddRange(layout.Tensors);
        }

        return NeonSidekick.Gguf.GgufReader.InputBytes(tensors);
    }

    /// <inheritdoc/>
    public Task ReadLayoutsAheadAsync(CancellationToken cancellationToken) =>
        // The token is not Task.Run's: one already cancelled there would fault the task instead of ending it quietly.
        Task.Run(() =>
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            int read = 0;
            foreach (var model in _files.Catalog)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return;
                }

                if (!_files.State(model).IsInstalled)
                {
                    continue;
                }

                foreach (var spec in EmbeddedModelCatalog.WeightSpecs(_files.ModelsDirectory, model))
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        return;
                    }

                    Layout(spec.Path, model.Id);
                    read++;
                }
            }

            DiagnosticLog.Debug(Category, EmbeddedLlmText.LayoutsReadAhead(read, watch.Elapsed));
        }, CancellationToken.None);

    /// <summary>One file's metadata and tensor table, read once per path, size and write time (a buffered read that seeks over the tokenizer's arrays).</summary>
    private Gguf.GgufData? Layout(string path, string id)
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists)
            {
                return null;
            }

            var key = (path, file.Length, file.LastWriteTimeUtc);
            lock (_layoutsLock)
            {
                if (_layouts.TryGetValue(key, out var held))
                {
                    return held;
                }
            }

            lock (_layoutReadLock)
            {
                lock (_layoutsLock)
                {
                    if (_layouts.TryGetValue(key, out var held))
                    {
                        return held;   // read meanwhile, by the read-ahead or another lookup
                    }
                }

                Gguf.GgufData? read;
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 64 * 1024))
                {
                    read = NeonSidekick.Gguf.GgufReader.Read(stream, LayoutCapBytes);
                }

                lock (_layoutsLock)
                {
                    _layouts[key] = read;
                }

                return read;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Debug(Category, "Couldn't read " + id + "'s header: " + ex.Message);
            return null;
        }
    }

    public long BytesToDownload(EmbeddedModel model, bool drafter) => _files.BytesToDownload(model, drafter);

    public int FilesToDownload(EmbeddedModel model, bool drafter) => _files.FilesToDownload(model, drafter);

    public long FreedBytes(EmbeddedModel model) => _files.FreedBytes(model);

    public BackendChoice Backend(AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        var choice = _choose(effective.EmbeddedBackend);
        return _cudaFailed && choice.Backend == LlamaBackend.Cuda && EmbeddedBackends.Forced(effective.EmbeddedBackend) is null
            ? new BackendChoice(LlamaBackend.Vulkan, "CUDA failed to start earlier")
            : choice;
    }

    public long RuntimeBytesToDownload(AppSettingsData effective) => _files.RuntimeBytesToDownload(Backend(effective).Backend);

    public long RuntimeBytesToDownload(LlamaBackend backend) => _files.RuntimeBytesToDownload(backend);

    public long? GpuBytes() => _totalVram();

    public async Task<ModelResult> InstallAsync(EmbeddedModel model, AppSettingsData effective, Action<string>? phase, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);

        // No download of a llama.cpp runtime or a model that can't run here (2026-11-04, the self-update plan's Visual C++ message).
        if (App.VcRuntime.MainMissing(_vcLoads))
        {
            return ModelResult.Failed(_files.WeightsPath(model), EmbeddedLlmText.InstallFailed(model, App.VcRuntimeText.Missing(App.VcRuntime.MainLibrary)));
        }

        var runtime = await _files.EnsureRuntimeAsync(Backend(effective).Backend, phase, cancellationToken).ConfigureAwait(false);
        if (!runtime.Ok)
        {
            return ModelResult.Failed(runtime.Path, EmbeddedLlmText.RuntimeFailed(runtime.Detail));
        }

        var installed = await _files.InstallAsync(model, phase, cancellationToken, drafter: effective.EmbeddedDrafter, connections: EmbeddedHfDownloadTypes.Connections(effective)).ConfigureAwait(false);
        return installed.Ok ? installed : ModelResult.Failed(installed.Path, EmbeddedLlmText.InstallFailed(model, installed.Detail));
    }

    public async Task<ModelResult> EnsureRuntimeAsync(AppSettingsData effective, Action<string>? phase, CancellationToken cancellationToken, LlamaBackend? backend = null)
    {
        ArgumentNullException.ThrowIfNull(effective);
        var runtime = await _files.EnsureRuntimeAsync(backend ?? Backend(effective).Backend, phase, cancellationToken).ConfigureAwait(false);
        return runtime.Ok ? runtime : ModelResult.Failed(runtime.Path, EmbeddedLlmText.RuntimeFailed(runtime.Detail));
    }

    public Task<EmbeddedServerInfo> StartAsync(EmbeddedModel model, AppSettingsData effective, Action<string>? phase, CancellationToken cancellationToken, Func<CancellationToken, Task>? beforeLoad = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(effective);
        if (_files.State(model) is { IsInstalled: false } state)
        {
            throw new EmbeddedLlmException(state.IsOutdated ? EmbeddedLlmText.Outdated(model) : EmbeddedLlmText.NotInstalled(model));
        }

        return StartOnHostAsync(_host, model, effective, phase, beforeLoad, cancellationToken);
    }

    public IReadOnlyList<EmbeddedServerInfo> Extras
    {
        get
        {
            lock (_extrasLock)
            {
                return _extras.Where(e => e.Stopping.IsCompleted).Select(e => e.Host.Running).OfType<EmbeddedServerInfo>().ToList();
            }
        }
    }

    public IReadOnlyList<EmbeddedServerInfo> ExtrasOf(ExtraOwner owner)
    {
        lock (_extrasLock)
        {
            return _extras.Where(e => e.Owners.Contains(owner) && e.Stopping.IsCompleted).Select(e => e.Host.Running).OfType<EmbeddedServerInfo>().ToList();
        }
    }

    public async Task<EmbeddedServerInfo> StartExtraAsync(EmbeddedModel model, AppSettingsData effective, ExtraOwner owner, Action<string>? phase, CancellationToken cancellationToken, Func<CancellationToken, Task>? beforeLoad = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(effective);
        if (_files.State(model) is { IsInstalled: false } state)
        {
            throw new EmbeddedLlmException(state.IsOutdated ? EmbeddedLlmText.Outdated(model) : EmbeddedLlmText.NotInstalled(model));
        }

        await _extrasGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // An idle stop still ending this model's server (review #61) finishes first, so the start never reads the dying one as running.
            // Only a holder of the gate sets a stop, so none starts meanwhile.
            Task stopping;
            lock (_extrasLock)
            {
                stopping = _extras.FirstOrDefault(e => string.Equals(e.ModelId, model.Id, StringComparison.OrdinalIgnoreCase))?.Stopping ?? Task.CompletedTask;
            }

            if (!stopping.IsCompleted)
            {
                await stopping.WaitAsync(cancellationToken).ConfigureAwait(false);
            }

            ExtraServer extra;
            lock (_extrasLock)
            {
                var known = _extras.FirstOrDefault(e => string.Equals(e.ModelId, model.Id, StringComparison.OrdinalIgnoreCase));
                if (known?.Host.Running is { } up)
                {
                    known.Owners.Add(owner);
                    return up;   // a second bot on the model, a later botchat or an advisor: the running extra, whatever its launch
                }

                extra = known ?? new ExtraServer(model.Id, _extraHost());
                if (known is null)
                {
                    _extras.Add(extra);
                }

                extra.Owners.Clear();   // stopped since (the kill switch, a removal, a crash): whoever held it then holds it no more
            }

            DiagnosticLog.Info(Category, $"Starting an extra llama-server for {model.Id} ({(owner == ExtraOwner.Advisor ? "an advisor" : "a multi-server botchat")}).");
            var info = await StartOnHostAsync(extra.Host, model, effective, phase, beforeLoad, cancellationToken).ConfigureAwait(false);
            lock (_extrasLock)
            {
                extra.Owners.Add(owner);
            }

            return info;
        }
        finally
        {
            _extrasGate.Release();
        }
    }

    public IReadOnlyList<EmbeddedServerInfo> StopExtras() => StopExtrasWhere(null);

    public IReadOnlyList<EmbeddedServerInfo> StopExtras(ExtraOwner owner) => StopExtrasWhere(owner);

    public (EmbeddedServerInfo? Stopped, bool Busy) StopExtra(string modelId, Uri liveUrl)
    {
        ArgumentNullException.ThrowIfNull(modelId);
        ArgumentNullException.ThrowIfNull(liveUrl);
        if (!_extrasGate.Wait(0))
        {
            return (null, true);   // a start holds the gate for a whole load: never wait on it from the idle line
        }

        try
        {
            lock (_extrasLock)
            {
                // The server the countdown was for, by its address, before anything is dropped (review #4); one already stopping is left be.
                if (_extras.FirstOrDefault(e => string.Equals(e.ModelId, modelId, StringComparison.OrdinalIgnoreCase)) is not { } extra
                    || !extra.Stopping.IsCompleted || extra.Host.Running is not { } running || running.BaseUrl != liveUrl)
                {
                    return (null, false);
                }

                // The process ends on the pool (review #61: up to 5 s, 10 on a Mac, on the screen's idle line before).
                extra.Owners.Clear();
                var host = extra.Host;
                extra.Stopping = Task.Run(() =>
                {
                    try
                    {
                        host.Stop();
                        DiagnosticLog.Info(Category, $"Stopped the extra llama-server for {running.ModelId}.");
                    }
                    catch (Exception e) when (e is not OutOfMemoryException)
                    {
                        DiagnosticLog.Warn(Category, $"The extra llama-server for {running.ModelId} did not stop: {e.Message}");
                    }
                });
                return (running, false);
            }
        }
        finally
        {
            _extrasGate.Release();
        }
    }

    /// <summary>Every extra with <paramref name="owner"/> null; else <paramref name="owner"/>'s hold dropped and the ones nobody holds now stopped.</summary>
    private List<EmbeddedServerInfo> StopExtrasWhere(ExtraOwner? owner)
    {
        var stopped = new List<EmbeddedServerInfo>();
        _extrasGate.Wait();
        try
        {
            List<(ILlamaServerHost Host, Task Stopping)> hosts;
            lock (_extrasLock)
            {
                hosts = [];
                foreach (var extra in _extras)
                {
                    if (owner is { } one && !(extra.Owners.Remove(one) && extra.Owners.Count == 0))
                    {
                        continue;   // not this owner's, or another still holds it
                    }

                    extra.Owners.Clear();
                    hosts.Add((extra.Host, extra.Stopping));
                }
            }

            foreach (var (host, stopping) in hosts)
            {
                stopping.Wait();   // an idle stop still ending it (review #61): it is then not listed, nor stopped twice
                if (host.Running is { } running)
                {
                    host.Stop();
                    stopped.Add(running);
                    DiagnosticLog.Info(Category, $"Stopped the extra llama-server for {running.ModelId}.");
                }
            }
        }
        finally
        {
            _extrasGate.Release();
        }

        return stopped;
    }

    /// <summary>
    /// A start on <paramref name="host"/> — the main one or an extra: the backend <paramref name="effective"/> picks, and the
    /// CUDA to Vulkan fallback when <c>auto</c> chose CUDA and it does not start.
    /// </summary>
    private async Task<EmbeddedServerInfo> StartOnHostAsync(ILlamaServerHost host, EmbeddedModel model, AppSettingsData effective, Action<string>? phase, Func<CancellationToken, Task>? beforeLoad, CancellationToken cancellationToken)
    {
        int kills = Volatile.Read(ref _kills);
        lock (_startingLock)
        {
            _starting.Add(model.Id);
        }

        try
        {
            var choice = Backend(effective);
            bool auto = EmbeddedBackends.Forced(effective.EmbeddedBackend) is null;
            DiagnosticLog.Info(Category, $"Backend {LlamaRelease.Name(choice.Backend)} ({choice.Reason}).");
            try
            {
                return await StartOnAsync(host, choice.Backend, model, effective, auto, phase, beforeLoad, kills, cancellationToken).ConfigureAwait(false);
            }
            catch (EmbeddedLlmException ex) when (auto && choice.Backend == LlamaBackend.Cuda && !ex.RuntimeMissing && !ex.VramOnlyRefused && !ex.Killed
                && !ex.ModelUnreadable && !cancellationToken.IsCancellationRequested && !KilledSince(kills))
            {
                // Out of memory is no broken CUDA (2026-11-11, the review of the one-local-model change): with Model › One local model off the
                // GPU may hold another model this time only, so the next start asks for CUDA again. Vulkan is still tried once now.
                _cudaFailed = !ex.VisualCppMissing && !OutOfMemory(ex.Message);
                DiagnosticLog.Warn(Category, EmbeddedLlmText.CudaFallback(ex.Message));
                return await StartOnAsync(host, LlamaBackend.Vulkan, model, effective, auto, phase, beforeLoad, kills, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (EmbeddedLlmException ex) when (!ex.Killed && KilledSince(kills))
        {
            // The kill switch took the start (2026-10-01): whatever the start then threw is the kill's.
            throw new EmbeddedLlmException(EmbeddedLlmText.KilledStart(model), killed: true);
        }
        finally
        {
            lock (_startingLock)
            {
                _starting.Remove(model.Id);
            }
        }
    }

    /// <summary>Whether the kill switch was pressed since a start read <paramref name="kills"/>.</summary>
    private bool KilledSince(int kills) => Volatile.Read(ref _kills) != kills;

    public string? Remove(EmbeddedModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (_host.Running is { } running && string.Equals(running.ModelId, model.Id, StringComparison.OrdinalIgnoreCase))
        {
            _host.Stop();
        }

        // An extra server with the model loaded goes too (later on 2026-09-29): its files are memory-mapped until it does.
        List<ILlamaServerHost> extras;
        lock (_extrasLock)
        {
            extras = _extras.Where(e => string.Equals(e.ModelId, model.Id, StringComparison.OrdinalIgnoreCase)).Select(e => e.Host).ToList();
        }

        extras.ForEach(host => host.Stop());
        string? failed = _files.Remove(model);
        if (failed is null)
        {
            FitMemory?.Forget(model.Id);   // its measured budgets and contexts (2026-12-11, Items #3 and #7)
            ReasoningLevels?.Forget(model.Id);   // and its reasoning levels (2026-12-25)
        }

        return failed;
    }

    public void Stop() => _host.Stop();

    public bool Starting
    {
        get
        {
            lock (_startingLock)
            {
                return _starting.Count > 0;
            }
        }
    }

    /// <summary>
    /// Whether a failed start's message is llama.cpp running out of GPU memory (2026-11-11, the review): <c>cudaMalloc failed: out of
    /// memory</c>, <c>failed to allocate CUDA0 buffer</c>. Such a failure doesn't latch CUDA off for the run.
    /// </summary>
    internal static bool OutOfMemory(string message) =>
        message.Contains("out of memory", StringComparison.OrdinalIgnoreCase) || message.Contains("failed to allocate", StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<string> Kill()
    {
        Interlocked.Increment(ref _kills);
        var ids = new List<string>();
        lock (_startingLock)
        {
            ids.AddRange(_starting);
        }

        // The extras' list is read, never cleared: a later botchat reuses their hosts, as after StopExtras.
        List<ILlamaServerHost> hosts;
        lock (_extrasLock)
        {
            hosts = [_host, .. _extras.Select(e => e.Host)];
        }

        foreach (var host in hosts)
        {
            string? id = host.Running?.ModelId;
            if (host.Kill() && id is not null)
            {
                ids.Add(id);
            }
        }

        var unloaded = ids.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (unloaded.Count > 0)
        {
            DiagnosticLog.Info(Category, EmbeddedLlmText.KilledLog(unloaded));
        }

        return unloaded;
    }

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync().ConfigureAwait(false);
        List<(ILlamaServerHost Host, Task Stopping)> extras;
        lock (_extrasLock)
        {
            extras = _extras.Select(e => (e.Host, e.Stopping)).ToList();
            _extras.Clear();
        }

        foreach (var (host, stopping) in extras)
        {
            // An idle stop holds the host's own gate (review #61): disposing under it would release a disposed semaphore, two stops overlapping.
            await stopping.ConfigureAwait(false);
            await host.DisposeAsync().ConfigureAwait(false);
        }

        _extrasGate.Dispose();
    }

    /// <summary>Every extra's idle stop finished (2026-12-07, review #61), for tests.</summary>
    internal Task ExtrasStopped()
    {
        lock (_extrasLock)
        {
            return Task.WhenAll(_extras.Select(e => e.Stopping).ToList());
        }
    }

    private async Task<EmbeddedServerInfo> StartOnAsync(ILlamaServerHost host, LlamaBackend backend, EmbeddedModel model, AppSettingsData effective, bool auto, Action<string>? phase, Func<CancellationToken, Task>? beforeLoad, int kills, CancellationToken cancellationToken)
    {
        // Embedded VRAM only (2026-10-01, the user's ask): every layer on the GPU whatever Embedded GPU layers says, and
        // no start at all on the CPU backend, which has no VRAM to stay in — nor, the same day (the review's finding, the
        // user's call), on Vulkan over a GPU with little or no memory of its own: an integrated GPU's allocations are all
        // shared system memory, so every load would read as a spill. CUDA is never an integrated GPU here.
        bool vramOnly = effective.EmbeddedVramOnly;
        if (vramOnly && backend == LlamaBackend.Cpu)
        {
            throw new EmbeddedLlmException(EmbeddedLlmText.VramOnlyOnCpu, vramOnlyRefused: true);
        }

        if (vramOnly && backend == LlamaBackend.Vulkan && (_totalVram() is not { } dedicated || dedicated < (long)MinDedicatedVramMiB << 20))
        {
            throw new EmbeddedLlmException(EmbeddedLlmText.VramOnlyNoVram, vramOnlyRefused: true);
        }

        // The one DLL the server's exe imports (2026-11-04): no box, no wait, no download. runtimeMissing bars the CUDA to Vulkan
        // fallback, which would fail the same way, but RuntimeFailed's wording would blame the llama.cpp runtime.
        if (App.VcRuntime.MainMissing(_vcLoads))
        {
            throw new EmbeddedLlmException(EmbeddedLlmText.StartFailed(App.VcRuntimeText.Missing(App.VcRuntime.MainLibrary)), runtimeMissing: true);
        }

        var runtime = await _files.EnsureRuntimeAsync(backend, phase, cancellationToken).ConfigureAwait(false);
        if (!runtime.Ok)
        {
            throw new EmbeddedLlmException(EmbeddedLlmText.RuntimeFailed(runtime.Detail), runtimeMissing: true);
        }

        // The projector with Embedded vision on and the file there — and pictures readable on this machine (2026-10-07, the
        // user's call for the Mac): without codecs (ImageCodecs) no picture can reach the model, so the projector would hold
        // about 1 GB of unified memory for nothing. A Mac has codecs since the same day (ImageIO behind MagicScaler), so there it
        // loads as on Windows; a Mac whose ImageIO failed to register still gets a blind server, which the screen handles.
        string? mmproj = _files.MmprojPath(model);   // null for a text-only model (Item #18): no --mmproj
        var (drafter, mtp) = await MtpAsync(model, effective, phase, cancellationToken).ConfigureAwait(false);

        // The budget's percent (2026-12-11, Item #3): fit starts at what loaded clean for this setup, else 95.
        var memory = FitMemory;
        var setup = EmbeddedFitSetup.Of(model, effective, backend, _totalVram());
        int setting = EmbeddedVramBudget.Effective(effective.EmbeddedVramBudget);
        int percent = EmbeddedVramBudget.StartPercent(setting, setting == EmbeddedVramBudget.Fit ? memory?.Budget(setup) : null);
        int context = await ContextWithinWindowAsync(model, EmbeddedContextSize.Effective(effective.EmbeddedContextSize), cancellationToken).ConfigureAwait(false);
        var launch = new LlamaLaunch(
            _files.Executable(backend),
            backend,
            _files.WeightsPath(model),
            effective.EmbeddedVision && Files.ImageCodecs.Available && mmproj is not null && File.Exists(mmproj) ? mmproj : null,
            model.Id,
            context,
            vramOnly ? EmbeddedGpuLayers.All : EmbeddedGpuLayers.Effective(effective.EmbeddedGpuLayers),
            model.Sampling,
            auto,
            drafter,
            mtp,
            FitTarget(backend, percent),
            model.Draft,
            vramOnly,
            EmbeddedKvCache.Effective(effective.EmbeddedKvCache),          // 2026-12-02: fit picks in the host's start
            EmbeddedFitContext.Effective(effective.EmbeddedFitContext));
        if (KilledSince(kills))
        {
            // Killed while the runtime or the drafter downloaded (2026-10-01): no process to kill yet, so none is started.
            throw new EmbeddedLlmException(EmbeddedLlmText.KilledStart(model), killed: true);
        }

        phase?.Invoke(EmbeddedLlmText.StartingLabel(model));
        int from = percent;
        var notes = new List<string>(EmbeddedVramBudget.FitRetries);
        for (int retries = 0; ; retries++)
        {
            EmbeddedServerInfo info;
            try
            {
                info = await host.EnsureRunningAsync(launch, model, phase, cancellationToken, retries == 0 ? beforeLoad : null).ConfigureAwait(false);
            }
            catch (EmbeddedLlmException ex) when (ex.Spill is { SharedMiB: > 0 } spill && !ex.Killed && !KilledSince(kills))
            {
                // Embedded VRAM only's spill refusal (2026-12-11, Items #2 and #3): with the context at fit the budget is fit's lever, so the
                // advice names the percent that covers the spill, and fit itself starts again there while it stays at or above its floor.
                long total = _totalVram() ?? 0;
                bool contextFit = launch.ContextSize == EmbeddedContextSize.Default;
                int used = launch.FitTargetMiB is null ? EmbeddedVramBudget.Off : percent;
                int? next = contextFit ? EmbeddedVramBudget.Suggest(used, total, spill.SharedMiB) : null;
                if (setting == EmbeddedVramBudget.Fit && contextFit && launch.FitTargetMiB is not null && spill.LayersOnCpu == 0
                    && retries < EmbeddedVramBudget.FitRetries && next is { } lower && lower >= EmbeddedVramBudget.FitFloor(total)
                    && !cancellationToken.IsCancellationRequested)
                {
                    string note = EmbeddedLlmText.FitRetried(spill.SharedMiB, percent, lower);
                    DiagnosticLog.Info(Category, note);
                    notes.Add(note);
                    percent = lower;
                    launch = launch with { FitTargetMiB = FitTarget(backend, percent) };
                    phase?.Invoke(EmbeddedLlmText.FitRetryLabel(percent));
                    continue;
                }

                var hint = new VramAdviceHint(contextFit, setting, used, next, setting == EmbeddedVramBudget.Fit ? from : null);
                throw new EmbeddedLlmException(EmbeddedLlmText.StartFailed(EmbeddedLlmText.VramSpilled(spill, hint)), vramOnlyRefused: true) { Spill = spill };
            }

            if (setting == EmbeddedVramBudget.Fit && launch.FitTargetMiB is not null)
            {
                memory?.SaveBudget(setup, percent);   // the next start goes straight there
            }

            if (notes.Count > 0)
            {
                info = info with { FitNote = string.Join("\n", notes) };
            }

            await RememberPropsAsync(memory, model, info, setup, setting, percent, cancellationToken).ConfigureAwait(false);
            return info;
        }
    }

    /// <summary>
    /// The context length a start passes (2026-12-30, the user's pick): <paramref name="set"/> held to the window in the model's own header
    /// (<see cref="EmbeddedContextSize.Within"/>), logged when lowered; the setting stays as typed. The header is read only for a set length,
    /// off the caller's thread when it isn't cached yet; one that can't be read passes the length as typed.
    /// </summary>
    private async Task<int> ContextWithinWindowAsync(EmbeddedModel model, int set, CancellationToken cancellationToken)
    {
        if (set == EmbeddedContextSize.Default || await Task.Run(() => Gguf(model), cancellationToken).ConfigureAwait(false) is not { } layout)
        {
            return set;
        }

        int held = EmbeddedContextSize.Within(set, HuggingFace.HfKv.FromHeader(HuggingFace.GgufHeader.From(layout)).Window);
        if (held != set)
        {
            DiagnosticLog.Info(Category, EmbeddedLlmText.ContextHeldToWindow(model, set, held));
        }

        return held;
    }

    /// <summary>
    /// A clean start's context, saved for its setup (2026-12-11, plan Item #7): <c>/props</c>' <c>n_ctx</c> through <c>readProps</c>, with the KV
    /// precision the host used; and since 2026-12-25 the model's reasoning levels from the same body. Nothing when there is no reader or no answer. Never fails the start: a cancel during the read
    /// (2026-12-12 review #14) leaves the running server handed back, its context unsaved.
    /// </summary>
    private async Task RememberPropsAsync(EmbeddedFitMemory? memory, EmbeddedModel model, EmbeddedServerInfo info, EmbeddedFitSetup setup, int setting, int percent, CancellationToken cancellationToken)
    {
        if (_readProps is null)
        {
            return;
        }

        try
        {
            if (await _readProps(info, cancellationToken).ConfigureAwait(false) is not { } props)
            {
                return;
            }

            if (props.Context is { } context and > 0)
            {
                memory?.SaveContext(setup, setting, percent, context, info.Kv?.Precision);
            }

            ReasoningLevels?.Save(model, props.Template);
        }
        catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException)
        {
            DiagnosticLog.Debug(Category, $"{info.ModelId}'s /props wasn't read: {e.Message}");
        }
    }

    /// <summary>
    /// The <c>--fit-target</c> of a launch (later on 2026-09-29, the user's ask: Embedded VRAM budget): null — llama.cpp's
    /// own 1 GiB margin — with the budget off, on the CPU backend, or when no GPU memory is read (a warning then); else the
    /// MiB that leaves the budget's share of the biggest adapter to fill. Per backend, so a CUDA start that falls back to
    /// Vulkan keeps it. <paramref name="budget"/> is the percent the start uses (<see cref="EmbeddedVramBudget.StartPercent"/>, 2026-12-11: <c>fit</c> resolved).
    /// </summary>
    private int? FitTarget(LlamaBackend backend, int budget)
    {
        if (budget == EmbeddedVramBudget.Off || backend == LlamaBackend.Cpu)
        {
            return null;
        }

        if (_totalVram() is not { } total || total <= 0)
        {
            DiagnosticLog.Warn(Category, string.Create(CultureInfo.InvariantCulture, $"Embedded VRAM budget {budget}% not applied: no GPU memory was read, so llama.cpp keeps its own 1 GiB margin."));
            return null;
        }

        int margin = EmbeddedVramBudget.FitTargetMiB(total, budget);
        DiagnosticLog.Info(Category, string.Create(CultureInfo.InvariantCulture, $"Embedded VRAM budget {budget}% of {total / 1_048_576} MiB: fit target {margin} MiB."));
        return margin;
    }

    /// <summary>
    /// The MTP half of a launch (2026-09-29): nothing with Embedded drafter off or for a model that cannot draft; a
    /// built-in head (Qwen3.8) is on with no file; a drafter (Gemma 4's MTP, Muse Glimmer's DFlash) is fetched first when
    /// a model installed before drafters joined the catalog lacks it. A drafter that cannot be fetched is logged and the model starts without
    /// MTP — slower, never broken; the next start tries again.
    /// </summary>
    private async Task<(string? Drafter, bool Mtp)> MtpAsync(EmbeddedModel model, AppSettingsData effective, Action<string>? phase, CancellationToken cancellationToken)
    {
        if (!effective.EmbeddedDrafter || !model.HasMtp)
        {
            return (null, false);
        }

        if (_files.DrafterPath(model) is not { } drafter)
        {
            return (null, true);
        }

        if (!File.Exists(drafter))
        {
            var fetched = await _files.EnsureDrafterAsync(model, phase, cancellationToken, EmbeddedHfDownloadTypes.Connections(effective)).ConfigureAwait(false);
            if (fetched is not { Ok: true })
            {
                DiagnosticLog.Warn(Category, EmbeddedLlmText.DrafterFailed(model, fetched?.Detail ?? ""));
                return (null, false);
            }
        }

        return (drafter, true);
    }
}

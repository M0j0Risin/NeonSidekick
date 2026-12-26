using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Settings;
using NeonSidekick.Speech;

namespace NeonSidekick.Tests.Fakes;

/// <summary>
/// An <see cref="IEmbeddedLlm"/> with no files and no process (2026-09-29): the real catalog by default, the installed set
/// as the test says, a "server" on <see cref="LiveUrl"/> (map its <c>/props</c> on a stub handler for the context
/// probe), and a record of every install, start, stop and removal. <see cref="InstallGate"/> holds an install open so a
/// test can cancel it; <see cref="StartFailure"/> and <see cref="InstallFailure"/> make them fail. <see cref="StartGate"/>
/// (later on 2026-09-29) is awaited inside every start before it lands, so parallel links interleave as the real ones do;
/// the extras (multi-server botchats) answer on ports under <see cref="Port"/>, each with its own key. <see cref="Kill"/>
/// (2026-10-01, the kill switch) unloads the main server, the extras and a start held at the gate, which then throws as the
/// real one does (<see cref="EmbeddedLlmException.Killed"/>).
/// </summary>
public sealed class FakeEmbeddedLlm : IEmbeddedLlm
{
    public const int Port = 59999;
    public const string Key = "embedded-key";
    public static readonly Uri LiveUrl = new("http://127.0.0.1:59999/v1");

    private readonly Dictionary<string, EmbeddedModelState> _states = new(StringComparer.OrdinalIgnoreCase);

    // The catalog as set, and as the per-build choices last laid over it (2026-12-11).
    // The built-ins and the uncensored fixtures (2026-12-12: the uncensored builds left the built-in catalog; these stand in as your catalog's).
    private IReadOnlyList<EmbeddedModel> _base = FixtureCatalog.WithBuiltIns;
    private IReadOnlyList<EmbeddedModel>? _applied;

    /// <summary>The catalog as set; after a <see cref="ReloadCatalog"/> with a real <see cref="ModelsDirectory"/>, with its <c>builds.json</c> choices laid over.</summary>
    public IReadOnlyList<EmbeddedModel> Catalog
    {
        get => _applied ?? _base;
        init => _base = value;
    }

    public string ModelsDirectory { get; init; } = @"C:\home\models\llm";

    /// <summary>Called by <see cref="ReloadCatalog"/> (your catalog's Forget and install, Item #18).</summary>
    public Action? OnReload { get; set; }

    /// <summary>
    /// <see cref="OnReload"/>, then (2026-12-11) the per-build choices read from <see cref="ModelsDirectory"/> when it exists, laid over the catalog as
    /// set and sorted as the real one sorts once a choice applies; the catalog as set otherwise.
    /// </summary>
    public void ReloadCatalog()
    {
        OnReload?.Invoke();
        if (!Directory.Exists(ModelsDirectory))
        {
            return;
        }

        var choices = EmbeddedBuildChoices.Read(ModelsDirectory);
        _applied = choices.Builds.Count == 0 ? null
            : [.. EmbeddedBuildChoices.Apply(_base, choices).OrderBy(m => m.Display, StringComparer.Ordinal).ThenBy(m => m.Model.Bytes)];
    }

    /// <summary>The old files a switch handed back (2026-12-11), and what each drop answers (<see cref="SharedDrop.Freed"/> unless a test says).</summary>
    public List<EmbeddedFile> Dropped { get; } = new();

    public Func<EmbeddedFile, SharedDrop> Drop { get; set; } = _ => SharedDrop.Freed;

    public SharedDrop DropUnusedShared(EmbeddedFile file)
    {
        Dropped.Add(file);
        return Drop(file);
    }

    public string LlamaDirectory { get; init; } = @"C:\home\llama";

    public EmbeddedServerInfo? Running { get; private set; }

    /// <summary>The KV cache a start reports (2026-12-04, the bars' precision); null, the default, for none.</summary>
    public KvChoice? Kv { get; set; }

    /// <summary>The layer split a start reports (2026-12-04, the GPU layers and CPU layers rows); null, the default, for none.</summary>
    public LayerSplit? Layers { get; set; }

    /// <summary>A server up as a start leaves it, without starting one (2026-12-04, the settings rows that read <see cref="Running"/>).</summary>
    public void SetRunning(EmbeddedServerInfo? info) => Running = info;

    public List<string> Installs { get; } = new();

    public List<string> Starts { get; } = new();

    public List<string> Removes { get; } = new();

    public List<AppSettingsData> StartSettings { get; } = new();

    public int Stops { get; private set; }

    public bool Disposed { get; private set; }

    public string? StartFailure { get; set; }

    public string? InstallFailure { get; set; }

    public long RuntimeBytes { get; set; }

    /// <summary>Awaited inside an install after its first label, before it lands: a test holds it open to cancel it.</summary>
    public Func<CancellationToken, Task>? InstallGate { get; set; }

    /// <summary>The label an install reports as its phase, in place of <c>downloading X…</c>: a file's own percent, say (2026-12-17).</summary>
    public string? InstallLabel { get; set; }

    /// <summary>Awaited inside a start, main or extra, before it lands (later on 2026-09-29): the race the links once had.</summary>
    public Func<CancellationToken, Task>? StartGate { get; set; }

    private readonly List<EmbeddedServerInfo> _extras = new();

    // Who holds each running extra, by model id (2026-10-16), as the real service keeps it.
    private readonly Dictionary<string, HashSet<ExtraOwner>> _owners = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<EmbeddedServerInfo> Extras => _extras.ToList();

    public IReadOnlyList<EmbeddedServerInfo> ExtrasOf(ExtraOwner owner) =>
        _extras.Where(e => _owners.TryGetValue(e.ModelId, out var held) && held.Contains(owner)).ToList();

    public List<string> ExtraStarts { get; } = new();

    public List<AppSettingsData> ExtraStartSettings { get; } = new();

    public string? ExtraStartFailure { get; set; }

    public int ExtraStops { get; private set; }

    /// <summary>The address of the <paramref name="n"/>th extra (1-based): port 59999 − n.</summary>
    public static Uri ExtraUrl(int n) => new($"http://127.0.0.1:{Port - n}/v1");

    public FakeEmbeddedLlm Installed(params string[] ids)
    {
        foreach (var id in ids)
        {
            _states[id] = EmbeddedModelState.Installed;
        }

        return this;
    }

    public FakeEmbeddedLlm Partial(string id, int percent)
    {
        _states[id] = new EmbeddedModelState(EmbeddedModelStateKind.Partial, percent);
        return this;
    }

    /// <summary>A copy the catalog has since replaced (2026-12-13, review #29's test).</summary>
    public FakeEmbeddedLlm Outdated(string id)
    {
        _states[id] = new EmbeddedModelState(EmbeddedModelStateKind.Outdated);
        return this;
    }

    /// <summary>Whole weights and only the projector missing (2026-12-11: a vision switch whose download stopped).</summary>
    public FakeEmbeddedLlm VisionMissing(string id, int percent = 97)
    {
        _states[id] = new EmbeddedModelState(EmbeddedModelStateKind.Partial, percent) { WeightsWhole = true };
        return this;
    }

    public EmbeddedModelState State(EmbeddedModel model) => _states.TryGetValue(model.Id, out var state) ? state : EmbeddedModelState.Absent;

    /// <summary>What a download would take; the whole model unless a test says (2026-10-06).</summary>
    public Func<EmbeddedModel, long> Download { get; set; } = EmbeddedModelCatalog.TotalBytes;

    /// <summary>What a removal frees; the whole model unless a test says.</summary>
    public Func<EmbeddedModel, long> Freed { get; set; } = EmbeddedModelCatalog.TotalBytes;

    /// <summary>The drafter flags each download size was asked with (2026-12-08, review fix #23: <c>Embedded drafter</c> passed through).</summary>
    public List<bool> DrafterAsks { get; } = new();

    /// <summary>The 1-based ask of <see cref="BytesToDownload"/> that throws an <see cref="IOException"/> (2026-12-13, review #19); null for none.</summary>
    public int? ThrowOnDownloadAsk { get; set; }

    /// <summary>What <see cref="ThrowOnDownloadAsk"/>'s ask throws (2026-12-13, review #5/#9); an <see cref="IOException"/> unless a test says.</summary>
    public Func<Exception> DownloadAskThrows { get; set; } = () => new IOException("the disk went away");

    public long BytesToDownload(EmbeddedModel model, bool drafter)
    {
        DrafterAsks.Add(drafter);
        if (DrafterAsks.Count == ThrowOnDownloadAsk)
        {
            throw DownloadAskThrows();
        }

        return Download(model) - (drafter ? 0 : model.Drafter?.Bytes ?? 0);
    }

    /// <summary>How many files a download would fetch; none unless a test says (2026-12-08, review fix #64).</summary>
    public Func<EmbeddedModel, int> DownloadFiles { get; set; } = _ => 0;

    public int FilesToDownload(EmbeddedModel model, bool drafter) => DownloadFiles(model);

    public long FreedBytes(EmbeddedModel model) => Freed(model);

    /// <summary>The backend every start reports; CUDA unless a test says (2026-11-16, #43's fit marks).</summary>
    public BackendChoice Choice { get; set; } = new(LlamaBackend.Cuda, "fake driver");

    /// <summary>The GPU memory read; none unless a test says, so the pickers show no fit marks (2026-11-16, #43).</summary>
    public long? Gpu { get; set; }

    public BackendChoice Backend(AppSettingsData effective) => Choice;

    public long? GpuBytes() => Gpu;

    /// <summary>The weights' header bytes by model id (2026-12-06, <c>/server</c>'s context cell); a model not here reads null.</summary>
    public Dictionary<string, byte[]> Headers { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>How often each model's header was asked for (2026-12-07, review #14: a pane parses each once per open).</summary>
    public Dictionary<string, int> HeaderReads { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The profile's measurements the screen binds (2026-12-11, plan Items #3 and #7).</summary>
    public EmbeddedFitMemory? FitMemory { get; set; }

    /// <summary>Null, no model's levels known, unless a test sets one (2026-12-25).</summary>
    public EmbeddedReasoningLevels? ReasoningLevels { get; set; }

    /// <summary>The weights' header and table read from <see cref="Headers"/>' bytes (2026-12-11: the whole layout, past the tokenizer).</summary>
    public NeonSidekick.Gguf.GgufData? Gguf(EmbeddedModel model)
    {
        HeaderReads[model.Id] = HeaderReads.GetValueOrDefault(model.Id) + 1;
        if (!Headers.TryGetValue(model.Id, out var bytes))
        {
            return null;
        }

        using var stream = new MemoryStream(bytes, writable: false);
        return NeonSidekick.Gguf.GgufReader.Read(stream);
    }

    /// <summary>The bytes llama.cpp keeps in system memory by model id (2026-12-11, plan Item #6); a model not here reads null.</summary>
    public Dictionary<string, long> InputBytes { get; } = new(StringComparer.OrdinalIgnoreCase);

    public long? CpuBytes(EmbeddedModel model) => InputBytes.TryGetValue(model.Id, out long bytes) ? bytes : null;

    public event Action<EmbeddedServerInfo>? MainExited;

    public bool RestartsAfterCrash { get; set; }

    /// <summary>The main server dies on its own (2026-11-16, #44): it is no longer running, and <see cref="MainExited"/> is raised.</summary>
    public void Crash()
    {
        var lost = Running ?? throw new InvalidOperationException("nothing running to crash");
        Running = null;   // not a stop the app asked for: Stops stays
        MainExited?.Invoke(lost);
    }

    public long RuntimeBytesToDownload(AppSettingsData effective) => RuntimeBytes;

    public long RuntimeBytesToDownload(LlamaBackend backend) => RuntimeBytes;

    /// <summary>How many runtime-only installs ran (a runtime partial resumed from /downloads, 2026-12-07).</summary>
    public int RuntimeInstalls { get; private set; }

    /// <summary>The backend each runtime-only install was asked for; null for the one in force (2026-12-08, review fix #44).</summary>
    public List<LlamaBackend?> RuntimeBackends { get; } = new();

    public Task<ModelResult> EnsureRuntimeAsync(AppSettingsData effective, Action<string>? phase, CancellationToken cancellationToken, LlamaBackend? backend = null)
    {
        RuntimeInstalls++;
        RuntimeBackends.Add(backend);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new ModelResult(true, "", "installed"));
    }

    public async Task<ModelResult> InstallAsync(EmbeddedModel model, AppSettingsData effective, Action<string>? phase, CancellationToken cancellationToken)
    {
        Installs.Add(model.Id);
        phase?.Invoke(InstallLabel ?? "downloading " + model.Display + "…");
        if (InstallGate is { } gate)
        {
            await gate(cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (InstallFailure is { } failure)
        {
            return ModelResult.Failed("", EmbeddedLlmText.InstallFailed(model, failure));
        }

        _states[model.Id] = EmbeddedModelState.Installed;
        return new ModelResult(true, "", EmbeddedLlmText.Installed(model));
    }

    /// <summary>
    /// Whether a start of <paramref name="model"/> keeps the one running (2026-10-26): then its before-load hook doesn't run, as the real
    /// host's same-launch return. By default the same model running.
    /// </summary>
    public Func<EmbeddedModel, AppSettingsData, bool>? KeepsRunning { get; set; }

    public async Task<EmbeddedServerInfo> StartAsync(EmbeddedModel model, AppSettingsData effective, Action<string>? phase, CancellationToken cancellationToken, Func<CancellationToken, Task>? beforeLoad = null)
    {
        Starts.Add(model.Id);
        StartSettings.Add(effective);
        phase?.Invoke(EmbeddedLlmText.StartingLabel(model));
        bool keeps = KeepsRunning?.Invoke(model, effective) ?? string.Equals(Running?.ModelId, model.Id, StringComparison.OrdinalIgnoreCase);
        if (!keeps && beforeLoad is not null && State(model).IsInstalled)
        {
            await beforeLoad(cancellationToken);
        }

        await GateAsync(model, cancellationToken);

        if (StartFailure is { } failure)
        {
            throw new EmbeddedLlmException(EmbeddedLlmText.StartFailed(failure));
        }

        if (!State(model).IsInstalled)
        {
            throw new EmbeddedLlmException(EmbeddedLlmText.NotInstalled(model));
        }

        Running = new EmbeddedServerInfo(LiveUrl, Port, Key, LlamaBackend.Cuda, model.Id, effective.EmbeddedVision, Kv, Layers, FitNote);
        FitNote = null;   // said by this start alone, as the real service's
        return Running;
    }

    /// <summary>What the next start's Embedded VRAM budget fit retries said (2026-12-11, plan Item #3); the start returns it once.</summary>
    public string? FitNote { get; set; }

    public async Task<EmbeddedServerInfo> StartExtraAsync(EmbeddedModel model, AppSettingsData effective, ExtraOwner owner, Action<string>? phase, CancellationToken cancellationToken, Func<CancellationToken, Task>? beforeLoad = null)
    {
        if (!State(model).IsInstalled)
        {
            throw new EmbeddedLlmException(EmbeddedLlmText.NotInstalled(model));
        }

        if (_extras.FirstOrDefault(e => string.Equals(e.ModelId, model.Id, StringComparison.OrdinalIgnoreCase)) is { } up)
        {
            _owners[model.Id].Add(owner);
            return up;
        }

        ExtraStarts.Add(model.Id);
        ExtraStartSettings.Add(effective);
        if (beforeLoad is not null)
        {
            await beforeLoad(cancellationToken);
        }

        await GateAsync(model, cancellationToken);

        if (ExtraStartFailure is { } failure)
        {
            throw new EmbeddedLlmException(EmbeddedLlmText.StartFailed(failure));
        }

        int n = ExtraStarts.Count;
        var info = new EmbeddedServerInfo(ExtraUrl(n), Port - n, "extra-key-" + n, LlamaBackend.Cuda, model.Id, effective.EmbeddedVision);
        _extras.Add(info);
        _owners[model.Id] = [owner];
        return info;
    }

    public IReadOnlyList<EmbeddedServerInfo> StopExtras()
    {
        var stopped = _extras.ToList();
        ExtraStops += stopped.Count;
        _extras.Clear();
        _owners.Clear();
        return stopped;
    }

    public IReadOnlyList<EmbeddedServerInfo> StopExtras(ExtraOwner owner)
    {
        var stopped = _extras.Where(e => _owners.TryGetValue(e.ModelId, out var held) && held.Remove(owner) && held.Count == 0).ToList();
        ExtraStops += stopped.Count;
        foreach (var info in stopped)
        {
            _extras.Remove(info);
            _owners.Remove(info.ModelId);
        }

        return stopped;
    }

    public string? Remove(EmbeddedModel model)
    {
        Removes.Add(model.Id);
        if (Running?.ModelId == model.Id)
        {
            Stop();
        }

        _extras.RemoveAll(e => e.ModelId == model.Id);
        _states.Remove(model.Id);
        return null;
    }

    public void Stop()
    {
        Stops++;
        Running = null;
    }

    private readonly List<string> _starting = new();
    private int _kills;

    public int Kills => _kills;

    public bool Starting
    {
        get
        {
            lock (_starting)
            {
                return _starting.Count > 0;
            }
        }
    }

    /// <summary>Answer <c>(null, true)</c> to <see cref="StopExtra"/>: a start holds the extras' gate (2026-12-05).</summary>
    public bool StopExtraBusy { get; set; }

    /// <summary>The ids <see cref="StopExtra"/> was asked for, in order.</summary>
    public List<string> StopExtraCalls { get; } = new();

    public (EmbeddedServerInfo? Stopped, bool Busy) StopExtra(string modelId, Uri liveUrl)
    {
        StopExtraCalls.Add(modelId);   // the bare id, as before the URL came (2026-12-06)
        if (StopExtraBusy)
        {
            return (null, true);
        }

        if (_extras.FirstOrDefault(e => string.Equals(e.ModelId, modelId, StringComparison.OrdinalIgnoreCase) && e.BaseUrl == liveUrl) is not { } running)
        {
            return (null, false);
        }

        _extras.Remove(running);
        _owners.Remove(running.ModelId);
        ExtraStops++;
        return (running, false);
    }

    public IReadOnlyList<string> Kill()
    {
        Interlocked.Increment(ref _kills);
        var ids = new List<string>();
        lock (_starting)
        {
            ids.AddRange(_starting);
        }

        if (Running is { } running)
        {
            ids.Add(running.ModelId);
        }

        ids.AddRange(_extras.Select(e => e.ModelId));
        Running = null;
        _extras.Clear();
        return ids.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Awaits <see cref="StartGate"/> with <paramref name="id"/> counted as starting; throws as a killed start does when a kill landed meanwhile.</summary>
    private async Task GateAsync(EmbeddedModel model, CancellationToken cancellationToken)
    {
        int kills = Volatile.Read(ref _kills);
        lock (_starting)
        {
            _starting.Add(model.Id);
        }

        try
        {
            if (StartGate is { } gate)
            {
                await gate(cancellationToken);
            }
        }
        finally
        {
            lock (_starting)
            {
                _starting.Remove(model.Id);
            }
        }

        if (Volatile.Read(ref _kills) != kills)
        {
            throw new EmbeddedLlmException(EmbeddedLlmText.KilledStart(model), killed: true);
        }
    }

    public ValueTask DisposeAsync()
    {
        Disposed = true;
        Running = null;
        _extras.Clear();
        return ValueTask.CompletedTask;
    }
}

/// <summary>An <see cref="ILlamaServerHost"/> that starts nothing: it records each launch and answers on a made-up port, or throws what <see cref="Fail"/> says.</summary>
public sealed class FakeLlamaServerHost : ILlamaServerHost
{
    public List<LlamaLaunch> Launches { get; } = new();

    public Func<LlamaLaunch, Exception?>? Fail { get; set; }

    public int Stops { get; private set; }

    public bool Disposed { get; private set; }

    public EmbeddedServerInfo? Running { get; private set; }

    /// <summary>The port it answers on (later on 2026-09-29: a multi-server botchat's extra hosts each their own).</summary>
    public int Port { get; init; } = 59998;

    /// <summary>
    /// Awaited inside a start once its launch is recorded (2026-10-01): a test lands a <see cref="Kill"/> while it "loads", and the
    /// start then fails as the real host's would on its process gone — a plain failure, which the service reads as the kill's.
    /// </summary>
    public Func<CancellationToken, Task>? StartGate { get; set; }

    /// <summary>How many times a start ran its before-load hook (2026-10-26): never for the launch already running, as the real host.</summary>
    public int BeforeLoads { get; private set; }

    private LlamaLaunch? _runningLaunch;

    public async Task<EmbeddedServerInfo> EnsureRunningAsync(LlamaLaunch launch, EmbeddedModel model, Action<string>? phase, CancellationToken cancellationToken, Func<CancellationToken, Task>? beforeLoad = null)
    {
        // Recorded as before (a test counts the launches), but the hook runs only where the real host's would: not for the launch running.
        if (beforeLoad is not null && !(Running is not null && _runningLaunch == launch))
        {
            BeforeLoads++;
            await beforeLoad(cancellationToken);
        }

        Launches.Add(launch);
        int kills = Kills;
        if (StartGate is { } gate)
        {
            await gate(cancellationToken);
        }

        if (Kills != kills)
        {
            throw new EmbeddedLlmException(EmbeddedLlmText.StartFailed(EmbeddedLlmText.ExitedEarly(1, "")));
        }

        if (Fail?.Invoke(launch) is { } failure)
        {
            throw failure;
        }

        Running = new EmbeddedServerInfo(new Uri($"http://127.0.0.1:{Port}/v1"), Port, "host-key", launch.Backend, model.Id, launch.Vision);
        _runningLaunch = launch;
        return Running;
    }

    /// <summary>Blocked on inside <see cref="Stop"/> before it lands (2026-12-07, review #61: the extras' idle stop runs on the pool).</summary>
    public Func<Task>? StopGate { get; set; }

    /// <summary>Whether <see cref="Stop"/> had landed when the host was disposed.</summary>
    public bool StoppedBeforeDispose { get; private set; }

    /// <summary>How many stops had landed when the host was disposed (2026-12-08, review #53: a stop after the dispose read the same).</summary>
    public int StopsAtDispose { get; private set; } = -1;

    public void Stop()
    {
        StopGate?.Invoke().GetAwaiter().GetResult();
        Stops++;
        Running = null;
    }

    public int Kills { get; private set; }

    public bool Kill()
    {
        Kills++;
        bool had = Running is not null;
        Running = null;
        return had;
    }

    public event Action<EmbeddedServerInfo>? Exited;

    public bool RestartsAfterCrash { get; set; }

    /// <summary>The server dies on its own (2026-11-16, #44): no longer running, and <see cref="Exited"/> is raised as the real host's would be.</summary>
    public void Crash()
    {
        var lost = Running ?? throw new InvalidOperationException("nothing running to crash");
        Running = null;
        _runningLaunch = null;
        Exited?.Invoke(lost);
    }

    public ValueTask DisposeAsync()
    {
        StoppedBeforeDispose = Stops > 0;
        StopsAtDispose = Stops;
        Disposed = true;
        return ValueTask.CompletedTask;
    }
}

using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using NeonSidekick.Diagnostics;

namespace NeonSidekick.EmbeddedLlm;

/// <summary>
/// A running embedded server: its <c>/v1</c> base on loopback, port, per-start key, backend, model id, and whether it reads images.
/// <paramref name="FitNote"/> (2026-12-11, plan Item #3): what Embedded VRAM budget <c>fit</c>'s retries said, one sentence a line, for the
/// transcript once (<c>LlmSession.TakeFitNote</c>); null when the first try loaded.
/// </summary>
public sealed record EmbeddedServerInfo(Uri BaseUrl, int Port, string ApiKey, LlamaBackend Backend, string ModelId, bool Vision, KvChoice? Kv = null, LayerSplit? Layers = null, string? FitNote = null);

/// <summary>
/// Where a running model's layers went (2026-12-04, the user's ask): <paramref name="OnGpu"/> of <paramref name="Total"/> on the GPU, the
/// rest in system memory, read from the main model's load line (<see cref="LlamaLoadReport.MainLayers"/>).
/// </summary>
public sealed record LayerSplit(int OnGpu, int Total)
{
    /// <summary>The layers llama.cpp left in system memory.</summary>
    public int OnCpu => Total - OnGpu;
}

/// <summary>
/// The KV cache a server started with (2026-12-02): its precision, and for a <c>fit</c> pick the short reason the settings row shows
/// (<see cref="EmbeddedLlmText.KvRowValue"/>); <paramref name="Why"/> is null for a fixed value.
/// </summary>
public sealed record KvChoice(KvPrecision Precision, string? Why);

/// <summary>An embedded-model failure the user reads as it is (a start that failed, a runtime that would not install, a model not installed).</summary>
public sealed class EmbeddedLlmException : Exception
{
    public EmbeddedLlmException(string message, bool portInUse = false, bool runtimeMissing = false, bool vramOnlyRefused = false, bool killed = false, bool visualCppMissing = false, bool modelUnreadable = false)
        : base(message)
    {
        ModelUnreadable = modelUnreadable;
        VisualCppMissing = visualCppMissing;
        PortInUse = portInUse;
        RuntimeMissing = runtimeMissing;
        VramOnlyRefused = vramOnlyRefused;
        Killed = killed;
    }

    /// <summary>
    /// True when a Visual C++ DLL is why it ended (2026-11-04, review P10-5): the fallback to Vulkan still runs, but it says nothing about CUDA, so installing the runtime mid-session must bring CUDA back.
    /// </summary>
    public bool VisualCppMissing { get; }

    /// <summary>
    /// True when the kill switch (Ctrl+Alt+X, 2026-10-01) stopped the start: the user's own act, not a failure, so no CUDA to
    /// Vulkan fallback and no error line.
    /// </summary>
    public bool Killed { get; }

    /// <summary>
    /// True when Embedded VRAM only refused the start (2026-10-01): the model spilled or did not fit in VRAM, the backend is
    /// the CPU, the GPU has no VRAM of its own, or the load could not be checked. Not a broken backend, so <c>auto</c> does
    /// not fall back from CUDA to Vulkan on it — the same model would not fit there either. <c>VramSpill</c> until the same
    /// day's review: that is the record's name too, and not every refusal is a spill.
    /// </summary>
    public bool VramOnlyRefused { get; }

    /// <summary>True when the llama.cpp runtime could not be installed (a download failed): nothing was started, so it says nothing about the backend.</summary>
    public bool RuntimeMissing { get; }

    /// <summary>
    /// True when llama.cpp couldn't read the model itself (2026-12-10, the user's Qwen4 35B A3B on b12262: "unknown pre-tokenizer type: 'qwen4'"):
    /// the file is the cause, not the backend, so <c>auto</c> neither tries Vulkan nor gives up on CUDA for the run (<see cref="LlamaServerHost.LoadFailure"/>).
    /// </summary>
    public bool ModelUnreadable { get; }

    /// <summary>True when the server could not bind its port — another program took it between the check and the start; a retry on a fresh port helps.</summary>
    public bool PortInUse { get; }

    /// <summary>
    /// What Embedded VRAM only's spill refusal measured (2026-12-11, plan Item #2), null for every other failure: the service words its advice
    /// with the settings (a suggested budget) and Embedded VRAM budget <c>fit</c> starts again from it (Item #3).
    /// </summary>
    public VramSpill? Spill { get; init; }
}

/// <summary>
/// One <c>llama-server</c> process (2026-09-29): the service's main one, or since later that day one of a multi-server
/// botchat's extras, each host its own process, port and key; faked in the tests.
/// </summary>
public interface ILlamaServerHost : IAsyncDisposable
{
    /// <summary>The server while one is up and ready; null otherwise.</summary>
    EmbeddedServerInfo? Running { get; }

    /// <summary>
    /// The server for <paramref name="launch"/>: the running one when its launch is equal and it is alive, else the old
    /// one stopped and a new one started and waited for. Throws <see cref="EmbeddedLlmException"/> when it does not start.
    /// <paramref name="beforeLoad"/> runs before the old one stops and the new one starts (2026-10-26, the session's Docker clear), never
    /// when the running one is kept.
    /// </summary>
    Task<EmbeddedServerInfo> EnsureRunningAsync(LlamaLaunch launch, EmbeddedModel model, Action<string>? phase, CancellationToken cancellationToken, Func<CancellationToken, Task>? beforeLoad = null);

    /// <summary>Stops the server, if any, and waits briefly for it to go (its model files are memory-mapped until then).</summary>
    void Stop();

    /// <summary>
    /// The kill switch (Ctrl+Alt+X, 2026-10-01, the user's ask): <see cref="Stop"/> without waiting for a start in progress —
    /// the process killed whether it is up or still loading, and that start then throws with
    /// <see cref="EmbeddedLlmException.Killed"/>. True when there was a process to kill.
    /// </summary>
    bool Kill();

    /// <summary>
    /// The server stopped on its own once ready (2026-11-16, plan lucid-roaming-lantern #44): raised beside the error line, never for a stop
    /// or kill the app asked for, on the process's exit thread; the server that was lost.
    /// </summary>
    event Action<EmbeddedServerInfo>? Exited;

    /// <summary>Whether something restarts a crashed server at the next message (the screen does; headless doesn't), for the error line's words.</summary>
    bool RestartsAfterCrash { get; set; }
}

/// <summary>
/// Runs llama.cpp's <c>llama-server</c> as the app's child (2026-09-29, the embedded model; one of the counted
/// process-start sites). One process at a time, behind a gate:
/// <list type="bullet">
/// <item>a free loopback port per start (the OS picks it), a random API key, the arguments from
/// <see cref="LlamaArguments"/>, the runtime folder as the working directory, no window — so Ctrl+C in the TUI never
/// reaches it;</item>
/// <item>the process joins the app's kill-on-close job (<see cref="ChildJob"/>) at once, so it dies with the app
/// however the app dies; on a Mac (2026-10-07), which has no such job, the app starts its own executable as the server's
/// guard (<see cref="LlamaGuard"/>, which ends the server when the app's end closes its stdin) and the guard records it
/// (<see cref="LlamaRecords"/>, swept before every start); a stop there closes the guard's stdin first, so the guard kills the
/// server and removes the record itself;</item>
/// <item>both output streams are drained for the process's whole life (a full pipe would stall the server) into
/// <see cref="DiagnosticLog"/> at Debug, the last lines kept for error messages;</item>
/// <item>ready is <c>GET /health</c> answering 200 (503 while the model loads — the spinner then says "loading"),
/// raced against the process exiting and a <see cref="ReadyTimeout"/>; a port another program grabbed in between is
/// retried on a fresh one, twice;</item>
/// <item>an exit nobody asked for, once ready, is an Error line (the TUI shows it), and the next connect starts a new
/// server;</item>
/// <item>with <see cref="LlamaLaunch.VramOnly"/> (2026-10-01, the user's ask), a load that put part of the model in system
/// memory is refused: the server is stopped and the start throws with <see cref="EmbeddedLlmException.VramOnlyRefused"/>. A
/// load that exited before ready after a failed allocation says it did not fit; one that came up is checked against its
/// load lines (<see cref="LlamaLoadReport"/>) and its shared GPU memory (<see cref="VramSpill.Check"/>) — the NVIDIA
/// driver's sysmem fallback, which llama.cpp never sees, shows only there. Measured once at ready, when every buffer is
/// allocated, after the load's last line has come through the pipe (<see cref="LoadLinesWait"/>); a load with no layer line
/// is refused as not checked (<see cref="VramRefusal"/>). The report is fed only then (the same day's review): before and
/// after, lines go to the log and the tail alone. The <c>-lv 4</c> the launch passed stays for the server's life — llama-server
/// has no way to lower it at run time — so its request lines stay in the Debug log.</item>
/// <item>the kill switch (Ctrl+Alt+X, later on 2026-10-01, <see cref="Kill"/>) stops the process outside the gate, so a load in
/// progress never holds it up; that start finds its process gone and throws with <see cref="EmbeddedLlmException.Killed"/>,
/// and a server killed between ready and its record is never reported running.</item>
/// </list>
/// </summary>
public sealed partial class LlamaServerHost : ILlamaServerHost
{
    private const string Category = "EmbeddedLlm";
    private const int TailLines = 40;
    private const int PortRetries = 2;

    private readonly HttpClient _http;
    private readonly Func<int, long?> _sharedMemory;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Lock _state = new();
    private readonly Queue<string> _tail = new();

    private Process? _process;
    private bool _guarded;          // a Mac's: _process is the guard, whose stdin closing stops the server
    private string? _record;        // a Mac's unguarded start (a test host): the record this host wrote itself
    private LlamaLaunch? _launch;
    private EmbeddedServerInfo? _info;
    private LlamaLoadReport? _report;   // a start's, until it is ready (VRAM only's until its check)
    private KvPrecision _kv;            // the start in progress's cache, for its early exit's words (2026-12-02)
    private TaskCompletionSource _loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <param name="http">The client <c>/health</c> is asked through; each request carries its own short deadline.</param>
    /// <param name="sharedMemory">A process's shared GPU memory in bytes, for Embedded VRAM only (2026-10-01); <see cref="Perf.GpuMemory.ProcessSharedBytes"/> when null.</param>
    public LlamaServerHost(HttpClient? http = null, Func<int, long?>? sharedMemory = null)
    {
        _http = http ?? new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        _sharedMemory = sharedMemory ?? Perf.GpuMemory.ProcessSharedBytes;
    }

    /// <summary>How long a start may take to answer <c>/health</c> with 200: loading 5 GB from a cold disk and a first scan of the CUDA DLLs by an antivirus take their time.</summary>
    public TimeSpan ReadyTimeout { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// How long a VRAM-only start waits, after <c>/health</c> answered 200, for the load's last line (<c>model loaded</c>) to come
    /// through the pipe (2026-10-01, the review's finding): checked sooner, a host buffer still in the pipe is missing from the
    /// allowance and a clean load reads as a spill. Past it the check runs on what came.
    /// </summary>
    public TimeSpan LoadLinesWait { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// How long a start with VRAM only off waits, after <c>/health</c> answered 200, for the load's last line, so its layer split is in
    /// (2026-12-04): the line prints during the load, before ready, and only the pipe can lag. Short, unlike <see cref="LoadLinesWait"/>: a
    /// build that never prints <c>model loaded</c> costs a second, and the split is taken as it then stands.
    /// </summary>
    public TimeSpan LayerLineGrace { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// The guard's executable on a Mac (2026-10-07, <see cref="LlamaGuard"/>): this app's own by default; null — a test host's
    /// — starts the server directly and records it here. Unused on Windows.
    /// </summary>
    public string? GuardExecutable { get; init; } = LlamaGuard.DefaultExecutable();

    /// <summary>
    /// <c>llama-fit-params</c>, for <i>Embedded KV cache</i> <c>fit</c> (2026-12-02, <see cref="KvFitPicker"/>); a test's fake stands in. Run inside
    /// the start, after the old server has stopped: it reads the free memory now.
    /// </summary>
    public IFitProbe FitProbe { get; init; } = new LlamaFitProbe();

    public EmbeddedServerInfo? Running
    {
        get
        {
            lock (_state)
            {
                return _info;
            }
        }
    }

    public async Task<EmbeddedServerInfo> EnsureRunningAsync(LlamaLaunch launch, EmbeddedModel model, Action<string>? phase, CancellationToken cancellationToken, Func<CancellationToken, Task>? beforeLoad = null)
    {
        ArgumentNullException.ThrowIfNull(launch);
        ArgumentNullException.ThrowIfNull(model);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            lock (_state)
            {
                if (_info is { } info && _launch == launch && _process is { HasExited: false })
                {
                    return info;
                }
            }

            // A real load (2026-10-26): what holds the GPU besides — a Docker server — goes first. Under _gate; the Docker host's gate is taken
            // inside, and Docker code never calls into a llama host, so the order can't invert.
            if (beforeLoad is not null)
            {
                await beforeLoad(cancellationToken).ConfigureAwait(false);
            }

            StopCore();
            var kv = await ResolveKvAsync(launch, phase, cancellationToken).ConfigureAwait(false);   // the precision, and fit's reason
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    return await StartAsync(launch, model, phase, kv, cancellationToken).ConfigureAwait(false);
                }
                catch (EmbeddedLlmException ex) when (ex.PortInUse && attempt < PortRetries)
                {
                    DiagnosticLog.Info(Category, "The port was taken before llama-server bound it; trying another.");
                }
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Stop()
    {
        _gate.Wait();
        try
        {
            StopCore();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// <see cref="StopCore"/> outside <c>_gate</c>, which a start holds for its whole load (2026-10-01, the kill switch): the
    /// state is read and cleared under <c>_state</c>, so the start in progress finds its process gone and reports the kill
    /// (<see cref="StartAsync"/>).
    /// </summary>
    public bool Kill()
    {
        bool had;
        lock (_state)
        {
            had = _process is not null;
        }

        StopCore();
        return had;
    }

    public ValueTask DisposeAsync()
    {
        StopCore();
        _gate.Dispose();
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// The launch's KV cache (2026-12-02): a fixed <i>Embedded KV cache</i> as named; <c>fit</c> picked by <see cref="KvFitPicker"/> under the
    /// "fitting the cache" phase, the pick logged (a warning when nothing passed and <c>16-bit</c> was taken). The CPU backend has no GPU to
    /// fit, so its cache stays 16-bit.
    /// </summary>
    private async Task<KvChoice> ResolveKvAsync(LlamaLaunch launch, Action<string>? phase, CancellationToken cancellationToken)
    {
        if (EmbeddedKvCache.Fixed(launch.KvCache) is { } fixedKv)
        {
            return new KvChoice(fixedKv, null);
        }

        if (launch.Backend == LlamaBackend.Cpu)
        {
            return new KvChoice(KvPrecision.Sixteen, EmbeddedLlmText.KvWhyCpu);
        }

        phase?.Invoke(EmbeddedLlmText.FittingCacheLabel);
        string tool = Path.Combine(launch.WorkingDirectory, LlamaRelease.FitParamsFile(launch.Backend));
        int margin = KvFitPicker.MarginMiB(launch, FileBytes(launch.MmprojPath), FileBytes(launch.DrafterPath));
        var pick = await KvFitPicker.PickAsync(FitProbe, File.Exists(tool) ? tool : null, launch, margin, cancellationToken).ConfigureAwait(false);
        if (pick.Warn)
        {
            DiagnosticLog.Warn(Category, pick.Reason);
        }
        else
        {
            DiagnosticLog.Info(Category, pick.Reason);
        }

        return new KvChoice(pick.Precision, pick.Why);
    }

    /// <summary>A file's length, or 0 when there is none to read.</summary>
    private static long FileBytes(string? path)
    {
        try
        {
            return path is not null && File.Exists(path) ? new FileInfo(path).Length : 0;
        }
        catch (IOException)
        {
            return 0;
        }
        catch (UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private async Task<EmbeddedServerInfo> StartAsync(LlamaLaunch launch, EmbeddedModel model, Action<string>? phase, KvChoice choice, CancellationToken cancellationToken)
    {
        int port = FreeLoopbackPort();
        string key = RandomNumberGenerator.GetHexString(32, lowercase: true);
        var kv = choice.Precision;
        var arguments = LlamaArguments.Build(launch, port, key, kv, FileBytes(launch.DrafterPath));

        // A Mac (2026-10-07): servers an app that is gone left behind are killed first, and this one starts under the guard.
        bool mac = OperatingSystem.IsMacOS();
        string records = LlamaRecords.Folder(Path.GetDirectoryName(launch.WorkingDirectory) ?? launch.WorkingDirectory);
        string? guard = mac ? GuardExecutable : null;
        if (mac)
        {
            LlamaRecords.Sweep(Path.GetDirectoryName(launch.WorkingDirectory) ?? launch.WorkingDirectory);
        }

        var start = new ProcessStartInfo(guard ?? launch.Executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = guard is not null,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false),
            WorkingDirectory = launch.WorkingDirectory,
        };
        foreach (var argument in guard is not null ? LlamaGuard.Arguments(records, launch.Executable, arguments) : arguments)
        {
            start.ArgumentList.Add(argument);
        }

        // The app's secrets stay here (later on 2026-10-19, the third shell review): a downloaded server, or the guard that starts one, gets none.
        Shell.ChildEnvironment.Withhold(start.Environment);

        lock (_state)
        {
            _tail.Clear();
            _kv = kv;
            _report = new LlamaLoadReport();   // every start's since 2026-12-04: the layer split
            _loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        var process = new Process { StartInfo = start, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) => OnLine(e.Data);
        process.ErrorDataReceived += (_, e) => OnLine(e.Data);
        process.Exited += (_, _) => OnExited(process);

        DiagnosticLog.Info(Category, string.Create(CultureInfo.InvariantCulture, $"Starting {launch.Executable} for {model.Id} on 127.0.0.1:{port} ({LlamaRelease.Name(launch.Backend)}, context {launch.ContextSize}, GPU layers {launch.GpuLayers}, fit target {(LlamaArguments.ServerFitTargetMiB(launch, FileBytes(launch.DrafterPath)) is { } fit ? fit.ToString(CultureInfo.InvariantCulture) + " MiB" : "default")}, vision {(launch.Vision ? "on" : "off")}, VRAM only {(launch.VramOnly ? "on" : "off")}, KV cache {EmbeddedKvCache.Word(kv)})."));
        try
        {
            if (!process.Start())
            {
                throw new EmbeddedLlmException(EmbeddedLlmText.StartFailed(Path.GetFileName(launch.Executable) + " did not start"));
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            process.Dispose();
            throw new EmbeddedLlmException(EmbeddedLlmText.StartFailed(ex.Message));
        }

        ChildJob.Assign(process);
        string? record = mac && guard is null ? LlamaRecords.Write(records, Environment.ProcessId, process, launch.Executable) : null;
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        lock (_state)
        {
            _process = process;
            _guarded = guard is not null;
            _record = record;
            _launch = launch;
        }

        LayerSplit? layers;
        try
        {
            await WaitReadyAsync(process, port, model, phase, cancellationToken).ConfigureAwait(false);
            if (launch.VramOnly)
            {
                await CheckVramAsync(process.Id, launch.Backend, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await WaitLayerLineAsync(cancellationToken).ConfigureAwait(false);
            }

            // Read before the finally lets the report go (2026-12-04).
            lock (_state)
            {
                layers = _report?.MainLayers;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException && Killed(process))
        {
            // The kill switch took the process mid-load (2026-10-01): whatever the load then saw is the kill's.
            throw new EmbeddedLlmException(EmbeddedLlmText.KilledStart(model), killed: true);
        }
        catch
        {
            StopCore();
            throw;
        }
        finally
        {
            lock (_state)
            {
                _report = null;   // checked or failed: later lines go to the log and the tail alone
            }
        }

        var info = new EmbeddedServerInfo(new Uri(string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}/v1")), port, key, launch.Backend, model.Id, launch.Vision, choice, layers);
        lock (_state)
        {
            // A kill between ready and here leaves no server to report: Running would name a dead process.
            if (ReferenceEquals(_process, process))
            {
                _info = info;
            }
        }

        if (Killed(process))
        {
            throw new EmbeddedLlmException(EmbeddedLlmText.KilledStart(model), killed: true);
        }

        DiagnosticLog.Info(Category, string.Create(CultureInfo.InvariantCulture, $"llama-server is ready on 127.0.0.1:{port} (pid {process.Id})."));
        return info;
    }

    /// <summary>
    /// A start with VRAM only off (2026-12-04): waits up to <see cref="LayerLineGrace"/> for the load's last line, so the layer split is in;
    /// past it the split stands as it is (often already in), noted at Debug.
    /// </summary>
    private async Task WaitLayerLineAsync(CancellationToken cancellationToken)
    {
        Task loaded;
        lock (_state)
        {
            loaded = _loaded.Task;
        }

        try
        {
            await loaded.WaitAsync(LayerLineGrace, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            DiagnosticLog.Debug(Category, EmbeddedLlmText.LayerLineLate(LayerLineGrace));
        }
    }

    /// <summary>
    /// Embedded VRAM only's check of a server that came up: waits for the load's last line (<see cref="LoadLinesWait"/>),
    /// then throws when the load spilled into system memory or could not be checked.
    /// </summary>
    private async Task CheckVramAsync(int pid, LlamaBackend backend, CancellationToken cancellationToken)
    {
        Task loaded;
        lock (_state)
        {
            loaded = _loaded.Task;
        }

        try
        {
            await loaded.WaitAsync(LoadLinesWait, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            DiagnosticLog.Warn(Category, EmbeddedLlmText.VramLoadLineLate(LoadLinesWait));
        }

        long? shared = _sharedMemory(pid);
        LlamaLoadReport report;
        lock (_state)
        {
            report = _report ?? new LlamaLoadReport();
        }

        // Metal (2026-10-07) has no shared GPU memory to read — the memory is unified, and llama.cpp sees every buffer it puts
        // on MTL0 — so the layer line alone decides there, and nothing is missing to warn about.
        if (shared is null && backend != LlamaBackend.Metal)
        {
            DiagnosticLog.Warn(Category, EmbeddedLlmText.VramSharedNotRead);
        }

        DiagnosticLog.Info(Category, EmbeddedLlmText.VramCheckSummary(report, shared));
        if (VramRefusal(report, shared) is { } refusal)
        {
            // The spill rides along (2026-12-11, Item #2): the host's text stays the fallback, the service words the advice with the settings.
            throw new EmbeddedLlmException(EmbeddedLlmText.StartFailed(refusal), vramOnlyRefused: true) { Spill = report.TotalLayers == 0 ? null : VramSpill.Check(report, shared) };
        }
    }

    /// <summary>
    /// Why Embedded VRAM only refuses a load that came up, or null to keep it (2026-10-01): no layer line at all is a load
    /// that could not be checked (the review's finding — it used to pass as 0 of 0 layers on the CPU); else what
    /// <see cref="VramSpill.Check"/> finds.
    /// </summary>
    internal static string? VramRefusal(LlamaLoadReport report, long? sharedBytes)
    {
        ArgumentNullException.ThrowIfNull(report);
        if (report.TotalLayers == 0)
        {
            return EmbeddedLlmText.VramNotChecked;
        }

        return VramSpill.Check(report, sharedBytes) is { } spill ? EmbeddedLlmText.VramSpilled(spill) : null;
    }

    /// <summary>Whether <paramref name="process"/> is no longer this host's: <see cref="Kill"/> took it (a start's own failures stop it only after this is asked).</summary>
    private bool Killed(Process process)
    {
        lock (_state)
        {
            return !ReferenceEquals(_process, process);
        }
    }

    /// <summary>Whether a VRAM-only start's load lines include a failed device allocation.</summary>
    private bool OutOfMemory()
    {
        lock (_state)
        {
            return RefusesForMemory(_launch?.VramOnly == true, _report);
        }
    }

    /// <summary>
    /// Whether an exit before ready is VRAM only's "did not fit" (2026-10-01): a VRAM-only start whose load lines include a failed device
    /// allocation. Every start keeps a report since 2026-12-04 (the layer split), so an ordinary start's out-of-memory exit stays an early
    /// exit, which auto's CUDA to Vulkan fallback sees.
    /// </summary>
    internal static bool RefusesForMemory(bool vramOnly, LlamaLoadReport? report) => vramOnly && report?.OutOfMemory == true;

    private async Task WaitReadyAsync(Process process, int port, EmbeddedModel model, Action<string>? phase, CancellationToken cancellationToken)
    {
        var health = new Uri(string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}/health"));
        var watch = Stopwatch.StartNew();
        bool loadingSaid = false;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (process.HasExited)
            {
                // Let the output pumps flush the last lines, which say why.
                await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);

                // A VRAM-only load that failed an allocation and then exited did not fit (2026-10-01). Only an exit
                // before ready (the same day's review): a timeout or a crash with a non-fatal allocation line in the log is
                // what it is, and auto's CUDA to Vulkan fallback still sees it.
                if (OutOfMemory())
                {
                    throw new EmbeddedLlmException(EmbeddedLlmText.StartFailed(EmbeddedLlmText.VramDidNotFit), vramOnlyRefused: true);
                }

                throw EarlyExit(process.ExitCode, ErrorTail(), raw: RawTail(), kv: StartKv(), model: model.Display, outOfMemory: ReportOutOfMemory());
            }

            try
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                deadline.CancelAfter(TimeSpan.FromSeconds(2));
                using var response = await _http.GetAsync(health, deadline.Token).ConfigureAwait(false);
                if (response.IsSuccessStatusCode)
                {
                    return;
                }

                if (response.StatusCode == HttpStatusCode.ServiceUnavailable && !loadingSaid)
                {
                    loadingSaid = true;
                    phase?.Invoke(EmbeddedLlmText.LoadingLabel(model));
                }
            }
            catch (HttpRequestException)
            {
                // Not listening yet.
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // This one request timed out; the loop decides.
            }

            if (watch.Elapsed > ReadyTimeout)
            {
                throw new EmbeddedLlmException(EmbeddedLlmText.StartFailed(EmbeddedLlmText.StartTimeout(ReadyTimeout)));
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken).ConfigureAwait(false);
        }
    }

    private void StopCore()
    {
        Process? process;
        bool guarded;
        string? record;
        lock (_state)
        {
            process = _process;
            guarded = _guarded;
            record = _record;
            _process = null;
            _guarded = false;
            _record = null;
            _launch = null;
            _info = null;
        }

        if (process is null)
        {
            return;
        }

        try
        {
            if (!process.HasExited)
            {
                // A Mac's guard (2026-10-07): its stdin closed, it kills the server and removes the record; the tree's kill
                // stays for a guard that does not go.
                if (guarded)
                {
                    process.StandardInput.Close();
                    process.WaitForExit(5000);
                }

                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit(5000);
                }

                DiagnosticLog.Info(Category, "Stopped llama-server.");
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException or AggregateException)   // a tree kill's gathered failures too (2026-12-03, the review's #90)
        {
            DiagnosticLog.Debug(Category, "Stopping llama-server: " + ex.Message);
        }
        finally
        {
            LlamaRecords.Remove(record);
            process.Dispose();
        }
    }

    private void OnLine(string? line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return;
        }

        DiagnosticLog.Debug(Category, line);
        lock (_state)
        {
            if (_report is { } report)
            {
                report.Add(line);
                if (report.Loaded)
                {
                    _loaded.TrySetResult();
                }
            }

            _tail.Enqueue(line.Trim());
            while (_tail.Count > TailLines)
            {
                _tail.Dequeue();
            }
        }
    }

    private void OnExited(Process process)
    {
        EmbeddedServerInfo? lost;
        lock (_state)
        {
            if (!ReferenceEquals(process, _process) || _info is null)
            {
                return;   // a stop we asked for, or a start that fails on its own path
            }

            lost = _info;
            _info = null;
            _launch = null;
        }

        int code;
        try
        {
            code = process.ExitCode;
        }
        catch (InvalidOperationException)
        {
            code = -1;
        }

        DiagnosticLog.Error(Category, EmbeddedLlmText.Exited(code, ErrorTail(), RestartsAfterCrash) + $" ({lost.ModelId})");
        Exited?.Invoke(lost);   // outside the lock, after the guard for a stop we asked for (2026-11-16, #44)
    }

    public event Action<EmbeddedServerInfo>? Exited;

    public bool RestartsAfterCrash { get; set; }

    /// <summary>Every kept line, joined: <see cref="EarlyExit"/> reads llama.cpp's flash-attention refusal there, which says neither "error" nor "fail".</summary>
    private string RawTail()
    {
        lock (_state)
        {
            return string.Join("\n", _tail);
        }
    }

    /// <summary>Whether the start in progress's load lines include a failed device allocation, VRAM only or not (2026-12-10, <see cref="LoadFailure"/>'s guard).</summary>
    private bool ReportOutOfMemory()
    {
        lock (_state)
        {
            return _report?.OutOfMemory == true;
        }
    }

    /// <summary>The start in progress's cache.</summary>
    private KvPrecision StartKv()
    {
        lock (_state)
        {
            return _kv;
        }
    }

    /// <summary>The lines that say what went wrong (<see cref="ErrorLines"/>).</summary>
    private string ErrorTail()
    {
        string[] lines;
        lock (_state)
        {
            lines = _tail.ToArray();
        }

        return ErrorLines(lines);
    }

    /// <summary>
    /// The lines that say what went wrong: those mentioning an error or failure among the last kept, else the last three. A model load's own
    /// error line leads when there is one (2026-12-10: three "failed to load model" lines after it pushed the cause out). Pure.
    /// </summary>
    internal static string ErrorLines(IReadOnlyList<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        string? load = lines.LastOrDefault(l => LoadErrorPattern().IsMatch(l));
        var errors = lines.Where(l => !ReferenceEquals(l, load)
                && (l.Contains("error", StringComparison.OrdinalIgnoreCase) || l.Contains("fail", StringComparison.OrdinalIgnoreCase)))
            .TakeLast(load is null ? 3 : 2).ToList();
        if (load is not null)
        {
            errors.Insert(0, load);
        }

        return string.Join(" / ", errors.Count > 0 ? errors : lines.TakeLast(3));
    }

    /// <summary>
    /// Why llama.cpp couldn't read the model, from its output (2026-12-10, the user's Qwen4 35B A3B on b12262): the text after the last
    /// <c>error loading model…: </c> on the last line that has one, so <c>error loading model: error loading model vocabulary: unknown pre-tokenizer
    /// type: 'qwen4'</c> gives <c>unknown pre-tokenizer type: 'qwen4'</c>. Null when there is none, and when the reason is memory or a backend's
    /// (llama.cpp reports a failed allocation the same way: "unable to allocate CUDA0 buffer"), which stays an ordinary early exit and keeps
    /// <c>auto</c>'s fallback. The server and <c>llama-fit-params</c> word it alike (both checked on b12262; the words are in b13146's <c>llama.dll</c>). Colors are dropped first. Pure.
    /// </summary>
    public static string? LoadFailure(string? output)
    {
        string? reason = null;
        foreach (var line in ColorPattern().Replace(output ?? "", "").Split('\n'))
        {
            var matches = LoadErrorPattern().Matches(line);
            if (matches.Count > 0)
            {
                var last = matches[^1];
                reason = line[(last.Index + last.Length)..].Trim();
            }
        }

        return string.IsNullOrEmpty(reason) || EmbeddedLlmService.OutOfMemory(reason) || NotTheFile().IsMatch(reason) ? null : reason;
    }

    [GeneratedRegex(@"error loading model[^:]*: ", RegexOptions.CultureInvariant)]
    private static partial Regex LoadErrorPattern();

    [GeneratedRegex(@"allocate|buffer|CUDA|Vulkan|ggml_backend", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex NotTheFile();

    [GeneratedRegex(@"\x1b\[[0-9;]*m", RegexOptions.CultureInvariant)]
    private static partial Regex ColorPattern();

    /// <summary>
    /// What a server that ended before it was ready throws. A DLL it couldn't find, when that's the Visual C++ runtime (2026-11-04), gets the
    /// runtime's text. Only the one DLL the server itself imports bars the CUDA to Vulkan fallback, since the next build needs that too (2026-11-04, review P4-10: an older redist lacking <c>msvcp140_1</c> plus a missing CUDA DLL stopped a Vulkan build that would have run). <paramref name="vcLoads"/> stands in for the loader in a test.
    /// </summary>
    /// A quantized cache on a backend where flash attention stays off (2026-12-02: llama.cpp's "quantized V cache requires flash_attn to be
    /// enabled", in <paramref name="raw"/>, all the kept lines) says which setting to change. A model llama.cpp couldn't read (2026-12-10,
    /// <see cref="LoadFailure"/>) says so with the reason and is <see cref="EmbeddedLlmException.ModelUnreadable"/>, unless the load report saw
    /// memory run out (<paramref name="outOfMemory"/>); <paramref name="model"/> is the model's display name.
    public static EmbeddedLlmException EarlyExit(int code, string tail, Func<string, bool>? vcLoads = null, string? raw = null, KvPrecision kv = KvPrecision.Sixteen,
        string? model = null, bool outOfMemory = false)
    {
        if (code == App.VcRuntime.DllNotFoundExitCode && App.VcRuntime.Missing(vcLoads) is { } library)
        {
            return new EmbeddedLlmException(EmbeddedLlmText.StartFailed(App.VcRuntimeText.Missing(library)), runtimeMissing: App.VcRuntime.MainMissing(vcLoads), visualCppMissing: true);
        }

        if (kv != KvPrecision.Sixteen && (raw ?? tail).Contains(FlashAttentionRefusal, StringComparison.OrdinalIgnoreCase))
        {
            return new EmbeddedLlmException(EmbeddedLlmText.StartFailed(EmbeddedLlmText.KvNeedsFlashAttention(EmbeddedKvCache.Word(kv))));
        }

        // The bind failure's own line (b12262: "couldn't bind HTTP server socket, …") says neither error nor fail, so ErrorTail drops it
        // and keeps only "exiting due to HTTP server error" (2026-12-05, a review finding): it is looked for in every kept line.
        bool portInUse = tail.Contains("bind", StringComparison.OrdinalIgnoreCase)
            || (raw ?? tail).Contains(BindRefusal, StringComparison.OrdinalIgnoreCase);
        if (!portInUse && !outOfMemory && LoadFailure(raw ?? tail) is { } reason)
        {
            // The drafter's own load failing names the drafter, not the model (2026-12-11, review #27).
            string why = (raw ?? tail).Contains(DraftLoadRefusal, StringComparison.OrdinalIgnoreCase)
                ? EmbeddedLlmText.DrafterUnreadable(model, reason)
                : EmbeddedLlmText.ModelUnreadable(model, reason);
            return new EmbeddedLlmException(EmbeddedLlmText.StartFailed(why), modelUnreadable: true);
        }

        return new EmbeddedLlmException(EmbeddedLlmText.StartFailed(EmbeddedLlmText.ExitedEarly(code, tail)), portInUse);
    }

    /// <summary>
    /// The words of llama-server's failure to load the drafter (b13146's <c>llama-server-impl.dll</c> and <c>llama-common.dll</c>:
    /// <c>failed to load draft model, '%s'</c>, read 2026-12-11). Pinned.
    /// </summary>
    public const string DraftLoadRefusal = "failed to load draft model";

    /// <summary>The words of llama.cpp's refusal of a quantized V cache without flash attention (b12262; still in b13146's <c>llama.dll</c>, 2026-12-10). Pinned.</summary>
    public const string FlashAttentionRefusal = "requires flash_attn";

    /// <summary>The words of llama.cpp's failure to bind its port (b12262, <c>server-http.cpp</c>; still in b13146's, 2026-12-10): a port taken since it was picked. Pinned.</summary>
    public const string BindRefusal = "couldn't bind";

    /// <summary>A loopback port the OS has free right now; the server binds it a moment later (a race <see cref="PortRetries"/> covers).</summary>
    private static int FreeLoopbackPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }
        finally
        {
            listener.Stop();
        }
    }
}

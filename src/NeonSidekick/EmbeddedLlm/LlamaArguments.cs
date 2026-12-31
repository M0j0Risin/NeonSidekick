using System.Globalization;

namespace NeonSidekick.EmbeddedLlm;

/// <summary>
/// Everything one <c>llama-server</c> start depends on (2026-09-29). Its equality is the host's reuse test: a
/// reconnect whose launch equals the running one (a <c>/reasoning</c> change, a settings save that touched nothing
/// here) keeps the server, so gigabytes are not reloaded for nothing; any difference restarts it.
/// <paramref name="MayFallBack"/> is true when the backend was chosen by <c>auto</c>, so a CUDA start that fails
/// may be retried on Vulkan. <paramref name="Mtp"/> turns on MTP speculative decoding (2026-09-29), drafting with
/// <paramref name="DrafterPath"/> when there is one and with the weights' own head when not; toggling Embedded drafter
/// changes the launch, so it restarts the server. <paramref name="FitTargetMiB"/> (later on 2026-09-29, the user's ask:
/// <c>Embedded VRAM budget</c>) is the MiB llama.cpp's fit leaves free on each GPU, null for its own default; a change
/// restarts the server too. <paramref name="Draft"/> (2026-09-30) is the model's kind of drafting, which picks the
/// <c>--spec-type</c>: MTP, or DFlash for Muse Glimmer. <paramref name="VramOnly"/> (2026-10-01, the user's ask: Embedded VRAM
/// only) puts every layer on the GPU and has the host refuse a load that spilled into system memory
/// (<see cref="LlamaServerHost"/>, <see cref="VramSpill"/>); the service passes <c>all</c> as <paramref name="GpuLayers"/> then.
/// <paramref name="KvCache"/> (2026-12-02) is <i>Embedded KV cache</i>'s word as asked (<c>fit</c>, <c>16-bit</c>, <c>8-bit</c>, <c>4-bit</c>) and
/// <paramref name="FitContext"/> <i>Embedded fit target</i>'s tokens: the host resolves <c>fit</c> to a precision at each start
/// (<see cref="KvFitPicker"/>), and keeps the launch as asked, so the next identical ask reuses the server; a change to either restarts it.
/// </summary>
public sealed record LlamaLaunch(
    string Executable,
    LlamaBackend Backend,
    string ModelPath,
    string? MmprojPath,
    string Alias,
    int ContextSize,
    string GpuLayers,
    EmbeddedSampling Sampling,
    bool MayFallBack = false,
    string? DrafterPath = null,
    bool Mtp = false,
    int? FitTargetMiB = null,
    DraftKind Draft = DraftKind.Mtp,
    bool VramOnly = false,
    string KvCache = EmbeddedKvCache.Sixteen,
    int FitContext = EmbeddedFitContext.Default)
{
    /// <summary>The runtime folder: the process's working directory, where its DLLs are found.</summary>
    public string WorkingDirectory => Path.GetDirectoryName(Executable) ?? ".";

    /// <summary>Whether the vision projector is loaded (images can be sent).</summary>
    public bool Vision => MmprojPath is not null;
}

/// <summary>
/// The <c>llama-server</c> command line (2026-09-29), pure so the tests pin it. Every flag was checked against build
/// b11258's <c>--help</c>:
/// <list type="bullet">
/// <item><c>--host 127.0.0.1</c> and a port chosen per start: loopback only, and never one of the ports the scan probes
/// (8080 is llama.cpp's default), so the scan cannot list the app's own server as a second row.</item>
/// <item><c>--api-key</c>: a random key per start, so other programs on the machine cannot use the server.</item>
/// <item><c>--alias</c>: the catalog id, what <c>/v1/models</c> lists and the requests name.</item>
/// <item><c>--jinja</c>: the model's own chat template, which is what makes tool calls work (the default in this
/// build, passed anyway so a build that flips it does not silently break tools).</item>
/// <item><c>--parallel 1</c>: one slot owning the whole context, so <c>/props</c>' <c>n_ctx</c> is the context the
/// user set; the app's background requests (titles, reflection) queue behind the turn.</item>
/// <item><c>--no-webui</c>, <c>--log-colors off</c>: no web page to serve, no ANSI codes in the log lines.</item>
/// <item><c>--temp</c>/<c>--top-p</c>/<c>--top-k</c>: the model card's sampling as the server's defaults; a request's
/// own values (<c>/sampling</c>) still win.</item>
/// <item><c>-md</c> (<c>--spec-draft-model</c>) and <c>--spec-type draft-mtp</c> (2026-09-29): MTP speculative decoding,
/// in b11258 since llama.cpp PR #23398 (Gemma 4 MTP, 2026-06-07). With a drafter file (Gemma 4's <c>mtp-*.gguf</c>) both;
/// with a head inside the weights (Qwen3.8's NextN) the type alone, and the server builds the draft context on the
/// target's own weights. The target verifies every drafted token, so the answer is the same, only faster.
/// <c>--spec-type draft-dflash</c> instead (2026-09-30) for a DFlash drafter (Muse Glimmer's, <see cref="DraftKind.DFlash"/>),
/// in b11258's speculative types beside <c>draft-mtp</c>; always with <c>-md</c>, there being no DFlash head in any weights.</item>
/// <item><c>--fit-target &lt;MiB&gt;</c> (later on 2026-09-29, the user's ask: "a maximum VRAM budget, like 92%"): the margin
/// llama.cpp's fit — <c>--fit on</c>, the default in b11258 — leaves free on each device, 1024 MiB unless given; a budget
/// of <i>p</i> % of the biggest adapter's dedicated memory is a margin of (100 − <i>p</i>) % of it
/// (<see cref="EmbeddedVramBudget.FitTargetMiB"/>). Fit moves only what was left unset — an omitted <c>-c</c> (the context
/// shrinks first, down to <c>--fit-ctx</c>'s 4096) and <c>-ngl auto</c> — so a set context and layer count change nothing.
/// It measures free memory at the start: what other programs take later is not held back. Not passed on the CPU backend.</item>
/// <item><c>-c</c> only for a set context (2026-09-30, the user's report: context fit ran at a ninth of the speed). An
/// Embedded context size of 0 omits it: llama.cpp reads <c>-c 0</c> as a context the user set — the model's whole window
/// — so fit could not shrink it and moved layers to the CPU instead. Measured that day on an RTX 5090 with Qwen3.8 27B
/// NVFP4: <c>-c 0</c> took 262144 tokens with 51 of the layers on the GPU and ran at 12 tokens/s; no <c>-c</c> fitted
/// 113152 tokens (84992 under a 91 % budget) with every layer on the GPU at ~107–111 tokens/s, as <c>-c 32768</c> ran.</item>
/// <item>With <see cref="LlamaLaunch.VramOnly"/> (2026-10-01): <c>-ngld all</c> beside a drafter, so its layers stay on the GPU as
/// the weights' do (<c>-ngl all</c>, from the service). <c>-lv 4</c>, the level at which b11258 logs the load lines the host
/// checks (<see cref="LlamaLoadReport"/>; about 28 more Debug lines a request), was VRAM only's and is every start's since 2026-12-04, for the
/// layer counts the Embedded tab shows (<see cref="LoadVerbosity"/>). With <c>-ngl all</c> fit still shrinks an unset
/// context — Qwen3.8 27B NVFP4 that day: 262144 to 137984 tokens, all 66 layers on the GPU — and with a set one it gives up
/// ("n_gpu_layers already set by user"), so a context that does not fit fails to allocate instead of moving layers.</item>
/// <item><c>-b 2048 -ub 2048</c> on CUDA (2026-12-02, the user's yes, no setting): measured that day with the pinned <c>llama-bench</c> on
/// Qwen3.8 27B Q5, RTX 5090, flash attention on, all layers: 44k tokens read at 3,243 tok/s with the default micro-batch of 512, 3,361 at 1024,
/// 3,408 at 2048 (+5%), 3,380 at 4096; 8k 3,907 → 3,961. Its compute buffer is about four times 512's (242 MiB in that day's log; the fit tool
/// projected 557 → 2,228 MiB). Only CUDA was measured, so Vulkan, the CPU (a bigger batch is more RAM for no proven gain) and Metal keep
/// llama.cpp's defaults.</item>
/// <item><c>-ctk</c>/<c>-ctv</c> (2026-12-02, <i>Embedded KV cache</i>): <c>q8_0</c> or <c>q4_0</c> for a quantized cache; nothing for f16,
/// llama.cpp's default. A quantized V cache needs flash attention, which <c>-fa auto</c> (the default, not passed) turns on where it can.</item>
/// <item><c>--load-mode none</c> with <see cref="LlamaLaunch.VramOnly"/> on CUDA and Vulkan (2026-12-29, the user's ask: the app "munches RAM"; b13146's
/// name for what was <c>--no-mmap</c>, which it refuses): the weights are read into the GPU without mapping the file, whose pages otherwise stay in RAM
/// beside the copy on the GPU (<see cref="Unmapped"/>, with the measurements).</item>
/// </list>
/// </summary>
public static class LlamaArguments
{
    /// <summary>The prompt-reading batch and micro-batch on CUDA (2026-12-02, measured +5%). Pinned.</summary>
    public const int CudaBatch = 2048;

    /// <summary>
    /// What a draft context takes on the GPU beyond any drafter file, in MiB (2026-12-02): the head's cache, compute buffer and hidden-state rows,
    /// measured 512 + 784 + 40 = 1,336 MiB on Qwen3.8 27B Q5's MTP head at 131k with the main micro-batch of 2048 (~609 at 102k at 512, the
    /// morning's log). llama.cpp's own fit leaves it out, so the 89% budget ran at ~93% (the user's screenshot); it is added to the margin.
    /// <para>The draft context keeps the main micro-batch and an f16 cache (the user's pick, option B: precision and speed over memory). Measured
    /// that day through the server (8-bit main cache, 131k, a fresh 44k-token prompt, three runs): <c>--spec-draft-n-ubatch 512</c> cut its compute
    /// buffer to 196 MiB for prompt reading 3,265 → 3,172 tok/s (−2.8%); an 8-bit draft cache (<c>-ctkd</c>/<c>-ctvd</c>) shrank its cache by 240 MiB
    /// and grew its compute buffer by 560. Neither is passed.</para> Pinned. MTP's since 2026-12-11 (<see cref="DraftContextMiB(DraftKind)"/>).
    /// </summary>
    public const int MtpDraftContextMiB = 1344;

    /// <summary>
    /// A DFlash drafter's draft context beyond its file, in MiB (2026-12-11, plan Item #6, the user's log neon-neon-20261211-095047): 2,046 MiB measured
    /// on Qwen4 35B A3B's Q8_0 DFlash drafter at <c>-ub 2048</c> (KV 20, compute 2,026), where the MTP head's 1,344 had been counted, so 700 MiB fed the
    /// spills. The compute is mostly the drafter's logits buffer, <c>-ub</c> × its vocabulary × 4 B: 1,940 of Qwen4's 2,026 (248,320 tokens). Muse
    /// Glimmer's DFlash drafter (202,048 tokens) would take about 1,680, so 2,048 overcounts it by about 360 MiB: cautious, and no log of it exists to pin.
    /// Pinned.
    /// </summary>
    public const int DFlashDraftContextMiB = 2048;

    /// <summary>The draft context <paramref name="kind"/> takes beyond any drafter file (2026-12-11): <see cref="MtpDraftContextMiB"/> or <see cref="DFlashDraftContextMiB"/>.</summary>
    public static int DraftContextMiB(DraftKind kind) => kind == DraftKind.DFlash ? DFlashDraftContextMiB : MtpDraftContextMiB;

    /// <summary>
    /// The draft model's share of the margin (2026-12-02): <see cref="DraftContextMiB(DraftKind)"/> (by the launch's kind since 2026-12-11) and a drafter
    /// file's size, or nothing without drafting.
    /// The probe's margin and the server's <c>--fit-target</c> both add it (<see cref="ServerFitTargetMiB"/>), so a budget means the whole GPU.
    /// </summary>
    public static int DraftMarginMiB(LlamaLaunch launch, long drafterBytes)
    {
        ArgumentNullException.ThrowIfNull(launch);
        if (!launch.Mtp)
        {
            return 0;
        }

        long file = launch.DrafterPath is not null ? drafterBytes : 0;
        return DraftContextMiB(launch.Draft) + (int)Math.Ceiling(file / 1_048_576.0);
    }

    /// <summary>
    /// The <c>--fit-target</c> the server gets (2026-12-02): the budget's margin (or llama.cpp's 1024 MiB with it off) plus the draft model's share;
    /// null where none is passed: the CPU backend, or no budget and no drafting (llama.cpp's own default then).
    /// </summary>
    public static int? ServerFitTargetMiB(LlamaLaunch launch, long drafterBytes)
    {
        ArgumentNullException.ThrowIfNull(launch);
        int draft = DraftMarginMiB(launch, drafterBytes);
        if (launch.Backend == LlamaBackend.Cpu || (launch.FitTargetMiB is null && draft == 0))
        {
            return null;
        }

        return (launch.FitTargetMiB ?? 1024) + draft;
    }

    /// <summary>
    /// Whether <paramref name="launch"/> loads without mapping the model file (2026-12-29): VRAM only, on a GPU with memory of its own. Measured that day
    /// on b13146, RTX 5090, the file in Windows' cache: Ornith 1.5 35B Q4_K_M on CUDA held 1.9 GB of RAM instead of 21.1 and was ready in 4.4–4.8 s instead
    /// of 8.9–13.5, on Vulkan 0.8 instead of 20.0 and 9.2 s instead of 14.1; Qwen3.8 27B NVFP4 on CUDA 2.9 instead of 17.4 and 4.9 s instead of 11.6; the
    /// same tokens/s and GPU memory. The input embeddings then sit in a pinned <c>CUDA_Host model</c> buffer, which is shared GPU memory, and
    /// <see cref="LlamaLoadReport"/> counts it: the shared memory stayed 19 to 85 MiB beyond the buffers either way, so <see cref="VramSpill"/> is unmoved.
    /// <para>Not where layers may run from RAM (VRAM only off): the mapped file's pages are memory Windows can take back, a plain buffer's aren't. Not on
    /// Metal, where the GPU shares the computer's memory and nothing was measured.</para>
    /// </summary>
    public static bool Unmapped(LlamaLaunch launch)
    {
        ArgumentNullException.ThrowIfNull(launch);
        return launch.VramOnly && launch.Backend is (LlamaBackend.Cuda or LlamaBackend.Vulkan);
    }

    /// <summary>Whether <paramref name="backend"/> takes <see cref="CudaBatch"/>: CUDA alone, the one measured.</summary>
    public static bool BigBatch(LlamaBackend backend) => backend == LlamaBackend.Cuda;

    /// <summary>
    /// The argument list for <paramref name="launch"/> on <paramref name="port"/> with <paramref name="apiKey"/>, its KV cache in
    /// <paramref name="kv"/> (the host's resolution of <see cref="LlamaLaunch.KvCache"/>); <paramref name="drafterBytes"/> is a drafter file's
    /// size, for the margin (2026-12-02).
    /// </summary>
    public static IReadOnlyList<string> Build(LlamaLaunch launch, int port, string apiKey, KvPrecision kv = KvPrecision.Sixteen, long drafterBytes = 0)
    {
        ArgumentNullException.ThrowIfNull(launch);
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);

        var args = new List<string> { "-m", launch.ModelPath };
        if (launch.MmprojPath is { } mmproj)
        {
            args.Add("--mmproj");
            args.Add(mmproj);
        }

        if (launch.Mtp)
        {
            if (launch.DrafterPath is { } drafter)
            {
                args.Add("-md");
                args.Add(drafter);
                if (launch.VramOnly)
                {
                    args.Add("-ngld");
                    args.Add(EmbeddedGpuLayers.All);
                }
            }

            args.Add("--spec-type");
            args.Add(SpecType(launch.Draft));
        }

        args.AddRange(
        [
            "--alias", launch.Alias,
            "--host", "127.0.0.1",
            "--port", port.ToString(CultureInfo.InvariantCulture),
            "--api-key", apiKey,
            "--jinja",
        ]);
        if (launch.ContextSize > 0)
        {
            args.Add("-c");
            args.Add(launch.ContextSize.ToString(CultureInfo.InvariantCulture));
        }

        args.Add("-ngl");
        args.Add(launch.GpuLayers);
        if (ServerFitTargetMiB(launch, drafterBytes) is { } fit)
        {
            args.Add("--fit-target");
            args.Add(fit.ToString(CultureInfo.InvariantCulture));
        }

        args.AddRange(
        [
            "--parallel", "1",
            "--no-webui",
            "--log-colors", "off",
            "--temp", Number(launch.Sampling.Temperature),
            "--top-p", Number(launch.Sampling.TopP),
            "--top-k", launch.Sampling.TopK.ToString(CultureInfo.InvariantCulture),
        ]);
        if (Unmapped(launch))
        {
            args.AddRange(["--load-mode", "none"]);
        }

        AddMemoryFlags(args, launch, kv, explicitFull: false);
        args.Add("-lv");
        args.Add(LoadVerbosity);

        return args;
    }

    /// <summary>
    /// The <c>llama-fit-params</c> line for <paramref name="launch"/> with its cache in <paramref name="kv"/> (2026-12-02, <i>Embedded KV cache</i>
    /// <c>fit</c>): everything of the launch that changes memory and nothing else, since the tool refuses <c>--mmproj</c>, <c>-md</c>,
    /// <c>-ngld</c>, <c>--spec-type</c> and the server's flags with "invalid argument" (checked against b12262, and b13146 on 2026-12-10): <c>-m</c>, the launch's
    /// <c>-ngl</c>, <c>-c</c> when set, <c>--parallel 1</c>, the batch on CUDA, the cache types and <c>--fit-target</c> as
    /// <paramref name="marginMiB"/> (the launch's margin plus the projector's and the drafter's memory, <see cref="KvFitPicker.MarginMiB"/>).
    /// The flags shared with <see cref="Build"/> come from the same code. Pinned.
    /// </summary>
    public static IReadOnlyList<string> FitProbe(LlamaLaunch launch, KvPrecision kv, int marginMiB)
    {
        ArgumentNullException.ThrowIfNull(launch);
        var args = new List<string> { "-m", launch.ModelPath };
        if (launch.ContextSize > 0)
        {
            args.Add("-c");
            args.Add(launch.ContextSize.ToString(CultureInfo.InvariantCulture));
        }

        args.Add("-ngl");
        args.Add(launch.GpuLayers);
        args.Add("--fit-target");
        args.Add(marginMiB.ToString(CultureInfo.InvariantCulture));
        args.AddRange(["--parallel", "1"]);
        AddMemoryFlags(args, launch, kv, explicitFull: true);
        return args;
    }

    /// <summary>The batch on CUDA and the cache types: shared by the server's line and the fit probe's, so the two can't drift.</summary>
    private static void AddMemoryFlags(List<string> args, LlamaLaunch launch, KvPrecision kv, bool explicitFull)
    {
        if (BigBatch(launch.Backend))
        {
            string batch = CudaBatch.ToString(CultureInfo.InvariantCulture);
            args.AddRange(["-b", batch, "-ub", batch]);
        }

        if (kv != KvPrecision.Sixteen || explicitFull)
        {
            string type = EmbeddedKvCache.CacheType(kv);
            args.AddRange(["-ctk", type, "-ctv", type]);
        }
    }

    /// <summary>
    /// The <c>-lv</c> every launch passes: trace, where the load lines are. VRAM only's until 2026-12-04, every start's since (the user's
    /// yes): the settings' GPU layers and CPU layers rows read the main model's <c>offloaded N/M layers to GPU</c> line on every load
    /// (<see cref="LlamaLoadReport.MainLayers"/>). Pinned. Never 5 (checked in b12262's source, 2026-12-05): at debug llama-server logs
    /// the converted request bodies and every streamed chunk (<c>SRV_DBG</c>/<c>SLT_DBG</c>), which <c>LlamaServerHost.OnLine</c> would
    /// send to the Debug log and <c>--log</c>; the trace lines at 4 carry paths, routes and the sampler chain, never a prompt.
    /// </summary>
    public const string LoadVerbosity = "4";

    /// <summary>llama.cpp's <c>--spec-type</c> for <paramref name="draft"/>: <c>draft-dflash</c> or <c>draft-mtp</c>. Pinned.</summary>
    public static string SpecType(DraftKind draft) => draft == DraftKind.DFlash ? "draft-dflash" : "draft-mtp";

    private static string Number(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}

/// <summary>
/// The <c>Embedded GPU layers</c> setting's values (2026-09-29): <c>auto</c> (llama.cpp fits what VRAM holds) or a count. <c>all</c> was one
/// until 2026-12-04 (the user's call): it was <c>Embedded VRAM only</c> without the spill check, so VRAM only is now the one way to put every
/// layer on the GPU, and a saved <c>all</c> loads as <c>auto</c> with VRAM only on (<see cref="Settings.RetiredWords"/>).
/// </summary>
public static class EmbeddedGpuLayers
{
    public const string Auto = "auto";

    /// <summary>llama.cpp's <c>-ngl</c>/<c>-ngld</c> word for every layer, which VRAM only passes; no longer a setting value.</summary>
    public const string All = "all";
    public const int Max = 999;

    /// <summary>The settings-menu wording for a bad value. Pinned.</summary>
    public const string Error = "must be auto or a whole number from 0 to 999";

    /// <summary>The canonical spelling of a valid <paramref name="setting"/> (<c>auto</c>, a plain number), or null when it is not one.</summary>
    public static string? Normalize(string? setting)
    {
        string value = (setting ?? "").Trim().ToLowerInvariant();
        if (value is Auto)
        {
            return value;
        }

        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int layers) && layers <= Max
            ? layers.ToString(CultureInfo.InvariantCulture)
            : null;
    }

    /// <summary>What a start passes: the setting when valid, else <c>auto</c>.</summary>
    public static string Effective(string? setting) => Normalize(setting) ?? Auto;
}

/// <summary>
/// The <c>Embedded context size</c> setting's range (2026-09-29): 0 to fit — the largest context the VRAM budget holds, from
/// the model's own window down to 4096 (<c>-c</c> left out, which llama.cpp's fit sizes; <c>-c 0</c> until 2026-09-30, which it
/// reads as the model's whole window; "the model's own" until later on 2026-09-29, when the user asked for the context to
/// shrink to a budget) — else 512 to 1048576 tokens, held to the model's own window (<see cref="Within"/>).
/// </summary>
public static class EmbeddedContextSize
{
    /// <summary>
    /// Fit, the user's call later on 2026-09-29 (32768 until then). A profile that saved 32768 keeps it; a new one, or one
    /// reset, fits. Pinned.
    /// </summary>
    public const int Default = 0;
    public const int Min = 512;

    /// <summary>
    /// The longest window a model here declares, Qwen4 35B's and Inkling 2 Mini's 1M (2026-12-30, the user's pick; 262144 until then, which
    /// refused lengths that fit alone already passed).
    /// </summary>
    public const int Max = 1_048_576;

    /// <summary>The settings-menu wording for a bad value. Pinned.</summary>
    public const string Error = "must be 0 (fit) or a whole number from 512 to 1048576";

    public static bool IsValid(int value) => value == 0 || (value >= Min && value <= Max);

    /// <summary>What a start passes: the setting when valid, else <see cref="Default"/>.</summary>
    public static int Effective(int value) => IsValid(value) ? value : Default;

    /// <summary>
    /// <paramref name="set"/> held to the model's own <paramref name="window"/> (2026-12-30, the user's pick): llama-server creates its context
    /// at the whole <c>-c</c> but caps what a conversation may use at the window, so the memory past it was reserved for nothing. As set for 0
    /// (fit) and with no usable window (an unread header, or a figure from Hugging Face that isn't positive). The launch's and the estimates' one rule.
    /// </summary>
    public static int Within(int set, long? window) => set > 0 && window is { } most and > 0 && most < set ? (int)most : set;
}

/// <summary>
/// The <c>Embedded VRAM budget</c> setting (later on 2026-09-29, the user's ask: "a maximum VRAM budget, like 92%, to force it
/// to stay at or under that amount"): <see cref="Fit"/>, <see cref="Off"/> — llama.cpp's own fit margin of 1 GiB per device — or a whole percent
/// from <see cref="Min"/> to <see cref="Max"/> of the biggest GPU's dedicated memory, the rest passed as <c>--fit-target</c>
/// (<see cref="LlamaArguments"/>). <see cref="Default"/> is <see cref="Fit"/> since 2026-12-11 (the user's pick; 91 % from 2026-12-02, 89 % from
/// 2026-11-12, 92 % from 2026-11-06, 91 % from 2026-09-30, off before that): a profile keeps the budget it saved.
/// <para><see cref="Fit"/> (2026-12-11, the user's idea: a spill "within a percent or two of the mark" should lower the budget itself, not refuse):
/// a start at the model's saved budget for its setup, else <see cref="FitStart"/>; under Embedded VRAM only with the context at fit, a shared-memory
/// spill starts again at <see cref="Suggest"/>'s percent, at most <see cref="FitRetries"/> times and never under <see cref="FitFloor"/>, and a clean
/// load saves its percent (<see cref="EmbeddedFitMemory"/>). The user's picks that day: at most 1 GiB below the start in at most two retries (two points
/// until later that day: 644 MiB on 32 GiB but 164 MiB on 8 GiB, while a spill is fit's estimate missing by a few hundred MiB whatever the card), the
/// budget saved per model, <c>fit</c> the default. 95 % (my recommendation): the day's two loads fell just under it (one clean at 95, one needing 94),
/// and it leaves 1.6 GiB of 32 GiB free, more than llama.cpp's own 1 GiB. 1 GiB covers every spill measured: 288 MiB that day, 527 MiB past free VRAM
/// (2026-10-01), the 756 MiB false spill (2026-12-02).</para>
/// <para><see cref="Min"/> is 10 since 2026-12-11 (the user's pick; 50 until then): the budget is how full the whole GPU may be after the load, so a low
/// one keeps room for what loads later on the card (ComfyUI keeping 20 GiB of 32 free is about 37 %). Lower is almost surely a typo.</para>
/// </summary>
public static class EmbeddedVramBudget
{
    public const int Off = 0;

    /// <summary>The self-lowering budget (2026-12-11). Stored as −1, which <see cref="Parse"/> never reads from a typed number (no sign taken). Pinned.</summary>
    public const int Fit = -1;

    /// <summary>A new profile's budget: <see cref="Fit"/> since 2026-12-11. Pinned.</summary>
    public const int Default = Fit;
    public const int Min = 10;
    public const int Max = 99;

    /// <summary>How <see cref="Off"/> reads and is typed. Pinned.</summary>
    public const string OffWord = "off";

    /// <summary>How <see cref="Fit"/> reads and is typed. Pinned.</summary>
    public const string FitWord = "fit";

    /// <summary>Where <see cref="Fit"/> starts with nothing saved, and what fit marks and room read it as. Pinned.</summary>
    public const int FitStart = 95;

    /// <summary>How far below <see cref="FitStart"/> the margin may grow, in MiB (<see cref="FitFloor"/>). Pinned.</summary>
    public const int FitDropMiB = 1024;

    /// <summary>The most starts again after the first. Pinned.</summary>
    public const int FitRetries = 2;

    /// <summary>The settings-menu wording for a bad value. Pinned.</summary>
    public const string Error = "must be fit, off or a whole percent from 10 to 99";

    public static bool IsValid(int value) => value == Off || value == Fit || value is >= Min and <= Max;

    /// <summary>
    /// A typed value (trimmed, any case, a trailing <c>%</c> allowed): <c>fit</c> is <see cref="Fit"/>, <c>off</c> or 0 is <see cref="Off"/>,
    /// <see cref="Min"/> to <see cref="Max"/> itself, anything else null (a sign is never taken, so <c>-1</c> is no <see cref="Fit"/>).
    /// </summary>
    public static int? Parse(string? text)
    {
        string value = (text ?? "").Trim();
        if (string.Equals(value, OffWord, StringComparison.OrdinalIgnoreCase))
        {
            return Off;
        }

        if (string.Equals(value, FitWord, StringComparison.OrdinalIgnoreCase))
        {
            return Fit;
        }

        value = value.TrimEnd('%').TrimEnd();
        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int percent) && percent != Fit && IsValid(percent) ? percent : null;
    }

    /// <summary>What a start uses: the setting when valid (<see cref="Fit"/> kept as itself), else <see cref="Off"/>.</summary>
    public static int Effective(int value) => IsValid(value) ? value : Off;

    /// <summary>The value as the settings row, the 🎯 button and the typed slot show it: <c>fit</c>, <c>off</c> or the number.</summary>
    public static string Word(int value) => Effective(value) switch
    {
        Fit => FitWord,
        Off => OffWord,
        var percent => percent.ToString(CultureInfo.InvariantCulture),
    };

    /// <summary>
    /// The percent a start or a reader uses (2026-12-11): <see cref="Fit"/> → <paramref name="saved"/> (the model's measured budget for its
    /// setup) or <see cref="FitStart"/>; <see cref="Off"/> → <see cref="Off"/>; a number → itself; an invalid value → <see cref="Off"/>.
    /// </summary>
    public static int StartPercent(int setting, int? saved = null) => Effective(setting) switch
    {
        Fit => saved is >= Min and <= FitStart ? saved.Value : FitStart,
        var value => value,
    };

    /// <summary>
    /// The lowest percent <see cref="Fit"/> retries down to on a GPU of <paramref name="totalBytes"/>: ⌈<see cref="FitStart"/> − <see cref="FitDropMiB"/> ÷
    /// (total MiB ÷ 100)⌉ — 92 on 32 GiB, 91 on 24, 89 on 16, 87 on 12, 83 on 8. <see cref="FitStart"/> with no total read. Pinned.
    /// </summary>
    public static int FitFloor(long totalBytes)
    {
        if (totalBytes <= 0)
        {
            return FitStart;
        }

        double point = totalBytes / 1_048_576.0 / 100;
        return Math.Max(Min, (int)Math.Ceiling(FitStart - (FitDropMiB / point) - 1e-9));
    }

    /// <summary>
    /// The budget that covers a measured shared-memory spill (2026-12-11, Item #2, the user's run: 288 MiB at 95 % on 32,187 MiB → 94): one point is
    /// the total MiB ÷ 100; with a budget on, <paramref name="budget"/> − ⌈spill ÷ point⌉; with it off (llama.cpp's 1 GiB), ⌊100 − (1024 + spill) ÷ point⌋,
    /// held to <see cref="Max"/>. A clean load sits about 100 MiB above its buffers, so the whole measured spill covers that baseline too. Null under
    /// <see cref="Min"/>, with no total read, or with no spill. <paramref name="budget"/> is a percent or <see cref="Off"/>, never <see cref="Fit"/>.
    /// </summary>
    public static int? Suggest(int budget, long totalBytes, long spillMiB)
    {
        if (totalBytes <= 0 || spillMiB <= 0)
        {
            return null;
        }

        double point = totalBytes / 1_048_576.0 / 100;
        int percent = budget == Off
            ? Math.Min(Max, (int)Math.Floor(100 - ((1024 + spillMiB) / point)))
            : budget - (int)Math.Ceiling(spillMiB / point);
        return percent >= Min ? percent : null;
    }

    /// <summary>The margin in MiB that leaves <paramref name="percent"/> of <paramref name="totalBytes"/> to fill: (100 − p) % of it, rounded half away from zero. Pinned.</summary>
    public static int FitTargetMiB(long totalBytes, int percent) =>
        (int)Math.Round(totalBytes / 1_048_576.0 * (100 - percent) / 100, MidpointRounding.AwayFromZero);
}

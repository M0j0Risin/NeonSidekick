using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Settings;

namespace NeonSidekick.HuggingFace;

/// <summary>
/// What this PC already has, for the "already here" marks and the running comparison (2026-12-05): the embedded catalog, which of its models
/// are installed, the embedded model running with the window its server reported, or the self-hosted model's id and server. <paramref name="CpuBytes"/>
/// (2026-12-11, plan Item #6): an installed model's bytes llama.cpp keeps in system memory, read from its file (<see cref="IEmbeddedLlm.CpuBytes"/>).
/// </summary>
public sealed record HfLocal(
    IReadOnlyList<EmbeddedModel> Catalog,
    Func<EmbeddedModel, bool> Installed,
    EmbeddedModel? Running = null,
    long? RunningContext = null,
    string? OtherModel = null,
    string? OtherServer = null,
    Func<EmbeddedModel, long?>? CpuBytes = null)
{
    /// <summary>Nothing here: no embedded service.</summary>
    public static readonly HfLocal None = new([], _ => false);

    /// <summary>The catalog entries that name <paramref name="repo"/> (one per quant, each pinned to a revision).</summary>
    public IReadOnlyList<EmbeddedModel> CatalogFor(HfRepo repo) =>
        Catalog.Where(m => string.Equals(m.Repository, repo.Id, StringComparison.OrdinalIgnoreCase)).ToList();

    /// <summary>📦: any catalog entry names the repo.</summary>
    public bool InCatalog(HfRepo repo) => CatalogFor(repo).Count > 0;

    /// <summary>✓: any of those entries is installed.</summary>
    public bool IsInstalled(HfRepo repo) => CatalogFor(repo).Any(Installed);

    /// <summary>The catalog entry whose weight file is <paramref name="quant"/>'s (matched by file name, not label), or null.</summary>
    public EmbeddedModel? EntryFor(HfRepo repo, HfQuant quant) =>
        CatalogFor(repo).FirstOrDefault(m => quant.Paths.Any(p => string.Equals(p[(p.LastIndexOf('/') + 1)..], EmbeddedModelCatalog.DiskName(m.Model), StringComparison.OrdinalIgnoreCase)));

    /// <summary>
    /// The running line, or null with nothing running: the <c>hf_repo</c> tool's (the Files tab's went on 2026-12-06, the user's ask: the grid
    /// says it). <paramref name="model"/> shapes the other server's model id, the one part a server reports (2026-12-06, review #57): the tool
    /// fences it. The embedded line's words are the catalog's own.
    /// </summary>
    public string? RunningLine(Func<string, string> model) =>
        Running is { } running ? HfText.RunningEmbedded(running.Display, running.Quant, running.Model.Bytes, RunningContext)
        : OtherModel is { Length: > 0 } other ? HfText.RunningOther(model(other), OtherServer ?? HfText.TheServer)
        : null;
}

/// <summary>
/// The bytes of a repo's quants that llama.cpp keeps in system memory, their input layer (2026-12-11, plan Item #6, the user's pick: one read per repo):
/// <paramref name="Smallest"/> from the smallest quant's tensor table, a lower bound for every other (a bigger quant keeps its input layer at the same
/// type or higher, so its GPU weights are overcounted, never under); <paramref name="Exact"/> by a quant's first path where its own later parts' tables
/// were read (unsloth's Qwen4 keeps <c>per_layer_token_embd</c> alone in part 2: IQ4_NL up to UD-Q4_K_XL, Q5_1 in UD-Q5, Q8_0 from UD-Q6_K).
/// </summary>
public sealed record HfInputs(long? Smallest, IReadOnlyDictionary<string, long> Exact)
{
    /// <summary>The bytes for <paramref name="quant"/>: its exact count, else the smallest's, else null.</summary>
    public long? For(HfQuant quant)
    {
        ArgumentNullException.ThrowIfNull(quant);
        return quant.Paths.Count > 0 && Exact.TryGetValue(quant.Paths[0], out long exact) ? exact : Smallest;
    }
}

/// <summary>A quant's fit: the bytes counted (exact, or the estimate), whether they are exact, and the mark (null with no marks).</summary>
public sealed record HfQuantFit(HfQuant Quant, long Bytes, bool Exact, FitMark? Mark)
{
    /// <summary>
    /// A label the embedded llama.cpp can't load (2026-12-07, <see cref="HfQuants.ForkOnly"/>): listed with its bytes, but no mark and no context
    /// (<see cref="HfText.ForkOnlyNote"/> in their place).
    /// </summary>
    public bool ForkOnly => HfQuants.IsForkOnly(Quant.Label);
}

/// <summary>
/// The fit marks for Hugging Face quants (2026-12-05), counted exactly as the embedded list counts a catalog model (<see cref="EmbeddedFit.LoadBytes"/>
/// and <see cref="EmbeddedFit.Mark(long, AppSettingsData, long?, LlamaBackend)"/>), on the GPU and backend the pickers read. With no embedded
/// service there are no marks, the pickers' rule.
/// </summary>
public sealed class HfFit
{
    public HfFit(AppSettingsData effective, long? gpuBytes, LlamaBackend backend, bool service, HfLocal? local = null)
    {
        Effective = effective ?? throw new ArgumentNullException(nameof(effective));
        GpuBytes = gpuBytes;
        Backend = backend;
        Service = service;
        Local = local ?? HfLocal.None;
        WhyNone = service ? EmbeddedFit.WhyNone(effective, gpuBytes, backend) : null;
    }

    public AppSettingsData Effective { get; }

    /// <summary>
    /// This fit under <c>/hf</c>'s compare values (2026-12-09, Items #10 and #15, the user's asks): a copy of <see cref="Effective"/> with each given
    /// value set (the KV cache's word and, for a <c>fit</c> row, its target; the budget), the GPU, backend, service and local state the same. VRAM
    /// only is the saved one since 2026-12-10 (the user's ask: off the panes). Nothing is saved; the source is left untouched.
    /// </summary>
    public HfFit With(string? kv, int? fitTarget, int? budget)
    {
        var data = AppSettings.Copy(Effective);
        if (kv is not null)
        {
            data.EmbeddedKvCache = kv;
        }

        if (fitTarget is { } target)
        {
            data.EmbeddedFitContext = target;
        }

        if (budget is { } percent)
        {
            data.EmbeddedVramBudget = percent;
        }

        return new HfFit(data, GpuBytes, Backend, Service, Local) { Inputs = Inputs };
    }

    /// <summary>
    /// The quants' bytes llama.cpp keeps in system memory, read from the repo's files (2026-12-11, plan Item #6); null before the read, or when it
    /// failed: every row then keeps the whole file on the GPU, today's cautious rule.
    /// </summary>
    public HfInputs? Inputs { get; init; }

    /// <summary>This fit with the repo's input bytes (<see cref="Inputs"/>).</summary>
    public HfFit WithInputs(HfInputs? inputs) => new(Effective, GpuBytes, Backend, Service, Local) { Inputs = inputs };

    /// <summary>
    /// A quant's bytes kept in system memory (2026-12-11, plan Item #6): a file installed here, its own (read from disk); a catalog build, the catalog's;
    /// else the repo's read (<see cref="Inputs"/>); 0 when unknown.
    /// </summary>
    public long InputBytes(HfRepo repo, HfQuant quant)
    {
        ArgumentNullException.ThrowIfNull(repo);
        ArgumentNullException.ThrowIfNull(quant);
        if (Local.EntryFor(repo, quant) is { } entry)
        {
            if (Local.Installed(entry) && Local.CpuBytes?.Invoke(entry) is { } onDisk)
            {
                return onDisk;
            }

            if (entry.CatalogCpuBytes is { } catalog)
            {
                return catalog;
            }
        }

        return Inputs?.For(quant) ?? 0;
    }

    public long? GpuBytes { get; }

    public LlamaBackend Backend { get; }

    /// <summary>Whether an embedded service exists at all (null in <c>Program</c> where the feature is missing).</summary>
    public bool Service { get; }

    public HfLocal Local { get; }

    /// <summary>Why no mark can be given, or null when marks are given (or there is no service).</summary>
    public FitNone? WhyNone { get; }

    /// <summary>Whether quants get marks.</summary>
    public bool HasMarks => Service && WhyNone is null;

    /// <summary>
    /// The fit marks' legend for these settings (2026-12-07, the user's ask, as <c>/server</c>'s since 2026-12-06): no <c>🐢 partly on the CPU</c>
    /// under <i>Embedded VRAM only</i>, where a model too big reads 🚫 (<see cref="EmbeddedFit.CanBePartlyCpu"/>). Every <c>/hf</c> place that
    /// shows the legend, the tools' text included, reads it, so the model is never told of a mark it can't see.
    /// </summary>
    public string MarksLegend => EmbeddedLlmText.FitMarksLegendFor(EmbeddedFit.CanBePartlyCpu(Effective));

    /// <summary>What a start may fill, or null without marks.</summary>
    public long? Usable => HasMarks ? EmbeddedFit.Usable(GpuBytes!.Value, Effective) : null;

    /// <summary>
    /// What a start of <paramref name="quantBytes"/> would load on the GPU for <paramref name="repo"/>: the weights less <paramref name="inputBytes"/> (what
    /// llama.cpp keeps in system memory, 2026-12-11), its smallest projector and drafter counted by the settings' rules, the drafter's draft context by
    /// its kind.
    /// </summary>
    public long LoadBytes(HfRepo repo, long quantBytes, long inputBytes = 0)
    {
        ArgumentNullException.ThrowIfNull(repo);
        long? drafter = repo.LoadsDrafter ? repo.Quants.DrafterBytes : null;   // a loadable file or built-in heads, never a kind from the name alone (2026-12-13)
        return EmbeddedFit.LoadBytes(quantBytes - Math.Clamp(inputBytes, 0, quantBytes), repo.Vision ? repo.Quants.MmprojBytes : 0, drafter, Effective, repo.Quants.DrafterKind);
    }

    /// <summary>The mark for one quant of <paramref name="bytes"/>, or null without marks.</summary>
    public FitMark? Mark(HfRepo repo, long bytes, long inputBytes = 0) => HasMarks ? EmbeddedFit.Mark(LoadBytes(repo, bytes, inputBytes), Effective, GpuBytes, Backend) : null;

    /// <summary>Every quant with its bytes (exact, else estimated from the parameters) and mark; a quant whose size can't be had is left out.</summary>
    public IReadOnlyList<HfQuantFit> Quants(HfRepo repo)
    {
        ArgumentNullException.ThrowIfNull(repo);
        var list = new List<HfQuantFit>();
        foreach (var quant in repo.Quants.Quants)
        {
            long? bytes = quant.Bytes ?? (repo.Params is { } p ? HfQuants.Estimate(p, quant.Label) : null);
            if (bytes is { } b)
            {
                list.Add(new HfQuantFit(quant, b, quant.Bytes is not null, HfQuants.IsForkOnly(quant.Label) ? null : Mark(repo, b, InputBytes(repo, quant))));
            }
        }

        return list;
    }

    /// <summary>
    /// The room left for the KV cache for one quant: usable − what it loads − projector compute (when the projector is counted) − the working
    /// buffer, or null without marks.
    /// </summary>
    public long? Room(HfRepo repo, long quantBytes, long inputBytes = 0)
    {
        if (Usable is not { } usable)
        {
            return null;
        }

        bool projector = EmbeddedFit.CountsProjector(Effective) && repo.Vision;
        return usable - LoadBytes(repo, quantBytes, inputBytes) - (projector ? KvFitPicker.ProjectorComputeBytes : 0) - EmbeddedFit.ComputeBytes(Backend);
    }

    /// <summary>The context a start would get for one quant, or null without marks.</summary>
    public HfContextPick? Context(HfRepo repo, long quantBytes, HfKvShape shape, long? modelContext, long inputBytes = 0) =>
        Room(repo, quantBytes, inputBytes) is { } room ? HfKv.Pick(shape, room, modelContext, Effective) : null;

    /// <summary>
    /// The context a quant's row shows (2026-12-06): <see cref="Context"/> by the quant's reconciled fit mark (<see cref="RowFor"/>), so a 🚫 row
    /// reads <c>—</c> and a 🐢 row nothing.
    /// </summary>
    public HfContextPick? ContextFor(HfRepo repo, HfQuantFit quant, HfKvShape shape, long? modelContext) => RowFor(repo, quant, shape, modelContext).Pick;

    /// <summary>
    /// A quant row's mark and context, worked out together (2026-12-07, review #23): the context from the real KV shape, the mark reconciled with
    /// it (<see cref="HfKv.Reconcile"/>), and the pick following the reconciled mark (<see cref="HfKv.ForMark"/>: 🐢 no cell, 🚫 <c>—</c>). With
    /// no header read yet (<paramref name="shape"/> null) the quant's own mark and no context. The Files tab and the <c>hf_repo</c> tool both
    /// read it, so the pane and the model say the same.
    /// </summary>
    public (FitMark? Mark, HfContextPick? Pick) RowFor(HfRepo repo, HfQuantFit quant, HfKvShape? shape, long? modelContext)
    {
        ArgumentNullException.ThrowIfNull(quant);
        if (quant.ForkOnly)
        {
            // Neither a mark nor a context (2026-12-07): Reconcile could give a mark back from the context.
            return (null, null);
        }

        if (shape is null)
        {
            return (quant.Mark, null);
        }

        var raw = Context(repo, quant.Bytes, shape, modelContext, InputBytes(repo, quant.Quant));
        var mark = HfKv.Reconcile(quant.Mark, raw, EmbeddedFit.CanBePartlyCpu(Effective));
        return (mark, HfKv.ForMark(mark, () => raw));
    }

    /// <summary>
    /// The Files tab's Context column heading (2026-12-06), <see cref="ContextHeader"/>'s short form: <c>Context (8-bit)</c>,
    /// <c>Context (8-bit, 32,768 set)</c>, <c>Context (32,768 set)</c>, or plain <c>Context</c> under <c>fit</c> (its rows name their precision).
    /// </summary>
    public string ContextHeading()
    {
        int set = EmbeddedContextSize.Effective(Effective.EmbeddedContextSize);
        string? setWords = set > 0 ? HfText.ContextSet(set)[("context ".Length)..] : null;
        return HfText.ContextHeading(EmbeddedKvCache.Fixed(Effective.EmbeddedKvCache) is { } fixedPrecision ? EmbeddedKvCache.Word(fixedPrecision) : null, setWords);
    }

    /// <summary>The context column's header: <c>context at 8-bit KV</c>, the set size, or the estimate's note under <c>fit</c>.</summary>
    public string ContextHeader()
    {
        int set = EmbeddedContextSize.Effective(Effective.EmbeddedContextSize);
        if (EmbeddedKvCache.Fixed(Effective.EmbeddedKvCache) is { } fixedPrecision)
        {
            return HfText.ContextAt(EmbeddedKvCache.Word(fixedPrecision)) + (set > 0 ? " · " + HfText.ContextSet(set) : "");
        }

        return set > 0 ? HfText.ContextSet(set) : HfText.ContextEstimated;
    }
}

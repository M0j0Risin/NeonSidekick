using NeonSidekick.App;
using NeonSidekick.Diagnostics;
using NeonSidekick.Speech;

namespace NeonSidekick.EmbeddedLlm;

/// <summary>Where a catalog model stands on disk.</summary>
public enum EmbeddedModelStateKind
{
    Absent,
    Partial,
    Installed,

    /// <summary>
    /// A weights file sits whole at its path but isn't the catalog's size (2026-12-11, plan Item #5, the user's pick): a copy of a file the catalog
    /// has since replaced (Qwen3.8 27B NVFP4's seven tiers, re-released with the <c>.scale</c> tensors llama.cpp b13146 requires). A download only
    /// lands at the path after its check, so it isn't one in progress. Not installed: the row says <c>update</c>, and the download deletes the old
    /// file first (<see cref="Speech.ModelStore"/> discards a wrong-size pinned file before its disk check).
    /// </summary>
    Outdated,
}

/// <summary>
/// What became of an old projector or drafter a switch left (2026-12-11, <see cref="EmbeddedModels.DropUnusedShared"/>): another installed build keeps
/// it, it was deleted, it goes at a later catalog read (a running server holds it), or it wasn't on disk.
/// </summary>
public enum SharedDrop
{
    Stays,
    Freed,
    Later,
    Absent,
}

/// <summary>A model's state and, when part-way, how far its download got (whole percent of both files).</summary>
public readonly record struct EmbeddedModelState(EmbeddedModelStateKind Kind, int Percent = 0)
{
    public static readonly EmbeddedModelState Absent = new(EmbeddedModelStateKind.Absent);
    public static readonly EmbeddedModelState Installed = new(EmbeddedModelStateKind.Installed, 100);

    public bool IsInstalled => Kind == EmbeddedModelStateKind.Installed;

    /// <summary>
    /// A <see cref="EmbeddedModelStateKind.Partial"/> whose weights are all whole (2026-12-11, the per-build choice): only the vision projector is
    /// missing, as after a switch to one not on disk. The rows say <c>vision file to download</c>, and the page offers Remove (frees …), never
    /// <c>Remove (the partial download)</c>, whose removal would delete the whole weights.
    /// </summary>
    public bool WeightsWhole { get; init; }

    /// <summary>A copy the catalog has since replaced (<see cref="EmbeddedModelStateKind.Outdated"/>).</summary>
    public bool IsOutdated => Kind == EmbeddedModelStateKind.Outdated;
}

/// <summary>
/// The embedded model's files (2026-09-29): which catalog models are installed, installing one (its weights, then its
/// vision projector, then its MTP drafter when it has one — each resumable and SHA-256-checked through
/// <see cref="ModelStore"/>), installing the llama.cpp
/// runtime a backend needs, removing a model, and pruning runtimes of builds no longer pinned. Knows nothing of
/// processes; <see cref="EmbeddedLlmService"/> puts this and <see cref="ILlamaServerHost"/> together.
///
/// <para>The catalog and the runtime specs are constructor inputs so the tests can install tiny fake files with real
/// checksums from a stubbed HTTP handler; the app passes <see cref="EmbeddedModelCatalog.Models"/> and
/// <see cref="LlamaRelease.Spec"/>.</para>
///
/// <para>Projectors and drafters live once in <c>_shared</c> (2026-10-06, the code review's catch, the user's call;
/// <see cref="EmbeddedModelCatalog.SharedPath"/>): a build whose repository's projector and drafter are already there
/// downloads its weights alone, and a removal deletes a shared file only when no other model holds it. The copies earlier
/// installs left in each model's folder are folded in by <see cref="MergeShared"/>, and read where they are until then.
/// One download at a time per shared file: the background install and a start's drafter fetch can want the same one.</para>
/// </summary>
public sealed class EmbeddedModels
{
    private const string Category = "EmbeddedLlm";

    private readonly ModelStore _store;
    private readonly Func<LlamaBackend, ArchiveSetSpec> _runtime;
    private readonly Lock _gate = new();
    private readonly Lock _mergeLock = new();
    private readonly Dictionary<string, SemaphoreSlim> _fileGates = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _inFlight = new(StringComparer.OrdinalIgnoreCase);
    private int _merged;

    /// <param name="embeddedModelsDirectory"><c>&lt;home&gt;/models/llm</c>: one folder per model.</param>
    /// <param name="llamaDirectory"><c>&lt;home&gt;/llama</c>: one folder per build and backend.</param>
    /// <param name="http">The download client (no timeout; a stub in tests).</param>
    /// <param name="catalog">The models offered; the app's <see cref="EmbeddedModelCatalog.Models"/> when null.</param>
    /// <param name="runtime">A backend's runtime spec; <see cref="LlamaRelease.Spec"/> over <paramref name="llamaDirectory"/> when null.</param>
    public EmbeddedModels(string embeddedModelsDirectory, string llamaDirectory, HttpClient http, IReadOnlyList<EmbeddedModel>? catalog = null, Func<LlamaBackend, ArchiveSetSpec>? runtime = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(embeddedModelsDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(llamaDirectory);
        ModelsDirectory = embeddedModelsDirectory;
        LlamaDirectory = llamaDirectory;
        _store = new ModelStore(embeddedModelsDirectory, http, Category);
        _builtIn = catalog ?? EmbeddedModelCatalog.ForThisMachine;
        _catalog = _builtIn;
        _readsYours = catalog is null;
        _runtime = runtime ?? (backend => LlamaRelease.Spec(llamaDirectory, backend));
        if (_readsYours)
        {
            ReloadCatalog();
        }
    }

    // The built-ins and, for the app's own (no catalog given), your catalog read from disk (2026-12-09, Item #18).
    private readonly IReadOnlyList<EmbeddedModel> _builtIn;
    private readonly bool _readsYours;
    private volatile IReadOnlyList<EmbeddedModel> _catalog;

    /// <summary>
    /// Reads your catalog again (2026-12-09, Item #18: after an install from <c>/hf</c> or a Forget): the built-ins and yours, by name then size.
    /// A catalog given to the constructor (a test's) reads yours too only when <paramref name="force"/>.
    /// <para>Since 2026-12-11 (the user's asks) the per-build choices too (<see cref="EmbeddedBuildChoices"/>: an alias, a projector, a drafter), laid
    /// over the built-ins and yours before the sort, which always runs, so an aliased build sits at its alias's place. Then the leftovers a switch
    /// couldn't delete are tried again (<see cref="DropUnusedShared"/>'s rule).</para>
    /// </summary>
    public void ReloadCatalog(bool force = false)
    {
        if (!_readsYours && !force)
        {
            return;
        }

        var choices = EmbeddedBuildChoices.Read(ModelsDirectory);
        var yours = EmbeddedBuildChoices.Apply(EmbeddedCatalogFile.LoadYours(ModelsDirectory, _builtIn)
            .Where(m => !(OperatingSystem.IsMacOS() && m.Nvfp4)).ToList(), choices);
        if (_readsYours)
        {
            EmbeddedModelCatalog.SetYours(yours);
            EmbeddedModelCatalog.SetBuildChoices(choices);
        }

        _catalog = [.. EmbeddedBuildChoices.Apply(_builtIn, choices).Concat(yours).OrderBy(m => m.Display, StringComparer.Ordinal).ThenBy(m => m.Model.Bytes)];
        if (choices.Leftovers.Count > 0)
        {
            // A choice file the leftovers can't be taken from (read-only, held; 2026-12-12 review #19) keeps them for a later read, never fails the
            // catalog read (the constructor's at start).
            try
            {
                foreach (var file in EmbeddedBuildChoices.TakeLeftovers(ModelsDirectory))
                {
                    DropUnusedShared(file);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                DiagnosticLog.Warn(Category, $"Leftovers kept for a later catalog read: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// The old projector or drafter a switch left (2026-12-11, the per-build choice): deleted, with its part-way downloads, unless a model in the catalog
    /// uses it and has weights on disk, whole or part-way (Remove's rule, <see cref="HeldByAnother"/>), or it is being fetched. A delete that fails (a
    /// running server holds it, Windows) records it as a leftover, tried again at a later catalog read.
    /// </summary>
    public SharedDrop DropUnusedShared(EmbeddedFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        string path = EmbeddedModelCatalog.SharedPath(ModelsDirectory, file);
        if (Catalog.Any(m => EmbeddedModelCatalog.Uses(m, file) && WeightsHeld(m) > 0) || InFlight(path))
        {
            return SharedDrop.Stays;
        }

        bool whole = IsWhole(path, file.Bytes);
        if (!File.Exists(path) && Partials(path).Count == 0)
        {
            return SharedDrop.Absent;
        }

        try
        {
            DeleteWithPartials(path);
            DiagnosticLog.Info(Category, $"Deleted {path}: no model uses it now.");
            return whole ? SharedDrop.Freed : SharedDrop.Absent;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Info(Category, $"Left {path} for a later catalog read: {ex.Message}");
            try
            {
                EmbeddedBuildChoices.AddLeftover(ModelsDirectory, file);
            }
            catch (Exception again) when (again is IOException or UnauthorizedAccessException)
            {
                DiagnosticLog.Warn(Category, $"Could not record {path} to delete later: {again.Message}");
            }

            return SharedDrop.Later;
        }
    }

    public string ModelsDirectory { get; }

    public string LlamaDirectory { get; }

    public IReadOnlyList<EmbeddedModel> Catalog => _catalog;

    /// <summary>The weights' bytes on disk, every part's (Item #18), whole or part-way.</summary>
    private long WeightsHeld(EmbeddedModel model) =>
        EmbeddedModelCatalog.WeightSpecs(ModelsDirectory, model).Sum(spec => HeldBytes(spec.Path, spec.ApproxBytes));

    /// <summary>The model's weights on disk (present or not).</summary>
    public string WeightsPath(EmbeddedModel model) => EmbeddedModelCatalog.WeightsSpec(ModelsDirectory, model).Path;

    /// <summary>
    /// The model's vision projector on disk (present or not): the shared copy, else a whole copy an earlier install left in the
    /// model's folder (not yet merged, or in use as the merge ran), else where the shared one goes.
    /// </summary>
    public string? MmprojPath(EmbeddedModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return model.Mmproj is { } mmproj ? SharedOnDisk(model, mmproj) : null;   // none for a text-only model (2026-12-09, Item #18)
    }

    /// <summary>The model's MTP drafter on disk (present or not), as <see cref="MmprojPath"/>; null for a model without one.</summary>
    public string? DrafterPath(EmbeddedModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return model.Drafter is { } drafter ? SharedOnDisk(model, drafter) : null;
    }

    private string SharedOnDisk(EmbeddedModel model, EmbeddedFile file)
    {
        string shared = EmbeddedModelCatalog.SharedPath(ModelsDirectory, file);
        if (IsWhole(shared, file.Bytes))
        {
            return shared;
        }

        string legacy = EmbeddedModelCatalog.LegacyPath(ModelsDirectory, model, file);
        return IsWhole(legacy, file.Bytes) ? legacy : shared;
    }

    /// <summary>
    /// Where <paramref name="model"/> stands: the weights and the projector whole is installed; any bytes of either on
    /// disk is partial (with how far); nothing is absent. The MTP drafter does not count (2026-09-29): the models
    /// installed before drafters joined the catalog stay installed, and the start fetches a missing one
    /// (<see cref="EnsureDrafterAsync"/>).
    ///
    /// <para>A whole projector with no weights is absent, not partial (2026-10-09, the user's report): it is the shared copy
    /// another build of the repository brought, so a sibling build read <c>paused · 6%</c> with nothing of its own on disk and
    /// offered to remove a partial download that held nothing to remove. Its row says <c>download</c> over the smaller size
    /// (<see cref="BytesToDownload"/>). A part-way projector still counts: that is a download of this model's that stopped.</para>
    /// </summary>
    public EmbeddedModelState State(EmbeddedModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        MergeOnce();
        long weights = WeightsHeld(model);
        long mmprojBytes = model.Mmproj?.Bytes ?? 0;   // a text-only model has none to hold (2026-12-09, Item #18)
        long mmproj = MmprojPath(model) is { } path ? HeldBytes(path, mmprojBytes) : 0;
        if (weights == model.Model.Bytes && mmproj == mmprojBytes)
        {
            return EmbeddedModelState.Installed;
        }

        if (OutdatedWeights(model) > 0)
        {
            return new EmbeddedModelState(EmbeddedModelStateKind.Outdated);   // 2026-12-11, Item #5
        }

        long held = weights + mmproj;
        return weights == 0 && (mmproj == 0 || mmproj == mmprojBytes)
            ? EmbeddedModelState.Absent
            : new EmbeddedModelState(EmbeddedModelStateKind.Partial, (int)Math.Min(99, held * 100 / (model.Model.Bytes + mmprojBytes)))
            {
                WeightsWhole = weights == model.Model.Bytes,   // only the projector to fetch: a switch's (2026-12-11), never "the partial download"
            };
    }

    /// <summary>
    /// The bytes of <paramref name="model"/>'s weights files that sit whole at their paths at another size than the catalog's (2026-12-11, plan Item #5);
    /// 0 when none does, or while a download of any part is under way (its <c>.part</c> holds bytes: that is <see cref="EmbeddedModelStateKind.Partial"/>).
    /// </summary>
    private long OutdatedWeights(EmbeddedModel model)
    {
        long old = 0;
        foreach (var spec in EmbeddedModelCatalog.WeightSpecs(ModelsDirectory, model))
        {
            try
            {
                if (ModelStore.PartialBytes(spec.Path) > 0)
                {
                    return 0;
                }

                var file = new FileInfo(spec.Path);
                if (file.Exists && file.Length != spec.ApproxBytes)
                {
                    old += file.Length;
                }
            }
            catch (IOException)
            {
                return 0;
            }
        }

        return old;
    }

    /// <summary>The catalog models that are installed, in catalog order.</summary>
    public IReadOnlyList<EmbeddedModel> Installed() => Catalog.Where(m => State(m).IsInstalled).ToList();

    /// <summary>What the installed models take on disk: each one's weights, and every shared file once however many use it.</summary>
    public long InstalledBytes()
    {
        var installed = Installed();
        return installed.Sum(m => m.Model.Bytes)
            + installed.SelectMany(EmbeddedModelCatalog.SharedFiles).DistinctBy(f => f.Sha256.ToLowerInvariant()).Sum(f => f.Bytes);
    }

    /// <summary>
    /// What installing <paramref name="model"/> would download: each of its files not already whole on disk (2026-10-06: a shared projector or
    /// drafter another build brought counts nothing). The drafter only with <paramref name="drafter"/>, as <see cref="InstallAsync"/> fetches it
    /// (2026-12-08, review fix #23: with Embedded drafter off the bar stopped short and the disk check reserved bytes never fetched).
    /// </summary>
    public long BytesToDownload(EmbeddedModel model, bool drafter = true) => FilesToFetch(model, drafter).Sum();

    /// <summary>How many files installing <paramref name="model"/> would download, as <see cref="BytesToDownload"/> counts them (2026-12-08, review fix #64).</summary>
    public int FilesToDownload(EmbeddedModel model, bool drafter = true) => FilesToFetch(model, drafter).Count();

    // The sizes of the files an install would fetch: the weights, the projector, the drafter when asked, each not already whole.
    private IEnumerable<long> FilesToFetch(EmbeddedModel model, bool drafter)
    {
        ArgumentNullException.ThrowIfNull(model);
        foreach (var spec in EmbeddedModelCatalog.WeightSpecs(ModelsDirectory, model))
        {
            if (!IsWhole(spec.Path, spec.ApproxBytes))
            {
                yield return spec.ApproxBytes;   // each part not yet whole (Item #18)
            }
        }

        foreach (var file in EmbeddedModelCatalog.SharedFiles(model))
        {
            if ((drafter || !ReferenceEquals(file, model.Drafter)) && !IsWhole(SharedOnDisk(model, file), file.Bytes))
            {
                yield return file.Bytes;
            }
        }
    }

    /// <summary>What removing <paramref name="model"/> frees: its weights, and each shared file no other model holds.</summary>
    public long FreedBytes(EmbeddedModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        long weights = OutdatedWeights(model) is > 0 and var old ? old : model.Model.Bytes;   // an outdated copy frees its own size (2026-12-11, Item #5)
        return weights + EmbeddedModelCatalog.SharedFiles(model).Where(f => !HeldByAnother(model, f)).Sum(f => f.Bytes);
    }

    /// <summary>Whether <paramref name="backend"/>'s runtime is installed and complete.</summary>
    public bool RuntimeInstalled(LlamaBackend backend)
    {
        var spec = _runtime(backend);
        return ModelStore.IsCompleteModelDirectory(spec.Path, spec.RequiredFiles);
    }

    /// <summary>What installing <paramref name="backend"/>'s runtime would download: 0 when it is installed.</summary>
    public long RuntimeBytesToDownload(LlamaBackend backend) =>
        RuntimeInstalled(backend) ? 0 : _runtime(backend).Parts.Sum(p => p.Bytes);

    /// <summary>The server executable of <paramref name="backend"/>'s runtime.</summary>
    public string Executable(LlamaBackend backend) => Path.Combine(_runtime(backend).Path, LlamaRelease.ServerFile(backend));

    /// <summary>
    /// Makes sure <paramref name="backend"/>'s runtime is installed, labelling the spinner through <paramref name="phase"/>. Behind the same per-path
    /// gate as a shared file since 2026-12-07 (the <c>/downloads</c> plan): an install job and an LLM start both wrote the one <c>.parts</c> folder
    /// before; now the second waits, then finds it present.
    /// </summary>
    public async Task<ModelResult> EnsureRuntimeAsync(LlamaBackend backend, Action<string>? phase, CancellationToken cancellationToken)
    {
        var spec = _runtime(backend);
        var result = await GatedAsync(spec.Path, spec.Display, () => _store.EnsureArchiveSetAsync(
            spec,
            VoiceSession.Progress(phase, spec.Display, spec.Parts.Sum(p => p.Bytes)),
            () => phase?.Invoke(EmbeddedLlmText.VerifyingLabel(spec.Display)),
            () => phase?.Invoke(EmbeddedLlmText.UnpackingLabel(spec.Display)),
            cancellationToken), cancellationToken).ConfigureAwait(false);
        if (result.Ok && result.Detail != "present")
        {
            PruneOldRuntimes();
        }

        return result;
    }

    /// <summary>
    /// Installs <paramref name="model"/>: the weights, then the vision projector, then the MTP drafter when it has one and
    /// <paramref name="drafter"/> is on (Embedded drafter; off, a later start with it on fetches it), each resumable and
    /// checked. A cancel keeps what arrived; the next install resumes it. <paramref name="connections"/> (2026-09-30, Embedded HF
    /// download type) is how many ranged connections each file comes down over; 1 is one stream.
    /// </summary>
    public async Task<ModelResult> InstallAsync(EmbeddedModel model, Action<string>? phase, CancellationToken cancellationToken, bool drafter = true, int connections = 1)
    {
        ArgumentNullException.ThrowIfNull(model);
        await Task.Run(() => MergeShared(copyInUse: true), cancellationToken).ConfigureAwait(false);   // a copy of an in-use file takes seconds
        ModelResult result = default!;
        foreach (var part in EmbeddedModelCatalog.WeightSpecs(ModelsDirectory, model))
        {
            // Each part in turn (2026-12-09, Item #18: split weights), resumable as one file is.
            result = await EnsureAsync(part with { Connections = connections }, phase, cancellationToken).ConfigureAwait(false);
            if (!result.Ok)
            {
                return result;
            }
        }

        var shared = new List<ModelSpec>();
        if (EmbeddedModelCatalog.MmprojSpec(ModelsDirectory, model) is { } mmprojSpec)
        {
            shared.Add(mmprojSpec);
        }

        if (drafter && EmbeddedModelCatalog.DrafterSpec(ModelsDirectory, model) is { } drafterSpec)
        {
            shared.Add(drafterSpec);
        }

        foreach (var spec in shared)
        {
            result = await EnsureSharedAsync(spec with { Connections = connections }, phase, cancellationToken).ConfigureAwait(false);
            if (!result.Ok)
            {
                return result;
            }
        }

        return new ModelResult(true, EmbeddedModelCatalog.Folder(ModelsDirectory, model), EmbeddedLlmText.Installed(model));
    }

    /// <summary>
    /// Makes sure <paramref name="model"/>'s MTP drafter is on disk (2026-09-29): a model installed before its drafter
    /// joined the catalog fetches it here, at its next start with Embedded drafter on. Null for a model without a drafter.
    /// </summary>
    public async Task<ModelResult?> EnsureDrafterAsync(EmbeddedModel model, Action<string>? phase, CancellationToken cancellationToken, int connections = 1)
    {
        ArgumentNullException.ThrowIfNull(model);
        return EmbeddedModelCatalog.DrafterSpec(ModelsDirectory, model) is { } spec
            ? await EnsureSharedAsync(spec with { Connections = connections }, phase, cancellationToken).ConfigureAwait(false)
            : null;
    }

    // A shared file's download, one at a time per file: a second caller waits, then finds it present. The path is marked in
    // flight meanwhile, so a removal or a merge leaves what is being written alone.
    private Task<ModelResult> EnsureSharedAsync(ModelSpec spec, Action<string>? phase, CancellationToken cancellationToken) =>
        GatedAsync(spec.Path, spec.Display, () =>
        {
            Directory.CreateDirectory(EmbeddedModelCatalog.SharedFolder(ModelsDirectory));
            return EnsureAsync(spec, phase, cancellationToken);
        }, cancellationToken);

    // One download at a time per path (a shared file, the runtime): a second caller waits, said on the first's row in /downloads (2026-12-07),
    // then finds it present. The path is marked in flight meanwhile, so a removal or a merge leaves what is being written alone.
    private async Task<ModelResult> GatedAsync(string path, string display, Func<Task<ModelResult>> work, CancellationToken cancellationToken)
    {
        SemaphoreSlim gate;
        lock (_gate)
        {
            if (_fileGates.TryGetValue(path, out var existing))
            {
                gate = existing;
            }
            else
            {
                gate = new SemaphoreSlim(1, 1);
                _fileGates[path] = gate;
            }
        }

        if (!gate.Wait(0, CancellationToken.None))
        {
            using var waiting = Downloads.DownloadRegistry.Current.Waiting(path, display);
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        try
        {
            lock (_gate)
            {
                _inFlight.Add(path);
            }

            return await work().ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
            {
                _inFlight.Remove(path);
            }

            gate.Release();
        }
    }

    private Task<ModelResult> EnsureAsync(ModelSpec spec, Action<string>? phase, CancellationToken cancellationToken) =>
        _store.EnsureAsync(
            spec,
            VoiceSession.Progress(phase, spec.Display, spec.ApproxBytes),
            () => phase?.Invoke(EmbeddedLlmText.VerifyingLabel(spec.Display)),
            cancellationToken);

    /// <summary>
    /// Deletes <paramref name="model"/>'s folder, partial downloads and all, then each of its shared files that no other model
    /// holds (2026-10-06): one another model's weights are on disk for, whole or part-way, or one being downloaded, stays. The
    /// caller stops a server that has the model loaded first: Windows keeps a memory-mapped file open, and the delete would
    /// fail; a shared file another model's server has open is one that model holds, so it is never in the way. Null on
    /// success, else why not.
    /// </summary>
    public string? Remove(EmbeddedModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        MergeShared();
        string folder = EmbeddedModelCatalog.Folder(ModelsDirectory, model);
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }

            foreach (var file in EmbeddedModelCatalog.SharedFiles(model))
            {
                string shared = EmbeddedModelCatalog.SharedPath(ModelsDirectory, file);
                if (!HeldByAnother(model, file) && !InFlight(shared))
                {
                    DeleteWithPartials(shared);
                }
            }

            DiagnosticLog.Info(Category, $"Removed {model.Display} ({folder}).");
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Warn(Category, $"Could not remove {model.Display}'s files: {ex.Message}");
            return ex.Message;
        }
    }

    /// <summary>
    /// Folds the projectors and drafters earlier installs kept in each model's folder into <c>_shared</c> (2026-10-06): a
    /// whole copy moves there when the shared one is missing (pinned files reach their place only after their hash matched,
    /// so the length is proof, as <see cref="ModelStore"/> holds), and is deleted when it is already there; a part-way
    /// download moves too, so it resumes, or goes once the shared file is whole. Best effort and logged: a file a running
    /// <c>llama-server</c> has open is left, read where it is (<see cref="MmprojPath"/>), and tried again by the next merge.
    /// <paramref name="copyInUse"/> (an install, never a menu's read) copies such a file into <c>_shared</c> instead, so the
    /// install does not download it again. Runs before the first state read, and at each install and removal.
    /// </summary>
    public void MergeShared(bool copyInUse = false)
    {
        Volatile.Write(ref _merged, 1);
        lock (_mergeLock)
        {
            foreach (var model in Catalog)
            {
                foreach (var file in EmbeddedModelCatalog.SharedFiles(model))
                {
                    MergeOne(model, file, copyInUse);
                }
            }
        }
    }

    private void MergeOnce()
    {
        if (Volatile.Read(ref _merged) == 0)
        {
            MergeShared();
        }
    }

    private void MergeOne(EmbeddedModel model, EmbeddedFile file, bool copyInUse)
    {
        string legacy = EmbeddedModelCatalog.LegacyPath(ModelsDirectory, model, file);
        string shared = EmbeddedModelCatalog.SharedPath(ModelsDirectory, file);
        if (!Directory.Exists(Path.GetDirectoryName(legacy)) || InFlight(shared))
        {
            return;
        }

        try
        {
            if (IsWhole(legacy, file.Bytes))
            {
                if (IsWhole(shared, file.Bytes))
                {
                    File.Delete(legacy);
                    DiagnosticLog.Info(Category, $"Deleted {legacy}: the same file is in {EmbeddedModelCatalog.SharedFolderName}.");
                }
                else
                {
                    Directory.CreateDirectory(EmbeddedModelCatalog.SharedFolder(ModelsDirectory));
                    DeleteWithPartials(shared);   // a wrong-sized leftover or a part-way download of the same file
                    try
                    {
                        File.Move(legacy, shared);
                        DiagnosticLog.Info(Category, $"Moved {legacy} to {shared}.");
                    }
                    catch (IOException) when (copyInUse)
                    {
                        string copy = shared + ".copy";
                        File.Copy(legacy, copy, overwrite: true);
                        File.Move(copy, shared);
                        DiagnosticLog.Info(Category, $"Copied {legacy} (in use) to {shared}; the copy left goes at a later merge.");
                    }
                }
            }

            var parts = Partials(legacy);
            if (parts.Count > 0)
            {
                if (IsWhole(shared, file.Bytes))
                {
                    parts.ForEach(File.Delete);
                }
                else if (!File.Exists(shared) && Partials(shared).Count == 0)
                {
                    Directory.CreateDirectory(EmbeddedModelCatalog.SharedFolder(ModelsDirectory));
                    string from = Path.GetFileName(legacy);
                    string to = Path.GetFileName(shared);
                    foreach (string part in parts)
                    {
                        File.Move(part, Path.Combine(Path.GetDirectoryName(shared)!, to + Path.GetFileName(part)[from.Length..]));
                    }

                    DiagnosticLog.Info(Category, $"Moved the part-way download of {legacy} to {shared}.");
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Info(Category, $"Left {legacy} where it is for now: {ex.Message}");
        }
    }

    // Whether a model other than this one holds the file: its weights are on disk, whole or part-way, or it is being fetched.
    private bool HeldByAnother(EmbeddedModel model, EmbeddedFile file) =>
        Catalog.Any(other => !string.Equals(other.Id, model.Id, StringComparison.OrdinalIgnoreCase)
            && EmbeddedModelCatalog.Uses(other, file)
            && WeightsHeld(other) > 0);

    private bool InFlight(string path)
    {
        lock (_gate)
        {
            return _inFlight.Contains(path);
        }
    }

    // The file and every part-way download of it: its .partial and a parallel download's parts (ModelStore.PartialPath, ParallelDownload).
    private static void DeleteWithPartials(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        Partials(path).ForEach(File.Delete);
    }

    private static List<string> Partials(string path)
    {
        string? directory = Path.GetDirectoryName(path);
        if (directory is null || !Directory.Exists(directory))
        {
            return [];
        }

        string partial = ModelStore.PartialPath(path);
        return Directory.EnumerateFiles(directory, Path.GetFileName(partial) + "*")
            .Where(f => f.Length == partial.Length || f[partial.Length] == '.')
            .ToList();
    }

    private static bool IsWhole(string path, long exact)
    {
        try
        {
            return File.Exists(path) && new FileInfo(path).Length == exact;
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>
    /// Deletes the runtime folders of builds other than <see cref="LlamaRelease.Tag"/> (best effort, logged): after the
    /// pin moves, the old build's hundreds of megabytes serve nothing. Only folders shaped <c>b&lt;digits&gt;-&lt;backend&gt;</c>.
    /// </summary>
    public void PruneOldRuntimes()
    {
        if (!Directory.Exists(LlamaDirectory))
        {
            return;
        }

        foreach (var folder in Directory.EnumerateDirectories(LlamaDirectory))
        {
            string name = Path.GetFileName(folder);
            int dash = name.IndexOf('-', StringComparison.Ordinal);
            if (dash < 2 || name[0] != 'b' || !name[1..dash].All(char.IsAsciiDigit) || name.StartsWith(LlamaRelease.Tag + "-", StringComparison.Ordinal))
            {
                continue;
            }

            try
            {
                Directory.Delete(folder, recursive: true);
                DiagnosticLog.Info(Category, $"Removed the old llama.cpp runtime {folder}.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                DiagnosticLog.Warn(Category, $"Could not remove the old llama.cpp runtime {folder}: {ex.Message}");
            }
        }
    }

    /// <summary>The bytes of a file on disk: the whole file when its length is exact, else what its partial download holds (one stream's or a parallel one's parts, <see cref="ModelStore.PartialBytes"/>).</summary>
    private static long HeldBytes(string path, long exact)
    {
        try
        {
            if (File.Exists(path) && new FileInfo(path).Length == exact)
            {
                return exact;
            }

            return Math.Min(exact, ModelStore.PartialBytes(path));
        }
        catch (IOException)
        {
            return 0;
        }
    }
}

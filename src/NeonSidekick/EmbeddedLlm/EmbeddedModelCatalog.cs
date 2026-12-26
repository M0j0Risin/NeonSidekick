using NeonSidekick.Llm;
using NeonSidekick.Speech;

namespace NeonSidekick.EmbeddedLlm;

/// <summary>
/// How a model drafts (2026-09-30, when Muse Glimmer joined): <see cref="Mtp"/> — Gemma 4's <c>mtp-*.gguf</c> heads or
/// Qwen3.8's NextN head in the weights, <c>--spec-type draft-mtp</c> — or <see cref="DFlash"/>, Muse Glimmer's
/// block-diffusion drafter file (an architecture-<c>dflash</c> GGUF that proposes 16 tokens a pass),
/// <c>--spec-type draft-dflash</c>. The target verifies every drafted token either way.
/// </summary>
public enum DraftKind
{
    Mtp,
    DFlash,
}

/// <summary>One file of a <see cref="EmbeddedModel"/>: its name in the repository, its exact size and its SHA-256 (lowercase hex).</summary>
public sealed record EmbeddedFile(string Name, long Bytes, string Sha256)
{
    /// <summary>
    /// The bytes of this weights file llama.cpp keeps in system memory, its input layer (2026-12-11, plan Item #6: the catalog's <c>"cpuBytes"</c>,
    /// measured by <c>tools/ModelCatalog.cs measure</c> at the pinned revision); null when not measured.
    /// </summary>
    public long? CpuBytes { get; init; }
}

/// <summary>The sampling a model's card recommends; passed to <c>llama-server</c> as its defaults, which a request's own values still override.</summary>
public sealed record EmbeddedSampling(double Temperature, double TopP, int TopK);

/// <summary>
/// One model the app can download and run itself: its catalog <paramref name="Id"/> (what <c>Model › Model ID</c> saves and
/// <c>llama-server</c> is told to call itself), a <paramref name="Display"/> name, the quantisation, the Hugging Face
/// repository pinned to a commit, the weights, the vision projector (<c>mmproj</c>: every model has one — a text-only
/// model was allowed for a few hours on 2026-09-29, until empero-ai's Qwen3.8 9B distill left the catalog) and the
/// recommended sampling.
/// Its MTP (multi-token prediction, speculative decoding; 2026-09-29, the user's ask: "using the drafters where
/// available") comes one of two ways: a separate small <paramref name="Drafter"/> GGUF (Gemma 4's <c>gemma4-assistant</c>
/// heads, passed as <c>-md</c>), or an <paramref name="MtpHead"/> the weights carry themselves (Qwen3.8's NextN layer,
/// <c>qwen35.nextn_predict_layers = 1</c>, which llama.cpp runs on the target's own weights when no <c>-md</c> is given).
/// Neither is a model without MTP. <paramref name="ToolCalls"/> (2026-09-29, the user's ask, for the 🛠️ column): the
/// model's chat template carries tool calls — every model in the catalog does, from its card, and <c>--jinja</c> is what
/// makes <c>llama-server</c> honour them (<see cref="LlamaArguments"/>); false is for a model that would not.
/// <paramref name="Draft"/> (2026-09-30): which kind of drafting the drafter or head does — MTP for every model but
/// Muse Glimmer, whose <paramref name="Drafter"/> is a DFlash one; it picks <c>--spec-type</c>.
/// </summary>
public sealed record EmbeddedModel(
    string Id,
    string Display,
    string Quant,
    string Repository,
    string Revision,
    EmbeddedFile Model,
    EmbeddedFile? Mmproj,
    EmbeddedSampling Sampling,
    EmbeddedFile? Drafter = null,
    bool MtpHead = false,
    bool ToolCalls = true,
    DraftKind Draft = DraftKind.Mtp)
{
    /// <summary>
    /// The build as the catalog gives it, before its per-build choices (2026-12-11, <see cref="EmbeddedBuildChoices.Apply(EmbeddedModel, EmbeddedBuildChoiceSet)"/>:
    /// an alias, a projector, a drafter); null for a build with none. The model page's pickers read the catalog's own pick from it.
    /// </summary>
    public EmbeddedModel? Catalogued { get; init; }

    /// <summary>
    /// The catalog's own name (2026-12-11, the user's ask: an alias for a long name): <see cref="Display"/> unless the build carries an alias, which
    /// <see cref="Display"/> then is. Read for the uncensored mark, the typed filters' second name and the model page's status line.
    /// </summary>
    public string CatalogDisplay => Catalogued?.Display ?? Display;

    /// <summary>Whether the build shows an alias in place of its catalog name.</summary>
    public bool HasAlias => !string.Equals(Display, CatalogDisplay, StringComparison.Ordinal);

    /// <summary>Whether the model can draft for itself at all: a drafter file (MTP or DFlash) or a built-in head.</summary>
    public bool HasMtp => Drafter is not null || MtpHead;

    /// <summary>
    /// The catalog's measure of the weights' bytes llama.cpp keeps in system memory (2026-12-11, plan Item #6): every weights file's
    /// <see cref="EmbeddedFile.CpuBytes"/> summed, null when none was measured.
    /// </summary>
    public long? CatalogCpuBytes => WeightFiles.Any(f => f.CpuBytes is not null) ? WeightFiles.Sum(f => f.CpuBytes ?? 0) : null;

    /// <summary>
    /// Whether the model reads images (2026-09-29, the user's ask, for the 👁️ column): it carries a vision projector (<see cref="Mmproj"/>).
    /// Every built-in does; one installed from <c>/hf</c> with Vision <c>none</c> is text-only (2026-12-09, Item #18): no 👁️, no <c>--mmproj</c>.
    /// What the model can do, whatever <c>Embedded vision</c> says.
    /// </summary>
    public bool Vision => Mmproj is not null;

    /// <summary>
    /// The model card's sampling (2026-12-07, the user's asks): both sets, the thinking and the non-thinking, sent by the mode in force
    /// unless you set your own (<see cref="LlmSampling.Resolve(Settings.AppSettingsData, string?, bool, bool, ReasoningChoices?)"/>); set by the catalog, never by the name rules
    /// (<see cref="SamplingCards.For"/>), since Gemma 4 and Muse Glimmer share a triple (HauhauCS Balanced shared Gemma 4's <c>gemma-4-…</c> ids until
    /// 2026-12-12, when the uncensored builds left the built-in catalog). Null only for a model built outside the catalog (a test's).
    /// </summary>
    public SamplingCard? Card { get; init; }

    /// <summary>An NVFP4 build (2026-12-09, Item #16: the catalog file's <c>nvfp4</c> flag, the id rule until then); a Mac leaves it out.</summary>
    public bool Nvfp4 { get; init; }

    /// <summary>From your catalog (2026-12-09, Item #18: installed from <c>/hf</c>), not built in: the lists say <c>yours</c>, the page offers Forget.</summary>
    public bool Yours { get; init; }

    /// <summary>
    /// Split weights' files (2026-12-09, Item #18, the user's pick: split GGUFs supported, <c>-00001-of-00002.gguf</c> …), each with its own size and
    /// SHA-256; empty for one file. <see cref="Model"/> then stands for the whole: the first part's name (what <c>llama-server -m</c> gets; it finds
    /// the rest) and every part's bytes together, so the sizes, the fit and the lists read it unchanged.
    /// </summary>
    public IReadOnlyList<EmbeddedFile> Parts { get; init; } = [];

    /// <summary>The weights' files on disk: <see cref="Parts"/>, or <see cref="Model"/> alone.</summary>
    public IReadOnlyList<EmbeddedFile> WeightFiles => Parts.Count > 0 ? Parts : [Model];

    /// <summary>The build's own pin when its weights were installed at another commit than the file's (2026-12-10, review #9); null for the file's.</summary>
    public string? BuildRevision { get; init; }

    /// <summary>The commit the weights (and their parts) are fetched at: <see cref="BuildRevision"/>, else <see cref="Revision"/>. The projector and drafter use <see cref="Revision"/>.</summary>
    public string WeightsRevision => BuildRevision ?? Revision;

    /// <summary>
    /// Your catalog file's <c>uncensored</c> flag (2026-12-10, the user's pick): an <c>/hf</c> install writes it when the repository's id or
    /// tags said so, the tags being something the catalog doesn't keep. False for the built-ins and for installs from before.
    /// </summary>
    public bool UncensoredFlag { get; init; }

    /// <summary>
    /// Whether the model is an uncensored build (later on 2026-09-29, for the model lists' <c>uncensored</c> filter). Since 2026-12-10 (the
    /// user's ask: one rule everywhere, as <c>/hf</c>'s) one of <see cref="EmbeddedModelCatalog.UncensoredStems"/>, any case, in
    /// <see cref="Display"/>, <see cref="Id"/> or <see cref="Repository"/>, or <see cref="UncensoredFlag"/>; the name's "Uncensored" alone before.
    /// The catalog's name, never an alias (2026-12-11, <see cref="CatalogDisplay"/>): an alias without the word keeps the mark.
    /// No built-in is one since 2026-12-12 (the user's ask: the uncensored builds left the catalog; <c>/hf</c> installs one, marked by the flag or the
    /// stems). Computed, never cached: tests copy models
    /// <c>with { Id, Repository }</c>. A handful of short <c>Contains</c> per model as a list draws.
    /// </summary>
    public bool Uncensored => UncensoredFlag || EmbeddedModelCatalog.SaysUncensored(CatalogDisplay) || EmbeddedModelCatalog.SaysUncensored(Id)
        || EmbeddedModelCatalog.SaysUncensored(Repository);   // one mark for every such build since 2026-10-14 (the user's ask): the aggressive kind, ⛓️‍💥⚔️, retired
}

/// <summary>
/// The models the embedded server offers (2026-09-29, the user's picks; grown since): read from the catalog files built into the exe,
/// <c>assets/models/llm/&lt;owner&gt;/&lt;repo&gt;.json</c>, one per Hugging Face repository (2026-12-09, Item #16, the user's ask: out of C# into files
/// we can manage; <see cref="EmbeddedCatalogFile"/>, its format and rules in that folder's README; each model's history in its file's
/// <c>notes</c>). The order is the names' (ordinal: "Gemma 4 12B" before "Gemma 4 E2B"), builds of one name by size, smallest first, so a
/// model's builds sit together in <c>/server</c> and the catalog; "the first installed" follows it when <c>Model › Model ID</c> is blank. Each
/// build is pinned to a Hugging Face commit, not <c>main</c>, with the exact size and SHA-256 the API published for it at that commit, so an
/// upstream re-upload can never turn an install into a checksum failure, nor slip a different file past one.
///
/// <para>A model's weights live under <c>&lt;models&gt;/llm/&lt;id&gt;/</c>; its projector and drafter under <c>&lt;models&gt;/llm/_shared/</c>
/// (<see cref="SharedPath"/>), named by the start of their SHA-256 and their own name, since the Unsloth repositories all call their
/// projector <c>mmproj-F16.gguf</c>, different files under one name. The builds of one repository share its projector and drafter, so one
/// copy serves them all (2026-10-06; <see cref="EmbeddedModels.MergeShared"/> folds older copies in).</para>
/// </summary>
public static class EmbeddedModelCatalog
{
    /// <summary>
    /// The stems that mark a model uncensored, any case (2026-12-10, the user's ask: uncensored, abliterated, heretic…): the one home, read by
    /// <see cref="EmbeddedModel.Uncensored"/> and <c>/hf</c>'s <see cref="HuggingFace.HfRepo.Uncensored"/> (through <see cref="HuggingFace.HfText.UncensoredStems"/>). Pinned.
    /// </summary>
    public static readonly IReadOnlyList<string> UncensoredStems = ["abliterat", "uncensor", "heretic"];

    /// <summary>Whether <paramref name="text"/> holds one of <see cref="UncensoredStems"/>, any case.</summary>
    public static bool SaysUncensored(string? text) =>
        !string.IsNullOrEmpty(text) && UncensoredStems.Any(stem => text.Contains(stem, StringComparison.OrdinalIgnoreCase));

    /// <summary>The catalog, each model with its <see cref="EmbeddedModel.Card"/>, as the built-in files give it.</summary>
    public static readonly IReadOnlyList<EmbeddedModel> Models = EmbeddedCatalogFile.LoadBuiltIn();

    /// <summary>
    /// Whether <paramref name="model"/> is an NVFP4 build (2026-10-07): NVIDIA's FP4 format, which wants the CUDA build on a
    /// Blackwell GPU — so a Mac's Metal build cannot run it well, if at all. The catalog file's <c>nvfp4</c> flag since 2026-12-09 (an id rule until then).
    /// </summary>
    public static bool IsNvfp4(EmbeddedModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return model.Nvfp4;
    }

    /// <summary>
    /// The models this machine is offered (2026-10-07, the Mac port): <see cref="Models"/> on Windows, and on a Mac the same
    /// without the NVFP4 builds (<see cref="IsNvfp4"/>), the user's call. <see cref="Find"/> still knows them all, so a profile
    /// saved on Windows names its model as it is.
    /// </summary>
    public static IReadOnlyList<EmbeddedModel> ForThisMachine { get; } =
        OperatingSystem.IsMacOS() ? Models.Where(m => !IsNvfp4(m)).ToList() : Models;

    /// <summary>Where every file is fetched from: <c>https://huggingface.co/&lt;repo&gt;/resolve/&lt;commit&gt;/&lt;file&gt;</c>.</summary>
    public const string HuggingFaceBase = "https://huggingface.co/";

    // Your catalog as last read (Item #18), for the lookups that name no list (the sampling card's).
    private static volatile IReadOnlyList<EmbeddedModel> _yours = [];

    /// <summary>Your catalog as the embedded models folder last read it (Item #18); none before.</summary>
    public static IReadOnlyList<EmbeddedModel> Yours => _yours;

    internal static void SetYours(IReadOnlyList<EmbeddedModel> yours) => _yours = yours;

    // The per-build choices as last read (2026-12-11), laid over the built-ins by the lookups that name no list.
    private static volatile EmbeddedBuildChoiceSet _choices = EmbeddedBuildChoiceSet.Empty;

    /// <summary>The per-build choices the embedded models folder last read (2026-12-11, <see cref="EmbeddedBuildChoices"/>); none before.</summary>
    public static EmbeddedBuildChoiceSet BuildChoices => _choices;

    internal static void SetBuildChoices(EmbeddedBuildChoiceSet choices) => _choices = choices ?? EmbeddedBuildChoiceSet.Empty;

    /// <summary>
    /// The model whose id is <paramref name="id"/> (any case, trimmed), or null; with no list, the built-ins with their per-build choices
    /// (<see cref="BuildChoices"/>, 2026-12-11: <c>/server</c>'s rows and the sampling card see an alias, projector and drafter), then yours (read with them).
    /// </summary>
    public static EmbeddedModel? Find(string? id, IReadOnlyList<EmbeddedModel>? models = null)
    {
        string wanted = (id ?? "").Trim();
        foreach (var model in models ?? [.. Models, .. _yours])
        {
            if (string.Equals(model.Id, wanted, StringComparison.OrdinalIgnoreCase))
            {
                return models is null && !model.Yours ? EmbeddedBuildChoices.Apply(model, _choices) : model;
            }
        }

        return null;
    }

    /// <summary>The pinned download URL of <paramref name="file"/> in <paramref name="model"/>'s repository.</summary>
    public static Uri Url(EmbeddedModel model, EmbeddedFile file)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(file);
        // Each segment escaped (2026-12-09, Item #18): a name may keep its folder in the repository (Q8_0/x-00001-of-00002.gguf). The weights at their
        // build's own pin, the projector and drafter at the file's (2026-12-10, review #9).
        bool weights = ReferenceEquals(file, model.Model) || model.WeightFiles.Any(w => ReferenceEquals(w, file) || string.Equals(w.Name, file.Name, StringComparison.Ordinal));
        string revision = weights ? model.WeightsRevision : model.Revision;
        return new Uri($"{HuggingFaceBase}{model.Repository}/resolve/{revision}/{string.Join('/', file.Name.Split('/').Select(Uri.EscapeDataString))}");
    }

    /// <summary>The folder <paramref name="model"/>'s weights live in: <c>&lt;embeddedModelsDirectory&gt;/&lt;id&gt;</c>.</summary>
    public static string Folder(string embeddedModelsDirectory, EmbeddedModel model) => Path.Combine(embeddedModelsDirectory, model.Id);

    /// <summary>The folder the projectors and drafters live in (2026-10-06), one copy each for every model that uses it. No catalog id is this.</summary>
    public const string SharedFolderName = "_shared";

    /// <summary><c>&lt;embeddedModelsDirectory&gt;/_shared</c>.</summary>
    public static string SharedFolder(string embeddedModelsDirectory) => Path.Combine(embeddedModelsDirectory, SharedFolderName);

    /// <summary>
    /// Where a projector or drafter lives: <c>_shared/&lt;the first 16 hex of its SHA-256&gt;-&lt;its name&gt;</c>, readable and
    /// distinct for the many <c>mmproj-F16.gguf</c>s of different repositories.
    /// </summary>
    public static string SharedPath(string embeddedModelsDirectory, EmbeddedFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return Path.Combine(SharedFolder(embeddedModelsDirectory), file.Sha256[..16].ToLowerInvariant() + "-" + DiskName(file));
    }

    /// <summary>Where a projector or drafter lived before 2026-10-06, in the model's own folder: read as a fallback and folded into <c>_shared</c>.</summary>
    public static string LegacyPath(string embeddedModelsDirectory, EmbeddedModel model, EmbeddedFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return Path.Combine(Folder(embeddedModelsDirectory, model), DiskName(file));
    }

    /// <summary>A file's name on disk: its name in the repository without the folder (Item #18: a split quant's parts sit in one).</summary>
    public static string DiskName(EmbeddedFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return file.Name[(file.Name.LastIndexOf('/') + 1)..];
    }

    /// <summary>The files of <paramref name="model"/> that live in <c>_shared</c>: its projector, then its drafter when it has one.</summary>
    public static IEnumerable<EmbeddedFile> SharedFiles(EmbeddedModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (model.Mmproj is { } mmproj)
        {
            yield return mmproj;
        }

        if (model.Drafter is { } drafter)
        {
            yield return drafter;
        }
    }

    /// <summary>Whether <paramref name="model"/> uses <paramref name="file"/> (the same SHA-256) as its projector or drafter.</summary>
    public static bool Uses(EmbeddedModel model, EmbeddedFile file) =>
        SharedFiles(model).Any(f => string.Equals(f.Sha256, file.Sha256, StringComparison.OrdinalIgnoreCase));

    /// <summary>What an install downloads: the weights, the vision projector and the drafter (MTP or DFlash) when there is one.</summary>
    public static long TotalBytes(EmbeddedModel model) => model.Model.Bytes + (model.Mmproj?.Bytes ?? 0) + (model.Drafter?.Bytes ?? 0);

    /// <summary>The weights as a <see cref="ModelStore"/> spec: pinned, resumable, GGUF; for split weights, the first part's (its path is the one a start loads).</summary>
    public static ModelSpec WeightsSpec(string embeddedModelsDirectory, EmbeddedModel model) => WeightSpecs(embeddedModelsDirectory, model)[0];

    /// <summary>Every weights file as a spec (Item #18): one per part, each checked against its own size and hash, all in the model's folder.</summary>
    public static IReadOnlyList<ModelSpec> WeightSpecs(string embeddedModelsDirectory, EmbeddedModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        string folder = Folder(embeddedModelsDirectory, model);
        var files = model.WeightFiles;
        return [.. files.Select((f, i) => Spec(model, f, files.Count > 1 ? $"{model.Display} ({i + 1} of {files.Count})" : model.Display, Path.Combine(folder, DiskName(f))))];
    }

    /// <summary>The vision projector as a <see cref="ModelStore"/> spec: pinned, resumable, GGUF, into <c>_shared</c>; null for a text-only model.</summary>
    public static ModelSpec? MmprojSpec(string embeddedModelsDirectory, EmbeddedModel model) =>
        model.Mmproj is { } mmproj ? Spec(model, mmproj, model.Display + " vision", SharedPath(embeddedModelsDirectory, mmproj)) : null;

    /// <summary>The drafter as a <see cref="ModelStore"/> spec, named for its kind (MTP or DFlash), into <c>_shared</c>; null for a model without one.</summary>
    public static ModelSpec? DrafterSpec(string embeddedModelsDirectory, EmbeddedModel model) =>
        model.Drafter is { } drafter
            ? Spec(model, drafter, model.Display + " " + EmbeddedLlmText.DraftName(model.Draft), SharedPath(embeddedModelsDirectory, drafter))
            : null;

    private static ModelSpec Spec(EmbeddedModel model, EmbeddedFile file, string display, string path) =>
        new(display, path, Url(model, file), file.Bytes, ModelFormat.Gguf, file.Sha256, Resumable: true);
}

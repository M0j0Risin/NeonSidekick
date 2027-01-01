using System.Globalization;
using System.Text;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Llm;
using NeonSidekick.Settings;

namespace NeonSidekick.HuggingFace;

/// <summary>How the install's sampling was found (Item #18's chain), in the order the chain tries.</summary>
public enum HfSamplingFrom
{
    /// <summary>A built-in card's rules over the repository's name or the weights file's.</summary>
    Name,

    /// <summary>A built-in card's rules over the base model's name (the card's <c>base_model</c>, up to three hops).</summary>
    BaseName,

    /// <summary>The base model's own <c>generation_config.json</c>.</summary>
    GenerationConfig,

    /// <summary>The values the GGUF carries in its metadata (<c>general.sampling.*</c>).</summary>
    Gguf,

    /// <summary>llama.cpp's defaults, said in those words.</summary>
    LlamaDefaults,

    /// <summary>A card picked on the install page.</summary>
    Picked,
}

/// <summary>
/// The sampling an install saves (Item #18): a built-in card by name, or the entry's own set (<see cref="Thinking"/>, <see cref="NoThinking"/>),
/// with how it was found and from what.
/// </summary>
public sealed record HfSampling(string Name, HfSamplingFrom From, string? Detail, string? BuiltInCard, LlmSamplingEntry Thinking, LlmSamplingEntry NoThinking)
{
    /// <summary>The page's row value: <c>Qwen3 · 0.6 · 0.95 · 20 · 0</c> (temperature, top_p, top_k, min_p of the thinking set).</summary>
    public string Values => HfInstall.SetWords(Thinking);
}

/// <summary>
/// What an install from <c>/hf</c> makes (2026-12-09, Item #18, the user's asks): the review page's choices, each changeable, and the catalog entry
/// they write into your catalog (<see cref="EmbeddedCatalogFile.SaveYours"/>).
/// </summary>
public sealed record HfInstallPlan(HfRepo Repo, HfQuant Quant, string Name, string Id, HfFile? Vision, HfFile? Drafter, HfSampling Sampling, DraftKind? KnownDraft = null)
{
    /// <summary>
    /// The drafter's kind: <see cref="KnownDraft"/> when a catalog already says it (a second quant's shared drafter, 2026-12-12 review #15), else from
    /// its name: <c>dflash-…</c> is DFlash, else MTP.
    /// </summary>
    public DraftKind DraftKind => KnownDraft ?? (Drafter is { } file && HfInstall.IsDFlash(file.Path) ? DraftKind.DFlash : DraftKind.Mtp);
}

/// <summary>
/// The install's rules (2026-12-09, Item #18): whether a quant can be installed, the defaults the review page opens with (the name from the
/// repository's, the projector and drafter it suggests, the sampling the fallback chain finds) and the catalog entry the choices make. Pure but
/// for <see cref="FindSamplingAsync"/>, which reads Hugging Face (the base model's card and <c>generation_config.json</c>, the GGUF's header).
/// </summary>
public static class HfInstall
{
    /// <summary>How many <c>base_model</c> hops the sampling chain follows: GGUF → fine-tune → base.</summary>
    public const int BaseHops = 3;

    /// <summary>llama.cpp's own sampling defaults (its <c>common</c> params), the chain's last answer, never "none".</summary>
    public static readonly LlmSamplingEntry LlamaDefaults = new() { Temperature = 0.8, TopP = 0.95, TopK = 40, MinP = 0.05 };

    /// <summary>The GGUF keys llama.cpp writes a model's sampling under (<c>general.sampling.*</c>).</summary>
    public static readonly IReadOnlyList<(string Key, SamplingKey Field)> GgufSamplingKeys =
    [
        ("general.sampling.temp", SamplingKey.Temperature),
        ("general.sampling.top_p", SamplingKey.TopP),
        ("general.sampling.top_k", SamplingKey.TopK),
        ("general.sampling.min_p", SamplingKey.MinP),
    ];

    /// <summary>
    /// Why <paramref name="quant"/> can't be installed, or null: no commit to pin, a file the answer gave no size or SHA-256 for
    /// (not LFS), or a quant a catalog already holds (Item #19's Install only serves that one). Since 2026-12-10 also a quant only a llama.cpp fork
    /// runs (review #52) and an NVFP4 build on a Mac (review #64). A gated repository is no refusal here since 2026-12-31 (the user's pick):
    /// <see cref="AccessProblemAsync"/> asks Hugging Face.
    /// </summary>
    public static string? Problem(HfRepo repo, HfQuant quant, HfLocal local)
    {
        ArgumentNullException.ThrowIfNull(repo);
        ArgumentNullException.ThrowIfNull(quant);
        ArgumentNullException.ThrowIfNull(local);
        if (repo.Revision is null)
        {
            return HfText.InstallNoRevision;
        }

        if (local.EntryFor(repo, quant) is not null)
        {
            return HfText.InstallCatalogued;
        }

        if (HfQuants.IsForkOnly(quant.Label))
        {
            return HfText.InstallForkOnly;
        }

        if (OperatingSystem.IsMacOS() && IsNvfp4(quant))
        {
            return HfText.InstallNvfp4OnMac;
        }

        return PartsOf(repo, quant).Any(f => !Checkable(f)) ? HfText.InstallNoHash : null;
    }

    /// <summary>
    /// Why a gated repository's files can't be downloaded now, or null (2026-12-31, the user's pick: installable with the saved token once its terms
    /// are accepted): the weights' first byte asked for afresh, each refusal its own sentence. A repository that isn't gated asks nothing.
    /// </summary>
    public static async Task<string?> AccessProblemAsync(HfHub hub, HfRepo repo, HfQuant quant, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(repo);
        ArgumentNullException.ThrowIfNull(quant);
        if (!repo.Gated || repo.Revision is not { } revision)
        {
            return null;
        }

        var read = await hub.CanReadAsync(repo.Id, revision, quant.Paths[0], cancellationToken).ConfigureAwait(false);
        return read.Ok ? null : HfText.GatedRefusal(read.Failure, hub.KeySet) ?? hub.Sentence(read, repo.Id);
    }

    /// <summary>Whether a file has the size and SHA-256 a download is checked against (2026-12-10, review #10: side files too).</summary>
    public static bool Checkable(HfFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return file.Bytes is > 0 && file.Sha256 is { Length: > 0 };
    }

    /// <summary>Why the plan as it stands can't be installed, or null: <see cref="Problem"/> on its weights, then a picked projector or drafter that isn't <see cref="Checkable"/>.</summary>
    public static string? PlanProblem(HfInstallPlan plan, HfLocal local)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (Problem(plan.Repo, plan.Quant, local) is { } problem)
        {
            return problem;
        }

        foreach (var side in new[] { plan.Vision, plan.Drafter })
        {
            if (side is not null && !Checkable(side))
            {
                return HfText.InstallSideNoHash(HfQuants.FileName(side.Path));
            }
        }

        return null;
    }

    /// <summary>Whether a quant is an NVFP4 build (<c>UD-</c> looked past, any case).</summary>
    public static bool IsNvfp4(HfQuant quant)
    {
        ArgumentNullException.ThrowIfNull(quant);
        return string.Equals(quant.Bare, "NVFP4", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The quant's weights files as the repository lists them, in part order (one for a single file).</summary>
    public static IReadOnlyList<HfFile> PartsOf(HfRepo repo, HfQuant quant)
    {
        ArgumentNullException.ThrowIfNull(repo);
        ArgumentNullException.ThrowIfNull(quant);
        var byPath = repo.Files.ToDictionary(f => f.Path, StringComparer.Ordinal);
        return [.. quant.Paths.Order(StringComparer.Ordinal).Select(p => byPath.TryGetValue(p, out var f) ? f : new HfFile(p, null))];
    }

    /// <summary>
    /// The name the lists show by default: the repository's name with its owner, a <c>-GGUF</c> end and an <c>-it</c>/<c>-Instruct</c> tail cut, dashes
    /// and underscores to spaces (<c>unsloth/Qwen4-35B-A3B-GGUF</c> → <c>Qwen4 35B A3B</c>).
    /// </summary>
    public static string DefaultName(string repoId)
    {
        ArgumentNullException.ThrowIfNull(repoId);
        string name = repoId[(repoId.IndexOf('/', StringComparison.Ordinal) + 1)..];
        foreach (string tail in new[] { "-GGUF", "_GGUF", "-gguf" })
        {
            if (name.EndsWith(tail, StringComparison.Ordinal))
            {
                name = name[..^tail.Length];
            }
        }

        return name.Replace('-', ' ').Replace('_', ' ').Trim();
    }

    /// <summary>The catalog id a name and quant give: lowercased, letters, digits, dots and dashes, runs of anything else one dash.</summary>
    public static string IdOf(string name, string quant)
    {
        var id = new StringBuilder();
        foreach (char c in (name + " " + quant).ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c) || c == '.')
            {
                id.Append(c);
            }
            else if (id.Length > 0 && id[^1] != '-')
            {
                id.Append('-');
            }
        }

        return id.ToString().Trim('-', '.');
    }

    /// <summary><paramref name="id"/>, or with <c>-2</c>, <c>-3</c>… until no model in <paramref name="taken"/> has it (both catalogs).</summary>
    public static string UniqueId(string id, IEnumerable<EmbeddedModel> taken)
    {
        var ids = taken.Select(m => m.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!ids.Contains(id) && id is not (EmbeddedModelCatalog.SharedFolderName or EmbeddedCatalogFile.CatalogFolderName))
        {
            return id;
        }

        for (int n = 2; ; n++)
        {
            string next = id + "-" + n.ToString(CultureInfo.InvariantCulture);
            if (!ids.Contains(next))
            {
                return next;
            }
        }
    }

    /// <summary>A projector's precision read from its name: <c>F16</c>, <c>BF16</c>, <c>F32</c>, <c>Q8_0</c>…, or null.</summary>
    public static string? Precision(string path)
    {
        string name = HfQuants.FileName(path).ToUpperInvariant();
        foreach (string p in new[] { "BF16", "F16", "F32", "Q8_0", "Q6_K", "Q4_K_M", "Q4_0" })
        {
            if (name.Contains(p, StringComparison.Ordinal) && !(p == "F16" && name.Contains("BF16", StringComparison.Ordinal)))
            {
                return p;
            }
        }

        return null;
    }

    /// <summary>The projector the page suggests: F16, else BF16, else Q8_0, else the smallest; null with none.</summary>
    public static HfFile? SuggestedVision(IReadOnlyList<HfFile> projectors)
    {
        ArgumentNullException.ThrowIfNull(projectors);
        foreach (string wanted in new[] { "F16", "BF16", "Q8_0" })
        {
            if (projectors.FirstOrDefault(f => Precision(f.Path) == wanted) is { } found)
            {
                return found;
            }
        }

        return projectors.OrderBy(f => f.Bytes ?? long.MaxValue).FirstOrDefault();
    }

    /// <summary>Whether a drafter file launches as DFlash (<see cref="HfQuants.LaunchKind"/>, 2026-12-13: <c>X-dflash-Q8_0.gguf</c> and <c>MTP/dflash-…</c> too), not MTP.</summary>
    public static bool IsDFlash(string path) => HfQuants.LaunchKind(path) == DraftKind.DFlash;

    /// <summary>
    /// The drafter the page suggests: the MTP file whose quant matches the weights' (<c>Q8_0</c> for any weights at or under 8 bits), else the
    /// nearest MTP by size, else the smallest DFlash, else none.
    /// </summary>
    public static HfFile? SuggestedDrafter(IReadOnlyList<HfFile> drafters, HfQuant quant)
    {
        ArgumentNullException.ThrowIfNull(drafters);
        ArgumentNullException.ThrowIfNull(quant);
        var mtp = drafters.Where(f => HfQuants.LaunchKind(f.Path) == DraftKind.Mtp).ToList();   // EAGLE3 and DSpark never (2026-12-13)
        if (mtp.Count > 0)
        {
            string label = quant.Bare.ToUpperInvariant();
            bool eightOrUnder = !label.StartsWith("BF16", StringComparison.Ordinal) && !label.StartsWith("F16", StringComparison.Ordinal) && !label.StartsWith("F32", StringComparison.Ordinal);
            string wanted = eightOrUnder ? "Q8_0" : label;
            return mtp.FirstOrDefault(f => HfQuants.FileName(f.Path).Contains(wanted, StringComparison.OrdinalIgnoreCase))
                ?? mtp.OrderBy(f => Math.Abs((f.Bytes ?? 0) - (quant.Bytes ?? 0) / 20)).First();
        }

        return drafters.Where(f => IsDFlash(f.Path)).OrderBy(f => f.Bytes ?? long.MaxValue).FirstOrDefault();
    }

    /// <summary>A sampling set in the page's words: <c>0.6 · 0.95 · 20 · 0</c> (temperature, top_p, top_k, min_p; <c>–</c> for one not set).</summary>
    public static string SetWords(LlmSamplingEntry set)
    {
        ArgumentNullException.ThrowIfNull(set);
        static string Of(double? v) => v is { } d ? d.ToString("0.##", CultureInfo.InvariantCulture) : "–";
        return string.Join(" · ", Of(set.Temperature), Of(set.TopP), set.TopK is { } k ? k.ToString(CultureInfo.InvariantCulture) : "–", Of(set.MinP));
    }

    /// <summary>A built-in card as the install's sampling (its name, both sets).</summary>
    public static HfSampling FromCard(SamplingCard card, HfSamplingFrom from, string? detail) =>
        new(card.Name, from, detail, card.Name, card.Thinking, card.NoThinking);

    /// <summary>llama.cpp's defaults as the install's sampling (the chain's end).</summary>
    public static HfSampling Defaults() => new(HfText.LlamaDefaultsName, HfSamplingFrom.LlamaDefaults, null, null, LlamaDefaults, LlamaDefaults);

    /// <summary>
    /// The sampling chain's first steps, the ones that need no request (Item #18): a built-in card's rules over the repository's name, then over
    /// its weights file's. Null when neither matched.
    /// </summary>
    public static HfSampling? ByName(HfRepo repo, HfQuant quant)
    {
        ArgumentNullException.ThrowIfNull(repo);
        ArgumentNullException.ThrowIfNull(quant);
        if (SamplingCards.For(repo.Id) is { } card)
        {
            return FromCard(card, HfSamplingFrom.Name, repo.Id);
        }

        string file = HfQuants.FileName(quant.Paths.Order(StringComparer.Ordinal).First());
        return SamplingCards.For(file) is { } byFile ? FromCard(byFile, HfSamplingFrom.Name, file) : null;
    }

    /// <summary>A <c>generation_config.json</c>'s values as a set: temperature, top_p, top_k, min_p; null with none of them.</summary>
    public static LlmSamplingEntry? FromGenerationConfig(string? json, string repo)
    {
        if (ServerSamplingProbe.GenerationConfigValues(json) is not { } found)
        {
            return null;
        }

        double? Value(SamplingKey key) => found.TryGetValue(key, out double value) ? value : null;
        var set = new LlmSamplingEntry
        {
            Temperature = Value(SamplingKey.Temperature),
            TopP = Value(SamplingKey.TopP),
            TopK = Value(SamplingKey.TopK) is { } k ? (int)k : null,
            MinP = Value(SamplingKey.MinP),
        };
        SamplingCards.ClampToCard(set);   // the card's range, not the server's (2026-12-11, review #13); the /sampling pane's read stays wide
        return set.Temperature is null && set.TopP is null && set.TopK is null && set.MinP is null ? null : set;
    }

    /// <summary>
    /// The sampling a GGUF's header carries (<see cref="GgufSamplingKeys"/>), or null with none. Each value is read as a server's is (2026-12-10, review
    /// #63: a header's <c>1e30</c> or NaN was saved as it came, and a huge <c>top_k</c> cast to garbage): rounded to 6 places and kept only when its
    /// field accepts it (<see cref="SamplingField.Accepts"/>: finite, in range, whole for <c>top_k</c>).
    /// </summary>
    public static LlmSamplingEntry? FromGguf(GgufHeader? header)
    {
        if (header is null)
        {
            return null;
        }

        double? Read((string Key, SamplingKey Field) entry)
        {
            double? raw = header.Values.TryGetValue(entry.Key, out var value) ? value switch
            {
                double d => d,
                float f => f,
                long l => l,
                int i => i,
                _ => null,
            } : null;
            return raw is { } read && Math.Round(read, 6) is var rounded && SamplingField.For(entry.Field).Accepts(rounded) ? rounded : null;
        }

        var set = new LlmSamplingEntry
        {
            Temperature = Read(GgufSamplingKeys[0]),
            TopP = Read(GgufSamplingKeys[1]),
            TopK = Read(GgufSamplingKeys[2]) is { } k ? (int)k : null,
            MinP = Read(GgufSamplingKeys[3]),
        };
        SamplingCards.ClampToCard(set);   // review #13, as FromGenerationConfig
        return set.Temperature is null && set.TopP is null && set.TopK is null && set.MinP is null ? null : set;
    }

    /// <summary>
    /// The sampling chain (2026-12-09, Item #18, the user's ask: fall back gracefully), first that answers wins: the rules over the names
    /// (<see cref="ByName"/>); the rules over the base model's name, following <c>base_model</c> up to <see cref="BaseHops"/> hops; the base model's own
    /// <c>generation_config.json</c>; the GGUF's own values; llama.cpp's defaults. Each read is bounded and a failure moves on. Never null.
    /// </summary>
    public static async Task<HfSampling> FindSamplingAsync(HfHub hub, HfRepo repo, HfQuant quant, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(hub);
        if (ByName(repo, quant) is { } named)
        {
            return named;
        }

        // The base models, nearest first (the GGUF's base, its base…).
        var bases = new List<string>();
        string? next = repo.BaseModel;
        for (int hop = 0; hop < BaseHops && next is { } id && HfHub.IsRepoId(id) && !bases.Contains(id, StringComparer.OrdinalIgnoreCase); hop++)
        {
            bases.Add(id);
            if (SamplingCards.For(id) is { } card)
            {
                return FromCard(card, HfSamplingFrom.BaseName, id);
            }

            next = hop + 1 < BaseHops && await hub.RepoAsync(id, cancellationToken).ConfigureAwait(false) is { Ok: true, Value: { } read } ? read.BaseModel : null;
        }

        foreach (string id in bases)
        {
            var (text, _, _) = await hub.FileTextAsync(new Uri(HfHub.Root + id + "/resolve/main/generation_config.json"), withKey: true, cancellationToken).ConfigureAwait(false);
            if (FromGenerationConfig(text, id) is { } config)
            {
                return new HfSampling(id + " generation_config.json", HfSamplingFrom.GenerationConfig, id, null, config, config);
            }
        }

        string first = quant.Paths.Order(StringComparer.Ordinal).First();
        if (await hub.HeaderAsync(repo.Id, first, cancellationToken).ConfigureAwait(false) is { Ok: true, Value: { } header } && FromGguf(header) is { } own)
        {
            return new HfSampling(HfQuants.FileName(first), HfSamplingFrom.Gguf, first, null, own, own);
        }

        return Defaults();
    }

    /// <summary>
    /// The catalog file entry <paramref name="plan"/> writes (Item #18): the repository pinned to the commit the pane showed, the weights (a file or
    /// its parts) with their sizes and hashes, the projector and drafter picked, the card by name or the entry's own set, and (2026-12-10) the
    /// <c>uncensored</c> flag when the repository's id or tags say so.
    /// </summary>
    public static CatalogRepoFile Entry(HfInstallPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var parts = PartsOf(plan.Repo, plan.Quant);
        // The repository path whole (a split's parts sit in a folder): the download's URL; the disk keeps the bare name.
        static CatalogFileEntry Of(HfFile f) => new() { Name = f.Path, Bytes = f.Bytes ?? 0, Sha256 = f.Sha256 ?? "" };
        var build = new CatalogBuild { Id = plan.Id, Quant = plan.Quant.Label, Nvfp4 = IsNvfp4(plan.Quant) ? true : null };   // per build (review #64)
        if (parts.Count > 1)
        {
            build.Parts = [.. parts.Select(Of)];
        }
        else
        {
            build.File = Of(parts[0]);
        }

        var s = plan.Sampling;
        return new CatalogRepoFile
        {
            Repository = plan.Repo.Id,
            Revision = plan.Repo.Revision ?? "",
            Display = plan.Name.Trim(),
            Card = s.BuiltInCard ?? "",
            Sampling = s.BuiltInCard is null ? new CatalogSampling { Name = s.Name, Source = s.Detail, Thinking = s.Thinking, NoThinking = ReferenceEquals(s.Thinking, s.NoThinking) ? null : s.NoThinking } : null,
            Mmproj = plan.Vision is { } vision ? Of(vision) : null,
            Drafter = plan.Drafter is { } drafter ? new CatalogDrafterEntry { Name = drafter.Path, Bytes = drafter.Bytes ?? 0, Sha256 = drafter.Sha256 ?? "", Kind = plan.DraftKind == DraftKind.DFlash ? "dflash" : null } : null,
            ToolCalls = plan.Repo.Tools == false ? false : null,
            Uncensored = plan.Repo.Uncensored ? true : null,   // 2026-12-10, the user's pick: the id or the tags, read once here
            Notes = "Installed from /hf; sampling " + HfText.SamplingFromWords(s),
            Builds = [build],
        };
    }

    /// <summary>
    /// What the install would download: each file not yet on disk (a shared projector or drafter already there counts zero); the drafter only with
    /// <paramref name="drafter"/> (<c>Embedded drafter</c> on), since the download leaves it out otherwise (2026-12-11, review #35).
    /// </summary>
    public static long DownloadBytes(HfInstallPlan plan, Func<HfFile, bool> onDisk, bool drafter)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(onDisk);
        long weights = PartsOf(plan.Repo, plan.Quant).Sum(f => f.Bytes ?? 0);
        long Side(HfFile? f) => f is not null && !onDisk(f) ? f.Bytes ?? 0 : 0;
        return weights + Side(plan.Vision) + (drafter ? Side(plan.Drafter) : 0);
    }
}

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using NeonSidekick.Diagnostics;
using NeonSidekick.Llm;
using NeonSidekick.Settings;

namespace NeonSidekick.EmbeddedLlm;

/// <summary>
/// One file of a catalog build: its name in the repository, its exact size and its SHA-256 (lowercase hex), and for a weights file the bytes
/// llama.cpp keeps in system memory (<see cref="CpuBytes"/>, 2026-12-11).
/// </summary>
public sealed class CatalogFileEntry
{
    public string Name { get; set; } = "";

    public long Bytes { get; set; }

    public string Sha256 { get; set; } = "";

    /// <summary>
    /// The weights file's input layer, which llama.cpp keeps in system memory (2026-12-11, plan Item #6): <c>tools/ModelCatalog.cs measure</c> reads each
    /// file's tensor table at its pinned revision; null (left out) when not measured, and the fit then counts the whole file.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? CpuBytes { get; set; }
}

/// <summary>A repository's drafter: a file and its kind, <c>mtp</c> (the default) or <c>dflash</c>.</summary>
public sealed class CatalogDrafterEntry
{
    public string Name { get; set; } = "";

    public long Bytes { get; set; }

    public string Sha256 { get; set; } = "";

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Kind { get; set; }
}

/// <summary>
/// A file's own sampling card (2026-12-09, Item #18): what an install from <c>/hf</c> found when no built-in card's rules named the model (the base
/// model's <c>generation_config.json</c>, the GGUF's own values, or llama.cpp's defaults), saved with the entry under its <see cref="Name"/>, the
/// <see cref="Source"/> a note. Used in place of <see cref="CatalogRepoFile.Card"/>.
/// </summary>
public sealed class CatalogSampling
{
    public string Name { get; set; } = "";

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Source { get; set; }

    public LlmSamplingEntry? Thinking { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LlmSamplingEntry? NoThinking { get; set; }
}

/// <summary>One build of a repository: its catalog id, its quantization, its weights and, when it differs from the repository's, its name.</summary>
public sealed class CatalogBuild
{
    public string Id { get; set; } = "";

    public string Quant { get; set; } = "";

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Display { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CatalogFileEntry? File { get; set; }

    /// <summary>Split weights' files in order (2026-12-09, Item #18), in place of <see cref="File"/>: <c>-00001-of-00002.gguf</c> first.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<CatalogFileEntry>? Parts { get; set; }

    /// <summary>
    /// The commit this build's weights are pinned at, when it isn't the file's <see cref="CatalogRepoFile.Revision"/> (2026-12-10, review #9: a second
    /// install from <c>/hf</c> at a newer commit moved every older build's pin with it, so their sizes and hashes no longer matched what the URL
    /// served). Left out for the file's own; the projector and drafter are always fetched at the file's.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Revision { get; set; }

    /// <summary>
    /// This build is NVFP4, when the file's <see cref="CatalogRepoFile.Nvfp4"/> doesn't say it for every build (2026-12-10, review #64: one repository
    /// may hold an NVFP4 build and a Q4_K_M one). Left out to take the file's.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Nvfp4 { get; set; }
}

/// <summary>
/// One catalog file, <c>assets/models/llm/&lt;owner&gt;/&lt;repo&gt;.json</c> (2026-12-09, Item #16, the user's picks: one file per Hugging Face repository,
/// built into the exe as the themes are): the repository pinned to a commit, the name its builds share, the sampling card it names
/// (<see cref="SamplingCards.ByName"/>), the projector and drafter its builds share, its flags, the history as <see cref="Notes"/>, and the builds.
/// </summary>
public sealed class CatalogRepoFile
{
    public string Repository { get; set; } = "";

    public string Revision { get; set; } = "";

    public string Display { get; set; } = "";

    public string Card { get; set; } = "";

    /// <summary>The file's own card (Item #18), in place of <see cref="Card"/>: an install's from <c>/hf</c> that no built-in card named.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CatalogSampling? Sampling { get; set; }

    /// <summary>The vision projector the builds share; none (left out) for a text-only model (Item #18).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CatalogFileEntry? Mmproj { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CatalogDrafterEntry? Drafter { get; set; }

    /// <summary>The weights carry their own MTP head (Qwen3.8's NextN layer); true only, left out otherwise.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? MtpHead { get; set; }

    /// <summary>False for a model whose template carries no tool calls; left out for the usual true.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? ToolCalls { get; set; }

    /// <summary>An NVFP4 build (a Mac leaves it out); true only.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Nvfp4 { get; set; }

    /// <summary>
    /// An uncensored model (2026-12-10, the user's pick): written by an <c>/hf</c> install when the repository's id or tags say so (the tags aren't
    /// kept); true only, left out otherwise. A name or repository with one of <see cref="EmbeddedModelCatalog.UncensoredStems"/> needs none.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Uncensored { get; set; }

    /// <summary>Why a file was left out, a projector picked, a sampling chosen: developers' notes, never read by the app.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Notes { get; set; }

    public List<CatalogBuild> Builds { get; set; } = [];
}

/// <summary>The catalog files' source-generated JSON (no reflection), camelCase, indented when written.</summary>
// A null where a value must be (2026-12-11, review #17) is a bad file, not a crash later: RespectNullableAnnotations makes it a JsonException.
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true,
    RespectNullableAnnotations = true)]
[JsonSerializable(typeof(CatalogRepoFile))]
public sealed partial class EmbeddedCatalogJsonContext : JsonSerializerContext;

/// <summary>
/// The embedded catalog read from files (2026-12-09, Item #16, the user's ask: the 50 models out of C# into <c>assets/models/llm</c>): each file
/// checked by the rules (the repository's <c>owner/name</c> and the file's place, a 40-hex revision, 64-hex hashes, sizes above zero, ids unique,
/// lowercase and never <c>_shared</c> or <c>_catalog</c>, a known card, a projector). A file or build that breaks one is left out with a problem,
/// never fatal (<c>ThemeLibrary</c>'s shape); the tests hold every shipped file to loading clean. The order is computed: by name (ordinal), then
/// the weights' size, smallest first.
/// </summary>
public static partial class EmbeddedCatalogFile
{
    /// <summary>The manifest names' prefix (<c>NeonSidekick.csproj</c>'s <c>LogicalName</c>).</summary>
    public const string ResourcePrefix = "models/llm/";

    /// <summary>The folder name your own catalog lives under in the models folder (Item #18); never an id.</summary>
    public const string CatalogFolderName = "_catalog";

    [GeneratedRegex("^[0-9a-f]{40}$", RegexOptions.CultureInvariant)]
    private static partial Regex Revision();

    [GeneratedRegex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex Sha256();

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]*/[A-Za-z0-9][A-Za-z0-9._-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex RepositoryName();

    [GeneratedRegex("^[a-z0-9][a-z0-9._-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex CatalogId();

    /// <summary>The built-in files: each manifest resource under <see cref="ResourcePrefix"/>, keyed by its path below it (<c>unsloth/x.json</c>).</summary>
    public static IReadOnlyDictionary<string, string> BuiltInResources()
    {
        var assembly = typeof(EmbeddedCatalogFile).Assembly;
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string resource in assembly.GetManifestResourceNames())
        {
            string name = resource.Replace('\\', '/');   // %(RecursiveDir) writes unsloth\ on Windows (ThemeLibrary.Normalize's rule)
            if (!name.StartsWith(ResourcePrefix, StringComparison.Ordinal) || !name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            using var stream = assembly.GetManifestResourceStream(resource);
            if (stream is null)
            {
                continue;
            }

            using var reader = new StreamReader(stream);
            files[name[ResourcePrefix.Length..]] = reader.ReadToEnd();
        }

        return files;
    }

    /// <summary>The built-in catalog, loaded; each problem said as a warning (a shipped build that skipped the tests).</summary>
    internal static IReadOnlyList<EmbeddedModel> LoadBuiltIn()
    {
        var (models, problems) = Load(BuiltInResources());
        foreach (string problem in problems)
        {
            DiagnosticLog.Warn(KvFitPicker.Category, "catalog: " + problem);
        }

        return models;
    }

    /// <summary>
    /// <paramref name="files"/> (a path below the catalog's folder, <c>owner/repo.json</c>, to its text) as models, in the catalog's order, and
    /// the problems: a broken file, or a build that breaks a rule, is left out with one. Pure.
    /// </summary>
    public static (IReadOnlyList<EmbeddedModel> Models, IReadOnlyList<string> Problems) Load(IReadOnlyDictionary<string, string> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        var models = new List<EmbeddedModel>();
        var problems = new List<string>();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (path, text) in files.OrderBy(f => f.Key, StringComparer.Ordinal))
        {
            CatalogRepoFile? file;
            try
            {
                file = JsonSerializer.Deserialize(text, EmbeddedCatalogJsonContext.Default.CatalogRepoFile);
            }
            catch (JsonException ex)
            {
                problems.Add(path + ": not a catalog file (" + ex.Message + ")");
                continue;
            }

            if (file is null)
            {
                problems.Add(path + ": empty");
                continue;
            }

            if ((NullProblem(file) ?? FileProblem(path, file)) is { } wrong)
            {
                problems.Add(path + ": " + wrong);
                continue;
            }

            var card = CardOf(file)!;
            var mmproj = file.Mmproj is { } projector ? ToFile(projector) : null;   // none: text-only (Item #18)
            var drafter = file.Drafter is { } d ? new EmbeddedFile(d.Name, d.Bytes, d.Sha256) : null;
            var draft = string.Equals(file.Drafter?.Kind, "dflash", StringComparison.OrdinalIgnoreCase) ? DraftKind.DFlash : DraftKind.Mtp;
            foreach (var build in file.Builds)
            {
                if (BuildProblem(build) is { } broken)
                {
                    problems.Add(path + ": " + (build.Id.Length == 0 ? "a build" : build.Id) + ": " + broken);
                    continue;
                }

                if (!ids.Add(build.Id))
                {
                    problems.Add(path + ": " + build.Id + ": the id is taken");
                    continue;
                }

                // Split weights (Item #18): the model's file stands for the whole, the first part's name and every part's bytes.
                var parts = build.Parts is { Count: > 0 } split ? split.Select(ToFile).ToList() : [];
                var weights = parts.Count > 0 ? new EmbeddedFile(parts[0].Name, parts.Sum(p => p.Bytes), parts[0].Sha256) : ToFile(build.File!);
                models.Add(new EmbeddedModel(build.Id, build.Display ?? file.Display, build.Quant, file.Repository, file.Revision, weights, mmproj, card.Launch,
                    drafter, file.MtpHead == true, file.ToolCalls != false, draft)
                {
                    Card = card,
                    Nvfp4 = (build.Nvfp4 ?? file.Nvfp4) == true,
                    Parts = parts,
                    BuildRevision = build.Revision,
                    UncensoredFlag = file.Uncensored == true,
                });
            }
        }

        return ([.. models.OrderBy(m => m.Display, StringComparer.Ordinal).ThenBy(m => m.Model.Bytes)], problems);
    }

    /// <summary><paramref name="file"/> written as a catalog file's text (the generator's and the tests' form).</summary>
    public static string Write(CatalogRepoFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return JsonSerializer.Serialize(file, EmbeddedCatalogJsonContext.Default.CatalogRepoFile).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
    }

    private static EmbeddedFile ToFile(CatalogFileEntry entry) => new(entry.Name, entry.Bytes, entry.Sha256) { CpuBytes = entry.CpuBytes is >= 0 and var cpu && cpu <= entry.Bytes ? cpu : null };

    /// <summary>The file's card: its own (Item #18) when it carries one, else the built-in card it names; null for neither.</summary>
    private static SamplingCard? CardOf(CatalogRepoFile file) =>
        file.Sampling is { Thinking: { } thinking } own ? new SamplingCard(own.Name, thinking, own.NoThinking ?? thinking) : SamplingCards.ByName(file.Card);

    // ── Your catalog (2026-12-09, Item #18): <models>/_catalog/<owner>/<repo>.json, the built-in format, global as the models are ──

    /// <summary>Your catalog's folder under the embedded models folder.</summary>
    public static string YoursFolder(string modelsDirectory) => Path.Combine(modelsDirectory, CatalogFolderName);

    /// <summary>Where your catalog keeps <paramref name="repository"/>'s file.</summary>
    public static string YoursPath(string modelsDirectory, string repository) =>
        Path.Combine(YoursFolder(modelsDirectory), Path.Combine(repository.Split('/')) + ".json");

    /// <summary>
    /// Your catalog, read from disk: each model marked <see cref="EmbeddedModel.Yours"/>; one whose id, weights file or weights hash a built-in
    /// already has is left out with a warning (the built-in wins). Nothing there: none.
    /// </summary>
    public static IReadOnlyList<EmbeddedModel> LoadYours(string modelsDirectory, IReadOnlyList<EmbeddedModel> builtIn)
    {
        ArgumentNullException.ThrowIfNull(builtIn);
        string folder = YoursFolder(modelsDirectory);
        if (!Directory.Exists(folder))
        {
            return [];
        }

        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        try
        {
            foreach (string path in Directory.EnumerateFiles(folder, "*.json", SearchOption.AllDirectories))
            {
                // A repository's file always sits under <owner>/ (2026-12-11): a JSON file at the folder's top (builds.json, the per-build choices,
                // EmbeddedBuildChoices) is never a broken catalog file.
                if (string.Equals(Path.GetDirectoryName(Path.GetFullPath(path))?.TrimEnd('\\', '/'), Path.GetFullPath(folder).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                files[Path.GetRelativePath(folder, path).Replace('\\', '/')] = File.ReadAllText(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Warn(KvFitPicker.Category, "your catalog: " + ex.Message);
            return [];
        }

        var (models, problems) = Load(files);
        foreach (string problem in problems)
        {
            DiagnosticLog.Warn(KvFitPicker.Category, "your catalog: " + problem);
        }

        var kept = new List<EmbeddedModel>();
        foreach (var model in models)
        {
            if (builtIn.Any(b => string.Equals(b.Id, model.Id, StringComparison.OrdinalIgnoreCase)
                || string.Equals(b.Model.Sha256, model.Model.Sha256, StringComparison.OrdinalIgnoreCase)))
            {
                DiagnosticLog.Warn(KvFitPicker.Category, "your catalog: " + model.Id + ": a built-in model has its id or weights, so it is left out");
                continue;
            }

            kept.Add(model with { Yours = true });
        }

        return kept;
    }

    /// <summary>
    /// Adds <paramref name="entry"/>'s builds to your catalog (Item #18): into the repository's file when there is one (its other builds kept, a
    /// build with the same id replaced), else a new file. Written atomically. A file there that can't be read or doesn't parse is never overwritten
    /// (2026-12-10, review #30): an <see cref="IOException"/> says so, and the caller shows it.
    /// <para>
    /// Since 2026-12-11 (review #5) the file's shared fields stay its own (name, card, projector, drafter, flags, pin): a second quant's install no
    /// longer rewrote what the repository's other builds load with. Only a build carries its own name, pin and NVFP4 flag
    /// (<see cref="CatalogBuild.Display"/>, <see cref="CatalogBuild.Revision"/>, <see cref="CatalogBuild.Nvfp4"/>), so the new build's differences
    /// go there. The merged file's own card is held to the cards' range (review #13: a file an earlier install left out of range loads again), and
    /// the file is written only when it loads whole: any problem is an <see cref="IOException"/>, nothing written.
    /// </para>
    /// </summary>
    public static string SaveYours(string modelsDirectory, CatalogRepoFile entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        string path = YoursPath(modelsDirectory, entry.Repository);
        var merged = entry;
        if (ReadFile(path) is { } existing)
        {
            foreach (var build in entry.Builds)
            {
                if (build.Revision is null && !string.Equals(existing.Revision, entry.Revision, StringComparison.OrdinalIgnoreCase))
                {
                    build.Revision = entry.Revision;
                }

                if (build.Display is null && !string.Equals(existing.Display, entry.Display, StringComparison.Ordinal))
                {
                    build.Display = entry.Display;
                }

                if (build.Nvfp4 is null && (existing.Nvfp4 == true) != (entry.Nvfp4 == true))
                {
                    build.Nvfp4 = entry.Nvfp4 == true;
                }
            }

            var ids = entry.Builds.Select(b => b.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            existing.Builds = [.. existing.Builds.Where(b => !ids.Contains(b.Id)), .. entry.Builds];
            if (entry.Uncensored == true)
            {
                existing.Uncensored = true;   // 2026-12-10: once said, kept, whichever install said it
            }

            merged = existing;
        }

        if (merged.Sampling is { } own)
        {
            SamplingCards.ClampToCard(own.Thinking);
            SamplingCards.ClampToCard(own.NoThinking);
        }

        string text = Write(merged);
        var (_, problems) = Load(new Dictionary<string, string>(StringComparer.Ordinal) { [merged.Repository + ".json"] = text });
        if (problems.Count > 0)
        {
            throw new IOException(EmbeddedLlmText.YourCatalogRefused(problems[0]));
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        Files.WorkingDirectory.WriteAtomically(path, System.Text.Encoding.UTF8.GetBytes(text));
        return path;
    }

    /// <summary>
    /// The file's shared fields as your catalog holds them for <paramref name="repository"/>, or null when it holds none (or the file won't read):
    /// what a second quant's install shows locked (2026-12-11, review #5).
    /// </summary>
    public static CatalogRepoFile? YoursFor(string modelsDirectory, string repository)
    {
        ArgumentNullException.ThrowIfNull(repository);
        try
        {
            return ReadFile(YoursPath(modelsDirectory, repository));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Takes <paramref name="model"/>'s build out of your catalog (Item #18's Forget): the file goes when it was the last build. False when it
    /// wasn't there; an <see cref="IOException"/> when the file can't be read or doesn't parse (2026-12-10, review #30).
    /// </summary>
    public static bool ForgetYours(string modelsDirectory, EmbeddedModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return ForgetYours(modelsDirectory, model.Repository, model.Id);
    }

    /// <summary>
    /// <see cref="ForgetYours(string, EmbeddedModel)"/> by repository and build id (2026-12-10, review #31: an install whose entry didn't load back
    /// has no model to name, and its build is taken back out by these).
    /// </summary>
    public static bool ForgetYours(string modelsDirectory, string repository, string id)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(id);
        string path = YoursPath(modelsDirectory, repository);
        if (ReadFile(path) is not { } file)
        {
            return false;
        }

        int before = file.Builds.Count;
        file.Builds = [.. file.Builds.Where(b => !string.Equals(b.Id, id, StringComparison.OrdinalIgnoreCase))];
        if (file.Builds.Count == before)
        {
            return false;
        }

        if (file.Builds.Count == 0)
        {
            File.Delete(path);
        }
        else
        {
            Files.WorkingDirectory.WriteAtomically(path, System.Text.Encoding.UTF8.GetBytes(Write(file)));
        }

        return true;
    }

    /// <summary>
    /// Your catalog's file for a repository: null when there is none; an <see cref="IOException"/> (<see cref="EmbeddedLlmText.YourCatalogUnreadable"/>)
    /// when one is there but doesn't parse, and the read's own when it can't be read (2026-12-10, review #30: either read as none, and the save
    /// wrote the new entry alone over every other build).
    /// </summary>
    private static CatalogRepoFile? ReadFile(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        string text = File.ReadAllText(path);
        CatalogRepoFile? file;
        try
        {
            file = JsonSerializer.Deserialize(text, EmbeddedCatalogJsonContext.Default.CatalogRepoFile);
        }
        catch (JsonException)
        {
            file = null;
        }

        // A null build or part is a file that won't read, as a null where a value must be is (2026-12-11, review #17).
        return file is not null && NullProblem(file) is null ? file : throw new IOException(EmbeddedLlmText.YourCatalogUnreadable(Path.GetFileName(path)));
    }

    /// <summary>A null in a list a file holds (a build, a part), which the nullable annotations can't refuse (2026-12-11, review #17); null when none.</summary>
    private static string? NullProblem(CatalogRepoFile file) =>
        file.Builds.Any(b => b is null) ? "a build is null"
        : file.Builds.Any(b => b.Parts?.Any(p => p is null) == true) ? "a part is null"
        : null;

    /// <summary>Why a whole file can't load, or null.</summary>
    private static string? FileProblem(string path, CatalogRepoFile file)
    {
        if (!RepositoryName().IsMatch(file.Repository))
        {
            return "the repository is no owner/name";
        }

        if (!string.Equals(path.Replace('\\', '/'), file.Repository + ".json", StringComparison.OrdinalIgnoreCase))
        {
            return "the file isn't at " + file.Repository + ".json";
        }

        if (!Revision().IsMatch(file.Revision))
        {
            return "the revision is no 40-hex commit";
        }

        if (string.IsNullOrWhiteSpace(file.Display))
        {
            return "no display name";
        }

        if (file.Sampling is { } own)
        {
            if (string.IsNullOrWhiteSpace(own.Name) || own.Thinking is null)
            {
                return "its own sampling card has no name or no thinking set";
            }

            // Its values held to the ranges the built-in cards are (2026-12-10, review #63).
            string? range = SamplingCards.RangeProblem(own.Thinking) ?? (own.NoThinking is { } plain ? SamplingCards.RangeProblem(plain) : null);
            if (range is not null)
            {
                return "its own sampling card: " + range;
            }
        }
        else if (SamplingCards.ByName(file.Card) is null)
        {
            return "no sampling card named " + file.Card;
        }

        if (file.Mmproj is { } mmproj && FileEntryProblem(mmproj.Name, mmproj.Bytes, mmproj.Sha256) is not null)
        {
            return "the projector is broken";   // none is a text-only model (2026-12-09, Item #18)
        }

        if (file.Drafter is { } drafter && (FileEntryProblem(drafter.Name, drafter.Bytes, drafter.Sha256) is not null
            || drafter.Kind is not (null or "mtp" or "dflash")))
        {
            return "the drafter is broken";
        }

        return file.Builds.Count == 0 ? "no builds" : null;
    }

    /// <summary>Why one build can't load, or null.</summary>
    private static string? BuildProblem(CatalogBuild build)
    {
        if (!CatalogId().IsMatch(build.Id) || build.Id is EmbeddedModelCatalog.SharedFolderName or CatalogFolderName)
        {
            return "the id must be lowercase letters, digits, dots, dashes or underscores, never _shared or _catalog";
        }

        if (build.Revision is { } pinned && !Revision().IsMatch(pinned))
        {
            return "the build's revision is no 40-hex commit";
        }

        if (string.IsNullOrWhiteSpace(build.Quant))
        {
            return "no quant";
        }

        if (build.Parts is { Count: > 0 } parts)
        {
            // Split weights (Item #18): two parts at least, each a good entry, and no plain file beside them.
            return build.File is not null ? "both a file and parts"
                : parts.Count < 2 ? "a split needs two parts or more"
                : parts.Select(p => FileEntryProblem(p.Name, p.Bytes, p.Sha256)).FirstOrDefault(p => p is not null);
        }

        return build.File is not { } weights ? "no weights file" : FileEntryProblem(weights.Name, weights.Bytes, weights.Sha256);
    }

    /// <summary>Why one file entry breaks the catalog's rules (a usable name, a size above zero, a 64-hex SHA-256), or null; the per-build choices' rule too (2026-12-11).</summary>
    internal static string? FileEntryProblem(string name, long bytes, string sha256) =>
        !UsableName(name) ? "a file has no usable name"
        : bytes <= 0 ? name + ": the size must be above zero"
        : !Sha256().IsMatch(sha256) ? name + ": the SHA-256 is no 64 lowercase hex"
        : null;

    /// <summary>
    /// A file's name in the repository that can be a path below the model's folder: slash-separated segments, none empty, <c>.</c> or <c>..</c>, none
    /// holding a character no file name may (2026-12-10, review #13: <c>C:x.gguf</c> passed and on Windows named a file on drive C), never rooted.
    /// </summary>
    private static bool UsableName(string name) =>
        !string.IsNullOrWhiteSpace(name) && !name.Contains('\\') && !Path.IsPathRooted(name)
        && name.Split('/').All(segment => segment.Length > 0 && segment is not ("." or "..")
            && segment.IndexOfAny([':', '<', '>', '"', '|', '?', '*']) < 0 && segment.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
            && !segment.Any(char.IsControl));
}

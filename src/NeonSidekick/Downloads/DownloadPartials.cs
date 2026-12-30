using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Speech;

namespace NeonSidekick.Downloads;

/// <summary>
/// What a resumable download left on disk (2026-12-07, the <c>/downloads</c> plan: partials survive a restart): one row per thing, never one per
/// file. <paramref name="Model"/> the catalog model it resumes (its weights, or a projector or drafter in <c>_shared</c>), <paramref name="Runtime"/>
/// the pinned llama.cpp's <c>.parts</c> folder; neither, an orphan (Delete only). <paramref name="Files"/> what a delete takes.
/// </summary>
public sealed record PartialFile(string Name, string Path, long Bytes, long? Size, string? Note, EmbeddedModel? Model, bool Runtime, IReadOnlyList<string> Files)
{
    /// <summary>No download claims it: a partial no catalog entry matches, an older runtime's parts, a stale temporary file.</summary>
    public bool Orphan => Model is null && !Runtime;

    /// <summary>How far it got, when its size is known.</summary>
    public double? Fraction => Size is > 0 ? Math.Clamp(Bytes / (double)Size.Value, 0, 1) : null;

    /// <summary>
    /// The target of the download it resumes: the model's folder (its weights' or a shared file's), the runtime's install folder; empty for an
    /// orphan. A paused row of this run whose target this is shows once, as the partial (2026-12-08, review fix #22: told apart by name, a
    /// runtime's "Cuda" and "cuda" showed twice).
    /// </summary>
    public string Resumes { get; init; } = "";

    /// <summary>A runtime partial's own backend, which ▶ resumes (2026-12-08, review fix #44: it resumed the backend in force now).</summary>
    public LlamaBackend? Backend { get; init; }

    /// <summary>As a Paused row of the pane: its name, bytes and note.</summary>
    public DownloadEntry Entry(int id) => new(id, Name, Runtime ? DownloadKind.Runtime : Model is null ? DownloadKind.File : DownloadKind.Model, DownloadState.Paused)
    {
        Target = Path,
        Received = Bytes,
        Total = Size,
        Resumable = !Orphan,
        Detail = Note,
    };
}

/// <summary>
/// The partials scan (2026-12-07): weights under <c>models/llm/&lt;id&gt;/</c>, projectors and drafters in <c>_shared</c> matched by name against every
/// catalog model's shared files, the runtime's <c>llama/&lt;tag&gt;-&lt;backend&gt;.parts/</c>, and stale <c>.tmp</c> files and <c>.extracting</c> folders
/// as orphans. Found through <see cref="ModelStore"/>'s own names, never a second copy of the suffixes. Every path <paramref name="running"/>
/// answers true for (a download writing it now) is left out, so nothing being written is ever listed or deleted.
/// </summary>
public static class DownloadPartials
{
    private const string TempSuffix = ".tmp";

    /// <summary>Every partial under <paramref name="modelsDirectory"/> (<c>models/llm</c>) and <paramref name="llamaDirectory"/>; orphans last.</summary>
    public static IReadOnlyList<PartialFile> Scan(string modelsDirectory, string llamaDirectory, IReadOnlyList<EmbeddedModel> catalog, Func<string, bool> running)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(running);
        var found = new List<PartialFile>();
        try
        {
            ScanModels(modelsDirectory, catalog, running, found);
            ScanRuntime(llamaDirectory, running, found);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Diagnostics.DiagnosticLog.Warn("Downloads", "The partials scan stopped: " + ex.Message);
        }

        // One row per model: a shared partial of several models is named for the first of them with its weights on disk, else the first in
        // catalog order (SharedOwner), and a model's weights and its shared partials stay separate rows only when they are different files.
        return [.. found.Where(p => !p.Orphan), .. found.Where(p => p.Orphan)];
    }

    /// <summary>The bytes the partials hold, orphans included (the caption's disk line).</summary>
    public static long Bytes(IEnumerable<PartialFile> partials) => partials.Sum(p => p.Bytes);

    /// <summary>
    /// Whether <paramref name="partial"/> is what <paramref name="entry"/> left: by target (2026-12-08, review fix #22), never by name. The row's
    /// target holds the partial (a model's folder its weights, an install folder its <c>.parts</c>), or is the target the partial resumes.
    /// </summary>
    public static bool SameDownload(DownloadEntry entry, PartialFile partial)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(partial);
        if (partial.Orphan || entry.Target.Length == 0)
        {
            return false;
        }

        return DownloadRegistry.Covers(entry.Target, partial.Path) || (partial.Resumes.Length > 0 && PathsEqual(entry.Target, partial.Resumes));
    }

    /// <summary>
    /// This run's rows with the partials on disk as Paused rows (ids <c>-1</c>, <c>-2</c>, … in <paramref name="partials"/>' order): a paused row a
    /// partial stands for shows once, as the partial (the file on disk is what resumes). The pane's list and the lines without it both start here.
    /// </summary>
    public static IReadOnlyList<DownloadEntry> Merge(IReadOnlyList<DownloadEntry> entries, IReadOnlyList<PartialFile> partials)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(partials);
        return [.. entries.Where(e => !(e.State == DownloadState.Paused && partials.Any(p => SameDownload(e, p)))),
            .. partials.Select((p, i) => p.Entry(-(i + 1)))];
    }

    private static void ScanModels(string modelsDirectory, IReadOnlyList<EmbeddedModel> catalog, Func<string, bool> running, List<PartialFile> found)
    {
        if (string.IsNullOrEmpty(modelsDirectory) || !Directory.Exists(modelsDirectory))
        {
            return;
        }

        string shared = EmbeddedModelCatalog.SharedFolder(modelsDirectory);
        foreach (string folder in Directory.EnumerateDirectories(modelsDirectory))
        {
            bool isShared = string.Equals(Path.GetFullPath(folder).TrimEnd('\\', '/'), Path.GetFullPath(shared).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
            var model = isShared ? null : EmbeddedModelCatalog.Find(Path.GetFileName(folder), catalog);
            foreach (var (target, files, bytes) in PartialsIn(folder))
            {
                if (running(target))
                {
                    continue;
                }

                if (isShared && SharedOwner(modelsDirectory, catalog, target) is { } owner)
                {
                    // The owner's own projector by reference, never "mmproj" sniffed in a name (2026-12-08, review fix #105).
                    string part = ReferenceEquals(owner.File, owner.Model.Mmproj) ? DownloadText.ProjectorWord : DownloadText.DrafterWord;
                    found.Add(new PartialFile(DownloadText.ModelName(owner.Model.Display, owner.Model.Quant), target, bytes, owner.File.Bytes, DownloadText.PartOf(part, owner.File.Bytes > 0 ? bytes / (double)owner.File.Bytes : null),
                        owner.Model, false, files) { Resumes = EmbeddedModelCatalog.Folder(modelsDirectory, owner.Model) });
                }
                else if (model is not null && EmbeddedModelCatalog.WeightSpecs(modelsDirectory, model).FirstOrDefault(spec => PathsEqual(spec.Path, target)) is { } weights)
                {
                    // A part's partial (2026-12-09, Item #18: split weights) reads against that part's size.
                    found.Add(new PartialFile(DownloadText.ModelName(model.Display, model.Quant), target, bytes, weights.ApproxBytes, null, model, false, files)
                        { Resumes = EmbeddedModelCatalog.Folder(modelsDirectory, model) });
                }
                else
                {
                    found.Add(new PartialFile(Path.GetFileName(target), target, bytes, null, DownloadText.OrphanNote, null, false, files));
                }
            }

            foreach (string temp in Directory.EnumerateFiles(folder, "*" + TempSuffix).Where(t => !running(t)))
            {
                found.Add(new PartialFile(Path.GetFileName(temp), temp, SizeOf(temp), null, DownloadText.OrphanNote, null, false, [temp]));
            }
        }
    }

    private static void ScanRuntime(string llamaDirectory, Func<string, bool> running, List<PartialFile> found)
    {
        if (string.IsNullOrEmpty(llamaDirectory) || !Directory.Exists(llamaDirectory))
        {
            return;
        }

        foreach (string folder in Directory.EnumerateDirectories(llamaDirectory))
        {
            string name = Path.GetFileName(folder);
            string install = folder;
            if (name.EndsWith(".parts", StringComparison.OrdinalIgnoreCase))
            {
                install = folder[..^".parts".Length];
                if (!PathsEqual(ModelStore.PartsPath(install), folder) || running(install) || running(folder))
                {
                    continue;
                }

                string build = Path.GetFileName(install);
                bool pinned = build.StartsWith(LlamaRelease.Tag + "-", StringComparison.Ordinal);
                string backend = pinned ? build[(LlamaRelease.Tag.Length + 1)..] : build;
                var known = pinned ? BackendNamed(backend) : null;
                found.Add(new PartialFile(DownloadText.RuntimeName(backend), folder, FolderBytes(folder), null,
                    known is not null ? null : DownloadText.OldRuntimeNote, null, known is not null, [folder])
                    { Resumes = known is not null ? install : "", Backend = known });
            }
            else if (Path.GetFileName(folder).EndsWith(ModelStore.ExtractingPattern[1..], StringComparison.OrdinalIgnoreCase) && !running(folder))
            {
                found.Add(new PartialFile(name, folder, FolderBytes(folder), null, DownloadText.OrphanNote, null, false, [folder]));
            }
        }
    }

    /// <summary>
    /// The downloads a folder's partials stand for (x for x.partial and for x.partial.i-of-n alike, each once, in name order), each with its files
    /// (the <c>.partial</c> and every <c>x.partial.*</c>) and the bytes they hold (the <c>.partial</c> and the well-named parts, as
    /// <see cref="ModelStore.PartialBytes"/> counts). From one listing of the folder (2026-12-11, the user's report of a slow <c>/downloads</c>:
    /// each target listed the folder three times more, and each file of it once).
    /// </summary>
    private static List<(string Target, List<string> Files, long Bytes)> PartialsIn(string folder)
    {
        string marker = ModelStore.PartialPath("");
        var listed = new DirectoryInfo(folder).EnumerateFiles("*" + marker + "*").Select(f => (Path: Path.Combine(folder, f.Name), f.Name, f.Length)).ToList();
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (_, name, _) in listed)
        {
            int at = name.LastIndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (at <= 0)
            {
                continue;
            }

            string rest = name[(at + marker.Length)..];
            if (rest.Length == 0 || (rest[0] == '.' && ParallelDownload.PartNumbers(rest.AsSpan(1)) is not null))
            {
                names.Add(name[..at]);
            }
        }

        var found = new List<(string, List<string>, long)>();
        foreach (string name in names)
        {
            string whole = name + marker;
            string parts = whole + ".";
            var files = new List<string>();
            long bytes = 0;
            foreach (var (path, _, length) in listed.Where(f => f.Name.Equals(whole, StringComparison.OrdinalIgnoreCase)))
            {
                files.Add(path);
                bytes += length;
            }

            foreach (var (path, file, length) in listed.Where(f => f.Name.Length > parts.Length && f.Name.StartsWith(parts, StringComparison.OrdinalIgnoreCase)))
            {
                files.Add(path);
                if (ParallelDownload.PartNumbers(file.AsSpan(parts.Length)) is not null)
                {
                    bytes += length;
                }
            }

            found.Add((Path.Combine(folder, name), files, bytes));
        }

        return found;
    }

    /// <summary>
    /// The model a shared partial is named for: of the catalog models that use the file, the first whose weights are on disk, whole or in part,
    /// else the first in catalog order (2026-12-08, review fix #4: always the first, so ▶ resumed a whole install of a model nobody had started,
    /// when the file was another build's).
    /// </summary>
    private static (EmbeddedModel Model, EmbeddedFile File)? SharedOwner(string modelsDirectory, IReadOnlyList<EmbeddedModel> catalog, string target)
    {
        (EmbeddedModel, EmbeddedFile)? first = null;
        foreach (var model in catalog)
        {
            foreach (var file in EmbeddedModelCatalog.SharedFiles(model))
            {
                if (!PathsEqual(EmbeddedModelCatalog.SharedPath(modelsDirectory, file), target))
                {
                    continue;
                }

                if (EmbeddedModelCatalog.WeightSpecs(modelsDirectory, model).Any(w => File.Exists(w.Path) || ModelStore.PartialBytes(w.Path) > 0))
                {
                    return (model, file);
                }

                first ??= (model, file);
            }
        }

        return first;
    }

    // A pinned runtime folder's backend, by LlamaRelease's own lowercase name; null for a name it doesn't make.
    private static LlamaBackend? BackendNamed(string name)
    {
        foreach (var backend in Enum.GetValues<LlamaBackend>())
        {
            if (string.Equals(LlamaRelease.Name(backend), name, StringComparison.OrdinalIgnoreCase))
            {
                return backend;
            }
        }

        return null;
    }

    private static bool PathsEqual(string a, string b) =>
        string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    private static long SizeOf(string file)
    {
        try
        {
            return new FileInfo(file).Length;
        }
        catch (IOException)
        {
            return 0;
        }
    }

    internal static long FolderBytes(string folder)
    {
        try
        {
            return Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Sum(SizeOf);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }
}

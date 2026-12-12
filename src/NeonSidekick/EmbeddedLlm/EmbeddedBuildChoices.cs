using System.Text;
using System.Text.Json;
using NeonSidekick.Diagnostics;
using NeonSidekick.UI;

namespace NeonSidekick.EmbeddedLlm;

/// <summary>
/// One build's own choices (2026-12-11, the user's asks): an <see cref="Alias"/> shown in place of the catalog's name, and a vision projector and drafter
/// other than the catalog's. A field the build doesn't set (<see cref="SetsVision"/>, <see cref="SetsDrafter"/> false) is the catalog's pick; set to
/// null it is none (a text-only build, no drafter file).
/// </summary>
public sealed record EmbeddedBuildChoice
{
    /// <summary>The name shown in place of the catalog's; null for the catalog's.</summary>
    public string? Alias { get; init; }

    /// <summary>Whether the build sets its own projector (<see cref="Vision"/>, null for none).</summary>
    public bool SetsVision { get; init; }

    public EmbeddedFile? Vision { get; init; }

    /// <summary>Whether the build sets its own drafter (<see cref="Drafter"/>, null for none, with its <see cref="Draft"/> kind).</summary>
    public bool SetsDrafter { get; init; }

    public EmbeddedFile? Drafter { get; init; }

    public DraftKind Draft { get; init; }

    /// <summary>Nothing set: the build is dropped from the file.</summary>
    public bool IsEmpty => Alias is null && !SetsVision && !SetsDrafter;
}

/// <summary>
/// <c>builds.json</c> as read: each build's choices by id (any case), the shared files a switch couldn't delete yet (<see cref="Leftovers"/>), and
/// whether a file was there that wouldn't parse (<see cref="Broken"/>: read as empty, and never written over).
/// </summary>
public sealed record EmbeddedBuildChoiceSet(IReadOnlyDictionary<string, EmbeddedBuildChoice> Builds, IReadOnlyList<EmbeddedFile> Leftovers, bool Broken = false)
{
    public static readonly EmbeddedBuildChoiceSet Empty = new(new Dictionary<string, EmbeddedBuildChoice>(StringComparer.OrdinalIgnoreCase), []);

    /// <summary>The build's choices, or null when it has none.</summary>
    public EmbeddedBuildChoice? For(string id) => Builds.TryGetValue(id, out var choice) ? choice : null;
}

/// <summary>
/// The per-build choice file, <c>&lt;models&gt;/llm/_catalog/builds.json</c> (2026-12-11, the user's asks: switch an installed model's drafter, then its
/// vision projector, among its repository's files, "this build only", built-ins too; and an alias for a long name). Global, as the models are. A
/// field left out is the catalog's pick and <c>null</c> none:
/// <code>{ "builds": { "&lt;id&gt;": { "alias": "…", "vision": {name, bytes, sha256} | null, "drafter": {name, bytes, sha256, kind} | null } },
///   "leftovers": [ {name, bytes, sha256} ] }</code>
/// <para>Each file is held to the catalog's rules (<see cref="EmbeddedCatalogFile.FileEntryProblem"/>, a drafter's kind) and an alias to
/// <see cref="AliasProblem"/>; a bad field is skipped with a warning, never fatal. A file that won't parse reads as empty with a warning, and a save
/// refuses to write over it (review #30's rule for your catalog). <see cref="Apply"/> lays the choices over a catalog: the alias as
/// <see cref="EmbeddedModel.Display"/> (so every place that names the model follows it), the catalog's own name kept as
/// <see cref="EmbeddedModel.CatalogDisplay"/>.</para>
/// <para>Leftovers: an old projector or drafter a switch left that a running server held (Windows), deleted at a later catalog read
/// (<see cref="EmbeddedModels.ReloadCatalog"/>).</para>
/// </summary>
public static class EmbeddedBuildChoices
{
    /// <summary>The file's name in your catalog's folder.</summary>
    public const string FileName = "builds.json";

    /// <summary>
    /// The most cells an alias takes (2026-12-11): the embedded name column's cap less its two blanks (<c>SettingsMenu.EmbeddedModelNameCap</c>, 48),
    /// so an alias is never cut in the lists.
    /// </summary>
    public const int AliasMaxCells = 46;

    private static readonly Lock Gate = new();

    /// <summary><c>&lt;modelsDirectory&gt;/_catalog/builds.json</c>.</summary>
    public static string PathFor(string modelsDirectory) => Path.Combine(EmbeddedCatalogFile.YoursFolder(modelsDirectory), FileName);

    /// <summary>Why <paramref name="alias"/> (trimmed) can't be a name, or null: one line, no control characters, 1 to <see cref="AliasMaxCells"/> cells.</summary>
    public static string? AliasProblem(string alias)
    {
        ArgumentNullException.ThrowIfNull(alias);
        string trimmed = alias.Trim();
        return trimmed.Length == 0 ? EmbeddedLlmText.AliasBlank
            : trimmed.Any(char.IsControl) ? EmbeddedLlmText.AliasControl
            : TextCells.Width(trimmed) > AliasMaxCells ? EmbeddedLlmText.AliasTooLong(AliasMaxCells)
            : null;
    }

    /// <summary>The file as read; <see cref="EmbeddedBuildChoiceSet.Empty"/> when there is none or it can't be read (a warning then).</summary>
    public static EmbeddedBuildChoiceSet Read(string modelsDirectory)
    {
        string path = PathFor(modelsDirectory);
        string text;
        try
        {
            if (!File.Exists(path))
            {
                return EmbeddedBuildChoiceSet.Empty;
            }

            text = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Warn(KvFitPicker.Category, FileName + ": " + ex.Message);
            return EmbeddedBuildChoiceSet.Empty with { Broken = true };
        }

        return Parse(text, warn: true);
    }

    /// <summary><paramref name="text"/> as a choice set: each bad field skipped (with a warning when <paramref name="warn"/>); one that won't parse is empty and broken. Pure but for the warnings.</summary>
    public static EmbeddedBuildChoiceSet Parse(string text, bool warn = false)
    {
        ArgumentNullException.ThrowIfNull(text);
        void Warn(string problem)
        {
            if (warn)
            {
                DiagnosticLog.Warn(KvFitPicker.Category, FileName + ": " + problem);
            }
        }

        try
        {
            using var document = JsonDocument.Parse(text, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                Warn("not a choice file");
                return EmbeddedBuildChoiceSet.Empty with { Broken = true };
            }

            var builds = new Dictionary<string, EmbeddedBuildChoice>(StringComparer.OrdinalIgnoreCase);
            if (document.RootElement.TryGetProperty("builds", out var all) && all.ValueKind == JsonValueKind.Object)
            {
                foreach (var build in all.EnumerateObject())
                {
                    if (build.Value.ValueKind != JsonValueKind.Object)
                    {
                        Warn(build.Name + ": not an object");
                        continue;
                    }

                    var choice = new EmbeddedBuildChoice();
                    if (build.Value.TryGetProperty("alias", out var alias))
                    {
                        if (alias.ValueKind == JsonValueKind.String && alias.GetString() is { } name && AliasProblem(name) is null)
                        {
                            choice = choice with { Alias = name.Trim() };
                        }
                        else
                        {
                            Warn(build.Name + ": the alias is skipped");
                        }
                    }

                    if (build.Value.TryGetProperty("vision", out var vision))
                    {
                        if (vision.ValueKind == JsonValueKind.Null)
                        {
                            choice = choice with { SetsVision = true, Vision = null };
                        }
                        else if (ReadFile(vision) is { } file)
                        {
                            choice = choice with { SetsVision = true, Vision = file };
                        }
                        else
                        {
                            Warn(build.Name + ": the vision file is skipped");
                        }
                    }

                    if (build.Value.TryGetProperty("drafter", out var drafter))
                    {
                        if (drafter.ValueKind == JsonValueKind.Null)
                        {
                            choice = choice with { SetsDrafter = true, Drafter = null };
                        }
                        else if (ReadFile(drafter) is { } file && KindOf(drafter) is { } kind)
                        {
                            choice = choice with { SetsDrafter = true, Drafter = file, Draft = kind };
                        }
                        else
                        {
                            Warn(build.Name + ": the drafter is skipped");
                        }
                    }

                    if (!choice.IsEmpty)
                    {
                        builds[build.Name] = choice;
                    }
                }
            }

            var leftovers = new List<EmbeddedFile>();
            if (document.RootElement.TryGetProperty("leftovers", out var left) && left.ValueKind == JsonValueKind.Array)
            {
                foreach (var entry in left.EnumerateArray())
                {
                    if (ReadFile(entry) is { } file)
                    {
                        leftovers.Add(file);
                    }
                }
            }

            return new EmbeddedBuildChoiceSet(builds, leftovers);
        }
        catch (JsonException ex)
        {
            Warn("not a choice file (" + ex.Message + ")");
            return EmbeddedBuildChoiceSet.Empty with { Broken = true };
        }
    }

    // A file entry held to the catalog's rules; null when it breaks one.
    private static EmbeddedFile? ReadFile(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object
            || !element.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String
            || !element.TryGetProperty("bytes", out var bytes) || bytes.ValueKind != JsonValueKind.Number || !bytes.TryGetInt64(out long size)
            || !element.TryGetProperty("sha256", out var sha) || sha.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        string file = name.GetString()!;
        string hash = sha.GetString()!;
        return EmbeddedCatalogFile.FileEntryProblem(file, size, hash) is null ? new EmbeddedFile(file, size, hash) : null;
    }

    // A drafter's kind: mtp (the default) or dflash; null for any other.
    private static DraftKind? KindOf(JsonElement drafter) =>
        !drafter.TryGetProperty("kind", out var kind) || kind.ValueKind == JsonValueKind.Null ? DraftKind.Mtp
        : kind.ValueKind != JsonValueKind.String ? null
        : string.Equals(kind.GetString(), "mtp", StringComparison.OrdinalIgnoreCase) ? DraftKind.Mtp
        : string.Equals(kind.GetString(), "dflash", StringComparison.OrdinalIgnoreCase) ? DraftKind.DFlash
        : null;

    /// <summary><paramref name="set"/> as the file's text: builds by id (ordinal), the fields in their order, leftovers last. Pure.</summary>
    public static string Write(EmbeddedBuildChoiceSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteStartObject("builds");
            foreach (var (id, choice) in set.Builds.Where(b => !b.Value.IsEmpty).OrderBy(b => b.Key, StringComparer.Ordinal))
            {
                writer.WriteStartObject(id);
                if (choice.Alias is { } alias)
                {
                    writer.WriteString("alias", alias);
                }

                if (choice.SetsVision)
                {
                    WriteFile(writer, "vision", choice.Vision, null);
                }

                if (choice.SetsDrafter)
                {
                    WriteFile(writer, "drafter", choice.Drafter, choice.Drafter is null ? null : choice.Draft == DraftKind.DFlash ? "dflash" : "mtp");
                }

                writer.WriteEndObject();
            }

            writer.WriteEndObject();
            if (set.Leftovers.Count > 0)
            {
                writer.WriteStartArray("leftovers");
                foreach (var file in set.Leftovers)
                {
                    WriteFile(writer, null, file, null);
                }

                writer.WriteEndArray();
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
    }

    private static void WriteFile(Utf8JsonWriter writer, string? property, EmbeddedFile? file, string? kind)
    {
        if (file is null)
        {
            writer.WriteNull(property!);
            return;
        }

        if (property is null)
        {
            writer.WriteStartObject();
        }
        else
        {
            writer.WriteStartObject(property);
        }

        writer.WriteString("name", file.Name);
        writer.WriteNumber("bytes", file.Bytes);
        writer.WriteString("sha256", file.Sha256);
        if (kind is not null)
        {
            writer.WriteString("kind", kind);
        }

        writer.WriteEndObject();
    }

    /// <summary>Sets <paramref name="id"/>'s alias (trimmed); null or blank clears it. An <see cref="ArgumentException"/> for a bad one (<see cref="AliasProblem"/>).</summary>
    public static void SetAlias(string modelsDirectory, string id, string? alias)
    {
        string? name = string.IsNullOrWhiteSpace(alias) ? null : alias.Trim();
        if (name is not null && AliasProblem(name) is { } problem)
        {
            throw new ArgumentException(problem, nameof(alias));
        }

        Change(modelsDirectory, id, choice => choice with { Alias = name });
    }

    /// <summary>Sets <paramref name="id"/>'s projector; null is none (text-only).</summary>
    public static void SetVision(string modelsDirectory, string id, EmbeddedFile? file) =>
        Change(modelsDirectory, id, choice => choice with { SetsVision = true, Vision = file });

    /// <summary>Sets <paramref name="id"/>'s drafter and its kind; null is none.</summary>
    public static void SetDrafter(string modelsDirectory, string id, EmbeddedFile? file, DraftKind kind) =>
        Change(modelsDirectory, id, choice => choice with { SetsDrafter = true, Drafter = file, Draft = file is null ? DraftKind.Mtp : kind });

    /// <summary><paramref name="id"/>'s projector back to the catalog's pick.</summary>
    public static void ClearVision(string modelsDirectory, string id) =>
        Change(modelsDirectory, id, choice => choice with { SetsVision = false, Vision = null });

    /// <summary><paramref name="id"/>'s drafter back to the catalog's pick.</summary>
    public static void ClearDrafter(string modelsDirectory, string id) =>
        Change(modelsDirectory, id, choice => choice with { SetsDrafter = false, Drafter = null, Draft = DraftKind.Mtp });

    /// <summary>Drops <paramref name="id"/>'s entry (Forget, a new <c>/hf</c> install of the id); nothing written when it has none.</summary>
    public static void Forget(string modelsDirectory, string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        lock (Gate)
        {
            var set = Read(modelsDirectory);
            if (set.For(id) is null)
            {
                return;
            }

            var builds = new Dictionary<string, EmbeddedBuildChoice>(set.Builds, StringComparer.OrdinalIgnoreCase);
            builds.Remove(id);
            Save(modelsDirectory, set with { Builds = builds });
        }
    }

    /// <summary>Records <paramref name="file"/> as a leftover to delete at a later catalog read (once).</summary>
    public static void AddLeftover(string modelsDirectory, EmbeddedFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        lock (Gate)
        {
            var set = Read(modelsDirectory);
            if (set.Leftovers.Any(f => string.Equals(f.Sha256, file.Sha256, StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }

            Save(modelsDirectory, set with { Leftovers = [.. set.Leftovers, file] });
        }
    }

    /// <summary>The leftovers, taken out of the file (none written when there are none); the caller adds back the ones it still can't delete.</summary>
    public static IReadOnlyList<EmbeddedFile> TakeLeftovers(string modelsDirectory)
    {
        lock (Gate)
        {
            var set = Read(modelsDirectory);
            if (set.Leftovers.Count == 0 || set.Broken)
            {
                return [];
            }

            Save(modelsDirectory, set with { Leftovers = [] });
            return set.Leftovers;
        }
    }

    // One build's entry changed under the gate, read again first; an emptied entry goes.
    private static void Change(string modelsDirectory, string id, Func<EmbeddedBuildChoice, EmbeddedBuildChoice> change)
    {
        ArgumentNullException.ThrowIfNull(id);
        lock (Gate)
        {
            var set = Read(modelsDirectory);
            var builds = new Dictionary<string, EmbeddedBuildChoice>(set.Builds, StringComparer.OrdinalIgnoreCase);
            var changed = change(set.For(id) ?? new EmbeddedBuildChoice());
            if (changed.IsEmpty)
            {
                builds.Remove(id);
            }
            else
            {
                builds[id] = changed;
            }

            Save(modelsDirectory, set with { Builds = builds });
        }
    }

    // Written atomically; a file that wouldn't parse is never written over (an IOException that says so); an empty set deletes the file.
    private static void Save(string modelsDirectory, EmbeddedBuildChoiceSet set)
    {
        string path = PathFor(modelsDirectory);
        if (set.Broken)
        {
            throw new IOException(EmbeddedLlmText.YourCatalogUnreadable(FileName));
        }

        if (set.Builds.Count == 0 && set.Leftovers.Count == 0)
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }

            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        Files.WorkingDirectory.WriteAtomically(path, Encoding.UTF8.GetBytes(Write(set)));
    }

    /// <summary>
    /// <paramref name="models"/> with <paramref name="set"/>'s choices laid over them: the alias as <see cref="EmbeddedModel.Display"/> (the catalog's
    /// build kept as <see cref="EmbeddedModel.Catalogued"/>, its name <see cref="EmbeddedModel.CatalogDisplay"/>), the projector and drafter (and its kind)
    /// as chosen. A model with no choice is the same instance. Pure.
    /// </summary>
    public static IReadOnlyList<EmbeddedModel> Apply(IReadOnlyList<EmbeddedModel> models, EmbeddedBuildChoiceSet set)
    {
        ArgumentNullException.ThrowIfNull(models);
        ArgumentNullException.ThrowIfNull(set);
        return set.Builds.Count == 0 ? models : [.. models.Select(m => Apply(m, set))];
    }

    /// <summary>One model with its choices, or itself when it has none.</summary>
    public static EmbeddedModel Apply(EmbeddedModel model, EmbeddedBuildChoiceSet set)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(set);
        if (set.For(model.Id) is not { } choice)
        {
            return model;
        }

        var catalogued = model.Catalogued ?? model;
        var applied = catalogued with { Catalogued = catalogued };
        if (choice.Alias is { } alias)
        {
            applied = applied with { Display = alias };
        }

        if (choice.SetsVision)
        {
            applied = applied with { Mmproj = choice.Vision };
        }

        if (choice.SetsDrafter)
        {
            applied = applied with { Drafter = choice.Drafter, Draft = choice.Drafter is null ? catalogued.Draft : choice.Draft };
        }

        return applied;
    }
}

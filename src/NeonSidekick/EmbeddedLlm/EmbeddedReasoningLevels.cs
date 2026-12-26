using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using NeonSidekick.Diagnostics;
using NeonSidekick.Llm;

namespace NeonSidekick.EmbeddedLlm;

/// <summary>
/// What each embedded model's chat template takes for reasoning, learned at its first load (2026-12-25, the user's pick: the first load asks after it,
/// the next ones before): <c>&lt;home&gt;/models/llm/_catalog/reasoning.json</c>, beside <c>builds.json</c>, so every profile knows a model once
/// one of them loaded it. Keyed by the model's id and its weights' hash, so new weights are learned afresh. The facts as llama.cpp's <c>/props</c> gave
/// them, not the picker's rows, so a later rule reads the same file. Read once per run (the icon asks on every frame); a save reads the file again and
/// changes its own entry alone, since profiles and a second copy of the app share it. Broken JSON is nothing learned yet. A file that is there but can't
/// be read, or can't be saved, is never taken for an empty one and written over (2026-12-26, the review's #8): what this run learned waits in memory and
/// goes in with the next load's or removal's change.
/// </summary>
public sealed class EmbeddedReasoningLevels
{
    /// <summary>The file's name in your catalog's folder. Pinned.</summary>
    public const string FileName = "reasoning.json";

    private const string Category = "Embedded";

    private readonly string _path;
    private readonly Lock _lock = new();
    private readonly List<Func<Dictionary<string, EmbeddedReasoningEntry>, bool>> _held = [];   // the changes the file doesn't have yet, oldest first
    private Dictionary<string, EmbeddedReasoningEntry>? _models;
    private bool _refused;   // the last read was

    /// <param name="modelsDirectory">The embedded models folder (<see cref="IEmbeddedLlm.ModelsDirectory"/>).</param>
    public EmbeddedReasoningLevels(string modelsDirectory) => _path = PathFor(modelsDirectory);

    /// <summary><c>&lt;models&gt;/_catalog/reasoning.json</c>.</summary>
    public static string PathFor(string modelsDirectory) => Path.Combine(EmbeddedCatalogFile.YoursFolder(modelsDirectory), FileName);

    /// <summary>Whether <paramref name="model"/> was loaded since these weights came, so its levels are as known as they get.</summary>
    public bool Loaded(EmbeddedModel model) => Entry(model) is not null;

    /// <summary>The template's facts for <paramref name="model"/>, or null when it was never loaded or its server said nothing of them.</summary>
    public TemplateEfforts? Get(EmbeddedModel model) => Entry(model) is { Levels: { } levels } entry
        ? new TemplateEfforts(levels, entry.Rejected ?? [], Enum.TryParse<TemplateThinking>(entry.Thinking, ignoreCase: true, out var thinking) ? thinking : TemplateThinking.Unknown)
        : null;

    /// <summary>A clean load of <paramref name="model"/> and what its <c>/props</c> said; null facts (an older llama.cpp) still count as a load.</summary>
    public void Save(EmbeddedModel model, TemplateEfforts? facts)
    {
        ArgumentNullException.ThrowIfNull(model);
        var entry = facts is null ? new EmbeddedReasoningEntry()
            : new EmbeddedReasoningEntry { Levels = [.. facts.Levels], Rejected = [.. facts.Rejected], Thinking = facts.Thinking.ToString().ToLowerInvariant() };
        if (Entry(model) is { } had && Same(had, entry) && !Behind)
        {
            return;
        }

        string prefix = EmbeddedFitSetup.IdPart(model.Id) + "|";
        Change(models =>
        {
            foreach (string old in models.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList())
            {
                models.Remove(old);   // the weights before these
            }

            models[KeyOf(model)] = entry;
            return true;
        });
    }

    /// <summary>A removed model's entry dropped, so its next install asks after the load again.</summary>
    public void Forget(string modelId)
    {
        ArgumentNullException.ThrowIfNull(modelId);
        string prefix = EmbeddedFitSetup.IdPart(modelId) + "|";
        Change(models => models.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList().Count(models.Remove) > 0);
    }

    private static string KeyOf(EmbeddedModel model) => EmbeddedFitSetup.IdPart(model.Id) + "|w " + EmbeddedFitSetup.FilePart(model.Model);

    private static bool Same(EmbeddedReasoningEntry a, EmbeddedReasoningEntry b) =>
        a.Thinking == b.Thinking && (a.Levels is null) == (b.Levels is null)
        && (a.Levels ?? []).SequenceEqual(b.Levels ?? [], StringComparer.Ordinal) && (a.Rejected ?? []).SequenceEqual(b.Rejected ?? [], StringComparer.Ordinal);

    private EmbeddedReasoningEntry? Entry(EmbeddedModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        lock (_lock)
        {
            // A refused first read stays empty here, not asked again by the icon's next frame: the next load or removal reads again.
            return (_models ??= Read() ?? []).GetValueOrDefault(KeyOf(model));
        }
    }

    /// <summary>Whether the file and what is held in memory may differ, so the next change goes to the file even when it says nothing new.</summary>
    private bool Behind
    {
        get
        {
            lock (_lock)
            {
                return _refused || _held.Count > 0;
            }
        }
    }

    /// <summary>The file's models, none for no file or broken JSON, or null when it is there and can't be read.</summary>
    private Dictionary<string, EmbeddedReasoningEntry>? Read()
    {
        var models = new Dictionary<string, EmbeddedReasoningEntry>(StringComparer.Ordinal);
        try
        {
            _refused = false;
            if (Files.ContendedFile.ReadText(_path, _lock) is { } text && JsonSerializer.Deserialize(text, EmbeddedReasoningJsonContext.Default.EmbeddedReasoningFile) is { } file)
            {
                foreach (var (key, entry) in file.Models ?? [])
                {
                    if (key is { Length: > 0 } && entry is not null)
                    {
                        models[key] = new EmbeddedReasoningEntry
                        {
                            Levels = entry.Levels?.Where(w => w is not null).ToList(),   // a hand-edited null
                            Rejected = entry.Rejected?.Where(w => w is not null).ToList(),
                            Thinking = entry.Thinking,
                        };
                    }
                }
            }
        }
        catch (Exception e) when (e is JsonException or NotSupportedException)
        {
            DiagnosticLog.Warn(Category, $"{_path} could not be read, so each model's reasoning levels are learned again at its next load: {e.Message}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Warn(Category, $"{_path} could not be opened, so it is left as it is and read again at the next load: {e.Message}");
            _refused = true;
            return null;
        }

        return models;
    }

    private void Change(Func<Dictionary<string, EmbeddedReasoningEntry>, bool> change)
    {
        lock (_lock)
        {
            if (Read() is not { } models)
            {
                _models ??= [];
                change(_models);
                _held.Add(change);
                return;
            }

            bool changed = false;
            foreach (var held in _held)
            {
                changed |= held(models);
            }

            changed |= change(models);
            _models = models;
            if (!changed)
            {
                _held.Clear();
                return;
            }

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                var file = new EmbeddedReasoningFile { Models = new SortedDictionary<string, EmbeddedReasoningEntry>(models, StringComparer.Ordinal).ToDictionary(StringComparer.Ordinal) };
                Files.WorkingDirectory.WriteAtomically(_path, new UTF8Encoding(false).GetBytes(JsonSerializer.Serialize(file, EmbeddedReasoningJsonContext.Default.EmbeddedReasoningFile)));
                _held.Clear();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                DiagnosticLog.Warn(Category, $"{_path} could not be saved: {e.Message}");
                _held.Add(change);
            }
        }
    }
}

/// <summary>What a started embedded server's one <c>/props</c> read said (2026-12-25): its context, and its template's reasoning levels.</summary>
public sealed record EmbeddedPropsFacts(long? Context, TemplateEfforts? Template);

/// <summary>One model's facts; no levels at all when its server listed none it could read.</summary>
public sealed class EmbeddedReasoningEntry
{
    public List<string>? Levels { get; set; }

    public List<string>? Rejected { get; set; }

    /// <summary><see cref="TemplateThinking"/>'s name, lower case.</summary>
    public string? Thinking { get; set; }
}

/// <summary><c>reasoning.json</c> as written.</summary>
public sealed class EmbeddedReasoningFile
{
    public Dictionary<string, EmbeddedReasoningEntry>? Models { get; set; }
}

/// <summary>The source-generated context for <c>reasoning.json</c> (2026-12-25). Reflection serialization is off.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    WriteIndented = true)]
[JsonSerializable(typeof(EmbeddedReasoningFile))]
public sealed partial class EmbeddedReasoningJsonContext : JsonSerializerContext;

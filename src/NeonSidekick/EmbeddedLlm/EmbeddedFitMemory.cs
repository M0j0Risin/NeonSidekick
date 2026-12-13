using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using NeonSidekick.Diagnostics;
using NeonSidekick.Settings;

namespace NeonSidekick.EmbeddedLlm;

/// <summary>
/// What a model's starts measured, per setup (2026-12-11, the user's picks; plan Items #3 and #7): the <c>fit</c> budget that loaded clean
/// (<see cref="EmbeddedVramBudget.Fit"/>, so the next start goes straight there) and the context llama.cpp gave it with the KV precision used
/// (<c>/props</c>' <c>n_ctx</c>, so rows show <c>381k</c> where they would guess <c>~354k</c>). One file per profile,
/// <c>&lt;profile&gt;/configs/embedded-fit.json</c> (<see cref="PathFor"/>): this machine's GPU measurements, so the settings zip leaves it out.
/// Best effort both ways: a missing or unreadable file is nothing saved (logged), a failed save a warning. Picking <c>fit</c> again forgets everything
/// (a fresh measure, the way back from a budget saved low while another program held VRAM); removing a model drops its entries.
/// </summary>
public sealed class EmbeddedFitMemory
{
    /// <summary>The file's name in the profile's <c>configs</c>. Pinned.</summary>
    public const string FileName = "embedded-fit.json";

    private const string Category = "Embedded";

    private readonly string _path;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, int> _budgets;
    private readonly Dictionary<string, EmbeddedFitContextEntry> _contexts;

    private EmbeddedFitMemory(string path, Dictionary<string, int> budgets, Dictionary<string, EmbeddedFitContextEntry> contexts)
    {
        _path = path;
        _budgets = budgets;
        _contexts = contexts;
    }

    /// <summary><c>&lt;profile&gt;/configs/embedded-fit.json</c>.</summary>
    public static string PathFor(string profileDirectory) => Profiles.ConfigPath(profileDirectory, FileName);

    /// <summary>The memory of the profile in <paramref name="profileDirectory"/>: empty when there is no file or it does not read.</summary>
    public static EmbeddedFitMemory Load(string profileDirectory)
    {
        ArgumentNullException.ThrowIfNull(profileDirectory);
        string path = PathFor(profileDirectory);
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize(File.ReadAllText(path), EmbeddedFitJsonContext.Default.EmbeddedFitFile) is { } file)
            {
                var budgets = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (var (key, value) in file.Budgets ?? [])
                {
                    if (key is { Length: > 0 } && value is >= EmbeddedVramBudget.Min and <= EmbeddedVramBudget.FitStart)
                    {
                        budgets[key] = value;
                    }
                }

                var contexts = new Dictionary<string, EmbeddedFitContextEntry>(StringComparer.Ordinal);
                foreach (var (key, value) in file.Contexts ?? [])
                {
                    if (key is { Length: > 0 } && value is { Context: > 0 })
                    {
                        contexts[key] = value;
                    }
                }

                return new EmbeddedFitMemory(path, budgets, contexts);
            }
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            DiagnosticLog.Warn(Category, $"{path} could not be read, so no measured budgets or contexts are used: {e.Message}");
        }

        return new EmbeddedFitMemory(path, new(StringComparer.Ordinal), new(StringComparer.Ordinal));
    }

    /// <summary>The saved <c>fit</c> budget for <paramref name="setup"/>: null when none, or when it is outside this GPU's floor to <see cref="EmbeddedVramBudget.FitStart"/>.</summary>
    public int? Budget(EmbeddedFitSetup setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        lock (_lock)
        {
            return _budgets.TryGetValue(setup.Key, out int percent) && percent >= EmbeddedVramBudget.FitFloor(setup.GpuMiB << 20) && percent <= EmbeddedVramBudget.FitStart
                ? percent
                : null;
        }
    }

    /// <summary>A clean <c>fit</c> load's budget, saved for <paramref name="setup"/>.</summary>
    public void SaveBudget(EmbeddedFitSetup setup, int percent)
    {
        ArgumentNullException.ThrowIfNull(setup);
        lock (_lock)
        {
            if (_budgets.TryGetValue(setup.Key, out int had) && had == percent)
            {
                return;
            }

            _budgets[setup.Key] = percent;
            SaveLocked();
        }
    }

    /// <summary>The context a load under <paramref name="setup"/> at <paramref name="budgetSetting"/> (resolved to <paramref name="percent"/>) got, or null.</summary>
    public EmbeddedFitContextEntry? Context(EmbeddedFitSetup setup, int budgetSetting, int percent)
    {
        ArgumentNullException.ThrowIfNull(setup);
        lock (_lock)
        {
            return _contexts.TryGetValue(setup.ContextKey(budgetSetting, percent), out var entry) ? entry : null;
        }
    }

    /// <summary>A clean load's context and KV precision, saved for its setup.</summary>
    public void SaveContext(EmbeddedFitSetup setup, int budgetSetting, int percent, long context, KvPrecision? kv)
    {
        ArgumentNullException.ThrowIfNull(setup);
        if (context <= 0)
        {
            return;
        }

        var entry = new EmbeddedFitContextEntry { Context = context, Kv = kv is { } precision ? EmbeddedKvCache.Word(precision) : null };
        lock (_lock)
        {
            string key = setup.ContextKey(budgetSetting, percent);
            if (_contexts.TryGetValue(key, out var had) && had.Context == entry.Context && had.Kv == entry.Kv)
            {
                return;
            }

            _contexts[key] = entry;
            SaveLocked();
        }
    }

    /// <summary>Everything forgotten: picking <c>fit</c> again (2026-12-11), for a fresh measure.</summary>
    public void ForgetAll()
    {
        lock (_lock)
        {
            if (_budgets.Count == 0 && _contexts.Count == 0)
            {
                return;
            }

            _budgets.Clear();
            _contexts.Clear();
            SaveLocked();
        }
    }

    /// <summary>A removed model's entries dropped.</summary>
    public void Forget(string modelId)
    {
        ArgumentNullException.ThrowIfNull(modelId);
        string prefix = EmbeddedFitSetup.IdPart(modelId) + "|";
        lock (_lock)
        {
            int removed = _budgets.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList().Count(_budgets.Remove)
                + _contexts.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList().Count(_contexts.Remove);
            if (removed > 0)
            {
                SaveLocked();
            }
        }
    }

    private void SaveLocked()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var file = new EmbeddedFitFile
            {
                Budgets = new SortedDictionary<string, int>(_budgets, StringComparer.Ordinal).ToDictionary(StringComparer.Ordinal),
                Contexts = new SortedDictionary<string, EmbeddedFitContextEntry>(_contexts, StringComparer.Ordinal).ToDictionary(StringComparer.Ordinal),
            };
            string json = JsonSerializer.Serialize(file, EmbeddedFitJsonContext.Default.EmbeddedFitFile);
            Files.WorkingDirectory.WriteAtomically(_path, new System.Text.UTF8Encoding(false).GetBytes(json));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Warn(Category, $"{_path} could not be saved: {e.Message}");
        }
    }
}

/// <summary>
/// Everything a start's measure depends on (2026-12-11, plan Item #3): the model, the GPU's total, the backend, KV cache, context length, fit target,
/// vision and drafter. A change to any is a fresh measure. <see cref="ContextKey"/> adds the budget as set and as resolved (Item #7).
/// <para>Vision and drafter name their files since 2026-12-11 (the per-build choice, <see cref="EmbeddedBuildChoices"/>): the first 16 hex of the
/// projector's and the drafter's SHA-256, <see cref="Head"/> for the weights' own head, <see cref="Off"/> for none or switched off, so an F16-to-F32
/// projector or a Q8_0-to-Q4_0 drafter is a fresh measure too, not a fit measured with the other file.</para>
/// <para>The weights name theirs too since 2026-12-13 (review #23): an Outdated model reinstalled at a new commit, or a hand-edited re-pin, is a fresh
/// measure, never the old weights' budget, which only ever goes down. Right after the id, so <see cref="EmbeddedFitMemory.Forget"/>'s
/// <c>id|</c> prefix still finds it; the keys written before it are left behind (the file is from 2026-12-11).</para>
/// </summary>
public sealed record EmbeddedFitSetup(string ModelId, string Weights, long GpuMiB, LlamaBackend Backend, string KvCache, int ContextSize, int FitContext, string Vision, string Drafter)
{
    /// <summary>Vision or drafter not in the load.</summary>
    public const string Off = "off";

    /// <summary>The drafter is the weights' own MTP head (no drafter file).</summary>
    public const string Head = "head";

    /// <summary>A shared file's part of a key: the first 16 hex of its SHA-256, lower case.</summary>
    internal static string FilePart(EmbeddedFile file) => file.Sha256.Length >= 16 ? file.Sha256[..16].ToLowerInvariant() : file.Sha256.ToLowerInvariant();

    /// <summary>The setup of <paramref name="model"/> under <paramref name="effective"/> on <paramref name="backend"/> with a GPU of <paramref name="totalBytes"/>.</summary>
    public static EmbeddedFitSetup Of(EmbeddedModel model, AppSettingsData effective, LlamaBackend backend, long? totalBytes)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(effective);
        return new EmbeddedFitSetup(
            model.Id,
            FilePart(model.Model),   // the first part's hash for split weights
            totalBytes is > 0 and var total ? total >> 20 : 0,
            backend,
            EmbeddedKvCache.Effective(effective.EmbeddedKvCache),
            EmbeddedContextSize.Effective(effective.EmbeddedContextSize),
            EmbeddedFitContext.Effective(effective.EmbeddedFitContext),
            effective.EmbeddedVision && model.Mmproj is { } mmproj ? FilePart(mmproj) : Off,
            !effective.EmbeddedDrafter ? Off : model.Drafter is { } drafter ? FilePart(drafter) : model.MtpHead ? Head : Off);
    }

    /// <summary>The model's part of a key: its id, lower case.</summary>
    internal static string IdPart(string modelId) => modelId.ToLowerInvariant();

    /// <summary>The budget's key.</summary>
    public string Key => string.Create(CultureInfo.InvariantCulture,
        $"{IdPart(ModelId)}|w {Weights}|{GpuMiB}|{LlamaRelease.Name(Backend)}|kv {KvCache}|ctx {ContextSize}|fit {FitContext}|vision {Vision}|drafter {Drafter}");

    /// <summary>The context's key: <see cref="Key"/> and the budget as set and as it resolved.</summary>
    public string ContextKey(int budgetSetting, int percent) => string.Create(CultureInfo.InvariantCulture,
        $"{Key}|budget {EmbeddedVramBudget.Word(budgetSetting)}|at {percent}");
}

/// <summary>A load's measured context and the KV precision it ran at (<see cref="EmbeddedKvCache.Word"/>).</summary>
public sealed class EmbeddedFitContextEntry
{
    public long Context { get; set; }

    public string? Kv { get; set; }
}

/// <summary><c>&lt;profile&gt;/configs/embedded-fit.json</c> as written.</summary>
public sealed class EmbeddedFitFile
{
    public Dictionary<string, int>? Budgets { get; set; }

    public Dictionary<string, EmbeddedFitContextEntry>? Contexts { get; set; }
}

/// <summary>The source-generated context for <c>embedded-fit.json</c> (2026-12-11). Reflection serialization is off.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    WriteIndented = true)]
[JsonSerializable(typeof(EmbeddedFitFile))]
public sealed partial class EmbeddedFitJsonContext : JsonSerializerContext;

using System.Globalization;
using NeonSidekick.Speech;

namespace NeonSidekick.EmbeddedLlm;

/// <summary>
/// The embedded model's words (2026-09-29): spinner labels, <c>/server</c> row details, the settings rows' values,
/// notices and errors. Pure statics so the tests can pin them; invariant culture.
/// </summary>
public static class EmbeddedLlmText
{
    /// <summary>How the <c>LLM URL</c> row shows the sentinel (<see cref="EmbeddedEndpoint.BaseUrl"/>).</summary>
    public const string UrlDisplay = "embedded (llama.cpp)";

    /// <summary>The one row of a model list whose filters pass nothing (later on 2026-09-29). Pinned.</summary>
    public const string NoFilterMatch = "no model matches the filter";

    /// <summary>
    /// The refusal when no catalog model is installed and none was named, and <c>/server embedded</c>'s when it has no row to
    /// list (2026-09-29: <c>/server</c> lists the installed models alone since then, the user's ask; "pick one in /server to
    /// download it" until then).
    /// </summary>
    public const string NoneInstalled = "no embedded model is installed; install one in /settings › Local › Embedded › Embedded models";

    /// <summary>The note after a cancelled download: what is on disk stays.</summary>
    public const string PausedNotice = "download paused; pick the model again to resume where it stopped";

    /// <summary>A model list's detail: how many embedded models are installed (2026-11-23, review #38).</summary>
    public static string InstalledCount(int count) =>
        count == 1 ? "1 embedded model" : $"{count.ToString(CultureInfo.InvariantCulture)} embedded models";

    /// <summary>A server asked for its models that didn't answer (2026-11-23, review #38).</summary>
    public static string DidNotAnswer(Uri server, string detail) => $"{server} did not answer ({detail})";

    /// <summary>The refusal when the embedded model is asked for while <c>Embedded servers enabled</c> is off (2026-09-29).</summary>
    public const string SwitchedOffError = "the embedded LLM is off; set Embedded servers enabled to on in /settings › Local › Embedded to use it";

    /// <summary>The log line when the saved LLM URL names the embedded model but its switch is off: the URL is read as blank.</summary>
    public const string SwitchedOffWarning = "The LLM URL names the embedded model, which is switched off (Embedded servers enabled); looking for a server instead.";

    /// <summary>The refusal when an image is sent to an embedded model running without its vision projector.</summary>
    public const string NoVisionError = "the embedded model is running without its vision projector; turn Embedded vision on in /settings › Local › Embedded to send images";

    /// <summary>
    /// A model's row detail in <c>/server</c> and the catalog: <see cref="RowDetail"/> over its size when installed, else over
    /// <paramref name="download"/>, what an install would still fetch (2026-10-06: less than the whole when another build
    /// brought its shared projector and drafter); the whole model when not given.
    /// </summary>
    public static string ModelDetail(EmbeddedModel model, EmbeddedModelState state, long? download = null) =>
        RowDetail(state, state.IsInstalled ? EmbeddedModelCatalog.TotalBytes(model) : download ?? EmbeddedModelCatalog.TotalBytes(model));

    /// <summary>
    /// <c>/server</c>'s embedded row's detail: the size alone, <c>20.6 GB</c> (2026-12-06, the user's ask: the list holds installed models
    /// alone, so <c>installed · </c> said nothing). The catalog keeps <see cref="ModelDetail"/>'s state. Pinned.
    /// </summary>
    public static string InstalledDetail(EmbeddedModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return ModelStore.SizeLabel(EmbeddedModelCatalog.TotalBytes(model));
    }

    /// <summary>
    /// The drafter column's mark (2026-09-29, the user's ask): the right-most column of the catalog and of <c>/server</c>'s
    /// embedded rows shows it for a model that can draft for itself (<see cref="EmbeddedModel.HasMtp"/> — a drafter file or
    /// the head in its weights), whatever <c>Embedded drafter</c> says; a model without one leaves the column blank. Two cells.
    /// </summary>
    public const string DrafterGlyph = "⚡";

    /// <summary>The vision column's mark (2026-09-29, the user's ask): a model that reads images (<see cref="EmbeddedModel.Vision"/>), whatever <c>Embedded vision</c> says. Two cells.</summary>
    public const string VisionGlyph = "👁️";

    /// <summary>The tools column's mark (2026-09-29, the user's ask): a model that calls tools (<see cref="EmbeddedModel.ToolCalls"/>); the toolbar's /tools glyph. Two cells.</summary>
    public const string ToolsGlyph = "🛠️";

    /// <summary>
    /// The uncensored column's mark for an uncensored build (later on 2026-09-29, the user's pick; <see cref="EmbeddedModel.Uncensored"/>):
    /// the broken chain, a ZWJ sequence Windows Terminal draws as one glyph in two cells (<see cref="UI.TextCells"/> counts it so). Every
    /// uncensored build since 2026-10-14 (the user's ask): HauhauCS's "Aggressive" ones wore the crossed swords after it (<c>⛓️‍💥⚔️</c>, from
    /// 2026-10-02; <c>💢</c> from later on 2026-09-29), retired with the kind that told them apart.
    /// </summary>
    public const string UncensoredGlyph = "⛓️‍💥";

    /// <summary>
    /// The capability columns that follow <paramref name="detail"/> (the drafter's, 2026-09-29; vision's and tools' later
    /// that day, the user's ask; the uncensored one later still): the padding to <paramref name="detailWidth"/> cells, then a
    /// slot each for <see cref="DrafterGlyph"/>, <see cref="VisionGlyph"/>, <see cref="ToolsGlyph"/> and
    /// <see cref="UncensoredGlyph"/> — two blanks and the glyph, or four blanks, so each mark
    /// keeps its column down the list — with the trailing blanks cut; empty for a row that is no embedded model (a scanned
    /// server's) or one that has none of them.
    /// </summary>
    /// <remarks>
    /// <paramref name="fit"/> (2026-11-16, plan lucid-roaming-lantern #43): the fit mark's slot first, padded to two cells by
    /// <see cref="UI.TextCells.Width"/> (the ✗ it began with took one; every mark is two cells since 🚫, 2026-11-20), so each row's
    /// marks keep their columns; null leaves the row as it was.
    /// </remarks>
    /// <para><paramref name="context"/> (2026-12-06, the user's ask: <c>/server</c>'s rows say the context each would get) is a cell of
    /// <paramref name="contextWidth"/> cells, two blanks before it, between the detail's padding and the fit slot; a width of 0 draws none.</para>
    public static string CapabilityColumns(EmbeddedModel? model, string detail, int detailWidth, FitMark? fit = null, string? context = null, int contextWidth = 0)
    {
        if (model is null)
        {
            return "";
        }

        string cell = contextWidth > 0 ? "  " + UI.TextCells.Cell(context ?? "", contextWidth) : "";
        string slots = (cell + (fit is { } mark ? "  " + Two(FitGlyph(mark)) : "")
            + CapabilitySlots(model.HasMtp, model.Vision, model.ToolCalls, model.Uncensored)).TrimEnd(' ');
        return slots.Length == 0 ? "" : new string(' ', Math.Max(0, detailWidth - UI.TextCells.Width(detail ?? ""))) + slots;
    }

    /// <summary>
    /// The four capability slots, each two spaces and a two-cell mark (or blanks), in <see cref="CapabilityColumns"/>' order. Public for
    /// <c>/hf</c>'s rows (2026-12-05), which pass <paramref name="tools"/> null when a repo has no chat template to read: a <c>?</c>
    /// (<see cref="ToolsUnknownGlyph"/>) in the tools column. Untrimmed, so a caller's later columns keep their place.
    /// </summary>
    public static string CapabilitySlots(bool drafter, bool vision, bool? tools, bool uncensored) =>
        Slot(drafter, DrafterGlyph) + Slot(vision, VisionGlyph)
        + (tools is null ? "  " + Two(ToolsUnknownGlyph) : Slot(tools.Value, ToolsGlyph))
        + Slot(uncensored, UncensoredGlyph);

    /// <summary>The tools column's mark for a repo whose chat template couldn't be read (<c>/hf</c>, 2026-12-05). Plain: the slots are plain text.</summary>
    public const string ToolsUnknownGlyph = "?";

    private static string Slot(bool on, string glyph) => "  " + (on ? glyph : "  ");

    private static string Two(string glyph) => glyph + new string(' ', Math.Max(0, 2 - UI.TextCells.Width(glyph)));

    /// <summary>
    /// The idle unload's dim line, at the PC and on the page (2026-11-16, plan lucid-roaming-lantern #44): <c>🦙 Unloaded Gemma 4 26B after
    /// 20 min idle; the next message loads it again</c> when the main model is kept for a reload (<paramref name="reloads"/>); for a model
    /// parked behind another server <c>🦙 Unloaded Gemma 4 26B, parked behind LM Studio, after 20 min idle</c>, which waits for <c>/server</c>;
    /// and with neither, the bare <c>🦙 Unloaded Gemma 4 26B after 20 min idle</c> (2026-11-16, the review's #59 and #133: a parked model
    /// with no server in front of it promised a reload nothing kept, and "or command" overpromised). Pinned.
    /// </summary>
    public static string IdleUnloadedNotice(EmbeddedModel model, TimeSpan idle, string? parkedBehind, bool reloads)
    {
        ArgumentNullException.ThrowIfNull(model);
        string minutes = string.Create(CultureInfo.InvariantCulture, $"{idle.TotalMinutes:0} min idle");
        return parkedBehind is not null
            ? $"🦙 Unloaded {model.Display}, parked behind {parkedBehind}, after {minutes}"
            : reloads
                ? $"🦙 Unloaded {model.Display} after {minutes}; the next message loads it again"
                : $"🦙 Unloaded {model.Display} after {minutes}";
    }

    /// <summary>
    /// An extra server's idle unload (2026-12-05, feature idea #27): <c>🦙 Unloaded Qwen3 8B, an extra server, after 20 min idle; the next call
    /// that needs it loads it again</c>, a bot's or an advisor's. <paramref name="display"/> is the catalog's name, else the id. Pinned.
    /// </summary>
    public static string IdleUnloadedExtraNotice(string display, TimeSpan idle) =>
        string.Create(CultureInfo.InvariantCulture, $"🦙 Unloaded {display}, an extra server, after {idle.TotalMinutes:0} min idle; the next call that needs it loads it again");

    /// <summary>An extra server's idle unload in the log (2026-12-05). Pinned.</summary>
    public static string IdleUnloadedExtraLogLine(string modelId, TimeSpan idle) =>
        string.Create(CultureInfo.InvariantCulture, $"Unloaded the extra {modelId} after {idle.TotalMinutes:0} min idle.");

    /// <summary>The idle unload's log line for the main model (2026-11-16, review #16: formatted invariant).</summary>
    public static string IdleUnloadedLogLine(string modelId, TimeSpan idle) =>
        string.Create(CultureInfo.InvariantCulture, $"Unloaded {modelId} after {idle.TotalMinutes:0} min idle.");

    /// <summary>The idle unload's log line for a model parked behind <paramref name="behind"/> (null: no server in front of it).</summary>
    public static string IdleUnloadedParkedLogLine(string modelId, string? behind, TimeSpan idle) =>
        string.Create(CultureInfo.InvariantCulture, $"Unloaded {modelId}, parked behind {behind ?? "no server"}, after {idle.TotalMinutes:0} min idle.");

    /// <summary>
    /// The fit marks (2026-11-16, #43): ✅ fits, ⚠️ small context only, 🚫 won't fit (✗ until 2026-11-20, the user's ask: the one
    /// mark with no emoji form), 🐢 partly on the CPU. Pinned.
    /// </summary>
    public static string FitGlyph(FitMark mark) => mark switch
    {
        FitMark.Fits => "✅",
        FitMark.SmallContext => "⚠️",
        FitMark.WontFit => "🚫",
        _ => "🐢",
    };

    /// <summary>
    /// The fit marks' legend, the first line over marked rows (2026-11-20, the user's ask and layout: the legend was one sentence with the
    /// estimate's note until then, wrapping mid-phrase; the note itself went on 2026-12-02, the user's ask), built from <see cref="FitGlyph"/>
    /// so the marks and their legend can't drift. Pinned.
    /// </summary>
    public static string FitMarksLegend => FitMarksLegendFor(partlyCpu: true);

    /// <summary>
    /// <see cref="FitMarksLegend"/>, with <c>🐢 partly on the CPU</c> only when <paramref name="partlyCpu"/> (2026-12-06, the user's ask:
    /// <c>/server</c> under <c>Embedded VRAM only</c>, where no row can be 🐢, doesn't explain a mark that can't show;
    /// <see cref="EmbeddedFit.CanBePartlyCpu"/>). Pinned.
    /// </summary>
    public static string FitMarksLegendFor(bool partlyCpu) =>
        FitGlyph(FitMark.Fits) + " fits · " + FitGlyph(FitMark.SmallContext) + " small context only · " + FitGlyph(FitMark.WontFit) + " won't fit"
        + (partlyCpu ? " · " + FitGlyph(FitMark.PartlyCpu) + " partly on the CPU" : "");

    /// <summary>
    /// The capability columns' legend, the line under <see cref="FitMarksLegend"/> (2026-11-20, the user's ask: the columns had none),
    /// built from the columns' own glyphs. Shown over every embedded list, marked or not. Pinned.
    /// </summary>
    public static string CapabilityLegend => CapabilityLegendFor(uncensored: true);

    /// <summary>
    /// <see cref="CapabilityLegend"/>, with <c>⛓️‍💥 uncensored</c> only when <paramref name="uncensored"/> (2026-12-06, the user's ask:
    /// <c>/server</c>'s lit <c>⛓️‍💥 uncensored</c> button says what the mark means, the only time its rows show). Pinned.
    /// </summary>
    public static string CapabilityLegendFor(bool uncensored) =>
        DrafterGlyph + " drafter · " + VisionGlyph + " vision · " + ToolsGlyph + " tools" + (uncensored ? " · " + UncensoredGlyph + " uncensored" : "");

    /// <summary>The catalog's caption when no mark is given, saying why (2026-11-16, #43). Pinned.</summary>
    public static string FitNoneCaption(FitNone why) => why switch
    {
        FitNone.Cpu => "No fit marks: the CPU backend runs every model, slower.",
        FitNone.VramOnlyOnCpu => "No fit marks: " + VramOnlyOnCpu + ".",
        FitNone.NoRead => "No fit marks: no GPU memory was read.",
        _ => "No fit marks: Embedded GPU layers is a count; auto, or VRAM only on, marks each model.",
    };

    /// <summary>
    /// What an install costs to download: the model's files not yet on disk (<paramref name="download"/>, the whole model when
    /// not given), plus the llama.cpp runtime when that is missing too.
    /// </summary>
    public static string InstallCost(EmbeddedModel model, long runtimeBytes, long? download = null)
    {
        string files = ModelStore.SizeLabel(download ?? EmbeddedModelCatalog.TotalBytes(model));
        return runtimeBytes > 0 ? $"download {files} + llama.cpp runtime {ModelStore.SizeLabel(runtimeBytes)}" : $"download {files}";
    }

    /// <summary>The question before a download nobody picked in <c>/server</c> (the saved model is missing at connect).</summary>
    public static string InstallQuestion(EmbeddedModel model, long runtimeBytes, long? download = null) => $"{model.Display} is not installed. Install it now ({InstallCost(model, runtimeBytes, download)})?";

    /// <summary>The llama.cpp runtime's display name: <c>llama.cpp b12262 (cuda)</c>.</summary>
    public static string RuntimeDisplay(LlamaBackend backend) => $"llama.cpp {LlamaRelease.Tag} ({LlamaRelease.Name(backend)})";

    public static string VerifyingLabel(string display) => $"verifying {display}…";

    public static string UnpackingLabel(string display) => $"unpacking {display}…";

    /// <summary>The spinner while <c>llama-server</c> starts: <c>🦙 starting Gemma 4 12B</c> (2026-09-29, the user's wording; was <c>starting … on llama.cpp…</c>).</summary>
    public static string StartingLabel(EmbeddedModel model) => $"🦙 starting {model.Display}";

    // ── Embedded KV cache and Embedded fit target (2026-12-02) ──────────────────────────

    /// <summary>The start's phase while <c>llama-fit-params</c> picks the cache. Pinned.</summary>
    public const string FittingCacheLabel = "🦙 fitting the cache…";

    /// <summary>The warning when the runtime folder has no <c>llama-fit-params</c>. Pinned.</summary>
    public const string FitToolMissing = "Embedded KV cache fit: llama-fit-params isn't in the runtime folder, so the cache is 16-bit.";

    /// <summary>
    /// The pick's log line: <c>Embedded KV cache fit: 16-bit 73,472, 8-bit 138,240 → 8-bit (context target 128k)</c>, or for a set length
    /// <c>… 16-bit doesn't, 8-bit holds it → 8-bit (context length 200,000)</c>. Pinned.
    /// </summary>
    public static string FitPickLine(KvPrecision pick, IReadOnlyList<string> tried, int target, bool set) =>
        "Embedded KV cache fit: " + string.Join(", ", tried) + " → " + EmbeddedKvCache.Word(pick) + " (" + TargetWords(target, set) + ")";

    /// <summary>The warning when no precision passed: the cache stays 16-bit. Pinned.</summary>
    public static string FitPickNone(IReadOnlyList<string> tried, int target, bool set) =>
        "Embedded KV cache fit: " + string.Join(", ", tried) + "; none reached the " + TargetWords(target, set) + ", so the cache is 16-bit.";

    private static string TargetWords(int target, bool set) =>
        set ? "context length " + target.ToString("N0", CultureInfo.InvariantCulture) : "context target " + EmbeddedFitContext.Label(target);

    // The KV cache row's reasons (2026-12-02, the user's ask: fit's pick shown as Embedded backend's row shows auto's): what the running server's
    // pick was made on. Pinned.

    /// <summary><c>141,568 tokens, reaches 128k</c>.</summary>
    public static string KvWhyReaches(int context, int target) => Tokens(context) + " tokens, reaches " + EmbeddedFitContext.Label(target);

    /// <summary><c>the most it holds, 110,000 of 128k</c>: no precision reached the target.</summary>
    public static string KvWhyMost(int context, int target) => "the most it holds, " + Tokens(context) + " of " + EmbeddedFitContext.Label(target);

    /// <summary><c>the model's whole window, 32,768 tokens</c>: less precision held no more.</summary>
    public static string KvWhyWindow(int context) => "the model's whole window, " + Tokens(context) + " tokens";

    /// <summary><c>holds the set 200,000 tokens</c>: <i>Embedded context length</i> is the target.</summary>
    public static string KvWhyHolds(int length) => "holds the set " + Tokens(length) + " tokens";

    /// <summary><c>none holds the set 200,000 tokens</c>.</summary>
    public static string KvWhyNoneHolds(int length) => "none holds the set " + Tokens(length) + " tokens";

    /// <summary><c>none reaches 128k</c>: every check failed.</summary>
    public static string KvWhyNoneReaches(int target) => "none reaches " + EmbeddedFitContext.Label(target);

    /// <summary>The runtime folder has no <c>llama-fit-params</c>.</summary>
    public const string KvWhyMissing = "llama-fit-params is missing";

    /// <summary>The CPU backend: there is no GPU to fit.</summary>
    public const string KvWhyCpu = "the CPU backend";

    /// <summary>No server runs with a <c>fit</c> pick yet.</summary>
    public const string KvWhyNextStart = "chosen at the next start";

    /// <summary>
    /// The KV cache setting as saved (2026-12-02, the fit target merged into the row later that day, the user's call): <c>fit 128k</c> with its target,
    /// else the fixed precision. Pinned.
    /// </summary>
    public static string KvSettingValue(string setting, int fitContext) =>
        EmbeddedKvCache.Fixed(setting) is not null ? EmbeddedKvCache.Effective(setting) : EmbeddedKvCache.Fit + " " + EmbeddedFitContext.Label(EmbeddedFitContext.Effective(fitContext));

    /// <summary>A <c>fit</c> picker row's hint: <c>the most precise cache that holds 128k</c>. Pinned.</summary>
    public static string KvFitDescribe(int target) => "the most precise cache that holds " + EmbeddedFitContext.Label(target);

    /// <summary>
    /// The KV cache row's value (2026-12-02): a fixed value as saved; <c>fit 128k</c> with the running server's pick and why, <c>fit 128k (8-bit:
    /// 141,568 tokens, reaches 128k)</c>, or <c>(chosen at the next start)</c> with no server started by a <c>fit</c> pick. With
    /// <paramref name="lengthSet"/> (<i>Embedded context length</i> set, the length being the target) the target is left out: <c>fit (8-bit: holds
    /// the set 65,536 tokens)</c>. Pinned.
    /// </summary>
    public static string KvRowValue(string setting, int fitContext, bool lengthSet, KvChoice? running)
    {
        if (EmbeddedKvCache.Fixed(setting) is not null)
        {
            return EmbeddedKvCache.Effective(setting);
        }

        string head = lengthSet ? EmbeddedKvCache.Fit : KvSettingValue(setting, fitContext);
        return running is { Why: { } why } choice ? head + " (" + EmbeddedKvCache.Word(choice.Precision) + ": " + why + ")" : head + " (" + KvWhyNextStart + ")";
    }

    private static string Tokens(int value) => value.ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>A quantized cache refused for want of flash attention: which setting to change. Pinned.</summary>
    public static string KvNeedsFlashAttention(string word) =>
        $"Embedded KV cache {word} needs flash attention, which this backend doesn't offer; set it to 16-bit or fit";

    /// <summary>
    /// <i>Embedded GPU layers</i>' dim mark while <i>Embedded VRAM only</i> is on and the row is a set count, which VRAM only's <c>all</c>
    /// overrides (2026-12-04, the user's pick; the "unused:" note of 2026-12-02 went, the footer's brief says it). Pinned.
    /// </summary>
    public const string VramOnlyEnabledNote = "(VRAM only enabled)";

    /// <summary>
    /// A layer count as the GPU layers and CPU layers rows show it (2026-12-04, the user's ask): <c>53 of 65</c>, from the running main
    /// model's load line.
    /// </summary>
    public static string LayersOf(int layers, int total) =>
        layers.ToString(CultureInfo.InvariantCulture) + " of " + total.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// <i>Embedded GPU layers</i>' dim note after its value (2026-12-04): the running main model's layers on the GPU (<c>53 of 65</c>), with
    /// <see cref="VramOnlyEnabledNote"/> after it when VRAM only overrides a set count (before a load, the mark alone); null when there is
    /// nothing to say.
    /// </summary>
    public static string? GpuLayersNote(string setting, bool vramOnly, LayerSplit? running)
    {
        string? count = running is { Total: > 0 } split ? LayersOf(split.OnGpu, split.Total) : null;
        bool overridden = vramOnly && EmbeddedGpuLayers.Effective(setting) != EmbeddedGpuLayers.Auto;   // as the launch reads it: " auto" and junk are auto (2026-12-05)
        return overridden ? (count is null ? VramOnlyEnabledNote : count + " " + VramOnlyEnabledNote) : count;
    }

    /// <summary><i>Embedded CPU layers</i>' shown value (2026-12-04): the running main model's layers in system memory (<c>12 of 65</c>), or empty.</summary>
    public static string CpuLayersValue(LayerSplit? running) =>
        running is { Total: > 0 } split ? LayersOf(split.OnCpu, split.Total) : "";

    /// <summary>The Debug note when a start's last load line did not come within its grace; the layer split stands as it is (2026-12-04).</summary>
    public static string LayerLineLate(TimeSpan waited) =>
        string.Create(CultureInfo.InvariantCulture, $"No \"model loaded\" line within {waited.TotalSeconds:0} s; the layer split stands as read.");


    /// <summary>The spinner while the started server loads the weights: <c>🦙 loading Gemma 4 12B</c> (same day, same call).</summary>
    public static string LoadingLabel(EmbeddedModel model) => $"🦙 loading {model.Display}";

    /// <summary>
    /// A <c>/server</c> row's detail (dim, after the model's name): installed, not yet, or part-way, the word padded to
    /// <see cref="StateWidth"/> so the <c>·</c> and the size line up down the list (2026-09-29, the user's ask:
    /// <c>download  · 6.9 GB</c> over <c>installed · 7.6 GB</c>); a partial download's share goes last, where its width
    /// moves nothing. The word was <c>paused</c> until 2026-10-09 (the user's call: a download that failed or was stopped
    /// was never paused).
    /// </summary>
    public static string RowDetail(EmbeddedModelState state, long bytes) => state.Kind switch
    {
        EmbeddedModelStateKind.Installed => Detail("installed", bytes),
        EmbeddedModelStateKind.Partial => Detail("partial", bytes) + string.Create(CultureInfo.InvariantCulture, $" · {state.Percent}%"),
        _ => Detail("download", bytes),
    };

    /// <summary>The state column's width: <c>installed</c>, the longest word.</summary>
    public const int StateWidth = 9;

    private static string Detail(string state, long bytes) => state.PadRight(StateWidth) + " · " + ModelStore.SizeLabel(bytes);

    /// <summary>The endpoint's source phrase once running: <c>embedded llama.cpp b12262 cuda on 127.0.0.1:53121</c>.</summary>
    public static string Source(EmbeddedServerInfo info) =>
        string.Create(CultureInfo.InvariantCulture, $"embedded llama.cpp {LlamaRelease.Tag} {LlamaRelease.Name(info.Backend)} on 127.0.0.1:{info.Port}");

    /// <summary>The <c>Embedded models</c> row's value: <c>2 of 4 installed (9.4 GB)</c>.</summary>
    public static string ModelsRowValue(int installed, int offered, long bytes) =>
        installed == 0
            ? string.Create(CultureInfo.InvariantCulture, $"none of {offered} installed")
            : string.Create(CultureInfo.InvariantCulture, $"{installed} of {offered} installed ({ModelStore.SizeLabel(bytes)})");

    /// <summary>The <c>Embedded backend</c> row's value: the setting and what it resolves to, <c>auto (cuda: NVIDIA driver 610.88)</c>.</summary>
    public static string BackendRowValue(string setting, BackendChoice choice) =>
        $"{setting} ({LlamaRelease.Name(choice.Backend)}: {choice.Reason})";

    /// <summary>The sweep's line for a server an app that is gone left running (2026-10-07, the Mac's <see cref="LlamaRecords"/>). Pinned.</summary>
    public static string LeftBehind(int serverPid, int ownerPid) =>
        string.Create(CultureInfo.InvariantCulture, $"Killing llama-server {serverPid}, left running by NeonSidekick {ownerPid}, which is gone.");

    public static string NotInstalled(EmbeddedModel model) => $"{model.Display} is not installed; install it in /settings › Local › Embedded › Embedded models";

    public static string UnknownModel(string id) => $"'{id}' is not an embedded model; /model lists the installed ones";

    public static string StartFailed(string detail) => $"the embedded model did not start: {detail}";

    public static string RuntimeFailed(string detail) => $"the llama.cpp runtime could not be installed: {detail}";

    public static string InstallFailed(EmbeddedModel model, string detail) => $"{model.Display} could not be installed: {detail}";

    /// <summary>
    /// The log line when a model's drafter could not be fetched at its start: it runs without drafting this time. Named for
    /// its kind (2026-09-30): MTP, or DFlash for Muse Glimmer's.
    /// </summary>
    public static string DrafterFailed(EmbeddedModel model, string detail)
    {
        string kind = DraftName(model.Draft);
        return $"{model.Display}'s {kind} drafter could not be downloaded, so it starts without {kind}" + Tail(detail);
    }

    /// <summary>What a kind of drafting is called: "MTP" or "DFlash".</summary>
    public static string DraftName(DraftKind draft) => draft == DraftKind.DFlash ? "DFlash" : "MTP";

    public static string Installed(EmbeddedModel model) => $"{model.Display} installed";

    public static string Removed(EmbeddedModel model) => $"{model.Display} removed";

    /// <summary>The question before a model goes, with what it frees (<paramref name="freed"/>; the whole model when not given).</summary>
    public static string RemoveQuestion(EmbeddedModel model, long? freed = null) => $"Remove {model.Display} ({ModelStore.SizeLabel(freed ?? EmbeddedModelCatalog.TotalBytes(model))})?";

    /// <summary>The question before a partly downloaded model's files go (2026-09-29, the user's ask). Pinned.</summary>
    public static string RemovePartialQuestion(EmbeddedModel model) => $"Remove the partial download of {model.Display}?";

    /// <summary>A start that ended before the server was ready: the exit code and llama.cpp's last lines.</summary>
    public static string ExitedEarly(int code, string tail) =>
        string.Create(CultureInfo.InvariantCulture, $"llama-server exited with code {code} before it was ready") + Tail(tail);

    /// <summary>
    /// The server stopped on its own while in use (2026-11-11, the review: "to it", true for a model kept behind another server too).
    /// <paramref name="restarts"/> (2026-11-16, plan lucid-roaming-lantern #44): only the screen restarts a crashed server at the next
    /// message (<see cref="ILlamaServerHost.RestartsAfterCrash"/>), so a headless run's line leaves that clause out. Pinned.
    /// </summary>
    public static string Exited(int code, string tail, bool restarts = true) =>
        string.Create(CultureInfo.InvariantCulture, $"llama-server stopped unexpectedly (code {code})") + (restarts ? "; the next message to it restarts it" : "") + Tail(tail);

    public static string StartTimeout(TimeSpan waited) =>
        string.Create(CultureInfo.InvariantCulture, $"llama-server was not ready after {waited.TotalSeconds:0} s");

    public static string CudaFallback(string detail) => $"CUDA did not start ({detail}); trying Vulkan";

    /// <summary>A start the kill switch (Ctrl+Alt+X, 2026-10-01) stopped mid-load: what the connect logs, at Info. Pinned.</summary>
    public static string KilledStart(EmbeddedModel model) => $"{model.Display} was unloaded (Ctrl+Alt+X) before it finished loading";

    /// <summary>
    /// The hint row after a first Ctrl+Alt+X with an embedded model to unload (later on 2026-10-01, the user's ask: two presses
    /// as a safeguard against a stray one); the next within the confirm window unloads it. <c>ExitHint</c>'s shape. Pinned.
    /// </summary>
    public const string KillArmedHint = "Press Ctrl+Alt+X again to unload the embedded model";

    /// <summary>The log line when a first Ctrl+Alt+X arms the kill switch. Pinned.</summary>
    public const string KillArmedLog = "Kill switch (Ctrl+Alt+X): armed; a second press within two seconds unloads the embedded model.";

    /// <summary>
    /// The screen's notice after the kill switch (Ctrl+Alt+X, 2026-10-01, the user's ask): the models it unloaded, by their
    /// display names (a botchat's extras too), and the way back. Pinned.
    /// </summary>
    public static string KilledNotice(IReadOnlyList<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        return $"Embedded model unloaded: {string.Join(", ", names)}. /server loads it again.";
    }

    /// <summary>
    /// The notice after the kill switch unloaded a model left loaded behind another server (2026-11-11, the review: <c>LLM one local
    /// model</c> off): the chat stays on the server in use, so there is nothing to load again.
    /// </summary>
    public static string KilledParkedNotice(IReadOnlyList<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        return $"Embedded model unloaded: {string.Join(", ", names)}. The server in use stays connected.";
    }

    /// <summary>The log line of a kill (Ctrl+Alt+X, 2026-10-01): the model ids whose llama-server it stopped.</summary>
    public static string KilledLog(IReadOnlyList<string> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return $"Kill switch (Ctrl+Alt+X): stopped llama-server for {string.Join(", ", ids)}.";
    }

    /// <summary>
    /// Embedded VRAM only's refusal of a load that came up with part of the model in system memory (2026-10-01, the user's
    /// ask): what went there — layers llama.cpp left on the CPU, shared memory the driver placed — and what to lower.
    /// </summary>
    public static string VramSpilled(VramSpill spill)
    {
        ArgumentNullException.ThrowIfNull(spill);
        var parts = new List<string>(2);
        if (spill.LayersOnCpu > 0)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{spill.LayersOnCpu} of {spill.TotalLayers} layers"));
        }

        if (spill.SharedMiB > 0)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"about {spill.SharedMiB} MiB of shared GPU memory"));
        }

        return $"it spilled {string.Join(" and ", parts)} into system RAM, and Embedded VRAM only is on; {VramAdvice}";
    }

    /// <summary>Embedded VRAM only's refusal of a load whose allocation failed: with every layer on the GPU, it does not fit (2026-10-01). Pinned.</summary>
    public const string VramDidNotFit = "it does not fit in VRAM with every layer on the GPU, and Embedded VRAM only is on; " + VramAdvice;

    /// <summary>What to lower when a VRAM-only load does not fit.</summary>
    private const string VramAdvice = "set Embedded context length to 0 (fit) or lower it, lower Embedded VRAM budget (%), close what else uses the GPU (with LLM one local model off, the app's own models count), or pick a smaller model";

    /// <summary>Embedded VRAM only's refusal on the CPU backend, which has no VRAM to stay in (2026-10-01). Pinned.</summary>
    public const string VramOnlyOnCpu = "Embedded VRAM only is on, but the backend is the CPU; choose CUDA or Vulkan in Embedded backend, or turn Embedded VRAM only off";

    /// <summary>
    /// Embedded VRAM only's refusal on a GPU with little or no memory of its own (2026-10-01, the review's finding and the
    /// user's call: a clear refusal): an integrated GPU's every allocation is shared system memory, so the spill check would
    /// refuse every load with advice that cannot help. Pinned.
    /// </summary>
    public const string VramOnlyNoVram = "Embedded VRAM only is on, but the GPU has little or no VRAM of its own (an integrated GPU shares system RAM); turn Embedded VRAM only off to run it there";

    /// <summary>
    /// Embedded VRAM only's refusal of a load whose layer line never came (2026-10-01, the review's finding): the runtime is
    /// pinned, so no line means the check could not run, not that the load was clean. Pinned.
    /// </summary>
    public const string VramNotChecked = "llama-server did not say where it put the model's layers, so Embedded VRAM only could not check the load; turn Embedded VRAM only off to start it";

    /// <summary>The warning when the server's shared GPU memory was not read: only its layers were checked (2026-10-01).</summary>
    public const string VramSharedNotRead = "Embedded VRAM only: the server's shared GPU memory was not read, so only its layers were checked.";

    /// <summary>The warning when a VRAM-only load's last line did not come through in time; the check runs on what came (2026-10-01).</summary>
    public static string VramLoadLineLate(TimeSpan waited) =>
        string.Create(CultureInfo.InvariantCulture, $"Embedded VRAM only: no \"model loaded\" line within {waited.TotalSeconds:0} s; checking the lines that came.");

    /// <summary>The log line of what Embedded VRAM only's check read from a load (2026-10-01).</summary>
    public static string VramCheckSummary(LlamaLoadReport report, long? sharedBytes)
    {
        ArgumentNullException.ThrowIfNull(report);
        string shared = sharedBytes is { } bytes ? (bytes / 1_048_576).ToString(CultureInfo.InvariantCulture) + " MiB" : "unknown";
        return string.Create(CultureInfo.InvariantCulture, $"Embedded VRAM only: {report.OffloadedLayers}/{report.TotalLayers} layers on the GPU, host buffers {report.HostBufferMiB:0} MiB, shared GPU memory {shared}.");
    }

    private static string Tail(string tail) => string.IsNullOrWhiteSpace(tail) ? "" : ": " + tail.Trim();
}

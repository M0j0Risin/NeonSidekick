using System.Globalization;
using NeonSidekick.Settings;
using NeonSidekick.Speech;

namespace NeonSidekick.EmbeddedLlm;

/// <summary>
/// The embedded model's words (2026-09-29): spinner labels, <c>/server</c> row details, the settings rows' values,
/// notices and errors. Pure statics so the tests can pin them; invariant culture.
/// </summary>
public static class EmbeddedLlmText
{
    /// <summary>How the <c>Model › Server</c> row shows the sentinel (<see cref="EmbeddedEndpoint.BaseUrl"/>).</summary>
    public const string UrlDisplay = "embedded (llama.cpp)";

    /// <summary>The one row of a model list whose filters pass nothing (later on 2026-09-29). Pinned.</summary>
    public const string NoFilterMatch = "no model matches the filter";

    /// <summary>
    /// The refusal when no catalog model is installed and none was named, and <c>/server embedded</c>'s when it has no row to
    /// list (2026-09-29: <c>/server</c> lists the installed models alone since then, the user's ask; "pick one in /server to
    /// download it" until then).
    /// </summary>
    public const string NoneInstalled = "no embedded model is installed; install one with /catalog";

    /// <summary>Headless <c>/catalog</c> (2026-12-23): the list needs the screen. Pinned.</summary>
    public const string CatalogNotHeadlessError = "/catalog's list runs only in the full-screen app: install the embedded model there.";

    /// <summary>The note after a cancelled download: what is on disk stays.</summary>
    public const string PausedNotice = "download paused; pick the model again or resume it in /downloads";

    /// <summary>
    /// <see cref="PausedNotice"/> while <c>Embedded servers enabled</c> is off (2026-12-18, the Mac pass: ▶ said nothing then), and ▶'s refusal: the
    /// switch to set first. Pinned.
    /// </summary>
    public const string PausedSwitchedOffNotice = "download paused; set Embedded servers enabled to on in /settings › Local › Embedded, then resume it in /downloads";

    /// <summary>▶ on a paused embedded download while <c>Embedded servers enabled</c> is off (2026-12-18). Pinned.</summary>
    public const string ResumeSwitchedOffError = "the embedded LLM is off, so its downloads wait; set Embedded servers enabled to on in /settings › Local › Embedded to resume";

    /// <summary>A model list's detail: how many embedded models are installed (2026-11-23, review #38).</summary>
    public static string InstalledCount(int count) =>
        count == 1 ? "1 embedded model" : $"{count.ToString(CultureInfo.InvariantCulture)} embedded models";

    /// <summary>A server asked for its models that didn't answer (2026-11-23, review #38).</summary>
    public static string DidNotAnswer(Uri server, string detail) => $"{server} did not answer ({detail})";

    /// <summary>The refusal when the embedded model is asked for while <c>Embedded servers enabled</c> is off (2026-09-29).</summary>
    public const string SwitchedOffError = "the embedded LLM is off; set Embedded servers enabled to on in /settings › Local › Embedded to use it";

    /// <summary>The log line when the saved Model › Server names the embedded model but its switch is off: the URL is read as blank.</summary>
    public const string SwitchedOffWarning = "The LLM URL names the embedded model, which is switched off (Embedded servers enabled); looking for a server instead.";

    /// <summary>The refusal when an image is sent to an embedded model running without its vision projector.</summary>
    public const string NoVisionError = "the embedded model is running without its vision projector; turn Embedded vision on in /settings › Local › Embedded to send images";

    /// <summary>
    /// A model's row detail in <c>/server</c> and the catalog: <see cref="RowDetail"/> over its size when installed, else over
    /// <paramref name="download"/>, what an install would still fetch (2026-10-06: less than the whole when another build
    /// brought its shared projector and drafter); the whole model when not given. No <c>· yours</c> since 2026-12-10 (the user's pick): the
    /// catalog's 🤗 column (<see cref="YoursGlyph"/>) says it.
    /// </summary>
    public static string ModelDetail(EmbeddedModel model, EmbeddedModelState state, long? download = null) =>
        RowDetail(state, state.IsInstalled ? EmbeddedModelCatalog.TotalBytes(model) : download ?? EmbeddedModelCatalog.TotalBytes(model));

    /// <summary>
    /// The question before installing a 🚫 model (2026-12-09, Item #19, the user's pick: warn, never forbid): the GPU, the settings in force for the view
    /// (KV, VRAM only, VRAM budget), what it needs, and the VRAM-only sentence while that is on. Pinned.
    /// </summary>
    public static string WontFitQuestion(long gpu, AppSettingsData settings, long needs)
    {
        ArgumentNullException.ThrowIfNull(settings);
        string budget = EmbeddedVramBudget.Effective(settings.EmbeddedVramBudget) is > 0 and var b ? $"VRAM budget {b}%" : "VRAM budget " + EmbeddedVramBudget.Word(settings.EmbeddedVramBudget);
        string first = $"🚫 Won't fit on this GPU ({HuggingFace.HfText.Gib(gpu)}) under your settings: {KvSettingValue(settings.EmbeddedKvCache, settings.EmbeddedFitContext)} KV, "
            + $"VRAM only {(settings.EmbeddedVramOnly ? "on" : "off")}, {budget}.";
        string second = $"It needs about {ModelStore.SizeLabel(needs)} with vision and drafter."
            + (settings.EmbeddedVramOnly ? " With VRAM only off it would run partly on the CPU, slower." : "");
        return first + "\n" + second + "\n\nInstall anyway?";
    }

    /// <summary>The question's two rows, No first (under the cursor). Pinned.</summary>
    public const string WontFitNo = "No";

    public static string WontFitYes(long download) => $"Yes, download {ModelStore.SizeLabel(download)}";

    /// <summary>
    /// The word a model from your catalog wears (Item #18, <c>yours</c> until 2026-12-10, the user's word): <c>/server</c>'s band, the catalog's
    /// legend (<see cref="YoursLegend"/>) and the typed filters, which still take <c>yours</c> too. Pinned.
    /// </summary>
    public const string HfWord = "hf";

    /// <summary>The catalog's column for a model from your catalog (2026-12-10, the user's pick): 🤗, <c>/hf</c>'s face, two cells. Pinned.</summary>
    public const string YoursGlyph = "🤗";

    /// <summary>The 🤗 column's legend, <c>🤗 hf</c>. Pinned.</summary>
    public const string YoursLegend = YoursGlyph + " " + HfWord;

    /// <summary>
    /// <c>/server</c>'s row ending the Embedded section (2026-12-10, the user's ask, as <c>⚙️ Manage servers…</c> ends Endpoints): the catalog's way in,
    /// the filter row's <c>📦 catalog</c> before. Pinned.
    /// </summary>
    public const string ManageCatalogRow = "📦 Manage catalog…";

    /// <summary>The <see cref="ManageCatalogRow"/>'s band. Pinned.</summary>
    public const string ManageCatalogBand = "Browse, install or remove embedded models";

    /// <summary>Forget's row on a model from your catalog (Item #18): its files and its entry go. Pinned.</summary>
    public const string ForgetRow = "Forget (remove from your catalog)";

    /// <summary>Forget's question: what goes. Pinned.</summary>
    public static string ForgetQuestion(EmbeddedModel model, bool onDisk) =>
        $"Forget {model.Display} {model.Quant}? It leaves your catalog" + (onDisk ? " and its files go." : ".");

    /// <summary>Forget's notice. Pinned.</summary>
    public static string Forgotten(EmbeddedModel model) => $"{model.Display} {model.Quant} left your catalog";

    /// <summary>
    /// <c>/server</c>'s embedded row's detail: the size alone, <c>20.6 GB</c> (2026-12-06, the user's ask: the list holds installed models
    /// alone, so <c>installed · </c> said nothing). The catalog keeps <see cref="ModelDetail"/>'s state. No <c>· yours</c> since 2026-12-10 (the
    /// user's pick: it pushed that row's size out of line): the band says <see cref="HfWord"/>. Pinned.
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
    /// <para><paramref name="yours"/> (2026-12-10, the user's pick: the catalog's alone) adds a last slot, 🤗 (<see cref="YoursGlyph"/>) on a model from your
    /// catalog, blanks on the others; the caller passes it only while a listed model is yours.</para>
    public static string CapabilityColumns(EmbeddedModel? model, string detail, int detailWidth, FitMark? fit = null, string? context = null, int contextWidth = 0,
        bool yours = false)
    {
        if (model is null)
        {
            return "";
        }

        string cell = contextWidth > 0 ? "  " + UI.TextCells.Cell(context ?? "", contextWidth) : "";
        string slots = (cell + (fit is { } mark ? "  " + Two(FitGlyph(mark)) : "")
            + CapabilitySlots(model.HasMtp, model.Vision, model.ToolCalls, model.Uncensored)
            + (yours ? "  " + (model.Yours ? Two(YoursGlyph) : "  ") : "")).TrimEnd(' ');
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

    // Padded to two cells as Two's other marks are (2026-12-16, the user's report: 👁️ 🛠️ ⛓️‍💥 take one cell on a Mac's terminals, so each moved the columns after it).
    private static string Slot(bool on, string glyph) => "  " + (on ? Two(glyph) : "  ");

    private static string Two(string glyph) => glyph + new string(' ', Math.Max(0, 2 - UI.TextCells.Width(glyph)));

    /// <summary>
    /// The idle sleep's dim line, at the PC and on the page (2026-11-16, plan lucid-roaming-lantern #44; "asleep" since 2027-01-01, the user's ask:
    /// <c>Unloaded …</c> until then, beside a key that sleeps it): <c>🦙 Gemma 4 26B is asleep after 20 min idle; the next message loads it again</c> when the
    /// main model is kept for a reload (<paramref name="reloads"/>); for a model parked behind another server <c>🦙 Gemma 4 26B, parked behind LM Studio, is
    /// asleep after 20 min idle</c>, which waits for <c>/server</c>; and with neither, the bare <c>🦙 Gemma 4 26B is asleep after 20 min idle</c> (2026-11-16,
    /// the review's #59 and #133: a parked model with no server in front of it promised a reload nothing kept, and "or command" overpromised). Pinned.
    /// </summary>
    public static string IdleUnloadedNotice(EmbeddedModel model, TimeSpan idle, string? parkedBehind, bool reloads)
    {
        ArgumentNullException.ThrowIfNull(model);
        string minutes = string.Create(CultureInfo.InvariantCulture, $"{idle.TotalMinutes:0} min idle");
        return parkedBehind is not null
            ? $"🦙 {model.Display}, parked behind {parkedBehind}, is asleep after {minutes}"
            : reloads
                ? $"🦙 {model.Display} is asleep after {minutes}; the next message loads it again"
                : $"🦙 {model.Display} is asleep after {minutes}";
    }

    /// <summary>
    /// An extra server's idle sleep (2026-12-05, feature idea #27): <c>🦙 Qwen3 8B, an extra server, is asleep after 20 min idle; the next call
    /// that needs it loads it again</c>, a bot's or an advisor's. <paramref name="display"/> is the catalog's name, else the id. Pinned.
    /// </summary>
    public static string IdleUnloadedExtraNotice(string display, TimeSpan idle) =>
        string.Create(CultureInfo.InvariantCulture, $"🦙 {display}, an extra server, is asleep after {idle.TotalMinutes:0} min idle; the next call that needs it loads it again");

    /// <summary>An extra server's idle sleep in the log (2026-12-05). Pinned.</summary>
    public static string IdleUnloadedExtraLogLine(string modelId, TimeSpan idle) =>
        string.Create(CultureInfo.InvariantCulture, $"Put the extra {modelId} to sleep after {idle.TotalMinutes:0} min idle.");

    /// <summary>The idle sleep's log line for the main model (2026-11-16, review #16: formatted invariant).</summary>
    public static string IdleUnloadedLogLine(string modelId, TimeSpan idle) =>
        string.Create(CultureInfo.InvariantCulture, $"Put {modelId} to sleep after {idle.TotalMinutes:0} min idle.");

    /// <summary>The idle sleep's log line for a model parked behind <paramref name="behind"/> (null: no server in front of it).</summary>
    public static string IdleUnloadedParkedLogLine(string modelId, string? behind, TimeSpan idle) =>
        string.Create(CultureInfo.InvariantCulture, $"Put {modelId}, parked behind {behind ?? "no server"}, to sleep after {idle.TotalMinutes:0} min idle.");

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
    /// so the marks and their legend can't drift; <c>🐢 partly on the CPU</c> only when <paramref name="partlyCpu"/> (2026-12-06, the user's ask:
    /// <c>/server</c> under <c>Embedded VRAM only</c>, where no row can be 🐢, doesn't explain a mark that can't show;
    /// <see cref="EmbeddedFit.CanBePartlyCpu"/>). The always-🐢 <c>FitMarksLegend</c> went on 2026-12-07: every legend follows the settings now. Pinned.
    /// </summary>
    public static string FitMarksLegendFor(bool partlyCpu) =>
        FitGlyph(FitMark.Fits) + " fits · " + FitGlyph(FitMark.SmallContext) + " small context only · " + FitGlyph(FitMark.WontFit) + " won't fit"
        + (partlyCpu ? " · " + FitGlyph(FitMark.PartlyCpu) + " partly on the CPU" : "");

    /// <summary>A fit mark's word in a legend: <c>fits</c>, <c>small context only</c>, <c>won't fit</c>, <c>partly on the CPU</c>. Pinned.</summary>
    public static string FitMarkWord(FitMark mark) => mark switch
    {
        FitMark.Fits => "fits",
        FitMark.SmallContext => "small context only",
        FitMark.WontFit => "won't fit",
        _ => "partly on the CPU",
    };

    /// <summary>
    /// The fit marks' part of a legend, only the marks in <paramref name="shown"/> (2026-12-09, Item #6, the user's pick: a legend names only the
    /// glyphs on screen), in the fixed order ✅ ⚠️ 🚫 🐢; null when none. Pinned.
    /// </summary>
    public static string? FitMarksLegendOf(IEnumerable<FitMark> shown)
    {
        ArgumentNullException.ThrowIfNull(shown);
        var set = shown.ToHashSet();
        var parts = new[] { FitMark.Fits, FitMark.SmallContext, FitMark.WontFit, FitMark.PartlyCpu }.Where(set.Contains).Select(m => FitGlyph(m) + " " + FitMarkWord(m)).ToList();
        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }

    /// <summary>
    /// The capability part of a legend (2026-12-09, Item #6): the glyphs some shown model carries, in the columns' order; <paramref name="yours"/> (2026-12-10, the
    /// catalog's) adds <see cref="YoursLegend"/> when a shown model is from your catalog. Null when none. Pinned.
    /// </summary>
    public static string? CapabilityLegendOf(IEnumerable<EmbeddedModel> shown, bool yours = false)
    {
        ArgumentNullException.ThrowIfNull(shown);
        var models = shown.ToList();
        var parts = new List<string>(4);
        if (models.Any(m => m.HasMtp)) parts.Add(DrafterGlyph + " drafter");
        if (models.Any(m => m.Vision)) parts.Add(VisionGlyph + " vision");
        if (models.Any(m => m.ToolCalls)) parts.Add(ToolsGlyph + " tools");
        if (models.Any(m => m.Uncensored)) parts.Add(UncensoredGlyph + " uncensored");
        if (yours && models.Any(m => m.Yours)) parts.Add(YoursLegend);
        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }

    /// <summary>
    /// A model's context in its details line (2026-12-29): <c>context ~168k</c>, <c>context ~256k 16-bit</c>, from its row's <paramref name="cell"/>; null for
    /// none or a dash (it won't fit). Pinned.
    /// </summary>
    public static string? ContextPart(string? cell) => string.IsNullOrWhiteSpace(cell) || cell == HuggingFace.HfReport.NoContext ? null : "context " + cell;

    /// <summary>
    /// A fit legend's lines (2026-12-09, Items #6 and #15, the user's asks): the marks, the capabilities and <paramref name="gpu"/> (<c>GPU 31.4 GiB</c>)
    /// on one line, <c> · </c> only between parts there are; wider than <paramref name="width"/> it breaks once, between the marks and the rest.
    /// Empty when every part is. Pure.
    /// </summary>
    public static IReadOnlyList<string> LegendLines(string? marks, string? capabilities, string? gpu, int width)
    {
        string? rest = JoinParts(capabilities, gpu);
        string? one = JoinParts(marks, rest);
        if (one is null)
        {
            return [];
        }

        return UI.TextCells.Width(one) <= width || marks is null || rest is null ? [one] : [marks, rest];
    }

    /// <summary>The parts given joined by <c> · </c>, the null or empty ones left out; null when none is left.</summary>
    public static string? JoinParts(params string?[] parts)
    {
        var given = parts.Where(p => !string.IsNullOrEmpty(p)).ToList();
        return given.Count == 0 ? null : string.Join(" · ", given);
    }

    // ── The fit panes' settings row (2026-12-09, Items #2 and #15, the user's picks: KV, VRAM only and VRAM budget set from /server, the catalog and /hf;
    //    VRAM only off the row since 2026-12-10, the user's asks: set in /settings › Local, the marks still read it) ──

    /// <summary>The KV cache button's glyph, the slider (U+1F39A with FE0F). Two cells.</summary>
    public const string KvButtonGlyph = "🎚️";

    /// <summary>The VRAM budget button's glyph, the target. Two cells.</summary>
    public const string VramBudgetButtonGlyph = "🎯";

    /// <summary>The settings buttons' keys, Alt+letter where the pane types to filter or find (Item #11's rule).</summary>
    public const char KvKey = 'k', VramBudgetKey = 'b';

    /// <summary>The KV button: <c>🎚️ KV: 8-bit</c>, <c>🎚️ KV: fit 128k</c> (<see cref="KvSettingValue"/>). Pinned.</summary>
    public static string KvButton(string setting, int fitContext) => KvButtonGlyph + " KV: " + KvSettingValue(setting, fitContext);

    /// <summary>The VRAM budget button: <c>🎯 VRAM budget: 91%</c>, <c>: off</c>, or <c>: fit</c> (2026-12-11). Pinned.</summary>
    public static string VramBudgetButton(int budget) =>
        VramBudgetButtonGlyph + " VRAM budget: " + (EmbeddedVramBudget.Effective(budget) is > 0 and var b ? b.ToString(CultureInfo.InvariantCulture) + "%" : EmbeddedVramBudget.Word(budget));

    /// <summary>
    /// The settings row's two buttons (three until 2026-12-10) over <paramref name="data"/> (the effective settings, or <c>/hf</c>'s compare values), the first starting a row
    /// (<see cref="UI.MenuButton.RowStart"/>). <paramref name="budget"/> false leaves the VRAM budget out: <c>/server</c>'s, since 2026-12-29 (the user's ask: it
    /// stays in the catalog and on <c>/hf</c>). Setting buttons show a value and are never lit, but where <paramref name="lit"/> says so (<c>/hf</c>'s
    /// compare values that differ from the saved ones).
    /// </summary>
    public static IReadOnlyList<UI.MenuButton> SettingsButtons(Settings.AppSettingsData data, (bool Kv, bool Budget) lit = default, bool budget = true)
    {
        ArgumentNullException.ThrowIfNull(data);
        var kv = new UI.MenuButton(KvButton(data.EmbeddedKvCache, data.EmbeddedFitContext), KvKey, lit.Kv) { RowStart = true, OnAnyPage = true };
        return budget ? [kv, new UI.MenuButton(VramBudgetButton(data.EmbeddedVramBudget), VramBudgetKey, lit.Budget) { OnAnyPage = true }] : [kv];
    }

    /// <summary>How many buttons <see cref="SettingsButtons"/> gives with the budget's (the catalog's): a press under it is a setting's, one at or past it the filter's.</summary>
    public const int SettingsButtonCount = 2;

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

    /// <summary>
    /// The question before a copy the catalog has since replaced is downloaded again (2026-12-11, plan Item #5): the saved model at connect, or the row
    /// picked. The old file goes first, so the download needs no room beside it. Pinned.
    /// </summary>
    public static string UpdateQuestion(EmbeddedModel model, long runtimeBytes, long? download = null) =>
        $"{model.Display} has a newer file; the one here may not load in llama.cpp {LlamaRelease.Tag}. Download it now ({InstallCost(model, runtimeBytes, download)})?";

    /// <summary>The question before a download nobody picked in <c>/server</c> (the saved model is missing at connect).</summary>
    public static string InstallQuestion(EmbeddedModel model, long runtimeBytes, long? download = null) => $"{model.Display} is not installed. Install it now ({InstallCost(model, runtimeBytes, download)})?";

    /// <summary>The llama.cpp runtime's display name: <c>llama.cpp b13146 (cuda)</c>.</summary>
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

    /// <summary>
    /// The warning when <c>llama-fit-params</c> couldn't read the model at all (2026-12-10: Qwen4 on b12262 read as "16-bit no fit, 8-bit no fit,
    /// 4-bit no fit"): the cache is 16-bit and the start says why it fails. Pinned.
    /// </summary>
    public static string FitPickUnreadable(string reason) =>
        "Embedded KV cache fit: llama-fit-params couldn't read the model (" + reason + "), so the cache is 16-bit.";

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

    /// <summary>
    /// <c>holds 200,000 tokens</c>: <i>Embedded context length</i> is the target, held to the model's window (so not "the set" length since
    /// 2026-12-30: the row above may read a longer one).
    /// </summary>
    public static string KvWhyHolds(int length) => "holds " + Tokens(length) + " tokens";

    /// <summary><c>none holds 200,000 tokens</c>.</summary>
    public static string KvWhyNoneHolds(int length) => "none holds " + Tokens(length) + " tokens";

    /// <summary>The log's line when a start lowers a set <i>Embedded context length</i> to the model's own window (2026-12-30). Pinned.</summary>
    public static string ContextHeldToWindow(EmbeddedModel model, int set, int window)
    {
        ArgumentNullException.ThrowIfNull(model);
        return $"Embedded context length {Tokens(set)} is past {model.Display}'s own window; starting with {Tokens(window)} tokens.";
    }

    /// <summary><c>none reaches 128k</c>: every check failed.</summary>
    public static string KvWhyNoneReaches(int target) => "none reaches " + EmbeddedFitContext.Label(target);

    /// <summary><c>llama-fit-params</c> couldn't read the model (2026-12-10).</summary>
    public const string KvWhyUnreadable = "the model didn't load";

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
    /// 65,536 tokens)</c>. Pinned.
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

    /// <summary>The Debug line when the start's read-ahead of the models' headers is done (2026-12-12): how many files, and how long it took.</summary>
    public static string LayoutsReadAhead(int files, TimeSpan took) =>
        string.Create(CultureInfo.InvariantCulture, $"Read {files} model headers ahead in {took.TotalSeconds:0.0} s");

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
        EmbeddedModelStateKind.Partial when state.WeightsWhole => Detail(StateVisionMissing, bytes),   // only the projector to fetch (2026-12-11)
        EmbeddedModelStateKind.Partial => Detail("partial", bytes) + string.Create(CultureInfo.InvariantCulture, $" · {state.Percent}%"),
        EmbeddedModelStateKind.Outdated => Detail(StateUpdateWord, bytes),   // 2026-12-11, Item #5
        _ => Detail("download", bytes),
    };

    /// <summary>
    /// A row's words while its download runs or waits (2026-12-09, Item #19, the approved mockups), in place of the state and size:
    /// <c>⬇ 45% · 4.8 GB of 10.7 GB</c>, or <c>⬇ queued</c>. Pinned.
    /// </summary>
    public static string DownloadingWords(long received, long? total) =>
        total is > 0 and var t
            ? string.Create(CultureInfo.InvariantCulture, $"⬇ {Math.Min(99, received * 100 / t)}% · {ModelStore.SizeLabel(received)} of {ModelStore.SizeLabel(t)}")
            : "⬇ " + ModelStore.SizeLabel(received);

    public const string QueuedWords = "⬇ queued";

    /// <summary>The state column's width: <c>installed</c>, the longest word.</summary>
    public const int StateWidth = 9;

    private static string Detail(string state, long bytes) => state.PadRight(StateWidth) + " · " + ModelStore.SizeLabel(bytes);

    /// <summary>The endpoint's source phrase once running: <c>embedded llama.cpp b13146 cuda on 127.0.0.1:53121</c>.</summary>
    public static string Source(EmbeddedServerInfo info) =>
        string.Create(CultureInfo.InvariantCulture, $"embedded llama.cpp {LlamaRelease.Tag} {LlamaRelease.Name(info.Backend)} on 127.0.0.1:{info.Port}");

    /// <summary>The <c>Embedded catalog</c> row's value: <c>2 of 4 installed (9.4 GB)</c>.</summary>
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

    public static string NotInstalled(EmbeddedModel model) => $"{model.Display} is not installed; install it with /catalog";

    /// <summary>
    /// The refusal for a copy the catalog has since replaced (2026-12-11, plan Item #5): headless, or the question unanswered. <see cref="NotInstalled"/>'s twin. Pinned.
    /// </summary>
    public static string Outdated(EmbeddedModel model) => $"{model.Display} has a newer file; update it in /server";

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

    // ── The model page (2026-12-09, Item #19): one page from the catalog and from /hf's Files tab, its rows by state ──

    /// <summary>Downloads and then switches to the model (the catalog's old Install). Pinned.</summary>
    public static string InstallAndUseRow(string cost) => $"Install and use ({cost})";

    /// <summary>Downloads and stays: <c>/downloads</c> shows it, nothing switches. Pinned.</summary>
    public const string InstallOnlyRow = "Install only";

    /// <summary>Install only that couldn't start (2026-12-13, review #19: a fault read as started): the reason, nothing queued. Pinned.</summary>
    public static string InstallOnlyFailed(string reason) => "The download didn't start: " + reason;

    /// <summary>Pauses a running download or takes a queued one out of the line; the partial stays for a later resume. Pinned.</summary>
    public const string StopDownloadRow = "Stop the download (the partial is kept)";

    /// <summary>Use now on the model already in use: does nothing, so the rows never move. Pinned.</summary>
    public const string UseNowInUseRow = "Use now (already in use)";

    /// <summary>The catalog's link to the model's repo on <c>/hf</c>. Pinned.</summary>
    public const string ShowOnHfRow = "Show on Hugging Face (/hf)";

    /// <summary><c>/hf</c>'s link to the model's row in Settings › Local › Catalog. Pinned.</summary>
    public const string ShowInCatalogRow = "Show in the catalog";

    /// <summary><c>/hf</c>'s copy of the quant's tag (its Enter until Item #19). Pinned.</summary>
    public const string CopyFileNameRow = "Copy file name";

    /// <summary>
    /// Remove's row: what it frees, and each kind of shared file that stays because another installed build uses it, vision before drafter, never
    /// naming a build (2026-12-11, the user's ask: listing each model was far too long): <c>Remove (frees 27.7 GB; vision stays, drafter stays)</c>. Pinned.
    /// </summary>
    public static string RemoveFreesRow(long freed, IReadOnlyList<string> stays) =>
        $"Remove (frees {ModelStore.SizeLabel(freed)}" + (stays.Count == 0 ? "" : "; " + string.Join(", ", stays.Select(kind => kind + " stays"))) + ")";

    /// <summary>A shared file's kind in Remove's words: <c>vision</c> for the projector, else <c>drafter</c>.</summary>
    public const string VisionKind = "vision";

    public const string DrafterKind = "drafter";

    /// <summary>The status line's state words. Pinned.</summary>
    public const string StateInstalled = "installed";

    public const string StateDownloading = "downloading";

    public static string StatePartial(int percent) => $"partial · {percent}%";

    /// <summary>
    /// The state of a model whose weights are whole and only its vision projector is missing (2026-12-11, a switch to one not on disk, its download
    /// stopped), in place of <c>partial · 97%</c>: the rows' word and the status line's <see cref="StateVisionToDownload"/>. Pinned.
    /// </summary>
    public const string StateVisionMissing = "vision file to download";

    public static string StateVisionToDownload(long bytes) => $"{StateVisionMissing} · {ModelStore.SizeLabel(bytes)}";

    public static string StateDownload(long bytes) => $"download {ModelStore.SizeLabel(bytes)}";

    /// <summary>The state word of a copy the catalog has since replaced (2026-12-11, plan Item #5), on the rows and in the typed filter. Pinned.</summary>
    public const string StateUpdateWord = "update";

    /// <summary>The status line's words for it: <c>update 17.6 GB</c>, what the download takes. Pinned.</summary>
    public static string StateUpdate(long bytes) => $"{StateUpdateWord} {ModelStore.SizeLabel(bytes)}";

    /// <summary>
    /// The page's status line: the fit mark and its word, the context cell, the state, the size, the parts: <c>✅ fits · ~157k at 16-bit · installed ·
    /// 24.5 GB (2 parts)</c>. Pure.
    /// </summary>
    public static string ModelStatusLine(FitMark? mark, string? context, string state, long bytes, int parts = 1, string? origin = null) =>
        string.Join(" · ", new[]
        {
            mark is { } m ? FitGlyph(m) + " " + FitMarkWord(m) : null,
            context is { Length: > 0 } c ? c.Trim() : null,
            state,
            ModelStore.SizeLabel(bytes) + (parts > 1 ? $" ({parts} parts)" : ""),
            origin,
        }.Where(p => p is { Length: > 0 }));

    // ── The model page's alias, vision and drafter (2026-12-11, the user's asks): set per build, built-ins too (EmbeddedBuildChoices) ──

    /// <summary>The Alias row: <c>Alias: Qwen4 35B Open</c>, or <c>Alias: none</c>. Pinned.</summary>
    public static string AliasRow(string? alias) => "Alias: " + (alias ?? "none");

    /// <summary>The alias edit's crumb part and keys (the home bar's rename's shape). Pinned; in <c>ConsistencyPassTests.Hints</c>.</summary>
    public const string AliasCrumb = "Alias";

    public const string AliasKeys = "Enter = save · blank = the catalog name · Esc = keep";

    /// <summary>Why an alias can't be a name. Pinned.</summary>
    public const string AliasBlank = "An alias needs at least one character.";

    public const string AliasControl = "An alias is one line, without control characters.";

    public static string AliasTooLong(int cells) => string.Create(CultureInfo.InvariantCulture, $"An alias fits in {cells} cells; shorten it.");

    /// <summary>The notice when an alias is set: <c>Qwen4 35B Open is now the name for OpenUncensored Qwen4 35B A3B Uncensored Q2_K</c>. Pinned.</summary>
    public static string AliasSet(string alias, EmbeddedModel model) => $"{alias} is now the name for {model.CatalogDisplay} {model.Quant}";

    /// <summary>The notice when it's cleared. Pinned.</summary>
    public static string AliasCleared(EmbeddedModel model) => $"{model.CatalogDisplay} {model.Quant} is back to its catalog name";

    /// <summary>The Vision row: <c>Vision: mmproj-F16.gguf · 928 MB</c>, or <c>Vision: none (text only)</c>. Pinned.</summary>
    public static string VisionRow(EmbeddedFile? file) => "Vision: " + (file is null ? "none (text only)" : FileWords(file));

    /// <summary>The Drafter row: <c>Drafter: MTP · mtp-…Q8_0.gguf · 1.9 GB</c>, <c>Drafter: the weights' own head</c> or <c>Drafter: none</c>. Pinned.</summary>
    public static string DrafterRow(EmbeddedModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return "Drafter: " + (model.Drafter is { } drafter ? DraftName(model.Draft) + " · " + FileWords(drafter) : model.MtpHead ? HeadWords : "none");
    }

    /// <summary>A drafter that is the weights' own MTP head (Qwen3.8's NextN layer). Pinned.</summary>
    public const string HeadWords = "the weights' own head";

    /// <summary>A shared file in the rows: its name on disk and its size.</summary>
    public static string FileWords(EmbeddedFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return EmbeddedModelCatalog.DiskName(file) + " · " + ModelStore.SizeLabel(file.Bytes);
    }

    /// <summary>The pickers' crumb parts. Pinned.</summary>
    public const string VisionCrumb = "Vision";

    public const string DrafterCrumb = "Drafter";

    /// <summary>The pickers' notes: the catalog's own pick, a file already on disk, the one in use. Pinned.</summary>
    public const string CatalogPickNote = "catalog's pick";

    public const string OnDiskWord = "on disk";

    public const string InUseWord = "in use";

    /// <summary>A picker row: the tag padded, the file and its notes, the catalog's pick last: <c>F16     mmproj-F16.gguf · 928 MB · on disk · in use   catalog's pick</c>. Pinned.</summary>
    public static string PickerRow(string tag, string words, bool onDisk, bool inUse, bool catalogPick) =>
        tag.PadRight(PickerTagWidth) + words + (onDisk ? " · " + OnDiskWord : "") + (inUse ? " · " + InUseWord : "") + (catalogPick ? "   " + CatalogPickNote : "");

    /// <summary>The pickers' tag column: <c>DFlash</c> (6) plus two.</summary>
    public const int PickerTagWidth = 8;

    /// <summary>The None rows' tag and words. Pinned.</summary>
    public const string NoneTag = "None";

    public const string NoVisionWords = "text only, no vision";

    public const string NoDrafterWords = "no drafter for this build";

    /// <summary>The notice while the repository's files are read. Pinned.</summary>
    public const string ReadingHf = "reading Hugging Face…";

    /// <summary>The switch's notice: <c>Vision for Qwen4 35B A3B UD-Q2_K_XL: mmproj-BF16.gguf; old file stays</c>, the extras after. Pinned.</summary>
    public static string Switched(string kind, EmbeddedModel model, EmbeddedFile? file, string? fate, bool running, bool drafterOff, bool withModel = false) =>
        $"{kind} for {model.Display} {model.Quant}: " + (file is null ? "none" : EmbeddedModelCatalog.DiskName(file))
        + (fate is null ? "" : "; " + fate)
        + (running ? "; applies at its next load" : "")
        + (withModel ? "; downloads with the model" : drafterOff ? "; downloads when Embedded drafter is on" : "");   // withModel: 2026-12-13, review #29

    /// <summary>The old file's fate in the switch's notice (section 5's short words). Pinned.</summary>
    public static string FateFreed(long bytes) => "freed " + ModelStore.SizeLabel(bytes);

    public const string FateStays = "old file stays";

    public const string FateLater = "old file goes when it's unused";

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

    /// <summary>
    /// A model the pinned llama.cpp couldn't read (2026-12-10, the user's Qwen4 35B A3B on b12262): <c>llama.cpp b13146 can't load Qwen4 35B A3B:
    /// unknown pre-tokenizer type: 'qwen4' (a newer llama.cpp may be needed)</c>; <paramref name="model"/> null reads "the model". Pinned.
    /// </summary>
    public static string ModelUnreadable(string? model, string reason) =>
        $"llama.cpp {LlamaRelease.Tag} can't load {(string.IsNullOrWhiteSpace(model) ? "the model" : model)}: {reason} (a newer llama.cpp may be needed)";

    /// <summary>
    /// The drafter llama.cpp couldn't read (2026-12-11, review #27: it was named as the model): its reason and the setting that leaves it out. Pinned.
    /// </summary>
    public static string DrafterUnreadable(string? model, string reason) =>
        $"llama.cpp {LlamaRelease.Tag} can't load {(string.IsNullOrWhiteSpace(model) ? "the model" : model)}'s drafter: {reason} (turn Embedded drafter off, or a newer llama.cpp may be needed)";

    /// <summary>A start the kill switch (Ctrl+Alt+Z, 2026-10-01) stopped mid-load: what the connect logs, at Info. Pinned.</summary>
    public static string KilledStart(EmbeddedModel model) => $"{model.Display} was put to sleep (Ctrl+Alt+Z) before it finished loading";

    /// <summary>
    /// The hint row after a first Ctrl+Alt+Z (later on 2026-10-01, the user's ask); the next within the confirm window puts the embedded model to sleep
    /// (2027-01-01, the user's call; the first slept it from 2026-12-30 and the second unloaded it for good). <c>ExitHint</c>'s shape. Pinned.
    /// </summary>
    public const string KillArmedHint = "Press Ctrl+Alt+Z again to put the embedded model to sleep";

    /// <summary>The log line when a first Ctrl+Alt+Z arms the kill switch. Pinned.</summary>
    public const string KillArmedLog = "Kill switch (Ctrl+Alt+Z): armed; a second press within two seconds puts the embedded model to sleep.";

    /// <summary>The notice after Ctrl+Alt+Z twice (2026-12-30, the user's ask): the model asleep, and what wakes it. Pinned.</summary>
    public static string AsleepNotice(EmbeddedModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return $"🦙 {model.Display} is asleep; the next message loads it again";
    }

    /// <summary>The same in the log. Pinned.</summary>
    public static string AsleepLogLine(string modelId) => $"Put {modelId} to sleep (Ctrl+Alt+Z).";

    /// <summary>
    /// The notice after Ctrl+Alt+Z twice where no message wakes them (2026-10-01; the settings name no installed embedded model and no server is connected):
    /// the models put to sleep, by their display names (a botchat's extras too), and the way back. Pinned.
    /// </summary>
    public static string KilledNotice(IReadOnlyList<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        return $"🦙 {string.Join(", ", names)} put to sleep; /server loads {(names.Count == 1 ? "it" : "them")} again";
    }

    /// <summary>
    /// The same with another server in use, which stays connected: a model left loaded behind it (2026-11-11, the review: <c>LLM one local
    /// model</c> off), or a botchat's extras. Pinned.
    /// </summary>
    public static string KilledParkedNotice(IReadOnlyList<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        return $"🦙 {string.Join(", ", names)} put to sleep; the server in use stays connected";
    }

    /// <summary>The log line of a kill (Ctrl+Alt+Z, 2026-10-01): the model ids whose llama-server it stopped.</summary>
    public static string KilledLog(IReadOnlyList<string> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return $"Kill switch (Ctrl+Alt+Z): stopped llama-server for {string.Join(", ", ids)}.";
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

    /// <summary>
    /// The spill refusal worded with the settings (2026-12-11, plan Item #2, the user's approved text): with the context at fit, the budget is fit's lever,
    /// so the advice names the percent that covers the measured spill (<see cref="EmbeddedVramBudget.Suggest"/>): <c>lower Embedded VRAM budget (%) to 94
    /// (it's 95)</c>, <c>set … to 95</c> with the budget off, and under <c>fit</c> past its floor what it tried (Item #3). With a set context the budget can't
    /// move it under VRAM only, so the context is the advice; with no suggestion (under the budget's minimum) there's no budget clause. A spill of layers
    /// alone keeps <see cref="VramSpilled(VramSpill)"/>'s advice. Pinned.
    /// </summary>
    public static string VramSpilled(VramSpill spill, VramAdviceHint hint)
    {
        ArgumentNullException.ThrowIfNull(spill);
        ArgumentNullException.ThrowIfNull(hint);
        if (spill.SharedMiB <= 0)
        {
            return VramSpilled(spill);
        }

        string head = VramSpilled(spill)[..^VramAdvice.Length];
        string advice;
        if (!hint.ContextFit)
        {
            advice = "lower Embedded context length or set it to 0 (fit), " + VramAdviceTail;
        }
        else if (hint.Suggestion is not { } next)
        {
            advice = VramAdviceTail;
        }
        else if (hint.Setting == EmbeddedVramBudget.Fit)
        {
            string tried = hint.TriedFrom is { } from && from != hint.Percent
                ? string.Create(CultureInfo.InvariantCulture, $"{from} % to {hint.Percent} %")
                : string.Create(CultureInfo.InvariantCulture, $"{hint.Percent} %");
            advice = string.Create(CultureInfo.InvariantCulture, $"Embedded VRAM budget fit tried {tried}: set Embedded VRAM budget to {next} %, {VramAdviceTail}");
        }
        else if (hint.Percent == EmbeddedVramBudget.Off)
        {
            advice = string.Create(CultureInfo.InvariantCulture, $"set Embedded VRAM budget to {next} %, {VramAdviceTail}");
        }
        else
        {
            advice = string.Create(CultureInfo.InvariantCulture, $"lower Embedded VRAM budget to {next} % (it's {hint.Percent} %), {VramAdviceTail}");
        }

        return head + advice;
    }

    /// <summary>The advice's end, every form's. Pinned.</summary>
    private const string VramAdviceTail = "close what else uses the GPU (with Model › One local model off, the app's own models count), or pick a smaller model";

    /// <summary>
    /// Embedded VRAM budget <c>fit</c>'s notice after a spill it started again from (2026-12-11, plan Item #3), printed once under the 🖥️ glyph. Pinned.
    /// </summary>
    public static string FitRetried(long spillMiB, int from, int to) =>
        string.Create(CultureInfo.InvariantCulture, $"Embedded VRAM budget fit: about {spillMiB} MiB spilled at {from} %; starting again at {to} %.");

    /// <summary>The spinner while <c>fit</c> starts again (2026-12-11, Item #3). Pinned.</summary>
    public static string FitRetryLabel(int percent) =>
        string.Create(CultureInfo.InvariantCulture, $"🦙 starting again at {percent} % (fit)…");

    /// <summary>Embedded VRAM only's refusal of a load whose allocation failed: with every layer on the GPU, it does not fit (2026-10-01). Pinned.</summary>
    public const string VramDidNotFit = "it does not fit in VRAM with every layer on the GPU, and Embedded VRAM only is on; " + VramAdvice;

    /// <summary>What to lower when a VRAM-only load does not fit.</summary>
    private const string VramAdvice = "set Embedded context length to 0 (fit) or lower it, lower Embedded VRAM budget, " + VramAdviceTail;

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

    /// <summary>
    /// Your catalog's file for a repository is there but isn't a catalog file (2026-12-10, review #30): the install and Forget leave it as it is and
    /// say so, rather than writing over every other build in it.
    /// </summary>
    public static string YourCatalogUnreadable(string file) =>
        $"Your catalog's {file} couldn't be read as a catalog file, so it was left as it is. Fix or remove it, then try again.";

    /// <summary>An install whose merged entry wouldn't load (2026-12-11, review #13): nothing saved, and why.</summary>
    public static string YourCatalogRefused(string problem) =>
        $"Your catalog's entry wouldn't load ({problem}), so nothing was saved.";

    private static string Tail(string tail) => string.IsNullOrWhiteSpace(tail) ? "" : ": " + tail.Trim();
}

/// <summary>
/// What the spill refusal's advice knows of the settings (2026-12-11, plan Item #2): whether the context is at fit, the budget as set and the percent
/// the start used (<see cref="EmbeddedVramBudget.Off"/> for off), the suggestion (<see cref="EmbeddedVramBudget.Suggest"/>), and under <c>fit</c> the
/// percent it started from (Item #3).
/// </summary>
public sealed record VramAdviceHint(bool ContextFit, int Setting, int Percent, int? Suggestion, int? TriedFrom = null);

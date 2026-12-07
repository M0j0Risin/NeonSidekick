using System.Globalization;

namespace NeonSidekick.HuggingFace;

/// <summary>
/// Every user-visible string of <c>/hf</c> and the <c>hf_*</c> tools (2026-12-05, the user's idea: search and browse Hugging Face, and see what
/// fits this PC, without downloading anything). Many are pinned.
/// </summary>
public static class HfText
{
    /// <summary>The pane's title.</summary>
    public const string Title = "🤗 Hugging Face";

    /// <summary>
    /// The list's one tab, holding the sorts (2026-12-06, the user's call: the pane searches GGUF chat models alone; GGUF │ All until then). Its
    /// title is left off the strip (<c>MenuPage.HideLoneTab</c>), so it is never seen.
    /// </summary>
    public const string ListTab = "Models";

    /// <summary>
    /// The sorts, in the order F6 and a click on <c>sorted by …</c> step them (the user's OK, 2026-12-05; hidden sub-tabs on ←/→ until
    /// 2026-12-06), and their names on the wire. Pinned.
    /// </summary>
    public static readonly IReadOnlyList<(string Title, string Wire)> Sorts =
    [
        ("trending", "trendingScore"),
        ("downloads", "downloads"),
        ("likes", "likes"),
        ("new", "createdAt"),
        ("updated", "lastModified"),
    ];

    /// <summary>
    /// The <c>pipeline_tag</c>s the pane and <c>hf_search</c> without <c>all</c> leave out (2026-12-05, the user's OK): speech, pictures, video, audio and embeddings. A closed list, so a
    /// new or missing tag stays shown. Pinned.
    /// </summary>
    public static readonly IReadOnlySet<string> NonChatPipelines = new HashSet<string>(StringComparer.Ordinal)
    {
        "automatic-speech-recognition", "text-to-speech", "text-to-audio", "audio-to-audio", "audio-classification",
        "text-to-image", "image-to-image", "text-to-video", "image-to-video", "unconditional-image-generation",
        "feature-extraction", "sentence-similarity",
    };

    /// <summary>The stems that mark a repo uncensored, in its id or tags. Pinned.</summary>
    public static readonly IReadOnlyList<string> UncensoredStems = ["abliterat", "uncensor", "heretic"];

    /// <summary>
    /// The licenses that read as open (checked live, 2026-12-05: the top 100 GGUF repos had apache-2.0, mit, other, none, cc-by-4.0 and
    /// cc-by-nc-4.0). A closed list: anything else, <c>other</c> and none included, takes ⚖️, even a <c>license_name</c> with "open" in it. Pinned.
    /// </summary>
    public static readonly IReadOnlySet<string> OpenLicenses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "apache-2.0", "mit", "bsd", "bsd-2-clause", "bsd-3-clause", "bsd-3-clause-clear", "isc", "unlicense", "cc0-1.0", "cc-by-4.0", "cc-by-sa-4.0",
        "mpl-2.0", "gpl", "gpl-2.0", "gpl-3.0", "lgpl", "lgpl-2.1", "lgpl-3.0", "agpl-3.0",
    };

    /// <summary>A gated repo: accept its terms on huggingface.co first (the app's lock glyph, as <c>HomeChips.LockedGlyph</c> uses it).</summary>
    public const string GatedGlyph = "🔒";

    /// <summary>In the embedded catalog.</summary>
    public const string CatalogGlyph = "📦";

    /// <summary>
    /// Its catalog model is installed: ✓ (U+2713) since 2026-12-06, the user's pick. ✔ (U+2714) came from the emoji font in Windows Terminal, two
    /// cells where the width math counts one, so the blank after it was eaten (<c>✔installed</c>); ✓ is text, one cell everywhere.
    /// </summary>
    public const string InstalledGlyph = "✓";

    /// <summary>The caption's last line: the capability legend, then the gate mark this pane adds (⚖️ license terms went 2026-12-06, the user's ask). Pinned.</summary>
    public static string ListLegendTail => EmbeddedLlm.EmbeddedLlmText.CapabilityLegend + " · " + GatedGlyph + " gated";

    /// <summary>The search box's caret, which ends its caption row so the completion's ghost can follow it.</summary>
    public const string Caret = "▏";

    /// <summary>The caption's search row, the caret at the end.</summary>
    public static string SearchRow(string typed) => "Search: " + typed + Caret;

    /// <summary>
    /// The caption's search row with the caret at <paramref name="caret"/> (2026-12-06, the user's ask: ←/→ move in the search), clamped to the
    /// text: <c>Search: qwen▏ 27b</c>. At the end it is <see cref="SearchRow(string)"/>, the row the completion's ghost follows. Pure.
    /// </summary>
    public static string SearchRow(string typed, int caret)
    {
        ArgumentNullException.ThrowIfNull(typed);
        caret = Math.Clamp(caret, 0, typed.Length);
        return "Search: " + typed[..caret] + Caret + typed[caret..];
    }

    /// <summary>The counts: <c>14 of 100</c> or <c>50 found</c>, then the sort (2026-12-06: no hidden non-chat count, the user's call).</summary>
    public static string Counts(int shown, int loaded, bool filtered, string sort)
    {
        string count = filtered
            ? shown.ToString(CultureInfo.InvariantCulture) + " of " + loaded.ToString(CultureInfo.InvariantCulture)
            : loaded.ToString(CultureInfo.InvariantCulture) + " found";
        return count + " · " + SortedBy(sort);   // one text with the caption's link (2026-12-06)
    }

    /// <summary>
    /// The counts row before any answer, and the counts' tail: the words a click steps the sort on (2026-12-06, <see cref="App.HfMenu.SortIndex"/>).
    /// </summary>
    public static string SortedBy(string sort) => "sorted by " + sort;

    // ── Placeholder rows ────────────────────────────────────────────────────

    public const string Searching = "Searching Hugging Face…";

    public const string NoLoadedMatch = "No loaded repo matches; searching Hugging Face…";

    /// <summary>An answer with no repos (2026-12-06: no hidden count since the pane searches GGUF chat models alone, the user's call).</summary>
    public static string NothingMatches(string words) => "Nothing on Hugging Face matches \"" + words + "\".";

    /// <summary><c>hf_search</c>'s sort outside the five (review #7: inline in the tool until 2026-12-06). Pinned.</summary>
    public static string BadSort => "sort must be one of: " + string.Join(", ", Sorts.Select(s => s.Title)) + ".";

    /// <summary>The list's ⟳ button (a click; F5 its key).</summary>
    public const string RefreshButton = "⟳ refresh";

    /// <summary>The ghost while a second Tab would swap in the next match (2026-12-05): dim after the caret.</summary>
    public static string CycleGhost(string next) => "  Tab = " + next;

    /// <summary>A repo with no GGUF (the All tab): its files, unmarked.</summary>
    public const string NoGguf = "No GGUF files here; every file:";

    /// <summary>
    /// The Files tab's stop keys, for the cursor's hint (2026-12-06: the quant cursor drawn at last; later that day Enter is the copy's one key,
    /// <c>q</c> retired, the user's ask, the word the button's). Pinned.
    /// </summary>
    public const string FileStopKeys = "Enter = copy · a = ask";

    /// <summary>The list's status line while a repo page loads.</summary>
    public static string Opening(string id) => "Opening " + id + "…";

    // ── Failures ───────────────────────────────────────────────────────────

    public const string TimedOut = "Hugging Face didn't answer in time; F5 tries again.";

    public static string Failed(string detail) => "Hugging Face couldn't be reached" + (detail.Length > 0 ? ": " + detail : "") + ".";

    /// <summary>A failure's detail: an answer that didn't parse (2026-12-06, review #7: these were inline in <c>HfHub</c>).</summary>
    public const string Unreadable = "an answer that couldn't be read";

    /// <summary>A failure's detail: a weight file whose first 64 KB hold no GGUF header.</summary>
    public const string NoGgufHeader = "no GGUF header in the first 64 KB";

    /// <summary>A failure's detail: an API answer past <see cref="HfHub.MaxResponseBytes"/>.</summary>
    public const string TooLarge = "an answer over 8 MB";

    /// <summary>A failure's detail: an HTTP status with no meaning of its own here.</summary>
    public static string HttpStatus(int code) => "HTTP " + code.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// The key sent and refused with a 401 (2026-12-06, review #17: a stale key read as "no such repo"). Pinned.
    /// </summary>
    public const string KeyRefused = "Hugging Face refused the API key: it may be expired or revoked. Set a new one in /tools › Apps › HuggingFace, or clear it.";

    /// <summary>A 401 or 403 to a request that names no repo (a search). Pinned.</summary>
    public const string SearchNotFound = "Hugging Face refused the request.";

    /// <summary><c>hf_card</c>'s lead line. Pinned.</summary>
    public static string CardOf(string id) => id + "'s model card:";

    /// <summary><c>hf_card base: true</c> on a repo that names none. Pinned.</summary>
    public static string NoBaseModel(string id) => id + " names no base model.";

    /// <summary>The Card tab's line under a card cut at its read cap (review #8). Pinned.</summary>
    public const string CardCut = "(the card is longer; it is cut here)";

    /// <summary>429: <c>Hugging Face is limiting requests: try again in 42 s</c>, with the key's note when none is set.</summary>
    public static string RateLimited(int? seconds, bool keySet) =>
        "Hugging Face is limiting requests: try again " + (seconds is { } s ? "in " + s.ToString(CultureInfo.InvariantCulture) + " s" : "shortly")
        + (keySet ? "" : " — a Hugging Face API key raises the limit");

    /// <summary>A missing repo's API answer is a 401, as a private one's is (anonymous callers can't tell them apart).</summary>
    public static string RepoNotFound(string id, bool keySet) =>
        "No such repo, or it's private: " + id + (keySet ? "" : " — a private repo needs the Hugging Face API key");

    public const string BadId = "Not a Hugging Face repo id: use owner/name, letters, digits, '.', '_' and '-'.";

    public const string GatedCard = "Gated: accept its terms on huggingface.co and set the Hugging Face API key to read its card.";

    public const string GatedContext = "gated: context needs the key";

    public const string NoCard = "This repo has no model card.";

    public const string Working = "Working…";

    /// <summary>The thin card's line before the base model's card.</summary>
    public static string BaseCardFollows(string baseId) => "This card is short; the base model's card (" + baseId + ") follows.";

    /// <summary>Headless: the pane needs the screen. Pinned.</summary>
    public const string NotHeadlessError = "/hf's pane runs only in the full-screen app; with Hugging Face tools on, ask the model (hf_search).";

    // ── The search's reading line ──────────────────────────────────────────

    /// <summary>A fit word read where no mark can be given (2026-12-06: for every fit word, <c>fits: no fit marks</c> until then).</summary>
    public const string FitsNoMarks = "fit marks: none here";

    /// <summary>A search cut at the box's length.</summary>
    public static string SearchCut(int max) => "The search was cut to " + max.ToString(CultureInfo.InvariantCulture) + " characters.";

    // ── Completion ─────────────────────────────────────────────────────────

    public const string CompleteLead = "Tab = complete";

    /// <summary><c>fits</c>' note in the pane: the usable VRAM.</summary>
    public static string FitsNote(long usableBytes) => Gib(usableBytes) + " usable";

    /// <summary><c>fits</c>' note in the chat input, which can't read the GPU.</summary>
    public const string FitsNoteFixed = "a quant that fits this GPU";

    public static readonly IReadOnlyList<(string Word, string Note)> Keywords =
    [
        ("fits", FitsNoteFixed),
        ("vision", "reads pictures"),
        ("tools", "calls tools"),
        ("uncensored", "abliterated or uncensored"),
        ("drafter", "drafts for itself"),
        ("open", "an open license"),
        ("nofit", "best quant 🚫 won't fit"),
        ("gated", "🔒 gated repos"),
        ("catalog", "📦 in the embedded catalog"),
        ("installed", "✓ installed here"),
    ];

    /// <summary>
    /// The fit cycle's title for <paramref name="choice"/> (2026-12-06, the user's ask: one button stepping fits → won't fit → any): <c>✅ fits</c>,
    /// <c>🚫 won't fit</c>, <c>✅/🚫 any fit</c>. Pinned.
    /// </summary>
    public static string FitCycleTitle(HfFitChoice choice) => choice switch
    {
        HfFitChoice.Fits => EmbeddedLlm.EmbeddedLlmText.FitGlyph(EmbeddedLlm.FitMark.Fits) + " fits",
        HfFitChoice.NoFit => EmbeddedLlm.EmbeddedLlmText.FitGlyph(EmbeddedLlm.FitMark.WontFit) + " won't fit",
        _ => EmbeddedLlm.EmbeddedLlmText.FitGlyph(EmbeddedLlm.FitMark.Fits) + "/" + EmbeddedLlm.EmbeddedLlmText.FitGlyph(EmbeddedLlm.FitMark.WontFit) + " any fit",
    };

    /// <summary>The "this PC" row's filters (2026-12-06, the user's ask): 📦 catalog and ✓ installed, with the word each puts in. Pinned.</summary>
    public static IReadOnlyList<(string Title, string Word)> HereLegendItems =>
    [
        (CatalogPart, "catalog"),
        (InstalledPart, "installed"),
    ];

    /// <summary>The <c>catalog</c> word's title and its part of the search's reading (2026-12-07, review #6). Pinned.</summary>
    public const string CatalogPart = CatalogGlyph + " catalog";

    /// <summary>The <c>installed</c> word's title and its part of the search's reading (2026-12-07, review #6). Pinned.</summary>
    public const string InstalledPart = InstalledGlyph + " installed";

    /// <summary>
    /// A context figure's suffix (2026-12-07, reviews #6 and #50: one string for <c>hf_repo</c>'s lines, the Running line and <c>/server</c>'s
    /// embedded rows, whose cell is /hf's estimate in /hf's words): <c>132k ctx</c>. Pinned.
    /// </summary>
    public const string CtxSuffix = " ctx";

    /// <summary>Enter on a quant no <c>-hf</c> tag names alone (2026-12-07, review #22): nothing copied. Pinned.</summary>
    public const string NoUniqueTag = "no tag picks this file alone; llama.cpp's -hf would load another";

    /// <summary>A quant's size against the running model's (2026-12-07, review #6): <c>+1.2 GB</c>, <c>−0.4 GB</c> (a minus sign). Pinned.</summary>
    public static string VsRunning(long diff) => (diff >= 0 ? "+" : "−") + Gb(Math.Abs(diff));

    /// <summary>What follows <see cref="VsRunning"/> on an <c>hf_repo</c> line (its column has the heading on the Files tab). Pinned.</summary>
    public const string VsRunningWord = " vs running";

    /// <summary>An <c>hf_repo</c> quant line's catalog part (2026-12-07, review #6): <c>📦 ✓ installed</c> or <c>📦 in the catalog</c>. Pinned.</summary>
    public static string HereNote(bool installed) => CatalogGlyph + (installed ? " " + InstalledPart : " in the catalog");

    /// <summary>
    /// The Files tab's Context heading (2026-12-07, review #6, moved from <c>HfFit.ContextHeading</c>): <c>Context (8-bit KV)</c>,
    /// <c>Context (8-bit KV, 32,768 set)</c>, <c>Context (32,768 set)</c>, or plain <c>Context</c>. Pinned.
    /// </summary>
    public static string ContextHeading(string? precision, string? setWords) =>
        precision is not null ? "Context (" + precision + " KV" + (setWords is null ? "" : ", " + setWords) + ")"
        : setWords is null ? "Context" : "Context (" + setWords + ")";

    /// <summary>
    /// The "this PC" row's text: the fit cycle's title when the rows carry marks (<paramref name="cycle"/>), then <see cref="HereLegendItems"/>, so
    /// the note's text and the button row's titles stay one layout.
    /// </summary>
    public static string HereLegend(string? cycle) =>
        string.Join(" · ", (cycle is null ? [] : new[] { cycle }).Concat(HereLegendItems.Select(i => i.Title)));

    /// <summary>The capability row's items and words, as <see cref="ListLegendTail"/> reads, in its order (⚖️ out since 2026-12-06). Pinned.</summary>
    public static IReadOnlyList<(string Title, string Word)> CapabilityLegendItems =>
    [
        (EmbeddedLlm.EmbeddedLlmText.DrafterGlyph + " drafter", "drafter"),
        (EmbeddedLlm.EmbeddedLlmText.VisionGlyph + " vision", "vision"),
        (EmbeddedLlm.EmbeddedLlmText.ToolsGlyph + " tools", "tools"),
        (EmbeddedLlm.EmbeddedLlmText.UncensoredGlyph + " uncensored", "uncensored"),
        (GatedGlyph + " gated", "gated"),
    ];

    /// <summary>A legend press that would take the search past its length (2026-12-06). Pinned.</summary>
    public static string SearchFull(int max) =>
        "The search is at its " + max.ToString(CultureInfo.InvariantCulture) + " characters: take a word out first.";

    /// <summary>
    /// The owners the completion offers before any rows are loaded: the big quantizers and labs, and three the user follows (HauhauCS's and
    /// TrevorJS's uncensored quants, esatapedico's NVFP4 ones; 2026-12-06), each spelled as the Hub spells it: its owner filter is
    /// case-sensitive (<c>author=hauhaucs</c> finds nothing, checked 2026-12-06).
    /// </summary>
    public static readonly IReadOnlyList<string> Owners =
        ["unsloth", "bartowski", "mradermacher", "lmstudio-community", "ggml-org", "HauhauCS", "esatapedico", "TrevorJS", "Qwen", "google", "meta-llama",
         "mistralai", "microsoft", "nvidia", "openai"];

    /// <summary>The context forms a digit and <c>k</c>/<c>m</c> complete to.</summary>
    public static readonly IReadOnlyList<string> ContextForms = ["32k+", "64k+", "128k+", "256k+", "1m+"];

    /// <summary>The size forms offered after the loaded sizes.</summary>
    public static readonly IReadOnlyList<string> SizeForms = ["<32b", ">7b", "20-40b"];

    // ── The hints ──────────────────────────────────────────────────────────

    /// <summary>The list's hint with nothing typed. Pinned.</summary>
    public const string HintIdle = "Enter = open · type = search · F6 = sort · F5 = refresh · Esc = close";

    /// <summary>The list's hint with a search typed. Pinned.</summary>
    public const string HintTyped = "Enter = open · F6 = sort · F5 = refresh · Backspace = erase · Esc = clear search";

    /// <summary>The list's hint while a completion is offered. Pinned.</summary>
    public const string HintOffer = "Enter = open · Tab = complete · F6 = sort · F5 = refresh · Backspace = erase · Esc = clear search";

    /// <summary>The list's hint in its state.</summary>
    public static string ListHint(bool typed, bool offer) => offer ? HintOffer : typed ? HintTyped : HintIdle;

    // ── The repo page ──────────────────────────────────────────────────────

    public const string FilesTab = "Files";

    public const string CardTab = "Card";

    public const string OpenAction = "open";

    /// <summary>
    /// The Files tab's copy button (2026-12-06, the user's ask: <c>⧉  quant</c> renamed, <c>⧉  id</c> gone): copies the quant under the cursor,
    /// as Enter does. Two spaces after ⧉, which Windows Terminal draws over one. Pinned.
    /// </summary>
    public const string CopyButton = "⧉  copy";

    public const string AskButton = "? ask";

    /// <summary>
    /// The copy's notice (Enter, or <see cref="CopyButton"/>). The Ollama hint only for a bare-label tag (<paramref name="ollama"/>), Ollama's
    /// documented quant form; a longer tag's resolution there is unverified (2026-12-06).
    /// </summary>
    public static string CopiedQuant(string reference, bool ollama) => "Copied " + reference + (ollama ? " (Ollama: put hf.co/ before it)" : "");

    /// <summary>A copy the clipboard refused.</summary>
    public const string CopyFailed = "Could not copy to the clipboard";

    /// <summary>The ask drafts.</summary>
    public static string AskQuant(string id) => "Which quant of " + id + " suits my GPU, and how much context would I get?";

    public static string AskCard(string id) => "Summarize the Hugging Face model card of " + id;

    /// <summary>The ask with the tools off: the model couldn't read the repo.</summary>
    public const string AskOffNotice = "Hugging Face tools is off, so the model can't read the repo: turn it on in /tools › Apps › HuggingFace.";


    /// <summary>The quant families' one-line notes, keyed as <see cref="HfQuants.Families"/> gives them. Pinned.</summary>
    public static readonly IReadOnlyDictionary<string, string> QuantFamilies = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["K"] = "K-quants (Q4_K_M…): the common choice; _S/_M/_L trade size for quality",
        ["I"] = "I-quants (IQ3_XXS…): the best quality at very low bits; can be slower on the CPU",
        ["2"] = "Q2_0/PQ2_0/Q2_G64: 2-bit packs for ternary models; PQ2_0 and Q2_0 need a llama.cpp fork",
        ["0"] = "_0/_1: older and simpler; larger for the quality",
        ["F"] = "BF16/F16: full precision, the reference",
        ["FP4"] = "MXFP4/NVFP4: 4-bit floating point; NVFP4 runs fastest on newer NVIDIA cards",
    };

    /// <summary>
    /// The Files tab's and <c>hf_repo</c>'s context cell for a <see cref="HfQuants.ForkOnly"/> quant, in place of its mark and context (2026-12-07,
    /// the user's pick). Pinned.
    /// </summary>
    public const string ForkOnlyNote = "needs a llama.cpp fork";

    public const string ImatrixNote = "imatrix";

    public const string DynamicNote = "dynamic";

    /// <summary>The Files tab's context header, under a fixed precision.</summary>
    public static string ContextAt(string word) => "context at " + word + " KV";

    /// <summary>The Files tab's context header under <c>fit</c>.</summary>
    public const string ContextEstimated = "context estimated per quant; a start's fit check decides";

    /// <summary>The header under a set <c>Embedded context size</c>.</summary>
    public static string ContextSet(long size) => "context " + size.ToString("N0", CultureInfo.InvariantCulture) + " set";

    /// <summary>The running line: <c>Running: Qwen3.8 27B · Q5_K_M · 21.7 GB · 64k ctx (embedded)</c>.</summary>
    public static string RunningEmbedded(string display, string quant, long bytes, long? context) =>
        "Running: " + display + " · " + quant + " · " + Gb(bytes) + (context is { } c ? " · " + HfRepo.ContextLabel(c) + CtxSuffix : "") + " (embedded)";

    /// <summary>A self-hosted model: its id only, since its size can't be known.</summary>
    public static string RunningOther(string model, string server) => "Running: " + model + " on " + server;

    /// <summary>
    /// The running model's quant: its row's "vs running" cell (blank there before) and the <c>hf_repo</c> line (2026-12-06, the user's ask: no ●,
    /// nothing added to a column). Pinned.
    /// </summary>
    public const string RunningCell = "running";

    /// <summary>The running line's server when none is known.</summary>
    public const string TheServer = "the server";

    /// <summary>The header's catalog note.</summary>
    public static string InCatalog(int quants, bool installed) =>
        CatalogGlyph + " in the catalog" + (quants > 1 ? " (" + quants.ToString(CultureInfo.InvariantCulture) + " quants)" : "") + (installed ? " · " + InstalledGlyph + " installed" : "");

    /// <summary>The page's "other files" line.</summary>
    public static string OtherFiles(int count, long bytes) => FileCount(count) + " · " + Size(bytes);

    /// <summary>A count of files: <c>1 file</c>, <c>4 files</c> (2026-12-06: the Files tab puts the count and the size in their own columns).</summary>
    public static string FileCount(int count) => count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " file" : " files");

    /// <summary>
    /// The Files tab's table heading (2026-12-06, the user's OK): Quant, Size, the context column's heading when there is one, the marks column
    /// (no heading), <c>vs running</c> while an embedded model runs, File. Pinned.
    /// </summary>
    public static IReadOnlyList<string> QuantHeading(string? context, bool vsRunning) =>
        ["Quant", "Size", .. context is null ? Array.Empty<string>() : [context], "", .. vsRunning ? ["vs running"] : Array.Empty<string>(), "File"];

    /// <summary>The side files' names in the Quant column. Pinned.</summary>
    public const string MmprojName = "mmproj";

    public const string DrafterName = "drafter";

    public const string OtherName = "other";

    /// <summary>The mmproj row's note while the projector is counted (<see cref="EmbeddedLlm.EmbeddedFit.CountsProjector"/>).</summary>
    public const string ProjectorCounted = "counted: Embedded vision is on";

    /// <summary>
    /// The drafter row's note while the drafter is counted (2026-12-06, the user's ask: the fit counts it as it counts the projector;
    /// <see cref="EmbeddedLlm.EmbeddedFit.CountsDrafter"/>), the setting named as <c>/settings</c> spells it. Pinned.
    /// </summary>
    public const string DrafterCounted = "counted: Embedded drafter is on";

    /// <summary>The row under the table when some size is an estimate (2026-12-06; the end of the legend's line until then). Pinned.</summary>
    public const string EstimateNote = "~ is an estimate from the parameters";

    /// <summary>The page's parameters part: <c>27B parameters</c>, <c>(from the name)</c> after a count read off the repo's name (review #7).</summary>
    public static string ParamsPart(long count, bool fromName) => HfRepo.ParamsLabel(count) + " parameters" + (fromName ? " (from the name)" : "");

    /// <summary>The page's active parameters part.</summary>
    public static string ActivePart(long count) => HfRepo.ParamsLabel(count) + " active";

    /// <summary>The page's context part.</summary>
    public static string ContextPart(long tokens) => "context " + tokens.ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>The page's popularity parts.</summary>
    public static string DownloadsPart(long count) => "⬇ " + HfRepo.CountLabel(count);

    public static string LikesPart(long count) => "♥ " + HfRepo.CountLabel(count);

    public static string UpdatedPart(DateTimeOffset updated) => "updated " + updated.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>The page's gated part, with the header read's note when the context needs the key.</summary>
    public static string GatedPart(bool contextGated) => GatedGlyph + " gated" + (contextGated ? ": " + GatedContext : "");

    /// <summary>
    /// A license as the page names it: <c>license apache-2.0 (open)</c>, <c>license qwen-community-1.0</c>, <c>no license given</c> (no ⚖️ since
    /// 2026-12-06, the user's ask).
    /// </summary>
    public static string LicenseWords(HfRepo repo, Func<string, string> owned)
    {
        ArgumentNullException.ThrowIfNull(repo);
        if (repo.License is null)
        {
            return "no license given";
        }

        if (repo.OpenLicense)
        {
            return "license " + repo.License + " (open)";
        }

        // The license as the owner wrote it, either field, through `owned` (2026-12-06, review #52: a bare license id went out unfenced).
        return "license " + owned(repo.LicenseName is { Length: > 0 } name ? name : repo.License);
    }

    /// <summary>The group's sentence in the system prompt's tool descriptions.</summary>
    public const string PromptNote = "Use hf_search with fits to find models that run on this PC.";

    // ── Sizes ──────────────────────────────────────────────────────────────

    /// <summary>Decimal GB as Hugging Face shows sizes: <c>21.7 GB</c>.</summary>
    public static string Gb(long bytes) => (bytes / 1e9).ToString("0.0", CultureInfo.InvariantCulture) + " GB";

    /// <summary>Binary GiB as the fit marks' VRAM line shows it: <c>31.5 GiB</c>.</summary>
    public static string Gib(long bytes) => (bytes / (double)(1L << 30)).ToString("0.0", CultureInfo.InvariantCulture) + " GiB";

    /// <summary>A small size: <c>24 KB</c>, <c>1.2 MB</c>, else GB.</summary>
    public static string Size(long bytes) => bytes switch
    {
        < 1_000_000 => Math.Max(1, (long)Math.Round(bytes / 1e3)).ToString(CultureInfo.InvariantCulture) + " KB",
        < 1_000_000_000 => (bytes / 1e6).ToString("0.0", CultureInfo.InvariantCulture) + " MB",
        _ => Gb(bytes),
    };
}

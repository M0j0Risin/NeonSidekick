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

    /// <summary>The list's tabs. Pinned.</summary>
    public const string GgufTab = "GGUF";

    public const string AllTab = "All";

    /// <summary>The sort sub-tabs, in strip order (the user's OK, 2026-12-05), and their names on the wire. Pinned.</summary>
    public static readonly IReadOnlyList<(string Title, string Wire)> Sorts =
    [
        ("trending", "trendingScore"),
        ("downloads", "downloads"),
        ("likes", "likes"),
        ("new", "createdAt"),
        ("updated", "lastModified"),
    ];

    /// <summary>
    /// The <c>pipeline_tag</c>s the GGUF tab hides (2026-12-05, the user's OK): speech, pictures, video, audio and embeddings. A closed list, so a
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

    /// <summary>The license mark: terms to read before use.</summary>
    public const string LicenseGlyph = "⚖️";

    /// <summary>A gated repo: accept its terms on huggingface.co first (the app's lock glyph, as <c>HomeChips.LockedGlyph</c> uses it).</summary>
    public const string GatedGlyph = "🔒";

    /// <summary>In the embedded catalog.</summary>
    public const string CatalogGlyph = "📦";

    /// <summary>Its catalog model is installed.</summary>
    public const string InstalledGlyph = "✔";

    /// <summary>The running embedded model's repo, or its quant row.</summary>
    public const string RunningGlyph = "●";

    /// <summary>The caption's last line: the capability legend, then the two marks this pane adds. Pinned.</summary>
    public static string ListLegendTail => EmbeddedLlm.EmbeddedLlmText.CapabilityLegend + " · " + LicenseGlyph + " license terms · " + GatedGlyph + " gated";

    /// <summary>The search box's caret, which ends its caption row so the completion's ghost can follow it.</summary>
    public const string Caret = "▏";

    /// <summary>The caption's search row.</summary>
    public static string SearchRow(string typed) => "Search: " + typed + Caret;

    /// <summary>The counts: <c>14 of 100</c> or <c>50 found</c>, the hidden non-chat repos, the sort.</summary>
    public static string Counts(int shown, int loaded, bool filtered, int hidden, string sort)
    {
        string count = filtered
            ? shown.ToString(CultureInfo.InvariantCulture) + " of " + loaded.ToString(CultureInfo.InvariantCulture)
            : loaded.ToString(CultureInfo.InvariantCulture) + " found";
        return count + (hidden > 0 ? " · " + hidden.ToString(CultureInfo.InvariantCulture) + " non-chat hidden" : "") + " · sorted by " + sort;
    }

    // ── Placeholder rows ────────────────────────────────────────────────────

    public const string Searching = "Searching Hugging Face…";

    public const string NoLoadedMatch = "No loaded repo matches; searching Hugging Face…";

    /// <summary>An answer with no repos, with the GGUF tab's hidden count.</summary>
    public static string NothingMatches(string words, int hidden) =>
        "Nothing on Hugging Face matches \"" + words + "\"." + (hidden > 0 ? " · " + hidden.ToString(CultureInfo.InvariantCulture) + " non-chat hidden: see the All tab" : "");

    /// <summary>The list's ⟳ button (a click; F5 its key).</summary>
    public const string RefreshButton = "⟳ refresh";

    /// <summary>The ghost while a second Tab would swap in the next match (2026-12-05): dim after the caret.</summary>
    public static string CycleGhost(string next) => "  Tab = " + next;

    /// <summary>The Quants tab's line when no other GGUF names the base model.</summary>
    public static string NoSiblings(string baseId) => "No GGUF repo names " + baseId + " as its base model.";

    /// <summary>A repo with no GGUF (the All tab): its files, unmarked.</summary>
    public const string NoGguf = "No GGUF files here; every file:";

    /// <summary>The Files tab's stop keys, for the hint.</summary>
    public const string FileStopKeys = "q = copy quant · a = ask";

    /// <summary>The Quants tab's stop keys, for the hint.</summary>
    public const string SiblingStopKeys = "Enter = open";

    /// <summary>The list's status line while a repo page loads.</summary>
    public static string Opening(string id) => "Opening " + id + "…";

    // ── Failures ───────────────────────────────────────────────────────────

    public const string TimedOut = "Hugging Face didn't answer in time; F5 tries again.";

    public static string Failed(string detail) => "Hugging Face couldn't be reached" + (detail.Length > 0 ? ": " + detail : "") + ".";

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

    public const string FitsNoMarks = "fits: no fit marks";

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
    ];

    /// <summary>The owners the completion offers before any rows are loaded: the big quantizers and labs.</summary>
    public static readonly IReadOnlyList<string> Owners =
        ["unsloth", "bartowski", "mradermacher", "lmstudio-community", "ggml-org", "Qwen", "google", "meta-llama", "mistralai", "microsoft", "nvidia", "openai"];

    /// <summary>The context forms a digit and <c>k</c>/<c>m</c> complete to.</summary>
    public static readonly IReadOnlyList<string> ContextForms = ["32k+", "64k+", "128k+", "256k+", "1m+"];

    /// <summary>The size forms offered after the loaded sizes.</summary>
    public static readonly IReadOnlyList<string> SizeForms = ["<32b", ">7b", "20-40b"];

    // ── The hints ──────────────────────────────────────────────────────────

    /// <summary>The list's hint with nothing typed. Pinned.</summary>
    public const string HintIdle = "Enter = open · type = search · ←/→ sort · Tab = GGUF/all · F5 = refresh · Esc = close";

    /// <summary>The list's hint with a search typed. Pinned.</summary>
    public const string HintTyped = "Enter = open · ←/→ sort · Tab = GGUF/all · F5 = refresh · Backspace = erase · Esc = clear search";

    /// <summary>The list's hint while a completion is offered (F5 left out: it would make 119 cells, the limit). Pinned.</summary>
    public const string HintOffer = "Enter = open · Tab = complete · ←/→ sort · Shift+Tab = GGUF/all · Backspace = erase · Esc = clear search";

    /// <summary>The list's hint in its state.</summary>
    public static string ListHint(bool typed, bool offer) => offer ? HintOffer : typed ? HintTyped : HintIdle;

    // ── The repo page ──────────────────────────────────────────────────────

    public const string FilesTab = "Files";

    public const string QuantsTab = "Quants";

    public const string CardTab = "Card";

    public const string OpenAction = "open";

    public const string CopyIdAction = "copy id";

    public const string CopyQuantButton = "⧉ copy quant";

    public const string AskButton = "? ask";

    /// <summary>The <c>q</c> copy's notice.</summary>
    public static string CopiedQuant(string reference) => "Copied " + reference + " (Ollama: put hf.co/ before it)";

    public static string CopiedId(string id) => "Copied " + id;

    /// <summary>A copy the clipboard refused.</summary>
    public const string CopyFailed = "Could not copy to the clipboard";

    /// <summary>The ask drafts.</summary>
    public static string AskQuant(string id) => "Which quant of " + id + " suits my GPU, and how much context would I get?";

    public static string AskCard(string id) => "Summarize the Hugging Face model card of " + id;

    /// <summary>The ask with the tools off: the model couldn't read the repo.</summary>
    public const string AskOffNotice = "Hugging Face tools is off, so the model can't read the repo: turn it on in /tools › Apps › HuggingFace.";

    /// <summary>The Quants tab's lead line.</summary>
    public static string EveryGgufOf(string baseId, int count) =>
        "Every GGUF of " + baseId + " · " + count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " repo" : " repos") + " · sorted by downloads";

    public const string ThisOne = "(this one)";

    /// <summary>The quant families' one-line notes, keyed as <see cref="HfQuants.Families"/> gives them. Pinned.</summary>
    public static readonly IReadOnlyDictionary<string, string> QuantFamilies = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["K"] = "K-quants (Q4_K_M…): the common choice; _S/_M/_L trade size for quality",
        ["I"] = "I-quants (IQ3_XXS…): the best quality at very low bits; can be slower on the CPU",
        ["0"] = "_0/_1: older and simpler; larger for the quality",
        ["F"] = "BF16/F16: full precision, the reference",
        ["FP4"] = "MXFP4/NVFP4: 4-bit floating point; NVFP4 runs fastest on newer NVIDIA cards",
    };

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
        "Running: " + display + " · " + quant + " · " + Gb(bytes) + (context is { } c ? " · " + HfRepo.ContextLabel(c) + " ctx" : "") + " (embedded)";

    /// <summary>A self-hosted model: its id only, since its size can't be known.</summary>
    public static string RunningOther(string model, string server) => "Running: " + model + " on " + server;

    public const string RunningRow = "● running";

    /// <summary>The header's catalog note.</summary>
    public static string InCatalog(int quants, bool installed) =>
        CatalogGlyph + " in the catalog" + (quants > 1 ? " (" + quants.ToString(CultureInfo.InvariantCulture) + " quants)" : "") + (installed ? " · " + InstalledGlyph + " installed" : "");

    /// <summary>The page's "other files" line.</summary>
    public static string OtherFiles(int count, long bytes) =>
        count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " file" : " files") + " · " + Size(bytes);

    /// <summary>A license as the page names it: <c>apache-2.0 (open)</c>, <c>⚖️ qwen-community-1.0</c>, <c>⚖️ no license given</c>.</summary>
    public static string LicenseWords(HfRepo repo, Func<string, string> owned)
    {
        ArgumentNullException.ThrowIfNull(repo);
        if (repo.License is null)
        {
            return LicenseGlyph + " no license given";
        }

        if (repo.OpenLicense)
        {
            return "license " + repo.License + " (open)";
        }

        return LicenseGlyph + " license " + (repo.LicenseName is { Length: > 0 } name ? owned(name) : repo.License);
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

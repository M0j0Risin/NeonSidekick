using System.Globalization;
using NeonSidekick.EmbeddedLlm;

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
    /// The list's title while a repo's page is read (2026-12-08, review fix #112: the "Opening …" line went 2026-12-07, and the pane looked
    /// frozen): the sign sits in the title's row, so it takes none of the list's. Pinned.
    /// </summary>
    public const string OpeningTitle = Title + " · opening…";

    /// <summary>
    /// The list's one tab, holding the sorts (2026-12-06, the user's call: the pane searches GGUF chat models alone; GGUF │ All until then). Its
    /// title is left off the strip (<c>MenuPage.HideLoneTab</c>), so it is never seen.
    /// </summary>
    public const string ListTab = "Models";

    /// <summary>
    /// The sorts, in the order Alt+O (F6 until 2026-12-13) and a click on <c>sorted by …</c> step them (the user's OK, 2026-12-05; hidden sub-tabs on ←/→ until
    /// 2026-12-06), and their names on the wire. The first is the default: downloads since 2026-12-07 (the user's call: the rows show the
    /// downloads count, so the order matches the figure; trending until then). <see cref="RepoSort"/> and <see cref="ModelSort"/> came last on
    /// 2026-12-08 (P8 Items #4 and #5, the user's asks): A→Z by the id and by the name after the slash, both asking the server by downloads and
    /// sorted here (<see cref="HfSearch.SortLocally"/>), since the Hub's own <c>sort=id</c> leads with junk ids. Seven sorts. Pinned.
    /// </summary>
    public static readonly IReadOnlyList<(string Title, string Wire)> Sorts =
    [
        ("downloads", "downloads"),
        ("trending", "trendingScore"),
        ("likes", "likes"),
        ("new", "createdAt"),
        ("updated", "lastModified"),
        (RepoSort, "downloads"),
        (ModelSort, "downloads"),
    ];

    /// <summary>What a sort typed in the search starts with (2026-12-30, the user's ask: <c>catalog sort:repo</c>), one of <see cref="Sorts"/>' titles after it. Pinned.</summary>
    public const string SortPrefix = "sort:";

    /// <summary>The sort titled <paramref name="title"/> (case ignored), or null: the one lookup of the search, the pane and <c>hf_search</c>.</summary>
    public static (string Title, string Wire)? SortNamed(string? title)
    {
        foreach (var sort in Sorts)
        {
            if (string.Equals(sort.Title, title, StringComparison.OrdinalIgnoreCase))
            {
                return sort;
            }
        }

        return null;
    }

    /// <summary>The sort A→Z by the whole id, owner first (2026-12-08, P8 Item #4, the user's ask). Pinned.</summary>
    public const string RepoSort = "repo";

    /// <summary>The sort A→Z by the name after the slash, so one model's builds sit together across owners (2026-12-08, P8 Item #5). Pinned.</summary>
    public const string ModelSort = "model";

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

    /// <summary>The stems that mark a repo uncensored, in its id or tags: <see cref="EmbeddedLlm.EmbeddedModelCatalog.UncensoredStems"/>, their one home since 2026-12-10.</summary>
    public static IReadOnlyList<string> UncensoredStems => EmbeddedLlm.EmbeddedModelCatalog.UncensoredStems;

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

    /// <summary>
    /// The caption's last line, <see cref="CapabilityLegendItems"/>' titles while <paramref name="lit"/> words are on, so the note's text and the button row stay one
    /// layout (⚖️ license terms went 2026-12-06, the user's ask). Pinned.
    /// </summary>
    public static string ListLegendTail(IReadOnlySet<string> lit, bool keySet = true) => string.Join(" · ", CapabilityLegendItems(lit, keySet).Select(i => i.Title));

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

    /// <summary>
    /// An answer whose <paramref name="listed"/> repos the words applied here all dropped (2026-12-30: "Nothing on Hugging Face matches" was untrue of it, the app
    /// having looked at one page alone). Pinned.
    /// </summary>
    public static string NoneOfListed(int listed, string words) => listed == 1
        ? "The one repo Hugging Face listed doesn't match \"" + words + "\"."
        : "None of the " + listed.ToString(CultureInfo.InvariantCulture) + " repos Hugging Face listed matches \"" + words + "\".";

    /// <summary>The empty list's sentence for an answer with <paramref name="listed"/> repos: <see cref="NothingMatches"/> with none, else <see cref="NoneOfListed"/>.</summary>
    public static string EmptyAnswer(int listed, string words) => listed == 0 ? NothingMatches(words) : NoneOfListed(listed, words);

    /// <summary><c>hf_search</c>'s sort outside the seven (review #7: inline in the tool until 2026-12-06). Pinned.</summary>
    public static string BadSort => "sort must be one of: " + string.Join(", ", Sorts.Select(s => s.Title)) + ".";

    /// <summary>The list's ⟳ button (a click; Alt+R its key since 2026-12-13, F5 until then).</summary>
    public const string RefreshButton = "⟳ refresh";

    /// <summary>The ghost while a second Tab would swap in the next match (2026-12-05): dim after the caret.</summary>
    public static string CycleGhost(string next) => "  Tab = " + next;

    /// <summary>A repo with no GGUF (the All tab): its files, unmarked.</summary>
    public const string NoGguf = "No GGUF files here; every file:";

    /// <summary>
    /// The Files tab's stop keys, for the cursor's hint (2026-12-06: the quant cursor drawn at last; later that day Enter is the copy's one key,
    /// <c>q</c> retired, the user's ask, the word the button's). Pinned.
    /// </summary>
    public const string FileStopKeys = "Enter = open · Alt + i install · a ask · k KV · b budget · o open";   // the settings row and open since 2026-12-09 (Items #10, #15); no VRAM only since 2026-12-10

    // ── Failures ───────────────────────────────────────────────────────────

    public const string TimedOut = "Hugging Face didn't answer in time; Alt+R tries again.";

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

    /// <summary>A weight file's path with a <c>.</c> or <c>..</c> part (2026-12-08, review fix #106: it read <see cref="BadId"/>). Pinned.</summary>
    public const string BadPath = "Not a file in the repo: a path may not have a '.' or '..' part.";

    /// <summary>A card that can't be read because its repository is gated: with a key set, only the terms are missing (2026-12-31: it always asked for the key).</summary>
    public static string GatedCard(bool keySet) => keySet
        ? "Gated: accept its terms on huggingface.co to read its card."
        : "Gated: accept its terms on huggingface.co and set HuggingFace › Access token to read its card.";

    public const string GatedContext = "gated: context needs the key";

    /// <summary>The same with a key set (2026-12-31, the user's screenshot: a token was saved, and the page said it needs the key).</summary>
    public const string GatedTerms = "gated: accept its terms on huggingface.co";

    public const string NoCard = "This repo has no model card.";

    public const string Working = "Working…";

    /// <summary>The thin card's line before the base model's card.</summary>
    public static string BaseCardFollows(string baseId) => "This card is short; the base model's card (" + baseId + ") follows.";

    /// <summary>Headless: the pane needs the screen. Pinned.</summary>
    public const string NotHeadlessError = "/hf's pane runs only in the full-screen app; with Hugging Face tools on, ask the model (hf_search).";

    // ── The search's reading line ──────────────────────────────────────────

    /// <summary>A search cut at the box's length.</summary>
    public static string SearchCut(int max) => "The search was cut to " + max.ToString(CultureInfo.InvariantCulture) + " characters.";

    // The reading line's parts (2026-12-08, review fix #93: inline in HfSearch.Reading until then). Pinned by HfSearchTests.

    /// <summary>The plain words: <c>words qwen coder</c>.</summary>
    public static string ReadingWords(IEnumerable<string> words) => "words " + string.Join(' ', words);

    /// <summary>An exclusion: <c>not abliterated</c>.</summary>
    public static string ReadingNot(string word) => word.Contains(' ', StringComparison.Ordinal) ? "not \"" + word + "\"" : "not " + word;   // a phrase quoted (review #21)

    /// <summary>A drafter kind (2026-12-12): <c>⚡ dflash</c>, beside the <c>⚡ drafter</c> the legend's word reads as.</summary>
    public static string ReadingDraftKind(string kind) => EmbeddedLlm.EmbeddedLlmText.DrafterGlyph + " " + kind;

    /// <summary>A repo's drafter kinds on the band and its page (2026-12-12): <c>drafter: mtp, dflash</c>.</summary>
    public static string DraftKindsPart(IEnumerable<string> kinds) => "drafter: " + string.Join(", ", kinds);

    /// <summary>A sort typed that isn't one (2026-12-30): <c>no sort "foo"</c>; the list keeps the default order.</summary>
    public static string ReadingBadSort(string word) => "no sort \"" + word + "\"";

    /// <summary>The owner: <c>owner unsloth</c>.</summary>
    public static string ReadingOwner(string owner) => "owner " + owner;

    /// <summary>The quant words: <c>quant Q4 or Q5_K_M</c>.</summary>
    public static string ReadingQuants(IEnumerable<string> quants) => "quant " + string.Join(" or ", quants);

    /// <summary>The size word: <c>20-40b parameters</c>.</summary>
    public static string ReadingSize(string size) => size + " parameters";

    /// <summary>The context word: <c>128k+ context</c>.</summary>
    public static string ReadingContext(string context) => context + " context";

    /// <summary>
    /// The <c>open</c> word's reading, and <c>hf_search</c>'s line for an open license (one string for both, 2026-12-08, review fixes #93 and #136).
    /// </summary>
    public const string OpenLicenseWords = "open license";

    /// <summary>
    /// A capability's title by its word (<c>vision</c> → <c>👁️ vision</c>): the reading line names it as the legend does. <c>uncensored</c> and <c>aligned</c> by
    /// their own titles, never <see cref="AllTitle"/>, which is the button's alone (2026-12-30).
    /// </summary>
    public static string CapabilityTitle(string word) => word switch
    {
        UncensoredWord => UncensoredTitle,
        AlignedWord => AlignedTitle,
        _ => CapabilityLegendItems(NoneLit).First(i => i.Word == word).Title,
    };

    // ── Completion ─────────────────────────────────────────────────────────

    public const string CompleteLead = "Tab = complete";

    /// <summary>A completion's count note (2026-12-08, review fix #93: inline in HfComplete): <c>in 1 row</c>, <c>in 31 rows</c>.</summary>
    public static string InRows(int count) => "in " + count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " row" : " rows");

    /// <summary>A quant label's count note: <c>in 1 repo</c>, <c>in 12 repos</c> (review fix #93).</summary>
    public static string InRepos(int count) => "in " + count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " repo" : " repos");

    /// <summary>A context form's note (<c>128k+  context</c>; review fix #93).</summary>
    public const string ContextNote = "context";

    /// <summary>A sort's note in the completion (2026-12-30), for the two whose names don't say it; else empty.</summary>
    public static string SortNote(string title) => title switch
    {
        RepoSort => "A→Z by owner/name",
        ModelSort => "A→Z by model name",
        _ => "",
    };

    /// <summary>The keywords the completion offers, with their notes (<c>fits</c> and <c>nofit</c> gone on 2026-12-07, the user's call).</summary>
    public static readonly IReadOnlyList<(string Word, string Note)> Keywords =
    [
        ("vision", "reads pictures"),
        ("tools", "calls tools"),
        (UncensoredWord, "abliterated or uncensored"),
        (AlignedWord, "not uncensored"),    // 2026-12-30, the user's word for the reverse
        ("drafter", "drafts for itself"),
        ("mtp", "an MTP drafter"),          // the drafter kinds (2026-12-12, the user's ask), HfQuants.DraftKinds' order
        ("dflash", "a DFlash drafter"),
        ("eagle3", "an EAGLE-3 drafter"),
        ("dspark", "a DSpark drafter"),
        ("open", "an open license"),
        ("gated", "🔒 gated repos"),
        ("catalog", "📦 in the embedded catalog"),
        ("installed", "✓ installed here"),
    ];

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
    /// A context figure's suffix (2026-12-07, reviews #6 and #50): <c>132k ctx</c>, on <c>hf_repo</c>'s lines and the Running line alone, which
    /// have no Context heading over them. The Files tab's column and <c>/server</c>'s embedded rows dropped it on 2026-12-08 (P8 Item #8, the
    /// user's ask: the heading already says Context). Pinned.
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
    /// The Files tab's Context heading (2026-12-07, review #6, moved from <c>HfFit.ContextHeading</c>): <c>Context (8-bit)</c>,
    /// <c>Context (8-bit, 32,768 set)</c>, <c>Context (32,768 set)</c>, or plain <c>Context</c>. No <c>KV</c> since 2026-12-09 (Item #10, the user's ask:
    /// the KV button sits right above it). Pinned.
    /// </summary>
    public static string ContextHeading(string? precision, string? setWords) =>
        precision is not null ? "Context (" + precision + (setWords is null ? "" : ", " + setWords) + ")"
        : setWords is null ? "Context" : "Context (" + setWords + ")";

    /// <summary>
    /// The "this PC" row's text: <see cref="HereLegendItems"/> (the fit cycle's title led them until 2026-12-07, the user's call), so the note's
    /// text and the button row's titles stay one layout.
    /// </summary>
    public static string HereLegend() => string.Join(" · ", HereLegendItems.Select(i => i.Title));

    /// <summary>The words of the legend's three-step button (2026-12-30, the user's ask: list the normal repos too, not only the uncensored). Pinned.</summary>
    public const string UncensoredWord = "uncensored";

    /// <summary>The reverse of <see cref="UncensoredWord"/>: repos without the ⛓️‍💥 mark. The user's word; never "censored". Pinned.</summary>
    public const string AlignedWord = "aligned";

    /// <summary>The three-step button with neither word on: every repo. A title alone, never a search word. The user's glyphs, all three. Pinned.</summary>
    public const string AllTitle = "🌗 all";

    /// <summary>See <see cref="AllTitle"/>: the button, and the reading line, with <see cref="UncensoredWord"/> on. Pinned.</summary>
    public const string UncensoredTitle = EmbeddedLlm.EmbeddedLlmText.UncensoredGlyph + " " + UncensoredWord;

    /// <summary>See <see cref="AllTitle"/>: with <see cref="AlignedWord"/> on. Pinned.</summary>
    public const string AlignedTitle = "⛓️ " + AlignedWord;

    /// <summary>The titles the three-step button takes, in its steps' order.</summary>
    public static IReadOnlyList<string> UncensoredSteps { get; } = [AllTitle, UncensoredTitle, AlignedTitle];

    private static readonly IReadOnlySet<string> NoneLit = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>
    /// The capability row's items and words, in <see cref="ListLegendTail"/>'s order (⚖️ out since 2026-12-06), the three-step button's title the one for the
    /// <paramref name="lit"/> words (<see cref="HfSearch.Lit"/>). 🔒 gated last, left out while no access token is in force
    /// (<paramref name="keySet"/>, 2026-12-31, the user's pick): without one none of them can be installed. Typed, the word filters all the same. Pinned.
    /// </summary>
    public static IReadOnlyList<(string Title, string Word)> CapabilityLegendItems(IReadOnlySet<string> lit, bool keySet = true) =>
    [
        (EmbeddedLlm.EmbeddedLlmText.DrafterGlyph + " drafter", "drafter"),
        (EmbeddedLlm.EmbeddedLlmText.VisionGlyph + " vision", "vision"),
        (EmbeddedLlm.EmbeddedLlmText.ToolsGlyph + " tools", "tools"),
        (lit.Contains(UncensoredWord) ? UncensoredTitle : lit.Contains(AlignedWord) ? AlignedTitle : AllTitle, UncensoredWord),
        .. keySet ? new[] { (GatedGlyph + " gated", "gated") } : [],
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
    public const string HintIdle = "Enter = open · type = search · Alt + o sort · r refresh · Esc = close";

    /// <summary>The list's hint with a search typed. Pinned.</summary>
    public const string HintTyped = "Enter = open · Alt + o sort · r refresh · Backspace = erase · Esc = clear search";

    /// <summary>The list's hint while a completion is offered. Pinned.</summary>
    public const string HintOffer = "Enter = open · Tab = complete · Alt + o sort · r refresh · Backspace = erase · Esc = clear search";

    /// <summary>The list's hint in its state.</summary>
    public static string ListHint(bool typed, bool offer) => offer ? HintOffer : typed ? HintTyped : HintIdle;

    // ── The repo page ──────────────────────────────────────────────────────

    public const string FilesTab = "Files";

    public const string CardTab = "Card";

    public const string OpenAction = "open";

    /// <summary>
    /// The repo page's open button (2026-12-13, the user's ask: every action but open had a glyph): <c>/plan</c>'s ↗ (<see cref="Plans.PlanText.OpenButton"/>),
    /// one cell; the hint's word stays <see cref="OpenAction"/>. Pinned.
    /// </summary>
    public const string OpenButton = "↗ open";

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

    /// <summary>The header's catalog note: "📦 catalog (2 quants)" (2026-12-11, the user's ask: "in the" said nothing). <see cref="HereNote"/>'s quant line keeps "in the catalog", where a bare word after a quant would read as a name.</summary>
    public static string InCatalog(int quants, bool installed) =>
        CatalogGlyph + " catalog" + (quants > 1 ? " (" + quants.ToString(CultureInfo.InvariantCulture) + " quants)" : "") + (installed ? " · " + InstalledGlyph + " installed" : "");

    /// <summary>The page's "other files" line.</summary>
    public static string OtherFiles(int count, long bytes) => FileCount(count) + " · " + Size(bytes);

    /// <summary>A count of files: <c>1 file</c>, <c>4 files</c> (2026-12-06: the Files tab puts the count and the size in their own columns).</summary>
    public static string FileCount(int count) => count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " file" : " files");

    /// <summary>
    /// The Files tab's table heading (2026-12-06, the user's OK): Quant, Size, the context column's heading when there is one, the marks column
    /// (no heading), File; <c>vs running</c> went on 2026-12-09 (Item #9, the user's call: the marks and the context say it). Pinned.
    /// </summary>
    public static IReadOnlyList<string> QuantHeading(string? context) =>
        ["Quant", "Size", .. context is null ? Array.Empty<string>() : [context], "", "File"];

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

    /// <summary>
    /// The page's parameters part: <c>27B parameters</c>, <c>(from the name)</c> after a count read off the repo's name (review #7), <c>(the name
    /// says 35B)</c> after a header's count well past the name's (<see cref="HfRepo.NamedParams"/>, 2026-12-12).
    /// </summary>
    public static string ParamsPart(long count, bool fromName, long? named = null) =>
        HfRepo.ParamsLabel(count) + " parameters" + (fromName ? " (from the name)" : "") + (named is { } n ? " (the name says " + HfRepo.ParamsLabel(n) + ")" : "");

    /// <summary><c>hf_search</c>'s and the footer's quant range part: <c>quants Q4_K_M–Q8_0</c> (2026-12-08, review fix #78: inline until then).</summary>
    public static string QuantsPart(string range) => "quants " + range;

    /// <summary><c>hf_repo</c>'s base model part: <c>base Qwen/Qwen3-8B</c> (review fix #136).</summary>
    public static string BasePart(string baseModel) => "base " + baseModel;

    /// <summary>The fit legend with no embedded service (2026-12-08, review fix #120: inline in HfReport.Legend). Pinned.</summary>
    public const string NoFitMarks = "No fit marks: there is no embedded model support here.";

    /// <summary>The fit legend's GPU part: <c>GPU 31.5 GiB</c> (review fix #120).</summary>
    public static string GpuPart(long bytes) => "GPU " + Gib(bytes);

    /// <summary>
    /// The fit legend: the marks, the GPU, and <see cref="EstimateNote"/> after a semicolon when <paramref name="estimateNote"/> (<c>hf_repo</c>'s
    /// line; the Files tab has it as a row of its own). Review fix #120.
    /// </summary>
    public static string FitLegend(string marks, long gpuBytes, bool estimateNote) =>
        marks + " · " + GpuPart(gpuBytes) + (estimateNote ? "; " + EstimateNote : "");

    /// <summary>
    /// <c>hf_search</c>'s lead (2026-12-08, review fixes #87 and #136): <c>Hugging Face, 14 of 100 repos for «q», sorted by downloads:</c>, or
    /// past <see cref="HfReport.MaxToolRows"/> <c>Hugging Face, first 20 of 64 matching (100 loaded) for «q», sorted by downloads:</c>, so the
    /// count never claims more lines than follow. <paramref name="query"/> comes fenced. Pinned.
    /// </summary>
    public static string SearchLead(int listed, int matching, int loaded, string query, string sort) =>
        "Hugging Face, " + (listed < matching
            ? "first " + listed.ToString(CultureInfo.InvariantCulture) + " of " + matching.ToString(CultureInfo.InvariantCulture) + " matching ("
                + loaded.ToString(CultureInfo.InvariantCulture) + " loaded)"
            : matching.ToString(CultureInfo.InvariantCulture) + " of " + loaded.ToString(CultureInfo.InvariantCulture) + " repos")
        + " for " + query + ", sorted by " + sort + ":";

    /// <summary><c>hf_search</c>'s line under a lead with no repos (review fix #136). Pinned.</summary>
    public const string NoneListed = "(none)";

    /// <summary><c>hf_search</c>'s line for a license that isn't open (review fix #136).</summary>
    public const string LicenseTerms = "license terms";

    /// <summary>A license the card doesn't give: <c>hf_search</c>'s line and <see cref="LicenseWords"/> (review fix #136: written twice).</summary>
    public const string NoLicense = "no license given";

    /// <summary><c>hf_search</c>'s line for an installed catalog repo (review fix #136).</summary>
    public const string InstalledHere = "installed here";

    /// <summary><c>hf_search</c>'s and the footer's line for a catalog repo (review fix #136).</summary>
    public const string InEmbeddedCatalog = "in the embedded catalog";

    // ── The install from /hf (2026-12-09, Item #18) ──

    /// <summary>A gated repository's files, with no access token in force (2026-12-31; "can't be installed from here" until then). Pinned.</summary>
    public const string GatedNoToken = "this model is gated: accept its terms on huggingface.co, then set HuggingFace › Access token in /tools";

    /// <summary>The same with a token Hugging Face knows but won't let in. Pinned.</summary>
    public const string GatedNoAccess = "this model is gated: accept its terms on huggingface.co, with a token that may read gated repositories";

    /// <summary>The same with a token Hugging Face doesn't know. Pinned.</summary>
    public const string GatedTokenRefused = "this model is gated, and Hugging Face refused your token: set a new HuggingFace › Access token in /tools";

    /// <summary>The sentence for a gated file's refusal, on the install and in its download; null for a failure that isn't one.</summary>
    public static string? GatedRefusal(HfFailure failure, bool keySet) => failure switch
    {
        HfFailure.Gated => keySet ? GatedNoAccess : GatedNoToken,
        HfFailure.KeyRefused => GatedTokenRefused,
        _ => null,
    };

    /// <summary>The uncatalogued quant's row after a gated refusal (2026-12-31): the repository's page, where its terms are. Pinned.</summary>
    public const string OpenTermsRow = "Open on huggingface.co (its terms are there)";

    /// <summary>The answer named no commit to pin. Pinned.</summary>
    public const string InstallNoRevision = "Hugging Face gave no commit to pin; open the repo again";

    /// <summary>A quant a catalog holds: Install only on its page serves it. Pinned.</summary>
    public const string InstallCatalogued = "already in a catalog: Enter opens its page";

    /// <summary>A weights file without a size or SHA-256 (not stored in LFS). Pinned.</summary>
    public const string InstallNoHash = "a weights file has no SHA-256 to check a download against";

    /// <summary>A projector or drafter picked without a size or SHA-256 (2026-12-10, review #10): named, since the weights' line says weights.</summary>
    public static string InstallSideNoHash(string file) => file + " has no SHA-256 to check a download against";

    /// <summary>A quant only a llama.cpp fork runs (2026-12-10, review #52): the app's runtime can't load it.</summary>
    public const string InstallForkOnly = "this quant " + ForkOnlyNote + ", which the app doesn't run";

    /// <summary>An NVFP4 build on a Mac (2026-12-10, review #64): the built-in catalog leaves these out there too.</summary>
    public const string InstallNvfp4OnMac = "an NVFP4 build doesn't run on a Mac";

    /// <summary>A build whose weights a built-in model already has (2026-12-10, review #31): your catalog would leave it out at load.</summary>
    public const string InstallBuiltInWeights = "these weights are a built-in model's: open it from the embedded catalog";

    /// <summary>The Files tab's install button (Alt+I) and the review page's own. Pinned.</summary>
    public const string InstallButton = InstallGlyph + " install";

    /// <summary>The install's arrow, the embedded catalog's <c>show: uninstalled</c> too (2026-12-31). Pinned.</summary>
    public const string InstallGlyph = "⬇";

    public const char InstallKey = 'i';

    /// <summary>The review page's install key: a bare letter, since the page has no filter (Item #11's rule).</summary>
    public const char InstallPageKey = 'i';

    /// <summary>The review page's crumb. Pinned.</summary>
    public const string InstallTitle = "Install";

    /// <summary>The review page's hint. Pinned.</summary>
    public const string InstallKeys = "Enter = change · i = install · Esc = cancel";

    /// <summary>The review page's band: the id the entry gets. Pinned.</summary>
    public static string InstallBand(string id) => "id " + id + " · unique in both catalogs";

    /// <summary>The review page's row labels and their width. Pinned.</summary>
    public const int InstallLabelWidth = 12;

    public const string NameRow = "Name";

    public const string NameNote = "how your lists show it";

    public const string WeightsRow = "Weights";

    public const string VisionRow = "Vision";

    public const string DrafterRow = "Drafter";

    public const string SamplingRow = "Sampling";

    public const string CancelRow = "cancel";

    /// <summary>The pickers' none rows. Pinned.</summary>
    public const string VisionNone = "none (text only: no 👁️, pictures can't be read)";

    public const string DrafterNone = "none (no speed-up, nothing to download)";

    /// <summary>A second quant's Vision, Drafter and Sampling (2026-12-11, review #5): the repository's builds share them, so they show locked. Pinned.</summary>
    public const string SharedNote = "shared with this repo's builds in your catalog";

    /// <summary>A shared projector or drafter <c>_shared</c> holds already: it downloads nothing. Pinned.</summary>
    public const string OnDisk = "already on disk";

    /// <summary>The Sampling picker's mark on what the chain found. Pinned.</summary>
    public const string FoundWord = "found";

    /// <summary>The review page's fit line: the mark and its word, the load against the GPU. Pinned.</summary>
    public static string InstallFitLine(FitMark? mark, long needs, long? gpu) =>
        (mark is { } m ? EmbeddedLlmText.FitGlyph(m) + " " + EmbeddedLlmText.FitMarkWord(m) + " · " : "")
        + Speech.ModelStore.SizeLabel(needs) + (gpu is { } g ? " of " + Gib(g) : "") + " with what Vision and Drafter add"
        + (mark == FitMark.WontFit ? " · Install asks before downloading" : "");

    /// <summary>The review page's download line: what isn't on disk yet, where, and the drive's free space. Pinned.</summary>
    public static string InstallDownloadLine(long download, string folder, long? free) =>
        "Download " + Speech.ModelStore.SizeLabel(download) + " to " + folder + (free is { } f ? "   ·   " + Speech.ModelStore.SizeLabel(f) + " free" : "");

    /// <summary>Install refused for room, nothing written. Pinned.</summary>
    public static string InstallNoRoom(long download, long free) =>
        $"Not enough room: {Speech.ModelStore.SizeLabel(download)} to download, {Speech.ModelStore.SizeLabel(free)} free. Nothing was written.";

    /// <summary>The entry was written but didn't read back (a rule it broke is in the log). Pinned.</summary>
    public const string InstallNotRead = "The entry was written but didn't load; the log says why.";

    /// <summary>The install started: where the model will show. Pinned.</summary>
    public static string InstallStarted(string name) =>
        $"Installing {name}: /downloads shows it; once on disk it is in /catalog and /server.";

    /// <summary>⬇ install on a quant already on disk. Pinned.</summary>
    public const string InstallAlready = "already installed: Enter opens its page";

    /// <summary>An uncatalogued quant's page rows (Item #19). Pinned.</summary>
    public const string InstallReviewRow = "Install… (review the files, name and sampling first)";

    public const string NotInAnyCatalog = "not in any catalog";

    /// <summary>The chain's last answer's name. Pinned.</summary>
    public const string LlamaDefaultsName = "llama.cpp defaults";

    /// <summary>How the sampling was found, in the page's and the entry's words. Pinned.</summary>
    public static string SamplingFromWords(HfSampling sampling) => sampling.From switch
    {
        HfSamplingFrom.Name => "from the name, " + sampling.Detail,
        HfSamplingFrom.BaseName => "from the base model's name, " + sampling.Detail,
        HfSamplingFrom.GenerationConfig => "from the base model's generation_config.json, " + sampling.Detail,
        HfSamplingFrom.Gguf => "from the GGUF's own metadata",
        HfSamplingFrom.LlamaDefaults => "llama.cpp's defaults: no card, base model or file gave any",
        _ => "picked here",
    };

    /// <summary><c>hf_search</c>'s and the footer's line for a repo only your catalog holds (2026-12-09, Item #19): the tool never calls yours built in.</summary>
    public const string InYourCatalog = "in your catalog";

    /// <summary>
    /// The footer's catalog part: <c>in the embedded catalog</c>, <c>in your catalog</c> or both joined (2026-12-09, Item #19), with <c> · installed</c>
    /// when installed (review fix #136).
    /// </summary>
    public static string FooterHere(bool installed, bool builtIn = true, bool yours = false) =>
        CatalogWords(builtIn, yours) + (installed ? " · installed" : "");

    /// <summary>Which catalogs hold a repo, in words: the built-in one's, yours, or both joined by <c> · </c>.</summary>
    public static string CatalogWords(bool builtIn, bool yours) =>
        builtIn && yours ? InEmbeddedCatalog + " · " + InYourCatalog : yours ? InYourCatalog : InEmbeddedCatalog;

    /// <summary>The page's active parameters part.</summary>
    public static string ActivePart(long count) => HfRepo.ParamsLabel(count) + " active";

    /// <summary>The page's context part.</summary>
    public static string ContextPart(long tokens) => "context " + tokens.ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>The page's popularity parts.</summary>
    public static string DownloadsPart(long count) => "⬇ " + HfRepo.CountLabel(count);

    public static string LikesPart(long count) => "♥ " + HfRepo.CountLabel(count);

    public static string UpdatedPart(DateTimeOffset updated) => "updated " + updated.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>
    /// The trending score (2026-12-11, the user's pick), a whole number with thousands separators: the band's <c>trending 1,210</c>, worded as
    /// <see cref="UpdatedPart"/> is, and the repo page's <c>🔥 1,210</c>, glyphed as <see cref="DownloadsPart"/> and <see cref="LikesPart"/>. Pinned.
    /// </summary>
    public static string TrendingWords(double score) => "trending " + TrendingFigure(score);

    public static string TrendingPart(double score) => "🔥 " + TrendingFigure(score);

    private static string TrendingFigure(double score) => Math.Round(score, MidpointRounding.AwayFromZero).ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>
    /// The gated part, with the header read's note when the context couldn't be read: <c>🔒 gated</c>, <c>🔒 gated: context needs the key</c>, or
    /// with one set <see cref="GatedTerms"/> (2026-12-31) (the
    /// page, <c>hf_repo</c>, <c>hf_search</c> and the footer since 2026-12-08, review fix #136; "gated" said twice until then).
    /// </summary>
    public static string GatedPart(bool contextGated, bool keySet = false) => GatedGlyph + (contextGated ? " " + (keySet ? GatedTerms : GatedContext) : " gated");

    /// <summary>
    /// A license as the page names it: <c>license apache-2.0 (open)</c>, <c>license qwen-community-1.0</c>, <c>no license given</c> (no ⚖️ since
    /// 2026-12-06, the user's ask).
    /// </summary>
    public static string LicenseWords(HfRepo repo, Func<string, string> owned)
    {
        ArgumentNullException.ThrowIfNull(repo);
        if (repo.License is null)
        {
            return NoLicense;
        }

        if (repo.OpenLicense)
        {
            return "license " + repo.License + " (open)";
        }

        // The license as the owner wrote it, either field, through `owned` (2026-12-06, review #52: a bare license id went out unfenced).
        return "license " + owned(repo.LicenseName is { Length: > 0 } name ? name : repo.License);
    }

    // ── Sizes ──────────────────────────────────────────────────────────────

    /// <summary>Decimal GB as Hugging Face shows sizes: <c>21.7 GB</c>.</summary>
    public static string Gb(long bytes) => (bytes / 1e9).ToString("0.0", CultureInfo.InvariantCulture) + " GB";

    /// <summary>Binary GiB as the fit marks' VRAM line shows it: <c>31.5 GiB</c>.</summary>
    public static string Gib(long bytes) => (bytes / (double)(1L << 30)).ToString("0.0", CultureInfo.InvariantCulture) + " GiB";

    /// <summary>
    /// A small size: <c>24 KB</c>, <c>1.2 MB</c>, else GB; the unit picked after the rounding (2026-12-08, review #63: 999,600 bytes read
    /// <c>1000 KB</c>, 999.97 MB <c>1000.0 MB</c>).
    /// </summary>
    public static string Size(long bytes)
    {
        long kb = Math.Max(1, (long)Math.Round(bytes / 1e3));
        if (kb < 1000)
        {
            return kb.ToString(CultureInfo.InvariantCulture) + " KB";
        }

        string mb = (bytes / 1e6).ToString("0.0", CultureInfo.InvariantCulture);
        return mb.Length <= "999.9".Length ? mb + " MB" : Gb(bytes);
    }
}

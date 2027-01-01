using System.Globalization;
using NeonSidekick.Diagnostics;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.HuggingFace;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Settings;
using NeonSidekick.UI;
using NeonSidekick.UI.Markdown;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace NeonSidekick.App;

/// <summary>
/// What the list page shows (2026-12-05, the Hugging Face plan), gathered by <see cref="HfMenu"/>'s loop so <see cref="HfMenu.ListPage"/> stays
/// pure: the search typed (its sort too, <c>sort:repo</c>, since 2026-12-30), the rows of the last answer (null before one, or after a failure), the failure's sentence, whether a
/// search waits or runs, the embedded service's catalog (<see cref="HfFit"/>; the list's fit marks went on 2026-12-07, the user's call), the
/// completion offered (its line) and the ghost drawn. One tab since 2026-12-06 (the user's call: GGUF chat models alone, the All tab and the
/// hidden count gone).
/// </summary>
internal sealed record HfListView(
    string Text,
    IReadOnlyList<HfRepo>? Loaded,
    string? Failure,
    bool Pending,
    HfFit Fit,
    HfOffer? Offer,
    string? Ghost,
    int Width,
    int? Caret = null)
{
    /// <summary>Whether an access token is in force: without one 🔒 gated leaves the legend (2026-12-31, the user's pick).</summary>
    public bool KeySet { get; init; } = true;
}

/// <summary>
/// The list's measured columns (2026-12-06, the user's asks: every column straight down): the sizes in three parts (parameters, active,
/// context, each right-aligned), each as wide as its widest text among the rows shown, never under its floor, so a short list doesn't jump
/// narrow and the active part keeps its place with no MoE row in view. The best fit's two columns went on 2026-12-07 (the user's call: an
/// estimate that misled; fit is on a repo's Files tab, from the real sizes). Pure.
/// <para>The owner's column (2026-12-11, the user's ask: <c>unsloth</c> │ <c>Qwen4-35B-A3B-GGUF</c>, with care over the dynamic widths): the widest owner
/// over the whole loaded list, <see cref="OwnerFloor"/> to <see cref="OwnerCap"/> cells, so typing a filter never moves it; the name takes every
/// cell left.</para>
/// </summary>
internal sealed record HfColumns(int Params, int Active, int Context, int Owner = HfColumns.OwnerFloor)
{
    /// <summary>The owner column's floor and cap (2026-12-11): a longer owner is cut with <c>…</c> to exactly the cap.</summary>
    public const int OwnerFloor = 6;

    public const int OwnerCap = 16;

    /// <summary>Past the name's 8 cells, the owner gives way down to this (a very narrow window still shows <c>uns…</c>).</summary>
    public const int OwnerLeast = 4;

    /// <summary>The name's least before the owner gives way (the whole id's least until 2026-12-11).</summary>
    public const int NameLeast = 8;

    /// <summary>The parameters' floor: <c>1049B</c>.</summary>
    public const int ParamsFloor = 5;

    /// <summary>The active parameters' floor: <c>A52B</c>.</summary>
    public const int ActiveFloor = 4;

    /// <summary>The context's floor: <c>256k</c>.</summary>
    public const int ContextFloor = 4;

    /// <summary>The sizes' cells, two spaces between the parts.</summary>
    public int Sizes => Params + 2 + Active + 2 + Context;

    /// <summary>The columns over <paramref name="shown"/>; the owner's over <paramref name="owners"/> (the whole loaded list, <c>ListPage</c>'s), <paramref name="shown"/> when null.</summary>
    public static HfColumns Of(IReadOnlyList<HfRepo> shown, IReadOnlyList<HfRepo>? owners = null)
    {
        ArgumentNullException.ThrowIfNull(shown);
        var sizes = shown.Select(HfReport.SizeParts).ToList();
        static int Widest(IEnumerable<string> texts, int floor) => Math.Max(floor, texts.Select(TextCells.Width).DefaultIfEmpty(0).Max());
        return new HfColumns(
            Widest(sizes.Select(s => s.Params), ParamsFloor),
            Widest(sizes.Select(s => s.Active), ActiveFloor),
            Widest(sizes.Select(s => s.Context), ContextFloor),
            Math.Min(OwnerCap, Widest((owners ?? shown).Select(r => r.Owner), OwnerFloor)));
    }
}

/// <summary>
/// The Files tab's measured columns (2026-12-06, the user's layout): the quant label's width over every row (side files' names too), the
/// context column's (its heading or widest value; 0 for none). The <c>vs running</c> column went on 2026-12-09 (Item #9, the user's call). Pure.
/// </summary>
internal sealed record HfQuantColumns(int Label, int Context)
{
    /// <summary>The size column's cells: <c>~54.7 GB</c> right-aligned.</summary>
    public const int SizeCells = 8;

    /// <summary>The marks column's cells: <c>📦 ✓</c> (6 with ● until 2026-12-06).</summary>
    public const int MarksCells = 4;

    /// <summary>The cursor's gutter before every Files-tab row (<c>▸ </c> or two spaces), the fit legend's too (2026-12-07, the user's ask: its ✅ over the rows').</summary>
    public const int Gutter = 2;

    /// <summary>The cells before the label: the gutter, the mark's two and a space.</summary>
    public const int Lead = Gutter + 3;
}

/// <summary>
/// <c>/hf</c>'s pane (2026-12-05, the user's idea): Hugging Face browsed and searched, nothing downloaded. The list (one tab of seven sorts, GGUF
/// chat models alone since 2026-12-06) where typing is the search: the loaded rows filter at once, Hugging Face is asked again after a pause; Tab
/// completes the last word while a ghost shows; the legend's items are filters, a click toggling their word in the search (2026-12-06). Enter
/// opens a repo's page (Files │ Card; the Quants tab went 2026-12-06) on the info pane: ↑/↓ a quant, Enter copies its reference,
/// <c>a</c> drafts a question, <c>o</c> opens it on huggingface.co. The ask's draft is handed back; the host places it.
/// </summary>
internal sealed partial class HfMenu
{
    /// <summary>The search box's length (<see cref="MenuPage.FilterMaxLength"/>): a query with keywords outruns the lists' 40.</summary>
    public const int FilterMaxLength = 120;

    /// <summary>The pause after the last key before Hugging Face is asked again: one request per pause, not per key.</summary>
    public static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(600);

    /// <summary>The shortest the owner and name columns get together (their two spaces counted) before ♥, then ⬇, then the capability columns give way.</summary>
    public const int MinIdCells = 28;

    /// <summary>
    /// The ⟳ button's index on the list page, Alt+R its key since 2026-12-13 (the user's ask: every other pane presses its buttons with Alt+letter;
    /// F5 until then, no alias). The legend's buttons follow from <see cref="LegendIndex"/>.
    /// </summary>
    public const int RefreshIndex = 0;

    /// <summary>
    /// The hidden sort button (2026-12-06, the user's asks): Alt+O presses it since 2026-12-13 (F6 until then, no alias; <c>/server</c>'s, the embedded
    /// catalog's and the OpenRouter picker's sort key), and so does a click on the counts row's <c>sorted by …</c> (<see cref="MenuPage.CaptionLink"/>);
    /// it steps to the next sort. On a page that filters an Alt+letter is read before any no-placeholder check, so Alt+R still refreshes an error or
    /// "nothing found" page, as F5 did.
    /// </summary>
    public const int SortIndex = 1;

    /// <summary>The first legend button's index: after ⟳ and the sort button (3 from 2026-12-06 until F5's hidden button went on 2026-12-13).</summary>
    public const int LegendIndex = 2;

    // The page's pane-wide action: o opens the repo on huggingface.co (c's ⧉  id went on 2026-12-06, the user's ask).
    private static readonly InfoAction OpenAction = new(HfText.OpenButton, 'o', HfText.OpenAction);   // ↗ since 2026-12-13

    private readonly HfHub _hub;
    private readonly Func<AppSettingsData> _effective;
    private readonly Func<HfFit> _fit;
    private readonly MenuPane _pane;
    private readonly InfoPane _info;
    private readonly Func<string, bool> _copy;
    private readonly Func<Uri, string> _open;
    private readonly Func<int> _width;
    private readonly TimeProvider _time;

    // The list's state, written by the loop and by a search's landing (under the gate).
    private readonly Lock _gate = new();
    private string _text = "";

    // The search's caret (2026-12-06, the user's ask: ←/→ move in the search): set by the pane's picks, at the end after any change the host
    // makes to the text (a legend word, a completion, the opening argument).
    private int _caret;

    private IReadOnlyList<HfRepo>? _loaded;
    private string? _failure;
    private string? _loadedKey;
    private string? _pendingKey;
    private CancellationTokenSource? _search;
    private CancellationTokenSource? _redraw;
    private CancellationToken _outer;

    // The catalog fill's single-repo reads for the pane's life (2026-12-08, P8 Item #1), so a search that turns catalog or installed back on reads
    // none again; ⟳ (Alt+R) forgets them. Concurrent: a superseded search's fill may still be writing while a newer one reads (Search cancels it
    // but doesn't await it).

    // A Tab's completion, while a second Tab would swap in the next match: the text before the word, the offer, the match put in.
    private (string Before, HfOffer Offer, int Index)? _cycle;

    // The repo page's ask, set by its button before the pane closes.
    private string? _draft;

    // The compare values (2026-12-09, Items #10 and #15, the user's asks): /hf's own KV cache (word and fit target) and VRAM budget, each null for
    // the saved one (VRAM only off the row since 2026-12-10, the user's ask: the saved one is read); never saved, held until /hf closes.
    private (string? Kv, int? Target, int? Budget) _what;

    // A settings-row button pressed on the Files tab: the pane closes, the loop opens that picker over the menu pane, then the page again.
    private int? _settingPick;

    /// <summary>The input line the VRAM budget's typed slot reads (2026-12-09, Item #15); null: Alt+B does nothing (a test's menu).</summary>
    public InputLine? Input { get; init; }

    /// <summary>
    /// The model page's home and the embedded service (2026-12-09, Item #19): with both, Enter on a catalogued quant opens the page the catalog
    /// opens; without them (a test's menu, no embedded support) Enter copies the quant's tag, as before.
    /// </summary>
    public SettingsMenu? Models { get; init; }

    public IEmbeddedLlm? Embedded { get; init; }

    /// <summary>The reply under <c>/hf</c> (Item #19): the model page's rules read it (no removal of the model answering, no jump).</summary>
    public ReplyRun Reply { get; init; }

    // A quant row's Enter (Item #19): the pane closes, the loop opens the model page over the menu pane, then the Files tab again.
    private int? _quantPick;

    // The model page handed a model over or jumped (Item #19): every page of /hf ends.
    private bool _ended;

    // The jump from the catalog's model page: the quant whose weights file this is gets the Files tab's cursor.
    private string? _openOnFile;

    /// <summary>The fit the repo page reads: the screen's, under the compare values when any is set.</summary>
    private HfFit Fit() => _what == default ? _fit() : _fit().With(_what.Kv, _what.Target, _what.Budget);

    public HfMenu(HfHub hub, Func<AppSettingsData> effective, Func<HfFit> fit, MenuPane pane, InfoPane info, Func<string, bool> copy, Func<Uri, string> open, Func<int> width, TimeProvider time)
    {
        _hub = hub ?? throw new ArgumentNullException(nameof(hub));
        _effective = effective ?? throw new ArgumentNullException(nameof(effective));
        _fit = fit ?? throw new ArgumentNullException(nameof(fit));
        _pane = pane ?? throw new ArgumentNullException(nameof(pane));
        _info = info ?? throw new ArgumentNullException(nameof(info));
        _copy = copy ?? throw new ArgumentNullException(nameof(copy));
        _open = open ?? throw new ArgumentNullException(nameof(open));
        _width = width ?? throw new ArgumentNullException(nameof(width));
        _time = time ?? throw new ArgumentNullException(nameof(time));
    }

    // ── The list page, pure ─────────────────────────────────────────────────

    /// <summary>
    /// The list page for <paramref name="view"/>, and the repos behind its rows (none while a placeholder shows). One tab; the legend, the ghost,
    /// the buttons (⟳ on Alt+R, the hidden sort on Alt+O) and the search's caret sit on the page. The caption (2026-12-06, the user's layout): the filter
    /// legends as the note, each item a button, then a rule, <c>Search:</c> with its caret, a rule (the blanks drawn as rules, the user's ask) and
    /// the counts, whose <c>sorted by …</c> a click steps. No fit marks, cycle or list note since 2026-12-07 (the user's call: the list's fit was an
    /// estimate from the parameters, and a repo marked ✅ could have no quant that fits; fit lives on a repo's Files tab). Pure.
    /// </summary>
    public static (MenuPage Page, IReadOnlyList<HfRepo> Shown) ListPage(HfListView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        var query = HfSearch.Parse(view.Text);
        var fit = view.Fit;
        var shown = view.Loaded is { } loaded ? loaded.Where(r => HfSearch.Matches(query, r, fit.Service ? fit.Local : null)).ToList() : [];
        int width = Math.Max(MinIdCells + 20, view.Width);
        var columns = HfColumns.Of(shown, view.Loaded);   // the owner over every loaded row, so a filter never moves it (2026-12-11)
        var rows = shown.Select(r => RowMarkup(r, fit, width, columns)).ToList();
        bool placeholder = rows.Count == 0;
        if (placeholder)
        {
            string line = view.Loaded is null ? view.Failure ?? HfText.Searching
                : view.Pending ? HfText.NoLoadedMatch
                : HfText.EmptyAnswer(view.Loaded.Count, view.Text.Trim());
            rows.Add(Theme.DimMarkup(line));
        }

        int caret = Math.Clamp(view.Caret ?? view.Text.Length, 0, view.Text.Length);
        string caption = "\n" + HfText.SearchRow(view.Text, caret) + "\n\n" + SecondRow(view, query, shown.Count);
        string hint = HfText.ListHint(view.Text.Length > 0, view.Ghost is { Length: > 0 });
        // One tab, no sub-tabs (2026-12-06): the sort is the hidden button's, so ←/→ are the caret's.
        var tab = Leaf(new MenuTab(HfText.ListTab, rows), caption, hint, view.Text, placeholder);
        var (note, legend) = Legend(fit, HfSearch.Lit(query), width, view.KeySet);
        var page = MenuPage.Tabbed(HfText.Title, [tab], 0, hint) with
        {
            Buttons =
            [
                new MenuButton(HfText.RefreshButton, 'r'),
                new MenuButton("sort", 'o') { Hidden = true },
            ],
            CaptionBlanksRuled = true,   // rules above and below Search: (2026-12-06, the user's ask)
            CaptionLink = (HfText.SortedBy(query.SortInForce.Title), SortIndex),
            CaptionClear = true,   // the search row's ✕ (2026-12-10, the user's ask: as the draft row's)
            FilterCaret = caret,
            TabButtons = true,
            HideLoneTab = true,
            CaptionKeepLines = true,
            CaptionGrows = true,
            CaptionNote = note,
            CaptionButtons = legend,
            CaptionGhost = view.Ghost is { Length: > 0 } ghost ? ghost : null,
            FilterMaxLength = FilterMaxLength,
            Footer = (_, row) => row >= 0 && row < shown.Count ? new MenuFooter(HfReport.Footer(shown[row], fit.Local)) { KeepLines = true } : null,
        };
        return (page, shown);
    }

    /// <summary>
    /// The legend's words in button order (2026-12-06): with the embedded service the "this PC" row's (<c>catalog</c> and <c>installed</c>; the fit
    /// cycle's first until 2026-12-07, the user's call), then the capability row's, one row or two. A press at <see cref="LegendIndex"/> + i is
    /// word i. 🔒 gated, the last, only with an access token in force (2026-12-31), as the row draws it. Pure.
    /// </summary>
    public static IReadOnlyList<string> LegendWords(HfFit fit, bool keySet = true)
    {
        ArgumentNullException.ThrowIfNull(fit);
        var words = new List<string>();
        if (fit.Service)
        {
            words.AddRange(HfText.HereLegendItems.Select(i => i.Word));
        }

        words.AddRange(HfText.CapabilityLegendItems(HfSearch.Lit(HfQuery.Empty), keySet).Select(i => i.Word));
        return words;
    }

    /// <summary>
    /// The legend's parts (2026-12-06, the user's layout): the caption's note and its buttons, the "this PC" row (📦 catalog and ✓ installed; the
    /// fit cycle and the fit marks' list note went on 2026-12-07, the user's call) and the capability row. One row, the groups split by │, when
    /// it fits <paramref name="width"/> (2026-12-07, the user's ask; caption button rows never wrap), two rows otherwise; the words' order is the
    /// same either way. Without the embedded service the capability row alone (no catalog). The three-step button (2026-12-30: 🌗 all, ⛓️‍💥 uncensored, ⛓️ aligned)
    /// wears the title in force; one row or two goes by its widest, so a press never makes the row jump.
    /// </summary>
    private static (string Note, IReadOnlyList<IReadOnlyList<MenuButton>?> Buttons) Legend(HfFit fit, IReadOnlySet<string> lit, int width, bool keySet)
    {
        IReadOnlyList<MenuButton> Row(IEnumerable<(string Title, string Word)> items) =>
            [.. items.Select(i => new MenuButton(i.Title, null, lit.Contains(i.Word) || (i.Word == HfText.UncensoredWord && lit.Contains(HfText.AlignedWord))))];

        var items = HfText.CapabilityLegendItems(lit, keySet);
        var capability = Row(items);
        string tail = HfText.ListLegendTail(lit, keySet);
        if (!fit.Service)
        {
            return (tail, [capability]);
        }

        var here = Row(HfText.HereLegendItems);
        IReadOnlyList<MenuButton> joined = [.. here, capability[0] with { GroupStart = true }, .. capability.Skip(1)];
        int spare = HfText.UncensoredSteps.Max(TextCells.Width) - TextCells.Width(items.First(i => i.Word == HfText.UncensoredWord).Title);
        return TextCells.Width(MenuPane.ButtonRowText(joined)) + spare <= width
            ? (HfText.HereLegend() + " " + InfoPane.GroupSeparator + " " + tail, [joined])
            : (HfText.HereLegend() + "\n" + tail, [here, capability]);
    }

    private static MenuTab Leaf(MenuTab tab, string caption, string hint, string filter, bool placeholder) =>
        tab with { Caption = caption, Hint = hint, Filter = filter, Placeholder = placeholder };

    // The caption's last row: the counts, then the completion's offer or how the search was read.
    private static string SecondRow(HfListView view, HfQuery query, int shown)
    {
        string sort = query.SortInForce.Title;
        string counts = view.Loaded is { } loaded ? HfText.Counts(shown, loaded.Count, query.AppliesLocally, sort) : HfText.SortedBy(sort);
        string reading = HfSearch.Reading(query);
        return counts + (view.Offer is { } offer ? " · " + HfComplete.Line(offer) : reading.Length > 0 ? " · " + reading : "");
    }

    /// <summary>
    /// One list row: the id, the sizes (parameters, active, context), the here marks (📦 ✓), the capability columns, the gate mark, downloads and
    /// likes (the best fit's quant and size went on 2026-12-07, the user's call: with no fit it was only the parameters in another unit). 📦 ✓ sit
    /// before ⚡ since 2026-12-08 (P8 Item #3, the user's ask: the legend leads with them), in the fixed part, so a narrow window keeps them; 🔒
    /// after the capabilities. Every column is set to its exact width (<see cref="TextCells.Cell"/>, 2026-12-06, the user's ask: a cut id pushed
    /// the rest a cell right), the gaps two spaces. On a narrow window ♥ goes first, then ⬇, then the capability columns; the id is cut last,
    /// with an ellipsis. Every part escaped. Pure.
    /// <para>The id in two columns since 2026-12-11 (the user's ask): the owner in <see cref="HfColumns.Owner"/> cells, then the name in every cell
    /// left, so the row's cells are what the whole id's were and nothing to its right moves. Past that the name is cut first, to
    /// <see cref="HfColumns.NameLeast"/>, then the owner, to <see cref="HfColumns.OwnerLeast"/>.</para>
    /// </summary>
    public static string RowMarkup(HfRepo repo, HfFit fit, int width, HfColumns columns)
    {
        ArgumentNullException.ThrowIfNull(repo);
        ArgumentNullException.ThrowIfNull(fit);
        ArgumentNullException.ThrowIfNull(columns);
        // The parts in their own columns (2026-12-06, the user's asks): the sizes right-aligned. One space after them: Here's slots each lead with
        // one, so the gap before 📦 is two cells (P8 Item #3).
        var (p, a, c) = HfReport.SizeParts(repo);
        string sizes = Right(p, columns.Params) + "  " + Right(a, columns.Active) + "  " + Right(c, columns.Context) + " ";
        string here = HfReport.Here(repo, fit.Local);
        string caps = HfReport.Capabilities(repo);
        string gate = HfReport.Marks(repo);
        string downloads = "  ⬇ " + HfRepo.CountLabel(repo.Downloads).PadLeft(7);
        string likes = "  ♥ " + HfRepo.CountLabel(repo.Likes).PadLeft(5);
        var optional = new List<string> { caps, downloads, likes };
        // The draw cuts a row by the wider of two counts (FittedMarkup.RowCells), and Spectre's takes a mark the terminal draws one cell wide as two:
        // a full row lost its like count to that on a Mac (2026-12-16, the user's report). As many cells as all the marks could differ by are
        // left free on every row, so the columns stay even; none where the two counts agree.
        string every = EmbeddedLlmText.CapabilitySlots(drafter: true, vision: true, tools: true, uncensored: true);
        int spare = Math.Max(0, new Segment(every).CellCount() - TextCells.Width(every));
        int Fixed() => TextCells.Width(sizes) + TextCells.Width(here) + TextCells.Width(gate) + optional.Sum(TextCells.Width) + spare + 2;
        // ♥ first, then ⬇, then the capability columns.
        while (optional.Count > 0 && width - Fixed() < MinIdCells)
        {
            optional.RemoveAt(optional.Count - 1);
        }

        int idCells = Math.Max(HfColumns.NameLeast, width - Fixed());
        int ownerCells = Math.Clamp(idCells - 2 - HfColumns.NameLeast, HfColumns.OwnerLeast, columns.Owner);
        int nameCells = Math.Max(HfColumns.NameLeast, idCells - 2 - ownerCells);
        string id = TextCells.Cell(repo.Owner, ownerCells) + "  " + TextCells.Cell(repo.Name, nameCells) + "  ";
        string capsShown = optional.Count > 0 ? optional[0] : "";
        string rest = string.Concat(optional.Skip(1));
        return Markup.Escape(id) + Markup.Escape(sizes) + Markup.Escape(here) + Markup.Escape(capsShown) + Markup.Escape(gate) + Theme.DimMarkup(rest);
    }

    // A text right-aligned in its cells (the sizes' parts, ASCII).
    private static string Right(string text, int cells) => new string(' ', Math.Max(0, cells - TextCells.Width(text))) + text;

    // ── The loop ────────────────────────────────────────────────────────────

    /// <summary>
    /// Shows the list searched for <paramref name="initial"/> until Esc; the draft a repo page's ask made, or null. The host puts it on the draft
    /// line (at the idle line) or keeps it for after the reply (under one).
    /// </summary>
    /// <param name="open">
    /// The catalog model page's jump (2026-12-09, Item #19): the model's repo opens at once on its Files tab, the cursor on its quant; its Esc ends
    /// <c>/hf</c> (one pane at a time, never back across).
    /// </param>
    public async Task<string?> ShowAsync(string initial, CancellationToken cancellationToken, EmbeddedModel? open = null)
    {
        _outer = cancellationToken;
        // The opening argument as typed: fits and nofit are plain words since 2026-12-07 (the user's call), so nothing leaves the box.
        _text = initial ?? "";
        _caret = _text.Length;
        try
        {
            Search(TimeSpan.Zero);
            if (open is { Repository.Length: > 0 })
            {
                _openOnFile = EmbeddedModelCatalog.DiskName(open.Model);
                return await RepoAsync(open.Repository, ListPage(ViewNow(_fit(), redraw: null)).Page, 0, cancellationToken).ConfigureAwait(false);
            }

            return await BrowseAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
            {
                Cancel(_search);
                _search = null;
            }

            _pane.Close();
        }
    }

    // The key of what Hugging Face was (or is being) asked: the search's server part and the sort.
    private static string KeyOf(string text)
    {
        var query = HfSearch.Parse(text);
        return HfSearch.ServerKey(query) + "|" + query.SortInForce.Title;
    }

    private async Task<string?> BrowseAsync(CancellationToken cancellationToken)
    {
        int cursor = 0;
        while (true)
        {
            var fit = _fit();
            // The redraw's source made before the snapshot and set under the same lock (2026-12-08, review fix #124): set under a second lock, a
            // search landing between the two cancelled nothing, and the list stayed on "Searching…" until a key.
            using var redraw = new CancellationTokenSource();
            var view = ViewNow(fit, redraw);
            var (page, shown) = ListPage(view);
            var picked = await _pane.PickAsync(page, cursor, cancellationToken, stale: redraw.Token).ConfigureAwait(false);
            lock (_gate)
            {
                _redraw = null;
            }

            if (picked is not { } pick)
            {
                return null;
            }

            // Where the pane left the cursor (2026-12-08, review #42: a caret move, a landing search or a refresh put it back on the row it had at the
            // page's build); PickAsync clamps it, and the resets below stay.
            cursor = pick.Row;
            if (pick.Refresh)
            {
                continue;
            }

            if (pick.Complete)
            {
                Complete(view.Offer);
                cursor = 0;
                SearchIfChanged();
                continue;
            }

            _cycle = null;
            if (pick.Filter is null && pick.FilterCaret is int moved)
            {
                _caret = moved;   // ←/→ in the search (2026-12-06): the text, the cursor and the search as they were
                continue;
            }

            if (pick.Filter is { } typed)
            {
                _text = typed;
                _caret = pick.FilterCaret ?? typed.Length;
                cursor = 0;
                if (typed.Length == 0)
                {
                    Search(TimeSpan.Zero);   // a cleared search: the top repos at once
                }
                else
                {
                    SearchIfChanged();
                }

                continue;
            }

            if (pick.Button == RefreshIndex)
            {
                _hub.ClearCatalogCache();   // a refresh reads the catalog's repos again too (P8 Item #1; the hub's cache since review #29)
                Search(TimeSpan.Zero);
                continue;
            }

            if (pick.Button == SortIndex)
            {
                // Alt+O or a click on "sorted by …" (2026-12-06, the user's asks; F6 until 2026-12-13): the next sort, wrapping, searched at once from the top row.
                // Written into the search since 2026-12-30 (the user's ask), the one source of truth for it as for the legend's words.
                int at = HfText.Sorts.Select(s => s.Title).ToList().IndexOf(HfSearch.Parse(_text).SortInForce.Title);
                string sorted = HfSearch.WithSort(_text, HfText.Sorts[(at + 1) % HfText.Sorts.Count].Title);
                if (sorted.Length > FilterMaxLength)
                {
                    _pane.Notice(HfText.SearchFull(FilterMaxLength));
                    continue;
                }

                _text = sorted;
                _caret = _text.Length;
                cursor = 0;
                Search(TimeSpan.Zero);
                continue;
            }

            // A legend item's click (2026-12-06): its word toggled in the search, which stays the one source of truth (typing it does the same).
            var words = LegendWords(fit, _hub.KeySet);

            if (pick.Button >= LegendIndex && pick.Button - LegendIndex < words.Count)
            {
                string word = words[pick.Button - LegendIndex];
                string toggled = word == HfText.UncensoredWord ? HfSearch.StepUncensored(_text) : HfSearch.Toggle(_text, word);
                if (toggled.Length > FilterMaxLength)
                {
                    _pane.Notice(HfText.SearchFull(FilterMaxLength));   // a word cut in half would be another word: nothing added
                    continue;
                }

                _text = toggled;
                _caret = _text.Length;
                cursor = 0;
                if (_text.Length == 0)
                {
                    Search(TimeSpan.Zero);
                }
                else
                {
                    SearchIfChanged();
                }

                continue;
            }

            if (page.Placeholder || pick.Button >= 0 || pick.Row < 0 || pick.Row >= shown.Count)
            {
                continue;   // Enter on a placeholder row does nothing
            }

            cursor = pick.Row;
            if (await RepoAsync(shown[pick.Row].Id, page, cursor, cancellationToken).ConfigureAwait(false) is { } draft)
            {
                return draft;
            }

            if (_ended)
            {
                return null;   // the model page handed a model over or jumped (Item #19)
            }
        }
    }

    // The list's view now, the redraw's source set with it under the same lock (null: none, the opening page's, which a landing search doesn't
    // redraw).
    private HfListView ViewNow(HfFit fit, CancellationTokenSource? redraw)
    {
        lock (_gate)
        {
            if (redraw is not null)
            {
                _redraw = redraw;
            }

            // The completion only with the caret at the end (2026-12-06): the word being completed is the last one.
            bool atEnd = _caret >= _text.Length;
            HfOffer? offer = !atEnd ? null : _cycle is { } c ? c.Offer : HfComplete.For(_text, _loaded ?? []);
            string? ghost = !atEnd ? null : _cycle is { } cycling ? HfText.CycleGhost(cycling.Offer.Matches[(cycling.Index + 1) % cycling.Offer.Matches.Count].Word) : offer?.Ghost;
            return new HfListView(_text, _loaded, _failure, _pendingKey is not null, fit, offer, ghost, _width() - 4, _caret) { KeySet = _hub.KeySet };
        }
    }

    // Tab with a ghost: the first match in place of the typed word, plus a space; a second Tab at once swaps in the next match. At the length
    // cap no space, or nothing and the notice (2026-12-07, review #75: the completed word was cut, another word searched).
    private void Complete(HfOffer? offer)
    {
        if (_cycle is { } c)
        {
            int next = (c.Index + 1) % c.Offer.Matches.Count;
            if (Completed(c.Before, c.Offer.Matches[next].Word) is not { } cycled)
            {
                _pane.Notice(HfText.SearchFull(FilterMaxLength));
                return;
            }

            _text = cycled;
            _caret = _text.Length;
            _cycle = (c.Before, c.Offer, next);
            return;
        }

        if (offer is not { Matches.Count: > 0 } o || !_text.EndsWith(o.Typed, StringComparison.Ordinal))
        {
            return;
        }

        string before = _text[..^o.Typed.Length];
        if (Completed(before, o.Matches[0].Word) is not { } text)
        {
            _pane.Notice(HfText.SearchFull(FilterMaxLength));
            return;
        }

        _text = text;
        _caret = _text.Length;
        _cycle = o.Matches.Count > 1 ? (before, o, 0) : null;
    }

    /// <summary>The search with <paramref name="word"/> completed after <paramref name="before"/>, a space after it while that fits; null past <see cref="FilterMaxLength"/> (review #75). Pure.</summary>
    internal static string? Completed(string before, string word)
    {
        string text = before + word + " ";
        return text.Length <= FilterMaxLength ? text : text.Length - 1 <= FilterMaxLength ? text[..^1] : null;
    }

    // A search after the pause when the server part changed; none (and a waiting one dropped) when it is what is loaded.
    private void SearchIfChanged()
    {
        string key = KeyOf(_text);
        lock (_gate)
        {
            if (key == _loadedKey && _failure is null)
            {
                Cancel(_search);
                _search = null;
                _pendingKey = null;
                return;
            }

            if (key == _pendingKey)
            {
                return;
            }
        }

        Search(Pause);
    }

    // Asks Hugging Face for the list (after <paramref name="delay"/>), the one before it cancelled; the landing shows the page again.
    private void Search(TimeSpan delay)
    {
        string text = _text;
        string key = KeyOf(text);
        var fit = _fit();   // read on the loop's thread, as the list's is
        CancellationTokenSource cts;
        lock (_gate)
        {
            Cancel(_search);
            cts = CancellationTokenSource.CreateLinkedTokenSource(_outer);
            _search = cts;
            _pendingKey = key;
        }

        _ = RunSearchAsync(text, key, delay, fit, cts);
    }

    /// <summary>
    /// One search: Hugging Face's answer, then (with the embedded service) the catalog fill (2026-12-08, P8 Item #1: <c>catalog</c> and
    /// <c>installed</c> list every catalog repo, not just the loaded page's), then the sort's local order over the merged list (P8 Items #1, #4 and
    /// #5: the added repos placed by the sort's field; <c>repo</c> and <c>model</c> asked by downloads and sorted here). The merged list lands, so
    /// the counts' <c>N of M</c> counts it.
    /// </summary>
    private async Task RunSearchAsync(string text, string key, TimeSpan delay, HfFit fit, CancellationTokenSource cts)
    {
        var token = cts.Token;
        try
        {
            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, _time, token).ConfigureAwait(false);
            }

            var query = HfSearch.Parse(text);
            var sort = query.SortInForce;
            var outcome = await _hub.SearchAsync(query, sort.Wire, ggufOnly: true, token).ConfigureAwait(false);
            if (!outcome.Ok)
            {
                Land(cts, key, null, _hub.Sentence(outcome));
                return;
            }

            var rows = fit.Service ? await _hub.CatalogFillAsync(outcome.Value!, query, fit.Local, _hub.CatalogCache(), token).ConfigureAwait(false) : outcome.Value!;
            Land(cts, key, HfSearch.SortLocally([.. rows.Where(r => r.IsChat)], sort.Title), null);
        }
        catch (OperationCanceledException)
        {
            // a newer search, or the pane closed
        }
        catch (Exception ex)
        {
            // Anything else lands as a failure (2026-12-06, review #3: it left "searching" up for good, and a retyped search never ran again).
            DiagnosticLog.Info(HfHub.Category, "search: " + ex.Message);
            Land(cts, key, null, HfText.Failed(ex.Message));
        }
        finally
        {
            cts.Dispose();
        }
    }

    // A search's answer (or its failure) made the list's, unless a newer search or the pane's close came first; the page shown again.
    private void Land(CancellationTokenSource cts, string key, IReadOnlyList<HfRepo>? loaded, string? failure)
    {
        lock (_gate)
        {
            if (cts.IsCancellationRequested || !ReferenceEquals(_search, cts))
            {
                return;
            }

            _loaded = loaded;
            _failure = failure;
            _loadedKey = key;
            _pendingKey = null;
            _search = null;
            Cancel(_redraw);
        }
    }

    private static void Cancel(CancellationTokenSource? cts)
    {
        try
        {
            cts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // the page it would redraw is gone
        }
    }

    // ── The repo page ───────────────────────────────────────────────────────

    // One page's state: the repo, then the header's KV shape and context and the card, each landing on its own.
    private sealed class RepoPage(HfRepo repo)
    {
        public HfRepo Repo { get; } = repo;

        public volatile bool HeaderDone;
        public HfKvShape? Shape;

        /// <summary>The quants' bytes llama.cpp keeps in system memory, read with the shape (2026-12-11, plan Item #6); null until then or when it failed.</summary>
        public HfInputs? Inputs;
        public long? HeaderContext;
        public bool ContextGated;

        // Whether the header read carried an access token (2026-12-31): the gated part names what is missing.
        public bool KeySet;

        public volatile bool CardDone;
        public string? Card;
        public bool CardCut;
        public string? BaseCard;
        public string? CardFailure;

        // The last build's stops: the Files tab's quant rows (and their quants).
        public List<int> FileStops = [];
        public List<HfQuant> FileQuants = [];

        // The settings row's content line on the Files tab (2026-12-09), set by each build.
        public int? ButtonLine;
    }

    /// <summary>
    /// A repo's page: read first (the files and sizes), then shown while the header and the card land. The ask's draft, or null. Its loads run on
    /// the page's own token, cancelled on every way out (2026-12-06, review #21: Esc left them running against the pane's, a source of 429s);
    /// the one nobody awaits then ends Canceled, never faulted. While the read runs, <paramref name="list"/> shows again with
    /// <see cref="HfText.OpeningTitle"/> as its title (2026-12-08, review fix #112: with the "Opening …" line gone the pane looked frozen); Esc
    /// then stops the read and goes back to the list.
    /// </summary>
    private async Task<string?> RepoAsync(string id, MenuPage list, int cursor, CancellationToken cancellationToken)
    {
        using var pageToken = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        try
        {
            return await RepoPageAsync(id, list, cursor, pageToken.Token).ConfigureAwait(false);
        }
        finally
        {
            Cancel(pageToken);
        }
    }

    private async Task<string?> RepoPageAsync(string id, MenuPage list, int cursor, CancellationToken cancellationToken)
    {
        // No "Opening <repo>…" notice (2026-12-07, the user's ask: it stayed over the list and took a row); the title says it (review fix #112).
        var reading = _hub.RepoAsync(id, cancellationToken);
        if (!await WhileOpeningAsync(reading, list, cursor, cancellationToken).ConfigureAwait(false))
        {
            // Esc while it opened: the list again; RepoAsync's finally stops the read, which nobody awaits now (observed, never left faulted).
            _ = reading.ContinueWith(t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            return null;
        }

        var read = await reading.ConfigureAwait(false);
        if (!read.Ok)
        {
            _pane.Error(_hub.Sentence(read, id));
            return null;
        }

        // The trending score from the loaded list's row (2026-12-11): the page's own read carries none; no row, no part (the catalog's jump, a fill's row).
        var state = new RepoPage(read.Value! with { Trending = LoadedTrending(id) });
        var loads = Task.WhenAll(LoadHeaderAsync(state, cancellationToken), LoadCardAsync(state, cancellationToken));
        var query = HfSearch.Parse(_text);
        var tabs = Tabs(state, query);
        int tab = 0, stop = -1;
        while (true)
        {
            _draft = null;
            using var stale = new CancellationTokenSource();
            if (!loads.IsCompleted)
            {
                _ = loads.ContinueWith(_ => Cancel(stale), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }

            await _info.ShowAsync(HfText.Title + " · " + state.Repo.Id, tabs, tab, cancellationToken, [OpenAction], initialStop: stop,
                stale: loads.IsCompleted ? default : stale.Token).ConfigureAwait(false);
            tab = _info.LastTab;
            stop = _info.LastStop;
            if (_settingPick is int setting)
            {
                // A settings-row button (2026-12-09): its picker over the menu pane, then the page again at its tab and stop.
                _settingPick = null;
                await PickCompareAsync(setting, cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (_installPick is int installing)
            {
                // ⬇ install (2026-12-09, Item #18): the review page over the menu pane, then the Files tab again.
                _installPick = null;
                stop = installing;
                await InstallAsync(state, installing, cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (_quantPick is int quant)
            {
                // A quant's Enter (2026-12-09, Item #19): its model page over the menu pane, then the Files tab again, unless it ended /hf.
                _quantPick = null;
                stop = quant;
                if (await QuantPageAsync(state, quant, cancellationToken).ConfigureAwait(false))
                {
                    _ended = true;
                    return null;
                }

                continue;
            }

            if (_info.Pressed is { } action)
            {
                if (action.Key == OpenAction.Key)
                {
                    _info.Status(MenuPane.NoticeKind.Notice, _open(HfHub.PageUrl(state.Repo.Id)));
                }

                continue;
            }

            return _draft;
        }
    }

    /// <summary>The trending score of the loaded list's row for <paramref name="id"/> (the case ignored), or null with no such row.</summary>
    private double? LoadedTrending(string id)
    {
        lock (_gate)
        {
            return _loaded?.FirstOrDefault(r => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase))?.Trending;
        }
    }

    /// <summary>
    /// The list shown again under <see cref="HfText.OpeningTitle"/> until <paramref name="reading"/> ends (review fix #112): the sign sits in the
    /// title's row, so it takes none of the list's. Esc gives false (the caller stops the read and shows the list as it was): the pane's own Esc,
    /// or the cleared search an Esc makes while a search is typed, which isn't applied (an Esc's pick carries no caret, an edit's does). The
    /// cursor moves as the pane leaves it, and an edit of the search is kept and searched (2026-12-08, review #46: typed keys were lost), shown
    /// on this page and on the list after the repo's page; Enter and the buttons are ignored here. True once the read ends.
    /// </summary>
    private async Task<bool> WhileOpeningAsync(Task reading, MenuPage list, int cursor, CancellationToken cancellationToken)
    {
        if (reading.IsCompleted)
        {
            return true;
        }

        using var landed = new CancellationTokenSource();
        _ = reading.ContinueWith(_ => Cancel(landed), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        var opening = list with { Title = HfText.OpeningTitle };
        while (!reading.IsCompleted)
        {
            var pick = await _pane.PickAsync(opening, cursor, cancellationToken, stale: landed.Token).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (pick is null || pick.Value is { Refresh: false, Filter.Length: 0, FilterCaret: null })
            {
                return false;
            }

            cursor = pick.Value.Row;
            if (pick.Value.FilterCaret is not int caret)
            {
                continue;
            }

            _cycle = null;
            if (pick.Value.Filter is { } typed)
            {
                _text = typed;
                _caret = caret;
                if (typed.Length == 0)
                {
                    Search(TimeSpan.Zero);
                }
                else
                {
                    SearchIfChanged();
                }
            }
            else
            {
                _caret = caret;
            }

            opening = ListPage(ViewNow(_fit(), redraw: null)).Page with { Title = HfText.OpeningTitle };
        }

        return true;
    }

    private IReadOnlyList<InfoTab> Tabs(RepoPage state, HfQuery query)
    {
        var files = new InfoTab(HfText.FilesTab, () => FilesContent(state, query))
        {
            Stops = () => state.FileStops,
            // The first quant the search named (review #58: by its bare label, as the list's filter reads it).
            // The catalog page's jump names the quant by its weights file (Item #19), else the first quant the search named.
            InitialStop = () => Math.Max(0, _openOnFile is { } file
                ? state.FileQuants.FindIndex(q => q.Paths.Any(p => string.Equals(p[(p.LastIndexOf('/') + 1)..], file, StringComparison.OrdinalIgnoreCase)))
                : state.FileQuants.FindIndex(q => HfSearch.QuantMarked(query, q))),
            // The quant cursor (2026-12-06: no StopKey, so no cursor was drawn and q copied a hidden stop): Enter opens the quant's model page
            // (Item #19) when the quant is in a catalog, else copies its tag.
            StopKey = (s, key) => Task.FromResult(key != InfoStopKey.Enter ? InfoStopResult.Ignored
                : Models is not null && Embedded is not null ? OpenQuant(s)
                : CopyQuant(state, s)),
            StopKeys = _ => HfText.FileStopKeys,
            Buttons =
            [
                // No key (2026-12-06, the user's ask: Enter is the copy, q retired): Enter reaches the copy through StopKey only while the cursor's
                // row is in view; keyed to Enter, the button would be checked first and copy a row scrolled out of sight.
                new InfoButton(HfText.CopyButton, new InfoKey(null), () => state.FileStops.Count > 0, stop => CopyQuant(state, stop)),
                new InfoButton(HfText.AskButton, new InfoKey('a'), () => state.FileStops.Count > 0, _ => Ask(HfText.AskQuant(state.Repo.Id))),
                // ⬇ install (2026-12-09, Item #18): the review page, or Install only for a catalogued quant.
                InstallButton(state),
                // The settings row in the content (2026-12-09, Items #10 and #15): compare-only, lit while it differs from the saved one.
                .. SettingButtons(),
            ],
            ButtonLine = () => state.ButtonLine,
            ButtonGutter = SettingsRowLead.Length,
        };
        var card = new InfoTab(HfText.CardTab, () => CardContent(state))
        {
            Buttons = [new InfoButton(HfText.AskButton, new InfoKey('a'), () => true, _ => Ask(HfText.AskCard(state.Repo.Id)))],
        };
        return [files, card];
    }

    /// <summary>The Files tab's settings row (2026-12-09): KV and VRAM budget (VRAM only went 2026-12-10), as the compare values read now; each press closes the pane for its picker.</summary>
    private InfoButton[] SettingButtons()
    {
        InfoButton One(int index) => new(Title(index), new InfoKey(KeyOf(index)), () => true, _ =>
        {
            _settingPick = index;
            return InfoStopResult.Close;
        })
        {
            Lit = () => index == 0 ? _what.Kv is not null : _what.Budget is not null,
            InContent = true,
        };

        return [One(0), One(1)];
    }

    private string Title(int index) => EmbeddedLlmText.SettingsButtons(Fit().Effective)[index].Title;

    private static char KeyOf(int index) => index == 0 ? EmbeddedLlmText.KvKey : EmbeddedLlmText.VramBudgetKey;

    /// <summary>
    /// A settings-row button's picker over the menu pane (2026-12-09, Items #10 and #15, the user's picks): the KV rows as <c>/settings</c>' (fit 32k … 4-bit),
    /// the value in use under the cursor and the saved one marked; the budget's typed slot with the value in use filled in
    /// (a bad value its usual error, nothing kept). A pick of the saved value clears the compare value; Esc changes nothing. Never saved.
    /// </summary>
    private async Task PickCompareAsync(int which, CancellationToken cancellationToken)
    {
        var saved = _effective();
        var now = Fit().Effective;
        try
        {
            if (which == 0)
            {
                var rows = SettingsMenu.KvCacheChoices();
                bool Is((string Word, int? Target) row, AppSettingsData data) =>
                    row.Word == EmbeddedKvCache.Effective(data.EmbeddedKvCache) && (row.Target is null || row.Target == EmbeddedFitContext.Effective(data.EmbeddedFitContext));
                var page = new MenuPage(HfText.Title + " › " + SettingsMenu.QualifiedName(SettingsField.EmbeddedKvCache),
                    [.. rows.Select(r => SettingsMenu.EmbeddedKvCacheLabel(r.Word, r.Target, marked: Is(r, saved)))], SettingsMenu.PickKeys);
                if (await _pane.PickAsync(page, Math.Max(0, rows.FindIndex(r => Is(r, now))), cancellationToken).ConfigureAwait(false) is { Button: < 0 } pick
                    && pick.Row >= 0 && pick.Row < rows.Count)
                {
                    var row = rows[pick.Row];
                    _what = Is(row, saved) ? _what with { Kv = null, Target = null } : _what with { Kv = row.Word, Target = row.Target };
                }

                return;
            }

            if (Input is not { } input)
            {
                return;
            }

            string field = SettingsMenu.QualifiedName(SettingsField.EmbeddedVramBudget);
            string initial = EmbeddedVramBudget.Word(now.EmbeddedVramBudget);   // fit, off or the number (2026-12-11)
            var slot = new MenuPage(HfText.Title + " › " + field, [Markup.Escape(field)], SettingsMenu.EditKeys);
            var result = await _pane.EditAsync(slot, 0, input, initial, allowEmpty: false, cancellationToken).ConfigureAwait(false);
            if (result is not InputResult.Submitted { Text: var text })
            {
                return;
            }

            if (EmbeddedVramBudget.Parse(text) is not { } parsed)
            {
                _info.Status(MenuPane.NoticeKind.Error, field + " " + EmbeddedVramBudget.Error + "; keeping " + initial + ".");
                return;
            }

            _what = _what with { Budget = parsed == EmbeddedVramBudget.Effective(saved.EmbeddedVramBudget) ? null : parsed };
        }
        finally
        {
            _pane.Close();
        }
    }

    /// <summary>The catalog model behind the quant at <paramref name="stop"/> (Item #19), when the model page can open: a catalog entry, the page's home and the service set.</summary>
    private EmbeddedModel? CatalogModel(RepoPage state, int stop) =>
        Models is not null && Embedded is not null && stop >= 0 && stop < state.FileQuants.Count ? _fit().Local.EntryFor(state.Repo, state.FileQuants[stop]) : null;

    private InfoStopResult OpenQuant(int stop)
    {
        _quantPick = stop;
        return InfoStopResult.Close;
    }

    /// <summary>
    /// The quant's model page (2026-12-09, Item #19), the catalog's own page under <c>/hf</c>'s crumb with <i>Copy file name</i> on it. True when it
    /// handed a model over or jumped: <c>/hf</c> ends and the screen takes it.
    /// </summary>
    private async Task<bool> QuantPageAsync(RepoPage state, int stop, CancellationToken cancellationToken)
    {
        if (Models is not { } models || Embedded is not { } embedded)
        {
            return false;
        }

        if (CatalogModel(state, stop) is not { } model)
        {
            // In no catalog (Item #19's table): Install… (the review page), Copy file name, Back.
            await UncataloguedPageAsync(state, stop, cancellationToken).ConfigureAwait(false);
            return false;
        }

        string crumb = HfText.Title + " › " + state.Repo.Id + " › " + state.FileQuants[stop].Label;
        try
        {
            // The pickers read the page's own repo when it is at the build's commit (2026-12-11), else the repo at that commit.
            Func<EmbeddedModel, CancellationToken, Task<(HfRepo? Repo, string? Error)>> repoAt = async (m, token) =>
            {
                if (string.Equals(state.Repo.Revision, m.Revision, StringComparison.OrdinalIgnoreCase))
                {
                    return (state.Repo, null);
                }

                var read = await _hub.RepoAtAsync(m.Repository, m.Revision, token).ConfigureAwait(false);
                return read.Ok ? (read.Value, null) : (null, _hub.Sentence(read, m.Repository));
            };
            return await models.ModelPageAsync(embedded, model, ModelPageView.HuggingFace, crumb, cancellationToken, reply: Reply, repoAt: repoAt, copy: () =>
            {
                var (ok, line) = CopyQuantLine(state, stop);
                if (ok)
                {
                    _pane.Notice(line);
                }
                else
                {
                    _pane.Error(line);
                }

                return ok;
            }).ConfigureAwait(false) == ModelPageEnd.Closed;
        }
        finally
        {
            _pane.Close();
        }
    }

    /// <summary>
    /// An uncatalogued quant's page (Item #19): <i>Install…</i> opens the review page; <i>Copy file name</i>; Back. A refused install stays here
    /// with its reason on the page (2026-12-31, the user's report: the pane closed at once and took the reason with it), and a gated one adds
    /// <i>Open on huggingface.co</i>, where the terms are.
    /// </summary>
    private async Task UncataloguedPageAsync(RepoPage state, int stop, CancellationToken cancellationToken)
    {
        if (Models is not { } models || Embedded is not { } embedded)
        {
            return;
        }

        string crumb = HfText.Title + " › " + state.Repo.Id + " › " + state.FileQuants[stop].Label;
        bool terms = false;
        int cursor = 2;
        try
        {
            while (true)
            {
                var quant = state.FileQuants[stop];
                string status = HfText.NotInAnyCatalog + " · " + Speech.ModelStore.SizeLabel(quant.Bytes ?? 0);
                string[] picks = [HfText.InstallReviewRow, .. terms ? new[] { HfText.OpenTermsRow } : [], EmbeddedLlmText.CopyFileNameRow, SettingsMenu.BackRow];
                var page = new MenuPage(crumb, [Theme.DimMarkup(status), "", .. picks.Select(p => Markup.Escape(p))], SettingsMenu.PickKeys)
                {
                    Notes = new HashSet<int> { 0, 1 },
                };
                if (await _pane.PickAsync(page, cursor, cancellationToken).ConfigureAwait(false) is not { Button: < 0, Row: >= 2 and var row } || picks[row - 2] == SettingsMenu.BackRow)
                {
                    return;
                }

                cursor = row;
                string picked = picks[row - 2];
                if (picked == HfText.InstallReviewRow)
                {
                    var said = await ReviewAsync(models, embedded, state, quant, cancellationToken).ConfigureAwait(false);
                    if (said is { Refused: true } refused)
                    {
                        terms = refused.Gated;
                        _pane.Error(refused.Text);
                        continue;
                    }

                    SayOnFiles(said);
                    return;
                }

                if (picked == HfText.OpenTermsRow)
                {
                    _pane.Notice(_open(HfHub.PageUrl(state.Repo.Id)));
                    cursor = 2;   // then Install… again
                    continue;
                }

                if (picked == EmbeddedLlmText.CopyFileNameRow)
                {
                    var (ok, line) = CopyQuantLine(state, stop);
                    if (ok)
                    {
                        _pane.Notice(line);
                    }
                    else
                    {
                        _pane.Error(line);
                    }
                }
            }
        }
        finally
        {
            _pane.Close();
        }
    }

    /// <summary>The quant's tag copied (<see cref="CopyQuant"/>'s work): whether it went, and the line that says so.</summary>
    private (bool Ok, string Line) CopyQuantLine(RepoPage state, int stop)
    {
        var quant = state.FileQuants[stop];
        if (HfReport.QuantTag(quant, state.Repo.Files.Select(f => f.Path).ToList()) is not { } tag)
        {
            return (false, HfText.NoUniqueTag);
        }

        string reference = state.Repo.Id + ":" + tag;
        bool copied = _copy(reference);
        return (copied, copied ? HfText.CopiedQuant(reference, tag == quant.Label) : HfText.CopyFailed);
    }

    private InfoStopResult CopyQuant(RepoPage state, int stop)
    {
        if (stop < 0 || stop >= state.FileQuants.Count)
        {
            return InfoStopResult.Ignored;
        }

        // The tag that names this quant's file alone (2026-12-06, the user's pick), the Ollama hint only for a bare label; none, nothing copied
        // (2026-12-07, review #22: the stem would have loaded another file).
        var quant = state.FileQuants[stop];
        if (HfReport.QuantTag(quant, state.Repo.Files.Select(f => f.Path).ToList()) is not { } tag)
        {
            _info.Status(MenuPane.NoticeKind.Error, HfText.NoUniqueTag);
            return InfoStopResult.Stay;
        }

        string reference = state.Repo.Id + ":" + tag;
        bool copied = _copy(reference);
        _info.Status(copied ? MenuPane.NoticeKind.Notice : MenuPane.NoticeKind.Error, copied ? HfText.CopiedQuant(reference, tag == quant.Label) : HfText.CopyFailed);
        return InfoStopResult.Stay;
    }

    private InfoStopResult Ask(string draft)
    {
        if (!_effective().HuggingFaceTools)
        {
            _info.Status(MenuPane.NoticeKind.Notice, HfText.AskOffNotice);
            return InfoStopResult.Stay;
        }

        _draft = draft;
        return InfoStopResult.Close;
    }

    private async Task LoadHeaderAsync(RepoPage state, CancellationToken cancellationToken)
    {
        try
        {
            var (shape, context, failure, inputs) = await HfRepoTool.ReadShapeAsync(_hub, state.Repo, cancellationToken).ConfigureAwait(false);
            state.Inputs = inputs;   // the quants' bytes kept in system memory (2026-12-11, Item #6)
            state.Shape = shape;
            state.HeaderContext = context;
            state.ContextGated = failure == HfFailure.Gated;
            state.KeySet = _hub.KeySet;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // No column, no error line; every failure caught, as LoadCardAsync's (2026-12-08, review fix #117: a header parse throw faulted the
            // loads task nobody awaits, an unobserved-task error in the crash log).
            DiagnosticLog.Info(HfHub.Category, "header: " + ex.Message);
        }
        finally
        {
            state.HeaderDone = true;
        }
    }

    private async Task LoadCardAsync(RepoPage state, CancellationToken cancellationToken)
    {
        try
        {
            var card = await _hub.CardAsync(state.Repo.Id, cancellationToken).ConfigureAwait(false);
            if (!card.Ok)
            {
                state.CardFailure = card.Failure switch
                {
                    HfFailure.Gated => HfText.GatedCard(_hub.KeySet),
                    HfFailure.NotFound => HfText.NoCard,
                    _ => _hub.Sentence(card, state.Repo.Id),
                };
            }
            else
            {
                state.Card = HfCard.Clean(card.Value!);
                state.CardCut = card.Cut;
            }

            // A thin card (or none) with a base model: the base model's card follows.
            if ((state.Card is null ? card.Failure == HfFailure.NotFound : HfCard.IsThin(state.Card)) && state.Repo.BaseModel is { } baseId && HfHub.IsRepoId(baseId))
            {
                var baseCard = await _hub.CardAsync(baseId, cancellationToken).ConfigureAwait(false);
                if (baseCard.Ok)
                {
                    state.BaseCard = HfCard.Clean(baseCard.Value!);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Observed and said (review #3), never left unobserved for the crash log.
            state.CardFailure ??= HfText.Failed(ex.Message);
        }
        finally
        {
            state.CardDone = true;
        }
    }

    private int BodyWidth => Math.Max(40, _width() - 4);

    /// <summary>
    /// The Files tab (2026-12-06, the user's layout): the header in two rows (what the model is, how it does here), wrapped and never cut (the
    /// running line went later that day, the user's ask: the grid's <c>running</c> cell and vs-running column say it); the settings row; the headed
    /// quant table (the stops); the side files in the table's columns; the estimate's note when some size is one; then the legend (at the bottom since
    /// 2026-12-10, the user's ask, as <c>/server</c>'s and the catalog's; above the table until then). Blank rows between. One renderable a drawn row,
    /// so a stop's line index is the drawn row the cursor goes on.
    /// </summary>
    private IRenderable FilesContent(RepoPage state, HfQuery query)
    {
        var fit = Fit().WithInputs(state.Inputs);
        var repo = state.Repo;
        int width = BodyWidth;
        var lines = new List<IRenderable>();
        void Wrapped(string text, bool dim = false)
        {
            foreach (string row in MenuPane.CaptionRows(text, width, int.MaxValue))
            {
                lines.Add(new Markup(dim ? Theme.DimMarkup(row) : Markup.Escape(row)));
            }
        }

        void Blank() => lines.Add(new Text(" "));

        var (what, here) = HeadLines(state, fit);
        Wrapped(what);
        Wrapped(here);
        Blank();
        // The settings row (2026-12-09, Items #10 and #15) in the rows' gutter (2026-12-07, the user's ask); the fit legend, in the gutter too so
        // its ✅ sits over the rows' marks, goes last (2026-12-10), naming only the marks the rows carry (Item #7).
        state.ButtonLine = lines.Count;
        var settingButtons = EmbeddedLlmText.SettingsButtons(fit.Effective, (_what.Kv is not null, _what.Budget is not null));
        lines.Add(new FittedMarkup(SettingsRowLead + InfoPane.ButtonRowMarkup([.. settingButtons.Select(b => b.Title)], Enumerable.Range(0, settingButtons.Count).Where(i => settingButtons[i].On).ToHashSet())));
        var quants = fit.Quants(repo);
        bool context = state.Shape is not null && fit.HasMarks;
        long? modelContext = state.HeaderContext ?? repo.Context;
        var rowMarks = quants.Where(q => !q.ForkOnly).Select(q => fit.RowFor(repo, q, context ? state.Shape : null, modelContext).Mark).OfType<FitMark>().ToHashSet();
        void Legend()
        {
            var legend = LegendLines(fit, width, rowMarks);
            if (legend.Count == 0)
            {
                return;
            }

            Blank();
            foreach (string row in legend)
            {
                lines.Add(new Markup(Theme.DimMarkup(row)));
            }
        }

        Blank();
        state.FileStops = [];
        state.FileQuants = [];
        if (quants.Count == 0)
        {
            Wrapped(HfText.NoGguf, dim: true);
            foreach (var file in repo.Files)
            {
                // Cut, never wrapped: CaptionRows would drop the rows' indent.
                lines.Add(new Markup(Markup.Escape(TextCells.Cut(Gutter + UntrustedText.OneLine(file.Path) + (file.Bytes is { } b ? "  " + HfText.Gb(b) : ""), width))));
            }

            Legend();
            return new Rows(lines);
        }

        var columns = QuantColumnsOf(repo, quants, fit, context ? state.Shape : null, modelContext);
        // The column's heading whenever it is drawn: a fork-only quant's note takes it with no header read (2026-12-07).
        lines.Add(new Markup(Theme.DimMarkup(TextCells.Cut(HeadingRow(columns, columns.Context > 0 ? fit.ContextHeading() : null), width))));
        bool estimate = false;
        foreach (var q in quants)
        {
            state.FileStops.Add(lines.Count);
            state.FileQuants.Add(q.Quant);
            estimate |= !q.Exact;
            lines.Add(new Markup(QuantRow(repo, q, fit, context ? state.Shape : null, state.HeaderContext ?? repo.Context, columns, HfSearch.QuantMarked(query, q.Quant), width,
                Embedded is { } embedded ? m => SettingsMenu.DownloadWordsOf(embedded.ModelsDirectory, m) : null)));
        }

        if (repo.Quants.Mmproj.Count + repo.Quants.Drafters.Count + repo.Quants.Other.Count > 0)
        {
            Blank();
        }

        foreach (var m in repo.Quants.Mmproj)
        {
            lines.Add(new Markup(Theme.DimMarkup(SideRow(columns, EmbeddedLlmText.VisionGlyph, HfText.MmprojName, m.Bytes is { } b ? HfText.Size(b) : "", ProjectorNote(fit.Effective), UntrustedText.OneLine(m.Path), width))));
        }

        foreach (var d in repo.Quants.Drafters)
        {
            lines.Add(new Markup(Theme.DimMarkup(SideRow(columns, EmbeddedLlmText.DrafterGlyph, HfText.DrafterName, d.Bytes is { } b ? HfText.Size(b) : "", DrafterNote(fit.Effective), UntrustedText.OneLine(d.Path), width))));
        }

        if (repo.Quants.Other.Count > 0)
        {
            lines.Add(new Markup(Theme.DimMarkup(SideRow(columns, "", HfText.OtherName, HfText.Size(repo.Quants.Other.Sum(f => f.Bytes ?? 0)), HfText.FileCount(repo.Quants.Other.Count), "", width))));
        }

        if (estimate)
        {
            lines.Add(new Markup(Theme.DimMarkup(HfText.EstimateNote)));
        }

        Legend();
        return new Rows(lines);
    }

    /// <summary>
    /// The page's header in two parts (2026-12-06): what the model is (architecture · parameters · active · context · license) and how it does
    /// here (⬇ · ♥ · updated · imatrix · catalog · gated).
    /// </summary>
    private static (string What, string Here) HeadLines(RepoPage state, HfFit fit)
    {
        var repo = state.Repo;
        var what = new List<string>();
        if (repo.Architecture is { } arch)
        {
            what.Add(UntrustedText.OneLine(arch));
        }

        if (repo.Params is { } p)
        {
            what.Add(HfText.ParamsPart(p, repo.ParamsFromName, repo.NamedParams));
        }

        if (repo.ActiveParams is { } a)
        {
            what.Add(HfText.ActivePart(a));
        }

        if ((state.HeaderContext ?? repo.Context) is { } c)
        {
            what.Add(HfText.ContextPart(c));
        }

        if (repo.DraftKinds.Count > 0)
        {
            what.Add(HfText.DraftKindsPart(repo.DraftKinds));   // 2026-12-12, the user's ask
        }

        what.Add(HfText.LicenseWords(repo, UntrustedText.OneLine));
        var here = new List<string> { HfText.DownloadsPart(repo.Downloads), HfText.LikesPart(repo.Likes) };
        if (repo.Trending is { } trending)
        {
            here.Add(HfText.TrendingPart(trending));   // after ♥ (2026-12-11, the user's pick): the loaded list's figure, RepoPageAsync's merge
        }

        if (repo.Updated is { } updated)
        {
            here.Add(HfText.UpdatedPart(updated));
        }

        if (repo.Imatrix)
        {
            here.Add(HfText.ImatrixNote);
        }

        var catalog = fit.Local.CatalogFor(repo);
        if (catalog.Count > 0)
        {
            here.Add(HfText.InCatalog(catalog.Count, fit.Local.IsInstalled(repo)));
        }

        if (repo.Gated)
        {
            here.Add(HfText.GatedPart(state.ContextGated, state.KeySet));
        }

        return (string.Join(" · ", what), string.Join(" · ", here));
    }

    /// <summary>The table's columns over every quant and side file: the label's width, the context's (heading or widest value), the running column.</summary>
    public static HfQuantColumns QuantColumnsOf(HfRepo repo, IReadOnlyList<HfQuantFit> quants, HfFit fit, HfKvShape? shape, long? modelContext)
    {
        ArgumentNullException.ThrowIfNull(repo);
        ArgumentNullException.ThrowIfNull(quants);
        ArgumentNullException.ThrowIfNull(fit);
        var names = quants.Select(q => q.Quant.Title).Concat([HfText.QuantHeading(null)[0], HfText.MmprojName, HfText.DrafterName, HfText.OtherName]);
        int label = names.Max(TextCells.Width);
        int context = 0;
        if (shape is not null || quants.Any(q => q.ForkOnly))   // a fork-only quant's note takes the column too (2026-12-07)
        {
            context = Math.Max(TextCells.Width(fit.ContextHeading()), quants.Select(q => TextCells.Width(ContextOf(repo, q, fit, shape, modelContext))).DefaultIfEmpty(0).Max());
        }

        return new HfQuantColumns(label, context);
    }

    private static string ContextOf(HfRepo repo, HfQuantFit q, HfFit fit, HfKvShape? shape, long? modelContext) =>
        q.ForkOnly ? HfText.ForkOnlyNote : fit.RowFor(repo, q, shape, modelContext).Pick is { } pick ? HfReport.ContextWords(pick, fit, ctxWord: false) : "";   // no ctx under Context (P8 Item #8)

    /// <summary>The table's heading, its cells set to <see cref="QuantRow"/>'s widths. Pure.</summary>
    public static string HeadingRow(HfQuantColumns columns, string? context)
    {
        ArgumentNullException.ThrowIfNull(columns);
        var titles = HfText.QuantHeading(context);
        int at = 0;
        string Next() => titles[at++];
        string row = new string(' ', HfQuantColumns.Lead) + TextCells.Cell(Next(), columns.Label) + " ";
        string size = Next();
        row += new string(' ', Math.Max(0, HfQuantColumns.SizeCells - TextCells.Width(size))) + size + "  ";
        if (context is not null)
        {
            row += TextCells.Cell(Next(), columns.Context) + " ";
        }

        row += TextCells.Cell(Next(), HfQuantColumns.MarksCells) + "  ";
        return row + Next();
    }

    /// <summary>
    /// A quant's row on the Files tab (2026-12-06, the user's layout): two blanks for the cursor's pointer, the mark, the label (in the accent color
    /// when the search <paramref name="named"/> it: the ▸ went, the pointer replacing only blanks; a shared label with its tier), the size, the
    /// context, the catalog marks (📦 ✓; ● went 2026-12-06), the size difference from the running model while one runs (<c>running</c> on its own
    /// row), the file; each cell set to its exact width, escaped, the row cut to
    /// <paramref name="width"/>. Markup. Pure.
    /// </summary>
    /// <remarks><paramref name="live"/> (2026-12-09, Item #19): a catalogued quant's download words after the file, dim (<c>⬇ 45% · …</c>), read at each draw.</remarks>
    public static string QuantRow(HfRepo repo, HfQuantFit q, HfFit fit, HfKvShape? shape, long? modelContext, HfQuantColumns columns, bool named = false, int width = int.MaxValue,
        Func<EmbeddedModel, string?>? live = null)
    {
        ArgumentNullException.ThrowIfNull(repo);
        ArgumentNullException.ThrowIfNull(q);
        ArgumentNullException.ThrowIfNull(fit);
        ArgumentNullException.ThrowIfNull(columns);
        // The mark and the context from one reckoning (2026-12-07, review #23), so a row never reads ⚠️ beside —.
        var (rowMark, pick) = fit.RowFor(repo, q, shape, modelContext);
        var entry = fit.Local.EntryFor(repo, q.Quant);
        bool runningEntry = entry is not null && fit.Local.Running is { } r && entry.Id == r.Id;
        // The running quant's label in the in-use mark (2026-12-09, Item #9: the vs running column and its running cell went), as /server's row in use.
        var cells = new List<(string Text, bool Accent, bool Dim, bool Marked)>
        {
            (Gutter + TextCells.Cell(rowMark is { } m ? EmbeddedLlmText.FitGlyph(m) : "", 2) + " ", false, false, false),
            (TextCells.Cell(q.Quant.Title, columns.Label), named && !runningEntry, false, runningEntry),
        };
        string size = (q.Exact ? "" : "~") + HfText.Gb(q.Bytes);
        cells.Add((" " + new string(' ', Math.Max(0, HfQuantColumns.SizeCells - TextCells.Width(size))) + size + "  ", false, false, false));
        if (columns.Context > 0)
        {
            // A fork-only quant's cell names why it has neither a mark nor a context (2026-12-07), dim.
            cells.Add(q.ForkOnly
                ? (TextCells.Cell(HfText.ForkOnlyNote, columns.Context) + " ", false, true, false)
                : (TextCells.Cell(pick is null ? "" : HfReport.ContextWords(pick, fit, ctxWord: false), columns.Context) + " ", false, false, false));   // P8 Item #8
        }

        string marks = TextCells.Cell(entry is not null ? HfText.CatalogGlyph : "", 2) + " "
            + TextCells.Cell(entry is not null && fit.Local.Installed(entry) ? HfText.InstalledGlyph : "", 1);
        cells.Add((TextCells.Cell(marks, HfQuantColumns.MarksCells) + "  ", false, false, false));
        cells.Add((UntrustedText.OneLine(q.Quant.Shown), false, false, false));
        if (entry is not null && live?.Invoke(entry) is { } words)
        {
            cells.Add(("  " + words, false, true, false));
        }

        var markup = new System.Text.StringBuilder();
        int left = width;
        foreach (var (text, accent, dim, inUse) in cells)
        {
            if (left <= 0)
            {
                break;
            }

            string shown = TextCells.Width(text) <= left ? text : TextCells.Cut(text, left);
            left -= TextCells.Width(shown);
            markup.Append(inUse ? Theme.MarkedMarkup(shown) : accent ? Theme.AccentMarkup(shown) : dim ? Theme.DimMarkup(shown) : Markup.Escape(shown));
        }

        return markup.ToString();
    }

    /// <summary>The projector row's note: <see cref="HfText.ProjectorCounted"/> while a start would load it (<see cref="EmbeddedFit.CountsProjector"/>), else none.</summary>
    public static string ProjectorNote(AppSettingsData effective) => EmbeddedFit.CountsProjector(effective) ? HfText.ProjectorCounted : "";

    /// <summary>The drafter row's note (2026-12-06, the user's ask): <see cref="HfText.DrafterCounted"/> while <see cref="EmbeddedFit.CountsDrafter"/>, else none.</summary>
    public static string DrafterNote(AppSettingsData effective) => EmbeddedFit.CountsDrafter(effective) ? HfText.DrafterCounted : "";

    /// <summary>The cursor's gutter as blanks (<see cref="HfQuantColumns.Gutter"/>): every Files-tab row and the fit legend start with it.</summary>
    private static readonly string Gutter = new(' ', HfQuantColumns.Gutter);

    /// <summary>
    /// The settings row's lead: the gutter less one, since each title carries a space before it, so 🎚️ sits in the marks' column as the legend's ✅
    /// does (2026-12-10, the user's ask, as <c>/server</c>'s <see cref="MenuPane.ButtonRowLead"/>). Its clicks are read from the same cell.
    /// </summary>
    private static readonly string SettingsRowLead = new(' ', HfQuantColumns.Gutter - 1);

    /// <summary>
    /// The Files tab's fit legend (<see cref="HfReport.LegendRow"/>, or why there are no marks) wrapped to <paramref name="width"/> less the gutter,
    /// each row led by <see cref="HfQuantColumns.Gutter"/> blanks (2026-12-07, the user's ask: its ✅ in the rows' mark column; column 0 until
    /// then). Since 2026-12-09 (Item #7, the user's pick) only the marks in <paramref name="shown"/>, the rows' own, then the GPU size; null shows
    /// every mark the settings allow (the tool's form). Plain text. Pure.
    /// </summary>
    public static IReadOnlyList<string> LegendLines(HfFit fit, int width, IReadOnlySet<FitMark>? shown = null)
    {
        ArgumentNullException.ThrowIfNull(fit);
        return [.. MenuPane.CaptionRows(HfReport.LegendRow(fit, shown), Math.Max(1, width - HfQuantColumns.Gutter), int.MaxValue).Select(row => Gutter + row)];
    }

    /// <summary>
    /// A side file's row in the table's columns: its glyph in the fit mark's place (👁️ a projector, ⚡ a drafter, the list's own; 2026-12-06,
    /// the user's ask; blank for <c>other</c>), its name under Quant, its size under Size, a note from Context on, its path under File. Plain text.
    /// </summary>
    public static string SideRow(HfQuantColumns columns, string glyph, string name, string size, string note, string path, int width = int.MaxValue)
    {
        int noteCells = (columns.Context > 0 ? columns.Context + 1 : 0) + HfQuantColumns.MarksCells + 2;
        string row = Gutter + TextCells.Cell(glyph, 2) + " " + TextCells.Cell(name, columns.Label) + " "
            + new string(' ', Math.Max(0, HfQuantColumns.SizeCells - TextCells.Width(size))) + size + "  "
            + (TextCells.Width(note) < noteCells ? TextCells.Cell(note, noteCells) : note + "  ")
            + path;
        return TextCells.Cut(row.TrimEnd(), width);
    }

    // The Card tab: the cleaned README as Markdown (soft breaks as spaces), a cut card said, the base model's card after a thin one.
    private static IRenderable CardContent(RepoPage state)
    {
        if (!state.CardDone)
        {
            return new Markup(Theme.DimMarkup(HfText.Working));
        }

        var parts = new List<IRenderable>();
        if (state.Card is { } card)
        {
            parts.Add(MarkdownView.Of(card, new MarkdigParser()));
            if (state.CardCut)
            {
                parts.Add(new Markup(Theme.DimMarkup(HfText.CardCut)));
            }
        }
        else if (state.CardFailure is { } failed)
        {
            parts.Add(new Markup(Theme.DimMarkup(failed)));
        }

        if (state.BaseCard is { } baseCard && state.Repo.BaseModel is { } baseId)
        {
            parts.Add(new Text(" "));
            parts.Add(new Markup(Theme.DimMarkup(HfText.BaseCardFollows(baseId))));
            parts.Add(new Text(" "));
            parts.Add(MarkdownView.Of(baseCard, new MarkdigParser()));
        }

        return parts.Count == 1 ? parts[0] : new Rows(parts);
    }
}

using System.Globalization;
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
/// pure: the search typed, the tab (0 GGUF, 1 All) and sort, the rows of the last answer (null before one, or after a failure), the non-chat repos
/// the GGUF tab hid, the failure's sentence, whether a search waits or runs, the fit marks, the completion offered (its line) and the ghost drawn.
/// </summary>
internal sealed record HfListView(
    string Text,
    int Tab,
    int Sort,
    IReadOnlyList<HfRepo>? Loaded,
    int Hidden,
    string? Failure,
    bool Pending,
    HfFit Fit,
    HfOffer? Offer,
    string? Ghost,
    int Width);

/// <summary>
/// <c>/hf</c>'s pane (2026-12-05, the user's idea): Hugging Face browsed and searched, nothing downloaded. The list (GGUF │ All, each with the five
/// sorts) where typing is the search: the loaded rows filter at once, Hugging Face is asked again after a pause; Tab completes the last word while a
/// ghost shows. Enter opens a repo's page (Files │ Quants │ Card) on the info pane: <c>q</c> copies a quant's reference, <c>a</c> drafts a question,
/// <c>o</c> opens it on huggingface.co, <c>c</c> copies the id. The ask's draft is handed back; the host places it.
/// </summary>
internal sealed class HfMenu
{
    /// <summary>The search box's length (<see cref="MenuPage.FilterMaxLength"/>): a query with keywords outruns the lists' 40.</summary>
    public const int FilterMaxLength = 120;

    /// <summary>The pause after the last key before Hugging Face is asked again: one request per pause, not per key.</summary>
    public static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(600);

    /// <summary>The shortest the id column gets before ♥, then ⬇, then the capability columns give way.</summary>
    public const int MinIdCells = 28;

    /// <summary>The ⟳ button's index and the hidden F5's, on the list page.</summary>
    public const int RefreshIndex = 0;

    public const int F5Index = 1;

    // The page's pane-wide actions: o opens the repo on huggingface.co, c copies its id.
    private static readonly InfoAction OpenAction = new(HfText.OpenAction, 'o', HfText.OpenAction);
    private static readonly InfoAction CopyIdAction = new(HfText.CopyIdAction, 'c', HfText.CopyIdAction);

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
    private int _tab;
    private int _sort;
    private IReadOnlyList<HfRepo>? _loaded;
    private int _hidden;
    private string? _failure;
    private string? _loadedKey;
    private string? _pendingKey;
    private CancellationTokenSource? _search;
    private CancellationTokenSource? _redraw;
    private CancellationToken _outer;

    // A Tab's completion, while a second Tab would swap in the next match: the text before the word, the offer, the match put in.
    private (string Before, HfOffer Offer, int Index)? _cycle;

    // The repo page's ask, set by its button before the pane closes.
    private string? _draft;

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
    /// The list page for <paramref name="view"/>, and the repos behind its rows (none while a placeholder shows). Both tabs and every sort carry the
    /// same rows, caption, hint and search (the pane takes them from the shown leaf); the note, the ghost and the buttons sit on the page. Pure.
    /// </summary>
    public static (MenuPage Page, IReadOnlyList<HfRepo> Shown) ListPage(HfListView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        var query = HfSearch.Parse(view.Text);
        var fit = view.Fit;
        Func<HfRepo, bool>? fits = fit.HasMarks ? fit.Fits : null;
        var shown = view.Loaded is { } loaded ? loaded.Where(r => HfSearch.Matches(query, r, fits)).ToList() : [];
        int width = Math.Max(MinIdCells + 20, view.Width);
        var rows = shown.Select(r => RowMarkup(r, fit, width)).ToList();
        bool placeholder = rows.Count == 0;
        if (placeholder)
        {
            string line = view.Loaded is null ? view.Failure ?? HfText.Searching
                : view.Pending ? HfText.NoLoadedMatch
                : HfText.NothingMatches(view.Text.Trim(), view.Tab == 0 ? view.Hidden : 0);
            rows.Add(Theme.DimMarkup(line));
        }

        string caption = HfText.SearchRow(view.Text) + "\n" + SecondRow(view, query, shown.Count) + "\n" + HfText.ListLegendTail;
        string hint = HfText.ListHint(view.Text.Length > 0, view.Ghost is { Length: > 0 });
        var tabs = new[] { HfText.GgufTab, HfText.AllTab }.Select(title =>
        {
            var leaves = HfText.Sorts.Select(s => Leaf(new MenuTab(s.Title, rows), caption, hint, view.Text, placeholder)).ToList();
            return Leaf(new MenuTab(title, rows), caption, hint, view.Text, placeholder) with { SubTabs = leaves, Sub = Math.Clamp(view.Sort, 0, leaves.Count - 1) };
        }).ToList();
        string? note = !fit.Service ? null : fit.WhyNone is { } why ? EmbeddedLlmText.FitNoneCaption(why) : EmbeddedLlmText.FitMarksLegend;
        var page = MenuPage.Tabbed(HfText.Title, tabs, Math.Clamp(view.Tab, 0, 1), hint) with
        {
            Buttons = [new MenuButton(HfText.RefreshButton, null), new MenuButton("F5", null) { Hidden = true, NamedKey = ConsoleKey.F5, OnAnyPage = true }],
            TabButtons = true,
            CaptionKeepLines = true,
            CaptionGrows = true,
            CaptionNote = note,
            CaptionGhost = view.Ghost is { Length: > 0 } ghost ? ghost : null,
            FilterMaxLength = FilterMaxLength,
            Footer = (_, row) => row >= 0 && row < shown.Count ? new MenuFooter(HfReport.Footer(shown[row], fit.Local)) { KeepLines = true } : null,
        };
        return (page, shown);
    }

    private static MenuTab Leaf(MenuTab tab, string caption, string hint, string filter, bool placeholder) =>
        tab with { Caption = caption, Hint = hint, Filter = filter, Placeholder = placeholder };

    // The caption's second row: the counts, then the completion's offer or how the search was read.
    private static string SecondRow(HfListView view, HfQuery query, int shown)
    {
        string sort = HfText.Sorts[Math.Clamp(view.Sort, 0, HfText.Sorts.Count - 1)].Title;
        string counts = view.Loaded is { } loaded ? HfText.Counts(shown, loaded.Count, query.AppliesLocally, view.Tab == 0 ? view.Hidden : 0, sort) : "sorted by " + sort;
        string reading = HfSearch.Reading(query, view.Fit.FitsNote);
        return counts + (view.Offer is { } offer ? " · " + HfComplete.Line(offer) : reading.Length > 0 ? " · " + reading : "");
    }

    /// <summary>
    /// One list row: the id, sizes, the best fit, the capability columns, the license and here marks, downloads and likes. On a narrow window ♥
    /// goes first, then ⬇, then the capability columns; the id is cut last, with an ellipsis. Every part escaped. Pure.
    /// </summary>
    public static string RowMarkup(HfRepo repo, HfFit fit, int width)
    {
        ArgumentNullException.ThrowIfNull(repo);
        ArgumentNullException.ThrowIfNull(fit);
        string sizes = Pad(HfReport.Sizes(repo), 20);
        string best = Pad(HfReport.BestFit(fit.Best(repo)), 20);
        string caps = HfReport.Capabilities(repo);
        string marks = HfReport.Marks(repo) + HfReport.Here(repo, fit.Local);
        string downloads = "  ⬇ " + HfRepo.CountLabel(repo.Downloads).PadLeft(7);
        string likes = "  ♥ " + HfRepo.CountLabel(repo.Likes).PadLeft(5);
        var optional = new List<string> { caps, downloads, likes };
        int Fixed() => TextCells.Width(sizes) + TextCells.Width(best) + TextCells.Width(marks) + optional.Sum(TextCells.Width) + 4;
        // ♥ first, then ⬇, then the capability columns.
        while (optional.Count > 0 && width - Fixed() < MinIdCells)
        {
            optional.RemoveAt(optional.Count - 1);
        }

        string id = Pad(ScreenPane.Fit(repo.Id, Math.Max(8, width - Fixed())), Math.Max(8, width - Fixed()));
        string capsShown = optional.Count > 0 ? optional[0] : "";
        string rest = string.Concat(optional.Skip(1));
        return Markup.Escape(id) + "  " + Markup.Escape(sizes) + Markup.Escape(best) + Markup.Escape(capsShown) + Markup.Escape(marks) + Theme.DimMarkup(rest);
    }

    private static string Pad(string text, int cells) => text + new string(' ', Math.Max(1, cells - TextCells.Width(text)));

    // ── The loop ────────────────────────────────────────────────────────────

    /// <summary>
    /// Shows the list searched for <paramref name="initial"/> until Esc; the draft a repo page's ask made, or null. The host puts it on the draft
    /// line (at the idle line) or keeps it for after the reply (under one).
    /// </summary>
    public async Task<string?> ShowAsync(string initial, CancellationToken cancellationToken)
    {
        _outer = cancellationToken;
        _text = initial ?? "";
        try
        {
            Search(TimeSpan.Zero);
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

    // The key of what Hugging Face was (or is being) asked: the search's server part, the tab and the sort.
    private static string KeyOf(string text, int tab, int sort) =>
        HfSearch.ServerKey(HfSearch.Parse(text)) + "|" + tab.ToString(CultureInfo.InvariantCulture) + "|" + sort.ToString(CultureInfo.InvariantCulture);

    private async Task<string?> BrowseAsync(CancellationToken cancellationToken)
    {
        int cursor = 0;
        while (true)
        {
            var fit = _fit();
            HfListView view;
            lock (_gate)
            {
                HfOffer? offer = _cycle is { } c ? c.Offer : HfComplete.For(_text, _loaded ?? [], fit.FitsNote ?? HfText.FitsNoteFixed);
                string? ghost = _cycle is { } cycling ? HfText.CycleGhost(cycling.Offer.Matches[(cycling.Index + 1) % cycling.Offer.Matches.Count].Word) : offer?.Ghost;
                view = new HfListView(_text, _tab, _sort, _loaded, _hidden, _failure, _pendingKey is not null, fit, offer, ghost, _width() - 4);
            }

            var (built, shown) = ListPage(view);
            using var redraw = new CancellationTokenSource();
            // A switch of tab or sort (sub-tabs too) shows the page again at once, searched for the new pair (EventLogMenu's way).
            var page = built with { TabShown = _ => Cancel(redraw) };
            lock (_gate)
            {
                _redraw = redraw;
            }

            var picked = await _pane.PickAsync(page, cursor, cancellationToken, stale: redraw.Token).ConfigureAwait(false);
            lock (_gate)
            {
                _redraw = null;
            }

            if (picked is not { } pick)
            {
                return null;
            }

            int sort = pick.Sub >= 0 ? pick.Sub : _sort;
            if (pick.Tab != _tab || sort != _sort)
            {
                _tab = Math.Clamp(pick.Tab, 0, 1);
                _sort = Math.Clamp(sort, 0, HfText.Sorts.Count - 1);
                _cycle = null;
                cursor = 0;
                Search(TimeSpan.Zero);
                if (pick.Refresh)
                {
                    continue;
                }
            }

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
            if (pick.Filter is { } typed)
            {
                _text = typed;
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

            if (pick.Button is RefreshIndex or F5Index)
            {
                Search(TimeSpan.Zero);
                continue;
            }

            if (page.Placeholder || pick.Button >= 0 || pick.Row < 0 || pick.Row >= shown.Count)
            {
                continue;   // Enter on a placeholder row does nothing
            }

            cursor = pick.Row;
            if (await RepoAsync(shown[pick.Row].Id, cancellationToken).ConfigureAwait(false) is { } draft)
            {
                return draft;
            }
        }
    }

    // Tab with a ghost: the first match in place of the typed word, plus a space; a second Tab at once swaps in the next match.
    private void Complete(HfOffer? offer)
    {
        if (_cycle is { } c)
        {
            int next = (c.Index + 1) % c.Offer.Matches.Count;
            _text = Cut(c.Before + c.Offer.Matches[next].Word + " ");
            _cycle = (c.Before, c.Offer, next);
            return;
        }

        if (offer is not { Matches.Count: > 0 } o || !_text.EndsWith(o.Typed, StringComparison.Ordinal))
        {
            return;
        }

        string before = _text[..^o.Typed.Length];
        _text = Cut(before + o.Matches[0].Word + " ");
        _cycle = o.Matches.Count > 1 ? (before, o, 0) : null;
    }

    private static string Cut(string text) => text.Length > FilterMaxLength ? text[..FilterMaxLength] : text;

    // A search after the pause when the server part changed; none (and a waiting one dropped) when it is what is loaded.
    private void SearchIfChanged()
    {
        string key = KeyOf(_text, _tab, _sort);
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
        int tab = _tab, sort = _sort;
        string key = KeyOf(text, tab, sort);
        CancellationTokenSource cts;
        lock (_gate)
        {
            Cancel(_search);
            cts = CancellationTokenSource.CreateLinkedTokenSource(_outer);
            _search = cts;
            _pendingKey = key;
        }

        _ = RunSearchAsync(text, tab, sort, key, delay, cts);
    }

    private async Task RunSearchAsync(string text, int tab, int sort, string key, TimeSpan delay, CancellationTokenSource cts)
    {
        var token = cts.Token;
        try
        {
            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, _time, token).ConfigureAwait(false);
            }

            var query = HfSearch.Parse(text);
            var fit = _fit();
            bool gguf = tab == 0;
            var outcome = await _hub.SearchAsync(query, HfText.Sorts[sort].Wire, gguf, query.Fits ? fit.FitsCeiling : null, token).ConfigureAwait(false);
            lock (_gate)
            {
                if (token.IsCancellationRequested || !ReferenceEquals(_search, cts))
                {
                    return;
                }

                if (outcome.Ok)
                {
                    var all = outcome.Value!;
                    _loaded = gguf ? all.Where(r => r.IsChat).ToList() : all;
                    _hidden = gguf ? all.Count(r => !r.IsChat) : 0;
                    _failure = null;
                }
                else
                {
                    _loaded = null;
                    _hidden = 0;
                    _failure = _hub.Sentence(outcome);
                }

                _loadedKey = key;
                _pendingKey = null;
                _search = null;
                Cancel(_redraw);
            }
        }
        catch (OperationCanceledException)
        {
            // a newer search, or the pane closed
        }
        finally
        {
            cts.Dispose();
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

    // One page's state: the repo, then the header's KV shape and context, the base model's GGUF repos and the card, each landing on its own.
    private sealed class RepoPage(HfRepo repo)
    {
        public HfRepo Repo { get; } = repo;

        public volatile bool HeaderDone;
        public HfKvShape? Shape;
        public long? HeaderContext;
        public bool ContextGated;

        public volatile bool SiblingsDone;
        public string? BaseId;
        public IReadOnlyList<HfRepo> Siblings = [];
        public string? SiblingsFailure;

        public volatile bool CardDone;
        public string? Card;
        public string? BaseCard;
        public string? CardFailure;

        // The last build's stops: the Files tab's quant rows (and their quants), the Quants tab's repo rows (and their repos).
        public List<int> FileStops = [];
        public List<HfQuant> FileQuants = [];
        public List<int> SiblingStops = [];
        public List<HfRepo> SiblingRepos = [];
    }

    /// <summary>A repo's page: read first (the files and sizes), then shown while the header, the Quants list and the card land. The ask's draft, or null.</summary>
    private async Task<string?> RepoAsync(string id, CancellationToken cancellationToken)
    {
        _pane.Notice(HfText.Opening(id));
        var read = await _hub.RepoAsync(id, cancellationToken).ConfigureAwait(false);
        if (!read.Ok)
        {
            _pane.Error(_hub.Sentence(read, id));
            return null;
        }

        var state = new RepoPage(read.Value!);
        var loads = Task.WhenAll(LoadHeaderAsync(state, cancellationToken), LoadSiblingsAsync(state, cancellationToken), LoadCardAsync(state, cancellationToken));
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

            await _info.ShowAsync(HfText.Title + " · " + state.Repo.Id, tabs, tab, cancellationToken, [OpenAction, CopyIdAction], initialStop: stop,
                stale: loads.IsCompleted ? default : stale.Token).ConfigureAwait(false);
            tab = _info.LastTab;
            stop = _info.LastStop;
            if (_info.Pressed is { } action)
            {
                if (action.Key == OpenAction.Key)
                {
                    _info.Status(MenuPane.NoticeKind.Notice, _open(HfHub.PageUrl(state.Repo.Id)));
                }
                else if (action.Key == CopyIdAction.Key)
                {
                    bool copied = _copy(state.Repo.Id);
                    _info.Status(copied ? MenuPane.NoticeKind.Notice : MenuPane.NoticeKind.Error, copied ? HfText.CopiedId(state.Repo.Id) : HfText.CopyFailed);
                }

                continue;
            }

            if (_draft is { } draft)
            {
                return draft;
            }

            if (_info.ChosenStop is { Tab: 1, Key: InfoStopKey.Enter, Stop: var s } && s >= 0 && s < state.SiblingRepos.Count)
            {
                // A sibling's page; Esc there comes back here, on the Quants tab.
                if (await RepoAsync(state.SiblingRepos[s].Id, cancellationToken).ConfigureAwait(false) is { } siblingDraft)
                {
                    return siblingDraft;
                }

                continue;
            }

            return null;
        }
    }

    private IReadOnlyList<InfoTab> Tabs(RepoPage state, HfQuery query)
    {
        var files = new InfoTab(HfText.FilesTab, () => FilesContent(state, query))
        {
            Stops = () => state.FileStops,
            InitialStop = () => Math.Max(0, state.FileQuants.FindIndex(q => query.Quants.Any(want => HfSearch.QuantMatches(want, q.Label)))),
            StopKeys = _ => HfText.FileStopKeys,
            Buttons =
            [
                new InfoButton(HfText.CopyQuantButton, new InfoKey('q'), () => state.FileStops.Count > 0, stop => CopyQuant(state, stop)),
                new InfoButton(HfText.AskButton, new InfoKey('a'), () => state.FileStops.Count > 0, _ => Ask(HfText.AskQuant(state.Repo.Id))),
            ],
        };
        var quants = new InfoTab(HfText.QuantsTab, () => SiblingsContent(state))
        {
            Stops = () => state.SiblingStops,
            StopKey = (_, key) => Task.FromResult(key == InfoStopKey.Enter ? InfoStopResult.Close : InfoStopResult.Ignored),
            StopKeys = _ => HfText.SiblingStopKeys,
        };
        var card = new InfoTab(HfText.CardTab, () => CardContent(state))
        {
            Buttons = [new InfoButton(HfText.AskButton, new InfoKey('a'), () => true, _ => Ask(HfText.AskCard(state.Repo.Id)))],
        };
        return [files, quants, card];
    }

    private InfoStopResult CopyQuant(RepoPage state, int stop)
    {
        if (stop < 0 || stop >= state.FileQuants.Count)
        {
            return InfoStopResult.Ignored;
        }

        string reference = HfReport.QuantReference(state.Repo.Id, state.FileQuants[stop].Label);
        bool copied = _copy(reference);
        _info.Status(copied ? MenuPane.NoticeKind.Notice : MenuPane.NoticeKind.Error, copied ? HfText.CopiedQuant(reference) : HfText.CopyFailed);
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
            var (shape, context, gated) = await HfRepoTool.ReadShapeAsync(_hub, state.Repo, cancellationToken).ConfigureAwait(false);
            state.Shape = shape;
            state.HeaderContext = context;
            state.ContextGated = gated;
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException)
        {
            // no column, no error line
        }
        finally
        {
            state.HeaderDone = true;
        }
    }

    private async Task LoadSiblingsAsync(RepoPage state, CancellationToken cancellationToken)
    {
        try
        {
            // A repo with no base model is a base itself: its own quantized children.
            string baseId = state.Repo.BaseModel is { } b && HfHub.IsRepoId(b) ? b : state.Repo.Id;
            state.BaseId = baseId;
            var outcome = await _hub.QuantsOfAsync(baseId, cancellationToken).ConfigureAwait(false);
            if (outcome.Ok)
            {
                state.Siblings = outcome.Value!;
            }
            else
            {
                state.SiblingsFailure = _hub.Sentence(outcome, baseId);
            }
        }
        finally
        {
            state.SiblingsDone = true;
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
                    HfFailure.Gated => HfText.GatedCard,
                    HfFailure.NotFound => HfText.NoCard,
                    _ => _hub.Sentence(card, state.Repo.Id),
                };
            }
            else
            {
                state.Card = HfCard.Clean(card.Value!);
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
        finally
        {
            state.CardDone = true;
        }
    }

    private int BodyWidth => Math.Max(40, _width() - 4);

    // The Files tab: the header, the running line, the legends, the quant rows (the stops), then the side files and the rest.
    private IRenderable FilesContent(RepoPage state, HfQuery query)
    {
        var fit = _fit();
        var repo = state.Repo;
        int width = BodyWidth;
        var lines = new List<IRenderable>();
        void Line(string text, bool dim = false) =>
            lines.Add(new Markup(dim ? Theme.DimMarkup(ScreenPane.Fit(text, width)) : Markup.Escape(ScreenPane.Fit(text, width))));

        Line(HeadLine(state, fit));
        if (fit.Local.RunningLine() is { } running)
        {
            Line(running);
        }

        bool context = state.Shape is not null && fit.HasMarks;
        Line(HfReport.Legend(fit) + (context ? " · " + fit.ContextHeader() : ""), dim: true);
        var families = HfQuants.Families(repo.Quants).Select(f => HfText.QuantFamilies[f]).ToList();
        if (families.Count > 0)
        {
            Line(string.Join(" · ", families), dim: true);
        }

        Line("");
        state.FileStops = [];
        state.FileQuants = [];
        var quants = fit.Quants(repo);
        if (quants.Count == 0)
        {
            Line(HfText.NoGguf, dim: true);
            foreach (var file in repo.Files)
            {
                Line("  " + UntrustedText.OneLine(file.Path) + (file.Bytes is { } b ? "  " + HfText.Gb(b) : ""));
            }

            return new Rows(lines);
        }

        foreach (var q in quants)
        {
            bool matched = query.Quants.Any(want => HfSearch.QuantMatches(want, q.Quant.Label));
            state.FileStops.Add(lines.Count);
            state.FileQuants.Add(q.Quant);
            Line((matched ? "▸ " : "  ") + QuantRow(repo, q, fit, context ? state.Shape : null, state.HeaderContext ?? repo.Context));
        }

        foreach (var m in repo.Quants.Mmproj)
        {
            Line("    " + Pad("mmproj", 12) + (m.Bytes is { } b ? HfText.Gb(b).PadLeft(9) : new string(' ', 9)) + "   " + UntrustedText.OneLine(m.Path)
                + (fit.Effective.EmbeddedVision ? "  (counted: Embedded vision is on)" : ""), dim: true);
        }

        foreach (var d in repo.Quants.Drafters)
        {
            Line("    " + Pad("drafter", 12) + (d.Bytes is { } b ? HfText.Gb(b).PadLeft(9) : new string(' ', 9)) + "   " + UntrustedText.OneLine(d.Path), dim: true);
        }

        if (repo.Quants.Other.Count > 0)
        {
            Line("    " + Pad("other", 12) + HfText.OtherFiles(repo.Quants.Other.Count, repo.Quants.Other.Sum(f => f.Bytes ?? 0)), dim: true);
        }

        return new Rows(lines);
    }

    // The page's header line: architecture · parameters · active · context · license · downloads · likes · updated · catalog · gated.
    private static string HeadLine(RepoPage state, HfFit fit)
    {
        var repo = state.Repo;
        var head = new List<string>();
        if (repo.Architecture is { } arch)
        {
            head.Add(UntrustedText.OneLine(arch));
        }

        if (repo.Params is { } p)
        {
            head.Add(HfRepo.ParamsLabel(p) + " parameters" + (repo.ParamsFromName ? " (from the name)" : ""));
        }

        if (repo.ActiveParams is { } a)
        {
            head.Add(HfRepo.ParamsLabel(a) + " active");
        }

        if ((state.HeaderContext ?? repo.Context) is { } c)
        {
            head.Add("context " + c.ToString("N0", CultureInfo.InvariantCulture));
        }

        head.Add(HfText.LicenseWords(repo, UntrustedText.OneLine));
        head.Add("⬇ " + HfRepo.CountLabel(repo.Downloads) + " · ♥ " + HfRepo.CountLabel(repo.Likes));
        if (repo.Updated is { } updated)
        {
            head.Add("updated " + updated.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }

        var catalog = fit.Local.CatalogFor(repo);
        if (catalog.Count > 0)
        {
            head.Add(HfText.InCatalog(catalog.Count, fit.Local.IsInstalled(repo)));
        }

        if (repo.Gated)
        {
            head.Add(HfText.GatedGlyph + " gated" + (state.ContextGated ? ": " + HfText.GatedContext : ""));
        }

        return string.Join(" · ", head);
    }

    /// <summary>A quant's row on the Files tab: mark, label, size, context, the difference from the running model, notes, file. Pure.</summary>
    public static string QuantRow(HfRepo repo, HfQuantFit q, HfFit fit, HfKvShape? shape, long? modelContext)
    {
        ArgumentNullException.ThrowIfNull(repo);
        ArgumentNullException.ThrowIfNull(q);
        ArgumentNullException.ThrowIfNull(fit);
        string mark = Pad(q.Mark is { } m ? EmbeddedLlmText.FitGlyph(m) : "", 3);
        string size = ((q.Exact ? "" : "~") + HfText.Gb(q.Bytes)).PadLeft(9);
        string context = shape is not null && fit.Context(repo, q.Bytes, shape, modelContext) is { } pick ? HfReport.ContextWords(pick, fit) : "";
        var notes = new List<string>();
        var entry = fit.Local.EntryFor(repo, q.Quant);
        if (fit.Local.Running is { } running)
        {
            if (entry is not null && entry.Id == running.Id)
            {
                notes.Add(HfText.RunningRow);
            }
            else
            {
                long diff = q.Bytes - running.Model.Bytes;
                notes.Add((diff >= 0 ? "+" : "−") + HfText.Gb(Math.Abs(diff)));
            }
        }

        if (entry is not null)
        {
            notes.Add(HfText.CatalogGlyph + (fit.Local.Installed(entry) ? " " + HfText.InstalledGlyph + " installed" : ""));
        }

        if (repo.Imatrix && HfQuants.TakesImatrix(q.Quant.Label))
        {
            notes.Add(HfText.ImatrixNote);
        }

        if (q.Quant.Label.StartsWith("UD-", StringComparison.Ordinal))
        {
            notes.Add(HfText.DynamicNote);
        }

        return mark + " " + Pad(q.Quant.Label, 12) + size + "   " + Pad(context, 18) + Pad(string.Join(" · ", notes), 24) + UntrustedText.OneLine(q.Quant.Shown);
    }

    // The Quants tab: every GGUF of the base model, this repo marked; Enter opens one.
    private IRenderable SiblingsContent(RepoPage state)
    {
        state.SiblingStops = [];
        state.SiblingRepos = [];
        if (!state.SiblingsDone)
        {
            return new Markup(Theme.DimMarkup(HfText.Working));
        }

        if (state.SiblingsFailure is { } failed)
        {
            return new Markup(Theme.DimMarkup(failed));
        }

        string baseId = state.BaseId ?? state.Repo.Id;
        if (state.Siblings.Count == 0)
        {
            return new Markup(Theme.DimMarkup(HfText.NoSiblings(baseId)));
        }

        var fit = _fit();
        int width = BodyWidth;
        var lines = new List<IRenderable> { new Markup(Theme.DimMarkup(HfText.EveryGgufOf(baseId, state.Siblings.Count))), new Text(" ") };
        foreach (var sibling in state.Siblings)
        {
            state.SiblingStops.Add(lines.Count);
            state.SiblingRepos.Add(sibling);
            bool self = string.Equals(sibling.Id, state.Repo.Id, StringComparison.OrdinalIgnoreCase);
            string row = Pad(sibling.Id, 50) + Pad(self ? HfText.ThisOne : "", 12) + Pad(HfReport.BestFit(fit.Best(sibling)), 20) + HfReport.Capabilities(sibling)
                + "  ⬇ " + HfRepo.CountLabel(sibling.Downloads).PadLeft(7) + "  ♥ " + HfRepo.CountLabel(sibling.Likes).PadLeft(5);
            lines.Add(new Markup(Markup.Escape(ScreenPane.Fit(row, width))));
        }

        return new Rows(lines);
    }

    // The Card tab: the cleaned README as Markdown (soft breaks as spaces), the base model's card after a thin one.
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

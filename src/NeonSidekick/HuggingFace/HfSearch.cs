using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using NeonSidekick.EmbeddedLlm;

namespace NeonSidekick.HuggingFace;

/// <summary>
/// A search read into its parts (<see cref="HfSearch.Parse"/>): the plain words Hugging Face searches the id for, and the keywords that filter
/// on the server (<c>@owner</c>, sizes) or locally (exclusions, quants, capabilities, context, license, this PC's catalog). <c>smallctx</c>,
/// <c>cpu</c> and <c>terms</c> went on 2026-12-06 (the user's asks), <c>fits</c> and <c>nofit</c> on 2026-12-07 (the user's call: the list's fit
/// was an estimate that misled; fit lives on a repo's Files tab, from the real sizes): typed, they are plain words.
/// </summary>
public sealed record HfQuery(
    IReadOnlyList<string> Words,
    IReadOnlyList<string> Excludes,
    string? Owner,
    IReadOnlyList<string> Quants,
    long? MinParams,
    long? MaxParams,
    bool Vision,
    bool Tools,
    bool Uncensored,
    bool Drafter,
    long? MinContext,
    bool Open,
    string? SizeWord = null,
    string? ContextWord = null,
    bool Gated = false,
    bool Catalog = false,
    bool Installed = false)
{
    /// <summary>
    /// The drafter kinds asked for (2026-12-12, the user's ask): <c>mtp</c>, <c>dflash</c>, <c>eagle3</c>, <c>dspark</c>, each a repo must
    /// have (<see cref="HfRepo.DraftKinds"/>). A local filter, as <c>drafter</c> is; sent as <c>search=</c> only when the search has no plain words
    /// (2026-12-13, review #6: <c>/hf dflash</c> alone asked for the 50 most downloaded repos and filtered them to nothing), the first kind then.
    /// </summary>
    public IReadOnlyList<string> DraftKinds { get; init; } = [];

    /// <summary>The drafter kinds left out (<c>-dflash</c>): a repo with any of them goes (2026-12-12).</summary>
    public IReadOnlyList<string> ExcludedDraftKinds { get; init; } = [];

    /// <summary>
    /// The filter words left out (<c>-gated</c>, <c>-vision</c>; 2026-12-30, the last-15 review's #15: each dropped only ids holding that text), of
    /// <see cref="HfSearch.PropertyWords"/>: a repo with any of them goes. A local filter, never sent; never on with its own plain word.
    /// </summary>
    public IReadOnlyList<string> Without { get; init; } = [];

    /// <summary>Only repos without the uncensored mark (2026-12-30, <c>aligned</c>): the reverse of <see cref="Uncensored"/>, never on with it.</summary>
    public bool Aligned { get; init; }

    /// <summary>The sort typed (<c>sort:repo</c>, 2026-12-30), one of <see cref="HfText.Sorts"/>' titles; null, none typed: the default.</summary>
    public string? Sort { get; init; }

    /// <summary>A <c>sort:</c> word that names no sort, as typed after the colon; null for none. The order stays the default.</summary>
    public string? BadSort { get; init; }

    /// <summary>The sort the list is in: the one typed, else the first of <see cref="HfText.Sorts"/>.</summary>
    public (string Title, string Wire) SortInForce => HfText.SortNamed(Sort) ?? HfText.Sorts[0];

    /// <summary>The empty search: the top repos.</summary>
    public static readonly HfQuery Empty = new([], [], null, [], null, null, false, false, false, false, null, false);

    /// <summary>Anything that only the local filter applies: the list then asks for 100 repos, so it stays full.</summary>
    public bool AppliesLocally => Excludes.Count > 0 || Quants.Count > 0 || Vision || Tools || Uncensored || Aligned || Drafter || MinContext is not null || Open || Gated
        || Catalog || Installed || Without.Count > 0 || DraftKinds.Count > 0 || ExcludedDraftKinds.Count > 0;

    /// <summary>Anything beyond plain words: the reading line shows. A good sort isn't one: <c>sorted by …</c> says it already.</summary>
    public bool HasKeywords => AppliesLocally || Owner is not null || MinParams is not null || MaxParams is not null || BadSort is not null;
}

/// <summary>
/// <c>/hf</c>'s search language (2026-12-05, the user's ask): plain words, <c>"quoted"</c>, <c>-word</c>, <c>@owner</c>, quant words,
/// sizes, capabilities, <c>128k+</c> and <c>open</c> (<c>fits</c> until 2026-12-07). Hugging Face's own <c>search=</c> matches every word anywhere in the id,
/// case-insensitive and partial, and can't exclude; the rest is applied here. Pure.
/// </summary>
public static partial class HfSearch
{
    /// <summary>The API's root.</summary>
    public const string ApiRoot = "https://huggingface.co/api/models";

    /// <summary>
    /// The fields a list asks for. The chat templates fit: 1.7 MB for 100 repos, 1.39 MB of it templates (probed 2026-12-05). <c>trendingScore</c> since
    /// 2026-12-11 (the band's and the repo page's figure): listed, it comes back under every sort, not only the trending one.
    /// </summary>
    public static readonly IReadOnlyList<string> Expand =
        ["downloads", "likes", "lastModified", "createdAt", "pipeline_tag", "tags", "gated", "cardData", "siblings", "gguf", "trendingScore"];

    /// <summary>The filter words that name something a repo has or is, each with a reverse, <c>-word</c> (<see cref="HfQuery.Without"/>; 2026-12-30).</summary>
    public static readonly IReadOnlyList<string> PropertyWords = ["vision", "tools", "drafter", "open", "gated", "catalog", "installed"];

    [GeneratedRegex(@"^(?:UD-)?(?:PQ2_0|IQ[1-4](?:_[A-Z]+)?|Q[2-8](?:_[A-Z0-9]+)*|BF16|F16|F32|MXFP4(?:_MOE)?|NVFP4)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex QuantWord();

    [GeneratedRegex(@"^(\d+(?:\.\d+)?)([bm])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SizeWord();

    [GeneratedRegex(@"^([<>])(\d+(?:\.\d+)?)([bm])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BoundWord();

    [GeneratedRegex(@"^(\d+(?:\.\d+)?)-(\d+(?:\.\d+)?)([bm])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RangeWord();

    /// <summary>A context word: at most seven digits (2026-12-06, review #1: a long digit run overflowed <c>long.Parse</c> and crashed the app).</summary>
    [GeneratedRegex(@"^(\d{1,7})([km])\+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ContextPlus();

    /// <summary>The words of <paramref name="text"/>: spaces split them, and a double-quoted run is one word, its quotes kept.</summary>
    public static IReadOnlyList<string> Split(string? text)
    {
        string all = text ?? "";
        return [.. Spans(all).Select(span => all.Substring(span.Start, span.Length))];
    }

    /// <summary>
    /// Where each word of <paramref name="text"/> sits (2026-12-06, the legend's toggles): <see cref="Split"/>'s walk, one walk for both, so a
    /// word's place and its text can't disagree. Pure.
    /// </summary>
    public static IReadOnlyList<(int Start, int Length)> Spans(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var spans = new List<(int, int)>();
        int start = -1;
        bool quoted = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '"')
            {
                quoted = !quoted;
                if (start < 0)
                {
                    start = i;
                }
            }
            else if (char.IsWhiteSpace(c) && !quoted)
            {
                if (start >= 0)
                {
                    spans.Add((start, i - start));
                    start = -1;
                }
            }
            else if (start < 0)
            {
                start = i;
            }
        }

        if (start >= 0)
        {
            spans.Add((start, text.Length - start));
        }

        return spans;
    }

    /// <summary>
    /// <paramref name="text"/> with <paramref name="word"/> toggled (2026-12-06, a legend click): each bare copy of it (case ignored; never a
    /// quoted run or a <c>-word</c>, as <see cref="Parse"/> reads them) taken out, the doubled space closed, the rest kept as typed; with none,
    /// the word added at the end after one space (none on an empty search or one already ending in a space). Pure.
    /// </summary>
    public static string Toggle(string text, string word)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(word);
        bool Copy(string typed) => string.Equals(typed, word, StringComparison.OrdinalIgnoreCase);
        return Put(text, Copy, Split(text).Any(Copy) ? null : word);
    }

    /// <summary>
    /// <paramref name="text"/> sorted by <paramref name="title"/> (2026-12-30, the user's ask: the sort button writes into the search): the last bare
    /// <c>sort:</c> word, the one that counts, replaced where it stands, earlier ones taken out; with none, added at the end. Pure.
    /// </summary>
    public static string WithSort(string text, string title)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(title);
        return Put(text, typed => typed.StartsWith(HfText.SortPrefix, StringComparison.OrdinalIgnoreCase), HfText.SortPrefix + title);
    }

    /// <summary>
    /// <paramref name="text"/> after a click on the legend's three-step button (2026-12-30): every repo → <c>uncensored</c> → <c>aligned</c> → every repo, the
    /// word swapped where it stands, then taken out, however it was typed (<c>-uncensored</c> reads as <c>aligned</c>). Pure.
    /// </summary>
    public static string StepUncensored(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var query = Parse(text);
        return Put(text, typed => typed.TrimStart('-').ToLowerInvariant() is HfText.UncensoredWord or HfText.AlignedWord,
            query.Uncensored ? HfText.AlignedWord : query.Aligned ? null : HfText.UncensoredWord);
    }

    // The one edit behind the three above: the last word the test takes becomes `word`, the others of its kind go with their space; null takes
    // them all out. None there: `word` at the end.
    private static string Put(string text, Func<string, bool> same, string? word)
    {
        var copies = Spans(text).Where(s => same(text.Substring(s.Start, s.Length))).ToList();
        if (copies.Count == 0)
        {
            return word is null ? text : text + (text.Length == 0 || char.IsWhiteSpace(text[^1]) ? "" : " ") + word;
        }

        var sb = new StringBuilder(text);
        if (word is not null)
        {
            var (at, cells) = copies[^1];
            sb.Remove(at, cells).Insert(at, word);
            copies.RemoveAt(copies.Count - 1);
        }

        foreach (var (start, length) in Enumerable.Reverse(copies))
        {
            int end = start + length;
            // The space after the word goes with it; at the end, the one before it.
            if (end < sb.Length && sb[end] == ' ')
            {
                end++;
            }
            else if (start > 0 && sb[start - 1] == ' ')
            {
                sb.Remove(start - 1, end - start + 1);
                continue;
            }

            sb.Remove(start, end - start);
        }

        return sb.ToString();
    }

    /// <summary>The legend's filter words (2026-12-06) lit in <paramref name="query"/>, as <see cref="HfText.LegendWords"/> spells them.</summary>
    public static IReadOnlySet<string> Lit(HfQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var lit = new HashSet<string>(StringComparer.Ordinal);
        void On(bool on, string word)
        {
            if (on)
            {
                lit.Add(word);
            }
        }

        On(query.Catalog, "catalog");
        On(query.Installed, "installed");
        On(query.Drafter, "drafter");
        On(query.Vision, "vision");
        On(query.Tools, "tools");
        On(query.Uncensored, HfText.UncensoredWord);
        On(query.Aligned, HfText.AlignedWord);
        On(query.Gated, "gated");
        return lit;
    }

    /// <summary>
    /// Whether the search names <paramref name="quant"/> (review #58: the Files tab's mark and opening cursor compared the raw label, the list's
    /// filter the bare one, past <c>UD-</c>): a quant word matching its <see cref="HfQuant.Bare"/> label. Pure.
    /// </summary>
    public static bool QuantMarked(HfQuery query, HfQuant quant)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(quant);
        return query.Quants.Any(want => QuantMatches(want, quant.Bare));
    }

    /// <summary>Reads <paramref name="text"/>: every word in the table's order, anything not recognized a plain word.</summary>
    public static HfQuery Parse(string? text)
    {
        var words = new List<string>();
        var excludes = new List<string>();
        var quants = new List<string>();
        var kinds = new List<string>();
        var notKinds = new List<string>();
        string? owner = null;
        var with = new HashSet<string>(StringComparer.Ordinal);
        var without = new List<string>();
        bool uncensored = false, aligned = false;
        long? min = null, max = null, context = null;
        string? sizeWord = null, contextWord = null, sort = null, badSort = null;
        foreach (string raw in Split(text))
        {
            string word = raw;
            if (word.Length >= 2 && word[0] == '"')
            {
                string inner = word.Trim('"').Trim();
                words.AddRange(inner.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => w.ToLowerInvariant()));
                continue;
            }

            string lower = word.ToLowerInvariant();
            if (lower.Length > 2 && lower[0] == '-' && lower[1] == '"')
            {
                // A quoted exclusion (2026-12-08, review #17: its quotes stayed in the word, so it excluded nothing) is one phrase (2026-12-11,
                // review #21: each word alone dropped every Qwen for -"qwen coder"): a repo goes only when its id holds all of them.
                string group = string.Join(' ', lower[1..].Trim('"').Split(' ', StringSplitOptions.RemoveEmptyEntries));
                if (group.Length > 0)
                {
                    excludes.Add(group);
                }
            }
            else if (lower is HfText.UncensoredWord or "-" + HfText.AlignedWord)
            {
                (uncensored, aligned) = (true, false);   // of the two, the last typed wins (2026-12-30)
            }
            else if (lower is HfText.AlignedWord or "-" + HfText.UncensoredWord)
            {
                // By the ⛓️‍💥 mark, id and tags: -uncensored dropped only ids holding that text until 2026-12-30, so an abliterated one stayed.
                (uncensored, aligned) = (false, true);
            }
            else if (lower.StartsWith(HfText.SortPrefix, StringComparison.Ordinal))
            {
                // sort:repo (2026-12-30, the user's ask): the last one counts; an unknown one is said, never searched as a name; a bare sort: is none.
                string named = lower[HfText.SortPrefix.Length..].Trim('"').Trim();
                sort = HfText.SortNamed(named)?.Title;
                badSort = sort is null && named.Length > 0 ? named : null;
            }
            else if (lower.Length > 1 && lower[0] == '-' && HfQuants.DraftKinds.Contains(lower[1..]))
            {
                // -dflash leaves out repos with a DFlash drafter (2026-12-12), by the kind's test, not the id alone.
                if (!notKinds.Contains(lower[1..]))
                {
                    notKinds.Add(lower[1..]);
                }
            }
            else if (lower.Length > 1 && lower[0] == '-' && PropertyWords.Contains(lower[1..]))
            {
                // -gated leaves out the gated repos, by the property and not the id (2026-12-30, the last-15 review's #15); the last of the two wins.
                with.Remove(lower[1..]);
                if (!without.Contains(lower[1..]))
                {
                    without.Add(lower[1..]);
                }
            }
            else if (lower.Length > 1 && lower[0] == '-')
            {
                excludes.Add(lower[1..]);
            }
            else if (lower.Length > 1 && lower[0] == '@' && HfHub.IsRepoPart(word[1..]))
            {
                // The fixed list's spelling when it knows the owner (2026-12-06): the Hub's owner filter is case-sensitive.
                owner = HfText.Owners.FirstOrDefault(o => string.Equals(o, word[1..], StringComparison.OrdinalIgnoreCase)) ?? word[1..];
            }
            else if (PropertyWords.Contains(lower))
            {
                with.Add(lower);
                without.Remove(lower);
            }
            else if (HfQuants.DraftKinds.Contains(lower))
            {
                if (!kinds.Contains(lower))
                {
                    kinds.Add(lower);
                }
            }
            else if (QuantWord().IsMatch(word))
            {
                quants.Add(HfQuants.Bare(word.ToUpperInvariant()));
            }
            else if (ContextPlus().Match(lower) is { Success: true } plus && long.TryParse(plus.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out long tokens))
            {
                context = checked(tokens * (plus.Groups[2].Value == "m" ? 1L << 20 : 1024));
                contextWord = lower;
            }
            else if (SizeWord().Match(lower) is { Success: true } size)
            {
                long count = Count(size.Groups[1].Value, size.Groups[2].Value);
                min = (long)(count * 0.9);
                max = (long)Math.Ceiling(count * 1.1);
                sizeWord = lower;
            }
            else if (BoundWord().Match(lower) is { Success: true } bound)
            {
                long count = Count(bound.Groups[2].Value, bound.Groups[3].Value);
                if (bound.Groups[1].Value == "<")
                {
                    max = count;
                }
                else
                {
                    min = count;
                }

                sizeWord = lower;
            }
            else if (RangeWord().Match(lower) is { Success: true } range)
            {
                long a = Count(range.Groups[1].Value, range.Groups[3].Value);
                long b = Count(range.Groups[2].Value, range.Groups[3].Value);
                (min, max) = (Math.Min(a, b), Math.Max(a, b));
                sizeWord = lower;
            }
            else
            {
                words.Add(lower);
            }
        }

        return new HfQuery(words, excludes, owner, quants, min, max, with.Contains("vision"), with.Contains("tools"), uncensored, with.Contains("drafter"),
            context, with.Contains("open"), sizeWord, contextWord, with.Contains("gated"), with.Contains("catalog"), with.Contains("installed"))
            { Without = without, DraftKinds = kinds, ExcludedDraftKinds = notKinds, Aligned = aligned, Sort = sort, BadSort = badSort };

        static long Count(string number, string unit) =>
            HfParse.Count(double.Parse(number, CultureInfo.InvariantCulture), unit.Equals("m", StringComparison.OrdinalIgnoreCase) ? 1e6 : 1e9);
    }

    /// <summary>
    /// Whether <paramref name="repo"/> passes the whole search, the instant local filter over loaded rows (no fit words since 2026-12-07, the
    /// user's call). <paramref name="local"/> is this PC's catalog for <c>catalog</c> and <c>installed</c> (2026-12-06, the user's ask); null
    /// (no embedded service) then matches no repo (2026-12-07, review #17).
    /// </summary>
    public static bool Matches(HfQuery query, HfRepo repo, HfLocal? local = null)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(repo);
        if (!IdMatches(query, repo.Id))
        {
            return false;
        }

        if (query.Quants.Count > 0)
        {
            var labels = repo.Quants.Quants.Select(q => q.Bare).ToList();
            if (!query.Quants.Any(want => labels.Any(label => QuantMatches(want, label))))
            {
                return false;
            }
        }

        if ((query.MinParams is { } min && repo.Params is { } p1 && p1 < min) || (query.MaxParams is { } max && repo.Params is { } p2 && p2 > max)
            || ((query.MinParams is not null || query.MaxParams is not null) && repo.Params is null))
        {
            return false;
        }

        return (!query.Vision || repo.Vision)
            && (!query.Tools || repo.Tools == true)
            && (!query.Uncensored || repo.Uncensored)
            && (!query.Aligned || !repo.Uncensored)
            && (!query.Drafter || repo.Drafter)
            && query.DraftKinds.All(kind => repo.DraftKinds.Contains(kind))
            && !query.ExcludedDraftKinds.Any(kind => repo.DraftKinds.Contains(kind))
            && (query.MinContext is not { } context || repo.Context >= context)
            && (!query.Open || repo.OpenLicense)
            && (!query.Gated || repo.Gated)
            && (!query.Catalog || local?.InCatalog(repo) == true)
            && (!query.Installed || local?.IsInstalled(repo) == true)
            && !query.Without.Any(word => Has(repo, word, local));
    }

    // One of PropertyWords against a repo, as its plain word reads it. With no embedded service nothing is in the catalog or installed, so
    // -installed leaves everything in.
    private static bool Has(HfRepo repo, string word, HfLocal? local) => word switch
    {
        "vision" => repo.Vision,
        "tools" => repo.Tools == true,
        "drafter" => repo.Drafter,
        "open" => repo.OpenLicense,
        "gated" => repo.Gated,
        "catalog" => local?.InCatalog(repo) == true,
        "installed" => local?.IsInstalled(repo) == true,
        _ => false,
    };

    /// <summary>
    /// The search's id-only parts against <paramref name="id"/>: every word contained in it, no exclusion contained, and the owner equal (case
    /// ignored). <see cref="Matches"/>' first test, and the catalog fill's (2026-12-08, P8 Item #1: <c>/hf qwen catalog</c> fetches no Gemma
    /// repo, <c>@HauhauCS catalog</c> only HauhauCS's). Pure.
    /// </summary>
    public static bool IdMatches(HfQuery query, string id)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(id);
        int slash = id.IndexOf('/', StringComparison.Ordinal);
        string owner = id[..Math.Max(0, slash)];
        return !query.Words.Any(w => !id.Contains(w, StringComparison.OrdinalIgnoreCase))
            && !query.Excludes.Any(group => group.Split(' ').All(w => id.Contains(w, StringComparison.OrdinalIgnoreCase)))
            && (query.Owner is not { } wanted || string.Equals(owner, wanted, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// <paramref name="rows"/> in the order of the sort titled <paramref name="sortTitle"/>, after the catalog fill merged the fetched repos in
    /// (2026-12-08, P8 Items #1, #4 and #5, the user's asks). <c>downloads</c>, <c>likes</c>, <c>new</c> and <c>updated</c> sort descending on
    /// <see cref="HfRepo.Downloads"/>, <see cref="HfRepo.Likes"/>, <see cref="HfRepo.Created"/> and <see cref="HfRepo.Updated"/> (a null date
    /// last); <c>trending</c>, with no field to sort on, keeps the order given (the server's rows, then the added ones in catalog order).
    /// <see cref="HfText.RepoSort"/> is A→Z by the whole id, <see cref="HfText.ModelSort"/> A→Z by the name after the slash, then the owner;
    /// both ignore case and break a last tie ordinally (the Hub's own <c>sort=id</c> leads with junk ids, checked live, so both ask by
    /// downloads and sort here). Stable: ties keep their order. Pure.
    /// </summary>
    public static IReadOnlyList<HfRepo> SortLocally(IReadOnlyList<HfRepo> rows, string sortTitle)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return sortTitle switch
        {
            "downloads" => [.. rows.OrderByDescending(r => r.Downloads)],
            "likes" => [.. rows.OrderByDescending(r => r.Likes)],
            "new" => [.. rows.OrderBy(r => r.Created is null).ThenByDescending(r => r.Created)],
            "updated" => [.. rows.OrderBy(r => r.Updated is null).ThenByDescending(r => r.Updated)],
            HfText.RepoSort => [.. rows.OrderBy(r => r.Id, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Id, StringComparer.Ordinal)],
            HfText.ModelSort => [.. rows.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Owner, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Id, StringComparer.Ordinal)],
            _ => rows,
        };
    }

    /// <summary>A quant word matches a label equal to it or starting with it then <c>_</c>: <c>Q5</c> is <c>Q5_K_M</c> and <c>Q5_0</c>, never <c>Q50</c>.</summary>
    public static bool QuantMatches(string want, string label) =>
        string.Equals(label, want, StringComparison.OrdinalIgnoreCase) || label.StartsWith(want + "_", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The search URL: the plain words as <c>search=</c>, the owner as <c>author=</c>, the size as <c>num_parameters</c> in plain integers (an
    /// <c>M</c> is misread on the server, checked live; no <c>fits</c> ceiling since 2026-12-07); GGUF only with <paramref name="ggufOnly"/>;
    /// 100 repos when anything applies locally, else 50. <paramref name="byKind"/> false (2026-12-13, review #6) leaves a drafter kind out of
    /// <c>search=</c>, for <see cref="HfHub.SearchAsync"/>'s second request. <c>gated</c> goes out as <c>gated=true</c> since 2026-12-30: filtered here alone it
    /// found nothing, none of the 100 most downloaded GGUF repos being gated (checked live).
    /// </summary>
    public static Uri ServerQuery(HfQuery query, string sortWire, bool ggufOnly, bool byKind = true)
    {
        ArgumentNullException.ThrowIfNull(query);
        var parts = new List<string>();
        if (ServerWords(query, byKind) is { Length: > 0 } words)
        {
            parts.Add("search=" + Uri.EscapeDataString(words));
        }

        if (query.Owner is { } owner)
        {
            parts.Add("author=" + Uri.EscapeDataString(owner));
        }

        long? max = query.MaxParams;
        if (query.MinParams is not null || max is not null)
        {
            string range = (query.MinParams is { } lo ? "min:" + lo.ToString(CultureInfo.InvariantCulture) : "")
                + (query.MinParams is not null && max is not null ? "," : "")
                + (max is { } hi ? "max:" + hi.ToString(CultureInfo.InvariantCulture) : "");
            parts.Add("num_parameters=" + Uri.EscapeDataString(range));
        }

        if (ggufOnly)
        {
            parts.Add("filter=gguf");
        }

        if (query.Gated)
        {
            parts.Add("gated=true");
        }

        parts.Add("sort=" + sortWire);
        parts.Add("direction=-1");
        parts.Add("limit=" + (query.AppliesLocally ? "100" : "50"));
        parts.AddRange(Expand.Select(e => "expand%5B%5D=" + e));
        return new Uri(ApiRoot + "?" + string.Join('&', parts));
    }

    /// <summary>
    /// What the search sends as <c>search=</c>: the plain words, then (<paramref name="byKind"/>) the first drafter kind asked for (2026-12-13,
    /// review #6; beside plain words since 2026-12-14, review #26: <c>/hf qwen3 mtp</c> asked only for <c>qwen3</c>'s top 100 and missed the rest).
    /// </summary>
    private static string ServerWords(HfQuery query, bool byKind = true) =>
        string.Join(' ', query.Words.Concat(query.DraftKinds.Take(byKind ? 1 : 0)));

    /// <summary>
    /// Whether a search sends a drafter kind among its words (a kind asked for): then <see cref="HfHub.SearchAsync"/> also asks without it
    /// (2026-12-13, review #6: a repo whose drafter sits in a folder, its id with no kind word, was never fetched), plain words or none (2026-12-14,
    /// review #26).
    /// </summary>
    public static bool SearchesByKind(HfQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return query.DraftKinds.Count > 0;
    }

    /// <summary>
    /// The server's part of a search, to tell whether a changed search needs a new request. It carries the catalog fill's words too (2026-12-08,
    /// P8 Item #1): <c>catalog</c> and <c>installed</c> fetch repos the loaded page lacks, so turning one on while another local word already
    /// asks for 100 repos still runs a new search. <c>gated</c>'s too (2026-12-30), sent to the server.
    /// </summary>
    public static string ServerKey(HfQuery query) =>
        string.Join('|', ServerWords(query), query.Owner ?? "", query.MinParams?.ToString(CultureInfo.InvariantCulture) ?? "",
            query.MaxParams?.ToString(CultureInfo.InvariantCulture) ?? "", query.AppliesLocally ? "100" : "50",
            (query.Catalog ? "c" : "") + (query.Installed ? "i" : "") + (query.Gated ? "g" : ""));

    /// <summary>
    /// The caption's reading line: how the search was read, so a word taken as a keyword is never a surprise. Empty for plain words alone. Its
    /// words are <see cref="HfText"/>'s (2026-12-08, review fix #93).
    /// </summary>
    public static string Reading(HfQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!query.HasKeywords)
        {
            return "";
        }

        var parts = new List<string>();
        if (query.Words.Count > 0)
        {
            parts.Add(HfText.ReadingWords(query.Words));
        }

        parts.AddRange(query.Excludes.Select(HfText.ReadingNot));
        if (query.Owner is { } owner)
        {
            parts.Add(HfText.ReadingOwner(owner));
        }

        if (query.Quants.Count > 0)
        {
            parts.Add(HfText.ReadingQuants(query.Quants));
        }

        if (query.Catalog)
        {
            parts.Add(HfText.CatalogPart);
        }

        if (query.Installed)
        {
            parts.Add(HfText.InstalledPart);
        }

        if (query.SizeWord is { } size)
        {
            parts.Add(HfText.ReadingSize(size));
        }

        if (query.Vision)
        {
            parts.Add(HfText.CapabilityTitle("vision"));
        }

        if (query.Tools)
        {
            parts.Add(HfText.CapabilityTitle("tools"));
        }

        if (query.Uncensored)
        {
            parts.Add(HfText.CapabilityTitle(HfText.UncensoredWord));
        }

        if (query.Aligned)
        {
            parts.Add(HfText.CapabilityTitle(HfText.AlignedWord));
        }

        if (query.Drafter)
        {
            parts.Add(HfText.CapabilityTitle("drafter"));
        }

        parts.AddRange(query.DraftKinds.Select(HfText.ReadingDraftKind));
        parts.AddRange(query.ExcludedDraftKinds.Select(HfText.ReadingNot));

        if (query.ContextWord is { } context)
        {
            parts.Add(HfText.ReadingContext(context));
        }

        if (query.Open)
        {
            parts.Add(HfText.OpenLicenseWords);
        }

        if (query.Gated)
        {
            parts.Add(HfText.CapabilityTitle("gated"));
        }

        parts.AddRange(query.Without.Select(HfText.ReadingNot));

        if (query.BadSort is { } badSort)
        {
            parts.Add(HfText.ReadingBadSort(badSort));
        }

        return string.Join(" · ", parts);
    }
}

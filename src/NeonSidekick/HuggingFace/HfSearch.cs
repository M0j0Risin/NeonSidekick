using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using NeonSidekick.EmbeddedLlm;

namespace NeonSidekick.HuggingFace;

/// <summary>
/// The pane's fit choice (2026-12-06, the user's ask: <c>fits</c> a three-way toggle, opening on fits): one cycling button, kept out of the search
/// box. <see cref="HfQuery.WithFit"/> joins it to the typed words.
/// </summary>
public enum HfFitChoice
{
    /// <summary>✅ rows alone, the server asked under the size ceiling: every <c>/hf</c> opens on it when the rows carry fit marks.</summary>
    Fits,

    /// <summary>🚫 rows alone.</summary>
    NoFit,

    /// <summary>Every row (⚠️ and 🐢 rows show only here).</summary>
    Any,
}

/// <summary>
/// A search read into its parts (<see cref="HfSearch.Parse"/>): the plain words Hugging Face searches the id for, and the keywords that filter
/// on the server (<c>@owner</c>, sizes, the <c>fits</c> ceiling) or locally (exclusions, quants, capabilities, context, license, this PC's
/// catalog). <c>smallctx</c>, <c>cpu</c> and <c>terms</c> went on 2026-12-06 (the user's asks): typed, they are plain words.
/// </summary>
public sealed record HfQuery(
    IReadOnlyList<string> Words,
    IReadOnlyList<string> Excludes,
    string? Owner,
    IReadOnlyList<string> Quants,
    bool Fits,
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
    bool NoFit = false,
    bool Gated = false,
    bool Catalog = false,
    bool Installed = false)
{
    /// <summary>The empty search: the top repos.</summary>
    public static readonly HfQuery Empty = new([], [], null, [], false, null, null, false, false, false, false, null, false);

    /// <summary>
    /// Any fit word lit: <c>fits</c> or <c>nofit</c>, OR'd. The pane's cycle feeds them (<see cref="WithFit"/>); ⚠️ and 🐢 aren't filters since
    /// 2026-12-06 (the user's ask).
    /// </summary>
    public bool AnyFitWord => Fits || NoFit;

    /// <summary>
    /// Whether the server's size ceiling (<see cref="HfFit.FitsCeiling"/>) applies: <c>fits</c> lit and <c>nofit</c> not (🚫 rows are over it).
    /// The one rule the list, the tool and the printed path ask (2026-12-06).
    /// </summary>
    public bool WantsCeiling => Fits && !NoFit;

    /// <summary>Anything that only the local filter applies: the list then asks for 100 repos, so it stays full.</summary>
    public bool AppliesLocally => Excludes.Count > 0 || Quants.Count > 0 || AnyFitWord || Vision || Tools || Uncensored || Drafter || MinContext is not null || Open || Gated
        || Catalog || Installed;

    /// <summary>
    /// The pane's fit choice joined to the typed words (2026-12-06): Fits sets <c>fits</c>, NoFit <c>nofit</c>; Any leaves them as typed. A fit
    /// word typed overrides the choice (2026-12-07, review #9: <c>qwen nofit</c> under fits read both and asked under the size cap). Pure.
    /// </summary>
    public HfQuery WithFit(HfFitChoice choice) => AnyFitWord ? this : this with { Fits = choice == HfFitChoice.Fits, NoFit = choice == HfFitChoice.NoFit };

    /// <summary>Anything beyond plain words: the reading line shows.</summary>
    public bool HasKeywords => AppliesLocally || Owner is not null || MinParams is not null || MaxParams is not null;
}

/// <summary>
/// <c>/hf</c>'s search language (2026-12-05, the user's ask): plain words, <c>"quoted"</c>, <c>-word</c>, <c>@owner</c>, quant words,
/// <c>fits</c>, sizes, capabilities, <c>128k+</c> and <c>open</c>. Hugging Face's own <c>search=</c> matches every word anywhere in the id,
/// case-insensitive and partial, and can't exclude; the rest is applied here. Pure.
/// </summary>
public static partial class HfSearch
{
    /// <summary>The API's root.</summary>
    public const string ApiRoot = "https://huggingface.co/api/models";

    /// <summary>The fields a list asks for. The chat templates fit: 1.7 MB for 100 repos, 1.39 MB of it templates (probed 2026-12-05).</summary>
    public static readonly IReadOnlyList<string> Expand =
        ["downloads", "likes", "lastModified", "createdAt", "pipeline_tag", "tags", "gated", "cardData", "siblings", "gguf"];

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
        var copies = Spans(text).Where(s => string.Equals(text.Substring(s.Start, s.Length), word, StringComparison.OrdinalIgnoreCase)).ToList();
        if (copies.Count == 0)
        {
            return text + (text.Length == 0 || char.IsWhiteSpace(text[^1]) ? "" : " ") + word;
        }

        var sb = new StringBuilder(text);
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

        On(query.Fits, "fits");
        On(query.NoFit, "nofit");
        On(query.Catalog, "catalog");
        On(query.Installed, "installed");
        On(query.Drafter, "drafter");
        On(query.Vision, "vision");
        On(query.Tools, "tools");
        On(query.Uncensored, "uncensored");
        On(query.Gated, "gated");
        return lit;
    }

    /// <summary>
    /// The opening argument's fit choice (2026-12-06): every whole <c>fits</c>/<c>nofit</c> word outside quotes taken out, the last one's choice
    /// returned (null when there is none), the rest kept as typed, single-spaced where a word left. Pure.
    /// </summary>
    public static (string Text, HfFitChoice? Choice) TakeFitChoice(string? text)
    {
        string all = text ?? "";
        HfFitChoice? choice = null;
        var kept = new List<string>();
        foreach (var (start, length) in Spans(all))
        {
            string word = all.Substring(start, length);
            if (string.Equals(word, "fits", StringComparison.OrdinalIgnoreCase))
            {
                choice = HfFitChoice.Fits;
            }
            else if (string.Equals(word, "nofit", StringComparison.OrdinalIgnoreCase))
            {
                choice = HfFitChoice.NoFit;
            }
            else
            {
                kept.Add(word);
            }
        }

        return choice is null ? (all, null) : (string.Join(' ', kept), choice);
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
        string? owner = null;
        bool fits = false, vision = false, tools = false, uncensored = false, drafter = false, open = false;
        bool noFit = false, gated = false, catalog = false, installed = false;
        long? min = null, max = null, context = null;
        string? sizeWord = null, contextWord = null;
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
            if (lower.Length > 1 && lower[0] == '-')
            {
                excludes.Add(lower[1..]);
            }
            else if (lower.Length > 1 && lower[0] == '@' && HfHub.IsRepoPart(word[1..]))
            {
                // The fixed list's spelling when it knows the owner (2026-12-06): the Hub's owner filter is case-sensitive.
                owner = HfText.Owners.FirstOrDefault(o => string.Equals(o, word[1..], StringComparison.OrdinalIgnoreCase)) ?? word[1..];
            }
            else if (lower == "fits")
            {
                fits = true;
            }
            else if (lower == "vision")
            {
                vision = true;
            }
            else if (lower == "tools")
            {
                tools = true;
            }
            else if (lower is "uncensored")
            {
                uncensored = true;
            }
            else if (lower == "drafter")
            {
                drafter = true;
            }
            else if (lower == "open")
            {
                open = true;
            }
            else if (lower == "nofit")
            {
                noFit = true;
            }
            else if (lower == "gated")
            {
                gated = true;
            }
            else if (lower == "catalog")
            {
                catalog = true;
            }
            else if (lower == "installed")
            {
                installed = true;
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

        return new HfQuery(words, excludes, owner, quants, fits, min, max, vision, tools, uncensored, drafter, context, open, sizeWord, contextWord,
            noFit, gated, catalog, installed);

        static long Count(string number, string unit) =>
            HfParse.Count(double.Parse(number, CultureInfo.InvariantCulture), unit.Equals("m", StringComparison.OrdinalIgnoreCase) ? 1e6 : 1e9);
    }

    /// <summary>
    /// Whether <paramref name="repo"/> passes the whole search, the instant local filter over loaded rows. <paramref name="mark"/> gives a repo's
    /// best quant's fit mark; null when there are no fit marks, so the fit words filter nothing. The lit fit words are OR'd (a row with any of
    /// their marks passes, 2026-12-06), then AND'd with the rest. <paramref name="local"/> is this PC's catalog for <c>catalog</c> and
    /// <c>installed</c> (2026-12-06, the user's ask); null (no embedded service) then matches no repo (2026-12-07, review #17).
    /// </summary>
    public static bool Matches(HfQuery query, HfRepo repo, Func<HfRepo, FitMark?>? mark = null, HfLocal? local = null)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(repo);
        string id = repo.Id;
        if (query.Words.Any(w => !id.Contains(w, StringComparison.OrdinalIgnoreCase))
            || query.Excludes.Any(w => id.Contains(w, StringComparison.OrdinalIgnoreCase))
            || (query.Owner is { } owner && !string.Equals(repo.Owner, owner, StringComparison.OrdinalIgnoreCase)))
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
            && (!query.Drafter || repo.Drafter)
            && (query.MinContext is not { } context || repo.Context >= context)
            && (!query.Open || repo.OpenLicense)
            && (!query.Gated || repo.Gated)
            && (!query.Catalog || local?.InCatalog(repo) == true)
            && (!query.Installed || local?.IsInstalled(repo) == true)
            && (!query.AnyFitWord || mark is null || FitWordsKeep(query, mark(repo)));
    }

    private static bool FitWordsKeep(HfQuery query, FitMark? mark) => mark switch
    {
        FitMark.Fits => query.Fits,
        FitMark.WontFit => query.NoFit,
        _ => false,
    };

    /// <summary>A quant word matches a label equal to it or starting with it then <c>_</c>: <c>Q5</c> is <c>Q5_K_M</c> and <c>Q5_0</c>, never <c>Q50</c>.</summary>
    public static bool QuantMatches(string want, string label) =>
        string.Equals(label, want, StringComparison.OrdinalIgnoreCase) || label.StartsWith(want + "_", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The search URL: the plain words as <c>search=</c>, the owner as <c>author=</c>, the size as <c>num_parameters</c> in plain integers (an
    /// <c>M</c> is misread on the server, checked live), lowered to <paramref name="fitsCeiling"/> under <c>fits</c>; GGUF only with
    /// <paramref name="ggufOnly"/>; 100 repos when anything applies locally, else 50.
    /// </summary>
    public static Uri ServerQuery(HfQuery query, string sortWire, bool ggufOnly, long? fitsCeiling = null)
    {
        ArgumentNullException.ThrowIfNull(query);
        var parts = new List<string>();
        if (query.Words.Count > 0)
        {
            parts.Add("search=" + Uri.EscapeDataString(string.Join(' ', query.Words)));
        }

        if (query.Owner is { } owner)
        {
            parts.Add("author=" + Uri.EscapeDataString(owner));
        }

        long? max = query.MaxParams;
        if (query.WantsCeiling && fitsCeiling is { } ceiling)
        {
            max = max is null ? ceiling : Math.Min(max.Value, ceiling);
        }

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

        parts.Add("sort=" + sortWire);
        parts.Add("direction=-1");
        parts.Add("limit=" + (query.AppliesLocally ? "100" : "50"));
        parts.AddRange(Expand.Select(e => "expand%5B%5D=" + e));
        return new Uri(ApiRoot + "?" + string.Join('&', parts));
    }

    /// <summary>The server's part of a search, to tell whether a changed search needs a new request.</summary>
    public static string ServerKey(HfQuery query) =>
        string.Join('|', string.Join(' ', query.Words), query.Owner ?? "", query.MinParams?.ToString(CultureInfo.InvariantCulture) ?? "",
            query.MaxParams?.ToString(CultureInfo.InvariantCulture) ?? "", query.WantsCeiling ? "fits" : "", query.AppliesLocally ? "100" : "50");

    /// <summary>
    /// The caption's reading line: how the search was read, so a word taken as a keyword is never a surprise. Empty for plain words alone.
    /// <paramref name="fitsNote"/> is <c>31.5 GiB</c> with marks, null with none (<c>fits: no fit marks</c>).
    /// </summary>
    public static string Reading(HfQuery query, string? fitsNote)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!query.HasKeywords)
        {
            return "";
        }

        var parts = new List<string>();
        if (query.Words.Count > 0)
        {
            parts.Add("words " + string.Join(' ', query.Words));
        }

        parts.AddRange(query.Excludes.Select(w => "not " + w));
        if (query.Owner is { } owner)
        {
            parts.Add("owner " + owner);
        }

        if (query.Quants.Count > 0)
        {
            parts.Add("quant " + string.Join(" or ", query.Quants));
        }

        if (query.AnyFitWord)
        {
            // The lit fit words read as one part joined by " or ", as quants read, so OR doesn't look like AND (2026-12-06).
            var fitWords = new List<string>();
            foreach (var (on, choice) in new[] { (query.Fits, HfFitChoice.Fits), (query.NoFit, HfFitChoice.NoFit) })
            {
                if (on)
                {
                    fitWords.Add(HfText.FitCycleTitle(choice));   // ✅ fits, 🚫 won't fit: the cycle's own titles (review #6)
                }
            }

            parts.Add(fitsNote is null ? HfText.FitsNoMarks : string.Join(" or ", fitWords) + " (" + fitsNote + ")");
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
            parts.Add(size + " parameters");
        }

        if (query.Vision)
        {
            parts.Add(EmbeddedLlm.EmbeddedLlmText.VisionGlyph + " vision");
        }

        if (query.Tools)
        {
            parts.Add(EmbeddedLlm.EmbeddedLlmText.ToolsGlyph + " tools");
        }

        if (query.Uncensored)
        {
            parts.Add(EmbeddedLlm.EmbeddedLlmText.UncensoredGlyph + " uncensored");
        }

        if (query.Drafter)
        {
            parts.Add(EmbeddedLlm.EmbeddedLlmText.DrafterGlyph + " drafter");
        }

        if (query.ContextWord is { } context)
        {
            parts.Add(context + " context");
        }

        if (query.Open)
        {
            parts.Add("open license");
        }

        if (query.Gated)
        {
            parts.Add(HfText.GatedGlyph + " gated");
        }

        return string.Join(" · ", parts);
    }
}

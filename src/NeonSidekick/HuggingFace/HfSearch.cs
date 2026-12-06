using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace NeonSidekick.HuggingFace;

/// <summary>
/// A search read into its parts (<see cref="HfSearch.Parse"/>): the plain words Hugging Face searches the id for, and the keywords that filter
/// on the server (<c>@owner</c>, sizes, the <c>fits</c> ceiling) or locally (exclusions, quants, capabilities, context, license).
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
    string? ContextWord = null)
{
    /// <summary>The empty search: the top repos.</summary>
    public static readonly HfQuery Empty = new([], [], null, [], false, null, null, false, false, false, false, null, false);

    /// <summary>Anything that only the local filter applies: the list then asks for 100 repos, so it stays full.</summary>
    public bool AppliesLocally => Excludes.Count > 0 || Quants.Count > 0 || Fits || Vision || Tools || Uncensored || Drafter || MinContext is not null || Open;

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

    [GeneratedRegex(@"^(?:UD-)?(?:IQ[1-4](?:_[A-Z]+)?|Q[2-8](?:_[A-Z0-9]+)*|BF16|F16|F32|MXFP4(?:_MOE)?|NVFP4)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex QuantWord();

    [GeneratedRegex(@"^(\d+(?:\.\d+)?)([bm])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SizeWord();

    [GeneratedRegex(@"^([<>])(\d+(?:\.\d+)?)([bm])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BoundWord();

    [GeneratedRegex(@"^(\d+(?:\.\d+)?)-(\d+(?:\.\d+)?)([bm])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RangeWord();

    [GeneratedRegex(@"^(\d+)([km])\+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ContextPlus();

    /// <summary>The words of <paramref name="text"/>: spaces split them, and a double-quoted run is one word, its quotes kept.</summary>
    public static IReadOnlyList<string> Split(string? text)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        bool quoted = false;
        foreach (char c in text ?? "")
        {
            if (c == '"')
            {
                quoted = !quoted;
                word.Append(c);
            }
            else if (char.IsWhiteSpace(c) && !quoted)
            {
                if (word.Length > 0)
                {
                    words.Add(word.ToString());
                    word.Clear();
                }
            }
            else
            {
                word.Append(c);
            }
        }

        if (word.Length > 0)
        {
            words.Add(word.ToString());
        }

        return words;
    }

    /// <summary>Reads <paramref name="text"/>: every word in the table's order, anything not recognized a plain word.</summary>
    public static HfQuery Parse(string? text)
    {
        var words = new List<string>();
        var excludes = new List<string>();
        var quants = new List<string>();
        string? owner = null;
        bool fits = false, vision = false, tools = false, uncensored = false, drafter = false, open = false;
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
                owner = word[1..];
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
            else if (QuantWord().IsMatch(word))
            {
                quants.Add(HfQuants.Bare(word.ToUpperInvariant()));
            }
            else if (ContextPlus().Match(lower) is { Success: true } plus)
            {
                context = long.Parse(plus.Groups[1].Value, CultureInfo.InvariantCulture) * (plus.Groups[2].Value == "m" ? 1L << 20 : 1024);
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

        return new HfQuery(words, excludes, owner, quants, fits, min, max, vision, tools, uncensored, drafter, context, open, sizeWord, contextWord);

        static long Count(string number, string unit) =>
            (long)(double.Parse(number, CultureInfo.InvariantCulture) * (unit.Equals("m", StringComparison.OrdinalIgnoreCase) ? 1e6 : 1e9));
    }

    /// <summary>
    /// Whether <paramref name="repo"/> passes the whole search, the instant local filter over loaded rows. <paramref name="fits"/> says whether a
    /// repo's best fit is ✅; null when there are no fit marks, so <c>fits</c> filters nothing.
    /// </summary>
    public static bool Matches(HfQuery query, HfRepo repo, Func<HfRepo, bool>? fits = null)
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
            && (!query.Fits || fits is null || fits(repo));
    }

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
        if (query.Fits && fitsCeiling is { } ceiling)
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
            query.MaxParams?.ToString(CultureInfo.InvariantCulture) ?? "", query.Fits ? "fits" : "", query.AppliesLocally ? "100" : "50");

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

        if (query.Fits)
        {
            parts.Add(fitsNote is null ? HfText.FitsNoMarks : "✅ fits (" + fitsNote + ")");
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

        return string.Join(" · ", parts);
    }
}

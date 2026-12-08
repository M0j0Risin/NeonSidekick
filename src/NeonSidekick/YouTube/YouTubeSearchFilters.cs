using System.Globalization;
using NeonSidekick.Settings;

namespace NeonSidekick.YouTube;

/// <summary>
/// What a search asks YouTube for beyond its words (2026-10-08, the user's ask): the kind (videos, playlists or channels), the order,
/// a video's length, how recent, the region and language, live broadcasts only, captioned videos only, and safe search. Length,
/// live and captions filter videos only (<see cref="VideoOnly"/>). <see cref="None"/> is YouTube's plain search; <see cref="Defaults"/>
/// the user's saved choices on <c>/tools</c> › YouTube (order, region, language, safe search). The words for each are the user's
/// (<see cref="Orders"/>, <see cref="Lengths"/>, <see cref="SafeSearches"/>); <see cref="ApiOrder"/> turns <c>views</c> into the API's
/// <c>viewCount</c>.
/// </summary>
public sealed record YouTubeSearchFilters
{
    /// <summary>The orders, the default first.</summary>
    public static readonly IReadOnlyList<string> Orders = ["relevance", "date", "views", "rating", "title"];

    /// <summary>
    /// The orders YouTube's results page sorts by (2026-12-07): since its January 2026 change only Relevance and Popularity ("Sort by"
    /// became "Prioritize"); <c>views</c> is Popularity. The others need the key.
    /// </summary>
    public static readonly IReadOnlyList<string> PageOrders = ["relevance", "views"];

    /// <summary>
    /// A video's lengths: any, short, medium, long. With the key the API's split (under 4 minutes, 4 to 20, over 20); without it the
    /// results page's (under 3 minutes, 3 to 20, over 20; 2026-12-08, review fix #131).
    /// </summary>
    public static readonly IReadOnlyList<string> Lengths = ["any", "short", "medium", "long"];

    /// <summary>Safe search's levels; moderate is YouTube's own default.</summary>
    public static readonly IReadOnlyList<string> SafeSearches = ["none", "moderate", "strict"];

    /// <summary>The words <c>since</c> takes besides a date, and how far back each reaches.</summary>
    public static readonly IReadOnlyList<(string Word, TimeSpan Back)> Recent =
    [
        ("today", TimeSpan.FromDays(1)),
        ("week", TimeSpan.FromDays(7)),
        ("month", TimeSpan.FromDays(30)),
        ("year", TimeSpan.FromDays(365)),
    ];

    /// <summary>YouTube's plain search: videos by relevance, nothing filtered, moderate safe search.</summary>
    public static YouTubeSearchFilters None { get; } = new();

    public YouTubeKind Kind { get; init; } = YouTubeKind.Video;

    public string Order { get; init; } = "relevance";

    /// <summary>
    /// Whether <see cref="Order"/> was asked for (the tool's <c>order</c>, <c>/youtube --order</c>) rather than the saved one (2026-12-07):
    /// without a key an asked-for order the page can't sort by is refused, a saved one falls back to relevance with a note.
    /// </summary>
    public bool OrderAsked { get; init; }

    public string Length { get; init; } = "any";

    /// <summary>Only what was published after this; null for any time.</summary>
    public DateTimeOffset? Since { get; init; }

    /// <summary>Two letters, upper case (<c>US</c>); empty for none.</summary>
    public string Region { get; init; } = "";

    /// <summary>A language code, lower case (<c>en</c>, <c>zh-Hans</c>); empty for none.</summary>
    public string Language { get; init; } = "";

    public bool Live { get; init; }

    public bool Captions { get; init; }

    public string SafeSearch { get; init; } = "moderate";

    /// <summary>Whether a filter only videos have is set: length, live or captions.</summary>
    public bool VideoOnly => Length != "any" || Live || Captions;

    /// <summary>The user's saved choices under <paramref name="effective"/>; anything unreadable in them is left at YouTube's own.</summary>
    public static YouTubeSearchFilters Defaults(AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        return new YouTubeSearchFilters
        {
            Order = Pick(effective.YouTubeSearchOrder, Orders) ?? "relevance",
            Region = NormalizeRegion(effective.YouTubeRegion) ?? "",
            Language = NormalizeLanguage(effective.YouTubeLanguage) ?? "",
            SafeSearch = Pick(effective.YouTubeSafeSearch, SafeSearches) ?? "moderate",
        };
    }

    /// <summary>
    /// The results page's <c>sp</c> code for <paramref name="filters"/> (2026-12-07, the keyless search; each value checked live that day
    /// against the page's own filter links): a protobuf, base64. Field 1 the sort (3, Popularity, for <c>views</c>; nothing for
    /// relevance); field 2 the filters: 1 the upload date (<see cref="DateBucket"/>), 2 the type (video 1, channel 2, playlist 3, always set
    /// so shorts and shelves stay out), and on a video search 3 the length (short 4, medium 5, long 2: the page's under 3 minutes, 3 to 20
    /// and over 20), 5 captions and 8 live. An order the page can't sort by, or <c>since</c> past a year, adds nothing. Pure; pinned.
    /// </summary>
    public static string PageCode(YouTubeSearchFilters filters, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(filters);
        var inner = new List<byte>();
        if (filters.Since is { } since && DateBucket(now - since) is { } bucket)
        {
            inner.AddRange([0x08, bucket]);
        }

        inner.AddRange([0x10, filters.Kind switch { YouTubeKind.Channel => (byte)2, YouTubeKind.Playlist => (byte)3, _ => (byte)1 }]);
        if (filters.Kind == YouTubeKind.Video)
        {
            if (filters.Length switch { "short" => (byte)4, "medium" => (byte)5, "long" => (byte)2, _ => (byte)0 } is > 0 and var length)
            {
                inner.AddRange([0x18, length]);
            }

            if (filters.Captions)
            {
                inner.AddRange([0x28, 0x01]);
            }

            if (filters.Live)
            {
                inner.AddRange([0x40, 0x01]);
            }
        }

        var code = new List<byte>();
        if (filters.Order == "views")
        {
            code.AddRange([0x08, 0x03]);
        }

        code.AddRange([0x12, (byte)inner.Count]);
        code.AddRange(inner);
        return Convert.ToBase64String(code.ToArray());
    }

    /// <summary>
    /// The page's upload-date bucket covering <paramref name="age"/> (2026-12-07): the smallest of Today (2), This week (3), This month (4)
    /// and This year (5) that reaches it, an hour's slack on each so <c>since: week</c> read a moment ago still fits; null past a year. Pure; pinned.
    /// </summary>
    public static byte? DateBucket(TimeSpan age)
    {
        var slack = TimeSpan.FromHours(1);
        return age <= TimeSpan.FromDays(1) + slack ? 2
            : age <= TimeSpan.FromDays(7) + slack ? 3
            : age <= TimeSpan.FromDays(31) + slack ? 4
            : age <= TimeSpan.FromDays(366) + slack ? 5
            : null;
    }

    /// <summary>The API's word for <paramref name="order"/>: <c>views</c> is <c>viewCount</c>; null for none of <see cref="Orders"/>.</summary>
    public static string? ApiOrder(string? order) => Pick(order, Orders) switch
    {
        "views" => "viewCount",
        var known => known,
    };

    /// <summary>A region code: two ASCII letters, upper-cased; empty stays empty; null for anything else.</summary>
    public static string? NormalizeRegion(string? text)
    {
        text = text?.Trim() ?? "";
        return text.Length == 0 ? "" : text.Length == 2 && text.All(char.IsAsciiLetter) ? text.ToUpperInvariant() : null;
    }

    /// <summary>
    /// A language code: two or three ASCII letters, lower-cased, with a script or region after a hyphen kept as written
    /// (<c>zh-Hans</c>, <c>pt-BR</c>); empty stays empty; null for anything else.
    /// </summary>
    public static string? NormalizeLanguage(string? text)
    {
        text = text?.Trim() ?? "";
        if (text.Length == 0)
        {
            return "";
        }

        int dash = text.IndexOf('-', StringComparison.Ordinal);
        string head = dash < 0 ? text : text[..dash];
        string tail = dash < 0 ? "" : text[(dash + 1)..];
        bool ok = head.Length is 2 or 3 && head.All(char.IsAsciiLetter) && (dash < 0 || (tail.Length is >= 2 and <= 4 && tail.All(char.IsAsciiLetterOrDigit)));
        return ok ? head.ToLowerInvariant() + (dash < 0 ? "" : "-" + tail) : null;
    }

    /// <summary>
    /// How recent <paramref name="text"/> means, from <paramref name="now"/>: <c>today</c>, <c>week</c>, <c>month</c>, <c>year</c>, or a
    /// date (<c>2026-01-31</c>, from its start, UTC); null for anything else.
    /// </summary>
    public static DateTimeOffset? ParseSince(string? text, DateTimeOffset now)
    {
        text = text?.Trim().ToLowerInvariant() ?? "";
        foreach (var (word, back) in Recent)
        {
            if (text == word)
            {
                return now.ToUniversalTime() - back;
            }
        }

        return DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var date)
            ? new DateTimeOffset(date, TimeSpan.Zero)
            : null;
    }

    private static string? Pick(string? text, IReadOnlyList<string> words)
    {
        string wanted = text?.Trim().ToLowerInvariant() ?? "";
        return words.FirstOrDefault(w => w == wanted);
    }
}

/// <summary>
/// A search's filters as given (2026-10-08): each null when left out, so the user's saved choice (or YouTube's own) stands. The tool's
/// arguments and <c>/youtube search</c>'s switches both read into one; <see cref="Resolve"/> checks them and lays them over
/// <see cref="YouTubeSearchFilters.Defaults"/>, so the tool, <c>/youtube</c> and headless refuse the same things in the same words.
/// </summary>
public sealed record YouTubeSearchChoices(
    string? Kind = null,
    string? Order = null,
    string? Length = null,
    string? Since = null,
    string? Region = null,
    string? Language = null,
    bool? Live = null,
    bool? Captions = null,
    string? SafeSearch = null)
{
    /// <summary>The kinds as a search names them.</summary>
    public static readonly IReadOnlyList<string> Kinds = ["video", "playlist", "channel"];

    /// <summary>Nothing given: the saved choices alone.</summary>
    public static YouTubeSearchChoices None { get; } = new();

    /// <summary>
    /// The filters these choices make over <paramref name="effective"/>'s saved ones, or the error (led by <c>Error: </c>) for the first
    /// that does not read, or for a video-only filter on a playlist or channel search.
    /// </summary>
    public (YouTubeSearchFilters? Filters, string? Error) Resolve(AppSettingsData effective, DateTimeOffset now)
    {
        var filters = YouTubeSearchFilters.Defaults(effective);
        if (Kind is not null)
        {
            string kind = Kind.Trim().ToLowerInvariant().TrimEnd('s');
            if (!Kinds.Contains(kind))
            {
                return (null, YouTubeText.NotOneOf("kind", Kind, Kinds));
            }

            filters = filters with { Kind = kind switch { "playlist" => YouTubeKind.Playlist, "channel" => YouTubeKind.Channel, _ => YouTubeKind.Video } };
        }

        if (Order is not null)
        {
            if (YouTubeSearchFilters.ApiOrder(Order) is null)
            {
                return (null, YouTubeText.NotOneOf("order", Order, YouTubeSearchFilters.Orders));
            }

            filters = filters with { Order = Order.Trim().ToLowerInvariant(), OrderAsked = true };
        }

        if (Length is not null)
        {
            string length = Length.Trim().ToLowerInvariant();
            if (!YouTubeSearchFilters.Lengths.Contains(length))
            {
                return (null, YouTubeText.NotOneOf("length", Length, YouTubeSearchFilters.Lengths));
            }

            filters = filters with { Length = length };
        }

        if (Since is not null)
        {
            if (YouTubeSearchFilters.ParseSince(Since, now) is not { } since)
            {
                return (null, YouTubeText.NotASince(Since));
            }

            filters = filters with { Since = since };
        }

        if (Region is not null)
        {
            if (YouTubeSearchFilters.NormalizeRegion(Region) is not { } region)
            {
                return (null, YouTubeText.NotARegion(Region));
            }

            filters = filters with { Region = region };
        }

        if (Language is not null)
        {
            if (YouTubeSearchFilters.NormalizeLanguage(Language) is not { } language)
            {
                return (null, YouTubeText.NotALanguage(Language));
            }

            filters = filters with { Language = language };
        }

        if (SafeSearch is not null)
        {
            string safe = SafeSearch.Trim().ToLowerInvariant();
            if (!YouTubeSearchFilters.SafeSearches.Contains(safe))
            {
                return (null, YouTubeText.NotOneOf("safe_search", SafeSearch, YouTubeSearchFilters.SafeSearches));
            }

            filters = filters with { SafeSearch = safe };
        }

        filters = filters with { Live = Live ?? false, Captions = Captions ?? false };
        return filters.Kind != YouTubeKind.Video && filters.VideoOnly ? (null, YouTubeText.VideoOnlyFilter) : (filters, null);
    }
}

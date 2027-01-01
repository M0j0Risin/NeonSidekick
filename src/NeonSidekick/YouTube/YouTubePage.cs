using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using NeonSidekick.Diagnostics;
using NeonSidekick.Web;

namespace NeonSidekick.YouTube;

/// <summary>
/// YouTube's own pages read without a key (2026-12-07, feature idea #51, the user's picks: our own reader under the app's license, an
/// automatic fallback, the filters kept). <see cref="SearchAsync"/> reads a results page (<c>/results?search_query=…&amp;sp=…</c>): the
/// page's <c>ytInitialData</c> script, cut out whole as one JSON value (<see cref="InitialJson"/>) and read by hand over
/// <see cref="JsonDocument"/>, so nothing is reflected. A video's length, views and age come with the page, with no second call; its age
/// is YouTube's own "4y ago", so <see cref="YouTubeHit.PublishedApprox"/> is set. The watch page's chapters (Part 7) reuse
/// <see cref="GetAsync"/> and <see cref="InitialJson"/>.
///
/// <para>Through the web tools' client (<see cref="WebAccess.Http"/>), so <see cref="LanPolicy"/> and the network mode hold. That client
/// sends no browser headers of its own, so each request takes the web fetcher's (<see cref="BrowserHeaders.Apply"/>, the identity
/// <see cref="BrowserIdentity.ForHttp"/> gives), or YouTube serves a page without <c>ytInitialData</c>. A consent cookie
/// (<see cref="ConsentCookie"/>, checked live 2026-12-07) keeps a European address off <c>consent.youtube.com</c>.</para>
///
/// <para>A page that loaded with neither hits nor YouTube's own empty-search notice (its <c>EMPTY_SEARCH</c> icon, the same in every
/// language) is <see cref="YouTubeFailure.PageChanged"/>, as is a page without <c>ytInitialData</c>: YouTube changed its page, and the
/// log names what came back. Checked live 2026-12-07: videos as <c>videoRenderer</c>, channels as <c>channelRenderer</c> (its handle in
/// <c>subscriberCountText</c> and its subscribers in <c>videoCountText</c>), playlists as a <c>lockupViewModel</c> of
/// <c>LOCKUP_CONTENT_TYPE_PLAYLIST</c> (the older <c>playlistRenderer</c> read too); mixes (<c>RD…</c>), shorts and shelves passed over.</para>
/// </summary>
public sealed partial class YouTubePage
{
    /// <summary>The results page.</summary>
    public static readonly Uri ResultsEndpoint = new("https://www.youtube.com/results");

    /// <summary>The consent cookie sent with every page (2026-12-07): YouTube's "reject all", so no consent page stands in the way.</summary>
    public const string ConsentCookie = "SOCS=CAI";

    /// <summary>The most of a page read (2026-12-08, review #28): a results or watch page runs about 1–2 MB.</summary>
    public const int MaxPageBytes = 8 * 1024 * 1024;

    private const string Category = "YouTube";
    private readonly HttpClient _http;
    private readonly Func<BrowserIdentity> _identity;

    public YouTubePage(HttpClient http, Func<BrowserIdentity> identity)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _identity = identity ?? throw new ArgumentNullException(nameof(identity));
    }

    /// <summary>
    /// The results page's address for <paramref name="query"/> under <paramref name="filters"/>, its upload-date bucket from
    /// <paramref name="now"/>: <c>sp</c> only when <see cref="YouTubeSearchFilters.PageCode"/> gives one, <c>hl</c> always English (so the
    /// ages and counts read; the language filter is the key's alone), <c>gl</c> the region when set. Pinned.
    /// </summary>
    public static Uri SearchUrl(string query, YouTubeSearchFilters filters, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(filters);
        var url = new StringBuilder(ResultsEndpoint.AbsoluteUri).Append("?search_query=").Append(Uri.EscapeDataString(query.Trim()));
        if (YouTubeSearchFilters.PageCode(filters, now) is { Length: > 0 } code)
        {
            url.Append("&sp=").Append(Uri.EscapeDataString(code));
        }

        // 2026-12-08, review fix #10: always English, whatever Language says. A page in another language writes its ages and counts
        // in words ParseAge and ParseCount don't read, so since went dead and views read wrong; the router notes the language unapplied.
        url.Append("&hl=en");
        if (filters.Region.Length > 0)
        {
            url.Append("&gl=").Append(filters.Region);
        }

        return new Uri(url.ToString());
    }

    /// <summary>
    /// At most <paramref name="max"/> hits for <paramref name="query"/> from one results page (about 20, the app's whole range), the
    /// filters as the page's own; the page's upload-date buckets are coarse (two days asks This week; past a year there is none), so for
    /// every <c>since</c> the hits older than it (by their approximate age) are dropped here too. The filters must already be ones the page
    /// can apply (<see cref="YouTubeSearchRouter"/> checks).
    /// </summary>
    public async Task<YouTubeSearchOutcome> SearchAsync(string query, int max, YouTubeSearchFilters filters, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(filters);
        var (body, failure) = await GetAsync(SearchUrl(query, filters, now), cancellationToken).ConfigureAwait(false);
        if (failure is { } refused)
        {
            DiagnosticLog.Info(Category, $"page search \"{query}\": {refused.Failure} {refused.Detail}");
            return refused;
        }

        if (ParseResults(body!, filters.Kind, now) is not { } hits)
        {
            DiagnosticLog.Info(Category, $"page search \"{query}\": the page didn't read ({Describe(body!)}).");
            return YouTubeSearchOutcome.Failed(YouTubeFailure.PageChanged);
        }

        if (filters.Since is { } since)
        {
            hits = hits.Where(h => h.Published is not { } published || published >= since).ToList();
        }

        DiagnosticLog.Info(Category, $"page search \"{query}\" ({filters.Kind}): {hits.Count.ToString(CultureInfo.InvariantCulture)} found.");
        return new YouTubeSearchOutcome(hits.Take(Math.Max(1, max)).ToList());
    }

    /// <summary>
    /// One page's HTML, or why there is none (the API's own failures: <see cref="YouTubeFailure.Refused"/>, <see cref="YouTubeFailure.Timeout"/>,
    /// <see cref="YouTubeFailure.Failed"/>), within <paramref name="timeout"/> (the search's 20 s unless given). A consent page in its place
    /// is <see cref="YouTubeFailure.PageChanged"/>.
    /// </summary>
    public async Task<(string? Body, YouTubeSearchOutcome? Failure)> GetAsync(Uri url, CancellationToken cancellationToken, TimeSpan? timeout = null)
    {
        ArgumentNullException.ThrowIfNull(url);
        try
        {
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            budget.CancelAfter(timeout ?? YouTubeDataApi.Timeout);
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            BrowserHeaders.Apply(request, _identity(), referer: null, site: "none");
            request.Headers.TryAddWithoutValidation("Cookie", ConsentCookie);

            // 2026-12-08, review fix #27: out of the web tools' shared cookie jar; the consent header above is all YouTube gets, and
            // nothing it sets lands in the jar the other web tools send.
            request.Options.Set(WebHttp.NoCookiesKey, true);
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, budget.Token).ConfigureAwait(false);

            // 2026-12-08, review fix #26: the web client follows no redirects itself, so the consent page comes as a 3xx whose
            // Location is consent.youtube.com: that's PageChanged as before; any other redirect is reported with where it pointed.
            var location = response.Headers.Location is { } to ? (to.IsAbsoluteUri ? to : new Uri(url, to)) : null;
            var landed = (int)response.StatusCode is >= 300 and < 400 ? location : response.RequestMessage?.RequestUri;
            if (landed is not null && landed.Host.StartsWith("consent.", StringComparison.OrdinalIgnoreCase))
            {
                DiagnosticLog.Info(Category, $"{url.AbsolutePath}: sent to {landed.Host}.");
                return (null, YouTubeSearchOutcome.Failed(YouTubeFailure.PageChanged));
            }

            if ((int)response.StatusCode is >= 300 and < 400)
            {
                string where = location is null ? "" : " to " + location.Host + location.AbsolutePath;
                return (null, YouTubeSearchOutcome.Failed(YouTubeFailure.Failed, ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + " " + response.ReasonPhrase + where));
            }

            if (!response.IsSuccessStatusCode)
            {
                return (null, YouTubeSearchOutcome.Failed(YouTubeFailure.Failed, ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + " " + response.ReasonPhrase));
            }

            // Read under a cap (2026-12-08, review #28: the whole body was buffered, however large): a page past it isn't one YouTube serves.
            using var stream = await response.Content.ReadAsStreamAsync(budget.Token).ConfigureAwait(false);
            var (data, capped) = await Files.StreamCap.ReadAsync(stream, MaxPageBytes, budget.Token).ConfigureAwait(false);
            if (capped)
            {
                DiagnosticLog.Info(Category, $"{url.AbsolutePath}: over {MaxPageBytes / (1024 * 1024)} MB, not read.");
                return (null, YouTubeSearchOutcome.Failed(YouTubeFailure.PageChanged));
            }

            return (System.Text.Encoding.UTF8.GetString(data), null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (null, YouTubeSearchOutcome.Failed(YouTubeFailure.Timeout));
        }
        catch (HttpRequestException ex) when (ex is NetworkRefusedException || ex.InnerException is NetworkRefusedException)
        {
            var refused = ex as NetworkRefusedException ?? (NetworkRefusedException)ex.InnerException!;
            return (null, YouTubeSearchOutcome.Failed(YouTubeFailure.Refused, refused.Message));
        }
        catch (HttpRequestException ex)
        {
            return (null, YouTubeSearchOutcome.Failed(YouTubeFailure.Failed, ex.Message));
        }
    }

    /// <summary>
    /// The lengths of <paramref name="ids"/> from their watch pages (2027-01-01, no key needed), <see cref="YouTubeTitles.Parallel"/> at a time,
    /// each handed to <paramref name="found"/> as it is read; 0 for a page that gives none or didn't load. Throws only on a cancel.
    /// </summary>
    public Task LengthsAsync(IReadOnlyList<string> ids, Action<IReadOnlyDictionary<string, double>> found, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(found);
        return Parallel.ForEachAsync(ids, new ParallelOptions { MaxDegreeOfParallelism = YouTubeTitles.Parallel, CancellationToken = cancellationToken }, async (id, token) =>
        {
            var (body, failure) = await GetAsync(YouTubeChapters.WatchUrl(id), token, YouTubeDataApi.LookupTimeout).ConfigureAwait(false);
            double length = failure is null ? ParseVideoLength(body!) : 0;
            if (length <= 0)
            {
                DiagnosticLog.Info(Category, $"length of {id}: {(failure is null ? "none on its page" : $"{failure.Failure} {failure.Detail}")}.");
            }

            found(new Dictionary<string, double>(StringComparer.Ordinal) { [id] = length });
        });
    }

    /// <summary>A watch page's video length in seconds (<c>videoDetails.lengthSeconds</c>, a string); 0 for a live one and a page without it. Pure; pinned.</summary>
    public static double ParseVideoLength(string html)
    {
        using var player = InitialJson(html, "ytInitialPlayerResponse");
        return player is not null && long.TryParse(Path(player.RootElement, "videoDetails", "lengthSeconds"), NumberStyles.None, CultureInfo.InvariantCulture, out long seconds)
            ? seconds
            : 0;
    }

    /// <summary>
    /// The JSON value a page's script assigns to <paramref name="name"/> (<c>ytInitialData</c>, <c>ytInitialPlayerResponse</c>): cut out
    /// whole by <see cref="Utf8JsonReader"/> from the first <c>{</c> after the name, so the end is never guessed; null when the name or a
    /// readable value isn't there. Pure; pinned.
    /// </summary>
    public static JsonDocument? InitialJson(string html, string name)
    {
        ArgumentNullException.ThrowIfNull(html);
        ArgumentNullException.ThrowIfNull(name);
        foreach (string marker in new[] { "var " + name + " = ", "window[\"" + name + "\"] = ", name + " = " })
        {
            int at = html.IndexOf(marker, StringComparison.Ordinal);
            if (at < 0)
            {
                continue;
            }

            int start = at + marker.Length;
            while (start < html.Length && char.IsWhiteSpace(html[start]))
            {
                start++;
            }

            if (start >= html.Length || html[start] != '{')
            {
                continue;
            }

            try
            {
                var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(html, start, html.Length - start), new JsonReaderOptions { AllowTrailingCommas = false });
                return JsonDocument.ParseValue(ref reader);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        return null;
    }

    /// <summary>
    /// A results page's hits of <paramref name="kind"/> in the page's order, or an empty list for YouTube's own "No results found"; null for
    /// a page that didn't read (no <c>ytInitialData</c>, or neither hits nor the empty notice). Ages from <paramref name="now"/>. Pure; pinned.
    /// </summary>
    public static IReadOnlyList<YouTubeHit>? ParseResults(string html, YouTubeKind kind, DateTimeOffset now)
    {
        using var data = InitialJson(html, "ytInitialData");
        if (data is null)
        {
            return null;
        }

        var hits = new List<YouTubeHit>();
        bool empty = false;
        foreach (var section in Sections(data.RootElement))
        {
            if (section.TryGetProperty("backgroundPromoRenderer", out var promo) && Path(promo, "icon", "iconType") is "EMPTY_SEARCH")
            {
                empty = true;
                continue;
            }

            var hit = kind switch
            {
                YouTubeKind.Channel => Channel(section),
                YouTubeKind.Playlist => Playlist(section),
                _ => Video(section, now),
            };
            if (hit is not null && !hits.Any(h => h.Id == hit.Id))
            {
                hits.Add(hit);
            }
        }

        return hits.Count > 0 || empty ? hits : null;
    }

    // Every item of the results' item sections, in order.
    private static IEnumerable<JsonElement> Sections(JsonElement root)
    {
        if (!TryPath(root, out var sections, "contents", "twoColumnSearchResultsRenderer", "primaryContents", "sectionListRenderer", "contents")
            || sections.ValueKind != JsonValueKind.Array)
        {
            yield break;
        }

        foreach (var section in sections.EnumerateArray())
        {
            if (TryPath(section, out var contents, "itemSectionRenderer", "contents") && contents.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in contents.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.Object)
                    {
                        yield return item;
                    }
                }
            }
        }
    }

    // A videoRenderer: its id, title, channel, length, views, age and live badge; else a video's lockupViewModel (LockupVideo).
    private static YouTubeHit? Video(JsonElement item, DateTimeOffset now)
    {
        if (!item.TryGetProperty("videoRenderer", out var video))
        {
            return LockupVideo(item, now);
        }

        if (Text(video, "videoId") is not { Length: > 0 } id || !Viewer.VideoRequest.IsVideoId(id))
        {
            return null;
        }

        var live = YouTubeLive.None;
        if (video.TryGetProperty("upcomingEventData", out var upcoming) && upcoming.ValueKind == JsonValueKind.Object)
        {
            live = YouTubeLive.Upcoming;
        }
        else if (video.TryGetProperty("badges", out var badges) && badges.ValueKind == JsonValueKind.Array
            && badges.EnumerateArray().Any(b => Path(b, "metadataBadgeRenderer", "style") is "BADGE_STYLE_TYPE_LIVE_NOW"))
        {
            live = YouTubeLive.Live;
        }

        var published = ParseAge(Runs(video, "publishedTimeText"), now);
        return new YouTubeHit(
            id,
            Runs(video, "title"),
            Runs(video, "ownerText") is { Length: > 0 } owner ? owner : Runs(video, "longBylineText"),
            published,
            live == YouTubeLive.None ? ParseLength(Runs(video, "lengthText")) : null,
            ParseCount(Runs(video, "viewCountText")),
            live,
            YouTubeKind.Video,
            PublishedApprox: published is not null);
    }

    /// <summary>
    /// A video's <c>lockupViewModel</c> (2026-12-07, found by the live check: YouTube serves some fresh visitors this newer layout, every video a
    /// lockup and no videoRenderer): the title; the byline row's parts in order, the channel first (two joined by "and …"), then the views
    /// (<c>59M</c>, <c>12K watching</c>, labeled "… views" or "… watching") and the age (<c>4y ago</c>, <c>Streamed 2y ago</c>); the length on the
    /// thumbnail's badge, and a LIVE-styled badge for a live video.
    /// </summary>
    private static YouTubeHit? LockupVideo(JsonElement item, DateTimeOffset now)
    {
        if (!item.TryGetProperty("lockupViewModel", out var lockup) || Text(lockup, "contentType") != "LOCKUP_CONTENT_TYPE_VIDEO"
            || Text(lockup, "contentId") is not { Length: > 0 } id || !Viewer.VideoRequest.IsVideoId(id))
        {
            return null;
        }

        string title = TryPath(lockup, out var t, "metadata", "lockupMetadataViewModel", "title") ? Text(t, "content") : "";
        var channel = new List<string>();
        long? views = null;
        DateTimeOffset? published = null;
        foreach (var part in BylineParts(lockup))
        {
            string text = TryPath(part, out var at, "avatarStack", "avatarStackViewModel", "text") ? Text(at, "content")
                : TryPath(part, out var plain, "text") ? Text(plain, "content") : "";
            string label = Text(part, "accessibilityLabel");
            if (text.Length == 0)
            {
                continue;
            }

            if (channel.Count == 0 || (views is null && published is null && text.StartsWith("and ", StringComparison.Ordinal)))
            {
                channel.Add(text);
            }
            else if (ParseAge(text, now) is { } age)
            {
                published ??= age;
            }
            else if (views is null && (label.Contains("view", StringComparison.OrdinalIgnoreCase) || label.Contains("watching", StringComparison.OrdinalIgnoreCase)
                || text.Contains("watching", StringComparison.OrdinalIgnoreCase)))
            {
                views = ParseCount(text);
            }
        }

        var live = YouTubeLive.None;
        TimeSpan? length = null;
        foreach (var badge in ThumbnailBadges(lockup))
        {
            string style = Text(badge, "badgeStyle");
            if (style.Contains("LIVE", StringComparison.Ordinal))
            {
                live = YouTubeLive.Live;
            }
            else if (style.Contains("UPCOMING", StringComparison.Ordinal))
            {
                live = YouTubeLive.Upcoming;
            }
            else
            {
                length ??= ParseLength(Text(badge, "text"));
            }
        }

        return new YouTubeHit(
            id,
            title,
            string.Join(" ", channel),
            published,
            live == YouTubeLive.None ? length : null,
            views,
            live,
            YouTubeKind.Video,
            PublishedApprox: published is not null);
    }

    // A lockup's byline row's parts (the row the page marks BYLINE, else its first row with parts).
    private static IEnumerable<JsonElement> BylineParts(JsonElement lockup)
    {
        if (!TryPath(lockup, out var rows, "metadata", "lockupMetadataViewModel", "metadata", "contentMetadataViewModel", "metadataRows")
            || rows.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var withParts = rows.EnumerateArray().Where(r => r.ValueKind == JsonValueKind.Object && r.TryGetProperty("metadataParts", out var p) && p.ValueKind == JsonValueKind.Array).ToList();
        var byline = withParts.FirstOrDefault(r => Path(r, "lockupContentMetadataRowExtension", "contentType") is "METADATA_ROW_CONTENT_TYPE_BYLINE");
        var row = byline.ValueKind == JsonValueKind.Object ? byline : withParts.FirstOrDefault();
        return row.ValueKind == JsonValueKind.Object ? row.GetProperty("metadataParts").EnumerateArray().Where(p => p.ValueKind == JsonValueKind.Object).ToList() : [];
    }

    // A lockup's thumbnail badges (the bottom overlay's: a length, or LIVE).
    private static IEnumerable<JsonElement> ThumbnailBadges(JsonElement lockup)
    {
        if (!TryPath(lockup, out var overlays, "contentImage", "thumbnailViewModel", "overlays") || overlays.ValueKind != JsonValueKind.Array)
        {
            yield break;
        }

        foreach (var overlay in overlays.EnumerateArray())
        {
            if (TryPath(overlay, out var badges, "thumbnailBottomOverlayViewModel", "badges") && badges.ValueKind == JsonValueKind.Array)
            {
                foreach (var badge in badges.EnumerateArray())
                {
                    if (TryPath(badge, out var model, "thumbnailBadgeViewModel") && model.ValueKind == JsonValueKind.Object)
                    {
                        yield return model;
                    }
                }
            }
        }
    }

    // A channelRenderer: its id, name, subscribers and videos, wherever the page put each (its handle sits in subscriberCountText).
    private static YouTubeHit? Channel(JsonElement item)
    {
        if (!item.TryGetProperty("channelRenderer", out var channel) || Text(channel, "channelId") is not { Length: > 0 } id)
        {
            return null;
        }

        string[] counts = [Runs(channel, "subscriberCountText"), Runs(channel, "videoCountText")];
        long? subscribers = counts.Where(c => c.Contains("subscriber", StringComparison.OrdinalIgnoreCase)).Select(ParseCount).FirstOrDefault(c => c is not null);
        long? videos = counts.Where(c => c.Contains("video", StringComparison.OrdinalIgnoreCase)).Select(ParseCount).FirstOrDefault(c => c is not null);
        string name = Runs(channel, "title");
        return new YouTubeHit(id, name, name, null, null, null, YouTubeLive.None, YouTubeKind.Channel, videos, subscribers);
    }

    // A playlist: the lockupViewModel of a playlist (a mix, RD…, passed over: it only plays), or the older playlistRenderer.
    private static YouTubeHit? Playlist(JsonElement item)
    {
        if (item.TryGetProperty("playlistRenderer", out var old))
        {
            return Text(old, "playlistId") is { Length: > 0 } oldId && !oldId.StartsWith("RD", StringComparison.Ordinal)
                ? new YouTubeHit(oldId, Runs(old, "title"), Runs(old, "shortBylineText") is { Length: > 0 } by ? by : Runs(old, "longBylineText"),
                    null, null, null, YouTubeLive.None, YouTubeKind.Playlist, ParseCount(Text(old, "videoCount")))
                : null;
        }

        if (!item.TryGetProperty("lockupViewModel", out var lockup) || Text(lockup, "contentType") != "LOCKUP_CONTENT_TYPE_PLAYLIST"
            || Text(lockup, "contentId") is not { Length: > 0 } id || id.StartsWith("RD", StringComparison.Ordinal))
        {
            return null;
        }

        string title = TryPath(lockup, out var t, "metadata", "lockupMetadataViewModel", "title") ? Text(t, "content") : "";
        string channel = "";
        if (TryPath(lockup, out var rows, "metadata", "lockupMetadataViewModel", "metadata", "contentMetadataViewModel", "metadataRows")
            && rows.ValueKind == JsonValueKind.Array && rows.GetArrayLength() > 0
            && TryPath(rows[0], out var parts, "metadataParts") && parts.ValueKind == JsonValueKind.Array && parts.GetArrayLength() > 0
            && TryPath(parts[0], out var first, "text"))
        {
            channel = Text(first, "content");
        }

        long? count = null;
        foreach (string badge in Badges(lockup))
        {
            if (ParseCount(badge) is { } n)
            {
                count = n;
                break;
            }
        }

        return new YouTubeHit(id, title, channel, null, null, null, YouTubeLive.None, YouTubeKind.Playlist, count);
    }

    // A lockup's thumbnail badges' texts ("4,749 videos").
    private static IEnumerable<string> Badges(JsonElement element)
    {
        var found = new List<string>();
        Collect(element, found, 0);
        return found;

        static void Collect(JsonElement e, List<string> found, int depth)
        {
            if (depth > 24)
            {
                return;
            }

            if (e.ValueKind == JsonValueKind.Object)
            {
                foreach (var p in e.EnumerateObject())
                {
                    if (p.NameEquals("thumbnailBadgeViewModel") && p.Value.ValueKind == JsonValueKind.Object && Text(p.Value, "text") is { Length: > 0 } text)
                    {
                        found.Add(text);
                    }
                    else if (!p.NameEquals("metadata"))
                    {
                        Collect(p.Value, found, depth + 1);
                    }
                }
            }
            else if (e.ValueKind == JsonValueKind.Array)
            {
                foreach (var v in e.EnumerateArray())
                {
                    Collect(v, found, depth + 1);
                }
            }
        }
    }

    /// <summary>
    /// A length as the page writes it (<c>3:07</c>, <c>24:37:03</c>); null for anything else. Pure; pinned.
    /// </summary>
    public static TimeSpan? ParseLength(string text)
    {
        string[] parts = (text ?? "").Trim().Split(':');
        if (parts.Length is < 2 or > 3)
        {
            return null;
        }

        long seconds = 0;
        foreach (string part in parts)
        {
            if (part.Length == 0 || !part.All(char.IsAsciiDigit) || !long.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out long n))
            {
                return null;
            }

            seconds = (seconds * 60) + n;
        }

        return TimeSpan.FromSeconds(seconds);
    }

    /// <summary>
    /// A count as the page writes it: <c>6,594,072 views</c>, <c>12,321 watching</c>, <c>15.8M subscribers</c>, <c>4,749 videos</c>,
    /// <c>No views</c> (0); null with no number. Pure; pinned.
    /// </summary>
    public static long? ParseCount(string text)
    {
        text = (text ?? "").Trim();
        if (text.StartsWith("No ", StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        var match = CountPattern().Match(text);
        if (!match.Success)
        {
            return null;
        }

        string digits = match.Groups["n"].Value.Replace(",", "", StringComparison.Ordinal).Replace(" ", "", StringComparison.Ordinal);
        if (!double.TryParse(digits, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double value))
        {
            return null;
        }

        double scale = match.Groups["unit"].Value.ToUpperInvariant() switch
        {
            "K" => 1e3,
            "M" => 1e6,
            "B" => 1e9,
            _ => 1,
        };
        return (long)Math.Round(value * scale);
    }

    /// <summary>
    /// An age as the page writes it (<c>4y ago</c>, <c>2mo ago</c>, <c>6d ago</c>, <c>3 years ago</c>, <c>Streamed 2 weeks ago</c>) as the
    /// moment it stands for from <paramref name="now"/> (a month 30 days, a year 365); null for anything else. Pure; pinned.
    /// </summary>
    public static DateTimeOffset? ParseAge(string text, DateTimeOffset now)
    {
        var match = AgePattern().Match(text ?? "");
        if (!match.Success || !int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int n))
        {
            return null;
        }

        string unit = match.Groups["unit"].Value.ToLowerInvariant();
        TimeSpan one = unit switch
        {
            var u when u.StartsWith("y", StringComparison.Ordinal) => TimeSpan.FromDays(365),
            var u when u.StartsWith("mo", StringComparison.Ordinal) => TimeSpan.FromDays(30),
            var u when u.StartsWith("w", StringComparison.Ordinal) => TimeSpan.FromDays(7),
            var u when u.StartsWith("d", StringComparison.Ordinal) => TimeSpan.FromDays(1),
            var u when u.StartsWith("h", StringComparison.Ordinal) => TimeSpan.FromHours(1),
            var u when u.StartsWith("m", StringComparison.Ordinal) => TimeSpan.FromMinutes(1),
            _ => TimeSpan.FromSeconds(1),
        };
        return now.ToUniversalTime() - (one * n);
    }

    // The page's size and its first keys, for the log when it didn't read.
    private static string Describe(string body)
    {
        using var data = InitialJson(body, "ytInitialData");
        string keys = data is { RootElement.ValueKind: JsonValueKind.Object } d ? string.Join(",", d.RootElement.EnumerateObject().Take(6).Select(p => p.Name)) : "no ytInitialData";
        return body.Length.ToString(CultureInfo.InvariantCulture) + " chars, " + keys;
    }

    /// <summary>A text field as the page writes one: <c>{"simpleText"}</c>, <c>{"runs":[{"text"}]}</c> joined, or <c>{"content"}</c>; empty when absent.</summary>
    internal static string Runs(JsonElement element, string name)
    {
        // 2026-12-08, review fix #55: a non-object (a malformed marker's renderer) reads as empty instead of throwing.
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var field))
        {
            return "";
        }

        if (field.ValueKind == JsonValueKind.String)
        {
            return field.GetString() ?? "";
        }

        if (field.ValueKind != JsonValueKind.Object)
        {
            return "";
        }

        if (Text(field, "simpleText") is { Length: > 0 } simple)
        {
            return simple;
        }

        if (field.TryGetProperty("runs", out var runs) && runs.ValueKind == JsonValueKind.Array)
        {
            return string.Concat(runs.EnumerateArray().Select(r => r.ValueKind == JsonValueKind.Object ? Text(r, "text") : ""));
        }

        return Text(field, "content");
    }

    internal static string Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";

    internal static bool TryPath(JsonElement element, out JsonElement found, params string[] names)
    {
        found = element;
        foreach (string name in names)
        {
            if (found.ValueKind != JsonValueKind.Object || !found.TryGetProperty(name, out found))
            {
                found = default;
                return false;
            }
        }

        return true;
    }

    private static string? Path(JsonElement element, params string[] names) =>
        TryPath(element, out var found, names) && found.ValueKind == JsonValueKind.String ? found.GetString() : null;

    [GeneratedRegex(@"(?<n>\d[\d,. ]*)\s*(?<unit>[KMB])?\b", RegexOptions.CultureInvariant)]
    private static partial Regex CountPattern();

    [GeneratedRegex(@"(?<n>\d+)\s*(?<unit>years?|yrs?|y|months?|mos?|weeks?|wks?|w|days?|d|hours?|hrs?|h|minutes?|mins?|m|seconds?|secs?|s)\s+ago\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex AgePattern();
}

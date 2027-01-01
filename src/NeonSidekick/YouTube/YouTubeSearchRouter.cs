using NeonSidekick.Diagnostics;
using NeonSidekick.Web;

namespace NeonSidekick.YouTube;

/// <summary>
/// The search the tools, <c>/youtube</c> and headless use (2026-12-07, feature idea #51, the user's picks: an automatic fallback, no new
/// setting). With a key, the Data API (<see cref="YouTubeDataApi"/>); when the API refuses the key (quota used up, not valid, not
/// enabled, restricted), YouTube's results page (<see cref="YouTubePage"/>) with a note leading the answer, so a broken key is never
/// hidden; with no key, the page. A timeout, a network refusal, a filter YouTube refused or its own error is reported as before, with no
/// fallback. The playlist listing and the lookups pass through to the API unchanged (the listing stays key-only, the user's pick).
///
/// <para>Before the page is read the filters are held to what it can do (<see cref="Keyless"/>): an asked-for order it can't sort by
/// (date, rating, title) and strict safe search refuse (<see cref="YouTubeFailure.KeyOnly"/>), a saved one of those orders falls back to
/// relevance with a note. Embeddable-only can't be asked of the page, so a keyless hit may not play embedded; such a video already falls
/// back to <c>open_url</c>.</para>
/// </summary>
public sealed class YouTubeSearchRouter : IYouTubeSearch
{
    private const string Category = "YouTube";
    private readonly YouTubeDataApi _api;
    private readonly YouTubePage _page;
    private readonly TimeProvider _time;

    public YouTubeSearchRouter(YouTubeDataApi api, YouTubePage page, TimeProvider? time = null)
    {
        _api = api ?? throw new ArgumentNullException(nameof(api));
        _page = page ?? throw new ArgumentNullException(nameof(page));
        _time = time ?? TimeProvider.System;
    }

    /// <summary>The router over <paramref name="http"/> (the web tools' client), the page sending <paramref name="identity"/>'s browser headers.</summary>
    public static YouTubeSearchRouter Over(HttpClient http, Func<BrowserIdentity> identity, TimeProvider? time = null) =>
        new(new YouTubeDataApi(http), new YouTubePage(http, identity), time);

    /// <summary>The API alone, for what only it does (the playlist listing, the lookups).</summary>
    public YouTubeDataApi Api => _api;

    public async Task<YouTubeSearchOutcome> SearchAsync(string query, int max, YouTubeSearchFilters filters, string apiKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(filters);
        string note = "";
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            var keyed = await _api.SearchAsync(query, max, filters, apiKey, cancellationToken).ConfigureAwait(false);
            if (keyed.Failure is not (YouTubeFailure.Quota or YouTubeFailure.KeyInvalid or YouTubeFailure.NotEnabled or YouTubeFailure.KeyRestricted))
            {
                return keyed;
            }

            DiagnosticLog.Info(Category, $"search \"{query}\": the key was refused ({keyed.Failure}); reading YouTube's page.");
            note = YouTubeText.KeyRefusedNote(keyed.Failure);
        }

        var (pageFilters, saidOrder, refusal) = Keyless(filters);
        if (refusal is not null)
        {
            return YouTubeSearchOutcome.Failed(YouTubeFailure.KeyOnly, refusal) with { Note = note };
        }

        var outcome = await _page.SearchAsync(query, max, pageFilters!, _time.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        string lead = string.Join(" ", new[] { note, saidOrder ?? "" }.Where(n => n.Length > 0));
        return lead.Length > 0 ? outcome with { Note = lead } : outcome;
    }

    /// <summary>
    /// <paramref name="filters"/> held to what the page can do (2026-12-07): an order it can't sort by is refused when asked for (its pinned
    /// sentence as the refusal) and falls back to relevance with a note when saved; strict safe search is refused whether asked for or
    /// saved, never quietly searched unfiltered; a set language is dropped with a note (the page reads in English), and so is safe search off
    /// (the page's own filter stands, 2026-12-08, review #16). Pure; pinned.
    /// </summary>
    public static (YouTubeSearchFilters? Filters, string? Note, string? Refusal) Keyless(YouTubeSearchFilters filters)
    {
        ArgumentNullException.ThrowIfNull(filters);
        if (filters.SafeSearch == "strict")
        {
            return (null, null, YouTubeText.StrictNeedsKey);
        }

        if (!YouTubeSearchFilters.PageOrders.Contains(filters.Order) && filters.OrderAsked)
        {
            return (null, null, YouTubeText.OrderNeedsKey(filters.Order));
        }

        // 2026-12-08, review fix #10: the page is always read in English (YouTubePage.SearchUrl), so a set language is dropped from
        // the filters and noted, after the saved order's note when both apply.
        var notes = new List<string>();
        if (!YouTubeSearchFilters.PageOrders.Contains(filters.Order))
        {
            notes.Add(YouTubeText.SavedOrderNote(filters.Order));
            filters = filters with { Order = "relevance" };
        }

        if (filters.Language.Length > 0)
        {
            notes.Add(YouTubeText.LanguageNotAppliedNote(filters.Language));
            filters = filters with { Language = "" };
        }

        // Safe search off, asked for or saved (2026-12-08, review #16): the page filters as moderate whatever is asked, so it says so; moderate
        // itself is the page's own behavior and the default, and needs no note.
        if (filters.SafeSearch == "none")
        {
            notes.Add(YouTubeText.SafeSearchNotAppliedNote);
            filters = filters with { SafeSearch = "moderate" };
        }

        return (filters, notes.Count > 0 ? string.Join(" ", notes) : null, null);
    }

    public Task<YouTubePlaylistOutcome> PlaylistAsync(string playlistId, int max, string apiKey, CancellationToken cancellationToken) =>
        _api.PlaylistAsync(playlistId, max, apiKey, cancellationToken);

    public Task<YouTubeVideoInfo?> LookupAsync(string videoId, string? apiKey, CancellationToken cancellationToken) =>
        _api.LookupAsync(videoId, apiKey, cancellationToken);

    public Task<YouTubePlaylistInfo?> LookupPlaylistAsync(string playlistId, string? apiKey, CancellationToken cancellationToken) =>
        _api.LookupPlaylistAsync(playlistId, apiKey, cancellationToken);

    /// <summary>The API's lengths with a key, and the watch pages' for what it could not ask about (2027-01-01).</summary>
    public async Task LengthsAsync(IReadOnlyList<string> ids, string? apiKey, Action<IReadOnlyDictionary<string, double>> found, CancellationToken cancellationToken)
    {
        var left = await _api.KeyedLengthsAsync(ids, apiKey, found, cancellationToken).ConfigureAwait(false);
        await _page.LengthsAsync(left, found, cancellationToken).ConfigureAwait(false);
    }
}

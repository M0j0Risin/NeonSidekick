using System.Net;
using NeonSidekick.App;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.Web;
using NeonSidekick.YouTube;

namespace NeonSidekick.Tests;

/// <summary>
/// YouTube search without a key (2026-12-07, feature idea #51): the results page read from fixtures trimmed from the live pages of that
/// day (<see cref="YouTubePage"/>), the filters as its <c>sp</c> code, and the router's fallback from a refused key.
/// </summary>
public class YouTubePageTests
{
    private const string Key = "AIzaTestKey-not-real";
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    private static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "youtube", name));

    private static YouTubePage Page(StubHttpMessageHandler stub) => new(new HttpClient(stub), () => BrowserIdentity.Fallback);

    // ── The page ─────────────────────────────────────────────────────────────

    [Fact]
    public void ParseResults_Videos_LengthViewsAndApproximateAge_TheMixShelfAndAdPassedOver()
    {
        var hits = YouTubePage.ParseResults(Fixture("results-videos.html"), YouTubeKind.Video, Now)!;

        Assert.Equal(["jfKfPfyJRdk", "zW5wpJY1rgQ", "5qap5aO4i9A", "DWcJFNfaw9c"], hits.Select(h => h.Id));
        var live = hits[0];
        Assert.Equal((YouTubeLive.Live, "Lofi Girl", 12_321L), (live.Live, live.Channel, live.Views!.Value));
        Assert.Null(live.Duration);
        var day = hits[1];
        Assert.Equal("24 hours of lofi } { \"quoted\"", day.Title);   // braces and quotes in a string: the value is cut whole, never guessed
        Assert.Equal(TimeSpan.Parse("1.00:37:03", System.Globalization.CultureInfo.InvariantCulture), day.Duration);
        Assert.Equal(6_594_072L, day.Views);
        Assert.True(day.PublishedApprox);
        Assert.Equal(Now - TimeSpan.FromDays(4 * 365), day.Published);
        Assert.Equal(("Chillhop Music", 0L, Now - TimeSpan.FromDays(6)), (hits[2].Channel, hits[2].Views!.Value, hits[2].Published!.Value));   // longBylineText, "No views", "Streamed 6d ago"
        Assert.Equal(YouTubeLive.Upcoming, hits[3].Live);
    }

    /// <summary>
    /// The newer layout (2026-12-07, caught by the live check: about one fresh visitor in six gets it): every video a <c>lockupViewModel</c>, its
    /// views a bare <c>59M</c> labeled "… views", its age <c>4y ago</c>, its length on the thumbnail's badge, LIVE a badge style; a channel
    /// whose name holds a number, and two channels joined, read whole; the description row is never read for views or an age.
    /// </summary>
    [Fact]
    public void ParseResults_VideosAsLockups_EachField()
    {
        var hits = YouTubePage.ParseResults(Fixture("results-lockups.html"), YouTubeKind.Video, Now)!;

        Assert.Equal(["rFZHOHl-L8A", "n61ULEU7CO0", "Yl0oqaKwxDQ"], hits.Select(h => h.Id));
        var live = hits[0];
        Assert.Equal((YouTubeLive.Live, "Lofi Girl", 12_000L), (live.Live, live.Channel, live.Views!.Value));
        Assert.Null(live.Duration);
        Assert.Null(live.Published);
        var mix = hits[1];
        Assert.Equal(("Lofi Girl 24/7", 59_000_000L), (mix.Channel, mix.Views!.Value));
        Assert.Equal(TimeSpan.FromSeconds((6 * 3600) + (10 * 60) + 58), mix.Duration);
        Assert.Equal(Now - TimeSpan.FromDays(4 * 365), mix.Published);
        Assert.True(mix.PublishedApprox);
        var both = hits[2];
        Assert.Equal(("Aesthetic Lofi and SpongeBoy Lofi", 138_000L, Now - TimeSpan.FromDays(4 * 30)), (both.Channel, both.Views!.Value, both.Published!.Value));
        Assert.Equal(YouTubeLive.None, both.Live);
    }

    [Fact]
    public void ParseResults_ChannelsAndPlaylists_EachShape()
    {
        var channels = YouTubePage.ParseResults(Fixture("results-channels.html"), YouTubeKind.Channel, Now)!;
        Assert.Equal(("UCSJ4gkVC6NrvII8umztf0Ow", "Lofi Girl", 15_800_000L, (long?)null), (channels[0].Id, channels[0].Title, channels[0].Subscribers!.Value, channels[0].Count));   // the handle in subscriberCountText
        Assert.Equal((3_400_000L, 1_234L), (channels[1].Subscribers!.Value, channels[1].Count!.Value));
        Assert.All(channels, c => Assert.Equal(YouTubeKind.Channel, c.Kind));

        var playlists = YouTubePage.ParseResults(Fixture("results-playlists.html"), YouTubeKind.Playlist, Now)!;
        Assert.Equal(["PLOzDu-MXXLliO9fBNZOQTBDddoA3FzZUo", "PLofht4PTcKYnaH8w5olJCI-wUVxuoMHqM"], playlists.Select(p => p.Id));   // the mix passed over
        Assert.Equal(("Lofi Girl", 4_749L), (playlists[0].Channel, playlists[0].Count!.Value));
        Assert.Equal(("Chillhop Essentials", "Chillhop Music", 120L), (playlists[1].Title, playlists[1].Channel, playlists[1].Count!.Value));

        // A video search over the playlists page finds none of them, and reads as changed: neither hits nor the empty notice.
        Assert.Null(YouTubePage.ParseResults(Fixture("results-playlists.html"), YouTubeKind.Video, Now));
    }

    [Fact]
    public void ParseResults_NoResults_IsEmpty_AChangedPageOrConsentPage_IsNull()
    {
        Assert.Empty(YouTubePage.ParseResults(Fixture("results-empty.html"), YouTubeKind.Video, Now)!);
        Assert.Null(YouTubePage.ParseResults(Fixture("results-changed.html"), YouTubeKind.Video, Now));
        Assert.Null(YouTubePage.ParseResults(Fixture("results-consent.html"), YouTubeKind.Video, Now));
    }

    [Fact]
    public void InitialJson_CutsOneValue_OrNone()
    {
        using var data = YouTubePage.InitialJson("<script>var ytInitialData = {\"a\":\"};\",\"b\":[1,{\"c\":\"{\"}]};var x = {};</script>", "ytInitialData");
        Assert.Equal("};", data!.RootElement.GetProperty("a").GetString());
        Assert.Null(YouTubePage.InitialJson("<script>var ytInitialData = {\"a\": </script>", "ytInitialData"));
        Assert.Null(YouTubePage.InitialJson("<html></html>", "ytInitialData"));
        using var window = YouTubePage.InitialJson("window[\"ytInitialData\"] = {\"ok\":true};", "ytInitialData");
        Assert.True(window!.RootElement.GetProperty("ok").GetBoolean());
    }

    [Theory]
    [InlineData("4y ago", 4 * 365 * 24)]
    [InlineData("3 years ago", 3 * 365 * 24)]
    [InlineData("2mo ago", 2 * 30 * 24)]
    [InlineData("1 month ago", 30 * 24)]
    [InlineData("2w ago", 14 * 24)]
    [InlineData("Streamed 2 weeks ago", 14 * 24)]
    [InlineData("6d ago", 6 * 24)]
    [InlineData("5 hours ago", 5)]
    [InlineData("5h ago", 5)]
    public void ParseAge_ReadsTheShortAndLongForms(string text, int hours) =>
        Assert.Equal(Now - TimeSpan.FromHours(hours), YouTubePage.ParseAge(text, Now));

    [Fact]
    public void ParseAge_ParseCountAndParseLength_RefuseWhatIsNoneOfThem()
    {
        Assert.Equal(Now - TimeSpan.FromMinutes(10), YouTubePage.ParseAge("10 minutes ago", Now));
        Assert.Null(YouTubePage.ParseAge("Premieres tomorrow", Now));
        Assert.Null(YouTubePage.ParseAge("", Now));
        Assert.Equal(12_000L, YouTubePage.ParseCount("12K views"));
        Assert.Equal(1_200_000_000L, YouTubePage.ParseCount("1.2B views"));
        Assert.Null(YouTubePage.ParseCount("@LofiGirl"));
        Assert.Equal(TimeSpan.FromSeconds(187), YouTubePage.ParseLength("3:07"));
        Assert.Null(YouTubePage.ParseLength("SHORTS"));
        Assert.Null(YouTubePage.ParseLength("3:x7"));
    }

    // ── The filters ──────────────────────────────────────────────────────────

    [Fact]
    public void PageCode_EachFilterAlone_AndTogether_AsThePagesOwnLinks()
    {
        var video = YouTubeSearchFilters.None;
        Assert.Equal("EgIQAQ==", YouTubeSearchFilters.PageCode(video, Now));   // the page's own Type › Videos
        Assert.Equal("EgIQAw==", YouTubeSearchFilters.PageCode(video with { Kind = YouTubeKind.Playlist }, Now));
        Assert.Equal("EgIQAg==", YouTubeSearchFilters.PageCode(video with { Kind = YouTubeKind.Channel }, Now));
        Assert.Equal("CAMSAhAB", YouTubeSearchFilters.PageCode(video with { Order = "views" }, Now));   // Prioritize › Popularity
        Assert.Equal("EgIQAQ==", YouTubeSearchFilters.PageCode(video with { Order = "date" }, Now));   // nothing the page sorts by
        Assert.Equal("EgQIAxAB", YouTubeSearchFilters.PageCode(video with { Since = YouTubeSearchFilters.ParseSince("week", Now) }, Now));
        Assert.Equal("EgQQARgE", YouTubeSearchFilters.PageCode(video with { Length = "short" }, Now));
        Assert.Equal("EgQQAUAB", YouTubeSearchFilters.PageCode(video with { Live = true }, Now));
        Assert.Equal("EgQQASgB", YouTubeSearchFilters.PageCode(video with { Captions = true }, Now));
        Assert.Equal("EgQIAhAD", YouTubeSearchFilters.PageCode(video with { Kind = YouTubeKind.Playlist, Since = YouTubeSearchFilters.ParseSince("today", Now) }, Now));
        Assert.Equal("CAMSCggEEAEYAigBQAE=", YouTubeSearchFilters.PageCode(video with { Order = "views", Since = Now - TimeSpan.FromDays(20), Length = "long", Captions = true, Live = true }, Now));
        Assert.Equal("EgIQAw==", YouTubeSearchFilters.PageCode(video with { Kind = YouTubeKind.Playlist, Length = "short" }, Now));   // video-only filters left off another kind
    }

    [Fact]
    public void DateBucket_TheSmallestThatCovers_NonePastAYear()
    {
        Assert.Equal((byte)2, YouTubeSearchFilters.DateBucket(Now - YouTubeSearchFilters.ParseSince("today", Now)!.Value));
        Assert.Equal((byte)3, YouTubeSearchFilters.DateBucket(TimeSpan.FromDays(7)));
        Assert.Equal((byte)4, YouTubeSearchFilters.DateBucket(TimeSpan.FromDays(14)));   // a date two weeks back: This month
        Assert.Equal((byte)5, YouTubeSearchFilters.DateBucket(TimeSpan.FromDays(365)));
        Assert.Null(YouTubeSearchFilters.DateBucket(TimeSpan.FromDays(730)));
    }

    [Fact]
    public void SearchUrl_CarriesTheCodeTheLanguageAndTheRegion()
    {
        Assert.Equal("https://www.youtube.com/results?search_query=lofi%20beats&sp=EgIQAQ%3D%3D&hl=en", YouTubePage.SearchUrl(" lofi beats ", YouTubeSearchFilters.None, Now).AbsoluteUri);
        Assert.Equal("https://www.youtube.com/results?search_query=lofi&sp=EgIQAQ%3D%3D&hl=en&gl=MX", YouTubePage.SearchUrl("lofi", YouTubeSearchFilters.None with { Language = "es", Region = "MX" }, Now).AbsoluteUri);   // always English (#10)
    }

    /// <summary>Review #16 (2026-12-08): safe search off isn't applied without a key, and the note says so; moderate needs no note.</summary>
    [Fact]
    public void Keyless_SafeSearchNone_IsNoted_AndSearchedModerate()
    {
        var (filters, note, refusal) = YouTubeSearchRouter.Keyless(YouTubeSearchFilters.None with { SafeSearch = "none" });
        Assert.Null(refusal);
        Assert.Equal("moderate", filters!.SafeSearch);
        Assert.Equal(YouTubeText.SafeSearchNotAppliedNote, note);
        Assert.Null(YouTubeSearchRouter.Keyless(YouTubeSearchFilters.None with { SafeSearch = "moderate" }).Note);
    }

    /// <summary>Review #28 (2026-12-08): a page past the cap isn't read, however well it would parse.</summary>
    [Fact]
    public async Task APageOverTheCap_ReadsAsPageChanged()
    {
        string padded = Fixture("results-videos.html") + new string(' ', YouTubePage.MaxPageBytes);
        var stub = new StubHttpMessageHandler().Map("https://www.youtube.com/results", HttpStatusCode.OK, padded, "text/html");

        var outcome = await Page(stub).SearchAsync("lofi", 5, YouTubeSearchFilters.None, Now, CancellationToken.None);

        Assert.Equal(YouTubeFailure.PageChanged, outcome.Failure);
    }

    [Fact]
    public void Keyless_ASavedOrderFallsBackWithANote_AnAskedOneAndStrictRefuse()
    {
        var saved = YouTubeSearchFilters.None with { Order = "date" };
        var (filters, note, refusal) = YouTubeSearchRouter.Keyless(saved);
        Assert.Equal(("relevance", YouTubeText.SavedOrderNote("date"), (string?)null), (filters!.Order, note, refusal));
        Assert.Equal("Sorted by relevance: sorting by date needs the YouTube API key.", note);

        Assert.Equal(YouTubeText.OrderNeedsKey("rating"), YouTubeSearchRouter.Keyless(saved with { Order = "rating", OrderAsked = true }).Refusal);
        Assert.Equal(YouTubeText.StrictNeedsKey, YouTubeSearchRouter.Keyless(YouTubeSearchFilters.None with { SafeSearch = "strict" }).Refusal);
        Assert.Equal("views", YouTubeSearchRouter.Keyless(saved with { Order = "views", OrderAsked = true }).Filters!.Order);
        Assert.Null(YouTubeSearchRouter.Keyless(YouTubeSearchFilters.None with { SafeSearch = "none" }).Refusal);

        // The tool's order is an asked-for one; the saved one isn't.
        var effective = new AppSettingsData { YouTubeSearchOrder = "date" };
        Assert.False(YouTubeSearchChoices.None.Resolve(effective, Now).Filters!.OrderAsked);
        Assert.True(new YouTubeSearchChoices(Order: "date").Resolve(effective, Now).Filters!.OrderAsked);

        // 2026-12-08, review fix #10: a set language is dropped and noted, after a saved order's note.
        var (spanish, both, _) = YouTubeSearchRouter.Keyless(saved with { Language = "es" });
        Assert.Equal("", spanish!.Language);
        Assert.Equal("Sorted by relevance: sorting by date needs the YouTube API key. Language es not applied: it needs the YouTube API key.", both);
        Assert.Equal(YouTubeText.LanguageNotAppliedNote("es"), YouTubeSearchRouter.Keyless(YouTubeSearchFilters.None with { Language = "es" }).Note);
        Assert.Null(YouTubeSearchRouter.Keyless(YouTubeSearchFilters.None).Note);
    }

    // ── The fetch and the router ─────────────────────────────────────────────

    [Fact]
    public async Task SearchAsync_SendsBrowserHeadersAndTheConsentCookie_AndDropsWhatIsOlderThanSince()
    {
        HttpRequestMessage? sent = null;
        string? cookie = null;
        var stub = new StubHttpMessageHandler().Map("https://www.youtube.com/results", (request, _) =>
        {
            sent = request;
            cookie = request.Headers.TryGetValues("Cookie", out var values) ? string.Join(";", values) : null;
            return Task.FromResult(StubHttpMessageHandler.Json(HttpStatusCode.OK, Fixture("results-videos.html"), "text/html"));
        });
        var since = Now - TimeSpan.FromDays(730);   // two years back: no page bucket, the drop alone

        var outcome = await Page(stub).SearchAsync("lofi", 20, YouTubeSearchFilters.None with { Since = since }, Now, CancellationToken.None);

        Assert.True(outcome.Ok);
        Assert.Equal(["jfKfPfyJRdk", "5qap5aO4i9A", "DWcJFNfaw9c"], outcome.Hits.Select(h => h.Id));   // the four-year-old one dropped; no age, kept
        Assert.Equal(YouTubePage.ConsentCookie, cookie);
        Assert.NotEmpty(sent!.Headers.UserAgent);
        Assert.DoesNotContain("X-Goog-Api-Key", sent.Headers.Select(h => h.Key));
        Assert.Contains("sp=EgIQAQ%3D%3D", sent.RequestUri!.Query, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("results-changed.html")]
    [InlineData("results-consent.html")]
    public async Task SearchAsync_APageThatDidntRead_IsPageChanged_InItsSentence(string fixture)
    {
        var stub = new StubHttpMessageHandler().Map("https://www.youtube.com/results", HttpStatusCode.OK, Fixture(fixture), "text/html");

        var outcome = await Page(stub).SearchAsync("lofi", 5, YouTubeSearchFilters.None, Now, CancellationToken.None);

        Assert.Equal(YouTubeFailure.PageChanged, outcome.Failure);
        Assert.Equal("Error: YouTube's page didn't read as expected; a YouTube API key makes search dependable.", YouTubeText.Failure(outcome.Failure, outcome.Detail));
    }

    private static YouTubeSearchRouter Router(StubHttpMessageHandler stub) =>
        new(new YouTubeDataApi(new HttpClient(stub)), Page(stub), new ManualTimeProvider { UtcNow = Now });

    [Fact]
    public async Task Router_NoKey_ReadsThePage_AndAsksNoApi()
    {
        var stub = new StubHttpMessageHandler().Map("https://www.youtube.com/results", HttpStatusCode.OK, Fixture("results-videos.html"), "text/html");

        var outcome = await Router(stub).SearchAsync("lofi", 5, YouTubeSearchFilters.None, "", CancellationToken.None);

        Assert.True(outcome.Ok);
        Assert.Equal("", outcome.Note);
        Assert.Equal(4, outcome.Hits.Count);
        Assert.DoesNotContain(stub.Requests, r => r.Uri.Host == "www.googleapis.com");
    }

    [Theory]
    [InlineData("error-quota.json", HttpStatusCode.Forbidden, "The YouTube key was refused (quota used up); this search read YouTube's page.")]
    [InlineData("error-key.json", HttpStatusCode.BadRequest, "The YouTube key was refused (not valid or expired); this search read YouTube's page.")]
    public async Task Router_ARefusedKey_ReadsThePage_WithTheNoteLeading(string fixture, HttpStatusCode status, string note)
    {
        var stub = new StubHttpMessageHandler()
            .Map("https://www.googleapis.com/youtube/v3/search", status, Fixture(fixture))
            .Map("https://www.youtube.com/results", HttpStatusCode.OK, Fixture("results-videos.html"), "text/html");

        var outcome = await Router(stub).SearchAsync("lofi", 5, YouTubeSearchFilters.None, Key, CancellationToken.None);

        Assert.True(outcome.Ok);
        Assert.Equal(note, outcome.Note);
        Assert.StartsWith(note + "\nYouTube: 4 videos for \"lofi\":", YouTubeText.WithNote(outcome.Note, YouTubeText.Results("lofi", outcome.Hits)), StringComparison.Ordinal);
        Assert.Contains("~2022", YouTubeText.Results("lofi", outcome.Hits), StringComparison.Ordinal);   // the approximate year
    }

    [Fact]
    public async Task Router_ATimeout_IsReportedAsBefore_WithNoFallback()
    {
        var stub = new StubHttpMessageHandler()
            .Map("https://www.googleapis.com/youtube/v3/search", (_, _) => throw new TaskCanceledException("slow"))
            .Map("https://www.youtube.com/results", HttpStatusCode.OK, Fixture("results-videos.html"), "text/html");

        var outcome = await Router(stub).SearchAsync("lofi", 5, YouTubeSearchFilters.None, Key, CancellationToken.None);

        Assert.Equal(YouTubeFailure.Timeout, outcome.Failure);
        Assert.DoesNotContain(stub.Requests, r => r.Uri.Host == "www.youtube.com");
    }

    [Fact]
    public async Task Router_NoKey_AnAskedDateOrderRefuses_ASavedOneSortsByRelevanceWithTheNote()
    {
        var stub = new StubHttpMessageHandler().Map("https://www.youtube.com/results", HttpStatusCode.OK, Fixture("results-videos.html"), "text/html");

        var asked = await Router(stub).SearchAsync("lofi", 5, YouTubeSearchFilters.None with { Order = "date", OrderAsked = true }, "", CancellationToken.None);
        Assert.Equal(YouTubeFailure.KeyOnly, asked.Failure);
        Assert.Equal("Error: sorting by date needs the YouTube API key; leave the order out, or use relevance or views.", YouTubeText.Failure(asked.Failure, asked.Detail));
        Assert.Empty(stub.Requests);

        var saved = await Router(stub).SearchAsync("lofi", 5, YouTubeSearchFilters.None with { Order = "date" }, "", CancellationToken.None);
        Assert.True(saved.Ok);
        Assert.Equal(YouTubeText.SavedOrderNote("date"), saved.Note);
    }

    // ── The tools ────────────────────────────────────────────────────────────

    [Fact]
    public void WithoutAKey_TheSearchIsOffered_ThePlaylistListingIsnt()
    {
        var stub = new StubHttpMessageHandler();
        var effective = new AppSettingsData { YouTubeTools = true };
        var tools = ChatScreen.YouTubeTools(Router(stub), player: null, () => effective);

        var offered = ChatScreen.YouTubeToolsFor(tools, effective);

        Assert.Contains(offered, t => t.Name == YouTubeSearchTool.ToolName);
        Assert.DoesNotContain(offered, t => t.Name == YouTubePlaylistTool.ToolName);
        Assert.True(ChatScreen.YouTubeOffered(effective, tools));
    }

    [Fact]
    public async Task TheTool_WithoutAKey_ListsThePagesVideos()
    {
        var stub = new StubHttpMessageHandler().Map("https://www.youtube.com/results", HttpStatusCode.OK, Fixture("results-videos.html"), "text/html");
        var effective = new AppSettingsData { YouTubeTools = true };
        var tool = new YouTubeSearchTool(Router(stub), () => effective, new ManualTimeProvider { UtcNow = Now });

        string answer = (string)(await tool.InvokeAsync(new Microsoft.Extensions.AI.AIFunctionArguments(new Dictionary<string, object?> { ["query"] = "lofi" })))!;

        Assert.Contains("YouTube: 4 videos for \"lofi\":", answer, StringComparison.Ordinal);
        Assert.Contains("id zW5wpJY1rgQ", answer, StringComparison.Ordinal);
    }

    [LiveWebFact]
    public async Task Live_AKeylessSearch_ReadsAtLeastOneVideo()
    {
        // Decompressing, as the web tools' client does: the browser headers ask for gzip and br.
        using var http = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All });
        var page = new YouTubePage(http, () => BrowserIdentity.Fallback);

        var said = new System.Collections.Concurrent.ConcurrentQueue<string>();
        void Heard(NeonSidekick.Diagnostics.DiagnosticEvent e) => said.Enqueue(e.Message);
        NeonSidekick.Diagnostics.DiagnosticLog.Emitted += Heard;
        YouTubeSearchOutcome outcome;
        try
        {
            outcome = await page.SearchAsync("lofi hip hop", 10, YouTubeSearchFilters.None, DateTimeOffset.UtcNow, CancellationToken.None);
        }
        finally
        {
            NeonSidekick.Diagnostics.DiagnosticLog.Emitted -= Heard;
        }

        Assert.True(outcome.Ok, outcome.Failure + " " + outcome.Detail + " | " + string.Join(" | ", said));   // the log line says what the page held
        Assert.Contains(outcome.Hits, h => h.Kind == YouTubeKind.Video && h.Title.Length > 0);
    }
}

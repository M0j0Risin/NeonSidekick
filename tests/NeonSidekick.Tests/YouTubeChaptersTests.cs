using System.Net;
using Microsoft.Extensions.AI;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.Web;
using NeonSidekick.YouTube;

namespace NeonSidekick.Tests;

/// <summary>
/// YouTube chapters (2026-12-07, feature idea #52): the description rule, the watch page's markers before its description, the key's
/// <c>videos.list</c> fallback, the book's cache, and the chapter lines in <c>youtube_status</c> and <c>youtube_control chapter</c>.
/// </summary>
public class YouTubeChaptersTests
{
    private const string Bunny = "aqz-KE-bpKQ";
    private readonly FakeVideoPlayer _player = new();
    private readonly ManualTimeProvider _time = new();

    private static readonly IReadOnlyList<YouTubeChapter> Four =
    [
        new(1, 0, "Intro"),
        new(2, 70, "Setup"),
        new(3, 250, "Setup the lights"),
        new(4, 480, "Wrap up"),
    ];

    private static async Task<string> Call(AIFunction tool, params (string Name, object? Value)[] pairs) =>
        (string)(await tool.InvokeAsync(new AIFunctionArguments(pairs.ToDictionary(p => p.Name, p => p.Value))))!;

    private static string WatchPage(string? data, string? player) =>
        "<html><script>" + (data is null ? "" : "var ytInitialData = " + data + ";") + "</script><script>"
        + (player is null ? "" : "var ytInitialPlayerResponse = " + player + ";") + "</script></html>";

    private static string Markers(string key, params (double Ms, string Title)[] chapters) =>
        "{\"playerOverlays\":{\"playerOverlayRenderer\":{\"decoratedPlayerBarRenderer\":{\"decoratedPlayerBarRenderer\":{\"playerBar\":{\"multiMarkersPlayerBarRenderer\":{\"markersMap\":[{\"key\":\""
        + key + "\",\"value\":{\"chapters\":[" + string.Join(',', chapters.Select(c => "{\"chapterRenderer\":{\"title\":{\"simpleText\":\"" + c.Title + "\"},\"timeRangeStartMillis\":"
        + c.Ms.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}}")) + "]}}]}}}}}}}";

    private static string Description(string text) =>
        "{\"videoDetails\":{\"videoId\":\"" + Bunny + "\",\"shortDescription\":" + "\"" + System.Text.Json.JsonEncodedText.Encode(text).ToString() + "\"" + "}}";

    // ── The description rule ─────────────────────────────────────────────────

    [Fact]
    public void ParseDescription_KeepsAGoodList_TimesAtEitherEnd_AndHours()
    {
        var kept = YouTubeChapters.ParseDescription("My video!\n\n0:00 Intro\n01:10 - Setup\n⌨️ (4:10) Setup the lights\nWrap up – 8:00\nthanks for watching");
        Assert.Equal(Four, kept);

        var hours = YouTubeChapters.ParseDescription("0:00 Start\n45:00 Middle\n1:02:03 | Late");
        Assert.Equal([0, 2700, 3723], hours.Select(c => c.Start));
        Assert.Equal("Late", hours[2].Title);
    }

    [Fact]
    public void ParseDescription_RefusesByYouTubesRule()
    {
        Assert.Empty(YouTubeChapters.ParseDescription("0:05 Intro\n1:00 Setup\n2:00 End"));   // the first not at 0:00
        Assert.Empty(YouTubeChapters.ParseDescription("0:00 Intro\n1:00 End"));                // two
        Assert.Empty(YouTubeChapters.ParseDescription("0:00 Intro\n0:05 Quick\n2:00 End"));    // a 5 s chapter
        Assert.Empty(YouTubeChapters.ParseDescription("0:00 Intro\n3:00 Later\n2:00 Earlier")); // out of order
        Assert.Empty(YouTubeChapters.ParseDescription(null));
    }

    // ── The watch page ───────────────────────────────────────────────────────

    [Fact]
    public void ParseWatchPage_TheCreatorsMarkersFirst_ThenYouTubesOwn_ThenTheDescription()
    {
        string creator = Markers("DESCRIPTION_CHAPTERS", (0, "Intro"), (70_000, "Setup"), (250_000, "Setup the lights"), (480_000, "Wrap up"));
        Assert.Equal(Four, YouTubeChapters.ParseWatchPage(WatchPage(creator, Description("0:00 Other\n1:00 Words\n2:00 Here"))));

        var auto = YouTubeChapters.ParseWatchPage(WatchPage(Markers("AUTO_CHAPTERS", (0, "Opening"), (95_500, "The demo")), null))!;
        Assert.Equal([(1, 0.0, "Opening"), (2, 95.5, "The demo")], auto.Select(c => (c.Number, c.Start, c.Title)));

        var described = YouTubeChapters.ParseWatchPage(WatchPage("{\"contents\":{}}", Description("0:00 Intro\n1:10 Setup\n4:10 Setup the lights\n8:00 Wrap up")))!;
        Assert.Equal(Four, described);

        Assert.Empty(YouTubeChapters.ParseWatchPage(WatchPage("{}", Description("no times here")))!);
        Assert.Null(YouTubeChapters.ParseWatchPage("<html>a consent page</html>"));
    }

    [Fact]
    public void ParseSnippetDescription_ReadsTheFirstItem_OrNone()
    {
        Assert.Equal("0:00 Intro", YouTubeDataApi.ParseSnippetDescription("{\"items\":[{\"id\":\"x\",\"snippet\":{\"title\":\"t\",\"description\":\"0:00 Intro\"}}]}"));
        Assert.Null(YouTubeDataApi.ParseSnippetDescription("{\"items\":[]}"));
        Assert.Null(YouTubeDataApi.ParseSnippetDescription("{\"items\":[{\"id\":\"x\"}]}"));
    }

    // ── The book ─────────────────────────────────────────────────────────────

    private static YouTubePage Page(StubHttpMessageHandler stub) => new(new HttpClient(stub), () => BrowserIdentity.Fallback);

    [Fact]
    public async Task TheBook_ReadsOnce_ForTwoCalls_AndKeepsTheList()
    {
        int reads = 0;
        var stub = new StubHttpMessageHandler().Map("https://www.youtube.com/watch", (_, _) =>
        {
            Interlocked.Increment(ref reads);
            return Task.FromResult(StubHttpMessageHandler.Json(HttpStatusCode.OK, WatchPage(Markers("AUTO_CHAPTERS", (0, "A"), (20_000, "B"), (40_000, "C")), null), "text/html"));
        });
        var book = new YouTubeChapterBook(Page(stub), () => null, null, _time);

        var both = await Task.WhenAll(book.ReadAsync(Bunny, CancellationToken.None), book.ReadAsync(Bunny, CancellationToken.None));
        _time.Advance(TimeSpan.FromHours(2));
        var later = await book.ReadAsync(Bunny, CancellationToken.None);

        Assert.Equal(1, reads);
        Assert.All(both.Append(later), r => Assert.Equal(["A", "B", "C"], r.Chapters.Select(c => c.Title)));
        Assert.Equal(3, book.Cached(Bunny)!.Chapters.Count);
        Assert.Contains("hl=en", stub.Requests[0].Uri.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheBook_APageFailure_FallsBackToTheKeysDescription_OrIsUnread_AndIsReadAgainAfterTenMinutes()
    {
        var stub = new StubHttpMessageHandler().Map("https://www.youtube.com/watch", HttpStatusCode.ServiceUnavailable, "down", "text/html");
        string? key = null;
        var asked = new List<(string Id, string Key)>();
        var book = new YouTubeChapterBook(Page(stub), () => key, (id, k, _) =>
        {
            asked.Add((id, k));
            return Task.FromResult<string?>("0:00 Intro\n1:10 Setup\n4:10 Setup the lights\n8:00 Wrap up");
        }, _time);

        var unread = await book.ReadAsync(Bunny, CancellationToken.None);
        Assert.False(unread.Read);
        Assert.Empty(asked);   // no key, no fallback

        key = "AIza-k";
        Assert.False((await book.ReadAsync(Bunny, CancellationToken.None)).Read);   // remembered for ten minutes
        _time.Advance(YouTubeChapterBook.RetryAfter);
        var fallback = await book.ReadAsync(Bunny, CancellationToken.None);

        Assert.True(fallback.Read);
        Assert.Equal(Four, fallback.Chapters);
        Assert.Equal([(Bunny, "AIza-k")], asked);
        Assert.Equal(2, stub.Requests.Count);
    }

    // ── The answers ──────────────────────────────────────────────────────────

    [Fact]
    public void TheLines_TheChapterPlaying_ItsSpan_AndACapOfThirty()
    {
        Assert.Equal("chapter 2/4 · Setup (1:10–4:10)", YouTubeText.ChapterNow(Four, 100, 635));
        Assert.Equal("chapter 4/4 · ⟪Wrap up⟫ (8:00–10:35)", YouTubeText.ChapterNow(Four, 500, 635, fenced: true));
        Assert.Equal("", YouTubeText.ChapterNow([new(1, 5, "Late start"), new(2, 20, "B"), new(3, 40, "C")], 1, 60));

        var many = Enumerable.Range(1, 34).Select(i => new YouTubeChapter(i, (i - 1) * 20, "Part " + i)).ToList();
        var lines = YouTubeText.ChapterLines(many, 45);
        Assert.Equal(31, lines.Count);
        Assert.Equal("▸ 3. 0:40 Part 3", lines[2]);
        Assert.Equal("+4 more", lines[^1]);

        Assert.Equal(YouTubeText.ChaptersUnread, YouTubeText.ChapterStatus(YouTubeChapterRead.Unread, 0, 635));
        Assert.Equal("", YouTubeText.ChapterStatus(new YouTubeChapterRead([], true), 0, 635));
        Assert.StartsWith("chapter 1/4 · Intro (0:00–1:10)\nchapters:\n1. 0:00 Intro\n", YouTubeText.ChapterStatus(new YouTubeChapterRead(Four, true), 3, 635), StringComparison.Ordinal);
    }

    [Fact]
    public void Find_ANumber_ThenExact_ThenAPrefix_ThenWithin()
    {
        Assert.Equal(3, YouTubeChapters.Find(Four, "3").Chapter!.Number);
        Assert.Null(YouTubeChapters.Find(Four, "9").Chapter);
        Assert.Equal(2, YouTubeChapters.Find(Four, "setup").Chapter!.Number);           // exact beats the prefix "Setup the lights"
        Assert.Equal(4, YouTubeChapters.Find(Four, "wrap").Chapter!.Number);            // a prefix
        Assert.Equal(3, YouTubeChapters.Find(Four, "lights").Chapter!.Number);          // within
        Assert.Equal([2, 3], YouTubeChapters.Find(Four, "set").Several.Select(c => c.Number));   // two prefixes: say which
        Assert.Equal((null, 0), (YouTubeChapters.Find(Four, "nothing").Chapter, YouTubeChapters.Find(Four, "nothing").Several.Count));
    }

    private Func<string, CancellationToken, Task<YouTubeChapterRead>> Reads(YouTubeChapterRead read) => (_, _) => Task.FromResult(read);

    [Fact]
    public async Task Status_AddsTheChapterPlaying_AndTheList_OrNotReadYet()
    {
        await Call(new YouTubePlayTool(_player, () => new Settings.AppSettingsData { YouTubeTools = true }, _time), ("video", Bunny));
        _player.Report(_player.Snapshot! with { Position = 300 });

        string withChapters = await Call(new YouTubeStatusTool(_player, chapters: Reads(new YouTubeChapterRead(Four, true))));
        Assert.Contains("chapter 3/4 · ⟪Setup the lights⟫ (4:10–8:00)\nchapters:\n1. 0:00 ⟪Intro⟫\n", withChapters, StringComparison.Ordinal);

        Assert.Contains(YouTubeText.ChaptersUnread, await Call(new YouTubeStatusTool(_player, chapters: Reads(YouTubeChapterRead.Unread))), StringComparison.Ordinal);
        Assert.DoesNotContain("chapter", await Call(new YouTubeStatusTool(_player, chapters: Reads(new YouTubeChapterRead([], true)))), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Control_Chapter_ByNumberOrName_SeeksToItsStart_OrRefuses()
    {
        await Call(new YouTubePlayTool(_player, () => new Settings.AppSettingsData { YouTubeTools = true }, _time), ("video", Bunny));
        var control = new YouTubeControlTool(_player, _time, chapters: Reads(new YouTubeChapterRead(Four, true)));

        string byNumber = await Call(control, ("action", "chapter"), ("value", "2"));
        Assert.Equal(70, _player.Commands[^1].Value);
        Assert.Contains("chapter 2/4 · ⟪Setup⟫", byNumber, StringComparison.Ordinal);

        await Call(control, ("action", "chapter"), ("value", "lights"));
        Assert.Equal(250, _player.Commands[^1].Value);

        int sent = _player.Commands.Count;
        Assert.StartsWith("Error: \"set\" matches several chapters: 2. ⟪Setup⟫, 3. ⟪Setup the lights⟫", await Call(control, ("action", "chapter"), ("value", "set")), StringComparison.Ordinal);
        Assert.StartsWith("Error: no chapter is \"9\". The chapters: 1. ⟪Intro⟫", await Call(control, ("action", "chapter"), ("value", "9")), StringComparison.Ordinal);
        Assert.Equal(YouTubeText.NoChapters, await Call(new YouTubeControlTool(_player, _time, chapters: Reads(new YouTubeChapterRead([], true))), ("action", "chapter"), ("value", "1")));
        Assert.Equal(YouTubeText.ChaptersNotRead, await Call(new YouTubeControlTool(_player, _time, chapters: Reads(YouTubeChapterRead.Unread)), ("action", "chapter"), ("value", "1")));
        Assert.Equal(YouTubeText.NoChaptersHere, await Call(new YouTubeControlTool(_player, _time), ("action", "chapter"), ("value", "1")));
        Assert.Equal(sent, _player.Commands.Count);   // no refusal sent a seek
    }

    // ── Live ─────────────────────────────────────────────────────────────────

    /// <summary>A long video with the creator's chapters (freeCodeCamp's Python course), read without a key.</summary>
    [LiveWebFact]
    public async Task Live_AChapteredVideo_ReadsItsChapters_WithoutAKey()
    {
        using var http = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All });
        var book = new YouTubeChapterBook(new YouTubePage(http, () => BrowserIdentity.Fallback), () => null);

        var read = await book.ReadAsync("rfscVS0vtbw", CancellationToken.None);

        Assert.True(read.Read);
        Assert.True(read.Chapters.Count >= YouTubeChapters.MinChapters, read.Chapters.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(0, read.Chapters[0].Start);
    }
}

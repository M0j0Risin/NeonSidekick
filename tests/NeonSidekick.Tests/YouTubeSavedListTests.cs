using System.Net;
using System.Text.Json;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.Viewer;
using NeonSidekick.Web;
using NeonSidekick.YouTube;

namespace NeonSidekick.Tests;

/// <summary>
/// The saved list's four gaps (2027-01-01, the user's ask) under the pane: where a row stands in words, the count line, marking a row watched or
/// rewinding it, and the lengths looked up with a key or from the watch page.
/// </summary>
public sealed class YouTubeSavedListTests : IDisposable
{
    private const string Bunny = "aqz-KE-bpKQ";
    private const string Zoo = "jNQXAC9IVRw";
    private const string Live = "jfKfPfyJRdk";
    private const string List = "PLabcdefghijklmnopq";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
    private readonly ManualTimeProvider _time = new();

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private YouTubeLibrary Library() => new(_dir, _time);

    private static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "youtube", name));

    private static YouTubeSaved Video(double position = 0, double duration = 0, bool watched = false, bool played = false) =>
        new() { Id = Zoo, Title = "Me at the zoo", Position = position, Duration = duration, Watched = watched, LastPlayed = played ? DateTimeOffset.UnixEpoch : null };

    private static YouTubeSaved Playlist(int entry = 0, double position = 0, int count = 24, bool watched = false, bool played = false) =>
        new() { Id = List, Playlist = true, Title = "The list", Entry = entry, Position = position, Duration = 720, Count = count, Watched = watched, LastPlayed = played ? DateTimeOffset.UnixEpoch : null };

    // ── The words ─────────────────────────────────────────────────────────────

    [Fact]
    public void Place_SaysOneThing_WithTheLengthOnceKnown_AndOnlyADoneRowIsDim()
    {
        foreach (var (row, place, dim) in new[]
        {
            (Video(), "not played", false),
            (Video(duration: 870), "not played · 14:30", false),
            (Video(273, 870, played: true), "at 4:33 of 14:30", false),
            (Video(273, played: true), "at 4:33", false),
            (Video(played: true), "from the start", false),
            (Video(duration: 870, played: true), "from the start · 14:30", false),
            (Video(watched: true, played: true), "watched", true),
            (Video(duration: 870, watched: true), "watched · 14:30", true),
            (Video(273, 870, watched: true, played: true), "watching again · at 4:33 of 14:30", false),
            (Playlist(), "not played · 24 videos", false),
            (Playlist(count: 0), "not played", false),
            (Playlist(played: true), "entry 1 of 24", false),
            (Playlist(13, 26, 53, played: true), "entry 14 of 53 · at 0:26 of 12:00", false),
            (Playlist(watched: true), "watched · 24 videos", true),
            (Playlist(2, 190, watched: true, played: true), "watching again · entry 3 of 24 · at 3:10 of 12:00", false),
        })
        {
            Assert.Equal((place, dim), (YouTubeText.Place(row), YouTubeText.Done(row)));
            Assert.Equal((place, place.StartsWith("not played", StringComparison.Ordinal)), (place, YouTubeText.NotPlayed(row)));
            Assert.Equal((place, dim), (place, App.YouTubeSavedMenu.RowMarkup(row, (20, 0)) == Theme.DimMarkup(YouTubeText.SavedPaneRow(row, 20, 0))));
        }
    }

    [Fact]
    public void TheCountLine_LeavesOutAPartThatIsZero_AndPrintedItNamesTheList()
    {
        Assert.Equal("1 video", YouTubeText.SavedCaption([Video(273, 870, played: true)]));
        Assert.Equal("1 video · 1 playlist · 1 not played", YouTubeText.SavedCaption([Video(), Playlist(3, played: true)]));
        Assert.Equal("2 playlists · 2 not played", YouTubeText.SavedCaption([Playlist(), Playlist()]));
        Assert.Equal("📺 Saved videos: 2 videos · 1 not played", YouTubeText.SavedCaptionPrinted([Video(), Video(watched: true)]));
    }

    [Fact]
    public void TheTitleRowsMarks_AreOneCellWide()
    {
        foreach (string label in new[] { YouTubeText.WatchedButton, YouTubeText.RewindButton, YouTubeText.AddButton })
        {
            Assert.Equal((label, label.Length), (label, TextCells.Width(label)));
        }
    }

    [Theory]
    [InlineData("https://example.com/watch", true)]
    [InlineData("www.example.com", true)]
    [InlineData("youtube.com", true)]
    [InlineData("vimeo.com/12345", true)]
    [InlineData("documentary", false)]
    [InlineData("lofi beats", false)]
    [InlineData("AC/DC", false)]
    [InlineData("vol.2 www.example.com/x", false)]
    [InlineData("", false)]
    public void ReadsAsLink_OneWordWithAHost(string text, bool link) => Assert.Equal(link, YouTubeIds.ReadsAsLink(text));

    // ── The marks ─────────────────────────────────────────────────────────────

    [Fact]
    public void Watched_GoesToTheStart_Unwatched_KeepsThePlace_AndRewindKeepsWatched()
    {
        var library = Library();
        library.Add(Zoo, "Me at the zoo", "jawed", 870, 273);

        Assert.Equal("Marked \"Me at the zoo\" watched; it was at 4:33.", Mark(YouTubeMark.Watched));
        Assert.Equal((true, 0.0), (Row().Watched, Row().Position));
        Assert.Equal("\"Me at the zoo\" is at its start already.", Mark(YouTubeMark.Start));
        library.Update(Zoo, v => v with { Position = 962 });
        Assert.Equal("Rewound \"Me at the zoo\"; it was at 16:02.", Mark(YouTubeMark.Start));
        Assert.Equal((true, 0.0, 870.0), (Row().Watched, Row().Position, Row().Duration));
        library.Update(Zoo, v => v with { Position = 30 });
        Assert.Equal("Marked \"Me at the zoo\" not watched.", Mark(YouTubeMark.Unwatched));
        Assert.Equal((false, 30.0), (Row().Watched, Row().Position));

        YouTubeSaved Row() => library.Find(Zoo)!;
        string Mark(YouTubeMark mark) => YouTubeMarks.Apply(library, null, Row(), mark);
    }

    [Fact]
    public void APlaylistRewound_StartsAtItsFirstEntry_ItsEntrysVideoAndLengthCleared()
    {
        var library = Library();
        library.AddPlaylist(List, "The list", "Its channel", 53, 13, Bunny, 26, 149);

        Assert.Equal("Rewound the playlist \"The list\"; it was at entry 14, 0:26.", YouTubeMarks.Apply(library, null, library.Find(List)!, YouTubeMark.Start));

        var row = library.Find(List)!;
        Assert.Equal((0, null, 0.0, 0.0, 53), (row.Entry, row.EntryVideo, row.Position, row.Duration, row.Count));
        Assert.Equal((0, null, 0.0), YouTubeLibrary.ResumePlaylist(row));
        Assert.Equal("Marked the playlist \"The list\" watched.", YouTubeMarks.Apply(library, null, row, YouTubeMark.Watched));
        Assert.Equal("watched · 53 videos", YouTubeText.Place(library.Find(List)!));
    }

    [Fact]
    public void TheRowThePlayerSaves_IsRefused_AndNoOther()
    {
        var library = Library();
        library.Add(Zoo, "Me at the zoo", position: 30);
        library.AddPlaylist(List, "The list", count: 3, entry: 1);
        var video = library.Find(Zoo)!;
        var list = library.Find(List)!;
        var alone = new VideoSnapshot(VideoState.Playing, Zoo);
        var inList = new VideoSnapshot(VideoState.Paused, Zoo, PlaylistId: List, PlaylistEntry: 1);

        Assert.Equal(YouTubeText.MarkWhilePlaying(video), YouTubeMarks.Apply(library, alone, video, YouTubeMark.Start));
        Assert.Equal(YouTubeText.MarkWhilePlaying(list), YouTubeMarks.Apply(library, inList, list, YouTubeMark.Watched));
        Assert.Equal((30.0, 1), (library.Find(Zoo)!.Position, library.Find(List)!.Entry));
        Assert.StartsWith("Error: ", YouTubeText.MarkWhilePlaying(video), StringComparison.Ordinal);

        Assert.StartsWith("Rewound", YouTubeMarks.Apply(library, inList, video, YouTubeMark.Start), StringComparison.Ordinal);   // in a list: the video's own row isn't written
        Assert.StartsWith("Rewound", YouTubeMarks.Apply(library, alone, list, YouTubeMark.Start), StringComparison.Ordinal);
        Assert.False(YouTubeResume.Keeps(new VideoSnapshot(VideoState.Failed, Zoo), video));
        Assert.False(YouTubeResume.Keeps(null, video));
    }

    [Theory]
    [InlineData("watched", YouTubeMark.Watched)]
    [InlineData("unwatched", YouTubeMark.Unwatched)]
    [InlineData("start", YouTubeMark.Start)]
    [InlineData("seen", null)]
    [InlineData(null, null)]
    public void AMarksWord_AsThePageSendsIt(string? word, YouTubeMark? mark) => Assert.Equal(mark, YouTubeMarks.Parse(word));

    // ── The lengths ───────────────────────────────────────────────────────────

    private static YouTubeSearchRouter Router(StubHttpMessageHandler stub) => YouTubeSearchRouter.Over(new HttpClient(stub), () => BrowserIdentity.Fallback);

    [Fact]
    public async Task Lengths_WithAKey_AreOneCall_AndALiveOrMissingVideoIsStamped()
    {
        var library = Library();
        foreach (string id in new[] { Bunny, Zoo, Live, "xxxxxxxxxxx" })
        {
            library.Add(id);
        }

        var stub = new StubHttpMessageHandler().Map("https://www.googleapis.com/youtube/v3/videos", HttpStatusCode.OK, Fixture("videos.json"));
        await YouTubeTitles.FillLengthsAsync(library, Router(stub), Due(library), "AIza-test", CancellationToken.None);

        Assert.Single(stub.Requests);
        Assert.Equal([635, 19, 0, 0], library.List().Select(v => v.Duration));
        Assert.Empty(Due(library));                                   // the two with none: not asked again yet
        _time.Advance(YouTubeTitles.RetryAfter);
        Assert.Equal([Live, "xxxxxxxxxxx"], Due(library));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("AIza-refused")]   // its call fails: the pages answer
    public async Task Lengths_WithoutAWorkingKey_ComeFromTheWatchPages(string? key)
    {
        var library = Library();
        library.Add(Zoo);
        library.Add(Live);
        library.AddPlaylist(List);
        var stub = new StubHttpMessageHandler()
            .Map("https://www.googleapis.com/youtube/v3/videos", HttpStatusCode.Forbidden, Fixture("error-quota.json"))
            .Map("https://www.youtube.com/watch?v=" + Zoo, HttpStatusCode.OK, Fixture("watch.html"), "text/html")
            .Map("https://www.youtube.com/watch?v=" + Live, HttpStatusCode.OK, Fixture("watch.html").Replace("\"lengthSeconds\":\"19\"", "\"lengthSeconds\":\"0\"", StringComparison.Ordinal), "text/html");

        await YouTubeTitles.FillLengthsAsync(library, Router(stub), Due(library), key, CancellationToken.None);

        Assert.Equal([19, 0, 0], library.List().Select(v => v.Duration));
        Assert.Empty(Due(library));
        Assert.Equal(key is null ? 2 : 3, stub.Requests.Count);       // never the playlist
    }

    [Fact]
    public async Task Lengths_ACancel_StampsNothing_AndASearchWithoutThemFindsNone()
    {
        var library = Library();
        library.Add(Zoo);
        using var stop = new CancellationTokenSource();
        var stub = new StubHttpMessageHandler().Map("https://www.youtube.com/watch", async (_, token) =>
        {
            await stop.CancelAsync();
            token.ThrowIfCancellationRequested();
            return StubHttpMessageHandler.Json(HttpStatusCode.OK, "");
        });

        await YouTubeTitles.FillLengthsAsync(library, Router(stub), Due(library), null, stop.Token);

        Assert.Equal([Zoo], Due(library));
    }

    [Fact]
    public void ThePagesLength_IsItsVideoDetails()
    {
        Assert.Equal(19, YouTubePage.ParseVideoLength(Fixture("watch.html")));   // a real watch page's script, cut down 2027-01-01
        Assert.Equal(0, YouTubePage.ParseVideoLength("<html>consent</html>"));
        Assert.Equal(0, YouTubePage.ParseVideoLength("<script>var ytInitialPlayerResponse = {\"videoDetails\":{\"lengthSeconds\":\"soon\"}};</script>"));
    }

    [Fact]
    public void ARowWithoutAStamp_IsWrittenAsBefore_AndACopyForgetsIt()
    {
        var library = Library();
        library.Add(Zoo);
        Assert.DoesNotContain("LengthTried", File.ReadAllText(library.FilePath), StringComparison.OrdinalIgnoreCase);

        library.SetLengths(new Dictionary<string, double> { [Zoo] = 0 });
        Assert.Contains("LengthTried", File.ReadAllText(library.FilePath), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(_time.GetUtcNow(), library.Find(Zoo)!.LengthTried);

        var other = new YouTubeLibrary(Path.Combine(_dir, "other"), _time);
        other.Import(library.List(), overwrite: false);
        Assert.Null(other.Find(Zoo)!.LengthTried);

        library.Update(Zoo, v => v with { Duration = 20 });           // the player told it meanwhile
        library.SetLengths(new Dictionary<string, double> { [Zoo] = 19 });
        Assert.Equal(20, library.Find(Zoo)!.Duration);
    }

    private static List<string> Due(YouTubeLibrary library) => library.List().Where(library.LengthDue).Select(v => v.Id).ToList();
}

using System.Text.Json;
using NeonSidekick.Viewer;
using NeonSidekick.WebUi;
using NeonSidekick.YouTube;

namespace NeonSidekick.Tests;

/// <summary>
/// The Video tab's chapters (2026-12-07, feature idea #52): after a YouTube load the page that plays it gets a <c>chapters</c> event once, the
/// others none; a file asks for none; a late answer for a video gone is dropped; a page that loads the video itself (Play here) and a
/// playlist's next entry are asked for by their reports.
/// </summary>
public partial class WebVideoPlayerTests
{
    private static readonly IReadOnlyList<YouTubeChapter> Three = [new(1, 0, "Intro"), new(2, 70, "Setup"), new(3, 250, "Wrap up")];

    private readonly List<string> _chapterAsks = [];

    private WebVideoPlayer ChapterPlayer(Func<string, Task<YouTubeChapterRead>>? answer = null)
    {
        var player = new WebVideoPlayer(_time, () => { _nudges++; return _nudged; }, _flashes.Add, (id, _) =>
        {
            lock (_chapterAsks)
            {
                _chapterAsks.Add(id);
            }

            return answer?.Invoke(id) ?? Task.FromResult(new YouTubeChapterRead(Three, true));
        });
        player.Changed += s => _seen.Add(s);
        return player;
    }

    private static List<WebVideoChapters> ChaptersIn(List<(string Name, string Json)> events) =>
        [.. events.Where(e => e.Name == "chapters").Select(e => JsonSerializer.Deserialize(e.Json, WebUiJsonContext.Default.WebVideoChapters)!)];

    [Fact]
    public void AYouTubeLoad_SendsItsChapters_ToThePageThatPlaysIt_Once_BehindTheLoad()
    {
        var player = ChapterPlayer();
        var a = Attach(player, Id('a'), Id('1'));
        var b = Attach(player, Id('b'), Id('2'), visible: false);
        a.Drain();
        b.Drain();

        player.Play(new VideoRequest(Bunny));
        player.Report(Id('a'), State(1, position: 10), null);
        player.Report(Id('a'), State(1, position: 11), null);

        var events = a.Drain();
        Assert.Equal(["load", "chapters"], events.Select(e => e.Name).Where(n => n is "load" or "chapters"));
        var sent = Assert.Single(ChaptersIn(events));
        Assert.Equal(Bunny, sent.VideoId);
        Assert.Equal([(1, 0.0, "Intro"), (2, 70.0, "Setup"), (3, 250.0, "Wrap up")], sent.Chapters.Select(c => (c.Number, c.Start, c.Title)));
        Assert.Empty(ChaptersIn(b.Drain()));
        Assert.Equal([Bunny], _chapterAsks);   // the reports named the video loaded: no second ask
    }

    [Fact]
    public void AVideoWithoutChapters_OrUnread_SendsNothing()
    {
        var player = ChapterPlayer(id => Task.FromResult(id == Bunny ? new YouTubeChapterRead([], true) : YouTubeChapterRead.Unread));
        var a = Attach(player, Id('a'), Id('1'));
        player.Play(new VideoRequest(Bunny));
        player.Play(new VideoRequest(Other));
        Assert.Empty(ChaptersIn(a.Drain()));
        Assert.Equal([Bunny, Other], _chapterAsks);
    }

    [Fact]
    public void AFileLoad_AsksForNone()
    {
        string folder = Path.Combine(Path.GetTempPath(), "neon-chapters-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string clip = Path.Combine(folder, "clip.mp4");
            File.WriteAllBytes(clip, [0, 1, 2, 3]);
            var player = ChapterPlayer();
            var a = Attach(player, Id('a'), Id('1'));
            player.Play(VideoRequest.File(clip));
            Assert.Empty(ChaptersIn(a.Drain()));
            Assert.Empty(_chapterAsks);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public async Task ALateAnswer_ForAVideoNoLongerLoaded_IsDropped()
    {
        var first = new TaskCompletionSource<YouTubeChapterRead>(TaskCreationOptions.RunContinuationsAsynchronously);
        var player = ChapterPlayer(id => id == Bunny ? first.Task : Task.FromResult(new YouTubeChapterRead(Three, true)));
        var a = Attach(player, Id('a'), Id('1'));
        player.Play(new VideoRequest(Bunny));
        player.Play(new VideoRequest(Other));
        Assert.Equal([Other], ChaptersIn(a.Drain()).Select(c => c.VideoId));

        first.SetResult(new YouTubeChapterRead(Three, true));
        await Task.Delay(50);   // the continuation runs on the pool
        Assert.Empty(ChaptersIn(a.Drain()));
    }

    [Fact]
    public void APageThatTakesTheVideo_GetsItsChapters_FromItsFirstReport()
    {
        var player = ChapterPlayer();
        var a = Attach(player, Id('a'), Id('1'));
        player.Play(new VideoRequest(Bunny));
        player.Report(Id('a'), State(1, position: 120), null);
        Attach(player, Id('b'), Id('2'));
        a.Drain();

        var b = Attach(player, Id('b'), Id('2'), claimId: Id('x'));   // Play here: the page resumes the video itself
        b.Drain();
        player.Report(Id('b'), "{\"ev\":\"resumed\"}", null);
        player.Report(Id('b'), State(1, position: 118), null);

        Assert.Equal([Bunny], ChaptersIn(b.Drain()).Select(c => c.VideoId));
        Assert.Empty(ChaptersIn(a.Drain()));
    }

    [Fact]
    public void APlaylistsNextEntry_IsAskedForByTheReportThatNamesIt()
    {
        var player = ChapterPlayer();
        var a = Attach(player, Id('a'), Id('1'));
        player.Play(VideoRequest.Playlist("PLOzDu-MXXLliO9fBNZOQTBDddoA3FzZUo"));
        player.Report(Id('a'), State(1, id: Bunny, position: 5), null);
        player.Report(Id('a'), State(1, id: Other, position: 1), null);

        Assert.Equal([Bunny, Other], ChaptersIn(a.Drain()).Select(c => c.VideoId));
        Assert.Equal([Bunny, Other], _chapterAsks);
    }
}

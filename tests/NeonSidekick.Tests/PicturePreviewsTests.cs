using NeonSidekick.Files;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace NeonSidekick.Tests;

/// <summary>
/// The pictures a list shows beside its cursor (2026-12-19): read only once the cursor rests, off the caller's thread, kept, and said once. The
/// reads run when the test runs them (<c>_work</c>), so each order is the test's.
/// </summary>
public sealed class PicturePreviewsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("neon-previews-").FullName;
    private readonly ManualTimeProvider _time = new();
    private readonly Queue<Action> _work = new();
    private readonly List<string> _reads = [];
    private readonly HashSet<string> _bad = [];
    private readonly PicturePreviews _previews;
    private int _ready;

    public PicturePreviewsTests()
    {
        _previews = new PicturePreviews(
            picture => Enumerable.Range(0, picture.Height / 2).Select(i => (IRenderable)new Text("line " + i)).ToList(),
            _time,
            (path, columns, rows) =>
            {
                _reads.Add(Path.GetFileName(path));
                return _bad.Contains(path) ? null : new ImageThumbnail(1, rows * 2, new Color[rows * 2]);
            },
            _work.Enqueue)
        { Ready = () => _ready++ };
    }

    public void Dispose()
    {
        _previews.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    private string File(string name, string text = "picture")
    {
        string path = Path.Combine(_dir, name);
        System.IO.File.WriteAllText(path, text);
        return path;
    }

    private void RunReads()
    {
        while (_work.TryDequeue(out var work))
        {
            work();
        }
    }

    private void RestAndRead()
    {
        _time.Advance(PicturePreviews.Rest);
        RunReads();
    }

    private PreviewState State(string path) => _previews.Get(path, 40, 10).State;

    [Fact]
    public void NothingIsRead_WhileTheCursorMoves_ThenOneOnceItRests()
    {
        var files = Enumerable.Range(0, 10).Select(i => File(i + ".png")).ToList();
        foreach (string file in files)
        {
            Assert.Equal(PreviewState.Reading, State(file));
            _time.Advance(PicturePreviews.Rest - TimeSpan.FromMilliseconds(1));
        }

        Assert.Empty(_work);
        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Empty(_reads);   // never on the caller's thread: handed to the runner
        RunReads();

        Assert.Equal(["9.png"], _reads);
        Assert.Equal(1, _ready);
        var shown = _previews.Get(files[^1], 40, 10);
        Assert.Equal((PreviewState.Picture, 10), (shown.State, shown.Lines.Count));
        Assert.InRange(shown.Width, 1, 40);   // the picture's own cells, what a click on it is held to (2026-12-20)
        Assert.Equal(0, PicturePreview.Reading.Width);
    }

    [Fact]
    public void ASecondVisit_IsFromMemory_AndDrawingItAgainStartsNothing()
    {
        string a = File("a.png"), b = File("b.png");
        State(a);
        RestAndRead();
        State(b);
        RestAndRead();

        Assert.Equal(PreviewState.Picture, State(a));   // at once
        RestAndRead();   // the file looked at again, unchanged: not read, nothing said
        for (int i = 0; i < 5; i++)
        {
            State(a);
            RestAndRead();
        }

        Assert.Equal(["a.png", "b.png"], _reads);
        Assert.Equal(2, _ready);
    }

    [Fact]
    public void TheOldestGoes_PastTheMostKept()
    {
        var files = Enumerable.Range(0, PicturePreviews.Kept + 1).Select(i => File(i + ".png")).ToList();
        foreach (string file in files)
        {
            State(file);
            RestAndRead();
        }

        Assert.Equal(PreviewState.Picture, State(files[1]));
        Assert.Equal(PreviewState.Reading, State(files[0]));
    }

    [Fact]
    public void AFileWrittenAgain_IsReadAgain_TheOldPictureStayingUntilThen()
    {
        string a = File("a.png"), b = File("b.png");
        State(a);
        RestAndRead();
        State(b);
        RestAndRead();
        File("a.png", "another picture");

        Assert.Equal(PreviewState.Picture, State(a));
        _time.Advance(PicturePreviews.Rest);
        Assert.Equal(PreviewState.Picture, State(a));
        RunReads();

        Assert.Equal(["a.png", "b.png", "a.png"], _reads);
        Assert.Equal(3, _ready);
    }

    [Fact]
    public void AStuckRead_DoesNotBlockTheNext_NorIsItStartedTwice()
    {
        string stuck = File("stuck.png"), next = File("next.png");
        State(stuck);
        _time.Advance(PicturePreviews.Rest);
        var held = _work.Dequeue();   // started, and not coming back

        State(next);
        RestAndRead();
        Assert.Equal(PreviewState.Picture, State(next));

        State(stuck);
        _time.Advance(PicturePreviews.Rest);
        Assert.Empty(_work);   // it is being read: the second place stays free
        held();
        RunReads();
        Assert.Equal(PreviewState.Picture, State(stuck));
        Assert.Equal(["next.png", "stuck.png"], _reads);
    }

    [Fact]
    public void AtMostTwoReads_AtOnce_AndTheWaitingOneFollows()
    {
        string a = File("a.png"), b = File("b.png"), c = File("c.png");
        foreach (string file in new[] { a, b, c })
        {
            State(file);
            _time.Advance(PicturePreviews.Rest);
        }

        Assert.Equal(PicturePreviews.MaxReads, _work.Count);
        _work.Dequeue()();
        Assert.Equal(0, _ready);   // a's, no longer the one shown: kept, not said
        RunReads();
        Assert.Equal(PreviewState.Picture, State(c));
        Assert.Equal(1, _ready);
        Assert.Equal(PreviewState.Picture, State(a));
    }

    [Fact]
    public void ACloudOnlyFile_IsNeverRead()
    {
        string cloud = File("cloud.png");
        WorkingDirectory.OfflineOverride = path => path == cloud;
        try
        {
            State(cloud);
            RestAndRead();
            Assert.Equal(PreviewState.CloudOnly, State(cloud));
        }
        finally
        {
            WorkingDirectory.OfflineOverride = null;
        }

        Assert.Empty(_reads);
        Assert.Equal(1, _ready);
    }

    [Fact]
    public void AnUnreadableOne_IsReadOnce_AndSaidOnce_HoweverOftenItIsDrawn()
    {
        string bad = File("bad.png"), good = File("good.png"), gone = Path.Combine(_dir, "gone.png");
        _bad.Add(bad);
        for (int i = 0; i < 5; i++)
        {
            State(bad);
            RestAndRead();
        }

        State(good);
        RestAndRead();
        Assert.Equal(PreviewState.Unreadable, State(bad));
        RestAndRead();
        Assert.Equal(["bad.png", "good.png"], _reads);
        Assert.Equal(2, _ready);

        State(gone);
        RestAndRead();
        Assert.Equal(PreviewState.Missing, State(gone));
        Assert.Equal(3, _ready);
    }

    [Fact]
    public void AReadThatEndsAfterTheClose_DoesNothing_AndLeavingWaitsForNothing()
    {
        string a = File("a.png");
        State(a);
        _previews.Leave();
        _time.Advance(PicturePreviews.Rest);
        Assert.Empty(_work);

        State(a);
        _time.Advance(PicturePreviews.Rest);
        _previews.Dispose();
        RunReads();

        Assert.Equal(0, _ready);
        Assert.Equal(PreviewState.Reading, State(a));
        _time.Advance(PicturePreviews.Rest);
        Assert.Empty(_work);
    }

    /// <summary>The reader itself: a real picture scaled into its box, and bytes that are none.</summary>
    [Fact]
    public void ReadPicture_FitsItsBox_AndRefusesWhatIsNoPicture()
    {
        string png = Path.Combine(_dir, "wide.png");
        var pixels = new byte[200 * 100 * 4];
        Array.Fill(pixels, (byte)200);
        System.IO.File.WriteAllBytes(png, Camera.CameraJpeg.Encode(200, 100, pixels));

        var read = PicturePreviews.ReadPicture(png, 40, 20);
        Assert.NotNull(read);
        Assert.Equal((40, 20), (read.Width, read.Height));
        Assert.Null(PicturePreviews.ReadPicture(File("text.png", "no picture"), 40, 20));
        Assert.Null(PicturePreviews.ReadPicture(File("empty.png", ""), 40, 20));
    }
}

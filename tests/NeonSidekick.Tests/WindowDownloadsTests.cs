using NeonSidekick.Downloads;
using NeonSidekick.Files;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.Viewer;
using NeonSidekick.Web;

namespace NeonSidekick.Tests;

/// <summary>The Browser window's downloads (2026-12-31), over a fake of the window's engine: what a driven page may save, its limits, and who is told.</summary>
public sealed class WindowDownloadsTests : IDisposable
{
    private readonly string _profile = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", "wd-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly ManualTimeProvider _time = new();
    private readonly BrowserDownloads _folder;
    private readonly WindowDownloads _downloads;
    private readonly DownloadRegistry _registry = new();
    private readonly IDisposable _use;
    private readonly object _run = new();
    private NavigationVerdict _verdict = NavigationVerdict.Go;
    private TaskCompletionSource<bool> _admit = new();
    private PageSaves? _saves;
    private int _posts;

    public WindowDownloadsTests()
    {
        _folder = LiveBrowserWindow.DownloadsOf(_profile);
        _saves = new PageSaves(_folder, 1000);
        _downloads = new WindowDownloads(work => { lock (_time) { work(); _posts++; } return true; }, _time) { Stall = TimeSpan.FromSeconds(30) };
        _use = DownloadRegistry.Use(_registry);
    }

    public void Dispose()
    {
        _downloads.Dispose();
        _use.Dispose();
        try { Directory.Delete(_profile, recursive: true); } catch { /* best effort */ }
    }

    private sealed class FakeDownload(string url, string suggested) : IWindowDownload
    {
        public string Url { get; } = url;

        public string Suggested { get; } = suggested;

        public string? SavedTo { get; private set; }

        public int Refusals { get; private set; }

        public int Cancels { get; private set; }

        public void SaveTo(string path) => SavedTo = path;

        public void Refuse() => Refusals++;

        public void Cancel() => Cancels++;
    }

    private BrowserDriveGate Gate() => new(_ => _verdict, (_, _, _) => _admit.Task, Saves: _saves is null ? null : () => _saves);

    private (FakeDownload Download, WindowDownloads.Entry Entry) Start(string name = "a.zip", string url = "https://a.example/a", long? total = null)
    {
        var download = new FakeDownload(url, name);
        return (download, _downloads.Drive(download, Gate(), _run, total));
    }

    private PageDownload Told() => Assert.Single(_downloads.Take(_run));

    [Fact]
    public void ADrivenPagesDownload_IsSaved_AndToldOnce()
    {
        var (download, entry) = Start("..\\x\\a.zip");
        string path = Path.Combine(_folder.Folder, "a.zip");
        Assert.Equal(path, download.SavedTo);
        Assert.True(_folder.IsRunning(path));
        Assert.True(_downloads.Under(_run));
        entry.Progressed(3, 5);
        Assert.Equal((PageDownloadState.Running, 3L, ""), Told() is var r ? (r.State, r.Bytes, r.Path) : default);
        Assert.Empty(_downloads.Take(_run));

        File.WriteAllText(path, "whole");
        entry.Ended(ok: true);

        Assert.Equal((PageDownloadState.Saved, 5L, path), Told() is var s ? (s.State, s.Bytes, s.Path) : default);
        Assert.Empty(_downloads.Take(_run));
        Assert.False(_downloads.Under(_run));
        Assert.False(_folder.IsRunning(path));
        Assert.Equal((DownloadState.Done, "a.zip", "a.example"), _registry.Snapshot().Select(row => (row.State, row.Name, row.Host)).Single());
        if (!OperatingSystem.IsLinux())
        {
            Assert.True(MarkOfTheWeb.IsFromInternet(path));
        }
    }

    [Fact]
    public void ARefusedOne_SaysWhy_AndWritesNothing()
    {
        _verdict = NavigationVerdict.Refuse;
        Assert.Equal(1, Start().Download.Refusals);
        Assert.Equal((PageDownloadState.Refused, WebText.SaveHostRefused("a.example")), Told() is var h ? (h.State, h.Why) : default);
        _verdict = NavigationVerdict.Go;
        Start(url: "file:///c:/x");
        Assert.Equal(WebText.SaveNotHttp, Told().Why);
        Start(total: 2000);
        Assert.Equal(WebText.SaveTooBig(2000, 1000), Told().Why);
        _saves = PageSaves.Refused(WebText.SavesNotWhilePlanning);
        Start();
        Assert.Equal(WebText.SavesNotWhilePlanning, Told().Why);
        _saves = null;
        Start();
        Assert.Equal(WebText.SavesNever, Told().Why);
        Assert.False(Directory.Exists(_folder.Folder));
        Assert.Empty(_registry.Snapshot());
    }

    /// <summary>A file the page makes itself goes by the page, whose site was let through; the gate isn't asked of it.</summary>
    [Fact]
    public void ABlob_IsThePagesOwn()
    {
        _verdict = NavigationVerdict.Refuse;
        Assert.NotNull(Start("a.csv", "blob:https://a.example/1").Download.SavedTo);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnAddressToLookUp_IsHeldUntilItIs(bool admitted)
    {
        _verdict = NavigationVerdict.Check;
        var (download, _) = Start();
        Assert.Equal((null, 0), (download.SavedTo, download.Refusals));
        Assert.True(_downloads.Under(_run));
        Assert.Empty(_downloads.Take(_run));   // nothing to say of it yet
        _admit.SetResult(admitted);
        await CameraSessionTests.Until(() => download.SavedTo is not null || download.Refusals > 0);
        Assert.Equal((admitted, admitted ? 0 : 1), (download.SavedTo is not null, download.Refusals));
    }

    [Fact]
    public async Task HeldAsTheDriveEnds_IsRefused()
    {
        _verdict = NavigationVerdict.AskLocal;
        var (download, _) = Start();
        _downloads.Release(_run);
        _admit.SetResult(true);
        await CameraSessionTests.Until(() => download.Refusals > 0);
        Assert.Null(download.SavedTo);
    }

    /// <summary>
    /// Ended by its engine while its address was still judged (2027-01-01, the last-10 review's second series, its #3): never started after a yes, which
    /// left a row running for good; its question to the engine answered, and the model told.
    /// </summary>
    [Fact]
    public async Task EndedWhileHeld_IsNotStarted_AndTheEngineIsAnswered()
    {
        _verdict = NavigationVerdict.AskLocal;
        var (download, entry) = Start();
        entry.Ended(ok: false);
        Assert.Equal(1, download.Refusals);
        Assert.False(_downloads.Under(_run));

        _admit.SetResult(true);
        await CameraSessionTests.Until(() => { lock (_time) { return _posts > 0; } });

        Assert.Null(download.SavedTo);
        Assert.Equal(1, download.Refusals);
        Assert.Empty(_registry.Snapshot());
        Assert.Equal((PageDownloadState.Failed, WebText.SaveCutOff), Told() is var t ? (t.State, t.Why) : default);
    }

    /// <summary>A file's address as the log has it (2027-01-01, its #11): its signature hidden, and of a data: address, which is the file itself, its start alone.</summary>
    [Theory]
    [InlineData("https://bucket.example/a.pdf?X-Amz-Signature=5ECRET", "bucket.example/a.pdf?X-Amz-Signature=<redacted>")]
    [InlineData("data:text/plain;base64,5ECRET", "data:text/plain;base64")]
    public void TheLog_HasNoSignature_AndNoContents(string url, string shown)
    {
        List<string> lines = [];
        void Seen(NeonSidekick.Diagnostics.DiagnosticEvent entry) => lines.Add(entry.Message);
        NeonSidekick.Diagnostics.DiagnosticLog.Emitted += Seen;
        try
        {
            Start(url: url).Entry.Ended(ok: false);
            Start(url: url, total: 2000);   // refused: over the limit
        }
        finally
        {
            NeonSidekick.Diagnostics.DiagnosticLog.Emitted -= Seen;
        }

        Assert.Equal(3, lines.Count(l => l.Contains(shown, StringComparison.Ordinal)));   // begun, not saved, refused
        Assert.DoesNotContain(lines, l => l.Contains("5ECRET", StringComparison.Ordinal));
    }

    [Fact]
    public void OverTheLimit_OrStalled_IsCutOff()
    {
        var (big, bigEntry) = Start();
        bigEntry.Progressed(1001, null);
        Assert.Equal((1, WebText.SaveTooBig(1001, 1000)), (big.Cancels, Told().Why));

        var (stalled, entry) = Start();
        entry.Progressed(10, null);
        for (int i = 0; i < 29; i++)
        {
            _time.Advance(TimeSpan.FromSeconds(1));
        }

        Assert.Equal(0, stalled.Cancels);
        _time.Advance(TimeSpan.FromSeconds(1));
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, stalled.Cancels);
        Assert.Equal((PageDownloadState.Failed, WebText.SaveStalled(TimeSpan.FromSeconds(30))), Told() is var t ? (t.State, t.Why) : default);
        entry.Ended(ok: false);   // the engine's word after ours changes nothing
        Assert.Empty(_downloads.Take(_run));
    }

    [Fact]
    public void TheRowsCancel_StopsIt()
    {
        var (download, _) = Start();
        _registry.Cancel(_registry.Snapshot().Single().Id);
        Assert.Equal((1, PageDownloadState.Canceled, WebText.SaveCanceled), (download.Cancels, Told() is var t ? t.State : default, _downloads.Take(_run).Count == 0 ? WebText.SaveCanceled : ""));
        Assert.Equal(DownloadState.Cancelled, _registry.Snapshot().Single().State);
    }

    /// <summary>Take over, or the reply's end: it goes on as the user's own, held to no limit; the window's close ends it.</summary>
    [Fact]
    public void TheDriveOver_ItGoesOn_UntilTheWindowCloses()
    {
        var (download, entry) = Start();
        _downloads.Release(_run);
        entry.Progressed(5000, null);
        _time.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(0, download.Cancels);
        Assert.Empty(_downloads.Take(_run));
        Assert.True(_folder.IsRunning(download.SavedTo!));

        _downloads.Dispose();
        Assert.Equal(1, download.Cancels);
        Assert.False(_folder.IsRunning(download.SavedTo!));
        Assert.Equal(DownloadState.Failed, _registry.Snapshot().Single().State);
    }

    [Fact]
    public void AtMostTenAtOnce_EachItsOwnName()
    {
        var names = Enumerable.Range(0, WindowDownloads.MaxRunning).Select(_ => Path.GetFileName(Start().Download.SavedTo)).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        Assert.Equal(1, Start().Download.Refusals);
    }

    [Theory]
    [InlineData("a (1).zip", "a.zip")]
    [InlineData("a (12).zip", "a.zip")]
    [InlineData("b (1).zip", "b (1).zip")]
    [InlineData("a ().zip", "a ().zip")]
    [InlineData("a (x).zip", "a (x).zip")]
    [InlineData("a.zip", "a.zip")]
    public void Unnumbered_IsTheSitesOwnName(string engines, string expected)
    {
        string folder = _folder.Folder;
        Assert.Equal(expected, WindowDownloads.Unnumbered(Path.Combine(folder, engines), path => path == Path.Combine(folder, "a.zip")));
    }

    /// <summary>The user's own is only known: no row, no limit, never told to the model; its part files count as running until it ends.</summary>
    [Fact]
    public void TheUsersOwn_IsOnlyKnown()
    {
        string path = Path.Combine(_folder.Folder, "mine.iso");
        var download = new FakeDownload("https://a.example/mine.iso", "mine.iso");
        var entry = _downloads.Own(download, _folder, path);
        entry.Progressed(9_000_000, null);
        Assert.True(_folder.IsRunning(path + BrowserDownloads.PartExtension));
        Assert.True(_folder.IsRunning(Path.Combine(_folder.Folder, "Unconfirmed 12.crdownload")));
        entry.Ended(ok: false);
        Assert.False(_folder.IsRunning(path));
        entry.Resumed(_folder);
        Assert.True(_folder.IsRunning(path));
        entry.Ended(ok: true);
        Assert.False(_folder.IsRunning(Path.Combine(_folder.Folder, "Unconfirmed 12.crdownload")));
        Assert.Equal((0, 0), (download.Cancels, _registry.Snapshot().Count));
    }
}

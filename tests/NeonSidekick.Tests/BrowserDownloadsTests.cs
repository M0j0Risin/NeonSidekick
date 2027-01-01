using System.Text;
using System.Text.Json;
using NeonSidekick.Downloads;
using NeonSidekick.Files;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.Web;

namespace NeonSidekick.Tests;

/// <summary>
/// A browser session's downloads (2026-12-31, the user's ask): into the profile's folder, never the user's own Downloads. The headless browser's
/// tests run the installed one on a loopback site and pass with none installed.
/// </summary>
public sealed class BrowserDownloadsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", "dl-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly ManualTimeProvider _time = new();
    private readonly BrowserDownloads _downloads;
    private readonly HeadlessBrowser _browser;
    private readonly string _id = Guid.NewGuid().ToString("N")[..8];

    public BrowserDownloadsTests()
    {
        _downloads = new BrowserDownloads(() => Folder, _time);
        _browser = new HeadlessBrowser(Path.Combine(_root, "browser"));
    }

    private string Folder => Path.Combine(_root, "profile", AppSettings.DownloadsFolderName);

    private string Staging => Path.Combine(_root, "profile", BrowserDownloads.StagingFolderName);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { /* best effort */ }
    }

    // ── The folder ──────────────────────────────────────────────────────────

    [Theory]
    [InlineData("report.pdf", "https://a.example/x", "report.pdf")]
    [InlineData("../../evil.exe", "https://a.example/x", "evil.exe")]
    [InlineData("..\\..\\evil.exe", "https://a.example/x", "evil.exe")]
    [InlineData("invoice\u202Efdp.exe", "https://a.example/x", "invoice-fdp.exe")]
    [InlineData("", "https://a.example/files/a%20b.zip?key=1", "a b.zip")]
    [InlineData(null, "https://a.example/", "download")]
    [InlineData("", "blob:https://a.example/123", "download")]
    [InlineData("con.txt", "https://a.example/x", "_con.txt")]
    public void NameFor_IsSafe(string? suggested, string url, string expected) => Assert.Equal(expected, BrowserDownloads.NameFor(suggested, url));

    [Fact]
    public void Take_MovesTheFile_NeverOverAnother_AndMarksIt()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Path.Combine(Folder, "a.txt"), "the user's");
        string staged = Path.Combine(_root, "staged");
        File.WriteAllText(staged, "new");

        string? taken = _downloads.Take(staged, "a.txt", "https://a.example/a.txt", out string error);

        Assert.Equal(("", Path.Combine(Folder, "a-2.txt")), (error, taken));
        Assert.Equal("new", File.ReadAllText(taken!));
        Assert.Equal("the user's", File.ReadAllText(Path.Combine(Folder, "a.txt")));
        Assert.False(File.Exists(staged));
        if (!OperatingSystem.IsLinux())
        {
            Assert.True(MarkOfTheWeb.IsFromInternet(taken!));
        }
    }

    [Fact]
    public void IsRunning_CoversTheFileAndItsPart_UntilItEnds()
    {
        string file = Path.Combine(Folder, "a.zip");
        Assert.False(_downloads.IsRunning(file));
        using (_downloads.Running(file))
        {
            Assert.True(_downloads.IsRunning(file));
            Assert.True(_downloads.IsRunning(file + BrowserDownloads.PartExtension));
            Assert.False(_downloads.IsRunning(Path.Combine(Folder, "b.zip")));
        }

        Assert.False(_downloads.IsRunning(file + BrowserDownloads.PartExtension));
    }

    /// <summary>A crash's leftovers go at the next run; another copy's run under way is left alone.</summary>
    [Fact]
    public void OpenStage_SweepsWhatACrashLeft_NotAnotherRuns()
    {
        string left = Path.Combine(Staging, "left");
        Directory.CreateDirectory(left);
        File.WriteAllText(Path.Combine(left, "run.lock"), "");
        File.WriteAllText(Path.Combine(left, "half"), "x");
        using var other = _downloads.OpenStage(out _)!;
        Assert.False(Directory.Exists(left));

        using (var mine = _downloads.OpenStage(out _)!)
        {
            Assert.True(Directory.Exists(other.Folder));
            Assert.NotEqual(other.Folder, mine.Folder);
        }

        Assert.True(Directory.Exists(other.Folder));
        other.Dispose();
        Assert.False(Directory.Exists(Staging));
    }

    [Fact]
    public void WithDownloadsRefused_KeepsTheRest_AndIsNullOnceDone()
    {
        byte[] made = HeadlessBrowser.WithDownloadsRefused("""{"profile":{"name":"é"},"download_restrictions":0,"x":1.5}"""u8.ToArray())!;
        using (var read = JsonDocument.Parse(made))
        {
            Assert.Equal(3, read.RootElement.GetProperty("download_restrictions").GetInt32());
            Assert.Equal("é", read.RootElement.GetProperty("profile").GetProperty("name").GetString());
            Assert.Equal(1.5, read.RootElement.GetProperty("x").GetDouble());
        }

        Assert.Null(HeadlessBrowser.WithDownloadsRefused(made));
        Assert.Equal("""{"download_restrictions":3}""", Encoding.UTF8.GetString(HeadlessBrowser.WithDownloadsRefused(null)!));
        Assert.Equal("""{"download_restrictions":3}""", Encoding.UTF8.GetString(HeadlessBrowser.WithDownloadsRefused("not json"u8.ToArray())!));
    }

    [Fact]
    public void Saves_AreRefused_WithFileToolsOff_AndWhilePlanning()
    {
        var settings = new AppSettingsData { WebDownloadMaxMegabytes = 7 };
        Assert.Equal((_downloads, 7_000_000L), (PageSaves.For(_downloads, true, false, settings).Downloads, PageSaves.For(_downloads, true, false, settings).MaxBytes));
        Assert.Equal((null, WebText.SavesNeedFileTools), (PageSaves.For(_downloads, false, false, settings).Downloads, PageSaves.For(_downloads, false, false, settings).Refusal));
        Assert.Equal((null, WebText.SavesNotWhilePlanning), (PageSaves.For(_downloads, true, true, settings).Downloads, PageSaves.For(_downloads, true, true, settings).Refusal));
    }

    // ── web_fetch ───────────────────────────────────────────────────────────

    private (WebFetchTool Tool, FakeHeadlessBrowser Browser, WebAccess Web) Fetch(Func<PageSaves?>? saves, NetworkReach reach = NetworkReach.Internet)
    {
        var browser = new FakeHeadlessBrowser { Html = "<html><body><p>" + string.Concat(Enumerable.Repeat("page words ", 60)) + "</p></body></html>" };
        var web = new WebAccess(new HttpClient(new StubHttpMessageHandler()), browser, _time, (_, _) => Task.FromResult(new[] { System.Net.IPAddress.Parse("93.184.216.34") }));
        var settings = new AppSettingsData { WebBrowserMode = "chromium", WebBrowserNetworkMode = NetworkMode.Name(reach) };
        return (new WebFetchTool(web, () => settings, null, saves), browser, web);
    }

    /// <summary>A saved file is named after the page's text with its full path, both the site's words in their fence (2027-01-01), and listed for the 📥.</summary>
    [Fact]
    public async Task Fetch_NamesEachSavedFile_AndListsIt()
    {
        var (tool, browser, web) = Fetch(() => new PageSaves(_downloads, 5_000_000));
        string path = Path.Combine(Folder, "report.pdf");
        browser.Downloads.Add(new PageDownload("report.pdf", "https://cdn.example/r?key=s3cret", PageDownloadState.Saved, 1_200_000, path));
        browser.Downloads.Add(new PageDownload("b.zip", "https://cdn.example/b", PageDownloadState.Failed, 10, "", WebText.SaveStalled(TimeSpan.FromSeconds(60))));

        var result = Assert.IsType<ToolSourcedResult>(await tool.InvokeAsync(new Microsoft.Extensions.AI.AIFunctionArguments { ["url"] = "https://a.example/page" }));

        Assert.Contains("page words", result.Text, StringComparison.Ordinal);
        Assert.Contains($"The page downloaded ⟪report.pdf⟫ (1.2 MB), saved to ⟪{path}⟫; read_pdf reads it", result.Text, StringComparison.Ordinal);
        Assert.Contains("⟪b.zip⟫, which was not saved: it sent nothing for", result.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("s3cret", result.Text, StringComparison.Ordinal);
        Assert.Equal(new WebSource(WebSourceKind.Download, "https://a.example/page", "report.pdf"), Assert.Single(result.Source.Also!));
        Assert.Equal(5_000_000, Assert.Single(browser.Saves)!.MaxBytes);
        Assert.EndsWith("\n" + UntrustedText.QuoteNote, result.Text, StringComparison.Ordinal);
        Assert.Equal(1, web.Pages.Count);
    }

    /// <summary>
    /// Reading on in a page that downloads a file by itself (2027-01-01, the last-10 review's second series, its #4): an offset, a find, an outline or a
    /// #fragment is answered from the page kept, or each saved the file once more. From the top it is fetched again, and so is one that saved nothing.
    /// </summary>
    [Fact]
    public async Task Fetch_ReadingOn_SavesNothingAgain()
    {
        var (tool, browser, _) = Fetch(() => new PageSaves(_downloads, 5_000_000));
        browser.Downloads.Add(new PageDownload("a.zip", "https://a.example/a.zip", PageDownloadState.Saved, 10, Path.Combine(Folder, "a.zip")));
        async Task<string> Read(string url, params (string Name, object Value)[] more)
        {
            var arguments = new Microsoft.Extensions.AI.AIFunctionArguments { ["url"] = url };
            foreach (var (name, value) in more)
            {
                arguments[name] = value;
            }

            return ((ToolSourcedResult)(await tool.InvokeAsync(arguments))!).Text;
        }

        Assert.Contains("a.zip", await Read("https://a.example/page"), StringComparison.Ordinal);
        foreach (string text in new[] { await Read("https://a.example/page", ("offset", 100)), await Read("https://a.example/page", ("find", "words")), await Read("https://a.example/page", ("outline", true)), await Read("https://a.example/page#part") })
        {
            Assert.DoesNotContain("a.zip", text, StringComparison.Ordinal);   // told already
        }

        Assert.Single(browser.Runs);
        await Read("https://a.example/page", ("offset", 0));
        Assert.Equal(2, browser.Runs.Count);

        browser.Downloads[0] = browser.Downloads[0] with { State = PageDownloadState.Failed, Path = "", Why = WebText.SaveCutOff };
        await Read("https://a.example/page");   // nothing saved this time: not kept, and the older page goes
        await Read("https://a.example/page", ("offset", 100));
        Assert.Equal(4, browser.Runs.Count);
    }

    /// <summary>A PDF the browser saved and HTTP read (2027-01-01, its #6): the answer names the file too.</summary>
    [Fact]
    public async Task Fetch_APdfReadOverHttp_StillNamesTheSavedFile()
    {
        var http = new StubHttpMessageHandler();
        http.Map("https://a.example/download?id=7", (_, _) => Task.FromResult(StubHttpMessageHandler.Bytes(System.Net.HttpStatusCode.OK, Encoding.ASCII.GetBytes("%PDF-1.7\n%%EOF\n"), "application/pdf")));
        var browser = new FakeHeadlessBrowser { Html = "<html><body></body></html>" };
        browser.PdfReadPages.Add(new PdfPageRead(1, "Abstract", null, 0, 0));
        browser.Downloads.Add(new PageDownload("paper.pdf", "https://a.example/download?id=7", PageDownloadState.Saved, 10, Path.Combine(Folder, "paper.pdf")));
        var web = new WebAccess(new HttpClient(http), browser, _time, (_, _) => Task.FromResult(new[] { System.Net.IPAddress.Parse("93.184.216.34") }));
        var tool = new WebFetchTool(web, () => new AppSettingsData { WebBrowserMode = "chromium" }, null, () => new PageSaves(_downloads, 5_000_000));

        string text = await tool.FetchAsync("https://a.example/download?id=7", null, CancellationToken.None);

        Assert.Contains("Abstract", text, StringComparison.Ordinal);
        Assert.Contains("paper.pdf", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fetch_AnAddressThatIsAFile_AnswersWithIt()
    {
        var (tool, browser, _) = Fetch(() => new PageSaves(_downloads, 5_000_000));
        browser.Html = null;
        browser.Downloads.Add(new PageDownload("a.csv", "https://a.example/a.csv", PageDownloadState.Saved, 10, Path.Combine(Folder, "a.csv")));

        var result = Assert.IsType<ToolSourcedResult>(await tool.InvokeAsync(new Microsoft.Extensions.AI.AIFunctionArguments { ["url"] = "https://a.example/a.csv" }));

        Assert.Equal(WebText.PageDownloadLine(browser.Downloads[0]) + "\n" + UntrustedText.QuoteNote, result.Text);
        Assert.Equal((WebSourceKind.Download, "a.csv"), (result.Source.Kind, result.Source.Title));
    }

    /// <summary>Refused while planning, the reason said; asked again after, it saves, as the refused read wasn't kept.</summary>
    [Fact]
    public async Task Fetch_WhilePlanning_SaysWhy_ThenSaves()
    {
        bool planning = true;
        var (tool, browser, _) = Fetch(() => PageSaves.For(_downloads, true, planning, new AppSettingsData()));
        browser.Downloads.Add(new PageDownload("a.zip", "https://a.example/a.zip", PageDownloadState.Refused));

        Assert.Contains("which was not saved: " + WebText.SavesNotWhilePlanning, await tool.FetchAsync("https://a.example/", null, CancellationToken.None), StringComparison.Ordinal);
        planning = false;
        await tool.FetchAsync("https://a.example/", null, CancellationToken.None);

        Assert.Equal([false, true], browser.Saves.Select(s => s is not null));
    }

    /// <summary>An advisor's twin, a headless run's tool, the PDF converter's look and the smoke: nothing may be saved.</summary>
    [Fact]
    public async Task OnlyTheChatsWebFetch_MaySave()
    {
        var (tool, browser, web) = Fetch(() => new PageSaves(_downloads, 5_000_000));
        await ((WebFetchTool)RedactedTwins.Of(tool)).FetchAsync("https://a.example/1", null, CancellationToken.None);
        await new WebFetchTool(web, () => new AppSettingsData { WebBrowserMode = "chromium" }).FetchAsync("https://a.example/2", null, CancellationToken.None);
        await web.Fetcher.FetchAsync(new Uri("https://a.example/3"), new FetchOptions(FetchEngine.Chromium, "", NetworkReach.Internet), CancellationToken.None);
        Assert.Equal([null, null, null], browser.Saves);
    }

    [Theory]
    [InlineData("https://a.example/x", NetworkReach.Internet, true)]
    [InlineData("http://127.0.0.1/x", NetworkReach.Internet, false)]
    [InlineData("https://a.example/x", NetworkReach.LocalAreaNetwork, false)]
    [InlineData("blob:https://a.example/1", NetworkReach.Internet, true)]
    [InlineData("blob:http://127.0.0.1/1", NetworkReach.Internet, false)]
    [InlineData("data:text/plain,hi", NetworkReach.Internet, true)]
    [InlineData("file:///c:/x", NetworkReach.Both, false)]
    [InlineData("ftp://a.example/x", NetworkReach.Both, false)]
    public async Task ADownloadsAddress_IsJudgedByTheNetworkMode(string address, NetworkReach reach, bool allowed)
    {
        var (_, _, web) = Fetch(null);
        Assert.Equal(allowed, await web.Fetcher.RefuseDownloadAsync(address, new FetchOptions(FetchEngine.Chromium, "", reach), CancellationToken.None) is null);
    }

    // ── The installed browser ───────────────────────────────────────────────

    private PageSave Save(long max = 50_000_000, TimeSpan? stall = null, Func<string, string?>? refuse = null) =>
        new(_downloads, max, stall ?? TimeSpan.FromSeconds(20), (url, _) => Task.FromResult(refuse?.Invoke(url)));

    private async Task<BrowserDump?> ReadAsync(DownloadSite site, string path, PageSave? save, HeadlessBrowser? browser = null, CancellationToken cancellationToken = default)
    {
        if (_browser.Locate("") is not { } executable)
        {
            return null;
        }

        var dump = await (browser ?? _browser).DumpDomAsync(executable, site.Url(path), save, cancellationToken);
        NothingElsewhere();
        return dump;
    }

    // Never the user's own Downloads folder, and no half-made file left.
    private void NothingElsewhere()
    {
        Assert.DoesNotContain(Directory.Exists(DownloadsFolder.Resolve()) ? Directory.GetFiles(DownloadsFolder.Resolve()) : [], f => f.Contains(_id, StringComparison.Ordinal));
        Assert.False(Directory.Exists(Staging));
    }

    private string[] Saved() => Directory.Exists(Folder) ? [.. Directory.GetFiles(Folder).Select(f => Path.GetFileName(f)!)] : [];

    [Fact]
    public async Task Edge_SavesAPagesDownloads_UnderTheirNames_WithThePagesText()
    {
        await using var site = new DownloadSite();
        string name = _id + ".bin";
        if (await ReadAsync(site, "/page/file/" + name, Save()) is not { } first)
        {
            return;
        }

        var again = await ReadAsync(site, "/page/file/" + name, Save());
        var path = await ReadAsync(site, "/page/path/" + "p" + name, Save());

        Assert.Contains("readable words", first.Html, StringComparison.Ordinal);
        var one = Assert.Single(first.Downloads);
        Assert.Equal((PageDownloadState.Saved, name, Path.Combine(Folder, name)), (one.State, one.Name, one.Path));
        Assert.Equal(DownloadSite.BodyOf(name), File.ReadAllText(one.Path));
        Assert.Equal(one.Bytes, new FileInfo(one.Path).Length);
        Assert.Equal(_id + "-2.bin", Assert.Single(again!.Downloads).Name);
        Assert.StartsWith(Folder, Assert.Single(path!.Downloads).Path, StringComparison.Ordinal);
        Assert.Equal(3, Saved().Length);
    }

    /// <summary>An address that is a file shows no page; its file is the answer, in seconds rather than the page's time limit.</summary>
    [Fact]
    public async Task Edge_AnAddressThatIsAFile_IsSaved_OrRefused()
    {
        await using var site = new DownloadSite();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        if (await ReadAsync(site, "/file/" + _id + ".bin", Save()) is not { } saved)
        {
            return;
        }

        var refused = await ReadAsync(site, "/file/r" + _id + ".bin", null);
        Assert.True(watch.Elapsed < HeadlessBrowser.Timeout, watch.Elapsed.ToString());   // both, without waiting the page limit out

        Assert.Null(saved.Html);
        Assert.Equal(PageDownloadState.Saved, Assert.Single(saved.Downloads).State);
        Assert.Null(refused!.Html);
        Assert.Equal((PageDownloadState.Refused, "r" + _id + ".bin"), (Assert.Single(refused.Downloads).State, refused.Downloads[0].Name));
        Assert.Equal([_id + ".bin"], Saved());
    }

    /// <summary>A run that saves nothing (planning, an advisor, <c>--headless</c>), and a print to PDF: no file, here or in the user's Downloads.</summary>
    [Fact]
    public async Task Edge_ARunThatSavesNothing_AndAPrint_LeaveNoFile()
    {
        await using var site = new DownloadSite();
        if (await ReadAsync(site, "/page/file/" + _id + ".bin", null) is not { } dump)
        {
            return;
        }

        // Edge never ends such a print, with or without the file refused, so the run is cut off; what it leaves is the test.
        var printer = new HeadlessBrowser(Path.Combine(_root, "browser")) { PrintTimeout = TimeSpan.FromSeconds(8) };
        await printer.PrintToPdfAsync(_browser.Locate("")!, site.Url("/page/file/p" + _id + ".bin"), Path.Combine(_root, "o.pdf"), null, CancellationToken.None);
        NothingElsewhere();

        Assert.Contains("readable words", dump.Html, StringComparison.Ordinal);
        Assert.Equal(PageDownloadState.Refused, Assert.Single(dump.Downloads).State);
        Assert.Contains("/file/p" + _id + ".bin", site.Asked);   // the print did ask for it
        Assert.Empty(Saved());
        Assert.False(Directory.Exists(Path.Combine(_root, "browser", "Default", "Downloads")));
    }

    /// <summary>A download longer than the page may take goes on, on <c>/downloads</c>; the browser waits for it.</summary>
    [Fact]
    public async Task Edge_ADownloadLongerThanThePageLimit_IsWaitedFor_AndHasItsRow()
    {
        await using var site = new DownloadSite { SlowFor = TimeSpan.FromSeconds(6) };
        var registry = new DownloadRegistry();
        using var use = DownloadRegistry.Use(registry);
        var states = new System.Collections.Concurrent.ConcurrentQueue<DownloadState>();
        registry.Changed += () => { foreach (var row in registry.Snapshot()) { states.Enqueue(row.State); } };
        var quick = new HeadlessBrowser(Path.Combine(_root, "browser")) { PageTimeout = TimeSpan.FromSeconds(5) };
        if (await ReadAsync(site, "/page/slow/" + _id + ".bin", Save(), quick) is not { } dump)
        {
            return;
        }

        Assert.Equal((PageDownloadState.Saved, 20_000L), (Assert.Single(dump.Downloads).State, dump.Downloads[0].Bytes));
        Assert.Contains(DownloadState.Running, states);
        Assert.Equal((DownloadState.Done, _id + ".bin", "127.0.0.1"), registry.Snapshot().Select(r => (r.State, r.Name, r.Host)).Single());
        Assert.Equal(0, _downloads.StagedRunning);
    }

    [Theory]
    [InlineData("big", "over the 50 MB download limit (90 MB)")]
    [InlineData("stall", "it sent nothing for 3s")]
    public async Task Edge_OverTheLimit_OrStalled_IsCutOff(string kind, string why)
    {
        await using var site = new DownloadSite();
        if (await ReadAsync(site, "/page/" + kind + "/" + _id + ".bin", Save(stall: kind == "stall" ? TimeSpan.FromSeconds(3) : null)) is not { } dump)
        {
            return;
        }

        Assert.Equal(PageDownloadState.Failed, Assert.Single(dump.Downloads).State);
        Assert.Contains(why, dump.Downloads[0].Why, StringComparison.Ordinal);
        Assert.Contains("readable words", dump.Html, StringComparison.Ordinal);
        Assert.Empty(Saved());
    }

    [Fact]
    public async Task Edge_AnAddressTheNetworkModeRefuses_IsNotSaved()
    {
        await using var site = new DownloadSite();
        if (await ReadAsync(site, "/page/file/" + _id + ".bin", Save(refuse: url => url.Contains("/file/", StringComparison.Ordinal) ? "off reach" : null)) is not { } dump)
        {
            return;
        }

        Assert.Equal((PageDownloadState.Refused, "off reach"), (Assert.Single(dump.Downloads).State, dump.Downloads[0].Why));
        Assert.Empty(Saved());
    }

    /// <summary>More downloads than are even listed (2027-01-01, its #7): those past the cap are canceled too, or they went on writing unjudged and unlimited.</summary>
    [Fact]
    public async Task Edge_PastTheCap_EachIsCanceled()
    {
        await using var site = new DownloadSite { SlowFor = TimeSpan.FromSeconds(8) };
        if (await ReadAsync(site, "/many/140/" + _id + ".bin", Save()) is not { } dump)
        {
            return;
        }

        Assert.Equal(HeadlessBrowser.MaxDownloadsListed, dump.Downloads.Count);
        Assert.Equal(HeadlessBrowser.MaxDownloadsPerRead, Saved().Length);
        Assert.Equal(dump.Downloads.Count - HeadlessBrowser.MaxDownloadsPerRead, dump.Downloads.Count(d => d.Why == WebText.SaveTooMany(HeadlessBrowser.MaxDownloadsPerRead)));
        Assert.True(site.CutOffBySlowEnd >= 15, site.CutOffBySlowEnd + " of the 40 endless ones let go of");   // a few come early enough to be listed; the rest held every connection
    }

    /// <summary>Esc, and the row's ✕: the one ends the read, the other the file alone; neither leaves a piece behind.</summary>
    [Fact]
    public async Task Edge_Esc_AndTheRowsCancel_LeaveNothing()
    {
        await using var site = new DownloadSite { SlowFor = TimeSpan.FromSeconds(30) };
        var registry = new DownloadRegistry();
        using var use = DownloadRegistry.Use(registry);
        void CancelRunning()
        {
            foreach (var row in registry.Snapshot().Where(r => r.State == DownloadState.Running))
            {
                registry.Cancel(row.Id);
            }
        }

        registry.Changed += CancelRunning;
        if (await ReadAsync(site, "/page/slow/" + _id + ".bin", Save()) is not { } dump)
        {
            return;
        }

        registry.Changed -= CancelRunning;
        Assert.Equal(PageDownloadState.Canceled, Assert.Single(dump.Downloads).State);
        Assert.Contains("readable words", dump.Html, StringComparison.Ordinal);

        using var esc = new CancellationTokenSource();
        registry.Changed += () => { if (registry.Snapshot().Any(r => r.State == DownloadState.Running)) { esc.Cancel(); } };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ReadAsync(site, "/page/slow/e" + _id + ".bin", Save(), cancellationToken: esc.Token));
        NothingElsewhere();
        Assert.Empty(Saved());
        Assert.All(registry.Snapshot(), r => Assert.Equal(DownloadState.Cancelled, r.State));
        Assert.Equal(0, _downloads.StagedRunning);
    }
}

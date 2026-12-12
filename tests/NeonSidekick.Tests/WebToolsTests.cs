using NeonSidekick.Files;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.Web;

namespace NeonSidekick.Tests;

/// <summary>The web tools over a stub client and a fake browser: the argument reading, the settings they read per call, the paging, the download into a temp sandbox.</summary>
public sealed partial class WebToolsTests : IDisposable
{
    private const string Article = "<html><head><title>Example Domain</title></head><body><h1>Example Domain</h1><p>This domain is for use in illustrative examples in documents.</p></body></html>";

    private readonly StubHttpMessageHandler _http = new();
    private readonly FakeHeadlessBrowser _browser = new();
    private readonly ManualTimeProvider _time = new();
    // These search a stubbed SearXNG instance (SearxngHits): one engine over the stub client, since the DuckDuckGo scrape they used went (2026-11-07).
    private readonly AppSettingsData _settings = new() { WebSearchMethod = "searxng", WebSearxngUrl = "http://localhost:8080" };

    /// <summary>Ten hits, https://r1.example/ to https://r10.example/, as SearXNG's JSON API answers.</summary>
    private static readonly string SearxngHits =
        "{\"results\":[" + string.Join(",", Enumerable.Range(1, 10).Select(i => $"{{\"url\":\"https://r{i}.example/\",\"title\":\"Hit {i}\",\"content\":\"snippet {i}\"}}")) + "]}";
    private readonly WebAccess _web;
    private readonly WebSearchTool _search;
    private readonly WebFetchTool _fetch;
    private readonly OpenUrlTool _open;
    private readonly DownloadFileTool _download;
    private readonly List<string> _opened = new();
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
    private readonly string _root;
    private readonly Files.WorkingDirectory _files;
    private Exception? _openFails;

    public WebToolsTests()
    {
        _web = new WebAccess(new HttpClient(_http), _browser, _time, (host, _) => Task.FromResult(host == "example.com" ? new[] { IPAddress.Parse("93.184.216.34") } : throw new System.Net.Sockets.SocketException(11001)), url => { if (_openFails is not null) throw _openFails; _opened.Add(url); });
        _search = new WebSearchTool(_web, () => _settings);
        _fetch = new WebFetchTool(_web, () => _settings);
        _open = new OpenUrlTool(_web);
        _root = Path.Combine(_dir, "files");
        _files = new Files.WorkingDirectory(() => _root, _time);
        _download = new DownloadFileTool(_web, _files, () => _settings);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private static AIFunctionArguments Args(params (string Name, object? Value)[] pairs) =>
        new(pairs.ToDictionary(p => p.Name, p => p.Value));

    private static JsonElement Json(string raw)
    {
        using var document = JsonDocument.Parse(raw);
        return document.RootElement.Clone();
    }

    [Fact]
    public void Names_Schemas_AndDescriptions_ArePinned()
    {
        Assert.Equal("web_search", WebSearchTool.ToolName);
        Assert.Equal("web_fetch", WebFetchTool.ToolName);
        Assert.Equal("open_url", OpenUrlTool.ToolName);
        Assert.Equal(5, OpenUrlTool.MaxUrls);
        Assert.Equal("download_file", DownloadFileTool.ToolName);
        var all = App.ChatScreen.WebTools(_web, _files, () => _settings);
        Assert.Equal(new[] { WebSearchTool.ToolName, WebFetchTool.ToolName, OpenUrlTool.ToolName, DownloadFileTool.ToolName }, all.Select(t => t.Name));
        // The download tool is a file write: it leaves the list with the file tools off (2026-09-18), the list itself otherwise.
        Assert.Same(all, App.ChatScreen.WebToolsFor(all, filesEnabled: true));
        Assert.Equal(new[] { WebSearchTool.ToolName, WebFetchTool.ToolName, OpenUrlTool.ToolName }, App.ChatScreen.WebToolsFor(all, filesEnabled: false).Select(t => t.Name));
        var three = App.ChatScreen.WebToolsFor(all, filesEnabled: false);
        Assert.Same(three, App.ChatScreen.WebToolsFor(three, filesEnabled: false));
        Assert.Equal(1, WebSearchTool.MinResults);
        Assert.Equal(20, WebSearchTool.MaxResults);
        Assert.Equal(32_000, WebFetchTool.MaxChars);

        var search = _search.JsonSchema;
        Assert.Equal(new[] { "query", "max_results", "since" }, search.GetProperty("properties").EnumerateObject().Select(p => p.Name));
        Assert.Equal("integer", search.GetProperty("properties").GetProperty("max_results").GetProperty("type").GetString());
        Assert.Equal(new[] { "query" }, search.GetProperty("required").EnumerateArray().Select(e => e.GetString()));
        Assert.Contains("web_fetch", _search.Description);

        var fetch = _fetch.JsonSchema;
        Assert.Equal(new[] { "url", "offset", "find", "outline" }, fetch.GetProperty("properties").EnumerateObject().Select(p => p.Name));
        Assert.Equal(new[] { "url" }, fetch.GetProperty("required").EnumerateArray().Select(e => e.GetString()));
        Assert.Contains("32000 characters at a time", _fetch.Description);
        Assert.Contains("web_search", _fetch.Description);

        var open = _open.JsonSchema;
        Assert.Equal(new[] { "url", "urls" }, open.GetProperty("properties").EnumerateObject().Select(p => p.Name));
        Assert.Equal("array", open.GetProperty("properties").GetProperty("urls").GetProperty("type").GetString());
        Assert.False(open.TryGetProperty("required", out _));
        Assert.Equal("Opens a web page in the user's own browser, on their screen. Use it when they ask to open, show or see a link rather than to have it read out; one link in url, or up to 5 in urls.", _open.Description);

        var download = _download.JsonSchema;
        Assert.Equal(new[] { "url", "path", "overwrite", "sha256", "sha512" }, download.GetProperty("properties").EnumerateObject().Select(p => p.Name));
        Assert.Equal("boolean", download.GetProperty("properties").GetProperty("overwrite").GetProperty("type").GetString());
        Assert.Equal(new[] { "url" }, download.GetProperty("required").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(
            "Downloads a file from the web — a picture, a PDF, an archive, a data file, a page's source — and saves it under the working directory (the user's cwd / current directory), creating any missing folders; nothing is read or opened. " +
            "path is the file to write, or a folder to put it in under the file's own name; without it the file lands at the top under its own name. " +
            "A file that already exists is left alone unless overwrite is true. " +
            "With sha256 or sha512 the file is checked against it and not kept when it doesn't match. " +   // 2026-11-15, the web-tools plan's §5; its .trash clause went with File safe edits (2026-10-01)
            "Up to 50 MB. To read a page use web_fetch; to look at a saved picture use view_image.",
            _download.Description);
        Assert.Equal(DownloadFileTool.DescriptionFor(50_000_000), _download.Description);
        // The size is the Web download max (MB) setting since 2026-10-01 (a constant 50 MB until then), the description with it.
        _settings.WebDownloadMaxMegabytes = 2000;
        Assert.EndsWith("Up to 2000 MB. To read a page use web_fetch; to look at a saved picture use view_image.", _download.Description, StringComparison.Ordinal);
        Assert.Equal(50, AppSettingsData.DefaultWebDownloadMaxMegabytes);
        Assert.Equal(2_000_000_000L, DownloadFileTool.MaxBytesOf(_settings));
        Assert.Equal(1_000_000L, DownloadFileTool.MaxBytesOf(new AppSettingsData { WebDownloadMaxMegabytes = 0 }));                 // a hand-edited value clamped
        Assert.Equal(102_400_000_000L, DownloadFileTool.MaxBytesOf(new AppSettingsData { WebDownloadMaxMegabytes = int.MaxValue }));
    }

    // ── open_url ────────────────────────────────────────────────────────────

    [Fact]
    public async Task Open_OneLink_HandsItToTheBrowser_AndSaysSo()
    {
        Assert.Equal("Opened https://example.com/docs in your browser", await _open.InvokeAsync(Args(("url", "https://example.com/docs")), CancellationToken.None));
        Assert.Equal("Opened https://example.com/ in your browser", await _open.InvokeAsync(Args(("url", Json("\"example.com\""))), CancellationToken.None));
        Assert.Equal(new[] { "https://example.com/docs", "https://example.com/" }, _opened);
        Assert.Empty(_http.Requests);
    }

    [Fact]
    public async Task Open_SeveralLinks_IsAHeader_AndALineEach_BadOnesInPlace()
    {
        string answer = (string)(await _open.InvokeAsync(Args(("urls", Json("[\"https://a.example/\", \"ftp://b.example/\", \"c.example/x\"]"))), CancellationToken.None))!;

        Assert.Equal("Opened 2 links in your browser:\n- https://a.example/\nError: 'ftp://b.example/' is not an http or https URL\n- https://c.example/x", answer);
        Assert.Equal(new[] { "https://a.example/", "https://c.example/x" }, _opened);
    }

    [Fact]
    public async Task Open_UrlAndUrls_Combine_AndSixAreRefused_Unopened()
    {
        Assert.Equal("Opened 2 links in your browser:\n- https://a.example/\n- https://b.example/", await _open.InvokeAsync(Args(("url", "https://a.example/"), ("urls", Json("[\"https://b.example/\"]"))), CancellationToken.None));
        Assert.Equal(WebText.TooManyLinks, await _open.InvokeAsync(Args(("urls", Json("[\"https://1.example/\",\"https://2.example/\",\"https://3.example/\",\"https://4.example/\",\"https://5.example/\",\"https://6.example/\"]"))), CancellationToken.None));
        Assert.Equal(2, _opened.Count);
    }

    [Fact]
    public async Task Open_NoLink_BadList_AndAFailingShell()
    {
        Assert.Equal(WebText.NoUrl, await _open.InvokeAsync(new AIFunctionArguments(), CancellationToken.None));
        Assert.Equal(WebText.NoUrl, await _open.InvokeAsync(Args(("url", " ")), CancellationToken.None));
        Assert.Equal("Error: '3' is not a list of links for 'urls'", await _open.InvokeAsync(Args(("urls", Json("3"))), CancellationToken.None));
        Assert.Equal("Error: 'C:\\x.html' is not an http or https URL", await _open.InvokeAsync(Args(("url", @"C:\x.html")), CancellationToken.None));

        _openFails = new System.ComponentModel.Win32Exception(1155, "No application is associated");
        Assert.Equal("Error: could not open 'https://a.example/' in your browser: No application is associated", await _open.InvokeAsync(Args(("url", "https://a.example/")), CancellationToken.None));
        Assert.Equal("Error: none of the 2 links could be opened\nError: could not open 'https://a.example/' in your browser: No application is associated\nError: could not open 'https://b.example/' in your browser: No application is associated", await _open.InvokeAsync(Args(("urls", Json("[\"https://a.example/\",\"https://b.example/\"]"))), CancellationToken.None));
        Assert.Empty(_opened);
    }

    // ── open_url under Web › Browser open (later still on 2026-10-13) ────────

    [Fact]
    public async Task Open_InTheWindow_GoesThere_NotToTheBrowser()
    {
        var window = new List<Uri>();
        var open = new OpenUrlTool(_web, () => _settings, url => { window.Add(url); return null; });

        // default-browser (the default before 2026-12-10): the browser, whatever hook is given.
        _settings.WebOpenLinksIn = OpenLinksIn.DefaultBrowser;
        Assert.Equal(WebText.OpenedOne("https://example.com/a"), await open.InvokeAsync(Args(("url", "https://example.com/a")), CancellationToken.None));
        Assert.Empty(window);

        _settings.WebOpenLinksIn = OpenLinksIn.BrowserWindow;
        Assert.Equal(WebText.OpenedInWindow("https://example.com/b"), await open.InvokeAsync(Args(("url", "example.com/b")), CancellationToken.None));
        Assert.Equal([new Uri("https://example.com/b")], window);
        Assert.Equal(["https://example.com/a"], _opened);
    }

    [Fact]
    public async Task Open_InTheWindow_SeveralLinks_OpensTheFirst_AndNamesTheRest()
    {
        var window = new List<Uri>();
        _settings.WebOpenLinksIn = OpenLinksIn.BrowserWindow;
        var open = new OpenUrlTool(_web, () => _settings, url => { window.Add(url); return null; });

        string answer = (string)(await open.InvokeAsync(Args(("urls", Json("[\"https://a.example/\", \"https://b.example/\", \" c.example \"]"))), CancellationToken.None))!;

        Assert.Equal(WebText.OpenedInWindow("https://a.example/") + "\n" + WebText.OneAtATime(["https://b.example/", "c.example"]), answer);
        Assert.Equal([new Uri("https://a.example/")], window);
        Assert.Empty(_opened);

        // The window's schema names url alone, yet a list reaches it (2026-11-15, the tool-arguments review's #6): the argument check passes urls.
        var listed = new Dictionary<string, object?> { ["urls"] = Json("[\"https://a.example/\"]") };
        Assert.False(open.JsonSchema.GetProperty("properties").TryGetProperty("urls", out _));
        Assert.Equal(NeonSidekick.Llm.ArgumentVerdict.Pass, NeonSidekick.Llm.ToolArgumentCheck.Check(open, open.JsonSchema, listed).Verdict);

        Assert.Equal(WebText.NotHttp("ftp://x.example/"), await open.InvokeAsync(Args(("url", "ftp://x.example/")), CancellationToken.None));
        Assert.Single(window);

        // A bad first link (2026-10-14, the review): said so, and the first good one opened in its place.
        answer = (string)(await open.InvokeAsync(Args(("urls", Json("[\"ftp://x.example/\", \"https://d.example/\", \"https://e.example/\"]"))), CancellationToken.None))!;
        Assert.Equal(WebText.NotHttp("ftp://x.example/") + "\n" + WebText.OpenedInWindow("https://d.example/") + "\n" + WebText.OneAtATime(["https://e.example/"]), answer);
        Assert.Equal(new Uri("https://d.example/"), window[^1]);
    }

    [Fact]
    public async Task Open_InTheWindow_WhenItCannotTakeIt_GoesToTheBrowser_WithTheReason()
    {
        _settings.WebOpenLinksIn = OpenLinksIn.BrowserWindow;
        var open = new OpenUrlTool(_web, () => _settings, _ => NeonSidekick.Viewer.BrowserText.BotCheckWaiting);

        Assert.Equal(WebText.WindowFellBack("https://example.com/", NeonSidekick.Viewer.BrowserText.BotCheckWaiting), await open.InvokeAsync(Args(("url", "https://example.com/")), CancellationToken.None));
        Assert.Equal(["https://example.com/"], _opened);

        // No hook at all (headless, macOS): the browser, the browser's own description and schema.
        var headless = new OpenUrlTool(_web, () => _settings);
        Assert.Equal(WebText.OpenedOne("https://example.com/x"), await headless.InvokeAsync(Args(("url", "https://example.com/x")), CancellationToken.None));
        Assert.True(headless.JsonSchema.GetProperty("properties").TryGetProperty("urls", out _));
    }

    [Fact]
    public void Open_DescriptionAndSchema_FollowTheSetting()
    {
        _settings.WebOpenLinksIn = OpenLinksIn.DefaultBrowser;
        var open = new OpenUrlTool(_web, () => _settings, _ => null);
        Assert.True(open.JsonSchema.GetProperty("properties").TryGetProperty("urls", out _));
        Assert.Contains("in the user's own browser", open.Description);

        _settings.WebOpenLinksIn = OpenLinksIn.BrowserWindow;
        Assert.False(open.JsonSchema.GetProperty("properties").TryGetProperty("urls", out _));
        Assert.Equal("Opens a web page for the user in the app's Browser window, on their screen; the window shows one page at a time. Use it when they ask to open, show or see a link rather than to have it read out.", open.Description);

        // An unknown value reads as the default, the window since 2026-12-10.
        _settings.WebOpenLinksIn = "nonsense";
        Assert.StartsWith("Opens a web page for the user in the app's Browser window", open.Description);
    }

    [Fact]
    public void OpenLinksIn_Words_AndDefault_ArePinned()
    {
        Assert.Equal("browser-window", OpenLinksIn.Default);   // 2026-12-10, the user's call
        Assert.Equal(["default-browser", "browser-window", "browser-control"], OpenLinksIn.Names);
        Assert.Equal(OpenLinksIn.Default, new AppSettingsData().WebOpenLinksIn);
        Assert.True(OpenLinksIn.TryParse(" Browser-Window ", out var kind));
        Assert.Equal(OpenLinksInKind.BrowserWindow, kind);
        // The third value (2026-12-09, the twinkling-stream plan's Item #3): parsed, named back, a window kind.
        Assert.True(OpenLinksIn.TryParse("BROWSER-CONTROL", out var control));
        Assert.Equal(OpenLinksInKind.BrowserControl, control);
        Assert.All(OpenLinksIn.Names, name => Assert.Equal(name, OpenLinksIn.Name(OpenLinksIn.TryParse(name, out var k) ? k : OpenLinksInKind.DefaultBrowser)));
        Assert.True(OpenLinksIn.UsesWindow(OpenLinksInKind.BrowserWindow));
        Assert.True(OpenLinksIn.UsesWindow(OpenLinksInKind.BrowserControl));
        Assert.False(OpenLinksIn.UsesWindow(OpenLinksInKind.DefaultBrowser));
        Assert.False(OpenLinksIn.TryParse("window", out _));
        Assert.Equal(OpenLinksInKind.BrowserWindow, OpenLinksIn.Resolve(new AppSettingsData { WebOpenLinksIn = "window" }));
        Assert.All(OpenLinksIn.Names, name => Assert.NotEmpty(OpenLinksIn.Describe(name)));
    }

    [Fact]
    public void WebTools_WithTheLinkHooks_AreSix_DownloadLast()
    {
        var hooks = new WebLinkHooks(() => new NeonSidekick.Viewer.BrowserLinks(_dir, _time), _time);
        var all = App.ChatScreen.WebTools(_web, _files, () => _settings, links: hooks);

        Assert.Equal(["web_search", "web_fetch", "open_url", "web_links", "web_save_link", "download_file"], all.Select(t => t.Name));
        Assert.Equal(["web_search", "web_fetch", "open_url", "web_links", "web_save_link"], App.ChatScreen.WebToolsFor(all, filesEnabled: false).Select(t => t.Name));
    }


    // ── web_search ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Search_NoArgument_TakesTheSettingsCount()
    {
        _http.Map("http://localhost:8080/search", HttpStatusCode.OK, SearxngHits);
        _settings.WebSearchMaxResults = 3;

        string answer = ToolAnswers.Text(await _search.InvokeAsync(Args(("query", Json("\"rust async traits\""))), CancellationToken.None))!;

        Assert.StartsWith("Searched \"rust async traits\" (3 results, SearXNG):\n1. ", answer);
        Assert.Equal(3, answer.Split('\n').Count(l => l.Length > 1 && char.IsDigit(l[0]) && l[1] == '.'));
        Assert.Contains(" — https://r1.example/\n   ", answer);
    }

    [Fact]
    public async Task Search_TheArgument_Overrides_UpToTheCap()
    {
        _http.Map("http://localhost:8080/search", HttpStatusCode.OK, SearxngHits);

        Assert.StartsWith("Searched \"x\" (2 results, SearXNG):", ToolAnswers.Text(await _search.InvokeAsync(Args(("query", "x"), ("max_results", Json("2"))), CancellationToken.None))!);
        Assert.Equal(WebText.BadResultCount, await _search.InvokeAsync(Args(("query", "x"), ("max_results", Json("25"))), CancellationToken.None));
        Assert.Equal(WebText.BadResultCount, await _search.InvokeAsync(Args(("query", "x"), ("max_results", 0)), CancellationToken.None));
        Assert.Equal("Error: 'lots' is not a whole number for 'max_results'", await _search.InvokeAsync(Args(("query", "x"), ("max_results", Json("\"lots\""))), CancellationToken.None));
    }

    [Fact]
    public async Task Search_AHandEditedCount_IsClamped()
    {
        _settings.WebSearchMaxResults = 99;
        Assert.Equal(20, WebSearchTool.DefaultCount(_settings));
        _settings.WebSearchMaxResults = 0;
        Assert.Equal(1, WebSearchTool.DefaultCount(_settings));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Search_NoQuery_IsTheSentence()
    {
        Assert.Equal(WebText.NoQuery, await _search.InvokeAsync(new AIFunctionArguments(), CancellationToken.None));
        Assert.Equal(WebText.NoQuery, await _search.InvokeAsync(Args(("query", "  ")), CancellationToken.None));
        Assert.Empty(_http.Requests);
    }

    [Fact]
    public async Task Search_TheMethodPicksTheEngine_AndTheUrlIsReadOnlyUnderSearxng()
    {
        _http.Map("http://localhost:8080/search", HttpStatusCode.OK, "{\"results\":[{\"url\":\"https://a/\",\"title\":\"A\",\"content\":\"one\"}]}");
        _settings.WebSearxngUrl = "http://localhost:8080";

        // The URL alone no longer switches the engine (2026-09-15): metasearch ignores it.
        _settings.WebSearchMethod = "metasearch";
        Assert.Equal(WebText.MetaSearchName, _web.Engine(_settings).Name);

        _settings.WebSearchMethod = "searxng";
        // A search that found something carries a source, so the turn's 📚 line counts it (2026-11-16, the web-tools review's #35).
        var found = Assert.IsType<ToolSourcedResult>(await _search.InvokeAsync(Args(("query", "x")), CancellationToken.None));
        Assert.Equal("Searched \"x\" (1 result, SearXNG):\n1. ⟪A⟫ — https://a/\n   ⟪one⟫" + "\n" + NeonSidekick.Llm.Tools.UntrustedText.QuoteNote, found.Text);
        Assert.Equal(WebSourceKind.Search, found.Source.Kind);

        // searxng with no usable URL falls back to the metasearch quietly; the URL keeps its value across a switch back.
        _settings.WebSearxngUrl = "not a url";
        Assert.Equal(WebText.MetaSearchName, _web.Engine(_settings).Name);
        _settings.WebSearxngUrl = "";
        Assert.Equal(WebText.MetaSearchName, _web.Engine(_settings).Name);
        _settings.WebSearxngUrl = "http://localhost:8080";
        Assert.IsType<SearxngSearch>(_web.Engine(_settings));
        _settings.WebSearchMethod = "duckduckgo";   // the scrape's word, retired to the metasearch (2026-11-07)
        Assert.Equal(WebText.MetaSearchName, _web.Engine(_settings).Name);
        Assert.Equal("http://localhost:8080", _settings.WebSearxngUrl);
        // A hand-edited method reads as the default.
        _settings.WebSearchMethod = "google";
        Assert.Equal(WebText.MetaSearchName, _web.Engine(_settings).Name);
    }

    /// <summary>The fallback honors the metasearch's own settings.</summary>
    [Fact]
    public async Task Search_SearxngWithNoUrl_IsTheMetasearch_UnderItsOwnSettings()
    {
        _settings.WebSearchMethod = "searxng";
        _settings.WebSearxngUrl = "";
        _settings.WebMetasearchEngines = [];

        Assert.Equal(WebText.MetaSearchNoEngines, await _search.InvokeAsync(Args(("query", "x")), CancellationToken.None));
        Assert.Empty(_http.Requests);
    }

    [Fact]
    public async Task Search_AnErrorSentence_IsTheAnswer()
    {
        _http.Map("http://localhost:8080/search", HttpStatusCode.Forbidden, "{\"message\":\"forbidden\"}");

        string answer = (string)(await _search.InvokeAsync(Args(("query", "x")), CancellationToken.None))!;

        Assert.StartsWith("Error: SearXNG at ", answer);
        Assert.Contains("refused the JSON format (HTTP 403)", answer);
    }

    [Fact]
    public async Task Fetch_AHitASearchListed_SendsNoReferer()
    {
        // 2026-10-11 to 2026-11-07, a DuckDuckGo hit went as a click from its results page; no engine left names a results page to send.
        var seen = new List<HttpRequestMessage>();
        _http.Map("http://localhost:8080/search", HttpStatusCode.OK, "{\"results\":[{\"url\":\"https://a.example/\",\"title\":\"A\",\"content\":\"one\"}]}");
        _http.Map("https://a.example/", (r, _) => { seen.Add(r); return Task.FromResult(StubHttpMessageHandler.Json(HttpStatusCode.OK, Article, "text/html")); });

        await _search.InvokeAsync(Args(("query", "x")), CancellationToken.None);
        ToolAnswers.Text(await _fetch.InvokeAsync(Args(("url", "https://a.example/")), CancellationToken.None));

        var request = Assert.Single(seen);
        Assert.False(request.Headers.Contains("Referer"));
        Assert.Equal("none", request.Headers.GetValues("Sec-Fetch-Site").Single());
    }

    // ── web_fetch ───────────────────────────────────────────────────────────

    [Fact]
    public async Task Fetch_APage_IsTheHeader_AndTheMarkdown()
    {
        _http.Map("https://example.com/", HttpStatusCode.OK, Article, "text/html");

        string answer = (string)(ToolAnswers.Text(await _fetch.InvokeAsync(Args(("url", "https://example.com/")), CancellationToken.None)))!;

        Assert.Equal("⟪Example Domain⟫ — https://example.com/ (chars 1–79 of 79, http)\n\n⟪# Example Domain\n\nThis domain is for use in illustrative examples in documents.⟫" + "\n" + NeonSidekick.Llm.Tools.UntrustedText.QuoteNote, answer);
    }

    [Fact]
    public async Task Fetch_ABareHost_GetsHttps_AndABadUrl_TheSentence()
    {
        _http.Map("https://example.com/", HttpStatusCode.OK, Article, "text/html");

        Assert.StartsWith("⟪Example Domain⟫ — https://example.com/ (", (string)(ToolAnswers.Text(await _fetch.InvokeAsync(Args(("url", "example.com")), CancellationToken.None)))!);
        Assert.Equal(WebText.NoUrl, ToolAnswers.Text(await _fetch.InvokeAsync(new AIFunctionArguments(), CancellationToken.None)));
        Assert.Equal("Error: 'ftp://x/' is not an http or https URL", ToolAnswers.Text(await _fetch.InvokeAsync(Args(("url", " ftp://x/ ")), CancellationToken.None)));
        Assert.Equal(@"Error: 'C:\notes.txt' is not an http or https URL", ToolAnswers.Text(await _fetch.InvokeAsync(Args(("url", @"C:\notes.txt")), CancellationToken.None)));
    }

    [Fact]
    public async Task Fetch_Pages_ThroughTheCache_WithoutASecondDownload()
    {
        string longText = string.Join(" ", Enumerable.Range(0, 9000).Select(i => "w" + i));   // ~ 50k chars
        _http.Map("https://example.com/long", HttpStatusCode.OK, "<title>Long</title><p>" + longText + "</p>", "text/html");

        string first = (string)(ToolAnswers.Text(await _fetch.InvokeAsync(Args(("url", "https://example.com/long")), CancellationToken.None)))!;
        string header = first.Split('\n')[0];
        Assert.StartsWith("⟪Long⟫ — https://example.com/long (chars 1–32,000 of ", header);
        Assert.EndsWith("; continue with offset 32000, http)", header);
        Assert.Equal(WebFetchTool.MaxChars, first.Length - header.Length - 2 - "⟪⟫\n".Length - NeonSidekick.Llm.Tools.UntrustedText.QuoteNote.Length);   // the window, fenced, the note last

        string second = (string)(ToolAnswers.Text(await _fetch.InvokeAsync(Args(("url", "https://example.com/long"), ("offset", Json("32000"))), CancellationToken.None)))!;
        Assert.StartsWith("⟪Long⟫ — https://example.com/long (chars 32,001–", second.Split('\n')[0]);
        Assert.EndsWith(", http)", second.Split('\n')[0]);
        Assert.DoesNotContain("continue with offset", second);
        Assert.Equal("⟪" + longText[32000..] + "⟫" + "\n" + NeonSidekick.Llm.Tools.UntrustedText.QuoteNote, second[(second.IndexOf("\n\n", StringComparison.Ordinal) + 2)..]);
        Assert.Single(_http.Requests);

        Assert.Equal("Error: offset 90000 is past the end of the page (" + longText.Length.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " characters)", ToolAnswers.Text(await _fetch.InvokeAsync(Args(("url", "https://example.com/long"), ("offset", 90000)), CancellationToken.None)));
        Assert.Equal(WebText.NegativeOffset, ToolAnswers.Text(await _fetch.InvokeAsync(Args(("url", "https://example.com/long"), ("offset", -1)), CancellationToken.None)));
        Assert.Equal("Error: 'x' is not a whole number for 'offset'", ToolAnswers.Text(await _fetch.InvokeAsync(Args(("url", "https://example.com/long"), ("offset", "x")), CancellationToken.None)));
        Assert.Single(_http.Requests);
    }

    /// <summary>
    /// A URL's #fragment starts the window at that anchor (2026-10-17, the toki-pona session: #n and #epiku on one Wikisource page both
    /// downloaded it again and read from the top). One download for every fragment; one the page lacks reads from the top and says so;
    /// an offset given wins; a text answer ignores it.
    /// </summary>
    [Fact]
    public async Task Fetch_AFragment_StartsAtItsAnchor_OneDownloadForAll()
    {
        string filler = string.Join(" ", Enumerable.Range(0, 400).Select(i => "w" + i));
        _http.Map("https://example.com/dict", HttpStatusCode.OK,
            "<title>Dict</title><h2 id=\"a\">a</h2><p>" + filler + "</p>" +
            "<p><b><span id=\"ken_ala\" title=\"Anchor:ken ala\" class=\"wst-anchor\">ken ala</span></b>: cannot.</p><p>" + filler + "</p>" +
            "<h2 id=\"Soweli\">soweli</h2><p>animal</p>", "text/html");

        string ken = (string)(ToolAnswers.Text(await _fetch.InvokeAsync(Args(("url", "https://example.com/dict#ken_ala")), CancellationToken.None)))!;
        string header = ken.Split('\n')[0];
        Assert.StartsWith("⟪Dict⟫ — https://example.com/dict (chars ", header, StringComparison.Ordinal);
        Assert.EndsWith(", from #ken_ala, http)", header, StringComparison.Ordinal);
        Assert.StartsWith("⟪**ken ala**: cannot.", ken[(ken.IndexOf("\n\n", StringComparison.Ordinal) + 2)..], StringComparison.Ordinal);

        // Ignoring case when nothing matches exactly; a heading's id starts at its heading.
        string soweli = (string)(ToolAnswers.Text(await _fetch.InvokeAsync(Args(("url", "https://example.com/dict#soweli")), CancellationToken.None)))!;
        Assert.StartsWith("⟪## soweli\n\nanimal", soweli[(soweli.IndexOf("\n\n", StringComparison.Ordinal) + 2)..], StringComparison.Ordinal);

        // One the page lacks: from the top, said so.
        string epiku = (string)(ToolAnswers.Text(await _fetch.InvokeAsync(Args(("url", "https://example.com/dict#epiku")), CancellationToken.None)))!;
        Assert.StartsWith("⟪Dict⟫ — https://example.com/dict (#epiku not found, from the top; chars 1–", epiku, StringComparison.Ordinal);
        Assert.StartsWith("⟪## a", epiku[(epiku.IndexOf("\n\n", StringComparison.Ordinal) + 2)..], StringComparison.Ordinal);

        // An offset given wins over the fragment.
        string offset = (string)(ToolAnswers.Text(await _fetch.InvokeAsync(Args(("url", "https://example.com/dict#soweli"), ("offset", Json("5"))), CancellationToken.None)))!;
        Assert.StartsWith("⟪Dict⟫ — https://example.com/dict (chars 6–", offset, StringComparison.Ordinal);
        Assert.DoesNotContain("#soweli", offset.Split('\n')[0], StringComparison.Ordinal);

        Assert.Single(_http.Requests);   // every fragment, one download

        // A text answer has no anchors: the fragment is ignored.
        _http.Map("https://example.com/a.txt", HttpStatusCode.OK, "plain", "text/plain");
        Assert.Equal("(untitled) — https://example.com/a.txt (chars 1–5 of 5, http)\n\n⟪plain⟫" + "\n" + NeonSidekick.Llm.Tools.UntrustedText.QuoteNote, ToolAnswers.Text(await _fetch.InvokeAsync(Args(("url", "https://example.com/a.txt#x")), CancellationToken.None)));
    }

    [Fact]
    public async Task Fetch_Text_ComesBackVerbatim_Untitled()
    {
        _http.Map("https://example.com/a.json", HttpStatusCode.OK, "{\"a\":1}", "application/json");

        Assert.Equal("(untitled) — https://example.com/a.json (chars 1–7 of 7, http)\n\n⟪{\"a\":1}⟫" + "\n" + NeonSidekick.Llm.Tools.UntrustedText.QuoteNote, ToolAnswers.Text(await _fetch.InvokeAsync(Args(("url", "https://example.com/a.json")), CancellationToken.None)));
    }

    [Fact]
    public async Task Fetch_AnEmptyPage_IsTheHeaderAlone()
    {
        _http.Map("https://example.com/empty", HttpStatusCode.OK, "<title>Blank</title><script>x()</script>", "text/html");

        Assert.Equal("⟪Blank⟫ — https://example.com/empty (no readable text, http)" + "\n" + NeonSidekick.Llm.Tools.UntrustedText.QuoteNote, ToolAnswers.Text(await _fetch.InvokeAsync(Args(("url", "https://example.com/empty")), CancellationToken.None)));
    }

    [Fact]
    public async Task Fetch_ReadsTheSettings_PerCall()
    {
        _http.Map("https://example.com/", HttpStatusCode.Forbidden, "<p>no</p>", "text/html");
        _browser.Html = Article;

        _settings.WebBrowserMode = "httpclient";
        // The server's reason phrase is its own words: fenced, the note last (2026-11-16, the web-tools review's #123).
        Assert.Equal("Error: 'https://example.com/' refused the request (HTTP 403 ⟪Forbidden⟫)" + "\n" + NeonSidekick.Llm.Tools.UntrustedText.QuoteNote, ToolAnswers.Text(await _fetch.InvokeAsync(Args(("url", "https://example.com/")), CancellationToken.None)));
        Assert.Empty(_browser.Runs);

        _settings.WebBrowserMode = "default";
        Assert.StartsWith("⟪Example Domain⟫ — https://example.com/ (chars 1–79 of 79, headless browser)", (string)(ToolAnswers.Text(await _fetch.InvokeAsync(Args(("url", "https://example.com/")), CancellationToken.None)))!);
        Assert.Single(_browser.Runs);

        _settings.WebBrowserPath = @"D:\tools\chrome.exe";
        _settings.WebBrowserMode = "chromium";
        ToolAnswers.Text(await _fetch.InvokeAsync(Args(("url", "https://example.com/other")), CancellationToken.None));
        Assert.Equal(@"D:\tools\chrome.exe", _browser.LocateCalls[^1]);

        _settings.WebBrowserMode = "httpclient";
        Assert.Equal(WebText.LanRefused("10.0.0.5"), ToolAnswers.Text(await _fetch.InvokeAsync(Args(("url", "http://10.0.0.5/")), CancellationToken.None)));
        _settings.WebBrowserNetworkMode = "both";
        _http.Map("http://10.0.0.5/", HttpStatusCode.OK, "<p>router</p>", "text/html");
        Assert.Equal("(untitled) — http://10.0.0.5/ (chars 1–6 of 6, http)\n\n⟪router⟫" + "\n" + NeonSidekick.Llm.Tools.UntrustedText.QuoteNote, ToolAnswers.Text(await _fetch.InvokeAsync(Args(("url", "http://10.0.0.5/")), CancellationToken.None)));
    }

    [Fact]
    public async Task Fetch_APublicHost_IsRefused_UnderLocalAreaNetwork()
    {
        // 2026-09-18: the third mode; the sentence names the host and the mode, the request is never made.
        _settings.WebBrowserMode = "httpclient";
        _settings.WebBrowserNetworkMode = "lan";
        _http.Map("https://example.com/", HttpStatusCode.OK, "<p>hi</p>", "text/html");

        Assert.Equal(WebText.InternetRefused("example.com"), ToolAnswers.Text(await _fetch.InvokeAsync(Args(("url", "https://example.com/")), CancellationToken.None)));
        Assert.Empty(_http.Requests);
    }

    [Fact]
    public async Task Fetch_AFailedFetch_IsNotCached()
    {
        _http.Map("https://example.com/flaky", HttpStatusCode.ServiceUnavailable, "<p>later</p>", "text/html");
        _settings.WebBrowserMode = "httpclient";

        Assert.StartsWith("Error: 'https://example.com/flaky' refused the request", (string)(ToolAnswers.Text(await _fetch.InvokeAsync(Args(("url", "https://example.com/flaky")), CancellationToken.None)))!);
        Assert.Equal(0, _web.Pages.Count);
        ToolAnswers.Text(await _fetch.InvokeAsync(Args(("url", "https://example.com/flaky")), CancellationToken.None));
        Assert.Equal(2, _http.Requests.Count);
    }

    [Fact]
    public void Options_ComeFromTheSettings()
    {
        var options = WebAccess.Options(new AppSettingsData { WebBrowserMode = "chromium", WebBrowserPath = @"C:\x.exe", WebBrowserNetworkMode = "both" });

        Assert.Equal(new FetchOptions(FetchEngine.Chromium, @"C:\x.exe", NetworkReach.Both), options);
        Assert.Equal(new FetchOptions(FetchEngine.Default, "", NetworkReach.Internet), WebAccess.Options(new AppSettingsData()));
        Assert.Equal(NetworkReach.LocalAreaNetwork, WebAccess.Options(new AppSettingsData { WebBrowserNetworkMode = "lan" }).Reach);
    }

    // ── download_file ───────────────────────────────────────────────────────

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4, 5, 6, 7, 8];

    private byte[] Saved(string relative) => File.ReadAllBytes(Path.Combine(_root, relative));

    [Fact]
    public async Task Download_SavesTheBodyAsItCame_TheSentencePinned()
    {
        // 2026-09-18: any media type, the bytes whole, the sentence naming the path, the size, the type and the URL; a picture says view_image.
        _http.Map("https://example.com/cat.png", (_, _) => Task.FromResult(StubHttpMessageHandler.Bytes(HttpStatusCode.OK, Png, "image/png")));

        string result = (string)(ToolAnswers.Text(await _download.InvokeAsync(Args(("url", "https://example.com/cat.png")), CancellationToken.None)))!;

        Assert.Equal("downloaded cat.png (16 B, image/png) from https://example.com/cat.png; view_image shows it", result);
        Assert.Equal(Png, Saved("cat.png"));
        Assert.Empty(Directory.GetFiles(_root, "*" + WorkingDirectory.TempSuffix));
    }

    /// <summary>
    /// A download is marked as from the internet, as a browser marks its own (2026-10-23, the Mac pass, the user's call): Windows' Internet
    /// zone with the address, a Mac's quarantine naming the app; so unzip carries the mark on, and Gatekeeper or SmartScreen sees the file.
    /// </summary>
    [Fact]
    public async Task Download_IsMarkedAsFromTheInternet()
    {
        _http.Map("https://example.com/tool.zip", (_, _) => Task.FromResult(StubHttpMessageHandler.Bytes(HttpStatusCode.OK, [1, 2, 3], "application/zip")));

        ToolAnswers.Text(await _download.InvokeAsync(Args(("url", "https://example.com/tool.zip")), CancellationToken.None));

        byte[]? mark = MarkOfTheWeb.Read(Path.Combine(_root, "tool.zip"));
        Assert.Equal(MarkOfTheWeb.ForDownload("https://example.com/tool.zip", _time.GetUtcNow()), mark);
        Assert.Equal(OperatingSystem.IsWindows() || OperatingSystem.IsMacOS(), mark is not null);
    }

    [WindowsFact]
    public async Task Download_APath_IsTheFile_AFolder_TakesTheFilesName_WithTheHeadersNameFirst()
    {
        _http.Map("https://example.com/data.bin", (_, _) => Task.FromResult(StubHttpMessageHandler.Bytes(HttpStatusCode.OK, [1, 2, 3], "application/octet-stream")));
        _http.Map("https://example.com/export?id=7", (_, _) =>
        {
            var response = StubHttpMessageHandler.Bytes(HttpStatusCode.OK, [9, 9], "text/csv");
            response.Content.Headers.ContentDisposition = new System.Net.Http.Headers.ContentDispositionHeaderValue("attachment") { FileName = "\"..\\evil\\report (Q3).csv\"" };
            return Task.FromResult(response);
        });
        Directory.CreateDirectory(Path.Combine(_root, "in"));

        Assert.Equal(@"downloaded out\blob.bin (3 B, application/octet-stream) from https://example.com/data.bin", await _download.DownloadAsync("https://example.com/data.bin", "out/blob.bin", false, CancellationToken.None));
        Assert.Equal(@"downloaded in\data.bin (3 B, application/octet-stream) from https://example.com/data.bin", await _download.DownloadAsync("https://example.com/data.bin", "in", false, CancellationToken.None));
        Assert.Equal(@"downloaded new\data.bin (3 B, application/octet-stream) from https://example.com/data.bin", await _download.DownloadAsync("https://example.com/data.bin", "new/", false, CancellationToken.None));
        // The header's name wins over the URL's last segment, its path and the quotes stripped, the query never part of a name.
        Assert.Equal("downloaded report (Q3).csv (2 B, text/csv) from https://example.com/export?id=7", await _download.DownloadAsync("https://example.com/export?id=7", null, false, CancellationToken.None));
        Assert.Equal([9, 9], Saved("report (Q3).csv"));
    }

    /// <summary>The Unix twin of <see cref="Download_APath_IsTheFile_AFolder_TakesTheFilesName_WithTheHeadersNameFirst"/> (2026-10-06, the macOS build): its paths with <c>/</c>.</summary>
    [UnixFact]
    public async Task Download_APath_IsTheFile_AFolder_TakesTheFilesName_WithTheHeadersNameFirst_Unix()
    {
        _http.Map("https://example.com/data.bin", (_, _) => Task.FromResult(StubHttpMessageHandler.Bytes(HttpStatusCode.OK, [1, 2, 3], "application/octet-stream")));
        _http.Map("https://example.com/export?id=7", (_, _) =>
        {
            var response = StubHttpMessageHandler.Bytes(HttpStatusCode.OK, [9, 9], "text/csv");
            response.Content.Headers.ContentDisposition = new System.Net.Http.Headers.ContentDispositionHeaderValue("attachment") { FileName = "\"../evil/report (Q3).csv\"" };
            return Task.FromResult(response);
        });
        Directory.CreateDirectory(Path.Combine(_root, "in"));

        Assert.Equal(@"downloaded out/blob.bin (3 B, application/octet-stream) from https://example.com/data.bin", await _download.DownloadAsync("https://example.com/data.bin", "out/blob.bin", false, CancellationToken.None));
        Assert.Equal(@"downloaded in/data.bin (3 B, application/octet-stream) from https://example.com/data.bin", await _download.DownloadAsync("https://example.com/data.bin", "in", false, CancellationToken.None));
        Assert.Equal(@"downloaded new/data.bin (3 B, application/octet-stream) from https://example.com/data.bin", await _download.DownloadAsync("https://example.com/data.bin", "new/", false, CancellationToken.None));
        // The header's name wins over the URL's last segment, its path and the quotes stripped, the query never part of a name.
        Assert.Equal("downloaded report (Q3).csv (2 B, text/csv) from https://example.com/export?id=7", await _download.DownloadAsync("https://example.com/export?id=7", null, false, CancellationToken.None));
        Assert.Equal([9, 9], Saved("report (Q3).csv"));
    }

    [Fact]
    public async Task Download_AUrlNamingNoFile_NeedsAPath_AndTheSandboxJudgesIt()
    {
        _http.Map("https://example.com/", (_, _) => Task.FromResult(StubHttpMessageHandler.Bytes(HttpStatusCode.OK, [1], "text/html")));

        Assert.Equal("Error: 'https://example.com/' names no file; give a path to save it as", await _download.DownloadAsync("https://example.com/", null, false, CancellationToken.None));
        Assert.Equal("downloaded home.html (1 B, text/html) from https://example.com/", await _download.DownloadAsync("https://example.com/", "home.html", false, CancellationToken.None));
        Assert.StartsWith("Error: '../x.html' is outside the working directory", await _download.DownloadAsync("https://example.com/", "../x.html", false, CancellationToken.None));
        Assert.Equal(WebText.NoDownloadUrl, await _download.DownloadAsync("  ", null, false, CancellationToken.None));
        Assert.Equal(WebText.NotHttp("ftp://x/y"), await _download.DownloadAsync("ftp://x/y", null, false, CancellationToken.None));
        Assert.Equal("Error: 'maybe' is not true or false for 'overwrite'", ToolAnswers.Text(await _download.InvokeAsync(Args(("url", "https://example.com/"), ("overwrite", "maybe")), CancellationToken.None)));
    }

    [Fact]
    public async Task Download_AnExistingFile_NeedsOverwrite_ThenIsReplacedInPlace()
    {
        _http.Map("https://example.com/cat.png", (_, _) => Task.FromResult(StubHttpMessageHandler.Bytes(HttpStatusCode.OK, Png, "image/png")));
        Directory.CreateDirectory(_root);
        File.WriteAllBytes(Path.Combine(_root, "cat.png"), [0]);

        Assert.Equal("Error: 'cat.png' already exists; call again with overwrite true to replace it", await _download.DownloadAsync("https://example.com/cat.png", null, false, CancellationToken.None));
        Assert.Equal("replaced cat.png (16 B, image/png) from https://example.com/cat.png; view_image shows it", await _download.DownloadAsync("https://example.com/cat.png", null, true, CancellationToken.None));
        Assert.Equal(Png, Saved("cat.png"));
        Assert.False(Directory.Exists(Path.Combine(_root, ".trash")));   // nothing kept (File safe edits went 2026-10-01)
    }

    [Fact]
    public async Task Download_TheCap_IsTheSetting_TheBodyStreamedToDisk_AndAnOversizeLeavesNothing()
    {
        // 2026-10-01, the user's ask: the cap is Web › Download max (MB); the body goes to a temporary sibling, never held whole.
        _settings.WebDownloadMaxMegabytes = 1;
        _http.Map("https://example.com/big.bin", (_, _) => Task.FromResult(TrickleStream.Response(new TrickleStream(new byte[1_500_000]), "application/octet-stream")));
        _http.Map("https://example.com/declared.bin", (_, _) => Task.FromResult(StubHttpMessageHandler.Bytes(HttpStatusCode.OK, new byte[1_600_000], "application/octet-stream")));

        // No length declared: the body outgrows the cap mid-stream, and what was written goes.
        Assert.Equal("Error: 'https://example.com/big.bin' is over the 1 MB download limit", await _download.DownloadAsync("https://example.com/big.bin", null, false, CancellationToken.None));
        Assert.Empty(Directory.GetFiles(_root, "*", SearchOption.AllDirectories));
        // A length over it: refused before a file is begun.
        Assert.Equal("Error: 'https://example.com/declared.bin' is 1.6 MB, over the 1 MB download limit", await _download.DownloadAsync("https://example.com/declared.bin", null, false, CancellationToken.None));
        Assert.Empty(Directory.GetFiles(_root, "*", SearchOption.AllDirectories));

        // Raised, both come whole, past the old in-memory read's chunk.
        _settings.WebDownloadMaxMegabytes = 2;
        Assert.Equal("downloaded big.bin (1.5 MB, application/octet-stream) from https://example.com/big.bin", await _download.DownloadAsync("https://example.com/big.bin", null, false, CancellationToken.None));
        Assert.Equal(1_500_000, new FileInfo(Path.Combine(_root, "big.bin")).Length);
        Assert.Equal("downloaded declared.bin (1.6 MB, application/octet-stream) from https://example.com/declared.bin", await _download.DownloadAsync("https://example.com/declared.bin", null, false, CancellationToken.None));
        Assert.Empty(Directory.GetFiles(_root, "*" + WorkingDirectory.TempSuffix));
    }

    [Fact]
    public async Task Download_ACancelMidBody_Escapes_AndDeletesThePartialFile()
    {
        var firstRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _http.Map("https://example.com/slow.bin", (_, _) => Task.FromResult(TrickleStream.Response(new TrickleStream(new byte[100_000], hang: true, firstRead), "application/octet-stream")));
        using var cts = new CancellationTokenSource();

        var download = _download.DownloadAsync("https://example.com/slow.bin", null, false, cts.Token);
        await firstRead.Task.WaitAsync(TimeSpan.FromSeconds(30));
        await Task.Delay(50);
        Assert.NotEmpty(Directory.GetFiles(_root, "*" + WorkingDirectory.TempSuffix));   // the partial file, beside where the file would go
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => download);
        Assert.Empty(Directory.GetFiles(_root, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Download_AFailedFetch_IsItsSentence_AndNothingIsWritten()
    {
        _settings.WebBrowserNetworkMode = "lan";
        _http.Map("https://example.com/cat.png", (_, _) => Task.FromResult(StubHttpMessageHandler.Bytes(HttpStatusCode.OK, Png, "image/png")));

        Assert.Equal(WebText.InternetRefused("example.com"), await _download.DownloadAsync("https://example.com/cat.png", null, false, CancellationToken.None));
        Assert.Empty(_http.Requests);
        Assert.False(Directory.Exists(_root));

        _settings.WebBrowserNetworkMode = "internet";
        _http.Map("https://example.com/gone.png", HttpStatusCode.NotFound, "no", "text/plain");
        Assert.Equal("Error: could not fetch 'https://example.com/gone.png': HTTP 404 ⟪Not Found⟫" + "\n" + NeonSidekick.Llm.Tools.UntrustedText.QuoteNote, await _download.DownloadAsync("https://example.com/gone.png", null, false, CancellationToken.None));
        Assert.False(Directory.Exists(_root));
    }
}

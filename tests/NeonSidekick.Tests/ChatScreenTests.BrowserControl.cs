using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.Web;

namespace NeonSidekick.Tests;

/// <summary>
/// The model driving the Browser window, on the screen (2026-12-09, the twinkling-stream plan's Items #1-#3): the tools offered only
/// under <i>Web › Browser open</i> <c>browser-control</c> with a driver and the pane; the per-site act ask (once, for the session, deny),
/// forgotten on <c>/new</c>; a local page's ask under <c>internet</c>, whose Session answer also covers acting there; <c>open_url</c> opening
/// without taking the keyboard while the user's own opens still do.
/// </summary>
public partial class ChatScreenTests
{
    private const string PublicPage = "https://example.com/";

    /// <summary>How the question over a page the user took over begins (2026-12-23).</summary>
    private const string OverKeptAsk = "Open ⟪";

    private static readonly ConsoleKeyInfo[] SayYes = [Keys.Char('y'), Keys.Enter];

    /// <summary>
    /// A driven window on <paramref name="openLinksIn"/>, the pane on, the model's <paramref name="calls"/> then <paramref name="reply"/>, the
    /// <paramref name="lines"/> typed in turn; each of <paramref name="answers"/> pushed at one new browser ask. The manual clock steps while
    /// a turn runs, so the tools' settling ends.
    /// </summary>
    private (FakeBrowserWindow Window, FakeBrowserDriver Driver) BrowserControlFixture(string openLinksIn, ConsoleKeyInfo[][] answers, string[] lines,
        string reply, params (string Tool, Dictionary<string, object?> Arguments)[] calls)
    {
        var driver = new FakeBrowserDriver
        {
            Url = PublicPage,
            Target = """{"ok":true,"x":0.5,"y":0.25,"v":true,"c":false,"f":"","r":"button","n":"Go","h":"","a":"","m":"","d":false}""",
        };
        // The settle after an act waits on the screen's manual clock: each act steps it 15 s ahead (more than the longest settle), in
        // 250 ms ticks off the turn's thread, since nothing reads keys while it waits.
        int ticks = 0;
        driver.Sent = () => Volatile.Write(ref ticks, 60);
        _ = Task.Run(async () =>
        {
            var until = DateTime.UtcNow + TimeSpan.FromSeconds(60);
            while (DateTime.UtcNow < until)
            {
                int left = Volatile.Read(ref ticks);
                if (left > 0 && Interlocked.CompareExchange(ref ticks, left - 1, left) == left)
                {
                    _time.Advance(TimeSpan.FromMilliseconds(250));
                }

                await Task.Delay(2);
            }
        });
        var window = new FakeBrowserWindow { Driver = driver };
        _browserWindow = window;
        _settings.Update(d => { d.TtsOutput = false; d.WebTools = true; d.WebOpenLinksIn = openLinksIn; d.WebBrowserNetworkMode = NetworkMode.Default; });
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);
        for (int i = 0; i < calls.Length; i++)
        {
            _chat.Enqueue(FakeChatClient.Call("c" + i, calls[i].Tool, calls[i].Arguments));
        }

        _chat.EnqueueText(reply);
        var input = Scripted();
        StepsWhenIdle([.. lines.Select(Line), Line("/exit")]);
        var idle = input.OnWait!;
        var pending = new Queue<ConsoleKeyInfo[]>(answers);
        string[] titles = [BrowserControlText.ActTitle, BrowserControlText.LocalTitle, BrowserControlText.TakeTitle, OverKeptAsk, BrowserRecordText.FetchTitle];
        int asked = 0;
        input.OnWait = () =>
        {
            if (_keys is { PendingLine.IsCompleted: false })
            {
                int shown = titles.Sum(t => CountOf(_console.Output, t));
                if (shown > asked && pending.Count > 0)
                {
                    asked = shown;
                    input.Push(pending.Dequeue());
                }

                return;
            }

            idle();
        };
        return (window, driver);
    }

    private static (string, Dictionary<string, object?>) Click(int element) => ("browser_click", new() { ["element"] = element });

    // A list read first: a number no list gave is refused (2026-12-10, review #65).
    private static (string, Dictionary<string, object?>) ReadList() => ("browser_read", new());

    private static (string, Dictionary<string, object?>) OpenUrl(string url) => (OpenUrlTool.ToolName, new() { ["url"] = url });

    /// <summary><see cref="RunAsync"/>, with the Browser audit lines it logged.</summary>
    private async Task<(string Output, List<string> Audit)> RunBrowserAsync()
    {
        var audit = new List<string>();
        Action<NeonSidekick.Diagnostics.DiagnosticEvent> capture = e =>
        {
            if (e.Category == BrowserControlText.Category)
            {
                lock (audit)
                {
                    audit.Add(e.Message);
                }
            }
        };
        NeonSidekick.Diagnostics.DiagnosticLog.Emitted += capture;
        try
        {
            string output = await RunAsync();
            lock (audit)
            {
                return (output, [.. audit]);
            }
        }
        finally
        {
            NeonSidekick.Diagnostics.DiagnosticLog.Emitted -= capture;
        }
    }

    private static int AskedLines(List<string> audit, string lead) =>
        audit.Count(l => l.StartsWith(lead, StringComparison.Ordinal) && l.EndsWith("(asked).", StringComparison.Ordinal));

    private List<string> ToolResults() =>
        [.. _chat.Requests.SelectMany(r => r).SelectMany(m => m.Contents.OfType<FunctionResultContent>()).Select(r => r.Result?.ToString() ?? "").Distinct()];

    [Fact]
    public async Task BrowserControl_TheTools_AreOfferedOnlyUnderBrowserControl()
    {
        BrowserControlFixture(OpenLinksIn.BrowserWindow, [], ["hi"], "Hello.");
        await RunAsync();
        var names = _chat.Options[0]!.Tools!.Cast<AIFunction>().Select(t => t.Name).ToList();
        Assert.DoesNotContain(names, BrowserTools.Names.Contains);
    }

    [Fact]
    public async Task BrowserControl_UnderBrowserControl_TheyAreOffered_BeforeDownloadFile()
    {
        BrowserControlFixture(OpenLinksIn.BrowserControl, [], ["hi"], "Hello.");
        await RunAsync();
        var names = _chat.Options[0]!.Tools!.Cast<AIFunction>().Select(t => t.Name).ToList();
        Assert.All(BrowserTools.Names, n => Assert.Contains(n, names));
        Assert.True(names.IndexOf("browser_back") < names.IndexOf("download_file"));
    }

    [Fact]
    public async Task BrowserControl_WithNoDriver_TheToolsAreLeftOut()
    {
        BrowserControlFixture(OpenLinksIn.BrowserControl, [], ["hi"], "Hello.");
        _browserWindow = new FakeBrowserWindow();
        await RunAsync();
        Assert.DoesNotContain(_chat.Options[0]!.Tools!.Cast<AIFunction>().Select(t => t.Name), BrowserTools.Names.Contains);
    }

    [Fact]
    public async Task BrowserControl_ASessionAllow_CoversTheSitesNextClick_UntilNew()
    {
        var (_, driver) = BrowserControlFixture(OpenLinksIn.BrowserControl, [ForSession, Once], ["click it twice", "/new", "and again"], "Clicked.",
            ReadList(), Click(1), Click(1));
        _chat.Enqueue(FakeChatClient.Call("d0", "browser_click", new Dictionary<string, object?> { ["element"] = 1 }));
        _chat.EnqueueText("Again.");

        var (output, audit) = await RunBrowserAsync();

        Assert.Contains("the button ⟪Go⟫", output, StringComparison.Ordinal);   // the question names its target (2026-12-23)
        Assert.Contains(BrowserControlText.ActSessionRow, output, StringComparison.Ordinal);
        Assert.DoesNotContain(NeonSidekick.Camera.CameraText.AllowSessionRow, output, StringComparison.Ordinal);
        Assert.DoesNotContain(audit, line => line.Contains("⟪", StringComparison.Ordinal));   // the log never does
        Assert.Equal(2, AskedLines(audit, "Allowed acting on"));   // the first click, then after /new; never the second
        Assert.Equal(3, driver.Inputs.Count(i => i.Kind == Viewer.BrowserInputKind.Tap));
    }

    [Fact]
    public async Task BrowserControl_OnceAsksAgain_AndDenyIsTheModelsAnswer_SendingNothing()
    {
        var (_, driver) = BrowserControlFixture(OpenLinksIn.BrowserControl, [Once, Deny], ["click it twice"], "Stopped.", ReadList(), Click(1), Click(1));

        var (_, audit) = await RunBrowserAsync();

        Assert.Equal(1, AskedLines(audit, "Allowed acting on"));
        Assert.Contains(audit, l => l.StartsWith("Denied acting on", StringComparison.Ordinal));
        Assert.Single(driver.Inputs);
        Assert.Contains(ToolResults(), r => r.Contains(BrowserControlText.Denied, StringComparison.Ordinal));
    }

    [Fact]
    public async Task BrowserControl_OpenUrl_OpensWithoutTheKeyboard_WhileTheUsersOwnOpenTakesIt()
    {
        var (window, driver) = BrowserControlFixture(OpenLinksIn.BrowserControl, [], ["/browser " + PublicPage, "open it"], "Opened.", OpenUrl(PublicPage));

        await RunAsync();

        Assert.Equal([true, false], window.Activations);
        Assert.Contains(driver.Begins, u => u?.AbsoluteUri == PublicPage);
        string opened = Assert.Single(ToolResults(), r => r.StartsWith(BrowserControlText.PageMarker, StringComparison.Ordinal));
        Assert.Contains("[1] link ⟪More information⟫", opened, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BrowserControl_ALocalPage_AsksUnderInternet_AndItsSessionAnswerCoversActingThere()
    {
        const string local = "http://127.0.0.1:5173/";
        var (window, driver) = BrowserControlFixture(OpenLinksIn.BrowserControl, [ForSession], ["test my site"], "Done.", OpenUrl(local), Click(1));

        var (_, audit) = await RunBrowserAsync();

        Assert.Equal(1, AskedLines(audit, "Allowed "));   // the local page's ask alone: its Session answer covers the click
        Assert.Contains(audit, l => l.StartsWith("Allowed local 127.0.0.1 for the session", StringComparison.Ordinal));
        Assert.Equal([false], window.Activations);
        Assert.Single(driver.Inputs);
    }

    [Fact]
    public async Task BrowserControl_ALocalPageDenied_OpensNothing()
    {
        var (window, _) = BrowserControlFixture(OpenLinksIn.BrowserControl, [Deny], ["test my site"], "Stopped.", OpenUrl("http://127.0.0.1:5173/"));

        await RunAsync();

        Assert.Empty(window.Activations);
        Assert.Empty(_openedUrls);
        Assert.Contains(ToolResults(), r => r.Contains(BrowserControlText.Denied, StringComparison.Ordinal));
    }

    /// <summary>
    /// Take over (2026-12-23, the drive plan's Item #5): the rest of the reply's browser calls are refused without a question, the transcript says so
    /// in one line, and the next message may drive again through the user's-page question.
    /// </summary>
    [Fact]
    public async Task BrowserControl_TakenOver_HoldsForTheReply_AndTheNextMessageAsksAboutTheUsersPage()
    {
        var (_, driver) = BrowserControlFixture(OpenLinksIn.BrowserControl, [ForSession, Deny], ["click it", "look again"], "Stopped.",
            ReadList(), Click(1), Click(1), OpenUrl("https://example.org/"));
        _chat.Enqueue(FakeChatClient.Call("d0", "browser_read", new Dictionary<string, object?>()));
        _chat.EnqueueText("Not then.");
        var step = driver.Sent!;
        driver.Sent = () =>
        {
            step();
            if (driver.Inputs.Count == 1 && !_browserTaken)
            {
                _browserTaken = true;
                driver.Stop(Viewer.BrowserDriveStop.TakenOver);
            }
        };

        var (output, audit) = await RunBrowserAsync();

        Assert.Equal(1, CountOf(output, "You took over the Browser window"));
        Assert.Single(driver.Inputs);
        Assert.Equal(PublicPage, driver.Url);
        Assert.Contains(ToolResults(), r => r == BrowserControlText.TakenOver);
        Assert.Contains(audit, l => l.StartsWith("Denied the user's page on", StringComparison.Ordinal));
        Assert.DoesNotContain(audit, l => l.Contains("example.org", StringComparison.Ordinal));
    }

    /// <summary>A video the model plays keeps out of a window taken over in the same reply (Item #5): the default browser has it, with why; the user's own play goes on.</summary>
    [Fact]
    public async Task BrowserControl_TakenOver_AModelsVideoGoesToTheDefaultBrowser()
    {
        YouTubeFixture(key: false);
        (string, Dictionary<string, object?>) play = (YouTubePlayTool.ToolName, new() { [YouTubePlayTool.VideoArgument] = BunnyId });
        var (window, driver) = BrowserControlFixture(OpenLinksIn.BrowserControl, [Once], ["play it", "/youtube play " + BunnyId], "Played.", ReadList(), Click(1), play);
        _settings.Update(d => { d.YouTubeTools = true; d.YouTubeOpenLinksIn = NeonSidekick.YouTube.YouTubeOpenLinksIn.BrowserWindow; });
        var step = driver.Sent!;
        driver.Sent = () => { step(); driver.Stop(Viewer.BrowserDriveStop.TakenOver); };

        await RunAsync();

        Assert.Equal(NeonSidekick.YouTube.YouTubeIds.WatchUrl(BunnyId), Assert.Single(_openedUrls));
        Assert.Contains(ToolResults(), r => r.Contains(BrowserControlText.TakenOverReason, StringComparison.Ordinal));
        Assert.Single(window.Browses);   // the user's own, in the next turn
    }

    /// <summary>Reading a site's data has its own question and its own session answer (Item #11): neither covers a click, nor a click it.</summary>
    [Fact]
    public async Task BrowserControl_FetchAsksApartFromActing()
    {
        (string, Dictionary<string, object?>) fetch = ("browser_fetch", new() { ["url"] = "/api/orders?page=1" });
        var (_, driver) = BrowserControlFixture(OpenLinksIn.BrowserControl, [ForSession, ForSession, Once], ["read the data", "/new", "again"], "Read.", ReadList(), fetch, fetch, Click(1), fetch);
        driver.Answer = s =>
        {
            if (!s.Contains("__neonFetch", StringComparison.Ordinal))
            {
                return null;
            }

            driver.Sent!();   // the waits between looks, and between two reads
            return """{"s":200,"t":"application/json","u":"https://example.com/api/orders?page=1","b":"{\"total\":500}"}""";
        };
        _chat.Enqueue(FakeChatClient.Call("d0", "browser_fetch", new Dictionary<string, object?> { ["url"] = "/api/orders?page=1" }));
        _chat.EnqueueText("Again.");

        var (output, audit) = await RunBrowserAsync();

        Assert.Contains("First: ⟪/api/orders?page=1⟫", output, StringComparison.Ordinal);
        Assert.Equal(2, AskedLines(audit, "Allowed reading data from"));   // for the session, then after /new
        Assert.Equal(1, AskedLines(audit, "Allowed acting on"));
        Assert.Equal(4, audit.Count(l => l == BrowserRecordText.AuditFetched("example.com")));
        Assert.DoesNotContain(audit, l => l.Contains("orders", StringComparison.Ordinal));
        Assert.Contains(ToolResults(), r => r.Contains("\"total\":500", StringComparison.Ordinal));
    }

    private bool _browserTaken;

    /// <summary>
    /// "Once" on the user's own page lasts until the reply ends (Item #6): several calls ask nothing more, the first click still asks about the site,
    /// and the next message asks about the page again.
    /// </summary>
    [Fact]
    public async Task BrowserControl_TheUsersPageOnce_LastsTheReply_AndNeverStandsInForTheActsQuestion()
    {
        var (_, driver) = BrowserControlFixture(OpenLinksIn.BrowserControl, [Once, Once, Once], ["use my page", "again"], "Done.", ReadList(), ReadList(), Click(1), ReadList());
        driver.OpenedByModel = false;
        driver.KeptPage = PublicPage;
        _chat.Enqueue(FakeChatClient.Call("d0", "browser_read", new Dictionary<string, object?>()));
        _chat.EnqueueText("Again.");

        var (output, audit) = await RunBrowserAsync();

        Assert.Contains(BrowserControlText.TakeOnceRow, output, StringComparison.Ordinal);
        Assert.Equal(2, AskedLines(audit, "Allowed the user's page on"));
        Assert.Equal(1, AskedLines(audit, "Allowed acting on"));
        Assert.Single(driver.Inputs);
        Assert.Equal(PublicPage, driver.KeptPage);   // lent until the reply ends, not given (2026-12-24, the user's call)
    }

    /// <summary>The session's answer gives the page to the model, so an open over it asks nothing more.</summary>
    [Fact]
    public async Task BrowserControl_TheUsersPageForTheSession_IsGivenUp()
    {
        var (_, driver) = BrowserControlFixture(OpenLinksIn.BrowserControl, [ForSession], ["use my page"], "Done.", ReadList());
        driver.OpenedByModel = false;
        driver.KeptPage = PublicPage;
        await RunBrowserAsync();
        Assert.Null(driver.KeptPage);
    }

    /// <summary>
    /// While the user keeps a page they took over, what the model opens undriven goes to the default browser with the reason (2026-12-24, the user's
    /// call): a video, and a link under browser-window. The user's own play goes on.
    /// </summary>
    [Fact]
    public async Task BrowserControl_AKeptPage_SendsAVideoAndAPlainLink_ToTheDefaultBrowser()
    {
        YouTubeFixture(key: false);
        (string, Dictionary<string, object?>) play = (YouTubePlayTool.ToolName, new() { [YouTubePlayTool.VideoArgument] = BunnyId });
        var (window, driver) = BrowserControlFixture(OpenLinksIn.BrowserWindow, [], ["play it", "/youtube play " + BunnyId], "Played.", play, OpenUrl("https://example.org/"));
        _settings.Update(d => { d.YouTubeTools = true; d.YouTubeOpenLinksIn = NeonSidekick.YouTube.YouTubeOpenLinksIn.BrowserWindow; });
        driver.KeptPage = PublicPage;

        await RunAsync();

        Assert.Equal([NeonSidekick.YouTube.YouTubeIds.WatchUrl(BunnyId), "https://example.org/"], _openedUrls);
        Assert.Equal(2, ToolResults().Count(r => r.Contains(BrowserControlText.KeepingPage, StringComparison.Ordinal)));
        Assert.Single(window.Browses);
        Assert.Equal(PublicPage, driver.KeptPage);
    }

    /// <summary>
    /// A recorded answer from the LAN asks under internet, for reading alone (2026-12-24, the review's #11): its session answer covers the next read,
    /// never a click there.
    /// </summary>
    [Fact]
    public async Task BrowserControl_AnAnswerFromTheLan_AsksToReadIt()
    {
        (string, Dictionary<string, object?>) response = ("browser_response", new() { ["request"] = 1 });
        var (_, driver) = BrowserControlFixture(OpenLinksIn.BrowserControl, [ForSession, Deny], ["what did it get", "/new", "again"], "Read.", response, response);
        driver.Body = _ => new Viewer.BrowserBody(new Viewer.BrowserRequest(1, "GET", "http://192.168.1.20/status", "Fetch") { Mime = "application/json" }, "{\"total\":500}", false, Viewer.BrowserBodyMiss.None);
        _chat.Enqueue(FakeChatClient.Call("d0", "browser_response", new Dictionary<string, object?> { ["request"] = 1 }));
        _chat.EnqueueText("Again.");

        var (output, audit) = await RunBrowserAsync();

        Assert.Contains("Let the model read what this page got from ⟪192.168.1.20⟫", output, StringComparison.Ordinal);
        Assert.Equal(1, AskedLines(audit, "Allowed reading data from 192.168.1.20"));
        Assert.Contains(audit, l => l.StartsWith("Denied reading data from 192.168.1.20", StringComparison.Ordinal));
        Assert.Contains(ToolResults(), r => r.Contains("\"total\":500", StringComparison.Ordinal));
        Assert.Contains(ToolResults(), r => r.StartsWith("Not shown: ", StringComparison.Ordinal));
        Assert.DoesNotContain(audit, l => l.Contains("acting", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BrowserControl_OpeningOverATakenPage_Asks(bool yes)
    {
        var (window, driver) = BrowserControlFixture(OpenLinksIn.BrowserControl, [yes ? SayYes : [Keys.Escape]], ["open it"], "Done.", OpenUrl("https://example.org/"));
        driver.OpenedByModel = false;
        driver.KeptPage = PublicPage;

        var (output, _) = await RunBrowserAsync();

        Assert.Contains("over the page you took over", output, StringComparison.Ordinal);
        Assert.Equal(yes ? 1 : 0, window.Activations.Count);
        Assert.Empty(_openedUrls);
        Assert.Equal(yes ? null : PublicPage, driver.KeptPage);
        if (!yes)
        {
            Assert.Contains(ToolResults(), r => r.Contains(BrowserControlText.KeepingPage, StringComparison.Ordinal));
        }
    }

    private string FilesFolder => Path.Combine(_dir, "profiles", "neon", "files");

    private static string[] BrowserShotsUnder(string folder) =>
        Directory.Exists(folder) ? Directory.GetFiles(folder, BrowserControlText.ShotStem + "*", SearchOption.AllDirectories) : [];

    [Fact]
    public async Task BrowserControl_AScreenshot_IsSavedAsTheScreensAre()
    {
        BrowserControlFixture(OpenLinksIn.BrowserControl, [], ["look at it"], "Seen.", ("browser_screenshot", new()));

        await RunAsync();

        Assert.Single(BrowserShotsUnder(ScreenFolder));   // beside screen_capture's (2026-12-10, the user's catch), never in the working folder
        Assert.Empty(BrowserShotsUnder(FilesFolder));
        Assert.Contains(_chat.Requests.Last().SelectMany(m => m.Contents), c => c is DataContent { MediaType: "image/jpeg" });
    }

    [Fact]
    public async Task BrowserControl_AScreenshot_InAPrivateConversation_IsATempFile_GoneAtItsEnd()
    {
        string[] before = BrowserShotsUnder(ChatScreen.PictureTempFolder);
        BrowserControlFixture(OpenLinksIn.BrowserControl, [], ["/private on", "look at it"], "Seen.", ("browser_screenshot", new()));

        var (_, audit) = await RunBrowserAsync();

        Assert.DoesNotContain(audit, l => l.Contains("not saved", StringComparison.Ordinal));

        Assert.Empty(BrowserShotsUnder(FilesFolder));
        Assert.Empty(BrowserShotsUnder(ScreenFolder));
        Assert.Contains(_chat.Requests.Last().SelectMany(m => m.Contents), c => c is DataContent { MediaType: "image/jpeg" });
        Assert.Equal(before, BrowserShotsUnder(ChatScreen.PictureTempFolder));   // written there, and deleted at the exit's private end
    }

    /// <summary>
    /// The Offered tab marks the <c>browser_*</c> tools it can't offer (2026-12-13, the user's question): dim with the first reason, their own
    /// switch still on; bright with no note under <c>browser-control</c>.
    /// </summary>
    [Theory]
    [InlineData(OpenLinksIn.BrowserWindow, true)]
    [InlineData(OpenLinksIn.DefaultBrowser, true)]
    [InlineData(OpenLinksIn.BrowserControl, false)]
    public async Task ToolsOffered_NotesTheBrowserTools_UnlessBrowserControl(string openLinksIn, bool noted)
    {
        _browserWindow = new FakeBrowserWindow { Driver = new FakeBrowserDriver() };
        _settings.Update(d => { d.TtsOutput = false; d.WebTools = true; d.WebOpenLinksIn = openLinksIn; });
        _console.Profile.Height = 400;
        _console.Profile.Width = 400;
        _geometry = new ScreenGeometry(() => null);
        PushLine("/tools");
        _console.Input.PushKey(Keys.Escape);
        PushLine("/exit");

        string output = await RunAsync();

        string note = "not offered: " + Help.HelpToolCatalog.NeedReason(SettingsField.WebOpenLinksIn);
        Assert.Contains(BrowserTools.Names[0], output);
        Assert.Equal(noted, output.Contains(note, StringComparison.Ordinal));
        Assert.Matches("── Web · 1[0-9] ", output);   // the heading keeps its plain count
    }
}

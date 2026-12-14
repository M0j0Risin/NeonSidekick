using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.Web;

namespace NeonSidekick.Tests;

/// <summary>
/// The model driving the Browser window, on the screen (2026-12-09, the twinkling-stream plan's Items #1-#3): the seven tools offered only
/// under <i>Web › Browser open</i> <c>browser-control</c> with a driver and the pane; the per-site act ask (once, for the session, deny),
/// forgotten on <c>/new</c>; a local page's ask under <c>internet</c>, whose Session answer also covers acting there; <c>open_url</c> opening
/// without taking the keyboard while the user's own opens still do.
/// </summary>
public partial class ChatScreenTests
{
    private const string PublicPage = "https://example.com/";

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
        string[] titles = [BrowserControlText.ActTitle, BrowserControlText.LocalTitle, BrowserControlText.TakeTitle];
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
    public async Task BrowserControl_TheSevenTools_AreOfferedOnlyUnderBrowserControl()
    {
        BrowserControlFixture(OpenLinksIn.BrowserWindow, [], ["hi"], "Hello.");
        await RunAsync();
        var names = _chat.Options[0]!.Tools!.Cast<AIFunction>().Select(t => t.Name).ToList();
        Assert.DoesNotContain(names, BrowserTools.Names.Contains);
    }

    [Fact]
    public async Task BrowserControl_UnderBrowserControl_TheSevenAreOffered_BeforeDownloadFile()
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

        var (_, audit) = await RunBrowserAsync();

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

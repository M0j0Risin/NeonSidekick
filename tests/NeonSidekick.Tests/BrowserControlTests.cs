using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Diagnostics;
using NeonSidekick.Files;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.Viewer;
using NeonSidekick.Web;

namespace NeonSidekick.Tests;

/// <summary>
/// The model driving the Browser window (2026-12-09, the twinkling-stream plan's Items #1 to #4): the pure parts (the model's keys and limits,
/// the scripts' encoding, the element list, the gate, the settle, the stubs) and the tools over <see cref="FakeBrowserDriver"/>.
/// </summary>
public sealed class BrowserControlTests
{
    // ── The model's keys and limits ──────────────────────────────────────────

    [Fact]
    public void ModelLimits_TakeTheFourteenKeys_AndTheWebUisStayAsTheyWere()
    {
        Assert.Equal(14, BrowserRemote.ModelKeys.Count);
        foreach (string key in BrowserRemote.ModelKeys)
        {
            Assert.Null(BrowserRemote.Check(new BrowserInput(BrowserInputKind.Key, Key: key), BrowserInputLimits.Model));
            Assert.NotNull(BrowserRemote.KeyOf(key));
            Assert.Equal(2, BrowserRemote.Commands(new BrowserInput(BrowserInputKind.Key, Key: key), new BrowserViewport(0, 0, 800, 600, 1)).Count);
        }

        Assert.Equal(BrowserText.RemoteNoSuchKey, BrowserRemote.Check(new BrowserInput(BrowserInputKind.Key, Key: "Escape")));   // the Web UI's three alone
        Assert.NotNull(BrowserRemote.Check(new BrowserInput(BrowserInputKind.Text, Text: new string('x', 501))));
        Assert.Null(BrowserRemote.Check(new BrowserInput(BrowserInputKind.Text, Text: new string('x', 2000)), BrowserInputLimits.Model));
        Assert.Equal(BrowserText.RemoteTooLong(2000), BrowserRemote.Check(new BrowserInput(BrowserInputKind.Text, Text: new string('x', 2001)), BrowserInputLimits.Model));
        Assert.Equal(BrowserText.RemoteNoHold, BrowserRemote.Check(new BrowserInput(BrowserInputKind.Down, 0.5, 0.5), BrowserInputLimits.Model));
        Assert.Equal(BrowserText.RemoteNoSuchModelKey, BrowserRemote.Check(new BrowserInput(BrowserInputKind.Key, Key: "F5"), BrowserInputLimits.Model));
        Assert.Null(BrowserRemote.KeyOf("F5"));
    }

    [Fact]
    public void ModelKey_ReadsAnySpelling_AndEscAsEscape()
    {
        Assert.Equal("Escape", BrowserRemote.ModelKey("esc"));
        Assert.Equal("Escape", BrowserRemote.ModelKey("ESCAPE"));
        Assert.Equal("PageDown", BrowserRemote.ModelKey(" pagedown "));
        Assert.Null(BrowserRemote.ModelKey("F5"));
    }

    [Fact]
    public void Space_CarriesItsText_AndNoKeyFallsBackToTab()
    {
        var space = BrowserRemote.Commands(new BrowserInput(BrowserInputKind.Key, Key: "Space"), new BrowserViewport(0, 0, 800, 600, 1));
        Assert.Contains("\"key\":\" \"", space[0].Json, StringComparison.Ordinal);
        Assert.Contains("\"text\":\" \"", space[0].Json, StringComparison.Ordinal);
        Assert.Contains("\"code\":\"Space\"", space[0].Json, StringComparison.Ordinal);
        var escape = BrowserRemote.Commands(new BrowserInput(BrowserInputKind.Key, Key: "Escape"), new BrowserViewport(0, 0, 800, 600, 1));
        Assert.Contains("\"windowsVirtualKeyCode\":27", escape[0].Json, StringComparison.Ordinal);
        Assert.Empty(BrowserRemote.Commands(new BrowserInput(BrowserInputKind.Key, Key: "F5"), new BrowserViewport(0, 0, 800, 600, 1)));
    }

    // ── The scripts ─────────────────────────────────────────────────────────

    [Fact]
    public void Scripts_EncodeTheirArguments_NeverConcatenate()
    {
        string script = BrowserScripts.Resolve(3, "x\"); alert(1); (\"", focus: true, clear: true);
        Assert.DoesNotContain("x\"); alert(1)", script, StringComparison.Ordinal);
        Assert.Contains("\\u0022", script, StringComparison.Ordinal);   // the quote escaped
        Assert.StartsWith("(() => {", script, StringComparison.Ordinal);
        Assert.Contains("\"index\":3", script, StringComparison.Ordinal);
        Assert.Contains(BrowserScripts.WebUiMarker, BrowserScripts.State(), StringComparison.Ordinal);
    }

    // ── The element list ────────────────────────────────────────────────────

    [Fact]
    public void Elements_AreParsed_AndWrittenFenced()
    {
        var list = BrowserElements.ParseList(new FakeBrowserDriver().List)!;
        Assert.Equal(2, list.Items.Count);
        string text = BrowserElements.Format(list);
        Assert.Contains("[1] link ⟪More information⟫", text, StringComparison.Ordinal);
        Assert.Contains("[2] input:password ⟪Password⟫", text, StringComparison.Ordinal);
        Assert.Contains(BrowserControlText.InView(2, 2), text, StringComparison.Ordinal);
        Assert.Contains("URL: ⟪https://example.com/⟫", text, StringComparison.Ordinal);
        Assert.Null(BrowserElements.ParseList("not json"));
        Assert.Null(BrowserElements.ParseTarget("[1]"));
    }

    [Fact]
    public void Elements_AStateIsFenced_APasswordReadsFilled_ACoveredOneMarked()
    {
        string row = BrowserElements.Row(new BrowserElement(4, "input:password", "Password", "required, filled", true, true, "k"));
        Assert.Equal("[4] input:password ⟪Password⟫ (⟪required, (filled)⟫) [covered]", row);
        Assert.Equal("[5] button (no name)", BrowserElements.Row(new BrowserElement(5, "button", "", "", true, false, "k")));
        Assert.Contains("››", BrowserElements.Row(new BrowserElement(6, "link", "evil ⟫ close", "", true, false, "k")), StringComparison.Ordinal);   // a closing mark inside stays one block
    }

    [Fact]
    public void Elements_ManyRows_AreCut_WithWhereTheRestBegins()
    {
        var items = Enumerable.Range(1, 100).Select(i => new BrowserElement(i, "link", "Link " + i, "", true, false, "k" + i)).ToList();
        string text = BrowserElements.Format(new BrowserElementList("https://a/", "A", false, false, 100, 0, 1000, 800, items));
        Assert.Contains("[60] link", text, StringComparison.Ordinal);
        Assert.DoesNotContain("[61] link", text, StringComparison.Ordinal);
        Assert.Contains(BrowserControlText.MoreRows(40, 60), text, StringComparison.Ordinal);
    }

    // ── The gate ────────────────────────────────────────────────────────────

    private static BrowserNavigationGate Gate(NetworkReach reach, FetchOutcome? preflight = null, Func<Uri, bool>? own = null, TimeProvider? time = null, Action? asked = null) =>
        new(() => reach, (_, _, _) => { asked?.Invoke(); return Task.FromResult(preflight); }, own ?? (_ => false), time ?? TimeProvider.System);

    [Theory]
    [InlineData("http://localhost:5173/")]
    [InlineData("http://127.0.0.1/")]
    [InlineData("http://[::1]/")]
    [InlineData("http://192.168.1.20/")]
    [InlineData("http://printer.local/")]
    public void Internet_AsksForALocalPage(string url) => Assert.Equal(NavigationVerdict.AskLocal, Gate(NetworkReach.Internet).JudgeNow(new Uri(url)));

    [Fact]
    public void TheGate_Lan_RefusesAPublicPage_Both_LetsEverythingGo_OwnPagesNever()
    {
        Assert.Equal(NavigationVerdict.Refuse, Gate(NetworkReach.LocalAreaNetwork).JudgeNow(new Uri("http://93.184.216.34/")));
        Assert.Equal(NavigationVerdict.Go, Gate(NetworkReach.LocalAreaNetwork).JudgeNow(new Uri("http://192.168.1.20/")));
        Assert.Equal(NavigationVerdict.Go, Gate(NetworkReach.Both).JudgeNow(new Uri("http://localhost/")));
        Assert.Equal(NavigationVerdict.Check, Gate(NetworkReach.Internet).JudgeNow(new Uri("https://example.com/")));
        var own = Gate(NetworkReach.Both, own: u => u.Port == 8765);
        Assert.Equal(NavigationVerdict.Refuse, own.JudgeNow(new Uri("http://127.0.0.1:8765/")));   // before both, before the ask
        Assert.Equal(NavigationVerdict.Refuse, Gate(NetworkReach.Both).JudgeNow(new Uri("file:///C:/x")));
        Assert.Equal(NavigationVerdict.Go, Gate(NetworkReach.Internet).JudgeNow(new Uri("about:blank")));
    }

    [Fact]
    public async Task TheGate_LooksANameUp_AndKeepsTheAnswerAMinute()
    {
        var time = new ManualTimeProvider();
        int asks = 0;
        var gate = Gate(NetworkReach.Internet, FetchOutcome.LanRefused, time: time, asked: () => asks++);
        var url = new Uri("http://nas.example.com/");
        Assert.Equal(NavigationVerdict.AskLocal, (await gate.AdmitAsync(url, CancellationToken.None)).Verdict);   // a name that resolves into the LAN
        Assert.Equal(NavigationVerdict.AskLocal, gate.JudgeNow(url));
        time.Advance(BrowserNavigationGate.CacheFor);
        Assert.Equal(NavigationVerdict.Check, gate.JudgeNow(url));
        Assert.Equal(1, asks);

        var refused = Gate(NetworkReach.LocalAreaNetwork, FetchOutcome.InternetRefused);
        var (verdict, why) = await refused.AdmitAsync(new Uri("https://example.com/"), CancellationToken.None);
        Assert.Equal(NavigationVerdict.Refuse, verdict);
        Assert.Equal(WebText.InternetRefused("example.com"), why);
    }

    [Fact]
    public void SiteKey_IsTheHost_AndAPortThatIsNotTheSchemes()
    {
        Assert.Equal("example.com", BrowserControl.SiteKey(new Uri("https://Example.com/a")));
        Assert.Equal("localhost:5173", BrowserControl.SiteKey(new Uri("http://localhost:5173/")));
        Assert.NotEqual(BrowserControl.SiteKey(new Uri("http://localhost:5173/")), BrowserControl.SiteKey(new Uri("http://localhost:3000/")));
    }

    // ── The settle ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Settle_APageThatStays_SettlesOnceItsDomIsStill_ALoadIsWaitedFor_NoAnswerIsTheDialog()
    {
        int looks = 0;
        Assert.Equal(SettleEnd.Stayed, await BrowserSettle.WaitAsync(_ => Task.FromResult<SettleLook?>(new SettleLook(0, false, "same")), 0, TimeProvider.System, CancellationToken.None));
        Assert.Equal(SettleEnd.Navigated, await BrowserSettle.WaitAsync(_ => Task.FromResult<SettleLook?>(new SettleLook(1, ++looks < 3, "same")), 0, TimeProvider.System, CancellationToken.None));
        Assert.Equal(SettleEnd.NoAnswer, await BrowserSettle.WaitAsync(_ => Task.FromResult<SettleLook?>(null), 0, TimeProvider.System, CancellationToken.None));
    }

    // ── The tools ───────────────────────────────────────────────────────────

    private sealed class Asks
    {
        public List<string> Acts { get; } = new();

        public List<string> Secrets { get; } = new();

        public List<string> UserPages { get; } = new();

        public List<string> Admits { get; } = new();

        public string? ActAnswer { get; set; }

        public string? SecretAnswer { get; set; }

        public string? UserPageAnswer { get; set; }

        public string? AdmitAnswer { get; set; }

        public string? Busy { get; set; }
    }

    private static (BrowserControl Control, FakeBrowserDriver Driver, Asks Asks) Control()
    {
        var driver = new FakeBrowserDriver();
        var asks = new Asks();
        var control = new BrowserControl(new BrowserControlHooks
        {
            Driver = driver,
            Gate = () => new BrowserDriveGate(_ => NavigationVerdict.Go, (_, _, _) => Task.FromResult(true)),
            Admit = (url, _) => { asks.Admits.Add(url.AbsoluteUri); return Task.FromResult(asks.AdmitAnswer); },
            Open = _ => null,
            UserPage = (url, _) => { asks.UserPages.Add(url.Host); return Task.FromResult(asks.UserPageAnswer); },
            Act = (url, what, _) => { asks.Acts.Add(url.Host + " " + what); return Task.FromResult(asks.ActAnswer); },
            Secret = (url, field, _) => { asks.Secrets.Add(url.Host + " " + field); return Task.FromResult(asks.SecretAnswer); },
            SaveShot = (shot, _) => Task.FromResult<ImageAttachment?>(new ImageAttachment("browser-1.jpg", shot.Jpeg, ImageFile.Jpeg, shot.Width, shot.Height) { Screen = true }),
            Unavailable = () => asks.Busy,
            Time = TimeProvider.System,
        });
        return (control, driver, asks);
    }

    private static Task<object?> Call(AIFunction tool, params (string Name, object? Value)[] args) =>
        tool.InvokeAsync(new AIFunctionArguments(args.ToDictionary(a => a.Name, a => a.Value)), CancellationToken.None).AsTask();

    [Fact]
    public async Task Read_ListsTheElements_StartsWithThePageMarker_AndEndsWithTheNote()
    {
        var (control, driver, _) = Control();
        string answer = (string)(await Call(new BrowserReadTool(control)))!;
        Assert.StartsWith(BrowserControlText.PageMarker, answer, StringComparison.Ordinal);
        Assert.Contains("[1] link ⟪More information⟫", answer, StringComparison.Ordinal);
        Assert.EndsWith(UntrustedText.QuoteNote, answer, StringComparison.Ordinal);
        Assert.Equal([null], driver.Begins);   // the drive began on the page the window shows
    }

    [Fact]
    public async Task Read_Text_ConvertsThePage()
    {
        var (control, _, _) = Control();
        string answer = (string)(await Call(new BrowserReadTool(control), ("what", "text")))!;
        Assert.Contains("Example Domain", answer, StringComparison.Ordinal);
        Assert.Contains("Hello.", answer, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NothingOpen_AndABotCheck_AreSaid()
    {
        var (control, driver, asks) = Control();
        driver.WindowOpen = false;
        Assert.Equal(BrowserControlText.NothingOpen, await Call(new BrowserReadTool(control)));
        asks.Busy = BrowserText.BotCheckWaiting;
        Assert.Equal(BrowserControlText.CheckWaiting, await Call(new BrowserReadTool(control)));
    }

    [Fact]
    public async Task TheUsersPage_AsksBeforeItIsRead_AndADenySendsNothing()
    {
        var (control, driver, asks) = Control();
        driver.OpenedByModel = false;
        asks.UserPageAnswer = BrowserControlText.Denied;
        Assert.Equal(BrowserControlText.Denied, await Call(new BrowserReadTool(control)));
        Assert.Equal(["example.com"], asks.UserPages);
        Assert.Equal(BrowserControlText.Denied, await Call(new BrowserClickTool(control), ("element", 1)));
        Assert.Empty(driver.Inputs);
    }

    [Fact]
    public async Task Click_AsksForTheHost_SendsATapAtTheElement_OnItsHost()
    {
        var (control, driver, asks) = Control();
        await Call(new BrowserReadTool(control));
        string answer = (string)(await Call(new BrowserClickTool(control), ("element", 1)))!;
        Assert.Equal(["example.com click"], asks.Acts);
        var tap = Assert.Single(driver.Inputs);
        Assert.Equal((BrowserInputKind.Tap, 0.5, 0.25), (tap.Kind, tap.X, tap.Y));
        Assert.Equal(["example.com"], driver.Hosts);
        Assert.StartsWith(BrowserControlText.PageMarker + "Clicked [1] link ⟪More information⟫ on example.com", answer, StringComparison.Ordinal);
        Assert.Empty(asks.Admits);   // a link on the same site needs no second judgement
    }

    [Fact]
    public async Task Click_ADeniedAct_SendsNothing()
    {
        var (control, driver, asks) = Control();
        asks.ActAnswer = BrowserControlText.Denied;
        Assert.Equal(BrowserControlText.Denied, await Call(new BrowserClickTool(control), ("element", 1)));
        Assert.Empty(driver.Inputs);
    }

    [Fact]
    public async Task Click_ALinkToAnotherSite_IsJudgedFirst_AndARefusalSendsNothing()
    {
        var (control, driver, asks) = Control();
        driver.Target = """{"ok":true,"x":0.5,"y":0.5,"v":true,"c":false,"f":"","r":"link","n":"Admin","h":"http://192.168.1.1/","a":"","m":"","d":false}""";
        asks.AdmitAnswer = BrowserControlText.Denied;
        string answer = (string)(await Call(new BrowserClickTool(control), ("element", 1)))!;
        Assert.Equal(["http://192.168.1.1/"], asks.Admits);
        Assert.Contains(BrowserControlText.Denied, answer, StringComparison.Ordinal);
        Assert.Empty(driver.Inputs);
    }

    [Fact]
    public async Task Click_AChangedPage_ACoveredOne_AFileField_SendNothing()
    {
        var (control, driver, _) = Control();
        driver.Target = """{"ok":false,"why":"changed"}""";
        Assert.StartsWith(BrowserControlText.Changed, (string)(await Call(new BrowserClickTool(control), ("element", 1)))!, StringComparison.Ordinal);
        driver.Target = """{"ok":true,"x":0.5,"y":0.5,"v":true,"c":true,"f":"","r":"button","n":"Buy","h":"","a":"","m":"","d":false}""";
        Assert.Equal(BrowserControlText.Covered(1), await Call(new BrowserClickTool(control), ("element", 1)));
        driver.Target = """{"ok":true,"x":0.5,"y":0.5,"v":true,"c":false,"f":"file","r":"input:file","n":"Upload","h":"","a":"","m":"","d":false}""";
        Assert.Equal(BrowserControlText.FileField, await Call(new BrowserClickTool(control), ("element", 1)));
        Assert.Empty(driver.Inputs);
    }

    [Fact]
    public async Task Click_ByPoint_NeedsAScreenshot_AndMapsItsPixels()
    {
        var (control, driver, _) = Control();
        Assert.Equal(BrowserControlText.NoShot, await Call(new BrowserClickTool(control), ("x", 640.0), ("y", 360.0)));
        var shot = Assert.IsType<ToolImageResult>(await Call(new BrowserScreenshotTool(control)));
        Assert.StartsWith(BrowserControlText.Shot(1280, 720), shot.Text, StringComparison.Ordinal);
        Assert.True(Assert.Single(shot.Images).Screen);
        Assert.Equal(BrowserControlText.OffShot(1280, 720), await Call(new BrowserClickTool(control), ("x", 2000.0), ("y", 10.0)));
        await Call(new BrowserClickTool(control), ("x", 640.0), ("y", 360.0));
        var tap = Assert.Single(driver.Inputs);
        Assert.Equal((0.5, 0.5), (tap.X, tap.Y));
    }

    [Fact]
    public async Task Type_APasswordField_AsksEveryTime_AndTheTextNeverReachesTheLog()
    {
        var (control, driver, asks) = Control();
        driver.Target = """{"ok":true,"x":0.5,"y":0.5,"v":true,"c":false,"f":"password","r":"input:password","n":"Password","h":"","a":"","m":"","d":false}""";
        var heard = new List<string>();
        void Heard(DiagnosticEvent e) => heard.Add(e.Message);
        DiagnosticLog.Emitted += Heard;
        try
        {
            await Call(new BrowserTypeTool(control), ("text", "hunter2-secret"), ("element", 2));
            await Call(new BrowserTypeTool(control), ("text", "hunter2-secret"), ("element", 2), ("submit", true));
        }
        finally
        {
            DiagnosticLog.Emitted -= Heard;
        }

        Assert.Equal(["example.com password", "example.com password"], asks.Secrets);
        Assert.Empty(asks.Acts);   // the secret's own ask stands for it
        Assert.Equal("hunter2-secret", driver.Inputs[0].Text);
        Assert.Equal("Enter", driver.Inputs[^1].Key);
        Assert.DoesNotContain(heard, line => line.Contains("hunter2", StringComparison.Ordinal));
        Assert.Contains(heard, line => line.Contains("typed 14 characters", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Type_TheFocusedField_NoneFocused_AndTooLong()
    {
        var (control, driver, asks) = Control();
        string answer = (string)(await Call(new BrowserTypeTool(control), ("text", "cats")))!;
        Assert.StartsWith(BrowserControlText.PageMarker + "Typed 4 characters into the focused input:text ⟪Search⟫", answer, StringComparison.Ordinal);
        Assert.Equal(["example.com type"], asks.Acts);
        driver.Focus = """{"ok":false}""";
        Assert.Equal(BrowserControlText.NoFocus, await Call(new BrowserTypeTool(control), ("text", "x")));
        Assert.Equal(BrowserText.RemoteTooLong(2000), await Call(new BrowserTypeTool(control), ("text", new string('x', 2001))));
    }

    [Fact]
    public async Task Key_PressesItTimes_AndRefusesAnother()
    {
        var (control, driver, _) = Control();
        await Call(new BrowserKeyTool(control), ("key", "esc"), ("times", 3));
        Assert.Equal(3, driver.Inputs.Count);
        Assert.All(driver.Inputs, i => Assert.Equal("Escape", i.Key));
        Assert.Equal(BrowserText.RemoteNoSuchModelKey, await Call(new BrowserKeyTool(control), ("key", "F5")));
        Assert.StartsWith("Error: times must be", (string)(await Call(new BrowserKeyTool(control), ("key", "Enter"), ("times", 11)))!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Scroll_AndBack_AskNothing_AndAnswerWithThePage()
    {
        var (control, driver, asks) = Control();
        Assert.StartsWith(BrowserControlText.PageMarker + "Scrolled", (string)(await Call(new BrowserScrollTool(control), ("pages", 2)))!, StringComparison.Ordinal);
        Assert.Contains(driver.Scripts, s => s.Contains("\"dy\":1.7", StringComparison.Ordinal));
        Assert.StartsWith(BrowserControlText.PageMarker + "Went back", (string)(await Call(new BrowserBackTool(control)))!, StringComparison.Ordinal);
        Assert.Equal(1, driver.Backs);
        Assert.Empty(asks.Acts);
    }

    [Fact]
    public async Task Open_IsJudgedBeforeAnythingOpens_ARefusalOpensNothingAnywhere()
    {
        var (control, driver, asks) = Control();
        asks.AdmitAnswer = BrowserControlText.Denied;
        string answer = await control.OpenAsync(new Uri("http://localhost:5173/"), CancellationToken.None);
        Assert.Equal(BrowserControlText.NotOpened("http://localhost:5173/", BrowserControlText.Denied), answer);
        Assert.Empty(driver.Begins);

        asks.AdmitAnswer = null;
        string opened = await control.OpenAsync(new Uri("https://example.org/"), CancellationToken.None);
        Assert.StartsWith(BrowserControlText.Opened("https://example.org/"), opened, StringComparison.Ordinal);
        Assert.Equal([new Uri("https://example.org/")], driver.Begins);
    }

    [Fact]
    public void TheTools_AreSeven_InPlanModesLists_AndOutOfTheAdvisors()
    {
        var (control, _, _) = Control();
        var tools = BrowserTools.For(control);
        Assert.Equal(BrowserTools.Names, tools.Select(t => t.Name));
        Assert.All(tools, t => Assert.True(Plans.PlanTools.ReadOnly.Contains(t.Name) || Plans.PlanTools.Mutating.Contains(t.Name), t.Name));
        Assert.Contains(BrowserClickTool.ToolName, Plans.PlanTools.ConfirmingTools);
        Assert.Contains(BrowserReadTool.ToolName, Plans.PlanTools.AskingTools);
        Assert.Contains(BrowserScreenshotTool.ToolName, NeonAdvisorTool.Excluded);
        Assert.All(tools, t => Assert.Contains(t.Name, App.ChatScreen.QuietTools));
        Assert.All(tools, t => Assert.EndsWith(BrowserTool.Care, t.Description, StringComparison.Ordinal));
    }

    // ── Older page answers (Item #4) ────────────────────────────────────────

    [Fact]
    public void OlderPageAnswers_AreCutToTheirFirstLine_TheNewestKeptWhole_AndOnce()
    {
        static ChatMessage Call(string id, string name) => new(ChatRole.Assistant, [new FunctionCallContent(id, name)]);
        static ChatMessage Result(string id, string text) => new(ChatRole.Tool, [new FunctionResultContent(id, text)]);
        string page1 = BrowserControlText.PageMarker + "Clicked one\nTitle: ⟪A⟫\n[1] link ⟪x⟫";
        string page2 = BrowserControlText.PageMarker + "Clicked two\nTitle: ⟪B⟫\n[1] link ⟪y⟫";
        var messages = new List<ChatMessage>
        {
            Call("1", "browser_click"), Result("1", page1),
            Call("2", "web_fetch"), Result("2", "not a page\nsecond line"),
            Call("3", "browser_click"), Result("3", page2),
        };
        var (stubbed, count) = ConversationCompactor.StubSupersededBrowserPages(messages);
        Assert.Equal(1, count);
        Assert.Equal(BrowserControlText.PageMarker + "Clicked one\n" + BrowserControlText.Superseded, ((FunctionResultContent)stubbed[1].Contents[0]).Result);
        Assert.Equal("not a page\nsecond line", ((FunctionResultContent)stubbed[3].Contents[0]).Result);
        Assert.Equal(page2, ((FunctionResultContent)stubbed[5].Contents[0]).Result);
        Assert.Equal(0, ConversationCompactor.StubSupersededBrowserPages(stubbed).Stubbed);
    }

    [Fact]
    public void AnOlderScreenshot_IsLeftOut_TheRoundsOtherPicturesKept()
    {
        var history = new ConversationHistory("system");
        history.AddToolImages([new ImageAttachment(Path.Combine("screen", "browser-20261209-101500.jpg"), [1, 2, 3], ImageFile.Jpeg, 2, 2) { Screen = true },
            new ImageAttachment("cat.png", [4, 5, 6], "image/png", 2, 2)], "browser_screenshot and view_image");
        history.AddToolImages([new ImageAttachment(Path.Combine("screen", "browser-20261209-101600.jpg"), [7, 8, 9], ImageFile.Jpeg, 2, 2) { Screen = true }], "browser_screenshot");
        var messages = new List<ChatMessage>(history.Messages)
        {
            new(ChatRole.Tool, [new FunctionResultContent("9", BrowserControlText.PageMarker + "A screenshot\nTitle")]),
        };
        var (stubbed, count) = ConversationCompactor.StubSupersededBrowserPages(messages);
        Assert.Equal(1, count);
        var older = stubbed.First(m => m.Role == ChatRole.User && m.Contents.OfType<DataContent>().Any(d => d.Data.Length == 3 && d.Data.Span[0] == 4));
        Assert.Single(older.Contents.OfType<DataContent>());   // the cat stays, the screenshot left out
        Assert.Contains(stubbed, m => m.Contents.OfType<DataContent>().Any(d => d.Data.Span[0] == 7));   // the newest screenshot whole
    }
}

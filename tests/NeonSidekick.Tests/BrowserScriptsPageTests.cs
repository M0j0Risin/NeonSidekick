using System.Net;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.Viewer;
using NeonSidekick.Web;

namespace NeonSidekick.Tests;

/// <summary>
/// The driven window's scripts (2026-12-09, the twinkling-stream plan's Item #1) run in a real browser on a fixture page: headless Edge through
/// <see cref="HeadlessPage"/> (the main world here; the window runs them in an isolated world, which the spike proved sees the same DOM). With no
/// browser installed they prove nothing and pass, as the Web UI's page tests do.
/// </summary>
public sealed class BrowserScriptsPageTests
{
    private const string Fixture =
        "<!doctype html><html><head><title>Sign in</title></head><body>"
        + "<a href='/home'>Home</a>"
        + "<form action='https://example.test/login' method='post'><label for=u>User</label><input id=u name=user>"
        + "<input id=p type=password placeholder='Password' value='x'><input type=file aria-label='Upload'>"
        + "<button type=submit>Sign in</button><button disabled>Later</button></form>"
        + "<div style='display:none'><a href='/hidden'>Hidden</a></div>"
        + "<div style='height:3000px'></div><a href='/far'>Far away</a>"
        + "<div id=cover style='position:fixed;left:0;top:0;width:100%;height:100%;background:transparent' hidden></div>"
        + "</body></html>";

    [Fact]
    public async Task TheList_TheResolve_TheFocus_AndTheScroll_WorkOnARealPage()
    {
        await using var page = await HeadlessPage.StartAsync(offline: true);
        if (page is null)
        {
            return;
        }

        await GoAsync(page, Fixture);
        var list = BrowserElements.ParseList(await page.TextAsync(BrowserScripts.List(all: false)));
        Assert.NotNull(list);
        Assert.Equal("Sign in", list.Title);
        Assert.False(list.Ours);
        Assert.Equal(["link Home", "input:text User", "input:password Password", "input:file Upload", "button Sign in", "button Later"],
            list.Items.Select(i => i.Role + " " + i.Name));
        Assert.Equal("filled", list.Items[2].State);   // a password's value never shown
        Assert.Equal("disabled", list.Items[5].State);
        Assert.DoesNotContain(list.Items, i => i.Name == "Hidden");
        Assert.Equal(7, list.Total);   // "Far away" is on the page, out of view

        var all = BrowserElements.ParseList(await page.TextAsync(BrowserScripts.List(all: true)))!;
        Assert.Equal("Far away", all.Items[^1].Name);
        Assert.False(all.Items[^1].InView);

        var submit = BrowserElements.ParseTarget(await page.TextAsync(BrowserScripts.Resolve(5, list.Items[4].Key)))!;
        Assert.True(submit.Ok);
        Assert.EndsWith("/login", submit.Action, StringComparison.Ordinal);
        Assert.Equal("post", submit.Method);
        Assert.InRange(submit.X, 0, 1);
        Assert.InRange(submit.Y, 0, 1);
        Assert.False(BrowserElements.ParseTarget(await page.TextAsync(BrowserScripts.Resolve(5, "not-its-key")))!.Ok);

        var field = BrowserElements.ParseTarget(await page.TextAsync(BrowserScripts.Resolve(3, null, focus: true, clear: true)))!;
        Assert.Equal("password", field.Field);
        var focused = BrowserElements.ParseFocus(await page.TextAsync(BrowserScripts.Focused(clear: false)))!;
        Assert.True(focused.Ok);
        Assert.Equal("password", focused.Field);
        Assert.Equal("file", BrowserElements.ParseTarget(await page.TextAsync(BrowserScripts.Resolve(4, null)))!.Field);

        var far = BrowserElements.ParseTarget(await page.TextAsync(BrowserScripts.Resolve(7, null)))!;
        Assert.True(far.Ok);
        Assert.True(far.InView);   // scrolled into view

        Assert.NotNull(BrowserElements.ParseScroll(await page.TextAsync(BrowserScripts.Scroll(-1))));
        var state = BrowserElements.ParseState(await page.TextAsync(BrowserScripts.State()))!;
        Assert.Equal("complete", state.ReadyState);
        Assert.Matches("^[0-9]+:[0-9]+$", state.Dom);
        Assert.Contains("Sign in", BrowserElements.ParseHtml(await page.TextAsync(BrowserScripts.Html()))!.Html, StringComparison.Ordinal);

        await page.EvalAsync("document.getElementById('cover').hidden = false; 1");
        var covered = BrowserElements.ParseList(await page.TextAsync(BrowserScripts.List(all: false)))!;
        Assert.All(covered.Items, i => Assert.True(i.Covered, i.Name));
    }

    [Fact]
    public async Task TheWebUisMarker_IsSeen()
    {
        await using var page = await HeadlessPage.StartAsync(offline: true);
        if (page is null)
        {
            return;
        }

        await GoAsync(page, "<!doctype html><html><head><meta name=\"neon-webui\" content=\"1\"><title>x</title></head><body><button>Allow</button></body></html>");
        Assert.True(BrowserElements.ParseState(await page.TextAsync(BrowserScripts.State()))!.Ours);
        Assert.True(BrowserElements.ParseList(await page.TextAsync(BrowserScripts.List(all: false)))!.Ours);
    }

    private const string SecretsFixture =
        "<!doctype html><html><head><title>Secrets</title></head><body>"
        + "<input id=shown type=password aria-label='Shown' value='x'><input id=code autocomplete='one-time-code' aria-label='Code' value='123456'>"
        + "<input name=user_pass aria-label='Pass' value='y'><input name=city aria-label='City' value='Paris'>"
        + "<form action='/a' method='get'><button type=submit formaction='https://other.test/b' formmethod='post'>Send</button></form>"
        + "<div style='height:3000px'></div><a href='/far'>Far away</a></body></html>";

    /// <summary>
    /// The secret-field rule (2026-12-10, review #27, #66): a password shown as text stays one, as do a one-time code and a field named for a
    /// password; the submitter's own formaction and formmethod are its target (review #4, #38); an untouched resolve neither scrolls nor focuses
    /// (review #22, #35).
    /// </summary>
    [Fact]
    public async Task SecretFields_TheSubmittersTarget_AndAnUntouchedResolve()
    {
        await using var page = await HeadlessPage.StartAsync(offline: true);
        if (page is null)
        {
            return;
        }

        await GoAsync(page, SecretsFixture);
        Assert.NotNull(BrowserElements.ParseList(await page.TextAsync(BrowserScripts.List(all: false))));   // seen once as a password
        await page.EvalAsync("document.getElementById('shown').type = 'text'; 1");
        var list = BrowserElements.ParseList(await page.TextAsync(BrowserScripts.List(all: true)))!;
        string State(string name) => list.Items.First(i => i.Name == name).State;
        Assert.Equal("filled", State("Shown"));
        Assert.Equal("filled", State("Code"));
        Assert.Equal("filled", State("Pass"));
        Assert.Equal("value: Paris", State("City"));
        Assert.DoesNotContain(list.Items, i => i.State.Contains("123456", StringComparison.Ordinal));

        var sendItem = list.Items.First(i => i.Name == "Send");
        var send = BrowserElements.ParseTarget(await page.TextAsync(BrowserScripts.Resolve(sendItem.Index, sendItem.Key)))!;
        Assert.Equal(("https://other.test/b", "post", true), (send.Action, send.Method, send.Submits));

        var farItem = list.Items.First(i => i.Name == "Far away");
        var untouched = BrowserElements.ParseTarget(await page.TextAsync(BrowserScripts.Resolve(farItem.Index, farItem.Key, focus: true, touch: false)))!;
        Assert.True(untouched.Ok);
        Assert.False(untouched.InView);   // not scrolled to
        Assert.Equal("0", await page.TextAsync("String(window.scrollY)"));
        Assert.True(BrowserElements.ParseTarget(await page.TextAsync(BrowserScripts.Resolve(farItem.Index, farItem.Key)))!.InView);
    }

    /// <summary>
    /// A Mac's record of the page (2026-12-24, the review's #7 and #10): only the errors and requests of the model's own spans, and a full list of
    /// timings said (its event sent by hand).
    /// </summary>
    [Fact]
    public async Task TheRecord_HoldsTheModelsSpansAlone_AndSaysAFullList()
    {
        await using var page = await HeadlessPage.StartAsync(offline: true);
        if (page is null)
        {
            return;
        }

        static long Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        async Task<BrowserRecordView> Read(DriveSpans spans) => BrowserElements.ParseRecord(await page.TextAsync(BrowserScripts.Record(spans.All)))!;
        async Task Act(string name)
        {
            await page.EvalAsync("window.dispatchEvent(new ErrorEvent('error', { message: '" + name + "', filename: 'a.js', lineno: 1 })); 1");
            await Task.Delay(30);
        }

        await GoAsync(page, "<!doctype html><title>x</title><body></body>");
        await page.EvalAsync(BrowserScripts.RecordErrors());
        var spans = new DriveSpans();
        await Act("before");
        spans.Start(Now());
        await Act("during");
        spans.Stop(Now());
        await Task.Delay(30);
        await Act("between");

        var view = await Read(spans);
        Assert.Equal(["during"], view.Messages.Select(m => m.Text));
        Assert.Empty(view.Requests);   // the page itself loaded before the drive
        Assert.False(view.Full);

        var whole = new DriveSpans();
        whole.Start(0);
        view = await Read(whole);
        Assert.Equal(["before", "during", "between"], view.Messages.Select(m => m.Text));
        Assert.Empty((await Read(new DriveSpans())).Messages);

        await page.EvalAsync("performance.dispatchEvent(new Event('resourcetimingbufferfull')); 1");
        Assert.True((await Read(whole)).Full);
    }

    /// <summary>
    /// A bot check is a short page that names itself (2026-12-11, review #36): a long sign-in page with a reCAPTCHA, or a short one with a small
    /// one inside its form, is not one; a "Just a moment" interstitial is.
    /// </summary>
    [Fact]
    public async Task ABotCheck_IsAShortChallengePage_NotAPageWithACaptcha()
    {
        await using var page = await HeadlessPage.StartAsync(offline: true);
        if (page is null)
        {
            return;
        }

        const string Captcha = "<iframe src='https://www.google.com/recaptcha/api2/anchor' width=300 height=80></iframe>";
        string words = string.Join(" ", Enumerable.Repeat("Welcome back to your account, sign in to see your orders.", 40));
        await GoAsync(page, "<!doctype html><html><head><title>Sign in</title></head><body><p>" + words + "</p><form><input name=u>" + Captcha + "</form></body></html>");
        Assert.False(BrowserElements.ParseState(await page.TextAsync(BrowserScripts.State()))!.Gate);
        await GoAsync(page, "<!doctype html><html><head><title>Log in</title></head><body><form><input name=u>" + Captcha + "</form></body></html>");
        Assert.False(BrowserElements.ParseState(await page.TextAsync(BrowserScripts.State()))!.Gate);
        await GoAsync(page, "<!doctype html><html><head><title>Just a moment...</title></head><body><div id=challenge-stage>Checking your browser</div></body></html>");
        Assert.True(BrowserElements.ParseState(await page.TextAsync(BrowserScripts.State()))!.Gate);
        Assert.True(BrowserElements.ParseList(await page.TextAsync(BrowserScripts.List(all: false)))!.Gate);
    }

    /// <summary>
    /// The focus inside an open shadow root is that element, a focused frame reads as <c>frame</c> (2026-12-11, review #10), and the element at a
    /// point is read as a resolve's (review #18).
    /// </summary>
    [Fact]
    public async Task TheFocus_ReachesIntoShadowRootsAndNamesFrames_AndAPointFindsItsElement()
    {
        await using var page = await HeadlessPage.StartAsync(offline: true);
        if (page is null)
        {
            return;
        }

        await GoAsync(page, "<!doctype html><html><head><title>x</title></head><body><div id=host></div><iframe id=f srcdoc=\"<input id=inner>\"></iframe>"
            + "<a id=big href='https://other.test/x' style='position:fixed;left:0;top:0;width:100%;height:100%;display:block'>Big</a></body></html>");
        await page.EvalAsync("const r = document.getElementById('host').attachShadow({ mode: 'open' }); r.innerHTML = '<input type=password id=s>'; r.getElementById('s').focus(); 1");
        Assert.Equal("password", BrowserElements.ParseFocus(await page.TextAsync(BrowserScripts.Focused(clear: false)))!.Field);

        var there = BrowserElements.ParseTarget(await page.TextAsync(BrowserScripts.AtPoint(0.5, 0.5)))!;
        Assert.True(there.Ok);
        Assert.Equal(("link", "https://other.test/x"), (there.Role, there.Href));
        await page.EvalAsync("document.getElementById('big').remove(); 1");
        Assert.False(BrowserElements.ParseTarget(await page.TextAsync(BrowserScripts.AtPoint(0.99, 0.99)))!.Ok);

        await page.WaitAsync("(() => { const d = document.getElementById('f').contentDocument; return !!(d && d.getElementById('inner')); })()", "the frame to load");
        await page.EvalAsync("document.getElementById('f').contentDocument.getElementById('inner').focus(); 1");
        Assert.Equal("frame", BrowserElements.ParseFocus(await page.TextAsync(BrowserScripts.Focused(clear: false)))!.Field);
    }

    /// <summary>
    /// A file input behind its label, or inside an open shadow root, is still a file field to a point or an index (2026-12-13, review #21, #26): the
    /// label at the point, a role span inside one, the shadow root's link and file input; a checkbox's label stays no field.
    /// </summary>
    [Fact]
    public async Task APointOrAnIndex_ReadsAFileInputBehindItsLabel_AndIntoAnOpenShadowRoot()
    {
        await using var page = await HeadlessPage.StartAsync(offline: true);
        if (page is null)
        {
            return;
        }

        await GoAsync(page, "<!doctype html><html><head><title>x</title></head><body><input type=file id=f style='display:none'>"
            + "<label for=f style='position:fixed;left:0;top:0;width:100%;height:100%;display:block'>Choose</label></body></html>");
        Assert.Equal("file", BrowserElements.ParseTarget(await page.TextAsync(BrowserScripts.AtPoint(0.5, 0.5)))!.Field);

        await GoAsync(page, "<!doctype html><html><head><title>x</title></head><body><input type=file id=f style='display:none'>"
            + "<label for=f><span role=button>Upload</span></label></body></html>");
        var list = BrowserElements.ParseList(await page.TextAsync(BrowserScripts.List(all: true)))!;
        var span = list.Items.Single(e => e.Role == "button");
        Assert.Equal("file", BrowserElements.ParseTarget(await page.TextAsync(BrowserScripts.Resolve(span.Index, span.Key)))!.Field);

        await GoAsync(page, "<!doctype html><html><head><title>x</title></head><body><input type=checkbox id=c>"
            + "<label for=c style='position:fixed;left:0;top:0;width:100%;height:100%;display:block'>Agree</label></body></html>");
        Assert.Equal("", BrowserElements.ParseTarget(await page.TextAsync(BrowserScripts.AtPoint(0.5, 0.5)))!.Field);

        await GoAsync(page, "<!doctype html><html><head><title>x</title></head><body><div id=host style='position:fixed;left:0;top:0;width:100%;height:100%'></div></body></html>");
        await page.EvalAsync("const r = document.getElementById('host').attachShadow({ mode: 'open' }); "
            + "r.innerHTML = \"<a href='https://other.test/in' style='display:block;width:100%;height:50vh'>In</a><input type=file style='display:block;width:100%;height:50vh'>\"; 1");
        Assert.Equal("https://other.test/in", BrowserElements.ParseTarget(await page.TextAsync(BrowserScripts.AtPoint(0.5, 0.25)))!.Href);
        Assert.Equal("file", BrowserElements.ParseTarget(await page.TextAsync(BrowserScripts.AtPoint(0.5, 0.75)))!.Field);
    }

    /// <summary>
    /// A plain label standing in for a file input the page hides is listed in its place as a file field (2026-12-17, the Mac pass: a styled
    /// "Choose a photo" label left the upload out of <c>browser_read</c> entirely), and resolves as one; a label whose input is shown, or
    /// a checkbox's, stays out of the list.
    /// </summary>
    [Fact]
    public async Task AFileInputHiddenBehindAPlainLabel_IsListedAsAFileField()
    {
        await using var page = await HeadlessPage.StartAsync(offline: true);
        if (page is null)
        {
            return;
        }

        await GoAsync(page, "<!doctype html><html><head><title>x</title></head><body><p><label>Name <input name=n></label></p>"
            + "<p><label for=f style='border:1px solid;padding:4px'>Choose a photo</label><input id=f type=file style='display:none'></p>"
            + "<p><label for=c>Agree</label><input id=c type=checkbox></p><button>Send</button></body></html>");
        var list = BrowserElements.ParseList(await page.TextAsync(BrowserScripts.List(all: true)))!;
        Assert.Equal(["input:text", "input:file", "checkbox", "button"], list.Items.Select(e => e.Role));
        var upload = list.Items.Single(e => e.Role == "input:file");
        Assert.Equal("Choose a photo", upload.Name);
        Assert.Equal("file", BrowserElements.ParseTarget(await page.TextAsync(BrowserScripts.Resolve(upload.Index, upload.Key)))!.Field);
    }

    // The fixture written into the blank page (a data: address would be judged by GoAsync's own address check).
    private static async Task GoAsync(HeadlessPage page, string html)
    {
        await page.EvalAsync("document.open(); document.write(" + System.Text.Json.JsonSerializer.Serialize(html, FakeJson.Default.String) + "); document.close(); 1");
        await page.WaitAsync("document.readyState === 'complete' && document.body !== null", "the fixture to load");
    }

    [Fact]
    public void EveryWebUiPage_CarriesTheMarker()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "NeonSidekick.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        string pages = Path.Combine(dir.FullName, "assets", "webui");
        Assert.All(Directory.GetFiles(pages, "*.html"), file => Assert.Contains("<meta name=\"" + BrowserScripts.WebUiMarker + "\"", File.ReadAllText(file), StringComparison.Ordinal));
    }
}

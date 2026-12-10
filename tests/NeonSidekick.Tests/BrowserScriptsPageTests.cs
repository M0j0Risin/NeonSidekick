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

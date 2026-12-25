using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using NeonSidekick.Viewer;
using NeonSidekick.Web;

namespace NeonSidekick.Tests;

/// <summary>
/// The real Browser window driven (2026-12-09, the twinkling-stream plan's Item #1), gated as <see cref="LiveBrowserWindowTests"/> is
/// (<c>NEONSIDEKICK_TEST_BROWSER_WINDOW=1</c>). A loopback page with a form: opened without activation and driven, its elements listed in the
/// isolated world, a field typed into, the form sent by a click, the next page reached and Back from it; then a link the gate stops for an ask,
/// let through after it, and one the gate refuses, recorded and never loaded; a page whose frame the gate refuses (2026-12-10, review #5), the
/// frame cancelled and named; a screenshot last.
/// </summary>
public sealed class LiveBrowserDriveTests
{
    private const string FormPage =
        "<!doctype html><html><head><title>Form</title></head><body>"
        + "<form action='/sent' method='get'><input name=q placeholder='Query'><button type=submit>Send</button></form>"
        + "<a href='/asked'>Asked</a> <a href='/refused'>Refused</a> <a href='/framed'>Framed</a></body></html>";

    [BrowserWindowFact]
    public async Task TheWindow_IsDriven_ThroughTheGate()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var stop = new CancellationTokenSource();
        var asked = new List<string>();
        // On the thread pool, not the test's synchronization context: measured 2026-12-09, served from the test's context the server
        // stopped accepting in a third to a half of the runs, and the form's next page never came.
        var serving = Task.Run(() => ServeAsync(listener, asked, stop.Token));
        string profile = Path.Combine(Path.GetTempPath(), "NeonSidekick-drive-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(profile);
        var window = LiveBrowserWindow.Window;
        var driver = Assert.IsAssignableFrom<IBrowserDriver>(window.Driver);
        var admitted = new List<string>();
        var gate = new BrowserDriveGate(
            url => url.AbsolutePath == "/refused" ? NavigationVerdict.Refuse : url.AbsolutePath == "/asked" ? NavigationVerdict.AskLocal : NavigationVerdict.Go,
            (url, _, _) => { lock (admitted) { admitted.Add(url.AbsolutePath); } return Task.FromResult(true); });
        try
        {
            using (LiveBrowserWindow.UseProfile(profile))
            {
                try
                {
                    var url = new Uri($"http://127.0.0.1:{port.ToString(CultureInfo.InvariantCulture)}/");
                    Assert.True(await driver.BeginAsync(gate, url));
                    _ = window.BrowseAsync(url, activate: false);
                    await Until(async () => (await driver.StateAsync(CancellationToken.None))?.Title == "Form", "the form page");
                    Assert.True((await driver.StateAsync(CancellationToken.None))!.OpenedByModel);

                    var list = BrowserElements.ParseList(await driver.EvaluateAsync(BrowserScripts.List(all: false), CancellationToken.None));
                    Assert.NotNull(list);
                    Assert.Equal(["input:text Query", "button Send", "link Asked", "link Refused", "link Framed"], list.Items.Select(i => i.Role + " " + i.Name));

                    // Typed into the focused field; a send for another site, or after a load since the read, is refused in the same work item.
                    string site = Llm.Tools.BrowserControl.SiteKey(url);   // the whole origin since 2026-12-11 (2026-12-15, the Mac pass)
                    async Task<int> Loads() => (await driver.StateAsync(CancellationToken.None))!.Navigations;
                    var field = BrowserElements.ParseTarget(await driver.EvaluateAsync(BrowserScripts.Resolve(1, list.Items[0].Key, focus: true), CancellationToken.None))!;
                    Assert.Equal("text", field.Field);
                    Assert.Null(await driver.InputAsync(new BrowserInput(BrowserInputKind.Text, Text: "neon"), site, await Loads(), CancellationToken.None));
                    Assert.Equal(BrowserControlText.HostChanged("example.com"), await driver.InputAsync(new BrowserInput(BrowserInputKind.Text, Text: "x"), "example.com", await Loads(), CancellationToken.None));
                    Assert.Equal(BrowserControlText.PageChanged, await driver.InputAsync(new BrowserInput(BrowserInputKind.Text, Text: "x"), site, await Loads() - 1, CancellationToken.None));

                    // The form sent by a trusted tap on its button, then Back.
                    var send = BrowserElements.ParseTarget(await driver.EvaluateAsync(BrowserScripts.Resolve(2, list.Items[1].Key), CancellationToken.None))!;
                    Assert.Null(await driver.InputAsync(new BrowserInput(BrowserInputKind.Tap, send.X, send.Y), site, await Loads(), CancellationToken.None));
                    await Until(async () => (await driver.StateAsync(CancellationToken.None))?.Url.Contains("/sent?q=neon", StringComparison.Ordinal) == true, "the sent page");
                    driver.EndAct();
                    Assert.True((await driver.StateAsync(CancellationToken.None))!.OpenedByModel);   // the act's own load: the model's
                    Assert.Null(await driver.BackAsync(CancellationToken.None));
                    await Until(async () => (await driver.StateAsync(CancellationToken.None))?.Title == "Form", "back to the form");
                    driver.EndAct();

                    // A link the gate stops for an ask: let through after it, loaded.
                    var links = BrowserElements.ParseList(await driver.EvaluateAsync(BrowserScripts.List(all: false), CancellationToken.None))!;
                    var askedLink = BrowserElements.ParseTarget(await driver.EvaluateAsync(BrowserScripts.Resolve(3, links.Items[2].Key), CancellationToken.None))!;
                    Assert.Null(await driver.InputAsync(new BrowserInput(BrowserInputKind.Tap, askedLink.X, askedLink.Y), site, await Loads(), CancellationToken.None));
                    await Until(async () => (await driver.StateAsync(CancellationToken.None))?.Title == "Asked", "the asked page");
                    Assert.Equal(["/asked"], admitted);
                    driver.EndAct();

                    // A link the gate refuses: recorded, never loaded.
                    Assert.Null(await driver.BackAsync(CancellationToken.None));
                    await Until(async () => (await driver.StateAsync(CancellationToken.None))?.Title == "Form", "back to the form again");
                    driver.EndAct();
                    var refusedLink = BrowserElements.ParseTarget(await driver.EvaluateAsync(BrowserScripts.Resolve(4, null), CancellationToken.None))!;
                    Assert.Null(await driver.InputAsync(new BrowserInput(BrowserInputKind.Tap, refusedLink.X, refusedLink.Y), site, await Loads(), CancellationToken.None));
                    var refused = await Until(async () => await driver.TakeEventsAsync(CancellationToken.None) is { Refused.Count: > 0 } s ? s : null, "the refusal");
                    Assert.EndsWith("/refused", refused.Refused[0], StringComparison.Ordinal);
                    driver.EndAct();
                    // Not asserted: that the server never saw /refused. Chromium may fetch a link speculatively on mousedown, ahead of the
                    // navigation the gate cancels; browser_click judges a link's address before it taps (BrowserControl.ClickAsync), so this gate
                    // is the backstop for the page's own loads. What holds: the page never loaded, and the refusal was recorded.
                    Assert.NotEqual("Refused", (await driver.StateAsync(CancellationToken.None))!.Title);

                    // A page whose frame the gate refuses (review #5): the page loads, the frame is cancelled and named in the next take.
                    var framedLink = BrowserElements.ParseTarget(await driver.EvaluateAsync(BrowserScripts.Resolve(5, null), CancellationToken.None))!;
                    Assert.Null(await driver.InputAsync(new BrowserInput(BrowserInputKind.Tap, framedLink.X, framedLink.Y), site, await Loads(), CancellationToken.None));
                    await Until(async () => (await driver.StateAsync(CancellationToken.None))?.Title == "Framed", "the framed page");
                    var frame = await Until(async () => await driver.TakeEventsAsync(CancellationToken.None) is { Refused.Count: > 0 } s ? s : null, "the frame's refusal");
                    Assert.EndsWith("/refused", frame.Refused[0], StringComparison.Ordinal);
                    driver.EndAct();

                    // The glow, the ring and Take over (2026-12-23): on while driven, in windows of their own, so the page's size never changes.
                    var live = Probe(driver);
                    Assert.NotNull(framedLink.Box);
                    Assert.InRange(framedLink.X, framedLink.Box.Value.Left, framedLink.Box.Value.Right);
                    Assert.InRange(framedLink.Y, framedLink.Box.Value.Top, framedLink.Box.Value.Bottom);
                    Assert.True((await live.GlowShownAsync()).Edge);
                    string? size = await driver.EvaluateAsync("JSON.stringify([innerWidth, innerHeight])", CancellationToken.None);
                    driver.Mark(new BrowserMark(BrowserMarkKind.Hold, new BrowserBox(0.2, 0.2, 0.6, 0.4)));
                    await Until(async () => (await live.GlowShownAsync()).Ring ? "on" : null, "the ring");

                    var shot = await driver.ScreenshotAsync(800, CancellationToken.None);
                    Assert.NotNull(shot);
                    Assert.InRange(shot.Width, 100, 800);

                    var stops = new List<BrowserDriveStop>();
                    driver.Stopped += stops.Add;
                    driver.End();
                    Assert.False(driver.Driving);
                    await Until(async () => (await live.GlowShownAsync()) is (false, false) ? "off" : null, "the glow gone");
                    Assert.Null(driver.KeptPage);

                    // Driven again on the page as it stands, then taken over: the drive is off, the page stays and is the user's.
                    Assert.True(await driver.BeginAsync(gate, null));
                    Assert.Equal(size, await driver.EvaluateAsync("JSON.stringify([innerWidth, innerHeight])", CancellationToken.None));
                    live.TakeOverForTests();
                    await Until(() => Task.FromResult(driver.KeptPage), "the page kept");
                    Assert.EndsWith("/framed", driver.KeptPage, StringComparison.Ordinal);
                    Assert.Equal([BrowserDriveStop.TakenOver], stops);
                    Assert.NotEqual(false, (await driver.StateAsync(CancellationToken.None))?.Closed);   // no drive to answer for
                    driver.End();
                    Assert.True(await driver.BeginAsync(gate, null));
                    Assert.False((await driver.StateAsync(CancellationToken.None))!.OpenedByModel);

                    // A bot check over the kept page (2026-12-24): canceled before it loads (the page too busy to answer the first look), the page
                    // stays kept; one that loads lets it go.
                    _ = driver.EvaluateAsync("(() => { const t = Date.now(); while (Date.now() - t < 1500); return 1; })()", CancellationToken.None);
                    await Task.Delay(200);   // the script's world is made first: the page is busy from here
                    driver.End();
                    using (var early = new CancellationTokenSource())
                    {
                        var check = window.SolveAsync(new BotCheckRequest(new Uri(url, "/sent"), BotCheckUse.Fetch, "a test"), early.Token);
                        await Task.Delay(60);
                        await early.CancelAsync();
                        Assert.Equal(BotCheckEnd.GaveUp, (await check).End);
                    }

                    Assert.EndsWith("/framed", driver.KeptPage, StringComparison.Ordinal);
                    var loaded = await window.SolveAsync(new BotCheckRequest(new Uri(url, "/sent"), BotCheckUse.Fetch, "a test"), CancellationToken.None);
                    Assert.Equal(BotCheckEnd.Cleared, loaded.End);
                    Assert.Null(driver.KeptPage);
                }
                finally
                {
                    window.Close();
                }
            }
        }
        finally
        {
            await stop.CancelAsync();
            listener.Stop();
            await serving;
            try
            {
                Directory.Delete(profile, recursive: true);
            }
            catch (IOException)
            {
                // WebView2 may still hold a file for a moment after the close; the folder is under temp.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>
    /// The page log and a read of the site on the real runtime (2026-12-23, the drive plan's Items #10 and #11), through the tools: an uncaught error,
    /// one said to the console, a 500, a JSON call and its answer; a signed-in read with the page's HttpOnly cookie, a redirect off the site not
    /// followed, a page whose policy bars it; and a later turn, whose lists stay and whose bodies are gone.
    /// </summary>
    [BrowserWindowFact]
    public async Task ThePagesLog_AndItsSitesData_AreRead()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var stop = new CancellationTokenSource();
        var serving = Task.Run(() => ServeAsync(listener, [], stop.Token));
        string profile = Path.Combine(Path.GetTempPath(), "NeonSidekick-drive-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(profile);
        var window = LiveBrowserWindow.Window;
        var driver = Assert.IsAssignableFrom<IBrowserDriver>(window.Driver);
        var control = new Llm.Tools.BrowserControl(new Llm.Tools.BrowserControlHooks
        {
            Driver = driver,
            Gate = () => new BrowserDriveGate(_ => NavigationVerdict.Go, (_, _, _) => Task.FromResult(true)),
            Admit = (_, _) => Task.FromResult<string?>(null),
            Open = url => { _ = window.BrowseAsync(url, activate: false); return null; },
            UserPage = (_, _) => Task.FromResult<string?>(null),
            Act = (_, _, _) => Task.FromResult<string?>(null),
            Secret = (_, _, _, _) => Task.FromResult<string?>(null),
            Fetch = (_, _, _) => Task.FromResult<string?>(null),
            Response = (_, _) => Task.FromResult<string?>(null),
            OverKept = (_, _, _) => Task.FromResult<string?>(null),
            SaveShot = (_, _) => Task.FromResult<Files.ImageAttachment?>(null),
            Unavailable = () => null,
            Time = TimeProvider.System,
        });
        CancellationToken none = CancellationToken.None;
        try
        {
            using (LiveBrowserWindow.UseProfile(profile))
            {
                try
                {
                    string root = $"http://127.0.0.1:{port.ToString(CultureInfo.InvariantCulture)}";
                    await control.OpenAsync(new Uri(root + "/broken"), none);
                    string requests = await Until(async () => await control.LogAsync(requests: true, "", 0, none) is var r && r.Contains(" 500 ", StringComparison.Ordinal)
                        && (!driver.Bodies || System.Text.RegularExpressions.Regex.IsMatch(r, "GET 200[^\n]* bytes · [^\n]*/data")) ? r : null, "the page's calls");
                    Assert.Contains(root + "/broken", requests, StringComparison.Ordinal);
                    Assert.Contains("POST 500", requests, StringComparison.Ordinal);
                    Assert.Contains("(sent a body)", requests, StringComparison.Ordinal);
                    Assert.DoesNotContain("hunter2", requests, StringComparison.Ordinal);
                    string errors = await control.LogAsync(requests: false, "", 0, none);
                    if (driver.Bodies)
                    {
                        Assert.Contains("uncaught · Error: boom", errors, StringComparison.Ordinal);
                        Assert.Contains("error · said it", errors, StringComparison.Ordinal);
                        Assert.Contains("500", errors, StringComparison.Ordinal);
                        int number = int.Parse(System.Text.RegularExpressions.Regex.Match(requests, "#([0-9]+) GET 200[^\n]*/data").Groups[1].Value, CultureInfo.InvariantCulture);
                        Assert.Contains("\"orders\":3", await control.ResponseAsync(number, 0, "", none), StringComparison.Ordinal);
                    }

                    Assert.Contains("signed in", await control.FetchAsync("/me", 0, "", none), StringComparison.Ordinal);   // the HttpOnly cookie /broken set
                    Assert.Contains("isn't followed", await control.FetchAsync("/away", 0, "", none), StringComparison.Ordinal);
                    Assert.Contains("isn't the page's own site", await control.FetchAsync($"http://localhost:{port.ToString(CultureInfo.InvariantCulture)}/me", 0, "", none), StringComparison.Ordinal);

                    control.End();   // the next message, on the same page
                    string later = await control.LogAsync(requests: true, "/data", 0, none);
                    Assert.Contains("/data", later, StringComparison.Ordinal);
                    if (driver.Bodies)
                    {
                        int number = int.Parse(System.Text.RegularExpressions.Regex.Match(later, "#([0-9]+) GET 200[^\n]*/data").Groups[1].Value, CultureInfo.InvariantCulture);
                        Assert.Contains("Load the page again", await control.ResponseAsync(number, 0, "", none), StringComparison.Ordinal);
                    }

                    await control.OpenAsync(new Uri(root + "/strict"), none);
                    Assert.Contains("content policy", await control.FetchAsync("/me", 0, "", none), StringComparison.Ordinal);
                    Assert.DoesNotContain("/data", await control.LogAsync(requests: true, "", 0, none), StringComparison.Ordinal);   // the page before is let go
                }
                finally
                {
                    control.End();
                    window.Close();
                }
            }
        }
        finally
        {
            await stop.CancelAsync();
            listener.Stop();
            await serving;
            try
            {
                Directory.Delete(profile, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // WebView2 may still hold a file for a moment after the close; the folder is under temp.
            }
        }
    }

    private const string BrokenPage =
        "<!doctype html><html><head><title>Broken</title></head><body>broken<script>"
        + "console.error('said it'); fetch('/data').then(r => r.json()); fetch('/fails', { method: 'POST', body: 'password=hunter2' }); setTimeout(() => { throw new Error('boom'); }, 10);"
        + "</script></body></html>";

    private static IBrowserGlowProbe Probe(IBrowserDriver driver) =>
        OperatingSystem.IsWindows() ? ((WindowsBrowserDriver)driver).WindowForTests!
        : OperatingSystem.IsMacOS() ? ((MacBrowserDriver)driver).WindowForTests!
        : throw new PlatformNotSupportedException();

    private static async Task<T> Until<T>(Func<Task<T?>> look, string what) where T : class
    {
        for (int i = 0; i < 80; i++)
        {
            if (await look() is { } seen)
            {
                return seen;
            }

            await Task.Delay(250);
        }

        throw new TimeoutException("Waited 20 s for " + what + ".");
    }

    private static async Task Until(Func<Task<bool>> look, string what) =>
        await Until<object>(async () => await look() ? new object() : null, what);

    // Each connection on its own task: Chromium opens speculative connections that never send a request, closed when the test stops.
    // An accept that fails with ConnectionReset (a queued connection Chromium dropped before it was taken) is skipped, not the end.
    private static async Task ServeAsync(TcpListener listener, List<string> asked, CancellationToken stop)
    {
        var connections = new List<Task>();
        try
        {
            while (!stop.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await listener.AcceptTcpClientAsync(stop);
                }
                catch (SocketException ex) when (ex.SocketErrorCode == SocketError.ConnectionReset)
                {
                    continue;
                }

                connections.Add(AnswerAsync(client, asked, stop));
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or SocketException or ObjectDisposedException)
        {
        }

        await Task.WhenAll(connections);
    }

    private static async Task AnswerAsync(TcpClient client, List<string> asked, CancellationToken stop)
    {
        using var connection = client;
        using var closing = stop.Register(connection.Dispose);
        try
        {
            var stream = connection.GetStream();
            var buffer = new byte[4096];
            int read = await stream.ReadAsync(buffer, stop);
            string head = Encoding.ASCII.GetString(buffer, 0, read);
            string path = (head.Split(' ') is [_, var p, ..] ? p : "/").Split('?')[0];
            lock (asked)
            {
                asked.Add(path);
            }

            string body = path switch
            {
                "/" => FormPage,
                "/sent" => "<!doctype html><html><head><title>Sent</title></head><body>sent</body></html>",
                "/asked" => "<!doctype html><html><head><title>Asked</title></head><body>asked</body></html>",
                "/broken" => BrokenPage,
                "/strict" => "<!doctype html><html><head><title>Strict</title></head><body>strict</body></html>",
                "/data" => "{\"orders\":3}",
                "/me" => head.Contains("sid=yes", StringComparison.Ordinal) ? "signed in" : "a stranger",
                "/fails" or "/away" => "no",
                "/framed" => "<!doctype html><html><head><title>Framed</title></head><body><iframe src='/refused'></iframe></body></html>",
                _ => "",
            };
            byte[] bytes = Encoding.UTF8.GetBytes(body);
            string status = path == "/fails" ? "500 Broken" : path == "/away" ? "302 Found" : body.Length > 0 ? "200 OK" : "404 Not Found";
            string type = path == "/data" ? "application/json" : path == "/me" ? "text/plain" : "text/html; charset=utf-8";
            string more = path switch
            {
                "/broken" => "Set-Cookie: sid=yes; HttpOnly\r\n",
                "/strict" => "Content-Security-Policy: connect-src 'none'\r\n",
                "/away" => "Location: http://localhost:1/\r\n",
                _ => "",
            };
            await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: {type}\r\n{more}Cache-Control: no-store\r\nContent-Length: {bytes.Length.ToString(CultureInfo.InvariantCulture)}\r\nConnection: close\r\n\r\n"), stop);
            await stream.WriteAsync(bytes, stop);
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or SocketException or ObjectDisposedException)
        {
        }
    }
}

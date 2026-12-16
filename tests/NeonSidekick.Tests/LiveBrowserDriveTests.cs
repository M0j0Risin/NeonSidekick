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

                    var shot = await driver.ScreenshotAsync(800, CancellationToken.None);
                    Assert.NotNull(shot);
                    Assert.InRange(shot.Width, 100, 800);

                    driver.End();
                    Assert.False(driver.Driving);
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
                "/framed" => "<!doctype html><html><head><title>Framed</title></head><body><iframe src='/refused'></iframe></body></html>",
                _ => "",
            };
            byte[] bytes = Encoding.UTF8.GetBytes(body);
            string status = body.Length > 0 ? "200 OK" : "404 Not Found";
            await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\nContent-Length: {bytes.Length.ToString(CultureInfo.InvariantCulture)}\r\nConnection: close\r\n\r\n"), stop);
            await stream.WriteAsync(bytes, stop);
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or SocketException or ObjectDisposedException)
        {
        }
    }
}

using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace NeonSidekick.Tests.Fakes;

/// <summary>
/// A loopback site whose pages start downloads (2026-12-31, the browser downloads): <c>/page/&lt;kind&gt;/&lt;name&gt;</c> is a page that clicks a link to
/// <c>/&lt;kind&gt;/&lt;name&gt;</c> as it loads, <c>/link/&lt;kind&gt;/&lt;name&gt;</c> one that waits to be clicked. The kinds: <c>file</c> whole at once, <c>slow</c> a piece
/// every 300 ms for <see cref="SlowFor"/>, <c>big</c> declaring 90 MB, <c>stall</c> a piece and then nothing, <c>path</c> suggesting a name with a path in it.
/// <c>/many/&lt;count&gt;/&lt;name&gt;</c> is a page that starts that many at once (2027-01-01): a <c>slow</c> one, which holds the read open, small whole ones up to the
/// hundredth, and from there a <c>drip</c> each, which never ends until the browser lets go of it.
/// </summary>
public sealed class DownloadSite : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _serving;

    public DownloadSite()
    {
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _serving = ServeAsync();
    }

    public int Port { get; }

    public TimeSpan SlowFor { get; init; } = TimeSpan.FromSeconds(5);

    public ConcurrentQueue<string> Asked { get; } = new();

    private int _cutOff;

    /// <summary>How many <c>drip</c>s the browser had let go of when the <c>slow</c> one was whole.</summary>
    public int CutOffBySlowEnd { get; private set; }

    public Uri Url(string path) => new("http://127.0.0.1:" + Port.ToString(CultureInfo.InvariantCulture) + path);

    /// <summary>What a <c>file</c> holds.</summary>
    public static string BodyOf(string name) => "the file " + name;

    private async Task ServeAsync()
    {
        try
        {
            while (true)
            {
                _ = AnswerAsync(await _listener.AcceptTcpClientAsync(_stop.Token));
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
        {
        }
    }

    private async Task AnswerAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                var stream = client.GetStream();
                var head = new StringBuilder();
                var buffer = new byte[4096];
                while (!head.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
                {
                    int read = await stream.ReadAsync(buffer, _stop.Token);
                    if (read == 0)
                    {
                        return;
                    }

                    head.Append(Encoding.Latin1.GetString(buffer, 0, read));
                }

                string path = head.ToString().Split(' ')[1];
                Asked.Enqueue(path);
                string[] parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 3 && parts[0] == "many")
                {
                    int count = int.Parse(parts[1], CultureInfo.InvariantCulture);
                    string script = "<script>for(let i=0;i<" + count.ToString(CultureInfo.InvariantCulture) + ";i++){const f=document.createElement('iframe');f.src=(i==0?'/slow/':i<100?'/file/':'/drip/')+i+'-" + parts[2] + "';document.body.append(f);}</script>";
                    await SendAsync(stream, "text/html", null, Encoding.UTF8.GetBytes("<html><body><p>" + string.Concat(Enumerable.Repeat("readable words ", 60)) + "</p>" + script + "</body></html>"));
                    return;
                }

                if (parts.Length == 3)
                {
                    string words = string.Concat(Enumerable.Repeat("readable words ", 60));
                    string click = parts[0] == "page" ? "<script>document.getElementById('a').click()</script>" : "";
                    await SendAsync(stream, "text/html", null, Encoding.UTF8.GetBytes($"<html><head><title>Files</title></head><body><h1>Your file</h1><p>{words}</p><a id=a href=\"/{parts[1]}/{parts[2]}\">Get {parts[2]}</a>{click}</body></html>"));
                    return;
                }

                if (parts.Length != 2)
                {
                    await stream.WriteAsync("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray(), _stop.Token);
                    return;
                }

                string name = parts[1];
                switch (parts[0])
                {
                    case "slow":
                        int pieces = (int)(SlowFor.TotalMilliseconds / 300);
                        await HeadAsync(stream, "application/octet-stream", name, pieces * 1000);
                        for (int i = 0; i < pieces; i++)
                        {
                            await stream.WriteAsync(new byte[1000], _stop.Token);
                            await Task.Delay(300, _stop.Token);
                        }

                        CutOffBySlowEnd = Volatile.Read(ref _cutOff);
                        break;
                    case "drip":
                        await HeadAsync(stream, "application/octet-stream", name, 90_000_000);
                        try
                        {
                            while (true)
                            {
                                await stream.WriteAsync(new byte[1000], _stop.Token);
                                await Task.Delay(50, _stop.Token);
                            }
                        }
                        catch (IOException)
                        {
                            Interlocked.Increment(ref _cutOff);
                        }

                        break;
                    case "big":
                        await HeadAsync(stream, "application/octet-stream", name, 90_000_000);
                        await stream.WriteAsync(new byte[1000], _stop.Token);
                        await Task.Delay(TimeSpan.FromSeconds(30), _stop.Token);
                        break;
                    case "stall":
                        await HeadAsync(stream, "application/octet-stream", name, 50_000);
                        await stream.WriteAsync(new byte[1000], _stop.Token);
                        await Task.Delay(TimeSpan.FromSeconds(60), _stop.Token);
                        break;
                    case "path":
                        await SendAsync(stream, "application/octet-stream", "..\\..\\" + name, Encoding.UTF8.GetBytes(BodyOf(name)));
                        break;
                    default:
                        await SendAsync(stream, "application/octet-stream", name, Encoding.UTF8.GetBytes(BodyOf(name)));
                        break;
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or IOException or SocketException or ObjectDisposedException)
            {
            }
        }
    }

    private async Task SendAsync(NetworkStream stream, string type, string? attachment, byte[] body)
    {
        await HeadAsync(stream, type, attachment, body.Length);
        await stream.WriteAsync(body, _stop.Token);
    }

    private async Task HeadAsync(NetworkStream stream, string type, string? attachment, long length) =>
        await stream.WriteAsync(Encoding.UTF8.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: " + type + "\r\n" + (attachment is null ? "" : "Content-Disposition: attachment; filename=\"" + attachment.Replace("\\", "\\\\", StringComparison.Ordinal) + "\"\r\n")
            + "Content-Length: " + length.ToString(CultureInfo.InvariantCulture) + "\r\nConnection: close\r\n\r\n"), _stop.Token);

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Stop();
        await _serving;
        _listener.Dispose();
        _stop.Dispose();
    }
}

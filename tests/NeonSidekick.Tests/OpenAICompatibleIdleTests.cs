using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.AI;
using NeonSidekick.Llm;

namespace NeonSidekick.Tests;

/// <summary>
/// The owned transport's idle limit (2026-12-17, the Mac pass): a botchat with no voice on SGLang lost its server now and then, each next
/// request sent 5 s after the last reply, the length of uvicorn's keep-alive, failing at once as <c>ResponseEnded</c>. A loopback server
/// stands for uvicorn at that moment: it answers the first request on a connection and closes the connection when a second one arrives.
/// </summary>
public sealed class OpenAICompatibleIdleTests : IDisposable
{
    private const string Reply = "{\"id\":\"c1\",\"object\":\"chat.completion\",\"created\":1,\"model\":\"m\",\"choices\":[{\"index\":0,"
        + "\"message\":{\"role\":\"assistant\",\"content\":\"hi\"},\"finish_reason\":\"stop\"}],\"usage\":{\"prompt_tokens\":1,\"completion_tokens\":1,\"total_tokens\":2}}";

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private int _connections;

    public OpenAICompatibleIdleTests()
    {
        _listener.Start();
        _ = AcceptAsync();
    }

    private LlmEndpoint Endpoint => new(new Uri("http://127.0.0.1:" + ((IPEndPoint)_listener.LocalEndpoint).Port + "/v1"), "m", "k", "test");

    [Fact]
    public void TheIdleLimit_IsUnderUvicornsFiveSecondKeepAlive()
    {
        // A second under it at most: .NET's sweep drops an idle connection up to about a second past the limit.
        Assert.InRange(OpenAICompatibleChatClient.IdleConnectionLimit, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3.5));
    }

    [Fact]
    public async Task AConnectionIdlePastTheLimit_IsNotReused_SoAServerClosingItDropsNothing()
    {
        using var http = OpenAICompatibleChatClient.Transport(TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(300));
        using IChatClient client = new OpenAICompatibleChatClient(Endpoint, TimeSpan.FromSeconds(10), http);

        await client.GetResponseAsync([new ChatMessage(ChatRole.User, "one")]);
        await Task.Delay(2000);   // past the limit and .NET's sweep, about a second apart (a 300 ms limit still reused one after 1 s)
        var second = await client.GetResponseAsync([new ChatMessage(ChatRole.User, "two")]);

        Assert.Equal("hi", second.Text);
        Assert.Equal(2, Volatile.Read(ref _connections));
    }

    /// <summary>The control: the same server and pause with .NET's own idle minute drop the second request, as the botchat's did.</summary>
    [Fact]
    public async Task WithoutTheLimit_TheReusedConnection_TheServerCloses_DropsTheRequest()
    {
        using var http = OpenAICompatibleChatClient.Transport(TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1));
        using IChatClient client = new OpenAICompatibleChatClient(Endpoint, TimeSpan.FromSeconds(10), http);

        await client.GetResponseAsync([new ChatMessage(ChatRole.User, "one")]);
        await Task.Delay(2000);
        var failure = await Assert.ThrowsAnyAsync<Exception>(() => client.GetResponseAsync([new ChatMessage(ChatRole.User, "two")]));

        Assert.True(Chain(failure).Any(e => e is HttpIOException { HttpRequestError: HttpRequestError.ResponseEnded }
            or HttpRequestException { HttpRequestError: HttpRequestError.ResponseEnded }), failure.ToString());
        Assert.Equal(1, Volatile.Read(ref _connections));
    }

    private static IEnumerable<Exception> Chain(Exception? e)
    {
        for (; e is not null; e = e.InnerException)
        {
            yield return e;
        }
    }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            Socket socket;
            try
            {
                socket = await _listener.AcceptSocketAsync(_stop.Token);
            }
            catch (Exception) when (_stop.IsCancellationRequested)
            {
                return;
            }

            Interlocked.Increment(ref _connections);
            _ = ServeAsync(socket);
        }
    }

    // One answer per connection, then a close as the next request arrives: uvicorn ending an idle connection just as a request comes.
    private async Task ServeAsync(Socket socket)
    {
        using (socket)
        {
            try
            {
                await ReadRequestAsync(socket);
                byte[] body = Encoding.UTF8.GetBytes(Reply);
                byte[] head = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: " + body.Length + "\r\n\r\n");
                await socket.SendAsync(head.Concat(body).ToArray(), _stop.Token);
                if (await ReadRequestAsync(socket))
                {
                    socket.Shutdown(SocketShutdown.Both);   // read whole first, so the close is a FIN, not a reset over unread bytes
                }
            }
            catch (Exception) when (_stop.IsCancellationRequested)
            {
            }
            catch (SocketException)
            {
            }
        }
    }

    // A request's head and body, by Content-Length or chunked (the SDK streams its body); false when the client closed first.
    private async Task<bool> ReadRequestAsync(Socket socket)
    {
        var seen = new List<byte>();
        var buffer = new byte[4096];
        while (true)
        {
            int read = await socket.ReceiveAsync(buffer, SocketFlags.None, _stop.Token);
            if (read == 0)
            {
                return false;
            }

            seen.AddRange(buffer.AsSpan(0, read).ToArray());
            string text = Encoding.ASCII.GetString(seen.ToArray());
            int end = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            if (end < 0)
            {
                continue;
            }

            string[] head = text[..end].Split("\r\n");
            if (head.Any(l => l.StartsWith("Transfer-Encoding:", StringComparison.OrdinalIgnoreCase) && l.Contains("chunked", StringComparison.OrdinalIgnoreCase)))
            {
                if (text.EndsWith("\r\n0\r\n\r\n", StringComparison.Ordinal))
                {
                    return true;
                }

                continue;
            }

            var line = head.FirstOrDefault(l => l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase));
            int length = line is null ? 0 : int.Parse(line["Content-Length:".Length..].Trim(), System.Globalization.CultureInfo.InvariantCulture);
            if (seen.Count >= end + 4 + length)
            {
                return true;
            }
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
        _stop.Dispose();
    }
}

using System.Buffers;
using System.Globalization;
using System.Net.WebSockets;
using System.Text.Json;

namespace NeonSidekick.Web;

/// <summary>A DevTools protocol failure: a command the browser answered with an error, a closed connection, a port never opened.</summary>
public sealed class DevToolsException(string message, bool tooLarge = false) : Exception(message)
{
    /// <summary>Whether the answer ran past <see cref="DevToolsClient.MaxMessageBytes"/> (2026-11-16, a picture too large to hand back).</summary>
    public bool TooLarge { get; } = tooLarge;
}

/// <summary>
/// The smallest Chrome DevTools Protocol client the headless browser needs (2026-10-11, the user's ask: wait for a page in real
/// time, so a bot check that counts real seconds can finish and reload). <c>--dump-dom</c> dumps at the load event, or after a
/// <c>--virtual-time-budget</c> of fast-forwarded timers that such a check sees through; the only way to watch the page as it
/// really runs is to ask it. The browser is started with <c>--remote-debugging-port=0</c> and writes the port it chose to
/// <see cref="ActivePortFile"/> in its profile folder; one WebSocket to that loopback endpoint carries commands one at a time,
/// each answer matched by its id and every event in between handed to <see cref="Event"/>, or skipped. JSON written with <see cref="Utf8JsonWriter"/> and read
/// with <see cref="JsonDocument"/>: no serializer context. The port is open only while the run lasts (at most
/// <see cref="HeadlessBrowser.Timeout"/>), on loopback, to a throwaway profile; <c>--remote-debugging-pipe</c> would close even
/// that, but on Windows it needs handles inherited into the child, which <see cref="System.Diagnostics.Process"/> cannot pass.
/// </summary>
public sealed class DevToolsClient : IAsyncDisposable
{
    /// <summary>The file Chromium writes in its profile folder once its DevTools port is open: the port, then the browser's path.</summary>
    public const string ActivePortFile = "DevToolsActivePort";

    /// <summary>The largest message read; a page's DOM rides one, so the cap is generous.</summary>
    public const int MaxMessageBytes = 64 * 1024 * 1024;

    private static readonly TimeSpan PortPollInterval = TimeSpan.FromMilliseconds(100);
    private readonly WebSocket _socket;
    private readonly int _maxMessageBytes;
    private int _nextId;

    /// <summary>
    /// Told of each event as a command's answer is waited for (2026-12-31, the browser downloads: its method and params, good only for the call), on
    /// the sender's own task; events only arrive then, so one who waits for them keeps asking something. Null drops them.
    /// </summary>
    public Action<string, JsonElement>? Event { get; set; }

    public DevToolsClient()
        : this(new ClientWebSocket(), MaxMessageBytes)
    {
    }

    /// <summary>Over a socket already made, with its own cap (the tests' seam: a fake socket and a small cap).</summary>
    internal DevToolsClient(WebSocket socket, int maxMessageBytes)
    {
        _socket = socket ?? throw new ArgumentNullException(nameof(socket));
        _maxMessageBytes = maxMessageBytes;
    }

    /// <summary>The browser endpoint named by <see cref="ActivePortFile"/>'s text (<c>9222\n/devtools/browser/&lt;id&gt;</c>), on 127.0.0.1; null for anything else. Pure; pinned.</summary>
    public static Uri? ParseActivePort(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var lines = text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length < 2
            || !int.TryParse(lines[0], NumberStyles.None, CultureInfo.InvariantCulture, out int port) || port is <= 0 or > 65535
            || !lines[1].StartsWith("/devtools/browser/", StringComparison.Ordinal))
        {
            return null;
        }

        return new Uri("ws://127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture) + lines[1]);
    }

    /// <summary>Waits for the browser to write <see cref="ActivePortFile"/> under <paramref name="userDataDirectory"/>; throws when <paramref name="exited"/> says it is gone first.</summary>
    public static async Task<Uri> WaitForEndpointAsync(string userDataDirectory, Func<bool> exited, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userDataDirectory);
        ArgumentNullException.ThrowIfNull(exited);
        string file = Path.Combine(userDataDirectory, ActivePortFile);
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (File.Exists(file))
                {
                    using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using var reader = new StreamReader(stream);
                    if (ParseActivePort(await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false)) is { } endpoint)
                    {
                        return endpoint;
                    }
                }
            }
            catch (IOException)
            {
                // Still being written: the next look reads it whole.
            }

            if (exited())
            {
                throw new DevToolsException("it exited before it opened its DevTools port");
            }

            await Task.Delay(PortPollInterval, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Opens the WebSocket, with no proxy: the endpoint is loopback, and a system proxy that does not bypass it would swallow the connection.</summary>
    public Task ConnectAsync(Uri endpoint, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        var socket = (ClientWebSocket)_socket;
        socket.Options.Proxy = null;
        return socket.ConnectAsync(endpoint, cancellationToken);
    }

    /// <summary>
    /// Sends <paramref name="method"/> with the params <paramref name="writeParams"/> writes (none when null), to the session
    /// <paramref name="sessionId"/> or the browser itself, and returns the answer's <c>result</c>; an <c>error</c> answer throws.
    /// </summary>
    public async Task<JsonElement> SendAsync(string method, Action<Utf8JsonWriter>? writeParams, string? sessionId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(method);
        int id = await WriteAsync(method, writeParams, sessionId, cancellationToken).ConfigureAwait(false);
        while (true)
        {
            using var message = await ReceiveAsync(id, cancellationToken).ConfigureAwait(false);
            if (message is null)
            {
                continue;   // an event or another command's reply past the cap: skipped
            }

            var root = message.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("id", out var answered) || answered.ValueKind != JsonValueKind.Number || answered.GetInt32() != id)
            {
                if (root.ValueKind == JsonValueKind.Object && !root.TryGetProperty("id", out _)
                    && root.TryGetProperty("method", out var name) && name.ValueKind == JsonValueKind.String)
                {
                    var parameters = root.TryGetProperty("params", out var given) ? given : default;
                    Event?.Invoke(name.GetString() ?? "", parameters);
                    if (sessionId is not null && name.ValueEquals("Target.detachedFromTarget") && parameters.ValueKind == JsonValueKind.Object
                        && parameters.TryGetProperty("sessionId", out var gone) && gone.ValueKind == JsonValueKind.String && gone.ValueEquals(sessionId))
                    {
                        throw new DevToolsException(method + ": the page is gone");   // it would never answer (2026-12-31: the tab of an address that is a file)
                    }
                }

                continue;
            }

            if (root.TryGetProperty("error", out var error))
            {
                string why = error.ValueKind == JsonValueKind.Object && error.TryGetProperty("message", out var text) && text.ValueKind == JsonValueKind.String
                    ? text.GetString() ?? ""
                    : error.GetRawText();
                throw new DevToolsException(method + ": " + why);
            }

            return root.TryGetProperty("result", out var result) ? result.Clone() : default;
        }
    }

    /// <summary>Sends <paramref name="method"/> to the browser and does not wait for an answer (<c>Browser.close</c>: the connection may go first).</summary>
    public async Task NotifyAsync(string method, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(method);
        await WriteAsync(method, null, null, cancellationToken).ConfigureAwait(false);
    }

    private async Task<int> WriteAsync(string method, Action<Utf8JsonWriter>? writeParams, string? sessionId, CancellationToken cancellationToken)
    {
        int id = ++_nextId;
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteNumber("id", id);
            writer.WriteString("method", method);
            if (sessionId is not null)
            {
                writer.WriteString("sessionId", sessionId);
            }

            writer.WriteStartObject("params");
            writeParams?.Invoke(writer);
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        await _socket.SendAsync(buffer.WrittenMemory, WebSocketMessageType.Text, endOfMessage: true, cancellationToken).ConfigureAwait(false);
        return id;
    }

    /// <summary>
    /// The next message whole; past the cap, null for one that isn't the reply to <paramref name="awaited"/>, drained without keeping its bytes
    /// (2026-11-17, the admin-themes-render review's #124: a large event during a draw was taken for a picture too large to hand back). A reply
    /// is told by its start, <c>{"id":N,</c>, which Chromium writes first; only the awaited reply past the cap throws <c>tooLarge</c>.
    /// </summary>
    private async Task<JsonDocument?> ReceiveAsync(int awaited, CancellationToken cancellationToken)
    {
        var chunk = ArrayPool<byte>.Shared.Rent(64 * 1024);
        try
        {
            using var message = new MemoryStream();
            bool skipping = false;
            while (true)
            {
                var received = await _socket.ReceiveAsync(chunk.AsMemory(), cancellationToken).ConfigureAwait(false);
                if (received.MessageType == WebSocketMessageType.Close)
                {
                    throw new DevToolsException("the browser closed the DevTools connection");
                }

                if (!skipping)
                {
                    message.Write(chunk, 0, received.Count);
                    if (message.Length > _maxMessageBytes)
                    {
                        if (IsReplyTo(message.GetBuffer().AsSpan(0, (int)message.Length), awaited))
                        {
                            throw new DevToolsException(string.Create(CultureInfo.InvariantCulture, $"a DevTools message over {_maxMessageBytes / (1024 * 1024)} MB"), tooLarge: true);
                        }

                        skipping = true;
                        message.SetLength(0);
                    }
                }

                if (received.EndOfMessage)
                {
                    return skipping ? null : JsonDocument.Parse(message.GetBuffer().AsMemory(0, (int)message.Length));
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(chunk);
        }
    }

    // Whether a message's start is the reply to the awaited id: {"id":N, or {"id":N}.
    private static bool IsReplyTo(ReadOnlySpan<byte> start, int awaited)
    {
        ReadOnlySpan<byte> head = "{\"id\":"u8;
        if (!start.StartsWith(head))
        {
            return false;
        }

        var digits = start[head.Length..];
        string id = awaited.ToString(CultureInfo.InvariantCulture);
        if (digits.Length <= id.Length)
        {
            return false;
        }

        for (int k = 0; k < id.Length; k++)
        {
            if (digits[k] != (byte)id[k])
            {
                return false;
            }
        }

        return digits[id.Length] is (byte)',' or (byte)'}';
    }

    public ValueTask DisposeAsync()
    {
        _socket.Dispose();
        return ValueTask.CompletedTask;
    }
}

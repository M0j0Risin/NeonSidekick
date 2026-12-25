using System.Text.Json;

namespace NeonSidekick.Viewer;

/// <summary>A line of the driven page's console: <paramref name="Kind"/> is <c>error</c>, <c>warning</c> or <c>uncaught</c>.</summary>
public sealed record BrowserMessage(string Kind, string Text, string Url, int Line);

/// <summary>
/// A request the driven page made. <paramref name="Size"/> is what came over the network (0: from the cache, or nothing yet); <paramref name="Failed"/>
/// is why it failed; <paramref name="SentBody"/> says only that one was sent. <paramref name="Readable"/>: the browser may still have its body.
/// </summary>
public sealed record BrowserRequest(int Number, string Method, string Url, string Type)
{
    public int Status { get; init; }

    public string Mime { get; init; } = "";

    public long Size { get; init; }

    public bool SentBody { get; init; }

    public string? Failed { get; init; }

    public bool Done { get; init; }

    public bool Readable { get; init; }

    /// <summary>Not over when the recording ended: how it went after isn't known (2026-12-24).</summary>
    public bool Unfinished { get; init; }

    /// <summary>A document of a frame inside the page, whose own requests may not be here.</summary>
    public bool Frame { get; init; }

    /// <summary>A failed request, or one answered with an error.</summary>
    public bool Bad => Failed is not null || Status >= 400;
}

/// <summary>
/// The driven page's messages and requests as they stand. <paramref name="Dropped"/>: older ones were let go at the caps.
/// <paramref name="Console"/> false: this system reads uncaught errors alone (a Mac). <paramref name="Full"/>: the browser's own list of the page's
/// requests ran full (a Mac, 2026-12-24), so later ones may be missing.
/// </summary>
public sealed record BrowserRecordView(IReadOnlyList<BrowserMessage> Messages, IReadOnlyList<BrowserRequest> Requests, bool Dropped, bool Console = true, bool Full = false);

/// <summary>Why a request's body isn't given.</summary>
public enum BrowserBodyMiss
{
    None,

    /// <summary>No request of that number on this page.</summary>
    Unknown,

    /// <summary>Recorded in an earlier reply, or let go: the page has to load again.</summary>
    Gone,

    /// <summary>No text (a picture, a font, a program).</summary>
    NotText,

    /// <summary>It never answered, or its answer was a redirect.</summary>
    Nothing,
}

/// <summary>A request's body: its text (cut at <see cref="BrowserRecord.MostBody"/> when <paramref name="Cut"/>), or why there is none.</summary>
public sealed record BrowserBody(BrowserRequest? Request, string? Text, bool Cut, BrowserBodyMiss Miss)
{
    public static BrowserBody None(BrowserBodyMiss miss, BrowserRequest? request = null) => new(request, null, false, miss);
}

/// <summary>
/// What the driven page logged and asked for (2026-12-23, the drive plan's Item #10): the last <see cref="MostRequests"/> requests and
/// <see cref="MostMessages"/> messages out of the DevTools events, only while the model drives. It lives with the window, not the drive, so a later
/// turn can still ask about a page that hasn't changed; no body, header or cookie is ever kept, and what the page <i>sent</i> is a yes or no (a
/// sign-in's body holds the password). Each entry belongs to a page, told by its document's loader id: a new document's request starts a new page, and
/// goes back when that load comes to nothing (a download, an answer of no content). Pure; the window's thread alone.
/// </summary>
/// <remarks>
/// The spike (2026-12-23, runtime 159): <c>Network</c>, <c>Log</c> and <c>Console</c> on go unnoticed by the pages that look for a debugger;
/// <c>Runtime</c> on doesn't, so an uncaught error, which only it tells, is read by a brief on and off, and only where
/// <see cref="Llm.Tools.BrowserControl"/> asks for it. Turning a domain on repeats what came before: <see cref="Listening"/> marks the end of that.
/// <para>
/// Since 2026-12-24 (the review of the last ten commits): the frame tree's answer (<see cref="At"/>) settles which frame is the page's own, and what
/// was heard before it is put right by it; a load begun over one still under way leaves the page really shown as the one to go back to; and what was
/// let go is told of the page it belonged to alone.
/// </para>
/// </remarks>
public sealed class BrowserRecord(TimeProvider time)
{
    public const int MostRequests = 200;

    public const int MostMessages = 200;

    /// <summary>The longest message or address kept.</summary>
    public const int MostText = 2000;

    /// <summary>The longest body given, in characters.</summary>
    public const int MostBody = 2_000_000;

    /// <summary>The events heard, in DevTools' names.</summary>
    public static IReadOnlyList<string> Events { get; } =
    [
        "Network.requestWillBeSent", "Network.responseReceived", "Network.loadingFinished", "Network.loadingFailed", "Log.entryAdded", "Console.messageAdded",
    ];

    private readonly TimeProvider _time = time ?? throw new ArgumentNullException(nameof(time));
    private readonly List<Request> _requests = [];
    private readonly List<Message> _messages = [];
    private readonly DriveSpans _spans = new();
    private readonly HashSet<string> _listening = new(StringComparer.Ordinal);
    private readonly HashSet<string> _dropped = new(StringComparer.Ordinal);   // the pages older entries of were let go
    private string _page = "";
    private string _before = "";   // the page shown while _page's load is under way, else the one before it
    private bool _loading;         // whether _page's document is still to come
    private string? _frame;
    private bool _on;
    private int _session;
    private int _last;

    private abstract class Entry
    {
        /// <summary>The page it is told of.</summary>
        public required string Page { get; set; }

        /// <summary>The document it came under, which a load that failed shows the browser's own error page by.</summary>
        public required string Loader { get; set; }

        public required int Session { get; init; }
    }

    private sealed class Message : Entry
    {
        public required BrowserMessage Shown { get; init; }
    }

    private sealed class Request : Entry
    {
        public required BrowserRequest Shown { get; set; }

        public required string Id { get; init; }

        public required string Frame { get; init; }

        public required bool Document { get; init; }

        /// <summary>The window's own document, not a frame's.</summary>
        public bool Main { get; set; }

        public bool Redirected { get; set; }
    }

    private IEnumerable<Entry> Entries => _requests.Concat<Entry>(_messages);

    /// <summary>Recording begins: a drive's start.</summary>
    public void Start()
    {
        if (_on)
        {
            return;
        }

        _on = true;
        _session++;
        _listening.Clear();
        _spans.Start(Now);
    }

    /// <summary>Recording ends; what is held stays, its bodies don't.</summary>
    public void Stop()
    {
        if (!_on)
        {
            return;
        }

        _on = false;
        _spans.Stop(Now);
        foreach (var request in _requests.Where(r => r.Session == _session && !r.Shown.Done))
        {
            request.Shown = request.Shown with { Unfinished = true };   // it may still be answered, unheard (2026-12-24)
        }
    }

    /// <summary>Everything let go: the window taken over or closed.</summary>
    public void Clear()
    {
        _requests.Clear();
        _messages.Clear();
        _spans.Clear();
        _dropped.Clear();
        _page = _before = "";
        _loading = false;
        if (_on)
        {
            _spans.Start(Now);
        }
    }

    private long Now => _time.GetUtcNow().ToUnixTimeMilliseconds();

    /// <summary>The domain <paramref name="name"/> (<c>Log</c>, <c>Console</c>) is on, what it repeated heard: its events count from here.</summary>
    public void Listening(string name) => _listening.Add(name);

    /// <summary>
    /// The page shown as recording began, by the browser's frame tree: its frame and its document. The answer comes after the first events, so those
    /// are put right by it: a document taken for the page's that was a frame's, and what was told of a page left since. A load begun meanwhile stays
    /// the page, this one the page it goes back to.
    /// </summary>
    public void At(string frame, string loader)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(loader);
        _frame = frame;
        Request? begun = null;
        foreach (var request in _requests.Where(r => r.Session == _session && r.Document))
        {
            request.Main = request.Frame == frame;
            request.Shown = request.Shown with { Frame = !request.Main };
            if (request.Main && !Nothing(request))
            {
                begun = request;
            }
            else if (request.Main && begun?.Loader == request.Loader)
            {
                begun = null;   // sent on to another address, and nothing came of that
            }
        }

        if (begun is not null && begun.Loader != loader)
        {
            (_page, _before, _loading) = (begun.Loader, loader, true);
        }
        else
        {
            if (_page != loader)
            {
                (_page, _before) = (loader, "");
            }

            _loading = false;
        }

        foreach (var entry in Entries.Where(e => e.Session == _session && e.Page != _page && e.Page != _before && !IsLoad(e.Page)))
        {
            entry.Page = loader;
            if (entry is Message)
            {
                entry.Loader = loader;
            }
        }
    }

    // A main document that came to nothing: it failed (a download, a cancelled load), or was answered with no content.
    private static bool Nothing(Request request) => request.Shown.Failed is not null || request.Shown.Status is 204 or 205;

    // The document of a load that is a page here, not one gone back from.
    private bool IsLoad(string loader) => _requests.Exists(r => r.Main && r.Loader == loader && r.Page == loader && r.Session == _session);

    // The document loader is here (its own requests come, or it is whole): there is no going back from it, and it is what a newer load goes back to.
    private void Came(string loader)
    {
        if (loader == _page)
        {
            _loading = false;
        }
        else if (_loading && loader != _before && IsLoad(loader))
        {
            _before = loader;
        }
    }

    // A document that came to nothing: the page before it is still the one shown, and what was heard meanwhile is its. A page that failed to load
    // shows the browser's own, under this same loader, which View still finds it by.
    private void GoBack(Request request)
    {
        if (!request.Main || request.Page != request.Loader || (request.Loader == _page && !_loading && request.Shown.Failed is not null))
        {
            return;
        }

        string from = request.Loader;
        foreach (var entry in Entries.Where(e => e.Page == from))
        {
            entry.Page = _before;
        }

        if (_dropped.Remove(from))
        {
            _dropped.Add(_before);
        }

        if (_page == from)
        {
            _page = _before;
            _loading = false;
        }
    }

    /// <summary>A DevTools event of <see cref="Events"/>, its parameters as JSON; one it can't read is passed over.</summary>
    public void Take(string name, string json)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(json);
        if (!_on)
        {
            return;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            switch (name)
            {
                case "Network.requestWillBeSent":
                    Sent(root);
                    break;
                case "Network.responseReceived" when Find(root) is { } answered:
                    Answered(answered, root.GetProperty("response"), root);
                    if (Nothing(answered))
                    {
                        GoBack(answered);
                    }
                    else if (answered.Main)
                    {
                        // The page is coming: what was said before its answer was the old one's alone (Say).
                        foreach (var message in _messages.Where(m => m.Loader == answered.Loader && m.Page != m.Loader))
                        {
                            message.Loader = message.Page;
                        }
                    }

                    break;
                case "Network.loadingFinished" when Find(root) is { } done:
                    done.Shown = done.Shown with { Done = true, Size = (long)Number(root, "encodedDataLength"), Readable = done.Shown.Status is not 204 and not 205 and not 304 };
                    if (done.Main)
                    {
                        Came(done.Loader);
                    }

                    break;
                case "Network.loadingFailed" when Find(root) is { } failed:
                    failed.Shown = failed.Shown with { Done = true, Failed = Why(root) };
                    GoBack(failed);
                    break;
                case "Log.entryAdded" when _listening.Contains("Log") && root.TryGetProperty("entry", out var entry):
                    if (Text(entry, "level") is "error" or "warning")
                    {
                        Say(new BrowserMessage(Text(entry, "level"), Cut(Text(entry, "text")), Cut(Text(entry, "url")), LineOf(entry, "lineNumber", 1)));
                    }

                    break;
                case "Console.messageAdded" when _listening.Contains("Console") && root.TryGetProperty("message", out var said):
                    // The page's own console calls: the browser's messages come by Log.
                    if (Text(said, "source") == "console-api" && Text(said, "level") is "error" or "warning")
                    {
                        Say(new BrowserMessage(Text(said, "level"), Cut(Text(said, "text")), Cut(Text(said, "url")), LineOf(said, "line", 0)));
                    }

                    break;
            }
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            // An event of another shape: nothing to add.
        }
    }

    private void Sent(JsonElement root)
    {
        var request = root.GetProperty("request");
        string url = Text(request, "url"), type = Text(root, "type"), id = Text(root, "requestId"), loader = Text(root, "loaderId"), frame = Text(root, "frameId");
        if (url.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || type == "Preflight")
        {
            return;
        }

        bool document = type == "Document";
        bool main = document && (_frame is null || frame == _frame);
        if (Find(root) is { } hop)
        {
            // A redirect: the same request sent on, so the one before it is answered and has no body of its own.
            if (root.TryGetProperty("redirectResponse", out var moved))
            {
                Answered(hop, moved, root);
            }

            hop.Redirected = true;
            hop.Shown = hop.Shown with { Done = true };
        }
        else if (main)
        {
            _frame ??= frame;
            string left = _page;   // kept too while it isn't known to have come: it may be the page shown
            _before = _loading ? _before : _page;
            _page = loader;
            _loading = true;
            bool Old(string page) => page != _page && page != _before && page != left;
            _requests.RemoveAll(r => Old(r.Page));
            _messages.RemoveAll(m => Old(m.Page));
            _dropped.RemoveWhere(Old);
        }
        else if (!document && frame == _frame)
        {
            Came(loader);
        }

        _requests.Add(new Request
        {
            Id = id,
            Loader = loader,
            Session = _session,
            Frame = frame,
            Document = document,
            Main = main,
            Page = (_before.Length > 0 && loader == _before) || IsLoad(loader) ? loader : _page,   // the old page's last requests come after the new one's first
            Shown = new BrowserRequest(++_last, Cut(Text(request, "method")), Cut(url), type)
            {
                SentBody = request.TryGetProperty("hasPostData", out var body) && body.ValueKind == JsonValueKind.True,
                Frame = document && !main,
            },
        });
        if (_requests.Count > MostRequests)
        {
            _dropped.Add(_requests[0].Page);
            _requests.RemoveAt(0);
        }
    }

    private static void Answered(Request request, JsonElement response, JsonElement root)
    {
        string type = Text(root, "type");
        request.Shown = request.Shown with
        {
            Status = (int)Number(response, "status"),
            Mime = Cut(Text(response, "mimeType")),
            Type = type.Length > 0 ? type : request.Shown.Type,
        };
    }

    // Said while a load waits for its answer (2026-12-25, the review's #22), it is the page's still shown: none of the new document's scripts has run. Its
    // loader stays the new one's until the answer comes, since a load that fails says so in a line of its own, found by that. The event names no document,
    // so what the old page says as it goes, after the answer, still counts as the new one's.
    private void Say(BrowserMessage message)
    {
        bool waits = _loading && _before.Length > 0 && _requests.FindLast(r => r.Main && r.Loader == _page && r.Session == _session) is { Shown.Status: 0 };
        _messages.Add(new Message { Page = waits ? _before : _page, Loader = _page, Session = _session, Shown = message });
        if (_messages.Count > MostMessages)
        {
            _dropped.Add(_messages[0].Page);
            _messages.RemoveAt(0);
        }
    }

    private Request? Find(JsonElement root)
    {
        string id = Text(root, "requestId");
        return _requests.FindLast(r => r.Id == id && r.Session == _session);
    }

    private static string Why(JsonElement root)
    {
        string blocked = Text(root, "blockedReason");
        string cors = root.TryGetProperty("corsErrorStatus", out var status) ? Text(status, "corsError") : "";
        string text = Text(root, "errorText");
        return Cut(cors.Length > 0 ? "CORS: " + cors
            : blocked.Length > 0 ? "blocked: " + blocked
            : root.TryGetProperty("canceled", out var canceled) && canceled.ValueKind == JsonValueKind.True ? "canceled"
            : text.Length > 0 ? text : "failed");
    }

    /// <summary>What is held of the page whose document is <paramref name="loader"/>, with the uncaught errors a look just read (<see cref="Uncaught"/>).</summary>
    public BrowserRecordView View(string loader, IReadOnlyList<BrowserMessage>? uncaught = null)
    {
        ArgumentNullException.ThrowIfNull(loader);
        return new BrowserRecordView(
            [.. uncaught ?? [], .. _messages.Where(m => Of(m, loader)).Select(m => m.Shown)],
            [.. _requests.Where(r => Of(r, loader)).Select(r => r.Shown with { Readable = MissOf(r) == BrowserBodyMiss.None })],
            _dropped.Contains(loader));
    }

    private static bool Of(Entry entry, string loader) => entry.Page == loader || entry.Loader == loader;

    /// <summary>The browser's id of request <paramref name="number"/> of that page, to ask it for the body; null with why not.</summary>
    public (string? Id, BrowserRequest? Request, BrowserBodyMiss Miss) Body(string loader, int number)
    {
        ArgumentNullException.ThrowIfNull(loader);
        if (_requests.Find(r => r.Shown.Number == number && Of(r, loader)) is not { } request)
        {
            return (null, null, BrowserBodyMiss.Unknown);
        }

        var miss = MissOf(request);
        return (miss == BrowserBodyMiss.None ? request.Id : null, request.Shown, miss);
    }

    private BrowserBodyMiss MissOf(Request request) =>
        request.Redirected || request.Shown is { Readable: false } ? BrowserBodyMiss.Nothing
        : !IsText(request.Shown.Mime) ? BrowserBodyMiss.NotText
        : request.Session != _session || !_on ? BrowserBodyMiss.Gone
        : BrowserBodyMiss.None;

    /// <summary>Whether a media type is text: JSON, XML, a script or anything under <c>text/</c>.</summary>
    public static bool IsText(string mime)
    {
        ArgumentNullException.ThrowIfNull(mime);
        string type = mime.Split(';')[0].Trim().ToLowerInvariant();
        return type.StartsWith("text/", StringComparison.Ordinal) || type.EndsWith("+json", StringComparison.Ordinal) || type.EndsWith("+xml", StringComparison.Ordinal)
            || type is "application/json" or "application/xml" or "application/javascript" or "application/x-javascript" or "application/ecmascript"
                or "application/x-ndjson" or "application/ndjson" or "application/jsonl" or "application/graphql" or "application/yaml" or "application/x-yaml"
                or "application/x-www-form-urlencoded" or "application/manifest+json";
    }

    /// <summary>
    /// A <c>Runtime.exceptionThrown</c> event as a message, or null: one thrown while nothing recorded is the user's own time, and left out (turning
    /// the domain on repeats every one the page has).
    /// </summary>
    public BrowserMessage? Uncaught(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            long at = (long)Number(root, "timestamp");
            if (!_spans.Holds(at))
            {
                return null;
            }

            var details = root.GetProperty("exceptionDetails");
            string text = Text(details, "text");
            if (details.TryGetProperty("exception", out var thrown))
            {
                string said = Text(thrown, "description");
                said = said.Length > 0 ? said.Split('\n')[0] : thrown.TryGetProperty("value", out var value) ? value.ToString() : "";
                text = said.Length > 0 ? said : text;
            }

            string url = Text(details, "url");
            int line = LineOf(details, "lineNumber", 1);
            if (url.Length == 0 && details.TryGetProperty("stackTrace", out var stack) && stack.TryGetProperty("callFrames", out var frames)
                && frames.ValueKind == JsonValueKind.Array && frames.GetArrayLength() > 0)
            {
                url = Text(frames[0], "url");
                line = LineOf(frames[0], "lineNumber", 1);
            }

            return new BrowserMessage("uncaught", Cut(text), Cut(url), line);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return null;
        }
    }

    /// <summary>The body out of <c>Network.getResponseBody</c>'s answer, cut at <see cref="MostBody"/>; null for an answer of another shape.</summary>
    public static (string Text, bool Cut)? ReadBody(string? json)
    {
        try
        {
            using var document = JsonDocument.Parse(json ?? "");
            string body = document.RootElement.GetProperty("body").GetString() ?? "";
            if (document.RootElement.TryGetProperty("base64Encoded", out var encoded) && encoded.ValueKind == JsonValueKind.True)
            {
                body = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(body));
            }

            return body.Length > MostBody ? (Files.TextCut.Safe(body, MostBody), true) : (body, false);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return null;
        }
    }

    private static string Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";

    private static double Number(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : 0;

    // DevTools counts lines from 0 in some events and from 1 in others.
    private static int LineOf(JsonElement element, string name, int add) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetInt32() + add : 0;

    private static string Cut(string text) => text.Length <= MostText ? text : Files.TextCut.Safe(text, MostText) + "…";
}

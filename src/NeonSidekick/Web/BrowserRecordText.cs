using System.Globalization;
using System.Text;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Viewer;

namespace NeonSidekick.Web;

/// <summary>
/// The words of <c>browser_log</c>, <c>browser_response</c> and <c>browser_fetch</c> (2026-12-23, the drive plan's Items #10 and #11). None starts with
/// <see cref="BrowserControlText.PageMarker"/>: a later page's answer cuts the older ones that do, and data the model read must outlive its next click.
/// What the page wrote is fenced and its secrets hidden, best effort. Pure.
/// </summary>
public static class BrowserRecordText
{
    /// <summary>The most rows of one answer.</summary>
    public const int MaxRows = 50;

    private const int RowChars = 400;

    public const string Moved = "The page changed while it was read, so nothing is shown: try again.";

    public const string WhatOptions = "Error: what must be errors or requests.";

    public const string RequestNeeded = "Error: request is required: a number from browser_log's requests.";

    public const string UncaughtLeftOut = "Errors the page never caught are left out here: a site could notice their reading. They show on this machine's and your LAN's sites.";

    public const string MacErrors = "Only the errors the page never caught show here; what it writes to its console isn't read on a Mac.";

    public const string FramesLeftOut = "The page has frames: what a frame of another site asked for itself isn't here.";

    public const string OlderDropped = "Older entries were let go.";

    private const string Since = "recorded while you drove it";

    private static string N(long number) => number.ToString("N0", CultureInfo.InvariantCulture);

    public static string Errors(BrowserRecordView view, string page, string filter, int offset, bool uncaught)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(filter);
        var all = view.Messages.Where(m => Holds(filter, m.Text, m.Url)).ToList();
        var notes = new List<string>();
        if (!view.Console)
        {
            notes.Add(MacErrors);
        }
        else if (!uncaught)
        {
            notes.Add(UncaughtLeftOut);
        }

        return Listed("errors and warnings", all, page, filter, offset, view.Dropped, notes, (m, i) =>
            N(i) + ". " + m.Kind + " · " + Shown(ToolRedaction.Data(m.Text)) + (m.Url.Length > 0 ? " (" + Shown(ToolRedaction.Address(m.Url)) + (m.Line > 0 ? ":" + m.Line.ToString(CultureInfo.InvariantCulture) : "") + ")" : ""));
    }

    /// <summary>The page's requests, the failed ones first, each by the number <c>browser_response</c> takes.</summary>
    public static string Requests(BrowserRecordView view, string page, string filter, int offset)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(filter);
        var all = view.Requests.Where(r => Holds(filter, r.Url, r.Mime, r.Type, r.Method, r.Status.ToString(CultureInfo.InvariantCulture))).OrderByDescending(r => r.Bad).ThenBy(r => r.Number).ToList();
        return Listed("requests", all, page, filter, offset, view.Dropped, view.Requests.Any(r => r.Frame) ? [FramesLeftOut] : [], (r, _) => Row(r));
    }

    /// <summary>One request: <c>#12 POST 500 · fetch · application/json · 1,204 bytes · address (sent a body)</c>.</summary>
    public static string Row(BrowserRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var row = new StringBuilder("#").Append(request.Number.ToString(CultureInfo.InvariantCulture));
        if (request.Method.Length > 0)
        {
            row.Append(' ').Append(Shown(request.Method));
        }

        row.Append(' ').Append(request.Failed is { } failed ? "failed: " + Shown(failed)
            : request.Status > 0 ? request.Status.ToString(CultureInfo.InvariantCulture) : request.Done ? "no status" : "no answer yet");
        if (request.Type.Length > 0)
        {
            row.Append(" · ").Append(Shown(request.Type.ToLowerInvariant()));
        }

        if (request.Mime.Length > 0)
        {
            row.Append(" · ").Append(Shown(request.Mime));
        }

        if (request.Size > 0)
        {
            row.Append(" · ").Append(N(request.Size)).Append(" bytes");
        }

        row.Append(" · ").Append(Shown(ToolRedaction.Address(request.Url)));
        return request.SentBody ? row.Append(" (sent a body)").ToString() : row.ToString();
    }

    private static bool Holds(string filter, params ReadOnlySpan<string> texts)
    {
        if (filter.Length == 0)
        {
            return true;
        }

        foreach (string text in texts)
        {
            if (text.Contains(filter, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string Listed<T>(string what, List<T> all, string page, string filter, int offset, bool dropped, IEnumerable<string> notes, Func<T, int, string> row)
    {
        var answer = new StringBuilder("The page's ").Append(what).Append(", ").Append(Since);
        if (filter.Length > 0)
        {
            answer.Append(", holding ").Append(UntrustedText.Fenced(filter));
        }

        answer.Append(" · ").Append(UntrustedText.Fenced(ToolRedaction.Address(page))).Append('\n');
        if (all.Count == 0)
        {
            answer.Append("None.");
        }
        else if (offset >= all.Count)
        {
            answer.Append("offset ").Append(N(offset)).Append(" is past the last of ").Append(N(all.Count)).Append('.');
        }
        else
        {
            var rows = all.Skip(offset).Take(MaxRows).Select((item, i) => row(item, offset + i + 1)).ToList();
            int end = offset + rows.Count;
            answer.Append(N(offset + 1)).Append('–').Append(N(end)).Append(" of ").Append(N(all.Count));
            if (end < all.Count)
            {
                answer.Append("; continue with offset ").Append(end.ToString(CultureInfo.InvariantCulture));
            }

            answer.Append('\n').Append(UntrustedText.Quote(string.Join('\n', rows)));
        }

        foreach (string note in dropped ? notes.Prepend(OlderDropped) : notes)
        {
            answer.Append('\n').Append(note);
        }

        return UntrustedText.WithNote(answer.ToString());
    }

    // One value of the page's on a row: one line, cut, its hiding characters escaped (the rows are fenced together).
    private static string Shown(string text) => UntrustedText.Cut(UntrustedText.OneLine(text), RowChars);

    /// <summary>A text body: a line of what it is, then the text windowed, or the passages <paramref name="find"/> asks for, as <c>web_fetch</c> gives a page's.</summary>
    public static string Body(string lead, string url, string mime, string text, bool cut, int offset, string find)
    {
        ArgumentNullException.ThrowIfNull(lead);
        ArgumentNullException.ThrowIfNull(find);
        string address = ToolRedaction.Address(url);
        if (text.Length == 0)
        {
            return UntrustedText.WithNote(lead + "\nIt has no text. " + UntrustedText.Fenced(address));
        }

        var page = new FetchResult(FetchOutcome.Ok, address, address, 200, mime, null, ToolRedaction.Data(text), WebText.WindowEngine, "", Truncated: false);
        var words = WebFetchTool.FindWords(find);
        string shown = words.Count > 0 ? WebFetchTool.FormatFind(page, words, offset) : WebFetchTool.Format(page, offset);
        return lead + (cut ? "\nOnly its first " + N(BrowserRecord.MostBody) + " characters were read." : "") + "\n" + shown;
    }

    public static string ResponseLead(BrowserRequest request) => "The answer to request " + UntrustedText.Fenced(Row(request with { Url = "" }).TrimEnd(' ', '·')) + ":";

    /// <summary>Why a request's body isn't given.</summary>
    public static string NoBody(int number, BrowserBody body)
    {
        ArgumentNullException.ThrowIfNull(body);
        string request = "Request #" + number.ToString(CultureInfo.InvariantCulture);
        return body.Miss switch
        {
            BrowserBodyMiss.Unknown => request + " isn't one of this page's: list them with browser_log (what requests).",
            BrowserBodyMiss.Gone => request + "'s answer is gone: the browser keeps them only while you drive, in the same reply. Load the page again to read it.",
            BrowserBodyMiss.NotText => request + "'s answer isn't text (" + UntrustedText.Fenced(body.Request?.Mime ?? "") + ").",
            _ => request + " has no answer to show: it failed, was sent on to another address, or hasn't finished.",
        };
    }

    // ── browser_fetch ──

    public const string UrlNeeded = "Error: url is required: an address of the page's own site.";

    /// <summary>An address off the page's origin, with the other ways to it.</summary>
    public static string OtherSite(string site, string page, bool bodies) =>
        $"Not read: {UntrustedText.Fenced(site)} isn't the page's own site ({UntrustedText.Fenced(page)}; another subdomain, port or scheme is another site). "
        + (bodies ? "What the page itself loaded from there is in browser_log and browser_response; or open that address with open_url." : "Open that address with open_url instead.");

    public static string FetchLead(int status, string mime) =>
        "Read from the page's site, signed in as the user is there: " + (status > 0 ? status.ToString(CultureInfo.InvariantCulture) : "no status") + (mime.Length > 0 ? ", " + UntrustedText.Fenced(mime) : "") + ".";

    /// <summary>Why a read gave nothing (<see cref="BrowserFetched.Why"/>).</summary>
    public static string NotFetched(BrowserFetched read)
    {
        ArgumentNullException.ThrowIfNull(read);
        return read.Why switch
        {
            "moved" => "Not read: the page moved to another site first.",
            "gone" => "The page changed before the answer came, so there is none.",
            "barred" => "Not read: the site's own rules (its content policy) don't let this page read that address.",
            "type" => "Not shown: the answer isn't text (" + UntrustedText.Fenced(read.Type) + ", status " + read.Status.ToString(CultureInfo.InvariantCulture) + ").",
            "late" => "Not read: the site didn't answer in " + (BrowserScripts.FetchMilliseconds / 1000).ToString(CultureInfo.InvariantCulture) + " seconds.",
            _ => "Not read: the site didn't answer, or it sent the read on to another site, which isn't followed.",
        };
    }

    public const string FetchTitle = "🌐 Let the model read this site's data?";

    /// <summary>The longest address the question shows.</summary>
    private const int AskedChars = 100;

    public static string FetchCaption(string host, string address) =>
        $"Let the model read data straight from {UntrustedText.Fenced(host)}, signed in as you? First: {UntrustedText.Fenced(UntrustedText.Cut(UntrustedText.OneLine(ToolRedaction.Address(address)), AskedChars))}\n"
        + "It only reads, but a badly built site can change something on a read (a sign-out or unsubscribe address).";

    public static string AuditFetched(string host) => $"The model read an address straight from {host}.";
}

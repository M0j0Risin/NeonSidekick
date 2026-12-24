using System.Globalization;
using System.Text;
using System.Text.Json;
using NeonSidekick.Llm.Tools;

namespace NeonSidekick.Web;

/// <summary>One interactive element on the driven page (<see cref="Viewer.BrowserScripts.List"/>): its number, role, name, state, whether it shows and its fingerprint.</summary>
public sealed record BrowserElement(int Index, string Role, string Name, string State, bool InView, bool Covered, string Key);

/// <summary>The driven page's element list: its address and title, whether a bot check or the Web UI shows, and the scroll.</summary>
public sealed record BrowserElementList(
    string Url, string Title, bool Gate, bool Ours, int Total, int ScrollY, int ScrollHeight, int ViewHeight, IReadOnlyList<BrowserElement> Items);

/// <summary>An element found again for an act (<see cref="Viewer.BrowserScripts.Resolve"/>), or why not (<see cref="Why"/>: gone, changed).</summary>
public sealed record BrowserTarget(bool Ok, string? Why, double X, double Y, bool InView, bool Covered, string Field, string Role, string Name, string Href, string Action, string Method, bool Disabled,
    bool Submits = false)
{
    /// <summary>The element's rectangle as fractions of the page's visible part (2026-12-23, the ring's); null when unread, as for a frame.</summary>
    public Viewer.BrowserBox? Box { get; init; }
}

/// <summary>The driven page's state (<see cref="Viewer.BrowserScripts.State"/>), its DOM mark (<see cref="Dom"/>) for the settle.</summary>
public sealed record BrowserPageState(string Url, string Title, string ReadyState, bool Gate, bool Ours, string Dom);

/// <summary>
/// What a read of the page's own site gave (2026-12-23, <see cref="Viewer.BrowserScripts.FetchStart"/>): still <paramref name="Pending"/>, or why
/// there is none (<c>moved</c>, <c>gone</c>, <c>barred</c> by the site's policy, <c>type</c>, <c>late</c>, <c>failed</c>), or its text.
/// </summary>
public sealed record BrowserFetched(bool Pending, string? Why, int Status, string Type, string Url, string Body, bool Cut);

/// <summary>The driven page's DOM (<see cref="Viewer.BrowserScripts.Html"/>).</summary>
public sealed record BrowserPageHtml(string Url, string Title, string Html, bool Gate, bool Ours);

/// <summary>
/// The driven page's scripts' answers read and the element list written for the model (2026-12-09, the twinkling-stream plan's Item #1). Every
/// name and value the page wrote is fenced (<see cref="UntrustedText"/>). Null for an answer that doesn't parse. Pure.
/// </summary>
public static class BrowserElements
{
    /// <summary>The most rows one list shows.</summary>
    public const int MaxRows = 60;

    /// <summary>The most characters one list's rows take.</summary>
    public const int MaxChars = 4000;

    public static BrowserElementList? ParseList(string? json) => Read(json, root =>
    {
        var items = new List<BrowserElement>();
        if (root.TryGetProperty("e", out var e) && e.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in e.EnumerateArray())
            {
                items.Add(new BrowserElement(Int(item, "i"), Str(item, "r"), Str(item, "n"), Str(item, "s"), Bool(item, "v"), Bool(item, "c"), Str(item, "k")));
            }
        }

        return new BrowserElementList(Str(root, "u"), Str(root, "t"), Bool(root, "g"), Bool(root, "o"), Int(root, "n"), Int(root, "sy"), Int(root, "sh"), Int(root, "vh"), items);
    });

    public static BrowserTarget? ParseTarget(string? json) => Read(json, root => new BrowserTarget(
        Bool(root, "ok"), root.TryGetProperty("why", out var why) ? why.GetString() : null, Num(root, "x"), Num(root, "y"), Bool(root, "v"), Bool(root, "c"),
        Str(root, "f"), Str(root, "r"), Str(root, "n"), Str(root, "h"), Str(root, "a"), Str(root, "m"), Bool(root, "d"), Bool(root, "s")) { Box = Box(root) });

    /// <summary>A Mac's record of the page (<see cref="Viewer.BrowserScripts.Record"/>): uncaught errors alone, and requests without a method or a body.</summary>
    public static Viewer.BrowserRecordView? ParseRecord(string? json) => Read(json, root =>
    {
        var errors = new List<Viewer.BrowserMessage>();
        if (root.TryGetProperty("e", out var e) && e.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in e.EnumerateArray())
            {
                errors.Add(new Viewer.BrowserMessage("uncaught", Str(item, "t"), Str(item, "u"), Int(item, "l")));
            }
        }

        var requests = new List<Viewer.BrowserRequest>();
        if (root.TryGetProperty("r", out var r) && r.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in r.EnumerateArray())
            {
                requests.Add(new Viewer.BrowserRequest(requests.Count + 1, "", Str(item, "u"), Str(item, "k")) { Status = Int(item, "s"), Size = Int(item, "z"), Done = true });
            }
        }

        return new Viewer.BrowserRecordView(errors, requests, Bool(root, "d"), Console: false, Full: Bool(root, "f"));
    });

    /// <summary>A read's answer (<see cref="Viewer.BrowserScripts.FetchTake"/>).</summary>
    public static BrowserFetched? ParseFetched(string? json) => Read(json, root => new BrowserFetched(
        Bool(root, "p"), root.TryGetProperty("w", out var why) ? why.GetString() : null, Int(root, "s"), Str(root, "t"), Str(root, "u"), Str(root, "b"), Bool(root, "c")));

    /// <summary>The focused element (<see cref="Viewer.BrowserScripts.Focused"/>) as a target with no place: Ok false when nothing has the focus.</summary>
    public static BrowserTarget? ParseFocus(string? json) => Read(json, root => new BrowserTarget(
        Bool(root, "ok"), null, 0, 0, true, false, Str(root, "f"), Str(root, "r"), Str(root, "n"), "", Str(root, "a"), Str(root, "m"), false, Bool(root, "s")) { Box = Box(root) });

    public static BrowserPageState? ParseState(string? json) => Read(json, root =>
        new BrowserPageState(Str(root, "u"), Str(root, "t"), Str(root, "r"), Bool(root, "g"), Bool(root, "o"), Str(root, "m")));

    public static BrowserPageHtml? ParseHtml(string? json) => Read(json, root =>
        new BrowserPageHtml(Str(root, "u"), Str(root, "t"), Str(root, "h"), Bool(root, "g"), Bool(root, "o")));

    /// <summary>How the scroll moved (<see cref="Viewer.BrowserScripts.Scroll"/>), in CSS pixels; null when unread.</summary>
    public static int? ParseScroll(string? json) => Read<int?>(json, root => Int(root, "moved"));

    /// <summary>
    /// The page's title and address fenced, then its elements: those in view, or (<paramref name="all"/>) every one from <paramref name="offset"/>,
    /// at most <see cref="MaxRows"/> rows and <see cref="MaxChars"/> characters, then the scroll.
    /// </summary>
    public static string Format(BrowserElementList list, bool all = false, int offset = 0)
    {
        ArgumentNullException.ThrowIfNull(list);
        var sb = new StringBuilder();
        sb.Append("Title: ").Append(UntrustedText.QuoteOr(list.Title, "(none)")).Append('\n');
        sb.Append("URL: ").Append(UntrustedText.Fenced(list.Url)).Append('\n');
        var rows = (all ? list.Items.Where(i => i.Index > offset) : list.Items.Where(i => i.InView)).ToList();
        if (rows.Count == 0)
        {
            sb.Append(BrowserControlText.NoneInView).Append('\n');
        }
        else
        {
            // The rows first (2026-12-24, the review's #38): the characters may end the list before MaxRows does, and the header names its last.
            var lines = new StringBuilder();
            int shown = 0;
            foreach (var row in rows)
            {
                string line = Row(row);
                if (shown == MaxRows || (shown > 0 && lines.Length + line.Length > MaxChars))
                {
                    break;
                }

                lines.Append(line).Append('\n');
                shown++;
            }

            sb.Append(all ? BrowserControlText.All(rows[0].Index, rows[shown - 1].Index, list.Total) : BrowserControlText.InView(rows.Count, list.Total)).Append('\n').Append(lines);

            if (shown < rows.Count)
            {
                sb.Append(BrowserControlText.MoreRows(rows.Count - shown, rows[shown].Index - 1)).Append('\n');
            }
        }

        sb.Append(BrowserControlText.Position(list.ScrollY, list.ScrollHeight, list.ViewHeight));
        return sb.ToString();
    }

    /// <summary>One element's row: <c>[12] button ⟪Sign in⟫ (⟪disabled⟫)</c>, a covered one marked.</summary>
    public static string Row(BrowserElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        var sb = new StringBuilder();
        sb.Append('[').Append(element.Index.ToString(CultureInfo.InvariantCulture)).Append("] ").Append(UntrustedText.Name(element.Role));
        sb.Append(' ').Append(UntrustedText.QuoteOr(element.Name, "(no name)"));
        if (element.State.Length > 0)
        {
            sb.Append(" (").Append(UntrustedText.Fenced(element.State.Replace("filled", BrowserControlText.Filled, StringComparison.Ordinal))).Append(')');
        }

        if (element.Covered)
        {
            sb.Append(" [").Append(BrowserControlText.CoveredMark).Append(']');
        }

        return sb.ToString();
    }

    /// <summary>A target's own words: <c>[12] button ⟪Sign in⟫</c>.</summary>
    public static string Describe(int index, BrowserTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return "[" + index.ToString(CultureInfo.InvariantCulture) + "] " + UntrustedText.Name(target.Role) + " " + UntrustedText.QuoteOr(target.Name, "(no name)");
    }

    private static T? Read<T>(string? json, Func<JsonElement, T> read)
    {
        if (string.IsNullOrEmpty(json))
        {
            return default;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object ? read(document.RootElement) : default;
        }
        catch (JsonException)
        {
            return default;
        }
        catch (InvalidOperationException)
        {
            return default;   // a property of the wrong kind
        }
    }

    private static string Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static Viewer.BrowserBox? Box(JsonElement e)
    {
        if (!e.TryGetProperty("b", out var b) || b.ValueKind != JsonValueKind.Array || b.GetArrayLength() != 4)
        {
            return null;
        }

        Span<double> sides = stackalloc double[4];
        for (int i = 0; i < 4; i++)
        {
            if (b[i].ValueKind != JsonValueKind.Number || !b[i].TryGetDouble(out sides[i]) || !double.IsFinite(sides[i]))
            {
                return null;
            }
        }

        return new Viewer.BrowserBox(sides[0], sides[1], sides[2], sides[3]);
    }

    private static bool Bool(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    private static int Int(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out double d) && double.IsFinite(d)
        ? (int)Math.Clamp(Math.Round(d), int.MinValue, int.MaxValue) : 0;

    private static double Num(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out double d) && double.IsFinite(d) ? d : -1;
}

using NeonSidekick.Files;
using NeonSidekick.Web;

namespace NeonSidekick.Pdf;

/// <summary>
/// A PDF's annotations as review marks (2026-12-05, Item #22, feature idea #36), pure over what <see cref="BrowserPdfReader.AnnotationsExpression"/>
/// read: each kind named in words, a reply (<c>replyType</c> <c>R</c>, the default) nested under the mark it answers, a mark grouped with
/// another (<c>Group</c>) folded into it (its covered text joined with <c> … </c>, never listed twice), a reply whose parent isn't there listed
/// as a mark of its own, comments and covered text cut at the reader's caps with <c>…</c>. Page order, then the page's own order.
/// </summary>
public static class PdfAnnotations
{
    /// <summary>The words for an annotation's subtype; a shape (<c>Line</c>, <c>Square</c>…) is <c>shape</c>. Pinned.</summary>
    public static string KindWord(string subtype) => subtype switch
    {
        "Text" => "note",
        "FreeText" => "text box",
        "Highlight" => "highlight",
        "Underline" => "underline",
        "StrikeOut" => "strikeout",
        "Squiggly" => "squiggly",
        "Caret" => "insert",
        "Stamp" => "stamp",
        "Ink" => "drawing",
        _ => "shape",
    };

    /// <summary>The marks by page, replies nested and groups folded.</summary>
    public static IReadOnlyList<(int Page, ReviewMark Mark)> ToMarks(IReadOnlyList<PdfAnnotation> annotations)
    {
        ArgumentNullException.ThrowIfNull(annotations);
        var byId = new Dictionary<string, PdfAnnotation>(StringComparer.Ordinal);
        foreach (var a in annotations.Where(a => a.Id.Length > 0))
        {
            byId.TryAdd(a.Id, a);
        }

        bool Grouped(PdfAnnotation a) => a.ReplyTo.Length > 0 && a.ReplyType == "Group" && byId.ContainsKey(a.ReplyTo) && a.ReplyTo != a.Id;
        bool Reply(PdfAnnotation a) => a.ReplyTo.Length > 0 && a.ReplyType != "Group" && byId.ContainsKey(a.ReplyTo) && a.ReplyTo != a.Id;

        var replies = annotations.Where(Reply).GroupBy(a => a.ReplyTo, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var groups = annotations.Where(Grouped).GroupBy(a => a.ReplyTo, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var seen = new HashSet<PdfAnnotation>(ReferenceEqualityComparer.Instance);

        ReviewMark Mark(PdfAnnotation a, bool reply)
        {
            seen.Add(a);
            string covered = a.Covered;
            if (a.Id.Length > 0 && groups.TryGetValue(a.Id, out var members))
            {
                covered = string.Join(" … ", new[] { covered }.Concat(members.Select(m => m.Covered)).Where(c => c.Length > 0));
                seen.UnionWith(members);   // folded in: never listed again (review #22)
            }

            var kids = a.Id.Length > 0 && replies.TryGetValue(a.Id, out var list) ? list.Where(k => !seen.Contains(k)).ToList() : [];
            return new ReviewMark(
                reply ? "" : PdfText.AnnotationPage(a.Page),
                reply ? ReviewMarks.Reply : KindWord(a.Kind),
                Cut(a.Author, BrowserPdfReader.MaxAuthorChars),
                Cut(a.Comment, BrowserPdfReader.MaxAnnotationChars),
                covered.Length > 0 ? Cut(covered, BrowserPdfReader.MaxCoveredChars) : null,
                [.. kids.Select(k => Mark(k, true))]);
        }

        var marks = new List<(int Page, ReviewMark Mark)>();
        foreach (var a in annotations.OrderBy(a => a.Page))   // a stable sort: the page's own order kept
        {
            if (seen.Contains(a) || Grouped(a) || Reply(a))
            {
                continue;
            }

            marks.Add((a.Page, Mark(a, false)));
        }

        // Every annotation listed once (2026-12-06, review #22): one no thread reached (replies in a cycle, a reply to a folded member) is a
        // mark of its own, in page order.
        var unreached = annotations.Where(a => !seen.Contains(a)).OrderBy(a => a.Page).ToList();
        foreach (var a in unreached)
        {
            if (!seen.Contains(a))
            {
                marks.Add((a.Page, Mark(a, false)));
            }
        }

        return [.. marks.OrderBy(m => m.Page)];
    }

    private static string Cut(string text, int max) => text.Length <= max ? text : TextCut.Safe(text, max) + "…";
}

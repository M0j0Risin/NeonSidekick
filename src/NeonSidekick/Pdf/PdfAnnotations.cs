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

    /// <summary>
    /// The marks by page, replies nested and groups folded. The nesting stops at <see cref="Office.WordReader.MaxReplyDepth"/> (2026-12-07,
    /// review #52, as Word's chains): the rest of a chain is listed flat at that level, walked without recursion.
    /// </summary>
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

        // The text an annotation covers with its group's members joined in, the members then seen: folded in, never listed again (review #22).
        // 2026-12-08, review fix #115: the group walked whole, a member grouped to a member folded in too (breadth first, without recursion,
        // each annotation once, so a cycle ends), never left listed as a stray mark with its text missing from the group.
        string Covered(PdfAnnotation a)
        {
            seen.Add(a);
            var parts = new List<string> { a.Covered };
            var queue = new Queue<PdfAnnotation>([a]);
            while (queue.Count > 0)
            {
                var next = queue.Dequeue();
                if (next.Id.Length == 0 || !groups.TryGetValue(next.Id, out var members))
                {
                    continue;
                }

                foreach (var member in members.Where(m => seen.Add(m)))
                {
                    parts.Add(member.Covered);
                    queue.Enqueue(member);
                }
            }

            return string.Join(" … ", parts.Where(c => c.Length > 0));
        }

        List<PdfAnnotation> Kids(PdfAnnotation a) => a.Id.Length > 0 && replies.TryGetValue(a.Id, out var list) ? [.. list.Where(k => !seen.Contains(k))] : [];

        ReviewMark ReplyMark(PdfAnnotation a, string covered, IReadOnlyList<ReviewMark> kids) => new(
            "", ReviewMarks.Reply, Cut(a.Author, BrowserPdfReader.MaxAuthorChars), Cut(a.Comment, BrowserPdfReader.MaxAnnotationChars),
            covered.Length > 0 ? Cut(covered, BrowserPdfReader.MaxCoveredChars) : null, kids);

        // Past the depth cap (review #52): the rest of the chain at this level, with a stack, the seen set kept.
        List<ReviewMark> Flat(PdfAnnotation a)
        {
            var flat = new List<ReviewMark>();
            var stack = new Stack<PdfAnnotation>(Enumerable.Reverse(Kids(a)));
            while (stack.Count > 0)
            {
                var next = stack.Pop();
                if (seen.Contains(next))
                {
                    continue;
                }

                flat.Add(ReplyMark(next, Covered(next), []));
                foreach (var kid in Enumerable.Reverse(Kids(next)))
                {
                    stack.Push(kid);
                }
            }

            return flat;
        }

        ReviewMark Mark(PdfAnnotation a, bool reply, int depth)
        {
            string covered = Covered(a);
            List<ReviewMark> kids = depth < Office.WordReader.MaxReplyDepth ? [.. Kids(a).Select(k => Mark(k, true, depth + 1))] : Flat(a);
            return reply
                ? ReplyMark(a, covered, kids)
                : new ReviewMark(
                    PdfText.AnnotationPage(a.Page),
                    KindWord(a.Kind),
                    Cut(a.Author, BrowserPdfReader.MaxAuthorChars),
                    Cut(a.Comment, BrowserPdfReader.MaxAnnotationChars),
                    covered.Length > 0 ? Cut(covered, BrowserPdfReader.MaxCoveredChars) : null,
                    kids);
        }

        var marks = new List<(int Page, ReviewMark Mark)>();
        foreach (var a in annotations.OrderBy(a => a.Page))   // a stable sort: the page's own order kept
        {
            if (seen.Contains(a) || Grouped(a) || Reply(a))
            {
                continue;
            }

            marks.Add((a.Page, Mark(a, false, 0)));
        }

        // Every annotation listed once (2026-12-06, review #22): one no thread reached (replies in a cycle, a reply to a folded member) is a
        // mark of its own, in page order.
        var unreached = annotations.Where(a => !seen.Contains(a)).OrderBy(a => a.Page).ToList();
        foreach (var a in unreached)
        {
            if (!seen.Contains(a))
            {
                marks.Add((a.Page, Mark(a, false, 0)));
            }
        }

        return [.. marks.OrderBy(m => m.Page)];
    }

    private static string Cut(string text, int max) => text.Length <= max ? text : TextCut.Safe(text, max) + "…";
}

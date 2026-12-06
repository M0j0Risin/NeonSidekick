using System.Xml;
using System.Xml.Linq;
using NeonSidekick.Files;

namespace NeonSidekick.Office;

/// <summary>
/// The comments a workbook's sheet or a presentation's slide carries (2026-12-05, Item #23, <c>read_office extras: true</c>), as
/// <see cref="ReviewMark"/>s. Every part is found by relationship, never by path, and matched by the type's last segment (the legacy and the
/// 2017/2018 parts alike); a sheet or slide may carry both kinds, so each matching part is read. The authors' part is one per file, related
/// from the workbook or the presentation. Elements are matched by local name, so the legacy and modern dialects read alike. A part that won't
/// read is passed over: comments never make a sheet or a slide "damaged".
/// </summary>
public static class OfficeComments
{
    /// <summary>The kind a workbook's legacy note is shown as. Pinned.</summary>
    public const string NoteKind = "note";

    /// <summary>A sheet's comments by cell: its threaded comments with their replies, and its notes that aren't a threaded comment's placeholder.</summary>
    public static IReadOnlyList<(int Column, int Row, ReviewMark Mark)> OfSheet(OfficePackage package, string workbook, string sheetPart)
    {
        ArgumentNullException.ThrowIfNull(package);
        var persons = Names(package, workbook, "person", "person", "displayName");
        var marks = new List<(int Column, int Row, ReviewMark Mark)>();
        var threadedCells = new HashSet<(int, int)>();
        foreach (var root in Parts(package, sheetPart, "threadedComment"))
        {
            var all = root.Elements().Where(e => e.Name.LocalName == "threadedComment").ToList();
            var replies = all.Where(e => Attr(e, "parentId") is { Length: > 0 }).GroupBy(e => Attr(e, "parentId")!, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
            foreach (var top in all.Where(e => Attr(e, "parentId") is not { Length: > 0 }))
            {
                if (!CellReference.TryParseCell(Attr(top, "ref"), out int column, out int row))
                {
                    continue;
                }

                var kids = replies.TryGetValue(Attr(top, "id") ?? "", out var list) ? list : [];
                string author = persons.TryGetValue(Attr(top, "personId") ?? "", out string? name) ? name : "";
                marks.Add((column, row, new ReviewMark(CellReference.Column(column) + row.ToString(System.Globalization.CultureInfo.InvariantCulture), OfficeText.CommentKind, author, Text(top),
                    Replies: [.. kids.Select(k => new ReviewMark("", ReviewMarks.Reply, persons.TryGetValue(Attr(k, "personId") ?? "", out string? n) ? n : "", Text(k)))])));
                threadedCells.Add((column, row));
            }
        }

        foreach (var root in Parts(package, sheetPart, "comments"))
        {
            var authors = root.Elements().FirstOrDefault(e => e.Name.LocalName == "authors")?.Elements().Select(e => OfficeXml.Plain(e.Value)).ToList() ?? [];
            var list = root.Elements().FirstOrDefault(e => e.Name.LocalName == "commentList");
            foreach (var note in list?.Elements().Where(e => e.Name.LocalName == "comment") ?? [])
            {
                if (!CellReference.TryParseCell(Attr(note, "ref"), out int column, out int row) || threadedCells.Contains((column, row)))
                {
                    continue;
                }

                int index = int.TryParse(Attr(note, "authorId"), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int i) ? i : -1;
                string author = index >= 0 && index < authors.Count ? authors[index] : "";
                marks.Add((column, row, new ReviewMark(CellReference.Column(column) + row.ToString(System.Globalization.CultureInfo.InvariantCulture), NoteKind, author, Text(note))));
            }
        }

        return [.. marks.OrderBy(m => m.Row).ThenBy(m => m.Column)];
    }

    /// <summary>A slide's comments, legacy (<c>p:cm</c> with <c>p:text</c>) and modern (<c>p188:cm</c> with its <c>txBody</c> and <c>replyLst</c>), oldest part first.</summary>
    public static IReadOnlyList<ReviewMark> OfSlide(OfficePackage package, string presentation, string slidePart)
    {
        ArgumentNullException.ThrowIfNull(package);
        var authors = Names(package, presentation, "commentAuthors", "cmAuthor", "name");
        foreach (var (id, name) in Names(package, presentation, "authors", "author", "name"))
        {
            authors.TryAdd(id, name);
        }

        var marks = new List<ReviewMark>();
        foreach (var root in Parts(package, slidePart, "comments"))
        {
            foreach (var cm in root.Elements().Where(e => e.Name.LocalName == "cm"))
            {
                string author = authors.TryGetValue(Attr(cm, "authorId") ?? "", out string? name) ? name : "";
                var replies = cm.Elements().FirstOrDefault(e => e.Name.LocalName == "replyLst")?.Elements().Where(e => e.Name.LocalName == "reply") ?? [];
                marks.Add(new ReviewMark("", OfficeText.CommentKind, author, Text(cm),
                    Replies: [.. replies.Select(r => new ReviewMark("", ReviewMarks.Reply, authors.TryGetValue(Attr(r, "authorId") ?? "", out string? n) ? n : "", Text(r)))]));
            }
        }

        return marks;
    }

    /// <summary>
    /// A comment's text: a legacy <c>text</c> element's runs, or a <c>txBody</c>'s paragraphs joined by a space; a reply list's text never
    /// counted in its parent's.
    /// </summary>
    private static string Text(XElement comment)
    {
        var body = comment.Elements().FirstOrDefault(e => e.Name.LocalName is "text" or "txBody");
        if (body is null)
        {
            return "";
        }

        var paragraphs = body.Elements().Where(e => e.Name.LocalName == "p").ToList();
        if (paragraphs.Count == 0)
        {
            return OfficeXml.Plain(string.Concat(body.Descendants().Where(e => e.Name.LocalName == "t").Select(t => t.Value)) is { Length: > 0 } runs ? runs : body.Value).Trim();
        }

        return OfficeXml.Plain(string.Join(" ", paragraphs.Select(p => string.Concat(p.Descendants().Where(e => e.Name.LocalName == "t").Select(t => t.Value)).Trim()).Where(t => t.Length > 0)));
    }

    /// <summary>Each part related from <paramref name="part"/> by a type ending in <paramref name="kind"/>, its root loaded; one that won't read left out.</summary>
    private static List<XElement> Parts(OfficePackage package, string part, string kind)
    {
        var roots = new List<XElement>();
        foreach (var rel in package.Rels(part).Where(r => !r.External && r.Is(kind) && package.Has(r.Target)))
        {
            if (Load(package, rel.Target) is { } root)
            {
                roots.Add(root);
            }
        }

        return roots;
    }

    /// <summary>The ids and names of an authors' part related from <paramref name="part"/> (the persons of a workbook, the authors of a presentation).</summary>
    private static Dictionary<string, string> Names(OfficePackage package, string part, string kind, string element, string nameAttribute)
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (package.Related(part, kind) is { } target && Load(package, target) is { } root)
        {
            foreach (var e in root.Elements().Where(e => e.Name.LocalName == element))
            {
                if (Attr(e, "id") is { } id && Attr(e, nameAttribute) is { } name)
                {
                    names.TryAdd(id, OfficeXml.Plain(name));
                }
            }
        }

        return names;
    }

    private static XElement? Load(OfficePackage package, string part)
    {
        try
        {
            return OfficePackage.Guard(part, () =>
            {
                using var reader = package.Whole(part);
                return XElement.Load(reader);
            });
        }
        catch (Exception ex) when (ex is OfficeReadException or XmlException or IOException or InvalidDataException)
        {
            return null;
        }
    }

    private static string? Attr(XElement e, string name) => e.Attributes().FirstOrDefault(a => a.Name.LocalName == name)?.Value;
}

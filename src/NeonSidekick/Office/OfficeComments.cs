using System.Xml;
using System.Xml.Linq;
using NeonSidekick.Files;
using NeonSidekick.Llm.Tools;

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

    /// <summary>
    /// The most replies kept under one comment (2026-12-06, review #19): the rest are one last reply counting them
    /// (<see cref="OfficeText.MoreReplies"/>), so a thread of thousands can't take the answer past its cap.
    /// </summary>
    public const int MaxReplies = 20;

    /// <summary>
    /// The most comments read on one slide (2026-12-07, review #74): the rest are only counted, as one last mark
    /// (<see cref="OfficeText.MoreSlideComments"/>), so a slide of thousands can't take the answer past its cap.
    /// </summary>
    public const int MaxSlideComments = 50;

    /// <summary>The longest author name a mark keeps (review #19), as a sheet's name is cut.</summary>
    public const int MaxAuthorChars = ExcelReader.MaxNameChars;

    /// <summary>A workbook's persons (the threaded comments' authors), loaded once per reader and handed to <see cref="OfSheet"/> (review #31).</summary>
    public static IReadOnlyDictionary<string, string> Persons(OfficePackage package, string workbook)
    {
        ArgumentNullException.ThrowIfNull(package);
        return Names(package, workbook, "person", "person", "displayName");
    }

    /// <summary>A presentation's comment authors, legacy and modern, loaded once per reader and handed to <see cref="OfSlide"/> (review #34).</summary>
    public static IReadOnlyDictionary<string, string> SlideAuthors(OfficePackage package, string presentation)
    {
        ArgumentNullException.ThrowIfNull(package);
        var authors = Names(package, presentation, "commentAuthors", "cmAuthor", "name");
        foreach (var (id, name) in Names(package, presentation, "authors", "author", "name"))
        {
            authors.TryAdd(id, name);
        }

        return authors;
    }

    /// <summary>
    /// How many comments a read of the sheet lists, counted by streaming its parts with no DOM and no persons (2026-12-06, review #31: the
    /// overview parsed every part of every sheet whole): the threaded comments with no parent and a cell, plus the notes whose cell holds no
    /// threaded comment (those are its placeholders), as <see cref="OfSheet"/> lists them. A part counts only when it reads whole (2026-12-08,
    /// review #39: one that failed half-way counted what it held before the fault, which <see cref="OfSheet"/>'s whole load never lists).
    /// </summary>
    public static int Count(OfficePackage package, string sheetPart)
    {
        ArgumentNullException.ThrowIfNull(package);
        var threadedCells = new HashSet<(int, int)>();
        int count = 0;
        foreach (string part in PartNames(package, sheetPart, "threadedComment"))
        {
            int found = 0;
            var cells = new List<(int, int)>();
            if (Stream(package, part, reader =>
            {
                if (reader.LocalName == "threadedComment" && reader.GetAttribute("parentId") is not { Length: > 0 }
                    && CellReference.TryParseCell(reader.GetAttribute("ref"), out int column, out int row))
                {
                    found++;
                    cells.Add((column, row));
                }
            }))
            {
                count += found;
                threadedCells.UnionWith(cells);
            }
        }

        foreach (string part in PartNames(package, sheetPart, "comments"))
        {
            int found = 0;
            if (Stream(package, part, reader =>
            {
                if (reader.LocalName == "comment" && CellReference.TryParseCell(reader.GetAttribute("ref"), out int column, out int row) && !threadedCells.Contains((column, row)))
                {
                    found++;
                }
            }))
            {
                count += found;
            }
        }

        return count;
    }

    /// <summary>A sheet's comments by cell: its threaded comments with their replies, and its notes that aren't a threaded comment's placeholder.</summary>
    public static IReadOnlyList<(int Column, int Row, ReviewMark Mark)> OfSheet(OfficePackage package, string workbook, string sheetPart, IReadOnlyDictionary<string, string>? persons = null)
    {
        ArgumentNullException.ThrowIfNull(package);
        persons ??= Persons(package, workbook);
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
                marks.Add((column, row, Capped(new ReviewMark(CellReference.Column(column) + row.ToString(System.Globalization.CultureInfo.InvariantCulture), OfficeText.CommentKind, author, Text(top),
                    Replies: [.. kids.Select(k => new ReviewMark("", ReviewMarks.Reply, persons.TryGetValue(Attr(k, "personId") ?? "", out string? n) ? n : "", Text(k)))]))));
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
                marks.Add((column, row, Capped(new ReviewMark(CellReference.Column(column) + row.ToString(System.Globalization.CultureInfo.InvariantCulture), NoteKind, author, WithoutAuthor(Text(note), author)))));
            }
        }

        return [.. marks.OrderBy(m => m.Row).ThenBy(m => m.Column)];
    }

    /// <summary>
    /// A legacy note's text without the bold <c>Author:</c> run Excel writes at its start (2026-12-08, review fix #137: it read
    /// <c>Ann Lee: Ann Lee: Check the name.</c>), when that run names the note's own author; any other text as it is. Pure.
    /// </summary>
    internal static string WithoutAuthor(string text, string author)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (string.IsNullOrWhiteSpace(author))
        {
            return text;
        }

        string lead = text.TrimStart();
        string prefix = author.Trim() + ":";
        return lead.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && lead.Length > prefix.Length ? lead[prefix.Length..].TrimStart() : text;
    }

    /// <summary>
    /// A slide's comments, legacy (<c>p:cm</c> with <c>p:text</c>) and modern (<c>p188:cm</c> with its <c>txBody</c> and <c>replyLst</c>), oldest
    /// part first. <paramref name="authors"/> from <see cref="SlideAuthors"/>, once per reader; null = loaded here. The first
    /// <see cref="MaxSlideComments"/> are read (2026-12-07, review #74, as <see cref="MaxReplies"/> caps a thread); the rest are only counted, as one
    /// last mark.
    /// </summary>
    public static IReadOnlyList<ReviewMark> OfSlide(OfficePackage package, string presentation, string slidePart, IReadOnlyDictionary<string, string>? authors = null)
    {
        ArgumentNullException.ThrowIfNull(package);
        authors ??= SlideAuthors(package, presentation);

        var marks = new List<ReviewMark>();
        int more = 0;
        foreach (var root in Parts(package, slidePart, "comments"))
        {
            foreach (var cm in root.Elements().Where(e => e.Name.LocalName == "cm"))
            {
                if (marks.Count >= MaxSlideComments)
                {
                    more++;
                    continue;
                }

                string author = authors.TryGetValue(Attr(cm, "authorId") ?? "", out string? name) ? name : "";
                var replies = cm.Elements().FirstOrDefault(e => e.Name.LocalName == "replyLst")?.Elements().Where(e => e.Name.LocalName == "reply") ?? [];
                marks.Add(Capped(new ReviewMark("", OfficeText.CommentKind, author, Text(cm),
                    Replies: [.. replies.Select(r => new ReviewMark("", ReviewMarks.Reply, authors.TryGetValue(Attr(r, "authorId") ?? "", out string? n) ? n : "", Text(r)))])));
            }
        }

        if (more > 0)
        {
            marks.Add(new ReviewMark("", OfficeText.CommentKind, "", OfficeText.MoreSlideComments(more)));
        }

        return marks;
    }

    /// <summary>
    /// A mark held to its caps (2026-12-06, review #19): its text cut at <see cref="UntrustedText.MaxValueChars"/>, its author at
    /// <see cref="MaxAuthorChars"/>, the same for each reply, and its first <see cref="MaxReplies"/> replies kept, the rest one reply counting them.
    /// </summary>
    private static ReviewMark Capped(ReviewMark mark)
    {
        var replies = mark.Replies ?? [];
        var kept = replies.Take(MaxReplies).Select(r => r with { Author = UntrustedText.Cut(r.Author, MaxAuthorChars), Text = UntrustedText.Cut(r.Text) }).ToList();
        if (replies.Count > MaxReplies)
        {
            kept.Add(new ReviewMark("", ReviewMarks.Reply, "", OfficeText.MoreReplies(replies.Count - MaxReplies)));
        }

        return mark with { Author = UntrustedText.Cut(mark.Author, MaxAuthorChars), Text = UntrustedText.Cut(mark.Text), Replies = kept };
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
        foreach (string target in PartNames(package, part, kind))
        {
            if (Load(package, target) is { } root)
            {
                roots.Add(root);
            }
        }

        return roots;
    }

    private static IEnumerable<string> PartNames(OfficePackage package, string part, string kind) =>
        package.Rels(part).Where(r => !r.External && r.Is(kind) && package.Has(r.Target)).Select(r => r.Target);

    /// <summary>
    /// A part's elements streamed to <paramref name="element"/>, start tags only; true when it read whole. A part that won't read stops where it
    /// fails and gives false, so the caller drops what it saw, as <see cref="Load"/> passes such a part over (review #39).
    /// </summary>
    private static bool Stream(OfficePackage package, string part, Action<XmlReader> element)
    {
        try
        {
            return OfficePackage.Guard(part, () =>
            {
                using var reader = package.Whole(part);
                while (reader.Read())
                {
                    if (reader.NodeType == XmlNodeType.Element)
                    {
                        element(reader);
                    }
                }

                return true;
            });
        }
        catch (Exception ex) when (ex is OfficeReadException or XmlException or IOException or InvalidDataException)
        {
            return false;   // comments never make a sheet damaged
        }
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

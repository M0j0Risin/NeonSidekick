using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using NeonSidekick.Files;

namespace NeonSidekick.Office;

/// <summary>What a Word read gave: the text up to the asked length, whether there is more past it, and a note on where it stopped short.</summary>
public sealed record WordText(string Text, bool More, string? Note);

/// <summary>
/// A Word document's body as Markdown (2026-10-28, the Office plan), streamed from <c>word/document.xml</c>: headings from the <c>Heading N</c>
/// and <c>Title</c> styles (and a style's outline level), list paragraphs as <c>-</c>/<c>1.</c>, tables as Markdown tables (a merged cell
/// repeated blank, a table in a cell flattened with <c> / </c>), hyperlinks as <c>[text](url)</c>, content controls and text boxes inline,
/// markers for what isn't text (<see cref="OfficeText.Picture"/>, chart, diagram, equation, embedded object or document). Tracked
/// insertions kept and deletions dropped, a move read at its new place only; a field shows its result, never its code; hidden text marked
/// (<see cref="OfficeText.HiddenOpen"/>). Footnotes, endnotes and comments (with author) follow the body; headers and footers are page
/// furniture and left out unless <see cref="Extras"/> (2026-12-05, Item #23), which also places each comment under its heading with the text
/// it covers and nests its replies; <see cref="Changes"/> reads tracked changes as changes (<c>{++…++}</c>, <c>{--…--}</c>) and lists them by
/// author after the body. <c>aloud</c> gives plain paragraphs for <c>/read</c>: no marks, markers, hidden text or notes.
/// Stops once the asked length is passed. Nothing outside the package is opened: a link is its URL as text.
/// </summary>
public sealed partial class WordReader
{
    private const int MaxCellChars = ExcelReader.MaxCellChars;
    private const int MaxStyleDepth = 10;

    private readonly OfficePackage _package;
    private readonly string _main;
    private readonly bool _aloud;
    private readonly int _limit;
    private readonly CancellationToken _cancellation;
    private readonly OfficeXml _x = new();
    private readonly StringBuilder _out = new();
    private readonly List<bool> _fields = [];
    private readonly Dictionary<string, int> _headings = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string NumId, int Level)> _styleLists = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<int, bool>> _numbering = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _numberingStyles = new(StringComparer.Ordinal);
    private string _part;
    private bool _lastWasList;
    private int _room = int.MaxValue;

    /// <param name="limit">How many characters to read before stopping (the caller's <c>from_char</c> plus its budget, and one more to know there is more).</param>
    public WordReader(OfficePackage package, string main, int limit, bool aloud, CancellationToken cancellationToken)
    {
        _package = package ?? throw new ArgumentNullException(nameof(package));
        _main = main ?? throw new ArgumentNullException(nameof(main));
        _limit = limit;
        _aloud = aloud;
        _cancellation = cancellationToken;
        _part = main;
    }

    private bool InFieldCode => _fields.Contains(true);

    /// <summary>
    /// The body alone, for <c>compare_documents</c> (2026-12-05, Item #21): no after-body notes or comments, no markers for what isn't text,
    /// no footnote marks, no hidden text, as <c>aloud</c> leaves them out; but the Markdown headings, links and tables kept for its normalizer.
    /// </summary>
    public bool BodyOnly { get; init; }

    /// <summary>What leaves things out: read aloud, or the body alone (<see cref="BodyOnly"/>).</summary>
    private bool Bare => _aloud || BodyOnly;

    /// <summary>
    /// What <c>read_office</c> otherwise leaves out (2026-12-05, Item #23, <c>extras: true</c>): the headers and footers the sections name, each
    /// distinct text once, and the comments placed under their heading with the text they cover, replies nested.
    /// </summary>
    public bool Extras { get; init; }

    /// <summary>Tracked changes read as changes (2026-12-05, Item #23, <c>changes: true</c>): marked inline and listed by author after the body.</summary>
    public bool Changes { get; init; }

    /// <summary>The most characters a comment's covered text keeps.</summary>
    public const int MaxCoveredChars = 1_000;

    /// <summary>The most tracked changes listed one by one; the rest are counted.</summary>
    public const int MaxChangesListed = 200;

    /// <summary>
    /// The most comment ranges open at once (filling or full, 2026-12-06, review #26): a start past it is ignored, its comment then listed
    /// without covered text, as one whose range never closes is.
    /// </summary>
    public const int MaxOpenRanges = 1_000;

    /// <summary>
    /// The deepest a comment's replies nest (2026-12-06, review #22): past it, the rest of the chain is listed as replies at that level, so a
    /// chain thousands deep never recurses that far.
    /// </summary>
    public const int MaxReplyDepth = 50;

    private const string W14 = "http://schemas.microsoft.com/office/word/2010/wordml";
    private const string W15 = "http://schemas.microsoft.com/office/word/2012/wordml";

    /// <summary>One tracked change met in the body: who, which way, its text, the heading above it; <paramref name="Table"/> a whole table.</summary>
    private sealed record TrackedChange(string Author, bool Inserted, string Text, string? Heading, bool Table = false);

    private readonly List<TrackedChange> _changes = [];
    private readonly Dictionary<string, (StringBuilder Text, string? Heading)> _openRanges = new(StringComparer.Ordinal);

    /// <summary>Ranges whose covered text is full (review #26): kept for their end, no longer walked for every run of text.</summary>
    private readonly Dictionary<string, (string Covered, string? Heading)> _fullRanges = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string Covered, string? Heading)> _ranges = new(StringComparer.Ordinal);

    /// <summary>The ids of the comment ranges started in the paragraphs being read (review #28): refiled when a paragraph turns out a heading.</summary>
    private readonly List<string> _rangesStarted = [];
    private int _paragraphs;

    /// <summary>A whole block's insertion or deletion around the blocks being read (review #27): a table in it is marked and counted once.</summary>
    private (bool Inserted, string Author)? _blockChange;
    private readonly List<(string Id, string Label)> _sectionRefs = [];
    private string? _heading;
    private string? _lastParaId;
    private bool _inDeletion;

    /// <summary>The document's text up to the limit. Damage before any text throws <see cref="OfficeDamagedException"/>; after some, the text stands with a note.</summary>
    public WordText Read()
    {
        LoadStyles();
        LoadNumbering();
        bool more = false;
        string? note = null;
        try
        {
            OfficePackage.Guard(_main, () =>
            {
                using var reader = _package.Streamed(_main);
                reader.MoveToContent();
                OfficeXml.Children(reader, () =>
                {
                    if (_x.Is(reader, OfficeXml.W, "body"))
                    {
                        Blocks(reader, Body, nested: false);
                    }
                    else
                    {
                        OfficeXml.Skip(reader);
                    }
                });
                return 0;
            });

            if (!Bare)
            {
                Notes("footnotes", "footnote", OfficeText.FootnotesHeading, "^");
                Notes("endnotes", "endnote", OfficeText.EndnotesHeading, "^e");
                Comments();
                if (Extras)
                {
                    HeadersFooters();
                }

                if (Changes)
                {
                    TrackedChanges();
                }
            }
        }
        catch (StopReading)
        {
            more = true;
        }
        catch (OfficeDamagedException ex) when (_out.Length > 0)
        {
            note = OfficeText.DamagedPast(ex.Part);
        }
        catch (OfficeStreamLimitException ex)
        {
            note = OfficeText.RestTooLarge(ex.Part);
        }
        catch (OfficePartTooLargeException ex) when (_out.Length > 0)
        {
            // Footnotes, endnotes or comments over their cap after the body (2026-10-28, review P2-04): the body read stands.
            note = OfficeText.RestTooLarge(ex.Part);
        }

        return new WordText(_out.ToString(), more, note);
    }

    /// <summary>
    /// How much one paragraph may still hold (2026-10-28, review P5-03): what is left of the limit, and within a table's cell no more than
    /// the cell shows, so a run of millions of characters is read past, never held.
    /// </summary>
    private int Room() => (int)Math.Max(1, Math.Min(_room, (long)_limit - _out.Length + 1));

    /// <summary>Thrown once the limit is passed, to stop the stream at once.</summary>
    private sealed class StopReading : Exception
    {
    }

    private void Body(string text, bool list)
    {
        if (_out.Length > 0)
        {
            _out.Append(list && _lastWasList ? "\n" : "\n\n");
        }

        _out.Append(text);
        _lastWasList = list;
        if (_out.Length >= _limit)
        {
            throw new StopReading();
        }
    }

    /// <summary>
    /// The block children of the element the reader stands on: paragraphs, tables, content controls, tracked insertions. A table inside a
    /// table's cell (<paramref name="nested"/>) is flattened into one line.
    /// </summary>
    private void Blocks(XmlReader reader, Action<string, bool> emit, bool nested) =>
        OfficeXml.Children(reader, () => Block(reader, emit, nested));

    private void Block(XmlReader reader, Action<string, bool> emit, bool nested)
    {
        _cancellation.ThrowIfCancellationRequested();
        string ns = _x.Key(reader.NamespaceURI);
        if (ns == OfficeXml.W)
        {
            switch (reader.LocalName)
            {
                case "p":
                    _lastParaId = reader.GetAttribute("paraId", W14);
                    var (text, list) = Paragraph(reader);
                    if (text.Length > 0)
                    {
                        emit(text, list);
                    }

                    return;
                case "tbl" when _blockChange is { } change && !nested && !_aloud:
                    ChangedTable(reader, emit, change.Inserted, change.Author);
                    return;
                case "tbl":
                    Table(reader, emit, nested);
                    return;
                case "ins" or "moveTo" when Changes && !Bare:
                    BlockChange(reader, emit, nested, inserted: true);
                    return;
                case "del" or "moveFrom" when Changes && !Bare:
                    BlockChange(reader, emit, nested, inserted: false);
                    return;
                case "sectPr" when Extras && !Bare:
                    SectionRefs(reader);
                    return;
                case "commentRangeStart" or "commentRangeEnd" when Extras && !Bare:
                    CommentRange(reader);
                    break;
                case "sdt" or "sdtContent" or "customXml" or "ins" or "moveTo" or "smartTag" or "txbxContent":
                    Blocks(reader, emit, nested);
                    return;
                case "altChunk":
                    if (!Bare)
                    {
                        emit(OfficeText.EmbeddedDocument, false);
                    }

                    OfficeXml.Skip(reader);
                    return;
            }
        }
        else if (ns == OfficeXml.Mc && reader.LocalName == "AlternateContent")
        {
            _x.FirstChoice(reader, () => Block(reader, emit, nested));
            return;
        }

        OfficeXml.Skip(reader);
    }

    /// <summary>A paragraph rendered: its heading's <c>#</c>s or its list mark, the text; empty when it holds none.</summary>
    private (string Text, bool List) Paragraph(XmlReader reader)
    {
        int changesAt = _changes.Count;
        int rangesAt = _rangesStarted.Count;
        _paragraphs++;
        try
        {
            return Paragraph(reader, changesAt, rangesAt);
        }
        finally
        {
            _paragraphs--;
            _rangesStarted.RemoveRange(rangesAt, _rangesStarted.Count - rangesAt);
        }
    }

    /// <summary>
    /// <see cref="Paragraph(XmlReader)"/>'s body. A heading in the main part is known only once its text is read, so the changes filed and the
    /// comment ranges started while reading it (from <paramref name="changesAt"/> and <paramref name="rangesAt"/> on) are moved under it then
    /// (2026-12-06, review #28: they were filed under the heading before), and the heading's name has its tracked-change marks taken off.
    /// </summary>
    private (string Text, bool List) Paragraph(XmlReader reader, int changesAt, int rangesAt)
    {
        var line = new Line(this);
        string? style = null;
        string? numId = null;
        int? level = null;
        OfficeXml.Children(reader, () =>
        {
            if (_x.Is(reader, OfficeXml.W, "pPr"))
            {
                OfficeXml.Children(reader, () =>
                {
                    if (_x.Is(reader, OfficeXml.W, "pStyle"))
                    {
                        style = _x.Attr(reader, "val", OfficeXml.W);
                    }
                    else if (_x.Is(reader, OfficeXml.W, "numPr"))
                    {
                        OfficeXml.Children(reader, () =>
                        {
                            if (_x.Is(reader, OfficeXml.W, "numId"))
                            {
                                numId = _x.Attr(reader, "val", OfficeXml.W);
                            }
                            else if (_x.Is(reader, OfficeXml.W, "ilvl") && int.TryParse(_x.Attr(reader, "val", OfficeXml.W), NumberStyles.Integer, CultureInfo.InvariantCulture, out int l))
                            {
                                level = l;
                            }

                            OfficeXml.Skip(reader);
                        });
                        return;
                    }
                    else if (Extras && !Bare && _x.Is(reader, OfficeXml.W, "sectPr"))
                    {
                        SectionRefs(reader);
                        return;
                    }

                    OfficeXml.Skip(reader);
                });
                return;
            }

            Inline(reader, line);
        });

        string text = line.Finish();
        CaptureBreak();
        if (text.Length == 0 || _aloud)
        {
            return (text, false);
        }

        if (style is not null && _headings.TryGetValue(style, out int heading))
        {
            if (_part == _main)
            {
                // A heading deleted whole reads empty unmarked (2026-12-07, review #47): the changes after it stay under the heading before.
                string name = Unmarked(text);
                if (name.Length > 0)
                {
                    _heading = name;
                    Refile(changesAt, rangesAt);
                }
            }

            return (new string('#', Math.Min(heading, 6)) + " " + text, false);
        }

        if (numId is null && style is not null && _styleLists.TryGetValue(style, out var fromStyle))
        {
            numId = fromStyle.NumId;
            level ??= fromStyle.Level;
        }

        if (numId is null or "0")
        {
            return (text, false);
        }

        int depth = Math.Clamp(level ?? 0, 0, 8);
        bool ordered = _numbering.TryGetValue(numId, out var levels) && levels.TryGetValue(depth, out bool o) && o;
        return (new string(' ', depth * 2) + (ordered ? "1. " : "- ") + text, true);
    }

    /// <summary>One inline child of a paragraph (or of a hyperlink, a content control, a tracked insertion) into <paramref name="line"/>.</summary>
    private void Inline(XmlReader reader, Line line)
    {
        string ns = _x.Key(reader.NamespaceURI);
        if (ns == OfficeXml.W)
        {
            switch (reader.LocalName)
            {
                case "r":
                    Run(reader, line);
                    return;
                case "hyperlink":
                    Hyperlink(reader, line);
                    return;
                case "ins" or "moveTo" when Changes && !Bare:
                    Change(reader, line, inserted: true);
                    return;
                case "del" or "moveFrom" when Changes && !Bare:
                    Change(reader, line, inserted: false);
                    return;
                case "commentRangeStart" or "commentRangeEnd" when Extras && !Bare:
                    CommentRange(reader);
                    break;
                case "ins" or "moveTo" or "smartTag" or "sdt" or "sdtContent" or "customXml" or "fldSimple" or "dir" or "bdo":
                    OfficeXml.Children(reader, () => Inline(reader, line));
                    return;
            }
        }
        else if (ns == OfficeXml.M && reader.LocalName is "oMath" or "oMathPara")
        {
            line.Marker(OfficeText.Equation, false);
        }
        else if (ns == OfficeXml.Mc && reader.LocalName == "AlternateContent")
        {
            _x.FirstChoice(reader, () => Inline(reader, line));
            return;
        }

        OfficeXml.Skip(reader);
    }

    /// <summary>A run: its text, tabs, breaks and hyphens; fields' codes skipped; drawings, VML and objects as markers; hidden when <c>w:vanish</c> says so.</summary>
    private void Run(XmlReader reader, Line line)
    {
        bool hidden = false;
        OfficeXml.Children(reader, () => RunChild(reader, line, ref hidden));
    }

    private void RunChild(XmlReader reader, Line line, ref bool hidden)
    {
        string ns = _x.Key(reader.NamespaceURI);
        if (ns == OfficeXml.W)
        {
            switch (reader.LocalName)
            {
                case "rPr":
                    hidden = RunHidden(reader);
                    return;
                case "t":
                    line.Add(OfficeXml.Text(reader, line.Left), hidden);
                    return;
                case "delText" when _inDeletion:
                    line.Add(OfficeXml.Text(reader, line.Left), hidden);
                    return;
                case "fldChar":
                    Field(_x.Attr(reader, "fldCharType", OfficeXml.W));
                    OfficeXml.Skip(reader);
                    return;
                case "tab":
                    line.Add("\t", hidden);
                    break;
                case "br" or "cr":
                    line.Add("\n", hidden);
                    break;
                case "noBreakHyphen":
                    line.Add("-", hidden);
                    break;
                case "drawing":
                    Drawing(reader, line, hidden);
                    return;
                case "pict":
                    Vml(reader, line, hidden);
                    return;
                case "object":
                    OleObject(reader, line, hidden);
                    return;
                case "footnoteReference" or "endnoteReference":
                    if (!Bare)
                    {
                        line.Add("[" + (reader.LocalName == "footnoteReference" ? "^" : "^e") + _x.Attr(reader, "id", OfficeXml.W) + "]", hidden);
                    }

                    break;
                case "ruby":
                    OfficeXml.Children(reader, () =>
                    {
                        if (_x.Is(reader, OfficeXml.W, "rubyBase"))
                        {
                            OfficeXml.Children(reader, () => Inline(reader, line));
                        }
                        else
                        {
                            OfficeXml.Skip(reader);
                        }
                    });
                    return;
            }
        }
        else if (ns == OfficeXml.M && reader.LocalName is "oMath" or "oMathPara")
        {
            line.Marker(OfficeText.Equation, hidden);
        }
        else if (ns == OfficeXml.Mc && reader.LocalName == "AlternateContent")
        {
            bool inner = hidden;
            _x.FirstChoice(reader, () => RunChild(reader, line, ref inner));
            return;
        }

        OfficeXml.Skip(reader);
    }

    private void Field(string? type)
    {
        switch (type)
        {
            case "begin":
                _fields.Add(true);
                break;
            case "separate" when _fields.Count > 0:
                _fields[^1] = false;
                break;
            case "end" when _fields.Count > 0:
                _fields.RemoveAt(_fields.Count - 1);
                break;
        }
    }

    private bool RunHidden(XmlReader reader)
    {
        bool hidden = false;
        OfficeXml.Children(reader, () =>
        {
            if (_x.Is(reader, OfficeXml.W, "vanish"))
            {
                hidden = OfficeXml.On(_x.Attr(reader, "val", OfficeXml.W));
            }

            OfficeXml.Skip(reader);
        });
        return hidden;
    }

    private void Hyperlink(XmlReader reader, Line line)
    {
        string? id = _x.Attr(reader, "id", OfficeXml.R);
        string? url = id is null ? null : _package.Rel(_part, id) is { External: true } rel ? rel.Target : null;
        var inner = new Line(this);
        OfficeXml.Children(reader, () => Inline(reader, inner));
        string text = inner.Finish();
        line.Raw(url is { Length: > 0 } && !_aloud && text.Length > 0 && !InFieldCode ? "[" + LinkText(text) + "](" + LinkUrl(url) + ")" : text);
    }

    /// <summary>
    /// A link's text with Markdown's brackets and backslash escaped, and its URL with a space, parentheses and angle brackets percent-encoded
    /// (2026-10-28, review P9-08: a ')' or a space ended the link early).
    /// </summary>
    private static string LinkText(string text) =>
        text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("[", "\\[", StringComparison.Ordinal).Replace("]", "\\]", StringComparison.Ordinal);

    private static string LinkUrl(string url) =>
        url.Replace(" ", "%20", StringComparison.Ordinal).Replace("(", "%28", StringComparison.Ordinal).Replace(")", "%29", StringComparison.Ordinal)
            .Replace("<", "%3C", StringComparison.Ordinal).Replace(">", "%3E", StringComparison.Ordinal);

    /// <summary>A DrawingML drawing: a picture, chart or diagram marker from its <c>docPr</c> alt text, a shape's text box read inline.</summary>
    private void Drawing(XmlReader reader, Line line, bool hidden)
    {
        string alt = "";
        string kind = "";
        var markers = new List<string>();
        var texts = new List<string>();
        using (var sub = reader.ReadSubtree())
        {
            sub.Read();
            while (sub.Read())
            {
                if (sub.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                string ns = _x.Key(sub.NamespaceURI);
                if (ns == OfficeXml.Wp && sub.LocalName == "docPr")
                {
                    alt = OfficeXml.AltText(sub);
                }
                else if (ns == OfficeXml.A && sub.LocalName == "graphicData" && kind.Length == 0)
                {
                    kind = sub.GetAttribute("uri") ?? "";
                }
                else if (sub.LocalName == "cNvPr" && ns.EndsWith("picture", StringComparison.Ordinal) && !kind.EndsWith("/picture", StringComparison.Ordinal))
                {
                    markers.Add(OfficeText.Picture(OfficeXml.AltText(sub)));   // a picture in a group or canvas
                }
                else if (ns == OfficeXml.W && sub.LocalName == "txbxContent")
                {
                    Blocks(sub, (t, _) => texts.Add(t), nested: true);
                }
                else if (ns == OfficeXml.M && sub.LocalName is "oMath" or "oMathPara")
                {
                    markers.Add(OfficeText.Equation);
                    OfficeXml.Skip(sub);
                }
                else if (ns == OfficeXml.Mc && sub.LocalName == "Fallback")
                {
                    OfficeXml.Skip(sub);
                }
            }
        }

        if (kind.Contains("/chart", StringComparison.OrdinalIgnoreCase))
        {
            markers.Insert(0, OfficeText.Chart(alt));
        }
        else if (kind.Contains("/diagram", StringComparison.OrdinalIgnoreCase))
        {
            markers.Insert(0, OfficeText.Diagram(alt));
        }
        else if (kind.EndsWith("/picture", StringComparison.OrdinalIgnoreCase))
        {
            markers.Insert(0, OfficeText.Picture(alt));
        }

        foreach (string marker in markers)
        {
            line.Marker(marker, hidden);
        }

        foreach (string text in texts)
        {
            line.Piece(text, hidden);
        }
    }

    /// <summary>A VML picture (<c>w:pict</c>, older documents): an image's marker, a text box's text.</summary>
    private void Vml(XmlReader reader, Line line, bool hidden)
    {
        string shapeAlt = "";
        using var sub = reader.ReadSubtree();
        sub.Read();
        while (sub.Read())
        {
            if (sub.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            string ns = _x.Key(sub.NamespaceURI);
            if (ns == OfficeXml.Vml && sub.LocalName is "shape" or "rect" or "roundrect" or "oval")
            {
                shapeAlt = sub.GetAttribute("alt") ?? "";
            }
            else if (ns == OfficeXml.Vml && sub.LocalName == "imagedata")
            {
                string title = _x.Attr(sub, "title", OfficeXml.VmlOffice) ?? "";
                line.Marker(OfficeText.Picture(shapeAlt.Length > 0 ? shapeAlt : title), hidden);
            }
            else if (ns == OfficeXml.W && sub.LocalName == "txbxContent")
            {
                Blocks(sub, (t, _) => line.Piece(t, hidden), nested: true);
            }
        }
    }

    /// <summary>An embedded or linked OLE object: its program's marker, never opened.</summary>
    private void OleObject(XmlReader reader, Line line, bool hidden)
    {
        string program = "";
        using (var sub = reader.ReadSubtree())
        {
            sub.Read();
            while (sub.Read() && program.Length == 0)
            {
                if (sub.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                string ns = _x.Key(sub.NamespaceURI);
                if (ns == OfficeXml.VmlOffice && sub.LocalName == "OLEObject")
                {
                    program = sub.GetAttribute("ProgID") ?? "";
                }
                else if (ns == OfficeXml.W && sub.LocalName is "objectEmbed" or "objectLink")
                {
                    program = _x.Attr(sub, "progId", OfficeXml.W) ?? "";
                }
            }

            while (sub.Read())
            {
                // The rest of the object (its preview picture) unread.
            }
        }

        line.Marker(OfficeText.EmbeddedObject(program), hidden);
    }


    /// <summary>
    /// A table: Markdown rows (the first as the header), a cell's paragraphs joined by line breaks and made safe by
    /// <see cref="Sql.SqlText.TableCell"/>, long ones cut; a span repeated blank. Read aloud, each cell's text is its own paragraph as it is read;
    /// nested, the cells joined with <c> / </c> within one cell's length. Streamed (2026-10-28, review P8-09: a table was held whole before
    /// the limit was looked at, so a 500,000-row table loaded fully): the width from <c>w:tblGrid</c>, the header and separator through
    /// <see cref="Body"/>, then each row added with the limit checked, rows before the first with text held as a count.
    /// </summary>
    private void Table(XmlReader reader, Action<string, bool> emit, bool nested)
    {
        if (nested)
        {
            var flat = new StringBuilder();
            Rows(reader, cells =>
            {
                foreach (string cell in cells.Where(c => c.Length > 0))
                {
                    if (flat.Length <= MaxCellChars)
                    {
                        flat.Append(flat.Length > 0 ? " / " : "").Append(cell);
                    }
                }
            }, _ => { });
            if (flat.Length > 0)
            {
                emit(flat.ToString(), false);
            }

            return;
        }

        if (_aloud)
        {
            Rows(reader, cells =>
            {
                foreach (string cell in cells.Where(c => c.Length > 0))
                {
                    emit(cell, false);
                }
            }, _ => { });
            return;
        }

        int grid = 0;
        List<string>? header = null;
        int held = 0;
        int width = 0;
        bool started = false;
        Rows(reader, cells =>
        {
            if (started)
            {
                TableLine(cells, width);
                return;
            }

            bool empty = cells.All(c => c.Length == 0);
            if (header is null)
            {
                header = cells;
                if (empty)
                {
                    return;
                }
            }
            else if (empty)
            {
                held++;
                return;
            }

            started = true;
            width = Math.Max(grid, header.Count);
            var top = new StringBuilder();
            OfficeXml.TableRow(top, header, width);
            top.Append('\n');
            OfficeXml.TableSeparator(top, width);
            Body(top.ToString(), false);
            for (int i = 0; i < held; i++)
            {
                TableLine([], width);
            }

            if (!ReferenceEquals(cells, header))
            {
                TableLine(cells, width);
            }
        }, columns => grid = columns);
    }

    /// <summary>One more row of the table being written, the limit checked after it.</summary>
    private void TableLine(IReadOnlyList<string> cells, int width)
    {
        var row = new StringBuilder("\n");
        OfficeXml.TableRow(row, cells, width);
        _out.Append(row);
        _lastWasList = false;
        if (_out.Length >= _limit)
        {
            throw new StopReading();
        }
    }

    private void Rows(XmlReader reader, Action<List<string>> row, Action<int> grid) =>
        OfficeXml.Children(reader, () =>
        {
            if (_x.Is(reader, OfficeXml.W, "tr"))
            {
                var cells = new List<string>();
                CellsOf(reader, cells);
                row(cells);
            }
            else if (_x.Is(reader, OfficeXml.W, "tblGrid"))
            {
                int columns = 0;
                OfficeXml.Children(reader, () =>
                {
                    if (_x.Is(reader, OfficeXml.W, "gridCol"))
                    {
                        columns++;
                    }

                    OfficeXml.Skip(reader);
                });
                grid(Math.Min(columns, 1_000));
            }
            else if (_x.Key(reader.NamespaceURI) == OfficeXml.W && reader.LocalName is "sdt" or "sdtContent" or "customXml" or "ins")
            {
                Rows(reader, row, grid);
            }
            else
            {
                OfficeXml.Skip(reader);
            }
        });

    private void CellsOf(XmlReader reader, List<string> cells) =>
        OfficeXml.Children(reader, () =>
        {
            if (_x.Is(reader, OfficeXml.W, "tc"))
            {
                Cell(reader, cells);
            }
            else if (_x.Key(reader.NamespaceURI) == OfficeXml.W && reader.LocalName is "sdt" or "sdtContent" or "customXml" or "ins")
            {
                CellsOf(reader, cells);
            }
            else
            {
                OfficeXml.Skip(reader);
            }
        });

    private void Cell(XmlReader reader, List<string> cells)
    {
        int span = 1;
        bool continued = false;
        var parts = new List<string>();
        int length = 0;

        // A cell holds no more than it shows (review P5-03): its paragraphs capped while they are built.
        int room = _room;
        _room = Math.Min(_room, MaxCellChars + 1);
        try
        {
            OfficeXml.Children(reader, () =>
            {
                if (_x.Is(reader, OfficeXml.W, "tcPr"))
                {
                    OfficeXml.Children(reader, () =>
                    {
                        if (_x.Is(reader, OfficeXml.W, "gridSpan") && int.TryParse(_x.Attr(reader, "val", OfficeXml.W), NumberStyles.Integer, CultureInfo.InvariantCulture, out int s))
                        {
                            span = Math.Clamp(s, 1, 64);
                        }
                        else if (_x.Is(reader, OfficeXml.W, "vMerge"))
                        {
                            continued = _x.Attr(reader, "val", OfficeXml.W) is null or "continue";
                        }

                        OfficeXml.Skip(reader);
                    });
                    return;
                }

                Block(reader, (t, _) =>
                {
                    if (length <= MaxCellChars)
                    {
                        parts.Add(t);
                        length += t.Length + 1;
                    }
                }, nested: true);
            });
        }
        finally
        {
            _room = room;
        }

        cells.Add(continued ? "" : string.Join("\n", parts));
        for (int i = 1; i < span; i++)
        {
            cells.Add("");
        }
    }
    /// <summary>Footnotes or endnotes after the body: <c>[^id]: text</c>, the separators Word keeps among them left out.</summary>
    private void Notes(string kind, string element, string heading, string mark)
    {
        if (_package.Related(_main, kind) is not { } part)
        {
            return;
        }

        var lines = new List<string>();
        Whole(part, reader => OfficeXml.Children(reader, () =>
        {
            if (_x.Is(reader, OfficeXml.W, element) && _x.Attr(reader, "type", OfficeXml.W) is null or "normal")
            {
                string id = _x.Attr(reader, "id", OfficeXml.W) ?? "";
                var texts = new List<string>();
                Blocks(reader, (t, _) => texts.Add(t), nested: true);
                if (texts.Count > 0)
                {
                    lines.Add("[" + mark + id + "]: " + string.Join(" ", texts));
                }
            }
            else
            {
                OfficeXml.Skip(reader);
            }
        }));

        Section(heading, lines);
    }

    /// <summary>Comments after the body, each with its author; under <see cref="Extras"/> placed, with what they cover and their replies.</summary>
    private void Comments()
    {
        if (_package.Related(_main, "comments") is not { } part)
        {
            return;
        }

        if (Extras)
        {
            PlacedComments(part);
            return;
        }

        var lines = new List<string>();
        Whole(part, reader => OfficeXml.Children(reader, () =>
        {
            if (_x.Is(reader, OfficeXml.W, "comment"))
            {
                string author = OfficeXml.Plain(_x.Attr(reader, "author", OfficeXml.W) ?? "");
                var texts = new List<string>();
                Blocks(reader, (t, _) => texts.Add(t), nested: true);
                lines.Add("- " + (author.Length > 0 ? author + ": " : "") + Flatten(string.Join(" ", texts)));
            }
            else
            {
                OfficeXml.Skip(reader);
            }
        }));

        Section(heading: OfficeText.CommentsHeading, lines);
    }

    /// <summary>
    /// The comments as review marks (2026-12-05, Item #23): each under the heading above its range, with the text the range covers, and its
    /// replies nested by <c>commentsExtended.xml</c>'s <c>paraIdParent</c> when the part is there (a reply's parent named by its last paragraph's
    /// <c>w14:paraId</c>). A part that won't read leaves the comments unthreaded.
    /// </summary>
    private void PlacedComments(string part)
    {
        var comments = new List<(string Id, string Author, string Text, string? ParaId)>();
        Whole(part, reader => OfficeXml.Children(reader, () =>
        {
            if (_x.Is(reader, OfficeXml.W, "comment"))
            {
                string id = _x.Attr(reader, "id", OfficeXml.W) ?? "";
                string author = OfficeXml.Plain(_x.Attr(reader, "author", OfficeXml.W) ?? "");
                var texts = new List<string>();
                _lastParaId = null;
                Blocks(reader, (t, _) => texts.Add(t), nested: true);
                comments.Add((id, author, Flatten(string.Join(" ", texts)), _lastParaId));
            }
            else
            {
                OfficeXml.Skip(reader);
            }
        }));

        var parents = new Dictionary<string, string>(StringComparer.Ordinal);
        if (_package.Related(_main, "commentsExtended") is { } extended)
        {
            try
            {
                Whole(extended, reader => OfficeXml.Children(reader, () =>
                {
                    if (reader.LocalName == "commentEx" && reader.GetAttribute("paraId", W15) is { Length: > 0 } paraId && reader.GetAttribute("paraIdParent", W15) is { Length: > 0 } parent)
                    {
                        parents[paraId] = parent;
                    }

                    OfficeXml.Skip(reader);
                }));
            }
            catch (OfficeReadException)
            {
                parents.Clear();
            }
        }

        var byPara = comments.Where(c => c.ParaId is not null).GroupBy(c => c.ParaId!, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Id, StringComparer.Ordinal);
        var replies = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var tops = new List<string>();
        foreach (var c in comments)
        {
            if (c.ParaId is { } paraId && parents.TryGetValue(paraId, out string? parentPara) && byPara.TryGetValue(parentPara, out string? parentId) && parentId != c.Id)
            {
                (replies.TryGetValue(parentId, out var list) ? list : replies[parentId] = []).Add(c.Id);
            }
            else
            {
                tops.Add(c.Id);
            }
        }

        var byId = comments.GroupBy(c => c.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var shown = new HashSet<string>(StringComparer.Ordinal);
        List<string> Kids(string id) => replies.TryGetValue(id, out var list) ? [.. list.Where(k => !shown.Contains(k))] : [];

        // Review #22: the nesting stops at MaxReplyDepth, the rest of the chain listed flat at that level, walked without recursion.
        List<ReviewMark> Flat(string id)
        {
            var flat = new List<ReviewMark>();
            var stack = new Stack<string>(Enumerable.Reverse(Kids(id)));
            while (stack.Count > 0)
            {
                string next = stack.Pop();
                if (!shown.Add(next))
                {
                    continue;
                }

                var c = byId[next];
                flat.Add(new ReviewMark("", Files.ReviewMarks.Reply, c.Author, c.Text));
                foreach (string kid in Enumerable.Reverse(Kids(next)))
                {
                    stack.Push(kid);
                }
            }

            return flat;
        }

        ReviewMark Mark(string id, bool reply, int depth)
        {
            shown.Add(id);
            var c = byId[id];
            List<ReviewMark> kids = depth < MaxReplyDepth ? [.. Kids(id).Select(k => Mark(k, true, depth + 1))] : Flat(id);
            if (reply)
            {
                return new ReviewMark("", Files.ReviewMarks.Reply, c.Author, c.Text, Replies: kids);
            }

            _ranges.TryGetValue(id, out var range);
            string where = range.Heading is { } heading ? OfficeText.Under(heading) : OfficeText.AtStart;
            return new ReviewMark(where, OfficeText.CommentKind, c.Author, c.Text, range.Covered is { Length: > 0 } covered ? covered : null, kids);
        }

        // Every comment listed once: the threads from their tops, then any not reached from one (replies in a cycle, review #22) as their own
        // marks, in document order.
        var marks = tops.Where(id => !shown.Contains(id)).Select(id => Mark(id, false, 0)).ToList();
        foreach (var c in comments)
        {
            if (!shown.Contains(c.Id))
            {
                marks.Add(Mark(c.Id, false, 0));
            }
        }

        if (marks.Count > 0)
        {
            Section(OfficeText.CommentsHeading, [Files.ReviewMarks.Format(marks)]);
        }
    }

    /// <summary>The headers and footers the sections name (2026-12-05, Item #23): each part read once, a text met under two labels listed once.</summary>
    private void HeadersFooters()
    {
        var found = new List<(string Text, List<string> Labels)>();
        foreach (var (id, label) in _sectionRefs)
        {
            if (_package.Rel(_main, id) is not { External: false } rel || !_package.Has(rel.Target))
            {
                continue;
            }

            var texts = new List<string>();
            try
            {
                Whole(rel.Target, reader => Blocks(reader, (t, _) => texts.Add(t), nested: true));
            }
            catch (OfficeReadException)
            {
                continue;
            }

            string text = string.Join(" ", texts).Trim();
            if (text.Length == 0)
            {
                continue;
            }

            int same = found.FindIndex(f => f.Text == text);
            if (same < 0)
            {
                found.Add((text, [label]));
            }
            else if (!found[same].Labels.Contains(label))
            {
                found[same].Labels.Add(label);
            }
        }

        Section(OfficeText.HeadersFootersHeading, [.. found.Select(f => "- " + string.Join(", ", f.Labels) + ": " + f.Text)]);
    }

    /// <summary>The tracked changes after the body (2026-12-05, Item #23): each author's counts, then the changes in order up to <see cref="MaxChangesListed"/>.</summary>
    private void TrackedChanges()
    {
        if (_changes.Count == 0)
        {
            // Under its heading, so it never reads as part of the section above (2026-12-06, review #29).
            Section(OfficeText.TrackedChangesHeading, [OfficeText.NoTrackedChanges]);
            return;
        }

        var lines = new List<string>();
        foreach (var group in _changes.GroupBy(c => c.Author, StringComparer.Ordinal))
        {
            lines.Add(OfficeText.ChangeCounts(group.Key, group.Count(c => c.Inserted), group.Count(c => !c.Inserted)));
        }

        foreach (var change in _changes.Take(MaxChangesListed))
        {
            string where = change.Heading is { } heading ? OfficeText.Under(heading) : OfficeText.AtStart;
            string text = change.Text.Length <= 200 ? change.Text : Files.TextCut.Safe(change.Text, 200) + "…";
            lines.Add(OfficeText.ChangeLine(where, change.Author, change.Inserted, text, change.Table));
        }

        if (_changes.Count > MaxChangesListed)
        {
            lines.Add(OfficeText.MoreChanges(_changes.Count - MaxChangesListed));
        }

        Section(OfficeText.TrackedChangesHeading, lines);
    }

    /// <summary>A section's header and footer references (2026-12-05, Item #23), recorded in order, each part once.</summary>
    private void SectionRefs(XmlReader reader) => OfficeXml.Children(reader, () =>
    {
        bool header = _x.Is(reader, OfficeXml.W, "headerReference");
        if ((header || _x.Is(reader, OfficeXml.W, "footerReference")) && _x.Attr(reader, "id", OfficeXml.R) is { } id && !_sectionRefs.Exists(s => s.Id == id))
        {
            _sectionRefs.Add((id, OfficeText.HeaderFooterLabel(header, _x.Attr(reader, "type", OfficeXml.W))));
        }

        OfficeXml.Skip(reader);
    });

    /// <summary>A comment's range opening or closing in the body (2026-12-05, Item #23): the text between is kept as what it covers.</summary>
    private void CommentRange(XmlReader reader)
    {
        if (_part != _main || _x.Attr(reader, "id", OfficeXml.W) is not { } id)
        {
            return;
        }

        if (reader.LocalName == "commentRangeStart")
        {
            // Review #26: at most MaxOpenRanges open (filling or full); a start past it is left out, its comment listed without covered text.
            if (_openRanges.ContainsKey(id) || _fullRanges.ContainsKey(id) || _openRanges.Count + _fullRanges.Count < MaxOpenRanges)
            {
                _fullRanges.Remove(id);
                _openRanges[id] = (new StringBuilder(), _heading);
                if (_paragraphs > 0)
                {
                    _rangesStarted.Add(id);
                }
            }
        }
        else if (_openRanges.Remove(id, out var open))
        {
            _ranges[id] = (Flatten(open.Text.ToString()), open.Heading);
        }
        else if (_fullRanges.Remove(id, out var full))
        {
            _ranges[id] = full;
        }
    }

    /// <summary>
    /// A comment's or its covered text on one line (2026-12-08, review fix #79): a <c>w:br</c>'s or <c>w:cr</c>'s line break and a tab each
    /// a space (<see cref="OfficeXml.Plain"/>), so the review-mark list keeps one mark to its lines.
    /// </summary>
    private static string Flatten(string text) => OfficeXml.Plain(text.Replace('\t', ' '));

    /// <summary>
    /// Text written into the paragraph, kept for every comment range still filling around it; a range that fills moves to
    /// <see cref="_fullRanges"/>, so the walk is only over ranges that still take text (2026-12-06, review #26).
    /// </summary>
    private void Capture(ReadOnlySpan<char> text)
    {
        List<string>? filled = null;
        foreach (var (id, open) in _openRanges)
        {
            // 2026-12-08, review fix #81: the cut never splits a surrogate pair; a cut short of the room fills the range all the same.
            int room = MaxCoveredChars - open.Text.Length;
            int take = room > 0 ? TextCut.SafeLength(text, room) : 0;
            open.Text.Append(text[..take]);
            if (open.Text.Length >= MaxCoveredChars || take < text.Length)
            {
                (filled ??= []).Add(id);
            }
        }

        MoveFull(filled);
    }

    /// <summary>A paragraph's end inside an open range: one space.</summary>
    private void CaptureBreak()
    {
        List<string>? filled = null;
        foreach (var (id, open) in _openRanges)
        {
            if (open.Text.Length > 0 && open.Text[^1] != ' ' && open.Text.Length < MaxCoveredChars)
            {
                open.Text.Append(' ');
            }

            if (open.Text.Length >= MaxCoveredChars)
            {
                (filled ??= []).Add(id);
            }
        }

        MoveFull(filled);
    }

    private void MoveFull(List<string>? filled)
    {
        foreach (string id in filled ?? [])
        {
            if (_openRanges.Remove(id, out var open))
            {
                _fullRanges[id] = (Flatten(open.Text.ToString()), open.Heading);
            }
        }
    }

    /// <summary>
    /// A paragraph that turned out a heading (review #28): its tracked changes from <paramref name="changesAt"/> on, and the comment ranges
    /// started in it, wherever they now are (still filling, full, or closed inside it), placed under it.
    /// </summary>
    private void Refile(int changesAt, int rangesAt)
    {
        for (int i = changesAt; i < _changes.Count; i++)
        {
            _changes[i] = _changes[i] with { Heading = _heading };
        }

        for (int i = rangesAt; i < _rangesStarted.Count; i++)
        {
            string id = _rangesStarted[i];
            if (_openRanges.TryGetValue(id, out var open))
            {
                _openRanges[id] = (open.Text, _heading);
            }
            else if (_fullRanges.TryGetValue(id, out var full))
            {
                _fullRanges[id] = (full.Covered, _heading);
            }
            else if (_ranges.TryGetValue(id, out var closed))
            {
                _ranges[id] = (closed.Covered, _heading);
            }
        }
    }

    /// <summary>A heading's name as it is listed: a tracked deletion's words dropped, an insertion's marks taken off (review #28).</summary>
    private static string Unmarked(string text)
    {
        if (!text.Contains(OfficeText.InsertOpen, StringComparison.Ordinal) && !text.Contains(OfficeText.DeleteOpen, StringComparison.Ordinal))
        {
            return text;
        }

        string kept = DeletedSpan().Replace(text, "");
        kept = kept.Replace(OfficeText.InsertOpen, "", StringComparison.Ordinal).Replace(OfficeText.InsertClose, "", StringComparison.Ordinal);
        return MultiSpace().Replace(kept, " ").Trim();
    }

    /// <summary>
    /// A tracked insertion or deletion inside a paragraph (2026-12-05, Item #23): its text between CriticMarkup's marks, written as plain
    /// characters, and kept for the list after the body with its author and the heading above it. One that holds no text leaves no marks.
    /// </summary>
    private void Change(XmlReader reader, Line line, bool inserted)
    {
        string author = OfficeXml.Plain(_x.Attr(reader, "author", OfficeXml.W) ?? "");
        int open = line.Mark(inserted ? OfficeText.InsertOpen : OfficeText.DeleteOpen, out bool spaced);
        int at = line.Length;
        bool before = _inDeletion;
        _inDeletion = before || !inserted;
        try
        {
            OfficeXml.Children(reader, () => Inline(reader, line));
        }
        finally
        {
            _inDeletion = before;
        }

        string text = line.Since(at).Trim();
        if (text.Length == 0)
        {
            line.Unmark(open, spaced);
            return;
        }

        line.Mark(inserted ? OfficeText.InsertClose : OfficeText.DeleteClose, out _, closing: true);
        if (_part == _main)
        {
            _changes.Add(new TrackedChange(author, inserted, text, _heading));
        }
    }

    /// <summary>
    /// A whole block inserted or deleted (2026-12-05, Item #23): each of its paragraphs marked and kept as a change. The marks go inside a
    /// heading's <c>#</c>s or a list item's indent and mark (2026-12-06, review #27: <c>{++# Title++}</c> was no heading), and the change is
    /// kept without them; a table in the block is marked and counted by <see cref="ChangedTable"/>.
    /// </summary>
    private void BlockChange(XmlReader reader, Action<string, bool> emit, bool nested, bool inserted)
    {
        string author = OfficeXml.Plain(_x.Attr(reader, "author", OfficeXml.W) ?? "");
        bool before = _inDeletion;
        var outer = _blockChange;
        _inDeletion = before || !inserted;
        _blockChange = (inserted, author);
        try
        {
            Blocks(reader, (t, list) =>
            {
                string prefix = (list ? ListPrefix() : HeadingPrefix()).Match(t) is { Success: true } m ? m.Value : "";
                string rest = t[prefix.Length..];
                emit(prefix + (inserted ? OfficeText.InsertOpen : OfficeText.DeleteOpen) + rest + (inserted ? OfficeText.InsertClose : OfficeText.DeleteClose), list);
                if (_part == _main)
                {
                    _changes.Add(new TrackedChange(author, inserted, rest, _heading));
                }
            }, nested);
        }
        finally
        {
            _inDeletion = before;
            _blockChange = outer;
        }
    }

    /// <summary>
    /// A table inside a whole inserted or deleted block (review #27): its rows written whole, the open mark on a line before them and the close
    /// mark after, and one change kept for it. A table with no rows written leaves no marks.
    /// </summary>
    private void ChangedTable(XmlReader reader, Action<string, bool> emit, bool inserted, string author)
    {
        int mark = _out.Length;
        bool wasList = _lastWasList;
        Body(inserted ? OfficeText.InsertOpen : OfficeText.DeleteOpen, false);
        int opened = _out.Length;
        Table(reader, emit, nested: false);
        if (_out.Length == opened)
        {
            _out.Length = mark;
            _lastWasList = wasList;
            return;
        }

        Body(inserted ? OfficeText.InsertClose : OfficeText.DeleteClose, false);
        if (_part == _main)
        {
            _changes.Add(new TrackedChange(author, inserted, OfficeText.TableChange, _heading, Table: true));
        }
    }

    [GeneratedRegex(@"^#{1,6} ", RegexOptions.CultureInvariant)]
    private static partial Regex HeadingPrefix();

    [GeneratedRegex(@"^ *(?:[-*+]|\d+[.)]) ", RegexOptions.CultureInvariant)]
    private static partial Regex ListPrefix();

    [GeneratedRegex(@"\{--.*?--\}", RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex DeletedSpan();

    [GeneratedRegex(@" {2,}", RegexOptions.CultureInvariant)]
    private static partial Regex MultiSpace();

    private void Section(string heading, List<string> lines)
    {
        if (lines.Count == 0)
        {
            return;
        }

        _lastWasList = false;
        Body(heading + "\n" + string.Join("\n", lines), false);
    }

    /// <summary>A part held whole, read from its root element's children, its fields' state its own.</summary>
    private void Whole(string part, Action<XmlReader> read)
    {
        string before = _part;
        _part = part;
        _fields.Clear();
        try
        {
            OfficePackage.Guard(part, () =>
            {
                using var reader = _package.Whole(part);
                reader.MoveToContent();
                read(reader);
                return 0;
            });
        }
        finally
        {
            _part = before;
        }
    }

    /// <summary>
    /// The paragraph styles' heading levels and lists, followed down their <c>basedOn</c> chains, and the numbering styles' lists (review
    /// P9-07). Styles that won't load leave Word's built-in heading ids (2026-10-28, review P2-04: a bad <c>styles.xml</c> made the whole
    /// document "damaged").
    /// </summary>
    private void LoadStyles()
    {
        var styles = new Dictionary<string, (string? Name, string? BasedOn, int? Outline, string? NumId, int? Level)>(StringComparer.Ordinal);
        try
        {
            ReadStyles(styles);
        }
        catch (OfficeReadException)
        {
            styles.Clear();
            _numberingStyles.Clear();
        }

        Resolve(styles);
    }

    private void ReadStyles(Dictionary<string, (string? Name, string? BasedOn, int? Outline, string? NumId, int? Level)> styles)
    {
        if (_package.Related(_main, "styles") is { } part)
        {
            Whole(part, reader => OfficeXml.Children(reader, () =>
            {
                if (_x.Is(reader, OfficeXml.W, "style") && _x.Attr(reader, "type", OfficeXml.W) == "numbering" && _x.Attr(reader, "styleId", OfficeXml.W) is { } listStyle)
                {
                    using var sub = reader.ReadSubtree();
                    while (sub.Read())
                    {
                        if (_x.Is(sub, OfficeXml.W, "numId") && _x.Attr(sub, "val", OfficeXml.W) is { } listNum)
                        {
                            _numberingStyles[listStyle] = listNum;
                        }
                    }

                    return;
                }

                if (_x.Is(reader, OfficeXml.W, "style") && _x.Attr(reader, "type", OfficeXml.W) is null or "paragraph" && _x.Attr(reader, "styleId", OfficeXml.W) is { } id)
                {
                    string? name = null, basedOn = null, numId = null;
                    int? outline = null, level = null;
                    OfficeXml.Children(reader, () =>
                    {
                        if (_x.Is(reader, OfficeXml.W, "name"))
                        {
                            name = _x.Attr(reader, "val", OfficeXml.W);
                        }
                        else if (_x.Is(reader, OfficeXml.W, "basedOn"))
                        {
                            basedOn = _x.Attr(reader, "val", OfficeXml.W);
                        }
                        else if (_x.Is(reader, OfficeXml.W, "pPr"))
                        {
                            OfficeXml.Children(reader, () =>
                            {
                                if (_x.Is(reader, OfficeXml.W, "outlineLvl"))
                                {
                                    outline = Int(_x.Attr(reader, "val", OfficeXml.W));
                                }
                                else if (_x.Is(reader, OfficeXml.W, "numPr"))
                                {
                                    OfficeXml.Children(reader, () =>
                                    {
                                        if (_x.Is(reader, OfficeXml.W, "numId"))
                                        {
                                            numId = _x.Attr(reader, "val", OfficeXml.W);
                                        }
                                        else if (_x.Is(reader, OfficeXml.W, "ilvl"))
                                        {
                                            level = Int(_x.Attr(reader, "val", OfficeXml.W));
                                        }

                                        OfficeXml.Skip(reader);
                                    });
                                    return;
                                }

                                OfficeXml.Skip(reader);
                            });
                            return;
                        }

                        OfficeXml.Skip(reader);
                    });
                    styles[id] = (name, basedOn, outline, numId, level);
                    return;
                }

                OfficeXml.Skip(reader);
            }));
        }
    }

    private void Resolve(Dictionary<string, (string? Name, string? BasedOn, int? Outline, string? NumId, int? Level)> styles)
    {
        foreach (string id in styles.Keys)
        {
            string? current = id;
            for (int depth = 0; current is not null && depth < MaxStyleDepth && styles.TryGetValue(current, out var style); depth++)
            {
                int? level = HeadingOf(style.Name, current) ?? (style.Outline is >= 0 and < 9 ? style.Outline + 1 : null);
                if (level is { } found)
                {
                    _headings[id] = found;
                    break;
                }

                current = style.BasedOn;
            }

            current = id;
            for (int depth = 0; current is not null && depth < MaxStyleDepth && styles.TryGetValue(current, out var style); depth++)
            {
                if (style.NumId is { } numId)
                {
                    _styleLists[id] = (numId, style.Level ?? 0);
                    break;
                }

                current = style.BasedOn;
            }
        }

        if (styles.Count == 0)
        {
            // No styles part: Word's own ids still say heading.
            foreach (string id in new[] { "Title", "Heading1", "Heading2", "Heading3", "Heading4", "Heading5", "Heading6" })
            {
                _headings[id] = HeadingOf(null, id)!.Value;
            }
        }
    }

    private static int? HeadingOf(string? name, string id)
    {
        foreach (string candidate in new[] { name ?? "", id })
        {
            if (candidate.Equals("Title", StringComparison.OrdinalIgnoreCase))
            {
                return 1;
            }

            if (HeadingName().Match(candidate) is { Success: true } match)
            {
                return int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            }
        }

        return null;
    }

    [GeneratedRegex("^heading ?([1-9])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HeadingName();

    /// <summary>
    /// Which lists number their items: <c>numId</c> → its abstract list's levels, ordered unless a bullet (or none). A <c>numStyleLink</c> is
    /// followed to the numbering style's list, and a <c>w:num</c>'s <c>lvlOverride</c> wins (2026-10-28, review P9-07: lists numbered either
    /// way read as bullets). Numbering that won't load leaves every list a bullet list (review P2-04), the body still read.
    /// </summary>
    private void LoadNumbering()
    {
        if (_package.Related(_main, "numbering") is not { } part)
        {
            return;
        }

        var abstracts = new Dictionary<string, Dictionary<int, bool>>(StringComparer.Ordinal);
        var links = new Dictionary<string, string>(StringComparer.Ordinal);
        var nums = new Dictionary<string, string>(StringComparer.Ordinal);
        var overrides = new Dictionary<string, Dictionary<int, bool>>(StringComparer.Ordinal);
        try
        {
            Whole(part, reader => OfficeXml.Children(reader, () =>
            {
                if (_x.Is(reader, OfficeXml.W, "abstractNum") && _x.Attr(reader, "abstractNumId", OfficeXml.W) is { } abstractId)
                {
                    var levels = new Dictionary<int, bool>();
                    OfficeXml.Children(reader, () =>
                    {
                        if (_x.Is(reader, OfficeXml.W, "numStyleLink") && _x.Attr(reader, "val", OfficeXml.W) is { } link)
                        {
                            links[abstractId] = link;
                            OfficeXml.Skip(reader);
                            return;
                        }

                        Level(reader, levels);
                    });
                    abstracts[abstractId] = levels;
                    return;
                }

                if (_x.Is(reader, OfficeXml.W, "num") && _x.Attr(reader, "numId", OfficeXml.W) is { } numId)
                {
                    var over = new Dictionary<int, bool>();
                    OfficeXml.Children(reader, () =>
                    {
                        if (_x.Is(reader, OfficeXml.W, "abstractNumId") && _x.Attr(reader, "val", OfficeXml.W) is { } abstractNumId)
                        {
                            nums[numId] = abstractNumId;
                        }
                        else if (_x.Is(reader, OfficeXml.W, "lvlOverride"))
                        {
                            OfficeXml.Children(reader, () => Level(reader, over));
                            return;
                        }

                        OfficeXml.Skip(reader);
                    });
                    if (over.Count > 0)
                    {
                        overrides[numId] = over;
                    }

                    return;
                }

                OfficeXml.Skip(reader);
            }));
        }
        catch (OfficeReadException)
        {
            return;
        }

        foreach (var (numId, abstractId) in nums)
        {
            // One hop through a numbering style at a time, as deep as a style chain goes.
            string current = abstractId;
            for (int hop = 0; hop < MaxStyleDepth && links.TryGetValue(current, out string? style) && _numberingStyles.TryGetValue(style, out string? linkedNum)
                && nums.TryGetValue(linkedNum, out string? linked) && linked != current; hop++)
            {
                current = linked;
            }

            var levels = abstracts.TryGetValue(current, out var found) ? new Dictionary<int, bool>(found) : [];
            if (overrides.TryGetValue(numId, out var over))
            {
                foreach (var (level, ordered) in over)
                {
                    levels[level] = ordered;
                }
            }

            if (levels.Count > 0)
            {
                _numbering[numId] = levels;
            }
        }
    }

    /// <summary>A <c>w:lvl</c> the reader stands on: whether that level numbers its items; anything else skipped.</summary>
    private void Level(XmlReader reader, Dictionary<int, bool> levels)
    {
        if (_x.Is(reader, OfficeXml.W, "lvl") && Int(_x.Attr(reader, "ilvl", OfficeXml.W)) is { } ilvl)
        {
            OfficeXml.Children(reader, () =>
            {
                if (_x.Is(reader, OfficeXml.W, "numFmt"))
                {
                    levels[ilvl] = _x.Attr(reader, "val", OfficeXml.W) is not (null or "bullet" or "none");
                }

                OfficeXml.Skip(reader);
            });
            return;
        }

        OfficeXml.Skip(reader);
    }

    private static int? Int(string? value) => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : null;


    /// <summary>One paragraph's text as it builds: hidden runs wrapped in their marks, a field's code left out, markers spaced from the words.</summary>
    private sealed class Line(WordReader owner)
    {
        private readonly StringBuilder _text = new();
        private readonly int _max = owner.Room();
        private bool _hidden;
        private bool _spaceNext;

        /// <summary>How many more characters the paragraph takes; past it, text is left out (review P5-03).</summary>
        public int Left => Math.Max(_max - _text.Length, 0);

        public void Add(string text, bool hidden)
        {
            if (text.Length == 0 || owner.InFieldCode || (hidden && owner.Bare) || Left == 0)
            {
                return;
            }

            if (hidden != _hidden && !owner.Bare)
            {
                _text.Append(hidden ? OfficeText.HiddenOpen : OfficeText.HiddenClose);
                _hidden = hidden;
            }

            if (_spaceNext && !char.IsWhiteSpace(text[0]) && text[0] is not ('.' or ',' or ';' or ':' or '!' or '?' or ')' or ']' or '}'))
            {
                _text.Append(' ');
            }

            _spaceNext = false;
            var added = text.AsSpan(0, Math.Min(text.Length, Math.Max(Left, 0)));

            // 2026-12-08, review fix #65: deleted text (changes: true writes it inside its mark) is never covered text, so a range reads
            // the document as it stands, not its old words mixed with the new.
            if (owner._openRanges.Count > 0 && !owner._inDeletion)
            {
                owner.Capture(added);
            }

            _text.Append(added);
        }

        /// <summary>How long the paragraph's text is so far.</summary>
        public int Length => _text.Length;

        /// <summary>The paragraph's text from <paramref name="at"/> on.</summary>
        public string Since(int at) => at >= _text.Length ? "" : _text.ToString(at, _text.Length - at);

        /// <summary>The paragraph cut back to <paramref name="at"/> characters.</summary>
        public void CutTo(int at)
        {
            if (at < _text.Length)
            {
                _text.Length = at;
            }
        }

        /// <summary>
        /// A tracked change's mark (2026-12-05, Item #23), written as it is: never escaped, never kept as covered text. Where it was written
        /// from, so an empty change can be taken back, and <paramref name="spaced"/> when it wrote the pending space before it. A
        /// <paramref name="closing"/> mark is written past the paragraph's cap too (2026-12-08, review #37: a change that filled the paragraph was
        /// left open): its change had text, so its open mark was written. A hidden run open is closed first (review #38), so the mark never sits
        /// inside it; the next hidden text opens it again.
        /// </summary>
        public int Mark(string mark, out bool spaced, bool closing = false)
        {
            int at = _text.Length;
            spaced = false;
            if (owner.InFieldCode || (Left == 0 && !closing))
            {
                return at;
            }

            if (_hidden)
            {
                _text.Append(OfficeText.HiddenClose);
                _hidden = false;
                at = _text.Length;
            }

            if (_spaceNext && _text.Length > 0 && !char.IsWhiteSpace(_text[^1]))
            {
                _text.Append(' ');
                _spaceNext = false;
                spaced = true;
            }

            _text.Append(mark);
            return at;
        }

        /// <summary>
        /// An empty change's open mark taken back to <paramref name="at"/>, and the space it wrote owed again (2026-12-06, review #56: an empty
        /// insertion between two words joined them).
        /// </summary>
        public void Unmark(int at, bool spaced)
        {
            CutTo(at);
            if (spaced)
            {
                _spaceNext = true;
            }
        }

        /// <summary>Text already built (a link's), placed outside any hidden mark.</summary>
        public void Raw(string text) => Add(text, false);

        /// <summary>A marker for what isn't text; none read aloud.</summary>
        public void Marker(string marker, bool hidden)
        {
            if (!owner.Bare)
            {
                Piece(marker, hidden);
            }
        }

        /// <summary>A piece that stands apart from the words around it: a space before and after.</summary>
        public void Piece(string text, bool hidden)
        {
            if (text.Length == 0 || owner.InFieldCode || (hidden && owner.Bare))
            {
                return;
            }

            if (_text.Length > 0 && !char.IsWhiteSpace(_text[^1]))
            {
                _spaceNext = true;
            }

            Add(text, hidden);
            _spaceNext = true;
        }

        public string Finish()
        {
            if (_hidden)
            {
                _text.Append(OfficeText.HiddenClose);
                _hidden = false;
            }

            return _text.ToString().Trim();
        }
    }
}

using System.Xml;

namespace NeonSidekick.Office;

/// <summary>What a workbook write did: a new file (or one replaced whole), a sheet added, a sheet replaced.</summary>
public enum WorkbookWrite
{
    New,
    Added,
    ReplacedSheet,
}

/// <summary>
/// A workbook being written with one sheet in it (2026-10-29, the Office writing plan): a new one (<see cref="ExcelWriter"/>) or an existing
/// one gaining or replacing a sheet (<see cref="WorkbookAppender"/>). Fill <see cref="Sheet"/>, then <see cref="Finish"/>; disposed
/// unfinished, the package is left half-written for the caller's <c>PendingWrite</c> to throw away.
/// </summary>
public interface IWorkbookJob : IDisposable
{
    /// <summary>The sheet to fill: <see cref="ISheetRows.Begin"/>, then the rows.</summary>
    SheetWriter Sheet { get; }

    /// <summary>The sheet closed and the rest of the package written.</summary>
    SheetResult Finish();
}

/// <summary>
/// A word a sheet colors wherever a marked column holds it (2026-12-29, <c>/bench export</c>'s verdicts): a conditional format, so the color survives
/// a sort or an edit. <paramref name="Fill"/> and <paramref name="Text"/> are <c>RRGGBB</c>.
/// </summary>
public sealed record WordColor(string Word, string Fill, string Text);

/// <summary>
/// A new workbook, of one sheet or, since 2026-12-29 (<see cref="NextSheet"/>, <c>/bench export</c>), of several (2026-10-29, the Office writing plan): <c>xl/workbook.xml</c> (a <c>bookViews</c>, the sheet, the filter's
/// hidden <c>_xlnm._FilterDatabase</c> name as Excel writes it), its relationships, the styles (a normal and a bold font, number formats
/// <see cref="FirstFormatId"/>+ for <c>yyyy-mm-dd</c>, <c>yyyy-mm-dd hh:mm:ss</c>, <c>hh:mm:ss</c> and <c>[h]:mm:ss</c>, which
/// <see cref="NumberFormats"/> reads back as dates and times), the sheet, and the properties.
/// </summary>
public sealed class ExcelWriter : IWorkbookJob
{
    public const string WorkbookType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";
    public const string StylesType = "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml";

    /// <summary>The first custom number format's id: 0–163 are Excel's own.</summary>
    public const int FirstFormatId = 164;

    /// <summary>The four number formats, in <see cref="SheetStyles"/>' order after the header: date, date-time, time, duration.</summary>
    public static readonly IReadOnlyList<string> FormatCodes = ["yyyy-mm-dd", "yyyy-mm-dd hh:mm:ss", "hh:mm:ss", "[h]:mm:ss"];

    /// <summary>Excel's built-in format 1, <c>0</c>: a whole number with every digit. Built in, so no <c>numFmt</c> declares it.</summary>
    public const int IntegerFormatId = 1;

    private const string Ns = SheetWriter.Ns;

    private readonly OfficePackageWriter _package;
    private readonly string? _title;
    private readonly IReadOnlyList<WordColor> _colors;
    private readonly List<(string Name, string FilterRange)> _done = [];   // the sheets finished, in order
    private string _sheetName;
    private XmlWriter _sheetXml;

    /// <param name="output">Where the file goes (left open).</param>
    /// <param name="sheetName">The sheet's name, already judged by <see cref="SheetName"/>.</param>
    /// <param name="title">The document's title for its properties; null for none.</param>
    /// <param name="colors">The words a sheet may color (<see cref="SheetWriter.ColorColumns"/>); null, as every other workbook, writes no <c>dxfs</c>.</param>
    public ExcelWriter(Stream output, string sheetName, TimeProvider time, string? title = null, IReadOnlyList<WordColor>? colors = null)
    {
        _package = new OfficePackageWriter(output, time);
        _sheetName = sheetName ?? throw new ArgumentNullException(nameof(sheetName));
        _title = title;
        _colors = colors ?? [];
        using (var w = _package.Part("xl/styles.xml", StylesType))
        {
            WriteStyles(w, _colors);
        }

        (_sheetXml, Sheet) = Open();
    }

    /// <summary>The sheet being filled: the first, then each <see cref="NextSheet"/>'s.</summary>
    public SheetWriter Sheet { get; private set; }

    /// <summary>
    /// The open sheet finished and another begun after it (2026-12-29, <c>/bench export</c>): the zip takes one part at a time, so a sheet is done
    /// before the next. <paramref name="name"/> is already judged by <see cref="SheetName"/> and unlike the others.
    /// </summary>
    public SheetWriter NextSheet(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        CloseSheet();
        _sheetName = name;
        (_sheetXml, Sheet) = Open();
        return Sheet;
    }

    // The next worksheet part, in the workbook's order; the first is the selected tab.
    private (XmlWriter Xml, SheetWriter Sheet) Open()
    {
        var xml = _package.Part("xl/" + SheetTarget(_done.Count), SheetWriter.ContentType);
        return (xml, new SheetWriter(xml, new SheetStyles(1, 2, 3, 4, 5, 6), date1904: false, selected: _done.Count == 0, _colors));
    }

    private SheetResult CloseSheet()
    {
        var result = Sheet.Finish();
        _sheetXml.Dispose();
        _done.Add((_sheetName, result.FilterRange));
        return result;
    }

    private static string Number(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static string SheetTarget(int index) => "worksheets/sheet" + Number(index + 1) + ".xml";

    /// <summary>The last sheet closed and the rest of the package written; the last sheet's figures.</summary>
    public SheetResult Finish()
    {
        var result = CloseSheet();
        using (var w = _package.Part("xl/workbook.xml", WorkbookType))
        {
            w.WriteStartElement("workbook", Ns);
            w.WriteAttributeString("xmlns", "r", null, OfficePackageWriter.RNs);
            w.WriteStartElement("bookViews", Ns);
            w.WriteStartElement("workbookView", Ns);
            w.WriteEndElement();
            w.WriteEndElement();
            w.WriteStartElement("sheets", Ns);
            for (int i = 0; i < _done.Count; i++)
            {
                w.WriteStartElement("sheet", Ns);
                w.WriteAttributeString("name", _done[i].Name);
                w.WriteAttributeString("sheetId", Number(i + 1));
                w.WriteAttributeString("id", OfficePackageWriter.RNs, "rId" + Number(i + 1));
                w.WriteEndElement();
            }

            w.WriteEndElement();
            w.WriteStartElement("definedNames", Ns);
            for (int i = 0; i < _done.Count; i++)
            {
                FilterName(w, i, _done[i].Name, _done[i].FilterRange);
            }

            w.WriteEndElement();
            w.WriteEndElement();
        }

        for (int i = 0; i < _done.Count; i++)
        {
            _package.Relate("xl/workbook.xml", "rId" + Number(i + 1), "worksheet", SheetTarget(i));
        }

        _package.Relate("xl/workbook.xml", "rId" + Number(_done.Count + 1), "styles", "styles.xml");
        _package.Relate("", _package.NextId(""), "officeDocument", "xl/workbook.xml");
        _package.Properties(_title);
        _package.Finish();
        return result;
    }

    public void Dispose()
    {
        _sheetXml.Dispose();
        _package.Dispose();
    }

    /// <summary>The filter's hidden name, as Excel writes it for a sheet's autofilter: scoped to the sheet at <paramref name="position"/> (hidden sheets count).</summary>
    public static void FilterName(XmlWriter w, int position, string sheet, string range)
    {
        ArgumentNullException.ThrowIfNull(w);
        w.WriteStartElement("definedName", Ns);
        w.WriteAttributeString("name", "_xlnm._FilterDatabase");
        w.WriteAttributeString("localSheetId", position.ToString(System.Globalization.CultureInfo.InvariantCulture));
        w.WriteAttributeString("hidden", "1");
        w.WriteString("'" + sheet.Replace("'", "''", StringComparison.Ordinal) + "'!" + range);
        w.WriteEndElement();
    }

    /// <summary>One custom number format.</summary>
    public static void NumFmt(XmlWriter w, int id, string code)
    {
        ArgumentNullException.ThrowIfNull(w);
        w.WriteStartElement("numFmt", Ns);
        w.WriteAttributeString("numFmtId", id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        w.WriteAttributeString("formatCode", code);
        w.WriteEndElement();
    }

    /// <summary>One cell format: a number format and a font over the default fill, border and cell style.</summary>
    public static void Xf(XmlWriter w, int numFmtId, int fontId)
    {
        ArgumentNullException.ThrowIfNull(w);
        w.WriteStartElement("xf", Ns);
        w.WriteAttributeString("numFmtId", numFmtId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        w.WriteAttributeString("fontId", fontId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        w.WriteAttributeString("fillId", "0");
        w.WriteAttributeString("borderId", "0");
        w.WriteAttributeString("xfId", "0");
        if (numFmtId != 0)
        {
            w.WriteAttributeString("applyNumberFormat", "1");
        }

        if (fontId != 0)
        {
            w.WriteAttributeString("applyFont", "1");
        }

        w.WriteEndElement();
    }

    /// <summary>
    /// The two fills Excel requires first (<c>none</c>, <c>gray125</c>); a workbook's styles with none get them too (2026-10-30, review F18),
    /// since every cell format here names fill 0.
    /// </summary>
    public static void DefaultFills(XmlWriter w)
    {
        ArgumentNullException.ThrowIfNull(w);
        foreach (string pattern in new[] { "none", "gray125" })
        {
            w.WriteStartElement("fill", Ns);
            w.WriteStartElement("patternFill", Ns);
            w.WriteAttributeString("patternType", pattern);
            w.WriteEndElement();
            w.WriteEndElement();
        }
    }

    /// <summary>An empty border, the one every cell format here names (border 0).</summary>
    public static void DefaultBorder(XmlWriter w)
    {
        ArgumentNullException.ThrowIfNull(w);
        w.WriteStartElement("border", Ns);
        foreach (string side in new[] { "left", "right", "top", "bottom", "diagonal" })
        {
            w.WriteStartElement(side, Ns);
            w.WriteEndElement();
        }

        w.WriteEndElement();
    }

    /// <summary>The cell style format every cell format here names (<c>xfId</c> 0).</summary>
    public static void DefaultStyleXf(XmlWriter w)
    {
        ArgumentNullException.ThrowIfNull(w);
        w.WriteStartElement("xf", Ns);
        w.WriteAttributeString("numFmtId", "0");
        w.WriteAttributeString("fontId", "0");
        w.WriteAttributeString("fillId", "0");
        w.WriteAttributeString("borderId", "0");
        w.WriteEndElement();
    }

    /// <summary>A Calibri 11 font, bold when asked.</summary>
    public static void Font(XmlWriter w, bool bold)
    {
        ArgumentNullException.ThrowIfNull(w);
        w.WriteStartElement("font", Ns);
        if (bold)
        {
            w.WriteStartElement("b", Ns);
            w.WriteEndElement();
        }

        foreach (var (name, value) in new[] { ("sz", "11"), ("name", "Calibri"), ("family", "2") })
        {
            w.WriteStartElement(name, Ns);
            w.WriteAttributeString("val", value);
            w.WriteEndElement();
        }

        w.WriteEndElement();
    }

    /// <summary>The styles part: <c>cellXfs</c> 0 plain, 1 the bold header, 2–5 the four formats, 6 a whole number in full (built-in format 1, <c>0</c>).</summary>
    /// <param name="colors">A <c>dxf</c> each, in order (2026-12-29); null or none writes no <c>dxfs</c>.</param>
    public static void WriteStyles(XmlWriter w, IReadOnlyList<WordColor>? colors = null)
    {
        ArgumentNullException.ThrowIfNull(w);
        w.WriteStartElement("styleSheet", Ns);
        w.WriteStartElement("numFmts", Ns);
        w.WriteAttributeString("count", FormatCodes.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        for (int i = 0; i < FormatCodes.Count; i++)
        {
            NumFmt(w, FirstFormatId + i, FormatCodes[i]);
        }

        w.WriteEndElement();
        w.WriteStartElement("fonts", Ns);
        w.WriteAttributeString("count", "2");
        Font(w, bold: false);
        Font(w, bold: true);
        w.WriteEndElement();
        w.WriteStartElement("fills", Ns);
        w.WriteAttributeString("count", "2");
        DefaultFills(w);
        w.WriteEndElement();
        w.WriteStartElement("borders", Ns);
        w.WriteAttributeString("count", "1");
        DefaultBorder(w);
        w.WriteEndElement();
        w.WriteStartElement("cellStyleXfs", Ns);
        w.WriteAttributeString("count", "1");
        DefaultStyleXf(w);
        w.WriteEndElement();
        w.WriteStartElement("cellXfs", Ns);
        w.WriteAttributeString("count", (3 + FormatCodes.Count).ToString(System.Globalization.CultureInfo.InvariantCulture));
        Xf(w, 0, 0);
        Xf(w, 0, 1);
        for (int i = 0; i < FormatCodes.Count; i++)
        {
            Xf(w, FirstFormatId + i, 0);
        }

        Xf(w, IntegerFormatId, 0);

        w.WriteEndElement();
        w.WriteStartElement("cellStyles", Ns);
        w.WriteAttributeString("count", "1");
        w.WriteStartElement("cellStyle", Ns);
        w.WriteAttributeString("name", "Normal");
        w.WriteAttributeString("xfId", "0");
        w.WriteAttributeString("builtinId", "0");
        w.WriteEndElement();
        w.WriteEndElement();
        if (colors is { Count: > 0 })
        {
            w.WriteStartElement("dxfs", Ns);
            w.WriteAttributeString("count", Number(colors.Count));
            foreach (var color in colors)
            {
                Dxf(w, color);
            }

            w.WriteEndElement();
        }

        w.WriteEndElement();
    }

    /// <summary>
    /// A conditional format's look (2026-12-29): the text's color, then the fill as Excel writes one, no pattern named and the color in
    /// <c>bgColor</c>. A cell's solid fill keeps it in <c>fgColor</c>; here Excel would not show that, and the schema can't tell.
    /// </summary>
    private static void Dxf(XmlWriter w, WordColor color)
    {
        w.WriteStartElement("dxf", Ns);
        w.WriteStartElement("font", Ns);
        w.WriteStartElement("color", Ns);
        w.WriteAttributeString("rgb", "FF" + color.Text);
        w.WriteEndElement();
        w.WriteEndElement();
        w.WriteStartElement("fill", Ns);
        w.WriteStartElement("patternFill", Ns);
        w.WriteStartElement("bgColor", Ns);
        w.WriteAttributeString("rgb", "FF" + color.Fill);
        w.WriteEndElement();
        w.WriteEndElement();
        w.WriteEndElement();
        w.WriteEndElement();
    }
}

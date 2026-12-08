using System.Text;
using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Audits;
using NeonSidekick.Files;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Office;
using NeonSidekick.Pdf;
using NeonSidekick.Plans;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.Web;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>compare_documents</c> (2026-12-05, Item #21): PDF, Word and text sides through the readers' own refusals, a PDF's pages from the fake
/// browser as <c>PdfFixesTests</c> gives them, the changes paged with <c>from_char</c>, and a downloaded side fenced.
/// </summary>
public sealed class CompareDocumentsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", "compare-" + Guid.NewGuid().ToString("N"));
    private readonly string _root;
    private readonly WorkingDirectory _files;
    private readonly AppSettingsData _settings = new();
    private readonly FakeHeadlessBrowser _browser = new();
    private readonly CompareDocumentsTool _tool;

    private static readonly byte[] PdfHead = Encoding.ASCII.GetBytes("%PDF-1.7\n% made for a test\n%%EOF\n");

    public CompareDocumentsTests()
    {
        _root = Path.Combine(_dir, "files");
        Directory.CreateDirectory(_root);
        _files = new WorkingDirectory(() => _root, new ManualTimeProvider());
        _tool = new CompareDocumentsTool(_files, new PdfReading(_browser, () => _browser.Executable), () => _settings);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private void Write(string name, string text) => File.WriteAllText(Path.Combine(_root, name), text);

    private void Pdf(string name, params string[] pages)
    {
        File.WriteAllBytes(Path.Combine(_root, name), PdfHead);
        _browser.PdfReadPages.Clear();
        for (int i = 0; i < pages.Length; i++)
        {
            _browser.PdfReadPages.Add(new PdfPageRead(i + 1, pages[i], null, 0, 0));
        }
    }

    private async Task<string> Compare(string old, string @new, int? fromChar = null, CompareDocumentsTool? tool = null)
    {
        var arguments = new AIFunctionArguments { [CompareDocumentsTool.OldArgument] = old, [CompareDocumentsTool.NewArgument] = @new };
        if (fromChar is { } from)
        {
            arguments[CompareDocumentsTool.FromCharArgument] = from;
        }

        return (string)(await (tool ?? _tool).InvokeAsync(arguments))!;
    }

    [Fact]
    public async Task APdf_AgainstAWordFile_ListsTheChangedSentence_WithItsPageAndHeading()
    {
        Pdf("v1.pdf", "Payment terms\nThe buyer pays on receipt of the invoice. Payment is due within 30 days.", "Disputes go to the courts of Ohio.");
        File.WriteAllBytes(Path.Combine(_root, "v2.docx"), TestOffice.Docx(
            TestOffice.P("Payment terms", "Heading1") + TestOffice.P("The buyer pays on receipt of the invoice. Payment is due within 45 days.") +
            TestOffice.P("Disputes go to the courts of Ohio.") + "<w:p><w:r><w:rPr><w:vanish/></w:rPr><w:t>Hidden words.</w:t></w:r></w:p>"));

        string answer = await Compare("v1.pdf", "v2.docx");

        Assert.StartsWith("v1.pdf (2 pages) → v2.docx (", answer);
        Assert.Contains("): 1 change (1 sentence removed, 1 added)", answer);
        Assert.Contains("\n## 1 · p. 1 → \"Payment terms\"\n", answer);
        Assert.Contains("- Payment is due within 30 days.\n+ Payment is due within 45 days.", answer);
        Assert.DoesNotContain("Hidden", answer);   // hidden text isn't in a PDF made of the file either
    }

    [Fact]
    public async Task TheSameWords_AreSame_AndTextFilesCompare()
    {
        Write("a.txt", "One line here.\nAnother line.\n");
        Write("b.txt", "One line\nhere. Another line.\n");
        Assert.Equal(CompareText.Same("a.txt", "b.txt"), await Compare("a.txt", "b.txt"));

        Write("c.txt", "One line there.\n\nAnother line.\n");
        string answer = await Compare("a.txt", "c.txt");
        Assert.Contains("## 1 · line 1", answer);
    }

    [Fact]
    public async Task TheRefusals_AreTheReadersOwn()
    {
        Write("a.txt", "x");
        File.WriteAllBytes(Path.Combine(_root, "book.xlsx"), TestOffice.Xlsx([new TestOffice.SheetSpec("S", "")]));

        Assert.Equal(CompareText.NotComparable("book.xlsx"), await Compare("book.xlsx", "a.txt"));
        Assert.Equal(OfficeText.Legacy("old.doc"), await Compare("old.doc", "a.txt"));
        Assert.Equal(OfficeText.OpenDocument("a.odt"), await Compare("a.txt", "a.odt"));
        Assert.Equal(OfficeReader.RefuseByName("~$report.docx"), await Compare("~$report.docx", "a.txt"));
        Assert.Equal(FileText.Error(FileOutcome.Missing, "gone.txt", "read"), await Compare("gone.txt", "a.txt"));
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal(CompareText.OnShare(@"\\server\share\x.pdf", offered: false), await Compare(@"\\server\share\x.pdf", "a.txt"));
        }


        File.WriteAllBytes(Path.Combine(_root, "sheet.docx"), TestOffice.Xlsx([new TestOffice.SheetSpec("S", "")]));
        Assert.Equal(OfficeText.OtherKind("sheet.docx", OfficeKind.Excel), await Compare("sheet.docx", "a.txt"));

        var noBrowser = new CompareDocumentsTool(_files, null, () => _settings);
        Pdf("v1.pdf", "x");
        Assert.Equal(PdfText.NoBrowserToRead, await Compare("v1.pdf", "a.txt", tool: noBrowser));
    }

    /// <summary>
    /// A scan (2026-12-07, review #66): a PDF side whose every page read is blank is refused with the way to see its pages, so two scans never
    /// read as the same; some blank pages are named in a note.
    /// </summary>
    [Fact]
    public async Task AScannedPdf_IsRefused_AndBlankPagesAreNamed()
    {
        Pdf("scan.pdf", "", "   ");
        File.WriteAllBytes(Path.Combine(_root, "v2.docx"), TestOffice.Docx(TestOffice.P("Some words here.")));
        Assert.Equal(CompareText.NoText("scan.pdf"), await Compare("scan.pdf", "v2.docx"));
        File.Copy(Path.Combine(_root, "scan.pdf"), Path.Combine(_root, "scan2.pdf"));
        Assert.Equal(CompareText.NoText("scan.pdf"), await Compare("scan.pdf", "scan2.pdf"));
        Assert.Equal("Error: 'scan.pdf': it has no text (a scan or pictures only); read_pdf with pictures: true shows its pages", CompareText.NoText("scan.pdf"));

        Pdf("v1.pdf", "The first page speaks.", "", "", "The last page speaks.", "");
        Write("v3.txt", "The first page speaks. The last page talks.");
        string answer = await Compare("v1.pdf", "v3.txt");
        Assert.Contains(CompareText.BlankPages("v1.pdf", [2, 3, 5]), answer);
        Assert.Equal("(pages 2\u20133, 5 of v1.pdf have no text (a scan or pictures only), so nothing on them was compared)", CompareText.BlankPages("v1.pdf", [2, 3, 5]));
        Assert.Equal("(page 4 of x.pdf has no text (a scan or pictures only), so nothing on it was compared)", CompareText.BlankPages("x.pdf", [4]));
    }

    [Fact]
    public async Task APdfReadShort_ComparesItsPagesFromOne_AndSaysSo()
    {
        string[] pages = [.. Enumerable.Range(1, 10).Select(i => "Sentence number " + i + " stands here.")];
        Pdf("v1.pdf", pages);
        _browser.PdfStopAfter = 6;
        Write("v2.txt", string.Join(" ", pages));

        string answer = await Compare("v1.pdf", "v2.txt");

        Assert.Contains(CompareText.ComparedPages(6, 10, "v1.pdf", "v2.txt"), answer);
        Assert.Contains("+ Sentence number 7 stands here.", answer);
        Assert.DoesNotContain("- Sentence", answer);
    }

    [Fact]
    public async Task ALongComparison_PagesAtAChangesStart_AndPastTheEndIsSaid()
    {
        var a = new StringBuilder();
        var b = new StringBuilder();
        for (int i = 0; i < 800; i++)
        {
            // A change every fourth paragraph: far enough apart to be hunks of their own.
            a.Append("Paragraph ").Append(i).Append(" says the old thing at some length to fill the page.\n\nKeep ").Append(i).Append(" as it is.\n\n");
            b.Append("Paragraph ").Append(i).Append(i % 4 == 0 ? " says the new thing" : " says the old thing").Append(" at some length to fill the page.\n\nKeep ").Append(i).Append(" as it is.\n\n");
        }

        Write("a.txt", a.ToString());
        Write("b.txt", b.ToString());

        string first = await Compare("a.txt", "b.txt");
        Assert.True(first.Length <= WorkingDirectory.MaxReadChars, first.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var part = System.Text.RegularExpressions.Regex.Match(first, @"from_char (\d+) reads on");
        Assert.True(part.Success);
        int next = int.Parse(part.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);

        string second = await Compare("a.txt", "b.txt", next);
        Assert.Contains("\n## ", second);
        Assert.DoesNotContain(first.Split('\n').Last(l => l.StartsWith("## ", StringComparison.Ordinal)), second);

        Assert.StartsWith("Error: the comparison has ", await Compare("a.txt", "b.txt", 10_000_000));
    }

    [Fact]
    public async Task AChangeLongerThanTheBudget_PagesForward_NeverOnTheSameFromChar()
    {
        // Review #11: a change starting where a page began and longer than the budget cut at its own start, paging nowhere.
        var filler = string.Concat(Enumerable.Range(1, 40).Select(i => "Keep sentence " + i + " as it was. "));
        Write("a.txt", "Alpha one. " + filler + "Omega stays.");
        Write("b.txt", "Alpha two. " + filler + string.Concat(Enumerable.Range(1, 1_500).Select(i => "Added sentence number " + i + " with a few more words. ")) + "Omega stays.");

        int from = 0;
        int pages = 0;
        while (true)
        {
            string answer = await Compare("a.txt", "b.txt", from == 0 ? null : from);
            Assert.True(answer.Length <= WorkingDirectory.MaxReadChars);
            var part = System.Text.RegularExpressions.Regex.Match(answer, @"from_char (\d+) reads on");
            if (!part.Success)
            {
                break;
            }

            int next = int.Parse(part.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            Assert.True(next > from, $"from_char {next} after {from}");
            from = next;
            Assert.True(++pages < 20, "paging never ended");
        }

        Assert.True(pages >= 2, pages.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>#130: a change whose first line is past the budget is cut inside that line, never at its heading's own newline.</summary>
    [Fact]
    public async Task AFirstLinePastTheBudget_IsCutInsideIt_TheHeadingNeverAlone()
    {
        Write("a.txt", string.Concat(Enumerable.Repeat("old word ", 8_000)));
        Write("b.txt", string.Concat(Enumerable.Repeat("new word ", 8_000)));

        string first = await Compare("a.txt", "b.txt");

        Assert.Contains("\n## 1 · line 1\n- old word old word", first);
        Assert.Matches(@"from_char \d+ reads on", first);
    }

    /// <summary>#70: a from_char on a surrogate pair's second half starts one later, so a page never opens on half an emoji.</summary>
    [Fact]
    public async Task AFromCharInsideAnEmoji_StartsAfterIt()
    {
        Write("a.txt", "Hi 😀 there.");
        Write("b.txt", "Hi 😀 here.");
        string raw = CompareText.HunkHeading(1, CompareText.Line(1), CompareText.Line(1)) + "\n- Hi 😀 there.\n+ Hi 😀 here.";
        int low = raw.IndexOf("😀", StringComparison.Ordinal) + 1;

        string answer = await Compare("a.txt", "b.txt", low);

        Assert.Contains(CompareText.Part(low + 1, raw.Length, raw.Length), answer);
        Assert.Contains("\n- Hi 😀 there.", await Compare("a.txt", "b.txt"));   // the whole, for the offsets above
    }

    [Fact]
    public async Task AWordFile_AgainstItsText_OneParagraphALine_HasNoChanges()
    {
        // Review #25: one sentence rule when the kinds differ; a Word body's lines no longer split where the text's don't.
        File.WriteAllBytes(Path.Combine(_root, "report.docx"), TestOffice.Docx(
            TestOffice.P("Results", "Heading1") + TestOffice.P("The trial ran for six weeks") + TestOffice.P("Everyone finished it.")));
        Write("report.txt", "Results\nThe trial ran for six weeks\nEveryone finished it.\n");

        Assert.Equal(CompareText.Same("report.docx", "report.txt"), await Compare("report.docx", "report.txt"));
    }

    [Fact]
    public async Task AWordSide_ReadOnlyInPart_SaysWhereItsReadStopped()
    {
        // Review #23: damage past a point stops the body; the answer says so instead of listing the rest as removed with no word.
        string doc = "<w:document xmlns:w=\"" + TestOffice.Transitional.W + "\"><w:body>" + TestOffice.P("Kept paragraph.") + "<w:p><w:r><w:t>broken";
        File.WriteAllBytes(Path.Combine(_root, "new.docx"), TestOffice.Zip([
            ("_rels/.rels", TestOffice.Rels(TestOffice.Transitional, ("rId1", "officeDocument", "word/document.xml"))), ("word/document.xml", doc)]));
        Write("old.txt", "Kept paragraph. A sentence that went.");

        string answer = await Compare("old.txt", "new.docx");

        Assert.Contains(CompareText.ReadStopped("new.docx", OfficeText.DamagedPast("word/document.xml")), answer);
        Assert.Equal(
            "(new.docx was compared only up to where its read stopped, so changes after that point may not be real) (x)",
            CompareText.ReadStopped("new.docx", "(x)"));
    }

    [WindowsFact]
    public async Task ADownloadedWordSide_HasItsHeadingsFencedToo()
    {
        // Review #13: the heading that places a change is the document's own text, fenced as its sentences are.
        File.WriteAllBytes(Path.Combine(_root, "a.docx"), TestOffice.Docx(TestOffice.P("Payment terms", "Heading1") + TestOffice.P("Pay in 30 days.")));
        File.WriteAllBytes(Path.Combine(_root, "b.docx"), TestOffice.Docx(TestOffice.P("Payment terms", "Heading1") + TestOffice.P("Pay in 45 days.")));
        File.WriteAllText(Path.Combine(_root, "b.docx") + MarkOfTheWeb.ZoneStream, "[ZoneTransfer]\r\nZoneId=3\r\n");

        string answer = await Compare("a.docx", "b.docx");

        Assert.Contains("\n## 1 · \"" + UntrustedText.QuoteOpen, answer);
        Assert.Equal("\"Payment terms\"", CompareText.Heading("Payment terms"));
    }

    [WindowsFact]
    public async Task ADownloadedSide_HasItsChangesFenced()
    {
        Write("a.txt", "One. Two.");
        Write("b.txt", "One. Three.");
        File.WriteAllText(Path.Combine(_root, "b.txt") + MarkOfTheWeb.ZoneStream, "[ZoneTransfer]\r\nZoneId=3\r\n");

        string answer = await Compare("a.txt", "b.txt");

        Assert.Contains(UntrustedText.QuoteOpen, answer);
        Assert.EndsWith(UntrustedText.QuoteNote, answer);
        Assert.DoesNotContain(UntrustedText.QuoteOpen, answer.Split('\n')[0]);
    }

    [Fact]
    public void TheTool_IsAQuietPlanModeRead_InTheAudits_AndItsWordsArePinned()
    {
        Assert.Contains(CompareDocumentsTool.ToolName, PlanTools.ReadOnly);
        Assert.Contains(CompareDocumentsTool.ToolName, ChatScreen.QuietTools);
        Assert.Contains(CompareDocumentsTool.ToolName, AuditTools.Always);
        Assert.Equal("compare_documents", CompareDocumentsTool.ToolName);
        Assert.Equal(
            "Compares two versions of a document under the working directory (PDF, Word or text, either kind against either) sentence by sentence and lists what was removed, added " +
            "or changed, with each change's page or heading. Formatting isn't compared. A long answer comes back in part, its header naming the from_char to ask for next.",
            _tool.Description);
        Assert.Equal(["old", "new", "from_char"], _tool.JsonSchema.GetProperty("properties").EnumerateObject().Select(p => p.Name));
        Assert.Equal("integer", _tool.JsonSchema.GetProperty("properties").GetProperty("from_char").GetProperty("type").GetString());
        Assert.Equal("Error: compare_documents reads files in the working directory; copy 'x' here with unc_fetch first", CompareText.OnShare("x", offered: true));
        Assert.Equal("Error: the comparison has 12,345 characters; from_char 20000 is past its end", CompareText.PastTheEnd(12_345, 20_000));
        Assert.Equal("(compared 6 of 10 pages of v1.pdf; what follows in v2.docx may be on its unread pages)", CompareText.ComparedPages(6, 10, "v1.pdf", "v2.docx"));
        Assert.Equal("v1.pdf and v2.docx: no differences in their text (formatting isn't compared)", CompareText.Same("v1.pdf", "v2.docx"));
        Assert.Equal("## 2 · p. 7", CompareText.HunkHeading(2, "p. 7", "p. 7"));
    }
}

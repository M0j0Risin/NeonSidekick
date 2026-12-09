using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;
using NeonSidekick.Files;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Pdf;
using NeonSidekick.Settings;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.Web;

namespace NeonSidekick.Tests;

/// <summary>
/// <c>read_pdf annotations: true</c> (2026-12-05, Item #22) and <c>tables: true</c> (Item #24): the pure parts (the marks' shape, the
/// browser's answers read, the table finder) and the tool over <see cref="FakeHeadlessBrowser"/> (caching, narrowing, a read stopped short,
/// a long list cut, the refusals, a page rebuilt around its table).
/// </summary>
public sealed class PdfReviewTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", "pdfreview-" + Guid.NewGuid().ToString("N"));
    private readonly string _root;
    private readonly AppSettingsData _settings = new();
    private readonly FakeHeadlessBrowser _browser = new();
    private readonly ReadPdfTool _tool;

    private static readonly byte[] PdfHead = Encoding.ASCII.GetBytes("%PDF-1.7\n% made for a test\n%%EOF\n");

    public PdfReviewTests()
    {
        _root = Path.Combine(_dir, "files");
        Directory.CreateDirectory(_root);
        var files = new WorkingDirectory(() => _root, new ManualTimeProvider());
        _tool = new ReadPdfTool(files, new PdfReading(_browser, () => _browser.Executable), () => _settings);
        File.WriteAllBytes(Path.Combine(_root, "a.pdf"), PdfHead);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private void Pages(int count, Func<int, string>? text = null)
    {
        _browser.PdfReadPages.Clear();
        for (int i = 1; i <= count; i++)
        {
            _browser.PdfReadPages.Add(new PdfPageRead(i, text?.Invoke(i) ?? "page " + i, null, 0, 0));
        }
    }

    private async Task<string> Read(params (string Name, object? Value)[] values)
    {
        var arguments = new AIFunctionArguments { ["path"] = "a.pdf" };
        foreach (var (name, value) in values)
        {
            arguments[name] = value;
        }

        return (string)(await _tool.InvokeAsync(arguments, CancellationToken.None))!;
    }

    // ── The marks ───────────────────────────────────────────────────────────

    [Fact]
    public void ToMarks_NamesTheKinds_NestsReplies_FoldsGroups_KeepsOrphans_CutsLongText()
    {
        var marks = PdfAnnotations.ToMarks(
        [
            new(3, "Highlight", "Ana", "Should this be 45?", "net 30 days", "12R"),
            new(3, "Text", "Bo", "Agreed, 45.", "", "13R", "12R", "R"),
            new(3, "Highlight", "Ana", "", "and here", "14R", "12R", "Group"),
            new(1, "Text", "", "Check the date.", "", "10R"),
            new(2, "Text", "Cy", "An orphan.", "", "20R", "99R", "R"),
            new(4, "Square", "Di", new string('c', BrowserPdfReader.MaxAnnotationChars + 1), ""),
            new(4, "Caret", "", "", ""),
        ]);

        Assert.Equal([1, 2, 3, 4, 4], marks.Select(m => m.Page));
        Assert.Equal(
            "- p. 1 · note: Check the date.\n- p. 2 · note · Cy: An orphan.\n- p. 3 · highlight · Ana: \"net 30 days … and here\" — Should this be 45?\n  - reply · Bo: Agreed, 45.\n" +
            "- p. 4 · shape · Di: " + new string('c', BrowserPdfReader.MaxAnnotationChars) + "…\n- p. 4 · insert",
            ReviewMarks.Format(marks.Select(m => m.Mark)));
    }

    [Fact]
    public void KindWords_ArePinned()
    {
        Assert.Equal(
            ["note", "text box", "highlight", "underline", "strikeout", "squiggly", "insert", "stamp", "drawing", "shape", "shape"],
            new[] { "Text", "FreeText", "Highlight", "Underline", "StrikeOut", "Squiggly", "Caret", "Stamp", "Ink", "Line", "Polygon" }.Select(PdfAnnotations.KindWord));
    }

    [Fact]
    public void ReadAnnotations_AndReadItems_TakeTheirShapes_SkippingOthers()
    {
        using var marks = JsonDocument.Parse("""{ "m": [ { "p": 2, "k": "Text", "a": " Ana  Ruiz ", "c": "Hi\nthere", "v": "", "i": "5R", "r": "", "t": "" }, { "k": "Text" }, 7 ] }""");
        var read = Assert.Single(BrowserPdfReader.ReadAnnotations(marks.RootElement));
        Assert.Equal(new PdfAnnotation(2, "Text", "Ana Ruiz", "Hi there", "", "5R", "", ""), read);
        using var other = JsonDocument.Parse("[1]");
        Assert.Empty(BrowserPdfReader.ReadAnnotations(other.RootElement));

        using var items = JsonDocument.Parse("""{ "i": [ ["Date", 50, 700.5, 20, 10, 0, 1], ["x"], ["Up", 1, 2, 3, 4, 1] ] }""");
        Assert.Equal([new PdfTextItem("Date", 50, 700.5, 20, 10, false, true), new PdfTextItem("Up", 1, 2, 3, 4, true, false)], BrowserPdfReader.ReadItems(items.RootElement)!);
        Assert.Null(BrowserPdfReader.ReadItems(other.RootElement));
    }

    // ── read_pdf annotations ────────────────────────────────────────────────

    private void Reviewed()
    {
        Pages(3);
        _browser.PdfAnnotations.Clear();
        _browser.PdfAnnotations.AddRange(
        [
            new(1, "Text", "Ana", "Check the date.", "", "10R"),
            new(3, "Highlight", "Ana", "Should this be 45?", "net 30 days", "12R"),
            new(3, "Text", "Bo", "Agreed, 45.", "", "13R", "12R", "R"),
        ]);
    }

    [Fact]
    public async Task Annotations_ListTheMarks_ByPage_AndAreHeld_ThePagesNarrowingThem()
    {
        Reviewed();
        Assert.Equal(
            "a.pdf: 2 comments and marks on 2 pages\n- p. 1 · note · Ana: Check the date.\n- p. 3 · highlight · Ana: \"net 30 days\" — Should this be 45?\n  - reply · Bo: Agreed, 45.",
            await Read(("annotations", true)));
        Assert.Equal(1, _browser.PdfReadOptionsSeen.Count(o => o.Annotations));
        Assert.Empty(_browser.PdfReadOptionsSeen[0].Pages!);   // no page's text read

        Assert.StartsWith("a.pdf: 1 comment or mark on 1 page\n- p. 3 · highlight", await Read(("annotations", true), ("pages", "3")), StringComparison.Ordinal);
        Assert.Equal(PdfText.NoAnnotations("a.pdf"), await Read(("annotations", true), ("pages", "2")));
        Assert.Equal(1, _browser.PdfReadOptionsSeen.Count(o => o.Annotations));   // held: the browser not asked again
    }

    [Fact]
    public async Task Annotations_AReadStoppedShort_SaysWhereToGoOn_AndIsNotHeld()
    {
        Reviewed();
        _browser.PdfAnnotationsThrough = 1;
        string answer = await Read(("annotations", true));
        Assert.Equal("a.pdf: 1 comment or mark on 1 page\n- p. 1 · note · Ana: Check the date.\n" + PdfText.AnnotationsStoppedAt(1, 1, 3, "2-3"), answer);

        _browser.PdfAnnotationsThrough = null;
        Assert.Contains("p. 3 · highlight", await Read(("annotations", true), ("pages", "2-3")), StringComparison.Ordinal);
        Assert.Equal(2, _browser.PdfReadOptionsSeen.Count(o => o.Annotations));
        Assert.Equal(2, _browser.PdfReadOptionsSeen.Last().AnnotationsFrom);
    }

    [Fact]
    public async Task Annotations_PastTheRoom_AreCutAtAPagesEnd_TheNextPagesNamed()
    {
        Pages(40);
        _browser.PdfAnnotations.Clear();
        for (int page = 1; page <= 40; page++)
        {
            _browser.PdfAnnotations.Add(new(page, "Text", "Ana", "first " + new string('a', 1_000), ""));
            _browser.PdfAnnotations.Add(new(page, "Text", "Ana", "second " + new string('b', 1_000), ""));
        }

        string answer = await Read(("annotations", true));
        var cut = Regex.Match(answer, @"\(listed through p\. (\d+); ask again with pages: ""(\d+)-40"" for the rest\)$");
        Assert.True(cut.Success, answer[^200..]);
        int through = int.Parse(cut.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(through + 1, int.Parse(cut.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Contains("- p. " + through + " · note · Ana: second", answer, StringComparison.Ordinal);   // the page whole
        Assert.True(answer.Length <= WorkingDirectory.MaxReadChars + 500);

        string rest = await Read(("annotations", true), ("pages", (through + 1) + "-40"));
        Assert.Contains("\n- p. " + (through + 1) + " · note · Ana: first", rest, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Annotations_AndTables_Refuse_WhatTheyDontCombineWith()
    {
        Reviewed();
        Assert.Equal(PdfText.AnnotationsWith, await Read(("annotations", true), ("find", "x")));
        Assert.Equal(PdfText.AnnotationsWith, await Read(("annotations", true), ("pictures", true)));
        Assert.Equal(PdfText.AnnotationsWith, await Read(("annotations", true), ("tables", true)));
        Assert.Equal(PdfText.AnnotationsWith, await Read(("annotations", true), ("pages", "1"), ("from_char", 5)));
        Assert.Equal(PdfText.FieldsAlone, await Read(("fields", true), ("annotations", true)));
        Assert.Equal(PdfText.FieldsAlone, await Read(("fields", true), ("tables", true)));
        Assert.Equal(PdfText.TablesWith, await Read(("tables", true), ("find", "x")));
        Assert.Equal(PdfText.TablesWith, await Read(("tables", true), ("pictures", true)));
        Assert.Equal(FileText.BadBoolean("annotations", "maybe"), await Read(("annotations", "maybe")));
        Assert.Equal(FileText.BadBoolean("tables", "maybe"), await Read(("tables", "maybe")));
    }

    // ── The table finder ────────────────────────────────────────────────────

    private static PdfTextItem I(string text, double x, double y, double? w = null) => new(text, x, y, w ?? text.Length * 5, 10);

    private static List<PdfTextItem> Statement(double top = 700) =>
    [
        I("Statement for November", 50, top + 40),
        I("Date", 50, top), I("Description", 150, top), I("Amount", 300, top),
        I("2026-11-02", 50, top - 14), I("Coffee", 150, top - 14), I("4.50", 310, top - 14),
        I("2026-11-03", 50, top - 28), I("Train", 150, top - 28), I("12.00", 305, top - 28),
        I("2026-11-04", 50, top - 42), I("Lunch", 150, top - 42), I("9.25", 310, top - 42),
        I("Thank you.", 50, top - 80),
    ];

    private const string StatementTable =
        "| Date | Description | Amount |\n| --- | --- | --- |\n| 2026-11-02 | Coffee | 4.50 |\n| 2026-11-03 | Train | 12.00 |\n| 2026-11-04 | Lunch | 9.25 |";

    [Fact]
    public void Tables_AGrid_ReadsAsMarkdown_TheHeaderFirst_TheFiguresByTheirRightEdges_ProseAroundInOrder()
    {
        var rebuilt = PdfTables.Rebuild(Statement());
        Assert.Equal(1, rebuilt.Tables);
        Assert.Equal(0, rebuilt.Unsure);
        Assert.Equal("Statement for November\n" + StatementTable + "\nThank you.", rebuilt.Text);
    }

    [Fact]
    public void Tables_AWrappedCell_JoinsTheCellAbove_AndAWordInPieces_IsOneCell()
    {
        var items = new List<PdfTextItem>
        {
            I("Item", 50, 700), I("Note", 150, 700), I("Cost", 300, 700),
            I("E", 50, 686, 5), I("gg", 55, 686, 10), I("s", 65, 686, 5), I(" ", 70, 686, 3), I("Coffee beans and", 150, 686), I("4.50", 310, 686),
            I("a croissant", 150, 678),
            I("Tea", 50, 664), I("Green", 150, 664), I("3.00", 310, 664),
            I("Milk", 50, 650), I("Whole", 150, 650), I("1.25", 310, 650),
        };

        Assert.Equal("| Item | Note | Cost |\n| --- | --- | --- |\n| Eggs | Coffee beans and a croissant | 4.50 |\n| Tea | Green | 3.00 |\n| Milk | Whole | 1.25 |", PdfTables.Rebuild(items).Text);
    }

    [Fact]
    public void Tables_TwoRows_ProseInColumns_AndRotatedText_AreNoTable_ASpanningCellIsUnsure()
    {
        Assert.Null(PdfTables.Rebuild([.. Statement().Where(i => i.Y >= 686 || i.Y < 600)]).Text);   // header and one row

        var prose = new List<PdfTextItem>();
        for (int r = 0; r < 6; r++)
        {
            prose.Add(I("The left column runs on with a long line of words " + r, 50, 700 - r * 12, 200));
            prose.Add(I("The right column runs on with a long line too " + r, 300, 700 - r * 12, 200));
        }

        Assert.Equal(new PdfTableRebuild(null, 0, 0), PdfTables.Rebuild(prose));
        Assert.Equal(0, PdfTables.Rebuild([.. Statement().Select(i => i with { Rotated = true })]).Tables);

        var spanning = Statement();
        spanning.Add(I("Total", 50, 644));
        spanning.Add(I("Subtotal for the whole month", 150, 644, 170));   // across Description and Amount
        var unsure = PdfTables.Rebuild(spanning);
        Assert.Equal(new PdfTableRebuild(null, 0, 1), unsure);
    }

    // ── read_pdf tables ─────────────────────────────────────────────────────

    [Fact]
    public async Task Tables_RebuildTheReadPages_SayingSo_APageWithoutItemsReadAsUsual()
    {
        Pages(3, i => "plain page " + i);
        _browser.PdfItems[2] = Statement();
        _browser.PdfItems[3] = [I("Just prose.", 50, 700)];

        string answer = await Read(("pages", "1-3"), ("tables", true));
        Assert.StartsWith(PdfText.HeaderNext("a.pdf", [1, 2, 3], 3, null) + "\n" + PdfText.TablesRebuilt + "\n", answer, StringComparison.Ordinal);
        Assert.Contains("plain page 1", answer, StringComparison.Ordinal);
        Assert.Contains(StatementTable, answer, StringComparison.Ordinal);
        Assert.Contains("plain page 3", answer, StringComparison.Ordinal);   // no table: the page's own text
        Assert.EndsWith("\n" + PdfText.TablesNotRead(1), answer, StringComparison.Ordinal);
        Assert.Equal([1, 2, 3], _browser.PdfReadOptionsSeen.Last().ItemPages!);

        string plain = await Read(("pages", "2"));
        Assert.DoesNotContain("| Date", plain, StringComparison.Ordinal);
        Assert.DoesNotContain(PdfText.TablesRebuilt, plain, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tables_ALongRebuiltPage_IsCut_ItsNoteKeepingTables_AndFromCharReadsOn()
    {
        Pages(1, _ => "short");
        var items = Statement(top: 30_000);
        for (int r = 0; r < 1_200; r++)
        {
            items.Add(I("A long line of prose number " + r.ToString("D4", System.Globalization.CultureInfo.InvariantCulture) + " goes here.", 50, 20_000 - r * 15));
        }

        _browser.PdfItems[1] = items;
        string first = await Read(("pages", "1"), ("tables", true));
        var note = Regex.Match(first, @"from_char (\d+) with tables: true\)$");
        Assert.True(note.Success, first[^300..]);
        Assert.Contains(StatementTable, first, StringComparison.Ordinal);

        string rest = await Read(("pages", "1"), ("tables", true), ("from_char", int.Parse(note.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Contains("number 1199 goes here.", rest, StringComparison.Ordinal);
        Assert.DoesNotContain("| Date", rest, StringComparison.Ordinal);
    }

    [Fact]
    public void Texts_ArePinned()
    {
        Assert.Equal("Error: annotations lists comments and marks and reads no page text; with it, only pages narrows the list", PdfText.AnnotationsWith);
        Assert.Equal("Error: tables reads page text with its tables; with it, only pages and from_char", PdfText.TablesWith);
        Assert.Equal("Error: fields lists the form's fields and reads no page; leave out pages, find, pictures, annotations and tables with it", PdfText.FieldsAlone);
        Assert.Equal("a.pdf: 14 comments and marks on 5 pages", PdfText.AnnotationsHeader("a.pdf", 14, 5));
        Assert.Equal("a.pdf: no comments or marks on these pages", PdfText.NoAnnotations("a.pdf"));
        Assert.Equal("(listed through p. 13; ask again with pages: \"14-\" for the rest)", PdfText.AnnotationsCut(13, "14-"));
        Assert.Equal("(read the marks on pages 1–1,400 of 2,000; ask again with pages: \"1401-2000\" for the rest)", PdfText.AnnotationsStoppedAt(1, 1_400, 2_000, "1401-2000"));
        Assert.Equal("(the first 2,000 comments and marks; ask again with pages: \"12-\" for the rest)", PdfText.AnnotationsCapped(2_000, "12-"));
        Assert.Equal("tables rebuilt from text positions: check figures against the page", PdfText.TablesRebuilt);
        Assert.Equal("p. 4 has a table-like block left as text; pages \"4\" with pictures: true shows the page to a model that reads pictures", PdfText.TableUnsure(4));
        Assert.Equal("p. 4's layout couldn't be read; its text is as usual", PdfText.TablesNotRead(4));
        Assert.Equal(2_000, BrowserPdfReader.MaxAnnotations);
        Assert.Equal("(p. 7 holds more than 2,000 comments and marks; only its first 2,000 can be listed)", PdfText.AnnotationsPageCapped(7, 2_000));
        Assert.Equal("(p. 7 holds 400 comments and marks; the first 96 are listed)", PdfText.AnnotationsPageCut(7, 96, 400));
        Assert.Equal("(1 reply)", PdfText.RepliesCount(1));
        Assert.Equal("(3 replies)", PdfText.RepliesCount(3));
    }

    // ── Review fixes (2026-12-06) ───────────────────────────────────────────

    [Fact]
    public void ToMarks_ACycle_ASelfGroup_AndAReplyToAFoldedMember_AreEachListedOnce()
    {
        // Review #22: mutual replies, a mark grouped with itself and a reply to a folded member were dropped and never counted.
        var marks = PdfAnnotations.ToMarks(
        [
            new(1, "Text", "A", "One.", "", "1R", "2R", "R"),
            new(1, "Text", "B", "Two.", "", "2R", "1R", "R"),
            new(2, "Highlight", "C", "Self.", "x", "3R", "3R", "Group"),
            new(3, "Highlight", "D", "Lead.", "first", "4R"),
            new(3, "Highlight", "D", "", "second", "5R", "4R", "Group"),
            new(3, "Text", "E", "To the member.", "", "6R", "5R", "R"),
        ]);

        string text = ReviewMarks.Format(marks.Select(m => m.Mark));
        Assert.Single(Regex.Matches(text, "One\\."));
        Assert.Single(Regex.Matches(text, "Two\\."));
        Assert.Contains("- p. 2 · highlight · C: \"x\" — Self.", text, StringComparison.Ordinal);
        Assert.Contains("- p. 3 · highlight · D: \"first … second\" — Lead.", text, StringComparison.Ordinal);
        Assert.Contains("- p. 3 · note · E: To the member.", text, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(text, "second"));
    }

    /// <summary>#115: a member grouped to a member is folded into the group too, its text in it, never left listed as a stray mark.</summary>
    [Fact]
    public void ToMarks_AGroupOfAGroup_IsFoldedWhole()
    {
        var marks = PdfAnnotations.ToMarks(
        [
            new(1, "Highlight", "D", "Lead.", "first", "4R"),
            new(1, "Highlight", "D", "", "second", "5R", "4R", "Group"),
            new(1, "Highlight", "D", "", "third", "7R", "5R", "Group"),
            new(1, "Highlight", "D", "", "loop", "8R", "9R", "Group"),
            new(1, "Highlight", "D", "", "back", "9R", "8R", "Group"),
        ]);

        string text = ReviewMarks.Format(marks.Select(m => m.Mark));
        Assert.Contains("- p. 1 · highlight · D: \"first … second … third\" — Lead.", text, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(text, "third"));
        Assert.Single(Regex.Matches(text, "loop"));   // a group in a cycle is still listed, once
    }

    /// <summary>#90: a reply on a page asked, under a parent on a page not asked, is listed as a mark of its own.</summary>
    [Fact]
    public async Task Annotations_AReplyOnAPageAsked_UnderAParentNotAsked_IsListed()
    {
        Pages(3);
        _browser.PdfAnnotations.Clear();
        _browser.PdfAnnotations.AddRange(
        [
            new(1, "Highlight", "Ana", "Should this be 45?", "net 30 days", "12R"),
            new(2, "Text", "Bo", "Agreed, 45.", "", "13R", "12R", "R"),
        ]);

        Assert.Equal("a.pdf: 1 comment or mark on 1 page\n- p. 2 · note · Bo: Agreed, 45.", await Read(("annotations", true), ("pages", "2")));
    }

    /// <summary>#126: no batch from the first page asked came back: an error, never "no comments" over a backwards range.</summary>
    [Fact]
    public async Task Annotations_NoBatchFromTheFirstPageAsked_IsAnError()
    {
        Reviewed();
        _browser.PdfAnnotationsThrough = 2;

        string answer = await Read(("annotations", true), ("pages", "3"));

        Assert.Equal(PdfText.ReadFailed("a.pdf", PdfText.AnnotationsUnread), answer);
        Assert.DoesNotContain("3–2", answer, StringComparison.Ordinal);
    }

    /// <summary>#134: from_char with an open range is refused at once (it once walked two billion pages), a single page still reads.</summary>
    [Fact]
    public async Task FromChar_AnOpenRange_IsRefusedAtOnce()
    {
        Pages(3, n => new string('x', 50) + n);
        var watch = System.Diagnostics.Stopwatch.StartNew();

        Assert.Equal(PdfText.FromCharNeedsOnePage, await Read(("pages", "1-"), ("from_char", 10)));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), watch.Elapsed.ToString());
        Assert.Equal(PdfText.FromCharNeedsOnePage, await Read(("pages", "1-2"), ("from_char", 10)));
        Assert.Equal(PdfText.FromCharNeedsOnePage, await Read(("from_char", 10)));
        Assert.NotEqual(PdfText.FromCharNeedsOnePage, await Read(("pages", "2,2"), ("from_char", 10)));
        Assert.NotEqual(PdfText.FromCharNeedsOnePage, await Read(("pages", "2-2"), ("from_char", 10)));
    }

    /// <summary>#88: a number that is null (or text) skips its item instead of failing the read.</summary>
    [Fact]
    public void ReadItems_ANullNumber_SkipsTheItem()
    {
        using var items = JsonDocument.Parse("""{ "i": [ ["A", null, 2, 3, 4], ["B", 1, "2", 3, 4], ["C", 1, 2, 3, 4, null, "x"] ] }""");

        Assert.Equal([new PdfTextItem("C", 1, 2, 3, 4, false, false)], BrowserPdfReader.ReadItems(items.RootElement)!);
    }

    /// <summary>
    /// #35: an unsure block is tried again from its next row, so a table under a caption that spans its columns is still found; the block then
    /// isn't counted unsure (2026-12-08, review #32: its table was its answer), and a block with no table under it still is.
    /// </summary>
    [Fact]
    public void Tables_UnderAMisalignedCaption_AreStillFound()
    {
        var items = Statement();
        items.Add(I("Account summary", 50, 714, 150));   // across Date and Description
        items.Add(I("p. 1", 250, 714, 20));

        var rebuilt = PdfTables.Rebuild(items);

        Assert.Equal((1, 0), (rebuilt.Tables, rebuilt.Unsure));
        Assert.Contains(StatementTable, rebuilt.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void ToMarks_CutsALongAuthor()
    {
        // Review #55: the author was kept whole.
        var mark = Assert.Single(PdfAnnotations.ToMarks([new(1, "Text", new string('a', 5_000), "Hi.", "")])).Mark;
        Assert.Equal(new string('a', BrowserPdfReader.MaxAuthorChars) + "…", mark.Author);
        Assert.Contains("a: cut((a.titleObj && a.titleObj.str) || a.title || '', " + (BrowserPdfReader.MaxAuthorChars + 1) + ")", BrowserPdfReader.AnnotationsExpression(1, 2, 10), StringComparison.Ordinal);
    }

    /// <summary>A reply chain 2,000 deep returns (2026-12-07, review #52): nested to the cap, the rest listed flat at that level, each once.</summary>
    [Fact]
    public void ToMarks_ADeepReplyChain_IsCappedInDepth_AndListsEveryReply()
    {
        var chain = new List<PdfAnnotation> { new(1, "Text", "A", "Top.", "", "1R") };
        for (int i = 2; i <= 2_000; i++)
        {
            chain.Add(new(1, "Text", "A", "Reply " + i + ".", "", i + "R", (i - 1) + "R", "R"));
        }

        var top = Assert.Single(PdfAnnotations.ToMarks(chain)).Mark;
        int depth = 0;
        int count = 1;
        var at = top;
        while (at.Replies is { Count: > 0 } kids)
        {
            depth++;
            count += kids.Count == 1 ? 1 : kids.Count;
            if (kids.Count > 1)
            {
                Assert.All(kids, k => Assert.Empty(k.Replies ?? []));
                break;
            }

            at = kids[0];
        }

        Assert.Equal(Office.WordReader.MaxReplyDepth + 1, depth);
        Assert.Equal(2_000, count);
    }

    private void Many(int pages, Func<int, int> perPage)
    {
        Pages(pages);
        _browser.PdfAnnotations.Clear();
        for (int page = 1; page <= pages; page++)
        {
            for (int i = 0; i < perPage(page); i++)
            {
                _browser.PdfAnnotations.Add(new(page, "Caret", "", "", ""));
            }
        }
    }

    [Fact]
    public async Task Annotations_AtTheCap_EndingMidDocument_TheNextCallListsTheRest_NothingHeldAsWhole()
    {
        // Review #44: the capped read said it went through every page and was held whole, so the rest read as no marks.
        Many(25, _ => 100);
        string first = await Read(("annotations", true));
        Assert.DoesNotContain("- p. 20 ·", first, StringComparison.Ordinal);
        var next = Regex.Match(first, @"pages: ""(\d+)-25"" for the rest\)$");
        Assert.True(next.Success, first[^200..]);
        Assert.True(int.Parse(next.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) <= 20);

        string rest = await Read(("annotations", true), ("pages", "20-25"));
        Assert.Contains("- p. 20 · insert", rest, StringComparison.Ordinal);
        Assert.Contains("- p. 25 · insert", rest, StringComparison.Ordinal);
        Assert.Equal(20, _browser.PdfReadOptionsSeen.Last(o => o.Annotations).AnnotationsFrom);   // not held as whole: read again from p. 20

        // A narrow range wholly before the cap has no tail (review #65).
        Assert.DoesNotContain("ask again", await Read(("annotations", true), ("pages", "1-3")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Annotations_OnePageHoldingTheCap_SaysSo_AndPointsPastIt()
    {
        Many(3, page => page == 1 ? 2_500 : 1);
        string answer = await Read(("annotations", true));

        Assert.Single(Regex.Matches(answer, Regex.Escape(PdfText.AnnotationsPageCapped(1, BrowserPdfReader.MaxAnnotations))));
        Assert.Matches(@"pages: ""2-3"" for the rest\)$", answer);
        Assert.True(answer.Length <= WorkingDirectory.MaxReadChars, answer.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Annotations_OnePagePastTheRoom_IsListedCompactly_TheCountSaid()
    {
        // Review #14: the first mark went in whole whatever its size, and the rest of the page was dropped unsaid.
        Pages(2);
        _browser.PdfAnnotations.Clear();
        for (int i = 0; i < 400; i++)
        {
            _browser.PdfAnnotations.Add(new(1, "Text", "Ana", i + " " + new string('c', 3_000), "", i + "R"));
            for (int r = 0; r < 3; r++)
            {
                _browser.PdfAnnotations.Add(new(1, "Text", "Bo", "reply " + r, "", i + "R" + r, i + "R", "R"));
            }
        }

        _browser.PdfAnnotations.Add(new(2, "Text", "Cy", "On two.", ""));
        string answer = await Read(("annotations", true));

        Assert.True(answer.Length <= WorkingDirectory.MaxReadChars, answer.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Contains(PdfText.RepliesCount(3), answer, StringComparison.Ordinal);
        Assert.DoesNotContain("  - reply", answer, StringComparison.Ordinal);
        Assert.Matches(@"\(p\. 1 holds 400 comments and marks; the first \d+ are listed\)\n\(listed through p\. 1; ask again with pages: ""2"" for the rest\)$", answer);
    }

    [Fact]
    public void Tables_TwoColumnsOfProse_BesideATable_KeepEachColumnInOrder()
    {
        // Review #18: rows were read left to right across the columns once a page held a table.
        var items = new List<PdfTextItem>();
        for (int r = 0; r < 4; r++)
        {
            items.Add(new PdfTextItem("Left line " + r, 50, 760 - r * 12, 200, 10, LineEnd: true));
        }

        for (int r = 0; r < 4; r++)
        {
            items.Add(new PdfTextItem("Right line " + r, 300, 760 - r * 12, 200, 10, LineEnd: true));
        }

        items.AddRange(Statement(600));
        var rebuilt = PdfTables.Rebuild(items);

        Assert.Equal(1, rebuilt.Tables);
        Assert.StartsWith("Left line 0\nLeft line 1\nLeft line 2\nLeft line 3\nRight line 0\nRight line 1\nRight line 2\nRight line 3\n", rebuilt.Text, StringComparison.Ordinal);
        Assert.Contains(StatementTable, rebuilt.Text, StringComparison.Ordinal);
    }
}

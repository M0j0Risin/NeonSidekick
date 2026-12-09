using NeonSidekick.Files;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Office;
using static NeonSidekick.Tests.Fakes.TestOffice;

namespace NeonSidekick.Tests;

/// <summary>
/// What <c>read_office</c> leaves out unless asked (2026-12-05, Item #23, feature idea #37): Word's headers and footers, its comments placed
/// with what they cover and their replies, its tracked changes read as changes; a sheet's notes and threaded comments; a slide's legacy and
/// modern comments. Without the arguments every read is as before.
/// </summary>
public sealed class OfficeExtrasTests
{
    private const string W14 = "http://schemas.microsoft.com/office/word/2010/wordml";
    private const string W15 = "http://schemas.microsoft.com/office/word/2012/wordml";
    private const string CommentsExtendedRel = "http://schemas.microsoft.com/office/2011/relationships/commentsExtended";

    private static string Read(byte[] file, string name, OfficeRequest request)
    {
        using var stream = new MemoryStream(file, writable: false);
        return OfficeReader.Read(stream, name, OfficeFile.Kind(name)!.Value, request, OfficeLimits.Default, CancellationToken.None);
    }

    // ── Word ────────────────────────────────────────────────────────────────

    private static byte[] ReviewedDocx()
    {
        var d = Transitional;
        string body =
            P("Terms", "Heading1") +
            "<w:p><w:r><w:t xml:space=\"preserve\">Pay </w:t></w:r><w:commentRangeStart w:id=\"0\"/><w:r><w:t>within 30 days</w:t></w:r><w:commentRangeEnd w:id=\"0\"/>" +
            "<w:r><w:commentReference w:id=\"0\"/></w:r><w:r><w:t>.</w:t></w:r></w:p>" +
            "<w:sectPr><w:headerReference w:type=\"default\" r:id=\"rIdH1\"/><w:headerReference w:type=\"first\" r:id=\"rIdH2\"/><w:footerReference w:type=\"first\" r:id=\"rIdF1\"/></w:sectPr>";
        return Docx(body,
            parts:
            [
                ("word/header1.xml", $"<w:hdr xmlns:w=\"{d.W}\"><w:p><w:r><w:t>CONFIDENTIAL</w:t></w:r></w:p></w:hdr>"),
                ("word/header2.xml", $"<w:hdr xmlns:w=\"{d.W}\"><w:p><w:r><w:t>CONFIDENTIAL</w:t></w:r></w:p></w:hdr>"),
                ("word/header3.xml", $"<w:hdr xmlns:w=\"{d.W}\"><w:p><w:r><w:t>STRAY HEADER</w:t></w:r></w:p></w:hdr>"),
                ("word/footer1.xml", $"<w:ftr xmlns:w=\"{d.W}\"><w:p><w:r><w:t>Page one</w:t></w:r></w:p></w:ftr>"),
                ("word/comments.xml", $"<w:comments xmlns:w=\"{d.W}\" xmlns:w14=\"{W14}\">" +
                    "<w:comment w:id=\"0\" w:author=\"Ana Ruiz\"><w:p w14:paraId=\"0000000A\"><w:r><w:t>Too short?</w:t></w:r></w:p></w:comment>" +
                    "<w:comment w:id=\"1\" w:author=\"Bo Chen\"><w:p w14:paraId=\"0000000B\"><w:r><w:t>Agreed.</w:t></w:r></w:p></w:comment></w:comments>"),
                ("word/commentsExtended.xml", $"<w15:commentsEx xmlns:w15=\"{W15}\"><w15:commentEx w15:paraId=\"0000000A\"/><w15:commentEx w15:paraId=\"0000000B\" w15:paraIdParent=\"0000000A\"/></w15:commentsEx>"),
            ],
            rels:
            [
                ("rIdH1", "header", "header1.xml"), ("rIdH2", "header", "header2.xml"), ("rIdH3", "header", "header3.xml"), ("rIdF1", "footer", "footer1.xml"),
                ("rIdC", "comments", "comments.xml"), ("rIdX", CommentsExtendedRel, "commentsExtended.xml"),
            ]);
    }

    [Fact]
    public void Word_Extras_HeadersAndFooters_OnceEach_AndTheCommentsPlaced_WithTheirReplies()
    {
        string answer = Read(ReviewedDocx(), "doc.docx", new OfficeRequest(Extras: true));

        Assert.Contains("Pay within 30 days.", answer, StringComparison.Ordinal);
        Assert.Contains(OfficeText.HeadersFootersHeading + "\n- header, first-page header: CONFIDENTIAL\n- first-page footer: Page one", answer, StringComparison.Ordinal);
        Assert.DoesNotContain("STRAY HEADER", answer, StringComparison.Ordinal);   // a part no section names
        Assert.Contains(OfficeText.CommentsHeading + "\n- under \"Terms\" · comment · Ana Ruiz: \"within 30 days\" — Too short?\n  - reply · Bo Chen: Agreed.", answer, StringComparison.Ordinal);
    }

    /// <summary>A document whose one comment, by Ana Ruiz with <paramref name="comment"/>'s runs, covers <paramref name="covered"/> (body runs).</summary>
    private static byte[] CommentedDocx(string covered, string comment)
    {
        var d = Transitional;
        string body = "<w:p><w:r><w:t xml:space=\"preserve\">Pay </w:t></w:r><w:commentRangeStart w:id=\"0\"/>" + covered + "<w:commentRangeEnd w:id=\"0\"/>" +
            "<w:r><w:commentReference w:id=\"0\"/></w:r></w:p>";
        return Docx(body,
            parts: [("word/comments.xml", $"<w:comments xmlns:w=\"{d.W}\"><w:comment w:id=\"0\" w:author=\"Ana Ruiz\"><w:p>{comment}</w:p></w:comment></w:comments>")],
            rels: [("rIdC", "comments", "comments.xml")]);
    }

    /// <summary>#65: with changes: true, a range's covered text is the document as it stands, never its deleted words.</summary>
    [Fact]
    public void Word_CoveredText_LeavesTheDeletedWordsOut()
    {
        var file = CommentedDocx("<w:r><w:t xml:space=\"preserve\">within </w:t></w:r><w:del w:id=\"5\" w:author=\"Bo\"><w:r><w:delText>30</w:delText></w:r></w:del>" +
            "<w:ins w:id=\"6\" w:author=\"Bo\"><w:r><w:t>45</w:t></w:r></w:ins><w:r><w:t xml:space=\"preserve\"> days</w:t></w:r>", "<w:r><w:t>Ok?</w:t></w:r>");

        string answer = Read(file, "doc.docx", new OfficeRequest(Extras: true, Changes: true));

        Assert.Contains("· comment · Ana Ruiz: \"within 45 days\" — Ok?", answer, StringComparison.Ordinal);
    }

    /// <summary>#79: a line break or tab in a comment or what it covers is a space, so each mark stays one line.</summary>
    [Fact]
    public void Word_ABreakOrTab_InACommentOrItsRange_IsASpace()
    {
        var file = CommentedDocx("<w:r><w:t>within</w:t><w:br/><w:t>30</w:t><w:tab/><w:t>days</w:t></w:r>", "<w:r><w:t>Too</w:t><w:br/><w:t>short?</w:t><w:cr/><w:t>Really.</w:t></w:r>");

        string answer = Read(file, "doc.docx", new OfficeRequest(Extras: true));
        Assert.Contains("· comment · Ana Ruiz: \"within 30 days\" — Too short? Really.", answer, StringComparison.Ordinal);

        Assert.Contains("\n- Ana Ruiz: Too short? Really.", Read(file, "doc.docx", new OfficeRequest()), StringComparison.Ordinal);
    }

    /// <summary>#81: covered text cut at its cap never splits a surrogate pair.</summary>
    [Fact]
    public void Word_CoveredTextAtItsCap_NeverSplitsAnEmoji()
    {
        string run = new string('a', WordReader.MaxCoveredChars - 1) + "😀 tail";
        var file = CommentedDocx("<w:r><w:t xml:space=\"preserve\">" + run + "</w:t></w:r>", "<w:r><w:t>Long.</w:t></w:r>");

        string answer = Read(file, "doc.docx", new OfficeRequest(Extras: true));

        Assert.DoesNotContain("\ud83d\"", answer, StringComparison.Ordinal);
        Assert.DoesNotContain("\ud83d…", answer, StringComparison.Ordinal);
        Assert.Contains(new string('a', 20), answer, StringComparison.Ordinal);
        Assert.False(answer.Where((c, i) => char.IsHighSurrogate(c) && (i + 1 >= answer.Length || !char.IsLowSurrogate(answer[i + 1]))).Any(), "a lone high surrogate");
    }

    [Fact]
    public void Word_WithoutExtras_ReadsAsBefore()
    {
        string answer = Read(ReviewedDocx(), "doc.docx", new OfficeRequest());

        Assert.Contains("Pay within 30 days.", answer, StringComparison.Ordinal);
        Assert.DoesNotContain("CONFIDENTIAL", answer, StringComparison.Ordinal);
        Assert.DoesNotContain(OfficeText.HeadersFootersHeading, answer, StringComparison.Ordinal);
        Assert.Contains(OfficeText.CommentsHeading + "\n- Ana Ruiz: Too short?\n- Bo Chen: Agreed.", answer, StringComparison.Ordinal);
    }

    private static byte[] TrackedDocx() => Docx(
        P("Terms", "Heading1") +
        "<w:p><w:r><w:t xml:space=\"preserve\">Due in </w:t></w:r><w:del w:id=\"1\" w:author=\"Ana Ruiz\"><w:r><w:delText>30</w:delText></w:r></w:del>" +
        "<w:ins w:id=\"2\" w:author=\"Bo Chen\"><w:r><w:t>45</w:t></w:r></w:ins><w:r><w:t xml:space=\"preserve\"> days.</w:t></w:r></w:p>" +
        "<w:p><w:moveFrom w:id=\"3\" w:author=\"Ana Ruiz\"><w:r><w:t>Moved line.</w:t></w:r></w:moveFrom></w:p>" +
        "<w:p><w:moveTo w:id=\"4\" w:author=\"Ana Ruiz\"><w:r><w:t>Moved line.</w:t></w:r></w:moveTo></w:p>");

    [Fact]
    public void Word_Changes_MarksThemInline_AndListsThemByAuthor()
    {
        string answer = Read(TrackedDocx(), "doc.docx", new OfficeRequest(Changes: true));

        Assert.Contains("Due in {--30--}{++45++} days.", answer, StringComparison.Ordinal);
        Assert.Contains("{--Moved line.--}", answer, StringComparison.Ordinal);
        Assert.Contains("{++Moved line.++}", answer, StringComparison.Ordinal);
        Assert.Contains(OfficeText.TrackedChangesHeading, answer, StringComparison.Ordinal);
        Assert.Contains(OfficeText.ChangeCounts("Ana Ruiz", 1, 2), answer, StringComparison.Ordinal);
        Assert.Contains(OfficeText.ChangeCounts("Bo Chen", 1, 0), answer, StringComparison.Ordinal);
        Assert.Contains(OfficeText.ChangeLine(OfficeText.Under("Terms"), "Ana Ruiz", inserted: false, "30"), answer, StringComparison.Ordinal);
        Assert.Contains(OfficeText.ChangeLine(OfficeText.Under("Terms"), "Bo Chen", inserted: true, "45"), answer, StringComparison.Ordinal);
    }

    [Fact]
    public void Word_WithoutChanges_ReadsThemAccepted_AndWithNone_SaysSo()
    {
        string answer = Read(TrackedDocx(), "doc.docx", new OfficeRequest());
        Assert.Contains("Due in 45 days.", answer, StringComparison.Ordinal);
        Assert.DoesNotContain("{++", answer, StringComparison.Ordinal);
        Assert.DoesNotContain(OfficeText.TrackedChangesHeading, answer, StringComparison.Ordinal);

        string none = Read(Docx(P("Plain.")), "doc.docx", new OfficeRequest(Changes: true));
        Assert.Contains(OfficeText.NoTrackedChanges, none, StringComparison.Ordinal);
    }

    /// <summary>A document with comments <c>0..count-1</c>, each one's parent the comment <paramref name="parentOf"/> names (null = a top).</summary>
    private static byte[] ThreadedDocx(int count, Func<int, int?> parentOf, string body = "")
    {
        var d = Transitional;
        var comments = new System.Text.StringBuilder($"<w:comments xmlns:w=\"{d.W}\" xmlns:w14=\"{W14}\">");
        var extended = new System.Text.StringBuilder($"<w15:commentsEx xmlns:w15=\"{W15}\">");
        for (int i = 0; i < count; i++)
        {
            comments.Append($"<w:comment w:id=\"{i}\" w:author=\"A{i}\"><w:p w14:paraId=\"{i + 1:X8}\"><w:r><w:t>Text {i}</w:t></w:r></w:p></w:comment>");
            extended.Append(parentOf(i) is { } parent
                ? $"<w15:commentEx w15:paraId=\"{i + 1:X8}\" w15:paraIdParent=\"{parent + 1:X8}\"/>"
                : $"<w15:commentEx w15:paraId=\"{i + 1:X8}\"/>");
        }

        return Docx(body.Length > 0 ? body : P("Body."),
            parts: [("word/comments.xml", comments + "</w:comments>"), ("word/commentsExtended.xml", extended + "</w15:commentsEx>")],
            rels: [("rIdC", "comments", "comments.xml"), ("rIdX", CommentsExtendedRel, "commentsExtended.xml")]);
    }

    [Fact]
    public void Word_AReplyChainThousandsDeep_Reads_TheDepthCapped()
    {
        // Review #22: one recursion per reply level overflowed the stack.
        string deep = Read(ThreadedDocx(5_000, i => i == 0 ? null : i - 1), "doc.docx", new OfficeRequest(Extras: true));
        Assert.Contains("- at the start · comment · A0: Text 0\n  - reply · A1: Text 1", deep, StringComparison.Ordinal);

        // Past MaxReplyDepth the rest of the chain is listed at that level.
        int count = WordReader.MaxReplyDepth + 20;
        string answer = Read(ThreadedDocx(count, i => i == 0 ? null : i - 1), "doc.docx", new OfficeRequest(Extras: true));
        Assert.Contains("\n" + new string(' ', (WordReader.MaxReplyDepth + 1) * 2) + $"- reply · A{count - 1}: Text {count - 1}", answer, StringComparison.Ordinal);
        Assert.DoesNotContain(new string(' ', (WordReader.MaxReplyDepth + 2) * 2) + "- reply", answer, StringComparison.Ordinal);
    }

    [Fact]
    public void Word_ACycleOfReplies_ListsBoth()
    {
        // Review #22: comments answering each other had no top and were dropped.
        string answer = Read(ThreadedDocx(3, i => i switch { 1 => 2, 2 => 1, _ => null }), "doc.docx", new OfficeRequest(Extras: true));

        Assert.Contains("- at the start · comment · A0: Text 0", answer, StringComparison.Ordinal);
        Assert.Contains("- at the start · comment · A1: Text 1\n  - reply · A2: Text 2", answer, StringComparison.Ordinal);
    }

    [Fact]
    public void Word_ManyUnclosedRanges_ReadInBoundedTime_ACommentPastTheCapStillListed()
    {
        // Review #26: every run of text walked every open range, and nothing bounded how many stayed open.
        var body = new System.Text.StringBuilder("<w:p>");
        for (int i = 0; i < 50_000; i++)
        {
            body.Append($"<w:commentRangeStart w:id=\"{i}\"/>");
        }

        for (int i = 0; i < 3_000; i++)
        {
            body.Append("<w:r><w:t xml:space=\"preserve\">w </w:t></w:r>");
        }

        body.Append("</w:p>");
        var d = Transitional;
        string comments = $"<w:comments xmlns:w=\"{d.W}\"><w:comment w:id=\"0\" w:author=\"Early\"><w:p><w:r><w:t>First.</w:t></w:r></w:p></w:comment>" +
            "<w:comment w:id=\"49999\" w:author=\"Late\"><w:p><w:r><w:t>Past the cap.</w:t></w:r></w:p></w:comment></w:comments>";
        var watch = System.Diagnostics.Stopwatch.StartNew();

        string answer = Read(Docx(body.ToString(), parts: [("word/comments.xml", comments)], rels: [("rIdC", "comments", "comments.xml")]), "doc.docx", new OfficeRequest(Extras: true));

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30), watch.Elapsed.ToString());
        Assert.Contains("- at the start · comment · Early: First.", answer, StringComparison.Ordinal);
        Assert.Contains("- at the start · comment · Late: Past the cap.", answer, StringComparison.Ordinal);
    }

    /// <summary>Review #38 (2026-12-08): hidden text inside a change closes before the change's mark, never around it.</summary>
    [Fact]
    public void Word_HiddenTextInAChange_ClosesBeforeTheChangesMark()
    {
        string body = "<w:p><w:r><w:t xml:space=\"preserve\">Pay </w:t></w:r><w:ins w:id=\"1\" w:author=\"Ana Ruiz\"><w:r><w:rPr><w:vanish/></w:rPr><w:t>soon</w:t></w:r></w:ins>" +
            "<w:r><w:t xml:space=\"preserve\"> now.</w:t></w:r></w:p>";
        string answer = Read(Docx(body), "doc.docx", new OfficeRequest(Changes: true));

        Assert.Contains(OfficeText.InsertOpen + OfficeText.HiddenOpen + "soon" + OfficeText.HiddenClose + OfficeText.InsertClose, answer, StringComparison.Ordinal);
    }

    [Fact]
    public void Word_AWholeBlockChange_MarksInsideTheHeadingsHashes_AndATableWhole()
    {
        // Review #27: "{++# Title++}" was no heading, and a table in the block was neither marked nor counted.
        string table = "<w:tbl><w:tr><w:tc><w:p><w:r><w:t>Item</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>Cost</w:t></w:r></w:p></w:tc></w:tr>" +
            "<w:tr><w:tc><w:p><w:r><w:t>Paper</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>4</w:t></w:r></w:p></w:tc></w:tr></w:tbl>";
        string answer = Read(Docx("<w:ins w:id=\"1\" w:author=\"Ana Ruiz\">" + P("New part", "Heading1") + table + "</w:ins>"), "doc.docx", new OfficeRequest(Changes: true));

        Assert.Contains("# {++New part++}", answer, StringComparison.Ordinal);
        Assert.Contains("{++\n\n| Item | Cost |", answer, StringComparison.Ordinal);
        Assert.Contains("| Paper | 4 |\n\n++}", answer, StringComparison.Ordinal);
        Assert.Contains(OfficeText.ChangeCounts("Ana Ruiz", 2, 0), answer, StringComparison.Ordinal);
        Assert.Contains(OfficeText.ChangeLine(OfficeText.Under("New part"), "Ana Ruiz", true, "New part"), answer, StringComparison.Ordinal);
        Assert.Contains(OfficeText.ChangeLine(OfficeText.Under("New part"), "Ana Ruiz", true, "", table: true), answer, StringComparison.Ordinal);
        Assert.Equal("- under \"X\" · Ana Ruiz: deleted a table", OfficeText.ChangeLine(OfficeText.Under("X"), "Ana Ruiz", false, "", table: true));
    }

    [Fact]
    public void Word_AChangeInAHeading_IsListedUnderIt_ItsNameWithoutMarks()
    {
        // Review #28: the heading was known only after its changes were filed under the one before.
        string body = P("Intro", "Heading1") +
            "<w:p><w:pPr><w:pStyle w:val=\"Heading1\"/></w:pPr><w:r><w:t xml:space=\"preserve\">Payment </w:t></w:r>" +
            "<w:del w:id=\"1\" w:author=\"Ana Ruiz\"><w:r><w:delText>rules</w:delText></w:r></w:del><w:ins w:id=\"2\" w:author=\"Ana Ruiz\"><w:r><w:t>terms</w:t></w:r></w:ins></w:p>" +
            "<w:p><w:ins w:id=\"3\" w:author=\"Ana Ruiz\"><w:r><w:t>Later words.</w:t></w:r></w:ins></w:p>";
        string answer = Read(Docx(body), "doc.docx", new OfficeRequest(Changes: true));

        Assert.Contains(OfficeText.ChangeLine(OfficeText.Under("Payment terms"), "Ana Ruiz", true, "terms"), answer, StringComparison.Ordinal);
        Assert.Contains(OfficeText.ChangeLine(OfficeText.Under("Payment terms"), "Ana Ruiz", false, "rules"), answer, StringComparison.Ordinal);
        Assert.Contains(OfficeText.ChangeLine(OfficeText.Under("Payment terms"), "Ana Ruiz", true, "Later words."), answer, StringComparison.Ordinal);
        Assert.DoesNotContain("under \"Intro\"", answer, StringComparison.Ordinal);
    }

    [Fact]
    public void Word_AHeadingDeletedWhole_LeavesTheChangesAfterIt_UnderTheHeadingBefore()
    {
        // Review #47: the deleted heading read as an empty name, and the changes after it were filed under "".
        string body = P("Intro", "Heading1") +
            "<w:p><w:pPr><w:pStyle w:val=\"Heading1\"/></w:pPr><w:del w:id=\"1\" w:author=\"Ana Ruiz\"><w:r><w:delText>Old heading</w:delText></w:r></w:del></w:p>" +
            "<w:p><w:ins w:id=\"2\" w:author=\"Ana Ruiz\"><w:r><w:t>Later words.</w:t></w:r></w:ins></w:p>";
        string answer = Read(Docx(body), "doc.docx", new OfficeRequest(Changes: true));

        Assert.Contains(OfficeText.ChangeLine(OfficeText.Under("Intro"), "Ana Ruiz", true, "Later words."), answer, StringComparison.Ordinal);
        Assert.DoesNotContain("under \"\"", answer, StringComparison.Ordinal);
    }

    [Fact]
    public void Word_AnEmptyChange_KeepsTheSpaceBetweenWords()
    {
        // Review #56: the empty change's mark was taken back with the pending space.
        string body = "<w:p><w:r><w:t>word</w:t></w:r><m:oMath xmlns:m=\"http://schemas.openxmlformats.org/officeDocument/2006/math\"/>" +
            "<w:ins w:id=\"1\" w:author=\"A\"></w:ins><w:r><w:t>next</w:t></w:r></w:p>";
        string answer = Read(Docx(body), "doc.docx", new OfficeRequest(Changes: true));

        Assert.Contains("word " + OfficeText.Equation + " next", answer, StringComparison.Ordinal);
        Assert.DoesNotContain("{++", answer, StringComparison.Ordinal);
    }

    [Fact]
    public void Word_NoTrackedChanges_SitsUnderItsHeading()
    {
        // Review #29: alone, it read as part of the section above.
        string none = Read(Docx(P("Plain.")), "doc.docx", new OfficeRequest(Changes: true));
        Assert.Contains(OfficeText.TrackedChangesHeading + "\n" + OfficeText.NoTrackedChanges, none, StringComparison.Ordinal);
    }

    [Fact]
    public void Texts_ArePinned()
    {
        Assert.Equal("Headers and footers:", OfficeText.HeadersFootersHeading);
        Assert.Equal("Tracked changes:", OfficeText.TrackedChangesHeading);
        Assert.Equal("(no tracked changes)", OfficeText.NoTrackedChanges);
        Assert.Equal("first-page header", OfficeText.HeaderFooterLabel(header: true, "first"));
        Assert.Equal("even-page footer", OfficeText.HeaderFooterLabel(header: false, "even"));
        Assert.Equal("footer", OfficeText.HeaderFooterLabel(header: false, "default"));
        Assert.Equal("Ana Ruiz: 1 insertion, 2 deletions", OfficeText.ChangeCounts("Ana Ruiz", 1, 2));
        Assert.Equal("(no author): 0 insertions, 1 deletion", OfficeText.ChangeCounts("", 0, 1));
        Assert.Equal("- under \"Terms\" · Ana Ruiz: inserted \"45\"", OfficeText.ChangeLine(OfficeText.Under("Terms"), "Ana Ruiz", true, "45"));
        Assert.Equal("(and 3 more changes)", OfficeText.MoreChanges(3));
        Assert.Equal("…and 12 more comments in these cells; ask a smaller range", OfficeText.MoreComments(12));
        Assert.Equal("1. Q3: A1:F200, 3 comments (hidden)", OfficeText.SheetLine(1, "Q3", "A1:F200", "hidden", SheetKind.Worksheet, comments: 3));
        Assert.EndsWith("; a workbook takes sheet, range, formulas and extras", OfficeText.WrongArgument("changes", OfficeKind.Excel), StringComparison.Ordinal);
        Assert.EndsWith("; a Word document takes from_char, extras and changes", OfficeText.WrongArgument("sheet", OfficeKind.Word), StringComparison.Ordinal);
        Assert.EndsWith("; a presentation takes slides, notes, from_char and extras", OfficeText.WrongArgument("changes", OfficeKind.Slides), StringComparison.Ordinal);
    }

    // ── Excel ───────────────────────────────────────────────────────────────

    private static byte[] CommentedXlsx()
    {
        var d = Transitional;
        string notes = $"<comments xmlns=\"{d.S}\"><authors><author>tc={{C1}}</author><author>Ann Lee</author></authors><commentList>" +
            "<comment ref=\"B2\" authorId=\"0\"><text><t>[Threaded comment] a placeholder</t></text></comment>" +
            "<comment ref=\"A2\" authorId=\"1\"><text><r><t>Check the name.</t></r></text></comment>" +
            "<comment ref=\"D9\" authorId=\"1\"><text><t>Far away.</t></text></comment></commentList></comments>";
        const string Threaded = "<ThreadedComments xmlns=\"http://schemas.microsoft.com/office/spreadsheetml/2018/threadedcomments\">" +
            "<threadedComment ref=\"B2\" personId=\"{P1}\" id=\"{C1}\"><text>Source?</text></threadedComment>" +
            "<threadedComment ref=\"B2\" personId=\"{P2}\" id=\"{C2}\" parentId=\"{C1}\"><text>The invoice.</text></threadedComment></ThreadedComments>";
        const string Persons = "<personList xmlns=\"http://schemas.microsoft.com/office/spreadsheetml/2018/threadedcomments\">" +
            "<person displayName=\"Ana Ruiz\" id=\"{P1}\"/><person displayName=\"Bo Chen\" id=\"{P2}\"/></personList>";
        string rows = "<row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>Item</t></is></c><c r=\"B1\" t=\"inlineStr\"><is><t>Cost</t></is></c></row>" +
            "<row r=\"2\"><c r=\"A2\" t=\"inlineStr\"><is><t>Paper</t></is></c><c r=\"B2\"><v>4</v></c></row>";
        return Xlsx([new SheetSpec("Costs", SheetData(rows, "A1:B2"), Notes: notes, Threaded: Threaded)], persons: Persons);
    }

    [Fact]
    public void Excel_Extras_ListsTheShownCellsComments_ThreadedWithReplies_ThePlaceholderSkipped()
    {
        string answer = Read(CommentedXlsx(), "book.xlsx", new OfficeRequest(Sheet: "Costs", Extras: true));

        Assert.Contains(OfficeText.CommentsHeading + "\n- A2 · note · Ann Lee: Check the name.\n- B2 · comment · Ana Ruiz: Source?\n  - reply · Bo Chen: The invoice.", answer, StringComparison.Ordinal);
        Assert.DoesNotContain("placeholder", answer, StringComparison.Ordinal);
        Assert.DoesNotContain("Far away.", answer, StringComparison.Ordinal);   // D9: outside the cells shown
    }

    [Fact]
    public void Excel_Overview_CountsEachSheetsComments_OnlyWithExtras()
    {
        Assert.Contains("1. Costs: A1:B2, 3 comments", Read(CommentedXlsx(), "book.xlsx", new OfficeRequest(Extras: true)), StringComparison.Ordinal);
        string plain = Read(CommentedXlsx(), "book.xlsx", new OfficeRequest());
        Assert.DoesNotContain("comments", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("Source?", Read(CommentedXlsx(), "book.xlsx", new OfficeRequest(Sheet: "Costs")), StringComparison.Ordinal);
    }

    /// <summary>Review #39 (2026-12-08): a comments part that breaks half-way counts none, as the sheet's read lists none from it.</summary>
    [Fact]
    public void Excel_Overview_ABrokenCommentsPart_CountsNone()
    {
        var d = Transitional;
        string notes = $"<comments xmlns=\"{d.S}\"><authors><author>Ann Lee</author></authors><commentList>" +
            "<comment ref=\"A2\" authorId=\"0\"><text><t>Check the name.</t></text></comment><comment ref=\"A1\" <<broken";
        string rows = "<row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>Item</t></is></c></row><row r=\"2\"><c r=\"A2\" t=\"inlineStr\"><is><t>Paper</t></is></c></row>";
        string answer = Read(Xlsx([new SheetSpec("Costs", SheetData(rows, "A1:A2"), Notes: notes)]), "book.xlsx", new OfficeRequest(Extras: true));

        Assert.Contains("1. Costs: A1:A2", answer, StringComparison.Ordinal);
        Assert.DoesNotContain("1 comment", answer, StringComparison.Ordinal);
    }

    [Fact]
    public void Excel_ManyLongComments_ShareTheRoom_TheRestCounted()
    {
        var d = Transitional;
        var rows = new System.Text.StringBuilder();
        var list = new System.Text.StringBuilder();
        for (int r = 1; r <= 300; r++)
        {
            rows.Append($"<row r=\"{r}\"><c r=\"A{r}\"><v>{r}</v></c></row>");
            list.Append($"<comment ref=\"A{r}\" authorId=\"0\"><text><t>{new string('x', 400)} {r}</t></text></comment>");
        }

        string notes = $"<comments xmlns=\"{d.S}\"><authors><author>Ann Lee</author></authors><commentList>{list}</commentList></comments>";
        string answer = Read(Xlsx([new SheetSpec("Long", SheetData(rows.ToString(), "A1:A300"), Notes: notes)]), "book.xlsx", new OfficeRequest(Sheet: "Long", Extras: true));

        Assert.Contains(OfficeText.CommentsHeading + "\n- A1 · note · Ann Lee: ", answer, StringComparison.Ordinal);
        Assert.Matches(@"…and \d+ more comments in these cells; ask a smaller range$", answer);
        Assert.True(answer.Length <= WorkingDirectory.MaxReadChars + 1_000, answer.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Excel_OneCellFillingTheBudget_WithALongThread_StaysUnderTheCap_RepliesCounted()
    {
        // Review #19: the first comment went in whole and a thread of any length with it, past the answer's cap.
        var d = Transitional;
        string big = new('v', 60_000);
        string rows = $"<row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>{big}</t></is></c></row>";
        var threaded = new System.Text.StringBuilder("<ThreadedComments xmlns=\"http://schemas.microsoft.com/office/spreadsheetml/2018/threadedcomments\">" +
            $"<threadedComment ref=\"A1\" personId=\"{{P1}}\" id=\"{{C0}}\"><text>{new string('t', 5_000)}</text></threadedComment>");
        for (int i = 1; i <= 30; i++)
        {
            threaded.Append($"<threadedComment ref=\"A1\" personId=\"{{P1}}\" id=\"{{C{i}}}\" parentId=\"{{C0}}\"><text>Reply {i} {new string('r', 900)}</text></threadedComment>");
        }

        threaded.Append("</ThreadedComments>");
        string persons = "<personList xmlns=\"http://schemas.microsoft.com/office/spreadsheetml/2018/threadedcomments\">" +
            $"<person displayName=\"{new string('n', 500)}\" id=\"{{P1}}\"/></personList>";
        byte[] file = Xlsx([new SheetSpec("S", SheetData(rows, "A1"), Threaded: threaded.ToString())], persons: persons);

        string answer = Read(file, "book.xlsx", new OfficeRequest(Sheet: "S", Range: "A1", Extras: true));
        Assert.True(answer.Length <= WorkingDirectory.MaxReadChars + 1_000, answer.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Contains(OfficeText.CommentsHeading, answer, StringComparison.Ordinal);

        // The thread alone, read off a small block: twenty replies, then one counting the rest; author and text cut.
        string thread = Read(Xlsx([new SheetSpec("S", SheetData("<row r=\"1\"><c r=\"A1\"><v>1</v></c></row>", "A1"), Threaded: threaded.ToString())], persons: persons),
            "book.xlsx", new OfficeRequest(Sheet: "S", Range: "A1", Extras: true));
        Assert.Contains("  - reply · " + new string('n', OfficeComments.MaxAuthorChars - 1) + "…: Reply 20 ", thread, StringComparison.Ordinal);
        Assert.DoesNotContain("Reply 21 ", thread, StringComparison.Ordinal);
        Assert.Contains("  - reply: " + OfficeText.MoreReplies(10), thread, StringComparison.Ordinal);
        Assert.DoesNotContain(new string('t', UntrustedText.MaxValueChars), thread, StringComparison.Ordinal);
        Assert.Equal("(and 10 more replies)", OfficeText.MoreReplies(10));
    }

    /// <summary>#80: whole columns or rows asked, their notes past the used range are named too; an explicit block's are its own.</summary>
    [Fact]
    public void Excel_WholeColumnsAsked_NameTheirNotesPastTheUsedRange()
    {
        var d = Transitional;
        string notes = $"<comments xmlns=\"{d.S}\"><authors><author>Ann Lee</author></authors><commentList>" +
            "<comment ref=\"A9\" authorId=\"0\"><text><t>Down the column.</t></text></comment>" +
            "<comment ref=\"D9\" authorId=\"0\"><text><t>Another column.</t></text></comment></commentList></comments>";
        string rows = "<row r=\"1\"><c r=\"A1\"><v>1</v></c><c r=\"B1\"><v>2</v></c></row>";
        var book = Xlsx([new SheetSpec("S", SheetData(rows, "A1:B1"), Notes: notes)]);

        string columns = Read(book, "book.xlsx", new OfficeRequest(Sheet: "S", Range: "A:B", Extras: true));
        Assert.Contains(OfficeText.CommentsOutside(1, ["A9"], 0), columns, StringComparison.Ordinal);   // D9 is outside the ask

        string block = Read(book, "book.xlsx", new OfficeRequest(Sheet: "S", Range: "A1:B1", Extras: true));
        Assert.DoesNotContain("past the used range", block, StringComparison.Ordinal);
    }

    /// <summary>#137: a legacy note's bold "Author:" run naming its own author is left out, so the author isn't said twice.</summary>
    [Fact]
    public void Excel_ALegacyNote_DropsItsOwnAuthorRun()
    {
        var d = Transitional;
        string notes = $"<comments xmlns=\"{d.S}\"><authors><author>Ann Lee</author></authors><commentList>" +
            "<comment ref=\"A1\" authorId=\"0\"><text><r><rPr><b/></rPr><t>Ann Lee:</t></r><r><t xml:space=\"preserve\">\nCheck the name.</t></r></text></comment>" +
            "<comment ref=\"B1\" authorId=\"0\"><text><t>Bo Chen: says hi.</t></text></comment></commentList></comments>";
        string rows = "<row r=\"1\"><c r=\"A1\"><v>1</v></c><c r=\"B1\"><v>2</v></c></row>";

        string answer = Read(Xlsx([new SheetSpec("S", SheetData(rows, "A1:B1"), Notes: notes)]), "book.xlsx", new OfficeRequest(Sheet: "S", Extras: true));

        Assert.Contains("- A1 · note · Ann Lee: Check the name.", answer, StringComparison.Ordinal);
        Assert.Contains("- B1 · note · Ann Lee: Bo Chen: says hi.", answer, StringComparison.Ordinal);   // another name is the note's own words
        Assert.Equal("Check.", OfficeComments.WithoutAuthor("ann lee: Check.", "Ann Lee"));
        Assert.Equal("Ann Lee:", OfficeComments.WithoutAuthor("Ann Lee:", "Ann Lee"));   // nothing after it: kept
        Assert.Equal("x", OfficeComments.WithoutAuthor("x", ""));
    }

    [Fact]
    public void Excel_NotesOnEmptyCellsOnly_AreListed_AndOnesPastTheUsedRangeAreNamed()
    {
        // Review #30: the no-values answers listed no comments, and a whole-sheet read never said about ones past its used range.
        var d = Transitional;
        string notes = $"<comments xmlns=\"{d.S}\"><authors><author>Ann Lee</author></authors><commentList>" +
            "<comment ref=\"C3\" authorId=\"0\"><text><t>On an empty cell.</t></text></comment></commentList></comments>";
        string empty = Read(Xlsx([new SheetSpec("S", SheetData(""), Notes: notes)]), "book.xlsx", new OfficeRequest(Sheet: "S", Extras: true));
        Assert.Contains("- C3 · note · Ann Lee: On an empty cell.", empty, StringComparison.Ordinal);

        string rows = "<row r=\"1\"><c r=\"A1\"><v>1</v></c></row>";
        string past = Read(Xlsx([new SheetSpec("S", SheetData(rows, "A1"), Notes: notes)]), "book.xlsx", new OfficeRequest(Sheet: "S", Extras: true));
        Assert.Contains(OfficeText.CommentsOutside(1, ["C3"], 0), past, StringComparison.Ordinal);
        Assert.Equal("(1 comment on empty cells past the used range: C3; ask those cells to read it)", OfficeText.CommentsOutside(1, ["C3"], 0));
        Assert.Equal("(12 comments on empty cells past the used range: A1, B2, …; ask those cells to read them)", OfficeText.CommentsOutside(12, ["A1", "B2"], 10));
    }

    [Fact]
    public void Excel_AWholeSheetRead_FullOfComments_WithSomePastTheUsedRange_StaysWithinItsBudget()
    {
        // Review #37: the line naming the comments past the used range was added after the table and the comments had taken the whole budget.
        var d = Transitional;
        var rows = new System.Text.StringBuilder();
        var comments = new System.Text.StringBuilder();
        for (int i = 1; i <= 300; i++)
        {
            rows.Append("<row r=\"").Append(i).Append("\"><c r=\"A").Append(i).Append("\"><v>").Append(i).Append("</v></c></row>");
            comments.Append("<comment ref=\"A").Append(i).Append("\" authorId=\"0\"><text><t>Note ").Append(i).Append(' ').Append(new string('z', 400)).Append("</t></text></comment>");
        }

        comments.Append("<comment ref=\"C400\" authorId=\"0\"><text><t>Past it.</t></text></comment><comment ref=\"C401\" authorId=\"0\"><text><t>Past it too.</t></text></comment>");
        string notes = $"<comments xmlns=\"{d.S}\"><authors><author>Ann Lee</author></authors><commentList>" + comments + "</commentList></comments>";
        string answer = Read(Xlsx([new SheetSpec("S", SheetData(rows.ToString(), "A1:A300"), Notes: notes)]), "book.xlsx", new OfficeRequest(Sheet: "S", Extras: true));

        Assert.Contains(OfficeText.CommentsOutside(2, ["C400", "C401"], -8), answer, StringComparison.Ordinal);
        Assert.True(answer.Length <= WorkingDirectory.MaxReadChars, answer.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Excel_ANoteAndAThreadOnOneCell_CountOne_AndListOne()
    {
        // Review #31: the overview's streamed count equals what a read lists (the note is the thread's placeholder).
        var d = Transitional;
        string notes = $"<comments xmlns=\"{d.S}\"><authors><author>tc={{C1}}</author></authors><commentList>" +
            "<comment ref=\"A1\" authorId=\"0\"><text><t>[Threaded comment] a placeholder</t></text></comment></commentList></comments>";
        const string Threaded = "<ThreadedComments xmlns=\"http://schemas.microsoft.com/office/spreadsheetml/2018/threadedcomments\">" +
            "<threadedComment ref=\"A1\" personId=\"{P1}\" id=\"{C1}\"><text>Source?</text></threadedComment></ThreadedComments>";
        byte[] file = Xlsx([new SheetSpec("S", SheetData("<row r=\"1\"><c r=\"A1\"><v>1</v></c></row>", "A1"), Notes: notes, Threaded: Threaded)]);

        Assert.Contains("1. S: A1, 1 comment", Read(file, "book.xlsx", new OfficeRequest(Extras: true)), StringComparison.Ordinal);
        string read = Read(file, "book.xlsx", new OfficeRequest(Sheet: "S", Extras: true));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(read, @"^- A1 · ", System.Text.RegularExpressions.RegexOptions.Multiline));
    }

    // ── PowerPoint ──────────────────────────────────────────────────────────

    [Fact]
    public void Slides_Extras_ReadBothCommentParts_WithTheirAuthors_AndReplies()
    {
        var d = Transitional;
        string legacy = $"<p:cmLst xmlns:p=\"{d.P}\"><p:cm authorId=\"0\" idx=\"1\"><p:pos x=\"10\" y=\"10\"/><p:text>Old style note.</p:text></p:cm></p:cmLst>";
        string modern = $"<p188:cmLst xmlns:p188=\"http://schemas.microsoft.com/office/powerpoint/2018/8/main\" xmlns:a=\"{d.A}\">" +
            "<p188:cm id=\"{C1}\" authorId=\"{A1}\"><p188:txBody><a:bodyPr/><a:p><a:r><a:t>New style.</a:t></a:r></a:p></p188:txBody>" +
            "<p188:replyLst><p188:reply id=\"{R1}\" authorId=\"{A2}\"><p188:txBody><a:bodyPr/><a:p><a:r><a:t>Done.</a:t></a:r></a:p></p188:txBody></p188:reply></p188:replyLst></p188:cm></p188:cmLst>";
        string commentAuthors = $"<p:cmAuthorLst xmlns:p=\"{d.P}\"><p:cmAuthor id=\"0\" name=\"Ann Lee\" initials=\"AL\" lastIdx=\"1\" clrIdx=\"0\"/></p:cmAuthorLst>";
        const string Authors = "<p188:authorLst xmlns:p188=\"http://schemas.microsoft.com/office/powerpoint/2018/8/main\">" +
            "<p188:author id=\"{A1}\" name=\"Ana Ruiz\" initials=\"AR\" userId=\"a\" providerId=\"None\"/><p188:author id=\"{A2}\" name=\"Bo Chen\" initials=\"BC\" userId=\"b\" providerId=\"None\"/></p188:authorLst>";
        var deck = Pptx([new SlideSpec(Shape("title", "Plan"), LegacyComments: legacy, ModernComments: modern)], commentAuthors: commentAuthors, authors: Authors);

        string answer = Read(deck, "deck.pptx", new OfficeRequest(Extras: true));
        Assert.Contains(OfficeText.CommentsHeading + "\n- comment · Ann Lee: Old style note.\n- comment · Ana Ruiz: New style.\n  - reply · Bo Chen: Done.", answer, StringComparison.Ordinal);

        string plain = Read(deck, "deck.pptx", new OfficeRequest());
        Assert.DoesNotContain("Old style note.", plain, StringComparison.Ordinal);
        Assert.DoesNotContain(OfficeText.CommentsHeading, plain, StringComparison.Ordinal);
    }

    [Fact]
    public void Slides_PastFiftyComments_TheRestAreCounted()
    {
        // Review #74: a slide's comments had no count cap.
        var d = Transitional;
        string Legacy(int count) => $"<p:cmLst xmlns:p=\"{d.P}\">" +
            string.Concat(Enumerable.Range(1, count).Select(i => $"<p:cm authorId=\"0\" idx=\"{i}\"><p:pos x=\"10\" y=\"10\"/><p:text>Note {i}.</p:text></p:cm>")) + "</p:cmLst>";
        string commentAuthors = $"<p:cmAuthorLst xmlns:p=\"{d.P}\"><p:cmAuthor id=\"0\" name=\"Ann Lee\" initials=\"AL\" lastIdx=\"1\" clrIdx=\"0\"/></p:cmAuthorLst>";

        string many = Read(Pptx([new SlideSpec(Shape("title", "Plan"), LegacyComments: Legacy(5_000))], commentAuthors: commentAuthors), "deck.pptx", new OfficeRequest(Extras: true));
        Assert.Contains("- comment · Ann Lee: Note 50.\n- comment: " + OfficeText.MoreSlideComments(4_950), many, StringComparison.Ordinal);
        Assert.DoesNotContain("Note 51.", many, StringComparison.Ordinal);
        Assert.Equal("(and 4,950 more comments on this slide)", OfficeText.MoreSlideComments(4_950));

        string one = Read(Pptx([new SlideSpec(Shape("title", "Plan"), LegacyComments: Legacy(51))], commentAuthors: commentAuthors), "deck.pptx", new OfficeRequest(Extras: true));
        Assert.Contains("(and 1 more comment on this slide)", one, StringComparison.Ordinal);
    }
}

/// <summary>The review marks' one shape (2026-12-05, Items #22 and #23).</summary>
public sealed class ReviewMarksTests
{
    [Fact]
    public void Format_WritesPlaceKindAuthor_CoveredThenText_RepliesNested()
    {
        var marks = new[]
        {
            new ReviewMark("p. 3", "highlight", "Ana Ruiz", "Should this be 45?", "net 30 days", [new ReviewMark("", ReviewMarks.Reply, "Bo Chen", "Agreed, 45.", Replies: [new ReviewMark("", ReviewMarks.Reply, "", "Done.")])]),
            new ReviewMark("p. 5", "note", "", "Check the date."),
            new ReviewMark("", "highlight", "Cy", "", "covered only"),
        };

        Assert.Equal(
            "- p. 3 · highlight · Ana Ruiz: \"net 30 days\" — Should this be 45?\n  - reply · Bo Chen: Agreed, 45.\n    - reply: Done.\n- p. 5 · note: Check the date.\n- highlight · Cy: \"covered only\"",
            ReviewMarks.Format(marks));
        Assert.Equal("", ReviewMarks.Format([]));
    }

    [Fact]
    public void Fence_WrapsWhatAReviewerWrote_NotThePlaceOrKind()
    {
        string line = ReviewMarks.Line(new ReviewMark("p. 1", "note", "Ann", "Hi", "x"), t => "<" + t + ">");
        Assert.Equal("- p. 1 · note · <Ann>: <\"x\"> — <Hi>", line);
    }
}

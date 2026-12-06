using NeonSidekick.Files;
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

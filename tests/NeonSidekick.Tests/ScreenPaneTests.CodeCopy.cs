using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.UI.Markdown;
using Spectre.Console;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

/// <summary>
/// Copy a code block (2026-11-01, plan memoized-dancing-horizon item #3): a closed block's label ends with ⧉, folded or not, and with
/// <i>Code collapse count</i> 0; a click on that cell copies the block's source as written (a wrapped line still one line), the rest
/// of the label still folds; a block still streaming shows none. Since 2026-12-01 (plan purrfect-sleeping-plum item #1) the cell right
/// after the ⧉ counts too, and a right-click anywhere on a closed block copies it.
/// </summary>
public partial class ScreenPaneTests
{
    /// <summary>The cells on buffer row <paramref name="y"/> where <see cref="ScreenPane.TryHitCopyGlyph"/> answers, with what each copies.</summary>
    private static List<(int X, string Text)> CopyHits(ScreenPane pane, int y)
    {
        var hits = new List<(int, string)>();
        for (int x = 0; x < 60; x++)
        {
            if (pane.TryHitCopyGlyph(x, y, out string text, out bool isRow))
            {
                Assert.False(isRow);   // a code block's, never a row's
                hits.Add((x, text));
            }
        }

        return hits;
    }

    /// <summary>
    /// The ⧉'s hits (2026-12-01): its own cell and the one right after it, both copying the same text, nothing before it. Returns the
    /// glyph's column and the text.
    /// </summary>
    private static (int X, string Text) GlyphHit(List<(int X, string Text)> hits)
    {
        Assert.Equal(2, hits.Count);
        Assert.Equal(hits[0].X + 1, hits[1].X);
        Assert.Equal(hits[0].Text, hits[1].Text);
        return hits[0];
    }

    /// <summary>What a right-click on buffer row <paramref name="y"/> copies (<see cref="ScreenPane.TryHitRightClickCopy"/>), at column <paramref name="x"/>; null for nothing.</summary>
    private static string? RightClickCopy(ScreenPane pane, int y, int x = 1) =>
        pane.TryHitRightClickCopy(x, y, out string text, out bool isRow) && !isRow ? text : null;

    /// <summary>The buffer rows between <paramref name="from"/> and <paramref name="to"/> where a right-click copies <paramref name="text"/>.</summary>
    private static List<int> RightClickRows(ScreenPane pane, string text, int from = 60, int to = 100) =>
        Enumerable.Range(from, to - from).Where(y => RightClickCopy(pane, y) == text).ToList();

    [Fact]
    public void AClosedBlock_Folded_EndsWithTheCopyGlyph_ItsCellAloneCopies_TheRestOfTheLabelFolds()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Show();
        pane.Write(new Markup("a\n"));   // row 93
        pane.SetLive(new ReplyBlock("```text\n" + CodeLines(1, 4) + "\n```", glyph: false, codeKeep: 3));
        pane.CommitLive();               // the folded label on row 94

        Assert.Contains(CodeFoldText.Summary("text", 4, expanded: false) + CodeFoldText.CopyTail, Output);
        var hit = GlyphHit(CopyHits(pane, 94));
        Assert.Equal(CodeLines(1, 4), hit.Text);
        Assert.Empty(CopyHits(pane, 93));
        Assert.True(pane.TryToggleToolGroupAt(3, 94));   // the label away from the glyph: unfolds

        // Unfolded, the label still carries it and still copies the whole block.
        Assert.Contains(pane.TranscriptRows(), row => string.Concat(row.Select(s => s.Text)).EndsWith(CodeFoldText.Summary("text", 4, expanded: true) + CodeFoldText.CopyTail, StringComparison.Ordinal));
        Assert.Equal(CodeLines(1, 4), GlyphHit(Enumerable.Range(88, 12).SelectMany(y => CopyHits(pane, y)).ToList()).Text);   // wherever the label sits now
    }

    [Fact]
    public void AClosedBlock_WithACollapseCountOf0_EndsItsLabelWithTheGlyph_AndCopies()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Show();
        pane.Write(new Markup("a\n"));
        pane.SetLive(new ReplyBlock("```text\n" + CodeLines(1, 3) + "\n```", glyph: false, codeKeep: 0));
        pane.CommitLive();   // the label on row 94, c1–c3 on 95–97

        Assert.Contains(MarkdownView.CodeHeading("text") + CodeFoldText.CopyTail + "\n", Output);
        Assert.Equal(CodeLines(1, 3), GlyphHit(CopyHits(pane, 94)).Text);
        Assert.Empty(CopyHits(pane, 95));
    }

    [Fact]
    public void ABlockStillStreaming_ShowsNoGlyph_AndNothingCopies()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Show();
        pane.SetLive(new ReplyBlock("```text\n" + CodeLines(1, 12), glyph: false, codeKeep: 3));
        _time.Advance(ScreenPane.Tick);

        Assert.DoesNotContain(CodeFoldText.CopyGlyph, Output);
        for (int y = 90; y < 100; y++)
        {
            Assert.Empty(CopyHits(pane, y));
            Assert.Null(RightClickCopy(pane, y));   // nor a right-click (2026-12-01): the slot's rows are no store rows
        }
    }

    [Fact]
    public void AWrappedCodeLine_IsCopiedAsTheOneLineItWas()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Show();
        string longLine = "x = " + new string('y', 60);   // wider than the 40-cell window
        pane.Write(new Markup("a\n"));
        pane.SetLive(new ReplyBlock("```text\n" + longLine + "\nshort\n```", glyph: false, codeKeep: 0));
        pane.CommitLive();

        Assert.Equal(longLine + "\nshort", GlyphHit(CopyHits(pane, 94)).Text);
    }

    [Fact]
    public void AfterAResize_TheGlyphIsFoundWhereTheRowIsDrawnNow()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Show();
        pane.Write(new Markup("a\n"));
        pane.SetLive(new ReplyBlock("```text\n" + CodeLines(1, 12) + "\n```", glyph: false, codeKeep: 3));
        pane.CommitLive();
        int before = GlyphHit(CopyHits(pane, 94)).X;

        _console.Profile.Width = 60;
        _time.Advance(ScreenPane.Tick);

        var hits = Enumerable.Range(88, 12).SelectMany(y => CopyHits(pane, y)).ToList();
        var hit = GlyphHit(hits);
        Assert.Equal(before, hit.X);   // the summary keeps its cells; only the window grew
        Assert.Equal(CodeLines(1, 12), hit.Text);
    }

    [Fact]
    public void AReplyWithNoPane_HasNoGlyph()
    {
        using var console = new TestConsole();
        var renderer = new TranscriptRenderer(console);
        renderer.BeginAssistant(markdown: true);
        renderer.AppendDelta("```text\nc1\n```");
        renderer.EndAssistant();

        Assert.DoesNotContain(CodeFoldText.CopyGlyph, console.Output);
    }

    // ── A right-click anywhere on a block (2026-12-01, the user's ask) ───────

    /// <summary>
    /// <c>Code collapse count</c> 0: a right-click on the label, a middle body row, the last body row or a body row's padding past its text
    /// copies the block; the paragraphs above and below copy nothing.
    /// </summary>
    [Fact]
    public void RightClick_AnywhereOnABlock_WithACollapseCountOf0_CopiesIt_TheParagraphsAroundIt_Nothing()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Show();
        pane.Write(new Markup("a\n"));
        pane.SetLive(new ReplyBlock("```text\n" + CodeLines(1, 3) + "\n```\n\nafter", glyph: false, codeKeep: 0));
        pane.CommitLive();

        var rows = RightClickRows(pane, CodeLines(1, 3));
        Assert.Equal(4, rows.Count);                                   // the label and c1–c3
        Assert.Equal(Enumerable.Range(rows[0], 4), rows);             // one run of rows
        Assert.Equal(CodeLines(1, 3), GlyphHit(CopyHits(pane, rows[0])).Text);   // the label's row carries the ⧉
        Assert.Equal(CodeLines(1, 3), RightClickCopy(pane, rows[2], x: 35));     // a body row's padding past its text
        Assert.Null(RightClickCopy(pane, rows[0] - 1));               // "a"
        Assert.Equal([], Enumerable.Range(60, 40).Where(y => !rows.Contains(y) && RightClickCopy(pane, y) is not null));   // "after" and the rest: nothing
    }

    /// <summary>A collapse count above 0: the folded summary copies on a right-click; unfolded, the summary and every member do.</summary>
    [Fact]
    public void RightClick_OnAGroupedBlock_FoldedOrNot_CopiesIt()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Show();
        pane.Write(new Markup("a\n"));   // row 93
        pane.SetLive(new ReplyBlock("```text\n" + CodeLines(1, 4) + "\n```", glyph: false, codeKeep: 3));
        pane.CommitLive();               // the folded label on row 94

        Assert.Equal([94], RightClickRows(pane, CodeLines(1, 4)));
        Assert.True(pane.TryToggleToolGroupAt(3, 94));   // unfolded

        var rows = RightClickRows(pane, CodeLines(1, 4));
        Assert.Equal(5, rows.Count);                      // the summary and c1–c4
        Assert.Equal(Enumerable.Range(rows[0], 5), rows);
    }

    /// <summary>Two blocks: each row copies its own block, never the other's.</summary>
    [Fact]
    public void RightClick_OnTwoBlocks_EachRowCopiesItsOwn()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Show();
        pane.SetLive(new ReplyBlock("```text\nc1\nc2\n```\n\n```text\nd1\n```", glyph: false, codeKeep: 0));
        pane.CommitLive();

        var first = RightClickRows(pane, "c1\nc2");
        var second = RightClickRows(pane, "d1");
        Assert.Equal(3, first.Count);
        Assert.Equal(2, second.Count);
        Assert.True(first[^1] < second[0]);
    }

    /// <summary>A resize lays the rows out again; a right-click on a body row still copies its block.</summary>
    [Fact]
    public void RightClick_AfterAResize_StillCopies()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Show();
        pane.SetLive(new ReplyBlock("```text\n" + CodeLines(1, 3) + "\n```", glyph: false, codeKeep: 0));
        pane.CommitLive();

        _console.Profile.Width = 60;
        _time.Advance(ScreenPane.Tick);

        Assert.Equal(4, RightClickRows(pane, CodeLines(1, 3)).Count);
    }

    /// <summary>A label that wraps (a long info string): its ⧉ and text sit on its last row, and a right-click on its earlier row copies too.</summary>
    [Fact]
    public void RightClick_OnAWrappedLabelsFirstRow_Copies()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Show();
        string info = "text-" + new string('i', 50);   // wider than the 40-cell window
        pane.SetLive(new ReplyBlock("```" + info + "\nc1\n```", glyph: false, codeKeep: 0));
        pane.CommitLive();

        var rows = RightClickRows(pane, "c1");
        int glyph = Enumerable.Range(60, 40).Single(y => CopyHits(pane, y).Count > 0);
        Assert.Contains(glyph - 1, rows);   // the label's earlier row
        Assert.Contains(glyph, rows);
        Assert.Contains(glyph + 1, rows);   // c1
    }

    // ── A row's copy (2026-12-01, plan purrfect-sleeping-plum item #5: /shell doctor's rows) ───────

    /// <summary>
    /// A line marked with a row's copy: its ⧉ (and the cell after) copies it on a left click, a right-click anywhere on it too, both as a row's;
    /// a row wrapped to two copies from either; it never counts as a code block for <c>/copy code</c>; the row above copies nothing.
    /// </summary>
    [Fact]
    public void ARowsCopy_ItsGlyphAndARightClick_CopyIt_AsARow_NeverACodeBlock()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Show();
        pane.MarkCopyFloor();
        pane.Write(new Markup("a\n"));
        pane.Write(new WidthMarkup(_ => "  ✓ git  C:\\Git\\git.exe" + CodeFoldText.CopyTail));
        pane.MarkLastLineRowCopy(@"C:\Program Files\Git\cmd\git.exe");
        pane.Write(new WidthMarkup(_ => "  ✓ long  " + new string('x', 50)));   // wraps at 40
        pane.MarkLastLineRowCopy("long");

        int row = Enumerable.Range(60, 40).Single(y => Enumerable.Range(0, 40).Any(x => pane.TryHitCopyGlyph(x, y, out _, out _)));
        var hits = Enumerable.Range(0, 40).Where(x => pane.TryHitCopyGlyph(x, row, out _, out _)).ToList();
        Assert.Equal(2, hits.Count);
        Assert.True(pane.TryHitCopyGlyph(hits[1], row, out string text, out bool isRow));
        Assert.Equal(@"C:\Program Files\Git\cmd\git.exe", text);
        Assert.True(isRow);
        Assert.False(pane.TryHitCopyGlyph(3, row, out _, out _));   // the row's text: not the ⧉

        Assert.True(pane.TryHitRightClickCopy(3, row, out text, out isRow));
        Assert.Equal(@"C:\Program Files\Git\cmd\git.exe", text);
        Assert.True(isRow);
        Assert.False(pane.TryHitRightClickCopy(3, row - 1, out _, out _));   // "a"
        Assert.True(pane.TryHitRightClickCopy(3, row + 1, out text, out _) && text == "long");
        Assert.True(pane.TryHitRightClickCopy(3, row + 2, out text, out _) && text == "long");   // its wrapped row
        Assert.Empty(pane.CopyTextsOfLastReply());
    }

    /// <summary>
    /// A click on a row's value copies as its ⧉ does (2026-12-24, the user's ask): every cell from the ⧉ to the value's last character, a path's single
    /// blanks in, the columns after two blanks and the label before it out; a value cut with an ellipsis copies whole; an empty one leaves the ⧉ and
    /// the cell after it.
    /// </summary>
    [Theory]
    [InlineData("  ✓ git  ", @"C:\My Git\git.exe", "  exec  ran")]
    [InlineData("  ✓ git  ", @"C:\My Git\git.exe", "")]
    [InlineData("  ✓ python  ", @"C:\Us…\python.exe", "    exec  no")]
    [InlineData("     ", "192.168.1.1 (router)", "")]
    [InlineData("  a ", "", "  b")]
    public void ARowsCopy_ItsValueCountsAsTheGlyphDoes(string label, string value, string after)
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Show();
        pane.Write(new WidthMarkup(_ => label + CodeFoldText.CopyGlyph + (value.Length > 0 ? " " : "") + value + after));
        pane.MarkLastLineRowCopy("the whole");

        int row = Enumerable.Range(60, 40).Single(y => Enumerable.Range(0, 40).Any(x => pane.TryHitCopyGlyph(x, y, out _, out _)));
        var hits = Enumerable.Range(0, 40).Where(x => pane.TryHitCopyGlyph(x, row, out string text, out bool isRow) && isRow && text == "the whole").ToList();
        int start = TextCells.Width(label);
        Assert.Equal(Enumerable.Range(start, value.Length > 0 ? 2 + TextCells.Width(value) : 2), hits);
    }
}

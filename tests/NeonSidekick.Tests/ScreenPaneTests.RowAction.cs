using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.Tests;

/// <summary>
/// A line's row action (plan we-re-going-to-start-reactive-taco item #2, 2026-12-03: <c>/shell doctor</c>'s <c>+</c> note, the whole note the button).
/// The file held the working directory's shell mark too, until it went on 2026-12-04 (the user's call: the toolbar's own items say it).
/// </summary>
public partial class ScreenPaneTests
{
    /// <summary>
    /// A line marked with a row action: a click from its first <c>+</c> after the └ to its last character answers with the line, the └, the
    /// indent and the blanks past the text don't, nor a line without one; a wrapped note answers on its later row from its first character.
    /// </summary>
    [Fact]
    public void ARowAction_AnswersFromThePlusToTheLastCharacter_OnAWrappedRowToo()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Show();
        pane.Write(new Markup("a\n"));
        pane.Write(new WidthMarkup(_ => "    └ + add it"));
        pane.MarkLastLineRowAction("/shell readfolders X");
        pane.Write(new WidthMarkup(_ => "    └ + " + new string('y', 40)));   // wraps at 40
        pane.MarkLastLineRowAction("/shell readfolders Y");

        int row = Enumerable.Range(60, 40).First(y => Enumerable.Range(0, 40).Any(x => pane.TryHitRowAction(x, y, out _)));
        var hits = Enumerable.Range(0, 40).Where(x => pane.TryHitRowAction(x, row, out _)).ToList();
        Assert.Equal(Enumerable.Range(6, 8), hits);   // "+ add it": 6–13
        Assert.True(pane.TryHitRowAction(7, row, out string line));   // the blank after the +
        Assert.Equal("/shell readfolders X", line);
        Assert.False(pane.TryHitRowAction(4, row, out _));   // the └
        Assert.False(pane.TryHitRowAction(2, row, out _));   // the indent
        Assert.False(pane.TryHitRowAction(20, row, out _));   // past the text
        Assert.False(pane.TryHitRowAction(0, row - 1, out _));   // "a": no action

        Assert.True(pane.TryHitRowAction(6, row + 1, out line));
        Assert.Equal("/shell readfolders Y", line);
        Assert.True(pane.TryHitRowAction(0, row + 2, out line));   // the wrapped row, from its first character
        Assert.Equal("/shell readfolders Y", line);
    }

    /// <summary>
    /// The doctor's try hint (2026-12-04): after the └ the first drawn element opens, a word as well as a <c>+</c>, so <c>└ try: /cmd echo hi</c>
    /// answers from the <c>t</c> to the last <c>i</c>, never on the └ or the indent; the same words without a └ open nothing.
    /// </summary>
    [Fact]
    public void ARowAction_AfterTheTree_AnswersFromItsFirstWord()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Show();
        pane.Write(new Markup("a\n"));
        pane.Write(new WidthMarkup(_ => "    └ try: /cmd echo hi"));
        pane.MarkLastLineRowAction("/shell doctor --try");
        pane.Write(new WidthMarkup(_ => "    try: /cmd echo hi"));
        pane.MarkLastLineRowAction("/shell doctor --try");

        int row = Enumerable.Range(60, 40).First(y => Enumerable.Range(0, 40).Any(x => pane.TryHitRowAction(x, y, out _)));
        var hits = Enumerable.Range(0, 40).Where(x => pane.TryHitRowAction(x, row, out _)).ToList();
        Assert.Equal(Enumerable.Range(6, "try: /cmd echo hi".Length), hits);
        Assert.True(pane.TryHitRowAction(6, row, out string line));
        Assert.Equal("/shell doctor --try", line);
        Assert.False(pane.TryHitRowAction(4, row, out _));   // the └
        Assert.False(pane.TryHitRowAction(1, row, out _));   // the indent
        Assert.DoesNotContain(Enumerable.Range(0, 40), x => pane.TryHitRowAction(x, row + 1, out _));   // no └, no glyph: nothing opens
    }

    /// <summary>
    /// The doctor's 🗑️ line (2026-12-03, the user's ask): a row with no └ answers from the glyph, its first drawn character, to its last; the
    /// indent and the blanks past it don't; a glyph that isn't the row's first drawn character opens nothing.
    /// </summary>
    [Fact]
    public void ARowAction_WithNoTree_AnswersFromALeadingGlyph()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Show();
        pane.Write(new Markup("a\n"));
        pane.Write(new WidthMarkup(_ => "    🗑️ purge it (/x)"));
        pane.MarkLastLineRowAction("/shell isolation purge");
        pane.Write(new WidthMarkup(_ => "    a + b"));
        pane.MarkLastLineRowAction("/never");

        int row = Enumerable.Range(60, 40).First(y => Enumerable.Range(0, 40).Any(x => pane.TryHitRowAction(x, y, out _)));
        var hits = Enumerable.Range(0, 40).Where(x => pane.TryHitRowAction(x, row, out _)).ToList();
        Assert.Equal(Enumerable.Range(4, 16), hits);   // "🗑️ purge it (/x)": the glyph's two cells, a blank, 13 more: 4–19
        Assert.True(pane.TryHitRowAction(4, row, out string line));
        Assert.Equal("/shell isolation purge", line);
        Assert.True(pane.TryHitRowAction(12, row, out _));   // the label
        Assert.False(pane.TryHitRowAction(2, row, out _));   // the indent
        Assert.False(pane.TryHitRowAction(25, row, out _));   // past the text
        Assert.DoesNotContain(Enumerable.Range(0, 40), x => pane.TryHitRowAction(x, row + 1, out _));   // "a + b": the + isn't first
    }
}

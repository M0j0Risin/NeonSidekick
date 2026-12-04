using NeonSidekick.App;
using NeonSidekick.Settings;
using NeonSidekick.Shell;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.Tests;

/// <summary>
/// Plan we-re-going-to-start-reactive-taco's pane parts (2026-12-03): the isolation mark after the working directory on the tool bar and the hint
/// row (item #8: fitted as the model's mark, hit as the Isolation item's glyph on the tool bar and as <see cref="ScreenPane.HintZone.PathMark"/> on
/// the hint row), and a line's row action (item #2: <c>/shell doctor</c>'s <c>+</c> note, the whole note the button).
/// </summary>
public partial class ScreenPaneTests
{
    // ── the isolation mark after the path (item #8) ──

    /// <summary><see cref="ScreenPane.PathAndMark"/>: the whole path and its mark where both fit; the path cut from the front ahead of a whole mark; both gone when the path collapses; no mark, the path alone.</summary>
    [Fact]
    public void PathAndMark_CutsThePathAheadOfAWholeMark_AndDropsBothWhenThePathCollapses()
    {
        string path = @"C:\MyProject3\src";
        Assert.Equal(path + " 🫧", ScreenPane.PathAndMark(path, "🫧", 40));
        string cut = ScreenPane.PathAndMark(path, "🦋", 14);
        Assert.EndsWith(" 🦋", cut, StringComparison.Ordinal);
        Assert.Equal(14, TextCells.Width(cut));
        Assert.Equal(ScreenPane.FitPath(path, 11) + " 🦋", cut);
        Assert.Equal("", ScreenPane.PathAndMark(path, "🫧", ScreenPane.ToolbarPathMinCells + 2));   // the path under its minimum: the mark goes too
        Assert.Equal(path, ScreenPane.PathAndMark(path, "", 40));
        Assert.Equal("", ScreenPane.PathAndMark("", "🫧", 40));
    }

    /// <summary>
    /// The tool bar's path with its mark: the mark's cells hit as a glyph (the Isolation item's, so its note and its landing come for free), the
    /// path's as the path, the blank between the row's.
    /// </summary>
    [Fact]
    public void TheToolbarsPathMark_HitsAsTheIsolationGlyph_ThePathAsThePath()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Toolbar = () => new ScreenPane.ToolbarParts([Glyph("🔧"), ScreenPane.ToolbarItem.PathOf(@"D:\x", ScreenPane.IsolationGlyph)], []);
        pane.Show();
        pane.ShowInput("abc", 3);

        // "🔧 D:\x 🫧": 🔧 0–1, "D:\x" 3–6, 🫧 8–9.
        Assert.Contains("\n🔧 " + @"D:\x " + ScreenPane.IsolationGlyph, Output);
        Assert.True(pane.TryHitToolbar(4, 103, out var tool));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Path, "", 3), tool);
        Assert.True(pane.TryHitToolbar(8, 103, out tool));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Glyph, ScreenPane.IsolationGlyph, 8), tool);
        Assert.True(pane.TryHitToolbar(9, 103, out tool));
        Assert.Equal(ScreenPane.ToolbarZone.Glyph, tool.Zone);
        Assert.NotEqual(InputLine.ToolbarPairKey(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Path, "", 3)), InputLine.ToolbarPairKey(tool));   // a path click then a mark click don't pair
    }

    /// <summary>The hint row's path with its mark: the mark's cells are <see cref="ScreenPane.HintZone.PathMark"/> (its own pairing key), the path's the path.</summary>
    [Fact]
    public void TheHintRowsPathMark_IsAZoneOfItsOwn()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Hint = () => "idle";
        IReadOnlyList<ScreenPane.HintSlot> layout = [ScreenPane.HintSlot.Of("1k"), ScreenPane.HintSlot.Path(@"D:\x", ShellText.IsolationOffGlyph).AtRight()];
        pane.HintLayout = () => layout;
        pane.Show();
        pane.ShowInput("abc", 3);

        // "D:\x 🦋" ending on the last cell (38): "D:\x" 32–35, 🦋 37–38.
        Assert.Contains("1k" + new string(' ', 30) + @"D:\x " + ShellText.IsolationOffGlyph, Output);
        Assert.True(pane.TryHitHint(33, 102, out var hit));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.Path, "", 32), hit);
        Assert.True(pane.TryHitHint(37, 102, out hit));
        Assert.Equal(ScreenPane.HintZone.PathMark, hit.Zone);
        Assert.Equal(ScreenPane.HintPathMarkKey, InputLine.HintPairKey(hit));
        Assert.True(pane.TryHitHint(38, 102, out hit));
        Assert.Equal(ScreenPane.HintZone.PathMark, hit.Zone);
    }

    /// <summary>The path mark's pairing key is its own: the key test's zone loop picks the zone up, and this pins the number.</summary>
    [Fact]
    public void TheHintPathMarksKey_IsItsPinnedNumber() =>
        Assert.Equal(ScreenPane.HintPathMarkKey, InputLine.HintPairKey(new ScreenPane.HintHit(ScreenPane.HintZone.PathMark, "", 0)));

    // ── a line's row action (item #2) ──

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

/// <summary><see cref="ChatScreen.IsolationPathMark"/> (2026-12-03, plan reactive-taco item #8): pure.</summary>
public sealed class IsolationPathMarkTests
{
    private static readonly ShellHost Isolating = ShellHost.Here with { Backends = ShellBackends.For(windows: true), Windows = true };

    private static readonly ShellHost NoBackend = ShellHost.Here with { Backends = ShellBackends.None };

    private static AppSettingsData Shown(string policy, bool isolation) => new() { ShellCommandPolicy = policy, ShellIsolation = isolation };

    [Fact]
    public void TheMark_IsTheBubbleOn_TheButterflyOff_AndNoneWithThePolicyOff_OrNoIsolationHere()
    {
        Assert.Equal(ScreenPane.IsolationGlyph, ChatScreen.IsolationPathMark(Shown("ask", true), Isolating));
        Assert.Equal(ShellText.IsolationOffGlyph, ChatScreen.IsolationPathMark(Shown("yolo", false), Isolating));
        Assert.Equal("", ChatScreen.IsolationPathMark(Shown("off", true), Isolating));
        Assert.Equal("", ChatScreen.IsolationPathMark(Shown("ask", false), NoBackend));   // off too: Available is true then, Unavailability isn't
        Assert.Equal("", ChatScreen.IsolationPathMark(Shown("ask", true), NoBackend));
    }
}

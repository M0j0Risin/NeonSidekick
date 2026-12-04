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

    /// <summary>
    /// The tool bar's three-glyph mark (2026-12-04: policy, police, isolation): each glyph hits as its own, at its own column (so a click on one
    /// then another doesn't pair), the 🕵️'s selector included; the blanks between them are the row's.
    /// </summary>
    [Fact]
    public void TheToolbarsThreeGlyphMark_HitsEachGlyphAsItsOwn()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Toolbar = () => new ScreenPane.ToolbarParts([ScreenPane.ToolbarItem.PathOf(@"D:\x", "🔒 🕵️ 🫧")], []);
        pane.Show();
        pane.ShowInput("abc", 3);

        // "D:\x 🔒 🕵️ 🫧": "D:\x" 0–3, 🔒 5–6, 🕵️ 8–9, 🫧 11–12.
        Assert.Contains("\n" + @"D:\x 🔒 🕵️ 🫧", Output);
        Assert.True(pane.TryHitToolbar(6, 103, out var tool));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Glyph, ChatScreen.CmdAskToolGlyph, 5), tool);
        Assert.True(pane.TryHitToolbar(9, 103, out tool));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Glyph, ChatScreen.WatchToolGlyph, 8), tool);
        Assert.True(pane.TryHitToolbar(11, 103, out tool));
        Assert.Equal(new ScreenPane.ToolbarHit(ScreenPane.ToolbarZone.Glyph, ScreenPane.IsolationGlyph, 11), tool);
        Assert.True(pane.TryHitToolbar(7, 103, out tool));
        Assert.Equal(ScreenPane.ToolbarZone.Row, tool.Zone);
        Assert.True(pane.TryHitToolbar(2, 103, out tool));
        Assert.Equal(ScreenPane.ToolbarZone.Path, tool.Zone);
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
        Assert.Equal(ScreenPane.HintPathMarkKey - 37, InputLine.HintPairKey(hit));   // the base less its column (2026-12-04)
        Assert.True(pane.TryHitHint(38, 102, out hit));
        Assert.Equal(ScreenPane.HintZone.PathMark, hit.Zone);
        Assert.Equal(ShellText.IsolationOffGlyph, hit.Glyph);
    }

    /// <summary>
    /// The hint row's three-glyph mark (2026-12-04: policy, police, isolation): each glyph is a <see cref="ScreenPane.HintZone.PathMark"/> hit
    /// naming it at its own column, with a pairing key of its own; the blanks between them are the row's.
    /// </summary>
    [Fact]
    public void TheHintRowsThreeGlyphMark_HitsEachGlyphAsItsOwn()
    {
        _cursorTop = 100;
        using var pane = Pane();
        pane.Hint = () => "idle";
        IReadOnlyList<ScreenPane.HintSlot> layout = [ScreenPane.HintSlot.Of("1k"), ScreenPane.HintSlot.Path(@"D:\x", "🔒 🕵️ 🫧").AtRight()];
        pane.HintLayout = () => layout;
        pane.Show();
        pane.ShowInput("abc", 3);

        // "D:\x 🔒 🕵️ 🫧" ending on the last cell (38): "D:\x" 26–29, 🔒 31–32, 🕵️ 34–35, 🫧 37–38.
        Assert.Contains(@"D:\x 🔒 🕵️ 🫧", Output);
        Assert.True(pane.TryHitHint(32, 102, out var hit));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.PathMark, ChatScreen.CmdAskToolGlyph, 31), hit);
        Assert.True(pane.TryHitHint(34, 102, out var police));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.PathMark, ChatScreen.WatchToolGlyph, 34), police);
        Assert.True(pane.TryHitHint(38, 102, out var isolation));
        Assert.Equal(new ScreenPane.HintHit(ScreenPane.HintZone.PathMark, ScreenPane.IsolationGlyph, 37), isolation);
        Assert.NotEqual(InputLine.HintPairKey(hit), InputLine.HintPairKey(police));
        Assert.NotEqual(InputLine.HintPairKey(police), InputLine.HintPairKey(isolation));
        Assert.True(pane.TryHitHint(33, 102, out var blank));
        Assert.Equal(ScreenPane.HintZone.Row, blank.Zone);
        Assert.True(pane.TryHitHint(27, 102, out var path));
        Assert.Equal(ScreenPane.HintZone.Path, path.Zone);
    }

    /// <summary>The path mark's pairing keys are a band of their own: the base less the glyph's column.</summary>
    [Fact]
    public void TheHintPathMarksKey_IsItsPinnedNumber()
    {
        Assert.Equal(ScreenPane.HintPathMarkKey, InputLine.HintPairKey(new ScreenPane.HintHit(ScreenPane.HintZone.PathMark, "", 0)));
        Assert.Equal(-700_012, InputLine.HintPairKey(new ScreenPane.HintHit(ScreenPane.HintZone.PathMark, "🔒", 12)));
    }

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

/// <summary><see cref="ChatScreen.ShellPathMark"/> (2026-12-03, plan reactive-taco item #8; three glyphs 2026-12-04): pure.</summary>
public sealed class ShellPathMarkTests
{
    private static readonly ShellHost Isolating = ShellHost.Here with { Backends = ShellBackends.For(windows: true), Windows = true };

    private static readonly ShellHost NoBackend = ShellHost.Here with { Backends = ShellBackends.None };

    private static readonly ShellHost NoWatch = Isolating with { Backends = ShellBackends.Isolation };

    private static AppSettingsData Shown(string policy, bool isolation, bool police = true, bool watch = false) =>
        new() { ShellCommandPolicy = policy, ShellIsolation = isolation, ShellPolice = police, ShellPoliceWatch = watch };

    /// <summary>
    /// Policy, police, isolation in that order (2026-12-04, the user's ask: <c>🔒 🕵️ 🫧</c>); 🚫 alone with the policy off (the user's pick);
    /// isolation's glyph left out where this system has none; detective only where the watch runs.
    /// </summary>
    [Fact]
    public void TheMark_IsPolicyPoliceIsolation_ThePolicyOffAlone()
    {
        Assert.Equal("🔒 👮 🫧", ChatScreen.ShellPathMark(Shown("ask", true), Isolating));
        Assert.Equal("🔒 🕵️ 🫧", ChatScreen.ShellPathMark(Shown("ask", true, watch: true), Isolating));
        Assert.Equal("🚀 🥷 🦋", ChatScreen.ShellPathMark(Shown("yolo", false, police: false, watch: true), Isolating));
        Assert.Equal("🔒 👮 🫧", ChatScreen.ShellPathMark(Shown("ask", true, watch: true), NoWatch));   // a Mac: no watch, the officer
        Assert.Equal("🚫", ChatScreen.ShellPathMark(Shown("off", true), Isolating));
        Assert.Equal("🚫", ChatScreen.ShellPathMark(Shown("off", false, watch: true), NoBackend));
        Assert.Equal("🔒 👮", ChatScreen.ShellPathMark(Shown("ask", false), NoBackend));   // off too: Available is true then, Unavailability isn't
        Assert.Equal("🔒 👮", ChatScreen.ShellPathMark(Shown("ask", true), NoBackend));
        Assert.Equal([ChatScreen.CmdAskToolGlyph, ChatScreen.PoliceToolGlyph, ScreenPane.IsolationGlyph], ChatScreen.ShellPathMark(Shown("ask", true), Isolating).Split(' '));
    }

    /// <summary>A double-click on each of the mark's glyphs runs that glyph's toolbar landing (2026-12-04, the user's pick: each its own row).</summary>
    [Fact]
    public void EachGlyph_LandsOnItsOwnRow()
    {
        Assert.Equal(ShellText.PolicyLandingLine, ChatScreen.PathMarkLine(ChatScreen.CmdAskToolGlyph));
        Assert.Equal(ShellText.PolicyLandingLine, ChatScreen.PathMarkLine(ChatScreen.CmdOffToolGlyph));
        Assert.Equal(ShellText.PoliceLandingLine, ChatScreen.PathMarkLine(ChatScreen.WatchToolGlyph));
        Assert.Equal(ShellText.PoliceLandingLine, ChatScreen.PathMarkLine(ChatScreen.NinjaToolGlyph));
        Assert.Equal(ShellText.IsolationLandingLine, ChatScreen.PathMarkLine(ScreenPane.IsolationGlyph));
        Assert.Equal(ShellText.IsolationLandingLine, ChatScreen.PathMarkLine(ShellText.IsolationOffGlyph));
        Assert.Equal(ShellText.IsolationLandingLine, ChatScreen.PathMarkLine(""));
    }
}

using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using Spectre.Console;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

/// <summary>
/// A pane's messages on its top rule (2026-12-30, the user's pick: one in the blank row under the tabs left three lines touching): what fits, what takes rows of
/// its own, and when it goes.
/// </summary>
public sealed class PaneMessageTests : IDisposable
{
    private const int Width = 60;

    private readonly TestConsole _console = new TestConsole().Interactive();
    private readonly ManualTimeProvider _time = new();

    public PaneMessageTests()
    {
        _console.Profile.Width = Width;
        _console.Profile.Height = 24;
    }

    public void Dispose() => _console.Dispose();

    private string Output => MenuLayout.Rows(_console.Output);

    private (ScreenPane Pane, ScriptedInput Input, KeySource Keys) Rig(string title = "")
    {
        var pane = new ScreenPane(_console, new ScreenGeometry(() => null, () => 100, () => 0), _time) { Hint = () => "idle", RuleTitle = () => title };
        pane.Show();
        var input = new ScriptedInput();
        return (pane, input, new KeySource(input, TimeSpan.FromMilliseconds(1)));
    }

    private static MenuPage Page(params string[] rows) => new("Settings", rows, "hint");

    private static MenuPage Tabbed(int tab = 0) => MenuPage.Tabbed("Settings", [new MenuTab("One", ["a", "b"]), new MenuTab("Two", ["c"])], tab, "hint");

    // ── What fits ─────────────────────────────

    /// <summary>One line, the least rule after it, a session's name whole: the cells it needs exactly, and one short.</summary>
    [Theory]
    [InlineData("saved", "")]
    [InlineData("saved", "my-session")]
    [InlineData("🖥️ Model ID: 日本", "")]
    public void AMessage_Fits_WhenTheRuleAndTheNameStayWhole(string message, string title)
    {
        int needs = 3 + TextCells.Width(message) + 1 + ScreenPane.RuleTitleMinRule + (title.Length > 0 ? title.Length + 3 : 0);
        Assert.True(ScreenPane.MessageFitsRule(message, title, needs));
        Assert.False(ScreenPane.MessageFitsRule(message, title, needs - 1));

        string rule = ScreenPane.UpperRule(title, folds: true, needs, "🎞️", message).Text;   // ⤡ and 🎞️ give way
        Assert.StartsWith("── " + message + " " + new string(ScreenPane.RuleGlyph, ScreenPane.RuleTitleMinRule), rule, StringComparison.Ordinal);
        Assert.Equal(needs, TextCells.Width(rule));
        Assert.Contains(title, rule, StringComparison.Ordinal);
    }

    [Fact]
    public void AMessage_OfTwoLines_OrNone_NeverFits()
    {
        Assert.False(ScreenPane.MessageFitsRule("one\ntwo", "", 200));
        Assert.False(ScreenPane.MessageFitsRule("", "", 200));
        Assert.False(ScreenPane.MessageFitsRule(" ", "", 200));
        Assert.False(ScreenPane.MessageFitsRule("saved", "", 0));
        Assert.Equal(ScreenPane.UpperRule("notes", folds: true, 40), ScreenPane.UpperRule("notes", folds: true, 40, null, ""));
    }

    /// <summary>A session's title arriving under an open pane: the message is kept, the title cut as it always is.</summary>
    [Fact]
    public void ATitleThatArrives_IsCut_TheMessageKept()
    {
        string rule = ScreenPane.UpperRule("a-title-far-too-long-for-what-is-left", folds: false, 50, null, "Memory mode: read-only").Text;
        Assert.StartsWith("── Memory mode: read-only ─", rule, StringComparison.Ordinal);
        Assert.Equal(50, TextCells.Width(rule));
    }

    /// <summary>A Mac terminal's space after an emoji (<see cref="TextCells.Spaced"/>): a rule never passes through the pane rows' gaps, so the message has its own.</summary>
    [Fact]
    public void TheDrawnText_HasItsGlyph_AndTheTerminalsSpacing()
    {
        Assert.Equal("saved", new ScreenPane.RuleMessage(MenuPane.NoticeKind.Notice, "saved").Drawn);
        Assert.Equal("! late", new ScreenPane.RuleMessage(MenuPane.NoticeKind.Warning, "late").Drawn);
        Assert.Equal("✗ bad", new ScreenPane.RuleMessage(MenuPane.NoticeKind.Error, "bad").Drawn);
        Assert.Equal(Theme.AccentSecondary, new ScreenPane.RuleMessage(MenuPane.NoticeKind.Notice, "saved").Style);
        bool was = TextCells.NarrowSelectorSequences;
        try
        {
            TextCells.NarrowSelectorSequences = true;
            Assert.Equal(TextCells.Spaced("🖥️ Model ID: b"), new ScreenPane.RuleMessage(MenuPane.NoticeKind.Notice, "🖥️ Model ID: b").Drawn);
        }
        finally
        {
            TextCells.NarrowSelectorSequences = was;
        }
    }

    // ── A menu ─────────────────────────────────

    /// <summary>The list doesn't move for a message that fits: the same rows drawn, and a click on "two" lands the same with and without one.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("saved")]
    public async Task InAMenu_AShortMessage_MovesNoRow(string? message)
    {
        var (pane, input, keys) = Rig("my-session");
        using var _ = pane;
        var menu = new MenuPane(pane, keys);
        if (message is not null)
        {
            menu.Notice(message);
        }

        input.PushClick(3, 103);   // the title 100, the blank 101, "one" 102
        input.Push(Keys.Enter);

        Assert.Equal(new MenuPick(0, 1), await menu.PickAsync(Page("one", "two", "three"), 0, CancellationToken.None));
        Assert.Matches("Settings +" + ScreenPane.CloseGlyph + "\n \n▸ one\n  two\n", Output);
        if (message is not null)
        {
            PaneMessage.AssertOnRule(Output, message, "\n \n▸ one\n  two\n");
            Assert.Contains("─ my-session ─", PaneMessage.Drawings(Output, message)[0]);
        }

        menu.Close();
    }

    /// <summary>One that doesn't fit wraps in rows of its own, a blank over and under; the rule is plain.</summary>
    [Fact]
    public async Task InAMenu_ALongMessage_TakesRows_ABlankOverAndUnder()
    {
        var (pane, input, keys) = Rig();
        using var _ = pane;
        var menu = new MenuPane(pane, keys);
        menu.Warning(string.Join(' ', Enumerable.Repeat("overridden", 7)));
        input.Push(Keys.Escape);

        await menu.PickAsync(Page("one", "two"), 0, CancellationToken.None);

        Assert.Matches(ScreenPane.CloseGlyph + "\n \n  ! overridden [^\n]*\n[^\n]*overridden *\n \n▸ one\n", Output);
        Assert.Equal(new string(ScreenPane.RuleGlyph, Width), PaneMessage.LastRule(Output));
        menu.Close();
    }

    /// <summary>Moving the cursor leaves the message; a tab switch and the close take it off the rule.</summary>
    [Fact]
    public async Task InAMenu_TheMessage_OutlastsAMove_AndGoesWithATabSwitch_AndTheClose()
    {
        var (pane, input, keys) = Rig();
        using var _ = pane;
        var menu = new MenuPane(pane, keys);
        menu.Notice("saved");
        input.Push(Keys.Down, Keys.Escape);
        await menu.PickAsync(Tabbed(), 0, CancellationToken.None);
        PaneMessage.AssertOnRule(Output, "saved", "\n▸ b\n");

        input.Push(Keys.Right, Keys.Escape);
        await menu.PickAsync(Tabbed(), 0, CancellationToken.None);
        Assert.Equal(new string(ScreenPane.RuleGlyph, Width), PaneMessage.LastRule(Output));

        menu.Notice("again");
        input.Push(Keys.Escape);
        await menu.PickAsync(Tabbed(), 0, CancellationToken.None);
        PaneMessage.AssertOnRule(Output, "again");
        int mark = _console.Output.Length;
        menu.Close();
        Assert.DoesNotContain("again", _console.Output[mark..], StringComparison.Ordinal);
        Assert.Contains("› ", _console.Output[mark..], StringComparison.Ordinal);
    }

    /// <summary>A window with no rows to spare gives the two blanks up before the list.</summary>
    [Fact]
    public async Task InAShortWindow_TheTwoBlanks_GoFirst()
    {
        _console.Profile.Height = 10;
        var (pane, input, keys) = Rig();
        using var _ = pane;
        var menu = new MenuPane(pane, keys);
        menu.Notice("first");
        menu.Notice("second");
        input.Push(Keys.Escape);

        await menu.PickAsync(Page("one", "two", "three", "four", "five", "six"), 0, CancellationToken.None);

        Assert.Contains(ScreenPane.CloseGlyph + "\n  · first\n  · second\n▸ one\n", Output, StringComparison.Ordinal);
        menu.Close();
    }

    /// <summary>Under a <c>/mark</c> the glyphs take its color, the message its own.</summary>
    [Fact]
    public async Task UnderAMark_TheMessage_KeepsItsColor()
    {
        using var scope = new ThemeScope();
        _console.EmitAnsiSequences();
        var (pane, input, keys) = Rig();
        using var _ = pane;
        pane.RuleMark = "green";
        var menu = new MenuPane(pane, keys);
        menu.Notice("saved");
        input.Push(Keys.Escape);

        await menu.PickAsync(Page("one"), 0, CancellationToken.None);

        static string Fg(Color color) => $"38;2;{color.R};{color.G};{color.B}m";
        Assert.Contains(Fg(Theme.AccentSecondary.Foreground) + "saved", _console.Output, StringComparison.Ordinal);
        Assert.Contains(Fg(RuleMarks.ColorOf("green")) + "─", _console.Output, StringComparison.Ordinal);
        Assert.DoesNotContain(Fg(RuleMarks.ColorOf("green")) + "saved", _console.Output, StringComparison.Ordinal);
        menu.Close();
    }
}

using NeonSidekick.UI;

namespace NeonSidekick.Tests;

/// <summary>
/// The draft row's clear button (2026-12-05, the user's ask): a dim ✕ before the ☺ (or in its place without it) while there's a draft,
/// laid out, hit and drawn again as the draft comes and goes; and both buttons on a reply's live row (<see cref="ScreenPane.LiveRow"/>).
/// </summary>
public partial class ScreenPaneTests
{
    /// <summary>
    /// Both on with a draft: ✕ in column 36 and ☺ in 38 of 40, a blank between and the last column empty; the draft wraps four cells
    /// narrower (33, not 37). Alone, the ✕ takes the ☺'s column 38; with an empty draft there's no ✕ and the ☺ stays at 38.
    /// </summary>
    [Fact]
    public void ClearButton_BeforeTheEmojiButton_OnlyWithADraft_AndTheWrapIsFourCellsNarrower()
    {
        bool emoji = true;
        using var pane = Pane();
        pane.EmojiButton = () => emoji;
        pane.ClearButton = () => true;
        pane.Show();
        Assert.Contains(InputLine.PromptGlyph + new string(' ', 36) + ScreenPane.EmojiGlyph + "\n", Output);   // empty: the ☺ alone
        Assert.DoesNotContain(ScreenPane.ClearGlyph, Output);

        int mark = Output.Length;
        pane.ShowInput("hi", 2);
        Assert.Contains(InputLine.PromptGlyph + "hi" + new string(' ', 32) + ScreenPane.ClearGlyph + " " + ScreenPane.EmojiGlyph + "\n", Output[mark..]);

        string wraps = new('x', 34);   // one row with the ☺ alone (35 cells), two with both buttons (33)
        mark = Output.Length;
        pane.ShowInput(wraps, wraps.Length);
        Assert.Contains(InputLine.PromptGlyph + new string('x', 33) + " " + ScreenPane.ClearGlyph + " " + ScreenPane.EmojiGlyph + "\n" + InputLine.ContinuationIndent + "x\n", Output[mark..]);

        emoji = false;
        mark = Output.Length;
        pane.ShowInput("hi!", 3);
        Assert.Contains(InputLine.PromptGlyph + "hi!" + new string(' ', 33) + ScreenPane.ClearGlyph + "\n", Output[mark..]);
        Assert.DoesNotContain(ScreenPane.EmojiGlyph, Output[mark..]);
    }

    /// <summary>
    /// The ✕ comes with the first character and goes with the last, each a redraw (the in-place rewrite never touches the buttons' cells);
    /// typing on under a shown ✕ rewrites in place, the ✕ not written again.
    /// </summary>
    [Fact]
    public void ClearButton_ComesAndGoesWithTheDraft_AndStandsThroughAnInPlaceRewrite()
    {
        using var pane = Pane();
        pane.ClearButton = () => true;
        pane.Show();
        int draws = Draws;

        pane.ShowInput("h", 1);
        Assert.Equal(draws + 1, Draws);   // the empty-to-text flip
        Assert.Contains(ScreenPane.ClearGlyph, Output);

        draws = Draws;
        int mark = Output.Length;
        pane.ShowInput("hi there", 8);
        pane.ShowInput("hi", 2);
        Assert.Equal(draws, Draws);
        Assert.DoesNotContain(ScreenPane.ClearGlyph, Output[mark..]);
        Assert.Contains("hi there", Output[mark..]);

        pane.ShowInput("", 0);
        Assert.Equal(draws + 1, Draws);   // and back
        Assert.False(pane.TryHitClearButton(38, 100));
    }

    /// <summary>
    /// Beside the ☺ each button takes its glyph and its outer cell, the blank between them neither's; alone, the ✕ takes three cells
    /// as the ☺ does. No draft, no hit.
    /// </summary>
    [Fact]
    public void TryHitClearButton_OnItsGlyph_TheBlankBetweenIsNeithers()
    {
        bool emoji = true;
        using var pane = PaneWithDraft(100, "hi", 2);
        pane.EmojiButton = () => emoji;
        pane.ClearButton = () => true;
        pane.ShowInput("hi!", 3);   // laid out again with the buttons

        Assert.True(pane.TryHitClearButton(35, 100));
        Assert.True(pane.TryHitClearButton(36, 100));
        Assert.False(pane.TryHitClearButton(37, 100));   // the blank between
        Assert.False(pane.TryHitEmojiButton(37, 100));
        Assert.True(pane.TryHitEmojiButton(38, 100));
        Assert.True(pane.TryHitEmojiButton(39, 100));
        Assert.False(pane.TryHitClearButton(34, 100));
        Assert.False(pane.TryHitClearButton(36, 101));   // the rule under the row

        emoji = false;
        pane.ShowInput("hi", 2);
        Assert.True(pane.TryHitClearButton(37, 100));
        Assert.True(pane.TryHitClearButton(38, 100));
        Assert.True(pane.TryHitClearButton(39, 100));
        Assert.False(pane.TryHitClearButton(36, 100));
        Assert.False(pane.TryHitEmojiButton(38, 100));

        pane.ShowInput("", 0);
        Assert.False(pane.TryHitClearButton(38, 100));
    }

    /// <summary>
    /// A spinner hides both buttons without a live row (a slash command's wait: no dead button); with the reply's live row
    /// (2026-12-05, Item #1) they're drawn and hit as at the idle line.
    /// </summary>
    [Fact]
    public void TheButtons_UnderASpinner_ShowOnlyOnTheLiveRow()
    {
        bool live = false;
        using var pane = PaneWithDraft(100, "hi", 2);
        pane.EmojiButton = () => true;
        pane.ClearButton = () => true;
        pane.LiveRow = () => live;
        pane.ShowInput("hi!", 3);

        using (pane.BeginBusy("thinking"))
        {
            Assert.False(pane.TryHitEmojiButton(38, 100));
            Assert.False(pane.TryHitClearButton(36, 100));
        }

        live = true;
        using (pane.BeginBusy("thinking"))
        {
            Assert.True(pane.TryHitEmojiButton(38, 100));
            Assert.True(pane.TryHitClearButton(36, 100));
        }
    }

    /// <summary>
    /// <see cref="ScreenPane.RefreshInputButtons"/> under a spinner (2026-12-05: the watch's live row coming up): the row laid out again
    /// with the ☺ once it applies, one redraw; asked again with nothing changed, nothing.
    /// </summary>
    [Fact]
    public void RefreshInputButtons_RedrawsWhenTheLiveRowComes_AndNothingWhenNothingChanged()
    {
        bool live = false;
        using var pane = Pane();
        pane.EmojiButton = () => true;
        pane.LiveRow = () => live;
        pane.Show();

        using (pane.BeginBusy("thinking"))
        {
            int draws = Draws;
            pane.RefreshInputButtons();
            Assert.Equal(draws, Draws);   // nothing changed

            live = true;
            int mark = Output.Length;
            pane.RefreshInputButtons();
            Assert.Equal(draws + 1, Draws);
            Assert.Contains(ScreenPane.EmojiGlyph, Output[mark..]);

            pane.RefreshInputButtons();
            Assert.Equal(draws + 1, Draws);
        }
    }

    /// <summary>
    /// A narrow window: the ✕ gives way before the ☺ does (16 columns: 13 cells, the ☺'s 2 leave the 10 a draft keeps, both's 4 would
    /// not).
    /// </summary>
    [Fact]
    public void ANarrowWindow_DropsTheClearButtonFirst()
    {
        _console.Profile.Width = 16;
        using var pane = Pane();
        pane.EmojiButton = () => true;
        pane.ClearButton = () => true;
        pane.Show();
        int mark = Output.Length;
        pane.ShowInput("hi", 2);

        Assert.Contains("hi", Output[mark..]);   // rewritten in place: the buttons as they were, the ☺ alone
        Assert.Contains(ScreenPane.EmojiGlyph, Output);
        Assert.DoesNotContain(ScreenPane.ClearGlyph, Output);

        _console.Profile.Width = 17;
        mark = Output.Length;
        _time.Advance(ScreenPane.Tick);
        pane.ShowInput("hi!", 3);
        Assert.Contains(ScreenPane.ClearGlyph + " " + ScreenPane.EmojiGlyph, Output[mark..]);
    }

    /// <summary>The ✕ after a narrowing, before the tick, is hit where it is drawn, then where the tick draws it (as the ☺, review P7-8).</summary>
    [Fact]
    public void TheClearButton_AfterANarrowing_IsHitWhereItIsDrawn()
    {
        using var pane = PaneWithDraft(100, "hi", 2);
        pane.ClearButton = () => true;
        pane.ShowInput("hi!", 3);
        Assert.True(pane.TryHitClearButton(38, 100));

        _console.Profile.Width = 30;
        Assert.True(pane.TryHitClearButton(38, 100));
        Assert.False(pane.TryHitClearButton(28, 100));

        _time.Advance(ScreenPane.Tick);
        Assert.True(pane.TryHitClearButton(28, 100));
        Assert.False(pane.TryHitClearButton(38, 100));
    }
}

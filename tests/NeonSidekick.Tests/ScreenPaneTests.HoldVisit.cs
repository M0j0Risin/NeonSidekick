using NeonSidekick.UI;
using Spectre.Console;
using Xunit;

namespace NeonSidekick.Tests;

// One visit across panes (2026-11-29, the user's ask: /usage's History and Thinking asked their questions at their own height).
public partial class ScreenPaneTests
{
    private static Markup Rows(int count) => new(string.Join('\n', Enumerable.Range(1, count).Select(i => "row " + i)));

    [Fact]
    public void HoldVisit_KeepsTheHeight_AcrossAClose_WithNoFrameBetween()
    {
        _console.Profile.Height = 30;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Show();
        using (pane.HoldVisit())
        {
            pane.ShowOverlay(Rows(12), "hint", close: true);
            int tall = pane.HeldFloor;
            Assert.True(tall >= 12, tall.ToString(System.Globalization.CultureInfo.InvariantCulture));
            int mark = Output.Length;

            pane.CloseOverlay();

            Assert.Equal(mark, Output.Length);   // no frame of the bare input line
            Assert.Equal(tall, pane.HeldFloor);
            pane.ShowOverlay(Rows(2), "yes or no", close: true);
            Assert.Equal(tall, pane.HeldFloor);   // the question at the visit's height
            pane.CloseOverlay();
        }

        Assert.Equal(0, pane.HeldFloor);
        Assert.False(pane.OverlayOpen);
        Assert.Contains("idle", Output);   // the input line drawn again at the hold's end
    }

    [Fact]
    public void WithoutAHold_ACloseEndsTheVisit_AndAShortPaneStartsFromItsOwnHeight()
    {
        _console.Profile.Height = 30;
        using var pane = Pane();
        pane.Show();
        pane.ShowOverlay(Rows(12), "hint", close: true);
        int tall = pane.HeldFloor;

        pane.CloseOverlay();
        pane.ShowOverlay(Rows(2), "yes or no", close: true);

        Assert.True(pane.HeldFloor < tall);
    }

    [Fact]
    public void HoldVisit_AHeightChange_SetsTheFloorAfresh_AndNestedHoldsShareTheOuter()
    {
        _console.Profile.Height = 30;
        using var pane = Pane();
        pane.Show();
        var outer = pane.HoldVisit();
        var inner = pane.HoldVisit();
        pane.ShowOverlay(Rows(12), "hint", close: true);
        inner.Dispose();
        pane.CloseOverlay();
        Assert.True(pane.HeldFloor >= 12);   // the outer hold still stands

        _console.Profile.Height = 20;
        _time.Advance(ScreenPane.Tick);
        Assert.Equal(0, pane.HeldFloor);
        outer.Dispose();
        outer.Dispose();   // twice is harmless
    }

    // ── keepShown (2026-12-20, the user's ask: /webui's reset question opened short and a notice between its panes drew the bare input line) ──

    /// <summary>
    /// Under a keepShown hold a closed pane stays drawn but is no open pane: a line written after the close draws above it, never the bare input
    /// line; no mark, no dismissal and no chord reach it; the hold's end draws the input line.
    /// </summary>
    [Fact]
    public void HoldVisit_KeepShown_LeavesAClosedPaneDrawn_ButNotOpen()
    {
        _console.Profile.Height = 30;
        using var pane = Pane();
        pane.Hint = () => "idle";
        pane.Show();
        using (pane.HoldVisit(keepShown: true))
        {
            pane.ShowOverlay(Rows(12), "hint", close: true);
            int tall = pane.HeldFloor;
            pane.CloseOverlay();

            Assert.False(pane.OverlayOpen);
            Assert.False(pane.CurrentOverlay.IsSome);
            pane.Dismiss();
            Assert.False(pane.Dismissed);
            Assert.True(pane.Chord("/log"));   // nothing to close: the reader carries on
            Assert.Null(pane.TakeDismissChord());

            int mark = _console.Output.Length;
            pane.Write(new Markup("(kept)\n"));
            string after = _console.Output[mark..];
            Assert.Contains("(kept)", after);
            Assert.Contains("row 12", after);    // the kept pane drawn again under the line
            Assert.DoesNotContain("idle", after);  // no bare input line
            Assert.Equal(tall, pane.HeldFloor);

            pane.ShowOverlay(Rows(2), "yes or no", close: true);
            Assert.True(pane.OverlayOpen);
            Assert.Equal(tall, pane.HeldFloor);   // the question at the visit's height
            pane.CloseOverlay();
        }

        Assert.False(pane.OverlayOpen);
        Assert.Equal(0, pane.HeldFloor);
        Assert.Contains("idle", _console.Output[^400..]);   // the input line at the hold's end
    }

    /// <summary>
    /// Begun over an open pane (/settings under Alt+W), the hold takes that pane: a pane opened in the visit finds nothing under it, keeps its own
    /// height through its close, and the hold's end hands the first pane back at its own floor.
    /// </summary>
    [Fact]
    public void HoldVisit_KeepShown_OverAnOpenPane_HandsItBackAtItsOwnFloor()
    {
        _console.Profile.Height = 40;
        using var pane = Pane();
        pane.Show();
        pane.ShowOverlay(Rows(4), "settings", close: true);
        int settingsFloor = pane.HeldFloor;
        using (pane.HoldVisit(keepShown: true))
        {
            Assert.False(pane.CurrentOverlay.IsSome);   // the visit's pane finds nothing to hand back
            pane.ShowOverlay(Rows(20), "webui", close: true);
            int tall = pane.HeldFloor;
            Assert.True(tall > settingsFloor);
            pane.RestoreOverlay(default);   // the visit's pane closing as InfoPane closes, with nothing under it
            Assert.Equal(tall, pane.HeldFloor);
            Assert.False(pane.OverlayOpen);
        }

        Assert.True(pane.OverlayOpen);   // /settings again
        Assert.Equal(settingsFloor, pane.HeldFloor);
        Assert.Contains("row 4", _console.Output[^600..]);
    }

    /// <summary>
    /// A chord pressed in the visit's pane outlives the close, so the visit's loop backs out; at the end it passes on to the pane under the visit,
    /// or, with none, is cleared for the screen to run. A double-click's dismissal closes the one pane, as ever.
    /// </summary>
    [Fact]
    public void HoldVisit_KeepShown_AChordOutlivesTheClose_ADoubleClickDoesNot()
    {
        _console.Profile.Height = 30;
        using var pane = Pane();
        pane.Show();
        using (pane.HoldVisit(keepShown: true))
        {
            pane.ShowOverlay(Rows(6), "webui", close: true);
            pane.Dismiss();
            pane.CloseOverlay();
            Assert.False(pane.Dismissed);   // a double-click's: this pane alone

            pane.ShowOverlay(Rows(2), "question", close: true);
            Assert.False(pane.Chord("/log"));
            pane.CloseOverlay();
            Assert.True(pane.DismissedByChord);   // the loop sees it and returns
        }

        Assert.False(pane.Dismissed);   // nothing under the visit: cleared, and the screen runs the chord
        Assert.Equal("/log", pane.TakeDismissChord());

        pane.ShowOverlay(Rows(4), "settings", close: true);
        using (pane.HoldVisit(keepShown: true))
        {
            pane.ShowOverlay(Rows(6), "webui", close: true);
            Assert.False(pane.Chord("/log"));
            pane.CloseOverlay();
        }

        Assert.True(pane.DismissedByChord);   // passed on to /settings, which backs out in turn
        Assert.True(pane.OverlayOpen);
    }

    /// <summary>A keepShown hold inside a plain one: the kept pane goes with the keepShown hold, the height with the outer hold.</summary>
    [Fact]
    public void HoldVisit_KeepShown_InsideAPlainHold_TheKeptPaneGoesFirst_TheHeightLast()
    {
        _console.Profile.Height = 30;
        using var pane = Pane();
        pane.Show();
        var outer = pane.HoldVisit();
        var inner = pane.HoldVisit(keepShown: true);
        pane.ShowOverlay(Rows(12), "hint", close: true);
        int tall = pane.HeldFloor;
        pane.CloseOverlay();
        Assert.False(pane.OverlayOpen);
        inner.Dispose();
        Assert.False(pane.OverlayOpen);
        Assert.Equal(tall, pane.HeldFloor);   // the plain hold still holds the height
        outer.Dispose();
        Assert.Equal(0, pane.HeldFloor);
    }
}

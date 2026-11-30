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
}

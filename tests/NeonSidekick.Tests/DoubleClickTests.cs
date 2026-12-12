using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

public class DoubleClickTests
{
    private readonly ManualTimeProvider _time = new();

    [Fact]
    public void TheIntervalIsHalfASecond()
    {
        Assert.Equal(TimeSpan.FromMilliseconds(500), DoubleClick.Interval);
    }

    [Fact]
    public void ASecondClickOnTheSameRow_WithinTheInterval_IsThePair_AndSpendsIt()
    {
        var clicks = new DoubleClick(_time);

        Assert.False(clicks.Second(3));
        _time.Advance(TimeSpan.FromMilliseconds(499));
        Assert.True(clicks.Second(3));

        // Spent: a third click is a first again, the fourth its pair.
        Assert.False(clicks.Second(3));
        Assert.True(clicks.Second(3));
    }

    [Fact]
    public void ASecondClick_AtTheInterval_StillPairs_PastIt_IsAFirstAgain()
    {
        var clicks = new DoubleClick(_time);

        Assert.False(clicks.Second(1));
        _time.Advance(DoubleClick.Interval);
        Assert.True(clicks.Second(1));

        Assert.False(clicks.Second(1));
        _time.Advance(DoubleClick.Interval + TimeSpan.FromMilliseconds(1));
        Assert.False(clicks.Second(1));            // too late: this one is the new first
        Assert.True(clicks.Second(1));             // and this its pair, straight away
    }

    [Fact]
    public void AClickOnAnotherRow_StartsOver_FromThatRow()
    {
        var clicks = new DoubleClick(_time);

        Assert.False(clicks.Second(0));
        Assert.False(clicks.Second(2));            // another row: a first, measured from here
        _time.Advance(TimeSpan.FromMilliseconds(100));
        Assert.False(clicks.Second(0));            // back on the old row: a first again, not the pair of the very first
        Assert.True(clicks.Second(0));
    }

    [Fact]
    public void Reset_ForgetsTheFirstClick()
    {
        var clicks = new DoubleClick(_time);

        Assert.False(clicks.Second(5));
        clicks.Reset();
        Assert.False(clicks.Second(5));
        Assert.True(clicks.Second(5));
    }

    [Fact]
    public void NeedsAClock()
    {
        Assert.Throws<ArgumentNullException>(() => new DoubleClick(null!));
    }

    // ── Paired by press time (2026-12-11, the user's report: a fast pair on 📥 missed while downloads ran) ──

    /// <summary>Two clicks pressed 200 ms apart pair even when the second is handled 900 ms after the first, the input loop busy.</summary>
    [Fact]
    public void APairPressedClose_HandledLate_StillPairs()
    {
        _time.Advance(TimeSpan.FromSeconds(1));   // a stamp of 0 is no stamp
        var clicks = new DoubleClick(_time);
        long first = _time.GetTimestamp();
        Assert.False(clicks.Second(7, first));
        long second = first + TimeSpan.FromMilliseconds(200).Ticks;   // the manual clock counts ticks
        _time.Advance(TimeSpan.FromMilliseconds(900));
        Assert.True(clicks.Second(7, second));
    }

    /// <summary>Two clicks pressed 600 ms apart are two firsts, however quickly they're handled.</summary>
    [Fact]
    public void APairPressedApart_IsTwoFirsts()
    {
        _time.Advance(TimeSpan.FromSeconds(1));   // a stamp of 0 is no stamp
        var clicks = new DoubleClick(_time);
        long first = _time.GetTimestamp();
        _time.Advance(TimeSpan.FromMilliseconds(600));
        Assert.False(clicks.Second(7, first));
        Assert.False(clicks.Second(7, first + TimeSpan.FromMilliseconds(600).Ticks));
    }

    /// <summary>A click with no stamp (scripted) or one from the future (another clock's) is taken as pressed now.</summary>
    [Fact]
    public void NoStamp_OrALaterOne_IsNow()
    {
        var clicks = new DoubleClick(_time);
        Assert.False(clicks.Second(2, 0));
        _time.Advance(TimeSpan.FromMilliseconds(300));
        Assert.True(clicks.Second(2, _time.GetTimestamp() + TimeSpan.FromDays(1).Ticks));   // read as now: 300 ms after the first

        Assert.False(clicks.Second(2, _time.GetTimestamp() + TimeSpan.FromDays(1).Ticks));
        _time.Advance(TimeSpan.FromMilliseconds(600));
        Assert.False(clicks.Second(2, 0));   // now: 600 ms after, a first again
    }
}

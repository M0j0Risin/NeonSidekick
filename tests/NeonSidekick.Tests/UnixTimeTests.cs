using NeonSidekick.Platform;

namespace NeonSidekick.Tests;

/// <summary>Unix times and waits read from a server never throw (2026-12-13, review #5, #10, #14): null, zero or the edge instead.</summary>
public sealed class UnixTimeTests
{
    [Fact]
    public void FromSeconds_AndMilliseconds_HoldToDateTimeOffsetsRange()
    {
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1_790_788_800), UnixTime.FromSeconds(1_790_788_800));
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(253_402_300_799), UnixTime.FromSeconds(253_402_300_799));
        Assert.Null(UnixTime.FromSeconds(253_402_300_800));
        Assert.Null(UnixTime.FromSeconds(1_790_788_800_000));   // milliseconds read as seconds
        Assert.Null(UnixTime.FromSeconds(0));
        Assert.Null(UnixTime.FromSeconds(-5));
        Assert.Null(UnixTime.FromSeconds(long.MaxValue));

        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(1_800_050_000_000), UnixTime.FromMilliseconds(1_800_050_000_000));
        Assert.Equal(DateTimeOffset.MaxValue.ToUnixTimeMilliseconds(), UnixTime.FromMilliseconds(253_402_300_799_999)!.Value.ToUnixTimeMilliseconds());
        Assert.Null(UnixTime.FromMilliseconds(253_402_300_800_000));
        Assert.Null(UnixTime.FromMilliseconds(99_999_999_999_999_999));
        Assert.Null(UnixTime.FromMilliseconds(0));
    }

    [Fact]
    public void Seconds_IsNullForNonNumbers_ZeroBelow_AndTheMaxAbove()
    {
        Assert.Equal(TimeSpan.FromSeconds(2.5), UnixTime.Seconds(2.5));
        Assert.Null(UnixTime.Seconds(double.NaN));
        Assert.Null(UnixTime.Seconds(double.PositiveInfinity));
        Assert.Null(UnixTime.Seconds(double.NegativeInfinity));
        Assert.Equal(TimeSpan.Zero, UnixTime.Seconds(-3));
        Assert.Equal(TimeSpan.MaxValue, UnixTime.Seconds(1e30));
        Assert.Equal(TimeSpan.MaxValue, UnixTime.Seconds(TimeSpan.MaxValue.TotalSeconds));
    }
}

using NeonSidekick.Shell;

namespace NeonSidekick.Tests;

/// <summary>
/// The shell job's caps as data (2026-11-30, the shell sandboxing plan's §1): 1,024 processes, 75% of the memory the app may use, the notice
/// 64 MiB under the cap, and no memory cap at all when the figure is unreadable or tiny, never a cap of 0 that would fail every allocation.
/// </summary>
public sealed class ShellJobLimitsTests
{
    private const long GiB = 1L << 30;
    private const long MiB = 1L << 20;

    [Fact]
    public void AnUnreadableOrTinyFigure_SetsNoMemoryCap()
    {
        foreach (long bytes in new[] { 0L, -1L, 512 * MiB })
        {
            var limits = ShellJobLimits.For(bytes);
            Assert.Equal(ShellJobLimits.ProcessCap, limits.ActiveProcessLimit);
            Assert.Null(limits.JobMemoryBytes);
            Assert.Null(limits.MemoryNoticeBytes);
            Assert.Equal(0u, limits.LimitFlags & ShellJobLimits.LimitJobMemory);
        }
    }

    [Theory]
    [InlineData(2L)]
    [InlineData(64L)]
    public void TheCap_IsThreeQuarters_AndTheNoticeSitsJustUnderIt(long gib)
    {
        var limits = ShellJobLimits.For(gib * GiB);
        Assert.Equal((ulong)(gib * GiB / 4 * 3), limits.JobMemoryBytes);
        Assert.Equal(limits.JobMemoryBytes - ShellJobLimits.NoticeMarginBytes, limits.MemoryNoticeBytes);
        Assert.True(limits.MemoryNoticeBytes < limits.JobMemoryBytes);
        Assert.Equal(ShellJobLimits.LimitJobMemory, limits.LimitFlags & ShellJobLimits.LimitJobMemory);
    }

    /// <summary>A figure that isn't whole pages (the GC's often isn't): the cap rounds down to whole pages, as Windows would store it (2026-12-01).</summary>
    [Fact]
    public void TheCap_IsWholePages()
    {
        long odd = 63 * GiB + 12_345;   // the user's PC reads about 63 GiB
        var limits = ShellJobLimits.For(odd);
        Assert.Equal(0UL, limits.JobMemoryBytes!.Value % ShellJobLimits.PageBytes);
        Assert.True((ulong)odd / 4 * 3 - limits.JobMemoryBytes.Value < ShellJobLimits.PageBytes);
    }

    [Fact]
    public void TheFlags_HoldTheKillAndTheCaps_AndNeverABreakaway()
    {
        var limits = ShellJobLimits.For(16 * GiB);
        Assert.Equal(ShellJobLimits.KillOnJobClose | ShellJobLimits.LimitActiveProcess | ShellJobLimits.LimitJobMemory, limits.LimitFlags);
        Assert.Equal(0u, limits.LimitFlags & (ShellJobLimits.LimitBreakawayOk | ShellJobLimits.LimitSilentBreakawayOk));
        Assert.Equal(1024u, ShellJobLimits.ProcessCap);
    }

    [Fact]
    public void TheUiLimits_RideOnlyWhenAsked()
    {
        Assert.False(ShellJobLimits.For(16 * GiB).UiLimits);
        Assert.True(ShellJobLimits.For(16 * GiB, uiLimits: true).UiLimits);
        Assert.True(ShellJobLimits.For(0, uiLimits: true).UiLimits);
    }
}

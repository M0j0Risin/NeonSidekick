namespace NeonSidekick.Platform;

/// <summary>
/// Unix times and waits read from a server, made safe (2026-12-13, review #5, #10, #14): <see cref="DateTimeOffset.FromUnixTimeSeconds"/> and
/// <see cref="TimeSpan.FromSeconds(double)"/> throw past their range, and a reset in milliseconds read as seconds, a NaN or a 1e30 wait failed a
/// turn or a retry. Each gives null (or the edge) instead. Pure.
/// </summary>
public static class UnixTime
{
    /// <summary>9999-12-31T23:59:59Z, the last second <see cref="DateTimeOffset"/> holds.</summary>
    private const long MaxSeconds = 253_402_300_799;

    /// <summary>The same instant in milliseconds.</summary>
    private const long MaxMilliseconds = MaxSeconds * 1000 + 999;

    /// <summary>A whole second below <see cref="TimeSpan.MaxValue"/>'s, so <see cref="TimeSpan.FromSeconds(double)"/> never rounds past it.</summary>
    private const double MaxWaitSeconds = 922_337_203_684;

    /// <summary>The instant <paramref name="seconds"/> after the epoch; null when not positive or past <see cref="DateTimeOffset.MaxValue"/>.</summary>
    public static DateTimeOffset? FromSeconds(long seconds) => seconds is > 0 and <= MaxSeconds ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null;

    /// <summary>The instant <paramref name="milliseconds"/> after the epoch; null when not positive or past <see cref="DateTimeOffset.MaxValue"/>.</summary>
    public static DateTimeOffset? FromMilliseconds(long milliseconds) =>
        milliseconds is > 0 and <= MaxMilliseconds ? DateTimeOffset.FromUnixTimeMilliseconds(milliseconds) : null;

    /// <summary>A wait of <paramref name="seconds"/>: null when not a finite number, zero when not positive, <see cref="TimeSpan.MaxValue"/> past it.</summary>
    public static TimeSpan? Seconds(double seconds) =>
        !double.IsFinite(seconds) ? null
        : seconds <= 0 ? TimeSpan.Zero
        : seconds >= MaxWaitSeconds ? TimeSpan.MaxValue
        : TimeSpan.FromSeconds(seconds);
}

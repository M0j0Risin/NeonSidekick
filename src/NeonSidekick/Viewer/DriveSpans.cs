namespace NeonSidekick.Viewer;

/// <summary>
/// When the model has driven the window (2026-12-24, shared by <see cref="BrowserRecord"/> and the Mac window): what the page did between those
/// times is the user's, and never shown. Times are milliseconds since the epoch. Changed on the window's thread, read on any: the list is replaced whole.
/// </summary>
public sealed class DriveSpans
{
    private volatile (long From, long To)[] _all = [];

    /// <summary>The spans, oldest first; one still open ends at <see cref="long.MaxValue"/>.</summary>
    public IReadOnlyList<(long From, long To)> All => _all;

    private bool Open => _all is [.., { To: long.MaxValue }];

    /// <summary>A drive begins; one already open goes on.</summary>
    public void Start(long now)
    {
        if (!Open)
        {
            _all = [.. _all, (now, long.MaxValue)];
        }
    }

    /// <summary>The open one ends; none open: nothing.</summary>
    public void Stop(long now)
    {
        if (Open)
        {
            _all = [.. _all[..^1], (_all[^1].From, now)];
        }
    }

    /// <summary>All let go: the page is the user's.</summary>
    public void Clear() => _all = [];

    /// <summary>Whether <paramref name="at"/> was in one.</summary>
    public bool Holds(long at) => Array.Exists(_all, s => at >= s.From && at <= s.To);
}

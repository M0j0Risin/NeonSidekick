namespace NeonSidekick.Downloads;

/// <summary>
/// How often a download reports its progress (2026-12-11, the user's report: during downloads, several at once especially, the app was
/// sluggish): a report every 64 KiB read, on each of a file's eight connections, came to thousands a second per file, each through the
/// row's lock and a rate sample, the same locks the 📥 item and <c>/downloads</c> read. A report goes on when <see cref="Interval"/> has passed
/// since the last, or the bytes reach the total; the loops add one more at the end (a finish, a failure, a cancel), so a row always lands on
/// its real count. One gate per loop (or per parallel download, shared under its lock); not thread-safe on its own.
/// </summary>
internal sealed class ProgressGate(TimeProvider? time = null)
{
    /// <summary>The least time between two reports.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(100);

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private long _last;
    private bool _reported;

    /// <summary>Whether a report of <paramref name="received"/> of <paramref name="total"/> is due now: the first, the total reached, or <see cref="Interval"/> since the last.</summary>
    public bool Due(long received, long? total)
    {
        long now = _time.GetTimestamp();
        if (_reported && !(total is { } whole && received >= whole) && _time.GetElapsedTime(_last, now) < Interval)
        {
            return false;
        }

        _reported = true;
        _last = now;
        return true;
    }
}

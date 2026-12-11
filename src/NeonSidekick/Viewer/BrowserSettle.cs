namespace NeonSidekick.Viewer;

/// <summary>
/// One look at the driven page while an act settles: page loads begun so far, whether it still loads, a cheap mark of its DOM, and whether a load
/// the gate holds waits on a lookup or the user (2026-12-10, review #41).
/// </summary>
public sealed record SettleLook(int Navigations, bool Loading, string Dom, bool Pending = false);

/// <summary>How an act's settling ended.</summary>
public enum SettleEnd
{
    /// <summary>The page stayed, its DOM still for <see cref="BrowserSettle.Still"/>.</summary>
    Stayed,

    /// <summary>A new page loaded and its DOM went still.</summary>
    Navigated,

    /// <summary>The wait's cap came first: the answer reads the page as it is.</summary>
    TimedOut,

    /// <summary>The page stopped answering: a dialog may be open in the window.</summary>
    NoAnswer,
}

/// <summary>
/// The wait after a click, a key, typing, a scroll or Back (2026-12-09, the twinkling-stream plan's Item #1), before the tool reads the page
/// again: looked at every <see cref="Poll"/>. A page load begun within <see cref="NavigationWindow"/> is waited for to finish and its DOM to stay
/// still <see cref="Still"/>, at most <see cref="MostAfterNavigation"/>; else the DOM alone still <see cref="Still"/>, at most
/// <see cref="MostWithout"/>. Two looks in a row that get no answer end it as <see cref="SettleEnd.NoAnswer"/>; one while a page loads is the
/// load's document going (2026-12-10, review #55). While a load the gate holds waits (a lookup, the user's answer) nothing ends it but the turn's
/// cancel, and its clocks start again once it clears (review #41: the answer said the page stayed while the question was open). Pure over
/// <see cref="TimeProvider"/>.
/// </summary>
public static class BrowserSettle
{
    public static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(250);
    public static readonly TimeSpan NavigationWindow = TimeSpan.FromMilliseconds(500);
    public static readonly TimeSpan Still = TimeSpan.FromMilliseconds(500);
    public static readonly TimeSpan MostAfterNavigation = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan MostWithout = TimeSpan.FromSeconds(3);

    /// <summary>Waits as the class says; <paramref name="navigationsBefore"/> is the drive's count before the act.</summary>
    public static async Task<SettleEnd> WaitAsync(Func<CancellationToken, Task<SettleLook?>> look, int navigationsBefore, TimeProvider time, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(look);
        ArgumentNullException.ThrowIfNull(time);
        long start = time.GetTimestamp();
        long stillSince = start;
        string? lastDom = null;
        bool navigated = false;
        bool loading = false;
        int missed = 0;
        while (true)
        {
            await Task.Delay(Poll, time, cancellationToken).ConfigureAwait(false);
            var seen = await look(cancellationToken).ConfigureAwait(false);
            if (seen is null)
            {
                if (!loading && !navigated && ++missed >= 2)
                {
                    return SettleEnd.NoAnswer;
                }

                if ((loading || navigated) && time.GetElapsedTime(start) >= MostAfterNavigation)
                {
                    return SettleEnd.TimedOut;
                }

                if (!loading && !navigated)
                {
                    continue;   // one missed look: asked again
                }

                stillSince = time.GetTimestamp();   // the page between documents: still loading
                continue;
            }

            missed = 0;
            loading = seen.Loading;
            if (seen.Pending)
            {
                // A held load waits on a lookup or the user: nothing ends the settle, and its clocks start again once it clears.
                start = stillSince = time.GetTimestamp();
                lastDom = null;
                continue;
            }

            TimeSpan elapsed = time.GetElapsedTime(start);
            navigated |= seen.Navigations > navigationsBefore;
            if (!string.Equals(seen.Dom, lastDom, StringComparison.Ordinal) || seen.Loading)
            {
                lastDom = seen.Dom;
                stillSince = time.GetTimestamp();
            }

            bool still = !seen.Loading && time.GetElapsedTime(stillSince) >= Still;
            if (navigated)
            {
                if (still)
                {
                    return SettleEnd.Navigated;
                }

                if (elapsed >= MostAfterNavigation)
                {
                    return SettleEnd.TimedOut;
                }

                continue;
            }

            // No load begun yet: one may still start within the window, so the DOM alone isn't taken as settled before it passes.
            if (still && elapsed >= NavigationWindow)
            {
                return SettleEnd.Stayed;
            }

            if (elapsed >= MostWithout)
            {
                return SettleEnd.TimedOut;
            }
        }
    }
}

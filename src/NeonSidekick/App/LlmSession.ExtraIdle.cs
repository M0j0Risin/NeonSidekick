using NeonSidekick.Diagnostics;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Llm;

namespace NeonSidekick.App;

/// <summary>
/// The extra embedded servers' idle unload (2026-12-05, feature idea #27, the user's picks: both kinds of extra, the same setting). An advisor's
/// extra (<c>Advisors › Embedded mode</c> <c>multi-server</c>) and a bot's (<c>Botchat embedded mode</c> <c>multi-server</c>, kept past the chat with
/// <c>Botchat stop extra servers</c> off) each get an entry here: a <see cref="UseCount"/> every link to that server counts its requests on, and
/// a timer of its own for <c>Embedded idle unload (min)</c>, so the main model's use never keeps an extra, nor the reverse. As the main model's:
/// the fire only marks the model due and wakes the screen, whose drain (<see cref="UnloadIdleExtras"/>) checks again and stops that one extra.
/// The screen's busy check holds every extra (a turn, a load, a botchat, a Ralph loop or an audit between steps), so a bot's extra stays while
/// its chat runs. An entry ends with its server: every stop the session makes drops it, and a start of a new server replaces it, so a request
/// ending on a dead server never arms a countdown against a newer one.
/// </summary>
internal sealed partial class LlmSession
{
    /// <summary>What an extra's idle unload stopped, for the screen's line: its model id, its name and the minutes.</summary>
    public sealed record ExtraIdleDone(string ModelId, string Display, TimeSpan Idle);

    /// <summary>One extra server's count and countdown: the server's URL tells a newer server of the same model apart. Under <see cref="_idleLock"/>.</summary>
    private sealed class ExtraIdle(string modelId, Uri liveUrl)
    {
        public string ModelId { get; } = modelId;

        public Uri LiveUrl { get; } = liveUrl;

        public UseCount Use { get; set; } = new();

        public ITimer? Timer { get; set; }

        public DateTimeOffset Since { get; set; }
    }

    private readonly Dictionary<string, ExtraIdle> _extraIdle = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _extraDue = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether an extra's due waits for the drain (<see cref="UnloadPending"/> reads it too).</summary>
    private bool ExtraDuePending
    {
        get
        {
            lock (_idleLock)
            {
                return _extraDue.Count > 0;
            }
        }
    }

    /// <summary>
    /// The count a link to <paramref name="info"/>'s server counts on, the entry made (or replaced, for a new server of the same model) and the
    /// countdown armed from now: a link is a use. Safe from any thread.
    /// </summary>
    private UseCount TrackExtra(EmbeddedServerInfo info)
    {
        var span = _idleMinutes?.Invoke();
        lock (_idleLock)
        {
            if (_extraIdle.TryGetValue(info.ModelId, out var held) && held.LiveUrl == info.BaseUrl)
            {
                if (held.Use.InFlight == 0)
                {
                    ArmExtraFromNowLocked(held, span);
                }

                return held.Use;
            }

            if (held is not null)
            {
                DropExtraLocked(held);
            }

            var entry = new ExtraIdle(info.ModelId, info.BaseUrl);
            entry.Use = new UseCount(began: () => ExtraBegan(entry), ended: () => ExtraEnded(entry));
            _extraIdle[info.ModelId] = entry;
            ArmExtraFromNowLocked(entry, span);
            return entry.Use;
        }
    }

    /// <summary>
    /// The screen's drain after an extra's due, on its task: for each due model the checks again (nothing in flight, the screen not busy, the full
    /// minutes since its last use, the setting on), then that one extra stopped. A failed check re-arms from the last use; a start holding the
    /// service's gate re-arms a minute. The ones stopped.
    /// </summary>
    public IReadOnlyList<ExtraIdleDone> UnloadIdleExtras()
    {
        List<string> due;
        lock (_idleLock)
        {
            due = [.. _extraDue];
            _extraDue.Clear();
        }

        if (due.Count == 0 || _embedded is not { } embedded || _idleMinutes is not { } minutes)
        {
            return [];
        }

        var span = minutes();
        var done = new List<ExtraIdleDone>();
        foreach (string id in due)
        {
            ExtraIdle? entry;
            DateTimeOffset since;
            lock (_idleLock)
            {
                if (!_extraIdle.TryGetValue(id, out entry))
                {
                    continue;
                }

                if (span <= TimeSpan.Zero)
                {
                    DisposeExtraTimerLocked(entry);
                    continue;
                }

                // Read per entry (2026-12-06, review #4): a turn begun while an earlier extra stopped holds the rest.
                since = entry.Since;
                if (ExtrasBusy() || entry.Use.InFlight > 0 || _time.GetUtcNow() - since < span)
                {
                    RearmExtraLocked(entry, span);
                    continue;
                }
            }

            // By the entry's own address (review #4): a newer server of the model answers (null, false) and its entry is left alone below. A
            // request that begins on the old server in the instant between the check and the stop still meets a closed server: the count
            // isn't a gate.
            var (stopped, gateBusy) = embedded.StopExtra(id, entry.LiveUrl);
            lock (_idleLock)
            {
                if (gateBusy)
                {
                    if (IsCurrentExtraLocked(entry))
                    {
                        ArmExtraLocked(entry, TimeSpan.FromMinutes(1));   // another extra is loading: try again in a minute, never wait on the gate
                    }

                    continue;
                }

                DropExtraLocked(entry);   // stopped, or not running any more (a removal, a crash): either way the entry ends with it
            }

            if (stopped is not null)
            {
                DiagnosticLog.Info(Category, EmbeddedLlmText.IdleUnloadedExtraLogLine(id, span));
                done.Add(new ExtraIdleDone(id, EmbeddedModelCatalog.Find(id, embedded.Catalog)?.Display ?? id, span));
            }
        }

        return done;
    }

    /// <summary>
    /// <paramref name="owner"/> lets go of its extra servers (the service's <see cref="IEmbeddedLlm.StopExtras(ExtraOwner)"/>), the stopped ones'
    /// entries dropped with them. One another owner still holds keeps running and keeps its entry.
    /// </summary>
    public IReadOnlyList<EmbeddedServerInfo> StopExtras(ExtraOwner owner)
    {
        var stopped = _embedded?.StopExtras(owner) ?? [];
        ForgetExtras(stopped);
        return stopped;
    }

    /// <summary>The entries of <paramref name="stopped"/>'s servers dropped (by model and URL: a newer server of the model keeps its own).</summary>
    private void ForgetExtras(IReadOnlyList<EmbeddedServerInfo> stopped)
    {
        lock (_idleLock)
        {
            foreach (var info in stopped)
            {
                if (_extraIdle.TryGetValue(info.ModelId, out var entry) && entry.LiveUrl == info.BaseUrl)
                {
                    DropExtraLocked(entry);
                }
            }
        }
    }

    /// <summary>Every extra's entry dropped: the kill switch, which stops them all and says only which were starting.</summary>
    private void ForgetAllExtras()
    {
        lock (_idleLock)
        {
            foreach (var entry in _extraIdle.Values.ToList())
            {
                DropExtraLocked(entry);
            }

            _extraDue.Clear();
        }
    }

    /// <summary>The setting changed (<see cref="RearmIdle"/>): each idle extra re-armed from its own last use; off, every timer and due gone. Under the lock.</summary>
    private void RearmExtrasLocked(TimeSpan span)
    {
        foreach (var entry in _extraIdle.Values)
        {
            if (span <= TimeSpan.Zero)
            {
                DisposeExtraTimerLocked(entry);
            }
            else if (entry.Use.InFlight == 0)
            {
                RearmExtraLocked(entry, span);
            }
        }

        if (span <= TimeSpan.Zero)
        {
            _extraDue.Clear();
        }
    }

    /// <summary>The screen's work and a start in progress hold every extra (the main model's own reflection and title don't: they don't use one).</summary>
    private bool ExtrasBusy() => (_embedded?.Starting ?? false) || (_idleBusy?.Invoke() ?? false);

    /// <summary>A request on the extra began: a due that fired but wasn't drained yet is withdrawn, as the main count's does.</summary>
    private void ExtraBegan(ExtraIdle entry)
    {
        lock (_idleLock)
        {
            if (IsCurrentExtraLocked(entry))
            {
                _extraDue.Remove(entry.ModelId);
            }
        }
    }

    /// <summary>A request on the extra ended: its countdown from now, while the entry is still the model's.</summary>
    private void ExtraEnded(ExtraIdle entry)
    {
        var span = _idleMinutes?.Invoke();
        lock (_idleLock)
        {
            if (IsCurrentExtraLocked(entry))
            {
                ArmExtraFromNowLocked(entry, span);
            }
        }
    }

    private void OnExtraTimer(object? state)
    {
        if (state is not ExtraIdle entry || _idleMinutes is not { } minutes)
        {
            return;
        }

        var span = minutes();
        bool busy = entry.Use.InFlight > 0 || ExtrasBusy();
        bool wake;
        lock (_idleLock)
        {
            if (!IsCurrentExtraLocked(entry))
            {
                return;   // a fire from an entry retired since: its server is gone or replaced
            }

            if (span <= TimeSpan.Zero)
            {
                DisposeExtraTimerLocked(entry);
                return;
            }

            if (busy)
            {
                ArmExtraLocked(entry, span);   // the full minutes again from now, as the main model's
                return;
            }

            wake = _extraDue.Add(entry.ModelId);
        }

        if (wake)
        {
            _idleDue?.Invoke();
        }
    }

    private bool IsCurrentExtraLocked(ExtraIdle entry) =>
        _extraIdle.TryGetValue(entry.ModelId, out var held) && ReferenceEquals(held, entry);

    /// <summary>The countdown from now: <paramref name="span"/> the setting (null before the screen turned the unload on: nothing arms).</summary>
    private void ArmExtraFromNowLocked(ExtraIdle entry, TimeSpan? span)
    {
        entry.Since = _time.GetUtcNow();
        if (span is { } minutes && minutes > TimeSpan.Zero)
        {
            ArmExtraLocked(entry, minutes);
        }
        else
        {
            DisposeExtraTimerLocked(entry);
        }
    }

    /// <summary>The countdown from the last use, never from now (a changed setting, a failed check).</summary>
    private void RearmExtraLocked(ExtraIdle entry, TimeSpan span)
    {
        if (entry.Since == default)
        {
            entry.Since = _time.GetUtcNow();
        }

        var left = span - (_time.GetUtcNow() - entry.Since);
        ArmExtraLocked(entry, left > TimeSpan.Zero ? left : TimeSpan.FromTicks(1));
    }

    private void ArmExtraLocked(ExtraIdle entry, TimeSpan due)
    {
        entry.Timer?.Dispose();
        entry.Timer = _time.CreateTimer(OnExtraTimer, entry, due, Timeout.InfiniteTimeSpan);
    }

    private static void DisposeExtraTimerLocked(ExtraIdle entry)
    {
        entry.Timer?.Dispose();
        entry.Timer = null;
    }

    /// <summary>An entry ended with its server: its count retired (a request ending later arms nothing), its timer and due gone.</summary>
    private void DropExtraLocked(ExtraIdle entry)
    {
        entry.Use.Retire();
        DisposeExtraTimerLocked(entry);
        if (IsCurrentExtraLocked(entry))
        {
            _extraIdle.Remove(entry.ModelId);
            _extraDue.Remove(entry.ModelId);
        }
    }
}

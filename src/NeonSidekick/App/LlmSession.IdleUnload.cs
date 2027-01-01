using NeonSidekick.Diagnostics;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Llm;
using NeonSidekick.Settings;

namespace NeonSidekick.App;

/// <summary>
/// The embedded model's idle unload (2026-11-16, plan lucid-roaming-lantern #44, the user's ask). The main client, and each link to the main
/// host's own server, count their requests on the connection's one <see cref="UseCount"/>; when the last ends (or a load ends, or a hold
/// ends) a <see cref="TimeProvider"/> timer is armed for <c>Embedded idle sleep</c> (<i>Embedded idle unload</i> until 2027-01-01, and in the code still). Its fire, with nothing in flight, no load, no
/// reflection or title and the screen not busy, sets a due flag and wakes the screen (<see cref="UseIdleUnload"/>'s <c>due</c>), whose
/// drain asks <see cref="UnloadIfIdle"/>: the checks again, the setting and the idle time, then the stop. Never a stop from the timer's
/// thread: <c>Stop</c> waits behind a load. A busy fire re-arms the full minutes from then. A model parked behind another server
/// (<c>Model › One local model</c> off) is unloaded by the same rule, only stopped; extra servers stayed until 2026-12-05, when each got a clock of
/// its own by the same rule (<c>LlmSession.ExtraIdle.cs</c>, feature idea #27). The main server's own crash
/// (<see cref="IEmbeddedLlm.MainExited"/>) sets the flag's other value through the same hand-over, so the next message restarts it.
/// Headless never calls <see cref="UseIdleUnload"/>.
/// </summary>
internal sealed partial class LlmSession
{
    /// <summary>
    /// The model a main embedded connection had when it was unloaded or crashed, and the URL it connected to, for the reload (2026-11-16, #44;
    /// the URL alone since the review's #83, not a whole settings copy). <paramref name="ByKey"/>: put to sleep by Ctrl+Alt+Z (2026-12-30), so
    /// nothing but the user's next message wakes it. <paramref name="Facts"/> (2027-01-01): what <c>/usage</c> and the bars show meanwhile.
    /// </summary>
    public sealed record IdleUnload(string LlmUrl, EmbeddedModel Model, bool ByKey = false, SleepFacts? Facts = null);

    /// <summary>
    /// The last load's figures, kept while the model sleeps (2027-01-01, the user's ask: <c>/usage</c> › Context lost its whole meter): the window, the
    /// KV cache it ran with, the last counted request, and the settings they belong to. For display only: a wake may get another window under
    /// <c>fit</c>, so whatever decides (compaction, the turn guard) still reads <see cref="ContextLength"/>.
    /// </summary>
    public sealed record SleepFacts(ContextLength? Window, KvChoice? Kv, Assistant.CountedRequest? Counted, LoadShape Shape)
    {
        /// <summary>
        /// These facts under the settings the next load would use: as they are while nothing that shapes a load changed; else the KV cache dropped and
        /// the window only what <c>Model › Context length</c> types. The count stays: it is the conversation's, not the load's. Pure.
        /// </summary>
        public SleepFacts Under(LoadShape now)
        {
            ArgumentNullException.ThrowIfNull(now);
            return Shape == now ? this : new SleepFacts(now.TypedWindow, null, Counted, now);
        }
    }

    /// <summary>
    /// The settings that shape a load's window and KV cache, compared by value (2027-01-01): the fit measure's own
    /// (<see cref="EmbeddedFitSetup.Of"/>, its backend and GPU fixed here, so only settings count) and those it leaves out. Kept with the facts, never
    /// read from the session later: a failed reload has overwritten its settings by then.
    /// </summary>
    public sealed record LoadShape(EmbeddedFitSetup Setup, string Backend, string GpuLayers, int VramBudget, bool VramOnly, int ContextLength)
    {
        /// <summary>The window <c>Model › Context length</c> types; null when it types none.</summary>
        public ContextLength? TypedWindow => ContextLength > 0 ? Llm.ContextLength.Configured(ContextLength) : null;

        public static LoadShape Of(EmbeddedModel model, AppSettingsData settings)
        {
            ArgumentNullException.ThrowIfNull(settings);
            return new LoadShape(EmbeddedFitSetup.Of(model, settings, LlamaBackend.Cuda, null), settings.EmbeddedBackend, settings.EmbeddedGpuLayers,
                settings.EmbeddedVramBudget, settings.EmbeddedVramOnly, settings.LlmContextLength);
        }
    }

    /// <summary>
    /// What an idle unload stopped, for the screen's line: the model, the minutes, the server it was parked behind (null for the main one, or a
    /// parked one with nothing in front of it), and whether it is kept for the next message's reload (the review's #59).
    /// </summary>
    public sealed record IdleUnloadDone(EmbeddedModel Model, TimeSpan Idle, string? ParkedBehind, bool Reloads);

    /// <summary>The due flag's values: none, an idle unload, a crash.</summary>
    public enum UnloadDue
    {
        None,
        Idle,
        Crashed,
    }

    private readonly Lock _idleLock = new();
    private UseCount _use = new();
    private ITimer? _idleTimer;
    private Func<TimeSpan>? _idleMinutes;
    private Func<bool>? _idleBusy;
    private Action? _idleDue;
    private DateTimeOffset _idleSince;
    private int _unloadDue;
    private IdleUnload? _idleUnloaded;
    private long _idleEpoch;
    private long _idleDueAt;   // when the armed timer fires, UTC ticks; 0 = not armed. Written with the timer, read anywhere.

    /// <summary>
    /// Bumped by <see cref="ForgetIdleUnload"/> alone (2026-11-16, the review's #2): a reload reads it before its connect, and
    /// <see cref="RestoreIdleUnload"/> puts the model back only when no forget came between (a kill switch pressed during the reload stays a
    /// kill). A connect's own clearing doesn't bump it, so a failed reload still keeps the model for the next try.
    /// </summary>
    public long IdleEpoch => Interlocked.Read(ref _idleEpoch);

    /// <summary>The model unloaded by an idle unload a crash or the key, until a connect (any); null otherwise. Read from any thread.</summary>
    public IdleUnload? IdleUnloaded => Volatile.Read(ref _idleUnloaded);

    /// <summary>The model the bars and the page show: the endpoint's, else the unloaded one's (each read once, so a read mid-unload gives one or the other).</summary>
    public string? ShownModelId => Endpoint?.ModelId ?? IdleUnloaded?.Model.Id;

    /// <summary>The base URL shown beside <see cref="ShownModelId"/>: the endpoint's, else the embedded sentinel while unloaded.</summary>
    public Uri? ShownBaseUrl => Endpoint?.BaseUrl ?? (IdleUnloaded is null ? null : EmbeddedEndpoint.BaseUrl);

    /// <summary>
    /// Whether the model shown is an unloaded one (no client, an <see cref="IdleUnloaded"/>): the bars' 💤. Not the endpoint: a failed reload
    /// leaves <see cref="Endpoint"/> on the embedded sentinel, as any connect that didn't answer.
    /// </summary>
    public bool ShownUnloaded => Assistant is null && IdleUnloaded is not null;

    /// <summary>
    /// The window <c>/usage</c> and the bars show (2027-01-01): <see cref="ContextLength"/>, or the last load's while the model sleeps. Never
    /// <see cref="ContextLength"/> then: it can hold a length typed before a change.
    /// </summary>
    public ContextLength? ShownContextLength => Assistant is null && IdleUnloaded is { } kept ? kept.Facts?.Window : ContextLength;

    /// <summary>The KV cache shown beside <see cref="ShownModelId"/> (2027-01-01): the running server's, or the last load's while the model sleeps.</summary>
    public KvChoice? ShownKv => Assistant is null && IdleUnloaded is { } kept ? kept.Facts?.Kv : _embedded?.Running?.Kv;

    /// <summary>The last counted request the Context tab scales by (2027-01-01): the assistant's, or the one it had when the model went to sleep.</summary>
    public Assistant.CountedRequest? ShownCounted => Assistant is { } assistant ? assistant.LastCounted : IdleUnloaded?.Facts?.Counted;

    /// <summary>
    /// How long until the main embedded model unloads (2026-12-30, the user's ask: the lower rule counts the last minute down), parked behind another
    /// server or not; null with no countdown (the setting off, nothing loaded, the time up) and while anything is busy, when the end of that starts the full
    /// minutes again. The timer's own due, never the last use plus the minutes: a fire while busy arms again without moving the last use. Lock-free: the
    /// pane's draw reads it.
    /// </summary>
    public TimeSpan? IdleLeft
    {
        get
        {
            long due = Volatile.Read(ref _idleDueAt);
            return due == 0 || !HasIdleTarget || Busy() ? null : TimeSpan.FromTicks(due - _time.GetUtcNow().UtcTicks);
        }
    }

    /// <summary>Whether a due is waiting for the screen's drain: the idle read checks it right after arming its signal.</summary>
    public bool UnloadPending => Volatile.Read(ref _unloadDue) != (int)UnloadDue.None || ExtraDuePending;   // an extra's too (2026-12-05)

    /// <summary>
    /// The screen turns the idle unload on (once, at its start): <paramref name="minutes"/> read at every arming, <paramref name="busy"/> the
    /// screen's own work between requests, <paramref name="due"/> its wake-up (safe from any thread). The crash of the main server is marked
    /// from then on, and its error line promises the restart.
    /// </summary>
    public void UseIdleUnload(Func<TimeSpan> minutes, Func<bool> busy, Action due)
    {
        ArgumentNullException.ThrowIfNull(minutes);
        ArgumentNullException.ThrowIfNull(busy);
        ArgumentNullException.ThrowIfNull(due);
        lock (_idleLock)
        {
            _idleMinutes = minutes;
            _idleBusy = busy;
            _idleDue = due;
        }

        if (_embedded is { } embedded)
        {
            embedded.RestartsAfterCrash = true;
            embedded.MainExited -= OnMainExited;
            embedded.MainExited += OnMainExited;
        }

        IdleFromNow();
    }

    /// <summary>
    /// A countdown from now (a use's end, a hold's end, a reflection's end, a load's end): with something to unload and the setting on, the
    /// timer armed for the full minutes. Off, or nothing to unload, disposes any timer. Safe from any thread.
    /// </summary>
    public void IdleFromNow()
    {
        if (_idleMinutes is not { } minutes)
        {
            return;
        }

        var span = minutes();
        lock (_idleLock)
        {
            if (!HasIdleTarget)
            {
                DisposeIdleTimerLocked();
                return;
            }

            _idleSince = _time.GetUtcNow();
            if (span <= TimeSpan.Zero)
            {
                DisposeIdleTimerLocked();
                return;
            }

            ArmLocked(span);
        }
    }

    /// <summary>
    /// The setting changed: the countdown re-armed from the last use, never from now (2026-11-16, #44). Off disposes the timer and drops an
    /// idle due (a crash's stays). A request in flight arms at its end instead. Safe from any thread; prints nothing.
    /// </summary>
    public void RearmIdle()
    {
        if (_idleMinutes is not { } minutes)
        {
            return;
        }

        var span = minutes();
        lock (_idleLock)
        {
            RearmExtrasLocked(span);   // each extra from its own last use (2026-12-05), whatever the main model is
            if (span <= TimeSpan.Zero || !HasIdleTarget)
            {
                DisposeIdleTimerLocked();
                Interlocked.CompareExchange(ref _unloadDue, (int)UnloadDue.None, (int)UnloadDue.Idle);
                return;
            }

            if (_use.InFlight > 0)
            {
                return;
            }

            if (_idleSince == default)
            {
                _idleSince = _time.GetUtcNow();
            }

            var left = span - (_time.GetUtcNow() - _idleSince);
            ArmLocked(left > TimeSpan.Zero ? left : TimeSpan.FromTicks(1));
        }
    }

    /// <summary>Takes the due flag, leaving none: the screen's drain.</summary>
    public UnloadDue TakeUnloadDue() => (UnloadDue)Interlocked.Exchange(ref _unloadDue, (int)UnloadDue.None);

    /// <summary>
    /// Takes a crash's due alone, leaving an idle one (2026-11-16, the review's #45): the reload before a request finds a crashed server even
    /// when the idle line never drained it (a loop, a botchat, Ralph or an audit's passes run on without one).
    /// </summary>
    public bool TakeCrashDue() =>
        Interlocked.CompareExchange(ref _unloadDue, (int)UnloadDue.None, (int)UnloadDue.Crashed) == (int)UnloadDue.Crashed;

    /// <summary>
    /// The screen's drain after an idle due, on its task: the checks again (a message may have started since), the setting (it may be off
    /// now) and the idle time (a pane held the drain while another model loaded); a failed check re-arms from the last use. Then the
    /// unload: a parked model only stopped; the main one stopped and let go, kept as <see cref="IdleUnloaded"/> for the reload. Null when
    /// nothing was unloaded.
    /// <para>The server's stop (a kill and up to 5 s waiting for it) runs behind the line since 2026-12-02 (the startup-hangs plan's #5): the
    /// session's own state changes first, here, then the stop on the pool, kept as <see cref="IdleStopping"/>. Every connect waits for it first
    /// (<c>ConnectCoreAsync</c>), so a quick next message's reload never meets the old server, and the exit waits for it too.</para>
    /// </summary>
    public IdleUnloadDone? UnloadIfIdle()
    {
        if (_idleMinutes is not { } minutes || _embedded is not { } embedded)
        {
            return null;
        }

        var span = minutes();
        if (span <= TimeSpan.Zero || !HasIdleTarget)
        {
            return null;
        }

        DateTimeOffset since;
        lock (_idleLock)
        {
            since = _idleSince;   // a DateTimeOffset is two words: read under the lock that writes it (the review's #7)
        }

        if (Busy() || _time.GetUtcNow() - since < span)
        {
            RearmIdle();
            return null;
        }

        if (EmbeddedParked)
        {
            if (embedded.Running is not { } parked || EmbeddedModelCatalog.Find(parked.ModelId, embedded.Catalog) is not { } parkedModel)
            {
                return null;
            }

            lock (_idleLock)
            {
                DisposeIdleTimerLocked();
            }

            StopBehind(embedded);
            var front = Endpoint;
            DiagnosticLog.Info(Category, EmbeddedLlmText.IdleUnloadedParkedLogLine(parked.ModelId, front?.Source, span));
            return new IdleUnloadDone(parkedModel, span, front is { } behind ? ServerNameOf(behind) : null, Reloads: false);
        }

        if (Endpoint is not { } endpoint || !EmbeddedEndpoint.IsEmbedded(endpoint.BaseUrl)
            || EmbeddedModelCatalog.Find(endpoint.ModelId, embedded.Catalog) is not { } model)
        {
            return null;
        }

        LetGoMain(new IdleUnload(_configuredUrl, model), _effective);
        StopBehind(embedded);
        DiagnosticLog.Info(Category, EmbeddedLlmText.IdleUnloadedLogLine(model.Id, span));
        return new IdleUnloadDone(model, span, null, Reloads: true);
    }

    /// <summary>The idle unload's server stop in flight (2026-12-02), or a completed task; every connect and the exit wait for it.</summary>
    public Task IdleStopping => Volatile.Read(ref _idleStopping);

    private Task _idleStopping = Task.CompletedTask;

    /// <summary>The embedded server stopped on the pool, after any stop still running, its task kept as <see cref="IdleStopping"/>.</summary>
    private void StopBehind(IEmbeddedLlm embedded)
    {
        var before = IdleStopping;
        Volatile.Write(ref _idleStopping, Task.Run(async () =>
        {
            await before.ConfigureAwait(false);
            try
            {
                embedded.Stop();
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                DiagnosticLog.Warn(Category, "The idle sleep's stop failed: " + e.Message);
            }
        }));
    }

    /// <summary>
    /// The screen's drain after a crash, on its task: the main embedded endpoint's server gone, the session lets it go and keeps the model as
    /// <see cref="IdleUnloaded"/>, so the next message restarts it. Taken whatever the setting says. False when nothing was marked (a connect
    /// since, or the server is running again).
    /// </summary>
    public bool MarkCrashed()
    {
        if (_embedded is not { } embedded || embedded.Running is not null || Endpoint is not { } endpoint || !EmbeddedEndpoint.IsEmbedded(endpoint.BaseUrl)
            || EmbeddedModelCatalog.Find(endpoint.ModelId, embedded.Catalog) is not { } model)
        {
            return false;
        }

        LetGoMain(new IdleUnload(_configuredUrl, model), _effective);
        return true;
    }

    /// <summary>
    /// A reload that was cancelled or failed puts back what it held, so the next message tries again (<c>EnsureLlmAsync</c>); not when a
    /// forget came since <paramref name="epoch"/> was read (<see cref="IdleEpoch"/>) or a model is connected, nor over one put to sleep during the
    /// reload (2026-12-30, <see cref="EmbeddedAsleep"/>). Its facts go by the settings the reload tried (2027-01-01); the one put to sleep during
    /// it lacks what the cut-off load never got to, so those come from <paramref name="kept"/>.
    /// </summary>
    public void RestoreIdleUnload(IdleUnload? kept, long epoch)
    {
        if (kept is null || Assistant is not null || IdleEpoch != epoch)
        {
            return;
        }

        if (IdleUnloaded is not { } current)
        {
            var facts = kept.Facts?.Under(LoadShape.Of(kept.Model, _effective));
            Volatile.Write(ref _idleUnloaded, ReferenceEquals(facts, kept.Facts) ? kept : kept with { Facts = facts });
            return;
        }

        if (current.Facts is { } some && kept.Facts is { } before && SameModel(current.Model.Id, kept.Model.Id))
        {
            var rest = before.Under(some.Shape);
            Volatile.Write(ref _idleUnloaded, current with { Facts = some with { Window = some.Window ?? rest.Window, Kv = some.Kv ?? rest.Kv, Counted = some.Counted ?? rest.Counted } });
        }
    }

    private static bool SameModel(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The unloaded model forgotten (the kill switch over a parked model, the model removed, embedded servers turned off): the next message asks for a server; a
    /// parked model's timer and any due dropped, and the epoch bumped so a reload under way doesn't put it back.
    /// </summary>
    public void ForgetIdleUnload()
    {
        Interlocked.Increment(ref _idleEpoch);
        Volatile.Write(ref _idleUnloaded, null);
        Interlocked.Exchange(ref _unloadDue, (int)UnloadDue.None);
        lock (_idleLock)
        {
            DisposeIdleTimerLocked();
        }
    }

    /// <summary>
    /// The model Ctrl+Alt+Z keeps for the next message (2026-12-30): the one <paramref name="effective"/> names, not the endpoint's. A stopped
    /// load has no endpoint, <c>/bench missing</c> may be testing another model, and a pick is saved before its load starts. Null when the settings name
    /// another server, or no installed model.
    /// </summary>
    public EmbeddedModel? KeptAsleep(AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        return EmbeddedEndpoint.Chosen(effective) ? EmbeddedModelFor(effective.LlmModel) : null;
    }

    /// <summary>
    /// The embedded model put to sleep by the key (2026-12-30, the user's ask: as the idle unload, but at once), after <see cref="KillEmbedded"/>, on the
    /// screen's task: let go as an idle unload does, so 💤 shows and the next message loads <see cref="KeptAsleep"/> again. Null, and the session as
    /// <see cref="EmbeddedUnloaded"/> leaves it, when nothing is kept.
    /// </summary>
    public EmbeddedModel? EmbeddedAsleep(AppSettingsData effective)
    {
        if (KeptAsleep(effective) is not { } model)
        {
            EmbeddedUnloaded();
            return null;
        }

        LetGoMain(new IdleUnload(effective.LlmUrl, model, ByKey: true), effective);
        return model;
    }

    /// <summary>The model is the main embedded one or one parked behind another server: something to unload.</summary>
    private bool HasIdleTarget => _embedded?.Running is not null;

    private bool Busy() => _use.InFlight > 0 || (_embedded?.Starting ?? false) || IsLearning || IsTitling || (_idleBusy?.Invoke() ?? false);

    /// <summary>A fresh count for a new connection; a request's start drops an idle due (the turn is use), a crash's stays.</summary>
    private UseCount NewUseCount() => new(
        began: () => Interlocked.CompareExchange(ref _unloadDue, (int)UnloadDue.None, (int)UnloadDue.Idle),
        ended: IdleFromNow);

    private void OnIdleTimer(object? state)
    {
        if (_idleMinutes is not { } minutes || !ReferenceEquals(state, _use))
        {
            return;
        }

        var span = minutes();
        if (span <= TimeSpan.Zero || !HasIdleTarget)
        {
            lock (_idleLock)
            {
                if (ReferenceEquals(state, _use))
                {
                    DisposeIdleTimerLocked();   // a stale fire never disposes the new connection's timer (the review's #130)
                }
            }

            return;
        }

        if (Busy())
        {
            lock (_idleLock)
            {
                if (ReferenceEquals(state, _use))
                {
                    ArmLocked(span);   // the full minutes again from now: nothing else arms when a scope ends
                }
            }

            return;
        }

        if (Interlocked.CompareExchange(ref _unloadDue, (int)UnloadDue.Idle, (int)UnloadDue.None) == (int)UnloadDue.None)
        {
            _idleDue?.Invoke();
        }
    }

    private void OnMainExited(EmbeddedServerInfo lost)
    {
        // On the process's exit thread: only the mark and the wake-up; the screen's drain acts. A parked server's crash marks nothing.
        if (Endpoint is { } endpoint && EmbeddedEndpoint.IsEmbedded(endpoint.BaseUrl) && string.Equals(endpoint.ModelId, lost.ModelId, StringComparison.OrdinalIgnoreCase))
        {
            Interlocked.Exchange(ref _unloadDue, (int)UnloadDue.Crashed);
            _idleDue?.Invoke();
        }
    }

    private void ArmLocked(TimeSpan due)
    {
        _idleTimer?.Dispose();
        _idleTimer = _time.CreateTimer(OnIdleTimer, _use, due, Timeout.InfiniteTimeSpan);
        Volatile.Write(ref _idleDueAt, (_time.GetUtcNow() + due).UtcTicks);
    }

    private void DisposeIdleTimerLocked()
    {
        _idleTimer?.Dispose();
        _idleTimer = null;
        Volatile.Write(ref _idleDueAt, 0);
    }

    /// <summary>At every disconnect: the count retired (a request it cancelled arms nothing when it ends), the timer and any due gone.</summary>
    private void RetireIdle()
    {
        lock (_idleLock)
        {
            _use.Retire();
            _use = NewUseCount();
            DisposeIdleTimerLocked();
        }

        Interlocked.Exchange(ref _unloadDue, (int)UnloadDue.None);
    }

    /// <summary>
    /// The main embedded model let go and kept for the reload (an idle unload after its stop, a crash, the key since 2026-12-30): the client
    /// dropped, the endpoint cleared, the configured URL and the model remembered (2026-11-16, the review's #30: one block for all), with the facts
    /// of its load under <paramref name="settings"/> (2027-01-01), read before the disconnect drops them.
    /// </summary>
    private void LetGoMain(IdleUnload kept, AppSettingsData settings)
    {
        var facts = FactsOf(kept.Model, settings);
        Disconnect();
        EmbeddedServer = null;
        Endpoint = null;
        Volatile.Write(ref _idleUnloaded, kept with { Facts = facts });
    }

    /// <summary>
    /// What is known of <paramref name="model"/>'s last load (2027-01-01): the connection's while it is on it, else what an earlier sleep of it kept (the key
    /// can let it go twice), else the typed window alone (put to sleep while loading, or the settings name another model).
    /// <see cref="EmbeddedServer"/>, not the service's <c>Running</c>: a kill and a crash have cleared that already.
    /// </summary>
    private SleepFacts FactsOf(EmbeddedModel model, AppSettingsData settings)
    {
        var now = LoadShape.Of(model, settings);
        if (Assistant is { } assistant && Endpoint is { } endpoint && EmbeddedEndpoint.IsEmbedded(endpoint.BaseUrl) && SameModel(endpoint.ModelId, model.Id))
        {
            return new SleepFacts(ContextLength, EmbeddedServer?.Kv, assistant.LastCounted, LoadShape.Of(model, _effective)).Under(now);
        }

        return IdleUnloaded is { Facts: { } before } kept && SameModel(kept.Model.Id, model.Id)
            ? before.Under(now)
            : new SleepFacts(now.TypedWindow, null, null, now);
    }

    private string ServerNameOf(LlmEndpoint endpoint) => LlmServer.NameFor(endpoint.BaseUrl, ownedBy: null, SelfHostedServers.Find(_effective.LlmServers, endpoint.BaseUrl)?.Name);
}

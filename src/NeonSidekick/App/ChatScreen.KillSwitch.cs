using NeonSidekick.Diagnostics;
using NeonSidekick.EmbeddedLlm;

namespace NeonSidekick.App;

// ── The embedded model's kill switch, Ctrl+Alt+Z (2026-10-01) ─────────────

/// <summary>
/// What a kill scope holds (2026-10-14, the Web UI's Stop): <see cref="Work"/> the model's work or a loop's wait (a reply, a compact, a
/// botchat, an advisor, <c>/comfy imagine</c>, <c>/bench</c>, <c>/loop</c>), which the Web UI's Stop cancels; <see cref="Edit"/> the user's own
/// editor (<c>/draft</c>, <c>/prompts</c>); <see cref="Load"/> a connect or a model's load, which only Ctrl+C and the kill switch end.
/// </summary>
internal enum KillScopeKind
{
    Work,
    Edit,
    Load,

    /// <summary>Work beside the model's (later on 2026-10-14: a <c>/claude</c> run): the Web UI's Stop ends it, the kill switch leaves it.</summary>
    Aside,

    /// <summary>A loop's question waiting for the user (2026-12-19, Ralph's): <c>/loop kill</c> alone closes it; no model works under it.</summary>
    Ask,
}

internal sealed partial class ChatScreen
{
    /// <summary>The log line when Ctrl+Alt+Z finds no embedded model to put to sleep: another server with none left loaded behind it (Model › One local model off keeps one, 2026-11-10), none loaded, or one asleep already. Pinned.</summary>
    public const string KillSwitchIdleLog = "Ctrl+Alt+Z: no embedded model is loaded; nothing to put to sleep.";

    /// <summary>
    /// The work the model is doing now, innermost first (<see cref="KillScope"/>): a reply, a compact, a <c>/bench</c> run, a
    /// botchat's held reply, a connect or a wait. Written on the owning task, read on whatever task reads the key.
    /// </summary>
    private KillScope? _killScopes;

    /// <summary>The running <c>/botchat</c>'s ESC ladder: the kill switch ends the chat through it. Null with no chat.</summary>
    private BotEscLadder? _botLadder;

    /// <summary>How long after a first Ctrl+Alt+Z the second one puts the model to sleep (the alert shows meanwhile), as <see cref="ExitConfirmWindow"/>.</summary>
    public static readonly TimeSpan KillSwitchConfirmWindow = TimeSpan.FromSeconds(2);

    /// <summary>
    /// The kill switch's arm (later on 2026-10-01, the user's ask: two presses in a row, a safeguard against a stray one): the
    /// UTC tick until which a second Ctrl+Alt+Z puts the model to sleep, 0 = none. Written and read on whatever task reads the key.
    /// Other keys do not disarm it, as with the double Ctrl+C: the hook sees its own chord alone.
    /// </summary>
    private long _killArmedUntil;

    /// <summary>
    /// Ctrl+Alt+Z (2026-10-01, the user's ask: "immediately unload an embedded model if one is loaded; if using an external LLM
    /// server, the command will simply do nothing"; Ctrl+Alt+X until 2026-12-30), <see cref="UI.KeySource.KillSwitch"/>'s hook: on whatever task read the
    /// key — the idle line, a pane, the watch under a reply or a spinner — so it never waits for a reply, a load or a pane.
    /// With no embedded model running, loading or serving a botchat's bots, or one asleep already, it does nothing at all (a Debug line).
    /// <para>The first press only arms it: <see cref="EmbeddedLlmText.KillArmedHint"/> on the hint row for <see cref="KillSwitchConfirmWindow"/>, as an alert
    /// (<see cref="UI.ScreenPane.SetAlertHint"/>), since the standing hint is not drawn under a pane or a spinner, where the key works too.</para>
    /// <para>The second inside it puts the model to sleep (2027-01-01, the user's call: one press slept it and two unloaded it for good from 2026-12-30, which
    /// were hard to tell apart, and only the sleep was wanted; no key unloads it for good now): every embedded server is killed
    /// (<see cref="LlmSession.KillEmbedded"/>), the work using the model is cancelled as ESC would (every <see cref="KillScope"/>, a botchat, and the loop
    /// under way, whose next pass would wake it), and the session lets the model go but keeps its name (<see cref="LlmSession.EmbeddedAsleep"/>), so 💤 shows
    /// and the next message loads it, whatever <c>Embedded idle sleep</c> says — at once on the idle line, else when the cancelled work has wound down on its
    /// own task (<see cref="KillScope.Dispose"/>), so its client is never disposed under a request still unwinding. The user's own editor
    /// (<see cref="KillScopeKind.Edit"/>) stays open: stopping that wait throws away what was written, and the sleep is finished when it closes.</para>
    /// <para>A model left loaded behind another server (2026-11-11, the review: <c>Model › One local model</c> off, <see cref="LlmSession.EmbeddedParked"/>),
    /// with no extras, no start and no botchat (a parent-server bot may be on it), is stopped alone: the reply from the server in use goes on, and the notice
    /// is <see cref="EmbeddedLlmText.KilledParkedNotice"/>.</para>
    /// </summary>
    private void KillSwitch()
    {
        if (_session.Embedded is not { } embedded || !Live(embedded))
        {
            DiagnosticLog.Debug(AppCategory, KillSwitchIdleLog);
            return;
        }

        long now = _time.GetUtcNow().UtcTicks;
        if (now >= Volatile.Read(ref _killArmedUntil))
        {
            Volatile.Write(ref _killArmedUntil, now + KillSwitchConfirmWindow.Ticks);
            _pane.SetAlertHint(EmbeddedLlmText.KillArmedHint, KillSwitchConfirmWindow);
            DiagnosticLog.Debug(AppCategory, EmbeddedLlmText.KillArmedLog);
            return;
        }

        Volatile.Write(ref _killArmedUntil, 0);
        _pane.SetAlertHint(null, TimeSpan.Zero);
        if (_session.EmbeddedParked && embedded.Extras.Count == 0 && !embedded.Starting && Volatile.Read(ref _botLadder) is null)
        {
            // Nothing running uses it (2026-11-11, the review): the chat is on another server, so its work is left alone.
            _session.ForgetIdleUnload();   // the parked model's countdown goes with it
            if (_session.KillEmbedded() is not { Count: > 0 } parked)
            {
                DiagnosticLog.Debug(AppCategory, KillSwitchIdleLog);
                return;
            }

            string parkedNotice = EmbeddedLlmText.KilledParkedNotice(KilledNames(parked, embedded));
            RunOrPost(() =>
            {
                _session.EmbeddedUnloaded();
                _transcript.Notice(parkedNotice);
            });
            return;
        }

        Sleep(embedded);
    }

    /// <summary>Whether any embedded server runs or loads.</summary>
    private static bool Live(IEmbeddedLlm embedded) => embedded.Running is not null || embedded.Extras.Count > 0 || embedded.Starting;

    /// <summary>The second press: the work on the model stopped, its servers too, and the model put to sleep once that work has wound down.</summary>
    private void Sleep(IEmbeddedLlm embedded)
    {
        // The loop first: its kill is noted before any scope reads its cancel, so a press between two passes ends it too.
        var scope = KilledScope();
        if (LoopToEnd())
        {
            LoopWordNow(LoopWord.Kill);
        }

        CancelScopes();
        var ids = _session.KillEmbedded();
        if (ids.Count == 0)
        {
            DiagnosticLog.Debug(AppCategory, KillSwitchIdleLog);
            return;
        }

        var names = KilledNames(ids, embedded);
        if (Volatile.Read(ref _pendingKill) is { } pending)
        {
            pending.Add(names);   // one still winding down: a load begun since goes with it
            return;
        }

        FinishWhenDone(new PendingKill(names), scope);
    }

    /// <summary>The scope a kill is finished under, null with none. Not a question (2026-12-19): the kill doesn't cancel it, so it would hold the notice until it was answered; nor <c>/claude</c> (2026-12-31, the last-10 review's #19), which a kill leaves running.</summary>
    private KillScope? KilledScope()
    {
        var scope = Volatile.Read(ref _killScopes);
        while (scope is { Kind: KillScopeKind.Ask or KillScopeKind.Aside })
        {
            scope = scope.Outer;
        }

        return scope;
    }

    /// <summary>
    /// A kill whose servers are stopped, waiting for the work to wind down (2026-12-30, a notice alone until then): the names it stopped.
    /// </summary>
    private sealed class PendingKill(IReadOnlyList<string> names)
    {
        private IReadOnlyList<string> _names = names;

        public IReadOnlyList<string> Names => Volatile.Read(ref _names);

        /// <summary>More servers stopped before it was finished.</summary>
        public void Add(IReadOnlyList<string> more) => Volatile.Write(ref _names, [.. Names.Union(more, StringComparer.Ordinal)]);
    }

    /// <summary>The kill waiting to be finished, null with none. Written by the key's task and the screen's, read on any.</summary>
    private PendingKill? _pendingKill;

    /// <summary>Whether the embedded model is asleep by the key, or about to be (2026-12-30). Never after an idle unload: that one any message may wake.</summary>
    private bool AsleepByKey() => _session is { ShownUnloaded: true, IdleUnloaded.ByKey: true } || Volatile.Read(ref _pendingKill) is not null;

    /// <summary>
    /// A reconnect owed from a setting changed meanwhile, with the model asleep: true to drop it, the model it wakes as now the one the settings name.
    /// False when they name another server, or no installed model: that connect is made.
    /// </summary>
    private bool StaysAsleep()
    {
        var effective = _effective();
        if (!AsleepByKey() || _session.KeptAsleep(effective) is null)
        {
            return false;
        }

        if (_session.ShownUnloaded)
        {
            _session.EmbeddedAsleep(effective);
        }

        return true;
    }

    /// <summary><paramref name="kill"/> finished on the screen's task: once <paramref name="scope"/>'s work has wound down, now or at the next act with none.</summary>
    private void FinishWhenDone(PendingKill kill, KillScope? scope)
    {
        Volatile.Write(ref _pendingKill, kill);
        if (scope is null)
        {
            // Nothing of the model's running: the idle line, or a pane over it.
            RunOrPost(() => FinishKill(kill));
            return;
        }

        scope.Kill = kill;
    }

    /// <summary>The killed models' names for the notice.</summary>
    private static List<string> KilledNames(IReadOnlyList<string> ids, IEmbeddedLlm embedded) =>
        [.. ids.Select(id => EmbeddedModelCatalog.Find(id, embedded.Catalog)?.Display ?? id)];

    /// <summary>
    /// The kill's last act, on the screen's task: the session lets the embedded model go, kept asleep, and the notice. Asleep before the pending kill is
    /// cleared, so <see cref="AsleepByKey"/> never misses it between the two. With nothing a message could wake (the settings name another server, or no
    /// installed model) the notice says what does.
    /// </summary>
    private void FinishKill(PendingKill kill)
    {
        var kept = _session.EmbeddedAsleep(_effective());
        Interlocked.CompareExchange(ref _pendingKill, null, kill);
        if (kept is not null)
        {
            DiagnosticLog.Info(AppCategory, EmbeddedLlmText.AsleepLogLine(kept.Id));
        }

        _transcript.Notice(kept is not null ? EmbeddedLlmText.AsleepNotice(kept)
            : _session.Endpoint is not null ? EmbeddedLlmText.KilledParkedNotice(kill.Names) : EmbeddedLlmText.KilledNotice(kill.Names));
    }

    /// <summary>
    /// The kill switch's cancel (2026-10-14, out of <see cref="KillSwitch"/>): a running botchat ended and every scope cancelled but an
    /// <see cref="KillScopeKind.Aside"/> one (a <c>/claude</c> run doesn't use the model), a loop's question, and the user's own editor (2026-12-30). The Web
    /// UI's Stop takes its own targets (<see cref="StopTargetsNow"/>) and cancels those alone (2026-10-19).
    /// </summary>
    private void CancelScopes()
    {
        Volatile.Read(ref _botLadder)?.End();
        for (var outer = Volatile.Read(ref _killScopes); outer is not null; outer = outer.Outer)
        {
            if (outer.Kind is KillScopeKind.Work or KillScopeKind.Load)
            {
                VoiceSession.SafeCancel(outer.Cts);
            }
        }
    }

    /// <summary>
    /// What the Web UI's Stop cancels, read now (2026-10-19, the review): the running botchat's ladder and the <see cref="KillScopeKind.Work"/>
    /// and <see cref="KillScopeKind.Aside"/> scopes (never the user's own editor, never a model's load). Taken on the request's thread so a
    /// cancel that runs later on the pool never reaches work that began after the tap.
    /// </summary>
    private (BotEscLadder? Ladder, List<KillScope> Scopes) StopTargetsNow()
    {
        var scopes = new List<KillScope>();
        for (var outer = Volatile.Read(ref _killScopes); outer is not null; outer = outer.Outer)
        {
            if (outer.Kind is KillScopeKind.Work or KillScopeKind.Aside)
            {
                scopes.Add(outer);
            }
        }

        return (Volatile.Read(ref _botLadder), scopes);
    }

    /// <summary>
    /// What <c>/loop kill</c> cancels, read now (2026-12-18): every <see cref="KillScopeKind.Work"/> and <see cref="KillScopeKind.Load"/> scope (Esc
    /// cancels a load too, the Web UI's Stop doesn't) and a loop's question (<see cref="KillScopeKind.Ask"/>, 2026-12-19), never the user's editor or a
    /// <c>/claude</c> run, and never a botchat's ladder. Each is marked as Stop's are, so the turn that owns one ends as Esc ends it, and as the loop's
    /// (<see cref="KillScope.LoopKilled"/>), so a compaction before a pass doesn't go on to send it.
    /// </summary>
    private List<KillScope> LoopScopesNow()
    {
        var scopes = new List<KillScope>();
        for (var outer = Volatile.Read(ref _killScopes); outer is not null; outer = outer.Outer)
        {
            if (LoopKills(outer.Kind))
            {
                outer.WebStopped = true;
                outer.LoopKilled = true;
                scopes.Add(outer);
            }
        }

        return scopes;
    }

    private static bool LoopKills(KillScopeKind kind) => kind is KillScopeKind.Work or KillScopeKind.Load or KillScopeKind.Ask;

    /// <summary>Cancels what <see cref="StopTargetsNow"/> took: a scope already disposed (its token source too) is passed over.</summary>
    private static void CancelTargets((BotEscLadder? Ladder, List<KillScope> Scopes) targets)
    {
        targets.Ladder?.End();
        foreach (var scope in targets.Scopes)
        {
            VoiceSession.SafeCancel(scope.Cts);
        }
    }

    /// <summary>What runs now, as the Web UI's header says it: model work (Stop shows) and a model's load alone.</summary>
    private (bool Working, bool Loading) ScopesNow()
    {
        bool working = false;
        bool loading = false;
        for (var outer = Volatile.Read(ref _killScopes); outer is not null; outer = outer.Outer)
        {
            working |= outer.Kind is KillScopeKind.Work or KillScopeKind.Aside;
            loading |= outer.Kind == KillScopeKind.Load;
        }

        return (working || Volatile.Read(ref _botLadder) is not null, loading && !working);
    }

    /// <summary>Marks <paramref name="cts"/> as the model's work until the scope is disposed: the kill switch cancels it, and the Web UI's Stop as well when it is <see cref="KillScopeKind.Work"/>.</summary>
    /// <remarks>Canceled at once when a <c>/loop kill</c> was asked of the loop still under way (2026-12-19, <see cref="_loopKilled"/>).</remarks>
    private KillScope BeginKillScope(CancellationTokenSource cts, KillScopeKind kind = KillScopeKind.Work)
    {
        var scope = new KillScope(this, cts, Volatile.Read(ref _killScopes), kind);
        Interlocked.Exchange(ref _killScopes, scope);   // the fence LoopWordNow's note pairs with
        if (LoopKills(kind) && LoopKilledNow())
        {
            scope.WebStopped = true;
            scope.LoopKilled = true;
            VoiceSession.SafeCancel(cts);
        }

        return scope;
    }

    /// <summary>
    /// One piece of the model's work the kill switch cancels (2026-10-01): its token source and the scope it runs inside.
    /// Disposed on the owning task once the work has wound down (the watcher joined): the scope is popped, and a kill that
    /// landed under it is finished there (<see cref="FinishKill"/>).
    /// </summary>
    private sealed class KillScope(ChatScreen screen, CancellationTokenSource cts, KillScope? outer, KillScopeKind kind) : IDisposable
    {
        private PendingKill? _kill;

        private bool _webStopped;

        private bool _loopKilled;

        public CancellationTokenSource Cts { get; } = cts;

        /// <summary>What the scope holds (2026-10-14): whether the Web UI's Stop may cancel it.</summary>
        public KillScopeKind Kind { get; } = kind;

        public KillScope? Outer { get; } = outer;

        /// <summary>
        /// The Web UI's Stop cancelled this scope (2026-10-19, was the screen's <c>_webStopRequested</c>): the turn that owns it reads a
        /// clean end as <see cref="Interrupt.Cancel"/>, as ESC's. Set on a request's thread, read on the owning task.
        /// </summary>
        public bool WebStopped
        {
            get => Volatile.Read(ref _webStopped);
            set => Volatile.Write(ref _webStopped, value);
        }

        /// <summary><c>/loop kill</c> cancelled this scope (2026-12-19): set before the cancel, read on the owning task.</summary>
        public bool LoopKilled
        {
            get => Volatile.Read(ref _loopKilled);
            set => Volatile.Write(ref _loopKilled, value);
        }

        /// <summary>The kill that landed under this scope, set on the key's task (its notice alone until 2026-12-30).</summary>
        public PendingKill? Kill
        {
            get => Volatile.Read(ref _kill);
            set => Volatile.Write(ref _kill, value);
        }

        public void Dispose()
        {
            Volatile.Write(ref screen._killScopes, Outer);
            if (Interlocked.Exchange(ref _kill, null) is { } kill)
            {
                screen.FinishKill(kill);
            }
        }
    }
}

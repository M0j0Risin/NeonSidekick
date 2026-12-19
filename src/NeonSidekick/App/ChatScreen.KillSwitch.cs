using NeonSidekick.Diagnostics;
using NeonSidekick.EmbeddedLlm;

namespace NeonSidekick.App;

// ── The embedded model's kill switch, Ctrl+Alt+X (2026-10-01) ─────────────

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
    /// <summary>The log line when Ctrl+Alt+X finds no embedded model to unload: another server with none left loaded behind it (Model › One local model off keeps one, 2026-11-10), or none loaded. Pinned.</summary>
    public const string KillSwitchIdleLog = "Ctrl+Alt+X: no embedded model is loaded; nothing to unload.";

    /// <summary>
    /// The work the model is doing now, innermost first (<see cref="KillScope"/>): a reply, a compact, a <c>/bench</c> run, a
    /// botchat's held reply, a connect or a wait. Written on the owning task, read on whatever task reads the key.
    /// </summary>
    private KillScope? _killScopes;

    /// <summary>The running <c>/botchat</c>'s ESC ladder: the kill switch ends the chat through it. Null with no chat.</summary>
    private BotEscLadder? _botLadder;

    /// <summary>How long after a first Ctrl+Alt+X the second one unloads the model (the alert shows meanwhile), as <see cref="ExitConfirmWindow"/>.</summary>
    public static readonly TimeSpan KillSwitchConfirmWindow = TimeSpan.FromSeconds(2);

    /// <summary>
    /// The kill switch's arm (later on 2026-10-01, the user's ask: two presses in a row, a safeguard against a stray one): the
    /// UTC tick until which a second Ctrl+Alt+X unloads the model, 0 = none. Written and read on whatever task reads the key.
    /// Other keys do not disarm it, as with the double Ctrl+C: the hook sees its own chord alone.
    /// </summary>
    private long _killArmedUntil;

    /// <summary>
    /// Ctrl+Alt+X (2026-10-01, the user's ask: "immediately unload an embedded model if one is loaded; if using an external LLM
    /// server, the command will simply do nothing"), <see cref="UI.KeySource.KillSwitch"/>'s hook: on whatever task read the
    /// key — the idle line, a pane, the watch under a reply or a spinner — so it never waits for a reply, a load or a pane.
    /// With no embedded model running, loading or serving a botchat's bots it does nothing at all (a Debug line). Otherwise
    /// every embedded server is killed at once (<see cref="LlmSession.KillEmbedded"/>), the work using the model is cancelled
    /// as ESC would (every <see cref="KillScope"/>, and a botchat ended), and the session lets the model go
    /// (<see cref="LlmSession.EmbeddedUnloaded"/>) with <see cref="EmbeddedLlmText.KilledNotice"/> — at once on the idle line,
    /// else when the cancelled work has wound down on its own task (<see cref="KillScope.Dispose"/>), so its client is never
    /// disposed under a request still unwinding. The saved URL stays: <c>/server</c> loads a model again.
    /// Two presses since later that day (the user's ask: a safeguard against a stray one): the first, with a model to unload,
    /// only arms it for <see cref="KillSwitchConfirmWindow"/> and puts <see cref="EmbeddedLlmText.KillArmedHint"/> on the hint
    /// row — as an alert (<see cref="UI.ScreenPane.SetAlertHint"/>), since the standing hint is not drawn under a pane or a
    /// spinner, where the key works too; the second inside the window kills. With nothing to unload neither press arms.
    /// A model left loaded behind another server (2026-11-11, the review: <c>Model › One local model</c> off, <see cref="LlmSession.EmbeddedParked"/>),
    /// with no extras, no start and no botchat (a parent-server bot may be on it), is killed alone: the reply from the server in use goes on,
    /// and the notice is <see cref="EmbeddedLlmText.KilledParkedNotice"/>.
    /// </summary>
    private void KillSwitch()
    {
        if (_session.Embedded is not { } embedded || (embedded.Running is null && embedded.Extras.Count == 0 && !embedded.Starting && _session.IdleUnloaded is null))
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
        // An idle-unloaded model is forgotten too (2026-11-16, #44), even with nothing loaded: the next message asks for a server, as after any
        // kill, and a parked model's countdown goes with it. Its name joins the notice beside whatever else is killed (the review's #49).
        var forgotten = _session.IdleUnloaded;
        _session.ForgetIdleUnload();
        if (embedded.Running is null && embedded.Extras.Count == 0 && !embedded.Starting)
        {
            // Only the unloaded model (the review's #67): no server to stop, so no work is cancelled — a botchat or a reply on a hosted server
            // goes on. A reload under way is Starting, and is cancelled below as any load.
            DiagnosticLog.Debug(AppCategory, KillSwitchIdleLog);
            if (forgotten is not null)
            {
                RunOrPost(() => _transcript.Notice(EmbeddedLlmText.KilledNotice([forgotten.Model.Display])));
            }

            return;
        }

        if (_session.EmbeddedParked && embedded.Extras.Count == 0 && !embedded.Starting && Volatile.Read(ref _botLadder) is null)
        {
            // Nothing running uses it (2026-11-11, the review): the chat is on another server, so its work is left alone.
            var parked = _session.KillEmbedded();
            if (parked.Count == 0)
            {
                DiagnosticLog.Debug(AppCategory, KillSwitchIdleLog);
                if (forgotten is not null)
                {
                    RunOrPost(() => _transcript.Notice(EmbeddedLlmText.KilledNotice([forgotten.Model.Display])));
                }

                return;
            }

            string parkedNotice = EmbeddedLlmText.KilledParkedNotice(KilledNames(parked, embedded, forgotten));
            RunOrPost(() => FinishKill(parkedNotice));
            return;
        }

        // The work first, then the servers: a load in progress ends on its token, as Ctrl+C under its spinner ends it, rather
        // than reading the kill as a crash. The scope's notice is read only once its owner has joined the watcher this runs on.
        var scope = Volatile.Read(ref _killScopes);
        while (scope is { Kind: KillScopeKind.Ask })
        {
            scope = scope.Outer;   // a question isn't canceled (2026-12-19), so it would hold the notice until it was answered
        }

        CancelScopes(all: true);

        var ids = _session.KillEmbedded();
        if (ids.Count == 0)
        {
            DiagnosticLog.Debug(AppCategory, KillSwitchIdleLog);
            if (forgotten is not null)
            {
                RunOrPost(() => _transcript.Notice(EmbeddedLlmText.KilledNotice([forgotten.Model.Display])));
            }

            return;
        }

        string notice = EmbeddedLlmText.KilledNotice(KilledNames(ids, embedded, forgotten));
        if (scope is null)
        {
            // Nothing of the model's running: the idle line, a pane over it, or work that is not the model's (a /claude turn).
            RunOrPost(() => FinishKill(notice));
            return;
        }

        scope.Notice = notice;
    }

    /// <summary>The killed models' names for the notice, and the forgotten unloaded one's when it isn't among them (2026-11-16, the review's #49).</summary>
    private static List<string> KilledNames(IReadOnlyList<string> ids, IEmbeddedLlm embedded, LlmSession.IdleUnload? forgotten)
    {
        var names = ids.Select(id => EmbeddedModelCatalog.Find(id, embedded.Catalog)?.Display ?? id).ToList();
        if (forgotten is not null && !ids.Contains(forgotten.Model.Id, StringComparer.OrdinalIgnoreCase))
        {
            names.Add(forgotten.Model.Display);
        }

        return names;
    }

    /// <summary>The kill's last act, on the screen's task: the session lets the embedded model go, and the notice.</summary>
    private void FinishKill(string notice)
    {
        _session.EmbeddedUnloaded();
        _transcript.Notice(notice);
    }

    /// <summary>
    /// Ends a running botchat and cancels the running work (2026-10-14, out of <see cref="KillSwitch"/>): every scope but an
    /// <see cref="KillScopeKind.Aside"/> one (the kill switch unloads the model; a <c>/claude</c> run doesn't use it). True when anything was
    /// cancelled. The Web UI's Stop takes its own targets first (<see cref="StopTargetsNow"/>) and cancels those alone (2026-10-19).
    /// </summary>
    private bool CancelScopes(bool all)
    {
        bool any = false;
        if (Volatile.Read(ref _botLadder) is { } ladder)
        {
            ladder.End();
            any = true;
        }

        for (var outer = Volatile.Read(ref _killScopes); outer is not null; outer = outer.Outer)
        {
            if (all ? outer.Kind is not (KillScopeKind.Aside or KillScopeKind.Ask) : outer.Kind is KillScopeKind.Work or KillScopeKind.Aside)
            {
                VoiceSession.SafeCancel(outer.Cts);
                any = true;
            }
        }

        return any;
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
        private string? _notice;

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

        /// <summary>The kill's notice, set on the key's task when the kill landed under this scope.</summary>
        public string? Notice
        {
            get => Volatile.Read(ref _notice);
            set => Volatile.Write(ref _notice, value);
        }

        public void Dispose()
        {
            Volatile.Write(ref screen._killScopes, Outer);
            if (Interlocked.Exchange(ref _notice, null) is { } notice)
            {
                screen.FinishKill(notice);
            }
        }
    }
}

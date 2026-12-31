using NeonSidekick.Audits;
using NeonSidekick.Camera;
using NeonSidekick.Diagnostics;
using NeonSidekick.Plans;
using NeonSidekick.Timers;
using NeonSidekick.UI;
using NeonSidekick.Viewer;

namespace NeonSidekick.App;

/// <summary>
/// The lower rule's jobs group (2026-11-23, the user's ask, #17 and #18): left to right the update's marker, the loop under way (🔁 a Ralph
/// loop, 🔎 a code audit, ⟳ a <c>/loop</c>), an embedded model's download, the MCP, voice and speech setups, the ComfyUI pictures still
/// rendering, the reflection, the botchat's idle extra servers, the camera held open, the embedded model's last minute (2026-12-30), and the running processes' count — each drawn whole,
/// each with its own double-click (<see cref="LowerRuleClick"/>). The loop, the download and the pictures were the status bar's until then;
/// the setups, the reflection, the extras and the camera until 2026-11-25 (the user's ask: unchecking Status hid them, the camera too).
/// </summary>
internal sealed partial class ChatScreen
{
    /// <summary>
    /// A loop's "end after this pass" (2026-11-23, #17/#18): asked by a double-click on its item on the lower rule, read after each pass; its
    /// token ends a wait between passes at once (<see cref="DelayOrEndedAsync"/>). One per run of the loop, let go at its end. Since
    /// 2026-11-29 (the user's ask) a second double-click takes the ask back (<see cref="Toggle"/>): the state at the pass's end decides. A
    /// cancelled source can't be uncancelled, so a take-back swaps in a fresh one; the cancelled ones are kept until <see cref="Dispose"/>, as
    /// a wait may still hold an old token.
    /// </summary>
    internal sealed class PassEnd : IDisposable
    {
        private readonly object _gate = new();
        private readonly List<CancellationTokenSource> _spent = [];
        private CancellationTokenSource _cts = new();
        private bool _asked;
        private bool _disposed;

        /// <summary>Whether the end is asked now.</summary>
        public bool Asked
        {
            get
            {
                lock (_gate)
                {
                    return _asked;
                }
            }
        }

        /// <summary>The current source's token: cancelled while asked.</summary>
        public CancellationToken Token
        {
            get
            {
                lock (_gate)
                {
                    return _disposed ? new CancellationToken(true) : _cts.Token;
                }
            }
        }

        /// <summary>Asks the end (a timer's <c>loop-pause</c>, 2026-11-29): only ever sets. Any thread, harmless twice or after the loop let it go.</summary>
        public void Ask()
        {
            lock (_gate)
            {
                if (_disposed || _asked)
                {
                    return;
                }

                _asked = true;
                _cts.Cancel();
            }
        }

        /// <summary>The double-click (2026-11-29): asks the end, or takes it back. Returns the new state. Any thread, harmless after <see cref="Dispose"/>.</summary>
        public bool Toggle()
        {
            lock (_gate)
            {
                if (_disposed)
                {
                    return _asked;
                }

                if (!_asked)
                {
                    _asked = true;
                    _cts.Cancel();
                    return true;
                }

                _asked = false;
                _spent.Add(_cts);
                _cts = new CancellationTokenSource();
                return false;
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                _cts.Dispose();
                foreach (var spent in _spent)
                {
                    spent.Dispose();
                }
            }
        }
    }

    // A /loop's item (⟳ 3/10, LoopText.RuleTitle) while it runs, and its end after this pass; set by LoopPassesAsync and RunLoopedCommandAsync.
    private volatile string? _loopRule;
    private volatile PassEnd? _loopEnd;

    // A Ralph loop's end after this pass (RunRalphAsync) and a code audit's (MarkAuditBaseline).
    private volatile PassEnd? _ralphEnd;
    private volatile PassEnd? _auditEnd;

    /// <summary>
    /// The loop's item: the Ralph loop's place, else the audit's pass, else the <c>/loop</c>'s — one runs at a time, each being a turn — with
    /// <see cref="LoopText.EndingTail"/> once a double-click asked it to end; null with none.
    /// </summary>
    private string? LoopItemText()
    {
        if (_ralphStrip is { } ralph)
        {
            return ralph + (_ralphEnd is { Asked: true } ? LoopText.EndingTail : "");
        }

        if (_audit.StripPass is { } pass)
        {
            return AuditText.Glyph + " " + pass + (_auditEnd is { Asked: true } ? LoopText.EndingTail : "");
        }

        return _loopRule is { } loop ? loop + (_loopEnd is { Asked: true } ? LoopText.EndingTail : "") : null;
    }

    /// <summary>
    /// The lower rule's items now, left to right, each only while it has something to say. Any thread (the pane's draw and tick). The pictures'
    /// timer first (2026-11-27), then the queued count (2026-11-26, the user's ask: off the status bar, pinned at the rule's left): the queue, the Web UI's waiting lines and a PC line
    /// sent now that waits, as the status bar's count read them.
    /// </summary>
    private IReadOnlyList<LowerRuleItem> LowerRuleItemsNow()
    {
        var items = new List<LowerRuleItem>(12);
        // The pictures under way first (2026-11-27, the user's call: the timer off the hint row, pinned left before the queued count).
        if (_pendingPictures.RuleText is { Length: > 0 } pictures)
        {
            items.Add(new(LowerRuleKind.Pictures, pictures));
        }

        // An isolated start setting up its container (2026-11-30, the shell sandboxing plan's §4): after the pictures, before the queued count.
        if (ShellPreparingRuleText() is { Length: > 0 } isolation)
        {
            items.Add(new(LowerRuleKind.Isolation, isolation));
        }

        if (_queue.Count + _webUi.WaitingCount + PendedPcLines().Count is > 0 and var queued)
        {
            items.Add(new(LowerRuleKind.Queued, QueuedRulePart(queued)));
        }

        // The timers after the queued count (2026-11-29, the user's ask: off the Status bar, pinned left), ticking with the rule's redraw.
        if (TimerText.StatusLine(_timers.Snapshot()) is { Length: > 0 } timers)
        {
            items.Add(new(LowerRuleKind.Timers, timers));
        }

        if (UpdateMarkerNow() is { Length: > 0 } update)
        {
            items.Add(new(LowerRuleKind.Update, update));
        }

        if (LoopItemText() is { Length: > 0 } loop)
        {
            items.Add(new(LowerRuleKind.Loop, loop));
        }

        if (DownloadItemText() is { Length: > 0 } download)
        {
            items.Add(new(LowerRuleKind.Download, download));
        }

        foreach (var (job, kind) in SetupItems)
        {
            if (_jobs.Strip(k => k == job) is { Length: > 0 } setup)
            {
                items.Add(new(kind, setup));
            }
        }

        if (_session.IsLearning)
        {
            // A spinner left of the brain while the reflection works (2026-11-30, the user's ask: plain that something runs under the hood); the
            // brain alone while its Keep / View / Discard waits for you, so a still brain reads "waiting on you".
            items.Add(new(LowerRuleKind.Learning, (LearnWaitsForAnswer ? "" : BackgroundJobs.SpinnerNow(_time) + " ") + LearnStripGlyph));
        }

        if (BotExtrasIdle)
        {
            items.Add(new(LowerRuleKind.Extras, BotChat.ExtrasGlyph));
        }

        if (_camera.Live)
        {
            items.Add(new(LowerRuleKind.Camera, CameraText.Glyph));
        }

        if (IdleRuleText(_session.IdleLeft) is { Length: > 0 } asleepSoon)
        {
            items.Add(new(LowerRuleKind.IdleUnload, asleepSoon));   // the embedded model's last minute (2026-12-30)
        }

        if (PinnedRuleText() is { Length: > 0 } pinned)
        {
            items.Add(new(LowerRuleKind.Pinned, pinned));   // the pinned favorites set (2026-11-29, G20)
        }

        if (SeedRuleText(_session.Endpoint, _session.Assistant?.Sampling) is { Length: > 0 } seed)
        {
            items.Add(new(LowerRuleKind.Seed, seed));   // the fixed seed the requests carry (2026-12-30)
        }

        if (ProcessWindowText.RuleTitle(_processes.Running) is { Length: > 0 } processes)
        {
            items.Add(new(LowerRuleKind.Processes, processes));
        }

        return items;
    }

    /// <summary>
    /// <c>💤 00:57</c> in the last minute before the embedded model's idle unload (2026-12-30, the user's ask: a warning, and a way to keep it), else null: from
    /// 59 whole seconds left to 1. Pure, pinned.
    /// </summary>
    internal static string? IdleRuleText(TimeSpan? left) =>
        left is { } time && Math.Round(time.TotalSeconds) is >= 1 and <= 59 ? UnloadedGlyph + " " + TimerText.Countdown(time) : null;

    /// <summary>
    /// <c>🌱 313</c> while every request carries a fixed seed (2026-12-30, the user's idea: a reply that repeats says why at a glance), else null. By the
    /// sampling the assistant holds, kept fresh by <see cref="RefreshSampling"/>, so a draw never copies the settings. Null where it wouldn't count: no model,
    /// a server that ignores sampling (the pane's own rule, <see cref="SamplingMenu.Current.Ignored"/>), and an OpenRouter model known not to take one (one whose
    /// parameters aren't known still shows it, since it is sent). A seed the server was started with isn't ours to show. Pure, pinned.
    /// </summary>
    internal static string? SeedRuleText(Llm.LlmEndpoint? endpoint, Llm.LlmSampling? sampling) =>
        sampling?.Seed is { } seed && endpoint?.ModelId is { Length: > 0 }
        && SamplingMenu.Current.Of(endpoint, null).Ignored is null
        && (endpoint.HostedFacts?.Parameters is not { } takes || takes.Contains("seed"))
            ? SamplingText.SeedRule(seed) : null;

    /// <summary>The setups behind the line, in the rule's order (2026-11-25), each its own item so a double-click cancels that one.</summary>
    private static readonly (BackgroundJobKind Job, LowerRuleKind Kind)[] SetupItems =
    [
        (BackgroundJobKind.Mcp, LowerRuleKind.Mcp),
        (BackgroundJobKind.Voice, LowerRuleKind.Voice),
        (BackgroundJobKind.Speech, LowerRuleKind.Speech),
        (BackgroundJobKind.Warmup, LowerRuleKind.Warmup),   // 2026-12-02
    ];

    /// <summary>
    /// 📥 (2026-12-07, the /downloads plan): any running download of the registry, not the embedded one alone — the embedded job's strip
    /// (<c>⠋ 📥 42%</c>) when it runs, else the largest running one's percent; <c>+n</c> for the others. The update's stays on its own 📦.
    /// The embedded strip's percent is its pick's row's, the whole install's as <c>/downloads</c> shows it (2026-12-17, the Mac pass: the job's
    /// label is the file being fetched, so the rule read 22% of the model's file while the pane read 18% of the install, and fell back to 0% at
    /// each file); a label with no percent (verifying, unpacking) is drawn as it is.
    /// </summary>
    private string DownloadItemText()
    {
        int? pickRow;
        lock (_pickGate)
        {
            pickRow = _runningPick?.Row.Id;
        }

        var snapshot = Downloads.DownloadRegistry.Current.Snapshot();
        var others = snapshot.Where(e => e.Active && e.Kind != Downloads.DownloadKind.Update && e.Id != pickRow).ToList();
        string embedded = _jobs.Strip(static kind => kind == BackgroundJobKind.EmbeddedDownload);
        if (embedded.Length > 0)
        {
            if (snapshot.FirstOrDefault(e => e.Id == pickRow) is { Fraction: { } whole })
            {
                embedded = BackgroundJobs.WithPercent(embedded, Downloads.DownloadText.Percent(whole).Trim());
            }

            return others.Count > 0 ? embedded + " " + Downloads.DownloadText.More(others.Count) : embedded;
        }

        if (others.Count == 0)
        {
            return "";
        }

        var largest = others.MaxBy(e => e.Total ?? 0)!;
        string text = BackgroundJobs.SpinnerNow(_time) + " " + BackgroundJobText.DownloadGlyph + (largest.Fraction is { } fraction ? " " + Downloads.DownloadText.Percent(fraction).Trim() : "");
        return others.Count > 1 ? text + " " + Downloads.DownloadText.More(others.Count - 1) : text;
    }

    /// <summary>
    /// A double-click on the lower rule's <paramref name="kind"/>, under a reply or at the idle line: the word to run for the update's marker
    /// (<c>/update</c>), the processes' count (<c>/process</c>), the queued count (<c>/queue</c>, 2026-11-26) and the downloads' 📥
    /// (<c>/downloads</c>, 2026-12-07: it canceled the embedded download before, which the pane's ⏸ does now), and the seed's 🌱 (<c>/sampling</c> on its
    /// row, 2026-12-30); otherwise it acts here and
    /// answers null — the loop ends after the pass in progress, a setup or the reflection is canceled (their ends said by the drains), the pictures are canceled while the
    /// reply goes on, the camera is let go at once (2026-11-25), its notice queued as the reflection's is so it waits for a running reply.
    /// The extras' 🧟 is <c>/botchat --kill</c>: the word at idle; on the watcher (<paramref name="watched"/>) the line held for the idle line
    /// here, as Ctrl+Alt+K's is, since a clicked word has no row behind it and a deferred one would be declined. The 📌 is <c>/favorites
    /// unpin</c> (2026-11-30, the user's ask; it opened the pane until then, G20): the line at idle; on the watcher a flag the idle loop's top
    /// takes (<see cref="HoldUnpin"/>), never a held line, since a click isn't the user speaking to a run. The 💤 (2026-12-30) keeps the model loaded: its
    /// full minutes start again, with no notice, as the clock goes from the rule.
    /// </summary>
    private string? LowerRuleClick(LowerRuleKind kind, bool watched = false)
    {
        if (LowerRulePane(kind) is { } pane)
        {
            return pane;
        }

        switch (kind)
        {
            case LowerRuleKind.Pinned when watched:
                HoldUnpin();   // 2026-11-30, the user's ask: the unpin, held for the idle line (the pane until then, G20)
                return null;
            case LowerRuleKind.Pinned:
                return Favorites.FavoritesCommand.UnpinLine;
            case LowerRuleKind.Loop:
                ToggleLoopEnd();
                return null;
            case LowerRuleKind.Pictures:
                DrainPictures();
                return null;
            case LowerRuleKind.Mcp:
                _jobs.Cancel(BackgroundJobKind.Mcp);
                return null;
            case LowerRuleKind.Voice:
                _jobs.Cancel(BackgroundJobKind.Voice);
                return null;
            case LowerRuleKind.Speech:
                _jobs.Cancel(BackgroundJobKind.Speech);
                return null;
            case LowerRuleKind.Warmup:
                _jobs.Cancel(BackgroundJobKind.Warmup);   // 2026-12-02: its end says so, as a setup's does
                return null;
            case LowerRuleKind.Learning:
                CancelLearnNow();
                return null;
            case LowerRuleKind.Camera:
                // Never RunOrPost: clicks are live on the watcher in waits that are no turn (/claude, a compaction, a listen), where it would
                // write the transcript beside its one writer, and a posted act would wait for the next message's turn.
                _learnNotices.Enqueue(CameraText.Off(CameraOff()));
                SignalAlert();
                return null;
            case LowerRuleKind.IdleUnload:
                _session.IdleFromNow();   // 2026-12-30: safe from any thread
                return null;
            case LowerRuleKind.Extras when watched:
                HoldExtrasKill();
                return null;
            case LowerRuleKind.Extras:
                return BotChat.KillLine;
            case LowerRuleKind.Timers:
                return null;   // the idle arm asks to cancel them all (2026-11-29); the watcher's click is inert
            default:
                return null;
        }
    }

    /// <summary>
    /// The 🧟's <c>/botchat --kill</c> double-clicked on the watcher (2026-11-25): held as a typed line would be, with the deferred notice while a
    /// turn runs (the queue, or the pending lines under <c>Queue mode</c> <c>disabled</c>), else pending for the idle line.
    /// </summary>
    private void HoldExtrasKill()
    {
        string line = BotChat.KillLine;
        var submitted = new SubmittedLine(line, line, [], line);
        if (_turnRunning)
        {
            Post(() => _transcript.Notice(MidTurnDeferredNotice(CommandWord(line))));
            if (_botChatRunning || !QueueLine(submitted))
            {
                Pend(submitted);
            }
        }
        else
        {
            Pend(submitted);
        }
    }

    /// <summary>
    /// 📌 double-clicked on the watcher (2026-11-30, the user's ask): <c>/favorites unpin</c> for the idle loop's top, as a flag
    /// (<see cref="_unpinOnIdle"/>), not a line: a queued line would wait for <c>/queue send</c> under <i>Queue mode</i> <c>manual</c>, and a
    /// pended one counts as the user speaking, which would stop a <c>/plan gaps</c> review. The deferred notice names the whole line while a
    /// turn runs; a second click while one waits does nothing. The rule's <c>· unpinning</c> says it waits (<see cref="UnpinWaiting"/>).
    /// </summary>
    private void HoldUnpin()
    {
        if (Interlocked.CompareExchange(ref _unpinOnIdle, 1, 0) != 0)
        {
            return;
        }

        if (_turnRunning)
        {
            Post(() => _transcript.Notice(MidTurnDeferredNotice(Favorites.FavoritesCommand.UnpinLine)));
        }
    }

    /// <summary>
    /// The loop under way asked to end after its pass, or (2026-11-29, the user's ask) that ask taken back by a second double-click: the Ralph
    /// loop's, else the audit's, else the <c>/loop</c>'s (<see cref="LoopItemText"/>'s order). No notice either way; a Debug line per flip.
    /// </summary>
    /// <returns>What it did (2026-12-18): true the end asked, false taken back, null no loop on the rule. <c>/loop end</c> says it.</returns>
    private bool? ToggleLoopEnd()
    {
        bool? asked = null;
        if (LiveLoopEnd() is { } end)
        {
            asked = end.Toggle();
            DiagnosticLog.Debug(LoopText.Category, LoopText.EndToggledLogLine(asked.Value));
        }

        _webUi.StatusNudge();
        return asked;
    }

    /// <summary>
    /// The end of the loop under way (<see cref="LoopItemText"/>'s order), else of one still starting (2026-12-19), null with none. Any thread. By the
    /// ends themselves, not the rule's item: a loop's first pass may load a model before the rule has anything to show.
    /// </summary>
    private PassEnd? LiveLoopEnd() =>
        _ralphEnd is { } ralph ? ralph
            : _audit.StripPass is not null && _auditEnd is { } audit ? audit
            : _loopEnd is { } loop ? loop
            : _loopStarting?.End;

    /// <summary>
    /// A loop that has not begun (2026-12-19): asked for, while its model loads, its files are listed, its checks run or its question waits. Its end
    /// is the loop's own once it begins (<see cref="AdoptLoopStart"/>), so an end asked at the changeover is never lost.
    /// </summary>
    private sealed class LoopStart
    {
        public PassEnd End { get; } = new();

        /// <summary>The loop took the end over, and disposes it.</summary>
        public bool Adopted { get; set; }
    }

    /// <summary>The loop still starting, null with none. Written on the screen's task, read on any.</summary>
    private volatile LoopStart? _loopStarting;

    /// <summary>
    /// A start's span, opened before its first wait: the one already open is reused (<c>/plan ralph &lt;name&gt;</c> of a paused plan goes on to the
    /// resume), and only the one that opened it lets it go.
    /// </summary>
    private readonly struct LoopStartScope(ChatScreen screen, LoopStart start, bool owns) : IDisposable
    {
        /// <summary>The start is to be given up: an end asked, or a kill that has only been noted yet.</summary>
        public bool Asked => start.End.Asked || ReferenceEquals(Volatile.Read(ref screen._loopKilled), start.End);

        public void Dispose()
        {
            if (!owns)
            {
                return;
            }

            if (ReferenceEquals(screen._loopStarting, start))
            {
                screen._loopStarting = null;
            }

            if (!start.Adopted)
            {
                start.End.Dispose();
            }
        }
    }

    private LoopStartScope BeginLoopStart()
    {
        if (_loopStarting is { } open)
        {
            return new LoopStartScope(this, open, owns: false);
        }

        var start = new LoopStart();
        _loopStarting = start;
        return new LoopStartScope(this, start, owns: true);
    }

    /// <summary><paramref name="start"/> given up after a wait, said once; false to go on.</summary>
    private bool LoopStartEnded(LoopStartScope start)
    {
        if (!start.Asked)
        {
            return false;
        }

        _transcript.Notice(LoopText.NotStartedNotice);
        return true;
    }

    /// <summary>
    /// The end a loop runs under: its start's, else a new one. The caller puts it where <see cref="LiveLoopEnd"/> finds it, then calls
    /// <see cref="CloseLoopStart"/>, so no moment is left with neither.
    /// </summary>
    private PassEnd AdoptLoopStart()
    {
        if (_loopStarting is not { } start)
        {
            return new PassEnd();
        }

        start.Adopted = true;
        return start.End;
    }

    /// <summary>The loop has begun: from here its own end answers. Never at the command's end, as an audit's done pane runs inside the same call.</summary>
    private void CloseLoopStart() => _loopStarting = null;

    /// <summary>A wait between two passes is on (<see cref="DelayOrEndedAsync"/>): an end asked there ends the loop on the spot, and its own notice says so.</summary>
    private volatile bool _passWaiting;

    /// <summary>
    /// <c>/loop kill</c> landed between two turns of a <c>/plan gaps</c> review (2026-12-18): a review has no <see cref="PassEnd"/>, so
    /// <see cref="GapUserSpoke"/> reads this beside its line count and the next pass never starts. The review it was asked of since 2026-12-19, so it
    /// never stops a later one; a resume goes on with the same review, and clears it.
    /// </summary>
    private volatile PlanGapLoop? _gapKilled;

    /// <summary>
    /// The loop the last <c>/loop kill</c> was asked of (2026-12-19): its <see cref="PassEnd"/>, or the gap review. Noted before the kill reads the
    /// scopes, so work the loop opens between two waits (a check, a review or a question after Ralph's tree read) is canceled as it opens
    /// (<see cref="BeginKillScope"/>). By reference, so a later loop is never touched; a resumed gap review clears it.
    /// </summary>
    private object? _loopKilled;

    /// <summary>Whether the loop <see cref="_loopKilled"/> names is still the one under way. Any thread.</summary>
    private bool LoopKilledNow() =>
        Volatile.Read(ref _loopKilled) is { } killed && (ReferenceEquals(killed, LiveLoopEnd()) || ReferenceEquals(killed, _plan.Closing));

    /// <summary>The gap review a loop word means, null with none. Never a converged one: its passes are over, the plan's pane is next.</summary>
    private PlanGapLoop? LiveGapReview() => _plan.Closing is { Converged: false } gaps ? gaps : null;

    /// <summary>Whether a loop word has a loop to act on, running or starting. Any thread.</summary>
    private bool LoopToEnd() => LiveLoopEnd() is not null || LiveGapReview() is not null;

    /// <summary>
    /// <c>/loop end</c> or <c>/loop kill</c> done now, on whatever thread took it (2026-12-18, the user's ask): never queued, posted or counted as a
    /// line, since a counted line ends an audit by itself and a posted act waits for the turn the kill is to stop. Returns the line to say, if any:
    /// a wait ended, and a kill, are said by the loop's own notice. <paramref name="takesBack"/> false (2026-12-19, a timer's) only ever asks an end:
    /// nobody is there to mean the second one as a take-back.
    /// </summary>
    private string? LoopWordNow(LoopWord word, bool takesBack = true)
    {
        var gaps = LiveGapReview();
        if (word == LoopWord.End)
        {
            bool waiting = _passWaiting;
            bool starting = _loopStarting is { } start && ReferenceEquals(LiveLoopEnd(), start.End);
            return (takesBack ? ToggleLoopEnd() : AskLoopEnd()) switch
            {
                true => waiting ? null : starting ? LoopText.StartEndAskedNotice : LoopText.EndAskedNotice,
                false => starting ? LoopText.StartEndTakenBackNotice : LoopText.EndTakenBackNotice,
                null => gaps is not null ? LoopText.GapEndNotice : LoopText.NoLoopNotice,
            };
        }

        var end = LiveLoopEnd();
        if (end is null && gaps is null)
        {
            return LoopText.NoLoopNotice;
        }

        DiagnosticLog.Debug(LoopText.Category, LoopText.KillLogLine);
        // Noted before the scopes are read, with a full fence: BeginKillScope writes its scope and then reads this, so one of the two sees the other.
        Interlocked.Exchange(ref _loopKilled, (object?)end ?? gaps);
        var scopes = LoopScopesNow();
        if (scopes.Count == 0)
        {
            Ended();   // between two passes: the next one never starts
            return null;
        }

        // Off this thread, as the Web UI's Stop: a cancel runs the turn's own callbacks. The end is asked after it, so the loop reads the cancel
        // first ("stopped", as Esc), and a cancel the loop would survive (a compaction's between passes) still ends it.
        _ = Task.Run(() =>
        {
            foreach (var scope in scopes)
            {
                VoiceSession.SafeCancel(scope.Cts);
            }

            Ended();
            _speech.Stop();
        });
        return null;

        void Ended()
        {
            end?.Ask();
            if (gaps is not null)
            {
                _gapKilled = gaps;
            }
        }
    }

    /// <summary>The loop under way asked to end after its pass, never taken back (2026-12-19, a timer's <c>/loop end</c>): true, or null with no loop.</summary>
    private bool? AskLoopEnd()
    {
        if (LiveLoopEnd() is not { } end)
        {
            return null;
        }

        end.Ask();
        DiagnosticLog.Debug(LoopText.Category, LoopText.EndToggledLogLine(true));
        _webUi.StatusNudge();
        return true;
    }

    /// <summary>Guards the three fields below: a notice queued as its wait ends is printed by that wait or sent the other way, never stranded.</summary>
    private readonly Lock _loopWordGate = new();

    private readonly Queue<string> _loopWordNotices = new();

    private TaskCompletionSource _loopWordSignal = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The waits on now that print loop words (<see cref="OpenLoopWords"/>).</summary>
    private int _loopWordWaits;

    /// <summary>
    /// What a loop word said, shown as soon as the screen may (2026-12-19): posted to a running turn, printed by a wait that takes loop words, else
    /// left for the idle line (<see cref="_learnNotices"/>, as the camera's click: the watcher never writes the transcript beside its one writer).
    /// </summary>
    private void SayLoopWord(string notice)
    {
        if (_turnRunning)
        {
            Post(() => _transcript.Notice(notice));
        }
        else if (!QueueLoopWord(notice))
        {
            _learnNotices.Enqueue(notice);
            SignalAlert();
        }
    }

    /// <summary>The notice left for the wait on now, false with none on. Any thread.</summary>
    private bool QueueLoopWord(string notice)
    {
        lock (_loopWordGate)
        {
            if (_loopWordWaits == 0)
            {
                return false;
            }

            _loopWordNotices.Enqueue(notice);
            _loopWordSignal.TrySetResult();
            return true;
        }
    }

    /// <summary>
    /// <paramref name="work"/> awaited while loop words are answered (2026-12-19: during a looped <c>/read</c> or a compaction <c>/loop end</c> said
    /// nothing until the loop was over). On the screen's task, so it stays the transcript's one writer; a signal of its own, since the acts' belongs to
    /// the turn and re-arming it here would strand an act. Loop words alone: no other act runs in these waits. Within an <see cref="OpenLoopWords"/>.
    /// </summary>
    private async Task WithLoopWordsAsync(Task work)
    {
        while (!work.IsCompleted)
        {
            Task signal;
            lock (_loopWordGate)
            {
                if (_loopWordSignal.Task.IsCompleted)
                {
                    _loopWordSignal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                }

                signal = _loopWordSignal.Task;
            }

            PrintLoopWords();
            await Task.WhenAny(work, signal).ConfigureAwait(false);
        }

        await work.ConfigureAwait(false);
    }

    /// <summary>
    /// A wait that answers loop words, open before its key watch starts and closed once that has stopped (2026-12-19, a gate flake: counted only as the
    /// await began, so an end typed ahead, read as the watch started, was said at the idle line after the loop). Closing prints what is left, on the
    /// screen's task; a second close does nothing.
    /// </summary>
    private LoopWordWait OpenLoopWords()
    {
        lock (_loopWordGate)
        {
            _loopWordWaits++;
        }

        return new LoopWordWait(this);
    }

    private sealed class LoopWordWait(ChatScreen screen) : IDisposable
    {
        private bool _closed;

        public void Dispose()
        {
            if (_closed)
            {
                return;
            }

            _closed = true;
            lock (screen._loopWordGate)
            {
                screen._loopWordWaits--;
            }

            screen.PrintLoopWords();
        }
    }

    private void PrintLoopWords()
    {
        while (true)
        {
            string? notice;
            lock (_loopWordGate)
            {
                if (!_loopWordNotices.TryDequeue(out notice))
                {
                    return;
                }
            }

            _transcript.Notice(notice);
        }
    }

    /// <summary>
    /// A line that is <c>/loop end</c> or <c>/loop kill</c>, taken ahead of every hook's own rule (2026-12-18). What it says goes by
    /// <see cref="SayLoopWord"/>.
    /// </summary>
    private bool TakeLoopWord(KeySource.WatchedLine line)
    {
        if (line.Text is not { } text || ParseLine(text) is not (SlashCommand.Loop, var args) || LoopText.WordOf(args) is not { } word)
        {
            return false;
        }

        if (LoopWordNow(word) is { } notice)
        {
            SayLoopWord(notice);
        }

        return true;
    }

    /// <summary>
    /// A wait between passes that the loop's double-click ends at once (2026-11-23, #17/#18): <paramref name="ended"/> is linked into the delay
    /// alone and its cancel swallowed, so the watch around it (<see cref="WaitUnderWatchAsync"/>, <see cref="LoopWaitAsync"/>) never reads it as
    /// Esc; the loop then sees its <see cref="PassEnd.Asked"/> and says the ended notice. An ask taken back before the wait ends (2026-12-03, the
    /// review's #57: the take-back swaps in a fresh token) resumes the wait for what was left of it, on the fresh token. No <paramref name="end"/>
    /// (a gap review's retry with no audit running) is the plain delay.
    /// </summary>
    private async Task DelayOrEndedAsync(TimeSpan wait, PassEnd? end, CancellationToken cancellationToken)
    {
        _passWaiting = end is not null;
        try
        {
            await DelayOrEndedCoreAsync(wait, end, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _passWaiting = false;
        }
    }

    private async Task DelayOrEndedCoreAsync(TimeSpan wait, PassEnd? end, CancellationToken cancellationToken)
    {
        long started = _time.GetTimestamp();
        while (true)
        {
            var ended = end?.Token ?? CancellationToken.None;
            var left = wait - _time.GetElapsedTime(started);
            if (left <= TimeSpan.Zero || ended.IsCancellationRequested && end!.Asked)
            {
                return;
            }

            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, ended);
            try
            {
                await Task.Delay(left, _time, linked.Token).ConfigureAwait(false);
                return;
            }
            catch (OperationCanceledException) when (ended.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
            {
                if (end is null || end.Asked)
                {
                    return;
                }

                // Taken back meanwhile: the rest of the wait, on the fresh token.
            }
        }
    }
}

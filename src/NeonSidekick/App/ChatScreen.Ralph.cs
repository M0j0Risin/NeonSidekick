using NeonSidekick.Diagnostics;
using NeonSidekick.Files;
using NeonSidekick.Git;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Plans;
using NeonSidekick.Sessions;
using NeonSidekick.Settings;
using NeonSidekick.Shell;
using NeonSidekick.UI;
using NeonSidekick.WebUi;

namespace NeonSidekick.App;

// ── The Ralph loop (2026-10-18, the plan at ~/.claude/plans/ok-we-re-in-plan-shimmering-canyon.md) ──

/// <summary>
/// The Ralph loop on the screen (2026-10-18, the user's ask: Geoffrey Huntley's technique as a third way to carry out an approved plan, beside
/// Approve &amp; run and Approve, clear context &amp; run): many short passes, each a fresh conversation doing one step (<see cref="ResetForPass"/>, a
/// light reset that keeps the queue, the picture strip, the allows and the advisors' links), held together by the plan file and the app's
/// log beside it (<see cref="RalphLog"/>), the app — not the model — deciding whether a step stands: its verify command (<see cref="IRalphVerifier"/>),
/// the evidence (<see cref="RalphChanges"/>), a review, and a checkpoint every N steps when asked for. A flat driver (<see cref="RunRalphAsync"/>):
/// each pass is one <see cref="RunMessageAsync"/>, its directive riding the turn's own slot (<see cref="TurnToolInputs.Pass"/>, every tool kept) with
/// <c>finish_step</c>; nothing chains through the turn. A message typed during a pass pauses the loop after the pass is judged; Esc, the page's Stop,
/// a withdrawal or the wake phrase (its request run after) stops it; <c>/plan ralph</c> resumes.
/// </summary>
internal sealed partial class ChatScreen
{
    /// <summary>The /usage Tools tab's name for the group that holds <c>finish_step</c> during a pass.</summary>
    public const string RalphGroupName = "Ralph";

    /// <summary>The loop running now; null between loops (a paused one is <see cref="_executingPlan"/> with <see cref="StoredPlan.Ralph"/>).</summary>
    private RalphLoop? _ralph;

    /// <summary>The pass under way's directive and tool for the turn's slot; null outside a pass.</summary>
    private PlanTurn? _ralphTurn;

    /// <summary>The pass under way's short line and session title: what its row logs instead of the whole message.</summary>
    private (string Line, string Title)? _ralphPass;

    /// <summary>
    /// The request heard after the wake phrase cut a pass short (2026-10-19, the fifth review: it ran as another turn inside the pass, under its
    /// directive and <c>finish_step</c>, and the pass was judged as an ordinary one): the pass is judged as stopped, and <see cref="RunRalphAsync"/>
    /// runs this once the loop has ended. Null otherwise.
    /// </summary>
    private string? _ralphSpoken;

    /// <summary>The strip's text while a loop runs (one volatile string: <see cref="WebStatusNow"/> reads it off a request's thread).</summary>
    private volatile string? _ralphStrip;

    private readonly FinishStepTool _finishStep;
    private readonly IRalphVerifier _ralphVerifier;


    /// <summary>
    /// The loop's working directory and repository, pinned to the folder it started in (2026-10-19, the second review: <see cref="_files"/> follows
    /// the settings, so a <c>/cwd</c> save or a profile switch mid-run sent the judge, the stop's writes and the unlock to the new folder, where a plan
    /// of the same name could be marked, and left the old lock behind); null between loops.
    /// </summary>
    private WorkingDirectory? _ralphFiles;

    private GitAccess? _ralphGit;

    /// <summary>The running loop's pinned working directory, else the sandbox.</summary>
    private WorkingDirectory RalphFiles => _ralphFiles ?? _files;

    /// <summary>A pass is under way: the turn's slot, the guards in <see cref="RunMessageAsync"/>, the session row's title.</summary>
    private bool InRalphPass => _ralph is { InPass: true };

    /// <summary>The turn slot of a pass under way (<see cref="TurnToolInputs.Pass"/>), else null.</summary>
    private PlanTurn? RalphPassTurn() => InRalphPass ? _ralphTurn : null;

    /// <summary>Whether a pass may wait on the user: only while the checkpoint is on (an unattended loop never stops on a question).</summary>
    private bool RalphAsksBarred() => _ralph is { InPass: true, Snapshot.Checkpoint: 0 };

    /// <summary>The <c>l</c> button on the plans picker: only outside plan mode (the plan being planned goes through its pane).</summary>
    private bool RalphButtonOffered() => !_plan.Active;

    /// <summary>Each listed plan's Ralph line from its log, read once as the picker opens; null with none.</summary>
    private IReadOnlyDictionary<string, string>? RalphLines(IReadOnlyList<PlanListing> plans)
    {
        var lines = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var plan in plans.Where(p => !p.Unreadable))
        {
            if (RalphLog.Read(_files, plan.Path) is { Entries.Count: > 0 } log)
            {
                lines[plan.Path] = RalphText.PickerLine(RalphLog.PassCount(log), plan.Done, plan.Total, log.Head?.Stopped);
            }
        }

        return lines.Count == 0 ? null : lines;
    }

    /// <summary>A plan picked with <c>l</c> (or Enter in Ralph mode): <c>/plan ralph &lt;name&gt;</c>'s path.</summary>
    private Task<bool> RalphPickedAsync(string path, CancellationToken cancellationToken) => RalphNamedAsync(path, null, cancellationToken);

    /// <summary>The 🔁 line a recorded <c>finish_step</c> writes (on the turn task, the tool's seam).</summary>
    private void RalphReported(FinishReport report) => _transcript.Notice(RalphText.FinishStepLine(report.Outcome, report.Summary));

    /// <summary>The known context window in characters, 0 when unknown: what a pass's message measures the plan against.</summary>
    private int RalphWindowChars() => (_session.ContextLength?.Tokens ?? 0) * ConversationCompactor.CharsPerToken;

    /// <summary>
    /// The most characters of a plan a pass sends whole (later on 2026-10-18, <see cref="RalphText.InlineLimit(int, int)"/>): the fit's and the gap pass's
    /// measure. 1.2× the plan size limit since 2026-12-08 (the user's ask), still a quarter of the window at most.
    /// </summary>
    private int RalphInlineLimit() => RalphText.InlineLimit(RalphWindowChars(), PlanSizeLimit());

    /// <summary>The plan size limit in force (2026-12-08, the user's ask): the effective <c>Plan size limit</c>, clamped (<see cref="PlanText.SizeLimitOf"/>).</summary>
    private int PlanSizeLimit() => PlanText.SizeLimitOf(_effective());

    // ── /plan ralph ────────────────────────────────────────────────────────

    /// <summary>
    /// <c>/plan ralph [name] [passes]</c> outside plan mode: bare, the paused loop resumed (else the picker in Ralph mode, a notice first); with a
    /// name, that plan run (the picker after the error for a name that is no plan); <paramref name="passes"/> overrides the cap for this run.
    /// </summary>
    private async Task<bool> HandleRalphAsync(string name, int? passes, CancellationToken cancellationToken)
    {
        if (_plan.Active)
        {
            _transcript.Error(RalphText.WhilePlanningError);
            return false;
        }

        if (name.Length == 0)
        {
            if (_executingPlan is { Ralph: true, Path: { } paused } stored)
            {
                if (!RalphSnapshot.SameRoot(stored.Root, _files.Root))
                {
                    _transcript.Error(RalphText.ResumeElsewhereError(paused, stored.Root ?? "?"));
                    return false;
                }

                return await ResumeRalphAsync(paused, passes, cancellationToken).ConfigureAwait(false);
            }

            _transcript.Notice(RalphText.NothingPausedNotice);
            return await ListPlansAsync(PlanPickMode.Ralph, cancellationToken, asNotices: FromWebNow && !_pane.Enabled).ConfigureAwait(false);
        }

        if (PlanFiles.Resolve(_files, name) is not { } path)
        {
            _transcript.Error(PlanText.NoSuchPlanError(name));
            return await ListPlansAsync(PlanPickMode.Ralph, cancellationToken, asNotices: FromWebNow).ConfigureAwait(false);
        }

        return await RalphNamedAsync(path, passes, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// <c>/plan ralph &lt;name&gt;</c> (and the picker's <c>l</c>): a plan not done or canceled, its checks confirmed on both sides (a draft approved
    /// by the same yes), the baseline, then the loop. A paused loop on the same plan resumes instead, only in the folder it ran in (2026-10-19, the
    /// review: elsewhere the plan is this folder's, asked about afresh). Since later on 2026-10-18 the same question
    /// names the plan's fit problems (<see cref="PlanFit.Shape"/>, the check line already saying <c>unchecked</c>), so it is asked once.
    /// </summary>
    private async Task<bool> RalphNamedAsync(string path, int? passes, CancellationToken cancellationToken)
    {
        if (_executingPlan is { Ralph: true, Path: { } paused } stored && string.Equals(paused, path, StringComparison.Ordinal) && RalphSnapshot.SameRoot(stored.Root, _files.Root))
        {
            return await ResumeRalphAsync(path, passes, cancellationToken).ConfigureAwait(false);
        }

        if (RalphRefusal() is { } refused)
        {
            _transcript.Error(refused);
            return false;
        }

        // /loop end and /loop kill reach the load, the questions and the baseline (2026-12-19), until the driver takes over.
        using var start = BeginLoopStart();
        if (!await ModelOrSayAsync(cancellationToken).ConfigureAwait(false) || LoopStartEnded(start))
        {
            return false;
        }

        if (PlanFiles.ReadWhole(_files, path) is not { } read)
        {
            _transcript.Error(PlanText.PickerUnreadableError(path));
            return false;
        }

        string text = PlanFiles.WithStepsNormalized(_files, path, read);
        var header = PlanDocument.TryParse(text);
        if (header is { Status: PlanStatus.Done or PlanStatus.Cancelled } finished)
        {
            _transcript.Error(RalphText.NotRunnableError(path, finished.Status));
            return false;
        }

        var effective = _effective();
        string body = PlanDocument.Body(text);
        if (RefusedForNoSteps(path, body))
        {
            return false;
        }

        var problems = PlanFit.Shape(body, RalphInlineLimit(), out int byHand, Audits.AuditTicks.OpenIds(_files, header?.Requirement));
        string checks = RalphText.PaneCheckLine(header is null ? null : new PlanChecks(header.Verify, header.Final), RalphReviewerMode.Resolve(effective), effective.RalphLoopTokenBudget, CommandPolicy.Resolve(effective) == CommandPolicyMode.Ask,
            byHand: byHand);
        string question = header is null or { Status: PlanStatus.Draft } ? RalphText.ConfirmDraftQuestion(path, checks, problems) : RalphText.ConfirmQuestion(path, checks, problems);
        if (await RalphConfirmAsync(question, cancellationToken).ConfigureAwait(false) is not true)
        {
            _transcript.Notice(KeptNotice);
            return false;
        }

        string requirement = header is { Requirement.Length: > 0 } ? header.Requirement : PlanDocument.FirstHeading(body) ?? path;
        return await BeginRalphAsync(path, body, header?.Verify, header?.Final, requirement, passes, resume: false, fromPlanning: false, cancellationToken, fitAsked: true).ConfigureAwait(false);
    }

    /// <summary>The paused loop again (<c>/plan ralph</c>): no confirm; the file read again (a plan done meanwhile clears the state), the baseline, the loop.</summary>
    private async Task<bool> ResumeRalphAsync(string path, int? passes, CancellationToken cancellationToken)
    {
        if (RalphRefusal() is { } refused)
        {
            _transcript.Error(refused);
            return false;
        }

        // /loop end and /loop kill reach the load, the questions and the baseline (2026-12-19), until the driver takes over.
        using var start = BeginLoopStart();
        if (!await ModelOrSayAsync(cancellationToken).ConfigureAwait(false) || LoopStartEnded(start))
        {
            return false;
        }

        var stored = _executingPlan!;
        if (!RalphSnapshot.SameRoot(stored.Root, _files.Root))
        {
            // Its approved commands are the folder's it ran in (2026-10-19, the review): never run here unasked.
            _transcript.Error(RalphText.ResumeElsewhereError(path, stored.Root ?? "?"));
            return false;
        }

        if (PlanFiles.ReadWhole(_files, path) is not { } read)
        {
            _transcript.Notice(RalphText.StopNotice(RalphStop.PlanGone, path, 0, 0));
            _executingPlan = null;
            SavePlanState();
            return false;
        }

        string text = PlanFiles.WithStepsNormalized(_files, path, read);
        if (PlanDocument.TryParse(text) is { Status: PlanStatus.Done or PlanStatus.Cancelled } finished)
        {
            // Done or canceled while it was paused (2026-10-19, the fifth review: every pass's session row keeps the paused state, and a restored one
            // restarted a plan the user had canceled with /plan cancel): the state is dropped, as a named start refuses it.
            _transcript.Error(RalphText.NotRunnableError(path, finished.Status));
            _executingPlan = null;
            SavePlanState();
            return false;
        }

        string body = PlanDocument.Body(text);
        if (PlanSteps.FirstUnticked(PlanSteps.Parse(body)) is null && RalphSnapshot.FinalCheckOf(stored.Final, stored.Verify, stored.FinalOnly) is null
            && !RalphLog.InPass(RalphLog.Read(_files, path)?.Head))
        {
            // Every step ticked while it was paused, and no final check owed (under final-only the verify command is one, 2026-10-19): nothing left to
            // run. Not after a run that ended mid-pass (2026-10-19, the third review): that pass's tick is unchecked, and the start puts it back.
            var counts = PlanSteps.Counts(PlanSteps.Parse(body));
            PlanFiles.MarkFile(_files, path, PlanStatus.Done, _time.GetLocalNow(), stored.Requirement, counts);
            _transcript.Notice(PlanText.DoneNotice(path));
            _executingPlan = null;
            SavePlanState();
            return false;
        }

        return await BeginRalphAsync(path, body, stored.Verify, stored.Final, stored.Requirement, passes, resume: true, fromPlanning: false, cancellationToken, stored).ConfigureAwait(false);
    }

    /// <summary>
    /// A plan with no step refused, said and logged (2026-10-21, the plan at <c>~/.claude/plans/pasted-content-id-319b-i-thought-delegated-stardust.md</c>:
    /// a plan of <c>### [ ] Step 1</c> headings was refused after its confirm, and only on the transcript): <see cref="PlanFit.StepsRefusal"/>'s error.
    /// Read before any confirm (<c>/plan ralph &lt;name&gt;</c>, the typed approve) and again at the start, there over the steps it parsed
    /// (<paramref name="steps"/>; 2026-10-22, a review: each reading parsed the body again); true when refused.
    /// </summary>
    private bool RefusedForNoSteps(string path, string body, IReadOnlyList<PlanStep>? steps = null)
    {
        if ((steps is null ? PlanFit.StepsRefusal(body) : PlanFit.StepsRefusal(body, steps)) is not { } error)
        {
            return false;
        }

        DiagnosticLog.Info(AppCategory, RalphText.NotStartedLogLine(path, error));
        _transcript.Error(error);
        return true;
    }

    /// <summary>
    /// What refuses a loop's start: tools off, an audit running. The model is checked after these, past its reload (2026-11-16, the review's
    /// #11: a refusal never waits on a reload first).
    /// </summary>
    private string? RalphRefusal() =>
        !_effective().LlmOfferTools ? RalphText.NeedsToolsError
        : _audit.Active ? RalphText.UnderAuditError
        : null;

    /// <summary>
    /// A yes asked on the PC and the page at once (the idle line's race), the PC alone without the Web UI; true for a yes. Null when <c>/loop kill</c>
    /// closed it (2026-12-19): no answer, so inside a pass it stops the loop, where a no goes on another way.
    /// </summary>
    private async Task<bool?> RalphConfirmAsync(string question, CancellationToken cancellationToken)
    {
        bool yes = false;
        bool killed = await UnderLoopAskAsync(async token =>
        {
            if (!_menu.CanShowMenus() && !_effective().WebUi)
            {
                _transcript.Notice(TypedConfirm(question));
                var answer = await _input.ReadAsync(remember: false, allowEmpty: true, cancellationToken: token).ConfigureAwait(false);
                yes = answer is InputResult.Submitted submitted && IsYes(submitted.Text);
                return;
            }

            var outcome = await RaceAsync<bool>(ConfirmSpec(question), async inner => await _menu.ConfirmAsync(question, inner).ConfigureAwait(false), a => a.Choice == "yes",
                RalphText.ConfirmPaneFailed, token, bothSides: true).ConfigureAwait(false);
            yes = outcome.Value;
        }, cancellationToken).ConfigureAwait(false);
        return killed ? null : yes;
    }

    /// <summary>
    /// A loop's question under a scope only <c>/loop kill</c> cancels (2026-12-19, <see cref="KillScopeKind.Ask"/>); true when it did. Read from the
    /// question's own token, since a canceled pane still answers (a checkpoint's says Keep) and the typed and the page-only forms throw.
    /// </summary>
    private async Task<bool> UnderLoopAskAsync(Func<CancellationToken, Task> ask, CancellationToken cancellationToken)
    {
        using var askCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var killScope = BeginKillScope(askCts, KillScopeKind.Ask);
        try
        {
            await ask(askCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (askCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
        }

        return askCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested;
    }

    /// <summary>
    /// The plan being planned approved for a Ralph loop (the pane's row, <c>/plan approve --ralph</c>, an idle-line verdict): the baseline while plan
    /// mode is still on, then the loop. A plan with no steps is refused and stays refinable. <paramref name="checksShown"/> is false for the typed
    /// command (2026-10-19, the third review: the header's verify and final commands are model-written, a gap review's clean pass may change them with
    /// no pane, and the typed command ran them as the baseline unseen): its commands are then confirmed as <c>/plan ralph &lt;name&gt;</c>'s are, the
    /// fit's problems in the same question. The panes' rows show them on the check line already.
    /// </summary>
    private async Task<bool> ApproveRalphAsync(int? passes, CancellationToken cancellationToken, bool checksShown = true)
    {
        if (_plan.Path is not { } path)
        {
            _transcript.Error(PlanText.NothingPresentedError);
            return false;
        }

        if (RalphRefusal() is { } refused)
        {
            _plan.ClearApproval();
            _transcript.Error(refused);
            return false;
        }

        using var start = BeginLoopStart();   // 2026-12-19, as RalphNamedAsync's
        if (!await EnsureLlmAsync(cancellationToken).ConfigureAwait(false))
        {
            return false;   // a reload cancelled or failed: the approval kept for the next try
        }

        if (LoopStartEnded(start))
        {
            _plan.ClearApproval();
            return false;
        }

        if (_session.Assistant is null)
        {
            _plan.ClearApproval();
            _transcript.Error(NoAssistantError);
            return false;
        }

        if (PlanFiles.ReadWhole(_files, path) is not { } read)
        {
            _plan.ClearApproval();
            _transcript.Error(PlanText.PlanUnreadableError(path));
            return false;
        }

        string text = PlanFiles.WithStepsNormalized(_files, path, read);
        var header = PlanDocument.TryParse(text);
        string body = PlanDocument.Body(text);
        if (RefusedForNoSteps(path, body))
        {
            _plan.ClearApproval();
            return false;
        }

        bool fitAsked = false;
        if (!checksShown && (header?.Verify is { Length: > 0 } || header?.Final is { Length: > 0 }))
        {
            var effective = _effective();
            var problems = PlanFit.Shape(body, RalphInlineLimit(), out int byHand, Audits.AuditTicks.OpenIds(_files, header.Requirement));
            string checks = RalphText.PaneCheckLine(new PlanChecks(header.Verify, header.Final), RalphReviewerMode.Resolve(effective), effective.RalphLoopTokenBudget, CommandPolicy.Resolve(effective) == CommandPolicyMode.Ask,
                byHand: byHand);
            if (await RalphConfirmAsync(RalphText.ConfirmQuestion(path, checks, problems), cancellationToken).ConfigureAwait(false) is not true)
            {
                _plan.ClearApproval();
                _transcript.Notice(KeptNotice);
                return false;
            }

            fitAsked = true;
        }

        return await BeginRalphAsync(path, body, header?.Verify, header?.Final, _plan.Requirement, passes, resume: false, fromPlanning: true, cancellationToken, fitAsked: fitAsked).ConfigureAwait(false);
    }

    /// <summary>
    /// A loop begun on <paramref name="path"/>: no steps refused; the lock taken; the baseline (the verify and the final command) run, a failure asking
    /// "start anyway?" (yes: final-only checking; no: nothing started); the plan marked approved (plan mode left when it came from planning); the run
    /// snapshotted, said and saved; then <see cref="RunRalphAsync"/>. A plan that may not suit a loop (later on 2026-10-18, <see cref="PlanFit"/>) is
    /// asked about first, before the lock: never on a resume, nor when <paramref name="fitAsked"/> (<c>/plan ralph &lt;name&gt;</c>'s confirm named them).
    /// </summary>
    private async Task<bool> BeginRalphAsync(string path, string body, string? verify, string? final, string requirement, int? passes, bool resume, bool fromPlanning, CancellationToken cancellationToken, StoredPlan? stored = null, bool fitAsked = false)
    {
        var steps = PlanSteps.Parse(body);
        if (RefusedForNoSteps(path, body, steps))
        {
            _plan.ClearApproval();
            return false;
        }

        if (!resume && !fitAsked)
        {
            // A fix plan's unclosed findings are a warning (2026-11-22): they join the question another problem raises, and never raise it alone.
            var fit = PlanFit.Read(body, new PlanChecks(verify, final), RalphReviewerMode.Resolve(_effective()) != RalphReviewer.Off, RalphInlineLimit(), Audits.AuditTicks.OpenIdsOfPlan(_files, path));
            var problems = fit.Problems;
            if (problems.Count > (fit.Unclosed is null ? 0 : 1))
            {
                if (await RalphConfirmAsync(RalphText.FitQuestion(problems), cancellationToken).ConfigureAwait(false) is not true)
                {
                    // The plan stays presented, as on the other refusals: /plan gaps tightens it, /plan approve --ralph asks again.
                    _plan.ClearApproval();
                    _transcript.Notice(RalphText.FitDeclinedNotice);
                    return false;
                }
            }
            else if (fit.Unclosed is { } unclosed)
            {
                _transcript.Notice(RalphText.FitNotice([unclosed]));
            }
        }

        using var start = BeginLoopStart();
        if (LoopStartEnded(start))
        {
            _plan.ClearApproval();   // asked while a question waited (2026-12-19)
            return false;
        }

        // The folder from the lock on (2026-10-19, the second review): everything the loop writes and checks is this one's, whatever the settings say later.
        var files = _files.PinnedAt(_files.Root);
        if (!RalphLog.TryLock(files, path, RalphLog.Me, OwnerLock.LiveOwner, out string? lockRefusal))
        {
            _plan.ClearApproval();
            _transcript.Error(lockRefusal ?? RalphLog.LockError(files, path));
            return false;
        }

        // From the lock to the loop's own driver, a refusal, a no or a throw lets the lock go and clears the approval (2026-10-19, the third review: a
        // throw from the baseline, the confirm or a write left the plan locked against every instance for the rest of the process).
        bool begun = false;
        try
        {
            return await BeginLockedRalphAsync(files, path, body, steps, verify, final, requirement, passes, resume, fromPlanning, stored, () => begun = true, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (!begun)
            {
                if (_ralph is not null)
                {
                    StopRalphOnReset();
                }
                else
                {
                    RalphLog.Unlock(files, path, RalphLog.Me);
                }

                _plan.ClearApproval();
            }
        }
    }

    /// <summary><see cref="BeginRalphAsync"/> once the lock is held: <paramref name="begun"/> is called as the loop's driver takes it over.</summary>
    private async Task<bool> BeginLockedRalphAsync(WorkingDirectory files, string path, string body, IReadOnlyList<PlanStep> steps, string? verify, string? final, string requirement, int? passes, bool resume, bool fromPlanning, StoredPlan? stored, Action begun, CancellationToken cancellationToken)
    {
        var effective = _effective();
        var host = new ScreenRalphStartHost(this, files, effective);
        // A pass the last run left unjudged (a crash, a kill): the plan put back as the judge would before anything reads it (2026-10-19, the third
        // and fourth reviews); one that deleted unfinished steps refuses this start.
        var (go, changed) = await RalphStart.RecoverAsync(host, files, path).ConfigureAwait(false);
        if (!go)
        {
            return false;
        }

        if (changed && PlanFiles.ReadWhole(files, path) is { } fresh)
        {
            body = PlanDocument.Body(fresh);
            steps = PlanSteps.Parse(body);
        }

        // A by-hand question the last pass left unanswered, asked again on a resume before anything runs (2026-10-21; before the baseline since
        // 2026-10-22, a review: its checks ran up to ten minutes each for a resume the answer then stopped, and a failing one refused it; only on a resume,
        // since an old run's entry could ask a fresh start about stale work). Its Stop or no answer ends the run before it begins, quietly: the user just
        // typed the command.
        RalphResumeAsked asked = default;
        if (resume)
        {
            asked = await RalphResumeAskAsync(files, path, cancellationToken).ConfigureAwait(false);
            if (asked.Stop is { } stopped)
            {
                foreach (string line in RalphStart.EndBeforeLoop(files, path, stopped, asked.Changed, canAsk: true))
                {
                    _transcript.Notice(line);
                }

                if (_executingPlan is { Ralph: true } pausedHere)
                {
                    pausedHere.Paused = true;
                    SavePlanState();
                }

                DiagnosticLog.Info(AppCategory, $"ralph: resume of {path} ended before its loop: {RalphText.StopWord(stopped)}");
                return false;
            }

            if (asked.Ticked && PlanFiles.ReadWhole(files, path) is { } answered)
            {
                // "It works" ticked a step: the loop's count and cap read the plan as it stands now (2026-10-22, a review).
                body = PlanDocument.Body(answered);
                steps = PlanSteps.Parse(body);
            }
        }

        using var start = BeginLoopStart();
        if (LoopStartEnded(start))
        {
            return false;   // the caller lets the lock go and clears the approval, as on every refusal here
        }

        var shell = stored?.Shell is { } storedShell && ShellKinds.TryParse(storedShell, out var kind) ? kind : ShellKinds.Resolve(effective);
        // The police and the policy, then the baseline (RalphStart: the policy off runs nothing, a failing verify asks, a failing final asks too).
        var baseline = await RalphStart.BaselineAsync(host, verify, final, stored?.FinalOnly ?? false, shell, cancellationToken).ConfigureAwait(false);
        switch (baseline.Outcome)
        {
            case RalphBaselineOutcome.Cancelled:
                _transcript.Notice(CancelledNotice);
                return false;
            case RalphBaselineOutcome.Refused or RalphBaselineOutcome.Declined:
                return false;
        }

        if (LoopStartEnded(start))
        {
            return false;
        }

        if (fromPlanning)
        {
            _plan.Exit();
            _planDraftReply = null;
            SyncPlanChrome();
        }

        if (PlanFiles.MarkFile(files, path, PlanStatus.Approved, _time.GetLocalNow(), requirement) is { } problem)
        {
            _transcript.Warning(problem);
        }

        int checkpoint = Math.Clamp(effective.RalphLoopCheckpoint, AppSettingsData.MinRalphLoopCheckpoint, AppSettingsData.MaxRalphLoopCheckpoint);
        if (checkpoint > 0 && !_menuPane.Enabled && !effective.WebUi)
        {
            // Nowhere to ask it (2026-10-20, a review: no pane and no Web UI read as Keep at every checkpoint, while the passes kept the asking
            // tools for a user who could not answer): this run has none, said, and its passes ask nothing.
            _transcript.Notice(RalphText.CheckpointNowhereNotice);
            checkpoint = 0;
        }

        var snapshot = RalphStart.Snapshot(path, files.Root, body, verify, final, baseline, shell, effective, checkpoint, passes, RalphLog.Read(files, path));
        int remaining = PlanSteps.Leaves(steps).Count(s => !s.Ticked);
        var loop = new RalphLoop(snapshot, remaining);
        _ralph = loop;
        _ralphFiles = files;
        _ralphGit = new GitAccess(files, _time);
        _executingPlan = RalphStart.Stored(snapshot, requirement);
        _executingShown = null;
        RalphLog.SetHead(files, path, RalphStart.Head(snapshot, _time.GetLocalNow()));
        SavePlanState();
        _transcript.Notice(resume ? RalphText.ResumedNotice(path, remaining, loop.Cap) : RalphText.StartedNotice(path, remaining, loop.Cap, snapshot.FinalOnly));
        if (!resume && PlanSteps.Leaves(steps).Count(s => !s.Ticked && s.ByHand) is int byHand and > 0)
        {
            // The steps only a person can check (2026-10-21): said once at the start, never on a resume (the resume's question covers one waiting); with
            // nobody to ask them, said so (2026-10-22, a review).
            _transcript.Notice(RalphCanAsk() ? RalphText.ByHandStartNotice(byHand) : RalphText.ByHandNowhereNotice(byHand));
        }

        if (asked is { Redo: { } redone, Note: { } note })
        {
            // The resume's Redo whose note its log entry could not hold: the next pass gets it from the loop.
            loop.Redo(redone, note);
        }

        DiagnosticLog.Info(AppCategory, $"ralph: {(resume ? "resumed" : "started")} {path}, {remaining} steps, cap {loop.Cap}, reviewer {RalphReviewerMode.Name(snapshot.Reviewer)}, checkpoint {snapshot.Checkpoint}");
        begun();
        return await RunRalphAsync(cancellationToken).ConfigureAwait(false);
    }

    // ── The driver ─────────────────────────────────────────────────────────

    /// <summary>The flat driver: pass after pass until a stop; true when the shell should exit.</summary>
    private async Task<bool> RunRalphAsync(CancellationToken cancellationToken)
    {
        using var hold = HoldIdle();   // the model kept while the loop judges between passes (2026-11-16, #44)
        _sentFromWebPage = null;   // its passes are PC turns for speech, whoever started it (2026-11-13, the webui-voice plan)
        var loop = _ralph!;

        // One network budget for the whole run (2026-10-23, the admin review's L6, decision DA8).
        using var budgetRun = BudgetRun();
        string path = loop.Snapshot.Path;
        var files = RalphFiles;
        RalphStop? stop = null;
        bool exit = false;
        _ralphSpoken = null;
        // The lines queued and held so far as the run begins: one typed after it pauses the loop, whatever the queue mode; lines waiting before stay
        // for after it — the page's too (2026-10-20, a review: its waiting lines were read as they stood, so one queued before the run paused it
        // before its first pass).
        long typed = _queue.Added;
        long pended = PendedCount;
        long sent = _webUi.LinesAdded;
        // 🔁's double-click on the lower rule (2026-11-23, the user's ask): the loop pauses after the pass in progress, as a typed line pauses it.
        using var end = AdoptLoopStart();
        _ralphEnd = end;
        CloseLoopStart();
        try
        {
            while (stop is null)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    stop = RalphStop.Stopped;
                    break;
                }

                if (PlanFiles.ReadWhole(RalphFiles, path) is not { } text)
                {
                    stop = RalphStop.PlanGone;
                    break;
                }

                if (!RalphSnapshot.SameRoot(_files.Root, loop.Snapshot.Root))
                {
                    stop = RalphStop.WorkdirMoved;
                    break;
                }

                if (!RalphLog.StillHeld(files, path, OwnerLock.LiveOwner))
                {
                    stop = RalphStop.Locked;
                    break;
                }

                string body = PlanDocument.Body(text);
                // The file whole (2026-10-19, the review): a step's line is the file's, so the loop's tick lands on that step and no other.
                var steps = PlanSteps.Parse(text);
                loop.SetChildren(steps);
                // A message pauses the loop: one typed on the PC since the run began (2026-10-20, a review: the queue's count paused it on lines
                // waiting before its first pass, and under Queue mode manual a typed line never did), and the page's, which the idle line takes
                // whatever the queue mode (2026-10-19, the third review: a message sent from the Web UI during a pass never paused it).
                var next = loop.Next(steps, _queue.Added != typed || PendedCount != pended || _webUi.LinesAdded != sent || end.Asked);
                switch (next.Kind)
                {
                    case RalphNextKind.Stop:
                        stop = next.Stop;
                        break;
                    case RalphNextKind.FinalCheck:
                        stop = await RalphFinalCheckAsync(loop, cancellationToken).ConfigureAwait(false);
                        break;
                    default:
                        // A line the user typed or sent, never 🔁's click (2026-11-24, the last-7 review's #23): a pass ended after its click is still
                        // nudged to report, then the loop pauses as asked (end.Asked in loop.Next above).
                        (exit, stop) = await RalphPassAsync(loop, next, body, steps, PlanDocument.Stamp(text), () => _queue.Added != typed || PendedCount != pended || _webUi.LinesAdded != sent, cancellationToken).ConfigureAwait(false);
                        if (exit)
                        {
                            stop ??= RalphStop.Stopped;
                        }

                        break;
                }

                if (!ReferenceEquals(_ralph, loop))
                {
                    // The loop left with the conversation (StopRalphOnReset: a profile switch, a replaced conversation): nothing more is sent.
                    stop ??= RalphStop.Stopped;
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            stop = RalphStop.Stopped;
        }
        catch (Exception ex)
        {
            // A pass, its judgment or a check threw (2026-10-19, the second review: the loop was left with its pass under way — the asking tools
            // withheld from every turn after —, its lock held and the plan never paused): said, and the loop ends as a stop does.
            DiagnosticLog.Error(AppCategory, "ralph: the loop failed", ex);
            _transcript.Error(RalphText.LoopFailedError(Assistant.Explain(ex)));
            stop = RalphStop.Stopped;
        }
        finally
        {
            _ralphTurn = null;
            _ralphPass = null;
            if (!ReferenceEquals(_ralph, loop))
            {
                // Left with the conversation mid-pass: StopRalphOnReset kept the lock for the put-back (done by now, or skipped by a throw).
                RalphLog.Unlock(files, path, RalphLog.Me);
            }
        }

        bool ours = ReferenceEquals(_ralph, loop);
        // Paused by 🔁's double-click alone, no line typed (2026-11-23): its own notice, and the next message starts afresh as after any stop.
        bool clicked = end.Asked && _queue.Added == typed && PendedCount == pended && _webUi.LinesAdded == sent;
        try
        {
            EndRalph(stop ?? RalphStop.Stopped, clicked);
        }
        finally
        {
            // Cleared even when the end throws (2026-11-24, the last-7 review's #27), as /loop's is: a stale request would end the next run.
            if (ReferenceEquals(_ralphEnd, end))
            {
                _ralphEnd = null;
            }
        }
        if (_ralphSpoken is { } spoken)
        {
            // The request the wake phrase cut a pass short for (2026-10-19, the fifth review): run once the loop has stopped, as an ordinary turn
            // (never under the pass's directive and finish_step), and only in the conversation the loop ran in.
            _ralphSpoken = null;
            if (ours && !exit)
            {
                return await RunMessageAsync(spoken, [], cancellationToken).ConfigureAwait(false);
            }
        }

        return exit;
    }

    /// <summary>
    /// One pass on <paramref name="next"/>'s step (or the final fix): the light reset, the directive and the message, the pictures, the snapshot, the
    /// short line, the turn, then the judgment and the log; the loop's verdict.
    /// </summary>
    private async Task<(bool Exit, RalphStop? Stop)> RalphPassAsync(RalphLoop loop, RalphNext next, string body, IReadOnlyList<PlanStep> steps, string? planStamp, Func<bool> userSpoke, CancellationToken cancellationToken)
    {
        var effective = _effective();
        var snapshot = loop.Snapshot;
        string path = snapshot.Path;
        var step = next.Kind == RalphNextKind.FinalFix ? null : next.Step;
        var leaves = PlanSteps.Leaves(steps).ToList();
        int total = leaves.Count;
        int index = step?.Index ?? total;
        string? finalTail = step is null ? loop.TakeFinalTail() : null;
        var log = RalphLog.Read(RalphFiles, path);
        var files = RalphFiles;
        var git = _ralphGit ?? _git;
        // The tree before the pass, ahead of the pass's mark (2026-10-20, a review): an Esc during it ends the loop with no pass begun.
        var before = await Task.Run(() => RalphChanges.Snapshot(files, git, cancellationToken), cancellationToken).ConfigureAwait(false);
        ResetForPass(loop.Pass + 1, index, total, snapshot.Title);
        loop.BeginPass(step, PlanMeter());
        // The task lines as the pass begins, the file's (steps was parsed from it whole): what the judge pairs the lines after with, and what a start
        // after a crash puts back (the in-pass mark keeps them, the final fix's too: 2026-10-19, the fourth review).
        var lines = PlanSteps.Flat(steps);
        // The scope they were read in (2026-10-19, the fifth review): the judge reads the plan after the pass in the same one.
        bool headed = PlanSteps.HasStepsHeading(body);
        // The log as just read, and the plan's stamp (2026-10-20, a review: a start after a crash puts nothing back over a plan changed since).
        if (RalphLog.MarkInPass(RalphFiles, path, step, lines, headed, log, planStamp) is { } unmarked)
        {
            DiagnosticLog.Info(AppCategory, "ralph: " + unmarked);
        }

        string? notes = RalphLog.JoinNotes(loop.TakeNotes(), step is null ? null : RalphLog.RecentNotes(log, step.Text, step.Twins > 1 ? step.Index : null));
        bool reviewed = snapshot.Reviewer != RalphReviewer.Off;
        string directive = RalphText.Directive(path, index, total, step?.Text ?? RalphText.FinalFixStep, step?.DoneWhen, snapshot.CheckFor(step), reviewed && step is not null, canAsk: snapshot.Checkpoint > 0, notes, RalphLog.LearnedText(log), finalFix: step is null, byHand: step?.ByHand ?? false,
            pending: snapshot.FinalOnly && !snapshot.Unchecked ? snapshot.Verify : null);
        _ralphTurn = new PlanTurn(directive, _finishStep);
        int windowChars = RalphWindowChars();
        string message = step is null
            ? RalphText.FinalFixMessage(path, snapshot.FinalCheck ?? "", finalTail ?? "")
            : RalphText.PassMessage(path, body, index, total, step.Text, step.DoneWhen, windowChars, PlanSizeLimit());
        IReadOnlyList<ImageAttachment> images = [];
        if (!loop.DropPicturesNext)
        {
            images = PlanReferences.ForRun(RalphFiles, path, body, step, effective.LlmPictureKeep, PictureMegabytes(effective), ModelSeesPictures(), out string? unseen);
            if (unseen is not null && loop.Pass == snapshot.StartPass)
            {
                _transcript.Notice(unseen);
            }
        }

        loop.DropPicturesNext = false;
        string line = step is null ? RalphText.FinalFixLine(loop.Pass) : RalphText.TranscriptLine(loop.Pass, index, total, step.Text);
        _ralphPass = (line, RalphText.SessionTitle(snapshot.Title, index, total, loop.Pass));
        _ralphStrip = RalphText.StripText(index, total, loop.Pass, final: step is null);
        _webUi.StatusNudge();
        _transcript.User(line);
        if (images.Count > 0)
        {
            _transcript.Notice(PlanText.ReferencesAttachedNotice(images.Count));
        }

        DiagnosticLog.Info(AppCategory, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"ralph: pass {loop.Pass}, step {index} of {total}: {step?.Text ?? RalphText.FinalFixStep}"));
        bool exit;
        // The flags the judge reads are this pass's (2026-10-20, a review: a message refused before its turn ran — no assistant, a picture the model
        // cannot see — left the last turn's, so a pass that sent nothing was judged as an ordinary one, or as stopped by an earlier Esc). The failure's
        // kind too (2026-11-23, review #78: a refused pass kept an earlier ToolCap, and was nudged on a step never sent).
        _lastTurnCancelled = false;
        _lastTurnFailed = true;
        _lastTurnFailure = TurnFailure.None;
        try
        {
            exit = await RunMessageAsync(message, images, cancellationToken, Llm.TurnMark.Pass).ConfigureAwait(false);
        }
        finally
        {
            _ralphPass = null;
        }

        // A pass that ended on its own without finish_step (2026-11-22, the session review: a reply of two blank lines was judged "no report"): asked
        // once, in the same conversation, to report — never after an Esc, a failure, a /exit, or a line the user typed or spoke meanwhile.
        // Never once the run's token budget is spent, this pass's tokens counted (2026-11-23, review #29).
        if (loop.Report is null && !exit && ReferenceEquals(_ralph, loop) && !_lastTurnCancelled && (!_lastTurnFailed || _lastTurnFailure == TurnFailure.ToolCap)
            && _ralphSpoken is null && !userSpoke() && !loop.BudgetSpent(PlanMeter()) && loop.TakeNudge())
        {
            string nudge = RalphText.NudgeLine(loop.Pass);
            DiagnosticLog.Info(AppCategory, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"ralph: pass {loop.Pass} nudged: no finish_step"));
            _ralphPass = (nudge, RalphText.SessionTitle(snapshot.Title, index, total, loop.Pass));
            _transcript.User(nudge);
            // The pass's own outcome, put back when the nudge fails (2026-11-23, review #34: the judge read the nudge's failure as the pass's, dropping
            // its pictures and saying the retry notice).
            bool passFailed = _lastTurnFailed;
            var passFailure = _lastTurnFailure;
            _lastTurnCancelled = false;
            _lastTurnFailed = true;
            _lastTurnFailure = TurnFailure.None;
            try
            {
                exit = await RunMessageAsync(RalphText.NudgeMessage, [], cancellationToken, Llm.TurnMark.Pass).ConfigureAwait(false);
            }
            finally
            {
                _ralphPass = null;
            }

            if (_lastTurnFailed && !_lastTurnCancelled)
            {
                _lastTurnFailed = passFailed;
                _lastTurnFailure = passFailure;
            }
        }

        if (!ReferenceEquals(_ralph, loop))
        {
            // A pane the pass ended under switched the profile or replaced the conversation (2026-10-19, the review): the loop went with it
            // (StopRalphOnReset kept its lock for this put-back, RunRalphAsync's finally lets it go), so the pass is not judged and the driver sends no
            // more. What it did to the plan's boxes and words is put back, its own tick too (2026-10-19, the third review: left, it stood unchecked and
            // a resume passed the step by).
            if (RalphJudge.PutBackUnjudged(files, path, lines, step, headed, new PlanChecks(snapshot.Verify, snapshot.Final)))
            {
                DiagnosticLog.Info(AppCategory, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"ralph: pass {loop.Pass} ended with its loop; its plan edits put back"));
            }

            // The report in step with the steps as put back (2026-11-23, review #74: EndRalph, which syncs, never runs for a dropped loop), the lock
            // still held: RunRalphAsync's finally lets it go.
            SyncAuditTicks(files, path);
            return (exit, RalphStop.Stopped);
        }

        var judged = await JudgeRalphPassAsync(loop, step, total, lines, headed, before, images.Count > 0, cancellationToken).ConfigureAwait(false);
        if (judged.Adopted && _executingPlan is { } executing)
        {
            // The check adopted (2026-11-24): stored again, so the session's save and a resume read it as the steps' check.
            _executingPlan = RalphStart.Stored(loop.Snapshot, executing.Requirement ?? "");
        }

        var stop = loop.EndPass(judged.Facts, PlanMeter());
        bool logged = RalphLogPass(loop, step, judged);
        _ralphTurn = null;
        if (stop is null && step is not null && judged.ByHand is { Choice: RalphCheckpointChoice.Redo } redo)
        {
            // The by-hand question's Redo (2026-10-21): the entry holds the answer already (LogPass), so the note reaches the next pass through it;
            // an entry that could not be written leaves it to the loop (later that day, a review: dropped, the next pass never saw it).
            ApplyRalphRedo(loop, step, judged, redo.Note, null, loop.Pass, entryLogged: logged);
        }

        if (exit)
        {
            return (true, stop ?? RalphStop.Stopped);
        }

        if (stop is null && loop.CheckpointDue && step is not null)
        {
            stop = await RalphCheckpointAsync(loop, step, judged, cancellationToken).ConfigureAwait(false);
        }

        return (false, stop);
    }

    /// <summary>The screen as the judge's host (<see cref="IRalphHost"/>): the transcript, the watch over a check, the review.</summary>
    private sealed class ScreenRalphHost(ChatScreen screen) : IRalphHost
    {
        public WorkingDirectory Files => screen.RalphFiles;

        public GitAccess? Git => screen._ralphGit ?? screen._git;

        public void Notice(string text) => screen._transcript.Notice(text);

        public void Tail(string tail) => screen.ShowTail(tail);

        public void Log(string line) => DiagnosticLog.Info(AppCategory, line);

        public Task<RalphCheckResult?> CheckAsync(string command, ShellKind shell, string label, CancellationToken cancellationToken) =>
            screen.RunRalphCheckAsync(screen.RalphFiles, command, shell, screen._effective(), label, cancellationToken);

        public Task<RalphVerdict?> ReviewAsync(RalphLoop loop, PlanStep step, FinishReport? report, RalphDelta delta, string appCheck, CancellationToken cancellationToken) =>
            screen.ReviewRalphStepAsync(loop, step, report, delta, appCheck, cancellationToken);

        public string? SaveAuditReport(string path, Audits.AuditReport report, DateTimeOffset now) => screen._audit.Save(path, report, now, screen.RalphFiles);

        public bool CanAsk => screen.RalphCanAsk();

        public Task<RalphCheckpointAnswer?> AskByHandAsync(PlanStep step, int total, string? summary, string? reviewerReason, string detail, CancellationToken cancellationToken) =>
            screen.AskRalphByHandAsync(step, total, summary, reviewerReason, detail, ring: true, cancellationToken);
    }

    /// <summary>The screen as a loop's start's host (<see cref="IRalphStartHost"/>): the transcript, the check under the watch, the confirm on both sides.</summary>
    private sealed class ScreenRalphStartHost(ChatScreen screen, WorkingDirectory files, AppSettingsData effective) : IRalphStartHost
    {
        public Task NoticeAsync(string text)
        {
            screen._transcript.Notice(text);
            return Task.CompletedTask;
        }

        public Task ErrorAsync(string text)
        {
            screen._transcript.Error(text);
            return Task.CompletedTask;
        }

        public Task TailAsync(string tail)
        {
            screen.ShowTail(tail);
            return Task.CompletedTask;
        }

        public string? Refusal(string command, ShellKind shell, out bool off) =>
            RalphVerifier.Refusal(command, shell, files.Root, files, effective, screen._interpreters.Locate, out off, missingScriptsPass: true);

        public string? MissingScript(string command, ShellKind shell) => RalphVerifier.MissingScript(command, shell, files);

        public Task<RalphCheckResult?> CheckAsync(string command, ShellKind shell, string label, CancellationToken cancellationToken) =>
            screen.RunRalphCheckAsync(files, command, shell, effective, label, cancellationToken);

        public async Task<bool> StartAnywayAsync(string command, CancellationToken cancellationToken)
        {
            if (await screen.RalphConfirmAsync(RalphText.FinalBaselineQuestion(command), cancellationToken).ConfigureAwait(false) is true)
            {
                return true;
            }

            screen._transcript.Notice(RalphText.BaselineRefusedNotice);
            return false;
        }
    }

    /// <summary>After a pass's turn: <see cref="RalphJudge.JudgeAsync"/> over the screen.</summary>
    private Task<RalphJudged> JudgeRalphPassAsync(RalphLoop loop, PlanStep? step, int total, IReadOnlyList<PlanStep> lines, bool headed, RalphSnapshotOfFiles before, bool hadPictures, CancellationToken cancellationToken) =>
        RalphJudge.JudgeAsync(new ScreenRalphHost(this), loop, step, total, lines, headed, before, hadPictures, _lastTurnCancelled, _lastTurnFailed, _executingPlan?.Requirement ?? "", _time, cancellationToken);

    /// <summary>A step's box set in the file (the loop's own tick), quietly.</summary>
    private void SetBox(string path, PlanStep step, bool ticked) => RalphJudge.SetBox(new ScreenRalphHost(this), path, step, ticked);

    /// <summary>The header's status and progress over the loop's leaves.</summary>
    private void MarkRalphProgress(string path) => RalphJudge.MarkProgress(RalphFiles, path, _executingPlan?.Requirement ?? "", _time);

    /// <summary>The pass's entry in the log, its learned facts merged (<see cref="RalphJudge.LogPass"/>), and a log line; false when the entry could not be written.</summary>
    private bool RalphLogPass(RalphLoop loop, PlanStep? step, RalphJudged judged)
    {
        string? problem = RalphJudge.LogPass(RalphFiles, loop, step, judged, _time);
        if (problem is not null)
        {
            _transcript.Warning(problem);
        }

        DiagnosticLog.Info(AppCategory, $"ralph: pass {loop.Pass} {(loop.History.Count > 0 ? loop.History[^1].Outcome : "none")}, check {judged.Check}, review {judged.Review}, {judged.Facts.Changed.Count} files changed");

        return problem is null;
    }

    /// <summary>Every step ticked: the final check (when there is one), its fix owed or the loop done (<see cref="RalphStart.FinalCheckAsync"/>).</summary>
    private Task<RalphStop?> RalphFinalCheckAsync(RalphLoop loop, CancellationToken cancellationToken) =>
        RalphStart.FinalCheckAsync(new ScreenRalphHost(this), loop, cancellationToken);

    /// <summary>
    /// A check run under the busy row and the watch (Esc, the page's Stop and the kill switch end it: a <see cref="KillScopeKind.Work"/> scope); null when
    /// it could not run. The command's police and policy are judged again before every run (2026-10-19, the review: a pass may rewrite the script the
    /// command runs, and the policy may have turned off): a refusal is said and comes back <see cref="RalphCheckKind.Refused"/> (2026-10-19, the fourth
    /// review: it came back as Esc's <see cref="RalphCheckKind.Cancelled"/>, so the loop stopped as the user's stop and the stop tone stayed silent).
    /// </summary>
    private async Task<RalphCheckResult?> RunRalphCheckAsync(WorkingDirectory files, string command, ShellKind shell, AppSettingsData effective, string label, CancellationToken cancellationToken)
    {
        // A script it runs isn't there yet (2026-10-24): not run, a failed check, asked before the police so one written in between is read.
        if (RalphVerifier.NotThereYet(command, shell, files, effective) is { } notThere)
        {
            return notThere;
        }

        string? refused = RalphVerifier.Refusal(command, shell, files.Root, files, effective, _interpreters.Locate, out bool off);
        if (refused is not null || off)
        {
            _transcript.Error(RalphText.CheckRefusedError(command, refused ?? RalphText.PolicyOffNowReason));
            return new RalphCheckResult(RalphCheckKind.Refused, null, "", TimeSpan.Zero);
        }

        RalphCheckResult? result = null;
        int seconds = Math.Clamp(effective.RalphLoopCheckTimeoutSeconds, AppSettingsData.MinRalphLoopCheckTimeoutSeconds, AppSettingsData.MaxRalphLoopCheckTimeoutSeconds);
        if (_ralph is { } running)
        {
            seconds = running.Snapshot.CheckTimeoutSeconds;
        }

        string workdir;
        try
        {
            workdir = files.EnsureExists();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            _transcript.Error(Files.FileText.CouldNot("create", files.Root, ex.Message));
            return null;
        }

        bool stopped = await WaitUnderWatchAsync(async token =>
        {
            using (_transcript.BeginBusy(label))
            {
                result = await _ralphVerifier.RunAsync(command, shell, workdir, TimeSpan.FromSeconds(seconds), RalphVerifier.ContainmentFor(command, shell, files, effective), token).ConfigureAwait(false);
            }
        }, KeySource.IsTurnCancel, cancellationToken, pointer: true).ConfigureAwait(false);
        if (stopped && result is null)
        {
            return new RalphCheckResult(RalphCheckKind.Cancelled, null, "", TimeSpan.Zero);
        }

        return result;
    }

    /// <summary>A check's tail on the transcript, the last lines dim.</summary>
    private void ShowTail(string tail)
    {
        foreach (string line in RalphText.TailLines(tail))
        {
            _transcript.ShellOutput(line, false);
        }
    }

    // ── The light reset and the stop ───────────────────────────────────────

    /// <summary>
    /// A fresh conversation for a pass: the rule and the boundary notice, the history, the traces, the conversation's usage, the session row (a pass
    /// gets one of its own), the title and the files seen (2026-10-20, a review: a file the last pass read stood as seen, so this pass's
    /// <c>write_file</c> overwrote one its conversation never read) — never the queue, plan or audit state, the advisors' links, the picture strip or the
    /// allows.
    /// </summary>
    private void ResetForPass(int pass, int step, int total, string title) =>
        ResetConversationLight(RalphText.Glyph + " " + RalphText.SessionTitle(title, step, total, pass));

    /// <summary>
    /// The light reset (2026-11-22, the session review: a loop's end left the last pass's history and session row live, so audits, plans and chat
    /// landed in sessions titled "Ralph: … pass N"): the rule and <paramref name="notice"/>, the history, the traces, the conversation's usage, the
    /// session row, the title, the files seen and the conversation's number (a <c>/cmd --bg</c> started before it ends shown, never kept) — never the
    /// queue, plan or audit state, the advisors' links, the picture strip, the <c>/mark</c> mark or the allows. A pass's start, a loop's end and a code
    /// audit's start; <c>/new</c> is <see cref="StartNewConversation"/>, which drops the queue and a paused plan too. <paramref name="quiet"/> leaves
    /// the rule and the notice out (2026-11-23, review #9: a code audit's start on a conversation with nothing in it); the rest still runs, since the
    /// session row or files seen can outlive an empty history.
    /// </summary>
    private void ResetConversationLight(string notice, bool quiet = false)
    {
        ForgetPin(quiet ? null : _transcript);   // a Ralph or audit pass, /code init: a fresh conversation never carries a set (2026-11-29, T1)
        if (!quiet)
        {
            using (_pane.Batch())
            {
                _transcript.Rule();
                _transcript.Notice(notice);
            }
        }

        _files.ForgetSeen();
        RalphFiles.ForgetSeen();
        _session.History.Clear();
        _lastTrace = null;
        _learnTrace = null;
        _session.Usage.ResetConversation();
        ForgetSessionRow(advisorLinks: false);
        RefreshSessionTitle();
        _conversation++;
    }

    /// <summary>
    /// A fix plan's findings brought in step with its steps at a loop's or a plain execute's end (2026-11-22, <see cref="Audits.AuditTicks.Sync"/>),
    /// saved through the session's audit (it may hold the report); a refusal is a warning.
    /// </summary>
    private void SyncAuditTicks(WorkingDirectory files, string planPath)
    {
        var outcome = Audits.AuditTicks.Sync(files, planPath, (p, r) => _audit.Save(p, r, _time.GetLocalNow(), files));
        foreach (string notice in outcome.Notices)
        {
            _transcript.Notice(notice);
        }

        if (outcome.Refusal is { } refusal)
        {
            _transcript.Warning(refusal);
        }

        foreach (string line in outcome.Logs)
        {
            DiagnosticLog.Info(AppCategory, line);
        }
    }

    /// <summary>
    /// The loop over: the summary, the stop's notice, the file and the state, the lock let go, then the stop tone for a stop the user did not cause.
    /// <paramref name="clicked"/> (2026-11-23): paused by 🔁's double-click on the lower rule, no line typed.
    /// </summary>
    private void EndRalph(RalphStop stop, bool clicked = false)
    {
        if (_ralph is not { } loop)
        {
            return;
        }

        string path = loop.Snapshot.Path;
        // The loop's own folder, whatever the settings say now (2026-10-19, the second review).
        var files = RalphFiles;
        _ralph = null;
        _ralphFiles = null;
        _ralphGit = null;
        _ralphTurn = null;
        _ralphStrip = null;
        _webUi.StatusNudge();
        var ended = RalphStart.End(files, loop, stop, _executingPlan?.Requirement ?? "", _time, clicked: clicked && stop == RalphStop.Paused);
        foreach (var (text, warning) in ended.Lines)
        {
            if (warning)
            {
                _transcript.Warning(text);
            }
            else
            {
                _transcript.Notice(text);
            }
        }

        if (stop != RalphStop.Locked)
        {
            // Another instance holds the plan on Locked: its findings are that one's to tick.
            SyncAuditTicks(files, path);
        }

        if (ended.Forget)
        {
            _executingPlan = null;
        }
        else if (_executingPlan is { Ralph: true } paused)
        {
            paused.Paused = true;
        }

        SavePlanState();
        DiagnosticLog.Info(AppCategory, $"ralph: stopped {path}: {RalphText.StopWord(stop)} after {loop.PassesThisRun} passes");
        // The next message starts a new conversation (2026-11-22, the user's call), but a typed line that paused the loop, or the wake phrase's
        // request, runs in the pass's (it may ask about the work), and a loop that ran no pass this run leaves the user's own chat alone. A pause
        // 🔁's double-click asked for (2026-11-23) has no line to run, so it starts afresh as any other stop.
        if ((stop != RalphStop.Paused || clicked) && _ralphSpoken is null && loop.PassesThisRun > 0)
        {
            DropUndoNote();
            ResetConversationLight(NewConversationNotice);
        }
        if (!RalphStart.UserCaused(stop))
        {
            RingStopTone(_effective().RalphLoopStopTone);
        }
    }

    /// <summary>A loop left with the conversation (a profile switch, <c>/new</c>, a hand-over reset): its lock let go, the state dropped; the file keeps everything.</summary>
    private void StopRalphOnReset()
    {
        if (_ralph is { } loop)
        {
            // A pass under way keeps the lock until its edits are put back (2026-10-19, the fifth review: let go here, another instance could take the
            // plan before RalphPassAsync's PutBackUnjudged rewrote it and cleared the in-pass mark): the driver lets it go then (RunRalphAsync's finally).
            if (!loop.InPass)
            {
                // Between passes, the report brought in step first (2026-11-23, review #74), under the lock; a pass under way syncs after its put-back.
                SyncAuditTicks(RalphFiles, loop.Snapshot.Path);
                RalphLog.Unlock(RalphFiles, loop.Snapshot.Path, RalphLog.Me);
            }

            _ralph = null;
            _ralphFiles = null;
            _ralphGit = null;
            _ralphTurn = null;
            _ralphPass = null;
            _ralphStrip = null;
            // The page's status row too (2026-10-20, a review: it kept showing the loop's step and pass after a profile switch or /new).
            _webUi.StatusNudge();
        }
    }

    /// <summary>
    /// <c>/plan open</c> leaves a paused loop (its log kept): a notice says how to run it again — on another plan too (2026-10-20, a review: opening
    /// another plan dropped the paused loop's state with no word, and bare <c>/plan ralph</c> then said nothing was paused).
    /// </summary>
    private void LeaveRalphOnOpen(string path)
    {
        if (_executingPlan is { Ralph: true, Path: { } paused })
        {
            _transcript.Notice(RalphText.LeftOnOpenNotice(paused));
        }
    }

    /// <summary><c>/plan show</c> outside plan mode while a loop runs or is paused: where it stands; false with none.</summary>
    private bool ShowRalph()
    {
        if (_executingPlan is not { Ralph: true, Path: { } path } stored)
        {
            return false;
        }

        // The folder the loop ran in (2026-10-20, a review: a paused loop read the plan and log of the folder /cwd moved to, a plan of the same name
        // there or none); elsewhere its plan is not read at all.
        var files = _ralphFiles ?? (RalphSnapshot.SameRoot(stored.Root, _files.Root) || stored.Root is null ? _files : null);
        string? text = files is null ? null : PlanFiles.ReadWhole(files, path);
        // The file whole, parsed once (2026-10-22, a review): the counts, and the step a resume would ask about, as the loop reads it.
        var steps = text is not null ? PlanSteps.Parse(text) : [];
        var counts = PlanSteps.Counts(steps);
        var log = _ralph is null && files is not null ? RalphLog.Read(files, path) : null;
        int pass = _ralph?.Pass ?? RalphLog.PassCount(log);
        if (files is null)
        {
            _transcript.Notice(RalphText.PausedElsewhereNotice(path, stored.Root!));
            return true;
        }

        bool paused = _ralph is null || stored.Paused;
        // Waiting on the user exactly when a resume would ask first (2026-10-21, RalphLog.AwaitingHand, the resume's own match): worked out only while paused.
        bool waiting = paused && text is not null && RalphLog.AwaitingHand(steps, log ?? RalphLog.Read(files, path)) is not null;
        foreach (string line in RalphText.ShowLines(path, counts.Item1, counts.Item2, pass, paused, RalphLog.PathFor(path), waiting))
        {
            _transcript.Notice(line);
        }

        return true;
    }

    // ── The checkpoint ─────────────────────────────────────────────────────

    /// <summary>
    /// The checkpoint after a step that stood (2026-10-18, <c>Plans › Checkpoint</c> above 0): Keep, Redo with a note (the step unticked, the
    /// note the next pass's), View the changes, or Stop — on the PC and the page at once, waiting until answered.
    /// </summary>
    private async Task<RalphStop?> RalphCheckpointAsync(RalphLoop loop, PlanStep step, RalphJudged judged, CancellationToken cancellationToken)
    {
        string summary = loop.History.Count > 0 ? loop.History[^1].Outcome : "";
        string caption = RalphText.CheckpointCaption(step.Index, PlanStepsCount(loop), step.Text, loop.Report?.Summary ?? summary);
        var answer = await AskRalphAsync(RalphAskKind.Checkpoint, caption, judged.Diff, cancellationToken).ConfigureAwait(false)
            ?? new RalphCheckpointAnswer(RalphCheckpointChoice.Keep, null);
        DiagnosticLog.Info(AppCategory, $"ralph: checkpoint after pass {loop.Pass}: {answer.Choice.ToString().ToLowerInvariant()}");
        string logText = RalphText.CheckpointLogText(answer.Choice, answer.Note);
        switch (answer.Choice)
        {
            case RalphCheckpointChoice.Redo:
                ApplyRalphRedo(loop, step, judged, answer.Note, logText, loop.Pass);
                return null;
            default:
                // Into the pass's log entry (2026-10-19, the fourth review: never written, a Redo's note was lost at a pause, a crash or a resume, and
                // the next pass read the entry as done); RecentNotes hands it on.
                if (RalphLog.SetCheckpoint(RalphFiles, loop.Snapshot.Path, loop.Pass, logText) is { } unlogged)
                {
                    _transcript.Warning(unlogged);
                }

                return answer.Choice == RalphCheckpointChoice.Stop ? RalphStop.UserStopped : null;
        }
    }

    /// <summary>
    /// A Redo on <paramref name="step"/> (the checkpoint's, 2026-10-18; the by-hand question's after a pass or at a resume, 2026-10-21): the answer written
    /// into pass <paramref name="pass"/>'s log entry when <paramref name="logText"/> is given (else the entry holds it already, the judge's
    /// <see cref="RalphJudge.LogPass"/>), the step's line as the judge left it and the parent it ticked unticked (none with no <paramref name="judged"/>:
    /// a resume's step is unticked already), the loop's counters started again, the header's progress written. The note goes to the next pass once
    /// (2026-10-20, a review: from the loop and from the log entry, through RecentNotes, in two wordings): through the log when the entry holds it,
    /// else from the loop. With no <paramref name="logText"/>, <paramref name="entryLogged"/> says whether the entry was written at all.
    /// </summary>
    private void ApplyRalphRedo(RalphLoop loop, PlanStep step, RalphJudged? judged, string? note, string? logText, int pass, bool entryLogged = true)
    {
        string path = loop.Snapshot.Path;
        bool logged = entryLogged;
        if (logText is not null && RalphLog.SetCheckpoint(RalphFiles, path, pass, logText, out logged) is { } unlogged)
        {
            _transcript.Warning(unlogged);
        }

        if (judged is not null)
        {
            // The step's line as the judge left it, and the parent it ticked (2026-10-19, the third review).
            SetBox(path, judged.Target ?? step, false);
            if (judged.Parent is { } parent)
            {
                SetBox(path, parent, false);
            }
        }

        loop.Redo(step, logged ? null : note);
        MarkRalphProgress(path);
    }

    // ── The by-hand question (2026-10-21, the plan at ~/.claude/plans/i-put-you-in-snoopy-perlis.md) ──

    /// <summary>
    /// Whether a Ralph question can be put to anyone now (2026-10-22, a review): the pane can show it, or the Web UI is on with a page open. With neither,
    /// the page-alone wait never ended, and an unattended loop hung with nothing on the PC saying so.
    /// </summary>
    private bool RalphCanAsk() => _menu.CanShowMenus() || (_effective().WebUi && _webUi.Events.Count > 0);

    /// <summary>
    /// The checkpoint's question or the by-hand one (<paramref name="kind"/>), on the PC and the page at once (2026-10-22, a review: each built its own
    /// ask, and they drifted: an empty note from the page was "" at one and null at the other): the kind's title and rows, <paramref name="caption"/> as
    /// the page's body, <paramref name="diff"/> to view. An empty note reads as none. A page choice the ask does not know is the kind's safe answer — Keep
    /// at the checkpoint, Stop at the by-hand question, where nothing must read as "it works" —; null when nobody answered. Stop when <c>/loop kill</c>
    /// closed it (2026-12-19).
    /// </summary>
    private async Task<RalphCheckpointAnswer?> AskRalphAsync(RalphAskKind kind, string caption, string diff, CancellationToken cancellationToken)
    {
        bool byHand = kind == RalphAskKind.ByHand;
        var rows = byHand ? RalphText.ByHandRows : RalphText.CheckpointRows;
        var spec = new WebAskSpec(byHand ? "ralphhand" : "ralphcheck", byHand ? RalphText.ByHandTitle : RalphText.CheckpointTitle,
            [new WebChoice("keep", rows[0]), new WebChoice("redo", rows[1]), new WebChoice("stop", rows[3])],
            Body: caption, Detail: diff.Length == 0 ? RalphText.NoChangesLine : diff, DetailLabel: rows[2], TextChoice: "redo");
        var unknown = new RalphCheckpointAnswer(byHand ? RalphCheckpointChoice.Stop : RalphCheckpointChoice.Keep, null);
        var menu = new RalphCheckpointMenu(_menuPane, _input, kind);
        RalphCheckpointAnswer? answered = null;
        bool killed = await UnderLoopAskAsync(async askToken =>
        {
            var outcome = await RaceAsync<RalphCheckpointAnswer?>(spec, token => menu.AskAsync(caption, diff, token), a => a.Choice switch
            {
                "keep" => new RalphCheckpointAnswer(RalphCheckpointChoice.Keep, null),
                "redo" => new RalphCheckpointAnswer(RalphCheckpointChoice.Redo, (a.Text ?? "").Trim() is { Length: > 0 } note ? note : null),
                "stop" => new RalphCheckpointAnswer(RalphCheckpointChoice.Stop, null),
                _ => unknown,
            }, byHand ? RalphText.ByHandPaneFailed : RalphText.CheckpointPaneFailed, askToken, bothSides: true).ConfigureAwait(false);
            answered = outcome.Value;
        }, cancellationToken).ConfigureAwait(false);
        return killed ? new RalphCheckpointAnswer(RalphCheckpointChoice.Stop, null) : answered;
    }

    /// <summary>
    /// The by-hand question on <paramref name="step"/>, step <c>Index</c> of <paramref name="total"/>, a step only a person can check: does it work? On
    /// the PC and the page at once (<see cref="AskRalphAsync"/>, the <c>ralphhand</c> ask), with <see cref="RalphText.ByHandCaption"/> (the check first,
    /// <see cref="RalphText.ByHandCheck"/>'s, so a cut drops the model's summary, never the check) and <paramref name="detail"/> to view;
    /// <paramref name="ring"/> rings <c>Plans › Ralph loop › Stop tone</c> as it opens (never at a resume: the user just typed the command). It waits until
    /// answered, even under checkpoint 0 — a deliberate exception to the rule that an unattended loop never waits (2026-10-20,
    /// <see cref="ReviewRalphStepAsync"/>'s fallback): the step cannot stand without it. No default reads as "it works": an unknown or empty page choice,
    /// Esc and a cancelled pane are Stop. Null with nobody to ask (<see cref="RalphCanAsk"/>, said before anything rings: 2026-10-22, a review, the tone
    /// rang for a question nobody could see, then again at the stop), or a pane that failed.
    /// </summary>
    private async Task<RalphCheckpointAnswer?> AskRalphByHandAsync(PlanStep step, int total, string? summary, string? reviewerReason, string detail, bool ring, CancellationToken cancellationToken)
    {
        if (!RalphCanAsk())
        {
            DiagnosticLog.Info(AppCategory, $"ralph: by-hand check on step {step.Index}: nobody to ask");
            return null;
        }

        if (ring)
        {
            RingStopTone(_effective().RalphLoopStopTone);
        }

        var (check, reason) = RalphText.ByHandCheck(step, reviewerReason);
        string caption = RalphText.ByHandCaption(check, step.Index, total, step.Text, reason, summary);
        var answer = await AskRalphAsync(RalphAskKind.ByHand, caption, detail, cancellationToken).ConfigureAwait(false);
        DiagnosticLog.Info(AppCategory, $"ralph: by-hand check on step {step.Index}: {answer?.Choice.ToString().ToLowerInvariant() ?? "nobody to ask"}");
        return answer;
    }

    /// <summary>
    /// What a resume's by-hand question came to (2026-10-22, <see cref="RalphResumeAskAsync"/>): a stop that ends the run before it begins, with the
    /// files the waiting step's passes changed; or a step "It works" ticked (<see cref="Ticked"/>); or a Redo of <see cref="Redo"/> whose
    /// <see cref="Note"/> the log entry could not hold, for the loop to carry. The default: nothing asked.
    /// </summary>
    private readonly record struct RalphResumeAsked(RalphStop? Stop, IReadOnlyList<string> Changed, bool Ticked, PlanStep? Redo, string? Note);

    /// <summary>
    /// A resume on a plan whose last pass left a by-hand question unanswered (2026-10-21, <see cref="RalphLog.AwaitingHand"/>: a Stop at the question,
    /// or nobody to ask): the question again before the baseline, with no tone, in <paramref name="files"/> (the loop's, pinned; the lock is held). It
    /// works ticks the step — a tick that could not be written stops the run, the entry left as it was (2026-10-22, a review: it recorded "works" over
    /// an unticked box, and the loop worked the step again) — its parent when every child stands and the header's progress, the entry saying so; Redo
    /// writes the note into that entry and the pass runs; Stop, a cancel and nobody to ask end the run before it begins.
    /// </summary>
    private async Task<RalphResumeAsked> RalphResumeAskAsync(WorkingDirectory files, string path, CancellationToken cancellationToken)
    {
        if (PlanFiles.ReadWhole(files, path) is not { } text)
        {
            return default;
        }

        var steps = PlanSteps.Parse(text);
        if (RalphLog.AwaitingHand(steps, RalphLog.Read(files, path)) is not { } waiting)
        {
            return default;
        }

        var (step, entry) = waiting;

        int total = PlanSteps.Counts(steps).Total;
        string detail = entry.Changed.Count == 0 ? "" : string.Join('\n', entry.Changed);
        RalphCheckpointAnswer? answer;
        try
        {
            answer = await AskRalphByHandAsync(step, total, entry.Summary, null, detail, ring: false, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // A Stop while it waits (2026-10-22, a review: thrown out of the start, after the loop was marked begun, it left the plan locked).
            answer = null;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return new RalphResumeAsked(RalphStop.Stopped, entry.Changed, false, null, null);
        }

        switch (answer?.Choice)
        {
            case null:
                _transcript.Notice(RalphText.NeedsYouNotice(step.Index, RalphText.ByHandCheck(step, null).Check));
                return new RalphResumeAsked(RalphStop.NeedsUser, entry.Changed, false, null, null);
            case RalphCheckpointChoice.Keep:
                if (PlanFiles.SetStepBox(files, path, step, true) is { } untickable)
                {
                    _transcript.Warning(untickable);
                    return new RalphResumeAsked(RalphStop.Stopped, entry.Changed, false, null, null);
                }

                RalphJudge.TickParent(new ScreenRalphHost(this), path, step);
                MarkRalphProgress(path);
                if (RalphLog.SetCheckpoint(files, path, entry.Pass, RalphText.ByHandWorksLog) is { } unlogged)
                {
                    _transcript.Warning(unlogged);
                }

                _transcript.Notice(RalphText.StepCheckedByYouNotice(step.Index, total, step.Text));
                return new RalphResumeAsked(null, [], true, null, null);
            case RalphCheckpointChoice.Redo:
                // The step is unticked already; the note reaches the next pass through the entry, else from the loop once it is built.
                if (RalphLog.SetCheckpoint(files, path, entry.Pass, RalphText.ByHandLogText(RalphHandCheck.Redo, answer.Note), out bool logged) is { } unwritten)
                {
                    _transcript.Warning(unwritten);
                }

                MarkRalphProgress(path);
                _transcript.Notice(RalphText.ByHandRedoNotice);
                return new RalphResumeAsked(null, [], false, step, logged ? null : answer.Note);
            default:
                return new RalphResumeAsked(RalphStop.UserStopped, entry.Changed, false, null, null);
        }
    }

    private int PlanStepsCount(RalphLoop loop) =>
        PlanFiles.ReadWhole(RalphFiles, loop.Snapshot.Path) is { } text ? PlanSteps.Counts(PlanSteps.Parse(PlanDocument.Body(text))).Total : 0;
}

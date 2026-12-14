using NeonSidekick.Files;
using NeonSidekick.Git;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Plans;
using NeonSidekick.Settings;
using NeonSidekick.Shell;

namespace NeonSidekick.App;

// ── The Ralph loop headless (2026-10-18, phase 7) ─────────────────────────

/// <summary>
/// The Ralph loop headless (2026-10-18): <c>/plan approve --ralph [passes]</c> while planning and <c>/plan ralph [name] [passes]</c> outside it, the
/// screen's rules without a pane — typing the command is the consent (no confirm), a failing verify baseline refuses with its tail (headless cannot
/// ask "start anyway?"; a failing final one is said and the loop goes on, 2026-10-19, the fourth review), no checkpoint and no asking tools, the cap
/// always. The start and the end are the screen's (<see cref="RalphStart"/>). Each pass is the next line sent without reading stdin (the gap review's
/// slot), echoed as its short line; after its turn the pass is judged by the screen's judge (<see cref="RalphJudge"/> over
/// <see cref="HeadlessRalphHost"/>), logged, and the next queued or the loop ended. Between passes the conversation is forgotten (the history,
/// the usage, the session row, the Claude ids, the advisors' threads, the files seen) and nothing else.
/// </summary>
public sealed partial class SidekickApp
{
    /// <summary>What a headless loop works with, set once per run (the headless loop's locals); the shell's allow list too (2026-10-19, <see cref="HeadlessCheckRefusal"/>).</summary>
    private sealed record HeadlessRalphContext(LlmSession Session, GitAccess Git, NeonAdvisorTool Advisor, Interpreters Interpreters, IRalphVerifier Verifier, CommandAllowList AllowList);

    /// <summary>
    /// A headless loop and the pass under way. <see cref="Files"/> and <see cref="Git"/> are pinned to the folder it started in (2026-10-19, the second
    /// review: the run's working directory follows the settings, so a change mid-run sent the judge, the stop's writes and the unlock elsewhere).
    /// </summary>
    private sealed class HeadlessRalph(RalphLoop loop, FinishStepTool tool, string requirement, WorkingDirectory files, GitAccess git)
    {
        public RalphLoop Loop { get; } = loop;
        public FinishStepTool Tool { get; } = tool;
        public string Requirement { get; } = requirement;
        public WorkingDirectory Files { get; } = files;
        public GitAccess Git { get; } = git;
        public PlanTurn? Turn { get; set; }
        public PlanStep? Step { get; set; }
        public int Total { get; set; }
        public RalphSnapshotOfFiles? Before { get; set; }
        public IReadOnlyList<PlanStep> Lines { get; set; } = [];
        public bool Headed { get; set; }
        public bool HadPictures { get; set; }

        /// <summary>The pass's own turn, kept at its nudge (2026-11-23, review #34): the judge reads it when the nudge's turn failed. Null otherwise.</summary>
        public HeadlessTurn? PassTurn { get; set; }

        public string Line { get; set; } = "";
        public string Title { get; set; } = "";

        /// <summary>Whether this loop has said <see cref="RalphText.HeadlessReviewConfirmFallbackNotice"/> (2026-11-20, #12): once a loop, as the screen's.</summary>
        public bool ConfirmFallbackSaid { get; set; }
    }

    /// <summary>The next line the headless loop sends without reading stdin: its text, its echo and its pictures.</summary>
    /// <remarks><paramref name="Fresh"/> false (2026-11-22, the nudge after a pass that called no finish_step) sends it in the pass's conversation.</remarks>
    private sealed record HeadlessNext(string Text, string Echo, IReadOnlyList<ImageAttachment> Images, bool Fresh = true);

    /// <summary>
    /// The headless judge's host: notices into a list printed after, the check run straight (its timeout the snapshot's, as the screen's: 2026-10-19,
    /// the second review, it read the live setting), the review the screen's reviewers; the loop's own folder and repository.
    /// </summary>
    private sealed class HeadlessRalphHost(SidekickApp app, HeadlessRalph ralph, HeadlessRalphContext context, List<string> notices, Audits.AuditSession? audit) : IRalphHost
    {
        public WorkingDirectory Files => ralph.Files;

        /// <summary>Through the run's audit session when there is one (it may hold the report), else the file alone (2026-11-22).</summary>
        public string? SaveAuditReport(string path, Audits.AuditReport report, DateTimeOffset now) =>
            audit is not null ? audit.Save(path, report, now, Files) : Audits.AuditFiles.Save(Files, path, report, now);

        public GitAccess? Git => ralph.Git;

        public void Notice(string text) => notices.Add(text);

        public void Tail(string tail) => notices.AddRange(RalphText.TailLines(tail).Select(l => "  " + l));

        public void Log(string line) => Diagnostics.DiagnosticLog.Info(ChatScreen.AppCategory, line);

        public async Task<RalphCheckResult?> CheckAsync(string command, ShellKind shell, string label, CancellationToken cancellationToken)
        {
            // A script it runs isn't there yet (2026-10-24): not run, a failed check, asked before the police so one written in between is read.
            if (RalphVerifier.NotThereYet(command, shell, Files, app.EffectiveSettings) is { } notThere)
            {
                return notThere;
            }

            // The police, the policy and the allow list again before every run (2026-10-19, the review): a pass may rewrite what the command runs.
            string? refused = HeadlessCheckRefusal(command, shell, Files, app.EffectiveSettings, context, out bool off);
            if (refused is not null || off)
            {
                notices.Add(RalphText.CheckRefusedError(command, refused ?? RalphText.PolicyOffNowReason));
                return new RalphCheckResult(RalphCheckKind.Refused, null, "", TimeSpan.Zero);
            }

            // A folder that cannot be made is said, the check not run (null), as the screen's is (2026-10-20, a review: it threw, and the loop failed).
            string workdir;
            try
            {
                workdir = Files.EnsureExists();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
            {
                notices.Add(FileText.CouldNot("create", Files.Root, ex.Message));
                return null;
            }

            var checkResult = await context.Verifier.RunAsync(command, shell, workdir, TimeSpan.FromSeconds(ralph.Loop.Snapshot.CheckTimeoutSeconds), RalphVerifier.ContainmentFor(command, shell, Files, app.EffectiveSettings), cancellationToken).ConfigureAwait(false);
            // A check can be the run's first isolated command (2026-12-01, gap review 12): its shell lines print with the check's notices.
            notices.AddRange(app.TakeHeadlessShellNotices());
            return checkResult;
        }

        public async Task<RalphVerdict?> ReviewAsync(RalphLoop loop, PlanStep step, FinishReport? report, RalphDelta delta, string appCheck, CancellationToken cancellationToken)
        {
            var effective = app.EffectiveSettings;
            // An advisor review Advisors › Confirm keeps from its advisors falls back to the model, said once a loop (2026-11-20, the mcp-ask
            // review's #12), as the screen's does; a reviewer that picks the model anyway says nothing.
            bool wanted = RalphReviewers.ByAdvisor(loop.Snapshot.Reviewer, app.HeadlessAdvisorsOffered());
            bool byAdvisor = wanted && !app.HeadlessAdvisorsConfirmBlocked();
            if (wanted && !byAdvisor && !ralph.ConfirmFallbackSaid)
            {
                ralph.ConfirmFallbackSaid = true;
                notices.Add(RalphText.HeadlessReviewConfirmFallbackNotice);
            }

            string request = RalphReviewers.Request(step, report, delta, context.Session.ContextLength?.Tokens ?? 0, appCheck);
            if (byAdvisor && effective.AdvisorConfirm)
            {
                // By advisor only through --allow advisor (2026-11-19): the review calls past the confirm, so it writes the allowance's line itself.
                HeadlessAllowances.LogAllowed(AllowKind.Advisor, AllowText.RalphReviewWhat(loop.Pass));
            }

            var (verdict, tokens) = byAdvisor
                ? await RalphReviewers.ByAdvisorAsync(context.Advisor, context.Session.Usage, request, effective, cancellationToken).ConfigureAwait(false)
                : await RalphReviewers.ByModelAsync(context.Session, Files, loop.Snapshot, step, request, effective.LlmPictureKeep, Llm.PictureBudget.MegabytesFor(effective, context.Session.Endpoint?.BaseUrl), ImageCodecs.Available, cancellationToken).ConfigureAwait(false);
            loop.AddReviewTokens(tokens);
            Log(RalphReviewers.LogLine(loop.Pass, byAdvisor, verdict));
            return cancellationToken.IsCancellationRequested ? null : verdict;
        }

        /// <summary>Nobody can be asked headless (2026-10-21): a by-hand step's check and review are not run (2026-10-22, a review).</summary>
        public bool CanAsk => false;

        /// <summary>Nobody can be asked headless (2026-10-21): the step stays unticked and the loop stops with <see cref="RalphStop.NeedsUser"/>.</summary>
        public Task<RalphCheckpointAnswer?> AskByHandAsync(PlanStep step, int total, string? summary, string? reviewerReason, string detail, CancellationToken cancellationToken) =>
            Task.FromResult<RalphCheckpointAnswer?>(null);
    }

    /// <summary>
    /// Headless as a loop's start's host (<see cref="IRalphStartHost"/>, 2026-10-19, the fourth review): its lines, the check run straight under the
    /// settings' timeout (no loop holds one yet), and its rule for a failing baseline — a failing verify refuses (nobody can be asked), a failing final
    /// one is said and the loop goes on, the steps still checked.
    /// </summary>
    private sealed class HeadlessRalphStartHost(SidekickApp app, HeadlessRalphContext context, WorkingDirectory files, AppSettingsData effective) : IRalphStartHost
    {
        public Task NoticeAsync(string text) => app.HeadlessNoticeLineAsync("[notice] " + text);

        public Task ErrorAsync(string text) => app.HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + text);

        public async Task TailAsync(string tail)
        {
            foreach (string line in RalphText.TailLines(tail))
            {
                await app.HeadlessNoticeLineAsync("[notice]   " + line).ConfigureAwait(false);
            }
        }

        public string? Refusal(string command, ShellKind shell, out bool off) => HeadlessCheckRefusal(command, shell, files, effective, context, out off, missingScriptsPass: true);

        public string? MissingScript(string command, ShellKind shell) => RalphVerifier.MissingScript(command, shell, files);

        public async Task<RalphCheckResult?> CheckAsync(string command, ShellKind shell, string label, CancellationToken cancellationToken)
        {
            if (RalphVerifier.NotThereYet(command, shell, files, app.EffectiveSettings) is { } notThere)
            {
                return notThere;
            }

            string? refused = HeadlessCheckRefusal(command, shell, files, app.EffectiveSettings, context, out bool off);
            if (refused is not null || off)
            {
                await ErrorAsync(RalphText.CheckRefusedError(command, refused ?? RalphText.PolicyOffNowReason)).ConfigureAwait(false);
                return new RalphCheckResult(RalphCheckKind.Refused, null, "", TimeSpan.Zero);
            }

            var checkResult = await context.Verifier.RunAsync(command, shell, files.EnsureExists(), TimeSpan.FromSeconds(RalphStart.CheckTimeoutSeconds(effective)), RalphVerifier.ContainmentFor(command, shell, files, effective), cancellationToken).ConfigureAwait(false);
            foreach (string shellNotice in app.TakeHeadlessShellNotices())
            {
                await NoticeAsync(shellNotice).ConfigureAwait(false);
            }

            return checkResult;
        }

        public async Task<bool> StartAnywayAsync(string command, CancellationToken cancellationToken)
        {
            await NoticeAsync(RalphText.FinalBaselineFailedNotice(command)).ConfigureAwait(false);
            return true;
        }
    }

    /// <summary>
    /// <c>/plan approve --ralph</c>, <c>/plan ralph</c> and a bad count headless: true when the line was one of them (said; a pass queued in
    /// <see cref="HeadlessPlanState.Next"/> when the loop began).
    /// </summary>
    private async Task<bool> HeadlessRalphCommandAsync(PlanSession plan, HeadlessPlanState state, WorkingDirectory files, ChatScreen.PlanCommand command, string rest, CancellationToken cancellationToken)
    {
        switch (command)
        {
            case ChatScreen.PlanCommand.BadRalphPasses when !plan.Active && state.Executing is not { Ralph: true } && ChatScreen.RalphDigitsPlan(files, rest) is not null:
                // A plan whose name is all digits (2026-10-20, a review), as on the screen.
                goto case ChatScreen.PlanCommand.Ralph;
            case ChatScreen.PlanCommand.BadRalphPasses:
                await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + RalphText.BadPassesError(rest)).ConfigureAwait(false);
                return true;
            case ChatScreen.PlanCommand.ApproveRalph:
            {
                if (plan.Path is not { } path)
                {
                    await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + PlanText.NothingPresentedError).ConfigureAwait(false);
                    return true;
                }

                if (PlanFiles.ReadWhole(files, path) is not { } read)
                {
                    await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + PlanText.PlanUnreadableError(path)).ConfigureAwait(false);
                    return true;
                }

                string text = PlanFiles.WithStepsNormalized(files, path, read);
                var header = PlanDocument.TryParse(text);
                int? passes = rest.Length == 0 ? null : int.Parse(rest, System.Globalization.CultureInfo.InvariantCulture);
                await HeadlessRalphBeginAsync(plan, state, files, path, PlanDocument.Body(text), header?.Verify, header?.Final, plan.Requirement, passes, fromPlanning: true, stored: null, cancellationToken).ConfigureAwait(false);
                return true;
            }

            case ChatScreen.PlanCommand.Ralph:
            {
                if (plan.Active)
                {
                    await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + RalphText.WhilePlanningError).ConfigureAwait(false);
                    return true;
                }

                ChatScreen.RalphArgs(rest, out string name, out int? passes, out _);
                if (name.Length == 0 && state.Executing is not { Ralph: true } && ChatScreen.RalphDigitsPlan(files, rest) is { } named)
                {
                    (name, passes) = (named, null);
                }

                if (name.Length == 0)
                {
                    if (state.Executing is { Ralph: true, Path: { } elsewhere } away && !RalphSnapshot.SameRoot(away.Root, files.Root))
                    {
                        // Its approved commands are the folder's it ran in (2026-10-19, the review): never run here.
                        await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + RalphText.ResumeElsewhereError(elsewhere, away.Root ?? "?")).ConfigureAwait(false);
                        return true;
                    }

                    if (state.Executing is { Ralph: true, Path: { } gone } && PlanFiles.ReadWhole(files, gone) is null)
                    {
                        // Gone, or past the read limit, while it was paused (2026-10-20, a review: headless said nothing was paused and kept the
                        // state), as the screen's resume says it and drops it.
                        state.Executing = null;
                        await HeadlessNoticeLineAsync("[notice] " + RalphText.StopNotice(RalphStop.PlanGone, gone, 0, 0)).ConfigureAwait(false);
                        return true;
                    }

                    if (state.Executing is { Ralph: true, Path: { } paused } stored && PlanFiles.ReadWhole(files, paused) is { } pausedText)
                    {
                        if (PlanDocument.TryParse(pausedText) is { Status: PlanStatus.Done or PlanStatus.Cancelled } over)
                        {
                            // Done or canceled while it was paused (2026-10-19, the fifth review): the state dropped, never run again.
                            state.Executing = null;
                            await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + RalphText.NotRunnableError(paused, over.Status)).ConfigureAwait(false);
                            return true;
                        }

                        await HeadlessRalphBeginAsync(plan, state, files, paused, PlanDocument.Body(PlanFiles.WithStepsNormalized(files, paused, pausedText)), stored.Verify, stored.Final, stored.Requirement, passes, fromPlanning: false, stored, cancellationToken).ConfigureAwait(false);
                        return true;
                    }

                    await HeadlessNoticeLineAsync("[notice] " + RalphText.NothingPausedNotice).ConfigureAwait(false);
                    await HeadlessListPlansAsync(files).ConfigureAwait(false);
                    return true;
                }

                if (PlanFiles.Resolve(files, name) is not { } path)
                {
                    await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + PlanText.NoSuchPlanError(name)).ConfigureAwait(false);
                    await HeadlessListPlansAsync(files).ConfigureAwait(false);
                    return true;
                }

                if (PlanFiles.ReadWhole(files, path) is not { } read)
                {
                    await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + PlanText.PickerUnreadableError(path)).ConfigureAwait(false);
                    return true;
                }

                string text = PlanFiles.WithStepsNormalized(files, path, read);
                var header = PlanDocument.TryParse(text);
                // A paused loop on it resumes only in the folder it ran in (2026-10-19); elsewhere the plan is this folder's, its header read afresh.
                var resumed = state.Executing is { Ralph: true, Path: { } same } held && string.Equals(same, path, StringComparison.Ordinal) && RalphSnapshot.SameRoot(held.Root, files.Root) ? held : null;
                if (header is { Status: PlanStatus.Done or PlanStatus.Cancelled } finished)
                {
                    if (resumed is not null)
                    {
                        state.Executing = null;
                    }

                    await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + RalphText.NotRunnableError(path, finished.Status)).ConfigureAwait(false);
                    return true;
                }

                string body = PlanDocument.Body(text);
                string requirement = header is { Requirement.Length: > 0 } ? header.Requirement : PlanDocument.FirstHeading(body) ?? path;
                // A resume runs only the commands its run was approved with (2026-10-19, the fifth review): a run approved with none never took up a
                // verify or final a pass wrote into the header since, as the screen's resume never has.
                await HeadlessRalphBeginAsync(plan, state, files, path, body, resumed is not null ? resumed.Verify : header?.Verify, resumed is not null ? resumed.Final : header?.Final,
                    resumed?.Requirement ?? requirement, passes, fromPlanning: false, resumed, cancellationToken).ConfigureAwait(false);
                return true;
            }

            default:
                return false;
        }
    }

    /// <summary>
    /// A headless loop begun (the screen's <c>BeginRalphAsync</c> without a confirm): steps, lock, baseline, mark, snapshot, then its first pass queued.
    /// A plan that may not suit a loop (later on 2026-10-18, <see cref="PlanFit"/>) is said before the start notice, and the loop goes on; not on a resume.
    /// </summary>
    private async Task HeadlessRalphBeginAsync(PlanSession plan, HeadlessPlanState state, WorkingDirectory files, string path, string body, string? verify, string? final, string requirement, int? passes, bool fromPlanning, Sessions.StoredPlan? stored, CancellationToken cancellationToken)
    {
        var context = state.RalphContext!;
        var effective = EffectiveSettings;
        if (!effective.LlmOfferTools)
        {
            await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + RalphText.NeedsToolsError).ConfigureAwait(false);
            return;
        }

        if (state.Audit is { Active: true })
        {
            // As the screen refuses it (2026-10-20, a review: the audit's directive and read-only tools won every pass's turn, so no pass saw
            // finish_step and the loop stalled).
            await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + RalphText.UnderAuditError).ConfigureAwait(false);
            return;
        }

        var steps = PlanSteps.Parse(body);
        if (PlanFit.StepsRefusal(body, steps) is { } noSteps)
        {
            // Named (2026-10-21): steps outside ## Steps get their own error, and the log says why nothing started, in the screen's words (2026-10-22).
            Diagnostics.DiagnosticLog.Info(ChatScreen.AppCategory, RalphText.NotStartedLogLine(path, noSteps));
            await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + noSteps).ConfigureAwait(false);
            return;
        }

        // The folder from the lock on (2026-10-19, the second review): everything the loop writes and checks is this one's.
        files = files.PinnedAt(files.Root);
        var owner = RalphLog.Me;
        if (!RalphLog.TryLock(files, path, owner, OwnerLock.LiveOwner, out string? lockRefusal))
        {
            await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + (lockRefusal ?? RalphLog.LockError(files, path))).ConfigureAwait(false);
            return;
        }

        // From the lock until the loop holds it (state.Ralph), a refusal or a throw lets the lock go (2026-10-19, the third review: a throw from the
        // baseline or a write left the plan locked against every instance).
        bool begun = false;
        try
        {
            await HeadlessRalphBeginLockedAsync(plan, state, context, files, path, body, steps, verify, final, requirement, passes, fromPlanning, stored, () => begun = true, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (!begun)
            {
                RalphLog.Unlock(files, path, owner);
            }
        }
    }

    /// <summary><see cref="HeadlessRalphBeginAsync"/> once the lock is held: <paramref name="begun"/> is called as the loop takes the lock over.</summary>
    private async Task HeadlessRalphBeginLockedAsync(PlanSession plan, HeadlessPlanState state, HeadlessRalphContext context, WorkingDirectory files, string path, string body, IReadOnlyList<PlanStep> steps, string? verify, string? final, string requirement, int? passes, bool fromPlanning, Sessions.StoredPlan? stored, Action begun, CancellationToken cancellationToken)
    {
        var effective = EffectiveSettings;
        var host = new HeadlessRalphStartHost(this, context, files, effective);
        // A pass the last run left unjudged (a crash, a kill): the plan put back as the judge would before anything reads it (2026-10-19, the third
        // and fourth reviews); one that deleted unfinished steps refuses this start.
        var (go, changed) = await RalphStart.RecoverAsync(host, files, path).ConfigureAwait(false);
        if (!go)
        {
            return;
        }

        if (changed && PlanFiles.ReadWhole(files, path) is { } fresh)
        {
            body = PlanDocument.Body(fresh);
            steps = PlanSteps.Parse(body);
        }

        // A by-hand question the last pass left unanswered (2026-10-21, the screen's resume question): headless cannot ask it, so a resume stops at once
        // with no pass, rather than spending one to stop at the same step — before the baseline since 2026-10-22 (a review: its checks ran for a resume
        // that stopped anyway, and a failing one refused it), and only on a resume (an old run's entry stopped a fresh start).
        if (stored is not null && PlanFiles.ReadWhole(files, path) is { } now && RalphLog.AwaitingHand(PlanSteps.Parse(now), RalphLog.Read(files, path)) is { } found)
        {
            var (waiting, entry) = found;
            await HeadlessNoticeLineAsync("[notice] " + RalphText.NeedsYouNotice(waiting.Index, RalphText.ByHandCheck(waiting, null).Check)).ConfigureAwait(false);
            foreach (string line in RalphStart.EndBeforeLoop(files, path, RalphStop.NeedsUser, entry.Changed, canAsk: false))
            {
                await HeadlessNoticeLineAsync("[notice] " + line.Trim()).ConfigureAwait(false);
            }

            if (state.Executing is { Ralph: true } pausedHere)
            {
                pausedHere.Paused = true;
            }

            return;
        }

        var shell = stored?.Shell is { } storedShell && ShellKinds.TryParse(storedShell, out var kind) ? kind : ShellKinds.Resolve(effective);
        if (CommandPolicy.Resolve(effective) != CommandPolicyMode.Off && (verify is { Length: > 0 } || final is { Length: > 0 }))
        {
            // Said before anything runs (2026-10-19, the review): the plan's header is model-written, and headless has no confirm to show it on.
            await host.NoticeAsync(RalphText.HeadlessChecksNotice(verify, final)).ConfigureAwait(false);
        }

        var baseline = await RalphStart.BaselineAsync(host, verify, final, stored?.FinalOnly ?? false, shell, cancellationToken).ConfigureAwait(false);
        if (baseline.Outcome != RalphBaselineOutcome.Go)
        {
            return;
        }

        if (fromPlanning)
        {
            plan.Exit();
            state.Draft = null;
        }

        if (PlanFiles.MarkFile(files, path, PlanStatus.Approved, _time.GetLocalNow(), requirement) is { } problem)
        {
            await HeadlessNoticeLineAsync("[notice] " + problem).ConfigureAwait(false);
        }

        // No checkpoint headless: nobody to answer it.
        var snapshot = RalphStart.Snapshot(path, files.Root, body, verify, final, baseline, shell, effective, 0, passes, RalphLog.Read(files, path));
        int remaining = PlanSteps.Leaves(steps).Count(s => !s.Ticked);
        var loop = new RalphLoop(snapshot, remaining);
        state.Ralph = new HeadlessRalph(loop, new FinishStepTool(() => state.Ralph?.Loop), requirement, files, new GitAccess(files, _time));
        // The loop holds the lock now: its end (or the run's) lets it go.
        begun();
        state.Executing = RalphStart.Stored(snapshot, requirement);
        state.Shown = null;
        RalphLog.SetHead(files, path, RalphStart.Head(snapshot, _time.GetLocalNow()));
        if (stored is null
            && PlanFit.Problems(body, new PlanChecks(verify, final), snapshot.Reviewer != RalphReviewer.Off,
                RalphText.InlineLimit((context.Session.ContextLength?.Tokens ?? 0) * Llm.ConversationCompactor.CharsPerToken, PlanText.SizeLimitOf(EffectiveSettings)), Audits.AuditTicks.OpenIdsOfPlan(files, path)) is { Count: > 0 } problems)
        {
            await HeadlessNoticeLineAsync("[notice] " + RalphText.FitNotice(problems)).ConfigureAwait(false);
        }

        await HeadlessNoticeLineAsync("[notice] " + (stored is not null ? RalphText.ResumedNotice(path, remaining, loop.Cap) : RalphText.StartedNotice(path, remaining, loop.Cap, snapshot.FinalOnly))).ConfigureAwait(false);
        if (stored is null && PlanSteps.Leaves(steps).Count(s => !s.Ticked && s.ByHand) is int byHand and > 0)
        {
            // Steps only a person can check (2026-10-21): nobody can be asked headless, so the loop stops at the first one; said on a start only.
            await HeadlessNoticeLineAsync("[notice] " + RalphText.ByHandHeadlessNotice(byHand)).ConfigureAwait(false);
        }

        await HeadlessRalphQueueAsync(state, files, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The loop's next move headless: a pass queued in <see cref="HeadlessPlanState.Next"/>, the final check run, or the loop ended. A throw (a check
    /// that could not start, a write) is said and ends the loop as a stop does, its lock let go (2026-10-19, the third review: it ran out of the
    /// run's line with the loop and its lock held).
    /// </summary>
    private async Task HeadlessRalphQueueAsync(HeadlessPlanState state, WorkingDirectory sandbox, CancellationToken cancellationToken)
    {
        try
        {
            await HeadlessRalphQueueCoreAsync(state, sandbox, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await HeadlessRalphEndAsync(state, sandbox, RalphStop.Stopped).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Diagnostics.DiagnosticLog.Error(ChatScreen.AppCategory, "ralph: the loop failed", ex);
            await HeadlessNoticeLineAsync("[notice] " + RalphText.LoopFailedError(Llm.Assistant.Explain(ex))).ConfigureAwait(false);
            // A crashed loop fails the run (2026-11-22, the review's #18), though it ends as a stop does.
            HeadlessFailInstead(RalphWord, RalphText.LoopFailedError(Llm.Assistant.Explain(ex)));
            await HeadlessRalphEndAsync(state, sandbox, RalphStop.Stopped).ConfigureAwait(false);
        }
    }

    private async Task HeadlessRalphQueueCoreAsync(HeadlessPlanState state, WorkingDirectory sandbox, CancellationToken cancellationToken)
    {
        var ralph = state.Ralph!;
        var loop = ralph.Loop;
        var context = state.RalphContext!;
        var files = ralph.Files;
        string path = loop.Snapshot.Path;
        while (true)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                await HeadlessRalphEndAsync(state, files, RalphStop.Stopped).ConfigureAwait(false);
                return;
            }

            if (PlanFiles.ReadWhole(files, path) is not { } text)
            {
                await HeadlessRalphEndAsync(state, files, RalphStop.PlanGone).ConfigureAwait(false);
                return;
            }

            if (!RalphSnapshot.SameRoot(sandbox.Root, loop.Snapshot.Root))
            {
                await HeadlessRalphEndAsync(state, files, RalphStop.WorkdirMoved).ConfigureAwait(false);
                return;
            }

            if (!RalphLog.StillHeld(files, path, OwnerLock.LiveOwner))
            {
                await HeadlessRalphEndAsync(state, files, RalphStop.Locked).ConfigureAwait(false);
                return;
            }

            string body = PlanDocument.Body(text);
            // The file whole (2026-10-19, the review): a step's line is the file's, so the loop's tick lands on that step and no other.
            var steps = PlanSteps.Parse(text);
            loop.SetChildren(steps);
            var next = loop.Next(steps, userSpoke: false);
            if (next.Kind == RalphNextKind.Stop)
            {
                await HeadlessRalphEndAsync(state, files, next.Stop ?? RalphStop.Stopped).ConfigureAwait(false);
                return;
            }

            if (next.Kind == RalphNextKind.FinalCheck)
            {
                // The screen's final check (RalphStart.FinalCheckAsync), its lines said after.
                var said = new List<string>();
                var stop = await RalphStart.FinalCheckAsync(new HeadlessRalphHost(this, ralph, context, said, state.Audit), loop, cancellationToken).ConfigureAwait(false);
                foreach (string line in said)
                {
                    await HeadlessNoticeLineAsync("[notice] " + line).ConfigureAwait(false);
                }

                if (stop is { } stopped)
                {
                    await HeadlessRalphEndAsync(state, files, stopped).ConfigureAwait(false);
                    return;
                }

                continue;
            }

            var effective = EffectiveSettings;
            var snapshot = loop.Snapshot;
            var step = next.Kind == RalphNextKind.FinalFix ? null : next.Step;
            int total = PlanSteps.Leaves(steps).Count();
            int index = step?.Index ?? total;
            string? finalTail = step is null ? loop.TakeFinalTail() : null;
            var log = RalphLog.Read(files, path);
            // The tree before the pass, ahead of its mark (the screen's order).
            ralph.Before = RalphChanges.Snapshot(files, ralph.Git, cancellationToken);
            loop.BeginPass(step, HeadlessPlanMeter(context.Session));
            // The task lines as the pass begins, the file's (steps was parsed from it whole): what the judge pairs the lines after with, and what a
            // start after a crash puts back (the in-pass mark keeps them, the final fix's too: 2026-10-19, the fourth review).
            ralph.Lines = PlanSteps.Flat(steps);
            ralph.Headed = PlanSteps.HasStepsHeading(body);
            if (RalphLog.MarkInPass(files, path, step, ralph.Lines, ralph.Headed, log, PlanDocument.Stamp(text)) is { } unmarked)
            {
                Diagnostics.DiagnosticLog.Info(ChatScreen.AppCategory, "ralph: " + unmarked);
            }

            string? notes = RalphLog.JoinNotes(loop.TakeNotes(), step is null ? null : RalphLog.RecentNotes(log, step.Text, step.Twins > 1 ? step.Index : null));
            string directive = RalphText.Directive(path, index, total, step?.Text ?? RalphText.FinalFixStep, step?.DoneWhen, snapshot.CheckFor(step),
                snapshot.Reviewer != RalphReviewer.Off && step is not null, canAsk: false, notes, RalphLog.LearnedText(log), finalFix: step is null, byHand: step?.ByHand ?? false,
                pending: snapshot.FinalOnly && !snapshot.Unchecked ? snapshot.Verify : null);
            ralph.Turn = new PlanTurn(directive, ralph.Tool);
            ralph.Step = step;
            ralph.Total = total;
            int windowChars = (context.Session.ContextLength?.Tokens ?? 0) * Llm.ConversationCompactor.CharsPerToken;
            string message = step is null
                ? RalphText.FinalFixMessage(path, snapshot.FinalCheck ?? "", finalTail ?? "")
                : RalphText.PassMessage(path, body, index, total, step.Text, step.DoneWhen, windowChars, PlanText.SizeLimitOf(EffectiveSettings));
            IReadOnlyList<ImageAttachment> images = [];
            if (!loop.DropPicturesNext)
            {
                images = PlanReferences.ForRun(files, path, body, step, effective.LlmPictureKeep, Llm.PictureBudget.MegabytesFor(effective, context.Session.Endpoint?.BaseUrl), ImageCodecs.Available, out _);
            }

            loop.DropPicturesNext = false;
            ralph.HadPictures = images.Count > 0;
            ralph.PassTurn = null;
            ralph.Line = step is null ? RalphText.FinalFixLine(loop.Pass) : RalphText.TranscriptLine(loop.Pass, index, total, step.Text);
            ralph.Title = RalphText.SessionTitle(snapshot.Title, index, total, loop.Pass);
            Diagnostics.DiagnosticLog.Info(ChatScreen.AppCategory, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"ralph: pass {loop.Pass}, step {index} of {total}: {step?.Text ?? RalphText.FinalFixStep}"));
            state.Next = new HeadlessNext(message, ralph.Line, images);
            return;
        }
    }

    /// <summary>After a headless pass's turn: judged, ended, logged and said; then the next pass queued or the loop ended.</summary>
    private async Task HeadlessRalphAfterTurnAsync(HeadlessPlanState state, WorkingDirectory sandbox, HeadlessTurn turn, CancellationToken cancellationToken)
    {
        var ralph = state.Ralph!;
        var loop = ralph.Loop;
        var files = ralph.Files;
        // A pass that ended on its own without finish_step (2026-11-22, the screen's twin): asked once to report, in the pass's own conversation and
        // row, judged once after that turn (the loop stays in its pass).
        // Never once the run's token budget is spent, this pass's tokens counted (2026-11-23, review #29).
        if (loop.Report is null && !turn.Cancelled && (!turn.Failed || turn.Failure == Llm.TurnFailure.ToolCap)
            && !loop.BudgetSpent(HeadlessPlanMeter(state.RalphContext!.Session)) && loop.TakeNudge())
        {
            Diagnostics.DiagnosticLog.Info(ChatScreen.AppCategory, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"ralph: pass {loop.Pass} nudged: no finish_step"));
            ralph.PassTurn = turn;
            state.Next = new HeadlessNext(RalphText.NudgeMessage, RalphText.NudgeLine(loop.Pass), [], Fresh: false);
            return;
        }

        // A nudge that failed (2026-11-23, review #34): the pass is judged by its own turn, not the nudge's failure.
        if (ralph.PassTurn is { } passTurn && turn.Failed && !turn.Cancelled)
        {
            turn = passTurn;
        }

        ralph.PassTurn = null;

        var notices = new List<string>();
        var host = new HeadlessRalphHost(this, ralph, state.RalphContext!, notices, state.Audit);
        RalphStop? stop;
        try
        {
            var judged = await RalphJudge.JudgeAsync(host, loop, ralph.Step, ralph.Total, ralph.Lines, ralph.Headed, ralph.Before!, ralph.HadPictures, turn.Cancelled, turn.Failed, ralph.Requirement, _time, cancellationToken).ConfigureAwait(false);
            if (judged.Adopted)
            {
                state.Executing = RalphStart.Stored(loop.Snapshot, ralph.Requirement);   // the check adopted (2026-11-24): saved and resumed as checked
            }

            stop = loop.EndPass(judged.Facts, HeadlessPlanMeter(state.RalphContext!.Session));
            if (RalphJudge.LogPass(files, loop, ralph.Step, judged, _time) is { } problem)
            {
                notices.Add(problem);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            stop = RalphStop.Stopped;
        }
        catch (Exception ex)
        {
            // The judgment threw (2026-10-19, the second review, the screen's twin): said, and the loop ends as a stop does, its lock let go.
            Diagnostics.DiagnosticLog.Error(ChatScreen.AppCategory, "ralph: the loop failed", ex);
            notices.Add(RalphText.LoopFailedError(Llm.Assistant.Explain(ex)));
            HeadlessFailInstead(RalphWord, RalphText.LoopFailedError(Llm.Assistant.Explain(ex)));
            stop = RalphStop.Stopped;
        }

        ralph.Turn = null;
        foreach (string line in notices)
        {
            await HeadlessNoticeLineAsync("[notice] " + line).ConfigureAwait(false);
        }

        if (stop is { } stopped)
        {
            await HeadlessRalphEndAsync(state, files, stopped).ConfigureAwait(false);
            return;
        }

        // The loop goes on (2026-11-21, #41): a pass it judged and carries past, a retry among them, is no failed run; how the loop ends is.
        _headlessFailures.BackTo(_turnFailMark);
        await HeadlessRalphQueueAsync(state, sandbox, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A headless loop over: the summary, the stop's notice, the file and the state, the lock let go.</summary>
    private async Task HeadlessRalphEndAsync(HeadlessPlanState state, WorkingDirectory files, RalphStop stop)
    {
        if (state.Ralph is not { } ralph)
        {
            return;
        }

        var loop = ralph.Loop;
        // The loop's own folder, whatever the settings say now (2026-10-19, the second review).
        files = ralph.Files;
        state.Ralph = null;
        state.Next = null;
        // Nobody is asked headless: a by-hand stop tells the user to tick the box once they have checked it.
        var ended = RalphStart.End(files, loop, stop, ralph.Requirement, _time, canAsk: false);
        foreach (var (text, _) in ended.Lines)
        {
            await HeadlessNoticeLineAsync("[notice] " + text.Trim()).ConfigureAwait(false);
        }

        if (stop != RalphStop.Locked)
        {
            foreach (string line in HeadlessSyncAuditTicks(state, files, loop.Snapshot.Path))
            {
                await HeadlessNoticeLineAsync("[notice] " + line).ConfigureAwait(false);
            }
        }

        // A loop that ended short of done is a failed run (2026-11-21, #41); a stop the user made (Ctrl+C, a typed line) is not. Its stop names
        // the line in place of what a pass before it noted (2026-11-22, the review's #97), in the summary's words, never the enum's (#64).
        if (stop is not (RalphStop.Done or RalphStop.Paused or RalphStop.Stopped or RalphStop.UserStopped))
        {
            HeadlessFailInstead(RalphWord, HeadlessText.Stopped(RalphText.StopWord(stop)));
        }

        if (ended.Forget)
        {
            state.Executing = null;
        }
        else if (state.Executing is { Ralph: true } paused)
        {
            paused.Paused = true;
        }

        // The line after the loop starts a new session (2026-11-22, the user's call), but not after a typed line paused it, nor after a loop that ran
        // no pass this run (the user's own conversation).
        state.FreshNext = stop is not RalphStop.Paused && loop.PassesThisRun > 0;
    }

    /// <summary>
    /// A fix plan's findings brought in step with its steps (2026-11-22, <see cref="Audits.AuditTicks.Sync"/>), saved through the run's audit when there
    /// is one; the lines to say (a refusal among them).
    /// </summary>
    private List<string> HeadlessSyncAuditTicks(HeadlessPlanState state, WorkingDirectory files, string planPath)
    {
        var audit = state.Audit;
        var outcome = Audits.AuditTicks.Sync(files, planPath, (p, r) => audit is not null ? audit.Save(p, r, _time.GetLocalNow(), files) : Audits.AuditFiles.Save(files, p, r, _time.GetLocalNow()));
        foreach (string line in outcome.Logs)
        {
            Diagnostics.DiagnosticLog.Info(ChatScreen.AppCategory, line);
        }

        return [.. outcome.Notices, .. outcome.Refusal is { } refusal ? [refusal] : Array.Empty<string>()];
    }

    /// <summary>
    /// A headless loop dropped with the conversation or the run (its lock let go; the file keeps everything). A pass under way is not judged: what it did
    /// to the plan's boxes and words is put back first, its own tick too (2026-10-19, the third review). Then the report is brought in step with the
    /// steps, before the lock goes (2026-11-23, review #74, the screen's twin); the lines to say.
    /// </summary>
    private List<string> HeadlessRalphDrop(HeadlessPlanState state)
    {
        var lines = new List<string>();
        if (state.Ralph is { } ralph)
        {
            if (ralph.Loop.InPass)
            {
                RalphJudge.PutBackUnjudged(ralph.Files, ralph.Loop.Snapshot.Path, ralph.Lines, ralph.Step, ralph.Headed, new PlanChecks(ralph.Loop.Snapshot.Verify, ralph.Loop.Snapshot.Final));
            }

            lines.AddRange(HeadlessSyncAuditTicks(state, ralph.Files, ralph.Loop.Snapshot.Path));
            RalphLog.Unlock(ralph.Files, ralph.Loop.Snapshot.Path, RalphLog.Me);
            state.Ralph = null;
            state.Next = null;
        }

        return lines;
    }

    /// <summary>
    /// Why a check may not run headless now (2026-10-19, the review): the police's refusal, a shell not installed, or — under <c>Shell command
    /// policy</c> ask, where nobody can be asked — a command not on the allow list, as <c>run_command</c>'s would be; null when it may.
    /// <paramref name="off"/> says the policy is off (no refusal: the loop's start reads it as "the steps go unchecked").
    /// <paramref name="missingScriptsPass"/> is the start's pre-check alone (<see cref="RalphVerifier.Refusal"/>).
    /// </summary>
    private static string? HeadlessCheckRefusal(string command, ShellKind shell, WorkingDirectory files, AppSettingsData effective, HeadlessRalphContext context, out bool off, bool missingScriptsPass = false)
    {
        if (RalphVerifier.Refusal(command, shell, files.Root, files, effective, context.Interpreters.Locate, out off, missingScriptsPass) is { } police)
        {
            return police;
        }

        if (!off && CommandPolicy.Resolve(effective) == CommandPolicyMode.Ask && CommandPrefix.All(command, shell) is var prefixes && (prefixes.Count == 0 || !context.AllowList.AllowsAll(prefixes)))
        {
            return RalphText.HeadlessAskRefusedError(command);
        }

        return null;
    }

}

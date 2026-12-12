using NeonSidekick.Audits;
using NeonSidekick.Diagnostics;
using NeonSidekick.Files;
using NeonSidekick.Llm;
using NeonSidekick.Plans;
using NeonSidekick.Settings;

namespace NeonSidekick.App;

/// <summary>
/// <c>/code-audit</c> headless (2026-10-18): the screen's words and refusals as <c>[notice]</c> / <c>[error]</c> lines, every pass sent as the
/// next line without reading stdin (the gap review's slot), and the end said with the no-pane lines (<c>/code-audit fix</c>, <c>open</c>),
/// since there is no pane. A limit of 0 is <see cref="AppSettingsData.MaxCodeAuditPasses"/> (no Esc here); under <c>Advisors › Confirm</c> a
/// reviewer other than the model falls back to the model (no confirm to ask on).
/// </summary>
public sealed partial class SidekickApp
{
    /// <summary>
    /// A <c>/code-audit</c> line: the text to send as the next turn (a pass's message, or plan mode's requirement for <c>fix</c>), or null when
    /// the line is done (a list, a report, a refusal).
    /// </summary>
    private async Task<string?> HeadlessAuditAsync(AuditSession audit, PlanSession plan, HeadlessPlanState state, WorkingDirectory files, Git.GitAccess git, string args, Func<PlanPassMeter> meter, CancellationToken cancellationToken)
    {
        string? Existing(string word)
        {
            if (AuditPath.Of(files, word, out _) is not { } path || files.Resolve(path, forWrite: false, out string full) != FileOutcome.Ok)
            {
                return null;
            }

            return File.Exists(full) || Directory.Exists(full) ? path : null;
        }

        var parsed = AuditCommand.Parse(args, Existing);
        if (parsed.Error is { } error)
        {
            await HeadlessErrorAsync(error).ConfigureAwait(false);
            return null;
        }

        if (parsed.Verb == AuditVerb.Open)
        {
            await HeadlessShowAuditAsync(files, parsed.Name).ConfigureAwait(false);
            return null;
        }

        if (parsed.Verb == AuditVerb.Fix)
        {
            if (plan.Active)
            {
                await HeadlessErrorAsync(AuditText.PlanningError).ConfigureAwait(false);
                return null;
            }

            if (!EffectiveSettings.LlmOfferTools)
            {
                await HeadlessErrorAsync(PlanText.NeedsToolsError).ConfigureAwait(false);
                return null;
            }

            if (await HeadlessReportPathAsync(files, parsed.Name).ConfigureAwait(false) is not { } fixPath)
            {
                return null;
            }

            // Another NeonSidekick auditing it (2026-10-29), as on the screen: read, marked and saved holding the lock (2026-10-30, review F2).
            string name = Path.GetFileNameWithoutExtension(fixPath);
            List<string> open = [];
            string? problem = null, unsaved = null;
            if (!AuditFiles.WithLock(files, fixPath, () =>
            {
                if (AuditFiles.Read(files, fixPath) is not { } fixing)
                {
                    problem = AuditText.ReportUnreadable(fixPath);
                    return;
                }

                open = fixing.Open.Select(f => f.Id).ToList();
                if (open.Count == 0)
                {
                    problem = AuditText.NoOpenFindings(name);
                    return;
                }

                fixing.Header = fixing.Header with { Status = AuditStatus.Fixing };
                unsaved = audit.Save(fixPath, fixing, _time.GetLocalNow(), files);
            }, out string? locked))
            {
                await HeadlessErrorAsync(locked!).ConfigureAwait(false);
                return null;
            }

            if (problem is not null)
            {
                await HeadlessErrorAsync(problem).ConfigureAwait(false);
                return null;
            }

            if (unsaved is not null)
            {
                await HeadlessNoticeLineAsync("[notice] " + unsaved).ConfigureAwait(false);
            }

            await HeadlessNoticeLineAsync("[notice] " + AuditText.FixingNotice(name, parsed.Name is null)).ConfigureAwait(false);
            // As headless /plan and the screen's EnterPlanAsync (2026-10-20, a review: the plan carried out, or a paused Ralph loop, and a draft
            // stayed, so the fix's planning turns said done notices about the old plan and a bare /plan ralph resumed it).
            state.Executing = null;
            state.Draft = null;
            plan.Enter(AuditText.FixRequirement(fixPath, open));
            await HeadlessNoticeLineAsync("[notice] " + PlanText.EnteredNotice).ConfigureAwait(false);
            return plan.Requirement;
        }

        // A start or a resume: the screen's refusals (plan mode on, tools off, read_file not offered).
        if (plan.Active)
        {
            await HeadlessErrorAsync(AuditText.PlanningError).ConfigureAwait(false);
            return null;
        }

        if (!EffectiveSettings.LlmOfferTools)
        {
            await HeadlessErrorAsync(AuditText.NeedsToolsError).ConfigureAwait(false);
            return null;
        }

        if (!EffectiveSettings.FileTools || ToolsText.DisabledSet(EffectiveSettings.ToolsDisabled).Contains(Llm.Tools.ReadFileTool.ToolName))
        {
            await HeadlessErrorAsync(AuditText.NeedsReadFileError).ConfigureAwait(false);
            return null;
        }

        string path;
        AuditScopeRequest request;
        IReadOnlyList<string> focus;
        string brief;
        PlanReviewer? named;
        if (parsed.Verb == AuditVerb.Resume)
        {
            if (await HeadlessReportPathAsync(files, parsed.Name).ConfigureAwait(false) is not { } resumed)
            {
                return null;
            }

            if (AuditFiles.Read(files, resumed) is not { } report)
            {
                await HeadlessErrorAsync(AuditText.ReportUnreadable(resumed)).ConfigureAwait(false);
                return null;
            }

            var (fromHeader, problem) = AuditCommand.ScopeFromHeader(report.Header.Scope, Existing);
            if (problem is not null)
            {
                await HeadlessErrorAsync(problem).ConfigureAwait(false);
                return null;
            }

            path = resumed;
            request = fromHeader!;
            focus = report.Header.Focus;
            brief = report.Header.Brief;
            named = parsed.Reviewer ?? PlanText.ParseReviewer(report.Header.Reviewer);
        }
        else
        {
            path = "";
            request = parsed.Scope!;
            focus = parsed.Focus ?? AuditFocus.Normalize(EffectiveSettings.CodeAuditFocus);
            brief = parsed.Brief;
            named = parsed.Reviewer;
        }

        var resolved = AuditScopes.Resolve(files, git, request, cancellationToken);
        if (resolved.Scope is not { } scope)
        {
            await HeadlessErrorAsync(resolved.Error ?? AuditText.NothingToAudit("")).ConfigureAwait(false);
            return null;
        }

        var reviewer = named ?? PlanReviewer.Model;
        if (reviewer != PlanReviewer.Model && HeadlessAdvisorsOffered() && HeadlessAdvisorsConfirmBlocked())
        {
            // Advisors › Confirm without --allow advisor (2026-11-20, #105): every advisor call would be refused, so the model audits alone.
            reviewer = PlanReviewer.Model;
            await HeadlessNoticeLineAsync("[notice] " + AuditText.ConfirmFallbackNotice).ConfigureAwait(false);
        }

        int limit = parsed.Passes ?? EffectiveSettings.CodeAuditPasses;
        if (limit <= 0)
        {
            await HeadlessNoticeLineAsync("[notice] " + AuditText.HeadlessCapNotice(AppSettingsData.MaxCodeAuditPasses, fromCommand: parsed.Passes is not null)).ConfigureAwait(false);
        }

        var now = _time.GetLocalNow();
        bool resuming = parsed.Verb == AuditVerb.Resume;
        string? stepError = null;
        // The report's lock before it is written (2026-10-29), as on the screen, the next free name tried for a start (2026-10-30, review F3); a
        // resume's before its fresh read. A refusal or a throw between the hold and the start lets it go (AuditSession.Begin).
        var loop = audit.Begin(resuming ? path : AuditFiles.Choose(files, scope.NameLabel, now), chosen =>
        {
            AuditReport report;
            if (resuming)
            {
                // Read again after the listing (2026-10-20, a review: a report gone or cut meanwhile threw past the null-forgiving read).
                if (AuditFiles.Read(files, chosen) is not { } fresh)
                {
                    stepError = AuditText.ReportUnreadable(chosen);
                    return null;
                }

                report = fresh;
                report.Header = report.Header with { Status = AuditStatus.Auditing, Reviewer = PlanText.ReviewerWord(reviewer) };
            }
            else
            {
                report = new AuditReport
                {
                    Label = scope.Label,
                    Header = new AuditHeader(AuditStatus.Auditing, AuditText.PassesLine(0, 0, 0, scope.Files.Count + scope.MoreFiles), scope.Words, focus, brief, PlanText.ReviewerWord(reviewer), 1, now, now),
                    CoverageScope = scope.Files.Count + scope.MoreFiles,
                };
            }

            if (audit.Save(chosen, report, now, files) is { } failed)
            {
                stepError = failed;
                return null;
            }

            // confirm's clean count kept when the fallback above made the model the reviewer, as the gap review's.
            int clean = named == PlanReviewer.Confirm ? Math.Max(2, EffectiveSettings.CodeAuditCleanPasses) : EffectiveSettings.CodeAuditCleanPasses;
            return audit.Start(chosen, scope, focus, brief, reviewer, HeadlessGapLimit(limit), clean, EffectiveSettings.CodeAuditLowKeepsStreak, EffectiveSettings.ConfirmFocusByChange);
        }, out string? lockError, out string? unlocked, another: resuming ? null : () => AuditFiles.Choose(files, scope.NameLabel, now));
        if (loop is null)
        {
            await HeadlessErrorAsync(lockError ?? stepError ?? AuditText.ReportUnreadable(path)).ConfigureAwait(false);
            return null;
        }

        path = audit.Path!;
        if (resuming)
        {
            await HeadlessNoticeLineAsync("[notice] " + AuditText.ResumedNotice(Path.GetFileNameWithoutExtension(path), parsed.Name is null)).ConfigureAwait(false);
            if (AuditText.CommitsNotice(scope) is { } resumedCommits)
            {
                await HeadlessNoticeLineAsync("[notice] " + resumedCommits).ConfigureAwait(false);
            }

            if (scope.Cut)
            {
                await HeadlessNoticeLineAsync("[notice] " + AuditText.ScopeCutNotice).ConfigureAwait(false);
            }
        }

        if (unlocked is not null)
        {
            await HeadlessNoticeLineAsync("[notice] " + unlocked).ConfigureAwait(false);
        }

        if (parsed.Verb == AuditVerb.Start)
        {
            await HeadlessNoticeLineAsync("[notice] " + AuditText.StartedNotice(scope.Label, scope.Files.Count, scope.MoreFiles, scope.Skipped, audit.Focus, loop.Limit, path, scope.Cut)).ConfigureAwait(false);
            // A commit scope's own notice (2026-11-25), as the screen prints it.
            if (AuditText.CommitsNotice(scope) is { } commits)
            {
                await HeadlessNoticeLineAsync("[notice] " + commits).ConfigureAwait(false);
            }
        }

        if (loop.CleanLowered)
        {
            await HeadlessNoticeLineAsync("[notice] " + AuditText.CleanLoweredNotice(loop.Limit, loop.CleanAsked)).ConfigureAwait(false);
        }

        // A started audit, new or resumed, runs in a new session (2026-11-22, the user's call): the dispatch takes it before the pass is sent. The pass
        // meter counts session totals, which a conversation's reset leaves alone.
        state.FreshNext = true;
        return HeadlessBeginAuditPass(audit, files, loop, meter());
    }

    /// <summary>The next pass begun, its message (the reviewer the model when no advisor is offered).</summary>
    private string HeadlessBeginAuditPass(AuditSession audit, WorkingDirectory files, PlanGapLoop loop, PlanPassMeter? meter) =>
        HeadlessBeginAuditPass(audit, loop, meter, AuditFiles.Read(audit.Files, audit.Path!)?.StallBody());

    /// <summary><see cref="HeadlessBeginAuditPass(AuditSession, WorkingDirectory, PlanGapLoop, PlanPassMeter?)"/> over a stall body just read.</summary>
    private string HeadlessBeginAuditPass(AuditSession audit, PlanGapLoop loop, PlanPassMeter? meter, string? body)
    {
        bool offered = HeadlessAdvisorsOffered();
        loop.BeginPass(body, meter, offered);
        ChatScreen.LogAuditFocus(audit.Focus, loop);
        string focus = AuditFocus.PassFocus(audit.Focus, loop.Focus + 1).Short;
        return AuditText.PassMessage(audit.Scope!.Label, audit.Path!, loop.Pass, loop.Limit, offered ? loop.PassReviewer : PlanReviewer.Model, focus, loop.CleanStreak, loop.LastLight);
    }

    /// <summary>
    /// After a headless turn while an audit runs, the screen's <c>TakeAuditPass</c> without a pane or a queue: the coverage merged, the pass
    /// judged and said into <paramref name="lines"/>, then the next pass's message, or null once the audit is over (its summary, the report's
    /// status, the stop's line and the no-pane lines).
    /// </summary>
    private string? HeadlessAuditAfterTurn(AuditSession audit, WorkingDirectory files, HeadlessTurn turn, IReadOnlyDictionary<string, SeenStamp>? viewedMark, List<string> lines, out bool retry, PlanPassMeter? meter)
    {
        retry = false;
        if (audit.Running is not { Pending: false } loop || audit.Path is not { } path)
        {
            return null;
        }

        bool cancelled = turn.Cancelled;
        bool turnFailed = turn.Failed;

        // The report is the audit's own folder's, whatever the working directory is now (2026-10-19); a move ends the audit, as on the screen.
        bool moved = audit.Moved;
        string root = audit.Root!;
        files = audit.Files;
        if (!audit.StillHolds())
        {
            // Another NeonSidekick took the report's lock over (2026-10-29), as on the screen: nothing more written, the sidecar included. Checked on a
            // move too (2026-10-30, review F111: the moved path merged the sidecar and saved the header unchecked).
            lines.Add(AuditText.LockLostNotice(audit.Name));
            HeadlessFail(AuditWord, HeadlessText.Stopped(AuditText.LockLostNotice(audit.Name)));
            loop.Next(false, userSpoke: false, null, meter);
            lines.AddRange(AuditText.ReviewSummaryLines(loop.History, PlanGapStop.Stopped, loop.CleanPasses, audit.Focus));
            audit.Stop();
            return null;
        }
        // A failed turn is no pass that ended on its own (2026-10-20, a review: headless counted it as one, and kept sending passes to a server that
        // was down), but one the tool cap ended is (2026-11-17); then the screen's order, with no message ever waiting: one retry, one follow-up.
        // A move goes on to the merge and stops, so neither is taken then.
        bool onItsOwn = !cancelled && (!turnFailed || turn.Failure == TurnFailure.ToolCap) && !moved;
        loop.NoteAdvisor(turn.Trace.ToolNames.Contains(Llm.Tools.NeonAdvisorTool.ToolName, StringComparer.Ordinal));
        if (!moved && !cancelled && turnFailed && turn.Failure == TurnFailure.Transient && loop.TakeRetry())
        {
            // Before the merge: the dropped turn's reads are forgotten, so the retry is asked for those files again.
            DiagnosticLog.Info(ChatScreen.AppCategory, AuditText.RetryLogLine(loop.Pass, null));
            if (viewedMark is not null)
            {
                audit.ForgetViewedSince(viewedMark);
            }

            lines.Add(AuditText.RetryNotice(audit.Name, loop.Pass, HeadlessPassRetryWaitForTests));
            retry = true;
            return null;
        }

        if (onItsOwn && loop.Presented == 0 && loop.TakeFollowUp())
        {
            DiagnosticLog.Info(ChatScreen.AppCategory, AuditText.FollowUpLogLine(loop.Pass, turn.Failure == TurnFailure.ToolCap));
            return AuditText.FollowUpMessage(audit.Name, loop.Pass);
        }

        // The coverage once (2026-10-20, a review), and the pass recorded on a move too, as on the screen.
        var coverage = audit.Coverage();
        AuditFiles.MergeCoverage(files, path, coverage.Viewed);
        string? body = AuditFiles.Read(files, path)?.StallBody();
        var next = loop.Next(onItsOwn, userSpoke: false, body, meter);
        var stop = moved ? PlanGapStop.Stopped : next;
        bool advisorAsked = loop.AdvisorAskedThisPass;
        DiagnosticLog.Info(ChatScreen.AppCategory, AuditText.PassLogLine(loop.Pass, loop.PassGaps.Count, loop.PassMinor.Count, loop.PassClean, advisorAsked, loop.History.Count > 0 ? loop.History[^1] : null, loop.PassLight.Count));
        DiagnosticLog.Info(ChatScreen.AppCategory, AuditText.ShadowLogLine(loop.Pass, audit.EndShadowPass(loop.Pass), loop.CleanPasses, stop, loop.PassClean, loop.CleanCount));
        if (stop is not { } reason)
        {
            lines.Add(loop.PassGaps.Count > 0
                ? AuditText.PassDoneNotice(loop.Pass, loop.Limit, loop.PassGaps.Count, loop.PassMinor.Count, coverage.Read, coverage.Scope)
                : AuditText.CleanPassNotice(loop.Pass, loop.Limit, loop.CleanCount, loop.CleanPasses, loop.PassLight.Count));
            return HeadlessBeginAuditPass(audit, loop, meter, body);
        }

        string name = audit.Name;
        // A cancelled pass (Ctrl+C) is no failed run (2026-11-22, the review's #45); a move or a pass that failed is.
        if (reason == PlanGapStop.Stopped && (moved || !turn.Cancelled))
        {
            HeadlessFail(AuditWord, HeadlessText.Stopped(moved ? HeadlessText.FolderMovedWord : HeadlessText.PassStalledWord));
        }

        lines.AddRange(AuditText.ReviewSummaryLines(loop.History, reason, loop.CleanPasses, audit.Focus, coverage.Read, coverage.Scope));
        int clean = reason == PlanGapStop.Converged ? loop.CleanPasses : loop.PassClean ? loop.CleanCount : 0;
        bool anyOpen = false;
        if (AuditFiles.Read(files, path) is { } report)
        {
            report.CoverageRead = coverage.Read;
            report.CoverageScope = coverage.Scope;
            report.Header = report.Header with
            {
                Status = reason == PlanGapStop.Converged ? AuditStatus.Converged : AuditStatus.Stopped,
                Passes = AuditText.PassesLine(loop.Pass, clean, coverage.Read, coverage.Scope, reason),
            };
            anyOpen = report.OpenCount > 0;
            if (audit.Save(path, report, _time.GetLocalNow(), files) is { } failed)
            {
                lines.Add(failed);
            }
        }

        audit.Stop();
        lines.Add(moved ? AuditText.WorkdirMovedNotice(name, root)
            : reason == PlanGapStop.Converged ? AuditText.ConvergedNotice(name, loop.Pass, loop.CleanPasses, coverage.Read, coverage.Scope, pane: false, coverage.Unread.Count, loop.StreakLight)
            : AuditText.StopNotice(reason, name, loop.Pass, loop.PassLight.Count > 0));
        if (reason is PlanGapStop.Converged or PlanGapStop.Limit or PlanGapStop.Stalled or PlanGapStop.Unconfirmed)
        {
            lines.AddRange(AuditText.NoPaneLines(name, anyOpen));
        }

        return null;
    }

    /// <summary>The report a name names, or the newest; null, said, when there is none.</summary>
    private async Task<string?> HeadlessReportPathAsync(WorkingDirectory files, string? name)
    {
        if (name is null)
        {
            // The newest no other NeonSidekick is auditing (2026-10-30, review F4), as on the screen.
            var listings = AuditFiles.List(files);
            if (AuditFiles.Newest(listings) is { } first)
            {
                return first.Path;
            }

            await HeadlessNoticeLineAsync("[notice] " + (listings.FirstOrDefault(r => r.Elsewhere) is { } held ? AuditText.OnlyElsewhereNotice(held.Name) : AuditText.NoReportsNotice)).ConfigureAwait(false);
            return null;
        }

        if (AuditFiles.Resolve(files, name) is { } path)
        {
            return path;
        }

        await HeadlessErrorAsync(AuditText.NoSuchReport(name)).ConfigureAwait(false);
        return null;
    }

    /// <summary><c>/code-audit open [name]</c> headless: the list, or the report's lines, as notices.</summary>
    private async Task HeadlessShowAuditAsync(WorkingDirectory files, string? name)
    {
        if (name is null)
        {
            var reports = AuditFiles.List(files);
            if (reports.Count == 0)
            {
                await HeadlessNoticeLineAsync("[notice] " + AuditText.NoReportsNotice).ConfigureAwait(false);
                return;
            }

            foreach (var report in reports)
            {
                await HeadlessNoticeLineAsync("[notice] " + AuditText.ListLine(report).Trim()).ConfigureAwait(false);
            }

            return;
        }

        if (AuditFiles.Resolve(files, name) is not { } path)
        {
            await HeadlessErrorAsync(AuditText.NoSuchReport(name)).ConfigureAwait(false);
            return;
        }

        if (AuditFiles.ReadWhole(files, path) is not { } text)
        {
            await HeadlessErrorAsync(AuditText.ReportUnreadable(path)).ConfigureAwait(false);
            return;
        }

        foreach (string line in AuditReport.Normalize(text).TrimEnd('\n').Split('\n'))
        {
            await HeadlessNoticeLineAsync("[notice] " + line).ConfigureAwait(false);
        }
    }

    private Task HeadlessErrorAsync(string error) =>
        HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + (error.StartsWith("Error: ", StringComparison.Ordinal) ? error[7..] : error));
}

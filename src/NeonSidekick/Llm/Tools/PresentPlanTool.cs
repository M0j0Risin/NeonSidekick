using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Diagnostics;
using NeonSidekick.Files;
using NeonSidekick.Plans;

namespace NeonSidekick.Llm.Tools;

/// <summary>
/// The model's way out of plan mode (2026-09-26): <c>present_plan(title, markdown, name?)</c> saves the
/// whole plan as <c>.neon/plans/&lt;name&gt;.md</c> under the working directory (<see cref="PlanSlug"/>; the first
/// save picks the path, every revision after overwrites it) with the header the app owns
/// (<see cref="PlanDocument"/>), then asks the user through the seam it is built over — the screen's
/// approval pane, headless's "saved" — and answers with what they chose (<see cref="PlanText"/>). An
/// approval is noted on the <see cref="PlanSession"/>, and the screen carries the plan out when the
/// turn ends: the tool list is the turn's, so the plan cannot start inside the reply that planned it.
/// A cancel marks the file and ends plan mode here. Offered only while planning, whatever the File
/// tools setting says — the write goes through <see cref="WorkingDirectory.WriteText"/>, atomic and
/// inside the sandbox. The <see cref="SaveMemoryTool"/> pattern throughout.
/// <para>The gap-closing loop (2026-10-13, the user's ask, <see cref="PlanGapLoop"/>): a <c>Close gaps…</c> verdict starts
/// one; while a pass runs, <c>gaps</c> lists what the revision closed and the pane is not shown — only a revision with no gaps
/// goes back to the user, with a note saying how the loop ended.</para>
/// <para>Clean passes in a row (2026-10-17, <see cref="PlanGapLoop.CleanPasses"/>): an empty <c>gaps</c> ends the review only when the loop
/// would converge on it; otherwise the pass is marked clean and the next starts by itself. An empty <c>gaps</c> must come with <c>checked</c>,
/// what the pass looked at, and <c>minor</c> lists small fixes that are not gaps, which never break the streak. Every argument is checked
/// before the unchanged test and the save, so a refused call saves and counts nothing. A convergence moves the loop to
/// <see cref="PlanSession.Finished"/>, so the pane it opens can start another review or end plan mode without losing it.</para>
/// </summary>
public sealed class PresentPlanTool : AIFunction, IRefusesPrunedStubs
{
    /// <inheritdoc/>
    public IReadOnlyCollection<string> StubArguments { get; } = [MarkdownArgument];

    public const string ToolName = "present_plan";

    public const string TitleArgument = "title";
    public const string NameArgument = "name";
    public const string MarkdownArgument = "markdown";
    public const string GapsArgument = "gaps";
    public const string CheckedArgument = "checked";
    public const string MinorArgument = "minor";
    public const string VerifyArgument = "verify";
    public const string FinalArgument = "final";

    /// <summary>
    /// The schema's text, the plan size limit in its markdown description as <c>{limit}</c> (2026-12-08, the user's ask: <c>Plan size limit</c>), filled
    /// by <see cref="SchemaFor"/>.
    /// </summary>
    private const string SchemaText =
        """
        {
          "type": "object",
          "properties": {
            "title": { "type": "string", "description": "A short title for the plan, a few words." },
            "name": { "type": "string", "description": "A short kebab-case file name saying what the plan does, like add-contributing-guide. Optional: the title is used when it is missing. Ignored after the first presentation, which fixes the file." },
            "markdown": { "type": "string", "description": "The whole plan as Markdown, under {limit} characters: # title, ## Goal, ## Context, ## Steps (- [ ] checkboxes, each small enough for a fresh session to do and check in one sitting, each with an indented Done when: line), ## Files and areas, ## Risks, ## Verification." },
            "gaps": { "type": "array", "items": { "type": "string" }, "description": "Only during a gap review: one short line for each gap this revision closed, each starting with [high], [medium] or [low]; empty when none is left." },
            "checked": { "type": "array", "items": { "type": "string" }, "description": "Only during a gap review, with gaps empty: one short line for each part of the plan you checked this pass." },
            "minor": { "type": "array", "items": { "type": "string" }, "description": "Only during a gap review: one short line for each small fix this revision made that is not a gap (wording, formatting, a clarification nobody would stop over)." },
            "verify": { "type": "string", "description": "Optional: a quick command on one line that checks the project (it builds, or its tests pass), run by the app after each step when the plan is carried out step by step. Only a command you have seen this project use (its README, CI file or scripts), such as dotnet build, npm test, cargo test or pytest -q; never a guess. Left out, a revision keeps the plan's; empty clears it." },
            "final": { "type": "string", "description": "Optional: a slower, whole check on one line, run once when every step is done, from the project as verify is. Left out, a revision keeps the plan's; empty clears it." }
          },
          "required": ["title", "markdown"]
        }
        """;

    /// <summary>The schema for a plan size limit of <paramref name="limit"/> characters (2026-12-08). Pure.</summary>
    public static JsonElement SchemaFor(int limit) => ToolSchema.Parse(SchemaText.Replace("{limit}", RalphText.Count(limit), StringComparison.Ordinal));

    // The schema parsed for the limit in force, kept until the limit changes: the screen builds the tool once, so a setting changed mid-session
    // reaches the model's next request. A reference, so a request on another thread reads a whole pair.
    private KeptSchema? _schema;

    private sealed record KeptSchema(int Limit, JsonElement Schema);

    private readonly PlanSession _session;
    private readonly WorkingDirectory _files;
    private readonly TimeProvider _time;
    private readonly Func<PlanPresentation, CancellationToken, Task<PlanVerdict>> _review;
    private readonly Func<int> _gapLimit;
    private readonly Func<int> _cleanPasses;
    // Confirm focus by change (2026-11-18, Phase 3 item 3): read when the verdict starts a review; null keeps it off.
    private readonly Func<bool>? _focusByChange;
    private readonly Func<string, string, string>? _references;
    private readonly Func<int> _inlineLimit;
    private readonly Func<int> _sizeLimit;
    private readonly Action<PlanGapLoop>? _converged;

    /// <param name="review">Shows the saved plan and waits for the user's verdict; the token is the turn's.</param>
    /// <param name="gapLimit">The gap-closing loop's pass limit (0 for none), read when a <c>Close gaps…</c> verdict starts one; null for the default.</param>
    /// <param name="cleanPasses">The clean passes in a row that loop ends on (2026-10-17), read with the limit; null for the default.</param>
    /// <param name="references">
    /// The pictures seam (2026-10-18, <c>PlanReferences</c>): the plan's path and body to the body with its <c>## References</c> reconciled,
    /// the conversation's pictures saved beside the plan first; null saves the body as sent (headless without pictures, the tests).
    /// </param>
    /// <param name="inlineLimit">
    /// The most characters of a plan a Ralph pass sends whole (later on 2026-10-18, <see cref="RalphText.InlineLimit"/> over the session's window), read
    /// for each gap pass's measure (<see cref="PlanFit.Read"/>, <see cref="PlanFit.TooLong"/>); null for <see cref="RalphText.InlinePlanChars"/>.
    /// </param>
    /// <param name="sizeLimit">
    /// The plan size limit (2026-12-08, the user's ask: <c>Plan size limit</c>, <see cref="PlanText.SizeLimitOf"/>), read at each call for the schema, the
    /// over-limit refusal and each gap pass's count; null for <see cref="PlanText.PlanSizeLimit"/>.
    /// </param>
    /// <param name="converged">
    /// Called once as a gap review converges, before its approval pane opens (2026-10-21, the screen's <c>Plans › Gap review › Stop tone</c>: the pane waits
    /// inside the turn, and the review's end is said only once it is answered), with the loop, whose <see cref="PlanGapLoop.TakeRing"/> says the ring
    /// is taken (2026-10-22); null for none (headless, the tests).
    /// </param>
    public PresentPlanTool(PlanSession session, WorkingDirectory files, TimeProvider time, Func<PlanPresentation, CancellationToken, Task<PlanVerdict>> review, Func<int>? gapLimit = null, Func<int>? cleanPasses = null, Func<string, string, string>? references = null, Func<int>? inlineLimit = null, Action<PlanGapLoop>? converged = null, Func<bool>? focusByChange = null, Func<int>? sizeLimit = null)
    {
        _sizeLimit = sizeLimit ?? (() => PlanText.PlanSizeLimit);
        _focusByChange = focusByChange;
        _converged = converged;
        _references = references;
        _inlineLimit = inlineLimit ?? (() => RalphText.InlinePlanChars);
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _files = files ?? throw new ArgumentNullException(nameof(files));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _review = review ?? throw new ArgumentNullException(nameof(review));
        _gapLimit = gapLimit ?? (() => Settings.AppSettingsData.DefaultPlanGapPasses);
        _cleanPasses = cleanPasses ?? (() => Settings.AppSettingsData.DefaultPlanGapCleanPasses);
    }

    public override string Name => ToolName;

    public override string Description => PlanText.ToolDescription;

    public override JsonElement JsonSchema
    {
        get
        {
            int limit = _sizeLimit();
            var kept = _schema;
            if (kept is null || kept.Limit != limit)
            {
                kept = new KeptSchema(limit, SchemaFor(limit));
                _schema = kept;
            }

            return kept.Schema;
        }
    }

    protected override async ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        if (!_session.Active)
        {
            return PlanText.NotPlanningResult;
        }

        if (_session.Approved is not null)
        {
            return PlanText.AlreadyApprovedResult;
        }

        // One revision a gap pass (2026-11-17, the severity bench: csv-import-1's pass 2 saved revisions 3 to 6 and then a clean one past "call no
        // more tools", 546k tokens, and the clean one counted the pass clean though it checked only its own fixes): once a pass saved, a later call
        // in it is refused before anything is read or saved, so a call that would also be refused for its arguments isn't sent back to retry first.
        // The next pass reviews the revision on disk. A refused call leaves Presented 0, so retries and follow-ups stand.
        if (_session.Closing is { Pending: false, Converged: false, Presented: > 0 })
        {
            return PlanText.PassAlreadySavedResult(_session.Path ?? "", _session.Revision);
        }

        string title = ToolArguments.ReadString(arguments, TitleArgument).Trim();
        string markdown = ToolArguments.ReadString(arguments, MarkdownArgument);
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return PlanText.MarkdownRequired;
        }

        // A superseded presentation's stub copied back (2026-10-18, ConversationCompactor.StubSupersededPlans) would be saved as the plan.
        if (ConversationCompactor.IsPrunedStub(markdown))
        {
            return PlanText.MarkdownStubSent;
        }

        if (title.Length == 0)
        {
            return PlanText.TitleRequired;
        }

        // A check runs as the header keeps it, on one line (2026-10-19): one sent on several would be shown as several and run as one.
        var checks = Checks(arguments);
        if (checks is { Verify: { } multiVerify } && IsMultiLine(multiVerify))
        {
            return PlanText.CheckOneLineResult(VerifyArgument);
        }

        if (checks is { Final: { } multiFinal } && IsMultiLine(multiFinal))
        {
            return PlanText.CheckOneLineResult(FinalArgument);
        }

        // A pass of the gap-closing loop under way (2026-10-13); outside one (or once it converged) gaps is ignored.
        var loop = _session.Closing is { Pending: false, Converged: false } running ? running : null;
        IReadOnlyList<string> gaps = [];
        IReadOnlyList<string> @checked = [];
        IReadOnlyList<string> minor = [];
        if (loop is not null)
        {
            // Every argument checked before anything is saved or counted (2026-10-17).
            if (!ToolArguments.TryReadStringList(arguments, GapsArgument, out var sent, out string raw))
            {
                return PlanText.GapsInvalidResult(raw);
            }

            if (!ToolArguments.TryReadStringList(arguments, CheckedArgument, out var looked, out string rawChecked))
            {
                return PlanText.CheckedInvalidResult(rawChecked);
            }

            if (!ToolArguments.TryReadStringList(arguments, MinorArgument, out var fixes, out string rawMinor))
            {
                return PlanText.MinorInvalidResult(rawMinor);
            }

            gaps = Lines(sent);
            @checked = Lines(looked);
            minor = Lines(fixes);
            if (gaps.Count == 0 && @checked.Count == 0)
            {
                // "0 gaps" shows its work (2026-10-17, the user's pick): a clean report says what it checked.
                return PlanText.CheckedRequiredResult;
            }

            // A clean pass on a plan with a structural problem (2026-10-21 for steps no loop can read: a plan of ### [ ] headings read as zero
            // steps, and the reviewers converged on it; every structural problem since 2026-10-22, the user's call after a review: the result called
            // each a gap while the review converged anyway): refused as above, nothing saved, no pass counted, the body measured as the save would
            // write it. A pass that never presents again ends NoRevision. The length is never one (PlanFit.TooLong).
            if (gaps.Count == 0 && PlanFit.Read(PlanDocument.SavedBody(title, markdown), null, reviewed: true, _inlineLimit()).Structural is { Count: > 0 } structural)
            {
                return PlanText.ShapeCleanResult(structural);
            }

            // A gap revision with a structural problem (2026-11-18, phase 3 item 2, known problems up front; the one-revision bench: 6 of 12 runs
            // saved one, and each cost the next pass): sent back once a pass before anything is saved, so the pass fixes it in its one revision.
            // Nothing is counted, so Presented stays 0 and the next call is no second save. The refusal is taken last, so a call without a problem
            // never spends it; once spent, the pass's next call is saved as before and its result names what is left.
            if (gaps.Count > 0 && PlanFit.Structural(PlanDocument.SavedBody(title, markdown)) is { Count: > 0 } shape && loop.TakeShapeRefusal())
            {
                return PlanText.ShapeGapResult(shape);
            }

            // A revision over the plan size limit (20,000 by default; 2026-11-24, the session log review: a third of a 21-pass review trimmed to it, a pass each): sent back
            // once a pass, gap and clean reports alike, so the trim happens in this pass as a minor fix. Taken last, as the shape refusal is; the
            // pass's next call is saved as it is and its result says the count.
            if (PlanDocument.CapChars(PlanDocument.SavedBody(title, markdown)) is var capChars && capChars > _sizeLimit() && loop.TakeCapRefusal())
            {
                return PlanText.OverCapResult(capChars, _sizeLimit());
            }
        }

        // The file as the pass found it, read once (2026-11-17): the unchanged check and the lost-content check (PlanLoss) both measure against it.
        string? previous = loop is not null && _session.Path is { } previousPath ? PlanFiles.ReadWhole(_files, previousPath) : null;
        var loss = previous is not null ? PlanLoss.Compare(PlanDocument.Body(previous), PlanDocument.SavedBody(title, markdown)) : PlanLossReport.None;
        if (loop is not null && gaps.Count == 0 && loss.Any)
        {
            // A clean report that dropped unfinished steps, ticks or sections, or cut much of the plan (2026-11-17, the gap-audit-reliability plan):
            // refused as a structural problem is, nothing saved, no pass counted.
            DiagnosticLog.Info("App", PlanText.LossLogLine(loop.Pass, loss, refused: true));
            return PlanText.LossCleanResult(loss);
        }

        PlanPresentation? saved;
        if (loop is not null && gaps.Count == 0 && Unchanged(previous, title, markdown, checks) is { } same)
        {
            // Nothing left and nothing changed: the revision on disk is the one to approve, no new one written.
            saved = same;
        }
        else
        {
            (saved, string? error) = PlanFiles.Save(_session, _files, _time, title, markdown, Named(arguments), checks, _references);
            if (saved is null)
            {
                return PlanText.CouldNotSaveResult(error ?? "");
            }
        }

        string path = saved.Path;
        if (loop is not null)
        {
            // The body as the file holds it (2026-10-22, a review: headless saves with no references seam, and the count left out the # title line the
            // file has, below what the fit and a Ralph pass measure).
            // Since 2026-11-24 the count said against the plan size limit (20,000 by default) leaves the app's ## References out (PlanDocument.CapChars), as the check
            // before the save does; the inline limit still measures the whole body.
            int bodyChars = PlanDocument.CapChars(saved.Markdown);
            string? tooLong = PlanFit.TooLong(saved.Markdown.Length, _inlineLimit());
            if (gaps.Count > 0)
            {
                loop.Record(gaps, minor);
                NoteShadow(loop, gaps);
                var reading = PlanFit.Read(saved.Markdown, null, reviewed: true, _inlineLimit());
                string result = PlanText.GapPassResult(path, saved.Revision, gaps.Count, minor.Count, reading.Structural, bodyChars, tooLong, _sizeLimit());
                // A gap revision is saved whatever it removed (2026-11-17), the loss logged for GapBench. Until 2026-11-19 its result also told
                // the model what went, to put it back; over 13 benches all 55 such sentences read on a rewritten step, never a lost one (the
                // steps pair by wording), so the model was told something false. The clean report's refusal (LossCleanResult) stays.
                if (loss.Any)
                {
                    DiagnosticLog.Info("App", PlanText.LossLogLine(loop.Pass, loss, refused: false));
                }

                return result;
            }

            bool changedSteps = LogStepChanges(loop.Pass, previous, saved.Markdown, checks);
            if (changedSteps && loop.WouldConverge)
            {
                // A clean report that would end the review but changed the steps (2026-11-24, the session log review): it counts clean, but the
                // passes that end a review must each have read the steps as they end up, so one more pass reviews the change. Never refused: a
                // trim to fit may reword a Done when line.
                loop.MarkClean(@checked, minor, held: true);
                NoteShadow(loop, []);
                return PlanText.CleanHeldResult(path, saved.Revision, minor.Count, bodyChars, tooLong, _sizeLimit());
            }

            if (!loop.WouldConverge)
            {
                // Clean, but the streak is short (2026-10-17): no pane; the next pass starts by itself. No structural problem stands (refused above).
                int clean = loop.CleanCount;
                loop.MarkClean(@checked, minor);
                NoteShadow(loop, []);
                return PlanText.CleanPassResult(path, saved.Revision, clean, loop.CleanPasses, minor.Count, bodyChars, tooLong, _sizeLimit());
            }

            int streak = loop.CleanCount;
            loop.MarkConverged(@checked, minor);
            NoteShadow(loop, []);
            _session.FinishClosing();
            _converged?.Invoke(loop);
            saved = saved with { Note = PlanText.ConvergedNote(loop.Pass, loop.Closed, streak) };
        }

        var verdict = await _review(saved, cancellationToken).ConfigureAwait(false);
        switch (verdict.Choice)
        {
            case PlanChoice.CloseGaps:
                _session.StartClosing(verdict.Reviewer ?? PlanReviewer.Model, _gapLimit(), _cleanPasses(), _focusByChange?.Invoke() ?? false);
                return PlanText.CloseGapsResult(path);
            case PlanChoice.Approve:
            case PlanChoice.ApproveFresh:
            case PlanChoice.ApproveRalph:
                _session.Approve(verdict.Choice);
                return PlanText.ApprovedResult(path);
            case PlanChoice.Cancel:
                PlanFiles.MarkFile(_files, path, PlanStatus.Cancelled, _time.GetLocalNow(), _session.Requirement);
                _session.Exit();
                return PlanText.CancelledResult(path);
            case PlanChoice.Saved:
                return PlanText.SavedResult(path);
            default:
                return PlanText.RefineResult(path, verdict.Feedback);
        }
    }

    /// <summary>
    /// A clean report's step changes logged (2026-11-18, phase 3 item 2, the mechanical minor check measured before it is trusted,
    /// <see cref="PlanStepChanges"/>): the file as the pass found it (<paramref name="previous"/>) against the body saved, and <c>verify</c>/<c>final</c>
    /// against its header as <see cref="Unchanged"/> reads them. Nothing logged when nothing changed or the file wasn't read. Since 2026-11-24 it says
    /// whether anything changed, so a converging report that changed the steps is held for one more pass.
    /// </summary>
    private static bool LogStepChanges(int pass, string? previous, string savedBody, PlanChecks? checks)
    {
        if (previous is null)
        {
            return false;
        }

        var report = PlanStepChanges.Compare(PlanDocument.Body(previous), savedBody);
        var header = PlanDocument.TryParse(previous);
        bool verify = checks is not null && Changes(checks.Verify, header?.Verify);
        bool final = checks is not null && Changes(checks.Final, header?.Final);
        if (report.Any || verify || final)
        {
            DiagnosticLog.Info("App", PlanText.StepChangesLogLine(pass, report, verify, final));
            return true;
        }

        return false;
    }

    /// <summary>
    /// A recorded call noted in the review's shadow (2026-11-17, phase 3, logged only, <see cref="GapShadow"/>): its gaps counted by their tags
    /// (<see cref="PlanGapTags"/>), serious when any is above low or untagged. A clean call notes no gaps.
    /// </summary>
    private static void NoteShadow(PlanGapLoop loop, IReadOnlyList<string> gaps)
    {
        var tags = gaps.Select(g => PlanGapTags.Read(g).Severity).ToList();
        loop.Shadow.Note(loop.Pass, tags.Any(PlanGapTags.Serious), tags.Select(t => (int)t));
    }

    /// <summary>
    /// The plan on disk as a presentation when <paramref name="markdown"/> would save the same body and <paramref name="checks"/> change neither of its
    /// commands (2026-10-19: a clean pass that changed only its <c>verify</c> was dropped with the unchanged body); else null.
    /// </summary>
    private PlanPresentation? Unchanged(string? text, string title, string markdown, PlanChecks? checks)
    {
        if (_session.Path is not { } path || text is null)
        {
            return null;
        }

        var header = PlanDocument.TryParse(text);
        if (checks is not null && (Changes(checks.Verify, header?.Verify) || Changes(checks.Final, header?.Final)))
        {
            return null;
        }

        string body = PlanDocument.Body(text);
        return string.Equals(body, PlanDocument.SavedBody(title, markdown), StringComparison.Ordinal)
            ? new PlanPresentation(_session.Title ?? title, path, _session.Revision, body)
            : null;
    }

    /// <summary>A list argument's lines, trimmed, blanks dropped.</summary>
    private static List<string> Lines(IEnumerable<string> sent) => sent.Select(line => line.Trim()).Where(line => line.Length > 0).ToList();

    /// <summary>The <c>verify</c> and <c>final</c> sent (2026-10-18): null for one left out, so a revision keeps the file's.</summary>
    private static PlanChecks? Checks(AIFunctionArguments arguments)
    {
        string? verify = arguments.ContainsKey(VerifyArgument) ? ToolArguments.ReadString(arguments, VerifyArgument).Trim() : null;
        string? final = arguments.ContainsKey(FinalArgument) ? ToolArguments.ReadString(arguments, FinalArgument).Trim() : null;
        return verify is null && final is null ? null : new PlanChecks(verify, final);
    }

    /// <summary>Whether a check sent (null: left out, kept) differs from the file's (null: none).</summary>
    private static bool Changes(string? sent, string? held) =>
        sent is not null && !string.Equals(sent.Length == 0 ? null : sent, held, StringComparison.Ordinal);

    /// <summary>A check with a line break in it.</summary>
    private static bool IsMultiLine(string command) => command.AsSpan().IndexOfAny('\r', '\n') >= 0;

    private static string? Named(AIFunctionArguments arguments)
    {
        string name = ToolArguments.ReadString(arguments, NameArgument).Trim();
        return name.Length == 0 ? null : name;
    }
}

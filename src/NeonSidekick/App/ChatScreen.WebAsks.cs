using NeonSidekick.Camera;
using NeonSidekick.Diagnostics;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Plans;
using NeonSidekick.Shell;
using NeonSidekick.UI;
using NeonSidekick.WebUi;

namespace NeonSidekick.App;

// ── The panes that ask, on the PC and the Web UI at once (2026-10-14) ───────
// Every pane a turn opens to ask the user something — ask_user, a command's approval, an allow, a yes/no, the plan — is put on the
// Web UI's page too, and the first answer wins. One helper (AskBothAsync) in place of the ten copies each asker had of the same
// RequestPaneAsync lambda.

/// <summary>What an ask came to: the answer, who gave it, or never asked (no watcher to run the pane).</summary>
internal readonly record struct AskOutcome<T>(T? Value, AskSource? Who, bool NeverAsked);

/// <summary>
/// What an allow with a session choice came to (2026-11-20, the mcp-ask review's #60): <see cref="AllowSession.HeldEarlier"/> for a key
/// "Allow for this session" was picked for before, never shown; <see cref="AllowSession.NeverAsked"/> only for a pane never shown (no pane,
/// no watcher). A pane shown but not answered (it threw, or closed under its View) is <see cref="AllowSession.Denied"/> (#48): the user was asked.
/// </summary>
internal enum AllowSession
{
    HeldEarlier,
    Once,
    Session,
    Denied,
    NeverAsked,
}

internal sealed partial class ChatScreen
{
    /// <summary>
    /// Puts <paramref name="spec"/> on the page and <paramref name="pane"/> on the PC, on the turn task, and returns the first answer. The web
    /// ask opens first, then the pane is requested from the watcher: a page can answer while the PC's keys are held by another pane
    /// (<c>/settings</c> open under the reply), and a pane whose ask was answered meanwhile returns without drawing. Both sides claim
    /// before they count (<see cref="WebAskHandle.TryClaim"/>): a web answer claims, then cancels the pane — which answers Deny, No or Refine
    /// when cancelled, an answer that must never count — and the pane's own answer counts only when its claim wins. A pane closed with no
    /// answer (the turn's end, the pane-close signal) is the pane's answer as before; no watcher is never asked, the web ask withdrawn.
    /// Under a web answer the transcript says so and the log names the address. <paramref name="failure"/> is the pane's own failure line;
    /// <paramref name="logTitle"/> stands for the spec's title in the log.
    /// </summary>
    private async Task<AskOutcome<T>> AskBothAsync<T>(WebAskSpec spec, Func<CancellationToken, Task<T>> pane, Func<WebAnswerRequest, T> fromWeb, string failure, CancellationToken turnToken, bool noticeAnswer = true, string? logTitle = null)
    {
        using var asking = Llm.ToolSpan.Current?.Asking();   // the wait comes off the running tool's time (2026-11-02, the review)
        var handle = _webUi.Asks.Open(spec);
        var paneToken = _paneClose?.Token ?? CancellationToken.None;
        using var paneCts = CancellationTokenSource.CreateLinkedTokenSource(paneToken, turnToken);
        T? paneResult = default;
        bool paneAnswered = false;
        var request = _keys.RequestPaneAsync(async () =>
        {
            if (handle.Winner is not null)
            {
                return;   // answered on the page before the pane's turn came
            }

            try
            {
                var result = await pane(paneCts.Token).ConfigureAwait(false);
                if (handle.TryClaim(AskSource.Pc))
                {
                    paneResult = result;
                    paneAnswered = true;
                }
            }
            catch (OperationCanceledException) when (paneCts.IsCancellationRequested)
            {
                // Closed under it: by the page's answer, the turn's end or the pane-close signal.
            }
            catch (Exception ex) when (ex is not OutOfMemoryException && !paneCts.IsCancellationRequested)
            {
                DiagnosticLog.Error(ScreenPane.Category, failure + Llm.Assistant.Explain(ex), ex);
            }
        });

        try
        {
            var first = await Task.WhenAny(request, handle.Answered).WaitAsync(turnToken).ConfigureAwait(false);
            if (first == request)
            {
                bool neverAsked = false;
                try
                {
                    await request.ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!turnToken.IsCancellationRequested)
                {
                    neverAsked = true;
                }

                if (paneAnswered)
                {
                    return new AskOutcome<T>(paneResult, AskSource.Pc, NeverAsked: false);
                }

                // The pane closed with no answer, or was never run: the PC claims so the page may not answer it now. A claim that fails means
                // the page's answer landed in between (2026-10-19, the review: the claim's result was ignored and that answer, told OK, was
                // dropped), and it counts as below.
                if (handle.TryClaim(AskSource.Pc))
                {
                    return new AskOutcome<T>(default, null, neverAsked);
                }
            }

            // The page answered: the pane closes, its own answer dropped.
            var answer = await handle.Answered.ConfigureAwait(false);
            VoiceSession.SafeCancel(paneCts);
            string said = handle.Describe(answer);
            DiagnosticLog.Info(WebUiCategory, WebUiText.AnsweredLogLine(logTitle ?? spec.Title, said, handle.Remote));
            if (noticeAnswer)
            {
                _transcript.Notice(WebUiText.AnsweredNotice(said));
            }

            return new AskOutcome<T>(fromWeb(answer), AskSource.Web, NeverAsked: false);
        }
        finally
        {
            _webUi.Asks.Close(handle);
        }
    }

    /// <summary>
    /// A yes/no question (a Docker change, a Home Assistant call, a print, the shopping list's clear, an advisor's confirm) on the PC's pane
    /// (<see cref="SettingsMenu.ConfirmAsync"/>: the cursor on No, ESC a no) and the page at once. Null (never asked) without the pane or a
    /// watcher to run it; no answer is a no. <paramref name="logTitle"/> (2026-12-23) stands for the question in the log when it holds words that stay out of it.
    /// </summary>
    private async Task<bool?> ConfirmBothAsync(string question, string failure, CancellationToken turnToken, string? logTitle = null)
    {
        if (!_pane.Enabled)
        {
            return null;
        }

        var spec = ConfirmSpec(question);
        var outcome = await AskBothAsync<bool?>(spec, async token => await _menu.ConfirmAsync(question, token).ConfigureAwait(false), a => a.Choice == "yes", failure, turnToken, logTitle: logTitle).ConfigureAwait(false);
        return outcome.NeverAsked ? null : outcome.Value ?? false;
    }

    /// <summary>
    /// An allow question (the camera, the screen, a SQLite or server database write) on the PC's pane (<see cref="CameraMenu.AllowAsync"/>) and
    /// the page at once: Deny, Once or this session. <paramref name="whole"/> is what the PC's View button shows (a statement), the page's body
    /// whole since it has no such button. Null when never asked or not answered.
    /// </summary>
    private async Task<CameraAllow?> AllowBothAsync(string title, string prompt, IReadOnlyList<string>? whole, Func<CancellationToken, Task<CameraAllow?>> pane, CancellationToken turnToken)
    {
        var outcome = await AllowBothOutcomeAsync(title, prompt, whole, pane, turnToken).ConfigureAwait(false);
        return outcome.NeverAsked ? null : outcome.Value;
    }

    /// <summary>
    /// <see cref="AllowBothAsync"/> before its fold (2026-11-20, the mcp-ask review's #48): <see cref="AskOutcome{T}.NeverAsked"/> apart from a
    /// pane shown with no answer, which <see cref="AllowWithSessionAsync"/> counts as a Deny. The camera and the screen keep the fold's null.
    /// </summary>
    private Task<AskOutcome<CameraAllow?>> AllowBothOutcomeAsync(string title, string prompt, IReadOnlyList<string>? whole, Func<CancellationToken, Task<CameraAllow?>> pane, CancellationToken turnToken, AllowRows? rows = null)
    {
        var spec = new WebAskSpec("allow", title,
            [new WebChoice("deny", CameraText.DenyRow), new WebChoice("once", rows?.Once ?? CameraText.AllowOnceRow), new WebChoice("session", rows?.Session ?? CameraText.AllowSessionRow)],
            Body: prompt, Lines: whole);
        return AskBothAsync(spec, pane, a => a.Choice switch
        {
            "once" => CameraAllow.Once,
            "session" => CameraAllow.Session,
            _ => (CameraAllow?)CameraAllow.Deny,
        }, "The allow pane failed: ", turnToken);
    }

    /// <summary>
    /// The one allow with a session choice (2026-11-20, the mcp-ask review's #60: five copies, in the server and file database writes, DuckDB,
    /// SQLite, the project file and MCP calls): a <paramref name="key"/> already in <paramref name="allowed"/> is
    /// <see cref="AllowSession.HeldEarlier"/>; else the allow pane at the PC and on the page, <paramref name="whole"/> behind the PC's View
    /// and whole on the page; "Allow for this session" adds the key. Without a pane, <see cref="AllowSession.NeverAsked"/>. The turn's stop
    /// throws through, as before; only the MCP gate makes it a Deny (#23). <paramref name="allowed"/> is its own lock.
    /// <paramref name="rows"/> (2026-12-23) words the two allows for this question alone.
    /// </summary>
    private async Task<AllowSession> AllowWithSessionAsync(HashSet<string> allowed, string key, string title, string caption, IReadOnlyList<string>? whole, CancellationToken turnToken, AllowRows? rows = null)
    {
        if (!_pane.Enabled)
        {
            return AllowSession.NeverAsked;
        }

        lock (allowed)
        {
            if (allowed.Contains(key))
            {
                return AllowSession.HeldEarlier;
            }
        }

        var outcome = await AllowBothOutcomeAsync(title, caption, whole, token => _cameraMenu.AllowAsync(caption, token, title, whole is null ? null : title, whole, rows), turnToken, rows).ConfigureAwait(false);
        if (outcome.NeverAsked)
        {
            return AllowSession.NeverAsked;
        }

        switch (outcome.Value)
        {
            case CameraAllow.Session:
                lock (allowed)
                {
                    allowed.Add(key);
                }

                return AllowSession.Session;
            case CameraAllow.Once:
                return AllowSession.Once;
            default:
                return AllowSession.Denied;
        }
    }

    /// <summary>An <see cref="AllowSession"/> as the database and file allows return it: true to go, false for a no, null when nobody was asked.</summary>
    private static bool? Goes(AllowSession allow) => allow switch
    {
        AllowSession.NeverAsked => null,
        AllowSession.Denied => false,
        _ => true,
    };

    /// <summary>
    /// The page's form of a command's approval: the whole command (the PC's View), the PC's rows, the prefixes named. A row the PC hides (2026-11-24:
    /// nothing to hold, or Always for a script) is left out, so the page draws no button for it and the broker refuses its id.
    /// </summary>
    internal static WebAskSpec ApprovalSpec(CommandRequest request) =>
        new("approval", request.IsScript ? ShellText.ScriptApprovalTitle : ShellText.ApprovalTitle,
            CommandApprovalMenu.ChoicesFor(request).Select(choice => choice switch
            {
                CommandChoice.Deny => new WebChoice("deny", ShellText.DenyRow),
                CommandChoice.Once => new WebChoice("once", ShellText.OnceRow),
                CommandChoice.Session => new WebChoice("session", ShellText.SessionRow(request)),
                _ => new WebChoice("permanent", ShellText.PermanentRow(request)),
            }).ToList(),
            Lines: ShellText.WholeCommandLines(request));

    /// <summary>The page's answer to an approval as the gate reads it.</summary>
    internal static CommandChoice ApprovalChoice(WebAnswerRequest answer) => answer.Choice switch
    {
        "once" => CommandChoice.Once,
        "session" => CommandChoice.Session,
        "permanent" => CommandChoice.Permanent,
        _ => CommandChoice.Deny,
    };

    /// <summary>The page's form of <c>ask_user</c>: every question at once, answered with the PC's Submit.</summary>
    internal static WebAskSpec QuestionSpec(IReadOnlyList<AskQuestion> questions) =>
        new("question", QuestionMenu.Title, [],
            Questions: questions.Select(q => new WebQuestion(q.Question, q.Title, KindWord(q.Kind),
                q.Options.Select(o => new WebQuestionOption(o.Label, o.Description, o.Recommended)).ToList())).ToList(),
            SubmitLabel: QuestionMenu.SubmitRow);

    /// <summary>A question's kind as the page reads it (2026-11-24): the schema's own words.</summary>
    internal static string KindWord(AskKind kind) => kind switch
    {
        AskKind.Multi => AskUserTool.MultiType,
        AskKind.Text => AskUserTool.TextType,
        _ => AskUserTool.SingleType,
    };

    /// <summary>
    /// The page's answer as the tool reads it: its Decline (2026-11-24, with the note it carries), or one answer per question through
    /// <see cref="AskAnswer.From"/> — the picks, and the typed words (a text question's answer), one that is an option counting as it.
    /// </summary>
    internal static AskReply QuestionAnswers(IReadOnlyList<AskQuestion> questions, WebAnswerRequest answer)
    {
        if (answer.Choice == WebAskBroker.DeclineChoice)
        {
            return AskReply.Declined(answer.Text);
        }

        var given = answer.Questions ?? [];
        var answers = new List<AskAnswer>(questions.Count);
        for (int i = 0; i < questions.Count; i++)
        {
            var one = i < given.Count ? given[i] : null;
            answers.Add(AskAnswer.From(questions[i], one?.Picked ?? [], one?.Other));
        }

        return AskReply.Answered(answers);
    }

    /// <summary>The page's form of the plan's approval: the plan whole, and Approve, Approve fresh, Refine (with words) and Cancel. Close gaps stays the PC's.</summary>
    internal static WebAskSpec PlanSpec(PlanPresentation plan, string? checkLine = null) =>
        new("plan", PlanText.ApprovalTitle,
            [
                new WebChoice("approve", PlanText.ApproveRow),
                new WebChoice("fresh", PlanText.ApproveFreshRow),
                new WebChoice("ralph", RalphText.ApproveRalphRow),
                new WebChoice("refine", PlanText.RefineRow),
                new WebChoice("cancel", PlanText.CancelRow),
            ],
            Body: checkLine is { Length: > 0 } line ? PlanText.RalphCaptionLead + line : null,   // the Ralph loop's checks (2026-10-18), as the pane's caption says them
            Markdown: plan.Markdown,
            TextChoice: "refine");

    /// <summary>The page's answer to the plan as the pane would give it; Refine's words as the PC's typed line is read.</summary>
    internal static PlanVerdict PlanVerdictOf(WebAnswerRequest answer) => answer.Choice switch
    {
        "approve" => new PlanVerdict(PlanChoice.Approve),
        "fresh" => new PlanVerdict(PlanChoice.ApproveFresh),
        "ralph" => new PlanVerdict(PlanChoice.ApproveRalph),
        "cancel" => new PlanVerdict(PlanChoice.Cancel),
        _ => new PlanVerdict(PlanChoice.Refine, (answer.Text ?? "").ReplaceLineEndings(" ").Trim() is { Length: > 0 } feedback ? feedback : null),
    };
}

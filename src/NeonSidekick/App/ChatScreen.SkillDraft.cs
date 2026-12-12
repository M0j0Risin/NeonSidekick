using Microsoft.Extensions.AI;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Skills;

namespace NeonSidekick.App;

/// <summary>
/// <c>/skills</c>' <c>new skill…</c> › <c>draft with the model</c> (2026-11-30, Item #27, the user's ask): a one-off request outside the
/// conversation (<c>/favorites suggest</c>'s shape), holding only <see cref="SkillDraftText.System"/> and the skill's name and description, so a
/// private conversation leaks nothing. The pane is closed while it runs: at the idle line under the watch (Esc stops it, the label says so),
/// in a turn's pane phase (a pane opened under a reply that has since ended) under the plain spinner. An idle-unloaded model is reloaded
/// first, as a message would. Counted in <c>/usage</c>'s Side runs as Skill drafts.
/// </summary>
internal sealed partial class ChatScreen
{
    /// <summary>The draft's instructions, or why there are none (no call, empty, too long, failed, stopped, no server).</summary>
    private async Task<SkillDraft> DraftSkillAsync(string name, string description, CancellationToken cancellationToken)
    {
        try
        {
            if (!_turnRunning && !await EnsureLlmAsync(cancellationToken).ConfigureAwait(false))
            {
                // A warm-up still running means the Esc stopped its wait (2026-12-03, the review's #20); else the reload's own line said why.
                return new SkillDraft(null, _jobs.Running(BackgroundJobKind.Warmup) ? SkillDraftText.WarmupWaitStopped : SkillDraftText.NotConnected);
            }

            var session = _session;
            Task<SkillDraft> Work(CancellationToken token) => DraftOnceAsync(session, name, description, token);
            if (_turnRunning)
            {
                return await _transcript.WithSpinnerAsync(SkillDraftText.Drafting(name, stoppable: false), () => Work(cancellationToken)).ConfigureAwait(false);
            }

            var (result, cancelled) = await UnderWatchAsync<SkillDraft>(SkillDraftText.Drafting(name, stoppable: true), Work, cancellationToken).ConfigureAwait(false);
            return cancelled || result is null ? new SkillDraft(null, SkillDraftText.Stopped) : result;
        }
        catch (OperationCanceledException)
        {
            return new SkillDraft(null, SkillDraftText.Stopped);
        }
    }

    // The request: draft_skill offered alone, a call written out as text caught (a long argument written inline is the likely miss).
    private static async Task<SkillDraft> DraftOnceAsync(LlmSession session, string name, string description, CancellationToken cancellationToken)
    {
        // A side assistant (2026-12-11): on the Claude Code server a private process of its own, so draft_skill is offered there too.
        using var side = session.CreateSideAssistant(new ConversationHistory(SkillDraftText.System));
        if (side?.Assistant is not { } asker)
        {
            return new SkillDraft(null, SkillDraftText.NotConnected);
        }

        try
        {
            IReadOnlyList<ChatMessage> messages = [new(ChatRole.System, SkillDraftText.System), new(ChatRole.User, SkillDraftText.Request(name, description))];
            var response = await asker.RequestAsync(messages, [new DraftSkillTool()], asker.Reasoning, cancellationToken, textToolCalls: DraftSkillTool.WrittenCalls, conversationId: side.ConversationId).ConfigureAwait(false);
            if (response.Usage is { } usage)
            {
                session.Usage.AddReview(usage, SideRequest.SkillDraft);
            }

            var call = response.Calls.FirstOrDefault(c => string.Equals(c.Name, DraftSkillTool.AnswerName, StringComparison.Ordinal));
            string text = DraftSkillTool.Read(call?.Arguments);
            return text.Length == 0 ? new SkillDraft(null, SkillDraftText.NoDraft)
                : text.Length > SkillEditor.MaxInstructionChars ? new SkillDraft(null, SkillDraftText.TooLong(text.Length))
                : new SkillDraft(text, null);
        }
        // A cancellation that is not the caller's (an HTTP client's timeout) is a failed request, not a stop.
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            Diagnostics.DiagnosticLog.Info(SkillCatalog.Category, "skills: the draft request failed: " + Assistant.Explain(ex));
            return new SkillDraft(null, SkillDraftText.Failed(Assistant.Explain(ex)));
        }
    }
}

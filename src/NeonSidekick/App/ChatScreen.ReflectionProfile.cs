using NeonSidekick.Claude;
using NeonSidekick.Diagnostics;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Llm;
using NeonSidekick.Settings;
using NeonSidekick.Skills;

namespace NeonSidekick.App;

// ── Reflection › Profile (2026-12-11, the user's ask): where a reflection runs ─────────────────────────────────

internal sealed partial class ChatScreen
{
    /// <summary>
    /// How a reflection's figures are billed (2026-12-11), filled by <see cref="RunReflectionAsync"/> on the pool and read by the job's continuation:
    /// null in the totals, as ever; set when it ran on another profile's server or model — billed apart, as an advisor's run is.
    /// </summary>
    private sealed class ReflectionBilling
    {
        public OtherRun? Apart { get; set; }
    }

    /// <summary>
    /// What a reflection decided now runs on (<see cref="ReflectionProfile.Decide"/>): this profile with the setting blank, else the profile's saved
    /// settings read off disk (never loaded), skipped with the reason when it is gone or its server would share this PC's GPU with the chat's.
    /// Read once at the decision, on the turn task, and kept on the pending reflection.
    /// </summary>
    private ReflectionTarget ReflectionTargetNow(AppSettingsData effective) =>
        ReflectionProfile.Decide(effective.ReflectionProfile, _settings.ProfileName, name => Advisors.AdvisorServer.ReadSaved(_settings.StorageDirectory, name), _session.Endpoint);

    /// <summary>
    /// One reflection's run (2026-12-11), on the pool under <see cref="LlmSession.StartLearning"/>: the assistant and conversation id it asks
    /// through, then <paramref name="learn"/> over them. This profile: the chat's own assistant, or on the Claude Code server a private process of
    /// its own (<see cref="LlmSession.CreateSideAssistant"/>), so its tools are offered there. A Reflection › Profile: a link made for this one
    /// reflection as an advisor's is (<see cref="LlmSession.LinkAsync(AppSettingsData, BotEmbeddedMode, ExtraOwner, CancellationToken, bool, bool)"/>,
    /// sharing a running embedded model, the loaded model on the chat's own local server, a private process on Claude Code) and disposed at its end.
    /// A skip or a failed link answers <see cref="SkillLearnOutcome.Failed"/> with the reason, never a fallback to the chat's model. Never faults.
    /// </summary>
    private async Task<SkillLearnResult> RunReflectionAsync(Assistant main, PendingLearn pending, ReflectionBilling billing,
        Func<Assistant, string?, CancellationToken, Task<SkillLearnResult>> learn, CancellationToken token)
    {
        var target = pending.Target ?? ReflectionTarget.Chat;
        if (target.Skip is { } skip)
        {
            DiagnosticLog.Info(SkillCatalog.Category, "Reflection skipped: " + skip + ".");
            return new SkillLearnResult(SkillLearnOutcome.Failed, null, skip, TokenUsage.Zero, 0);
        }

        IDisposable? owned = null;
        try
        {
            var chat = _session.Endpoint;
            if (target.IsChat)
            {
                if (ClaudeCliEndpoint.IsClaudeCli(chat?.BaseUrl) && _session.CreateSideAssistant(new ConversationHistory(Assistant.DefaultSystemPrompt)) is { } side)
                {
                    owned = side;
                    return await learn(side.Assistant, side.ConversationId, token).ConfigureAwait(false);
                }

                return await learn(main, null, token).ConfigureAwait(false);
            }

            var (link, problem) = await _session.LinkAsync(target.Saved!, BotEmbeddedMode.ParentServer, ExtraOwner.Advisor, token, loadedModel: true, ephemeral: true).ConfigureAwait(false);
            if (link is null)
            {
                string reason = ReflectionProfile.LinkFailedReason(target.Name, problem);
                DiagnosticLog.Info(SkillCatalog.Category, "Reflection not run: " + reason + ".");
                return new SkillLearnResult(SkillLearnOutcome.Failed, null, reason, TokenUsage.Zero, 0);
            }

            owned = link;
            var endpoint = link.Endpoint;
            if (target.Saved!.LlmModel is { Length: > 0 } wanted && !string.Equals(wanted.Trim(), endpoint.ModelId, StringComparison.OrdinalIgnoreCase)
                && chat is not null && endpoint.ModelId == chat.ModelId)
            {
                DiagnosticLog.Info(SkillCatalog.Category, ReflectionProfile.LoadedModelLog(target.Name, wanted.Trim(), endpoint.ModelId));
            }

            bool same = chat is not null && endpoint.WireUrl == chat.WireUrl && string.Equals(endpoint.ModelId, chat.ModelId, StringComparison.Ordinal);
            if (!same)
            {
                billing.Apart = new OtherRun(target.Name, endpoint.ModelId, ReasoningLevel.Name(pending.Effort), TokenUsage.Zero, 0);
            }

            var assistant = _session.CreateAssistant(new ConversationHistory(Assistant.DefaultSystemPrompt), link);
            string? id = ClaudeCliEndpoint.IsClaudeCli(endpoint.BaseUrl) ? Guid.NewGuid().ToString("D") : null;
            return await learn(assistant, id, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return new SkillLearnResult(SkillLearnOutcome.Cancelled, null, "", TokenUsage.Zero, 0);
        }
        catch (Exception ex)
        {
            string reason = target.IsChat ? Assistant.Explain(ex) : ReflectionProfile.LinkFailedReason(target.Name, Assistant.Explain(ex));
            DiagnosticLog.Info(SkillCatalog.Category, "Reflection failed: " + reason);
            return new SkillLearnResult(SkillLearnOutcome.Failed, null, reason, TokenUsage.Zero, 0);
        }
        finally
        {
            owned?.Dispose();
        }
    }
}

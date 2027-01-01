using System.Text;
using NeonSidekick.Claude;
using NeonSidekick.Files;
using NeonSidekick.Llm;

namespace NeonSidekick.App;

// ── /usage sysprompt (2026-11-23, the user's ask) ─────────────────────────

internal sealed partial class ChatScreen
{
    // The made names a folder export tries (2026-11-24, review #49): they carry milliseconds, so a taken one is a race, not a path users meet.
    private const int ExportTries = 5;

    /// <summary>
    /// <c>/usage sysprompt [to=&lt;path&gt;]</c> (2026-11-23, the user's ask): the next request's system message and every tool offered, written
    /// word for word to <see cref="UsageText.ExportFileName"/> in the working folder, or at <c>to=</c> (a file or a folder, as <c>/pdf</c>'s), never
    /// over a file. Every path goes through the sandbox's <see cref="WorkingDirectory.Resolve(string, bool, out string)"/> for a write, so its guards
    /// hold. At the idle line only (<see cref="MidTurnClass.Deferred"/>). The conversation is never written (2026-12-15, the user's ask:
    /// <c>/usage sysprompt conversation</c> gone).
    /// </summary>
    private void ExportSysprompt(string args)
    {
        var (_, to, error) = UsageText.ParseSysprompt(args);
        if (error is not null)
        {
            _transcript.Error(error);
            return;
        }

        var effective = _effective();
        var url = _session.Endpoint?.BaseUrl;
        if (ClaudeCliEndpoint.IsClaudeCli(url))
        {
            _transcript.Error(UsageText.ExportClaudeCode);
            return;
        }

        // A blank to=" " names nothing (2026-11-24, review #55).
        if (to is not null && to.Trim().Length == 0)
        {
            _transcript.Error(UsageText.SyspromptUsage);
            return;
        }

        var now = _time.GetLocalNow();
        var (target, refusal) = NewFileTarget.Plan(_files, to, UsageText.ExportExtension, n => UsageText.ExportFileName(now, n), ExportTries);
        if (target is null)
        {
            _transcript.Error(refusal!);
            return;
        }

        var disabled = TurnDisabled(effective);
        string prompt = SystemPromptSummary.SystemPrompt(SystemPromptFacts(effective, disabled));
        var tools = ToolGroups(effective, disabled).SelectMany(g => g.Tools).ToList();
        var facts = new UsageExportFacts(
            now,
            _session.ShownModelId,
            _settings.ProfileName,
            _session.ShownContextLength?.Tokens,
            prompt,
            prompt.Length / ConversationCompactor.CharsPerToken,
            tools,
            tools.Sum(ConversationCompactor.ToolTokens),
            _files.Root);
        byte[] bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(UsageExport.Markdown(facts));

        var (shown, failure) = target.Write(bytes, UsageText.ExportExists, UsageText.ExportFailed);
        if (shown is null)
        {
            _transcript.Error(failure!);
            return;
        }

        _transcript.Notice(UsageText.Exported(shown, tools.Count));
    }
}

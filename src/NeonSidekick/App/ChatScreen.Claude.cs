using System.Text;
using Microsoft.Extensions.AI;
using NeonSidekick.Claude;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Diagnostics;
using NeonSidekick.Settings;
using NeonSidekick.Sessions;

namespace NeonSidekick.App;

// ── /claude (2026-09-27) ──────────────────────────────────────────────────

internal sealed partial class ChatScreen
{
    /// <summary>
    /// The color of Claude's name over its replies: Claude's own clay, deeper on a light page (2026-11-17, the admin-themes-render review's
    /// #153), picked as it is drawn or replayed.
    /// </summary>
    internal static Spectre.Console.Color ClaudeColor => UI.Theme.PageIsLight ? ClaudeLightColor : ClaudeDarkColor;

    internal static readonly Spectre.Console.Color ClaudeDarkColor = new(0xD9, 0x77, 0x57);

    internal static readonly Spectre.Console.Color ClaudeLightColor = new(0xA8, 0x46, 0x1F);

    /// <summary>Claude Code headless: one <c>claude -p</c> child per <c>/claude</c> (<see cref="ClaudeProcess"/>), a fake in the tests.</summary>
    private readonly IClaudeCli _claude;

    /// <summary>
    /// The Claude conversation this session's <c>/claude</c> resumes: the id minted for its first message, kept once that
    /// message got a result, stored with the session's history and read back by a restore; dropped by <c>/claude new</c>
    /// and with the session itself (<see cref="ForgetSession"/>: <c>/clear</c>, <c>/new</c>, a profile switch).
    /// </summary>
    private string? _claudeSessionId;

    /// <summary>
    /// The Claude session the Claude Code server runs this chat in (2026-09-30): minted at the first turn over the Claude CLI
    /// (<see cref="ClaudeServerConversation"/>), stored with the session's history and read back by a restore, dropped with the
    /// session (<see cref="ForgetSession"/>) — so <c>/clear</c> starts the CLI on a new conversation.
    /// </summary>
    private string? _claudeServerSessionId;

    /// <summary>
    /// A private conversation's <c>/claude</c> thread (2026-11-25): its pairs since it went private or since <c>/claude new</c>, replayed ahead of each
    /// message (no session is kept by Claude Code). Emptied as the private conversation ends.
    /// </summary>
    private readonly List<Microsoft.Extensions.AI.ChatMessage> _privateClaudeThread = new();

    /// <summary>
    /// The conversation id a turn over the Claude CLI names (<see cref="Assistant.ConversationId"/>), minted at the first;
    /// null for every other server, which is sent the whole history.
    /// </summary>
    private string? ClaudeServerConversation() =>
        ClaudeCliEndpoint.IsClaudeCli(_session.Endpoint?.BaseUrl) ? _claudeServerSessionId ??= NewClaudeSessionId() : null;

    /// <summary>
    /// <c>/claude &lt;message&gt;</c>: the message to Claude Code, the reply streamed under Claude's name, spoken when speech
    /// is on, ESC or Ctrl+C killing the child; then the pair into the local model's history, tagged (<see cref="ClaudeText.HistoryUser"/>,
    /// <see cref="ClaudeText.HistoryReply"/>), and into the session store as a turn, so a restore shows it and the next local turn
    /// can build on it. A failure adds nothing. A <c>--resume</c> the CLI refuses (the thread is gone) drops the id and tries once
    /// with a new one. No local model is needed: the history is the session's, connected or not. Refused mid-turn.
    /// </summary>
    private async Task HandleClaudeAsync(string args, CancellationToken cancellationToken)
    {
        if (args.Length == 0)
        {
            _transcript.Error(ClaudeText.UsageError);
            return;
        }

        if (string.Equals(args, ClaudeText.NewWord, StringComparison.OrdinalIgnoreCase))
        {
            _claudeSessionId = null;
            _privateClaudeThread.Clear();   // a dropped thread is never replayed (2026-11-25)
            SaveClaudeHistory();
            _transcript.Notice(ClaudeText.NewThreadNotice);
            return;
        }

        var effective = _effective();
        if (_private.IsPrivate)
        {
            // A private conversation (2026-11-25): Claude Code keeps nothing, so each message is a fresh child that never resumes; the private
            // thread's earlier pairs ride ahead of it as text, as the Claude Code server's preamble does (tool work isn't in it).
            await RunClaudeAsync(args, NewClaudeSessionId(), resume: false, effective, cancellationToken).ConfigureAwait(false);
            DrainDiagnostics();
            return;
        }

        bool resume = _claudeSessionId is not null;
        var run = await RunClaudeAsync(args, _claudeSessionId ?? NewClaudeSessionId(), resume, effective, cancellationToken).ConfigureAwait(false);
        if (run.ResumeLost)
        {
            _claudeSessionId = null;
            _transcript.Notice(ClaudeText.ResumeLostNotice);
            await RunClaudeAsync(args, NewClaudeSessionId(), resume: false, effective, cancellationToken).ConfigureAwait(false);
        }

        DrainDiagnostics();
    }

    /// <summary>The model's avatar, else the user's, else empty (2026-12-28): what a line that keeps its mark lines up with (<see cref="UI.TranscriptRenderer.Marked"/>).</summary>
    private static string AnyAvatar(AppSettingsData effective) =>
        Emojis.AvatarRules.Normalize(effective.ModelAvatar) is { Length: > 0 } model ? model : Emojis.AvatarRules.Normalize(effective.UserAvatar);

    private static string NewClaudeSessionId() => Guid.NewGuid().ToString("D");

    /// <summary>How a <c>/claude</c> run ended, for <see cref="HandleClaudeAsync"/>: whether to try again without the resume.</summary>
    private readonly record struct ClaudeRun(bool ResumeLost);

    private async Task<ClaudeRun> RunClaudeAsync(string prompt, string sessionId, bool resume, AppSettingsData effective, CancellationToken cancellationToken)
    {
        using var claudeCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        // The Web UI's Stop ends it (later on 2026-10-14), the kill switch does not: Claude Code is not the embedded model's work.
        using var aside = BeginKillScope(claudeCts, KillScopeKind.Aside);
        using var stop = new CancellationTokenSource();
        var speaker = effective.TtsOutput && _speech.IsReady ? _speech.BeginTurn(cancellationToken) : null;
        using var stopSpeech = speaker is null ? default : claudeCts.Token.Register(_speech.Stop);
        _queuedClicks.Reset();
        bool renewed = RenewPaneClose(cancellationToken);
        _asideRunning = true;   // before the watch: a press it reads at once is posted
        var watcher = _keys.WatchAsync(claudeCts, stop.Token, null, null, LiveLineHook, spend: SpendScroll, onClick: _pane.Enabled ? HintClickLine : null, editor: LiveEditor);
        bool styled = StyledReply(effective.TranscriptMarkdown, _pane.Enabled);
        var level = ClaudePermission.Resolve(effective);
        bool hidden = _private.IsPrivate;
        string sent = hidden && ClaudeServerInput.Preamble(_privateClaudeThread) is { Length: > 0 } preamble ? preamble + "\n\n" + prompt : prompt;
        var request = new ClaudeRequest(sent, sessionId, resume && !hidden, _files.Root, level, effective.ClaudeCodeExecutable,
            string.IsNullOrWhiteSpace(effective.ClaudeCodeModel) ? null : effective.ClaudeCodeModel.Trim(), ClaudeEffort.Resolve(effective.ClaudeCodeEffort), hidden,
            Isolated: Shell.ShellContainment.InForce(effective, IsolationHost));
        var reply = new StringBuilder();
        ClaudeEvent.Result? result = null;
        string? startError = null;
        bool cancelled = false;
        bool opened = false;

        // The name and the glyph at the first thing Claude shows: a run that fails first (no CLI, a lost resume) is one error line.
        void Open()
        {
            if (!opened)
            {
                _transcript.Speaker(ClaudeText.SpeakerName, ClaudeColor, other: AnyAvatar(effective));
                _transcript.BeginAssistant(styled, UI.TranscriptRenderer.Marked(UI.TranscriptRenderer.AssistantGlyph, AnyAvatar(effective)));
                opened = true;
            }
        }

        using (var busy = _transcript.BeginBusy(ClaudeText.AskingLabel))
        {
            try
            {
                // Beside the mid-turn acts, as a turn's events are (2026-12-31, the last-10 review's #19).
                await using var events = _claude.RunAsync(request, claudeCts.Token).GetAsyncEnumerator(claudeCts.Token);
                while (await NextEventAsync(events.MoveNextAsync().AsTask()).ConfigureAwait(false))
                {
                    switch (events.Current)
                    {
                        case ClaudeEvent.TextDelta delta:
                            Open();
                            _transcript.AppendDelta(delta.Text);
                            speaker?.Feed(delta.Text);
                            reply.Append(delta.Text);
                            busy?.SetLabel(ClaudeText.AskingLabel);
                            break;
                        case ClaudeEvent.ToolActivity tool:
                            Open();
                            _transcript.ToolNote(ClaudeText.ToolNote(tool.Name, tool.Detail));
                            busy?.SetLabel(ClaudeText.ToolLabel(tool.Name));
                            break;
                        case ClaudeEvent.RateLimit limit:
                            _session.PlanLimits.Note(limit.Limit);   // the same plan as the Claude Code server's (2026-12-11)
                            break;
                        case ClaudeEvent.Result end:
                            result = end;
                            break;
                    }

                    DrainDiagnostics();
                }
            }
            catch (OperationCanceledException) when (claudeCts.IsCancellationRequested)
            {
                cancelled = true;
            }
            catch (ClaudeStartException ex)
            {
                startError = ex.Message;
            }
            finally
            {
                speaker?.CompleteAdding();
                stop.Cancel();
                await watcher.ConfigureAwait(false);
                await EndAsideWatchAsync(renewed).ConfigureAwait(false);
                _asideRunning = false;   // before the drain: what comes after runs at once
                await DrainActsAsync().ConfigureAwait(false);
                if (speaker is not null && claudeCts.IsCancellationRequested)
                {
                    await _speech.StopAsync().ConfigureAwait(false);
                }
            }
        }

        if (startError is not null)
        {
            DiagnosticLog.Info(ClaudeText.Category, startError);
            _transcript.Error(startError);
            return default;
        }

        if (result is { } done)
        {
            DiagnosticLog.Info(ClaudeText.Category, ClaudeText.ResultLog(done));
            _session.Usage.AddClaude(done.Usage, done.CostUsd);
            // A run whose words never streamed (an older CLI, a reply in one piece) still shows them.
            if (!done.IsError && reply.Length == 0 && done.Text.Length > 0)
            {
                Open();
                _transcript.AppendDelta(done.Text);
                reply.Append(done.Text);
            }
        }

        if (opened)
        {
            _transcript.EndAssistant();
        }

        if (cancelled)
        {
            _transcript.Notice(CancelledNotice);
        }
        else if (result is null or { IsError: true })
        {
            string error = result?.Error ?? ClaudeText.UnknownFailure;
            bool lost = resume && reply.Length == 0 && error.Contains("No conversation found", StringComparison.OrdinalIgnoreCase);
            if (lost)
            {
                return new ClaudeRun(ResumeLost: true);
            }

            _transcript.Error(ClaudeText.Failed(error));
            return default;
        }
        else
        {
            if (result.Denied.Count > 0)
            {
                _transcript.Notice(ClaudeText.DeniedNotice(result.Denied, ClaudePermission.Name(level)));
            }

            _transcript.Notice(ClaudeText.Footer(result.CostUsd, result.Usage));
            // The thread is Claude's now: the next /claude resumes it, whatever id the CLI says it ran under.
            _claudeSessionId = result.SessionId ?? sessionId;
        }

        if (reply.Length > 0)
        {
            // The shared history (the user's pick): the local model reads the exchange as one put to someone else.
            _session.History.AddUser(ClaudeText.HistoryUser(prompt));
            _session.History.AddAssistant(ClaudeText.HistoryReply(reply.ToString()));
            if (hidden)
            {
                _privateClaudeThread.Add(new Microsoft.Extensions.AI.ChatMessage(Microsoft.Extensions.AI.ChatRole.User, prompt));
                _privateClaudeThread.Add(new Microsoft.Extensions.AI.ChatMessage(Microsoft.Extensions.AI.ChatRole.Assistant, reply.ToString()));
            }
            string line = SlashLine(prompt);
            _log.Add(line, reply.ToString());
            _lastReply = reply.ToString();
            LogSideTurn(line, reply.ToString(), result?.Usage ?? default, cancelled, effective, SessionText.SideTurnModel(SessionText.ClaudeSideTurn));
        }

        return default;
    }

    /// <summary>The line as the store and <c>/copy</c> keep it: the command and the message, as typed.</summary>
    private static string SlashLine(string prompt) => "/claude " + prompt;

    /// <summary>
    /// A <c>/claude</c> exchange or a <c>/cmd</c> run (2026-10-09; <c>LogClaudeTurn</c> until then) into the store as a turn
    /// (<see cref="LogTurn"/>'s shape without a local-model trace): the row begun at the first one, the tokens Claude's (none for
    /// a shell line), the history saved with the Claude id. Nothing while <c>Session logging</c> is off.
    /// </summary>
    private void LogSideTurn(string line, string reply, Llm.TokenUsage usage, bool cancelled, AppSettingsData effective, string model)
    {
        if (!SavesSession(effective))
        {
            return;
        }

        bool first = _sessionId is null;
        _sessionId ??= _sessions.Begin(SessionText.FirstLineTitle(UI.PasteBlocks.WithoutSavedPaths(line)), _session.Endpoint?.ModelId ?? "", _files.Root);
        if (_sessionId is not { } id)
        {
            return;
        }

        if (first)
        {
            RefreshSessionTitle();
        }

        StampTurn(_session.History, _sessions.AppendTurn(id, line, reply, 0, [], [], 0, usage.Input, usage.Output, cancelled, model: model, usage: usage, cwd: _files.Root));
        SaveClaudeHistory();
    }

    /// <summary>The history as it stands, with the plan and the Claude id, into the current session's row; nothing without a row.</summary>
    private void SaveClaudeHistory()
    {
        // Written only while this conversation is saved (2026-11-26, the review's #32), as SaveSessionHistory.
        if (_sessionId is { } id && SavesSession(_effective()))
        {
            _sessions.SaveHistory(id, SessionHistoryJson(_session.History.Messages, _claudeSessionId, _claudeServerSessionId, _advisorThreads.Sessions()));
        }
    }
}

using NeonSidekick.Diagnostics;
using NeonSidekick.EmbeddedLlm;
using NeonSidekick.Llm;
using NeonSidekick.Settings;

namespace NeonSidekick.App;

/// <summary>
/// The embedded model's first-prompt warm-up (2026-12-02, the user's yes, plan shiny-frolicking-globe): after the embedded server connects,
/// one background request carries the system prompt and the tool list the next turn will send, with a one-character user line and a
/// one-token reply, so llama-server keeps that prefix in its slot and the first message reads only its own lines (the 08:30 log's first
/// token came 15 s in, for 44.6k tokens).
///
/// <para>Due when the session holds an assistant no warm-up or model use has claimed yet (<see cref="_warmClaimed"/>): every connect makes a
/// new one, and <see cref="EnsureLlmAsync"/>, the gate every model use passes, claims it, so a turn's own filled slot is never cut back to
/// the bare prefix by a late warm-up. Started at the loop top (<see cref="StartWarmupIfDue"/>) once neither the speech nor the MCP job runs
/// (whether the turn speaks, and the MCP tools, change the prompt): <c>PrepareTurn</c> runs there on the loop with the turn's own inputs,
/// and only the request goes to the <see cref="BackgroundJobKind.Warmup"/> job, which holds the idle unload off for its length.</para>
///
/// <para>A turn meanwhile waits for it under the spinner (<see cref="WaitForWarmupAsync"/>) rather than cancelling it, since a cancel throws away
/// the half-read prefix; Esc ends the wait and the line goes back. A reconnect, <c>/model</c> or a profile switch stops it with its end dropped.
/// Never a hosted API (it would bill), a Docker server or another URL; never headless (scripts send at once). Off with <i>Embedded warm-up</i>.</para>
/// </summary>
internal sealed partial class ChatScreen
{
    private const string WarmupCategory = "Warm-up";

    /// <summary>The assistant a warm-up or a model use has claimed (loop thread only); a different one in the session is a fresh connect.</summary>
    private Assistant? _warmClaimed;

    /// <summary>
    /// Starts the warm-up when one is due and the setups that change the prompt have ended (the loop top). The assistant is claimed whether
    /// it warms or not (not embedded, the setting off), so the check is one reference compare per pass after that.
    /// </summary>
    private async Task StartWarmupIfDue(CancellationToken cancellationToken)
    {
        if (_session.Assistant is not { } assistant || ReferenceEquals(assistant, _warmClaimed) || _turnRunning)
        {
            return;
        }

        var effective = _effective();
        if (!effective.EmbeddedWarmup || !EmbeddedEndpoint.IsEmbedded(_session.Endpoint?.BaseUrl))
        {
            _warmClaimed = assistant;
            return;
        }

        if (_jobs.Running(BackgroundJobKind.Speech) || _jobs.Running(BackgroundJobKind.Mcp))
        {
            return;   // the next pass after their ends (each end wakes the loop)
        }

        // Not while /learn runs, waits paused or is pending (2026-12-03, the review's #82): the two would share the one embedded slot, and the
        // reflection's end wakes the loop for the next pass.
        if (_session.IsLearning || Volatile.Read(ref _pausedLearn) is not null || _pendingLearn is not null)
        {
            return;
        }

        _warmClaimed = assistant;
        PrepareTurnAhead(assistant, effective);
        long started = _time.GetTimestamp();
        await _jobs.StartAsync(
            BackgroundJobKind.Warmup,
            async (_, token) =>
            {
                using var hold = HoldIdle();   // the idle unload never stops the server under it
                long? read = await assistant.WarmAsync(token).ConfigureAwait(false);
                DiagnosticLog.Info(WarmupCategory, WarmupLogLine(read, _time.GetElapsedTime(started)));
            },
            outcome =>
            {
                switch (outcome.End)
                {
                    case JobEnd.Cancelled:
                        _transcript.Notice(BackgroundJobText.WarmupCancelled);   // a double-click on 🫖: you asked for it
                        break;
                    case JobEnd.Failed:
                        DiagnosticLog.Warn(WarmupCategory, "The warm-up failed; the first message reads the whole prompt.", outcome.Error);
                        break;
                }

                return Task.CompletedTask;
            },
            cancellationToken, grace: TimeSpan.Zero).ConfigureAwait(false);
    }

    /// <summary>
    /// The next turn's prompt and tools with no turn begun, for the warm-up and <c>/usage</c>'s count (2026-12-25): a line typed at the PC assumed, its
    /// speech as BeginTurn would decide it, no speaker started; no process registry, so the exits noted since the last turn stay for the real
    /// turn's polls.
    /// </summary>
    private void PrepareTurnAhead(Assistant assistant, Settings.AppSettingsData effective)
    {
        bool speaks = effective.TtsOutput && _speech.WouldSpeak;
        bool markdown = MarkdownTurn(effective.TranscriptMarkdown, _pane.Enabled, speaks);
        PrepareTurn(assistant, TurnInputs(effective), _memory, _persona, _operata, _vocalia, speaks, effective.LlmMaxToolIterations,
            ContextGuardFor(effective, _session.ContextLength, replyFloor: TurnReplyFloor()), SkillsFor(effective), markdown, processes: null,
            effective.LlmPreserveThinking, _session.ResolveSampling(effective));
    }

    /// <summary>The warm-up's log line: <c>44,112 tokens read in 14.8 s</c>, or the time alone when the server reported no usage. Pinned.</summary>
    public static string WarmupLogLine(long? read, TimeSpan took)
    {
        string seconds = took.TotalSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s";
        return read is { } tokens
            ? tokens.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " tokens read in " + seconds
            : "prompt read in " + seconds;
    }

    /// <summary>
    /// The wait at <see cref="EnsureLlmAsync"/>'s end: a running warm-up is waited out under the spinner (its read would be lost to a cancel), Esc
    /// ending the wait alone (false: the typed line goes back, the warm-up runs on). Claims the session's assistant, so no warm-up starts after
    /// this use of it. True with no warm-up running.
    /// </summary>
    private async Task<bool> WaitForWarmupAsync(CancellationToken cancellationToken)
    {
        _warmClaimed = _session.Assistant ?? _warmClaimed;
        if (!_jobs.Running(BackgroundJobKind.Warmup))
        {
            return true;
        }

        bool cancelled = await LoadUnderWatchAsync(token => _transcript.WithSpinnerAsync(BackgroundJobText.WaitingForWarmup, async _ =>
        {
            await _jobs.WhenEndedAsync(BackgroundJobKind.Warmup, token).ConfigureAwait(false);
            return true;
        }), cancellationToken).ConfigureAwait(false);
        if (cancelled && !cancellationToken.IsCancellationRequested)
        {
            _transcript.Notice(BackgroundJobText.WarmupWaitStopped);   // the Esc said once here, for every caller (2026-12-03, the review's #20)
        }

        return !cancelled && !cancellationToken.IsCancellationRequested;
    }

    /// <summary>A reconnect, <c>/model</c> or a profile switch: the warm-up of the old connect stops, its end dropped (nothing printed).</summary>
    private Task StopWarmupAsync() => _jobs.StopAsync(BackgroundJobKind.Warmup);
}

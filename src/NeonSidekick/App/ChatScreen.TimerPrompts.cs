using System.Collections.Concurrent;
using NeonSidekick.Diagnostics;
using NeonSidekick.Settings;
using NeonSidekick.Timers;

namespace NeonSidekick.App;

/// <summary>
/// Timers that send a prompt when they end (2026-11-29, the user's ask: <c>/timer 20m pasta -- tell me how to drain it</c>, any slash
/// command allowed as the prompt; <c>/timer</c> only, never the model's <c>start_timer</c>). The prompt is checked when it's set (empty, a
/// stopwatch, an unknown command, a command the page may not run); when the timer ends its alert says what is sent and the line goes by
/// <c>Timers › Command priority</c> (the idle line, or the queue as a typed line) and, during a run, <c>Timers › Loop priority</c> (held until the
/// run ends, or delivered at once). A prompt set under another profile, or in a private conversation that has ended, is never sent.
/// </summary>
internal sealed partial class ChatScreen
{
    /// <summary>Where a timer's prompt came from (2026-11-29): the page's flag and the page itself, kept apart as a page command can run with no page.</summary>
    private sealed record TimerOrigin(bool Web, WebPageRef? Page);

    /// <summary>
    /// The prompts of timers that ended during a run under <c>loop-wait</c> (2026-11-29): not counted by <see cref="LinesNow"/> or
    /// <see cref="LinesWaiting"/>, so a run's "user spoke" checks never see them; released at the idle loop top once no run is active.
    /// </summary>
    private readonly ConcurrentQueue<TimerAlert> _heldTimerPrompts = new();

    /// <summary>Held around every enqueue, drain and rotation of <see cref="_heldTimerPrompts"/> (2026-12-03, the review's #53): a prompt added mid-rotation never escapes a drop or move.</summary>
    private readonly Lock _heldGate = new();

    /// <summary>
    /// Whether <paramref name="alert"/>'s prompt would be sent (2026-12-03, the review's #62), <see cref="DeliverTimerPrompt"/>'s two guards read
    /// ahead: same profile, and no private stretch or the current one. The ring line names the prompt only then: a private one is never printed later.
    /// </summary>
    private bool PromptWillSend(TimerAlert alert) =>
        alert.Prompt is { } prompt && Profiles.NameEquals(prompt.Profile, _settings.ProfileName)
        && (prompt.PrivateStretch.Length == 0 || prompt.PrivateStretch == _private.StretchId);

    /// <summary>The ring's line: the prompt's "sending" only when <see cref="PromptWillSend"/>, else the plain done line.</summary>
    private string TimerAlertLine(TimerAlert alert) => TimerText.AlertLine(PromptWillSend(alert) ? alert : alert with { Prompt = null });

    /// <summary>A run a timer's prompt may wait for: a Ralph loop, a gap review, a code audit or a <c>/loop</c> (a looped command included).</summary>
    private bool TimerRunActive => _ralph is not null || _plan.Reviewing || _audit.Running is not null || _loopEnd is not null;

    /// <summary>
    /// Why <paramref name="prompt"/> can't be a timer's prompt now, or null: empty; a slash line the dispatch reads as unknown or overloaded
    /// (custom commands count), with the dispatch's own words; from the page, a command the page may not run, with its reason.
    /// </summary>
    private string? TimerPromptRefusal(string prompt)
    {
        if (prompt.Length == 0)
        {
            return TimerText.PromptEmpty;
        }

        if (!prompt.StartsWith('/'))
        {
            return null;
        }

        var (command, _) = ParseWithCustom(prompt);
        if (command == SlashCommand.Unknown)
        {
            return TimerText.PromptUnknownCommand(UnknownCommandError(SlashCommands.FirstWord(prompt)));
        }

        if (command == SlashCommand.Overloaded)
        {
            return TimerText.PromptUnknownCommand(NoArgumentError(SlashCommands.FirstWord(prompt)));
        }

        // Never another timer, nor a loop of its own (2026-12-23, the user's call): a ring that sets the next timer never ends.
        if (!TimerPromptAllows(prompt))
        {
            return TimerText.PromptNoTimerOrLoop;
        }

        if (FromWebNow && WebCommands.Check(prompt, WebCommandSettingsNow()) is { Allowed: false } verdict)
        {
            return TimerText.PromptRefusedOnPage(verdict.Reason ?? "");
        }

        return null;
    }

    /// <summary>The prompt as the board keeps it: the text, this profile, the private stretch, and where the command came from.</summary>
    private TimerPrompt NewTimerPrompt(string text) =>
        new(text, _settings.ProfileName, _private.StretchId, new TimerOrigin(FromWebNow, s_originPage.Value));

    /// <summary>
    /// A prompt timer's alert taken (<see cref="AnnounceAlertsAsync"/> at idle, <see cref="PrintAlerts"/> mid-reply): during a run under
    /// <c>loop-wait</c> it is held; under <c>loop-pause</c> a <c>/loop</c> is asked to end after its pass and the prompt delivered now;
    /// otherwise delivered now. Any thread the alerts drain on.
    /// </summary>
    private void FireTimerPrompt(TimerAlert alert, bool midReply)
    {
        if (alert.Prompt is null)
        {
            return;
        }

        if (TimerRunActive)
        {
            if (TimerLoopPriority.Resolve(_effective()) == TimerLoop.LoopWait)
            {
                lock (_heldGate)
                {
                    _heldTimerPrompts.Enqueue(alert);
                }

                return;
            }

            if (_loopEnd is { Asked: false } loop)
            {
                loop.Ask();
                _transcript.Notice(TimerText.LoopEndedForTimer(alert.Name));
            }
        }

        DeliverTimerPrompt(alert, midReply);
    }

    /// <summary>
    /// A timer's <c>/loop end</c> or <c>/loop kill</c> (2026-12-19), <see cref="TimerBoard"/>'s hook as it rings: what to do at once, null for every
    /// other prompt and with no loop. Read as an alert it came too late: a run held it under <c>loop-wait</c>, and a looped <c>/comfy imagine</c> or
    /// <c>/read</c> drains no alert until it is over. Its <c>end</c> only asks. A page's is checked as it stands now, since this skips the dispatch's own
    /// check; refused, it goes on as an ordinary prompt and is refused there. The clock's thread, under the board's lock: it only reads.
    /// </summary>
    private Action? LoopWordOfTimer(TimerAlert alert)
    {
        if (alert.Prompt is not { } prompt || !PromptWillSend(alert)
            || LoopWordToTake(prompt.Text, (prompt.Origin as TimerOrigin)?.Web == true) is not { } word)
        {
            return null;
        }

        return () =>
        {
            DiagnosticLog.Info(TimerBoard.Category, TimerPromptSentLogLine(alert.Name, honor: false));
            if (LoopWordNow(word, takesBack: false) is { } notice)
            {
                SayLoopWord(notice);
            }
        };
    }

    /// <summary>The loop word <paramref name="text"/> is, when there is a loop for it and, from the page, the page may run it; else null. Any thread.</summary>
    private LoopWord? LoopWordToTake(string text, bool web) =>
        ParseLine(text) is (SlashCommand.Loop, var args) && LoopText.WordOf(args) is { } word && LoopToEnd()
        && (!web || WebCommands.Check(text, WebCommandSettingsNow()).Allowed)
            ? word
            : null;

    /// <summary>The held prompts sent, oldest first, once no run is active (the idle loop top, after the alerts).</summary>
    private void ReleaseHeldTimerPrompts()
    {
        if (TimerRunActive)
        {
            return;
        }

        while (true)
        {
            TimerAlert held;
            lock (_heldGate)
            {
                if (!_heldTimerPrompts.TryDequeue(out held))
                {
                    return;
                }
            }

            DeliverTimerPrompt(held, midReply: false);
        }
    }

    /// <summary>
    /// The prompt sent (2026-11-29): not under another profile than it was set in (the alert came, the prompt is skipped with a notice), not
    /// from a private stretch that has ended (a second guard behind <see cref="DropPrivateTimerPrompts"/>); then by <c>Timer command
    /// priority</c>: <c>queue-honor</c> as a typed line, <c>queue-bypass</c> left for the idle line. A page's timer sends a page's line.
    /// </summary>
    private void DeliverTimerPrompt(TimerAlert alert, bool midReply)
    {
        if (alert.Prompt is not { } prompt)
        {
            return;
        }

        if (!Profiles.NameEquals(prompt.Profile, _settings.ProfileName))
        {
            _transcript.Notice(TimerText.PromptSkipped(alert.Name, prompt.Profile));
            return;
        }

        if (prompt.PrivateStretch.Length > 0 && prompt.PrivateStretch != _private.StretchId)
        {
            _transcript.Notice(TimerText.PromptSkippedPrivate(alert.Name));
            return;
        }

        var origin = prompt.Origin as TimerOrigin ?? new TimerOrigin(false, null);
        bool honor = TimerCommandPriority.Resolve(_effective()) == TimerCommand.QueueHonor;
        DiagnosticLog.Info(TimerBoard.Category, TimerPromptSentLogLine(alert.Name, honor));
        SendLine(prompt.Text, origin.Web, origin.Page, onWatcher: midReply, honorQueue: honor);
    }

    /// <summary><c>Timer "pasta" sent its prompt (queue-bypass)</c>: never the prompt's text. Pinned.</summary>
    public static string TimerPromptSentLogLine(string name, bool honor) =>
        $"Timer \"{name}\" sent its prompt ({(honor ? TimerCommandPriority.QueueHonor : TimerCommandPriority.QueueBypass)})";

    /// <summary>
    /// A private stretch ending (2026-11-29, from <see cref="EndPrivateAsync"/>): its timers' prompts dropped (the timers still ring) and its
    /// held prompts let go. Returns how many.
    /// </summary>
    private int DropPrivateTimerPrompts(string stretch)
    {
        if (stretch.Length == 0)
        {
            return 0;
        }

        int dropped = _timers.DropPrompts(stretch);
        lock (_heldGate)
        {
            int held = _heldTimerPrompts.Count;
            for (int i = 0; i < held && _heldTimerPrompts.TryDequeue(out var alert); i++)
            {
                if (alert.Prompt?.PrivateStretch == stretch)
                {
                    dropped++;
                    continue;
                }

                _heldTimerPrompts.Enqueue(alert);
            }
        }

        return dropped;
    }

    /// <summary>
    /// <c>/clear</c> or <c>/new</c> in a private conversation (2026-11-30, the user's call): a timer's prompt set there carries over to the fresh private
    /// stretch, as one set in a normal conversation survives <c>/clear</c>. The next conversation is private too, so nothing leaks. Returns how many.
    /// </summary>
    private int MovePrivateTimerPrompts(string from, string to)
    {
        if (from.Length == 0 || from == to)
        {
            return 0;
        }

        int moved = _timers.MovePrompts(from, to);
        lock (_heldGate)
        {
            int held = _heldTimerPrompts.Count;
            for (int i = 0; i < held && _heldTimerPrompts.TryDequeue(out var alert); i++)
            {
                if (alert.Prompt is { } prompt && prompt.PrivateStretch == from)
                {
                    alert = alert with { Prompt = prompt with { PrivateStretch = to } };
                    moved++;
                }

                _heldTimerPrompts.Enqueue(alert);
            }
        }

        return moved;
    }
}

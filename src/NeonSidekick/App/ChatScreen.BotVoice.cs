using NeonSidekick.Diagnostics;
using NeonSidekick.Settings;
using NeonSidekick.Speech;
using NeonSidekick.UI;

namespace NeonSidekick.App;

// ── Voice input during /botchat (2026-10-02) ──────────────────────────────

internal sealed partial class ChatScreen
{
    /// <summary>The running bot turn a push-to-talk (or the wake phrase) cuts short: its ladder, its number and its token.</summary>
    private sealed record BotTurnHandle(BotEscLadder Ladder, int Id, CancellationTokenSource Cts);

    /// <summary>The bot turn running now, or null between turns.</summary>
    private BotTurnHandle? _botTurn;

    /// <summary>The user asked to talk (the push-to-talk key, or the wake phrase with TTS off): the chat listens before the next bot.</summary>
    private volatile bool _botTalk;

    /// <summary>
    /// The release of the MIDI button whose held talk asked (2026-12-26), else a token that never fires: the newest press's. Set and taken with
    /// <see cref="_botTalk"/> (<see cref="BotListenAsync"/>), both under <see cref="_botTalkGate"/>.
    /// </summary>
    private CancellationToken _botTalkReleased;

    private readonly Lock _botTalkGate = new();

    /// <summary>The wake phrase's arm during a botchat with TTS off; null when not armed.</summary>
    private CancellationTokenSource? _botWake;

    /// <summary>
    /// The push-to-talk key under a <c>/botchat</c> (2026-10-02, the user's report: the key did nothing there — voice input lived on
    /// the idle line alone, which a chat never returns to): the watchers' spend hook sees every key, and this one is the chat's.
    /// With voice input on it is <see cref="RequestBotTalk"/>; off, a notice says how to turn it on. False for every other key — and for
    /// a key that types a character: the push-to-talk keys type none, and a typed 's' shares F4's number (115) where a key reader
    /// fills the key from the character.
    /// </summary>
    private bool BotTalkKey(InputEvent input)
    {
        if (!_botChatRunning || input is not InputEvent.Key { Info: var key } || key.Key != _voice.PushToTalk || key.Modifiers != 0 || !char.IsControl(key.KeyChar) && key.KeyChar != default)
        {
            return false;
        }

        TalkToBots(CancellationToken.None);
        return true;
    }

    /// <summary>The talk of the push-to-talk key or a MIDI button (2026-12-26) under a <c>/botchat</c>: asked for, or with voice off the hint, the bot not stopped.</summary>
    private void TalkToBots(CancellationToken released)
    {
        if (!_voice.Enabled)
        {
            Post(() => _transcript.Notice(VoiceOffHint));
            return;
        }

        RequestBotTalk(released);
    }

    /// <summary>
    /// The user wants to talk (2026-10-02, the user's call: stop the bot, then listen): the speaking voice stops at once, the bot still
    /// replying is cut short — what it wrote stays its line, as an ESC's skip leaves it, without arming the ladder — and a voice or
    /// pause being waited for ends; the chat's loop listens before it picks the next bot (<see cref="BotListenAsync"/>). Any thread.
    /// <paramref name="released"/> can fire only for a talk held on a MIDI button (2026-12-26): the listen ends with it.
    /// </summary>
    private void RequestBotTalk(CancellationToken released)
    {
        lock (_botTalkGate)
        {
            // The newest press's release even with a talk pending (2026-12-26, the last-10 review's #5): the first one's button may have been let go.
            _botTalkReleased = released;
            if (_botTalk)
            {
                return;
            }

            _botTalk = true;
        }

        _speech.Stop();
        if (Volatile.Read(ref _botTurn) is { } turn)
        {
            turn.Ladder.Skip(turn.Id);
            VoiceSession.SafeCancel(turn.Cts);
        }

        // A wait for the voice or the pause is woken by an act; this one does nothing.
        Post(static () => { });
        DiagnosticLog.Debug(VoiceSession.Category, BotTalkLogLine);
    }

    /// <summary>The log's line for a talk asked for under a botchat.</summary>
    public const string BotTalkLogLine = "Botchat: the user asked to talk.";

    /// <summary>
    /// The page that started the running chat (2026-11-13, Design 2b), with the 🔊 its line carried; null for a chat the PC started.
    /// </summary>
    private WebPageRef? _botChatPage;

    /// <summary>A phone listen's hold on the running chat (2026-11-13): set while it listens, completed once its line is queued.</summary>
    private TaskCompletionSource? _botPhoneHold;

    /// <summary>Where the running chat's next bot speaks: by its page's latest 🔊 (and stream) for a page-started chat, else the PC's rule.</summary>
    private VoiceTarget BotVoiceTarget(AppSettingsData effective) => TurnVoiceTarget(effective, _botChatPage, needsStream: true);

    /// <summary>Whether the chat's bots speak anywhere (the picture pacer's and the bot wake's "is there a voice").</summary>
    private bool BotsSpeak(AppSettingsData effective) => BotVoiceTarget(effective).Where != VoiceWhere.Silent;

    /// <summary>
    /// A phone's 🎤 under a running chat (2026-11-13, Design 2b; push-to-talk's way, <see cref="RequestBotTalk"/>): the speaking voice
    /// stops, the bot still replying is cut short as a skip leaves it, and the chat holds before its next bot until the listen lifts the
    /// hold (<see cref="LiftBotPhoneHold"/>). Null when no chat runs. Any thread.
    /// </summary>
    private TaskCompletionSource? RequestBotPhoneTalk()
    {
        if (!_botChatRunning)
        {
            return null;
        }

        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _botPhoneHold, hold)?.TrySetResult();
        _speech.Stop();
        if (Volatile.Read(ref _botTurn) is { } turn)
        {
            turn.Ladder.Skip(turn.Id);
            VoiceSession.SafeCancel(turn.Cts);
        }

        Post(static () => { });
        DiagnosticLog.Debug(VoiceSession.Category, BotPhoneTalkLogLine);
        return hold;
    }

    /// <summary>The listen ended and its line (if any) is queued: the chat goes on. Any thread.</summary>
    private void LiftBotPhoneHold(TaskCompletionSource hold)
    {
        Interlocked.CompareExchange(ref _botPhoneHold, null, hold);
        hold.TrySetResult();
        Post(static () => { });
    }

    /// <summary>The log's line for a phone listen under a botchat.</summary>
    public const string BotPhoneTalkLogLine = "Botchat: a page started a listen.";

    /// <summary>
    /// Ctrl+Alt+B under a running <c>/botchat</c> (2026-10-11, the user's pick: end it in one press, not three up the ESC ladder): the
    /// ladder told the chat ends (<see cref="BotEscLadder.End"/>, the kill switch's way), the speaking voice stopped, the bot still
    /// replying cancelled — not a skip, so the chat's loop reads it as the end — and a voice or pause being waited for woken. A picture
    /// still rendering for the chat runs to its end; the loop stops before the next bot. The chat's own <c>finally</c> keeps it for
    /// <c>/botchat --resume</c> as ever. Any thread.
    /// </summary>
    private void RequestBotEnd()
    {
        if (Volatile.Read(ref _botLadder) is not { } ladder)
        {
            return;
        }

        ladder.End();
        _speech.Stop();
        if (Volatile.Read(ref _botTurn) is { } turn)
        {
            VoiceSession.SafeCancel(turn.Cts);
        }

        Post(static () => { });
        DiagnosticLog.Debug(AppCategory, BotEndLogLine);
    }

    /// <summary>The log's line for a botchat ended by Ctrl+Alt+B.</summary>
    public const string BotEndLogLine = "Botchat: Ctrl+Alt+B ended the chat.";

    /// <summary>Marks <paramref name="turnCts"/> as the bot turn running now until the result is disposed.</summary>
    private IDisposable EnterBotTurn(BotEscLadder ladder, int id, CancellationTokenSource turnCts)
    {
        var handle = new BotTurnHandle(ladder, id, turnCts);
        Volatile.Write(ref _botTurn, handle);
        return new BotTurnScope(this, handle);
    }

    private sealed class BotTurnScope(ChatScreen screen, BotTurnHandle handle) : IDisposable
    {
        public void Dispose() => Interlocked.CompareExchange(ref screen._botTurn, null, handle);
    }

    /// <summary>
    /// Whether the wake phrase may start a talk in a botchat (2026-10-02, the user's call): only with no voice playing — TTS off (or
    /// not ready) — and the wake word ready; with the bots speaking out loud their own voices would set it off, so it is push-to-talk
    /// alone then.
    /// </summary>
    public static bool BotWakeAllowed(bool speaking, bool wakeReady) => !speaking && wakeReady;

    /// <summary>Arms the wake phrase for the chat when <see cref="BotWakeAllowed"/> says so and it is not armed yet; a hit is a <see cref="RequestBotTalk"/> of its own.</summary>
    private void ArmBotWake(AppSettingsData effective)
    {
        // The bots speaking anywhere keep it off (2026-11-13): a page open on the PC would wake it through the speakers.
        if (_botWake is not null || !BotWakeAllowed(BotsSpeak(effective), _voice.WakeReady))
        {
            return;
        }

        var wake = new CancellationTokenSource();
        if (!_voice.ArmWake(wake))
        {
            wake.Dispose();
            return;
        }

        _botWake = wake;
        wake.Token.Register(() => RequestBotTalk(CancellationToken.None));
    }

    /// <summary>Disarms the chat's wake phrase; what it heard (the seed of the listen), or null.</summary>
    private WakeHit? DisarmBotWake()
    {
        if (_botWake is not { } wake)
        {
            return null;
        }

        _botWake = null;
        var hit = _voice.DisarmWake();
        wake.Dispose();
        return hit;
    }

    /// <summary>
    /// The chat's listen, at its loop's top once a talk was asked for: the speaker quiet first, then the push-to-talk listen (or the
    /// wake phrase's, seeded with what it heard) under the spinner. Under <c>STT destination</c> <c>chat</c> the transcript is the user's
    /// line in the chat at once — the <c>›</c> row, then the next bot answers it; under <c>draft</c> it goes to the end of the input
    /// row's draft, sent with Enter as a typed interjection. True when the app token ended it.
    /// </summary>
    private async Task<bool> BotListenAsync(List<BotChatLine> lines, CancellationToken cancellationToken)
    {
        CancellationToken released;
        lock (_botTalkGate)
        {
            released = _botTalkReleased;
            _botTalkReleased = default;
            _botTalk = false;
        }
        var hit = DisarmBotWake();
        await _speech.StopAsync().ConfigureAwait(false);
        if (released.IsCancellationRequested)
        {
            return false;   // the held button let go while the bot wound down (2026-12-26): nothing to listen to
        }

        if (!_voice.Enabled)
        {
            _transcript.Notice(VoiceOffHint);
            return false;
        }

        if (!_voice.IsReady)
        {
            _transcript.Warning(_voice.StatusLine());
            return false;
        }

        var target = SttDestinationMode.Resolve(_effective());
        string label = hit is null ? ListeningLabel(_voice.PushToTalkName, released) : WakeListeningLabel(_voice.WakePhrase, _voice.PushToTalkName);
        var listen = await ListenForRequestAsync(label, hit?.Seed, hit?.HasRequest ?? false, stripWakeWord: hit is not null, options: null, target, hit is null ? released : default, cancellationToken).ConfigureAwait(false);
        if (listen.Exit)
        {
            return true;
        }

        if (listen.Text is null)
        {
            return false;
        }

        if (listen.Text.Length == 0)
        {
            _transcript.Notice(HeardNothingNotice);
            return false;
        }

        if (target == SttTarget.Draft)
        {
            AppendSpokenToDraft(listen.Text);
            _input.Chat.Redraw();
            return false;
        }

        lines.Add(new BotChatLine(BotChat.UserName, listen.Text, IsUser: true));
        return false;
    }
}

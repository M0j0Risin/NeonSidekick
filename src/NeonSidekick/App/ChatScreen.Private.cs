using System.Globalization;
using NeonSidekick.Diagnostics;
using NeonSidekick.Sessions;
using NeonSidekick.Settings;
using NeonSidekick.UI;

namespace NeonSidekick.App;

/// <summary>
/// Private conversations (2026-11-25, the private-conversations plan, the user's ask): a conversation that leaves no trace in session history, at the PC
/// and on the page. <c>/private [on|off]</c> (2026-11-30, the user's ask: a switch like <c>/tts</c>, bare toggles): on switches the one on screen (its
/// saved row and input lines deleted after a yes), off ends it after a question. <c>/clear</c> and <c>/new</c> clean a private conversation up and keep it
/// private (2026-11-30). <c>--private</c>, <c>NEONSIDEKICK_PRIVATE</c> and <c>Private at start</c> start every conversation private. The state and the lists are <see cref="PrivateConversation"/>'s, shared with headless; this part holds the command, the
/// asks and the end (<see cref="EndPrivateAsync"/>), which runs before <see cref="ClearAndRefresh"/>, <see cref="RestoreSession"/> or a profile switch.
/// </summary>
internal sealed partial class ChatScreen
{
    /// <summary>Whether a private conversation is running (review #88, 2026-11-29: the picture windows' marks say the favorite outlives it). Any thread.</summary>
    internal bool IsPrivateNow => _private.IsPrivate;

    /// <summary>The conversation's privacy and its lists.</summary>
    private readonly PrivateConversation _private = new();

    /// <summary>The private conversation's state, for the tests.</summary>
    internal PrivateConversation Private => _private;

    /// <summary>
    /// Whether this conversation is written to the store (2026-11-25): <c>Session logging</c> on and not private. Every write-side read of the setting goes
    /// through it; the reads of other sessions (<c>/learn sessions</c>, a reflection's earlier sessions, <c>session_manager</c>) don't.
    /// </summary>
    private bool SavesSession(AppSettingsData effective) => effective.SessionLogging && !_private.IsPrivate;

    /// <summary>Whether reflection, skill records and <c>save_memory</c> may run: always outside a private conversation, inside it under <c>Private learning</c>.</summary>
    private bool LearnsNow(AppSettingsData effective) => !_private.IsPrivate || effective.PrivateLearning;

    /// <summary>
    /// The turn's disabled set with <c>save_memory</c> and <c>skill_editor</c> added while <see cref="LearnsNow"/> is false (2026-11-25): never
    /// <c>/tools</c>' off-by-name list, so the user's own list is unchanged and the next conversation offers them again. <c>command_editor</c>
    /// (2026-12-13) by its own rule: in every private conversation, whatever <c>Private learning</c> says, so a private run leaves no command behind.
    /// </summary>
    private IReadOnlySet<string> PrivateWithheld(IReadOnlySet<string> disabled, AppSettingsData effective)
    {
        var withheld = WithheldNow(effective);
        return withheld.Count == 0 ? disabled : new HashSet<string>(disabled.Concat(withheld), StringComparer.Ordinal);
    }

    /// <summary>
    /// The tools a private conversation withholds now, else none: what <c>/tools</c> notes as withheld (2026-11-26): the two learning tools while
    /// <see cref="LearnsNow"/> is false, and <c>command_editor</c> while private at all (2026-12-13).
    /// </summary>
    private IReadOnlySet<string> WithheldNow(AppSettingsData effective)
    {
        var withheld = new HashSet<string>(StringComparer.Ordinal);
        if (!LearnsNow(effective))
        {
            withheld.Add(Llm.Tools.SaveMemoryTool.ToolName);
            withheld.Add(Llm.Tools.SkillEditorTool.ToolName);
        }

        if (_private.IsPrivate)
        {
            withheld.Add(Llm.Tools.CommandEditorTool.ToolName);
        }

        return withheld;
    }

    /// <summary>
    /// Why the run itself starts conversations private, or <see cref="PrivateReason.None"/>: the flag, then the variable, then the setting, as
    /// <see cref="SidekickApp.OverriddenBy"/> names them.
    /// </summary>
    private PrivateReason StartReason()
    {
        if (!_effective().PrivateAtStart)
        {
            return PrivateReason.None;
        }

        return _overriddenBy(SettingsField.PrivateAtStart) switch
        {
            SidekickOptions.PrivateFlag => PrivateReason.Flag,
            EnvironmentOverrides.PrivateVariable => PrivateReason.Variable,
            _ => PrivateReason.Setting,
        };
    }

    /// <summary>
    /// A fresh conversation under the flag, variable or setting starts private: the start, <c>/new</c>, <c>/clear</c>, a profile switch. Quiet: the caller
    /// says it (<see cref="PrivateStartLines"/>). True when it went private.
    /// </summary>
    private bool StartPrivateIfSet()
    {
        var reason = StartReason();
        if (_private.IsPrivate || reason == PrivateReason.None)
        {
            return false;
        }

        EnterPrivate(reason);
        return true;
    }

    /// <summary>
    /// The lines a private conversation opens with (2026-12-18, the user's ask: the notice alone, whichever way it went private), and the deletes note
    /// under <c>Private deletes</c> <c>delete</c> (2026-12-03).
    /// </summary>
    private IReadOnlyList<string> PrivateStartLines() =>
        _private.Deletes == PrivateDeletesMode.Delete ? [PrivateText.StartNotice, PrivateText.DeletesForGoodNote] : [PrivateText.StartNotice];

    /// <summary>
    /// <c>delete</c>'s and <c>vault_delete</c>'s view of a private conversation (2026-12-03, <c>Private deletes</c>): its mode while private, and the
    /// card (<see cref="AskPrivateDeleteAsync"/>).
    /// </summary>
    private Llm.Tools.PrivateDeleteHooks PrivateDeletesHooks() =>
        new(() => _private.IsPrivate ? _private.Deletes : null, AskPrivateDeleteAsync);

    /// <summary>
    /// The delete card, at the PC and on the page, whoever answers first (as <see cref="ConfirmBothAsync"/>): Delete for good (the cursor), the bin or
    /// the vault's .trash, Don't delete (Esc too). Null when no one could be asked — no pane, or a gap or audit pass that may not wait on the user
    /// (<see cref="GapAsksBarred"/>) — which deletes as usual.
    /// </summary>
    private async Task<Llm.Tools.PrivateDeleteChoice?> AskPrivateDeleteAsync(string name, Llm.Tools.PrivateDeleteKeeper keeper, CancellationToken turnToken)
    {
        if (!_pane.Enabled || GapAsksBarred(_effective()))
        {
            return null;
        }

        string question = PrivateText.DeleteQuestion(name);
        string caption = PrivateText.DeleteCaption(keeper);
        string[] rows = [PrivateText.DeleteForGoodRow, PrivateText.DeleteKeepRow(keeper), PrivateText.DeleteDeclineRow];
        var page = new MenuPage(question, rows, PrivateText.DeleteHint(keeper))
        {
            Caption = caption,
            Hotkeys = new Dictionary<char, int> { ['d'] = 0, [PrivateText.DeleteKeepKey(keeper)] = 1, ['n'] = 2 },
            Question = true,
        };
        var spec = new WebUi.WebAskSpec("confirm", question,
            [new WebUi.WebChoice("forgood", rows[0]), new WebUi.WebChoice("keep", rows[1]), new WebUi.WebChoice("decline", rows[2])], Body: caption);
        var outcome = await AskBothAsync<int?>(spec, token => _menu.ChooseAsync(page, token), a => a.Choice switch { "forgood" => 0, "keep" => 1, _ => 2 },
            PrivateText.DeleteAskFailed, turnToken).ConfigureAwait(false);
        if (outcome.NeverAsked)
        {
            return null;
        }

        return outcome.Value switch
        {
            0 => Llm.Tools.PrivateDeleteChoice.ForGood,
            1 => Llm.Tools.PrivateDeleteChoice.Keep,
            _ => Llm.Tools.PrivateDeleteChoice.Decline,
        };
    }

    /// <summary>The private stretch Gemini's notice was shown in, so it is shown once a stretch.</summary>
    private string? _geminiPrivateStretch;

    /// <summary>
    /// Once a private stretch (2026-11-25, the user's call; the hosted-providers plan's section 9a): the first turn handed to Gemini's own API says
    /// that Google still gets the messages, keeps them 55 days to check for abuse, and with an unpaid key may use them.
    /// </summary>
    private void NoteGeminiPrivate(Uri? url)
    {
        if (!Diagnostics.PrivateMode.Active || !Llm.Gemini.GeminiApi.IsGeminiApi(url) || _geminiPrivateStretch == _private.StretchId)
        {
            return;
        }

        _geminiPrivateStretch = _private.StretchId;
        _transcript.Notice(Llm.Gemini.GeminiApiText.PrivateNotice);
    }

    private void SayPrivateStart()
    {
        foreach (string line in PrivateStartLines())
        {
            _transcript.Notice(line);
        }
    }

    /// <summary>
    /// The conversation goes private: the stretch, the switches, the pastes' mark (blanked from there at the end), the page told. The input line tags
    /// its lines by its own read of <see cref="PrivateConversation.IsPrivate"/>.
    /// </summary>
    private void EnterPrivate(PrivateReason reason)
    {
        _private.Enter(reason, _effective());
        _privatePasteMark = _input.Pastes.Count;
        _privateClaudeThread.Clear();
        // Claude's own saved threads aren't this conversation's from here: a fresh id, never resumed, for /claude and the server alike.
        _claudeSessionId = null;
        _claudeServerSessionId = null;
        // The advisors' Claude Code ids likewise (2026-11-26, the review's #36): their threads stay, a new id each.
        _advisorThreads.RestoreSessions(null);
        DiagnosticLog.Info(PrivateText.Category, PrivateText.WentPrivateLogLine(reason));
        NudgePrivateChanged();
    }

    /// <summary>The pastes' count when the conversation went private: the end blanks every block from it on (<see cref="PasteBlocks.BlankFrom"/>).</summary>
    private int _privatePasteMark;

    /// <summary>The page's state and the rule follow (the store's version moves neither when nothing was saved).</summary>
    private void NudgePrivateChanged()
    {
        Interlocked.Increment(ref _privateVersion);
    }

    /// <summary>Raised on every switch in or out, for the page's Sessions tag.</summary>
    private int _privateVersion;

    /// <summary>
    /// <c>/private [on|off]</c> (2026-11-30, the user's ask, the <c>/tts</c> shape): on goes private, off ends it, and alone it toggles. Any other word
    /// (<c>new</c> included, gone since <c>/clear</c> keeps a private conversation private) is the usage line. The bare toggle off keeps every guard of
    /// <c>/private off</c>.
    /// </summary>
    private async Task HandlePrivateAsync(string args, CancellationToken cancellationToken)
    {
        if (!TryParseSwitch(args, out bool? on))
        {
            _transcript.Error(PrivateText.Usage);
            return;
        }

        if (on ?? !_private.IsPrivate)
        {
            await GoPrivateAsync(cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await PrivateOffAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>A loop or a bot chat holds the switch back; its words, or null.</summary>
    private string? PrivateRefusal() =>
        InAutomationLoop || _plan.Closing is not null ? PrivateText.LoopRefused
        : _botChatRunning ? PrivateText.BotChatRefused
        : null;

    /// <summary>
    /// <c>/private</c>: the conversation on screen goes private. With a saved row, a yes first (with no row but file checkpoints, its own yes, and those
    /// checkpoints removed); then the reflection and the title job stopped (awaited up to 2 s), the row and its input lines deleted (delete first, flag
    /// second: a failed delete is an error, the conversation stays as it was and a reflection waiting its turn is put back; one that was already running
    /// was stopped), and the conversation carries on.
    /// </summary>
    private async Task GoPrivateAsync(CancellationToken cancellationToken)
    {
        if (_private.IsPrivate)
        {
            _transcript.Notice(PrivateText.AlreadyNotice);
            return;
        }

        if (PrivateRefusal() is { } refused)
        {
            _transcript.Error(refused);
            return;
        }

        long? row = _sessionId;
        var summary = row is { } id ? _sessions.Summary(id) : null;
        // With no row, the turns' file checkpoints are the only trace left (logging off, a failed turn): asked about, and removed on a yes (2026-11-26).
        var stamped = summary is null ? CheckpointTurns.Stamped(_session.History.Messages).Select(s => s.Id).Distinct(StringComparer.Ordinal).ToList() : [];
        if (summary is not null && !await ConfirmAsync(PrivateText.SwitchQuestion(summary.Id, summary.Turns, summary.StartedAt, _sessions.SharingTurns(summary.Id)), cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        if (summary is null && stamped.Count > 0 && !await ConfirmAsync(PrivateText.SwitchCheckpointsQuestion, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        // The reflection waiting its turn is put back if the delete fails (2026-11-26, the review's #93).
        var pending = _pendingLearn;
        var paused = Volatile.Read(ref _pausedLearn);
        await StopConversationJobsAsync().ConfigureAwait(false);
        var lines = _private.StoredLines;
        if (row is not null || lines.Count > 0)
        {
            var outcome = await Task.Run(() => _sessions.DeleteForPrivate(row, lines), CancellationToken.None).ConfigureAwait(false);
            if (outcome == PrivateDeleteOutcome.Failed)
            {
                _pendingLearn = pending;
                Interlocked.CompareExchange(ref _pausedLearn, paused, null);
                _transcript.Error(PrivateText.DeleteFailedError);
                return;
            }

            _private.ForgetStoredLines();
            // Their ↑ entries are the private conversation's now: its end takes them out (2026-11-26, the review's #14).
            _input.TagAsPrivate(lines.Select(line => line.Text));
        }

        if (row is not null)
        {
            // The row is gone: the conversation is no longer a stored session. Only the row's own state goes (2026-11-26, the review's #6): the session
            // allows and the MCP pictures' numbers stay, as the screen and the lists do.
            ForgetSessionRow(advisorLinks: true);
        }

        // On the private record until the store says they went (2026-12-11, review #32: a removal that failed was forgotten, so the conversation's
        // checkpoints outlived the delete the user asked for): tracked before the switch, whose record write takes them, then removed queued
        // behind the commits still landing; the next start's sweep tries again.
        var store = stamped.Count > 0 ? _checkpoints : null;
        if (store is not null)
        {
            foreach (string checkpoint in stamped)
            {
                _private.TrackCheckpoint(checkpoint);
            }
        }

        EnterPrivate(PrivateReason.Command);
        if (store is not null)
        {
            _ = _private.RemoveCheckpointsAsync(store, _settings.ProfileDirectory);
        }

        if (summary is not null)
        {
            _transcript.Notice(PrivateText.DeletedNotice(summary.Id));
        }

        SayPrivateStart();
    }

    /// <summary>
    /// The conversation's background jobs that would write it stopped before a switch (2026-11-25): a running or waiting reflection and the title job,
    /// awaited together up to 2 s. One still running after that finds its writes refused (its row is gone, and its number may soon be another's).
    /// </summary>
    private async Task StopConversationJobsAsync()
    {
        _pendingLearn = null;
        ForgetPausedLearn();
        _session.CancelLearning();
        _session.CancelTitling();
        var jobs = new[] { _session.Learning, _session.Titling }.OfType<Task>().Where(t => !t.IsCompleted).ToArray();
        if (jobs.Length > 0)
        {
            await Task.WhenAny(Task.WhenAll(jobs), Task.Delay(TimeSpan.FromSeconds(2), _time)).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// <c>/private off</c> (and bare <c>/private</c> while private): the private conversation ends as <c>/clear</c> ends it, and a normal one starts;
    /// refused under the flag or variable, a loop or a bot chat. It asks first (<see cref="AskPrivateEndAsync"/>, 2026-11-30, the user's answer: a way
    /// back out), and Stay or Esc leaves everything as it was.
    /// </summary>
    private async Task PrivateOffAsync(CancellationToken cancellationToken)
    {
        if (!_private.IsPrivate)
        {
            _transcript.Notice(PrivateText.NotPrivateNotice);
            return;
        }

        if (_private.Forced)
        {
            _transcript.Error(PrivateText.OffRefused(_overriddenBy(SettingsField.PrivateAtStart) ?? SidekickOptions.PrivateFlag));
            return;
        }

        if (PrivateRefusal() is { } refused)
        {
            _transcript.Error(refused);
            return;
        }

        var choice = await AskPrivateEndAsync(PrivateEndKind.Off, cancellationToken).ConfigureAwait(false);
        if (choice == PrivateEndChoice.Stay)
        {
            _transcript.Notice(PrivateText.StayedNotice);
            return;
        }

        var after = await EndPrivateAsync(cancellationToken, deleteChosen: DeleteChosen(choice)).ConfigureAwait(false);
        ClearAndRefresh();
        _private.Reset();
        PrintAfterEnd(after);
        _transcript.Notice(PrivateText.OffNotice);
    }

    /// <summary>
    /// <c>/new</c>, <c>/clear</c>, <c>/splash</c> and <c>/bench</c> (the dispatch's): a private conversation's stretch ends first (its end steps; timed
    /// prompts and a bot chat's resume carried over) and a fresh private one starts with the same reason (2026-11-30, the user's ask: only
    /// <c>/private off</c> or the exit ends private mode). <c>/new</c> wipes as <c>/clear</c> does while it was private. Outside one, the flag, variable or
    /// setting starts the next one private. In a private chat the pictures question under <c>ask</c> has a Cancel row (<see cref="AskPrivateEndAsync"/>);
    /// a Cancel leaves everything as it was, though a reply the typed <c>/clear</c> stopped stays stopped and its queue stays emptied. Returns false when a
    /// private chat's Cancel kept it.
    /// </summary>
    private async Task<bool> EndPrivateForResetAsync(CancellationToken cancellationToken, Action reset, bool wipeWhenPrivate = true)
    {
        bool was = _private.IsPrivate;
        bool? deleteChosen = null;
        if (was)
        {
            var choice = await AskPrivateEndAsync(PrivateEndKind.Clear, cancellationToken).ConfigureAwait(false);
            if (choice == PrivateEndChoice.Stay)
            {
                _transcript.Notice(PrivateText.NotClearedNotice);
                return false;
            }

            deleteChosen = DeleteChosen(choice);
        }

        var reason = _private.Reason;
        string oldStretch = _private.StretchId;
        var after = await EndPrivateAsync(cancellationToken, deleteChosen: deleteChosen, carryOn: was).ConfigureAwait(false);
        if (was && wipeWhenPrivate)
        {
            ClearAndRefresh();
        }
        else
        {
            reset();
        }

        _private.Reset();
        PrintAfterEnd(after);
        if (was)
        {
            EnterPrivate(reason);
            Guard(() => MovePrivateTimerPrompts(oldStretch, _private.StretchId), 0);
            // The bot chat's resume carries over too, re-tagged as the new stretch's (a private one is resumed only while private).
            if (Volatile.Read(ref _lastBotChat) is { Private.Length: > 0 } chat)
            {
                Interlocked.CompareExchange(ref _lastBotChat, chat with { Private = _private.StretchId }, chat);
            }

            SayPrivateStart();
        }
        else if (StartPrivateIfSet())
        {
            SayPrivateStart();
        }

        return true;
    }

    /// <summary>Which end <see cref="AskPrivateEndAsync"/> asks about (2026-11-30): <c>/private off</c>, or <c>/clear</c> and its kin in a private chat.</summary>
    private enum PrivateEndKind
    {
        Off,
        Clear,
    }

    /// <summary>
    /// The answer: stay private (or not cleared), or go ahead keeping or deleting the pictures, or go ahead with the pictures' question after the
    /// stop (<see cref="Unasked"/>, 2026-12-03, the review's #19: under <c>ask</c> with none listed yet but some still being made).
    /// </summary>
    private enum PrivateEndChoice
    {
        Stay,
        Keep,
        Delete,
        Unasked,
    }

    /// <summary>The end's <c>deleteChosen</c> for <paramref name="choice"/>: null leaves the question to the end, after the pictures stop.</summary>
    private static bool? DeleteChosen(PrivateEndChoice choice) => choice == PrivateEndChoice.Unasked ? null : choice == PrivateEndChoice.Delete;

    /// <summary>
    /// Whether a picture is still being made (2026-12-03, the review's #19), from the four sources the end's stop drains: ComfyUI busy, a queued
    /// picture, an unfinished <c>/comfy imagine</c> job and an unfinished 📹 still.
    /// </summary>
    private bool PicturesInFlight()
    {
        if (_comfy.Busy || _pendingPictures.Count > 0 || _imagining.Any(j => !j.Job.IsCompleted))
        {
            return true;
        }

        lock (_homeGate)
        {
            return _homeStills.Any(still => !still.IsCompleted);
        }
    }

    /// <summary>
    /// The question before a private conversation's end (2026-11-30, the user's answers: ending asks first, and Esc means stay private). Under <c>ask</c>
    /// with a file listed: one three-row page (Stay private / End, keep / End, delete, or Cancel / Clear, keep / Clear, delete), the cursor on the first.
    /// Otherwise <see cref="PrivateEndKind.Off"/> asks the yes/no (a caption naming the files under <c>delete</c>), and <see cref="PrivateEndKind.Clear"/>
    /// asks nothing. Without a pane: the typed yes/no for off, pictures kept and logged as before. Anything that can't answer is Stay.
    /// </summary>
    private async Task<PrivateEndChoice> AskPrivateEndAsync(PrivateEndKind kind, CancellationToken cancellationToken)
    {
        var (pictures, pdfs) = Guard(() => _private.CountFiles(), (0, 0));
        int total = pictures + pdfs;
        var setting = _private.Pictures == PrivatePicturesMode.Delete ? PrivateEndChoice.Delete : PrivateEndChoice.Keep;
        if (_private.Pictures == PrivatePicturesMode.Ask && total > 0)
        {
            if (!FromWebNow && !_menu.CanShowMenus())
            {
                if (kind == PrivateEndKind.Off && !await ConfirmAsync(PrivateText.EndQuestion, cancellationToken).ConfigureAwait(false))
                {
                    return PrivateEndChoice.Stay;
                }

                DiagnosticLog.Info(PrivateText.Category, PrivateText.KeptUnaskedLogLine(pictures, pdfs));
                return PrivateEndChoice.Keep;
            }

            int picked = await AskPrivateEndPageAsync(kind, pictures, pdfs, cancellationToken).ConfigureAwait(false);
            return picked switch
            {
                1 => PrivateEndChoice.Keep,
                2 => PrivateEndChoice.Delete,
                _ => PrivateEndChoice.Stay,
            };
        }

        // Under ask with nothing listed yet but pictures still being made: the end asks after the stop, when they are in (2026-12-03).
        if (_private.Pictures == PrivatePicturesMode.Ask && Guard(PicturesInFlight, false))
        {
            setting = PrivateEndChoice.Unasked;
        }

        if (kind == PrivateEndKind.Clear)
        {
            return setting;
        }

        string question = setting == PrivateEndChoice.Delete && total > 0 ? PrivateText.EndQuestion + "\n" + PrivateText.EndDeleteCaption(pictures, pdfs) : PrivateText.EndQuestion;
        return await ConfirmAsync(question, cancellationToken).ConfigureAwait(false) ? setting : PrivateEndChoice.Stay;
    }

    /// <summary>
    /// The three-row page, on the page and the PC when the page asked (as <see cref="AskPrivatePicturesAsync"/>), else the pane: 0 is Stay or Cancel (Esc,
    /// a close, an unknown or missing answer), 1 keep, 2 delete.
    /// </summary>
    private async Task<int> AskPrivateEndPageAsync(PrivateEndKind kind, int pictures, int pdfs, CancellationToken cancellationToken)
    {
        bool off = kind == PrivateEndKind.Off;
        int total = pictures + pdfs;
        string question = off ? PrivateText.EndPicturesQuestion(pictures, pdfs) : PrivateText.ClearPicturesQuestion(pictures, pdfs);
        string caption = PrivateText.PicturesCaption(total);
        string[] rows = off
            ? [PrivateText.StayRow, PrivateText.EndKeepRow(total), PrivateText.EndDeleteRow(total)]
            : [PrivateText.CancelRow, PrivateText.ClearKeepRow(total), PrivateText.ClearDeleteRow(total)];
        var page = new MenuPage(question, rows, off ? PrivateText.EndHint : PrivateText.ClearHint)
        {
            Caption = caption,
            Hotkeys = new Dictionary<char, int> { [off ? 's' : 'c'] = 0, ['k'] = 1, ['d'] = 2 },
            Question = true,
        };

        if (FromWebNow)
        {
            var spec = new WebUi.WebAskSpec("confirm", question,
                [new WebUi.WebChoice(off ? "stay" : "cancel", rows[0]), new WebUi.WebChoice("keep", rows[1]), new WebUi.WebChoice("delete", rows[2])], Body: caption);
            var outcome = await RaceAsync<int?>(spec, token => _menu.ChooseAsync(page, token), a => a.Choice switch { "keep" => 1, "delete" => 2, _ => 0 }, "", cancellationToken, noticeAnswer: false).ConfigureAwait(false);
            return outcome.NeverAsked ? 0 : outcome.Value ?? 0;
        }

        try
        {
            return await _menu.ChooseAsync(page, cancellationToken).ConfigureAwait(false) ?? 0;
        }
        catch (OperationCanceledException)
        {
            return 0;
        }
    }

    /// <summary>What the end has to say once the wipe is done.</summary>
    private sealed record PrivateEndLines(IReadOnlyList<string> Lines);

    private void PrintAfterEnd(PrivateEndLines? after)
    {
        foreach (string line in after?.Lines ?? [])
        {
            _transcript.Notice(line);
        }
    }

    /// <summary>
    /// A private conversation's end (2026-11-25), before the caller's wipe (<see cref="ClearAndRefresh"/>, <see cref="RestoreSession"/>, a profile switch), in
    /// this order (2026-11-26, the review's fixes): the pictures being made cancelled (<c>/comfy imagine</c>'s and a bot chat's, as the strip's double-click
    /// does) and awaited a few seconds, so one saved as the cancel lands is counted; the pictures asked about (under <c>ask</c>, only when the list names a
    /// file still there) and deleted under <c>delete</c> or a Delete, with the spill logs, temp copies and owed files; the file checkpoints made while
    /// private removed (queued behind their commits, the profile folder taken now); the pastes added while private blanked; the Claude thread and a
    /// private bot chat let go; the <c>/log</c> window's lines dropped; the store's owed tidy; the stretch left; the input line's private lines dropped
    /// (after the leave: a line before it was never stored and is tagged, one after it stored and untagged); the messages still waiting dropped, nothing
    /// of them handed back to a page (2026-12-26, the last-10 review's #16 and #34), nor what was kept or heard for one that is away, nor, unless
    /// <paramref name="carryOn"/>, the uploads held for the next message; the log's hide let go. Each step is guarded
    /// on its own and safe to run twice. Null when the conversation wasn't private; otherwise the lines to print after the wipe.
    /// </summary>
    /// <param name="cancellationToken">The pictures question's token.</param>
    /// <param name="canAsk">False where nothing may ask (the pictures kept, logged).</param>
    /// <param name="deleteChosen">The answer asked before the end (<see cref="AskPrivateEndAsync"/>, 2026-11-30): its own question skipped, and the stop's
    /// late pictures deleted with the rest when it says delete.</param>
    /// <param name="carryOn">2026-11-30: <c>/clear</c> and its kin in a private chat; the timed prompts and the bot chat's resume are left for the next
    /// private stretch.</param>
    private async Task<PrivateEndLines?> EndPrivateAsync(CancellationToken cancellationToken, bool canAsk = true, bool? deleteChosen = null, bool carryOn = false)
    {
        if (!_private.IsPrivate)
        {
            return null;
        }

        var lines = new List<string>();
        var deletedNow = new System.Runtime.CompilerServices.StrongBox<bool>(deleteChosen == true);
        await StopPicturesAsync(deletedNow).ConfigureAwait(false);
        bool delete = deleteChosen ?? _private.Pictures == PrivatePicturesMode.Delete;
        var (pictures, pdfs) = Guard(() => _private.CountFiles(), (0, 0));
        if (deleteChosen is null && _private.Pictures == PrivatePicturesMode.Ask && pictures + pdfs > 0)
        {
            bool? choice = canAsk ? await AskPrivatePicturesAsync(pictures, pdfs, cancellationToken).ConfigureAwait(false) : null;
            if (choice is null)
            {
                DiagnosticLog.Info(PrivateText.Category, PrivateText.KeptUnaskedLogLine(pictures, pdfs));
            }

            delete = choice == true;
        }

        deletedNow.Value = delete;
        var result = Guard(() => _private.DeleteFiles(delete, IsHeldOpen), new PrivateFilesResult(0, 0, [], []));
        if ((delete && pictures + pdfs + result.Favorites + result.Unsure > 0) || result.Failed.Count > 0)
        {
            lines.Add(PrivateText.DeletedLine(result.Pictures, result.Pdfs, result.Open, result.Failed, result.Favorites, result.Unsure));
        }

        if (!delete && _private.Pictures == PrivatePicturesMode.Ask && pictures + pdfs > 0)
        {
            lines.Insert(0, PrivateText.KeptLine(pictures, pdfs));
        }

        string profile = _settings.ProfileDirectory;
        Guard(() => { RemovePrivateCheckpoints(profile); return 0; }, 0);
        Guard(() => _input.Pastes.BlankFrom(_privatePasteMark), 0);
        _privateClaudeThread.Clear();
        // A private bot chat is never carried on after its conversation: --resume would begin a row and save every line. /clear's carry-on keeps it for
        // the next private stretch (2026-11-30).
        if (!carryOn && Volatile.Read(ref _lastBotChat) is { Private.Length: > 0 })
        {
            Volatile.Write(ref _lastBotChat, null);
        }
        Guard(() => { DiagnosticBuffer.Attached?.DropAll(new DiagnosticEvent(DateTime.UtcNow, DiagnosticLevel.Info, PrivateText.Category, PrivateText.LogDroppedLine, null)); return 0; }, 0);
        Guard(() => { _sessions.RetryPrivateTidy(); return 0; }, 0);
        // A prompt typed here never fires into a later, saved conversation (2026-11-29): the stretch's timers ring without it.
        int droppedPrompts = carryOn ? 0 : Guard(() => DropPrivateTimerPrompts(_private.StretchId), 0);
        if (droppedPrompts > 0)
        {
            lines.Add(Timers.TimerText.PromptsDroppedLine(droppedPrompts));
        }

        _private.Leave();
        Guard(() => _input.ForgetPrivate(), 0);
        // A phone still listening, or its words being read (2026-12-27, the last-10 review's #4): before the drop, or what it heard here joined the queue
        // after it and was sent into the next, saved conversation.
        Guard(() => { CancelPageListens(); return 0; }, 0);
        // Here, not by the caller's own drop after it: that one hands the text back, and a page empties its box as it hears of this end, so the private
        // words would land in the next conversation's.
        if (Guard(() => DropWaiting(web: true, giveBack: null, sent: true), 0) is > 0 and var waiting)
        {
            lines.Add(QueueDroppedNotice(waiting));
        }

        Guard(() =>
        {
            ForgetWebHeard();
            if (carryOn)
            {
                _webUi.ForgetDrafts();
            }
            else
            {
                _webUi.ForgetAttachments();
            }

            return 0;
        }, 0);
        // The log hides on until the ended conversation's jobs have stopped: a reflection still running keeps it on, released as it ends.
        if (!_session.IsLearning)
        {
            _private.ReleaseLog();
        }
        else if (_session.Learning is { } learning)
        {
            _ = learning.ContinueWith(_ => _private.ReleaseLog(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }

        DiagnosticLog.Info(PrivateText.Category, PrivateText.EndedLogLine);
        NudgePrivateChanged();
        return new PrivateEndLines(lines);
    }

    /// <summary>How long the end waits for the pictures it cancelled.</summary>
    private static readonly TimeSpan PicturesStopWait = TimeSpan.FromSeconds(3);

    /// <summary>
    /// The end's first step: every picture being made cancelled (<see cref="DrainPictures"/>), the background <c>/comfy imagine</c>s awaited up to
    /// <see cref="PicturesStopWait"/>, then let go. One still running past that is logged; a picture it saves later is owed a delete when the end deleted
    /// (<paramref name="deleted"/>, known once the end has asked), never left as the next conversation's.
    /// </summary>
    private async Task StopPicturesAsync(System.Runtime.CompilerServices.StrongBox<bool> deleted)
    {
        Guard(DrainPictures, false);
        var jobs = _imagining.Select(j => j.Job).ToList();
        _imagining.Clear();
        List<Task<string?>> stills;
        lock (_homeGate)
        {
            stills = [.. _homeStills];   // the 📹 chip's stills (2026-11-28, #34), waited on with /comfy imagine's jobs
        }

        var running = jobs.Where(j => !j.IsCompleted).Cast<Task>().Concat(stills.Where(s => !s.IsCompleted)).ToArray();
        if (running.Length > 0)
        {
            await Task.WhenAny(Task.WhenAll(running), Task.Delay(PicturesStopWait, _time)).ConfigureAwait(false);
        }

        foreach (var still in stills.Where(s => !s.IsCompleted))
        {
            DiagnosticLog.Info(PrivateText.Category, PrivateText.PictureStillRunningLogLine);
            _ = still.ContinueWith(done =>
            {
                if (deleted.Value && done.IsCompletedSuccessfully && done.Result is { Length: > 0 } path)
                {
                    _private.Owe(path);
                }
            }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }

        foreach (var job in jobs.Where(j => !j.IsCompleted))
        {
            DiagnosticLog.Info(PrivateText.Category, PrivateText.PictureStillRunningLogLine);
            _ = job.ContinueWith(done =>
            {
                if (deleted.Value && done.IsCompletedSuccessfully)
                {
                    foreach (var image in done.Result.Images)
                    {
                        if (image.Path is { Length: > 0 } path)
                        {
                            _private.Owe(path);
                        }
                    }
                }
            }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
    }

    /// <summary>
    /// The file checkpoints made while private removed with their saved files (<see cref="Files.ICheckpointStore.RemoveNow"/>), in <paramref name="profile"/>;
    /// they stay on the crash record until the store says they went (<see cref="PrivateConversation.RemoveCheckpointsAsync"/>).
    /// </summary>
    private void RemovePrivateCheckpoints(string profile) => _ = _private.RemoveCheckpointsAsync(_checkpoints, profile);

    /// <summary>
    /// A restore (<c>/sessions</c>, its pane, the mid-turn hand-over, the page's resume): outside a private conversation <see cref="RestoreSession"/> as ever.
    /// While private, the row is loaded and parsed first (a session gone or unreadable is its error, and the private conversation stays); then under the
    /// flag or variable the private conversation ends (its end steps, its pictures question) and the session opens as a private copy, a new stretch — no
    /// row, no title, no Claude or advisor ids — and under <c>/private</c> or the setting a yes ends it and the session resumes as usual.
    /// </summary>
    private async Task<bool> RestoreFlowAsync(long id, CancellationToken cancellationToken)
    {
        if (!_private.IsPrivate)
        {
            // A new conversation's lists start empty (2026-11-26, the review's #2), only once it is on screen: a false leaves the one there whole.
            bool replaced = RestoreSession(id);
            if (replaced)
            {
                _private.Reset();
            }

            return replaced;
        }

        if (_sessions.Load(id) is not { } record)
        {
            _transcript.Error(SessionMissingError(id));
            return false;
        }

        try
        {
            SessionHistory.FromJsonWhole(record.HistoryJson, out _);
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or FormatException)
        {
            _transcript.Error(SessionRestoreFailedError(id, ex.Message));
            return false;
        }

        var reason = _private.Reason;
        bool copy = _private.Forced;
        if (!copy && !await ConfirmAsync(PrivateText.RestoreQuestion(id), cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        var after = await EndPrivateAsync(cancellationToken).ConfigureAwait(false);
        _private.Reset();
        if (copy)
        {
            EnterPrivate(reason);
        }

        // The record already read and parsed is the one opened, so nothing can fail past the end; should it still, the ended conversation is wiped.
        bool restored = RestoreSession(id, record, privateCopy: copy);
        if (!restored)
        {
            ClearAndRefresh();
        }

        PrintAfterEnd(after);
        return restored;
    }

    /// <summary>
    /// A file the images folder's writers created (any thread): listed for the conversation (under every <c>Private pictures</c> value and outside private
    /// too, as <c>delete</c> covers pictures saved before a switch); a splash picture never.
    /// </summary>
    private void TrackCreatedPicture(string full)
    {
        string splash = _settings.ProfileSplashDirectory;
        if (Files.MadeFiles.IsUnder(full, splash))
        {
            return;
        }

        _private.TrackPicture(full);
    }

    /// <summary>
    /// A new file the picture menu's edit wrote from <paramref name="source"/> (any thread): one of the conversation's pictures makes it one too (2026-11-26,
    /// the review's #24), so a private end deletes the edit with the original.
    /// </summary>
    internal void PictureCreated(string source, string written)
    {
        if (_private.Tracks(source))
        {
            _private.TrackPicture(written);
        }
    }

    /// <summary>
    /// The pictures question at the app's exit (2026-11-25): only at <c>/exit</c> and Ctrl+C twice (end of input and the app token keep them), under
    /// <c>ask</c>, with a listed file still there. Null when not asked (kept).
    /// </summary>
    private async Task<bool?> AskPrivateAtExitAsync()
    {
        if (!_private.IsPrivate || _private.Pictures != PrivatePicturesMode.Ask || _exitReason is not (ExitByCommand or ExitByInterrupt))
        {
            return null;
        }

        var (pictures, pdfs) = Guard(() => _private.CountFiles(), (0, 0));
        if (pictures + pdfs == 0)
        {
            return null;
        }

        // Awaited inside the guard (2026-11-26, the review's #103 part): a pane that throws keeps the pictures, logged, never ends the exit.
        try
        {
            return await AskPrivatePicturesAsync(pictures, pdfs, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Warn(PrivateText.Category, PrivateText.EndStepFailedLogLine(ex.GetType().Name), ex);
            return null;
        }
    }

    /// <summary>
    /// The private conversation's end at the app's exit: the deletes (pictures under <c>delete</c> or a Delete, the owed files even when not private), the
    /// checkpoints made while private, the store's owed tidy, the stretch left with the crash entry's hide latched. The line naming a file left, or null;
    /// printed after the screen is gone.
    /// </summary>
    private string? EndPrivateAtExit(bool? choice)
    {
        if (!_private.IsPrivate)
        {
            var owed = Guard(() => _private.DeleteOwed(), []);
            return PrivateText.LeftAtExitLine([], owed);
        }

        var (pictures, pdfs) = Guard(() => _private.CountFiles(), (0, 0));
        if (_private.Pictures == PrivatePicturesMode.Ask && choice is null && pictures + pdfs > 0)
        {
            DiagnosticLog.Info(PrivateText.Category, PrivateText.KeptUnaskedLogLine(pictures, pdfs));
        }

        bool delete = _private.Pictures == PrivatePicturesMode.Delete || choice == true;
        var result = Guard(() => _private.DeleteFiles(delete, IsHeldOpen), new PrivateFilesResult(0, 0, [], []));
        string profile = _settings.ProfileDirectory;
        Guard(() => { RemovePrivateCheckpoints(profile); return 0; }, 0);
        Guard(() => { _sessions.RetryPrivateTidy(); return 0; }, 0);
        if (PrivateMode.HideLog)
        {
            PrivateMode.HidAtExit = true;   // a crash after this still keeps no message (2026-11-26, the review's #34)
        }

        _private.Leave();
        _private.ReleaseLog();
        return PrivateText.LeftAtExitLine(result.Open, result.Failed, delete ? result.Favorites : 0, delete ? result.Unsure : 0);
    }

    /// <summary>One end step guarded on its own: a throw is logged and the rest go on.</summary>
    private static T Guard<T>(Func<T> step, T fallback)
    {
        try
        {
            return step();
        }
        catch (Exception ex)
        {
            DiagnosticLog.Warn(PrivateText.Category, PrivateText.EndStepFailedLogLine(ex.GetType().Name), ex);
            return fallback;
        }
    }

    /// <summary>
    /// Whether the viewer holds <paramref name="path"/> open now (the one a delete would fail on). A file or folder gone is not held (2026-11-26, the
    /// review's #66: both are IOExceptions).
    /// </summary>
    private bool IsHeldOpen(string path)
    {
        try
        {
            using var probe = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return false;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or UnauthorizedAccessException)
        {
            return false;
        }
        catch (IOException)
        {
            return true;
        }
    }

    /// <summary>A draft file the editor left deleted; one that won't go is a temp copy of the conversation's, which a private end deletes (2026-11-26).</summary>
    private void DropDraft(string? path)
    {
        if (path is not null && File.Exists(path) && !DraftFile.TryDelete(path))
        {
            _private.TrackTemp(path);
        }
    }

    /// <summary>
    /// The pictures question (the user's ask: <c>ask</c> is the default): Keep or Delete, the cursor on Keep, Esc keeps; <c>k</c> and <c>d</c> move the cursor.
    /// When the page started the end, on the page too, whether or not the pane is on (2026-11-26, the review's #95; the page alone without one). True for
    /// Delete, false for Keep, null when nothing could answer.
    /// </summary>
    private async Task<bool?> AskPrivatePicturesAsync(int pictures, int pdfs, CancellationToken cancellationToken)
    {
        string question = PrivateText.PicturesQuestion(pictures, pdfs);
        string caption = PrivateText.PicturesCaption(pictures + pdfs);
        if (FromWebNow)
        {
            var spec = new WebUi.WebAskSpec("confirm", question, [new WebUi.WebChoice("keep", PrivateText.KeepRow), new WebUi.WebChoice("delete", PrivateText.DeleteRow)], Body: caption);
            var outcome = await RaceAsync<int?>(spec, token => _menu.ChooseAsync(PicturesPage(question, caption), token), a => a.Choice == "delete" ? 1 : 0, "", cancellationToken, noticeAnswer: false).ConfigureAwait(false);
            return outcome.NeverAsked ? null : outcome.Value == 1;
        }

        if (!_menu.CanShowMenus())
        {
            return null;
        }

        try
        {
            int? picked = await _menu.ChooseAsync(PicturesPage(question, caption), cancellationToken).ConfigureAwait(false);
            return picked == 1;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>
    /// The profile's crash records swept (2026-12-09, the twinkling-stream plan's Item #5): a private conversation a crash, kill or power loss cut short
    /// finished as its end would have, its question (under <c>ask</c>) on the pane. Its lines as notices. Never throws.
    /// </summary>
    private async Task SweepPrivateRecordsAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<string> lines;
        try
        {
            lines = await PrivateRecordSweep.RunAsync(_settings.ProfileDirectory, (pictures, pdfs) => AskSweptPicturesAsync(pictures, pdfs, cancellationToken), _checkpoints,
                path => FavoritesSnapshotNow().Guard(path), IsHeldOpen).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DiagnosticLog.Warn(PrivateText.Category, PrivateText.RecordFailedLogLine(ex.GetType().Name), ex);
            return;
        }

        foreach (string line in lines)
        {
            _transcript.Notice(line);
        }
    }

    /// <summary>
    /// The sweep's question: Keep or Delete, as the end's (<see cref="AskPrivatePicturesAsync"/>'s menu path: the start has no page request in hand).
    /// Null when nobody could be asked (the pictures wait for a start that can ask); Esc keeps; a cancel (the app ending) is no answer, null, so the
    /// record stays for the next start (2026-12-11, review #4).
    /// </summary>
    private async Task<bool?> AskSweptPicturesAsync(int pictures, int pdfs, CancellationToken cancellationToken)
    {
        if (!_menu.CanShowMenus())
        {
            return null;
        }

        try
        {
            int? picked = await _menu.ChooseAsync(PicturesPage(PrivateText.SweepQuestion(pictures, pdfs), PrivateText.PicturesCaption(pictures + pdfs)), cancellationToken).ConfigureAwait(false);
            return picked is null && cancellationToken.IsCancellationRequested ? null : picked == 1;   // the pane answers a cancel as Esc: told apart here
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    private static MenuPage PicturesPage(string question, string caption) =>
        new MenuPage(question, [PrivateText.KeepRow, PrivateText.DeleteRow], PrivateText.PicturesHint)
        {
            Caption = caption,
            Hotkeys = new Dictionary<char, int> { ['k'] = 0, ['d'] = 1 },
            Question = true,
        };

    /// <summary>The line the Status icons' 🕶️ runs after its yes (2026-12-01, on the upper rule until 2026-12-03): <c>/clear</c>, its private path. Pinned.</summary>
    public const string PrivateClearLine = "/clear";

    // 🕶️ double-clicked under a reply (2026-12-01): set until the idle loop's top takes it, as 📌's unpin is held (_unpinOnIdle).
    private int _privateClearOnIdle;

    /// <summary>
    /// A double-click on 🕶️ at the idle line (2026-12-01, the user's ask; on the upper rule until 2026-12-03, the status bar's Status icons since, the
    /// user's call): asks and then clears as <c>/clear</c> does. True when the dispatch ended the screen.
    /// </summary>
    private Task<bool> PrivateClearAsync(CancellationToken cancellationToken) => ClearPrivateFromMarkAsync(cancellationToken);

    /// <summary>
    /// 🕶️'s clear (2026-12-01, the user's ask: <c>/clear</c> from the mark, with its confirmation): a yes/no first, unless <c>/clear</c>'s own pictures
    /// question will ask (it has a Cancel), then the line through the dispatch. Nothing when the conversation is no longer private.
    /// </summary>
    private async Task<bool> ClearPrivateFromMarkAsync(CancellationToken cancellationToken)
    {
        if (!_private.IsPrivate)
        {
            return false;
        }

        if (!PrivateEndAsksPictures() && !await ConfirmAsync(PrivateText.ClearQuestion, cancellationToken).ConfigureAwait(false))
        {
            _transcript.Notice(PrivateText.NotClearedNotice);
            return false;
        }

        await StopTailFromAsync(null).ConfigureAwait(false);   // a PC tail only, as a command run
        return await HandleAsync(PrivateClearLine, [], cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Whether <see cref="AskPrivateEndAsync"/> asks its pictures question now (its own condition, read without asking).</summary>
    private bool PrivateEndAsksPictures()
    {
        var (pictures, pdfs) = Guard(() => _private.CountFiles(), (0, 0));
        return _private.Pictures == PrivatePicturesMode.Ask && pictures + pdfs > 0 && (FromWebNow || _menu.CanShowMenus());
    }

    /// <summary>
    /// 🕶️'s double-click under a reply (2026-12-01): the clear held for the idle line, said once (a second does nothing), so it never stops the
    /// reply as a typed <c>/clear</c> would. Notices go through the queue the camera's click uses.
    /// </summary>
    private void PrivateClearWatched()
    {
        if (Interlocked.CompareExchange(ref _privateClearOnIdle, 1, 0) == 0)
        {
            _learnNotices.Enqueue(MidTurnDeferredNotice(PrivateClearLine));
            SignalAlert();
        }
    }

    /// <summary>
    /// The idle loop's top (2026-12-01): a 🕶️ double-click under the reply asks and clears now. True when the dispatch ended the screen. Private
    /// ended meanwhile (2026-12-03, the review's #21): the held clear says so, as its "after this reply" promised something.
    /// </summary>
    private async Task<bool> TakePrivateClearOnIdleAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _privateClearOnIdle, 0) == 0)
        {
            return false;
        }

        if (!_private.IsPrivate)
        {
            _transcript.Notice(PrivateText.NotPrivateNotice);
            return false;
        }

        return await ClearPrivateFromMarkAsync(cancellationToken).ConfigureAwait(false);
    }
}

using NeonSidekick.Audits;
using NeonSidekick.Diagnostics;
using NeonSidekick.UI;
using NeonSidekick.WebUi;

namespace NeonSidekick.App;

// ── Commands from the Web UI's page (later on 2026-10-14, the user's ask) ───
// A slash command the page sends goes through the same dispatch a typed one does, at the idle line. What differs is where it came from:
// a question it asks is put on the page and the PC at once (RaceAsync, the first answer wins), a pick is a card on the page, a list a card,
// and a draft it fills goes to the page's draft. The origin rides the dispatch as an AsyncLocal, set where the line is taken and put back
// to the PC's wherever the PC's own hand takes over (the watcher, a chord, a later pass off a pane, a turn's hand-overs).

/// <summary>One row of a pick raced on the PC and the page: the value it stands for, its words and a note.</summary>
internal sealed record PickOption(string Value, string Label, string? Note = null);

/// <summary>Who sent the command running now: the PC (typed, a chord, a click) or the Web UI's page.</summary>
internal enum CommandOrigin
{
    Pc,
    Web,
}

internal sealed partial class ChatScreen
{
    /// <summary>
    /// The origin of the command being dispatched (later on 2026-10-14). Only the dispatch path reads it — the idle line's arms and what they
    /// await — never a timer's callback or a job behind the line, which run under whatever origin started them and must not ask by it.
    /// </summary>
    private static readonly AsyncLocal<CommandOrigin> s_origin = new();

    /// <summary>
    /// The page a page's dispatch came from, with its 🔊 (2026-11-13, the webui-voice plan): beside <see cref="s_origin"/>, so a command that sends
    /// one message (a saved prompt, a custom command) answers that page, and a <c>/botchat</c> from the page speaks there. Null from the PC.
    /// </summary>
    private static readonly AsyncLocal<WebPageRef?> s_originPage = new();

    /// <summary>
    /// A command from the page is being dispatched (later on 2026-10-14): <see cref="WaitingAtPc"/> then names a pane the PC opened with no ask on
    /// the page, so the page says what it waits for rather than nothing. The safety net under <see cref="WebCommands"/>' refusals.
    /// </summary>
    private volatile bool _webDispatching;

    /// <summary>The lines held for the idle line and their hand-back to the page, one at a time (<see cref="Pend"/>, <see cref="DropQueue"/>).</summary>
    private readonly object _pendingGate = new();

    /// <summary>Whether the command running now came from the page.</summary>
    private static bool FromWebNow => s_origin.Value == CommandOrigin.Web;

    /// <summary>Runs <paramref name="run"/> under <paramref name="origin"/>: an async run takes it into its awaits; the caller's own is put back as it returns.</summary>
    private static T WithOrigin<T>(CommandOrigin origin, Func<T> run, WebPageRef? page = null)
    {
        var was = s_origin.Value;
        var wasPage = s_originPage.Value;
        s_origin.Value = origin;
        s_originPage.Value = origin == CommandOrigin.Web ? page : null;
        try
        {
            return run();
        }
        finally
        {
            s_origin.Value = was;
            s_originPage.Value = wasPage;
        }
    }

    /// <summary>The settings a command from the page is checked against, as they stand now.</summary>
    private WebCommandSettings WebCommandSettingsNow()
    {
        var effective = _effective();
        return new WebCommandSettings(effective.WebUiCommands, effective.FileTools, effective.ObsidianTools, effective.WebUiShoppingControls, WebTabsNow().YouTube,
            _customCommands.Recent().Names,   // 2026-10-30: read on a Kestrel thread too, behind the catalog's lock
            HomeTab: WebTabsNow().Home,   // 2026-11-13: /ha camera points at the Home tab's cameras, or at its setting
            AdvisorTemplateIds: AdvisorTemplateIds());   // 2026-11-22: /advisor new is the PC's; read on a Kestrel thread too (a folder listing)
    }

    /// <summary>
    /// The dispatch's guard for a line from the page (later on 2026-10-14): everything <see cref="WebUiSession.Send"/> checked, read again (the
    /// settings may have changed while it waited), and what only the screen knows — a model set by id or a reasoning level whose connect would
    /// look for a server (no URL, the scan on: its pickers are the PC's), an embedded model that would be installed first, or a voice model
    /// <c>/tts on</c> or <c>/stt on</c> would download first (2026-10-19). The refusal's sentence, or null to run it.
    /// </summary>
    private string? WebDispatchRefusal(SlashCommand command, string args, string text)
    {
        var verdict = WebCommands.Check(command, args, text, WebCommandSettingsNow());
        if (!verdict.Allowed)
        {
            return verdict.Reason;
        }

        // A session resume from the page (2026-11-16, #40): checked again where it runs, the Kestrel check being a moment old.
        if (command == SlashCommand.Session && WebSessionRefusal(args) is { } sessionRefusal)
        {
            return sessionRefusal;
        }

        if (command is SlashCommand.Model or SlashCommand.Reasoning)
        {
            // The connect's own test (2026-10-17, the user's question: a saved hosted API switched off, an embedded server switched off or an
            // unchosen Docker URL scanned too, opening the PC's pickers; only a blank URL with the scan on was caught until then).
            var effective = _effective();
            if (ConnectWouldPick(effective))
            {
                return WebUiText.WouldScan;
            }

            // The model the connect would load: the one named by /model, the saved one for /reasoning (2026-10-17: its reconnect installs a
            // missing model as /model's does).
            string id = command == SlashCommand.Model ? args.Trim() : effective.LlmModel ?? "";
            if (id.Length > 0 && EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(effective.LlmUrl)
                && _session.Embedded is { } embedded && EmbeddedLlm.EmbeddedModelCatalog.Find(id, embedded.Catalog) is { } named
                && !embedded.State(named).IsInstalled)
            {
                return WebUiText.WouldInstall;
            }
        }

        // /tts on and /stt on (2026-10-19, the review): a first use downloads its models (Whisper, Silero, Vosk, Kokoro: hundreds of MB), as
        // an embedded model's install does, so the page may turn on only what is already here.
        if (command is SlashCommand.Tts or SlashCommand.Voice && string.Equals(args.Trim(), "on", StringComparison.OrdinalIgnoreCase))
        {
            var effective = _effective();
            if (command == SlashCommand.Tts ? _speech.WouldDownload(effective) : _voice.WouldDownload(effective))
            {
                return WebUiText.WouldDownload(WebCommands.Word(text));
            }
        }

        return null;
    }

    /// <summary>
    /// A question a command asks, on the PC's pane and — when the command came from the page — the page at once (later on 2026-10-14): the first
    /// answer wins. From the PC it is the pane alone, as ever. From the page, with a watcher running (a turn the command started) and this not
    /// its own phase, the watcher runs the pane (<see cref="AskBothAsync"/>); otherwise — the idle line, where no watcher reads the keys, or
    /// inside a phase — the pane runs here under a token the page's answer cancels. Either side claims before it counts, since a pane answers
    /// on its cancel (<see cref="WebAskHandle.TryClaim"/>). Without menus the page alone asks. <paramref name="noticeAnswer"/> false keeps the
    /// "answered from the Web UI" line out (a list card's close).
    /// </summary>
    /// <remarks>
    /// <paramref name="bothSides"/> (2026-10-18, the Ralph loop's checkpoint and its baseline question: a loop runs unattended, so the page may be
    /// where the user is) asks the page too whoever started the command, while the Web UI is on; with no pane here and no Web UI, never asked.
    /// </remarks>
    private async Task<AskOutcome<T>> RaceAsync<T>(WebAskSpec spec, Func<CancellationToken, Task<T>> pane, Func<WebAnswerRequest, T> fromWeb, string failure, CancellationToken cancellationToken, bool noticeAnswer = true, bool bothSides = false)
    {
        using var asking = Llm.ToolSpan.Current?.Asking();   // the wait comes off the running tool's time (2026-11-02, the review)
        if (!FromWebNow && !(bothSides && _effective().WebUi))
        {
            return new AskOutcome<T>(await pane(cancellationToken).ConfigureAwait(false), AskSource.Pc, NeverAsked: false);
        }

        if (_keys.Watching && !KeySource.InPhase)
        {
            return await AskBothAsync(spec, pane, fromWeb, failure, cancellationToken, noticeAnswer).ConfigureAwait(false);
        }

        var handle = _webUi.Asks.Open(spec);
        try
        {
            if (!_menu.CanShowMenus())
            {
                // No pane to put it on: the page alone.
                var only = await handle.Answered.WaitAsync(cancellationToken).ConfigureAwait(false);
                return Answered(only);
            }

            using var paneCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            T? paneResult = default;
            bool paneAnswered = false;

            async Task RunPaneAsync()
            {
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
                    // Closed under it: by the page's answer or the app's end.
                }
            }

            var running = RunPaneAsync();
            var first = await Task.WhenAny(running, handle.Answered).ConfigureAwait(false);
            if (first == running)
            {
                await running.ConfigureAwait(false);
                // The pane's own answer, or a close with none that the PC claims; a failed claim is the page's answer landing in between
                // (2026-10-19, the review: it was told OK and dropped), counted below.
                if (paneAnswered || handle.TryClaim(AskSource.Pc))
                {
                    return new AskOutcome<T>(paneResult, paneAnswered ? AskSource.Pc : null, NeverAsked: false);
                }
            }

            // The page answered: the pane closes (its own answer dropped) before anything else reads the keys.
            var answer = await handle.Answered.ConfigureAwait(false);
            VoiceSession.SafeCancel(paneCts);
            await running.ConfigureAwait(false);
            return Answered(answer);
        }
        finally
        {
            _webUi.Asks.Close(handle);
        }

        AskOutcome<T> Answered(WebAnswerRequest answer)
        {
            string said = handle.Describe(answer);
            DiagnosticLog.Info(WebUiCategory, WebUiText.AnsweredLogLine(spec.Title, said, handle.Remote));
            if (noticeAnswer)
            {
                _transcript.Notice(WebUiText.AnsweredNotice(said));
            }

            return new AskOutcome<T>(fromWeb(answer), AskSource.Web, NeverAsked: false);
        }
    }

    /// <summary>
    /// A pick on the PC's pane and the page's card at once (later on 2026-10-14: bare <c>/model</c>, <c>/reasoning</c>, <c>/rewind</c> from the page):
    /// <paramref name="options"/> as the card's rows (ids made up, <c>i0</c>, <c>i1</c>…), the one whose value is <paramref name="current"/> marked;
    /// <paramref name="pane"/> the PC's own picker, which returns a value. The value chosen on either, or null (cancel, ESC).
    /// </summary>
    private async Task<string?> PickBothAsync(string title, IReadOnlyList<PickOption> options, string? current, Func<CancellationToken, Task<string?>> pane, CancellationToken cancellationToken)
    {
        var items = options.Select((option, i) => new WebPickItem("i" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), option.Label, option.Note)).ToList();
        int at = current is null ? -1 : options.ToList().FindIndex(o => o.Value == current);
        var spec = new WebAskSpec("pick", title, [new WebChoice("cancel", WebUiText.CancelChoice)], Items: items, Current: at >= 0 ? items[at].Id : null);
        var outcome = await RaceAsync(spec, pane, answer => items.FindIndex(i => i.Id == answer.Choice) is var n and >= 0 ? options[n].Value : null,
            "The pick pane failed: ", cancellationToken).ConfigureAwait(false);
        return outcome.Value;
    }

    /// <summary>
    /// <c>/model</c> alone from the page (later on 2026-10-14): the server's models listed under the spinner (the page sees its working line), then the
    /// card there and the picker here, the one chosen saved and connected. Without menus here, the page alone.
    /// </summary>
    private async Task PickModelFromWebAsync(CancellationToken cancellationToken)
    {
        var listed = await _transcript.WithSpinnerAsync(SettingsMenu.ListingModelsLabel, () => _session.ListModelsAsync(cancellationToken)).ConfigureAwait(false);
        if (listed is not { } models)
        {
            _transcript.Error(SettingsMenu.NoUrlError);
            return;
        }

        string current = _session.ShownModelId ?? _settings.Current.LlmModel;   // the unloaded model too (2026-11-16, the review's #19)
        var (ids, cursor) = SettingsMenu.ModelChoices(models, current);
        if (ids.Count == 0)
        {
            _transcript.Error(SettingsMenu.NoModelsError(models));
            return;
        }

        // A hosted provider's price and window as each row's note (2026-12-11), "the model in use" after it.
        var notes = SettingsMenu.ModelNotes(models, _session.Endpoint?.BaseUrl);
        var options = ids.Select(id => new PickOption(id, id, WebModelNote(notes?.Invoke(id), id == current))).ToList();
        string? chosen = await PickBothAsync(SettingsMenu.ModelTitle, options, current, token => _menu.ChooseModelFromListAsync(ids, cursor, token, notes: notes, openRouter: SettingsMenu.OpenRouterFacts(models, _session.Endpoint?.BaseUrl)), cancellationToken).ConfigureAwait(false);
        if (_menu.SaveModelChoice(chosen))
        {
            await ConnectLlmAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>A model row's note on the page's card: the hosted line, then <see cref="SettingsMenu.ModelInUseNote"/> on the model in use; null for neither.</summary>
    internal static string? WebModelNote(string? hosted, bool inUse) =>
        (hosted, inUse) switch
        {
            ({ Length: > 0 } line, true) => line + " · " + SettingsMenu.ModelInUseNote,
            ({ Length: > 0 } line, false) => line,
            (_, true) => SettingsMenu.ModelInUseNote,
            _ => null,
        };

    /// <summary>
    /// The page's form of a list (later on 2026-10-14): the lines in monospace, one close; a list past <see cref="WebUiText.MaxInfoChars"/> keeps its
    /// last part, under <see cref="WebUiText.InfoCutNote"/>.
    /// </summary>
    internal static WebAskSpec InfoSpec(string label, IReadOnlyList<string> lines)
    {
        var kept = new List<string>();
        int chars = 0;
        for (int i = lines.Count - 1; i >= 0; i--)
        {
            chars += lines[i].Length + 1;
            if (chars > WebUiText.MaxInfoChars)
            {
                kept.Add(WebUiText.InfoCutNote);
                break;
            }

            kept.Add(lines[i]);
        }

        kept.Reverse();
        return new WebAskSpec("info", label, [new WebChoice("close", WebUiText.CloseChoice)], Lines: kept);
    }

    /// <summary>
    /// The page's form of a yes/no: the PC's own No and Yes. A question's lines after its first are its body (2026-10-20, the pane's caption's
    /// twin: a service's or task's program line under its title).
    /// </summary>
    internal static WebAskSpec ConfirmSpec(string question)
    {
        ArgumentNullException.ThrowIfNull(question);
        int newline = question.IndexOf('\n', StringComparison.Ordinal);
        return newline > 0
            ? new("confirm", question[..newline], [new WebChoice("no", SettingsMenu.ConfirmRows[0]), new WebChoice("yes", SettingsMenu.ConfirmRows[1])], Body: question[(newline + 1)..])
            : new("confirm", question, [new WebChoice("no", SettingsMenu.ConfirmRows[0]), new WebChoice("yes", SettingsMenu.ConfirmRows[1])]);
    }

    /// <summary>
    /// A command's yes/no from the page (later on 2026-10-14): raced on the PC's pane and the page (<see cref="RaceAsync"/>); no answer is a no.
    /// The hook <c>/ha</c> and <c>/docker</c> take for a change from the page, which they make unasked from the PC.
    /// </summary>
    private async Task<bool?> ConfirmFromWebAsync(string question, CancellationToken cancellationToken)
    {
        var outcome = await RaceAsync<bool>(ConfirmSpec(question), token => _menu.ConfirmAsync(question, token), a => a.Choice == "yes",
            "The yes/no pane failed: ", cancellationToken).ConfigureAwait(false);
        return outcome.Value;
    }

    /// <summary>The confirm hook a command run from the page takes (null from the PC: it acts unasked there).</summary>
    private Func<string, CancellationToken, Task<bool?>>? WebConfirmHook => FromWebNow ? ConfirmFromWebAsync : null;

    /// <summary>
    /// A text for the draft line (later on 2026-10-14): from the PC, <paramref name="pc"/> as ever (the row's draft); from the page, the page's
    /// draft — a <c>draft</c> event it puts ahead of what it has, with an undo, held until a page takes it. <c>/rewind</c>'s alone since
    /// 2026-10-16, when <c>/prompts &lt;n&gt;</c> came to send its prompt.
    /// </summary>
    private void ToDraft(string text, Action pc)
    {
        if (FromWebNow)
        {
            _webUi.Draft(text);
            return;
        }

        pc();
    }

    /// <summary>
    /// Leaves <paramref name="line"/> for the idle line; always taken. Under a running <c>/botchat</c> a <c>/code audit</c> that would start passes
    /// is refused here instead (2026-10-18, the user's pick: a held audit would start an unattended chain of passes long after it was typed):
    /// every held line passes through this one place, the botchat drain's own interjections included. A line sent as text, and a multi-line
    /// or pasted draft (no <c>CommandText</c>), stays a message as everywhere else.
    /// </summary>
    private bool Pend(SubmittedLine line)
    {
        if (PendRefusal(line) is { } refused)
        {
            Post(() => _transcript.Error(refused));
            return true;
        }

        lock (_pendingGate)
        {
            _pendingLines.Enqueue(line);
            _pended++;
        }

        Interlocked.Increment(ref _pendingVersion);   // the Queue panel's tag (2026-11-16)

        return true;
    }

    /// <summary>
    /// Why <see cref="Pend"/> would refuse <paramref name="line"/> now, or null (out of it on 2026-11-16, the review's #113, so the Queue panel's
    /// Send now checks before it takes the line off the queue): under a running <c>/botchat</c>, a <c>/code audit</c> that would start passes,
    /// and a Ralph loop (later on 2026-10-18), each held would start an unattended chain of passes long after it was typed. Any thread.
    /// </summary>
    private string? PendRefusal(SubmittedLine line)
    {
        if (!_botChatRunning || line.AsText || line.CommandText is not { } text)
        {
            return null;
        }

        return ParseLine(text) switch
        {
            (SlashCommand.CodeAudit, var args) when AuditCommand.StartsPasses(args) => AuditText.BotChatError,
            (SlashCommand.ProjectInit, _) => ProjectInit.ProjectInitText.BotChatError,   // 2026-11-23
            (SlashCommand.Plan, var planArgs) when ParsePlanArgs(planArgs, planning: true) is PlanCommand.Ralph or PlanCommand.ApproveRalph => Plans.RalphText.UnderBotChatError,
            _ => null,
        };
    }

    /// <summary>
    /// The PC's lines sent now during a reply, waiting in the screen's queue (2026-11-16, the review's #114): the Queue panel lists them at the PC,
    /// first, with no ✕ (they left the <c>/queue</c> pane, which can't take them back either). With <i>Queue mode</i> off the lines there are
    /// type-ahead, not queued: none listed or counted. Any thread.
    /// </summary>
    private List<WebQueuePcLine> PendedPcLines() => QueueModeNow() == Queueing.Disabled
        ? []
        : [.. _pendingLines.Where(l => !l.FromWeb).Select(l => new WebQueuePcLine(0, l.Label, l.Images.Count, Removable: false))];

    /// <summary>How many lines <see cref="Pend"/> ever held (2026-10-20, a review): with <see cref="MessageQueue.Added"/>, what tells a Ralph loop a line was typed during it.</summary>
    private long _pended;

    /// <summary><see cref="_pended"/> read under its lock.</summary>
    private long PendedCount
    {
        get
        {
            lock (_pendingGate)
            {
                return _pended;
            }
        }
    }

    /// <summary>Leaves a line a queue send took off the queue for the idle line, marked <see cref="SubmittedLine.FromQueue"/> so a queue clear finds it.</summary>
    private void PendFromQueue(SubmittedLine line) => Pend(line with { FromQueue = true });

    /// <summary>
    /// How many lines a queue send left for the idle line wait there now (<see cref="SubmittedLine.FromQueue"/>), for the empty <c>/queue</c> pane's
    /// clear all (2026-12-14, review #1 of the series over 906496a9^..ce6dae73: with the queue empty the button was gone and the line went anyway).
    /// </summary>
    private int SentQueueLines()
    {
        lock (_pendingGate)
        {
            return _pendingLines.Count(line => line.FromQueue);
        }
    }

    /// <summary>
    /// The lines a queue send left for the idle line and not yet sent (<see cref="SubmittedLine.FromQueue"/>), dropped; their count (2026-12-14,
    /// the user's ask: a clear drops what was sent under a reply too, as it was still the queue's). Every other pended line stays, in order.
    /// A page's goes back to its draft (2026-12-26), as <see cref="DropPendingWebLines"/>' do, the newest first; none with a null <paramref name="giveBack"/>.
    /// </summary>
    private int DropSentQueueLines(bool? giveBack = true)
    {
        int dropped = 0;
        List<SubmittedLine> fromPages = [];
        lock (_pendingGate)
        {
            int count = _pendingLines.Count;
            for (int i = 0; i < count && _pendingLines.TryDequeue(out var line); i++)
            {
                if (line.FromQueue)
                {
                    if (line.WebKey != 0 && !_claimedWebKeys.TryAdd(line.WebKey, false))
                    {
                        continue;   // the Queue panel took it back already
                    }

                    dropped++;
                    fromPages.Add(line);
                }
                else
                {
                    _pendingLines.Enqueue(line);
                }
            }
        }

        if (dropped > 0)
        {
            Interlocked.Increment(ref _pendingVersion);
            DiagnosticLog.Debug(MessageQueue.Category, MessageQueue.DroppedSentLogLine(dropped));
        }

        if (giveBack is { } attachments)
        {
            foreach (var line in Enumerable.Reverse(fromPages))
            {
                GiveBackWebLine(line, attachments);
            }
        }

        return dropped;
    }

    /// <summary>
    /// A page's message that left the queue unsent, back to the page's draft (2026-12-26, <see cref="MessageQueue.GivenUp"/>); a PC line, and a
    /// button's line, which was never a draft, are left. Any thread.
    /// </summary>
    private void GiveBackWebLine(SubmittedLine line, bool giveBack)
    {
        if (line.FromWeb && !line.Chord)
        {
            _webUi.Dropped(line.Draft, giveBack ? line.WebAttachments : null, line.WebEpoch);
        }
    }

    /// <summary>The pages' messages in the PC's queue (<c>Queue mode</c> manual, 2026-12-26), as the page lists them waiting. Any thread.</summary>
    private IEnumerable<string> QueuedWebLabels() => _queue.Snapshot().Where(m => m.Line.FromWeb).Select(m => m.Label);

    /// <summary>How many messages of the pages wait in the PC's queue and their uploads' bytes, for the session's caps (2026-12-26). Any thread.</summary>
    private (int Count, long Bytes) QueuedWebLoad()
    {
        var lines = _queue.Snapshot().Where(m => m.Line.FromWeb).ToList();
        return (lines.Count, lines.Sum(m => m.Line.WebAttachments?.Sum(a => a.Bytes.LongLength) ?? 0));
    }

    /// <summary>
    /// The page's lines held for the idle line, handed back to the page's draft (a conversation cleared, a profile switch); their count. Without
    /// <paramref name="giveBack"/> (a profile switch, 2026-11-16, #39) nothing of theirs goes to the new profile (the session's epoch); null: nothing goes
    /// back. The newest first (2026-12-26, the last-10 review's #7). Without <paramref name="sent"/> (a cancel's <c>empty</c>, 2026-12-15, review #5 of the series over 3135cec9^..cf93067a) a page's line a queue send
    /// took off the queue (<see cref="SubmittedLine.FromQueue"/>) stays and goes, as the PC's does: the user already sent it with ➤ send; a button's
    /// line stays too (2026-12-28).
    /// </summary>
    private int DropPendingWebLines(bool? giveBack = true, bool sent = true)
    {
        List<SubmittedLine> dropped = [];
        lock (_pendingGate)
        {
            int count = _pendingLines.Count;
            for (int i = 0; i < count && _pendingLines.TryDequeue(out var line); i++)
            {
                if (line.FromWeb && (sent || !(line.FromQueue || line.Chord)))
                {
                    // Claimed as taken (2026-11-16, #42): one the Queue panel took back already is not handed back twice.
                    if (line.WebKey == 0 || _claimedWebKeys.TryAdd(line.WebKey, false))
                    {
                        dropped.Add(line);
                    }
                }
                else
                {
                    _pendingLines.Enqueue(line);
                }
            }
        }

        if (dropped.Count > 0)
        {
            Interlocked.Increment(ref _pendingVersion);
        }

        if (giveBack is { } attachments)
        {
            foreach (var line in Enumerable.Reverse(dropped))
            {
                GiveBackWebLine(line, attachments);   // a 👥's line was never the page's draft (2026-11-14)
            }
        }

        return dropped.Count;
    }

    /// <summary>
    /// The Web UI dropdown's lists, built here on the screen's task (later on 2026-10-14; the idle line's top, while a page is connected): every list
    /// read now and kept as it is, the argument lists' sources over that copy — the last Home Assistant and Docker reads, the printers last listed,
    /// the shopping list's lines and stores — and the working directory's paths only while <i>File tools</i> is on. Leaves out what the page may
    /// not run anyway (themes, servers, the screen's targets, processes, any drive's folders). Since 2026-10-27
    /// (the user's call: the page's <c>/vault &lt;path&gt;</c> already lists a folder's contents, so the names reveal nothing new) the vault's
    /// folders too, its root read here once and nothing while <i>Obsidian tools</i> is off; the saved prompts and links read here once (the
    /// links' <c>unsave &lt;n&gt;</c> alone, since a number opens a window on the PC); the stopwatches. Since 2026-11-25 the recent commits for
    /// <c>/code audit commit </c> (the page may run <c>/code audit</c>), read here once, eagerly, so libgit2 is never reached from a Kestrel thread,
    /// and only while <i>File tools</i> is on, as the paths are; since 2026-12-23 the local branches beside them, and the installed embedded models,
    /// the stored sessions and the saved bench runs, which <c>/model &lt;id&gt;</c>, <c>/sessions #12</c> and <c>/bench forget</c> take on the page
    /// (the completion review's #34-#36). Nothing here refreshes, probes or writes.
    /// </summary>
    private WebCompletionSnapshot WebCompletionsNow()
    {
        var effective = _effective();
        var settings = WebCommandSettingsNow();
        bool files = effective.FileTools;
        var wd = _files;
        var empty = new Files.MentionResult(Files.FileOutcome.Ok, [], false);
        IReadOnlyList<CompletionItem> commands = settings.Commands ? CommandChoices() : [];
        IReadOnlyList<CompletionItem> helpCommands = settings.Commands ? CommandChoices(help: true) : [];
        var skills = HashChoices();
        var tools = DollarChoices();
        var connections = PercentChoices();
        var workflows = StarChoices();
        var shares = CaretChoices();
        var profiles = Settings.Profiles.List(_settings.StorageDirectory);
        var board = _timers.Snapshot();   // one read for the timers and the stopwatches (2026-10-27, the review)
        var timers = board.Select(timer => timer.Name).ToList();
        var stopwatches = board.Where(timer => timer.Stopwatch).Select(timer => timer.Name).ToList();
        string? vaultRoot = VaultRoot(effective, out _);
        var promptStore = SavedPromptsNow();
        var promptList = CompletionRead(promptStore.FilePath, promptStore.List);
        var linkStore = BrowserLinksNow();
        var linkList = CompletionRead(linkStore.FilePath, linkStore.List);
        var workflowList = WorkflowChoices();
        var plans = PlanChoices();
        var audits = AuditChoices();
        IReadOnlyList<CompletionItem> commits = files ? AuditCommitChoices() : [];
        IReadOnlyList<CompletionItem> branches = files ? AuditBranchChoices() : [];   // 2026-12-23 (#29): read here, eagerly, as the commits are
        // What /model <id>, /sessions #12 and /bench forget take on the page (2026-12-23, the completion review's #34-#36), read here once.
        var models = EmbeddedModelChoices();
        var sessionList = SessionChoices();
        var benchRuns = BenchCompletionRuns();
        var ha = _ha.Last;
        var docker = _docker.Last;
        var printers = _printerNames.Last;
        var advisors = AdvisorChoices();
        var store = _shopping?.Store;
        IReadOnlyList<string> stores = store is { Available: true } ? [.. store.Stores().Select(s => s.Name)] : [];
        IReadOnlyList<string> items = store is { Available: true } ? [.. store.Items().Select(i => i.Name).Distinct(StringComparer.OrdinalIgnoreCase)] : [];
        var arguments = new ArgumentSources(
            () => profiles,
            _settings.ProfileName,
            timers,
            prefix => files ? [.. wd.Complete(prefix).Paths.Where(path => path.EndsWith('/'))] : [],
            prefix => files ? wd.Complete(prefix, full => Files.WorkingDirectory.IsTextFile(full) || Files.PdfFile.IsPdfPath(full) || Files.OfficeFile.IsReadAloudPath(full)) : empty,
            prefix => files ? wd.Complete(prefix, full => Files.ImageFile.IsImagePath(full) || Files.PdfFile.IsPdfPath(full)) : empty,
            VaultFolders: prefix => VaultFolderChoices(vaultRoot, prefix),
            Workflows: () => workflowList,
            Planning: _plan.Active,
            Plans: () => plans,
            Home: argText => HomeAssistant.HaCommand.Complete(ha, argText, pcOnly: false),
            AnyFiles: prefix => files ? wd.Complete(prefix) : empty,
            Print: argText => Printing.PrintCommand.Complete(argText, printers),
            Docker: argText => Docker.DockerCommand.Complete(docker, argText),
            Advisors: () => advisors,
            Shopping: argText => Shopping.ShoppingCommand.Complete(argText, stores, items),
            EventLog: EventLogChoices,
            Net: NetChoices,
            Services: ServiceChoices,
            Tasks: TaskChoices,
            Ad: AdChoices,
            Monitor: argText => MonitorChoices(argText).Where(c => Monitors.MonitorText.PageRuns(c.Text)).ToList(),   // 2026-11-30: only what the page runs
            Shell: ShellPageChoices,   // 2026-12-03 (the review's #63): only the reports the page runs
            ComfyTry: false,   // 2026-12-13: the page refuses /comfy doctor --try (a picture made on the PC)
            Audits: () => audits,
            AuditCommits: () => commits,
            AuditBranches: () => branches,
            Models: () => models,
            Sessions: () => sessionList,
            BenchRuns: () => benchRuns,
            AuditExisting: files ? word => ExistingAuditPath(word) : null,
            PlanState: PlanCompletionNow(web: true),   // 2026-10-20: only the /plan verbs that run, and no edit (the page refuses it)
            Stopwatches: stopwatches,
            Prompts: argText => PromptsCommand.Complete(argText, () => promptList),
            BrowserLinks: argText => BrowserCommand.Complete(argText, () => linkList, unsaveOnly: true),
            Favorites: argText => Favorites.FavoritesCommand.Complete(argText, () => FavoritesSnapshotNow().Categories.Select(c => c.Name).ToList(), Favorites.FavoritesCommand.PageWords),   // review #81
            Reasoning: _menu.MainReasoningChoices(),   // 2026-12-25: the model's own levels
            HelpCommands: () => helpCommands,
            Commands: () => commands);   // /timer … -- /<command> (2026-11-29): only the page's own words
        var sources = new CompletionSources(
            () => commands,
            (command, argText) => ArgumentPaths(command, argText, arguments) is { } paths
                ? new ArgumentList([], paths.Paths, paths.Truncated)
                : new ArgumentList(ArgumentItems(command, argText, arguments)),
            () => skills,
            () => tools,
            () => connections,
            () => workflows,
            () => shares,
            query => files && effective.FileAtMention ? wd.Complete(query) : empty);   // Mentions › @ files too since 2026-12-28
        var lists = new CompletionLists(true, true, files, true, true, true, true, true);
        bool remains = Files.MentionFolderMode.Resolve(effective) == Files.MentionFolderAction.Remain;
        return new WebCompletionSnapshot(sources, lists, _input.PathArgument, remains, settings, effective.WebUiConnectionDetails);
    }

    /// <summary>The dropdown's lists built again for the pages connected now (the idle line's top); nothing with none.</summary>
    private void RefreshWebCompletions()
    {
        if (_webUi.Events.Count == 0)
        {
            return;
        }

        try
        {
            _webUi.Completions = WebCompletionsNow();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            DiagnosticLog.Debug(WebUiCategory, "Web UI: the completion lists could not be built: " + e.Message);
        }
    }

    /// <summary>
    /// The page's lines held for the idle line, as the page lists them waiting, with their keys (2026-11-16, #42), leaving out any the Queue panel
    /// took back (still in the queue until the idle line skips it). A line with no key (a saved prompt the page sent) lists with none.
    /// </summary>
    private IReadOnlyList<WebQueueLine> HeldWebLines() =>
        [.. _pendingLines.Where(l => l.FromWeb && !(_claimedWebKeys.TryGetValue(l.WebKey, out bool removed) && removed))
            .Select(l => new WebQueueLine(l.WebKey, l.Draft, l.Chord, l.WebAttachments?.Count ?? 0))];   // its pictures counted (2026-11-16, the review's #4)
}

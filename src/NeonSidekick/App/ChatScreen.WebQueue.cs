using System.Collections.Concurrent;
using System.Net;
using NeonSidekick.Diagnostics;
using NeonSidekick.Settings;
using NeonSidekick.UI;
using NeonSidekick.WebUi;

namespace NeonSidekick.App;

// ── The Queue panel (⏳ in the draft's bar since 2026-12-27; a sheet's tab until then) (2026-11-16, plan lucid-roaming-lantern #42, the user's ask) ──────────────────────────────────────────
// The page sees the PC's queue and its own waiting lines, takes one back, sends the front one now and sets the two queue modes. Every
// handler runs on a Kestrel thread: nothing here prints. Notices go through _webUi.Notice (printed by the screen on its own task), the
// PC's hint row through _webUi.FlashPc, and the idle read is woken with WebNudge.

internal sealed partial class ChatScreen
{
    /// <summary>
    /// The keys of the page's lines pended at the screen (<see cref="_pendingLines"/>) that someone owns now: true, taken back from the Queue
    /// tab; false, taken by the idle line or dropped. The first <c>TryAdd</c> wins, so a removal racing the idle line's take hands nothing back
    /// twice and sends nothing taken back. Never cleared: keys are never reused, and an entry is a few bytes a pended page line.
    /// </summary>
    private readonly ConcurrentDictionary<long, bool> _claimedWebKeys = new();

    /// <summary>Bumped whenever a line enters or leaves <see cref="_pendingLines"/>: the third part of the page's queue tag.</summary>
    private long _pendingVersion;

    /// <summary>
    /// The next line left for the idle line, on the screen's task: a page line someone took back meanwhile is skipped; one taken here is
    /// claimed first, so a removal holding an older view finds it gone.
    /// </summary>
    private SubmittedLine? TakePendingLine()
    {
        while (_pendingLines.TryDequeue(out var line))
        {
            Interlocked.Increment(ref _pendingVersion);
            if (line.WebKey == 0 || _claimedWebKeys.TryAdd(line.WebKey, false))
            {
                return line;
            }
        }

        return null;
    }

    /// <summary>Tests: a line pended as a command under a botchat is.</summary>
    internal void PendForTests(SubmittedLine line) => Pend(line);

    /// <summary>Tests: the idle line's take from the pended lines.</summary>
    internal SubmittedLine? TakePendingLineForTests() => TakePendingLine();

    /// <summary>Tests: a <c>/botchat</c> running, or not, for <see cref="PendRefusal"/>.</summary>
    internal void BotChatRunningForTests(bool running) => _botChatRunning = running;

    /// <summary>Tests: <paramref name="line"/> joins the queue under its label, as a line typed under a reply does (a page's too).</summary>
    internal void EnqueueForTests(SubmittedLine line) => _queue.Enqueue(new QueuedMessage(line.Label, line));

    /// <summary>The queued message at <paramref name="at"/> moved by <paramref name="delta"/> places, as the <c>/queue</c> pane moves it (tests).</summary>
    internal void MoveQueuedForTests(int at, int delta) => _queue.Move(_queue.Snapshot()[at].Id, delta);

    /// <summary>
    /// The page's queue tag: the PC's queue, the session's lines and the screen's pended ones, each by its version, and what the view's buttons
    /// follow (the saved modes, the mode in force — manual reads as automatic while menus are off, 2026-11-16, the review's #115 — a reply
    /// running), so an open tab re-reads when anything it shows moved.
    /// </summary>
    private string WebQueueTagNow()
    {
        var saved = _settings.Current;
        return string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"{_queue.Version}.{_webUi.Version}.{Interlocked.Read(ref _pendingVersion)}.{saved.QueueMode}.{saved.QueueCancelMode}.{(int)QueueModeNow()}.{(_turnRunning ? 1 : 0)}");
    }

    /// <summary>The Queue panel's view (any thread, reads only): the modes as saved, as the PC pane's buttons show them.</summary>
    private WebQueueView WebQueueNow()
    {
        var saved = _settings.Current;
        // The pages' messages Queue mode manual put there among them (2026-12-26), in the order Send now takes them.
        var pc = _queue.Snapshot().Select(m => new WebQueuePcLine(m.Id, m.Label, m.Line.Images.Count, FromPage: m.Line.FromWeb)).ToList();
        return new WebQueueView(
            [.. PendedPcLines(), .. pc],
            _webUi.WaitingLines,
            QueueMode.Name(SavedQueueMode(saved)),
            QueueCancelMode.Name(SavedQueueCancel(saved)),
            QueueHoldShown,
            SendOffered(underReply: _turnRunning) && pc.Count > 0,
            QueueMode.Names,
            QueueCancelMode.Names);
    }

    /// <summary>
    /// Whether the page says a cancel holds something back and offers <i>Resume</i>: never for the queue under <c>Queue mode</c> manual
    /// (2026-12-26), where a line waits for its send and Resume would send nothing.
    /// </summary>
    private bool QueueHoldShown => _queue.Held && (QueueModeNow() != Queueing.Manual || _webUi.CancelHeldCount > 0);

    /// <summary>
    /// A ✕ on the Queue panel: a PC line by its id (a page's in the PC's queue goes back to the draft, <see cref="GiveBackWebLine"/>), looked for in the queue now as the pane's Enter does; a page's line by its key,
    /// from the session's lists or the screen's pended ones, back to the page's draft. Conflict when it is no longer there.
    /// </summary>
    private WebReply WebRemoveQueued(WebQueueRemoveRequest request, IPAddress? remote)
    {
        if (request.Key is not { } key)
        {
            if (request.Id is not { } id || !_queue.Remove(id, out var removed))
            {
                return new WebReply(WebOutcome.Conflict, WebUiText.LineGone);
            }

            string label = removed.Label;
            DiagnosticLog.Info(WebUiCategory, WebUiText.QueueRemovedLogLine(label, remote));
            _webUi.Notice(QueueMenu.RemovedNotice(label));
            _webUi.FlashPc(WebUiText.QueueRemovedFlash(label));
            _webUi.PublishState();
            return WebReply.Ok;
        }

        // Moved into the PC's queue since the page drew it (Queue mode manual, 2026-12-26): still waiting, so found there by its key.
        if (key > 0 && _queue.Snapshot().FirstOrDefault(m => m.Line.WebKey == key) is { } moved)
        {
            return WebRemoveQueued(new WebQueueRemoveRequest(moved.Id), remote);
        }

        string? text = null;
        long? epoch = null;
        IReadOnlyList<WebHeldAttachment>? attachments = null;
        if (_webUi.TryRemoveLine(key, out var waiting))
        {
            text = waiting.Text;
            attachments = waiting.Attachments;
            epoch = waiting.Epoch;
        }
        else if (key > 0 && _pendingLines.FirstOrDefault(l => l.FromWeb && !l.Chord && l.WebKey == key) is { } pended
            && _claimedWebKeys.TryAdd(key, true))
        {
            // Left in the screen's queue, claimed as removed: the idle line skips it, and the tab no longer lists it.
            Interlocked.Increment(ref _pendingVersion);
            text = pended.Draft;
            attachments = pended.WebAttachments;
            epoch = pended.WebEpoch;
        }

        if (text is null)
        {
            return new WebReply(WebOutcome.Conflict, WebUiText.LineGone);
        }

        _webUi.TakenBack(text, attachments, epoch);   // its chips back to its own page (2026-11-16, #39), whichever page took it back
        DiagnosticLog.Info(WebUiCategory, WebUiText.PageLineRemovedLogLine(remote));
        _webUi.FlashPc(WebUiText.PageLineRemovedFlash);
        _webUi.PublishState();
        return WebReply.Ok;
    }

    /// <summary>
    /// The Queue panel's ➤ Send now, as the pane's ➤ and <c>/queue send</c>: the front PC line left for the idle line, which is woken. Under a
    /// reply the line waits and goes first, an OK with the PC's words; with nothing queued, or a queue that sends itself, a Conflict.
    /// </summary>
    private WebReply WebSendQueued(IPAddress? remote)
    {
        bool underReply = _turnRunning;
        if (_queue.Count == 0)
        {
            return new WebReply(WebOutcome.Conflict, QueueMenu.EmptyNotice);
        }

        if (!SendOffered(underReply))
        {
            return new WebReply(WebOutcome.Conflict, QueueSendsItselfNotice);
        }

        // A front line Pend would refuse stays queued, its reason the answer (2026-11-16, the review's #113): taken off first, it was refused and
        // lost. The queue has no peek; if the screen took the front meanwhile, the line taken below goes through Pend as before.
        if (_queue.Snapshot() is [var front, ..] && PendRefusal(front.Line) is { } refused)
        {
            return new WebReply(WebOutcome.Conflict, refused);
        }

        if (!_queue.TryDequeue(out var next))
        {
            return new WebReply(WebOutcome.Conflict, QueueMenu.EmptyNotice);   // the loop took the last meanwhile
        }

        PendFromQueue(next.Line);
        DiagnosticLog.Info(WebUiCategory, WebUiText.QueueSentLogLine(next.Label, remote));
        _webUi.FlashPc(WebUiText.QueueSentFlash(next.Label));
        _webUi.PublishState();
        WebNudge();
        return underReply ? new WebReply(WebOutcome.Ok, QueueSendWaitsNotice) : WebReply.Ok;
    }

    /// <summary>The Queue panel's <i>Queue mode</i>: saved as the settings row saves it, its notice printed by the screen; in force from the next line.</summary>
    private WebReply WebSetQueueMode(Queueing mode, IPAddress? remote)
    {
        string name = QueueMode.Name(mode);
        return WebSaveQueueSetting(SettingsField.QueueMode, name, string.Equals(_settings.Current.QueueMode, name, StringComparison.Ordinal),
            d => d.QueueMode = name, remote);
    }

    /// <summary>The Queue panel's <i>Queue cancel mode</i>: read at the next cancel.</summary>
    private WebReply WebSetQueueCancelMode(QueueCancel mode, IPAddress? remote)
    {
        string name = QueueCancelMode.Name(mode);
        return WebSaveQueueSetting(SettingsField.QueueCancelMode, name, string.Equals(_settings.Current.QueueCancelMode, name, StringComparison.Ordinal),
            d => d.QueueCancelMode = name, remote);
    }

    /// <summary>The one save under both: a no-op when it already is; else the save (locked), the notice for the screen, the hint row, the audit line.</summary>
    private WebReply WebSaveQueueSetting(SettingsField field, string word, bool unchanged, Action<AppSettingsData> mutate, IPAddress? remote)
    {
        if (unchanged)
        {
            return WebReply.Ok;
        }

        _settings.Update(mutate);
        string setting = SettingsMenu.QualifiedName(field);
        _webUi.Notice(SettingsMenu.SavedNotice(field, _settings.Current, _settings.ProfileDirectory));
        DiagnosticLog.Info(WebUiCategory, WebUiText.QueueModeLogLine(setting, word, remote));
        _webUi.FlashPc(WebUiText.QueueModeFlash(setting, word));
        _webUi.PublishState();
        return WebReply.Ok;
    }
}

using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using NeonSidekick.App;
using NeonSidekick.Diagnostics;
using NeonSidekick.Shopping;
using NeonSidekick.UI;

namespace NeonSidekick.WebUi;

/// <summary>
/// A message the page sent, waiting for the idle line: its text and the page's id for it; where it came from, and whether a line that reads as a
/// command goes as a message (later on 2026-10-14). <see cref="Page"/> and <see cref="Speak"/> (2026-11-13, the webui-voice plan): the sending page and its
/// 🔊 as the line carried it, for the turn's voice (the page's latest 🔊 wins when it has one). <see cref="Chord"/> (2026-11-14): the app's own line for a
/// page's button (the status row's 👥), run as the PC's chord runs its line — no › row, never in the history, never handed back to a draft.
/// <see cref="Key"/> (2026-11-16, plan lucid-roaming-lantern #42): the session's own serial for it, from 1, never reused — what the Queue panel's ✕
/// names (the page's <see cref="Id"/> is its retry id, and optional). <see cref="Attachments"/> (2026-11-16, #39): the page's uploads it took, moved
/// out of the held list so a line waiting behind a reply never expires them. <see cref="Spoken"/> (2026-12-26): said into the page's 🎤.
/// <see cref="Epoch"/> (later that day, the last-10 review's #16): the session's as it was queued (<see cref="WebUiSession.AttachEpoch"/>).
/// </summary>
public sealed record WebLine(string Text, string? Id, IPAddress? Remote = null, bool AsText = false, string? Page = null, bool Speak = false, bool Chord = false, long Key = 0, string? Profile = null,
    IReadOnlyList<WebHeldAttachment>? Attachments = null, bool Spoken = false, long Epoch = 0);

/// <summary>
/// The app's side of the Web UI (2026-10-14), one per screen and outliving the server's restarts: the transcript as the pages see it
/// (<see cref="Feed"/>), the open asks (<see cref="Asks"/>), the pages' event fan-out (<see cref="Events"/>), the phone's messages waiting
/// for the idle line (<see cref="TryTakeLine"/>), the notices waiting for the screen (<see cref="TakeNotices"/>), and the state sampled
/// once a second while a page is connected. The host (<see cref="WebUiHost"/>) calls it on Kestrel threads; it never writes to the
/// transcript and never waits on the screen — a message or a notice is queued and <see cref="Nudge"/> wakes the idle line, which takes
/// them on its own task. The screen supplies what only it knows through the hooks given at construction.
/// </summary>
public sealed partial class WebUiSession : IWebUiBackend, IDisposable
{
    /// <summary>The most bytes one message may hold (UTF-8), under the request's own 64 KB cap.</summary>
    public const int MaxMessageBytes = 48 * 1024;

    /// <summary>The most messages waiting at once.</summary>
    public const int MaxWaiting = 20;

    /// <summary>How many recent message ids are remembered, so a phone's retry is not sent twice.</summary>
    public const int RememberedIds = 50;

    /// <summary>How often the state is sampled while a page is connected.</summary>
    public static readonly TimeSpan StateInterval = TimeSpan.FromSeconds(1);

    private const string Category = "WebUi";

    private readonly Func<WebState> _state;
    private readonly Func<IPAddress?, WebReply> _stop;
    private readonly Func<ShoppingList?> _shopping;
    private readonly Action _shoppingChanged;
    // The page's lines waiting (2026-11-16, #42: lists under one lock, so the Queue panel's ✕ takes one from the middle; two queues until then).
    private readonly List<WebLine> _lines = [];

    /// <summary>
    /// The lines that waited behind a reply canceled under <i>Queue cancel mode</i> <c>hold</c> (2026-10-17, the user's question): set apart by
    /// <see cref="HoldForCancel"/>, taken only once the screen's hold lifts (<see cref="CancelHoldNow"/>), while a line sent after the cancel
    /// goes at once — the page's next message, as the PC's typed one.
    /// </summary>
    private readonly List<WebLine> _cancelHeld = [];

    /// <summary>The lock over <see cref="_lines"/>, <see cref="_cancelHeld"/>, the key serial and <see cref="Version"/>.</summary>
    private readonly object _linesGate = new();
    private long _lineKey;
    private long _version;
    private readonly ConcurrentQueue<(string Text, bool Error)> _notices = new();
    private readonly ConcurrentQueue<string> _flashes = new();
    private int _flashing;
    private readonly LinkedList<string> _ids = new();
    private readonly object _idGate = new();
    private readonly ITimer _sampler;
    private readonly TimeProvider _time;
    private readonly WebThrottle _status;
    private readonly WebThrottle _strip;
    private readonly WebThrottle _point;

    // The state's, the status row's and the strip's reads and sends one at a time each (2026-10-19, the review): the sampler, a nudge and a trailing send ran
    // together, and an older read published after a newer one's key was taken stayed on the pages until the next change.
    private readonly object _statePublish = new();
    private readonly object _statusPublish = new();
    private readonly object _stripPublish = new();
    private string _lastStrip = "";
    private long _lastPoint;
    private string _lastState = "";
    private string _lastStatus = "";

    /// <summary>The fastest the status row is sent while its label changes (2026-10-15): a download's percent can change many times a second.</summary>
    public static readonly TimeSpan StatusThrottle = TimeSpan.FromMilliseconds(200);

    /// <param name="state">The state as the page's header shows it, read on a timer thread (reads only).</param>
    /// <param name="stop">The page's Stop: the screen ends what it may (its reply, not a model's load).</param>
    /// <param name="shopping">The screen's shopping list (it follows the profile), or null for none.</param>
    /// <param name="shoppingChanged">Tells the home bar's 🛒 a line changed (thread-safe).</param>
    /// <param name="time">The sampler's clock.</param>
    public WebUiSession(Func<WebState> state, Func<IPAddress?, WebReply> stop, Func<ShoppingList?> shopping, Action shoppingChanged, TimeProvider? time = null)
    {
        _state = state ?? throw new ArgumentNullException(nameof(state));
        _stop = stop ?? throw new ArgumentNullException(nameof(stop));
        _shopping = shopping ?? throw new ArgumentNullException(nameof(shopping));
        _shoppingChanged = shoppingChanged ?? throw new ArgumentNullException(nameof(shoppingChanged));
        Feed.Changed += OnFeedChanged;
        Asks.Changed += PublishAsks;
        _time = time ?? TimeProvider.System;
        _sampler = _time.CreateTimer(_ => SampleState(), null, StateInterval, StateInterval);
        _status = new WebThrottle(_time, StatusThrottle, PublishStatus, e => DiagnosticLog.Debug(Category, "Web UI: the status could not be read: " + e.Message));
        _strip = new WebThrottle(_time, StatusThrottle, PublishStrip, e => DiagnosticLog.Debug(Category, "Web UI: the picture strip could not be read: " + e.Message));
        _point = new WebThrottle(_time, StatusThrottle, PublishPoint, e => DiagnosticLog.Debug(Category, "Web UI: the PC's picture could not be sent: " + e.Message));
    }

    /// <summary>The transcript as the pages see it.</summary>
    public TranscriptFeed Feed { get; } = new();

    /// <summary>The asks open on the pages.</summary>
    public WebAskBroker Asks { get; } = new();

    public WebEventHub Events { get; } = new();

    private static readonly string s_pictureRun = Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));

    public string PictureRun => s_pictureRun;

    private WebCompletionSnapshot? _completions;
    private readonly SemaphoreSlim _completing = new(1);
    private int _completionFailed;

    /// <summary>The dropdown's lists as the screen last built them (later on 2026-10-14), on its own task; null answers nothing.</summary>
    public WebCompletionSnapshot? Completions
    {
        get => Volatile.Read(ref _completions);
        set => Volatile.Write(ref _completions, value);
    }

    public WebCompletion Complete(WebCompleteRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!_completing.Wait(0))
        {
            return WebCompletion.Empty(request.Seq, truncated: true);   // one at a time: the page asks again as it types
        }

        try
        {
            return Completions?.Complete(request.Text ?? "", request.Cursor, request.Seq) ?? WebCompletion.Empty(request.Seq);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // A list that failed is quiet (once a run in the log), and asked again next time.
            if (Interlocked.Exchange(ref _completionFailed, 1) == 0)
            {
                DiagnosticLog.Debug(Category, "Web UI: a completion list could not be read: " + e.Message);
            }

            return WebCompletion.Empty(request.Seq);
        }
        finally
        {
            _completing.Release();
        }
    }

    /// <summary>The settings a command from the page is checked against, read at each send (later on 2026-10-14); null refuses every command.</summary>
    public Func<WebCommandSettings>? CommandSettings { get; set; }

    /// <summary>
    /// The page's lines the screen holds for the idle line (a command sent under a botchat), listed as waiting on the page; with their keys since
    /// 2026-11-16 (#42), so the Queue panel's ✕ reaches them.
    /// </summary>
    public Func<IReadOnlyList<WebQueueLine>>? HeldForPc { get; set; }

    /// <summary>The pages' messages waiting in the PC's own queue (<i>Queue mode</i> manual, 2026-12-26) and their uploads' bytes: both caps count them.</summary>
    public Func<(int Count, long Bytes)>? QueuedAtPc { get; set; }

    /// <summary>Whether a line, with uploads or not, would join the PC's queue (<c>Queue mode</c> manual) rather than go at once; null: counted as if it did.</summary>
    public Func<WebLine, bool, bool>? JoinsPcQueue { get; set; }

    /// <summary>The screen's picture by id (under its own lock), asked only for an id the feed holds; null for none.</summary>
    public Func<int, WebPictureSource?>? PictureSource { get; set; }

    /// <summary>
    /// Picture <paramref name="id"/> while the transcript or the strip holds it (later on 2026-10-15: a strip picture whose transcript entry was
    /// trimmed or replayed away still loads in the drawer).
    /// </summary>
    public WebPictureSource? Picture(int id) => Feed.Holds(id) || (StripHolds?.Invoke(id) ?? false) ? PictureSource?.Invoke(id) : null;

    // ── The picture strip (later on 2026-10-15) ─────────────────────────────

    /// <summary>The strip's key now, cheap and with no file read (the setting, the strip's version, whether it is empty); null: no strip at all.</summary>
    public Func<string>? StripKey { get; set; }

    /// <summary>The strip as the page's drawer shows it, or null while <i>ComfyUI › Picture strip</i> is off or it is empty.</summary>
    public Func<WebStrip?>? StripView { get; set; }

    /// <summary>Whether the strip holds picture <paramref name="id"/> (thread-safe).</summary>
    public Func<int, bool>? StripHolds { get; set; }

    /// <summary>The PC's highlight and viewer moved to a strip picture, handed off the request's thread; false when the strip doesn't hold it or is off.</summary>
    public Func<int, bool>? StripSelect { get; set; }

    /// <summary>The screen's delete of a picture it holds (later on 2026-10-15): its own path for the id; null: no deletes.</summary>
    public Func<int, IPAddress?, WebReply>? PictureDelete { get; set; }

    public WebReply DeletePicture(WebPictureDelete request, IPAddress? remote)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (PictureDelete is not { } delete || !(Feed.Holds(request.Id) || (StripHolds?.Invoke(request.Id) ?? false)))
        {
            return new WebReply(WebOutcome.NotFound, WebUiText.PictureNotHere);
        }

        return delete(request.Id, remote);
    }

    public WebReply SelectStripPicture(WebStripSelect request, IPAddress? remote)
    {
        ArgumentNullException.ThrowIfNull(request);
        return StripSelect?.Invoke(request.Id) == true ? WebReply.Ok : new WebReply(WebOutcome.NotFound, WebUiText.NoSuchPicture);
    }

    /// <summary>
    /// The strip changed (its <c>Changed</c>, on the thread that changed it) or the session's tick: the strip now, or, inside <see cref="StatusThrottle"/>
    /// of the last send, once more when the window ends. Deduped on its key, so the tick costs nothing while nothing changed. Never blocks.
    /// </summary>
    public void StripNudge()
    {
        if (Events.Count == 0 || StripKey is null)
        {
            return;
        }

        _strip.Nudge();
    }

    // ── The PC's point (later on 2026-10-15) ────────────────────────────────

    /// <summary>The picture the PC's own hand moved to last, or null before any (thread-safe, reads only).</summary>
    public Func<WebPoint?>? PointNow { get; set; }

    /// <summary>
    /// The PC pointed at a picture (its strip, its viewer's keys, its thumbnail browser, the viewer opened on one; any thread): the point to every
    /// page, at most one per <see cref="StatusThrottle"/> with a trailing send, so a held arrow key's last picture lands. Never blocks.
    /// </summary>
    public void PointNudge()
    {
        if (Events.Count == 0 || PointNow is null)
        {
            return;
        }

        _point.Nudge();
    }

    /// <summary>The point now, to every page, when it is newer than the one sent last.</summary>
    public void PublishPoint()
    {
        if (PointNow?.Invoke() is not { } point)
        {
            return;
        }

        long last = Interlocked.Read(ref _lastPoint);
        if (point.Seq <= last || Interlocked.CompareExchange(ref _lastPoint, point.Seq, last) != last)
        {
            return;
        }

        Events.Publish(new WebEvent("point", new Lazy<string>(JsonSerializer.Serialize(point, WebUiJsonContext.Default.WebPoint))));
    }

    /// <summary>The strip now, to every page, when its key differs from what they have; the pictures built only then.</summary>
    public void PublishStrip()
    {
        if (Events.Count == 0 || StripKey is null)
        {
            return;
        }

        lock (_stripPublish)
        {
            string key = StripKey();
            if (key == _lastStrip)
            {
                return;
            }

            var strip = StripView?.Invoke();
            Events.Publish(new WebEvent("strip", new Lazy<string>(JsonSerializer.Serialize(strip, WebUiJsonContext.Default.WebStrip))));
            _lastStrip = key;   // after the send: a view that threw is read again at the next tick
        }
    }

    /// <summary>A picture as an entry carries it: its three addresses under this run's tag. Pure but for the tag.</summary>
    public WebPicture Describe(int id, string name, int width, int height, bool tooLarge, string? key = null, bool deletable = false, bool markable = false)
    {
        string root = "/api/picture/" + s_pictureRun + "/" + id.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/";
        return new WebPicture(id, name, root + "thumb", root + "mid", root + "full", width, height, tooLarge, key, deletable, markable);
    }

    /// <summary>
    /// The page's status row now and its key (2026-10-15, the screen's <c>WebStatusNow</c>, reads only): the key leaves out the running clocks,
    /// so a tick alone sends nothing. Null sends no row.
    /// </summary>
    public Func<(WebStatus Status, string Key)>? StatusNow { get; set; }

    /// <summary>
    /// The full <c>/usage</c> figures for the page's card (2026-10-15, reads only; the card's meter and tiles since 2026-10-16); null gives an
    /// empty card.
    /// </summary>
    public Func<WebUsageCard>? UsageNow { get; set; }

    public WebUsageCard Usage() => UsageNow?.Invoke() ?? new WebUsageCard(App.UsageText.Label, null, [], App.UsageText.NothingCounted);

    /// <summary>The profile's saved prompts in their order (later on 2026-10-15, reads only; whole since 2026-10-16, for their ids); null lists none.</summary>
    public Func<IReadOnlyList<NeonSidekick.Prompts.SavedPrompt>>? PromptsNow { get; set; }

    public WebPrompts Prompts()
    {
        IReadOnlyList<NeonSidekick.Prompts.SavedPrompt> prompts;
        try
        {
            prompts = PromptsNow?.Invoke() ?? [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            DiagnosticLog.Debug(Category, "Web UI: the prompts could not be read: " + e.Message);
            prompts = [];
        }

        return new WebPrompts([.. prompts.Select((p, i) => new WebPrompt(i + 1, p.Text, p.Id))]);
    }

    /// <summary>The screen's save of the page's draft as a prompt (2026-10-16); null: no saves.</summary>
    public Func<string, IPAddress?, WebReply>? PromptSave { get; set; }

    /// <summary>The screen's delete of a saved prompt by its id (2026-10-16); null: no deletes.</summary>
    public Func<string, IPAddress?, WebReply>? PromptDelete { get; set; }

    public WebReply SavePrompt(WebTextBody request, IPAddress? remote)
    {
        ArgumentNullException.ThrowIfNull(request);
        return PromptSave is { } save ? save(request.Text ?? "", remote) : new WebReply(WebOutcome.NotFound);
    }

    public WebReply DeletePrompt(WebPromptDelete request, IPAddress? remote)
    {
        ArgumentNullException.ThrowIfNull(request);
        return PromptDelete is { } delete && !string.IsNullOrEmpty(request.Id) ? delete(request.Id, remote) : new WebReply(WebOutcome.NotFound, WebUiText.PromptGone);
    }

    /// <summary>The profile's memories as the sheet's 💾 tab shows them (2026-10-16, reads only); null lists none.</summary>
    public Func<WebMemories>? MemoriesNow { get; set; }

    public WebMemories Memories()
    {
        try
        {
            return MemoriesNow?.Invoke() ?? new WebMemories([], false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            DiagnosticLog.Debug(Category, "Web UI: the memories could not be read: " + e.Message);
            return new WebMemories([], false);
        }
    }

    /// <summary>The screen's save of the page's draft as a memory (2026-10-16, <c>/memory remember</c>'s); null: no saves.</summary>
    public Func<string, IPAddress?, WebReply>? MemorySave { get; set; }

    /// <summary>The screen's delete of a memory by its text (2026-10-16); null: no deletes.</summary>
    public Func<string, IPAddress?, WebReply>? MemoryDelete { get; set; }

    public WebReply SaveMemory(WebTextBody request, IPAddress? remote)
    {
        ArgumentNullException.ThrowIfNull(request);
        return MemorySave is { } save ? save(request.Text ?? "", remote) : new WebReply(WebOutcome.NotFound);
    }

    public WebReply DeleteMemory(WebTextBody request, IPAddress? remote)
    {
        ArgumentNullException.ThrowIfNull(request);
        return MemoryDelete is { } delete && !string.IsNullOrEmpty(request.Text) ? delete(request.Text, remote) : new WebReply(WebOutcome.NotFound, WebUiText.MemoryGone);
    }

    /// <summary>The screen's edit of a memory, its old text then its new (2026-10-18); null: no edits.</summary>
    public Func<string, string, IPAddress?, WebReply>? MemoryEdit { get; set; }

    /// <summary>The screen's off/on of a memory by its text, true for off (2026-10-18); null: none.</summary>
    public Func<string, bool, IPAddress?, WebReply>? MemoryToggle { get; set; }

    public WebReply EditMemory(WebMemoryEdit request, IPAddress? remote)
    {
        ArgumentNullException.ThrowIfNull(request);
        return MemoryEdit is { } edit && !string.IsNullOrEmpty(request.Old) ? edit(request.Old, request.Text ?? "", remote) : new WebReply(WebOutcome.NotFound, WebUiText.MemoryGone);
    }

    public WebReply ToggleMemory(WebMemoryToggle request, IPAddress? remote)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Off is not { } off)
        {
            return new WebReply(WebOutcome.Refused, WebUiText.MemoryToggleUnsaid);
        }

        return MemoryToggle is { } toggle && !string.IsNullOrEmpty(request.Text) ? toggle(request.Text, off, remote) : new WebReply(WebOutcome.NotFound, WebUiText.MemoryGone);
    }

    /// <summary>The message history as the page gets it (2026-10-16, reads only, thread-safe): oldest first, no drafts set aside, no paste tokens.</summary>
    public Func<IReadOnlyList<string>>? HistoryNow { get; set; }

    public WebHistory History() => new(HistoryNow?.Invoke() ?? []);

    /// <summary>The screen's wipe of the message history (2026-10-16, the 🕘 tab's clear all); null: none.</summary>
    public Func<IPAddress?, WebReply>? HistoryClear { get; set; }

    public WebReply ClearHistory(IPAddress? remote) => HistoryClear is { } clear ? clear(remote) : new WebReply(WebOutcome.NotFound);

    /// <summary>The screen's cancel of the running reflection (2026-10-17, the status row's 🧠); null: none.</summary>
    public Func<IPAddress?, WebReply>? LearnCancel { get; set; }

    /// <summary>
    /// <c>/loop end</c> and <c>/loop kill</c> at once (2026-12-18): a queued line would wait for the loop's end, and its count alone ends an audit.
    /// On the request's thread. The screen fills it; null queues the line as any command.
    /// </summary>
    public Action<LoopWord>? LoopWordNow { get; set; }

    public WebReply CancelLearning(IPAddress? remote) => LearnCancel is { } cancel ? cancel(remote) : new WebReply(WebOutcome.NotFound);

    /// <summary>The screen's ESC step in a botchat (2026-11-12, the status row's ⏭️); null: none.</summary>
    public Func<IPAddress?, WebReply>? BotSkip { get; set; }

    public WebReply SkipBot(IPAddress? remote) => BotSkip is { } skip ? skip(remote) : new WebReply(WebOutcome.NotFound);

    /// <summary>The screen's resume of the last botchat (2026-11-14, the status row's 👥); null: none.</summary>
    public Func<WebBotResume, IPAddress?, WebReply>? BotResume { get; set; }

    public WebReply ResumeBot(WebBotResume request, IPAddress? remote)
    {
        ArgumentNullException.ThrowIfNull(request);
        return BotResume is { } resume ? resume(request, remote) : new WebReply(WebOutcome.NotFound);
    }

    /// <summary>The screen's <c>/model</c> or <c>/reasoning</c> picker (2026-12-27, the header's model and level); null: none.</summary>
    public Func<WebPickerRequest, IPAddress?, WebReply>? PickerOpen { get; set; }

    public WebReply OpenPicker(WebPickerRequest request, IPAddress? remote)
    {
        ArgumentNullException.ThrowIfNull(request);
        return PickerOpen is { } open ? open(request, remote) : new WebReply(WebOutcome.NotFound);
    }

    /// <summary>The screen's release of its queue held after a cancel (2026-10-17, the banner's Resume); null: none.</summary>
    public Func<IPAddress?, WebReply>? QueueResume { get; set; }

    public WebReply ResumeQueue(IPAddress? remote) => QueueResume is { } resume ? resume(remote) : new WebReply(WebOutcome.NotFound);

    /// <summary>
    /// A line the page sent, told as <see cref="Send"/> accepts it (2026-10-16: queued, or bare <c>/prompts</c> opening the sheet): the screen
    /// remembers it in the message history, as Enter does a typed line — at once, not when the line runs, so a line sent under a reply is
    /// already there for the page's next ↑. Called on the request's thread; never for a refusal, an empty or too long line, a full queue or a
    /// retry already taken.
    /// </summary>
    public Action<string>? Accepted { get; set; }

    public WebEntry? Entry(long seq) => Feed.EntryOf(seq, (Func<string, string, string>)WebUiMarkdown.ToHtml);

    /// <summary>Whether the pages wear the profile's theme (2026-10-15, <i>WebUI › Theme</i>, read per request); null: they do.</summary>
    public Func<bool>? ProfileTheme { get; set; }

    public string ThemeCss() => WebTheme.Css(UI.Theme.Current, ProfileTheme?.Invoke() ?? true, UI.Theme.RuleGradientOn);

    public string Manifest() => WebTheme.Manifest(UI.Theme.Current, ProfileTheme?.Invoke() ?? true);

    /// <summary>The Home tab's side (2026-10-15, the screen's); null in a build without one.</summary>
    public IWebHome? Home { get; set; }

    /// <summary>The screen's chores on the session's 1-second tick whether or not a page streams (2026-10-15: the Home tab's lease running out).</summary>
    public Action? Tick { get; set; }

    /// <summary>The Video tab's player (2026-10-16, the screen's), or null with none.</summary>
    public IWebVideo? Video { get; set; }

    // ── The Video tab's saved list (later on 2026-10-16): the screen's hooks, the prompts sheet's shape; a null hook is a 404 ──────────

    /// <summary>The saved list now (the screen's, on a Kestrel thread); null: none.</summary>
    public Func<WebSavedVideos?>? SavedVideosNow { get; set; }

    /// <summary>The screen's play of a saved video on the tapping page.</summary>
    public Func<WebSavedPlay, IPAddress?, WebReply>? SavedPlay { get; set; }

    /// <summary>The screen's remove of a saved video.</summary>
    public Func<WebSavedId, IPAddress?, WebReply>? SavedRemove { get; set; }

    /// <summary>The screen's clear of the saved videos.</summary>
    public Func<IPAddress?, WebReply>? SavedClear { get; set; }

    /// <summary>The screen's move of a saved video.</summary>
    public Func<WebSavedMove, IPAddress?, WebReply>? SavedMove { get; set; }

    /// <summary>The screen's mark of a saved video (2027-01-01).</summary>
    public Func<WebSavedMark, IPAddress?, WebReply>? SavedMark { get; set; }

    /// <summary>The screen's save of the playing video.</summary>
    public Func<IPAddress?, WebReply>? SavedSave { get; set; }

    /// <summary>The screen's save of the playing playlist (2026-11-08).</summary>
    public Func<IPAddress?, WebReply>? SavedSaveList { get; set; }

    public WebSavedVideos? SavedVideos()
    {
        try
        {
            return SavedVideosNow?.Invoke();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            DiagnosticLog.Debug(Category, "Web UI: the saved videos could not be read: " + e.Message);
            return null;
        }
    }

    public WebReply PlaySaved(WebSavedPlay request, IPAddress? remote) => Saved(() => SavedPlay?.Invoke(request, remote));

    public WebReply RemoveSaved(WebSavedId request, IPAddress? remote) => Saved(() => SavedRemove?.Invoke(request, remote));

    public WebReply ClearSaved(IPAddress? remote) => Saved(() => SavedClear?.Invoke(remote));

    public WebReply MoveSaved(WebSavedMove request, IPAddress? remote) => Saved(() => SavedMove?.Invoke(request, remote));

    public WebReply MarkSaved(WebSavedMark request, IPAddress? remote) => Saved(() => SavedMark?.Invoke(request, remote));

    public WebReply SaveCurrent(IPAddress? remote) => Saved(() => SavedSave?.Invoke(remote));

    public WebReply SaveCurrentList(IPAddress? remote) => Saved(() => SavedSaveList?.Invoke(remote));

    // ── A bot check's card (2026-10-17): the screen's hooks; a null hook is a 404 ──

    /// <summary>The screen's picture of the Browser window for a live bot check card.</summary>
    public Func<string, int, CancellationToken, Task<(WebOutcome Outcome, WebBotCheckFrame? Frame)>>? BotCheckFrame { get; set; }

    /// <summary>The screen's send of a card's input into the Browser window.</summary>
    public Func<WebBotCheckInput, IPAddress?, CancellationToken, Task<WebReply>>? BotCheckInput { get; set; }

    public Task<(WebOutcome Outcome, WebBotCheckFrame? Frame)> BotCheckFrameAsync(string askId, int width, CancellationToken cancellationToken) =>
        BotCheckFrame?.Invoke(askId, width, cancellationToken) ?? Task.FromResult<(WebOutcome, WebBotCheckFrame?)>((WebOutcome.NotFound, null));

    public Task<WebReply> BotCheckInputAsync(WebBotCheckInput input, IPAddress? remote, CancellationToken cancellationToken) =>
        BotCheckInput?.Invoke(input, remote, cancellationToken) ?? Task.FromResult(new WebReply(WebOutcome.NotFound));

    // A saved list's change: the hook's reply, a 404 with no hook, the list's file failing a refusal with its reason.
    private static WebReply Saved(Func<WebReply?> change)
    {
        try
        {
            return change() ?? new WebReply(WebOutcome.NotFound);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Debug(Category, "Web UI: the saved videos could not be changed: " + e.Message);
            return new WebReply(WebOutcome.Refused, YouTube.YouTubeText.SaveFailed);
        }
    }

    /// <summary>
    /// What the Chat badge reads (2026-10-15): the state's busy and waiting, the asks open, the theme, the files' tag, and the tabs on; the
    /// Video tab and the banner's words while a video waits for it (2026-10-16), copied from the screen's state. Every pulse marks the read
    /// (<see cref="WatchNudge"/>): <c>/api/pulse</c> and Home's read both build theirs here, a 304 included.
    /// </summary>
    public WebPulse Pulse()
    {
        Interlocked.Exchange(ref _pulseRead, _time.GetTimestamp());
        var state = _state();
        return new WebPulse(state.Busy, Asks.OpenAsks().Count, state.WaitingAtPc, state.Theme, WebUiAssets.Current, state.ChatTab, state.HomeTab, state.ShoppingTab, state.YouTubeTab, state.Watch, state.ClosePane);
    }

    /// <summary>When a pulse was last built (a timestamp of the session's clock; <see cref="long.MinValue"/> for never: a clock may start at 0), read without a lock.</summary>
    private long _pulseRead = long.MinValue;

    /// <summary>How recent a pulse or Home read counts as a page that will see a nudge soon (2026-10-16).</summary>
    public static readonly TimeSpan PulseFresh = TimeSpan.FromSeconds(5);

    /// <summary>
    /// A video waits for a Video tab (2026-10-16): the state goes out now with its <c>watch</c> words, and a <c>watch</c> event on the Chat
    /// stream, so an open Chat page jumps at once (Home and Shopping at their next poll). True when a page will see it soon: a Chat stream is
    /// connected, or a pulse or Home read came within <see cref="PulseFresh"/>.
    /// </summary>
    public bool WatchNudge()
    {
        PublishState();
        string words = WebUiText.WatchBanner;
        Events.Publish(new WebEvent("watch", () => JsonSerializer.Serialize(new WebTextBack(words), WebUiJsonContext.Default.WebTextBack)));
        long read = Interlocked.Read(ref _pulseRead);
        return Events.Count > 0 || (read != long.MinValue && _time.GetElapsedTime(read) < PulseFresh);
    }

    /// <summary>Which tabs are on, read per request (later on 2026-10-15, the screen's settings); null: every one.</summary>
    public Func<WebTabs>? TabsNow { get; set; }

    public WebTabs Tabs() => TabsNow?.Invoke() ?? WebTabs.All;

    /// <summary>Wakes the screen's idle line: a message or a notice is waiting (the screen's <c>SignalAlert</c>, and its act signal under a botchat).</summary>
    public Action? Nudge { get; set; }

    /// <summary>
    /// Whether the screen's queue is held after a cancel (2026-10-17, its <c>MessageQueue.Held</c>, read each time): while true the lines set
    /// apart by <see cref="HoldForCancel"/> wait; null never holds.
    /// </summary>
    public Func<bool>? CancelHoldNow { get; set; }

    private bool CancelHolding => CancelHoldNow?.Invoke() == true;

    /// <summary>The lines waiting now set apart under the screen's hold (lines that waited behind a canceled reply).</summary>
    public int CancelHeldCount
    {
        get
        {
            lock (_linesGate)
            {
                return _cancelHeld.Count;
            }
        }
    }

    /// <summary>Bumped by every change to the page's own lines (2026-11-16, #42): an add, a take, a removal, a hold, a drop. The Queue panel's tag reads it.</summary>
    public long Version
    {
        get
        {
            lock (_linesGate)
            {
                return _version;
            }
        }
    }

    /// <summary>
    /// The screen's hold applied (2026-10-17, <c>ApplyQueueCancelMode</c>'s <c>hold</c>): the lines waiting now are set apart until it lifts;
    /// a line sent after this is the page's next message and goes at once. With <paramref name="which"/> only the lines it names (2026-12-26, the
    /// last-10 review's #1: under <i>Queue mode</i> manual the rest join the PC's queue, where a send lets them go). Never a button's line
    /// (<see cref="QueueChord"/>): it isn't a message, and no Resume is owed for it (2026-12-28, the last-10 review's #8).
    /// </summary>
    public void HoldForCancel(Func<WebLine, bool>? which = null)
    {
        bool moved;
        var named = which is null ? null : KeysOf(which);
        lock (_linesGate)
        {
            List<WebLine> held = [.. _lines.Where(l => !l.Chord && (named is null || named.Contains(l.Key)))];
            moved = held.Count > 0;
            _cancelHeld.AddRange(held);
            _lines.RemoveAll(held.Contains);
            _version += moved ? 1 : 0;
        }

        if (moved)
        {
            PublishState();
        }
    }

    /// <summary>The keys of the lines waiting that <paramref name="which"/> names, held or not; it is asked outside the lock, as it reads the screen's settings.</summary>
    public HashSet<long> KeysOf(Func<WebLine, bool> which)
    {
        ArgumentNullException.ThrowIfNull(which);
        List<WebLine> waiting;
        lock (_linesGate)
        {
            waiting = [.. _cancelHeld, .. _lines];
        }

        return [.. waiting.Where(which).Select(l => l.Key)];
    }

    private long _linesAdded;

    /// <summary>
    /// How many messages the pages have sent since the session began (2026-10-20, a review): a loop compares it with its count at its start, so a line
    /// already waiting then never pauses it, as the PC queue's <c>MessageQueue.Added</c> does. The header's pickers aren't counted (2026-12-28).
    /// </summary>
    public long LinesAdded => Interlocked.Read(ref _linesAdded);

    /// <summary>The key of the last line queued here (0 for none yet): what a <c>/botchat</c> notes as it begins (<see cref="TryTakeWordsPast"/>).</summary>
    public long LastLineKey
    {
        get
        {
            lock (_linesGate)
            {
                return _lineKey;
            }
        }
    }

    /// <summary>Whether a message can be taken: a fresh one, or a held one once the hold lifted (a held one alone never wakes the idle line).</summary>
    public bool LinesReady
    {
        get
        {
            bool held;
            lock (_linesGate)
            {
                if (_lines.Count > 0)
                {
                    return true;
                }

                held = _cancelHeld.Count > 0;
            }

            return held && !CancelHolding;   // the hook asked outside the lock: it reads the screen's queue
        }
    }

    /// <summary>Whether a notice waits.</summary>
    public bool NoticesReady => !_notices.IsEmpty;

    /// <summary>The messages waiting now, oldest first (the state's list): the ones held after a cancel, the queue's, then the screen's pended ones.</summary>
    public IReadOnlyList<string> Waiting => [.. WaitingLines.Select(l => l.Text)];

    /// <summary>
    /// The messages waiting now with their keys (2026-11-16, #42, the Queue panel's "From the pages"), oldest first: the ones held after a cancel, the
    /// queue's, then the screen's pended ones (<see cref="HeldForPc"/>).
    /// </summary>
    public IReadOnlyList<WebQueueLine> WaitingLines
    {
        get
        {
            List<WebQueueLine> lines;
            lock (_linesGate)
            {
                lines = [.. _cancelHeld.Concat(_lines).Select(l => new WebQueueLine(l.Key, l.Text, l.Chord, l.Attachments?.Count ?? 0))];   // a picture-only line shows its count (2026-11-16, the review's #4)
            }

            lines.AddRange(HeldForPc?.Invoke() ?? []);   // outside the lock: the screen's own list
            return lines;
        }
    }

    /// <summary>How many messages wait (the Status bar's Queued count, and <see cref="MaxWaiting"/>'s), held ones too: the session's own, not the screen's pended.</summary>
    public int WaitingCount
    {
        get
        {
            lock (_linesGate)
            {
                return _lines.Count + _cancelHeld.Count;
            }
        }
    }

    /// <summary>
    /// The next message a botchat's interjections may take, in <see cref="TryTakeLine"/>'s order (2026-11-16, the review's #24, #23 and #126): they stop
    /// at one with attachments, so it stays here (counted, unsaved, in order) for the idle line, and the lines behind it wait too. One no newer than
    /// <paramref name="mark"/> (<see cref="LastLineKey"/> as the chat began) stays as well, but what was sent after it goes past (2026-12-28, the last-10
    /// review's #68).
    /// </summary>
    public bool TryTakeWordsPast(long mark, out WebLine line)
    {
        bool holding = CancelHolding;   // the screen's queue, read before the lock
        lock (_linesGate)
        {
            foreach (var list in holding ? new[] { _lines } : new[] { _cancelHeld, _lines })
            {
                int at = list.FindIndex(l => l.Attachments is not { Count: > 0 } || l.Key > mark);
                if (at < 0)
                {
                    continue;
                }

                line = list[at];
                if (line.Attachments is { Count: > 0 })
                {
                    break;
                }

                list.RemoveAt(at);
                _version++;
                return true;
            }
        }

        line = null!;
        return false;
    }

    /// <summary>
    /// The next message for the idle line, oldest first: once the screen's hold lifted, the ones held after a cancel first; while it holds, only a
    /// line sent since (2026-10-17). With <paramref name="named"/> (<see cref="KeysOf"/>) the next of those alone, wherever it stands (2026-12-27, the
    /// last-10 review's #28: the lines that join the PC's queue, a command between them left where it is).
    /// </summary>
    public bool TryTakeLine(out WebLine line, IReadOnlySet<long>? named = null)
    {
        bool holding = CancelHolding;   // the screen's queue, read before the lock
        lock (_linesGate)
        {
            if (named is not null)
            {
                foreach (var list in new[] { _cancelHeld, _lines })
                {
                    int at = list.FindIndex(l => named.Contains(l.Key));
                    if (at >= 0)
                    {
                        line = list[at];
                        list.RemoveAt(at);
                        _version++;
                        return true;
                    }
                }

                line = null!;
                return false;
            }

            var from = !holding && _cancelHeld.Count > 0 ? _cancelHeld : _lines;
            if (from.Count == 0)
            {
                line = null!;
                return false;
            }

            line = from[0];
            from.RemoveAt(0);
            _version++;
            return true;
        }
    }

    /// <summary>
    /// The line <paramref name="key"/> taken out of the waiting lists (2026-11-16, #42: the Queue panel's ✕), held or not; false when it is no longer
    /// waiting here (sent, dropped, or pended at the screen). A chord's line stays: it is never the page's to take back.
    /// </summary>
    public bool TryRemoveLine(long key, out WebLine line)
    {
        lock (_linesGate)
        {
            foreach (var list in new[] { _cancelHeld, _lines })
            {
                int at = list.FindIndex(l => l.Key == key && !l.Chord);
                if (at >= 0)
                {
                    line = list[at];
                    list.RemoveAt(at);
                    _version++;
                    return true;
                }
            }
        }

        line = null!;
        return false;
    }

    /// <summary>
    /// Every waiting message dropped and handed back to the pages' drafts (a conversation cleared), the newest first (2026-12-26, the last-10 review's
    /// #7: a page puts each above the last, and they read backwards); their count. Without <paramref name="giveBack"/> (a profile switch, 2026-11-16,
    /// #39) their attachments are let go, and the text goes nowhere either once the epoch moved (<see cref="GiveBack"/>); null: nothing goes back (a
    /// private conversation's end). Without <paramref name="chords"/> (a cancel's <c>empty</c>, 2026-12-28) a button's line stays: it isn't a message.
    /// </summary>
    public int DropLines(bool? giveBack = true, bool chords = true)
    {
        List<WebLine> taken;
        lock (_linesGate)
        {
            taken = [.. _cancelHeld.Concat(_lines).Where(l => chords || !l.Chord)];
            _cancelHeld.RemoveAll(taken.Contains);
            _lines.RemoveAll(taken.Contains);
            _version += taken.Count > 0 ? 1 : 0;
        }

        int dropped = taken.Count;
        if (giveBack is { } attachments)
        {
            foreach (var line in taken.Where(l => !l.Chord).Reverse())
            {
                Dropped(line.Text, attachments ? line.Attachments : null, line.Epoch);   // a 👥's line was never the page's draft (2026-11-14)
            }
        }

        if (dropped > 0)
        {
            PublishState();
        }

        return dropped;
    }

    /// <summary>A message the screen withdrew (stopped before the model answered): back into the page's draft, its attachments held again (2026-11-16, #39).</summary>
    public void Withdrawn(string text, IReadOnlyList<WebHeldAttachment>? attachments = null, long? epoch = null) => GiveBack("withdrawn", text, attachments, epoch);

    /// <summary>A line the screen held for the idle line, dropped with the conversation: back into the page's draft, its attachments held again.</summary>
    public void Dropped(string text, IReadOnlyList<WebHeldAttachment>? attachments = null, long? epoch = null) => GiveBack("dropped", text, attachments, epoch);

    /// <summary>
    /// A sent line's text and uploads back to the pages; with none connected (a phone locked) the text is kept for the next one, as <see cref="Draft"/>'s
    /// is (2026-12-26, the last-10 review's #16: it was published to nobody, and lost). Never one sent under an older <paramref name="epoch"/>: another
    /// profile's, or a private conversation's that has ended, a page connected or not (2026-12-27, the last-10 review's #1: with one connected, the old
    /// profile's messages filled its box, a tap from being sent into the new one).
    /// </summary>
    private void GiveBack(string name, string text, IReadOnlyList<WebHeldAttachment>? attachments, long? epoch)
    {
        if (epoch is { } sent && sent != AttachEpoch)
        {
            return;
        }

        lock (_drafts)
        {
            if (Events.Count == 0)
            {
                if (text.Length > 0)
                {
                    _drafts.Add(text);
                }

                text = "";
            }
        }

        if (text.Length > 0 || attachments is { Count: > 0 })
        {
            HandBack(name, text, attachments);
        }
    }

    private readonly List<string> _drafts = [];

    /// <summary>The texts kept for a page to come let go (a private conversation's end that carries on; <see cref="ForgetAttachments"/> does it too).</summary>
    public void ForgetDrafts()
    {
        lock (_drafts)
        {
            _drafts.Clear();
        }
    }

    /// <summary>
    /// A text for the page's draft (later on 2026-10-14: <c>/rewind</c> from the page, and <c>/prompts &lt;n&gt;</c> until 2026-10-16, which sends now): sent to the pages connected
    /// now, or held until the next one connects, which takes it with its snapshot — delivered once either way.
    /// </summary>
    public void Draft(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        lock (_drafts)
        {
            if (Events.Count == 0)
            {
                _drafts.Add(text);
                return;
            }
        }

        HandBack("draft", text);
    }

    private IReadOnlyList<string>? TakeDrafts()
    {
        lock (_drafts)
        {
            if (_drafts.Count == 0)
            {
                return null;
            }

            var taken = _drafts.ToList();
            _drafts.Clear();
            return taken;
        }
    }

    /// <summary>A notice (or, with <paramref name="error"/>, an error line) for the screen to print on its own task.</summary>
    public void Notice(string text, bool error = false)
    {
        _notices.Enqueue((text, error));
        Nudge?.Invoke();
    }

    /// <summary>
    /// Hands a line to the PC's hint row (2026-10-15: the screen's <c>ScreenPane.Flash</c>). Called on a pool thread, never a request's: the pane
    /// draws under its own lock while it writes to the console, and a stalled console (a mouse selection in the terminal) must not hold a phone.
    /// </summary>
    public Action<string>? FlashOnPc { get; set; }

    /// <summary>
    /// What the page did, shown at the PC for a moment (2026-10-15: a ticked line, a store, a light): queued and handed over by one drain on the
    /// thread pool, the newest of a burst only, so the request answers at once whatever the console does.
    /// </summary>
    public void FlashPc(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (FlashOnPc is null)
        {
            return;
        }

        _flashes.Enqueue(text);
        if (Interlocked.CompareExchange(ref _flashing, 1, 0) == 0)
        {
            ThreadPool.QueueUserWorkItem(_ => DrainFlashes());
        }
    }

    private void DrainFlashes()
    {
        while (true)
        {
            string? newest = null;
            while (_flashes.TryDequeue(out string? text))
            {
                newest = text;
            }

            if (newest is not null)
            {
                try
                {
                    FlashOnPc?.Invoke(newest);
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    DiagnosticLog.Debug(Category, "Web UI: a flash at the PC failed: " + e.Message);
                }
            }

            Volatile.Write(ref _flashing, 0);
            if (_flashes.IsEmpty || Interlocked.CompareExchange(ref _flashing, 1, 0) != 0)
            {
                return;   // nothing came meanwhile, or another drain took it
            }
        }
    }

    /// <summary>The notices waiting, oldest first, taken.</summary>
    public IReadOnlyList<(string Text, bool Error)> TakeNotices()
    {
        var taken = new List<(string Text, bool Error)>();
        while (_notices.TryDequeue(out var notice))
        {
            taken.Add(notice);
        }

        return taken;
    }

    // ── The pages' calls (Kestrel threads) ────────────────────────────────────

    public WebSnapshot Snapshot(string? page = null)
    {
        // The connecting page's own copy: the other pages' last state stays what the sampler compares with. A named page (2026-11-13) also gets
        // its id back (a duplicated tab's fresh one), heard text held for its box and its speaker's clips so far.
        var voice = page is not null && VoiceSnapshot is { } pieces ? pieces(page) : default;
        return new WebSnapshot(Feed.Snapshot((Func<string, string, string>)WebUiMarkdown.ToHtml, defer: true), Asks.OpenAsks().Select(View).ToList(), _state(), WebUiText.Words, TakeDrafts(), StatusNow?.Invoke().Status,
            StripView?.Invoke(), PointNow?.Invoke(), page, voice.Heard, voice.Speaking, voice.Listen,
            page is not null ? ChipsOf(page) : null, NeonSidekick.Files.ImageFile.MaxFileBytes, NeonSidekick.Files.ImageFile.MaxPixels, MaxHeldPerPage,
            FavoriteMarksSafe());
    }

    // The marks for a snapshot (2026-11-29, X2); a store that won't read is none, never a failed snapshot.
    private WebFavoriteMarks? FavoriteMarksSafe()
    {
        try
        {
            return FavoriteMarksNow?.Invoke();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            DiagnosticLog.Debug(Category, "Web UI: the favorites could not be read: " + e.Message);
            return null;
        }
    }

    /// <summary>The Chat tab's voice (2026-11-13, the webui-voice plan), filled by the screen, as <see cref="Video"/> is; null without one.</summary>
    public IWebVoice? Voice { get; set; }

    /// <summary>A page's voice part of its snapshot (2026-11-13): its held heard text, taken, its speaker and its running listen's id (2026-11-14). The screen fills it.</summary>
    public Func<string, (WebHeard? Heard, WebSpeaking? Speaking, string? Listen)>? VoiceSnapshot { get; set; }

    public void SignedIn(WebUiOrigin origin)
    {
        ArgumentNullException.ThrowIfNull(origin);
        DiagnosticLog.Info(Category, WebUiText.SignedInLogLine(origin));
        Notice(WebUiText.SignedInNotice(origin));
    }

    public WebReply Send(WebSendRequest request, IPAddress? remote) => Send(request, remote, spoken: false);

    /// <summary>
    /// <see cref="Send(WebSendRequest, IPAddress?)"/>, <paramref name="spoken"/> for what the page's 🎤 heard (2026-12-26): the app's word, never the
    /// request's. Its listen's <paramref name="canceled"/> is asked as the line is queued, under the lines' lock (2026-12-27, the last-10 review's #4): a
    /// private conversation's end cancels, then empties the queue, and a message between the two went into the next conversation. Refused then, no words.
    /// </summary>
    public WebReply Send(WebSendRequest request, IPAddress? remote, bool spoken, CancellationToken canceled = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        string? page = WebVideoPlayer.IsId(request.Page) ? request.Page : null;
        Voice?.Saw(page, request.Speak);   // the page's latest 🔊, before the line queues (2026-11-13)
        string text = Clean(request.Text ?? "");
        // The page's held uploads that go with it (2026-11-16, #39): ids only, taken below under the lock; a picture alone may be sent.
        var ids = page is not null && request.Attachments is { Count: > 0 } named
            ? named.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).Take(MaxHeldPerPage).ToList()
            : [];
        if (ids.Count > 0 && text.Trim().Length == 0)
        {
            text = "";   // a picture sent with blanks alone goes as a picture alone, no blank message beside it (2026-11-16, the review's #77)
        }

        if (text.Trim().Length == 0 && ids.Count == 0)
        {
            return new WebReply(WebOutcome.Refused, WebUiText.EmptyMessage);
        }

        if (Encoding.UTF8.GetByteCount(text) > MaxMessageBytes)
        {
            return new WebReply(WebOutcome.Refused, WebUiText.TooLong(MaxMessageBytes));
        }

        // A command (later on 2026-10-14): checked here, and again as the screen takes it (the settings may change in between). The settings
        // are read only for a line that may be one (2026-10-31, review P2-7: every message read the catalog).
        LoopWord? loopWord = null;
        var commandSettings = !request.AsText && text.TrimStart().StartsWith('/') ? CommandSettings?.Invoke() ?? default : default;
        if (!request.AsText && WebCommands.Parse(text, commandSettings) is var (command, args) && command != SlashCommand.None)
        {
            if (ids.Count > 0)
            {
                return new WebReply(WebOutcome.Refused, WebUiText.AttachCommand);   // the PC's rule: attachments go with a message (2026-11-16, #39)
            }

            var verdict = WebCommands.Check(command, args, text, commandSettings);
            DiagnosticLog.Info(Category, WebUiText.CommandLogLine(WebCommands.Word(text), remote, verdict.Kind == WebCommandKind.Refused ? "refused" : verdict.Kind.ToString().ToLowerInvariant()));
            if (verdict.Kind == WebCommandKind.Page)
            {
                Accepted?.Invoke(text);
                return new WebReply(WebOutcome.Ok, Open: verdict.Open);   // later on 2026-10-15: the page opens its own sheet, nothing queued for the PC
            }

            if (!verdict.Allowed)
            {
                return new WebReply(WebOutcome.Refused, verdict.Reason, verdict.AsText, verdict.Use);
            }

            loopWord = command == SlashCommand.Loop ? LoopText.WordOf(args) : null;
        }

        if (!Remember(request.Id))
        {
            return WebReply.Ok;   // a retry of a message already taken
        }

        if (loopWord is { } word && LoopWordNow is { } now)
        {
            // After Remember, so a retried post never takes the end back; before the queue's cap and its count (2026-12-18).
            Accepted?.Invoke(text);
            now(word);
            return WebReply.Ok;
        }

        // The PC's queue counts only against a message that will wait there (2026-12-26, the last-10 review's #22): a command or a spoken one goes at once.
        var going = new WebLine(text, request.Id, remote, request.AsText, page, page is not null && request.Speak == true, Spoken: spoken);
        int atPc = JoinsPcQueue?.Invoke(going, ids.Count > 0) == false ? 0 : QueuedAtPc?.Invoke().Count ?? 0;
        if (WaitingCount + atPc >= MaxWaiting)
        {
            Forget(request.Id);
            return new WebReply(WebOutcome.TooMany, WebUiText.QueueFull(MaxWaiting));
        }

        // The take and the enqueue under one lock (2026-11-16, #39): after the retry check, so a retried send never takes them twice, and after the
        // queue's cap, so a full queue leaves them held.
        if (ids.Count > 0)
        {
            ExpireHeld();
        }

        int missing = 0;
        bool added;
        bool late;
        lock (_linesGate)
        {
            late = canceled.IsCancellationRequested;
            var taken = ids.Count > 0 && !late ? TakeHeldLocked(page!, ids, out missing) : [];
            added = !late && (text.Trim().Length > 0 || taken.Count > 0);
            if (added)
            {
                AddLocked(going with { Attachments = taken.Count > 0 ? taken : null });
            }
        }

        if (late)
        {
            Forget(request.Id);
            return new WebReply(WebOutcome.Refused, null);
        }

        if (!added)
        {
            Forget(request.Id);   // a picture alone, let go meanwhile: nothing to send
            PublishChips(page!);
            return new WebReply(WebOutcome.Refused, WebUiText.AttachExpired);
        }

        Interlocked.Increment(ref _linesAdded);
        if (ids.Count > 0)
        {
            PublishChips(page!);
        }

        Accepted?.Invoke(text);
        PublishState();
        Nudge?.Invoke();
        return missing > 0 ? new WebReply(WebOutcome.Ok, WebUiText.AttachExpired) : WebReply.Ok;
    }

    /// <summary>
    /// The app's own line for a page's button, queued as a chord (2026-11-14, the status row's 👥): as <see cref="Send"/> queues a message — the
    /// page's 🔊 seen first, the waiting cap, the idle line woken — but never <see cref="Accepted"/> (the history), and never checked here: the
    /// screen checks it before calling this, and again as it runs it. <paramref name="speaks"/> false: not counted in <see cref="LinesAdded"/>, so no
    /// Ralph loop, audit or gap review stops for it (2026-12-28, the last-10 review's #25: a picker says nothing to the model).
    /// </summary>
    public WebReply QueueChord(string text, IPAddress? remote, string? page, bool? speak, string? profile = null, bool speaks = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        page = WebVideoPlayer.IsId(page) ? page : null;
        Voice?.Saw(page, speak);   // null (a post without it) changes nothing, as Send's does (2026-11-14, the review's #4)
        if (WaitingCount >= MaxWaiting)
        {
            return new WebReply(WebOutcome.TooMany, WebUiText.QueueFull(MaxWaiting));
        }

        lock (_linesGate)
        {
            AddLocked(new WebLine(text, null, remote, false, page, page is not null && speak == true, Chord: true, Profile: profile));
        }

        if (speaks)
        {
            Interlocked.Increment(ref _linesAdded);
        }

        PublishState();
        Nudge?.Invoke();
        return WebReply.Ok;
    }

    /// <summary>
    /// A line queued for the idle line, given its key (2026-11-16, #42), with <c>_linesGate</c> held (#39: a send's take of its uploads and its enqueue
    /// are one step).
    /// </summary>
    private void AddLocked(WebLine line)
    {
        long key = ++_lineKey;
        // Its uploads know it (2026-12-27, the last-10 review's #9): handed back past a cap, the oldest message's go first.
        _lines.Add(line with { Epoch = _heldEpoch, Key = key, Attachments = line.Attachments?.Select(a => a with { Line = key }).ToList() });
        _version++;
    }

    public WebReply Stop(IPAddress? remote) => _stop(remote);

    // ── The Queue panel (⏳ in the draft's bar since 2026-12-27; a sheet's tab until then) (2026-11-16, plan lucid-roaming-lantern #42): the screen's hooks, on Kestrel threads, never printing ──

    /// <summary>The Queue panel's view, built by the screen (its queue, the pages' lines, the modes); null: no queue.</summary>
    public Func<WebQueueView>? QueueNow { get; set; }

    /// <summary>A ✕ on the Queue panel: a page's line by key, or a PC line by index and label.</summary>
    public Func<WebQueueRemoveRequest, IPAddress?, WebReply>? QueueRemove { get; set; }

    /// <summary>The tab's ➤ Send now: the front PC line pended, as the pane's ➤.</summary>
    public Func<IPAddress?, WebReply>? QueueSend { get; set; }

    /// <summary>The tab's <i>Queue mode</i> choice, its word read already.</summary>
    public Func<Queueing, IPAddress?, WebReply>? QueueModeSet { get; set; }

    /// <summary>The tab's <i>Queue cancel mode</i> choice, its word read already.</summary>
    public Func<QueueCancel, IPAddress?, WebReply>? QueueCancelSet { get; set; }

    public WebQueueView? Queue() => QueueNow?.Invoke();

    public WebReply RemoveQueued(WebQueueRemoveRequest request, IPAddress? remote) =>
        QueueRemove is { } remove ? remove(request, remote) : new WebReply(WebOutcome.NotFound);

    public WebReply SendQueued(IPAddress? remote) => QueueSend is { } send ? send(remote) : new WebReply(WebOutcome.NotFound);

    public WebReply SetQueueMode(Queueing mode, IPAddress? remote) => QueueModeSet is { } set ? set(mode, remote) : new WebReply(WebOutcome.NotFound);

    public WebReply SetQueueCancelMode(QueueCancel mode, IPAddress? remote) => QueueCancelSet is { } set ? set(mode, remote) : new WebReply(WebOutcome.NotFound);

    // ── The 🗂️ sheet's Sessions tab (2026-11-16, plan lucid-roaming-lantern #40): the screen's hooks, on Kestrel threads, never printing ──

    /// <summary>The Sessions tab's view for a query (null or empty: the newest).</summary>
    public Func<string?, WebSessionsView>? SessionsNow { get; set; }

    /// <summary>The tab's two-tap resume.</summary>
    public Func<WebSessionResume, IPAddress?, WebReply>? SessionResume { get; set; }

    public WebSessionsView? Sessions(string? query) => SessionsNow?.Invoke(query);

    public WebReply ResumeSession(WebSessionResume request, IPAddress? remote) =>
        SessionResume is { } resume ? resume(request, remote) : new WebReply(WebOutcome.NotFound);

    /// <summary>The 🗂️ sheet's Files tab (2026-11-16, #41): the screen's made files.</summary>
    public Func<WebFilesView>? FilesNow { get; set; }

    /// <summary>A made file's path past the screen's serve check.</summary>
    public Func<string, string?>? MadeFileOf { get; set; }

    public WebFilesView? Files() => FilesNow?.Invoke();

    public string? MadeFilePath(string token) => MadeFileOf?.Invoke(token);

    /// <summary>A page's line taken back from the Queue panel: into the pages' drafts, as a withdrawn one goes, its attachments held again under its own page.</summary>
    public void TakenBack(string text, IReadOnlyList<WebHeldAttachment>? attachments = null, long? epoch = null) => GiveBack("withdrawn", text, attachments, epoch);

    public WebReply Answer(WebAnswerRequest request, IPAddress? remote) => Asks.Answer(request, remote);

    public WebShopping Shopping() => _shopping() is { } list ? WebShoppingView.Of(list) : WebShoppingView.Unavailable();

    public WebReply Check(WebCheckRequest request, IPAddress? remote)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_shopping() is not { } list)
        {
            return new WebReply(WebOutcome.NotFound, WebUiText.NoSuchItem);
        }

        var reply = WebShoppingView.Check(list, request.Id, request.On, out string? line);
        if (reply.Outcome == WebOutcome.Ok && line is not null)
        {
            DiagnosticLog.Info(Category, WebUiText.CheckedLogLine(line, request.On, remote));
            _shoppingChanged();
            FlashPc(WebUiText.CheckedFlash(line, request.On));
        }

        return reply;
    }

    public WebReply UseStore(WebStoreRequest request, IPAddress? remote)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_shopping() is not { } list)
        {
            return new WebReply(WebOutcome.NotFound, WebUiText.NoSuchStore);
        }

        var reply = WebShoppingView.UseStore(list, request.Id, out string? store);
        if (reply.Outcome == WebOutcome.Ok && store is not null)
        {
            DiagnosticLog.Info(Category, WebUiText.StoreLogLine(store, remote));
            _shoppingChanged();
            FlashPc(WebUiText.StoreFlash(store));
        }

        return reply;
    }

    // ── The Shopping tab's list controls (2026-10-16, the user's ask) ─────────
    // Each over WebShoppingView's helper, as Check and UseStore: on a change, a WebUi log line with the address, the home bar's 🛒 told, and a
    // flash on the PC's hint row; a repeat (nothing changed) does none of them. No list at all answers as the unavailable one does.

    public WebBought? ShopBought() => _shopping() is { } list ? WebShoppingView.Bought(list, _time.LocalTimeZone) : null;

    public WebReply ShopAdd(WebTextBody request, IPAddress? remote)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_shopping() is not { } list)
        {
            return NoList;
        }

        var reply = WebShoppingView.Add(list, request.Text, out var added);
        if (reply.Outcome == WebOutcome.Ok && added.Count > 0)
        {
            ShopChanged(WebUiText.AddedLogLine(added, remote), WebUiText.AddedFlash(added));
        }

        return reply;
    }

    public WebReply ShopReAdd(WebShopId request, IPAddress? remote)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_shopping() is not { } list)
        {
            return NoList;
        }

        var reply = WebShoppingView.ReAdd(list, request.Id, out string? added);
        if (reply.Outcome == WebOutcome.Ok && added is not null)
        {
            ShopChanged(WebUiText.AddedLogLine([added], remote), WebUiText.AddedFlash([added]));
        }

        return reply;
    }

    public WebReply ShopForget(WebShopId request, IPAddress? remote)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_shopping() is not { } list)
        {
            return NoList;
        }

        var reply = WebShoppingView.Forget(list, request.Id, out string? name);
        if (reply.Outcome == WebOutcome.Ok && name is not null)
        {
            ShopChanged(WebUiText.ForgotLogLine(name, remote), WebUiText.ForgotFlash(name));
        }

        return reply;
    }

    public WebReply ShopQuantity(WebShopQuantity request, IPAddress? remote)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_shopping() is not { } list)
        {
            return NoList;
        }

        var reply = WebShoppingView.Quantity(list, request.Id, request.Qty, out string? line);
        if (reply.Outcome == WebOutcome.Ok && line is not null)
        {
            ShopChanged(WebUiText.QuantityLogLine(line, remote), WebUiText.QuantityFlash(line));
        }

        return reply;
    }

    public WebShopPlaces? ShopPlaces(long id) => _shopping() is { } list ? WebShoppingView.Places(list, id) : WebShoppingView.UnavailablePlaces;

    public WebReply ShopPlace(WebShopPlace request, IPAddress? remote)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_shopping() is not { } list)
        {
            return NoList;
        }

        var reply = WebShoppingView.Place(list, request, out string? name, out string? where);
        if (reply.Outcome == WebOutcome.Ok && name is not null)
        {
            ShopChanged(WebUiText.PlacedLogLine(name, where, remote), WebUiText.PlacedFlash(name, where));
        }

        return reply;
    }

    public WebReply ShopRename(WebShopRename request, IPAddress? remote)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_shopping() is not { } list)
        {
            return NoList;
        }

        var reply = WebShoppingView.Rename(list, request.Id, request.Name, out string? from, out string? to);
        if (reply.Outcome == WebOutcome.Ok && from is not null && to is not null)
        {
            ShopChanged(WebUiText.RenamedLogLine(from, to, remote), WebUiText.RenamedFlash(from, to));
        }

        return reply;
    }

    public WebReply ShopRemove(WebShopId request, IPAddress? remote)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_shopping() is not { } list)
        {
            return NoList;
        }

        var reply = WebShoppingView.Remove(list, request.Id, out string? line);
        if (reply.Outcome == WebOutcome.Ok && line is not null)
        {
            ShopChanged(WebUiText.RemovedLogLine(line, remote), WebUiText.RemovedFlash(line));
        }

        return reply;
    }

    public WebReply ShopCheckAll(WebShopCheckAll request, IPAddress? remote)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_shopping() is not { } list)
        {
            return NoList;
        }

        var reply = WebShoppingView.CheckAll(list, request.On, out int changed);
        if (reply.Outcome == WebOutcome.Ok && changed > 0)
        {
            ShopChanged(WebUiText.CheckedAllLogLine(changed, request.On, remote), WebUiText.CheckedAllFlash(changed, request.On));
        }

        return reply;
    }

    public WebReply ShopClearTicked(IPAddress? remote)
    {
        if (_shopping() is not { } list)
        {
            return NoList;
        }

        var reply = WebShoppingView.ClearTicked(list, out int cleared);
        if (reply.Outcome == WebOutcome.Ok && cleared > 0)
        {
            ShopChanged(WebUiText.ClearedLogLine(cleared, remote), WebUiText.ClearedFlash(cleared));
        }

        return reply;
    }

    /// <summary>No list at all (a build or profile without one): the unavailable list's refusal.</summary>
    private static readonly WebReply NoList = new(WebOutcome.Refused, ShoppingText.Unavailable);

    private void ShopChanged(string logLine, string flash)
    {
        DiagnosticLog.Info(Category, logLine);
        _shoppingChanged();
        FlashPc(flash);
    }

    // ── Publishing ────────────────────────────────────────────────────────────

    /// <summary>The state now, to every page, when it differs from what they have (the sampler's tick; a message queued).</summary>
    public void PublishState()
    {
        if (Events.Count == 0)
        {
            return;
        }

        lock (_statePublish)
        {
            string json = Json(_state());
            if (json == _lastState)
            {
                return;
            }

            _lastState = json;
            Events.Publish(new WebEvent("state", new Lazy<string>(json)));
        }
    }

    /// <summary>
    /// The PC's spinner changed (2026-10-15, the pane's <c>BusyChanged</c>, on the thread that changed it): the row now, or, inside
    /// <see cref="StatusThrottle"/> of the last one, once more when the window ends, so the last label always lands. Never blocks.
    /// </summary>
    public void StatusNudge()
    {
        if (Events.Count == 0 || StatusNow is null)
        {
            return;
        }

        _status.Nudge();
    }

    /// <summary>The status row now, to every page, when its key differs from what they have (the sampler's tick, a nudge).</summary>
    public void PublishStatus()
    {
        if (Events.Count == 0 || StatusNow is null)
        {
            return;
        }

        lock (_statusPublish)
        {
            var (status, key) = StatusNow();
            if (key == _lastStatus)
            {
                return;
            }

            _lastStatus = key;
            Events.Publish(new WebEvent("status", new Lazy<string>(JsonSerializer.Serialize(status, WebUiJsonContext.Default.WebStatus))));
        }
    }

    private void SampleState()
    {
        try
        {
            Tick?.Invoke();
            ExpireHeld();   // 2026-11-16, #39: the phone's unsent uploads let go after their time
            PublishState();
            PublishStatus();
            // A flip of ComfyUI › Picture strip changes nothing in the strip itself: the tick reads its key (free when nothing changed).
            PublishStrip();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            DiagnosticLog.Debug(Category, "Web UI: the state could not be read: " + e.Message);
        }
    }

    private static string Json(WebState state) => JsonSerializer.Serialize(state, WebUiJsonContext.Default.WebState);

    private void OnFeedChanged(FeedChange change)
    {
        switch (change)
        {
            case FeedChange.Appended appended:
                // The 📚 line goes with its HTML (2026-11-16, the web-tools review's #174): it is finished as it is added, so the page never
                // draws its Markdown first.
                var entry = appended.Entry.Kind == TranscriptFeed.KindName(FeedKind.Sources)
                    ? appended.Entry with { Html = Feed.HtmlOf(appended.Entry.Seq, (Func<string, string, string>)WebUiMarkdown.ToHtml) }
                    : appended.Entry;
                Events.Publish(new WebEvent("append", () => JsonSerializer.Serialize(entry, WebUiJsonContext.Default.WebEntry)));
                break;
            case FeedChange.Grew grew:
                Events.Publish(new WebEvent("delta", () => JsonSerializer.Serialize(new WebDelta(grew.Seq, grew.At, grew.Text), WebUiJsonContext.Default.WebDelta)));
                break;
            case FeedChange.Ended { Kind: FeedKind.Sources }:
                // The 📚 line's HTML went with its append.
                break;
            case FeedChange.Ended ended:
                // A reply's Markdown as HTML; a thinking block its summary, a run or an output their end alone (2026-10-15). The HTML through the
                // entry's own cache (2026-10-19, the review: rendered here a second time beside the snapshot's), rendered here only once the feed has
                // let it go.
                Events.Publish(new WebEvent("end", () => JsonSerializer.Serialize(
                    new WebEnd(ended.Seq, ended.Kind is FeedKind.Assistant ? Feed.HtmlOf(ended.Seq, (Func<string, string, string>)WebUiMarkdown.ToHtml) ?? WebUiMarkdown.ToHtml(ended.Markdown, TranscriptFeed.IdPrefix(ended.Seq)) : null, ended.Summary),
                    WebUiJsonContext.Default.WebEnd)));
                break;
            case FeedChange.Replaced replaced:
                Events.Publish(new WebEvent("replace", () => JsonSerializer.Serialize(new WebReplaced(replaced.Seq, replaced.Text, replaced.Failed), WebUiJsonContext.Default.WebReplaced)));
                break;
            case FeedChange.Cleared:
                Events.Publish(new WebEvent("reset", () => "{}"));
                break;
            case FeedChange.Removed removed:
                Events.Publish(new WebEvent("remove", () => JsonSerializer.Serialize(new WebRemoved(removed.Seq), WebUiJsonContext.Default.WebRemoved)));
                break;
        }
    }

    private void PublishAsks()
    {
        var asks = Asks.OpenAsks();
        Events.Publish(new WebEvent("asks", () => JsonSerializer.Serialize(new WebAsks(asks.Select(View).ToList()), WebUiJsonContext.Default.WebAsks)));
    }

    private void HandBack(string name, string text, IReadOnlyList<WebHeldAttachment>? attachments = null)
    {
        // The attachments first (2026-11-16, #39): held again, so the page's chips event and its own snapshot agree; the text stays broadcast, and a
        // page names the returned chips only when their ids are in its own row.
        Rehold(attachments);
        IReadOnlyList<WebChip>? chips = attachments is { Count: > 0 } ? [.. attachments.Select(a => a.Chip)] : null;
        Events.Publish(new WebEvent(name, () => JsonSerializer.Serialize(new WebTextBack(text, chips), WebUiJsonContext.Default.WebTextBack)));
    }

    private static WebAskView View(WebAskHandle handle)
    {
        var spec = handle.Spec;
        return new WebAskView(handle.Id, spec.Kind, spec.Title, spec.Body, spec.Lines, spec.Markdown is { } markdown ? WebUiMarkdown.ToHtml(markdown, "a" + handle.Id + "-") : null,
            spec.Choices, spec.TextChoice, spec.Questions, spec.SubmitLabel, spec.Items, spec.Current, spec.Live, spec.Detail, spec.DetailLabel);
    }

    // ── Message ids ───────────────────────────────────────────────────────────

    /// <summary>The paste stand-ins the PC's draft uses, taken out: a web text never names one of the PC's pastes.</summary>
    public static string Clean(string text) => text.Any(PasteBlocks.IsToken) ? new string(text.Where(c => !PasteBlocks.IsToken(c)).ToArray()) : text;

    private bool Remember(string? id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return true;
        }

        lock (_idGate)
        {
            if (_ids.Contains(id))
            {
                return false;
            }

            _ids.AddLast(id);
            if (_ids.Count > RememberedIds)
            {
                _ids.RemoveFirst();
            }

            return true;
        }
    }

    private void Forget(string? id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return;
        }

        lock (_idGate)
        {
            _ids.Remove(id);
        }
    }

    public void Dispose()
    {
        _sampler.Dispose();
        _status.Dispose();
        _strip.Dispose();
        _point.Dispose();
        _completing.Dispose();
    }
}

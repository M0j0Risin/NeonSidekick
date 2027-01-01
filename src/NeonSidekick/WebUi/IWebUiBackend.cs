using System.Net;
using NeonSidekick.App;

namespace NeonSidekick.WebUi;

/// <summary>What a post did, for the HTTP status: taken, refused (with a sentence), a conflict (gone or not now), or too many; forbidden by a setting (2026-10-15).</summary>
public enum WebOutcome
{
    Ok,
    Refused,
    Conflict,
    NotFound,
    TooMany,
    Forbidden,
}

/// <summary>
/// A post's outcome and its sentence for the page; for a refused command, its offers (<see cref="WebResult"/>); for a Home tap that asks first
/// (2026-10-15), the question.
/// </summary>
public readonly record struct WebReply(WebOutcome Outcome, string? Message = null, bool AsText = false, string? Use = null, string? Prompt = null, string? Open = null, string? Listen = null)
{
    public static WebReply Ok => new(WebOutcome.Ok);
}

/// <summary>
/// An upload's outcome (2026-11-16, plan lucid-roaming-lantern #39): its HTTP status written directly (400, 409, 415, 422, 507 don't fit
/// <see cref="WebOutcome"/>, whose catch-all would make a new value a 429), the refusal's words, and the chip on a 200.
/// </summary>
public readonly record struct WebAttachReply(int Status, string? Message, WebChip? Chip);

/// <summary>
/// The Home tab's side of the app (2026-10-15, the plan's Part D): called on Kestrel threads, never waiting on the screen; the screen implements it.
/// Each read renews the tab's hold on Home Assistant's live states and the PC's meters.
/// </summary>
public interface IWebHome
{
    /// <summary>The tab now.</summary>
    WebHome Read();

    /// <summary>A tile's sheet, or null for a reference outside the tiles' reach.</summary>
    WebHomeSheet? Sheet(string reference);

    WebReply Tap(WebHomeTapRequest request, IPAddress? remote);

    WebReply Act(WebHomeActRequest request, IPAddress? remote);

    WebReply Scene(WebHomeSceneRequest request, IPAddress? remote);

    /// <summary>Assist's answer as the reply's message.</summary>
    Task<WebReply> SayAsync(WebHomeSayRequest request, IPAddress? remote, CancellationToken cancellationToken);

    WebReply Video(WebHomeVideoRequest request, IPAddress? remote);

    /// <summary>
    /// A camera's still for its sheet (2026-10-27): NotFound for a reference outside the tiles' reach or not a camera's, Refused with the reason
    /// when Home Assistant gave none; never saved, never shown at the PC.
    /// </summary>
    Task<WebCameraAnswer> CameraAsync(string reference, IPAddress? remote, CancellationToken cancellationToken);
}

/// <summary>
/// The Chat tab's voice (2026-11-13, the webui-voice plan): a page's listens and its speaker's clips. Called on Kestrel threads, never waiting
/// on the screen; the screen implements it (<c>ChatScreen.WebVoice</c>).
/// </summary>
public interface IWebVoice
{
    /// <summary>A page's latest 🔊, seen on a post that carries it (a send, before its line queues).</summary>
    void Saw(string? page, bool? speak);

    /// <summary>🎤: a listen started, or refused with why.</summary>
    WebReply Start(WebVoiceStart request, IPAddress? remote);

    /// <summary>A chunk of a listen's audio; the answer carries the listen's state (<see cref="WebReply.Listen"/>).</summary>
    WebReply Chunk(WebVoiceChunk request, IPAddress? remote);

    /// <summary>A listen ended by the page: finished (transcribed) or cancelled (discarded).</summary>
    WebReply End(WebVoiceEnd request, IPAddress? remote);

    /// <summary>🔊 tapped: off stops that page's voice.</summary>
    WebReply Speak(WebVoiceSpeak request, IPAddress? remote);

    /// <summary>A page's playback progress, its ■ on a tail, or its going.</summary>
    WebReply Played(WebVoicePlayed request, IPAddress? remote);

    /// <summary>Clip <paramref name="n"/> of <paramref name="page"/>'s speaker <paramref name="turn"/>, or null when there is none (another page's, dropped, never made).</summary>
    byte[]? Clip(string page, string turn, long n);
}

/// <summary>
/// What the Web UI's server asks of the app (2026-10-14): the host (<see cref="WebUiHost"/>) only turns HTTP into these calls and their
/// answers back into HTTP. The screen's <see cref="WebUiSession"/> implements it; the host tests use a fake. Every member is called on
/// a Kestrel thread and must neither block on the screen nor write to the transcript (the turn task is its only writer).
/// </summary>
public interface IWebUiBackend
{
    /// <summary>The fan-out every page's event stream reads.</summary>
    WebEventHub Events { get; }

    /// <summary>What a page gets as it (re)connects: the transcript, the open asks, the state; for a named <paramref name="page"/> (2026-11-13), its voice's own part.</summary>
    WebSnapshot Snapshot(string? page = null);

    /// <summary>A browser signed in from <paramref name="origin"/> (a notice at the PC and an audit line; 2026-10-31: the proxy it came through named).</summary>
    void SignedIn(WebUiOrigin origin);

    /// <summary>A message from the page.</summary>
    WebReply Send(WebSendRequest request, IPAddress? remote);

    /// <summary>The page's Stop.</summary>
    WebReply Stop(IPAddress? remote);

    /// <summary>An answer to an open ask.</summary>
    WebReply Answer(WebAnswerRequest request, IPAddress? remote);

    /// <summary>The shopping list as the page shows it.</summary>
    WebShopping Shopping();

    /// <summary>A shopping line ticked or unticked.</summary>
    WebReply Check(WebCheckRequest request, IPAddress? remote);

    /// <summary>The store the shopping list is walked through, picked on the page (2026-10-15).</summary>
    WebReply UseStore(WebStoreRequest request, IPAddress? remote);

    // The Shopping tab's list controls (2026-10-16, the user's ask): defaults that find nothing, for a backend without a list.

    /// <summary>What was bought before and is not on the list now, for the 🕘 sheet; null where there is no list (a 404).</summary>
    WebBought? ShopBought() => null;

    /// <summary>The add box's items on the list (<c>2 milk, eggs</c>).</summary>
    WebReply ShopAdd(WebTextBody request, IPAddress? remote) => new(WebOutcome.NotFound);

    /// <summary>A past item added again at its last quantity.</summary>
    WebReply ShopReAdd(WebShopId request, IPAddress? remote) => new(WebOutcome.NotFound);

    /// <summary>A past item forgotten, the page's two taps having been the yes.</summary>
    WebReply ShopForget(WebShopId request, IPAddress? remote) => new(WebOutcome.NotFound);

    /// <summary>A line's quantity, absolute, floored at 1.</summary>
    WebReply ShopQuantity(WebShopQuantity request, IPAddress? remote) => new(WebOutcome.NotFound);

    /// <summary>The ⌖ place sheet for line <paramref name="id"/> (2026-11-06); null when the line is gone, or for a backend without a list. A list that can't be read is a sheet with only a note (2026-11-07).</summary>
    WebShopPlaces? ShopPlaces(long id) => null;

    /// <summary>A line placed, or its place forgotten (2026-11-06), as the PC's picker does.</summary>
    WebReply ShopPlace(WebShopPlace request, IPAddress? remote) => new(WebOutcome.NotFound);

    /// <summary>A line renamed (a name another line has merges the two, as at the PC).</summary>
    WebReply ShopRename(WebShopRename request, IPAddress? remote) => new(WebOutcome.NotFound);

    /// <summary>A line removed, the page's two taps having been the yes.</summary>
    WebReply ShopRemove(WebShopId request, IPAddress? remote) => new(WebOutcome.NotFound);

    /// <summary>Every line ticked or unticked, explicit.</summary>
    WebReply ShopCheckAll(WebShopCheckAll request, IPAddress? remote) => new(WebOutcome.NotFound);

    /// <summary>The ticked lines cleared, the page's two taps having been the yes.</summary>
    WebReply ShopClearTicked(IPAddress? remote) => new(WebOutcome.NotFound);

    /// <summary>
    /// This run's tag in every picture's address (2026-10-14): 128 random bits made once per process, so an address from another run of the app
    /// (a phone's old tab, a cached page) names nothing.
    /// </summary>
    string PictureRun { get; }

    /// <summary>Picture <paramref name="id"/> while the transcript holds it, or null (never drawn, trimmed, a conversation since).</summary>
    WebPictureSource? Picture(int id);

    /// <summary>The page's dropdown for the text it sent (later on 2026-10-14); quick, and an empty answer when busy.</summary>
    WebCompletion Complete(WebCompleteRequest request);

    /// <summary>The full <c>/usage</c> figures for the page's card (2026-10-15); reads only.</summary>
    WebUsageCard Usage();

    /// <summary>The profile's saved prompts for the page's sheet (later on 2026-10-15); reads only.</summary>
    WebPrompts Prompts();

    /// <summary>The page's draft saved as a prompt (2026-10-16, the sheet's ⇪): the <c>/prompts save</c> answer; refused for an empty or too long one.</summary>
    WebReply SavePrompt(WebTextBody request, IPAddress? remote);

    /// <summary>A saved prompt deleted by its id (2026-10-16, the sheet's 🗑️); NotFound when it is gone.</summary>
    WebReply DeletePrompt(WebPromptDelete request, IPAddress? remote);

    /// <summary>The profile's memories for the sheet's 💾 tab (2026-10-16); reads only.</summary>
    WebMemories Memories();

    /// <summary>The page's draft saved as a memory (2026-10-16): <c>/memory remember</c>'s answer, in every <i>Memory mode</i>.</summary>
    WebReply SaveMemory(WebTextBody request, IPAddress? remote);

    /// <summary>A memory deleted by its text (2026-10-16; memories have no ids), in any mode; NotFound when it is gone.</summary>
    WebReply DeleteMemory(WebTextBody request, IPAddress? remote);

    /// <summary>A memory's text changed from the 💾 tab (2026-10-18), in any mode, as the PC pane's edit; NotFound when it is gone.</summary>
    WebReply EditMemory(WebMemoryEdit request, IPAddress? remote);

    /// <summary>A memory turned off or on from the 💾 tab (2026-10-18), in any mode, as the PC pane's toggle; NotFound when it is gone.</summary>
    WebReply ToggleMemory(WebMemoryToggle request, IPAddress? remote);

    /// <summary>The profile's message history for ↑/↓ and the sheet's 🕘 tab (2026-10-16): no drafts set aside, no paste tokens; reads only.</summary>
    WebHistory History();

    /// <summary>The message history cleared from the 🕘 tab (2026-10-16): what <c>/clear history</c>'s yes does, the two taps having been the yes.</summary>
    WebReply ClearHistory(IPAddress? remote);

    /// <summary>The running reflection canceled from the status row's 🧠 (2026-10-17), the two taps having been the yes; NotFound without a screen.</summary>
    WebReply CancelLearning(IPAddress? remote) => new(WebOutcome.NotFound);

    /// <summary>The status row's ⏭️ during a botchat (2026-11-12): ESC's step at the PC (the voice, the bot, the chat); NotFound without a screen.</summary>
    WebReply SkipBot(IPAddress? remote) => new(WebOutcome.NotFound);

    /// <summary>The status row's 👥 (2026-11-14): the last botchat carried on, as the PC's Ctrl+Alt+B does; NotFound without a screen.</summary>
    WebReply ResumeBot(WebBotResume request, IPAddress? remote) => new(WebOutcome.NotFound);

    /// <summary>The Chat header's model name or reasoning level (2026-12-27): its picker opened, as the typed command opens it; NotFound without a screen.</summary>
    WebReply OpenPicker(WebPickerRequest request, IPAddress? remote) => new(WebOutcome.NotFound);

    /// <summary>The queue held after a cancel released from the page's banner (2026-10-17); NotFound without a screen.</summary>
    WebReply ResumeQueue(IPAddress? remote) => new(WebOutcome.NotFound);

    /// <summary>The Queue panel (⏳ in the draft's bar since 2026-12-27; a sheet's tab until then) (2026-11-16): the PC's queue and the pages' lines, with the modes; null without a screen (a 404). Reads only.</summary>
    WebQueueView? Queue() => null;

    /// <summary>A line taken back from the Queue panel: a page's by key (into the drafts), a PC one by index and label; Conflict when it is no longer there.</summary>
    WebReply RemoveQueued(WebQueueRemoveRequest request, IPAddress? remote) => new(WebOutcome.NotFound);

    /// <summary>The Queue panel's ➤ Send now: the front PC line sent next, as the queue pane's ➤; Conflict when there is none or the queue sends itself.</summary>
    WebReply SendQueued(IPAddress? remote) => new(WebOutcome.NotFound);

    /// <summary>The Queue panel's <i>Queue mode</i> choice, saved as the PC's settings row saves it.</summary>
    WebReply SetQueueMode(Queueing mode, IPAddress? remote) => new(WebOutcome.NotFound);

    /// <summary>The Queue panel's <i>Queue cancel mode</i> choice, saved as the PC's settings row saves it.</summary>
    WebReply SetQueueCancelMode(QueueCancel mode, IPAddress? remote) => new(WebOutcome.NotFound);

    /// <summary>The 🗂️ sheet's Sessions tab (2026-11-16, #40): the stored sessions, filtered and searched by <paramref name="query"/>; null without a screen (a 404). Reads only.</summary>
    WebSessionsView? Sessions(string? query) => null;

    /// <summary>A session resumed from the Sessions tab: queued as the page's chord <c>/sessions &lt;id&gt;</c>; Conflict when it can't be now.</summary>
    WebReply ResumeSession(WebSessionResume request, IPAddress? remote) => new(WebOutcome.NotFound);

    /// <summary>The 🗂️ sheet's Files tab (2026-11-16, #41): the made files still there; null without a screen (a 404). Reads only.</summary>
    WebFilesView? Files() => null;

    /// <summary>The full path a listed made file's <paramref name="token"/> stands for, past the serve check at this request; null: a 404.</summary>
    string? MadeFilePath(string token) => null;

    /// <summary>
    /// The held uploads' epoch (2026-11-16, plan lucid-roaming-lantern #39): read before an upload's body, checked again as it is held, so one
    /// arriving across a profile switch is dropped, never held under the new profile.
    /// </summary>
    long AttachEpoch => 0;

    /// <summary>
    /// An upload's body for <paramref name="page"/>, read and held: its chip, or the refusal's status and words. 404 without a screen. A repeat of
    /// <paramref name="upload"/>, the page's id for it (2026-12-28, the last-10 review's #44: sent again when the connection dropped before the
    /// answer), is given the chip the first made; none once that one was sent or let go.
    /// </summary>
    WebAttachReply Attach(string page, byte[] body, long epoch, IPAddress? remote, string? upload = null) => new(404, null, null);

    /// <summary>A chip's ✕: the upload let go when it is held under the asking page; an unknown id is a quiet OK.</summary>
    WebReply ForgetAttachment(WebAttachForget request, IPAddress? remote) => new(WebOutcome.NotFound);

    /// <summary>The Home tab (2026-10-15), or null in a build without one.</summary>
    IWebHome? Home { get; }

    /// <summary>
    /// The Video tab's player (2026-10-16), or null where there is none (no video window to route beside, headless, a test's backend): the
    /// host then answers <c>/api/youtube/*</c> with the tab-off 404 whatever the tabs say.
    /// </summary>
    IWebVideo? Video => null;

    /// <summary>
    /// The Chat tab's voice (2026-11-13, the webui-voice plan), or null where there is none (headless, a test's backend): the host then answers
    /// <c>/api/voice/*</c> with the tab-off 404.
    /// </summary>
    IWebVoice? Voice => null;

    /// <summary>The Video tab's saved list (later on 2026-10-16), or null where there is none; reads only (a missing title's lookup may start).</summary>
    WebSavedVideos? SavedVideos() => null;

    /// <summary>A saved video played on the tapping page (later on 2026-10-16): that page takes the player, the video resumes where it was left.</summary>
    WebReply PlaySaved(WebSavedPlay request, IPAddress? remote) => new(WebOutcome.NotFound);

    /// <summary>A saved video removed (later on 2026-10-16), the page's two taps having been the yes.</summary>
    WebReply RemoveSaved(WebSavedId request, IPAddress? remote) => new(WebOutcome.NotFound);

    /// <summary>Every saved video removed (later on 2026-10-16), the page's two taps having been the yes.</summary>
    WebReply ClearSaved(IPAddress? remote) => new(WebOutcome.NotFound);

    /// <summary>A saved video moved up, down, to the top or the bottom (later on 2026-10-16).</summary>
    WebReply MoveSaved(WebSavedMove request, IPAddress? remote) => new(WebOutcome.NotFound);

    /// <summary>A saved video marked watched or not watched, or sent back to its start (2027-01-01).</summary>
    WebReply MarkSaved(WebSavedMark request, IPAddress? remote) => new(WebOutcome.NotFound);

    /// <summary>The video playing saved (later on 2026-10-16, the ☆).</summary>
    WebReply SaveCurrent(IPAddress? remote) => new(WebOutcome.NotFound);

    /// <summary>The playlist playing saved (2026-11-08, the ☆ list), at its entry and place.</summary>
    WebReply SaveCurrentList(IPAddress? remote) => new(WebOutcome.NotFound);

    /// <summary>
    /// A bot check card's picture of the Browser window (2026-10-17), at most <paramref name="width"/> pixels wide: Forbidden with <i>Web UI bot
    /// check control</i> off, NotFound unless <paramref name="askId"/> is the live check's, the picture else (null when the window didn't draw).
    /// </summary>
    Task<(WebOutcome Outcome, WebBotCheckFrame? Frame)> BotCheckFrameAsync(string askId, int width, CancellationToken cancellationToken) =>
        Task.FromResult<(WebOutcome, WebBotCheckFrame?)>((WebOutcome.NotFound, null));

    /// <summary>A bot check card's input sent into the Browser window (2026-10-17): Forbidden, NotFound, Refused (an input it can't send) or Ok.</summary>
    Task<WebReply> BotCheckInputAsync(WebBotCheckInput input, IPAddress? remote, CancellationToken cancellationToken) =>
        Task.FromResult(new WebReply(WebOutcome.NotFound));

    /// <summary>An entry whole while the transcript holds it (2026-10-15: a page opening what its snapshot deferred), or null.</summary>
    WebEntry? Entry(long seq);

    /// <summary>What the Chat badge reads on the other tabs (2026-10-15).</summary>
    WebPulse Pulse();

    /// <summary>Which tabs are on (later on 2026-10-15), read at each request: a tab that is off has no page and its APIs answer 404.</summary>
    WebTabs Tabs();

    /// <summary>A strip picture picked on the page (later on 2026-10-15): the PC's highlight and open viewer move to it; not found when gone.</summary>
    WebReply SelectStripPicture(WebStripSelect request, IPAddress? remote);

    /// <summary>
    /// The page's 🗑️ (later on 2026-10-15): picture <c>Id</c>'s file deleted as <i>File › Delete to Recycle bin</i> says, by the screen's own path for
    /// that id, never one from the page. NotFound for an id the transcript or the strip doesn't hold, or one with no file.
    /// </summary>
    WebReply DeletePicture(WebPictureDelete request, IPAddress? remote);

    /// <summary>The overlay's ☆/★ (2026-11-29, the picture favorites plan): a picture's mark flipped, by the screen's own path for its id or key.</summary>
    WebReply ToggleFavorite(WebFavoriteToggle request, IPAddress? remote) => new(WebOutcome.NotFound);

    /// <summary>The overlay's 🏷️ (2026-11-29): a picture put into or out of an existing category (never a new one, G34).</summary>
    WebReply SetFavoriteCategory(WebFavoriteCategory request, IPAddress? remote) => new(WebOutcome.NotFound);

    /// <summary>The Favorites sheet's rows (2026-11-29, R5), read each time it opens; null with none.</summary>
    WebFavoritesView? Favorites() => null;

    /// <summary>A favorite's picture by its key (2026-11-29): looked up in the store, never a path from the page.</summary>
    WebPictureSource? FavoritePicture(string key) => null;

    /// <summary>The sheet's Attach (2026-11-29, G22): the page's free places filled with the set's pictures.</summary>
    WebReply AttachFavorites(WebFavoritesAttach request, IPAddress? remote) => new(WebOutcome.NotFound);

    /// <summary>The sheet's Clear (2026-11-29, <c>/favorites clear</c>): the tab's set unmarked, the page's two taps its yes.</summary>
    WebReply ClearFavorites(WebFavoritesClear request, IPAddress? remote) => new(WebOutcome.NotFound);

    /// <summary><c>/theme.css</c> (2026-10-15): the profile's theme, empty while <i>WebUI › Theme</i> is off.</summary>
    string ThemeCss();

    /// <summary><c>/manifest.webmanifest</c> (2026-10-15): an installed page's name, start, icons and colors.</summary>
    string Manifest();
}

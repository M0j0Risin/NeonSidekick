using System.Text.Json.Serialization;

namespace NeonSidekick.WebUi;

// The Web UI's wire shapes (2026-10-14): what the pages post and what the server sends back or streams. Every one is registered in
// WebUiJsonContext (source-generated; reflection is off). Property names go out camelCase.

/// <summary>
/// A message the page sends: the page's own id for it (a repeat is not sent twice) and the text; <see cref="AsText"/> sends a line that reads
/// as a command as a message (later on 2026-10-14: the page's <i>Send as a message</i> on an unknown command).
/// </summary>
public sealed class WebSendRequest
{
    public string? Id { get; set; }

    public string? Text { get; set; }

    public bool AsText { get; set; }

    /// <summary>The sending page's id (2026-11-13, the webui-voice plan): its reply speaks there while <see cref="Speak"/> is on. Null from an old page.</summary>
    public string? Page { get; set; }

    /// <summary>The page's 🔊 as it has it (2026-11-13). Missing counts as off.</summary>
    public bool? Speak { get; set; }

    /// <summary>
    /// The ids of the page's held uploads that go with the line (2026-11-16, plan lucid-roaming-lantern #39), in the chips' order; only ids held
    /// under this page are taken, any other skipped as unknown.
    /// </summary>
    public List<string>? Attachments { get; set; }
}

/// <summary>A page's 🎤 tapped (2026-11-13): its page id, the listen's own id and its 🔊; the chips its heard line takes (2026-11-16, #39).</summary>
public sealed class WebVoiceStart
{
    public string? Page { get; set; }

    public string? Listen { get; set; }

    public bool? Speak { get; set; }

    public List<string>? Attachments { get; set; }
}

/// <summary>A chip's ✕ (2026-11-16, #39): its upload let go, when it is held under this page.</summary>
public sealed class WebAttachForget
{
    public string? Id { get; set; }

    public string? Page { get; set; }
}

/// <summary>
/// A held upload as the page's chip shows it (2026-11-16, plan lucid-roaming-lantern #39): the server's id, its kind (<c>picture</c>, <c>pdf</c>),
/// its size already written, and a small data-URL picture for a picture's chip (null for a PDF, or one the codecs wouldn't shrink).
/// </summary>
public sealed record WebChip(string Id, string Kind, string Size, string? Thumb = null);

/// <summary>A page's whole chip row (2026-11-16, #39): the <c>chips</c> event, aimed at that page alone; <see cref="Message"/> says what went (over the caps, expired).</summary>
public sealed record WebChips(IReadOnlyList<WebChip> Chips, string? Message = null);

/// <summary>An upload's answer (2026-11-16, #39): its chip on success, else the refusal's words.</summary>
public sealed record WebAttachResult(bool Ok, string? Message = null, WebChip? Chip = null);

/// <summary>
/// The status row's 👥 tapped (2026-11-14, the user's ask: a way on the page to carry a stopped botchat on, as the PC's 👥 and Ctrl+Alt+B do):
/// the page's id and its 🔊, so the chat's voices play there. The line itself is the app's, never the page's.
/// </summary>
public sealed class WebBotResume
{
    public string? Page { get; set; }

    public bool? Speak { get; set; }
}

/// <summary>
/// The Chat header's model name or reasoning level tapped (2026-12-27, the user's ask): which picker, <see cref="Model"/> or <see cref="Reasoning"/>,
/// the page's id and its 🔊. The command itself is the app's, never the page's.
/// </summary>
public sealed class WebPickerRequest
{
    /// <summary><c>/model</c>'s picker.</summary>
    public const string Model = "model";

    /// <summary><c>/reasoning</c>'s.</summary>
    public const string Reasoning = "reasoning";

    public string? What { get; set; }

    public string? Page { get; set; }

    public bool? Speak { get; set; }
}

/// <summary>A quarter second of a listen's audio (2026-11-13): 16 kHz mono 16-bit PCM in base64, numbered from 0.</summary>
public sealed class WebVoiceChunk
{
    public string? Page { get; set; }

    public string? Listen { get; set; }

    public long Seq { get; set; }

    public string? Pcm { get; set; }

    /// <summary>The page's chips as they stand (2026-12-28, the last-10 review's #50: one picked or landed after 🎤 was left out). Null: an old page.</summary>
    public List<string>? Attachments { get; set; }

    /// <summary>Whether one more is still uploading: what is heard then waits for it.</summary>
    public bool? Settling { get; set; }
}

/// <summary>
/// A listen ended by the page (2026-11-13): <c>finish</c> transcribes what came, <c>cancel</c> discards it. <c>chips</c> (2026-12-28) ends nothing: the
/// page's uploads have landed, and what was heard may go with <see cref="Attachments"/>.
/// </summary>
public sealed class WebVoiceEnd
{
    public string? Page { get; set; }

    public string? Listen { get; set; }

    public string? How { get; set; }

    public bool? Speak { get; set; }

    /// <summary>
    /// A finish's chips as the page holds them then (2026-11-16, the review's #9): one picked or ✕'d during the listen counts. Null (a cancel, an
    /// old page) keeps the start's.
    /// </summary>
    public List<string>? Attachments { get; set; }

    /// <summary>As a chunk's: one more is still uploading.</summary>
    public bool? Settling { get; set; }
}

/// <summary>A page's 🔊 tapped (2026-11-13).</summary>
public sealed class WebVoiceSpeak
{
    public string? Page { get; set; }

    public bool On { get; set; }
}

/// <summary>
/// A page's playback progress (2026-11-13): <see cref="Offset"/> samples of clip <see cref="Clip"/> of speaker <see cref="Turn"/> played;
/// <see cref="Stop"/> asks the voice stopped (■ on a tail), <see cref="Gone"/> says the page can play no more.
/// </summary>
public sealed class WebVoicePlayed
{
    public string? Page { get; set; }

    public string? Turn { get; set; }

    public long Clip { get; set; }

    public long Offset { get; set; }

    public bool? Stop { get; set; }

    public bool? Gone { get; set; }
}

/// <summary>A listen's phase for its page (2026-11-13, the <c>voice</c> event): listening, transcribing, nothing, failed (with why), heard (with the text, for the box).</summary>
public sealed record WebVoicePhase(string Listen, string Phase, string? Text = null, string? Detail = null);

/// <summary>A clip made for a page's speaker (2026-11-13, the <c>voice-clip</c> event): the speaker's turn id, the clip's number, its length.</summary>
public sealed record WebVoiceClip(string Turn, long N, long Bytes);

/// <summary>A page's speaker stopped (2026-11-13, the <c>voice-stop</c> event): that turn's sources stop, a newer turn's play on.</summary>
public sealed record WebVoiceStopped(string Turn);

/// <summary>Heard text for the box that found no stream (2026-11-13): delivered in the page's next snapshot, with the refusal's word when a queue refused it.</summary>
public sealed record WebHeard(string Text, string? Message = null);

/// <summary>A page's speaker as its snapshot carries it (2026-11-13): its turn and the clips made, so a page back from a blip fetches what it missed.</summary>
public sealed record WebSpeaking(string Turn, long Clips);

/// <summary>
/// An answer to an open ask: the choice's id, the typed text of a text choice, or one answer per question (<c>ask_user</c>); for
/// <c>ask_user</c> also the decline (2026-11-24, <see cref="WebAskBroker.DeclineChoice"/>), its note in <see cref="Text"/>.
/// </summary>
public sealed class WebAnswerRequest
{
    public string? AskId { get; set; }

    public string? Choice { get; set; }

    public string? Text { get; set; }

    public List<WebQuestionAnswer>? Questions { get; set; }
}

/// <summary>One question's answer: the options picked, by index, and a typed answer of the user's own (a text question's whole answer); neither is a skip.</summary>
public sealed class WebQuestionAnswer
{
    public List<int>? Picked { get; set; }

    public string? Other { get; set; }
}

/// <summary>The page's ☆/★ on a picture (2026-11-29): its id (as the transcript or strip carries it) or a favorite's key, never a path.</summary>
public sealed class WebFavoriteToggle
{
    public int Id { get; set; } = -1;

    public string? Key { get; set; }
}

/// <summary>The page's 🏷️ checklist (2026-11-29): a picture (id or key) put into or taken out of an existing category.</summary>
public sealed class WebFavoriteCategory
{
    public int Id { get; set; } = -1;

    public string? Key { get; set; }

    public string Name { get; set; } = "";

    public bool On { get; set; }
}

/// <summary>The sheet's Clear (2026-11-29, <c>/favorites clear</c>): a category's pictures unmarked, or every favorite for a null category.</summary>
public sealed class WebFavoritesClear
{
    public string? Category { get; set; }
}

/// <summary>The sheet's Attach (2026-11-29, G22): a page's set (a category, or every favorite; one at random) held as chips for its next message.</summary>
public sealed class WebFavoritesAttach
{
    public string Page { get; set; } = "";

    public string? Category { get; set; }

    public bool Random { get; set; }

    /// <summary>One favorite by its key (a tile's Attach).</summary>
    public string? Key { get; set; }
}

/// <summary>A picture the page's 🗑️ deletes (later on 2026-10-15): its id alone.</summary>
public sealed class WebPictureDelete
{
    /// <summary>The picture's id, as its entry or the strip carries it; never a path.</summary>
    public int Id { get; set; }
}

/// <summary>The page's draft for the sheet's ⇪ (a prompt or a memory), and a memory deleted by its text (2026-10-16: memories have no ids).</summary>
public sealed class WebTextBody
{
    public string? Text { get; set; }
}

/// <summary>A saved prompt the sheet's 🗑️ deletes (2026-10-16): its id, as <see cref="WebPrompt.Id"/> gave it.</summary>
public sealed class WebPromptDelete
{
    public string? Id { get; set; }
}

/// <summary>A memory edited on the sheet's 💾 tab (2026-10-18, the user's ask): its text as listed (memories have no ids) and its new text.</summary>
public sealed class WebMemoryEdit
{
    public string? Old { get; set; }

    public string? Text { get; set; }
}

/// <summary>
/// A memory turned off or on from the sheet's 💾 tab (2026-10-18, the user's ask): its text, and the state asked for — absolute, so a
/// repeated tap does no harm; null (a body without it) is refused rather than read as on.
/// </summary>
public sealed class WebMemoryToggle
{
    public string? Text { get; set; }

    public bool? Off { get; set; }
}

/// <summary>A picture of the strip picked on the page (later on 2026-10-15): the PC's highlight and its open viewer move to it.</summary>
public sealed class WebStripSelect
{
    public int Id { get; set; }
}

/// <summary>A shopping line ticked (<see cref="On"/>) or unticked.</summary>
public sealed class WebCheckRequest
{
    public long Id { get; set; }

    public bool On { get; set; }
}

/// <summary>
/// A post's answer: whether it was taken, and a sentence for the page when it was not; for a refused command, whether the page may send it as a
/// message (<see cref="AsText"/>) and the line it may use instead (<see cref="Use"/>).
/// </summary>
public sealed record WebResult(bool Ok, string? Message = null, bool AsText = false, string? Use = null)
{
    /// <summary>A voice chunk's answer (2026-11-13): the listen's state, <c>listening</c> or the phase it ended in, so a page whose stream blipped still learns it.</summary>
    public string? Listen { get; init; }

    /// <summary>A Home tap that asks first (2026-10-15): the page asks <see cref="Prompt"/>, then posts again confirmed.</summary>
    public bool? NeedsConfirm { get; init; }

    /// <summary>The question the page asks for <see cref="NeedsConfirm"/>, the home bar's own.</summary>
    public string? Prompt { get; init; }

    /// <summary>
    /// A 404 because the API's tab is off (later on 2026-10-15): the page goes to <c>/</c>, which sends it to a tab that is on. A plain 404 (a sheet
    /// whose device went) carries none.
    /// </summary>
    public bool? TabOff { get; init; }

    /// <summary>What the page opens for a line that opens on the page (later on 2026-10-15): <c>prompts</c>.</summary>
    public string? Open { get; init; }
}

/// <summary>
/// The Web UI's tabs and whether each is on (later on 2026-10-15): <i>WebUI › Chat</i>, <i>Home</i>, <i>Shopping</i>, and
/// (2026-10-16) the Video tab while <i>WebUI › Video</i> is on and there is a web player.
/// </summary>
public readonly record struct WebTabs(bool Chat, bool Home, bool Shopping, bool YouTube = false)
{
    /// <summary>Every tab on but YouTube: a backend that says nothing of its tabs has no web player for that one.</summary>
    public static WebTabs All => new(true, true, true);

    /// <summary>Whether <paramref name="tab"/> is on; each tab named, an unknown one off.</summary>
    public bool Has(WebTab tab) => tab switch
    {
        WebTab.Chat => Chat,
        WebTab.Home => Home,
        WebTab.Shopping => Shopping,
        WebTab.YouTube => YouTube,
        _ => false,
    };

    /// <summary>The page <c>/</c> sends a browser to with Chat off: the first tab on in the nav's order (Home, then Shopping, then YouTube), or null for none.</summary>
    public string? FirstOtherPage => Home ? "/home" : Shopping ? "/shopping" : YouTube ? "/video" : null;
}

/// <summary>A tab of the Web UI's pages.</summary>
public enum WebTab
{
    Chat,
    Home,
    Shopping,

    /// <summary>The Video tab (2026-10-16).</summary>
    YouTube,
}

/// <summary>
/// One transcript entry as the page shows it (<see cref="TranscriptFeed"/>); a picture entry's pictures, when the page may load them. What the
/// terminal shows besides (2026-10-15), each left out unless set: a reply's stretch after a break once it had spoken (<see cref="Continues"/>, no
/// glyph), a reply that said nothing (<see cref="NoReply"/>), a folded thinking block's <see cref="Summary"/>, a thinking block, an output or a
/// run that is over (<see cref="Ended"/>), a tool line's run and whether it completes the call before it (<see cref="Run"/>, <see cref="Joins"/>),
/// a run's keep count (<see cref="Keep"/>), an edit's rows (<see cref="Diff"/>), text a snapshot left out (<see cref="Deferred"/>, read from
/// <c>/api/entry/{seq}</c>), and the welcome splash's pictures (<see cref="Splash"/>, 2026-10-18: the page draws them first, centered and filling it,
/// until the first sent line takes them out).
/// </summary>
public sealed record WebEntry(long Seq, string Kind, string Text, string? Glyph, string? Html, bool Failed, IReadOnlyList<WebPicture>? Pictures = null)
{
    public bool? Continues { get; init; }

    public bool? NoReply { get; init; }

    public string? Summary { get; init; }

    public bool? Ended { get; init; }

    public long? Run { get; init; }

    public bool? Joins { get; init; }

    public int? Keep { get; init; }

    public WebDiff? Diff { get; init; }

    public bool? Deferred { get; init; }

    public bool? Splash { get; init; }

    /// <summary>A notice's role (2026-10-21, <see cref="TranscriptFeed.ToneWord"/>): <c>bad</c>, <c>warn</c>, <c>dim</c> or <c>progress</c>; null when plain.</summary>
    public string? Tone { get; init; }

    /// <summary>
    /// A botchat speaker's palette slot (2026-11-12, plan what-would-it-take-tingly-ullman): 0–5 for Primary, Secondary, Tertiary, Highlight,
    /// Warm and Tint, the page's <c>c0</c>…<c>c5</c> classes on <c>--speaker-0</c>…<c>-5</c>; null for any other entry.
    /// </summary>
    public int? Speaker { get; init; }
}

/// <summary>
/// An edit's diff on the page (2026-10-15, <see cref="WebDiffs"/>): the head, the rows (null between two hunks), the line saying how many rows the cut
/// left out (<c>FileText.DiffMore</c>), the row count past which it folds (0: never) and the fold's summary.
/// </summary>
public sealed record WebDiff(string Head, IReadOnlyList<WebDiffRow?> Rows, string? More, int Fold, string FoldSummary);

/// <summary>One row of a diff: its sign (<c>+</c>, <c>-</c>, a blank), its line number, its text.</summary>
public sealed record WebDiffRow(string Sign, int Number, string Text);

/// <summary>A run's summary rewritten (2026-10-15, a <c>replace</c> event): its text, and whether a result failed.</summary>
public sealed record WebReplaced(long Seq, string Text, bool Failed);

/// <summary>
/// A picture the page may load (2026-10-14): the screen's id for it, its name, the three sizes' addresses (built by the server, never by the
/// page), its width and height as the PC holds it (the grid reserves the room before it loads), and <see cref="TooLarge"/> when its file is
/// over what the server decodes for a thumbnail (an <c>img</c> cannot read a status code). <see cref="Key"/> (later on 2026-10-15) names its file
/// without its path (<see cref="WebPictureKey"/>; none for a picture with bytes only), so a <c>point</c> from the PC finds it in either view;
/// <see cref="Deletable"/> says it has a file of its own the page's 🗑️ may delete.
/// </summary>
public sealed record WebPicture(int Id, string Name, string Thumb, string Mid, string Full, int Width, int Height, bool TooLarge, string? Key = null, bool Deletable = false, bool Markable = false);

/// <summary>
/// The profile's favorites as the page marks them (2026-11-29, the picture favorites plan's G13, X2): the keys (<see cref="WebPictureKey"/>) of
/// every favorite and the category names in their order, for the overlay's ★ and 🏷️. Always whole, in the snapshot and the <c>favorites</c>
/// event, so an event sent twice or before the snapshot changes nothing.
/// </summary>
public sealed record WebFavoriteMarks(IReadOnlyList<string> Keys, IReadOnlyList<string> Categories, IReadOnlyDictionary<string, IReadOnlyList<string>> Tags);

/// <summary>The Favorites sheet (2026-11-29, R5): names, keys, categories and notes only; the tiles load by key, lazily.</summary>
public sealed record WebFavoritesView(IReadOnlyList<WebFavoriteCategoryView> Categories, IReadOnlyList<WebFavoriteItem> Items);

/// <summary>A category on the sheet: its name, note and count.</summary>
public sealed record WebFavoriteCategoryView(string Name, string? Note, int Count);

/// <summary>
/// A favorite on the sheet: its key, name, categories, note, whether its file is gone, and its tile's addresses (<see cref="Full"/>: the
/// overlay's Open original, review #46, 2026-11-29).
/// </summary>
public sealed record WebFavoriteItem(string Key, string Name, IReadOnlyList<string> Categories, string? Note, bool Missing, string Thumb, string Mid, string Full);

/// <summary>
/// The picture the PC's own hand moved to (later on 2026-10-15, the user's ask): its file's key (<see cref="WebPictureKey"/>) and a sequence that
/// only rises, so the page follows each point once and a reconnect follows only a newer one.
/// </summary>
public sealed record WebPoint(string Key, long Seq);

/// <summary>An entry taken out of the transcript (the splash cycled to another picture, or gone at the first sent line).</summary>
public sealed record WebRemoved(long Seq);

/// <summary>Text growing on an entry: <see cref="Text"/> belongs at character <see cref="At"/> of entry <see cref="Seq"/>.</summary>
public sealed record WebDelta(long Seq, int At, string Text);

/// <summary>An entry's end: a reply's Markdown as HTML; a thinking block's summary (2026-10-15); a run or an output just over, with neither.</summary>
public sealed record WebEnd(long Seq, string? Html, string? Summary = null);

/// <summary>
/// A text handed back to the page's draft: a message withdrawn or dropped. <see cref="Chips"/> (2026-11-16, #39): the attachments that came back
/// with it, held again under their own page, which names them only when they are in its own row.
/// </summary>
public sealed record WebTextBack(string Text, IReadOnlyList<WebChip>? Chips = null);

/// <summary>
/// The Home tab (2026-10-15, the plan's Part D): Home Assistant's state (<c>live</c>, <c>connecting</c>, <c>retrying</c>, <c>unauthorized</c>,
/// <c>off</c>) and its sentence, whether the tab may act (<i>WebUI › Home</i>), the home bar's items as tiles, the rooms (2026-10-16, the
/// scenes' boxes until then), the cards, what the Chat badge reads (<see cref="Pulse"/>), and the tab's words.
/// </summary>
public sealed record WebHome(
    string Status,
    string? StatusText,
    bool Controls,
    IReadOnlyList<WebHomeTile> Tiles,
    IReadOnlyList<WebHomeRoom> Rooms,
    WebHomeVideo? Video,
    WebHomePc? Pc,
    WebHomeModel Model,
    WebPulse Pulse,
    WebHomeWords Words);

/// <summary>
/// One tile, a home bar chip on the page: its reference, glyph, name (the alias when there is one), value, note, what a tap does (<c>none</c>,
/// <c>call</c>, <c>confirm</c>, <c>detail</c>), its mark (<c>pending</c>, <c>failed</c>), its tone (<c>on</c>, <c>off</c>, <c>alert</c>, <c>plain</c>,
/// <c>stale</c>) and the chip's own color for a lit or alert one, its group (a divider starts the next), and whether it has a sheet.
/// </summary>
public sealed record WebHomeTile(string Ref, string Glyph, string Name, string Value, string Note, string Action, string? Mark, string Tone, string? Color, int Group, bool Sheet);

/// <summary>
/// A scene the tab offers: its entity id, its whole name (the button's title, what a screen reader hears) and (2026-10-16) its label in its box,
/// the name without the box's in front.
/// </summary>
public sealed record WebHomeScene(string Id, string Name, string Label);

/// <summary>
/// A room on the Home tab (2026-10-16, the user's ask: the scenes' boxes became rooms): its key (the area's id, <c>device:&lt;id&gt;</c> or
/// <c>none</c>, stable across renames for the page's remembered folds), its switch's reference (<c>area:&lt;id&gt;</c>, a zone's
/// <c>entity:&lt;group light&gt;</c>, or none for a box with no lights), its name, whether its room is on the home bar (open by default), the
/// lights on of all (<c>3 of 5 on</c>), the switch's tone, mark, tint and state as a tile's, its devices' rows, and its scenes by name.
/// </summary>
public sealed record WebHomeRoom(string Key, string? Ref, string Name, bool OnBar, string? Value, string Tone, string? Mark, string? Color, bool? On, IReadOnlyList<WebHomeDevice> Devices, IReadOnlyList<WebHomeScene> Scenes);

/// <summary>
/// A device's row in a room (2026-10-16): its entity, glyph, name, state in words (a lit light's brightness after it), its chip's note, its quick
/// control (<c>switch</c>, <c>button</c> or <c>none</c>), a switch's state, the button's (or the switch's) action label and whether it asks first
/// (the action at index 0 of its sheet's), its mark, and its tone and tint as a tile's.
/// </summary>
/// <remarks><see cref="Short"/> (2026-10-17, the user's phone): the name without its box's in front ("Aura" in Living Room), as a scene's label; null when that changes nothing.</remarks>
public sealed record WebHomeDevice(string Entity, string Glyph, string Name, string State, string? Note, string Control, bool? On, string? Label, bool Ask, string? Mark, string Tone, string? Color, string? Short = null);

/// <summary>
/// The video playing, as the tab shows it: its state, the video, the clock, the sound, a playlist's place, a failure's sentence, and (2026-10-16)
/// where it plays, the PC's window or the Video tab.
/// </summary>
public sealed record WebHomeVideo(string State, string? Title, string? Author, double Position, double Duration, int Volume, bool Muted, int? Entry, int? Count, string? Failure, string? Where = null)
{
    /// <summary>A video file whose page can't set its volume (2026-11-13: an iPhone), so the card hides its quieter and louder.</summary>
    public bool FixedVolume { get; init; }
}

/// <summary>The PC's meters in whole percents, and the network's rates as the perf bar words them; each missing when the machine cannot read it.</summary>
public sealed record WebHomePc(int? Cpu, int? Ram, int? Gpu, int? Vram, string? Down, string? Up);

/// <summary>The model card: the model, its server, its window, whether it loads or works, and the usage figures.</summary>
public sealed record WebHomeModel(string Model, string Server, int? Context, bool Loading, bool Busy, WebUsage? Usage);

/// <summary>
/// What the Chat badge on the other tabs reads (2026-10-15): a reply running, the asks open, what the PC waits on, the theme's name, the files' tag;
/// the tabs on; and (2026-10-16) whether the Video tab is, and the banner's words while a video waits for it (<see cref="Watch"/>, null for none);
/// and the pane at the PC a message waits behind (2026-12-18), counted as what the PC waits on is.
/// </summary>
public sealed record WebPulse(bool Busy, int Asks, string? WaitingAtPc, string Theme, string Assets, bool ChatTab = true, bool HomeTab = true, bool ShoppingTab = true, bool YouTubeTab = false, string? Watch = null, string? ClosePane = null);

/// <summary>The Home tab's own words, the app's like every other.</summary>
public sealed record WebHomeWords(
    string ControlsOff,
    string Rooms,
    string Scenes,
    string AllLights,
    string Actions,
    string AskTheHouse,
    string Ask,
    string NowPlaying,
    string ThePc,
    string Model,
    string Yes,
    string No,
    string Close,
    string Loading,
    string Busy,
    string Window,
    string Down,
    string Up,
    string CameraRefresh,
    string CameraFetching,
    string SheetNotRead);

/// <summary>
/// A tile's sheet: a room's devices (its first row the room's all on and all off), or one device; the title and the state under it; and
/// (2026-10-27) whether it is a camera's whose still the page may ask for (<see cref="WebUiHost.CameraPath"/>).
/// </summary>
public sealed record WebHomeSheet(string Ref, string Title, string? State, IReadOnlyList<WebHomeSheetRow> Rows, bool Camera = false);

/// <summary>A camera's still for the Home tab's sheet (2026-10-27): its bytes, metadata stripped, and its media type.</summary>
public sealed record WebCameraPicture(byte[] Bytes, string MediaType);

/// <summary>A camera still's answer (2026-10-27): the picture, or the refusal the host turns into a status and a sentence.</summary>
public sealed record WebCameraAnswer(WebCameraPicture? Picture, WebReply? Refusal);

/// <summary>A row of a sheet: its entity (none for a room's own row), glyph, name, state, and the actions a tap offers.</summary>
public sealed record WebHomeSheetRow(string? Entity, string Glyph, string Name, string State, IReadOnlyList<WebHomeAction> Actions);

/// <summary>An action of a sheet's row: its index among the row's actions, its label, and whether it asks first.</summary>
public sealed record WebHomeAction(int Index, string Label, bool Ask);

/// <summary>A tile tapped; <see cref="Confirmed"/> once the page asked.</summary>
public sealed class WebHomeTapRequest
{
    public string? Ref { get; set; }

    public bool Confirmed { get; set; }
}

/// <summary>A sheet's action: the tile, the row's entity (none for a room's own row), the action's index and label (checked against now's), asked or not.</summary>
public sealed class WebHomeActRequest
{
    public string? Ref { get; set; }

    public string? Entity { get; set; }

    public int Index { get; set; }

    public string? Label { get; set; }

    public bool Confirmed { get; set; }
}

/// <summary>A scene to run.</summary>
public sealed class WebHomeSceneRequest
{
    public string? Id { get; set; }
}

/// <summary>A question for Home Assistant's Assist.</summary>
public sealed class WebHomeSayRequest
{
    public string? Text { get; set; }
}

/// <summary>The video remote: <c>play</c>, <c>pause</c>, <c>back</c>, <c>forward</c>, <c>quieter</c>, <c>louder</c>, <c>mute</c>, <c>unmute</c>, <c>previous</c>, <c>next</c>.</summary>
public sealed class WebHomeVideoRequest
{
    public string? Action { get; set; }
}

/// <summary>A choice of an ask: its id and its label, the PC's own wording.</summary>
public sealed record WebChoice(string Id, string Label);

/// <summary>One row of a pick card (later on 2026-10-14): a made-up id (<c>i0</c>, <c>i1</c>…), the row's words and a note under them.</summary>
public sealed record WebPickItem(string Id, string Label, string? Note = null);

/// <summary>
/// One <c>ask_user</c> question: the text, its short title, its kind (<c>single</c>, <c>multi</c> or <c>text</c>, 2026-11-24, the ask_user
/// plan), its options (none for text).
/// </summary>
public sealed record WebQuestion(string Question, string? Title, string Kind, IReadOnlyList<WebQuestionOption> Options);

/// <summary>An <c>ask_user</c> option (2026-11-24): its label, a one-sentence description (null for none), and the model's recommended mark.</summary>
public sealed record WebQuestionOption(string Label, string? Description, bool Recommended);

/// <summary>
/// An open ask as the page shows it: <see cref="Body"/> plain text, <see cref="Lines"/> a command or a statement in monospace,
/// <see cref="BodyHtml"/> a plan as HTML; <see cref="TextChoice"/> the choice that takes typed text (Refine); <see cref="Questions"/>
/// for <c>ask_user</c>, answered with <see cref="SubmitLabel"/>.
/// </summary>
public sealed record WebAskView(
    string Id,
    string Kind,
    string Title,
    string? Body,
    IReadOnlyList<string>? Lines,
    string? BodyHtml,
    IReadOnlyList<WebChoice> Choices,
    string? TextChoice,
    IReadOnlyList<WebQuestion>? Questions,
    string? SubmitLabel,
    IReadOnlyList<WebPickItem>? Items = null,
    string? Current = null,
    bool Live = false,
    string? Detail = null,
    string? DetailLabel = null);

/// <summary>
/// What the page's header and composer show: the profile and its two avatars, the model, whether a reply runs (Stop) or a model loads,
/// plan mode, the session's title, the phone's lines waiting, what the PC is waiting on, the app's version, and the page's own files' tag
/// (<see cref="WebUiAssets.Tag"/>: a page whose tag differs reloads itself). The tabs on; and (2026-10-16) the banner's words while a video
/// waits for a Video tab (<see cref="Watch"/>: the flag and the text in one, null for none). <see cref="UserLine"/> (2026-10-21, the
/// user's call: the page draws the user's lines as the terminal does) is <i>User line style</i>, resolved; empty reads as <c>bold</c>.
/// <see cref="BotChat"/> (2026-11-12): a botchat's ladder stands, so the status row offers ⏭️; <see cref="BotResume"/> (2026-11-14): a stopped one can
/// be carried on from the page, so it offers 👥 in that spot (the PC's 👥, the page's own resume not yet on its way). <see cref="VoiceListen"/> and <see cref="VoiceSpeak"/>
/// (2026-11-13, the webui-voice plan): 🎤's and 🔊's flag and words in one, as <see cref="Watch"/> is: null hides the button, <c>""</c> is ready, a
/// sentence dims it and says why. <see cref="ClosePane"/> (2026-12-18): the sentence naming the PC's open pane a message waits behind, null for none.
/// <see cref="Title"/> is what the PC's upper rule shows since 2026-12-26 (<i>Show name</i>, a slug as words, a botchat's cast), on the page's own.
/// <see cref="Folder"/> (2026-12-26, the user's ask): the working directory in force as the PC's bars show it, <c>~</c> for the user's folder; the
/// one path the page is sent. <see cref="Ghost"/> and <see cref="GhostCommands"/> (2026-12-26): the empty message box's text and the commands after
/// it, the page showing as many as fit; empty with <i>Input ghost</i> off. <see cref="Reasoning"/> and <see cref="ReasoningMark"/> (2026-12-27, the
/// user's ask): the level in force on the model and its disc (○ ◔ ◑ ◕ ●), the terminal's own; empty with no model. <see cref="Commands"/>: <i>WebUI ›
/// Commands</i> is on, so a tap on the level or the model's name opens its picker.
/// </summary>
public sealed record WebState(
    string Profile,
    string ModelAvatar,
    string UserAvatar,
    string Model,
    bool Busy,
    bool Loading,
    bool PlanMode,
    string Title,
    IReadOnlyList<string> Queued,
    string? WaitingAtPc,
    string Version,
    string Assets = "",
    string Theme = "",
    bool ChatTab = true,
    bool HomeTab = true,
    bool ShoppingTab = true,
    bool YouTubeTab = false,
    string? Watch = null,
    string? QueueHeld = null,
    string UserLine = "",
    bool BotChat = false,
    bool BotResume = false,
    string? VoiceListen = null,
    string? VoiceSpeak = null,
    string QueueTag = "",
    string FilesTag = "",
    string SessionsTag = "",
    string Private = "",
    string? ClosePane = null,
    string Folder = "",
    string Ghost = "",
    IReadOnlyList<string>? GhostCommands = null,
    string Reasoning = "",
    string ReasoningMark = "",
    bool Commands = false);

/// <summary>
/// What a page gets on (re)connecting: the transcript, the open asks, the state, the app's words the page shows of its own, the drafts held for
/// it, and the status row (2026-10-15). For one page's stream (2026-11-13, the webui-voice plan): <see cref="Page"/>, the id it is to use from now on
/// (a duplicated tab's fresh one), heard text held for its box, and its speaker's clips so far. <see cref="Listen"/> (2026-11-14, the review's #50):
/// the id of its listen still running at the app, null with none, so a page whose listen ended while its stream was down ends it too.
/// </summary>
/// <remarks>
/// <see cref="Chips"/> (2026-11-16, plan lucid-roaming-lantern #39): the page's held uploads, so a reloaded or returning page rebuilds its chip row;
/// <see cref="AttachMaxBytes"/> and <see cref="AttachMaxPixels"/> the upload's caps the page checks first (0: it doesn't); <see cref="AttachMaxHeld"/>
/// the chips a page may hold (2026-11-16, the review's #82: the server's count, 0 from an old app, where the page keeps its own 4).
/// </remarks>
public sealed record WebSnapshot(IReadOnlyList<WebEntry> Entries, IReadOnlyList<WebAskView> Asks, WebState State, WebWords? Words = null, IReadOnlyList<string>? Drafts = null, WebStatus? Status = null, WebStrip? Strip = null, WebPoint? Point = null,
    string? Page = null, WebHeard? Heard = null, WebSpeaking? Speaking = null, string? Listen = null, IReadOnlyList<WebChip>? Chips = null, long AttachMaxBytes = 0, long AttachMaxPixels = 0, int AttachMaxHeld = 0, WebFavoriteMarks? Favorites = null);

/// <summary>
/// The PC's picture strip as the page's drawer shows it (later on 2026-10-15): its ComfyUI pictures newest first and the one the PC has
/// highlighted. Always whole, so an event sent twice or out of order with the snapshot changes nothing.
/// </summary>
public sealed record WebStrip(IReadOnlyList<WebPicture> Pictures, int? Selected);

/// <summary>
/// The page's status row (2026-10-15): the PC's spinner label (the turn's stage, a fun verb, a tool, a load), the milliseconds since it started
/// and since its step did (the step only while the PC shows that clock), and the usage figures, every one optional. The page runs the clocks
/// itself from the moment the event lands.
/// </summary>
/// <remarks><see cref="Learning"/> (2026-10-17, the user's ask): a reflection runs, the PC's strip 🧠; the page shows its own, two taps cancel it.</remarks>
/// <remarks><c>Loop</c> (2026-10-18): a running Ralph loop's strip, <c>🔁 step 4/9 · pass 6</c>; null while none runs.</remarks>
public sealed record WebStatus(string? Label, long? ElapsedMs, long? StepMs, WebUsage? Usage, bool Learning = false, string? Loop = null);

/// <summary>The usage figures apart (2026-10-15, <c>UsageText.HintParts</c>): the tokens in use, the share, the speed; a narrow phone drops the first, then the last.</summary>
public sealed record WebUsage(string Tokens, string? Percent, string? Speed);

/// <summary>
/// The full <c>/usage</c> figures for the page's card (2026-10-15; a meter and tiles since 2026-10-16, the user's ask: the lines in a text box
/// read as amateurish): the PC pane's own title, the context (null while nothing is known of it), the PC pane's sections in its order, and
/// <see cref="Empty"/> while nothing was counted. Built from <c>UsageText.Sections</c>, the pane's own source.
/// </summary>
public sealed record WebUsageCard(string Title, WebUsageContext? Context, IReadOnlyList<WebUsageSection> Sections, string? Empty);

/// <summary>
/// The card's meter (2026-10-16): its heading, the tokens in use and the window as the status row writes them (<c>38.4k</c>), the share
/// (past 100 after a server-side trim), and where the window's size came from (or <c>unknown</c>).
/// </summary>
public sealed record WebUsageContext(string Heading, string? InUse, string? Window, int? Percent, string Source);

/// <summary>One of the card's tiles (2026-10-16): the pane's section heading, its note, its rows.</summary>
public sealed record WebUsageSection(string Heading, string Note, IReadOnlyList<WebUsageRow> Rows);

/// <summary>A tile's row (2026-10-16): the pane's label and value, as the PC shows them.</summary>
public sealed record WebUsageRow(string Label, string Value);

/// <summary>
/// The words the page puts on its own (later on 2026-10-14), the app's like every other: a picture's fallbacks (after the file's name alone),
/// the overlay's link, a refused command's two offers (<see cref="UseLine"/> before the line), and a draft filled by a command with its undo.
/// </summary>
public sealed record WebWords(string PictureGone, string PictureTooLarge, string OpenOriginal, string SendAsMessage = "", string UseLine = "", string DraftFilled = "", string Undo = "", string Working = "", string Close = "", string NoReply = "", string ThinkingLive = "", string Gone = "",
    string ClearDraft = "", string DraftCleared = "", string ExpandAll = "", string CollapseAll = "", string ToTop = "", string ToBottom = "", string StripButton = "", string StripOne = "", string StripMany = "", string CloseStrip = "",
    string Live = "", string LiveLabel = "", string DeletePicture = "", string DeleteArmed = "",
    string PromptsNone = "", string PromptsSend = "", string PromptsToDraft = "", string Filter = "",
    string PromptsTab = "", string MemoryTab = "", string HistoryTab = "", string MemoryNone = "", string HistoryNone = "", string SaveDraft = "",
    string DraftEmpty = "", string DeleteRow = "", string DeleteRowArmed = "", string ClearAll = "", string ClearAllArmed = "", string MemoryOff = "",
    string MemoryModeOff = "",
    string BotCheckHint = "", string BotCheckPicture = "", string BotCheckZoom = "", string BotCheckScrollUp = "", string BotCheckScrollDown = "",
    string BotCheckTypeHere = "", string BotCheckSend = "", string BotCheckEnter = "", string BotCheckBackspace = "", string BotCheckTab = "",
    string BotCheckStalled = "",
    string LearnCancel = "", string LearnCancelArmed = "", string Resume = "",
    string MemoryEdit = "", string MemoryEditSave = "", string MemoryEditCancel = "", string MemoryTurnOff = "", string MemoryTurnOn = "",
    string Skip = "",
    string BotResume = "",
    string VoiceMic = "", string VoiceListening = "", string VoiceTranscribing = "", string VoiceCancel = "", string VoiceSpeakOn = "", string VoiceSpeakOff = "",
    string VoiceHeardNothing = "", string VoiceNeedsHttps = "", string VoiceMicRefused = "", string VoiceFailed = "",
    string ManageButton = "", string CloseManage = "", string SessionsTab = "", string FilesTab = "", string QueueTab = "",
    string QueueNone = "", string QueueAtPc = "", string QueueFromPage = "", string QueueSendNow = "", string QueueModeLabel = "",
    string QueueCancelLabel = "", string RemoveRow = "", string RemoveRowArmed = "", string QueueChordLine = "",
    string SessionsNone = "", string SessionsNoMatch = "", string SessionsFilter = "", string SessionsFound = "", string SessionsArmed = "",
    string SessionsCurrent = "", string SessionsHere = "", string SessionsBusy = "", string SessionsLoading = "", string SessionsNotSaved = "",
    string FilesNone = "", string FilesTrimmed = "", string FilesHint = "",
    string AttachButton = "", string AttachRemove = "", string AttachWaiting = "", string AttachTooBig = "", string AttachRoom = "", string AttachStopped = "",
    string AttachLeftOut = "", string AttachPdf = "", string ManageReadFailed = "",
    string MemoryHere = "", string MemoryElsewhere = "", string SessionsNoneHere = "",
    string AskRecommended = "", string AskTyped = "", string AskAnswered = "", string AskDecline = "", string AskDeclineNote = "", string AskSend = "",
    string PrivateTitle = "",
    string ReasoningTitle = "", string TapToChange = "", string QueuedMore = "");

/// <summary>
/// The Queue panel (⏳ in the draft's bar since 2026-12-27; a sheet's tab until then) (2026-11-16, plan lucid-roaming-lantern #42): the PC's queued lines (<see cref="Pc"/>, the <c>/queue</c> pane's), the
/// pages' own waiting lines (<see cref="Page"/>: the session's and the ones pended at the screen), the saved <i>Queue mode</i> and <i>Queue cancel
/// mode</i> words as the PC pane's buttons show them, every word of each (<see cref="Modes"/>, <see cref="CancelModes"/>: spelled in one place, the
/// app's), whether a cancel holds the queue (<i>Resume</i> offered) and whether ➤ <i>Send now</i> is (the mode in force's rule).
/// </summary>
public sealed record WebQueueView(IReadOnlyList<WebQueuePcLine> Pc, IReadOnlyList<WebQueueLine> Page, string Mode, string CancelMode, bool Held, bool SendOffered,
    IReadOnlyList<string> Modes, IReadOnlyList<string> CancelModes);

/// <summary>
/// A line of the PC's queue: the queue's number for it (what a remove names; its place and label until later on 2026-12-26, the last-10 review's #89:
/// photos sent without a word share a label, so a shifted queue lost another one), its label, its pictures, PDFs included;
/// <see cref="Removable"/> false for one already sent now and waiting behind the reply (2026-11-16, the review's #114: listed, no ✕).
/// <see cref="FromPage"/> true for a page's message waiting there under <i>Queue mode</i> manual (2026-12-26), marked 📱; its ✕ gives it back.
/// </summary>
public sealed record WebQueuePcLine(long Id, string Label, int Pictures, bool Removable = true, bool FromPage = false);

/// <summary>
/// A page's line waiting (2026-11-16, #42): the session's own key for it (never reused, so a stale ✕ names nothing), its text, whether it is a
/// chord (a 👥 or a resume waiting: never handed back, shown without ✕) and its attachments' count (0 until #39 gives lines attachments).
/// </summary>
public sealed record WebQueueLine(long Key, string Text, bool Chord, int Pictures = 0);

/// <summary>
/// A ✕ on the Queue panel (2026-11-16, #42): <see cref="Key"/> names a page's line, <see cref="Id"/> a line of the PC's queue
/// (<see cref="WebQueuePcLine.Id"/>), looked for in the queue now. One or the other: both or neither doesn't read (<see cref="WellFormed"/>).
/// </summary>
public sealed record WebQueueRemoveRequest(long? Id = null, long? Key = null)
{
    /// <summary>Exactly one form: a key alone, or an id alone.</summary>
    public static bool WellFormed(WebQueueRemoveRequest request) => request is not null && request.Key is null != request.Id is null;
}

/// <summary>The Queue panel's mode choices (2026-11-16, #42): <c>{mode}</c> to <c>/api/queue/mode</c>, <c>{cancel}</c> to <c>/api/queue/cancel</c>, each the setting's word.</summary>
public sealed record WebQueueModeRequest(string? Mode = null, string? Cancel = null);

/// <summary>
/// The 🗂️ sheet's Sessions tab (2026-11-16, plan lucid-roaming-lantern #40): the loaded profile's name (a resume names it back), the 50 newest
/// sessions, or with a filter the title and model matches across every session; past three letters <see cref="Found"/>, the full-text hits not
/// among them. <see cref="ResumeOffered"/> and its <see cref="Note"/> follow the page's command rule; <see cref="NotSaved"/>: Session logging off.
/// </summary>
public sealed record WebSessionsView(string Profile, IReadOnlyList<WebSessionRow> Rows, IReadOnlyList<WebSessionRow> Found, bool ResumeOffered, string? Note = null, bool NotSaved = false);

/// <summary>A session's row: its id, title (no saved paths), when it last moved and its turns as the PC's pane reads them, its model's label; the current one marked; a hit's snippet.</summary>
public sealed record WebSessionRow(long Id, string Title, string When, string Turns, string Model, bool Current, IReadOnlyList<WebSnippetPart>? Snippet = null, bool Here = false);

/// <summary>A piece of a hit's snippet: its text, and whether it is what matched (a <c>&lt;mark&gt;</c> on the page).</summary>
public sealed record WebSnippetPart(string Text, bool Match = false);

/// <summary>The Sessions tab's resume: the session and the profile the tab was read from.</summary>
public sealed record WebSessionResume(long Id = 0, string? Profile = null);

/// <summary>
/// The 🗂️ sheet's Files tab (2026-11-16, plan lucid-roaming-lantern #41): the files the model made in this conversation that are still there,
/// newest first; <see cref="Trimmed"/> when older ones went past the list's 200.
/// </summary>
public sealed record WebFilesView(IReadOnlyList<WebFileRow> Rows, bool Trimmed = false);

/// <summary>
/// A made file's row: its name, its folder relative to its root (<c>out/sub</c>, an images folder's under <c>images/</c>, joined with <c>/</c>; the PC's
/// full paths never sent), its size as the file tools write it, its kind and glyph, and the url the server built (the page never assembles one).
/// </summary>
public sealed record WebFileRow(string Name, string Folder, string Size, string Kind, string Glyph, string Url);

/// <summary>
/// The page's saved prompts, the sheet's 📣 tab (later on 2026-10-15): the profile's prompts, numbered as at the PC. The title went on
/// 2026-10-16, when the sheet took tabs that carry the names.
/// </summary>
public sealed record WebPrompts(IReadOnlyList<WebPrompt> Items);

/// <summary>One saved prompt: its number at the PC (from 1, the user's order), its text, and its id (2026-10-16, what a delete names).</summary>
public sealed record WebPrompt(int Number, string Text, string Id);

/// <summary>
/// The sheet's 💾 tab (2026-10-16): the profile's memories in the PC pane's order, and whether <i>Memory mode</i> is off (the tab says so;
/// a save still saves, 2026-11-20). <see cref="MaxChars"/> (2026-10-18) is the longest text a memory keeps, the editor's cap (0: none known).
/// </summary>
public sealed record WebMemories(IReadOnlyList<WebMemory> Items, bool ModeOff, int MaxChars = 0);

/// <summary>
/// One memory on the page: its text, and whether it is turned off (kept, but the model doesn't see it). <paramref name="Scoped"/> and
/// <paramref name="Here"/> (2026-11-21, feature idea #6): saved for one folder, and that folder the PC's current one; never another folder's path,
/// which the page isn't sent.
/// </summary>
public sealed record WebMemory(string Text, bool Off, bool Scoped = false, bool Here = false);

/// <summary>The profile's message history for the page (2026-10-16): its lines oldest first, the PC's drafts set aside and paste tokens left out.</summary>
public sealed record WebHistory(IReadOnlyList<string> Lines);

/// <summary>The open asks, whole (an <c>asks</c> event).</summary>
public sealed record WebAsks(IReadOnlyList<WebAskView> Asks);

/// <summary>A shopping line: its id, its text (<c>ShoppingText.Line</c> without the note), the note, a guessed place, ticked.</summary>
public sealed record WebShopItem(long Id, string Text, string Note, bool Guess, bool Checked)
{
    /// <summary>The line's name alone (2026-10-16, the line's sheet: its title and the rename box).</summary>
    public string? Name { get; init; }

    /// <summary>The line's quantity (2026-10-16, the sheet's − qty +).</summary>
    public int Qty { get; init; }
}

/// <summary>A heading of the list and its lines.</summary>
public sealed record WebShopGroup(string Heading, IReadOnlyList<WebShopItem> Items);

/// <summary>
/// The shopping list as the page shows it: how much is left to get for the page's header (2026-12-27, the user's ask: the store and the counts over
/// the list until then), a sentence instead of the list when there is none, the groups in the store's walk, then the ticked lines under <see cref="TickedHeading"/>. Every word the app's own. <see cref="Assets"/>
/// (2026-10-15) is the files' tag, so the shopping page reloads itself after an upgrade as the chat does.
/// </summary>
public sealed record WebShopping(string Header, string? Note, IReadOnlyList<WebShopGroup> Groups, string TickedHeading, IReadOnlyList<WebShopItem> Ticked, string GuessMark, string Assets = "")
{
    /// <summary>The stores by name (2026-10-15, the page's store picker), none while the list is unavailable.</summary>
    public IReadOnlyList<WebShopStore>? Stores { get; init; }

    /// <summary>The active store's id, or none.</summary>
    public long? Active { get; init; }

    /// <summary>The picker's label.</summary>
    public string? StoreLabel { get; init; }

    /// <summary>
    /// The list can be changed (2026-10-16, the list's own controls): false on the unavailable list, when the page hides the add line, 🕘 and the
    /// buttons under the list and every post is refused. An empty but available list is writable: an empty list is when adding matters most.
    /// </summary>
    public bool Writable { get; init; }

    /// <summary>A line is still open (2026-10-16): the page offers Tick all, else Untick all.</summary>
    public bool AnyOpen { get; init; }

    /// <summary>The page's words for the list's controls (2026-10-16), the page having none of its own.</summary>
    public WebShopWords? Words { get; init; }
}

/// <summary>A store the page's picker offers (2026-10-15): its id and its name.</summary>
public sealed record WebShopStore(long Id, string Name);

/// <summary>
/// The Shopping tab's words for the list's controls (2026-10-16, <see cref="WebUiText.ShopWords"/>): the add line's placeholder and its +, the
/// 🕘 past items and their sheet (title, filter, no-match line with <c>{0}</c> the filter, the forget 🗑️ and its armed words), Tick all / Untick all,
/// Clear ticked, its armed sentence for a screen reader and the two words it shows then (2026-12-27), a row's › (<c>{0}</c> the line's name), the line's sheet (− and + quantity labels, the quantity's
/// name, rename and Save, the remove 🗑️ and its armed form, ⌖ place), the place sheet (its filter and the forget row's armed form; 2026-11-06), the
/// sheets' close, the sentence for a line gone while its sheet was open (<see cref="WebUiText.NoSuchItem"/>), and those for places or past items that
/// could not be read. The sheets take <c>ShoppingText</c>'s button words, the spacing that Windows Terminal's two-cell glyphs need collapsed; the
/// list's own are the page's, words alone (2026-12-27, the user's pick).
/// </summary>
public sealed record WebShopWords(
    string AddPlaceholder,
    string Add,
    string Past,
    string PastTitle,
    string Filter,
    string NoMatch,
    string Forget,
    string ForgetArmed,
    string TickAll,
    string UntickAll,
    string Clear,
    string ClearArmed,
    string Options,
    string Less,
    string More,
    string Quantity,
    string Rename,
    string Save,
    string Remove,
    string RemoveArmed,
    string Close,
    string Gone,
    string Place,
    string PlaceFilter,
    string ForgetPlace,
    string ForgetPlaceArmed,
    string PlaceFailed,
    string PastFailed,
    string ClearAgain);

/// <summary>
/// What was bought before and is not on the list now (2026-10-16, the 🕘 sheet), the most often first, and the caption the PC's add page
/// shows over them (or its sentence for none).
/// </summary>
public sealed record WebBought(IReadOnlyList<WebBoughtItem> Items, string Caption);

/// <summary>A past item: its id, its row as the PC's add page reads it (name, last quantity, how often, when last), its name and last quantity.</summary>
public sealed record WebBoughtItem(long Id, string Text, string Name, int Qty);

/// <summary>
/// The ⌖ place sheet for a line (2026-11-06, the user's ask: what the PC's picker offers): its title, the store it is walked through (the post names it
/// back, so a store switched mid-pick is refused), the places in the PC's order, the row the line is on now (-1: none), whether "forget where it is"
/// applies, and the note that stands in for the rows with no store or no layout. A location or a section's name can come from the model or a store's
/// documents: the page puts it in as text.
/// </summary>
public sealed record WebShopPlaces(string Title, long? Store, IReadOnlyList<WebShopPlaceChoice> Choices, int Current, bool CanForget, string? Note);

/// <summary>A row of the ⌖ place sheet (2026-11-06): its label and the one id it stands for, a location's or a section's alone.</summary>
public sealed record WebShopPlaceChoice(string Label, long? Location, long? Section);

/// <summary>⌖ place's post (2026-11-06): the line, the store the sheet showed, and exactly one of a location, a section or forget.</summary>
public sealed class WebShopPlace
{
    public long Id { get; set; }

    public long Store { get; set; }

    public long? Location { get; set; }

    public long? Section { get; set; }

    public bool Forget { get; set; }
}

/// <summary>A line or a past item named by its id (2026-10-16): re-add, forget, remove.</summary>
public sealed class WebShopId
{
    public long Id { get; set; }
}

/// <summary>A line's quantity, absolute (2026-10-16: the page's −/+ taps post once they stop; a repeat changes nothing).</summary>
public sealed class WebShopQuantity
{
    public long Id { get; set; }

    public int Qty { get; set; }
}

/// <summary>A line renamed (2026-10-16).</summary>
public sealed class WebShopRename
{
    public long Id { get; set; }

    public string? Name { get; set; }
}

/// <summary>Every line ticked (<see cref="On"/>) or unticked (2026-10-16), explicit.</summary>
public sealed class WebShopCheckAll
{
    public bool On { get; set; }
}

/// <summary>A sign-in pasted on the page (2026-10-15): the whole link or the bare token.</summary>
public sealed class WebSignInRequest
{
    public string? Link { get; set; }
}

/// <summary>The store the page picked (2026-10-15).</summary>
public sealed class WebStoreRequest
{
    public long Id { get; set; }
}

// ── The Video tab (2026-10-16) ─────────────────────────────────────────

/// <summary>
/// The Video tab's words, made on the server (<see cref="WebUiText.VideoWords"/>), with (later on 2026-10-16) the saved list's
/// (<see cref="Saved"/>), and (2026-10-20, the user's ask) the fill-the-window button's two labels: <see cref="Windowed"/> in the normal
/// layout, <see cref="ExitWindowed"/> while the video fills the browser's window. The label says the state, so the page sets no
/// <c>aria-pressed</c> on top (a toggle whose name also flips reads twice).
/// </summary>
public sealed record WebVideoWords(string Waiting, string PlayHere, string TapForSound, string TapToStart, string Idle, string Loading, string Failed, string Closed)
{
    public WebSavedWords? Saved { get; init; }

    public string Windowed { get; init; } = "";

    public string ExitWindowed { get; init; } = "";

    /// <summary>A video file's words (2026-11-12, the video-files plan): the tag beside its name, and why one doesn't play.</summary>
    public WebFileWords? Files { get; init; }

    /// <summary>The chapters list's caption under the player (2026-12-07, feature idea #52).</summary>
    public string Chapters { get; init; } = "";
}

/// <summary>
/// The Video tab's words for a video file from the PC (2026-11-12): the header's tag, a file the browser can't play (its format, a read
/// that failed), one with sound but no picture, and one moved or deleted. (One refused over Tailscale Funnel went with its setting,
/// 2026-11-14: video files play over Funnel too.)
/// </summary>
public sealed record WebFileWords(string Tag, string Failed, string NoPicture, string Gone);

/// <summary>
/// The saved list's words on the Video tab (later on 2026-10-16): the filter's no-match line (<c>{0}</c> the filter; its placeholder comes with the
/// list, counted, since 2026-12-27), the row's details toggle, the moves, the two-tap delete and clear all (each with its armed words, clear all's a
/// sentence for a screen reader and the two words shown), the save button's two faces, the line
/// while titles are looked up, the playlist's save button's two faces (2026-11-08), and the mark before a saved playlist's title (the PC's
/// <c>YouTubeText.PlaylistMark</c>, one home for it; 2026-11-08, the review), and a row's watched, not watched and rewind buttons (2027-01-01).
/// </summary>
public sealed record WebSavedWords(
    string NoMatch,
    string Details,
    string MoveUp,
    string MoveDown,
    string MoveTop,
    string MoveBottom,
    string Delete,
    string DeleteArmed,
    string ClearAll,
    string ClearArmed,
    string ClearAgain,
    string SavePlaying,
    string Saved,
    string Looking,
    string SaveList,
    string ListSaved,
    string PlaylistMark,
    string Watched,
    string NotWatched,
    string Rewind);

/// <summary>
/// The Video tab's saved list (later on 2026-10-16, the user's ask: <c>/youtube list</c> under the player): the videos in the user's order, the
/// filter's words with their count (2026-12-27; a caption over the list until then), the empty list's sentence, whether titles are being looked up, and the video the player has open (null for none).
/// </summary>
public sealed record WebSavedVideos(IReadOnlyList<WebSavedVideo> Items, string Filter, string Empty, bool Looking, WebSavedPlaying? Playing);

/// <summary>
/// One saved video: its id (every post names it; the page builds its thumbnail from it), title and channel (null until known), where it was
/// left, whether it was watched to its end, and the PC pane's footer as two lines (in the PC's time zone). A saved playlist (2026-11-08)
/// says so (<see cref="Playlist"/>), its thumbnail the video of the entry it was left on, else the list's own thumbnail video (<see cref="Thumb"/>;
/// null for neither known, the page then draws a ▤ tile). A video's thumbnail is still built from its id. <see cref="Done"/> (2027-01-01) is the
/// dim row's, <c>YouTubeText.Done</c>: watched and not being watched again; <see cref="Watched"/> only names the button.
/// </summary>
public sealed record WebSavedVideo(string Id, string? Title, string? Channel, string Place, bool Watched, string Heading, string Details, bool Playlist = false, string? Thumb = null, bool Done = false);

/// <summary>
/// The video the player has open, and whether it is saved (the ☆/★); the playlist it plays in, and whether that is saved (2026-11-08, the
/// playlist's ☆ list).
/// </summary>
public sealed record WebSavedPlaying(string Id, string? Title, bool Saved, string? PlaylistId = null, bool ListSaved = false);

/// <summary>A saved video played on the tapping page (later on 2026-10-16): that page's id and the video's.</summary>
public sealed class WebSavedPlay
{
    public string? Page { get; set; }

    public string? Id { get; set; }
}

/// <summary>
/// An input from a bot check card's live view (2026-10-17): the ask it was sent from, its kind (<c>tap</c>, <c>down</c>, <c>up</c>, <c>scroll</c>,
/// <c>text</c>, <c>key</c>), the place as fractions of the picture, a scroll's distance in CSS pixels, a text, a key's name.
/// </summary>
public sealed class WebBotCheckInput
{
    public string? AskId { get; set; }

    public string? Kind { get; set; }

    public double X { get; set; }

    public double Y { get; set; }

    public double DeltaY { get; set; }

    public string? Text { get; set; }

    public string? Key { get; set; }
}

/// <summary>A picture of the Browser window for a bot check card (2026-10-17): the JPEG and its tag (the ETag the page sends back).</summary>
public sealed record WebBotCheckFrame(byte[] Jpeg, string Tag);

/// <summary>A saved video named by its id (later on 2026-10-16): the remove.</summary>
public sealed class WebSavedId
{
    public string? Id { get; set; }
}

/// <summary>A saved video marked (2027-01-01): <c>watched</c>, <c>unwatched</c>, or <c>start</c> for its place back at the start.</summary>
public sealed class WebSavedMark
{
    public string? Id { get; set; }

    public string? To { get; set; }
}

/// <summary>A saved video moved (later on 2026-10-16): <c>up</c>, <c>down</c>, <c>top</c> or <c>bottom</c>, so no extreme numbers go over JSON.</summary>
public sealed class WebSavedMove
{
    public string? Id { get; set; }

    public string? To { get; set; }
}

/// <summary>
/// The Resume offer (2026-10-16): the last video or playlist, the entry, where to start (the saved videos' rewind applied) and the button's
/// ready words.
/// </summary>
public sealed record WebVideoResume(string? VideoId, string? PlaylistId, int? Entry, double Start, string Label)
{
    /// <summary>A video file's token (2026-11-12, the video-files plan), with <see cref="Src"/> and <see cref="Name"/>: the page builds the file's load from them.</summary>
    public string? File { get; init; }

    /// <summary>The file's address on the Web UI (<c>/api/youtube/file/{token}/{name}</c>).</summary>
    public string? Src { get; init; }

    /// <summary>The file's name, the header's title.</summary>
    public string? Name { get; init; }

    /// <summary>A file's volume when it was left (2026-11-13), which the page's own load applies; null for YouTube, whose player keeps its own.</summary>
    public int? Volume { get; init; }

    /// <summary>A file's mute when it was left; null for YouTube.</summary>
    public bool? Muted { get; init; }
}

/// <summary>
/// A YouTube stream's first event: the page id to use from now on (a duplicated tab gets a fresh one), the tab's words, whether this page plays
/// (else it waits, with Play here), the Resume offer, how long the page waits for YouTube's player script before it reports a failure, and
/// (later on 2026-10-16) <see cref="Play"/>: a Play here took the video with it, so the page resumes the offer by itself. <see cref="Open"/>
/// (2026-12-26, the last-10 review's #77): the app has a video open on the Video tab, so a page back after a long gap knows whether the one it
/// still plays is followed; when not, it hands it back with its Resume, or stops.
/// </summary>
public sealed record WebVideoHello(string Page, WebVideoWords Words, bool Owner, WebVideoResume? Resume, int ApiWaitMs, bool Play = false, bool Open = false);

/// <summary>A YouTube page in view or not (later on 2026-10-16): <c>POST /api/youtube/seen</c>, on every change and every reconnect.</summary>
public sealed class WebVideoSeen
{
    public string? Page { get; set; }

    public bool Visible { get; set; }
}

/// <summary>A <c>chapters</c> event (2026-12-07, feature idea #52): the loaded YouTube video's chapters; the page drops a list for another id.</summary>
public sealed record WebVideoChapters(string VideoId, IReadOnlyList<WebVideoChapter> Chapters);

/// <summary>One chapter: its number from 1, its start in seconds, its title (the owner's words, set as text by the page).</summary>
public sealed record WebVideoChapter(int Number, double Start, string Title);

/// <summary>An <c>owner</c> event: this page plays now (or waits), with the Resume offer a promoted page draws.</summary>
public sealed record WebVideoOwner(bool Owner, WebVideoResume? Resume);

/// <summary>A report from the Video tab's player: the page's id and its message, the PC page's own JSON as a string inside this one.</summary>
public sealed class WebVideoReport
{
    public string? Page { get; set; }

    public string? Message { get; set; }
}

/// <summary>The source-generated serializer for the Web UI's wire shapes (reflection is off under NativeAOT).</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(WebSendRequest))]
[JsonSerializable(typeof(WebAnswerRequest))]
[JsonSerializable(typeof(WebCheckRequest))]
[JsonSerializable(typeof(WebStoreRequest))]
[JsonSerializable(typeof(WebSignInRequest))]
[JsonSerializable(typeof(WebHome))]
[JsonSerializable(typeof(WebHomeRoom))]
[JsonSerializable(typeof(WebHomeSheet))]
[JsonSerializable(typeof(WebHomeTapRequest))]
[JsonSerializable(typeof(WebHomeActRequest))]
[JsonSerializable(typeof(WebHomeSceneRequest))]
[JsonSerializable(typeof(WebHomeSayRequest))]
[JsonSerializable(typeof(WebHomeVideoRequest))]
[JsonSerializable(typeof(WebPulse))]
[JsonSerializable(typeof(WebResult))]
[JsonSerializable(typeof(WebEntry))]
[JsonSerializable(typeof(WebDelta))]
[JsonSerializable(typeof(WebPicture))]
[JsonSerializable(typeof(WebPickItem))]
[JsonSerializable(typeof(WebCompleteRequest))]
[JsonSerializable(typeof(WebCompletion))]
[JsonSerializable(typeof(WebCompletionItem))]
[JsonSerializable(typeof(WebRemoved))]
[JsonSerializable(typeof(WebEnd))]
[JsonSerializable(typeof(WebDiff))]
[JsonSerializable(typeof(WebReplaced))]
[JsonSerializable(typeof(WebTextBack))]
[JsonSerializable(typeof(WebState))]
[JsonSerializable(typeof(WebSnapshot))]
[JsonSerializable(typeof(WebStrip))]
[JsonSerializable(typeof(WebPoint))]
[JsonSerializable(typeof(WebPictureDelete))]
[JsonSerializable(typeof(WebFavoriteToggle))]
[JsonSerializable(typeof(WebFavoriteCategory))]
[JsonSerializable(typeof(WebFavoritesAttach))]
[JsonSerializable(typeof(WebFavoritesClear))]
[JsonSerializable(typeof(WebFavoritesView))]
[JsonSerializable(typeof(WebFavoriteMarks))]
[JsonSerializable(typeof(WebStripSelect))]
[JsonSerializable(typeof(WebWords))]
[JsonSerializable(typeof(WebStatus))]
[JsonSerializable(typeof(WebUsageCard))]
[JsonSerializable(typeof(WebPrompts))]
[JsonSerializable(typeof(WebTextBody))]
[JsonSerializable(typeof(WebPromptDelete))]
[JsonSerializable(typeof(WebMemoryEdit))]
[JsonSerializable(typeof(WebMemoryToggle))]
[JsonSerializable(typeof(WebMemories))]
[JsonSerializable(typeof(WebHistory))]
[JsonSerializable(typeof(WebAsks))]
[JsonSerializable(typeof(WebShopping))]
[JsonSerializable(typeof(WebShopWords))]
[JsonSerializable(typeof(WebBought))]
[JsonSerializable(typeof(WebBoughtItem))]
[JsonSerializable(typeof(WebShopId))]
[JsonSerializable(typeof(WebShopQuantity))]
[JsonSerializable(typeof(WebShopRename))]
[JsonSerializable(typeof(WebShopCheckAll))]
[JsonSerializable(typeof(WebShopPlaces))]
[JsonSerializable(typeof(WebShopPlaceChoice))]
[JsonSerializable(typeof(WebShopPlace))]
[JsonSerializable(typeof(WebVideoHello))]
[JsonSerializable(typeof(WebVideoWords))]
[JsonSerializable(typeof(WebVideoSeen))]
[JsonSerializable(typeof(WebSavedWords))]
[JsonSerializable(typeof(WebSavedVideos))]
[JsonSerializable(typeof(WebSavedVideo))]
[JsonSerializable(typeof(WebSavedPlaying))]
[JsonSerializable(typeof(WebSavedPlay))]
[JsonSerializable(typeof(WebSavedId))]
[JsonSerializable(typeof(WebBotCheckInput))]
[JsonSerializable(typeof(WebSavedMove))]
[JsonSerializable(typeof(WebSavedMark))]
[JsonSerializable(typeof(WebVideoResume))]
[JsonSerializable(typeof(WebVideoOwner))]
[JsonSerializable(typeof(WebVideoChapters))]
[JsonSerializable(typeof(WebVideoReport))]
[JsonSerializable(typeof(WebVoiceStart))]
[JsonSerializable(typeof(WebBotResume))]
[JsonSerializable(typeof(WebPickerRequest))]
[JsonSerializable(typeof(WebVoiceChunk))]
[JsonSerializable(typeof(WebVoiceEnd))]
[JsonSerializable(typeof(WebVoiceSpeak))]
[JsonSerializable(typeof(WebVoicePlayed))]
[JsonSerializable(typeof(WebVoicePhase))]
[JsonSerializable(typeof(WebVoiceClip))]
[JsonSerializable(typeof(WebVoiceStopped))]
[JsonSerializable(typeof(WebHeard))]
[JsonSerializable(typeof(WebSpeaking))]
[JsonSerializable(typeof(WebQueueView))]
[JsonSerializable(typeof(WebQueuePcLine))]
[JsonSerializable(typeof(WebQueueLine))]
[JsonSerializable(typeof(WebQueueRemoveRequest))]
[JsonSerializable(typeof(WebQueueModeRequest))]
[JsonSerializable(typeof(WebSessionsView))]
[JsonSerializable(typeof(WebSessionRow))]
[JsonSerializable(typeof(WebSnippetPart))]
[JsonSerializable(typeof(WebSessionResume))]
[JsonSerializable(typeof(WebFilesView))]
[JsonSerializable(typeof(WebAttachForget))]
[JsonSerializable(typeof(WebChips))]
[JsonSerializable(typeof(WebAttachResult))]
public sealed partial class WebUiJsonContext : JsonSerializerContext;

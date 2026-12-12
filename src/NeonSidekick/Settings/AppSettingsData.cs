namespace NeonSidekick.Settings;

/// <summary>
/// Everything the user can change, as one flat object with one concrete property per knob and a
/// default on every one.
///
/// <para><b>Not a <c>Dictionary&lt;string, object&gt;</c>.</b> Source-generated JSON needs concrete
/// types; a dictionary of boxed values is the reflection path NativeAOT turns off. It would
/// compile, pass under the JIT, and throw in the published binary.</para>
///
/// <para><b>The key is the label (2026-09-17, the user's call):</b> the tab's prefix as the row shows
/// it (<c>Llm</c>, <c>Tts</c>, <c>Stt</c>, <c>Ask</c>, <c>File</c>/<c>Tree</c>, <c>Web</c>,
/// <c>Skill</c>/<c>Reflection</c>, <c>Session</c>, <c>GitLib</c> for the GitLib tab (<c>GitNative</c> 2026-09-21 to 2026-09-30); none on Chat) and the label's words, no <c>Enabled</c> suffix on a
/// switch; a relabelled row is renamed with it. <see cref="SchemaVersion"/> first, then the five
/// <c>/settings</c> tabs' blocks in the tabs' order, then the <c>/skills</c> pane's Options tab (Skills),
/// then the <c>/tools</c> pane's (Tools, Ask, Files, Git, Shell, Web — the strip's order until 2026-09-21, when it became
/// Web, Files, Shell, Ask, Git (native), the user's order; the blocks stayed put) —,
/// then the <c>/mcp</c> pane's (MCP, 2026-09-20), alphabetical within — the file reads like the four
/// panes; a new field goes into its block, with a default, and into <c>AppSettings.Copy</c>. Two keys
/// are not settings rows: <see cref="ToolsDisabled"/>, a list flipped on <c>/tools</c>' Offered tab (the
/// Tools block holds it and the Options tab's one row, <see cref="ToolsDollarMention"/>),
/// and <see cref="McpServersDisabled"/>, the second list, flipped on <c>/mcp</c>' Servers tab
/// (<see cref="ProjectFile"/>, flipped on <c>/skills</c>' Project tab, was a third until it became an
/// Options row on 2026-10-01). The deserializer supplies
/// the default when a key is absent and skips one it does not know, so a file written by an older
/// build loads — a renamed or retired key simply takes its default (no migration, the user's call
/// over keeping every old spelling alive).</para>
///
/// <para>Any of these may be overridden per launch by an environment variable; see
/// <see cref="EnvironmentOverrides"/>. A variable always outranks the saved value.</para>
/// </summary>
public sealed class AppSettingsData
{
    /// <summary>Bumped when a field changes meaning rather than merely being added: 1 until 2026-09-17, 2 since the keys were renamed to follow their labels and regrouped by tab (no migration: an old key is skipped, its default stands).</summary>
    public int SchemaVersion { get; set; } = 2;

    // ─── Chat (General until 2026-10-10) ────────────────────────────────────────

    /// <summary>
    /// The profile's avatar (2026-10-10, the user's ask): one emoji, picked on <c>/settings</c> › Client › Chat's grid picker or with
    /// <c>/avatar</c>. It opens each reply in place of <c>●</c>, stands on the profile's speaker line in <c>/botchat</c> in place of
    /// <c>◆</c>, and goes before the profile's name in the window title. 🤖 by default (<see cref="Emojis.AvatarRules.DefaultAvatar"/>,
    /// later on 2026-10-10, the user's call; none until then); empty for none; anything that is not one two-cell emoji
    /// (<see cref="Emojis.AvatarRules"/>) reads as none. Kept by <c>/profile reset</c>, the default in a profile <c>/profile add</c>
    /// makes, never carried by <c>/profile push|pull</c>. No variable. <c>Avatar</c> until 2026-10-12 (the user's call, once
    /// <see cref="UserAvatar"/> came beside it: the row "Model avatar" and the key with it, no migration — an old key is skipped and 🤖 stands).
    /// </summary>
    public string ModelAvatar { get; set; } = Emojis.AvatarRules.DefaultAvatar;

    /// <summary>
    /// The user's avatar (2026-10-12, the user's ask): one emoji, picked on <c>/settings</c> › Client › Chat's grid picker right under
    /// <see cref="ModelAvatar"/>. It opens each of the user's lines in the transcript, the main chat's and <c>/botchat</c>'s alike, in
    /// place of <c>›</c> (<see cref="UI.InputLine.UserGlyph"/>); the input row keeps <c>›</c> while it is typed. 🙊 by default (🧿 from 2026-10-18 until 2026-11-01)
    /// (<see cref="Emojis.AvatarRules.DefaultUserAvatar"/>, 2026-10-13, the user's call; null, the <c>›</c>, until then); empty for none
    /// (the <c>›</c>); anything that is not one two-cell emoji (<see cref="Emojis.AvatarRules"/>) reads as none. A null read or set is the
    /// default: every profile saved before then holds <c>"UserAvatar": null</c>, and one that never chose wears the default as the model's
    /// 🤖 came. An ordinary setting otherwise: <c>/profile add</c> and <c>push|pull</c> carry it, a plain <c>/profile reset</c> keeps it as
    /// it keeps the model's. No variable.
    /// </summary>
    public string? UserAvatar
    {
        get => _userAvatar;
        set => _userAvatar = value ?? Emojis.AvatarRules.DefaultUserAvatar;
    }

    private string _userAvatar = Emojis.AvatarRules.DefaultUserAvatar;

    /// <summary>
    /// Whether a sent line that is exactly a command's name without its slash (<c>clear</c>) is
    /// held on the pane with <c>/clear</c> offered first: Enter puts the command on the line, ESC
    /// sends the text as typed (2026-09-18). Pane only, read at each Enter. No variable.
    /// </summary>
    public bool CommandTypoIntercept { get; set; } = true;

    /// <summary>
    /// Whether the input line's Up/Down history outlives the app (2026-09-25, the user's ask): on, every line the
    /// history gains is stored in the profile's <c>sessions.db</c> (<c>command_history</c>, the newest
    /// <see cref="Sessions.SessionStore.CommandHistoryCap"/>) and loaded again at startup and after a switch to the
    /// profile; a line holding a collapsed paste or a picture is not stored (its block is the session's). Off, nothing
    /// is stored and what is stored goes the next time the profile loads. <c>/msgclear</c> empties it either way. The Web UI's sent lines
    /// join it as the page sends them (2026-10-16, one history with the page). Read at each remembered line and at each load. No variable. <c>KeepCommandHistory</c> (the row <c>Keep command history</c>) until
    /// 2026-10-10, renamed with its row at the user's ask, no migration: an old key is ignored and the default (on) applies.
    /// </summary>
    public bool KeepMessageHistory { get; set; } = true;

    /// <summary>
    /// How the transcript draws your sent line (2026-10-04, the UI review): one of <see cref="UI.UserLineStyle.Names"/> —
    /// <c>quiet</c> (the <c>›</c> in the user colour, the words in the body's), <c>slab</c> (the line on a faint fill) or <c>bold</c>
    /// (the whole line bold in the user colour; the default, the user's call on 2026-10-05). Anything else reads as the default. No variable.
    /// </summary>
    public string UserLineStyle { get; set; } = UI.UserLineStyle.Default;

    /// <summary>
    /// The command line <c>/draft</c> opens its temporary file with (2026-09-19), the file's path
    /// appended, run through <c>cmd.exe</c> so a word on the <c>PATH</c> works (<c>code --wait</c>,
    /// <c>notepad</c>); empty = whatever Windows opens a <c>.txt</c> with. An editor that hands the
    /// file to a window already open returns at once and nothing is sent — this row names one that
    /// waits. Read at each <c>/draft</c>, no reconnect. No variable.
    /// </summary>
    public string DraftEditor { get; set; } = "";

    /// <summary>
    /// The command line a double-clicked picture in the transcript opens in (later on 2026-09-24, the user's ask; the menu's
    /// <c>Image viewer</c> row since later still that day, <c>Image editor</c> before, the name kept so saved profiles read), the
    /// file's path appended, run through <c>cmd.exe</c> as <see cref="DraftEditor"/> is (<c>mspaint</c>,
    /// <c>"C:\Program Files\GIMP 3\bin\gimp-3.exe"</c>); empty = the built-in picture viewer on the picture's folder (later
    /// on 2026-09-27, the user's call; the registered app off Windows), <c>system</c> (<see cref="Viewer.ViewerText.SystemViewerWord"/>)
    /// = the image editor Windows registers for the type (Paint), else its viewer — what empty meant before. Read at each
    /// double-click, no reconnect. No variable.
    /// </summary>
    public string ImageEditor { get; set; } = "";

    /// <summary>
    /// Whether the terminal's page wears the theme's <c>bg</c> (2026-10-03, the user's ask: Windows Terminal never showed it;
    /// the Chat tab's <c>Themed background</c> row, under <c>Theme</c>): on (the default), the screen sets the terminal's default background
    /// to the palette's <see cref="UI.ThemePalette.Bg"/> while it holds the alternate buffer (OSC 11) and gives the profile's
    /// own back as it leaves (OSC 111); off, nothing is written and the terminal profile's background (an acrylic, a picture)
    /// stays. Read on every frame, so a flip shows at once. No variable.
    /// </summary>
    public bool ThemedBackground { get; set; } = true;

    /// <summary>
    /// Whether the app's own windows wear the theme — the built-in picture viewer, the camera's live window and the log
    /// window (later on 2026-09-27 for the viewer, the user's ask; the menu's <c>Themed external windows</c> row under
    /// <c>Themed background</c> since 2026-10-03, the user's ask, name and place: <c>ThemedViewer</c> and <c>Themed image
    /// viewer</c> under <c>Image viewer</c> before, no migration, so a saved off reads as on once): on (the default), a dark
    /// title bar in the theme's colours and its background (<see cref="Viewer.ViewerStyle"/>, <see cref="Viewer.LogViewStyle"/>);
    /// off, a black bar and black, the look before the theme reached them. Read each time a window opens or is focused, no
    /// reconnect. No variable.
    /// </summary>
    public bool ThemedExternalWindows { get; set; } = true;

    /// <summary>
    /// Whether the rules around the input line, the picture strip's rule and the pane headings shade along the theme's gradient
    /// (2026-11-01, the user's usability and looks pass; plan memoized-dancing-horizon): on (the default), each stop is quieted to the
    /// flat rule's contrast with the page (<see cref="UI.Theme.QuietStops"/>), so only the hue changes along the line; off, flat in
    /// <c>deep</c> as before. A solid theme and a theme's own <c>paneRule</c> stay flat either way. The banner's rule and <c>/new</c>'s
    /// separator are smooth either way. Put in force at once (<see cref="UI.Theme.UseRuleGradient"/>), no reconnect. No variable.
    /// </summary>
    public bool GradientRules { get; set; } = true;

    /// <summary>
    /// A dim line under each reply (2026-11-01, feature idea #4, plan playful-popping-tower): the turn's time, the reply's tokens and decode
    /// speed, the model's tool calls and the model, a part with no data left out (<see cref="App.UsageText.Footer"/>); with it on, a tool
    /// that took 2 s or more ends its result line with its time. Time spent on the app's asks inside a tool is left out of both. PC only,
    /// live only (never on the Web UI, never in a restored session). Off by default. No variable.
    /// </summary>
    public bool ReplyFooter { get; set; }

    /// <summary>
    /// The dim 📚 line under a reply (2026-11-21, the user's ask: opt-in, drawn always since the web-tools plan's §2 on 2026-11-15): the pages
    /// and files the turn read and its searches, as links, at the PC and on the Web UI's page, live and in a loaded or rewound session. Off by
    /// default. Off, the sources are still stored with the turn (<c>turn_sources</c>), so switching it on shows them for earlier turns too; the
    /// session export keeps its list either way. No variable.
    /// </summary>
    public bool WebFooter { get; set; }

    /// <summary>
    /// Asks GitHub for a new version at every launch (2026-11-04, self-update), on a background task that never delays startup: a line and a marker on the lower rule when one is out. Sends a generic User-Agent and no user data. Off, the app makes no
    /// request at start and no "new version" line or marker appears; <c>/update</c> still works by hand. The profile loaded at start decides the check; an "is out" marker follows the current profile's value. On by default. No variable.
    /// </summary>
    public bool CheckForUpdatesAtStart { get; set; } = true;

    /// <summary>
    /// Where the built-in picture viewer last closed (2026-09-28, the user's ask: it opens there the next time; position
    /// only, always on — the user's calls): the top-left corner of its restored placement in workspace coordinates, set by
    /// the viewer itself as it closes (<see cref="Viewer.PictureWindow.Placed"/>), never by a menu row. Null, as until the
    /// first close, is Windows' own default place; a corner on a monitor since unplugged is brought back into view by
    /// Windows as the window opens. No variable.
    /// </summary>
    public int? ViewerLeft { get; set; }

    /// <summary>The top of that corner; see <see cref="ViewerLeft"/>. Either one null and the viewer opens where Windows puts it.</summary>
    public int? ViewerTop { get; set; }

    /// <summary>
    /// The camera's live window's top-left corner as it last closed (2026-10-02, a window of its own since then): the
    /// <see cref="ViewerLeft"/> pair's twin, so the two windows keep their own places. No menu row; null opens it where Windows puts it.
    /// </summary>
    public int? CameraWindowLeft { get; set; }

    /// <summary>The top of that corner; see <see cref="CameraWindowLeft"/>.</summary>
    public int? CameraWindowTop { get; set; }

    /// <summary>
    /// Whether this profile has offered its desktop shortcut (2026-10-16, the user's call: per profile since the home's
    /// <c>settings.json</c> was retired; it held one flag for the whole home from 2026-10-09). Null or false is asked at the next
    /// start that opens this profile, or the next switch to it; any answer, ESC too, sets it true. Kept by a plain
    /// <c>/profile reset</c>, cleared by <c>reset all</c>, blank on <c>/profile add</c>, never carried by push/pull. Set back to
    /// false or null by hand (<c>/profile edit</c>) to be asked again. <c>bool?</c> so a hand-written <c>null</c> never fails the
    /// load. No menu row and no variable.
    /// </summary>
    public bool? ShortcutOffered { get; set; }

    /// <summary>
    /// The log window's top-left corner as it last closed (2026-10-02, <c>/log</c>'s window): the <see cref="ViewerLeft"/>
    /// pair's twin, set by the window itself (<see cref="Viewer.LogWindow.Placed"/>). No menu row; null opens it where Windows puts it.
    /// </summary>
    public int? LogWindowLeft { get; set; }

    /// <summary>The top of that corner; see <see cref="LogWindowLeft"/>.</summary>
    public int? LogWindowTop { get; set; }

    /// <summary>
    /// The process window's top-left corner as it last closed (2026-10-05, <c>/process &lt;id&gt;</c>'s window): the
    /// <see cref="LogWindowLeft"/> pair's twin, set by the window itself (<see cref="Viewer.ProcessWindow.Placed"/>). No menu row;
    /// null opens it where Windows puts it. Switching the window to another process keeps the place.
    /// </summary>
    public int? ProcessWindowLeft { get; set; }

    /// <summary>The top of that corner; see <see cref="ProcessWindowLeft"/>.</summary>
    public int? ProcessWindowTop { get; set; }

    /// <summary>
    /// The Docker log window's top-left corner as it last closed (2026-10-23, <c>/docker logs &lt;container&gt;</c>'s window): the
    /// <see cref="ProcessWindowLeft"/> pair's twin, set by the window itself (<see cref="Viewer.DockerLogWindow.Placed"/>). No menu
    /// row; null opens it where the system puts it. Switching the window to another container keeps the place.
    /// </summary>
    public int? DockerLogWindowLeft { get; set; }

    /// <summary>The top of that corner; see <see cref="DockerLogWindowLeft"/>.</summary>
    public int? DockerLogWindowTop { get; set; }

    /// <summary>
    /// The video window's top-left corner as it last closed (2026-10-05, the YouTube plan's window): the <see cref="CameraWindowLeft"/>
    /// pair's twin, set by the window itself (<see cref="Viewer.VideoWindow.Placed"/>). No menu row, so no help line; null opens it
    /// where Windows puts it. Switching the window to another video keeps the place.
    /// </summary>
    public int? VideoWindowLeft { get; set; }

    /// <summary>The top of that corner; see <see cref="VideoWindowLeft"/>.</summary>
    public int? VideoWindowTop { get; set; }

    /// <summary>
    /// The Browser window's top-left corner as it last closed (2026-10-13, the bot checks' window): the <see cref="VideoWindowLeft"/>
    /// pair's twin, set by the window itself (<see cref="Viewer.BrowserWindow.Placed"/>). No menu row, so no help line; null opens it
    /// where Windows puts it.
    /// </summary>
    public int? BrowserWindowLeft { get; set; }

    /// <summary>The top of that corner; see <see cref="BrowserWindowLeft"/>.</summary>
    public int? BrowserWindowTop { get; set; }

    /// <summary>
    /// Whether a turn offers the YouTube tools (2026-10-05, the YouTube plan): <c>youtube_search</c> over the Data API with
    /// <see cref="YouTubeApiKey"/>, and <c>youtube_play</c>, <c>youtube_control</c> and <c>youtube_status</c> over the video window
    /// (a Windows window with WebView2; headless offers the search alone). Off by default, as every tool group that reaches
    /// outside the machine on the model's word. The YouTube tab of <c>/tools</c>; read at each turn, no reconnect. No variable.
    /// </summary>
    public bool YouTubeTools { get; set; }

    /// <summary>
    /// The YouTube Data API v3 key (2026-10-05, the user's call: the official API, no keyless scraping): made in the Google Cloud
    /// Console (a project, the API enabled, an API key restricted to it). Kept encrypted with DPAPI as <see cref="OpenAIApiKey"/>
    /// is, sent only to www.googleapis.com, in the <c>X-Goog-Api-Key</c> header (never in a URL); empty means no search — playing
    /// by id or link needs none. Copied by <c>/keycopy</c> (<c>/profile push|pull keys</c> since 2026-10-09) and kept by a plain <c>/profile reset</c> (the user's ask, the other keys'
    /// way). Never logged (<see cref="SettingsDiff.Secrets"/>). Variable <see cref="EnvironmentOverrides.YouTubeApiKeyVariable"/> (plain).
    /// </summary>
    public string YouTubeApiKey { get; set; } = "";

    /// <summary>
    /// How many videos a <c>youtube_search</c> without <c>max</c>, and <c>/youtube</c>'s picker, list (2026-10-05):
    /// <see cref="MinYouTubeSearchMaxResults"/> to <see cref="MaxYouTubeSearchMaxResults"/>. A search costs the same quota whatever
    /// the count. The YouTube tab; no reconnect.
    /// </summary>
    public int YouTubeSearchMaxResults { get; set; } = DefaultYouTubeSearchMaxResults;

    public const int MinYouTubeSearchMaxResults = 1;
    public const int MaxYouTubeSearchMaxResults = 20;
    public const int DefaultYouTubeSearchMaxResults = 8;

    /// <summary>
    /// Whether a video played starts at once (2026-10-05, on by default) or waits cued for a play; <c>youtube_play</c>'s
    /// <c>autoplay</c> and <c>/youtube play</c> as typed. The YouTube tab; no reconnect.
    /// </summary>
    public bool YouTubeAutoplay { get; set; } = true;

    /// <summary>
    /// What a playing video does while the app speaks a reply or listens to a request (2026-10-05, the YouTube plan's Phase 6):
    /// one of <see cref="YouTube.YouTubeVoiceMode.Names"/> — <c>pause</c> (the default, the user's call: easier to manage, and speech
    /// input still hears a ducked video), <c>duck</c> (turned down to <see cref="YouTube.VideoVoicePause.DuckVolume"/>%) or
    /// <c>none</c>; anything else reads as the default. Only what the app did is set back after. The YouTube tab; no reconnect.
    /// </summary>
    public string YouTubeVoice { get; set; } = YouTube.YouTubeVoiceMode.Default;

    /// <summary>
    /// Where a YouTube video goes (2026-10-16, the user's ask and words): one of <see cref="YouTube.YouTubeOpenLinksIn.Names"/> —
    /// <c>youtube-window</c> (the default, the app's video window as before), <c>browser-window</c> (the app's Browser window),
    /// <c>default-browser</c>, or <c>webui-window</c> (the Web UI's Video tab, which shows only under this value). It moves every play,
    /// <c>open_url</c> on a YouTube video or playlist link while <see cref="YouTubeTools"/> is on, and the links the video window opens.
    /// <c>webui-window</c> plays in the video window while the Web UI isn't serving; <c>browser-window</c> uses the default browser where
    /// there is no Browser window; anything else reads as the default. The YouTube tab; read at each play, no reconnect. No variable.
    /// </summary>
    public string YouTubeOpenLinksIn { get; set; } = YouTube.YouTubeOpenLinksIn.Default;

    /// <summary>
    /// The order a search lists in unless it names one (2026-10-08, the user's ask: the filters' saved defaults): one of
    /// <see cref="YouTube.YouTubeSearchFilters.Orders"/> — <c>relevance</c> (the default, YouTube's own), <c>date</c>, <c>views</c>,
    /// <c>rating</c>, <c>title</c>; anything else reads as relevance. The YouTube tab; no reconnect.
    /// </summary>
    public string YouTubeSearchOrder { get; set; } = "relevance";

    /// <summary>
    /// Safe search unless a search names it (2026-10-08): one of <see cref="YouTube.YouTubeSearchFilters.SafeSearches"/> — <c>none</c>,
    /// <c>moderate</c> (the default, YouTube's own), <c>strict</c>; anything else reads as moderate. The YouTube tab; no reconnect.
    /// </summary>
    public string YouTubeSafeSearch { get; set; } = "moderate";

    /// <summary>
    /// The region a search asks for (2026-10-08): two letters (<c>US</c>, <c>GB</c>), YouTube's <c>regionCode</c>: what can be watched
    /// and is popular there; empty (the default) for none. The YouTube tab; no reconnect.
    /// </summary>
    public string YouTubeRegion { get; set; } = "";

    /// <summary>
    /// The language a search favours (2026-10-08): a language code (<c>en</c>, <c>es</c>, <c>zh-Hans</c>), YouTube's
    /// <c>relevanceLanguage</c>, which ranks results in it higher without leaving the rest out; empty (the default) for none. The
    /// YouTube tab; no reconnect.
    /// </summary>
    public string YouTubeLanguage { get; set; } = "";

    /// <summary>
    /// The thumbnail browser's top-left corner as it last closed (2026-10-04, <c>/view --thumbs</c>' window, <c>/thumbs</c>' until later that day): the <see cref="ViewerLeft"/>
    /// pair's twin, set by the window itself (<see cref="Viewer.ThumbsWindow.Placed"/>). No menu row; null opens it where Windows puts it.
    /// </summary>
    public int? ThumbsWindowLeft { get; set; }

    /// <summary>The top of that corner; see <see cref="ThumbsWindowLeft"/>.</summary>
    public int? ThumbsWindowTop { get; set; }

    /// <summary>
    /// Whether the <c>/</c> completion list leaves <c>/exit</c> out (on by default, 2026-09-18) so a
    /// pick never ends the app by mistake; typed in full it exits as ever. Read at each keystroke. No variable.
    /// </summary>
    public bool HideExitAutocomplete { get; set; } = true;

    /// <summary>
    /// Whether the draft row shows the emoji button at its right end (2026-10-11, the user's ask; on by default since later that day,
    /// the user's ask, no migration: a profile saved off before then stays off): a dim ☺ (<c>ScreenPane.EmojiGlyph</c>) whose click
    /// opens the emoji picker, the avatar picker's grid, and puts the pick at the cursor. Read at each draw. No variable.
    /// It shows on a reply's live row too (2026-12-05, the user's ask: the pick lands in the draft and the reply runs on under the
    /// picker). Off by default since 2026-12-05 (the user's call, beside <see cref="ClearButton"/>), no migration: a saved profile keeps
    /// its value. Ctrl+J opens the picker on Windows whether the ☺ shows or not.
    /// </summary>
    public bool EmojiPicker { get; set; }

    /// <summary>
    /// Whether the draft row shows a clear button while there is a draft (2026-12-05, the user's ask): a dim ✕
    /// (<c>ScreenPane.ClearGlyph</c>) before the ☺ whose click clears the draft as Esc does at the idle line (↑ or Ctrl+Z brings
    /// it back). On a reply's live row it clears the draft and the reply runs on. On by default. Read at each draw. No variable.
    /// </summary>
    public bool ClearButton { get; set; } = true;

    /// <summary>
    /// Whether the MIDI devices the profile's bindings name are listened to (2026-11-12, the MIDI plan): a learned button runs its
    /// command as a shortcut does (<c>/midi</c>, the bindings in the profile's <c>configs/midi.json</c>). Off by default; only the bound
    /// devices are opened, so a music app keeps the rest. Read live: a flip opens or closes them at once. No variable.
    /// </summary>
    public bool MidiInput { get; set; }

    /// <summary>
    /// The transcript's thumbnails (the row <c>Transcript thumbnails</c>): <c>off</c> (none drawn; the pictures are attached, labelled
    /// and offered on the Web UI just the same) or how big each is drawn: <c>tiny</c> (32 columns × 8 rows), <c>small</c> (48 × 12), <c>medium</c> (64 × 16), <c>large</c> (80 × 20), <c>xlarge</c> (96 × 24) or <c>fullsize</c>
    /// (2026-09-24: each picture as large as the transcript window allows, more than one wrapping below). One of
    /// <see cref="UI.ThumbnailSize.Names"/>; anything else reads as <see cref="UI.ThumbnailSize.Default"/>. No variable.
    /// <c>ImageThumbnailSize</c> until 2026-12-05, when it took over the <c>ShowImageThumbnails</c> toggle with its <c>off</c> (the user's
    /// call); no migration from either old key: a saved profile reads the default.
    /// </summary>
    public string TranscriptThumbnails { get; set; } = UI.ThumbnailSize.Default;

    /// <summary>
    /// What the model may do with long-term memory (2026-10-04, the user's ask: the Memory switch, a bool until then, became three
    /// modes). One of <see cref="App.MemoryMode.Names"/>: <c>read-write</c> (the default until 2026-11-20: the model is offered <c>save_memory</c> and
    /// <c>recall_memory</c> and sees what is remembered on every turn), <c>read-only</c> (the default since 2026-11-20, the user's call: <c>recall_memory</c> alone, the save sentences
    /// out of the prompt; <c>/memory remember</c> and <c>/memory</c> stay the user's) or <c>disabled</c> (neither, no section;
    /// <c>/memory remember</c> still saves, 2026-11-20; <c>memory.json</c> untouched, <c>/memory forget</c> erases it). Anything else reads as the default
    /// (<see cref="App.MemoryMode.Resolve"/>). No migration from the old <c>Memory</c> key (the user's call, the earlier renames'):
    /// a saved <c>false</c> is skipped and the default stands. The toolbar wears 💾 while it is not disabled (2026-09-22), whose
    /// double-click is <c>/memory</c>. No environment variable, like the other switches.
    /// </summary>
    public string MemoryMode { get; set; } = App.MemoryMode.Default;

    /// <summary>
    /// How many lines of a collapsed paste the transcript shows under the sent line (2026-09-16),
    /// dim, closed by <c>[… +K more lines]</c> when the block is longer: 0 to
    /// <see cref="UI.PasteBlocks.MaxPreviewLines"/>, 0 = the <c>[Pasted text #n +L lines]</c>
    /// label alone. Read at each idle read, no reconnect; the model and <c>/copy</c> get the whole
    /// block whatever this says. No variable.
    /// </summary>
    public int PastePreviewLines { get; set; } = UI.PasteBlocks.DefaultPreviewLines;

    /// <summary>
    /// What a cancelled reply does to the messages queued behind it (2026-09-18): <c>hold</c>
    /// (nothing sent by itself until the next reply ends normally), <c>drain</c> (the next one at
    /// once) or <c>empty</c> (all dropped, with a notice) — <see cref="App.QueueCancelMode"/>.
    /// Read when a turn ends, no reconnect. No variable.
    /// </summary>
    public string QueueCancelMode { get; set; } = App.QueueCancelMode.Default;

    /// <summary>
    /// How messages meet the queue (<see cref="App.MessageQueue"/>, listed by <c>/queue</c>) — <see cref="App.QueueMode"/>:
    /// <c>automatic</c> (the default: a message sent while a reply runs is queued and sent when the reply ends), <c>manual</c>
    /// (every typed message is queued, at the idle line too, and goes only on the <c>/queue</c> pane's <c>➤ send</c>, one per
    /// press; commands and spoken requests are never queued) or <c>disabled</c> (a line sent under a reply waits for the idle line
    /// unlisted and is sent as the reply ends all the same; <c>/queue</c> leaves the input line's <c>/</c> list). The on/off
    /// <c>QueueMessages</c> until 2026-10-09 (the user's call; on was automatic, off disabled), retired with no migration, so an
    /// old profile reads automatic. Without the bottom pane manual is automatic: nothing could press send. Pane only, read at
    /// each Enter and each keystroke. No variable.
    /// </summary>
    public string QueueMode { get; set; } = App.QueueMode.Default;

    /// <summary>
    /// Whether the working directory in force (the resolved full path, what <c>/cwd</c> prints)
    /// sits at the right edge of the banner's title line, cut from the front to fit (2026-09-18).
    /// Read at each banner draw — startup, <c>/clear</c>, a profile switch, the splash dismissal —
    /// so a <c>/cwd</c> change or a flip of this shows at the next of those. Off by default since
    /// 2026-09-21 (the user's call: the toolbar carries the path now). No variable.
    /// </summary>
    public bool ShowWorkingDirectory { get; set; }

    /// <summary>
    /// Whether the banner — the title with the version, the sunset rule and the blank line under it — is drawn at all
    /// (2026-10-01, the user's ask: "Show header", on by default). Read at each draw — startup, <c>/clear</c>, <c>/splash</c>,
    /// <c>/theme</c>, a profile switch, the splash dismissal —; off, the screen is still wiped and the transcript starts at
    /// the top row. <c>/new</c> is not touched: its rule and notice stand either way (the user's call). The check modes'
    /// banner (<c>--smoke</c> and the like) is not the chat screen's and stays. No variable.
    /// </summary>
    public bool ShowHeader { get; set; } = true;

    /// <summary>
    /// What the toolbar under the hint row shows (2026-09-21, the user's ask; a checklist since 2026-09-29, the user's
    /// ask, in place of the <c>ShowToolbar</c> switch — a saved <c>false</c> there is dropped as any retired key, so the
    /// row comes back once): ids from <see cref="App.ToolbarItems.Names"/>. The pane glyphs sit at its left (a
    /// double-click opens <c>/settings</c>, <c>/tools</c>, <c>/mcp</c>, <c>/skills</c>, <c>/sessions</c>,
    /// <c>/usage</c> (📊, since 2026-09-29), then 💾 <c>/memory</c> while <see cref="Memory"/> is on, the lock
    /// <c>/tools shell allowed</c> (<c>/cmdlist</c> until 2026-10-09) that follows <see cref="ShellCommandPolicy"/>, and 👮 while <see cref="ShellPolice"/>
    /// is on, 🥷 while it is off (2026-10-02) — the lock since later that day, the disk and the officer since 2026-09-22), the working directory in force
    /// (<c>/cwd browse</c>) at its right. Null is <see cref="App.ToolbarItems.Defaults"/> — the neon profile's checklist since 2026-11-23 (the user's ask):
    /// Settings, Profile, Themes, the Web UI, Tools, Skills, Commands, Sessions, Usage, Memory, Saved prompts, Queue, Shell allowed commands, Shell police,
    /// the Shell, Files, Web and Advisors switches and the path; Settings, the Web UI, Tools, Skills, Commands, Usage, Memory, Saved prompts, Queue, Ask,
    /// Shell allowed commands, Shell police, the Shell, Files, Image and Web switches and the path from 2026-11-07 (the user's ask: Commands,
    /// Usage and Ask added; 🎭 <c>/sys</c> retired the same day); Settings, Tools, Skills, Memory, Shell
    /// allowed commands, Shell police, the Shell, Files, Image (2026-10-10) and Web switches and the path from 2026-10-05 (the user's pick; the last
    /// seven alone from 2026-10-03; Shell allowed commands,
    /// Shell police and the path from 2026-10-02; Settings, Tools, Skills, Sessions and the path from later on 2026-09-29,
    /// every item before); an empty list draws no row at all.
    /// Read on every pane draw and on its tick, so a change shows when the settings pane closes. No variable.
    /// </summary>
    public List<string>? ToolbarItems { get; set; }

    /// <summary>
    /// The Status bar's sections (2026-10-12, the user's ask: the other bars' checklist for the hint bar; the hint bar's
    /// <c>HintBarItems</c> until 2026-10-14, when it became the Status bar and its keys went to the Hints bar, no migration): the ids
    /// of <see cref="App.StatusBarItems.Names"/> — status, spinner, reading, usage, KV cache (2026-12-05), model and working directory (queued
    /// too until 2026-11-26 and timers until 2026-11-29, when they went to the lower rule; a saved <c>queued</c> or <c>timers</c> is dropped) —
    /// that the standing row draws. Null (the default) is <see cref="App.StatusBarItems.Defaults"/>, every one but the working directory; an
    /// empty list leaves the row to the alerts and the busy row's spinner. Read on every pane draw and on its tick. No variable.
    /// </summary>
    public List<string>? StatusBarItems { get; set; }

    /// <summary>
    /// The Hints bar (2026-10-14, the user's ask: the keys' hints on a row of their own over the Status bar): <c>auto</c> (null, the
    /// default) gives it a row while there is a hint and holds it until the next send, turn end, menu or resize, or 10 s with no hint
    /// and no key; <c>always</c> keeps the row; <c>off</c> puts the hints back on the Status bar (<see cref="UI.HintsBarMode"/>). Read on
    /// every pane draw and on its tick. No variable.
    /// </summary>
    public string? HintsBar { get; set; }

    /// <summary>
    /// The Status bar's order (the hint bar's until 2026-10-14) (2026-10-12, the user's ask: its sections in any order): every id of <see cref="App.StatusBarItems.Names"/>,
    /// checked or not, in the order the standing row draws them (<see cref="App.StatusBarItems.Order"/>), each side's since 2026-10-13
    /// (<see cref="StatusBarRight"/>). Null (the default) is the row's own order, which the checklist's <c>⊡ default</c> puts
    /// back with the checks. No settings row of its own, no variable.
    /// </summary>
    public List<string>? StatusBarOrder { get; set; }

    /// <summary>
    /// The Status bar's sections pinned right (the hint bar's until 2026-10-14) (2026-10-13, the user's ask: any section pinned left or right, the sort free within each
    /// side): ids of <see cref="App.StatusBarItems.Names"/>, checked or not; every other one is pinned left. The standing row and the busy
    /// row both draw the left group from the left edge and the right group at the right edge, each in <see cref="StatusBarOrder"/>'s order.
    /// Null (the default) is <see cref="App.StatusBarItems.RightDefaults"/> — the KV cache (2026-12-05), the model and the working directory —
    /// which the checklist's <c>⊡ default</c> puts back; an empty list pins nothing right. No settings row of its own, no variable.
    /// </summary>
    public List<string>? StatusBarRight { get; set; }

    /// <summary>
    /// The items a bare <c>/toolbar</c> (or Ctrl+T until 2026-10-18, or <c>/toolbar on</c>) brings back after it hid the toolbar (later on 2026-09-30,
    /// the user's ask: "same as how /perf works for the perfbar"): what showed when it hid it, as <see cref="ToolbarItems"/>
    /// saves it; null until then, or when that was <see cref="App.ToolbarItems.Defaults"/>, which come back. No settings row,
    /// no variable.
    /// </summary>
    public List<string>? ToolbarLastItems { get; set; }

    /// <summary>
    /// The toolbar's order (2026-10-12, the user's ask: the home bar picker's move keys on the <c>Show toolbar</c> checklist):
    /// every id of <see cref="App.ToolbarItems.Names"/>, checked or not, in the order the strip draws them (the path always last until
    /// 2026-10-13; each side's order since, <see cref="ToolbarRight"/>) (<see cref="App.ToolbarItems.Order"/>). Null (the default) is <see cref="App.ToolbarItems.DefaultOrder"/> (the neon profile's order with its dividers since 2026-11-23), which the
    /// checklist's <c>⊡ default</c> puts back with the checks; an id it leaves out goes in after the one before it there. Apart
    /// from <see cref="ToolbarItems"/>, so <c>/toolbar</c> and the checks never touch it. No settings row of its own, no variable.
    /// </summary>
    public List<string>? ToolbarOrder { get; set; }

    /// <summary>
    /// The toolbar's items pinned right (2026-10-13, the user's ask: any item of the tool bar pinned left or right, the sort free
    /// within each side): ids of <see cref="App.ToolbarItems.Names"/>, checked or not; every other one is pinned left. The left group
    /// leads the row, the right group ends it, each in <see cref="ToolbarOrder"/>'s order. Null (the default) is
    /// <see cref="App.ToolbarItems.RightDefaults"/> — the path, the KV cache (2026-12-05) and the model's name — which the checklist's
    /// <c>⊡ default</c> puts back; an empty list pins nothing right. Set on the checklist (Shift+←/→). No settings row of its own, no variable.
    /// </summary>
    public List<string>? ToolbarRight { get; set; }

    /// <summary>
    /// The performance bar's meters (2026-09-30, the user's ask: <c>Show performance bar</c> a checklist like Show toolbar,
    /// none by default, in place of the one word — <c>ShowPerformanceBar</c>, off or a look, from 2026-09-29 — that was both
    /// the switch and the look; that key is retired, so a profile saved with it shows no bar until a meter is checked): the
    /// ids of <see cref="App.PerfBarItems.Names"/> — CPU, RAM, GPU, VRAM, the network's NET, NET↓ and NET↑, CTX (the context window
    /// in use, 2026-11-21), TOKS, TTFT and PROC — in that order.
    /// Null (the default) is <see cref="App.PerfBarItems.Defaults"/>, CPU, RAM, GPU, VRAM and, since 2026-11-30 (the user's ask), CTX (2026-10-02,
    /// the user's ask: the bar shown by default; none until then, so a profile that saved null shows them from then on); an empty list is
    /// none: no row, nothing sampled. The GPU meters read NVIDIA's NVML where an NVIDIA GPU answers, else
    /// Windows' own counters (PDH) for the adapter with the most dedicated memory (DXGI); the network's, .NET's own counters of
    /// the adapters with a gateway. A meter the machine cannot read is left out. Read on every pane tick, so a change shows at
    /// once; sampled once a second while any is checked. The row keeps the label <c>Show performance bar</c> (the key differs,
    /// as <see cref="ToolbarItems"/>' does). No variable.
    /// </summary>
    public List<string>? PerformanceBarItems { get; set; }

    /// <summary>
    /// The meters a bare <c>/perfbar</c> (or Ctrl+F until 2026-10-18) brings back after it hid the bar (2026-09-30): what was checked when
    /// it hid it; null until then, when <see cref="App.PerfBarItems.Defaults"/> (CPU, RAM, GPU, VRAM and CTX) come back. No settings
    /// row, no variable.
    /// </summary>
    public List<string>? PerformanceBarLastItems { get; set; }

    /// <summary>
    /// The performance bar's order (2026-10-12, the user's ask: the home bar picker's move keys on the <c>Show performance bar</c>
    /// checklist): every id of <see cref="App.PerfBarItems.Names"/>, checked or not, in the order the bar draws them
    /// (<see cref="App.PerfBarItems.Order"/>). Null (the default) is <see cref="App.PerfBarItems.Names"/>' own order, which the
    /// checklist's <c>⊡ default</c> puts back with the checks. Apart from <see cref="PerformanceBarItems"/>, so <c>/perfbar</c> and
    /// the checks never touch it. No settings row of its own, no variable.
    /// </summary>
    public List<string>? PerformanceBarOrder { get; set; }

    /// <summary>
    /// The performance bar's meters pinned left (later on 2026-10-13, the user's ask: "the same thing with the perfbar", the home bar's
    /// three groups): ids of <see cref="App.PerfBarItems.Names"/>; every meter in neither this nor <see cref="PerformanceBarRight"/> is
    /// center, as the whole bar was until then. The left group leads the row, the right group ends it, the center is centred between;
    /// each in <see cref="PerformanceBarOrder"/>'s order. When the row is short the meters shrink first, every one together, then fall
    /// back to the text look; then the right group's meters go, then the left's: the center wins. Set on the <c>Show performance
    /// bar</c> checklist (Shift+←/→); its <c>⊡ default</c> puts every meter back in the center. Null or empty is none. No settings
    /// row of its own, no variable.
    /// </summary>
    public List<string>? PerformanceBarLeft { get; set; }

    /// <summary>The performance bar's meters pinned right (later on 2026-10-13): <see cref="PerformanceBarLeft"/>'s twin, the group that gives way first. Null or empty is none. No settings row, no variable.</summary>
    public List<string>? PerformanceBarRight { get; set; }

    /// <summary>
    /// The performance bar's look (later on 2026-09-29, the user's ask: "the last look used"; the look itself since
    /// 2026-09-30): one of <see cref="App.PerfBarMode.Names"/> — <c>text</c>, <c>gauge</c> or <c>led</c> (<c>spark</c> until 2026-10-12, now read as <c>led</c>; the
    /// default since 2026-10-02, the user's ask; <c>text</c> until then, which a profile that saved it keeps) — picked by
    /// <c>/perfbar &lt;look&gt;</c> (on the <c>Show performance bar</c> page's title row too until 2026-10-12, the user's call). Anything else reads as <c>led</c>. No row of
    /// its own, no variable.
    /// </summary>
    public string PerformanceBarLook { get; set; } = App.PerfBarMode.Default;

    /// <summary>
    /// The home bar's items (2026-10-12, the user's ask: a bar under the performance bar showing Home Assistant's rooms and
    /// devices, each a chip to click): <c>area:&lt;area_id&gt;</c> or <c>entity:&lt;entity_id&gt;</c>, <b>in the bar's order</b>
    /// — the <c>Show home bar</c> picker's move keys change it (<see cref="App.HomeBarItems"/>). Null or empty (the default)
    /// is no bar: a home is the user's own, so there are no defaults. The bar needs <see cref="HomeAssistantUrl"/> and
    /// <see cref="HomeAssistantToken"/>, not <see cref="HomeAssistantTools"/> (the model's switch); while shown it keeps one
    /// WebSocket to Home Assistant, subscribed to these entities alone. Read on every pane tick. No variable.
    /// </summary>
    public List<string>? HomeBarItems { get; set; }

    /// <summary>
    /// The items a bare <c>/homebar</c> (or Ctrl+W until 2026-10-18) brings back after it hid the bar (2026-10-12): what showed when it hid
    /// it; null until then. No settings row, no variable.
    /// </summary>
    public List<string>? HomeBarLastItems { get; set; }

    /// <summary>
    /// The home bar's items pinned left (later on 2026-10-13, the user's ask: the home bar pinned as the tool bar and the hint bar
    /// are, with a third group, center): references of <see cref="HomeBarItems"/> (and its dividers), as <see cref="App.HomeBarItems"/>
    /// spells them; every item in neither this nor <see cref="HomeBarRight"/> is center, as the whole bar was until then. The left group
    /// leads the row, the right group ends it, the center is centred between; each in <see cref="HomeBarItems"/>' order. When the row is
    /// short the names shrink first, then the right group's chips go, then the left's: the center wins (the user's call). Set on the
    /// picker's On the bar tab (Shift+←/→, or Enter's Pin rows); an item taken off the bar there leaves its side too, while
    /// <c>/homebar off</c> keeps the sides for the show that brings the items back. Null or empty is none. No settings row, no variable.
    /// </summary>
    public List<string>? HomeBarLeft { get; set; }

    /// <summary>The home bar's items pinned right (later on 2026-10-13): <see cref="HomeBarLeft"/>'s twin, the group that gives way first. Null or empty is none. No settings row, no variable.</summary>
    public List<string>? HomeBarRight { get; set; }

    /// <summary>
    /// The home bar's aliases (2026-10-12, the user's ask: "Den PC Monitor" read as "PC" on the bar): an item's reference
    /// (<c>area:den</c>, <c>entity:light.den_pc_monitor</c>, as <see cref="App.HomeBarItems"/> spells them) to the label its chip shows
    /// instead of Home Assistant's name. The chip's label only, the user's call: a click's note, the chip's pane and the
    /// <c>Show home bar</c> row keep the real name. Set on the picker's actions page (<c>Rename on the bar…</c>) or with
    /// <c>/homebar name &lt;item&gt; = &lt;alias&gt;</c>; an alias stays when its item leaves the bar, so adding it back brings it
    /// back. Null or empty is none. No settings row, no variable.
    /// </summary>
    public Dictionary<string, string>? HomeBarAliases { get; set; }

    /// <summary>
    /// The home bar's emoji of the user's own (later on 2026-10-12, the user's ask: as an item takes an alias, it takes an emoji
    /// too): an item's reference, as <see cref="HomeBarAliases"/> keys them, to the one emoji its chip shows in place of the glyph
    /// its kind of device gets. Fixed: a lock's 🔒/🔓 no longer follows its state while one is set (the chip's words and colour
    /// still do). Set on the picker's actions page (<c>Change emoji…</c>, the emoji grid; <c>Default emoji</c> or the grid's 🚫
    /// takes it off) or with <c>/homebar emoji &lt;item&gt; = &lt;emoji&gt;</c>; it stays when its item leaves the bar, as an
    /// alias does. A value that is not one emoji is ignored (<see cref="App.HomeBarItems.GlyphOf"/>). Null or empty is none. No
    /// settings row, no variable.
    /// </summary>
    public Dictionary<string, string>? HomeBarGlyphs { get; set; }

    /// <summary>
    /// The order of the rows under the pane's lower rule (2026-10-12, the user's ask: "freely arrange the order" of the hint
    /// bar, the toolbar, the performance bar and the home bar, the hint bar under the performance bar for one): every id of
    /// <see cref="App.PaneBars.Names"/> (<c>hints</c>, <c>status</c>, <c>toolbar</c>, <c>perf</c>, <c>home</c>; the hint bar's
    /// <c>hint</c> until 2026-10-14, when it split into the Hints bar and the Status bar, no migration) top to bottom
    /// (<see cref="App.PaneBars.Order"/>). Null (the default) is that order, the pane's until then, which the row's <c>⊡ default</c>
    /// puts back. The order alone: each bar's own row shows or hides it, and one that is off keeps its place. The row is
    /// <c>Toolbar order</c> (the user's name; <see cref="ToolbarOrder"/> is the toolbar's own items). Read on every pane tick. No variable.
    /// </summary>
    public List<string>? BarOrder { get; set; }

    /// <summary>
    /// The look (2026-09-23, the user's ask): a theme's name — a built-in (<see cref="UI.ThemeName.Names"/>, every
    /// <c>assets/themes</c> file since 2026-10-05) or one of the home's <c>themes</c> folder; anything else reads as
    /// <see cref="UI.ThemeName.Default"/> (<c>synthwave</c> since 2026-11-07, the user's call; <c>collider</c> from 2026-10-05, <c>synthwave</c> before that).
    /// Put in force at startup; a change on the row or with <c>/theme</c> draws the screen again in it, the conversation kept
    /// (2026-11-16, the user's call; until then it started over the way <c>/splash</c> does). No variable.
    /// </summary>
    public string Theme { get; set; } = UI.ThemeName.Default;

    /// <summary>
    /// Whether the assistant's reply is shown as styled Markdown (2026-09-16): bold, lists, code
    /// blocks, headings rendered in the pane's live slot, the markers consumed, and the model asked
    /// for light Markdown instead of plain text on a turn that is not spoken. Off = the plain
    /// streamed text and the plain-text rule, as before. Read at each turn, no reconnect; nothing
    /// without the pane (headless keeps plain text whatever this says). No variable.
    /// </summary>
    public bool TranscriptMarkdown { get; set; } = true;

    /// <summary>
    /// How the splash pictures (<c>UI.SplashImages</c>, the repo's <c>assets\splash</c> or the profile's
    /// own folder) greet the user under the banner at startup, until the first sent line wipes the
    /// screen back to the banner (2026-09-18): one of <see cref="UI.SplashMode.Names"/> — <c>image</c>
    /// (one picture filling the transcript region; the default until 2026-10-21), <c>robot</c> (2026-10-20: the animated robot just above the draft
    /// line, gone at the first line) or <c>off</c> (the default since 2026-10-21, the user's call); <c>fullsize</c> and <c>tiled</c> (retired 2026-10-20) still read as <c>image</c>.
    /// Anything else reads as <see cref="UI.SplashMode.Default"/>. <c>/clear</c> never brings it back.
    /// Read at each show; nothing without the pane. Replaced the on/off <c>WelcomeSplash</c> on
    /// 2026-09-24, no migration (the user's call: the old key is skipped, its default stands). No variable.
    /// </summary>
    public string WelcomeSplashMode { get; set; } = UI.SplashMode.Default;

    /// <summary>
    /// The most of the window a menu, info or folder pane takes (2026-10-01, the user's ask, with every tab of a pane
    /// held at its tallest tab's height so the pane no longer jumps as one tabs through it): one of
    /// <see cref="UI.MenuHeight.Names"/> — <c>half-screen</c>, <c>three-quarters</c> or <c>full-screen</c>
    /// (all but one transcript row, the pane as it grew before; the default, <c>three-quarters</c> until later that day). It caps the whole pane, its rules and hint row
    /// included; a longer list scrolls. Anything else reads as <see cref="UI.MenuHeight.Default"/>. Read at every
    /// pane draw; nothing without the pane. No variable.
    /// </summary>
    public string MenuMaxHeight { get; set; } = UI.MenuHeight.Default;

    /// <summary>
    /// The folder the file tools may read and write, a full path. Empty means the profile's own
    /// <c>files\</c> folder (<c>WorkingDirectory.Resolve</c>), so every profile has a sandbox
    /// from its first turn and the setting only ever points it somewhere else. No environment
    /// variable, by design: a variable is not per-profile, and <c>--cwd</c> covers "this launch".
    /// </summary>
    public string WorkingDirectory { get; set; } = "";

    // ─── Sessions ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Whether every completed turn is written to this profile's <c>sessions.db</c>
    /// (<see cref="Sessions.SessionStore"/>, 2026-09-18): a session per conversation, restorable with
    /// <c>/sessions</c>. Off writes nothing; what is stored still lists, restores and purges. Read at
    /// each turn, no reconnect; the Sessions tab's first row. No variable.
    /// </summary>
    public bool SessionLogging { get; set; } = true;

    /// <summary>
    /// Where a new session's title comes from: one of <see cref="Sessions.SessionNamingMode.Names"/> —
    /// <c>first-line</c> (the first sent line, cut) or <c>model-written</c> (a background request after
    /// the first turn asks the model; the first line stands until it answers). Anything else reads
    /// as <see cref="Sessions.SessionNamingMode.Default"/> with a warning. No variable.
    /// </summary>
    public string SessionNamingMode { get; set; } = Sessions.SessionNamingMode.Default;

    /// <summary>
    /// Days a session is kept after its last turn: at startup and after a profile switch, sessions
    /// last updated longer ago are purged without a word (the <c>/sessions purge older</c> act run by
    /// the app). <c>0</c> keeps every session forever. <see cref="MinSessionRetentionDays"/> to
    /// <see cref="MaxSessionRetentionDays"/>. 365 days by default since 2026-12-07 (the user's ask; 30 from 2026-12-05, 0, forever, until then): a profile that
    /// saved its own value keeps it, so only a fresh one gets it. No variable.
    /// </summary>
    public int SessionRetentionDays { get; set; } = DefaultSessionRetentionDays;

    public const int DefaultSessionRetentionDays = 365;

    public const int MinSessionRetentionDays = 0;

    public const int MaxSessionRetentionDays = 3650;

    /// <summary>
    /// How many sessions a <c>session_manager</c> search or list without <c>max_results</c> returns:
    /// <see cref="MinSessionSearchMaxResults"/> to <see cref="MaxSessionSearchMaxResults"/>; the
    /// argument overrides it up to the same cap, and a hand-edited value is clamped. No variable.
    /// </summary>
    public int SessionSearchMaxResults { get; set; } = DefaultSessionSearchMaxResults;

    public const int MinSessionSearchMaxResults = 1;

    public const int MaxSessionSearchMaxResults = 20;

    public const int DefaultSessionSearchMaxResults = 10;

    /// <summary>
    /// Which session names the rule above the input row shows at its right edge (2026-09-18): one
    /// of <see cref="Sessions.SessionShowName.Names"/> — <c>all</c> (the first line, then the
    /// model's slug in its place; <c>all-names</c> until 2026-10-13), <c>model-written</c> (a model-written or typed name alone, never
    /// the first line; the default since 2026-12-05, the user's ask) or <c>none</c> (no name shows above the input row). Anything else reads as
    /// <see cref="Sessions.SessionShowName.Default"/> with a warning. Read at each draw; no reconnect. No variable.
    /// </summary>
    public string SessionShowName { get; set; } = Sessions.SessionShowName.Default;

    /// <summary>
    /// What the terminal tab's title names (2026-12-07, the user's ask and name): one of <see cref="Sessions.SessionTabTitle.Names"/> —
    /// <c>profile</c> (the profile alone, <c>🤖 neon</c>; the default, the user's call), <c>profile-session</c> (<c>🤖 neon · HELLO</c>) or
    /// <c>session</c> (<c>🤖 HELLO</c>), the session's name being whatever the upper rule shows and the profile alone while there is none.
    /// Anything else reads as <see cref="Sessions.SessionTabTitle.Default"/> with a warning. Read as the pane ticks; no reconnect. No variable.
    /// </summary>
    public string SessionTabTitle { get; set; } = Sessions.SessionTabTitle.Default;

    /// <summary>
    /// Whether every conversation starts private (2026-11-25, the private-conversations plan): nothing of it is saved to
    /// <c>sessions.db</c>, the input-line history, the skills or memory, and it leaves per <see cref="PrivatePictures"/> and
    /// <see cref="PrivateLogText"/>. <c>/private off</c> starts a normal one; the next <c>/new</c> or start is private again.
    /// <c>--private</c> and <c>NEONSIDEKICK_PRIVATE</c> set it for one run (and then <c>/private off</c> is refused).
    /// </summary>
    public bool PrivateAtStart { get; set; }

    /// <summary>
    /// What a private conversation's pictures do when it ends (2026-11-25): one of <see cref="Sessions.PrivatePictures.Names"/> —
    /// <c>ask</c> (the default: the end asks Keep or Delete), <c>keep</c>, <c>delete</c> (deleted at the end, with those saved before the
    /// switch). Fixed when the conversation goes private. No variable.
    /// </summary>
    public string PrivatePictures { get; set; } = Sessions.PrivatePictures.Default;

    /// <summary>
    /// What the model's deletes (<c>delete</c>, <c>vault_delete</c>) do in a private conversation (2026-12-03): one of
    /// <see cref="Sessions.PrivateDeletes.Names"/> — <c>ask</c> (the default: a card before each delete the Recycle bin would keep; headless
    /// uses the bin), <c>bin</c> (as usual), <c>delete</c> (for good). Fixed when the conversation goes private. No variable.
    /// </summary>
    public string PrivateDeletes { get; set; } = Sessions.PrivateDeletes.Default;

    /// <summary>
    /// Whether the <c>--log</c> file hides what a private conversation says (2026-11-25): <c>hide</c> (the default: every line keeps its time,
    /// level and category and reads <c>[private]</c>, audit lines whole) or <c>keep</c>. Fixed when the conversation goes private. No variable.
    /// </summary>
    public string PrivateLogText { get; set; } = Sessions.PrivateLogText.Default;

    /// <summary>
    /// Whether reflection may learn skills and the model save memories during a private conversation (2026-11-25; off by default). Read at
    /// each turn, so turned on mid-conversation it holds from the next turn. No variable.
    /// </summary>
    public bool PrivateLearning { get; set; }

    /// <summary>
    /// Whether <c>session_manager</c> is offered to the model (the <c>Ask user</c> shape: a per-group
    /// offer, no clear): search, list and read earlier sessions of this profile. Read at each turn,
    /// no reconnect. No variable.
    /// </summary>
    public bool SessionTool { get; set; } = true;

    /// <summary>
    /// Whether a reply's thinking is saved with the session (2026-09-28, the user's ask, with thinking sent back): a
    /// <c>reasoning</c> part beside the reply's text (<see cref="Sessions.SessionHistory"/>), so a resumed session with
    /// <see cref="LlmPreserveThinking"/> sends it back as the live one did. Off, the thinking stays in memory for the
    /// conversation and <c>sessions.db</c> stays as small as before; a part saved earlier is read back either way. Read at
    /// each save, no reconnect. Off by default. No variable.
    /// </summary>
    public bool SessionSaveThinking { get; set; }

    // ─── LLM ────────────────────────────────────────────────────────────────────

    /// <summary>
    /// An older profile's single LLM key, and <c>NEONSIDEKICK_LLM_API_KEY</c>'s carrier (2026-12-09, Item #6: each saved server keeps its own key in
    /// <see cref="LlmServers"/> now). A saved value other than <c>empty</c> is moved by <see cref="LlmServersUpgrade"/> when the profile loads (onto the
    /// <see cref="LlmUrl"/>'s entry, or <see cref="LlmServersPendingKey"/>), so in the effective settings it is the variable's key, sent only to the
    /// server in use (<see cref="Llm.ApiKeys.For"/>). Not shown or offered. Kept encrypted like the other secrets; never logged (<see cref="SettingsDiff.Secrets"/>).
    /// </summary>
    public string LlmApiKey { get; set; } = "empty";

    /// <summary>
    /// The saved LLM servers (2026-12-09, Item #6, the user's ask): self-hosted URLs, each with an optional name and key, and Docker containers' key-only
    /// <c>docker:&lt;name&gt;</c> entries. A server joins once used (never one from <c>--url</c> or the variable); <c>/settings</c> › Local › Self-hosted ›
    /// <c>LLM servers</c> adds, changes and removes them. The keys are encrypted at rest (<see cref="SettingsSecrets.ProtectAtRest"/>) and the list is
    /// redacted whole in diffs. <c>/profile reset</c> keeps it. Null or empty: none. No variable (<c>NEONSIDEKICK_LLM_API_KEY</c> overrides the key of
    /// the server in use).
    /// </summary>
    public List<SelfHostedServer>? LlmServers { get; set; }

    /// <summary>
    /// An older profile's key whose server wasn't self-hosted (2026-12-09, Item #6: an embedded, Claude Code, hosted or blank <see cref="LlmUrl"/>),
    /// held until the first self-hosted server joins <see cref="LlmServers"/>, which then takes it, and cleared. A secret like the others; <c>""</c>
    /// for none.
    /// </summary>
    public string LlmServersPendingKey { get; set; } = "";

    /// <summary>
    /// The share of the context window (percent) at which the next message compacts first, once
    /// the last reply's context reached it; 0 turns the automatic compact off. Needs a known window
    /// (<see cref="LlmContextLength"/> or the server's figure). No variable. 90 by default since 2026-10-12 (the user's call), 85 until then.
    /// 50 to 99 or off since 2026-12-09 (Item #22, the user's call; 1 to 100 until then): a saved value outside is clamped when read
    /// (<see cref="AutoCompactShare.Resolve"/>, every reader goes through it), the profile left as it is until the setting changes.
    /// </summary>
    public int LlmAutoCompactPercent { get; set; } = 90;

    /// <summary>
    /// How many user turns the model sees before the oldest drop off (2026-09-27, the user's call; a fixed 24
    /// before): 0 is <c>auto</c> — no cap while <see cref="LlmAutoCompactPercent"/> can act (above 0, a known
    /// window), else <see cref="Llm.ConversationHistory.DefaultMaxTurns"/> — and 1 to
    /// <see cref="App.SettingsMenu.LlmMaxTurnsLimit"/> a fixed cap. Resolved before every message
    /// (<see cref="App.ChatScreen.TurnCapFor"/>); the LLM tab, under <see cref="LlmAutoCompactPercent"/>. No variable.
    /// </summary>
    public int LlmMaxTurns { get; set; }

    /// <summary>How many of the most recent user turns a compact keeps word for word (0 to <see cref="Llm.ConversationHistory.DefaultMaxTurns"/>). No variable.</summary>
    public int LlmCompactKeepRecent { get; set; } = 2;

    /// <summary>
    /// The most pictures a request carries (2026-10-03, the user's report of a ComfyUI session whose ~50 pictures made a
    /// ~120 MB request the embedded llama-server dropped): over it, the oldest come out of the conversation until half
    /// are left, each a line naming its file (<see cref="Llm.PictureBudget"/>); the newest message's never. 0 = no cap.
    /// <see cref="MinLlmPictureKeep"/> to <see cref="MaxLlmPictureKeep"/>. The LLM tab, after the compact rows; read at each request. No variable.
    /// </summary>
    public int LlmPictureKeep { get; set; } = Llm.PictureBudget.DefaultPictures;

    /// <summary>
    /// The most megabytes of pictures (as sent, base64) a request carries (2026-10-03, with <see cref="LlmPictureKeep"/>): over
    /// it, the oldest come out until half the figure is left. 0 = no cap. <see cref="MinLlmPictureMegabytes"/> to
    /// <see cref="MaxLlmPictureMegabytes"/>. The LLM tab, under <c>LLM picture keep</c>. No variable.
    /// </summary>
    public int LlmPictureMegabytes { get; set; } = Llm.PictureBudget.DefaultMegabytes;

    /// <summary>The least and the most <see cref="LlmPictureKeep"/> may be (0 = no cap).</summary>
    public const int MinLlmPictureKeep = 0;
    public const int MaxLlmPictureKeep = 500;

    /// <summary>The least and the most <see cref="LlmPictureMegabytes"/> may be (0 = no cap).</summary>
    public const int MinLlmPictureMegabytes = 0;
    public const int MaxLlmPictureMegabytes = 1000;

    /// <summary>
    /// After a compact the transcript shows what it did (2026-09-21, the user's call): in summary mode
    /// the summary's lines dim under the compact notice, in prune mode one line per pruned result
    /// (the tool's name and the size), and last (later that day) how many messages were protected at
    /// the start (the opening call pairs) and at the end (the recent turns kept). Off = the one notice line, as before. The LLM tab's row right
    /// under <c>LLM compact keep recent</c>; read at each compact, no reconnect. No variable.
    /// </summary>
    public bool LlmCompactShowSummary { get; set; }

    /// <summary>
    /// What <c>/compact</c> does: <c>summary</c> (the older turns become one summary the model
    /// writes) or <c>prune</c> (their bulky tool results and long call arguments become stubs). One of
    /// <see cref="Llm.CompactType.Names"/>; anything else reads as <see cref="Llm.CompactType.Default"/>. No variable.
    /// </summary>
    public string LlmCompactType { get; set; } = Llm.CompactType.Default;

    /// <summary>
    /// The loaded model's context window in tokens, for the <c>/usage</c> percentage; 0 means the
    /// server's own figure (<see cref="Llm.ContextLengthProbe"/>). Set it for a server that publishes
    /// none (llama.cpp behind a proxy, an Ollama whose ceiling is not its runtime window). Variable
    /// <see cref="EnvironmentOverrides.LlmContextVariable"/>.
    /// </summary>
    public int LlmContextLength { get; set; }

    /// <summary>
    /// What the busy row's token tally shows while a turn runs (2026-09-25, the user's ask: the tally used to vanish under
    /// the spinner): one of <see cref="App.MidTurnUsageMode.Names"/> — <c>estimate</c> (the context and tok/s
    /// tick with the stream, marked <c>~</c>, the streamed chunks counted as tokens until the server's report lands; the default again
    /// since 2026-11-30, the user's call) or <c>last-known</c> (the default from later on 2026-09-25 until then: the server's figures as
    /// of the last completed request). Read on every draw. The LLM tab of
    /// <c>/settings</c>, under <see cref="LlmContextLength"/>. No variable.
    /// </summary>
    public string LlmMidTurnUsage { get; set; } = App.MidTurnUsageMode.Default;

    /// <summary>
    /// Model round trips one message may spend on tool calls before the turn stops with a notice
    /// (<see cref="Llm.Assistant.MaxToolIterations"/>): a tool call is one, a picture fetched by
    /// <c>view_image</c> one more. <see cref="MinToolIterations"/> to <see cref="MaxToolIterationsCap"/>;
    /// the turn budget stays the guard against a runaway. No variable.
    /// </summary>
    public int LlmMaxToolIterations { get; set; } = Llm.Assistant.DefaultMaxToolIterations;

    /// <summary>The least and the most <see cref="LlmMaxToolIterations"/> may be set to.</summary>
    public const int MinToolIterations = 1;
    public const int MaxToolIterationsCap = 10000;

    /// <summary>
    /// The most passes plan mode's gap-closing loop may run (2026-10-13, the user's ask and pick: a <c>Close gaps…</c> choice on
    /// the plan's approval pane, and <c>/plan gaps</c>, review the plan pass after pass until one finds no gaps). With gaps still
    /// reported after the last pass, the loop stops and the plan goes back to the pane. <see cref="MinPlanGapPasses"/> to
    /// <see cref="MaxPlanGapPasses"/>; 0 is no limit on the screen (ESC stops it) and <see cref="MaxPlanGapPasses"/> headless, which
    /// has no ESC. Read when a loop starts. The first row of <c>/settings</c> › Agents › Plans (Automation until 2026-12-05), heading its Gap review section (Plan mode until 2026-11-23; on Servers › Common,
    /// under <see cref="LlmMaxToolIterations"/>, until 2026-10-21, the user's ask). No variable.
    /// The most went 20 → 50 on 2026-10-18 (the user's ask: long reviews lean on 43e4cfae's compaction) and 50 → 100 on 2026-10-21 (the user's
    /// ask; the row read <c>Plan gap max passes</c> since, "LLM plan gap max passes" until later that day, and <c>Gap review max passes</c> since 2026-12-05); <see cref="MaxCodeAuditPasses"/> follows. The default went 5 → 50 on 2026-10-21
    /// (the user's ask); a profile that saved 5 keeps it.
    /// </summary>
    public int PlanGapPasses { get; set; } = DefaultPlanGapPasses;

    public const int MinPlanGapPasses = 0;
    public const int MaxPlanGapPasses = 100;
    public const int DefaultPlanGapPasses = 50;

    /// <summary>
    /// The most characters a plan should take (2026-12-08, the user's ask and mockup: 20,000 characters is about 5,000 tokens, tight on a large
    /// context, and the plan that asked for this was 41,770): plan mode's prompt asks the model to keep under it, <c>present_plan</c>'s schema names
    /// it, a gap pass's revision over it is sent back once and a trim to fit is a minor fix, and a Ralph pass sends a plan whole up to 1.2× it
    /// (<see cref="Plans.RalphText.InlineLimit(int, int)"/>, still a quarter of the model's window at most). Read through
    /// <see cref="Plans.PlanText.SizeLimitOf"/>, which clamps it to <see cref="MinPlanSizeLimit"/>–<see cref="MaxPlanSizeLimit"/>, so a hand-edited 0
    /// can't refuse every plan. The constant <see cref="Plans.PlanText.PlanSizeLimit"/> until then; first on <c>/settings</c> › Agents › Plans, under a
    /// Plan heading of its own. No variable.
    /// </summary>
    public int PlanSizeLimit { get; set; } = DefaultPlanSizeLimit;

    public const int MinPlanSizeLimit = 10_000;
    public const int MaxPlanSizeLimit = 80_000;
    public const int DefaultPlanSizeLimit = Plans.PlanText.PlanSizeLimit;

    /// <summary>
    /// How many passes in a row must find no gaps before plan mode's gap-closing loop ends (2026-10-17, the user's report: a pass
    /// sometimes answered "0 gaps" when the next review would still find plenty, and one such pass ended the review). 1, the first
    /// clean pass ending it, is the default again since 2026-11-19 (GapBench's one-clean bench: about 30% fewer tokens and no planted
    /// gap lost, since nearly every gap is found in pass 1; 2 from 2026-10-17); 2 asks one confirming pass, told the last pass found
    /// none and pointed at an area no earlier pass covered. Every pass counts toward <see cref="PlanGapPasses"/>; a clean pass at
    /// that limit stops the loop unconfirmed, and a limit below this count lowers it to the limit for that review. <c>/plan gaps
    /// confirm</c> raises it to at least 2. <see cref="MinPlanGapCleanPasses"/> to <see cref="MaxPlanGapCleanPasses"/>. Read when a
    /// loop starts. The Gap review section of <c>/settings</c> › Agents › Plans (Automation until 2026-12-05; Plan mode until 2026-11-23; Servers › Common until 2026-10-21), under <see cref="PlanGapPasses"/>. No variable.
    /// </summary>
    public int PlanGapCleanPasses { get; set; } = DefaultPlanGapCleanPasses;

    public const int MinPlanGapCleanPasses = 1;
    public const int MaxPlanGapCleanPasses = 5;
    public const int DefaultPlanGapCleanPasses = 1;

    /// <summary>
    /// Whether a confirming pass (one after a clean pass) looks hardest at what the last change touched (2026-11-18, Phase 3 item 3 of the gap and audit
    /// improvements, the user's call: off by default until the bench says otherwise), for plan mode's gap review and <c>/code-audit</c> alike. Off, the
    /// focus goes in turn, and most reviews confirm once, so they only ever got the first. On, a plan's revision is weighed by area
    /// (<see cref="Plans.PlanFocusAreas"/>) and an audit's pass by the dimensions of the findings it made, reopened or revised; the pick takes the most-changed
    /// area not yet looked at (<see cref="Plans.ConfirmFocusPick"/>). Read when a review or an audit starts (a resumed gap review keeps its start's value,
    /// an audit resume reads it again). On <c>/settings</c> › Agents › Plans after the Code audit rows (2026-12-05, the user's order; last on Automation until then), under its own Gap reviews and audits heading since 2026-11-23 (the user's
    /// ask; in Plan mode under <see cref="PlanGapCleanPasses"/> until then). No variable.
    /// </summary>
    public bool ConfirmFocusByChange { get; set; }

    /// <summary>
    /// Whether a pass of plan mode's gap review may wait on the user (2026-10-18, the user's ask: a review left to run unattended
    /// stopped on a question). On, the default, a pass is offered <c>ask_user</c>, <c>camera_capture</c> and <c>screen_capture</c>
    /// as any plan-mode turn is; off, it is offered none of the three (whatever <see cref="AskUser"/> and the camera and screen
    /// settings say, during a pass only), and a decision only the user can make goes into the plan's <c>## Risks</c> as an open
    /// question, which is not a gap. Read every turn, so turning it off mid-review applies from the next pass. The Gap review
    /// section of <c>/settings</c> › Agents › Plans (Automation until 2026-12-05; Plan mode until 2026-11-23), under <see cref="PlanGapCleanPasses"/>. No variable.
    /// </summary>
    public bool PlanGapAskUser { get; set; } = true;

    /// <summary>
    /// The tone plan mode's gap review ends with (2026-10-21, the user's ask: the Ralph loop's stop tone for a review left to run): one of
    /// <see cref="Timers.TimerTones.Names"/>, <c>silent</c> by default (opt in). A converged review rings as its approval pane opens; every other
    /// stop the user didn't cause (at the limit, stalled, no revision, a failed pass; <see cref="Plans.PlanGapLoop.Rings"/>) rings at the stop,
    /// never Esc, the page's Stop or a message, and only where audio exists. An unknown value reads as <c>silent</c>. The Gap review section of
    /// <c>/settings</c> › Agents › Plans (Automation until 2026-12-05; Plan mode until 2026-11-23), under <see cref="PlanGapAskUser"/>. No variable.
    /// </summary>
    public string PlanGapStopTone { get; set; } = Timers.TimerTones.Silent;

    /// <summary>
    /// Who checks a Ralph loop's step once its own checks stand (2026-10-18, the user's ask: <c>Approve &amp; Ralph loop</c>, a plan carried out
    /// one step per fresh conversation, the app deciding whether a step stands): <c>off</c>, <c>model</c> (a one-shot request to the chat's
    /// model), <c>advisor</c> (the first advisor offered) or <c>any</c> (the default: an advisor when one is offered, else the model);
    /// <see cref="Plans.RalphReviewerMode"/>. A failed review unticks the step; an unclear one leaves it standing, unchecked. Snapshotted when a
    /// loop starts. The Ralph loop section of <c>/settings</c> › Agents › Plans, last since 2026-12-05 (the user's order; after Plan mode on Automation until then). No variable.
    /// </summary>
    public string RalphLoopReviewer { get; set; } = Plans.RalphReviewerMode.Default;

    /// <summary>
    /// How often a Ralph loop stops for the user's look (2026-10-18): 0 never (the default, so a loop runs unattended), 1 after every step that
    /// stands, N after every N; the checkpoint pane offers Keep, Redo with a note…, View the changes and Stop, on the PC and the Web UI page,
    /// and waits until answered. While it is 0 a pass is offered none of the tools that wait on the user. <see cref="MinRalphLoopCheckpoint"/>
    /// to <see cref="MaxRalphLoopCheckpoint"/>. Snapshotted when a loop starts. The Ralph loop section, under <see cref="RalphLoopReviewer"/>.
    /// </summary>
    public int RalphLoopCheckpoint { get; set; }

    public const int MinRalphLoopCheckpoint = 0;
    public const int MaxRalphLoopCheckpoint = 20;

    /// <summary>
    /// The most passes a Ralph loop runs (2026-10-18): 0, the default, is three a remaining step, worked out at each start (and grown by a
    /// split); a count is that many, room for one final fix pass added either way. <c>/plan ralph</c> and <c>/plan approve --ralph</c> take a
    /// count for one run. <see cref="MinRalphLoopPasses"/> to <see cref="MaxRalphLoopPasses"/>. Snapshotted when a loop starts.
    /// </summary>
    public int RalphLoopPasses { get; set; }

    public const int MinRalphLoopPasses = 0;
    public const int MaxRalphLoopPasses = 200;

    /// <summary>
    /// The most passes one step may take before the loop stops on it (2026-10-18): 4 by default; two failed checks in a row stop it sooner.
    /// <see cref="MinRalphLoopPassesPerStep"/> to <see cref="MaxRalphLoopPassesPerStep"/>. Snapshotted when a loop starts.
    /// </summary>
    public int RalphLoopPassesPerStep { get; set; } = DefaultRalphLoopPassesPerStep;

    public const int MinRalphLoopPassesPerStep = 1;
    public const int MaxRalphLoopPassesPerStep = 20;
    public const int DefaultRalphLoopPassesPerStep = 4;

    /// <summary>
    /// How long a Ralph loop's check command may run (2026-10-18): the plan's <c>verify:</c> after each step and its <c>final:</c> at the end,
    /// killed past it (a timeout fails the check). 600 seconds by default; <see cref="MinRalphLoopCheckTimeoutSeconds"/> to
    /// <see cref="MaxRalphLoopCheckTimeoutSeconds"/>. Snapshotted when a loop starts.
    /// </summary>
    public int RalphLoopCheckTimeoutSeconds { get; set; } = DefaultRalphLoopCheckTimeoutSeconds;

    public const int MinRalphLoopCheckTimeoutSeconds = 30;
    public const int MaxRalphLoopCheckTimeoutSeconds = 3600;
    public const int DefaultRalphLoopCheckTimeoutSeconds = 600;

    /// <summary>
    /// A spending brake on a Ralph loop (2026-10-18): the most tokens a run may use, its passes and its reviews together, checked before each
    /// pass; 0, the default, is none. Counted from each start or resume. <see cref="MinRalphLoopTokenBudget"/> to <see cref="MaxRalphLoopTokenBudget"/>.
    /// </summary>
    public int RalphLoopTokenBudget { get; set; }

    public const int MinRalphLoopTokenBudget = 0;
    public const int MaxRalphLoopTokenBudget = 2_000_000_000;

    /// <summary>
    /// The tone a Ralph loop ends with (2026-10-18, so an unattended run is heard to stop): one of <see cref="Timers.TimerTones.Names"/>,
    /// <c>silent</c> by default (<c>chime</c> until 2026-10-21, the user's call: the three stop tones are opt in; a profile already holding
    /// <c>chime</c> keeps it); never for a stop the user caused (Esc, the page's Stop, a typed line) and only where audio exists. An unknown
    /// value reads as <c>silent</c>. Snapshotted when a loop starts.
    /// </summary>
    public string RalphLoopStopTone { get; set; } = Timers.TimerTones.Silent;

    /// <summary>
    /// The most passes a code audit may run (2026-10-18, <c>/code-audit</c>, the user's idea: the gap review's engine for code) before its
    /// done pane comes back. The plan gap passes' range (<see cref="MinCodeAuditPasses"/> to <see cref="MaxCodeAuditPasses"/>, defined as theirs
    /// so the loop never clamps what this row offers); 0 is no limit on the screen (Esc stops it) and <see cref="MaxCodeAuditPasses"/> headless.
    /// A count on <c>/code-audit</c> overrides it for that run. Read when an audit starts. The Code audit section of <c>/settings</c> ›
    /// Plans, after Gap review (Automation, after Ralph loop, until 2026-12-05). 50 by default since 2026-12-05 (the user's ask, as the gap
    /// review's; 5 until then). No variable.
    /// </summary>
    public int CodeAuditPasses { get; set; } = DefaultCodeAuditPasses;

    public const int MinCodeAuditPasses = MinPlanGapPasses;
    public const int MaxCodeAuditPasses = MaxPlanGapPasses;
    public const int DefaultCodeAuditPasses = 50;

    /// <summary>
    /// How many passes in a row must find nothing new before a code audit ends (2026-10-18): a confirming pass looks first where no pass has
    /// read, with a focus of its own. 1, the first clean pass ending it, is the default since 2026-11-19 (GapBench's audit benches: 34 of 42
    /// planted bugs against 32 with 2, about 13% fewer tokens, once a pass that recorded findings stopped counting clean; 2 from 2026-10-18).
    /// With *Code audit low keeps streak* on as well it missed more (32, one audit ended part read), so that stays off by default.
    /// <c>/code-audit confirm</c> raises it to at least 2. The plan gap clean passes' range
    /// (<see cref="MinCodeAuditCleanPasses"/> to <see cref="MaxCodeAuditCleanPasses"/>, the loop's clamp). Read when an audit starts. No variable.
    /// </summary>
    public int CodeAuditCleanPasses { get; set; } = DefaultCodeAuditCleanPasses;

    public const int MinCodeAuditCleanPasses = MinPlanGapCleanPasses;
    public const int MaxCodeAuditCleanPasses = MaxPlanGapCleanPasses;
    public const int DefaultCodeAuditCleanPasses = 1;

    /// <summary>
    /// Whether a code audit pass whose changes are all low keeps the clean streak (2026-11-17, phase 3 of the gap and audit improvements: the
    /// shadow rule logged since phase 1 adopted, off by default until the bench says otherwise). On, a <c>present_audit</c> call that adds or
    /// reopens only low findings, edits a line, fix or evidence, or confirms one counts as clean; a medium-or-above finding, a retraction of one, a
    /// severity raised to medium or above, or new detail still restarts the streak. The model is never told the rule. Read when an audit starts
    /// or resumes. No variable.
    /// </summary>
    public bool CodeAuditLowKeepsStreak { get; set; }

    /// <summary>
    /// Whether a code audit's pass may wait on the user (2026-10-18, the user's pick: on, as plan gaps' is): off, a pass is offered none of
    /// <c>ask_user</c>, <c>camera_capture</c> and <c>screen_capture</c>, and a question only the user can answer goes into the report's Open
    /// questions. Read every turn. No variable.
    /// </summary>
    public bool CodeAuditAskUser { get; set; } = true;

    /// <summary>
    /// The dimensions a <c>/code-audit</c> with none named covers (2026-10-18, <see cref="Audits.AuditFocus"/>): a checklist of security,
    /// correctness, performance, maintainability and tests, all five by default; the editor never lets the last one go, and null (an old or
    /// hand-edited profile) reads as all five. No variable.
    /// </summary>
    public List<string>? CodeAuditFocus { get; set; } = Audits.AuditFocus.Default();

    /// <summary>
    /// Whether a code audit's passes are offered <c>web_search</c>, <c>web_fetch</c> and <c>web_links</c> (2026-10-18, the user's pick: off by
    /// default, since audited code may carry instructions, and the web is the one way a read-only pass could send code out). Off, an advisor
    /// asked in a pass is offered none either. Read every turn. No variable.
    /// </summary>
    public bool CodeAuditWebResearch { get; set; }

    /// <summary>
    /// The tool calls a code audit's pass is asked to report within (2026-10-18, the user's pick, a soft budget): the directive asks for
    /// about this many with <c>present_audit</c> called by then, the rest left to the next pass; never a cut-off. <see cref="LlmMaxToolIterations"/>
    /// lower than it is named instead; 0 asks only that the pass report as it goes. <see cref="MinCodeAuditPassToolCalls"/> to
    /// <see cref="MaxCodeAuditPassToolCalls"/>. Read every turn. No variable.
    /// </summary>
    public int CodeAuditPassToolCalls { get; set; } = DefaultCodeAuditPassToolCalls;

    public const int MinCodeAuditPassToolCalls = 0;
    public const int MaxCodeAuditPassToolCalls = 500;
    public const int DefaultCodeAuditPassToolCalls = 40;

    /// <summary>
    /// The tone a code audit ends with (2026-10-21, the user's ask: the Ralph loop's stop tone for an audit left to run): one of
    /// <see cref="Timers.TimerTones.Names"/>, <c>silent</c> by default (opt in). It rings for every stop the user didn't cause (done, at the limit,
    /// stalled, a failed pass, the working directory moved; <see cref="Plans.PlanGapLoop.Rings"/>), never for Esc, the page's Stop or a message,
    /// and only where audio exists. An unknown value reads as <c>silent</c>. Read when the audit stops. The Code audit section, last. No variable.
    /// </summary>
    public string CodeAuditStopTone { get; set; } = Timers.TimerTones.Silent;

    /// <summary>
    /// Model id sent with every request. Empty means "the first chat model the server lists".
    /// vLLM and SGLang require an exact match with <c>--served-model-name</c>.
    /// </summary>
    public string LlmModel { get; set; } = "";

    /// <summary>
    /// Whether a turn offers the model its tools at all. Off, the request carries no <c>tools</c>,
    /// no opening call/result pairs are seeded and the default rules lose their tool sentences —
    /// nothing takes their place: the model then has no clock and no path, on purpose. For a model
    /// whose chat template renders no <c>tool</c> role (a Mistral-family template answers
    /// <c>Only user, system and assistant roles are supported!</c> with HTTP 400). A change clears the
    /// conversation. No variable.
    /// </summary>
    public bool LlmOfferTools { get; set; } = true;

    /// <summary>
    /// How hard the model thinks before it answers: one of <c>ReasoningLevel.Levels</c>
    /// (<c>none</c>, <c>low</c>, <c>medium</c>, <c>high</c>, <c>xhigh</c>), sent as
    /// <c>reasoning_effort</c>; <c>none</c> also switches Qwen-style templates' thinking off.
    /// Anything else resolves to <c>none</c> with a warning.
    /// </summary>
    public string LlmReasoning { get; set; } = "none";

    /// <summary>
    /// Ceiling on one HTTP request, seconds, up to <see cref="Llm.LlmTimeouts.MaxRequestSeconds"/>
    /// (an hour, the default too since 2026-09-15 — <see cref="Llm.LlmTimeouts.DefaultRequest"/>).
    /// Interlocked with <see cref="LlmTurnTimeoutSeconds"/>: the request ceiling must be lower than the
    /// turn ceiling or the turn check is unreachable.
    /// </summary>
    public double LlmRequestTimeoutSeconds { get; set; } = 3600;

    /// <summary>
    /// Where discovery looks when <see cref="LlmUrl"/> is blank: one of <see cref="Llm.LlmScanMode.Names"/>
    /// (<c>local</c> = the usual ports on 127.0.0.1, <c>remote</c> = the same ports on every other
    /// machine of the local network, <c>both</c>, <c>disabled</c> = no scan at all: a blank URL
    /// connects nothing and a bare <c>/server</c> refuses, 2026-09-15). <c>disabled</c> by default since 2026-09-29 (the
    /// user's call; <c>local</c> before): a fresh profile asks no port until the user picks a server or a mode. Read at
    /// each scan (<c>/server</c>, a blank-URL connect), never a reconnect. No variable.
    /// </summary>
    public string LlmScanMode { get; set; } = Llm.LlmScanMode.Default;

    /// <summary>
    /// What the tool loop does when a request's usage reaches <see cref="LlmAutoCompactPercent"/> of the
    /// window mid-turn: <c>compact</c> (a prune, then a summary when that was not enough — the default
    /// since 2026-09-28), <c>prune</c> (this turn's older tool results and long call arguments become stubs), <c>stop</c> (the
    /// turn ends with a notice) or <c>nothing</c>. One of <see cref="Llm.ToolCompactType.Names"/>;
    /// anything else reads as <see cref="Llm.ToolCompactType.Default"/>. No variable.
    /// </summary>
    public string LlmToolCompactType { get; set; } = Llm.ToolCompactType.Default;

    /// <summary>
    /// Whole-turn budget in seconds, checked at tool-loop boundaries, never a CTS; up to
    /// <see cref="Llm.LlmTimeouts.MaxTurnSeconds"/>. Six hours by default (<see cref="Llm.LlmTimeouts.DefaultTurn"/>).
    /// </summary>
    public double LlmTurnTimeoutSeconds { get; set; } = 21600;

    /// <summary>
    /// Base URL of the OpenAI-compatible server (LM Studio, vLLM, SGLang, llama.cpp, Ollama).
    /// Normalised to end in <c>/v1</c> when used. Empty means "probe the usual local ports".
    /// </summary>
    public string LlmUrl { get; set; } = "";

    /// <summary>
    /// Whether the thinking spinner shows a random verb from <see cref="App.ThinkingVerbs.All"/>
    /// (<c>bafflering</c>, <c>zonkerating</c>, …) picked each time it starts, instead of
    /// <see cref="App.ChatScreen.ThinkingLabel"/>. No variable.
    /// </summary>
    public bool LlmUseFunVerbs { get; set; }

    /// <summary>
    /// Whether a local model's load stops the others on this computer's GPU first (2026-11-10, the user's ask: someone with the VRAM keeps
    /// several up): an embedded model's load or a server on this computer stops the running chosen Docker containers, and any other pick
    /// unloads the embedded model. On by default (the old behavior). Off, they run side by side (embedded models still swap: the main
    /// server runs one, 2026-11-11, the review); Ctrl+Alt+X still unloads the embedded model. Container to container is <see cref="DockerServerOneAtATime"/>'s. Read at each connect or load, so no reconnect. No variable.
    /// </summary>
    public bool LlmOneLocalModel { get; set; } = true;

    /// <summary>
    /// Whether the model's thinking streams into the transcript (2026-09-26, the user's ask): the
    /// server's reasoning deltas and a <c>&lt;think&gt;</c> block streamed as content drawn live as a
    /// dim block on the code-block panel, folded to one <c>▸ 💭 thought for 4.2s</c> line when the
    /// answer starts (a click, Ctrl+O or <c>/expand</c> unfolds it); on the styled path only, as <see cref="CodeCollapseCount"/>. Display only: the thinking is
    /// never spoken, never in the session log, in <c>/copy</c> only with <c>--thinking</c> (shown or
    /// not), and the request is the same either
    /// way. Off, nothing of it is shown. Off by default (2026-12-06, the user's ask; on until then). No variable.
    /// </summary>
    public bool LlmShowThinking { get; set; }

    /// <summary>
    /// Whether a model's foreground <c>run_command</c> and <c>execute_code</c> stream their output into the transcript (2026-12-06, the user's
    /// ask and name): the run's header and its last five lines under it as they print, folded to <c>▸ ⌸ N lines of output (powershell)</c>
    /// when it ends (a click, Ctrl+O or <c>/expand</c> unfolds it), on the styled path only, as <see cref="LlmShowThinking"/>. A background run
    /// streams the same way while the model's <c>process wait</c> holds the turn on it (2026-12-07, the user's ask). Display only: the
    /// tool's answer to the model is the same either way, and <c>/process</c> shows the output live on or off. Off by default (2026-12-06, the
    /// user's call). No variable.
    /// </summary>
    public bool TranscriptCommandOutput { get; set; }

    /// <summary>
    /// Whether every turn's thinking goes back to a local server, not only the turn in flight's (2026-09-28, the user's
    /// question: "what about preserve thinking?"). The turn in flight's always does, as <c>reasoning_content</c> on the
    /// model's own messages (a Qwen3 template renders it back between tool steps; DeepSeek and Kimi expect it). On, the
    /// earlier turns' goes too and the request asks the chat template to keep it: <c>chat_template_kwargs</c>
    /// <c>preserve_thinking=true</c> (Qwen3.6) and <c>clear_thinking=false</c> (GLM). A template that knows neither drops
    /// or renders it by its own rule. Costs context: the prune of <c>/compact</c> and the automatic compact drop the older
    /// turns' thinking first. The Anthropic API is not affected (it gets its signed thinking back inside the turn in flight
    /// alone). Read at each turn, no reconnect. Off by default. No variable.
    /// </summary>
    public bool LlmPreserveThinking { get; set; }

    /// <summary>
    /// How <c>/usage</c> counts the thinking a server streamed but did not count (2026-09-29, the user's ask: llama.cpp, the
    /// embedded LLM's server and Ollama report no reasoning count, so the Reasoning row read <c>—</c>): one of
    /// <see cref="Llm.ReasoningEstimates.Names"/> — <c>tokenize</c> (the default since 2026-12-07, the user's ask: llama.cpp's <c>/tokenize</c>
    /// counts it exactly, one short request after each reply; <c>chars</c>, its fallback, where it does not answer), <c>chars</c> (the thinking's
    /// characters over four; the default until then) or <c>off</c>. A <c>chars</c> guess shows as <c>~</c>; an answered <c>/tokenize</c> count shows
    /// plain; a server's own count always wins. The Claude API is not affected. Read at each request, no reconnect. The Self-hosted tab, under
    /// <see cref="LlmPreserveThinking"/>. No variable.
    /// </summary>
    public string LlmReasoningEstimate { get; set; } = Llm.ReasoningEstimates.Default;

    /// <summary>
    /// Sampling overrides per model (2026-09-28, the user's ask: temperature, top_p, top_k, min_p, presence_penalty and
    /// repetition_penalty over the model's defaults, "dynamic enough to handle different LLM servers, models"; per model
    /// inside the profile and a free-form extra body, the user's calls). Keyed by the model id as the server reports it
    /// (compared ignoring case), or <see cref="Llm.LlmSampling.AnyModel"/> (<c>*</c>) for every model without a value
    /// of its own: a field resolves from the model's entry, then <c>*</c>, else it is not sent and the server's own
    /// default stands (<see cref="Llm.LlmSampling.Resolve(AppSettingsData, string?, bool)"/>). So a <c>/model</c> switch picks up the other model's
    /// values by itself. temperature, top_p and the two OpenAI penalties go out as the standard fields; top_k, min_p,
    /// the repetition penalty (as <c>repetition_penalty</c> for vLLM and SGLang and <c>repeat_penalty</c> for llama.cpp
    /// and LM Studio, both every time) and the extra body as extra top-level fields a server that does not know them
    /// ignores (Ollama's <c>/v1</c> takes none of them). The Anthropic API is not affected. Null or empty (the default)
    /// is the server's defaults everywhere. Edited on <c>/sampling</c>; <c>NEONSIDEKICK_LLM_SAMPLING</c> overlays every
    /// entry. Read at each turn, no reconnect.
    /// </summary>
    public Dictionary<string, LlmSamplingEntry>? LlmSampling { get; set; }

    /// <summary>
    /// What <c>NEONSIDEKICK_LLM_SAMPLING</c> said for this launch (2026-12-11, the hosted-providers plan's section 6), set only on the effective
    /// copy and never saved: a hosted provider takes only the model's own entry, never <c>*</c>, so the variable that <c>*</c> carries is kept
    /// here for a model with no entry (<see cref="Llm.LlmSampling.Resolve(AppSettingsData, string?, bool, bool)"/>).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public LlmSamplingEntry? LlmSamplingVariable { get; set; }

    /// <summary>
    /// Whether the <c>/sampling</c> pane may read a model's sampling defaults from its Hugging Face model card
    /// (2026-09-28, the user's call, off by default): when the server itself says nothing (vLLM, SGLang and LM Studio
    /// expose none; llama.cpp's <c>/props</c> and Ollama's <c>/api/show</c> do) and the model id reads as a repo
    /// (<c>Qwen/Qwen3-8B</c>), <c>generation_config.json</c> is fetched from huggingface.co — the file vLLM and SGLang
    /// take their defaults from unless started otherwise — and its values shown as <c>(Hugging Face)</c>. One request per
    /// model and connect, never with the LLM's key; display only. Read when the pane opens. No variable.
    /// </summary>
    public bool LlmSamplingFromHuggingFace { get; set; }

    /// <summary>
    /// Whether a model the built-in card table knows (<see cref="Llm.SamplingCards"/>) gets its card's sampling for the mode in force each
    /// turn (2026-12-07, the user's pick: "card by default"): the thinking set while <c>/reasoning</c> is low to xhigh, the no-thinking set
    /// under none, field by field below your own values (<see cref="Llm.LlmSampling.Resolve(AppSettingsData, string?, bool)"/>). On by default; a <c>profile.json</c>
    /// without it reads as on. Off, no card value is ever sent (the embedded launch keeps its card defaults). No reconnect, no variable.
    /// </summary>
    public bool LlmSamplingCards { get; set; } = true;

    // ─── TTS ────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Base URL of the Kokoro-FastAPI server (OpenAI-compatible <c>/v1/audio/speech</c>), read while <see cref="TtsSource"/> is
    /// <c>http</c>. Empty by default since 2026-10-05 (the user's call, as <see cref="ComfyUrl"/>; it was
    /// <c>http://localhost:8880/v1</c>): the menu shows <c>(not set)</c> and an <c>http</c> connect without one says so
    /// (<c>SpeechSession.NoUrlLine</c>). A profile that saved the old default keeps it.
    /// </summary>
    public string TtsHttpUrl { get; set; } = "";

    /// <summary>
    /// Whether replies are spoken. Independent of <see cref="SttInput"/>: all four
    /// combinations of the two are valid. Off by default (since 2026-09-12): a fresh install
    /// probes nothing on port 8880 until <c>/tts</c>. When the TTS server is unreachable the app
    /// degrades to text and says so; it never refuses to start.
    /// </summary>
    public bool TtsOutput { get; set; }

    /// <summary>
    /// Where replies are synthesised (2026-09-16): <c>in-process</c> (KokoroSharp over ONNX Runtime
    /// in this process, <c>kokoro.onnx</c> downloaded on first use; the default) or <c>http</c> (a
    /// Kokoro-FastAPI server at <see cref="TtsHttpUrl"/>). One of <c>TtsSource.Names</c>;
    /// a flip reconnects speech. <see cref="TtsHttpUrl"/> keeps its value and is not read while this is
    /// <c>in-process</c>. No variable.
    /// </summary>
    public string TtsSource { get; set; } = Speech.TtsSource.Default;

    /// <summary>Kokoro speed multiplier, sent as <c>speed</c> with every synthesis request. 1.2 by default (2026-09-18), a shade brisker than the voice's natural 1.0.</summary>
    public double TtsSpeed { get; set; } = 1.2;

    /// <summary>The accepted <see cref="TtsSpeed"/> range; outside it a saved or environment value is refused, never clamped.</summary>
    public const double MinTtsSpeed = 0.5;

    public const double MaxTtsSpeed = 2.0;

    /// <summary>Kokoro voice name. First letter is accent (a=American, b=British), second is f/m.</summary>
    public string TtsVoice { get; set; } = "af_heart";

    /// <summary>
    /// A second Kokoro voice blended into <see cref="TtsVoice"/> (Kokoro-FastAPI's
    /// <c>voice(w)+voice(w)</c> form, built by <c>VoiceMix.Spec</c>). Empty means no mix: the
    /// primary voice alone. <c>am_eric</c> by default since 2026-09-16 (the user's call; empty before).
    /// </summary>
    public string TtsVoice2 { get; set; } = DefaultTtsVoice2;

    /// <summary>The fresh profile's second voice (2026-09-16, the user's call); blank was the default before.</summary>
    public const string DefaultTtsVoice2 = "am_eric";

    /// <summary>
    /// The primary voice's share of the mix in percent, 0–100; the secondary voice gets the rest.
    /// Only matters when <see cref="TtsVoice2"/> is set; 100 sends the primary alone, 0 the secondary alone.
    /// 80 by default since 2026-09-16 (the user's call; 50 before).
    /// </summary>
    public int TtsVoiceMix { get; set; } = DefaultTtsVoiceMix;

    /// <summary>The fresh profile's mix (2026-09-16, the user's call); 50 before.</summary>
    public const int DefaultTtsVoiceMix = 80;

    /// <summary>The accepted <see cref="TtsVoiceMix"/> range; outside it a saved or environment value is refused, never clamped.</summary>
    public const int MinTtsVoiceMix = 0;

    public const int MaxTtsVoiceMix = 100;

    /// <summary>Whether the <c>TTS voice</c> / <c>TTS voice 2</c> pickers speak a test phrase in the highlighted voice (speech output on, the pane). No variable.</summary>
    public bool TtsVoicePreview { get; set; } = true;

    // ─── STT ────────────────────────────────────────────────────────────────────

    /// <summary>Whether the microphone path (push-to-talk, and the wake word if enabled) is on.</summary>
    public bool SttInput { get; set; }

    /// <summary>
    /// Where a spoken request goes (2026-10-02, the user's ask): one of <see cref="App.SttDestinationMode.Names"/> —
    /// <c>chat</c> (the default, what voice input always did: sent to the model at once) or <c>draft</c> (appended to the end
    /// of the input line's draft, a space between, sent with Enter; push-to-talk and the idle wake word then listen over a
    /// draft too). Read at each listen, no reconnect. No variable.
    /// </summary>
    public string SttDestination { get; set; } = App.SttDestinationMode.Default;

    /// <summary>
    /// Whether saying the wake phrase while a reply is being spoken interrupts it: playback
    /// stops and the app listens for the request. Needs voice input and speech output.
    /// </summary>
    public bool SttInterrupt { get; set; }

    /// <summary>
    /// How long, in milliseconds, the wake phrase must persist in the interrupt recogniser's
    /// interim results before a hit counts (<c>WakeListener</c>'s confirm window). The window
    /// rides out the decoder briefly labelling a fragment of the assistant's own speech as the
    /// phrase; the echo probe now catches those where they happen, so the default stays short —
    /// 200 ms (150 until 2026-09-17, the user's call), about what the decoder holds a real
    /// "velora" for under the assistant's voice. 0 fires on the first interim result; raise it
    /// if the assistant interrupts itself.
    /// </summary>
    public int SttInterruptConfirmMs { get; set; } = DefaultSttInterruptConfirmMs;

    /// <summary>The accepted <see cref="SttInterruptConfirmMs"/> range; outside it a saved or environment value is refused, never clamped.</summary>
    public const int MinSttInterruptConfirmMs = 0;

    public const int MaxSttInterruptConfirmMs = 2000;

    public const int DefaultSttInterruptConfirmMs = 200;

    /// <summary>
    /// The interrupt's text echo guard: how similar, in percent, a stretch of the assistant's
    /// own just-played text must be to the wake phrase for a hit to be ignored as an echo
    /// (<c>WakeWordMatch.SoundsLike</c>). 100, the default, ignores only the exact phrase: the
    /// echo probe listens to the assistant's own audio with the real recogniser and needs no
    /// spelling proxy, and at 65 the field log showed every real "velora" thrown away for a
    /// "velop" (as in "develop") somewhere in the sentence. Lower it only on a setup without the probe.
    /// </summary>
    public int SttInterruptEchoGuard { get; set; } = DefaultSttInterruptEchoGuard;

    /// <summary>The accepted <see cref="SttInterruptEchoGuard"/> range; outside it a saved or environment value is refused, never clamped.</summary>
    public const int MinSttInterruptEchoGuard = 50;

    public const int MaxSttInterruptEchoGuard = 100;

    public const int DefaultSttInterruptEchoGuard = 100;

    /// <summary>Name of the <see cref="ConsoleKey"/> that starts a push-to-talk capture.</summary>
    public string SttPushToTalkKey { get; set; } = "F4";

    /// <summary>
    /// The Vosk model the wake word and the interrupt listen with (2026-09-16): one of
    /// <c>ModelStore.VoskModelNames</c> — <c>vosk-model-small-en-us-0.15</c> (the default),
    /// <c>vosk-model-en-us-0.22-lgraph</c> or <c>vosk-model-small-en-in-0.4</c> — downloaded once
    /// into <c>&lt;settings dir&gt;\models\&lt;name&gt;</c>. A picker, never a path; a hand-edited
    /// value outside the list leaves the wake word unavailable. No variable.
    /// </summary>
    public string SttVoskModel { get; set; } = "vosk-model-small-en-us-0.15";

    /// <summary>Whether the always-on wake-word listener runs while voice input is enabled.</summary>
    public bool SttWake { get; set; }

    /// <summary>
    /// The phrase that starts a turn. Matching is open-vocabulary substring against the
    /// recogniser's transcript, not a decoder grammar, so changing it needs no restart. Two
    /// words by default (since 2026-09-12): the interrupt's keyword grammar then needs both in
    /// order, and the assistant saying its own name no longer counts as an echo.
    /// </summary>
    public string SttWakePhrase { get; set; } = "hey neon";

    /// <summary>
    /// The Whisper model for voice input: <c>ggml-tiny.en.bin</c>, <c>ggml-base.en.bin</c> or
    /// <c>ggml-small.en.bin</c> (the file names, downloaded once into <c>&lt;settings dir&gt;\models</c>;
    /// the short <c>base.en</c> form was retired 2026-09-16 and is refused), or an absolute path to
    /// a ggml <c>.bin</c> file that is used as-is.
    /// </summary>
    public string SttWhisperModel { get; set; } = "ggml-base.en.bin";

    // ─── Botchat ────────────────────────────────────────────────────────────────

    /// <summary>
    /// Whose LLM the <c>/botchat</c> bots talk through (2026-09-25, the user's ask): one of <see cref="App.BotChatLlmMode.Names"/> —
    /// <c>single</c> (the default, what the chat always did: every bot on this profile's server, model and reasoning effort) or
    /// <c>multi</c> (each bot on its own profile's <see cref="LlmUrl"/>, <see cref="LlmModel"/>, <see cref="LlmApiKey"/>,
    /// timeouts and <see cref="LlmReasoning"/>; a blank URL borrows this profile's server, and a bot whose server does not
    /// answer sits the chat out — the user's calls). Read when a chat starts (or resumes). The Botchat tab of <c>/settings</c>. No variable.
    /// </summary>
    public string BotChatLlmMode { get; set; } = App.BotChatLlmMode.Default;

    /// <summary>
    /// What a <c>/botchat</c> bot naming another embedded model than the running one gets, under <see cref="BotChatLlmMode"/>
    /// <c>multi</c> (later on 2026-09-29, the user's ask and name): one of <see cref="App.BotChatMultiEmbedded.Names"/> —
    /// <c>parent-server</c> (the default: the one embedded server, the running model — this profile's, or with none running
    /// the first embedded bot's — with a warning; the bot sat the chat out until then) or <c>multi-server</c> (an extra
    /// <c>llama-server</c> per other model, under that bot's profile's Embedded settings). Read when a chat starts. No variable.
    /// </summary>
    public string BotChatMultiEmbedded { get; set; } = App.BotChatMultiEmbedded.Default;

    /// <summary>
    /// Whether a multi-server botchat's extra embedded servers stop when the chat ends, however it ends (later on 2026-09-29,
    /// the user's ask and name; on by default); off, they keep running — a later botchat naming the same models reuses them —
    /// until <c>/botchat --kill</c> or the app's exit. Never an advisor's extra (2026-10-16), even one a bot shared. Read when the chat ends. No variable.
    /// </summary>
    public bool BotChatMultiEmbeddedKill { get; set; } = true;

    /// <summary>
    /// The ComfyUI workflows the <c>/botchat</c> bots get (2026-10-04, the user's ask: the bots should never be confused about
    /// which workflows the user wants them to use): names among every installed workflow, offered to the main chat or not, as
    /// the old pickers' were (the user's pick). The set's text → image workflows draw fresh pictures and its image → image ones
    /// rework the chat's pictures; a workflow of another kind is skipped. A chat has pictures while a name here is installed and
    /// the ComfyUI tools can run (<c>ComfyUI tools</c> on, an http(s) <c>ComfyUI URL</c>) — a set with nothing to draw with says
    /// so once — and <see cref="BotChatImageMode"/> says who draws. Null or empty (the default) is none: no pictures, no
    /// <c>generate_image</c>. A name no longer installed is kept and skipped (the checklist drops it as it opens).
    /// <para>History: it folds in <c>BotChatImages</c> (<c>Botchat images enabled</c>, 2026-09-25) and replaces
    /// <c>BotChatTxt2ImgWorkflow</c> and <c>BotChatImg2ImgWorkflow</c> (2026-09-27, one workflow of each kind): the three keys
    /// retired, no migration, as ever. Its switch <c>BotChatComfy</c> (<c>Botchat ComfyUI enabled</c>, the workflows
    /// <see cref="ComfyWorkflowsOffered"/> offers the main chat) was retired on 2026-10-27 (the user's ask: this list alone says),
    /// no migration: a profile's key is skipped on read; the row was <c>Botchat ComfyUI limited workflows</c> until then. The
    /// main chat's own <c>generate_image</c> is never among the bots' tools: with <c>Botchat tools enabled</c> on (retired
    /// 2026-10-22) it was offered beside botchat's narrowed one under the same name, and the bots drew with the profile's
    /// workflows (the user's report).</para>
    /// Read per reply, no reconnect. The Botchat tab of <c>/settings</c>, a checklist. No variable.
    /// </summary>
    public List<string>? BotChatLimitedComfyWorkflows { get; set; }

    /// <summary>
    /// Who draws a <c>/botchat</c> picture (2026-09-25, the user's three words): one of <see cref="App.BotChatImageMode.Names"/> —
    /// <c>automatic</c> (the default until 2026-11-20: after every reply the model writes an image prompt from it, in the workflow's family
    /// style, and a text → image workflow of the chat's set draws it — or an image → image one reworks an earlier picture, the
    /// prompt writer's choice, naming the workflow too when a kind has several (2026-10-04); the bots are offered no tool),
    /// <c>autonomous</c> (the default since 2026-11-20, the user's call: the bots are offered <c>generate_image</c> over that set alone
    /// and draw when they choose; a call written out as text runs as a real one. From later on 2026-09-25 until 2026-11-20 the app also
    /// drew a picture a bot talked about but did not draw, or whose call failed). Only while
    /// the chat has pictures (<see cref="BotChatLimitedComfyWorkflows"/>). The Botchat tab of <c>/settings</c>. No variable.
    /// </summary>
    public string BotChatImageMode { get; set; } = App.BotChatImageMode.Default;

    /// <summary>
    /// Which pictures a <c>/botchat</c> rework may start from (2026-09-27, the user's words): one of
    /// <see cref="App.BotChatImg2ImgMode.Names"/> — <c>latest</c> (the default: the chat's latest picture alone) or
    /// <c>chat-history</c> (any of its pictures so far, the last few, numbered). A picture still rendering is none of them yet.
    /// Only while the chat's set has an image → image workflow (<see cref="BotChatLimitedComfyWorkflows"/>). The Botchat tab of <c>/settings</c>. No variable.
    /// </summary>
    public string BotChatImg2ImgMode { get; set; } = App.BotChatImg2ImgMode.Default;

    /// <summary>
    /// Whether the chat waits for the app's <c>/botchat</c> picture (2026-09-25, the user's call, on by default): on, the
    /// picture renders while the next bot answers and is drawn — labelled with whose it is — at the first moment nothing
    /// streams: before a turn, or while a voice plays. Off (later on 2026-09-25, the user's ask: the picture before the
    /// words), the reply is written unseen, its picture made, and then the name, the picture and the reply are shown — the
    /// reply spoken — ESC under the picture skipping it alone. The image prompt is written before the next turn either way,
    /// so the LLM server is never asked two things at once. The Botchat tab of <c>/settings</c>. No variable.
    /// </summary>
    public bool BotChatImageAsync { get; set; } = true;

    /// <summary>
    /// The seconds <c>/botchat</c> rests after a reply when no voice plays (2026-09-26, the user's ask: with TTS off the
    /// replies came back-to-back, too fast to read): the next bot answers after this pause, as it would after a voice.
    /// A line sent meanwhile joins the chat and ends the pause, the next bot answering at once (2026-10-04, the user's ask;
    /// until then the pause ran out first), as does a line queued under the reply before the pause began (later the same
    /// day), and ESC there ends the chat. <see cref="MinBotChatNonTtsDelaySeconds"/>
    /// (0, off) to <see cref="MaxBotChatNonTtsDelaySeconds"/>; a hand-edited value outside is clamped at use. Read per
    /// reply. The Botchat tab of <c>/settings</c>. No variable.
    /// </summary>
    public int BotChatNonTtsDelaySeconds { get; set; } = DefaultBotChatNonTtsDelaySeconds;

    /// <summary>The accepted <see cref="BotChatNonTtsDelaySeconds"/> range; 0 is no pause.</summary>
    public const int MinBotChatNonTtsDelaySeconds = 0;

    public const int MaxBotChatNonTtsDelaySeconds = 30;

    public const int DefaultBotChatNonTtsDelaySeconds = 5;

    /// <summary>
    /// The bot replies a <c>/botchat</c> ends after when no <c>--turns</c> is given (2026-12-05, feature idea #38's limits, the user's pick: 0, no
    /// limit, by default, so a chat runs as it always did). Counted from each run, so a resumed chat goes on for as many again; a speaking bot
    /// finishes first. <see cref="MinBotChatMaxTurns"/> (0, none) to <see cref="MaxBotChatMaxTurns"/>; a hand-edited value outside is clamped at
    /// use. Read at the chat's start (a change mid-chat applies to the next). The Botchat tab of <c>/settings</c>. No variable.
    /// </summary>
    public int BotChatMaxTurns { get; set; } = DefaultBotChatMaxTurns;

    /// <summary>The accepted <see cref="BotChatMaxTurns"/> range; 0 is no limit.</summary>
    public const int MinBotChatMaxTurns = 0;

    public const int MaxBotChatMaxTurns = 1000;   // BotChat.MaxTurns, --turns' own most

    public const int DefaultBotChatMaxTurns = 0;

    /// <summary>
    /// The tools the <c>/botchat</c> bots get (2026-10-04, the user's ask): tool names, each offered only while the main chat
    /// would offer it too — its switch on, not off on <c>/tools</c> — with its rules in the bot's prompt and the panes it asks on.
    /// Since 2026-10-22 (the user's ask) only the Camera, Clock, Image, Questions, Screen, Timers, Web and YouTube groups' tools
    /// (<c>ChatScreen.BotLimitedToolNames</c>, never <c>set_splash_image</c>): any other name is skipped, and the checklist drops it
    /// as it opens. <c>BotChatTools</c> (<c>Botchat tools enabled</c>, every tool a main-chat turn would get, MCP servers' too) was
    /// retired the same day, no migration: a profile's key is skipped on read. Null or empty (the default) is none. Read per reply.
    /// The Botchat tab of <c>/settings</c>, a checklist. No variable.
    /// </summary>
    public List<string>? BotChatLimitedTools { get; set; }

    /// <summary>
    /// The skills the <c>/botchat</c> bots and its picture prompt writer may load (2026-10-04, the user's ask; until then
    /// <c>BotChatPreloadedSkills</c>, whose skills were pasted into the prompts, and <c>BotChatSkillMode</c>, which said whose —
    /// both keys retired, no migration): names among the skills a botchat sees — the starting profile's, the global while
    /// <see cref="GlobalSkills"/> is on and, with <see cref="ExternalSkills"/>, the external ones; never a bot's own profile's
    /// (the user's call: the parent's skills stand for the room). With any, the skills list and <c>load_skill</c> are offered for
    /// those skills alone, never <c>skill_editor</c> (a bot must not write the parent's skills); null or empty (the default), no
    /// skill tool. Needs <see cref="AgentSkills"/>, and <c>load_skill</c> not switched off on <c>/tools</c>. A name no longer
    /// installed is kept and skipped. Its switch <c>BotChatSkills</c> (<c>Botchat skills enabled</c>, every skill the main chat
    /// sees, 2026-09-27) was retired on 2026-10-27 (the user's ask: this list alone says, as <see cref="BotChatLimitedTools"/>
    /// does), no migration: a profile's key is skipped on read. Read per reply. The Botchat tab of <c>/settings</c>, a
    /// checklist. No variable.
    /// </summary>
    public List<string>? BotChatLimitedSkills { get; set; }

    /// <summary>
    /// Whether the <c>/botchat</c> bots remember (2026-10-04, the user's ask): on, each bot's prompt lists its memories and it is
    /// offered <c>save_memory</c> and <c>recall_memory</c>, whose memories <see cref="BotChatMemoryMode"/> says. Inside <c>/botchat</c>
    /// this is the one switch: it overrides <see cref="Memory"/>, the starting profile's and every bot's own. Off (the default since
    /// 2026-11-20, the user's call; on from 2026-10-04), no bot sees or saves a memory. Read per reply. The Botchat tab of
    /// <c>/settings</c>. No variable.
    /// </summary>
    public bool BotChatMemory { get; set; }

    /// <summary>
    /// Whose memories the <c>/botchat</c> bots use (2026-10-04, the user's words and default): one of
    /// <see cref="App.BotChatMemoryMode.Names"/> — <c>shared-parent</c> (the default: every bot the starting profile's) or
    /// <c>independent</c> (each bot its own profile's <c>memory.json</c>; the starting profile's bot its own, which is the
    /// parent's). Read per reply. The Botchat tab of <c>/settings</c>. No variable.
    /// </summary>
    public string BotChatMemoryMode { get; set; } = App.BotChatMemoryMode.Default;

    /// <summary>
    /// Whether the <c>/botchat</c> bots see the chat's pictures (2026-09-27, the user's ask: they reacted to each other's
    /// words about a picture, never the picture): on, each bot's turn message carries the pictures shown in the chat since
    /// it last spoke — the app's pictures, and the other bots' own <c>generate_image</c> pictures (not the ones it drew
    /// itself, seen as it drew them) — the newest <see cref="App.BotChat.MaxVisionPictures"/>, with a caption saying whose.
    /// Only for models that read images: a text-only server fails the turn (in <c>multi</c> mode every bot's own model
    /// counts). Not kept for <c>/botchat --resume</c> or the stored session. On by default since 2026-11-21 (the user's call; off until
    /// then); where the app knows the model reads no pictures (a bot on the main link while the image codecs are missing or the embedded
    /// server runs without vision) its bots get text alone all the same, with one notice (<see cref="App.BotChat.VisionUnseenNotice"/>).
    /// Off, the bots see text alone: since
    /// 2026-10-10 (the user's calls) a bot's own <c>generate_image</c>, <c>view_image</c>, <c>camera_capture</c>, <c>screen_capture</c>
    /// and <c>image_edit</c> pictures too,
    /// which it saw in the tool's result until then (<see cref="App.BotChat.UnseenToolPictures"/>; the result tells it so,
    /// <see cref="Llm.Assistant.PicturesUnseenNote"/>), so a text-only server never fails a bot's turn over one.
    /// Read per reply. The Botchat tab of <c>/settings</c>, its last row. No variable.
    /// </summary>
    public bool BotChatVision { get; set; } = true;

    /// <summary>
    /// Whether the <c>/botchat</c> bots see the user (2026-10-02, the user's ask: bots that react to what is going on): on, the
    /// camera stays open for the chat and each bot's turn message carries a fresh picture from it, last after the chat's own
    /// pictures (<see cref="App.BotChat.MaxVisionPictures"/> in all), with a caption saying it is the user's camera just now.
    /// Held in memory only, never saved. Only for models that read images. Off by default. The Botchat tab, after
    /// <see cref="BotChatVision"/>. No variable.
    /// </summary>
    public bool BotChatCamera { get; set; }

    /// <summary>
    /// Whether the <c>/botchat</c> bots are told what the user and this profile's assistant were just talking about (2026-10-10, the
    /// advisors' lesson the same day: <c>/advisor</c> under <c>brief</c> sent its advisor nothing of the conversation, so it always sends
    /// the recent messages now): on, every bot's system prompt carries the main chat's last messages as they stood when the chat began
    /// (<see cref="NeonSidekick.Advisors.AdvisorRecent.Lines"/>, <see cref="App.BotChat.RecentSection"/>), so a topic like "what do you make of
    /// this?" has something to point at. Off (the default, the user's pick), a chat is a fresh scene on its topic. Read when a chat
    /// starts (and at <c>--resume</c>). The Botchat tab, its last row. No variable.
    /// </summary>
    public bool BotChatRecentContext { get; set; }

    // ─── Skills─────────────────────────────────────────────────────────────────

    /// <summary>
    /// Whether the model gets skills (2026-09-16): the Agent Skills folders under
    /// <c>&lt;profile&gt;\skills</c> and <c>&lt;home&gt;\skills</c> listed in the system prompt with
    /// <c>load_skill</c> and <c>skill_editor</c> offered, and the working directory's <c>NEON.md</c>
    /// (else <c>AGENTS.md</c>, else <c>CLAUDE.md</c> since 2026-10-18) read into the prompt. Off = none of it. Read at each turn like
    /// <see cref="Memory"/>, no reconnect; the Options tab of <c>/skills</c>, first row. No variable.
    /// </summary>
    public bool AgentSkills { get; set; } = true;

    /// <summary>
    /// Whether this profile reads the global skills, <c>&lt;home&gt;\skills</c> (2026-10-13, the user's ask, name and default): on (the
    /// default) as always; off, the profile sees only its own skills (and the external ones under <see cref="ExternalSkills"/>) — the
    /// global ones are not listed, offered, loaded, #-mentioned or shadowing, and nothing this profile does writes them: <c>skill_editor</c>
    /// and the reflection keep to the profile scope, <c>/skills new</c> has no <c>--global</c>, the pane no move to global, and
    /// <c>/skills purge</c> leaves them alone. The global rows of the shared <c>skills.db</c> are never added, changed or removed from
    /// such a profile; the next reconcile in a profile with the switch on catches them up. Read live (<see cref="Skills.SkillRoots.For"/>),
    /// no reconnect; a reflection decided before a flip follows the flip while its profile stays loaded. A global skill loaded before
    /// the flip keeps its instructions in the history, as a disabled skill does. The <c>/botchat</c> bots follow the starting profile's
    /// switch. The Options tab of <c>/skills</c>, under <see cref="AgentSkills"/>. No variable.
    /// </summary>
    public bool GlobalSkills { get; set; } = true;

    /// <summary>
    /// Whether this profile reads the global custom commands, <c>&lt;home&gt;\commands</c> (2026-11-29, the user's ask, the
    /// <see cref="GlobalSkills"/> shape): on (the default) as always; off, the profile sees only its own commands — the global ones are not
    /// listed, run, completed or shadowing, and nothing this profile does writes them: <c>/commands new|save --global</c> is refused,
    /// the pane has no global sub-tab, no move to global and no scope question, <c>/prompts</c>' m saves to the profile, and a global
    /// skill isn't converted or cloned into a command. Two folders linked to one place stay read (the files are the profile's). Read at
    /// each scan (<see cref="CustomCommands.CustomCommandRoots.For"/>), no reconnect. The Options tab of <c>/commands</c>. No variable.
    /// </summary>
    public bool GlobalCommands { get; set; } = true;

    /// <summary>
    /// Whether the cross-client folder <c>%USERPROFILE%\.agents\skills</c> is scanned too
    /// (2026-09-16); read only while <see cref="AgentSkills"/> is on. Off by default: another
    /// client's skills were written for its tools. Read only, never written. No variable.
    /// </summary>
    public bool ExternalSkills { get; set; }

    /// <summary>
    /// Whether a repo's own skills are read (2026-11-23, feature idea #16, the user's name and default): the <c>.agents/skills</c> and
    /// <c>.claude/skills</c> folders from the working folder up to its repo root, nearest first, each folder's offered only after you trust it on
    /// <c>/skills</c> › project (<see cref="Skills.ProjectSkillTrust"/>). Ranked last, so your own skills win a clash; at most 50 offered. Needs
    /// <see cref="AgentSkills"/>; independent of <see cref="ProjectFile"/>. Off: no project scan, no sub-tab, no notice; saved trust is kept. No
    /// variable or flag: a headless run already reads nothing without saved trust.
    /// </summary>
    public bool ProjectSkills { get; set; } = true;

    /// <summary>
    /// Whether the working directory's <c>NEON.md</c> (else <c>AGENTS.md</c>, else <c>CLAUDE.md</c> since 2026-10-18, the user's ask)
    /// is read into the system prompt (later on 2026-09-19, the user's ask; always, under <see cref="AgentSkills"/>,
    /// until then). Off = the file is left alone whatever it holds. Independent of
    /// <see cref="AgentSkills"/> since 2026-11-30 (the user's ask; nothing either way while it was off until then). Read at each turn, no reconnect, no conversation clear.
    /// The <c>Project file</c> row of <c>/skills</c>' Options tab since 2026-10-01 (the user's ask,
    /// <c>SettingsField.ProjectFile</c>); the one row of a Project tab of its own, flipped in place,
    /// from later on 2026-09-19 until then. No variable.
    /// </summary>
    public bool ProjectFile { get; set; } = true;

    /// <summary>
    /// Whether a turn that was work — <c>Reflection tool-call threshold</c> (4) or more of the model's own tool calls, or an error it
    /// recovered from (<c>Skills.SkillLearner.ShouldLearn</c>) — is followed by a background
    /// reflection that writes or improves a skill (2026-09-17, the user's call). No effect while
    /// <see cref="AgentSkills"/> or <see cref="LlmOfferTools"/> is off; <c>/learn</c> runs the reflection
    /// whatever this says. Read at each turn's end, no reconnect; the Reflection tab of <c>/skills</c> (its Options tab until later on 2026-09-19; <c>/tools</c> › Core › Skills from 2026-11-30 until 2026-12-02, the user's ask), the first row of When it runs, labeled <c>Reflection auto-run</c> since 2026-11-28 (the user's call: off, <c>/learn</c> still runs one; <c>Reflection (auto-learn)</c> until then, <c>Skills auto learn</c> until 2026-09-17; the key followed later that day). No variable.
    /// </summary>
    public bool ReflectionAutoLearn { get; set; } = true;

    /// <summary>
    /// The cooldown after a reflection wrote a skill (<c>Skills.ReflectionCooldown</c>, 2026-09-19,
    /// the user's call): an automatic reflection is skipped — its tally kept, so the next qualifying
    /// turn past the cooldown fires — while the newest skill a reflection wrote is younger than this
    /// many minutes; 0 = no cooldown. A <c>/learn</c> never waits, nor do turns that loaded the skill
    /// just written and met an error after the load (later on 2026-10-02, the user's call). Read from
    /// the skill records (<c>skills.db</c>) since 2026-10-02, so it holds with <c>Session logging</c> off
    /// (the session store's <c>reflections</c> table until then). <see cref="MinReflectionCooldownMinutes"/>
    /// to <see cref="MaxReflectionCooldownMinutes"/>, a value outside warned and replaced by the default,
    /// never clamped. Read at each reply's end, no reconnect; the Reflection tab of <c>/skills</c> (its Options tab until later on 2026-09-19), When it runs'
    /// third row since 2026-11-28 (after <c>Reflection max requests</c> until then), labeled <c>Reflection cooldown (min)</c>. No variable.
    /// </summary>
    public int ReflectionCooldownMinutes { get; set; } = DefaultReflectionCooldownMinutes;

    public const int DefaultReflectionCooldownMinutes = 5;   // 30 for an hour on 2026-09-19, then the user's call

    /// <summary>
    /// What the cooldown holds back (<c>Skills.ReflectionCooldownMode</c>, 2026-09-19, the user's
    /// call): <c>last-written-skill</c> (the default) skips an automatic reflection only when the
    /// turns since the last reflection loaded the skill the newest reflection wrote — another
    /// lesson reflects at once; <c>all-skills</c> holds every automatic reflection back while the
    /// cooldown runs. Under both, an error after a load of the skill just written lets the reflection through
    /// (later on 2026-10-02). Read at each reply's end, no reconnect; the Reflection tab of <c>/skills</c> (its Options tab until later on 2026-09-19),
    /// the row after <c>Reflection cooldown (min)</c> in When it runs, labeled <c>Reflection cooldown mode</c>. No variable.
    /// </summary>
    public string ReflectionCooldownMode { get; set; } = Skills.ReflectionCooldownMode.Default;

    public const int MinReflectionCooldownMinutes = 0;

    public const int MaxReflectionCooldownMinutes = 1440;

    /// <summary>
    /// Whether a reflection is handed the earlier sessions (2026-09-19, the user's ask): the
    /// stored sessions matching the turn's words open its transcript's end as a seeded
    /// <c>session_manager</c> search, the catalog carries each skill's usage across the stored
    /// turns, and <c>session_manager</c> is its third tool. Off = the reflection reads the
    /// conversation on screen alone. Nothing while <c>Session logging</c> is off. Read when a
    /// reflection is decided, no reconnect; the Reflection tab of <c>/skills</c> (its Options tab until later on 2026-09-19), the last row of What it reads
    /// since 2026-11-28, labeled <c>Reflection include sessions</c>. No variable.
    /// </summary>
    public bool ReflectionIncludesSessions { get; set; } = true;

    /// <summary>
    /// Whether a turn pauses a running reflection (2026-09-24, the user's ask: on a one-slot local
    /// server a message sent while a reflection runs waits behind it). On = the turn's start
    /// cancels the reflection and the same snapshot runs again once the reply — and every message
    /// queued behind it — is done; the cancelled requests' tokens are spent. Off = the reflection
    /// runs on beside the turn, as before (a server with parallel slots loses nothing to it). Read
    /// at each turn's start, no reconnect; the Reflection tab of <c>/skills</c>, the last row of When it runs since
    /// 2026-11-28, labeled <c>Reflection yield to turns</c>. No variable.
    /// </summary>
    public bool ReflectionYieldsToTurns { get; set; } = true;

    /// <summary>
    /// Whether a reflection's <c>skill_editor</c> may write a skill's supporting files — the
    /// <c>write_file</c> / <c>edit_file</c> actions, beside the SKILL.md (2026-09-27, the user's call:
    /// the main chat always may; a background pass rewriting a skill's data only when asked). On = the
    /// reflection is offered them too, and a file written ends its pass as a SKILL.md write does. Off (the
    /// default for now) = the reflection writes the SKILL.md alone. Read when a reflection is decided, no
    /// reconnect; the Reflection tab of <c>/skills</c>, the third row of What it may change, labeled <c>Reflection edit supporting files</c>. No variable.
    /// </summary>
    public bool ReflectionEditsSupportingFiles { get; set; }

    /// <summary>
    /// Which of a reflection's writes wait for the user (<c>Skills.ReflectionConfirmMode</c>, 2026-10-12, the user's ask and words):
    /// <c>none</c> (it never asks), <c>all</c> (a new skill and an edit; the default since 2026-11-28, the user's call), <c>new</c> (a new
    /// skill only; the default from 2026-10-18, <c>none</c> until then; a profile keeps the word it saved), <c>edit</c> (an update or a supporting file only). An ask is a Keep / View / Discard pane at the idle line while the
    /// reflection waits; without the pane the write is declined. Read when a reflection is decided, no reconnect; the Reflection tab of
    /// <c>/skills</c>, the second row of What it may change, labeled <c>Reflection confirm mode</c>. No variable.
    /// </summary>
    public string ReflectionConfirmMode { get; set; } = Skills.ReflectionConfirmMode.Default;

    /// <summary>
    /// What a reflection may write (<c>Skills.ReflectionMode</c>, 2026-10-16, the user's ask and words): <c>create-update</c> (the default,
    /// a reflection as it always was: a new skill or an improvement to one that exists) or <c>update-only</c> (only an improvement to a
    /// skill that exists, its supporting files too under <c>Reflection edit supporting files</c>; never a new one, and with no skill it
    /// could update no reflection is started). Read when a reflection is decided, no reconnect; the Reflection tab of <c>/skills</c>, the
    /// first row of What it may change, labeled <c>Reflection writes</c> since 2026-11-28 (the user's call: "mode" said nothing beside the
    /// confirm and cooldown modes; <c>Reflection mode</c>, the user's name, from 2026-10-16). No variable.
    /// </summary>
    public string ReflectionMode { get; set; } = Skills.ReflectionMode.Default;

    /// <summary>
    /// How many model requests one reflection may make before it is given up as exhausted
    /// (<c>Skills.ReflectionMaxRequests</c>; a load or two, then the write — the reflection's own
    /// cap, never <see cref="LlmMaxToolIterations"/>, the turn's). <see cref="MinReflectionMaxRequests"/>
    /// to <see cref="MaxReflectionMaxRequests"/>, a value outside warned and replaced by the default,
    /// never clamped. Read when a reflection starts, no reconnect; the Reflection tab of <c>/skills</c> (its Options tab until later on 2026-09-19), the second row of Effort
    /// since 2026-11-28, labeled <c>Reflection max requests</c> (2026-09-17, the user's call; a constant until then). No variable.
    /// </summary>
    public int ReflectionMaxRequests { get; set; } = DefaultReflectionMaxRequests;

    public const int DefaultReflectionMaxRequests = 4;

    public const int MinReflectionMaxRequests = 1;

    public const int MaxReflectionMaxRequests = 20;

    /// <summary>
    /// How many of the model's own tool calls, added up across the turns since the last reflection,
    /// make a task worth a skill (<c>Skills.ReflectionMinToolCalls</c>; the other door, an error recovered
    /// from, is not a setting — one recovered error is the lesson). <see cref="MinReflectionMinToolCalls"/>
    /// to <see cref="MaxReflectionMinToolCalls"/>, a value outside warned and replaced by the default,
    /// never clamped. Read at each reply's end, no reconnect; the Reflection tab of <c>/skills</c> (its Options tab until later on 2026-09-19), the second row of When it runs since 2026-11-28, labeled <c>Reflection tool-call threshold</c> (<c>Reflection min tool calls</c> until then: "min" read as minutes beside the cooldown) (2026-09-17). No variable.
    /// </summary>
    public int ReflectionMinToolCalls { get; set; } = DefaultReflectionMinToolCalls;

    public const int DefaultReflectionMinToolCalls = 4;   // 5 until 2026-09-17 (the user's call)

    public const int MinReflectionMinToolCalls = 3;

    public const int MaxReflectionMinToolCalls = 20;

    /// <summary>
    /// The reasoning level of the skill-learning reflection (<c>Skills.ReflectionReasoning</c>):
    /// <c>profile</c> for <see cref="ReasoningEffort"/>'s level (<c>profile-default</c> until later on
    /// 2026-09-19, no old spelling kept), or one of its five words outright; <c>profile</c> by default since 2026-11-30 (the user's ask;
    /// <c>none</c> from 2026-09-19, the profile's level before). Read at each reflection, no reconnect; the Reflection tab of <c>/skills</c> (its Options tab until later on 2026-09-19), the first row of Effort since 2026-11-28 (the second row until then). No variable.
    /// </summary>
    public string ReflectionReasoning { get; set; } = Skills.ReflectionReasoning.Default;

    /// <summary>
    /// The profile a skill-learning reflection runs on (2026-12-11, the user's ask): its server, model, key and reasoning, linked for the one
    /// reflection as an advisor's profile is (its <c>persona.md</c> never used: reflection has its own instructions). Blank (the default) is
    /// this profile: the chat's own server and model, as before; a value naming the loaded profile reads the same. A missing profile, a failed
    /// link or another server on this PC (a second model on the GPU) means no reflection, never a fallback to the chat's model. On the chat's
    /// own local server a profile naming another model gets the loaded one: reflection never swaps models. Read at each reflection's decision;
    /// <c>/skills</c> › Reflection › Where it runs. No variable.
    /// </summary>
    public string ReflectionProfile { get; set; } = "";

    /// <summary>
    /// How many of the last turns the skill-learning reflection reads (<c>Skills.ReflectionWindow</c>):
    /// the last in full, the earlier ones as its lead-up with their tool results shortened; the
    /// trigger adds the model's calls up across the turns since the last reflection. One is the
    /// last turn alone. <see cref="MinReflectionWindow"/> to <see cref="MaxReflectionWindow"/>, a
    /// value outside warned and replaced by the default, never clamped. Read at each reflection,
    /// no reconnect; the Reflection tab of <c>/skills</c> (its Options tab until later on 2026-09-19), the first row of What it reads since 2026-11-28 (2026-09-17). No variable.
    /// </summary>
    public int ReflectionWindow { get; set; } = DefaultReflectionWindow;

    public const int DefaultReflectionWindow = 3;

    public const int MinReflectionWindow = 1;

    public const int MaxReflectionWindow = 5;

    /// <summary>
    /// Whether a loaded skill's instructions survive the prune compact and the mid-turn guard
    /// (2026-09-16): <c>protected</c> (the default) or <c>unprotected</c>. One of
    /// <c>SkillCompactMode.Names</c>; anything else reads as the default with a warning. No variable.
    /// </summary>
    public string SkillCompactMode { get; set; } = Skills.SkillCompactMode.Default;

    /// <summary>
    /// Whether <c>#</c> and part of a name on the chat line lists the loaded skills (2026-09-17, the
    /// user's call), as <c>@</c> lists files: a pick writes <c>#name</c> into the draft — text the model
    /// reads, nothing seeded. Off = <c>#</c> is ordinary text. Read at each keystroke, no reconnect;
    /// the Options tab of <c>/skills</c>, fourth row (fifth until later on 2026-09-18, when <c>Skill slash commands</c> went). No variable.
    /// </summary>
    public bool SkillHashMention { get; set; } = true;

    // ─── Tools ──────────────────────────────────────────────────────────────────

    /// <summary>
    /// The model's tools switched off one by one on <c>/tools</c>' Offered tab (2026-09-19): tool
    /// names, sorted ordinal, no duplicates; empty = every tool its group offers. A name here drops
    /// the tool from the next turn whatever its group's switch says (an emptied group loses its rule
    /// too); a name no tool carries is inert and kept. Read at each turn, no reconnect, no
    /// conversation clear. Not a settings row — the one list in the file. No variable.
    /// <c>gitlib_delete</c> / <c>gitlib_discard</c> (later on 2026-09-20, the user's call: the two git tools that lose
    /// work); a saved list stands — a profile that holds <c>[]</c> or <c>["delete"]</c> keeps the rest on.
    /// <c>unzip</c> / <c>zip</c> were here from 2026-09-21 (the same call again: a bulk extract and a bulk pack
    /// opt-in too) until 2026-10-26 (the user's call: ordinary file tools, on with <c>File tools</c>); a profile
    /// saved with them off keeps them off until they are flipped on the Offered tab. <c>delete</c> was here from the start (2026-09-20,
    /// the user's call: opt-in, flipped on <c>/tools</c>' Offered tab) until later on 2026-09-21,
    /// when the user asked for it on out of the box; a profile saved with it off keeps it off. <c>gitlib_discard</c> left
    /// the list on 2026-09-23 (the user's call: on out of the box, as <c>delete</c> went before it); a profile saved
    /// with it off keeps it off until it is flipped on the Offered tab. <c>unc_delete</c> joined on 2026-09-30 (a delete on a share is
    /// permanent, a folder with everything in it — opt-in like <c>gitlib_delete</c>, even under <c>UNC writes</c>). <c>docker_remove</c>
    /// and <c>docker_prune</c> joined on 2026-10-02 (a removed volume or image is gone; opt-in even under <c>Docker writes</c>, each call
    /// still asking); a profile saved before keeps its list, so there the yes on the pane is their only guard. <c>ha_todo</c> joined on
    /// 2026-10-07 (the user's call: opt-in, flipped on <c>/tools</c>' Offered tab); a profile saved before keeps its list and with it
    /// <c>ha_todo</c> on. <c>service_start_type</c> joined on 2026-10-15 (the admin-tools plan: a disabled service stays down across reboots;
    /// opt-in even under <c>Service writes</c>, each call still asking); a profile saved before keeps its list.
    /// </summary>
    public List<string> ToolsDisabled { get; set; } = [Llm.Tools.GitDeleteTool.ToolName, Llm.Tools.UncDeleteTool.ToolName, Llm.Tools.DockerRemoveTool.ToolName, Llm.Tools.DockerPruneTool.ToolName, Llm.Tools.HaTodoTool.ToolName, Llm.Tools.ServiceStartTypeTool.ToolName];

    /// <summary>
    /// Whether <c>$</c> and part of a name on the chat line lists the tools the next turn offers
    /// (2026-09-19, the user's call), as <c>#</c> lists the skills: the offered names with their
    /// descriptions, a pick writes <c>$read_file</c> into the draft — text the model reads, nothing
    /// seeded. Off = <c>$</c> is ordinary text. Read at each keystroke, no reconnect; the Options tab
    /// of <c>/tools</c>, its one row. No variable.
    /// </summary>
    public bool ToolsDollarMention { get; set; } = true;

    /// <summary>
    /// How many lines of a run of tool calls the transcript keeps while the run goes on (2026-09-22,
    /// the user's ask): past it the run folds under one summary line (<c>▸ 🛠️ 7 tool calls — …</c>)
    /// with only its last lines under it, and once the reply moves on the summary alone — a click on
    /// it, Ctrl+O or <c>/expand</c> shows every line. <see cref="MinToolCollapseCount"/> to
    /// <see cref="MaxToolCollapseCount"/>; 0 = never fold (every line, as before). Read when a run
    /// opens, no reconnect; the Options tab of <c>/tools</c>, under <see cref="ToolsDollarMention"/>.
    /// Only on the screen's pane (headless keeps every line). No variable.
    /// </summary>
    public int ToolCollapseCount { get; set; } = DefaultToolCollapseCount;

    /// <summary>The default, the least and the most <see cref="ToolCollapseCount"/> may be (0 = off).</summary>
    public const int DefaultToolCollapseCount = 2;
    public const int MinToolCollapseCount = 0;
    public const int MaxToolCollapseCount = 100;

    /// <summary>
    /// How many lines a code block in a styled reply may have before it folds (2026-09-22, the
    /// user's ask, the tool runs' fold for code): one with more source lines than this shrinks to
    /// its label line (<c>▸ 📜 csharp · 57 lines</c>) the moment its fence closes — a click on it,
    /// Ctrl+O or <c>/expand</c> shows it again. While it streams, the block shows its label and its
    /// last this many rows only, as the thinking shows its tail (2026-09-27, the user's ask: a long
    /// block scrolled the screen and flickered as it came; it streamed at full height before).
    /// Top-level blocks only (not one inside a list item or a quote). <see cref="MinCodeCollapseCount"/>
    /// to <see cref="MaxCodeCollapseCount"/>; 0 = never fold. Read when a reply opens, no reconnect;
    /// the Options tab of <c>/tools</c>, under <see cref="ToolCollapseCount"/>. Only on the screen's
    /// pane with <c>Transcript markdown</c> on. No variable.
    /// </summary>
    public int CodeCollapseCount { get; set; } = DefaultCodeCollapseCount;

    /// <summary>The default, the least and the most <see cref="CodeCollapseCount"/> may be (0 = off).</summary>
    public const int DefaultCodeCollapseCount = 20;
    public const int MinCodeCollapseCount = 0;
    public const int MaxCodeCollapseCount = 100;

    /// <summary>
    /// Whether a file edit shows its diff under its 🛠️ line (2026-10-03, the user's ask: Claude Code's look) — <c>patch_file</c>,
    /// <c>write_file</c>, <c>unc_patch</c>, <c>unc_write</c>: <c>└ Added 3 lines, removed 1 line</c>, then the changed lines numbered with
    /// three of context, added ones on a green slab and removed ones on a red, coloured by the file's language. Part of the tool run,
    /// so it folds with it past <see cref="ToolCollapseCount"/> (the note and its diff count once). Display only: the model's result is
    /// the same either way. Off, the one-line note it always was. The Options tab of <c>/tools</c>, under
    /// <see cref="CodeCollapseCount"/>; read at each result, no reconnect. No variable.
    /// </summary>
    public bool ShowFileDiffs { get; set; } = true;

    /// <summary>
    /// The most rows of an edit's diff (<see cref="ShowFileDiffs"/>) the transcript shows (2026-10-03): past it a
    /// <c>… 12 more lines</c> row ends it; a wrapped line counts once. <see cref="MinDiffMaxLines"/> to <see cref="MaxDiffMaxLines"/>;
    /// 0 = the header line alone. 40 by default at first, 10 since later on 2026-10-03 (the user's call; a saved profile keeps its
    /// number). The Options tab of <c>/tools</c>, under <see cref="ShowFileDiffs"/>. No variable.
    /// </summary>
    public int DiffMaxLines { get; set; } = DefaultDiffMaxLines;

    /// <summary>The default, the least and the most <see cref="DiffMaxLines"/> may be (0 = the header alone).</summary>
    public const int DefaultDiffMaxLines = 10;
    public const int MinDiffMaxLines = 0;
    public const int MaxDiffMaxLines = 500;

    /// <summary>
    /// How many rows an edit's diff (<see cref="ShowFileDiffs"/>) may have before it folds (2026-10-04, the user's ask: the tool runs'
    /// and the code blocks' fold for diffs): one of more hunk rows than this — counted over the whole diff, rows past
    /// <see cref="DiffMaxLines"/> included, a wrapped line once — shows open while its tool run goes on and folds to its summary row
    /// (<c>▸ Added 3 lines, removed 1 line · 14 rows</c>, the triangle in the elbow's place) once the run is over; with no run (a
    /// <see cref="ToolCollapseCount"/> of 0) at the next write. A click on it, Ctrl+O or <c>/expand</c> shows it again.
    /// <see cref="MinDiffCollapseCount"/> to <see cref="MaxDiffCollapseCount"/>, the diff's own range; 0 = never fold. 10 by default
    /// (the user's pick: with <see cref="DiffMaxLines"/> at its 10, only a diff that was cut folds). The Options tab of <c>/tools</c>,
    /// under <see cref="DiffMaxLines"/>; read at each result, no reconnect. Only on the screen's pane (headless keeps every row). No variable.
    /// </summary>
    public int DiffCollapseCount { get; set; } = DefaultDiffCollapseCount;

    /// <summary>The default, the least and the most <see cref="DiffCollapseCount"/> may be (0 = off).</summary>
    public const int DefaultDiffCollapseCount = 10;
    public const int MinDiffCollapseCount = 0;
    public const int MaxDiffCollapseCount = 500;

    // ─── Ask────────────────────────────────────────────────────────────────────

    /// <summary>
    /// The most options one <c>ask_user</c> question may offer: <see cref="MinAskMaxChoices"/> to
    /// <see cref="MaxAskMaxChoices"/> (the floor is the tool's own — a question needs two answers to
    /// choose between); quoted, refused over and clamped like <see cref="AskMaxQuestions"/>. No variable.
    /// </summary>
    public int AskMaxChoices { get; set; } = DefaultAskMaxChoices;

    public const int MinAskMaxChoices = 2;
    public const int MaxAskMaxChoices = 15;
    public const int DefaultAskMaxChoices = 10;

    /// <summary>
    /// The most questions one <c>ask_user</c> call may put to the user: <see cref="MinAskMaxQuestions"/>
    /// to <see cref="MaxAskMaxQuestions"/>; the tool's schema and rule quote it, a call over it is
    /// refused with an <c>Error:</c> sentence, and a hand-edited value is clamped. No variable.
    /// </summary>
    public int AskMaxQuestions { get; set; } = DefaultAskMaxQuestions;

    public const int MinAskMaxQuestions = 1;
    public const int MaxAskMaxQuestions = 10;
    public const int DefaultAskMaxQuestions = 10;

    /// <summary>
    /// Whether a turn offers the model <c>ask_user</c> (the questions pane, 2026-09-15); read at each
    /// turn like <see cref="WebTools"/>, no reconnect. The bottom pane stays a gate: without it
    /// nothing can draw the questions, whatever this says. The row is the one switch (<c>/ask</c> went 2026-09-18). No variable.
    /// On 2026-11-29 (the user's ask) <c>/ask [on|off]</c> came back as a second switch for this row (<see cref="App.AskToggle"/>), one that
    /// runs while a reply runs: <c>ask_user</c> reads the setting at each call, so an off refuses the reply's next question.
    /// </summary>
    public bool AskUser { get; set; } = true;

    /// <summary>
    /// Whether <c>ask_user</c> refuses a repeat (2026-11-24, the ask_user plan's F, the user's call): on, the same questions with the same
    /// choices (review #7: a re-ask with new options or of another kind is asked) asked again in one turn after the user declined them (Esc, or a decline with a note) are not shown, and the model reads that
    /// the user declined them (<c>AskUserText.AlreadyDeclined</c>); off (the default), every call shows the pane, as before.
    /// The current turn only, so a later message can ask them again. Read at each call, no reconnect. No variable.
    /// </summary>
    public bool AskRepeatGuard { get; set; }

    // ─── Camera (2026-10-02) ────────────────────────────────────────────────────
    // A USB camera's pictures for the model (the user's ask): /camera, the model's camera_capture, a botchat that sees the
    // user, watch mode. Media Foundation in-process; /tools' Camera tab. None of these has a variable.

    /// <summary>
    /// Whether a turn offers the model <c>camera_capture</c> (2026-10-02): it asks for a photo the way <c>ask_user</c> asks a
    /// question, and <see cref="CameraShutter"/> says who takes it. Never offered without the bottom pane (nothing could ask) or
    /// headless, nor to an embedded model without vision. Read at each turn. Off by default. <c>/camera</c> works either way.
    /// </summary>
    public bool CameraTools { get; set; }

    /// <summary>
    /// Who takes the model's photo (2026-10-02, the user's call): <c>user</c> (the default: a pane shows the model's request,
    /// Space takes the shot, R takes it again, Enter sends it, ESC declines) or <c>model</c> (a pane asks Deny / Allow once /
    /// Allow for this session, and on a yes the app takes it at once). One of <see cref="Camera.CameraShutterMode.Names"/>.
    /// </summary>
    public string CameraShutter { get; set; } = Camera.CameraShutterMode.Default;

    /// <summary>
    /// How a shot is previewed (2026-10-02, the user's call): <c>live</c> (the default: a camera window of its own shows the camera
    /// live while the shutter pane is open, and holds the shot taken), <c>post</c> (the viewer opens on the shot once it is
    /// taken) or <c>disabled</c> (no window). The viewer never takes the keyboard from the terminal. One of
    /// <see cref="Camera.CameraPreviewMode.Names"/>.
    /// </summary>
    public string CameraPreview { get; set; } = Camera.CameraPreviewMode.Default;

    /// <summary>
    /// The camera by the name Windows lists it under (2026-10-02; the name, not the device path, which changes with the USB
    /// port). Blank, the default, is the first camera; a name not connected uses the first with a notice. <c>/camera use</c>.
    /// </summary>
    public string CameraDevice { get; set; } = "";

    /// <summary>
    /// The size the camera is asked for (2026-10-02): <c>640x480</c>, <c>1280x720</c> (the default) or <c>1920x1080</c>; the
    /// camera runs at its own size nearest it and a shot is scaled to fit its longer side. Anything else reads as the default.
    /// </summary>
    public string CameraResolution { get; set; } = DefaultCameraResolution;

    public const string DefaultCameraResolution = "1280x720";

    /// <summary>The <see cref="CameraResolution"/> choices, in menu order.</summary>
    public static readonly string[] CameraResolutions = ["640x480", "1280x720", "1920x1080"];

    /// <summary>
    /// Whether a stored session keeps the camera's pictures (2026-10-02): off (the default), the conversation holds them until
    /// it ends but <c>sessions.db</c> gets a line naming the file instead (the photo stays in the working directory's
    /// <c>camera</c> folder); on, they are stored like any picture. A privacy default: a resumed session does not carry the
    /// user's face.
    /// </summary>
    public bool CameraKeepInSessions { get; set; }

    /// <summary>
    /// The folder the camera's photos are saved in (2026-10-02, the user's call: the <see cref="ComfyOutputFolder"/> shape, so it
    /// may even be the same folder), made on first use. Under the profile's images folder since 2026-10-09 (the user's ask: kept
    /// out of the working directory; <see cref="AppSettings.ProfileImagesDirectory"/>), under the working directory until then — no
    /// migration, no files moved; empty = the images folder itself. Watch mode's double-clicked pictures go in its <c>.watch</c>
    /// subfolder. A path that leaves the folder is refused on the settings row and at every save. <c>camera</c>, after <c>comfy</c>.
    /// <c>camera_images</c> until 2026-10-20 (the user's call: every picture folder is under <c>images</c>, so the suffix said nothing,
    /// <see cref="DefaultCameraOutputFolder"/> and its three siblings shortened together); no migration — a profile saved with the old
    /// word keeps it.
    /// </summary>
    public string CameraOutputFolder { get; set; } = DefaultCameraOutputFolder;

    public const string DefaultCameraOutputFolder = "camera";

    /// <summary>Watch mode's sampling interval in seconds (2026-10-02): <see cref="MinCameraWatchSeconds"/>–<see cref="MaxCameraWatchSeconds"/>.</summary>
    public int CameraWatchSeconds { get; set; } = DefaultCameraWatchSeconds;

    public const int MinCameraWatchSeconds = 2;
    public const int MaxCameraWatchSeconds = 3600;
    public const int DefaultCameraWatchSeconds = 10;

    /// <summary>
    /// How much of the picture must change, in percent, for watch mode to keep a frame (2026-10-02):
    /// <see cref="MinCameraWatchThreshold"/>–<see cref="MaxCameraWatchThreshold"/>. <c>--camera-check</c> prints the camera's
    /// own noise floor.
    /// </summary>
    public int CameraWatchThreshold { get; set; } = DefaultCameraWatchThreshold;

    public const int MinCameraWatchThreshold = 1;
    public const int MaxCameraWatchThreshold = 100;
    public const int DefaultCameraWatchThreshold = 8;

    /// <summary>
    /// Whether watch mode starts a turn by itself when the picture changes (2026-10-02): off (the default), a changed frame
    /// only rides the user's next message; on, the model is shown it unasked — no oftener than
    /// <see cref="CameraWatchMinGapSeconds"/>, and only with no turn running, no pane open, nothing speaking and the draft empty.
    /// </summary>
    public bool CameraWatchUnprompted { get; set; }

    /// <summary>The least time between two unprompted watch turns, in seconds: <see cref="MinCameraWatchMinGapSeconds"/>–<see cref="MaxCameraWatchMinGapSeconds"/>.</summary>
    public int CameraWatchMinGapSeconds { get; set; } = DefaultCameraWatchMinGapSeconds;

    public const int MinCameraWatchMinGapSeconds = 30;
    public const int MaxCameraWatchMinGapSeconds = 3600;
    public const int DefaultCameraWatchMinGapSeconds = 120;

    // ─── Screen capture (2026-10-04) ────────────────────────────────────────────
    // The model sees a monitor or a window (the user's ask: "what's this error on my screen?"): screen_capture and screen_list,
    // /screen for the user's own hand. GDI in-process; /tools' Screen tab, after Camera. None of these has a variable.

    /// <summary>
    /// Whether a turn offers the model <c>screen_capture</c> and <c>screen_list</c> (2026-10-04): a monitor, every monitor or one
    /// window, captured and shown to it; <see cref="ScreenAsk"/> says whether the user allows each first. Never offered without
    /// the bottom pane, headless, nor to an embedded model without vision. Read at each turn. Off by default, as every powerful
    /// tool. <c>/screen</c> works either way.
    /// </summary>
    public bool ScreenTools { get; set; }

    /// <summary>
    /// Whether the model's screenshot waits for the user (2026-10-04, the user's call): <c>ask</c> (the default: a pane asks Deny /
    /// Allow once / Allow for this session, naming what would be captured) or <c>allow</c> (taken at once; the preview still shows
    /// what was sent). One of <see cref="Screen.ScreenAskMode.Names"/>.
    /// </summary>
    public string ScreenAsk { get; set; } = Screen.ScreenAskMode.Default;

    /// <summary>Whether the picture viewer opens (without the keyboard) on each screenshot taken, so the user sees exactly what was sent (2026-10-04). On by default.</summary>
    public bool ScreenPreview { get; set; } = true;

    /// <summary>
    /// Whether a stored session keeps the screenshots (2026-10-04): off (the default), <c>sessions.db</c> gets a line naming the
    /// file instead (it stays in <see cref="ScreenOutputFolder"/>); on, they are stored like any picture. A privacy default, as
    /// <see cref="CameraKeepInSessions"/>: a screenshot can hold anything that was on the screen.
    /// </summary>
    public bool ScreenKeepInSessions { get; set; }

    /// <summary>
    /// The folder the screenshots are saved in (2026-10-04, <see cref="CameraOutputFolder"/>'s shape), made on first use: under the
    /// profile's images folder since 2026-10-09, as the camera's; empty = the images folder itself. A path that leaves the folder is
    /// refused on the settings row and at every save. <c>screen</c>; <c>screen_images</c> until 2026-10-20 (<see cref="CameraOutputFolder"/>'s
    /// note), no migration.
    /// </summary>
    public string ScreenOutputFolder { get; set; } = DefaultScreenOutputFolder;

    public const string DefaultScreenOutputFolder = "screen";

    // ─── Files ──────────────────────────────────────────────────────────────────

    /// <summary>
    /// What applying a folder from the line's @-mention list does (2026-09-16): <c>folder-apply</c>
    /// (<c>@folder/</c> and a space go on the line, the list closes — a folder is a mention like a
    /// file; the default until 2026-09-19) or <c>folder-remain</c> (<c>@folder/</c> goes on the line and the list
    /// stays open on the folder's contents; the default since). One of <see cref="Files.MentionFolderMode.Names"/>;
    /// anything else reads as <see cref="Files.MentionFolderMode.Default"/>. No variable.
    /// </summary>
    public string FileMentionFolderMode { get; set; } = Files.MentionFolderMode.Default;

    /// <summary>
    /// What the <c>/cwd browse</c> folder tree lists (2026-09-21, the user's ask): <c>default</c>
    /// leaves out hidden and system folders and dot-folders, Explorer's and Finder's default;
    /// <c>show-hidden</c> lists them too. <c>/tree</c> follows it since 2026-09-23 (the user's call; the row
    /// <c>File browser/tree mode</c> since): <c>default</c> leaves out hidden and system entries and every dot-file
    /// and dot-folder, <c>show-hidden</c> lists them all. One of <see cref="Files.FileBrowserMode.Names"/>; anything
    /// else reads as <see cref="Files.FileBrowserMode.Default"/>. No variable. <c>show-hidden</c> is the default since 2026-12-02
    /// (the user's call; <c>hide-hidden</c> before).
    /// </summary>
    public string FileBrowserMode { get; set; } = Files.FileBrowserMode.Default;

    /// <summary>
    /// Whether a turn offers the model the fourteen file tools over the working directory (fifteen until 2026-10-01, when
    /// <c>restore</c> went with File safe edits, the user's call: every edit and delete is in place, and a saved
    /// <c>FileSafeEdits</c> key is skipped on load); read at each
    /// turn like <see cref="WebTools"/>, no reconnect. Off, the default rules lose their file
    /// sentences and no <c>get_working_directory</c> call opens the conversation (the user's own
    /// <c>/cwd</c>, <c>/tree</c> and <c>/explore</c> keep working). The row is the one
    /// switch (<c>/files</c> went 2026-09-18). Off by default since 2026-09-29 (the user's call, with the other tool
    /// groups and the scan: a fresh profile offers the model nothing it did not turn on). No variable. Sixteen since 2026-10-14 (the PDF
    /// plan): <c>read_pdf</c> and <c>pdf_edit</c> joined, the picture tools having left for <see cref="ImageTools"/> on 2026-10-10.
    /// Seventeen since 2026-10-28 (the Office plan): <c>read_office</c> joined. Nineteen since 2026-10-29 (the Office writing plan):
    /// <c>convert_to_docx</c> and <c>convert_to_xlsx</c>.
    /// </summary>
    public bool FileTools { get; set; }

    /// <summary>
    /// Entries a <c>/tree</c> lists before it stops with a tail line: <see cref="Files.WorkingDirectory.MinTreeLength"/>
    /// to <see cref="Files.WorkingDirectory.MaxTreeLength"/>; the walk clamps a hand-edited value. No variable.
    /// </summary>
    public int FileTreeMaxLength { get; set; } = Files.WorkingDirectory.DefaultTreeLength;

    /// <summary>Whether a <c>/tree</c> line carries the file's size after its name. No variable.</summary>
    public bool FileTreeShowSizes { get; set; } = true;

    /// <summary>
    /// The most pictures one <c>view_image</c> call loads (2026-09-19, the user's ask; a constant 4 until
    /// then): <see cref="MinViewImageMaxPerCall"/> to <see cref="MaxViewImageMaxPerCall"/>; the tool's schema
    /// and description quote it, a call over it loads the first that many and names the rest, and the
    /// tool clamps a hand-edited value. Since 2026-10-14 also the most pages one <c>read_pdf</c> call with pictures draws
    /// (the PDF plan's gap 11). Read at each call, no reconnect. No variable.
    /// </summary>
    public int FileViewImageMaxPerCall { get; set; } = DefaultViewImageMaxPerCall;

    public const int MinViewImageMaxPerCall = 1;
    public const int MaxViewImageMaxPerCall = 100;
    public const int DefaultViewImageMaxPerCall = 10;

    /// <summary>
    /// The most rows one <c>search_files</c> or <c>unc_search</c> call returns, whatever its <c>limit</c> asks (2026-10-01,
    /// the user's ask; a constant 200 until then): <see cref="MinFileSearchMaxResults"/> to <see cref="MaxFileSearchMaxResults"/>,
    /// over every shape — hits, files with their counts, the listing, the tree, the name find and the recent list. The
    /// defaults a call without <c>limit</c> gets stay as they were (50 hits, 100 found, 200 entries, 10 recent), never past
    /// this. The schemas quote it, a bigger <c>limit</c> is clamped to it, and the tools clamp a hand-edited value. Read at
    /// each call, no reconnect. No variable.
    /// </summary>
    public int FileSearchMaxResults { get; set; } = DefaultFileSearchMaxResults;

    public const int MinFileSearchMaxResults = 1;
    public const int MaxFileSearchMaxResults = 5000;
    public const int DefaultFileSearchMaxResults = 200;

    /// <summary>
    /// Whether a turn offers the model the picture tools, <c>view_image</c>, <c>image_info</c> and <c>image_edit</c> (2026-10-10, the
    /// user's ask: a group of their own, the first row of <c>/tools</c> › Files › Image; they rode <see cref="FileTools"/> until then).
    /// Independent of <see cref="FileTools"/> (the user's call): the tools still reach only the working directory (and the profile's
    /// images folder by full path). Without picture codecs (the macOS build's MagicScaler) there are none to offer. Read at each turn,
    /// no reconnect. Off by default, as every tool group (the user's call); no migration, so a profile that had the file tools on
    /// switches this on once. No variable. <c>set_splash_image</c> joined them on 2026-10-12 (the user's call; <see cref="ComfyTools"/>' until then).
    /// </summary>
    public bool ImageTools { get; set; }

    /// <summary>
    /// Whether a turn offers the model the shopping list's tools (2026-10-11, the user's ask: the list a feature of its own, in the
    /// profile's <c>db\shopping\shopping.db</c>, in place of a hand-built SQLite file driven through the SQLite tools and a skill):
    /// <c>shopping_list</c>, <c>shopping_add</c>, <c>shopping_check</c>, <c>shopping_remove</c>, <c>shopping_clear</c>, and the store's
    /// facts, <c>shopping_locate</c>, <c>shopping_place</c>, <c>shopping_stores</c> and <c>shopping_layout</c>, and (phase 3, the same day)
    /// <c>shopping_reference</c> over each store's reference documents. The first row of
    /// <c>/tools</c> › Home › Shopping. Read at each turn, no reconnect. Off by default, as every tool group. No variable.
    /// </summary>
    public bool ShoppingTools { get; set; }

    /// <summary>
    /// Whether a turn offers the model the monitors' tools (2026-10-23, the monitors plan): <c>monitor_list</c>, <c>monitor_input</c> (switch a
    /// monitor's input over DDC/CI) and <c>monitor_layout</c> (extend, duplicate, only one monitor, make one primary); both changes ask first.
    /// Windows only, and only with a pane to ask on (never headless). The first row of <c>/tools</c> › Devices › Monitors (Home › Monitors until
    /// later on 2026-10-23, the user's ask: between Screen and Print). Read at each turn.
    /// Off by default, as every tool group. No variable.
    /// </summary>
    public bool MonitorTools { get; set; }

    /// <summary>
    /// The names the user gave a monitor's inputs (2026-10-23, the monitors plan: "Work laptop" for HDMI-1), <c>&lt;key&gt;/&lt;hex&gt;</c> →
    /// name, the key the monitor's model and port (<see cref="Monitors.MonitorKey"/>, <c>ausaa34-uid4355/11</c>). Set from a monitor's
    /// <c>Input names…</c> on the 🖥️ pane; trimmed, at most 24 characters, never a name another of its inputs has. Kept by a plain
    /// <c>/profile reset</c> (it describes this PC's cabling). Null or empty is none. No settings row, no variable.
    /// </summary>
    public Dictionary<string, string>? MonitorInputNames { get; set; }

    /// <summary>
    /// A monitor's inputs the user hid from its tab (2026-10-23, the monitors plan), as <see cref="MonitorInputNames"/> keys them; a hidden input
    /// still shows while it is the current one and still answers by name or code. Set from <c>Input names…</c> (<c>h</c>). Kept by a plain
    /// <c>/profile reset</c>. Null or empty is none. No settings row, no variable.
    /// </summary>
    public List<string>? MonitorInputsHidden { get; set; }

    /// <summary>
    /// Which input of each monitor is this PC's (later on 2026-10-23, the user's ask: a choice rather than typing "This PC" as a name), as
    /// <see cref="MonitorInputNames"/> keys them, at most one entry a monitor (<c>ausaa34-uid4355/0f</c>). It decides whether a monitor "shows
    /// another input" (<see cref="Monitors.MonitorShowing"/>) and so when a change asks first; without one the cable's kind guesses. Set from a
    /// monitor's <c>This PC's input…</c> on the 🖥️ pane or <c>/monitor &lt;n&gt; pc</c>, never by the model. Kept by a plain <c>/profile reset</c>.
    /// Null or empty is none. No settings row, no variable.
    /// </summary>
    public List<string>? MonitorPcInputs { get; set; }

    /// <summary>
    /// The inputs each monitor last reported (2026-10-27, the user's pick: the XG27's tab stood empty ~6 s while its capabilities were read), as
    /// <see cref="MonitorInputNames"/> keys them, one entry an input in the monitor's order (<c>ausaa34-uid4355/0f</c>). On the first read of a run
    /// a tab shows this list as soon as the current input is read, while the capabilities are read again behind it; an answer that differs
    /// replaces it (a moved cable's old key dropped). Written by the 🖥️ pane's reads, never by hand; codes only. Kept by a plain
    /// <c>/profile reset</c>, not carried by <c>/profile push|pull monitors</c> (a cache, not the user's word). Null or empty is none. No settings
    /// row, no variable.
    /// </summary>
    public List<string>? MonitorInputsSeen { get; set; }

    /// <summary>
    /// The saved monitor setups (2026-11-30, feature idea #55, the user's design): each a name, an optional layout and some monitors' inputs, applied
    /// by <c>/monitor use &lt;setup&gt;</c>, the 🖥️ pane's Setups tab and <c>monitor_setup</c>; saved by <c>/monitor save</c> and the pane, edited on the
    /// pane, renamed and deleted by <c>/monitor rename|delete</c>. Keys as <see cref="MonitorInputNames"/> keys them, codes in <c>x2</c> hex. This PC's
    /// cabling: kept by a plain <c>/profile reset</c>, dropped by <c>/settings import</c> (a setup says which input shows the old PC), carried by
    /// <c>/profile push|pull monitors</c>. Null or empty is none. No settings row, no variable.
    /// </summary>
    public List<Monitors.MonitorSetup>? MonitorSetups { get; set; }

    /// <summary>
    /// The saved setup applied when this profile loads (2026-11-30, the user's design: none by default, so nothing changes the monitors unless asked):
    /// at start and on a switch to this profile, once the screen is idle, asking first only when it would leave no screen showing this PC. Set by
    /// <c>/monitor profile &lt;setup&gt;|none</c>, the pane's <c>p</c> and <c>/tools</c> › Devices › Monitors › <c>Profile monitor setup</c>; a setup
    /// renamed carries it, one deleted clears it. Works whatever <see cref="MonitorTools"/> says; never headless. Null (the default) is none.
    /// </summary>
    public string? MonitorProfileSetup { get; set; }

    /// <summary>
    /// The quality <c>image_edit</c> writes a JPEG, JPEG XL or HEIF at when the call gives none (2026-10-04, the user's pick, with the
    /// image tools): <see cref="MinImageEditQuality"/> to <see cref="MaxImageEditQuality"/>; also where <c>max_kb</c> starts its search
    /// down. The tool clamps a hand-edited value. Read at each call, no reconnect. No variable.
    /// </summary>
    public int ImageEditQuality { get; set; } = DefaultImageEditQuality;

    public const int MinImageEditQuality = 1;
    public const int MaxImageEditQuality = 100;
    public const int DefaultImageEditQuality = Images.ImageEditor.DefaultQuality;

    /// <summary>
    /// The metadata <c>image_edit</c> keeps when the call does not say (2026-10-04): <c>none</c> (the default: no camera, date or place
    /// in a written picture), <c>basic</c> (author, copyright, title, comment, date taken, camera, exposure) or <c>all</c> (basic and the
    /// GPS position). An unknown value reads as <c>none</c>. Read at each call. No variable.
    /// </summary>
    public string ImageEditMetadata { get; set; } = DefaultImageEditMetadata;

    public const string DefaultImageEditMetadata = "none";

    /// <summary>
    /// Where an edited picture goes when nothing names a place (2026-10-04, the user's ask with the picture windows' right-click
    /// menu, and the user's call that it rules <c>image_edit</c> too): <c>beside-original</c> (the default: a new file beside the
    /// source, <c>photo-edited.png</c>, or into <see cref="ImageEditOutputFolder"/> for <c>image_edit</c>) or <c>overwrite-original</c>
    /// (the result replaces the source; a format change writes <c>photo.jpg</c> and deletes <c>photo.png</c>). No confirmation
    /// either way (the user's call). An explicit <c>to</c> is never affected. An unknown value reads as <c>beside-original</c>.
    /// Read at each edit. No variable.
    /// </summary>
    public string ImageEditMode { get; set; } = DefaultImageEditMode;

    public const string DefaultImageEditMode = "beside-original";

    /// <summary>
    /// Whether a turn offers the model the video tools, <c>play_video</c> and <c>video_control</c> (2026-11-12, the video-files plan and the
    /// user's calls: a switch of its own, the first row of <c>/tools</c> › Files › Video, off by default like every tool group, since two more
    /// schemas on every turn cost a local model's context). They play a video file from the working folder for the user, never YouTube.
    /// The user's <c>/view</c> and <c>/video</c> work whatever it says. Read at each turn. No variable.
    /// </summary>
    public bool VideoTools { get; set; }

    /// <summary>
    /// Where a video file plays (2026-11-12, the video-files plan): one of <see cref="Viewer.VideoFilesPlayIn.Names"/> — <c>video-window</c>
    /// (the default: the app's video window, else the default app where the window can't play files), <c>webui-window</c> (the Web UI's
    /// Video tab while it serves and has the tab, else the video window) or <c>default-app</c>. Moves <c>/view</c> and <c>/video</c> of a
    /// video and <c>play_video</c>. An unknown value reads as the default, with a warning once. Read at each play. No variable.
    /// </summary>
    public string VideoFilesPlayIn { get; set; } = Viewer.VideoFilesPlayIn.Default;

    /// <summary>
    /// The folder <c>image_edit</c> writes into when the call gives no <c>to</c> (2026-10-04, the Camera and Screen output folders' shape):
    /// under the profile's images folder since 2026-10-10 (the user's ask; the working directory's until then, and still where a tool
    /// has no images folder); empty (the default) = beside the source picture. Made on first write. Read at each call. No variable.
    /// </summary>
    public string ImageEditOutputFolder { get; set; } = "";

    /// <summary>
    /// The folder a picture pasted from the clipboard is saved in when its message is sent (2026-10-09, the user's ask; until then a
    /// paste lived in memory, written only as <c>generate_image</c>'s input or for a double-click): under the profile's images folder
    /// (<see cref="AppSettings.ProfileImagesDirectory"/>), made on first use; empty = the images folder itself. The sent text names the
    /// file (<c>[Image #1, saved as …]</c>) so the picture tools can reach it. A dropped file keeps its own and is not copied. A path
    /// that leaves the folder is refused on the settings row. Read at each send. No variable. <c>pasted</c>; <c>pasted_images</c> until
    /// 2026-10-20 (<see cref="CameraOutputFolder"/>'s note), no migration.
    /// </summary>
    public string PastedImagesFolder { get; set; } = DefaultPastedImagesFolder;

    public const string DefaultPastedImagesFolder = "pasted";

    /// <summary>
    /// The folder <c>render_picture</c>, <c>render_chart</c> and <c>render_collage</c> save into (2026-11-27, the user's ask: they wrote to
    /// the working directory's top until then, unlike every other picture): under the profile's images folder, made on first use; empty =
    /// the images folder itself. Kept off the Files tab and deleted by a private conversation, as the camera's photos are. A path that leaves
    /// the folder is refused on the settings row and at every save. Read at each save. No variable. <c>render</c>.
    /// </summary>
    public string RenderOutputFolder { get; set; } = DefaultRenderOutputFolder;

    public const string DefaultRenderOutputFolder = "render";

    // ─── GitLib ─────────────────────────────────────────────────────────────────
    // Renamed Git native … on 2026-09-21 (the user's call): the in-process LibGit2Sharp tools as
    // against git through the shell. The five keys followed their labels (no migration: the old
    // GitTools/GitDiffMaxLines/GitLogMaxCommits/GitEmail/GitName keys are skipped on load).
    // Renamed GitLib … on 2026-09-30 (the user's ask), the tools with them (git_status → gitlib_status …): the keys
    // followed again, with no migration (the user's pick) — the old GitNative* keys are skipped on load, so the five
    // settings start at their defaults, and a saved git_* name in ToolsDisabled no longer matches a tool.
    // The same on 2026-10-04 (the user's call) for the two Claude tabs: /tools' Claude tab became ClaudeCLI and its ten
    // Claude*/ClaudeAdvisor* keys ClaudeCli* (claude_advisor → claude_code_advisor, NEONSIDEKICK_CLAUDE_EXE/_PERMISSIONS/_ADVISOR →
    // NEONSIDEKICK_CLAUDE_CODE_*), and /settings' Claude tab became Anthropic and its four ClaudeApi* keys AnthropicApi*
    // (NEONSIDEKICK_CLAUDE_API[_KEY] → NEONSIDEKICK_ANTHROPIC_API[_KEY]); ClaudeCodeServer kept its name. No migration: the
    // old keys are skipped on load and take their defaults, so the Anthropic key is entered again, and a saved claude_advisor
    // in ToolsDisabled no longer matches a tool.
    // Again on 2026-10-09 (the user's ask: Claude Code by its name): the tab became ClaudeCode, the rows "Claude Code …", the
    // eleven ClaudeCli* keys ClaudeCode* (ClaudeCliServer too), NEONSIDEKICK_CLAUDE_CLI_* → NEONSIDEKICK_CLAUDE_CODE_*,
    // claude_advisor_cli → claude_code_advisor and /server's claude-cli → claude-code (host claude-code.localhost). No migration
    // again: the old keys take their defaults, a saved claude-cli LLM URL is an unknown one (discovery), and a saved
    // claude_advisor_cli in ToolsDisabled matches nothing. The <home>/claude-cli folder and the claude-cli:relay probe keep
    // their names (the folder holds Claude Code's own sessions).
    // Later on 2026-10-10 (the user's call, once an advisor profile could run on the Claude Code server) claude_code_advisor itself
    // was retired with its six ClaudeCodeAdvisor* keys and NEONSIDEKICK_CLAUDE_CODE_ADVISOR: the keys are skipped on load, a saved
    // claude_code_advisor in ToolsDisabled or "claude" in ToolbarItems matches nothing, and /tools' ClaudeCode tab went, its four
    // /claude rows joining the Claude Code server's on /settings' Anthropic tab.
    // The clock's days_between became date_difference on 2026-10-05 (the user's pick, as it began answering in years and
    // months too): no migration either, so a profile that had switched days_between off is offered date_difference again.

    /// <summary>
    /// The most patch lines one <c>gitlib_diff</c> shows (2026-09-20; <c>Git native diff max lines</c> from 2026-09-21, <c>GitLib diff max lines</c> since 2026-09-30): <see cref="MinGitLibDiffMaxLines"/> to
    /// <see cref="MaxGitLibDiffMaxLines"/>; the argument <c>max_lines</c> overrides it up to the same cap, a cut
    /// patch says so and names <c>path</c> to narrow it, and the tool clamps a hand-edited value. Read at
    /// each call, no reconnect. No variable.
    /// </summary>
    public int GitLibDiffMaxLines { get; set; } = DefaultGitLibDiffMaxLines;

    public const int MinGitLibDiffMaxLines = 20;
    public const int MaxGitLibDiffMaxLines = 5000;
    public const int DefaultGitLibDiffMaxLines = 500;

    /// <summary>
    /// How many commits a <c>gitlib_log</c> without <c>max_commits</c> lists (2026-09-20; <c>Git native log max commits</c> from 2026-09-21, <c>GitLib log max commits</c> since 2026-09-30):
    /// <see cref="MinGitLibLogMaxCommits"/> to <see cref="MaxGitLibLogMaxCommits"/>; the argument overrides it up to
    /// the same cap, and a hand-edited value is clamped. No variable.
    /// </summary>
    public int GitLibLogMaxCommits { get; set; } = DefaultGitLibLogMaxCommits;

    public const int MinGitLibLogMaxCommits = 1;
    public const int MaxGitLibLogMaxCommits = 200;
    public const int DefaultGitLibLogMaxCommits = 20;

    /// <summary>
    /// Whether a turn offers the model the thirteen git tools over the repository at or under the working
    /// directory (2026-09-20; <c>Git native tools</c> from 2026-09-21, <c>GitLib tools</c> since 2026-09-30); read at each turn like <see cref="WebTools"/>, no reconnect.
    /// Off — the default since 2026-09-21 (the user's call, like <see cref="McpServers"/>): the model reaches git
    /// through the shell unless the profile opts in — the default rules lose their git sentence and
    /// <c>/gituser</c> refuses. <c>gitlib_delete</c> is off by name in a fresh profile's <see cref="ToolsDisabled"/>
    /// besides (<c>gitlib_discard</c> was too until 2026-09-23). No variable.
    /// </summary>
    public bool GitLibTools { get; set; }

    /// <summary>
    /// The <c>user.email</c> that <c>/gituser</c> writes into the working directory's repository config
    /// (2026-09-21), with <see cref="GitLibName"/>; empty = not set, and the command refuses — as it does
    /// while <see cref="GitLibTools"/> is off (later that day). Never read by the git tools — a commit signs
    /// with whatever git's own config holds. The GitLib tab of <c>/tools</c>, fourth row. No variable.
    /// </summary>
    public string GitLibEmail { get; set; } = "";

    /// <summary>The <c>user.name</c> <c>/gituser</c> writes beside <see cref="GitLibEmail"/> (2026-09-21); empty = not set. The GitLib tab's last row. No variable.</summary>
    public string GitLibName { get; set; } = "";

    // ─── Obsidian ───────────────────────────────────────────────────────────────
    // The vault tools (2026-09-22, the user's ask: "Obsidian integration — accessing and managing files in
    // an Obsidian vault"): the notes read and written on disk, links resolved the way Obsidian resolves them.

    /// <summary>
    /// Whether a turn offers the eight vault tools (<c>vault_read</c>, <c>vault_search</c>, …) over
    /// <see cref="ObsidianVault"/> (2026-09-22); read at each turn like <see cref="GitLibTools"/>, no reconnect.
    /// On by default until 2026-09-29 (it offered nothing until a vault was set); off since, the user's call with
    /// <see cref="FileTools"/>. No variable.
    /// </summary>
    public bool ObsidianTools { get; set; }

    /// <summary>
    /// The Obsidian vault the vault tools work in, a full path to the folder holding <c>.obsidian</c>
    /// (2026-09-22); empty = none, and the tools are not offered. Apart from <see cref="WorkingDirectory"/>
    /// on purpose: a vault is where the notes live, the working directory where the work is. Per profile;
    /// <c>NEONSIDEKICK_OBSIDIAN_VAULT</c> overrides it for a launch. Read at each call, no reconnect.
    /// </summary>
    public string ObsidianVault { get; set; } = "";

    /// <summary>
    /// Whether a turn offers <c>vault_delete</c> (2026-09-22, the user's ask: "disabled by default"): one note or
    /// attachment moved into the vault's <c>.trash</c>, never destroyed. Off by default until 2026-09-23, on since
    /// (the user's call: nothing is lost — Obsidian restores from its <c>.trash</c>); a profile saved with it off keeps
    /// it off. A switch of its own rather than a name in <see cref="ToolsDisabled"/>'s default on purpose: a saved
    /// profile keeps its own list, so a default there would reach only new profiles. On, the tool still has its own
    /// switch on <c>/tools</c>' Offered tab. The Obsidian tab of <c>/tools</c>, third row; read at each turn and again
    /// at the call, no reconnect. No variable.
    /// </summary>
    public bool ObsidianAllowDelete { get; set; } = true;

    // ─── SQL ────────────────────────────────────────────────────────────────────
    // The SQL tools (2026-09-23, the user's ask: "tools for connecting to and querying MSSQL server", after their
    // mcp-mssql-read server): read-only queries on the named connections of sql.json (the profile's and the home's).

    /// <summary>
    /// Whether a turn offers the eight SQL tools (<c>sql_connections</c>, <c>sql_query</c>, …) over the connections
    /// in <c>sql.json</c> (2026-09-23); read at each turn like <see cref="ObsidianTools"/>, no reconnect. On by
    /// default until 2026-09-29 (it offered nothing until a connection was defined); off since, the user's call.
    /// No variable.
    /// </summary>
    public bool SqlTools { get; set; }

    /// <summary>
    /// What the SQL tools may do (2026-10-05, the user's ask: SQLite's read-write mode mirrored): <c>read-only</c> (the default,
    /// the tools as they were) or <c>read-write</c>, which adds <c>sql_execute</c> on the connections of <c>sql.json</c> whose entry says
    /// <c>"access": "readwrite"</c> — one statement per call, of the kinds <see cref="SqlStatementsAllowed"/> ticks, each allowed on the
    /// pane. <c>sql_query</c> stays read-only either way; read at each call. One of <see cref="Sql.DatabaseWriteModes.Names"/>. No variable.
    /// </summary>
    public string SqlMode { get; set; } = Sql.DatabaseWriteModes.Default;

    /// <summary>
    /// The kinds of statement <c>sql_execute</c> may run under <c>read-write</c> (2026-10-05): words of
    /// <see cref="Sql.ServerStatementKinds.Names"/>. Changing data, creating and reading by default; null is the default too, an empty
    /// list allows none (and <c>sql_execute</c> is then not offered). Unused while read-only. No variable.
    /// </summary>
    public List<string>? SqlStatementsAllowed { get; set; } = Sql.ServerStatementKinds.Default();

    /// <summary>
    /// Which connections of <c>sql.json</c> this profile offers the model (later on 2026-09-23, the user's ask: a way
    /// to limit what it can reach, not only choose its default). Exactly those names (case-insensitive), so a connection
    /// added to <c>sql.json</c> afterwards stays hidden until ticked (the user's call); a name no longer in the files is
    /// ignored. Null — every profile's start — offers none, as an empty list does (2026-10-01, the user's call: "nothing is
    /// offered until a user manually picks one or more"; the add wizard's offer row ticks the new one; until then null was
    /// "not narrowed", every connection, and a profile saved so offers none now until ticked). A hidden connection is out of
    /// every tool, the rules, the <c>%</c>-mention and the default; <c>sql_connections</c> says how many are hidden,
    /// never which. Still encrypted at startup and settable in Edit in <c>SQL connections</c> (its Password row). The SQL tab of <c>/tools</c>,
    /// second row. No variable.
    /// </summary>
    public List<string>? SqlConnectionsOffered { get; set; }

    /// <summary>
    /// Whether <c>%</c> and part of a name on the chat line lists the SQL connections of <c>sql.json</c> (later on
    /// 2026-09-23, the user's ask: "similar to the @-, #- and $-mention … to recall configured SQL database connection
    /// names"), as <c>$</c> lists the tools: each name with its server, database and description, a pick writes
    /// <c>%name</c> into the draft — text the model reads (and passes as <c>connection</c>), nothing seeded. Offered only
    /// while <see cref="SqlTools"/> is on, since the names mean nothing to a turn without the tools. Off = <c>%</c> is
    /// ordinary text. Read at each keystroke, no reconnect; the SQL tab of <c>/tools</c>. No variable.
    /// </summary>
    public bool SqlPercentMention { get; set; } = true;

    /// <summary>
    /// The most rows one <c>sql_query</c> returns (2026-09-23): <see cref="MinSqlQueryMaxRows"/> to
    /// <see cref="MaxSqlQueryMaxRows"/>; the argument <c>max_rows</c> overrides it up to the same cap. Past it the
    /// header says more exist and the server stops (the reader never drains the rest). The cap was 1000 until 2026-10-01
    /// (the user's ask): the rows of a call are held in memory (each cell cut at <see cref="Sql.SqlText.MaxCellChars"/>),
    /// tens of MB at the worst at 100,000, and what reaches the model is cut again at <see cref="QueryResultMaxChars"/>.
    /// </summary>
    public int SqlQueryMaxRows { get; set; } = DefaultSqlQueryMaxRows;

    public const int MinSqlQueryMaxRows = 1;
    public const int MaxSqlQueryMaxRows = 100_000;
    public const int DefaultSqlQueryMaxRows = 100;

    /// <summary>
    /// Seconds a SQL tool's batch may run on the server before it is stopped (2026-09-23; the <c>mcp-mssql-read</c>
    /// server had no query timeout at all): <see cref="MinSqlQueryTimeoutSeconds"/> to <see cref="MaxSqlQueryTimeoutSeconds"/>.
    /// </summary>
    public int SqlQueryTimeoutSeconds { get; set; } = DefaultSqlQueryTimeoutSeconds;

    public const int MinSqlQueryTimeoutSeconds = 1;
    public const int MaxSqlQueryTimeoutSeconds = 600;
    public const int DefaultSqlQueryTimeoutSeconds = 30;

    /// <summary>
    /// The most characters of table one <c>sql_query</c>, <c>oracle_query</c> or <c>mysql_query</c> answer carries (2026-10-01,
    /// the user's ask; the file tools' <see cref="Files.WorkingDirectory.MaxReadChars"/>, 32,000, until then, which cut a wide
    /// result long before its row cap): <see cref="MinQueryResultMaxChars"/> to <see cref="MaxQueryResultMaxChars"/>. The rows
    /// past it are left off and the header says how many fit. One setting for every family's query and change answers (2026-11-14: it
    /// always was, the text said three), on the SQL tab; the explain and profile answers keep to the lower of it and 6,000; the catalog
    /// tools (tables, columns, describe, …) keep the file tools' cap. Read at each call, no reconnect. No variable.
    /// </summary>
    public int QueryResultMaxChars { get; set; } = DefaultQueryResultMaxChars;

    public const int MinQueryResultMaxChars = 1_000;
    public const int MaxQueryResultMaxChars = 1_000_000;
    public const int DefaultQueryResultMaxChars = Files.WorkingDirectory.MaxReadChars;

    // ─── Oracle ─────────────────────────────────────────────────────────────────
    // The Oracle tools (2026-09-30, the user's ask: "mirror what we did for SQL server, but for Oracle", read-only by
    // every means): read-only queries on the named connections of oracle.json (the profile's and the home's).

    /// <summary>
    /// Whether a turn offers the eight Oracle tools (<c>oracle_connections</c>, <c>oracle_query</c>, …) over the connections
    /// in <c>oracle.json</c> (2026-09-30); read at each turn like <see cref="SqlTools"/>, no reconnect. Off by default, as
    /// <see cref="SqlTools"/> is. No variable.
    /// </summary>
    public bool OracleTools { get; set; }

    /// <summary>
    /// What the Oracle tools may do (2026-10-05, the user's ask: SQLite's read-write mode mirrored): <c>read-only</c> (the default,
    /// the tools as they were) or <c>read-write</c>, which adds <c>oracle_execute</c> on the connections of <c>oracle.json</c> whose entry says
    /// <c>"access": "readwrite"</c> — one statement per call, of the kinds <see cref="OracleStatementsAllowed"/> ticks, each allowed on the
    /// pane. <c>oracle_query</c> stays read-only either way; read at each call. One of <see cref="Sql.DatabaseWriteModes.Names"/>. No variable.
    /// </summary>
    public string OracleMode { get; set; } = Sql.DatabaseWriteModes.Default;

    /// <summary>
    /// The kinds of statement <c>oracle_execute</c> may run under <c>read-write</c> (2026-10-05): words of
    /// <see cref="Sql.ServerStatementKinds.Names"/>. Changing data, creating and reading by default; null is the default too, an empty
    /// list allows none (and <c>oracle_execute</c> is then not offered). Unused while read-only. No variable.
    /// </summary>
    public List<string>? OracleStatementsAllowed { get; set; } = Sql.ServerStatementKinds.Default();

    /// <summary>
    /// Which connections of <c>oracle.json</c> this profile offers the model (2026-09-30), <see cref="SqlConnectionsOffered"/>'s
    /// twin: exactly those names, so one added afterwards stays hidden until ticked; null or an empty list offers none
    /// (2026-10-01; null was "every connection" until then). The Oracle tab of <c>/tools</c>. No variable.
    /// </summary>
    public List<string>? OracleConnectionsOffered { get; set; }

    /// <summary>
    /// Whether <c>%</c> and part of a name on the chat line lists the Oracle connections too (2026-09-30), beside the SQL
    /// ones <see cref="SqlPercentMention"/> lists, each marked <c>Oracle ·</c>; a pick writes <c>%name</c> into the draft.
    /// Offered only while <see cref="OracleTools"/> is on. Read at each keystroke, no reconnect; the Oracle tab of
    /// <c>/tools</c>. No variable.
    /// </summary>
    public bool OraclePercentMention { get; set; } = true;

    /// <summary>
    /// The most rows one <c>oracle_query</c> returns (2026-09-30): <see cref="MinSqlQueryMaxRows"/> to
    /// <see cref="MaxSqlQueryMaxRows"/>, the SQL tools' range (1000 until 2026-10-01); the argument <c>max_rows</c> overrides it
    /// up to the same cap. Past it the header says more exist and the cursor is closed (the rest is never fetched).
    /// </summary>
    public int OracleQueryMaxRows { get; set; } = DefaultSqlQueryMaxRows;

    /// <summary>
    /// Seconds an Oracle tool's statement may run on the server before it is stopped (2026-09-30, ORA-01013):
    /// <see cref="MinSqlQueryTimeoutSeconds"/> to <see cref="MaxSqlQueryTimeoutSeconds"/>, the SQL tools' range.
    /// </summary>
    public int OracleQueryTimeoutSeconds { get; set; } = DefaultSqlQueryTimeoutSeconds;

    // ─── MySQL ──────────────────────────────────────────────────────────────────
    // The MySQL tools (2026-09-30, the user's ask: "the same sort of thing for MySQL, very similar to Oracle"): read-only
    // queries on MySQL and MariaDB over the named connections of mysql.json (the profile's and the home's).

    /// <summary>Whether a turn offers the eight MySQL tools over the connections in <c>mysql.json</c> (2026-09-30); read at each turn like <see cref="OracleTools"/>, no reconnect. Off by default. No variable.</summary>
    public bool MySqlTools { get; set; }

    /// <summary>
    /// What the MySQL tools may do (2026-10-05, the user's ask: SQLite's read-write mode mirrored): <c>read-only</c> (the default,
    /// the tools as they were) or <c>read-write</c>, which adds <c>mysql_execute</c> on the connections of <c>mysql.json</c> whose entry says
    /// <c>"access": "readwrite"</c> — one statement per call, of the kinds <see cref="MySqlStatementsAllowed"/> ticks, each allowed on the
    /// pane. <c>mysql_query</c> stays read-only either way; read at each call. One of <see cref="Sql.DatabaseWriteModes.Names"/>. No variable.
    /// </summary>
    public string MySqlMode { get; set; } = Sql.DatabaseWriteModes.Default;

    /// <summary>
    /// The kinds of statement <c>mysql_execute</c> may run under <c>read-write</c> (2026-10-05): words of
    /// <see cref="Sql.ServerStatementKinds.Names"/>. Changing data, creating and reading by default; null is the default too, an empty
    /// list allows none (and <c>mysql_execute</c> is then not offered). Unused while read-only. No variable.
    /// </summary>
    public List<string>? MySqlStatementsAllowed { get; set; } = Sql.ServerStatementKinds.Default();

    /// <summary>Which connections of <c>mysql.json</c> this profile offers the model (2026-09-30), <see cref="OracleConnectionsOffered"/>'s twin: exactly those names; null or empty offers none (2026-10-01; null was all until then). No variable.</summary>
    public List<string>? MySqlConnectionsOffered { get; set; }

    /// <summary>Whether <c>%</c> and part of a name lists the MySQL connections too (2026-09-30), each marked <c>MySQL ·</c>; offered only while <see cref="MySqlTools"/> is on. No variable.</summary>
    public bool MySqlPercentMention { get; set; } = true;

    /// <summary>The most rows one <c>mysql_query</c> returns (2026-09-30): the SQL tools' range; <c>max_rows</c> overrides it up to the same cap.</summary>
    public int MySqlQueryMaxRows { get; set; } = DefaultSqlQueryMaxRows;

    /// <summary>Seconds a MySQL tool's statement may run, on the server (<c>max_execution_time</c> / <c>max_statement_time</c>) and in the driver (2026-09-30): the SQL tools' range.</summary>
    public int MySqlQueryTimeoutSeconds { get; set; } = DefaultSqlQueryTimeoutSeconds;

    // ─── SQLite (2026-10-04) ────────────────────────────────────────────────────
    // The SQLite tools (the user's pick of the integration ideas): read-only queries on SQLite files — the named databases of
    // sqlite.json (the profile's and the home's) and, with SqliteSandboxFiles on, any file in the working directory by its path.

    /// <summary>Whether a turn offers the six SQLite tools (2026-10-04; <c>sqlite_explain</c> and <c>sqlite_profile</c> since 2026-11-14), and <c>sqlite_execute</c> under read-write; read at each turn, no reconnect. Off by default. No variable.</summary>
    public bool SqliteTools { get; set; }

    /// <summary>
    /// What the SQLite tools may do (2026-10-05, the user's ask): <c>read-only</c> (the default, the tools as they were) or
    /// <c>read-write</c>, which adds <c>sqlite_execute</c> — one change per call (DML, DDL, PRAGMA), each allowed on the pane, and a
    /// new database file in the working directory with <c>create</c>. <c>sqlite_query</c> stays read-only either way; read at each
    /// call. One of <see cref="Sqlite.SqliteModes.Names"/>. No variable. <c>SqliteProtectionMode</c> ("SQLite protection mode") until later
    /// that day, renamed at the user's call; no migration, as for the Claude tabs' keys.
    /// </summary>
    public string SqliteMode { get; set; } = Sqlite.SqliteModes.Default;

    /// <summary>
    /// The kinds of statement <c>sqlite_execute</c> may run under <c>read-write</c> (2026-10-05, the user's ask): words of
    /// <see cref="Sqlite.SqliteStatementKinds.Names"/> — <c>data</c>, <c>create</c>, <c>alter</c>, <c>drop</c>, <c>upkeep</c>,
    /// <c>pragma</c>, <c>read</c>. Changing data, creating and reading by default; null is the default too, an empty list allows none (and
    /// <c>sqlite_execute</c> is then not offered). <c>create: true</c> needs <c>create</c>. Unused while read-only. No variable.
    /// </summary>
    public List<string>? SqliteStatementsAllowed { get; set; } = Sqlite.SqliteStatementKinds.Default();

    /// <summary>The names of <c>sqlite.json</c> this profile offers (the checklist on the SQLite tab); null or empty offers none, as for <see cref="MySqlConnectionsOffered"/>.</summary>
    public List<string>? SqliteDatabasesOffered { get; set; }

    /// <summary>
    /// Whether a SQLite tool may also open any file in the working directory by its path (2026-10-04, the user's call: named and
    /// sandbox); the sandbox's own rule refuses a path outside it. On by default until 2026-10-05, off from then (the user's call:
    /// a database offered by name in sqlite.json unless the user let the working directory's files in), on again since 2026-10-12
    /// (the user's call); a saved value stands.
    /// </summary>
    public bool SqliteSandboxFiles { get; set; } = true;

    /// <summary>Whether <c>%</c> and part of a name lists the <c>sqlite.json</c> databases on the input line too; on by default.</summary>
    public bool SqlitePercentMention { get; set; } = true;

    /// <summary>The rows a <c>sqlite_query</c> without <c>max_rows</c> returns: <see cref="MinSqlQueryMaxRows"/>–<see cref="MaxSqlQueryMaxRows"/>.</summary>
    public int SqliteQueryMaxRows { get; set; } = DefaultSqlQueryMaxRows;

    /// <summary>Seconds a SQLite tool's statement may run before it is interrupted: <see cref="MinSqlQueryTimeoutSeconds"/>–<see cref="MaxSqlQueryTimeoutSeconds"/>.</summary>
    public int SqliteQueryTimeoutSeconds { get; set; } = DefaultSqlQueryTimeoutSeconds;

    // ─── DuckDB (2026-10-25) ────────────────────────────────────────────────────
    // The DuckDB tools (the user's ask, the SQLite tools' mirror): read-only queries on DuckDB files — the named databases of duckdb.json
    // (the profile's and the home's) and, with DuckDbSandboxFiles on, any DuckDB file and any CSV, Parquet or JSON file in the working
    // directory by its path. The same settings as SQLite's, the same defaults and bounds; the memory and spill caps are fixed, not settings.

    /// <summary>Whether a turn offers the DuckDB tools; read at each turn, no reconnect. Off by default. No variable.</summary>
    public bool DuckDbTools { get; set; }

    /// <summary>
    /// What the DuckDB tools may do: <c>read-only</c> (the default) or <c>read-write</c>, which adds <c>duckdb_execute</c> — one change per call,
    /// each allowed on the pane, and a new database file in the working directory with <c>create</c>. <c>duckdb_query</c> stays read-only
    /// either way; read at each call. One of <see cref="DuckDb.DuckDbModes.Names"/>. No variable.
    /// </summary>
    public string DuckDbMode { get; set; } = DuckDb.DuckDbModes.Default;

    /// <summary>
    /// The kinds of statement <c>duckdb_execute</c> may run under <c>read-write</c>: words of <see cref="DuckDb.DuckDbStatementKinds.Names"/>.
    /// Changing data, creating and reading by default; null is the default too, an empty list allows none (and <c>duckdb_execute</c> is then
    /// not offered). <c>create: true</c> needs <c>create</c>. Unused while read-only. No variable.
    /// </summary>
    public List<string>? DuckDbStatementsAllowed { get; set; } = DuckDb.DuckDbStatementKinds.Default();

    /// <summary>The names of <c>duckdb.json</c> this profile offers (the checklist on the DuckDB tab); null or empty offers none.</summary>
    public List<string>? DuckDbDatabasesOffered { get; set; }

    /// <summary>
    /// Whether a DuckDB tool may also open any DuckDB file in the working directory by its path, and read the CSV, Parquet and JSON files
    /// there (the user's call); the sandbox's own rule refuses a path outside it. On by default.
    /// </summary>
    public bool DuckDbSandboxFiles { get; set; } = true;

    /// <summary>Whether <c>%</c> and part of a name lists the <c>duckdb.json</c> databases on the input line too; on by default.</summary>
    public bool DuckDbPercentMention { get; set; } = true;

    /// <summary>The rows a <c>duckdb_query</c> without <c>max_rows</c> returns: <see cref="MinSqlQueryMaxRows"/>–<see cref="MaxSqlQueryMaxRows"/>.</summary>
    public int DuckDbQueryMaxRows { get; set; } = DefaultSqlQueryMaxRows;

    /// <summary>Seconds a DuckDB tool's statement may run before it is interrupted: <see cref="MinSqlQueryTimeoutSeconds"/>–<see cref="MaxSqlQueryTimeoutSeconds"/>.</summary>
    public int DuckDbQueryTimeoutSeconds { get; set; } = DefaultSqlQueryTimeoutSeconds;

    // ─── PostgreSQL (2026-10-04) ────────────────────────────────────────────────
    // The PostgreSQL tools (the user's pick of the integration ideas): read-only queries over the named connections of
    // postgres.json (the profile's and the home's), MySQL's shape over Npgsql.

    /// <summary>Whether a turn offers the nine PostgreSQL tools over the connections in <c>postgres.json</c> (2026-10-04); read at each turn, no reconnect. Off by default. No variable.</summary>
    public bool PostgresTools { get; set; }

    /// <summary>
    /// What the PostgreSQL tools may do (2026-10-05, the user's ask: SQLite's read-write mode mirrored): <c>read-only</c> (the default,
    /// the tools as they were) or <c>read-write</c>, which adds <c>postgres_execute</c> on the connections of <c>postgres.json</c> whose entry says
    /// <c>"access": "readwrite"</c> — one statement per call, of the kinds <see cref="PostgresStatementsAllowed"/> ticks, each allowed on the
    /// pane. <c>postgres_query</c> stays read-only either way; read at each call. One of <see cref="Sql.DatabaseWriteModes.Names"/>. No variable.
    /// </summary>
    public string PostgresMode { get; set; } = Sql.DatabaseWriteModes.Default;

    /// <summary>
    /// The kinds of statement <c>postgres_execute</c> may run under <c>read-write</c> (2026-10-05): words of
    /// <see cref="Sql.ServerStatementKinds.Names"/>. Changing data, creating and reading by default; null is the default too, an empty
    /// list allows none (and <c>postgres_execute</c> is then not offered). Unused while read-only. No variable.
    /// </summary>
    public List<string>? PostgresStatementsAllowed { get; set; } = Sql.ServerStatementKinds.Default();

    /// <summary>The connections of <c>postgres.json</c> this profile offers; null or empty offers none, as for <see cref="MySqlConnectionsOffered"/>.</summary>
    public List<string>? PostgresConnectionsOffered { get; set; }

    /// <summary>Whether <c>%</c> and part of a name lists the PostgreSQL connections on the input line too; on by default.</summary>
    public bool PostgresPercentMention { get; set; } = true;

    /// <summary>The rows a <c>postgres_query</c> without <c>max_rows</c> returns: <see cref="MinSqlQueryMaxRows"/>–<see cref="MaxSqlQueryMaxRows"/>.</summary>
    public int PostgresQueryMaxRows { get; set; } = DefaultSqlQueryMaxRows;

    /// <summary>Seconds a PostgreSQL tool's statement may run (<c>statement_timeout</c> on the server): <see cref="MinSqlQueryTimeoutSeconds"/>–<see cref="MaxSqlQueryTimeoutSeconds"/>.</summary>
    public int PostgresQueryTimeoutSeconds { get; set; } = DefaultSqlQueryTimeoutSeconds;

    // ─── UNC ────────────────────────────────────────────────────────────────────
    // The UNC tools (2026-09-30, the user's ask: SQL's integrated auth and run-as for UNC paths, "gated access to file systems on
    // UNC paths outside the working directory for searching files, researching files"): the named shares of unc.json (the
    // profile's and the home's), each a \\server\share path or an outside folder, reached as the user or as another account.

    /// <summary>
    /// Whether a turn offers the UNC tools over the shares in <c>unc.json</c> (2026-09-30): <c>unc_shares</c>, <c>unc_search</c>,
    /// <c>unc_info</c>, <c>unc_read</c> and — with the File tools on — <c>unc_fetch</c>; the changing tools only under
    /// <see cref="UncWrites"/>. Read at each turn. Off by default. No variable.
    /// </summary>
    public bool UncTools { get; set; }

    /// <summary>
    /// The master key of every change on a share (2026-09-30, the user's call: "force it to be read-only by default with an option
    /// for read-write"): off (the default), every share is read-only whatever its <c>access</c>; on, a share whose <c>access</c> is
    /// <c>readwrite</c> gets <c>unc_write</c>, <c>unc_patch</c>, <c>unc_create_directory</c>, <c>unc_move</c>, <c>unc_copy</c>,
    /// <c>unc_delete</c> and <c>unc_put</c>. Changes and deletes there are permanent — nothing is kept (the user's call). Both keys
    /// are checked again at every call. Read at each turn. No variable.
    /// </summary>
    public bool UncWrites { get; set; }

    /// <summary>Which shares of <c>unc.json</c> this profile offers the model (2026-09-30), <see cref="SqlConnectionsOffered"/>'s twin: exactly those names; null or empty offers none (2026-10-01; null was all until then). No variable.</summary>
    public List<string>? UncSharesOffered { get; set; }

    /// <summary>
    /// Whether <c>*</c> and part of a name lists the UNC shares on the input line; offered only while <see cref="UncTools"/> is on.
    /// No variable. 2026-09-30 as <c>UncPercentMention</c>, the shares marked <c>UNC ·</c> in the database connections' <c>%</c> list;
    /// 2026-10-01 their own <c>*</c> (the user's call: "I'm fine with sharing the %-mention for the database tools"), renamed, so
    /// a saved value of the old name falls back to on.
    /// </summary>
    public bool UncStarMention { get; set; } = true;

    // ─── Docker ─────────────────────────────────────────────────────────────────
    // The Docker tools and /docker (2026-10-02, the user's ask: control Docker Desktop from the app; the user's call: the
    // Engine API over the engine's named pipe, no docker.exe, no new process-start site, compose up left out).

    /// <summary>
    /// Whether a turn offers the Docker tools (2026-10-02): <c>docker_containers</c>, <c>docker_logs</c>, <c>docker_inspect</c>,
    /// <c>docker_stats</c>, <c>docker_resources</c> and <c>docker_compose</c>; the changing tools only under <see cref="DockerWrites"/>.
    /// Offered whether Docker Desktop runs or not (the tools say it is down). Read at each turn. Off by default. No variable.
    /// <c>/docker</c> works either way.
    /// </summary>
    public bool DockerTools { get; set; }

    /// <summary>
    /// The master key of the model's changes (2026-10-02, the UNC writes shape): off (the default), the model may only look;
    /// on, it gets <c>docker_lifecycle</c> (start, stop, restart, pause, unpause a container or a compose project),
    /// <c>docker_pull</c>, <c>docker_remove</c> and <c>docker_prune</c> — the last two off by name in a fresh profile's
    /// <see cref="ToolsDisabled"/> — and every one of them still waits for the user's yes on the pane (headless refuses them).
    /// Checked again at every call. <c>/docker</c> and its pane are the user's own hand and never judged. No variable.
    /// </summary>
    public bool DockerWrites { get; set; }

    /// <summary>
    /// The Docker engine's named pipe (2026-10-02): <c>docker_engine</c> (Docker Desktop's, the default), any other name bare,
    /// as <c>\\.\pipe\name</c> or as the CLI's <c>npipe:////./pipe/name</c> (<see cref="Docker.DockerPipe.Normalize"/>); blank is
    /// the default. Variable: <c>NEONSIDEKICK_DOCKER_PIPE</c>. On a Mac (2026-10-11, row <c>Docker engine socket</c>) the same field
    /// holds the engine's Unix socket: a path or <c>unix:///path</c> (<see cref="Docker.DockerSocket.Normalize"/>); blank or any pipe
    /// form, the default included, means find it (<see cref="Docker.DockerSocket.Resolve"/>), so no migration was needed.
    /// A plain <c>/profile reset</c> keeps it while Docker servers is on and the URL is a chosen container's (2026-11-21, <see cref="Profiles.KeepOnReset"/>).
    /// </summary>
    public string DockerEnginePipe { get; set; } = Docker.DockerPipe.DefaultName;

    // ─── Event logs ─────────────────────────────────────────────────────────────
    // The event-log tools and /eventlog (2026-10-15, the event-log plan: what Windows itself recorded, read in-process over
    // wevtapi.dll — no process-start site, no shipped DLL, no new package; Windows only, and a Mac's own logs since 2026-10-18, mac-pass2).

    /// <summary>
    /// Whether a turn offers the event-log tools (2026-10-15): <c>eventlog_logs</c>, <c>eventlog_search</c>, <c>eventlog_summary</c> and
    /// <c>eventlog_event</c>, read-only, over the computers ticked in <see cref="EventLogComputersOffered"/> and the working directory's
    /// <c>.evtx</c> files. Windows only (a Mac's own logs since 2026-10-18, mac-pass2: no <c>.evtx</c>, no remote computer). Read at each turn. Off by default, as every tool group. No variable. <c>/eventlog</c> works either way.
    /// </summary>
    public bool EventLogTools { get; set; }

    /// <summary>
    /// Which computers the event-log tools and <c>/eventlog</c> may read (2026-10-15): the built-in <c>local</c> (this PC) and the names of
    /// <c>eventlog.json</c>. Null (never set) is <c>local</c> alone, so a fresh profile reads this PC once the switch is on; an empty list
    /// none (the tools then read <c>.evtx</c> files alone). <c>/profile reset</c> returns it to null. No variable.
    /// </summary>
    public List<string>? EventLogComputersOffered { get; set; }

    public const int MinEventLogMaxEvents = 1;
    public const int MaxEventLogMaxEvents = 100;
    public const int DefaultEventLogMaxEvents = 20;

    /// <summary>How many events a search lists when the call names no <c>limit</c>, and a page of <c>/eventlog</c>'s list (2026-10-15): 1 to 100, 20 by default. No variable.</summary>
    public int EventLogMaxEvents { get; set; } = DefaultEventLogMaxEvents;

    public const int MinEventLogScanLimit = 1_000;
    public const int MaxEventLogScanLimit = 30_000;
    public const int DefaultEventLogScanLimit = 20_000;

    /// <summary>
    /// The most events one search or summary looks at before it stops and says how far back it got (2026-10-15): 1,000 to 30,000,
    /// 20,000 by default; a remote computer gets a quarter of it, and every search 10 seconds at most. No variable.
    /// </summary>
    public int EventLogScanLimit { get; set; } = DefaultEventLogScanLimit;

    // ─── Network checks ─────────────────────────────────────────────────────────
    // The network tools and /net (2026-10-15, the admin-tools plan: ping, trace, ports, DNS and TLS, in-process (the certificate stores until 2026-12-02) —
    // no process-start site, no shipped DLL; the Mac too). On /tools › Admin's Network menu, its first (Core's, after Web, until 2026-10-16).

    /// <summary>
    /// Whether a turn offers the network tools (2026-10-15): <c>net_dns</c>, <c>net_ping</c>, <c>net_trace</c>, <c>net_port</c>,
    /// <c>net_tls</c> and <c>net_http</c> (2026-11-16), read-only, judged by <see cref="NetworkToolsReach"/> and the host lists (<c>net_certs</c> and its
    /// <c>NetworkCertificateStores</c> switch went on 2026-12-02, the user's call; a saved key is ignored). Read at each turn. Off by default, as every tool group. No variable. <c>/net</c> works either way.
    /// </summary>
    public bool NetworkTools { get; set; }

    /// <summary>
    /// Where the network tools may reach (2026-10-15, the user's call: their own setting): <c>same-as-web</c> (the default) follows
    /// <see cref="WebBrowserNetworkMode"/>; <c>internet</c>, <c>lan</c> or <c>both</c> for these tools alone (<see cref="Network.NetworkToolsReach"/>). No variable.
    /// </summary>
    public string NetworkToolsReach { get; set; } = Network.NetworkToolsReach.Default;

    public const int MinNetworkMaxHosts = 1;
    public const int MaxNetworkMaxHosts = 64;
    public const int DefaultNetworkMaxHosts = 8;

    /// <summary>The most distinct hosts the network tools check in one turn (2026-10-15, the user's call: a scan budget): 1 to 64, 8 by default. No variable.</summary>
    public int NetworkMaxHostsPerTurn { get; set; } = DefaultNetworkMaxHosts;

    public const int MinNetworkMaxPorts = 1;
    public const int MaxNetworkMaxPorts = 256;
    public const int DefaultNetworkMaxPorts = 32;

    /// <summary>The most distinct host:port pairs the network tools check in one turn (2026-10-15): 1 to 256, 32 by default. No variable.</summary>
    public int NetworkMaxPortsPerTurn { get; set; } = DefaultNetworkMaxPorts;

    /// <summary>
    /// The hosts the network tools may check (2026-10-15, the user's call): names, globs of whole labels (<c>*.corp.example</c>) and CIDR
    /// blocks (<c>10.20.0.0/16</c>); empty (the default) is anything the reach admits, any entry makes it only the matches. Checked after the
    /// reach, on the name and every address; the denied list wins. <c>/profile reset</c> empties it. No variable.
    /// </summary>
    public List<string> NetworkAllowedHosts { get; set; } = [];

    /// <summary>The hosts the network tools never check (2026-10-15): the allowed list's forms; a match refuses whatever else allows it. No variable.</summary>
    public List<string> NetworkDeniedHosts { get; set; } = [];

    // ─── Windows services ───────────────────────────────────────────────────────
    // The services tools and /services (2026-10-15, the admin-tools plan: the Service Control Manager in-process over advapi32; Windows only).

    /// <summary>
    /// Whether a turn offers the services tools (2026-10-15): <c>service_list</c> and <c>service_info</c> over the computers ticked in
    /// <see cref="ServiceComputersOffered"/>; the write tools too with <see cref="ServiceWrites"/>. Windows only. Off by default. No variable.
    /// </summary>
    public bool ServiceTools { get; set; }

    /// <summary>
    /// Whether the model may change a service (2026-10-15): <c>service_control</c> and <c>service_start_type</c>, offered only with a pane and a
    /// ticked <c>access: readwrite</c> computer whose <c>controlActions</c> allow it, every call asking first. Off by default. No variable.
    /// </summary>
    public bool ServiceWrites { get; set; }

    /// <summary>Which computers the services tools and <c>/services</c> may reach (2026-10-15): null (never set) is <c>local</c> alone, an empty list none. <c>/profile reset</c> returns it to null. No variable.</summary>
    public List<string>? ServiceComputersOffered { get; set; }

    // ─── Scheduled tasks ────────────────────────────────────────────────────────
    // The task tools and /tasks (2026-10-15, the admin-tools plan: the Task Scheduler's COM API in-process; Windows only).

    /// <summary>Whether a turn offers the task tools (2026-10-15): <c>task_list</c> and <c>task_info</c>; <c>task_control</c> too with <see cref="TaskWrites"/>. Windows only. Off by default. No variable.</summary>
    public bool TaskTools { get; set; }

    /// <summary>Whether the model may run, end, enable or disable a task (2026-10-15): <c>task_control</c>, offered as <see cref="ServiceWrites"/> is, every call asking first. Off by default. No variable.</summary>
    public bool TaskWrites { get; set; }

    /// <summary>Which computers the task tools and <c>/tasks</c> may reach (2026-10-15): null (never set) is <c>local</c> alone, an empty list none. <c>/profile reset</c> returns it to null. No variable.</summary>
    public List<string>? TaskComputersOffered { get; set; }

    // ─── Active Directory ───────────────────────────────────────────────────────
    // The directory tools and /ad (2026-10-15, the admin-tools plan: on-premises Active Directory over wldap32, read-only by construction; Windows only,
    // and a Mac's since 2026-10-18, mac-pass2, over Kerberos).

    /// <summary>
    /// Whether a turn offers the directory tools (2026-10-15): <c>ad_user</c>, <c>ad_group</c>, <c>ad_memberof</c> (2026-11-12), <c>ad_computer</c>,
    /// <c>ad_find</c>, <c>ad_ou</c> (the AD gaps plan, the same day) and <c>ad_domain</c>. The directory is never written; a list's <c>to</c> writes a CSV in the working directory, only with
    /// <see cref="FileTools"/> on and never in plan mode. Windows only (a Mac's too since 2026-10-18, mac-pass2: Kerberos, no <c>current</c>). Off by default. No variable.
    /// </summary>
    public bool DirectoryTools { get; set; }

    /// <summary>
    /// Which domains the directory tools and <c>/ad</c> may read (2026-10-15): the names of <c>ad.json</c> and the built-in <c>current</c> on a
    /// domain-joined PC. Null (never set) is <c>current</c> when joined, else none; an empty list none. <c>/profile reset</c> returns it to null. No variable.
    /// </summary>
    public List<string>? DirectoryDomainsOffered { get; set; }

    // ─── Docker servers (2026-10-02) ────────────────────────────────────────────
    // Chosen Docker containers as /server choices (the user's ask, after their tray app DockerLlmPicker: their vLLM and SGLang
    // containers, one running at a time so the GPU holds one model, unless Docker containers one at a time is off, 2026-11-10).
    // /settings' Docker tab; the engine pipe is /tools' row above.

    /// <summary>
    /// Whether <c>/server</c> offers the containers of <see cref="DockerServerContainers"/> (2026-10-02). Off by default. Off
    /// while one is in use, the reconnect stops it and every other this run started (2026-11-11, the review of the one-local-model
    /// change), and its saved URL then counts as blank. Picking another server stops the one in use only under
    /// <see cref="LlmOneLocalModel"/>'s rules or, for another container, <see cref="DockerServerOneAtATime"/>'s. A reconnect row. No variable.
    /// A plain <c>/profile reset</c> keeps it while the URL is a chosen container's (2026-11-21, <see cref="Profiles.KeepOnReset"/>).
    /// </summary>
    public bool DockerServers { get; set; }

    /// <summary>
    /// The containers offered as servers (2026-10-02): their names, in the order the picker lists them. Starting one stops
    /// every other one of these first (with <see cref="DockerServerOneAtATime"/> on, 2026-11-10); a container not named here is never touched. Null or empty offers none. Picked from
    /// the engine's containers on the Docker tab of <c>/settings</c>. No variable. A plain <c>/profile reset</c> keeps it while Docker servers
    /// is on and the URL is a chosen container's (2026-11-21, <see cref="Profiles.KeepOnReset"/>).
    /// </summary>
    public List<string>? DockerServerContainers { get; set; }

    /// <summary>
    /// The words that make a container an LLM server in <see cref="DockerServerContainers"/>' checklist (2026-10-10, the user's ask:
    /// every container the engine had was listed, the databases among them): one held in its image or its command, case ignored, or
    /// the <c>neonsidekick.llm=true</c> label (<see cref="Docker.DockerServerWords"/>). Starts as the known engines
    /// (<see cref="Docker.DockerServerWords.Defaults"/>); empty shows every container. Only what the checklist shows: a ticked
    /// container stays ticked whatever the words say. No reconnect, no variable.
    /// </summary>
    public List<string> DockerServerMatchWords { get; set; } = Docker.DockerServerWords.Defaults;

    /// <summary>Seconds a stopping container gets before the engine kills it (2026-10-02; DockerLlmPicker's 30): <see cref="MinDockerServerStopTimeoutSeconds"/> to <see cref="MaxDockerServerStopTimeoutSeconds"/>. No variable.</summary>
    public int DockerServerStopTimeoutSeconds { get; set; } = DefaultDockerServerStopTimeoutSeconds;

    /// <summary>Seconds waited after a stop (a container or the embedded model) and before the next model loads, so the GPU's memory is free (2026-10-02; DockerLlmPicker's 2; any stop since 2026-11-11, the review of the one-local-model change: a switch that stopped nothing, as one with <see cref="DockerServerOneAtATime"/> off, waits only when the connect freed something first): 0 to <see cref="MaxDockerServerPostStopDelaySeconds"/>. No variable.</summary>
    public int DockerServerPostStopDelaySeconds { get; set; } = DefaultDockerServerPostStopDelaySeconds;

    /// <summary>Seconds a started container may take to answer <c>/v1/models</c> — the model loading (2026-10-02): <see cref="MinDockerServerReadyTimeoutSeconds"/> to <see cref="MaxDockerServerReadyTimeoutSeconds"/>. No variable.</summary>
    public int DockerServerReadyTimeoutSeconds { get; set; } = DefaultDockerServerReadyTimeoutSeconds;

    /// <summary>
    /// Whether starting a chosen container stops the other chosen ones first (2026-11-10, the user's ask: their split from
    /// <see cref="LlmOneLocalModel"/>, which governs the embedded model and servers on this computer). On by default (the old rule). Off,
    /// they run side by side, each on its own host port. The app keeps each it started (2026-11-11, the review): a clear under
    /// <see cref="LlmOneLocalModel"/> and, with <see cref="DockerServerStopOnExit"/>, the exit reach every one by the list each started
    /// under. No reconnect, no variable.
    /// </summary>
    public bool DockerServerOneAtATime { get; set; } = true;

    /// <summary>
    /// Whether the app's exit stops the running chosen containers (2026-10-02, the user's call: a setting; several since 2026-11-10, with
    /// <see cref="DockerServerOneAtATime"/> off). Off by default:
    /// they keep running, as any container outlives the app, and the next launch connects without loading the
    /// model again. On, the exit stops them only once the app has started one (a run that never switched to a container
    /// stops none). No variable.
    /// </summary>
    public bool DockerServerStopOnExit { get; set; }

    public const int MinDockerServerStopTimeoutSeconds = 0;
    public const int MaxDockerServerStopTimeoutSeconds = 120;
    public const int DefaultDockerServerStopTimeoutSeconds = 30;
    public const int MaxDockerServerPostStopDelaySeconds = 60;
    public const int DefaultDockerServerPostStopDelaySeconds = 2;
    public const int MinDockerServerReadyTimeoutSeconds = 30;
    public const int MaxDockerServerReadyTimeoutSeconds = 3600;
    public const int DefaultDockerServerReadyTimeoutSeconds = 900;

    // ─── Images (ComfyUI) ───────────────────────────────────────────────────────
    // The image tools (2026-09-24, the user's ask: "what can we do with comfyui?" — text to image, img2img, their own
    // exported workflows, splash art, and prompts written for Pony Diffusion XL and the other families, or sent as typed).

    /// <summary>
    /// Whether a turn offers the ComfyUI tool (<c>generate_image</c>; <c>set_splash_image</c> too until 2026-10-12, <see cref="ImageTools"/>' since) over the ComfyUI server
    /// at <see cref="ComfyUrl"/> (2026-09-24); read at each turn like <see cref="SqlTools"/>, no reconnect. On by
    /// default until 2026-09-29 (it offered nothing until a URL was set and a workflow was in a <c>comfy</c> folder);
    /// off since, the user's call. No variable.
    /// </summary>
    public bool ComfyTools { get; set; }

    /// <summary>
    /// The ComfyUI server (2026-09-24): <c>http://host:8188</c>, often another machine on the LAN — the user's own
    /// server like <see cref="LlmUrl"/>, so never judged by the web tools' network mode. Empty = no image tool.
    /// Variable: <c>NEONSIDEKICK_COMFY_URL</c>.
    /// </summary>
    public string ComfyUrl { get; set; } = "";

    /// <summary>
    /// Which installed ComfyUI workflows the model is offered (later on 2026-09-24, the user's ask: "similar to how
    /// we've done it for the SQL connections … so we could possibly limit it down to one"). Exactly those names (any
    /// case), so a workflow added later stays hidden until ticked; null or an empty list offers none (2026-10-01, the
    /// user's call: nothing is offered until ticked or offered by the wizard; null was "not narrowed", every workflow,
    /// until then). <c>generate_image</c>'s description and its unnamed pick see only these,
    /// as does a bare <c>/imagine</c>; <c>/imagine &lt;name&gt;</c> may still name any installed one. The ComfyUI tab of
    /// <c>/tools</c>. No variable.
    /// </summary>
    public List<string>? ComfyWorkflowsOffered { get; set; }

    /// <summary>
    /// Whether <c>^</c> and part of a name on the chat line lists the ComfyUI workflows (later still on 2026-09-24, the
    /// user's ask: "similar to the @-mention or $-mention … autocomplete comfyui workflow names to mention in chat to
    /// prompt the model which workflow to use"), as <c>%</c> lists the SQL connections: each name with its family,
    /// shape and size, a pick writes <c>^name</c> into the draft — text the model reads (and passes as <c>workflow</c>),
    /// nothing seeded. Only the offered ones (<see cref="ComfyWorkflowsOffered"/>) and only while the image tools are
    /// offered at all, since a hidden workflow is one the model cannot run. Off = <c>^</c> is ordinary text. Read at each
    /// keystroke, no reconnect; the ComfyUI tab of <c>/tools</c>. No variable.
    /// </summary>
    public bool ComfyCaretMention { get; set; } = true;

    /// <summary>
    /// Seconds one generation may take, queue wait included, before the tool gives up waiting (2026-09-24; the job
    /// itself runs on in ComfyUI): <see cref="MinComfyTimeoutSeconds"/> to <see cref="MaxComfyTimeoutSeconds"/>.
    /// </summary>
    public int ComfyTimeoutSeconds { get; set; } = DefaultComfyTimeoutSeconds;

    public const int MinComfyTimeoutSeconds = 10;
    public const int MaxComfyTimeoutSeconds = 3600;
    public const int DefaultComfyTimeoutSeconds = 300;

    /// <summary>
    /// The most pictures one <c>generate_image</c> call or <c>/imagine --count</c> makes (later on 2026-09-24, the user's
    /// ask: a setting, as <see cref="FileViewImageMaxPerCall"/> is for <c>view_image</c>; a fixed 4 before;
    /// the default 5 since later on 2026-09-24, the user's call): <see cref="MinComfyMaxPicturesPerCall"/> to <see cref="MaxComfyMaxPicturesPerCall"/>. Why a cap at all: each picture
    /// is a full job the server runs in turn, while the model's turn waits, and every one rides to the model in the next
    /// request, where a local vision server has a ceiling of its own (LM Studio + Gemma 4 fell over at six, 2026-09-14).
    /// A hand-edited value is clamped. The ComfyUI tab of <c>/tools</c>. No variable.
    /// </summary>
    public int ComfyMaxPicturesPerCall { get; set; } = DefaultComfyMaxPicturesPerCall;

    /// <summary>
    /// Whether the model is asked to reinforce its prompts through the negative (later still on 2026-09-24, the user's ask:
    /// "append to the negative prompt tags to help reinforce the positive prompt"): <c>generate_image</c>'s
    /// <c>negative_extra</c>, a few tags opposite to what the prompt asks (night → daylight, solo → multiple girls), appended to
    /// the workflow's own negative — never for a prompt the user gave verbatim, a negative set for the call, <c>/imagine</c>,
    /// a family that runs without a negative, or a workflow whose sidecar says <c>reinforce: false</c>. The ComfyUI tab of
    /// <c>/tools</c>. No variable.
    /// </summary>
    public bool ComfyReinforceNegatives { get; set; } = true;

    /// <summary>
    /// Whether the transcript shows what was sent to ComfyUI (later still on 2026-09-24, the user's ask): the <c>prompt:</c>
    /// and <c>negative:</c> lines of a generation's result — the prompt the model wrote, the negative after the workflow's or
    /// the family's and any reinforcing tags — each in full under the picture's line, then (2026-09-25, the user's ask) the
    /// <c>params:</c> line (<see cref="Comfy.ComfyText.Parameters"/>: size, steps, cfg, denoise, seed, sampler, scheduler), for
    /// <c>generate_image</c> and <c>/imagine</c> alike. Off, the picture's line alone. The model's result is the same either way. On by default since
    /// later still on 2026-09-24 (the user's call); a profile saved with it off keeps it off. The ComfyUI tab of
    /// <c>/tools</c>. No variable.
    /// </summary>
    public bool ComfyShowPrompts { get; set; } = true;

    /// <summary>
    /// Whether the session's ComfyUI pictures stand in a strip over the pane's upper rule (later still on 2026-09-24, the
    /// user's ask): every picture <c>generate_image</c> or <c>/imagine</c> made this session as a small thumbnail
    /// (<see cref="UI.PictureStrip"/>), the newest at the left pushing the older ones right; with the draft empty ← / →
    /// walk a highlight over them, Enter opens the highlighted one in the image viewer, a double-click opens any. Per
    /// session: <c>/clear</c>, <c>/new</c> and a switch empty it. Read at each draw, no reconnect. On by default (the
    /// user's call). The ComfyUI tab of <c>/tools</c>. No variable.
    /// </summary>
    public bool ComfyPictureStrip { get; set; } = true;

    public const int MinComfyMaxPicturesPerCall = 1;
    public const int MaxComfyMaxPicturesPerCall = 16;
    public const int DefaultComfyMaxPicturesPerCall = 5;

    /// <summary>
    /// The folder the generated pictures are saved in (2026-09-24), made on first use: under the profile's images folder since
    /// 2026-10-09 (the user's ask; <see cref="AppSettings.ProfileImagesDirectory"/>), under the working directory until then — no
    /// migration; empty = the images folder itself. A path that leaves the folder is refused at the call.
    /// <c>comfy_images</c> from later still on 2026-09-24 (the user's call: <c>images</c> said nothing of where they came
    /// from); a profile saved with the old <c>images</c> keeps it — no migration, no files moved. <c>comfy</c> since 2026-10-20
    /// (<see cref="CameraOutputFolder"/>'s note: under <c>images</c> the suffix said nothing), no migration again.
    /// </summary>
    public string ComfyOutputFolder { get; set; } = DefaultComfyOutputFolder;

    public const string DefaultComfyOutputFolder = "comfy";

    // ─── Shell ──────────────────────────────────────────────────────────────────

    /// <summary>
    /// The prefixes (<see cref="Shell.CommandPrefix"/>: <c>git status</c>, <c>dotnet build</c>, <c>python</c>)
    /// the user allowed for good on the approval pane (2026-09-21, <c>Allow … always</c>): lower case,
    /// sorted ordinal, no duplicates, the <see cref="ToolsDisabled"/> shape. A command every one of whose
    /// prefixes is here runs without asking under <c>Shell policy</c> = <c>ask</c>; the session's own
    /// allows live in the process, not here. Read at each judgement; the Shell tab's list adds, removes or clears them.
    /// No variable.
    /// </summary>
    public List<string> ShellCommandAllowed { get; set; } = [];

    /// <summary>
    /// What stands between the model's <c>run_command</c> and the shell (2026-09-21, the user's three
    /// words): one of <see cref="Shell.CommandPolicy.Names"/> — <c>off</c> (no shell tool is offered: this is
    /// the Shell group's switch, and the default rules lose their shell sentence), <c>ask</c> (a command
    /// whose prefixes are not all in <see cref="ShellCommandAllowed"/> or allowed for the session is put to
    /// the user on the pane first; with no pane to ask on it is refused), <c>yolo</c> (commands run unasked; the shell police still checks, 2026-11-23).
    /// Anything else reads as <see cref="Shell.CommandPolicy.Default"/>, <c>off</c> since 2026-09-29 (the user's call;
    /// <c>ask</c> before). Read at each call, no reconnect.
    /// <see cref="EnvironmentOverrides.CommandPolicyVariable"/> outranks it, so a scripted headless run can say yolo.
    /// </summary>
    public string ShellCommandPolicy { get; set; } = Shell.CommandPolicy.Default;

    /// <summary>
    /// Whether a <c>run_command</c> line, an <c>execute_code</c> script or the text <c>process</c> writes to
    /// a background process may name a path outside the working directory (2026-09-22, the user's ask;
    /// on by default). On, <see cref="Shell.PathPolice"/> reads the text before the gate is asked: an
    /// absolute path not under the working directory (<c>C:\…</c>, a UNC share, a rooted <c>/…</c>), a
    /// <c>..</c> that climbs out, <c>~</c> or a folder variable (<c>%USERPROFILE%</c>, <c>$env:TEMP</c>,
    /// <c>$HOME</c>…) refuses the call with an <c>Error:</c> the model is told not to work around, the
    /// transcript line wears 👮, and the tool descriptions and the operating rules say the shell stays
    /// under the working directory. It is a lexical guard — the text the model sends, not what runs: a
    /// script that computes a path is not seen. Off, any path goes — and nothing tells the model it
    /// may leave (neither wording says a command can reach outside), so it does not try unless asked.
    /// The toolbar wears 👮 while it is on (later that day); its double-click is <c>/police</c>, this row's on/off page (later still that day; <c>/tools shell police</c> since 2026-10-09).
    /// While it is off the toolbar wears 🥷 in the officer's place (2026-10-02, the user's ask), the same double-click; neither under policy off.
    /// Read at each call and at each turn's prompt, no reconnect. <see cref="EnvironmentOverrides.ShellPoliceVariable"/>
    /// outranks it for a launch, and <c>--no-police</c> outranks both (2026-09-26). <c>ShellPoliceOutsidePaths</c> ("Shell police
    /// outside paths") until 2026-10-05, renamed at the user's call as the switch over every police rule (the forbidden strings, the
    /// SQLite rule); no migration, so a profile that had saved it off reads on again until it is switched off. Since 2026-12-04 (the user's
    /// ask) what it checks is its jurisdiction: the outside and trusted paths always while it is on, the project file
    /// (<see cref="ShellPoliceProjectFile"/>), the forbidden strings (<see cref="ShellPoliceStrings"/>), the databases
    /// (<see cref="ShellPoliceDatabases"/>) and the admin families (<see cref="ShellPoliceAdmin"/>) each switchable; off, it stops every one.
    /// </summary>
    public bool ShellPolice { get; set; } = true;

    /// <summary>
    /// Whether the shell police enforces <see cref="ShellPoliceForbiddenStrings"/> (2026-12-04, the user's ask: the police's jurisdiction, on by
    /// default; the list stays as it is either way). Under <see cref="ShellPolice"/>, so the police off, its variable and <c>--no-police</c>
    /// stop it too. The <i>Police jurisdiction</i> row and <c>/shell police strings on|off</c> set it. An existing profile has no key, so it reads
    /// on. No variable.
    /// </summary>
    public bool ShellPoliceStrings { get; set; } = true;

    /// <summary>
    /// Whether the shell police enforces the database tripwires (2026-12-04, the user's ask, on by default): the SQLite/DuckDB rule and the
    /// server families' rule. Off, the model's database rules lose their "never a client or a script in the shell" clause; the file tools'
    /// write guard on a database file isn't the police's and stays. Under <see cref="ShellPolice"/>. No variable.
    /// </summary>
    public bool ShellPoliceDatabases { get; set; } = true;

    /// <summary>
    /// Whether the shell police enforces the admin tripwires (2026-12-04, the user's ask, on by default): the services, tasks, directory and
    /// event log families' changes. Under <see cref="ShellPolice"/>. No variable.
    /// </summary>
    public bool ShellPoliceAdmin { get; set; } = true;

    /// <summary>
    /// Whether the model is kept from changing the project file (<c>NEON.md</c>, <c>AGENTS.md</c>, <c>CLAUDE.md</c> in the working directory)
    /// on its own (2026-12-04, the user's ask, on by default; one of the trusted files until then). On: the shell police refuses a command
    /// naming it (under <see cref="ShellPolice"/>), and a file tool's write asks first (Deny, Allow once, Allow for this session; refused with
    /// nobody to ask). Off (the user's pick: "shell and file tools"): the model manages it freely, the shell naming it and the file tools
    /// writing it without the ask. The file tools' side follows this switch alone, the police on or off. No variable.
    /// </summary>
    public bool ShellPoliceProjectFile { get; set; } = true;

    /// <summary>
    /// The strings the shell police refuses outright (2026-10-03, the user's idea): a <c>run_command</c> line, an
    /// <c>execute_code</c> script or the text <c>process</c> writes that contains one (<see cref="Shell.ForbiddenStrings.Find"/>:
    /// case ignored, every run of whitespace one space, so <c>rm -rf</c> catches <c>RM   -RF</c>) is refused before the gate
    /// is asked — <c>yolo</c> never skips it. Under the police's own switch (the user's call): enforced only while
    /// <see cref="ShellPolice"/> is on, so the police switched off, <see cref="EnvironmentOverrides.ShellPoliceVariable"/>
    /// and <c>--no-police</c> stop it too; and since 2026-12-04 only while <see cref="ShellPoliceStrings"/> keeps it in the police's
    /// jurisdiction. The model is told it was refused, never which string (the user's call: a named
    /// string is one to spell around); the transcript's 👮 line and the log name it for the user. A tripwire, not a sandbox:
    /// a model that builds the text in pieces gets past it. Kept as typed, the user's case, no duplicates ignoring case
    /// (<see cref="Shell.ForbiddenStrings.Add"/>). Empty by default until 2026-10-08, when <see cref="Shell.ForbiddenStrings.Defaults"/>
    /// became a fresh profile's list (the user's call: disk wipes, power, security switched off, persistence, credentials, piped
    /// installers, force-push, per system); a saved list stands, so a profile from before keeps its empty one until the user adds
    /// to it. The Shell tab's row edits it. Read at each call. No variable.
    /// </summary>
    public List<string> ShellPoliceForbiddenStrings { get; set; } = Shell.ForbiddenStrings.Defaults;

    /// <summary>
    /// Whether the shell police also read the programs a command starts (2026-11-30, the shell sandboxing plan's §2, the user's call: a switch
    /// to test with, off until the test run says otherwise, no log-only mode). On Windows every shell job reports each process started in it,
    /// and each one's command line is judged by the line-level police (the forbidden strings, the database and admin tripwires, and the
    /// trusted files' app-home and install findings); a hit ends the job. A tripwire, never a guarantee: Windows doesn't promise the
    /// messages, and the program runs briefly before it is stopped. Works only while <see cref="ShellPolice"/> is on, so <c>--no-police</c>
    /// stops it too. Windows only: the row and its variable don't exist on a Mac. <c>NEONSIDEKICK_SHELL_WATCH</c> outranks it.
    /// </summary>
    public bool ShellPoliceWatch { get; set; }

    /// <summary>
    /// Whether the app's shell tools run isolated (2026-11-30, the shell sandboxing plan's Tier 2, the user's call: opt-in, a test before any
    /// default changes). On Windows each profile's commands run in an AppContainer of its own, granted modify on the working folder and read
    /// on <see cref="ShellIsolationReadFolders"/>, with no loopback and no Docker; on a Mac under a Seatbelt profile that denies writes outside
    /// the working folder, the app's home, the credential folders, loopback and Docker. Covers <c>run_command</c>, <c>execute_code</c>,
    /// <c>/cmd</c> and the Ralph checks, whatever the server; MCP servers and <c>/claude</c> aren't isolated. A start that can't be isolated
    /// is refused, never run unisolated. <c>NEONSIDEKICK_SHELL_ISOLATION</c> outranks it.
    /// </summary>
    public bool ShellIsolation { get; set; }

    /// <summary>
    /// What an isolated command may reach on the network (2026-11-30, the shell sandboxing plan): <c>none</c>, <c>internet</c>, <c>lan</c> or
    /// <c>both</c> (<see cref="Shell.IsolationNetworks"/>); loopback is always closed. <c>lan</c> and <c>both</c> also let programs accept
    /// connections from the local network (Windows has no outbound-only private-network capability). On a Mac only <c>none</c> differs:
    /// Seatbelt can't split the internet from the local network. An unknown word warns and reads <c>none</c>, the closed choice. No variable.
    /// </summary>
    public string ShellIsolationNetwork { get; set; } = Shell.IsolationNetworks.Default;

    /// <summary>
    /// Folders an isolated command may read and run from (2026-11-30, the shell sandboxing plan): toolchains under the user folder,
    /// <c>~\.gitconfig</c>'s folder. Windows only (a Mac's Seatbelt leaves reads open). An entry must be an existing local absolute folder,
    /// never the app's home, a drive root or a credential folder; this PC's paths, so a plain reset keeps them and an import drops those
    /// missing here. No variable.
    /// </summary>
    public List<string> ShellIsolationReadFolders { get; set; } = [];

    /// <summary>
    /// Whether the shell steps aside for a native tool (2026-09-26, the user's ask: the model kept reaching for
    /// <c>cat</c>, <c>dir</c>, <c>git status</c> or <c>curl</c> through <c>run_command</c> when a tool of its own
    /// did the job, which cost the user an approval and the tool's guarantees; on by default). On, the operating
    /// rules gain <see cref="Llm.Assistant.ShellNativeRule"/>, naming the groups offered that turn, and a
    /// <c>run_command</c> line of one command whose prefix a native tool offered that turn covers
    /// (<see cref="Shell.NativeRedirect"/>) is not run: the model is told which tool to call, before the gate —
    /// the pane is never asked. Once a turn per line: the same line again goes on to the gate, so a real need
    /// (an option the tool lacks) still reaches the user. A line naming a path outside the working directory is
    /// never redirected (no native tool reaches there). Off, the shell takes what it is given, as before.
    /// Read at each call and at each turn's prompt, no reconnect. <c>NEONSIDEKICK_SHELL_NATIVE</c> outranks it.
    /// </summary>
    public bool ShellPreferNative { get; set; } = true;

    /// <summary>
    /// The shell a <c>run_command</c> without <c>shell</c> runs in (2026-09-21): one of
    /// <see cref="Shell.ShellKinds.Names"/> — <c>powershell</c> (pwsh when installed, else Windows PowerShell),
    /// <c>cmd</c>, <c>bash</c> (Git Bash, when found). Anything else reads as <see cref="Shell.ShellKinds.Default"/>;
    /// a shell that is not installed refuses the call with a sentence, so the row dims one not found. No variable.
    /// On macOS (2026-10-06) the words are <c>zsh</c>, <c>bash</c> and <c>powershell</c> and the default is <c>zsh</c>
    /// (<see cref="Shell.ShellKinds.PlatformDefault"/>); a word that OS has not reads as its default.
    /// </summary>
    public string ShellDefault { get; set; } = Shell.ShellKinds.PlatformDefault;

    /// <summary>
    /// How many seconds a foreground <c>run_command</c> without <c>timeout</c> waits before the child is
    /// killed (2026-09-21): <see cref="MinShellTimeoutSeconds"/> to <see cref="MaxShellTimeoutSeconds"/>, never
    /// over <see cref="ShellForegroundCapSeconds"/>; a hand-edited value is clamped. No variable.
    /// </summary>
    public int ShellTimeoutSeconds { get; set; } = DefaultShellTimeoutSeconds;

    public const int MinShellTimeoutSeconds = 1;
    public const int MaxShellTimeoutSeconds = 3600;
    public const int DefaultShellTimeoutSeconds = 180;

    /// <summary>
    /// The most seconds a foreground <c>run_command</c> may wait, whatever its <c>timeout</c> says
    /// (2026-09-21): <see cref="MinShellForegroundCapSeconds"/> to <see cref="MaxShellForegroundCapSeconds"/>.
    /// The turn is held while a foreground command runs; the cap bounds that. No variable.
    /// </summary>
    public int ShellForegroundCapSeconds { get; set; } = DefaultShellForegroundCapSeconds;

    public const int MinShellForegroundCapSeconds = 10;
    public const int MaxShellForegroundCapSeconds = 3600;
    public const int DefaultShellForegroundCapSeconds = 600;

    /// <summary>
    /// The most chars of a command's output one result carries back (2026-09-21):
    /// <see cref="MinShellOutputMaxChars"/> to <see cref="MaxShellOutputMaxChars"/>. Over it the result keeps
    /// its head and tail and the whole text goes to <c>.neon\shell\&lt;id&gt;.log</c> under the working directory,
    /// where <c>read_file</c> reaches it. No variable.
    /// </summary>
    public int ShellOutputMaxChars { get; set; } = DefaultShellOutputMaxChars;

    public const int MinShellOutputMaxChars = 2000;
    public const int MaxShellOutputMaxChars = 500000;
    public const int DefaultShellOutputMaxChars = 30000;

    /// <summary>
    /// The languages <c>execute_code</c> may run (2026-09-21, the user's call: a multiple choice, one or
    /// more): words from <see cref="Shell.CodeLanguages.Names"/> — <c>powershell</c>, <c>python</c>,
    /// <c>node</c>. A language is offered only while its interpreter is found; an unknown word is dropped
    /// with a warning and a list naming nothing usable reads as all three (the Shell tab's editor never
    /// saves an empty one). Read at each turn, no reconnect. No variable.
    /// </summary>
    public List<string> ShellCodeLanguages { get; set; } = [.. Shell.CodeLanguages.Default];

    /// <summary>
    /// How many seconds an <c>execute_code</c> script without <c>timeout</c> may run before it is killed
    /// (2026-09-21): <see cref="MinShellCodeTimeoutSeconds"/> to <see cref="MaxShellCodeTimeoutSeconds"/>. A
    /// script holds the turn like a foreground command, but calls tools on the way, so its default is
    /// longer. No variable.
    /// </summary>
    public int ShellCodeTimeoutSeconds { get; set; } = DefaultShellCodeTimeoutSeconds;

    public const int MinShellCodeTimeoutSeconds = 1;
    public const int MaxShellCodeTimeoutSeconds = 3600;
    public const int DefaultShellCodeTimeoutSeconds = 300;

    // ShellToolBridge (Shell tool bridge: an execute_code script calling the app's other tools through its neon_tools module, 2026-09-21)
    // and ShellCodeMaxToolCalls (Shell tool bridge max calls, its cap) were retired on 2026-10-23 with the bridge, no migration: a profile's key is skipped on read.

    // ─── Web ────────────────────────────────────────────────────────────────────

    /// <summary>
    /// How <c>web_fetch</c> gets a page: one of <see cref="Web.BrowserMode.Names"/> — <c>default</c>
    /// (the HTTP client, then a headless Edge / Chrome / Brave when the page came back blocked or as a
    /// script shell), <c>httpclient</c> (the client alone), <c>chromium</c> (the browser for every
    /// page). Anything else reads as <see cref="Web.BrowserMode.Default"/>. No variable.
    /// </summary>
    public string WebBrowserMode { get; set; } = Web.BrowserMode.Default;

    /// <summary>
    /// Where <c>web_fetch</c> may reach: one of <see cref="Web.NetworkMode.Names"/> — <c>internet</c>
    /// (public addresses alone; this machine and the local network — loopback, 10/8, 172.16/12,
    /// 192.168/16, link-local — refused), <c>local_area_network</c> (those alone; the internet
    /// refused), <c>both</c>. Every hop is judged at the socket by <see cref="Web.LanPolicy"/>; the
    /// app's own SearXNG request is exempt. Anything else reads as <see cref="Web.NetworkMode.Default"/>.
    /// Replaced the on/off <c>Browser allow LAN</c> on 2026-09-18, no migration. No variable.
    /// </summary>
    public string WebBrowserNetworkMode { get; set; } = Web.NetworkMode.Default;

    /// <summary>
    /// The Chromium executable the headless leg runs, or empty to find Edge, Chrome or Brave in their
    /// standard folders (<see cref="Web.HeadlessBrowser.Candidates"/>); the same browser makes PDFs and, since 2026-10-14,
    /// reads and edits them (<c>read_pdf</c>, <c>pdf_edit</c>, the PDF plan). No variable.
    /// </summary>
    public string WebBrowserPath { get; set; } = "";

    /// <summary>
    /// What a bot check the web tools cannot get past does (2026-10-13, the user's ask and name): one of
    /// <see cref="Web.BotcheckWindow.Names"/> — <c>ask</c> (the default: the pane asks before the Browser window opens on it, the user
    /// solves it there, and the page and its cookies come back to the tool), <c>automatic</c> (the window opens without asking) or
    /// <c>disabled</c> (never; the tool reports the refusal). Read by <c>web_fetch</c> (and <c>web_search</c>'s DuckDuckGo scrape until it went, 2026-11-07),
    /// <c>download_file</c> and <c>convert_to_pdf</c>; under every <see cref="WebBrowserMode"/>. Headless, and off Windows, never opens
    /// it. Anything else reads as <see cref="Web.BotcheckWindow.Default"/>. No variable.
    /// </summary>
    public string WebBrowserBotcheckWindow { get; set; } = Web.BotcheckWindow.Default;

    /// <summary>
    /// The Browser window's home page (2026-10-13, the user's ask, with its navigation bar): where its home button and a bare
    /// <c>/browser</c> go — a web address as the address box reads one (<c>example.com</c> is https, <c>localhost:3000</c> http), or
    /// empty (the default) for the blank page. A hand-edited value that is no address reads as the blank page. No variable.
    /// </summary>
    public string WebBrowserHomePage { get; set; } = "";

    /// <summary>
    /// What the Browser window keeps of the pages it went to (later on 2026-10-13, the user's ask and name): one of
    /// <see cref="Viewer.BrowserPrivacy.Names"/> — <c>keep-history</c> (Chromium's history and the window's own list in the profile's
    /// <c>browser-history.json</c>) or <c>clear-history</c> (the default: both cleared when the window closes). Cookies and sign-ins stay
    /// either way. Read at each close; anything else reads as <see cref="Viewer.BrowserPrivacy.Default"/>. No variable.
    /// </summary>
    public string BrowserPrivacy { get; set; } = Viewer.BrowserPrivacy.Default;

    /// <summary>
    /// Where a link the model opens goes (later still on 2026-10-13, the user's ask and name): one of <see cref="Web.OpenLinksIn.Names"/> —
    /// <c>default-browser</c> (the user's own browser) or <c>browser-window</c> (the default since 2026-12-10, the user's call: the app's Browser window, one page
    /// at a time; the default browser when no window can be had now: headless, macOS, no WebView2 runtime, a bot check waiting in it), or
    /// (2026-12-09, the twinkling-stream plan's Item #3) <c>browser-control</c>: the window, and the model reads and uses the page there with the
    /// <c>browser_*</c> tools, asking per site. <c>open_url</c> and <c>/webui browser</c> (Ctrl+W) follow it; the other links the app opens keep the default browser. Read at each call;
    /// anything else reads as <see cref="Web.OpenLinksIn.Default"/>. No variable.
    /// </summary>
    public string WebOpenLinksIn { get; set; } = Web.OpenLinksIn.Default;

    /// <summary>
    /// How many hits a <c>web_search</c> without <c>max_results</c> returns:
    /// <see cref="MinWebSearchMaxResults"/> to <see cref="MaxWebSearchMaxResults"/>; the argument overrides
    /// it up to the same cap, and a hand-edited value is clamped. No variable.
    /// </summary>
    public int WebSearchMaxResults { get; set; } = DefaultWebSearchMaxResults;

    public const int MinWebSearchMaxResults = 1;
    public const int MaxWebSearchMaxResults = 20;
    public const int DefaultWebSearchMaxResults = 20;

    /// <summary>
    /// The largest file one <c>download_file</c> saves, in megabytes of 1,000,000 bytes (2026-10-01, the user's ask; a constant
    /// 50 MB held in memory until then): <see cref="MinWebDownloadMaxMegabytes"/> to <see cref="MaxWebDownloadMaxMegabytes"/>.
    /// The file streams to a temporary sibling under the working directory and takes its name only when whole, so a bigger
    /// cap costs disk, not memory; a declared <c>Content-Length</c> over it is refused unread, a body that outgrows it is
    /// refused and its partial file deleted. The tool's description quotes it. Read at each call, no reconnect. No variable.
    /// </summary>
    public int WebDownloadMaxMegabytes { get; set; } = DefaultWebDownloadMaxMegabytes;

    public const int MinWebDownloadMaxMegabytes = 1;
    public const int MaxWebDownloadMaxMegabytes = 102_400;
    public const int DefaultWebDownloadMaxMegabytes = 50;

    /// <summary>
    /// Which engine <c>web_search</c> asks: one of <see cref="Web.SearchMethod.Names"/> —
    /// <c>metasearch</c> (built in, asking several engines) or <c>searxng</c> (the instance <see cref="WebSearxngUrl"/> names; the
    /// metasearch until it holds an http(s) URL). <c>duckduckgo</c>, the built-in scrape until 2026-11-07, reads as <c>metasearch</c>
    /// (<see cref="Web.SearchMethod.Retired"/>); anything else as <see cref="Web.SearchMethod.Default"/>, with a warning. No variable.
    /// </summary>
    public string WebSearchMethod { get; set; } = Web.SearchMethod.Default;

    /// <summary>
    /// A SearXNG instance's URL (<c>http://localhost:8080</c>), read only while
    /// <see cref="WebSearchMethod"/> is <c>searxng</c>; blank or not an http(s) URL there = the
    /// built-in metasearch until one is set. Variable <c>NEONSIDEKICK_SEARXNG_URL</c>
    /// (the URL alone — the method still picks the engine).
    /// </summary>
    public string WebSearxngUrl { get; set; } = "";

    /// <summary>
    /// Which engines the built-in metasearch asks (2026-11-06), by <see cref="Web.BuiltInMetaSearch.EngineNames"/>' words, read under <c>metasearch</c>
    /// only: null for all of them, so an engine added later starts on, and an empty list for none, when a search says so instead of asking.
    /// A name it doesn't know is skipped with a warning. No variable.
    /// </summary>
    public List<string>? WebMetasearchEngines { get; set; }

    /// <summary>
    /// The filter the built-in metasearch asks for (2026-11-06, the user's call: off by default): <see cref="Web.BuiltInMetaSearch.SafeSearchNames"/>'
    /// words, anything else reading as off with a warning. It reaches Bing, Brave and Startpage. DuckDuckGo gets no value under any of them, as in
    /// SearXNG, and Wikipedia has no filter to set. No variable.
    /// </summary>
    public string WebMetasearchSafeSearch { get; set; } = Web.BuiltInMetaSearch.DefaultSafeSearch;

    /// <summary>
    /// A Brave Search API key (<c>Web metasearch Brave API key</c>, 2026-11-07, the user's ask): while one is set, the metasearch's <c>brave</c> row asks the API
    /// (through <see cref="Web.BuiltInMetaSearch"/>) instead of reading Brave's results page, which can refuse a client; empty keeps the page.
    /// Kept encrypted with DPAPI as <see cref="YouTubeApiKey"/> is, sent only to api.search.brave.com, in the <c>X-Subscription-Token</c> header
    /// (never in a URL, and left behind by a redirect to another site). Copied by <c>/profile push|pull keys</c> and kept by a plain
    /// <c>/profile reset</c>, the other keys' way. Never logged (<see cref="SettingsDiff.Secrets"/>). Variable
    /// <see cref="EnvironmentOverrides.BraveApiKeyVariable"/> (plain).
    /// </summary>
    public string WebMetasearchBraveApiKey { get; set; } = "";

    /// <summary>
    /// Whether a turn offers the Hugging Face tools (2026-12-05, the user's ask): <c>hf_search</c>, <c>hf_repo</c> and <c>hf_card</c>, which search
    /// Hugging Face and check what fits this PC, read-only, nothing downloaded. Off by default (the user's call): a profile that never saved it reads
    /// off too. The HuggingFace tab of <c>/tools</c> › Apps; read at each turn, no reconnect. No variable. <c>/hf</c>'s pane works either way.
    /// </summary>
    public bool HuggingFaceTools { get; set; }

    /// <summary>
    /// A Hugging Face access token (<c>Hugging Face API key</c>, 2026-12-05; read-only is enough, made at huggingface.co › Settings › Access Tokens):
    /// raises the API's rate limit and opens gated and private repos to <c>/hf</c>, the <c>hf_*</c> tools and <c>/sampling</c>'s Hugging Face read.
    /// Kept encrypted as <see cref="YouTubeApiKey"/> is, sent only to huggingface.co itself (never to its CDN, never to a catalog download).
    /// Copied by <c>/profile push|pull keys</c> and kept by a plain <c>/profile reset</c>, the other keys' way. Never logged
    /// (<see cref="SettingsDiff.Secrets"/>). Variable <see cref="EnvironmentOverrides.HuggingFaceKeyVariable"/> (plain).
    /// </summary>
    public string HuggingFaceApiKey { get; set; } = "";

    /// <summary>
    /// Whether a turn offers the model <c>web_search</c> and <c>web_fetch</c>; read at each turn like
    /// <see cref="Memory"/>, no reconnect. Off, the default rules lose their web sentence.
    /// The row is the one switch (<c>/web</c> went 2026-09-18). Off by default since 2026-09-29 (the user's call, with
    /// <see cref="FileTools"/>). No variable.
    /// </summary>
    public bool WebTools { get; set; }

    // ─── MCP ────────────────────────────────────────────────────────────────────

    /// <summary>
    /// How long one MCP server gets to answer the initialize handshake and list its tools at a
    /// connect: <see cref="MinMcpConnectTimeout"/> to <see cref="MaxMcpConnectTimeout"/> seconds; past
    /// it the server is <c>failed: timed out</c> and the others are unaffected. Read at the next
    /// connect (startup, a profile switch, a flip, <c>reload</c>), no reconnect of its own. The
    /// second row of <c>/mcp</c>' Options tab (2026-09-20). No variable.
    /// </summary>
    public int McpConnectTimeoutSeconds { get; set; } = DefaultMcpConnectTimeout;

    public const int MinMcpConnectTimeout = 5;
    public const int MaxMcpConnectTimeout = 300;
    public const int DefaultMcpConnectTimeout = 30;

    /// <summary>
    /// The master switch over the MCP servers <c>mcp.json</c> names (the profile's, then the home's):
    /// on, every server not in <see cref="McpServersDisabled"/> is started at startup and after a
    /// profile switch and its tools are offered as <c>&lt;server&gt;__&lt;tool&gt;</c>; off, nothing is
    /// started and the <c>/mcp</c> pane still lists the config. A flip reconnects (disconnects) at once,
    /// so it is refused mid-turn. The first row of <c>/mcp</c>' Options tab (2026-09-20). No variable.
    /// Off by default since 2026-09-21 (the user's call): a profile opts in on that row, so a fresh
    /// install starts nothing it was not asked to.
    /// </summary>
    public bool McpServers { get; set; }

    /// <summary>
    /// Whether a saved session keeps the pictures MCP tools return (2026-11-21, feature idea #31, the user's call): off (the default), the
    /// conversation holds them until it ends but <c>sessions.db</c> gets a line naming each instead, as <see cref="CameraKeepInSessions"/>
    /// does; a browser screenshot can hold anything on the page. <c>/mcp</c> › Options' third row. No variable.
    /// </summary>
    public bool McpKeepInSessions { get; set; }

    /// <summary>
    /// The MCP servers switched off by name on <c>/mcp</c>' Servers tab (2026-09-20): sorted
    /// ordinal, no duplicates, written by <c>ToolsText.Flip</c> like <see cref="ToolsDisabled"/>.
    /// Not a settings row — the second list in the file. A name no file names any more stays
    /// harmless. No variable, no clear.
    /// </summary>
    public List<string> McpServersDisabled { get; set; } = [];

    /// <summary>
    /// The Claude Code CLI <c>/claude</c> starts (2026-09-27): a full path, or empty to look for <c>claude.exe</c> on the
    /// PATH, then npm's <c>claude.cmd</c>, then <c>%USERPROFILE%\.local\bin</c> (<see cref="Claude.ClaudeExecutable"/>).
    /// <c>/settings</c>' Anthropic tab's second row, under the Claude Code server's (2026-10-10; <c>/tools</c>' ClaudeCode tab's first row until then); read at each <c>/claude</c>
    /// and by the Claude Code server. Variable <see cref="EnvironmentOverrides.ClaudeCodeExeVariable"/>.
    /// </summary>
    public string ClaudeCodeExecutable { get; set; } = "";

    /// <summary>
    /// What the Claude Code child may do on its own (2026-09-27): one of <see cref="Claude.ClaudePermission.Names"/> —
    /// <c>read-only</c> (read, search, fetch) or <c>read-write</c> (file edits accepted, commands denied; <c>edit</c> until
    /// 2026-10-10, when <c>full</c> was retired too, the user's call). Nothing past the level is asked about: it is denied
    /// (<c>--permission-prompts none</c>) and the reply says so. Anything else, the retired words included, reads as
    /// <see cref="Claude.ClaudePermission.Default"/>. Read at each <c>/claude</c>. Variable
    /// <see cref="EnvironmentOverrides.ClaudeCodePermissionsVariable"/>.
    /// </summary>
    public string ClaudeCodePermissions { get; set; } = Claude.ClaudePermission.Default;

    /// <summary>The <c>--model</c> of a <c>/claude</c> run (2026-09-27): an alias (<c>opus</c>, <c>sonnet</c>) or a full name; empty = the CLI's own. No variable.</summary>
    public string ClaudeCodeModel { get; set; } = "";

    /// <summary>The <c>--effort</c> of a <c>/claude</c> run (2026-09-27): one of <see cref="Claude.ClaudeEffort.Names"/>; empty = the CLI's own. No variable.</summary>
    public string ClaudeCodeEffort { get; set; } = Claude.ClaudeEffort.Default;

    // ─── Profile advisors (2026-10-10) ──────────────────────────────────────────────
    // neon_advisor and /advisor (2026-10-10, the user's ask: this profile consults the others, each in a role of its own, on
    // its own profile's server and under its own persona; the master's read-only tools, a thread per advisor). The Advisors
    // tab of /settings.

    /// <summary>
    /// Whether the model is offered <c>neon_advisor</c> (2026-10-10): the Advisors group's switch, the Advisors tab's first row.
    /// Off by default, as every group. <c>/advisor</c> works either way. Variable <see cref="EnvironmentOverrides.AdvisorsVariable"/>.
    /// </summary>
    public bool Advisors { get; set; }

    /// <summary>
    /// The advisors (2026-10-10): another profile and the role it advises in, one entry per profile, in the order added. Null or
    /// empty: none, and <c>neon_advisor</c> is not offered. An entry whose profile is gone shows <c>(missing)</c> and is refused. No variable.
    /// </summary>
    public List<AdvisorEntry>? AdvisorList { get; set; }

    /// <summary>
    /// What an advisor call sends besides the model's question (2026-10-10, the retired Claude Code advisor tool's choice): one of
    /// <see cref="NeonSidekick.Advisors.AdvisorContextMode.Names"/> — <c>brief</c>, the question and the model's own context argument;
    /// <c>recent</c>, those and the last messages of the conversation. Anything else reads as <c>brief</c>. No variable. The model's
    /// <c>neon_advisor</c> calls only since later on 2026-10-10 (the user's call): <c>/advisor</c> always sends the recent messages.
    /// </summary>
    public string AdvisorContext { get; set; } = NeonSidekick.Advisors.AdvisorContextMode.Default;

    /// <summary>The most <c>neon_advisor</c> calls one turn may make, all advisors together (2026-10-10), <see cref="MinAdvisorCallsPerTurn"/> to <see cref="MaxAdvisorCallsPerTurn"/>. No variable.</summary>
    public int AdvisorCallsPerTurn { get; set; } = DefaultAdvisorCallsPerTurn;

    public const int MinAdvisorCallsPerTurn = 1;
    public const int MaxAdvisorCallsPerTurn = 10;
    public const int DefaultAdvisorCallsPerTurn = 2;

    /// <summary>
    /// The tool round trips an advisor may make before it answers (2026-10-10), 0 to <see cref="MaxAdvisorToolIterations"/>: 0 offers
    /// it no tools; its last round is always asked for words. No variable.
    /// </summary>
    public int AdvisorMaxToolIterations { get; set; } = DefaultAdvisorMaxToolIterations;

    public const int MaxAdvisorToolIterations = 10;
    public const int DefaultAdvisorMaxToolIterations = 4;

    /// <summary>
    /// How many earlier questions and answers each advisor keeps in its thread (2026-10-10), <see cref="MinAdvisorThreadPairs"/> to
    /// <see cref="MaxAdvisorThreadPairs"/>: the oldest pair goes first. The thread is the session's: <c>/new</c> starts it over. No variable.
    /// </summary>
    public int AdvisorThreadPairs { get; set; } = DefaultAdvisorThreadPairs;

    public const int MinAdvisorThreadPairs = 1;
    public const int MaxAdvisorThreadPairs = 50;
    public const int DefaultAdvisorThreadPairs = 10;

    /// <summary>
    /// What an advisor whose profile names another embedded model than the running one gets (2026-10-10, the user's call; Botchat
    /// multi-embedded's values, <see cref="App.BotChatMultiEmbedded.Names"/>): <c>parent-server</c> (the default) the running model,
    /// with a warning; <c>multi-server</c> an extra <c>llama-server</c> of its own, kept for later calls until the embedded switch goes off or the exit
    /// (since 2026-10-16 a botchat's end and <c>/botchat --kill</c> no longer stop it: the extras carry their owners, <see cref="EmbeddedLlm.ExtraOwner"/>). Anything else reads as
    /// <c>parent-server</c>. No variable.
    /// </summary>
    public string AdvisorEmbedded { get; set; } = App.BotChatMultiEmbedded.Default;

    /// <summary>Whether each advisor call waits for the user's yes on the approval pane (2026-10-10, as the retired Claude Code advisor tool's); headless has no one to ask, so a call there is refused. No variable.</summary>
    public bool AdvisorConfirm { get; set; }
    // ─── Anthropic API (2026-09-27) ────────────────────────────────────────────────

    /// <summary>
    /// Whether the Anthropic API is offered as a server (2026-09-27, the user's ask: Anthropic's Messages API as one more
    /// <c>/server</c> choice, off by default — every message costs money on the key's account). Offered only while a key
    /// is set too (<see cref="Llm.Anthropic.ClaudeApi.Offered"/>): then <c>/server</c> and the startup picker list a
    /// <c>Anthropic API</c> row, and picking it saves <see cref="Llm.Anthropic.ClaudeApi.BaseUrl"/> as the LLM URL. The
    /// <c>/settings</c>' Anthropic tab's first API row (2026-10-03; under <c>/claude</c>'s since 2026-10-10; <c>/tools</c>' ClaudeCode tab's first API row, under the advisor's, from 2026-09-29; <c>/settings</c>' Claude (API) tab's first until then); a reconnect. Variable <see cref="EnvironmentOverrides.AnthropicApiVariable"/>.
    /// </summary>
    public bool AnthropicApi { get; set; }

    /// <summary>
    /// The Anthropic API key (2026-09-27): kept encrypted with DPAPI for this Windows user on this machine (<c>dpapi:</c>
    /// and the blob, <see cref="Sql.WindowsCredentials"/>), so the profile file never holds it in clear; a plain value
    /// (a hand edit) is used as it is and encrypted at the next save from the menu. Sent only to the Anthropic API — never
    /// to a local server, which gets <see cref="LlmApiKey"/>. Never logged (<see cref="SettingsDiff.Secrets"/>). Variable
    /// <see cref="EnvironmentOverrides.AnthropicApiKeyVariable"/> (plain).
    /// </summary>
    public string AnthropicApiKey { get; set; } = "";

    /// <summary>
    /// The <c>max_tokens</c> every Anthropic API request carries (2026-09-27): the API requires one, and a reply that
    /// reaches it stops mid-sentence (logged). Thinking counts inside it. <see cref="MinAnthropicApiMaxTokens"/> to
    /// <see cref="MaxAnthropicApiMaxTokens"/>; a reconnect. No variable.
    /// </summary>
    public int AnthropicApiMaxTokens { get; set; } = DefaultAnthropicApiMaxTokens;

    public const int MinAnthropicApiMaxTokens = 1_024;
    public const int MaxAnthropicApiMaxTokens = 128_000;
    public const int DefaultAnthropicApiMaxTokens = 32_000;

    /// <summary>
    /// Whether Anthropic API requests carry prompt-cache breakpoints (2026-09-27, on by default): the tools and system
    /// prompt, and the conversation so far, are read back from the cache at a tenth of the price on the next request.
    /// A reconnect. No variable.
    /// </summary>
    public bool AnthropicApiPromptCaching { get; set; } = true;

    // ─── OpenAI API (2026-10-03) ────────────────────────────────────────────────

    /// <summary>
    /// Whether the OpenAI API is offered as a server (2026-10-03, the user's ask: OpenAI's own API as one more <c>/server</c>
    /// choice, the Anthropic API's twin, off by default — every message costs money on the key's account). Offered only while a
    /// key is set too (<see cref="Llm.OpenAIPlatform.OpenAIApi.Offered"/>): then <c>/server</c> and the startup picker list an
    /// <c>OpenAI API</c> row, and picking it saves <see cref="Llm.OpenAIPlatform.OpenAIApi.BaseUrl"/> as the LLM URL. Spoken to over the
    /// Responses API (<see cref="Llm.OpenAIPlatform.OpenAIApiChatClient"/>). <c>/settings</c>' OpenAI tab's first row; a reconnect. Variable
    /// <see cref="EnvironmentOverrides.OpenAIApiVariable"/>.
    /// </summary>
    public bool OpenAIApi { get; set; }

    /// <summary>
    /// The OpenAI API key (2026-10-03): kept encrypted with DPAPI as <see cref="AnthropicApiKey"/> is, sent only to the OpenAI API
    /// (a Bearer token) — never to a local server, which gets <see cref="LlmApiKey"/>, nor to the Anthropic API. A saved
    /// <see cref="LlmUrl"/> on api.openai.com took <see cref="LlmApiKey"/> as any server until then; it now needs this key and
    /// <see cref="OpenAIApi"/>. Never logged (<see cref="SettingsDiff.Secrets"/>). Variable
    /// <see cref="EnvironmentOverrides.OpenAIApiKeyVariable"/> (plain).
    /// </summary>
    public string OpenAIApiKey { get; set; } = "";

    /// <summary>
    /// The <c>max_output_tokens</c> every OpenAI API request carries (2026-10-03, the user's ask), reasoning counted inside
    /// it; 0 (the default) sends none and the model's own ceiling applies. Else <see cref="MinOpenAIApiMaxTokens"/> to
    /// <see cref="MaxOpenAIApiMaxTokens"/>; a reply that reaches it stops short. A reconnect. No variable.
    /// </summary>
    public int OpenAIApiMaxTokens { get; set; }

    public const int MinOpenAIApiMaxTokens = 1_024;
    public const int MaxOpenAIApiMaxTokens = 128_000;

    /// <summary>The <c>OpenAI-Organization</c> header (2026-10-03, the user's ask: an account in several organizations); empty sends none, the key's default organization then. A reconnect. No variable.</summary>
    public string OpenAIApiOrganization { get; set; } = "";

    /// <summary>The <c>OpenAI-Project</c> header (2026-10-03, the user's ask); empty sends none, the key's own project then (a project key names it already). A reconnect. No variable.</summary>
    public string OpenAIApiProject { get; set; } = "";

    // ─── Hosted APIs: Gemini, OpenRouter (2026-12-11) ──────────────────────────────

    /// <summary>
    /// The hosted providers' switches and keys (2026-12-11, the hosted-providers plan, the user's ask: Gemini and OpenRouter as first-class Frontier
    /// servers, one <c>/settings</c> › Frontier tab each), by <see cref="Llm.Hosted.HostedProvider.Id"/> (<c>gemini</c>, <c>openrouter</c>; ignoring case).
    /// A provider is offered in <c>/server</c> while its entry is on and its key reads (<see cref="Llm.Hosted.HostedProviders.Offered"/>), and its key
    /// goes only to its own host (<see cref="Llm.ApiKeys.For"/>). Off and empty by default; unknown ids are kept and ignored; a null entry reads as
    /// off with no key (<see cref="Settings.HostedApis.Get"/>). The keys are encrypted at rest (<see cref="SettingsSecrets.ProtectAtRest"/>) and the
    /// whole property is redacted in diffs. <c>/profile reset</c> keeps each key and turns its switch off. Variables
    /// <c>NEONSIDEKICK_&lt;ID&gt;_API</c> and <c>NEONSIDEKICK_&lt;ID&gt;_API_KEY</c> (<see cref="EnvironmentOverrides"/>).
    /// </summary>
    public Dictionary<string, HostedApiEntry>? HostedApis { get; set; }

    // ─── Claude Code server (2026-09-30) ───────────────────────────────────────────

    /// <summary>
    /// Whether the Claude Code CLI is offered as a server (2026-09-30, the user's ask: the <c>claude</c> CLI kept running as
    /// an open session and used as the chat's server; off by default). Offered only while the CLI is found too
    /// (<see cref="Claude.ClaudeCliEndpoint.Offered"/>: <see cref="ClaudeCodeExecutable"/>, else the PATH): then <c>/server</c>
    /// and the startup picker list a <c>Claude Code</c> row, and picking it saves <see cref="Claude.ClaudeCliEndpoint.BaseUrl"/>
    /// as the LLM URL and the <c>--model</c> word as the LLM model. Claude Code's own tools are all off there: the model gets
    /// the app's tools, over an MCP server the app hosts. <c>/settings</c>' Anthropic tab's first row (2026-10-10; its last from 2026-10-03; <c>/tools</c>' ClaudeCode tab's until then); a reconnect. Variable
    /// <see cref="EnvironmentOverrides.ClaudeCodeServerVariable"/>.
    /// </summary>
    public bool ClaudeCodeServer { get; set; }

    // ─── Embedded model (2026-09-29) ───────────────────────────────────────────────
    // The embedded model (2026-09-29, the user's ask: a small model the app downloads from Hugging Face and runs itself on
    // llama.cpp's llama-server, a /server choice like any other). Which model runs is the LLM URL (EmbeddedLlm.EmbeddedEndpoint)
    // and the LLM model (a EmbeddedLlm.EmbeddedModelCatalog id); these four say how it runs. Each is a reconnect, and the
    // server restarts only when what it was started with changed (EmbeddedLlm.LlamaLaunch).

    /// <summary>
    /// Whether the embedded model is offered at all (2026-09-29, the user's ask): off takes its models out of
    /// <c>/server</c> (and <c>/server embedded</c>), a saved embedded URL then reads as none, and a running
    /// <c>llama-server</c> stops at the reconnect the change brings — its memory is free again. Installed models stay on
    /// disk; the <c>Embedded models</c> row still removes them, but installs and uses only with this on. The Embedded tab's first row. <c>EmbeddedLlmEnabled</c>
    /// / <c>Embedded LLM enabled</c> until later that day, when the user named it <c>Embedded LLM server enabled</c>; the key
    /// follows the label without the <c>Enabled</c> suffix, so a saved off went back to on once. <c>Embedded servers enabled</c>
    /// since 2026-10-02 (the user's ask), the label alone: the key stayed. No variable.
    /// Off by default since 2026-10-21 (the user's call: no server is on by default; on until then): the Connect a model page's embedded
    /// row turns it on (<c>ChatScreen.ConnectPageAsync</c>), and so does an embedded URL from <c>--url</c> or <c>NEONSIDEKICK_LLM_URL</c>,
    /// for that run only (<c>SidekickApp.EmbeddedByUrl</c>). A profile that saved it on keeps it.
    /// </summary>
    public bool EmbeddedLlmServer { get; set; }

    /// <summary>
    /// Which llama.cpp build runs the embedded model (2026-09-29): one of <see cref="EmbeddedLlm.EmbeddedBackends.Names"/> —
    /// <c>auto</c> (the default: CUDA with an NVIDIA driver new enough, else Vulkan, else the CPU;
    /// <see cref="EmbeddedLlm.LlamaBackendDetect"/>), <c>cuda</c>, <c>vulkan</c> or <c>cpu</c>. Anything else reads as
    /// <c>auto</c>. Each build is downloaded on first use. Variable <see cref="EnvironmentOverrides.EmbeddedBackendVariable"/>.
    /// </summary>
    public string EmbeddedBackend { get; set; } = EmbeddedLlm.EmbeddedBackends.Auto;

    /// <summary>
    /// The embedded server's context window in tokens (2026-09-29): 0 to fit — the largest context the GPU holds beside the
    /// model within <see cref="EmbeddedVramBudget"/>, from the model's own window (Gemma 4 E2B/E4B: 128K) down to 4096, as
    /// llama.cpp's fit sizes an unset <c>-c</c> (left out since 2026-09-30: <c>-c 0</c> read as the model's whole window, and
    /// fit moved layers to the CPU instead, a ninth of the speed; "the model's own" until later on 2026-09-29) — else
    /// <see cref="EmbeddedLlm.EmbeddedContextSize.Min"/> to <see cref="EmbeddedLlm.EmbeddedContextSize.Max"/>, which fit never
    /// shrinks. Fit by default since later on 2026-09-29 (the user's call; 32768 until then, which a profile that saved it keeps).
    /// Variable <see cref="EnvironmentOverrides.EmbeddedContextVariable"/>.
    /// </summary>
    public int EmbeddedContextSize { get; set; } = EmbeddedLlm.EmbeddedContextSize.Default;

    /// <summary>
    /// The embedded server's KV cache precision (2026-12-02, the user's pick and values): <c>fit</c> (the default, the user's call) picks the
    /// most precise cache whose fitted context reaches <see cref="EmbeddedFitContext"/> (llama.cpp's <c>llama-fit-params</c>, run before the
    /// start), <c>16-bit</c> (f16; <c>full</c> until later that day, still read), <c>8-bit</c> (q8_0, about half) or <c>4-bit</c> (q4_0, about a quarter, can cost quality on long contexts).
    /// One of <see cref="EmbeddedLlm.EmbeddedKvCache.Names"/>; anything else reads as <c>fit</c>. A quantized cache needs flash attention.
    /// The fit marks follow it. A change restarts the server. No variable.
    /// </summary>
    public string EmbeddedKvCache { get; set; } = EmbeddedLlm.EmbeddedKvCache.Default;

    /// <summary>
    /// The context <see cref="EmbeddedKvCache"/> <c>fit</c> aims for, in tokens (2026-12-02, the user's idea and name, <i>Embedded fit target</i>; a row of
    /// its own until later that day, part of the KV cache row's value and picker since, <c>fit 128k</c>, the user's call):
    /// 32k, 64k, 128k (the default), 192k or 256k (<see cref="EmbeddedLlm.EmbeddedFitContext.Values"/>), held to the model's own window. Read
    /// only while the cache is <c>fit</c> and <see cref="EmbeddedContextSize"/> is 0 (a set length is the target). A change restarts the
    /// server. No variable.
    /// </summary>
    public int EmbeddedFitContext { get; set; } = EmbeddedLlm.EmbeddedFitContext.Default;

    /// <summary>
    /// How many of the model's layers the embedded server puts on the GPU (2026-09-29): <c>auto</c> (the default: llama.cpp
    /// fits what the free VRAM holds) or a count from 0 (CPU only) to 999. <c>all</c> went on 2026-12-04 (the user's call): <see cref="EmbeddedVramOnly"/>
    /// is the one way to put every layer on the GPU, and a saved <c>all</c> loads as <c>auto</c> with it on (<see cref="RetiredWords"/>). No variable.
    /// </summary>
    public string EmbeddedGpuLayers { get; set; } = EmbeddedLlm.EmbeddedGpuLayers.Auto;

    /// <summary>
    /// How much of the GPU's dedicated memory the embedded server may fill (later on 2026-09-29, the user's ask: "a maximum
    /// VRAM budget, like 92%"): 0 is off (llama.cpp's fit leaves 1 GiB free per device), else
    /// <see cref="EmbeddedLlm.EmbeddedVramBudget.Min"/> (10 since 2026-12-11, 50 before) to <see cref="EmbeddedLlm.EmbeddedVramBudget.Max"/> % of the adapter
    /// with the most memory — the rest, passed as <c>--fit-target</c>, is left free — or <c>fit</c> (<see cref="EmbeddedLlm.EmbeddedVramBudget.Fit"/>, −1: 95 %,
    /// lowered by itself after a spill by up to 1 GiB, what loaded remembered per model). The default is <c>fit</c> since 2026-12-11 (the user's pick; 91 from
    /// 2026-12-02, 89 from 2026-11-12, 92 from 2026-11-06, 91 from 2026-09-30, off before that), and a profile keeps the budget it saved. It sizes only what fit may: an
    /// <see cref="EmbeddedContextSize"/> of 0 and <see cref="EmbeddedGpuLayers"/> <c>auto</c>; with a set context that does not fit
    /// under it, fit's one lever is the layers, which then go to the CPU, slowly. CUDA and Vulkan only; a change restarts the
    /// server. No variable.
    /// </summary>
    public int EmbeddedVramBudget { get; set; } = EmbeddedLlm.EmbeddedVramBudget.Default;

    /// <summary>
    /// Whether the embedded server must stay in VRAM (2026-10-01, the user's ask: "forbid spilling over into system RAM if
    /// VRAM runs out"; off by default until later that day, on since, the user's call — a profile saved with it off keeps it
    /// off, as Embedded VRAM budget's did). llama.cpp has no such switch, and memory reaches system RAM two ways: llama.cpp's fit
    /// moving layers to the CPU (<see cref="EmbeddedGpuLayers"/> <c>auto</c>), and on Windows the NVIDIA driver's CUDA sysmem
    /// fallback, which places what does not fit in shared memory without llama.cpp knowing. On, every layer goes on the GPU
    /// (<c>-ngl all</c>, whatever <see cref="EmbeddedGpuLayers"/> says; fit then shrinks only an unset context), and a load
    /// that still spilled — an allocation that failed, layers on the CPU, shared GPU memory beyond llama.cpp's pinned
    /// buffers — is stopped and the connect refused with what to lower (<see cref="EmbeddedLlm.VramSpill"/>). Refused on the
    /// CPU backend, on Vulkan over a GPU with under 1 GiB of its own memory (an integrated GPU, whose every allocation is
    /// shared), and for a load whose layer line never came, so it could not be checked (the same day's review). The driver's own switch is the NVIDIA Control Panel's per-program "CUDA - Sysmem Fallback Policy"; the
    /// app never changes it. A change restarts the server. No variable.
    /// </summary>
    public bool EmbeddedVramOnly { get; set; } = true;

    /// <summary>
    /// How the embedded models' files come down from Hugging Face (2026-09-30, the user's ask and names): <c>parallel</c> (the
    /// default: each file over <see cref="Speech.ModelStore.ParallelConnections"/> ranged connections, about twice one stream's
    /// speed as measured that day) or <c>single</c> (one connection per file, as before), <see cref="EmbeddedLlm.EmbeddedHfDownloadTypes.Names"/>.
    /// Read as each download starts: no reconnect, no variable. A download already begun resumes in the form it began in.
    /// </summary>
    public string EmbeddedHfDownloadType { get; set; } = EmbeddedLlm.EmbeddedHfDownloadTypes.Default;

    /// <summary>
    /// Whether the embedded server loads the model's vision projector (2026-09-29, on by default): images can then be sent
    /// to it. Off saves about 1 GB of memory; an image sent then is refused with a word. Every install downloads the
    /// projector either way. No variable.
    /// </summary>
    public bool EmbeddedVision { get; set; } = true;

    /// <summary>
    /// Whether the embedded server drafts ahead, MTP multi-token prediction (2026-09-29, the user's ask; on by default):
    /// speculative decoding with the model's drafter (<see cref="EmbeddedLlm.EmbeddedModel.Drafter"/>, fetched at the start
    /// when missing) or the head its weights carry (<see cref="EmbeddedLlm.EmbeddedModel.MtpHead"/>). The model checks
    /// every drafted token, so the answer is the same, only faster; off is the way back if a build misbehaves with it, and
    /// off no drafter is loaded, nor downloaded with an install (the next start with it on fetches one). A model without
    /// MTP runs the same either way. <c>EmbeddedMtp</c> / <c>Embedded MTP</c> until later that day, when the user named it
    /// <c>Embedded drafter</c>; the key follows the label, so a saved off went back to on once. No variable.
    /// </summary>
    public bool EmbeddedDrafter { get; set; } = true;

    /// <summary>
    /// The minutes the embedded model may sit idle before it is unloaded (2026-11-16, plan lucid-roaming-lantern #44, the user's ask):
    /// no request in flight, no load, reflection, title, turn, botchat, Ralph loop, code audit or gap review running. The next message or
    /// command loads it again under 🦙 (Esc cancels). A model parked behind another server (<c>LLM one local model</c> off) is stopped by the
    /// same rule; a botchat's or an advisor's extra servers too, each on its own clock (2026-12-05; they stayed until then). 0, the default, is off. <see cref="MinEmbeddedIdleUnloadMinutes"/> to
    /// <see cref="MaxEmbeddedIdleUnloadMinutes"/>; a value outside is warned and read as off (<see cref="EmbeddedLlm.EmbeddedIdleUnload.Resolve"/>).
    /// Not read by headless runs. No variable.
    /// </summary>
    public int EmbeddedIdleUnloadMinutes { get; set; } = DefaultEmbeddedIdleUnloadMinutes;

    /// <summary>
    /// Whether the embedded model's first prompt is read ahead (2026-12-02, the user's yes): after each connect of the embedded server one
    /// background request carries the next turn's system prompt and tools, so the first message reads only its own lines (🫖 on the lower rule
    /// meanwhile; a double-click cancels it). On by default. Never a hosted API or another server; not read by headless runs. No variable.
    /// </summary>
    public bool EmbeddedWarmup { get; set; } = true;

    /// <summary>Off. Pinned.</summary>
    public const int DefaultEmbeddedIdleUnloadMinutes = 0;

    public const int MinEmbeddedIdleUnloadMinutes = 0;

    /// <summary>A day.</summary>
    public const int MaxEmbeddedIdleUnloadMinutes = 1440;

    // ─── Home Assistant (2026-09-28) ────────────────────────────────────────────
    // The ha_ tools and /ha (2026-09-28, the user's ask: "plan an integration for Home Assistant" — a Docker instance with
    // Hue lights and a Bravia TV; read and act, the risky calls behind the pane; /ha for direct control; Assist as a fallback).

    /// <summary>
    /// Whether a turn offers the Home Assistant tools (<c>ha_overview</c>, <c>ha_lights</c>, …) over the server at
    /// <see cref="HomeAssistantUrl"/> (2026-09-28); read at each turn like <see cref="ComfyTools"/>, no reconnect. On by
    /// default until 2026-09-29 (it offered nothing until a URL and a token were set); off since, the user's call. The
    /// Home Assistant tab of <c>/tools</c>. No variable.
    /// </summary>
    public bool HomeAssistantTools { get; set; }

    /// <summary>
    /// The Home Assistant server (2026-09-28): <c>http://localhost:8123</c> or another machine on the LAN — the user's own
    /// server like <see cref="ComfyUrl"/>, so never judged by the web tools' network mode. Empty = no Home Assistant tool.
    /// Variable: <c>NEONSIDEKICK_HA_URL</c>.
    /// </summary>
    public string HomeAssistantUrl { get; set; } = "";

    /// <summary>
    /// The long-lived access token (2026-09-28; made in Home Assistant under the user's profile, Security): kept encrypted
    /// with DPAPI for this Windows user on this machine (<c>dpapi:</c> and the blob, as <see cref="AnthropicApiKey"/>), so the
    /// profile file never holds it in clear; a plain value (a hand edit) is used as it is and encrypted at the next save from
    /// the menu. Never logged (<see cref="SettingsDiff.Secrets"/>). Variable <c>NEONSIDEKICK_HA_TOKEN</c> (plain).
    /// </summary>
    public string HomeAssistantToken { get; set; } = "";

    /// <summary>
    /// What the model may switch (2026-09-28, the user's call: "read + act, ask for risky"): one of
    /// <see cref="HomeAssistant.HaPolicy.Names"/> — <c>off</c> (reads only), <c>ask</c> (the default: the services in
    /// <see cref="HomeAssistantSafeServices"/> run, anything else waits for the user's yes on the pane; headless refuses
    /// it), <c>allow</c> (everything runs). Anything else reads as <c>ask</c>. <c>/ha</c> is never judged. No variable.
    /// </summary>
    public string HomeAssistantActionPolicy { get; set; } = HomeAssistant.HaPolicy.Default;

    /// <summary>
    /// The services that run without asking under <c>ask</c> (2026-09-28): <c>domain.service</c> entries, <c>domain.*</c>
    /// for a whole domain. Null = <see cref="HomeAssistant.HaPolicy.DefaultSafeServices"/> (the lights, a scene, the TV's
    /// power, volume, source and playback, the to-do lists); <c>conversation.process</c> lets <c>ha_assist</c> run unasked (2026-10-14).
    /// profile.json only, no row. No variable.
    /// </summary>
    public List<string>? HomeAssistantSafeServices { get; set; }

    /// <summary>
    /// The conversation agent <c>ha_assist</c> and <c>/ha say</c> talk to (2026-09-28): an agent's id
    /// (<c>conversation.google_generative_ai</c>); empty = Home Assistant's default. No variable.
    /// </summary>
    public string HomeAssistantAssistAgent { get; set; } = "";

    /// <summary>Seconds one Home Assistant request may take (2026-09-28): <see cref="MinHomeAssistantTimeoutSeconds"/> to <see cref="MaxHomeAssistantTimeoutSeconds"/>. No variable.</summary>
    public int HomeAssistantTimeoutSeconds { get; set; } = DefaultHomeAssistantTimeoutSeconds;

    public const int MinHomeAssistantTimeoutSeconds = 2;
    public const int MaxHomeAssistantTimeoutSeconds = 60;
    public const int DefaultHomeAssistantTimeoutSeconds = 10;

    // ─── Printing (2026-09-28) ──────────────────────────────────────────────────
    // /print and print_file (2026-09-28, the user's ask: send a file to a printer; the app draws text, markdown and pictures
    // itself, anything else goes to its own program; the model's prints ask first).

    /// <summary>
    /// Whether a turn offers <c>print_file</c> and <c>list_printers</c> (2026-09-28). Off by default: printing spends paper, and a
    /// profile opts in. <c>/print</c> works either way. The Print tab of <c>/tools</c>. No variable.
    /// </summary>
    public bool PrintTools { get; set; }

    /// <summary>
    /// What the model may print (2026-09-28, the user's call): one of <see cref="Printing.PrintPolicy.Names"/> — <c>off</c> (list
    /// the printers only), <c>ask</c> (the default: every print waits for the user's yes on the pane; headless refuses it),
    /// <c>allow</c> (it prints). Anything else reads as <c>ask</c>. <c>/print</c> is never judged. No variable.
    /// </summary>
    public string PrintActionPolicy { get; set; } = Printing.PrintPolicy.Default;

    /// <summary>The printer a print goes to when none is named (2026-09-28); empty = the Windows default. No variable.</summary>
    public string PrintDefaultPrinter { get; set; } = "";

    /// <summary>
    /// The body size in points a listing or a markdown file prints at (2026-09-28): <see cref="Printing.PrintLayout.MinFontSize"/>
    /// to <see cref="Printing.PrintLayout.MaxFontSize"/>; headings scale from it. No variable.
    /// </summary>
    public int PrintFontSize { get; set; } = Printing.PrintLayout.DefaultFontSize;

    /// <summary>
    /// What makes a PDF for <c>convert_to_pdf</c> and <c>/pdf</c> (2026-10-03, the user's ask): one of <see cref="Pdf.PdfEngine.Names"/> —
    /// <c>auto</c> (the default: Edge, Chrome or Brave, else Microsoft Print to PDF, which also takes over when the browser fails),
    /// <c>browser</c> (the browser or nothing) or <c>printer</c> (Microsoft Print to PDF always: Markdown, text and pictures only).
    /// Anything else reads as <c>auto</c>. The Print tab of <c>/tools</c>. No variable. Editing a PDF (<c>pdf_edit</c> and <c>/pdf</c>'s
    /// edits, 2026-10-14) needs the browser whatever this says: Microsoft Print to PDF cannot change one.
    /// </summary>
    public string PdfEngine { get; set; } = Pdf.PdfEngine.Default;

    // ─── Web UI (2026-10-14) ────────────────────────────────────────────────────
    // A browser front end the app hosts for the loaded profile (2026-10-14, the user's ask: the chat with its draft line and
    // panes, and the shopping list, from a phone on the home network). Kestrel in-process; a token swapped for a cookie.

    /// <summary>
    /// Whether this profile hosts the Web UI (2026-10-14): on, the app serves its pages on <see cref="WebUiPort"/> to
    /// <see cref="WebUiReach"/>, signed in with <see cref="WebUiToken"/>'s link (<c>/webui</c>). Off by default. A profile switch
    /// hands the server to the new profile's settings. The Web UI tab of <c>/settings</c> (under Client). No variable.
    /// </summary>
    public bool WebUi { get; set; }

    /// <summary>
    /// The TCP port the Web UI listens on (2026-10-14): <see cref="MinWebUiPort"/> to <see cref="MaxWebUiPort"/>. A port in use, or in a
    /// range Windows reserves, keeps the Web UI off with a notice. No variable.
    /// </summary>
    public int WebUiPort { get; set; } = DefaultWebUiPort;

    public const int MinWebUiPort = 1024;
    public const int MaxWebUiPort = 65535;
    public const int DefaultWebUiPort = 8765;

    /// <summary>
    /// Who may reach the Web UI (2026-10-14, the user's pick: the home network with a token): one of <see cref="NeonSidekick.WebUi.WebUiReach.Names"/>
    /// — <c>local</c> (the default since 2026-11-08, the user's pick: localhost only) or <c>lan</c> (your home network and your tailnet; every
    /// interface, a private address's browsers only).
    /// Anything else reads as <c>local</c> with a warning. No variable.
    /// </summary>
    public string WebUiReach { get; set; } = NeonSidekick.WebUi.WebUiReach.Default;

    /// <summary>
    /// The HTTPS address <c>/webui</c> offers first (2026-10-31, the user's pick: detect, plus a setting): <c>auto</c> (the default: Tailscale
    /// Serve's address, detected on Windows through Tailscale's local service; none off Windows), <c>off</c> (no HTTPS tab), or an
    /// <c>https://host[:port]</c> address typed for a proxy of one's own (<see cref="NeonSidekick.WebUi.WebUiHttpsSetting"/>). Its link and QR code
    /// hand the token to that host, so only the PC sets it: <c>/settings</c> is PC only from the page, and no tool writes settings. Read when
    /// <c>/webui</c> opens, so no restart. A value that no longer parses reads as <c>auto</c>. No variable.
    /// </summary>
    public string WebUiHttpsAddress { get; set; } = NeonSidekick.WebUi.WebUiHttpsSetting.Default;

    /// <summary>
    /// Whether the Web UI has its Chat tab (2026-10-15, the user's call: on by default): on, the page at <c>/</c> is the chat — the transcript, the
    /// composer, the PC's questions answered from the phone; off, there is no Chat tab: <c>/</c> goes to the first tab that is on (Home, then
    /// Shopping) or, with none on, to a page that says so, and the chat's APIs answer 404 (its event stream ends). The PC is unchanged. Read at
    /// each request. No variable.
    /// </summary>
    public bool WebUiChatControls { get; set; } = true;

    /// <summary>
    /// Whether the Web UI's Chat tab offers voice (2026-11-13, the webui-voice plan; off by default; shown as <i>Web UI voice controls</i> since
    /// 2026-11-20): on, the page shows 🎤 (tap to talk into the
    /// app's Whisper, on the HTTPS address) and 🔊 (replies to that page's messages spoken there, from Kokoro). It loads Kokoro, Whisper and Silero
    /// for the page even with <see cref="TtsOutput"/> and <see cref="SttInput"/> off, which stay the PC's switches alone; the page never starts a
    /// download. Needs <see cref="WebUi"/> and the Chat tab (<see cref="WebUiChatControls"/>). A change reconnects both voice sessions. No variable.
    /// </summary>
    public bool WebUiVoice { get; set; }

    /// <summary>
    /// Whether the Web UI's page may run slash commands (later on 2026-10-14, the user's call: off by default): on, the page sends the commands
    /// <c>App/WebCommands</c> allows — the ones that run, the pickers it shows as cards, the lists — and its dropdown completes them; off, a
    /// command from the page is refused naming this setting, and the dropdown offers the mentions alone. The Chat tab's alone
    /// (<see cref="WebUiChatControls"/>). Read at each request, so a change needs no restart. No variable.
    /// </summary>
    public bool WebUiCommands { get; set; }

    /// <summary>
    /// Whether the Web UI's dropdown shows the <c>%</c> and <c>*</c> connections' notes in full (later on 2026-10-14; off by default since 2026-10-16, the user's call, on from 2026-10-14):
    /// off, it lists their names alone. The dropdown only: the chat shows whatever the model says. The Chat tab's alone (<see cref="WebUiChatControls"/>).
    /// Read at each request. No variable.
    /// </summary>
    public bool WebUiConnectionDetails { get; set; }

    /// <summary>
    /// Whether a Web UI page may see and drive the Browser window during a bot check (2026-10-17, the user's call; off by default since
    /// 2026-11-20, the user's call, on until then). On, the
    /// page's bot check card shows the window live, and its taps, holds, scrolls and typing go into it; off, the card answers the allow ask and
    /// Give up alone. A signed-in page could otherwise click and type in a window holding the Browser profile's cookies, if only while a check
    /// the user allowed runs. Read when a check's wait opens and at each request, so a change needs no restart. The Chat tab's alone
    /// (<see cref="WebUiChatControls"/>). No variable.
    /// </summary>
    public bool WebUiBotCheckControl { get; set; }

    /// <summary>
    /// Whether the Web UI has its Home tab (2026-10-15, the user's call: off by default): on, the tab shows the home bar's tiles, and they
    /// toggle, its sheets run a device's actions, its scenes run, <i>Ask the house</i> asks Home Assistant's Assist and the video remote plays
    /// and pauses the PC's YouTube window — the home bar's own confirms (an unlock, a garage, gate or door opening, a disarm) still asked on the
    /// page. Off, there is no Home tab (later that day, the user's call: a read-only tab whose taps did nothing went; its link is hidden, its
    /// page goes to <c>/</c> and its APIs answer 404). It gates the Home tab alone; <c>/ha</c> from the chat is <see cref="WebUiCommands"/>'s.
    /// Read at each request. No variable.
    /// </summary>
    public bool WebUiHomeControls { get; set; }

    /// <summary>
    /// Whether the Web UI has its Shopping tab (2026-10-15, the user's call: off by default, so the tab is gone after the upgrade until it is
    /// turned on): on, the tab shows the shopping list, ticks its lines and changes the store; off, there is no Shopping tab (its link is hidden,
    /// its page goes to <c>/</c> and its APIs answer 404). The PC's <c>/shopping</c> and the shopping tools are unchanged. Read at each request.
    /// No variable.
    /// </summary>
    public bool WebUiShoppingControls { get; set; }

    /// <summary>
    /// Whether the Web UI has its Video tab (2026-10-16, the user's ask and calls: off by default, like Home and Shopping): on, the tab shows
    /// (where the app has a video window to build the web player beside) and plays videos and keeps the saved list, whatever
    /// <see cref="YouTubeOpenLinksIn"/> says, since a play started on the tab plays on the tab; off, there is no Video tab (its link is hidden,
    /// its page goes to <c>/</c> and its APIs answer 404) and <c>webui-window</c> plays in the video window instead. Read at each request. No
    /// variable.
    /// </summary>
    public bool WebUiYouTubeControls { get; set; }

    /// <summary>
    /// Whether the Web UI's pages wear the profile's theme (2026-10-15, the user's call: on by default): on, their accents, tones and grounds are
    /// the theme's (<c>/theme.css</c> from <see cref="Theme"/>'s palette) and follow a <c>/theme</c> at once; off, the pages keep their own default
    /// look. Read at each request. No variable.
    /// </summary>
    public bool WebUiProfileTheme { get; set; } = true;

    /// <summary>
    /// The Web UI's sign-in token (2026-10-14): 32 random bytes as hex, minted when the Web UI first serves and by <c>/webui reset</c>,
    /// kept encrypted for this Windows user (<see cref="SettingsSecrets"/>; the keychain on a Mac). A browser opens the link
    /// <c>/webui</c> shows and keeps a cookie. Never logged (<see cref="SettingsDiff.Secrets"/>); never copied to another profile
    /// (<see cref="Profiles.CopySettings"/>); a plain <c>/profile reset</c> keeps it. profile.json only, no row. No variable.
    /// </summary>
    public string WebUiToken { get; set; } = "";

    /// <summary>
    /// Whether a turn offers the timer tools (later on 2026-10-15, the user's ask: the Timers tab on <c>/tools</c> › Core): on
    /// <c>start_timer</c>, <c>stop_timer</c> and <c>list_timers</c> stand beside the clock; off (the default since 2026-11-07, the user's call; on until then) the model has none, its prompt drops
    /// the timer sentence, and bots and advisors have none either. <c>/timer</c> and the timers already running are the user's own hand and
    /// keep working. Read at each turn. No variable.
    /// </summary>
    public bool TimerTools { get; set; }

    /// <summary>
    /// The tone a countdown rings with when it goes off (2026-10-18, the user's ask: with TTS off nothing was heard): one of
    /// <see cref="Timers.TimerTones.Names"/>, <c>silent</c> the default (the behavior until then). It rings at each repeat until
    /// the timer is acknowledged or stopped, mid-reply too, for <c>/timer</c>'s countdowns and the model's alike, whatever
    /// <see cref="TimerTools"/> says; a stopwatch never rings. On the PC only (the Web UI shows the alert line and plays nothing).
    /// An unknown value reads as <c>silent</c>. Read at each alert. The Timers menu on <c>/tools</c> › Core. No variable.
    /// </summary>
    public string TimerTone { get; set; } = Timers.TimerTones.Default;

    /// <summary>
    /// How a timer's prompt (<c>/timer 20m pasta -- …</c>, 2026-11-29, the user's ask) is sent when it ends: <c>queue-bypass</c> (the default,
    /// the user's pick) leaves it for the idle line whatever <c>Queue mode</c> says; <c>queue-honor</c> sends it as a typed line, so
    /// <c>manual</c> holds it for <c>/queue send</c> and <c>Queue cancel mode</c> applies (<see cref="Timers.TimerCommandPriority"/>). Read when
    /// a prompt fires. The Timers menu on <c>/tools</c> › Core. No variable.
    /// </summary>
    public string TimerCommandPriority { get; set; } = Timers.TimerCommandPriority.Default;

    /// <summary>
    /// What a timer's prompt does when it ends during a run (a Ralph loop, a gap review, a code audit, a <c>/loop</c>; 2026-11-29, the user's
    /// pick): <c>loop-wait</c> (the default) holds it until the run ends; <c>loop-pause</c> delivers it at once, pausing the run as a typed line
    /// does and ending a <c>/loop</c> after its pass (<see cref="Timers.TimerLoopPriority"/>). Read when a prompt fires. The Timers menu on
    /// <c>/tools</c> › Core. No variable.
    /// </summary>
    public string TimerLoopPriority { get; set; } = Timers.TimerLoopPriority.Default;

    /// <summary>
    /// Whether a turn offers the clock tools (2026-10-18, the user's ask: the Clock tab on <c>/tools</c> › Core, after Shell): on (the default,
    /// as before) <c>get_current_time</c>, <c>shift_date</c> and <c>date_difference</c> stand on every turn and a conversation opens with the
    /// time; off the model has none, its prompt drops the clock sentence (the "use a tool when it helps" one stays), no conversation opens
    /// with the clock call, and bots and advisors have none either. Read at each turn. No variable.
    /// </summary>
    public bool ClockTools { get; set; } = true;

    /// <summary>
    /// Whether a turn offers the app's own manual, <c>neon_help</c> (2026-10-18, the user's ask: the Help tab on <c>/tools</c> › Core, after
    /// Ask): on (the default, as before) it stands on every turn; off the model has it not, its prompt drops the manual's sentence, bots and
    /// advisors have it not either, and <c>/help &lt;words&gt;</c> shows the manual's own answer. Read at each turn. No variable.
    /// </summary>
    public bool HelpTools { get; set; } = true;

    /// <summary>
    /// Whether deletes go to the Recycle bin (the Trash on a Mac; later on 2026-10-15, the user's ask: on by default, every delete was
    /// permanent until then): the model's <c>delete</c> (headless too) and the picture viewer's, the thumbnail browser's and the picture menu's
    /// deletes, and the Web UI's. Off, they delete directly. A drive with no bin (a network share, a removable drive) deletes directly either
    /// way, and says so; something too big for the bin is deleted for good, as Windows does. <c>unc_delete</c> and the app's own clean-ups
    /// are always direct. Read at each delete. No variable.
    /// </summary>
    public bool FileDeletesToRecycleBin { get; set; } = true;

    /// <summary>
    /// Whether a turn keeps file checkpoints (2026-10-28, the checkpoints plan, the user's pick: on by default): before a model tool changes,
    /// moves or deletes a file in the working folder or the images folder, a copy of what was there goes in the profile's checkpoint store, so
    /// <c>/undo</c> and <c>/rewind … files</c> can put it back. Every tool that changes files there counts (pictures and downloads too), not
    /// <c>File tools</c> alone; the shell, MCP tools, git, databases and shares don't. Off, no new checkpoints; ones kept can still be put back.
    /// Read at each turn. No variable.
    /// </summary>
    public bool FileCheckpoints { get; set; } = true;

    /// <summary>
    /// Days a file checkpoint is kept (2026-10-28, the user's call): at startup and after a profile switch, every checkpoint older is cleared,
    /// in every folder. <c>0</c> keeps them by age forever. <see cref="MinFileCheckpointKeepDays"/> to <see cref="MaxFileCheckpointKeepDays"/>.
    /// No variable.
    /// </summary>
    public int FileCheckpointKeepDays { get; set; } = DefaultFileCheckpointKeepDays;

    public const int DefaultFileCheckpointKeepDays = 90;

    public const int MinFileCheckpointKeepDays = 0;

    public const int MaxFileCheckpointKeepDays = 3650;

    /// <summary>
    /// The saved megabytes one working folder's file checkpoints may hold (2026-10-28, the user's pick): past it the oldest go first; the newest
    /// always stays. <see cref="MinFileCheckpointMaxMegabytes"/> to <see cref="MaxFileCheckpointMaxMegabytes"/>. Read per turn and at the sweep. No variable.
    /// </summary>
    public int FileCheckpointMaxMegabytes { get; set; } = DefaultFileCheckpointMaxMegabytes;

    public const int DefaultFileCheckpointMaxMegabytes = 2_048;

    public const int MinFileCheckpointMaxMegabytes = 100;

    public const int MaxFileCheckpointMaxMegabytes = 102_400;

    /// <summary>
    /// The largest file a checkpoint keeps, in megabytes (2026-10-28, the user's pick): a bigger one is still changed, but can't be put back.
    /// <see cref="MinFileCheckpointLargestFileMegabytes"/> to <see cref="MaxFileCheckpointLargestFileMegabytes"/>. Read per turn. No variable.
    /// </summary>
    public int FileCheckpointLargestFileMegabytes { get; set; } = DefaultFileCheckpointLargestFileMegabytes;

    public const int DefaultFileCheckpointLargestFileMegabytes = 64;

    public const int MinFileCheckpointLargestFileMegabytes = 1;

    public const int MaxFileCheckpointLargestFileMegabytes = 2_048;

    /// <summary>
    /// How <c>/webui browser</c> and a double-click on <c>/webui</c>'s link sign the default browser in (later on 2026-10-15, the user's ask and
    /// words): one of <see cref="Web.WebSignInMode.Names"/> — <c>one-time-link</c> (the default: a link good once, for a minute, so the browser's
    /// history keeps no token) or <c>url-with-token</c> (the usual sign-in link). The app's Browser window uses the usual link, or a one-time link
    /// under <see cref="BrowserPrivacy"/> <c>keep-history</c>. Read at each open; anything else reads as the default. No variable.
    /// </summary>
    public string WebBrowserSignInMode { get; set; } = Web.WebSignInMode.Default;
}

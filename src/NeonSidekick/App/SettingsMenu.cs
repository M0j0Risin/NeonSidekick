using System.Globalization;
using System.Text;
using NeonSidekick.Emojis;
using NeonSidekick.Files;
using NeonSidekick.Llm;
using NeonSidekick.Settings;
using NeonSidekick.Speech;
using NeonSidekick.UI;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// Every knob the settings menu edits, in menu order: on the flat list (no pane) the row order IS
/// the declaration order (<c>Enum.GetValues</c>); on the pane the rows sit under the six
/// <see cref="SettingsTab"/>s in <see cref="SettingsMenu.TabFields"/>'s order (every tab spelled out; the STT
/// tab followed this order until 2026-10-10) — and, since 2026-09-19, the Options, Ask, Files and Web
/// rows a member's summary names are <c>/tools</c>' tabs (<see cref="SettingsMenu.ToolsTabFields"/>),
/// edited through the same menu. The tests navigate by row, so moving a member changes
/// every <c>Down(n)</c> and row-number assertion in <c>SettingsMenuTests</c> / <c>ChatScreenTests</c>
/// and the rows quoted in the docs. The values are never persisted.
/// </summary>
public enum SettingsField
{
    /// <summary>Which profile is loaded: a picker over <see cref="Settings.Profiles.List"/>. Not a field of the data; the first row.</summary>
    Profile,

    /// <summary>
    /// What the model may do with long-term memory: a picker over <see cref="App.MemoryMode.Names"/> (2026-10-04, the user's ask;
    /// the toggle <c>Memory</c> until then). No reconnect (every turn reads it). Under the profile it belongs to.
    /// </summary>
    MemoryMode,
    LlmUrl,
    LlmModel,

    /// <summary>
    /// A manager row: the saved LLM servers (<see cref="Settings.AppSettingsData.LlmServers"/>, 2026-12-09, the twinkling-stream plan's Item #6, the
    /// user's ask), in place of the single <c>LLM API key</c> row, and in its place in the enum (the flat menu's rows follow the enum; no code
    /// persists a field's number). Local › Endpoints, its one row since 2026-12-18 (Self-hosted's first from 2026-12-11); Enter opens the list
    /// (<see cref="SettingsMenu.EditLlmServersAsync"/>). A reconnect row (a key changed for the server in use).
    /// </summary>
    LlmServers,

    /// <summary>A picker over <see cref="Llm.ReasoningLevel.Levels"/>.</summary>
    LlmReasoning,
    LlmRequestTimeoutSeconds,
    LlmTurnTimeoutSeconds,
    /// <summary>The speech-output switch; first of the TTS rows so the block reads top-down.</summary>
    TtsOutput,
    TtsHttpUrl,

    /// <summary>
    /// A picker over <see cref="Speech.VoicePresets"/> (2026-09-27, the user's ask): one pick writes <see cref="TtsVoice"/>,
    /// <see cref="TtsVoice2"/>, <see cref="TtsVoiceMix"/> and <see cref="TtsSpeed"/>. Nothing of its own is saved: the row shows
    /// the preset those four match, or <see cref="SettingsMenu.CustomPreset"/>.
    /// </summary>
    TtsVoicePreset,
    TtsVoice,

    /// <summary>The optional second voice of a Kokoro mix; the picker offers "(none)" first.</summary>
    TtsVoice2,

    /// <summary>The primary voice's share of the mix in percent.</summary>
    TtsVoiceMix,
    TtsSpeed,
    SttInput,
    SttWake,
    SttWakePhrase,
    SttInterrupt,
    /// <summary>The interrupt's echo guard in percent: how close the assistant's own just-played speech must be to the phrase to be ignored.</summary>
    SttInterruptEchoGuard,

    /// <summary>Milliseconds the phrase must persist in the interrupt recogniser's interim results before a hit counts.</summary>
    SttInterruptConfirmMs,

    /// <summary>A picker over <see cref="SettingsMenu.PushToTalkKeys"/>; never typed.</summary>
    SttPushToTalkKey,

    /// <summary>A picker over <see cref="ModelStore.WhisperModelNames"/>; never typed (the path form is the variable's alone).</summary>
    SttWhisperModel,

    /// <summary>The folder the file tools work under: a full path, or empty for the profile's own <c>files\</c> folder.</summary>
    WorkingDirectory,

    /// <summary>The model's context window in tokens for the <c>/usage</c> percentage; 0 = the server's own figure. Last of the LLM rows (enum order within the tab).</summary>
    LlmContextLength,

    /// <summary>A picker over <see cref="Llm.CompactType.Names"/>: what <c>/compact</c> does. On the Model tab (Common from 2026-10-10 until 2026-12-05) under <see cref="LlmAutoCompactPercent"/> (2026-10-01, the user's call); no reconnect (read at each compact).</summary>
    LlmCompactType,
    /// <summary>How many recent user turns a compact keeps verbatim (0 to <see cref="Llm.ConversationHistory.DefaultMaxTurns"/>). On the Model tab under <see cref="LlmCompactType"/>; no reconnect.</summary>
    LlmCompactKeepRecent,

    /// <summary>The share of the window at which the next message compacts first; 0 = off. On the Model tab under <see cref="LlmMaxTurns"/>, ahead of the compact rows (2026-10-01, the user's call: when, then how); no reconnect.</summary>
    LlmAutoCompactPercent,
    /// <summary>How many user turns the model sees (<see cref="Settings.AppSettingsData.LlmMaxTurns"/>): 0 = auto. On the Model tab under <see cref="LlmMidTurnUsage"/> (2026-10-01, the user's call; under <see cref="LlmAutoCompactPercent"/> from 2026-09-27); no reconnect (resolved before each message).</summary>
    LlmMaxTurns,
    /// <summary>A picker over <see cref="Llm.ToolCompactType.Names"/>: what the tool loop does at the <see cref="CompactAt"/> share mid-turn. The Model tab's context run's last row, under <see cref="LlmCompactShowSummary"/> (2026-10-01, the user's call; under <see cref="CompactAt"/> before); no reconnect (read at each turn).</summary>
    LlmToolCompactType,
    /// <summary>Whether a turn offers the model its tools at all (<see cref="Settings.AppSettingsData.LlmOfferTools"/>). The first row of the Model tab's tools-and-limits run, above <see cref="MaxToolIterations"/> (2026-10-01, the user's call; still above <see cref="LlmToolCompactType"/>, the user's order of 2026-09-15); no reconnect (read at each turn), but a change clears the conversation (<see cref="SettingsChanges.Conversation"/>).</summary>
    LlmOfferTools,

    /// <summary>Model round trips a message may spend on tools (<see cref="Settings.AppSettingsData.LlmMaxToolIterations"/>). On the Model tab under <see cref="LlmOfferTools"/>, above the two timeouts (2026-10-01, the user's call); no reconnect (read at each turn).</summary>
    LlmMaxToolIterations,
    /// <summary>A picker over <see cref="UI.ThumbnailSize.Names"/>: <c>off</c> or how big the transcript's thumbnails are (<see cref="Settings.AppSettingsData.TranscriptThumbnails"/>). On the Interface tab's Replies under <see cref="LlmShowThinking"/> since 2026-12-05 (the user's call: <c>Image thumbnail size</c> until then, under Thumbnails with the retired <c>Show image thumbnails</c> toggle); no reconnect (read at each turn).</summary>
    TranscriptThumbnails,

    /// <summary>Entries a <c>/tree</c> lists before it stops (<see cref="Settings.AppSettingsData.FileTreeMaxLength"/>). On the Files tab under <see cref="FileTools"/> (on General until 2026-09-15); no reconnect (read at each <c>/tree</c>).</summary>
    FileTreeMaxLength,

    /// <summary>Whether a <c>/tree</c> line carries the file's size (<see cref="Settings.AppSettingsData.FileTreeShowSizes"/>). The Files tab's row under Tree max length (on General until 2026-09-15; the last until the @-mention folder mode, 2026-09-17); no reconnect.</summary>
    FileTreeShowSizes,

    /// <summary>Whether the thinking spinner reads a random <see cref="ThinkingVerbs"/> entry (<see cref="Settings.AppSettingsData.LlmUseFunVerbs"/>). Labelled <c>LLM use fun verbs</c> since 2026-09-15 (the member and the JSON key keep their name so a saved profile still loads); the Model tab's last row (the Model tab's until 2026-10-10), alone as the cosmetic one (2026-10-01, the user's call); no reconnect (read at each spinner start).</summary>
    LlmUseFunVerbs,

    /// <summary>Whether a turn offers <c>web_search</c> / <c>web_fetch</c> (<see cref="Settings.AppSettingsData.WebTools"/>). The Web tab's first row; a toggle, no reconnect (read at each turn).</summary>
    WebTools,

    /// <summary>A picker over <see cref="Web.BrowserMode.Names"/>: how <c>web_fetch</c> gets a page (<see cref="Settings.AppSettingsData.WebBrowserMode"/>). On the Web tab under <see cref="WebTools"/>; no reconnect (read at each fetch).</summary>
    WebBrowserMode,

    /// <summary>The headless browser's executable, or empty for auto-detection (<see cref="Settings.AppSettingsData.WebBrowserPath"/>). On the Web tab; typed, no reconnect.</summary>
    WebBrowserPath,

    /// <summary>A picker over <see cref="Web.NetworkMode.Names"/>: where <c>web_fetch</c> may reach (<see cref="Settings.AppSettingsData.WebBrowserNetworkMode"/>; the on/off <c>Browser allow LAN</c> until 2026-09-18, this slot kept). On the Web tab; no reconnect (read at each connect).</summary>
    WebBrowserNetworkMode,

    /// <summary>A SearXNG instance's URL, read while <see cref="WebSearchMethod"/> is <c>searxng</c>, or empty (<see cref="Settings.AppSettingsData.WebSearxngUrl"/>). On the Web tab under <see cref="WebMetasearchSafeSearch"/>, its own SearXNG (external) section; typed, no reconnect (read at each search).</summary>
    WebSearxngUrl,

    /// <summary>How many hits a <c>web_search</c> without <c>max_results</c> returns (<see cref="Settings.AppSettingsData.WebSearchMaxResults"/>). On the Web tab under <see cref="WebSearchMethod"/>; typed, no reconnect.</summary>
    WebSearchMaxResults,

    /// <summary>Whether the voice pickers speak <see cref="SettingsMenu.VoicePreviewText"/> in the highlighted voice, and the mix and speed rows the blend at the value they just saved (<see cref="Settings.AppSettingsData.TtsVoicePreview"/>). On the TTS tab, last; a toggle on by default, no reconnect (read at the next pick or save).</summary>
    TtsVoicePreview,

    /// <summary>Whether a turn offers the file tools (seventeen with convert_to_pdf since the image tools, 2026-10-04; fifteen once those became their own group, 2026-10-10, with read_pdf, 2026-10-14, sixteen with pdf_edit later that day, seventeen with read_office, 2026-10-28, nineteen with convert_to_docx and convert_to_xlsx, 2026-10-29; <see cref="Settings.AppSettingsData.FileTools"/>). The Files tab's first row (2026-09-15); a toggle, no reconnect (read at each turn).</summary>
    FileTools,

    /// <summary>A picker over <see cref="Web.SearchMethod.Names"/>: which engine <c>web_search</c> asks (<see cref="Settings.AppSettingsData.WebSearchMethod"/>). On the Web tab above <see cref="WebSearchMaxResults"/>; no reconnect (read at each search).</summary>
    WebSearchMethod,

    /// <summary>Whether a turn offers the question tool <c>ask_user</c> (<see cref="Settings.AppSettingsData.AskUser"/>). The Ask tab's first row (2026-09-15); a toggle, no reconnect (read at each turn), the pane still a gate.</summary>
    AskUser,

    /// <summary>The most questions one <c>ask_user</c> call may put (<see cref="Settings.AppSettingsData.AskMaxQuestions"/>). On the Ask tab under <see cref="AskUser"/>; typed, no reconnect (read at each use).</summary>
    AskMaxQuestions,

    /// <summary>The most options one <c>ask_user</c> question may offer (<see cref="Settings.AppSettingsData.AskMaxChoices"/>). The Ask tab's last row; typed, no reconnect (read at each use).</summary>
    AskMaxChoices,

    /// <summary>A picker over <see cref="Speech.TtsSource.Names"/>: the server over HTTP or Kokoro in this process (<see cref="Settings.AppSettingsData.TtsSource"/>). On the TTS tab under <see cref="SpeechOutput"/> (2026-09-16); a reconnect (<see cref="SettingsMenu.IsTtsField"/>).</summary>
    TtsSource,

    /// <summary>A picker over <see cref="ModelStore.VoskModelNames"/>: the Vosk model the wake word and the interrupt listen with (<see cref="Settings.AppSettingsData.SttVoskModel"/>). The STT tab's row under the wake phrase, last of the Wake word run (2026-10-10, the user's ask; the tab's last row from 2026-09-16); never typed, no path form; a voice reconnect (<see cref="SettingsMenu.IsVoiceField"/>).</summary>
    SttVoskModel,

    /// <summary>A picker over <see cref="Files.MentionFolderMode.Names"/>: what applying a folder from the line's @-mention list does (<see cref="Settings.AppSettingsData.FileMentionFolderMode"/>). The Mentions tab, under <see cref="FileAtMention"/>, since 2026-12-28 (the File menu's until then); it decides in the command path lists too; no reconnect (read at each idle read).</summary>
    FileMentionFolderMode,

    /// <summary>A toggle: whether the model gets the skills and the two skill tools (<see cref="Settings.AppSettingsData.AgentSkills"/>); the project notes follow <see cref="ProjectFile"/> alone since 2026-11-30. The Options tab of <c>/skills</c>' first row (2026-09-16) until 2026-11-30, <c>/tools</c> › Core › Skills' since (the user's pick); no reconnect (read at each turn).</summary>
    AgentSkills,

    /// <summary>A toggle: whether <c>%USERPROFILE%\.agents\skills</c> is scanned too (<see cref="Settings.AppSettingsData.ExternalSkills"/>), read only while <see cref="AgentSkills"/> is on. The Options tab of <c>/skills</c>' second row (2026-09-16); no reconnect.</summary>
    ExternalSkills,

    /// <summary>A picker over <see cref="Skills.SkillCompactMode.Names"/>: whether a loaded skill survives a prune (<see cref="Settings.AppSettingsData.SkillCompactMode"/>). The Options tab of <c>/skills</c>' third row (2026-09-16); no reconnect.</summary>
    SkillCompactMode,

    /// <summary>A toggle: whether replies are shown as styled Markdown and asked for as such (<see cref="Settings.AppSettingsData.TranscriptMarkdown"/>). The Interface tab's first transcript row, above Paste preview lines (2026-10-01; under Image thumbnail size from 2026-09-16, once under @-mention folder mode; the last until Paste preview lines); no reconnect (read at each turn).</summary>
    TranscriptMarkdown,

    /// <summary>Lines of a collapsed paste the transcript shows under the sent line (<see cref="Settings.AppSettingsData.PastePreviewLines"/>); 0 = the label alone. The Interface tab's row under Interface › Show markdown (2026-10-01; its last row from 2026-09-16 until the two switches of 2026-09-18); no reconnect (read at each idle read).</summary>
    PastePreviewLines,

    /// <summary>A toggle: whether <c>#</c> and part of a name lists the loaded skills on the chat line (<see cref="Settings.AppSettingsData.SkillHashMention"/>). The Mentions tab since 2026-12-28 (<c>/skills</c> › Options' until then); no reconnect (read at each keystroke).</summary>
    SkillHashMention,

    /// <summary>A toggle: whether a turn of work is followed by a background reflection that writes or improves a skill (<see cref="Settings.AppSettingsData.ReflectionAutoLearn"/>). The Options tab of <c>/skills</c>' sixth row (2026-09-17); no reconnect (read at each turn's end).</summary>
    ReflectionAutoLearn,

    /// <summary>A picker: the reflection's reasoning level (<see cref="Settings.AppSettingsData.ReflectionReasoning"/>, <c>Skills.ReflectionReasoning</c>). The Options tab of <c>/skills</c>' seventh row (2026-09-17); no reconnect (read at each reflection).</summary>
    ReflectionReasoning,

    /// <summary>Typed: how many of the last turns the reflection reads, 1 to 5 (<see cref="Settings.AppSettingsData.ReflectionWindow"/>, <c>Skills.ReflectionWindow</c>). The Options tab of <c>/skills</c>' eighth row (2026-09-17); no reconnect (read at each reflection).</summary>
    ReflectionWindow,

    /// <summary>Typed: the model's own tool calls that make a task worth a reflection, 3 to 20 (<see cref="Settings.AppSettingsData.ReflectionMinToolCalls"/>, <c>Skills.ReflectionMinToolCalls</c>). The Options tab of <c>/skills</c>' ninth row (2026-09-17, its last until later that day); no reconnect (read at each reply's end).</summary>
    ReflectionMinToolCalls,

    /// <summary>Typed: the model requests one reflection may make before it is given up, 1 to 20 (<see cref="Settings.AppSettingsData.ReflectionMaxRequests"/>, <c>Skills.ReflectionMaxRequests</c>). The Options tab of <c>/skills</c>' tenth row (2026-09-17; the verbose switch under it until later still on 2026-09-19); no reconnect (read when a reflection starts).</summary>
    ReflectionMaxRequests,

    /// <summary>A toggle: whether the <c>/</c> completion list shows <c>/exit</c>, the inverse of <see cref="Settings.AppSettingsData.HideExitAutocomplete"/> ("Hide /exit autocomplete" until 2026-10-13, the settings verbiage pass: a row reads on for what it shows). The Interface tab's input-line run's last row, under Command typo intercept (2026-10-01; after Paste preview lines from 2026-09-18); no reconnect (read at each keystroke).</summary>
    HideExitAutocomplete,

    /// <summary>A toggle: whether a sent line that is a command's bare name offers the command first (<see cref="Settings.AppSettingsData.CommandTypoIntercept"/>). The Interface tab's row under Interface › Message history (2026-10-01; before Welcome splash from 2026-09-18); no reconnect (read at each Enter).</summary>
    CommandTypoIntercept,

    /// <summary>A picker: how the splash greets you under the banner at startup — <c>image</c> / <c>robot</c> / <c>off</c> (since 2026-10-20; <c>fullsize</c> / <c>tiled</c> / <c>disabled</c> before) (<see cref="Settings.AppSettingsData.WelcomeSplashMode"/>; a toggle until 2026-09-24). The Interface tab's row under Theme (2026-10-01; before Show working directory from 2026-09-18, the user's order); no reconnect (read at each show).</summary>
    WelcomeSplash,

    /// <summary>A toggle: whether the banner is drawn at all — startup, <c>/clear</c>, <c>/splash</c>, <c>/theme</c>, a profile switch (<see cref="Settings.AppSettingsData.ShowHeader"/>, on by default). The Interface tab's row under Welcome splash (2026-10-01, the user's ask); no reconnect (read at each banner draw). <c>/header</c> flips it too (later that day; Ctrl+Alt+H as well until 2026-10-18).</summary>
    ShowHeader,

    /// <summary>A toggle: whether the working directory sits at the right edge of the banner's title line (<see cref="Settings.AppSettingsData.ShowWorkingDirectory"/>). The Interface tab's row under Show header (2026-10-01; before Draft editor from 2026-09-19, its last row until then); no reconnect (read at each banner draw).</summary>
    ShowWorkingDirectory,

    /// <summary>A picker: how messages meet the queue — <c>automatic</c> / <c>manual</c> / <c>disabled</c> (<see cref="Settings.AppSettingsData.QueueMode"/>; the toggle <c>Queue messages</c> until 2026-10-09, the user's call). The Interface tab's input-line run's first row, after Memory (2026-10-01; after Working directory from 2026-09-18, the user's order); no reconnect (read at each Enter).</summary>
    QueueMode,

    /// <summary>A picker: what a cancelled reply does to the queue — <c>hold</c> / <c>drain</c> / <c>empty</c> (<see cref="Settings.AppSettingsData.QueueCancelMode"/>). The Interface tab's row after Queue mode (2026-09-18); no reconnect (read when a turn ends).</summary>
    QueueCancelMode,

    /// <summary>A toggle: whether every completed turn is written to the profile's <c>sessions.db</c> (<see cref="Settings.AppSettingsData.SessionLogging"/>). The Sessions tab's first row (2026-09-18); no reconnect (read at each turn's end).</summary>
    SessionLogging,

    /// <summary>Typed: days a session is kept after its last turn, 0 = forever (<see cref="Settings.AppSettingsData.SessionRetentionDays"/>). The Sessions tab's third row, under Sessions › Save thinking (2026-10-10, the Saving run; the second from 2026-09-18, the user's order; third that morning); no reconnect (read at startup and after a profile switch).</summary>
    SessionRetentionDays,

    /// <summary>A picker over <see cref="Sessions.SessionNamingMode.Names"/>: where a new session's title comes from (<see cref="Settings.AppSettingsData.SessionNamingMode"/>). The Sessions tab's fourth row, first of the Titles run (2026-10-10; the third from 2026-09-18; second that morning); no reconnect (read at the first turn's end).</summary>
    SessionNamingMode,

    /// <summary>A picker over <see cref="Sessions.SessionShowName.Names"/>: which session names the rule above the input row shows (<see cref="Settings.AppSettingsData.SessionShowName"/>). The Sessions tab's fifth row, under the naming mode (2026-09-18; fourth until 2026-10-10); no reconnect (read at each draw).</summary>
    SessionShowName,

    /// <summary>A toggle: every conversation starts private (<see cref="Settings.AppSettingsData.PrivateAtStart"/>). The Sessions tab's Private run, first (2026-11-25); read at each start and <c>/new</c>.</summary>
    PrivateAtStart,

    /// <summary>A picker over <see cref="Sessions.PrivatePictures.Names"/> (<see cref="Settings.AppSettingsData.PrivatePictures"/>, 2026-11-25); fixed when a conversation goes private.</summary>
    PrivatePictures,

    /// <summary>A picker over <see cref="Sessions.PrivateDeletes.Names"/> (<see cref="Settings.AppSettingsData.PrivateDeletes"/>, 2026-12-03); fixed when a conversation goes private.</summary>
    PrivateDeletes,


    /// <summary>A toggle: reflection and <c>save_memory</c> while private (<see cref="Settings.AppSettingsData.PrivateLearning"/>, 2026-11-25); read at each turn.</summary>
    PrivateLearning,

    /// <summary>A toggle: whether <c>session_manager</c> is offered to the model (<see cref="Settings.AppSettingsData.SessionTool"/>). <i>Session tools</i>, the first row of <c>/tools</c> › Core › Sessions since 2026-11-21 (the user's ask and name; <i>Session tool</i> on <c>/settings</c>' Sessions tab until then, its sixth row, first of the Search tool run, 2026-10-10; fifth from 2026-09-18, the user's order; last that morning, fourth until the show-name row); no reconnect (read at each turn).</summary>
    SessionTool,

    /// <summary>Typed: how many sessions a <c>session_manager</c> search or list without <c>max_results</c> returns, 1 to 20 (<see cref="Settings.AppSettingsData.SessionSearchMaxResults"/>). <c>/tools</c> › Core › Sessions' second row since 2026-11-21 (the user's ask; the Sessions tab's last row from 2026-09-18 until then, fourth that morning); no reconnect (read at each call).</summary>
    SessionSearchMaxResults,

    /// <summary>A toggle: whether <c>$</c> and part of a name lists the tools the next turn offers on the chat line (<see cref="Settings.AppSettingsData.ToolsDollarMention"/>). The Mentions tab since 2026-12-28 (<c>/tools</c> › Core › Options' until then); no reconnect (read at each keystroke).</summary>
    ToolsDollarMention,

    /// <summary>Typed: the minutes an automatic reflection waits after one wrote a skill, 0 (off) to 1440 (<see cref="Settings.AppSettingsData.ReflectionCooldownMinutes"/>, <c>Skills.ReflectionCooldown</c>). The Options tab of <c>/skills</c>' row after Reflection › Max requests (2026-09-19); no reconnect (read at each reply's end).</summary>
    ReflectionCooldownMinutes,

    /// <summary>A toggle: whether a reflection is handed the earlier sessions that match the turn and <c>session_manager</c> (<see cref="Settings.AppSettingsData.ReflectionIncludesSessions"/>). The Options tab of <c>/skills</c>' last row (2026-09-19); no reconnect (read when a reflection is decided).</summary>
    ReflectionIncludesSessions,

    /// <summary>A picker over <see cref="Skills.ReflectionCooldownMode.Names"/>: what the cooldown holds back (<see cref="Settings.AppSettingsData.ReflectionCooldownMode"/>). The Options tab of <c>/skills</c>' row after the cooldown minutes (2026-09-19); no reconnect (read at each reply's end).</summary>
    ReflectionCooldownMode,

    /// <summary>Typed: the command line <c>/draft</c> opens its file with, or empty for the shell's default (<see cref="Settings.AppSettingsData.DraftEditor"/>). The Interface tab's outside-apps run's first row, after Menus max height (2026-10-01; its last row from 2026-09-19); no reconnect (read at each <c>/draft</c>).</summary>
    DraftEditor,

    /// <summary>Typed: the most pictures one <c>view_image</c> call loads, 1 to 100 (<see cref="Settings.AppSettingsData.FileViewImageMaxPerCall"/>). The Files tab of <c>/tools</c>' last row (2026-09-19); no reconnect (read at each call).</summary>
    FileViewImageMaxPerCall,

    /// <summary>A toggle: the master switch over the MCP servers <c>mcp.json</c> names (<see cref="Settings.AppSettingsData.McpServers"/>). The Options tab of <c>/mcp</c>' first row (2026-09-20); a flip connects or disconnects them at once (<see cref="SettingsChanges.Mcp"/>), so it is refused mid-turn.</summary>
    McpServers,

    /// <summary>Typed: the seconds one MCP server gets to connect and list its tools, 5 to 300 (<see cref="Settings.AppSettingsData.McpConnectTimeoutSeconds"/>). The Options tab of <c>/mcp</c>' second row (2026-09-20); no reconnect (read at the next connect).</summary>
    McpConnectTimeoutSeconds,

    /// <summary>Whether a turn offers the thirteen git tools (<see cref="Settings.AppSettingsData.GitLibTools"/>). The GitLib tab of <c>/tools</c>' first row (2026-09-20; off by default since 2026-09-21; <c>Git native tools</c> from 2026-09-21, <c>GitLib tools</c> since 2026-09-30); a toggle, no reconnect (read at each turn).</summary>
    GitLibTools,

    /// <summary>Typed: the most patch lines one <c>gitlib_diff</c> shows, 20 to 5000 (<see cref="Settings.AppSettingsData.GitLibDiffMaxLines"/>). The GitLib tab's second row; no reconnect (read at each call).</summary>
    GitLibDiffMaxLines,

    /// <summary>Typed: how many commits a <c>gitlib_log</c> without <c>max_commits</c> lists, 1 to 200 (<see cref="Settings.AppSettingsData.GitLibLogMaxCommits"/>). The GitLib tab's third row; no reconnect (read at each call).</summary>
    GitLibLogMaxCommits,

    /// <summary>A picker over <see cref="Shell.CommandPolicy.Names"/>: what stands between <c>run_command</c> and the shell (<see cref="Settings.AppSettingsData.ShellCommandPolicy"/>) — <c>off</c> is the Shell group's switch. The Shell tab of <c>/tools</c>' first row (2026-09-21); no reconnect (read at each call).</summary>
    ShellCommandPolicy,

    /// <summary>A list: the prefixes allowed for good on the approval pane (<see cref="Settings.AppSettingsData.ShellCommandAllowed"/>); its top row adds one, Enter on one removes it, <c>c</c> clears all. The Shell tab's second row (2026-09-21); no reconnect.</summary>
    ShellCommandAllowed,

    /// <summary>A picker over <see cref="Shell.ShellKinds.Names"/>: the shell a <c>run_command</c> without <c>shell</c> runs in (<see cref="Settings.AppSettingsData.ShellDefault"/>). The Shell tab's third row (2026-09-21); no reconnect (read at each call).</summary>
    ShellDefault,

    /// <summary>Typed: the seconds a foreground <c>run_command</c> without <c>timeout</c> waits, 1 to 3600 (<see cref="Settings.AppSettingsData.ShellTimeoutSeconds"/>). The Shell tab's fourth row (2026-09-21); no reconnect (read at each call).</summary>
    ShellTimeoutSeconds,

    /// <summary>Typed: the most seconds a foreground <c>run_command</c> may wait, 10 to 3600 (<see cref="Settings.AppSettingsData.ShellForegroundCapSeconds"/>). The Shell tab's fifth row (2026-09-21); no reconnect (read at each call).</summary>
    ShellForegroundCapSeconds,

    /// <summary>Typed: the most chars of output one result carries, 2000 to 500000 (<see cref="Settings.AppSettingsData.ShellOutputMaxChars"/>). The Shell tab's sixth row (2026-09-21); no reconnect (read at each call).</summary>
    ShellOutputMaxChars,

    /// <summary>A checkbox list over <see cref="Shell.CodeLanguages.Names"/>: the languages <c>execute_code</c> may run, at least one (<see cref="Settings.AppSettingsData.ShellCodeLanguages"/>). The Shell tab's seventh row (2026-09-21); no reconnect (read at each turn).</summary>
    ShellCodeLanguages,

    /// <summary>Typed: the seconds an <c>execute_code</c> script without <c>timeout</c> may run, 1 to 3600 (<see cref="Settings.AppSettingsData.ShellCodeTimeoutSeconds"/>). The Shell tab's eighth row (2026-09-21); no reconnect (read at each call).</summary>
    ShellCodeTimeoutSeconds,

    /// <summary>A toggle: whether a compact's summary, or its pruned results, follow the compact notice in the transcript (<see cref="Settings.AppSettingsData.LlmCompactShowSummary"/>). The Model tab, right under <see cref="LlmCompactKeepRecent"/> (2026-09-21; above <see cref="LlmToolCompactType"/> since 2026-10-01); no reconnect (read at each compact).</summary>
    LlmCompactShowSummary,

    /// <summary>Typed: the <c>user.email</c> <c>/gituser</c> writes into the working directory's repository (<see cref="Settings.AppSettingsData.GitLibEmail"/>); empty = not set. The GitLib tab's fourth row (2026-09-21); no reconnect (read at each <c>/gituser</c>).</summary>
    GitLibEmail,

    /// <summary>Typed: the <c>user.name</c> <c>/gituser</c> writes beside the email (<see cref="Settings.AppSettingsData.GitLibName"/>); empty = not set. The GitLib tab's last row (2026-09-21); no reconnect.</summary>
    GitLibName,

    /// <summary>A picker over <see cref="Files.FileBrowserMode.Names"/>: what the <c>/cwd browse</c> tree and <c>/tree</c> (2026-09-23) list (<see cref="Settings.AppSettingsData.FileBrowserMode"/>). The Files tab's row under the @-mention folder mode (2026-09-21); no reconnect (read when the pane opens).</summary>
    FileBrowserMode,

    /// <summary>What the toolbar under the hint row shows (<see cref="Settings.AppSettingsData.ToolbarItems"/>): a toggle until 2026-09-29, a checklist since (the user's ask). The Layout tab's third row under Bars, after Status bar (the Chat tab's after Show working directory from 2026-09-21 until 2026-11-21); no reconnect (read at each pane draw).</summary>
    ToolbarItems,

    /// <summary>A toggle: whether a command line, a script or text to a background process may name a path outside the working directory (<see cref="Settings.AppSettingsData.ShellPolice"/>). The Shell tab's third row (2026-09-22), under the list it guards beside; no reconnect (read at each call and each turn). Last in the enum, as every newcomer: the flat no-pane list's row numbers are pinned.</summary>
    ShellPolice,

    /// <summary>Typed: how many lines of a tool run stay while it runs before it folds under its summary, 0 (off) to 100 (<see cref="Settings.AppSettingsData.ToolCollapseCount"/>). The Interface tab, first under Folding, since 2026-12-28 (<c>/tools</c> › Core › Options' until then); no reconnect (read when a run opens). Last in the enum, as every newcomer.</summary>
    ToolCollapseCount,

    /// <summary>Typed: how many lines a top-level code block of a styled reply may have before it folds to its label line, 0 (off) to 100 (<see cref="Settings.AppSettingsData.CodeCollapseCount"/>). The Interface tab, under <see cref="ToolCollapseCount"/>, since 2026-12-28 (<c>/tools</c> › Core › Options' until then); no reconnect (read when a reply opens). Last in the enum, as every newcomer.</summary>
    CodeCollapseCount,

    /// <summary>A toggle: whether a turn offers the eight vault tools (<see cref="Settings.AppSettingsData.ObsidianTools"/>). The Obsidian tab of <c>/tools</c>' first row (2026-09-22); no reconnect (read at each turn). Last in the enum, as every newcomer.</summary>
    ObsidianTools,

    /// <summary>The Obsidian vault's folder (<see cref="Settings.AppSettingsData.ObsidianVault"/>): the <c>/cwd browse</c> folder picker, or a typed full path; it must hold <c>.obsidian</c>, and empty clears it. The Obsidian tab's second row (2026-09-22); no reconnect (read at each call). Last in the enum, as every newcomer.</summary>
    ObsidianVault,

    /// <summary>A toggle: whether a turn offers <c>vault_delete</c> (<see cref="Settings.AppSettingsData.ObsidianAllowDelete"/>), on by default since 2026-09-23 (off before). The Obsidian tab's third row (2026-09-22); no reconnect (read at each turn and call). Last in the enum, as every newcomer.</summary>
    ObsidianAllowDelete,

    /// <summary>A toggle: whether a turn offers the eight SQL tools (<see cref="Settings.AppSettingsData.SqlTools"/>). The SQL tab of <c>/tools</c>' first row (2026-09-23); no reconnect (read at each turn). Last in the enum, as every newcomer.</summary>
    SqlTools,

    /// <summary>A picker: what the SQL tools may do — <c>read-only</c> / <c>read-write</c> (<see cref="Settings.AppSettingsData.SqlMode"/>). The SQL tab's second row (2026-10-05).</summary>
    SqlMode,

    /// <summary>A checklist: the kinds of statement <c>sql_execute</c> may run under read-write (<see cref="Settings.AppSettingsData.SqlStatementsAllowed"/>). The SQL tab's third row (2026-10-05).</summary>
    SqlStatementsAllowed,


    /// <summary>Typed: how many rows a <c>sql_query</c> without <c>max_rows</c> returns, 1 to 100,000 (1000 until 2026-10-01) (<see cref="Settings.AppSettingsData.SqlQueryMaxRows"/>). The SQL tab's third row (2026-09-23); no reconnect.</summary>
    SqlQueryMaxRows,

    /// <summary>Typed: seconds a SQL tool's batch may run, 1 to 600 (<see cref="Settings.AppSettingsData.SqlQueryTimeoutSeconds"/>). The SQL tab's fourth row (2026-09-23); no reconnect.</summary>
    SqlQueryTimeoutSeconds,



    /// <summary>A toggle: whether <c>%</c> and part of a name lists the SQL connections on the chat line (<see cref="Settings.AppSettingsData.SqlPercentMention"/>). The Mentions tab since 2026-12-28 (the SQL menu's until then); no reconnect (read at each keystroke). Last in the enum, as every newcomer.</summary>
    SqlPercentMention,

    /// <summary>A checklist: which connections of <c>sql.json</c> this profile offers (<see cref="Settings.AppSettingsData.SqlConnectionsOffered"/>). The SQL tab's second row (later on 2026-09-23); no reconnect (read at each call). Last in the enum, as every newcomer.</summary>
    SqlConnectionsOffered,


    /// <summary>A pick among <see cref="UI.ThemeName.Names"/>: the look (<see cref="Settings.AppSettingsData.Theme"/>, 2026-09-23). The Interface tab's screen run's first row, after Copy user prompt (2026-10-01; its last row before); a change puts the theme in force at once (the pane re-colours) and raises <see cref="SettingsChanges.Theme"/>, so the screen is drawn again in it when the pane closes, the conversation kept (2026-11-16; it started over as <c>/splash</c> does until then). No reconnect. Last in the enum, as every newcomer.</summary>
    Theme,

    /// <summary>A toggle: whether a turn offers the image tools (<see cref="Settings.AppSettingsData.ComfyTools"/>). The ComfyUI tab of <c>/tools</c>' first row (2026-09-24); no reconnect (read at each turn). Last in the enum, as every newcomer.</summary>
    ComfyTools,

    /// <summary>The ComfyUI server's URL, or empty (<see cref="Settings.AppSettingsData.ComfyUrl"/>). The ComfyUI tab's second row (2026-09-24); typed, no reconnect (read at each call).</summary>
    ComfyUrl,

    /// <summary>Typed: seconds one generation may take, 10 to 3600 (<see cref="Settings.AppSettingsData.ComfyTimeoutSeconds"/>). The ComfyUI tab's third row (2026-09-24); no reconnect.</summary>
    ComfyTimeoutSeconds,


    /// <summary>A checklist: which installed ComfyUI workflows the model is offered (<see cref="Settings.AppSettingsData.ComfyWorkflowsOffered"/>). The ComfyUI tab's third row (later on 2026-09-24); no reconnect (read at each call). Last in the enum, as every newcomer.</summary>
    ComfyWorkflowsOffered,

    /// <summary>
    /// An action row, no setting behind it (2026-11-25, the workflow manager; <c>ComfyAddWorkflow</c>'s place in the enum, the wizard having moved
    /// into the <c>ComfyUI › Workflows</c> list): Enter asks the server for its version with the saved URL, the answer or the error on the status line.
    /// The ComfyUI tab, under the URL, as Home Assistant's test row.
    /// </summary>
    ComfyTest,

    /// <summary>Typed (the <c>Image viewer</c> row, <c>Image editor</c> until later still on 2026-09-24): where a double-clicked picture opens: empty for the built-in viewer (later on 2026-09-27; the app Windows registers before), <c>system</c> for that app, else a command line (<see cref="Settings.AppSettingsData.ImageEditor"/>). The Interface tab, under <see cref="DraftEditor"/> (later on 2026-09-24); no reconnect (read at each double-click). Last in the enum, as every newcomer.</summary>
    ImageEditor,

    /// <summary>Typed: the most pictures one <c>generate_image</c> call or <c>/comfy imagine --count</c> makes, 1 to 16 (<see cref="Settings.AppSettingsData.ComfyMaxPicturesPerCall"/>). The ComfyUI tab, under the timeout (later on 2026-09-24); no reconnect. Last in the enum, as every newcomer.</summary>
    ComfyMaxPicturesPerCall,

    /// <summary>A toggle: whether the model appends reinforcing tags to a workflow's negative (<see cref="Settings.AppSettingsData.ComfyReinforceNegatives"/>). The ComfyUI tab, under the pictures cap (later still on 2026-09-24); no reconnect. Last in the enum, as every newcomer.</summary>
    ComfyReinforceNegatives,

    /// <summary>A toggle: whether the prompt and negative sent to ComfyUI show under a picture's line (<see cref="Settings.AppSettingsData.ComfyShowPrompts"/>). The ComfyUI tab, under reinforce negatives (later still on 2026-09-24); no reconnect.</summary>
    ComfyShowPrompts,

    /// <summary>A toggle: whether <c>^</c> and part of a name lists the offered ComfyUI workflows on the chat line (<see cref="Settings.AppSettingsData.ComfyCaretMention"/>). The Mentions tab since 2026-12-28 (the ComfyUI menu's until then); no reconnect (read at each keystroke).</summary>
    ComfyCaretMention,

    /// <summary>A toggle: whether the session's ComfyUI pictures stand in a strip over the input line (<see cref="Settings.AppSettingsData.ComfyPictureStrip"/>). The ComfyUI tab, under show prompts (later still on 2026-09-24); no reconnect (read at each draw).</summary>
    ComfyPictureStrip,

    /// <summary>A toggle: whether a turn's start pauses a running reflection, which runs again after the reply (<see cref="Settings.AppSettingsData.ReflectionYieldsToTurns"/>). The Reflection tab of <c>/skills</c>' last row (2026-09-24); no reconnect (read at each turn's start). Last in the enum, as every newcomer.</summary>
    ReflectionYieldsToTurns,

    /// <summary>A picker: who draws a <c>/botchat</c> picture — <c>automatic</c> / <c>autonomous</c> (<see cref="Settings.AppSettingsData.BotChatImageMode"/>). The Botchat tab, under the switch (2026-09-25); no reconnect.</summary>
    BotChatImageMode,

    /// <summary>A toggle: whether the next bot answers while the app's <c>/botchat</c> picture renders (<see cref="Settings.AppSettingsData.BotChatImageAsync"/>). The Botchat tab's last row (2026-09-25); no reconnect.</summary>
    BotChatImageAsync,

    /// <summary>A picker: whose LLM the <c>/botchat</c> bots talk through — <c>single</c> / <c>multi</c> (<see cref="Settings.AppSettingsData.BotChatLlmMode"/>). The Botchat tab's first row (later on 2026-09-25); no reconnect (read at a chat's start).</summary>
    BotChatLlmMode,

    /// <summary>A picker: what the busy row's token tally shows while a turn runs — <c>estimate</c> / <c>last-known</c> (<see cref="Settings.AppSettingsData.LlmMidTurnUsage"/>). On the Model tab under <see cref="LlmContextLength"/> (2026-09-25); no reconnect (read on every draw).</summary>
    LlmMidTurnUsage,

    /// <summary>A toggle: whether the input line's Up/Down history is stored in <c>sessions.db</c> and recalled after a restart (<see cref="Settings.AppSettingsData.KeepMessageHistory"/>). The Interface tab's row under Queue cancel mode (2026-10-01; under Command typo intercept from 2026-09-25, the user's ask); no reconnect (read at each remembered line and each load).</summary>
    KeepMessageHistory,

    /// <summary>Typed: the seconds <c>/botchat</c> rests after a reply when no voice plays, 0 (off) to 30 (<see cref="Settings.AppSettingsData.BotChatNonTtsDelaySeconds"/>). The Botchat tab's last row (2026-09-26, the user's ask); no reconnect (read per reply). Last in the enum, as every newcomer.</summary>
    BotChatNonTtsDelaySeconds,

    /// <summary>A toggle: whether <c>run_command</c> steps aside for a native tool (<see cref="Settings.AppSettingsData.ShellPreferNative"/>). The Shell tab's row under Shell police (2026-09-26, the user's ask); no reconnect (read at each call and each turn). Last in the enum, as every newcomer.</summary>
    ShellPreferNative,

    /// <summary>A toggle: whether the model's thinking streams into the transcript and folds when the answer starts (<see cref="Settings.AppSettingsData.LlmShowThinking"/>). The Model tab's row under <see cref="LlmReasoning"/> (2026-10-01, the user's call: the thinking rows together; the last row from 2026-09-26, the user's ask); no reconnect (read at each turn). Last in the enum, as every newcomer.</summary>
    LlmShowThinking,

    /// <summary>Typed: the Claude Code CLI <c>/claude</c> starts (<see cref="Settings.AppSettingsData.ClaudeCodeExecutable"/>); empty = looked up. <c>/settings</c>' Anthropic tab's first row, alone under its Claude Code heading, as both the server and <c>/claude</c> read it (later on 2026-10-10, the user's ask; the second, under the Claude Code server's, from earlier that day, when <c>/tools</c>' ClaudeCode tab went; its first row from 2026-09-27, on <c>/settings</c> that morning); read at each <c>/claude</c> and by the Claude Code server.</summary>
    ClaudeCodeExecutable,

    /// <summary>A picker over <see cref="Claude.ClaudePermission.Names"/>: what the Claude Code child may do on its own (<see cref="Settings.AppSettingsData.ClaudeCodePermissions"/>). The first of the Anthropic tab's <c>/claude</c> command run, under the Claude Code server's switch (later on 2026-10-10; under the executable earlier that day;<c>/tools</c>' ClaudeCode tab's second row from 2026-09-27).</summary>
    ClaudeCodePermissions,

    /// <summary>Typed: the <c>--model</c> of a <c>/claude</c> run (<see cref="Settings.AppSettingsData.ClaudeCodeModel"/>); empty = the CLI's own. Under the permissions on the Anthropic tab (2026-10-10; <c>/tools</c>' ClaudeCode tab's third row from 2026-09-27).</summary>
    ClaudeCodeModel,

    /// <summary>A picker over <see cref="Claude.ClaudeEffort.Names"/>: the <c>--effort</c> of a <c>/claude</c> run (<see cref="Settings.AppSettingsData.ClaudeCodeEffort"/>). Under the model on the Anthropic tab, the last of <c>/claude</c>'s four (2026-10-10; <c>/tools</c>' ClaudeCode tab's fourth row from 2026-09-27).</summary>
    ClaudeCodeEffort,

    /// <summary>A toggle: whether the Anthropic API is offered as a server (<see cref="Settings.AppSettingsData.AnthropicApi"/>). <c>/settings</c>' Anthropic tab's first API row, under <c>/claude</c>'s (2026-10-10; its first row from 2026-10-03; on <c>/tools</c>' ClaudeCode tab under the advisor's from 2026-09-29, the first row of <c>/settings</c>' Claude (API) tab from 2026-09-27); a reconnect.</summary>
    AnthropicApi,

    /// <summary>Typed: the Anthropic API key, saved DPAPI-encrypted and shown masked (<see cref="Settings.AppSettingsData.AnthropicApiKey"/>); empty clears it. Under the switch (2026-09-27); a reconnect.</summary>
    AnthropicApiKey,

    /// <summary>Typed: the <c>max_tokens</c> of every Anthropic API request (<see cref="Settings.AppSettingsData.AnthropicApiMaxTokens"/>). Under the key (2026-09-27); a reconnect.</summary>
    AnthropicApiMaxTokens,

    /// <summary>A toggle: whether Anthropic API requests carry prompt-cache breakpoints (<see cref="Settings.AppSettingsData.AnthropicApiPromptCaching"/>). Under the output cap on <c>/settings</c>' Anthropic tab (2026-10-03; <c>/tools</c>' ClaudeCode tab from 2026-09-29, the Claude (API) tab's from 2026-09-27); a reconnect.</summary>
    AnthropicApiPromptCaching,

    /// <summary>A toggle: whether the <c>/botchat</c> bots are shown the chat's pictures (<see cref="Settings.AppSettingsData.BotChatVision"/>). The Botchat tab's last row (2026-09-27, the user's ask); no reconnect (read per reply). Last in the enum, as every newcomer.</summary>
    BotChatVision,

    /// <summary>A toggle (the <c>Themed external windows</c> row): whether the app's own windows — the built-in picture viewer, the camera's live window and the log window — wear the theme or stay black (<see cref="Settings.AppSettingsData.ThemedExternalWindows"/>). The Interface tab, under <see cref="ThemedBackground"/> since 2026-10-03 (the user's ask, name and place; <c>ThemedViewer</c>, <c>Themed image viewer</c>, the tab's last row under <see cref="ImageEditor"/> from later on 2026-09-27); no reconnect (read when a window opens or is focused). Last in the enum, as every newcomer.</summary>
    ThemedExternalWindows,

    /// <summary>A toggle: whether a reflection may write a skill's supporting files with <c>skill_editor</c>'s <c>write_file</c> / <c>edit_file</c> (<see cref="Settings.AppSettingsData.ReflectionEditsSupportingFiles"/>). The Reflection tab of <c>/skills</c>' last row (2026-09-27, the user's ask and name); no reconnect (read when a reflection is decided). Last in the enum, as every newcomer.</summary>
    ReflectionEditsSupportingFiles,

    /// <summary>A picker: which pictures a <c>/botchat</c> rework may start from — <c>latest</c> / <c>chat-history</c> (<see cref="Settings.AppSettingsData.BotChatImg2ImgMode"/>). The Botchat tab, under the img2img row (2026-09-27, the user's ask); no reconnect (read per reply). Last in the enum, as every newcomer.</summary>
    BotChatImg2ImgMode,

    /// <summary>A checklist: the skills the <c>/botchat</c> bots may load (<see cref="Settings.AppSettingsData.BotChatLimitedSkills"/>). The Botchat tab, under the limited tools (2026-10-04, the user's ask; <c>BotChatPreloadedSkills</c> from 2026-09-27, whose <c>BotChatSkillMode</c> picker went the same day; its <c>Botchat skills enabled</c> switch above it retired 2026-10-27); no reconnect (read per reply).</summary>
    BotChatLimitedSkills,

    /// <summary>A toggle: whether every turn's thinking goes back to a local server and the chat template is asked to keep it (<see cref="Settings.AppSettingsData.LlmPreserveThinking"/>). The Http tab's thinking run, first (2026-10-10, the user's call: only an OpenAI-compatible server reads it; the Model tab, under Show thinking, from 2026-09-28, the user's question); no reconnect (read at each turn). Last in the enum, as every newcomer.</summary>
    LlmPreserveThinking,

    /// <summary>A toggle: whether a reply's thinking is saved with the session (<see cref="Settings.AppSettingsData.SessionSaveThinking"/>). The Sessions tab's second row, under Session logging in the Saving run (2026-10-10, the user's ask; the last row from 2026-09-28, the user's ask); no reconnect (read at each save). Last in the enum, as every newcomer.</summary>
    SessionSaveThinking,

    /// <summary>A door: the models with sampling overrides (<see cref="Settings.AppSettingsData.LlmSampling"/>); Enter opens the <c>/sampling</c> pane (<see cref="SettingsMenu.SamplingPane"/>). The Http tab's sampling run, first (2026-10-10, the user's call: no sampling goes to the Anthropic API, the OpenAI API or the Claude Code server; the Model tab's row under <see cref="LlmReasoningEstimate"/> from 2026-10-01, the last row from 2026-09-28, the user's ask); no reconnect (read at each turn). Last in the enum, as every newcomer.</summary>
    LlmSampling,

    /// <summary>A toggle: whether a turn offers the Home Assistant tools (<see cref="Settings.AppSettingsData.HomeAssistantTools"/>). The Home Assistant tab of <c>/tools</c>' first row (2026-09-28); no reconnect (read at each turn). Last in the enum, as every newcomer.</summary>
    HomeAssistantTools,

    /// <summary>Typed: the Home Assistant server's URL, or empty (<see cref="Settings.AppSettingsData.HomeAssistantUrl"/>). The Home Assistant tab's second row (2026-09-28); no reconnect (read at each call).</summary>
    HomeAssistantUrl,

    /// <summary>Typed, masked: the long-lived access token, saved DPAPI-encrypted (<see cref="Settings.AppSettingsData.HomeAssistantToken"/>); empty clears it. The Home Assistant tab's third row (2026-09-28); no reconnect.</summary>
    HomeAssistantToken,

    /// <summary>An action row, no setting behind it: Enter asks the server for its version with the URL and token as saved, the answer as the status line (2026-09-28). The Home Assistant tab's fourth row.</summary>
    HomeAssistantTest,

    /// <summary>A picker over <see cref="HomeAssistant.HaPolicy.Names"/>: what the model may switch (<see cref="Settings.AppSettingsData.HomeAssistantActionPolicy"/>). The Home Assistant tab (2026-09-28); no reconnect.</summary>
    HomeAssistantActionPolicy,

    /// <summary>Typed: the conversation agent <c>ha_assist</c> and <c>/ha say</c> talk to, empty for Home Assistant's default (<see cref="Settings.AppSettingsData.HomeAssistantAssistAgent"/>). The Home Assistant tab (2026-09-28); no reconnect.</summary>
    HomeAssistantAssistAgent,

    /// <summary>Typed: seconds one Home Assistant request may take, 2 to 60 (<see cref="Settings.AppSettingsData.HomeAssistantTimeoutSeconds"/>). The Home Assistant tab's last row (2026-09-28); no reconnect.</summary>
    HomeAssistantTimeoutSeconds,

    /// <summary>A toggle: whether a turn offers <c>print_file</c> and <c>list_printers</c> (<see cref="Settings.AppSettingsData.PrintTools"/>). The Print tab of <c>/tools</c>' first row (2026-09-28, the user's ask); no reconnect (read at each turn). Last in the enum, as every newcomer.</summary>
    PrintTools,

    /// <summary>A picker over <see cref="Printing.PrintPolicy.Names"/>: what the model may print (<see cref="Settings.AppSettingsData.PrintActionPolicy"/>). The Print tab (2026-09-28); no reconnect.</summary>
    PrintActionPolicy,

    /// <summary>A picker over the installed printers and the Windows default (<see cref="Settings.AppSettingsData.PrintDefaultPrinter"/>). The Print tab (2026-09-28); no reconnect (read at each print).</summary>
    PrintDefaultPrinter,

    /// <summary>Typed: the body size in points a listing or markdown prints at, 6 to 24 (<see cref="Settings.AppSettingsData.PrintFontSize"/>). The Print tab's last row (2026-09-28); no reconnect.</summary>
    PrintFontSize,

    /// <summary>
    /// A door: the embedded model's catalog (2026-09-29) — each model installed, part-way or not, Enter for use / install /
    /// remove (<see cref="SettingsMenu.PickEmbeddedModelAsync"/>). No stored value; the Embedded model tab's first row. A use
    /// or an install closes the pane and hands the model to the screen (<see cref="SettingsMenu.TakePendingEmbeddedModel"/>).
    /// </summary>
    EmbeddedModels,

    /// <summary>A picker: which llama.cpp build runs the embedded model (<see cref="Settings.AppSettingsData.EmbeddedBackend"/>, 2026-09-29); a reconnect.</summary>
    EmbeddedBackend,

    /// <summary>Typed: the embedded server's context window, 0 (fit, the default since later on 2026-09-29) or 512 to 262144 tokens (<see cref="Settings.AppSettingsData.EmbeddedContextSize"/>, 2026-09-29); a reconnect.</summary>
    EmbeddedContextSize,

    /// <summary>Typed: the model layers the embedded server puts on the GPU — auto or a count (all until 2026-12-04, now Embedded VRAM only's; <see cref="Settings.AppSettingsData.EmbeddedGpuLayers"/>, 2026-09-29); a reconnect.</summary>
    EmbeddedGpuLayers,

    /// <summary>A toggle: whether the embedded server loads the vision projector (<see cref="Settings.AppSettingsData.EmbeddedVision"/>, 2026-09-29); a reconnect.</summary>
    EmbeddedVision,

    /// <summary>
    /// A picker: how a reasoning count the server did not report is estimated — <c>off</c>, <c>chars</c>, <c>tokenize</c>
    /// (<see cref="Settings.AppSettingsData.LlmReasoningEstimate"/>, 2026-09-29). The Common tab, under <c>Preserve
    /// thinking</c> (Self-hosted until 2026-12-18, the Model tab until 2026-10-10); no reconnect (read at each request).
    /// </summary>
    LlmReasoningEstimate,

    /// <summary>
    /// A toggle: whether the embedded model is offered at all (<see cref="Settings.AppSettingsData.EmbeddedLlmServer"/>,
    /// 2026-09-29, the user's ask); a reconnect, which stops a running embedded server when it goes off. The Embedded tab's first row.
    /// </summary>
    EmbeddedLlmServer,

    /// <summary>
    /// A toggle: whether the embedded server drafts ahead with its drafter (<see cref="Settings.AppSettingsData.EmbeddedDrafter"/>,
    /// 2026-09-29; <c>Embedded MTP</c> until later that day, the user's name); a reconnect. The Embedded tab's last row.
    /// </summary>
    EmbeddedDrafter,

    /// <summary>
    /// A checklist: the performance bar's meters (<see cref="Settings.AppSettingsData.PerformanceBarItems"/>, 2026-09-30, the
    /// user's ask; a picker of <c>off</c> or a look from 2026-09-29); the look
    /// (<see cref="Settings.AppSettingsData.PerformanceBarLook"/>) shown in its value, set by <c>/perfbar</c> (on the page's title row until 2026-10-12). The Layout tab's row after Tool bar (the Chat tab's until 2026-11-21); no reconnect (the
    /// pane reads it at every tick).
    /// </summary>
    ShowPerformanceBar,

    /// <summary>
    /// The home bar's items (<see cref="Settings.AppSettingsData.HomeBarItems"/>, 2026-10-12, the user's ask): a picker of Home
    /// Assistant's rooms and devices, with the bar's order changed on its first tab (<see cref="EditHomeBarAsync"/>). The Layout
    /// tab's row after Performance bar (the Chat tab's until 2026-11-21); no reconnect (the pane reads it at every tick).
    /// </summary>
    ShowHomeBar,

    /// <summary>
    /// The order of the rows under the pane's lower rule (<see cref="Settings.AppSettingsData.BarOrder"/>, 2026-10-12, the user's
    /// ask): the hint bar, the toolbar, the performance bar and the home bar moved with the move keys (<see cref="EditBarOrderAsync"/>).
    /// <c>Toolbar order</c>, the user's name, and so on the pane too since 2026-11-21 (<c>Order</c> under Tool bars until then). The Layout
    /// tab's one row under Order, after Home bar (the Chat tab's until 2026-11-21); no reconnect (the pane reads it at every tick).
    /// </summary>
    BarOrder,

    /// <summary>
    /// The Status bar's sections and their order (<see cref="Settings.AppSettingsData.StatusBarItems"/>, <see cref="Settings.AppSettingsData.StatusBarOrder"/>;
    /// 2026-10-12, the user's ask; <c>Hint bar</c> until 2026-10-14): a checklist with the move keys (<see cref="EditStatusBarAsync"/>).
    /// The second row under Bars, after Hints bar (under Chat's Tool bars until 2026-11-21); no reconnect (read at each pane draw).
    /// </summary>
    StatusBarItems,

    /// <summary>
    /// Picked: <c>auto</c>, <c>always</c> or <c>off</c> (<see cref="Settings.AppSettingsData.HintsBar"/>, 2026-10-14, the user's ask:
    /// the keys' hints on a bar of their own; <see cref="UI.HintsBarMode"/>). The Layout tab's first row under Bars (under Chat's Tool bars
    /// until 2026-11-21), as the bar is first by default; no reconnect (the pane reads it at every tick).
    /// </summary>
    HintsBar,

    /// <summary>
    /// Typed: fit (the default since 2026-12-11), off or 10 to 99 % (50 until 2026-12-11) of the biggest GPU's dedicated memory for the embedded server
    /// (<see cref="Settings.AppSettingsData.EmbeddedVramBudget"/>, later on 2026-09-29, the user's ask); a reconnect. The
    /// Embedded tab's row after Embedded GPU layers.
    /// </summary>
    EmbeddedVramBudget,

    /// <summary>
    /// A picker: <c>single</c> / <c>parallel</c>, how the embedded models' files come down from Hugging Face
    /// (<see cref="Settings.AppSettingsData.EmbeddedHfDownloadType"/>, 2026-09-30, the user's ask). The Embedded tab's row
    /// after the embedded catalog (after Embedded filter type until 2026-10-02, when that setting went, the user's call); no
    /// reconnect (read as each download starts).
    /// </summary>
    EmbeddedHfDownloadType,

    /// <summary>
    /// A picker: <c>parent-server</c> / <c>multi-server</c>, what a multi-mode botchat's bot naming another embedded model gets
    /// (<see cref="Settings.AppSettingsData.BotChatMultiEmbedded"/>, later on 2026-09-29, the user's ask). The Botchat tab, under
    /// Botchat servers (Botchat LLM mode until 2026-12-05); no reconnect (read at a chat's start).
    /// </summary>
    BotChatMultiEmbedded,

    /// <summary>
    /// A toggle: whether a multi-server botchat's extra embedded servers stop when it ends
    /// (<see cref="Settings.AppSettingsData.BotChatMultiEmbeddedKill"/>, later on 2026-09-29, the user's ask). The Botchat tab,
    /// under Botchat multi-embedded; no reconnect (read at a chat's end).
    /// </summary>
    BotChatMultiEmbeddedKill,

    /// <summary>
    /// A toggle: whether the Claude Code CLI is offered as a server (<see cref="Settings.AppSettingsData.ClaudeCodeServer"/>,
    /// 2026-09-30, the user's ask). <c>/settings</c>' Anthropic tab's first row (2026-10-10; its last, under the Anthropic API's, from 2026-10-03;
    /// <c>/tools</c>' Claude tab's until then); a reconnect.
    /// </summary>
    ClaudeCodeServer,

    /// <summary>A toggle: whether a turn offers the eight Oracle tools (<see cref="Settings.AppSettingsData.OracleTools"/>). The Oracle tab of <c>/tools</c>' first row (2026-09-30); no reconnect (read at each turn).</summary>
    OracleTools,

    /// <summary>A picker: what the Oracle tools may do — <c>read-only</c> / <c>read-write</c> (<see cref="Settings.AppSettingsData.OracleMode"/>). The Oracle tab's second row (2026-10-05).</summary>
    OracleMode,

    /// <summary>A checklist: the kinds of statement <c>oracle_execute</c> may run under read-write (<see cref="Settings.AppSettingsData.OracleStatementsAllowed"/>). The Oracle tab's third row (2026-10-05).</summary>
    OracleStatementsAllowed,

    /// <summary>A checklist: which connections of <c>oracle.json</c> this profile offers (<see cref="Settings.AppSettingsData.OracleConnectionsOffered"/>). The Oracle tab's second row (2026-09-30); no reconnect.</summary>
    OracleConnectionsOffered,



    /// <summary>A toggle: whether <c>%</c> and part of a name lists the Oracle connections too (<see cref="Settings.AppSettingsData.OraclePercentMention"/>). The Mentions tab since 2026-12-28; no reconnect.</summary>
    OraclePercentMention,

    /// <summary>Typed: how many rows an <c>oracle_query</c> without <c>max_rows</c> returns, 1 to 100,000 (<see cref="Settings.AppSettingsData.OracleQueryMaxRows"/>). The Oracle tab (2026-09-30); no reconnect.</summary>
    OracleQueryMaxRows,

    /// <summary>Typed: seconds an Oracle tool's statement may run, 1 to 600 (<see cref="Settings.AppSettingsData.OracleQueryTimeoutSeconds"/>). The Oracle tab (2026-09-30); no reconnect.</summary>
    OracleQueryTimeoutSeconds,



    /// <summary>A toggle: whether a turn offers the eight MySQL tools (<see cref="Settings.AppSettingsData.MySqlTools"/>). The MySQL tab's first row (2026-09-30); no reconnect.</summary>
    MySqlTools,

    /// <summary>A picker: what the MySQL tools may do — <c>read-only</c> / <c>read-write</c> (<see cref="Settings.AppSettingsData.MySqlMode"/>). The MySQL tab's second row (2026-10-05).</summary>
    MySqlMode,

    /// <summary>A checklist: the kinds of statement <c>mysql_execute</c> may run under read-write (<see cref="Settings.AppSettingsData.MySqlStatementsAllowed"/>). The MySQL tab's third row (2026-10-05).</summary>
    MySqlStatementsAllowed,

    /// <summary>A checklist: which connections of <c>mysql.json</c> this profile offers (<see cref="Settings.AppSettingsData.MySqlConnectionsOffered"/>). The MySQL tab (2026-09-30).</summary>
    MySqlConnectionsOffered,



    /// <summary>A toggle: whether <c>%</c> and part of a name lists the MySQL connections too (<see cref="Settings.AppSettingsData.MySqlPercentMention"/>). The Mentions tab since 2026-12-28.</summary>
    MySqlPercentMention,

    /// <summary>Typed: how many rows a <c>mysql_query</c> without <c>max_rows</c> returns, 1 to 100,000 (<see cref="Settings.AppSettingsData.MySqlQueryMaxRows"/>). The MySQL tab (2026-09-30).</summary>
    MySqlQueryMaxRows,

    /// <summary>Typed: seconds a MySQL tool's statement may run, 1 to 600 (<see cref="Settings.AppSettingsData.MySqlQueryTimeoutSeconds"/>). The MySQL tab (2026-09-30).</summary>
    MySqlQueryTimeoutSeconds,



    /// <summary>A toggle: whether a turn offers the UNC tools over the shares of <c>unc.json</c> (<see cref="Settings.AppSettingsData.UncTools"/>). The UNC tab's first row (2026-09-30).</summary>
    UncTools,

    /// <summary>A toggle: the master key of every change on a share (<see cref="Settings.AppSettingsData.UncWrites"/>); off, every share is read-only. The UNC tab (2026-09-30).</summary>
    UncWrites,

    /// <summary>A checklist: which shares of <c>unc.json</c> this profile offers (<see cref="Settings.AppSettingsData.UncSharesOffered"/>). The UNC tab (2026-09-30).</summary>
    UncSharesOffered,



    /// <summary>A toggle: whether <c>*</c> and part of a name lists the UNC shares (<see cref="Settings.AppSettingsData.UncStarMention"/>). The Mentions tab since 2026-12-28 (its own <c>*</c> since 2026-10-01, was <c>%</c>).</summary>
    UncStarMention,



    /// <summary>
    /// A toggle: whether the embedded server must stay in VRAM, every layer on the GPU and a load that spilled into system
    /// memory refused (<see cref="Settings.AppSettingsData.EmbeddedVramOnly"/>, 2026-10-01, the user's ask); a reconnect. The
    /// Embedded tab's row after Embedded VRAM budget.
    /// </summary>
    EmbeddedVramOnly,

    /// <summary>
    /// A picker: the most of the window a menu, info or folder pane takes — <c>half-screen</c> / <c>three-quarters</c> /
    /// <c>full-screen</c> (<see cref="Settings.AppSettingsData.MenuMaxHeight"/>, 2026-10-01, the user's ask, with every tab
    /// held at its tallest tab's height). The Interface tab's screen run's last row, after Show performance bar (2026-10-01; after Theme before); no reconnect (read at each pane draw). Last in
    /// the enum until <see cref="ProjectFile"/>.
    /// </summary>
    MenuMaxHeight,

    /// <summary>A toggle: whether the working directory's <c>NEON.md</c> / <c>AGENTS.md</c> / <c>CLAUDE.md</c> (since 2026-10-18) is read into the prompt as project notes (<see cref="Settings.AppSettingsData.ProjectFile"/>), read only while <see cref="AgentSkills"/> is on. The Options tab of <c>/skills</c>' third row since 2026-10-01 (the user's ask: the one row of the Project tab from later on 2026-09-19 until then, which went); no reconnect (read at each turn). Last in the enum until <see cref="FileSearchMaxResults"/>.</summary>
    ProjectFile,

    /// <summary>Typed: the most rows one <c>search_files</c> or <c>unc_search</c> call returns, 1 to 5000 (<see cref="Settings.AppSettingsData.FileSearchMaxResults"/>). The Files tab of <c>/tools</c>' last row (2026-10-01, the user's ask; a constant 200 until then), <c>unc_search</c>'s too; no reconnect (read at each call).</summary>
    FileSearchMaxResults,

    /// <summary>Typed: the largest file one <c>download_file</c> saves, 1 to 102400 MB (<see cref="Settings.AppSettingsData.WebDownloadMaxMegabytes"/>). The Web tab's last row (2026-10-01, the user's ask; a constant 50 MB until then); no reconnect (read at each call).</summary>
    WebDownloadMaxMegabytes,

    /// <summary>Typed: the most characters of table a database query or change answer carries, every family, 1,000 to 1,000,000 (<see cref="Settings.AppSettingsData.QueryResultMaxChars"/>; the explain and profile answers keep to 6,000 at most). On the SQL tab under the timeout, every family's one row (2026-10-01, the user's ask; the file tools' 32,000 until then); no reconnect (read at each call).</summary>
    QueryResultMaxChars,

    /// <summary>A toggle: whether a turn offers the Docker tools (<see cref="Settings.AppSettingsData.DockerTools"/>). The Docker tab of <c>/tools</c>' first row (2026-10-02, the user's ask); no reconnect (read at each turn).</summary>
    DockerTools,

    /// <summary>A toggle: the master key of the model's Docker changes (<see cref="Settings.AppSettingsData.DockerWrites"/>); off, the model may only look. The Docker tab (2026-10-02).</summary>
    DockerWrites,

    /// <summary>Typed: the Docker engine's named pipe, blank for <c>docker_engine</c>; on a Mac (2026-10-11) its socket, <see cref="DockerEngineSocketLabel"/>, blank to find it (<see cref="Settings.AppSettingsData.DockerEnginePipe"/>). The Docker tab's last row (2026-10-02); no reconnect (read at each call). Last in the enum until <see cref="DockerServers"/>.</summary>
    DockerEnginePipe,

    /// <summary>A toggle: whether <c>/server</c> offers the chosen containers (<see cref="Settings.AppSettingsData.DockerServers"/>). The Docker tab of <c>/settings</c>' first row (2026-10-02, the user's ask); a reconnect.</summary>
    DockerServers,

    /// <summary>A checklist: which of the engine's containers are servers (<see cref="Settings.AppSettingsData.DockerServerContainers"/>). The Docker tab (2026-10-02); no reconnect (read at the next connect).</summary>
    DockerServerContainers,

    /// <summary>Typed: seconds a stopping container gets (<see cref="Settings.AppSettingsData.DockerServerStopTimeoutSeconds"/>). The Docker tab (2026-10-02).</summary>
    DockerServerStopTimeoutSeconds,

    /// <summary>Typed: seconds between the stops and the start (<see cref="Settings.AppSettingsData.DockerServerPostStopDelaySeconds"/>). The Docker tab (2026-10-02).</summary>
    DockerServerPostStopDelaySeconds,

    /// <summary>Typed: seconds a started container may take to answer (<see cref="Settings.AppSettingsData.DockerServerReadyTimeoutSeconds"/>). The Docker tab (2026-10-02).</summary>
    DockerServerReadyTimeoutSeconds,

    /// <summary>A toggle: whether the exit stops the running chosen containers, every one this run started (<see cref="Settings.AppSettingsData.DockerServerStopOnExit"/>). The Docker tab's last row (2026-10-02; plural since 2026-11-11, the review of the one-local-model change).</summary>
    DockerServerStopOnExit,

    /// <summary>A picker: where a spoken request goes — <c>chat</c> / <c>draft</c> (<see cref="Settings.AppSettingsData.SttDestination"/>). The STT tab's second row, under <see cref="SttInput"/> (later on 2026-10-02, the user's ask); no reconnect (read at each listen), so not an <see cref="SettingsMenu.IsVoiceField"/>. Last in the enum, as every newcomer.</summary>
    SttDestination,

    /// <summary>A toggle: whether a turn offers <c>camera_capture</c> (<see cref="Settings.AppSettingsData.CameraTools"/>). The Camera tab of <c>/tools</c> (2026-10-02); no reconnect.</summary>
    CameraTools,

    /// <summary>A picker: who takes the model's photo — <c>user</c> / <c>model</c> (<see cref="Settings.AppSettingsData.CameraShutter"/>). The Camera tab (2026-10-02).</summary>
    CameraShutter,

    /// <summary>A picker: how a shot is previewed — <c>live</c> / <c>post</c> / <c>disabled</c> (<see cref="Settings.AppSettingsData.CameraPreview"/>). The Camera tab (2026-10-02).</summary>
    CameraPreview,

    /// <summary>A picker over the cameras Windows lists (<see cref="Settings.AppSettingsData.CameraDevice"/>), <c>(first)</c> for none. The Camera tab (2026-10-02).</summary>
    CameraDevice,

    /// <summary>A picker: the size the camera is asked for (<see cref="Settings.AppSettingsData.CameraResolution"/>). The Camera tab (2026-10-02).</summary>
    CameraResolution,

    /// <summary>A toggle: whether a stored session keeps the camera's pictures (<see cref="Settings.AppSettingsData.CameraKeepInSessions"/>). The Camera tab (2026-10-02).</summary>
    CameraKeepInSessions,

    /// <summary>Typed: watch mode's interval in seconds (<see cref="Settings.AppSettingsData.CameraWatchSeconds"/>). The Camera tab (2026-10-02).</summary>
    CameraWatchSeconds,

    /// <summary>Typed: watch mode's change threshold in percent (<see cref="Settings.AppSettingsData.CameraWatchThreshold"/>). The Camera tab (2026-10-02).</summary>
    CameraWatchThreshold,

    /// <summary>A toggle: whether watch mode may start a turn itself (<see cref="Settings.AppSettingsData.CameraWatchUnprompted"/>). The Camera tab (2026-10-02).</summary>
    CameraWatchUnprompted,

    /// <summary>Typed: the least seconds between two unprompted watch turns (<see cref="Settings.AppSettingsData.CameraWatchMinGapSeconds"/>). The Camera tab (2026-10-02).</summary>
    CameraWatchMinGapSeconds,

    /// <summary>A toggle: whether the <c>/botchat</c> bots see the user's camera (<see cref="Settings.AppSettingsData.BotChatCamera"/>). The Botchat tab's last row (2026-10-02); no reconnect (read at the chat's start). Last in the enum, as every newcomer.</summary>
    BotChatCamera,


    /// <summary>A toggle (the <c>Themed background</c> row): whether the terminal's page wears the theme's background (<see cref="Settings.AppSettingsData.ThemedBackground"/>). The Interface tab, under <see cref="Theme"/> (2026-10-03, the user's ask, name and place); no reconnect (read on every frame). Last in the enum, as every newcomer.</summary>
    ThemedBackground,

    /// <summary>A toggle: whether a file edit shows its diff under its 🛠️ line (<see cref="Settings.AppSettingsData.ShowFileDiffs"/>). The Interface tab, first under Diffs, since 2026-12-28 (<c>/tools</c> › Core › Options' until then); no reconnect (read at each result). Last in the enum, as every newcomer.</summary>
    ShowFileDiffs,

    /// <summary>Typed: the most rows of an edit's diff the transcript shows, 0 (the header alone) to 500 (<see cref="Settings.AppSettingsData.DiffMaxLines"/>). The Interface tab, under <see cref="ShowFileDiffs"/> (2026-10-03); no reconnect. Last in the enum, as every newcomer.</summary>
    DiffMaxLines,

    /// <summary>A list the user types into: the strings the shell police refuses (<see cref="Settings.AppSettingsData.ShellPoliceForbiddenStrings"/>), its top row adding one and Enter on one removing it. The Shell tab, under <see cref="ShellPolice"/>, whose switch it rides (2026-10-03, the user's idea); the Shell tab's row edits it. No reconnect (read at each call). Last in the enum, as every newcomer.</summary>
    ShellPoliceForbiddenStrings,

    /// <summary>A picker over <see cref="Pdf.PdfEngine.Names"/>: what makes a PDF (<see cref="Settings.AppSettingsData.PdfEngine"/>). The Print tab of <c>/tools</c>, after <see cref="PrintFontSize"/> (2026-10-03, the user's ask); no reconnect (read at each PDF). Last in the enum, as every newcomer.</summary>
    PdfEngine,

    /// <summary>Typed: the most pictures a request carries, 0 (no cap) to 500 (<see cref="Settings.AppSettingsData.LlmPictureKeep"/>). The Model tab, after <see cref="LlmToolCompactType"/> (2026-10-03, the user's report); no reconnect (read at each request). Last in the enum, as every newcomer.</summary>
    LlmPictureKeep,

    /// <summary>Typed: the most megabytes of pictures a request carries, 0 (no cap) to 1000 (<see cref="Settings.AppSettingsData.LlmPictureMegabytes"/>). The Model tab, under <see cref="LlmPictureKeep"/> (2026-10-03); no reconnect.</summary>
    LlmPictureMegabytes,

    /// <summary>A toggle: whether the OpenAI API is offered as a server (<see cref="Settings.AppSettingsData.OpenAIApi"/>). <c>/settings</c>' OpenAI tab's first row (2026-10-03); a reconnect.</summary>
    OpenAIApi,

    /// <summary>Typed, masked: the OpenAI API key, saved DPAPI-encrypted (<see cref="Settings.AppSettingsData.OpenAIApiKey"/>); empty clears it. Under the switch (2026-10-03); a reconnect.</summary>
    OpenAIApiKey,

    /// <summary>Typed: the <c>max_output_tokens</c> of every OpenAI API request, 0 for none (<see cref="Settings.AppSettingsData.OpenAIApiMaxTokens"/>). Under the key (2026-10-03); a reconnect.</summary>
    OpenAIApiMaxTokens,

    /// <summary>Typed: the <c>OpenAI-Organization</c> header, empty for none (<see cref="Settings.AppSettingsData.OpenAIApiOrganization"/>). Under the output cap (2026-10-03); a reconnect.</summary>
    OpenAIApiOrganization,

    /// <summary>Typed: the <c>OpenAI-Project</c> header, empty for none (<see cref="Settings.AppSettingsData.OpenAIApiProject"/>). The OpenAI tab's last row (2026-10-03); a reconnect.</summary>
    OpenAIApiProject,

    /// <summary>A checklist: the tools the <c>/botchat</c> bots get, from the eight groups a bot may have (<see cref="Settings.AppSettingsData.BotChatLimitedTools"/>). The Botchat tab, after the non-TTS delay (2026-10-04, the user's ask; its <c>Botchat tools enabled</c> switch above it retired 2026-10-22); no reconnect (read per reply).</summary>
    BotChatLimitedTools,

    /// <summary>A toggle: whether the <c>/botchat</c> bots remember (<see cref="Settings.AppSettingsData.BotChatMemory"/>). The Botchat tab, under the limited skills (2026-10-04, the user's ask); no reconnect (read per reply).</summary>
    BotChatMemory,

    /// <summary>A picker: whose memories the bots use — <c>shared-parent</c> / <c>independent</c> (<see cref="Settings.AppSettingsData.BotChatMemoryMode"/>). The Botchat tab, under the memory switch (2026-10-04, the user's ask); no reconnect (read per reply).</summary>
    BotChatMemoryMode,

    /// <summary>A toggle: whether a turn offers <c>screen_capture</c> and <c>screen_list</c> (<see cref="Settings.AppSettingsData.ScreenTools"/>). The Screen tab's first row (2026-10-04); no reconnect (read at each turn).</summary>
    ScreenTools,

    /// <summary>A picker: whether the model's screenshot waits for the user — <c>ask</c> / <c>allow</c> (<see cref="Settings.AppSettingsData.ScreenAsk"/>). The Screen tab (2026-10-04).</summary>
    ScreenAsk,

    /// <summary>A toggle: whether the viewer opens on each screenshot (<see cref="Settings.AppSettingsData.ScreenPreview"/>). The Screen tab (2026-10-04).</summary>
    ScreenPreview,


    /// <summary>A toggle: whether a stored session keeps the screenshots (<see cref="Settings.AppSettingsData.ScreenKeepInSessions"/>). The Screen tab's last row (2026-10-04).</summary>
    ScreenKeepInSessions,

    /// <summary>A toggle: whether a turn offers the six SQLite tools (<see cref="Settings.AppSettingsData.SqliteTools"/>). The SQLite tab's first row (2026-10-04); no reconnect.</summary>
    SqliteTools,

    /// <summary>A picker: what the SQLite tools may do — <c>read-only</c> / <c>read-write</c> (<see cref="Settings.AppSettingsData.SqliteMode"/>). The SQLite tab's second row (2026-10-05).</summary>
    SqliteMode,

    /// <summary>A checklist: the kinds of statement <c>sqlite_execute</c> may run under read-write (<see cref="Settings.AppSettingsData.SqliteStatementsAllowed"/>). The SQLite tab's third row (later on 2026-10-05).</summary>
    SqliteStatementsAllowed,

    /// <summary>A checklist: which databases of <c>sqlite.json</c> this profile offers (<see cref="Settings.AppSettingsData.SqliteDatabasesOffered"/>). The SQLite tab (2026-10-04).</summary>
    SqliteDatabasesOffered,


    /// <summary>A toggle: whether a file in the working directory may be named by its path (<see cref="Settings.AppSettingsData.SqliteSandboxFiles"/>). The SQLite tab (2026-10-04).</summary>
    SqliteSandboxFiles,


    /// <summary>A toggle: whether <c>%</c> and part of a name lists the SQLite databases too (<see cref="Settings.AppSettingsData.SqlitePercentMention"/>). The Mentions tab since 2026-12-28.</summary>
    SqlitePercentMention,

    /// <summary>Typed: how many rows a <c>sqlite_query</c> without <c>max_rows</c> returns, 1 to 100,000 (<see cref="Settings.AppSettingsData.SqliteQueryMaxRows"/>). The SQLite tab (2026-10-04).</summary>
    SqliteQueryMaxRows,

    /// <summary>Typed: seconds a SQLite tool's statement may run, 1 to 600 (<see cref="Settings.AppSettingsData.SqliteQueryTimeoutSeconds"/>). The SQLite tab (2026-10-04).</summary>
    SqliteQueryTimeoutSeconds,



    /// <summary>A toggle: whether a turn offers the nine PostgreSQL tools (<see cref="Settings.AppSettingsData.PostgresTools"/>). The PostgreSQL tab's first row (2026-10-04); no reconnect.</summary>
    PostgresTools,

    /// <summary>A picker: what the PostgreSQL tools may do — <c>read-only</c> / <c>read-write</c> (<see cref="Settings.AppSettingsData.PostgresMode"/>). The PostgreSQL tab's second row (2026-10-05).</summary>
    PostgresMode,

    /// <summary>A checklist: the kinds of statement <c>postgres_execute</c> may run under read-write (<see cref="Settings.AppSettingsData.PostgresStatementsAllowed"/>). The PostgreSQL tab's third row (2026-10-05).</summary>
    PostgresStatementsAllowed,

    /// <summary>A checklist: which connections of <c>postgres.json</c> this profile offers (<see cref="Settings.AppSettingsData.PostgresConnectionsOffered"/>). The PostgreSQL tab (2026-10-04).</summary>
    PostgresConnectionsOffered,



    /// <summary>A toggle: whether <c>%</c> and part of a name lists the PostgreSQL connections too (<see cref="Settings.AppSettingsData.PostgresPercentMention"/>). The Mentions tab since 2026-12-28.</summary>
    PostgresPercentMention,

    /// <summary>Typed: how many rows a <c>postgres_query</c> without <c>max_rows</c> returns, 1 to 100,000 (<see cref="Settings.AppSettingsData.PostgresQueryMaxRows"/>). The PostgreSQL tab (2026-10-04).</summary>
    PostgresQueryMaxRows,

    /// <summary>Typed: seconds a PostgreSQL tool's statement may run, 1 to 600 (<see cref="Settings.AppSettingsData.PostgresQueryTimeoutSeconds"/>). The PostgreSQL tab (2026-10-04).</summary>
    PostgresQueryTimeoutSeconds,



    /// <summary>A checklist (the <c>Botchat limited workflows</c> row, <c>Botchat ComfyUI limited workflows</c> until 2026-10-27): the installed ComfyUI workflows the <c>/botchat</c> bots get (<see cref="Settings.AppSettingsData.BotChatLimitedComfyWorkflows"/>). The Botchat tab, after the multi-embedded rows (later on 2026-10-04, the user's ask: in place of <c>Botchat images enabled</c> and the two workflow pickers; its <c>Botchat ComfyUI enabled</c> switch above it retired 2026-10-27); no reconnect (read per reply).</summary>
    BotChatLimitedComfyWorkflows,

    /// <summary>Typed: how many rows an edit's diff may have before it folds once its tool run is over, 0 (off) to 500 (<see cref="Settings.AppSettingsData.DiffCollapseCount"/>). The Interface tab, under <see cref="DiffMaxLines"/> (2026-10-04, the user's ask and place); no reconnect (read at each result). Last in the enum, as every newcomer.</summary>
    DiffCollapseCount,

    /// <summary>Typed: the quality <c>image_edit</c> writes a JPEG, JPEG XL or HEIF at when the call gives none, 1 to 100 (<see cref="Settings.AppSettingsData.ImageEditQuality"/>). The Files tab of <c>/tools</c>, after File › Max search results (2026-10-04, the user's pick, with the image tools); the Image menu's first row since 2026-10-10 (<c>/tools</c> › Files › Image, the user's ask); no reconnect (read at each call).</summary>
    ImageEditQuality,

    /// <summary>A picker over none, basic and all: the metadata <c>image_edit</c> keeps when the call does not say (<see cref="Settings.AppSettingsData.ImageEditMetadata"/>). The Files tab, under Image › Edit quality (2026-10-04); the Image menu since 2026-10-10; no reconnect.</summary>
    ImageEditMetadata,

    /// <summary>Typed: the folder under the profile's images folder (the working directory's until 2026-10-10) <c>image_edit</c> writes into when the call gives no <c>to</c>, empty = beside the source (<see cref="Settings.AppSettingsData.ImageEditOutputFolder"/>). The Files tab's last row (2026-10-04), the Image menu's under Image › Edit mode since 2026-10-10; the Camera output folder's rule; no reconnect.</summary>
    ImageEditOutputFolder,

    /// <summary>A picker over beside-original and overwrite-original: where an edited picture goes, for the picture windows' right-click menu and <c>image_edit</c> (<see cref="Settings.AppSettingsData.ImageEditMode"/>). The Files tab, under Image › Keep metadata (later on 2026-10-04, the user's ask); the Image menu since 2026-10-10; no reconnect. Last in the enum, as every newcomer.</summary>
    ImageEditMode,

    /// <summary>How the transcript draws the user's sent line (<see cref="Settings.AppSettingsData.UserLineStyle"/>, 2026-10-04): a picker, no reconnect. Last, so the flat list's rows above keep their places.</summary>
    UserLineStyle,

    /// <summary>A toggle: whether a turn offers the YouTube tools (<see cref="Settings.AppSettingsData.YouTubeTools"/>). The YouTube tab of <c>/tools</c>' first row (2026-10-05, the YouTube plan); no reconnect (read at each turn).</summary>
    YouTubeTools,

    /// <summary>Typed, masked: the YouTube Data API key, saved DPAPI-encrypted (<see cref="Settings.AppSettingsData.YouTubeApiKey"/>); empty clears it. The YouTube tab's second row (2026-10-05); no reconnect (read at each search).</summary>
    YouTubeApiKey,

    /// <summary>Typed: how many videos a search lists, 1 to 20 (<see cref="Settings.AppSettingsData.YouTubeSearchMaxResults"/>). The YouTube tab (2026-10-05); no reconnect.</summary>
    YouTubeSearchMaxResults,

    /// <summary>A toggle: whether a played video starts at once or waits cued (<see cref="Settings.AppSettingsData.YouTubeAutoplay"/>). The YouTube tab (2026-10-05); no reconnect.</summary>
    YouTubeAutoplay,

    /// <summary>A picker over pause, duck and none: what a playing video does while the app speaks or listens (<see cref="Settings.AppSettingsData.YouTubeVoice"/>). The YouTube tab (2026-10-05); no reconnect.</summary>
    YouTubeVoice,

    /// <summary>A picker over relevance, date, views, rating and title: a search's order unless it names one (<see cref="Settings.AppSettingsData.YouTubeSearchOrder"/>). The YouTube tab (2026-10-08); no reconnect.</summary>
    YouTubeSearchOrder,

    /// <summary>A picker over none, moderate and strict: a search's safe search unless it names one (<see cref="Settings.AppSettingsData.YouTubeSafeSearch"/>). The YouTube tab (2026-10-08); no reconnect.</summary>
    YouTubeSafeSearch,

    /// <summary>Typed: a search's region, two letters, empty for none (<see cref="Settings.AppSettingsData.YouTubeRegion"/>). The YouTube tab (2026-10-08); no reconnect.</summary>
    YouTubeRegion,

    /// <summary>Typed: the language a search favours, empty for none (<see cref="Settings.AppSettingsData.YouTubeLanguage"/>). The YouTube tab's last row (2026-10-08); no reconnect.</summary>
    YouTubeLanguage,


    /// <summary>Whether a turn offers the picture tools, view_image, image_info and image_edit, and the render tools with a browser found (2026-11-16) (<see cref="Settings.AppSettingsData.ImageTools"/>): their own group since 2026-10-10 (the user's ask; on File tools until then), the Image menu's first row on <c>/tools</c> › Files; a toggle, no reconnect (read at each turn). Last in the enum until <see cref="Advisors"/>.</summary>
    ImageTools,

    /// <summary>A toggle: whether a turn offers <c>neon_advisor</c> (<see cref="Settings.AppSettingsData.Advisors"/>). The Advisors tab of <c>/settings</c>' first row (2026-10-10, the user's ask); no reconnect (read at each turn).</summary>
    Advisors,

    /// <summary>A list: the advisors, each a profile and its role (<see cref="Settings.AppSettingsData.AdvisorList"/>). The Advisors tab (2026-10-10); Enter opens its editor.</summary>
    AdvisorList,

    /// <summary>A picker over <see cref="NeonSidekick.Advisors.AdvisorContextMode.Names"/>: what an advisor call sends besides the question (<see cref="Settings.AppSettingsData.AdvisorContext"/>). The Advisors tab (2026-10-10).</summary>
    AdvisorContext,

    /// <summary>Typed: the most advisor calls a turn, 1 to 10 (<see cref="Settings.AppSettingsData.AdvisorCallsPerTurn"/>). The Advisors tab (2026-10-10).</summary>
    AdvisorCallsPerTurn,

    /// <summary>Typed: an advisor's tool round trips, 0 to 10 (<see cref="Settings.AppSettingsData.AdvisorMaxToolIterations"/>). The Advisors tab (2026-10-10).</summary>
    AdvisorMaxToolIterations,

    /// <summary>Typed: the questions and answers each advisor's thread keeps, 1 to 50 (<see cref="Settings.AppSettingsData.AdvisorThreadPairs"/>). The Advisors tab (2026-10-10).</summary>
    AdvisorThreadPairs,

    /// <summary>A picker over <see cref="App.BotChatMultiEmbedded.Names"/>: an embedded advisor naming another model (<see cref="Settings.AppSettingsData.AdvisorEmbedded"/>). The Advisors tab (2026-10-10).</summary>
    AdvisorEmbedded,

    /// <summary>A toggle: whether each advisor call asks first (<see cref="Settings.AppSettingsData.AdvisorConfirm"/>). The Advisors tab's row under the tool iterations, last of the Each call run (later on 2026-10-10, the user's ask; the tab's last row earlier that day). Last in the enum until <see cref="DockerServerMatchWords"/>.</summary>
    AdvisorConfirm,

    /// <summary>A list the user types into: the words that make a container an LLM server in <see cref="DockerServerContainers"/>' checklist (<see cref="Settings.AppSettingsData.DockerServerMatchWords"/>), its top row adding one, Enter on one removing it, a button restoring the defaults. The Docker tab, under the containers (2026-10-10, the user's ask); no reconnect. Last in the enum until <see cref="ModelAvatar"/>.</summary>
    DockerServerMatchWords,

    /// <summary>A grid picker over the emoji catalog: the profile's avatar (<see cref="Settings.AppSettingsData.ModelAvatar"/>), opening its replies, its /botchat speaker line and the window title (2026-10-10, the user's ask). The Interface tab, right under Profile; no reconnect. "Avatar" until 2026-10-12 (the user's call, once <see cref="UserAvatar"/> came beside it: the row, the field and the key renamed, no migration). Last in the enum until <see cref="BotChatRecentContext"/>.</summary>
    ModelAvatar,

    /// <summary>A toggle: whether the <c>/botchat</c> bots are told the main chat's last messages (<see cref="Settings.AppSettingsData.BotChatRecentContext"/>). The Botchat tab's last row (2026-10-10, the advisors' lesson); no reconnect (read when a chat starts). Last in the enum, as every newcomer.</summary>
    BotChatRecentContext,

    /// <summary>A toggle: whether the draft row shows the emoji button (<see cref="Settings.AppSettingsData.EmojiPicker"/>). The Interface tab's input-line run's last row, under Hide /exit autocomplete (2026-10-11, the user's ask); no reconnect (read at each draw). Last in the enum, as every newcomer.</summary>
    EmojiPicker,

    /// <summary>A toggle: whether a turn offers the shopping list's tools (<see cref="Settings.AppSettingsData.ShoppingTools"/>). The Shopping menu's first row on <c>/tools</c> › Core (2026-10-11, the user's ask); no reconnect (read at each turn). Last in the enum, as every newcomer.</summary>
    ShoppingTools,

    /// <summary>An action row: Enter opens the shopping stores' manager (<see cref="ManageShoppingStoresAsync"/>), the stores added, renamed, removed and reindexed. The Shopping menu's second row (2026-10-11, the user's ask). Last in the enum, as every newcomer.</summary>
    ShoppingStores,

    /// <summary>An action row: Enter opens the shopping list's pane, the bare <c>/shopping</c>'s (<see cref="ManageShoppingListAsync"/>). The Shopping menu's second row, above Shopping stores (2026-10-11, the user's ask). Last in the enum, as every newcomer.</summary>
    ShoppingList,

    /// <summary>The model avatar's grid picker again, for the user's own (<see cref="Settings.AppSettingsData.UserAvatar"/>): it opens each of the user's lines in the transcript in place of <c>›</c>. The Interface tab, right under <see cref="ModelAvatar"/> (2026-10-12, the user's ask); no reconnect (read at each sent line). Last in the enum, as every newcomer.</summary>
    UserAvatar,

    /// <summary>A picker over <see cref="Skills.ReflectionConfirmMode.Names"/>: which of a reflection's writes wait for the user (<see cref="Settings.AppSettingsData.ReflectionConfirmMode"/>). The Reflection tab of <c>/skills</c>, the first row of What it may change (2026-10-12, the user's ask and place); no reconnect (read when a reflection is decided). Last in the enum, as every newcomer.</summary>
    ReflectionConfirmMode,


    /// <summary>A picker over <see cref="Web.BotcheckWindow.Names"/>: what a bot check the web tools cannot get past does — <c>ask</c> / <c>automatic</c> / <c>disabled</c> (<see cref="Settings.AppSettingsData.WebBrowserBotcheckWindow"/>). The Web tab, right under <see cref="WebBrowserPath"/> (2026-10-13, the user's ask and name); no reconnect (read at each bot check). Last in the enum, as every newcomer.</summary>
    WebBrowserBotcheckWindow,

    /// <summary>The Browser window's home page, a web address or empty for the blank page (<see cref="Settings.AppSettingsData.WebBrowserHomePage"/>). Typed; the Web tab, right under <see cref="WebBrowserBotcheckWindow"/> (2026-10-13, the navigation bar); no reconnect (read at each home). Last in the enum, as every newcomer.</summary>
    WebBrowserHomePage,

    /// <summary>A picker over <see cref="Viewer.BrowserPrivacy.Names"/>: whether the Browser window keeps its history or clears it as it closes (<see cref="Settings.AppSettingsData.BrowserPrivacy"/>). The Web tab, right under <see cref="WebBrowserHomePage"/> (later on 2026-10-13, the user's ask and name); no reconnect (read at each close). Last in the enum, as every newcomer.</summary>
    BrowserPrivacy,

    /// <summary>A toggle: whether this profile reads the global skills, <c>&lt;home&gt;\skills</c> (<see cref="Settings.AppSettingsData.GlobalSkills"/>); off, it sees and writes only its own. The Options tab of <c>/skills</c>, right under <see cref="AgentSkills"/> (2026-10-13, the user's ask, name and default); no reconnect (read at each scan). Last in the enum, as every newcomer.</summary>
    GlobalSkills,

    /// <summary>A picker over <see cref="Web.OpenLinksIn.Names"/>: where a link the model opens goes, the default browser or the Browser window, the model driving it under <c>browser-control</c> (2026-12-09) (<see cref="Settings.AppSettingsData.WebOpenLinksIn"/>). The Web tab, right under <see cref="BrowserPrivacy"/> (later still on 2026-10-13, the user's ask and name); no reconnect (read at each call). Last in the enum, as every newcomer.</summary>
    WebOpenLinksIn,

    /// <summary>Typed: the most passes plan mode's gap-closing loop runs, 0 to 100 (50 until 2026-10-21, 20 until 2026-10-18; <c>Plans › Gap review › Max passes</c> since 2026-12-05, <c>Plan gap max passes</c> from 2026-10-21 (<c>LLM plan gap max passes</c> earlier that day, <c>LLM plan gap passes</c> before)), 0 for no limit (<see cref="Settings.AppSettingsData.PlanGapPasses"/>). The first row of the Plans tab (Automation until 2026-12-05), heading its Gap review section (Plan mode until 2026-11-23; on the Model tab under <see cref="LlmMaxToolIterations"/> from 2026-10-13 until 2026-10-21), last here so the flat list's rows above keep their places; read when a loop starts. It opens the Plan mode section since 2026-10-17, <see cref="PlanGapCleanPasses"/> under it.</summary>
    PlanGapPasses,

    /// <summary>A toggle: whether this profile hosts the Web UI (<see cref="Settings.AppSettingsData.WebUi"/>). The Web UI tab under Client (2026-10-14, the user's ask); a flip starts or stops the server (<see cref="SettingsChanges.WebUi"/>), so it is refused mid-turn. Last in the enum, as every newcomer.</summary>
    WebUi,

    /// <summary>Typed: the Web UI's TCP port, 1024 to 65535 (<see cref="Settings.AppSettingsData.WebUiPort"/>). The Web UI tab under <see cref="WebUi"/> (2026-10-14); a change restarts the server, so it is refused mid-turn.</summary>
    WebUiPort,

    /// <summary>A picker over <see cref="NeonSidekick.WebUi.WebUiReach.Names"/>: who may reach the Web UI, this machine or the home network (<see cref="Settings.AppSettingsData.WebUiReach"/>). The Web UI tab under <see cref="WebUiPort"/> (2026-10-14); a change restarts the server, so it is refused mid-turn.</summary>
    WebUiReach,

    /// <summary>A toggle: whether the Web UI's page may run slash commands (<see cref="Settings.AppSettingsData.WebUiCommands"/>). The Web UI tab under <see cref="WebUiReach"/> (later on 2026-10-14); read at each request, so neither refused mid-turn nor a restart.</summary>
    WebUiCommands,

    /// <summary>A toggle: whether the Web UI's dropdown shows the <c>%</c>/<c>*</c> connections' notes (<see cref="Settings.AppSettingsData.WebUiConnectionDetails"/>). The Web UI tab under <see cref="WebUiCommands"/> (later on 2026-10-14); read at each request.</summary>
    WebUiConnectionDetails,

    /// <summary>A toggle: whether a turn offers the event-log tools (<see cref="Settings.AppSettingsData.EventLogTools"/>). The EventLog menu's first row on <c>/tools</c> › Apps (2026-10-15, the event-log plan); no reconnect (read at each turn). Windows only.</summary>
    EventLogTools,

    /// <summary>A checklist: which computers the event-log tools and <c>/eventlog</c> may read, <c>local</c> first (<see cref="Settings.AppSettingsData.EventLogComputersOffered"/>). The EventLog menu (2026-10-15).</summary>
    EventLogComputersOffered,


    /// <summary>Typed: how many events a search lists by default and a page of <c>/eventlog</c>, 1 to 100 (<see cref="Settings.AppSettingsData.EventLogMaxEvents"/>). The EventLog menu (2026-10-15).</summary>
    EventLogMaxEvents,

    /// <summary>Typed: the most events one search looks at, 1,000 to 30,000 (<see cref="Settings.AppSettingsData.EventLogScanLimit"/>). The EventLog menu (2026-10-15).</summary>
    EventLogScanLimit,



    /// <summary>A toggle: whether the Web UI's Home tab may act (<see cref="Settings.AppSettingsData.WebUiHomeControls"/>). The Web UI tab's Tabs run under <see cref="WebUiChatControls"/> (2026-10-15; under <see cref="WebUiConnectionDetails"/> until 2026-10-16); read at each request.</summary>
    WebUiHomeControls,

    /// <summary>A toggle: whether the Web UI's pages wear the profile's theme (<see cref="Settings.AppSettingsData.WebUiProfileTheme"/>). The Web UI tab's Tabs run, first, under <see cref="WebUiConnectionDetails"/> (2026-10-15; last until 2026-10-16, the user's ask); read at each request.</summary>
    WebUiProfileTheme,

    /// <summary>A toggle: whether the Web UI has its Chat tab (<see cref="Settings.AppSettingsData.WebUiChatControls"/>). The Web UI tab's Tabs run under <see cref="WebUiProfileTheme"/> (later on 2026-10-15; the page section's first until 2026-10-16); read at each request.</summary>
    WebUiChatControls,

    /// <summary>A toggle: whether the Web UI has its Shopping tab (<see cref="Settings.AppSettingsData.WebUiShoppingControls"/>). The Web UI tab under <see cref="WebUiHomeControls"/> (later on 2026-10-15); read at each request.</summary>
    WebUiShoppingControls,

    /// <summary>A toggle: whether a turn offers the timer tools (<see cref="Settings.AppSettingsData.TimerTools"/>). The Timers menu on <c>/tools</c> › Core (later on 2026-10-15, the user's ask); no reconnect (read at each turn). Last in the enum, as every newcomer.</summary>
    TimerTools,

    /// <summary>A toggle: whether deletes go to the Recycle bin, the Trash on a Mac (<see cref="Settings.AppSettingsData.FileDeletesToRecycleBin"/>). The File menu's second row (later on 2026-10-15, the user's ask); read at each delete. Last in the enum, as every newcomer.</summary>
    FileDeletesToRecycleBin,

    /// <summary>A picker over <see cref="Web.WebSignInMode.Names"/>: how the default browser signs in to the Web UI (<see cref="Settings.AppSettingsData.WebBrowserSignInMode"/>, the key kept). The Web UI tab, under <see cref="WebUiHttpsAddress"/> since 2026-11-20 (the user's ask: it was <i>Web browser sign in mode</i> on <c>/tools</c> › Web, under <see cref="WebOpenLinksIn"/>, from later on 2026-10-15); read at each open.</summary>
    WebUiSignInMode,

    // ── The admin families (2026-10-15, the admin-tools plan): kept together, NetworkTools first and DirectoryDomainsOffered last (FieldValue's range) ──

    /// <summary>A toggle: whether a turn offers the network tools (<see cref="Settings.AppSettingsData.NetworkTools"/>). The Network menu on <c>/tools</c> › Admin, its first (on Core after Web until 2026-10-16, the user's order); read at each turn.</summary>
    NetworkTools,

    /// <summary>A picker: where the network tools may reach (<see cref="Settings.AppSettingsData.NetworkToolsReach"/>): same-as-web, internet, lan, both.</summary>
    NetworkToolsReach,

    /// <summary>Typed: the most distinct hosts a turn checks, 1 to 64 (<see cref="Settings.AppSettingsData.NetworkMaxHostsPerTurn"/>).</summary>
    NetworkMaxHostsPerTurn,

    /// <summary>Typed: the most distinct host:port pairs a turn checks, 1 to 256 (<see cref="Settings.AppSettingsData.NetworkMaxPortsPerTurn"/>).</summary>
    NetworkMaxPortsPerTurn,

    /// <summary>A list the user types into: the hosts the network tools may check (<see cref="Settings.AppSettingsData.NetworkAllowedHosts"/>).</summary>
    NetworkAllowedHosts,

    /// <summary>A list the user types into: the hosts the network tools never check (<see cref="Settings.AppSettingsData.NetworkDeniedHosts"/>).</summary>
    NetworkDeniedHosts,


    /// <summary>A toggle: whether a turn offers the services tools (<see cref="Settings.AppSettingsData.ServiceTools"/>). The Services menu on <c>/tools</c> › Admin. Windows only.</summary>
    ServiceTools,

    /// <summary>A toggle: whether the model may change a service (<see cref="Settings.AppSettingsData.ServiceWrites"/>).</summary>
    ServiceWrites,

    /// <summary>A checklist: which computers of <c>services.json</c> the services tools and <c>/services</c> may reach, <c>local</c> first.</summary>
    ServiceComputersOffered,




    /// <summary>A toggle: whether a turn offers the task tools (<see cref="Settings.AppSettingsData.TaskTools"/>). The Tasks menu on <c>/tools</c> › Admin. Windows only.</summary>
    TaskTools,

    /// <summary>A toggle: whether the model may run, end, enable or disable a task (<see cref="Settings.AppSettingsData.TaskWrites"/>).</summary>
    TaskWrites,

    /// <summary>A checklist: which computers of <c>tasks.json</c> the task tools and <c>/tasks</c> may reach, <c>local</c> first.</summary>
    TaskComputersOffered,




    /// <summary>A toggle: whether a turn offers the directory tools (<see cref="Settings.AppSettingsData.DirectoryTools"/>). The Directory menu on <c>/tools</c> › Admin. Windows, and a Mac since 2026-10-18 (the managed LDAP client).</summary>
    DirectoryTools,

    /// <summary>A checklist: which domains the directory tools and <c>/ad</c> may read, <c>current</c> first on a joined PC.</summary>
    DirectoryDomainsOffered,




    /// <summary>A picker over <see cref="YouTube.YouTubeOpenLinksIn.Names"/>: where a YouTube video goes, the video window, the Browser window, the default browser or the Web UI's Video tab (<see cref="Settings.AppSettingsData.YouTubeOpenLinksIn"/>). The YouTube tab, first under Playing (2026-10-16, the user's ask and words); no reconnect (read at each play). Last in the enum, as every newcomer.</summary>
    YouTubeOpenLinksIn,

    /// <summary>A toggle: whether the Web UI has its Video tab (<see cref="Settings.AppSettingsData.WebUiYouTubeControls"/>). The Web UI tab under <see cref="WebUiShoppingControls"/> (2026-10-16, the user's ask); read at each request. Last in the enum, as every newcomer.</summary>
    WebUiYouTubeControls,

    /// <summary>A picker over <see cref="Skills.ReflectionMode.Names"/>: whether a reflection may write a new skill or only improve one that exists (<see cref="Settings.AppSettingsData.ReflectionMode"/>). The Reflection tab of <c>/skills</c>, the first row of What it may change, above <see cref="ReflectionConfirmMode"/> (2026-10-16, the user's ask and words); no reconnect (read when a reflection is decided). Last in the enum, as every newcomer.</summary>
    ReflectionMode,

    /// <summary>A toggle: whether a Web UI page may see and drive the Browser window during a bot check (<see cref="Settings.AppSettingsData.WebUiBotCheckControl"/>). The Web UI tab's Guardrails run under <see cref="WebUiConnectionDetails"/> (2026-10-17, the user's ask); read at each request. Last in the enum, as every newcomer.</summary>
    WebUiBotCheckControl,

    /// <summary>Typed: how many passes in a row must find no gaps before plan mode's gap review ends, 1 to 5 (<see cref="Settings.AppSettingsData.PlanGapCleanPasses"/>). The Gap review section of Plans (Automation until 2026-12-05; Plan mode until 2026-11-23; Servers › Common until 2026-10-21), right under <see cref="PlanGapPasses"/> (2026-10-17, the user's report and pick); no reconnect (read when a loop starts). Last in the enum, as every newcomer.</summary>
    PlanGapCleanPasses,

    /// <summary>A toggle: whether a gap pass may ask the user, take a photo or capture the screen (<see cref="Settings.AppSettingsData.PlanGapAskUser"/>). The Gap review section of Plans (Automation until 2026-12-05; Plan mode until 2026-11-23), right under <see cref="PlanGapCleanPasses"/> (2026-10-18, the user's ask); no reconnect (read every turn). Last in the enum, as every newcomer.</summary>
    PlanGapAskUser,

    /// <summary>A picker over <see cref="Timers.TimerTones.Names"/>: the tone a countdown rings with when it goes off, and at each repeat (<see cref="Settings.AppSettingsData.TimerTone"/>). The Timers menu on <c>/tools</c> › Core, under <see cref="TimerTools"/> (2026-10-18, the user's ask); no reconnect (read at each alert). Last in the enum, as every newcomer.</summary>
    TimerTone,

    /// <summary>A toggle: whether a turn offers the clock tools (<see cref="Settings.AppSettingsData.ClockTools"/>). The Clock menu on <c>/tools</c> › Core, after Shell (2026-10-18, the user's ask); no reconnect (read at each turn). Last in the enum, as every newcomer.</summary>
    ClockTools,

    /// <summary>A toggle: whether a turn offers the app's manual, <c>neon_help</c> (<see cref="Settings.AppSettingsData.HelpTools"/>). The Help menu on <c>/tools</c> › Core, after Ask (2026-10-18, the user's ask); no reconnect (read at each turn). Last in the enum, as every newcomer.</summary>
    HelpTools,

    /// <summary>Typed: the most passes a code audit runs, 0 to 100 (20 until 2026-10-18, 50 until 2026-10-21, 5 until 2026-12-05, 50 since, the user's ask), 0 for no limit (<see cref="Settings.AppSettingsData.CodeAuditPasses"/>). The Code audit section of Plans (Automation until 2026-12-05; Servers › Common until 2026-10-21), after Gap review since 2026-12-05 (after Ralph loop from 2026-10-18, <c>/code audit</c>); read when an audit starts. Last in the enum, as every newcomer.</summary>
    CodeAuditPasses,

    /// <summary>Typed: how many passes in a row must find nothing new before a code audit ends, 1 to 5 (<see cref="Settings.AppSettingsData.CodeAuditCleanPasses"/>). Under <see cref="CodeAuditPasses"/> (2026-10-18); read when an audit starts.</summary>
    CodeAuditCleanPasses,

    /// <summary>A toggle: whether an audit's pass may ask the user, take a photo or capture the screen (<see cref="Settings.AppSettingsData.CodeAuditAskUser"/>). Under <see cref="CodeAuditCleanPasses"/> (2026-10-18); read every turn.</summary>
    CodeAuditAskUser,

    /// <summary>A checklist: the dimensions a <c>/code audit</c> with none named covers (<see cref="Settings.AppSettingsData.CodeAuditFocus"/>), never left empty (2026-10-18).</summary>
    CodeAuditFocus,

    /// <summary>A toggle: whether an audit's passes are offered the web's reads (<see cref="Settings.AppSettingsData.CodeAuditWebResearch"/>), off by default (2026-10-18); read every turn.</summary>
    CodeAuditWebResearch,

    /// <summary>Typed: the tool calls an audit's pass is asked to report within, 0 to 500, 0 for no budget (<see cref="Settings.AppSettingsData.CodeAuditPassToolCalls"/>, 2026-10-18); read every turn.</summary>
    CodeAuditPassToolCalls,

    /// <summary>A picker: who checks a Ralph loop's step, off, model, advisor or any (<see cref="Settings.AppSettingsData.RalphLoopReviewer"/>). It opens the Ralph loop section of Plans (Automation until 2026-12-05; Servers › Common until 2026-10-21), last since 2026-12-05 (the user's order; between Plan mode and Code audit from 2026-10-18); snapshotted when a loop starts.</summary>
    RalphLoopReviewer,

    /// <summary>Typed: a Ralph loop's checkpoint, every N steps that stand, 0 to 20, 0 off (<see cref="Settings.AppSettingsData.RalphLoopCheckpoint"/>, 2026-10-18).</summary>
    RalphLoopCheckpoint,

    /// <summary>Typed: a Ralph loop's pass cap, 0 to 200, 0 three a step (<see cref="Settings.AppSettingsData.RalphLoopPasses"/>, 2026-10-18).</summary>
    RalphLoopPasses,

    /// <summary>Typed: the passes one step may take, 1 to 20 (<see cref="Settings.AppSettingsData.RalphLoopPassesPerStep"/>, 2026-10-18).</summary>
    RalphLoopPassesPerStep,

    /// <summary>Typed: the check command's timeout, 30 to 3600 seconds (<see cref="Settings.AppSettingsData.RalphLoopCheckTimeoutSeconds"/>, 2026-10-18).</summary>
    RalphLoopCheckTimeoutSeconds,

    /// <summary>Typed: a Ralph run's token budget, 0 for none (<see cref="Settings.AppSettingsData.RalphLoopTokenBudget"/>, 2026-10-18).</summary>
    RalphLoopTokenBudget,

    /// <summary>A picker over the timer tones: what a Ralph loop ends with (<see cref="Settings.AppSettingsData.RalphLoopStopTone"/>, 2026-10-18), the Timer tone picker's preview.</summary>
    RalphLoopStopTone,

    /// <summary>A picker over the timer tones: what plan mode's gap review ends with (<see cref="Settings.AppSettingsData.PlanGapStopTone"/>, 2026-10-21), last in the Gap review section (Plan mode until 2026-11-23); the Timer tone picker's preview.</summary>
    PlanGapStopTone,

    /// <summary>A picker over the timer tones: what a code audit ends with (<see cref="Settings.AppSettingsData.CodeAuditStopTone"/>, 2026-10-21), last in the Code audit section; the Timer tone picker's preview.</summary>
    CodeAuditStopTone,

    /// <summary>A toggle: whether a turn offers the monitors' tools (<see cref="Settings.AppSettingsData.MonitorTools"/>, 2026-10-23, the monitors plan). The Monitors menu's one row on <c>/tools</c> › Home, after Shopping; Windows only.</summary>
    MonitorTools,

    /// <summary>A toggle: whether a turn offers the DuckDB tools (<see cref="Settings.AppSettingsData.DuckDbTools"/>, 2026-10-25). The DuckDB tab's first row; the eleven DuckDB fields last in the enum, as every newcomer.</summary>
    DuckDbTools,

    /// <summary>A picker: what the DuckDB tools may do — <c>read-only</c> / <c>read-write</c> (<see cref="Settings.AppSettingsData.DuckDbMode"/>).</summary>
    DuckDbMode,

    /// <summary>A checklist: the kinds of statement <c>duckdb_execute</c> may run under read-write (<see cref="Settings.AppSettingsData.DuckDbStatementsAllowed"/>).</summary>
    DuckDbStatementsAllowed,

    /// <summary>A checklist: which databases of <c>duckdb.json</c> this profile offers (<see cref="Settings.AppSettingsData.DuckDbDatabasesOffered"/>).</summary>
    DuckDbDatabasesOffered,

    /// <summary>A toggle: whether DuckDB files and data files in the working directory may be named by their paths (<see cref="Settings.AppSettingsData.DuckDbSandboxFiles"/>).</summary>
    DuckDbSandboxFiles,


    /// <summary>A toggle: whether <c>%</c> and part of a name lists the DuckDB databases too (<see cref="Settings.AppSettingsData.DuckDbPercentMention"/>).</summary>
    DuckDbPercentMention,

    /// <summary>Typed: how many rows a <c>duckdb_query</c> without <c>max_rows</c> returns, 1 to 100,000 (<see cref="Settings.AppSettingsData.DuckDbQueryMaxRows"/>).</summary>
    DuckDbQueryMaxRows,

    /// <summary>Typed: seconds a DuckDB tool's statement may run, 1 to 600 (<see cref="Settings.AppSettingsData.DuckDbQueryTimeoutSeconds"/>).</summary>
    DuckDbQueryTimeoutSeconds,



    /// <summary>
    /// A toggle: whether a turn keeps file checkpoints of what the file tools change (<see cref="Settings.AppSettingsData.FileCheckpoints"/>), for
    /// <c>/undo</c> and <c>/rewind … files</c>. The File menu's Checkpoints section, first (2026-10-28, the checkpoints plan); read at each turn.
    /// Last in the enum, as every newcomer.
    /// </summary>
    FileCheckpoints,

    /// <summary>Typed: days a file checkpoint is kept, 0 = never cleared by age (<see cref="Settings.AppSettingsData.FileCheckpointKeepDays"/>), read at the sweep (2026-10-28).</summary>
    FileCheckpointKeepDays,

    /// <summary>Typed: the MB one working folder's file checkpoints may hold (<see cref="Settings.AppSettingsData.FileCheckpointMaxMegabytes"/>), read per turn (2026-10-28).</summary>
    FileCheckpointMaxMegabytes,

    /// <summary>Typed: the largest file a checkpoint saves, in MB (<see cref="Settings.AppSettingsData.FileCheckpointLargestFileMegabytes"/>), read per turn (2026-10-28).</summary>
    FileCheckpointLargestFileMegabytes,

    /// <summary>
    /// Typed: the HTTPS address <c>/webui</c> offers first, <c>auto</c> (Tailscale Serve's, detected), <c>off</c> or an <c>https://host[:port]</c>
    /// (<see cref="Settings.AppSettingsData.WebUiHttpsAddress"/>). The Web UI tab under <see cref="WebUiReach"/> (2026-10-31, the user's ask); read
    /// when <c>/webui</c> opens, so neither refused mid-turn nor a restart.
    /// </summary>
    WebUiHttpsAddress,

    /// <summary>
    /// Toggle: the rules around the input line and the pane headings shade along the theme's gradient (<see cref="Settings.AppSettingsData.GradientRules"/>).
    /// The Interface tab under <see cref="ThemedExternalWindows"/> (2026-11-01, the user's looks pass); put in force at once by <see cref="SettingsMenu.SetToggleAsync"/>.
    /// Last in the enum, as every newcomer.
    /// </summary>
    GradientRules,

    /// <summary>
    /// Toggle: a dim line under each reply with its time, tokens, speed, tool calls and model (<see cref="Settings.AppSettingsData.ReplyFooter"/>).
    /// The Interface tab's Transcript run under <see cref="UserLineStyle"/> (2026-11-01, feature idea #4); read at each turn's end. Last in the enum.
    /// </summary>
    ReplyFooter,

    /// <summary>
    /// Toggle: ask GitHub for a new version at every launch (<see cref="Settings.AppSettingsData.CheckForUpdatesAtStart"/>, 2026-11-04, self-update). The Interface tab's first run, under <see cref="MemoryMode"/>'s line of app-wide behavior. Last in the enum.
    /// </summary>
    CheckForUpdatesAtStart,

    /// <summary>A checklist over <see cref="Web.BuiltInMetaSearch.EngineNames"/> (<see cref="Settings.AppSettingsData.WebMetasearchEngines"/>, 2026-11-06). First under the Web tab's Metasearch heading; read at the next search, no reconnect.</summary>
    WebMetasearchEngines,

    /// <summary>A picker over <see cref="Web.BuiltInMetaSearch.SafeSearchNames"/> (<see cref="Settings.AppSettingsData.WebMetasearchSafeSearch"/>, 2026-11-06). After <see cref="WebMetasearchEngines"/>; read at the next search, no reconnect.</summary>
    WebMetasearchSafeSearch,

    /// <summary>Typed, masked: a Brave Search API key, saved DPAPI-encrypted (<see cref="Settings.AppSettingsData.WebMetasearchBraveApiKey"/>, 2026-11-07, the user's ask); empty clears it. After <see cref="WebMetasearchSafeSearch"/>; read at the next search, no reconnect.</summary>
    WebMetasearchBraveApiKey,

    /// <summary>A toggle: whether a local model's load stops the others on this computer's GPU first (<see cref="Settings.AppSettingsData.LlmOneLocalModel"/>, 2026-11-10, the user's ask). On the Model tab under <see cref="LlmModel"/>, in the Connection run (it decides what a connect stops); no reconnect (read at each connect or load). Last in the enum until <see cref="DockerServerOneAtATime"/>.</summary>
    LlmOneLocalModel,

    /// <summary>A toggle: whether starting a chosen container stops the other chosen ones first (<see cref="Settings.AppSettingsData.DockerServerOneAtATime"/>, 2026-11-10, the user's ask). The Docker tab, after <see cref="DockerServerReadyTimeoutSeconds"/>, so <see cref="DockerServerStopOnExit"/> stays its last row; no reconnect (read at each switch). Last in the enum, as every newcomer.</summary>
    DockerServerOneAtATime,

    /// <summary>A toggle: whether the bound MIDI devices are listened to (<see cref="Settings.AppSettingsData.MidiInput"/>, 2026-11-12, the MIDI plan). The Interface tab's input-line run, after <see cref="EmojiPicker"/>; no reconnect (the board follows the save). Last in the enum until <see cref="VideoTools"/>.</summary>
    MidiInput,

    /// <summary>
    /// A toggle: whether a turn offers <c>play_video</c> and <c>video_control</c> (<see cref="Settings.AppSettingsData.VideoTools"/>, 2026-11-12, the
    /// video-files plan). The first row of <c>/tools</c> › Files › Video; its page carries the <c>plays in</c> button. No reconnect.
    /// </summary>
    VideoTools,

    /// <summary>A picker over <see cref="Viewer.VideoFilesPlayIn.Names"/> (<see cref="Settings.AppSettingsData.VideoFilesPlayIn"/>, 2026-11-12). After <see cref="VideoTools"/>; read at each play.</summary>
    VideoFilesPlayIn,

    /// <summary>
    /// A toggle: whether the Chat tab offers voice, 🎤 and 🔊 (<see cref="Settings.AppSettingsData.WebUiVoice"/>, 2026-11-13; shown as
    /// <i>Web UI › Voice</i> since 2026-11-20). The Web UI tab's
    /// Tabs run, right after <see cref="WebUiChatControls"/> (it extends the Chat tab; with the tab off, nothing loads for it, 2026-11-14). Reconnects
    /// both voice sessions (<see cref="SettingsMenu.IsWebVoiceField"/>, the Chat tab's row too), so refused under a reply. Last in the enum, as every newcomer.
    /// </summary>
    WebUiVoice,

    /// <summary>
    /// Typed: the minutes the embedded model may sit idle before it is unloaded, 0 (off) to 1440 (<see cref="Settings.AppSettingsData.EmbeddedIdleUnloadMinutes"/>,
    /// <c>EmbeddedLlm.EmbeddedIdleUnload</c>, 2026-11-16, plan lucid-roaming-lantern #44). The Embedded tab's row after <see cref="EmbeddedHfDownloadType"/>,
    /// which sits under the catalog by the user's ask; no reconnect (read at each arming), allowed mid-turn. Last in the enum, as every newcomer.
    /// </summary>
    EmbeddedIdleUnloadMinutes,

    /// <summary>
    /// A toggle: whether a code audit pass whose changes are all low keeps the clean streak (<see cref="Settings.AppSettingsData.CodeAuditLowKeepsStreak"/>,
    /// 2026-11-17, phase 3 of the gap and audit improvements). Under <see cref="CodeAuditCleanPasses"/>; read when an audit starts or resumes.
    /// </summary>
    CodeAuditLowKeepsStreak,

    /// <summary>
    /// A toggle: whether a confirming pass of a gap review or a code audit looks hardest at what the last change touched
    /// (<see cref="Settings.AppSettingsData.ConfirmFocusByChange"/>, 2026-11-18, Phase 3 item 3). One row for both; read when a review or an audit
    /// starts. Under <see cref="PlanGapCleanPasses"/> until 2026-11-23 (the user's ask), last on Automation since, under a heading of its own
    /// (Gap reviews and audits); on Plans between Code audit and the Ralph loop since 2026-12-05 (the user's order).
    /// </summary>
    ConfirmFocusByChange,

    /// <summary>
    /// Toggle: the dim 📚 sources line under a reply (<see cref="Settings.AppSettingsData.WebFooter"/>, 2026-11-21, the user's ask). The Chat
    /// tab's Transcript run right under <see cref="ReplyFooter"/>; read at each turn's end and each replay.
    /// </summary>
    WebFooter,

    /// <summary>
    /// Toggle: whether a saved session keeps an MCP tool's pictures (<see cref="Settings.AppSettingsData.McpKeepInSessions"/>, 2026-11-21,
    /// feature idea #31). <c>/mcp</c> › Options' third row, under Pictures; read at each save. Last in the enum, as every newcomer.
    /// </summary>
    McpKeepInSessions,

    /// <summary>
    /// Toggle: whether a repo's own <c>.agents/skills</c> and <c>.claude/skills</c> are read once trusted (<see cref="Settings.AppSettingsData.ProjectSkills"/>,
    /// 2026-11-23, feature idea #16, the user's name). <c>/skills</c> › Options, after <see cref="ExternalSkills"/> and before <see cref="ProjectFile"/>;
    /// read at each scan, no reconnect.
    /// </summary>
    ProjectSkills,

    /// <summary>
    /// Toggle: whether <c>ask_user</c> refuses the same questions with the same choices asked again in one turn after the user declined them
    /// (<see cref="Settings.AppSettingsData.AskRepeatGuard"/>, 2026-11-24, the ask_user plan's F, the user's name). <c>/tools</c> › Ask, under
    /// <see cref="AskUser"/>; read at each call, no reconnect.
    /// </summary>
    AskRepeatGuard,


    /// <summary>
    /// A toggle: whether this profile reads the global custom commands, <c>&lt;home&gt;\commands</c> (<see cref="Settings.AppSettingsData.GlobalCommands"/>,
    /// 2026-11-29, the user's ask, <see cref="GlobalSkills"/>' shape); off, it sees and writes only its own. The Options tab of <c>/commands</c>;
    /// no reconnect (read at each scan).
    /// </summary>
    GlobalCommands,

    /// <summary>
    /// A picker over <see cref="Timers.TimerCommandPriority.Names"/>: how a timer's prompt is sent when it ends
    /// (<see cref="Settings.AppSettingsData.TimerCommandPriority"/>, 2026-11-29, the user's ask). The Timers menu on <c>/tools</c> › Core, under
    /// Timed prompts; no reconnect (read when a prompt fires).
    /// </summary>
    TimerCommandPriority,

    /// <summary>
    /// A picker over <see cref="Timers.TimerLoopPriority.Names"/>: whether a timer's prompt waits for a run or pauses it
    /// (<see cref="Settings.AppSettingsData.TimerLoopPriority"/>, 2026-11-29, the user's pick). After <see cref="TimerCommandPriority"/>; no
    /// reconnect.
    /// </summary>
    TimerLoopPriority,

    /// <summary>
    /// A picker over the saved monitor setups (<see cref="Settings.AppSettingsData.MonitorProfileSetup"/>, 2026-11-30, saved setups): the one applied
    /// when this profile loads, <c>none</c> first. On <c>/tools</c> › Devices › Monitors under its own heading.
    /// </summary>
    MonitorProfileSetup,

    /// <summary>
    /// A toggle over <see cref="Settings.AppSettingsData.ToolsDisabled"/> (2026-11-30, the user's pick: who writes skills, all on one menu): on while
    /// <c>skill_editor</c> isn't switched off there, the same switch as its Space on the Offered tab; no property of its own. <c>/tools</c> › Core › Skills,
    /// under <see cref="AgentSkills"/>. Reflection and <c>/learn</c> write through their own editor whatever it says. Last in the enum, as every newcomer.
    /// </summary>
    SkillEditor,


    /// <summary><see cref="Settings.AppSettingsData.ShellIsolation"/> (2026-11-30, Tier 2): the isolation section's switch, its heading's first row.</summary>
    ShellIsolation,

    /// <summary><see cref="Settings.AppSettingsData.ShellIsolationNetwork"/> (2026-11-30): <c>none</c>, <c>internet</c>, <c>lan</c>, <c>both</c> or (Windows, 2026-12-24) <c>hosts</c>, a picker.</summary>
    ShellIsolationNetwork,

    /// <summary><see cref="Settings.AppSettingsData.ShellIsolationHosts"/> (2026-12-24): what <c>hosts</c> opens, a list. Windows only.</summary>
    ShellIsolationHosts,

    /// <summary><see cref="Settings.AppSettingsData.ShellIsolationReadFolders"/> (2026-11-30): the folders an isolated command may read, a list. Windows only.</summary>
    ShellIsolationReadFolders,

    /// <summary>
    /// A picker: the embedded server's KV cache, <c>fit 32k</c> to <c>fit 256k</c>, <c>16-bit</c>, <c>8-bit</c> or <c>4-bit</c>
    /// (<see cref="Settings.AppSettingsData.EmbeddedKvCache"/> and, for a <c>fit</c> row, <see cref="Settings.AppSettingsData.EmbeddedFitContext"/>;
    /// 2026-12-02, the user's pick). The Embedded tab's row after <see cref="EmbeddedContextSize"/>, under Context (GPU and memory until 2026-12-04); a change restarts the
    /// server. <i>Embedded fit target</i> had a row of its own until later that day (the user's call: it only means anything under <c>fit</c>).
    /// </summary>
    EmbeddedKvCache,

    /// <summary>
    /// A toggle: the embedded model's first-prompt warm-up (<see cref="Settings.AppSettingsData.EmbeddedWarmup"/>, 2026-12-02, the user's yes), the
    /// Embedded tab's row after <see cref="EmbeddedIdleUnloadMinutes"/>, under Server and models. No reconnect.
    /// </summary>
    EmbeddedWarmup,

    /// <summary>
    /// A checklist: what the shell police checks (2026-12-04, the user's ask), four rows switchable — <see cref="Settings.AppSettingsData.ShellPoliceProjectFile"/>,
    /// <see cref="Settings.AppSettingsData.ShellPoliceStrings"/>, <see cref="Settings.AppSettingsData.ShellPoliceDatabases"/> and
    /// <see cref="Settings.AppSettingsData.ShellPoliceAdmin"/> — and the one row "Outside and trusted paths" locked on. The Shell tab's row under
    /// <see cref="ShellPolice"/>, before <see cref="ShellPoliceForbiddenStrings"/>. Its value is the count (<c>all 5</c>, <c>4 of 5</c>), even while the
    /// police is off. No reconnect (read at each call).
    /// </summary>
    ShellPoliceJurisdiction,

    /// <summary>
    /// Shown only (2026-12-04, the user's ask): the running main model's layers llama.cpp left in system memory (<c>12 of 65</c>), read from its load
    /// line (<see cref="NeonSidekick.EmbeddedLlm.LayerSplit"/>); blank before a load. The Embedded tab's row under <see cref="EmbeddedGpuLayers"/>, hidden
    /// while <see cref="EmbeddedVramOnly"/> is on (<see cref="SettingsMenu.ShownTabFields"/>). No setting behind it: Enter and Space do nothing, and the
    /// search and the changed count skip it (<see cref="SettingsMenu.ShownOnly"/>).
    /// </summary>
    EmbeddedCpuLayers,

    /// <summary>A toggle: whether the draft row shows the clear button while there is a draft (<see cref="Settings.AppSettingsData.ClearButton"/>). The Interface tab's Input run, right under <see cref="EmojiPicker"/> (2026-12-05, the user's ask); no reconnect (read at each draw).</summary>
    ClearButton,

    /// <summary>A toggle: whether the empty input row shows its dim ghost text (<see cref="Settings.AppSettingsData.InputGhost"/>). The Interface tab's Input run, right above <see cref="ClearButton"/> (2026-12-14, the user's ask and name); no reconnect (read at each draw).</summary>
    InputGhost,

    /// <summary>Typed: the replies a <c>/botchat</c> ends after with no <c>--turns</c>, 0 (none) to 1000 (<see cref="Settings.AppSettingsData.BotChatMaxTurns"/>). The Botchat tab's Pace run, after the reading pause (2026-12-05, feature idea #38's limits); no reconnect (read at the chat's start).</summary>
    BotChatMaxTurns,

    /// <summary>A toggle: whether a turn offers the Hugging Face tools (<see cref="Settings.AppSettingsData.HuggingFaceTools"/>, 2026-12-05). The HuggingFace tab of <c>/tools</c> › Apps, first.</summary>
    HuggingFaceTools,

    /// <summary>Typed, masked: a Hugging Face access token, saved encrypted (<see cref="Settings.AppSettingsData.HuggingFaceApiKey"/>, 2026-12-05); empty clears it.</summary>
    HuggingFaceApiKey,

    /// <summary>
    /// A toggle: whether a model's foreground command streams its output into the transcript, folded when it ends
    /// (<see cref="Settings.AppSettingsData.TranscriptCommandOutput"/>, 2026-12-06, the user's ask). The Interface tab's transcript rows under
    /// <see cref="LlmShowThinking"/>; no reconnect (read at each run). Last in the enum, as every newcomer.
    /// </summary>
    TranscriptCommandOutput,

    /// <summary>
    /// A toggle: whether a model the card table knows gets its card's sampling for the mode in force
    /// (<see cref="Settings.AppSettingsData.LlmSamplingCards"/>, 2026-12-07, the user's pick). Local › Common, after
    /// <see cref="LlmSampling"/> (the Hugging Face sampling switch between them was retired 2026-12-11); no reconnect (the settings pass resolves the sampling again). Last in the enum, as every newcomer.
    /// </summary>
    LlmSamplingCards,

    /// <summary>
    /// A picker over <see cref="Sessions.SessionTabTitle.Names"/>: what the terminal tab's title names (<see cref="Settings.AppSettingsData.SessionTabTitle"/>,
    /// 2026-12-07, the user's ask). The Sessions tab under Titles, after <see cref="SessionShowName"/>; no reconnect (read as the pane ticks). Last in the enum, as every newcomer.
    /// </summary>
    SessionTabTitle,

    /// <summary>
    /// Typed: the most characters a plan should take, 10,000 to 80,000 (<see cref="Settings.AppSettingsData.PlanSizeLimit"/>, 2026-12-08, the user's ask
    /// and mockup). First on Agents › Plans, under a Plan heading of its own; no reconnect (read at each turn and pass). Last in the enum, as every newcomer.
    /// </summary>
    PlanSizeLimit,

    /// <summary>A toggle: whether the Gemini API is offered as a server (<see cref="Settings.AppSettingsData.HostedApis"/>' <c>gemini</c> entry). Frontier › Gemini's first row (2026-12-11, the hosted-providers plan); a reconnect.</summary>
    GeminiApi,

    /// <summary>Typed, masked: the Gemini API key, saved encrypted in <see cref="Settings.AppSettingsData.HostedApis"/>; empty clears it, a first key switches the provider on. Under the switch (2026-12-11); a reconnect.</summary>
    GeminiApiKey,

    /// <summary>A toggle: whether OpenRouter is offered as a server (<see cref="Settings.AppSettingsData.HostedApis"/>' <c>openrouter</c> entry). Frontier › OpenRouter's first row (2026-12-11, the hosted-providers plan); a reconnect.</summary>
    OpenRouterApi,

    /// <summary>Typed, masked: the OpenRouter API key, saved encrypted in <see cref="Settings.AppSettingsData.HostedApis"/>; empty clears it, a first key switches the provider on. Under the switch (2026-12-11); a reconnect.</summary>
    OpenRouterApiKey,

    /// <summary>
    /// A picker: the profile a reflection runs on (<see cref="Settings.AppSettingsData.ReflectionProfile"/>, 2026-12-11, the user's ask), this profile
    /// or another, avatars first. <c>/skills</c> › Reflection under Where it runs; no reconnect (read at each reflection).
    /// </summary>
    ReflectionProfile,

    /// <summary>
    /// A toggle over <see cref="Settings.AppSettingsData.ToolsDisabled"/> (2026-12-13, the user's pick: <c>command_editor</c>, on by default), the
    /// <see cref="SkillEditor"/> row's twin under it: on while <c>command_editor</c> isn't switched off there; no property of its own. Unlike Skill
    /// editor it doesn't need Agent skills.
    /// </summary>
    CommandEditor,

    /// <summary>
    /// Typed: the program <c>/code</c> opens a folder or file with, or empty for VS Code (<see cref="Settings.AppSettingsData.CodeEditor"/>,
    /// 2026-12-13, the user's ask), under <see cref="DraftEditor"/> in the File tab's Outside apps. Last in the enum, as every newcomer.
    /// </summary>
    CodeEditor,

    /// <summary>
    /// A toggle: whether <c>@</c> and part of a name lists the working directory's files on the chat line (<see cref="Settings.AppSettingsData.FileAtMention"/>,
    /// 2026-12-28, the user's ask: the one mention with no off switch). The Mentions tab's first row; no reconnect (read at each keystroke). Last in the enum, as every newcomer.
    /// </summary>
    FileAtMention,
}

/// <summary>The tabs of <c>/settings</c> on the pane, in strip order (Chat, Model, Sessions, Web UI, TTS, STT, Layout, Embedded, Endpoints, Docker, Common, Anthropic, OpenAI, Gemini, OpenRouter, Advisors, Plans, Botchat since 2026-12-18 — Self-hosted renamed Endpoints, Common after Docker, the user's asks; the same with Self-hosted and no Common since 2026-12-12 — Botchat the Agents group's third tab, the LLM tab renamed Model, the user's asks; the same with Botchat a root tab after Agents since 2026-12-07, the user's ask; Chat, LLM, Sessions, Web UI, Botchat, TTS, STT, Layout, Embedded, Self-hosted, Docker, Anthropic, OpenAI, Advisors, Plans since 2026-12-06 — Client, Local, Frontier and Agents, the user's asks; Chat, Sessions, Web UI, Botchat, TTS, STT, Layout, LLM, Self-hosted, Embedded, Docker, Anthropic, OpenAI, Advisors, Plans since 2026-12-05 — TTS, STT and Layout under Client, Common renamed LLM, the user's asks; Chat, Sessions, Web UI, Botchat, Common, Self-hosted, Embedded, Docker, Anthropic, OpenAI, Advisors, Plans (Automation until 2026-12-05), TTS, STT, Toolbars since later on 2026-12-04 — Http renamed Self-hosted, and back ahead of Embedded after part of a day behind it, the user's asks; with Http before Embedded since 2026-11-29 — Toolbars a root tab last and Web UI before Botchat, the user's asks; Chat, Sessions, Botchat, Common, Http, Embedded, Docker, Anthropic, OpenAI, TTS, STT, Advisors — General renamed Chat and Sessions and Botchat moved beside it under the Client group, the user's call, later on 2026-10-10; General, Common, Http, Embedded, Docker, Anthropic, OpenAI, TTS, STT, Sessions, Botchat, Advisors — the Model tab split in two, Common and Http, the user's call, 2026-10-10; General, LLM, Embedded, Docker, Anthropic, OpenAI, TTS, STT, Sessions, Botchat — LLM second, the user's order, 2026-10-04; General, Embedded, Docker, Claude, OpenAI, LLM, TTS, STT, Sessions, Botchat — the Claude and OpenAI tabs after Docker, the user's place, 2026-10-03; General, Embedded, LLM, TTS, STT, Sessions, Botchat — the user's order, 2026-09-29; Sessions right after General — the user's order, 2026-09-18 — until then; STT last since 2026-09-19, when the Ask, Files and Web tabs moved to <c>/tools</c> — <see cref="SettingsMenu.ToolsTabFields"/> — and, later that day, the Skills tab to <c>/skills</c> as its Options tab — <see cref="SettingsMenu.SkillsTabFields"/>); the value is the index into <see cref="SettingsMenu.TabTitles"/> and <see cref="SettingsMenu.TabFields"/>.</summary>
public enum SettingsTab
{
    /// <summary>
    /// The profile, the input line, the transcript, the screen and the outside apps: what the chat itself looks and behaves like.
    /// "General" until 2026-10-10, renamed Chat (the user's call: "General" said nothing) and made the first tab of the Client group,
    /// Sessions and Botchat beside it (<see cref="SettingsMenu.ClientTabTitle"/>). Interface since 2026-12-28 (the user's pick): with the folds and
    /// the diffs off <c>/tools</c> › Core › Options it is more than the chat, and "Chat" is the Web UI's tab too.
    /// </summary>
    Interface,

    /// <summary>
    /// The LLM rows every server reads, whatever its kind: the URL and model, the reasoning, the tools and limits, the context, the
    /// pictures and verbs. "LLM" until 2026-10-10, when its six rows only an OpenAI-compatible HTTP server reads went to
    /// <see cref="Http"/> (the user's call: the Anthropic API, the OpenAI API and the Claude Code server never read them). Second
    /// since 2026-10-04 (the user's order: General, LLM, Embedded…); sixth from 2026-10-03 (the Claude and OpenAI tabs before it),
    /// fourth from 2026-10-02, third from 2026-09-19 (the skills' rows sat between, 2026-09-18 until then). "Common" from 2026-10-10 until
    /// 2026-12-05, LLM again since (the user's ask); the first of Servers, after Client's Layout, until 2026-12-06, when it became Client's second,
    /// after Chat (the user's change of mind: no Common tab, the Servers group split into Local and Frontier).
    /// </summary>
    Llm,

    /// <summary>The session store's rows (2026-09-18): second, under Client after Chat, since 2026-10-10 (the user's order); after STT from 2026-09-29 (the user's order; second from later on 2026-09-18, last that morning).</summary>
    Sessions,

    /// <summary>The Web UI's rows (2026-10-14, the user's ask: a Web UI tab under Client, after Botchat; between Sessions and Botchat since 2026-11-29, the user's ask; before TTS since Botchat left Client, 2026-12-07) in three runs since 2026-10-16 (the user's ask): Server (the switch, the port and the reach), Guardrails (commands, connection notes) and Tabs (the theme and each tab's switch).</summary>
    WebUi,

    /// <summary>The speech-output rows: under Voice with STT from 2026-10-10, under Client after Botchat since 2026-12-05 (the user's ask: the Voice group gone, TTS and STT two tabs); after Web UI since Botchat left Client (2026-12-07).</summary>
    Tts,

    /// <summary>The voice rows, last since 2026-09-19 (Ask, Files and Web after it until then) until the Sessions and Botchat tabs came after them; before Advisors since Sessions and Botchat moved under Client (2026-10-10); last again since later that day (Advisors before Voice, the user's order), until Toolbars came after it (2026-11-29); under Client after TTS since 2026-12-05 (the user's ask).</summary>
    Stt,

    /// <summary>
    /// The bars under the input line (2026-11-21, the user's ask: off the Chat tab, which had grown long, onto a tab of its own last
    /// under Client, after Web UI): Hints bar, Status bar, Tool bar, Performance bar and Home bar under Bars, then Toolbar order under
    /// Order (the user's headings), the Chat tab's Tool bars run as it was. A root tab of its own since 2026-11-29 (the user's ask and pick:
    /// last, after Voice), so the arrows reach it after STT. <c>Toolbars</c> until 2026-12-05, when it took Chat's Layout rows (Show header,
    /// Working directory in header, Menus max height) and the name Layout (the user's pick), Header, Menus, Bars and Order in screen order.
    /// Under Client after STT since later on 2026-12-05 (the user's ask), the root strip down to four.
    /// </summary>
    Layout,

    /// <summary>
    /// What <c>@</c>, <c>#</c>, <c>$</c>, <c>^</c>, <c>*</c> and <c>%</c> list on the input line (2026-12-28, the user's ask: "We want people to be able to
    /// turn these off if they get in the way"): eleven rows off <c>/tools</c>' File, UNC, ComfyUI, Options and database menus and <c>/skills</c>'
    /// Options, and the new <see cref="SettingsField.FileAtMention"/>. The last of Client.
    /// </summary>
    Mentions,

    /// <summary>
    /// The embedded model's rows (2026-09-29): the <c>Embedded servers enabled</c> switch, the catalog door, the backend, the
    /// context size, the GPU layers, the vision switch and the MTP switch — after <see cref="SelfHosted"/> (Http until 2026-12-04; ahead of it
    /// for part of that day, then back, the user's change of mind); third since 2026-10-04 (LLM before it, the user's order),
    /// second from later on 2026-09-29 (the user's order: General, Embedded, LLM, TTS, STT, Sessions, Botchat); after STT until then,
    /// where the Anthropic API's tab had stood. The first of Local (Embedded · Endpoints · Docker · Common) since 2026-12-06 (the user's ask).
    /// </summary>
    Embedded,

    /// <summary>
    /// The saved OpenAI-compatible servers the app connects to by address and never starts, on this PC or another, with their names and keys
    /// (2026-10-10, the user's call, out of the Model tab; the scan setting first until 2026-12-11). What every local server reads (the thinking sent
    /// back, the estimate, the sampling) sat here until 2026-12-18 (<see cref="LocalCommon"/>). Titled "Endpoints" since that day (the user's pick: embedded
    /// models and Docker containers are self-hosted too). "Http", not "Local" (the user's pick) until 2026-12-04, then
    /// "Self-hosted" (the user's pick: the servers you run). Right after <see cref="Llm"/>, ahead of <see cref="Embedded"/> (later on
    /// 2026-12-04, the user's change of mind: <c>Common │ Self-hosted · Embedded · Docker │ Anthropic · OpenAI</c>); after Embedded for part of that day. Local's second, after Embedded, since 2026-12-06 (the user's ask: Embedded first again).
    /// </summary>
    SelfHosted,

    /// <summary>The Docker servers' rows (2026-10-02, the user's ask: a Docker tab next to Embedded): the switch, the containers, the three waits and the exit stop.</summary>
    Docker,

    /// <summary>
    /// What every local server reads, embedded, endpoint or Docker (2026-12-18, the user's ask): the thinking sent back, the thinking estimate, the
    /// <c>/sampling</c> door and the cards' switch, off <see cref="SelfHosted"/>, whose name said they were its own. Local's last. The Anthropic API, the
    /// OpenAI API and the Claude Code server have clients of their own that never read them.
    /// </summary>
    LocalCommon,

    /// <summary>
    /// The Claude servers' rows (2026-10-03, the user's ask: off <c>/tools</c>' ClaudeCode tab, which kept <c>/claude</c>'s and the
    /// advisor's): the Claude Code server's switch, <c>/claude</c>'s executable, permissions, model and effort (2026-10-10, the user's call:
    /// the advisor tool retired and that tab gone), then the Anthropic API's switch, key, output cap and prompt caching (the Claude Code
    /// server last until 2026-10-10, the user's call). "Claude" until 2026-10-04 (the user's call: Anthropic, so it no longer shares a
    /// name with <c>/tools</c>' tab). Since later on 2026-10-10 the executable leads, under its own heading (both the server and
    /// <c>/claude</c> read it), then the server's switch, <c>/claude</c>'s three and the Anthropic API's four, each run headed
    /// (<see cref="SettingsMenu.TabSections"/>, the user's ask). The first of Frontier since 2026-12-06 (the user's ask).
    /// </summary>
    Anthropic,

    /// <summary>The OpenAI API's rows (2026-10-03, the user's ask): the switch, the key, the output cap, the organization and the project. Under Frontier after Anthropic since 2026-12-06 (the user's ask).</summary>
    OpenAI,

    /// <summary>The Gemini API's rows (2026-12-11, the hosted-providers plan, the user's call: one Frontier tab per provider, Gemini before OpenRouter): the switch and the key.</summary>
    Gemini,

    /// <summary>OpenRouter's rows (2026-12-11, the hosted-providers plan): the switch and the key. Frontier's last.</summary>
    OpenRouter,

    /// <summary>The profile advisors' rows (2026-10-10, the user's ask: a tab of its own under <c>/settings</c>, after Botchat; after STT once Sessions and Botchat moved under Client, later that day; after OpenAI and before TTS later still, the user's order): the switch, the list, then how a call goes. The first of Agents since 2026-12-06 (the user's ask).</summary>
    Advisors,

    /// <summary>
    /// The jobs the model runs pass after pass (2026-10-21, the user's ask and name, between Advisors and Voice): plan mode's gap review,
    /// the Ralph loop and code audits, each section as it stood on <see cref="Llm"/> (Common then) until then. "Workflows" was the first pick, dropped
    /// the same day: it already names ComfyUI's workflows (<c>/tools</c> › Apps › ComfyUI's Workflows section). Plans since 2026-12-05 (the user's
    /// pick, after Code and Loops: all three are about plans, reviewing one, auditing what was built, carrying one out); Automation until then.
    /// Under Agents after Advisors since 2026-12-06 (the user's ask).
    /// </summary>
    Plans,

    /// <summary>
    /// The <c>/botchat</c> rows (2026-09-25, the user's ask: a Botchat tab on <c>/settings</c>): a plain root tab after Agents, last, since 2026-12-07
    /// (the user's ask: off Client, the enum's end so the arrows reach it after Plans); fifth under Client after Web UI from 2026-11-29 (the user's
    /// ask; third after Sessions from 2026-10-10, the user's order); after Sessions on the root strip until then (a Claude tab followed it on
    /// 2026-09-27 until later that day, when its rows moved to <c>/tools</c>' ClaudeCode tab, the user's call; <c>/claude</c>'s four came back to the
    /// Anthropic tab on 2026-10-10).
    /// </summary>
    BotChat,
}

/// <summary>What <see cref="SettingsMenu.ShowAsync"/> changed, so the screen rebuilds only what depends on it.</summary>
[Flags]
public enum SettingsChanges
{
    None = 0,
    Llm = 1,
    Tts = 2,
    Voice = 4,

    /// <summary>Another profile was loaded: everything may differ, and the screen rebinds memory and persona too.</summary>
    Profile = 8,

    /// <summary>
    /// <see cref="SettingsField.LlmOfferTools"/> was flipped: the history's shape depends on it (off, its
    /// tool messages would keep a template that has no tool role failing; on, the opening calls seed
    /// only at the first turn), so the screen clears the conversation. No reconnect.
    /// </summary>
    Conversation = 16,

    /// <summary><see cref="SettingsField.McpServers"/> was flipped: the screen connects or disconnects the MCP servers (2026-09-20). Set by the pane-less flat list of <c>/settings</c> and by <c>/mcp</c>' Options tab.</summary>
    Mcp = 32,

    /// <summary>
    /// <see cref="SettingsField.Theme"/> was changed to another theme (2026-09-23): the screen is drawn again in the new colours, since what
    /// is already drawn keeps the old ones — the conversation kept and replayed since 2026-11-16 (the user's call), a fresh session before
    /// that. Not a reset of a turn's tail. No reconnect.
    /// </summary>
    Theme = 64,

    /// <summary>One of the Web UI's rows changed (2026-10-14): the screen starts, stops or restarts the server for the settings now saved.</summary>
    WebUi = 128,
}

/// <summary>
/// The <c>/settings</c> and <c>/model</c> screens and every other picker: a list in the bottom pane
/// (<see cref="MenuPane"/>: <c>/settings</c> is one level — its rows under the Client / Local / Frontier / Agents
/// groups' tabs (2026-12-06) of <see cref="TabFields"/>, the strip and keys the info pane's — a row's picker or typed
/// edit a second, ESC backs out one level, the notices on the pane's status line) — or, on a
/// console without the pane, a themed <see cref="SelectionPrompt{T}"/> over
/// <see cref="PromptResult{T}"/> at the flow end (one flat list: tabs are a pane thing) with the
/// fields edited on the <see cref="InputLine"/> and the notices in the transcript. One flow, two
/// hosts (<see cref="PickSettingAsync"/>, <see cref="PickAsync"/>, <see cref="EditTextAsync"/>,
/// <see cref="Sink"/>); every accepted change one <see cref="AppSettings.Update"/>.
///
/// <para>The menu is rebuilt from <see cref="AppSettings.Current"/> every time it is shown, never
/// from a snapshot captured earlier.</para>
///
/// <para>A field that a variable or flag overrides for this launch is labelled so, and saving it
/// says the override still wins. The model list is never empty: the current id is always offered,
/// so a server that lists nothing (or wants a key) still lets the user type one.</para>
/// </summary>
internal sealed partial class SettingsMenu
{
    // The labels and the key hints: the pane shows the label as its title and the keys in its hint
    // row; the prompt host joins them (PromptTitle). Every pane's title leads with its glyph since
    // later on 2026-09-21 (the user's ask; the toolbar's where the pane has one), so the crumbs
    // (Breadcrumb) carry it too. Pinned.
    public const string Title = ChatScreen.SettingsToolGlyph + " Settings";
    public const string TitleKeys = "Enter = edit · Esc = close";

    /// <summary>The settings list's hint on the pane, where the rows sit under tabs.</summary>
    public const string TabKeys = "Enter = edit · Space = on/off · ←/→ = tabs · Esc = close";   // Space since 2026-10-04

    /// <summary>The hint row of <c>/settings</c>' own tabs (2026-10-04): <see cref="TabKeys"/> and the search a typed letter starts. Pinned.</summary>
    public const string SettingsTabKeys = "Enter = edit · Space = on/off · type = search · ←/→ = tabs · Esc = close";

    /// <summary>The Web UI tab's hint while <see cref="WebUiPane"/> is there (2026-12-18, the user's ask): Alt+W, since a letter alone starts the search. Pinned.</summary>
    public const string WebUiTabKeys = "Enter = edit · Space = on/off · Alt + w sign-in links · type = search · ←/→ = tabs · Esc = close";

    /// <summary>The Web UI tab's key to the <c>/webui</c> pane (2026-12-18), Ctrl+Alt+W's letter. Pinned.</summary>
    public const char WebUiPaneKey = 'w';
    public const string EditKeys = "Enter = save · Esc = back";

    /// <summary>The Model avatar and User avatar rows' value while there is none (2026-10-10). Pinned.</summary>
    public const string NoAvatarLabel = "(none)";
    public const string PickKeys = "Enter = choose · Esc = back";

    /// <summary>The hint of a picker with a <c>(none)</c> row (<c>TTS voice 2</c>): Backspace moves the cursor to it.</summary>
    public const string NoneKeys = "Enter = choose · Backspace = none · Esc = back";
    public const string SwitchKeys = "Enter = switch · + = add a profile · a–z = jump · Esc = back";
    public const string KeepKeys = "Enter = choose · Esc = keep";

    /// <summary>The model picker's hint on the pane (2026-10-03, the user's ask): <see cref="KeepKeys"/> with the type-to-filter. Pinned.</summary>
    public const string ModelKeys = "Enter = choose · " + MenuFilter.TypeAndKeepKeys;

    /// <summary>
    /// The theme pickers' hints (2026-10-03, the user's ask): <see cref="KeepKeys"/> and <see cref="PickKeys"/> with the letter
    /// jump (<see cref="MenuPage.JumpNames"/>).
    /// </summary>
    public const string ThemeKeepKeys = "Enter = choose · → = edit · Del = delete · a–z = jump · Esc = keep";   // → and Del since 2026-11-20, the user's picks

    /// <summary>The bare <c>/theme</c> list without the pane (2026-11-20): no buttons there, and the plain prompt has no letter jump (#44, #53).</summary>
    public const string ThemePlainKeepKeys = "Enter = choose · Esc = keep";
    public const string ThemePickKeys = "Enter = choose · a–z = jump · Esc = back";

    /// <summary>The yes/no pane's hint (<see cref="ConfirmAsync"/>). Pinned.</summary>
    public const string ConfirmKeys = "y / n = pick · Enter = choose · Esc = no";

    /// <summary>The yes/no pane's rows, <c>No</c> first — the row the cursor opens on. Pinned.</summary>
    public static readonly IReadOnlyList<string> ConfirmRows = ["No", "Yes"];

    /// <summary>The yes/no pane's <see cref="MenuPage.Hotkeys"/>: <c>n</c> moves the cursor to <c>No</c>, <c>y</c> to <c>Yes</c> (Enter still picks). Pinned.</summary>
    public static readonly IReadOnlyDictionary<char, int> ConfirmHotkeys = new Dictionary<char, int> { ['n'] = 0, ['y'] = 1 };

    /// <summary>
    /// The unsaved-changes question's title (2026-11-26, the user's ask: leaving the ComfyUI workflow Edit, the theme editor or a
    /// connection wizard's edit dropped the changes with no question, or with only a yes/no): the saved name, quoted.
    /// </summary>
    public static string LeaveQuestion(string name) => $"Unsaved changes to '{name}'.";

    /// <summary>
    /// The unsaved-changes question's rows (2026-11-26, the user's picks: the usual Save / Don't Save / Cancel, worded Keep editing,
    /// Save, Discard): Keep editing first, the row the cursor opens on and Esc's answer, so Esc, Esc never loses anything.
    /// </summary>
    public static readonly IReadOnlyList<string> LeaveRows = ["Keep editing", "Save", "Discard"];

    /// <summary>The unsaved-changes question's hint (2026-11-26): no hotkeys, the user's pick, so a stray letter answers nothing.</summary>
    public const string LeaveKeys = "Enter = choose · Esc = keep editing";

    /// <summary>
    /// A new entry's Cancel (2026-11-26, the user's ask): a yes/no, since there's nothing saved to keep. <paramref name="noun"/> is the
    /// word the wizard already names its entry by (connection, database, share, computer, domain, workflow).
    /// </summary>
    public static string NewDiscardQuestion(string noun) => $"Cancel the new {noun} and lose it?";

    /// <summary>The unsaved-changes question's answers (<see cref="AskLeaveAsync"/>).</summary>
    internal enum LeaveChoice { KeepEditing, Save, Discard }

    /// <summary>The status line for a settings row that cannot change while a reply runs (a reconnect, the profile, the sandbox, the tools flip). Pinned.</summary>
    public const string NotWhileReplyRunsNotice = "(not while a reply runs)";

    /// <summary>
    /// The status line when the reply a pane was opened under ends with the pane still open (2026-10-12, the user's ask): the rows
    /// <see cref="NotWhileReplyRunsNotice"/> held back are open now, in the same pane; what they change is carried out as the pane closes. Pinned.
    /// </summary>
    public const string ReplyEndedNotice = "(the reply ended: every row is open now)";
    public const string ModelTitle = "🤖 Model";

    /// <summary>The <c>/reasoning</c> picker's label; ESC keeps the level in use. The settings row's level is <see cref="Breadcrumb"/> over <see cref="FieldName"/>.</summary>
    public const string ReasoningTitle = "💭 Reasoning";

    /// <summary>The title of <c>/theme</c>'s picker (2026-09-23); the abacus since 2026-10-04, the toolbar's Themes glyph (the palette until then, ComfyUI's too). Pinned.</summary>
    public const string ThemeTitle = "🧮 Theme";

    /// <summary>What <c>/theme &lt;name&gt;</c> answers to a word that is not one of <see cref="ThemeName.Names"/>. Pinned.</summary>
    public static string ThemeNameError(string name) => ThemeNameError(name, ThemeName.Names);

    /// <summary>As <see cref="ThemeNameError(string)"/> over <paramref name="names"/>, the built-ins and the user's themes (2026-10-01).</summary>
    public static string ThemeNameError(string name, IReadOnlyList<string> names) =>
        $"No theme named \"{name}\". /theme takes " + string.Join(", ", names.Take(names.Count - 1)) + " or " + names[^1] + ", or nothing to pick from a list.";

    /// <summary>What <c>/theme</c> says when the theme picked is the one already in force: nothing is cleared. Pinned.</summary>
    public static string ThemeAlreadyNotice(string name) => $"Theme: {name} (already in force)";

    /// <summary>What <c>/reasoning &lt;level&gt;</c> answers to a word that is not one of <see cref="Llm.ReasoningLevel.Levels"/>. Pinned.</summary>
    public static readonly string ReasoningLevelError = "/reasoning takes " + string.Join(", ", Llm.ReasoningLevel.Levels[..^1]) + " or " + Llm.ReasoningLevel.Levels[^1] + ", or nothing to pick from a list.";
    public const string MenusNeedTerminalError = "Menus need an interactive ANSI terminal; edit profile.json instead.";
    public const string NoUrlError = "No LLM server. Set the LLM URL in /settings first.";
    public const string NoModelsListedError = "The server lists no models; use /model <id>.";
    public const string UnchangedNotice = "unchanged";
    public const string TtsSpeedRangeError = "must be a speed multiplier between 0.5 and 2";
    public const string TtsVoiceMixRangeError = "must be a whole number from 0 to 100 percent (the primary voice's share)";
    public const string SttInterruptEchoGuardRangeError = "must be a whole number from 50 to 100 percent (100 = only the exact phrase counts as an echo)";
    public const string SttInterruptConfirmRangeError = "must be a whole number of milliseconds from 0 to 2000";
    public const string ContextLengthRangeError = "must be 0 (the server's figure) or a whole number of tokens";
    public const string PushToTalkKeyError = "must be one of F1–F8, Insert, Home, End, PageUp or PageDown";

    /// <summary>How the menu shows <see cref="AppSettingsData.LlmContextLength"/> at 0: the server's figure is used.</summary>
    public const string DetectedContextLengthLabel = "(from the server)";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.ReflectionMinToolCalls"/>. Pinned.</summary>
    public static readonly string ReflectionMinToolCallsRangeError = "must be " + AppSettingsData.MinReflectionMinToolCalls.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxReflectionMinToolCalls.ToString(CultureInfo.InvariantCulture) + " tool calls";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.ReflectionCooldownMinutes"/>. Pinned.</summary>
    public static readonly string ReflectionCooldownMinutesRangeError = "must be 0 (off) or 1 to " + AppSettingsData.MaxReflectionCooldownMinutes.ToString(CultureInfo.InvariantCulture) + " minutes";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.EmbeddedIdleUnloadMinutes"/> (2026-11-16, #44). Pinned.</summary>
    public static readonly string EmbeddedIdleUnloadMinutesRangeError = "must be 0 (off) or 1 to " + AppSettingsData.MaxEmbeddedIdleUnloadMinutes.ToString(CultureInfo.InvariantCulture) + " minutes";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.ReflectionMaxRequests"/>. Pinned.</summary>
    public static readonly string ReflectionMaxRequestsRangeError = "must be " + AppSettingsData.MinReflectionMaxRequests.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxReflectionMaxRequests.ToString(CultureInfo.InvariantCulture) + " requests";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.ReflectionWindow"/>. Pinned.</summary>
    public static readonly string ReflectionWindowRangeError = "must be " + AppSettingsData.MinReflectionWindow.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxReflectionWindow.ToString(CultureInfo.InvariantCulture) + " turns";

    /// <summary>How the menu shows a 0 <see cref="SettingsField.LlmPictureKeep"/> or <see cref="SettingsField.LlmPictureMegabytes"/> (2026-10-03). Pinned.</summary>
    public const string NoCapLabel = "no cap";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.LlmPictureKeep"/> (2026-10-03). Pinned.</summary>
    public static readonly string LlmPictureKeepRangeError =
        "must be " + AppSettingsData.MinLlmPictureKeep.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxLlmPictureKeep.ToString(CultureInfo.InvariantCulture) + " pictures (0 = no cap)";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.LlmPictureMegabytes"/> (2026-10-03). Pinned.</summary>
    public static readonly string LlmPictureMegabytesRangeError =
        "must be " + AppSettingsData.MinLlmPictureMegabytes.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxLlmPictureMegabytes.ToString(CultureInfo.InvariantCulture) + " MB (0 = no cap)";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.LlmCompactKeepRecent"/>. Pinned.</summary>
    public static readonly string LlmCompactKeepRecentRangeError = "must be 0 to " + Llm.ConversationHistory.DefaultMaxTurns.ToString(CultureInfo.InvariantCulture) + " turns";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.LlmAutoCompactPercent"/>. Pinned.</summary>
    public const string LlmAutoCompactPercentRangeError = "must be off or 50 to 99 percent";   // 2026-12-09 (Item #22): 0 (off) or 1 to 100 until then

    /// <summary>The typed edit's error for <see cref="SettingsField.LlmAutoCompactPercent"/>, naming the value kept (the edit's and <c>/compact auto</c>'s, 2026-12-09). Pinned.</summary>
    public static string AutoCompactRangeError(AppSettingsData saved) =>
        $"{FieldName(SettingsField.LlmAutoCompactPercent)} {LlmAutoCompactPercentRangeError}; keeping {EditableValue(SettingsField.LlmAutoCompactPercent, saved)}.";

    /// <summary>The highest fixed <see cref="SettingsField.LlmMaxTurns"/>.</summary>
    public const int LlmMaxTurnsLimit = 500;

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.LlmMaxTurns"/>. Pinned.</summary>
    public static readonly string LlmMaxTurnsRangeError = "must be " + LlmMaxTurnsAutoLabel + " (0) or 1 to " + LlmMaxTurnsLimit.ToString(CultureInfo.InvariantCulture) + " turns";

    /// <summary>How the menu shows <see cref="AppSettingsData.LlmMaxTurns"/> at 0, and the word its edit accepts for it.</summary>
    public const string LlmMaxTurnsAutoLabel = "auto";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.BotChatNonTtsDelaySeconds"/>. Pinned.</summary>
    public static readonly string BotChatNonTtsDelayRangeError = "must be 0 (off) or 1 to " + AppSettingsData.MaxBotChatNonTtsDelaySeconds.ToString(CultureInfo.InvariantCulture) + " seconds";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.BotChatMaxTurns"/> (2026-12-05). Pinned.</summary>
    public static readonly string BotChatMaxTurnsRangeError = "must be 0 (none) or 1 to " + AppSettingsData.MaxBotChatMaxTurns.ToString(CultureInfo.InvariantCulture);

    /// <summary><see cref="SettingsField.BotChatMaxTurns"/>'s shown value at 0 (2026-12-05). Pinned.</summary>
    public const string BotChatNoLimitLabel = "none";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.LlmRequestTimeoutSeconds"/> / <see cref="SettingsField.LlmTurnTimeoutSeconds"/>: each field its own ceiling. Pinned.</summary>
    public static readonly string LlmRequestTimeoutRangeError = TimeoutRangeError(Llm.LlmTimeouts.MaxRequestSeconds);
    public static readonly string LlmTurnTimeoutRangeError = TimeoutRangeError(Llm.LlmTimeouts.MaxTurnSeconds);

    private static string TimeoutRangeError(double max) =>
        "must be more than 0 and at most " + max.ToString(CultureInfo.InvariantCulture) + " seconds";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.PlanGapPasses"/> (2026-10-13). Pinned.</summary>
    public static readonly string PlanGapPassesRangeError =
        "must be " + AppSettingsData.MinPlanGapPasses.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxPlanGapPasses.ToString(CultureInfo.InvariantCulture) + " passes (0 for no limit)";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.CodeAuditPasses"/> (2026-10-18). Pinned.</summary>
    public static readonly string CodeAuditPassesRangeError =
        "must be " + AppSettingsData.MinCodeAuditPasses.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxCodeAuditPasses.ToString(CultureInfo.InvariantCulture) + " passes (0 for no limit)";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.CodeAuditCleanPasses"/> (2026-10-18). Pinned.</summary>
    public static readonly string CodeAuditCleanPassesRangeError =
        "must be " + AppSettingsData.MinCodeAuditCleanPasses.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxCodeAuditCleanPasses.ToString(CultureInfo.InvariantCulture) + " passes";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.CodeAuditPassToolCalls"/> (2026-10-18). Pinned.</summary>
    public static readonly string CodeAuditPassToolCallsRangeError =
        "must be " + AppSettingsData.MinCodeAuditPassToolCalls.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxCodeAuditPassToolCalls.ToString(CultureInfo.InvariantCulture) + " tool calls (0 for no budget)";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.RalphLoopCheckpoint"/> (2026-10-18). Pinned.</summary>
    public static readonly string RalphLoopCheckpointRangeError =
        "must be " + AppSettingsData.MinRalphLoopCheckpoint.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxRalphLoopCheckpoint.ToString(CultureInfo.InvariantCulture) + " steps (0 for no checkpoint)";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.RalphLoopPasses"/> (2026-10-18). Pinned.</summary>
    public static readonly string RalphLoopPassesRangeError =
        "must be " + AppSettingsData.MinRalphLoopPasses.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxRalphLoopPasses.ToString(CultureInfo.InvariantCulture) + " passes (0 for three a step)";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.RalphLoopPassesPerStep"/> (2026-10-18). Pinned.</summary>
    public static readonly string RalphLoopPassesPerStepRangeError =
        "must be " + AppSettingsData.MinRalphLoopPassesPerStep.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxRalphLoopPassesPerStep.ToString(CultureInfo.InvariantCulture) + " passes";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.RalphLoopCheckTimeoutSeconds"/> (2026-10-18). Pinned.</summary>
    public static readonly string RalphLoopCheckTimeoutRangeError =
        "must be " + AppSettingsData.MinRalphLoopCheckTimeoutSeconds.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxRalphLoopCheckTimeoutSeconds.ToString(CultureInfo.InvariantCulture) + " seconds";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.RalphLoopTokenBudget"/> (2026-10-18). Pinned.</summary>
    public static readonly string RalphLoopTokenBudgetRangeError =
        "must be a whole number of tokens from " + AppSettingsData.MinRalphLoopTokenBudget.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxRalphLoopTokenBudget.ToString(CultureInfo.InvariantCulture) + " (0 for no budget)";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.PlanSizeLimit"/> (2026-12-08). Pinned.</summary>
    public static readonly string PlanSizeLimitRangeError =
        "must be " + Plans.RalphText.Count(AppSettingsData.MinPlanSizeLimit) + " to " + Plans.RalphText.Count(AppSettingsData.MaxPlanSizeLimit) + " characters";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.PlanGapCleanPasses"/> (2026-10-17). Pinned.</summary>
    public static readonly string PlanGapCleanPassesRangeError =
        "must be " + AppSettingsData.MinPlanGapCleanPasses.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxPlanGapCleanPasses.ToString(CultureInfo.InvariantCulture) + " passes";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.WebUiPort"/> (2026-10-14). Pinned.</summary>
    public static readonly string WebUiPortRangeError =
        "must be a port from " + AppSettingsData.MinWebUiPort.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxWebUiPort.ToString(CultureInfo.InvariantCulture);

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.LlmMaxToolIterations"/>. Pinned.</summary>
    public static readonly string MaxToolIterationsRangeError =
        "must be " + AppSettingsData.MinToolIterations.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxToolIterationsCap.ToString(CultureInfo.InvariantCulture) + " round trips";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.FileTreeMaxLength"/>. Pinned.</summary>
    public static readonly string TreeMaxLengthRangeError =
        "must be " + WorkingDirectory.MinTreeLength.ToString(CultureInfo.InvariantCulture) + " to " + WorkingDirectory.MaxTreeLength.ToString(CultureInfo.InvariantCulture) + " entries";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.PastePreviewLines"/>. Pinned.</summary>
    public static readonly string PastePreviewLinesRangeError =
        "must be 0 to " + PasteBlocks.MaxPreviewLines.ToString(CultureInfo.InvariantCulture) + " lines";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.ToolCollapseCount"/>. Pinned.</summary>
    public static readonly string ToolCollapseCountRangeError =
        "must be " + AppSettingsData.MinToolCollapseCount.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxToolCollapseCount.ToString(CultureInfo.InvariantCulture) + " lines (0 = off)";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.DiffMaxLines"/> (2026-10-03).</summary>
    public static readonly string DiffMaxLinesRangeError =
        "must be " + AppSettingsData.MinDiffMaxLines.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxDiffMaxLines.ToString(CultureInfo.InvariantCulture) + " lines (0 = the header alone)";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.DiffCollapseCount"/> (2026-10-04).</summary>
    public static readonly string DiffCollapseCountRangeError =
        "must be " + AppSettingsData.MinDiffCollapseCount.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxDiffCollapseCount.ToString(CultureInfo.InvariantCulture) + " lines (0 = off)";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.CodeCollapseCount"/>. Pinned.</summary>
    public static readonly string CodeCollapseCountRangeError =
        "must be " + AppSettingsData.MinCodeCollapseCount.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxCodeCollapseCount.ToString(CultureInfo.InvariantCulture) + " lines (0 = off)";

    /// <summary>How the menu shows <see cref="AppSettingsData.LlmAutoCompactPercent"/> at 0.</summary>
    public const string CompactAtOffLabel = "off";
    public const string WorkingDirectoryError = "must be a full path, or empty for the profile's files folder";

    /// <summary>
    /// How the menu shows an empty <see cref="AppSettingsData.WorkingDirectory"/>: the folder it
    /// resolves to (<see cref="WorkingDirectory.Resolve"/>) in parentheses, so the row says where
    /// the files go rather than that it is the default. Pinned.
    /// </summary>
    public static string DefaultWorkingDirectoryLabel(string profileDirectory) =>
        "(" + WorkingDirectory.Resolve("", profileDirectory) + ")";

    /// <summary>The <c>/cwd</c> line's tag on the default (the path is already on the line).</summary>
    public const string ProfileFolderNote = "(profile folder)";
    public const string ListingModelsLabel = "listing models";
    public const string ListingVoicesLabel = "listing voices";

    /// <summary>The first row of the secondary-voice picker, and how the menu shows an empty secondary voice.</summary>
    public const string NoSecondaryVoice = "(none)";

    /// <summary>The <see cref="SettingsField.TtsVoicePreset"/> row's value when the four TTS voice settings match no preset (2026-09-27).</summary>
    public const string CustomPreset = "(custom)";

    /// <summary>The notice when there is no preset to pick (a build that lost the built-ins; the home <c>voices</c> folder only adds to them since 2026-10-02).</summary>
    public static readonly string NoVoicePresetsNotice = $"{NoticeGlyphs.Tts}No voice presets to pick; see the log for the skipped entries.";

    /// <summary>The <see cref="SettingsField.TtsVoicePreset"/> row's value: the preset the saved four match (<see cref="Speech.VoicePresets.Match"/>), or <see cref="CustomPreset"/>.</summary>
    private static string PresetValue(AppSettingsData data, string profileDirectory) =>
        Speech.VoicePresets.Match(Speech.VoicePresets.Load(Profiles.HomeOf(profileDirectory)), data)?.Name ?? CustomPreset;

    /// <summary>The status line after a preset is picked: <c>TTS voice preset: neon · af_heart + am_eric · 80 % / 20 % · 1.2</c>.</summary>
    public static string PresetSavedNotice(Speech.VoicePreset preset) => $"{FieldName(SettingsField.TtsVoicePreset)}: {PresetLabel(preset)}";

    /// <summary>One preset picker row: <c>neon · af_heart + am_eric · 80 % / 20 % · 1.2</c> (the second voice and the mix left out when there is none).</summary>
    public static string PresetLabel(Speech.VoicePreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        string voices = preset.Voice2.Length == 0 ? preset.Voice : $"{preset.Voice} + {preset.Voice2} · {Mix(preset.Mix)}";
        return $"{preset.Name} · {voices} · {Speed(preset.Speed)}";
    }

    /// <summary>
    /// The picker's rows as a table (2026-09-27, the user's ask: the <see cref="PresetLabel"/> rows did not line up):
    /// name, voice, <c>+ voice 2</c>, mix and speed, each column padded to its widest cell and two spaces apart; a preset
    /// with no second voice leaves that column and the mix blank. Trailing blanks trimmed.
    /// </summary>
    public static IReadOnlyList<string> PresetRows(IReadOnlyList<Speech.VoicePreset> presets)
    {
        ArgumentNullException.ThrowIfNull(presets);
        var cells = presets.Select(p => new[]
        {
            p.Name,
            p.Voice,
            p.Voice2.Length == 0 ? "" : "+ " + p.Voice2,
            p.Voice2.Length == 0 ? "" : Mix(p.Mix),
            Speed(p.Speed),
        }).ToList();
        var widths = Enumerable.Range(0, 5).Select(c => cells.Count == 0 ? 0 : cells.Max(r => TextCells.Width(r[c]))).ToArray();
        return cells.Select(r => string.Join("  ", r.Select((cell, c) => cell + new string(' ', widths[c] - TextCells.Width(cell)))).TrimEnd()).ToList();
    }

    /// <summary>What the voice pickers speak in the highlighted voice, and the mix and speed rows in the saved blend at the saved speed, while <see cref="SettingsField.TtsVoicePreview"/> is on. Pinned.</summary>
    public const string VoicePreviewText = "Hello. I am Neon, your friendly and concise terminal sidekick.";

    /// <summary><c>/profile</c>'s picker label; ESC keeps the loaded profile. The settings row's level is <see cref="Breadcrumb"/> over <see cref="FieldName"/> (no glyph under the crumb) + <see cref="SwitchKeys"/>.</summary>
    public const string ProfileTitle = ChatScreen.ProfileToolGlyph + " Profile";   // the glyph the toolbar wears for the picker (later on 2026-09-29)
    public const string ProfileKeys = "Enter = switch · + = add a profile · a–z = jump · Esc = keep";

    /// <summary>The <c>/server</c> picker's label; ESC keeps the server in use.</summary>
    public const string ServerTitle = "🖥️ LLM server";

    /// <summary>The startup picker's label, when several servers answered a blank URL, or any did at the app's start (2026-09-23; "Several LLM servers answered" until then); ESC takes the first server that answered (the first listed until 2026-12-06, when the Embedded section came first).</summary>
    public const string StartupServerTitle = "🖥️ Pick an LLM server";
    public const string StartupServerKeys = "Enter = choose · Esc = the first server found";

    private static readonly SettingsField[] Fields = Enum.GetValues<SettingsField>().Where(f => !ShownOnly(f)).ToArray();   // the no-pane list: no shown-only row (2026-12-04)

    /// <summary>The leaf tabs' titles, one per <see cref="SettingsTab"/>, each a sub-tab of <see cref="StripTitles"/>' groups (five since 2026-09-19: Ask, Files and Web are <c>/tools</c>' tabs, <see cref="ToolsText.TabTitles"/>, and Skills is <c>/skills</c>' Options tab, <see cref="SkillsText.OptionsTabTitle"/>). Pinned.</summary>
    public static readonly IReadOnlyList<string> TabTitles = [InterfaceTabTitle, LlmTabTitle, "Sessions", WebUiTabTitle, "TTS", "STT", LayoutTabTitle, MentionsTabTitle, EmbeddedTabTitle, SelfHostedTabTitle, DockerTabTitle, LocalCommonTabTitle, AnthropicTabTitle, OpenAITabTitle, GeminiTabTitle, OpenRouterTabTitle, AdvisorsTabTitle, PlansTabTitle, BotChatTabTitle];   // Web UI before Botchat, Toolbars last (2026-11-29, the user's asks), renamed Layout (2026-12-05, the user's pick); TTS, STT and Layout under Client and Common renamed LLM (2026-12-05, the user's asks); LLM second, Embedded before Self-hosted (2026-12-06, the user's asks); Botchat last, a root tab (2026-12-07, the user's ask)

    /// <summary>The title of the tab of the chat's own rows: the profile, the input line, the transcript, the screen, the outside apps ("General" until 2026-10-10, "Chat" from then until 2026-12-28, the user's picks). Pinned.</summary>
    public const string InterfaceTabTitle = "Interface";

    /// <summary>The title of the tab of LLM rows every server reads: "LLM" until 2026-10-10, "Common" from then (the user's call) until 2026-12-05, "LLM" again until 2026-12-12, "Model" since (the user's pick). Pinned.</summary>
    public const string LlmTabTitle = "Model";

    /// <summary>The title of the tab of plan mode's gap review, code audits and the Ralph loop, between Advisors and Voice (2026-10-21; Plans since 2026-12-05, the user's pick, Automation until then). Pinned.</summary>
    public const string PlansTabTitle = "Plans";

    /// <summary>The title of the Web UI's tab, under Client after Botchat (2026-10-14, the user's name). Pinned.</summary>
    public const string WebUiTabTitle = "Web UI";

    /// <summary>The title of the screen's tab, last (2026-11-21, the user's name Toolbars; Layout since 2026-12-05, the user's pick, with Chat's Layout rows). Pinned.</summary>
    public const string LayoutTabTitle = "Layout";

    /// <summary>The title of the tab of what the input line lists as you type (2026-12-28, the user's word). Pinned.</summary>
    public const string MentionsTabTitle = "Mentions";

    /// <summary>
    /// The title of the saved servers' tab, and of their section in <c>/server</c> (2026-12-18, the user's pick; "Self-hosted" from 2026-12-04, "Http" from
    /// 2026-10-10). Pinned.
    /// </summary>
    public const string SelfHostedTabTitle = "Endpoints";

    /// <summary>The title of the tab of what every local server reads, Local's last (2026-12-18, the user's ask). Pinned.</summary>
    public const string LocalCommonTabTitle = "Common";

    /// <summary>The embedded model tab's strip title (2026-09-29). Pinned.</summary>
    public const string EmbeddedTabTitle = "Embedded";

    /// <summary>
    /// The rows of each tab on the pane, indexed by <see cref="SettingsTab"/>, in the order shown
    /// (Chat, Sessions, Botchat, Web UI, Toolbars, Common, Http, Embedded, Docker, Anthropic, OpenAI, Advisors, Automation, TTS, STT — Toolbars last under
    /// Client, Chat's Tool bars run off it, 2026-11-21, the user's ask; Chat, Sessions, Botchat, Web UI, Common, Http, Embedded, Docker, Anthropic, OpenAI, Advisors, Automation, TTS, STT — Automation's three runs off
    /// Common between Advisors and Voice, 2026-10-21, the user's ask; Chat, Sessions, Botchat, Web UI, Common, Http, Embedded, Docker, Anthropic, OpenAI, Advisors, TTS, STT — Web UI under Client after Botchat,
    /// 2026-10-14, the user's ask; Chat, Sessions, Botchat, Common, Http, Embedded, Docker, Anthropic, OpenAI, Advisors, TTS, STT — Advisors before Voice, the user's order,
    /// later still on 2026-10-10; Chat, Sessions, Botchat, Common, Http, Embedded, Docker, Anthropic, OpenAI, TTS, STT, Advisors — General renamed Chat, and Sessions
    /// and Botchat beside it under the Client group, the user's call, later on 2026-10-10; General, Common, Http, Embedded, Docker, Anthropic,
    /// OpenAI, TTS, STT, Sessions, Botchat, Advisors — the Model tab split in two, the user's call, 2026-10-10; General, LLM, Embedded, Docker, Anthropic, OpenAI, TTS, STT, Sessions, Botchat — LLM second, the user's order, 2026-10-04;
    /// General, Embedded, Docker, Claude, OpenAI, LLM, TTS, STT, Sessions, Botchat — the Claude and OpenAI tabs after Docker, the user's place, 2026-10-03;
    /// General, Embedded, LLM, TTS, STT, Sessions, Botchat — the user's order, 2026-09-29; General, Sessions, LLM, TTS, STT from 2026-09-18, Sessions right after General; the Ask,
    /// Files and Web tabs are <c>/tools</c>' since 2026-09-19, <see cref="ToolsTabFields"/>, and the Skills tab
    /// <c>/skills</c>' Options tab since later that day, <see cref="SkillsTabFields"/>). Since 2026-12-04 (the user's asks) Embedded comes before
    /// Http, renamed Self-hosted; Chat's runs are Profile, Theme, Avatars, Queue, Input, Prompts, Replies (with <c>LLM show thinking</c>, named
    /// Chat › Show thinking, off Common), Thumbnails, Layout and Updates (Replies, with Chat › Show thumbnails, and Updates alone since 2026-12-05: Thumbnails
    /// folded into Replies and Layout moved to the Layout tab, the user's calls), the draft editor and the image viewer moved to <c>/tools</c> › Files'
    /// File and Image menus (Outside apps); LLM's reasoning sits under the model in Connection; Embedded's runs are Server and models, Loading,
    /// Context, GPU and Vision and drafting. The history below is how it stood before.
    /// Chat (General until 2026-10-10) is spelled out in five runs (2026-10-01, the user's call: 24 rows grown by "under X" and "last" had scattered their
    /// kin — the working directory at the top and its header switch far below, the theme apart from the themed viewer): who and where
    /// (the profile, what a new one copies, where its files live, the memory it carries; since 2026-10-11 the avatar under them, the user's
    /// order: profile, working directory, memory mode, avatar), the input line (the message queue's switch and
    /// its cancel mode, the message history, the typo intercept, the hidden <c>/exit</c>), the transcript (its Markdown, the paste preview,
    /// the thumbnails' switch and size, what <c>/copy</c> takes), the screen (the theme, then top to bottom: the welcome splash, the header
    /// and the working directory in it, the toolbar, the performance bar, the menus' max height), and the outside apps last (the draft
    /// editor, the image viewer and the themed-viewer switch). Since 2026-10-12 (the user's ask) the bars have a run of their own,
    /// Tool bars, under the screen's: the toolbar, the performance bar, the home bar and their order, the menus' max height staying
    /// the screen's last row; since 2026-11-21 (the user's ask) that run is the Toolbars tab (<see cref="SettingsTab.Layout"/>, Layout since 2026-12-05), Bars
    /// and Order, and Chat ends its screen run with the menus' max height again. Each dependent row stays right under the one it hangs on; LLM
    /// was spelled out too, in five runs (2026-10-01, the user's call, as General's that day), and since 2026-10-10 is two tabs (the
    /// user's call): Common keeps the runs every server reads — the connection (the URL, the model, <see cref="SettingsField.LlmOneLocalModel"/> since 2026-11-10), how it answers (the reasoning
    /// level, the thinking's show), tools and limits (<see cref="SettingsField.LlmOfferTools"/>, the round-trip cap, the two timeouts),
    /// the context (its length, the mid-turn usage, the max turns, the auto-compact share ahead of the compact rows it times, then
    /// <see cref="SettingsField.LlmToolCompactType"/>, still under the offer-tools switch as the user ordered on 2026-09-15), and the
    /// pictures and fun verbs last; Http holds what only an OpenAI-compatible HTTP server reads, in the order they had there — the
    /// connection (the saved servers, with their keys), the thinking (the preserve and estimate rows), the sampling door
    /// and the cards' switch; TTS is spelled out (the user's order, 2026-09-16): the switch, the
    /// source, the server's URL, the preview toggle (no reconnect), then the voice preset (2026-09-27, just above the voice), the voices, the mix and the speed; STT was the <see cref="IsVoiceField"/>
    /// fields in enum order, <see cref="SettingsField.SttDestination"/> (2026-10-02, no reconnect, so not a voice field) under the first, the switch; Sessions (2026-09-18, last that morning, second since) is the
    /// logging switch, the retention days, the naming mode, the show-name picker under it (later that day), the tool switch and the search cap (the user's order, 2026-09-18);
    /// since 2026-11-21 (the user's ask) the last two are <c>/tools</c> › Core › Sessions (<see cref="ToolsTabFields"/>), the tool switch named Session tools.
    /// Since later on 2026-10-10 every tab is headed (<see cref="TabSections"/>, the user's ask) and four moved a row to sit under its
    /// heading (the user's call): Anthropic leads with <see cref="SettingsField.ClaudeCodeExecutable"/>, the one row the Claude Code server
    /// and <c>/claude</c> both read, above the server's switch; STT is spelled out — listening (the switch, the destination, the
    /// push-to-talk key, the Whisper model), the wake word (its switch, the phrase, the Vosk model it listens with), the interruptions (the
    /// switch, the echo guard, the confirm time); Sessions' save-thinking switch went from last to under the logging switch, the Saving run
    /// with the retention days; Advisors' confirm switch from last to under the tool iterations, the Each call run.
    /// With <see cref="SkillsTabFields"/> and <see cref="ToolsTabFields"/> they are every <see cref="SettingsField"/> once (pinned).
    /// Since 2026-12-06 (the user's asks) the order is Chat, LLM, Sessions, Web UI, TTS, STT, Layout, Embedded, Self-hosted, Docker, Anthropic,
    /// OpenAI, Advisors, Plans, then Botchat since 2026-12-07 (<see cref="SettingsTab"/>).
    /// Since 2026-12-05 (the user's calls) Chat follows a message's way: Input, then Queue, then Transcript; the queue's two rows moved after
    /// MIDI input, and Clear button before Emoji picker (✕ then ☺, as on the input row).
    /// </summary>
    public static readonly IReadOnlyList<IReadOnlyList<SettingsField>> TabFields =
    [
        [SettingsField.Profile, SettingsField.WorkingDirectory, SettingsField.MemoryMode,
         SettingsField.Theme, SettingsField.ThemedBackground, SettingsField.ThemedExternalWindows, SettingsField.GradientRules, SettingsField.WelcomeSplash,
         SettingsField.ModelAvatar, SettingsField.UserAvatar,
         SettingsField.KeepMessageHistory, SettingsField.CommandTypoIntercept, SettingsField.HideExitAutocomplete, SettingsField.InputGhost, SettingsField.ClearButton, SettingsField.EmojiPicker, SettingsField.MidiInput,
         SettingsField.QueueMode, SettingsField.QueueCancelMode,
         SettingsField.UserLineStyle, SettingsField.PastePreviewLines,
         SettingsField.TranscriptMarkdown, SettingsField.LlmShowThinking, SettingsField.TranscriptCommandOutput, SettingsField.TranscriptThumbnails, SettingsField.ReplyFooter, SettingsField.WebFooter,
         // Folding and Diffs off /tools › Core › Options (2026-12-28, the user's pick): display only, as the rows above them.
         SettingsField.ToolCollapseCount, SettingsField.CodeCollapseCount,
         SettingsField.ShowFileDiffs, SettingsField.DiffMaxLines, SettingsField.DiffCollapseCount,
         SettingsField.CheckForUpdatesAtStart],
        // LLM second under Client, after Chat (2026-12-06, the user's change of mind).
        [SettingsField.LlmOneLocalModel, SettingsField.LlmUrl, SettingsField.LlmModel, SettingsField.LlmReasoning,   // One local model first since 2026-12-12 (the user's ask)
         SettingsField.LlmOfferTools, SettingsField.LlmMaxToolIterations, SettingsField.LlmRequestTimeoutSeconds, SettingsField.LlmTurnTimeoutSeconds,
         SettingsField.LlmContextLength, SettingsField.LlmMidTurnUsage, SettingsField.LlmMaxTurns, SettingsField.LlmAutoCompactPercent, SettingsField.LlmCompactType, SettingsField.LlmToolCompactType, SettingsField.LlmCompactKeepRecent, SettingsField.LlmCompactShowSummary,   // Compact end-turn and mid-turn side by side since 2026-12-12 (the user's ask)
         SettingsField.LlmPictureKeep, SettingsField.LlmPictureMegabytes, SettingsField.LlmUseFunVerbs],
        [SettingsField.SessionLogging, SettingsField.SessionSaveThinking, SettingsField.SessionRetentionDays,
         SettingsField.SessionNamingMode, SettingsField.SessionShowName, SettingsField.SessionTabTitle,
         SettingsField.PrivateAtStart, SettingsField.PrivatePictures, SettingsField.PrivateDeletes, SettingsField.PrivateLearning],
        [SettingsField.WebUi, SettingsField.WebUiPort, SettingsField.WebUiReach, SettingsField.WebUiHttpsAddress, SettingsField.WebUiSignInMode, SettingsField.WebUiCommands, SettingsField.WebUiConnectionDetails, SettingsField.WebUiBotCheckControl, SettingsField.WebUiProfileTheme, SettingsField.WebUiChatControls, SettingsField.WebUiVoice, SettingsField.WebUiHomeControls, SettingsField.WebUiShoppingControls, SettingsField.WebUiYouTubeControls],
        // TTS, STT and Layout under Client after Botchat (2026-12-05, the user's ask), the Voice group gone; after Web UI since Botchat left (2026-12-07).
        [SettingsField.TtsOutput, SettingsField.TtsSource, SettingsField.TtsHttpUrl, SettingsField.TtsVoicePreview, SettingsField.TtsVoicePreset, SettingsField.TtsVoice, SettingsField.TtsVoice2, SettingsField.TtsVoiceMix, SettingsField.TtsSpeed],
        [SettingsField.SttInput, SettingsField.SttDestination, SettingsField.SttPushToTalkKey, SettingsField.SttWhisperModel,
         SettingsField.SttWake, SettingsField.SttWakePhrase, SettingsField.SttVoskModel,
         SettingsField.SttInterrupt, SettingsField.SttInterruptEchoGuard, SettingsField.SttInterruptConfirmMs],
        // Toolbars (2026-11-21, the user's ask): Chat's Tool bars run as it was, Bars then Order; a root tab last from 2026-11-29 until 2026-12-05.
        // Layout since 2026-12-05 (the user's pick): Chat's Layout rows first, Header, Menus, Bars, Order in screen order.
        [SettingsField.ShowHeader, SettingsField.ShowWorkingDirectory, SettingsField.MenuMaxHeight,
         SettingsField.HintsBar, SettingsField.StatusBarItems, SettingsField.ToolbarItems, SettingsField.ShowPerformanceBar, SettingsField.ShowHomeBar, SettingsField.BarOrder],
        // Mentions (2026-12-28, the user's ask): what each sign lists on the input line, the databases' six under a heading of their own.
        [SettingsField.FileAtMention, SettingsField.FileMentionFolderMode, SettingsField.SkillHashMention, SettingsField.ToolsDollarMention, SettingsField.ComfyCaretMention, SettingsField.UncStarMention,
         SettingsField.SqlPercentMention, SettingsField.MySqlPercentMention, SettingsField.PostgresPercentMention, SettingsField.OraclePercentMention, SettingsField.SqlitePercentMention, SettingsField.DuckDbPercentMention],
        // Embedded (2026-12-04, the user's ask): Server and models, Loading, Context, GPU (VRAM only above the budget and the layers it overrides,
        // CPU layers shown under GPU layers), Vision and drafting; after Self-hosted (ahead of it for part of that day); Local's first since 2026-12-06.
        [SettingsField.EmbeddedLlmServer, SettingsField.EmbeddedModels, SettingsField.EmbeddedHfDownloadType,
         SettingsField.EmbeddedWarmup, SettingsField.EmbeddedIdleUnloadMinutes,
         SettingsField.EmbeddedContextSize, SettingsField.EmbeddedKvCache,
         SettingsField.EmbeddedBackend, SettingsField.EmbeddedVramOnly, SettingsField.EmbeddedVramBudget, SettingsField.EmbeddedGpuLayers, SettingsField.EmbeddedCpuLayers,
         SettingsField.EmbeddedVision, SettingsField.EmbeddedDrafter],
        // Self-hosted, back ahead of Embedded (later on 2026-12-04, the user's change of mind); after it again since 2026-12-06 (the user's ask: Local's Embedded first).
        // Endpoints since 2026-12-18 (the user's pick), the saved servers alone: the other four are Common's, after Docker.
        [SettingsField.LlmServers],
        [SettingsField.DockerServers, SettingsField.DockerServerContainers, SettingsField.DockerServerMatchWords, SettingsField.DockerServerStopTimeoutSeconds, SettingsField.DockerServerPostStopDelaySeconds, SettingsField.DockerServerReadyTimeoutSeconds, SettingsField.DockerServerOneAtATime, SettingsField.DockerServerStopOnExit],
        // Common (2026-12-18, the user's ask): what every local server reads, off Endpoints.
        [SettingsField.LlmPreserveThinking, SettingsField.LlmReasoningEstimate, SettingsField.LlmSampling, SettingsField.LlmSamplingCards],
        // Anthropic: the Anthropic API first since 2026-12-12 (the user's ask), then Claude Code (the executable and the server) and /claude command.
        [SettingsField.AnthropicApi, SettingsField.AnthropicApiKey, SettingsField.AnthropicApiMaxTokens, SettingsField.AnthropicApiPromptCaching,
         SettingsField.ClaudeCodeExecutable, SettingsField.ClaudeCodeServer, SettingsField.ClaudeCodePermissions, SettingsField.ClaudeCodeModel, SettingsField.ClaudeCodeEffort],
        [SettingsField.OpenAIApi, SettingsField.OpenAIApiKey, SettingsField.OpenAIApiMaxTokens, SettingsField.OpenAIApiOrganization, SettingsField.OpenAIApiProject],
        [SettingsField.GeminiApi, SettingsField.GeminiApiKey],   // Gemini (2026-12-11, the hosted-providers plan)
        [SettingsField.OpenRouterApi, SettingsField.OpenRouterApiKey],   // OpenRouter (2026-12-11)
        [SettingsField.Advisors, SettingsField.AdvisorList,
         SettingsField.AdvisorContext, SettingsField.AdvisorCallsPerTurn, SettingsField.AdvisorMaxToolIterations, SettingsField.AdvisorConfirm,
         SettingsField.AdvisorThreadPairs, SettingsField.AdvisorEmbedded],
        [SettingsField.PlanSizeLimit,   // Plans: Plan first (2026-12-08, the user's ask and mockup: Plan size limit under a heading of its own)
         SettingsField.PlanGapPasses, SettingsField.PlanGapCleanPasses, SettingsField.PlanGapAskUser, SettingsField.PlanGapStopTone,   // then Gap review, Code audit, Gap reviews and audits, Ralph loop (2026-12-05, the user's order; the Ralph loop second until then)
         SettingsField.CodeAuditPasses, SettingsField.CodeAuditCleanPasses, SettingsField.CodeAuditLowKeepsStreak, SettingsField.CodeAuditAskUser, SettingsField.CodeAuditFocus, SettingsField.CodeAuditWebResearch, SettingsField.CodeAuditPassToolCalls, SettingsField.CodeAuditStopTone,
         SettingsField.ConfirmFocusByChange,
         SettingsField.RalphLoopReviewer, SettingsField.RalphLoopCheckpoint, SettingsField.RalphLoopPasses, SettingsField.RalphLoopPassesPerStep, SettingsField.RalphLoopCheckTimeoutSeconds, SettingsField.RalphLoopTokenBudget, SettingsField.RalphLoopStopTone],
        // Botchat, a plain root tab last (2026-12-07, the user's ask).
        [SettingsField.BotChatLlmMode, SettingsField.BotChatMultiEmbedded, SettingsField.BotChatMultiEmbeddedKill, SettingsField.BotChatLimitedComfyWorkflows, SettingsField.BotChatImageMode, SettingsField.BotChatImg2ImgMode, SettingsField.BotChatImageAsync, SettingsField.BotChatNonTtsDelaySeconds, SettingsField.BotChatMaxTurns, SettingsField.BotChatLimitedTools, SettingsField.BotChatLimitedSkills, SettingsField.BotChatMemory, SettingsField.BotChatMemoryMode, SettingsField.BotChatVision, SettingsField.BotChatCamera, SettingsField.BotChatRecentContext],
    ];

    /// <summary>
    /// Since 2026-11-30 (the user's pick: who writes skills, all on <c>/tools</c> › Core › Skills) the Options tab starts at <see cref="SettingsField.GlobalSkills"/>:
    /// <see cref="SettingsField.AgentSkills"/> moved to <see cref="ToolsTabFields"/>' Skills menu. <see cref="SettingsField.ReflectionAutoLearn"/> went
    /// there too and came back on 2026-12-02 (the user's ask): the Reflection tab's first row again, heading When it runs.
    /// The rows of <c>/skills</c>' Options tab (2026-09-19, moved off <c>/settings</c> — its Skills tab, third since 2026-09-18, last from
    /// 2026-09-16 until then — the user's call, right after the Ask, Files and Web move), two lists since later on 2026-09-19 (the user's
    /// ask), indexed by <c>SkillsMenu</c>'s tab one down: the Options tab — the skills switch, the external-folder and project-file switches
    /// it governs (the latter 2026-10-01, the user's ask: off the Project tab, which went), the compact mode, then the # list (2026-09-17; the skill slash commands sat beside it until later on 2026-09-18), the delete switch
    /// (2026-09-18, the pane's scope picker) — and the Reflection tab — the reflection's rows (2026-09-17: the auto-run switch, its reasoning level,
    /// window, min calls and max requests; the cooldown, its mode and the sessions switch, 2026-09-19; the verbose switch, 2026-09-17, went later still on 2026-09-19). Edited through <see cref="FieldsTab"/> / <see cref="EditAsync"/>
    /// under the <c>/skills</c> strip (<see cref="SkillsMenu"/>), the pickers titled <c>Skills › …</c> (<see cref="Root"/>); none of
    /// them is <see cref="RefusedMidTurn"/>. With <see cref="TabFields"/> and <see cref="ToolsTabFields"/> they are every
    /// <see cref="SettingsField"/> once (pinned); the flat no-pane list keeps them all. Both headed since 2026-10-10 (<see cref="SkillsMenuSections"/>, the user's ask),
    /// the sessions switch moved up under the reflection's window rows. The # list's row is on <c>/settings</c> › Client › Mentions since 2026-12-28 (the user's ask).
    /// </summary>
    public static readonly IReadOnlyList<IReadOnlyList<SettingsField>> SkillsTabFields =
    [
        [SettingsField.GlobalSkills, SettingsField.ExternalSkills, SettingsField.ProjectSkills, SettingsField.ProjectFile, SettingsField.SkillCompactMode],
        // Regrouped 2026-11-28 (Item #13 of the /usage cleanup, the user's pick): when it runs, what it reads, its effort, what it may change.
        [SettingsField.ReflectionAutoLearn, SettingsField.ReflectionMinToolCalls, SettingsField.ReflectionCooldownMinutes, SettingsField.ReflectionCooldownMode, SettingsField.ReflectionYieldsToTurns, SettingsField.ReflectionWindow, SettingsField.ReflectionIncludesSessions, SettingsField.ReflectionProfile, SettingsField.ReflectionReasoning, SettingsField.ReflectionMaxRequests, SettingsField.ReflectionMode, SettingsField.ReflectionConfirmMode, SettingsField.ReflectionEditsSupportingFiles],   // Reflection edit installed skills retired 2026-12-06 with /skills add
    ];

    /// <summary>
    /// The rows of <c>/tools</c>' settings menus (2026-09-19, the Ask, Files and Web rows moved off <c>/settings</c> the user's call), titled by
    /// <see cref="ToolsText.MenuTitles"/> and put on the strip by <see cref="ToolsText.TabMenus"/> since 2026-10-09 (the user's call: the five
    /// database lists on one Database tab, the five media lists on one Media tab); each a tab of its own until then, indexed by
    /// <see cref="ToolsText.TabTitles"/> one down (Ask, Web, Shell, Files, UNC, Print, Camera, Obsidian, SQL, MySQL, Oracle, Claude, Docker, HA, ComfyUI, GitLib, Options — the user's order since 2026-10-03; before it the Home Assistant list second to last, before Options, since later on 2026-10-01, the user's ask; after Claude's before)
    /// (Web, Files, Shell, Ask, Claude, Obsidian, ComfyUI, SQL, Git (native), Options — the user's order since 2026-09-27; Web, Files, Shell, Ask, Git (native), Obsidian, SQL, ComfyUI, Claude, Options before; alphabetical before 2026-09-21): Options (later on 2026-09-19) is the <c>$</c>-mention switch, and under it the tool-run fold (<c>Tool collapse count</c>, 2026-09-22, the user's place);
    /// Ask (2026-09-15) is the question tool's switch and its two caps;
    /// Files (2026-09-15) is the file-tools switch (the Safe edits switch under it from 2026-09-17 until 2026-10-01, when File safe edits
    /// went, the user's call), the two <c>/tree</c> rows (once General's last two), the @-mention folder mode
    /// (General's until 2026-09-17), the <c>/cwd browse</c> mode under it (2026-09-21) and the <c>view_image</c> cap last (2026-09-19); Web is the seven web rows (2026-09-15, once on General under Memory; the tab read Browser
    /// until later that day), the search method above the Web SearXNG URL it governs (right above until 2026-11-07, when the URL got its own section under Metasearch). The group switch stays each tab's first row.
    /// Since later still on 2026-09-19 (the user's ask) every Files and Web row carries its tab's word (<c>File /tree max length</c>, <c>Web › SearXNG URL</c>, …) and the six JSON keys that
    /// differed followed (<c>FileTreeMaxLength</c>, <c>FileTreeShowSizes</c>, <c>FileMentionFolderMode</c>, <c>FileViewImageMaxPerCall</c>, <c>WebSearxngUrl</c>) — no migration, the old key skipped on load.
    /// Git (2026-09-20; Git (native) from 2026-09-21, its rows <c>Git native …</c>; GitLib since 2026-09-30, the tab and its rows) is its switch, the diff cap, the log cap and the identity pair;
    /// Shell (2026-09-21) is the policy (its switch), the allowed list, the outside-paths police (2026-09-22), the default shell, the two timeouts and the output cap,
    /// then the script rows: the languages and their timeout (the tool bridge's switch and its tool-call cap followed from later that day until 2026-10-23).
    /// Claude (2026-09-27, the user's call: <c>/claude</c>'s four rows off <c>/settings</c>, named <c>Claude command …</c>) is those four, then
    /// the advisor's six (<c>claude_code_advisor</c>): its switch, the context, the per-turn cap, the model, the effort and the confirm switch;
    /// from 2026-09-29 (the user's call: one tab named <c>Claude</c>, <c>Claude (CLI)</c> until then) the Anthropic API's four rows and
    /// later the Claude Code server's followed, until 2026-10-03 (the user's call), when the five went to <c>/settings</c>' Anthropic tab.
    /// On 2026-10-10 (the user's call) the advisor's six were retired with <c>claude_code_advisor</c> and the four <c>/claude</c> rows joined
    /// them there, so the tab went.
    /// Image (2026-10-10, the user's ask, after File) is the File list's last five until then: <c>image_edit</c>'s quality, metadata, the edit mode, its output folder and the pasted pictures' folder.
    /// Since later still on 2026-10-10 each list is headed (<see cref="ToolsMenuSections"/>, the user's ask), YouTube's autoplay and voice moved after its search rows to sit under Playing.
    /// On 2026-10-28 (the checkpoints plan, the user's ask) the File list's four file checkpoint rows went in after the Recycle bin row they work with.
    /// On 2026-12-04 (the user's ask) <c>/settings</c> › Chat's Outside apps moved here, each last under an Outside apps heading: the draft editor on File,
    /// the image viewer on Image. Both work with their group's tools off, so they sit under the switch without hanging on it.
    /// On 2026-12-28 (the user's picks) the mention rows went to <c>/settings</c> › Client › Mentions, and Options' folds and diffs to Interface, so Options went.
    /// With <see cref="TabFields"/> and <see cref="SkillsTabFields"/> they are every <see cref="SettingsField"/> once (pinned); the flat no-pane list keeps them all.
    /// </summary>
    public static readonly IReadOnlyList<IReadOnlyList<SettingsField>> ToolsTabFields =
    [
        [SettingsField.AskUser, SettingsField.AskRepeatGuard, SettingsField.AskMaxQuestions, SettingsField.AskMaxChoices],
        [SettingsField.WebTools, SettingsField.WebBrowserMode, SettingsField.WebBrowserPath, SettingsField.WebBrowserBotcheckWindow, SettingsField.WebBrowserHomePage, SettingsField.BrowserPrivacy, SettingsField.WebOpenLinksIn, SettingsField.WebBrowserNetworkMode, SettingsField.WebSearchMethod, SettingsField.WebSearchMaxResults, SettingsField.WebMetasearchEngines, SettingsField.WebMetasearchSafeSearch, SettingsField.WebMetasearchBraveApiKey, SettingsField.WebSearxngUrl, SettingsField.WebDownloadMaxMegabytes],
        [SettingsField.ShellCommandPolicy, SettingsField.ShellCommandAllowed, SettingsField.ShellPolice, SettingsField.ShellPoliceJurisdiction, SettingsField.ShellPoliceForbiddenStrings, SettingsField.ShellIsolation, SettingsField.ShellIsolationNetwork, SettingsField.ShellIsolationHosts, SettingsField.ShellIsolationReadFolders, SettingsField.ShellPreferNative, SettingsField.ShellDefault, SettingsField.ShellTimeoutSeconds, SettingsField.ShellForegroundCapSeconds, SettingsField.ShellOutputMaxChars, SettingsField.ShellCodeLanguages, SettingsField.ShellCodeTimeoutSeconds],
        [SettingsField.FileTools, SettingsField.FileDeletesToRecycleBin, SettingsField.FileCheckpoints, SettingsField.FileCheckpointKeepDays, SettingsField.FileCheckpointMaxMegabytes, SettingsField.FileCheckpointLargestFileMegabytes, SettingsField.FileBrowserMode, SettingsField.FileTreeMaxLength, SettingsField.FileTreeShowSizes, SettingsField.FileViewImageMaxPerCall, SettingsField.FileSearchMaxResults, SettingsField.DraftEditor, SettingsField.CodeEditor],
        [SettingsField.ImageTools, SettingsField.ImageEditQuality, SettingsField.ImageEditMetadata, SettingsField.ImageEditMode, SettingsField.ImageEditOutputFolder, SettingsField.ImageEditor],
        [SettingsField.UncTools, SettingsField.UncWrites, SettingsField.UncSharesOffered],
        [SettingsField.PrintTools, SettingsField.PrintActionPolicy, SettingsField.PrintDefaultPrinter, SettingsField.PrintFontSize, SettingsField.PdfEngine],
        [SettingsField.CameraTools, SettingsField.CameraShutter, SettingsField.CameraPreview, SettingsField.CameraKeepInSessions, SettingsField.CameraDevice, SettingsField.CameraResolution, SettingsField.CameraWatchSeconds, SettingsField.CameraWatchThreshold, SettingsField.CameraWatchUnprompted, SettingsField.CameraWatchMinGapSeconds],
        [SettingsField.ScreenTools, SettingsField.ScreenAsk, SettingsField.ScreenPreview, SettingsField.ScreenKeepInSessions],
        [SettingsField.ObsidianTools, SettingsField.ObsidianVault, SettingsField.ObsidianAllowDelete],
        [SettingsField.SqlTools, SettingsField.SqlMode, SettingsField.SqlStatementsAllowed, SettingsField.SqlConnectionsOffered, SettingsField.SqlQueryMaxRows, SettingsField.SqlQueryTimeoutSeconds, SettingsField.QueryResultMaxChars],
        [SettingsField.MySqlTools, SettingsField.MySqlMode, SettingsField.MySqlStatementsAllowed, SettingsField.MySqlConnectionsOffered, SettingsField.MySqlQueryMaxRows, SettingsField.MySqlQueryTimeoutSeconds],
        [SettingsField.SqliteTools, SettingsField.SqliteMode, SettingsField.SqliteStatementsAllowed, SettingsField.SqliteDatabasesOffered, SettingsField.SqliteSandboxFiles, SettingsField.SqliteQueryMaxRows, SettingsField.SqliteQueryTimeoutSeconds],
        [SettingsField.PostgresTools, SettingsField.PostgresMode, SettingsField.PostgresStatementsAllowed, SettingsField.PostgresConnectionsOffered, SettingsField.PostgresQueryMaxRows, SettingsField.PostgresQueryTimeoutSeconds],
        [SettingsField.OracleTools, SettingsField.OracleMode, SettingsField.OracleStatementsAllowed, SettingsField.OracleConnectionsOffered, SettingsField.OracleQueryMaxRows, SettingsField.OracleQueryTimeoutSeconds],
        [SettingsField.DockerTools, SettingsField.DockerWrites, SettingsField.DockerEnginePipe],
        [SettingsField.HomeAssistantTools, SettingsField.HomeAssistantUrl, SettingsField.HomeAssistantToken, SettingsField.HomeAssistantTest, SettingsField.HomeAssistantActionPolicy, SettingsField.HomeAssistantAssistAgent, SettingsField.HomeAssistantTimeoutSeconds],
        [SettingsField.ComfyTools, SettingsField.ComfyUrl, SettingsField.ComfyTest, SettingsField.ComfyWorkflowsOffered, SettingsField.ComfyTimeoutSeconds, SettingsField.ComfyMaxPicturesPerCall, SettingsField.ComfyReinforceNegatives, SettingsField.ComfyShowPrompts, SettingsField.ComfyPictureStrip],
        [SettingsField.YouTubeTools, SettingsField.YouTubeApiKey, SettingsField.YouTubeSearchMaxResults, SettingsField.YouTubeSearchOrder, SettingsField.YouTubeSafeSearch, SettingsField.YouTubeRegion, SettingsField.YouTubeLanguage, SettingsField.YouTubeOpenLinksIn, SettingsField.YouTubeAutoplay, SettingsField.YouTubeVoice],
        [SettingsField.GitLibTools, SettingsField.GitLibDiffMaxLines, SettingsField.GitLibLogMaxCommits, SettingsField.GitLibEmail, SettingsField.GitLibName],
        [SettingsField.ShoppingTools, SettingsField.ShoppingList, SettingsField.ShoppingStores],
        [SettingsField.EventLogTools, SettingsField.EventLogComputersOffered, SettingsField.EventLogMaxEvents, SettingsField.EventLogScanLimit],
        [SettingsField.TimerTools, SettingsField.TimerTone, SettingsField.TimerCommandPriority, SettingsField.TimerLoopPriority],   // the tone under the switch since 2026-10-18, the timed prompts' two since 2026-11-29
        // The admin families (2026-10-15, the admin-tools plan): Services, Tasks and Directory on Admin after EventLog; Network on Core after Web, on Admin first since 2026-10-16 (the user's order).
        [SettingsField.NetworkTools, SettingsField.NetworkToolsReach, SettingsField.NetworkMaxHostsPerTurn, SettingsField.NetworkMaxPortsPerTurn, SettingsField.NetworkAllowedHosts, SettingsField.NetworkDeniedHosts],
        [SettingsField.ServiceTools, SettingsField.ServiceWrites, SettingsField.ServiceComputersOffered],
        [SettingsField.TaskTools, SettingsField.TaskWrites, SettingsField.TaskComputersOffered],
        [SettingsField.DirectoryTools, SettingsField.DirectoryDomainsOffered],
        // The standing groups' own switches (2026-10-18, the user's asks): Clock on Core after Shell, Help on Core after Ask.
        [SettingsField.ClockTools],
        [SettingsField.HelpTools],
        // The monitors (2026-10-23, the monitors plan): on Home after Shopping, Windows only (ToolsText.WindowsOnlyMenus); the profile's saved setup
        // under it since 2026-11-30.
        [SettingsField.MonitorTools, SettingsField.MonitorProfileSetup],
        // DuckDB (2026-10-25, the DuckDB plan): on Databases after SQLite, SQLite's rows over duckdb.json.
        [SettingsField.DuckDbTools, SettingsField.DuckDbMode, SettingsField.DuckDbStatementsAllowed, SettingsField.DuckDbDatabasesOffered, SettingsField.DuckDbSandboxFiles, SettingsField.DuckDbQueryMaxRows, SettingsField.DuckDbQueryTimeoutSeconds],
        // Video (2026-11-12, the video-files plan): on Files after Image, the video tools' switch and where a file plays.
        [SettingsField.VideoTools, SettingsField.VideoFilesPlayIn],
        // Sessions (2026-11-21, the user's ask): on Core between Timers and Ask, the switch and the search cap off /settings' Sessions tab.
        [SettingsField.SessionTool, SettingsField.SessionSearchMaxResults],
        // Skills (2026-11-30, the user's pick: who writes skills, all here): on Core between Timers and Sessions, Agent skills off /skills' Options tab
        // and the Skill editor switch (skill_editor in ToolsDisabled) under one Skills heading since 2026-12-02 (the user's ask), when Reflection
        // auto-run went back to /skills' Reflection tab.
        [SettingsField.AgentSkills, SettingsField.SkillEditor, SettingsField.CommandEditor],
        // Hugging Face (2026-12-05, the user's ask): on Apps after Obsidian, the tools' switch and the key /hf and the tools send.
        [SettingsField.HuggingFaceTools, SettingsField.HuggingFaceApiKey],
    ];

    /// <summary>
    /// The rows of <c>/mcp</c>' Options tab (2026-09-20), the <see cref="ToolsTabFields"/> shape with one list:
    /// the master switch <c>MCP servers</c> first, then <c>MCP connect timeout (s)</c>. With <see cref="TabFields"/>,
    /// <see cref="SkillsTabFields"/> and <see cref="ToolsTabFields"/> they are every <see cref="SettingsField"/> once (pinned);
    /// the flat no-pane list keeps them all.
    /// </summary>
    public static readonly IReadOnlyList<IReadOnlyList<SettingsField>> McpTabFields =
    [
        [SettingsField.McpServers, SettingsField.McpConnectTimeoutSeconds, SettingsField.McpKeepInSessions],
    ];

    /// <summary>
    /// The rows of <c>/commands</c>' Options tab (2026-11-29, the user's ask), the <see cref="McpTabFields"/> shape with one list: <c>Global
    /// commands</c>. With the other tab lists they are every <see cref="SettingsField"/> once (pinned).
    /// </summary>
    public static readonly IReadOnlyList<IReadOnlyList<SettingsField>> CommandsTabFields =
    [
        [SettingsField.GlobalCommands],
    ];

    private readonly IAnsiConsole _console;
    private readonly AppSettings _settings;
    private readonly Func<SettingsField, string?> _overriddenBy;
    private readonly InputLine _input;
    private readonly TranscriptRenderer _transcript;
    private readonly SpeechSession _speech;
    private readonly MenuPane _pane;
    private readonly Func<CancellationToken, Task<string?>>? _browseFolder;
    private readonly Func<string, CancellationToken, Task<string?>>? _browseVault;
    private readonly Action<string>? _openFile;
    private readonly Func<Sql.SqlNamedConnection, CancellationToken, Task<Sql.SqlRun>> _testSqlConnection;
    private readonly Func<Oracle.OracleNamedConnection, CancellationToken, Task<Sql.SqlRun>> _testOracleConnection;
    private readonly Func<MySql.MySqlNamedConnection, CancellationToken, Task<Sql.SqlRun>> _testMySqlConnection;
    private readonly Func<Unc.UncNamedShare, CancellationToken, Task<Unc.UncResult<int>>> _testUncShare;
    private readonly Func<Comfy.ComfyClient?> _comfyClient;
    private readonly Func<CancellationToken, Task<(bool Ok, string Text)>> _testHomeAssistant;
    private readonly Func<IReadOnlyList<Printing.PrinterInfo>> _printers;
    // The skills a botchat sees, for the limited-skills checklist (2026-09-27); none when the host gives no catalog.
    private readonly Func<IReadOnlyList<Skills.Skill>> _botChatSkills;
    // The main chat's tool groups less memory and skills, for the limited-tools checklist (2026-10-04); none when the host gives none.
    private readonly Func<IReadOnlyList<ToolGroup>> _botChatTools;
    private readonly Func<string, string?> _locateBrowser;
    private readonly Func<IReadOnlySet<string>> _installedShells;
    private readonly Func<IReadOnlySet<string>> _installedLanguages;
    // Set for the visit of a /settings opened while a reply runs (ShowAsync's midTurn): the rows
    // that would reconnect, switch the profile, move the sandbox or reshape the history answer
    // NotWhileReplyRunsNotice instead, and no voice preview plays over the reply's speech.
    // Since 2026-10-12 (the user's ask) asked live (ReplyRun): a pane the reply ended under opens those rows where it stands.
    private ReplyRun _reply;

    /// <summary>The voice picker's preview chain (see <see cref="TryPickVoiceAsync"/>): one step per highlight, run one after the other.</summary>
    private Task _preview = Task.CompletedTask;

    /// <summary>The latest highlight's number; a step whose number is older is superseded and stays silent.</summary>
    private int _previewSerial;

    /// <param name="overriddenBy">The variable or flag that outranks the saved value of a field this launch, or null.</param>
    /// <param name="speech">Lists the voices for the picker and speaks its preview.</param>
    /// <param name="pane">The menu host in the bottom pane; disabled (no pane), every list is a Spectre prompt.</param>
    /// <param name="locateBrowser">What the empty <c>Web › Browser path</c> row names: the headless browser auto-detection finds (<see cref="Web.IHeadlessBrowser.Locate"/>); null = the real one.</param>
    /// <param name="installedShells">The shells the <c>Shell default</c> picker marks as found (their <see cref="Shell.ShellKinds.Names"/> words; the screen's <see cref="Shell.Interpreters"/>, 2026-09-21); null = all three marked found.</param>
    /// <param name="installedLanguages">The languages the <c>Shell › Code languages</c> list marks as found (their <see cref="Shell.CodeLanguages.Names"/> words); null = all three marked found.</param>
    /// <param name="testSqlConnection">What the <c>SQL add connection</c> summary's test runs over the unsaved draft (later on 2026-09-23), its typed password in it as a plain <c>file</c> value; null = a real <see cref="Sql.SqlAccess"/> run of <see cref="SqlTestQuery"/>.</param>
    /// <param name="testOracleConnection">What the <c>Oracle add connection</c> summary's test runs over the unsaved draft (2026-09-30), its typed password in it as a plain <c>file</c> value; null = a real <see cref="Oracle.OracleAccess"/> run (<see cref="TestOracleConnectionAsync"/>).</param>
    /// <param name="testMySqlConnection">What the <c>MySQL add connection</c> summary's test runs over the unsaved draft (2026-09-30); null = a real <see cref="MySql.MySqlAccess"/> run (<see cref="TestMySqlConnectionAsync"/>).</param>
    /// <param name="testUncShare">What the <c>UNC add share</c> summary's test runs over the unsaved draft (2026-09-30): how many entries the root lists under the draft's account; null = a real <see cref="Unc.UncAccess"/> run (<see cref="TestUncShareAsync"/>). It never writes.</param>
    /// <param name="openFile">What the SQL tab's edit rows open <c>sql.json</c> with (2026-09-23): the screen's editor opener; null = the rows say there is none.</param>
    /// <param name="browseFolder">The folder picker the <c>Working directory (cwd)</c> row opens (2026-09-22, the user's ask): the screen's <c>/cwd browse</c> tree, returning what to save — <c>""</c> for the profile's folder, a full path, or null for nothing chosen. Null (and a console with no pane) falls back to the typed path the row asked for until then.</param>
    public SettingsMenu(IAnsiConsole console, AppSettings settings, Func<SettingsField, string?> overriddenBy, InputLine input, TranscriptRenderer transcript, SpeechSession speech, MenuPane pane, Func<string, string?>? locateBrowser = null, Func<IReadOnlySet<string>>? installedShells = null, Func<IReadOnlySet<string>>? installedLanguages = null, Func<CancellationToken, Task<string?>>? browseFolder = null, Func<string, CancellationToken, Task<string?>>? browseVault = null, Action<string>? openFile = null, Func<Sql.SqlNamedConnection, CancellationToken, Task<Sql.SqlRun>>? testSqlConnection = null, Func<Comfy.ComfyClient?>? comfyClient = null, Func<IReadOnlyList<Skills.Skill>>? botChatSkills = null, Func<CancellationToken, Task<(bool Ok, string Text)>>? testHomeAssistant = null, Func<IReadOnlyList<Printing.PrinterInfo>>? printers = null, Func<Oracle.OracleNamedConnection, CancellationToken, Task<Sql.SqlRun>>? testOracleConnection = null, Func<MySql.MySqlNamedConnection, CancellationToken, Task<Sql.SqlRun>>? testMySqlConnection = null, Func<Unc.UncNamedShare, CancellationToken, Task<Unc.UncResult<int>>>? testUncShare = null, Func<IReadOnlyList<ToolGroup>>? botChatTools = null)
    {
        // Print › Default printer's picker (2026-09-28): the screen's spooler in the app; none otherwise, so a test never lists the machine's.
        _printers = printers ?? (() => []);
        // The ComfyUI client the add-workflow wizard lists the server's models and runs its test with (later on 2026-09-24): the screen's, so a stub reaches it in tests; null = none, the wizard says there is no server.
        _comfyClient = comfyClient ?? (() => null);
        // HomeAssistant › Test connection (2026-09-28): the screen's session in the app; a session over the saved settings otherwise.
        _testHomeAssistant = testHomeAssistant ?? (token => HomeAssistant.HaSession.TestAsync(() => settings.Current, token));
        _botChatSkills = botChatSkills ?? (() => []);
        _botChatTools = botChatTools ?? (() => []);
        _testSqlConnection = testSqlConnection ?? TestSqlConnectionAsync;
        _testOracleConnection = testOracleConnection ?? TestOracleConnectionAsync;
        _testMySqlConnection = testMySqlConnection ?? TestMySqlConnectionAsync;
        _testUncShare = testUncShare ?? TestUncShareAsync;
        _browseFolder = browseFolder;
        _openFile = openFile;
        _browseVault = browseVault;
        _locateBrowser = locateBrowser ?? new Web.HeadlessBrowser().Locate;
        _installedShells = installedShells ?? (() => new HashSet<string>(Shell.ShellKinds.Names, StringComparer.Ordinal));
        _installedLanguages = installedLanguages ?? (() => new HashSet<string>(Shell.CodeLanguages.Names, StringComparer.Ordinal));
        _console = console ?? throw new ArgumentNullException(nameof(console));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _overriddenBy = overriddenBy ?? throw new ArgumentNullException(nameof(overriddenBy));
        _input = input ?? throw new ArgumentNullException(nameof(input));
        _transcript = transcript ?? throw new ArgumentNullException(nameof(transcript));
        Flow = _transcript;
        _speech = speech ?? throw new ArgumentNullException(nameof(speech));
        _pane = pane ?? throw new ArgumentNullException(nameof(pane));
        // A prefix dropped from the saved list (the pane's remove, /settings › Changed's reset, a section pull's overwrite) loses the
        // session's copy Allow always made, so it asks again (2026-11-23, Shell.CommandAllowList.ForgetDropped). One rule for every path.
        _settings.Changed += saved => SessionAllows?.ForgetDropped(saved.ShellCommandAllowed ?? []);
    }

    /// <summary>Where a notice goes: the pane's status line while a menu is open there, else the transcript.</summary>
    private INoticeSink Sink => _pane.IsOpen ? _pane : Flow;

    /// <summary>
    /// Where a line goes when no pane is open to take it: the transcript by default; the screen
    /// sets its deferring sink, so a picker that closes with its answer (<c>/reasoning</c> from
    /// a pane opened mid-turn) never writes into a streaming reply from the key-reading task.
    /// </summary>
    public INoticeSink Flow { get; set; }

    /// <summary>A notice on the pane while it is open, else the transcript (2026-12-13: Model ID's picker after a Server change).</summary>
    internal void Notice(string text) => Sink.Notice(text);

    /// <summary>The server in use as this visit opened (<see cref="ServerInUse"/>, 2026-12-13, review #9).</summary>
    private (string Url, string Key) _serverAtVisit;

    /// <summary>
    /// Whether <c>Model › Server</c> moved during this visit (2026-12-13, review #9): a server pick only saves and the reconnect waits for the
    /// pane's close, so the session still lists the old server's models.
    /// </summary>
    internal bool ServerMovedThisVisit => ServerInUse() != _serverAtVisit;

    /// <summary>When the server lists nothing the voice row falls back to a typed name.</summary>
    public static string VoicesUnavailableNotice(string detail) => $"{NoticeGlyphs.Tts}The TTS server did not list voices ({detail}); type a voice name.";

    // ── Pinned statics ──────────────────────────────────────────────────────

    /// <summary>The prompt host's title: the label and the keys, three spaces apart (<c>Settings   Enter = edit or toggle · ESC = close</c>).</summary>
    public static string PromptTitle(string label, string keys) => label + "   " + keys;

    /// <summary>
    /// The pane this menu is editing for, the first word of every second level's label: <see cref="Title"/>
    /// (<c>Settings › Web › Browser mode</c>), or <see cref="ToolsText.Label"/> while <see cref="ToolsMenu"/> hosts the
    /// Ask / Files / Web rows (<c>Tools › Web › Browser mode</c>, 2026-09-19); that host sets it for its run and restores it.
    /// </summary>
    public string Root { get; set; } = Title;

    /// <summary>
    /// What Enter on the <c>Common › Sampling</c> row opens (2026-09-28): the screen's <see cref="SamplingMenu.ShowAsync"/>, set
    /// once the screen has built it; null (a test's menu) opens nothing.
    /// </summary>
    public Func<CancellationToken, Task>? SamplingPane { get; set; }

    /// <summary>
    /// What Alt+W on the Web UI tab opens (2026-12-18, the user's ask: the tab's settings and the sign-in links are on two panes): the screen's
    /// <c>/webui</c> pane over this one, the server first brought in step with what the tab just changed. Null where there is no server: neither the key nor its hint.
    /// </summary>
    public Func<CancellationToken, Task>? WebUiPane { get; set; }

    /// <summary>
    /// The embedded model's catalog and installs (2026-09-29), set by the screen: the Embedded model tab's live rows and the
    /// catalog picker read it. Null offers the picker nothing (headless, tests without one).
    /// </summary>
    public NeonSidekick.EmbeddedLlm.IEmbeddedLlm? EmbeddedLlm { get; set; }

    /// <summary>The effective settings (saved plus this launch's overrides), set by the screen; the saved ones when unset. What the embedded rows resolve the backend under.</summary>
    public Func<AppSettingsData>? Effective { get; set; }

    /// <summary>
    /// The embedded model the session is on and the context it started with (2026-12-06, the user's ask: <c>/server</c>'s row for it reads its
    /// real context, not an estimate), set by the screen by <c>/hf</c>'s rule (<see cref="ChatScreen.RunningEmbeddedContext"/>); null when the
    /// session is on no embedded model. Unset (headless, tests without it): every installed row estimates.
    /// </summary>
    public Func<(string ModelId, long Tokens)?>? RunningContext { get; set; }

    /// <summary>
    /// The Claude Code CLI's lookup (2026-12-05, the user's ask: the path in <c>Claude Code executable</c>'s band), set by the screen:
    /// <see cref="Claude.ClaudeExecutable.Locate"/> over the machine's PATH. Null (the tests unless one sets a fake) is no Found line.
    /// </summary>
    public Func<string?, string?>? LocateClaude { get; set; }

    /// <summary>
    /// The loaded model's name and context window in tokens (0 unknown), for <c>Plan size limit</c>'s band (2026-12-08, the user's mockup: whether the
    /// window cuts what a Ralph pass sends whole); the screen's, read at each draw. Null: no such line (headless, tests unless one sets it).
    /// </summary>
    public Func<(string? Model, int Tokens)>? ModelWindow { get; set; }

    /// <summary>The visit's lookup (2026-12-05): the value it ran for and what it found, so the band looks once per value, not per draw.</summary>
    private (string? Value, string? Found)? _claudeFound;

    /// <summary>
    /// Whether a private conversation holds the model's learning back now (2026-11-30): private without <c>Private learning</c>, so <c>skill_editor</c>
    /// is withheld and automatic reflection skips. The Skills menu's notes say so; null (the tests) is never.
    /// </summary>
    public Func<bool>? HoldsLearningBack { get; set; }

    /// <summary>
    /// The screen's shell allow list (2026-11-23, the user's ask), set by the screen: the allowed-commands list shows its session-only
    /// prefixes under <see cref="SessionAllowsHeading"/> and forgets one there, and a drop from the saved list forgets the session's copy.
    /// Null (headless, tests without one) shows the saved list alone.
    /// </summary>
    public Shell.CommandAllowList? SessionAllows { get; set; }

    private AppSettingsData EffectiveNow() => Effective?.Invoke() ?? _settings.Current;

    /// <summary>
    /// Run before the catalog removes a model (2026-09-29, the user's ask), set by the screen: a download of that model under
    /// way is stopped and awaited, so no file is still open when its folder goes. Null does nothing (tests without one).
    /// </summary>
    public Func<NeonSidekick.EmbeddedLlm.EmbeddedModel, CancellationToken, Task>? BeforeEmbeddedRemove { get; set; }

    /// <summary>Set when a removal cleared the saved Model › Server and model (the model in use went): <see cref="ShowAsync(CancellationToken, bool)"/> then reports an LLM change.</summary>
    private bool _embeddedLlmCleared;

    /// <summary>The model a use or an install on the catalog picker chose, for the screen to download and connect once the pane is closed.</summary>
    private NeonSidekick.EmbeddedLlm.EmbeddedModel? _pendingEmbeddedModel;

    /// <summary>The model the catalog picker handed over (and forgets it), or null: the screen installs it when need be and connects to it.</summary>
    public NeonSidekick.EmbeddedLlm.EmbeddedModel? TakePendingEmbeddedModel()
    {
        var pending = _pendingEmbeddedModel;
        _pendingEmbeddedModel = null;
        return pending;
    }

    /// <summary>The <c>Embedded catalog</c> row with no embedded model offered, or before the catalog is read. Pinned.</summary>
    public const string EmbeddedModelsDoorLabel = "(Enter to install, use or remove)";

    /// <summary>
    /// How a <c>Embedded context size</c> of 0 shows: the largest context the VRAM budget holds, up to the model's own window
    /// ("the model's own" until later on 2026-09-29, when the user asked for the context to shrink to a budget). Pinned.
    /// </summary>
    public const string EmbeddedContextFitLabel = "fit";

    /// <summary>
    /// The catalog's title (2026-12-23, the user's ask): <c>Settings › Local › Catalog</c>, the same from <c>/settings</c>, <c>/server</c>,
    /// <c>/hf</c> and <c>/catalog</c>. Pinned.
    /// </summary>
    public static string EmbeddedCatalogCrumb => GroupCrumb(SettingsTab.Embedded) + " › " + RowName(SettingsField.EmbeddedModels, EmbeddedTabTitle);

    /// <summary>The catalog picker's keys (2026-09-29).</summary>
    public const string EmbeddedModelsKeys = NeonSidekick.EmbeddedLlm.EmbeddedModelFilter.CatalogKeys + " · Esc = back";   // no Enter = choose since 2026-12-09 (Item #15: 119 cells)
    public const string UseNowRow = "Use now";
    public const string BackRow = "Back";

    /// <summary><see cref="Breadcrumb"/> under <see cref="Root"/>.</summary>
    private string Crumb(string label) => Root + " › " + label;

    // A row's page opened by a command of its own (OwnPageAsync): its Esc closes the pane.
    private bool _ownPage;

    /// <summary><paramref name="keys"/> for the page on show: <c>Esc = close</c> in place of <c>Esc = back</c> while a command opened it alone.</summary>
    private string OwnKeys(string keys) => _ownPage ? MenuFilter.Closing(keys) : keys;

    /// <summary>
    /// A row's page (2026-12-20, the UI polish): from a command (<paramref name="own"/>) it wears the title it has inside its pane, under
    /// <paramref name="tab"/>'s crumb, and the pane closes as it ends; inside the pane it is just the page.
    /// </summary>
    private async Task<bool> OwnPageAsync(SettingsTab tab, bool own, Func<Task<bool>> page)
    {
        if (!own)
        {
            return await page().ConfigureAwait(false);
        }

        string root = Root;
        Root = GroupCrumb(tab);
        _ownPage = true;
        try
        {
            return await page().ConfigureAwait(false);
        }
        finally
        {
            _ownPage = false;
            Root = root;
            _pane.Close();
        }
    }

    /// <summary>Whether a change to <paramref name="field"/> needs the LLM session rebuilt.</summary>
    public static bool IsLlmField(SettingsField field) =>
        field is SettingsField.LlmUrl or SettingsField.LlmModel or SettingsField.LlmServers
            or SettingsField.LlmRequestTimeoutSeconds or SettingsField.LlmTurnTimeoutSeconds or SettingsField.LlmContextLength or SettingsField.LlmReasoning
            or SettingsField.AnthropicApi or SettingsField.AnthropicApiKey or SettingsField.AnthropicApiMaxTokens or SettingsField.AnthropicApiPromptCaching or SettingsField.ClaudeCodeServer
            or SettingsField.OpenAIApi or SettingsField.OpenAIApiKey or SettingsField.OpenAIApiMaxTokens or SettingsField.OpenAIApiOrganization or SettingsField.OpenAIApiProject
            or SettingsField.GeminiApi or SettingsField.GeminiApiKey or SettingsField.OpenRouterApi or SettingsField.OpenRouterApiKey   // 2026-12-11
            or SettingsField.EmbeddedLlmServer or SettingsField.EmbeddedModels or SettingsField.EmbeddedBackend or SettingsField.EmbeddedContextSize or SettingsField.EmbeddedGpuLayers or SettingsField.EmbeddedVramBudget or SettingsField.EmbeddedVision
            or SettingsField.EmbeddedDrafter or SettingsField.EmbeddedVramOnly or SettingsField.DockerServers
            or SettingsField.EmbeddedKvCache;   // 2026-12-02: it changes the launch (the fit target with it)

    /// <summary>Whether a change to <paramref name="field"/> needs the speech session re-probed.</summary>
    public static bool IsTtsField(SettingsField field) =>
        field is SettingsField.TtsHttpUrl or SettingsField.TtsVoice or SettingsField.TtsOutput or SettingsField.TtsSpeed
            or SettingsField.TtsVoice2 or SettingsField.TtsVoiceMix or SettingsField.TtsSource or SettingsField.TtsVoicePreset;

    /// <summary>Whether a change to <paramref name="field"/> needs the voice session re-probed (the wake word is part of it).</summary>
    public static bool IsVoiceField(SettingsField field) =>
        field is SettingsField.SttInput or SettingsField.SttPushToTalkKey or SettingsField.SttWhisperModel
            or SettingsField.SttWake or SettingsField.SttWakePhrase or SettingsField.SttInterrupt or SettingsField.SttInterruptEchoGuard
            or SettingsField.SttInterruptConfirmMs or SettingsField.SttVoskModel;

    /// <summary>Whether a change to <paramref name="field"/> connects or disconnects the MCP servers (2026-09-20): the master switch alone — the timeout is read at the next connect.</summary>
    public static bool IsMcpField(SettingsField field) => field is SettingsField.McpServers;

    /// <summary>Whether a change to <paramref name="field"/> starts, stops or restarts the Web UI's server (2026-10-14): its three rows.</summary>
    public static bool IsWebUiField(SettingsField field) => field is SettingsField.WebUi or SettingsField.WebUiPort or SettingsField.WebUiReach;

    /// <summary>
    /// Whether a change to <paramref name="field"/> changes what the voice sessions load for the Web UI (2026-11-13, the webui-voice plan): the inputs of
    /// <see cref="WebVoiceMode.Wanted"/>, <see cref="SettingsField.WebUi"/>, <see cref="SettingsField.WebUiVoice"/> and, since 2026-11-14,
    /// <see cref="SettingsField.WebUiChatControls"/> (the Chat tab: no models load without it). Each adds
    /// <see cref="SettingsChanges.Tts"/> | <see cref="SettingsChanges.Voice"/> wherever a field maps to its changes, and is refused under a reply.
    /// </summary>
    public static bool IsWebVoiceField(SettingsField field) => field is SettingsField.WebUi or SettingsField.WebUiVoice or SettingsField.WebUiChatControls;

    /// <summary>The settings-menu wording for a bad wake phrase. Pinned.</summary>
    public const string WakePhraseError = "must be one to three words of letters";

    /// <summary>
    /// Whether <paramref name="phrase"/> can be the wake phrase: one to three words of letters
    /// only, after <see cref="WakeWordMatch.NormalizePhrase"/>. Digits and punctuation never
    /// come back from the recogniser as such, so a phrase holding them could never be heard.
    /// </summary>
    public static bool IsWakePhraseCandidate(string? phrase)
    {
        string normalized = WakeWordMatch.NormalizePhrase(phrase);
        if (normalized.Length == 0)
        {
            return false;
        }

        var words = normalized.Split(' ');
        if (words.Length > 3)
        {
            return false;
        }

        foreach (var word in words)
        {
            foreach (char c in word)
            {
                if (!char.IsLetter(c))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// The keys the push-to-talk picker offers, in row order: the function keys a terminal
    /// actually passes through (F11 is fullscreen, F12 is taken by most of them) and the
    /// navigation cluster the input line does nothing with while it is empty. F4 is the default.
    /// F9 and F10 went on 2026-10-05 (the user's pick): they are the <c>/camera snap</c> and <c>/screen</c> chords
    /// (<see cref="Keys.ShortcutLine"/>), and a profile that saved either falls back to F4 with the warning.
    /// </summary>
    public static readonly ConsoleKey[] PushToTalkKeys =
    {
        ConsoleKey.F1, ConsoleKey.F2, ConsoleKey.F3, ConsoleKey.F4, ConsoleKey.F5,
        ConsoleKey.F6, ConsoleKey.F7, ConsoleKey.F8,
        ConsoleKey.Insert, ConsoleKey.Home, ConsoleKey.End, ConsoleKey.PageUp, ConsoleKey.PageDown,
    };

    /// <summary>Whether <paramref name="key"/> can be the push-to-talk key: one of <see cref="PushToTalkKeys"/>. A saved name outside the list falls back to F4 (<see cref="VoiceSession.ParsePushToTalk"/>).</summary>
    public static bool IsPushToTalkCandidate(ConsoleKey key) => Array.IndexOf(PushToTalkKeys, key) >= 0;

    /// <summary>The key of <see cref="PushToTalkKeys"/> called <paramref name="name"/> (any case), or null: by its name alone, since an enum's parse would take a number too. Pure.</summary>
    public static ConsoleKey? PushToTalkKeyNamed(string? name)
    {
        int at = Array.FindIndex(PushToTalkKeys, key => string.Equals(key.ToString(), (name ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
        return at < 0 ? null : PushToTalkKeys[at];
    }

    /// <summary>The spaces between the longest label and its value.</summary>
    private const int LabelGap = 2;

    /// <summary>
    /// The label column of a settings row: the longest <see cref="FieldName"/> ("Model › Request timeout (s)", 23)
    /// plus <see cref="LabelGap"/> before the value — computed, so a renamed row can never close the gap.
    /// </summary>
    public static readonly int LabelWidth = Fields.Max(f => FieldName(f).Length) + LabelGap;

    /// <summary>The label column of one tab on the pane: that tab's longest <see cref="FieldName"/> plus <see cref="LabelGap"/>, so a short tab reads tight.</summary>
    public static int TabLabelWidth(SettingsTab tab) => LabelWidthOf(TabFields[(int)tab]);

    /// <summary>The label column of any list of rows (a <see cref="TabFields"/> or <see cref="ToolsTabFields"/> tab): the longest <see cref="FieldName"/> plus <see cref="LabelGap"/>.</summary>
    public static int LabelWidthOf(IReadOnlyList<SettingsField> fields, string? tabTitle = null)
    {
        ArgumentNullException.ThrowIfNull(fields);
        return fields.Max(f => (tabTitle is null ? FieldName(f) : RowName(f, tabTitle)).Length) + LabelGap;
    }

    /// <summary>The first row's label: the loaded profile's name, padded like every other row, its directory dim in parentheses after it. Pinned.</summary>
    public static string ProfileLabel(string profileName, string profileDirectory) => ProfileLabel(profileName, profileDirectory, LabelWidth);

    /// <summary>The profile row padded to <paramref name="width"/> (a tab's column on the pane).</summary>
    public static string ProfileLabel(string profileName, string profileDirectory, int width) =>
        Markup.Escape(FieldName(SettingsField.Profile).PadRight(width))
        + Theme.ColorMarkup(Theme.Ink, profileName)
        + Theme.DimMarkup(" (" + profileDirectory + ")");

    /// <summary>The list for a console without menus: <c>profiles: default (current), work</c>. Pinned.</summary>
    public static string ProfileListLine(IReadOnlyList<string> names, string current)
    {
        ArgumentNullException.ThrowIfNull(names);
        return "profiles: " + string.Join(", ", names.Select(n => Profiles.NameEquals(n, current) ? n + " (current)" : n));
    }

    public static string AlreadyCurrentNotice(string profileName) => $"({NoticeGlyphs.Profile}already on profile \"{profileName}\")";

    /// <summary>
    /// The picker's name column: the longest built-in server name, <see cref="Llm.Anthropic.ClaudeApi.ServerName"/> ("Anthropic API", since 2026-10-04),
    /// plus two; 11 until then, <see cref="LlmServer.PortNames"/>' "LM Studio" / "llama.cpp" plus two. The column's floor since 2026-12-10 (the user's
    /// pick): a section's column widens to its widest name plus two (<see cref="ServerLabels"/>), so a saved name up to 32 shows whole; cut to it with
    /// <c>…</c> from 2026-12-09 (Item #6) until then.
    /// </summary>
    public const int ServerNameWidth = 15;

    /// <summary>
    /// A server's name in the picker's name column of <paramref name="width"/> cells, padded in cells; a name past <c>width - 2</c> is cut with
    /// <c>…</c>, a guard only (the column is measured to fit).
    /// </summary>
    private static string ServerNameCell(string name, int width)
    {
        string cut = TextCells.Width(name) > width - 2 ? UI.ScreenPane.Fit(name, Math.Max(1, width - 2)) : name;
        return cut + new string(' ', Math.Max(0, width - TextCells.Width(cut)));
    }

    /// <summary>The name column a name needs: its cells and two, never under <see cref="ServerNameWidth"/>.</summary>
    private static int NameColumn(string name) => Math.Max(ServerNameWidth, TextCells.Width(name) + 2);

    /// <summary>A server picker row on its own: the name padded (wider for a long name), the URL in ink, the probe's detail dimmed. Pinned.</summary>
    public static string ServerLabel(LlmServer server) => ServerLabel(server, whereWidth: 0, detailWidth: 0);

    /// <summary>
    /// Whether <paramref name="server"/> is an embedded row (2026-12-06): under the Embedded heading it drops the name column, right-aligns its
    /// size and may carry a context cell.
    /// </summary>
    private static bool IsEmbeddedRow(LlmServer server) => NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(server.BaseUrl);

    /// <summary>
    /// A server picker row whose URL (or, for an embedded model, the model's name) is padded to
    /// <paramref name="whereWidth"/> cells, so every row's detail starts in one column (2026-09-29, the user's ask: the
    /// embedded rows' names and the servers' URLs made the details ragged), and whose detail is padded to
    /// <paramref name="detailWidth"/> ahead of the capability columns an embedded model carries
    /// (<see cref="NeonSidekick.EmbeddedLlm.EmbeddedLlmText.CapabilityColumns"/>: the drafter, vision and tools marks, later that day, the user's asks),
    /// led by <paramref name="fit"/>'s mark when given (2026-11-16, plan lucid-roaming-lantern #43). <paramref name="inUse"/> (2026-11-30, the
    /// user's pick of three mocks) draws the name and the URL or model in <see cref="Theme.MarkedMarkup"/>, the Bench grid's mark for your
    /// setup: nothing added, so no column moves. Since 2026-12-06 (the user's asks) an embedded row's size is right-aligned in
    /// <paramref name="detailWidth"/>, so the sizes line up; <paramref name="headed"/> (under the Embedded heading, which says it) leaves its
    /// <c>Embedded</c> name out (a Docker row's <c>Docker</c> too since 2026-12-09, Item #3, the user's ask: the Docker heading says it, and the
    /// <c>docker:&lt;container&gt;</c> address stays whole, what <c>/server docker:&lt;name&gt;</c> takes); and <paramref name="context"/>, the context it
    /// would get, sits in a cell of <paramref name="contextWidth"/> before the fit mark. <paramref name="nameWidth"/> (2026-12-10, the user's pick) is
    /// the name column, the section's widest name plus two; -1, the row's own name's (<see cref="NameColumn"/>). Pinned.
    /// </summary>
    public static string ServerLabel(LlmServer server, int whereWidth, int detailWidth, NeonSidekick.EmbeddedLlm.FitMark? fit = null, bool inUse = false,
        bool headed = false, string? context = null, int contextWidth = 0, int nameWidth = -1, int embeddedNameWidth = EmbeddedModelNameFloor)
    {
        ArgumentNullException.ThrowIfNull(server);
        var (where, quant) = ServerWhereParts(server, embeddedNameWidth);
        string pad = new(' ', Math.Max(0, whereWidth - TextCells.Width(where + quant)));
        bool embedded = IsEmbeddedRow(server);
        var model = embedded ? EmbeddedRowModel(server) : null;
        string name = headed && (embedded || NeonSidekick.Docker.DockerEndpoint.IsDocker(server.BaseUrl)) ? ""
            : ServerNameCell(server.Name, nameWidth < 0 ? NameColumn(server.Name) : nameWidth);
        string detail = RowDetail(server);
        string lead = embedded ? new string(' ', Math.Max(0, detailWidth - TextCells.Width(detail))) : "";   // the size right-aligned
        // A saved self-hosted server that didn't answer (2026-12-09, Item #6) is listed dim, its detail the probe's reason.
        bool silent = !server.Result.Exists && SelfHostedServers.IsSelfHosted(server.BaseUrl);
        string marked = inUse ? Theme.MarkedMarkup(name) + Theme.MarkedMarkup(where)
            : silent ? Theme.DimMarkup(name) + Theme.DimMarkup(where)
            : Markup.Escape(name) + Theme.ColorMarkup(Theme.Ink, where);
        return marked
            + Theme.DimMarkup(quant + pad + "  " + lead + detail)
            + Markup.Escape(NeonSidekick.EmbeddedLlm.EmbeddedLlmText.CapabilityColumns(model, detail, embedded ? TextCells.Width(detail) : detailWidth, model is null ? null : fit,
                context, model is null ? 0 : contextWidth));
    }

    /// <summary>
    /// The footer under the server picker for <paramref name="server"/> (2026-10-07, the user's ask: the row is the widest of all and
    /// its detail is cut first): <c>vLLM · http://10.0.0.5:8000/v1</c> (an embedded model's whole id after the sentinel), then the
    /// probe's whole detail and how many models it lists. The Claude Code server's says what it is in place of the detail its row shows
    /// (2026-12-06, <see cref="NeonSidekick.Claude.ClaudeCliText.BandDetail"/>). A model from your catalog adds <c>· hf</c> (2026-12-10, the user's pick:
    /// out of the row, whose size it pushed out of line). Pinned.
    /// </summary>
    public static MenuFooter ServerFooter(LlmServer server, IReadOnlyList<SelfHostedServer>? saved = null)
    {
        ArgumentNullException.ThrowIfNull(server);
        if (saved is not null && SelfHostedServers.IsSelfHosted(server.BaseUrl))
        {
            // A self-hosted row (2026-12-09, Item #6): the probe's whole detail, then whether a key is set and whether it's saved; no second model count.
            var entry = SelfHostedServers.Find(saved, server.BaseUrl);
            string key = string.IsNullOrWhiteSpace(entry?.ApiKey) ? LlmServerText.NoKey : LlmServerText.KeySet;
            return new MenuFooter(server.Name + " · " + server.BaseUrl, server.Result.Detail + " · " + key + " · " + (entry is null ? LlmServerText.NotSaved : LlmServerText.Saved));
        }

        var ids = server.Result.ModelIds;
        string where = NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(server.BaseUrl) && ids.Count > 0
            ? server.Name + " · " + ids[0]
            : server.Name + " · " + server.BaseUrl;
        string models = ids.Count switch
        {
            0 => "",
            1 => " · 1 model",
            _ => " · " + ids.Count.ToString(CultureInfo.InvariantCulture) + " models",
        };
        string detail = NeonSidekick.Claude.ClaudeCliEndpoint.IsClaudeCli(server.BaseUrl) ? NeonSidekick.Claude.ClaudeCliText.BandDetail : server.Result.Detail;
        string hf = IsYoursRow(server) ? " · " + NeonSidekick.EmbeddedLlm.EmbeddedLlmText.HfWord : "";
        return new MenuFooter(where, detail + hf + models);
    }

    /// <summary>
    /// A row's detail column: the probe's, but a self-hosted server that answered 401 or 403 reads <see cref="LlmServerText.NeedsKeyDetail"/> (2026-12-09,
    /// Item #6: short; the whole reason stays in the footer).
    /// </summary>
    private static string RowDetail(LlmServer server) =>
        server.Result.NeedsKey && SelfHostedServers.IsSelfHosted(server.BaseUrl) ? LlmServerText.NeedsKeyDetail : server.Result.Detail;

    /// <summary>Whether <paramref name="server"/> is an embedded row whose model is from your catalog (<c>hf</c>, 2026-12-10).</summary>
    private static bool IsYoursRow(LlmServer server) =>
        NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(server.BaseUrl) && EmbeddedRowModel(server) is { Yours: true };

    /// <summary>
    /// <c>/server</c>'s <see cref="LlmServerText.ManageRow"/>: a sentinel compared by reference, returned when picked. The Endpoints section's one
    /// action row since 2026-12-10 (the user's ask: <c>+ Type a URL…</c> went; the manager's Add reads a URL).
    /// </summary>
    public static readonly LlmServer ManageServersRow = new(new Uri("http://manage-servers.invalid/v1"), "", new ProbeResult(false, [], "", null, null));

    /// <summary>Whether a row is the Endpoints action row, <see cref="ManageServersRow"/>.</summary>
    public static bool IsServerActionRow(LlmServer server) => ReferenceEquals(server, ManageServersRow);

    /// <summary>
    /// <c>/server</c>'s <see cref="NeonSidekick.EmbeddedLlm.EmbeddedLlmText.ManageCatalogRow"/> ending the Embedded section (2026-12-10, the user's ask): a
    /// sentinel compared by reference, never returned; picked, it opens the catalog. Its URL names no place (and would read as Endpoints).
    /// </summary>
    public static readonly LlmServer ManageCatalogRow = new(new Uri("http://manage-catalog.invalid/v1"), "", new ProbeResult(false, [], "", null, null));

    /// <summary>
    /// <c>/server</c>'s <see cref="NeonSidekick.Docker.DockerServerText.ManageContainersRow"/> ending the Docker section (2026-12-10, the user's ask): a
    /// sentinel compared by reference, returned when picked (the screen opens <i>Docker server containers</i>, then lists the servers again). Its URL
    /// names no place.
    /// </summary>
    public static readonly LlmServer ManageContainersRow = new(new Uri("http://manage-containers.invalid/v1"), "", new ProbeResult(false, [], "", null, null));

    /// <summary>Whether a row is one of the picker's own rows, no server: the lead row and the three Manage rows, labelled by reference.</summary>
    private static bool IsPlaceholderRow(LlmServer server) =>
        ReferenceEquals(server, LeadServerRow) || ReferenceEquals(server, ManageServersRow) || ReferenceEquals(server, ManageCatalogRow)
        || ReferenceEquals(server, ManageContainersRow);

    /// <summary>The <see cref="ManageServersRow"/>'s band. Pinned.</summary>
    public const string ManageServersBand = "Add, change or remove saved servers and their keys";

    /// <summary>
    /// Whether <paramref name="server"/> stays under the typed <paramref name="filter"/>: its name, URL, detail or models hold it (2026-10-07), the band's words
    /// too (2026-12-06, Claude Code's; a model from your catalog's <c>hf</c>, and <c>yours</c>, its word until 2026-12-10).
    /// </summary>
    public static bool ServerMatches(string filter, LlmServer server)
    {
        ArgumentNullException.ThrowIfNull(server);
        string band = NeonSidekick.Claude.ClaudeCliEndpoint.IsClaudeCli(server.BaseUrl) ? " " + NeonSidekick.Claude.ClaudeCliText.BandDetail
            : IsYoursRow(server) ? " " + NeonSidekick.EmbeddedLlm.EmbeddedLlmText.HfWord + " yours" : "";
        // An embedded row by its model's name too, the alias and the catalog's (2026-12-11): the row's name is the server's.
        string names = NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(server.BaseUrl) && EmbeddedRowModel(server) is { } model
            ? " " + model.Display + (model.HasAlias ? " " + model.CatalogDisplay : "") : "";
        return MenuFilter.Matches(filter, server.Name, server.BaseUrl + " " + server.Result.Detail + band + names + " " + string.Join(' ', server.Result.ModelIds));
    }

    /// <summary>
    /// <see cref="PickServerAsync"/>'s lead row (2026-11-22): the sentinel the picker returns for it, compared by reference. Its URL names no
    /// place and is never asked; its label and band are the caller's.
    /// </summary>
    public static readonly LlmServer LeadServerRow = new(new Uri("http://lead.invalid/v1"), "", new ProbeResult(false, [], "", null, null));

    /// <summary>
    /// The Embedded section's note while the embedded server is offered and no model is installed (Item #19, a row until 2026-12-10, the user's pick:
    /// a dim note, then <see cref="ManageCatalogRow"/>, the one thing Enter opens there). Pinned.
    /// </summary>
    public const string EmptyEmbeddedLabel = "No embedded model installed (or /hf to find one)";

    /// <summary>
    /// The picker's rows: <see cref="ServerLabels"/> over the servers, with <paramref name="lead"/>'s label first when <paramref name="servers"/>
    /// starts with <see cref="LeadServerRow"/> (2026-11-22). The servers' columns are sized over the servers alone, never the lead's text.
    /// <paramref name="inUse"/> (2026-11-30) is the index into <paramref name="servers"/> of the row in use, marked; -1 for none.
    /// The Manage rows are <see cref="ServerLabels"/>' own wherever they sit (2026-12-10: the catalog's re-read put them mid-list and they showed their URLs).
    /// </summary>
    private static IReadOnlyList<string> ServerRows(IReadOnlyList<LlmServer> servers, (string Row, string Band)? lead, Func<LlmServer, NeonSidekick.EmbeddedLlm.FitMark?>? fit,
        int inUse = -1, bool headed = false, Func<LlmServer, string?>? context = null) =>
        lead is { } first && servers.Count > 0 && ReferenceEquals(servers[0], LeadServerRow)
            ? [inUse == 0 ? Theme.MarkedMarkup(first.Row) : Markup.Escape(first.Row), .. ServerLabels(servers.Skip(1).ToList(), fit, inUse - 1, headed, context)]
            : ServerLabels(servers, fit, inUse, headed, context);

    /// <summary>
    /// The picker's rows with the URL-or-model column as wide as its widest entry, and the details as wide as the widest one; an embedded
    /// row led by <paramref name="fit"/>'s mark for it when given (2026-11-16, #43). Since 2026-12-06 (the user's asks) the embedded rows' columns
    /// are measured among themselves and the others' among theirs when headed (each sits in its own section; unheaded, one list, one width over all
    /// rows, 2026-12-07, review #69); since 2026-12-09 (Item #3) each section's among its own rows (<see cref="ServerSection"/>: Docker's no longer
    /// as wide as an Endpoints or Frontier URL), <paramref name="headed"/> leaves the embedded and Docker
    /// rows' name out (<see cref="ServerLabel(LlmServer, int, int, NeonSidekick.EmbeddedLlm.FitMark?, bool, bool, string?, int)"/>), and
    /// <paramref name="context"/> gives an embedded row's context cell, as wide as the widest (no column when none has one).
    /// Since 2026-12-10: the Manage rows (<see cref="ManageServersRow"/>, <see cref="ManageCatalogRow"/>) are labelled by reference wherever they sit and
    /// never measured, so the real rows' columns are sized over themselves (the user's screenshot: after a catalog visit they read their <c>.invalid</c>
    /// URLs); and the name column is measured per section as the others are (the user's pick): the widest name shown plus two, never under
    /// <see cref="ServerNameWidth"/> (a row whose name a heading drops isn't measured).
    /// </summary>
    public static IReadOnlyList<string> ServerLabels(IReadOnlyList<LlmServer> servers, Func<LlmServer, NeonSidekick.EmbeddedLlm.FitMark?>? fit = null, int inUse = -1,
        bool headed = false, Func<LlmServer, string?>? context = null)
    {
        ArgumentNullException.ThrowIfNull(servers);
        int Widest(int section, Func<LlmServer, int> measure) =>
            servers.Where(s => !IsPlaceholderRow(s) && (!headed || SectionOf(s) == section)).Select(measure).DefaultIfEmpty(0).Max();
        int SectionOf(LlmServer s) => ReferenceEquals(s, LeadServerRow) ? -1 : ServerSection(s);
        // The embedded name column (2026-12-11, Item #9): measured over the embedded rows listed, as the section's other columns are.
        int embeddedName = EmbeddedNameColumn(servers.Where(s => !IsPlaceholderRow(s) && IsEmbeddedRow(s)).Select(EmbeddedRowModel).OfType<NeonSidekick.EmbeddedLlm.EmbeddedModel>());
        int WhereOf(LlmServer s) => ServerWhereParts(s, embeddedName) is var (where, quant) ? TextCells.Width(where + quant) : 0;
        int NameOf(LlmServer s) => headed && (IsEmbeddedRow(s) || NeonSidekick.Docker.DockerEndpoint.IsDocker(s.BaseUrl)) ? 0 : NameColumn(s.Name);
        var cells = servers.Select(s => IsEmbeddedRow(s) ? context?.Invoke(s) : null).ToList();
        int contextWidth = cells.Select(c => c is null ? 0 : TextCells.Width(c)).DefaultIfEmpty(0).Max();
        var widths = new[] { -1, 0, 1, 2, 3 }.ToDictionary(e => e, e => (Where: Widest(e, WhereOf), Detail: Widest(e, s => TextCells.Width(s.Result.Detail)),
            Name: Math.Max(ServerNameWidth, Widest(e, NameOf))));
        return servers.Select((s, i) => ReferenceEquals(s, ManageServersRow) ? Markup.Escape(LlmServerText.ManageRow)
            : ReferenceEquals(s, ManageCatalogRow) ? Markup.Escape(NeonSidekick.EmbeddedLlm.EmbeddedLlmText.ManageCatalogRow)
            : ReferenceEquals(s, ManageContainersRow) ? Markup.Escape(NeonSidekick.Docker.DockerServerText.ManageContainersRow)
            : widths[SectionOf(s)] is var (width, detailWidth, nameWidth)
                ? ServerLabel(s, width, detailWidth, fit?.Invoke(s), i == inUse, headed, cells[i], contextWidth, nameWidth, embeddedName)
                : "").ToList();
    }

    /// <summary>
    /// A row's second column: the server's URL, or an embedded model's name (2026-09-29: the sentinel names no place)
    /// padded to <paramref name="embeddedNameWidth"/> (<see cref="EmbeddedNameColumn"/>, 2026-12-11) with its quantisation after it, dim, as the catalog shows it (later
    /// that day, the user's call: the 12B's four builds share one name). The quantisation is empty for a URL.
    /// </summary>
    private static (string Where, string Quant) ServerWhereParts(LlmServer server, int embeddedNameWidth = EmbeddedModelNameFloor)
    {
        if (NeonSidekick.Docker.DockerEndpoint.ContainerOf(server.BaseUrl) is { } container)
        {
            // A chosen Docker container (2026-10-02): its name, the sentinel naming no place; no docker: before it since 2026-12-10 (the user's ask:
            // the Docker heading or the name column says it; /server docker:<name> still takes the prefix).
            return (container, "");
        }

        if (!NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(server.BaseUrl))
        {
            return (server.BaseUrl.ToString(), "");
        }

        return EmbeddedRowModel(server) is { } model
            ? (EmbeddedNameCell(model.Display, embeddedNameWidth), model.Quant)
            : (EmbeddedRowId(server), "");
    }

    /// <summary>The list for a console without menus: <c>LLM servers: LM Studio http://127.0.0.1:1234/v1, Ollama http://127.0.0.1:11434/v1</c>. Pinned.</summary>
    public static string ServerListLine(IReadOnlyList<LlmServer> servers)
    {
        ArgumentNullException.ThrowIfNull(servers);
        return "LLM servers: " + string.Join(", ", servers.Select(s => s.Name + " " + (NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(s.BaseUrl) ? EmbeddedRowName(s)
            : NeonSidekick.Docker.DockerEndpoint.ContainerOf(s.BaseUrl) is { } container ? NeonSidekick.Docker.DockerServerText.UrlDisplay(container) : s.BaseUrl.ToString())));
    }

    /// <summary>An embedded row's model as one phrase: its display name and quantisation from the catalog, else its id.</summary>
    private static string EmbeddedRowName(LlmServer server) =>
        EmbeddedRowModel(server) is { } model ? model.Display + " " + model.Quant : EmbeddedRowId(server);

    private static NeonSidekick.EmbeddedLlm.EmbeddedModel? EmbeddedRowModel(LlmServer server) => NeonSidekick.EmbeddedLlm.EmbeddedModelCatalog.Find(EmbeddedRowId(server));

    private static string EmbeddedRowId(LlmServer server) => server.Result.ModelIds.Count > 0 ? server.Result.ModelIds[0] : "";

    /// <summary><c>/server &lt;url&gt;</c> with something that is not an absolute http(s) URL. Pinned.</summary>
    public static string ServerUrlError(string detail) => $"Not a usable server URL: {detail}";

    /// <summary><c>/server &lt;url&gt;</c> naming a server that did not answer; it is saved anyway, like a configured URL. Pinned.</summary>
    public static string ServerNotAnsweringWarning(Uri baseUrl, string detail) =>
        $"{baseUrl} did not answer /v1/models ({detail}); using it anyway because you asked.";

    public static string SwitchedNotice(string profileName) => $"({NoticeGlyphs.Profile}switched to profile \"{profileName}\"; conversation cleared)";

    public static bool IsToggle(SettingsField field) =>
        field is SettingsField.TtsOutput or SettingsField.SttInput or SettingsField.SttWake or SettingsField.SttInterrupt
            or SettingsField.FileTreeShowSizes or SettingsField.LlmOfferTools or SettingsField.LlmOneLocalModel or SettingsField.LlmUseFunVerbs or SettingsField.LlmShowThinking or SettingsField.TranscriptCommandOutput or SettingsField.LlmPreserveThinking or SettingsField.LlmSamplingCards
            or SettingsField.WebTools or SettingsField.TtsVoicePreview or SettingsField.FileTools or SettingsField.AskUser or SettingsField.AskRepeatGuard
            or SettingsField.AgentSkills or SettingsField.GlobalSkills or SettingsField.GlobalCommands or SettingsField.ExternalSkills or SettingsField.ProjectSkills or SettingsField.ProjectFile or SettingsField.TranscriptMarkdown
            or SettingsField.FileAtMention or SettingsField.SkillHashMention or SettingsField.ReflectionAutoLearn or SettingsField.SkillEditor or SettingsField.CommandEditor
            or SettingsField.HideExitAutocomplete or SettingsField.EmojiPicker or SettingsField.InputGhost or SettingsField.ClearButton or SettingsField.MidiInput or SettingsField.CommandTypoIntercept or SettingsField.KeepMessageHistory or SettingsField.ShowHeader or SettingsField.ShowWorkingDirectory or SettingsField.ThemedExternalWindows or SettingsField.ThemedBackground or SettingsField.GradientRules or SettingsField.ReplyFooter or SettingsField.WebFooter or SettingsField.CheckForUpdatesAtStart
            or SettingsField.SessionLogging or SettingsField.SessionTool or SettingsField.SessionSaveThinking or SettingsField.PrivateAtStart or SettingsField.PrivateLearning
            or SettingsField.ToolsDollarMention or SettingsField.ShowFileDiffs or SettingsField.ReflectionIncludesSessions or SettingsField.ReflectionYieldsToTurns or SettingsField.ReflectionEditsSupportingFiles or SettingsField.McpServers or SettingsField.GitLibTools
            or SettingsField.LlmCompactShowSummary or SettingsField.ShellPreferNative or SettingsField.ShellIsolation
            or SettingsField.ObsidianTools or SettingsField.ObsidianAllowDelete or SettingsField.SqlTools or SettingsField.SqlPercentMention or SettingsField.ComfyTools or SettingsField.ComfyReinforceNegatives or SettingsField.ComfyShowPrompts or SettingsField.ComfyCaretMention or SettingsField.ComfyPictureStrip
            or SettingsField.BotChatImageAsync or SettingsField.BotChatMemory or SettingsField.BotChatVision or SettingsField.BotChatMultiEmbeddedKill
            or SettingsField.AnthropicApi or SettingsField.AnthropicApiPromptCaching or SettingsField.ClaudeCodeServer or SettingsField.OpenAIApi or SettingsField.GeminiApi or SettingsField.OpenRouterApi or SettingsField.EmbeddedVision or SettingsField.EmbeddedLlmServer or SettingsField.EmbeddedDrafter or SettingsField.EmbeddedVramOnly
            or SettingsField.EmbeddedWarmup
            or SettingsField.HomeAssistantTools or SettingsField.PrintTools or SettingsField.OracleTools or SettingsField.OraclePercentMention or SettingsField.MySqlTools or SettingsField.MySqlPercentMention
            or SettingsField.UncTools or SettingsField.UncWrites or SettingsField.UncStarMention
            or SettingsField.DockerTools or SettingsField.DockerWrites or SettingsField.DockerServers or SettingsField.DockerServerOneAtATime or SettingsField.DockerServerStopOnExit
            or SettingsField.CameraTools or SettingsField.CameraKeepInSessions or SettingsField.McpKeepInSessions or SettingsField.CameraWatchUnprompted or SettingsField.BotChatCamera or SettingsField.BotChatRecentContext
            or SettingsField.ScreenTools or SettingsField.ScreenPreview or SettingsField.ScreenKeepInSessions or SettingsField.ImageTools
            or SettingsField.SqliteTools or SettingsField.SqliteSandboxFiles or SettingsField.SqlitePercentMention
            or SettingsField.DuckDbTools or SettingsField.DuckDbSandboxFiles or SettingsField.DuckDbPercentMention
            or SettingsField.PostgresTools or SettingsField.PostgresPercentMention
            or SettingsField.YouTubeTools or SettingsField.YouTubeAutoplay or SettingsField.VideoTools or SettingsField.HuggingFaceTools
            or SettingsField.Advisors or SettingsField.AdvisorConfirm
            or SettingsField.ShoppingTools or SettingsField.EventLogTools or SettingsField.MonitorTools
            or SettingsField.WebUi or SettingsField.WebUiCommands or SettingsField.WebUiConnectionDetails or SettingsField.WebUiHomeControls or SettingsField.WebUiProfileTheme
            or SettingsField.WebUiChatControls or SettingsField.WebUiShoppingControls or SettingsField.WebUiYouTubeControls or SettingsField.WebUiBotCheckControl
            or SettingsField.WebUiVoice
            or SettingsField.TimerTools or SettingsField.FileDeletesToRecycleBin or SettingsField.FileCheckpoints or SettingsField.ClockTools or SettingsField.HelpTools
            or SettingsField.NetworkTools or SettingsField.ServiceTools or SettingsField.ServiceWrites
            or SettingsField.TaskTools or SettingsField.TaskWrites or SettingsField.DirectoryTools
            or SettingsField.PlanGapAskUser or SettingsField.CodeAuditAskUser or SettingsField.CodeAuditWebResearch or SettingsField.CodeAuditLowKeepsStreak
            or SettingsField.ConfirmFocusByChange;

    public static string FieldName(SettingsField field) => field switch
    {
        SettingsField.Profile => "Profile",
        SettingsField.ModelAvatar => "Model avatar",
        SettingsField.UserAvatar => "User avatar",
        SettingsField.LlmUrl => "Server",   // "LLM URL" until 2026-12-12 (the user's ask)
        SettingsField.LlmModel => "Model ID",   // "LLM model" until 2026-12-12 (the user's ask)
        SettingsField.LlmServers => Llm.LlmServerText.ListName,
        SettingsField.LlmRequestTimeoutSeconds => "Request timeout",   // "LLM request timeout (s)" until 2026-12-12 (the user's ask)
        SettingsField.LlmTurnTimeoutSeconds => "Turn timeout",   // "LLM turn timeout (s)" until 2026-12-12 (the user's ask)
        SettingsField.LlmContextLength => "Context length",   // "LLM context length" until 2026-12-12 (the user's ask)
        SettingsField.TtsHttpUrl => "TTS URL",   // "TTS HTTP URL" until 2026-12-12 (the user's ask)
        SettingsField.TtsSource => "TTS source",
        SettingsField.TtsVoice => "TTS voice",
        SettingsField.TtsVoicePreset => "TTS voice preset",
        SettingsField.TtsOutput => "TTS output",
        SettingsField.SttInput => "STT input",
        SettingsField.SttDestination => "STT destination",
        SettingsField.CameraTools => "Camera tools",
        SettingsField.CameraShutter => "Shutter",   // "Camera shutter" until 2026-12-12 (the user's ask)
        SettingsField.CameraPreview => "Preview",   // "Camera preview" until 2026-12-12 (the user's ask)
        SettingsField.CameraDevice => "Device",   // "Camera device" until 2026-12-12 (the user's ask)
        SettingsField.CameraResolution => "Resolution",   // "Camera resolution" until 2026-12-12 (the user's ask)
        SettingsField.CameraKeepInSessions => "Keep in sessions",   // "Camera keep in sessions" until 2026-12-12 (the user's ask)
        SettingsField.ScreenTools => "Screen tools",
        SettingsField.ScreenAsk => "Policy",   // "Screen policy" until 2026-12-12 (the user's ask)
        SettingsField.ScreenPreview => "Preview",   // "Screen preview" until 2026-12-12 (the user's ask)
        SettingsField.ScreenKeepInSessions => "Keep in sessions",   // "Screen keep in sessions" until 2026-12-12 (the user's ask)
        SettingsField.CameraWatchSeconds => "Watch interval",   // "Camera watch interval (s)" until 2026-12-12 (the user's ask)
        SettingsField.CameraWatchThreshold => "Watch change",   // "Camera watch change (%)" until 2026-12-12 (the user's ask)
        SettingsField.CameraWatchUnprompted => "Watch unprompted",   // "Camera watch unprompted" until 2026-12-12 (the user's ask)
        SettingsField.CameraWatchMinGapSeconds => "Watch min gap",   // "Camera watch min gap (s)" until 2026-12-12 (the user's ask)
        SettingsField.BotChatCamera => "Botchat camera",
        SettingsField.BotChatRecentContext => "Botchat recent context",
        SettingsField.SttWake => "STT wake",
        SettingsField.SttWakePhrase => "STT wake phrase",
        SettingsField.SttPushToTalkKey => "STT push-to-talk key",
        SettingsField.TtsSpeed => "TTS speed",
        SettingsField.SttWhisperModel => "STT Whisper model",
        SettingsField.SttVoskModel => "STT Vosk model",
        SettingsField.SttInterrupt => "STT interrupt",
        SettingsField.SttInterruptEchoGuard => "STT interrupt echo guard",
        SettingsField.SttInterruptConfirmMs => "STT interrupt hold",
        SettingsField.LlmReasoning => "Reasoning",   // "LLM reasoning" until 2026-12-12 (the user's ask)
        SettingsField.TtsVoice2 => "TTS voice 2",
        SettingsField.TtsVoiceMix => "TTS voice mix",
        SettingsField.MemoryMode => "Memory mode",
        SettingsField.WorkingDirectory => "Working directory (cwd)",
        SettingsField.UserLineStyle => "User line style",
        SettingsField.DraftEditor => "Draft editor",
        SettingsField.CodeEditor => "Code editor",   // 2026-12-13 (the user's ask)
        SettingsField.ImageEditor => "Image viewer",   // "Image editor" until later still on 2026-09-24 (the user's call); the field and the setting keep the old name
        SettingsField.FileViewImageMaxPerCall => "Max view image",   // "File view image max images" until 2026-12-12 (the user's ask)
        SettingsField.FileSearchMaxResults => "Max search results",   // "File search max results" until 2026-12-12 (the user's ask)
        SettingsField.ImageEditQuality => "Edit quality",   // "Image edit quality" until 2026-12-12 (the user's ask)
        SettingsField.ImageEditMetadata => "Keep metadata",   // "Image edit metadata" until 2026-12-12 (the user's ask)
        SettingsField.ImageEditMode => "Edit mode",   // "Image edit mode" until 2026-12-12 (the user's ask)
        SettingsField.VideoTools => "Video tools",
        SettingsField.VideoFilesPlayIn => "Video player",   // "Video files play in" until 2026-12-12 (the user's ask)
        SettingsField.ImageEditOutputFolder => "Edit output",   // "Image edit output folder" until 2026-12-12 (the user's ask)
        SettingsField.McpServers => "MCP servers enabled",
        SettingsField.McpConnectTimeoutSeconds => "MCP connect timeout",
        SettingsField.McpKeepInSessions => "MCP keep in sessions",
        SettingsField.LlmCompactType => "Compact end-turn",   // "LLM compact mode" until 2026-12-12 (the user's ask)
        SettingsField.LlmCompactKeepRecent => "Compact keep recent",   // "LLM compact keep recent" until 2026-12-12 (the user's ask)
        SettingsField.LlmCompactShowSummary => "Compact show summary",   // "LLM compact show summary" until 2026-12-12 (the user's ask)
        SettingsField.LlmAutoCompactPercent => "Auto compact",   // "LLM auto compact (%)" until 2026-12-12 (the user's ask)
        SettingsField.LlmMaxTurns => "Turns kept",   // "LLM max turns" until 2026-12-12 (the user's ask)
        SettingsField.LlmToolCompactType => "Compact mid-turn",   // "LLM tool compact mode" until 2026-12-12 (the user's ask)
        SettingsField.LlmPictureKeep => "Max images",   // "LLM max images" until 2026-12-12 (the user's ask)
        SettingsField.LlmPictureMegabytes => "Max images size",   // "LLM max images (MB)" until 2026-12-12 (the user's ask)
        SettingsField.LlmMaxToolIterations => "Max tool iterations",   // "LLM max tool iterations" until 2026-12-12 (the user's ask)
        SettingsField.PlanSizeLimit => "Plan size limit",   // 2026-12-08, the user's ask
        SettingsField.PlanGapPasses => "Max passes",   // the Gap review heading's own prefix ("Plan gap …" until 2026-12-05, the user's ask), as the Ralph loop's and Code audit's rows; "Gap review max passes" until 2026-12-12 (the user's ask)
        SettingsField.PlanGapCleanPasses => "Clean streak",   // "Plan gap clean passes" until 2026-12-05 (the user's ask): reads as Code audit low keeps streak does; "Gap review clean streak" until 2026-12-12 (the user's ask)
        SettingsField.PlanGapAskUser => "Ask user",   // "Gap review ask user" until 2026-12-12 (the user's ask)
        SettingsField.PlanGapStopTone => "Stop tone",   // "Gap review stop tone" until 2026-12-12 (the user's ask)
        SettingsField.RalphLoopReviewer => "Reviewer",   // "Ralph loop reviewer" until 2026-12-12 (the user's ask)
        SettingsField.RalphLoopCheckpoint => "Checkpoint",   // "Ralph loop checkpoint" until 2026-12-12 (the user's ask)
        SettingsField.RalphLoopPasses => "Max passes",   // "Ralph loop max passes" until 2026-12-12 (the user's ask)
        SettingsField.RalphLoopPassesPerStep => "Max step passes",   // "Ralph loop max step passes" until 2026-12-12 (the user's ask)
        SettingsField.RalphLoopCheckTimeoutSeconds => "Check timeout",   // "Ralph loop check timeout" until 2026-12-12 (the user's ask)
        SettingsField.RalphLoopTokenBudget => "Token budget",   // "Ralph loop token budget" until 2026-12-12 (the user's ask)
        SettingsField.RalphLoopStopTone => "Stop tone",   // "Ralph loop stop tone" until 2026-12-12 (the user's ask)
        SettingsField.CodeAuditPasses => "Max passes",   // "Code audit max passes" until 2026-12-12 (the user's ask)
        SettingsField.CodeAuditCleanPasses => "Clean streak",   // "Code audit clean passes" until 2026-12-05 (the user's ask), beside Code audit low keeps streak; "Code audit clean streak" until 2026-12-12 (the user's ask)
        SettingsField.CodeAuditLowKeepsStreak => "Low keeps streak",   // "Code audit low keeps streak" until 2026-12-12 (the user's ask)
        SettingsField.ConfirmFocusByChange => "Confirm focus by change",
        SettingsField.CodeAuditAskUser => "Ask user",   // "Code audit ask user" until 2026-12-12 (the user's ask)
        SettingsField.CodeAuditFocus => "Focus",   // "Code audit focus" until 2026-12-12 (the user's ask)
        SettingsField.CodeAuditWebResearch => "Web research",   // "Code audit web research" until 2026-12-12 (the user's ask)
        SettingsField.CodeAuditPassToolCalls => "Pass tool calls",   // "Code audit pass tool calls" until 2026-12-12 (the user's ask)
        SettingsField.CodeAuditStopTone => "Stop tone",   // "Code audit stop tone" until 2026-12-12 (the user's ask)
        SettingsField.WebUi => "Web UI",
        SettingsField.WebUiPort => "Port",   // "Web UI port" until 2026-12-12 (the user's ask)
        SettingsField.WebUiReach => "Reach",   // "Web UI reach" until 2026-12-12 (the user's ask)
        SettingsField.WebUiHttpsAddress => "HTTPS address",   // "Web UI HTTPS address" until 2026-12-12 (the user's ask)
        SettingsField.WebUiCommands => "Commands",   // "Web UI commands" until 2026-12-12 (the user's ask)
        SettingsField.WebUiConnectionDetails => "Connection notes",   // "Connection details" until 2026-12-18 (the user's ask); "Web UI connection details" until 2026-12-12 (the user's ask)
        SettingsField.WebUiBotCheckControl => "Bot check",   // "Bot check control" until 2026-12-18 (the user's ask); "Web UI bot check control" until 2026-12-12 (the user's ask)
        SettingsField.WebUiHomeControls => "Home",   // "Home controls" until 2026-12-18 (the user's ask); "Web UI home controls" until 2026-12-12 (the user's ask)
        SettingsField.WebUiChatControls => "Chat",   // "Chat controls" until 2026-12-18 (the user's ask); "Web UI chat controls" until 2026-12-12 (the user's ask)
        SettingsField.WebUiVoice => "Voice",   // "Voice controls" until 2026-12-18 (the user's ask); "Web UI voice" until 2026-11-20 (the user's call: named as its neighbors); "Web UI voice controls" until 2026-12-12 (the user's ask)
        SettingsField.WebUiShoppingControls => "Shopping",   // "Shopping controls" until 2026-12-18 (the user's ask); "Web UI shopping controls" until 2026-12-12 (the user's ask)
        SettingsField.WebUiYouTubeControls => "Video",   // "Video controls" until 2026-12-18 (the user's ask); "Web UI video controls" until 2026-12-12 (the user's ask)
        SettingsField.WebUiProfileTheme => "Theme",   // "Profile theme" until 2026-12-18 (the user's ask); "Web UI profile theme" until 2026-12-12 (the user's ask)
        SettingsField.TranscriptThumbnails => "Show thumbnails",   // Image thumbnail size until 2026-12-05 (the user's call); "Transcript thumbnails" until 2026-12-12 (the user's ask)
        SettingsField.FileTreeMaxLength => "Tree max entries",   // "File /tree max entries" until 2026-12-12 (the user's ask)
        SettingsField.FileTreeShowSizes => "Tree show sizes",   // "File /tree show sizes" until 2026-12-12 (the user's ask)
        SettingsField.LlmOfferTools => "Offer tools",   // "LLM offer tools" until 2026-12-12 (the user's ask)
        SettingsField.LlmUseFunVerbs => "Fun verbs",   // "LLM fun verbs" until 2026-12-12 (the user's ask)
        SettingsField.LlmOneLocalModel => "One local model",   // "LLM one local model" until 2026-12-12 (the user's ask)
        SettingsField.TranscriptCommandOutput => "Show command output",   // 2026-12-06, the user's ask and name; "Transcript command output" until 2026-12-12 (the user's ask)
        SettingsField.LlmShowThinking => "Show thinking",   // off Servers › Common to Chat › Replies (2026-12-04, the user's ask; the key LlmShowThinking stays); "Transcript thinking" until 2026-12-12 (the user's ask)
        SettingsField.LlmPreserveThinking => "Preserve thinking",   // "LLM preserve thinking" until 2026-12-18, with the three below (the user's ask: the Common tab says whose they are)
        SettingsField.LlmReasoningEstimate => "Thinking estimate",   // "LLM reasoning estimate": reasoning is the level you set, thinking the text the model writes
        SettingsField.LlmSampling => "Sampling",
        SettingsField.LlmSamplingCards => "Sampling cards",
        SettingsField.SessionSaveThinking => "Save thinking",   // "Session save thinking" until 2026-12-12 (the user's ask)
        SettingsField.ClaudeCodeExecutable => "Claude Code executable",
        SettingsField.ClaudeCodePermissions => "Permissions",   // "Claude Code command permissions" until 2026-12-12 (the user's ask)
        SettingsField.ClaudeCodeModel => "Model",   // "Claude Code command model" until 2026-12-12 (the user's ask)
        SettingsField.ClaudeCodeEffort => "Effort",   // "Claude Code command effort" until 2026-12-12 (the user's ask)
        SettingsField.Advisors => "Advisors enabled",
        SettingsField.AdvisorList => "Advisor list",
        SettingsField.AdvisorContext => "Context",   // "Advisor context" until 2026-12-12 (the user's ask)
        SettingsField.AdvisorCallsPerTurn => "Max calls per turn",   // "Advisor max calls per turn" until 2026-12-12 (the user's ask)
        SettingsField.AdvisorMaxToolIterations => "Max tool iterations",   // "Advisor max tool iterations" until 2026-12-12 (the user's ask)
        SettingsField.AdvisorThreadPairs => "Thread length",   // "Advisor thread length" until 2026-12-12 (the user's ask)
        SettingsField.AdvisorEmbedded => "Embedded mode",   // "Advisor embedded mode" until 2026-12-12 (the user's ask)
        SettingsField.AdvisorConfirm => "Confirm",   // "Advisor confirm" until 2026-12-12 (the user's ask)
        SettingsField.WebTools => "Web tools",
        SettingsField.GitLibTools => "GitLib tools",
        SettingsField.GitLibDiffMaxLines => "Diff max lines",   // "GitLib diff max lines" until 2026-12-12 (the user's ask)
        SettingsField.ShellCommandPolicy => "Shell policy",
        SettingsField.ShellCommandAllowed => "Allowed commands",   // "Shell allowed commands" until 2026-12-12 (the user's ask)
        SettingsField.ShellPolice => "Police",   // "Shell police" until 2026-12-12 (the user's ask)
        SettingsField.ShellPoliceJurisdiction => "Police jurisdiction",   // "Shell police jurisdiction" until 2026-12-12 (the user's ask)
        SettingsField.ShellPoliceForbiddenStrings => "Police forbidden",   // "Shell police forbidden" until 2026-12-12 (the user's ask)
        SettingsField.ShellPreferNative => "Prefer native tools",   // "Shell prefer native tools" until 2026-12-12 (the user's ask)
        SettingsField.ShellIsolation => "Isolation",   // "Shell isolation" until 2026-12-12 (the user's ask)
        SettingsField.ShellIsolationNetwork => "Isolation network",   // "Shell isolation network" until 2026-12-12 (the user's ask)
        SettingsField.ShellIsolationHosts => "Isolation hosts",
        SettingsField.ShellIsolationReadFolders => "Isolation folders",   // "Isolation read folders" until 2026-12-24 (the user's call, beside network and hosts; its value says read only), "Shell isolation read folders" until 2026-12-12
        SettingsField.ShellDefault => "Default shell",   // "Shell default shell" until 2026-12-12 (the user's ask)
        SettingsField.ShellTimeoutSeconds => "Default timeout",   // "Shell default timeout (s)" until 2026-12-12 (the user's ask)
        SettingsField.ShellForegroundCapSeconds => "Max timeout",   // "Shell max timeout (s)" until 2026-12-12 (the user's ask)
        SettingsField.ShellOutputMaxChars => "Output max chars",   // "Shell output max chars" until 2026-12-12 (the user's ask)
        SettingsField.ShellCodeLanguages => "Code languages",   // "Shell code languages" until 2026-12-12 (the user's ask)
        SettingsField.ShellCodeTimeoutSeconds => "Code default timeout",   // "Shell code default timeout (s)" until 2026-12-12 (the user's ask)
        SettingsField.GitLibLogMaxCommits => "Log max commits",   // "GitLib log max commits" until 2026-12-12 (the user's ask)
        SettingsField.GitLibEmail => "User email",   // "GitLib user email" until 2026-12-12 (the user's ask)
        SettingsField.GitLibName => "User name",   // "GitLib user name" until 2026-12-12 (the user's ask)
        SettingsField.ObsidianTools => "Obsidian tools",
        SettingsField.ObsidianVault => "Vault",   // "Obsidian vault" until 2026-12-12 (the user's ask)
        SettingsField.SqlTools => "SQL tools",
        SettingsField.SqlMode => "SQL mode",
        SettingsField.SqlStatementsAllowed => "SQL statements allowed",
        SettingsField.ComfyTools => "ComfyUI tools",
        SettingsField.HomeAssistantTools => "Home Assistant tools",
        SettingsField.YouTubeTools => "YouTube tools",
        SettingsField.YouTubeApiKey => "API key",   // "YouTube API key" until 2026-12-12 (the user's ask)
        SettingsField.YouTubeSearchMaxResults => "Max results",   // "YouTube search max results" until 2026-12-12 (the user's ask)
        SettingsField.YouTubeAutoplay => "Autoplay",   // "YouTube autoplay" until 2026-12-12 (the user's ask)
        SettingsField.YouTubeVoice => "While speaking",   // "YouTube while speaking" until 2026-12-12 (the user's ask)
        SettingsField.YouTubeOpenLinksIn => "Open links in",   // "YouTube open links in" until 2026-12-12 (the user's ask)
        SettingsField.YouTubeSearchOrder => "Search order",   // "YouTube search order" until 2026-12-12 (the user's ask)
        SettingsField.YouTubeSafeSearch => "Safe search",   // "YouTube safe search" until 2026-12-12 (the user's ask)
        SettingsField.YouTubeRegion => "Region",   // "YouTube region" until 2026-12-12 (the user's ask)
        SettingsField.YouTubeLanguage => "Language",   // "YouTube language" until 2026-12-12 (the user's ask)
        SettingsField.HomeAssistantUrl => "URL",   // "Home Assistant URL" until 2026-12-12 (the user's ask)
        SettingsField.HomeAssistantToken => "API key",   // "Home Assistant API key" until 2026-12-12 (the user's ask)
        SettingsField.HomeAssistantTest => "Test connection",   // "Home Assistant test connection" until 2026-12-12 (the user's ask)
        SettingsField.HomeAssistantActionPolicy => "Action policy",   // "Home Assistant action policy" until 2026-12-12 (the user's ask)
        SettingsField.HomeAssistantAssistAgent => "Assist agent",   // "Home Assistant Assist agent" until 2026-12-12 (the user's ask)
        SettingsField.HomeAssistantTimeoutSeconds => "Timeout",   // "Home Assistant timeout (s)" until 2026-12-12 (the user's ask)
        SettingsField.PrintTools => "Print tools",
        SettingsField.PrintActionPolicy => "Policy",   // "Print action policy" until 2026-12-12 (the user's ask)
        SettingsField.PrintDefaultPrinter => "Default printer",   // "Print default printer" until 2026-12-12 (the user's ask)
        SettingsField.PrintFontSize => "Font size",   // "Print font size (pt)" until 2026-12-12 (the user's ask)
        SettingsField.PdfEngine => "PDF engine",
        SettingsField.ComfyUrl => "URL",   // "ComfyUI URL" until 2026-12-12 (the user's ask)
        SettingsField.ComfyTimeoutSeconds => "Timeout",   // "ComfyUI timeout (s)" until 2026-12-12 (the user's ask)
        SettingsField.ComfyMaxPicturesPerCall => "Max images per call",   // "ComfyUI max images per call" until 2026-12-12 (the user's ask)
        SettingsField.ComfyReinforceNegatives => "Reinforce negatives",   // "ComfyUI reinforce negatives" until 2026-12-12 (the user's ask)
        SettingsField.ComfyShowPrompts => "Show prompts",   // "ComfyUI show prompts" until 2026-12-12 (the user's ask)
        SettingsField.ComfyCaretMention => "^ ComfyUI workflows",   // "^-mention enabled" until 2026-12-28, when the mentions got their own tab (the user's ask)
        SettingsField.ComfyPictureStrip => "Picture strip",   // "ComfyUI picture strip" until 2026-12-12 (the user's ask)
        SettingsField.BotChatLlmMode => "Botchat servers",   // "Botchat LLM mode" until 2026-12-05 (the user's pick: whose server, model and reasoning the bots use)
        SettingsField.BotChatMultiEmbedded => "Botchat embedded mode",
        SettingsField.BotChatMultiEmbeddedKill => "Botchat stop extra servers",
        SettingsField.LlmMidTurnUsage => "Mid-turn usage",   // "LLM mid-turn usage" until 2026-12-12 (the user's ask)
        SettingsField.BotChatLimitedComfyWorkflows => "Botchat limited workflows",   // "Limited workflows" on the Botchat tab (RowName); "Botchat ComfyUI limited workflows" until 2026-10-27
        SettingsField.BotChatImageMode => "Botchat image mode",
        SettingsField.BotChatImg2ImgMode => "Botchat rework source",
        SettingsField.BotChatImageAsync => "Botchat image async",
        SettingsField.BotChatNonTtsDelaySeconds => "Botchat reading pause",
        SettingsField.BotChatMaxTurns => "Botchat max turns",
        SettingsField.BotChatLimitedTools => "Botchat limited tools",
        SettingsField.BotChatVision => "Botchat vision enabled",
        SettingsField.BotChatLimitedSkills => "Botchat limited skills",
        SettingsField.BotChatMemory => "Botchat memory enabled",
        SettingsField.BotChatMemoryMode => "Botchat memory mode",
        SettingsField.ComfyWorkflowsOffered => "Workflows",   // "ComfyUI workflows offered" until 2026-11-25 (the workflow manager); "ComfyUI workflows" until 2026-12-12 (the user's ask)
        SettingsField.ComfyTest => "Test connection",   // "ComfyUI test connection" until 2026-12-12 (the user's ask)
        SettingsField.SqlConnectionsOffered => "SQL connections",   // "SQL connections offered" until 2026-11-27 (the connection managers)
        SettingsField.SqlPercentMention => "% SQL",
        SettingsField.SqlQueryMaxRows => "SQL max rows",
        SettingsField.SqlQueryTimeoutSeconds => "SQL query timeout",
        SettingsField.QueryResultMaxChars => "SQL query result max chars",
        SettingsField.OracleTools => "Oracle tools",
        SettingsField.OracleMode => "Oracle mode",
        SettingsField.OracleStatementsAllowed => "Oracle statements allowed",
        SettingsField.OracleConnectionsOffered => "Oracle connections",   // "Oracle connections offered" until 2026-11-27 (the connection managers)
        SettingsField.OraclePercentMention => "% Oracle",
        SettingsField.OracleQueryMaxRows => "Oracle max rows",
        SettingsField.OracleQueryTimeoutSeconds => "Oracle query timeout",
        SettingsField.MySqlTools => "MySQL tools",
        SettingsField.MySqlMode => "MySQL mode",
        SettingsField.MySqlStatementsAllowed => "MySQL statements allowed",
        SettingsField.MySqlConnectionsOffered => "MySQL connections",   // "MySQL connections offered" until 2026-11-27 (the connection managers)
        SettingsField.MySqlPercentMention => "% MySQL",
        SettingsField.MySqlQueryMaxRows => "MySQL max rows",
        SettingsField.MySqlQueryTimeoutSeconds => "MySQL query timeout",
        SettingsField.SqliteTools => "SQLite tools",
        SettingsField.SqliteMode => "SQLite mode",
        SettingsField.SqliteStatementsAllowed => "SQLite statements allowed",
        SettingsField.SqliteDatabasesOffered => "SQLite databases",   // "SQLite databases offered" until 2026-11-27 (the connection managers)
        SettingsField.SqliteSandboxFiles => "SQLite sandbox files",
        SettingsField.SqlitePercentMention => "% SQLite",
        SettingsField.SqliteQueryMaxRows => "SQLite max rows",
        SettingsField.SqliteQueryTimeoutSeconds => "SQLite query timeout",
        SettingsField.DuckDbTools => "DuckDB tools",
        SettingsField.DuckDbMode => "DuckDB mode",
        SettingsField.DuckDbStatementsAllowed => "DuckDB statements allowed",
        SettingsField.DuckDbDatabasesOffered => "DuckDB databases",   // "DuckDB databases offered" until 2026-11-27 (the connection managers)
        SettingsField.DuckDbSandboxFiles => "DuckDB sandbox files",
        SettingsField.DuckDbPercentMention => "% DuckDB",
        SettingsField.DuckDbQueryMaxRows => "DuckDB max rows",
        SettingsField.DuckDbQueryTimeoutSeconds => "DuckDB query timeout",
        SettingsField.PostgresTools => "PostgreSQL tools",
        SettingsField.PostgresMode => "PostgreSQL mode",
        SettingsField.PostgresStatementsAllowed => "PostgreSQL statements allowed",
        SettingsField.PostgresConnectionsOffered => "PostgreSQL connections",   // "PostgreSQL connections offered" until 2026-11-27 (the connection managers)
        SettingsField.PostgresPercentMention => "% PostgreSQL",
        SettingsField.PostgresQueryMaxRows => "PostgreSQL max rows",
        SettingsField.PostgresQueryTimeoutSeconds => "PostgreSQL query timeout",
        SettingsField.UncTools => "UNC tools",
        SettingsField.UncWrites => "UNC writes",
        SettingsField.UncSharesOffered => "UNC shares",   // "UNC shares offered" until 2026-11-27 (the connection managers)
        SettingsField.UncStarMention => "* UNC shares",
        SettingsField.DockerTools => "Docker tools",
        SettingsField.EventLogTools => "Event log tools",
        SettingsField.EventLogComputersOffered => "Computers",   // "Event log computers offered" until 2026-11-27 (the connection managers); "Event log computers" until 2026-12-12 (the user's ask)
        SettingsField.EventLogMaxEvents => "Max events",   // "Event log max events" until 2026-12-12 (the user's ask)
        SettingsField.EventLogScanLimit => "Scan limit",   // "Event log scan limit" until 2026-12-12 (the user's ask)
        SettingsField.DockerWrites => "Docker writes",
        SettingsField.DockerEnginePipe => OperatingSystem.IsMacOS() ? DockerEngineSocketLabel : "Docker engine pipe",   // a Mac's socket, 2026-10-11
        SettingsField.DockerServers => "Docker servers enabled",
        SettingsField.DockerServerContainers => "Docker server containers",
        SettingsField.DockerServerMatchWords => "Docker server match words",
        SettingsField.DockerServerStopTimeoutSeconds => "Docker container stop timeout",
        SettingsField.DockerServerPostStopDelaySeconds => "Docker container post-stop delay",
        SettingsField.DockerServerReadyTimeoutSeconds => "Docker container ready timeout",
        SettingsField.DockerServerOneAtATime => "Docker containers one at a time",
        SettingsField.DockerServerStopOnExit => "Docker containers stop on exit",
        SettingsField.ObsidianAllowDelete => "Allow delete (.trash)",   // "Obsidian allow delete" until 2026-09-23 (the user's call: the row says where a delete goes); "Obsidian allow delete (.trash)" until 2026-12-12 (the user's ask)
        SettingsField.WebBrowserMode => "Browser mode",   // "Web browser mode" until 2026-12-12 (the user's ask)
        SettingsField.WebBrowserPath => "Browser path",   // "Web browser path" until 2026-12-12 (the user's ask)
        SettingsField.WebBrowserBotcheckWindow => "Browser bot check window",   // "Browser botcheck window" until 2026-12-18 (the user's ask); "Web browser botcheck window" until 2026-12-12 (the user's ask)
        SettingsField.WebBrowserHomePage => "Browser home page",   // "Web browser home page" until 2026-12-12 (the user's ask)
        SettingsField.BrowserPrivacy => "Browser privacy",   // "Web browser privacy" until 2026-12-12 (the user's ask)
        SettingsField.WebOpenLinksIn => "Browser open",   // "Web browser open" until 2026-12-12 (the user's ask)
        SettingsField.WebUiSignInMode => "Sign-in mode",   // "Sign in mode" until 2026-12-18 (the user's ask); "Web UI sign in mode" until 2026-12-12 (the user's ask)
        SettingsField.WebBrowserNetworkMode => "Browser network mode",   // "Web browser network mode" until 2026-12-12 (the user's ask)
        SettingsField.WebSearxngUrl => "SearXNG URL",   // "Web SearXNG URL" until 2026-12-12 (the user's ask)
        SettingsField.WebMetasearchEngines => "Metasearch engines",   // "Web metasearch engines" until 2026-12-12 (the user's ask)
        SettingsField.WebMetasearchSafeSearch => "Metasearch safe search",   // "Web metasearch safe search" until 2026-12-12 (the user's ask)
        SettingsField.WebMetasearchBraveApiKey => "Metasearch Brave API key",   // the user's name (2026-11-07): "Web Brave Search API key" until then; "Web metasearch Brave API key" until 2026-12-12 (the user's ask)
        SettingsField.HuggingFaceTools => "Hugging Face tools",   // the brand's two words, as "Hugging Face API key" (2026-12-05)
        SettingsField.HuggingFaceApiKey => "Access token",   // "Hugging Face API key" until 2026-12-12 (the user's ask)
        SettingsField.WebSearchMaxResults => "Search max results",   // "Web search max results" until 2026-12-12 (the user's ask)
        SettingsField.WebDownloadMaxMegabytes => "Download max",   // "Web download max (MB)" until 2026-12-12 (the user's ask)
        SettingsField.TtsVoicePreview => "TTS voice preview",
        SettingsField.FileTools => "File tools",
        SettingsField.ImageTools => "Image tools",
        SettingsField.ShoppingTools => "Shopping tools",
        SettingsField.MonitorTools => "Monitor tools",
        SettingsField.TimerTools => "Timer tools",
        SettingsField.ClockTools => "Clock tools",
        SettingsField.HelpTools => "Help tools",
        SettingsField.TimerTone => "Timer tone",
        SettingsField.TimerCommandPriority => "Command priority",   // "Timer command priority" until 2026-12-12 (the user's ask)
        SettingsField.TimerLoopPriority => "Loop priority",   // "Timer loop priority" until 2026-12-12 (the user's ask)
        SettingsField.MonitorProfileSetup => "Profile monitor setup",
        SettingsField.SkillEditor => "Skill editor",
        SettingsField.CommandEditor => "Command editor",
        SettingsField.FileDeletesToRecycleBin => "Delete to " + Files.FileText.RecycleBinName,   // "File deletes to …" until 2026-12-12 (the user's ask)
        SettingsField.FileCheckpoints => "Checkpoints",   // "File checkpoints" until 2026-12-12 (the user's ask)
        SettingsField.FileCheckpointKeepDays => "Checkpoints keep",   // "File checkpoints keep (days)" until 2026-12-12 (the user's ask)
        SettingsField.FileCheckpointMaxMegabytes => "Checkpoints max",   // "File checkpoints max (MB)" until 2026-12-12 (the user's ask)
        SettingsField.FileCheckpointLargestFileMegabytes => "Checkpoints per file",   // "File checkpoints per file (MB)" until 2026-12-12 (the user's ask)
        SettingsField.NetworkTools => "Network tools",
        SettingsField.NetworkToolsReach => "Network tools reach",
        SettingsField.NetworkMaxHostsPerTurn => "Max hosts per turn",   // "Network tools max hosts per turn" until 2026-12-12 (the user's ask)
        SettingsField.NetworkMaxPortsPerTurn => "Max ports per turn",   // "Network tools max ports per turn" until 2026-12-12 (the user's ask)
        SettingsField.NetworkAllowedHosts => "Allowed hosts",   // "Network tools allowed hosts" until 2026-12-12 (the user's ask)
        SettingsField.NetworkDeniedHosts => "Denied hosts",   // "Network tools denied hosts" until 2026-12-12 (the user's ask)
        SettingsField.ServiceTools => "Service tools",
        SettingsField.ServiceWrites => "Service writes",
        SettingsField.ServiceComputersOffered => "Computers",   // "Service computers offered" until 2026-11-27 (the connection managers); "Service computers" until 2026-12-12 (the user's ask)
        SettingsField.TaskTools => "Task tools",
        SettingsField.TaskWrites => "Task writes",
        SettingsField.TaskComputersOffered => "Computers",   // "Task computers offered" until 2026-11-27 (the connection managers); "Task computers" until 2026-12-12 (the user's ask)
        SettingsField.DirectoryTools => "Directory tools",
        SettingsField.DirectoryDomainsOffered => "Domains",   // "Directory domains offered" until 2026-11-27 (the connection managers); "Directory domains" until 2026-12-12 (the user's ask)
        SettingsField.ShoppingStores => "Shopping stores",
        SettingsField.ShoppingList => "Shopping list",
        SettingsField.WebSearchMethod => "Search method",   // "Web search method" until 2026-12-12 (the user's ask)
        SettingsField.AnthropicApi => "Anthropic API enabled",
        SettingsField.AnthropicApiKey => "Anthropic API key",
        SettingsField.AnthropicApiMaxTokens => "Anthropic API max tokens",
        SettingsField.AnthropicApiPromptCaching => "Anthropic API prompt caching",
        SettingsField.ClaudeCodeServer => "Claude Code server enabled",
        SettingsField.OpenAIApi => "OpenAI API enabled",
        SettingsField.OpenAIApiKey => "OpenAI API key",
        SettingsField.OpenAIApiMaxTokens => "OpenAI API max tokens",
        SettingsField.OpenAIApiOrganization => "OpenAI API organization",
        SettingsField.OpenAIApiProject => "OpenAI API project",
        SettingsField.GeminiApi => "Gemini API enabled",   // 2026-12-11, the hosted-providers plan
        SettingsField.GeminiApiKey => "Gemini API key",
        SettingsField.OpenRouterApi => "OpenRouter API enabled",
        SettingsField.OpenRouterApiKey => "OpenRouter API key",
        SettingsField.EmbeddedModels => "Embedded catalog",   // "Embedded models" until 2026-12-23 (the user's ask, with /catalog): Catalog on its tab
        SettingsField.EmbeddedBackend => "Embedded backend",
        SettingsField.EmbeddedContextSize => "Embedded context length",
        SettingsField.EmbeddedGpuLayers => "Embedded GPU layers",
        SettingsField.EmbeddedVramBudget => "Embedded VRAM budget",
        SettingsField.EmbeddedVramOnly => "Embedded VRAM only",
        SettingsField.EmbeddedHfDownloadType => "Embedded download mode",
        SettingsField.EmbeddedIdleUnloadMinutes => "Embedded idle unload",
        SettingsField.EmbeddedVision => "Embedded vision",
        SettingsField.EmbeddedLlmServer => "Embedded servers enabled",
        SettingsField.EmbeddedDrafter => "Embedded drafter",
        SettingsField.EmbeddedKvCache => "Embedded KV cache",
        SettingsField.EmbeddedWarmup => "Embedded warm-up",
        SettingsField.EmbeddedCpuLayers => "Embedded CPU layers",   // shown only (2026-12-04): the tab's row reads "CPU layers"
        SettingsField.AskUser => "Ask user",
        SettingsField.AskRepeatGuard => "Ask repeat guard",
        SettingsField.AskMaxQuestions => "Max questions",   // "Ask max questions" until 2026-12-12 (the user's ask)
        SettingsField.AskMaxChoices => "Max choices per question",   // "Ask max choices per question" until 2026-12-12 (the user's ask)
        SettingsField.FileAtMention => "@ files",
        SettingsField.FileMentionFolderMode => "@ folder pick",   // "@-mention folder mode" until 2026-12-28 (the Mentions tab)
        SettingsField.FileBrowserMode => "Hidden files",   // "File browser mode" until 2026-09-23, when /tree came to follow it (the user's call); "File browser/tree mode" until 2026-12-12 (the user's ask)
        SettingsField.AgentSkills => "Agent skills",
        SettingsField.GlobalSkills => "Global skills",
        SettingsField.GlobalCommands => "Global commands",
        SettingsField.ExternalSkills => ExternalSkillsName,
        SettingsField.ProjectSkills => "Project skills",
        SettingsField.ProjectFile => "Project file",
        SettingsField.TranscriptMarkdown => "Show markdown",   // "Transcript markdown" until 2026-12-12 (the user's ask)
        SettingsField.SkillCompactMode => "Skill compact mode",
        SettingsField.PastePreviewLines => "Paste preview lines",
        SettingsField.SkillHashMention => "# skills",
        SettingsField.ToolsDollarMention => "$ tools",
        SettingsField.ToolCollapseCount => "Tool collapse count",
        SettingsField.CodeCollapseCount => "Code collapse count",
        SettingsField.ShowFileDiffs => "Show file diffs",
        SettingsField.DiffMaxLines => "Edit diff max lines",   // "Diff max lines" until 2026-12-12 (the user's ask)
        SettingsField.DiffCollapseCount => "Diff collapse count",
        SettingsField.ReflectionAutoLearn => "Auto-run",   // "Reflection auto-run" until 2026-12-12 (the user's ask); the user's call (2026-11-28): off, /learn still runs one; "Reflection (auto-learn)" until then, "Skills auto learn" before
        SettingsField.ReflectionReasoning => "Reasoning",   // "Reflection reasoning" until 2026-12-12 (the user's ask)
        SettingsField.ReflectionProfile => "Profile",   // 2026-12-11; "Reflection profile" until 2026-12-12 (the user's ask)
        SettingsField.ReflectionWindow => "Window",   // "Reflection window" until 2026-12-12 (the user's ask)
        SettingsField.ReflectionMinToolCalls => "Tool-call threshold",   // "Reflection tool-call threshold" until 2026-12-12 (the user's ask); 2026-11-28 ("Reflection min tool calls" until then: "min" read as minutes beside the cooldown)
        SettingsField.ReflectionMaxRequests => "Max requests",   // "Reflection max requests" until 2026-12-12 (the user's ask)
        SettingsField.ReflectionCooldownMinutes => "Cooldown",   // "Reflection cooldown (min)" until 2026-12-12 (the user's ask)
        SettingsField.ReflectionCooldownMode => "Cooldown mode",   // "Reflection cooldown mode" until 2026-12-12 (the user's ask)
        SettingsField.ReflectionMode => "Writes",   // "Reflection writes" until 2026-12-12 (the user's ask); 2026-11-28, the user's pick ("Reflection mode", the user's name, from 2026-10-16)
        SettingsField.ReflectionConfirmMode => "Confirm mode",   // "Reflection confirm mode" until 2026-12-12 (the user's ask), the user's name (2026-10-12)
        SettingsField.ReflectionIncludesSessions => "Include sessions",   // "Reflection include sessions" until 2026-12-12 (the user's ask)
        SettingsField.ReflectionYieldsToTurns => "Yield to turns",   // "Reflection yield to turns" until 2026-12-12 (the user's ask)
        SettingsField.ReflectionEditsSupportingFiles => "Edit supporting files",   // "Reflection edit supporting files" until 2026-12-12 (the user's ask), the user's name (2026-09-27)
        SettingsField.HideExitAutocomplete => "Show /exit in autocomplete",
        SettingsField.EmojiPicker => "Emoji picker",
        SettingsField.InputGhost => "Input ghost",
        SettingsField.ClearButton => "Clear button",
        SettingsField.MidiInput => "MIDI input",
        SettingsField.CommandTypoIntercept => "Command typo intercept",
        SettingsField.KeepMessageHistory => "Message history",   // "Keep message history" until 2026-12-12 (the user's ask)
        SettingsField.WelcomeSplash => "Welcome splash",
        SettingsField.ShowHeader => "Show header",   // the user's name (2026-10-01)
        SettingsField.MenuMaxHeight => "Menus max height",   // the user's name (2026-10-01)
        SettingsField.ShowWorkingDirectory => "Working directory in header",
        SettingsField.HintsBar => "Hints bar",   // 2026-10-14, the user's name
        SettingsField.StatusBarItems => "Status bar",   // "Hint bar" until 2026-10-14 (2026-10-12, the user's name)
        SettingsField.ToolbarItems => "Tool bar",   // the user's names (2026-10-12): "Show toolbar", "Show performance bar" and "Show home bar" until then, this one "Toolbar" for a few hours
        SettingsField.ShowPerformanceBar => "Performance bar",
        SettingsField.ShowHomeBar => "Home bar",
        SettingsField.BarOrder => "Toolbar order",   // "Order" on the pane under Tool bars until 2026-11-21; in full under the Layout tab's Order
        SettingsField.Theme => "Theme",
        SettingsField.ThemedExternalWindows => "Themed external windows",   // the user's name, under "Themed background" (2026-10-03; "Themed image viewer" beside "Image viewer" from later on 2026-09-27)
        SettingsField.ThemedBackground => "Themed background",   // the user's name, under "Theme" (2026-10-03)
        SettingsField.GradientRules => "Gradient rules",   // under "Themed external windows" (2026-11-01, the looks pass)
        SettingsField.CheckForUpdatesAtStart => "Check for updates at start",
        SettingsField.ReplyFooter => "Reply footer",   // under "User line style" (2026-11-01, feature idea #4)
        SettingsField.WebFooter => "Web footer",   // under "Reply footer" (2026-11-21, the user's name)
        SettingsField.QueueMode => "Queue mode",   // "Queue messages", a toggle, until 2026-10-09 (the user's call)
        SettingsField.QueueCancelMode => "Queue cancel mode",
        SettingsField.SessionLogging => "Session logging",
        SettingsField.SessionNamingMode => "Naming mode",   // "Session naming mode" until 2026-12-12 (the user's ask)
        SettingsField.SessionShowName => "Show name",   // "Session show name" until 2026-12-12 (the user's ask)
        SettingsField.SessionTabTitle => "Tab title",   // "Session tab title" until 2026-12-12 (the user's ask)
        SettingsField.PrivateAtStart => "Private at start",
        SettingsField.PrivatePictures => "Private pictures",
        SettingsField.PrivateDeletes => "Private deletes",
        SettingsField.PrivateLearning => "Private learning",
        SettingsField.SessionRetentionDays => "Retention",   // "Session retention (days)" until 2026-12-12 (the user's ask)
        SettingsField.SessionSearchMaxResults => "Session search max results",
        SettingsField.SessionTool => "Session tools",   // "Session tool" until 2026-11-21 (the user's name, as Clock tools and Timer tools)
        _ => field.ToString(),
    };

    /// <summary>
    /// How the menu shows an empty <see cref="AppSettingsData.LlmUrl"/>: where a connect will look — the saved servers (2026-12-11; one word per
    /// scan setting until it was retired). Pinned.
    /// </summary>
    public const string BlankUrlLabel = "(not set; your saved servers)";

    /// <summary>
    /// The saved value as the menu shows it; the API key is masked. <paramref name="profileDirectory"/>
    /// is what an empty working directory resolves under (<see cref="DefaultWorkingDirectoryLabel"/>).
    /// </summary>
    public static string FieldValue(SettingsField field, AppSettingsData data, string profileDirectory) => FieldValue(field, data, profileDirectory, null);

    /// <param name="locatedBrowser">What browser auto-detection found, for an empty <see cref="SettingsField.WebBrowserPath"/> row; null = none.</param>
    public static string FieldValue(SettingsField field, AppSettingsData data, string profileDirectory, string? locatedBrowser)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(profileDirectory);
        return field switch
        {
            SettingsField.LlmUrl => string.IsNullOrWhiteSpace(data.LlmUrl) ? BlankUrlLabel : NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(data.LlmUrl) ? NeonSidekick.EmbeddedLlm.EmbeddedLlmText.UrlDisplay
                : NeonSidekick.Docker.DockerEndpoint.ContainerOf(data.LlmUrl) is { } container ? NeonSidekick.Docker.DockerServerText.UrlDisplay(container)
                : SelfHostedUrlValue(data) ?? data.LlmUrl,
            SettingsField.LlmModel => string.IsNullOrWhiteSpace(data.LlmModel) ? FirstListedLabel : data.LlmModel,
            SettingsField.LlmServers => LlmServersValue(data.LlmServers),
            SettingsField.LlmRequestTimeoutSeconds => SecondsValue(data.LlmRequestTimeoutSeconds),
            SettingsField.LlmTurnTimeoutSeconds => SecondsValue(data.LlmTurnTimeoutSeconds),
            SettingsField.LlmContextLength => data.LlmContextLength > 0 ? Tokens(data.LlmContextLength) : DetectedContextLengthLabel,
            SettingsField.TtsHttpUrl => string.IsNullOrWhiteSpace(data.TtsHttpUrl) ? NoTtsUrlLabel : data.TtsHttpUrl,
            SettingsField.TtsVoice => data.TtsVoice,
            SettingsField.TtsVoicePreset => PresetValue(data, profileDirectory),
            SettingsField.TtsOutput => OnOff(data.TtsOutput),
            SettingsField.SttInput => OnOff(data.SttInput),
            SettingsField.SttDestination => data.SttDestination,
            SettingsField.CameraTools => OnOff(data.CameraTools),
            SettingsField.CameraShutter => data.CameraShutter,
            SettingsField.CameraPreview => data.CameraPreview,
            SettingsField.CameraDevice => string.IsNullOrWhiteSpace(data.CameraDevice) ? FirstCameraLabel : NeonSidekick.Camera.CameraChoice.Label(data.CameraDevice),
            SettingsField.CameraResolution => data.CameraResolution,
            SettingsField.CameraKeepInSessions => OnOff(data.CameraKeepInSessions),
            SettingsField.McpKeepInSessions => OnOff(data.McpKeepInSessions),
            SettingsField.ScreenTools => OnOff(data.ScreenTools),
            SettingsField.ScreenAsk => data.ScreenAsk,
            SettingsField.ScreenPreview => OnOff(data.ScreenPreview),
            SettingsField.ScreenKeepInSessions => OnOff(data.ScreenKeepInSessions),
            SettingsField.CameraWatchSeconds => SecondsValue(data.CameraWatchSeconds),
            SettingsField.CameraWatchThreshold => Percent(data.CameraWatchThreshold),
            SettingsField.CameraWatchUnprompted => OnOff(data.CameraWatchUnprompted),
            SettingsField.CameraWatchMinGapSeconds => SecondsValue(data.CameraWatchMinGapSeconds),
            SettingsField.BotChatCamera => OnOff(data.BotChatCamera),
            SettingsField.BotChatRecentContext => OnOff(data.BotChatRecentContext),
            SettingsField.SttWake => OnOff(data.SttWake),
            SettingsField.SttWakePhrase => data.SttWakePhrase,
            SettingsField.SttPushToTalkKey => data.SttPushToTalkKey,
            SettingsField.TtsSpeed => Speed(data.TtsSpeed),
            SettingsField.SttWhisperModel => data.SttWhisperModel,
            SettingsField.SttVoskModel => data.SttVoskModel,
            SettingsField.SttInterrupt => OnOff(data.SttInterrupt),
            SettingsField.SttInterruptEchoGuard => Percent(data.SttInterruptEchoGuard),
            SettingsField.SttInterruptConfirmMs => Milliseconds(data.SttInterruptConfirmMs),
            SettingsField.LlmReasoning => data.LlmReasoning,
            SettingsField.TtsVoice2 => string.IsNullOrWhiteSpace(data.TtsVoice2) ? NoSecondaryVoice : data.TtsVoice2,
            SettingsField.TtsVoiceMix => Mix(data.TtsVoiceMix),
            SettingsField.MemoryMode => data.MemoryMode,
            SettingsField.WorkingDirectory => string.IsNullOrWhiteSpace(data.WorkingDirectory) ? DefaultWorkingDirectoryLabel(profileDirectory) : data.WorkingDirectory,
            SettingsField.UserLineStyle => data.UserLineStyle,
            SettingsField.LlmCompactType => data.LlmCompactType,
            SettingsField.LlmCompactKeepRecent => Turns(data.LlmCompactKeepRecent),
            SettingsField.LlmCompactShowSummary => OnOff(data.LlmCompactShowSummary),
            SettingsField.LlmAutoCompactPercent => AutoCompactShare.Resolve(data.LlmAutoCompactPercent) is > 0 and var share ? Percent(share) : CompactAtOffLabel,   // clamped (2026-12-09)
            SettingsField.LlmMaxTurns => data.LlmMaxTurns > 0 ? Turns(data.LlmMaxTurns) : LlmMaxTurnsAutoLabel,
            SettingsField.LlmToolCompactType => data.LlmToolCompactType,
            SettingsField.LlmPictureKeep => data.LlmPictureKeep > 0 ? ComfyPictures(data.LlmPictureKeep) : NoCapLabel,
            SettingsField.LlmPictureMegabytes => data.LlmPictureMegabytes > 0 ? Megabytes(data.LlmPictureMegabytes) : NoCapLabel,
            SettingsField.LlmMaxToolIterations => RoundTrips(data.LlmMaxToolIterations),
            SettingsField.PlanGapPasses => GapPasses(data.PlanGapPasses),
            SettingsField.PlanGapCleanPasses => GapPasses(data.PlanGapCleanPasses),
            SettingsField.PlanSizeLimit => PlanSizeValue(data.PlanSizeLimit),
            SettingsField.PlanGapAskUser => OnOff(data.PlanGapAskUser),
            SettingsField.PlanGapStopTone => Timers.TimerTones.Normalize(data.PlanGapStopTone),
            SettingsField.RalphLoopReviewer => Plans.RalphReviewerMode.TryParse(data.RalphLoopReviewer, out var ralphReviewer) ? Plans.RalphReviewerMode.Name(ralphReviewer) : data.RalphLoopReviewer,
            SettingsField.RalphLoopCheckpoint => RalphCheckpointValue(data.RalphLoopCheckpoint),
            SettingsField.RalphLoopPasses => data.RalphLoopPasses <= 0 ? RalphAutoPassesLabel : GapPasses(data.RalphLoopPasses),
            SettingsField.RalphLoopPassesPerStep => GapPasses(data.RalphLoopPassesPerStep),
            SettingsField.RalphLoopCheckTimeoutSeconds => SecondsValue(data.RalphLoopCheckTimeoutSeconds),
            SettingsField.RalphLoopTokenBudget => data.RalphLoopTokenBudget <= 0 ? NoBudgetLabel : TokensValue(data.RalphLoopTokenBudget),
            SettingsField.RalphLoopStopTone => Timers.TimerTones.Normalize(data.RalphLoopStopTone),
            SettingsField.CodeAuditPasses => GapPasses(data.CodeAuditPasses),
            SettingsField.CodeAuditCleanPasses => GapPasses(data.CodeAuditCleanPasses),
            SettingsField.CodeAuditLowKeepsStreak => OnOff(data.CodeAuditLowKeepsStreak),
            SettingsField.ConfirmFocusByChange => OnOff(data.ConfirmFocusByChange),
            SettingsField.CodeAuditAskUser => OnOff(data.CodeAuditAskUser),
            SettingsField.CodeAuditFocus => CodeAuditFocusValue(data.CodeAuditFocus),
            SettingsField.CodeAuditWebResearch => OnOff(data.CodeAuditWebResearch),
            SettingsField.CodeAuditPassToolCalls => ToolCallBudget(data.CodeAuditPassToolCalls),
            SettingsField.CodeAuditStopTone => Timers.TimerTones.Normalize(data.CodeAuditStopTone),
            SettingsField.TranscriptThumbnails => data.TranscriptThumbnails,
            SettingsField.FileTreeMaxLength => Entries(data.FileTreeMaxLength),
            SettingsField.FileTreeShowSizes => OnOff(data.FileTreeShowSizes),
            SettingsField.LlmOfferTools => OnOff(data.LlmOfferTools),
            SettingsField.LlmUseFunVerbs => OnOff(data.LlmUseFunVerbs),
            SettingsField.LlmOneLocalModel => OnOff(data.LlmOneLocalModel),
            SettingsField.LlmShowThinking => OnOff(data.LlmShowThinking),
            SettingsField.TranscriptCommandOutput => OnOff(data.TranscriptCommandOutput),
            SettingsField.LlmPreserveThinking => OnOff(data.LlmPreserveThinking),
            SettingsField.LlmReasoningEstimate => data.LlmReasoningEstimate,
            SettingsField.LlmSampling => SamplingText.Summary(data.LlmSampling),
            SettingsField.LlmSamplingCards => OnOff(data.LlmSamplingCards),
            SettingsField.SessionSaveThinking => OnOff(data.SessionSaveThinking),
            SettingsField.ClaudeCodeExecutable => string.IsNullOrWhiteSpace(data.ClaudeCodeExecutable) ? ClaudeAutoLabel : data.ClaudeCodeExecutable,
            SettingsField.ClaudeCodePermissions => data.ClaudeCodePermissions,
            SettingsField.ClaudeCodeModel => string.IsNullOrWhiteSpace(data.ClaudeCodeModel) ? ClaudeDefaultLabel : data.ClaudeCodeModel,
            SettingsField.ClaudeCodeEffort => string.IsNullOrWhiteSpace(data.ClaudeCodeEffort) ? ClaudeDefaultLabel : data.ClaudeCodeEffort,
            SettingsField.Advisors => OnOff(data.Advisors),
            SettingsField.AdvisorList => NeonSidekick.Advisors.AdvisorRoster.Value(data.AdvisorList),
            SettingsField.AdvisorContext => data.AdvisorContext,
            SettingsField.AdvisorCallsPerTurn => AdvisorCalls(data.AdvisorCallsPerTurn),
            SettingsField.AdvisorMaxToolIterations => AdvisorIterations(data.AdvisorMaxToolIterations),
            SettingsField.AdvisorThreadPairs => AdvisorPairs(data.AdvisorThreadPairs),
            SettingsField.AdvisorEmbedded => data.AdvisorEmbedded,
            SettingsField.AdvisorConfirm => OnOff(data.AdvisorConfirm),
            SettingsField.AnthropicApi => OnOff(data.AnthropicApi),
            SettingsField.AnthropicApiKey => ApiKeyLabel(data.AnthropicApiKey),
            SettingsField.AnthropicApiMaxTokens => Tokens(data.AnthropicApiMaxTokens),
            SettingsField.AnthropicApiPromptCaching => OnOff(data.AnthropicApiPromptCaching),
            SettingsField.ClaudeCodeServer => OnOff(data.ClaudeCodeServer),
            SettingsField.OpenAIApi => OnOff(data.OpenAIApi),
            SettingsField.OpenAIApiKey => ApiKeyLabel(data.OpenAIApiKey),
            SettingsField.OpenAIApiMaxTokens => data.OpenAIApiMaxTokens > 0 ? Tokens(data.OpenAIApiMaxTokens) : OpenAIApiMaxTokensNoneLabel,
            SettingsField.OpenAIApiOrganization => string.IsNullOrWhiteSpace(data.OpenAIApiOrganization) ? OpenAIApiHeaderNoneLabel : data.OpenAIApiOrganization.Trim(),
            SettingsField.OpenAIApiProject => string.IsNullOrWhiteSpace(data.OpenAIApiProject) ? OpenAIApiHeaderNoneLabel : data.OpenAIApiProject.Trim(),
            SettingsField.GeminiApi or SettingsField.OpenRouterApi => OnOff(HostedEntry(field, data).On),
            SettingsField.GeminiApiKey or SettingsField.OpenRouterApiKey => ApiKeyLabel(HostedEntry(field, data).Key),
            SettingsField.EmbeddedModels => EmbeddedModelsDoorLabel,
            SettingsField.EmbeddedBackend => data.EmbeddedBackend,
            SettingsField.EmbeddedContextSize => data.EmbeddedContextSize == 0 ? EmbeddedContextFitLabel : Tokens(data.EmbeddedContextSize),
            SettingsField.EmbeddedGpuLayers => data.EmbeddedGpuLayers,
            SettingsField.EmbeddedVramBudget => NeonSidekick.EmbeddedLlm.EmbeddedVramBudget.Effective(data.EmbeddedVramBudget) is > 0 and var percent ? Percent(percent) : NeonSidekick.EmbeddedLlm.EmbeddedVramBudget.Word(data.EmbeddedVramBudget),
            SettingsField.EmbeddedHfDownloadType => data.EmbeddedHfDownloadType,
            SettingsField.EmbeddedIdleUnloadMinutes => Minutes(data.EmbeddedIdleUnloadMinutes),
            SettingsField.EmbeddedVision => OnOff(data.EmbeddedVision),
            SettingsField.EmbeddedVramOnly => OnOff(data.EmbeddedVramOnly),
            SettingsField.EmbeddedLlmServer => OnOff(data.EmbeddedLlmServer),
            SettingsField.EmbeddedDrafter => OnOff(data.EmbeddedDrafter),
            SettingsField.EmbeddedKvCache => NeonSidekick.EmbeddedLlm.EmbeddedLlmText.KvSettingValue(data.EmbeddedKvCache, data.EmbeddedFitContext),
            SettingsField.EmbeddedWarmup => OnOff(data.EmbeddedWarmup),
            SettingsField.TtsSource => data.TtsSource,
            SettingsField.WebTools => OnOff(data.WebTools),
            SettingsField.GitLibTools => OnOff(data.GitLibTools),
            SettingsField.GitLibDiffMaxLines => Lines(data.GitLibDiffMaxLines),
            SettingsField.ShellCommandPolicy => data.ShellCommandPolicy,
            SettingsField.ShellCommandAllowed => Prefixes(data.ShellCommandAllowed.Count),
            SettingsField.ShellPolice => Shell.ShellText.PoliceMode(data.ShellPolice, data.ShellPoliceWatch, Shell.ShellHost.Here.Backends.HasFlag(Shell.ShellBackends.Watch)),
            SettingsField.ShellPoliceJurisdiction => Shell.ShellText.JurisdictionValue(JurisdictionCount(data)),   // the count, police on or off (IsChanged reads it)
            SettingsField.ShellPoliceForbiddenStrings => Strings(Shell.ForbiddenStrings.Sorted(data.ShellPoliceForbiddenStrings).Count),
            SettingsField.ShellPreferNative => OnOff(data.ShellPreferNative),
            SettingsField.ShellIsolation => Shell.ShellText.IsolationState(data.ShellIsolation),   // 2026-12-04: isolated or unisolated, not on or off
            SettingsField.ShellIsolationNetwork => data.ShellIsolationNetwork,
            SettingsField.ShellIsolationHosts => Shell.ShellText.HostsValue(data.ShellIsolationHosts.Count, data.ShellIsolationHostsInternet, null),   // the rules' state is LiveLabel's
            SettingsField.ShellIsolationReadFolders => Folders(data.ShellIsolationReadFolders.Count),
            SettingsField.ShellDefault => data.ShellDefault,
            SettingsField.ShellTimeoutSeconds => SecondsValue(data.ShellTimeoutSeconds),
            SettingsField.ShellForegroundCapSeconds => SecondsValue(data.ShellForegroundCapSeconds),
            SettingsField.ShellOutputMaxChars => Chars(data.ShellOutputMaxChars),
            SettingsField.ShellCodeLanguages => string.Join(", ", Shell.CodeLanguages.Resolve(data).Select(Shell.CodeLanguages.Name)),
            SettingsField.ShellCodeTimeoutSeconds => SecondsValue(data.ShellCodeTimeoutSeconds),
            SettingsField.GitLibLogMaxCommits => Commits(data.GitLibLogMaxCommits),
            SettingsField.GitLibEmail => string.IsNullOrWhiteSpace(data.GitLibEmail) ? NoGitIdentityLabel : data.GitLibEmail,
            SettingsField.GitLibName => string.IsNullOrWhiteSpace(data.GitLibName) ? NoGitIdentityLabel : data.GitLibName,
            SettingsField.ObsidianTools => OnOff(data.ObsidianTools),
            SettingsField.ObsidianAllowDelete => OnOff(data.ObsidianAllowDelete),
            SettingsField.SqlTools => OnOff(data.SqlTools),
            SettingsField.SqlMode => data.SqlMode,
            SettingsField.SqlStatementsAllowed => WriteStatementsValue(data.SqlStatementsAllowed, data.SqlMode),
            SettingsField.ComfyTools => OnOff(data.ComfyTools),
            SettingsField.HomeAssistantTools => OnOff(data.HomeAssistantTools),
            SettingsField.YouTubeTools => OnOff(data.YouTubeTools),
            SettingsField.YouTubeApiKey => ApiKeyLabel(data.YouTubeApiKey),
            SettingsField.YouTubeSearchMaxResults => Results(data.YouTubeSearchMaxResults),
            SettingsField.YouTubeAutoplay => OnOff(data.YouTubeAutoplay),
            SettingsField.YouTubeVoice => YouTube.YouTubeVoiceMode.Resolve(data.YouTubeVoice),
            SettingsField.YouTubeOpenLinksIn => YouTube.YouTubeOpenLinksIn.TryParse(data.YouTubeOpenLinksIn, out var youTubeTarget) ? YouTube.YouTubeOpenLinksIn.Name(youTubeTarget) : YouTube.YouTubeOpenLinksIn.Default,
            SettingsField.VideoTools => OnOff(data.VideoTools),
            SettingsField.VideoFilesPlayIn => Viewer.VideoFilesPlayIn.TryParse(data.VideoFilesPlayIn, out var videoTarget) ? Viewer.VideoFilesPlayIn.Name(videoTarget) : Viewer.VideoFilesPlayIn.Default,
            SettingsField.YouTubeSearchOrder => YouTube.YouTubeSearchFilters.Defaults(data).Order,
            SettingsField.YouTubeSafeSearch => YouTube.YouTubeSearchFilters.Defaults(data).SafeSearch,
            SettingsField.YouTubeRegion => YouTube.YouTubeSearchFilters.Defaults(data).Region is { Length: > 0 } region ? region : NoYouTubeRegionLabel,
            SettingsField.YouTubeLanguage => YouTube.YouTubeSearchFilters.Defaults(data).Language is { Length: > 0 } language ? language : NoYouTubeLanguageLabel,
            SettingsField.HomeAssistantUrl => string.IsNullOrWhiteSpace(data.HomeAssistantUrl) ? NoHomeAssistantUrlLabel : data.HomeAssistantUrl,
            SettingsField.HomeAssistantToken => ApiKeyLabel(data.HomeAssistantToken),
            SettingsField.HomeAssistantTest => HomeAssistantTestLabel,
            SettingsField.HomeAssistantActionPolicy => HomeAssistant.HaPolicy.Resolve(data.HomeAssistantActionPolicy),
            SettingsField.HomeAssistantAssistAgent => string.IsNullOrWhiteSpace(data.HomeAssistantAssistAgent) ? DefaultAssistAgentLabel : data.HomeAssistantAssistAgent,
            SettingsField.HomeAssistantTimeoutSeconds => SecondsValue(data.HomeAssistantTimeoutSeconds),
            SettingsField.PrintTools => OnOff(data.PrintTools),
            SettingsField.PrintActionPolicy => Printing.PrintPolicy.Resolve(data.PrintActionPolicy),
            SettingsField.PrintDefaultPrinter => string.IsNullOrWhiteSpace(data.PrintDefaultPrinter) ? WindowsDefaultPrinterLabel : data.PrintDefaultPrinter,
            SettingsField.PrintFontSize => data.PrintFontSize.ToString(CultureInfo.InvariantCulture) + " pt",
            SettingsField.PdfEngine => Pdf.PdfEngine.Resolve(data.PdfEngine),
            SettingsField.ComfyUrl => string.IsNullOrWhiteSpace(data.ComfyUrl) ? NoComfyUrlLabel : data.ComfyUrl,
            SettingsField.ComfyTimeoutSeconds => SecondsValue(data.ComfyTimeoutSeconds),
            SettingsField.ComfyMaxPicturesPerCall => ComfyPictures(data.ComfyMaxPicturesPerCall),
            SettingsField.ComfyReinforceNegatives => OnOff(data.ComfyReinforceNegatives),
            SettingsField.ComfyShowPrompts => OnOff(data.ComfyShowPrompts),
            SettingsField.ComfyCaretMention => OnOff(data.ComfyCaretMention),
            SettingsField.ComfyPictureStrip => OnOff(data.ComfyPictureStrip),
            SettingsField.BotChatLlmMode => data.BotChatLlmMode,
            SettingsField.BotChatMultiEmbedded => data.BotChatMultiEmbedded,
            SettingsField.BotChatMultiEmbeddedKill => OnOff(data.BotChatMultiEmbeddedKill),
            SettingsField.LlmMidTurnUsage => data.LlmMidTurnUsage,
            SettingsField.BotChatLimitedComfyWorkflows => LimitedNamesValue(data.BotChatLimitedComfyWorkflows),
            SettingsField.BotChatImageMode => data.BotChatImageMode,
            SettingsField.BotChatImg2ImgMode => data.BotChatImg2ImgMode,
            SettingsField.BotChatImageAsync => OnOff(data.BotChatImageAsync),
            SettingsField.BotChatNonTtsDelaySeconds => SecondsLabel(data.BotChatNonTtsDelaySeconds),
            SettingsField.BotChatMaxTurns => data.BotChatMaxTurns == 0 ? BotChatNoLimitLabel : Turns(data.BotChatMaxTurns),
            SettingsField.BotChatLimitedTools => LimitedNamesValue(data.BotChatLimitedTools),
            SettingsField.BotChatVision => OnOff(data.BotChatVision),
            SettingsField.BotChatLimitedSkills => LimitedNamesValue(data.BotChatLimitedSkills),
            SettingsField.BotChatMemory => OnOff(data.BotChatMemory),
            SettingsField.BotChatMemoryMode => data.BotChatMemoryMode,
            SettingsField.ComfyWorkflowsOffered => ComfyWorkflowsValue(data.ComfyWorkflowsOffered, InstalledComfyWorkflows(profileDirectory)),
            SettingsField.ComfyTest => ComfyTestConnectionLabel,
            SettingsField.SqlConnectionsOffered => OfferedRowValue(SqlOfferedValue(data.SqlConnectionsOffered, Sql.SqlConfigFile.LoadCatalog(profileDirectory, Profiles.HomeOf(profileDirectory)))),
            SettingsField.SqlPercentMention => OnOff(data.SqlPercentMention),
            SettingsField.SqlQueryMaxRows => SqlRows(data.SqlQueryMaxRows),
            SettingsField.SqlQueryTimeoutSeconds => SecondsValue(data.SqlQueryTimeoutSeconds),
            SettingsField.QueryResultMaxChars => Chars(data.QueryResultMaxChars),
            SettingsField.OracleTools => OnOff(data.OracleTools),
            SettingsField.OracleMode => data.OracleMode,
            SettingsField.OracleStatementsAllowed => WriteStatementsValue(data.OracleStatementsAllowed, data.OracleMode),
            SettingsField.OracleConnectionsOffered => OfferedRowValue(OracleOfferedValue(data.OracleConnectionsOffered, Oracle.OracleConfigFile.LoadCatalog(profileDirectory, Profiles.HomeOf(profileDirectory)))),
            SettingsField.OraclePercentMention => OnOff(data.OraclePercentMention),
            SettingsField.OracleQueryMaxRows => SqlRows(data.OracleQueryMaxRows),
            SettingsField.OracleQueryTimeoutSeconds => SecondsValue(data.OracleQueryTimeoutSeconds),
            SettingsField.MySqlTools => OnOff(data.MySqlTools),
            SettingsField.MySqlMode => data.MySqlMode,
            SettingsField.MySqlStatementsAllowed => WriteStatementsValue(data.MySqlStatementsAllowed, data.MySqlMode),
            SettingsField.MySqlConnectionsOffered => OfferedRowValue(MySqlOfferedValue(data.MySqlConnectionsOffered, MySql.MySqlConfigFile.LoadCatalog(profileDirectory, Profiles.HomeOf(profileDirectory)))),
            SettingsField.MySqlPercentMention => OnOff(data.MySqlPercentMention),
            SettingsField.MySqlQueryMaxRows => SqlRows(data.MySqlQueryMaxRows),
            SettingsField.MySqlQueryTimeoutSeconds => SecondsValue(data.MySqlQueryTimeoutSeconds),
            SettingsField.SqliteTools => OnOff(data.SqliteTools),
            SettingsField.SqliteMode => data.SqliteMode,
            SettingsField.SqliteStatementsAllowed => SqliteStatementsValue(data.SqliteStatementsAllowed, data.SqliteMode),
            SettingsField.SqliteDatabasesOffered => OfferedRowValue(SqliteOfferedValue(data.SqliteDatabasesOffered, Sqlite.SqliteConfigFile.LoadCatalog(profileDirectory, Profiles.HomeOf(profileDirectory)))),
            SettingsField.SqliteSandboxFiles => OnOff(data.SqliteSandboxFiles),
            SettingsField.SqlitePercentMention => OnOff(data.SqlitePercentMention),
            SettingsField.SqliteQueryMaxRows => SqlRows(data.SqliteQueryMaxRows),
            SettingsField.SqliteQueryTimeoutSeconds => SecondsValue(data.SqliteQueryTimeoutSeconds),
            SettingsField.DuckDbTools => OnOff(data.DuckDbTools),
            SettingsField.DuckDbMode => data.DuckDbMode,
            SettingsField.DuckDbStatementsAllowed => DuckDbStatementsValue(data.DuckDbStatementsAllowed, data.DuckDbMode),
            SettingsField.DuckDbDatabasesOffered => OfferedRowValue(DuckDbOfferedValue(data.DuckDbDatabasesOffered, DuckDb.DuckDbConfigFile.LoadCatalog(profileDirectory, Profiles.HomeOf(profileDirectory)))),
            SettingsField.DuckDbSandboxFiles => OnOff(data.DuckDbSandboxFiles),
            SettingsField.DuckDbPercentMention => OnOff(data.DuckDbPercentMention),
            SettingsField.DuckDbQueryMaxRows => SqlRows(data.DuckDbQueryMaxRows),
            SettingsField.DuckDbQueryTimeoutSeconds => SecondsValue(data.DuckDbQueryTimeoutSeconds),
            SettingsField.PostgresTools => OnOff(data.PostgresTools),
            SettingsField.PostgresMode => data.PostgresMode,
            SettingsField.PostgresStatementsAllowed => WriteStatementsValue(data.PostgresStatementsAllowed, data.PostgresMode),
            SettingsField.PostgresConnectionsOffered => OfferedRowValue(PostgresOfferedValue(data.PostgresConnectionsOffered, Postgres.PostgresConfigFile.LoadCatalog(profileDirectory, Profiles.HomeOf(profileDirectory)))),
            SettingsField.PostgresPercentMention => OnOff(data.PostgresPercentMention),
            SettingsField.PostgresQueryMaxRows => SqlRows(data.PostgresQueryMaxRows),
            SettingsField.PostgresQueryTimeoutSeconds => SecondsValue(data.PostgresQueryTimeoutSeconds),
            SettingsField.UncTools => OnOff(data.UncTools),
            SettingsField.UncWrites => OnOff(data.UncWrites),
            SettingsField.UncSharesOffered => OfferedRowValue(UncOfferedValue(data.UncSharesOffered, Unc.UncConfigFile.LoadCatalog(profileDirectory, Profiles.HomeOf(profileDirectory)))),
            SettingsField.UncStarMention => OnOff(data.UncStarMention),
            SettingsField.DockerTools => OnOff(data.DockerTools),
            SettingsField.EventLogTools => OnOff(data.EventLogTools),
            SettingsField.EventLogComputersOffered => OfferedRowValue(EventLogOfferedValue(data.EventLogComputersOffered, EventLog.EventLogConfigFile.LoadCatalog(profileDirectory, Profiles.HomeOf(profileDirectory)))),
            SettingsField.EventLogMaxEvents => Events(data.EventLogMaxEvents),
            SettingsField.EventLogScanLimit => Events(data.EventLogScanLimit),
            SettingsField.DockerWrites => OnOff(data.DockerWrites),
            SettingsField.DockerEnginePipe => OperatingSystem.IsMacOS() ? Docker.DockerSocket.RowValue(data.DockerEnginePipe) : Docker.DockerPipe.Display(data.DockerEnginePipe),
            SettingsField.DockerServers => OnOff(data.DockerServers),
            SettingsField.DockerServerContainers => DockerServerContainersValue(data.DockerServerContainers),
            SettingsField.DockerServerMatchWords => DockerServerWordsValue(data.DockerServerMatchWords),
            SettingsField.DockerServerStopTimeoutSeconds => SecondsValue(data.DockerServerStopTimeoutSeconds),
            SettingsField.DockerServerPostStopDelaySeconds => SecondsValue(data.DockerServerPostStopDelaySeconds),
            SettingsField.DockerServerReadyTimeoutSeconds => SecondsValue(data.DockerServerReadyTimeoutSeconds),
            SettingsField.DockerServerOneAtATime => OnOff(data.DockerServerOneAtATime),
            SettingsField.DockerServerStopOnExit => OnOff(data.DockerServerStopOnExit),
            SettingsField.ObsidianVault => string.IsNullOrWhiteSpace(data.ObsidianVault) ? NoObsidianVaultLabel : data.ObsidianVault,
            SettingsField.WebBrowserMode => data.WebBrowserMode,
            SettingsField.WebBrowserBotcheckWindow => data.WebBrowserBotcheckWindow,
            SettingsField.BrowserPrivacy => data.BrowserPrivacy,
            SettingsField.WebOpenLinksIn => data.WebOpenLinksIn,
            SettingsField.WebUiSignInMode => data.WebBrowserSignInMode,
            SettingsField.WebBrowserHomePage => string.IsNullOrWhiteSpace(data.WebBrowserHomePage) ? BlankHomePageLabel : data.WebBrowserHomePage,
            SettingsField.WebBrowserPath => string.IsNullOrWhiteSpace(data.WebBrowserPath) ? AutoBrowserLabel(locatedBrowser) : data.WebBrowserPath,
            SettingsField.DraftEditor => string.IsNullOrWhiteSpace(data.DraftEditor) ? DefaultDraftEditorLabel : data.DraftEditor,
            SettingsField.CodeEditor => string.IsNullOrWhiteSpace(data.CodeEditor) ? (CodeEditorFound() ? DefaultCodeEditorLabel : CodeEditorMissingLabel) : data.CodeEditor,
            SettingsField.ImageEditor => string.IsNullOrWhiteSpace(data.ImageEditor) ? DefaultImageEditorLabel : data.ImageEditor,
            SettingsField.FileViewImageMaxPerCall => Pictures(data.FileViewImageMaxPerCall),
            SettingsField.FileSearchMaxResults => Results(data.FileSearchMaxResults),
            SettingsField.ImageEditQuality => data.ImageEditQuality.ToString(CultureInfo.InvariantCulture),
            SettingsField.ImageEditMetadata => Images.ImageWords.MetadataName(data.ImageEditMetadata),
            SettingsField.ImageEditMode => Images.ImageWords.EditModeName(data.ImageEditMode),
            SettingsField.ImageEditOutputFolder => string.IsNullOrWhiteSpace(data.ImageEditOutputFolder) ? ImageEditBesideLabel : data.ImageEditOutputFolder,
            SettingsField.McpServers => OnOff(data.McpServers),
            SettingsField.McpConnectTimeoutSeconds => SecondsValue(data.McpConnectTimeoutSeconds),
            SettingsField.WebBrowserNetworkMode => data.WebBrowserNetworkMode,
            SettingsField.WebSearxngUrl => string.IsNullOrWhiteSpace(data.WebSearxngUrl) ? NoSearxngUrlLabel : data.WebSearxngUrl,
            SettingsField.WebMetasearchEngines => MetasearchEnginesValue(data.WebMetasearchEngines),
            SettingsField.WebMetasearchSafeSearch => data.WebMetasearchSafeSearch,
            SettingsField.WebMetasearchBraveApiKey => ApiKeyLabel(data.WebMetasearchBraveApiKey),
            SettingsField.HuggingFaceTools => OnOff(data.HuggingFaceTools),
            SettingsField.HuggingFaceApiKey => ApiKeyLabel(data.HuggingFaceApiKey),
            SettingsField.WebSearchMaxResults => Results(data.WebSearchMaxResults),
            SettingsField.WebDownloadMaxMegabytes => Megabytes(data.WebDownloadMaxMegabytes),
            SettingsField.TtsVoicePreview => OnOff(data.TtsVoicePreview),
            SettingsField.FileTools => OnOff(data.FileTools),
            SettingsField.ImageTools => OnOff(data.ImageTools),
            SettingsField.ShoppingTools => OnOff(data.ShoppingTools),
            SettingsField.MonitorTools => OnOff(data.MonitorTools),
            SettingsField.TimerTools => OnOff(data.TimerTools),
            SettingsField.ClockTools => OnOff(data.ClockTools),
            SettingsField.HelpTools => OnOff(data.HelpTools),
            SettingsField.TimerTone => Timers.TimerTones.Normalize(data.TimerTone),
            SettingsField.TimerCommandPriority => Timers.TimerCommandPriority.Normalize(data.TimerCommandPriority),
            SettingsField.TimerLoopPriority => Timers.TimerLoopPriority.Normalize(data.TimerLoopPriority),
            // The setup's name, or none; never the setups list (a value that moved with it would mark none changed, and R would wipe the setups).
            SettingsField.MonitorProfileSetup => string.IsNullOrWhiteSpace(data.MonitorProfileSetup) ? Monitors.MonitorCommand.NoneWord : data.MonitorProfileSetup.Trim(),
            SettingsField.SkillEditor => OnOff(IsOn(SettingsField.SkillEditor, data)),
            SettingsField.CommandEditor => OnOff(IsOn(SettingsField.CommandEditor, data)),
            SettingsField.FileDeletesToRecycleBin => OnOff(data.FileDeletesToRecycleBin),
            SettingsField.FileCheckpoints => OnOff(data.FileCheckpoints),
            SettingsField.FileCheckpointKeepDays => Days(data.FileCheckpointKeepDays),
            SettingsField.FileCheckpointMaxMegabytes => Megabytes(data.FileCheckpointMaxMegabytes),
            SettingsField.FileCheckpointLargestFileMegabytes => Megabytes(data.FileCheckpointLargestFileMegabytes),
            >= SettingsField.NetworkTools and <= SettingsField.DirectoryDomainsOffered => AdminFieldValue(field, data, profileDirectory),
            SettingsField.ShoppingStores => NeonSidekick.Shopping.ShoppingText.ManageStoresLabel,
            SettingsField.ShoppingList => NeonSidekick.Shopping.ShoppingText.ManageListLabel,
            SettingsField.WebSearchMethod => data.WebSearchMethod,
            SettingsField.AskUser => OnOff(data.AskUser),
            SettingsField.AskRepeatGuard => OnOff(data.AskRepeatGuard),
            SettingsField.AskMaxQuestions => Questions(data.AskMaxQuestions),
            SettingsField.AskMaxChoices => Choices(data.AskMaxChoices),
            SettingsField.FileMentionFolderMode => data.FileMentionFolderMode,
            SettingsField.FileBrowserMode => data.FileBrowserMode,
            SettingsField.AgentSkills => OnOff(data.AgentSkills),
            SettingsField.GlobalSkills => OnOff(data.GlobalSkills),
            SettingsField.GlobalCommands => OnOff(data.GlobalCommands),
            SettingsField.WebUi => OnOff(data.WebUi),
            SettingsField.WebUiCommands => OnOff(data.WebUiCommands),
            SettingsField.WebUiConnectionDetails => OnOff(data.WebUiConnectionDetails),
            SettingsField.WebUiBotCheckControl => OnOff(data.WebUiBotCheckControl),
            SettingsField.WebUiHomeControls => OnOff(data.WebUiHomeControls),
            SettingsField.WebUiChatControls => OnOff(data.WebUiChatControls),
            SettingsField.WebUiVoice => OnOff(data.WebUiVoice),
            SettingsField.WebUiShoppingControls => OnOff(data.WebUiShoppingControls),
            SettingsField.WebUiYouTubeControls => OnOff(data.WebUiYouTubeControls),
            SettingsField.WebUiProfileTheme => OnOff(data.WebUiProfileTheme),
            SettingsField.WebUiPort => data.WebUiPort.ToString(CultureInfo.InvariantCulture),
            SettingsField.WebUiReach => data.WebUiReach,
            SettingsField.WebUiHttpsAddress => data.WebUiHttpsAddress,
            SettingsField.ExternalSkills => OnOff(data.ExternalSkills),
            SettingsField.ProjectSkills => OnOff(data.ProjectSkills),
            SettingsField.ProjectFile => OnOff(data.ProjectFile),
            SettingsField.TranscriptMarkdown => OnOff(data.TranscriptMarkdown),
            SettingsField.SkillCompactMode => data.SkillCompactMode,
            SettingsField.PastePreviewLines => Lines(data.PastePreviewLines),
            SettingsField.FileAtMention => OnOff(data.FileAtMention),
            SettingsField.SkillHashMention => OnOff(data.SkillHashMention),
            SettingsField.ToolsDollarMention => OnOff(data.ToolsDollarMention),
            SettingsField.ToolCollapseCount => Lines(data.ToolCollapseCount),
            SettingsField.CodeCollapseCount => Lines(data.CodeCollapseCount),
            SettingsField.ShowFileDiffs => OnOff(data.ShowFileDiffs),
            SettingsField.DiffMaxLines => DiffLines(data.DiffMaxLines),
            SettingsField.DiffCollapseCount => Lines(data.DiffCollapseCount),
            SettingsField.ReflectionAutoLearn => OnOff(data.ReflectionAutoLearn),
            SettingsField.ReflectionReasoning => data.ReflectionReasoning,
            SettingsField.ReflectionProfile => NeonSidekick.App.ReflectionProfile.Value(data.ReflectionProfile, Path.GetFileName(profileDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)), missing: false),   // the loaded one's own name reads "this profile"
            SettingsField.ReflectionWindow => Turns(data.ReflectionWindow),
            SettingsField.ReflectionMinToolCalls => ToolCalls(data.ReflectionMinToolCalls),
            SettingsField.ReflectionMaxRequests => Requests(data.ReflectionMaxRequests),
            SettingsField.ReflectionCooldownMinutes => Minutes(data.ReflectionCooldownMinutes),
            SettingsField.ReflectionCooldownMode => data.ReflectionCooldownMode,
            SettingsField.ReflectionMode => data.ReflectionMode,
            SettingsField.ReflectionConfirmMode => data.ReflectionConfirmMode,
            SettingsField.ReflectionIncludesSessions => OnOff(data.ReflectionIncludesSessions),
            SettingsField.ReflectionYieldsToTurns => OnOff(data.ReflectionYieldsToTurns),
            SettingsField.ReflectionEditsSupportingFiles => OnOff(data.ReflectionEditsSupportingFiles),
            SettingsField.HideExitAutocomplete => OnOff(!data.HideExitAutocomplete),   // the row asks the other way round since 2026-10-13 ("Show /exit in autocomplete"); the saved key stays
            SettingsField.EmojiPicker => OnOff(data.EmojiPicker),
            SettingsField.InputGhost => OnOff(data.InputGhost),
            SettingsField.ClearButton => OnOff(data.ClearButton),
            SettingsField.MidiInput => OnOff(data.MidiInput),
            SettingsField.CommandTypoIntercept => OnOff(data.CommandTypoIntercept),
            SettingsField.KeepMessageHistory => OnOff(data.KeepMessageHistory),
            SettingsField.WelcomeSplash => data.WelcomeSplashMode,
            SettingsField.MenuMaxHeight => data.MenuMaxHeight,
            SettingsField.SessionLogging => OnOff(data.SessionLogging),
            SettingsField.SessionNamingMode => data.SessionNamingMode,
            SettingsField.SessionShowName => data.SessionShowName,
            SettingsField.SessionTabTitle => data.SessionTabTitle,
            SettingsField.PrivateAtStart => OnOff(data.PrivateAtStart),
            SettingsField.PrivatePictures => data.PrivatePictures,
            SettingsField.PrivateDeletes => data.PrivateDeletes,
            SettingsField.PrivateLearning => OnOff(data.PrivateLearning),
            SettingsField.SessionRetentionDays => Days(data.SessionRetentionDays),
            SettingsField.SessionSearchMaxResults => Results(data.SessionSearchMaxResults),
            SettingsField.SessionTool => OnOff(data.SessionTool),
            SettingsField.ShowHeader => OnOff(data.ShowHeader),
            SettingsField.ShowWorkingDirectory => OnOff(data.ShowWorkingDirectory),
            SettingsField.StatusBarItems => App.StatusBarItems.Value(data.StatusBarItems, data.StatusBarOrder, data.StatusBarRight),
            SettingsField.HintsBar => UI.HintsBarMode.Name(UI.HintsBarMode.Resolve(data.HintsBar)),
            SettingsField.ToolbarItems => App.ToolbarItems.Value(data.ToolbarItems),
            SettingsField.ShowPerformanceBar => PerfBarItems.Value(data.PerformanceBarItems, data.PerformanceBarLook, data.PerformanceBarOrder, data.PerformanceBarLeft, data.PerformanceBarRight),
            SettingsField.ShowHomeBar => HomeBarItems.Value(data.HomeBarItems, null),
            SettingsField.BarOrder => PaneBars.Value(data.BarOrder),
            SettingsField.ThemedExternalWindows => OnOff(data.ThemedExternalWindows),
            SettingsField.ThemedBackground => OnOff(data.ThemedBackground),
            SettingsField.GradientRules => OnOff(data.GradientRules),
            SettingsField.ReplyFooter => OnOff(data.ReplyFooter),
            SettingsField.WebFooter => OnOff(data.WebFooter),
            SettingsField.CheckForUpdatesAtStart => OnOff(data.CheckForUpdatesAtStart),
            SettingsField.Theme => data.Theme,
            SettingsField.QueueMode => data.QueueMode,
            SettingsField.QueueCancelMode => data.QueueCancelMode,
            SettingsField.ModelAvatar => AvatarRules.Normalize(data.ModelAvatar) is { Length: > 0 } avatar ? EmojiText.Value(avatar, EmojiCatalog.Shipped) : NoAvatarLabel,
            SettingsField.UserAvatar => AvatarRules.Normalize(data.UserAvatar) is { Length: > 0 } face ? EmojiText.Value(face, EmojiCatalog.Shipped) : NoAvatarLabel,
            _ => "",
        };
    }

    /// <summary>The label of <see cref="SettingsField.ExternalSkills"/>, naming the folder it reads (the user's wording, 2026-09-16); the longest label there is, so it sets <see cref="LabelWidth"/>. Pinned.</summary>
    public static string ExternalSkillsName => OperatingSystem.IsMacOS() ? "External skills (.agents/skills)" : "External skills (.agents\\skills)";   // a Mac's separator, 2026-10-06

    /// <summary>
    /// How the menu shows an empty <see cref="AppSettingsData.WebBrowserPath"/>: the browser
    /// auto-detection found (<c>(auto: msedge.exe)</c>), or that it found none. Pinned.
    /// </summary>
    public static string AutoBrowserLabel(string? located) =>
        located is null ? "(auto: none found)" : "(auto: " + Path.GetFileName(located) + ")";

    /// <summary>How the menu shows an empty <see cref="AppSettingsData.WebSearxngUrl"/> (the engine is <see cref="SettingsField.WebSearchMethod"/>'s row, not this one's). Pinned.</summary>
    public const string NoSearxngUrlLabel = "(not set)";

    /// <summary>How the menu shows an empty <see cref="AppSettingsData.GitLibEmail"/> or <see cref="AppSettingsData.GitLibName"/> (2026-09-21): <c>/gituser</c> refuses until both are set (and while <see cref="AppSettingsData.GitLibTools"/> is off). Pinned.</summary>
    public const string NoGitIdentityLabel = "(not set)";

    /// <summary>How the menu shows an empty <see cref="AppSettingsData.ObsidianVault"/> (2026-09-22): no vault, so no vault tool is offered. Pinned.</summary>
    public const string NoObsidianVaultLabel = "(not set)";


    /// <summary>A <c>Botchat limited …</c> row's value while it names none (2026-09-27 as the two workflow pickers' none, which went on 2026-10-04; renamed from <c>NoBotChatWorkflowLabel</c> in that day's second code review). Pinned.</summary>
    public const string NoLimitedNamesLabel = "(none)";

    /// <summary>The <c>Botchat limited skills</c>, <c>Botchat limited tools</c> and <c>Botchat limited workflows</c> value (2026-09-27 as the preloaded skills'; all three since 2026-10-04): <see cref="NoLimitedNamesLabel"/> with none, else the names, comma-joined. Pinned.</summary>
    public static string LimitedNamesValue(IReadOnlyList<string>? names)
    {
        var kept = names?.Select(n => n.Trim()).Where(n => n.Length > 0).ToList() ?? [];
        return kept.Count == 0 ? NoLimitedNamesLabel : string.Join(", ", kept);
    }

    /// <summary>When the <c>Botchat limited skills</c> checklist has nothing to list (2026-09-27 as the preloaded skills'). Pinned.</summary>
    public const string NoSkillsToLimit = "No skills are installed for the botchat: add one to this profile's or the global skills folder.";

    /// <summary>When the <c>Botchat limited tools</c> checklist has nothing to list (2026-10-04). Pinned.</summary>
    public const string NoToolsToLimit = "No tools to list for the botchat.";

    /// <summary>
    /// The status line when a checklist dropped saved names it no longer lists (2026-10-04, the user's call: the list keeps what the
    /// checklist shows, <see cref="OfferedNames"/>): <c>ComfyUI workflows offered: dropped 2 no longer listed: a, b</c>. Pinned.
    /// </summary>
    public static string StaleDroppedNotice(SettingsField field, IReadOnlyList<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        return FieldName(field) + ": dropped " + names.Count.ToString(CultureInfo.InvariantCulture) + " no longer listed: " + string.Join(", ", names);
    }

    /// <summary>The dim note on a <c>Botchat limited skills</c> row whose skill is ticked but not listed now (2026-10-04). Pinned.</summary>
    public const string NotAvailableNote = "not available now";

    /// <summary>A ticked <c>Botchat limited skills</c> name with no skill listed now (2026-10-04): the mark, the name, <see cref="NotAvailableNote"/> dim; Enter unticks it, and then it is gone from the list. Pinned.</summary>
    public static string LimitedGoneRow(string name, int width)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Markup.Escape("[x] " + name.PadRight(width)) + Theme.DimMarkup(NotAvailableNote);
    }

    /// <summary>One <c>Botchat limited skills</c> checklist row: the mark, the name, the description cut short. Pinned.</summary>
    public static string LimitedSkillRow(Skills.Skill skill, bool chosen, int width)
    {
        ArgumentNullException.ThrowIfNull(skill);
        string about = skill.Description.Length > 60 ? skill.Description[..59] + "…" : skill.Description;
        return Markup.Escape((chosen ? "[x] " : "[ ] ") + skill.Name.PadRight(width)) + Theme.DimMarkup(about);
    }

    /// <summary>
    /// The <c>Botchat limited tools</c> checklist's rows (2026-10-04): per group a gap (the first none) and its heading — a
    /// <see cref="SectionRule"/> of the label, the count and why the main chat does not offer it, as <c>/tools</c>' Offered tab
    /// draws it — then a row per tool: the mark, the name padded to <see cref="ToolsText.NameWidth"/>, the description cut short
    /// and dim, with the tool's own note when the main chat would not offer it. The tool's name beside its row, null beside a gap
    /// or a heading; <c>Heading</c> true beside a heading (<see cref="ToolsText.HeadingRows"/>). A group with no tool is left out.
    /// The ticked names not listed closed the list under a heading of their own until 2026-10-22, when the list stopped following
    /// the MCP servers (the eight groups a bot may have): the checklist drops them as it opens instead. Pure.
    /// </summary>
    public static IReadOnlyList<(string Markup, string? Tool, bool Heading)> LimitedToolRows(IReadOnlyList<ToolGroup> groups, IReadOnlySet<string> chosen)
    {
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(chosen);
        var rows = new List<(string, string?, bool)>(64);
        foreach (var group in groups.Where(g => g.Tools.Count > 0))
        {
            if (rows.Count > 0)
            {
                rows.Add(("", null, false));
            }

            rows.Add((SectionRule.Markup(group.Label, group.Count, group.Note.Length > 0 ? group.Note : null), null, true));
            foreach (var tool in group.Tools)
            {
                string about = tool.Description.Length > 60 ? tool.Description[..59] + "…" : tool.Description;
                string note = group.Offered && group.ToolNotes.TryGetValue(tool.Name, out var why) ? "  " + why : "";
                rows.Add((Markup.Escape((chosen.Contains(tool.Name) ? "[x] " : "[ ] ") + tool.Name.PadRight(ToolsText.NameWidth)) + Theme.DimMarkup(about + note), tool.Name, false));
            }
        }

        return rows;
    }

    /// <summary>
    /// The value of <c>SQL connections</c> (later on 2026-09-23): how many of the loaded connections the profile
    /// offers, <c>none of N</c> before any is ticked (2026-10-01: null offers none; it read "all (not narrowed)" until then). Pinned.
    /// </summary>
    public static string SqlOfferedValue(IReadOnlyList<string>? offered, Sql.SqlCatalog loaded)
    {
        ArgumentNullException.ThrowIfNull(loaded);
        int kept = loaded.Offered(offered).Connections.Count;
        return (kept == 0 ? "none" : kept.ToString(CultureInfo.InvariantCulture)) + " of " + loaded.Connections.Count.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>How the menu shows <see cref="AppSettingsData.SqlQueryMaxRows"/>.</summary>
    public static string SqlRows(int value) => value.ToString("N0", CultureInfo.InvariantCulture) + (value == 1 ? " row" : " rows");

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.SqlQueryMaxRows"/>. Pinned.</summary>
    public static readonly string SqlQueryMaxRowsRangeError =
        "must be " + AppSettingsData.MinSqlQueryMaxRows.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxSqlQueryMaxRows.ToString(CultureInfo.InvariantCulture) + " rows";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.SqlQueryTimeoutSeconds"/>. Pinned.</summary>
    public static readonly string SqlQueryTimeoutRangeError =
        "must be " + AppSettingsData.MinSqlQueryTimeoutSeconds.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxSqlQueryTimeoutSeconds.ToString(CultureInfo.InvariantCulture) + " seconds";

    /// <summary>The status line when a <c>sql.json</c> could not be made or opened (2026-09-23). Pinned.</summary>
    public static string SqlEditFailedError(string path, string detail) => $"Could not open {path}: {detail}.";

    /// <summary>The settings-menu wording for a folder that is no Obsidian vault (2026-09-22). Pinned.</summary>
    public const string ObsidianVaultError = "must be the full path of a folder holding .obsidian (a vault Obsidian has opened), or empty";

    /// <summary>How the menu shows an empty <see cref="AppSettingsData.DraftEditor"/>: <c>/draft</c> hands the file to whatever Windows opens a <c>.txt</c> with. Pinned.</summary>
    public const string DefaultDraftEditorLabel = "(default .txt editor)";

    /// <summary>How the menu shows an empty <see cref="AppSettingsData.CodeEditor"/> (2026-12-13): <c>/code</c> finds VS Code. Pinned.</summary>
    public const string DefaultCodeEditorLabel = "(VS Code)";

    /// <summary>An empty <see cref="AppSettingsData.CodeEditor"/> with no VS Code where its installers put it (2026-12-13). Pinned.</summary>
    public const string CodeEditorMissingLabel = "(VS Code not found)";

    /// <summary>
    /// Whether VS Code is installed, for <see cref="DefaultCodeEditorLabel"/> (2026-12-13): <see cref="Files.CodeEditorFinder.Here"/> by
    /// default; tests set it, so the suite never reads the real disk. Process-wide: a test puts it back.
    /// </summary>
    internal static Func<bool> CodeEditorFound { get; set; } = () => Files.CodeEditorFinder.Here() is not null;

    /// <summary>How the menu shows an empty <see cref="AppSettingsData.ImageEditor"/>: a double-clicked picture opens in the built-in viewer (later on 2026-09-27, the user's call; "(default image viewer)", the app Windows registers, before). Pinned.</summary>
    public const string DefaultImageEditorLabel = "(built-in viewer)";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.WebBrowserPath"/>. Pinned.</summary>
    public const string BrowserPathError = "must be the full path of an existing executable, or empty to find Edge, Chrome or Brave";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.WebSearxngUrl"/>. Pinned.</summary>
    public const string SearxngUrlError = "must be an http or https URL, or empty";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.WebBrowserHomePage"/> (2026-10-13). Pinned.</summary>
    public const string HomePageError = "must be a web address, or empty for the blank page";

    /// <summary>How the menu shows an empty <see cref="AppSettingsData.WebBrowserHomePage"/>: the blank page. Pinned.</summary>
    public const string BlankHomePageLabel = "(blank page)";

    /// <summary>
    /// How the menu shows an empty <see cref="AppSettingsData.ClaudeCodeExecutable"/> (2026-09-27): looked for on the PATH and in the installer's folder.
    /// <c>(looked up)</c> until 2026-12-05 (the user's ask: the word <c>Web › Browser path</c> uses); the one found is in the row's band. Pinned.
    /// </summary>
    public const string ClaudeAutoLabel = "(auto)";

    /// <summary>How the menu shows an empty <see cref="AppSettingsData.ClaudeCodeModel"/> or <see cref="AppSettingsData.ClaudeCodeEffort"/> (2026-09-27): the CLI decides. Pinned.</summary>
    public const string ClaudeDefaultLabel = "(Claude Code's default)";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.ClaudeCodeExecutable"/>. Pinned.</summary>
    public const string ClaudeExecutableError = "must be the full path of an existing file, or empty to look for Claude Code";

    /// <summary>One row of the Claude-permissions picker: the level and its hint, padded to eleven (<c>read-only</c> is nine). Pinned.</summary>
    public static string ClaudePermissionLabel(string name) =>
        Markup.Escape(name.PadRight(11)) + Theme.DimMarkup(Claude.ClaudePermission.Describe(name));

    /// <summary>One row of the Claude-effort picker: the word, or <paramref name="blank"/> (<see cref="ClaudeDefaultLabel"/>; the Claude Code advisor tool's own until it was retired, 2026-10-10) for the blank first row. Pinned.</summary>
    public static string ClaudeEffortLabel(string name, string blank = ClaudeDefaultLabel) => Markup.Escape(name.Length == 0 ? blank : name);

    /// <summary>One alias row of a Claude-model picker: the alias padded to eight and its hint, or <paramref name="blank"/> for the blank first row. Pinned.</summary>
    public static string ClaudeModelLabel(string name, string blank = ClaudeDefaultLabel) =>
        name.Length == 0 ? Markup.Escape(blank) : Markup.Escape(name.PadRight(8)) + Theme.DimMarkup(Claude.ClaudeModels.Describe(name));

    /// <summary>A Claude-model picker's last row: <c>Other…</c>, the saved full name after it when there is one, else what the row does. Pinned.</summary>
    public static string ClaudeModelOtherLabel(string? saved) =>
        Markup.Escape(ClaudeModelOtherWord.PadRight(8)) + Theme.DimMarkup(
            !string.IsNullOrWhiteSpace(saved) && Claude.ClaudeModels.AliasOf(saved) is null ? "(" + saved.Trim() + ")" : "type a full model name");

    /// <summary>The Claude-model pickers' typed row. Pinned.</summary>
    public const string ClaudeModelOtherWord = "Other…";

    /// <summary>One row of the advisor-context picker (the Advisors tab's <c>Advisors › Context</c>; the Claude Code advisor tool's until 2026-10-10): the word and its hint, padded to eight. Pinned.</summary>
    public static string AdvisorContextLabel(string name) =>
        Markup.Escape(name.PadRight(8)) + Theme.DimMarkup(NeonSidekick.Advisors.AdvisorContextMode.Describe(name));

    /// <summary>
    /// How the menu shows <see cref="AppSettingsData.AnthropicApiKey"/> (2026-09-27): <c>(none)</c>, <see cref="ApiKeyEncryptedLabel"/>
    /// for the DPAPI value the menu saves (its blob says nothing worth masking), else <see cref="Mask"/> of a plain one
    /// (a variable, a hand edit). Pinned.
    /// </summary>
    public static string ApiKeyLabel(string? stored) =>
        string.IsNullOrWhiteSpace(stored) ? "(none)" : Sql.WindowsCredentials.IsProtected(stored) ? ApiKeyEncryptedLabel : Mask(stored.Trim());

    /// <summary>The Anthropic API key row's value while an encrypted key is saved. Pinned.</summary>
    public const string ApiKeyEncryptedLabel = "(set, encrypted)";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.AnthropicApiMaxTokens"/>. Pinned.</summary>
    public static readonly string AnthropicApiMaxTokensRangeError =
        "must be " + AppSettingsData.MinAnthropicApiMaxTokens.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxAnthropicApiMaxTokens.ToString(CultureInfo.InvariantCulture) + " tokens";

    /// <summary>The warning when DPAPI could not encrypt the key and it was saved as typed. Pinned.</summary>
    public static string AnthropicApiKeyPlainWarning(string reason) => $"Anthropic API key saved unencrypted: {reason}.";

    /// <summary>The warning when DPAPI (or the Keychain) could not encrypt a saved LLM server's key (2026-09-28; an entry's since 2026-12-09): kept as typed. Pinned.</summary>
    public static string LlmApiKeyPlainWarning(string reason) => $"The server's key was saved unencrypted: {reason}.";

    /// <summary>How the menu shows <see cref="AppSettingsData.AdvisorCallsPerTurn"/> (the Claude Code advisor tool's cap's until 2026-10-10). Pinned.</summary>
    public static string AdvisorCalls(int value) => value.ToString("N0", CultureInfo.InvariantCulture) + (value == 1 ? " call" : " calls");

    /// <summary>How the menu shows an empty <see cref="AppSettingsData.HomeAssistantUrl"/> (2026-09-28): no server, so no Home Assistant tool. Pinned.</summary>
    public const string NoHomeAssistantUrlLabel = "(not set)";

    /// <summary>The value column of the <c>HomeAssistant › Test connection</c> action row (2026-09-28). Pinned.</summary>
    public const string HomeAssistantTestLabel = "Enter to ask the server for its version";

    /// <summary>How the menu shows an empty <see cref="AppSettingsData.HomeAssistantAssistAgent"/> (2026-09-28). Pinned.</summary>
    public const string DefaultAssistAgentLabel = "(Home Assistant's default)";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.HomeAssistantUrl"/>. Pinned.</summary>
    public const string HomeAssistantUrlError = "must be an http or https URL (http://localhost:8123), or empty";

    /// <summary><i>Web UI › HTTPS address</i>'s refusal (2026-10-31; the menu's shape since 2026-11-01, the webui-https review's P5-6). Pinned.</summary>
    public static readonly string WebUiHttpsAddressError =
        "must be auto, off, or an https://host[:port] address of at most " + NeonSidekick.WebUi.WebUiHttpsSetting.MaxAddressChars.ToString(CultureInfo.InvariantCulture) + " characters";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.HomeAssistantTimeoutSeconds"/>. Pinned.</summary>
    public static string HomeAssistantTimeoutRangeError =>
        "must be " + AppSettingsData.MinHomeAssistantTimeoutSeconds.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxHomeAssistantTimeoutSeconds.ToString(CultureInfo.InvariantCulture) + " seconds";

    /// <summary>The warning when DPAPI could not encrypt the token (2026-09-28): it is kept as typed. Pinned.</summary>
    public static string HomeAssistantTokenPlainWarning(string reason) => $"HomeAssistant › API key saved unencrypted: {reason}.";

    /// <summary>The warning when DPAPI could not encrypt the YouTube API key (2026-10-05): it is kept as typed. Pinned.</summary>
    public static string YouTubeApiKeyPlainWarning(string reason) => $"YouTube › API key saved unencrypted: {reason}.";

    /// <summary>The warning when DPAPI could not encrypt the Web metasearch Brave API key (2026-11-07): it is kept as typed. Pinned.</summary>
    public static string BraveApiKeyPlainWarning(string reason) => $"Web › Metasearch Brave API key saved unencrypted: {reason}.";   // the row's name since later on 2026-11-07

    /// <summary>The Hugging Face API key saved plain (2026-12-05), as the other keys say it.</summary>
    public static string HuggingFaceApiKeyPlainWarning(string reason) => $"HuggingFace › Access token saved unencrypted: {reason}.";

    /// <summary>How the menu shows an empty <see cref="AppSettingsData.YouTubeRegion"/> (2026-10-08): no region asked for. Pinned.</summary>
    public const string NoYouTubeRegionLabel = "(any region)";

    /// <summary>How the menu shows an empty <see cref="AppSettingsData.YouTubeLanguage"/> (2026-10-08): no language favoured. Pinned.</summary>
    public const string NoYouTubeLanguageLabel = "(any language)";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.YouTubeRegion"/> (2026-10-08). Pinned.</summary>
    public const string YouTubeRegionError = "must be two letters (US, GB, DE), or empty for any region";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.YouTubeLanguage"/> (2026-10-08). Pinned.</summary>
    public const string YouTubeLanguageError = "must be a language code (en, es, zh-Hans), or empty for any language";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.EventLogMaxEvents"/> (2026-10-15). Pinned.</summary>
    public static readonly string EventLogMaxEventsRangeError =
        "must be " + AppSettingsData.MinEventLogMaxEvents.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxEventLogMaxEvents.ToString(CultureInfo.InvariantCulture) + " events";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.EventLogScanLimit"/> (2026-10-15). Pinned.</summary>
    public static readonly string EventLogScanLimitRangeError =
        "must be " + AppSettingsData.MinEventLogScanLimit.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxEventLogScanLimit.ToString(CultureInfo.InvariantCulture) + " events";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.YouTubeSearchMaxResults"/>. Pinned.</summary>
    public static readonly string YouTubeSearchMaxResultsRangeError =
        "must be " + AppSettingsData.MinYouTubeSearchMaxResults.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxYouTubeSearchMaxResults.ToString(CultureInfo.InvariantCulture) + " results";

    /// <summary>A row of the action-policy picker: the name padded, what it does dim (2026-09-28).</summary>
    public static string HomeAssistantPolicyLabel(string name) =>
        Markup.Escape(name.PadRight(8)) + Theme.DimMarkup(HomeAssistant.HaPolicy.Describe(name));

    /// <summary>A row of the print-policy picker: the name padded, what it does dim (2026-09-28).</summary>
    public static string PrintPolicyLabel(string name) =>
        Markup.Escape(name.PadRight(8)) + Theme.DimMarkup(Printing.PrintPolicy.Describe(name));

    /// <summary>A row of the PDF-engine picker: the name padded, what it does dim (2026-10-03).</summary>
    public static string PdfEngineLabel(string name) =>
        Markup.Escape(name.PadRight(8)) + Theme.DimMarkup(Pdf.PdfEngine.Describe(name));

    /// <summary>How the menu shows an empty <see cref="AppSettingsData.PrintDefaultPrinter"/> (2026-09-28), and the picker's first row.</summary>
    public static string WindowsDefaultPrinterLabel => OperatingSystem.IsMacOS() ? "(system default)" : Printing.PrintText.Supported ? "(Windows default)" : "(none: printing needs Windows or a Mac)";   // a Mac's since 2026-10-08, CUPS' default

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.PrintFontSize"/>.</summary>
    public static string PrintFontSizeRangeError =>
        "must be " + Printing.PrintLayout.MinFontSize.ToString(CultureInfo.InvariantCulture) + " to " + Printing.PrintLayout.MaxFontSize.ToString(CultureInfo.InvariantCulture) + " points";

    /// <summary>How the menu shows an empty <see cref="AppSettingsData.ComfyUrl"/> (2026-09-24): no server, so no image tool. Pinned.</summary>
    public const string NoComfyUrlLabel = "(not set)";

    /// <summary>How the menu shows an empty <see cref="AppSettingsData.TtsHttpUrl"/> (2026-10-05, the default since then, as ComfyUI › URL's). Pinned.</summary>
    public const string NoTtsUrlLabel = "(not set)";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.ComfyUrl"/>. Pinned.</summary>
    public const string ComfyUrlError = "must be an http or https URL (http://host:8188), or empty";

    /// <summary>How the menu shows <see cref="AppSettingsData.ComfyMaxPicturesPerCall"/>. Pinned.</summary>
    public static string ComfyPictures(int value) => value.ToString("N0", CultureInfo.InvariantCulture) + (value == 1 ? " picture" : " pictures");

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.ComfyMaxPicturesPerCall"/>. Pinned.</summary>
    public static readonly string ComfyMaxPicturesRangeError =
        "must be " + AppSettingsData.MinComfyMaxPicturesPerCall.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxComfyMaxPicturesPerCall.ToString(CultureInfo.InvariantCulture) + " pictures";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.ComfyTimeoutSeconds"/>. Pinned.</summary>
    public static readonly string ComfyTimeoutRangeError =
        "must be " + AppSettingsData.MinComfyTimeoutSeconds.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxComfyTimeoutSeconds.ToString(CultureInfo.InvariantCulture) + " seconds";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.SessionRetentionDays"/>. Pinned.</summary>
    public static readonly string SessionRetentionDaysRangeError =
        "must be " + AppSettingsData.MinSessionRetentionDays.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxSessionRetentionDays.ToString(CultureInfo.InvariantCulture) + " days";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.SessionSearchMaxResults"/>. Pinned.</summary>
    public static readonly string SessionSearchMaxResultsRangeError =
        "must be " + AppSettingsData.MinSessionSearchMaxResults.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxSessionSearchMaxResults.ToString(CultureInfo.InvariantCulture) + " results";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.FileViewImageMaxPerCall"/>. Pinned.</summary>
    public static readonly string ViewImageMaxPerCallRangeError =
        "must be " + AppSettingsData.MinViewImageMaxPerCall.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxViewImageMaxPerCall.ToString(CultureInfo.InvariantCulture) + " pictures";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.ImageEditQuality"/> (2026-10-04). Pinned.</summary>
    public static readonly string ImageEditQualityRangeError =
        "must be " + AppSettingsData.MinImageEditQuality.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxImageEditQuality.ToString(CultureInfo.InvariantCulture);

    /// <summary>How the menu shows an empty <see cref="AppSettingsData.ImageEditOutputFolder"/> (2026-10-04): the result lands beside its source. Pinned.</summary>
    public const string ImageEditBesideLabel = "(beside the source)";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.ImageEditOutputFolder"/>: a folder under the profile's images folder since 2026-10-10 (the user's ask; the working directory's from 2026-10-04, the Camera output folder's words until it moved, 2026-10-09). Pinned.</summary>
    /// <summary>A picture folder another picture setting already saves into (2026-11-28, the a9235f1e review's #60): each folder has its own purge.</summary>
    public static string PictureFolderShared(string other) => $"is the same folder as {other}: each picture folder needs its own, since each has a purge";

    /// <summary>A folder inside one of the app's picture folders (2026-12-14, review #14): its purge would empty this one too. Pinned.</summary>
    public static string PictureFolderInside(string other) => $"is inside the folder of {other}: its purge would empty this one too";

    /// <summary>
    /// Why <paramref name="text"/> can't be <paramref name="field"/>'s folder, or null (2026-11-28, the a9235f1e review's #60/#95: one rule for
    /// the six picture-folder rows). <paramref name="ownError"/> for a rooted path or one with a <c>..</c> segment, its blanks trimmed first
    /// (<c>x/ ..</c> climbed out); <see cref="PictureFolderShared"/> for the folder another of the six names now, or the Home Assistant stills'
    /// fixed <c>home-cameras</c>, matched in any case. Empty (the images folder itself) stays allowed for every row: each purge refuses it.
    /// The fixed folders and the rule live in <see cref="Images.PictureFolders"/> since 2026-12-14 (review #5 of the series over
    /// 906496a9^..ce6dae73): a clash already saved in a profile is refused by <c>image_edit</c> itself, never written into.
    /// </summary>
    internal static string? PictureFolderProblem(SettingsField field, string text, AppSettingsData data, string ownError)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(data);
        if (Path.IsPathRooted(text.Trim()) || text.Split('/', '\\').Any(s => s.Trim() == ".."))
        {
            return ownError;
        }

        // The app's fixed picture folders (2026-12-13, Item #2: their settings went, so Edit output is the one row left to check). A folder inside
        // one is refused too (2026-12-14, review #14: camera/edits was emptied, whole, with the camera's purge and /imgclear).
        return Images.PictureFolders.Problem(text) is { } clash
            ? clash.Inside ? PictureFolderInside(clash.Owner) : PictureFolderShared(clash.Owner)
            : null;
    }

    public const string ImageEditOutputFolderError = "must be a folder under the profile's images folder (a relative path), or empty";

    /// <summary>A row of the image-edit metadata picker: the name padded, what it keeps dim (2026-10-04).</summary>
    public static string ImageEditMetadataLabel(string name) =>
        Markup.Escape(name.PadRight(8)) + Theme.DimMarkup(Images.ImageWords.DescribeMetadata(name));

    /// <summary>A row of the image-edit mode picker: the name padded, where the result goes dim (later on 2026-10-04).</summary>
    public static string ImageEditModeLabel(string name) =>
        Markup.Escape(name.PadRight(20)) + Theme.DimMarkup(Images.ImageWords.DescribeEditMode(name));

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.FileSearchMaxResults"/> (2026-10-01). Pinned.</summary>
    public static readonly string FileSearchMaxResultsRangeError =
        "must be " + AppSettingsData.MinFileSearchMaxResults.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxFileSearchMaxResults.ToString(CultureInfo.InvariantCulture) + " results";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.WebDownloadMaxMegabytes"/> (2026-10-01). Pinned.</summary>
    public static readonly string WebDownloadMaxMegabytesRangeError =
        "must be " + AppSettingsData.MinWebDownloadMaxMegabytes.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxWebDownloadMaxMegabytes.ToString(CultureInfo.InvariantCulture) + " MB";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.FileCheckpointKeepDays"/> (2026-10-28). Pinned.</summary>
    public static readonly string FileCheckpointKeepDaysRangeError =
        "must be " + AppSettingsData.MinFileCheckpointKeepDays.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxFileCheckpointKeepDays.ToString(CultureInfo.InvariantCulture) + " days";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.FileCheckpointMaxMegabytes"/> (2026-10-28). Pinned.</summary>
    public static readonly string FileCheckpointMaxMegabytesRangeError =
        "must be " + AppSettingsData.MinFileCheckpointMaxMegabytes.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxFileCheckpointMaxMegabytes.ToString(CultureInfo.InvariantCulture) + " MB";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.FileCheckpointLargestFileMegabytes"/> (2026-10-28). Pinned.</summary>
    public static readonly string FileCheckpointLargestFileMegabytesRangeError =
        "must be " + AppSettingsData.MinFileCheckpointLargestFileMegabytes.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxFileCheckpointLargestFileMegabytes.ToString(CultureInfo.InvariantCulture) + " MB";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.QueryResultMaxChars"/> (2026-10-01). Pinned.</summary>
    public static readonly string QueryResultMaxCharsRangeError =
        "must be " + AppSettingsData.MinQueryResultMaxChars.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxQueryResultMaxChars.ToString(CultureInfo.InvariantCulture) + " characters";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.McpConnectTimeoutSeconds"/>. Pinned.</summary>
    public static readonly string McpConnectTimeoutRangeError =
        "must be " + AppSettingsData.MinMcpConnectTimeout.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxMcpConnectTimeout.ToString(CultureInfo.InvariantCulture) + " seconds";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.ShellTimeoutSeconds"/>. Pinned.</summary>
    public static readonly string ShellTimeoutSecondsRangeError =
        "must be " + AppSettingsData.MinShellTimeoutSeconds.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxShellTimeoutSeconds.ToString(CultureInfo.InvariantCulture) + " seconds";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.ShellForegroundCapSeconds"/>. Pinned.</summary>
    public static readonly string ShellForegroundCapSecondsRangeError =
        "must be " + AppSettingsData.MinShellForegroundCapSeconds.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxShellForegroundCapSeconds.ToString(CultureInfo.InvariantCulture) + " seconds";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.ShellOutputMaxChars"/>. Pinned.</summary>
    public static readonly string ShellOutputMaxCharsRangeError =
        "must be " + AppSettingsData.MinShellOutputMaxChars.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxShellOutputMaxChars.ToString(CultureInfo.InvariantCulture) + " chars";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.ShellCodeTimeoutSeconds"/>. Pinned.</summary>
    public static readonly string ShellCodeTimeoutSecondsRangeError =
        "must be " + AppSettingsData.MinShellCodeTimeoutSeconds.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxShellCodeTimeoutSeconds.ToString(CultureInfo.InvariantCulture) + " seconds";

    /// <summary>One row of the code-languages list: the mark, the language, its hint and <see cref="NotFoundSuffix"/> when its interpreter is not installed (padded to eleven). Pinned.</summary>
    public static string CodeLanguageLabel(string name, bool enabled, bool installed) =>
        Markup.Escape((enabled ? "[x] " : "[ ] ") + name.PadRight(11)) + Theme.DimMarkup(Shell.CodeLanguages.Describe(name) + (installed ? "" : NotFoundSuffix));

    /// <summary>
    /// One row of the police's jurisdiction checklist (2026-12-04, the user's ask): the checklists' box, the name padded to <paramref name="nameCells"/>,
    /// two spaces and the dim <paramref name="description"/> (2026-12-09, Item #14: every row described, as <see cref="CodeLanguageLabel"/>; until
    /// then only the locked row's note). Pinned.
    /// </summary>
    public static string PoliceJurisdictionLabel(string name, bool on, string description, int nameCells) =>
        Markup.Escape((on ? "[x] " : "[ ] ") + TextCells.Cell(name, nameCells) + "  ") + Theme.DimMarkup(description);

    /// <summary>How many of the police's five jurisdictions <paramref name="data"/> has on: the required one and each switch that is.</summary>
    public static int JurisdictionCount(AppSettingsData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return Shell.ShellText.PoliceJurisdictionNames.Length - Shell.ShellPoliceChecks.Switchable.Length
            + Shell.ShellPoliceChecks.Switchable.Count(which => Shell.ShellPoliceChecks.SwitchOn(data, which));
    }

    /// <summary>
    /// The checklists' hint (the code-languages list's first; A and N since 2026-09-29, <see cref="ChecklistButtons"/>). Since 2026-12-23 (the
    /// user's ask: every checklist filters as you type) the buttons answer Alt+letter and every letter types (<see cref="PickFilteredChecklistAsync"/>). Pinned.
    /// </summary>
    public const string ToggleKeys = "Enter / Space = on/off · Alt + a all · n none · " + MenuFilter.TypeAndBackKeys;

    /// <summary>
    /// <see cref="ToggleKeys"/> on a row that can't be flipped (2026-12-04, the user's ask: the police jurisdiction's Paths and Trusted files):
    /// no <c>Enter / Space = on or off</c>, the buttons' keys kept.
    /// </summary>
    public const string LockedToggleKeys = "Alt + a all · n none · " + MenuFilter.TypeAndBackKeys;

    /// <summary>
    /// The checklists' first title-row button (2026-09-29, the user's ask, the Folders pane's <c>collapse all</c> its
    /// model): every row ticked. On Show toolbar, Botchat limited skills, Botchat limited tools, the connection managers, ComfyUI
    /// workflows offered and Shell › Code languages. Pinned.
    /// </summary>
    public const string SelectAllButton = "⊞ select all";

    /// <summary>The key that is <see cref="SelectAllButton"/>.</summary>
    public const char SelectAllKey = 'a';

    /// <summary>The checklists' second button (2026-09-29): every row unticked — refused on Shell › Code languages, where one stays. Pinned.</summary>
    public const string SelectNoneButton = "⊠ select none";

    /// <summary>The key that is <see cref="SelectNoneButton"/>.</summary>
    public const char SelectNoneKey = 'n';

    /// <summary>The checklists' buttons: select all (index 0), select none (index 1).</summary>
    public static readonly IReadOnlyList<MenuButton> ChecklistButtons = [new(SelectAllButton, SelectAllKey), new(SelectNoneButton, SelectNoneKey)];

    private const int SelectAllIndex = 0;
    private const int SelectNoneIndex = 1;

    /// <summary>
    /// Show toolbar's third title-row button (2026-09-29, the user's ask, beside select all and select none): the checklist
    /// back to <see cref="App.ToolbarItems.Defaults"/>, which saves as null so the profile follows a later default. Since
    /// 2026-10-05 SQLite statements allowed's too (the user's ask), back to <see cref="Sqlite.SqliteStatementKinds.Default"/>. Pinned.
    /// </summary>
    public const string DefaultsButton = "⊡ default";

    /// <summary>The key that is <see cref="DefaultsButton"/>.</summary>
    public const char DefaultsKey = 'd';

    /// <summary>The buttons of a checklist with a default (Show toolbar, SQLite statements allowed): <see cref="ChecklistButtons"/>, then default (index 2).</summary>
    public static readonly IReadOnlyList<MenuButton> DefaultChecklistButtons = [.. ChecklistButtons, new(DefaultsButton, DefaultsKey)];

    /// <summary>
    /// The connection managers' buttons (2026-11-28, the a9235f1e review's #54): <see cref="ChecklistButtons"/>, then
    /// <see cref="ConnectionOpenFileButton"/> (index 2). Beside <see cref="ChecklistButtons"/>, so it is set after it.
    /// </summary>
    public static readonly IReadOnlyList<MenuButton> ConnectionChecklistButtons = [.. ChecklistButtons, new(ConnectionOpenFileButton, ConnectionOpenFileKey)];

    private const int DefaultsIndex = 2;

    /// <summary>The hint of a checklist with a default: <see cref="ToggleKeys"/> with D (2026-09-29, Show toolbar's; SQLite statements allowed's since 2026-10-05). Pinned.</summary>
    public const string DefaultToggleKeys = "Enter / Space = on/off · Alt + a all · n none · d default · " + MenuFilter.TypeAndBackKeys;

    /// <summary>
    /// Show toolbar's hint (2026-10-12, the user's ask: the home bar picker's move keys on this checklist): <see cref="DefaultToggleKeys"/>
    /// with the move. Shift+Home/End (to the top or the bottom) and Delete (unchecks) work too, but the hint leaves them out to stay
    /// on one row of a 120-cell window; the docs and <c>neon_help</c> name them. Pinned.
    /// </summary>
    /// <remarks>
    /// Since 2026-12-23 (the filter): the move and the side one piece, which the filtering hint drops whole (a filter turns both off), the divider
    /// on Alt+V (a button on a filtering page answers Alt alone, and <c>+</c> takes Shift on most layouts), and the buttons in the Alt form.
    /// </remarks>
    public const string ToolbarToggleKeys = "Space = on/off · " + MoveSideKeys + " · Alt + v divider · a all · n none · d default · " + MenuFilter.TypeAndBackKeys;   // the side since 2026-10-13 (the user's ask: pinned left or right); the divider later that day, Enter left unnamed to keep one row

    /// <summary>The bars' move-and-side piece of a hint (2026-12-23): it starts with <see cref="MenuFilter.MoveKeys"/>, so the filtering hint drops it.</summary>
    public const string MoveSideKeys = MenuFilter.MoveKeys + "/←/→ = move";   // ←/→ pin to a side, which reads as a move; ", side" made the tool bar's Esc = close form 120 cells

    /// <summary>The Tool bar checklist's fourth title-row button (2026-10-13, the user's ask: dividers on the tool bar): a new divider after the cursor's item. Pinned.</summary>
    public const string DividerButton = "+ divider";

    /// <summary>The key that is <see cref="DividerButton"/>.</summary>
    public const char DividerKey = 'v';   // '+' until 2026-12-23: Alt alone answers on a filtering page

    /// <summary>The Tool bar checklist's buttons: <see cref="DefaultChecklistButtons"/>, then <see cref="DividerButton"/> (index 3).</summary>
    public static readonly IReadOnlyList<MenuButton> DividerChecklistButtons = [.. DefaultChecklistButtons, new(DividerButton, DividerKey)];

    private const int DividerIndex = 3;

    /// <summary>The Performance bar checklist's look button's index (2026-10-14): after <see cref="DefaultChecklistButtons"/>, where the tool bar's divider is.</summary>
    private const int LookIndex = 3;

    /// <summary>
    /// The show/hide button on the Tool bar, Performance bar and Home bar pages (2026-11-07, the user's ask: "no way to show/hide" a bar from its
    /// page): the bar's state, in the look button's form. A press does what <c>/toolbar</c>, <c>/perfbar</c> or <c>/homebar</c> alone does, so
    /// hiding keeps the items and a second press brings them back, where <c>n</c> forgets them. Pinned.
    /// </summary>
    public static string ShowBarButton(bool shown) => shown ? "bar: shown" : "bar: hidden";

    /// <summary>
    /// The key that is <see cref="ShowBarButton"/> on the Tool bar and Performance bar pages (2026-11-07). The hints leave it out: they are 115
    /// and 112 cells, and <c>· h = hide</c> would pass the 119-cell row; the docs and <c>neon_help</c> name it. The Home bar picker's button has
    /// no key (the user's pick), since its tabs filter as you type. Pinned.
    /// </summary>
    public const char ShowBarKey = 'h';

    /// <summary>
    /// Show performance bar's hint: <see cref="ToolbarToggleKeys"/>' words, the same page since 2026-10-12 (the user's ask), without
    /// the side (2026-10-13: the bar stays centred). From
    /// 2026-09-30 the page's title row also held the looks (<c>t / g / l = look</c> in the hint, a radio button per look after
    /// default); they went on 2026-10-12, and since 2026-10-14 (the user's ask) one button after default steps through them
    /// (<see cref="PerfBarMode.LookButton"/>, <c>l = look</c>), as the Queue pane's mode button does. Pinned.
    /// </summary>
    public const string PerfBarToggleKeys = "Space = on/off · " + MoveSideKeys + " · Alt + a all · n none · d default · l look · " + MenuFilter.TypeAndBackKeys;   // Enter left unnamed since the look came (2026-10-14), to keep one row, as the tool bar's   // the side since later on 2026-10-13 (the user's ask: pinned left, center or right)

    /// <summary>The Hint bar checklist's hint (2026-10-12): the toolbar's keys, the same string until the tool bar's dividers (2026-10-13). Pinned.</summary>
    public const string StatusBarToggleKeys = "Space = on/off · " + MoveSideKeys + " · Alt + a all · n none · d default · " + MenuFilter.TypeAndBackKeys;

    /// <summary>The Toolbar order page's hint (2026-10-12): the move keys and default, nothing to check. Pinned.</summary>
    public const string BarOrderKeys = "Shift+↑/↓ = move · Shift+Home/End = top or bottom · d = default · Esc = back";

    /// <summary>The Toolbar order page's title row (2026-10-12, the user's ask: a way back to the default order on the page): <see cref="DefaultsButton"/> alone, index 0.</summary>
    public static readonly IReadOnlyList<MenuButton> BarOrderButtons = [new(DefaultsButton, DefaultsKey)];

    private const int BarOrderDefaultIndex = 0;

    /// <summary>The status line when the last language would go: at least one stays (the user's rule, 2026-09-21). Pinned.</summary>
    public const string LastLanguageError = "At least one language stays on.";

    /// <summary>One row of the command-policy picker: the toolbar's glyph (2026-12-02), the mode and its hint (padded to five: <c>yolo</c> is four). Pinned.</summary>
    public static string CommandPolicyLabel(string name) =>
        Markup.Escape(Glyphed(ValueGlyph(SettingsField.ShellCommandPolicy, name)) + name.PadRight(5)) + Theme.DimMarkup(Shell.CommandPolicy.Describe(name));

    /// <summary>
    /// The toolbar's glyph for a <c>Shell policy</c> or <c>Shell › Police</c> value (2026-12-02, the user's ask: the row, its picker and the toolbar's
    /// slot show the same one): 🚫 off, 🔒 ask, 🚀 yolo; 🥷 off, 👮 patrol, 🕵️ detective; Shell isolation's 🫧 on, 🦋 off (later that day, with its toolbar
    /// slot). Null for another field or value. The toolbar reads it too
    /// (<c>ChatScreen.ToolbarGlyph</c>), so they can't drift apart. Pure.
    /// </summary>
    public static string? ValueGlyph(SettingsField field, string value) => field switch
    {
        SettingsField.ShellCommandPolicy => value switch
        {
            "off" => ChatScreen.CmdOffToolGlyph,
            "ask" => ChatScreen.CmdAskToolGlyph,
            "yolo" => ChatScreen.CmdYoloToolGlyph,
            _ => null,
        },
        SettingsField.ShellIsolation => value switch
        {
            "on" or Shell.ShellText.IsolatedWord => UI.ScreenPane.IsolationGlyph,   // the row's own words since 2026-12-04
            "off" or Shell.ShellText.UnisolatedWord => Shell.ShellText.IsolationOffGlyph,
            _ => null,
        },
        SettingsField.ShellIsolationNetwork => Shell.IsolationNetworks.Glyph(value),   // 2026-12-04: the row wears its picker's glyph
        SettingsField.ShellPolice => value switch
        {
            Shell.ShellText.PoliceOff => ChatScreen.NinjaToolGlyph,
            Shell.ShellText.PolicePatrol => ChatScreen.PoliceToolGlyph,
            Shell.ShellText.PoliceDetective => ChatScreen.WatchToolGlyph,
            _ => null,
        },
        _ => null,
    };

    /// <summary>A value's glyph and a space before it (spaced where the terminal draws a selector sequence narrow), or nothing.</summary>
    private static string Glyphed(string? glyph) => glyph is null ? "" : TextCells.Spaced(glyph) + " ";

    /// <summary>One row of the default-shell picker: the shell, its hint, and <see cref="NotFoundSuffix"/> when it is not installed (padded to eleven: <c>powershell</c> is ten). Pinned.</summary>
    public static string ShellLabel(string name, bool installed) =>
        Markup.Escape(name.PadRight(11)) + Theme.DimMarkup(Shell.ShellKinds.Describe(name) + (installed ? "" : NotFoundSuffix));

    /// <summary>After a shell's hint on the picker while it is not installed. Pinned.</summary>
    public const string NotFoundSuffix = " — not found";

    /// <summary>
    /// The plain listing's word for an empty allowed list (<c>ToolsMenu.AllowedCommandLines</c>, a console without the pane); the bare word
    /// since 2026-09-23 (the user's call). The list itself shows <see cref="AddAllowedCommandRow"/> alone when empty since 2026-12-01. Pinned.
    /// </summary>
    public const string NoAllowedCommandsRow = "(none)";

    /// <summary>
    /// The allowed-commands list's first row, always there (2026-12-01, the user's ask: an add row like the forbidden strings'): Enter on it
    /// opens the slot, and a typed command saves the prefixes the command reader makes from it. Pinned.
    /// </summary>
    public const string AddAllowedCommandRow = "+ Add a command…";

    /// <summary>The footer under <see cref="AddAllowedCommandRow"/> (2026-12-01): the prefix rule isn't obvious, so it is said. Pinned.</summary>
    public const string AddAllowedCommandNote = "type a command; what it starts with is allowed always";

    /// <summary>
    /// The allowed-commands list's hint without the pane (the Spectre prompt, no buttons): the top row adds, a prefix's row removes it.
    /// The policy buttons' <c>o / a / y</c> went on 2026-12-01 (the user's ask: the policy has its own row, command and toolbar slot). Pinned.
    /// </summary>
    public const string AllowedCommandsKeys = "Enter = add or remove · Esc = back";

    /// <summary>
    /// The allowed-commands list's hint on the pane, where <see cref="AllowedCommandButtons"/> is (2026-12-01, the user's ask). Spaced as
    /// the house's pieces, so a typed filter drops <c>c = clear all</c> (<see cref="MenuFilter.WithoutLetterKeys"/>); Shift+Del clears too,
    /// unhinted, as on <c>/browser links</c>. Pinned.
    /// </summary>
    public const string AllowedCommandsPaneKeys = "Enter = add or remove · Alt + c clear all · Esc = back";

    /// <summary>The allowed-commands list's title-row button while it holds anything (2026-12-01, the user's ask): <c>⊠ clear all</c>, <c>c</c> or Shift+Del.</summary>
    public static readonly IReadOnlyList<MenuButton> AllowedCommandButtons =
        [new(QueueMenu.ClearAllButton, QueueMenu.ClearAllKey) { NamedKey = ConsoleKey.Delete, NamedModifiers = ConsoleModifiers.Shift }];   // Shift+Del clears too

    /// <summary>
    /// The yes/no before clear all (2026-12-01): the whole list's counts, never only the filtered rows, the session's own allows named
    /// when there are any. Pinned.
    /// </summary>
    public static string ClearAllowedQuestion(int total, int session) =>
        "Clear all " + total.ToString(CultureInfo.InvariantCulture) + (total == 1 ? " allowed command" : " allowed commands")
        + (session > 0 ? " (" + session.ToString(CultureInfo.InvariantCulture) + " for this session)" : "") + "? Each will ask again.";

    /// <summary>The notice after clear all: <c>Shell › Allowed commands: all 31 cleared</c>. Pinned.</summary>
    public static string AllowedClearedNotice(int total) => FieldName(SettingsField.ShellCommandAllowed) + ": all " + total.ToString(CultureInfo.InvariantCulture) + " cleared";

    /// <summary>
    /// The notice after an add (2026-12-01): <c>Shell › Allowed commands: git push added</c>, several joined by commas, and the ones already
    /// there named after a semicolon. Pinned.
    /// </summary>
    public static string AllowedAddedNotice(IReadOnlyList<string> added, IReadOnlyList<string> already) =>
        FieldName(SettingsField.ShellCommandAllowed) + ": " + string.Join(", ", added) + " added"
        + (already.Count > 0 ? "; " + string.Join(", ", already) + (already.Count == 1 ? " is" : " are") + " already in the list" : "");

    /// <summary>The notice when every prefix of the typed command is in the list already: nothing saved. Pinned.</summary>
    public static string AllowedDuplicateNotice(IReadOnlyList<string> already) =>
        FieldName(SettingsField.ShellCommandAllowed) + ": " + string.Join(", ", already) + (already.Count == 1 ? " is" : " are") + " already in the list";

    /// <summary>The notice when the typed line makes no prefix that can be saved (a script, an unreadable line, <c>$x = 1</c>): nothing saved. Pinned.</summary>
    public static string AllowedRefusedNotice(string typed) => FieldName(SettingsField.ShellCommandAllowed) + ": \"" + typed + "\" has no command that can be allowed";

    /// <summary>The question before an allowed prefix goes (2026-10-07, every list's remove asks). Pinned.</summary>
    public static string RemovePrefixQuestion(string prefix) => $"Remove \"{prefix}\" from the allowed commands? It will ask again.";

    /// <summary>The question before a forbidden string goes (2026-10-07). Pinned.</summary>
    public static string RemoveForbiddenQuestion(string entry) => $"Remove \"{entry}\" from the forbidden strings? Commands holding it are no longer refused for it.";

    /// <summary>The allowed-commands footer's last line under a saved prefix (2026-10-07; "allowed always" since 2026-11-23, to match <see cref="SavedAllowsHeading"/>). Pinned.</summary>
    public const string AllowedCommandNote = "allowed always: a command that starts with this runs without asking";

    /// <summary>
    /// The allowed-commands list's heading over the session's own allows (2026-11-23, the user's ask: the approval pane's <i>Allow for this
    /// session</i> listed first, set apart), shown only while the session holds any (<see cref="SessionAllows"/>). Pinned.
    /// </summary>
    public const string SessionAllowsHeading = "This session";

    /// <summary>The allowed-commands list's heading over the saved prefixes while session allows show above them (2026-11-23, the user's pick: the approval's <i>Allow always</i>). Pinned.</summary>
    public const string SavedAllowsHeading = "Always";

    /// <summary>The note on <see cref="SavedAllowsHeading"/> while nothing is saved (2026-11-23): the house's empty group, no <see cref="NoAllowedCommandsRow"/> under it. Pinned.</summary>
    public const string SavedAllowsEmptyNote = "none saved";

    /// <summary>The allowed-commands footer's last line under a session allow (2026-11-23), kept to one row of the footer (<see cref="MenuFooter.Last"/>). Pinned.</summary>
    public const string SessionAllowedNote = "this session only: runs without asking until the app closes or the profile changes";

    /// <summary>The question before a session allow is forgotten (2026-11-23, the user's ask: as a saved prefix's remove asks). Pinned.</summary>
    public static string ForgetSessionAllowQuestion(string prefix) => $"Forget \"{prefix}\" for this session? It will ask again.";

    /// <summary>The notice after a session allow is forgotten (2026-11-23), shaped as <see cref="PrefixRemovedNotice"/>. Pinned.</summary>
    public static string SessionForgottenNotice(string prefix) => FieldName(SettingsField.ShellCommandAllowed) + ": " + prefix + " forgotten for this session";

    /// <summary>
    /// After a session allow's prefix without the pane (2026-11-23): the Spectre prompt shows no heading rows, so each session row says what
    /// it is. Drawn dim. Pinned.
    /// </summary>
    public const string SessionRowTag = " (this session)";

    /// <summary>The forbidden strings' footer's last line under a string (2026-10-07). Pinned.</summary>
    public const string ForbiddenStringNote = "a command that holds this is refused, whatever the policy says";

    /// <summary>
    /// The allowed-commands list's hint while nothing is allowed: the add row alone (2026-12-01; the policy buttons' keys until then). Pinned.
    /// </summary>
    public const string AllowedCommandsEmptyKeys = "Enter = add · Esc = back";

    /// <summary>
    /// The yes/no asked before <c>Shell policy</c> saves <c>yolo</c> (2026-10-02, the user's call: a move into <c>yolo</c> asks
    /// first, from <c>ask</c> or from <c>off</c>; a move to <c>ask</c> never does; reworded later that day, the user's): the Shell tab's
    /// row and <c>/shell policy yolo</c> (the allowed list's 🚀 button until 2026-12-01). Pinned.
    /// </summary>
    public const string YoloConfirmQuestion = "Change shell policy to yolo (all commands accepted)?";

    /// <summary>
    /// The yes/no asked before <c>Shell › Police</c> goes from on to off (2026-10-02, the user's ask), on its
    /// on/off page wherever that opens — <c>/tools shell police</c> (<c>/police</c> until 2026-10-09) and the picker's P button, Ctrl+Alt+O, the toolbar's officer, the Tools pane's Shell tab; a move
    /// to on never asks; "commands and scripts" since 2026-10-12 (the user's ask: the police check run_command's lines too). Pinned.
    /// </summary>
    public const string PoliceOffConfirmQuestion = "Disable shell police (commands and scripts run unchecked)?";

    /// <summary>The forbidden-strings list's first row, always there (2026-10-03): Enter on it opens the slot to type one into. Pinned.</summary>
    public const string AddForbiddenRow = "+ Add a string…";

    /// <summary>The forbidden-strings list's hint: the top row adds, a string's row removes it. Pinned.</summary>
    public const string ForbiddenKeys = "Enter = add or remove · Esc = back";

    /// <summary>The notice after a string is added: <c>Shell › Police forbidden: rm -rf added</c>. Pinned.</summary>
    public static string ForbiddenAddedNotice(string entry) => FieldName(SettingsField.ShellPoliceForbiddenStrings) + ": " + entry + " added";

    /// <summary>The notice when the typed string is in the list already (case and spacing ignored, as the police matches): nothing saved. Pinned.</summary>
    public static string ForbiddenDuplicateNotice(string entry) => FieldName(SettingsField.ShellPoliceForbiddenStrings) + ": " + entry + " is already in the list";

    /// <summary>The notice after a string is removed: <c>Shell › Police forbidden: rm -rf removed</c>. Pinned.</summary>
    public static string ForbiddenRemovedNotice(string entry) => FieldName(SettingsField.ShellPoliceForbiddenStrings) + ": " + entry + " removed";

    /// <summary>
    /// The forbidden-strings list's title-row button (2026-10-08, the user's ask): the list back to
    /// <see cref="Shell.ForbiddenStrings.Defaults"/> after a yes to <see cref="RestoreForbiddenQuestion"/>, for a profile from before
    /// the defaults shipped or one whose list was edited. Replaces, never merges: a string the user added goes with the rest. Pinned.
    /// </summary>
    public const string RestoreForbiddenButton = "↺ restore defaults";

    /// <summary>The key that is <see cref="RestoreForbiddenButton"/>.</summary>
    public const char RestoreForbiddenKey = 'r';

    /// <summary>The forbidden-strings list's buttons (2026-10-08): <see cref="RestoreForbiddenButton"/> alone. Pinned.</summary>
    public static readonly IReadOnlyList<MenuButton> ForbiddenButtons = [new(RestoreForbiddenButton, RestoreForbiddenKey)];

    /// <summary>The forbidden-strings list's hint on the pane, where the button is (2026-10-08); the prompt keeps <see cref="ForbiddenKeys"/>. Pinned.</summary>
    public const string ForbiddenPaneKeys = "Enter = add or remove · r = restore defaults · Esc = back";

    /// <summary>
    /// The yes/no before <see cref="RestoreForbiddenButton"/> replaces the list (2026-10-08): an empty list is filled, a list with
    /// strings is replaced and the question says what goes. Pinned.
    /// </summary>
    public static string RestoreForbiddenQuestion(int count, int defaults) => count == 0
        ? $"Restore the {defaults} default forbidden strings?"
        : $"Replace the list ({Strings(count)}) with the {defaults} default strings? Any you added are removed.";

    /// <summary>The notice after the defaults are back: <c>Shell › Police forbidden: 49 defaults restored</c>. Pinned.</summary>
    public static string ForbiddenRestoredNotice(int defaults) => FieldName(SettingsField.ShellPoliceForbiddenStrings) + ": " + defaults.ToString(CultureInfo.InvariantCulture) + " defaults restored";

    /// <summary>
    /// The read-folders list's first row (2026-11-30): Enter opens a typed slot under the list (2026-12-02, the user's ask: paste a path, as the
    /// allowed commands' add row takes a line; the folder picker until then, now <see cref="ReadFolderBrowseButton"/>). Pinned.
    /// </summary>
    public const string AddReadFolderRow = "+ Add a folder…";

    /// <summary>Under <see cref="AddReadFolderRow"/> (2026-12-02): what the slot takes. Pinned.</summary>
    public const string AddReadFolderNote = "type or paste a folder's full path; b browses for one";

    /// <summary>The same without the folder picker (no pane). Pinned.</summary>
    public const string AddReadFolderNoteTyped = "type or paste a folder's full path";

    /// <summary>The read-folders list's browse button on the title row (2026-12-02): the <c>/cwd browse</c> folder tree, with the pane. Pinned.</summary>
    public const string ReadFolderBrowseButton = "≡ browse";

    /// <summary>The key that presses <see cref="ReadFolderBrowseButton"/>.</summary>
    public const char ReadFolderBrowseKey = 'b';

    /// <summary>The read-folders list's buttons (2026-12-02): <see cref="ReadFolderBrowseButton"/> alone. Pinned.</summary>
    public static readonly IReadOnlyList<MenuButton> ReadFolderButtons = [new(ReadFolderBrowseButton, ReadFolderBrowseKey)];

    /// <summary>The read-folders list's hint; on the pane with the folder picker, <see cref="ReadFoldersBrowseKeys"/>. Pinned.</summary>
    public const string ReadFoldersKeys = "Enter = add or remove · Del = remove · Esc = back";

    /// <summary>The read-folders list's hint where <see cref="ReadFolderBrowseButton"/> is (2026-12-02). Pinned.</summary>
    public const string ReadFoldersBrowseKeys = "Enter = add or remove · b = browse · Del = remove · Esc = back";

    /// <summary>Under a read folder's row: what it is for. Pinned.</summary>
    public const string ReadFolderNote = "isolated commands may read and run programs from this folder";

    /// <summary>The yes/no before a read folder goes. Pinned.</summary>
    public static string RemoveReadFolderQuestion(string folder) => $"Remove {folder} from the isolation folders? Isolated commands can no longer read it.";

    /// <summary>
    /// The yes/no before <c>/shell isolation folders &lt;folder&gt;</c> adds one (2026-12-03, plan reactive-taco item #2: the doctor's <c>+</c> note),
    /// <see cref="RemoveReadFolderQuestion"/>'s twin. Pinned.
    /// </summary>
    public static string AddReadFolderQuestion(string folder) => $"Add {folder} to the isolation folders? Isolated commands can then read and run programs from it.";

    /// <summary>The notice after a read folder is added. Pinned.</summary>
    public static string ReadFolderAddedNotice(string folder) => FieldName(SettingsField.ShellIsolationReadFolders) + ": " + folder + " added";

    /// <summary>The notice after a read folder is removed. Pinned.</summary>
    public static string ReadFolderRemovedNotice(string folder) => FieldName(SettingsField.ShellIsolationReadFolders) + ": " + folder + " removed";

    /// <summary>The notice when a folder is refused, with the reason (<see cref="Shell.ShellContainment.ReadFolderReason"/>). Pinned.</summary>
    public static string ReadFolderRefusedNotice(string folder, string reason) => FieldName(SettingsField.ShellIsolationReadFolders) + ": " + folder + " not added: " + reason;

    /// <summary>The notice when the folder is in the list already. Pinned.</summary>
    public static string ReadFolderDuplicateNotice(string folder) => FieldName(SettingsField.ShellIsolationReadFolders) + ": " + folder + " is already in the list";

    // ── Isolation hosts (2026-12-24) ────────────────────────────────────────

    /// <summary>
    /// Under the add row (<see cref="AddHostRow"/>, the admin lists' own): what to type, a line a row, with a range written out (2026-12-24, the
    /// user's ask: "range:port" alone left how a range is spelled to a guess). Pinned.
    /// </summary>
    public const string AddIsolationHostNote = "type an address, address:port or a range, then a note:\n192.168.1.20:5432 Postgres\n192.168.1.0/24:631 printers";

    /// <summary>The hosts page's first row (2026-12-25, the user's pick of its name): whether <c>hosts</c> reaches the internet too. Pinned.</summary>
    public const string HostsBeyondRow = "Beyond this list";

    /// <summary>What <see cref="HostsBeyondRow"/> says, the glyphs the isolation network picker's own. Pinned.</summary>
    public static string HostsBeyondValue(bool internet) =>
        internet ? Shell.IsolationNetworks.InternetGlyph + " internet" : Shell.IsolationNetworks.NoneGlyph + " blocked";

    /// <summary>
    /// Under <see cref="HostsBeyondRow"/>, a line a row. What the internet leaves closed depends on the list (2026-12-26, the review's #12 and #15): with
    /// hosts <paramref name="listed"/> the firewall rules close every private address, with none it is Windows' own word, the networks marked Private.
    /// </summary>
    public static string HostsBeyondNote(bool internet, bool listed) => HostsBeyondRow + "\n" + (internet, listed) switch
    {
        (true, true) => "isolated commands also reach the internet, but no other private address\nwhat they read from a listed host can be sent out",
        (true, false) => "isolated commands reach the internet, but no network Windows marks Private",
        (false, true) => "isolated commands reach the listed hosts and nothing else",
        _ => "isolated commands reach nothing: no hosts are listed",
    };

    /// <summary>The notice after a flip. Pinned.</summary>
    public static string HostsBeyondNotice(bool internet) => FieldName(SettingsField.ShellIsolationHosts) + ": beyond this list, " + HostsBeyondValue(internet);

    /// <summary>
    /// The title row's button that sets the rules through Windows' administrator prompt (2026-12-25, the user's ask; it copied the command to paste until
    /// then, which <see cref="HostsCopyButton"/> still does). Not over rules that match already (2026-12-28, the user's ask): there is nothing to set. Pinned.
    /// </summary>
    public const string HostsSetButton = "🛡️ set firewall rules";   // the shields: the user's, 2026-12-25

    /// <summary>The key that presses <see cref="HostsSetButton"/>.</summary>
    public const char HostsSetKey = 's';   // a until later on 2026-12-25 (the user's call: s sets, r removes)

    /// <summary>The button that removes the rules the same way (2026-12-24, the user's ask: the way back), only while there are any. Pinned.</summary>
    public const string HostsRemoveButton = "🛡️ remove firewall rules";

    /// <summary>The key that presses <see cref="HostsRemoveButton"/>.</summary>
    public const char HostsRemoveKey = 'r';

    /// <summary>The button that copies the command instead: the one that sets the rules, or the one that removes them where that is all there is
    /// to do: over an empty list, and since 2026-12-28 (the user's ask) over rules that match. Pinned.</summary>
    public const string HostsCopyButton = "⧉ copy command";

    /// <summary>The key that presses <see cref="HostsCopyButton"/>.</summary>
    public const char HostsCopyKey = 'c';

    /// <summary>The hosts list's hint with the keys that are there. Pinned.</summary>
    public static string HostsKeys(bool sets, bool removes, bool copies) =>
        "Enter = add, edit or switch · Del = remove" + (sets ? " · s = set rules" : "") + (removes ? " · r = remove rules" : "") + (copies ? " · c = copy command" : "") + " · Esc = back";

    /// <summary>Without the pane there is no Del: an entry edited to nothing is removed after the question. Pinned.</summary>
    public const string HostsPromptKeys = "Enter = add, edit or switch, an empty line removes · Esc = back";

    /// <summary>The row's state while an entry can't be read. Pinned.</summary>
    public const string HostsUnreadableShort = "an entry can't be read";

    /// <summary>The column a host's note starts in, at least. Pinned.</summary>
    public const int HostNoteColumn = 28;

    /// <summary>Under a host's row: what it opens. Pinned.</summary>
    public static string HostNote(Shell.IsolationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        return "isolated commands may connect to " + (host.Prefix < 32 ? "these addresses" : "this address")
            + (host.Port is null ? ", on every port" : host.Prefix < 32 ? " on this port" : " and port");
    }

    /// <summary>The yes/no before a host goes, its note beside it. Pinned.</summary>
    public static string RemoveHostQuestion(string target, string note) =>
        $"Remove {target}{(note.Length == 0 ? "" : " (" + note + ")")}? Isolated commands can no longer reach it.";

    /// <summary>The notices after a host is added, changed or removed, refused, or listed already. Pinned.</summary>
    public static string HostAddedNotice(string host) => FieldName(SettingsField.ShellIsolationHosts) + ": " + host + " added";

    /// <inheritdoc cref="HostAddedNotice"/>
    public static string HostChangedNotice(string host) => FieldName(SettingsField.ShellIsolationHosts) + ": " + host + " saved";

    /// <inheritdoc cref="HostAddedNotice"/>
    public static string HostRemovedNotice(string host) => FieldName(SettingsField.ShellIsolationHosts) + ": " + host + " removed";

    /// <inheritdoc cref="HostAddedNotice"/>
    public static string HostRefusedNotice(string typed, string reason) => FieldName(SettingsField.ShellIsolationHosts) + ": " + typed + " not saved: " + reason;

    /// <inheritdoc cref="HostAddedNotice"/>
    public static string HostDuplicateNotice(string target) => FieldName(SettingsField.ShellIsolationHosts) + ": " + target + " is already in the list";

    /// <summary>
    /// One row of the isolation network picker: its glyph (2026-12-04, <see cref="Shell.IsolationNetworks.Glyph"/>) padded to two cells (both's four until 🌉, 2026-12-09) and a
    /// space, the word padded, then what it opens (<see cref="Shell.IsolationNetworks.Describe"/>), dimmed as the other pickers' hints are
    /// (2026-12-19, the user's catch: as bright as the names until then). Pinned.
    /// </summary>
    public static string IsolationNetworkLabel(string name) =>
        Markup.Escape(TextCells.Cell(Shell.IsolationNetworks.Glyph(name) ?? "", Shell.IsolationNetworks.GlyphCells) + " " + name.PadRight(9))
            + Theme.DimMarkup(Shell.IsolationNetworks.Describe(name, !OperatingSystem.IsMacOS()));

    /// <summary>The notice when the list already is the defaults (case ignored): nothing asked, nothing saved. Pinned.</summary>
    public static string ForbiddenAlreadyDefaultsNotice => FieldName(SettingsField.ShellPoliceForbiddenStrings) + ": already the defaults";

    /// <summary>
    /// The <i>Shell › Isolation</i> page's button (2026-12-01, the user's pick, the police's shape): removes the profile's container after a yes,
    /// shown only while there is one and, since 2026-12-03 (the user's pick), isolation is off. <c>🗑️ purge</c> since 2026-12-03 (the user's ask,
    /// one space after the glyph; <c>purge</c> until then), the doctor's purge line's glyph. Pinned.
    /// </summary>
    public static readonly string IsolationPurgeButton = Shell.ShellText.PurgeGlyph + " purge";

    /// <summary>The key that is <see cref="IsolationPurgeButton"/>.</summary>
    public const char IsolationPurgeKey = 'p';

    /// <summary>The isolation page's hint with the purge button. Pinned.</summary>
    public const string IsolationToggleKeys = "Enter = choose · p = purge · Esc = back";

    /// <summary>The isolation page's footer rows: the status block's longest shape (container, folder, a few grants, holders, network).</summary>
    public const int IsolationFooterRows = 8;

    /// <summary>
    /// The offered button of the ComfyUI, SQL, Oracle, MySQL, SQLite, PostgreSQL and UNC tool pages (2026-10-05, the user's ask:
    /// the police page's strings button for the "… offered" checklists): the checklist, opened from wherever that page opens —
    /// the toolbar's 🎨 🛢️ 🔮 🐬 🪶 🐘 and UNC item, <c>/tools &lt;group&gt;</c>, the tab's switch row. Two spaces after the glyph
    /// (later that day, the user's ask: the one real space still read as "☑offered" — Windows Terminal gives ☑ one cell, as
    /// <see cref="UI.TextCells"/> counts it, but draws it from the colour emoji font two cells wide over the space after it, as
    /// the yolo button's ⚠ was until 2026-11-23, so the second space is the one that shows). Pinned.
    /// </summary>
    public const string OfferedButton = "☑  offered";

    /// <summary>What a manager row's count ends with ("2 of 3 offered", 2026-11-27), which the offered button leaves off.</summary>
    public const string OfferedSuffix = " offered";

    /// <summary>A list's value on its row (2026-12-20): <c>2 of 4 offered</c>, <c>none of 3 offered</c>, or <see cref="EmptyListLabel"/> when its file holds nothing to offer. Pure.</summary>
    internal static string OfferedRowValue(string count) => string.Equals(count, "none of 0", StringComparison.Ordinal) ? EmptyListLabel : count + OfferedSuffix;

    /// <summary>
    /// The offered button's title: <see cref="OfferedButton"/> with the offered row's own value, <c>☑  offered (2 of 5)</c> or
    /// <c>☑  offered (none of 3)</c>, or <c>☑  offered (none)</c> with nothing in the file. Pinned.
    /// </summary>
    public static string OfferedTitle(string value) => OfferedButton + " " + (value == EmptyListLabel ? value : "(" + value + ")");   // an empty list's value has its parentheses

    /// <summary>The key that is <see cref="OfferedButton"/>.</summary>
    public const char OfferedKey = 'o';

    /// <summary>The offered tool pages' hint: <see cref="PickKeys"/> with the offered button's key (2026-10-05). Pinned.</summary>
    public const string OfferedToggleKeys = "Enter = choose · o = offered · Esc = back";

    /// <summary>
    /// The offered tool pages' one button (2026-10-05): <see cref="OfferedTitle"/> for the offered row's <paramref name="value"/>,
    /// lit while anything is offered and dim at <c>none of N</c>, as the police's is while its list is empty. Pinned.
    /// </summary>
    public static IReadOnlyList<MenuButton> OfferedButtons(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return [new(OfferedTitle(value), OfferedKey, !value.StartsWith("none", StringComparison.Ordinal))];
    }

    /// <summary>
    /// The "… offered" checklist a tool switch's page carries a button for (2026-10-05), and its editor — the row's own, unchanged.
    /// Null for every other switch.
    /// </summary>
    private (SettingsField Offered, Func<CancellationToken, Task<bool>> Edit)? OfferedFor(SettingsField toolSwitch) => toolSwitch switch
    {
        SettingsField.ComfyTools => (SettingsField.ComfyWorkflowsOffered, EditComfyOfferedAsync),
        SettingsField.SqlTools => (SettingsField.SqlConnectionsOffered, token => EditConnectionsAsync(ConnectionManagerFor(SettingsField.SqlConnectionsOffered)!, token)),
        SettingsField.OracleTools => (SettingsField.OracleConnectionsOffered, token => EditConnectionsAsync(ConnectionManagerFor(SettingsField.OracleConnectionsOffered)!, token)),
        SettingsField.MySqlTools => (SettingsField.MySqlConnectionsOffered, token => EditConnectionsAsync(ConnectionManagerFor(SettingsField.MySqlConnectionsOffered)!, token)),
        SettingsField.SqliteTools => (SettingsField.SqliteDatabasesOffered, token => EditConnectionsAsync(ConnectionManagerFor(SettingsField.SqliteDatabasesOffered)!, token)),
        SettingsField.DuckDbTools => (SettingsField.DuckDbDatabasesOffered, token => EditConnectionsAsync(ConnectionManagerFor(SettingsField.DuckDbDatabasesOffered)!, token)),
        SettingsField.PostgresTools => (SettingsField.PostgresConnectionsOffered, token => EditConnectionsAsync(ConnectionManagerFor(SettingsField.PostgresConnectionsOffered)!, token)),
        SettingsField.UncTools => (SettingsField.UncSharesOffered, token => EditConnectionsAsync(ConnectionManagerFor(SettingsField.UncSharesOffered)!, token)),
        SettingsField.EventLogTools => (SettingsField.EventLogComputersOffered, token => EditConnectionsAsync(ConnectionManagerFor(SettingsField.EventLogComputersOffered)!, token)),
        SettingsField.ServiceTools => (SettingsField.ServiceComputersOffered, token => EditConnectionsAsync(ConnectionManagerFor(SettingsField.ServiceComputersOffered)!, token)),
        SettingsField.TaskTools => (SettingsField.TaskComputersOffered, token => EditConnectionsAsync(ConnectionManagerFor(SettingsField.TaskComputersOffered)!, token)),
        SettingsField.DirectoryTools => (SettingsField.DirectoryDomainsOffered, token => EditConnectionsAsync(ConnectionManagerFor(SettingsField.DirectoryDomainsOffered)!, token)),
        _ => null,
    };

    /// <summary>
    /// One of the Web tools page's title-row buttons (2026-10-04, the user's ask: "actions at the top", as Memory's and
    /// <c>/cmdlist</c>'s): a <see cref="Web.BrowserMode.Names"/> word with a monochrome glyph before it, as every header button
    /// has since 2026-10-03 — ⇄ the client then the browser, ↓ the client alone, ◎ the browser. Pinned.
    /// </summary>
    public static string WebModeButtonTitle(string name) => name switch
    {
        "auto" => "⇄ auto",
        "http" => "↓ http",
        "browser" => "◎ browser",
        _ => name,
    };

    /// <summary>The key of the Web tools page's browser-mode button (later on 2026-10-13: one cycling button, A / H / B before).</summary>
    public const char WebModeKey = 'm';

    /// <summary>The key of the Web tools page's open-browser button (later on 2026-10-13).</summary>
    public const char OpenBrowserKey = 'o';

    /// <summary>The Web tools page's open-browser button (later on 2026-10-13, the user's place and name): an action, never lit. Pinned.</summary>
    public const string OpenBrowserButton = "↗ Open browser";

    /// <summary>The status line after the open-browser button. Pinned.</summary>
    public const string OpenedBrowserNotice = "Opened the Browser window";

    /// <summary>
    /// The Web tools page's buttons. Until later on 2026-10-13 one per <see cref="Web.BrowserMode.Names"/> (2026-10-04, the user's ask),
    /// a radio group; since then (the user's call, to make room) one button, key M, showing the mode in force with its glyph
    /// (<see cref="WebModeButtonTitle"/>) and always drawn lit, a press stepping to the next (<see cref="Web.BrowserMode.Next"/>); a
    /// hand-edited value that is none of them shows as <c>? word</c>. With <paramref name="openBrowser"/> (the screen has a Browser
    /// window) <see cref="OpenBrowserButton"/>, key O, follows. Pinned.
    /// </summary>
    public static IReadOnlyList<MenuButton> WebModeButtons(string mode, bool openBrowser = false)
    {
        string title = Web.BrowserMode.TryParse(mode, out var engine) ? WebModeButtonTitle(Web.BrowserMode.Name(engine)) : "? " + (mode ?? "").Trim();
        return [new MenuButton(title, WebModeKey, On: true), .. openBrowser ? new[] { new MenuButton(OpenBrowserButton, OpenBrowserKey) } : []];
    }

    /// <summary>The Web tools page's hint: <see cref="PickKeys"/> with the browser-mode button's key (2026-10-04; M since later on 2026-10-13). Pinned.</summary>
    public const string WebToggleKeys = "Enter = choose · m = browser mode · Esc = back";

    /// <summary><see cref="WebToggleKeys"/> with the open-browser button's key, where the screen has a Browser window (later on 2026-10-13). Pinned.</summary>
    public const string WebToggleOpenKeys = "Enter = choose · m = browser mode · o = open browser · Esc = back";

    /// <summary>The notice after a prefix is removed from the allowed list: <c>Shell › Allowed commands: git push removed</c>. Pinned.</summary>
    public static string PrefixRemovedNotice(string prefix) => FieldName(SettingsField.ShellCommandAllowed) + ": " + prefix + " removed";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.GitLibDiffMaxLines"/>. Pinned.</summary>
    public static readonly string GitLibDiffMaxLinesRangeError =
        "must be " + AppSettingsData.MinGitLibDiffMaxLines.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxGitLibDiffMaxLines.ToString(CultureInfo.InvariantCulture) + " lines";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.GitLibLogMaxCommits"/>. Pinned.</summary>
    public static readonly string GitLibLogMaxCommitsRangeError =
        "must be " + AppSettingsData.MinGitLibLogMaxCommits.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxGitLibLogMaxCommits.ToString(CultureInfo.InvariantCulture) + " commits";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.WebSearchMaxResults"/>. Pinned.</summary>
    public static readonly string WebSearchMaxResultsRangeError =
        "must be " + AppSettingsData.MinWebSearchMaxResults.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxWebSearchMaxResults.ToString(CultureInfo.InvariantCulture) + " results";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.AskMaxQuestions"/>. Pinned.</summary>
    public static readonly string AskMaxQuestionsRangeError =
        "must be " + AppSettingsData.MinAskMaxQuestions.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxAskMaxQuestions.ToString(CultureInfo.InvariantCulture) + " questions";

    /// <summary>The settings-menu wording for a bad <see cref="SettingsField.AskMaxChoices"/>. Pinned.</summary>
    public static readonly string AskMaxChoicesRangeError =
        "must be " + AppSettingsData.MinAskMaxChoices.ToString(CultureInfo.InvariantCulture) + " to " + AppSettingsData.MaxAskMaxChoices.ToString(CultureInfo.InvariantCulture) + " choices";

    /// <summary>One row of the browser-mode picker: the mode and its hint (padded to eight: <c>browser</c> is seven, since the words changed on 2026-10-13). Pinned.</summary>
    public static string BrowserModeLabel(string name) =>
        Markup.Escape(name.PadRight(8)) + Theme.DimMarkup(Web.BrowserMode.Describe(name));

    /// <summary>One row of the botcheck-window picker (2026-10-13): the mode and its hint (padded to ten: <c>automatic</c> is nine). Pinned.</summary>
    public static string BotcheckWindowLabel(string name) =>
        Markup.Escape(name.PadRight(10)) + Theme.DimMarkup(Web.BotcheckWindow.Describe(name));

    /// <summary>One row of the Web browser privacy picker (later on 2026-10-13): the mode and its hint, padded to fourteen (<c>clear-history</c> is thirteen). Pinned.</summary>
    public static string BrowserPrivacyLabel(string name) =>
        Markup.Escape(name.PadRight(14)) + Theme.DimMarkup(Viewer.BrowserPrivacy.Describe(name));

    /// <summary>One row of the Web browser open picker (later still on 2026-10-13): the choice and its hint, padded to sixteen (<c>default-browser</c> is fifteen).</summary>
    public static string WebOpenLinksInLabel(string name) =>
        Markup.Escape(name.PadRight(16)) + Theme.DimMarkup(Web.OpenLinksIn.Describe(name));

    /// <summary>One row of the Web UI sign-in mode picker (later on 2026-10-15): the choice and its hint, padded to fifteen (<c>url-with-token</c> is fourteen). Pinned.</summary>
    public static string WebSignInModeLabel(string name) =>
        Markup.Escape(name.PadRight(15)) + Theme.DimMarkup(Web.WebSignInMode.Describe(name));

    /// <summary>One row of the network-mode picker: the mode and its hint (padded to nine: <c>internet</c> is eight, since <c>local_area_network</c> became <c>lan</c> on 2026-10-13). Pinned.</summary>
    public static string NetworkModeLabel(string name) =>
        Markup.Escape(name.PadRight(9)) + Theme.DimMarkup(Web.NetworkMode.Describe(name));

    /// <summary>One row of the Web UI reach picker (2026-10-14): the word and its hint (padded to six: <c>local</c> is five). Pinned.</summary>
    public static string WebUiReachLabel(string name) =>
        Markup.Escape(name.PadRight(6)) + Theme.DimMarkup(NeonSidekick.WebUi.WebUiReach.Describe(name));

    /// <summary>One row of the queue-mode picker (2026-10-09): the mode and its hint (padded to ten: <c>automatic</c> is nine). Pinned.</summary>
    public static string QueueModeLabel(string name) =>
        Markup.Escape(name.PadRight(10)) + Theme.DimMarkup(QueueMode.Describe(name));

    /// <summary>One row of the queue-cancel-mode picker: the mode and its hint (padded to six: <c>drain</c> and <c>empty</c> are five). Pinned.</summary>
    public static string QueueCancelModeLabel(string name) =>
        Markup.Escape(name.PadRight(6)) + Theme.DimMarkup(QueueCancelMode.Describe(name));

    /// <summary>One row of the botchat-LLM-mode picker: the mode and its hint (padded to seven: <c>single</c> is six). Pinned.</summary>
    public static string BotChatLlmModeLabel(string name) =>
        Markup.Escape(name.PadRight(7)) + Theme.DimMarkup(App.BotChatLlmMode.Describe(name));

    /// <summary>One row of the Botchat multi-embedded picker (later on 2026-09-29): the mode padded to fourteen (<c>parent-server</c> is thirteen), then its hint, dim. Pinned.</summary>
    public static string BotChatMultiEmbeddedLabel(string name) =>
        Markup.Escape(name.PadRight(14)) + Theme.DimMarkup(App.BotChatMultiEmbedded.Describe(name));

    /// <summary>One row of the reasoning-estimate picker (2026-09-29): the mode and its hint (padded to ten: <c>tokenize</c> is eight). Pinned.</summary>
    public static string ReasoningEstimateLabel(string name) =>
        Markup.Escape(name.PadRight(10)) + Theme.DimMarkup(Llm.ReasoningEstimates.Describe(name));

    /// <summary>One row of the mid-turn-usage picker: the mode and its hint (padded to eleven: <c>last-known</c> is ten). Pinned.</summary>
    public static string MidTurnUsageLabel(string name) =>
        Markup.Escape(name.PadRight(11)) + Theme.DimMarkup(MidTurnUsageMode.Describe(name));

    /// <summary>One row of the STT-destination picker (2026-10-02): the mode and its hint (padded to seven: <c>draft</c> is five). Pinned.</summary>
    public static string SttDestinationLabel(string name) =>
        Markup.Escape(name.PadRight(7)) + Theme.DimMarkup(SttDestinationMode.Describe(name));

    /// <summary>One row of the botchat-image-mode picker: the mode and its hint (padded to eleven: <c>autonomous</c> is ten). Pinned.</summary>
    public static string BotChatImageModeLabel(string name) =>
        Markup.Escape(name.PadRight(11)) + Theme.DimMarkup(App.BotChatImageMode.Describe(name));

    /// <summary>One row of the botchat-img2img-mode picker: the mode and its hint (padded to thirteen: <c>chat-history</c> is twelve). Pinned.</summary>
    public static string BotChatImg2ImgModeLabel(string name) =>
        Markup.Escape(name.PadRight(13)) + Theme.DimMarkup(App.BotChatImg2ImgMode.Describe(name));

    /// <summary>One row of the memory-mode picker (2026-10-04): the mode and its hint (padded to twelve: <c>read-write</c> is ten). Pinned.</summary>
    public static string MemoryModeLabel(string name) =>
        Markup.Escape(name.PadRight(12)) + Theme.DimMarkup(App.MemoryMode.Describe(name));

    /// <summary>One row of the botchat-memory-mode picker (2026-10-04): the mode and its hint (padded to fifteen: <c>shared-parent</c> is thirteen). Pinned.</summary>
    public static string BotChatMemoryModeLabel(string name) =>
        Markup.Escape(name.PadRight(15)) + Theme.DimMarkup(App.BotChatMemoryMode.Describe(name));

    /// <summary>One row of the welcome-splash picker: the mode and its hint (padded to nine: <c>fullsize</c> and <c>disabled</c> are eight). Pinned.</summary>
    public static string WelcomeSplashModeLabel(string name) =>
        Markup.Escape(name.PadRight(6)) + Theme.DimMarkup(UI.SplashMode.Describe(name));

    /// <summary>One row of the Hints bar picker (2026-10-14): the word and its note (padded to eight: <c>always</c> is six).</summary>
    public static string HintsBarLabel(string name) =>
        Markup.Escape(name.PadRight(8)) + Theme.DimMarkup(UI.HintsBarMode.Describe(name));

    /// <summary>One row of the menus-max-height picker: the height and its hint (padded to fifteen: <c>three-quarters</c> is fourteen). Pinned.</summary>
    public static string MenuMaxHeightLabel(string name) =>
        Markup.Escape(name.PadRight(15)) + Theme.DimMarkup(UI.MenuHeight.Describe(name));

    /// <summary>One row of the search-method picker: the method and its hint (padded to eleven, as when <c>duckduckgo</c>, ten, was one). Pinned.</summary>
    public static string SearchMethodLabel(string name) =>
        Markup.Escape(name.PadRight(11)) + Theme.DimMarkup(Web.SearchMethod.Describe(name));

    /// <summary>One row of the reasoning picker: the level and its hint. Pinned.</summary>
    public static string ReasoningLabel(string level) =>
        Markup.Escape(level.PadRight(8)) + Theme.DimMarkup(Llm.ReasoningLevel.Describe(level));

    /// <summary>One row of the compact-type picker: the type and its hint. Pinned.</summary>
    public static string CompactTypeLabel(string name) =>
        Markup.Escape(name.PadRight(8)) + Theme.DimMarkup(Llm.CompactType.Describe(name));

    /// <summary>One row of the tool-compact-type picker: the type and its hint. Pinned.</summary>
    public static string ToolCompactTypeLabel(string name) =>
        Markup.Escape(name.PadRight(8)) + Theme.DimMarkup(Llm.ToolCompactType.Describe(name));

    /// <summary>One row of the skill-compact-mode picker: the mode and its hint, padded to twelve (<c>unprotected</c> is eleven). Pinned.</summary>
    public static string SkillCompactModeLabel(string name) =>
        Markup.Escape(name.PadRight(12)) + Theme.DimMarkup(Skills.SkillCompactMode.Describe(name));

    /// <summary>One row of the session-naming-mode picker: the word and its hint, padded to fifteen (<c>model-written</c> is thirteen). Pinned.</summary>
    public static string SessionNamingModeLabel(string name) =>
        Markup.Escape(name.PadRight(15)) + Theme.DimMarkup(Sessions.SessionNamingMode.Describe(name));

    /// <summary>One row of the private-pictures picker (2026-11-25): the word and its hint, padded to eight. Pinned.</summary>
    public static string PrivatePicturesLabel(string name) =>
        Markup.Escape(name.PadRight(8)) + Theme.DimMarkup(Sessions.PrivatePictures.Describe(name));

    /// <summary>One row of the private-deletes picker (2026-12-03): the word and its hint, padded to eight. Pinned.</summary>
    public static string PrivateDeletesLabel(string name) =>
        Markup.Escape(name.PadRight(8)) + Theme.DimMarkup(Sessions.PrivateDeletes.Describe(name));

    /// <summary>One row of the session-show-name picker: the word and its hint, padded to fifteen like the naming mode's. Pinned.</summary>
    public static string SessionShowNameLabel(string name) =>
        Markup.Escape(name.PadRight(15)) + Theme.DimMarkup(Sessions.SessionShowName.Describe(name));

    /// <summary>
    /// A <c>Sessions › Tab title</c> picker row (2026-12-07): the word, then its dim note. Padded to 17, two past <c>profile-session</c>, the longest
    /// word, so every note starts in one column.
    /// </summary>
    public static string SessionTabTitleLabel(string name) =>
        Markup.Escape(name.PadRight(17)) + Theme.DimMarkup(Sessions.SessionTabTitle.Describe(name));

    /// <summary>One row of the reflection-reasoning picker: the word and its hint, padded to eight like <see cref="ReasoningLabel"/> (sixteen while the word was <c>profile-default</c>, until later on 2026-09-19). Pinned.</summary>
    public static string ReflectionReasoningLabel(string name) =>
        Markup.Escape(name.PadRight(8)) + Theme.DimMarkup(Skills.ReflectionReasoning.Describe(name));

    /// <summary>One row of the cooldown-mode picker: the word padded to the longest, the meaning dim. Pinned.</summary>
    public static string ReflectionCooldownModeLabel(string name) =>
        Markup.Escape(name.PadRight(20)) + Theme.DimMarkup(Skills.ReflectionCooldownMode.Describe(name));

    /// <summary>One row of the @-mention-folder-mode picker: the mode and its hint, padded to seven (<c>remain</c> is six, since 2026-10-13). Pinned.</summary>
    public static string MentionFolderModeLabel(string name) =>
        Markup.Escape(name.PadRight(7)) + Theme.DimMarkup(Files.MentionFolderMode.Describe(name));

    /// <summary>One row of the file-browser-mode picker: the mode and its hint, padded to twelve (<c>show-hidden</c> is eleven). Pinned.</summary>
    public static string FileBrowserModeLabel(string name) =>
        Markup.Escape(name.PadRight(12)) + Theme.DimMarkup(Files.FileBrowserMode.Describe(name));

    /// <summary>One row of the TTS-source picker: the source and its hint, padded to eleven (<c>in-process</c> is ten). Pinned.</summary>
    public static string TtsSourceLabel(string name) =>
        Markup.Escape(name.PadRight(11)) + Theme.DimMarkup(Speech.TtsSource.Describe(name));

    /// <summary>One row of the <c>Interface › Show thumbnails</c> picker: <c>off</c> or the size, and its box (padded to nine: <c>fullsize</c> is eight). Pinned.</summary>
    public static string TranscriptThumbnailsLabel(string name) =>
        Markup.Escape(name.PadRight(9)) + Theme.DimMarkup(ThumbnailSize.Describe(name));

    /// <summary>One row of the theme picker: the name and its note (padded to ten: the longest names are nine). Pinned.</summary>
    public static string ThemeLabel(string name) => ThemeLabel(name, ThemeLibrary.All);

    /// <summary>As <see cref="ThemeLabel(string)"/> among <paramref name="themes"/> (2026-10-01): padded to ten, or past the longest name when a user theme's is longer.</summary>
    public static string ThemeLabel(string name, IReadOnlyList<ThemePalette> themes)
    {
        ArgumentNullException.ThrowIfNull(themes);
        int width = Math.Max(10, themes.Max(t => t.Name.Length) + 1);
        return Markup.Escape(name.PadRight(width)) + Theme.DimMarkup(ThemeName.Describe(name, themes));
    }

    /// <summary>One row of the push-to-talk picker: the key's name, the default marked. Pinned.</summary>
    public static string PushToTalkLabel(ConsoleKey key) =>
        Markup.Escape(key.ToString()) + (key == ConsoleKey.F4 ? Theme.DimMarkup("  the default") : "");

    /// <summary>One row of the whisper-model picker: the file name (padded to nineteen: <c>ggml-small.en.bin</c> is seventeen), what it trades, and its download size. Pinned.</summary>
    public static string WhisperModelLabel(string name, long bytes)
    {
        ArgumentNullException.ThrowIfNull(name);
        string hint = name switch
        {
            "ggml-tiny.en.bin" => "fastest",
            "ggml-small.en.bin" => "most accurate",
            _ => "the default",
        };
        return Markup.Escape(name.PadRight(19)) + Theme.DimMarkup($"{hint}, {ModelStore.SizeLabel(bytes)}");
    }

    /// <summary>One row of the vosk-model picker: the name (padded to thirty: the lgraph name is twenty-eight), what it is for, and its download size. Pinned.</summary>
    public static string VoskModelLabel(string name, long bytes)
    {
        ArgumentNullException.ThrowIfNull(name);
        string hint = name switch
        {
            "vosk-model-en-us-0.22-lgraph" => "most accurate",
            "vosk-model-small-en-in-0.4" => "Indian English",
            _ => "the default",
        };
        return Markup.Escape(name.PadRight(30)) + Theme.DimMarkup($"{hint}, {ModelStore.SizeLabel(bytes)}");
    }

    /// <summary>The raw text a field edits (unmasked, unformatted).</summary>
    public static string EditableValue(SettingsField field, AppSettingsData data) => field switch
    {
        SettingsField.LlmUrl => data.LlmUrl,
        SettingsField.LlmModel => data.LlmModel,
        SettingsField.LlmRequestTimeoutSeconds => Seconds(data.LlmRequestTimeoutSeconds),
        SettingsField.LlmTurnTimeoutSeconds => Seconds(data.LlmTurnTimeoutSeconds),
        SettingsField.LlmContextLength => data.LlmContextLength.ToString(CultureInfo.InvariantCulture),
        SettingsField.TtsHttpUrl => data.TtsHttpUrl,
        SettingsField.TtsVoice => data.TtsVoice,
        SettingsField.SttWakePhrase => data.SttWakePhrase,
        SettingsField.SttPushToTalkKey => data.SttPushToTalkKey,
        SettingsField.TtsSpeed => Speed(data.TtsSpeed),
        SettingsField.SttWhisperModel => data.SttWhisperModel,
        SettingsField.SttVoskModel => data.SttVoskModel,
        SettingsField.TtsVoice2 => data.TtsVoice2,
        SettingsField.TtsVoiceMix => data.TtsVoiceMix.ToString(CultureInfo.InvariantCulture),
        SettingsField.SttInterruptEchoGuard => data.SttInterruptEchoGuard.ToString(CultureInfo.InvariantCulture),
        SettingsField.SttInterruptConfirmMs => data.SttInterruptConfirmMs.ToString(CultureInfo.InvariantCulture),
        SettingsField.LlmCompactKeepRecent => data.LlmCompactKeepRecent.ToString(CultureInfo.InvariantCulture),
        SettingsField.LlmPictureKeep => data.LlmPictureKeep.ToString(CultureInfo.InvariantCulture),
        SettingsField.LlmPictureMegabytes => data.LlmPictureMegabytes.ToString(CultureInfo.InvariantCulture),
        SettingsField.ReflectionWindow => data.ReflectionWindow.ToString(CultureInfo.InvariantCulture),
        SettingsField.ReflectionMinToolCalls => data.ReflectionMinToolCalls.ToString(CultureInfo.InvariantCulture),
        SettingsField.ReflectionMaxRequests => data.ReflectionMaxRequests.ToString(CultureInfo.InvariantCulture),
        SettingsField.ReflectionCooldownMinutes => data.ReflectionCooldownMinutes.ToString(CultureInfo.InvariantCulture),
        SettingsField.EmbeddedIdleUnloadMinutes => data.EmbeddedIdleUnloadMinutes.ToString(CultureInfo.InvariantCulture),
        SettingsField.LlmAutoCompactPercent => AutoCompactShare.Resolve(data.LlmAutoCompactPercent) is > 0 and var share ? share.ToString(CultureInfo.InvariantCulture) : CompactAtOffLabel,
        SettingsField.LlmMaxTurns => data.LlmMaxTurns > 0 ? data.LlmMaxTurns.ToString(CultureInfo.InvariantCulture) : LlmMaxTurnsAutoLabel,
        SettingsField.LlmMaxToolIterations => data.LlmMaxToolIterations.ToString(CultureInfo.InvariantCulture),
        SettingsField.PlanGapPasses => data.PlanGapPasses.ToString(CultureInfo.InvariantCulture),
        SettingsField.PlanGapCleanPasses => data.PlanGapCleanPasses.ToString(CultureInfo.InvariantCulture),
        SettingsField.PlanSizeLimit => data.PlanSizeLimit.ToString(CultureInfo.InvariantCulture),
        SettingsField.RalphLoopCheckpoint => data.RalphLoopCheckpoint.ToString(CultureInfo.InvariantCulture),
        SettingsField.RalphLoopPasses => data.RalphLoopPasses.ToString(CultureInfo.InvariantCulture),
        SettingsField.RalphLoopPassesPerStep => data.RalphLoopPassesPerStep.ToString(CultureInfo.InvariantCulture),
        SettingsField.RalphLoopCheckTimeoutSeconds => data.RalphLoopCheckTimeoutSeconds.ToString(CultureInfo.InvariantCulture),
        SettingsField.RalphLoopTokenBudget => data.RalphLoopTokenBudget.ToString(CultureInfo.InvariantCulture),
        SettingsField.CodeAuditPasses => data.CodeAuditPasses.ToString(CultureInfo.InvariantCulture),
        SettingsField.CodeAuditCleanPasses => data.CodeAuditCleanPasses.ToString(CultureInfo.InvariantCulture),
        SettingsField.CodeAuditPassToolCalls => data.CodeAuditPassToolCalls.ToString(CultureInfo.InvariantCulture),
        SettingsField.WebUiPort => data.WebUiPort.ToString(CultureInfo.InvariantCulture),
        SettingsField.WebUiHttpsAddress => data.WebUiHttpsAddress,
        SettingsField.FileTreeMaxLength => data.FileTreeMaxLength.ToString(CultureInfo.InvariantCulture),
        SettingsField.WorkingDirectory => data.WorkingDirectory,
        SettingsField.WebBrowserPath => data.WebBrowserPath,
        SettingsField.WebSearxngUrl => data.WebSearxngUrl,
        SettingsField.WebBrowserHomePage => data.WebBrowserHomePage,
        SettingsField.ComfyUrl => data.ComfyUrl,
        SettingsField.ClaudeCodeExecutable => data.ClaudeCodeExecutable,
        SettingsField.ClaudeCodeModel => data.ClaudeCodeModel,
        SettingsField.AdvisorCallsPerTurn => data.AdvisorCallsPerTurn.ToString(CultureInfo.InvariantCulture),
        SettingsField.AdvisorMaxToolIterations => data.AdvisorMaxToolIterations.ToString(CultureInfo.InvariantCulture),
        SettingsField.AdvisorThreadPairs => data.AdvisorThreadPairs.ToString(CultureInfo.InvariantCulture),
        SettingsField.AnthropicApiMaxTokens => data.AnthropicApiMaxTokens.ToString(CultureInfo.InvariantCulture),
        SettingsField.OpenAIApiMaxTokens => data.OpenAIApiMaxTokens.ToString(CultureInfo.InvariantCulture),
        SettingsField.OpenAIApiOrganization => data.OpenAIApiOrganization,
        SettingsField.OpenAIApiProject => data.OpenAIApiProject,
        SettingsField.EmbeddedContextSize => data.EmbeddedContextSize.ToString(CultureInfo.InvariantCulture),
        SettingsField.EmbeddedGpuLayers => data.EmbeddedGpuLayers,
        SettingsField.EmbeddedVramBudget => NeonSidekick.EmbeddedLlm.EmbeddedVramBudget.Word(data.EmbeddedVramBudget),

        // The key is never put back on the line: typing replaces it, empty clears it.
        SettingsField.AnthropicApiKey => "",
        SettingsField.OpenAIApiKey => "",
        SettingsField.GeminiApiKey => "",
        SettingsField.OpenRouterApiKey => "",
        SettingsField.HomeAssistantToken => "",
        SettingsField.YouTubeApiKey => "",
        SettingsField.WebMetasearchBraveApiKey => "",
        SettingsField.HuggingFaceApiKey => "",
        SettingsField.YouTubeRegion => data.YouTubeRegion,
        SettingsField.YouTubeLanguage => data.YouTubeLanguage,
        SettingsField.HomeAssistantUrl => data.HomeAssistantUrl,
        SettingsField.HomeAssistantAssistAgent => data.HomeAssistantAssistAgent,
        SettingsField.DockerEnginePipe => data.DockerEnginePipe,
        SettingsField.DockerServerStopTimeoutSeconds => data.DockerServerStopTimeoutSeconds.ToString(CultureInfo.InvariantCulture),
        SettingsField.DockerServerPostStopDelaySeconds => data.DockerServerPostStopDelaySeconds.ToString(CultureInfo.InvariantCulture),
        SettingsField.DockerServerReadyTimeoutSeconds => data.DockerServerReadyTimeoutSeconds.ToString(CultureInfo.InvariantCulture),
        SettingsField.HomeAssistantTimeoutSeconds => data.HomeAssistantTimeoutSeconds.ToString(CultureInfo.InvariantCulture),
        SettingsField.PrintFontSize => data.PrintFontSize.ToString(CultureInfo.InvariantCulture),
        SettingsField.ComfyTimeoutSeconds => data.ComfyTimeoutSeconds.ToString(CultureInfo.InvariantCulture),
        SettingsField.ComfyMaxPicturesPerCall => data.ComfyMaxPicturesPerCall.ToString(CultureInfo.InvariantCulture),
        SettingsField.DraftEditor => data.DraftEditor,
        SettingsField.CodeEditor => data.CodeEditor,
        SettingsField.ImageEditor => data.ImageEditor,
        SettingsField.Theme => data.Theme,
        SettingsField.FileViewImageMaxPerCall => data.FileViewImageMaxPerCall.ToString(CultureInfo.InvariantCulture),
        SettingsField.FileSearchMaxResults => data.FileSearchMaxResults.ToString(CultureInfo.InvariantCulture),
        SettingsField.ImageEditQuality => data.ImageEditQuality.ToString(CultureInfo.InvariantCulture),
        SettingsField.ImageEditOutputFolder => data.ImageEditOutputFolder,
        SettingsField.McpConnectTimeoutSeconds => data.McpConnectTimeoutSeconds.ToString(CultureInfo.InvariantCulture),
        SettingsField.WebSearchMaxResults => data.WebSearchMaxResults.ToString(CultureInfo.InvariantCulture),
        SettingsField.YouTubeSearchMaxResults => data.YouTubeSearchMaxResults.ToString(CultureInfo.InvariantCulture),
        SettingsField.EventLogMaxEvents => data.EventLogMaxEvents.ToString(CultureInfo.InvariantCulture),
        SettingsField.EventLogScanLimit => data.EventLogScanLimit.ToString(CultureInfo.InvariantCulture),
        SettingsField.NetworkMaxHostsPerTurn => data.NetworkMaxHostsPerTurn.ToString(CultureInfo.InvariantCulture),
        SettingsField.NetworkMaxPortsPerTurn => data.NetworkMaxPortsPerTurn.ToString(CultureInfo.InvariantCulture),
        SettingsField.WebDownloadMaxMegabytes => data.WebDownloadMaxMegabytes.ToString(CultureInfo.InvariantCulture),
        SettingsField.FileCheckpointKeepDays => data.FileCheckpointKeepDays.ToString(CultureInfo.InvariantCulture),
        SettingsField.FileCheckpointMaxMegabytes => data.FileCheckpointMaxMegabytes.ToString(CultureInfo.InvariantCulture),
        SettingsField.FileCheckpointLargestFileMegabytes => data.FileCheckpointLargestFileMegabytes.ToString(CultureInfo.InvariantCulture),
        SettingsField.ToolCollapseCount => data.ToolCollapseCount.ToString(CultureInfo.InvariantCulture),
        SettingsField.CodeCollapseCount => data.CodeCollapseCount.ToString(CultureInfo.InvariantCulture),
        SettingsField.DiffMaxLines => data.DiffMaxLines.ToString(CultureInfo.InvariantCulture),
        SettingsField.DiffCollapseCount => data.DiffCollapseCount.ToString(CultureInfo.InvariantCulture),
        SettingsField.GitLibDiffMaxLines => data.GitLibDiffMaxLines.ToString(CultureInfo.InvariantCulture),
        SettingsField.ShellTimeoutSeconds => data.ShellTimeoutSeconds.ToString(CultureInfo.InvariantCulture),
        SettingsField.ShellForegroundCapSeconds => data.ShellForegroundCapSeconds.ToString(CultureInfo.InvariantCulture),
        SettingsField.ShellOutputMaxChars => data.ShellOutputMaxChars.ToString(CultureInfo.InvariantCulture),
        SettingsField.ShellCodeTimeoutSeconds => data.ShellCodeTimeoutSeconds.ToString(CultureInfo.InvariantCulture),
        SettingsField.GitLibLogMaxCommits => data.GitLibLogMaxCommits.ToString(CultureInfo.InvariantCulture),
        SettingsField.SqlQueryMaxRows => data.SqlQueryMaxRows.ToString(CultureInfo.InvariantCulture),
        SettingsField.SqlQueryTimeoutSeconds => data.SqlQueryTimeoutSeconds.ToString(CultureInfo.InvariantCulture),
        SettingsField.QueryResultMaxChars => data.QueryResultMaxChars.ToString(CultureInfo.InvariantCulture),
        SettingsField.OracleQueryMaxRows => data.OracleQueryMaxRows.ToString(CultureInfo.InvariantCulture),
        SettingsField.OracleQueryTimeoutSeconds => data.OracleQueryTimeoutSeconds.ToString(CultureInfo.InvariantCulture),
        SettingsField.MySqlQueryMaxRows => data.MySqlQueryMaxRows.ToString(CultureInfo.InvariantCulture),
        SettingsField.MySqlQueryTimeoutSeconds => data.MySqlQueryTimeoutSeconds.ToString(CultureInfo.InvariantCulture),
        SettingsField.SqliteQueryMaxRows => data.SqliteQueryMaxRows.ToString(CultureInfo.InvariantCulture),
        SettingsField.SqliteQueryTimeoutSeconds => data.SqliteQueryTimeoutSeconds.ToString(CultureInfo.InvariantCulture),
        SettingsField.DuckDbQueryMaxRows => data.DuckDbQueryMaxRows.ToString(CultureInfo.InvariantCulture),
        SettingsField.DuckDbQueryTimeoutSeconds => data.DuckDbQueryTimeoutSeconds.ToString(CultureInfo.InvariantCulture),
        SettingsField.PostgresQueryMaxRows => data.PostgresQueryMaxRows.ToString(CultureInfo.InvariantCulture),
        SettingsField.PostgresQueryTimeoutSeconds => data.PostgresQueryTimeoutSeconds.ToString(CultureInfo.InvariantCulture),
        SettingsField.GitLibEmail => data.GitLibEmail,
        SettingsField.GitLibName => data.GitLibName,
        SettingsField.ObsidianVault => data.ObsidianVault,
        SettingsField.AskMaxQuestions => data.AskMaxQuestions.ToString(CultureInfo.InvariantCulture),
        SettingsField.CameraWatchSeconds => data.CameraWatchSeconds.ToString(CultureInfo.InvariantCulture),
        SettingsField.CameraWatchThreshold => data.CameraWatchThreshold.ToString(CultureInfo.InvariantCulture),
        SettingsField.CameraWatchMinGapSeconds => data.CameraWatchMinGapSeconds.ToString(CultureInfo.InvariantCulture),
        SettingsField.AskMaxChoices => data.AskMaxChoices.ToString(CultureInfo.InvariantCulture),
        SettingsField.PastePreviewLines => data.PastePreviewLines.ToString(CultureInfo.InvariantCulture),
        SettingsField.SessionRetentionDays => data.SessionRetentionDays.ToString(CultureInfo.InvariantCulture),
        SettingsField.SessionSearchMaxResults => data.SessionSearchMaxResults.ToString(CultureInfo.InvariantCulture),
        SettingsField.BotChatNonTtsDelaySeconds => data.BotChatNonTtsDelaySeconds.ToString(CultureInfo.InvariantCulture),
        SettingsField.BotChatMaxTurns => data.BotChatMaxTurns.ToString(CultureInfo.InvariantCulture),
        _ => "",
    };

    /// <summary>The unit a number row is typed in, for the plain console's prompt (2026-12-20: the rows' names carried it until then); null for none. Pure.</summary>
    public static string? UnitOf(SettingsField field) => field switch
    {
        SettingsField.TtsVoiceMix or SettingsField.SttInterruptEchoGuard or SettingsField.CameraWatchThreshold or SettingsField.LlmAutoCompactPercent or SettingsField.EmbeddedVramBudget => "%",
        SettingsField.SttInterruptConfirmMs => "ms",
        SettingsField.LlmPictureMegabytes or SettingsField.WebDownloadMaxMegabytes or SettingsField.FileCheckpointMaxMegabytes or SettingsField.FileCheckpointLargestFileMegabytes => "MB",
        SettingsField.FileCheckpointKeepDays or SettingsField.SessionRetentionDays => "days",
        SettingsField.EmbeddedIdleUnloadMinutes or SettingsField.ReflectionCooldownMinutes => "minutes",
        SettingsField.PrintFontSize => "pt",
        SettingsField.LlmRequestTimeoutSeconds or SettingsField.LlmTurnTimeoutSeconds or SettingsField.CameraWatchSeconds or SettingsField.CameraWatchMinGapSeconds
            or SettingsField.McpConnectTimeoutSeconds or SettingsField.ShellTimeoutSeconds or SettingsField.ShellForegroundCapSeconds or SettingsField.ShellCodeTimeoutSeconds
            or SettingsField.HomeAssistantTimeoutSeconds or SettingsField.ComfyTimeoutSeconds or SettingsField.BotChatNonTtsDelaySeconds or SettingsField.RalphLoopCheckTimeoutSeconds
            or SettingsField.SqlQueryTimeoutSeconds or SettingsField.OracleQueryTimeoutSeconds or SettingsField.MySqlQueryTimeoutSeconds or SettingsField.SqliteQueryTimeoutSeconds
            or SettingsField.DuckDbQueryTimeoutSeconds or SettingsField.PostgresQueryTimeoutSeconds or SettingsField.DockerServerStopTimeoutSeconds
            or SettingsField.DockerServerPostStopDelaySeconds or SettingsField.DockerServerReadyTimeoutSeconds => "seconds",
        _ => null,
    };

    /// <summary>One menu row as markup: padded name, the value, and the override note when there is one.</summary>
    public static string FieldLabel(SettingsField field, AppSettingsData data, string profileDirectory, string? overriddenBy) =>
        FieldLabel(field, data, profileDirectory, overriddenBy, LabelWidth);

    /// <summary>A row padded to <paramref name="width"/> (a tab's column on the pane).</summary>
    public static string FieldLabel(SettingsField field, AppSettingsData data, string profileDirectory, string? overriddenBy, int width, string? locatedBrowser = null, string? name = null, bool changed = false)
    {
        // A value that is not the default reads in the secondary accent (2026-10-04, the UI review; the footer says so in words). Shell policy's and
        // Shell police's value wear the toolbar's glyph ahead of it (2026-12-02, ValueGlyph).
        string value = FieldValue(field, data, profileDirectory, locatedBrowser);
        // What Enter does, or the default folder's path, is no value of the user's (2026-12-20): dim, as the path beside Profile is.
        bool aside = field is SettingsField.HomeAssistantTest or SettingsField.ComfyTest or SettingsField.ShoppingList or SettingsField.ShoppingStores
            || (field == SettingsField.WorkingDirectory && string.IsNullOrWhiteSpace(data.WorkingDirectory));
        string row = Markup.Escape((name ?? FieldName(field)).PadRight(width) + Glyphed(ValueGlyph(field, value)))
            + (aside && !changed ? Theme.DimMarkup(value) : Theme.ColorMarkup(changed ? Theme.Secondary : Theme.Ink, value));
        return overriddenBy is null ? row : row + Theme.DimMarkup($"  (overridden by {overriddenBy})");
    }

    public static string Mask(string secret) =>
        string.IsNullOrEmpty(secret) ? "(none)" : secret.Length <= 4 ? new string('•', secret.Length) : secret[..2] + new string('•', secret.Length - 2);

    public static string OverrideNotice(string overriddenBy) => $"{overriddenBy} still overrides this launch.";

    /// <summary>
    /// The status line after a row is saved: <c>Server: http://…</c>. A row of the Model tab, or one named <c>LLM …</c>, wears
    /// the LLM's glyph ahead of it (2026-09-22, the user's ask: <c>/server</c>'s URL, model and
    /// reasoning lines beside the <c>🖥️ LLM:</c> connected line; the Model tab's rows since 2026-12-12, when they lost their "LLM ", and the Endpoints
    /// and Common tabs' since 2026-12-18, the same); every other row goes bare. Pinned.
    /// </summary>
    public static string SavedNotice(SettingsField field, AppSettingsData data, string profileDirectory, string? locatedBrowser = null)
    {
        if (field == SettingsField.ShellPoliceJurisdiction)
        {
            return ToolsMenu.JurisdictionLine(data);   // names what's off (2026-12-04): the count alone wouldn't say which check changed
        }

        string name = FieldName(field);
        bool llm = name.StartsWith("LLM ", StringComparison.Ordinal) || TabFields[(int)SettingsTab.Llm].Contains(field)
            || TabFields[(int)SettingsTab.SelfHosted].Contains(field) || TabFields[(int)SettingsTab.LocalCommon].Contains(field);
        string glyph = llm ? NoticeGlyphs.Llm : "";
        return $"{glyph}{name}: {FieldValue(field, data, profileDirectory, locatedBrowser)}";
    }

    // ── Screens ─────────────────────────────────────────────────────────────

    /// <summary>The settings menu. Returns which sessions the changed fields belong to.</summary>
    public Task<SettingsChanges> ShowAsync(CancellationToken cancellationToken) => ShowAsync(cancellationToken, midTurn: false);

    /// <summary>
    /// <see cref="ShowAsync(CancellationToken)"/> for a pane opened while a reply runs
    /// (<paramref name="midTurn"/>): the rows whose change would reconnect a session (LLM, TTS,
    /// STT), switch the profile, move the working directory or reshape the history (<c>Model › Offer tools</c>)
    /// are refused with <see cref="NotWhileReplyRunsNotice"/> on the status line (<see cref="RefusedMidTurn"/>),
    /// so the result never carries a flag the screen would act on mid-turn; the other rows edit as ever.
    /// <paramref name="open"/> (2026-09-30) starts on that row's tab with the cursor on it and runs its edit at once, as Enter
    /// would: the app's start opens the embedded catalog so. ESC from the edit leaves the pane on the settings list at that row, unless
    /// <paramref name="only"/> (2026-11-23, <c>/advisor list</c>, the user's pick): the opened row alone, so when its edit ends the menu closes.
    /// </summary>
    public Task<SettingsChanges> ShowAsync(CancellationToken cancellationToken, bool midTurn, SettingsField? open = null, string? words = null, bool only = false) =>
        ShowAsync(cancellationToken, ReplyRun.Of(midTurn), open, words, only);

    /// <summary>
    /// <see cref="ShowAsync(CancellationToken, bool, SettingsField?, string?)"/> under a reply asked live (2026-10-12, <see cref="ReplyRun"/>): the
    /// rows refused while it runs open when it ends, the pane saying so (<see cref="ReplyEndedNotice"/>), and the changes come back for the
    /// screen to carry out as at the idle line.
    /// </summary>
    /// <param name="at">
    /// The row to open on with no edit run (2026-12-01, the toolbar landing: 🦉 and <c>/tools advisors</c> land on <c>/settings</c> › Agents › Advisors,
    /// which <c>/tools</c> has no row for); a row the pane doesn't hold opens as with none.
    /// </param>
    public async Task<SettingsChanges> ShowAsync(CancellationToken cancellationToken, ReplyRun reply, SettingsField? open = null, string? words = null, bool only = false, SettingsField? at = null)
    {
        if (!CanShowMenus())
        {
            Flow.Error(MenusNeedTerminalError);
            return SettingsChanges.None;
        }

        var changes = SettingsChanges.None;
        // The theme is put in force as its row is saved (the pane re-colours); what the screen
        // hears is the net change, so a pick and a pick back is no restart (2026-09-23).
        var themeBefore = Theme.Current;
        int tab = 0;   // a SettingsTab: SettingsTabs places it on the strip (2026-10-10)
        int cursor = 0;
        _reply = reply;
        _openOnly = false;
        _profileSwitched = false;   // an advisor's Switch to profile never carries over from another visit (2026-11-22)
        _profileCreatedNotices.Clear();   // nor the picker's created notices (2026-11-24)
        _stripSubs = new int[StripTabs.Count];   // every visit finds each group on its first tab
        _serverAtVisit = ServerInUse();   // Model ID's picker asks a server saved this visit itself (2026-12-13, review #9)
        _claudeFound = null;   // a fresh visit looks for claude again (2026-12-05): one installed meanwhile shows
        try
        {
            if (!string.IsNullOrWhiteSpace(words))
            {
                // /settings <words> (2026-10-04): the search, or the changed settings; ESC there closes the menu.
                changes = string.Equals(words.Trim(), ChangedWord, StringComparison.OrdinalIgnoreCase)
                    ? await ChangedAsync(cancellationToken).ConfigureAwait(false)
                    : await SearchAsync(words.Trim(), cancellationToken).ConfigureAwait(false);
                return ReferenceEquals(Theme.Current, themeBefore) ? changes : changes | SettingsChanges.Theme;
            }

            if (at is { } landing && _pane.Enabled && Locate(landing, _settings.Current) is var (_, landedPage, landedRow, _, _))
            {
                tab = TabOf(landedPage);
                cursor = landedRow;
            }

            while (true)
            {
                var saved = _settings.Current;
                var located = open is { } first ? Locate(first, saved) : null;
                var picked = located ?? await PickSettingAsync(saved, tab, cursor, cancellationToken).ConfigureAwait(false);
                saved = _settings.Current;   // the pick may have been through the /webui pane, which saves its own (2026-12-18)
                // The opened row alone (2026-11-23, /advisor list): taken before open is spent, so its edit's end closes the menu. Only when the row
                // was found (review #99): a pick from the tab it fell back to is an ordinary visit.
                _openOnly = only && located is not null;
                open = null;
                if (picked is not var (field, page, row, flip, search))
                {
                    return ReferenceEquals(Theme.Current, themeBefore) ? changes : changes | SettingsChanges.Theme;
                }

                if (search is not null)
                {
                    // A letter typed on a tab (2026-10-04): the search, then the tab again — unless the profile changed under it.
                    tab = TabOf(page);
                    cursor = row;
                    changes |= await SearchAsync(search, cancellationToken).ConfigureAwait(false);
                    if (changes.HasFlag(SettingsChanges.Profile))
                    {
                        return ReferenceEquals(Theme.Current, themeBefore) ? changes : changes | SettingsChanges.Theme;
                    }

                    continue;
                }

                tab = TabOf(page);
                cursor = row;
                if (_reply.Running && RefusedMidTurn(field))
                {
                    Sink.Notice(NotWhileReplyRunsNotice);
                    continue;
                }

                if (field == SettingsField.Profile)
                {
                    if (await PickProfileAsync(Crumb(QualifiedName(SettingsField.Profile)), SwitchKeys, close: false, cancellationToken).ConfigureAwait(false))
                    {
                        changes |= SettingsChanges.Profile;
                    }

                    continue;
                }

                if (flip && !IsToggle(field))
                {
                    continue;   // Space on a row that is no switch: nothing (2026-10-04); Enter opens its page
                }

                if (ShownOnly(field))
                {
                    continue;   // a shown-only row (2026-12-04): Enter does nothing either
                }

                // A group's row picks under its crumb (2026-10-10, /tools' groups' shape): Settings › Client › Model › Reasoning. The pane's
                // tabbed page only: the flat list has no tabs, and its tab 0 is the Client group since later that day.
                string root = Root;
                Root = page.Tabs is not null && GroupCrumb((SettingsTab)tab) is var crumb && crumb != Title ? crumb : root;
                bool edited;
                try
                {
                    edited = flip
                        ? await FlipAsync(field, cancellationToken).ConfigureAwait(false)
                        : await EditAsync(field, saved, page, row, cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    Root = root;
                }

                if (TakeProfileSwitched())
                {
                    // An advisor's Switch to profile (2026-11-22, the user's ask): the pane closes and the screen does the rest, as
                    // after /profile <name> — unlike the Profile row, which stays on the list.
                    changes |= SettingsChanges.Profile;
                    return ReferenceEquals(Theme.Current, themeBefore) ? changes : changes | SettingsChanges.Theme;
                }

                if (_embeddedLlmCleared)
                {
                    // The model in use removed from the catalog (2026-09-29): its URL and model cleared, so the LLM reconnects — to none.
                    _embeddedLlmCleared = false;
                    changes |= SettingsChanges.Llm;
                }

                if (field == SettingsField.EmbeddedModels && TakeEmbeddedChangedOnServer())
                {
                    // A setting saved from the catalog's settings row (2026-12-09, Item #15): a running model reloads, as the row's own edit does.
                    changes |= SettingsChanges.Llm;
                }

                if (edited)
                {
                    if (field == SettingsField.EmbeddedModels)
                    {
                        // A use or an install (2026-09-29): the pane closes and the screen takes the model from here —
                        // a download wants the transcript's spinner, not a pane.
                        return ReferenceEquals(Theme.Current, themeBefore) ? changes : changes | SettingsChanges.Theme;
                    }

                    if (IsLlmField(field))
                    {
                        changes |= SettingsChanges.Llm;
                    }

                    if (IsTtsField(field))
                    {
                        changes |= SettingsChanges.Tts;
                    }

                    if (IsVoiceField(field))
                    {
                        changes |= SettingsChanges.Voice;
                    }

                    if (IsWebVoiceField(field))
                    {
                        changes |= SettingsChanges.Tts | SettingsChanges.Voice;   // what the sessions load for the Web UI (2026-11-13)
                    }

                    if (field == SettingsField.LlmOfferTools)
                    {
                        changes |= SettingsChanges.Conversation;
                    }

                    if (IsMcpField(field))
                    {
                        changes |= SettingsChanges.Mcp;
                    }

                    if (IsWebUiField(field))
                    {
                        changes |= SettingsChanges.WebUi;
                    }
                }

                if (_openOnly)
                {
                    return ReferenceEquals(Theme.Current, themeBefore) ? changes : changes | SettingsChanges.Theme;
                }
            }
        }
        finally
        {
            _reply = ReplyRun.Idle;
            _openOnly = false;
            _pane.Close();
        }
    }

    /// <summary>
    /// Whether this visit opened one row alone (<c>ShowAsync</c>'s <c>only</c>, 2026-11-23, <c>/advisor list</c>): its edit's end closes
    /// the menu, and the Advisor list's hint says Esc closes (<see cref="AdvisorListCloseKeys"/>). Cleared as every visit ends.
    /// </summary>
    private bool _openOnly;

    /// <summary>Whether <paramref name="field"/> is refused while a reply runs: the profile, the working directory, every reconnecting row, the tools flip, the theme (a change redraws the screen, 2026-11-16) and the Web UI's rows (2026-10-14: a reply's hand-over drops the restart's flag). Pure.</summary>
    public static bool RefusedMidTurn(SettingsField field) =>
        field is SettingsField.Profile or SettingsField.WorkingDirectory or SettingsField.LlmOfferTools or SettingsField.Theme
            or SettingsField.ShellIsolation or SettingsField.ShellIsolationNetwork or SettingsField.ShellIsolationHosts or SettingsField.ShellIsolationReadFolders   // 2026-11-30: a running isolated command keeps its grants
        || IsLlmField(field) || IsTtsField(field) || IsVoiceField(field) || IsMcpField(field) || IsWebUiField(field) || IsWebVoiceField(field);

    /// <summary>
    /// A yes/no question as a pane (or the prompt host without one): <paramref name="question"/> as
    /// the title, <see cref="ConfirmRows"/> with the cursor on <c>No</c>, <see cref="ConfirmKeys"/> in
    /// the hint, <see cref="ConfirmHotkeys"/> moving the cursor. True only for an Enter on <c>Yes</c>;
    /// ESC, the token and no keyboard are no. The pane
    /// closes with the answer, so what follows goes to the transcript — unless <paramref name="close"/> is false (2026-10-14,
    /// the user's ask: removing a store or an embedded model closed the menu it was asked from, and the menu then grew back
    /// from the input line): a question asked from inside a visit, whose host closes the pane, the page held at the visit's
    /// height (<see cref="PickProfileAsync(string, string, bool, CancellationToken)"/>'s split). Callers check
    /// <see cref="CanShowMenus"/> first and fall back to a typed confirmation where menus cannot open.
    /// </summary>
    public async Task<bool> ConfirmAsync(string question, CancellationToken cancellationToken, bool close = true)
    {
        ArgumentNullException.ThrowIfNull(question);
        var page = new MenuPage(question, ConfirmRows, ConfirmKeys) { Hotkeys = ConfirmHotkeys };
        // A question's lines after its first are a caption under the title on the pane, growing as the room allows (2026-10-20, a review: a
        // service's or task's approval cut its program line at the title row's width); the prompt shows the whole question as its title. Each line
        // keeps its own row (2026-12-16, the user's screenshot: /clear pictures' row per folder ran together into one paragraph).
        if (_pane.Enabled && question.IndexOf('\n', StringComparison.Ordinal) is int newline and > 0)
        {
            page = page with { Title = question[..newline], Caption = question[(newline + 1)..], CaptionGrows = true, CaptionKeepLines = true };
        }

        int? picked = close
            ? await PickOnceAsync(page, 0, cancellationToken).ConfigureAwait(false)
            : await PickAsync(page, 0, cancellationToken).ConfigureAwait(false);
        return picked == 1;
    }

    /// <summary>
    /// The unsaved-changes question (2026-11-26, the user's ask): <see cref="LeaveQuestion"/> over <see cref="LeaveRows"/>, asked from
    /// inside a visit as <see cref="ConfirmAsync"/> with <c>close: false</c> is, so the pane stays at the visit's height (no pane: the
    /// Spectre prompt, opening on Keep editing). Esc, the token and no keyboard are Keep editing; the caller checks
    /// <see cref="MenuPane.Dismissed"/> and the token after it, since a dismissed pane leaves at once.
    /// </summary>
    private async Task<LeaveChoice> AskLeaveAsync(string name, CancellationToken cancellationToken)
    {
        var page = new MenuPage(LeaveQuestion(name), LeaveRows, LeaveKeys) { Question = true };
        return await PickAsync(page, 0, cancellationToken).ConfigureAwait(false) switch
        {
            1 => LeaveChoice.Save,
            2 => LeaveChoice.Discard,
            _ => LeaveChoice.KeepEditing,
        };
    }

    /// <summary>
    /// <see cref="ConfirmAsync"/> over a page of the caller's own rows (2026-10-09, the shortcut offer's three answers): the row
    /// picked from the top, or null for ESC; on the pane, or as a prompt without it (where the page's hotkeys do nothing). It opens on
    /// <paramref name="cursor"/> (2026-10-28, review U3: the rewind's and <c>/undo</c>'s questions open on their safe row).
    /// </summary>
    public Task<int?> ChooseAsync(MenuPage page, CancellationToken cancellationToken, int cursor = 0)
    {
        ArgumentNullException.ThrowIfNull(page);
        return PickOnceAsync(page, cursor, cancellationToken);
    }

    /// <summary>
    /// One pick from the settings list: on the pane the tabbed page (<see cref="SettingsTabs"/>)
    /// opened on <paramref name="tab"/>, elsewhere the flat list (<see cref="SettingsPage"/>) as a
    /// prompt. The field picked, the page it was picked from (its <see cref="MenuPage.Tab"/> is the
    /// tab shown at Enter) and the row within that page; null for ESC.
    /// </summary>
    private async Task<(SettingsField Field, MenuPage Page, int Row, bool Flip, string? Search)?> PickSettingAsync(AppSettingsData saved, int tab, int cursor, CancellationToken cancellationToken)
    {
        if (_pane.Enabled)
        {
            while (true)
            {
                // The values that pick the rows, read once a pass (a review finding, 2026-12-05): the row picked maps against the rows drawn,
                // even when an outside change (Embedded VRAM only, the CPU layers row) lands while the pane is up.
                var vis = ShownData(saved);
                var tabbed = SettingsTabs(saved, _settings.ProfileName, tab, vis);
                if (await _pane.PickAsync(tabbed, cursor, cancellationToken, stale: _reply.Stale).ConfigureAwait(false) is not { } pick)
                {
                    return null;
                }

                // Each group's sub-tab as the pane left it (2026-10-10): ←/→ move them with no pick.
                var subs = _pane.ShownSubs;
                for (int s = 0; s < _stripSubs.Length && s < subs.Count; s++)
                {
                    _stripSubs[s] = subs[s];
                }

                if (pick.Refresh)
                {
                    // The reply under the pane ended (2026-10-12): the page again where it stood, every row open, the status line saying so.
                    Sink.Notice(ReplyEndedNotice);
                    (tab, cursor) = ((int)TabAt(pick.Tab, pick.Sub), pick.Row);
                    continue;
                }

                // The page on the tab (and the group's sub-tab) the pane ended on, so a typed edit under it keeps that tab's rows.
                var shown = pick.Tab == tabbed.Tab && pick.Sub == tabbed.Sub ? tabbed : MenuPage.Tabbed(Title, WithSub(tabbed.Tabs!, pick.Tab, pick.Sub), pick.Tab, TabKeys) with { Footer = tabbed.Footer };
                if (pick.Filter is { Length: > 0 } typed)
                {
                    return (SettingsField.Profile, shown, pick.Row, false, typed);   // a letter typed: the search (2026-10-04), the tab kept to come back to
                }

                int leaf = (int)TabAt(pick.Tab, pick.Sub);
                if (pick.Button >= 0)
                {
                    // The Web UI tab's Alt+W (2026-12-18), taken before the row, which it would otherwise open: the /webui pane, then the tab again on
                    // the same row, its values read again, since that pane switches Web UI and Reach.
                    if (WebUiPane is { } open)
                    {
                        await open(cancellationToken).ConfigureAwait(false);
                    }

                    saved = _settings.Current;
                    (tab, cursor) = (leaf, pick.Row);
                    continue;
                }

                var drawn = TabRows(leaf, vis);
                if (pick.Row >= 0 && pick.Row < drawn.Count && drawn[pick.Row] is { } field)
                {
                    return (field, shown, pick.Row, pick.Toggle, null);
                }

                (tab, cursor) = (leaf, pick.Row);   // a heading is never a stop; nothing to do there
            }
        }

        var page = SettingsPage(saved, _settings.ProfileName);
        if (await PickAsync(page, cursor, cancellationToken).ConfigureAwait(false) is not { } row)
        {
            return null;
        }

        return (Fields[row], page, row, false, null);
    }

    /// <summary>
    /// Where <paramref name="field"/> sits as <see cref="PickSettingAsync"/> would hand it back — the pane's tab page and the row in it,
    /// or the prompt host's list and the row there — or null for a field neither shows (2026-09-30, <see cref="ShowAsync(CancellationToken, bool, SettingsField?)"/>'s open).
    /// </summary>
    private (SettingsField Field, MenuPage Page, int Row, bool Flip, string? Search)? Locate(SettingsField field, AppSettingsData saved)
    {
        if (_pane.Enabled)
        {
            var vis = ShownData(saved);   // one read for the row and the page it is on (2026-12-05)
            for (int tab = 0; tab < TabFields.Count; tab++)
            {
                int row = RowOf(tab, field, vis);
                if (row >= 0)
                {
                    return (field, SettingsTabs(saved, _settings.ProfileName, tab, vis), row, false, null);
                }
            }

            return null;
        }

        int index = Array.IndexOf(Fields, field);
        return index < 0 ? null : (field, SettingsPage(saved, _settings.ProfileName), index, false, null);
    }

    /// <summary>The settings list as the prompt host shows it: one row per field from <paramref name="saved"/>, the profile row from the loaded name.</summary>
    private MenuPage SettingsPage(AppSettingsData saved, string profile)
    {
        string? located = _locateBrowser("");
        var rows = new string[Fields.Length];
        for (int i = 0; i < Fields.Length; i++)
        {
            var f = Fields[i];
            rows[i] = f == SettingsField.Profile ? ProfileLabel(profile, _settings.ProfileDirectory) : LiveLabel(f, saved, LabelWidth, located);
        }

        return new MenuPage(Title, rows, TitleKeys);
    }

    /// <summary>
    /// The settings list as the pane shows it: the <see cref="TabFields"/> under the <see cref="TabTitles"/> strip, each tab padded to its own column, opened on
    /// <paramref name="tab"/> (a <see cref="SettingsTab"/>). Since 2026-10-10 (the user's pick) the strip is <see cref="StripTitles"/>: since 2026-12-06 four groups,
    /// Client, Local, Frontier and Agents (the six server tabs under Servers and TTS and STT under Voice until then; Botchat a plain tab after them from
    /// 2026-12-07 until 2026-12-12, under Agents since; a one-tab entry would still draw as a <see cref="Leaf"/> with no sub-strip), the groups' tabs on the second strip
    /// (<see cref="MenuTab.SubTabs"/>, <c>/tools</c>' groups' shape), each with its own band, the group's badge counting all of theirs; a group not opened
    /// on shows the sub-tab it was left on (<see cref="_stripSubs"/>).
    /// </summary>
    private MenuPage SettingsTabs(AppSettingsData saved, string profile, int tab, AppSettingsData? shownData = null)
    {
        var (at, shown) = PlaceOf((SettingsTab)tab);
        var vis = shownData ?? ShownData(saved);   // the values that pick the rows shown (2026-12-04, ShownTabFields); the caller's, when it maps rows too
        var tabs = new MenuTab[StripTitles.Count];
        for (int s = 0; s < tabs.Length; s++)
        {
            var held = StripTabs[s];
            int groupWidth = GroupWidth(held.Select(t => (TabTitles[(int)t], ShownTabFields((int)t, vis))), shortNames: true);
            tabs[s] = held.Count == 1
                ? Leaf(held[0], groupWidth)
                : new MenuTab(StripTitles[s], [])
                {
                    SubTabs = held.Select(t => Leaf(t, groupWidth)).ToList(),
                    Sub = s == at ? shown : Math.Clamp(_stripSubs[s], 0, held.Count - 1),
                    Badge = ChangedBadge(held.Sum(t => TabFields[(int)t].Count(f => IsChanged(f, saved, _settings.ProfileDirectory)))),
                };
        }

        return MenuPage.Tabbed(Title, tabs, at, SettingsTabKeys) with
        {
            Footer = (s, row) => TabRows((int)TabAt(s, 0), vis)[row] is { } field ? FieldFooter(field, _settings.Current) : null,
            Buttons = WebUiPane is null ? [] : [WebUiButton()],
        };

        // A letter typed on a tab starts the settings search (2026-10-04): the tab's filter, never shown, hands it over. Each tab says its own rows under the list.
        MenuTab Leaf(SettingsTab t, int width) => FieldsTab(TabTitles[(int)t], ShownTabFields((int)t, vis), saved, profile, TabSections.GetValueOrDefault(t), shortNames: true, width) with
        {
            Filter = "",
            Hint = t == SettingsTab.WebUi && WebUiPane is not null ? WebUiTabKeys : null,
            Footer = row => TabRows((int)t, vis) is var rows && row >= 0 && row < rows.Count && rows[row] is { } field ? FieldFooter(field, _settings.Current) : null,
        };
    }

    /// <summary>The Web UI tab's one key (2026-12-18), tied to its tab and sub-tab and hidden, as <c>/tools</c> › Core › Shell's are; the page filters, so it answers Alt+W alone.</summary>
    private static MenuButton WebUiButton()
    {
        var (strip, sub) = PlaceOf(SettingsTab.WebUi);
        return new MenuButton(WebUi.WebUiText.PaneTitle, WebUiPaneKey) { Hidden = true, Tab = strip, Sub = sub };
    }

    /// <summary>
    /// The values that pick which rows a tab shows (2026-12-04, <see cref="ShownTabFields"/>): the effective ones, as <see cref="LiveNote"/> reads
    /// <i>Embedded VRAM only</i>, else <paramref name="saved"/>.
    /// </summary>
    private AppSettingsData ShownData(AppSettingsData saved) => Effective?.Invoke() ?? saved;

    /// <summary>
    /// One tab of settings rows for a pane: <paramref name="fields"/> as <see cref="FieldLabel"/> rows padded to
    /// <see cref="LabelWidthOf"/>, the profile row from <paramref name="profile"/> (the loaded name; null reads it
    /// from the store). The seam <see cref="ToolsMenu"/> builds its Ask / Files / Web tabs through (2026-09-19). A section's heading after the
    /// first row has an empty row before it (2026-12-02, the user's ask: spaced as <c>/tools</c>' Offered tab), no stop for the cursor; the
    /// row map is <see cref="SectionedRows"/>, which counts it the same way.
    /// </summary>
    internal MenuTab FieldsTab(string title, IReadOnlyList<SettingsField> fields, AppSettingsData saved, string? profile = null, IReadOnlyList<(SettingsField First, string Title)>? sections = null, bool shortNames = false, int groupWidth = 0)
    {
        string? located = _locateBrowser("");
        // Short names (2026-10-04) only where every row carries the tab's title: a tab of /settings' own, never a /tools one,
        // whose "Web tools" or "Ask user" would be left a bare "Tools" or "User".
        // A tab that trims each row it can (2026-12-12, TrimsEachRow: Anthropic's API rows) needs no such rule; its other rows are drawn whole.
        string? shortTab = shortNames ? ShortTab(title, fields) : null;
        int width = Math.Max(groupWidth, LabelWidthOf(fields, shortTab));
        var rows = new List<string>(fields.Count + (sections?.Count ?? 0));
        HashSet<int>? headings = null;
        foreach (var f in fields)
        {
            if (sections?.FirstOrDefault(s => s.First == f).Title is { } heading)
            {
                if (rows.Count > 0)
                {
                    rows.Add("");   // the gap (2026-12-02)
                }

                (headings ??= []).Add(rows.Count);
                rows.Add(SectionRule.Markup(heading));
            }

            rows.Add(f == SettingsField.Profile ? ProfileLabel(profile ?? _settings.ProfileName, _settings.ProfileDirectory, width) : LiveLabel(f, saved, width, located, shortTab is null ? FieldName(f) : RowName(f, shortTab)));
        }

        // The strip's badge (2026-10-07): the rows here whose value is not the default, as each such row reads in the secondary accent.
        string? badge = ChangedBadge(fields.Count(f => IsChanged(f, saved, _settings.ProfileDirectory)));
        return new MenuTab(title, rows) { Headings = headings, SpaceToggles = true, Badge = badge };
    }

    // The tab whose title its rows drop, or null where they are drawn whole (FieldsTab's rule).
    private static string? ShortTab(string title, IReadOnlyList<SettingsField> fields) =>
        !KeepsWholeNames(title) && (TrimsEachRow(title) || fields.All(f => RowName(f, title) != FieldName(f))) ? title : null;

    /// <summary>
    /// The label column a group's tabs share (2026-12-20, the user's pick: the values stay put as one steps through the sub-tabs): the longest name any of
    /// <paramref name="tabs"/> draws, short or whole as <see cref="FieldsTab"/> draws it. Pure.
    /// </summary>
    internal static int GroupWidth(IEnumerable<(string Title, IReadOnlyList<SettingsField> Fields)> tabs, bool shortNames = false) =>
        tabs.Where(t => t.Fields.Count > 0).Select(t => LabelWidthOf(t.Fields, shortNames ? ShortTab(t.Title, t.Fields) : null)).DefaultIfEmpty(0).Max();

    /// <summary>
    /// A dim note after a row's value on the pane (2026-11-30), never part of <see cref="FieldValue"/>, so <see cref="IsChanged"/> and R never read it:
    /// <c>Profile monitor setup</c> with nothing saved says where a setup is made; <c>Skill editor</c> and <c>Reflection › Auto-run</c> say who writes
    /// skills now (<see cref="SkillsText.WhoWritesNote"/>). <c>Embedded GPU layers</c> (2026-12-02, the user's ask) says when <c>Embedded VRAM only</c>
    /// overrides it. Null for none.
    /// </summary>
    private string? LiveNote(SettingsField field, AppSettingsData saved) => field switch
    {
        // the running model's split and VRAM only's mark (2026-12-04, the user's ask; the "unused:" note of 2026-12-02 until then)
        SettingsField.EmbeddedGpuLayers => NeonSidekick.EmbeddedLlm.EmbeddedLlmText.GpuLayersNote(saved.EmbeddedGpuLayers, (Effective?.Invoke() ?? saved).EmbeddedVramOnly, EmbeddedLlm?.Running?.Layers),
        SettingsField.MonitorProfileSetup when (Effective?.Invoke().MonitorSetups ?? saved.MonitorSetups) is not { Count: > 0 } => Monitors.MonitorText.SaveOneNote,
        SettingsField.SkillEditor or SettingsField.ReflectionAutoLearn => SkillsText.WhoWritesNote(field, Effective?.Invoke() ?? saved, HoldsLearningBack?.Invoke() == true),
        SettingsField.CommandEditor => SkillsText.CommandEditorNote(Effective?.Invoke() ?? saved),   // 2026-12-13
        SettingsField.ReflectionProfile or SettingsField.ReflectionReasoning or SettingsField.ReflectionYieldsToTurns => ReflectionProfileNote(field, saved),   // 2026-12-11
        _ => null,
    };

    /// <summary>A row as a plain line, for a console without the pane: <c>Web › Browser mode: chromium</c> (the <see cref="SavedNotice"/> shape). The seam <see cref="ToolsMenu"/> prints its settings tabs through.</summary>
    internal string PlainRow(SettingsField field, AppSettingsData saved) =>
        FieldName(field) + ": " + (EmbeddedValue(field, saved) is { } embedded ? Markup.Remove(embedded) : FieldValue(field, AsShown(field, saved), _settings.ProfileDirectory, field == SettingsField.WebBrowserPath ? _locateBrowser("") : null))
        + (IsolationRowState(field, saved) is { } state ? Shell.ShellText.Separator + state : "");

    /// <summary>
    /// A row as <see cref="FieldLabel(SettingsField, AppSettingsData, string, string?, int, string?)"/> draws it, except the
    /// embedded model's two rows that read the disk and the machine (2026-09-29, <see cref="EmbeddedValue"/>) when an embedded
    /// model is offered.
    /// </summary>
    private string LiveLabel(SettingsField field, AppSettingsData saved, int width, string? located, string? name = null)
    {
        if (EmbeddedValue(field, saved) is not { } embedded)
        {
            string label = FieldLabel(field, AsShown(field, saved), _settings.ProfileDirectory, _overriddenBy(field), width, located, name, IsChanged(field, saved, _settings.ProfileDirectory));
            return LiveNote(field, saved) is { } note ? label + Theme.DimMarkup("  " + note)
                : IsolationRowState(field, saved) is { } state ? label + Theme.DimMarkup(Shell.ShellText.Separator + state) : label;
        }

        string row = Markup.Escape((name ?? FieldName(field)).PadRight(width)) + Theme.ColorMarkup(Theme.Ink, embedded);
        return _overriddenBy(field) is { } by ? row + Theme.DimMarkup($"  (overridden by {by})") : row;
    }

    /// <summary>
    /// The live value of the <c>Embedded catalog</c> row (<c>2 of 4 installed (9.4 GB)</c>) and the <c>Embedded backend</c> row
    /// (<c>auto (cuda: NVIDIA driver 610.88)</c>), from <see cref="EmbeddedLlm"/>; null for every other row, or with none.
    /// </summary>
    private string? EmbeddedValue(SettingsField field, AppSettingsData saved)
    {
        if (EmbeddedLlm is not { } embedded)
        {
            return null;
        }

        return field switch
        {
            SettingsField.EmbeddedModels => EmbeddedModelsSummary(embedded),
            SettingsField.EmbeddedBackend => NeonSidekick.EmbeddedLlm.EmbeddedLlmText.BackendRowValue(saved.EmbeddedBackend, embedded.Backend(EffectiveNow())),
            // fit's pick on the running server and why (2026-12-02, the user's ask: as the backend row shows auto's)
            SettingsField.EmbeddedKvCache => NeonSidekick.EmbeddedLlm.EmbeddedLlmText.KvRowValue(saved.EmbeddedKvCache, saved.EmbeddedFitContext,
                NeonSidekick.EmbeddedLlm.EmbeddedContextSize.Effective(saved.EmbeddedContextSize) != NeonSidekick.EmbeddedLlm.EmbeddedContextSize.Default, embedded.Running?.Kv),
            // the running main model's layers in system memory (2026-12-04, the user's ask), shown only
            SettingsField.EmbeddedCpuLayers => NeonSidekick.EmbeddedLlm.EmbeddedLlmText.CpuLayersValue(embedded.Running?.Layers),
            _ => null,
        };
    }

    private static string EmbeddedModelsSummary(NeonSidekick.EmbeddedLlm.IEmbeddedLlm embedded)
    {
        var installed = embedded.Catalog.Where(m => embedded.State(m).IsInstalled).ToList();
        return NeonSidekick.EmbeddedLlm.EmbeddedLlmText.ModelsRowValue(installed.Count, embedded.Catalog.Count, installed.Sum(NeonSidekick.EmbeddedLlm.EmbeddedModelCatalog.TotalBytes));
    }

    // ── The hosts ───────────────────────────────────────────────────────────

    /// <summary>
    /// One level of a list: in the pane when the screen has one, else a Spectre prompt titled
    /// <see cref="PromptTitle"/> at the flow end. The picked row's index, or null for ESC; a
    /// <paramref name="cursor"/> outside the rows opens on the first. <paramref name="highlighted"/>
    /// is the pane's cursor hook (<see cref="MenuPane.PickAsync"/>); the prompt has none.
    /// </summary>
    private async Task<int?> PickAsync(MenuPage page, int cursor, CancellationToken cancellationToken, Action<int>? highlighted = null)
    {
        if (_pane.Enabled)
        {
            return (await _pane.PickAsync(page, cursor, cancellationToken, highlighted).ConfigureAwait(false))?.Row;
        }

        var rows = page.Rows;
        var prompt = Theme.Selection(new SelectionPrompt<PromptResult<int>>()
            .Title(Theme.AccentMarkup(PromptTitle(page.Title, page.Hint)))
            // A heading or a rule (2026-11-23: the bare rules on an advisor's and a skill's page) is no choice here either, as it is no stop on the pane.
            .AddChoices(Enumerable.Range(0, rows.Count).Where(page.IsStop).Select(PromptResult<int>.From))
            .AddCancelResult(() => PromptResult<int>.Canceled)
            .UseConverter(r => r.IsCanceled ? "" : rows[r.Value]));
        if (cursor >= 0 && cursor < rows.Count && page.IsStop(cursor))
        {
            prompt.DefaultValue(PromptResult<int>.From(cursor));
        }

        var picked = await ScreenPane.ModalAsync(_console, () => prompt.ShowAsync(_console, cancellationToken)).ConfigureAwait(false);
        return picked.IsCanceled ? null : picked.Value;
    }

    /// <summary>
    /// <see cref="PickAsync"/> for the checklists (2026-09-29, the user's ask): the page with <see cref="ChecklistButtons"/> on
    /// its title row (or <paramref name="buttons"/>: Show toolbar's add default); the row (the cursor's for a button) and the
    /// button pressed, −1 for Enter or Space on a row; null on ESC. Without the pane (the Spectre prompt) there are no buttons.
    /// </summary>
    private async Task<(int Row, int Button)?> PickChecklistAsync(MenuPage page, int cursor, CancellationToken cancellationToken, IReadOnlyList<MenuButton>? buttons = null)
    {
        if (_pane.Enabled)
        {
            return await _pane.PickAsync(page with { Buttons = buttons ?? ChecklistButtons }, cursor, cancellationToken).ConfigureAwait(false) is { } picked
                ? (picked.Row, picked.Button)
                : null;
        }

        return await PickAsync(page, cursor, cancellationToken).ConfigureAwait(false) is { } row ? (row, -1) : null;
    }

    /// <summary>
    /// <see cref="PickAsync"/> for a list whose rows can be removed (2026-10-16, the user's ask: Delete removes the highlighted row on every
    /// list that removes one): the page as <see cref="MenuPage.Removes"/>, with <paramref name="buttons"/> on its title row when given; the row
    /// (the cursor's for a button or Delete), the button pressed (−1 for none) and whether it was Delete, which the caller sends to its own
    /// remove, skipping a row that is no item (an add row). The two wrappers above drop <see cref="MenuPick.Remove"/>, so a Delete on an add
    /// row would come back as Enter on it. Without the pane (the Spectre prompt) there are no buttons and no Delete.
    /// </summary>
    /// <summary>
    /// <see cref="PickListAsync"/> with Space's toggle (2026-11-27, the Advisor list's and a workflow's LoRAs page's on/off): on the pane the
    /// page's <see cref="MenuPage.SpaceToggles"/> returns <see cref="MenuPick.Toggle"/>; without it a pick is Enter, never a toggle.
    /// </summary>
    private async Task<(int Row, int Button, bool Remove, bool Toggle)?> PickListToggleAsync(MenuPage page, int cursor, CancellationToken cancellationToken, IReadOnlyList<MenuButton>? buttons = null)
    {
        if (_pane.Enabled)
        {
            return await _pane.PickAsync(page with { Buttons = buttons ?? page.Buttons, Removes = true }, cursor, cancellationToken).ConfigureAwait(false) is { } picked
                ? (picked.Row, picked.Button, picked.Remove, picked.Toggle)
                : null;
        }

        return await PickAsync(page, cursor, cancellationToken).ConfigureAwait(false) is { } row ? (row, -1, false, false) : null;
    }

    /// <param name="stale">Makes the page a live one (<see cref="MenuPane.PickAsync"/>): when it fires, <c>Refresh</c> comes back true with the cursor's row and nothing picked.</param>
    private async Task<(int Row, int Button, bool Remove, bool Refresh)?> PickListAsync(MenuPage page, int cursor, CancellationToken cancellationToken, IReadOnlyList<MenuButton>? buttons = null,
        CancellationToken stale = default)
    {
        if (_pane.Enabled)
        {
            return await _pane.PickAsync(page with { Buttons = buttons ?? page.Buttons, Removes = true }, cursor, cancellationToken, stale: stale).ConfigureAwait(false) is { } picked
                ? (picked.Row, picked.Button, picked.Remove, picked.Refresh)
                : null;
        }

        return await PickAsync(page, cursor, cancellationToken).ConfigureAwait(false) is { } row ? (row, -1, false, false) : null;
    }

    /// <summary>
    /// <see cref="PickChecklistAsync"/> for a checklist whose rows are an order (2026-10-12, Show toolbar and Show performance bar,
    /// the home bar picker's move keys): the page's <see cref="MenuPage.Moves"/> on, and a move (<see cref="MenuPick.Move"/>) or a
    /// Delete (<see cref="MenuPick.Remove"/>) handed back beside the row and the button. Without the pane, no buttons and no moves.
    /// </summary>
    private async Task<(int Row, int Button, int Move, bool Remove)?> PickOrderedChecklistAsync(MenuPage page, int cursor, CancellationToken cancellationToken, IReadOnlyList<MenuButton> buttons)
    {
        if (_pane.Enabled)
        {
            return await _pane.PickAsync(page with { Buttons = buttons, Moves = true }, cursor, cancellationToken).ConfigureAwait(false) is { } picked
                ? (picked.Row, picked.Button, picked.Move, picked.Remove)
                : null;
        }

        return await PickAsync(page, cursor, cancellationToken).ConfigureAwait(false) is { } row ? (row, -1, 0, false) : null;
    }

    /// <summary>A single-level picker: the pane is closed as soon as the pick lands, so what follows goes to the transcript.</summary>
    private async Task<int?> PickOnceAsync(MenuPage page, int cursor, CancellationToken cancellationToken)
    {
        try
        {
            return await PickAsync(page, cursor, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _pane.Close();
        }
    }

    /// <summary>
    /// A typed value: on the pane, the input row under the list with the field's row marked and
    /// <see cref="EditKeys"/> in the hint; without it, the keys as a notice and the ordinary input
    /// row. One ESC keeps the saved value on both.
    /// </summary>
    private Task<InputResult> EditTextAsync(SettingsField field, MenuPage page, int row, string initial, bool allowEmpty, CancellationToken cancellationToken)
    {
        if (_pane.Enabled)
        {
            return _pane.EditAsync(page with { Hint = EditKeys }, row, _input, initial, allowEmpty, cancellationToken);
        }

        // No band here to name the unit the value is typed in (2026-12-20).
        Flow.Notice(PromptTitle(FieldName(field) + (UnitOf(field) is { } unit ? " (" + unit + ")" : ""), EditKeys));
        return _input.ReadAsync(initial, remember: false, allowEmpty: allowEmpty, cancellationToken: cancellationToken, escapeCancels: true);
    }

    /// <summary>A blank <c>Model › Model ID</c> as the row shows it, and the picker's first row that clears it (2026-12-12): the server's first listed model. Pinned.</summary>
    public const string FirstListedLabel = "(first listed)";

    /// <summary>
    /// <c>/model</c>: sets <paramref name="requestedId"/> directly when given, otherwise lists the
    /// server's models and lets the user pick. Returns true when the saved model changed.
    /// </summary>
    /// <param name="firstListedRow">
    /// A first row <see cref="FirstListedLabel"/> that clears the saved id (2026-12-12, the user's ask: <c>Model › Model ID</c>'s Enter opens this picker,
    /// and the blank the typed edit allowed stays a choice there); <c>/model</c>'s own list has none.
    /// </param>
    /// <param name="close">False keeps the pane open for the visit it came from (2026-12-13, review #1: <c>Model › Model ID</c>'s Enter).</param>
    public async Task<bool> PickModelAsync(LlmSession session, string requestedId, CancellationToken cancellationToken, bool firstListedRow = false, bool close = true)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!string.IsNullOrWhiteSpace(requestedId))
        {
            return SaveModel(requestedId.Trim());
        }

        if (!CanShowMenus())
        {
            Flow.Error(MenusNeedTerminalError);
            return false;
        }

        var listed = await _transcript.WithSpinnerAsync(ListingModelsLabel, () => session.ListModelsAsync(cancellationToken)).ConfigureAwait(false);
        if (listed is null)
        {
            Flow.Error(NoUrlError);
            return false;
        }

        string current = session.ShownModelId ?? _settings.Current.LlmModel;   // the unloaded model too (2026-11-16, the review's #19)
        return await PickModelFromListAsync(listed.Value, current, cancellationToken, session.Endpoint?.BaseUrl, firstListedRow, close).ConfigureAwait(false);
    }

    /// <summary>
    /// The model picker over a list already in hand (<c>/model</c> after <see cref="LlmSession.ListModelsAsync"/>,
    /// <c>/server</c> after its probe): <paramref name="current"/> is always offered, and the cursor
    /// opens on it. Returns true when the saved model changed; ESC keeps it (<see cref="UnchangedNotice"/>).
    /// Without menus the guard prints.
    ///
    /// <para>A to Z (2026-10-03, the user's ask: "alphabetize the list so it's easier to find things"; <see cref="ModelOrder"/>),
    /// whatever order the server listed them in — <paramref name="current"/> among them in its place, no longer first when the
    /// server does not list it; with no model in use (a server just picked) the cursor opens on the one the server lists first,
    /// so Enter still takes its default. On the pane the list filters as it is typed (<see cref="PickFilteredModelAsync"/>).</para>
    /// </summary>
    /// <param name="close">False keeps the pane open for the visit it came from (2026-12-13, review #1), as <see cref="ChooseModelFromListAsync"/>'s.</param>
    public async Task<bool> PickModelFromListAsync(ProbeResult listed, string current, CancellationToken cancellationToken, Uri? baseUrl = null, bool firstListedRow = false,
        bool close = true)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (!CanShowMenus())
        {
            Flow.Error(MenusNeedTerminalError);
            return false;
        }

        var (ids, cursor) = ModelChoices(listed, current);
        if (ids.Count == 0)
        {
            // Only reachable with no current id at all; a connected session always has one.
            Flow.Error(NoModelsError(listed));
            return false;
        }

        var openRouter = OpenRouterFacts(listed, baseUrl);   // the filter buttons on OpenRouter's list (2026-12-13, Item #1)
        if (!firstListedRow)
        {
            return SaveModelChoice(await ChooseModelFromListAsync(ids, cursor, cancellationToken, close: close, notes: ModelNotes(listed, baseUrl), openRouter: openRouter).ConfigureAwait(false));
        }

        // The settings row's picker (2026-12-12): (first listed) first, the blank saved id's row; its pick clears the id, a change only when one was saved.
        var notes = ModelNotes(listed, baseUrl);
        List<string> rows = [FirstListedLabel, .. ids];
        bool blank = string.IsNullOrWhiteSpace(_settings.Current.LlmModel);
        int at = blank ? 0 : cursor + 1;
        string? picked = await ChooseModelFromListAsync(rows, at, cancellationToken, close: close, notes: id => id == FirstListedLabel ? null : notes?.Invoke(id), openRouter: openRouter).ConfigureAwait(false);
        return picked == FirstListedLabel ? (blank ? Unchanged() : SaveModel("")) : SaveModelChoice(picked);
    }

    /// <summary>
    /// The model picker's per-model line on a hosted provider's list (2026-12-11, the hosted-providers plan: OpenRouter's price and window, Gemini's
    /// window), read once from the list in hand; null for every other server, which keeps today's footer.
    /// </summary>
    public static Func<string, string?>? ModelNotes(ProbeResult listed, Uri? baseUrl) =>
        Llm.Hosted.HostedProviders.For(baseUrl) is { } row && listed.ModelsJson is { Length: > 0 } json ? Llm.Hosted.HostedModels.Notes(row, json) : null;

    /// <summary>Why a model list is empty: the server lists none, or did not answer.</summary>
    public static string NoModelsError(ProbeResult listed) =>
        listed.Exists ? NoModelsListedError : $"The server did not answer ({listed.Detail}). {NoModelsListedError}";

    /// <summary>
    /// The model picker's rows over a list in hand (out of <see cref="PickModelFromListAsync"/> later on 2026-10-14, for the Web UI's card too):
    /// the ids A to Z with <paramref name="current"/> among them, and the cursor on it — or, with none in use, on the one the server lists first,
    /// its default. Pure.
    /// </summary>
    public static (List<string> Ids, int Cursor) ModelChoices(ProbeResult listed, string current)
    {
        ArgumentNullException.ThrowIfNull(current);
        var ids = listed.ModelIds.ToList();
        if (!string.IsNullOrWhiteSpace(current) && !ids.Contains(current, StringComparer.Ordinal))
        {
            ids.Add(current);
        }

        ids = ModelOrder(ids);
        int cursor = ids.IndexOf(current);
        if (cursor < 0 && listed.ModelIds.Count > 0)
        {
            cursor = ids.IndexOf(listed.ModelIds[0]);
        }

        return (ids, cursor);
    }

    /// <summary>
    /// The model picker alone (later on 2026-10-14): the pane's filtered list, or the menus' page without it; the id chosen, or null on ESC. Saves
    /// nothing (<see cref="SaveModelChoice"/> does): the Web UI races it against its card.
    /// </summary>
    /// <param name="title">The page's title, <see cref="ModelTitle"/> when null (2026-11-22: an advisor's Change the server crumbs its own).</param>
    /// <param name="close">False keeps the pane open for the visit it came from (2026-11-22, an advisor's Change the server), as <see cref="ConfirmAsync"/>'s.</param>
    /// <param name="notes">Each model's line under its id (<see cref="ModelNotes"/>, 2026-12-11); null for none.</param>
    /// <param name="openRouter">OpenRouter's facts (<see cref="OpenRouterFacts"/>, 2026-12-13, Item #1): the picker with its filter buttons; null for the plain one.</param>
    public async Task<string?> ChooseModelFromListAsync(IReadOnlyList<string> ids, int cursor, CancellationToken cancellationToken, string? title = null, bool close = true,
        Func<string, string?>? notes = null, IReadOnlyDictionary<string, Llm.Hosted.HostedModelFacts>? openRouter = null)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (_pane.Enabled)
        {
            return openRouter is { } facts
                ? await PickOpenRouterModelAsync(ids, cursor, title ?? ModelTitle, close, notes, facts, cancellationToken).ConfigureAwait(false)
                : await PickFilteredModelAsync(ids, cursor, cancellationToken, title ?? ModelTitle, close, notes).ConfigureAwait(false);
        }

        var page = new MenuPage(title ?? ModelTitle, ids.Select(Markup.Escape).ToList(), KeepKeys);
        int? picked = close
            ? await PickOnceAsync(page, cursor, cancellationToken).ConfigureAwait(false)
            : await PickAsync(page, cursor, cancellationToken).ConfigureAwait(false);
        return picked is { } i ? ids[i] : null;
    }

    /// <summary>A model chosen saved (true when it changed), nothing said for none.</summary>
    public bool SaveModelChoice(string? id) => id is not null ? SaveModel(id) : LeftAsIs();

    /// <summary>
    /// The footer under the model picker (2026-10-07, the user's ask: a long Hugging Face id is cut at the edge): the whole id, and whether it is the
    /// one in use; on a hosted provider's list the model's line under the id (<paramref name="note"/>, 2026-12-11: price and window). Pinned.
    /// </summary>
    public static MenuFooter ModelFooter(string id, bool inUse, string? note = null) =>
        note is { Length: > 0 } ? new(id + "\n" + note, inUse ? ModelInUseNote : null) { KeepLines = true } : new(id, inUse ? ModelInUseNote : null);

    /// <summary>The model footer's last line on the model in use. Pinned.</summary>
    public const string ModelInUseNote = "the model in use";

    /// <summary>The model picker's order (2026-10-03, the user's ask): A to Z, case folded, the exact spelling breaking a tie. Pure.</summary>
    public static List<string> ModelOrder(IEnumerable<string> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return ids.OrderBy(id => id, StringComparer.OrdinalIgnoreCase).ThenBy(id => id, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// Things with a name A to Z, case folded (2026-10-11, the user's ask): the database and UNC panes' checklists, password pickers and
    /// wizards' first pages list their connections and shares so instead of the files' order (the profile's, then the home's). Only the
    /// panes sort; the catalogs, and so the tools, keep the files' order. Stable, so names equal but for case keep their order and the
    /// profile's lists first (the 2026-10-11 review: <see cref="ModelOrder"/>'s exact-spelling tie-break put the home's <c>Prod</c> above
    /// the profile's <c>prod</c>). Pure.
    /// </summary>
    public static List<T> ByName<T>(IEnumerable<T> items, Func<T, string> name)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(name);
        return items.OrderBy(name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// The model picker on the pane with the type-to-filter (2026-10-03, the user's ask: "a way to type to filter them down too
    /// like we did in the some other panes"; <see cref="MenuFilter"/>): a typed character narrows the rows to the ids that hold
    /// the text, case folded, the cursor on the first left (Enter takes it); Backspace erases; the first ESC clears the text,
    /// the next keeps the model. The cursor opens on <paramref name="cursor"/>, the model in use. The pick, or null on ESC; the
    /// pane closes as it lands.
    /// </summary>
    private async Task<string?> PickFilteredModelAsync(IReadOnlyList<string> ids, int cursor, CancellationToken cancellationToken, string title, bool close, Func<string, string?>? notes)
    {
        int inUse = cursor;
        return await PickFilteredAsync(ids, cursor, title, ModelKeys, null, i => ModelFooter(ids[i], i == inUse, notes?.Invoke(ids[i])), close, cancellationToken).ConfigureAwait(false) is { } picked
            ? ids[picked]
            : null;
    }

    /// <summary>
    /// A list that filters as it is typed (the model picker's, 2026-10-07; made generic 2026-11-25 for the ComfyUI wizard's checkpoint, LoRA, VAE,
    /// sampler and scheduler lists): <paramref name="rows"/> (plain text, escaped here) narrowed by the typed text, <paramref name="question"/> as the
    /// caption until a filter is typed, <paramref name="footer"/> by the row's index in <paramref name="rows"/>. The picked index, or null on Esc.
    /// Without the pane, the plain prompt over every row.
    /// </summary>
    private async Task<int?> PickFilteredAsync(IReadOnlyList<string> rows, int cursor, string title, string hint, string? question, Func<int, MenuFooter?>? footer, bool close, CancellationToken cancellationToken)
    {
        if (!_pane.Enabled)
        {
            if (question is not null)
            {
                Flow.Notice(question);
            }

            return await PickAsync(new MenuPage(title, rows.Select(Markup.Escape).ToList(), PickKeys), cursor, cancellationToken).ConfigureAwait(false);
        }

        string filter = "";
        try
        {
            while (true)
            {
                var shown = Enumerable.Range(0, rows.Count).Where(i => MenuFilter.Matches(filter, rows[i], null)).ToList();
                List<string> drawn = shown.Count > 0 ? shown.Select(i => Markup.Escape(rows[i])).ToList() : [MenuFilter.NoMatchNameRow(filter)];
                var page = new MenuPage(title, drawn, MenuFilter.Hint(hint, filter))
                {
                    Filter = filter,
                    Caption = MenuFilter.CaptionOrNull(filter, shown.Count, rows.Count) ?? question,
                    Footer = footer is null ? null : (_, row) => row < shown.Count ? footer(shown[row]) : null,
                };
                if (await _pane.PickAsync(page, Math.Max(0, shown.IndexOf(cursor)), cancellationToken).ConfigureAwait(false) is not { } pick)
                {
                    return null;
                }

                if (pick.Filter is { } typed)
                {
                    filter = typed;
                    cursor = -1;   // the first row left
                    continue;
                }

                if (pick.Row >= 0 && pick.Row < shown.Count)
                {
                    return shown[pick.Row];
                }
            }
        }
        finally
        {
            if (close)
            {
                _pane.Close();
            }
        }
    }

    /// <summary>
    /// The server picker: one row per server that answered (<see cref="ServerLabel"/>), the cursor
    /// on <paramref name="current"/> when it is listed. Returns the pick, or null on ESC — with
    /// <see cref="UnchangedNotice"/> under <see cref="ServerTitle"/>, silently under
    /// <see cref="StartupServerTitle"/> (the <c>LLM:</c> line that follows says what happened).
    /// Without menus the list is printed and nothing is picked. Saving is the caller's
    /// (<see cref="SaveServer"/>): the startup path and <c>/server</c> connect differently.
    /// </summary>
    /// <param name="currentModel">The model in use: every embedded row shares one URL, so the cursor finds the embedded model by its id (2026-09-29).</param>
    /// <param name="lead">
    /// A row above the servers and its band (2026-11-22, an advisor's Change the server: <see cref="AdvisorBorrowServerRow"/>): picked, it returns
    /// <see cref="LeadServerRow"/>; the cursor opens on it when <paramref name="current"/> is null. Shown even with no server.
    /// </param>
    /// <param name="close">False keeps the pane open for the visit it came from (2026-11-22), as <see cref="ConfirmAsync"/>'s.</param>
    /// <param name="embeddedRows">
    /// <c>/server</c>'s installed embedded rows read afresh (2026-12-09, Item #19: from disk, no network), after <see cref="ManageCatalogRow"/> or
    /// Alt+C opened the catalog, so an install or a remove shows at once; null: the catalog isn't offered.
    /// </param>
    /// <param name="embeddedEmpty">
    /// The embedded server is offered and no model is installed (Item #19): the Embedded section keeps its heading, the dim
    /// <see cref="EmptyEmbeddedLabel"/> and <see cref="ManageCatalogRow"/> (2026-12-10; one empty row until then).
    /// </param>
    public async Task<LlmServer?> PickServerAsync(IReadOnlyList<LlmServer> servers, Uri? current, string title, CancellationToken cancellationToken, string? currentModel = null,
        (string Row, string Band)? lead = null, bool close = true, Func<IReadOnlyList<LlmServer>>? embeddedRows = null, bool embeddedEmpty = false,
        ServerListKind kind = ServerListKind.All, bool dockerOffered = false)
    {
        ArgumentNullException.ThrowIfNull(servers);
        ArgumentNullException.ThrowIfNull(title);
        if (!CanShowMenus())
        {
            Flow.Notice(ServerListLine(servers));
            return null;
        }

        int cursor = -1;
        for (int i = 0; i < servers.Count && cursor < 0; i++)
        {
            if (current is not null && servers[i].BaseUrl == current
                && (!NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(current) || (servers[i].Result.ModelIds.Count > 0 && string.Equals(servers[i].Result.ModelIds[0], currentModel, StringComparison.OrdinalIgnoreCase))))
            {
                cursor = i;
            }
        }

        if (cursor < 0 && DockerRowOnPort(servers, current) is int docker)
        {
            // A saved loopback address on a running container's port (2026-11-23, hand check 4): the scan dropped that row for the container's own.
            cursor = docker;
        }

        // The row in use, marked in the accent wherever the cursor goes (2026-11-30, the user's pick): the one the cursor opens on, found
        // above, so the two never disagree; none when no row stands for the address (and the startup picker, with no current).
        int inUse = cursor;
        bool found = cursor >= 0;
        // /server itself: the settings row, the catalog's way in (Items #2, #19), and the Endpoints action row (Item #6); since 2026-12-10
        // (review #46) by the list's kind: /server embedded keeps the embedded rows' extras, /server docker none of them.
        bool full = title == ServerTitle && lead is null && kind != ServerListKind.Docker;
        bool actions = full && kind == ServerListKind.All;
        if (full && _pane.Enabled && embeddedRows is not null && (embeddedEmpty || servers.Any(s => NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(s.BaseUrl))))
        {
            // 📦 Manage catalog… ending the Embedded section (2026-12-10, the user's ask), only while the embedded server is offered (the caller
            // passes embeddedRows on every bare /server) and the pane is up. Last, after the cursor and the row in use are found, so no index shifts.
            servers = [.. servers, ManageCatalogRow];
        }

        if (dockerOffered && title == ServerTitle && lead is null && kind != ServerListKind.Embedded && _pane.Enabled)
        {
            // 🐳 Manage LLM containers… ending the Docker section (2026-12-10, the user's ask), while Docker servers are on (the caller says), with no
            // container chosen too (a note over it then). Last, as above.
            servers = [.. servers, ManageContainersRow];
        }

        if (actions)
        {
            // The Endpoints section's action row (2026-12-09, Item #6, the user's mockup; Manage servers alone since 2026-12-10): after a blank row
            // at the section's end. Last, as above.
            servers = [.. servers, ManageServersRow];
        }

        if (lead is not null)
        {
            // The caller's row first (2026-11-22): the sentinel at index 0, so both branches and the cursor see it as a row.
            servers = [LeadServerRow, .. servers];
            cursor = found ? cursor + 1 : current is null || servers.Count == 1 ? 0 : -1;
            // An advisor with no server of its own borrows the screen's: the borrow row is in use then.
            inUse = inUse >= 0 ? inUse + 1 : current is null ? 0 : -1;
        }

        if (cursor < 0)
        {
            // No row stands for the address, or none is in use (2026-12-06, with the sections: Embedded's models are listed first now, and a
            // reflex Enter on one loads gigabytes): the first Endpoints or Frontier row, else the first server row; never the lead row (2026-11-23,
            // hand check 4: a reflex Enter there clears the advisor's server) and never an embedded model while another kind is listed.
            cursor = OpeningServerRow(servers);
        }

        string keys = title == StartupServerTitle ? StartupServerKeys : KeepKeys;
        LlmServer? chosen;
        if (_pane.Enabled)
        {
            // The settings row only on /server itself (2026-12-09, Item #2): never the startup picker or an advisor's (a lead row).
            chosen = await PickFilteredServerAsync(servers, title, keys, cursor, cancellationToken, lead, close, inUse, settings: full, embeddedRows: full ? embeddedRows : null).ConfigureAwait(false);
        }
        else
        {
            // The rows in the sections' order, flat (2026-12-06): a prompt draws no headings. The cursor and the pick map through the same order.
            var order = SectionOrder(servers);
            var labels = ServerRows(servers, lead, null, inUse);
            var page = new MenuPage(title, order.Select(i => labels[i]).ToList(), keys);
            int at = Math.Max(0, order.IndexOf(cursor));
            int? index = close
                ? await PickOnceAsync(page, at, cancellationToken).ConfigureAwait(false)
                : await PickAsync(page, at, cancellationToken).ConfigureAwait(false);
            chosen = index is { } i && i >= 0 && i < order.Count ? servers[order[i]] : null;
        }

        return chosen;
    }

    /// <summary>
    /// Which list <see cref="PickServerAsync"/> shows (2026-12-10, review #46): bare <c>/server</c> and <c>Model › Server</c>'s picker (every extra row),
    /// <c>/server embedded</c> (the empty Embedded row and the settings row, both about embedded models) or <c>/server docker</c> (none).
    /// </summary>
    public enum ServerListKind
    {
        All,
        Embedded,
        Docker,
    }

    /// <summary>
    /// The <c>/server</c> picker's section of <paramref name="server"/> (2026-12-06, the user's ask: a heading per kind, Embedded first): 0 Embedded,
    /// 1 Endpoints (any OpenAI-compatible URL; Self-hosted until 2026-12-18), 2 Docker, 3 Frontier (the Anthropic and OpenAI APIs and Claude Code). Pure.
    /// </summary>
    public static int ServerSection(LlmServer server)
    {
        ArgumentNullException.ThrowIfNull(server);
        return NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(server.BaseUrl) ? 0
            : NeonSidekick.Docker.DockerEndpoint.IsDocker(server.BaseUrl) ? 2
            : ApiKeys.IsHostedApi(server.BaseUrl) || NeonSidekick.Claude.ClaudeCliEndpoint.IsClaudeCli(server.BaseUrl) ? 3
            : 1;
    }

    /// <summary>
    /// A picker row's section: <see cref="ServerSection"/>'s, the <see cref="ManageCatalogRow"/> sentinel Embedded's and <see cref="ManageContainersRow"/>
    /// Docker's (never by their URLs).
    /// </summary>
    private static int SectionOfRow(LlmServer server) =>
        ReferenceEquals(server, ManageCatalogRow) ? 0 : ReferenceEquals(server, ManageContainersRow) ? 2 : ServerSection(server);

    /// <summary>The headings of <see cref="ServerSection"/>'s sections, in order: the settings tabs' own titles, so the two never disagree (2026-12-06). Pinned.</summary>
    public static IReadOnlyList<string> ServerSectionTitles => [EmbeddedTabTitle, SelfHostedTabTitle, DockerTabTitle, FrontierTabTitle];

    /// <summary>
    /// The indexes of <paramref name="servers"/> in the picker's order (2026-12-06): <see cref="LeadServerRow"/> first when there, then each section's
    /// rows in <see cref="ServerSection"/> order, each keeping the order it had. Pure.
    /// </summary>
    public static List<int> SectionOrder(IReadOnlyList<LlmServer> servers)
    {
        ArgumentNullException.ThrowIfNull(servers);
        var lead = Enumerable.Range(0, servers.Count).Where(i => ReferenceEquals(servers[i], LeadServerRow));
        var rest = Enumerable.Range(0, servers.Count).Where(i => !ReferenceEquals(servers[i], LeadServerRow)).OrderBy(i => SectionOfRow(servers[i]));   // OrderBy is stable
        return [.. lead, .. rest];
    }

    /// <summary>
    /// The row the picker opens on when no row is in use (2026-12-06): the first Endpoints or Frontier row in <see cref="SectionOrder"/>, else
    /// the first Docker row, else its first server row (an embedded model only when nothing else is listed); never <see cref="LeadServerRow"/>
    /// while a server is listed. An index into <paramref name="servers"/>; 0 with none. Pure.
    /// </summary>
    public static int OpeningServerRow(IReadOnlyList<LlmServer> servers)
    {
        ArgumentNullException.ThrowIfNull(servers);
        var order = SectionOrder(servers).Where(i => !IsPlaceholderRow(servers[i])).ToList();
        foreach (int i in order)
        {
            if (ServerSection(servers[i]) is 1 or 3)
            {
                return i;
            }
        }

        foreach (int i in order)
        {
            if (ServerSection(servers[i]) == 2)
            {
                return i;
            }
        }

        return order.Count > 0 ? order[0] : 0;
    }

    /// <summary>
    /// The row whose running container answers on <paramref name="current"/>'s loopback port (2026-11-23, hand check 4), or null: the scan
    /// drops a loopback row a container stands for (<c>LlmSession.WithoutDockerPorts</c>), so a saved <c>http://localhost:30000</c> matches no URL. Pure.
    /// </summary>
    public static int? DockerRowOnPort(IReadOnlyList<LlmServer> servers, Uri? current)
    {
        ArgumentNullException.ThrowIfNull(servers);
        if (current is not { IsLoopback: true })
        {
            return null;
        }

        for (int i = 0; i < servers.Count; i++)
        {
            if (servers[i].HostPorts.Contains(current.Port))
            {
                return i;
            }
        }

        return null;
    }

    /// <summary>
    /// The server picker with the embedded model filters on its title row (later on 2026-09-29, the user's ask:
    /// <see cref="NeonSidekick.EmbeddedLlm.EmbeddedModelFilter"/>), when it lists an embedded model and the pane is up: a press
    /// thins the embedded rows alone — a server on the network and the Anthropic API always stay (the user's call) — and keeps
    /// the cursor on its row while it is still shown. Every visit starts with none lit. The pane closes as the pick lands.
    /// Sort size (2026-09-30, the user's ask) orders the embedded rows by size among themselves, the others in their places.
    /// Since 2026-12-06 (the user's asks) the rows sit under headed sections, Embedded, Endpoints, Docker and Frontier (<see cref="ServerSection"/>), a
    /// blank row between them, and the filter buttons are a row of their own under the Embedded heading (<see cref="MenuPage.ButtonsAt"/>,
    /// <see cref="MenuPage.Notes"/>), a blank row around it; the title keeps the title alone.
    /// Since 2026-12-09 (Items #2, #6, #11 and #15, the user's asks) the settings row (<paramref name="settings"/>: set right here through
    /// <see cref="EditAsync"/>, the marks and cells read again after a save) sits under the Embedded heading; the buttons answer Alt+letter and typing filters.
    /// Since 2026-12-10 (Items #5 and #7, the user's asks and picks) the settings and filter buttons share one control row, split by │ (two rows when
    /// their widest titles don't fit the window, <see cref="ControlRowJoins"/>); the legend of the marks and glyphs the shown rows carry sits under the
    /// models after a blank row (a tail of <c>RuledRows.Of</c>);
    /// the GPU size is on the Embedded heading (at the legend's end when no heading is drawn); and <see cref="ManageCatalogRow"/> ends the section,
    /// after a blank row, as <see cref="ManageServersRow"/> ends Endpoints: Enter there or Alt+C (a hidden button) opens the catalog.
    /// A save sets <see cref="TakeEmbeddedChangedOnServer"/>, so the screen reloads a running model when the pane closes.
    /// </summary>
    private async Task<LlmServer?> PickFilteredServerAsync(IReadOnlyList<LlmServer> initial, string title, string keys, int cursor, CancellationToken cancellationToken,
        (string Row, string Band)? lead, bool close, int inUse = -1, bool settings = false, Func<IReadOnlyList<LlmServer>>? embeddedRows = null)
    {
        // The rows, read afresh after the catalog (2026-12-09, Item #19): the embedded ones from disk, the rest as the caller's probe gave them.
        IReadOnlyList<LlmServer> servers = initial;
        // The catalog's way in (2026-12-10): its row, added by PickServerAsync only on /server itself while the embedded server is offered.
        bool catalogRow = servers.Any(s => ReferenceEquals(s, ManageCatalogRow));
        // Docker's way to its checklist (2026-12-10): its row, added by PickServerAsync while Docker servers are on.
        bool containersRow = servers.Any(s => ReferenceEquals(s, ManageContainersRow));
        // Uncensored lit when the row the pane opens on is an uncensored build (later on 2026-09-30, the user's pick), so it shows. Its button
        // only while an uncensored build is listed (2026-12-06, the user's ask: lit with none installed, it emptied the section).
        var filter = NeonSidekick.EmbeddedLlm.EmbeddedModelFilter.For(
            cursor >= 0 && cursor < servers.Count && NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(servers[cursor].BaseUrl) ? EmbeddedRowModel(servers[cursor]) : null);
        // The embedded filter buttons only while an embedded model is listed; the typed filter always (2026-10-07, the user's ask).
        bool embedded = servers.Any(s => NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(s.BaseUrl));
        bool uncensoredListed = servers.Any(s => NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(s.BaseUrl) && EmbeddedRowModel(s) is { Uncensored: true });
        var inUseServer = inUse >= 0 && inUse < servers.Count ? servers[inUse] : null;
        // The fit marks (2026-11-16, #43), read at the open and again after a setting's save (2026-12-09, Item #2).
        var marks = embedded ? FitMarks() : default;
        NeonSidekick.EmbeddedLlm.FitMark? MarkOf(LlmServer server) =>
            marks.Fit is { } fit && NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(server.BaseUrl) && EmbeddedRowModel(server) is { } model ? fit(model) : null;
        // Two label sets (2026-12-06, the user's ask): under headings the embedded rows drop their Embedded name; with one section shown, no
        // heading says it, so the name stays. The context cells read with the marks, at the open and after a save.
        IReadOnlyList<string> plainLabels = [], headedLabels = [];
        bool stale = true;
        // /server's hint names Enter first, as every list's does (2026-12-20; left out for the room from 2026-12-09); while a filter is typed the line
        // would be too wide, so Alt+C's word goes (the row it opens stays). With no embedded model listed, Alt+C alone, while the catalog's row is
        // there (2026-12-10, the user's "keep Alt+C").
        string text = "";
        string Hint() => !embedded ? (catalogRow ? keys.Replace(" · Esc", " · Alt + " + NeonSidekick.EmbeddedLlm.EmbeddedModelFilter.CatalogKey + " catalog · Esc", StringComparison.Ordinal) : keys)
            : settings ? "Enter = choose · " + NeonSidekick.EmbeddedLlm.EmbeddedModelFilter.ServerAltKeys(uncensoredListed, settings, catalogRow && text.Length == 0) + " · " + keys[keys.IndexOf("Esc", StringComparison.Ordinal)..]
            : keys.Replace(" · Esc", " · " + NeonSidekick.EmbeddedLlm.EmbeddedModelFilter.ServerAltKeys(uncensoredListed, settings) + " · Esc", StringComparison.Ordinal);
        try
        {
            while (true)
            {
                if (stale)
                {
                    plainLabels = ServerRows(servers, lead, MarkOf, inUse, headed: false, marks.Context);
                    headedLabels = ServerRows(servers, lead, MarkOf, inUse, headed: true, marks.Context);
                    stale = false;
                }

                var shown = filter.Arrange(Enumerable.Range(0, servers.Count).Where(i => Passes(servers[i]) && Matches(servers[i])).ToList(), i => NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(servers[i].BaseUrl) ? EmbeddedRowModel(servers[i]) : null);
                // Split by section (2026-12-06): a stable split, so the embedded sort and the filters still work inside Embedded. Group 0 is the lead row.
                var groups = Enumerable.Range(0, 5).Select(_ => new List<int>()).ToArray();
                foreach (int i in shown)
                {
                    groups[ReferenceEquals(servers[i], LeadServerRow) ? 0 : 1 + SectionOfRow(servers[i])].Add(i);
                }

                // 📦 Manage catalog… a group of its own after Embedded's rows (2026-12-10), split out before the section's emptiness is judged.
                var catalogActions = groups[1].Where(i => ReferenceEquals(servers[i], ManageCatalogRow)).ToList();
                groups[1].RemoveAll(i => ReferenceEquals(servers[i], ManageCatalogRow));
                // The Embedded section while an embedded row is listed or nothing is typed (2026-12-07, review #51: the default uncensored filter
                // isn't Active, yet hides rows, so a list of only uncensored models dropped the section, its buttons and legend): the
                // NoFilterMatch note says why it is empty; with nothing installed (2026-12-10) the EmptyEmbeddedLabel note and the catalog's row.
                // A typed filter that leaves none drops it. Headings only when two or more sections have rows.
                bool embeddedShown = (embedded || catalogRow) && (groups[1].Count > 0 || text.Length == 0);
                if (!embeddedShown)
                {
                    catalogActions.Clear();
                }

                // 🐳 Manage LLM containers… a group of its own after Docker's rows (2026-12-10), as the catalog's after Embedded's: with no container
                // chosen, the Docker heading over a dim note and the row; a typed filter matching no container drops both.
                var containerActions = groups[3].Where(i => ReferenceEquals(servers[i], ManageContainersRow)).ToList();
                groups[3].RemoveAll(i => ReferenceEquals(servers[i], ManageContainersRow));
                bool dockerShown = groups[3].Count > 0 || (containerActions.Count > 0 && text.Length == 0);
                if (!dockerShown)
                {
                    containerActions.Clear();
                }

                bool headed = Enumerable.Range(1, 4).Count(g => g == 1 ? embeddedShown || groups[1].Count > 0 : g == 3 ? dockerShown : groups[g].Count > 0) >= 2;
                // The Endpoints action row (2026-12-09, Item #6) a group of its own after the servers, a blank row before it; with no
                // self-hosted server shown it is the section's row itself, under its heading.
                var actions = groups[2].Where(i => IsServerActionRow(servers[i])).ToList();
                groups[2].RemoveAll(i => IsServerActionRow(servers[i]));
                if (groups[2].Count == 0)
                {
                    (groups[2], actions) = (actions, []);
                }

                // The GPU size on the Embedded heading (2026-12-10, Item #7, the user's pick); with no heading, at the legend's end as the catalog's.
                string? gpuPart = marks.Note is null && marks.Gpu is { } gpuBytes ? NeonSidekick.HuggingFace.HfText.GpuPart(gpuBytes) : null;
                IReadOnlyList<string?> headings = headed
                    ? [null, gpuPart is null ? ServerSectionTitles[0] : ServerSectionTitles[0] + " · " + gpuPart, .. ServerSectionTitles.Skip(1)]
                    : [null, null, null, null, null];
                // Under the Embedded heading (2026-12-10, Item #7): the control row, then the note when no model shows; under the models, after a
                // blank, the legend of what the shown rows carry, dim.
                var shownModels = groups[1].Select(i => EmbeddedRowModel(servers[i])).OfType<NeonSidekick.EmbeddedLlm.EmbeddedModel>().ToList();
                var legendRows = groups[1].Count == 0 ? []
                    : FitLegendRows(marks, shownModels, groups[1].Select(i => MarkOf(servers[i])), uncensored: false, gpu: !headed);
                bool joined = !settings || ControlRowJoins(NeonSidekick.EmbeddedLlm.EmbeddedModelFilter.WidestButtons(uncensored: uncensoredListed), _pane.ListWidth(false));
                int buttonRows = !embedded ? 0 : joined ? 1 : 2;
                string? note = groups[1].Count > 0 ? null
                    : embedded ? NeonSidekick.EmbeddedLlm.EmbeddedLlmText.NoFilterMatch
                    : EmptyEmbeddedLabel;
                IReadOnlyList<IReadOnlyList<string>>? embeddedLeads = embeddedShown
                    ? [[.. Enumerable.Repeat("", buttonRows)], note is null ? [] : [Theme.DimMarkup(note)]]
                    : null;
                IReadOnlyList<IReadOnlyList<string>>? embeddedTails = embeddedShown && legendRows.Count > 0 ? [legendRows] : null;
                var labels = headed ? headedLabels : plainLabels;
                IReadOnlyList<IReadOnlyList<string>>? dockerLeads = dockerShown && groups[3].Count == 0 ? [[Theme.DimMarkup(NeonSidekick.Docker.DockerServerText.NoContainersLabel)]] : null;
                var placed = new List<List<int>> { groups[0], groups[1], catalogActions, groups[2], actions, groups[3], containerActions, groups[4] };
                var ruled = RuledRows.Of(placed.Select(g => (IReadOnlyList<string>)g.Select(i => labels[i]).ToList()).ToList(),
                    [headings[0], headings[1], null, headings[2], null, headings[3], null, headings[4]],
                    [null, embeddedLeads, null, null, null, dockerLeads, null, null], gap: true, tails: [null, embeddedTails, null, null, null, null, null, null],
                    spaced: new HashSet<int> { 2, 4, 6 });
                var order = placed.SelectMany(g => g).ToList();
                bool noMatch = text.Length > 0 && shown.Count == 0;
                int ItemAt(int row) => noMatch ? -1 : ruled.ItemOf(row);
                var page = new MenuPage(title, noMatch ? [MenuFilter.NoMatchRow(text)] : ruled.Rows, MenuFilter.HintBeforeEsc(Hint(), text))
                {
                    Filter = text,
                    Placeholder = shown.Count == 0,
                    Caption = MenuFilter.CaptionOrNull(text, shown.Count(i => !IsPlaceholderRow(servers[i])), servers.Count(s => !IsPlaceholderRow(s))),   // the servers alone (Items #19, #6)
                    Headings = noMatch ? null : ruled.Headings,
                    Notes = noMatch ? null : ruled.Notes,
                    ButtonsAt = noMatch || !embeddedShown || !embedded ? null : ruled.BlockRow(1, 0),
                    Footer = (_, row) => ItemAt(row) is int item && item >= 0 && item < order.Count
                        ? (ReferenceEquals(servers[order[item]], LeadServerRow) && lead is { } first ? new MenuFooter(first.Band)
                            : ReferenceEquals(servers[order[item]], ManageCatalogRow) ? new MenuFooter(NeonSidekick.EmbeddedLlm.EmbeddedLlmText.ManageCatalogBand)
                            : ReferenceEquals(servers[order[item]], ManageServersRow) ? new MenuFooter(ManageServersBand)
                            : ReferenceEquals(servers[order[item]], ManageContainersRow) ? new MenuFooter(NeonSidekick.Docker.DockerServerText.ManageContainersBand)
                            : ServerFooter(servers[order[item]], _settings.Current.LlmServers ?? []))
                        : null,
                };
                // The buttons draw on their row under Embedded; while that section is gone their keys stay, drawn nowhere. The settings buttons first
                // (2026-12-09, Item #2), then the filter buttons, after │ on the same row (2026-12-10, Item #7) or starting a row of their own.
                var filterRow = filter.Buttons(uncensored: uncensoredListed);
                IReadOnlyList<MenuButton> rowButtons = !embedded ? []
                    : settings ? [.. NeonSidekick.EmbeddedLlm.EmbeddedLlmText.SettingsButtons(EffectiveNow()),
                        .. filterRow.Select((b, k) => k > 0 ? b : joined ? b with { GroupStart = true } : b with { RowStart = true })]
                    : filterRow;
                if (catalogRow)
                {
                    // Alt+C (the user's "keep Alt+C", 2026-12-10): a hidden button, last, so a click's index on the drawn ones is unchanged.
                    rowButtons = [.. rowButtons, new MenuButton(NeonSidekick.EmbeddedLlm.EmbeddedLlmText.ManageCatalogRow, NeonSidekick.EmbeddedLlm.EmbeddedModelFilter.CatalogKey) { OnAnyPage = true, Hidden = true }];
                }

                var buttons = rowButtons.Count == 0 ? null
                    : page.ButtonsAt is null ? rowButtons.Select(b => b with { Hidden = true }).ToList()
                    : rowButtons;
                // The embedded-only list (2026-12-12, the user's ask: the KV/budget and filter rows scrolled off with the models): every row over the first
                // model holds still, the models scrolling under them. Only when none of them is a stop; never the headed /server picker, whose
                // button row sits mid-list under the Embedded heading.
                if (!headed && !noMatch && page.ButtonsAt is not null && groups[1].Count > 0
                    && ruled.RowOf(order.IndexOf(groups[1][0])) is int firstModel && firstModel > 0 && Enumerable.Range(0, firstModel).All(r => !page.IsStop(r)))
                {
                    page = page with { PinnedRows = firstModel };
                }
                if (!order.Contains(cursor) && shown.Count > 0)
                {
                    // The cursor's row gone (a typed filter set it to -1, a button dropped it: 2026-12-06, review #40): the server in use when
                    // it is shown, else OpeningServerRow's rule over the rows shown, never the first row (an embedded model with nothing in use).
                    cursor = order.Contains(inUse) ? inUse : shown[OpeningServerRow([.. shown.Select(i => servers[i])])];
                }

                int opening = order.IndexOf(cursor);
                if (await _pane.PickAsync(page with { Buttons = buttons }, noMatch ? 0 : ruled.RowOf(Math.Max(0, opening)), cancellationToken).ConfigureAwait(false) is not { } pick)
                {
                    return null;
                }

                if (pick.Filter is { } typed)
                {
                    text = typed;
                    cursor = -1;   // the first row left
                    continue;
                }

                int picked = ItemAt(pick.Row);
                if (picked >= 0 && picked < order.Count)
                {
                    cursor = order[picked];
                }

                if (pick.Button >= 0 && catalogRow && pick.Button == rowButtons.Count - 1)
                {
                    // Alt+C (Item #19): the catalog over the pane; a use or an install there closes /server and the screen loads it.
                    if (await OpenCatalogAsync().ConfigureAwait(false))
                    {
                        return null;
                    }

                    continue;
                }

                if (pick.Button >= 0 && settings && pick.Button < NeonSidekick.EmbeddedLlm.EmbeddedLlmText.SettingsButtonCount)
                {
                    // A setting's button (2026-12-09, Item #2): its picker or typed slot over the pane; a save reads the marks and cells again.
                    if (await PressFitSettingAsync(pick.Button, page with { Buttons = buttons }, ruled.RowOf(Math.Max(0, order.IndexOf(cursor))), cancellationToken).ConfigureAwait(false))
                    {
                        marks = FitMarks();
                        stale = true;
                        _embeddedChangedOnServer = true;
                    }

                    continue;
                }

                if (pick.Button >= 0)
                {
                    filter = filter.Press(pick.Button - (settings ? NeonSidekick.EmbeddedLlm.EmbeddedLlmText.SettingsButtonCount : 0), marks.CanFit);
                    continue;
                }

                if (picked < 0 || picked >= order.Count)
                {
                    // A heading, a blank, a note, the legend or the buttons' row (2026-12-06): no server, so no return of a cursor kept from before.
                    continue;
                }

                if (cursor >= 0 && cursor < servers.Count && ReferenceEquals(servers[cursor], ManageCatalogRow))
                {
                    // 📦 Manage catalog… (2026-12-10): the catalog, as Alt+C opens it; never returned.
                    if (await OpenCatalogAsync().ConfigureAwait(false))
                    {
                        return null;
                    }

                    continue;
                }

                if (shown.Count > 0 && cursor >= 0)
                {
                    return servers[cursor];
                }
            }
        }
        finally
        {
            if (close)
            {
                _pane.Close();
            }
        }

        // The catalog opened from /server (2026-12-09, Item #19): true when a use or an install there handed a model over (the pane closes and
        // the screen takes it); else the embedded rows read afresh, so an install or a remove shows, and the marks and labels with them. The
        // picker's own rows keep their places, last (2026-12-10).
        async Task<bool> OpenCatalogAsync()
        {
            if (await PickEmbeddedModelAsync(cancellationToken).ConfigureAwait(false))
            {
                return true;
            }

            if (embeddedRows is null)
            {
                return false;
            }

            var fresh = embeddedRows();
            var others = servers.Where(s => !NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(s.BaseUrl)).ToList();
            servers = [.. others.Where(s => !IsPlaceholderRow(s) || ReferenceEquals(s, LeadServerRow)), .. fresh, .. others.Where(s => IsPlaceholderRow(s) && !ReferenceEquals(s, LeadServerRow))];
            embedded = servers.Any(s => NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(s.BaseUrl));
            uncensoredListed = servers.Any(s => NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(s.BaseUrl) && EmbeddedRowModel(s) is { Uncensored: true });
            inUse = inUseServer is null ? -1 : FindRow(servers, inUseServer);
            marks = embedded ? FitMarks() : default;
            stale = true;
            cursor = -1;
            return false;
        }

        // The lead row (2026-11-22) matched on its own label, as any row on its name and URL.
        bool Matches(LlmServer server) =>
            // 📦 Manage catalog… (2026-12-10): hidden by a typed filter only when no embedded model matches it.
            ReferenceEquals(server, ManageCatalogRow) ? text.Length == 0 || servers.Any(s => NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(s.BaseUrl) && ServerMatches(text, s))
            // 🐳 Manage LLM containers… (2026-12-10): likewise, by the containers.
            : ReferenceEquals(server, ManageContainersRow) ? text.Length == 0 || servers.Any(s => NeonSidekick.Docker.DockerEndpoint.IsDocker(s.BaseUrl) && ServerMatches(text, s))
            // The action row (2026-12-09, Item #6): hidden by a typed filter only when no self-hosted server matches it.
            : IsServerActionRow(server) ? text.Length == 0 || servers.Any(s => !IsPlaceholderRow(s) && ServerSection(s) == 1 && ServerMatches(text, s))
            : ReferenceEquals(server, LeadServerRow) && lead is { } first ? MenuFilter.Matches(text, first.Row, null) : ServerMatches(text, server);

        bool Passes(LlmServer server) =>
            !NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(server.BaseUrl)
            || (EmbeddedRowModel(server) is { } model ? filter.Matches(model, fit: marks.Fit) : !filter.Active);
    }

    /// <summary>
    /// Whether a fit pane's settings buttons and its <paramref name="filterWidest"/> share one control row (2026-12-10, Items #7 and #10, the user's
    /// pick): decided on each button's widest title (<see cref="NeonSidekick.EmbeddedLlm.EmbeddedModelFilter.WidestButtons"/>, the KV and budget
    /// buttons' widest values), never the ones shown, so a press never makes the row jump; the window decides, read per draw. Pure.
    /// </summary>
    public static bool ControlRowJoins(IReadOnlyList<MenuButton> filterWidest, int listWidth)
    {
        ArgumentNullException.ThrowIfNull(filterWidest);
        string kv = KvCacheChoices().Select(c => NeonSidekick.EmbeddedLlm.EmbeddedLlmText.KvButton(c.Word, c.Target ?? NeonSidekick.EmbeddedLlm.EmbeddedFitContext.Default)).MaxBy(TextCells.Width)!;
        string budget = new[] { NeonSidekick.EmbeddedLlm.EmbeddedVramBudget.Max, NeonSidekick.EmbeddedLlm.EmbeddedVramBudget.Off, NeonSidekick.EmbeddedLlm.EmbeddedVramBudget.Fit }
            .Select(NeonSidekick.EmbeddedLlm.EmbeddedLlmText.VramBudgetButton).MaxBy(TextCells.Width)!;
        IReadOnlyList<MenuButton> row = [new(kv, null), new(budget, null), .. filterWidest.Select((b, k) => k == 0 ? b with { GroupStart = true } : b)];
        return TextCells.Width(MenuPane.ButtonRowLead + MenuPane.ButtonRowText(row)) <= listWidth;
    }

    /// <summary>The index of the row standing for <paramref name="row"/> in <paramref name="servers"/>: the same URL and first model; -1 for none.</summary>
    private static int FindRow(IReadOnlyList<LlmServer> servers, LlmServer row)
    {
        for (int i = 0; i < servers.Count; i++)
        {
            if (ReferenceEquals(servers[i], row) || (servers[i].BaseUrl == row.BaseUrl && EmbeddedRowId(servers[i]) == EmbeddedRowId(row)))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// Saves <paramref name="baseUrl"/> as the LLM URL in one write — clearing the model id when
    /// the URL actually changed, because the id belonged to the other server — with one notice
    /// and the override reminder. Returns true when the URL changed.
    /// </summary>
    public bool SaveServer(Uri baseUrl)
    {
        ArgumentNullException.ThrowIfNull(baseUrl);
        string url = baseUrl.ToString();
        // The same server spelled another way (a URL saved before the list's form, without /v1) is no change: its model stays (2026-12-10, review #51).
        bool changed = !Llm.ApiKeys.SameServer(_settings.Current.LlmUrl, url);
        Apply(SettingsField.LlmUrl, d =>
        {
            d.LlmUrl = url;
            if (changed) d.LlmModel = "";
        });
        return changed;
    }

    /// <summary>
    /// Saves the embedded model <paramref name="id"/> as the LLM URL (the sentinel) and model in one write (2026-09-29): the
    /// URL's notice, then the override reminder when one stands. <see cref="SaveServer"/> would clear the model.
    /// </summary>
    public void SaveEmbeddedModel(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        Apply(SettingsField.LlmUrl, d =>
        {
            d.LlmUrl = NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.BaseUrl.ToString();
            d.LlmModel = id;
        });
    }

    /// <summary>
    /// The profile picker (<c>/profile</c> with nothing, and the first settings row): every
    /// profile, opened on the loaded one; Enter on another switches it in place
    /// (<see cref="AppSettings.SwitchProfileAsync"/>) and returns true. The caller rebinds what
    /// depends on the profile. Without menus the list is printed and nothing switches.
    /// A temporary profile (<see cref="Profiles.IsTemporary"/>, a <c>_</c> name) is left off unless it is the loaded one
    /// (2026-10-02, the user's ask); <c>/profile _name</c> still switches to it (<see cref="PickerNames"/>). A typed letter or
    /// digit jumps to the next profile starting with it (2026-10-06, the user's ask: as the theme picker does,
    /// <see cref="MenuPage.JumpNames"/>). Each row is led by its profile's avatar since 2026-10-10 (the user's ask,
    /// <see cref="ProfilePickerRow"/>), blanks for none.
    /// </summary>
    public Task<bool> PickProfileAsync(CancellationToken cancellationToken)
    {
        _profileCreatedNotices.Clear();   // the bare /profile's way in: a visit's created notices are its own
        return PickProfileAsync(ProfileTitle, ProfileKeys, close: true, cancellationToken);
    }

    /// <summary>
    /// The profile picker under <paramref name="label"/>; <paramref name="close"/> false keeps the pane open for the settings list it came from.
    /// Its top row adds a profile (2026-11-24, the user's ask, <see cref="ProfileText.AddProfileRow"/>, <c>+</c> goes there): a name typed in
    /// place, then copy this profile's settings, start from the defaults, or start with everything off (2026-12-06), then its persona (2026-12-19), then the switch, its created notice held for the screen
    /// (<see cref="TakeProfileCreatedNotices"/>). An add cancelled at the name or the seed page comes back to the list on the add row. A loop,
    /// so the name prompt and the way back have the pane; with <paramref name="close"/> the pane closes once the visit ends, as
    /// <see cref="PickOnceAsync"/> did.
    /// </summary>
    private async Task<bool> PickProfileAsync(string label, string keys, bool close, CancellationToken cancellationToken)
    {
        string current = _settings.ProfileName;
        var names = PickerNames(Profiles.List(_settings.StorageDirectory), current);
        if (!CanShowMenus())
        {
            Flow.Notice(ProfileListLine(names, current));
            return false;
        }

        try
        {
            int cursor = -1;
            while (true)
            {
                names = PickerNames(Profiles.List(_settings.StorageDirectory), current);
                // Each name led by its profile's avatar (2026-10-10, the user's ask); the type-ahead still reads the bare names, "" at the add
                // row and its rule so a letter only jumps among names.
                var ruled = RuledRows.Of([[Markup.Escape(ProfileText.AddProfileRow)], ProfilePickerRows(names, current)]);
                var page = new MenuPage(label, ruled.Rows, keys)
                {
                    Headings = ruled.Headings,
                    JumpNames = Enumerable.Range(0, ruled.Rows.Count).Select(r => ruled.ItemOf(r) is > 0 and var i ? names[i - 1] : "").ToList(),
                    Hotkeys = ruled.Hotkeys(new Dictionary<char, int> { ['+'] = 0 }),
                };
                // The loaded profile found as the list compares names (2026-11-24, the last-7 review's #42), never the add row.
                int at = names.ToList().FindIndex(n => Profiles.NameEquals(n, current));
                int start = cursor >= 0 ? cursor : ruled.RowOf(Math.Max(at, 0) + 1);
                if (await PickAsync(page, start, cancellationToken).ConfigureAwait(false) is not { } row)
                {
                    Done();
                    return LeftAsIs();
                }

                int item = ruled.ItemOf(row);
                if (item < 0)
                {
                    continue;
                }

                if (item > 0)
                {
                    Done();
                    return await SwitchProfileAsync(names[item - 1]).ConfigureAwait(false);
                }

                cursor = row;
                if (await AddProfileAsync(page, row, label, cancellationToken).ConfigureAwait(false) is { } added)
                {
                    Done();
                    // The created notice is held for the screen only once the switch is made (2026-11-24, the last-7 review's #4): a switch
                    // that fails prints it here, so the new profile is still told of, and /profile's catch prints the failure under it.
                    bool switched;
                    try
                    {
                        switched = await SwitchProfileAsync(added.Name).ConfigureAwait(false);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        Sink.Notice(added.Notice);
                        throw;
                    }

                    if (switched)
                    {
                        _profileCreatedNotices.Add(added.Notice);
                    }
                    else
                    {
                        Sink.Notice(added.Notice);
                    }

                    return switched;
                }
            }
        }
        finally
        {
            Done();
        }

        // The pane closed before what follows the pick, so its notices reach the transcript, as PickOnceAsync had it.
        void Done()
        {
            if (close)
            {
                _pane.Close();
            }
        }
    }

    /// <summary>
    /// The picker's add row (2026-11-24, the user's ask): the name typed under the list (or on the input row without the pane, as
    /// <see cref="TypeStoreNameAsync"/> splits it), asked again with <c>/profile add</c>'s own error for an invalid or taken one, then the seed page,
    /// then the persona page (2026-12-19, the user's ask: <see cref="PickNewProfilePersonaAsync"/>), Esc there back to the seed page as it was.
    /// The created profile's name and its notice, for the caller to hold once it has switched; null for Esc or a blank at the first two, nothing made.
    /// </summary>
    private async Task<(string Name, string Notice)?> AddProfileAsync(MenuPage page, int row, string label, CancellationToken cancellationToken)
    {
        string initial = "";
        while (true)
        {
            InputResult result;
            if (_pane.Enabled)
            {
                result = await _pane.EditAsync(page with { Hint = ProfileText.AddProfileNameKeys, Caption = ProfileText.AddProfileNameTitle }, row, _input, initial, allowEmpty: false, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                Flow.Notice(PromptTitle(ProfileText.AddProfileNameTitle, ProfileText.AddProfileNameKeys));
                result = await _input.ReadAsync(initial, remember: false, allowEmpty: false, cancellationToken: cancellationToken, escapeCancels: true).ConfigureAwait(false);
            }

            string name = result is InputResult.Submitted submitted ? submitted.Text.Trim() : "";
            if (name.Length == 0)
            {
                return null;
            }

            string? error = !Profiles.IsValidName(name) ? ChatScreen.ProfileNameError
                : Profiles.Resolve(_settings.StorageDirectory, name) is { } existing ? ChatScreen.ProfileExistsError(existing) : null;
            if (error is not null)
            {
                Sink.Error(error);
                initial = name;
                continue;
            }

            // The seed rows in ProfileSeed's order (2026-12-06, the user's ask: --root's row third), each with what comes along and its switch (2026-12-18).
            var seed = new MenuPage(label + " › " + name,
                [.. ProfileText.SeedRows(_settings.ProfileName, _pane.Enabled ? _pane.ListWidth(side: false) - TextCells.Width(MenuPane.NoPointer) : int.MaxValue)
                    .Select(r => Markup.Escape(r.Label) + (r.Dim.Length == 0 ? "" : Theme.DimMarkup(r.Dim)))], PickKeys)
            {
                Caption = ProfileText.AddProfileSeedTitle,
            };
            int how = 0;
            NewProfilePersona? persona = null;
            for (bool chosen = false; !chosen;)
            {
                if (await PickAsync(seed, how, cancellationToken).ConfigureAwait(false) is not { } start)
                {
                    return null;
                }

                how = start;
                (chosen, persona) = await PickNewProfilePersonaAsync(seed.Title, cancellationToken).ConfigureAwait(false);
            }

            var (failed, notice) = CreateProfile(name, how switch { 1 => ProfileSeed.Default, 2 => ProfileSeed.Root, _ => ProfileSeed.Copy }, persona);
            if (failed is not null)
            {
                Sink.Error(failed);
                return null;
            }

            return (name, notice!);
        }
    }

    /// <summary>The created notices the picker's add row made this visit, for the screen to print after its switch (2026-11-24).</summary>
    private readonly List<string> _profileCreatedNotices = [];

    /// <summary>The created notices held since the visit opened, in order, and cleared (2026-11-24, the picker's add row).</summary>
    internal IReadOnlyList<string> TakeProfileCreatedNotices()
    {
        var taken = _profileCreatedNotices.ToList();
        _profileCreatedNotices.Clear();
        return taken;
    }

    /// <summary>
    /// A new profile, not switched to (2026-11-24: <c>/profile add</c>'s create code, shared with the picker's add row): an invalid or taken
    /// name's error, else the profile made from <paramref name="seed"/>, and its created notice: <see cref="ProfileSeed.Copy"/> takes this
    /// profile's saved settings and copies its basic files; <see cref="ProfileSeed.Default"/> (the compiled defaults) and <see cref="ProfileSeed.Root"/>
    /// (everything off, 2026-12-06) copy nothing. The saved values, never the effective ones; and its own files folder, not this one's (a
    /// sandbox is the sidekick's own). The memories come along when they exist on disk; the persona, operating rules and voice directive stay
    /// behind (2026-10-10), the persona unless <paramref name="persona"/> brings one, whatever the seed (2026-12-19, the picker's add row; the typed
    /// <c>/profile add</c> passes none). The seed's rules live in <see cref="Profiles.NewProfileSeed"/>.
    /// </summary>
    internal (string? Error, string? Notice) CreateProfile(string name, ProfileSeed seed, NewProfilePersona? persona = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        string home = _settings.StorageDirectory;
        if (!Profiles.IsValidName(name))
        {
            return (ChatScreen.ProfileNameError, null);
        }

        if (Profiles.Resolve(home, name) is { } existing)
        {
            return (ChatScreen.ProfileExistsError(existing), null);
        }

        // What was there before this call (2026-11-24, review #33): a folder that turned up after Resolve is never this call's to delete.
        string folder = Profiles.Directory(home, name);
        bool existed = Directory.Exists(folder);
        string[] mine = [.. Profiles.BasicSidekickFiles, Llm.PersonaFile.FileName];   // what this call may write beside profile.json
        var hadFiles = existed ? mine.Where(f => File.Exists(Profiles.SidekickFilePath(folder, f))).ToHashSet(StringComparer.Ordinal) : [];
        bool claimed = false;
        try
        {
            // A profile.json already there (another creator meanwhile): taken, nothing written.
            claimed = Profiles.Create(home, name, Profiles.Seed(seed, _settings.Current));
            if (!claimed)
            {
                return (ChatScreen.ProfileExistsError(name), null);
            }

            if (persona is not null)
            {
                PutPersona(folder, name, persona);
            }

            string created = seed switch
            {
                ProfileSeed.Root => ProfileText.ProfileCreatedRootNotice(name),
                ProfileSeed.Default => ProfileText.ProfileCreatedDefaultNotice(name),
                _ => ChatScreen.ProfileCreatedNotice(name, Profiles.CopySidekickFiles(_settings.ProfileDirectory, home, name, Profiles.BasicSidekickFiles)),
            };
            return (null, ProfileText.WithPersona(created, _settings.ProfileName, persona));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // All or nothing (2026-11-24, the last-7 review's #36): a half-made profile (its folder made, its profile.json or a copy not) is
            // taken back. A folder this call made goes whole; one that was there before (a bare folder that turned up after Resolve, review
            // #33) loses only the profile.json this call claimed and the copies it wrote.
            try
            {
                if (!existed)
                {
                    Profiles.Delete(home, name);
                }
                else if (claimed)
                {
                    File.Delete(Profiles.ProfileFile(home, name));
                    foreach (string file in mine.Where(f => !hadFiles.Contains(f)))
                    {
                        File.Delete(Profiles.SidekickFilePath(folder, file));
                    }
                }
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
                Diagnostics.DiagnosticLog.Warn(ChatScreen.AppCategory, $"Could not take back the half-made profile {name}: {cleanup.Message}");
            }

            return (ProfileText.CreateFailedError(name, ex.Message), null);
        }
    }

    /// <summary>
    /// The profiles the picker and <c>/profile</c>'s name list offer (2026-10-02, the user's ask): every one but the temporary
    /// ones (<see cref="Profiles.IsTemporary"/>, a <c>_</c> name), the loaded one always (the picker opens on it). Typed by
    /// name, a temporary profile still switches: <see cref="Profiles.Resolve"/> reads the whole list. Pure.
    /// </summary>
    public static IReadOnlyList<string> PickerNames(IReadOnlyList<string> names, string? loaded)
    {
        ArgumentNullException.ThrowIfNull(names);
        return names.Where(name => !Profiles.IsTemporary(name) || Profiles.NameEquals(name, loaded)).ToList();
    }

    /// <summary>
    /// Switches to a listed profile and returns true; the loaded one prints
    /// <see cref="AlreadyCurrentNotice"/> and returns false. The caller announces the switch
    /// (<see cref="SwitchedNotice"/>) on the screen it redraws: printed here, the wipe would take
    /// it. <paramref name="name"/> must be resolved (<see cref="Profiles.Resolve"/>). The switch
    /// lasts for this run (2026-10-16).
    /// </summary>
    public async Task<bool> SwitchProfileAsync(string name)
    {
        if (Profiles.NameEquals(name, _settings.ProfileName))
        {
            Sink.Notice(AlreadyCurrentNotice(_settings.ProfileName));
            return false;
        }

        await _settings.SwitchProfileAsync(name).ConfigureAwait(false);
        foreach (string line in _settings.TakeUpgradeNotices())
        {
            Sink.Notice(line);   // 2026-12-11: a saved server the switched-to profile moved to its Frontier tab, said once
        }

        return true;
    }

    // ── Editing ─────────────────────────────────────────────────────────────

    /// <summary>
    /// One row's edit: a toggle's on/off page, a picker's list, or a typed value under <paramref name="page"/>'s
    /// <paramref name="row"/>; true when something was saved. Internal since 2026-09-19 for <see cref="ToolsMenu"/>,
    /// which hosts the Ask / Files / Web rows under its own strip.
    /// </summary>
    internal async Task<bool> EditAsync(SettingsField field, AppSettingsData saved, MenuPage page, int row, CancellationToken cancellationToken)
    {
        if (ShownOnly(field))
        {
            return false;   // nothing to set (2026-12-04): Enter on the row does nothing, its footer says what it shows
        }

        if (field == SettingsField.LlmSampling)
        {
            // A door, not a value (2026-09-28): the /sampling pane saves its own edits, so this row reports nothing changed.
            if (SamplingPane is { } open)
            {
                await open(cancellationToken).ConfigureAwait(false);
            }

            return false;
        }

        if (field == SettingsField.EmbeddedModels)
        {
            return await PickEmbeddedModelAsync(cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.ModelAvatar)
        {
            return await PickAvatarAsync("", own: false, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.UserAvatar)
        {
            return await PickUserAvatarAsync("", own: false, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.EmbeddedBackend)
        {
            return await PickEmbeddedBackendAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.EmbeddedKvCache)
        {
            return await PickEmbeddedKvCacheAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.ShellPolice)
        {
            return await PickShellPoliceAsync(saved, cancellationToken).ConfigureAwait(false);
        }


        if (IsToggle(field))
        {
            return await PickToggleAsync(field, saved, cancellationToken).ConfigureAwait(false);
        }

        if (ConnectionManagerFor(field) is { } manager)
        {
            // The connection managers (2026-11-27): one list per family, SettingsMenu.ConnectionManager.cs.
            return await EditConnectionsAsync(manager, cancellationToken).ConfigureAwait(false);
        }

        if (field is >= SettingsField.NetworkTools and <= SettingsField.DirectoryDomainsOffered)
        {
            // The admin families' rows (2026-10-15, the admin-tools plan): one dispatcher, SettingsMenu.Admin.cs.
            return await AdminEditAsync(field, saved, page, row, cancellationToken).ConfigureAwait(false);
        }

        if (field is SettingsField.TtsVoice or SettingsField.TtsVoice2
            && await TryPickVoiceAsync(field, saved, cancellationToken).ConfigureAwait(false) is { } pickedVoice)
        {
            return pickedVoice;
        }

        if (field == SettingsField.TtsVoicePreset)
        {
            return await PickVoicePresetAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.LlmReasoning)
        {
            return await PickReasoningAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.ClaudeCodePermissions)
        {
            return await PickClaudePermissionsAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.ClaudeCodeEffort)
        {
            return await PickClaudeEffortAsync(saved.ClaudeCodeEffort, cancellationToken).ConfigureAwait(false);
        }

        if (field is SettingsField.ClaudeCodeModel
            && await PickClaudeModelAsync(saved, cancellationToken).ConfigureAwait(false) is { } pickedModel)
        {
            // Null: Other… — the typed edit below, pre-filled with the saved name.
            return pickedModel;
        }

        if (field == SettingsField.AdvisorList)
        {
            return await EditAdvisorListAsync(cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.LlmServers)
        {
            // A change counts (a reconnect at the close) only when the server in use moved or its key did (2026-12-10, review #18).
            var before = ServerInUse();
            return await EditLlmServersAsync(cancellationToken).ConfigureAwait(false) && ServerInUse() != before;
        }

        if (field == SettingsField.LlmModel && ModelPickerRun is { } modelPicker)
        {
            // Enter opens /model's picker (2026-12-12, the user's ask: hardly anyone types a model id), (first listed) first; a pick saved
            // reconnects as the pane closes, as Server's does. /model <id> still takes one typed.
            return await modelPicker(cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.LlmUrl && ServerPickerRun is { } serverPicker)
        {
            // Enter opens /server's picker (2026-12-09, Item #6, the user's call) over the pane; a pick saved reconnects as the pane closes.
            return await serverPicker(cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.AdvisorContext)
        {
            return await PickAdvisorContextAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.AdvisorEmbedded)
        {
            return await PickAdvisorEmbeddedAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.HomeAssistantActionPolicy)
        {
            return await PickHomeAssistantPolicyAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.PrintActionPolicy)
        {
            return await PickPrintPolicyAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.PrintDefaultPrinter)
        {
            return await PickDefaultPrinterAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.PdfEngine)
        {
            return await PickPdfEngineAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.ImageEditMetadata)
        {
            return await PickImageEditMetadataAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.ImageEditMode)
        {
            return await PickImageEditModeAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.HomeAssistantTest)
        {
            return await TestHomeAssistantAsync(cancellationToken).ConfigureAwait(false);
        }

        if (field is SettingsField.AnthropicApiKey or SettingsField.OpenAIApiKey or SettingsField.GeminiApiKey or SettingsField.OpenRouterApiKey)
        {
            return await SetApiKeyAsync(field, page, row, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.HomeAssistantToken)
        {
            return await SetHomeAssistantTokenAsync(page, row, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.YouTubeApiKey)
        {
            return await SetPlainKeyAsync(field, YouTubeApiKeyPlainWarning, (d, stored) => d.YouTubeApiKey = stored, page, row, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.WebMetasearchBraveApiKey)
        {
            return await SetPlainKeyAsync(field, BraveApiKeyPlainWarning, (d, stored) => d.WebMetasearchBraveApiKey = stored, page, row, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.HuggingFaceApiKey)
        {
            return await SetPlainKeyAsync(field, HuggingFaceApiKeyPlainWarning, (d, stored) => d.HuggingFaceApiKey = stored, page, row, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.LlmCompactType)
        {
            return await PickCompactTypeAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.LlmToolCompactType)
        {
            return await PickToolCompactTypeAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.TtsSource)
        {
            return await PickTtsSourceAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.FileMentionFolderMode)
        {
            return await PickMentionFolderModeAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.FileBrowserMode)
        {
            return await PickFileBrowserModeAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.SkillCompactMode)
        {
            return await PickSkillCompactModeAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.ReflectionReasoning)
        {
            return await PickReflectionReasoningAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.ReflectionProfile)
        {
            return await PickReflectionProfileAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.ReflectionCooldownMode)
        {
            return await PickReflectionCooldownModeAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.ReflectionMode)
        {
            return await PickReflectionModeAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.ReflectionConfirmMode)
        {
            return await PickReflectionConfirmModeAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.WebBrowserMode)
        {
            return await PickBrowserModeAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.WebBrowserBotcheckWindow)
        {
            return await PickBotcheckWindowAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.BrowserPrivacy)
        {
            return await PickBrowserPrivacyAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.WebOpenLinksIn)
        {
            return await PickWebOpenLinksInAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.WebUiSignInMode)
        {
            return await PickWebSignInModeAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.WebBrowserNetworkMode)
        {
            return await PickNetworkModeAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.WebUiReach)
        {
            return await PickWebUiReachAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.ShellCommandPolicy)
        {
            return await PickCommandPolicyAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.ShellDefault)
        {
            return await PickShellAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.ShellCommandAllowed)
        {
            return await EditAllowedCommandsAsync(cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.ShellPoliceForbiddenStrings)
        {
            return await EditForbiddenStringsAsync(cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.ShellPoliceJurisdiction)
        {
            return await EditPoliceJurisdictionAsync(cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.ShellIsolationNetwork)
        {
            return await PickIsolationNetworkAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.ShellIsolationHosts)
        {
            return await EditIsolationHostsAsync(cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.ShellIsolationReadFolders)
        {
            return await EditReadFoldersAsync(cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.ShellCodeLanguages)
        {
            return await EditCodeLanguagesAsync(cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.ToolbarItems)
        {
            return await EditToolbarItemsAsync(cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.StatusBarItems)
        {
            return await EditStatusBarAsync(cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.SessionNamingMode)
        {
            return await PickSessionNamingModeAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.SessionShowName)
        {
            return await PickSessionShowNameAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.SessionTabTitle)
        {
            return await PickWordAsync(field, Sessions.SessionTabTitle.Names, SessionTabTitleLabel, saved.SessionTabTitle, (d, w) => d.SessionTabTitle = w, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.PrivatePictures)
        {
            return await PickWordAsync(field, Sessions.PrivatePictures.Names, PrivatePicturesLabel, saved.PrivatePictures, (d, w) => d.PrivatePictures = w, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.PrivateDeletes)
        {
            return await PickWordAsync(field, Sessions.PrivateDeletes.Names, PrivateDeletesLabel, saved.PrivateDeletes, (d, w) => d.PrivateDeletes = w, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.QueueMode)
        {
            return await PickQueueModeAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.QueueCancelMode)
        {
            return await PickQueueCancelModeAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field is SettingsField.TimerCommandPriority or SettingsField.TimerLoopPriority)
        {
            return await PickTimerPriorityAsync(field, saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.MonitorProfileSetup)
        {
            return await PickMonitorProfileSetupAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.YouTubeVoice)
        {
            return await PickYouTubeVoiceAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.YouTubeOpenLinksIn)
        {
            return await PickYouTubeOpenLinksInAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.VideoFilesPlayIn)
        {
            return await PickVideoFilesPlayInAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field is SettingsField.YouTubeSearchOrder or SettingsField.YouTubeSafeSearch)
        {
            return await PickYouTubeFilterAsync(field, saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.ShowPerformanceBar)
        {
            return await EditPerfBarAsync(cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.ShowHomeBar)
        {
            return await EditHomeBarAsync(own: false, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.BarOrder)
        {
            return await EditBarOrderAsync(cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.EmbeddedHfDownloadType)
        {
            return await PickEmbeddedHfDownloadTypeAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.BotChatLlmMode)
        {
            return await PickBotChatLlmModeAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.BotChatMultiEmbedded)
        {
            return await PickBotChatMultiEmbeddedAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.LlmReasoningEstimate)
        {
            return await PickReasoningEstimateAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.LlmMidTurnUsage)
        {
            return await PickMidTurnUsageAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.SttDestination)
        {
            return await PickSttDestinationAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field is SettingsField.TimerTone or SettingsField.RalphLoopStopTone or SettingsField.PlanGapStopTone or SettingsField.CodeAuditStopTone)
        {
            return await PickTimerToneAsync(saved, cancellationToken, field).ConfigureAwait(false);
        }

        if (field == SettingsField.RalphLoopReviewer)
        {
            return await PickRalphReviewerAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field is SettingsField.CameraShutter or SettingsField.CameraPreview or SettingsField.CameraResolution or SettingsField.CameraDevice or SettingsField.ScreenAsk)
        {
            return await PickCameraAsync(field, saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.BotChatImageMode)
        {
            return await PickBotChatImageModeAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.BotChatLimitedComfyWorkflows)
        {
            return await EditBotChatLimitedComfyAsync(cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.BotChatImg2ImgMode)
        {
            return await PickBotChatImg2ImgModeAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.BotChatLimitedSkills)
        {
            return await EditBotChatLimitedSkillsAsync(cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.BotChatLimitedTools)
        {
            return await EditBotChatLimitedToolsAsync(cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.BotChatMemoryMode)
        {
            return await PickBotChatMemoryModeAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.MemoryMode)
        {
            return await PickMemoryModeAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.UserLineStyle)
        {
            // The user line's style (2026-10-04): MemoryMode's picker shape, each row its hint.
            var names = UI.UserLineStyle.Names;
            var styles = new MenuPage(Crumb(QualifiedName(field)), names.Select(n => Markup.Escape(n.PadRight(8)) + Theme.DimMarkup(UI.UserLineStyle.Describe(n))).ToList(), PickKeys);
            if (await PickAsync(styles, Math.Max(0, Array.IndexOf(names, saved.UserLineStyle)), cancellationToken).ConfigureAwait(false) is not { } index)
            {
                return LeftAsIs();
            }

            if (string.Equals(names[index], saved.UserLineStyle, StringComparison.Ordinal))
            {
                return Unchanged();
            }

            string name = names[index];
            Apply(field, d => d.UserLineStyle = name);
            return true;
        }

        if (field == SettingsField.WelcomeSplash)
        {
            return await PickWelcomeSplashModeAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.HintsBar)
        {
            return await PickHintsBarAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.MenuMaxHeight)
        {
            return await PickMenuMaxHeightAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.WebSearchMethod)
        {
            return await PickSearchMethodAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.WebMetasearchEngines)
        {
            return await EditMetasearchEnginesAsync(cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.WebMetasearchSafeSearch)
        {
            return await PickMetasearchSafeSearchAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.Theme)
        {
            return await PickThemeRowAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.TranscriptThumbnails)
        {
            return await PickTranscriptThumbnailsAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.WorkingDirectory && _browseFolder is not null && _pane.Enabled)
        {
            return await PickWorkingDirectoryAsync(cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.ObsidianVault && _browseVault is not null && _pane.Enabled)
        {
            // The folder picker (2026-09-22): a vault is a folder, and its path is long to type; it opens on the vault saved (later that day).
            string? picked = await _browseVault(saved.ObsidianVault, cancellationToken).ConfigureAwait(false);
            return picked is not null ? TrySaveObsidianVault(picked) : LeftAsIs();
        }




        if (field == SettingsField.ComfyWorkflowsOffered)
        {
            return await EditComfyOfferedAsync(cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.ComfyTest)
        {
            return await TestComfyConnectionAsync(cancellationToken).ConfigureAwait(false);
        }






        if (await EditWriteFieldAsync(field, saved, cancellationToken).ConfigureAwait(false) is { } written)
        {
            return written;
        }

        if (field == SettingsField.SqliteMode)
        {
            return await PickSqliteModeAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.SqliteStatementsAllowed)
        {
            return await EditSqliteStatementsAsync(cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.CodeAuditFocus)
        {
            return await EditCodeAuditFocusAsync(cancellationToken).ConfigureAwait(false);
        }




        // The DuckDB tab's rows (2026-10-25), SQLite's twins.
        if (field == SettingsField.DuckDbMode)
        {
            return await PickDuckDbModeAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.DuckDbStatementsAllowed)
        {
            return await EditDuckDbStatementsAsync(cancellationToken).ConfigureAwait(false);
        }














        if (field == SettingsField.DockerServerContainers)
        {
            return await EditDockerServerContainersAsync(cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.DockerServerMatchWords)
        {
            return await EditDockerServerWordsAsync(cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.ShoppingList)
        {
            // The list lives in the profile's shopping.db: nothing here saves (2026-10-11).
            await ManageShoppingListAsync(cancellationToken).ConfigureAwait(false);
            return false;
        }

        if (field == SettingsField.ShoppingStores)
        {
            // The stores live in the profile's shopping.db, not in the settings: nothing here saves (2026-10-11).
            await ManageShoppingStoresAsync(cancellationToken).ConfigureAwait(false);
            return false;
        }







        if (field == SettingsField.SttPushToTalkKey)
        {
            return await PickPushToTalkAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.SttWhisperModel)
        {
            return await PickWhisperModelAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        if (field == SettingsField.SttVoskModel)
        {
            return await PickVoskModelAsync(saved, cancellationToken).ConfigureAwait(false);
        }

        bool allowEmpty = field is SettingsField.LlmUrl or SettingsField.LlmModel or SettingsField.TtsHttpUrl or SettingsField.TtsVoice2 or SettingsField.WorkingDirectory or SettingsField.WebBrowserPath or SettingsField.WebSearxngUrl or SettingsField.WebBrowserHomePage or SettingsField.DraftEditor or SettingsField.CodeEditor or SettingsField.ImageEditor or SettingsField.GitLibEmail or SettingsField.GitLibName or SettingsField.ObsidianVault or SettingsField.ComfyUrl or SettingsField.ClaudeCodeExecutable or SettingsField.ClaudeCodeModel
            or SettingsField.OpenAIApiOrganization or SettingsField.OpenAIApiProject
            or SettingsField.HomeAssistantUrl or SettingsField.HomeAssistantAssistAgent or SettingsField.DockerEnginePipe or SettingsField.ImageEditOutputFolder
            or SettingsField.YouTubeRegion or SettingsField.YouTubeLanguage
            or SettingsField.WebUiHttpsAddress;   // blank is auto (2026-11-01, the webui-https review's P5-3)
        var result = await EditTextAsync(field, page, row, EditableValue(field, saved), allowEmpty, cancellationToken).ConfigureAwait(false);
        if (result is not InputResult.Submitted submitted)
        {
            return LeftAsIs();
        }

        string text = submitted.Text.Trim();
        switch (field)
        {
            case SettingsField.LlmRequestTimeoutSeconds:
            case SettingsField.LlmTurnTimeoutSeconds:
                bool isRequest = field == SettingsField.LlmRequestTimeoutSeconds;
                if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds)
                    || double.IsNaN(seconds) || seconds <= 0 || seconds > (isRequest ? Llm.LlmTimeouts.MaxRequestSeconds : Llm.LlmTimeouts.MaxTurnSeconds))
                {
                    Sink.Error($"{FieldName(field)} {(isRequest ? LlmRequestTimeoutRangeError : LlmTurnTimeoutRangeError)}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => { if (isRequest) d.LlmRequestTimeoutSeconds = seconds; else d.LlmTurnTimeoutSeconds = seconds; });
                return true;

            case SettingsField.LlmContextLength:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int tokens) || tokens < 0)
                {
                    Sink.Error($"{FieldName(field)} {ContextLengthRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.LlmContextLength = tokens);
                return true;

            case SettingsField.LlmCompactKeepRecent:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int keep) || keep < 0 || keep > Llm.ConversationHistory.DefaultMaxTurns)
                {
                    Sink.Error($"{FieldName(field)} {LlmCompactKeepRecentRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.LlmCompactKeepRecent = keep);
                return true;

            case SettingsField.LlmPictureKeep:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pictureKeep) || pictureKeep < AppSettingsData.MinLlmPictureKeep || pictureKeep > AppSettingsData.MaxLlmPictureKeep)
                {
                    Sink.Error($"{FieldName(field)} {LlmPictureKeepRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.LlmPictureKeep = pictureKeep);
                return true;

            case SettingsField.LlmPictureMegabytes:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pictureMegabytes) || pictureMegabytes < AppSettingsData.MinLlmPictureMegabytes || pictureMegabytes > AppSettingsData.MaxLlmPictureMegabytes)
                {
                    Sink.Error($"{FieldName(field)} {LlmPictureMegabytesRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.LlmPictureMegabytes = pictureMegabytes);
                return true;

            case SettingsField.ReflectionWindow:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int window) || window < AppSettingsData.MinReflectionWindow || window > AppSettingsData.MaxReflectionWindow)
                {
                    Sink.Error($"{FieldName(field)} {ReflectionWindowRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.ReflectionWindow = window);
                return true;

            case SettingsField.ReflectionMinToolCalls:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int calls) || calls < AppSettingsData.MinReflectionMinToolCalls || calls > AppSettingsData.MaxReflectionMinToolCalls)
                {
                    Sink.Error($"{FieldName(field)} {ReflectionMinToolCallsRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.ReflectionMinToolCalls = calls);
                return true;

            case SettingsField.ReflectionMaxRequests:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int requests) || requests < AppSettingsData.MinReflectionMaxRequests || requests > AppSettingsData.MaxReflectionMaxRequests)
                {
                    Sink.Error($"{FieldName(field)} {ReflectionMaxRequestsRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.ReflectionMaxRequests = requests);
                return true;

            case SettingsField.ReflectionCooldownMinutes:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int minutes) || minutes < AppSettingsData.MinReflectionCooldownMinutes || minutes > AppSettingsData.MaxReflectionCooldownMinutes)
                {
                    Sink.Error($"{FieldName(field)} {ReflectionCooldownMinutesRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.ReflectionCooldownMinutes = minutes);
                return true;

            case SettingsField.EmbeddedIdleUnloadMinutes:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int idle) || idle < AppSettingsData.MinEmbeddedIdleUnloadMinutes || idle > AppSettingsData.MaxEmbeddedIdleUnloadMinutes)
                {
                    Sink.Error($"{FieldName(field)} {EmbeddedIdleUnloadMinutesRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.EmbeddedIdleUnloadMinutes = idle);
                return true;

            case SettingsField.BotChatNonTtsDelaySeconds:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pause) || pause < AppSettingsData.MinBotChatNonTtsDelaySeconds || pause > AppSettingsData.MaxBotChatNonTtsDelaySeconds)
                {
                    Sink.Error($"{FieldName(field)} {BotChatNonTtsDelayRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.BotChatNonTtsDelaySeconds = pause);
                return true;

            case SettingsField.BotChatMaxTurns:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int maxTurns) || maxTurns < AppSettingsData.MinBotChatMaxTurns || maxTurns > AppSettingsData.MaxBotChatMaxTurns)
                {
                    Sink.Error($"{FieldName(field)} {BotChatMaxTurnsRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.BotChatMaxTurns = maxTurns);
                return true;

            case SettingsField.LlmAutoCompactPercent:
                if (!AutoCompactShare.TryParse(text, out int share))   // off, 0 or 50–99 (2026-12-09, Item #22)
                {
                    Sink.Error(AutoCompactRangeError(saved));
                    return false;
                }

                Apply(field, d => d.LlmAutoCompactPercent = share);
                return true;

            case SettingsField.LlmMaxTurns:
                int cap = 0;
                if (!string.Equals(text.Trim(), LlmMaxTurnsAutoLabel, StringComparison.OrdinalIgnoreCase)
                    && (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out cap) || cap < 0 || cap > LlmMaxTurnsLimit))
                {
                    Sink.Error($"{FieldName(field)} {LlmMaxTurnsRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.LlmMaxTurns = cap);
                return true;

            case SettingsField.LlmMaxToolIterations:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int rounds) || rounds < AppSettingsData.MinToolIterations || rounds > AppSettingsData.MaxToolIterationsCap)
                {
                    Sink.Error($"{FieldName(field)} {MaxToolIterationsRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.LlmMaxToolIterations = rounds);
                return true;

            case SettingsField.PlanGapPasses:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int passes) || passes < AppSettingsData.MinPlanGapPasses || passes > AppSettingsData.MaxPlanGapPasses)
                {
                    Sink.Error($"{FieldName(field)} {PlanGapPassesRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.PlanGapPasses = passes);
                return true;

            case SettingsField.RalphLoopCheckpoint or SettingsField.RalphLoopPasses or SettingsField.RalphLoopPassesPerStep or SettingsField.RalphLoopCheckTimeoutSeconds or SettingsField.RalphLoopTokenBudget:
            {
                // The Ralph loop's five typed rows (2026-10-18): one shape, each its range and its wording.
                var (min, max, error) = field switch
                {
                    SettingsField.RalphLoopCheckpoint => (AppSettingsData.MinRalphLoopCheckpoint, AppSettingsData.MaxRalphLoopCheckpoint, RalphLoopCheckpointRangeError),
                    SettingsField.RalphLoopPasses => (AppSettingsData.MinRalphLoopPasses, AppSettingsData.MaxRalphLoopPasses, RalphLoopPassesRangeError),
                    SettingsField.RalphLoopPassesPerStep => (AppSettingsData.MinRalphLoopPassesPerStep, AppSettingsData.MaxRalphLoopPassesPerStep, RalphLoopPassesPerStepRangeError),
                    SettingsField.RalphLoopCheckTimeoutSeconds => (AppSettingsData.MinRalphLoopCheckTimeoutSeconds, AppSettingsData.MaxRalphLoopCheckTimeoutSeconds, RalphLoopCheckTimeoutRangeError),
                    _ => (AppSettingsData.MinRalphLoopTokenBudget, AppSettingsData.MaxRalphLoopTokenBudget, RalphLoopTokenBudgetRangeError),
                };
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int ralph) || ralph < min || ralph > max)
                {
                    Sink.Error($"{FieldName(field)} {error}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, field switch
                {
                    SettingsField.RalphLoopCheckpoint => (Action<AppSettingsData>)(d => d.RalphLoopCheckpoint = ralph),
                    SettingsField.RalphLoopPasses => d => d.RalphLoopPasses = ralph,
                    SettingsField.RalphLoopPassesPerStep => d => d.RalphLoopPassesPerStep = ralph,
                    SettingsField.RalphLoopCheckTimeoutSeconds => d => d.RalphLoopCheckTimeoutSeconds = ralph,
                    _ => d => d.RalphLoopTokenBudget = ralph,
                });
                return true;
            }

            case SettingsField.PlanSizeLimit:
                // Typed with or without its commas (2026-12-08): the row shows "20,000 characters".
                if (!int.TryParse(text.Replace(" characters", "", StringComparison.OrdinalIgnoreCase).Trim(), NumberStyles.Integer | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out int planSize)
                    || planSize < AppSettingsData.MinPlanSizeLimit || planSize > AppSettingsData.MaxPlanSizeLimit)
                {
                    Sink.Error($"{FieldName(field)} {PlanSizeLimitRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.PlanSizeLimit = planSize);
                return true;

            case SettingsField.PlanGapCleanPasses:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int clean) || clean < AppSettingsData.MinPlanGapCleanPasses || clean > AppSettingsData.MaxPlanGapCleanPasses)
                {
                    Sink.Error($"{FieldName(field)} {PlanGapCleanPassesRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.PlanGapCleanPasses = clean);
                return true;

            case SettingsField.CodeAuditPasses:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int auditPasses) || auditPasses < AppSettingsData.MinCodeAuditPasses || auditPasses > AppSettingsData.MaxCodeAuditPasses)
                {
                    Sink.Error($"{FieldName(field)} {CodeAuditPassesRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.CodeAuditPasses = auditPasses);
                return true;

            case SettingsField.CodeAuditCleanPasses:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int auditClean) || auditClean < AppSettingsData.MinCodeAuditCleanPasses || auditClean > AppSettingsData.MaxCodeAuditCleanPasses)
                {
                    Sink.Error($"{FieldName(field)} {CodeAuditCleanPassesRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.CodeAuditCleanPasses = auditClean);
                return true;

            case SettingsField.CodeAuditPassToolCalls:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int auditCalls) || auditCalls < AppSettingsData.MinCodeAuditPassToolCalls || auditCalls > AppSettingsData.MaxCodeAuditPassToolCalls)
                {
                    Sink.Error($"{FieldName(field)} {CodeAuditPassToolCallsRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.CodeAuditPassToolCalls = auditCalls);
                return true;

            case SettingsField.WebUiPort:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int port) || port < AppSettingsData.MinWebUiPort || port > AppSettingsData.MaxWebUiPort)
                {
                    Sink.Error($"{FieldName(field)} {WebUiPortRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.WebUiPort = port);
                return true;

            case SettingsField.FileTreeMaxLength:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int treeLength) || treeLength < WorkingDirectory.MinTreeLength || treeLength > WorkingDirectory.MaxTreeLength)
                {
                    Sink.Error($"{FieldName(field)} {TreeMaxLengthRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.FileTreeMaxLength = treeLength);
                return true;

            case SettingsField.PastePreviewLines:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int previewLines) || previewLines < 0 || previewLines > PasteBlocks.MaxPreviewLines)
                {
                    Sink.Error($"{FieldName(field)} {PastePreviewLinesRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.PastePreviewLines = previewLines);
                return true;

            case SettingsField.ToolCollapseCount:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int collapse) || collapse < AppSettingsData.MinToolCollapseCount || collapse > AppSettingsData.MaxToolCollapseCount)
                {
                    Sink.Error($"{FieldName(field)} {ToolCollapseCountRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.ToolCollapseCount = collapse);
                return true;

            case SettingsField.CodeCollapseCount:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int codeCollapse) || codeCollapse < AppSettingsData.MinCodeCollapseCount || codeCollapse > AppSettingsData.MaxCodeCollapseCount)
                {
                    Sink.Error($"{FieldName(field)} {CodeCollapseCountRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.CodeCollapseCount = codeCollapse);
                return true;

            case SettingsField.DiffMaxLines:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int diffRows) || diffRows < AppSettingsData.MinDiffMaxLines || diffRows > AppSettingsData.MaxDiffMaxLines)
                {
                    Sink.Error($"{FieldName(field)} {DiffMaxLinesRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.DiffMaxLines = diffRows);
                return true;

            case SettingsField.DiffCollapseCount:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int diffKeep) || diffKeep < AppSettingsData.MinDiffCollapseCount || diffKeep > AppSettingsData.MaxDiffCollapseCount)
                {
                    Sink.Error($"{FieldName(field)} {DiffCollapseCountRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.DiffCollapseCount = diffKeep);
                return true;

            case SettingsField.WebSearchMaxResults:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int hits) || hits < AppSettingsData.MinWebSearchMaxResults || hits > AppSettingsData.MaxWebSearchMaxResults)
                {
                    Sink.Error($"{FieldName(field)} {WebSearchMaxResultsRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.WebSearchMaxResults = hits);
                return true;

            case SettingsField.EventLogMaxEvents:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int events) || events < AppSettingsData.MinEventLogMaxEvents || events > AppSettingsData.MaxEventLogMaxEvents)
                {
                    Sink.Error($"{FieldName(field)} {EventLogMaxEventsRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.EventLogMaxEvents = events);
                return true;

            case SettingsField.EventLogScanLimit:
                if (!int.TryParse(text, NumberStyles.Integer | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out int scan) || scan < AppSettingsData.MinEventLogScanLimit || scan > AppSettingsData.MaxEventLogScanLimit)
                {
                    Sink.Error($"{FieldName(field)} {EventLogScanLimitRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.EventLogScanLimit = scan);
                return true;

            case SettingsField.YouTubeSearchMaxResults:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int videos) || videos < AppSettingsData.MinYouTubeSearchMaxResults || videos > AppSettingsData.MaxYouTubeSearchMaxResults)
                {
                    Sink.Error($"{FieldName(field)} {YouTubeSearchMaxResultsRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.YouTubeSearchMaxResults = videos);
                return true;

            case SettingsField.WebDownloadMaxMegabytes:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int megabytes) || megabytes < AppSettingsData.MinWebDownloadMaxMegabytes || megabytes > AppSettingsData.MaxWebDownloadMaxMegabytes)
                {
                    Sink.Error($"{FieldName(field)} {WebDownloadMaxMegabytesRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.WebDownloadMaxMegabytes = megabytes);
                return true;

            case SettingsField.FileCheckpointKeepDays:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int keepDays) || keepDays < AppSettingsData.MinFileCheckpointKeepDays || keepDays > AppSettingsData.MaxFileCheckpointKeepDays)
                {
                    Sink.Error($"{FieldName(field)} {FileCheckpointKeepDaysRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.FileCheckpointKeepDays = keepDays);
                return true;

            case SettingsField.FileCheckpointMaxMegabytes:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int checkpointMegabytes) || checkpointMegabytes < AppSettingsData.MinFileCheckpointMaxMegabytes || checkpointMegabytes > AppSettingsData.MaxFileCheckpointMaxMegabytes)
                {
                    Sink.Error($"{FieldName(field)} {FileCheckpointMaxMegabytesRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.FileCheckpointMaxMegabytes = checkpointMegabytes);
                return true;

            case SettingsField.FileCheckpointLargestFileMegabytes:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int largestMegabytes) || largestMegabytes < AppSettingsData.MinFileCheckpointLargestFileMegabytes || largestMegabytes > AppSettingsData.MaxFileCheckpointLargestFileMegabytes)
                {
                    Sink.Error($"{FieldName(field)} {FileCheckpointLargestFileMegabytesRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.FileCheckpointLargestFileMegabytes = largestMegabytes);
                return true;

            case SettingsField.GitLibDiffMaxLines:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int diffLines) || diffLines < AppSettingsData.MinGitLibDiffMaxLines || diffLines > AppSettingsData.MaxGitLibDiffMaxLines)
                {
                    Sink.Error($"{FieldName(field)} {GitLibDiffMaxLinesRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.GitLibDiffMaxLines = diffLines);
                return true;

            case SettingsField.GitLibLogMaxCommits:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int logCommits) || logCommits < AppSettingsData.MinGitLibLogMaxCommits || logCommits > AppSettingsData.MaxGitLibLogMaxCommits)
                {
                    Sink.Error($"{FieldName(field)} {GitLibLogMaxCommitsRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.GitLibLogMaxCommits = logCommits);
                return true;

            case SettingsField.SqlQueryMaxRows:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int sqlRows) || sqlRows < AppSettingsData.MinSqlQueryMaxRows || sqlRows > AppSettingsData.MaxSqlQueryMaxRows)
                {
                    Sink.Error($"{FieldName(field)} {SqlQueryMaxRowsRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.SqlQueryMaxRows = sqlRows);
                return true;

            case SettingsField.SqlQueryTimeoutSeconds:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int sqlTimeout) || sqlTimeout < AppSettingsData.MinSqlQueryTimeoutSeconds || sqlTimeout > AppSettingsData.MaxSqlQueryTimeoutSeconds)
                {
                    Sink.Error($"{FieldName(field)} {SqlQueryTimeoutRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.SqlQueryTimeoutSeconds = sqlTimeout);
                return true;

            case SettingsField.QueryResultMaxChars:
                if (!int.TryParse(text, NumberStyles.Integer | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out int queryChars) || queryChars < AppSettingsData.MinQueryResultMaxChars || queryChars > AppSettingsData.MaxQueryResultMaxChars)
                {
                    Sink.Error($"{FieldName(field)} {QueryResultMaxCharsRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.QueryResultMaxChars = queryChars);
                return true;

            case SettingsField.OracleQueryMaxRows:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int oracleRows) || oracleRows < AppSettingsData.MinSqlQueryMaxRows || oracleRows > AppSettingsData.MaxSqlQueryMaxRows)
                {
                    Sink.Error($"{FieldName(field)} {SqlQueryMaxRowsRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.OracleQueryMaxRows = oracleRows);
                return true;

            case SettingsField.OracleQueryTimeoutSeconds:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int oracleTimeout) || oracleTimeout < AppSettingsData.MinSqlQueryTimeoutSeconds || oracleTimeout > AppSettingsData.MaxSqlQueryTimeoutSeconds)
                {
                    Sink.Error($"{FieldName(field)} {SqlQueryTimeoutRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.OracleQueryTimeoutSeconds = oracleTimeout);
                return true;

            case SettingsField.MySqlQueryMaxRows:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int mysqlRows) || mysqlRows < AppSettingsData.MinSqlQueryMaxRows || mysqlRows > AppSettingsData.MaxSqlQueryMaxRows)
                {
                    Sink.Error($"{FieldName(field)} {SqlQueryMaxRowsRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.MySqlQueryMaxRows = mysqlRows);
                return true;

            case SettingsField.MySqlQueryTimeoutSeconds:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int mysqlTimeout) || mysqlTimeout < AppSettingsData.MinSqlQueryTimeoutSeconds || mysqlTimeout > AppSettingsData.MaxSqlQueryTimeoutSeconds)
                {
                    Sink.Error($"{FieldName(field)} {SqlQueryTimeoutRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.MySqlQueryTimeoutSeconds = mysqlTimeout);
                return true;

            case SettingsField.SqliteQueryMaxRows:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int sqliteRows) || sqliteRows < AppSettingsData.MinSqlQueryMaxRows || sqliteRows > AppSettingsData.MaxSqlQueryMaxRows)
                {
                    Sink.Error($"{FieldName(field)} {SqlQueryMaxRowsRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.SqliteQueryMaxRows = sqliteRows);
                return true;

            case SettingsField.SqliteQueryTimeoutSeconds:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int sqliteTimeout) || sqliteTimeout < AppSettingsData.MinSqlQueryTimeoutSeconds || sqliteTimeout > AppSettingsData.MaxSqlQueryTimeoutSeconds)
                {
                    Sink.Error($"{FieldName(field)} {SqlQueryTimeoutRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.SqliteQueryTimeoutSeconds = sqliteTimeout);
                return true;

            case SettingsField.DuckDbQueryMaxRows:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int duckDbRows) || duckDbRows < AppSettingsData.MinSqlQueryMaxRows || duckDbRows > AppSettingsData.MaxSqlQueryMaxRows)
                {
                    Sink.Error($"{FieldName(field)} {SqlQueryMaxRowsRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.DuckDbQueryMaxRows = duckDbRows);
                return true;

            case SettingsField.DuckDbQueryTimeoutSeconds:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int duckDbTimeout) || duckDbTimeout < AppSettingsData.MinSqlQueryTimeoutSeconds || duckDbTimeout > AppSettingsData.MaxSqlQueryTimeoutSeconds)
                {
                    Sink.Error($"{FieldName(field)} {SqlQueryTimeoutRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.DuckDbQueryTimeoutSeconds = duckDbTimeout);
                return true;

            case SettingsField.PostgresQueryMaxRows:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int postgresRows) || postgresRows < AppSettingsData.MinSqlQueryMaxRows || postgresRows > AppSettingsData.MaxSqlQueryMaxRows)
                {
                    Sink.Error($"{FieldName(field)} {SqlQueryMaxRowsRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.PostgresQueryMaxRows = postgresRows);
                return true;

            case SettingsField.PostgresQueryTimeoutSeconds:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int postgresTimeout) || postgresTimeout < AppSettingsData.MinSqlQueryTimeoutSeconds || postgresTimeout > AppSettingsData.MaxSqlQueryTimeoutSeconds)
                {
                    Sink.Error($"{FieldName(field)} {SqlQueryTimeoutRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.PostgresQueryTimeoutSeconds = postgresTimeout);
                return true;

            case SettingsField.ComfyTimeoutSeconds:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int comfyTimeout) || comfyTimeout < AppSettingsData.MinComfyTimeoutSeconds || comfyTimeout > AppSettingsData.MaxComfyTimeoutSeconds)
                {
                    Sink.Error($"{FieldName(field)} {ComfyTimeoutRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.ComfyTimeoutSeconds = comfyTimeout);
                return true;

            case SettingsField.ComfyMaxPicturesPerCall:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int comfyPictures) || comfyPictures < AppSettingsData.MinComfyMaxPicturesPerCall || comfyPictures > AppSettingsData.MaxComfyMaxPicturesPerCall)
                {
                    Sink.Error($"{FieldName(field)} {ComfyMaxPicturesRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.ComfyMaxPicturesPerCall = comfyPictures);
                return true;

            case SettingsField.ShellTimeoutSeconds:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int shellTimeout) || shellTimeout < AppSettingsData.MinShellTimeoutSeconds || shellTimeout > AppSettingsData.MaxShellTimeoutSeconds)
                {
                    Sink.Error($"{FieldName(field)} {ShellTimeoutSecondsRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.ShellTimeoutSeconds = shellTimeout);
                return true;

            case SettingsField.ShellForegroundCapSeconds:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int shellCap) || shellCap < AppSettingsData.MinShellForegroundCapSeconds || shellCap > AppSettingsData.MaxShellForegroundCapSeconds)
                {
                    Sink.Error($"{FieldName(field)} {ShellForegroundCapSecondsRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.ShellForegroundCapSeconds = shellCap);
                return true;

            case SettingsField.ShellOutputMaxChars:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int shellChars) || shellChars < AppSettingsData.MinShellOutputMaxChars || shellChars > AppSettingsData.MaxShellOutputMaxChars)
                {
                    Sink.Error($"{FieldName(field)} {ShellOutputMaxCharsRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.ShellOutputMaxChars = shellChars);
                return true;

            case SettingsField.ShellCodeTimeoutSeconds:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int codeTimeout) || codeTimeout < AppSettingsData.MinShellCodeTimeoutSeconds || codeTimeout > AppSettingsData.MaxShellCodeTimeoutSeconds)
                {
                    Sink.Error($"{FieldName(field)} {ShellCodeTimeoutSecondsRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.ShellCodeTimeoutSeconds = codeTimeout);
                return true;

            case SettingsField.FileViewImageMaxPerCall:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pictures) || pictures < AppSettingsData.MinViewImageMaxPerCall || pictures > AppSettingsData.MaxViewImageMaxPerCall)
                {
                    Sink.Error($"{FieldName(field)} {ViewImageMaxPerCallRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.FileViewImageMaxPerCall = pictures);
                return true;

            case SettingsField.FileSearchMaxResults:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int searchRows) || searchRows < AppSettingsData.MinFileSearchMaxResults || searchRows > AppSettingsData.MaxFileSearchMaxResults)
                {
                    Sink.Error($"{FieldName(field)} {FileSearchMaxResultsRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.FileSearchMaxResults = searchRows);
                return true;

            case SettingsField.ImageEditQuality:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int imageQuality) || imageQuality < AppSettingsData.MinImageEditQuality || imageQuality > AppSettingsData.MaxImageEditQuality)
                {
                    Sink.Error($"{FieldName(field)} {ImageEditQualityRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.ImageEditQuality = imageQuality);
                return true;

            case SettingsField.McpConnectTimeoutSeconds:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int mcpSeconds) || mcpSeconds < AppSettingsData.MinMcpConnectTimeout || mcpSeconds > AppSettingsData.MaxMcpConnectTimeout)
                {
                    Sink.Error($"{FieldName(field)} {McpConnectTimeoutRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.McpConnectTimeoutSeconds = mcpSeconds);
                return true;

            case SettingsField.SessionRetentionDays:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int days) || days < AppSettingsData.MinSessionRetentionDays || days > AppSettingsData.MaxSessionRetentionDays)
                {
                    Sink.Error($"{FieldName(field)} {SessionRetentionDaysRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.SessionRetentionDays = days);
                return true;

            case SettingsField.SessionSearchMaxResults:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int sessionHits) || sessionHits < AppSettingsData.MinSessionSearchMaxResults || sessionHits > AppSettingsData.MaxSessionSearchMaxResults)
                {
                    Sink.Error($"{FieldName(field)} {SessionSearchMaxResultsRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.SessionSearchMaxResults = sessionHits);
                return true;

            case SettingsField.CameraWatchSeconds:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int watchSeconds) || watchSeconds < AppSettingsData.MinCameraWatchSeconds || watchSeconds > AppSettingsData.MaxCameraWatchSeconds)
                {
                    Sink.Error($"{FieldName(field)} {CameraWatchSecondsRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.CameraWatchSeconds = watchSeconds);
                return true;

            case SettingsField.CameraWatchThreshold:
                if (!int.TryParse(text.TrimEnd('%', ' '), NumberStyles.Integer, CultureInfo.InvariantCulture, out int watchThreshold) || watchThreshold < AppSettingsData.MinCameraWatchThreshold || watchThreshold > AppSettingsData.MaxCameraWatchThreshold)
                {
                    Sink.Error($"{FieldName(field)} {CameraWatchThresholdRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.CameraWatchThreshold = watchThreshold);
                return true;

            case SettingsField.CameraWatchMinGapSeconds:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int watchGap) || watchGap < AppSettingsData.MinCameraWatchMinGapSeconds || watchGap > AppSettingsData.MaxCameraWatchMinGapSeconds)
                {
                    Sink.Error($"{FieldName(field)} {CameraWatchMinGapRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.CameraWatchMinGapSeconds = watchGap);
                return true;

            case SettingsField.AskMaxQuestions:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int questions) || questions < AppSettingsData.MinAskMaxQuestions || questions > AppSettingsData.MaxAskMaxQuestions)
                {
                    Sink.Error($"{FieldName(field)} {AskMaxQuestionsRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.AskMaxQuestions = questions);
                return true;

            case SettingsField.AskMaxChoices:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int choices) || choices < AppSettingsData.MinAskMaxChoices || choices > AppSettingsData.MaxAskMaxChoices)
                {
                    Sink.Error($"{FieldName(field)} {AskMaxChoicesRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.AskMaxChoices = choices);
                return true;

            case SettingsField.WebBrowserPath:
                if (text.Length > 0 && !File.Exists(text))
                {
                    Sink.Error($"{FieldName(field)} {BrowserPathError}; keeping {FieldValue(field, saved, _settings.ProfileDirectory, _locateBrowser(""))}.");
                    return false;
                }

                Apply(field, d => d.WebBrowserPath = text.Length == 0 ? "" : Path.GetFullPath(text));
                return true;

            case SettingsField.ClaudeCodeExecutable:
                text = text.Trim('"');
                if (text.Length > 0 && !File.Exists(text))
                {
                    Sink.Error($"{FieldName(field)} {ClaudeExecutableError}; keeping {FieldValue(field, saved, _settings.ProfileDirectory)}.");
                    return false;
                }

                Apply(field, d => d.ClaudeCodeExecutable = text.Length == 0 ? "" : Path.GetFullPath(text));
                return true;

            case SettingsField.ClaudeCodeModel:
                // An alias or a full name: whatever the CLI takes, checked by the CLI at the next /claude.
                Apply(field, d => d.ClaudeCodeModel = text);
                return true;

            case SettingsField.AdvisorCallsPerTurn:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int advisorCallsCap) || advisorCallsCap < AppSettingsData.MinAdvisorCallsPerTurn || advisorCallsCap > AppSettingsData.MaxAdvisorCallsPerTurn)
                {
                    Sink.Error($"{FieldName(field)} {AdvisorCallsRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.AdvisorCallsPerTurn = advisorCallsCap);
                return true;

            case SettingsField.AdvisorMaxToolIterations:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int advisorRounds) || advisorRounds < 0 || advisorRounds > AppSettingsData.MaxAdvisorToolIterations)
                {
                    Sink.Error($"{FieldName(field)} {AdvisorIterationsRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.AdvisorMaxToolIterations = advisorRounds);
                return true;

            case SettingsField.AdvisorThreadPairs:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int advisorPairs) || advisorPairs < AppSettingsData.MinAdvisorThreadPairs || advisorPairs > AppSettingsData.MaxAdvisorThreadPairs)
                {
                    Sink.Error($"{FieldName(field)} {AdvisorPairsRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.AdvisorThreadPairs = advisorPairs);
                return true;

            case SettingsField.EmbeddedContextSize:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int embeddedContext) || !NeonSidekick.EmbeddedLlm.EmbeddedContextSize.IsValid(embeddedContext))
                {
                    Sink.Error($"{FieldName(field)} {NeonSidekick.EmbeddedLlm.EmbeddedContextSize.Error}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.EmbeddedContextSize = embeddedContext);
                return true;

            case SettingsField.EmbeddedGpuLayers:
                if (NeonSidekick.EmbeddedLlm.EmbeddedGpuLayers.Normalize(text) is not { } layers)
                {
                    Sink.Error($"{FieldName(field)} {NeonSidekick.EmbeddedLlm.EmbeddedGpuLayers.Error}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.EmbeddedGpuLayers = layers);
                return true;

            case SettingsField.EmbeddedVramBudget:
                if (NeonSidekick.EmbeddedLlm.EmbeddedVramBudget.Parse(text) is not { } budget)
                {
                    Sink.Error($"{FieldName(field)} {NeonSidekick.EmbeddedLlm.EmbeddedVramBudget.Error}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                if (budget == NeonSidekick.EmbeddedLlm.EmbeddedVramBudget.Fit)
                {
                    // Picking fit, again or anew (2026-12-11, plan Item #3): a fresh measure, the saved budgets and contexts forgotten.
                    EmbeddedLlm?.FitMemory?.ForgetAll();
                }

                Apply(field, d => d.EmbeddedVramBudget = budget);
                return true;

            case SettingsField.AnthropicApiMaxTokens:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int claudeMax) || claudeMax < AppSettingsData.MinAnthropicApiMaxTokens || claudeMax > AppSettingsData.MaxAnthropicApiMaxTokens)
                {
                    Sink.Error($"{FieldName(field)} {AnthropicApiMaxTokensRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.AnthropicApiMaxTokens = claudeMax);
                return true;

            case SettingsField.OpenAIApiMaxTokens:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int openAIMax)
                    || (openAIMax != 0 && (openAIMax < AppSettingsData.MinOpenAIApiMaxTokens || openAIMax > AppSettingsData.MaxOpenAIApiMaxTokens)))
                {
                    Sink.Error($"{FieldName(field)} {OpenAIApiMaxTokensRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.OpenAIApiMaxTokens = openAIMax);
                return true;

            case SettingsField.OpenAIApiOrganization:
                Apply(field, d => d.OpenAIApiOrganization = text);
                return true;

            case SettingsField.OpenAIApiProject:
                Apply(field, d => d.OpenAIApiProject = text);
                return true;

            case SettingsField.WebSearxngUrl:
                if (text.Length > 0 && !(Uri.TryCreate(text, UriKind.Absolute, out var searxng) && Web.WebFetcher.IsHttp(searxng)))
                {
                    Sink.Error($"{FieldName(field)} {SearxngUrlError}; keeping {FieldValue(field, saved, _settings.ProfileDirectory)}.");
                    return false;
                }

                Apply(field, d => d.WebSearxngUrl = text);
                return true;

            case SettingsField.WebBrowserHomePage:
                if (text.Length > 0 && Viewer.BrowserAddress.Home(text) is null)
                {
                    Sink.Error($"{FieldName(field)} {HomePageError}; keeping {FieldValue(field, saved, _settings.ProfileDirectory)}.");
                    return false;
                }

                Apply(field, d => d.WebBrowserHomePage = text);
                return true;

            case SettingsField.HomeAssistantUrl:
                if (text.Length > 0 && !(Uri.TryCreate(text, UriKind.Absolute, out var home) && Web.WebFetcher.IsHttp(home)))
                {
                    Sink.Error($"{FieldName(field)} {HomeAssistantUrlError}; keeping {FieldValue(field, saved, _settings.ProfileDirectory)}.");
                    return false;
                }

                Apply(field, d => d.HomeAssistantUrl = text);
                return true;

            case SettingsField.HomeAssistantAssistAgent:
                Apply(field, d => d.HomeAssistantAssistAgent = text);
                return true;

            case SettingsField.WebUiHttpsAddress:
                // auto, off, or an https://host[:port] (2026-10-31); the address kept as the links use it, the words lowercased; blank is auto
                // (2026-11-01, the review's P5-3), and a refusal reads as every other field's (P5-6).
                if (text.Length > 0 && !NeonSidekick.WebUi.WebUiHttpsSetting.IsValid(text))
                {
                    Sink.Error($"{FieldName(field)} {WebUiHttpsAddressError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                string https = text.Length == 0 ? NeonSidekick.WebUi.WebUiHttpsSetting.Auto : NeonSidekick.WebUi.WebUiHttpsSetting.Address(text) ?? text.ToLowerInvariant();
                Apply(field, d => d.WebUiHttpsAddress = https);
                return true;

            case SettingsField.YouTubeRegion:
            case SettingsField.YouTubeLanguage:
                bool isRegion = field == SettingsField.YouTubeRegion;
                if ((isRegion ? YouTube.YouTubeSearchFilters.NormalizeRegion(text) : YouTube.YouTubeSearchFilters.NormalizeLanguage(text)) is not { } code)
                {
                    Sink.Error($"{FieldName(field)} {(isRegion ? YouTubeRegionError : YouTubeLanguageError)}; keeping {FieldValue(field, saved, _settings.ProfileDirectory)}.");
                    return false;
                }

                Apply(field, d => { if (isRegion) d.YouTubeRegion = code; else d.YouTubeLanguage = code; });
                return true;

            case SettingsField.DockerEnginePipe:
                // Kept as the bare name whatever form was typed (2026-10-02); blank is the default pipe. On a Mac (2026-10-11) the
                // socket's path (unix:// taken off, ~ kept), blank to find it; anything else typed there (a relative path, tcp://, a
                // pipe name) is refused, not saved as "find it" unsaid (code review of 9c145d1).
                if (OperatingSystem.IsMacOS() && !string.IsNullOrWhiteSpace(text) && Docker.DockerSocket.Normalize(text).Length == 0)
                {
                    Sink.Error($"{FieldName(field)} {DockerEngineSocketError}; keeping {FieldValue(field, saved, _settings.ProfileDirectory)}.");
                    return false;
                }

                Apply(field, d => d.DockerEnginePipe = OperatingSystem.IsMacOS() ? Docker.DockerSocket.Normalize(text) : Docker.DockerPipe.Normalize(text));
                return true;

            case SettingsField.DockerServerStopTimeoutSeconds:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int dockerStop) || dockerStop < AppSettingsData.MinDockerServerStopTimeoutSeconds || dockerStop > AppSettingsData.MaxDockerServerStopTimeoutSeconds)
                {
                    Sink.Error($"{FieldName(field)} {DockerServerStopTimeoutRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.DockerServerStopTimeoutSeconds = dockerStop);
                return true;

            case SettingsField.DockerServerPostStopDelaySeconds:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int dockerDelay) || dockerDelay < 0 || dockerDelay > AppSettingsData.MaxDockerServerPostStopDelaySeconds)
                {
                    Sink.Error($"{FieldName(field)} {DockerServerPostStopDelayRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.DockerServerPostStopDelaySeconds = dockerDelay);
                return true;

            case SettingsField.DockerServerReadyTimeoutSeconds:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int dockerReady) || dockerReady < AppSettingsData.MinDockerServerReadyTimeoutSeconds || dockerReady > AppSettingsData.MaxDockerServerReadyTimeoutSeconds)
                {
                    Sink.Error($"{FieldName(field)} {DockerServerReadyTimeoutRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.DockerServerReadyTimeoutSeconds = dockerReady);
                return true;

            case SettingsField.HomeAssistantTimeoutSeconds:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int homeTimeout) || homeTimeout < AppSettingsData.MinHomeAssistantTimeoutSeconds || homeTimeout > AppSettingsData.MaxHomeAssistantTimeoutSeconds)
                {
                    Sink.Error($"{FieldName(field)} {HomeAssistantTimeoutRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.HomeAssistantTimeoutSeconds = homeTimeout);
                return true;

            case SettingsField.PrintFontSize:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int printSize) || printSize < Printing.PrintLayout.MinFontSize || printSize > Printing.PrintLayout.MaxFontSize)
                {
                    Sink.Error($"{FieldName(field)} {PrintFontSizeRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.PrintFontSize = printSize);
                return true;

            case SettingsField.ComfyUrl:
                if (text.Length > 0 && !(Uri.TryCreate(text, UriKind.Absolute, out var comfy) && Web.WebFetcher.IsHttp(comfy)))
                {
                    Sink.Error($"{FieldName(field)} {ComfyUrlError}; keeping {FieldValue(field, saved, _settings.ProfileDirectory)}.");
                    return false;
                }

                Apply(field, d => d.ComfyUrl = text);
                return true;

            case SettingsField.ImageEditOutputFolder:
                // The Camera output folder's rule (2026-10-04): under the images folder only since 2026-10-10 (the sandbox until then); empty is beside the source.
                if (PictureFolderProblem(field, text, saved, ImageEditOutputFolderError) is { } imageEditOutputFolderProblem)
                {
                    Sink.Error($"{FieldName(field)} {imageEditOutputFolderProblem}; keeping {FieldValue(field, saved, _settings.ProfileDirectory)}.");
                    return false;
                }

                Apply(field, d => d.ImageEditOutputFolder = text);
                return true;

            case SettingsField.ImageEditor:
                // A command line, as the draft editor's: a word cmd cannot find shows at the next double-click.
                Apply(field, d => d.ImageEditor = text);
                return true;

            case SettingsField.DraftEditor:
                // A command line, not a path: nothing to check here — a word cmd cannot find shows at the next /draft.
                Apply(field, d => d.DraftEditor = text);
                return true;

            case SettingsField.CodeEditor:
                // A command line, as the draft editor's (2026-12-13): nothing checked here, and empty means "find VS Code".
                Apply(field, d => d.CodeEditor = text);
                return true;

            case SettingsField.GitLibEmail:
                // Whatever git accepts (2026-09-21): an address is not checked here, and empty is "not set".
                Apply(field, d => d.GitLibEmail = text);
                return true;

            case SettingsField.GitLibName:
                Apply(field, d => d.GitLibName = text);
                return true;

            case SettingsField.TtsSpeed:
                if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double speed)
                    || double.IsNaN(speed) || speed < AppSettingsData.MinTtsSpeed || speed > AppSettingsData.MaxTtsSpeed)
                {
                    Sink.Error($"{FieldName(field)} {TtsSpeedRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.TtsSpeed = speed);
                await PreviewBlendAsync(saved, saved.TtsVoiceMix, speed, cancellationToken).ConfigureAwait(false);
                return true;

            case SettingsField.TtsVoiceMix:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int mix)
                    || mix < AppSettingsData.MinTtsVoiceMix || mix > AppSettingsData.MaxTtsVoiceMix)
                {
                    Sink.Error($"{FieldName(field)} {TtsVoiceMixRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.TtsVoiceMix = mix);
                await PreviewBlendAsync(saved, mix, saved.TtsSpeed, cancellationToken).ConfigureAwait(false);
                return true;

            case SettingsField.SttInterruptEchoGuard:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int echo)
                    || echo < AppSettingsData.MinSttInterruptEchoGuard || echo > AppSettingsData.MaxSttInterruptEchoGuard)
                {
                    Sink.Error($"{FieldName(field)} {SttInterruptEchoGuardRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.SttInterruptEchoGuard = echo);
                return true;

            case SettingsField.SttInterruptConfirmMs:
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int confirm)
                    || confirm < AppSettingsData.MinSttInterruptConfirmMs || confirm > AppSettingsData.MaxSttInterruptConfirmMs)
                {
                    Sink.Error($"{FieldName(field)} {SttInterruptConfirmRangeError}; keeping {EditableValue(field, saved)}.");
                    return false;
                }

                Apply(field, d => d.SttInterruptConfirmMs = confirm);
                return true;

            case SettingsField.TtsVoice2:
                // Typed with no server list: an empty line clears the secondary voice, anything else is saved as typed.
                Apply(field, d => d.TtsVoice2 = text);
                return true;

            case SettingsField.WorkingDirectory:
                return TrySaveWorkingDirectory(text);

            case SettingsField.ObsidianVault:
                return TrySaveObsidianVault(text);

            case SettingsField.SttWakePhrase:
                if (!IsWakePhraseCandidate(text))
                {
                    Sink.Error($"{FieldName(field)} {WakePhraseError}; keeping {saved.SttWakePhrase}.");
                    return false;
                }

                Apply(field, d => d.SttWakePhrase = WakeWordMatch.NormalizePhrase(text));
                return true;

            case SettingsField.TtsVoice:
                if (text.Length == 0)
                {
                    Sink.Error($"{FieldName(field)} cannot be empty; keeping {FieldValue(field, saved, _settings.ProfileDirectory)}.");
                    return false;
                }

                goto case SettingsField.LlmUrl;

            case SettingsField.LlmUrl:
            case SettingsField.LlmModel:
            case SettingsField.TtsHttpUrl:   // empty allowed since 2026-10-05 (the default): the http source then says it has no URL
                Apply(field, d =>
                {
                    switch (field)
                    {
                        case SettingsField.LlmUrl: d.LlmUrl = text; break;
                        case SettingsField.LlmModel: d.LlmModel = text; break;
                        case SettingsField.TtsHttpUrl: d.TtsHttpUrl = text; break;
                        case SettingsField.TtsVoice: d.TtsVoice = text; break;
                    }
                });
                return true;

            default:
                return false;
        }
    }

    /// <summary>
    /// The voice picker over the server's list, with the saved voice always offered (first, when
    /// the server does not list it). For <see cref="SettingsField.TtsVoice2"/> the first row is
    /// <see cref="NoSecondaryVoice"/>, which clears it. Null means the server listed nothing:
    /// fall back to typing.
    ///
    /// <para>The preview: while <see cref="SettingsField.TtsVoicePreview"/> and <c>TTS output</c>
    /// are on and the session is ready, every row the cursor lands on (the pane's hook; the
    /// no-pane prompt has none) speaks <see cref="VoicePreviewText"/> in that voice alone —
    /// <see cref="NoSecondaryVoice"/> plays nothing; the <see cref="SettingsField.TtsVoiceMix"/> and
    /// <see cref="SettingsField.TtsSpeed"/> rows speak the blend at the value they just saved the same
    /// way (<see cref="PreviewBlendAsync"/>, on either host, since a typed edit has no cursor). Every
    /// preview plays what the rows say — the saved voices and speed, never the session's connect-time
    /// ones. The steps run one after the other on
    /// <see cref="_preview"/>: each first awaits <see cref="SpeechSession.StopAsync"/> (two speakers
    /// never touch the device at once) and then speaks only when no newer highlight has come, so
    /// scrolling fast sounds only the row the cursor stops on. The picker's return awaits the
    /// chain, so nothing runs behind the list afterwards but the speaker itself: the row the cursor
    /// rested on last (Enter's pick, or the one ESC left) finishes as a tail under the input line,
    /// like a timer alert.</para>
    /// </summary>
    private async Task<bool?> TryPickVoiceAsync(SettingsField field, AppSettingsData saved, CancellationToken cancellationToken)
    {
        var listed = await _transcript.WithSpinnerAsync(ListingVoicesLabel, () => _speech.ListVoicesAsync(_speech.RequestFor(saved), cancellationToken)).ConfigureAwait(false);
        if (listed is null || !listed.Value.Exists || listed.Value.Voices.Count == 0)
        {
            Sink.Notice(VoicesUnavailableNotice(listed?.Detail ?? "not a valid URL"));
            return null;
        }

        bool secondary = field == SettingsField.TtsVoice2;
        string current = secondary ? saved.TtsVoice2 : saved.TtsVoice;
        var voices = listed.Value.Voices.ToList();
        if (!string.IsNullOrWhiteSpace(current) && !voices.Contains(current, StringComparer.Ordinal))
        {
            voices.Insert(0, current);
        }

        if (secondary)
        {
            voices.Insert(0, NoSecondaryVoice);
            if (string.IsNullOrWhiteSpace(current))
            {
                current = NoSecondaryVoice;
            }
        }

        // The secondary picker's "(none)" sits at row 0: Backspace jumps there, Enter still saves.
        var page = new MenuPage(Crumb(QualifiedName(field)), voices.Select(Markup.Escape).ToList(), secondary ? NoneKeys : PickKeys)
        {
            BackspaceRow = secondary ? 0 : null,
        };
        Action<int>? highlighted = PreviewWanted(saved)
            ? row => QueuePreview(_speech.RequestFor(saved), voices[row] == NoSecondaryVoice ? "" : voices[row], saved.TtsSpeed, cancellationToken)
            : null;
        int? picked;
        try
        {
            picked = await PickAsync(page, voices.IndexOf(current), cancellationToken, highlighted).ConfigureAwait(false);
        }
        finally
        {
            await FinishPreviewAsync().ConfigureAwait(false);
        }

        if (picked is not { } i)
        {
            return LeftAsIs();
        }

        string voice = voices[i];
        if (secondary)
        {
            Apply(field, d => d.TtsVoice2 = voice == NoSecondaryVoice ? "" : voice);
        }
        else
        {
            Apply(field, d => d.TtsVoice = voice);
        }

        return true;
    }

    /// <summary>The preview's gate: the toggle, <c>TTS output</c> as saved (a flip in the same visit counts) and the session as of the last connect.</summary>
    private bool PreviewWanted(AppSettingsData saved) => !_reply.Running && saved.TtsVoicePreview && saved.TtsOutput && _speech.IsReady;

    /// <summary>
    /// The <see cref="SettingsField.TtsVoicePreset"/> picker (2026-09-27, the user's ask): one <see cref="PresetRows"/> row per
    /// <see cref="Speech.VoicePresets.Load"/> entry, the cursor on the preset the saved four match (the first row when they match
    /// none). While <see cref="PreviewWanted"/>, the highlighted row speaks <see cref="VoicePreviewText"/> in its blend at its speed,
    /// the voice pickers' way (<see cref="TryPickVoiceAsync"/>). A pick writes the four settings in one save; the saved notice
    /// names the preset, and every variable that still overrides one of the four is warned about.
    /// </summary>
    private async Task<bool> PickVoicePresetAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var presets = Speech.VoicePresets.Load(_settings.StorageDirectory);
        if (presets.Count == 0)
        {
            Sink.Notice(NoVoicePresetsNotice);
            return false;
        }

        var matched = Speech.VoicePresets.Match(presets, saved);
        int start = matched is null ? 0 : IndexOf(presets, matched);
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.TtsVoicePreset)), PresetRows(presets).Select(Markup.Escape).ToList(), PickKeys);
        Action<int>? highlighted = PreviewWanted(saved)
            ? row => QueuePreview(_speech.RequestFor(saved), VoiceMix.Spec(presets[row].Voice, presets[row].Voice2, presets[row].Mix), presets[row].Speed, cancellationToken)
            : null;
        int? picked;
        try
        {
            picked = await PickAsync(page, start, cancellationToken, highlighted).ConfigureAwait(false);
        }
        finally
        {
            await FinishPreviewAsync().ConfigureAwait(false);
        }

        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        var preset = presets[index];
        _settings.Update(d => Speech.VoicePresets.ApplyTo(preset, d));
        Sink.Notice(PresetSavedNotice(preset));
        foreach (var overriddenBy in new[] { SettingsField.TtsVoice, SettingsField.TtsVoice2, SettingsField.TtsVoiceMix, SettingsField.TtsSpeed }
                     .Select(_overriddenBy).OfType<string>().Distinct(StringComparer.Ordinal))
        {
            Sink.Warning(OverrideNotice(overriddenBy));
        }

        return true;

        static int IndexOf(IReadOnlyList<Speech.VoicePreset> list, Speech.VoicePreset item)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (ReferenceEquals(list[i], item))
                {
                    return i;
                }
            }

            return 0;
        }
    }

    /// <summary>
    /// The mix and speed rows' preview, when wanted: the blend as the next reply will send it
    /// (<see cref="VoiceMix.Spec"/> over the saved voices with the session's rule for a blank
    /// primary — one voice alone when there is no second) at <paramref name="speed"/>, awaited
    /// before the row returns so nothing runs behind the list.
    /// </summary>
    private async Task PreviewBlendAsync(AppSettingsData saved, int mix, double speed, CancellationToken cancellationToken)
    {
        if (!PreviewWanted(saved))
        {
            return;
        }

        string primary = string.IsNullOrWhiteSpace(saved.TtsVoice) ? new AppSettingsData().TtsVoice : saved.TtsVoice.Trim();
        QueuePreview(_speech.RequestFor(saved), VoiceMix.Spec(primary, saved.TtsVoice2, mix), speed, cancellationToken);
        await FinishPreviewAsync().ConfigureAwait(false);
    }

    /// <summary>Waits for the chain so nothing runs behind the list; the speaker it started, if any, plays on as the tail.</summary>
    private async Task FinishPreviewAsync()
    {
        var chain = _preview;
        _preview = Task.CompletedTask;
        await chain.ConfigureAwait(false);
    }

    /// <summary>One highlight of the voice picker, or a mix / speed save: the next step of the chain (see <see cref="TryPickVoiceAsync"/>). An empty <paramref name="voice"/> only silences the last one.</summary>
    private void QueuePreview(SynthesizerRequest? request, string voice, double speed, CancellationToken cancellationToken)
    {
        int serial = ++_previewSerial;
        _preview = PreviewStepAsync(_preview, serial, request, voice, speed, cancellationToken);
    }

    private async Task PreviewStepAsync(Task previous, int serial, SynthesizerRequest? request, string voice, double speed, CancellationToken cancellationToken)
    {
        await previous.ConfigureAwait(false);
        try
        {
            await _speech.StopAsync().ConfigureAwait(false);
            if (serial != _previewSerial || voice.Length == 0 || cancellationToken.IsCancellationRequested)
            {
                return;
            }

            if (_speech.BeginPreview(request, voice, speed, cancellationToken) is { } speaker)
            {
                speaker.Feed(VoicePreviewText);
                speaker.CompleteAdding();
            }
        }
        catch (OperationCanceledException)
        {
            // The app is closing; the session stops the speaker.
        }
    }

    /// <summary>The settings row's reasoning picker: the model's levels (all five when they aren't known) as a second level of the pane, opened on the one in force. Never falls back to typing.</summary>
    private async Task<bool> PickReasoningAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var choices = MainReasoningChoices() ?? Llm.ReasoningChoices.All;
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.LlmReasoning)), ReasoningRows(choices), PickKeys);
        int? picked = await PickAsync(page, ReasoningCursor(choices, saved.LlmReasoning), cancellationToken).ConfigureAwait(false);
        return picked is { } index ? SaveReasoning(choices.LevelFor(choices.Rows[index], saved.LlmReasoning)) : LeftAsIs();
    }

    /// <summary>
    /// <c>/reasoning</c>: saves <paramref name="requestedLevel"/> directly when given (one of
    /// <see cref="Llm.ReasoningLevel.Levels"/>, any case; anything else is <see cref="ReasoningLevelError"/>; since 2026-12-25 one of the model's own,
    /// where they are known, <c>on</c> too, else <see cref="Llm.ReasoningChoices.TypedError"/>),
    /// otherwise the levels as a one-level list opened on <paramref name="current"/> (the level in
    /// force, like <c>/model</c> opens on the model in use). Returns true when the saved level changed;
    /// ESC keeps it (<see cref="UnchangedNotice"/>). Without menus the guard prints.
    /// </summary>
    /// <param name="close">False keeps the pane open for the visit it came from (2026-12-13, review #1: <c>Model › Server</c>'s follow-ups).</param>
    public async Task<bool> PickReasoningAsync(string requestedLevel, string current, CancellationToken cancellationToken, bool close = true)
    {
        ArgumentNullException.ThrowIfNull(requestedLevel);
        ArgumentNullException.ThrowIfNull(current);
        if (!string.IsNullOrWhiteSpace(requestedLevel))
        {
            if (MainReasoningChoices() is { } known)
            {
                if (known.Find(requestedLevel) is not { } row)
                {
                    Flow.Error(known.TypedError);
                    return false;
                }

                return SaveReasoning(known.LevelFor(row, current));
            }

            if (!Llm.ReasoningLevel.TryParse(requestedLevel, out var effort))
            {
                Flow.Error(ReasoningLevelError);
                return false;
            }

            return SaveReasoning(Llm.ReasoningLevel.Name(effort));
        }

        if (!CanShowMenus())
        {
            Flow.Error(MenusNeedTerminalError);
            return false;
        }

        return SaveReasoningChoice(await ChooseReasoningAsync(current, cancellationToken, close: close).ConfigureAwait(false));
    }

    /// <summary>The reasoning picker alone (later on 2026-10-14): the level chosen, or null on ESC. Saves nothing (<see cref="SaveReasoningChoice"/>).</summary>
    /// <param name="title">The page's title, <see cref="ReasoningTitle"/> when null (2026-11-22: an advisor's Change the server crumbs its own).</param>
    /// <param name="close">False keeps the pane open for the visit it came from (2026-11-22), as <see cref="ConfirmAsync"/>'s.</param>
    /// <param name="choices">Another model's levels (an advisor's, 2026-12-25); the chat's own when null.</param>
    public async Task<string?> ChooseReasoningAsync(string current, CancellationToken cancellationToken, string? title = null, bool close = true, Llm.ReasoningChoices? choices = null)
    {
        ArgumentNullException.ThrowIfNull(current);
        var levels = choices ?? MainReasoningChoices() ?? Llm.ReasoningChoices.All;
        var page = new MenuPage(title ?? ReasoningTitle, ReasoningRows(levels), KeepKeys);
        int? picked = close
            ? await PickOnceAsync(page, ReasoningCursor(levels, current), cancellationToken).ConfigureAwait(false)
            : await PickAsync(page, ReasoningCursor(levels, current), cancellationToken).ConfigureAwait(false);
        return picked is { } index ? levels.LevelFor(levels.Rows[index], current) : null;
    }

    /// <summary>A reasoning level chosen saved (true when it changed), nothing said for none.</summary>
    public bool SaveReasoningChoice(string? level) => level is not null ? SaveReasoning(level) : LeftAsIs();

    /// <summary>The Claude-permissions picker under the settings list: one <see cref="ClaudePermissionLabel"/> row per <see cref="Claude.ClaudePermission.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickClaudePermissionsAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.ClaudeCodePermissions)), Claude.ClaudePermission.Names.Select(ClaudePermissionLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Array.IndexOf(Claude.ClaudePermission.Names, saved.ClaudeCodePermissions), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = Claude.ClaudePermission.Names[index];
        Apply(SettingsField.ClaudeCodePermissions, d => d.ClaudeCodePermissions = name);
        return true;
    }

    /// <summary>
    /// The Claude-effort picker under the settings list (<c>Anthropic › /claude command › Effort</c>; <c>Claude Code advisor tool effort</c>'s too
    /// until 2026-10-10): <see cref="ClaudeDefaultLabel"/> first (the CLI's default), then <c>--effort</c>'s words; the saved one under the cursor.
    /// </summary>
    private async Task<bool> PickClaudeEffortAsync(string saved, CancellationToken cancellationToken)
    {
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.ClaudeCodeEffort)), Claude.ClaudeEffort.Names.Select(name => ClaudeEffortLabel(name)).ToList(), PickKeys);
        int? picked = await PickAsync(page, Math.Max(0, Array.IndexOf(Claude.ClaudeEffort.Names, saved.Trim().ToLowerInvariant())), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = Claude.ClaudeEffort.Names[index];
        Apply(SettingsField.ClaudeCodeEffort, d => d.ClaudeCodeEffort = name);
        return true;
    }

    /// <summary>
    /// The Claude-model picker under the settings list (2026-09-27, the user's ask: pick, don't type; the advisor tool's model had one too
    /// until 2026-10-10): the blank row first (the CLI's default), then <see cref="Claude.ClaudeModels.Aliases"/>, then
    /// <c>Other…</c>; the cursor on the saved alias, the blank row for none, <c>Other…</c> for a full name. True/false as any
    /// picker (saved, or ESC); null for <c>Other…</c>, which the caller turns into the typed edit.
    /// </summary>
    private async Task<bool?> PickClaudeModelAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        string current = saved.ClaudeCodeModel;
        var rows = new List<string> { ClaudeModelLabel("") };
        rows.AddRange(Claude.ClaudeModels.Aliases.Select(alias => ClaudeModelLabel(alias)));
        rows.Add(ClaudeModelOtherLabel(current));
        int other = rows.Count - 1;
        int cursor = string.IsNullOrWhiteSpace(current) ? 0
            : Claude.ClaudeModels.AliasOf(current) is { } alias ? 1 + Array.IndexOf(Claude.ClaudeModels.Aliases, alias)
            : other;
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.ClaudeCodeModel)), rows, PickKeys);
        int? picked = await PickAsync(page, cursor, cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        if (index == other)
        {
            return null;
        }

        string name = index == 0 ? "" : Claude.ClaudeModels.Aliases[index - 1];
        Apply(SettingsField.ClaudeCodeModel, d => d.ClaudeCodeModel = name);
        return true;
    }

    /// <summary>The action-policy picker under the settings list (2026-09-28): one <see cref="HomeAssistantPolicyLabel"/> row per <see cref="HomeAssistant.HaPolicy.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickHomeAssistantPolicyAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var names = HomeAssistant.HaPolicy.Names;
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.HomeAssistantActionPolicy)), names.Select(HomeAssistantPolicyLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Math.Max(0, Array.IndexOf(names, HomeAssistant.HaPolicy.Resolve(saved.HomeAssistantActionPolicy))), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = names[index];
        Apply(SettingsField.HomeAssistantActionPolicy, d => d.HomeAssistantActionPolicy = name);
        return true;
    }

    /// <summary>The print-policy picker under the settings list (2026-09-28): one <see cref="PrintPolicyLabel"/> row per <see cref="Printing.PrintPolicy.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickPrintPolicyAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var names = Printing.PrintPolicy.Names;
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.PrintActionPolicy)), names.Select(PrintPolicyLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Math.Max(0, Array.IndexOf(names, Printing.PrintPolicy.Resolve(saved.PrintActionPolicy))), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = names[index];
        Apply(SettingsField.PrintActionPolicy, d => d.PrintActionPolicy = name);
        return true;
    }

    /// <summary>The PDF-engine picker (2026-10-03): one <see cref="PdfEngineLabel"/> row per <see cref="Pdf.PdfEngine.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickPdfEngineAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var names = Pdf.PdfEngine.Names;
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.PdfEngine)), names.Select(PdfEngineLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Math.Max(0, Array.IndexOf(names, Pdf.PdfEngine.Resolve(saved.PdfEngine))), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = names[index];
        Apply(SettingsField.PdfEngine, d => d.PdfEngine = name);
        return true;
    }

    /// <summary>The image-edit metadata picker (2026-10-04): one <see cref="ImageEditMetadataLabel"/> row per <see cref="Images.ImageWords.MetadataNames"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickImageEditMetadataAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var names = Images.ImageWords.MetadataNames;
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.ImageEditMetadata)), names.Select(ImageEditMetadataLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Math.Max(0, Array.IndexOf(names, Images.ImageWords.MetadataName(saved.ImageEditMetadata))), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = names[index];
        Apply(SettingsField.ImageEditMetadata, d => d.ImageEditMetadata = name);
        return true;
    }

    /// <summary>The image-edit mode picker (later on 2026-10-04): one <see cref="ImageEditModeLabel"/> row per <see cref="Images.ImageWords.EditModeNames"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickImageEditModeAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var names = Images.ImageWords.EditModeNames;
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.ImageEditMode)), names.Select(ImageEditModeLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Math.Max(0, Array.IndexOf(names, Images.ImageWords.EditModeName(saved.ImageEditMode))), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = names[index];
        Apply(SettingsField.ImageEditMode, d => d.ImageEditMode = name);
        return true;
    }

    /// <summary>
    /// The default-printer picker (2026-09-28): <see cref="WindowsDefaultPrinterLabel"/> first, then every installed printer (the
    /// Windows default marked), the saved one under the cursor; a saved printer no longer installed stays as a row of its own, so
    /// the picker never drops it silently.
    /// </summary>
    /// <summary>
    /// <c>Profile monitor setup</c>'s picker (2026-11-30, saved setups): <c>none</c> first, then each saved setup with its layout as the note; a saved
    /// value no longer saved keeps its own row; with nothing saved, a dim line saying where one is made. Nothing on the monitors changes here.
    /// </summary>
    private async Task<bool> PickMonitorProfileSetupAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var setups = Effective?.Invoke().MonitorSetups ?? saved.MonitorSetups ?? [];
        var names = new List<string?> { null };
        names.AddRange(setups.Select(s => s.Name));
        string? current = string.IsNullOrWhiteSpace(saved.MonitorProfileSetup) ? null : saved.MonitorProfileSetup.Trim();
        if (current is not null && !names.Contains(current, StringComparer.OrdinalIgnoreCase))
        {
            names.Add(current);
        }

        var rows = names.Select(n => n is null
            ? Markup.Escape(Monitors.MonitorCommand.NoneWord) + Theme.DimMarkup("  " + Monitors.MonitorText.ProfileNoneNote)
            : Markup.Escape(n) + Theme.DimMarkup("  " + (setups.FirstOrDefault(s => string.Equals(s.Name, n, StringComparison.OrdinalIgnoreCase)) is { } setup
                ? Monitors.MonitorSetups.LayoutCell(setup, Monitors.MonitorSnapshot.Empty) : Monitors.MonitorText.NotSavedNote))).ToList();
        var headings = new HashSet<int>();
        if (setups.Count == 0)
        {
            headings.Add(rows.Count);
            rows.Add(Theme.DimMarkup(Monitors.MonitorText.NoSetupsForProfile));
        }

        var page = new MenuPage(Crumb(QualifiedName(SettingsField.MonitorProfileSetup)), rows, PickKeys) { Headings = headings.Count > 0 ? headings : null };
        int at = Math.Max(0, names.FindIndex(n => string.Equals(n, current, StringComparison.OrdinalIgnoreCase)));
        int? picked = await PickAsync(page, at, cancellationToken).ConfigureAwait(false);
        if (picked is not { } index || index >= names.Count)
        {
            return LeftAsIs();
        }

        string? chosen = names[index];
        Apply(SettingsField.MonitorProfileSetup, d => d.MonitorProfileSetup = chosen);
        return true;
    }

    private async Task<bool> PickDefaultPrinterAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var printers = _printers();
        var names = new List<string> { "" };
        names.AddRange(printers.Select(p => p.Name));
        string current = (saved.PrintDefaultPrinter ?? "").Trim();
        if (current.Length > 0 && !names.Contains(current, StringComparer.OrdinalIgnoreCase))
        {
            names.Add(current);
        }

        var rows = names.Select(name => PrinterRow(name, printers)).ToList();
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.PrintDefaultPrinter)), rows, PickKeys);
        int at = Math.Max(0, names.FindIndex(n => string.Equals(n, current, StringComparison.OrdinalIgnoreCase)));
        int? picked = await PickAsync(page, at, cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string chosen = names[index];
        Apply(SettingsField.PrintDefaultPrinter, d => d.PrintDefaultPrinter = chosen);
        return true;
    }

    /// <summary>A row of the default-printer picker: the name, with a dim note for the Windows default or one not installed (2026-09-28).</summary>
    public static string PrinterRow(string name, IReadOnlyList<Printing.PrinterInfo> printers)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(printers);
        if (name.Length == 0)
        {
            return Markup.Escape(WindowsDefaultPrinterLabel);
        }

        var found = printers.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        // A Mac's printer shows the name System Settings gives it beside the queue's (2026-10-08).
        string described = string.IsNullOrEmpty(found?.Description) ? "" : "  " + found.Description;
        string note = found is null ? "  not installed" : described + (found.IsDefault ? "  " + Printing.PrintText.DefaultMark : "");
        return Markup.Escape(name) + (note.Length > 0 ? Theme.DimMarkup(note) : "");
    }

    /// <summary>
    /// <c>HomeAssistant › Test connection</c> (2026-09-28): the server's version and place with the URL and token as saved, or
    /// the failure, as the status line. Nothing is saved.
    /// </summary>
    private async Task<bool> TestHomeAssistantAsync(CancellationToken cancellationToken)
    {
        var (ok, text) = await _testHomeAssistant(cancellationToken).ConfigureAwait(false);
        if (ok)
        {
            Sink.Notice(text);
        }
        else
        {
            Sink.Error(text);
        }

        return false;
    }

    /// <summary>
    /// <c>HomeAssistant › API key</c> (2026-09-28): a masked slot on the pane (<see cref="UI.InputLine"/>'s <c>mask</c>), the token
    /// never put back on the line — typing replaces it, empty clears it — then encrypted for this Windows user before it reaches
    /// the file (<see cref="HomeAssistant.HaSession.Protect"/>); where DPAPI fails, kept as typed and said so.
    /// </summary>
    /// <summary>
    /// A key that needs nothing else, the YouTube API key (2026-10-05) and the Brave Search API key (2026-11-07):
    /// <see cref="SetHomeAssistantTokenAsync"/>'s masked field, typed or pasted, never put back on the line; empty clears it. Saved
    /// DPAPI-encrypted, kept as typed (with <paramref name="plainWarning"/>) when DPAPI refuses.
    /// </summary>
    private async Task<bool> SetPlainKeyAsync(SettingsField field, Func<string, string> plainWarning, Action<AppSettingsData, string> set, MenuPage page, int row, CancellationToken cancellationToken)
    {
        InputResult result;
        if (_pane.Enabled)
        {
            result = await _pane.EditAsync(page with { Hint = EditKeys }, row, _input, "", allowEmpty: true, cancellationToken, mask: true).ConfigureAwait(false);
        }
        else
        {
            Flow.Notice(PromptTitle(FieldName(field), EditKeys));
            result = await _input.ReadAsync("", remember: false, allowEmpty: true, cancellationToken: cancellationToken, escapeCancels: true, mask: true).ConfigureAwait(false);
        }

        if (result is not InputResult.Submitted submitted)
        {
            return LeftAsIs();
        }

        string stored = SettingsSecrets.Protect(submitted.Text.Trim(), out string? protectError);
        if (protectError is not null)
        {
            Sink.Warning(plainWarning(protectError));
        }

        Apply(field, d => set(d, stored));
        return true;
    }

    private async Task<bool> SetHomeAssistantTokenAsync(MenuPage page, int row, CancellationToken cancellationToken)
    {
        InputResult result;
        if (_pane.Enabled)
        {
            result = await _pane.EditAsync(page with { Hint = EditKeys }, row, _input, "", allowEmpty: true, cancellationToken, mask: true).ConfigureAwait(false);
        }
        else
        {
            Flow.Notice(PromptTitle(FieldName(SettingsField.HomeAssistantToken), EditKeys));
            result = await _input.ReadAsync("", remember: false, allowEmpty: true, cancellationToken: cancellationToken, escapeCancels: true, mask: true).ConfigureAwait(false);
        }

        if (result is not InputResult.Submitted submitted)
        {
            return LeftAsIs();
        }

        string stored = HomeAssistant.HaSession.Protect(submitted.Text.Trim(), out string? protectError);
        if (protectError is not null)
        {
            Sink.Warning(HomeAssistantTokenPlainWarning(protectError));
        }

        Apply(SettingsField.HomeAssistantToken, d => d.HomeAssistantToken = stored);
        return true;
    }

    /// <summary>The compact-type picker under the settings list: one <see cref="CompactTypeLabel"/> row per <see cref="Llm.CompactType.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickCompactTypeAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.LlmCompactType)), Llm.CompactType.Names.Select(CompactTypeLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Array.IndexOf(Llm.CompactType.Names, saved.LlmCompactType), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = Llm.CompactType.Names[index];
        Apply(SettingsField.LlmCompactType, d => d.LlmCompactType = name);
        return true;
    }

    /// <summary>The tool-compact-type picker under the settings list: one <see cref="ToolCompactTypeLabel"/> row per <see cref="Llm.ToolCompactType.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickToolCompactTypeAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.LlmToolCompactType)), Llm.ToolCompactType.Names.Select(ToolCompactTypeLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Array.IndexOf(Llm.ToolCompactType.Names, saved.LlmToolCompactType), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = Llm.ToolCompactType.Names[index];
        Apply(SettingsField.LlmToolCompactType, d => d.LlmToolCompactType = name);
        return true;
    }

    /// <summary>The @-mention-folder-mode picker under the settings list: one <see cref="MentionFolderModeLabel"/> row per <see cref="Files.MentionFolderMode.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickMentionFolderModeAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.FileMentionFolderMode)), Files.MentionFolderMode.Names.Select(MentionFolderModeLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Array.IndexOf(Files.MentionFolderMode.Names, saved.FileMentionFolderMode), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = Files.MentionFolderMode.Names[index];
        Apply(SettingsField.FileMentionFolderMode, d => d.FileMentionFolderMode = name);
        return true;
    }

    /// <summary>The file-browser-mode picker under the settings list (2026-09-21): one <see cref="FileBrowserModeLabel"/> row per <see cref="Files.FileBrowserMode.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickFileBrowserModeAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.FileBrowserMode)), Files.FileBrowserMode.Names.Select(FileBrowserModeLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Array.IndexOf(Files.FileBrowserMode.Names, saved.FileBrowserMode), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = Files.FileBrowserMode.Names[index];
        Apply(SettingsField.FileBrowserMode, d => d.FileBrowserMode = name);
        return true;
    }

    /// <summary>The skill-compact-mode picker under the settings list: one <see cref="SkillCompactModeLabel"/> row per <see cref="Skills.SkillCompactMode.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickSkillCompactModeAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.SkillCompactMode)), Skills.SkillCompactMode.Names.Select(SkillCompactModeLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Array.IndexOf(Skills.SkillCompactMode.Names, saved.SkillCompactMode), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = Skills.SkillCompactMode.Names[index];
        Apply(SettingsField.SkillCompactMode, d => d.SkillCompactMode = name);
        return true;
    }

    /// <summary>The session-naming-mode picker under the settings list: one <see cref="SessionNamingModeLabel"/> row per <see cref="Sessions.SessionNamingMode.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickSessionNamingModeAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.SessionNamingMode)), Sessions.SessionNamingMode.Names.Select(SessionNamingModeLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Array.IndexOf(Sessions.SessionNamingMode.Names, saved.SessionNamingMode), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = Sessions.SessionNamingMode.Names[index];
        Apply(SettingsField.SessionNamingMode, d => d.SessionNamingMode = name);
        return true;
    }

    /// <summary>A picker of words under the settings list (2026-11-25, the Private run's two): one <paramref name="label"/> row per word, the saved one under the cursor.</summary>
    private async Task<bool> PickWordAsync(SettingsField field, string[] names, Func<string, string> label, string saved, Action<AppSettingsData, string> set, CancellationToken cancellationToken)
    {
        var page = new MenuPage(Crumb(QualifiedName(field)), names.Select(label).ToList(), PickKeys);
        int? picked = await PickAsync(page, Array.FindIndex(names, n => string.Equals(n, saved?.Trim(), StringComparison.OrdinalIgnoreCase)), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = names[index];
        Apply(field, d => set(d, name));
        return true;
    }

    /// <summary>The session-show-name picker under the settings list: one <see cref="SessionShowNameLabel"/> row per <see cref="Sessions.SessionShowName.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickSessionShowNameAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.SessionShowName)), Sessions.SessionShowName.Names.Select(SessionShowNameLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Array.IndexOf(Sessions.SessionShowName.Names, saved.SessionShowName), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = Sessions.SessionShowName.Names[index];
        Apply(SettingsField.SessionShowName, d => d.SessionShowName = name);
        return true;
    }

    /// <summary>The cooldown-mode picker under the settings list: one <see cref="ReflectionCooldownModeLabel"/> row per <see cref="Skills.ReflectionCooldownMode.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickReflectionCooldownModeAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.ReflectionCooldownMode)), Skills.ReflectionCooldownMode.Names.Select(ReflectionCooldownModeLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Array.IndexOf(Skills.ReflectionCooldownMode.Names, saved.ReflectionCooldownMode), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = Skills.ReflectionCooldownMode.Names[index];
        Apply(SettingsField.ReflectionCooldownMode, d => d.ReflectionCooldownMode = name);
        return true;
    }

    /// <summary>A <c>Reflection › Writes</c> choice and its hint (2026-10-16; <c>Reflection mode</c> until 2026-11-28), the confirm mode's shape. Pinned.</summary>
    public static string ReflectionModeLabel(string name) =>
        Markup.Escape(name.PadRight(14)) + Theme.DimMarkup(Skills.ReflectionMode.Describe(name));

    /// <summary>The reflection-mode picker under the settings list: one <see cref="ReflectionModeLabel"/> row per <see cref="Skills.ReflectionMode.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickReflectionModeAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.ReflectionMode)), Skills.ReflectionMode.Names.Select(ReflectionModeLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Math.Max(0, Array.IndexOf(Skills.ReflectionMode.Names, saved.ReflectionMode)), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = Skills.ReflectionMode.Names[index];
        Apply(SettingsField.ReflectionMode, d => d.ReflectionMode = name);
        return true;
    }

    /// <summary>A <c>Reflection › Confirm mode</c> choice and its hint (2026-10-12), the cooldown mode's shape. Pinned.</summary>
    public static string ReflectionConfirmModeLabel(string name) =>
        Markup.Escape(name.PadRight(6)) + Theme.DimMarkup(Skills.ReflectionConfirmMode.Describe(name));   // fourteen until the confirm- prefix went (2026-10-13)

    /// <summary>A <c>Plans › Reviewer</c> choice and its hint (2026-10-18). Pinned.</summary>
    public static string RalphReviewerLabel(string name) =>
        Markup.Escape(name.PadRight(8)) + Theme.DimMarkup(Plans.RalphReviewerMode.Describe(name));

    /// <summary>The Ralph loop's reviewer picker (2026-10-18), the confirm mode's shape.</summary>
    private async Task<bool> PickRalphReviewerAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.RalphLoopReviewer)), Plans.RalphReviewerMode.Names.Select(RalphReviewerLabel).ToList(), PickKeys);
        int at = Plans.RalphReviewerMode.TryParse(saved.RalphLoopReviewer, out var current) ? (int)current : (int)Plans.RalphReviewer.Any;
        int? picked = await PickAsync(page, at, cancellationToken).ConfigureAwait(false);
        if (picked is not { } index || index >= Plans.RalphReviewerMode.Names.Length)
        {
            return LeftAsIs();
        }

        string name = Plans.RalphReviewerMode.Names[index];
        Apply(SettingsField.RalphLoopReviewer, d => d.RalphLoopReviewer = name);
        return true;
    }

    /// <summary>The confirm-mode picker under the settings list: one <see cref="ReflectionConfirmModeLabel"/> row per <see cref="Skills.ReflectionConfirmMode.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickReflectionConfirmModeAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.ReflectionConfirmMode)), Skills.ReflectionConfirmMode.Names.Select(ReflectionConfirmModeLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Math.Max(0, Array.IndexOf(Skills.ReflectionConfirmMode.Names, saved.ReflectionConfirmMode)), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = Skills.ReflectionConfirmMode.Names[index];
        Apply(SettingsField.ReflectionConfirmMode, d => d.ReflectionConfirmMode = name);
        return true;
    }

    /// <summary>The reflection-reasoning picker under the settings list: <c>profile</c>, then the levels of the model reflections run on (2026-12-25), the one in force under the cursor.</summary>
    private async Task<bool> PickReflectionReasoningAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var choices = ReflectionReasoningChoices(saved) ?? Llm.ReasoningChoices.All;
        string[] rows = [Skills.ReflectionReasoning.Profile, .. choices.Rows.Select(row => row.Word)];
        bool known = Skills.ReflectionReasoning.TryParse(saved.ReflectionReasoning, out var effort);
        string? level = effort is { } own ? Llm.ReasoningLevel.Name(own) : null;
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.ReflectionReasoning)), rows.Select(ReflectionReasoningLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, !known ? -1 : level is null ? 0 : choices.CursorOf(level) + 1, cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = index == 0 ? Skills.ReflectionReasoning.Profile : level is null ? choices.Rows[index - 1].Saves : choices.LevelFor(choices.Rows[index - 1], level);
        Apply(SettingsField.ReflectionReasoning, d => d.ReflectionReasoning = name);
        return true;
    }

    /// <summary>
    /// A toggle's on/off page opened straight, over the saved values (2026-09-22, for the police's straight page, <c>/tools shell police</c> and
    /// the toolbar's officer until 2026-12-01, when they landed on the row) — the page its row's Enter opens, under whatever <see cref="Root"/> the caller set.
    /// Police going off asks <see cref="PoliceOffConfirmQuestion"/> on the same pane first (2026-10-02). The police's page carried a strings
    /// button from 2026-10-03 until 2026-12-01 (the user's ask: the Shell tab's row opens that list); it is a plain on/off now. The Web tools page
    /// carries <see cref="WebModeButtons"/> (2026-10-04, the user's ask): M steps <c>Web › Browser mode</c> at once (later on 2026-10-13), and O opens the Browser window, wherever
    /// the page opens — the toolbar's 🌐, <c>/tools web</c>, the Web tab's row. True when the value (or the browser mode) changed.
    /// </summary>
    internal Task<bool> EditToggleAsync(SettingsField field, CancellationToken cancellationToken) =>
        PickToggleAsync(field, _settings.Current, cancellationToken);

    /// <summary>
    /// One setting's page opened straight under <paramref name="root"/>, nothing of its pane around it, so Esc closes the pane
    /// (2026-11-28, Item #3 of the /usage cleanup: the straight switch pages' body until 2026-12-01, shared with <see cref="ShowToggleAsync"/>).
    /// <paramref name="edit"/> is the page (<see cref="EditToggleAsync"/> unless given); the reply under the pane is set for the visit, a
    /// profile switch left from another visit dropped. Returns <see cref="SettingsChanges.Llm"/> for an LLM field that changed, with
    /// <see cref="SettingsChanges.Profile"/> when a page switched profiles. The caller handles the no-pane case.
    /// </summary>
    internal async Task<SettingsChanges> ShowFieldAsync(SettingsField field, string root, CancellationToken cancellationToken, ReplyRun reply,
        Func<CancellationToken, Task<bool>>? edit = null)
    {
        ArgumentNullException.ThrowIfNull(root);
        Root = root;
        var outerReply = UnderReply(reply);
        TakeProfileSwitched();   // never one left from another visit
        try
        {
            bool done = edit is null
                ? await EditToggleAsync(field, cancellationToken).ConfigureAwait(false)
                : await edit(cancellationToken).ConfigureAwait(false);
            var changes = done && IsLlmField(field) ? SettingsChanges.Llm : SettingsChanges.None;
            return TakeProfileSwitched() ? changes | SettingsChanges.Profile : changes;
        }
        finally
        {
            UnderReply(outerReply);
            Root = Title;
            _pane.Close();
        }
    }

    /// <summary>
    /// A toggle's own on/off page under <c>Settings</c> (2026-11-28, Item #3 of the /usage cleanup, the user's ask: Enter on /usage's Thinking
    /// row opened all of /settings searched for its name): the two choices with their sentences, the saved one under the cursor, titled
    /// <c>Settings › &lt;group&gt; › &lt;field&gt;</c>. Without the pane the field's line prints (<see cref="ToolsText.SwitchStateLine"/>).
    /// </summary>
    internal async Task<SettingsChanges> ShowToggleAsync(SettingsField field, CancellationToken cancellationToken, ReplyRun reply = default)
    {
        if (!_pane.Enabled)
        {
            Flow.Notice(ToolsText.SwitchStateLine(field, _settings.Current));
            return SettingsChanges.None;
        }

        // Titled as inside /settings, its group named (2026-12-20).
        int tab = Enumerable.Range(0, TabFields.Count).First(i => TabFields[i].Contains(field));
        return await ShowFieldAsync(field, GroupCrumb((SettingsTab)tab), cancellationToken, reply).ConfigureAwait(false);
    }

    /// <summary>
    /// Memory mode set straight (2026-10-03 as the Memory switch's on and off, the user's ask: the buttons on the 💾 pane and
    /// <c>/memory on|off</c>; three modes since 2026-10-04, <c>/memory read-write|read-only|off</c> since 2026-11-20): the Memory mode row's own save and notice, on the pane's status line
    /// while one is open. False, with <see cref="UnchangedNotice"/>, when it already is.
    /// </summary>
    internal bool SetMemoryMode(MemoryAccess mode)
    {
        string name = App.MemoryMode.Name(mode);
        if (string.Equals(_settings.Current.MemoryMode, name, StringComparison.Ordinal))
        {
            return Unchanged();
        }

        Apply(SettingsField.MemoryMode, data => data.MemoryMode = name);
        return true;
    }

    /// <summary>
    /// Queue mode set straight (2026-10-13, the user's ask: <c>/queue mode automatic|manual|disabled</c>): the row's own save and
    /// notice. False, with <see cref="UnchangedNotice"/>, when it already is.
    /// </summary>
    internal bool SetQueueMode(Queueing mode)
    {
        string name = App.QueueMode.Name(mode);
        if (string.Equals(_settings.Current.QueueMode, name, StringComparison.Ordinal))
        {
            return Unchanged();
        }

        Apply(SettingsField.QueueMode, data => data.QueueMode = name);
        return true;
    }

    /// <summary>
    /// Queue cancel mode set straight (2026-10-13, the user's ask: <c>/queue cancel hold|drain|empty</c>): the row's own save and
    /// notice. False, with <see cref="UnchangedNotice"/>, when it already is.
    /// </summary>
    internal bool SetQueueCancelMode(QueueCancel mode)
    {
        string name = App.QueueCancelMode.Name(mode);
        if (string.Equals(_settings.Current.QueueCancelMode, name, StringComparison.Ordinal))
        {
            return Unchanged();
        }

        Apply(SettingsField.QueueCancelMode, data => data.QueueCancelMode = name);
        return true;
    }

    /// <summary>
    /// A shell guard set from <c>/shell</c> (2026-12-01, the user's ask: <c>/shell isolation on|off</c>, <c>/shell policy off|ask|yolo</c>,
    /// <c>/shell police off|patrol|detective</c>), through the rows' own steps: yolo and police off asked first through <paramref name="confirm"/> (the pane, or
    /// the typed confirmation without one); the save, its notice and the override reminder (<see cref="Apply"/>); isolation on says what a grant
    /// does once and tells the screen. The value it already has is said, nothing saved, the override still warned; compared as the allowed list's
    /// lit button compares, the saved word trimmed and exact, so a hand-edited word is replaced. True when it saved.
    /// <c>/shell isolation network none|internet|lan|both</c> too (2026-12-09, Item #1): the picker's save, its glyph and word in the already notice;
    /// and <c>/compact auto &lt;n|off&gt;</c> (2026-12-09, Item #22): the typed edit's parse and error, the raw saved number for "already".
    /// </summary>
    internal async Task<bool> SetFromCommandAsync(SettingsField field, string value, Func<string, CancellationToken, Task<bool>> confirm, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(confirm);
        var saved = _settings.Current;
        if (field == SettingsField.LlmAutoCompactPercent)
        {
            // /compact auto <n|off> (2026-12-09, Item #22, the user's ask): the typed edit's parse and error; "already" against the raw saved
            // number, so /compact auto 99 over a saved 100 (shown 99) saves 99 and mends the profile.
            if (!AutoCompactShare.TryParse(value, out int share))
            {
                Sink.Error(AutoCompactRangeError(saved));
                return false;
            }

            if (share == saved.LlmAutoCompactPercent)
            {
                Sink.Notice(Shell.ShellText.AlreadyNotice(FieldName(field), share > 0 ? Percent(share) : CompactAtOffLabel));
                WarnIfOverridden(field);
                return false;
            }

            Apply(field, data => data.LlmAutoCompactPercent = share);
            return true;
        }

        if (field == SettingsField.ShellIsolationNetwork)
        {
            // /shell isolation network <word> (2026-12-09, Item #1): the picker's save, no question (it asks none). The saved word read as the
            // picker reads it (an unknown one is none), and compared exactly, so a hand-edited word is replaced.
            Shell.IsolationNetworks.TryParse(saved.ShellIsolationNetwork, out var mode);
            string savedWord = (saved.ShellIsolationNetwork ?? "").Trim();
            if (string.Equals(savedWord, value, StringComparison.Ordinal) && Shell.IsolationNetworks.Name(mode) == value)
            {
                Sink.Notice(Shell.ShellText.AlreadyNotice(FieldName(field), Shell.IsolationNetworks.Shown(mode)));
                WarnIfOverridden(field);
                return false;
            }

            Apply(field, data => data.ShellIsolationNetwork = value);
            return true;
        }

        string current = field == SettingsField.ShellCommandPolicy ? (saved.ShellCommandPolicy ?? "").Trim()
            : field == SettingsField.ShellPolice ? FieldValue(field, saved, _settings.ProfileDirectory)
            : IsOn(field, saved) ? "on" : "off";
        if (string.Equals(current, value, StringComparison.Ordinal))
        {
            // Isolation in its own words (2026-12-05, a review finding: "already on" where every other place says isolated or unisolated).
            Sink.Notice(Shell.ShellText.AlreadyNotice(FieldName(field), field == SettingsField.ShellIsolation ? Shell.ShellText.IsolationState(value == "on") : value));
            WarnIfOverridden(field);
            return false;
        }

        string? question = field == SettingsField.ShellCommandPolicy && value == "yolo" ? YoloConfirmQuestion
            : field == SettingsField.ShellPolice && value == "off" ? PoliceOffConfirmQuestion
            : null;
        if (question is not null && !await confirm(question, cancellationToken).ConfigureAwait(false))
        {
            return LeftAsIs();
        }

        if (field == SettingsField.ShellCommandPolicy)
        {
            Apply(field, data => data.ShellCommandPolicy = value);
            return true;
        }

        if (field == SettingsField.ShellPolice)
        {
            Apply(field, data => SetPolice(data, value));
            return true;
        }

        bool on = value == "on";
        // Marked shown before the save (2026-12-02, the user's hand run: the notice twice): the save starts the first grant at once,
        // whose own notice raced this one. Only when the save puts it in force here (IsolationNoticeDue).
        bool isolationOn = field == SettingsField.ShellIsolation && on && IsolationNoticeDue(field);

        Apply(field, data => SetToggle(field, data, on));
        if (isolationOn)
        {
            Sink.Notice(NoticeGlyphs.Isolation + Shell.ShellText.IsolationGrantsNotice);
        }

        return true;
    }

    /// <summary>
    /// An on/off setting under the settings list (2026-09-17, the user's call: every switch a picker
    /// like the rest, each choice with a sentence on what it does): two <see cref="ToggleLabel"/>
    /// rows, the saved value under the cursor. ESC, or the saved value picked again, is
    /// <see cref="UnchangedNotice"/> and no change (no reconnect, no conversation cleared). The
    /// interrupt needs the wake word: with it off the page never opens
    /// (<see cref="ChatScreen.InterruptNeedsWakeNotice"/>), and the wake word going off takes the
    /// interrupt with it (<see cref="ChatScreen.InterruptOffWithWakeNotice"/>).
    /// </summary>
    private async Task<bool> PickToggleAsync(SettingsField field, AppSettingsData saved, CancellationToken cancellationToken)
    {
        // The interrupt is the wake phrase during a reply: it needs the wake word on, and goes off with it.
        if (field == SettingsField.SttInterrupt && !saved.SttInterrupt && !saved.SttWake)
        {
            Sink.Notice(ChatScreen.InterruptNeedsWakeNotice);
            return false;
        }

        bool was = IsOn(field, saved);
        bool modeChanged = false;
        int? picked;
        // The police's page carried a forbidden-strings button from 2026-10-03 until 2026-12-01 (the user's ask: the Shell tab's row
        // opens the list), so it takes the plain on/off path below.
        if (field == SettingsField.ShellIsolation && OpenIsolationView is { } openView && _pane.Enabled)
        {
            // The isolation page's status under on/off and its purge button (2026-12-01, the user's picks): the status read when the page opens,
            // the size landing in the footer when its walk ends, the button only while there is a container (and, since 2026-12-03, isolation is
            // off: ShellIsolationView.CanPurge); a purge reads the status again.
            int cursor = was ? 0 : 1;
            while (true)
            {
                var view = await openView().ConfigureAwait(false);
                var page = new MenuPage(Crumb(QualifiedName(field)), [ToggleLabel(field, true), ToggleLabel(field, false)], view.CanPurge ? IsolationToggleKeys : PickKeys)
                {
                    Footer = (_, _) => new MenuFooter(string.Join('\n', view.Lines())) { KeepLines = true },
                    FooterRows = IsolationFooterRows,
                };
                // None at all without a container, never null (2026-12-02, the user's hand run: null took the checklists' select all and none,
                // and their keys would have purged).
                IReadOnlyList<MenuButton> buttons = view.CanPurge && PurgeIsolation is not null ? [new MenuButton(IsolationPurgeButton, IsolationPurgeKey)] : [];
                var pressed = await PickChecklistAsync(page, cursor, cancellationToken, buttons).ConfigureAwait(false);
                if (pressed is { Button: >= 0 } button && PurgeIsolation is { } purge)
                {
                    cursor = button.Row;
                    await purge(AskOnPaneAsync, cancellationToken).ConfigureAwait(false);
                    continue;
                }

                picked = pressed?.Row;
                break;
            }
        }
        else if (field == SettingsField.DockerTools && ManageDocker is { } manage && _pane.Enabled)
        {
            // The Docker tools page carries the manage button (2026-10-11, the user's ask, the police's shape): the bare /docker's
            // container list, then the page again; a logs pick there backs the whole stack out (its line run at the idle line).
            var docker = new MenuPage(Crumb(QualifiedName(field)), [ToggleLabel(field, true), ToggleLabel(field, false)], DockerToolsKeys);
            int cursor = was ? 0 : 1;
            while (true)
            {
                var pressed = await PickChecklistAsync(docker, cursor, cancellationToken, DockerToolsButtons).ConfigureAwait(false);
                if (pressed is { Button: >= 0 } button)
                {
                    cursor = button.Row;
                    await manage(cancellationToken).ConfigureAwait(false);
                    continue;
                }

                picked = pressed?.Row;
                break;
            }
        }
        else if (field == SettingsField.WebTools)
        {
            // The Web page carries the browser-mode button (2026-10-04, the user's ask; one cycling button since later on 2026-10-13):
            // a press saves the next mode at once, the picker's own save and notice on the status line, and the page comes back with
            // it shown. The open-browser button (later on 2026-10-13, where the screen has a Browser window) opens it on the home page,
            // the page staying and nothing saved.
            var open = OpenBrowser;
            var web = new MenuPage(Crumb(QualifiedName(field)), [ToggleLabel(field, true), ToggleLabel(field, false)], !_pane.Enabled ? PickKeys : open is null ? WebToggleKeys : WebToggleOpenKeys);
            int cursor = was ? 0 : 1;
            while (true)
            {
                var buttons = WebModeButtons(_settings.Current.WebBrowserMode, open is not null);
                var pressed = await PickChecklistAsync(web, cursor, cancellationToken, buttons).ConfigureAwait(false);
                if (pressed is { Button: >= 0 } button)
                {
                    cursor = button.Row;
                    if (buttons[button.Button].Key == OpenBrowserKey && open is not null)
                    {
                        open();
                        Sink.Notice(OpenedBrowserNotice);
                        continue;
                    }

                    string name = Web.BrowserMode.Next(_settings.Current.WebBrowserMode);
                    Apply(SettingsField.WebBrowserMode, d => d.WebBrowserMode = name);
                    modeChanged = true;
                    continue;
                }

                picked = pressed?.Row;
                break;
            }
        }
        else if (field == SettingsField.CameraTools && CameraWatching is { } watching && SetCameraWatch is { } setWatch)
        {
            // The Camera tool page carries the watch button (2026-10-04, the user's ask): a press starts or stops /camera watch at
            // once, its line on the status line, and the page comes back with the button lit or not. Where there is no camera
            // layer there is no button (the screen leaves both callbacks null). Live, snap and screen came on 2026-10-05 (the user's
            // ask), each run as its chord would be in a pane (CameraChord): live toggles its window with the page open, snap and
            // screen close the pane for the screen to run them, so the picture attaches at the idle line.
            var title = Crumb(QualifiedName(field));
            int cursor = was ? 0 : 1;
            while (true)
            {
                var chord = CameraChord;
                var buttons = CameraButtons(watching(), chord is null ? null : CameraLive?.Invoke(), snap: chord is not null, screen: chord is not null && ScreenOffered);
                var camera = new MenuPage(title, [ToggleLabel(field, true), ToggleLabel(field, false)], _pane.Enabled ? CameraButtonKeys(buttons) : PickKeys);
                var pressed = await PickChecklistAsync(camera, cursor, cancellationToken, buttons).ConfigureAwait(false);
                if (pressed is { Button: >= 0 } button)
                {
                    cursor = button.Row;
                    string? line = buttons[button.Button].Key switch
                    {
                        CameraLiveKey => CameraLiveLine,
                        CameraSnapKey => CameraSnapLine,
                        CameraScreenKey => ScreenLine,
                        _ => null,
                    };
                    if (line is not null && chord is not null)
                    {
                        if (!chord(line))
                        {
                            return true;   // the pane is closed; the screen runs the line
                        }

                        continue;
                    }

                    var (ok, text) = setWatch(!watching());
                    if (ok)
                    {
                        Sink.Notice(text);
                        modeChanged = true;
                    }
                    else
                    {
                        Sink.Error(text);
                    }

                    continue;
                }

                picked = pressed?.Row;
                break;
            }
        }
        else if (OfferedFor(field) is { } offered && _pane.Enabled)
        {
            // The ComfyUI, SQL, Oracle, MySQL, SQLite, PostgreSQL and UNC pages carry the offered button (2026-10-05, the user's ask,
            // the police's shape): the row's own checklist, then the page again with the count read afresh.
            var page = new MenuPage(Crumb(QualifiedName(field)), [ToggleLabel(field, true), ToggleLabel(field, false)], OfferedToggleKeys);
            int cursor = was ? 0 : 1;
            while (true)
            {
                // ComfyUI's row reads "5 of 18 offered" (2026-11-25), and every connection manager's since 2026-11-27: the button,
                // which says offered already, takes the count alone.
                string value = offered.Offered == SettingsField.ComfyWorkflowsOffered
                    ? ComfyOfferedValue(_settings.Current.ComfyWorkflowsOffered, InstalledComfyWorkflows(_settings.ProfileDirectory))
                    : FieldValue(offered.Offered, _settings.Current, _settings.ProfileDirectory) is var shown && shown.EndsWith(OfferedSuffix, StringComparison.Ordinal)
                        ? shown[..^OfferedSuffix.Length]
                        : shown;
                var pressed = await PickChecklistAsync(page, cursor, cancellationToken, OfferedButtons(value)).ConfigureAwait(false);
                if (pressed is { Button: >= 0 } button)
                {
                    cursor = button.Row;
                    modeChanged |= await offered.Edit(cancellationToken).ConfigureAwait(false);
                    continue;
                }

                picked = pressed?.Row;
                break;
            }
        }
        else if (SettingButtonsFor(field) is { } settingButtons && _pane.Enabled)
        {
            // The File, Print, Screen capture, Obsidian, YouTube and Advisors enabled pages carry their settings' buttons (2026-10-09,
            // the user's ask, the offered button's shape; Advisors' on 2026-10-12): the setting's own editor, then the page again with
            // the values read afresh.
            var page = new MenuPage(Crumb(QualifiedName(field)), [ToggleLabel(field, true), ToggleLabel(field, false)], SettingButtonKeys(settingButtons));
            int cursor = was ? 0 : 1;
            while (true)
            {
                var buttons = SettingButtons(settingButtons, _settings.Current, _settings.ProfileDirectory);
                var pressed = await PickChecklistAsync(page, cursor, cancellationToken, buttons).ConfigureAwait(false);
                if (pressed is { Button: >= 0 } button)
                {
                    cursor = button.Row;
                    modeChanged |= await EditFromButtonAsync(settingButtons[button.Button].Target, cancellationToken).ConfigureAwait(false);
                    if (_profileSwitched)
                    {
                        return true;   // an advisor's Switch to profile (2026-11-22): the visit ends; the caller takes the flag
                    }

                    continue;
                }

                picked = pressed?.Row;
                break;
            }
        }
        else
        {
            var page = new MenuPage(Crumb(QualifiedName(field)), [ToggleLabel(field, true), ToggleLabel(field, false)], PickKeys);
            picked = await PickAsync(page, was ? 0 : 1, cancellationToken).ConfigureAwait(false);
        }

        if (picked is not { } index)
        {
            return modeChanged;   // Esc: nothing said (2026-12-20)
        }

        if ((index == 0) == was)
        {
            // A browser mode switched on the Web page is a change of its own, and so is watch mode on the Camera tool page, a
            // checklist changed from an offered button and a setting saved from a setting button: no "unchanged" over its notice.
            return modeChanged || Unchanged();
        }

        return await SetToggleAsync(field, saved, index == 0, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// A toggle flipped by Space on its row (2026-10-04, the UI review: a flip took Enter, an arrow and Enter): saved at once with its
    /// page's notice, under the page's rules — the interrupt needs the wake word, the police going off asks first, the wake word going
    /// off takes the interrupt with it. False for a field that is no toggle, or a flip refused.
    /// </summary>
    internal async Task<bool> FlipAsync(SettingsField field, CancellationToken cancellationToken)
    {
        if (!IsToggle(field))
        {
            return false;
        }

        var saved = _settings.Current;
        if (field == SettingsField.SttInterrupt && !saved.SttInterrupt && !saved.SttWake)
        {
            Sink.Notice(ChatScreen.InterruptNeedsWakeNotice);
            return false;
        }

        return await SetToggleAsync(field, saved, !IsOn(field, saved), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A toggle set to <paramref name="on"/> (its page's pick, or <see cref="FlipAsync"/>): the police's question first, then the save and its notice.</summary>
    private async Task<bool> SetToggleAsync(SettingsField field, AppSettingsData saved, bool on, CancellationToken cancellationToken)
    {
        bool takesInterrupt = field == SettingsField.SttWake && !on && saved.SttInterrupt;
        // Marked shown before the save, which starts the first grant at once (2026-12-02, the notice twice).
        bool isolationOn = field == SettingsField.ShellIsolation && on && IsolationNoticeDue(field);

        Apply(field, data =>
        {
            SetToggle(field, data, on);
            if (field == SettingsField.SttWake && !on)
            {
                data.SttInterrupt = false;
            }
        });
        if (takesInterrupt)
        {
            Sink.Notice(ChatScreen.InterruptOffWithWakeNotice);
        }

        if (field == SettingsField.GradientRules)
        {
            // Put in force at once, as a theme pick is (2026-11-01, plan review D44): a flip raises no SettingsChanges flag, so a pane closed
            // under a reply would otherwise wait for the next unrelated change. The input rules redraw on the pane's tick, this pane's
            // headings on its next render.
            Theme.UseRuleGradient(on);
        }

        if (isolationOn)
        {
            // What a grant does to the user's files, said before it happens (2026-11-30, the shell sandboxing plan's §4): once a run, shared with the
            // first grant's own notice (marked shown above).
            Sink.Notice(NoticeGlyphs.Isolation + Shell.ShellText.IsolationGrantsNotice);
        }

        if (field == SettingsField.ThemedBackground)
        {
            // The same for Themed background (2026-11-17, the admin-themes-render review's #101): it raises no flag either, and the page's
            // ground and ink (Theme.PageGround) read it at each frame.
            Theme.UseThemedBackground(on);
        }

        return true;
    }

    /// <summary>
    /// Asked when <c>Shell › Isolation</c> is turned on here (2026-11-30): the screen marks the grants notice shown for the run and answers whether
    /// grants happen on this system (2026-12-03, the review's #49/#79: Windows' containers only; a Mac's Seatbelt grants nothing, and with no
    /// backend nothing runs). Unset (tests, headless): true.
    /// </summary>
    public Func<bool>? IsolationTurnedOn { get; set; }

    /// <summary>
    /// Whether turning <paramref name="field"/> (Shell › Isolation) on here says the grants notice: not while a flag or variable decides it
    /// (2026-12-03, the review's #49: the save isn't in force), and only where grants happen (<see cref="IsolationTurnedOn"/>, which also marks it shown).
    /// </summary>
    private bool IsolationNoticeDue(SettingsField field) => _overriddenBy(field) is null && (IsolationTurnedOn?.Invoke() ?? true);

    /// <summary>
    /// The <i>Shell › Isolation</i> page's status (2026-12-01, the screen's: the status read off its thread, the size walked in the background);
    /// null for a plain on/off page (tests, headless).
    /// </summary>
    public Func<Task<Shell.ShellIsolationView>>? OpenIsolationView { get; set; }

    /// <summary>Whether the firewall's rules match a hosts list, the internet with it or not (2026-12-24, the screen's: its container's); null draws no state (tests, headless).</summary>
    public Func<IReadOnlyList<Shell.IsolationHost>, bool, Shell.FirewallState>? IsolationRules { get; set; }

    /// <summary>The add command for a hosts list (2026-12-24, the screen's: its container's), or why it couldn't be made; slow, and ended by its token.</summary>
    public Func<IReadOnlyList<Shell.IsolationHost>, bool, CancellationToken, Task<(string? Command, string? Error)>>? IsolationRulesCommand { get; set; }

    /// <summary>The command that takes the hosts' firewall rules out (2026-12-24, the screen's: its container's), or null when there are none.</summary>
    public Func<string?>? IsolationRulesRemoval { get; set; }

    /// <summary>
    /// The hosts page's copy (2026-12-24, the screen's): what <see cref="IsolationRulesCommand"/> or, true last, <see cref="IsolationRulesRemoval"/>
    /// gave to the clipboard, or printed when it can't be.
    /// </summary>
    public Action<string?, string?, bool>? CopyIsolationRules { get; set; }

    /// <summary>Why the hosts' firewall rules can't be taken out now, as a clause, or null (2026-12-25, the screen's: its container's); reads a file.</summary>
    public Func<string?>? IsolationRulesInUse { get; set; }

    /// <summary>
    /// Runs one of the rules' commands as administrator, Windows asking first, true for the one that removes them (2026-12-25, the screen's: its
    /// container's); the task ends when it has. Null where nothing can ask: the page then only copies.
    /// </summary>
    public Func<string, bool, Task<Shell.ElevatedRun>>? RunIsolationRules { get; set; }

    /// <summary>
    /// The purge the isolation page's button runs (2026-12-01, the screen's, shared with <c>/shell isolation purge</c>): asks through the
    /// question it is handed, then removes the container off the screen's thread and says what happened.
    /// </summary>
    public Func<Func<string, CancellationToken, Task<bool>>, CancellationToken, Task>? PurgeIsolation { get; set; }

    /// <summary>A yes/no question on the open pane, the page staying (the police-off and yolo questions' shape).</summary>
    private async Task<bool> AskOnPaneAsync(string question, CancellationToken cancellationToken)
    {
        var page = new MenuPage(question, ConfirmRows, ConfirmKeys) { Hotkeys = ConfirmHotkeys };
        return await PickAsync(page, 0, cancellationToken).ConfigureAwait(false) == 1;
    }

    /// <summary>The value of an on/off setting; false for a field that is not one. The one reader, so <see cref="FieldValue"/> and the picker's cursor agree. Pinned.</summary>
    public static bool IsOn(SettingsField field, AppSettingsData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return field switch
        {
            SettingsField.TtsOutput => data.TtsOutput,
            SettingsField.SttInput => data.SttInput,
            SettingsField.SttWake => data.SttWake,
            SettingsField.SttInterrupt => data.SttInterrupt,
            SettingsField.FileTreeShowSizes => data.FileTreeShowSizes,
            SettingsField.LlmOfferTools => data.LlmOfferTools,
            SettingsField.LlmUseFunVerbs => data.LlmUseFunVerbs,
            SettingsField.LlmOneLocalModel => data.LlmOneLocalModel,
            SettingsField.LlmShowThinking => data.LlmShowThinking,
            SettingsField.TranscriptCommandOutput => data.TranscriptCommandOutput,
            SettingsField.LlmPreserveThinking => data.LlmPreserveThinking,
            SettingsField.LlmSamplingCards => data.LlmSamplingCards,
            SettingsField.SessionSaveThinking => data.SessionSaveThinking,
            SettingsField.WebTools => data.WebTools,
            SettingsField.GitLibTools => data.GitLibTools,
            SettingsField.ObsidianTools => data.ObsidianTools,
            SettingsField.ObsidianAllowDelete => data.ObsidianAllowDelete,
            SettingsField.SqlTools => data.SqlTools,
            SettingsField.OracleTools => data.OracleTools,
            SettingsField.OraclePercentMention => data.OraclePercentMention,
            SettingsField.MySqlTools => data.MySqlTools,
            SettingsField.MySqlPercentMention => data.MySqlPercentMention,
            SettingsField.SqliteTools => data.SqliteTools,
            SettingsField.SqliteSandboxFiles => data.SqliteSandboxFiles,
            SettingsField.SqlitePercentMention => data.SqlitePercentMention,
            SettingsField.DuckDbTools => data.DuckDbTools,
            SettingsField.DuckDbSandboxFiles => data.DuckDbSandboxFiles,
            SettingsField.DuckDbPercentMention => data.DuckDbPercentMention,
            SettingsField.PostgresTools => data.PostgresTools,
            SettingsField.PostgresPercentMention => data.PostgresPercentMention,
            SettingsField.UncTools => data.UncTools,
            SettingsField.UncWrites => data.UncWrites,
            SettingsField.UncStarMention => data.UncStarMention,
            SettingsField.DockerTools => data.DockerTools,
            SettingsField.EventLogTools => data.EventLogTools,
            SettingsField.DockerWrites => data.DockerWrites,
            SettingsField.CameraTools => data.CameraTools,
            SettingsField.CameraKeepInSessions => data.CameraKeepInSessions,
            SettingsField.McpKeepInSessions => data.McpKeepInSessions,
            SettingsField.ScreenTools => data.ScreenTools,
            SettingsField.ScreenPreview => data.ScreenPreview,
            SettingsField.ScreenKeepInSessions => data.ScreenKeepInSessions,
            SettingsField.CameraWatchUnprompted => data.CameraWatchUnprompted,
            SettingsField.BotChatCamera => data.BotChatCamera,
            SettingsField.BotChatRecentContext => data.BotChatRecentContext,
            SettingsField.DockerServers => data.DockerServers,
            SettingsField.DockerServerOneAtATime => data.DockerServerOneAtATime,
            SettingsField.DockerServerStopOnExit => data.DockerServerStopOnExit,
            SettingsField.ComfyTools => data.ComfyTools,
            SettingsField.HomeAssistantTools => data.HomeAssistantTools,
            SettingsField.YouTubeTools => data.YouTubeTools,
            SettingsField.HuggingFaceTools => data.HuggingFaceTools,
            SettingsField.VideoTools => data.VideoTools,
            SettingsField.YouTubeAutoplay => data.YouTubeAutoplay,
            SettingsField.PrintTools => data.PrintTools,
            SettingsField.ComfyReinforceNegatives => data.ComfyReinforceNegatives,
            SettingsField.ComfyShowPrompts => data.ComfyShowPrompts,
            SettingsField.ComfyCaretMention => data.ComfyCaretMention,
            SettingsField.ComfyPictureStrip => data.ComfyPictureStrip,
            SettingsField.Advisors => data.Advisors,
            SettingsField.AdvisorConfirm => data.AdvisorConfirm,
            SettingsField.AnthropicApi => data.AnthropicApi,
            SettingsField.AnthropicApiPromptCaching => data.AnthropicApiPromptCaching,
            SettingsField.ClaudeCodeServer => data.ClaudeCodeServer,
            SettingsField.OpenAIApi => data.OpenAIApi,
            SettingsField.GeminiApi or SettingsField.OpenRouterApi => HostedEntry(field, data).On,
            SettingsField.EmbeddedVision => data.EmbeddedVision,
            SettingsField.EmbeddedVramOnly => data.EmbeddedVramOnly,
            SettingsField.EmbeddedLlmServer => data.EmbeddedLlmServer,
            SettingsField.EmbeddedDrafter => data.EmbeddedDrafter,
            SettingsField.EmbeddedWarmup => data.EmbeddedWarmup,
            SettingsField.BotChatImageAsync => data.BotChatImageAsync,
            SettingsField.BotChatMemory => data.BotChatMemory,
            SettingsField.BotChatVision => data.BotChatVision,
            SettingsField.BotChatMultiEmbeddedKill => data.BotChatMultiEmbeddedKill,
            SettingsField.SqlPercentMention => data.SqlPercentMention,
            SettingsField.LlmCompactShowSummary => data.LlmCompactShowSummary,
            SettingsField.TtsVoicePreview => data.TtsVoicePreview,
            SettingsField.FileTools => data.FileTools,
            SettingsField.ImageTools => data.ImageTools,
            SettingsField.ShoppingTools => data.ShoppingTools,
            SettingsField.MonitorTools => data.MonitorTools,
            SettingsField.TimerTools => data.TimerTools,
            SettingsField.ClockTools => data.ClockTools,
            SettingsField.HelpTools => data.HelpTools,
            SettingsField.PlanGapAskUser => data.PlanGapAskUser,
            SettingsField.CodeAuditAskUser => data.CodeAuditAskUser,
            SettingsField.CodeAuditLowKeepsStreak => data.CodeAuditLowKeepsStreak,
            SettingsField.ConfirmFocusByChange => data.ConfirmFocusByChange,
            SettingsField.CodeAuditWebResearch => data.CodeAuditWebResearch,
            SettingsField.FileDeletesToRecycleBin => data.FileDeletesToRecycleBin,
            SettingsField.FileCheckpoints => data.FileCheckpoints,
            SettingsField.NetworkTools => data.NetworkTools,
            SettingsField.ServiceTools => data.ServiceTools,
            SettingsField.ServiceWrites => data.ServiceWrites,
            SettingsField.TaskTools => data.TaskTools,
            SettingsField.TaskWrites => data.TaskWrites,
            SettingsField.DirectoryTools => data.DirectoryTools,
            SettingsField.AskUser => data.AskUser,
            SettingsField.AskRepeatGuard => data.AskRepeatGuard,
            SettingsField.AgentSkills => data.AgentSkills,
            SettingsField.GlobalSkills => data.GlobalSkills,
            SettingsField.GlobalCommands => data.GlobalCommands,
            SettingsField.WebUi => data.WebUi,
            SettingsField.WebUiCommands => data.WebUiCommands,
            SettingsField.WebUiConnectionDetails => data.WebUiConnectionDetails,
            SettingsField.WebUiBotCheckControl => data.WebUiBotCheckControl,
            SettingsField.WebUiHomeControls => data.WebUiHomeControls,
            SettingsField.WebUiChatControls => data.WebUiChatControls,
            SettingsField.WebUiVoice => data.WebUiVoice,
            SettingsField.WebUiShoppingControls => data.WebUiShoppingControls,
            SettingsField.WebUiYouTubeControls => data.WebUiYouTubeControls,
            SettingsField.WebUiProfileTheme => data.WebUiProfileTheme,
            SettingsField.ExternalSkills => data.ExternalSkills,
            SettingsField.ProjectSkills => data.ProjectSkills,
            SettingsField.ProjectFile => data.ProjectFile,
            SettingsField.TranscriptMarkdown => data.TranscriptMarkdown,
            SettingsField.FileAtMention => data.FileAtMention,
            SettingsField.SkillHashMention => data.SkillHashMention,
            SettingsField.ToolsDollarMention => data.ToolsDollarMention,
            SettingsField.ShowFileDiffs => data.ShowFileDiffs,
            SettingsField.McpServers => data.McpServers,
            SettingsField.ReflectionAutoLearn => data.ReflectionAutoLearn,
            SettingsField.ReflectionIncludesSessions => data.ReflectionIncludesSessions,
            SettingsField.ReflectionYieldsToTurns => data.ReflectionYieldsToTurns,
            SettingsField.ReflectionEditsSupportingFiles => data.ReflectionEditsSupportingFiles,
            SettingsField.HideExitAutocomplete => !data.HideExitAutocomplete,   // shown as "Show /exit in autocomplete" since 2026-10-13
            SettingsField.EmojiPicker => data.EmojiPicker,
            SettingsField.InputGhost => data.InputGhost,
            SettingsField.ClearButton => data.ClearButton,
            SettingsField.MidiInput => data.MidiInput,
            SettingsField.CommandTypoIntercept => data.CommandTypoIntercept,
            SettingsField.KeepMessageHistory => data.KeepMessageHistory,
            SettingsField.ShowHeader => data.ShowHeader,
            SettingsField.ShowWorkingDirectory => data.ShowWorkingDirectory,
            SettingsField.ThemedExternalWindows => data.ThemedExternalWindows,
            SettingsField.ThemedBackground => data.ThemedBackground,
            SettingsField.GradientRules => data.GradientRules,
            SettingsField.ReplyFooter => data.ReplyFooter,
            SettingsField.WebFooter => data.WebFooter,
            SettingsField.CheckForUpdatesAtStart => data.CheckForUpdatesAtStart,
            SettingsField.SessionLogging => data.SessionLogging,
            SettingsField.PrivateAtStart => data.PrivateAtStart,
            SettingsField.PrivateLearning => data.PrivateLearning,
            SettingsField.SessionTool => data.SessionTool,
            SettingsField.SkillEditor => data.ToolsDisabled?.Contains(Llm.Tools.SkillEditorTool.ToolName, StringComparer.Ordinal) != true,   // 2026-11-30
            SettingsField.CommandEditor => data.ToolsDisabled?.Contains(Llm.Tools.CommandEditorTool.ToolName, StringComparer.Ordinal) != true,   // 2026-12-13
            SettingsField.ShellPreferNative => data.ShellPreferNative,
            SettingsField.ShellIsolation => data.ShellIsolation,
            _ => false,
        };
    }

    /// <summary>
    /// The one writer of an on/off setting (the picker's pick); nothing for a field that is not one. Internal since 2026-11-28 (Item #1 of the
    /// /usage cleanup): the Context tab's Off row turns a group's switch on in a copy of the settings to see whether that alone offers it.
    /// </summary>
    internal static void SetToggle(SettingsField field, AppSettingsData data, bool on)
    {
        switch (field)
        {
            case SettingsField.TtsOutput: data.TtsOutput = on; break;
            case SettingsField.SttInput: data.SttInput = on; break;
            case SettingsField.SttWake: data.SttWake = on; break;
            case SettingsField.SttInterrupt: data.SttInterrupt = on; break;
            case SettingsField.FileTreeShowSizes: data.FileTreeShowSizes = on; break;
            case SettingsField.LlmOfferTools: data.LlmOfferTools = on; break;
            case SettingsField.LlmUseFunVerbs: data.LlmUseFunVerbs = on; break;
            case SettingsField.LlmOneLocalModel: data.LlmOneLocalModel = on; break;
            case SettingsField.LlmShowThinking: data.LlmShowThinking = on; break;
            case SettingsField.TranscriptCommandOutput: data.TranscriptCommandOutput = on; break;
            case SettingsField.LlmPreserveThinking: data.LlmPreserveThinking = on; break;
            case SettingsField.LlmSamplingCards: data.LlmSamplingCards = on; break;
            case SettingsField.SessionSaveThinking: data.SessionSaveThinking = on; break;
            case SettingsField.WebTools: data.WebTools = on; break;
            case SettingsField.GitLibTools: data.GitLibTools = on; break;
            case SettingsField.ObsidianTools: data.ObsidianTools = on; break;
            case SettingsField.ObsidianAllowDelete: data.ObsidianAllowDelete = on; break;
            case SettingsField.SqlTools: data.SqlTools = on; break;
            case SettingsField.OracleTools: data.OracleTools = on; break;
            case SettingsField.OraclePercentMention: data.OraclePercentMention = on; break;
            case SettingsField.MySqlTools: data.MySqlTools = on; break;
            case SettingsField.MySqlPercentMention: data.MySqlPercentMention = on; break;
            case SettingsField.SqliteTools: data.SqliteTools = on; break;
            case SettingsField.SqliteSandboxFiles: data.SqliteSandboxFiles = on; break;
            case SettingsField.SqlitePercentMention: data.SqlitePercentMention = on; break;
            case SettingsField.DuckDbTools: data.DuckDbTools = on; break;
            case SettingsField.DuckDbSandboxFiles: data.DuckDbSandboxFiles = on; break;
            case SettingsField.DuckDbPercentMention: data.DuckDbPercentMention = on; break;
            case SettingsField.PostgresTools: data.PostgresTools = on; break;
            case SettingsField.PostgresPercentMention: data.PostgresPercentMention = on; break;
            case SettingsField.UncTools: data.UncTools = on; break;
            case SettingsField.UncWrites: data.UncWrites = on; break;
            case SettingsField.UncStarMention: data.UncStarMention = on; break;
            case SettingsField.DockerTools: data.DockerTools = on; break;
            case SettingsField.EventLogTools: data.EventLogTools = on; break;
            case SettingsField.CameraTools: data.CameraTools = on; break;
            case SettingsField.CameraKeepInSessions: data.CameraKeepInSessions = on; break;
            case SettingsField.McpKeepInSessions: data.McpKeepInSessions = on; break;
            case SettingsField.ScreenTools: data.ScreenTools = on; break;
            case SettingsField.ScreenPreview: data.ScreenPreview = on; break;
            case SettingsField.ScreenKeepInSessions: data.ScreenKeepInSessions = on; break;
            case SettingsField.CameraWatchUnprompted: data.CameraWatchUnprompted = on; break;
            case SettingsField.BotChatCamera: data.BotChatCamera = on; break;
            case SettingsField.BotChatRecentContext: data.BotChatRecentContext = on; break;
            case SettingsField.DockerWrites: data.DockerWrites = on; break;
            case SettingsField.DockerServers: data.DockerServers = on; break;
            case SettingsField.DockerServerOneAtATime: data.DockerServerOneAtATime = on; break;
            case SettingsField.DockerServerStopOnExit: data.DockerServerStopOnExit = on; break;
            case SettingsField.ComfyTools: data.ComfyTools = on; break;
            case SettingsField.HomeAssistantTools: data.HomeAssistantTools = on; break;
            case SettingsField.YouTubeTools: data.YouTubeTools = on; break;
            case SettingsField.HuggingFaceTools: data.HuggingFaceTools = on; break;
            case SettingsField.VideoTools: data.VideoTools = on; break;
            case SettingsField.YouTubeAutoplay: data.YouTubeAutoplay = on; break;
            case SettingsField.PrintTools: data.PrintTools = on; break;
            case SettingsField.ComfyReinforceNegatives: data.ComfyReinforceNegatives = on; break;
            case SettingsField.ComfyShowPrompts: data.ComfyShowPrompts = on; break;
            case SettingsField.ComfyCaretMention: data.ComfyCaretMention = on; break;
            case SettingsField.ComfyPictureStrip: data.ComfyPictureStrip = on; break;
            case SettingsField.Advisors: data.Advisors = on; break;
            case SettingsField.AdvisorConfirm: data.AdvisorConfirm = on; break;
            case SettingsField.AnthropicApi: data.AnthropicApi = on; break;
            case SettingsField.AnthropicApiPromptCaching: data.AnthropicApiPromptCaching = on; break;
            case SettingsField.ClaudeCodeServer: data.ClaudeCodeServer = on; break;
            case SettingsField.OpenAIApi: data.OpenAIApi = on; break;
            case SettingsField.GeminiApi or SettingsField.OpenRouterApi when Llm.Hosted.HostedProviders.ByField(field) is { } hosted:
                data.HostedApis = HostedApis.With(data.HostedApis, hosted.Id, HostedEntry(field, data) with { On = on });
                break;
            case SettingsField.EmbeddedVision: data.EmbeddedVision = on; break;
            case SettingsField.EmbeddedVramOnly: data.EmbeddedVramOnly = on; break;
            case SettingsField.EmbeddedLlmServer: data.EmbeddedLlmServer = on; break;
            case SettingsField.EmbeddedDrafter: data.EmbeddedDrafter = on; break;
            case SettingsField.EmbeddedWarmup: data.EmbeddedWarmup = on; break;
            case SettingsField.BotChatImageAsync: data.BotChatImageAsync = on; break;
            case SettingsField.BotChatMemory: data.BotChatMemory = on; break;
            case SettingsField.BotChatVision: data.BotChatVision = on; break;
            case SettingsField.BotChatMultiEmbeddedKill: data.BotChatMultiEmbeddedKill = on; break;
            case SettingsField.SqlPercentMention: data.SqlPercentMention = on; break;
            case SettingsField.LlmCompactShowSummary: data.LlmCompactShowSummary = on; break;
            case SettingsField.TtsVoicePreview: data.TtsVoicePreview = on; break;
            case SettingsField.FileTools: data.FileTools = on; break;
            case SettingsField.ImageTools: data.ImageTools = on; break;
            case SettingsField.ShoppingTools: data.ShoppingTools = on; break;
            case SettingsField.MonitorTools: data.MonitorTools = on; break;
            case SettingsField.TimerTools: data.TimerTools = on; break;
            case SettingsField.ClockTools: data.ClockTools = on; break;
            case SettingsField.HelpTools: data.HelpTools = on; break;
            case SettingsField.PlanGapAskUser: data.PlanGapAskUser = on; break;
            case SettingsField.CodeAuditAskUser: data.CodeAuditAskUser = on; break;
            case SettingsField.CodeAuditLowKeepsStreak: data.CodeAuditLowKeepsStreak = on; break;
            case SettingsField.ConfirmFocusByChange: data.ConfirmFocusByChange = on; break;
            case SettingsField.CodeAuditWebResearch: data.CodeAuditWebResearch = on; break;
            case SettingsField.FileDeletesToRecycleBin: data.FileDeletesToRecycleBin = on; break;
            case SettingsField.FileCheckpoints: data.FileCheckpoints = on; break;
            case SettingsField.NetworkTools: data.NetworkTools = on; break;
            case SettingsField.ServiceTools: data.ServiceTools = on; break;
            case SettingsField.ServiceWrites: data.ServiceWrites = on; break;
            case SettingsField.TaskTools: data.TaskTools = on; break;
            case SettingsField.TaskWrites: data.TaskWrites = on; break;
            case SettingsField.DirectoryTools: data.DirectoryTools = on; break;
            case SettingsField.AskUser: data.AskUser = on; break;
            case SettingsField.AskRepeatGuard: data.AskRepeatGuard = on; break;
            case SettingsField.AgentSkills: data.AgentSkills = on; break;
            case SettingsField.GlobalSkills: data.GlobalSkills = on; break;
            case SettingsField.GlobalCommands: data.GlobalCommands = on; break;
            case SettingsField.WebUi: data.WebUi = on; break;
            case SettingsField.WebUiCommands: data.WebUiCommands = on; break;
            case SettingsField.WebUiConnectionDetails: data.WebUiConnectionDetails = on; break;
            case SettingsField.WebUiBotCheckControl: data.WebUiBotCheckControl = on; break;
            case SettingsField.WebUiHomeControls: data.WebUiHomeControls = on; break;
            case SettingsField.WebUiChatControls: data.WebUiChatControls = on; break;
            case SettingsField.WebUiVoice: data.WebUiVoice = on; break;
            case SettingsField.WebUiShoppingControls: data.WebUiShoppingControls = on; break;
            case SettingsField.WebUiYouTubeControls: data.WebUiYouTubeControls = on; break;
            case SettingsField.WebUiProfileTheme: data.WebUiProfileTheme = on; break;
            case SettingsField.ExternalSkills: data.ExternalSkills = on; break;
            case SettingsField.ProjectSkills: data.ProjectSkills = on; break;
            case SettingsField.ProjectFile: data.ProjectFile = on; break;
            case SettingsField.TranscriptMarkdown: data.TranscriptMarkdown = on; break;
            case SettingsField.FileAtMention: data.FileAtMention = on; break;
            case SettingsField.SkillHashMention: data.SkillHashMention = on; break;
            case SettingsField.ToolsDollarMention: data.ToolsDollarMention = on; break;
            case SettingsField.ShowFileDiffs: data.ShowFileDiffs = on; break;
            case SettingsField.McpServers: data.McpServers = on; break;
            case SettingsField.ReflectionAutoLearn: data.ReflectionAutoLearn = on; break;
            case SettingsField.ReflectionIncludesSessions: data.ReflectionIncludesSessions = on; break;
            case SettingsField.ReflectionYieldsToTurns: data.ReflectionYieldsToTurns = on; break;
            case SettingsField.ReflectionEditsSupportingFiles: data.ReflectionEditsSupportingFiles = on; break;
            case SettingsField.HideExitAutocomplete: data.HideExitAutocomplete = !on; break;   // on shows /exit (2026-10-13)
            case SettingsField.EmojiPicker: data.EmojiPicker = on; break;
            case SettingsField.InputGhost: data.InputGhost = on; break;
            case SettingsField.ClearButton: data.ClearButton = on; break;
            case SettingsField.MidiInput: data.MidiInput = on; break;
            case SettingsField.CommandTypoIntercept: data.CommandTypoIntercept = on; break;
            case SettingsField.KeepMessageHistory: data.KeepMessageHistory = on; break;
            case SettingsField.ShowHeader: data.ShowHeader = on; break;
            case SettingsField.ShowWorkingDirectory: data.ShowWorkingDirectory = on; break;
            case SettingsField.ThemedExternalWindows: data.ThemedExternalWindows = on; break;
            case SettingsField.ThemedBackground: data.ThemedBackground = on; break;
            case SettingsField.GradientRules: data.GradientRules = on; break;
            case SettingsField.ReplyFooter: data.ReplyFooter = on; break;
            case SettingsField.WebFooter: data.WebFooter = on; break;
            case SettingsField.CheckForUpdatesAtStart: data.CheckForUpdatesAtStart = on; break;
            case SettingsField.SessionLogging: data.SessionLogging = on; break;
            case SettingsField.PrivateAtStart: data.PrivateAtStart = on; break;
            case SettingsField.PrivateLearning: data.PrivateLearning = on; break;
            case SettingsField.SessionTool: data.SessionTool = on; break;
            case SettingsField.SkillEditor: data.ToolsDisabled = ToolsText.SetOff(data.ToolsDisabled ?? [], Llm.Tools.SkillEditorTool.ToolName, !on); break;   // sets, never flips (2026-11-30)
            case SettingsField.CommandEditor: data.ToolsDisabled = ToolsText.SetOff(data.ToolsDisabled ?? [], Llm.Tools.CommandEditorTool.ToolName, !on); break;   // 2026-12-13
            case SettingsField.ShellPreferNative: data.ShellPreferNative = on; break;
            case SettingsField.ShellIsolation: data.ShellIsolation = on; break;
        }
    }

    /// <summary>
    /// One row of an on/off picker: <c>on</c> or <c>off</c>, padded to four, and what it means for the field. Shell isolation says <c>isolated</c> or
    /// <c>unisolated</c> (2026-12-04, the user's ask, <see cref="Shell.ShellText.IsolationState"/>), padded to the longer. Pinned.
    /// </summary>
    public static string ToggleLabel(SettingsField field, bool on, bool marked = false)
    {
        bool isolation = field == SettingsField.ShellIsolation;
        string word = isolation ? Shell.ShellText.IsolationState(on) : on ? "on" : "off";
        int pad = isolation ? Shell.ShellText.UnisolatedWord.Length + 1 : 4;
        string head = Glyphed(ValueGlyph(field, on ? "on" : "off")) + word.PadRight(pad);
        return (marked ? Theme.MarkedMarkup(head) : Markup.Escape(head)) + Theme.DimMarkup(ToggleDescribe(field, on));   // marked: /hf's saved one (2026-12-09)
    }   // a glyph first where the field has one (2026-12-02: Shell isolation's)

    /// <summary>
    /// What <c>on</c> and <c>off</c> mean for each on/off setting, one sentence each, after the word on
    /// the picker's row (2026-09-17); empty for a field that is not a toggle. Pinned.
    /// </summary>
    public static string ToggleDescribe(SettingsField field, bool on) => field switch
    {
        SettingsField.TranscriptMarkdown => on ? "replies are rendered as Markdown" : "replies stream as plain text",
        SettingsField.LlmOfferTools => on ? "the model gets the tools; a change starts a new conversation" : "no tools at all; a change starts a new conversation",
        SettingsField.LlmUseFunVerbs => on ? "the thinking spinner shows a random verb" : "the spinner says “thinking”",
        SettingsField.LlmOneLocalModel => OperatingSystem.IsMacOS()   // no Docker servers on a Mac (2026-11-11, the review of the one-local-model change)
            ? on ? "picking another server unloads the embedded model" : "the embedded model stays loaded beside another server"
            : on ? "the embedded model and containers make way for another local model" : "local models can run side by side",
        SettingsField.LlmShowThinking => on ? "thinking shown in chat" : "thinking not shown in chat",
        SettingsField.TranscriptCommandOutput => on ? "a running command's output shown in chat" : "a running command's output not shown in chat",
        SettingsField.LlmPreserveThinking => on ? "every turn's thinking goes back to the server" : "only the current turn's thinking goes back to the server",
        SettingsField.LlmSamplingCards => on ? "a known model's card values by mode, under your own; local servers only" : "no card values sent",
        SettingsField.SessionSaveThinking => on ? "thinking is saved with the session" : "thinking is not saved with the session",
        SettingsField.TtsOutput => on ? "replies are read aloud" : "replies are text only",
        SettingsField.TtsVoicePreview => on ? "the voice pickers speak the highlighted voice" : "the voice pickers are silent",
        SettingsField.SttInput => on ? "the push-to-talk key records a spoken message" : "the microphone is off",
        SettingsField.SttWake => on ? "saying the wake phrase at the idle line starts listening" : "only the push-to-talk key listens",
        SettingsField.SttInterrupt => on ? "the wake phrase during a spoken reply stops it" : "a spoken reply plays to its end",
        SettingsField.AskUser => on ? "ask user enabled" : "ask user disabled",
        SettingsField.AskRepeatGuard => on ? "a repeated ask after a decline is refused" : "a repeated ask is shown again",
        SettingsField.FileTools => on ? "file tools enabled" : "file tools disabled",
        SettingsField.ImageTools => on ? "image tools enabled" : "image tools disabled",
        SettingsField.ShoppingTools => on ? "shopping tools enabled" : "shopping tools disabled",
        SettingsField.MonitorTools => on ? "monitor tools enabled" : "monitor tools disabled",
        SettingsField.TimerTools => on ? "timer tools enabled" : "timer tools disabled",
        SettingsField.ClockTools => on ? "clock tools enabled" : "clock tools disabled",
        SettingsField.HelpTools => on ? "help tools enabled" : "help tools disabled",
        SettingsField.PlanGapAskUser => on ? "a gap pass may ask you, take a photo or capture the screen" : "a gap pass never waits on you; your calls go in as open questions",
        SettingsField.CodeAuditAskUser => on ? "an audit pass may ask you, take a photo or capture the screen" : "an audit pass never waits on you; questions go in the report",
        SettingsField.CodeAuditLowKeepsStreak => on ? "a pass with only low changes keeps the clean streak, from the next audit" : "any change restarts the clean streak, from the next audit",
        SettingsField.ConfirmFocusByChange => on ? "a pass after a clean one looks at what the last change touched" : "a pass after a clean one takes the next area in turn",
        SettingsField.CodeAuditWebResearch => on ? "an audit pass may search and read the web" : "an audit pass stays off the web",
        SettingsField.FileDeletesToRecycleBin => on ? "deleted files go to the " + Files.FileText.RecycleBinName : "deleted files skip the " + Files.FileText.RecycleBinName,
        SettingsField.FileCheckpoints => on ? "file checkpoints kept for /undo and /rewind" : "no new file checkpoints; those kept can still be put back",
        SettingsField.NetworkTools => on ? "network tools enabled" : "network tools disabled",
        SettingsField.ServiceTools => on ? "service tools enabled" : "service tools disabled",
        SettingsField.ServiceWrites => on ? "the model may change services each computer allows, asking first" : "services are read-only for the model",
        SettingsField.TaskTools => on ? "task tools enabled" : "task tools disabled",
        SettingsField.TaskWrites => on ? "the model may change tasks each computer allows, asking first" : "tasks are read-only for the model",
        SettingsField.DirectoryTools => on ? "directory tools enabled" : "directory tools disabled",
        SettingsField.FileTreeShowSizes => on ? "/tree and /vault show each file's size" : "/tree and /vault list names only",
        SettingsField.WebTools => on ? "web tools enabled" : "web tools disabled",
        SettingsField.GitLibTools => on ? "gitlib tools enabled" : "gitlib tools disabled",
        SettingsField.ObsidianTools => on ? "Obsidian tools enabled" : "Obsidian tools disabled",
        SettingsField.ObsidianAllowDelete => on ? "vault_delete may move a note or attachment to the vault's .trash" : "vault_delete is disabled",
        SettingsField.SqlTools => on ? "SQL tools enabled" : "SQL tools disabled",
        SettingsField.OracleTools => on ? "Oracle tools enabled" : "Oracle tools disabled",
        SettingsField.OraclePercentMention => on ? "% and part of a name lists the Oracle connections on the line" : "% lists no Oracle connection",
        SettingsField.MySqlTools => on ? "MySQL tools enabled" : "MySQL tools disabled",
        SettingsField.MySqlPercentMention => on ? "% and part of a name lists the MySQL connections on the line" : "% lists no MySQL connection",
        SettingsField.SqliteTools => on ? "SQLite tools enabled" : "SQLite tools disabled",
        SettingsField.SqliteSandboxFiles => on ? "a SQLite file in the working directory can be named by its path" : "only the databases of sqlite.json",
        SettingsField.SqlitePercentMention => on ? "% and part of a name lists the SQLite databases on the line" : "% lists no SQLite database",
        SettingsField.DuckDbTools => on ? "DuckDB tools enabled" : "DuckDB tools disabled",
        SettingsField.DuckDbSandboxFiles => on ? "a DuckDB or data file in the working directory can be named by its path" : "only the databases of duckdb.json",
        SettingsField.DuckDbPercentMention => on ? "% and part of a name lists the DuckDB databases on the line" : "% lists no DuckDB database",
        SettingsField.PostgresTools => on ? "PostgreSQL tools enabled" : "PostgreSQL tools disabled",
        SettingsField.PostgresPercentMention => on ? "% and part of a name lists the PostgreSQL connections on the line" : "% lists no PostgreSQL connection",
        SettingsField.UncTools => on ? "UNC tools enabled" : "UNC tools disabled",
        SettingsField.UncWrites => on ? "readwrite shares can be changed" : "every share is read-only",
        SettingsField.UncStarMention => on ? "* and part of a name lists the UNC shares on the line" : "* is ordinary text",
        SettingsField.DockerTools => on ? "docker tools enabled" : "docker tools disabled",   // the user's wording, 2026-10-03
        SettingsField.EventLogTools => on ? "event log tools enabled" : "event log tools disabled",
        SettingsField.CameraTools => on ? "camera tool enabled" : "camera tool disabled",   // the user's wording, 2026-10-03
        SettingsField.CameraKeepInSessions => on ? "stored sessions keep the camera's pictures" : "stored sessions name the photos; files stay in the camera folder",
        SettingsField.ScreenTools => on ? "screen capture tool enabled" : "screen capture tool disabled",
        SettingsField.ScreenPreview => on ? "the viewer shows each screenshot sent" : "screenshots are sent without a preview",
        SettingsField.ScreenKeepInSessions => on ? "stored sessions keep the screenshots" : "stored sessions name the screenshots; files stay in the screen folder",
        SettingsField.CameraWatchUnprompted => on ? "watch mode shows the model a change by itself, now and then" : "watch mode's changes ride your next message",
        SettingsField.BotChatCamera => on ? "each bot sees a fresh picture from your camera (vision models)" : "the bots do not see your camera",
        SettingsField.BotChatRecentContext => on ? "the bots are told the last messages of this chat" : "the bots start fresh on the topic",
        SettingsField.DockerWrites => on ? "the model may start, stop, pull and prune, each change asking first" : "the model may only look at Docker",
        SettingsField.DockerServers => OperatingSystem.IsMacOS()   // a Mac says why, 2026-10-11 (Docker Desktop's VM has no GPU)
            ? on ? "needs Windows: Docker Desktop on a Mac passes no GPU to containers" : "no Docker servers; they need Windows (no GPU in Docker on a Mac)"
            : on ? "/server offers the chosen containers" : "no Docker servers; this run's containers stop at the reconnect",
        SettingsField.DockerServerOneAtATime => on ? "starting a container stops the other chosen ones" : "chosen containers can run side by side",
        SettingsField.DockerServerStopOnExit => on ? "after a start, the exit stops the running chosen containers" : "the chosen containers keep running after the app exits",
        SettingsField.ComfyTools => on ? "ComfyUI tools enabled" : "ComfyUI tools disabled",
        SettingsField.HomeAssistantTools => on ? "ha tools enabled" : "ha tools disabled",   // the user's wording, 2026-10-03
        SettingsField.YouTubeTools => on ? "YouTube tools enabled" : "YouTube tools disabled",
        SettingsField.HuggingFaceTools => on ? "Hugging Face tools enabled" : "Hugging Face tools disabled",
        SettingsField.VideoTools => on ? "video tools enabled" : "video tools disabled",
        SettingsField.YouTubeAutoplay => on ? "a played video starts at once" : "a played video waits until you or the model press play",
        SettingsField.PrintTools => on ? "print tool enabled" : "print tool disabled",   // the user's wording, 2026-10-03
        SettingsField.ComfyReinforceNegatives => on ? "the model adds a few opposite tags to a workflow's negative prompt" : "the workflow's negative prompt is left as it is",
        SettingsField.ComfyShowPrompts => on ? "the prompts and parameters sent to ComfyUI show under each picture" : "just the picture's line",
        SettingsField.ComfyCaretMention => on ? "^ and part of a name lists the offered workflows on the line" : "^ is ordinary text",
        SettingsField.ComfyPictureStrip => on ? "the session's pictures in a strip above the input line" : "no strip",
        SettingsField.Advisors => on ? "the model may consult the advisors; /advisor works either way" : "no advisor tool; /advisor still asks",
        SettingsField.AdvisorConfirm => on ? "each neon_advisor call waits for your yes" : "neon_advisor runs without asking",
        SettingsField.AnthropicApi => on ? "/server offers the Anthropic API while a key is set (billed per message)" : "the Anthropic API is not offered",
        SettingsField.AnthropicApiPromptCaching => on ? "the prompt and conversation are cached between requests (cheaper)" : "every request is billed in full",
        SettingsField.ClaudeCodeServer => on ? "/server offers Claude Code, run with the app's tools, not its own" : "Claude Code is not offered as a server; a running one stops",
        SettingsField.OpenAIApi => on ? "/server offers the OpenAI API while a key is set (billed per message)" : "the OpenAI API is not offered",
        SettingsField.GeminiApi or SettingsField.OpenRouterApi => Llm.Hosted.HostedText.Flipped(Llm.Hosted.HostedProviders.ByField(field)!, on),
        SettingsField.EmbeddedVision => on ? "the embedded model loads its vision projector and reads images" : "the embedded model reads text alone; about 1 GB less memory",
        SettingsField.EmbeddedVramOnly => on ? "every layer on the GPU; a load that spills into system RAM is refused" : "a model too big for VRAM may run partly from system RAM, slowly",
        SettingsField.EmbeddedLlmServer => on ? "/server offers the embedded models" : "no embedded models in /server; a running one stops",
        SettingsField.EmbeddedDrafter => on ? "the embedded model drafts ahead with its drafter (faster, same answers)" : "the embedded model decodes one token at a time, no drafter loaded",
        SettingsField.EmbeddedWarmup => on ? "reads the prompt ahead after each load, so the first reply comes sooner" : "the first message after a load reads the whole prompt",
        SettingsField.BotChatImageAsync => on ? "the next bot answers while the picture renders" : "the chat waits for each picture",
        SettingsField.BotChatMemory => on ? "the bots remember (Botchat memory mode says whose memories)" : "the bots remember nothing",
        SettingsField.BotChatVision => on ? "each bot sees the pictures shown since it last spoke (vision models)" : "the bots see text alone",
        SettingsField.BotChatMultiEmbeddedKill => on ? "the extra servers stop when the botchat ends" : "extra servers stay up for later botchats until /botchat --kill or exit",
        SettingsField.SqlPercentMention => on ? "% and part of a name lists the SQL connections on the line" : "% lists no SQL connection",
        SettingsField.LlmCompactShowSummary => on ? "the summary or the pruned results, then how many messages were kept" : "just the one compact notice",
        SettingsField.AgentSkills => on ? "the skills catalog, load_skill and skill_editor are offered" : "no skills reach the model",   // the notes their own since 2026-11-30
        SettingsField.GlobalSkills => on ? "every profile's global skills are read too" : "only this profile's skills; the global ones are hidden and left alone",
        SettingsField.GlobalCommands => on ? "every profile's global commands are read too" : "only this profile's commands; the global ones are hidden and left alone",
        SettingsField.WebUi => on ? "web server enabled" : "web server disabled",   // the user's wording, 2026-10-14
        SettingsField.WebUiCommands => on ? "the page runs the commands it may, and completes them" : "the page sends messages; its dropdown offers the mentions alone",
        SettingsField.WebUiConnectionDetails => on ? "the page's dropdown shows the % and * connections' notes" : "the page's dropdown names the connections alone",
        SettingsField.WebUiBotCheckControl => on ? "a page's bot check card shows the Browser window and drives it" : "a page's bot check card can only allow or give up",
        SettingsField.WebUiHomeControls => on ? "the Home tab toggles, runs scenes, asks Assist and plays the video" : "there is no Home tab",
        SettingsField.WebUiChatControls => on ? "the page has its Chat tab" : "there is no Chat tab, and no voice; / goes to the first tab that is on",
        SettingsField.WebUiVoice => on ? "the Chat tab has 🎤 and 🔊; the voice models load while the tab is on" : "the Chat tab has no voice",
        SettingsField.WebUiShoppingControls => on ? "the Shopping tab adds, ticks, changes and removes lines, picks the store" : "there is no Shopping tab",
        SettingsField.WebUiYouTubeControls => on ? "the Video tab plays videos and keeps the saved list" : "there is no Video tab; webui-window plays in the video window",
        SettingsField.WebUiProfileTheme => on ? "the pages wear the profile's theme" : "the pages keep their own look",
        SettingsField.ProjectSkills => on ? "the repo's skills are read once you trust them" : "no project skills; saved trust is kept",
        SettingsField.ExternalSkills => on ? (OperatingSystem.IsMacOS() ? "~/.agents/skills is read too" : "%USERPROFILE%\\.agents\\skills is read too") : "no external skills",   // the Mac's home, 2026-10-06
        SettingsField.ProjectFile => on ? "use the working directory's NEON.md, AGENTS.md or CLAUDE.md" : "project files in the working directory are ignored",   // the user's wording, 2026-10-01; CLAUDE.md 2026-10-18 (reworded to fit the row's 72)
        SettingsField.FileAtMention => on ? "@ and part of a name lists the working directory's files on the line" : "@ is ordinary text; paths after a command still complete",
        SettingsField.SkillHashMention => on ? "# and part of a name lists the loaded skills on the line" : "# is ordinary text",
        SettingsField.ToolsDollarMention => on ? "$ and part of a name lists the offered tools on the line" : "$ is ordinary text",
        SettingsField.ShowFileDiffs => on ? "a file edit shows its diff under its line" : "a file edit shows its one line",
        SettingsField.McpServers => on ? "the configured MCP servers connect and their tools are offered" : "no MCP server is started; the pane still lists the config",
        SettingsField.McpKeepInSessions => on ? "saved sessions keep the pictures MCP tools return" : "saved sessions name an MCP tool's pictures instead of keeping them",
        SettingsField.ReflectionAutoLearn => on ? "automatic reflection enabled" : "automatic reflection disabled",
        SettingsField.ReflectionIncludesSessions => on ? "a reflection can read past sessions for insights" : "a reflection reads the conversation on screen alone",
        SettingsField.ReflectionYieldsToTurns => on ? "a turn pauses a running reflection which may resume after the turn" : "reflections run asynchronously (when the model allows)",
        SettingsField.ReflectionEditsSupportingFiles => on ? "a reflection may write a skill's supporting files" : "a reflection writes a skill's SKILL.md alone",
        SettingsField.HideExitAutocomplete => on ? "show '/exit' in the autocomplete list" : "hide '/exit' from the autocomplete list",
        SettingsField.EmojiPicker => on ? "the draft row's ☺ opens the emoji picker" : "no emoji button on the draft row",
        SettingsField.InputGhost => on ? "the empty input row shows its dim ghost text" : "the empty input row stays clean",
        SettingsField.ClearButton => on ? "the draft row's ✕ clears the draft" : "no clear button on the draft row",
        SettingsField.MidiInput => on ? "learned MIDI buttons do what they are bound to" : "the MIDI devices are let go",
        SettingsField.CommandTypoIntercept => on ? "a command typed without its slash or with extra ones offers the command" : "a command typed without its slash or with extra ones is sent as typed",
        SettingsField.KeepMessageHistory => on ? "message history enabled" : "message history disabled",
        SettingsField.ShowHeader => on ? "show the header" : "hide the header",
        SettingsField.ShowWorkingDirectory => on ? "show the working directory in the header" : "hide the working directory in the header",
        SettingsField.ThemedExternalWindows => on ? "theme the external windows" : "keep the external windows black",
        SettingsField.ThemedBackground => on ? "theme the terminal's background" : "keep the terminal profile's background",
        SettingsField.GradientRules => on ? "shade the rules along the theme's gradient" : "keep the rules flat",
        SettingsField.ReplyFooter => on ? "a dim line under each reply: time, tokens, speed, tool calls, model" : "no line under replies",
        SettingsField.WebFooter => on ? "a dim 📚 line under a reply: the pages, files and searches it used" : "no sources line under replies",
        SettingsField.CheckForUpdatesAtStart => on ? "asks GitHub for a new version at every launch" : "no request at start; /update still works by hand",
        SettingsField.SessionLogging => on ? "every turn is written to the session store, except a private one's" : "nothing is written; stored sessions can still be restored or purged",
        SettingsField.PrivateAtStart => on ? "every conversation starts private: nothing of it is saved" : "conversations are saved as Session logging says",
        SettingsField.PrivateLearning => on ? "a private conversation may learn skills and save memories" : "a private conversation learns nothing and saves no memory",
        SettingsField.SessionTool => on ? "the model can search, list and read this profile's earlier sessions" : "the model never sees an earlier session",
        SettingsField.SkillEditor => on ? "the model may create and update skills during a turn" : "the model reads skills only; reflection and /learn still write",
        SettingsField.CommandEditor => on ? "the model writes commands, asking each time" : "the model can't write commands",
        SettingsField.ShellPreferNative => on ? "a command a native tool covers is sent back to that tool first" : "the shell runs whatever it is given",
        SettingsField.ShellIsolation => on ? "shell commands run isolated in the working folder" : "shell commands run with your own rights",
        _ => "",
    };

    /// <summary>The TTS-source picker under the settings list: one <see cref="TtsSourceLabel"/> row per <see cref="Speech.TtsSource.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickTtsSourceAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.TtsSource)), Speech.TtsSource.Names.Select(TtsSourceLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Array.IndexOf(Speech.TtsSource.Names, saved.TtsSource), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = Speech.TtsSource.Names[index];
        Apply(SettingsField.TtsSource, d => d.TtsSource = name);
        return true;
    }

    /// <summary>The backend picker under the settings list (2026-09-29): one row per <see cref="NeonSidekick.EmbeddedLlm.EmbeddedBackends.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickEmbeddedBackendAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var names = NeonSidekick.EmbeddedLlm.EmbeddedBackends.Names;
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.EmbeddedBackend)), names.Select(EmbeddedBackendLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Math.Max(0, Array.FindIndex(names, n => string.Equals(n, saved.EmbeddedBackend, StringComparison.OrdinalIgnoreCase))), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = names[index];
        Apply(SettingsField.EmbeddedBackend, d => d.EmbeddedBackend = name);
        return true;
    }

    /// <summary>A backend picker row: the name padded, then what it means, dim. Pinned. A Mac's two rows (2026-10-07) both mean Metal.</summary>
    public static string EmbeddedBackendLabel(string name) => Markup.Escape(name.PadRight(8)) + Theme.DimMarkup(name switch
    {
        "cuda" => "NVIDIA GPUs (driver 580 or newer)",
        "vulkan" => "any GPU: NVIDIA, AMD, Intel",
        "cpu" => "no GPU; slow",
        "metal" => "the Apple Silicon GPU",
        _ when OperatingSystem.IsMacOS() => "Metal, the Apple Silicon GPU",
        _ => "CUDA with an NVIDIA driver, else Vulkan, else the CPU",
    });

    /// <summary>
    /// The embedded model's catalog (2026-09-29): one row per model with its size and state. An installed one offers Use now,
    /// Remove (after a yes) and Back; any other, Install with what it downloads, and Back — and Remove too when part of it
    /// is on disk (later that day, the user's ask: a paused download thrown away). Use now and Install hand the model to the
    /// screen (<see cref="TakePendingEmbeddedModel"/>) and return true, which closes the pane; a removal stays.
    /// The title row carries the filters (later on 2026-09-29, the user's ask: <see cref="NeonSidekick.EmbeddedLlm.EmbeddedModelFilter"/>):
    /// a press thins the rows and keeps the cursor on its model while it is still shown; a model's own page keeps them. Every visit starts
    /// with none lit but <c>size: fits</c> since 2026-12-02 (the user's ask; <see cref="NeonSidekick.EmbeddedLlm.EmbeddedModelFilter.ForCatalog"/>),
    /// where marks can be given and the model in use is ✅ or ⚠️ (else <c>any</c>, so its row shows). Sort size (2026-09-30, the user's ask)
    /// orders the rows by size, smallest first.
    /// Since 2026-12-09 (Items #4, #5, #6 and #15, the user's picks): typing filters the rows (name, quantization, id, state word), the buttons answer
    /// Alt+letter; the model in use is marked. Since 2026-12-10 (Items #8, #10, #12 and #13, the user's picks) the order is the control row (KV and
    /// VRAM budget │ the filter buttons, two rows when their widest titles don't fit, <see cref="ControlRowJoins"/>), a blank, the rows, a blank and the
    /// legend of what the shown rows carry (🤗 <c>hf</c> for your catalog's models, their column), ending with the GPU size.
    /// Since 2026-12-23 (the user's asks, with <c>/catalog</c>) its title is <see cref="EmbeddedCatalogCrumb"/> from every door, and opened alone
    /// (<c>/catalog</c>, <c>/hf</c>'s jump) its hint ends in <c>Esc = close</c>.
    /// </summary>
    internal async Task<bool> PickEmbeddedModelAsync(CancellationToken cancellationToken)
    {
        if (EmbeddedLlm is not { } embedded || embedded.Catalog.Count == 0)
        {
            Sink.Notice(NoEmbeddedModelNotice);
            return Unchanged();
        }

        var effective = EffectiveNow();
        // The saved embedded model, when there is one (later on 2026-09-30, the user's pick): the cursor starts on it, and an
        // uncensored build lights uncensored, so its row shows.
        var inUse = NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(effective.LlmUrl) ? NeonSidekick.EmbeddedLlm.EmbeddedModelCatalog.Find(effective.LlmModel, embedded.Catalog) : null;
        var marks = FitMarks();   // read once at the open (2026-11-16, #43); first, since the filter starts from them (2026-12-02)
        var filter = NeonSidekick.EmbeddedLlm.EmbeddedModelFilter.ForCatalog(inUse, marks.CanFit ? marks.Fit : null);
        int cursor = inUse is null ? 0 : Math.Max(0, embedded.Catalog.ToList().IndexOf(inUse));   // the catalog index under the cursor
        if (_catalogOpensOn is { } jumped)
        {
            // The jump from /hf's model page (2026-12-09, Item #19): the cursor on that model, shown whatever the filter buttons say.
            _catalogOpensOn = null;
            cursor = Math.Max(0, embedded.Catalog.ToList().FindIndex(m => string.Equals(m.Id, jumped.Id, StringComparison.OrdinalIgnoreCase)));
            filter = NeonSidekick.EmbeddedLlm.EmbeddedModelFilter.ForCatalog(embedded.Catalog[cursor], marks.CanFit ? marks.Fit : null);
        }

        // The row marked in use (2026-12-09, Item #5, the user's pick): the running model, else the saved one.
        var marked = RunningContext?.Invoke() is { } runningNow ? NeonSidekick.EmbeddedLlm.EmbeddedModelCatalog.Find(runningNow.ModelId, embedded.Catalog) ?? inUse : inUse;
        string text = "";   // the typed filter (2026-12-09, Item #4), kept across a model's page and a button press
        string keys = _openOnly ? MenuFilter.Closing(EmbeddedModelsKeys) : EmbeddedModelsKeys;
        while (true)
        {
            // Every row laid out over the whole catalog, so a filter does not move the columns.
            var labels = EmbeddedModelLabels(embedded.Catalog, embedded.State, m => embedded.BytesToDownload(m, EffectiveNow().EmbeddedDrafter), marks.Fit,
                marks.Context is { } cell ? m => cell(EmbeddedCatalogRow(m)) : null, marked, m => DownloadWordsOf(embedded.ModelsDirectory, m));
            var passing = filter.Arrange(Enumerable.Range(0, embedded.Catalog.Count).Where(i => filter.Matches(embedded.Catalog[i], embedded.State(embedded.Catalog[i]).IsInstalled, marks.Fit)).ToList(), i => embedded.Catalog[i]);
            var shown = passing.Where(i => EmbeddedModelMatches(text, embedded.Catalog[i], embedded.State(embedded.Catalog[i]))).ToList();
            bool paned = _pane.Enabled;
            // The block over the rows (2026-12-10, Item #10): the control row (one row or two), a blank; the legend under the rows after a blank,
            // only while rows show and the pane is up (the prompt path has no notes: legend lines would be rows to pick). Notes, never stops.
            bool joined = ControlRowJoins(NeonSidekick.EmbeddedLlm.EmbeddedModelFilter.WidestButtons(withInstalled: true), _pane.ListWidth(false));
            List<string> block = paned ? [.. Enumerable.Repeat("", joined ? 1 : 2), ""] : [];
            var legendRows = paned && shown.Count > 0
                ? FitLegendRows(marks, [.. shown.Select(i => embedded.Catalog[i])], shown.Select(i => marks.Fit?.Invoke(embedded.Catalog[i])), uncensored: true, yours: true)
                : [];
            List<string> legend = legendRows.Count > 0 ? ["", .. legendRows] : [];
            List<string> rows = shown.Count > 0 ? [.. shown.Select(i => labels[i])]
                : text.Length > 0 ? [MenuFilter.NoMatchRow(text)] : [Theme.DimMarkup(NeonSidekick.EmbeddedLlm.EmbeddedLlmText.NoFilterMatch)];
            int legendAt = block.Count + rows.Count;
            var page = new MenuPage(EmbeddedCatalogCrumb, [.. block, .. rows, .. legend], MenuFilter.HintBeforeEsc(keys, text))
            {
                Placeholder = shown.Count == 0,
                Filter = paned ? text : null,
                Caption = MenuFilter.CaptionOrNull(text, shown.Count, passing.Count),
                Notes = block.Count + legend.Count > 0 ? Enumerable.Range(0, block.Count).Concat(Enumerable.Range(legendAt, legend.Count)).ToHashSet() : null,
                ButtonsAt = paned ? 0 : null,
                // The control rows and the blank under them hold still while the models scroll (2026-12-12, the user's ask: Item #31 reached
                // /server's embedded-only list first, and this page's KV, budget and filter rows still scrolled off with the models).
                PinnedRows = paned && shown.Count > 0 ? block.Count : 0,
            };
            // The settings buttons │ the filter buttons on one row (2026-12-10, Item #10, as /server's), or the filters on a row of their own.
            IReadOnlyList<MenuButton> buttons = [.. NeonSidekick.EmbeddedLlm.EmbeddedLlmText.SettingsButtons(EffectiveNow()),
                .. filter.Buttons(withInstalled: true).Select((b, k) => k > 0 ? b : joined ? b with { GroupStart = true } : b with { RowStart = true })];
            MenuPick? pick;
            if (paned)
            {
                pick = await _pane.PickAsync(page with { Buttons = buttons }, block.Count + Math.Max(0, shown.IndexOf(cursor)), cancellationToken).ConfigureAwait(false);
            }
            else
            {
                pick = await PickAsync(page, Math.Max(0, shown.IndexOf(cursor)), cancellationToken).ConfigureAwait(false) is { } row ? new MenuPick(0, row) : null;
            }

            if (pick is not { } chosen)
            {
                return LeftAsIs();
            }

            if (chosen.Filter is { } typed)
            {
                text = typed;
                continue;
            }

            int item = chosen.Row - block.Count;
            if (item >= 0 && item < shown.Count)
            {
                cursor = shown[item];
            }

            if (chosen.Button >= 0 && chosen.Button < NeonSidekick.EmbeddedLlm.EmbeddedLlmText.SettingsButtonCount)
            {
                // A setting's button (2026-12-09, Item #15): as /server's; a save reads the marks and cells again and the screen reloads a running model.
                if (await PressFitSettingAsync(chosen.Button, page with { Buttons = buttons }, Math.Max(block.Count, chosen.Row), cancellationToken).ConfigureAwait(false))
                {
                    marks = FitMarks();
                    _embeddedChangedOnServer = true;
                }

                continue;
            }

            if (chosen.Button >= 0)
            {
                filter = filter.Press(chosen.Button - NeonSidekick.EmbeddedLlm.EmbeddedLlmText.SettingsButtonCount, marks.CanFit, withInstalled: true);
                continue;
            }

            if (shown.Count == 0 || item < 0 || item >= shown.Count)
            {
                continue;   // the no-match row, the block or the legend: nothing to open
            }

            // The model page (2026-12-09, Item #19): one page for the catalog and /hf; a model handed over or a jump closes the pane.
            var model = embedded.Catalog[cursor];
            string CrumbOf(NeonSidekick.EmbeddedLlm.EmbeddedModel m) => EmbeddedCatalogCrumb + " › " + m.Display + " " + m.Quant;
            var catalogBefore = embedded.Catalog;
            if (await ModelPageAsync(embedded, model, ModelPageView.Catalog, CrumbOf(model), cancellationToken,
                fit: (marks.Fit, marks.Context is { } pageCell ? m => pageCell(EmbeddedCatalogRow(m)) : null), crumbOf: CrumbOf).ConfigureAwait(false) == ModelPageEnd.Closed)
            {
                return true;
            }

            if (!ReferenceEquals(catalogBefore, embedded.Catalog))
            {
                // A reload (an alias, a vision or drafter switch, a Forget; 2026-12-11) makes new instances and may re-sort: the cursor and the marks
                // follow their models by id, and the fit marks are read again (a new projector or drafter changes the fit).
                int IndexOf(string id) => embedded.Catalog.ToList().FindIndex(m => string.Equals(m.Id, id, StringComparison.OrdinalIgnoreCase));
                cursor = IndexOf(model.Id) is >= 0 and var moved ? moved : cursor;
                marked = marked is null ? null : IndexOf(marked.Id) is >= 0 and var m1 ? embedded.Catalog[m1] : null;
                inUse = inUse is null ? null : IndexOf(inUse.Id) is >= 0 and var m2 ? embedded.Catalog[m2] : null;
                marks = FitMarks();
            }

            // A Forget (Item #18) shrinks the catalog: the cursor stays in it.
            cursor = Math.Clamp(cursor, 0, Math.Max(0, embedded.Catalog.Count - 1));
            if (embedded.Catalog.Count == 0)
            {
                return Unchanged();
            }
        }
    }

    /// <summary>
    /// The catalog's Remove (2026-09-29; the download stop and the LLM clear later that day, the user's ask): after a yes to
    /// <paramref name="question"/>, a download of the model under way is stopped (<see cref="BeforeEmbeddedRemove"/>), the
    /// folder goes (the service stops a server that has it loaded first), and when the saved Model › Server and model named it they
    /// are cleared — <see cref="EmbeddedLlmClearedNotice"/> — so no connect looks for a model that is gone. The model in use
    /// is refused while a reply runs: its server is the one answering.
    /// </summary>
    private async Task RemoveEmbeddedModelAsync(NeonSidekick.EmbeddedLlm.IEmbeddedLlm embedded, NeonSidekick.EmbeddedLlm.EmbeddedModel model, string question, CancellationToken cancellationToken)
    {
        var saved = _settings.Current;
        bool named = NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(saved.LlmUrl) && string.Equals(saved.LlmModel.Trim(), model.Id, StringComparison.OrdinalIgnoreCase);
        if (_reply.Running && (named || string.Equals(embedded.Running?.ModelId, model.Id, StringComparison.Ordinal)
            || embedded.Extras.Any(e => string.Equals(e.ModelId, model.Id, StringComparison.OrdinalIgnoreCase))))   // an extra server's too (later on 2026-09-29)
        {
            Sink.Notice(NotWhileReplyRunsNotice);
            return;
        }

        if (!await ConfirmAsync(question, cancellationToken, close: false).ConfigureAwait(false))
        {
            return;
        }

        if (BeforeEmbeddedRemove is { } stop)
        {
            await stop(model, cancellationToken).ConfigureAwait(false);
        }

        if (embedded.Remove(model) is { } error)
        {
            Sink.Error(NeonSidekick.EmbeddedLlm.EmbeddedLlmText.InstallFailed(model, error));
            return;
        }

        Sink.Notice(NeonSidekick.EmbeddedLlm.EmbeddedLlmText.Removed(model));
        if (named)
        {
            _settings.Update(d =>
            {
                d.LlmUrl = "";
                d.LlmModel = "";
            });
            Sink.Notice(EmbeddedLlmClearedNotice);
            _embeddedLlmCleared = true;
        }
    }

    /// <summary>The notice when the removed model was the saved LLM (2026-09-29): URL and model cleared. Pinned.</summary>
    public const string EmbeddedLlmClearedNotice = "It was the saved LLM, so Model › Server and Model › Model ID are cleared; pick another in /server.";

    /// <summary>A partly downloaded model's removal row (2026-09-29, the user's ask). Pinned.</summary>
    public const string RemovePartialRow = "Remove (the partial download)";

    /// <summary>The notice when the catalog is opened where no embedded model is offered. Pinned.</summary>
    public const string NoEmbeddedModelNotice = "No embedded model is offered here (llama.cpp's Windows x64 builds only).";

    /// <summary>A catalog row on its own: the model's name padded, its quantisation, then its state and size, dim, and the capability columns. Pinned.</summary>
    public static string EmbeddedModelLabel(NeonSidekick.EmbeddedLlm.EmbeddedModel model, NeonSidekick.EmbeddedLlm.EmbeddedModelState state) =>
        EmbeddedModelLabel(model, state, detailWidth: 0);

    /// <summary>
    /// A catalog row whose state-and-size detail is padded to <paramref name="detailWidth"/> cells, so the capability columns
    /// (<see cref="NeonSidekick.EmbeddedLlm.EmbeddedLlmText.CapabilityColumns"/>: ⚡ 👁️ 🛠️, 2026-09-29, the user's asks) line up down the list. Pinned.
    /// </summary>
    /// <remarks><paramref name="inUse"/> (2026-12-09, Item #5, the user's pick): the model in use, its name and quantization in <see cref="Theme.MarkedMarkup"/>
    /// as <c>/server</c>'s row in use, nothing added, so no column moves. <paramref name="yours"/> (2026-12-10, Item #10): the 🤗 column, drawn while a
    /// listed model is from your catalog.</remarks>
    public static string EmbeddedModelLabel(NeonSidekick.EmbeddedLlm.EmbeddedModel model, NeonSidekick.EmbeddedLlm.EmbeddedModelState state, int detailWidth, long? download = null, NeonSidekick.EmbeddedLlm.FitMark? fit = null,
        string? context = null, int contextWidth = 0, bool inUse = false, string? live = null, bool yours = false, int nameWidth = EmbeddedModelNameFloor)
    {
        ArgumentNullException.ThrowIfNull(model);
        string detail = live ?? NeonSidekick.EmbeddedLlm.EmbeddedLlmText.ModelDetail(model, state, download);
        string name = EmbeddedNameCell(model.Display, nameWidth);
        string quant = model.Quant.PadRight(EmbeddedModelQuantWidth);
        return (inUse ? Theme.MarkedMarkup(name) + Theme.MarkedMarkup(quant) + Theme.DimMarkup(detail) : Markup.Escape(name) + Theme.DimMarkup(quant + detail))
            + Markup.Escape(NeonSidekick.EmbeddedLlm.EmbeddedLlmText.CapabilityColumns(model, detail, detailWidth, fit, context, contextWidth, yours));
    }

    /// <summary>
    /// Whether a catalog row stays under the typed <paramref name="filter"/> (2026-12-09, Item #4): its name, quantization, id or state word
    /// (<c>installed</c>, <c>download</c>, so <c>installed</c> is a quick view), and a model from your catalog's <c>hf</c> (2026-12-10) or
    /// <c>yours</c> (its word until then). Pure.
    /// </summary>
    public static bool EmbeddedModelMatches(string filter, NeonSidekick.EmbeddedLlm.EmbeddedModel model, NeonSidekick.EmbeddedLlm.EmbeddedModelState state)
    {
        ArgumentNullException.ThrowIfNull(model);
        // The catalog's own name too (2026-12-11): an aliased build is found by either name.
        return MenuFilter.Matches(filter, model.Display, (model.HasAlias ? model.CatalogDisplay + " " : "") + model.Quant + " " + model.Id + " " + (state.IsInstalled ? "installed" : state.IsOutdated ? NeonSidekick.EmbeddedLlm.EmbeddedLlmText.StateUpdateWord : "download")
            + (model.Yours ? " " + NeonSidekick.EmbeddedLlm.EmbeddedLlmText.HfWord + " yours" : ""));
    }

    /// <summary>A catalog model as the <c>/server</c> row it would be (2026-12-06), so the catalog's context cells read <see cref="FitMarks"/>' one function.</summary>
    private static LlmServer EmbeddedCatalogRow(NeonSidekick.EmbeddedLlm.EmbeddedModel model) =>
        new(NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.BaseUrl, NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.ServerName, new ProbeResult(true, [model.Id], ""));

    /// <summary>
    /// The catalog's rows, the details as wide as the widest one so each capability column is one column: name, quantization, size and state,
    /// then the context cell (2026-12-06, <paramref name="context"/>: installed models only, as wide as the widest, no column when none has one)
    /// and <paramref name="fit"/>'s mark when given (2026-11-16, #43) before the capability glyphs; the 🤗 column last while a model is from your
    /// catalog (2026-12-10, Item #10), none when none is.
    /// </summary>
    public static IReadOnlyList<string> EmbeddedModelLabels(IReadOnlyList<NeonSidekick.EmbeddedLlm.EmbeddedModel> models, Func<NeonSidekick.EmbeddedLlm.EmbeddedModel, NeonSidekick.EmbeddedLlm.EmbeddedModelState> state, Func<NeonSidekick.EmbeddedLlm.EmbeddedModel, long>? download = null, Func<NeonSidekick.EmbeddedLlm.EmbeddedModel, NeonSidekick.EmbeddedLlm.FitMark?>? fit = null,
        Func<NeonSidekick.EmbeddedLlm.EmbeddedModel, string?>? context = null, NeonSidekick.EmbeddedLlm.EmbeddedModel? inUse = null,
        Func<NeonSidekick.EmbeddedLlm.EmbeddedModel, string?>? live = null)
    {
        ArgumentNullException.ThrowIfNull(models);
        ArgumentNullException.ThrowIfNull(state);
        var states = models.Select(state).ToList();
        var downloads = models.Select(m => download?.Invoke(m)).ToList();   // what an install would still fetch (2026-10-06)
        var cells = models.Select(m => context?.Invoke(m)).ToList();
        // A download's words in place of the state (2026-12-09, Item #19): read at each draw.
        var lives = models.Select(m => live?.Invoke(m)).ToList();
        int contextWidth = cells.Select(c => c is null ? 0 : TextCells.Width(c)).DefaultIfEmpty(0).Max();
        int width = models.Count == 0 ? 0 : models.Select((m, i) => TextCells.Width(lives[i] ?? NeonSidekick.EmbeddedLlm.EmbeddedLlmText.ModelDetail(m, states[i], downloads[i]))).Max();
        bool yours = models.Any(m => m.Yours);
        int nameWidth = EmbeddedNameColumn(models);   // over every catalog row, shown or not, so a filter never moves the columns (2026-12-11, Item #9)
        return models.Select((m, i) => EmbeddedModelLabel(m, states[i], width, downloads[i], fit?.Invoke(m), cells[i], contextWidth, ReferenceEquals(m, inUse), lives[i], yours, nameWidth)).ToList();
    }

    /// <summary>
    /// The words a model's download wears in the rows (Item #19): the <c>/downloads</c> row whose target is the model's folder, running or queued;
    /// null with none.
    /// </summary>
    internal static string? DownloadWordsOf(string modelsDirectory, NeonSidekick.EmbeddedLlm.EmbeddedModel model)
    {
        string folder = Path.GetFullPath(NeonSidekick.EmbeddedLlm.EmbeddedModelCatalog.Folder(modelsDirectory, model)).TrimEnd('\\', '/');
        foreach (var entry in NeonSidekick.Downloads.DownloadRegistry.Current.Snapshot())
        {
            if (entry.Kind != NeonSidekick.Downloads.DownloadKind.Model || entry.Target.Length == 0
                || !string.Equals(Path.GetFullPath(entry.Target).TrimEnd('\\', '/'), folder, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (entry.Active)
            {
                return NeonSidekick.EmbeddedLlm.EmbeddedLlmText.DownloadingWords(entry.Received, entry.Total);
            }

            if (entry.State == NeonSidekick.Downloads.DownloadState.Queued)
            {
                return NeonSidekick.EmbeddedLlm.EmbeddedLlmText.QueuedWords;
            }
        }

        return null;
    }

    /// <summary>
    /// The pickers' fit marks (2026-11-16, plan lucid-roaming-lantern #43), read once at an open: the GPU's memory and the backend a start
    /// would use, under the settings now (<see cref="NeonSidekick.EmbeddedLlm.EmbeddedFit"/>). The mark of a model, whether the size button
    /// may stop at fits, and the caption with its dim note (2026-11-20, the user's layout): the fit marks' legend and the capability columns'
    /// on two lines (<see cref="MenuPage.CaptionKeepLines"/>), or the capability legend under why no mark is given (the note drawn above the
    /// legend since 2026-11-20); all empty with no embedded service. Marks given carry no note since 2026-12-02 (the user's ask: "An estimate
    /// for this GPU's 31 GB, with nothing else on it." went); the marks follow <i>Embedded KV cache</i> (<see cref="NeonSidekick.EmbeddedLlm.EmbeddedFit"/>).
    /// Since 2026-12-07 (reviews #23 and #14) a mark is the context cell's reconciled one (<see cref="NeonSidekick.HuggingFace.HfKv.Reconcile"/>),
    /// so the buttons' fits filter agrees with the drawn mark, and each model is worked out once per open: a cache keyed by the model and whether
    /// it is installed, so a download or a remove gets a fresh cell and a filter press parses no header again.
    /// </summary>
    /// <remarks>Since 2026-12-09 (Items #6 and #15) no legend here: each pane builds it per draw from the rows it shows (<see cref="FitLegendRows"/>),
    /// with <see cref="FitRead.Gpu"/> at its end.</remarks>
    private FitRead FitMarks()
    {
        if (EmbeddedLlm is not { } embedded)
        {
            return default;
        }

        var effective = EffectiveNow();
        long? gpu = embedded.GpuBytes();
        var backend = embedded.Backend(effective).Backend;
        var running = RunningContext?.Invoke();
        var why = NeonSidekick.EmbeddedLlm.EmbeddedFit.WhyNone(effective, gpu, backend);
        var rows = new Dictionary<(string Id, bool Installed), (NeonSidekick.EmbeddedLlm.FitMark? Mark, string? Cell)>();
        (NeonSidekick.EmbeddedLlm.FitMark? Mark, string? Cell) Row(NeonSidekick.EmbeddedLlm.EmbeddedModel model)
        {
            var key = (model.Id, embedded.State(model).IsInstalled);
            if (!rows.TryGetValue(key, out var row))
            {
                // The bytes llama.cpp keeps in system memory, read from the file on disk (2026-12-11, Item #6), else the catalog's.
                long? cpuBytes = embedded.CpuBytes(model);
                int? saved = why is null ? SavedFitBudget(embedded, model, effective, gpu, backend) : null;   // the start's own percent (2026-12-13, review #24)
                row = why is null
                    ? FitRow(embedded, model, effective, NeonSidekick.EmbeddedLlm.EmbeddedFit.Mark(model, effective, gpu, backend, cpuBytes, saved), gpu, backend, running, cpuBytes, saved)
                    : FitRow(embedded, model, effective, null, null, backend, running, cpuBytes);
                rows[key] = row;
            }

            return row;
        }

        string? Cell(LlmServer s) => EmbeddedRowModel(s) is { } model ? Row(model).Cell : null;
        if (why is { } none)
        {
            return new FitRead(null, false, NeonSidekick.EmbeddedLlm.EmbeddedLlmText.FitNoneCaption(none), gpu, Cell);
        }

        return new FitRead(m => Row(m).Mark, true, null, gpu, Cell);
    }

    /// <summary>
    /// What <see cref="FitMarks"/> read at an open: the mark of a model, whether the size button may stop at fits, why no mark is given (the note the
    /// legend's place shows then), the GPU's memory when read, and the context cell of a <c>/server</c> row.
    /// </summary>
    private readonly record struct FitRead(Func<NeonSidekick.EmbeddedLlm.EmbeddedModel, NeonSidekick.EmbeddedLlm.FitMark?>? Fit, bool CanFit, string? Note, long? Gpu,
        Func<LlmServer, string?>? Context);

    /// <summary>
    /// A fit pane's legend rows, dim (2026-12-09, Items #6 and #15, the user's asks): the marks and capability glyphs the <paramref name="shown"/> rows
    /// carry, one line ending with the GPU size, broken once between the marks and the rest when wider than the list; with no marks given, the note
    /// why and the capability line under it. <paramref name="uncensored"/> false leaves ⛓️‍💥 out (<c>/server</c>). Empty when nothing is to say.
    /// <paramref name="gpu"/> false leaves the GPU size out (2026-12-10, Item #7: a headed <c>/server</c>, whose Embedded heading carries it);
    /// <paramref name="yours"/> adds <c>🤗 hf</c> (the catalog's, Item #10).
    /// </summary>
    private List<string> FitLegendRows(FitRead marks, IReadOnlyList<NeonSidekick.EmbeddedLlm.EmbeddedModel> shown, IEnumerable<NeonSidekick.EmbeddedLlm.FitMark?> shownMarks, bool uncensored,
        bool gpu = true, bool yours = false)
    {
        string? capabilities = NeonSidekick.EmbeddedLlm.EmbeddedLlmText.CapabilityLegendOf(shown, uncensored, yours);
        if (marks.Note is { } note)
        {
            return [Theme.DimMarkup(note), .. capabilities is null ? Array.Empty<string>() : [Theme.DimMarkup(capabilities)]];
        }

        string? gpuPart = gpu && marks.Gpu is { } bytes ? NeonSidekick.HuggingFace.HfText.GpuPart(bytes) : null;
        return [.. NeonSidekick.EmbeddedLlm.EmbeddedLlmText.LegendLines(NeonSidekick.EmbeddedLlm.EmbeddedLlmText.FitMarksLegendOf(shownMarks.OfType<NeonSidekick.EmbeddedLlm.FitMark>()),
            capabilities, gpuPart, Math.Max(1, _pane.ListWidth(false) - 2)).Select(line => Theme.DimMarkup(line))];
    }

    /// <summary>
    /// The fit panes' settings, in the settings row's order (2026-12-09, Item #2): KV cache and VRAM budget (VRAM only off the row since 2026-12-10,
    /// the user's asks: set in <c>/settings</c> › Local).
    /// </summary>
    private static readonly SettingsField[] FitSettingFields = [SettingsField.EmbeddedKvCache, SettingsField.EmbeddedVramBudget];

    /// <summary>
    /// A settings-row button pressed on <c>/server</c> or the catalog (2026-12-09, Items #2 and #15): the KV picker or the budget's typed slot over <paramref name="page"/>, as <c>/settings</c> opens them, the saved value under the cursor or filled in. True when it saved.
    /// </summary>
    private Task<bool> PressFitSettingAsync(int button, MenuPage page, int row, CancellationToken cancellationToken) =>
        EditAsync(FitSettingFields[button], _settings.Current, page, row, cancellationToken);

    /// <summary>Set when a settings-row button saved on <c>/server</c> or the catalog (2026-12-09, Item #2): the screen reloads a running model as the pane closes.</summary>
    private bool _embeddedChangedOnServer;

    /// <summary>Whether a settings-row button saved since the last call (and forgets it).</summary>
    public bool TakeEmbeddedChangedOnServer()
    {
        bool changed = _embeddedChangedOnServer;
        _embeddedChangedOnServer = false;
        return changed;
    }

    /// <summary>
    /// An embedded row's context cell (2026-12-06, the user's ask and answer: <c>/hf</c>'s estimate on <c>/server</c>, never the network): the
    /// running model's real context (<c>132k</c>, no <c>~</c>); else, for an installed model whose header on disk gives a KV shape, the
    /// estimate by its fit mark (<see cref="NeonSidekick.HuggingFace.HfKv.ForMark"/>: 🚫 <c>—</c>, 🐢 nothing) in <c>/hf</c>'s Files-tab words
    /// (<c>~256k 16-bit</c>); else null (not installed, no marks, a header that can't be read or a shape it doesn't know). No <c>ctx</c> in either
    /// since 2026-12-08 (P8 Item #8, the user's ask: the column says Context). With it the row's mark (2026-12-07, review #23),
    /// reconciled with the context the shape gives (<see cref="NeonSidekick.HuggingFace.HfKv.Reconcile"/>); <paramref name="mark"/> as given
    /// when no shape was read.
    /// </summary>
    private static (NeonSidekick.EmbeddedLlm.FitMark? Mark, string? Cell) FitRow(NeonSidekick.EmbeddedLlm.IEmbeddedLlm embedded, NeonSidekick.EmbeddedLlm.EmbeddedModel model,
        AppSettingsData effective, NeonSidekick.EmbeddedLlm.FitMark? mark, long? gpu, NeonSidekick.EmbeddedLlm.LlamaBackend backend, (string ModelId, long Tokens)? running,
        long? cpuBytes = null, int? savedBudget = null)
    {
        if (running is { } live && string.Equals(live.ModelId, model.Id, StringComparison.OrdinalIgnoreCase))
        {
            return (mark, NeonSidekick.HuggingFace.HfRepo.ContextLabel(live.Tokens));
        }

        // The context its last load got under the same setup (2026-12-11, plan Item #7, the user's pick): shown as is, no ~, the mark following it.
        if (gpu is not null && embedded.State(model).IsInstalled && MeasuredContext(embedded, model, effective, gpu, backend) is { } measured)
        {
            return (mark is null ? null : NeonSidekick.EmbeddedLlm.EmbeddedFit.MeasuredMark(measured.Context),
                NeonSidekick.HuggingFace.HfReport.ContextCell(measured.Context, measured.Kv, null, effective));
        }

        // The whole header (2026-12-11, Item #8: keys after the tokenizer read too), a partial one only when it still gives a shape.
        if (gpu is null || !embedded.State(model).IsInstalled || embedded.Gguf(model) is not { } layout
            || NeonSidekick.HuggingFace.HfKv.FromHeader(NeonSidekick.HuggingFace.GgufHeader.From(layout)) is not ({ } shape, var window))
        {
            return (mark, null);
        }

        var raw = NeonSidekick.EmbeddedLlm.EmbeddedFit.Room(model, effective, gpu, backend, cpuBytes, savedBudget) is { } room
            ? NeonSidekick.HuggingFace.HfKv.Pick(shape, room, window, effective)
            : null;
        var reconciled = NeonSidekick.HuggingFace.HfKv.Reconcile(mark, raw, NeonSidekick.EmbeddedLlm.EmbeddedFit.CanBePartlyCpu(effective));
        var pick = NeonSidekick.HuggingFace.HfKv.ForMark(reconciled, () => raw);
        return (reconciled, pick is null ? null : NeonSidekick.HuggingFace.HfReport.ContextWords(pick, effective, ctxWord: false));
    }

    /// <summary>
    /// The context <paramref name="model"/>'s last load got under the setup in force (2026-12-11, plan Item #7): the profile's measurement for the model,
    /// the GPU, backend and settings, the budget as set and as it resolves (<c>fit</c>: the saved percent, else 95); null with none.
    /// </summary>
    internal static NeonSidekick.EmbeddedLlm.EmbeddedFitContextEntry? MeasuredContext(NeonSidekick.EmbeddedLlm.IEmbeddedLlm embedded, NeonSidekick.EmbeddedLlm.EmbeddedModel model,
        AppSettingsData effective, long? gpu, NeonSidekick.EmbeddedLlm.LlamaBackend backend)
    {
        if (embedded.FitMemory is not { } memory)
        {
            return null;
        }

        var setup = NeonSidekick.EmbeddedLlm.EmbeddedFitSetup.Of(model, effective, backend, gpu);
        int setting = NeonSidekick.EmbeddedLlm.EmbeddedVramBudget.Effective(effective.EmbeddedVramBudget);
        int percent = NeonSidekick.EmbeddedLlm.EmbeddedVramBudget.StartPercent(setting, SavedFitBudget(embedded, model, effective, gpu, backend));
        return memory.Context(setup, setting, percent);
    }

    /// <summary>
    /// The model's measured <c>fit</c> budget for the setup in force (2026-12-13, review #24), the percent its start begins at; null when the budget
    /// isn't <c>fit</c> or none is saved. One read for <see cref="MeasuredContext"/> and the fallback mark.
    /// </summary>
    internal static int? SavedFitBudget(NeonSidekick.EmbeddedLlm.IEmbeddedLlm embedded, NeonSidekick.EmbeddedLlm.EmbeddedModel model, AppSettingsData effective, long? gpu,
        NeonSidekick.EmbeddedLlm.LlamaBackend backend) =>
        embedded.FitMemory is { } memory && NeonSidekick.EmbeddedLlm.EmbeddedVramBudget.Effective(effective.EmbeddedVramBudget) == NeonSidekick.EmbeddedLlm.EmbeddedVramBudget.Fit
            ? memory.Budget(NeonSidekick.EmbeddedLlm.EmbeddedFitSetup.Of(model, effective, backend, gpu))
            : null;

    /// <summary>
    /// The rows a filtered list shows (later on 2026-09-29): the labels at <paramref name="shown"/>, or the one dim
    /// <see cref="NeonSidekick.EmbeddedLlm.EmbeddedLlmText.NoFilterMatch"/> row when none passes.
    /// </summary>
    private static List<string> FilteredRows(IReadOnlyList<string> labels, IReadOnlyList<int> shown) =>
        shown.Count > 0 ? shown.Select(i => labels[i]).ToList() : [Theme.DimMarkup(NeonSidekick.EmbeddedLlm.EmbeddedLlmText.NoFilterMatch)];

    /// <summary>The catalog's quantisation column: "COMPACT-LOW" (11, esatapedico's NVFP4 tier word, later on 2026-09-29) plus two; 12 before.</summary>
    public const int EmbeddedModelQuantWidth = 13;

    /// <summary>
    /// The embedded name column's floor: "Gemma 4 26B A4B QAT Uncensored" (30) plus two (later on 2026-09-29, when the 26B A4B builds joined; 28 for "Gemma 4 12B
    /// QAT Uncensored" before, 24 while the longest was 22). The column's width until 2026-12-11; since then it widens to the longest name listed
    /// (<see cref="EmbeddedNameColumn"/>, the user's pick: your catalog's names come from the repository and ran into their quantization).
    /// </summary>
    public const int EmbeddedModelNameFloor = 32;

    /// <summary>The embedded name column's cap (2026-12-11): a longer name is cut with <c>…</c>.</summary>
    public const int EmbeddedModelNameCap = 48;

    /// <summary>
    /// The embedded name column for <paramref name="models"/> (2026-12-11, plan Item #9): the widest name in cells plus two, held between
    /// <see cref="EmbeddedModelNameFloor"/> and <see cref="EmbeddedModelNameCap"/>. Pure.
    /// </summary>
    public static int EmbeddedNameColumn(IEnumerable<NeonSidekick.EmbeddedLlm.EmbeddedModel> models)
    {
        ArgumentNullException.ThrowIfNull(models);
        int widest = models.Select(m => TextCells.Width(m.Display)).DefaultIfEmpty(0).Max();
        return Math.Clamp(widest + 2, EmbeddedModelNameFloor, EmbeddedModelNameCap);
    }

    /// <summary>An embedded name in its column of <paramref name="width"/> cells: cut with <c>…</c> to leave two blanks, then padded. Pure.</summary>
    public static string EmbeddedNameCell(string display, int width) => TextCells.Cell(TextCells.Cut(display, width - 2), width);

    /// <summary>The installed model's removal row: <c>Remove (5.2 GB)</c>, what the removal frees (<paramref name="freed"/>; the whole model when not given, 2026-10-06). Pinned.</summary>
    public static string RemoveRow(NeonSidekick.EmbeddedLlm.EmbeddedModel model, long? freed = null) =>
        NeonSidekick.EmbeddedLlm.EmbeddedLlmText.RemoveFreesRow(freed ?? NeonSidekick.EmbeddedLlm.EmbeddedModelCatalog.TotalBytes(model), Array.Empty<string>());   // "frees" since 2026-12-09 (Item #19)

    /// <summary>The install row: <c>Install (download 5.2 GB + llama.cpp runtime 577 MB)</c>, the files not yet on disk (<paramref name="download"/>). Pinned.</summary>
    public static string InstallRow(NeonSidekick.EmbeddedLlm.EmbeddedModel model, long runtimeBytes, long? download = null) =>
        NeonSidekick.EmbeddedLlm.EmbeddedLlmText.InstallAndUseRow(NeonSidekick.EmbeddedLlm.EmbeddedLlmText.InstallCost(model, runtimeBytes, download));   // "Install and use" since 2026-12-09 (Item #19)

    /// <summary>The browser-mode picker under the settings list: one <see cref="BrowserModeLabel"/> row per <see cref="Web.BrowserMode.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickBrowserModeAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.WebBrowserMode)), Web.BrowserMode.Names.Select(BrowserModeLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Array.IndexOf(Web.BrowserMode.Names, saved.WebBrowserMode), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = Web.BrowserMode.Names[index];
        Apply(SettingsField.WebBrowserMode, d => d.WebBrowserMode = name);
        return true;
    }

    /// <summary>The botcheck-window picker under the settings list (2026-10-13): one <see cref="BotcheckWindowLabel"/> row per <see cref="Web.BotcheckWindow.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickBotcheckWindowAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var names = Web.BotcheckWindow.Names;
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.WebBrowserBotcheckWindow)), names.Select(BotcheckWindowLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Math.Max(0, Array.IndexOf(names, saved.WebBrowserBotcheckWindow)), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = names[index];
        Apply(SettingsField.WebBrowserBotcheckWindow, d => d.WebBrowserBotcheckWindow = name);
        return true;
    }

    /// <summary>The Web browser privacy picker (later on 2026-10-13): one <see cref="BrowserPrivacyLabel"/> row per <see cref="Viewer.BrowserPrivacy.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickBrowserPrivacyAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var names = Viewer.BrowserPrivacy.Names;
        string current = Viewer.BrowserPrivacy.TryParse(saved.BrowserPrivacy, out var kind) ? Viewer.BrowserPrivacy.Name(kind) : Viewer.BrowserPrivacy.Default;
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.BrowserPrivacy)), names.Select(BrowserPrivacyLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Math.Max(0, Array.IndexOf(names, current)), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = names[index];
        Apply(SettingsField.BrowserPrivacy, d => d.BrowserPrivacy = name);
        return true;
    }

    /// <summary>The Web browser open picker (later still on 2026-10-13): one <see cref="WebOpenLinksInLabel"/> row per <see cref="Web.OpenLinksIn.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickWebOpenLinksInAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var names = Web.OpenLinksIn.Names;
        string current = Web.OpenLinksIn.TryParse(saved.WebOpenLinksIn, out var kind) ? Web.OpenLinksIn.Name(kind) : Web.OpenLinksIn.Default;
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.WebOpenLinksIn)), names.Select(WebOpenLinksInLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Math.Max(0, Array.IndexOf(names, current)), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = names[index];
        Apply(SettingsField.WebOpenLinksIn, d => d.WebOpenLinksIn = name);
        return true;
    }

    /// <summary>The Web UI sign-in mode picker (later on 2026-10-15): one <see cref="WebSignInModeLabel"/> row per <see cref="Web.WebSignInMode.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickWebSignInModeAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var names = Web.WebSignInMode.Names;
        string current = Web.WebSignInMode.TryParse(saved.WebBrowserSignInMode, out var kind) ? Web.WebSignInMode.Name(kind) : Web.WebSignInMode.Default;
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.WebUiSignInMode)), names.Select(WebSignInModeLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Math.Max(0, Array.IndexOf(names, current)), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = names[index];
        Apply(SettingsField.WebUiSignInMode, d => d.WebBrowserSignInMode = name);
        return true;
    }

    /// <summary>The network-mode picker under the settings list: one <see cref="NetworkModeLabel"/> row per <see cref="Web.NetworkMode.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickNetworkModeAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.WebBrowserNetworkMode)), Web.NetworkMode.Names.Select(NetworkModeLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Array.IndexOf(Web.NetworkMode.Names, saved.WebBrowserNetworkMode), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = Web.NetworkMode.Names[index];
        Apply(SettingsField.WebBrowserNetworkMode, d => d.WebBrowserNetworkMode = name);
        return true;
    }

    /// <summary>The Web UI reach picker under the settings list (2026-10-14): one <see cref="WebUiReachLabel"/> row per <see cref="NeonSidekick.WebUi.WebUiReach.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickWebUiReachAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var names = NeonSidekick.WebUi.WebUiReach.Names;
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.WebUiReach)), names.Select(WebUiReachLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Math.Max(0, Array.IndexOf(names, saved.WebUiReach)), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = names[index];
        Apply(SettingsField.WebUiReach, d => d.WebUiReach = name);
        return true;
    }

    /// <summary>
    /// The command-policy picker opened straight, over the saved values (2026-10-03, for <c>/tools shell</c> and the toolbar's shell, which land
    /// on the row since 2026-12-01), under whatever <see cref="Root"/> the caller set. True when the value saved.
    /// </summary>
    internal Task<bool> EditCommandPolicyAsync(CancellationToken cancellationToken) =>
        PickCommandPolicyAsync(_settings.Current, cancellationToken);

    /// <summary>
    /// The command-policy picker under the settings list (2026-09-21): one <see cref="CommandPolicyLabel"/> row per
    /// <see cref="Shell.CommandPolicy.Names"/> entry, the saved one under the cursor. A move into <c>yolo</c> asks
    /// <see cref="YoloConfirmQuestion"/> on the same pane first (2026-10-03, with the toolbar's shell: every way into yolo asks,
    /// as the allowed-commands list's button does); No or ESC leaves the policy. From 2026-10-09 to 2026-11-23 its title row carried an
    /// allowed-commands and a police button; since 2026-11-23 (the user's ask) it is a plain pick, <see cref="PickKeys"/> its hint: the
    /// toolbar's lock and officer, <c>/tools shell allowed</c> and <c>/tools shell police</c> and the Shell tab's rows still reach both pages.
    /// <see cref="PickAsync"/>, never <see cref="PickChecklistAsync"/>, which with no buttons would draw the checklist's.
    /// </summary>
    private async Task<bool> PickCommandPolicyAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.ShellCommandPolicy)), Shell.CommandPolicy.Names.Select(CommandPolicyLabel).ToList(), PickKeys);
        int cursor = Array.IndexOf(Shell.CommandPolicy.Names, saved.ShellCommandPolicy);
        int? picked = await PickAsync(page, cursor, cancellationToken).ConfigureAwait(false);
        saved = _settings.Current;
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = Shell.CommandPolicy.Names[index];
        if (name == "yolo" && !string.Equals(saved.ShellCommandPolicy, name, StringComparison.Ordinal))
        {
            var question = new MenuPage(YoloConfirmQuestion, ConfirmRows, ConfirmKeys) { Hotkeys = ConfirmHotkeys };
            if (await PickAsync(question, 0, cancellationToken).ConfigureAwait(false) != 1)
            {
                return LeftAsIs();
            }
        }

        Apply(SettingsField.ShellCommandPolicy, d => d.ShellCommandPolicy = name);
        return true;
    }

    /// <summary>The default-shell picker under the settings list (2026-09-21): one <see cref="ShellLabel"/> row per <see cref="Shell.ShellKinds.Names"/> entry, a shell not installed noted, the saved one under the cursor. A shell not found can still be picked: the row is the wish, the tool says what is missing.</summary>
    private async Task<bool> PickShellAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var installed = _installedShells();
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.ShellDefault)), Shell.ShellKinds.Names.Select(name => ShellLabel(name, installed.Contains(name))).ToList(), PickKeys);
        int? picked = await PickAsync(page, Array.IndexOf(Shell.ShellKinds.Names, saved.ShellDefault), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = Shell.ShellKinds.Names[index];
        Apply(SettingsField.ShellDefault, d => d.ShellDefault = name);
        return true;
    }

    /// <summary>
    /// The allowed-commands list under the settings list (2026-09-21): one row per prefix saved for
    /// good, Enter removing it (the list re-shown until ESC). Since 2026-11-23 (the user's ask) the session's own allows (<see cref="SessionAllows"/>'
    /// <see cref="Shell.CommandAllowList.SessionOnly"/>) show first under <see cref="SessionAllowsHeading"/>, the saved ones under
    /// <see cref="SavedAllowsHeading"/> (with <see cref="SavedAllowsEmptyNote"/> and no row while none is saved); no headings while the
    /// session holds none. Enter on a session row forgets it after <see cref="ForgetSessionAllowQuestion"/>, which changes no setting; a
    /// saved prefix's remove forgets the session's copy too, so it asks again. Without the pane the headings are no choices, so each
    /// session row carries <see cref="SessionRowTag"/>. Delete removes the highlighted prefix as Enter does, after the same yes (2026-10-16,
    /// the user's ask, <see cref="MenuPage.Removes"/>), a filtered row too. The Shell tab's row opens it.
    /// 2026-12-01 (the user's ask: the policy buttons out, clear all in; an add row like the forbidden strings'): the 🚫/🔒/🚀 policy buttons
    /// went (the policy has its row, <c>/shell policy</c> and the toolbar slot), and while the list holds anything the title row carries
    /// <see cref="AllowedCommandButtons"/>: after a yes to <see cref="ClearAllowedQuestion"/> (the whole list's counts, a filter never narrows
    /// it) every saved prefix goes and every session allow is forgotten. <see cref="AddAllowedCommandRow"/> heads the list, the empty list's
    /// only row: a typed line is read as the gate reads it (<see cref="Shell.CommandPrefix.All"/> in the effective default shell) and the
    /// prefixes <see cref="Shell.CommandAllowList.Holdable"/> keeps for a save are saved as <i>Allow always</i> saves them. The list opens on
    /// its first prefix; after an add the cursor stays on the add row. True when a saved prefix was added, removed or cleared.
    /// </summary>
    internal async Task<bool> EditAllowedCommandsAsync(CancellationToken cancellationToken)
    {
        bool changed = false;
        // The cursor as the nth item shown, not a page row (2026-11-24, the last-7 review's #38): a forget or a remove that drops a group's
        // heading shifts every row under it, so a row kept would land one past the prefix the user was on. Item 0 is the add row
        // (2026-12-01): the list opens on its first prefix while it holds any, set once here, not on each pass.
        int cursor = Shell.CommandAllowList.Merge(_settings.Current.ShellCommandAllowed, []).Count + (SessionAllows?.SessionOnly().Count ?? 0) > 0 ? 1 : 0;
        string filter = "";
        string title = QualifiedName(SettingsField.ShellCommandAllowed);
        while (true)
        {
            var allowed = Shell.CommandAllowList.Merge(_settings.Current.ShellCommandAllowed, []);
            var session = SessionAllows?.SessionOnly() ?? [];
            int total = allowed.Count + session.Count;
            // Typed to filter, each prefix whole under the list (2026-10-07, the user's ask), over both groups since 2026-11-23.
            var shownSession = session.Where(prefix => MenuFilter.Matches(filter, prefix, null)).ToList();
            var shownSaved = allowed.Where(prefix => MenuFilter.Matches(filter, prefix, null)).ToList();
            int matched = shownSession.Count + shownSaved.Count;
            // The Always heading only beside session allows; with nothing saved it carries the note and no row follows (the house's
            // empty group), and a filter matching none of it drops it.
            bool alwaysHeading = session.Count > 0 && (shownSaved.Count > 0 || (allowed.Count == 0 && filter.Length == 0));
            var rows = new List<string>();
            var items = new List<(string Prefix, bool Session, bool Add)?>();
            var headings = new HashSet<int>();
            rows.Add(Markup.Escape(AddAllowedCommandRow));
            items.Add(("", false, true));
            // The rule under the add row, drawn here as RuledRows draws one (its headings can't carry the counts and the empty note): the
            // next group's heading when one comes next, else a bare rule, never two in a row; the empty list's add row stands alone.
            if (total > 0 && !(shownSession.Count > 0 || alwaysHeading))
            {
                headings.Add(rows.Count);
                rows.Add(SectionRule.Bare);
                items.Add(null);
            }

            if (total > 0 && matched == 0)
            {
                rows.Add(MenuFilter.NoMatchNameRow(filter));
                items.Add(null);
            }
            else if (total > 0)
            {
                if (shownSession.Count > 0)
                {
                    headings.Add(rows.Count);
                    rows.Add(SectionRule.Markup(SessionAllowsHeading, shownSession.Count.ToString(CultureInfo.InvariantCulture)));
                    items.Add(null);
                    foreach (string allow in shownSession)
                    {
                        rows.Add(Markup.Escape(allow) + (_pane.Enabled ? "" : Theme.DimMarkup(SessionRowTag)));
                        items.Add((allow, true, false));
                    }
                }

                if (alwaysHeading)
                {
                    headings.Add(rows.Count);
                    rows.Add(SectionRule.Markup(SavedAllowsHeading, shownSaved.Count.ToString(CultureInfo.InvariantCulture), allowed.Count == 0 ? SavedAllowsEmptyNote : null));
                    items.Add(null);
                }

                foreach (string allow in shownSaved)
                {
                    rows.Add(Markup.Escape(allow));
                    items.Add((allow, false, false));
                }
            }

            string keys = _pane.Enabled ? AllowedCommandsPaneKeys : AllowedCommandsKeys;
            var page = new MenuPage(Crumb(title), rows, total == 0 ? AllowedCommandsEmptyKeys : MenuFilter.HintBeforeEsc(keys, filter))
            {
                Filter = total == 0 ? null : filter,
                Caption = MenuFilter.CaptionOrNull(filter, matched, total),
                Headings = headings.Count > 0 ? headings : null,
                Footer = (_, row) => row >= 0 && row < items.Count && items[row] is { } item
                    ? item.Add ? new MenuFooter(AddAllowedCommandNote) : new MenuFooter(item.Prefix, item.Session ? SessionAllowedNote : AllowedCommandNote)
                    : null,
            };
            var itemRows = Enumerable.Range(0, items.Count).Where(r => items[r] is not null).ToList();
            int RowOf(int item) => itemRows.Count == 0 ? 0 : itemRows[Math.Clamp(item, 0, itemRows.Count - 1)];
            int ItemOf(int row) => Math.Max(0, itemRows.FindLastIndex(r => r <= row));
            int start = page.StopFrom(Math.Clamp(RowOf(cursor), 0, rows.Count - 1), +1);
            MenuPick? pick = _pane.Enabled
                ? await _pane.PickAsync(page with { Buttons = total > 0 ? AllowedCommandButtons : null, Removes = matched > 0 }, start, cancellationToken).ConfigureAwait(false)
                : await PickAsync(page, start, cancellationToken).ConfigureAwait(false) is { } plain ? new MenuPick(0, plain) : null;
            if (pick?.Filter is { } typed)
            {
                filter = typed;
                // The first matching prefix (2026-12-01), so Enter or Del on a found one needs no ↓; the add row when nothing matches.
                cursor = session.Concat(allowed).Any(prefix => MenuFilter.Matches(filter, prefix, null)) ? 1 : 0;
                continue;
            }

            // The one button is clear all (2026-12-01); a press never falls through to the row remove below.
            if (pick is { Button: >= 0 })
            {
                if (total == 0)
                {
                    continue;
                }

                var clearing = new MenuPage(ClearAllowedQuestion(total, session.Count), ConfirmRows, ConfirmKeys) { Hotkeys = ConfirmHotkeys };
                if (await PickAsync(clearing, 0, cancellationToken).ConfigureAwait(false) != 1)
                {
                    Sink.Notice(ChatScreen.KeptNotice);
                    continue;
                }

                _settings.Update(d => d.ShellCommandAllowed = []);
                // The session set and its saved copies in one call, as a profile switch forgets them: each command asks again.
                SessionAllows?.ClearSessionAllows();
                Sink.Notice(AllowedClearedNotice(total));
                filter = "";
                cursor = 0;
                changed = true;
                continue;
            }

            // Only Esc leaves (2026-12-01): the empty list's pick was "back" until the add row became its one row.
            if (pick is not { } chosenRow)
            {
                return changed;
            }

            if (chosenRow.Row < 0 || chosenRow.Row >= items.Count || items[chosenRow.Row] is not { } target)
            {
                continue;   // the no-match row
            }

            if (target.Add)
            {
                cursor = 0;   // after an add, a duplicate, a refusal or Esc: still on the add row, so several can be added in a row
                if (!chosenRow.Remove)
                {
                    changed |= await AddAllowedCommandAsync(page, title, filter, cancellationToken).ConfigureAwait(false);
                }

                continue;   // Delete on the add row: nothing to remove
            }

            cursor = ItemOf(chosenRow.Row);
            string prefix = target.Prefix;
            if (target.Session)
            {
                // Forgotten for the session after a yes (2026-11-23, the user's ask): the next command it starts asks again.
                var forgetting = new MenuPage(ForgetSessionAllowQuestion(prefix), ConfirmRows, ConfirmKeys) { Hotkeys = ConfirmHotkeys };
                if (await PickAsync(forgetting, 0, cancellationToken).ConfigureAwait(false) != 1)
                {
                    Sink.Notice(ChatScreen.KeptNotice);
                    continue;
                }

                SessionAllows?.ForgetSessionAllow(prefix);
                Sink.Notice(SessionForgottenNotice(prefix));
                continue;
            }

            // Asked first (2026-10-07, every list's remove asks).
            var removing = new MenuPage(RemovePrefixQuestion(prefix), ConfirmRows, ConfirmKeys) { Hotkeys = ConfirmHotkeys };
            if (await PickAsync(removing, 0, cancellationToken).ConfigureAwait(false) != 1)
            {
                Sink.Notice(ChatScreen.KeptNotice);
                continue;
            }

            _settings.Update(d => d.ShellCommandAllowed = Shell.CommandAllowList.Without(d.ShellCommandAllowed, prefix));
            // The session's copy too, so "It will ask again" holds even for a prefix allowed for the session before it was saved (2026-11-23).
            SessionAllows?.ForgetSessionAllow(prefix);
            Sink.Notice(PrefixRemovedNotice(prefix));
            changed = true;
        }
    }

    /// <summary>
    /// The allowed list's add row (2026-12-01, the user's ask): the slot under it (the prompt line without the pane), starting with the
    /// list's filter, so a prefix filtered for and not found can be added. The typed line is read as the gate reads it, in the effective
    /// default shell (a flag or variable that overrides the shell included), and the prefixes <see cref="Shell.CommandAllowList.Holdable"/>
    /// keeps for a save are saved through <see cref="Shell.CommandAllowList.AllowPermanently"/>, the approval pane's own <i>Allow always</i>,
    /// so a later remove drops the session copy too. A prefix shown only under This session is not saved yet, so it counts as new and moves
    /// to Always. Esc or a blank line saves nothing. True when anything was saved.
    /// </summary>
    private async Task<bool> AddAllowedCommandAsync(MenuPage page, string title, string filter, CancellationToken cancellationToken)
    {
        InputResult result;
        if (_pane.Enabled)
        {
            result = await _pane.EditAsync(page with { Hint = EditKeys }, 0, _input, filter, allowEmpty: false, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            Flow.Notice(PromptTitle(title, EditKeys));
            result = await _input.ReadAsync(filter, remember: false, allowEmpty: false, cancellationToken: cancellationToken, escapeCancels: true).ConfigureAwait(false);
        }

        string typed = result is InputResult.Submitted submitted ? submitted.Text.Trim() : "";
        if (typed.Length == 0)
        {
            return false;   // ESC or a blank line: back on the list, nothing saved
        }

        var kind = Shell.ShellKinds.Resolve(EffectiveNow());
        var held = Shell.CommandAllowList.Holdable(Shell.CommandPrefix.All(typed, kind), forSave: true);
        if (held.Count == 0)
        {
            Sink.Notice(AllowedRefusedNotice(typed));
            return false;
        }

        var saved = _settings.Current.ShellCommandAllowed;
        var already = held.Where(prefix => Shell.CommandAllowList.Contains(saved, prefix)).ToList();
        var added = held.Where(prefix => !Shell.CommandAllowList.Contains(saved, prefix)).ToList();
        if (added.Count == 0)
        {
            Sink.Notice(AllowedDuplicateNotice(already));
            return false;
        }

        if (SessionAllows is { } allows)
        {
            allows.AllowPermanently(added);
        }
        else
        {
            _settings.Update(d => d.ShellCommandAllowed = Shell.CommandAllowList.Merge(d.ShellCommandAllowed, added));
        }

        Sink.Notice(AllowedAddedNotice(added, already));
        return true;
    }

    /// <summary>
    /// The <c>Shell › Police forbidden</c> list (2026-10-03, the user's idea): <see cref="AddForbiddenRow"/> on top, then each
    /// string (<see cref="Shell.ForbiddenStrings.Sorted"/>). Enter on the top row opens the input slot under it (without the pane, the
    /// prompt line) and a typed string is saved at once (<see cref="ForbiddenAddedNotice"/>, or <see cref="ForbiddenDuplicateNotice"/> and
    /// nothing saved); Enter on a string removes it (<see cref="ForbiddenRemovedNotice"/>). The list is shown again until ESC. The
    /// <c>EditAllowedCommandsAsync</c> shape, opened from the Shell tab's row (the police page's strings button opened it too until
    /// 2026-12-01, the user's ask: one way in). On the pane the title
    /// row carries <see cref="RestoreForbiddenButton"/> (2026-10-08, the user's ask): the list back to the defaults after a yes, or
    /// <see cref="ForbiddenAlreadyDefaultsNotice"/> and nothing asked when it already is. Delete on a string is Enter's remove (2026-10-16, the
    /// user's ask); on the add row nothing. True when anything changed.
    /// </summary>
    internal async Task<bool> EditForbiddenStringsAsync(CancellationToken cancellationToken)
    {
        bool changed = false;
        int cursor = 0;
        string title = QualifiedName(SettingsField.ShellPoliceForbiddenStrings);
        while (true)
        {
            var forbidden = Shell.ForbiddenStrings.Sorted(_settings.Current.ShellPoliceForbiddenStrings);
            // A rule between the add row and the entries (2026-11-24, the user's ask); the cursor and the picks stay items.
            var ruled = RuledRows.Of([[Markup.Escape(AddForbiddenRow)], forbidden.Select(Markup.Escape).ToList()]);
            // Each string whole under the list (2026-10-07, the user's ask: a long one was cut at the edge).
            // Not checked while the strings are out of the police's jurisdiction (2026-12-04): said under the title, so the list doesn't look in force;
            // nor while the police itself is off, however it is (2026-12-05, a review finding: --no-police showed no caption). Both read effective.
            var page = new MenuPage(Crumb(title), ruled.Rows, _pane.Enabled ? ForbiddenPaneKeys : ForbiddenKeys)
            {
                Headings = ruled.Headings,
                Footer = (_, row) => ruled.ItemOf(row) is var at && at > 0 && at <= forbidden.Count ? new MenuFooter(forbidden[at - 1], ForbiddenStringNote) : null,
                Caption = !EffectiveNow().ShellPolice ? Shell.ShellText.StringsPoliceOffNote : !EffectiveNow().ShellPoliceStrings ? Shell.ShellText.StringsOffNote : null,
            };
            if (await PickListAsync(page, ruled.RowOf(cursor), cancellationToken, ForbiddenButtons).ConfigureAwait(false) is not { } pick)
            {
                return changed;
            }

            int index = ruled.ItemOf(pick.Row);
            if (pick.Button >= 0)
            {
                cursor = Math.Max(0, index);
                changed |= await RestoreForbiddenDefaultsAsync(forbidden, cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (index < 0)
            {
                continue;
            }

            if (pick.Remove && index == 0)
            {
                cursor = 0;
                continue;   // Delete on the add row: nothing to remove
            }

            cursor = index;
            if (index > 0)
            {
                string entry = forbidden[index - 1];
                // Asked first (2026-10-07, every list's remove asks).
                var removing = new MenuPage(RemoveForbiddenQuestion(entry), ConfirmRows, ConfirmKeys) { Hotkeys = ConfirmHotkeys };
                if (await PickAsync(removing, 0, cancellationToken).ConfigureAwait(false) != 1)
                {
                    Sink.Notice(ChatScreen.KeptNotice);
                    continue;
                }

                _settings.Update(d => d.ShellPoliceForbiddenStrings = Shell.ForbiddenStrings.Without(d.ShellPoliceForbiddenStrings, entry));
                Sink.Notice(ForbiddenRemovedNotice(entry));
                changed = true;
                continue;
            }

            InputResult result;
            if (_pane.Enabled)
            {
                result = await _pane.EditAsync(page with { Hint = EditKeys }, 0, _input, "", allowEmpty: false, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                Flow.Notice(PromptTitle(title, EditKeys));
                result = await _input.ReadAsync("", remember: false, allowEmpty: false, cancellationToken: cancellationToken, escapeCancels: true).ConfigureAwait(false);
            }

            string typed = result is InputResult.Submitted submitted ? Shell.ForbiddenStrings.Normalize(submitted.Text) : "";
            if (typed.Length == 0)
            {
                continue;   // ESC or a blank line: back on the list, nothing saved
            }

            if (Shell.ForbiddenStrings.Contains(_settings.Current.ShellPoliceForbiddenStrings, typed))
            {
                Sink.Notice(ForbiddenDuplicateNotice(typed));
                continue;
            }

            _settings.Update(d => d.ShellPoliceForbiddenStrings = Shell.ForbiddenStrings.Add(d.ShellPoliceForbiddenStrings, typed));
            Sink.Notice(ForbiddenAddedNotice(typed));
            changed = true;
        }
    }

    /// <summary>
    /// The isolation network picker (2026-11-30, the shell sandboxing plan): one <see cref="IsolationNetworkLabel"/> row per
    /// <see cref="Shell.IsolationNetworks.Names"/> word, the saved one under the cursor (an unknown word: <c>none</c>, as it reads). True when saved.
    /// </summary>
    private async Task<bool> PickIsolationNetworkAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var names = Shell.IsolationNetworks.Names;
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.ShellIsolationNetwork)), names.Select(IsolationNetworkLabel).ToList(), PickKeys);
        Shell.IsolationNetworks.TryParse(saved.ShellIsolationNetwork, out var mode);
        int? picked = await PickAsync(page, Math.Max(0, names.ToList().IndexOf(Shell.IsolationNetworks.Name(mode))), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = names[index];
        Apply(SettingsField.ShellIsolationNetwork, d => d.ShellIsolationNetwork = name);
        return true;
    }

    /// <summary>
    /// The hosts list <c>hosts</c> opens (2026-12-24, the user's ask and mockup), the read folders' shape with an edit: Enter on a host opens the typed
    /// slot on it, Del removes it after a yes. Its first row (2026-12-25, the user's pick) is whether the internet is open beyond the list, flipped by
    /// Enter. Over the list, whether the firewall holds the shell to it, read again after every key that did something,
    /// so coming back to it after the add command ran shows it done; a read slower than <see cref="BusyGrace"/> never holds the page, which says it is
    /// checking and draws the answer when it lands. The keys that set the rules (<see cref="SetHostsRulesAsync"/>) and, while the firewall holds any,
    /// remove them (<see cref="RemoveHostsRulesAsync"/>), each through Windows' administrator prompt since 2026-12-25: only those keys ever raise it,
    /// never a change to the list, never leaving. And the one that copies the command instead. The title row offers only what the state needs
    /// (2026-12-28, the user's ask, from three screenshots): over rules that match there is nothing to set, so only the keys that remove and copy, the copy
    /// the remove command; over any other state the set key too, the copy its command. It
    /// shows whatever mode is saved, so the list and its rules can be ready before <c>hosts</c> is switched to; an empty list needs no rules, so its
    /// line and button say only that old ones are left. An entry that can't be read (a hand edit) stays in the list, its footer saying why, to edit or remove. True when anything changed.
    /// </summary>
    internal async Task<bool> EditIsolationHostsAsync(CancellationToken cancellationToken)
    {
        bool changed = false;
        const int SwitchItem = 0, AddItem = 1, FirstHost = 2;
        int cursor = SwitchItem;
        string title = QualifiedName(SettingsField.ShellIsolationHosts);
        string? printed = null;   // without the pane: the list and switch whose state was said last
        Task<HostsPageRead>? read = null;
        bool refreshed = false;   // the page back for its own read's answer: that one, never another
        ForgetHostsRules();   // the row behind this page reads again when it is back
        if (_rulesPrompt is { Run.IsCompleted: true })
        {
            _rulesPrompt = null;   // it ended after its page closed: the rules say how, and its words are old by now
        }

        while (true)
        {
            if (await SayRulesPromptEndedAsync().ConfigureAwait(false))
            {
                refreshed = false;   // the rules may have changed: read again
            }

            bool internet = _settings.Current.ShellIsolationHostsInternet;
            var saved = _settings.Current.ShellIsolationHosts.ToList();
            var parsed = saved.Select(text => Shell.IsolationHosts.Parse(text)).ToList();
            var (hosts, problem) = Shell.IsolationHosts.Read(saved);
            if (!refreshed)
            {
                read = (hosts.Count > 0 && IsolationRules is not null) || IsolationRulesRemoval is not null ? Task.Run(() => ReadHostsPage(hosts, internet), CancellationToken.None) : null;
            }

            refreshed = false;
            if (read is not null)
            {
                Task waited = _pane.Enabled ? Task.WhenAny(read, Task.Delay(BusyGrace, CancellationToken.None)) : read.WaitAsync(cancellationToken);
                await waited.ConfigureAwait(false);
            }

            bool checking = read is { IsCompleted: false };
            var (state, removal) = read is null || checking ? default : await read.ConfigureAwait(false);
            bool runs = RunIsolationRules is not null && _pane.Enabled;
            bool settable = state is not (null or Shell.FirewallState.Match);   // hosts are listed and their rules aren't known to be right
            bool sets = runs && settable && IsolationRulesCommand is not null;
            bool removes = runs && removal is not null;
            bool copies = CopyIsolationRules is not null && _pane.Enabled && (settable || removal is not null);
            bool left = problem is null && hosts.Count == 0 && removal is not null;
            string? said = problem is not null ? Shell.ShellText.HostsUnreadableLine(problem)
                : hosts.Count == 0 ? left ? Shell.ShellText.HostsRulesLeft(internet) : null
                : checking ? Shell.ShellText.HostsRulesChecking
                : state is not { } known ? null
                : known == Shell.FirewallState.Match ? Shell.ShellText.HostsRulesMatch
                : Shell.ShellText.HostsRulesTrouble(known);
            string? hint = state == Shell.FirewallState.RulesDiffer ? sets ? Shell.ShellText.HostsSetHint : copies ? Shell.ShellText.HostsCopyHint : null
                : left ? removes ? Shell.ShellText.HostsRemoveHint : copies ? Shell.ShellText.HostsCopyHint : null
                : null;
            string shown = HostsKey(_settings.Current);
            if (!_pane.Enabled && said is not null && printed != shown)
            {
                printed = shown;
                Flow.Notice(said);
                if (state == Shell.FirewallState.RulesDiffer)
                {
                    await CopyHostsRulesAsync(hosts, internet, cancellationToken).ConfigureAwait(false);   // no button without the pane: the command itself
                }
                else if (left)
                {
                    await CopyHostsRemovalAsync(removal!).ConfigureAwait(false);
                }
            }

            List<MenuButton> buttons = [];
            if (sets)
            {
                buttons.Add(new MenuButton(HostsSetButton, HostsSetKey));
            }

            if (removes)
            {
                buttons.Add(new MenuButton(HostsRemoveButton, HostsRemoveKey));
            }

            if (copies)
            {
                buttons.Add(new MenuButton(HostsCopyButton, HostsCopyKey));
            }

            int column = Math.Max(HostNoteColumn, parsed.Select(p => p.Host is { } host ? host.Target.Length + 2 : 0).DefaultIfEmpty(0).Max());
            var ruled = RuledRows.Of([[Markup.Escape(HostsBeyondRow.PadRight(column) + HostsBeyondValue(internet))], [Markup.Escape(AddHostRow)],
                [.. saved.Select((text, i) => parsed[i].Host is { } host
                    ? Markup.Escape(host.Note.Length == 0 ? host.Target : host.Target.PadRight(column)) + (host.Note.Length == 0 ? "" : Theme.DimMarkup(host.Note))
                    : Theme.ColorMarkup(Theme.Warn, "⚠️ " + text))]]);
            var page = new MenuPage(Crumb(title), ruled.Rows, _pane.Enabled ? HostsKeys(sets, removes, copies) : HostsPromptKeys)
            {
                Caption = hint is null ? said : said + "\n" + hint,
                CaptionKeepLines = true,
                CaptionGap = true,   // off the title (2026-12-24, the user's screenshot)
                CaptionGoodMark = Shell.ShellText.HostsMatchMark,
                Headings = ruled.Headings,
                Footer = (_, row) =>
                {
                    int item = ruled.ItemOf(row);
                    int at = item - FirstHost;
                    return at >= 0 && at < saved.Count
                        ? parsed[at].Host is { } host ? new MenuFooter(host.Target, HostNote(host)) : new MenuFooter(saved[at], parsed[at].Error!)
                        : item == SwitchItem ? new MenuFooter(HostsBeyondNote(internet, saved.Count > 0)) { KeepLines = true }
                        : item == AddItem ? new MenuFooter(AddIsolationHostNote) { KeepLines = true } : null;
                },
            };
            // The page comes back by itself when its slow read lands, or when a prompt left open ends (2026-12-25).
            Task[] awaited = [.. checking ? [read!] : Array.Empty<Task>(), .. _rulesPrompt is { } open ? [open.Run] : Array.Empty<Task>()];
            using var landed = awaited.Length > 0 ? FiresWhenDone(Task.WhenAny(awaited)) : null;
            if (await PickListAsync(page, ruled.RowOf(cursor), cancellationToken, buttons.Count > 0 ? buttons : null, landed?.Token ?? default).ConfigureAwait(false) is not { } pick)
            {
                return changed;
            }

            int index = ruled.ItemOf(pick.Row);
            if (pick.Refresh)
            {
                cursor = Math.Max(0, index);
                refreshed = true;
                continue;
            }

            if (pick.Button >= 0)
            {
                cursor = Math.Max(0, index);
                switch (buttons[pick.Button].Key)
                {
                    case HostsSetKey:
                        await SetHostsRulesAsync(hosts, internet, cancellationToken).ConfigureAwait(false);
                        break;
                    case HostsRemoveKey:
                        await RemoveHostsRulesAsync(removal!, cancellationToken).ConfigureAwait(false);
                        break;
                    case HostsCopyKey when !settable:
                        await CopyHostsRemovalAsync(removal!).ConfigureAwait(false);
                        break;
                    default:
                        await CopyHostsRulesAsync(hosts, internet, cancellationToken).ConfigureAwait(false);
                        break;
                }

                continue;
            }

            cursor = Math.Max(0, index);
            if (index < 0 || (pick.Remove && index < FirstHost))
            {
                continue;
            }

            if (index == SwitchItem)
            {
                _settings.Update(d => d.ShellIsolationHostsInternet = !internet);
                Sink.Notice(HostsBeyondNotice(!internet));
                changed = true;
                continue;
            }

            int entry = index - FirstHost;   // -1 on the add row
            string? old = entry >= 0 ? saved[entry] : null;
            string typed = "";
            if (!pick.Remove)
            {
                InputResult result;
                if (_pane.Enabled)
                {
                    // No "Press a" while a host is typed, where it is a letter (2026-12-24, the user's screenshot).
                    var slot = page with { Hint = EditKeys, Caption = said };
                    result = await _pane.EditAsync(slot, ruled.RowOf(index), _input, old ?? "", allowEmpty: false, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    Flow.Notice(PromptTitle(title, EditKeys));
                    result = await _input.ReadAsync(old ?? "", remember: false, allowEmpty: old is not null, cancellationToken: cancellationToken, escapeCancels: true).ConfigureAwait(false);
                }

                if (result is not InputResult.Submitted submitted || (submitted.Text.Trim().Length == 0 && old is null))
                {
                    continue;
                }

                typed = submitted.Text.Trim();
            }

            if (typed.Length == 0)
            {
                var going = parsed[entry].Host;
                var removing = new MenuPage(RemoveHostQuestion(going?.Target ?? old!, going?.Note ?? ""), ConfirmRows, ConfirmKeys) { Hotkeys = ConfirmHotkeys };
                if (await PickAsync(removing, 0, cancellationToken).ConfigureAwait(false) != 1)
                {
                    Sink.Notice(ChatScreen.KeptNotice);
                    continue;
                }

                saved.RemoveAt(entry);
                _settings.Update(d => d.ShellIsolationHosts = [.. saved]);
                Sink.Notice(HostRemovedNotice(going?.Target ?? old!));
                cursor = Math.Min(index, saved.Count + AddItem);
                changed = true;
                continue;
            }

            // This PC's own addresses count for a new target only (2026-12-25, the review's #19): the router can give a listed address to this PC, and
            // its note must still change.
            var (added, error) = Shell.IsolationHosts.Parse(typed);
            if (added is not null && (old is null || added.Target != parsed[entry].Host?.Target))
            {
                (added, error) = Shell.IsolationHosts.Parse(typed, OwnAddresses());
            }

            if (added is null)
            {
                Sink.Notice(HostRefusedNotice(typed, error!));
                continue;
            }

            // The same address and port is one entry whatever its note says; the one being edited is itself, so a note can change alone.
            if (parsed.Where((_, i) => i != entry).Any(p => p.Host?.Target == added.Target))
            {
                Sink.Notice(HostDuplicateNotice(added.Target));
                continue;
            }

            if (added.Saved == old)
            {
                continue;
            }

            if (old is null)
            {
                saved.Add(added.Saved);
                cursor = saved.Count + AddItem;
            }
            else
            {
                saved[entry] = added.Saved;
            }

            _settings.Update(d => d.ShellIsolationHosts = [.. saved]);
            Sink.Notice(old is null ? HostAddedNotice(added.Target) : HostChangedNotice(added.Target));
            changed = true;
        }
    }

    /// <summary>This PC's own IPv4 addresses, which the hosts list refuses (2026-12-24): Windows keeps them closed to every container. Tests swap it.</summary>
    internal Func<IReadOnlyCollection<uint>> OwnAddresses { get; set; } = ReadOwnAddresses;

    private static HashSet<uint> ReadOwnAddresses()
    {
        try
        {
            return [.. System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces().SelectMany(nic => nic.GetIPProperties().UnicastAddresses)
                .Where(u => u.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork).Select(u => Shell.IsolationHosts.Number(u.Address))];
        }
        catch (System.Net.NetworkInformation.NetworkInformationException)
        {
            return [];   // the entry is taken; it only opens nothing
        }
    }

    /// <summary>
    /// The read-folders list (2026-11-30, the shell sandboxing plan): the forbidden strings' shape. The add row opens a typed slot under the list
    /// (2026-12-02, the user's ask: a path pasted, as the allowed commands' add row; the prompt line without the pane), and with the pane
    /// <see cref="ReadFolderBrowseButton"/> (<c>b</c>) opens the <c>/cwd browse</c> tree the working-directory row uses (the add row's own door
    /// until then). Each folder goes through <see cref="Shell.ShellContainment.ReadFolderReason"/> and a refusal says why. Enter or Del on a
    /// folder removes it after a yes. True when anything changed. Internal for <c>/tools</c>.
    /// </summary>
    internal async Task<bool> EditReadFoldersAsync(CancellationToken cancellationToken)
    {
        bool changed = false;
        int cursor = 0;
        string title = QualifiedName(SettingsField.ShellIsolationReadFolders);
        while (true)
        {
            var folders = _settings.Current.ShellIsolationReadFolders.ToList();
            var ruled = RuledRows.Of([[Markup.Escape(AddReadFolderRow)], folders.Select(Markup.Escape).ToList()]);
            bool browse = _browseFolder is not null && _pane.Enabled;
            var page = new MenuPage(Crumb(title), ruled.Rows, browse ? ReadFoldersBrowseKeys : ReadFoldersKeys)
            {
                Headings = ruled.Headings,
                Footer = (_, row) =>
                {
                    int at = ruled.ItemOf(row);
                    return at > 0 && at <= folders.Count ? new MenuFooter(folders[at - 1], ReadFolderNote)
                        : at == 0 ? new MenuFooter(browse ? AddReadFolderNote : AddReadFolderNoteTyped) : null;
                },
            };
            if (await PickListAsync(page, ruled.RowOf(cursor), cancellationToken, browse ? ReadFolderButtons : null).ConfigureAwait(false) is not { } pick)
            {
                return changed;
            }

            int index = ruled.ItemOf(pick.Row);
            bool browsed = pick.Button >= 0;   // the one button is browse (2026-12-02)
            if (!browsed && (index < 0 || (pick.Remove && index == 0)))
            {
                cursor = Math.Max(0, index);
                continue;
            }

            cursor = browsed ? 0 : index;
            if (!browsed && index > 0)
            {
                string folder = folders[index - 1];
                var removing = new MenuPage(RemoveReadFolderQuestion(folder), ConfirmRows, ConfirmKeys) { Hotkeys = ConfirmHotkeys };
                if (await PickAsync(removing, 0, cancellationToken).ConfigureAwait(false) != 1)
                {
                    Sink.Notice(ChatScreen.KeptNotice);
                    continue;
                }

                _settings.Update(d => d.ShellIsolationReadFolders = [.. d.ShellIsolationReadFolders.Where(f => !string.Equals(f, folder, StringComparison.OrdinalIgnoreCase))]);
                Sink.Notice(ReadFolderRemovedNotice(folder));
                changed = true;
                continue;
            }

            string typed;
            if (browsed && _browseFolder is not null)
            {
                typed = await _browseFolder(cancellationToken).ConfigureAwait(false) ?? "";
            }
            else
            {
                InputResult result;
                if (_pane.Enabled)
                {
                    result = await _pane.EditAsync(page with { Hint = EditKeys }, 0, _input, "", allowEmpty: false, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    Flow.Notice(PromptTitle(title, EditKeys));
                    result = await _input.ReadAsync("", remember: false, allowEmpty: false, cancellationToken: cancellationToken, escapeCancels: true).ConfigureAwait(false);
                }

                typed = result is InputResult.Submitted submitted ? UnquotePath(submitted.Text) : "";
            }

            if (typed.Length == 0)
            {
                continue;   // nothing chosen (the picker's "" is the profile's folder, never a read folder): back on the list
            }

            changed |= AddReadFolder(typed, Sink);
        }
    }

    /// <summary>
    /// The read folders' add step (2026-12-03, plan reactive-taco item #2: shared by the list's add slot and <c>/shell isolation folders &lt;folder&gt;</c>,
    /// which the doctor's <c>+</c> note runs): <paramref name="typed"/> unquoted as a paste is, made full when it is fully qualified (a relative
    /// entry kept as typed), then refused as a duplicate (case ignored) or by <see cref="Shell.ShellContainment.ReadFolderReason"/> (the
    /// icacls line on its own row for one that needs an administrator), else saved; each with its notice to <paramref name="sink"/>. Whether it
    /// added.
    /// </summary>
    internal bool AddReadFolder(string typed, INoticeSink sink)
    {
        ArgumentNullException.ThrowIfNull(typed);
        ArgumentNullException.ThrowIfNull(sink);
        string unquoted = UnquotePath(typed);
        string full = Path.IsPathFullyQualified(unquoted) ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(unquoted)) : unquoted;
        if (_settings.Current.ShellIsolationReadFolders.Any(f => string.Equals(f, full, StringComparison.OrdinalIgnoreCase)))
        {
            sink.Notice(ReadFolderDuplicateNotice(full));
            return false;
        }

        if (Shell.ShellContainment.ReadFolderReason(full, Shell.ShellHost.Here, Shell.ShellContainment.SystemFolders(), Directory.Exists) is { } reason)
        {
            sink.Notice(ReadFolderRefusedNotice(full, reason));
            if (reason == Shell.ShellText.ReadFolderNeedsAdmin)
            {
                sink.Notice("  " + Shell.ShellText.OpenToContainersCommand(full));   // its own row, to copy (2026-12-01, the user's ask)
            }

            return false;
        }

        _settings.Update(d => d.ShellIsolationReadFolders = [.. d.ShellIsolationReadFolders, full]);
        sink.Notice(ReadFolderAddedNotice(full));
        return true;
    }

    /// <summary>
    /// <see cref="RestoreForbiddenButton"/>'s press (2026-10-08): <paramref name="forbidden"/> (the list as shown) already the
    /// defaults, case ignored, is <see cref="ForbiddenAlreadyDefaultsNotice"/> and nothing asked; otherwise
    /// <see cref="RestoreForbiddenQuestion"/> on No, and a yes saves <see cref="Shell.ForbiddenStrings.Defaults"/> whole. True when saved.
    /// </summary>
    private async Task<bool> RestoreForbiddenDefaultsAsync(IReadOnlyList<string> forbidden, CancellationToken cancellationToken)
    {
        var defaults = Shell.ForbiddenStrings.Defaults;
        if (forbidden.SequenceEqual(defaults, StringComparer.OrdinalIgnoreCase))
        {
            Sink.Notice(ForbiddenAlreadyDefaultsNotice);
            return false;
        }

        var restoring = new MenuPage(RestoreForbiddenQuestion(forbidden.Count, defaults.Count), ConfirmRows, ConfirmKeys) { Hotkeys = ConfirmHotkeys };
        if (await PickAsync(restoring, 0, cancellationToken).ConfigureAwait(false) != 1)
        {
            Sink.Notice(ChatScreen.KeptNotice);
            return false;
        }

        _settings.Update(d => d.ShellPoliceForbiddenStrings = Shell.ForbiddenStrings.Defaults);
        Sink.Notice(ForbiddenRestoredNotice(defaults.Count));
        return true;
    }

    /// <summary>
    /// The police's jurisdiction checklist (2026-12-04, the user's ask), <see cref="EditCodeLanguagesAsync"/>'s shape: one
    /// <see cref="PoliceJurisdictionLabel"/> row per jurisdiction, Enter or Space flipping a switchable one and saving at once, the list re-shown
    /// until Esc. The outside and trusted paths refuse to go (<see cref="Shell.ShellText.PoliceAlwaysOn"/>); <c>select all</c>/<c>none</c> set only the
    /// four switchable ones, wherever the cursor is, and save nothing when nothing would change. While the police isn't in force (the effective settings,
    /// so <c>--no-police</c> and its variable count) the caption says the shell isn't checked (the project file's row still holds for the file tools);
    /// it still opens, to set it ahead. True when anything was
    /// flipped.
    /// </summary>
    private async Task<bool> EditPoliceJurisdictionAsync(CancellationToken cancellationToken)
    {
        bool changed = false;
        int cursor = 0;
        var names = Shell.ShellText.PoliceJurisdictionNames;
        var filter = new ChecklistFilter();   // typed to narrow the rows (2026-12-23), kept across the passes
        while (true)
        {
            var saved = _settings.Current;
            var labels = names.Select((name, i) => Shell.ShellText.PoliceJurisdictionGlyphs[i] + " " + name).ToList();
            int nameCells = labels.Max(TextCells.Width);
            var rows = labels.Select((label, i) => PoliceJurisdictionLabel(label, Shell.ShellPoliceChecks.SwitchOn(saved, (Shell.PoliceJurisdiction)i),
                Shell.ShellText.PoliceJurisdictionDescriptions[i], nameCells)).ToList();
            var page = new MenuPage(Crumb(QualifiedName(SettingsField.ShellPoliceJurisdiction)), rows, ToggleKeys)
            {
                SpaceToggles = true,
                HintAt = row => row >= 0 && row < names.Length && Shell.ShellPoliceChecks.Always((Shell.PoliceJurisdiction)row) ? LockedToggleKeys : null,
                Caption = EffectiveNow().ShellPolice ? null : Shell.ShellText.JurisdictionPoliceOffNote,
            };
            var picked = await PickFilteredChecklistAsync(page, PlainRows(rows), cursor, filter, cancellationToken).ConfigureAwait(false);
            if (picked is not { } pick)
            {
                return changed;
            }

            cursor = pick.Row >= 0 ? pick.Row : cursor;
            // The buttons first: they come back with the cursor's row too, and select none on a locked row clears the switchable ones shown
            // (2026-12-23: the rows the filter shows).
            if (pick.Button >= 0)
            {
                if (pick.Button is not (SelectAllIndex or SelectNoneIndex))
                {
                    continue;
                }

                bool all = pick.Button == SelectAllIndex;
                var pressed = Shell.ShellPoliceChecks.Switchable.Where(which => pick.Shown.Contains((int)which)).ToList();
                if (pressed.All(which => Shell.ShellPoliceChecks.SwitchOn(saved, which) == all))
                {
                    continue;   // already all on, or all off: nothing to save
                }

                Apply(SettingsField.ShellPoliceJurisdiction, d =>
                {
                    foreach (var which in pressed)
                    {
                        Shell.ShellPoliceChecks.SetSwitch(d, which, all);
                    }
                });
                changed = true;
                continue;
            }

            if (pick.Row < 0)
            {
                continue;   // the no-match row
            }

            var row = (Shell.PoliceJurisdiction)pick.Row;
            if (Shell.ShellPoliceChecks.Always(row))
            {
                Sink.Error(Shell.ShellText.PoliceAlwaysOn);
                continue;
            }

            bool on = !Shell.ShellPoliceChecks.SwitchOn(saved, row);
            Apply(SettingsField.ShellPoliceJurisdiction, d => Shell.ShellPoliceChecks.SetSwitch(d, row, on));
            changed = true;
        }
    }

    /// <summary>
    /// <c>/shell police project|strings|databases|admin on|off</c> (2026-12-04, the user's pick), <see cref="SetFromCommandAsync"/>'s sibling for the one
    /// field that holds four: the state it already has said (<c>Shell police databases: already off</c>) and nothing saved; else saved through
    /// <see cref="Apply"/>, whose notice names what's off. No question (one check, not the whole police). While the police isn't in force it still
    /// saves and says the shell isn't checked until it's on (<see cref="Shell.ShellText.JurisdictionPoliceOffNotice"/>). True when it saved.
    /// </summary>
    internal bool SetJurisdictionFromCommand(Shell.PoliceJurisdiction which, bool on)
    {
        string word = Shell.ShellText.JurisdictionWord(which);
        if (Shell.ShellPoliceChecks.SwitchOn(_settings.Current, which) == on)
        {
            Sink.Notice(Shell.ShellText.AlreadyNotice(Shell.ShellText.JurisdictionSetting(word), on ? "on" : "off"));
            return false;
        }

        Apply(SettingsField.ShellPoliceJurisdiction, d => Shell.ShellPoliceChecks.SetSwitch(d, which, on));
        if (!EffectiveNow().ShellPolice)
        {
            Sink.Notice(Shell.ShellText.JurisdictionPoliceOffNotice);
        }

        return true;
    }

    /// <summary>
    /// The code-languages list under the settings list (2026-09-21): one <see cref="CodeLanguageLabel"/> row
    /// per <see cref="Shell.CodeLanguages.Names"/> entry, Enter or Space flipping it and saving at once, the
    /// list re-shown until ESC; the last language on refuses to go (<see cref="LastLanguageError"/>).
    /// True when anything was flipped.
    /// </summary>
    private async Task<bool> EditCodeLanguagesAsync(CancellationToken cancellationToken)
    {
        bool changed = false;
        int cursor = 0;
        var installed = _installedLanguages();
        var filter = new ChecklistFilter();   // typed to narrow the rows (2026-12-23), kept across the passes
        while (true)
        {
            var enabled = Shell.CodeLanguages.Resolve(_settings.Current).Select(Shell.CodeLanguages.Name).ToHashSet(StringComparer.Ordinal);
            var page = new MenuPage(Crumb(QualifiedName(SettingsField.ShellCodeLanguages)), Shell.CodeLanguages.Names.Select(name => CodeLanguageLabel(name, enabled.Contains(name), installed.Contains(name))).ToList(), ToggleKeys) { SpaceToggles = true };
            var picked = await PickFilteredChecklistAsync(page, PlainRows(page.Rows), cursor, filter, cancellationToken).ConfigureAwait(false);
            if (picked is not { } pick)
            {
                return changed;
            }

            if (pick.Row < 0 && pick.Button < 0)
            {
                continue;   // the no-match row
            }

            cursor = pick.Row >= 0 ? pick.Row : cursor;
            // All and none act on the rows the filter shows (2026-12-23); one language always stays.
            var next = ChecklistNext(Shell.CodeLanguages.Names, enabled, pick, StringComparer.Ordinal);
            if (next.Count == 0)
            {
                Sink.Error(LastLanguageError);
                continue;
            }

            if (next.Count == enabled.Count && next.All(enabled.Contains))
            {
                continue;   // select all with every language on: nothing to save
            }

            Apply(SettingsField.ShellCodeLanguages, d => d.ShellCodeLanguages = next);
            changed = true;
        }
    }

    /// <summary>
    /// The toolbar's checklist under the settings list (2026-09-29, the user's ask: <c>Show toolbar</c> a multiple choice in
    /// place of its switch): one <see cref="App.ToolbarItems.Label"/> row per item, Enter or Space flipping it and saving at
    /// once, the list re-shown until ESC. Nothing has to stay: nothing checked is no toolbar. Its buttons are the checklists'
    /// and <see cref="DefaultsButton"/> (2026-09-29). Since 2026-10-12 (the user's ask, the home bar picker's move keys) the rows
    /// are the strip's order (<see cref="App.ToolbarItems.Order"/>): Shift+↑↓ moves the cursor's row a place, Shift+Home/End to the
    /// top or the bottom; Delete unchecks it; default puts the order back with the checks. Since 2026-10-13 (the user's ask) the rows
    /// are two groups, pinned left and pinned right, the path no longer held last (<see cref="EditSidedChecklistAsync"/>).
    /// True when anything changed.
    /// </summary>
    private async Task<bool> EditToolbarItemsAsync(CancellationToken cancellationToken)
    {
        return await EditSidedChecklistAsync(ToolbarChecklist, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The hint bar's checklist under the settings list (2026-10-12, the user's ask: the other bars' checklist for the hint bar):
    /// one <see cref="App.StatusBarItems.Label"/> row per section in the row's order (<see cref="App.StatusBarItems.Order"/>), Enter or
    /// Space flipping it and saving at once; Shift+↑↓ moves the cursor's section a place, Shift+Home/End to the top or the bottom,
    /// Delete unchecks it; select all, select none and default (every section but the working directory, the row's own order) on the title row. The list is
    /// re-shown until ESC, the row redrawing under it. Since 2026-10-13 (the user's ask) two groups, pinned left and pinned right
    /// (<see cref="EditSidedChecklistAsync"/>). True when anything changed.
    /// </summary>
    private async Task<bool> EditStatusBarAsync(CancellationToken cancellationToken)
    {
        return await EditSidedChecklistAsync(StatusBarChecklist, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// <c>/toolbar edit</c> (2026-10-12, the user's ask: as <c>/homebar edit</c> opens its picker): the <c>Toolbar</c> row's
    /// checklist (<see cref="EditToolbarItemsAsync"/>) on its own. <paramref name="own"/>: the pane is the checklist's and closes as
    /// it ends. True when anything changed.
    /// </summary>
    public Task<bool> EditToolbarAsync(bool own, CancellationToken cancellationToken) =>
        OwnPageAsync(SettingsTab.Layout, own, () => EditToolbarItemsAsync(cancellationToken));

    /// <summary>
    /// <c>/perfbar edit</c> (2026-10-12, the user's ask, as <see cref="EditToolbarAsync"/>): the <c>Performance bar</c> row's
    /// checklist (<see cref="EditPerfBarAsync(CancellationToken)"/>) on its own; <paramref name="own"/> as there. True when anything changed.
    /// </summary>
    public Task<bool> EditPerformanceBarAsync(bool own, CancellationToken cancellationToken) =>
        OwnPageAsync(SettingsTab.Layout, own, () => EditPerfBarAsync(cancellationToken));

    /// <summary>The queue-mode picker under the settings list (2026-10-09): one <see cref="QueueModeLabel"/> row per <see cref="QueueMode.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickQueueModeAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.QueueMode)), QueueMode.Names.Select(QueueModeLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Array.IndexOf(QueueMode.Names, saved.QueueMode), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = QueueMode.Names[index];
        Apply(SettingsField.QueueMode, d => d.QueueMode = name);
        return true;
    }

    /// <summary>The queue-cancel-mode picker under the settings list: one <see cref="QueueCancelModeLabel"/> row per <see cref="QueueCancelMode.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickQueueCancelModeAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.QueueCancelMode)), QueueCancelMode.Names.Select(QueueCancelModeLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Array.IndexOf(QueueCancelMode.Names, saved.QueueCancelMode), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = QueueCancelMode.Names[index];
        Apply(SettingsField.QueueCancelMode, d => d.QueueCancelMode = name);
        return true;
    }

    /// <summary>
    /// The performance bar's page under the settings list (2026-09-30, the user's ask: the toolbar's checklist): one
    /// <see cref="PerfBarItems.Label"/> row per meter, Enter or Space flipping it and saving at once, nothing checked no bar; on
    /// the title row the checklists' select all and select none, and default (2026-10-02, the user's ask: CPU, RAM, GPU and
    /// VRAM; CTX too since 2026-11-30). The looks were radio buttons after default until 2026-10-12 (the user's call); <c>/perfbar &lt;look&gt;</c> sets
    /// the look. The list is re-shown until ESC, the bar redrawing under it. Since 2026-10-12 (the user's ask, the home bar picker's move keys) the rows are the bar's order
    /// (<see cref="PerfBarItems.Order"/>): Shift+↑↓ moves the cursor's meter a place, Shift+Home/End to the top or the bottom;
    /// Delete unchecks it; default puts the order back with the checks (the look stays). Later on 2026-10-13 (the user's ask: the home
    /// bar's pinning) the rows are in three groups, <see cref="PinnedLeftHeading"/>, <see cref="PinnedCenterHeading"/> and
    /// <see cref="PinnedRightHeading"/>, Shift+←/→ moving the cursor's meter a group over (<see cref="EditSidedChecklistAsync"/>, the tool
    /// bar's and the hint bar's), every meter center by default; default puts the sides back too. True when anything changed.
    /// </summary>
    private Task<bool> EditPerfBarAsync(CancellationToken cancellationToken) => EditSidedChecklistAsync(PerfBarChecklist, cancellationToken);

    /// <summary>
    /// The Toolbar order page under the settings list (2026-10-12, the user's ask: the hint bar, the toolbar, the performance bar
    /// and the home bar in any order; the move keys of Show toolbar's checklist): one <see cref="PaneBars.Label"/> row per bar in the
    /// saved order, a bar that is off marked so. Shift+↑↓ (or Alt) moves the cursor's bar a place, Shift+Home/End to the top or the
    /// bottom, saving at once, the pane redrawing in the new order under the page; <c>⊡ default</c> on the title row (D; the user's
    /// ask, later that day: a way back on the page itself) puts <see cref="PaneBars.Names"/>' order back. Nothing to check, so Enter,
    /// Space and Delete do nothing. The list is re-shown until ESC. True when anything changed.
    /// </summary>
    private async Task<bool> EditBarOrderAsync(CancellationToken cancellationToken)
    {
        bool changed = false;
        int cursor = 0;
        while (true)
        {
            var saved = _settings.Current;
            var order = PaneBars.Order(saved.BarOrder);
            var page = new MenuPage(Crumb(QualifiedName(SettingsField.BarOrder)), order.Select(id => PaneBars.Label(id, PaneBars.Shown(id, saved))).ToList(), BarOrderKeys);
            var picked = await PickOrderedChecklistAsync(page, cursor, cancellationToken, BarOrderButtons).ConfigureAwait(false);
            if (picked is not { } pick)
            {
                return changed;
            }

            cursor = pick.Row;
            if (pick.Move != 0)
            {
                var (moved, at) = ItemOrder.Move(order, pick.Row, pick.Move);
                cursor = at;
                if (at != pick.Row)
                {
                    Apply(SettingsField.BarOrder, d => d.BarOrder = PaneBars.SaveOrder(moved));
                    changed = true;
                }

                continue;
            }

            if (pick.Button == BarOrderDefaultIndex && PaneBars.SaveOrder(order) is not null)
            {
                Apply(SettingsField.BarOrder, d => d.BarOrder = null);
                changed = true;
            }

            // Enter, Space or Delete on a row, or default with the order already the default: nothing to save.
        }
    }

    /// <summary>The HF download type picker under the settings list (2026-09-30): one <see cref="EmbeddedHfDownloadTypeLabel"/> row per <see cref="NeonSidekick.EmbeddedLlm.EmbeddedHfDownloadTypes.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickEmbeddedHfDownloadTypeAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var names = NeonSidekick.EmbeddedLlm.EmbeddedHfDownloadTypes.Names;
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.EmbeddedHfDownloadType)), names.Select(EmbeddedHfDownloadTypeLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Math.Max(0, Array.FindIndex(names, n => string.Equals(n, saved.EmbeddedHfDownloadType, StringComparison.OrdinalIgnoreCase))), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = names[index];
        Apply(SettingsField.EmbeddedHfDownloadType, d => d.EmbeddedHfDownloadType = name);
        return true;
    }

    /// <summary>
    /// The KV cache picker (2026-12-02): a <c>fit</c> row per <see cref="NeonSidekick.EmbeddedLlm.EmbeddedFitContext.Values"/> entry (<c>fit 32k</c> …
    /// <c>fit 256k</c>, the fit target merged in later that day, the user's call), then <c>16-bit</c>, <c>8-bit</c>, <c>4-bit</c>; the saved one under
    /// the cursor. A fit row saves both the cache's word and the target; a fixed one the word alone, the target kept for a later fit.
    /// </summary>
    private async Task<bool> PickEmbeddedKvCacheAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var rows = KvCacheChoices();
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.EmbeddedKvCache)), rows.Select(r => EmbeddedKvCacheLabel(r.Word, r.Target)).ToList(), PickKeys);
        string current = NeonSidekick.EmbeddedLlm.EmbeddedKvCache.Effective(saved.EmbeddedKvCache);
        int target = NeonSidekick.EmbeddedLlm.EmbeddedFitContext.Effective(saved.EmbeddedFitContext);
        int at = rows.FindIndex(r => r.Word == current && (r.Target is null || r.Target == target));
        int? picked = await PickAsync(page, Math.Max(0, at), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        var (word, chosen) = rows[index];
        Apply(SettingsField.EmbeddedKvCache, d =>
        {
            d.EmbeddedKvCache = word;
            if (chosen is { } tokens)
            {
                d.EmbeddedFitContext = tokens;
            }
        });
        return true;
    }

    /// <summary>
    /// The <c>Shell › Police</c> picker (2026-12-02, the user's ask and names: <c>Shell › Police</c> and <c>Shell police watch</c> one row, the third value <c>strict</c>): <c>off</c>,
    /// <c>on</c>, and <c>watch</c> where the watch can run (Windows), each with what it does; the saved one under the cursor. <c>off</c> asks first
    /// (2026-10-02, the user's ask), on the same pane as the yolo button's question. Both stored switches are set (<see cref="SetPolice"/>).
    /// </summary>
    private async Task<bool> PickShellPoliceAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var modes = Shell.ShellText.PoliceModes(Shell.ShellHost.Here.Backends.HasFlag(Shell.ShellBackends.Watch));
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.ShellPolice)), modes.Select(ShellPoliceLabel).ToList(), PickKeys);
        string current = FieldValue(SettingsField.ShellPolice, saved, _settings.ProfileDirectory);
        int? picked = await PickAsync(page, Math.Max(0, modes.ToList().IndexOf(current)), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        if (modes[index] == current)
        {
            return Unchanged();
        }

        string mode = modes[index];
        if (mode == Shell.ShellText.PoliceOff)
        {
            var question = new MenuPage(PoliceOffConfirmQuestion, ConfirmRows, ConfirmKeys) { Hotkeys = ConfirmHotkeys };
            if (await PickAsync(question, 0, cancellationToken).ConfigureAwait(false) != 1)
            {
                return LeftAsIs();
            }
        }

        Apply(SettingsField.ShellPolice, data => SetPolice(data, mode));
        return true;
    }

    /// <summary>The police picker on its own, for a page opened straight (<see cref="ShowFieldAsync"/>'s <c>edit</c>). True when the mode changed.</summary>
    internal Task<bool> EditShellPoliceAsync(CancellationToken cancellationToken) => PickShellPoliceAsync(_settings.Current, cancellationToken);

    /// <summary>A police picker row: the toolbar's glyph (2026-12-02), the value padded, then what it does, dim. Pinned.</summary>
    public static string ShellPoliceLabel(string mode) => Markup.Escape(Glyphed(ValueGlyph(SettingsField.ShellPolice, mode)) + mode.PadRight(Shell.ShellText.PoliceWordCells)) + Theme.DimMarkup(Shell.ShellText.DescribePolice(mode));

    /// <summary>
    /// <paramref name="data"/>'s two police switches for <paramref name="mode"/> (2026-12-02): <c>off</c> both off, <c>on</c> the police alone,
    /// <c>watch</c> both on. Pure on <paramref name="data"/>.
    /// </summary>
    public static void SetPolice(AppSettingsData data, string mode)
    {
        ArgumentNullException.ThrowIfNull(data);
        data.ShellPolice = mode != Shell.ShellText.PoliceOff;
        data.ShellPoliceWatch = mode == Shell.ShellText.PoliceDetective;
    }

    /// <summary>The KV cache picker's rows in order: each fit target, then the fixed precisions. Pure.</summary>
    public static List<(string Word, int? Target)> KvCacheChoices() =>
    [
        .. NeonSidekick.EmbeddedLlm.EmbeddedFitContext.Values.Select(v => (NeonSidekick.EmbeddedLlm.EmbeddedKvCache.Fit, (int?)v)),
        .. NeonSidekick.EmbeddedLlm.EmbeddedKvCache.Names.Where(n => n != NeonSidekick.EmbeddedLlm.EmbeddedKvCache.Fit).Select(n => (n, (int?)null)),
    ];

    /// <summary>A KV cache picker row: <c>fit 128k</c> or the precision, padded, then what it does, dim; <paramref name="marked"/> draws the value in
    /// <see cref="Theme.MarkedMarkup"/> (2026-12-09, Item #10: <c>/hf</c>'s picker marks the saved one). Pinned.</summary>
    public static string EmbeddedKvCacheLabel(string name, int? target = null, bool marked = false) =>
        (marked ? Theme.MarkedMarkup : (Func<string, string>)Markup.Escape)(NeonSidekick.EmbeddedLlm.EmbeddedLlmText.KvSettingValue(name, target ?? NeonSidekick.EmbeddedLlm.EmbeddedFitContext.Default).PadRight(10))
        + Theme.DimMarkup(target is { } tokens ? NeonSidekick.EmbeddedLlm.EmbeddedLlmText.KvFitDescribe(tokens) : NeonSidekick.EmbeddedLlm.EmbeddedKvCache.Describe(name));

    /// <summary>An HF download type picker row: the name padded, then what it does, dim.</summary>
    public static string EmbeddedHfDownloadTypeLabel(string name) =>
        Markup.Escape(name.PadRight(10)) + Theme.DimMarkup(NeonSidekick.EmbeddedLlm.EmbeddedHfDownloadTypes.Describe(name));

    /// <summary>The Botchat multi-embedded picker (later on 2026-09-29): one <see cref="BotChatMultiEmbeddedLabel"/> row per <see cref="App.BotChatMultiEmbedded.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickBotChatMultiEmbeddedAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var names = App.BotChatMultiEmbedded.Names;
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.BotChatMultiEmbedded)), names.Select(BotChatMultiEmbeddedLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Math.Max(0, Array.FindIndex(names, n => string.Equals(n, saved.BotChatMultiEmbedded, StringComparison.OrdinalIgnoreCase))), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = names[index];
        Apply(SettingsField.BotChatMultiEmbedded, d => d.BotChatMultiEmbedded = name);
        return true;
    }

    /// <summary>The botchat-LLM-mode picker under the settings list (later on 2026-09-25): one <see cref="BotChatLlmModeLabel"/> row per <see cref="App.BotChatLlmMode.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickBotChatLlmModeAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var names = App.BotChatLlmMode.Names;
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.BotChatLlmMode)), names.Select(BotChatLlmModeLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Math.Max(0, Array.IndexOf(names, saved.BotChatLlmMode)), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = names[index];
        Apply(SettingsField.BotChatLlmMode, d => d.BotChatLlmMode = name);
        return true;
    }

    /// <summary>The reasoning-estimate picker under the settings list (2026-09-29): one <see cref="ReasoningEstimateLabel"/> row per <see cref="Llm.ReasoningEstimates.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickReasoningEstimateAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var names = Llm.ReasoningEstimates.Names;
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.LlmReasoningEstimate)), names.Select(ReasoningEstimateLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Math.Max(0, Array.FindIndex(names, n => string.Equals(n, saved.LlmReasoningEstimate?.Trim(), StringComparison.OrdinalIgnoreCase))), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = names[index];
        Apply(SettingsField.LlmReasoningEstimate, d => d.LlmReasoningEstimate = name);
        return true;
    }

    /// <summary>The mid-turn-usage picker under the settings list (2026-09-25): one <see cref="MidTurnUsageLabel"/> row per <see cref="MidTurnUsageMode.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickMidTurnUsageAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var names = MidTurnUsageMode.Names;
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.LlmMidTurnUsage)), names.Select(MidTurnUsageLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Math.Max(0, Array.IndexOf(names, saved.LlmMidTurnUsage)), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = names[index];
        Apply(SettingsField.LlmMidTurnUsage, d => d.LlmMidTurnUsage = name);
        return true;
    }

    /// <summary>The STT-destination picker under the settings list (2026-10-02): one <see cref="SttDestinationLabel"/> row per <see cref="SttDestinationMode.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickSttDestinationAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var names = SttDestinationMode.Names;
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.SttDestination)), names.Select(SttDestinationLabel).ToList(), _openOnly ? KeepKeys : PickKeys);   // alone (a bare /stt destination, 2026-12-19) Esc closes it
        int? picked = await PickAsync(page, Math.Max(0, Array.IndexOf(names, saved.SttDestination)), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = names[index];
        Apply(SettingsField.SttDestination, d => d.SttDestination = name);
        return true;
    }

    /// <summary>The botchat-image-mode picker under the settings list (2026-09-25): one <see cref="BotChatImageModeLabel"/> row per <see cref="App.BotChatImageMode.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickBotChatImageModeAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var names = App.BotChatImageMode.Names;
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.BotChatImageMode)), names.Select(BotChatImageModeLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Math.Max(0, Array.IndexOf(names, saved.BotChatImageMode)), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = names[index];
        Apply(SettingsField.BotChatImageMode, d => d.BotChatImageMode = name);
        return true;
    }

    /// <summary>
    /// The <c>Botchat limited workflows</c> checklist (later on 2026-10-04, the user's ask; in place of the
    /// <c>Botchat txt2img workflow</c> / <c>Botchat img2img workflow</c> pickers of 2026-09-25 and 2026-09-27):
    /// <see cref="EditWorkflowChecklistAsync"/>, <c>ComfyUI workflows offered</c>'s loop, over every installed workflow — <c>ComfyUI workflows offered</c> has no say (the
    /// user's pick, the pickers' rule) — each row with its kind, family and size (<see cref="ComfyOfferedRow"/>). Enter or Space flips
    /// one, A every one, N none, saved at once; a name ticked before but no longer installed is dropped as the list opens
    /// (<see cref="StaleDroppedNotice"/>). Its caption said the list waited while <c>Botchat ComfyUI enabled</c> was on, until that
    /// switch went (2026-10-27).
    /// </summary>
    private Task<bool> EditBotChatLimitedComfyAsync(CancellationToken cancellationToken) =>
        EditWorkflowChecklistAsync(
            SettingsField.BotChatLimitedComfyWorkflows,
            d => d.BotChatLimitedComfyWorkflows,
            (d, next) => d.BotChatLimitedComfyWorkflows = next.Count == 0 ? null : next,
            cancellationToken);

    /// <summary>The memory-mode picker under the settings list (2026-10-04): one <see cref="MemoryModeLabel"/> row per <see cref="App.MemoryMode.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickMemoryModeAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var names = App.MemoryMode.Names;
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.MemoryMode)), names.Select(MemoryModeLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Math.Max(0, Array.IndexOf(names, saved.MemoryMode)), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = names[index];
        if (string.Equals(name, saved.MemoryMode, StringComparison.Ordinal))
        {
            return Unchanged();   // the mode in force picked again, as a toggle's own value is
        }

        Apply(SettingsField.MemoryMode, d => d.MemoryMode = name);
        return true;
    }

    /// <summary>The botchat-memory-mode picker under the settings list (2026-10-04): one <see cref="BotChatMemoryModeLabel"/> row per <see cref="App.BotChatMemoryMode.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickBotChatMemoryModeAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var names = App.BotChatMemoryMode.Names;
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.BotChatMemoryMode)), names.Select(BotChatMemoryModeLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Math.Max(0, Array.IndexOf(names, saved.BotChatMemoryMode)), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = names[index];
        Apply(SettingsField.BotChatMemoryMode, d => d.BotChatMemoryMode = name);
        return true;
    }

    /// <summary>
    /// The <c>Botchat limited skills</c> checklist (2026-09-27 as the preloaded skills'), <see cref="EditComfyOfferedAsync"/>'s loop
    /// over the skills a botchat sees: Enter or Space flips one, saved at once. A ticked name with no skill listed now (external skills
    /// off, another folder's own) is a row of its own after them (<see cref="LimitedGoneRow"/>, 2026-10-04, the user's call: until
    /// then it rode along unseen and even N kept it), never dropped by itself since it may come back; Enter unticks it, A keeps it, N
    /// clears it with the rest. Its caption said the list waited while <c>Botchat skills enabled</c> was on (2026-10-04), until that
    /// switch went (2026-10-27).
    /// </summary>
    private async Task<bool> EditBotChatLimitedSkillsAsync(CancellationToken cancellationToken)
    {
        bool changed = false;
        int cursor = 0;
        var filter = new ChecklistFilter();   // typed to narrow the rows (2026-12-23): a skill by its name and description, a gone one by its name
        while (true)
        {
            var skills = _botChatSkills();
            var chosen = _settings.Current.BotChatLimitedSkills ?? [];
            var gone = OfferedNames.Gone(chosen, skills.Select(s => s.Name), StringComparer.OrdinalIgnoreCase);
            if (skills.Count == 0 && gone.Count == 0)
            {
                Sink.Error(NoSkillsToLimit);
                return changed;
            }

            var on = chosen.Select(n => n.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var names = skills.Select(s => s.Name).Concat(gone).ToList();
            int width = names.Max(n => n.Length) + 2;
            var rows = skills.Select(s => LimitedSkillRow(s, on.Contains(s.Name), width)).Concat(gone.Select(n => LimitedGoneRow(n, width))).ToList();
            var page = new MenuPage(Crumb(QualifiedName(SettingsField.BotChatLimitedSkills)), rows, ToggleKeys)
            {
                SpaceToggles = true,
            };
            var matches = skills.Select(s => (string?)(s.Name + " " + s.Description)).Concat(gone.Select(n => (string?)n)).ToList();
            var picked = await PickFilteredChecklistAsync(page, matches, Math.Min(cursor, names.Count - 1), filter, cancellationToken).ConfigureAwait(false);
            if (picked is not { } pick)
            {
                return changed;
            }

            if (pick.Row < 0 && pick.Button < 0)
            {
                continue;   // the no-match row
            }

            cursor = pick.Row >= 0 ? pick.Row : cursor;
            // All and none act on the rows the filter shows (2026-12-23); a ticked name the list doesn't show stays as it was.
            var next = ChecklistNext(names, on, pick, StringComparer.OrdinalIgnoreCase);
            next.AddRange(on.Where(n => !names.Contains(n, StringComparer.OrdinalIgnoreCase)));
            if (next.Count == on.Count && next.All(on.Contains))
            {
                continue;   // a button that changes nothing saves nothing
            }

            Apply(SettingsField.BotChatLimitedSkills, d => d.BotChatLimitedSkills = next.Count == 0 ? null : next);
            changed = true;
        }
    }

    /// <summary>
    /// The <c>Botchat limited tools</c> checklist (2026-10-04, the user's ask): the tools of the eight groups a bot may have by group
    /// (<see cref="LimitedToolRows"/> over the screen's <c>BotChatToolGroups</c>: Camera, Clock, Image, Questions, Screen, Timers, Web
    /// and YouTube since 2026-10-22, the user's ask), headings never a stop. Enter or Space flips one, A every listed tool, N none,
    /// saved at once. A ticked name not listed (another group's, an MCP server's: the bots never get it) is dropped as the
    /// checklist opens, with <see cref="StaleDroppedNotice"/> (2026-10-22, as the file-backed lists do; a row under a heading of its
    /// own from 2026-10-04, while the list followed the MCP servers connected).
    /// </summary>
    private async Task<bool> EditBotChatLimitedToolsAsync(CancellationToken cancellationToken)
    {
        bool changed = false;
        bool pruned = false;
        int cursor = -1;
        var filter = new ChecklistFilter();   // typed to narrow the tools (2026-12-23): a group with none shown goes, its heading too
        while (true)
        {
            var groups = _botChatTools();
            var names = groups.SelectMany(g => g.Tools).Select(t => t.Name).Distinct(StringComparer.Ordinal).ToList();
            if (names.Count == 0)
            {
                Sink.Error(NoToolsToLimit);
                return changed;
            }

            if (!pruned)
            {
                pruned = true;
                var saved = _settings.Current.BotChatLimitedTools;
                changed = PruneStale(SettingsField.BotChatLimitedTools, saved, OfferedNames.Stale(saved, names, [], StringComparer.Ordinal), StringComparer.Ordinal,
                    (d, kept) => d.BotChatLimitedTools = kept.Count == 0 ? null : kept);
            }

            var chosen = _settings.Current.BotChatLimitedTools ?? [];
            var on = chosen.Select(n => n.Trim()).ToHashSet(StringComparer.Ordinal);
            var rows = LimitedToolRows(groups, on);
            if (cursor < 0)
            {
                cursor = Math.Max(0, rows.ToList().FindIndex(r => r.Tool is not null));
            }

            var page = new MenuPage(Crumb(QualifiedName(SettingsField.BotChatLimitedTools)), rows.Select(r => r.Markup).ToList(), ToggleKeys)
            {
                SpaceToggles = true,
                Headings = ToolsText.HeadingRows(rows),
                // The blank row before a heading (2026-12-23): no stop, and gone with its group under a filter.
                Notes = Enumerable.Range(0, rows.Count).Where(i => rows[i].Tool is null && !rows[i].Heading).ToHashSet(),
            };
            var matches = rows.Select(r => r.Tool is null ? "" : (string?)RowText(r.Markup)).ToList();
            var picked = await PickFilteredChecklistAsync(page, matches, Math.Min(cursor, rows.Count - 1), filter, cancellationToken).ConfigureAwait(false);
            if (picked is not { } pick)
            {
                return changed;
            }

            cursor = pick.Row >= 0 ? pick.Row : cursor;
            string? name = pick.Row >= 0 ? rows[pick.Row].Tool : null;
            // All and none act on the tools the filter shows (2026-12-23).
            var pressed = pick.Shown.Select(i => rows[i].Tool).OfType<string>().ToHashSet(StringComparer.Ordinal);
            List<string> next;
            if (pick.Button == SelectAllIndex)
            {
                next = [.. names.Where(n => on.Contains(n) || pressed.Contains(n))];
            }
            else if (pick.Button == SelectNoneIndex)
            {
                next = [.. names.Where(n => on.Contains(n) && !pressed.Contains(n))];
            }
            else if (name is null)
            {
                continue;   // a heading or a gap (the prompt without the pane lists them too) flips nothing
            }
            else
            {
                next = names.Where(n => on.Contains(n) != string.Equals(n, name, StringComparison.Ordinal)).ToList();
            }

            if (next.Count == names.Count(on.Contains) && next.All(on.Contains))
            {
                continue;   // a button that changes nothing saves nothing
            }

            Apply(SettingsField.BotChatLimitedTools, d => d.BotChatLimitedTools = next.Count == 0 ? null : next);
            changed = true;
        }
    }

    /// <summary>The botchat-img2img-mode picker under the settings list (2026-09-27): one <see cref="BotChatImg2ImgModeLabel"/> row per <see cref="App.BotChatImg2ImgMode.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickBotChatImg2ImgModeAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var names = App.BotChatImg2ImgMode.Names;
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.BotChatImg2ImgMode)), names.Select(BotChatImg2ImgModeLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Math.Max(0, Array.IndexOf(names, saved.BotChatImg2ImgMode)), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = names[index];
        Apply(SettingsField.BotChatImg2ImgMode, d => d.BotChatImg2ImgMode = name);
        return true;
    }

    /// <summary>The welcome-splash picker under the settings list: one <see cref="WelcomeSplashModeLabel"/> row per <see cref="UI.SplashMode.Names"/> entry, the saved one under the cursor (2026-09-24).</summary>
    private async Task<bool> PickWelcomeSplashModeAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.WelcomeSplash)), UI.SplashMode.Names.Select(WelcomeSplashModeLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Array.IndexOf(UI.SplashMode.Names, saved.WelcomeSplashMode), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = UI.SplashMode.Names[index];
        Apply(SettingsField.WelcomeSplash, d => d.WelcomeSplashMode = name);
        return true;
    }

    /// <summary>
    /// The Hints bar picker under the settings list (2026-10-14): one <see cref="HintsBarLabel"/> row per <see cref="UI.HintsBarMode.Names"/>
    /// entry, the word in force under the cursor (a hand-edited word, the default's). The pane follows at its next tick.
    /// </summary>
    private async Task<bool> PickHintsBarAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        string current = UI.HintsBarMode.Name(UI.HintsBarMode.Resolve(saved.HintsBar));
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.HintsBar)), UI.HintsBarMode.Names.Select(HintsBarLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Array.IndexOf(UI.HintsBarMode.Names, current), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = UI.HintsBarMode.Names[index];
        Apply(SettingsField.HintsBar, d => d.HintsBar = name == UI.HintsBarMode.Default ? null : name);
        return true;
    }

    /// <summary>
    /// The menus-max-height picker under the settings list (2026-10-01): one <see cref="MenuMaxHeightLabel"/> row per
    /// <see cref="UI.MenuHeight.Names"/> entry, the height in force under the cursor (a hand-edited word, its default).
    /// The pane re-sizes to the pick at its next draw, this list's included.
    /// </summary>
    private async Task<bool> PickMenuMaxHeightAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        UI.MenuHeight.TryParse(saved.MenuMaxHeight, out var current);
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.MenuMaxHeight)), UI.MenuHeight.Names.Select(MenuMaxHeightLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Array.IndexOf(UI.MenuHeight.Names, UI.MenuHeight.Name(current)), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = UI.MenuHeight.Names[index];
        Apply(SettingsField.MenuMaxHeight, d => d.MenuMaxHeight = name);
        return true;
    }

    /// <summary>The search-method picker under the settings list: one <see cref="SearchMethodLabel"/> row per <see cref="Web.SearchMethod.Names"/> entry, the saved one under the cursor.</summary>
    private async Task<bool> PickSearchMethodAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.WebSearchMethod)), Web.SearchMethod.Names.Select(SearchMethodLabel).ToList(), PickKeys);
        int? picked = await PickAsync(page, Array.IndexOf(Web.SearchMethod.Names, saved.WebSearchMethod), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = Web.SearchMethod.Names[index];
        Apply(SettingsField.WebSearchMethod, d => d.WebSearchMethod = name);
        return true;
    }

    /// <summary>The <c>Interface › Show thumbnails</c> picker under the settings list: one <see cref="TranscriptThumbnailsLabel"/> row per <see cref="ThumbnailSize.Names"/> entry (<c>off</c> first), the saved one under the cursor.</summary>
    private async Task<bool> PickTranscriptThumbnailsAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.TranscriptThumbnails)), ThumbnailSize.Names.Select(TranscriptThumbnailsLabel).ToList(), PickKeys);
        // Any case or padding, as the transcript reads it (a review finding, 2026-12-05: a hand-edited "Large" opened on no row).
        int cursor = Array.FindIndex(ThumbnailSize.Names, n => string.Equals(n, saved.TranscriptThumbnails?.Trim(), StringComparison.OrdinalIgnoreCase));
        int? picked = await PickAsync(page, cursor, cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        string name = ThumbnailSize.Names[index];
        Apply(SettingsField.TranscriptThumbnails, d => d.TranscriptThumbnails = name);
        return true;
    }

    /// <summary>The theme picker under the settings list: one <see cref="ThemeLabel"/> row per <see cref="ThemeName.Names"/> entry, the saved one under the cursor. The pick is put in force at once, so the pane wears it; the screen is drawn again in it, the conversation kept, when the pane closes (<see cref="SettingsChanges.Theme"/>).</summary>
    private async Task<bool> PickThemeRowAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var themes = ScanThemes().Themes;
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.Theme)), ThemeRows(themes), ThemePickKeys) { Side = ThemeSide(themes), JumpNames = ThemeNames(themes) };
        int? picked = await PickAsync(page, ThemeCursor(saved.Theme, themes), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        var palette = themes[index];
        Apply(SettingsField.Theme, d => d.Theme = palette.Name);
        Theme.Use(palette);
        return true;
    }

    /// <summary>
    /// <c>/theme</c> (2026-09-23, the user's ask): saves and puts in force <paramref name="requestedName"/>
    /// when given (one of <see cref="ThemeName.Names"/>, any case; anything else is <see cref="ThemeNameError"/>),
    /// otherwise the themes as a one-level list opened on the one in force. Quiet on a change — the
    /// screen is drawn again in it and says so itself — and returns true only when the theme in force changed;
    /// the one already in force says <see cref="ThemeAlreadyNotice"/>, ESC says nothing (2026-12-20).
    /// Without menus the guard prints. The user's themes (2026-10-01) are read afresh each time, their
    /// files' problems said as warnings; <c>/theme export …</c> is <see cref="ExportTheme"/>, <c>/theme edit …</c> <see cref="EditThemeAsync"/>
    /// (one of <see cref="ThemeText.SubcommandWords"/>, 2026-11-17, #217); <c>/theme delete …</c> is the screen's (<see cref="DeleteThemeAsync"/>). The editor's lines are held: the caller prints them with
    /// <see cref="PrintHeld"/> after any repaint.
    /// </summary>
    public async Task<bool> PickThemeAsync(string requestedName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(requestedName);
        string request = requestedName.Trim();
        switch (ThemeText.Subcommand(request, out string rest))
        {
            case ThemeText.ExportWord:
                ExportTheme(rest);
                return false;
            case ThemeText.EditWord:
                // /theme edit (2026-11-16, plan sharded-hugging-puppy #54): true only when it saved the theme in force, so /theme repaints in it.
                return await EditThemeAsync(rest, cancellationToken).ConfigureAwait(false);
            case ThemeText.DeleteWord:
                // The screen's (2026-11-20): its yes falls back to a typed y, and the bin is its own (DeleteThemeAsync).
                throw new System.Diagnostics.UnreachableException("/theme delete is handled by the screen.");
            case null:
                break;
            default:
                throw new System.Diagnostics.UnreachableException("A /theme sub-command with no handler: " + rest);
        }

        var scan = ScanThemes();
        if (request.Length > 0)
        {
            if (!ThemeName.TryParse(request, scan.Themes, out var named))
            {
                Flow.Error(ThemeNameError(request, scan.Names));
                return false;
            }

            return SaveTheme(named);
        }

        if (!CanShowMenus())
        {
            Flow.Error(MenusNeedTerminalError);
            return false;
        }

        return await ThemeListAsync(scan, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The bare <c>/theme</c> list's buttons (2026-11-20, the user's ask): edit on → (its <see cref="MenuButton.NamedKey"/>), delete on Del (the
    /// page's remove) or <see cref="ThemeDeleteButton"/>; clicked, the same on the cursor's row.
    /// </summary>
    private const int ThemeEditButton = 0;
    private const int ThemeDeleteButton = 1;

    /// <summary>
    /// The bare <c>/theme</c> list (2026-11-20, the user's ask: edit or delete the highlighted theme from it), one loop on either console
    /// (the memory-remember review's #9, #36): without the pane, the plain prompt's Enter and Esc alone. Enter puts the row in force. → or
    /// <c>edit</c> hands the pane to <see cref="EditPaletteAsync"/> on the row, as <c>/theme edit &lt;name&gt;</c> (a built-in asks its copy
    /// first), and the list comes back after (#3, #72), from a fresh scan, the cursor on the theme edited or its copy, the editor's failures on
    /// the status line. Del or <c>delete</c> asks <see cref="DeleteThemeFileAsync"/>'s question on the pane, its lines on the status line, and
    /// the list stays open, rebuilt from a fresh scan, the cursor on the row that took its place (a built-in that came back, else the same
    /// index); a row whose file changed or went since the list was read (#38) is rebuilt instead, nothing asked; a built-in says
    /// <see cref="ThemeText.DeleteBuiltInHere"/>. Deleting the theme in force (#4, #17, #49, #68, #70) waits for the list to close: its
    /// fallback is pending, the cursor on it; Enter on any row drops it, and Esc or a throw puts it in force, quietly (<see cref="SaveTheme"/>).
    /// A deleted file's lines, an editor's save and its failures are held, printed after the pane closes and any repaint; Esc
    /// itself says nothing (2026-12-20). True when the theme in force changed: a fallback, or an editor's save of the
    /// theme in force (which writes the file only, so the screen's repaint puts it on screen); <see cref="TakeRepaintOwed"/> says so on a throw.
    /// The pane closes before a pick's or Esc's line, so it reaches the transcript.
    /// </summary>
    private async Task<bool> ThemeListAsync(ThemeScan scan, CancellationToken cancellationToken)
    {
        int cursor = ThemeCursor(Theme.Current.Name, scan.Themes);
        bool changed = false;
        ThemePalette? chosen = null;
        ThemePalette? pending = null;   // the deleted theme in force's fallback, put in force as the list closes
        MenuPage? page = null;          // built once per scan (#35)
        void Changed()
        {
            changed = true;
            _repaintOwed = true;
        }

        try
        {
            while (true)
            {
                var themes = scan.Themes;
                page ??= new MenuPage(ThemeTitle, ThemeRows(themes), _pane.Enabled ? ThemeKeepKeys : ThemePlainKeepKeys)
                {
                    Side = ThemeSide(themes),
                    JumpNames = ThemeNames(themes),
                    Buttons = [new MenuButton(ThemeText.EditWord, null) { NamedKey = ConsoleKey.RightArrow }, new MenuButton(ThemeText.DeleteWord, null)],
                };
                if (await PickListAsync(page, Math.Clamp(cursor, 0, Math.Max(0, themes.Count - 1)), cancellationToken).ConfigureAwait(false) is not { } pick)
                {
                    break;
                }

                cursor = pick.Row;
                if (pick.Row < 0 || pick.Row >= themes.Count)
                {
                    continue;
                }

                var theme = themes[pick.Row];
                if (pick.Button == ThemeEditButton)
                {
                    // The editor takes the pane over, its copy question asked on it, and hands it back (#3, #72); its save and failures are held.
                    int before = _held.Count;
                    if (await EditPaletteAsync(theme, scan, closeWhenDone: false, cancellationToken).ConfigureAwait(false))
                    {
                        Changed();
                    }

                    scan = ScanThemes(report: false);
                    page = null;
                    string copy = ThemeText.CopyName(theme.Name);
                    int row = theme.IsBuiltIn && ThemeRow(copy, scan.Themes) is int made and >= 0 ? made : ThemeRow(theme.Name, scan.Themes);
                    cursor = row >= 0 ? row : Math.Min(pick.Row, scan.Themes.Count - 1);
                    _pane.ClearStatus();   // the editor's last line (Esc leaves it), never the list's
                    foreach (string failed in _held.ErrorsSince(before))
                    {
                        _pane.Error(failed);
                    }

                    continue;
                }

                if (pick.Remove || pick.Button == ThemeDeleteButton)
                {
                    if (theme.IsBuiltIn)
                    {
                        _pane.Notice(ThemeText.DeleteBuiltInHere);
                        continue;
                    }

                    // The row as the folder has it now (#38): by its file, compared by look (every scan makes new instances).
                    var fresh = ScanThemes(report: false);
                    var now = fresh.Themes.FirstOrDefault(t => string.Equals(t.SourcePath, theme.SourcePath, StringComparison.Ordinal));
                    if (now is null || !now.Equals(theme))
                    {
                        scan = fresh;
                        page = null;
                        cursor = RowAfter(theme, pick.Row, scan);
                        _pane.Notice(ThemeText.ThemesChanged);
                        continue;
                    }

                    var said = new StatusAndHeld(_pane, _held);
                    var (outcome, recycled) = await DeleteThemeFileAsync(theme, (question, ct) => ConfirmAsync(question, ct, close: false), ThemeBin(), said, cancellationToken).ConfigureAwait(false);
                    if (outcome == ThemeDeleteOutcome.Gone)
                    {
                        scan = ScanThemes(report: false);
                        page = null;
                        cursor = RowAfter(theme, pick.Row, scan);
                        _pane.Notice(ThemeText.ThemesChanged);
                        continue;
                    }

                    if (outcome != ThemeDeleteOutcome.Deleted)
                    {
                        continue;   // a no, or a refusal: the list as it was
                    }

                    _pane.Notice(ThemeText.DeleteDone(theme.Name, recycled));
                    _held.Notice(ThemeText.DeleteDone(theme.Name, recycled));
                    bool inForce = DeletedInForce(theme) || (pending is not null && string.Equals(pending.SourcePath, theme.SourcePath, StringComparison.Ordinal));
                    scan = ScanThemes(report: false);   // #21: one scan after a delete, the fallback's and the rebuild's
                    page = null;
                    if (inForce)
                    {
                        // The pane and the screen stay in the deleted theme until the list closes, so the two never disagree (#4, #49).
                        pending = ThemeFallback(theme, scan);
                        _pane.Notice(ThemeText.DeleteFallsBack(pending.Name));
                        cursor = ThemeCursor(pending.Name, scan.Themes);   // #70
                    }
                    else
                    {
                        cursor = RowAfter(theme, pick.Row, scan);
                    }

                    continue;
                }

                chosen = theme;
                break;
            }
        }
        finally
        {
            _pane.Close();
            if (chosen is null && pending is not null)
            {
                // Esc, or a throw (#68): the fallback in force as the list closes, so profile.json never names a deleted theme. Quiet (#27), so no
                // "already" line lands ahead of the held ones; the in-force line held here, true by the time it prints.
                _held.Notice(ThemeText.DeleteInForce(pending.Name));
                if (SaveTheme(pending, quiet: true))
                {
                    Changed();
                }
            }
        }

        if (chosen is not null)
        {
            // Enter drops a pending fallback (#17): the theme in force is still the deleted one, so the fallback picked is a change, no "already".
            return SaveTheme(chosen) | changed;
        }

        return changed;
    }

    /// <summary>The row after a delete or a fresh scan: <paramref name="theme"/>'s name again (a built-in that came back), else the same index clamped.</summary>
    private static int RowAfter(ThemePalette theme, int row, ThemeScan scan) =>
        ThemeRow(theme.Name, scan.Themes) is int back and >= 0 ? back : Math.Max(0, Math.Min(row, scan.Themes.Count - 1));

    /// <summary>
    /// Set when the <c>/theme</c> list's change to the theme in force is owed a repaint (2026-11-20, the memory-remember review's #68, #7: a
    /// fallback put in force, an editor's save of the theme in force). The screen takes it on every path; on a throw it hands the repaint over.
    /// </summary>
    private bool _repaintOwed;

    /// <summary>Whether a <c>/theme</c> change is owed a repaint, the flag cleared (2026-11-20).</summary>
    public bool TakeRepaintOwed()
    {
        bool owed = _repaintOwed;
        _repaintOwed = false;
        return owed;
    }

    /// <summary>The list's lines from a delete or the editor (2026-11-20, #28): a notice on the status line alone, a warning or an error held as well.</summary>
    private sealed class StatusAndHeld(INoticeSink status, INoticeSink held) : INoticeSink
    {
        public void Notice(string text) => status.Notice(text);

        public void Warning(string text)
        {
            status.Warning(text);
            held.Warning(text);
        }

        public void Error(string text)
        {
            status.Error(text);
            held.Error(text);
        }
    }

    /// <summary>
    /// The bin the bare <c>/theme</c> list's delete uses (2026-11-20): the screen's, under <i>File › Delete to Recycle bin</i>, read at each call
    /// (tests set the screen's bin after the build); none by default, so a delete is for good.
    /// </summary>
    public Func<IRecycleBin?> ThemeBin { get; set; } = () => null;

    /// <summary>
    /// <c>/theme export &lt;name&gt; [new-name]</c> (2026-10-01, the user's ask): writes the theme as a full file —
    /// every colour role, the gradient, its style changes (<see cref="ThemeFile.Export"/>) — to
    /// <c>&lt;home&gt;/themes/&lt;new-name&gt;.json</c>, a starting point to edit. The new name defaults to
    /// <c>&lt;name&gt;-custom</c>, so an export never replaces the theme it copies; a built-in's name makes the file its
    /// override (later on 2026-10-01, the user's call: <see cref="ThemeCatalog"/>'s file wins, and the export says so).
    /// Never overwrites a file and never takes a name a user theme already has, an override's included. Nothing is put in force.
    /// A built-in's file is its own text with the new name (2026-11-17, the admin-themes-render review's #98, <see cref="ThemeLibrary.SourceText"/>),
    /// so its role words (a heading's <c>"bg": "secondary"</c>) and comments survive; a user theme's is written whole. <paramref name="sink"/>
    /// (2026-11-16, <c>/theme edit</c>'s copy) takes the lines instead of the transcript, for a caller with the pane open; <paramref name="quiet"/>
    /// leaves out the done line, which that caller words itself (#194); <paramref name="scan"/> is the caller's, so warnings print once (#142).
    /// Returns the name written, null on a refusal (said).
    /// </summary>
    private string? ExportTheme(string args, INoticeSink? sink = null, bool quiet = false, ThemeScan? scan = null)
    {
        var output = sink ?? Flow;
        void Error(string text) => output.Error(text);

        string[] words = args.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length is 0 or > 2)
        {
            Error(ThemeText.ExportUsage);
            return null;
        }

        scan ??= ScanThemes();
        if (!ThemeName.TryParse(words[0], scan.Themes, out var palette))
        {
            Error(ThemeNameError(words[0], scan.Names));
            return null;
        }

        string newName = words.Length == 2 ? words[1].ToLowerInvariant() : ThemeText.CopyName(palette.Name);
        if (!ThemeFile.IsValidNewName(newName))
        {
            Error(ThemeText.ExportBadName(newName));
            return null;
        }

        bool named = ThemeName.TryParse(newName, scan.Themes, out var taken);
        if (named && !taken.IsBuiltIn)
        {
            Error(ThemeText.ExportNameTaken(newName));
            return null;
        }

        string path = Path.Combine(_settings.ThemesDirectory, newName + ".json");
        try
        {
            Directory.CreateDirectory(_settings.ThemesDirectory);
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            stream.Write(ExportBytes(palette, newName));
        }
        catch (IOException) when (File.Exists(path))
        {
            Error(ThemeText.ExportExists(path));
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Error(ThemeText.ExportFailed(ex.Message));
            return null;
        }

        if (!quiet)
        {
            output.Notice(named ? ThemeText.ExportOverrides(newName, path) : ThemeText.ExportDone(newName, path));
        }

        return newName;
    }

    /// <summary>
    /// The exported file's bytes: a built-in's own text with its <c>name</c> set to <paramref name="newName"/> (none set when it has none: the
    /// file's name then names it), else <see cref="ThemeFile.Export"/>'s whole file, as for a user theme or a text the splice refuses.
    /// </summary>
    internal static byte[] ExportBytes(ThemePalette palette, string newName)
    {
        if (palette.IsBuiltIn && ThemeLibrary.SourceText(palette.Name) is { } source)
        {
            byte[] text = Encoding.UTF8.GetBytes(source);
            if (ThemeFileSplice.SetName(text, newName) is { } renamed)
            {
                return renamed;
            }

            if (ThemeFile.Parse(source, out _) is { Name: null })
            {
                return text;
            }
        }

        return Encoding.UTF8.GetBytes(ThemeFile.Export(palette, newName));
    }

    /// <summary>What a theme file's delete came to (<see cref="DeleteThemeFileAsync"/>, 2026-11-20).</summary>
    private enum ThemeDeleteOutcome
    {
        /// <summary>The file went, to the bin or for good.</summary>
        Deleted,

        /// <summary>The user said no (<see cref="ChatScreen.KeptNotice"/> said).</summary>
        Kept,

        /// <summary>The bin or the disk refused (the error said); the file is kept.</summary>
        Failed,

        /// <summary>The file went while the question stood (#38): nothing deleted, nothing said.</summary>
        Gone,
    }

    /// <summary>
    /// <c>/theme delete &lt;name&gt;</c> (2026-11-20, the user's ask): one of the user's themes (a file under the themes folder) deleted after
    /// a yes through <paramref name="confirm"/> (the screen's, which falls back to a typed <c>y</c>), to <paramref name="bin"/> when given
    /// (<i>File › Delete to Recycle bin</i>), else for good (<see cref="DeleteThemeFileAsync"/>). A built-in is refused, an unknown name gets
    /// <see cref="ThemeNameError"/>, no name or two <see cref="ThemeText.DeleteUsage"/>. When the theme in force went, the scan names it
    /// again (<see cref="ThemeFallback"/>), saved and put in force, quietly (#27: a look-alike says no "already" ahead of the held lines).
    /// Returns whether the theme in force changed. Its lines are held (<see cref="PrintHeld"/>), printed after the repaint.
    /// </summary>
    public async Task<bool> DeleteThemeAsync(string rest, Func<string, CancellationToken, Task<bool>> confirm, IRecycleBin? bin, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rest);
        ArgumentNullException.ThrowIfNull(confirm);
        string[] words = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length != 1)
        {
            _held.Error(ThemeText.DeleteUsage);
            return false;
        }

        var scan = ScanThemes();
        if (!ThemeName.TryParse(words[0], scan.Themes, out var palette))
        {
            _held.Error(ThemeNameError(words[0], scan.Names));
            return false;
        }

        if (palette.IsBuiltIn)
        {
            _held.Error(ThemeText.DeleteBuiltIn);
            return false;
        }

        var (outcome, recycled) = await DeleteThemeFileAsync(palette, confirm, bin, _held, cancellationToken).ConfigureAwait(false);
        if (outcome == ThemeDeleteOutcome.Gone)
        {
            _held.Notice(ThemeText.ThemesChanged);
            return false;
        }

        if (outcome != ThemeDeleteOutcome.Deleted)
        {
            return false;
        }

        _held.Notice(ThemeText.DeleteDone(palette.Name, recycled));
        if (!DeletedInForce(palette))
        {
            return false;
        }

        var next = ThemeFallback(palette, ScanThemes(report: false));
        _held.Notice(ThemeText.DeleteInForce(next.Name));
        return SaveTheme(next, quiet: true);
    }

    /// <summary>
    /// The delete itself (2026-11-20, split from <see cref="DeleteThemeAsync"/> for the list's Del, the memory-remember review's #8, #22, #59):
    /// <paramref name="palette"/>, a user theme, its bin judged before the question (the purges' rule, 2026-10-20: a drive with no bin deletes
    /// for good, a bin that can never take from the folder refuses, nothing asked), the question through <paramref name="confirm"/>, then the
    /// move or the delete. A no says <see cref="ChatScreen.KeptNotice"/> to <paramref name="said"/> and a refusal its error; the bin's refusal
    /// keeps the file (never deleted directly behind it). A file that went while the question stood is <see cref="ThemeDeleteOutcome.Gone"/>
    /// (#38: <c>File.Delete</c> of a missing file doesn't throw). A delete says nothing: the callers word it.
    /// </summary>
    private async Task<(ThemeDeleteOutcome Outcome, bool Recycled)> DeleteThemeFileAsync(ThemePalette palette, Func<string, CancellationToken, Task<bool>> confirm, IRecycleBin? bin, INoticeSink said, CancellationToken cancellationToken)
    {
        string path = palette.SourcePath!;
        bool toBin = bin is not null;
        if (bin?.Probe(Path.GetDirectoryName(path)!) is { } probe)
        {
            if (probe.Outcome == RecycleOutcome.Failed)
            {
                said.Error(ThemeText.DeleteFailed(probe.Message));
                return (ThemeDeleteOutcome.Failed, false);
            }

            toBin = false;
        }

        string shown = Path.Combine("themes", Path.GetRelativePath(_settings.ThemesDirectory, path));
        bool revealsBuiltIn = ThemeLibrary.TryGet(palette.Name, out _);
        if (!await confirm(ThemeText.DeleteQuestion(palette.Name, shown, toBin, revealsBuiltIn), cancellationToken).ConfigureAwait(false))
        {
            said.Notice(ChatScreen.KeptNotice);
            return (ThemeDeleteOutcome.Kept, false);
        }

        if (!File.Exists(path))
        {
            return (ThemeDeleteOutcome.Gone, false);
        }

        bool recycled = false;
        try
        {
            switch (toBin ? bin!.Move(path) : null)
            {
                case { Outcome: RecycleOutcome.Recycled }:
                    recycled = true;
                    break;
                case { Outcome: RecycleOutcome.Failed } refused:
                    said.Error(ThemeText.DeleteFailed(refused.Message));
                    return (ThemeDeleteOutcome.Failed, false);
                default:
                    // Not to the bin, or the bin found none on that drive after all: for good, and the line says so.
                    File.Delete(path);
                    break;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            said.Error(ThemeText.DeleteFailed(ex.Message));
            return (ThemeDeleteOutcome.Failed, false);
        }

        return (ThemeDeleteOutcome.Deleted, recycled);
    }

    /// <summary>Whether <paramref name="deleted"/> was the theme in force: its file the one in force, or its name the saved one (2026-11-20, both deletes' test).</summary>
    private bool DeletedInForce(ThemePalette deleted) =>
        string.Equals(Theme.Current.SourcePath, deleted.SourcePath, StringComparison.Ordinal)
        || string.Equals(_settings.Current.Theme, deleted.Name, StringComparison.OrdinalIgnoreCase);

    /// <summary>The theme in force after <paramref name="deleted"/> went: its name again in <paramref name="after"/> (the built-in its file replaced), else the default as the scan has it.</summary>
    private static ThemePalette ThemeFallback(ThemePalette deleted, ThemeScan after) =>
        ThemeName.TryParse(deleted.Name, after.Themes, out var same) ? same
        : ThemeName.TryParse(ThemeLibrary.Default.Name, after.Themes, out var fallback) ? fallback : ThemeLibrary.Default;

    /// <summary>
    /// The themes as of now, the built-ins and the user's, each file's problem said as a warning; <paramref name="report"/> false (2026-11-17,
    /// #142) for a look-up after a write, whose warnings the command's first scan already said.
    /// </summary>
    private ThemeScan ScanThemes(bool report = true)
    {
        var scan = ThemeCatalog.Scan(_settings.ThemesDirectory);
        if (report)
        {
            ThemeCatalog.Report(scan);
        }

        return scan;
    }

    /// <summary>
    /// Saves <paramref name="palette"/>'s name (when the saved one differs) and puts it in force; true when the theme in force changed (by
    /// look), else <see cref="ThemeAlreadyNotice"/> unless <paramref name="quiet"/> (2026-11-20, a delete's fallback: #27).
    /// </summary>
    private bool SaveTheme(ThemePalette palette, bool quiet = false)
    {
        bool changed = !Theme.Current.Equals(palette);   // by look: a user theme is a new instance at every scan
        if (!string.Equals(_settings.Current.Theme, palette.Name, StringComparison.Ordinal))
        {
            _settings.Update(d => d.Theme = palette.Name);
        }

        Theme.Use(palette);
        if (!changed && !quiet)
        {
            Sink.Notice(ThemeAlreadyNotice(palette.Name));
        }

        return changed;
    }

    /// <summary>
    /// Both theme pickers' column beside the list (2026-10-02, the user's ask): the highlighted theme's
    /// <see cref="ThemePreview"/>, in its own styles while the pane stays in the one in force, so the screen is drawn again only
    /// on the pick, as before. On the terminal's own background while <c>Themed background</c> is off (2026-10-03), read per draw.
    /// </summary>
    private Func<int, int, int, IReadOnlyList<Spectre.Console.Rendering.IRenderable>> ThemeSide(IReadOnlyList<ThemePalette> themes) =>
        (row, width, rows) => ThemePreview.Lines(themes[row], width, rows, SidekickApp.BannerTitle.Trim(), SidekickApp.Version, EffectiveNow().ThemedBackground, EffectiveNow().DiffCollapseCount);

    /// <summary>One <see cref="ThemeLabel(string, IReadOnlyList{ThemePalette})"/> row per theme of <paramref name="themes"/>, in its order.</summary>
    private static List<string> ThemeRows(IReadOnlyList<ThemePalette> themes) => themes.Select(t => ThemeLabel(t.Name, themes)).ToList();

    /// <summary>The names a typed letter jumps by (<see cref="MenuPage.JumpNames"/>), row for row with <see cref="ThemeRows"/>.</summary>
    private static List<string> ThemeNames(IReadOnlyList<ThemePalette> themes) => themes.Select(t => t.Name).ToList();

    /// <summary>The row of <paramref name="name"/> among <paramref name="themes"/>; an unknown one reads as the default's (<see cref="ThemeName.Default"/>, no longer the first row since the list is A to Z, 2026-10-03), else the first.</summary>
    private static int ThemeCursor(string name, IReadOnlyList<ThemePalette> themes)
    {
        int row = ThemeRow(name.Trim(), themes);
        return row >= 0 ? row : Math.Max(0, ThemeRow(ThemeName.Default, themes));
    }

    /// <summary>The row of <paramref name="name"/> among <paramref name="themes"/> (any case), −1 when it is none (2026-11-20, #32: <see cref="ThemeCursor"/>'s own until then).</summary>
    private static int ThemeRow(string name, IReadOnlyList<ThemePalette> themes)
    {
        for (int i = 0; i < themes.Count; i++)
        {
            if (string.Equals(themes[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    private bool SaveReasoning(string level)
    {
        Apply(SettingsField.LlmReasoning, d => d.LlmReasoning = level);
        return true;
    }

    /// <summary>The settings row's push-to-talk picker: <see cref="PushToTalkKeys"/> as a second level of the pane, opened on the saved key. Never falls back to typing.</summary>
    private async Task<bool> PickPushToTalkAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.SttPushToTalkKey)), PushToTalkRows(), _openOnly ? KeepKeys : PickKeys);   // alone (a bare /stt pttkey, 2026-12-19) Esc closes it
        int? picked = await PickAsync(page, PushToTalkCursor(saved.SttPushToTalkKey), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        Apply(SettingsField.SttPushToTalkKey, d => d.SttPushToTalkKey = PushToTalkKeys[index].ToString());
        return true;
    }

    /// <summary>One <see cref="PushToTalkLabel"/> row per key, in <see cref="PushToTalkKeys"/> order.</summary>
    private static List<string> PushToTalkRows() => PushToTalkKeys.Select(PushToTalkLabel).ToList();

    /// <summary>The row of the saved key name in <see cref="PushToTalkKeys"/>, or -1 (the first row) when it is not one.</summary>
    private static int PushToTalkCursor(string? saved) =>
        Enum.TryParse<ConsoleKey>((saved ?? "").Trim(), ignoreCase: true, out var key) ? Array.IndexOf(PushToTalkKeys, key) : -1;

    /// <summary>The settings row's whisper-model picker: <see cref="ModelStore.WhisperModelNames"/> as a second level of the pane, opened on the saved name. Never falls back to typing.</summary>
    private async Task<bool> PickWhisperModelAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.SttWhisperModel)), WhisperModelRows(), PickKeys);
        int? picked = await PickAsync(page, WhisperModelCursor(saved.SttWhisperModel), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        Apply(SettingsField.SttWhisperModel, d => d.SttWhisperModel = ModelStore.WhisperModelNames[index]);
        return true;
    }

    /// <summary>One <see cref="WhisperModelLabel"/> row per name, in <see cref="ModelStore.WhisperModelNames"/> order, sized from the download table.</summary>
    private List<string> WhisperModelRows() =>
        ModelStore.WhisperModelNames.Select(name => WhisperModelLabel(name, ModelStore.ResolveWhisper(name, _settings.StorageDirectory)?.ApproxBytes ?? 0)).ToList();

    /// <summary>The row of the saved name in <see cref="ModelStore.WhisperModelNames"/> (any case), or -1 (the first row) for a path or anything else.</summary>
    private static int WhisperModelCursor(string? saved) =>
        Array.FindIndex(ModelStore.WhisperModelNames, name => string.Equals(name, (saved ?? "").Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>The settings row's vosk-model picker: <see cref="ModelStore.VoskModelNames"/> as a second level of the pane, opened on the saved name. Never falls back to typing.</summary>
    private async Task<bool> PickVoskModelAsync(AppSettingsData saved, CancellationToken cancellationToken)
    {
        var page = new MenuPage(Crumb(QualifiedName(SettingsField.SttVoskModel)), VoskModelRows(), PickKeys);
        int? picked = await PickAsync(page, VoskModelCursor(saved.SttVoskModel), cancellationToken).ConfigureAwait(false);
        if (picked is not { } index)
        {
            return LeftAsIs();
        }

        Apply(SettingsField.SttVoskModel, d => d.SttVoskModel = ModelStore.VoskModelNames[index]);
        return true;
    }

    /// <summary>One <see cref="VoskModelLabel"/> row per name, in <see cref="ModelStore.VoskModelNames"/> order, sized from the download table.</summary>
    private List<string> VoskModelRows() =>
        ModelStore.VoskModelNames.Select(name => VoskModelLabel(name, ModelStore.ResolveVosk(name, _settings.StorageDirectory)?.ApproxBytes ?? 0)).ToList();

    /// <summary>The row of the saved name in <see cref="ModelStore.VoskModelNames"/> (any case), or -1 (the first row) for anything else.</summary>
    private static int VoskModelCursor(string? saved) =>
        Array.FindIndex(ModelStore.VoskModelNames, name => string.Equals(name, (saved ?? "").Trim(), StringComparison.OrdinalIgnoreCase));

    private bool SaveModel(string id)
    {
        Apply(SettingsField.LlmModel, d => d.LlmModel = id);
        return true;
    }

    /// <summary>
    /// Esc, or a No to a question, out of a picker (2026-12-20, the user's pick): nothing said, as nothing was asked for. <see cref="Unchanged"/> stays for the
    /// value already in force picked or typed again, where no word at all would read as a command that did nothing.
    /// </summary>
    private static bool LeftAsIs() => false;

    private bool Unchanged()
    {
        Sink.Notice(UnchangedNotice);
        return false;
    }

    /// <summary>
    /// A checklist's opening prune (2026-10-04, the user's call, <see cref="OfferedNames"/>): with <paramref name="stale"/> not empty,
    /// saves <paramref name="saved"/> without them through <paramref name="write"/> and says which went
    /// (<see cref="StaleDroppedNotice"/>). True when it saved, so the checklist's ESC says no "unchanged" over it.
    /// </summary>
    private bool PruneStale(SettingsField field, IReadOnlyList<string>? saved, IReadOnlyList<string> stale, StringComparer comparer, Action<AppSettingsData, List<string>> write)
    {
        if (stale.Count == 0)
        {
            return false;
        }

        var kept = OfferedNames.Without(saved, stale, comparer);
        Apply(field, d => write(d, kept));
        Sink.Notice(StaleDroppedNotice(field, stale));
        return true;
    }

    /// <summary>
    /// The <c>Working directory (cwd)</c> row (2026-09-22, the user's ask): the <c>/cwd browse</c>
    /// folder picker in place of the typed path it asked for until then — the same tree, the same
    /// one save. Nothing chosen leaves the setting as it was, the pane saying so where the picker
    /// stood; <c>/cwd &lt;path&gt;</c> still types one. Only reached with a picker and a pane: the
    /// prompt host falls back to <see cref="EditTextAsync"/>.
    /// </summary>
    private async Task<bool> PickWorkingDirectoryAsync(CancellationToken cancellationToken)
    {
        string? picked = await _browseFolder!(cancellationToken).ConfigureAwait(false);
        return picked is not null ? TrySaveWorkingDirectory(picked) : LeftAsIs();
    }

    /// <summary>
    /// A typed path trimmed, with one pair of quote marks around the whole of it dropped (2026-10-15, the user's ask: Explorer's
    /// <i>Copy as path</i> puts double quotes around a path, and <c>/cwd "C:\…\foo"</c> was refused until they were trimmed by hand).
    /// Double or single, matching at both ends; a quote inside the path is kept. Pure.
    /// </summary>
    public static string UnquotePath(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        string trimmed = text.Trim();
        return trimmed.Length >= 2 && (trimmed[0] == '"' || trimmed[0] == '\'') && trimmed[^1] == trimmed[0]
            ? trimmed[1..^1].Trim()
            : trimmed;
    }

    /// <summary>A working directory the row and <c>/cwd</c> accept: a full (rooted) path, or nothing at all.</summary>
    public static bool IsWorkingDirectoryCandidate(string? text) =>
        text is not null && (text.Trim().Length == 0 || Path.IsPathRooted(text.Trim()));

    /// <summary>
    /// The ONE way the working directory is saved, shared by the settings row and <c>/cwd</c>:
    /// empty clears back to the profile's folder; otherwise a full path, created now so a bad one
    /// fails here rather than in a tool, and saved in its full spelling. False = nothing saved.
    /// </summary>
    public bool TrySaveWorkingDirectory(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        string trimmed = UnquotePath(text);
        string current = FieldValue(SettingsField.WorkingDirectory, _settings.Current, _settings.ProfileDirectory);
        if (!IsWorkingDirectoryCandidate(trimmed))
        {
            Sink.Error($"{FieldName(SettingsField.WorkingDirectory)} {WorkingDirectoryError}; keeping {current}.");
            return false;
        }

        string value = "";
        if (trimmed.Length > 0)
        {
            try
            {
                value = Path.TrimEndingDirectorySeparator(Path.GetFullPath(trimmed));
                Directory.CreateDirectory(value);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
            {
                Sink.Error(WorkingDirectoryCreateError(trimmed, ex.Message, current));
                return false;
            }
        }

        Apply(SettingsField.WorkingDirectory, d => d.WorkingDirectory = value);
        return true;
    }

    /// <summary>
    /// The one way the Obsidian vault is saved (2026-09-22): empty clears it; otherwise a full path to a folder
    /// that already holds <c>.obsidian</c> — never created here, since a folder Obsidian has not opened is no
    /// vault — saved in its full spelling. False = nothing saved.
    /// </summary>
    public bool TrySaveObsidianVault(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        string trimmed = text.Trim().Trim('"');
        string current = FieldValue(SettingsField.ObsidianVault, _settings.Current, _settings.ProfileDirectory);
        string value = "";
        if (trimmed.Length > 0)
        {
            try
            {
                value = Path.IsPathRooted(trimmed) ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(trimmed)) : "";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
            {
                value = "";
            }

            if (!Obsidian.ObsidianVault.IsVault(value))
            {
                Sink.Error($"{FieldName(SettingsField.ObsidianVault)} {ObsidianVaultError}; keeping {current}.");
                return false;
            }
        }

        Apply(SettingsField.ObsidianVault, d => d.ObsidianVault = value);
        return true;
    }

    public static string WorkingDirectoryCreateError(string path, string detail, string keeping) =>
        $"Could not create {path} ({detail}); keeping {keeping}.";

    /// <summary>One save, one notice, and the override reminder when the value will not be the one in force.</summary>
    private void Apply(SettingsField field, Action<AppSettingsData> mutate)
    {
        _settings.Update(mutate);
        Sink.Notice(SavedNotice(field, AsShown(field, _settings.Current), _settings.ProfileDirectory, field == SettingsField.WebBrowserPath ? _locateBrowser("") : null));
        WarnIfOverridden(field);
    }

    /// <summary>
    /// What overrides <paramref name="field"/> this launch while the saved value wouldn't be in force (<see cref="OverrideHolds"/>), else null
    /// (2026-11-29, the review of 48472034's #52): /usage refuses a Space flip there, since the row would show a change the launch doesn't make.
    /// </summary>
    internal string? OverriddenNow(SettingsField field) =>
        _overriddenBy(field) is { } by && OverrideHolds(field, _settings.Current) ? by : null;

    /// <summary>The override reminder, when the saved value of <paramref name="field"/> will not be the one in force (a save's; the allowed list's policy buttons called it too from 2026-11-21 until 2026-12-01).</summary>
    private void WarnIfOverridden(SettingsField field)
    {
        if (_overriddenBy(field) is { } overriddenBy && OverrideHolds(field, _settings.Current))
        {
            Sink.Warning(OverrideNotice(overriddenBy));
        }
    }

    /// <summary>
    /// Whether an override of <paramref name="field"/> keeps <paramref name="saved"/>'s value out of force (2026-10-22, a review): always, but for
    /// <c>Embedded servers enabled</c> switched on, which an embedded URL override only ever forces on — on is what is in force, and the reminder
    /// that it "still overrides this launch" was wrong.
    /// </summary>
    public static bool OverrideHolds(SettingsField field, AppSettingsData saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        return !(field == SettingsField.EmbeddedLlmServer && saved.EmbeddedLlmServer);
    }

    /// <summary>Whether a menu can be shown at all: the screen asks before offering a startup pick.</summary>
    public bool CanShowMenus() =>
        _console.Profile.Capabilities.Interactive && _console.Profile.Capabilities.Ansi;

    // A seconds value as it is typed (EditableValue): a row shows SecondsValue.
    private static string Seconds(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>A speed multiplier as shown everywhere: <c>1.0</c>, <c>1.25</c>. Invariant.</summary>
    public static string Speed(double value) => value.ToString("0.0#", CultureInfo.InvariantCulture);

    /// <summary>A millisecond value as the menu shows it: <c>0 ms</c>, <c>150 ms</c>. Invariant.</summary>
    public static string Milliseconds(int milliseconds) => milliseconds.ToString("N0", CultureInfo.InvariantCulture) + " ms";

    /// <summary>A voice mix as the menu shows it, primary share first: <c>70 % / 30 %</c>. Invariant.</summary>
    public static string Mix(int primaryPercent) =>
        primaryPercent.ToString(CultureInfo.InvariantCulture) + " % / " + (100 - primaryPercent).ToString(CultureInfo.InvariantCulture) + " %";

    /// <summary>A percent as the menu shows it: <c>65 %</c>. Invariant.</summary>
    public static string Percent(int value) => value.ToString(CultureInfo.InvariantCulture) + " %";

    /// <summary>A token count as the menu shows it: <c>32,768 tokens</c>. Invariant.</summary>
    public static string Tokens(int value) => value.ToString("N0", CultureInfo.InvariantCulture) + " tokens";

    /// <summary><c>2 turns</c>, <c>1 turn</c>, <c>0 turns</c>.</summary>
    public static string Turns(int value) => value.ToString("N0", CultureInfo.InvariantCulture) + (value == 1 ? " turn" : " turns");

    /// <summary><c>5 tool calls</c>, <c>1 tool call</c>: the reflection threshold as the row shows it.</summary>
    public static string ToolCalls(int value) => value.ToString("N0", CultureInfo.InvariantCulture) + (value == 1 ? " tool call" : " tool calls");

    /// <summary><c>4 requests</c>, <c>1 request</c>: the reflection's request cap as the row shows it (2026-09-17).</summary>
    public static string Requests(int value) => value.ToString("N0", CultureInfo.InvariantCulture) + (value == 1 ? " request" : " requests");

    /// <summary><c>100 round trips</c>, <c>1 round trip</c>: the tool-iteration cap as the row shows it.</summary>
    public static string RoundTrips(int value) => value.ToString("N0", CultureInfo.InvariantCulture) + (value == 1 ? " round trip" : " round trips");

    /// <summary><c>5 passes</c>, <c>1 pass</c>, <see cref="NoCapLabel"/> for 0: <see cref="AppSettingsData.PlanGapPasses"/> as the row shows it (2026-10-13).</summary>
    /// <summary><c>Plan size limit</c>'s value (2026-12-08): <c>20,000 characters</c>.</summary>
    public static string PlanSizeValue(int value) => Plans.RalphText.Count(value) + " characters";

    public static string GapPasses(int value) => value <= 0 ? NoCapLabel : value.ToString("N0", CultureInfo.InvariantCulture) + (value == 1 ? " pass" : " passes");

    /// <summary>The Ralph loop's automatic cap (2026-10-18): three a remaining step.</summary>
    public const string RalphAutoPassesLabel = "auto (3 a step)";

    /// <summary>A token budget of none (2026-10-18).</summary>
    public const string NoBudgetLabel = "no budget";

    /// <summary>
    /// <c>Plans › Checkpoint</c>'s value: off, <c>every step</c>, <c>every 3 steps</c> (2026-10-20, a review: written inline beside the named
    /// labels). Pinned.
    /// </summary>
    public static string RalphCheckpointValue(int steps) =>
        steps <= 0 ? OnOff(false) : steps == 1 ? "every step" : "every " + steps.ToString("N0", CultureInfo.InvariantCulture) + " steps";

    /// <summary>A seconds row's value: <c>3,600 seconds</c>, <c>1 second</c>, <c>2.5 seconds</c> (2026-12-20, the user's pick: the unit in the value, out of the row's name; <c>300 s</c> on one row until then). Pinned.</summary>
    public static string SecondsValue(double seconds) => seconds.ToString("#,0.##", CultureInfo.InvariantCulture) + (seconds == 1 ? " second" : " seconds");

    /// <summary>A token budget's value: <c>2M tokens</c> (2026-10-20, a review). Pinned.</summary>
    public static string TokensValue(long tokens) => UsageText.CompactNumber(tokens) + " tokens";

    /// <summary><c>40 tool calls</c>, <c>1 tool call</c>, <c>no budget</c> for 0: <see cref="AppSettingsData.CodeAuditPassToolCalls"/> as the row shows it (2026-10-18). Pinned.</summary>
    public static string ToolCallBudget(int value) => value <= 0 ? "no budget" : value.ToString("N0", CultureInfo.InvariantCulture) + (value == 1 ? " tool call" : " tool calls");

    /// <summary>
    /// <see cref="AppSettingsData.CodeAuditFocus"/> as the row shows it (2026-10-18, <see cref="WriteStatementsValue"/>'s shape): <c>all</c> with the five
    /// ticked (a null focus too), the names with three or fewer, else <c>4 of 5</c>. Pinned.
    /// </summary>
    public static string CodeAuditFocusValue(IReadOnlyList<string>? saved)
    {
        var focus = Audits.AuditFocus.Normalize(saved);
        return focus.Count == Audits.AuditFocus.Dimensions.Count ? Audits.AuditFocus.AllWord
            : focus.Count <= 3 ? string.Join(", ", focus)
            : focus.Count.ToString(CultureInfo.InvariantCulture) + " of " + Audits.AuditFocus.Dimensions.Count.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The focus checklist's error when its last ticked dimension would go (2026-10-18). Pinned.</summary>
    public const string CodeAuditFocusLastError = "Plans › Focus: tick at least one";

    /// <summary>The focus checklist's buttons: all and default, no none (2026-10-18: an empty focus can never be saved).</summary>
    public static readonly IReadOnlyList<MenuButton> CodeAuditFocusButtons = [new(SelectAllButton, SelectAllKey), new(DefaultsButton, DefaultsKey)];

    /// <summary>The focus checklist's hint: <see cref="DefaultToggleKeys"/> without none. Pinned.</summary>
    public const string CodeAuditFocusKeys = "Enter / Space = on/off · Alt + a all · d default · " + MenuFilter.TypeAndBackKeys;

    /// <summary>
    /// <see cref="AppSettingsData.CodeAuditFocus"/>'s checklist (2026-10-18, <see cref="EditWriteStatementsAsync"/>'s shape): Enter or Space flips a
    /// dimension, A all, D the default (all five), each flip saved as it happens; a flip that would leave none is refused with
    /// <see cref="CodeAuditFocusLastError"/> and not applied. No None button. True when anything changed.
    /// </summary>
    private async Task<bool> EditCodeAuditFocusAsync(CancellationToken cancellationToken)
    {
        var dimensions = Audits.AuditFocus.Dimensions;
        bool changed = false;
        int cursor = 0;
        var filter = new ChecklistFilter();   // typed to narrow the rows (2026-12-23), kept across the passes
        while (true)
        {
            var on = Audits.AuditFocus.Normalize(_settings.Current.CodeAuditFocus).ToHashSet(StringComparer.Ordinal);
            var page = new MenuPage(Crumb(QualifiedName(SettingsField.CodeAuditFocus)), dimensions.Select(d => Markup.Escape((on.Contains(d) ? "[x] " : "[ ] ") + d)).ToList(), CodeAuditFocusKeys) { SpaceToggles = true };
            var picked = await PickFilteredChecklistAsync(page, [.. dimensions], Math.Min(cursor, dimensions.Count - 1), filter, cancellationToken, CodeAuditFocusButtons).ConfigureAwait(false);
            if (picked is not { } pick)
            {
                return changed;
            }

            if (pick.Row < 0 && pick.Button < 0)
            {
                continue;   // the no-match row
            }

            cursor = pick.Row >= 0 ? pick.Row : cursor;
            // Default (index 1) all five, the whole list; all (index 0) the rows the filter shows (2026-12-23); a row's press flips it.
            var shown = pick.Shown.Select(i => dimensions[i]).ToHashSet(StringComparer.Ordinal);
            var next = pick.Button == 1 ? dimensions.ToList()
                : pick.Button == 0 ? dimensions.Where(d => on.Contains(d) || shown.Contains(d)).ToList()
                : dimensions.Where(d => on.Contains(d) != (d == dimensions[cursor])).ToList();
            if (next.Count == 0)
            {
                Sink.Error(CodeAuditFocusLastError);
                continue;
            }

            if (next.Count == on.Count && next.All(on.Contains))
            {
                continue;
            }

            Apply(SettingsField.CodeAuditFocus, d => d.CodeAuditFocus = next);
            changed = true;
        }
    }

    /// <summary><c>500 entries</c>, <c>1 entry</c>: the <c>/tree</c> cap as the row shows it.</summary>
    public static string Entries(int value) => value.ToString("N0", CultureInfo.InvariantCulture) + (value == 1 ? " entry" : " entries");

    /// <summary><c>25 lines</c>, <c>1 line</c>, <c>off</c> at 0: the paste preview count as the row shows it. Pinned.</summary>
    public static string Lines(int value) => value == 0 ? "off" : value.ToString("N0", CultureInfo.InvariantCulture) + (value == 1 ? " line" : " lines");

    /// <summary><c>10 lines</c>, <c>header only</c> at 0: <c>Options › Edit diff max lines</c> as the row shows it (2026-10-03).</summary>
    public static string DiffLines(int value) => value == 0 ? "header only" : Lines(value);

    /// <summary><c>30 days</c>, <c>1 day</c>, <c>forever</c> at 0: the session retention as the row shows it. Pinned.</summary>
    public static string Days(int value) => value == 0 ? "forever" : value.ToString("N0", CultureInfo.InvariantCulture) + (value == 1 ? " day" : " days");

    /// <summary><c>30 minutes</c>, <c>1 minute</c>, <c>off</c> at 0: the reflection cooldown as the row shows it. Pinned.</summary>
    public static string Minutes(int value) => value == 0 ? "off" : value.ToString("N0", CultureInfo.InvariantCulture) + (value == 1 ? " minute" : " minutes");

    /// <summary><c>5 seconds</c>, <c>1 second</c>, <c>off</c> at 0: the botchat non-TTS delay as the row shows it (2026-09-26). Pinned.</summary>
    public static string SecondsLabel(int value) => value == 0 ? "off" : value.ToString("N0", CultureInfo.InvariantCulture) + (value == 1 ? " second" : " seconds");

    /// <summary>A hit count as the menu shows it: <c>8 results</c>, <c>1 result</c>. Pinned.</summary>
    public static string Results(int value) => value.ToString("N0", CultureInfo.InvariantCulture) + (value == 1 ? " result" : " results");

    /// <summary>
    /// How a row shows a list that holds nothing (2026-12-20, the UI polish): parentheses say the field is empty, as <c>(not set)</c> and <c>(auto)</c> do; a
    /// state or a picked word (<c>off</c>, <c>auto</c>, <c>fit</c>) stays bare. Pinned.
    /// </summary>
    public const string EmptyListLabel = "(none)";

    /// <summary>The <c>Shell › Allowed commands</c> row's value: <c>3 prefixes</c>, <c>1 prefix</c>, <see cref="EmptyListLabel"/> at 0 (2026-09-21). Pinned.</summary>
    public static string Prefixes(int value) => value == 0 ? EmptyListLabel : value.ToString("N0", CultureInfo.InvariantCulture) + (value == 1 ? " prefix" : " prefixes");

    /// <summary>The <c>Shell › Police forbidden</c> row's value: <c>3 strings</c>, <c>1 string</c>, <see cref="EmptyListLabel"/> at 0 (2026-10-03). Pinned.</summary>
    public static string Strings(int value) => value == 0 ? EmptyListLabel : value.ToString("N0", CultureInfo.InvariantCulture) + (value == 1 ? " string" : " strings");

    /// <summary><see cref="EmptyListLabel"/>, <c>1 folder</c>, <c>3 folders</c>: the read-folders row's value (2026-11-30). Pinned.</summary>
    public static string Folders(int value) => value == 0 ? EmptyListLabel : value.ToString("N0", CultureInfo.InvariantCulture) + (value == 1 ? " folder" : " folders");

    /// <summary>The <c>Shell › Output max chars</c> row's value: <c>30,000 chars</c> (2026-09-21). Pinned.</summary>
    public static string Chars(int value) => value.ToString("N0", CultureInfo.InvariantCulture) + " chars";

    /// <summary>The <c>Web › Download max (MB)</c> row's value: <c>50 MB</c>, <c>102,400 MB</c> (2026-10-01). Pinned.</summary>
    public static string Megabytes(int value) => value.ToString("N0", CultureInfo.InvariantCulture) + " MB";

    /// <summary><c>20,000 events</c>: the event log's two caps (2026-12-20, bare numbers until then). Pinned.</summary>
    public static string Events(int value) => value.ToString("N0", CultureInfo.InvariantCulture) + (value == 1 ? " event" : " events");

    /// <summary><c>20 commits</c> (the GitLib log cap, 2026-09-20).</summary>
    public static string Commits(int value) => value.ToString("N0", CultureInfo.InvariantCulture) + (value == 1 ? " commit" : " commits");

    /// <summary>The <c>Ask › Max questions</c> row's value: <c>10 questions</c>, <c>1 question</c>. Pinned.</summary>
    public static string Questions(int value) => value.ToString("N0", CultureInfo.InvariantCulture) + (value == 1 ? " question" : " questions");

    /// <summary>The <c>File view image max (per call)</c> row's value: <c>10 pictures</c>, <c>1 picture</c>. Pinned.</summary>
    public static string Pictures(int value) => value.ToString("N0", CultureInfo.InvariantCulture) + (value == 1 ? " picture" : " pictures");

    /// <summary>The <c>Ask › Max choices per question</c> row's value: <c>10 choices</c>, <c>1 choice</c>. Pinned.</summary>
    public static string Choices(int value) => value.ToString("N0", CultureInfo.InvariantCulture) + (value == 1 ? " choice" : " choices");

    private static string OnOff(bool on) => on ? "on" : "off";
}

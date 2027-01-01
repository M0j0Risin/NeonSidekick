using System.Globalization;
using System.Text;
using Microsoft.Extensions.AI;
using NeonSidekick.Audio;
using NeonSidekick.CustomCommands;
using NeonSidekick.Diagnostics;
using NeonSidekick.Files;
using NeonSidekick.Llm;
using NeonSidekick.Memory;
using NeonSidekick.Settings;
using NeonSidekick.Skills;
using NeonSidekick.Speech;
using NeonSidekick.UI;
using NeonSidekick.Web;
using Spectre.Console;

namespace NeonSidekick.App;

/// <summary>
/// The application shell. Everything it draws goes through the injected <see cref="IAnsiConsole"/>
/// so a <c>TestConsole</c> can drive every screen; nothing here touches the static
/// <c>AnsiConsole</c>. The headless REPL reads and writes the injected <see cref="TextReader"/> /
/// <see cref="TextWriter"/> for the same reason.
///
/// <para>Milestone 0: banner, smoke gate. Milestone 1: the headless REPL talks to a
/// real server through <see cref="Assistant"/>. Milestone 2: the interactive screen is
/// <see cref="ChatScreen"/>. Milestone 3: speech output. Milestone 4: push-to-talk voice input.
/// Milestone 5: the wake word, behind the same constructor.</para>
/// </summary>
public sealed partial class SidekickApp
{
    public const string Name = "NeonSidekick";

    /// <summary>
    /// The second line of headless output. The one-line command list it was until 2026-10-16 is gone (the user's ask: "It's gotten pretty
    /// jumbled at the top. Let's just get rid of all the instructional text since that's available in help"): the commands live in
    /// HEADLESS.md and <c>/help &lt;words&gt;</c>. Pinned.
    /// </summary>
    public const string HeadlessModeLine = "Headless mode";

    /// <summary>Printed once when no server is set and none answers. Pinned by tests; shared with the chat screen.</summary>
    public static string HeadlessNoServerLine => LlmSession.HeadlessNoServerLine;

    /// <summary>The reply to every message when there is no assistant. Pinned by tests.</summary>
    public static readonly string HeadlessNoAssistantReply =
        $"[error] No LLM server. Set {EnvironmentOverrides.LlmUrlVariable} and restart.";

    /// <summary>The last reply in <paramref name="messages"/> (headless <c>/print reply</c>, 2026-09-28): the newest assistant message with text, or null.</summary>
    public static string? LastReplyText(IEnumerable<ChatMessage>? messages) =>
        messages?.LastOrDefault(m => m.Role == ChatRole.Assistant && !string.IsNullOrWhiteSpace(m.Text))?.Text;

    private const string Category = "App";
    private const string HeadlessReplyPrefix = "Neon: ";

    /// <summary>
    /// The exit code of a headless run in which a shell command was refused (2026-09-26, the user's call): not
    /// approved under <c>ask</c> with nothing to ask, or stopped by the path police. The run still reads every line;
    /// the code comes at the end, after a <see cref="Shell.ShellText.RefusedSummary"/> notice, so a script can tell
    /// "a command did not run" from success (0) and from a bad argument or unknown profile (2).
    /// </summary>
    public const int HeadlessRefusedExitCode = 3;

    /// <summary>
    /// The exit code of a headless run whose <c>--allow mcp:&lt;name&gt;</c> names no server, or several (2026-11-20, the mcp-ask review's
    /// #124, #75): a bad argument's, said before anything connects.
    /// </summary>
    public const int HeadlessBadAllowExitCode = 2;

    /// <summary>
    /// The exit code of a headless run in which a message or a command failed (2026-11-21, feature idea #41): a turn that failed after its
    /// retries, a message with no server to send it to, a command's <c>[error]</c> line, a Ralph loop that ended short of done (its limit and
    /// stalls too, never a stop the user made) or crashed, a gap review or code audit whose pass failed (never a canceled pass, its limit or a
    /// stall), a call to a server that needs a sign-in, a session that wasn't saved (2026-11-22, the review's one rule), a reply with no answer
    /// (the model only thought, 2026-11-30, <see cref="TurnText.ThinkingOnlyNotice"/>). It beats
    /// <see cref="HeadlessRefusedExitCode"/>; a run of commands alone with no server still exits 0.
    /// </summary>
    public const int HeadlessFailedExitCode = 4;

    /// <summary>
    /// What the interactive screen left to print after it closed (2026-11-30, the user's ask): <c>To carry on:</c> and the command that
    /// carries the saved conversation on (<see cref="ChatScreen.ExitLines"/>); empty after a headless or check run. <c>Program</c> prints them.
    /// </summary>
    public IReadOnlyList<string> ExitLines { get; private set; } = [];

    private readonly IAnsiConsole _console;
    private readonly AppSettings _settings;
    private readonly EnvironmentOverrides _environment;
    private readonly TextReader _headlessInput;

    /// <summary>Whether stdin is a pipe or a file (2026-11-21, feature idea #42): a one-shot prompt reads it whole as context.</summary>
    private readonly bool _headlessInputRedirected;
    private readonly Func<IReadOnlyList<SmokeCheck>> _smokeChecks;
    private readonly LlmEndpointProbe _probe;
    private readonly ContextLengthProbe _contextProbe;
    private readonly ServerSamplingProbe _samplingProbe;
    private readonly Func<LlmEndpoint, LlmTimeouts, ChatClientFor, IChatClient> _chatClientFactory;
    private readonly Func<PcmFormat, IAudioPlayback> _playbackFactory;
    private readonly Func<SynthesizerRequest, ISpeechSynthesizer> _synthesizerFactory;
    private readonly Func<PcmFormat, IAudioCapture> _captureFactory;
    private readonly Func<string, ISpeechRecognizer> _recognizerFactory;
    private readonly Func<string, VadOptions, IVoiceActivityDetector> _vadFactory;
    private readonly HttpClient _modelHttpClient;
    private readonly Func<Func<string?>, EmbeddedLlm.IEmbeddedLlm>? _embeddedLlm;
    private readonly Func<Claude.IClaudeServerHost> _claudeServerFactory;

    // The Claude Code server's process for this run (2026-09-30): made at the run's start, disposed at its end; the chat
    // clients built over the Claude CLI endpoint all drive this one.
    private Claude.IClaudeServerHost? _claudeServer;
    private readonly WebAccess _web;
    private readonly McpTransportFactory _mcpTransport;
    private readonly Func<Uri, Comfy.ComfyClient>? _comfyClient;
    private readonly Func<Uri, string, HomeAssistant.HaClient>? _haClient;
    private readonly Func<Uri, CancellationToken, Task<HomeAssistant.IHaWire>>? _haWire;
    private readonly Func<string, Docker.DockerClient>? _dockerClient;
    private readonly Camera.ICameraSystem? _camera;

    /// <summary>The screen for <c>screen_capture</c>, <c>screen_list</c> and <c>/screen</c> (2026-10-04); null off Windows.</summary>
    private readonly Screen.IScreenSystem? _screenSystem;
    private readonly EventLog.IEventLogSystem? _eventLogSystem;
    private readonly EventLog.IUnifiedLog? _unifiedLog;   // a Mac's unified log (2026-10-18, the Mac event-log plan); null elsewhere
    private readonly Network.IPinger? _pinger;
    private readonly Services.IServiceSystem? _serviceSystem;
    private readonly Tasks.ITaskSystem? _taskSystem;
    private readonly ActiveDirectory.IDirectorySystem? _directorySystem;
    private readonly Monitors.IMonitorSystem? _monitorSystem;
    private readonly Midi.IMidiSystem? _midiSystem;
    private readonly Func<string?> _joinedDomain;
    private readonly bool _headlessNarrow;
    private readonly string? _installFolder;
    private readonly Func<Updates.IUpdater>? _updater;
    private readonly Plans.IRalphVerifier? _ralphVerifier;

    /// <summary>Shell › Isolation's Windows side (2026-11-30, the shell sandboxing plan): Program's over the real calls on Windows, a fake in tests, none elsewhere.</summary>
    private readonly Shell.ShellContainer? _shellContainer;

    /// <summary>
    /// Headless's one-off shell lines (the admin drop, the isolation grants notice), queued by their handlers and printed as <c>[notice]</c> with the
    /// command that raised them (2026-12-01, gap review 9: drained only at the loop's top, a <c>--prompt</c> run printed the grants notice after
    /// the answer): at the loop's top, after a tool result and after a Ralph check (<see cref="TakeHeadlessShellNotices"/>). One run per app.
    /// </summary>
    private readonly System.Collections.Concurrent.ConcurrentQueue<string> _headlessShellNotices = new();

    /// <summary>Takes every queued headless shell line, bare: each reader adds its own <c>[notice] </c>.</summary>
    private List<string> TakeHeadlessShellNotices()
    {
        var lines = new List<string>();
        while (_headlessShellNotices.TryDequeue(out string? line))
        {
            lines.Add(line);
        }

        return lines;
    }
    private readonly Files.IRecycleBin? _recycleBin;
    private readonly Files.ICheckpointStore? _checkpoints;
    private readonly Viewer.IVideoPlayer? _videoPlayer;

    /// <summary>The Browser window for bot checks and <c>/browser</c> (2026-10-13): <see cref="Viewer.BrowserWindow.Window"/> on Windows, null elsewhere and in headless.</summary>
    private readonly Viewer.IBrowserWindow? _browserWindow;

    /// <summary>Where every browser session's downloads go (2026-12-31): the one the Browser window was given, or the screen makes its own. Headless saves none.</summary>
    private readonly Web.BrowserDownloads? _browserDownloads;

    /// <summary>The Web UI's server over the screen's session (2026-10-14): <see cref="WebUi.WebUiHost"/> in the app; null in tests and headless, no Web UI.</summary>
    private readonly Func<WebUi.IWebUiBackend, WebUi.IWebUiHost>? _webUiHost;
    private readonly Func<int, CancellationToken, Task<WebUi.TailscaleServeResult?>>? _tailscaleServe;
    private readonly Func<WebUi.TailscaleServeResult?, CancellationToken, Task<WebUi.TailscaleSetup>>? _tailscaleSetup;

    /// <summary>The <c>/keycheck</c> probe (2026-10-04): <see cref="Hotkeys.WindowsHotkeyProbe"/> on Windows, null elsewhere.</summary>
    private readonly Hotkeys.IHotkeyProbe? _hotkeyProbe;

    /// <summary>The <c>/shortcut</c> writer (2026-10-07): <see cref="Shortcuts.WindowsShortcutWriter"/> on Windows, <see cref="Shortcuts.MacShortcutWriter"/> on a Mac (2026-10-08), null elsewhere.</summary>
    private readonly Shortcuts.IShortcutWriter? _shortcutWriter;
    private readonly Func<string, Action, Viewer.ILiveView>? _liveView;
    private readonly Action<string>? _showShot;

    /// <summary><c>/log</c>'s window (2026-10-02, <c>Viewer.LogWindow.Show</c> over the run's buffer), or null where there is none.</summary>
    private readonly Action? _openLogWindow;
    private readonly Action? _openLogWindowBehind;
    private readonly Action<string>? _openViewerBehind;

    /// <summary><c>/process &lt;id&gt;</c>'s window (2026-10-05, <c>Viewer.ProcessWindow.Show</c>), or null where there is none.</summary>
    private readonly Action<Shell.ProcessSession, Viewer.ProcessWindowActs>? _openProcessWindow;

    /// <summary><c>/docker logs &lt;container&gt;</c>'s window (2026-10-23, <c>Viewer.DockerLogWindow.Show</c>) and its close, or null where there is none.</summary>
    private readonly Action<Docker.DockerLogSource>? _openDockerLogWindow;
    private readonly Func<bool>? _closeDockerLogWindow;

    /// <summary>The log window and the picture viewer closed, true when one was open (later on 2026-10-02, Ctrl+G — Ctrl+Alt+G until 2026-10-12 — and Ctrl+Alt+U close what they opened), or null where there is none.</summary>
    private readonly Func<bool>? _closeLogWindow;
    private readonly Func<bool>? _closeViewer;
    private readonly Func<Docker.IDockerServers>? _dockerServers;

    // The run's session while one is live (2026-10-02): what ConsoleClosing stops the container through, from the console's control thread.
    private volatile LlmSession? _liveSession;
    private readonly Printing.IPrintSpooler _printSpooler;
    private readonly Func<Perf.IPerfSource>? _perfSource;
    private readonly UI.IFrameHold? _frames;
    private readonly Claude.IClaudeCli? _claude;

    /// <summary>The Claude Code plan's limits for the run (2026-12-11): one store every Claude Code client and the session share.</summary>
    private readonly Claude.ClaudePlanLimits _planLimits = new();
    private readonly Action<string>? _openViewer;
    private readonly Action<string>? _viewPicture;
    private readonly Action<string>? _followViewer;
    private readonly Action<string, string?>? _openThumbs;
    private readonly Action<string>? _followThumbs;
    private readonly Action<string>? _showInViewer;
    private readonly Action<string>? _moveViewer;
    private readonly Func<bool>? _closeThumbs;

    /// <summary>The app's own windows closed, how many were open (2026-12-20, <c>/window reset</c>); null in tests and where there are none.</summary>
    private readonly Func<int>? _closeWindows;

    /// <summary>Waits for the camera's live window to be gone (2026-12-20, <c>/window reset</c>); null in tests and where there is none.</summary>
    private readonly Func<TimeSpan, bool>? _waitLiveClosed;

    // The interactive screen while it runs (2026-09-28): the viewer's keys reach its strip through ViewerBrowsed.
    private volatile ChatScreen? _screen;
    private readonly string _externalSkills;
    private readonly Func<int> _inputDeviceCount;
    private readonly Func<string?> _microphoneRefusal;
    private readonly Func<string, string, IWakeWordDetector> _wakeDetectorFactory;
    private readonly TimeProvider _time;
    private readonly ScreenGeometry? _geometry;
    private readonly IAnsiConsoleInput? _input;
    private readonly Func<string?>? _clipboard;
    private readonly Func<string, bool>? _copyToClipboard;
    private readonly Func<byte[]?>? _clipboardImage;
    private readonly Action<string>? _setTitle;

    /// <summary>The flags of the current run; <see cref="SidekickOptions.None"/> until <see cref="RunAsync"/>.</summary>
    private SidekickOptions _options = SidekickOptions.None;

    /// <param name="console">The console every screen renders to.</param>
    /// <param name="settings">The saved settings store.</param>
    /// <param name="environment">Per-launch overrides; applied over <paramref name="settings"/> for display and use.</param>
    /// <param name="headlessInput">stdin for <c>--headless</c>; defaults to <see cref="Console.In"/>.</param>
    /// <param name="headlessOutput">stdout for <c>--headless</c>; defaults to <see cref="Console.Out"/>.</param>
    /// <param name="smokeChecks">The <c>--smoke</c> checks; defaults to <see cref="SmokeChecks.Run"/> over the binary's directory.</param>
    /// <param name="probe">Endpoint discovery; defaults to a real <see cref="HttpClient"/>. Tests pass one over a stub handler.</param>
    /// <param name="contextProbe">The context-window probe run after each connect; defaults to a real <see cref="HttpClient"/>. Tests pass one over the same stub.</param>
    /// <param name="chatClientFactory">Builds the chat client for a resolved endpoint; defaults to <see cref="OpenAICompatibleChatClient"/>. Tests return a fake.</param>
    /// <param name="playbackFactory">Builds the speaker output for a format; defaults to <see cref="AudioSupport.DefaultPlayback"/> (WinMM on Windows, AudioQueue on macOS). Tests return a fake.</param>
    /// <param name="synthesizerFactory">Builds the synthesizer for a <see cref="SynthesizerRequest"/>; defaults to <see cref="KokoroHttpSynthesizer"/> over a URL and <see cref="KokoroInProcessSynthesizer"/> over a model path. Tests return a fake.</param>
    /// <param name="captureFactory">Builds the microphone for a format; defaults to <see cref="AudioSupport.DefaultCapture"/> (WinMM on Windows, AudioQueue on macOS). Tests return a fake.</param>
    /// <param name="recognizerFactory">Builds the recognizer for a model path; defaults to <see cref="WhisperNetTranscriber"/>.</param>
    /// <param name="vadFactory">Builds the voice activity detector for a model path; defaults to <see cref="SileroVad"/>.</param>
    /// <param name="modelHttpClient">Downloads model files; defaults to a client with no timeout (a 500 MB model over a slow link must not be cut at 100 s).</param>
    /// <param name="inputDeviceCount">How many microphones there are; defaults to <see cref="AudioSupport.DefaultInputDeviceCount"/>, and with that default the voice session also reads <see cref="AudioSupport.MicrophoneRefusal"/> (macOS's permission). A count passed in (tests) comes with no refusal.</param>
    /// <param name="wakeDetectorFactory">Builds the wake-word recogniser for a model directory and phrase; defaults to <see cref="VoskWakeWordDetector"/>.</param>
    /// <param name="time">The clock the tools and the timers read; defaults to <see cref="TimeProvider.System"/>. Tests pass a manual one.</param>
    /// <param name="geometry">Where the console's cursor is, for the chat screen's bottom pane; <c>Program.cs</c> passes <see cref="ScreenGeometry.ForConsole"/>, tests a scripted one or (the default) none, which draws the input line where the transcript ends.</param>
    /// <param name="clipboard">The text the input row's own paste (a right click, Ctrl+V, Alt+V) puts on the line; <c>Program.cs</c> passes <see cref="WindowsClipboard.TryReadText"/>.</param>
    /// <param name="copyToClipboard">What <c>/copy</c> writes with; <c>Program.cs</c> passes <see cref="WindowsClipboard.TrySetText"/>, tests a recorder; null = every copy fails.</param>
    /// <param name="clipboardImage">The picture the same paste takes ahead of the text, as an image file's bytes; <c>Program.cs</c> passes <see cref="WindowsClipboard.TryReadImage"/>; null = never.</param>
    /// <param name="setTitle">What the interactive screen sets the terminal window's title with (the loaded profile's name, <see cref="ChatScreen.WindowTitle"/>); <c>Program.cs</c> passes <see cref="ConsoleTitle.TrySet"/>, tests a recorder; null = never. Headless and the checks never set one.</param>
    /// <param name="mcpTransport">What an MCP server's config becomes on the wire (<see cref="McpSession.DefaultTransport"/> in the app; tests a pipe into an in-process server); null = the app's.</param>
    /// <param name="frames">Where the screen's frames are held and let go as one write (2026-09-29, the rows' flicker at a turn's end): <c>Program.cs</c> passes the <see cref="UI.FrameWriter"/> it made stdout; null (tests) holds nothing.</param>
    /// <param name="embeddedLlm">Makes the embedded model's service for one run (2026-09-29): <c>Program.cs</c> passes <see cref="EmbeddedLlm.EmbeddedLlmService.Create"/> on Windows x64, tests a fake; null offers no embedded model. Its argument reads the Hugging Face access token in force, for a gated model's download (2026-12-31).</param>
    /// <param name="claudeServer">Makes the Claude Code server's process host for one run (2026-09-30), and one more for each linked profile's client, an advisor's or a bot's (2026-10-13, <see cref="ClaudeHostFor"/>): null makes the app's own (<see cref="Claude.ClaudeServerHost"/>, which starts nothing until a turn asks), tests a fake.</param>
    /// <param name="headlessError">Headless's stderr (2026-11-21, feature idea #43): <c>Program.cs</c> passes a UTF-8 writer over it, tests a <see cref="StringWriter"/>; under <c>--quiet</c> and <c>--prompt</c> everything but the replies goes there. Null = <see cref="Console.Error"/>.</param>
    /// <param name="headlessInputRedirected">Whether stdin is a pipe or a file (2026-11-21, feature idea #42): a one-shot prompt then reads it whole as context.</param>
    public SidekickApp(
        IAnsiConsole console,
        AppSettings settings,
        EnvironmentOverrides environment,
        TextReader? headlessInput = null,
        TextWriter? headlessOutput = null,
        Func<IReadOnlyList<SmokeCheck>>? smokeChecks = null,
        LlmEndpointProbe? probe = null,
        ContextLengthProbe? contextProbe = null,
        Func<LlmEndpoint, LlmTimeouts, IChatClient>? chatClientFactory = null,
        Func<PcmFormat, IAudioPlayback>? playbackFactory = null,
        Func<SynthesizerRequest, ISpeechSynthesizer>? synthesizerFactory = null,
        Func<PcmFormat, IAudioCapture>? captureFactory = null,
        Func<string, ISpeechRecognizer>? recognizerFactory = null,
        Func<string, VadOptions, IVoiceActivityDetector>? vadFactory = null,
        HttpClient? modelHttpClient = null,
        Func<int>? inputDeviceCount = null,
        Func<string, string, IWakeWordDetector>? wakeDetectorFactory = null,
        TimeProvider? time = null,
        ScreenGeometry? geometry = null,
        IAnsiConsoleInput? input = null,
        Func<string?>? clipboard = null,
        Func<string, bool>? copyToClipboard = null,
        Func<byte[]?>? clipboardImage = null,
        WebAccess? web = null,
        Action<string>? setTitle = null,
        string? externalSkills = null,
        Func<Mcp.McpServerConfig, string, ModelContextProtocol.Client.IClientTransport>? mcpTransport = null,
        Func<Uri, Comfy.ComfyClient>? comfyClient = null,
        Claude.IClaudeCli? claude = null,
        Action<string>? openViewer = null,
        Action<string>? viewPicture = null,
        ServerSamplingProbe? samplingProbe = null,
        Func<Uri, string, HomeAssistant.HaClient>? haClient = null,
        Func<Uri, CancellationToken, Task<HomeAssistant.IHaWire>>? haWire = null,
        Action<string>? followViewer = null,
        Printing.IPrintSpooler? printSpooler = null,
        Func<Func<string?>, EmbeddedLlm.IEmbeddedLlm>? embeddedLlm = null,
        Func<Perf.IPerfSource>? perfSource = null,
        UI.IFrameHold? frames = null,
        Func<Claude.IClaudeServerHost>? claudeServer = null,
        Func<string, Docker.DockerClient>? dockerClient = null,
        Func<Docker.IDockerServers>? dockerServers = null,
        Camera.ICameraSystem? camera = null,
        Func<string, Action, Viewer.ILiveView>? liveView = null,
        Action<string>? showShot = null,
        Action? openLogWindow = null,
        Action? openLogWindowBehind = null,
        Action<string>? openViewerBehind = null,
        Func<bool>? closeLogWindow = null,
        Func<bool>? closeViewer = null,
        Screen.IScreenSystem? screenSystem = null, Hotkeys.IHotkeyProbe? hotkeyProbe = null,
        Shortcuts.IShortcutWriter? shortcutWriter = null,
        Action<string, string?>? openThumbs = null,
        Action<string>? followThumbs = null,
        Action<string>? showInViewer = null,
        Action<string>? moveViewer = null,
        Func<bool>? closeThumbs = null,
        Func<int>? closeWindows = null,
        Func<TimeSpan, bool>? waitLiveClosed = null,
        Action<Shell.ProcessSession, Viewer.ProcessWindowActs>? openProcessWindow = null,
        Action<Docker.DockerLogSource>? openDockerLogWindow = null,
        Func<bool>? closeDockerLogWindow = null,
        Viewer.IVideoPlayer? videoPlayer = null,
        Viewer.IBrowserWindow? browserWindow = null,
        Web.BrowserDownloads? browserDownloads = null,
        Func<WebUi.IWebUiBackend, WebUi.IWebUiHost>? webUiHost = null,
        EventLog.IEventLogSystem? eventLogSystem = null,
        EventLog.IUnifiedLog? unifiedLog = null,
        Files.IRecycleBin? recycleBin = null,
        Network.IPinger? pinger = null,
        Services.IServiceSystem? serviceSystem = null,
        Tasks.ITaskSystem? taskSystem = null,
        ActiveDirectory.IDirectorySystem? directorySystem = null,
        Func<string?>? joinedDomain = null,
        bool headlessNarrow = false,
        Plans.IRalphVerifier? ralphVerifier = null,
        Monitors.IMonitorSystem? monitorSystem = null,
        Files.ICheckpointStore? checkpoints = null,
        Func<int, CancellationToken, Task<WebUi.TailscaleServeResult?>>? tailscaleServe = null,
        Func<WebUi.TailscaleServeResult?, CancellationToken, Task<WebUi.TailscaleSetup>>? tailscaleSetup = null,
        string? installFolder = null,
        Func<Updates.IUpdater>? updater = null,
        Midi.IMidiSystem? midiSystem = null,
        TextWriter? headlessError = null,
        bool headlessInputRedirected = false,
        Shell.ShellContainer? shellContainer = null)
    {
        // Shell isolation's container (2026-11-30, the shell sandboxing plan): the screen's and headless's, prepared before each isolated start.
        _shellContainer = shellContainer;
        // MIDI control (2026-11-12, the MIDI plan): WinMM on Windows, CoreMIDI on a Mac, a fake in tests, none by default.
        _midiSystem = midiSystem;
        // The screen's updater (2026-11-04, self-update): the real one in the app, a fake in tests, null by default, so no test can reach GitHub. Only the interactive screen ever makes one: headless and check modes never check, stage or swap.
        _updater = updater;
        // A package's install folder, decided once by Program at start and kept (2026-11-04, self-update): the write guard's and the shell police's. Null for a dev copy and in tests.
        _installFolder = installFolder;
        // The file checkpoints' store (2026-10-28, the checkpoints plan): CheckpointStore in the app, a fake in tests, none by default.
        _checkpoints = checkpoints;
        // The monitors (2026-10-23, the monitors plan): WindowsMonitorSystem in the app on Windows, a fake in tests, none elsewhere.
        _monitorSystem = monitorSystem;
        // The Ralph loop's checks (2026-10-18): /cmd's launch for real, a fake in tests; the screen and headless alike.
        _ralphVerifier = ralphVerifier;
        // Headless notices on Terminal.app's main screen, not piped (2026-10-17): a space after a one-cell selector sequence (the ❤️ line).
        _headlessNarrow = headlessNarrow;
        // The admin families (2026-10-15, the admin-tools plan): the pinger by system, the Windows systems in the app on Windows, fakes in tests, none elsewhere.
        _pinger = pinger;
        _serviceSystem = serviceSystem;
        _taskSystem = taskSystem;
        _directorySystem = directorySystem;
        _joinedDomain = joinedDomain ?? (() => ActiveDirectory.DomainJoin.Current);
        // The system's Recycle bin (later on 2026-10-15): the model's delete, headless too, while File › Delete to Recycle bin is on.
        _recycleBin = recycleBin;
        // The event logs (2026-10-15): WindowsEventLogSystem in the app on Windows, a fake in tests, none elsewhere.
        _eventLogSystem = eventLogSystem;
        _unifiedLog = unifiedLog;
        _openProcessWindow = openProcessWindow;
        _openDockerLogWindow = openDockerLogWindow;
        _closeDockerLogWindow = closeDockerLogWindow;
        _browserWindow = browserWindow;
        _browserDownloads = browserDownloads;
        _webUiHost = webUiHost;
        // Tailscale Serve's rules for the Web UI's port (2026-10-31): the detector in the app on Windows, a fake in tests, none elsewhere.
        _tailscaleServe = tailscaleServe;
        _tailscaleSetup = tailscaleSetup;
        // The video window (2026-10-05): VideoWindow.Player in the app on Windows, a fake in tests, none elsewhere.
        _videoPlayer = videoPlayer;
        // The thumbnail browser (2026-10-04): ThumbsWindow and PictureWindow.ShowQuietly and MoveOpen (2026-12-20) in the app, null in tests and
        // elsewhere; ThumbsWindow.Close for a MIDI button's second press.
        _openThumbs = openThumbs;
        _followThumbs = followThumbs;
        _showInViewer = showInViewer;
        _moveViewer = moveViewer;
        _closeThumbs = closeThumbs;
        _closeWindows = closeWindows;
        _waitLiveClosed = waitLiveClosed;
        // The screen (2026-10-04): GDI in the app on Windows, a fake in tests, none elsewhere.
        _screenSystem = screenSystem;
        _hotkeyProbe = hotkeyProbe;
        _shortcutWriter = shortcutWriter;
        // The camera (2026-10-02): Media Foundation in the app on Windows, AVFoundation on macOS 14 and later (2026-10-07), a fake
        // in tests, none elsewhere; its previews in the picture viewer (live, and a shot opened without the keyboard; on a Mac through
        // the AppKit host), none in tests.
        _camera = camera;
        _liveView = liveView;
        _showShot = showShot;
        _openLogWindow = openLogWindow;
        _openLogWindowBehind = openLogWindowBehind;
        _openViewerBehind = openViewerBehind;
        _closeLogWindow = closeLogWindow;
        _closeViewer = closeViewer;
        // The Claude Code server (2026-09-30): a host over the real CLI, with this executable as its MCP relay, unless a test gives its own.
        _claudeServerFactory = claudeServer ?? (() => new Claude.ClaudeServerHost(Claude.ClaudeServerHost.OwnRelayCommand));
        _frames = frames;
        // The performance bar's readings (2026-09-29): kernel32, NVML or PDH/DXGI in the app on Windows; none in tests.
        _perfSource = perfSource;
        // The embedded model (2026-09-29): llama-server under the app's own job in the app, a fake in tests, none by default.
        _embeddedLlm = embeddedLlm;
        // The printers (2026-09-28): winspool and GDI in the app on Windows; none in tests, so nothing reaches a real printer.
        _printSpooler = printSpooler ?? Printing.NullPrintSpooler.Instance;
        // The picture viewer (2026-09-27): PictureWindow.Open in the app on Windows, null in tests and elsewhere.
        _openViewer = openViewer;
        // A double-clicked picture in that viewer (later on 2026-09-27): PictureWindow.OpenAt in the app on Windows, null in tests and elsewhere.
        _viewPicture = viewPicture;
        // The strip's arrows or a click on a tile moving an open viewer (2026-09-28): PictureWindow.Follow in the app on Windows, null in tests and elsewhere.
        _followViewer = followViewer;
        // The ComfyUI client (2026-09-24): over its own transport in the app, a stub handler in tests.
        _comfyClient = comfyClient;
        // The Home Assistant client (2026-09-28): over its own transport in the app, a stub handler in tests.
        _haClient = haClient;
        // The home bar's socket (2026-10-12): ClientWebSocket in the app, a scripted server in tests.
        _haWire = haWire;
        // The Docker engine's client (2026-10-02): over the engine's named pipe in the app, a stub handler in tests.
        _dockerClient = dockerClient;
        // The chosen Docker containers' switcher (2026-10-02): over the engine's pipe in the app, a fake in the session tests.
        _dockerServers = dockerServers;
        // Claude Code headless for /claude (2026-09-27): the real CLI when null, a fake in tests.
        _claude = claude;
        _console = console ?? throw new ArgumentNullException(nameof(console));
        // The MCP servers' transport (2026-09-20): the SDK's stdio child or streamable HTTP in the app, a pipe to an in-process server in tests.
        // The sign-in's options reach the wire in the app's own transport (2026-11-21); a test's pipe takes none.
        _mcpTransport = mcpTransport is null ? (config, name, oauth) => McpSession.DefaultTransport(config, name, oauth) : (config, name, _) => mcpTransport(config, name);
        // The cross-client skills folder, resolved once: %USERPROFILE%\.agents\skills in the app, a temp folder in tests.
        _externalSkills = externalSkills ?? SkillRoots.DefaultExternalDirectory();
        _geometry = geometry;
        _input = input;
        _clipboard = clipboard;
        _copyToClipboard = copyToClipboard;
        _clipboardImage = clipboardImage;
        _setTitle = setTitle;
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
        _headlessInput = headlessInput ?? Console.In;
        InitHeadlessWriters(headlessOutput, headlessError);
        _headlessInputRedirected = headlessInputRedirected;
        _smokeChecks = smokeChecks ?? (() => SmokeChecks.Run(AppContext.BaseDirectory, ModelsDirectory));
        // The hosted providers' lists over a transport that follows no redirect (2026-12-11): Gemini's key rides a header a redirect would carry along.
        _probe = probe ?? new LlmEndpointProbe(new HttpClient(), hostedHttp: new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false }));
        // An older profile's pending key, saved on the server that accepted it (2026-12-10, review #28, #68): headless and the screen alike.
        _probe.PendingKeyAccepted = (url, stored) =>
        {
            _settings.Update(d => LlmServersUpgrade.Accept(d, url, stored));
            DiagnosticLog.Info("Llm", LlmServerText.PendingKeyAttached(SelfHostedServers.Find(_settings.Current.LlmServers, url)?.Name ?? url.Authority));
        };
        _contextProbe = contextProbe ?? new ContextLengthProbe(new HttpClient());
        _chatClientFactory = chatClientFactory is null ? DefaultChatClient : (endpoint, timeouts, _) => chatClientFactory(endpoint, timeouts);
        _playbackFactory = playbackFactory ?? AudioSupport.DefaultPlayback;
        _synthesizerFactory = synthesizerFactory ?? (request => request.Engine == TtsEngine.InProcess ? new KokoroInProcessSynthesizer(request.ModelPath!) : new KokoroHttpSynthesizer(request.Url!));
        _captureFactory = captureFactory ?? AudioSupport.DefaultCapture;
        _recognizerFactory = recognizerFactory ?? (path => new WhisperNetTranscriber(path));
        _vadFactory = vadFactory ?? ((path, options) => new SileroVad(path, options));
        _modelHttpClient = modelHttpClient ?? new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        _inputDeviceCount = inputDeviceCount ?? AudioSupport.DefaultInputDeviceCount;
        _microphoneRefusal = inputDeviceCount is null ? AudioSupport.MicrophoneRefusal : () => null;
        _wakeDetectorFactory = wakeDetectorFactory ?? ((directory, phrase) => new VoskWakeWordDetector(directory, phrase));
        _time = time ?? TimeProvider.System;
        // The web tools' client and browser, one for the app: the screen and headless share the page cache.
        _web = web ?? WebAccess.Create(() => Web.NetworkMode.Resolve(EffectiveSettings), _time);
        // The /sampling pane's server defaults (2026-09-28): a real HttpClient in the app, like the context probe; tests pass one over a stub.
        _samplingProbe = samplingProbe ?? new ServerSamplingProbe(new HttpClient());
    }

    /// <summary>The models directory: <see cref="AppSettings.ModelsDirectory"/>, the folder <c>/about</c> names.</summary>
    public string ModelsDirectory => _settings.ModelsDirectory;

    /// <summary>
    /// Where the Claude Code server runs (2026-09-30): <c>&lt;home&gt;/claude-cli</c>, one folder for every profile. It has no
    /// file tools, so nothing reads the folder; the CLI keeps its per-folder state (its sessions) under its name.
    /// </summary>
    public string ClaudeCliDirectory => Path.Combine(_settings.StorageDirectory, "claude-cli");

    /// <summary>Whether the Claude CLI is offered for <paramref name="effective"/>: the switch on and the CLI found (<see cref="Claude.ClaudeCliEndpoint.Offered"/>).</summary>
    public bool ClaudeCliOffered(AppSettingsData effective) => Claude.ClaudeCliEndpoint.Offered(effective, _environment.System);

    /// <summary>The Claude Code CLI <paramref name="configured"/> leads to (2026-12-05, the settings band's Found line): the lookup <c>/claude</c> runs, over the same environment.</summary>
    public string? LocateClaude(string? configured) => Claude.ClaudeExecutable.Locate(configured, _environment.System, File.Exists);

    /// <summary>Long-term memory lives in the loaded profile's directory (under the home, so <c>NEONSIDEKICK_HOME</c> moves it too). Headless builds one; the screen binds its own.</summary>
    private MemoryStore BuildMemoryStore() => new(_settings.ProfileDirectory);

    private Favorites.PictureFavorites? _headlessFavorites;

    /// <summary>Headless's picture favorites (2026-11-29, gap review #10 U1): its own store, made again if the profile's folder moved.</summary>
    internal Favorites.PictureFavorites HeadlessFavorites()
    {
        var favorites = _headlessFavorites;
        if (favorites is null || !string.Equals(favorites.ProfileDirectory, Path.TrimEndingDirectorySeparator(Path.GetFullPath(_settings.ProfileDirectory)), StringComparison.OrdinalIgnoreCase))
        {
            favorites = new Favorites.PictureFavorites(_settings.ProfileDirectory, _time);
            _headlessFavorites = favorites;
        }

        return favorites;
    }

    private PersonaFile BuildPersonaFile() => new(_settings.ProfileDirectory, _settings.ProfileName);

    private OperataFile BuildOperataFile() => new(_settings.ProfileDirectory);

    /// <summary>Read like the other two so the profile is bound the same way; headless never speaks, so the text never reaches the prompt.</summary>
    private VocaliaFile BuildVocaliaFile() => new(_settings.ProfileDirectory);

    /// <summary>
    /// The skills as headless takes them per turn (<see cref="ChatScreen.SkillsForTurn"/>): the catalog and the tools over the live
    /// roots, the project file over the sandbox. With <paramref name="records"/> (2026-09-30) the tools record what they write and
    /// load, and the records are reconciled with the folders here, at the run's start, as the screen does at a profile load.
    /// </summary>
    private ChatScreen.SkillsForTurn BuildSkills(WorkingDirectory files, SkillRecords? records = null)
    {
        Func<SkillRoots> roots = () => SkillRoots.For(_settings, _externalSkills);
        var catalog = new SkillCatalog(roots);
        // The repos' skills (2026-11-23, feature idea #16): saved trust only, never asked here.
        _headlessProjectSource = new ProjectSkillSource(() => files.Root, ProjectSkillSource.UserHomeOf(_externalSkills), _settings.StorageDirectory,
            new ProjectSkillTrust(() => Profiles.ConfigsDirectory(_settings.ProfileDirectory), _time));
        if (records is not null)
        {
            catalog.Scan(new SkillScan(EffectiveSettings.ExternalSkills, HeadlessProjectSource()));
            records.Reconcile(catalog.All.Concat(catalog.Shadowed));   // a disabled skill is still known (2026-10-09)
        }

        return new ChatScreen.SkillsForTurn(catalog, ChatScreen.SkillTools(catalog, roots, () => EffectiveSettings.AgentSkills && EffectiveSettings.ExternalSkills, new Llm.Tools.SkillFileAccess(_time), records, () => HeadlessLearns), new ProjectFile(() => files.Root), EffectiveSettings.AgentSkills, EffectiveSettings.AgentSkills && EffectiveSettings.ExternalSkills, EffectiveSettings.ProjectFile, HeadlessProjectSource());
    }

    /// <summary>A headless run's project skills source (2026-11-23): set by <see cref="BuildSkills"/>; null outside a run.</summary>
    private ProjectSkillSource? _headlessProjectSource;

    /// <summary>The project skills' source while <c>Agent skills</c> and <c>Project skills</c> are on; null otherwise (read per turn, as the screen does).</summary>
    private ProjectSkillSource? HeadlessProjectSource() =>
        EffectiveSettings.AgentSkills && EffectiveSettings.ProjectSkills ? _headlessProjectSource : null;

    /// <summary>The headless run's skill records (2026-09-30), which the turn's skills read; null outside a run. (<c>/skills add</c>'s host told it of an install until 2026-12-06.)</summary>
    private SkillRecords? _headlessSkillRecords;

    /// <summary>
    /// A headless run's <c>--allow</c> (2026-11-19, feature idea #45): built from the options right after the startup line, before the MCP
    /// session takes its approver and the tools take their hooks, so every hook shares the one instance. Empty until then, never null.
    /// </summary>
    private HeadlessAllowances _headlessAllowances = new();

    /// <summary>The file tools' sandbox over the live effective setting (flag &gt; saved) and the loaded profile's directory.</summary>
    public WorkingDirectory BuildWorkingDirectory() =>
        new(() => WorkingDirectory.Resolve(EffectiveSettings.WorkingDirectory, _settings.ProfileDirectory), _time);

    /// <summary>The profile's images folder (2026-10-09, <see cref="AppSettings.ProfileImagesDirectory"/>), its paths named in full.</summary>
    public WorkingDirectory BuildImagesDirectory() =>
        new(() => _settings.ProfileImagesDirectory, _time, WorkingDirectoryOptions.Images);

    /// <summary>A voice session over this app's factories and models directory; the caller owns it. Never built in headless mode.</summary>
    private VoiceSession BuildVoiceSession() =>
        new(_captureFactory, _recognizerFactory, _vadFactory, new ModelStore(ModelsDirectory, _modelHttpClient), _inputDeviceCount, _wakeDetectorFactory, _microphoneRefusal);

    /// <summary>The assembly version as <c>major.minor.patch</c>.</summary>
    public static string Version
    {
        get
        {
            var v = typeof(SidekickApp).Assembly.GetName().Version;
            return v is null
                ? "0.0.0"
                : string.Create(CultureInfo.InvariantCulture, $"{v.Major}.{v.Minor}.{v.Build}");
        }
    }

    /// <summary>
    /// The app's User-Agent (2026-11-17, the review's #186: one helper for every request that names the app): <c>NeonSidekick/</c> and
    /// <paramref name="version"/>, or the running <see cref="Version"/>; nothing about the user.
    /// </summary>
    public static string UserAgent(string? version = null) => Name + "/" + (version ?? Version);

    /// <summary>What <c>--version</c> prints.</summary>
    public static string VersionLine => $"{Name} {Version}";

    /// <summary>
    /// The settings actually in force: flag > variable > saved setting > compiled default, as one
    /// expression so no code path can consult the file "first". An embedded URL from the flag or the variable switches the
    /// embedded model on for the run (<see cref="EmbeddedByUrl"/>, 2026-10-21).
    /// </summary>
    public AppSettingsData EffectiveSettings => EmbeddedByUrl(_options.ApplyTo(_environment.ApplyTo(_settings.Current)), OverrideUrl);

    /// <summary>The URL the flag or the variable sets for this launch, the flag first; null with neither (2026-10-22: one reading, for the effective settings and <see cref="OverriddenBy"/>).</summary>
    private string? OverrideUrl => _options.Url ?? _environment.LlmUrl;

    /// <summary>
    /// <paramref name="effective"/> with <c>Embedded servers enabled</c> on when <paramref name="overrideUrl"/> — the winning URL
    /// override, <c>--url</c> over <c>NEONSIDEKICK_LLM_URL</c>, null when neither is set — names the embedded model (2026-10-21, the
    /// user's call: with the switch off by default, <c>--url embedded</c> alone still runs it; <c>--url claude-code</c> needs its
    /// variable, as before). A saved embedded URL alone changes nothing, and nothing here is saved. Mutates and returns
    /// <paramref name="effective"/>, the fresh copy <c>ApplyTo</c> made. Pure.
    /// </summary>
    public static AppSettingsData EmbeddedByUrl(AppSettingsData effective, string? overrideUrl)
    {
        ArgumentNullException.ThrowIfNull(effective);
        if (EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(overrideUrl))
        {
            effective.EmbeddedLlmServer = true;
        }

        return effective;
    }

    /// <summary>
    /// The write guard's facts over the live settings (2026-10-22, <see cref="Files.WriteGuard"/>): the home, the working directory whose root
    /// holds the project file, every skill root, the SQLite databases and the shopping tripwire while their tools are on, the bin, and the
    /// commands folders with their link targets (2026-10-31).
    /// </summary>
    internal Files.WriteGuardFacts WriteGuardFacts() => new(
        Home: () => _settings.StorageDirectory,
        WorkingDirectory: () => Files.WorkingDirectory.Resolve(EffectiveSettings.WorkingDirectory, _settings.ProfileDirectory),
        SkillRoots: () => { var roots = SkillRoots.For(_settings, _externalSkills); return [roots.Profile, roots.Global, roots.External]; },
        Databases: () => ChatScreen.DatabaseGuardFor(EffectiveSettings, _settings.ProfileDirectory, _settings.StorageDirectory),
        ShoppingGuarded: () => ChatScreen.ShoppingListGuarded(EffectiveSettings),
        RecycleBin: () => EffectiveSettings.FileDeletesToRecycleBin ? _recycleBin : null,
        CommandRoots: () => CommandRootsGuarded(_settings.ProfileCustomCommandsDirectory, _settings.GlobalCustomCommandsDirectory),
        InstallFolder: () => _installFolder,
        ProjectFileFree: () => !EffectiveSettings.ShellPoliceProjectFile);

    /// <summary>
    /// The commands folders the write guard holds (2026-10-31, review P2-2): both, and where each points when it is a link. Read at each
    /// write, so a profile switch is seen at once.
    /// </summary>
    internal static IReadOnlyList<string> CommandRootsGuarded(string profile, string global)
    {
        var folders = new List<string> { profile, global };
        folders.AddRange(new[] { profile, global }.Select(Files.WorkingDirectory.RealLinkTarget).OfType<string>().Where(target => target.Length > 0));
        return folders;
    }

    /// <summary>Runs the mode selected by <paramref name="options"/> and returns the process exit code.</summary>
    public async Task<int> RunAsync(SidekickOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;

        // The saved theme in force before anything is drawn (2026-09-23): the banner, the check
        // modes' output and the headless REPL wear it as the screen does.
        ThemeName.Apply(EffectiveSettings, _settings.ThemesDirectory);

        // The hosts a pasted UNC path may reach (2026-10-22, review K7): the configured shares' servers, the profile's and the home's.
        using var knownHosts = Unc.KnownUncHosts.Configure(() => Unc.UncConfigFile.LoadCatalog(_settings.ProfileDirectory, _settings.StorageDirectory).Shares.Select(s => s.Config.Root));

        // The write guard's facts (2026-10-22, the fix plan's mechanism 1), process-wide so every working directory reads them, the shares',
        // the skill editor's and the ones made fresh too; set before any tool, Web UI request or pool work runs, put back when the run ends.
        using var writeGuard = Files.WriteGuard.Configure(WriteGuardFacts());

        if (options.Headless)
        {
            return await RunHeadlessAsync(cancellationToken).ConfigureAwait(false);
        }

        // The interactive screen starts on a wiped alternate buffer (the chat screen's own doing);
        // the diagnostic modes print a banner on the terminal as it is, because their output is
        // captured (build.ps1 reads --smoke) and an erase sequence there is noise.
        bool interactive = !options.IsCheck;
        if (interactive)
        {
            // The TUI owns stdout from the banner on: an Info line echoed there (the per-turn
            // "[Persona] Persona loaded …", for one) would land in the transcript. The chat
            // screen forwards Warning+ from its own subscription; --log keeps every line.
            bool previousEcho = DiagnosticLog.EchoToConsole;
            DiagnosticLog.EchoToConsole = false;
            try
            {
                LogStartup();
                EncryptStoredSecrets();
                // The screen wipes and draws the banner itself, inside the alternate buffer its
                // pane enters (RenderScreen(IAnsiConsole) through the pane), so the shell's screen is untouched.
                return await RunInteractiveAsync(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                DiagnosticLog.EchoToConsole = previousEcho;
            }
        }

        // The check modes keep the console echo, so the startup line prints ahead of the banner.
        LogStartup();
        RenderBanner();

        // The check modes need a sound device (2026-10-06, the macOS build): without WinMM they say so and fail rather than throw.
        if ((options.AudioCheck || options.VoiceCheck) && !AudioSupport.Available)
        {
            _console.MarkupLine("[red]" + Markup.Escape(AudioSupport.Unavailable) + "[/]");
            return 1;
        }

        if (options.AudioCheck)
        {
            return await AudioCheck.RunAsync(_console, _playbackFactory(PcmFormat.Kokoro), cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        if (options.VoiceCheck)
        {
            using var voice = BuildVoiceSession();
            return await VoiceCheck.RunAsync(_console, voice, EffectiveSettings, cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        if (options.SqlCheck is { } sqlConnection)
        {
            // The whole catalog, as the Oracle and MySQL checks (2026-10-03): the check proves the driver, whatever this profile offers the model.
            var catalog = Sql.SqlConfigFile.LoadCatalog(_settings.ProfileDirectory, _settings.StorageDirectory);
            return await SqlCheck.RunAsync(_console, catalog, sqlConnection, EffectiveSettings.SqlQueryTimeoutSeconds, cancellationToken).ConfigureAwait(false);
        }

        if (options.OracleCheck is { } oracleConnection)
        {
            // The whole catalog, not the offered list: the check proves the driver, whatever this profile offers the model.
            var catalog = Oracle.OracleConfigFile.LoadCatalog(_settings.ProfileDirectory, _settings.StorageDirectory);
            return await OracleCheck.RunAsync(_console, catalog, oracleConnection, EffectiveSettings.OracleQueryTimeoutSeconds, cancellationToken).ConfigureAwait(false);
        }

        if (options.MySqlCheck is { } mysqlConnection)
        {
            var catalog = MySql.MySqlConfigFile.LoadCatalog(_settings.ProfileDirectory, _settings.StorageDirectory);
            return await MySqlCheck.RunAsync(_console, catalog, mysqlConnection, EffectiveSettings.MySqlQueryTimeoutSeconds, cancellationToken).ConfigureAwait(false);
        }

        if (options.PostgresCheck is { } postgresConnection)
        {
            var catalog = Postgres.PostgresConfigFile.LoadCatalog(_settings.ProfileDirectory, _settings.StorageDirectory);
            return await PostgresCheck.RunAsync(_console, catalog, postgresConnection, EffectiveSettings.PostgresQueryTimeoutSeconds, cancellationToken).ConfigureAwait(false);
        }

        if (options.SqliteCheck is { } sqliteDatabase)
        {
            var sqliteFiles = BuildWorkingDirectory();
            var sqliteAccess = new Sqlite.SqliteAccess(() => Sqlite.SqliteConfigFile.LoadCatalog(_settings.ProfileDirectory, _settings.StorageDirectory), () => sqliteFiles);
            return await SqliteCheck.RunAsync(_console, sqliteAccess, sqliteDatabase, EffectiveSettings.SqliteQueryTimeoutSeconds, cancellationToken).ConfigureAwait(false);
        }

        if (options.DuckDbCheck is { } duckDbDatabase)
        {
            // The DuckDB tools' live proof (2026-10-25), SQLite's way: the catalog unfiltered and the working directory's files on.
            var duckDbFiles = BuildWorkingDirectory();
            var duckDbAccess = new DuckDb.DuckDbAccess(() => DuckDb.DuckDbConfigFile.LoadCatalog(_settings.ProfileDirectory, _settings.StorageDirectory), () => duckDbFiles);
            return await DuckDbCheck.RunAsync(_console, duckDbAccess, duckDbDatabase, EffectiveSettings.DuckDbQueryTimeoutSeconds, cancellationToken).ConfigureAwait(false);
        }

        if (options.DockerCheck)
        {
            // The live proof on the published exe (2026-10-02): reads only, over the pipe the settings name.
            using var dockerCheck = new Docker.DockerSession(() => EffectiveSettings, _dockerClient, _time, _environment.System);
            return await DockerCheck.RunAsync(_console, dockerCheck, cancellationToken).ConfigureAwait(false);
        }

        if (options.MonitorCheck)
        {
            // The live proof on the published exe (2026-10-23, the monitors plan): this PC's monitors read, nothing changed.
            return await MonitorCheck.RunAsync(_console, _monitorSystem, _time, cancellationToken).ConfigureAwait(false);
        }

        if (options.MidiCheck)
        {
            // The live proof on the published exe (2026-11-12, the MIDI plan): the inputs opened, what each button sends printed, nothing saved.
            return await MidiCheck.RunAsync(_console, _midiSystem, _time, cancellationToken).ConfigureAwait(false);
        }

        if (options.CameraCheck)
        {
            // The live proof on the published exe (2026-10-02): the camera the settings name, nothing saved.
            using var cameraCheck = new Camera.CameraSession(_camera, () => Camera.CameraSettings.Options(EffectiveSettings), _time);
            return await CameraCheck.RunAsync(_console, cameraCheck, cancellationToken).ConfigureAwait(false);
        }

        if (options.EventLogCheck is { } eventLogComputer)
        {
            // The live proof on the published exe (2026-10-15): the whole catalog, not the ticked list, as the UNC and database checks.
            if (_unifiedLog is not null)
            {
                return EventLogCheck.RunMac(_console, _unifiedLog, EventLog.MacLogPlaces.Default, eventLogComputer, _time);   // a Mac's own logs (2026-10-18)
            }

            var loaded = EventLog.EventLogConfigFile.LoadCatalog(_settings.ProfileDirectory, _settings.StorageDirectory);
            var checkFiles = new Files.WorkingDirectory(() => Files.WorkingDirectory.Resolve(EffectiveSettings.WorkingDirectory, _settings.ProfileDirectory), _time);
            return await EventLogCheck.RunAsync(_console, _eventLogSystem, loaded, eventLogComputer, checkFiles, _time, cancellationToken).ConfigureAwait(false);
        }

        // The admin families' checks (2026-10-15, the admin-tools plan): the whole catalog, nothing changed.
        if (options.NetworkCheck is { } networkHost)
        {
            return await AdminChecks.NetworkAsync(_console, new Network.NetworkAccess(() => EffectiveSettings, _pinger, _time), networkHost, cancellationToken).ConfigureAwait(false);
        }

        if (options.ServicesCheck is { } servicesComputer)
        {
            return await AdminChecks.ServicesAsync(_console, _serviceSystem, Services.ServiceConfigFile.Family.LoadCatalog(_settings.ProfileDirectory, _settings.StorageDirectory), servicesComputer, _time, cancellationToken).ConfigureAwait(false);
        }

        if (options.TasksCheck is { } tasksComputer)
        {
            return await AdminChecks.TasksAsync(_console, _taskSystem, Tasks.TaskConfigFile.Family.LoadCatalog(_settings.ProfileDirectory, _settings.StorageDirectory), tasksComputer, _time, cancellationToken).ConfigureAwait(false);
        }

        if (options.AdCheck is { } adDomain)
        {
            return await AdminChecks.DirectoryAsync(_console, _directorySystem, ActiveDirectory.DirectoryConfigFile.LoadCatalog(_settings.ProfileDirectory, _settings.StorageDirectory, _joinedDomain()), adDomain, _time, cancellationToken).ConfigureAwait(false);
        }

        if (options.UncCheck is { } uncShare)
        {
            // The whole catalog, not the offered list, as the database checks: the check proves the share, whatever this profile offers the model.
            var catalog = Unc.UncConfigFile.LoadCatalog(_settings.ProfileDirectory, _settings.StorageDirectory);
            return await UncCheck.RunAsync(_console, catalog, uncShare, _time, cancellationToken).ConfigureAwait(false);
        }

        return RunSmoke();
    }

    // ── Screens ─────────────────────────────────────────────────────────────

    /// <summary>
    /// The start-of-app view: the screen wiped, then the banner. The only place that clears the
    /// console; the chat screen calls it at its start (inside the alternate buffer its pane
    /// entered), for <c>/clear</c> and for a profile switch.
    /// </summary>
    public void RenderScreen() => RenderScreen(_console);

    /// <summary>
    /// <see cref="RenderScreen()"/> on <paramref name="console"/>: the chat screen passes its pane,
    /// whose count of the rows the banner takes is what keeps the input row at the bottom. With
    /// <c>Show header</c> off (2026-10-01, the user's ask) the wipe alone: the transcript starts at the top row.
    /// </summary>
    public void RenderScreen(IAnsiConsole console)
    {
        ArgumentNullException.ThrowIfNull(console);
        ClearScreen(console);
        if (EffectiveSettings.ShowHeader)
        {
            RenderBanner(console);
        }
    }

    /// <summary>
    /// Wipes the terminal and homes the cursor. With <c>AnsiSupport.Detect</c> a redirected stdout
    /// selects Spectre's legacy backend, whose clear is <c>System.Console.Clear()</c> and throws
    /// with no console handle; that is the "no keyboard, exit 0" path, so the failure is swallowed
    /// (the same shape as the UTF-8 forcing in <c>Program.cs</c>).
    /// </summary>
    private static void ClearScreen(IAnsiConsole console)
    {
        try
        {
            console.Clear(home: true);
        }
        catch (IOException)
        {
            // Nothing to clear; the banner follows whatever is there.
        }
    }

    /// <summary>
    /// The gradient title with the version on the same line and, under <c>Show working directory</c>
    /// (2026-09-18), the working directory in force at the line's right edge (<see cref="BannerTitleMarkup"/>),
    /// then the one sunset rule and a blank line; the transcript starts under it. No status rows
    /// since 2026-09-14 (the user's call): the hint row's trailer names the model and the reasoning
    /// level, the window title the profile, <c>/settings</c> the URL and any override. The keys are
    /// the pane's hint row, not the banner's. The banner is a flow write, so the path is the one at
    /// the draw — startup, <c>/clear</c>, a profile switch, the splash dismissal —; a <c>/cwd</c>
    /// change shows at the next of those (the user's call over a rewrite in place). The title line and
    /// the rule are fitted to the width they are rendered at (<see cref="WidthMarkup"/>, 2026-10-29), so a
    /// resize moves the path back to the right edge and spans the rule across the new width; the path and
    /// the gradient are the ones taken at the draw.
    /// </summary>
    public void RenderBanner() => RenderBanner(_console);

    /// <summary>The folder the banner's path shows as <c>~</c> (2026-10-04, <see cref="ScreenPane.HomeTilde"/>): the user's profile; tests set their own.</summary>
    public string UserProfileFolder { get; set; } = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>The user's Downloads folder for <c>/settings export|import</c> (2026-11-13), headless and on the screen; tests set a temp folder.</summary>
    public string DownloadsFolder
    {
        get => _downloadsFolder ??= Files.DownloadsFolder.Resolve();   // looked up at first use (the review's #12), not at every construction
        set => _downloadsFolder = value;
    }

    private string? _downloadsFolder;

    /// <summary>
    /// What <c>--import-settings</c> left to say at the start (2026-11-13), carried to the screen and shown after its first draw (a line printed
    /// before would be wiped by the screen's clear), as the update step's leftovers are carried. Empty in every other launch.
    /// </summary>
    public IReadOnlyList<Settings.SettingsReportLine> StartNotices { get; set; } = [];

    /// <summary>
    /// Headless <c>/settings export|import</c> (2026-11-13): <see cref="SettingsTransferCommand"/>'s flow, as the screen's, with no spinner and the
    /// app's clock (the review's #58, #10 and #4). Each line tagged as HEADLESS.md has it (#48): <c>[notice]</c>, <c>[warning]</c> for a warning,
    /// <c>[error]</c> for a refusal; the full lists, since a headless caller reads them all. A canceled export says nothing.
    /// </summary>
    internal async Task<IReadOnlyList<string>> RunSettingsTransferAsync(string verb, string rest, CancellationToken cancellationToken)
    {
        var outcome = await SettingsTransferCommand.RunAsync(_settings, verb, rest, DownloadsFolder, _time, Settings.ImportEnvironment.Live,
            (_, work) => work(), cancellationToken).ConfigureAwait(false);
        return outcome is null ? []
            : outcome.Error is { } error ? ["[error] " + error]
            : [.. outcome.Lines.Select(line => (line.Warn ? "[warning] " : "[notice] ") + line.Text)];
    }

    public void RenderBanner(IAnsiConsole console)
    {
        ArgumentNullException.ThrowIfNull(console);
        var effective = EffectiveSettings;
        string? directory = effective.ShowWorkingDirectory
            ? ScreenPane.HomeTilde(WorkingDirectory.Resolve(effective.WorkingDirectory, _settings.ProfileDirectory), UserProfileFolder)   // ~ for the profile (2026-10-04)
            : null;
        var title = BannerTitleAt(Version, directory);
        var stops = Theme.GradientStops.ToArray();
        console.WriteLine();
        console.Write(new WidthMarkup(title));
        console.Write(new WidthMarkup(width => Theme.Rule(width, stops)));
        console.WriteLine();
    }

    /// <summary>The banner's title, the two-space margin included.</summary>
    public const string BannerTitle = "  N E O N   S I D E K I C K";

    /// <summary>The cells kept blank between the version and the working directory on the title line.</summary>
    public const int BannerPathGap = 2;

    /// <summary>Under this many cells of room the working directory is left off the title line: a lone ellipsis says nothing.</summary>
    public const int BannerPathMinCells = 8;

    /// <summary>
    /// The banner's title line: <see cref="BannerTitle"/> in the gradient, <c>  v</c> and the version
    /// dim, and — with a <paramref name="workingDirectory"/> and the room for it — the directory dim
    /// at the right edge of a line <paramref name="width"/> cells wide, cut from the front to fit
    /// (<see cref="BannerPath"/>). Without one the line is the title and the version alone. Pure; pinned.
    /// </summary>
    public static string BannerTitleMarkup(string version, string? workingDirectory, int width) => BannerTitleAt(version, workingDirectory)(width);

    /// <summary>
    /// <see cref="BannerTitleMarkup"/> for any width (2026-10-29, the banner laid out again on a resize): the gradient title, the
    /// version and the dim color taken now, the path's cut and the padding worked out per width — so a banner already drawn keeps
    /// the theme and the directory it was drawn with.
    /// </summary>
    public static Func<int, string> BannerTitleAt(string version, string? workingDirectory)
    {
        ArgumentNullException.ThrowIfNull(version);
        string versionText = "  v" + version;
        string left = Theme.GradientMarkup(BannerTitle) + Theme.DimMarkup(versionText);
        int leftCells = TextCells.Width(BannerTitle) + TextCells.Width(versionText);
        var dim = Theme.Dim;
        return width =>
        {
            string path = BannerPath(workingDirectory, width - leftCells - BannerPathGap);
            return path.Length == 0 ? left : left + new string(' ', width - leftCells - TextCells.Width(path)) + Theme.ColorMarkup(dim, path);
        };
    }

    /// <summary>
    /// What the title line shows of <paramref name="path"/> in <paramref name="room"/> cells: the path
    /// whole when it fits, its tail behind an ellipsis when not (<see cref="ScreenPane.FitTail"/>),
    /// nothing for no path or a room under <see cref="BannerPathMinCells"/>. Pure; pinned.
    /// </summary>
    public static string BannerPath(string? path, int room) =>
        string.IsNullOrWhiteSpace(path) || room < BannerPathMinCells ? "" : ScreenPane.FitTail(path, room);

    // ── Modes ───────────────────────────────────────────────────────────────

    /// <summary>
    /// The width a smoke run's redirected console writes at (code review, 2026-10-04): wide enough that no check's line wraps.
    /// <c>build.ps1</c> reads the output, and Spectre wraps a redirected console at 80 columns, cutting a word too long for a line
    /// every 80 — a piece that ends a word looks the same as one in its middle, so the script could not tell how to join them back.
    /// </summary>
    public const int SmokeRedirectedWidth = 4096;

    /// <summary>
    /// Prints one PASS/FAIL line per check and returns 0 only if every check passed. With stdout not a terminal, each on one
    /// line however long (<see cref="SmokeRedirectedWidth"/>).
    /// </summary>
    private int RunSmoke()
    {
        if (!_console.Profile.Out.IsTerminal)
        {
            _console.Profile.Width = SmokeRedirectedWidth;
        }

        IReadOnlyList<SmokeCheck> checks;
        try
        {
            checks = _smokeChecks();
        }
        catch (Exception ex)
        {
            checks = new[] { new SmokeCheck("smoke:run", false, $"{ex.GetType().Name}: {ex.Message}") };
        }

        int failed = 0;
        foreach (var check in checks)
        {
            if (!check.Passed)
            {
                failed++;
            }

            string verdict = check.Passed
                ? Theme.ColorMarkup(Theme.Good, "PASS")
                : Theme.ColorMarkup(Theme.Bad, "FAIL");
            _console.MarkupLine($"  {verdict}  {Markup.Escape(check.Name)}  {Theme.DimMarkup(check.Detail)}");
        }

        _console.WriteLine();
        string summary = failed == 0
            ? Theme.ColorMarkup(Theme.Good, $"SMOKE PASS  {checks.Count} checks")
            : Theme.ColorMarkup(Theme.Bad, $"SMOKE FAIL  {failed} of {checks.Count} checks failed");
        _console.MarkupLine(summary);
        return failed == 0 ? 0 : 1;
    }

    /// <summary>Headless's launch sweep of the working folder's stale temps (2026-10-30, review F88); kept so a test can wait for it.</summary>
    internal Task? LaunchSweep { get; private set; }

    /// <summary>
    /// Whether this headless run is private (2026-11-25, the private-conversations plan): <c>--private</c>, <c>NEONSIDEKICK_PRIVATE</c> or <c>Private at start</c>,
    /// for the whole run (there is no <c>/private</c> here). Nothing of it reaches the session store; a <c>--session</c> opens as a private copy.
    /// Read once (2026-11-26, the review's #72): every check of the run, from its start's log lines to its end, sees the same answer.
    /// </summary>
    private bool HeadlessPrivate => _headlessPrivate ??= EffectiveSettings.PrivateAtStart;

    private bool? _headlessPrivate;

    /// <summary>Whether a headless private run said Gemini's notice (once a run, 2026-12-11).</summary>
    private bool _geminiPrivateSaid;

    /// <summary>Whether this run writes the session store: <c>Session logging</c> on and not private.</summary>
    private bool HeadlessSaves => EffectiveSettings.SessionLogging && !HeadlessPrivate;

    /// <summary>Whether <c>save_memory</c> and <c>skill_editor</c> are offered: always outside a private run, inside it under <c>Private learning</c>.</summary>
    private bool HeadlessLearns => !HeadlessPrivate || EffectiveSettings.PrivateLearning;

    /// <summary>The turn's disabled set with the two learning tools added while <see cref="HeadlessLearns"/> is false.</summary>
    private IReadOnlySet<string> HeadlessWithheld(IReadOnlySet<string> disabled) =>
        HeadlessLearns ? disabled : new HashSet<string>(disabled, StringComparer.Ordinal) { Llm.Tools.SaveMemoryTool.ToolName, Llm.Tools.SkillEditorTool.ToolName };

    /// <summary>
    /// A private run (2026-11-25; one owner since 2026-11-26, the review's #42 and #31, the user's call): its <see cref="PrivateConversation"/>, entered
    /// for the run (the flag, the variable or the setting), which sets the process-wide switches; the pictures it made, its file checkpoints and its
    /// spill logs listed there. Its end, in order: the pictures deleted under <c>delete</c> (<c>ask</c> keeps them: nobody to ask), the spill logs, the
    /// checkpoints removed with their saved files, then the crash entry's hide latched, the stretch left and the log's hide let go.
    /// </summary>
    private sealed class PrivateRunScope : IDisposable
    {
        private readonly Files.ICheckpointStore? _checkpoints;
        private readonly string _profileDirectory;

        public PrivateRunScope(PrivateReason reason, AppSettingsData effective, Files.ICheckpointStore? checkpoints, string profileDirectory)
        {
            _checkpoints = checkpoints;
            _profileDirectory = profileDirectory;
            Conversation.Enter(reason, effective);
        }

        /// <summary>The run's private conversation.</summary>
        public PrivateConversation Conversation { get; } = new();

        public void Dispose()
        {
            try
            {
                Conversation.DeleteFiles(Conversation.Pictures == Sessions.PrivatePicturesMode.Delete);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                DiagnosticLog.Warn(PrivateText.Category, PrivateText.EndStepFailedLogLine(ex.GetType().Name), ex);
            }

            try
            {
                // The exit waits on the store's queue (FlushPending at the end of Program); a removal still queued past it keeps its ids on the record.
                _ = Conversation.RemoveCheckpointsAsync(_checkpoints, _profileDirectory);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                DiagnosticLog.Warn(PrivateText.Category, PrivateText.EndStepFailedLogLine(ex.GetType().Name), ex);
            }

            if (PrivateMode.HideLog)
            {
                PrivateMode.HidAtExit = true;
            }

            Conversation.Leave();
            Conversation.Record = null;   // settled by the end above: removed, or left with the owed files
            PrivateMode.HideLog = false;
        }
    }

    /// <summary>Why a private run is private: the flag, the variable, or the setting, as <see cref="OverriddenBy"/> names the source.</summary>
    private PrivateReason HeadlessPrivateReason() => OverriddenBy(SettingsField.PrivateAtStart) switch
    {
        SidekickOptions.PrivateFlag => PrivateReason.Flag,
        Settings.EnvironmentOverrides.PrivateVariable => PrivateReason.Variable,
        _ => PrivateReason.Setting,
    };

    /// <summary>
    /// A stdin/stdout REPL with no TUI. stdout <em>is</em> the interface here, so these are the
    /// only sanctioned direct console writes in the codebase. A null line (closed stdin) is the
    /// correct exit for a piped run. Diagnostics of Warning and above are forwarded to the same
    /// writer on their own lines; the raw echo is off while this mode owns stdout.
    /// </summary>
    private async Task<int> RunHeadlessAsync(CancellationToken cancellationToken)
    {
        StartHeadlessOutput();
        // The log goes through the headless writer before the start reads anything (2026-11-22, the review's #67): a bad --session's line or the
        // store's would otherwise land raw on stdout, among the replies.
        bool previousEcho = DiagnosticLog.EchoToConsole;
        DiagnosticLog.EchoToConsole = false;
        Action<DiagnosticEvent> forward = OnHeadlessDiagnostic;
        DiagnosticLog.Emitted += forward;
        // The one-shot prompt, its piped context and --session (2026-11-21, feature ideas #42 and #44): read before anything connects, a
        // problem exit 2; the session's folder taken into the flags' layer here, before the working directory is built.
        HeadlessStartState start;
        try
        {
            start = await HeadlessStartAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            DiagnosticLog.Emitted -= forward;
            DiagnosticLog.EchoToConsole = previousEcho;
            throw;
        }

        if (start.Exit is { } startExit)
        {
            await FlushHeadlessAsync().ConfigureAwait(false);
            DiagnosticLog.Emitted -= forward;
            DiagnosticLog.EchoToConsole = previousEcho;
            return startExit;
        }

        // The load's one-time notices (2026-12-11, the hosted-providers plan): StartNotices reach only the screen, so a headless run says each once.
        foreach (string line in _settings.TakeUpgradeNotices())
        {
            await HeadlessNoticeLineAsync("[notice] " + line).ConfigureAwait(false);
        }

        // A private run (2026-11-25): opened before the start's log lines (2026-11-26, the review's #72), the process-wide switches for the whole run, put
        // back as it ends (the tests share one process).
        using var privateRun = HeadlessPrivate ? new PrivateRunScope(HeadlessPrivateReason(), EffectiveSettings, _checkpoints, _settings.ProfileDirectory) : null;
        if (privateRun is not null)
        {
            privateRun.Conversation.FavoriteGuard = path => HeadlessFavorites().Snapshot().Guard(path);   // its end spares favorites (2026-11-29, G6), and all while unsure (review #32)
            privateRun.Conversation.Record = new PrivateRecord(_settings.ProfileDirectory, _time);   // the crash record (2026-12-09, Item #5)
        }

        // A private conversation a crash cut short (2026-12-09, Item #5): finished as its end would have; under ask nobody is asked, so its pictures
        // and record wait for an interactive start.
        try
        {
            foreach (string line in await PrivateRecordSweep.RunAsync(_settings.ProfileDirectory, null, _checkpoints, path => HeadlessFavorites().Snapshot().Guard(path), null).ConfigureAwait(false))
            {
                DiagnosticLog.Info(PrivateText.Category, line);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DiagnosticLog.Warn(PrivateText.Category, PrivateText.RecordFailedLogLine(ex.GetType().Name), ex);
        }
        LogStartup();
        _headlessAllowances = new HeadlessAllowances(_options.AllowList);
        EncryptStoredSecrets();
        await using var embedded = _embeddedLlm?.Invoke(() => HuggingFace.HfHub.Key(EffectiveSettings));
        await using var claudeServer = _claudeServerFactory();
        _claudeServer = claudeServer;
        using var dockerServers = BuildDockerServers();
        using var session = new LlmSession(_probe, _contextProbe, _chatClientFactory, _time, _samplingProbe, embedded, claudeServer, ClaudeCliOffered, dockerServers) { PlanLimits = _planLimits, LmStudio = new LmStudio(_contextProbe.Http, _modelHttpClient) };
        // The MCP servers (2026-09-20): connected after the LLM, their tools offered per turn like the screen's; disposed after the loop.
        // Headless has no /mcp (2026-11-19): a server that drops and doesn't come back stays down until the next start, and its texts say so.
        await using var mcp = new McpSession(_settings, _mcpTransport, _time, Mcp.McpText.HeadlessRetryTail);
        // Its calls that ask (2026-11-19, feature idea #28): refused unless --allow names them, each refusal counted toward exit 3.
        mcp.Approver = _headlessAllowances.Mcp;
        mcp.ReadToolOffered = () => ChatScreen.McpReadOffered(EffectiveSettings);
        mcp.PicturesSeen = () => session.SeesPictures;   // the marker says whether the model is shown them (2026-11-22, the review's #131)
        // A call to a server that wants a sign-in fails the run (2026-11-22, the review's #1): headless can't sign in, so it exits 4.
        mcp.SignInNeededCall = server => _headlessFailures.AddSignIn(server);
        var memory = BuildMemoryStore();
        // No timers headless: nothing could deliver the alert (the same rule as speech and voice); PrepareTurn drops the prompt's timer sentence with them (2026-09-20).
        var clockTools = ChatScreen.ClockTools(_time);
        // The file tools need no console, so headless has them; the editor opener is the real one.
        // The setting File tools decides per turn, like Web tools; the clock alone is standing.
        var files = BuildWorkingDirectory();
        // The memory tools follow the run's folder (2026-11-21, feature idea #6): --cwd's, or --session's.
        var memoryTools = ChatScreen.MemoryTools(memory, () => files.Root);
        LaunchSweep = files.SweepRoot();
        // A read_file the mid-turn guard cut is no longer seen (2026-11-10, review P1-9), as on the screen.
        session.ResultCut = call => ChatScreen.ForgetCutRead(files, call);
        // The SQLite databases no file tool changes and the shell police guards while the SQLite tools are on (2026-10-05); DuckDB's while its are (2026-10-25).
        files.Databases = () => ChatScreen.DatabaseGuardFor(EffectiveSettings, _settings.ProfileDirectory, _settings.StorageDirectory);
        files.ServerDatabases = () => Shell.ServerDatabasePolice.For(EffectiveSettings, _settings.ProfileDirectory, _settings.StorageDirectory);
        files.AdminFamilies = () => Shell.AdminPolice.For(EffectiveSettings);
        // The profile folder Shell isolation's record and container id live in (2026-11-30, the shell sandboxing plan), as the screen's.
        files.ProfileDirectory = () => _settings.ProfileDirectory;
        // The shopping list's tripwire (2026-10-17): the write tools refuse a list's name while the shopping tools are offered.
        files.ShoppingListGuard = () => ChatScreen.ShoppingListGuarded(EffectiveSettings);
        files.RecycleDeletes = () => EffectiveSettings.FileDeletesToRecycleBin ? _recycleBin : null;   // later on 2026-10-15
        // The UNC shares' door first (2026-10-01): open reaches the offered shares too.
        var unc = new Unc.UncAccess(() => Unc.UncConfigFile.LoadCatalog(_settings.ProfileDirectory, _settings.StorageDirectory).Offered(EffectiveSettings.UncSharesOffered), _time);
        // The printing door before the file tools (2026-10-03): convert_to_pdf makes its PDFs with the web tools' headless browser or Microsoft Print to PDF.
        // The profile's images folder (2026-10-09): ComfyUI's pictures go there, and the picture tools reach it by full path; before the
        // printing door and the converters since 2026-11-28 (#29/#74), which read a picture there by its full path too.
        var images = BuildImagesDirectory();
        files.ImagesFolder = () => images.Root;
        // The profile's downloads folder, for reading (2026-12-31): headless saves nothing there, but what the app's browser sessions saved is read as there.
        var downloads = new WorkingDirectory(() => _settings.ProfileDownloadsDirectory, _time, WorkingDirectoryOptions.Downloads);
        files.DownloadsFolder = () => downloads.Root;
        var print = new Printing.PrintService(_printSpooler, files, () => EffectiveSettings, _time, images: images, downloads: downloads);
        var pdf = new Pdf.PdfConverter(_web.Browser, _web.Fetcher, print, files, () => EffectiveSettings, _time, images: images);
        var docx = new Office.DocxConverter(files, _time, images);
        if (privateRun is not null)
        {
            images.Created = privateRun.Conversation.TrackPicture;   // the pictures it made, deleted at its end under delete (2026-11-26)
        }
        // /ha camera (2026-11-13, the user's pick): the still saved in home-cameras and its path printed; a chip's alias names it too, read
        // from the settings at each call. Built once for the loop (the review: not on every /ha line).
        var haCamera = new HomeAssistant.HaCameraOptions(images, target => HomeBarItems.AliasedCamera(target, EffectiveSettings.HomeBarAliases));
        // A refused path in a skill folder names load_skill (2026-10-17), while the skills are offered.
        files.SkillFolders = () => { var e = EffectiveSettings; return SkillRoots.For(_settings, _externalSkills).ReadFolders(e.AgentSkills, e.ExternalSkills); };
        // read_pdf (2026-10-14, the PDF plan): headless too, through the web tools' browser.
        var pdfReading = new Pdf.PdfReading(_web.Browser, () => _web.Browser.Locate(EffectiveSettings.WebBrowserPath));
        // pdf_edit (2026-10-14, the PDF plan's phase 4b): headless too, pdf-lib in the same browser.
        var pdfEditing = new Pdf.PdfEditing(_web.Browser, files, () => _web.Browser.Locate(EffectiveSettings.WebBrowserPath), _time);
        // A private run's Private deletes (2026-12-03): fixed at the scope's Enter; no one to ask, so ask uses the bin (the user's pick).
        var headlessDeletes = Llm.Tools.PrivateDeleteHooks.NeverAsking(() => privateRun?.Conversation.Deletes);
        var fileTools = ChatScreen.FileTools(files, () => WorkingDirectory.IsDefault(EffectiveSettings.WorkingDirectory), PersonaFile.OpenInEditor, () => EffectiveSettings, unc, pdf, images, reading: pdfReading, editing: pdfEditing, time: _time, docx: docx, isPrivate: () => privateRun is not null,
            favorites: new Favorites.FavoriteFileHooks(() => HeadlessFavorites().Snapshot(), HeadlessFavorites), privateDeletes: headlessDeletes, downloads: downloads);   // favorites kept from delete and move (review #38)
        // The picture tools (2026-10-10): their own group, Image tools the switch.
        var rendering = new Render.PictureRendering(_web.Browser, () => EffectiveSettings.WebBrowserPath);
        var imageTools = ChatScreen.ImageTools(files, () => EffectiveSettings, images, () => _settings.ProfileSplashDirectory, rendering, _time, HeadlessFavorites,
            new ChatScreen.FavoriteToolHooks(_headlessAllowances.Confirm(AllowKind.Favorites), IsPrivate: () => privateRun is not null, NotAskedTail: AllowText.NotAskedTail(AllowKind.Favorites)), downloads: downloads);   // review #52: a private run's tool marks say so   // the render tools headless too (2026-11-16, #9); the favorites (2026-11-29)
        // The skills need no console either (2026-09-16); the two settings decide per turn. The skill records (2026-09-30) are the home's.
        using var skillStore = new SkillRecordStore(_settings.StorageDirectory);
        _headlessSkillRecords = new SkillRecords(skillStore, () => SkillRoots.For(_settings, _externalSkills), _time);
        var skills = BuildSkills(files, _headlessSkillRecords);
        // A trusted project skills folder above the working folder (2026-11-23): the load_skill wording, from the catalog's kept part.
        files.ProjectSkillFolders = () => HeadlessProjectSource() is null ? [] : skills.Catalog.TrustedProjectFolders;
        // The custom commands (2026-10-30, the custom commands plan): the two commands folders, read at each scan, as the screen's.
        var customCommands = new CustomCommandCatalog(() => CustomCommandRoots.For(_settings), _time);
        // The web tools need no console either; the setting Web tools decides per turn.
        var webTools = ChatScreen.WebTools(_web, files, () => EffectiveSettings, links: new Llm.Tools.WebLinkHooks(() => new Viewer.BrowserLinks(_settings.ProfileDirectory, _time), _time));
        var git = new Git.GitAccess(files, _time);
        var gitTools = ChatScreen.GitTools(git, () => EffectiveSettings);
        var vault = new Obsidian.ObsidianVault(() => EffectiveSettings.ObsidianVault, _time) { ShoppingListGuard = () => ChatScreen.ShoppingListGuarded(EffectiveSettings) };
        // Favorites kept from vault_delete too (2026-12-08, review fix #109), over the same headless store as the file tools'.
        var vaultTools = ChatScreen.ObsidianTools(vault, () => EffectiveSettings, headlessDeletes, new Favorites.FavoriteFileHooks(() => HeadlessFavorites().Snapshot(), HeadlessFavorites));
        // Plan mode (2026-09-26), made here since the directory's to and the queries' to ask it (2026-10-15 the AD gaps plan, 2026-10-29 the Office writing plan).
        var plan = new Plans.PlanSession();
        Func<Files.SaveRoot> saveRoot = () => ChatScreen.SaveRootFor(EffectiveSettings.FileTools, plan.Active, files);
        Func<Files.SaveRoot> querySaveRoot = () => ChatScreen.QuerySaveRootFor(EffectiveSettings, plan.Active, files);
        var sql = new Sql.SqlAccess(() => Sql.SqlConfigFile.LoadCatalog(_settings.ProfileDirectory, _settings.StorageDirectory).Offered(EffectiveSettings.SqlConnectionsOffered));
        // sql_execute never headless (2026-10-05): no pane to allow a change on.
        var sqlTools = ChatScreen.SqlToolsFor(ChatScreen.SqlTools(sql, () => EffectiveSettings, allow: null, querySaveRoot, _time), EffectiveSettings, pane: false, sql.Catalog());
        var oracle = new Oracle.OracleAccess(() => Oracle.OracleConfigFile.LoadCatalog(_settings.ProfileDirectory, _settings.StorageDirectory).Offered(EffectiveSettings.OracleConnectionsOffered));
        // oracle_execute never headless (2026-10-05): no pane to allow a change on.
        var oracleTools = ChatScreen.OracleToolsFor(ChatScreen.OracleTools(oracle, () => EffectiveSettings, allow: null, querySaveRoot, _time), EffectiveSettings, pane: false, oracle.Catalog());
        var mysql = new MySql.MySqlAccess(() => MySql.MySqlConfigFile.LoadCatalog(_settings.ProfileDirectory, _settings.StorageDirectory).Offered(EffectiveSettings.MySqlConnectionsOffered));
        // mysql_execute never headless (2026-10-05): no pane to allow a change on.
        var mysqlTools = ChatScreen.MySqlToolsFor(ChatScreen.MySqlTools(mysql, () => EffectiveSettings, allow: null, querySaveRoot, _time), EffectiveSettings, pane: false, mysql.Catalog());
        // The SQLite tools (2026-10-04): no console needed, so headless has them too.
        var sqlite = new Sqlite.SqliteAccess(() => Sqlite.SqliteConfigFile.LoadCatalog(_settings.ProfileDirectory, _settings.StorageDirectory).Offered(EffectiveSettings.SqliteDatabasesOffered), () => EffectiveSettings.SqliteSandboxFiles ? files : null, () => ChatScreen.UntickedSqliteFiles(_settings.ProfileDirectory, _settings.StorageDirectory, EffectiveSettings.SqliteDatabasesOffered));
        // sqlite_execute (2026-10-05) never: every change waits for the user's allow on a pane, and headless has none.
        var sqliteTools = ChatScreen.SqliteToolsFor(ChatScreen.SqliteTools(sqlite, () => EffectiveSettings, allow: null, querySaveRoot, _time), EffectiveSettings, pane: false);
        // The DuckDB tools (2026-10-25), SQLite's way: the reads headless too, duckdb_execute never (no pane to allow a change on).
        var duckDb = new DuckDb.DuckDbAccess(() => DuckDb.DuckDbConfigFile.LoadCatalog(_settings.ProfileDirectory, _settings.StorageDirectory).Offered(EffectiveSettings.DuckDbDatabasesOffered), () => EffectiveSettings.DuckDbSandboxFiles ? files : null, () => ChatScreen.UntickedDuckDbFiles(_settings.ProfileDirectory, _settings.StorageDirectory, EffectiveSettings.DuckDbDatabasesOffered));
        var duckDbTools = ChatScreen.DuckDbToolsFor(ChatScreen.DuckDbTools(duckDb, () => EffectiveSettings, allow: null, querySaveRoot, _time), EffectiveSettings, pane: false);
        // The PostgreSQL tools (2026-10-04): no console needed, so headless has them too.
        var postgres = new Postgres.PostgresAccess(() => Postgres.PostgresConfigFile.LoadCatalog(_settings.ProfileDirectory, _settings.StorageDirectory).Offered(EffectiveSettings.PostgresConnectionsOffered));
        // postgres_execute never headless (2026-10-05): no pane to allow a change on, so the cut drops it whatever the mode.
        var postgresTools = ChatScreen.PostgresToolsFor(ChatScreen.PostgresTools(postgres, () => EffectiveSettings, allow: null, querySaveRoot, _time), EffectiveSettings, pane: false, postgres.Catalog());
        // The UNC tools (2026-09-30): no console needed, so headless has them too; every change still needs UNC writes and a readwrite share.
        var uncTools = ChatScreen.UncTools(unc, files, () => EffectiveSettings);
        // The image tools (2026-09-24): no console needed, so headless has them too.
        using var comfy = new Comfy.ComfyStudio(ChatScreen.ComfyCatalog(_settings), files, () => EffectiveSettings, _comfyClient, images: images, downloads: downloads);
        var comfyTools = ChatScreen.ComfyTools(comfy);
        // The Home Assistant tools (2026-09-28): no pane to ask on, so an asked call is refused; the policy's safe list runs.
        using var ha = new HomeAssistant.HaSession(() => EffectiveSettings, _haClient, _time);
        // ha_camera (2026-10-27) keeps its stills in the profile's images folder, as the screen's does.
        var haTools = ChatScreen.HomeAssistantTools(ha, confirm: _headlessAllowances.Confirm(AllowKind.Ha), images: images, notAskedTail: AllowText.NotAskedTail(AllowKind.Ha), showsQuestion: false);
        Dictionary<string, string> HomeNotes() => ChatScreen.HomeToolNotes(ImageCodecs.Available, session.EmbeddedServer is { Vision: false });
        // The YouTube search (2026-10-05): no window headless, so youtube_search, and the saved videos (2026-10-07) to list and change.
        var youTubeTools = ChatScreen.YouTubeTools(HeadlessYouTubeSearch(), player: null, () => EffectiveSettings, _time, HeadlessYouTubeLibrary);
        // The Hugging Face tools (2026-12-05): they run headless; only /hf's pane doesn't.
        using var hfHub = new HuggingFace.HfHub(_web.Http, () => HuggingFace.HfHub.Key(EffectiveSettings));
        var huggingFaceTools = ChatScreen.HuggingFaceTools(hfHub, () => ChatScreen.HfFitFor(EffectiveSettings, session));
        // The shopping list (2026-10-11): the loaded profile's store; no pane to ask on, so a whole-list clear is refused.
        using var shoppingStore = new Shopping.ShoppingStoreHolder(() => _settings.ProfileDirectory, _time);
        var shopping = new Shopping.ShoppingList(shoppingStore.Current);
        var shoppingReference = new Shopping.ShoppingReference(shopping, _web.Browser, () => _web.Browser.Locate(EffectiveSettings.WebBrowserPath));
        var shoppingTools = ChatScreen.ShoppingTools(shopping, confirm: null, shoppingReference);
        // The Docker tools (2026-10-02): no pane to ask on, so every change is refused; the reads and /docker work.
        using var docker = new Docker.DockerSession(() => EffectiveSettings, _dockerClient, _time, _environment.System);
        // The camera (2026-10-02): /camera list only; a photo needs the screen's panes, so camera_capture is never offered here.
        using var camera = new Camera.CameraSession(_camera, () => Camera.CameraSettings.Options(EffectiveSettings), _time);
        var dockerTools = ChatScreen.DockerTools(docker, confirm: _headlessAllowances.Confirm(AllowKind.Docker), notAskedTail: AllowText.NotAskedTail(AllowKind.Docker));
        // The event logs (2026-10-15): read-only, so headless has all four; the ticked computers and the working directory's .evtx files.
        var eventLog = new EventLog.EventLogAccess(_eventLogSystem, () => EventLog.EventLogConfigFile.LoadCatalog(_settings.ProfileDirectory, _settings.StorageDirectory), () => EffectiveSettings.EventLogComputersOffered, files, _time);
        // A Mac's unified log (2026-10-18, the Mac event-log plan): the same four tool names over it when a reader was given.
        var macLog = new EventLog.MacLogAccess(_unifiedLog, () => ChatScreen.LocalFull(_settings.ProfileDirectory, _settings.StorageDirectory), files, _time,
            localTicked: () => EventLog.MacLogAccess.Ticks(EffectiveSettings.EventLogComputersOffered),   // local unticked: archives only (2026-10-20)
            localLogs: () => ChatScreen.LocalLogs(_settings.ProfileDirectory, _settings.StorageDirectory));   // N4
        var eventLogTools = _unifiedLog is not null ? ChatScreen.MacLogTools(macLog, () => EffectiveSettings) : ChatScreen.EventLogTools(eventLog, () => EffectiveSettings);
        // The admin families (2026-10-15, the admin-tools plan): every read headless too, never a change (no pane to ask on); one scan budget, reset each turn.
        // The monitors (2026-10-23, the monitors plan): /monitors over the bare system, no board and no clock; no tools headless (no pane to ask on).
        var monitorActions = _monitorSystem is null ? null : new Monitors.MonitorActions(new Monitors.MonitorCalls(_monitorSystem, _time), time: _time);
        var network = new Network.NetworkAccess(() => EffectiveSettings, _pinger, _time, identity: () => Web.BrowserIdentity.ForHttp(_web.Browser.Identify(EffectiveSettings.WebBrowserPath)));
        var networkBudget = new Network.NetworkBudget();
        object? networkBudgetRun = null;   // the Ralph run the budget lasts for (2026-10-23, DA8)
        var networkTools = ChatScreen.NetworkTools(network, networkBudget);
        var services = new Services.ServiceAccess(_serviceSystem, () => Services.ServiceConfigFile.Family.LoadCatalog(_settings.ProfileDirectory, _settings.StorageDirectory), () => EffectiveSettings.ServiceComputersOffered, _time);
        var serviceTools = ChatScreen.ServiceTools(services, () => EffectiveSettings, confirm: null);
        var tasks = new Tasks.TaskAccess(_taskSystem, () => Tasks.TaskConfigFile.Family.LoadCatalog(_settings.ProfileDirectory, _settings.StorageDirectory), () => EffectiveSettings.TaskComputersOffered, _time);
        var taskTools = ChatScreen.TaskTools(tasks, () => EffectiveSettings, confirm: null);
        var directory = new ActiveDirectory.DirectoryAccess(_directorySystem, () => ActiveDirectory.DirectoryConfigFile.LoadCatalog(_settings.ProfileDirectory, _settings.StorageDirectory, _joinedDomain()), () => EffectiveSettings.DirectoryDomainsOffered, _joinedDomain, _time);
        var directoryTools = ChatScreen.DirectoryTools(directory, saveRoot: saveRoot);
        // The print tools (2026-09-28): no pane to ask on, so under ask (the default) the model's print is refused; /print works.
        var printTools = ChatScreen.PrintTools(print, confirm: _headlessAllowances.Confirm(AllowKind.Print), notAskedTail: AllowText.NotAskedTail(AllowKind.Print));
        // The shell tools (2026-09-21): headless has no pane to ask on, so the gate has no asker — under ask the
        // allow list alone decides, and NEONSIDEKICK_COMMAND_POLICY=yolo is how a scripted run says yes.
        var interpreters = new Shell.Interpreters(_environment.System);
        var allowList = new Shell.CommandAllowList(() => EffectiveSettings.ShellCommandAllowed, allowed => _settings.Update(d => d.ShellCommandAllowed = [.. allowed]));
        allowList.Tidy();   // as the screen's BindProfile does (2026-11-24, the session log review)
        // --allow code (2026-11-24, the user's choice): a script can't be saved, so the run's own allow goes into the session set, never the profile.
        if (_headlessAllowances.ScriptPrefixes is { Count: > 0 } scripts)
        {
            allowList.AllowSession(scripts);
            DiagnosticLog.Info(Shell.ShellKinds.Category, AllowText.ScriptsAllowedLogLine(scripts));
        }

        var runner = new Shell.ShellRunner(_time);
        // The one-off lines headless prints as [notice] (2026-11-30, the shell sandboxing plan): the admin drop, raised once by the runner, and the
        // isolation grants notice, the first time this run an isolated start has real setting up to do. Handlers only queue.
        var shellNotices = _headlessShellNotices;
        // Quiet when isolation was already in force at the start (2026-12-13, the user's ask), as the screen's.
        int grantsNoticeShown = Shell.ShellContainment.GrantsHere(EffectiveSettings, Shell.ShellHost.Here) ? 1 : 0;
        runner.AdminDropped += shellNotices.Enqueue;
        Action<string>? containerNotice = _shellContainer is null ? null : shellNotices.Enqueue;
        if (_shellContainer is not null)
        {
            _shellContainer.Notice += containerNotice;
            // The worker's grant ahead at start counts as the run's first grant (2026-12-01, the live check: a small folder was granted before
            // the first command, so no launch had setting up to do and the grants notice never printed).
            _shellContainer.Preparing = HeadlessPreparing;
        }

        // Shell isolation's reconcile (2026-11-30), as the screen's: at start and on every settings change, only queued.
        void ReconcileHeadlessIsolation()
        {
            if (_shellContainer is not null)
            {
                var effective = EffectiveSettings;
                var containment = Shell.ShellContainment.From(effective, null, files);
                _ = _shellContainer.Loaded(_settings.ProfileDirectory, containment.Backend == Shell.ShellBackend.AppContainer ? containment.Isolation : null,
                    hold: Shell.ShellContainment.Holds(effective));   // the policy off holds (2026-12-01), as the screen's
            }
        }

        Action<AppSettingsData> reconcileOnChange = _ => ReconcileHeadlessIsolation();
        _settings.Changed += reconcileOnChange;
        ReconcileHeadlessIsolation();
        using var containerNoticeOff = new Disposer(() =>
        {
            _settings.Changed -= reconcileOnChange;
            if (_shellContainer is not null)
            {
                _shellContainer.Notice -= containerNotice;
                _shellContainer.Preparing = null;
            }
        });

        IDisposable HeadlessPreparing(string label)
        {
            DiagnosticLog.Info(Shell.ShellKinds.Category, label);
            if (Interlocked.Exchange(ref grantsNoticeShown, 1) == 0)
            {
                DiagnosticLog.Info(Shell.ShellKinds.Category, Shell.ShellText.IsolationGrantsNotice);
                shellNotices.Enqueue(Shell.ShellText.IsolationGrantsNotice);
            }

            return new Disposer(() => { });
        }

        // The background processes (2026-09-21): nothing to signal headless (the next line is read when it is read); the exits print as notices at the loop top and ride the next turn as seeded polls (not one the model already read, ProcessRegistry.Seen, 2026-12-07).
        using var processes = new Shell.ProcessRegistry(runner, Random.Shared, () => { });
        // Kept (2026-09-26): what it refused is the run's summary notice and exit code 3 at the end.
        var gate = new Shell.CommandGate(() => EffectiveSettings, allowList, null, _headlessAllowances.ScriptRefused);
        var shellTools = ChatScreen.ShellTools(runner, processes, files, gate, interpreters, () => EffectiveSettings, Random.Shared, spilled: privateRun is null ? null : privateRun.Conversation.TrackSpill,
            container: _shellContainer, preparing: HeadlessPreparing);
        var persona = BuildPersonaFile();
        var operata = BuildOperataFile();
        var vocalia = BuildVocaliaFile();
        // The session store (2026-09-18): headless logs its turns and offers the tool like the
        // screen; no /sessions, no restore, the first line always the title.
        using var sessions = new Sessions.SessionStore(_settings.ProfileDirectory, _time);
        // The profile's file checkpoints swept as the screen does at start-up (2026-10-28, review P3-10), finished before the first turn can
        // open a store.
        await CheckpointTurns.SweepAsync(_checkpoints, _settings.ProfileDirectory, Files.CheckpointLimits.From(EffectiveSettings)).ConfigureAwait(false);
        long? sessionId = null;
        // The /undo notes the next line's turn carries (2026-10-28, the checkpoints plan), as the screen keeps them; never a pass's turn.
        var undoNotes = new UndoNotes();
        // The Claude conversation /claude resumes (2026-09-27), as the screen keeps it; dropped with the session.
        string? claudeSessionId = null;
        // The Claude Code server's session (2026-09-30), as the screen keeps it: minted at the first turn over it, dropped with the session.
        string? claudeServerSessionId = null;
        var claude = _claude ?? new Claude.ClaudeProcess(_environment.System);
        // neon_advisor (2026-10-10): the other profiles as advisors, as the screen links them; their threads saved with the session; no one
        // to confirm with, so a call under Advisors › Confirm is refused; the advisor's tools are the last turn's read-only ones.
        var advisorThreads = new Advisors.AdvisorThreads();
        using var advisorHost = new AdvisorHost(session, () => _settings.StorageDirectory, () => EffectiveSettings);
        TurnToolInputs? lastInputs = null;
        // The code audit (2026-10-18), made here (2026-11-17) for the advisor: a pass of it, or of a gap review, asks without the thread.
        var audit = new Audits.AuditSession(files);
        var neonAdvisor = ChatScreen.AdvisorTool(advisorHost, () => EffectiveSettings, () => _settings.ProfileName, advisorThreads, () => lastInputs is null ? ([], "") : ChatScreen.AdvisorTurnTools(lastInputs, markdown: false), () => session.History.Messages, _headlessAllowances.Advisor, new HeadlessNeonAdvisorView(this), session.Usage.AddAdvisors,
            () => plan.Reviewing || audit.InPass, notAskedTail: AllowText.NotAskedTail(AllowKind.Advisor));
        var neonAdvisorTools = new List<Microsoft.Extensions.AI.AIFunction> { neonAdvisor };
        var sessionTools = ChatScreen.SessionTools(sessions, () => EffectiveSettings, () => sessionId, _time);
        // Plan mode (2026-09-26, made above): no pane to approve on, so a presented plan is saved and the user approves it with
        // /plan approve; the saved line is printed once the turn is over, never inside the streamed reply.
        var presentPlan = new Llm.Tools.PresentPlanTool(plan, files, _time, (_, _) => Task.FromResult(new Plans.PlanVerdict(Plans.PlanChoice.Saved)), () => HeadlessGapLimit(EffectiveSettings.PlanGapPasses), () => EffectiveSettings.PlanGapCleanPasses,
            inlineLimit: () => Plans.RalphText.InlineLimit((session.ContextLength?.Tokens ?? 0) * Llm.ConversationCompactor.CharsPerToken, Plans.PlanText.SizeLimitOf(EffectiveSettings)),
            sizeLimit: () => Plans.PlanText.SizeLimitOf(EffectiveSettings));   // Plan size limit (2026-12-08, the user's ask)
        plan.SizeLimit = () => Plans.PlanText.SizeLimitOf(EffectiveSettings);
        var planState = new HeadlessPlanState();
        // A resumed row's mark and made files (2026-11-21, feature idea #44): headless tracks neither, so they go back as they came.
        string? resumedMark = null;
        string? resumedPinnedSet = null;   // review #31 (2026-11-29): headless pins nothing, so a resumed row's pin goes back as it came
        Sessions.StoredPinnedPictures? resumedPinnedPictures = null;   // and a folder's (2026-12-19)
        IReadOnlyList<Files.StoredMadeFile>? resumedMadeFiles = null;
        // The last session row this run wrote, for the closing session #N line on stderr.
        long? wroteSession = null;

        // One save of the history for every headless site (2026-11-21): the keep settings as the screen passes them, and a resumed row's own parts.
        void SaveHeadlessHistory(long id, IReadOnlyList<ChatMessage> messages)
        {
            var effective = EffectiveSettings;
            sessions.SaveHistory(id, Sessions.SessionHistory.ToJson(messages, plan.ToStored(), planState.Executing, claudeSessionId, effective.SessionSaveThinking, claudeServerSessionId,
                effective.CameraKeepInSessions, effective.ScreenKeepInSessions, advisorThreads.Snapshot(), advisorThreads.Sessions(), resumedMark, resumedMadeFiles, keepMcp: effective.McpKeepInSessions, pinnedSet: resumedPinnedSet, pinnedPictures: resumedPinnedPictures));
            wroteSession = id;
        }
        // The Ralph loop headless (2026-10-18): what its passes are judged with.
        planState.RalphContext = new HeadlessRalphContext(session, git, neonAdvisor, interpreters, _ralphVerifier ?? new Plans.RalphVerifier(runner, interpreters.Locate) { Container = _shellContainer, Preparing = HeadlessPreparing }, allowList);
        // The code audit (2026-10-18, made above): no seam, so each present_audit call prints as any tool's; its passes ride the gap review's slot.
        planState.Audit = audit;
        var presentAudit = new Llm.Tools.PresentAuditTool(audit, files, _time);

        // The app's own manual beside the clock (2026-10-02): it reads documentation only, so headless offers it too. Both behind their
        // switches, Clock tools and Help tools, read per turn (2026-10-18; StandingTools below). Built here, below the plan, the audit and
        // the Ralph state, since 2026-10-25 (the neon_help plan's Step 2): its live line reads the turn's list (HeadlessInputs).
        IReadOnlyList<AIFunction> helpTools = [];
        helpTools = ChatScreen.HelpTools(HeadlessLive);
        IReadOnlyList<AIFunction> StandingTools(AppSettingsData effective) =>
            [.. (ChatScreen.ClockOffered(effective) ? clockTools : []), .. (ChatScreen.HelpOffered(effective) ? helpTools : [])];

        // The next turn's groups (2026-10-25, one source for the turn and the manual's live line), worked out again at each call.
        TurnToolInputs HeadlessInputs()
        {
            var effective = EffectiveSettings;
            var disabled = ToolsText.DisabledSet(effective.ToolsDisabled);
            return new TurnToolInputs
            {
                Standing = StandingTools(effective),
                ToolsEnabled = effective.LlmOfferTools,
                Memory = memoryTools,
                MemoryEnabled = MemoryMode.Enabled(effective),
                MemorySave = MemoryMode.Saves(effective) && HeadlessLearns,   // not in a private run without Private learning (2026-11-25)
                Web = webTools,
                WebEnabled = effective.WebTools,
                Files = fileTools,
                FilesEnabled = effective.FileTools,
                Images = imageTools,
                ImagesEnabled = effective.ImageTools,
                Drawable = ChatScreen.Drawable(effective.ImageTools, rendering),
                Sessions = sessionTools,
                SessionsEnabled = effective.SessionTool,
                Mcp = mcp.TurnTools(),
                McpNotes = mcp.ServerInstructions,
                McpEnabled = effective.McpServers,
                Git = gitTools,
                GitEnabled = effective.GitLibTools,
                Shell = shellTools,
                ShellEnabled = ChatScreen.ShellOffered(effective),
                ShellPolice = effective.ShellPolice,
                ShellPoliceDatabases = effective.ShellPoliceDatabases,
                ShellNative = effective.ShellPreferNative,
                Obsidian = ChatScreen.ObsidianToolsFor(vaultTools, effective),
                ObsidianEnabled = ChatScreen.ObsidianOffered(effective, out bool vaultReadme),
                ObsidianReadme = vaultReadme,
                Sql = sqlTools,
                SqlEnabled = ChatScreen.SqlOffered(effective, sql),
                Comfy = comfyTools,
                ComfyEnabled = ChatScreen.ComfyOffered(effective, comfy),
                NeonAdvisor = neonAdvisorTools,
                NeonAdvisorEnabled = ChatScreen.AdvisorsOffered(effective),
                Home = ChatScreen.HomeToolsFor(haTools, HomeNotes()),
                HomeEnabled = ChatScreen.HomeAssistantOffered(effective),
                Print = printTools,
                PrintEnabled = ChatScreen.PrintOffered(effective),
                Oracle = oracleTools,
                OracleEnabled = ChatScreen.OracleOffered(effective, oracle),
                MySql = mysqlTools,
                MySqlEnabled = ChatScreen.MySqlOffered(effective, mysql),
                Unc = ChatScreen.UncToolsFor(uncTools, effective, unc.Catalog(), effective.FileTools),
                UncEnabled = ChatScreen.UncOffered(effective, unc),
                Docker = ChatScreen.DockerToolsFor(dockerTools, effective),
                DockerEnabled = ChatScreen.DockerOffered(effective),
                Sqlite = sqliteTools,
                SqliteEnabled = ChatScreen.SqliteOffered(effective, sqlite),
                DuckDb = duckDbTools,
                DuckDbEnabled = ChatScreen.DuckDbOffered(effective, duckDb),
                Postgres = postgresTools,
                PostgresEnabled = ChatScreen.PostgresOffered(effective, postgres),
                YouTube = ChatScreen.YouTubeToolsFor(youTubeTools, effective),
                YouTubeEnabled = ChatScreen.YouTubeOffered(effective, youTubeTools),
                HuggingFace = ChatScreen.HuggingFaceToolsFor(huggingFaceTools, effective),
                HuggingFaceEnabled = ChatScreen.HuggingFaceOffered(effective, huggingFaceTools),
                Shopping = shoppingTools,
                ShoppingEnabled = ChatScreen.ShoppingOffered(effective),
                EventLog = eventLogTools,
                EventLogEnabled = ChatScreen.EventLogOffered(effective, eventLog, macLog),
                EventLogRemote = ChatScreen.EventLogRemote(eventLog),
                Network = ChatScreen.NetworkToolsFor(networkTools, _pinger),
                NetworkEnabled = ChatScreen.NetworkOffered(effective),
                Services = ChatScreen.ServiceToolsFor(serviceTools, effective, pane: false, services.Catalog()),
                ServicesEnabled = ChatScreen.ServicesOffered(effective, services),
                Tasks = ChatScreen.TaskToolsFor(taskTools, effective, pane: false, tasks.Catalog()),
                TasksEnabled = ChatScreen.TasksOffered(effective, tasks),
                Directory = directoryTools,
                DirectoryEnabled = ChatScreen.DirectoryOffered(effective, directory),
                // A Ralph pass headless never asks (no checkpoint): the asking tools go as a tool switched off on /tools does.
                Disabled = planState.Ralph is { Loop.InPass: true } ? Plans.PlanTools.WithoutAsking(HeadlessWithheld(disabled)) : HeadlessWithheld(disabled),
                // A commit scope's gitlib_diff call is named only where the tool is offered (2026-11-25), as GitEnabled offers it.
                Plan = plan.Turn(presentPlan, gapAsks: false) ?? audit.Turn(presentAudit, askUser: false, effective.CodeAuditPassToolCalls, effective.LlmMaxToolIterations,
                    effective.LlmOfferTools && effective.GitLibTools && !disabled.Contains(Llm.Tools.GitDiffTool.ToolName)),
                Pass = planState.Ralph is { Loop.InPass: true } ralphPass ? ralphPass.Turn : null,
                // A code audit's pass headless (2026-10-18): its read-only tools alone, as the screen's TurnInputs narrows them.
                OnlyTools = audit.InPass ? Audits.AuditTools.Allowed(effective) : null,
            };
        }

        // What headless offers right now, for neon_help's live line (2026-10-25): the next turn's list and headless's own reasons.
        Help.HelpLive HeadlessLive()
        {
            var effective = EffectiveSettings;
            var skillTools = ChatScreen.SkillToolsUnscanned(skills with { Enabled = effective.AgentSkills, External = effective.AgentSkills && effective.ExternalSkills, ProjectSource = HeadlessProjectSource() });
            var offered = ChatScreen.ComposeTurnTools(HeadlessInputs() with { Skills = skillTools }).Tools.Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
            bool eventLogsHere = (OperatingSystem.IsWindows() && eventLog.System is not null) || macLog.Log is not null;
            var networkNotes = ChatScreen.NetworkToolNotes(effective, _pinger);
            var homeNotes = HomeNotes();
            return new Help.HelpLive(
                offered,
                effective.LlmOfferTools,
                Headless: true,
                plan.Active,
                ToolsText.DisabledSet(effective.ToolsDisabled),
                name => Help.HelpLive.PassReasonFor(name, effective, audit.InPass, planState.Ralph is { Loop.InPass: true }, ralphHeadless: true, plan.Reviewing),
                field => Help.HelpToolCatalog.Offers(field, effective) == false ? ToolsText.SwitchOffReason(field)
                    : ChatScreen.GroupOffReasonFor(field, effective, eventLogsHere, services.System is not null, tasks.System is not null, directory.System is not null, () => directory.Catalog().Domains.Count),
                name => Help.HelpLive.Bare(networkNotes.GetValueOrDefault(name) ?? homeNotes.GetValueOrDefault(name)))
            {
                Settings = effective,
                Mcp = name => Help.HelpMcpLookup.Find(mcp.Servers, name),
                McpAllowed = name => Help.HelpMcpLookup.Find(mcp.Servers, name) is { } found && _headlessAllowances.AllowsMcp(found.Server),
                ProjectSkills = () => HeadlessProjectSource() is null ? null : ChatScreen.ProjectSkillCounts(skills.Catalog),
            };
        }
        // The gap-closing loop's next pass (2026-10-13): sent as the next line without reading stdin, since headless has no pane to chain on.
        string? gapTurn = null;
        // The pictures that line goes with (2026-10-18, plan reference pictures: a fresh approve's, a Ralph pass's); taken with it.
        IReadOnlyList<ImageAttachment> gapImages = [];
        // The pictures the turn being sent goes with: the slot's, or a /plan approve --fresh's.
        IReadOnlyList<ImageAttachment> turnImages = [];
        // What the slot's line echoes as (2026-10-18): a Ralph pass's short line, never the plan it sends.
        string? gapEcho = null;
        _liveSession = session;
        try
        {
            await HeadlessInfoLineAsync(VersionLine).ConfigureAwait(false);
            await HeadlessInfoLineAsync(HeadlessModeLine).ConfigureAwait(false);
            foreach (string notice in start.Notices)
            {
                await HeadlessNoticeLineAsync("[notice] " + notice).ConfigureAwait(false);
            }

            // The repo's skills headless (2026-11-23): saved trust only, never asked; a folder not trusted, or changed since, said once at the start for the
            // folder the run works in (--session's, taken above).
            if (HeadlessProjectSource() is { } projectSource)
            {
                string? repoRoot = ProjectSkillWalk.RepoRoot(files.Root, projectSource.UserHome, projectSource.AppHome);
                foreach (string notice in SkillsText.ProjectTrustNotices(skills.Catalog.ProjectFolders, skills.Catalog.ProjectPending, files.Root, repoRoot, new HashSet<string>(StringComparer.Ordinal), headless: true))
                {
                    await HeadlessNoticeLineAsync("[notice] " + notice).ConfigureAwait(false);
                }
            }

            // --allow mcp:<name> checked against every name the files hold, broken entries too, before the model or a server starts
            // (2026-11-20, the mcp-ask review's #9, #124, #75, #111): a typo is exit 2, as a bad argument is. Read without sealing or logging,
            // so the connect's read says the files' problems once.
            var mcpFiles = mcp.Read(seal: false);
            var allowErrors = _headlessAllowances.KnowServers(mcpFiles.Entries.Select(e => e.Name).Concat(mcpFiles.Problems.Select(p => p.Name).OfType<string>()));
            if (allowErrors.Count > 0)
            {
                foreach (string error in allowErrors)
                {
                    DiagnosticLog.Info(Category, error);
                    await HeadlessNoticeLineAsync("[error] " + error).ConfigureAwait(false);
                }

                return HeadlessBadAllowExitCode;
            }

            foreach (string notice in HeadlessAllowNotices(EffectiveSettings, mcpFiles))
            {
                DiagnosticLog.Info(Category, notice);
                await HeadlessNoticeLineAsync("[notice] " + notice).ConfigureAwait(false);
            }

            // A chosen Docker container (2026-10-02) takes minutes to load: each step of its switch is a notice, said once. Since 2026-10-26
            // (the review's R38) whenever Docker servers are offered: a clear before the embedded model or a server on this computer says its stops too.
            Action<string>? phase = Docker.DockerEndpoint.Chosen(EffectiveSettings) ? HeadlessDockerPhase
                : session.DockerOffered(EffectiveSettings) ? step =>
                {
                    // Only the clear's own steps: the spinner's other words (the embedded model's, "looking for…") are no Docker notice.
                    if (Docker.DockerServerText.IsClearStep(step))
                    {
                        HeadlessDockerPhase(step);
                    }
                }
                : null;
            // The profile's measured budgets and contexts (2026-12-11, plan Items #3 and #7): the screen binds its own as it binds a profile.
            if (session.Embedded is { } fitEmbedded)
            {
                fitEmbedded.FitMemory = EmbeddedLlm.EmbeddedFitMemory.Load(_settings.ProfileDirectory);
            }

            try
            {
                await session.ConnectAsync(EffectiveSettings, phase, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                // A Ctrl+C after a stop still says it (the review's R23).
                ReportHeadlessLeftover(session);
            }

            await HeadlessInfoLineAsync(session.Endpoint is null ? HeadlessNoServerLine : LlmSession.ConnectedLine(session.Endpoint)).ConfigureAwait(false);
            if (session.TakeFitNote() is { } fitNote)
            {
                // Embedded VRAM budget fit's retries (2026-12-11, Item #3): bare, as headless's notices are.
                foreach (string line in fitNote.Split('\n'))
                {
                    await HeadlessNoticeLineAsync("[notice] " + line).ConfigureAwait(false);
                }
            }
            try
            {
                await mcp.ConnectAllAsync(EffectiveSettings, null, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // The app token during the wave (or before it): the loop below ends at once, the servers marked cancelled.
            }

            if (mcp.StatusLine() is { } mcpLine)
            {
                await HeadlessInfoLineAsync(mcpLine).ConfigureAwait(false);
            }

            foreach (string warning in mcp.WarningLines())
            {
                await HeadlessInfoLineAsync(warning).ConfigureAwait(false);
            }

            var assistant = session.Assistant;
            if (start.Resume is { } resume)
            {
                session.History.Restore(resume.Messages);
                mcp.ResetPictures(resume.Messages);   // its MCP pictures' numbers go on past its own (2026-11-22, the review's #60)
                // With Session logging off the row is read, never written (2026-11-22, the review's #37): no turn, /rewind, /undo or plan save touches it.
                // A private run (2026-11-25) opens it as a private copy: no row, and none of Claude's or the advisors' saved ids.
                sessionId = HeadlessSaves ? resume.Id : null;
                claudeSessionId = HeadlessPrivate ? null : resume.Stored.ClaudeSessionId;
                claudeServerSessionId = HeadlessPrivate ? null : resume.Stored.ClaudeServerSessionId;
                advisorThreads.Restore(resume.Stored.AdvisorThreads);
                advisorThreads.RestoreSessions(HeadlessPrivate ? null : resume.Stored.AdvisorSessions);
                plan.Restore(resume.Stored.Plan);
                planState.Executing = resume.Stored.Executing is { Path.Length: > 0 } executing ? executing : null;
                if (planState.Executing is { Ralph: true } ralphPlan)
                {
                    ralphPlan.Paused = true;   // as RestorePlan: a crash mid-pass resumes with /plan ralph
                }

                resumedMark = resume.Stored.Mark;
                resumedPinnedSet = resume.Stored.PinnedSet;
                resumedPinnedPictures = resume.Stored.PinnedPictures;
                resumedMadeFiles = Files.MadeFiles.Kept(resume.Stored.MadeFiles, resume.Turns);   // as the screen's restore (#69)
            }

            // The conversation forgotten (/clear, /new, /splash, and a /bench run's clean slate since 2026-09-30): the history, the
            // usage, the session row and the Claude threads; plan mode left with its notice.
            async Task ForgetConversationAsync()
            {
                assistant?.History.Clear();
                resumedMark = null;   // the resumed row's mark, pin and made files were its own (2026-11-21)
                resumedPinnedSet = null;
                resumedPinnedPictures = null;
                resumedMadeFiles = null;
                undoNotes.Clear();   // the conversation they described is gone (2026-10-28, review P5-02)
                session.Usage.ResetConversation();
                sessionId = null;
                claudeSessionId = null;
                claudeServerSessionId = null;
                advisorThreads.Clear();
                advisorHost.Reset();
                files.ForgetSeen();
                planState.Executing = null;
                planState.Draft = null;
                if (plan.Active)
                {
                    await HeadlessNoticeLineAsync("[notice] " + Plans.PlanText.LeftOnResetNotice(plan.Path)).ConfigureAwait(false);
                    plan.Exit();
                }

                if (audit.Active)
                {
                    await HeadlessNoticeLineAsync("[notice] " + Audits.AuditText.LeftOnResetNotice(audit.Name)).ConfigureAwait(false);
                    audit.Stop();
                }

                // A Ralph loop goes with it (2026-10-18), its lock let go, its report synced (2026-11-23, review #74).
                foreach (string line in HeadlessRalphDrop(planState))
                {
                    await HeadlessNoticeLineAsync("[notice] " + line).ConfigureAwait(false);
                }
            }

            // A fresh conversation (2026-10-18, one reset since 2026-11-22, the review's #144: /plan approve --fresh kept the resumed row's mark
            // and made files): the history, the usage, the row, the Claude ids, the advisors' threads and the files seen; never plan mode, an
            // audit, the advisors' links or the plan being carried out.
            void FreshConversation()
            {
                assistant?.History.Clear();
                undoNotes.Clear();   // review P5-02, as above
                session.Usage.ResetConversation();
                sessionId = null;
                resumedMark = null;
                resumedPinnedSet = null;
                resumedPinnedPictures = null;
                resumedMadeFiles = null;
                claudeSessionId = null;
                claudeServerSessionId = null;
                advisorThreads.Clear();
                files.ForgetSeen();
            }

            // A Ralph pass's fresh conversation, then its line queued in the slot.
            void QueueRalphPass()
            {
                if (planState.TakeNext() is not { } next)
                {
                    return;
                }

                // The nudge after a pass that called no finish_step (2026-11-22) goes in the pass's own conversation.
                if (next.Fresh)
                {
                    FreshConversation();
                }

                gapTurn = next.Text;
                gapEcho = next.Echo;
                gapImages = next.Images;
            }

            // The one-shot prompt (2026-11-21, feature idea #42): its one line, then the end of input; a --prompt-file's is a message whatever it
            // starts with (messageLine skips every command check); the piped context joins the prompt's line only when that is a message.
            bool oneShot = start.Prompt is not null;
            bool promptPending = oneShot;
            bool promptUsed = false;
            PipedText? pipedLeft = start.Piped is { TotalChars: > 0 } piped ? piped : null;
            string promptWord = "";
            bool messageLine = false;
            bool lineIsPrompt = false;
            // Whether the app wrote the line's text itself (the /help words, a /plan or /code audit message): the pipe never joins it (#28).
            bool appWrote = false;
            // A session row's writes that failed (2026-11-22, the review's #125): a rise is the run's failure, said once.
            int savesSeen = sessions.SaveFailures;
            void NoteSaveFailures()
            {
                if (sessions.SaveFailures != savesSeen)
                {
                    savesSeen = sessions.SaveFailures;
                    _headlessFailures.AddRunWide(HeadlessText.TheSession, ShortWhy(HeadlessText.NotSaved(sessions.LastSaveFailure)));
                }
            }

            (SlashCommand Command, string Args) LineParse(string typed, Func<string, bool>? isCustom = null) =>
                messageLine ? (SlashCommand.None, "") : isCustom is null ? SlashCommands.Parse(typed) : SlashCommands.Parse(typed, isCustom);

            while (!cancellationToken.IsCancellationRequested)
            {
                if (pipedLeft is not null && promptUsed)
                {
                    // The prompt was a command: the piped text was read, so its producer wasn't left blocked, and is left out.
                    await HeadlessNoticeLineAsync("[notice] " + HeadlessText.PipedInputIgnored(promptWord)).ConfigureAwait(false);
                    pipedLeft = null;
                }

                messageLine = false;
                lineIsPrompt = false;
                appWrote = false;
                NoteSaveFailures();
                while (processes.TryTakeAlert(out var alert))
                {
                    await HeadlessNoticeLineAsync("[notice] " + Shell.ShellText.AlertLine(alert)).ConfigureAwait(false);
                }

                foreach (string shellNotice in TakeHeadlessShellNotices())
                {
                    await HeadlessNoticeLineAsync("[notice] " + shellNotice).ConfigureAwait(false);
                }

                // The Claude Code plan's warnings (2026-12-11, the user's ask): each once a window, reset and status.
                foreach (var limit in session.PlanLimits.TakeWarnings())
                {
                    await HeadlessNoticeLineAsync("[notice] " + Claude.ClaudeCliText.PlanWarning(limit, _time.GetUtcNow(), _time.LocalTimeZone)).ConfigureAwait(false);
                }

                await HeadlessMcpNoticesAsync(mcp).ConfigureAwait(false);
                await HeadlessPromptAsync(cancellationToken).ConfigureAwait(false);

                // A loop over (2026-11-22, the user's call): the next line starts a new session, the last pass's row saved once more first so it
                // keeps the loop's end (its last save was before the judge, with the plan still being carried out).
                if (planState.TakeFreshNext())
                {
                    if (sessionId is { } endedRow && assistant is not null && HeadlessSaves)
                    {
                        SaveHeadlessHistory(endedRow, assistant.History.Messages);
                    }

                    FreshConversation();
                }

                string? line;
                turnImages = [];
                if (gapTurn is { } pass)
                {
                    // The gap-closing loop's next pass (2026-10-13), echoed as if typed.
                    gapTurn = null;
                    turnImages = gapImages;
                    gapImages = [];
                    line = pass;
                    await HeadlessEchoAsync(gapEcho ?? pass).ConfigureAwait(false);
                    gapEcho = null;
                }
                else if (oneShot)
                {
                    line = promptPending ? start.Prompt : null;
                    lineIsPrompt = promptPending;
                    messageLine = promptPending && start.PromptIsMessage;
                    promptUsed |= promptPending;
                    promptPending = false;
                }
                else
                {
                    try
                    {
                        line = await _headlessInput.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        // Ctrl+C. The line was never going to be answered.
                        DiagnosticLog.Info(ChatScreen.AppCategory, HeadlessExitLogLine(ChatScreen.ExitByAppToken));
                        break;
                    }
                }
                HeadlessLineRead();

                if (line is null || (!messageLine && line.Trim().Equals("/exit", StringComparison.OrdinalIgnoreCase)))
                {
                    DiagnosticLog.Info(ChatScreen.AppCategory, HeadlessExitLogLine(line is null ? ChatScreen.ExitByEndOfInput : ChatScreen.ExitByCommand));
                    break;
                }

                string text = line.Trim();
                if (text.Length == 0)
                {
                    continue;
                }

                HeadlessNextLine(text, messageLine);
                if (lineIsPrompt)
                {
                    promptWord = text.Split(' ', 2)[0];
                }

                // /private (2026-11-25): the screen's command; a headless run is private from its start or not at all, never a message to the model.
                if (LineParse(text) is (SlashCommand.Private, _))
                {
                    await HeadlessLineAsync("[error] " + PrivateText.HeadlessError).ConfigureAwait(false);
                    continue;
                }

                // The picture folders' words (2026-10-18): their windows and the purge's question are the screen's.
                if (LineParse(text) is (SlashCommand.Splash, { Length: > 0 }))
                {
                    await HeadlessLineAsync("[error] " + UI.SplashCommand.NeedsScreen).ConfigureAwait(false);
                    continue;
                }

                if (LineParse(text) is (SlashCommand.Delete, _))
                {
                    // /delete (2026-12-05): nobody here to answer its question, and a destructive line never goes to the model as text.
                    await HeadlessLineAsync("[error] " + TreeText.DeleteNeedsScreen).ConfigureAwait(false);
                    continue;
                }

                if (LineParse(text) is (SlashCommand.Skills, { } skillsArgs) && skillsArgs.TrimStart().StartsWith("add", StringComparison.OrdinalIgnoreCase)
                    && (skillsArgs.TrimStart().Length == 3 || char.IsWhiteSpace(skillsArgs.TrimStart()[3])))
                {
                    // /skills add (retired 2026-12-06): the screen's usage error, never text to the model (review #38), as /delete's.
                    await HeadlessLineAsync("[error] " + Skills.SkillRecordText.SkillsUsageError).ConfigureAwait(false);
                    continue;
                }

                if (LineParse(text) is (SlashCommand.Pasted, _))
                {
                    await HeadlessLineAsync("[error] " + Images.ImageText.PastedNeedsScreen).ConfigureAwait(false);
                    continue;
                }

                if (LineParse(text) is (SlashCommand.ImgClear, _))
                {
                    await HeadlessLineAsync("[error] " + ImgClearText.NeedsScreen).ConfigureAwait(false);
                    continue;
                }

                if (LineParse(text) is (SlashCommand.Render, _))
                {
                    await HeadlessLineAsync("[error] " + Render.RenderText.CommandNeedsScreen).ConfigureAwait(false);
                    continue;
                }

                // /clear, /new and /splash are one act here — there is no screen to keep, wipe or draw a picture on — under their own lines.
                bool isClear = !messageLine && (text.Equals("/clear", StringComparison.OrdinalIgnoreCase) || text.Equals("/splash", StringComparison.OrdinalIgnoreCase));
                if (isClear || (!messageLine && text.Equals("/new", StringComparison.OrdinalIgnoreCase)))
                {
                    await ForgetConversationAsync().ConfigureAwait(false);
                    await HeadlessLineAsync(HeadlessReplyPrefix + (isClear ? "(conversation cleared)" : ChatScreen.NewConversationNotice)).ConfigureAwait(false);
                    continue;
                }

                // /claude (2026-09-27): ahead of the server check too — Claude Code is its own model; the history it joins is the session's.
                if (LineParse(text) is (SlashCommand.Claude, var claudeArgs))
                {
                    var claudeTurn = await HeadlessClaudeAsync(claude, session, claudeArgs, claudeSessionId, files.Root, cancellationToken).ConfigureAwait(false);
                    claudeSessionId = claudeTurn.SessionId;
                    if (claudeTurn.Reply is { } claudeReply && HeadlessSaves)
                    {
                        sessionId ??= sessions.Begin(Sessions.SessionText.FirstLineTitle(text), session.Endpoint?.ModelId ?? "", files.Root);
                        if (sessionId is { } claudeRow)
                        {
                            ChatScreen.StampTurn(session.History, sessions.AppendTurn(claudeRow, text, claudeReply, 0, [], [], 0, claudeTurn.Usage.Input, claudeTurn.Usage.Output, claudeTurn.Cancelled,
                                model: Sessions.SessionText.SideTurnModel(Sessions.SessionText.ClaudeSideTurn), usage: claudeTurn.Usage, cwd: files.Root));
                        }
                    }

                    if (sessionId is { } claudeSaved)
                    {
                        SaveHeadlessHistory(claudeSaved, session.History.Messages);
                    }

                    continue;
                }

                // /advisor (2026-10-10): ahead of the server check too — an advisor on its own URL needs none of this run's.
                if (LineParse(text) is (SlashCommand.Advisor, var advisorArgs))
                {
                    if (await HeadlessAdvisorAsync(neonAdvisor, session, advisorArgs, cancellationToken).ConfigureAwait(false) is { } advisorReply && HeadlessSaves)
                    {
                        sessionId ??= sessions.Begin(Sessions.SessionText.FirstLineTitle(text), session.Endpoint?.ModelId ?? "", files.Root);
                        if (sessionId is { } advisorRow)
                        {
                            // The stamp names the advisor that answered (2026-11-27, the last-3 review's #35), as the screen's, not a second Find.
                            ChatScreen.StampTurn(session.History, sessions.AppendTurn(advisorRow, text, advisorReply.Answer, 0, [], [], 0, 0, 0, false, model: Sessions.SessionText.SideTurnModel(Sessions.SessionText.AdvisorSideTurn, advisorReply.Advisor.Profile), cwd: files.Root));
                            SaveHeadlessHistory(advisorRow, session.History.Messages);
                        }
                    }

                    continue;
                }

                // /rewind [n] (2026-09-30): ahead of the server check too, since cutting the history needs no LLM. There is no
                // picker and no input row, so it goes n messages back at once (1 by default) and prints the dropped message.
                if (LineParse(text) is (SlashCommand.Rewind, var rewindArgs))
                {
                    var held = ConversationRewind.Turns(session.History.Messages);
                    if (held.Count == 0)
                    {
                        await HeadlessLineAsync(HeadlessReplyPrefix + RewindText.NothingNotice).ConfigureAwait(false);
                        continue;
                    }

                    if (RewindText.ParseArgs(rewindArgs) is not { Count: var back } rewindParsed || back > held.Count)
                    {
                        await HeadlessLineAsync("[error] " + RewindText.UsageError(held.Count)).ConfigureAwait(false);
                        continue;
                    }

                    var picked = held[^back];
                    // /rewind [n] files (2026-10-28, the checkpoints plan): the dropped turns' files put back first, conflicts skipped and printed.
                    var (go, report, rewindPlan) = await HeadlessRewindFilesAsync(ConversationRewind.Preview(session.History.Messages, picked.Start), rewindParsed.Files, files, images, cancellationToken).ConfigureAwait(false);
                    if (!go)
                    {
                        continue;
                    }

                    var (cut, _) = ConversationRewind.Apply(session.History, picked, sessionId is null ? null : sessions, sessionId);
                    undoNotes.Prune(session.History.Messages);
                    // The made files of the turns that went go with them, as the screen's rewind (2026-11-22, the review's #69).
                    resumedMadeFiles = Files.MadeFiles.Kept(resumedMadeFiles, session.History.Messages.Select(ConversationHistory.TurnOrdinal).Max() ?? 0);
                    claudeServerSessionId = null;
                    if (cut.HadClaude)
                    {
                        claudeSessionId = null;
                    }

                    if (cut.HadAdvisors)
                    {
                        advisorThreads.Clear();
                    }

                    session.Usage.ForgetContext();
                    DiagnosticLog.Info(ChatScreen.AppCategory, RewindText.RewoundLogLine(cut.Turns, picked.Number));
                    if (sessionId is { } rewound)
                    {
                        SaveHeadlessHistory(rewound, session.History.Messages);
                    }

                    await HeadlessLineAsync(HeadlessReplyPrefix + RewindText.RewoundNotice(cut.Turns, picked.Text)).ConfigureAwait(false);
                    if (report is not null)
                    {
                        await HeadlessRestoreLinesAsync(report, files.Root).ConfigureAwait(false);
                    }

                    var staying = report is null || rewindPlan is null ? cut.ChangingTools : RewindText.StayingAfterFiles(cut.ChangingTools, CheckpointTurns.AllBack(rewindPlan, report));
                    if (staying.Count > 0)
                    {
                        await HeadlessNoticeLineAsync("[notice] " + RewindText.ChangesStayWarning(staying)).ConfigureAwait(false);
                    }

                    await HeadlessNoticeLineAsync("[notice] " + RewindText.HeadlessLineNotice(picked.Text)).ConfigureAwait(false);
                    continue;
                }

                // /undo [n] and /undo purge [all] (2026-10-28, the checkpoints plan): nothing asks headless, so conflicts are skipped and the
                // purges run as typed.
                if (LineParse(text) is (SlashCommand.Undo, var undoArgs))
                {
                    if (UndoText.Parse(undoArgs) is not { } undo)
                    {
                        await HeadlessLineAsync("[error] " + UndoText.UsageError).ConfigureAwait(false);
                        continue;
                    }

                    if (undo.Purge)
                    {
                        await HeadlessPurgeCheckpointsAsync(undo.All, files, cancellationToken).ConfigureAwait(false);
                        continue;
                    }

                    if (await HeadlessUndoAsync(session.History.Messages, undo.Count, files, images, undoNotes, cancellationToken).ConfigureAwait(false) && sessionId is { } undid)
                    {
                        SaveHeadlessHistory(undid, session.History.Messages);
                    }

                    continue;
                }

                // /ha (2026-09-28): ahead of the server check too — the house needs no LLM.
                if (LineParse(text) is (SlashCommand.HomeAssistant, var haArgs))
                {
                    // /ha stills (2026-10-27): its windows and the purge's question are the screen's, as /pasted's are.
                    if (HomeAssistant.HaStillsCommand.TryParse(haArgs, out _))
                    {
                        await HeadlessLineAsync("[error] " + HomeAssistant.HaText.StillsNeedsScreen).ConfigureAwait(false);
                        continue;
                    }

                    var haResult = await HomeAssistant.HaCommand.RunAsync(ha, haArgs, cancellationToken, camera: haCamera).ConfigureAwait(false);
                    foreach (string haLine in haResult.Lines)
                    {
                        await HeadlessLineAsync((haResult.Failed ? "[error] " : "") + haLine).ConfigureAwait(false);
                    }

                    continue;
                }

                // /browser (2026-10-13): the Browser window is the screen's; headless says so, ahead of the server check. The saved links
                // (later that day) need no window: save <url>, list, list --clear (at once) and unsave work here (BrowserCommand.Headless).
                if (LineParse(text) is (SlashCommand.Browser, var browserArgs))
                {
                    foreach (string browserRow in BrowserCommand.Headless(new Viewer.BrowserLinks(_settings.ProfileDirectory, _time), browserArgs))
                    {
                        await HeadlessLineAsync(browserRow.StartsWith("Error: ", StringComparison.Ordinal) ? "[error] " + browserRow["Error: ".Length..] : browserRow).ConfigureAwait(false);
                    }

                    continue;
                }

                // /prompts (2026-10-13): the saved prompts, ahead of the server check so the model never gets the line. No pane and no
                // draft line here: the list and a prompt are printed, save, remove and list --clear (at once) work (PromptsCommand.Headless).
                if (LineParse(text) is (SlashCommand.Prompts, var promptsArgs))
                {
                    foreach (string promptsRow in PromptsCommand.Headless(new Prompts.SavedPrompts(_settings.ProfileDirectory, _time), promptsArgs))
                    {
                        await HeadlessLineAsync(promptsRow.StartsWith("Error: ", StringComparison.Ordinal) ? "[error] " + promptsRow["Error: ".Length..] : promptsRow).ConfigureAwait(false);
                    }

                    continue;
                }

                // /favorites (2026-11-29, gap review G8, G29): the list prints; every other form is an [error] naming the screen, never a message.
                if (LineParse(text) is (SlashCommand.Favorites, var favoritesArgs))
                {
                    foreach (string favoritesRow in Favorites.FavoritesCommand.Headless(HeadlessFavorites().Snapshot(), favoritesArgs))
                    {
                        await HeadlessLineAsync(favoritesRow.StartsWith("Error: ", StringComparison.Ordinal) ? "[error] " + favoritesRow["Error: ".Length..] : favoritesRow).ConfigureAwait(false);
                    }

                    continue;
                }

                // /camera (2026-10-02): ahead of the server check too; headless lists the cameras and nothing else.
                if (LineParse(text) is (SlashCommand.Camera, var cameraArgs))
                {
                    if (Camera.CameraCommand.Parse(cameraArgs).Verb != Camera.CameraVerb.List)
                    {
                        await HeadlessLineAsync("[error] " + Camera.CameraText.NeedsScreen).ConfigureAwait(false);
                        continue;
                    }

                    foreach (var (cameraLine, cameraError) in await Camera.CameraCommand.ListAsync(camera, EffectiveSettings.CameraDevice, cancellationToken).ConfigureAwait(false))
                    {
                        await HeadlessLineAsync((cameraError ? "[error] " : "") + cameraLine).ConfigureAwait(false);
                    }

                    continue;
                }

                // /screen (2026-10-04): the camera's shape; headless lists the targets and captures nothing (a screenshot goes on a line).
                if (LineParse(text) is (SlashCommand.Screen, var screenArgs))
                {
                    if (!string.Equals(screenArgs.Trim(), "list", StringComparison.OrdinalIgnoreCase))
                    {
                        await HeadlessLineAsync("[error] " + Screen.ScreenText.NeedsScreen).ConfigureAwait(false);
                        continue;
                    }

                    if (_screenSystem is not { } screenSystem)
                    {
                        await HeadlessLineAsync("[error] " + Screen.ScreenText.Unsupported).ConfigureAwait(false);
                        continue;
                    }

                    IReadOnlyList<string> screenLines;
                    try
                    {
                        screenLines = Screen.ScreenCapture.Listing(screenSystem);
                    }
                    catch (Screen.ScreenException e)
                    {
                        screenLines = ["[error] " + e.Message];
                    }

                    foreach (string screenLine in screenLines)
                    {
                        await HeadlessLineAsync(screenLine).ConfigureAwait(false);
                    }

                    continue;
                }

                // /video (2026-11-12): every form wants the video window, which headless has none of.
                if (LineParse(text) is (SlashCommand.Video, _))
                {
                    await HeadlessLineAsync("[error] " + Viewer.VideoText.NeedsScreen).ConfigureAwait(false);
                    continue;
                }

                // /youtube (2026-10-05): a search lists what it finds, ahead of the server check (the API needs no LLM); the saved
                // videos (2026-10-07) are listed, saved by id or link and taken off; a named playlist's entries are listed (2026-10-08);
                // every other verb wants the video window, which headless has none of.
                if (LineParse(text) is (SlashCommand.YouTube, var youTubeArgs))
                {
                    var youTubeLine = YouTube.YouTubeCommand.Parse(youTubeArgs);
                    if (youTubeLine.Verb is YouTube.YouTubeVerb.Save or YouTube.YouTubeVerb.Unsave or YouTube.YouTubeVerb.Saved or YouTube.YouTubeVerb.ClearSaved)
                    {
                        foreach (string savedRow in await HeadlessSavedVideosAsync(youTubeLine, cancellationToken).ConfigureAwait(false))
                        {
                            await HeadlessLineAsync(savedRow.StartsWith("Error: ", StringComparison.Ordinal) ? "[error] " + savedRow["Error: ".Length..] : savedRow).ConfigureAwait(false);
                        }

                        continue;
                    }

                    if (youTubeLine.Verb is not (YouTube.YouTubeVerb.Search or YouTube.YouTubeVerb.Playlist) || youTubeLine is { Verb: YouTube.YouTubeVerb.Playlist, PlaylistId: null })
                    {
                        await HeadlessLineAsync("[error] " + (youTubeLine.Error ?? (youTubeLine.Verb == YouTube.YouTubeVerb.Playlist ? YouTube.YouTubeText.NoPlaylistNamed["Error: ".Length..] : YouTube.YouTubeText.NeedsScreen))).ConfigureAwait(false);
                        continue;
                    }

                    // Only the playlist listing needs the key (2026-12-07: the search reads YouTube's page without one).
                    string? youTubeKey = YouTube.YouTubeDataApi.Key(EffectiveSettings);
                    if (youTubeKey is null && youTubeLine.Verb == YouTube.YouTubeVerb.Playlist)
                    {
                        await HeadlessLineAsync("[error] " + YouTube.YouTubeText.NoKeyForPlaylist).ConfigureAwait(false);
                        continue;
                    }

                    string youTubeText = await HeadlessYouTubeAsync(youTubeLine, youTubeKey, cancellationToken).ConfigureAwait(false);
                    foreach (string youTubeRow in youTubeText.Split('\n'))
                    {
                        await HeadlessLineAsync(youTubeRow.StartsWith("Error: ", StringComparison.Ordinal) ? "[error] " + youTubeRow["Error: ".Length..] : youTubeRow).ConfigureAwait(false);
                    }

                    continue;
                }

                // /shopping (2026-10-11): ahead of the server check too — the list needs no LLM. No pane: the bare word prints the list,
                // and a typed clear all or store remove is the act (headless /youtube list --clear's rule); print through /print's service.
                if (LineParse(text) is (SlashCommand.Shopping, var shoppingArgs))
                {
                    Func<string, string, CancellationToken, Task<string>>? shoppingPrint = Printing.PrintText.Supported ? (markdown, title, token) => print.RunAsync(new Printing.PrintRequest(null, Markdown: markdown, Title: title), token) : null;
                    foreach (string shoppingRow in await Shopping.ShoppingCommandRunner.RunAsync(shopping, Shopping.ShoppingCommand.Parse(shoppingArgs), files, confirm: null, shoppingPrint, cancellationToken, shoppingReference, _time).ConfigureAwait(false))
                    {
                        await HeadlessLineAsync(shoppingRow.StartsWith("Error: ", StringComparison.Ordinal) ? "[error] " + shoppingRow["Error: ".Length..] : shoppingRow).ConfigureAwait(false);
                    }

                    continue;
                }

                // /avatar (2026-10-10): ahead of the server check too — the profile's face needs no LLM; no picker here.
                if (LineParse(text) is (SlashCommand.Avatar, var avatarArgs))
                {
                    await HeadlessLineAsync(HeadlessAvatar(avatarArgs)).ConfigureAwait(false);
                    continue;
                }

                // /webui (2026-10-14): the Web UI is the screen's alone in this version.
                if (LineParse(text) is (SlashCommand.WebUi, _))
                {
                    await HeadlessLineAsync("[error] " + WebUi.WebUiText.NotHeadlessError).ConfigureAwait(false);
                    continue;
                }

                // /tangent (2026-12-20): headless keeps one conversation.
                if (LineParse(text) is (SlashCommand.Tangent, _))
                {
                    await HeadlessLineAsync("[error] " + TangentText.NotHeadlessError).ConfigureAwait(false);
                    continue;
                }

                // /midi (2026-11-12, the MIDI plan): nothing is listened to headless.
                if (LineParse(text) is (SlashCommand.Midi, _))
                {
                    await HeadlessLineAsync("[error] " + Midi.MidiText.NotHeadlessError).ConfigureAwait(false);
                    continue;
                }

                // /downloads (2026-12-07): the list as lines, clear its act; needs no LLM.
                if (LineParse(text) is (SlashCommand.Downloads, var downloadArgs))
                {
                    foreach (string downloadLine in Downloads.DownloadText.Headless(downloadArgs, Downloads.DownloadRegistry.Current))
                    {
                        await HeadlessLineAsync(downloadLine).ConfigureAwait(false);
                    }

                    continue;
                }

                // /hf (2026-12-05, the Hugging Face plan): the pane is the screen's; the hf_* tools work here.
                if (LineParse(text) is (SlashCommand.HuggingFace, _))
                {
                    await HeadlessLineAsync("[error] " + HuggingFace.HfText.NotHeadlessError).ConfigureAwait(false);
                    continue;
                }

                // /catalog (2026-12-23): a list of the screen's, as /hf's.
                if (LineParse(text) is (SlashCommand.Catalog, _))
                {
                    await HeadlessLineAsync("[error] " + EmbeddedLlm.EmbeddedLlmText.CatalogNotHeadlessError).ConfigureAwait(false);
                    continue;
                }

                // /code init (2026-11-23, the user's call): interactive only, or it went to the model as text.
                if (LineParse(text) is (SlashCommand.ProjectInit, _))
                {
                    await HeadlessLineAsync("[error] " + ProjectInit.ProjectInitText.NotHeadlessError).ConfigureAwait(false);
                    continue;
                }

                // /vault init (2026-12-18): it asks before it writes too.
                if (LineParse(text) is (SlashCommand.VaultInit, _))
                {
                    await HeadlessLineAsync("[error] " + Obsidian.ObsidianText.InitNotHeadlessError).ConfigureAwait(false);
                    continue;
                }

                // /update (2026-11-04, review P5-12): the screen's alone too, or it went to the server check and then the model as text.
                if (LineParse(text) is (SlashCommand.Update, _))
                {
                    await HeadlessLineAsync("[error] " + Updates.UpdateText.NotHeadless).ConfigureAwait(false);
                    continue;
                }

                // /eventlog (2026-10-15): ahead of the server check too — the logs need no LLM; the rows as lines.
                if (LineParse(text) is (SlashCommand.EventLog, var eventLogArgs))
                {
                    var eventLogResult = _unifiedLog is not null   // a Mac's logs (2026-10-18, the Mac event-log plan's phase 4)
                        ? await EventLog.MacLogCommand.RunAsync(macLog, eventLogArgs, ChatScreen.EventLogLimit(EffectiveSettings), ChatScreen.EventLogScanLimit(EffectiveSettings), cancellationToken).ConfigureAwait(false)
                        : await EventLog.EventLogCommand.RunAsync(eventLog, eventLogArgs, ChatScreen.EventLogLimit(EffectiveSettings), ChatScreen.EventLogScanLimit(EffectiveSettings), cancellationToken).ConfigureAwait(false);   // clamped as the screen's (2026-10-20, the code review)
                    foreach (string eventLogLine in eventLogResult.Lines)
                    {
                        await HeadlessLineAsync((eventLogResult.Failed ? "[error] " : "") + eventLogLine).ConfigureAwait(false);
                    }

                    continue;
                }

                // /monitors (2026-10-23, the monitors plan): ahead of the server check too — no LLM needed; list and the changes, unasked.
                if (LineParse(text) is (SlashCommand.Monitor, var monitorArgs))
                {
                    var (monitorLines, monitorFailed) = await MonitorLinesAsync(monitorActions, EffectiveSettings, monitorArgs, change => _settings.Update(change), cancellationToken).ConfigureAwait(false);
                    foreach (string monitorLine in monitorLines)
                    {
                        await HeadlessLineAsync((monitorFailed ? "[error] " : "") + monitorLine).ConfigureAwait(false);
                    }

                    continue;
                }

                // The admin families' commands (2026-10-15, the admin-tools plan): ahead of the server check too — none needs an LLM; the lines printed.
                if (LineParse(text) is (var adminCommand and (SlashCommand.Net or SlashCommand.Services or SlashCommand.Tasks or SlashCommand.Ad), var adminArgs))
                {
                    var (adminLines, adminFailed) = adminCommand switch
                    {
                        SlashCommand.Net => await NetLinesAsync(network, adminArgs, cancellationToken).ConfigureAwait(false),
                        SlashCommand.Services => await ServiceLinesAsync(services, adminArgs, cancellationToken).ConfigureAwait(false),
                        SlashCommand.Tasks => await TaskLinesAsync(tasks, adminArgs, cancellationToken).ConfigureAwait(false),
                        _ => await AdLinesAsync(directory, adminArgs, files, cancellationToken).ConfigureAwait(false),
                    };
                    foreach (string adminLine in adminLines)
                    {
                        await HeadlessLineAsync((adminFailed ? "[error] " : "") + adminLine).ConfigureAwait(false);
                    }

                    continue;
                }

                // /docker (2026-10-02): ahead of the server check too — the engine needs no LLM; the bare word lists.
                if (LineParse(text) is (SlashCommand.Docker, var dockerArgs))
                {
                    var dockerResult = await Docker.DockerCommand.RunAsync(docker, dockerArgs, cancellationToken).ConfigureAwait(false);
                    foreach (string dockerLine in dockerResult.Lines)
                    {
                        await HeadlessLineAsync((dockerResult.Failed ? "[error] " : "") + dockerLine).ConfigureAwait(false);
                    }

                    continue;
                }

                // /print (2026-09-28): ahead of the server check too — only /print reply needs a reply to print.
                if (LineParse(text) is (SlashCommand.Print, var printArgs))
                {
                    // The TUI's answer where nothing prints (2026-10-07 for a Mac, the docs pass; a Mac prints since 2026-10-08).
                    if (!Printing.PrintText.Supported)
                    {
                        await HeadlessLineAsync("[error] " + Printing.PrintText.NotHere).ConfigureAwait(false);
                        continue;
                    }

                    var printResult = await Printing.PrintCommand.RunAsync(print, printArgs, () => LastReplyText(assistant?.History.Messages), cancellationToken).ConfigureAwait(false);
                    foreach (string printLine in printResult.Lines)
                    {
                        await HeadlessLineAsync((printResult.Failed ? "[error] " : "") + printLine).ConfigureAwait(false);
                    }

                    continue;
                }

                // /pdf (2026-10-03): ahead of the server check too — only /pdf reply needs a reply. Its edits too (2026-10-14).
                if (LineParse(text) is (SlashCommand.Pdf, var pdfArgs))
                {
                    string pdfResult = await Pdf.PdfCommand.RunAsync(pdf, pdfArgs, () => LastReplyText(assistant?.History.Messages), cancellationToken, pdfEditing).ConfigureAwait(false);
                    await HeadlessLineAsync((pdfResult.StartsWith("Error:", StringComparison.Ordinal) ? "[error] " : "") + pdfResult).ConfigureAwait(false);
                    continue;
                }

                // /settings export|import (2026-11-13, settings transfer): ahead of the server check, as /pdf; every other /settings still goes to the model.
                if (LineParse(text) is (SlashCommand.Settings, var settingsArgs) && SettingsTransferCommand.Parse(settingsArgs) is { } transfer)
                {
                    foreach (var transferLine in await RunSettingsTransferAsync(transfer.Verb, transfer.Path, cancellationToken).ConfigureAwait(false))
                    {
                        await HeadlessNoticeLineAsync(transferLine).ConfigureAwait(false);
                    }

                    continue;
                }

                // /docx (2026-10-29, the Office writing plan): ahead of the server check like /pdf — only /docx reply needs a reply.
                if (LineParse(text) is (SlashCommand.Docx, var docxArgs))
                {
                    string docxResult = await Office.DocxCommand.RunAsync(docx, docxArgs, () => LastReplyText(assistant?.History.Messages), cancellationToken).ConfigureAwait(false);
                    await HeadlessLineAsync((docxResult.StartsWith("Error:", StringComparison.Ordinal) ? "[error] " : "") + docxResult).ConfigureAwait(false);
                    continue;
                }

                // /sessions export (2026-10-30, review F60): the screen's alone, so an [error] line rather than a message to the model. A bare
                // /sessions still goes on as the text it is (HEADLESS.md).
                if (LineParse(text) is (SlashCommand.Session, var sessionsArgs)
                    && sessionsArgs.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries) is [var sessionsVerb, ..]
                    && sessionsVerb.Equals(ChatScreen.SessionExportWord, StringComparison.OrdinalIgnoreCase))
                {
                    await HeadlessLineAsync("[error] " + Sessions.SessionText.ExportScreenOnlyError("/sessions " + ChatScreen.SessionExportWord)).ConfigureAwait(false);
                    continue;
                }

                // /export (2026-12-23): the same export under a shorter word.
                if (LineParse(text) is (SlashCommand.Export, _))
                {
                    await HeadlessLineAsync("[error] " + Sessions.SessionText.ExportScreenOnlyError(SlashCommands.ExportWord)).ConfigureAwait(false);
                    continue;
                }

                // /bench (2026-09-28): ahead of the server check, since the listing needs no LLM; a run refuses without one.
                if (LineParse(text) is (SlashCommand.Bench, var testArgs))
                {
                    await HeadlessBenchAsync(session, testArgs, files, ForgetConversationAsync, cancellationToken).ConfigureAwait(false);
                    assistant = session.Assistant;   // /bench missing connected others, then the run's own again (2026-12-28)
                    continue;
                }

                // /shell (2026-12-01, the plan's headless pass): doctor, check and env print their reports; the forms that open or ask need the screen,
                // and the setting forms name the variable to start with instead. Ahead of the server check: none needs the LLM.
                if (LineParse(text) is (SlashCommand.Shell, var shellArgs))
                {
                    var shellInputs = new ShellReportInputs(EffectiveSettings, Shell.ShellHost.Here, files, interpreters, runner, _shellContainer, _settings.ProfileDirectory, gate) { Preparing = HeadlessPreparing };
                    foreach (string shellLine in await HeadlessShellLinesAsync(shellArgs, shellInputs, cancellationToken).ConfigureAwait(false))
                    {
                        await HeadlessNoticeLineAsync(shellLine).ConfigureAwait(false);
                    }

                    continue;
                }

                // A custom command (2026-10-30, the custom commands plan), ahead of /help <words> and the server check: expanded, its notice,
                // then a message from here on — customSent skips the command checks below, so a body starting /plan never runs as /plan.
                // The turn's message carries what was typed or that the app wrote it (2026-10-31, review P1-5/P8-1, Llm.TurnMark).
                string? customTitle = null;
                bool customSent = messageLine;
                Llm.TurnMark? turnMark = null;
                if (LineParse(text, customCommands.Knows) is (SlashCommand.Custom, _))
                {
                    // Found and expanded as the screen does (2026-10-31, review P1-11: a file gone since the parse is NotFound).
                    var run = CustomCommandsCommand.Resolve(customCommands, text);
                    if (run is not { Command: { } custom, Prompt: { } prompt })
                    {
                        await HeadlessLineAsync("[error] " + run.Error).ConfigureAwait(false);
                        continue;
                    }

                    if (assistant is not null)
                    {
                        await HeadlessNoticeLineAsync("[notice] " + CustomCommandText.SentNotice(custom)).ConfigureAwait(false);
                        DiagnosticLog.Debug(CustomCommandCatalog.Category, CustomCommandText.RunLogLine(custom, prompt.Length));
                    }

                    customTitle = text.Trim();
                    turnMark = Llm.TurnMark.TypedAs(customTitle, prompt);
                    text = prompt;
                    customSent = true;
                }

                // /commands (2026-10-30): the list as notices, new and save write the file and print its path (no editor here); no LLM needed.
                if (!customSent && LineParse(text) is (SlashCommand.Commands, var commandsArgs))
                {
                    var commandsLine = CustomCommandsCommand.Parse(commandsArgs);
                    switch (commandsLine.Verb)
                    {
                        case CustomCommandsVerb.Pane:
                            foreach (string listed in CustomCommandText.Lines(customCommands.Scan()))
                            {
                                await HeadlessNoticeLineAsync("[notice] " + listed).ConfigureAwait(false);
                            }

                            break;
                        case CustomCommandsVerb.New:
                        {
                            var (answer, path) = CustomCommandsCommand.Create(customCommands.Roots, commandsLine);
                            customCommands.Invalidate();   // read afresh at the next line (2026-10-31, review P3-8)
                            await HeadlessLineAsync((path is null ? "[error] " : "[notice] ") + answer).ConfigureAwait(false);
                            break;
                        }

                        case CustomCommandsVerb.Save:
                        {
                            var (answer, failed) = CustomCommandsCommand.Save(customCommands.Roots, commandsLine, assistant?.History.Messages ?? []);
                            customCommands.Invalidate();
                            await HeadlessLineAsync((failed ? "[error] " : "[notice] ") + answer).ConfigureAwait(false);
                            break;
                        }

                        default:
                            await HeadlessLineAsync("[error] " + (commandsLine.Error ?? CustomCommandText.Usage)).ConfigureAwait(false);
                            break;
                    }

                    continue;
                }

                // /help <your command> (2026-10-30): its card from the scan, no model asked, as the screen's; plain text here (2026-10-31, review
                // P3-6: the screen's is Markdown), and a Skipped file's card too (review P4-6).
                if (!customSent && LineParse(text) is (SlashCommand.Help, { Length: > 0 } cardWords)
                    && CustomCommandsCommand.HelpCard(customCommands.Recent(), cardWords) is { } card)
                {
                    await HeadlessLineAsync(HeadlessReplyPrefix + CustomCommandText.Card(card, markdown: false)).ConfigureAwait(false);
                    continue;
                }

                // /help <words> (2026-10-14), as the screen does: the model looks the words up with neon_help, or with no model (or the
                // tool off) the manual answers itself, ahead of the server check. A bare /help still goes on as the text it is.
                if (!customSent && LineParse(text) is (SlashCommand.Help, { Length: > 0 } helpWords))
                {
                    if (assistant is not null && ChatScreen.HelpLookupOffered(EffectiveSettings.LlmOfferTools, ChatScreen.HelpOffered(EffectiveSettings), ToolsText.DisabledSet(EffectiveSettings.ToolsDisabled)))
                    {
                        text = Help.HelpText.AskPrompt(helpWords);
                        turnMark = Llm.TurnMark.App;
                        appWrote = true;
                    }
                    else
                    {
                        if (assistant is not null)
                        {
                            await HeadlessNoticeLineAsync("[notice] " + Help.HelpText.NotAskedNotice).ConfigureAwait(false);
                        }

                        await HeadlessLineAsync(HeadlessReplyPrefix + Help.NeonHelp.Answer(helpWords, live: HeadlessLive)).ConfigureAwait(false);
                        continue;
                    }
                }

                if (assistant is null)
                {
                    pipedLeft = null;   // no turn to take it, and the line was no command (2026-11-22, the review's #11)
                    await HeadlessLineAsync(HeadlessReplyPrefix + HeadlessNoAssistantReply).ConfigureAwait(false);
                    continue;
                }

                var (command, args) = customSent ? (SlashCommand.None, "") : LineParse(text);
                if (command == SlashCommand.Compact && CompactArgs.Parse(args) is not CompactArgs.Run)
                {
                    // auto and a form /compact doesn't take (2026-12-09, Item #22): never read as a focus to compact with.
                    string error = CompactArgs.Parse(args) switch
                    {
                        CompactArgs.AutoSet => CompactionText.HeadlessAutoError,
                        CompactArgs.AutoLand => CompactionText.HeadlessAutoLandError,
                        CompactArgs.Usage usage => usage.Message,
                        _ => CompactionText.CompactUsage,
                    };
                    if (CompactArgs.Parse(args) is CompactArgs.Usage)
                    {
                        HeadlessFail("/compact", error);   // a wrong form is a failed line, as a failed compact is; the screen-only forms are said, as /shell's are
                    }

                    await HeadlessLineAsync("[error] " + error).ConfigureAwait(false);
                    continue;
                }

                if (command == SlashCommand.Compact)
                {
                    var (outcome, details) = await CompactHeadlessAsync(session, assistant, ((CompactArgs.Run)CompactArgs.Parse(args)).Focus, autoPercent: null, cancellationToken).ConfigureAwait(false);
                    if (outcome.StartsWith(CompactionText.FailedPrefix, StringComparison.Ordinal))
                    {
                        HeadlessFail("/compact", outcome[CompactionText.FailedPrefix.Length..]);
                    }

                    await HeadlessLineAsync(HeadlessReplyPrefix + outcome).ConfigureAwait(false);
                    foreach (string detail in details)
                    {
                        await HeadlessNoticeLineAsync("[notice] " + detail).ConfigureAwait(false);
                    }

                    continue;
                }

                if (command == SlashCommand.Plan)
                {
                    // /plan headless (2026-09-26): the screen's words, the approval typed; a line that starts a turn comes back as its text.
                    if (await HeadlessPlanAsync(plan, planState, files, args, FreshConversation, () => HeadlessPlanMeter(session), cancellationToken).ConfigureAwait(false) is not { } planned)
                    {
                        if (sessionId is { } planSession)
                        {
                            SaveHeadlessHistory(planSession, assistant.History.Messages);
                        }

                        // A Ralph loop begun (2026-10-18): its first pass in the slot.
                        QueueRalphPass();
                        continue;
                    }

                    text = planned;
                    appWrote = true;
                    planState.RevisionShown = plan.Revision;
                    // A fresh approve's reference pictures (2026-10-18): the new conversation has nothing of the planning.
                    turnImages = planState.TakeImages();
                }

                if (command == SlashCommand.CodeAudit)
                {
                    // /code audit headless (2026-10-18): the screen's words; a pass (or fix's plan mode) comes back as the turn's text.
                    if (await HeadlessAuditAsync(audit, plan, planState, files, git, args, () => HeadlessPlanMeter(session), cancellationToken).ConfigureAwait(false) is not { } audited)
                    {
                        continue;
                    }

                    // A started audit, new or resumed, runs in a new session (2026-11-22, the user's call).
                    if (planState.TakeFreshNext())
                    {
                        FreshConversation();
                    }

                    text = audited;
                    appWrote = true;
                    planState.RevisionShown = plan.Revision;
                }

                // As the screen does before a message: the last reply's context past the LLM auto compact (%) share compacts first.
                int share = Settings.AutoCompactShare.Resolve(EffectiveSettings.LlmAutoCompactPercent);   // clamped when read (2026-12-09)
                assistant.History.MaxTurns = ChatScreen.TurnCapFor(EffectiveSettings, session.ContextLength);
                // Room for the next reply too (2026-10-18): the largest so far, or the plan file's size while planning.
                if (!Claude.ClaudeCliEndpoint.IsClaudeCli(session.Endpoint?.BaseUrl) && ConversationCompactor.ShouldAutoCompact(session.Usage.LastRequest, session.ContextLength, share, Math.Max(assistant.History.LargestReplyTokens, ChatScreen.PlanReplyFloor(plan, files))))
                {
                    int percent = UsageText.Percent(session.Usage.LastRequest.Total, session.ContextLength) ?? share;
                    var (outcome, details) = await CompactHeadlessAsync(session, assistant, null, percent, cancellationToken).ConfigureAwait(false);
                    if (outcome != CompactionText.NothingToCompact)
                    {
                        await HeadlessNoticeLineAsync("[notice] " + outcome).ConfigureAwait(false);
                        foreach (string detail in details)
                        {
                            await HeadlessNoticeLineAsync("[notice] " + detail).ConfigureAwait(false);
                        }
                    }
                }

                // The piped context joins the prompt's line whenever it reaches the model as text (2026-11-22, the review's #28): any line the app
                // didn't write itself, an unknown /word or a path included. After compaction, so the cut weighs what the window has left (#127), and
                // before /plan chat notes the requirement (#46). The row, its title and the checkpoint keep the prompt alone (#106).
                if (lineIsPrompt && !appWrote && !customSent)
                {
                    text = line.TrimEnd();   // the prompt as given, its indentation kept; the trimmed copy was for the commands (#143)
                }

                string rowText = text;
                if (pipedLeft is not null && lineIsPrompt && !appWrote)
                {
                    long? room = session.ContextLength?.Tokens is > 0 and { } window
                        ? Math.Max(0L, window - ConversationCompactor.Estimate(assistant.History.Messages, assistant.History.Messages.Count).Total)
                        : null;
                    var (withPiped, cutNotice) = HeadlessWithPiped(text, pipedLeft, room);
                    text = withPiped;
                    pipedLeft = null;
                    if (cutNotice is not null)
                    {
                        await HeadlessNoticeLineAsync("[notice] " + cutNotice).ConfigureAwait(false);
                    }
                }

                // /plan chat (2026-10-17): the first message's text becomes the requirement, labeled as the opening, before the turn is built.
                if (plan.Active)
                {
                    plan.NoteMessage(text);
                }

                // Per turn, as the screen does: a memory saved in this turn is in the next one's prompt; a fresh network scan budget too (2026-10-15).
                // A gap pass here never asks (2026-10-21): headless never offers ask_user, so the pass gets the open-question wording whatever
                // Plans › Gap review › Ask user says.
                if (planState.Ralph is not { } budgetRun)
                {
                    networkBudget.Reset();
                    networkBudgetRun = null;
                }
                else if (!ReferenceEquals(budgetRun, networkBudgetRun))
                {
                    // A Ralph run holds one budget for all its passes (DA8), as the screen's.
                    networkBudget.Reset(run: true);
                    networkBudgetRun = budgetRun;
                }

                var turnInputs = HeadlessInputs();
                // What the turn was made of (2026-10-10): kept, so an advisor is offered this turn's read-only tools.
                lastInputs = turnInputs;
                ChatScreen.PrepareTurn(assistant, turnInputs, memory, persona, operata, vocalia, speechOutput: false, EffectiveSettings.LlmMaxToolIterations, ChatScreen.ContextGuardFor(EffectiveSettings, session.ContextLength, replyFloor: ChatScreen.PlanReplyFloor(plan, files)), skills with { Enabled = EffectiveSettings.AgentSkills, External = EffectiveSettings.AgentSkills && EffectiveSettings.ExternalSkills, ProjectFile = EffectiveSettings.ProjectFile, ProjectSource = HeadlessProjectSource() }, markdown: false, processes, EffectiveSettings.LlmPreserveThinking, session.ResolveSampling(EffectiveSettings));
                assistant.SetWire(session.Endpoint?.BaseUrl, session.Endpoint?.ModelId);
                if (Diagnostics.PrivateMode.Active && Llm.Gemini.GeminiApi.IsGeminiApi(session.Endpoint?.BaseUrl) && !_geminiPrivateSaid)
                {
                    // Once a private run (2026-12-11, the hosted-providers plan's section 9a): Google still gets the messages.
                    _geminiPrivateSaid = true;
                    await HeadlessNoticeLineAsync("[notice] " + Llm.Gemini.GeminiApiText.PrivateNotice).ConfigureAwait(false);
                }
                // An MCP result's pictures to a model that can't see them (2026-11-21, feature idea #31), as the screen does.
                assistant.ToolPicturesUnseen = ChatScreen.UnseenMcpPictures(session.SeesPictures, assistant.Tools);
                assistant.PictureBudget = new PictureBudget(EffectiveSettings.LlmPictureKeep, PictureBudget.MegabytesFor(EffectiveSettings, session.Endpoint?.BaseUrl));

                // The Claude Code server (2026-09-30), as the screen does: the turn names its session, no guard over a history the CLI does not read.
                assistant.ConversationId = Claude.ClaudeCliEndpoint.IsClaudeCli(session.Endpoint?.BaseUrl) ? claudeServerSessionId ??= Guid.NewGuid().ToString("D") : null;
                if (assistant.ConversationId is not null)
                {
                    assistant.ContextGuard = null;
                }

                // The turn's file journal and a pending /undo note (2026-10-28, the checkpoints plan): never a pass's turn, a Ralph pass's least of all
                // (its pinned folder's root is the working folder's).
                bool passTurn = planState.Ralph is { Loop.InPass: true } || audit.InPass || plan.Reviewing;
                Files.FileJournal? journal = null;
                string? turnNote = null;
                if (!passTurn)
                {
                    // The notes stay pending until the turn has them in its message (2026-10-28, review U1).
                    turnNote = undoNotes.Render();
                    assistant.TurnNote = turnNote;
                    journal = CheckpointTurns.Begin(_checkpoints, EffectiveSettings, _settings.ProfileDirectory, files, images);
                    assistant.Journal = journal;
                }

                // A pass's message is the app's (review P8-1), as the screen's pass messages are.
                assistant.TurnMark = passTurn ? Llm.TurnMark.Pass : turnMark;
                // An audit's views as its pass turn is sent (2026-11-17): a turn dropped for a retry forgets what it read.
                var viewedMark = audit.InPass ? audit.ViewedMark() : null;
                // What failed before this turn (2026-11-21, #41): a pass the app runs again takes back what its failed turn noted.
                _turnFailMark = _headlessFailures.Mark();
                session.Usage.BeginTurn();   // the row's figures are this turn's, every request of it (2026-11-22, the review's #21, #22)
                HeadlessTurn turn;
                try
                {
                    turn = await RunHeadlessTurnAsync(session, assistant, text, turnImages, passTurn, cancellationToken).ConfigureAwait(false);
                }
                catch
                {
                    // A turn that throws keeps no checkpoint and lets its stores go (2026-10-28, review P10-02: the lease held them till exit).
                    if (journal is not null)
                    {
                        CheckpointTurns.Abandon(_checkpoints, journal);
                    }

                    assistant.Journal = null;
                    assistant.TurnNote = null;
                    assistant.TurnMark = null;
                    throw;
                }

                if (turnNote is not null && assistant.TurnNote is null)
                {
                    undoNotes.Clear();
                }

                assistant.Journal = null;
                assistant.TurnNote = null;
                assistant.TurnMark = null;
                var sealedJournal = CheckpointTurns.Seal(_checkpoints, assistant.History, journal, withdrawn: false, cancellationToken);
                files.ForgetMentionIndex();   // the turn may have changed files (2026-12-02): the @ completions walk again
                if (plan.Active && plan.Path is { } planPath && plan.Revision > planState.RevisionShown)
                {
                    planState.RevisionShown = plan.Revision;
                    // A gap-closing pass's revision is said by the pass's own notice below (2026-10-13), not here every pass.
                    if (plan.Closing is not { Pending: false, Converged: false })
                    {
                        await HeadlessNoticeLineAsync("[notice] " + Plans.PlanText.SavedNotice(planPath, plan.Revision) + " — /plan approve [--fresh | --ralph] starts it").ConfigureAwait(false);
                    }
                }

                // Round two (2026-09-26), as the screen does after a turn: a plan being carried out marked done or incomplete,
                // and a planning reply that reads as a plan the model never presented hinted (/plan save keeps it).
                foreach (string planLine in HeadlessPlanAfterTurn(plan, planState, files, turn.Reply, turn.Trace.ToolNames, turn.Cancelled))
                {
                    await HeadlessNoticeLineAsync("[notice] " + planLine).ConfigureAwait(false);
                }

                // The gap-closing loop after the pass (2026-10-13): its notices, then the next pass queued as the next line, or the loop over.
                var gapLines = new List<string>();
                gapTurn = HeadlessGapAfterTurn(plan, files, turn, gapLines, out bool passRetry, HeadlessPlanMeter(session));
                foreach (string gapLine in gapLines)
                {
                    await HeadlessNoticeLineAsync("[notice] " + gapLine.Trim()).ConfigureAwait(false);
                }

                // The code audit after the pass (2026-10-18): its notices, then the next pass as the next line, or the audit over.
                var auditLines = new List<string>();
                if (gapTurn is null)
                {
                    gapTurn = HeadlessAuditAfterTurn(audit, files, turn, viewedMark, auditLines, out bool auditRetry, HeadlessPlanMeter(session));
                    passRetry |= auditRetry;
                }
                foreach (string auditLine in auditLines)
                {
                    await HeadlessNoticeLineAsync("[notice] " + auditLine.Trim()).ConfigureAwait(false);
                }

                // A Ralph pass (2026-10-18): its own row titled for the loop, its short line as the turn's text.
                var inPass = planState.Ralph is { Loop.InPass: true } passing ? passing : null;
                if (HeadlessSaves)
                {
                    bool firstRow = sessionId is null;
                    // A custom command's session is titled with the typed line (2026-10-30), as the screen's.
                    sessionId ??= sessions.Begin(inPass?.Title ?? Sessions.SessionText.FirstLineTitle(customTitle ?? rowText), session.Endpoint?.ModelId ?? "", files.Root);
                    if (firstRow && inPass is not null && sessionId is { } titled)
                    {
                        sessions.SetTitle(titled, inPass.Title, Sessions.TitleSource.User);
                    }

                    if (sessionId is { } id)
                    {
                        var usage = session.Usage.LastReply;
                        ChatScreen.StampTurn(assistant.History, sessions.AppendTurn(id, inPass?.Line ?? rowText, turn.Reply, turn.Trace.ToolCalls, turn.Trace.ToolNames, turn.Trace.LoadedSkills, turn.Trace.Errors, usage.Input, usage.Output, turn.Cancelled, turn.Trace.Sources,
                            model: session.Endpoint?.ModelId ?? (EffectiveSettings.LlmModel is { Length: > 0 } configured ? configured : null), usage: usage, cwd: files.Root,   // #140
                            contextTokens: usage.IsEmpty ? null : session.Usage.LastRequest.Total));   // 2026-11-27: the all-time records read headless replies too
                        SaveHeadlessHistory(id, assistant.History.Messages);
                    }
                }

                // The checkpoint after the row (2026-10-28): its session is known now.
                if (sealedJournal is not null && _checkpoints is { } checkpointStore)
                {
                    string checkpointSession = HeadlessSaves && sessionId is { } logged ? logged.ToString(CultureInfo.InvariantCulture) : Files.CheckpointStore.NoSession;
                    privateRun?.Conversation.TrackCheckpoint(sealedJournal.Journal.Id);   // a private run's are removed at its end (2026-11-26)
                    CheckpointTurns.Commit(checkpointStore, assistant.History, sealedJournal, rowText, checkpointSession, EffectiveSettings, _time.GetUtcNow(), privateRun is not null);
                }

                // A Ralph pass judged after its row is written (2026-10-18), then the next pass in the slot (or the loop ended).
                if (inPass is not null)
                {
                    await HeadlessRalphAfterTurnAsync(planState, files, turn, cancellationToken).ConfigureAwait(false);
                    QueueRalphPass();
                }

                // A gap review's or an audit's pass that failed on the server's side (2026-11-17, the gap-audit-reliability plan): after its row (a
                // drop before it would stamp the turn before with this row), a wait, the failed turn out of the history, the same message again.
                if (passRetry)
                {
                    try
                    {
                        await Task.Delay(HeadlessPassRetryWaitForTests, _time, cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        // Ctrl+C during the wait, as during a line's read: the run's finally stops the audit.
                        DiagnosticLog.Info(ChatScreen.AppCategory, HeadlessExitLogLine(ChatScreen.ExitByAppToken));
                        break;
                    }

                    assistant.History.RemoveLastTurn();
                    _headlessFailures.BackTo(_turnFailMark);   // a blip the app recovered from is no failed run
                    if (turnImages.Count > 0)
                    {
                        // The pictures may be the failure, as on the screen (the Ralph loop's retry rule).
                        await HeadlessNoticeLineAsync("[notice] " + Audits.AuditText.PicturesDroppedNotice).ConfigureAwait(false);
                    }

                    gapTurn = text;
                    gapImages = [];
                }
            }

            await HeadlessMcpNoticesAsync(mcp).ConfigureAwait(false);   // the last turn's, when the input ended
            NoteSaveFailures();
            var refused = gate.Refusals;
            if (refused.Count > 0)
            {
                string summary = Shell.ShellText.RefusedSummary(refused);
                DiagnosticLog.Info(ChatScreen.AppCategory, summary);
                await HeadlessNoticeLineAsync("[notice] " + summary).ConfigureAwait(false);
            }

            // The calls that asked and found no --allow (2026-11-19, feature idea #45): one line per kind, and exit 3 as for the shell.
            foreach (string line in _headlessAllowances.SummaryLines())
            {
                DiagnosticLog.Info(ChatScreen.AppCategory, line);
                await HeadlessNoticeLineAsync("[notice] " + line).ConfigureAwait(false);
            }

            // What failed (2026-11-21, feature idea #41): one line, and exit 4, which beats 3.
            if (_headlessFailures.SummaryLine() is { } failedLine)
            {
                DiagnosticLog.Info(ChatScreen.AppCategory, failedLine);
                await HeadlessNoticeLineAsync("[notice] " + failedLine).ConfigureAwait(false);
            }

            // The session this run wrote, on stderr, for the next run's --session (2026-11-21, feature idea #44).
            if (wroteSession is { } wrote)
            {
                await HeadlessStderrNoticeAsync(HeadlessText.SessionLine(wrote)).ConfigureAwait(false);
            }

            await EnsureHeadlessLineStartAsync().ConfigureAwait(false);
            await FlushHeadlessAsync().ConfigureAwait(false);
            return _headlessFailures.Any ? HeadlessFailedExitCode : refused.Count > 0 || _headlessAllowances.AnyRefused ? HeadlessRefusedExitCode : 0;
        }
        finally
        {
            _liveSession = null;
            // The notices are gathered and written last (2026-11-24, review #63): a closed pipe threw out of the first write and skipped the Docker
            // stop, the MCP dispose, the unsubscribe and the echo's restore after it.
            var notices = new List<string>();
            try
            {
                // A Ralph loop's lock goes with the run (2026-10-18), its report synced first (2026-11-23, review #74).
                foreach (string line in HeadlessRalphDrop(planState))
                {
                    notices.Add("[notice] " + line);
                }

                // A code audit's lock too (2026-10-29): the report lists as stopped, and resume picks it up.
                audit.Stop();
                // Shell isolation's queued reconciles finish before the run ends (2026-12-01, the headless hand run: a --prompt run with isolation
                // off ended before a read folder of 82,000 files lost its entry, every time; the record kept it, but nothing came back to finish).
                // A cancelled run doesn't wait: the record still names the folder for the next start.
                if (_shellContainer is not null)
                {
                    try
                    {
                        await _shellContainer.Idle().WaitAsync(cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                    }
                    catch (Exception ex)
                    {
                        DiagnosticLog.Warn(Shell.ShellKinds.Category, "isolation: the last reconcile failed: " + ex.Message);
                    }
                }
                // Docker containers stop on exit (2026-10-02): off by default, the container keeps running.
                foreach (string stopped in await StopDockerAtExitAsync(session, Docker.DockerServerHost.ExitBudget(EffectiveSettings)).ConfigureAwait(false))
                {
                    notices.Add("[notice] " + DockerServerExitNotice(stopped));
                }

                // The MCP servers go while the log still forwards through the headless writer: a
                // `Stopped docker` line after the echo came back would land on stdout on its own.
                await mcp.DisposeAsync().ConfigureAwait(false);
            }
            finally
            {
                DiagnosticLog.Emitted -= forward;
                DiagnosticLog.EchoToConsole = previousEcho;
            }

            try
            {
                foreach (string notice in notices)
                {
                    await HeadlessNoticeLineAsync(notice).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException)
            {
                // The reader went away (a closed pipe, a disposed writer): nobody is left to tell.
            }
        }
    }

    /// <summary>
    /// <c>/plan</c> headless (2026-09-26): <see cref="ChatScreen.ParsePlanArgs"/> as on the screen, its lines as
    /// <c>[notice]</c> / <c>[error]</c>. Returns the text to send as a turn — the requirement, more detail, or the
    /// approved plan's message (after <paramref name="forget"/> for <c>--fresh</c>) — or null when the line is done.
    /// </summary>
    private async Task<string?> HeadlessPlanAsync(Plans.PlanSession plan, HeadlessPlanState state, WorkingDirectory files, string args, Action forget, Func<Plans.PlanPassMeter> meter, CancellationToken cancellationToken = default)
    {
        var command = ChatScreen.ParsePlanArgs(args, plan.Active, out string rest);
        // The Ralph loop's forms (2026-10-18): their own handler.
        if (await HeadlessRalphCommandAsync(plan, state, files, command, rest, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        bool chat = command is ChatScreen.PlanCommand.OpenChat or ChatScreen.PlanCommand.ListChat;
        if (command == ChatScreen.PlanCommand.OpenChat)
        {
            command = ChatScreen.PlanCommand.Open;
        }

        string? found = command == ChatScreen.PlanCommand.Open ? Plans.PlanFiles.Resolve(files, rest) : null;
        if (command == ChatScreen.PlanCommand.Open && found is null)
        {
            if (!rest.Any(char.IsWhiteSpace))
            {
                await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + Plans.PlanText.NoSuchPlanError(rest)).ConfigureAwait(false);
                await HeadlessListPlansAsync(files).ConfigureAwait(false);
                return null;
            }

            command = plan.Active ? ChatScreen.PlanCommand.Detail : ChatScreen.PlanCommand.Enter;
        }

        // /plan edit (2026-10-20): its several words that name no plan are detail or a requirement, as on the screen; else no editor here.
        if (command == ChatScreen.PlanCommand.Edit && rest.Any(char.IsWhiteSpace) && Plans.PlanFiles.Resolve(files, rest, includeTemplate: true) is null)
        {
            command = plan.Active ? ChatScreen.PlanCommand.Detail : ChatScreen.PlanCommand.Enter;
        }

        switch (command)
        {
            case ChatScreen.PlanCommand.List or ChatScreen.PlanCommand.ListChat:
                await HeadlessListPlansAsync(files).ConfigureAwait(false);
                return null;
            case ChatScreen.PlanCommand.Edit or ChatScreen.PlanCommand.ListEdit:
                await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + Plans.PlanText.EditNeedsScreenError).ConfigureAwait(false);
                return null;
            case ChatScreen.PlanCommand.Template:
                if (Plans.PlanFiles.WriteTemplate(files) is { } failed)
                {
                    await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + failed).ConfigureAwait(false);
                    return null;
                }

                await HeadlessNoticeLineAsync("[notice] " + Plans.PlanText.TemplateWrittenNotice(Plans.PlanFiles.TemplatePath)).ConfigureAwait(false);
                return null;
            case ChatScreen.PlanCommand.Open:
            {
                if (!EffectiveSettings.LlmOfferTools)
                {
                    await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + Plans.PlanText.NeedsToolsError).ConfigureAwait(false);
                    return null;
                }

                if (Plans.PlanFiles.ReadWhole(files, found!) is not { } opened)
                {
                    await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + Plans.PlanText.PlanUnreadableError(found!)).ConfigureAwait(false);
                    return null;
                }

                // A plan another instance runs as a Ralph loop is never opened (2026-10-19, the fourth review): its writes would be the loop's to put back.
                if (Plans.RalphLog.HeldElsewhere(files, found!) is { } held)
                {
                    await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + held).ConfigureAwait(false);
                    return null;
                }

                var header = Plans.PlanDocument.TryParse(opened);
                string body = Plans.PlanDocument.Body(opened);
                var (done, total) = Plans.PlanDocument.Progress(body);
                string title = Plans.PlanDocument.FirstHeading(body) ?? Path.GetFileNameWithoutExtension(found!);
                string requirement = header is { Requirement.Length: > 0 } ? header.Requirement : title;
                if (plan.Active && !string.Equals(plan.Path, found, StringComparison.Ordinal))
                {
                    await HeadlessNoticeLineAsync("[notice] " + Plans.PlanText.SwitchedNotice(plan.Path)).ConfigureAwait(false);
                }

                state.Executing = null;
                state.Draft = null;
                plan.Open(found!, title, requirement, header?.Revision ?? 1, header is { Created: var created } && created != DateTimeOffset.MinValue ? created : null);
                state.RevisionShown = plan.Revision;
                if (chat)
                {
                    plan.ResumeTalking();
                }

                if (Plans.PlanFiles.MarkFile(files, found!, Plans.PlanStatus.Draft, _time.GetLocalNow(), requirement) is { } problem)
                {
                    await HeadlessNoticeLineAsync("[notice] " + problem).ConfigureAwait(false);
                }

                await HeadlessNoticeLineAsync("[notice] " + Plans.PlanText.OpenedNotice(found!, header?.Status, done, total)).ConfigureAwait(false);
                if (chat)
                {
                    // --chat (2026-10-18): nothing sent; the next line talks it through.
                    await HeadlessNoticeLineAsync("[notice] " + Plans.PlanText.OpenChatNotice).ConfigureAwait(false);
                    return null;
                }

                return Plans.PlanText.OpenMessage(found!, done, total);
            }

            case ChatScreen.PlanCommand.Save:
            {
                if (state.Draft is not { } reply)
                {
                    await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + Plans.PlanText.NothingToSaveError).ConfigureAwait(false);
                    return null;
                }

                var (saved, error) = Plans.PlanFiles.Save(plan, files, _time, Plans.PlanDocument.FirstHeading(reply) ?? plan.Requirement, reply, rest.Length == 0 ? null : rest);
                if (saved is null)
                {
                    await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + Plans.PlanText.CouldNotSaveResult(error ?? "")).ConfigureAwait(false);
                    return null;
                }

                state.Draft = null;
                state.RevisionShown = saved.Revision;
                await HeadlessNoticeLineAsync("[notice] " + Plans.PlanText.SavedNotice(saved.Path, saved.Revision) + " — /plan approve [--fresh | --ralph] starts it").ConfigureAwait(false);
                return null;
            }

            case ChatScreen.PlanCommand.Chat:
                // /plan chat (2026-10-17): the screen's words; nothing sent, the first line opens it.
                if (plan.Active)
                {
                    plan.ResumeTalking();
                    await HeadlessNoticeLineAsync("[notice] " + Plans.PlanText.ChatResumedNotice).ConfigureAwait(false);
                    return null;
                }

                if (!EffectiveSettings.LlmOfferTools)
                {
                    await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + Plans.PlanText.NeedsToolsError).ConfigureAwait(false);
                    return null;
                }

                plan.EnterChat();
                state.Executing = null;
                state.Draft = null;
                await HeadlessNoticeLineAsync("[notice] " + Plans.PlanText.ChatEnteredNotice).ConfigureAwait(false);
                return null;

            case ChatScreen.PlanCommand.Ready:
                if (plan.Requirement.Length == 0)
                {
                    await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + Plans.PlanText.ReadyTooSoonError).ConfigureAwait(false);
                    return null;
                }

                if (plan.Path is null || plan.Talking)
                {
                    plan.StopTalking();
                    return Plans.PlanText.ReadyMessage;
                }

                // A plan presented and not talking: no pane headless, so where it stands, /plan approve the way on.
                if (Plans.PlanFiles.ReadWhole(files, plan.Path) is null)
                {
                    await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + Plans.PlanText.PlanUnreadableError(plan.Path)).ConfigureAwait(false);
                    return null;
                }

                foreach (string line in Plans.PlanText.ShowLines(plan))
                {
                    await HeadlessNoticeLineAsync("[notice] " + line.Trim()).ConfigureAwait(false);
                }

                return null;

            case ChatScreen.PlanCommand.Usage:
                await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + Plans.PlanText.UsageError).ConfigureAwait(false);
                return null;
            case ChatScreen.PlanCommand.NotPlanning:
                await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + Plans.PlanText.NotPlanningError).ConfigureAwait(false);
                return null;
            case ChatScreen.PlanCommand.UnknownReviewer:
                await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + Plans.PlanText.UnknownReviewerError(rest)).ConfigureAwait(false);
                return null;
            case ChatScreen.PlanCommand.BadGapPasses:
                await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + Plans.PlanText.GapPassesRangeError(rest)).ConfigureAwait(false);
                return null;

            case ChatScreen.PlanCommand.ResumeGaps:
                // Headless never pauses a review (2026-11-17): no line is read during its passes, so there is nothing to resume.
                await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + (plan.Path is null ? Plans.PlanText.NothingPresentedError : Plans.PlanText.NothingPausedError)).ConfigureAwait(false);
                return null;

            case ChatScreen.PlanCommand.CloseGaps:
            {
                if (plan.Path is not { } path)
                {
                    await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + Plans.PlanText.NothingPresentedError).ConfigureAwait(false);
                    return null;
                }

                Plans.PlanText.ParseGapsArgs(rest, out var named, out int? passes, out _);
                var reviewer = named ?? Plans.PlanReviewer.Model;
                if (reviewer != Plans.PlanReviewer.Model && HeadlessAdvisorsOffered() && HeadlessAdvisorsConfirmBlocked())
                {
                    // Advisors › Confirm without --allow advisor (2026-11-20, #105): every advisor call would be refused, so the model reviews alone.
                    reviewer = Plans.PlanReviewer.Model;
                    await HeadlessNoticeLineAsync("[notice] " + Plans.PlanText.GapsConfirmFallbackNotice).ConfigureAwait(false);
                }

                // A count typed on /plan gaps caps this run instead of the setting (2026-10-17); 0 is still 20 here.
                int limit = passes ?? EffectiveSettings.PlanGapPasses;
                if (limit <= 0)
                {
                    await HeadlessNoticeLineAsync("[notice] " + Plans.PlanText.GapsHeadlessCapNotice(Settings.AppSettingsData.MaxPlanGapPasses, fromCommand: passes is not null)).ConfigureAwait(false);
                }

                // confirm's clean count kept when the fallback above made the model the reviewer (2026-10-17).
                int clean = named == Plans.PlanReviewer.Confirm ? Math.Max(2, EffectiveSettings.PlanGapCleanPasses) : EffectiveSettings.PlanGapCleanPasses;
                var loop = plan.StartClosing(reviewer, HeadlessGapLimit(limit), clean, EffectiveSettings.ConfirmFocusByChange);
                if (loop.CleanLowered && EffectiveSettings.PlanGapCleanPasses > loop.CleanPasses)
                {
                    await HeadlessNoticeLineAsync("[notice] " + Plans.PlanText.CleanLoweredNotice(loop.Limit, EffectiveSettings.PlanGapCleanPasses)).ConfigureAwait(false);
                }

                bool offered = HeadlessAdvisorsOffered();
                string? firstBody = Plans.PlanFiles.ReadWhole(files, path) is { } text ? Plans.PlanDocument.Body(text) : null;
                loop.BeginPass(firstBody, meter(), offered);
                ChatScreen.LogGapFocus(loop);
                state.Draft = null;
                // The plan on disk measured (2026-11-18, known problems up front), as the screen's BeginGapPass does.
                return Plans.PlanText.GapPassMessage(path, loop.Pass, loop.Limit, offered ? loop.PassReviewer : Plans.PlanReviewer.Model, loop.CleanStreak,
                    firstBody is null ? null : Plans.PlanFit.Structural(firstBody), firstBody is null ? null : Plans.PlanDocument.CapChars(firstBody), Plans.PlanText.SizeLimitOf(EffectiveSettings));
            }

            case ChatScreen.PlanCommand.Show:
                foreach (string line in Plans.PlanText.ShowLines(plan))
                {
                    await HeadlessNoticeLineAsync("[notice] " + line.Trim()).ConfigureAwait(false);
                }

                return null;
            case ChatScreen.PlanCommand.Cancel:
            {
                string? path = plan.Path;
                if (path is not null && Plans.PlanFiles.MarkFile(files, path, Plans.PlanStatus.Cancelled, _time.GetLocalNow(), plan.Requirement) is { } problem)
                {
                    await HeadlessNoticeLineAsync("[notice] " + problem).ConfigureAwait(false);
                }

                plan.Exit();
                await HeadlessNoticeLineAsync("[notice] " + Plans.PlanText.CancelledNotice(path)).ConfigureAwait(false);
                return null;
            }

            case ChatScreen.PlanCommand.Approve or ChatScreen.PlanCommand.ApproveFresh:
            {
                if (plan.Path is not { } path)
                {
                    await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + Plans.PlanText.NothingPresentedError).ConfigureAwait(false);
                    return null;
                }

                if (Plans.PlanFiles.ReadWhole(files, path) is not { } text)
                {
                    await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + Plans.PlanText.PlanUnreadableError(path)).ConfigureAwait(false);
                    return null;
                }

                // Another instance runs it as a Ralph loop (2026-10-19, the fourth review): never carried out here alongside it.
                if (Plans.RalphLog.HeldElsewhere(files, path) is { } held)
                {
                    await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + held).ConfigureAwait(false);
                    return null;
                }

                if (Plans.PlanFiles.MarkFile(files, path, Plans.PlanStatus.Approved, _time.GetLocalNow(), plan.Requirement) is { } problem)
                {
                    await HeadlessNoticeLineAsync("[notice] " + problem).ConfigureAwait(false);
                }

                bool fresh = ChatScreen.ParsePlanArgs(args, planning: true) == ChatScreen.PlanCommand.ApproveFresh;
                // Tracked until every step is ticked (round two): HeadlessPlanAfterTurn marks it done or incomplete.
                state.Executing = new Sessions.StoredPlan { Path = path, Requirement = plan.Requirement };
                state.Shown = null;
                state.Draft = null;
                plan.Exit();
                await HeadlessNoticeLineAsync("[notice] " + Plans.PlanText.ApprovedNotice(path, fresh)).ConfigureAwait(false);
                if (!fresh)
                {
                    return Plans.PlanText.ExecuteMessage(path, Plans.PlanFit.ByHandSteps(Plans.PlanDocument.Body(text)) > 0);
                }

                forget();
                // The plan's reference pictures go with the fresh message (2026-10-18); headless never sees an embedded model's vision flag, so
                // only image codecs decide.
                string body = Plans.PlanDocument.Body(text);
                state.Images = Plans.PlanReferences.ForRun(files, path, body, null, EffectiveSettings.LlmPictureKeep, PictureBudget.MegabytesFor(EffectiveSettings, EffectiveSettings.LlmUrl), ImageCodecs.Available, out string? unseen);
                if (unseen is not null)
                {
                    await HeadlessNoticeLineAsync("[notice] " + unseen).ConfigureAwait(false);
                }

                if (state.Images.Count > 0)
                {
                    await HeadlessNoticeLineAsync("[notice] " + Plans.PlanText.ReferencesAttachedNotice(state.Images.Count)).ConfigureAwait(false);
                }

                return Plans.PlanText.ExecuteFreshMessage(path, body);
            }

            case ChatScreen.PlanCommand.Enter:
                if (!EffectiveSettings.LlmOfferTools)
                {
                    await HeadlessLineAsync(HeadlessReplyPrefix + "[error] " + Plans.PlanText.NeedsToolsError).ConfigureAwait(false);
                    return null;
                }

                plan.Enter(args);
                state.Executing = null;
                state.Draft = null;
                await HeadlessNoticeLineAsync("[notice] " + Plans.PlanText.EnteredNotice).ConfigureAwait(false);
                return plan.Requirement;

            default:
                return args;
        }
    }

    /// <summary>The wait before a headless pass is sent once more (2026-11-17, <see cref="Plans.PlanGapLoop.RetryDelay"/>); tests shorten it.</summary>
    internal TimeSpan HeadlessPassRetryWaitForTests { get; set; } = Plans.PlanGapLoop.RetryDelay;

    /// <summary>Headless has no ESC (2026-10-13): a gap-closing loop with no limit stops at the most the setting allows.</summary>
    private static int HeadlessGapLimit(int passes) => passes <= 0 ? Settings.AppSettingsData.MaxPlanGapPasses : passes;

    /// <summary>Whether a headless turn offers <c>neon_advisor</c>: Advisors enabled, one listed, the tool not off on <c>/tools</c>.</summary>
    private bool HeadlessAdvisorsOffered() =>
        ChatScreen.AdvisorsOffered(EffectiveSettings) && !ToolsText.DisabledSet(EffectiveSettings.ToolsDisabled).Contains(Llm.Tools.NeonAdvisorTool.ToolName);

    /// <summary>
    /// The start's notices for the <c>--allow</c> entries that let nothing through under this run's settings (2026-11-20, the mcp-ask
    /// review's #110): a family switched off, or one that never asks. Each read as the tool itself reads it (<see cref="Printing.PrintPolicy.Resolve"/>,
    /// <see cref="HomeAssistant.HaPolicy.Resolve"/>), so a notice can't disagree with the tool. An <c>mcp:&lt;server&gt;</c> whose <c>"ask"</c> is
    /// <c>never</c> is named; a <c>"writes"</c> server whose tools are all read-only isn't, since only a connect lists them.
    /// </summary>
    internal IReadOnlyList<string> HeadlessAllowNotices(AppSettingsData effective, Mcp.McpMerged files)
    {
        ArgumentNullException.ThrowIfNull(effective);
        ArgumentNullException.ThrowIfNull(files);
        var notices = new List<string>();
        void Check(AllowKind kind, params (bool Holds, string Why)[] reasons)
        {
            if (_headlessAllowances.Allows(kind) && reasons.FirstOrDefault(r => r.Holds) is { Why: { } why })
            {
                notices.Add(AllowText.ChangesNothing(HeadlessAllowances.Info(kind).Word, why));
            }
        }

        Check(AllowKind.Docker, (!effective.DockerTools, AllowText.DockerOff), (!effective.DockerWrites, AllowText.DockerWritesOff));
        Check(AllowKind.Print, (!effective.PrintTools, AllowText.PrintOff), (Printing.PrintPolicy.Resolve(effective.PrintActionPolicy) != Printing.PrintPolicy.Ask, AllowText.PrintNotAsk));
        Check(AllowKind.Ha, (!effective.HomeAssistantTools, AllowText.HaOff), (HomeAssistant.HaPolicy.Resolve(effective.HomeAssistantActionPolicy) != HomeAssistant.HaPolicy.Ask, AllowText.HaNotAsk));
        Check(AllowKind.Advisor, (!effective.Advisors, AllowText.AdvisorOff), (!effective.AdvisorConfirm, AllowText.AdvisorConfirmOff));
        Check(AllowKind.Mcp, (!effective.McpServers, AllowText.McpOff));
        foreach (string server in _headlessAllowances.McpServers)
        {
            string entry = HeadlessAllowances.McpServerPrefix + server;
            if (!effective.McpServers)
            {
                notices.Add(AllowText.ChangesNothing(entry, AllowText.McpOff));
                continue;
            }

            var named = files.Entries.Where(e => e.Startable && _headlessAllowances.AllowsMcp(e.Name) && (string.Equals(e.Name, server, StringComparison.OrdinalIgnoreCase))).ToList();
            if (named.Count == 1 && named[0].Config.AskMode == Mcp.McpAskMode.Never)
            {
                notices.Add(AllowText.ChangesNothing(entry, AllowText.AskNever(named[0].Name)));
            }
        }

        // Scripts (2026-11-24): nothing to allow when no shell tool runs (off) or every script already does (yolo); the policy read as the
        // gate reads it, so --yolo and the variable count. A code:<language> entry also when its language is off.
        var policy = Shell.CommandPolicy.Resolve(effective);
        Check(AllowKind.Code, (policy == Shell.CommandPolicyMode.Off, AllowText.CodePolicyOff), (policy == Shell.CommandPolicyMode.Yolo, AllowText.CodePolicyYolo));
        var languages = Shell.CodeLanguages.Resolve(effective);
        foreach (string language in _headlessAllowances.ScriptLanguages)
        {
            string? why = policy == Shell.CommandPolicyMode.Off ? AllowText.CodePolicyOff
                : policy == Shell.CommandPolicyMode.Yolo ? AllowText.CodePolicyYolo
                : !languages.Any(l => string.Equals(Shell.CodeLanguages.Name(l), language, StringComparison.Ordinal)) ? AllowText.LanguageOff(language)
                : null;
            if (why is not null)
            {
                notices.Add(AllowText.ChangesNothing(HeadlessAllowances.CodeLanguagePrefix + language, why));
            }
        }

        return notices;
    }

    /// <summary>
    /// Whether <c>Advisors › Confirm</c> keeps a headless review from its advisors (2026-11-19, feature idea #45): on, and the run has no
    /// <c>--allow advisor</c>. The gap review's, the audit's and the Ralph loop's fallbacks to the model alone read it.
    /// </summary>
    private bool HeadlessAdvisorsConfirmBlocked() => EffectiveSettings.AdvisorConfirm && !_headlessAllowances.Allows(AllowKind.Advisor);

    /// <summary>
    /// After a headless turn while a gap-closing loop runs (2026-10-13), the screen's <c>TakeGapPass</c> without a pane or a queue:
    /// the pass judged and said into <paramref name="lines"/>, then the next pass's message (sent as the next line), or null once
    /// the loop is over — a convergence or a stop short naming <c>/plan approve</c>, since there is no pane to put the plan back on.
    /// Each pass names the model as the reviewer when no advisor is offered, as the first does (2026-10-14, the review: passes 2..N said
    /// the reviewer asked for, against the directive's "review it yourself").
    /// </summary>
    private string? HeadlessGapAfterTurn(Plans.PlanSession plan, WorkingDirectory files, HeadlessTurn turn, List<string> lines, out bool retry, Plans.PlanPassMeter? meter = null)
    {
        retry = false;
        bool asked = turn.Trace.ToolNames.Contains(Llm.Tools.NeonAdvisorTool.ToolName, StringComparer.Ordinal);
        if (plan.TakeFinished(out string? finishedPath) is { } finished)
        {
            // A review that converged inside the turn (2026-10-17), the screen's symmetry: headless shows no pane, so nothing replaced it.
            finished.NoteAdvisor(asked);
            string? finishedBody = ReadBody(files, finishedPath);
            finished.Next(endedOnItsOwn: true, userSpoke: false, finishedBody, meter);
            LogHeadlessGapShadow(finished, Plans.PlanGapStop.Converged);
            EndHeadlessGapReview(plan, files, finished, Plans.PlanGapStop.Converged, finishedPath, finishedBody, finished.AdvisorAskedThisPass, lines);
        }

        if (plan.Closing is not { Pending: false } loop)
        {
            return null;
        }

        // A failed pass is no pass that ended on its own (2026-11-17: headless judged one as such, NoRevision or another pass sent to a server
        // that was down), but one the tool cap ended is; then the screen's order, with no message ever waiting: one retry, one follow-up.
        bool onItsOwn = !turn.Cancelled && (!turn.Failed || turn.Failure == TurnFailure.ToolCap);
        loop.NoteAdvisor(asked);
        string? path = plan.Path;
        string? body = ReadBody(files, path);
        if (!turn.Cancelled && turn.Failed && turn.Failure == TurnFailure.Transient && loop.TakeRetry())
        {
            DiagnosticLog.Info(ChatScreen.AppCategory, Plans.PlanText.RetryLogLine(loop.Pass, null));
            lines.Add(Plans.PlanText.GapRetryNotice(loop.Pass, HeadlessPassRetryWaitForTests));
            retry = true;
            return null;
        }

        if (onItsOwn && path is not null && body is not null && loop.Presented == 0 && loop.TakeFollowUp())
        {
            DiagnosticLog.Info(ChatScreen.AppCategory, Plans.PlanText.FollowUpLogLine(loop.Pass, turn.Failure == TurnFailure.ToolCap));
            return Plans.PlanText.GapFollowUpMessage(path, loop.Pass);
        }

        var stop = loop.Next(onItsOwn, userSpoke: false, body, meter);
        LogHeadlessGapShadow(loop, stop);
        bool advisorAsked = loop.AdvisorAskedThisPass;
        var cost = loop.History.Count > 0 ? loop.History[^1] : null;
        if (loop.PassGaps.Count > 0)
        {
            DiagnosticLog.Info(ChatScreen.AppCategory, Plans.PlanText.PassLogLine(loop.Pass, plan.Revision, loop.PassGaps, advisorAsked, loop.PassMinor, cost));
            lines.AddRange(Plans.PlanText.PassNoticeLines(loop.Pass, loop.Limit, plan.Revision, loop.PassGaps, loop.PassMinor));
        }
        else if (loop.PassClean && !loop.Converged)
        {
            // A clean pass short of the streak (2026-10-17): the log every time, the notice only when another pass follows.
            DiagnosticLog.Info(ChatScreen.AppCategory, Plans.PlanText.CleanPassLogLine(loop.Pass, loop.CleanCount, loop.CleanPasses, loop.PassChecked, loop.PassMinor, advisorAsked, cost));
            if (loop.PassHeld)
            {
                DiagnosticLog.Info(ChatScreen.AppCategory, Plans.PlanText.CleanHeldLogLine(loop.Pass));
            }

            if (stop is null)
            {
                lines.AddRange(Plans.PlanText.CleanPassNoticeLines(loop.Pass, loop.Limit, loop.CleanCount, loop.CleanPasses, loop.PassChecked, loop.PassMinor, loop.PassHeld));
            }
        }

        if (stop is not { } reason)
        {
            bool offered = HeadlessAdvisorsOffered();
            loop.BeginPass(body, meter, offered);
            ChatScreen.LogGapFocus(loop);
            return Plans.PlanText.GapPassMessage(path!, loop.Pass, loop.Limit, offered ? loop.PassReviewer : Plans.PlanReviewer.Model, loop.CleanStreak,
                body is null ? null : Plans.PlanFit.Structural(body), body is null ? null : Plans.PlanDocument.CapChars(body), Plans.PlanText.SizeLimitOf(EffectiveSettings));
        }

        plan.StopClosing();
        EndHeadlessGapReview(plan, files, loop, reason, path, body, advisorAsked, lines, turn.Cancelled);
        return null;

        static string? ReadBody(WorkingDirectory files, string? path) =>
            path is not null && Plans.PlanFiles.ReadWhole(files, path) is { } text ? Plans.PlanDocument.Body(text) : null;
    }

    /// <summary>The plan shadow's line for the pass just judged (2026-11-17, phase 3, logged only), the screen's <c>LogGapShadow</c>.</summary>
    private static void LogHeadlessGapShadow(Plans.PlanGapLoop loop, Plans.PlanGapStop? stop) =>
        DiagnosticLog.Info(ChatScreen.AppCategory, Plans.PlanText.ShadowLogLine(loop.Pass, loop.Shadow.End(loop.Pass), loop.CleanPasses, stop, loop.PassClean, loop.CleanCount));

    /// <summary>
    /// A headless review over (2026-10-17), the screen's <c>EndGapReview</c>: the summary of its passes, the <c>review:</c> line for a review that
    /// ended on its own, then the stop's line, naming <c>/plan approve</c> where the screen would put the plan back on the pane.
    /// </summary>
    private void EndHeadlessGapReview(Plans.PlanSession plan, WorkingDirectory files, Plans.PlanGapLoop loop, Plans.PlanGapStop reason, string? path, string? body, bool advisorAsked, List<string> lines, bool cancelled = false)
    {
        // A pass that failed fails the run; one cancelled (Ctrl+C) doesn't (2026-11-22, the review's #45), as a Ralph stop you made doesn't.
        if (reason == Plans.PlanGapStop.Stopped && !cancelled)
        {
            HeadlessFail("/plan gaps", HeadlessText.Stopped(Plans.PlanText.GapStopNotice(reason, loop.Pass, loop.Closed)));
        }

        lines.AddRange(Plans.PlanText.ReviewSummaryLines(loop.History, reason, loop.CleanPasses));
        if (path is not null && body is not null && reason is Plans.PlanGapStop.Converged or Plans.PlanGapStop.Unconfirmed or Plans.PlanGapStop.Limit or Plans.PlanGapStop.Stalled)
        {
            string review = Plans.PlanText.ReviewLine(loop.Pass, loop.Closed, reason, loop.CleanPasses, Plans.PlanDocument.Fingerprint(body));
            if (Plans.PlanFiles.MarkReview(files, path, review, _time.GetLocalNow(), plan.Requirement) is { } problem)
            {
                lines.Add(problem);
            }
        }

        const string Approve = " — /plan approve [--fresh | --ralph] starts it";
        if (reason == Plans.PlanGapStop.Converged)
        {
            DiagnosticLog.Info(ChatScreen.AppCategory, Plans.PlanText.CleanPassLogLine(loop.Pass, loop.CleanCount, loop.CleanPasses, loop.PassChecked, loop.PassMinor, advisorAsked, loop.History.Count > 0 ? loop.History[^1] : null));
            lines.Add(Plans.PlanText.ConvergedNotice(path ?? "", loop.Pass, loop.Closed, loop.CleanPasses) + Approve);
            lines.AddRange(Plans.PlanText.ReportLines(loop.PassChecked, loop.PassMinor));
            return;
        }

        lines.Add(reason is Plans.PlanGapStop.Limit or Plans.PlanGapStop.Stalled or Plans.PlanGapStop.Unconfirmed
            ? Plans.PlanText.GapStopNotice(reason, loop.Pass, loop.Closed) + Approve
            : Plans.PlanText.GapStopNotice(reason, loop.Pass, loop.Closed));
    }

    /// <summary>The usage now, for a headless gap pass's cost (2026-10-17): the screen's <c>PlanMeter</c> over the same <see cref="LlmSession"/>.</summary>
    private Plans.PlanPassMeter HeadlessPlanMeter(LlmSession session) =>
        new(_time.GetUtcNow(), session.Usage.Session.Total - session.Usage.Learning.Total, session.Usage.Advisors.Total);

    /// <summary>Headless plan mode's own state beside the session (2026-09-26, round two): the plan being carried out, the ticked count last said, an unpresented plan reply and the revision last announced.</summary>
    private sealed class HeadlessPlanState
    {
        public Sessions.StoredPlan? Executing { get; set; }
        public (int Done, int Total)? Shown { get; set; }
        public string? Draft { get; set; }
        public int RevisionShown { get; set; }

        /// <summary>The Ralph loop running (2026-10-18), and what its passes are judged with.</summary>
        public HeadlessRalph? Ralph { get; set; }

        /// <summary>The run's code audit (2026-10-20, a review: a Ralph loop's start reads it, refused while one runs, as on the screen).</summary>
        public Audits.AuditSession? Audit { get; set; }

        public HeadlessRalphContext? RalphContext { get; set; }

        /// <summary>The loop's next line, queued for the slot once (a pass begun).</summary>
        public HeadlessNext? Next { get; set; }

        public HeadlessNext? TakeNext()
        {
            var next = Next;
            Next = null;
            return next;
        }

        /// <summary>
        /// The next line starts a new session (2026-11-22, the user's call): set when a loop that ran a pass ends other than paused, and when a code
        /// audit starts; taken once.
        /// </summary>
        public bool FreshNext { get; set; }

        public bool TakeFreshNext()
        {
            bool fresh = FreshNext;
            FreshNext = false;
            return fresh;
        }

        /// <summary>The pictures the line <c>/plan</c> handed back goes with (2026-10-18, a fresh approve's references), taken once.</summary>
        public IReadOnlyList<ImageAttachment> Images { get; set; } = [];

        public IReadOnlyList<ImageAttachment> TakeImages()
        {
            var images = Images;
            Images = [];
            return images;
        }
    }

    /// <summary><c>/plan open</c> alone headless: one <c>[notice]</c> line per plan, or that there are none.</summary>
    private async Task HeadlessListPlansAsync(WorkingDirectory files)
    {
        var plans = Plans.PlanFiles.List(files);
        if (plans.Count == 0)
        {
            await HeadlessNoticeLineAsync("[notice] " + Plans.PlanText.NoPlansNotice).ConfigureAwait(false);
            return;
        }

        foreach (var listed in plans)
        {
            await HeadlessNoticeLineAsync("[notice] " + Plans.PlanText.ListLine(listed).Trim()).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The screen's after-turn checks, headless (round two): the plan being carried out counted and marked — done ends
    /// the tracking, incomplete is said when the count moves or the turn was cut — and a planning reply that reads as
    /// a plan from a turn without <c>present_plan</c> kept for <c>/plan save</c> with the hint. The lines to print.
    /// </summary>
    private List<string> HeadlessPlanAfterTurn(Plans.PlanSession plan, HeadlessPlanState state, WorkingDirectory files, string reply, IReadOnlyList<string> tools, bool cancelled)
    {
        var lines = new List<string>(2);
        // A Ralph loop's plan is the loop's to mark (2026-10-18).
        if (state.Executing is { Path: { } path, Ralph: false } executing)
        {
            if (Plans.PlanFiles.ReadWhole(files, path) is not { } text)
            {
                state.Executing = null;
            }
            else
            {
                var progress = Plans.PlanDocument.Progress(Plans.PlanDocument.Body(text));
                if (progress.Total == 0)
                {
                    state.Executing = null;
                }
                else if (progress.Done == progress.Total)
                {
                    Plans.PlanFiles.MarkFile(files, path, Plans.PlanStatus.Done, _time.GetLocalNow(), executing.Requirement, progress);
                    lines.Add(Plans.PlanText.DoneNotice(path));
                    lines.Add(Plans.PlanText.ComesTogetherNotice);   // 2026-10-17: its own [notice] line after the done line
                    // A fix plan carried out by approve (2026-11-22): the resume hint, then its findings ticked.
                    if (Audits.AuditTicks.ReauditHintFor(files, Plans.PlanDocument.TryParse(text)?.Requirement) is { } hint)
                    {
                        lines.Add(hint);
                    }

                    lines.AddRange(HeadlessSyncAuditTicks(state, files, path));
                    state.Executing = null;
                    state.Shown = null;
                }
                else
                {
                    Plans.PlanFiles.MarkFile(files, path, Plans.PlanStatus.Incomplete, _time.GetLocalNow(), executing.Requirement, progress);
                    if (cancelled || state.Shown != progress)
                    {
                        lines.Add(Plans.PlanText.IncompleteNotice(path, progress.Done, progress.Total));
                        state.Shown = progress;
                    }
                }
            }
        }

        state.Draft = null;
        if (plan.Active && !cancelled && !tools.Contains(Llm.Tools.PresentPlanTool.ToolName, StringComparer.Ordinal) && Plans.PlanDocument.LooksLikePlan(reply))
        {
            state.Draft = reply.Trim();
            // Talking it through (2026-10-17): kept for /plan save, the hint quiet until the user is ready.
            if (!plan.Talking)
            {
                lines.Add(Plans.PlanText.UnpresentedHint);
            }
        }

        return lines;
    }

    /// <summary>
    /// <c>/bench forget</c> headless (2026-11-28, Item #8 of the /usage cleanup): no question, the typed command is the yes; the deleted line, or
    /// <c>[error]</c> for a miss, nothing saved or a failed write. Bare, the forms.
    /// </summary>
    private async Task HeadlessBenchForgetAsync(Bench.BenchHistory history, string words)
    {
        if (words.Length == 0)
        {
            await HeadlessNoticeLineAsync("[notice] " + Bench.BenchText.ForgetHelp).ConfigureAwait(false);
            return;
        }

        if (!history.TryRuns(out var runs, out string? unread))
        {
            await HeadlessLineAsync("[error] " + Bench.BenchText.RunsUnread(unread)).ConfigureAwait(false);
            return;
        }

        var picked = runs.Count == 0 ? [] : Bench.BenchText.ForgetMatches(words, runs);
        if (picked.Count == 0)
        {
            await HeadlessLineAsync("[error] " + (runs.Count == 0 ? Bench.BenchText.NoneSaved : Bench.BenchText.NoneMatch(words))).ConfigureAwait(false);
            return;
        }

        int? removed = history.Remove(Bench.BenchText.Picks(picked), out string? error);
        await (removed is { } n
            ? n > 0
                ? HeadlessNoticeLineAsync("[notice] " + Bench.BenchText.Deleted(n, all: Bench.BenchText.IsForgetAll(words)))
                : HeadlessLineAsync("[error] " + Bench.BenchText.NoneMatch(words))   // the file changed since it was read (2026-11-29, #16)
            : HeadlessLineAsync("[error] " + Bench.BenchText.DeleteFailed(error))).ConfigureAwait(false);
    }

    /// <summary>Runs an action at dispose, once (2026-11-30): headless's container-notice unsubscribe and its no-op preparing handle.</summary>
    private sealed class Disposer(Action action) : IDisposable
    {
        private Action? _action = action;

        public void Dispose() => Interlocked.Exchange(ref _action, null)?.Invoke();
    }

    /// <summary>
    /// Headless's <c>/shell</c> lines (2026-12-01, the plan's headless pass): <c>doctor</c>, <c>check</c> and <c>env</c> as their plain report lines
    /// (<c>[notice]</c>, a warning line <c>[warning]</c>; blank lines left out); a usage, a bare form or a landing, the purge and the setting forms as
    /// one <c>[error]</c> line, the setting forms naming the variable to start with.
    /// </summary>
    internal static async Task<IReadOnlyList<string>> HeadlessShellLinesAsync(string args, ShellReportInputs inputs, CancellationToken cancellationToken)
    {
        var parsed = Shell.ShellCommand.Parse(args);
        Shell.ShellReport report;
        switch (parsed.Verb)
        {
            case Shell.ShellVerb.Usage:
                return ["[error] " + parsed.Value];
            // A system with no backend, or a Mac's purge, says so as a notice (2026-12-03, the review's #81), as the screen does. A Mac's
            // folders too (2026-12-03, plan reactive-taco item #2), first, as the screen orders it.
            case Shell.ShellVerb.ReadFoldersLand or Shell.ShellVerb.ReadFolderAdd when !inputs.Host.Windows:
                return ["[notice] " + Shell.ShellText.ReadFoldersMacNotice];
            case Shell.ShellVerb.IsolationLand or Shell.ShellVerb.IsolationSet or Shell.ShellVerb.IsolationNetworkLand or Shell.ShellVerb.IsolationNetworkSet
                or Shell.ShellVerb.IsolationHostsLand or Shell.ShellVerb.ReadFoldersLand or Shell.ShellVerb.ReadFolderAdd
                when !inputs.Host.Backends.HasFlag(Shell.ShellBackends.Isolation):
                return ["[notice] " + Shell.ShellText.IsolationNoBackendNotice];
            case Shell.ShellVerb.IsolationNetworkSet or Shell.ShellVerb.IsolationHostsLand when parsed.NeedsHosts && !inputs.Host.Windows:
                return ["[error] " + Shell.ShellText.IsolationHostsNotHere];   // 2026-12-24
            case Shell.ShellVerb.Purge when !inputs.Host.Backends.HasFlag(Shell.ShellBackends.Isolation):
                return ["[notice] " + Shell.ShellText.PurgeNoBackendNotice];
            case Shell.ShellVerb.Purge when !inputs.Host.Windows:
                return ["[notice] " + Shell.ShellText.PurgeMacNotice];
            case Shell.ShellVerb.Tab or Shell.ShellVerb.IsolationLand or Shell.ShellVerb.IsolationNetworkLand or Shell.ShellVerb.PolicyLand or Shell.ShellVerb.PoliceLand
                or Shell.ShellVerb.IsolationHostsLand or Shell.ShellVerb.ReadFoldersLand:
                return ["[error] " + Shell.ShellText.HeadlessPaneError];
            case Shell.ShellVerb.ReadFolderAdd:
                return ["[error] " + Shell.ShellText.HeadlessReadFolderError];   // headless never loosens a guard, and read folders have no variable
            case Shell.ShellVerb.Purge:
                return ["[error] " + Shell.ShellText.HeadlessPurgeError];
            case Shell.ShellVerb.IsolationSet:
                return ["[error] " + Shell.ShellText.HeadlessSetError(Settings.EnvironmentOverrides.ShellIsolationVariable)];
            case Shell.ShellVerb.PolicySet:
                return ["[error] " + Shell.ShellText.HeadlessSetError(Settings.EnvironmentOverrides.CommandPolicyVariable)];
            // detective is the watch's variable (2026-12-03, the review's #14), and isn't there on a system without the watch.
            case Shell.ShellVerb.PoliceSet when parsed.Value == Shell.ShellText.PoliceDetective:
                return ["[error] " + (inputs.Host.Backends.HasFlag(Shell.ShellBackends.Watch)
                    ? Shell.ShellText.HeadlessDetectiveError(Settings.EnvironmentOverrides.ShellWatchVariable)
                    : Shell.ShellText.PoliceDetectiveNotHere)];
            case Shell.ShellVerb.PoliceSet:
                return ["[error] " + Shell.ShellText.HeadlessSetError(Settings.EnvironmentOverrides.ShellPoliceVariable)];
            case Shell.ShellVerb.PoliceJurisdictionSet:
                return ["[error] " + Shell.ShellText.HeadlessJurisdictionError];   // 2026-12-04: no variable sets it
            case Shell.ShellVerb.IsolationNetworkSet:
                return ["[error] " + Shell.ShellText.HeadlessNetworkError];   // 2026-12-09 (Item #1): no variable sets it either
            case Shell.ShellVerb.Doctor when parsed.Try:
                return ["[error] " + Shell.ShellText.HeadlessTryError];   // 2026-12-04: headless has no /cmd
            case Shell.ShellVerb.Doctor:
                report = await ShellReports.DoctorAsync(inputs, NoShellSpinner.Instance, cancellationToken).ConfigureAwait(false);
                break;
            case Shell.ShellVerb.Check:
                var (check, error) = await ShellReports.CheckAsync(inputs, parsed.Value, NoShellSpinner.Instance, cancellationToken).ConfigureAwait(false);
                if (check is null)
                {
                    return ["[error] " + error];
                }

                report = check;
                break;
            default:
                report = await ShellReports.EnvAsync(inputs, cancellationToken).ConfigureAwait(false);
                break;
        }

        var lines = new List<string> { "[notice] " + report.HeadingPlain };
        lines.AddRange(report.Lines.Where(line => line.Plain.Trim().Length > 0).Select(line => (line.Warning ? "[warning] " : "[notice] ") + line.Plain));
        return lines;
    }

    /// <summary>
    /// <c>/bench</c> headless (2026-09-28): the screen's words — the listing or a run with a <c>[notice]</c>
    /// line per test as it finishes (a fail's answer under it) and the table after as plain markdown — saved to the
    /// profile's <c>tests.json</c> as the screen saves it. Ctrl+C stops a run; what finished is shown and saved.
    /// </summary>
    private async Task HeadlessBenchAsync(LlmSession session, string args, WorkingDirectory files, Func<Task> forgetConversation, CancellationToken cancellationToken)
    {
        var history = new Bench.BenchHistory(_settings.ProfileDirectory);
        if (args.Length == 0)
        {
            string? model = session.Endpoint?.ModelId;
            string? level = session.Assistant is { } shown ? Bench.BenchText.ReasoningWord(shown.Reasoning) : null;   // the next run's level (2026-11-27)
            var latest = model is null ? new Dictionary<string, (Bench.BenchResult, DateTimeOffset)>()
                : level is null ? history.Latest(model) : history.Latest(model, level);
            await HeadlessLineAsync(Bench.BenchText.Listing(latest, model, level)).ConfigureAwait(false);
            return;
        }

        if (Bench.BenchText.IsHistoryWord(args))
        {
            await HeadlessLineAsync("[error] " + Bench.BenchText.HistoryGone).ConfigureAwait(false);
            return;
        }

        if (Bench.BenchText.IsForgetWord(args))
        {
            await HeadlessBenchForgetAsync(history, Bench.BenchText.ForgetRest(args)).ConfigureAwait(false);
            return;
        }

        if (Bench.BenchText.IsExportWord(args))
        {
            // 2026-12-29: the same workbook, into the run's working folder; no server needed.
            var (line, failed) = Bench.BenchExport.Run(args, history, files, _time);
            await (failed ? HeadlessLineAsync("[error] " + line) : HeadlessNoticeLineAsync("[notice] " + line)).ConfigureAwait(false);
            return;
        }

        if (Bench.BenchText.IsMissingWord(args))
        {
            await HeadlessBenchMissingAsync(session, history, forgetConversation, cancellationToken).ConfigureAwait(false);
            return;
        }

        var tests = Bench.BenchCatalog.Resolve(args);
        if (tests.Count == 0)
        {
            await HeadlessLineAsync("[error] " + Bench.BenchText.UnknownTest(args)).ConfigureAwait(false);
            return;
        }

        if (session.Assistant is not { } assistant || session.Endpoint is not { } endpoint)
        {
            await HeadlessLineAsync(HeadlessReplyPrefix + HeadlessNoAssistantReply).ConfigureAwait(false);
            return;
        }

        // A run starts from a clean slate, as the screen's does (2026-09-30): the conversation forgotten first.
        await forgetConversation().ConfigureAwait(false);
        var context = new Bench.BenchContext(session.ContextLength?.Tokens) { Unique = Bench.BenchContext.NewUnique() };
        await Bench.BenchRunner.MeasureAsync(assistant, endpoint, tests, context, cancellationToken).ConfigureAwait(false);   // before the line that says the size (2026-12-24)
        string? noResponseFormat = Bench.BenchText.NoResponseFormat(endpoint);
        if (tests.Any(t => t.SizedToWindow))
        {
            await HeadlessNoticeLineAsync("[notice] " + Bench.BenchText.ContextLine(context, tests)).ConfigureAwait(false);
        }

        var run = Bench.BenchRunner.NewRun(assistant, endpoint, context, _time);
        try
        {
            foreach (var test in tests)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var result = await Bench.BenchRunner.RunOneAsync(assistant, test, context, noResponseFormat, _time, cancellationToken).ConfigureAwait(false);
                context.After(result);
                run.Results.Add(result);
                await HeadlessNoticeLineAsync("[notice] " + Bench.BenchText.ResultLine(result)).ConfigureAwait(false);
                if (Bench.BenchText.AnswerLine(result) is { } answer)
                {
                    await HeadlessNoticeLineAsync("[notice] " + answer).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            run.Cancelled = true;
            await HeadlessNoticeLineAsync("[notice] " + Bench.BenchText.Cancelled(run.Results.Count, tests.Count)).ConfigureAwait(false);
        }

        if (run.Results.Count > 0)
        {
            await HeadlessLineAsync(HeadlessReplyPrefix + Bench.BenchText.Summary(run, history.Previous(run))).ConfigureAwait(false);
            if (!history.Append(run))
            {
                await HeadlessNoticeLineAsync("[notice] " + Bench.BenchText.NotSaved).ConfigureAwait(false);
            }
        }

        DiagnosticLog.Info(Bench.BenchText.LogCategory, $"/bench {args}: {run.Passed}/{run.Counted} passed on {run.Model}{(run.Cancelled ? ", canceled" : "")}.");
    }

    /// <summary>
    /// <c>/compact</c> headless, and the automatic one: the same <see cref="ConversationCompactor"/>
    /// as the screen, no spinner, Ctrl+C the only cancel; the outcome as one line of
    /// <see cref="CompactionText"/>, the failure line included, and — under <c>LLM compact show
    /// summary</c> (2026-09-21) — the detail lines the screen prints under its notice
    /// (<see cref="CompactionText.DetailLines"/>), empty otherwise.
    /// </summary>
    private async Task<(string Outcome, IReadOnlyList<string> Details)> CompactHeadlessAsync(LlmSession session, Assistant assistant, string? focus, int? autoPercent, CancellationToken cancellationToken)
    {
        string outcome;
        IReadOnlyList<string> details = [];
        try
        {
            var effective = EffectiveSettings;
            var result = await ConversationCompactor.RunAsync(assistant, session.Usage, CompactType.Resolve(effective), effective.LlmCompactKeepRecent, focus, cancellationToken, pruneRecent: autoPercent is not null, protectSkills: SkillCompactMode.Resolve(effective)).ConfigureAwait(false);
            outcome = result is null ? CompactionText.NothingToCompact : CompactionText.Notice(result, autoPercent);
            if (result is not null && effective.LlmCompactShowSummary)
            {
                details = CompactionText.DetailLines(result);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            outcome = CompactionText.Cancelled;
        }
        catch (Exception ex)
        {
            outcome = CompactionText.FailedPrefix + assistant.ExplainFailure(ex);
            // A summarizer request refused as too long names the server's window (2026-11-10, review P17-2), said before the failure.
            if (session.ServerLimitNoticeFor(ex) is { } said)
            {
                await HeadlessNoticeLineAsync("[notice] " + said).ConfigureAwait(false);
            }
        }

        // The same line the screen logs for its compacts (2026-09-19).
        DiagnosticLog.Info("Llm", outcome);
        return (outcome, details);
    }

    /// <summary>
    /// What the session store keeps of a headless turn: the streamed reply, the trace (the model's own tool calls, their names, the skills loaded, the
    /// errors), whether Ctrl+C cut it, and since 2026-10-18 whether it failed (an error notice seen, or a thrown failure: the Ralph loop's retry rule).
    /// </summary>
    private readonly record struct HeadlessTurn(string Reply, TurnTrace Trace, bool Cancelled, bool Failed = false, TurnFailure Failure = TurnFailure.None);

    /// <summary>
    /// One turn on the headless writer: <c>Neon: </c> then every delta as it arrives (flushed, so
    /// a pipe sees tokens live), tool activity and notices on their own bracketed lines, and a
    /// newline at the end. Cancellation ends the line with <c>(cancelled)</c>. The opening calls'
    /// <c>[tool]</c> lines (the first turn of a conversation) come <em>before</em> the prefix,
    /// so <c>Neon: </c> and the reply stay on one line for a script that splits on it.
    /// One headless turn with pictures (2026-10-18, a plan's reference pictures). <paramref name="loopPass"/>: an audit or Ralph pass, whose
    /// own stop line says how to go on (2026-10-30, review F96: a stopped call's notice leaves out "ask again" there).
    /// </summary>
    private async Task<HeadlessTurn> RunHeadlessTurnAsync(LlmSession session, Assistant assistant, string text, IReadOnlyList<ImageAttachment> images, bool loopPass, CancellationToken cancellationToken)
    {
        await using var events = assistant.RunTurnAsync(text, images, cancellationToken).GetAsyncEnumerator(cancellationToken);
        bool prefixed = false;
        var reply = new StringBuilder();
        var trace = new TurnTrace();
        bool cancelled = false;
        bool failed = false;
        // The last error notice's kind (2026-11-17), as the screen keeps it: a loop's pass retries a server blip once, follows up one the tool cap ended.
        var failure = TurnFailure.None;

        try
        {
            while (await events.MoveNextAsync().ConfigureAwait(false))
            {
                // The model's thinking is the TUI's to show (LLM show thinking, 2026-09-26), and so is a call's progress (2026-10-29): stdout
                // carries the reply alone.
                if (events.Current is TurnEvent.ThinkingDelta or TurnEvent.ToolWriting)
                {
                    continue;
                }

                if (!prefixed && !Assistant.IsOpeningEvent(events.Current))
                {
                    await WriteHeadlessPrefixAsync().ConfigureAwait(false);
                    prefixed = true;
                }

                trace.Observe(events.Current);
                switch (events.Current)
                {
                    case TurnEvent.TextDelta delta:
                        reply.Append(delta.Text);
                        await HeadlessReplyTextAsync(delta.Text).ConfigureAwait(false);
                        break;
                    case TurnEvent.ToolCall call:
                        await HeadlessNoticeLineAsync($"[tool] {call.Name} {call.ArgumentsJson}").ConfigureAwait(false);
                        break;
                    case TurnEvent.ToolResult result:
                        await HeadlessNoticeLineAsync($"[tool] {result.Name} -> {result.Text}").ConfigureAwait(false);
                        // The command's own shell lines (the grants notice, the admin drop) right after its result, not after the answer.
                        foreach (string shellNotice in TakeHeadlessShellNotices())
                        {
                            await HeadlessNoticeLineAsync("[notice] " + shellNotice).ConfigureAwait(false);
                        }

                        break;
                    case TurnEvent.Notice notice:
                        failed |= notice.IsError;
                        if (notice.IsError)
                        {
                            failure = notice.Failure;
                        }

                        // A reply with no answer (only thinking, 2026-11-30, the user's pick) is an [error] line, so the run exits 4 and a script
                        // sees there was none; not a failed turn, so a loop's pass is judged as on the screen.
                        await HeadlessNoticeLineAsync((notice.IsError || notice.NoAnswer ? "[error] " : "[notice] ") + TurnText.Shown(notice, loopPass)).ConfigureAwait(false);
                        break;
                    case TurnEvent.Usage usage:
                        // Tallied for the automatic compact's share; nothing is printed.
                        session.Usage.Add(usage.Tokens);
                        break;
                    case TurnEvent.Compacted compacted:
                        // The mid-turn guard summarised (2026-09-28), or pruned the older turns (after a too-long answer, 2026-11-09, or past
                        // the ceiling, 2026-11-10): a summary billed like the automatic compact; the prune leaves the tally alone (review P8-3:
                        // the request after it sets the context figure), one notice line.
                        if (compacted.Result.Summarised || compacted.Result.Usage is not null)
                        {
                            session.Usage.AddCompaction(compacted.Result.Usage);
                        }

                        await HeadlessNoticeLineAsync("[notice] " + (compacted.ThisTurn ? CompactionText.TurnNotice(compacted.Result, compacted.Percent) : CompactionText.Notice(compacted.Result, compacted.Percent))).ConfigureAwait(false);
                        break;
                    case TurnEvent.PicturesRefused:
                        // The model refused pictures (2026-11-22, the review's #39): none for the rest of the run, said once.
                        if (session.NotePicturesRefused() is { } refusedNotice)
                        {
                            await HeadlessNoticeLineAsync("[notice] " + refusedNotice).ConfigureAwait(false);
                        }

                        break;
                    case TurnEvent.ServerLimit limit:
                        // A smaller window the server named (2026-11-09): kept for this server and model (D4), which here is the rest of the
                        // run, since headless connects once; said once.
                        if (session.ServerLimitNoticeFor(limit.Tokens) is { } said)
                        {
                            await HeadlessNoticeLineAsync("[notice] " + said).ConfigureAwait(false);
                        }

                        break;
                }
            }

            if (!prefixed)
            {
                await WriteHeadlessPrefixAsync().ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            cancelled = true;
            DiagnosticLog.Info(Assistant.TurnCategory, ChatScreen.TurnEndedByAppTokenLog);
            if (!prefixed)
            {
                await WriteHeadlessPrefixAsync().ConfigureAwait(false);
            }

            await HeadlessNoticeLineAsync("(canceled)").ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A thrown failure (2026-10-18, the Ralph loop's retry rule): the screen's line and its rule (Assistant turns server failures into
            // notices; anything reaching here is ours), the run going on.
            failed = true;
            if (!prefixed)
            {
                await WriteHeadlessPrefixAsync().ConfigureAwait(false);
            }

            await HeadlessNoticeLineAsync("[error] " + ChatScreen.TurnFailedPrefix + Assistant.Explain(ex)).ConfigureAwait(false);
        }

        await EnsureHeadlessLineStartAsync().ConfigureAwait(false);
        ReportHeadlessLeftover(session);   // an advisor's embedded load, under a tool call, may have cleared the GPU
        await FlushHeadlessAsync().ConfigureAwait(false);
        return new HeadlessTurn(reply.ToString(), trace, cancelled, failed, failure);
    }

    /// <summary>How a headless <c>/claude</c> ended: the thread to resume next (null for none), the reply to log (null for none), its tokens.</summary>
    private readonly record struct HeadlessClaudeTurn(string? SessionId, string? Reply, TokenUsage Usage, bool Cancelled);

    /// <summary><c>Claude: </c>, ahead of a <c>/claude</c> reply on stdout, as <see cref="HeadlessReplyPrefix"/> is ahead of the local model's. Pinned.</summary>
    public const string HeadlessClaudePrefix = "Claude: ";

    /// <summary>
    /// <c>/claude</c> headless (2026-09-27): the screen's run over lines — the reply streamed after <see cref="HeadlessClaudePrefix"/>,
    /// each tool Claude used a <c>[tool]</c> line, the footer, a denial and a failure <c>[notice]</c> / <c>[error]</c> lines; the pair
    /// into the session's history, tagged; a lost resume tried once anew. <c>/claude new</c> drops the thread.
    /// </summary>
    private async Task<HeadlessClaudeTurn> HeadlessClaudeAsync(Claude.IClaudeCli claude, LlmSession session, string args, string? claudeSessionId, string root, CancellationToken cancellationToken)
    {
        if (args.Length == 0)
        {
            await HeadlessNoticeLineAsync("[error] " + Claude.ClaudeText.UsageError).ConfigureAwait(false);
            return new HeadlessClaudeTurn(claudeSessionId, null, default, false);
        }

        if (string.Equals(args, Claude.ClaudeText.NewWord, StringComparison.OrdinalIgnoreCase))
        {
            _headlessClaudeThread.Clear();   // a dropped thread is never replayed (2026-11-26), as the screen's
            await HeadlessNoticeLineAsync("[notice] " + Claude.ClaudeText.NewThreadNotice).ConfigureAwait(false);
            return new HeadlessClaudeTurn(null, null, default, false);
        }

        var effective = EffectiveSettings;
        bool resume = claudeSessionId is not null && !HeadlessPrivate;   // a private run never resumes Claude's thread (2026-11-25)
        string id = (HeadlessPrivate ? null : claudeSessionId) ?? Guid.NewGuid().ToString("D");
        // A private run's thread goes first instead (2026-11-26, the review's #29), as the screen's: Claude Code keeps nothing of it between calls.
        string sent = HeadlessPrivate && Claude.ClaudeServerInput.Preamble(_headlessClaudeThread) is { Length: > 0 } preamble ? preamble + "\n\n" + args : args;
        for (int attempt = 0; ; attempt++)
        {
            var level = Claude.ClaudePermission.Resolve(effective);
            var request = new Claude.ClaudeRequest(sent, id, resume, root, level, effective.ClaudeCodeExecutable,
                string.IsNullOrWhiteSpace(effective.ClaudeCodeModel) ? null : effective.ClaudeCodeModel.Trim(), Claude.ClaudeEffort.Resolve(effective.ClaudeCodeEffort), HeadlessPrivate,
                Isolated: Shell.ShellContainment.InForce(effective));
            var reply = new StringBuilder();
            Claude.ClaudeEvent.Result? result = null;
            bool prefixed = false;
            try
            {
                await foreach (var evt in claude.RunAsync(request, cancellationToken).WithCancellation(cancellationToken).ConfigureAwait(false))
                {
                    switch (evt)
                    {
                        case Claude.ClaudeEvent.TextDelta delta:
                            reply.Append(delta.Text);
                            string shown = delta.Text;
                            if (!prefixed)
                            {
                                // A block after a tool line starts with the parser's paragraph break: the prefix is the break here.
                                shown = shown.TrimStart('\r', '\n');
                                await EnsureHeadlessLineStartAsync().ConfigureAwait(false);
                                await WriteHeadlessPrefixAsync(HeadlessClaudePrefix).ConfigureAwait(false);
                                prefixed = true;
                            }

                            await HeadlessReplyTextAsync(shown).ConfigureAwait(false);
                            break;
                        case Claude.ClaudeEvent.ToolActivity tool:
                            await HeadlessNoticeLineAsync("[tool] " + Claude.ClaudeText.ToolNote(tool.Name, tool.Detail)).ConfigureAwait(false);
                            prefixed = false;
                            break;
                        case Claude.ClaudeEvent.RateLimit limit:
                            session.PlanLimits.Note(limit.Limit);   // the same plan as the Claude Code server's (2026-12-11)
                            break;
                        case Claude.ClaudeEvent.Result end:
                            result = end;
                            break;
                    }
                }
            }
            catch (Claude.ClaudeStartException ex)
            {
                await HeadlessNoticeLineAsync("[error] " + ex.Message).ConfigureAwait(false);
                return new HeadlessClaudeTurn(claudeSessionId, null, default, false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                await HeadlessNoticeLineAsync("(canceled)").ConfigureAwait(false);
                AddClaudeExchange(session, args, reply);
                return new HeadlessClaudeTurn(claudeSessionId, reply.Length > 0 ? reply.ToString() : null, default, true);
            }

            await EnsureHeadlessLineStartAsync().ConfigureAwait(false);
            if (result is { } done)
            {
                session.Usage.AddClaude(done.Usage, done.CostUsd);
            }

            if (result is null or { IsError: true })
            {
                string error = result?.Error ?? Claude.ClaudeText.UnknownFailure;
                if (resume && attempt == 0 && reply.Length == 0 && error.Contains("No conversation found", StringComparison.OrdinalIgnoreCase))
                {
                    await HeadlessNoticeLineAsync("[notice] " + Claude.ClaudeText.ResumeLostNotice).ConfigureAwait(false);
                    resume = false;
                    id = Guid.NewGuid().ToString("D");
                    continue;
                }

                await HeadlessNoticeLineAsync("[error] " + Claude.ClaudeText.Failed(error)).ConfigureAwait(false);
                return new HeadlessClaudeTurn(resume ? claudeSessionId : null, null, default, false);
            }

            if (reply.Length == 0 && result.Text.Length > 0)
            {
                reply.Append(result.Text);
                await HeadlessLineAsync(HeadlessClaudePrefix + result.Text).ConfigureAwait(false);
            }

            if (result.Denied.Count > 0)
            {
                await HeadlessNoticeLineAsync("[notice] " + Claude.ClaudeText.DeniedNotice(result.Denied, Claude.ClaudePermission.Name(level))).ConfigureAwait(false);
            }

            await HeadlessNoticeLineAsync("[notice] " + Claude.ClaudeText.Footer(result.CostUsd, result.Usage)).ConfigureAwait(false);
            AddClaudeExchange(session, args, reply);
            if (HeadlessPrivate && reply.Length > 0)
            {
                // Only after a reply, as the screen adds its pair.
                _headlessClaudeThread.Add(new ChatMessage(ChatRole.User, args));
                _headlessClaudeThread.Add(new ChatMessage(ChatRole.Assistant, reply.ToString()));
            }

            return new HeadlessClaudeTurn(result.SessionId ?? id, reply.Length > 0 ? reply.ToString() : null, result.Usage, false);
        }
    }

    /// <summary>A private run's <c>/claude</c> exchanges, replayed ahead of the next one (2026-11-26); never saved, emptied at <c>/claude new</c>.</summary>
    private readonly List<ChatMessage> _headlessClaudeThread = new();

    /// <summary>The pair into the session's history, tagged as the screen tags it; nothing for an empty reply.</summary>
    private static void AddClaudeExchange(LlmSession session, string prompt, StringBuilder reply)
    {
        if (reply.Length > 0)
        {
            session.History.AddUser(Claude.ClaudeText.HistoryUser(prompt));
            session.History.AddAssistant(Claude.ClaudeText.HistoryReply(reply.ToString()));
        }
    }

    /// <summary>
    /// <c>/advisor</c> headless (2026-10-10): bare, the advisors as <c>[notice]</c> lines; with a name and a question, the answer under the
    /// advisor's name (<c>dba: …</c>) and the pair into the history, tagged, as the screen's. The answer with the advisor that gave it
    /// (2026-11-27, the last-3 review's #35, for the saved turn's stamp), or null when there is none.
    /// </summary>
    private async Task<(string Answer, AdvisorEntry Advisor)?> HeadlessAdvisorAsync(Llm.Tools.NeonAdvisorTool tool, LlmSession session, string args, CancellationToken cancellationToken)
    {
        var effective = EffectiveSettings;
        var advisors = Advisors.AdvisorRoster.Shown(effective.AdvisorList);   // the off ones last, marked (2026-11-27)
        if (args.Trim().Length == 0)
        {
            if (advisors.Count == 0)
            {
                await HeadlessNoticeLineAsync("[notice] " + Advisors.AdvisorText.NoAdvisorsNotice).ConfigureAwait(false);
                return null;
            }

            await HeadlessNoticeLineAsync("[notice] " + Advisors.AdvisorText.ListHeading).ConfigureAwait(false);
            // In columns, with the model each answers on where the session knows it (2026-11-22), as the screen's.
            string home = _settings.StorageDirectory;
            var lines = advisors.Select(entry => (entry, Advisors.AdvisorServer.Read(home, entry.Profile, session.LinkedModelOf, s => session.ReasoningChoicesFor(s, linked: true)), Profiles.Exists(home, entry.Profile))).ToList();
            foreach (string line in Advisors.AdvisorText.ListLines(lines))
            {
                await HeadlessNoticeLineAsync("[notice] " + line).ConfigureAwait(false);
            }

            return null;
        }

        // templates and new <template> [<name>] (2026-11-22), as the screen's: ahead of the usage line and the no-advisors error, never a
        // side turn saved. A problem with a home template is a warning, which headless forwards.
        var scan = Advisors.AdvisorTemplates.All(_settings.StorageDirectory);
        if (Advisors.AdvisorText.ParseSetup(args, scan.Ids.ToHashSet(StringComparer.OrdinalIgnoreCase)) is { } setup)
        {
            if (setup.Kind == Advisors.AdvisorSetupKind.Templates)
            {
                Advisors.AdvisorTemplates.Report(scan);
                foreach (string line in Advisors.AdvisorText.TemplateListLines(scan))
                {
                    await HeadlessNoticeLineAsync("[notice] " + line).ConfigureAwait(false);
                }

                return null;
            }

            if (setup.Kind == Advisors.AdvisorSetupKind.List)
            {
                // /advisor list (2026-11-23) opens a pane on the PC's screen; headless names the bare form instead, an error line (exit 4).
                await HeadlessNoticeLineAsync("[error] " + Advisors.AdvisorText.ListNeedsScreen).ConfigureAwait(false);
                return null;
            }

            // A name of more than one word (2026-11-23, review #76), and a template the scan no longer finds (review #18): an error line each.
            if (setup.Kind == Advisors.AdvisorSetupKind.NewUsage || scan.Find(setup.Template) is not { } template)
            {
                await HeadlessNoticeLineAsync("[error] " + (setup.Kind == Advisors.AdvisorSetupKind.NewUsage
                    ? Advisors.AdvisorText.NewUsageError(setup.Template)
                    : Advisors.AdvisorText.TemplateGoneError(setup.Template))).ConfigureAwait(false);
                return null;
            }

            var made = Advisors.AdvisorFromTemplate.Create(_settings, template, setup.Name, advisorsOn: effective.Advisors);
            if (made.Error is { } madeError)
            {
                await HeadlessNoticeLineAsync("[error] " + madeError).ConfigureAwait(false);
            }

            if (made.Notice is { } madeNotice)
            {
                await HeadlessNoticeLineAsync("[notice] " + madeNotice).ConfigureAwait(false);
            }

            return null;
        }

        var (words, question) = Advisors.AdvisorText.Split(args);
        string? problem = question.Length == 0 ? Advisors.AdvisorText.UsageError
            : advisors.Count == 0 ? Advisors.AdvisorText.ForUser(Advisors.AdvisorText.NoAdvisorsError)
            : null;
        var pick = Advisors.AdvisorRoster.Pick(advisors, words);
        var advisor = pick.Found;
        problem ??= advisor is not null ? null
            : pick.OffOne is { } off ? Advisors.AdvisorText.OffRefusal(off.Profile)
            : Advisors.AdvisorText.ForUser(pick.AllOff ? Advisors.AdvisorText.AllOffError : Advisors.AdvisorText.UnknownAdvisorError(words, pick.Candidates));
        if (problem is not null || advisor is null)
        {
            await HeadlessNoticeLineAsync("[error] " + problem).ConfigureAwait(false);
            return null;
        }

        var recent = Advisors.AdvisorRecent.Lines(session.History.Messages);   // always, as the screen's /advisor (2026-10-10, the user's call)
        string answer = await tool.AskAsync(advisor!, question, "", recent, effective, cancellationToken).ConfigureAwait(false);
        if (Advisors.AdvisorText.IsError(answer))
        {
            await HeadlessNoticeLineAsync("[error] " + Advisors.AdvisorText.ForUser(answer)).ConfigureAwait(false);
            return null;
        }

        await HeadlessNoticeLineAsync(advisor!.Profile + ": " + answer).ConfigureAwait(false);
        session.History.AddUser(Advisors.AdvisorText.HistoryUser(advisor.Profile, question));
        session.History.AddAssistant(Advisors.AdvisorText.HistoryReply(advisor.Profile, answer));
        return (answer, advisor);
    }

    /// <summary>
    /// <c>neon_advisor</c> headless (2026-10-10, the shape of the Claude Code advisor tool's headless view, retired later that day): each tool the advisor calls as a
    /// <c>[tool] dba › …</c> line and the footer as a <c>[notice]</c>; the question and the answer are the generic call and result lines.
    /// </summary>
    private sealed class HeadlessNeonAdvisorView(SidekickApp app) : Advisors.IAdvisorView
    {
        public void Began(AdvisorEntry advisor, string question, string avatar)
        {
        }

        public void Tool(AdvisorEntry advisor, string name, string detail) => app.HeadlessSyncLine("[tool] " + Advisors.AdvisorText.ToolNote(advisor.Profile, name, detail));

        public void Answered(AdvisorEntry advisor, string answer, string model, Llm.TokenUsage usage, string? warning, string avatar) =>
            app.HeadlessSyncLine("[notice] " + Advisors.AdvisorText.Footer(advisor.Profile, model, usage, warning));
    }

    /// <summary>
    /// The chosen Docker containers' switcher for a run (2026-10-02): the session's own <see cref="Docker.DockerSession"/> over the
    /// engine pipe the settings name (the <c>/docker</c> tools keep theirs), its readiness asked through the endpoint probe with
    /// the container's own key (its <c>Saved servers</c> entry's, or the variable's when it is the server in use, 2026-12-09). A test's own when it hands one in.
    /// </summary>
    private Docker.IDockerServers BuildDockerServers() =>
        _dockerServers?.Invoke() ?? new Docker.DockerServerHost(
            new Docker.DockerSession(() => EffectiveSettings, _dockerClient, _time, _environment.System),
            (url, container, ct) => _probe.ProbeAsync(url, ApiKeys.For(EffectiveSettings, Docker.DockerEndpoint.BaseUrl(container)), ct),
            _time);

    /// <summary>
    /// <c>Docker containers stop on exit</c> at the run's end (2026-10-02), under its own deadline rather than the app's token (which
    /// may be the one that ended the run): the names stopped; empty when off, this run started none, or anything went wrong (logged).
    /// </summary>
    private async Task<IReadOnlyList<string>> StopDockerAtExitAsync(LlmSession session, TimeSpan deadline)
    {
        try
        {
            using var budget = new CancellationTokenSource(deadline);
            return await session.StopDockerAtExitAsync(EffectiveSettings, budget.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DiagnosticLog.Warn(ChatScreen.AppCategory, "Docker containers stop on exit: " + Llm.Assistant.Explain(ex));
            return [];
        }
    }

    /// <summary>The exit's notice for a container it stopped (<c>Docker containers stop on exit</c>). Pinned.</summary>
    public static string DockerServerExitNotice(string name) => Docker.DockerText.Glyph + " stopped " + name + " (Docker containers stop on exit)";

    /// <summary>
    /// How long the window's close waits for <c>Docker containers stop on exit</c> (2026-10-02): inside the 5 s Windows gives a
    /// console process after <c>CTRL_CLOSE_EVENT</c>, and long enough for the list and the stop request. The engine finishes a
    /// stop whose request was dropped (moby's <c>containerStop</c> runs under <c>context.WithoutCancel</c>), kill after the
    /// timeout included, so a container still stopping when this runs out stops all the same.
    /// </summary>
    public static readonly TimeSpan CloseBudget = TimeSpan.FromSeconds(3);

    /// <summary>
    /// The log line as the window's close asks the engine to stop this run's containers (2026-11-11, the review: every one it keeps, with
    /// Docker containers one at a time off several). Pinned.
    /// </summary>
    public static string DockerServerClosingLine(IReadOnlyList<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        return Docker.DockerText.Glyph + " the window closed: asking Docker to stop " + string.Join(", ", names);
    }

    /// <summary>
    /// The log line as the console window closes on Windows (2026-10-24, the leftover process: an X close left nothing in the log,
    /// so a run that never ended could not be told from one closed by hand). Written before the close's work, so a stall in it
    /// still leaves the close on record.
    /// </summary>
    public const string WindowClosedLogLine = "Console window closed";

    /// <summary>The live screen's end at a signal close on a Mac (2026-11-06): <see cref="ChatScreen.GiveBackTerminal"/>; nothing when no screen runs (headless, a check mode).</summary>
    public void GiveBackTerminal() => _screen?.GiveBackTerminal();

    /// <summary>What the log says when giving the terminal back at a signal close didn't finish in time. Pinned.</summary>
    public const string TerminalBackLateLogLine = "The terminal wasn't given back in time at the close; `reset` in that window restores it.";

    /// <summary>
    /// How long the window's close on Windows waits for its work (<see cref="ConsoleClosing"/> under <see cref="CloseBudget"/>,
    /// the UNC unmounts, the settings' flush) before it ends the process all the same (2026-10-24, the leftover process): the 5 s
    /// Windows gives after <c>CTRL_CLOSE_EVENT</c> is the classic console's, and nothing confirms it under ConPTY or Windows
    /// Terminal, so the app no longer counts on it.
    /// </summary>
    public static readonly TimeSpan CloseDeadline = TimeSpan.FromSeconds(4);

    /// <summary>
    /// The console window closing (2026-10-02, the user's report: its X button never stopped the container): Program's
    /// <c>SIGHUP</c> registration, which is <c>CTRL_CLOSE_EVENT</c> on Windows, calls this on the console's control thread,
    /// and the process lives until it returns — no <c>finally</c> of the run's will. With <c>Docker containers stop on exit</c> on
    /// and any container this run started, the stops are asked under <see cref="CloseBudget"/>. Blocks; never throws. Nothing when no run is live.
    /// On a Mac (2026-10-07, the embedded LLM there) it also takes <c>SIGTERM</c> and <c>SIGQUIT</c>, and kills the embedded
    /// servers first (<see cref="KillEmbeddedAtExit"/>): no job object ends them with the app there.
    /// </summary>
    public void ConsoleClosing()
    {
        if (OperatingSystem.IsMacOS())
        {
            KillEmbeddedAtExit();
        }

        if (_liveSession is not { } session || !EffectiveSettings.DockerServerStopOnExit || session.DockerRunning is not { Count: > 0 } names)
        {
            return;
        }

        try
        {
            DiagnosticLog.Info(ChatScreen.AppCategory, DockerServerClosingLine(names));
            foreach (string stopped in Task.Run(() => StopDockerAtExitAsync(session, CloseBudget)).GetAwaiter().GetResult())
            {
                DiagnosticLog.Info(ChatScreen.AppCategory, DockerServerExitNotice(stopped));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DiagnosticLog.Warn(ChatScreen.AppCategory, "Docker containers stop on exit: " + Llm.Assistant.Explain(ex));
        }
    }

    /// <summary>
    /// The embedded servers killed as the process is told to go (2026-10-07, the Mac port; the first of the three layers that
    /// keep a <c>llama-server</c> from outliving the app there, <see cref="EmbeddedLlm.LlamaGuard"/>): the kill switch's own
    /// <see cref="EmbeddedLlm.IEmbeddedLlm.Kill"/>, main and extras, at once. Windows needs none of it: its kill-on-close job
    /// (<see cref="EmbeddedLlm.ChildJob"/>) ends them however the app ends. Never throws.
    /// </summary>
    private void KillEmbeddedAtExit()
    {
        try
        {
            if (_liveSession?.Embedded is { } embedded && embedded.Kill() is { Count: > 0 } killed)
            {
                DiagnosticLog.Info(ChatScreen.AppCategory, "Signaled to exit: unloaded " + string.Join(", ", killed) + ".");
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DiagnosticLog.Warn(ChatScreen.AppCategory, "Embedded servers at exit: " + Llm.Assistant.Explain(ex));
        }
    }

    /// <summary>
    /// A Docker switch's step, headless (2026-10-02): a notice line, written as it happens (the connect awaits nothing between).
    /// The whale only where the line has none (2026-10-29): the switch's own steps carry it now (<see cref="Docker.DockerServerText"/>),
    /// while a chosen container's connect hands this every spinner label, and a clear's resume (<see cref="ConnectText.Connecting"/>) has none.
    /// </summary>
    private void HeadlessDockerPhase(string phase)
    {
        string line = phase.StartsWith(Docker.DockerText.Glyph, StringComparison.Ordinal) ? phase : Docker.DockerText.Glyph + " " + phase;
        HeadlessSyncLine("[notice] " + line);
    }

    /// <summary>
    /// The chosen containers a clear stopped though this run never started them (2026-10-26): before the embedded model or a server on this
    /// computer, or a bot's or an advisor's load. A notice each, once.
    /// </summary>
    private void ReportHeadlessLeftover(LlmSession session)
    {
        foreach (var leftover in session.TakeLeftoverStopped())
        {
            HeadlessDockerPhase(Docker.DockerServerText.LeftForThisComputer(leftover.Names, leftover.Embedded));
        }
    }

    /// <summary>The loaded profile's saved videos for a headless run (2026-10-07): made afresh each time, so a profile switch moves it.</summary>
    private YouTube.YouTubeLibrary HeadlessYouTubeLibrary() => new(_settings.ProfileDirectory, _time);

    /// <summary>
    /// <c>/avatar user|model</c> headless (2026-10-10): alone, the avatar said; <c>clear</c> clears it; an emoji sets it; words set the best of a
    /// search, as there is no picker to show its results. The line to print, <c>[error] </c> leading a refusal, the usage of a line that names
    /// neither among them (2026-12-28, the user's ask). The user's is in its own words (<see cref="Emojis.EmojiText.UserCurrent"/>).
    /// </summary>
    private string HeadlessAvatar(string args)
    {
        var catalog = Emojis.EmojiCatalog.Shipped;
        if (Emojis.AvatarCommand.ParseLine(args) is not var (target, verb, text))
        {
            return "[error] " + Emojis.AvatarCommand.UsageError;
        }

        bool user = target == Emojis.AvatarTarget.User;
        string current = Emojis.AvatarRules.Normalize(user ? _settings.Current.UserAvatar : _settings.Current.ModelAvatar);
        string? chosen = verb switch
        {
            Emojis.AvatarVerb.Clear => "",
            Emojis.AvatarVerb.Set => text,
            Emojis.AvatarVerb.Search => Emojis.EmojiSearch.Rank(text, catalog.Entries).FirstOrDefault()?.Emoji,
            _ => current,
        };
        if (chosen is null)
        {
            return "[error] " + Emojis.EmojiText.NoEmojiFor(text);
        }

        string Said(string avatar) => user ? Emojis.EmojiText.UserCurrent(avatar, catalog) : Emojis.EmojiText.Current(avatar, catalog);
        if (verb == Emojis.AvatarVerb.Show || chosen == current)
        {
            return chosen.Length == 0 && verb == Emojis.AvatarVerb.Clear ? (user ? Emojis.EmojiText.UserAlreadyNone : Emojis.EmojiText.AlreadyNone) : Said(current);
        }

        _settings.Update(d =>
        {
            if (user)
            {
                d.UserAvatar = chosen;   // empty for none (null is the default since 2026-10-13, 🙊 again since 2026-11-01)
            }
            else
            {
                d.ModelAvatar = chosen;
            }
        });
        if (chosen.Length > 0)
        {
            Emojis.EmojiPrefs.Load(_settings.ProfileDirectory).Picked(chosen);
        }

        return chosen.Length == 0 ? (user ? Emojis.EmojiText.UserCleared : Emojis.EmojiText.Cleared) : Said(chosen);
    }

    // The search as the screen's (2026-12-07): the API with a key, YouTube's page without one.
    private YouTube.YouTubeSearchRouter HeadlessYouTubeSearch() =>
        YouTube.YouTubeSearchRouter.Over(_web.Http, () => Web.BrowserIdentity.ForHttp(_web.Browser.Identify(EffectiveSettings.WebBrowserPath)), _time);

    /// <summary>
    /// Headless <c>/youtube search</c> (its switches checked over the saved choices, 2026-10-08) and <c>/youtube playlist &lt;id|link&gt;</c>
    /// (2026-10-08): the answer's text, a refusal led by <c>Error: </c>.
    /// </summary>
    private async Task<string> HeadlessYouTubeAsync(YouTube.YouTubeCommandLine line, string? key, CancellationToken cancellationToken)
    {
        var api = HeadlessYouTubeSearch();
        if (line.Verb == YouTube.YouTubeVerb.Playlist)
        {
            var listed = await api.PlaylistAsync(line.PlaylistId!, YouTube.YouTubeDataApi.MaxPlaylistEntries, key ?? "", cancellationToken).ConfigureAwait(false);
            return listed.Ok ? YouTube.YouTubeText.PlaylistEntries(listed.Playlist!, listed.Entries) : YouTube.YouTubeText.Failure(listed.Failure, listed.Detail);
        }

        var (filters, error) = (line.Choices ?? YouTube.YouTubeSearchChoices.None).Resolve(EffectiveSettings, _time.GetUtcNow());
        if (filters is null)
        {
            return error!;
        }

        int count = YouTube.YouTubeDataApi.DefaultCount(EffectiveSettings);
        var found = await api.SearchAsync(line.Text, count, filters, key ?? "", cancellationToken).ConfigureAwait(false);
        return YouTube.YouTubeText.WithNote(found.Note, found.Ok ? YouTube.YouTubeText.Results(line.Text, found.Hits.Take(count).ToList(), filters.Kind) : YouTube.YouTubeText.Failure(found.Failure, found.Detail));
    }

    /// <summary>
    /// Headless <c>/youtube save &lt;id|link&gt;</c>, <c>unsave &lt;n|id|link&gt;</c> and <c>list</c> (2026-10-07; <c>saved</c> until 2026-10-08): the answer's lines, a
    /// refusal led by <c>Error: </c>. With no window, a bare <c>save</c> has nothing to save, nor <c>save playlist</c>. <c>list --clear</c> (2026-10-08) asks
    /// nothing: there is no pane to ask on, and the switch typed is the act. A playlist's id, link or channel saves it (2026-11-08).
    /// </summary>
    private async Task<IReadOnlyList<string>> HeadlessSavedVideosAsync(YouTube.YouTubeCommandLine line, CancellationToken cancellationToken)
    {
        var library = HeadlessYouTubeLibrary();
        var api = new YouTube.YouTubeDataApi(_web.Http);
        var lookup = YouTube.YouTubeTitles.Lookup(api, () => EffectiveSettings);
        var playlistLookup = YouTube.YouTubeTitles.PlaylistLookup(api, () => EffectiveSettings);
        if (line.Verb == YouTube.YouTubeVerb.Save)
        {
            // A playlist by the text typed, not its bare id: a link's index=, v= and t= are where it is saved at (2026-11-08, the review).
            return line.PlaylistId is { } list
                ? [await Llm.Tools.YouTubeSaveTool.AddPlaylistAsync(library, null, list == Llm.Tools.YouTubeSaveTool.Current ? list : line.Text, playlistLookup, cancellationToken).ConfigureAwait(false)]
                : [await Llm.Tools.YouTubeSaveTool.AddAsync(library, null, line.VideoId ?? "", lookup, cancellationToken).ConfigureAwait(false)];
        }

        if (line.Verb == YouTube.YouTubeVerb.Unsave)
        {
            return [Llm.Tools.YouTubeSaveTool.Remove(library, null, line.Text)];
        }

        if (line.Verb == YouTube.YouTubeVerb.ClearSaved)
        {
            return [YouTube.YouTubeText.ClearAnswer(library.Clear())];
        }

        await YouTube.YouTubeTitles.FillMissingAsync(library, lookup, playlistLookup, cancellationToken).ConfigureAwait(false);
        var videos = library.List();
        return videos.Count == 0 ? [YouTube.YouTubeText.NoneSaved] : YouTube.YouTubeText.SavedList(videos).Split('\n');
    }

    /// <summary>
    /// The MCP session's queued notices as headless lines (2026-11-19, feature idea #30): after each turn and before each line is read,
    /// a reconnect or a changed tool list as <c>[notice]</c>, a server that didn't come back as <c>[error]</c>.
    /// </summary>
    private async Task HeadlessMcpNoticesAsync(McpSession mcp)
    {
        foreach (var (text, error) in mcp.TakeNotices())
        {
            // A server not back is a warning (2026-11-22, the review's #24): the turn was answered without it, so it fails nothing.
            await HeadlessNoticeLineAsync((error ? "[warning] " : "[notice] ") + text).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The interactive screen: the chat loop in <see cref="ChatScreen"/>, over one
    /// <see cref="LlmSession"/>, one <see cref="SpeechSession"/> and one <see cref="VoiceSession"/>
    /// that live as long as the screen. Headless never constructs speech or voice: stdout is its
    /// whole interface.
    /// </summary>
    private async Task<int> RunInteractiveAsync(CancellationToken cancellationToken)
    {
        await using var embedded = _embeddedLlm?.Invoke(() => HuggingFace.HfHub.Key(EffectiveSettings));
        await using var claudeServer = _claudeServerFactory();
        _claudeServer = claudeServer;
        using var dockerServers = BuildDockerServers();
        using var session = new LlmSession(_probe, _contextProbe, _chatClientFactory, _time, _samplingProbe, embedded, claudeServer, ClaudeCliOffered, dockerServers) { PlanLimits = _planLimits, LmStudio = new LmStudio(_contextProbe.Http, _modelHttpClient) };
        using var speech = new SpeechSession(_synthesizerFactory, _playbackFactory, new ModelStore(ModelsDirectory, _modelHttpClient));
        using var voice = BuildVoiceSession();
        // The MCP servers' session (2026-09-20), disposed after the screen: its stdio children end once the alternate buffer is left.
        await using var mcp = new McpSession(_settings, _mcpTransport, _time);
        // The interactive keys come from the injected input when there is one (the real console's
        // own buffer, mouse included), else from the console's Input (a TestConsole's, or Spectre's).
        // The real console's input also owns the mouse: the input line takes it while a draft is
        // on the row and hands it back to the terminal otherwise, so the terminal's own selection
        // and right-click copy work whenever there is nothing to click into.
        var mouse = _input as IMouseInput;
        var screen = new ChatScreen(_console, _settings, () => EffectiveSettings, OverriddenBy, session, speech, new KeySource(_input ?? _console.Input, time: _time), voice, PersonaFile.OpenInEditor, RenderScreen, _time, _geometry, _clipboard, mouse is null ? null : mouse.Capture, _copyToClipboard, clipboardImage: _clipboardImage, web: _web, setTitle: _setTitle, externalSkills: _externalSkills, holdWheel: mouse is null ? null : mouse.HoldWheel, splash: SplashImages.Source, editDraft: PersonaFile.EditAndWaitAsync, mcp: mcp, environment: _environment.System, logFile: _options.LogPath is { } logPath ? Path.GetFullPath(logPath) : null, comfyClient: _comfyClient, openImage: PersonaFile.OpenImage, claude: _claude, openViewer: _openViewer, viewPicture: _viewPicture, followViewer: _followViewer, haClient: _haClient, haWire: _haWire, printSpooler: _printSpooler, perfSource: _perfSource, frames: _frames, dockerClient: _dockerClient, camera: _camera, liveView: _liveView, showShot: _showShot, openLogWindow: _openLogWindow, openLogWindowBehind: _openLogWindowBehind, openViewerBehind: _openViewerBehind, closeLogWindow: _closeLogWindow, closeViewer: _closeViewer, openTerminal: OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? PersonaFile.OpenTerminal : null, openCode: OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? PersonaFile.OpenCode : null, screenSystem: _screenSystem, hotkeyProbe: _hotkeyProbe, shortcutWriter: _shortcutWriter, openThumbs: _openThumbs, followThumbs: _followThumbs, showInViewer: _showInViewer, moveViewer: _moveViewer, closeThumbs: _closeThumbs, closeWindows: _closeWindows, waitLiveClosed: _waitLiveClosed, openProcessWindow: _openProcessWindow, openDockerLogWindow: _openDockerLogWindow, closeDockerLogWindow: _closeDockerLogWindow, videoPlayer: _videoPlayer, browserWindow: _browserWindow, browserDownloads: _browserDownloads, webUiHost: _webUiHost, eventLogSystem: _eventLogSystem, unifiedLog: _unifiedLog, recycleBin: _recycleBin, pinger: _pinger, serviceSystem: _serviceSystem, taskSystem: _taskSystem, directorySystem: _directorySystem, joinedDomain: _joinedDomain, tonePlayback: _playbackFactory, ralphVerifier: _ralphVerifier, monitorSystem: _monitorSystem, checkpoints: _checkpoints, tailscaleServe: _tailscaleServe, tailscaleSetup: _tailscaleSetup, updater: _updater?.Invoke(), midiSystem: _midiSystem, shellContainer: _shellContainer, locateClaude: LocateClaude);
        if (mouse is not null)
        {
            mouse.ModeChanged = screen.FlushConsole;

            // The welcome splash's robot (2026-10-20): hover and focus straight to the pane, which asks for hover while it stands.
            mouse.PointerMoved = screen.PointerMoved;
            mouse.FocusChanged = screen.FocusChanged;
            screen.UseHover(mouse.Hover);
            screen.GuardStaleClicks();
        }

        screen.DownloadsFolder = DownloadsFolder;
        // The load's one-time notices after the import's (2026-12-11, the hosted-providers plan: a saved server moved to its Frontier tab).
        screen.StartNotices = [.. StartNotices, .. _settings.TakeUpgradeNotices().Select(line => new Settings.SettingsReportLine(line))];   // --import-settings' report, shown after the first draw (2026-11-13)
        screen.StartSession = _options.ResumesSession ? new SessionAtStart(_options.SessionId, _options.SessionLast) : null;   // 2026-11-30, the user's ask
        screen.BareLaunchProfile = _environment.Profile ?? Profiles.DefaultName;
        _screen = screen;
        _liveSession = session;
        try
        {
            return await screen.RunAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            ExitLines = screen.ExitLines;   // the To carry on: lines (2026-11-30), printed by Program after the update's
            _liveSession = null;
            _screen = null;
            if (mouse is not null)
            {
                mouse.ModeChanged = null;
                mouse.PointerMoved = null;
                mouse.FocusChanged = null;
                mouse.Hover(false);
            }
        }
    }

    /// <summary>
    /// The picture the viewer's keys moved to (2026-09-28, <see cref="Viewer.PictureWindow.Browsed"/>, which <c>Program</c> points
    /// here): handed to the running screen's strip (<see cref="ChatScreen.ViewerBrowsed"/>); nothing outside the interactive
    /// screen. Any thread.
    /// </summary>
public void ViewerBrowsed(string path) => _screen?.ViewerBrowsed(path);

    /// <summary>
    /// A link the video window opens (2026-10-16, <c>YouTube › Open links in</c>; <c>Program</c> sets <c>VideoWindow.OpenLink</c> and
    /// <c>MacVideoWindows.OpenLink</c> to it): the screen routes it, and with no screen (headless, a check mode) <paramref name="defaultBrowser"/> has it.
    /// </summary>
    public void OpenVideoLink(string url, Action<string> defaultBrowser)
    {
        ArgumentNullException.ThrowIfNull(defaultBrowser);
        if (_screen is { } screen)
        {
            screen.RouteVideoLink(url, defaultBrowser);
        }
        else
        {
            defaultBrowser(url);
        }
    }

    /// <summary>The picture the thumbnail browser's user picked (2026-10-04, <see cref="Viewer.ThumbsWindow.Picked"/>): the running screen moves the viewer and the strip (<see cref="ChatScreen.ThumbsPicked"/>). Any thread.</summary>
    public void ThumbsPicked(string path, Viewer.FavoriteSetOpen? set) => _screen?.ThumbsPicked(path, set);

    /// <summary>The picture menu's Attach to the chat (2026-10-04, <see cref="Viewer.PictureMenu.Attach"/>): queued for the running screen's idle line, or its live row under a reply (2026-12-07). Any thread.</summary>
    public void AttachPicture(string path) => _screen?.AttachPicture(path);

    /// <summary>The picture menu's Print (2026-10-04, <see cref="Viewer.PictureMenu.Print"/>): queued for the running screen's idle line. Any thread.</summary>
    public void PrintPicture(string path) => _screen?.PrintPicture(path);

    /// <summary>The picture menus' Use as ComfyUI input… (2026-12-05): queued for the chat's idle line, or its live row under a reply (2026-12-07). A window's thread.</summary>
    public void ComfyInputPicture(string path) => _screen?.ComfyInputPicture(path);

    /// <summary>Whether the picture menus offer Use as ComfyUI input… now (2026-12-05): a ComfyUI URL and a workflow that takes a picture.</summary>
    public bool PictureComfyOffered => _screen?.ComfyInputOffered() ?? false;

    /// <summary>The loaded profile's splash folder (2026-11-23, <see cref="Viewer.PictureMenu.SplashFolder"/>): read at each press, so a profile switch is followed.</summary>
    public string PictureSplashFolder => _settings.ProfileSplashDirectory;

    /// <summary>The loaded profile's folder, whose favorites the windows mark (2026-11-29, <see cref="Viewer.PictureMenu.FavoritesProfile"/>): read at each use.</summary>
    public string FavoritesProfileDirectory => _settings.ProfileDirectory;

    /// <summary>Whether <c>Welcome splash</c> is <c>robot</c> in force (2026-11-23, <see cref="Viewer.PictureMenu.RobotSplash"/>).</summary>
    public bool PictureRobotSplash => UI.SplashMode.TryParse(EffectiveSettings.WelcomeSplashMode, out var style) && style == UI.SplashStyle.Robot;

    /// <summary>What a picture menu row did (2026-10-04, <see cref="Viewer.PictureMenu.Reported"/>), as a line in the running screen's chat. Any thread.</summary>
    public void PictureReported(string line, bool error) => _screen?.PictureReported(line, error);

    /// <summary>Whether the running screen is in a private conversation (review #88, <see cref="Viewer.PictureMenu.IsPrivate"/>). Any thread.</summary>
    public bool PictureIsPrivate() => _screen?.IsPrivateNow ?? false;

    /// <summary>A new file the picture menu's edit wrote (2026-11-26, <see cref="Viewer.PictureMenu.Created"/>): the running screen lists it. Any thread.</summary>
    public void PictureCreated(string source, string written) => _screen?.PictureCreated(source, written);

    /// <summary>The headless loop's last line in the log: <c>Headless exit: end of input</c>. Pinned.</summary>
    public static string HeadlessExitLogLine(string reason) => "Headless exit: " + reason;

    /// <summary>The category of the one startup block in the log.</summary>
    public const string StartupCategory = "Startup";

    /// <summary>
    /// Every stored secret typed in plain text encrypted before the first screen or turn, whatever each family's switch says: a secret on
    /// disk is the thing to fix, not only a secret about to be used. The interactive and headless modes only. One call for every family
    /// (2026-11-20, the mcp-ask review's #95; each family's own pass since its day): <c>sql.json</c> (later on 2026-09-23, the user's ask),
    /// <c>oracle.json</c> and <c>mysql.json</c> (2026-09-30), <c>postgres.json</c> (2026-10-04), <c>unc.json</c>'s runas passwords
    /// (2026-09-30), <c>eventlog.json</c>, <c>services.json</c>, <c>tasks.json</c> and <c>ad.json</c> (2026-10-15), and <c>mcp.json</c>'s
    /// tokens (2026-11-19, feature idea #29).
    /// </summary>
    private void EncryptStoredSecrets()
    {
        string home = _settings.StorageDirectory;
        Sql.SqlConfigFile.EncryptAll(home);
        Oracle.OracleConfigFile.EncryptAll(home);
        MySql.MySqlConfigFile.EncryptAll(home);
        Postgres.PostgresConfigFile.EncryptAll(home);
        Unc.UncConfigFile.EncryptAll(home);
        EventLog.EventLogConfigFile.EncryptAll(home);
        Services.ServiceConfigFile.Family.EncryptAll(home);
        Tasks.TaskConfigFile.Family.EncryptAll(home);
        ActiveDirectory.DirectoryConfigFile.EncryptAll(home);
        Mcp.McpConfigFile.EncryptAll(home);
    }

    /// <summary><c>/net</c> headless (2026-10-15): its lines, the model's refusal note after them.</summary>
    private static async Task<(IReadOnlyList<string> Lines, bool Failed)> NetLinesAsync(Network.NetworkAccess access, string args, CancellationToken cancellationToken)
    {
        var result = await Network.NetworkCommand.RunAsync(access, args, cancellationToken).ConfigureAwait(false);
        return (result.Note is { } note ? [.. result.Lines, note] : result.Lines, result.Failed);
    }

    private static async Task<(IReadOnlyList<string> Lines, bool Failed)> ServiceLinesAsync(Services.ServiceAccess access, string args, CancellationToken cancellationToken)
    {
        var result = await Services.ServiceCommand.RunAsync(access, args, cancellationToken).ConfigureAwait(false);
        return (result.Lines, result.Failed);
    }

    private static async Task<(IReadOnlyList<string> Lines, bool Failed)> TaskLinesAsync(Tasks.TaskAccess access, string args, CancellationToken cancellationToken)
    {
        var result = await Tasks.TaskCommand.RunAsync(access, args, cancellationToken).ConfigureAwait(false);
        return (result.Lines, result.Failed);
    }

    /// <summary>Headless <c>/ad</c>: the card unbounded; <c>to:</c> saves into the run's working directory (2026-10-15, the AD gaps plan).</summary>
    private static async Task<(IReadOnlyList<string> Lines, bool Failed)> AdLinesAsync(ActiveDirectory.DirectoryAccess access, string args, WorkingDirectory files, CancellationToken cancellationToken)
    {
        var result = await ActiveDirectory.DirectoryCommand.RunAsync(access, args, cancellationToken, () => files).ConfigureAwait(false);
        return (result.Lines, result.Failed);
    }

    /// <summary>
    /// The run's opening lines in the log, once the mode is known and (interactive, headless) the
    /// console echo is off: the process facts and this launch's flags (<see cref="StartupLogLine"/>),
    /// the environment variables in force (<see cref="EnvironmentOverrides.Describe"/>, under
    /// <c>Environment</c>) and the settings that are not the defaults
    /// (<see cref="AppSettings.NotDefaultLogLine"/>, Debug under <c>Settings</c> — the effective
    /// snapshot, so a flag's or a variable's value shows as the setting it became).
    /// </summary>
    private void LogStartup()
    {
        var facts = AboutFacts.Runtime(Version, _settings.StorageDirectory, _settings.ProfileDirectory, ModelsDirectory);
        DiagnosticLog.Info(StartupCategory, StartupLogLine(facts, _options, _settings.ProfileName, _console.Profile.Width, _console.Profile.Height, SinceProcessStart()));
        if (_environment.Describe() is { } overrides)
        {
            DiagnosticLog.Info(EnvironmentOverrides.Category, EnvironmentLogLine(overrides));
        }

        DiagnosticLog.Debug(AppSettings.Category, AppSettings.NotDefaultLogLine(SettingsDiff.NotDefault(EffectiveSettings)));
    }

    /// <summary>
    /// <c>NeonSidekick 0.2.0 (native, .NET 10.0.0, x64, Microsoft Windows 10.0.26200), mode interactive,
    /// flags --cwd D:\x, home C:\…\.neonsidekick, profile neon, console 240×60</c>; without a value
    /// flag the <c>flags</c> part reads <c>no flags</c>. With <paramref name="sinceStart"/> (2026-12-02, so a slow launch before the log
    /// opens shows up) it ends <c>, 412 ms after the process started</c>.
    /// </summary>
    public static string StartupLogLine(AboutFacts facts, SidekickOptions options, string profile, int width, int height, TimeSpan? sinceStart = null)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(options);
        string flags = options.Describe() is { } given ? "flags " + given : "no flags";
        string since = sinceStart is { } elapsed
            ? ", " + Math.Max(0, (long)elapsed.TotalMilliseconds).ToString(System.Globalization.CultureInfo.InvariantCulture) + " ms after the process started"
            : "";
        return $"{Name} {facts.Version} ({(facts.NativeAot ? "native" : "JIT")}, {facts.Framework}, {facts.Architecture}, {facts.Os}), mode {options.Mode}, {flags}, home {facts.HomeDirectory}, profile {profile}, console {width}×{height}{since}";
    }

    /// <summary>How long ago this process started (a read of its own start time, never a start), or null when it can't be read.</summary>
    private static TimeSpan? SinceProcessStart()
    {
        try
        {
            using var self = System.Diagnostics.Process.GetCurrentProcess();
            return DateTime.Now - self.StartTime;
        }
        catch (Exception e) when (e is InvalidOperationException or NotSupportedException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    /// <summary>The variables in force: <c>Overrides in force: NEONSIDEKICK_LLM_URL=…</c>.</summary>
    public static string EnvironmentLogLine(string overrides) => "Overrides in force: " + overrides;

    /// <summary>
    /// The production chat client for <paramref name="endpoint"/> (2026-09-27): the Anthropic API's own client on its host
    /// (<see cref="Llm.Anthropic.ClaudeApi.IsClaudeApi(Uri?)"/>), with the output cap and caching the effective settings
    /// hold at the connect; the Claude CLI's (<see cref="Claude.ClaudeCliChatClient"/>, 2026-09-30) on its sentinel, over this
    /// run's one process for the chat and a process of its own for a link (<see cref="ClaudeHostFor"/>, 2026-10-13); the OpenAI API's (<see cref="Llm.OpenAIPlatform.OpenAIApiChatClient"/>, 2026-10-03, the Responses API) on its host, with
    /// the output cap, organization and project held at the connect; the OpenAI-compatible one everywhere else. Every connect and every <c>/botchat</c> link
    /// comes through here, so the provider is the URL's wherever it came from. <paramref name="owner"/>'s profile (2026-10-10, for the
    /// profile advisors) is the linked profile whose own server this is: its caps and headers rather than
    /// the loaded profile's; null is the loaded profile, read live as before.
    /// </summary>
    private IChatClient DefaultChatClient(LlmEndpoint endpoint, LlmTimeouts timeouts, ChatClientFor owner)
    {
        var profile = owner.Profile;
        if (Claude.ClaudeCliEndpoint.IsClaudeCli(endpoint.BaseUrl))
        {
            var (host, owns) = ClaudeHostFor(owner, _claudeServer, _claudeServerFactory);
            var context = new Claude.ClaudeCliContext(
                () => Claude.ClaudeExecutable.Locate((profile ?? EffectiveSettings).ClaudeCodeExecutable, _environment.System, File.Exists),
                ClaudeCliDirectory, PlanLimits: _planLimits);
            return new Claude.ClaudeCliChatClient(endpoint, host, context, timeouts.Request, ownsHost: owns, ephemeral: owner.Ephemeral);
        }

        if (Llm.OpenAIPlatform.OpenAIApi.IsOpenAIApi(endpoint.BaseUrl))
        {
            var settings = profile ?? EffectiveSettings;
            return new Llm.OpenAIPlatform.OpenAIApiChatClient(
                endpoint, timeouts.Request, settings.OpenAIApiMaxTokens,
                Llm.OpenAIPlatform.OpenAIApi.Organization(settings), Llm.OpenAIPlatform.OpenAIApi.Project(settings), time: _time);
        }

        if (Llm.Gemini.GeminiApi.IsGeminiApi(endpoint.BaseUrl))
        {
            // Gemini's own API (2026-12-11, the hosted-providers plan's section 11), before the compatible fallthrough that would take its host.
            return new Llm.Gemini.GeminiChatClient(endpoint, timeouts.Request, time: _time);
        }

        if (Llm.Hosted.HostedProviders.For(endpoint.BaseUrl) is { Wire: Llm.Hosted.HostedWire.Compatible } hosted)
        {
            // OpenRouter (2026-12-11, the hosted-providers plan): the compatible client with the hosted wire's shape, repairs and one retry.
            return new OpenAICompatibleChatClient(endpoint, timeouts.Request,
                hosted: new Llm.Hosted.HostedShape(hosted), time: _time);
        }

        if (!Llm.Anthropic.ClaudeApi.IsClaudeApi(endpoint.BaseUrl))
        {
            return new OpenAICompatibleChatClient(endpoint, timeouts.Request);
        }

        var effective = profile ?? EffectiveSettings;
        return new Llm.Anthropic.AnthropicChatClient(endpoint, timeouts.Request, effective.AnthropicApiMaxTokens, effective.AnthropicApiPromptCaching, time: _time);
    }

    /// <summary>
    /// The Claude Code server's process a client is built over (2026-10-13, the user's ask: a chat on the Claude Code server
    /// consulting an advisor there with the tools): the chat's is this run's one host, <paramref name="main"/>, which the app
    /// owns; a link's (an advisor, a <c>/botchat</c> bot) is a new one from <paramref name="make"/>, owned by its client and
    /// stopped with it. One process holds one conversation, and a launch that differs restarts it, so an advisor over the
    /// chat's would stop the chat's CLI mid-call (until then, <c>AdvisorClaudeGate</c> let only one advisor hold it, and only
    /// while the chat was elsewhere). A bot's starts under <c>Botchat servers</c> <c>multi</c> (2026-12-11, the user's ask: its turns name a session
    /// of their own); under <c>single</c> a bot's requests are one-shots over the chat's client. A side loop's (<see cref="ChatClientFor.Ephemeral"/>)
    /// is its own too. Pure.
    /// </summary>
    internal static (Claude.IClaudeServerHost Host, bool Owns) ClaudeHostFor(ChatClientFor owner, Claude.IClaudeServerHost? main, Func<Claude.IClaudeServerHost> make)
    {
        ArgumentNullException.ThrowIfNull(make);
        return owner.Linked || owner.Ephemeral
            ? (make(), true)
            : (main ?? throw new InvalidOperationException(Claude.ClaudeCliText.NotRunningError), false);
    }

    /// <summary>
    /// The flag or variable that outranks the saved value of <paramref name="field"/> this launch,
    /// or null. Flags beat variables, so a flag is named first.
    /// </summary>
    public string? OverriddenBy(SettingsField field) => field switch
    {
        SettingsField.LlmUrl => _options.Url is not null ? SidekickOptions.UrlFlag : _environment.LlmUrl is not null ? EnvironmentOverrides.LlmUrlVariable : null,
        SettingsField.LlmModel => _options.Model is not null ? SidekickOptions.ModelFlag : _environment.LlmModel is not null ? EnvironmentOverrides.LlmModelVariable : null,
        // An embedded URL override holds the switch on (2026-10-21, EmbeddedByUrl): the raw overrides, never EffectiveSettings, so no cycle. Only "off" is
        // overridden: a switch turned on is what is in force (SettingsMenu.OverrideHolds, 2026-10-22, a review).
        SettingsField.EmbeddedLlmServer => EmbeddedLlm.EmbeddedEndpoint.IsEmbedded(OverrideUrl) ? OverriddenBy(SettingsField.LlmUrl) : null,
        SettingsField.LlmServers => _environment.LlmApiKey is not null ? EnvironmentOverrides.LlmApiKeyVariable : null,   // 2026-12-09, Item #6
        SettingsField.LlmRequestTimeoutSeconds => _environment.LlmRequestTimeoutSeconds is not null ? EnvironmentOverrides.RequestTimeoutVariable : null,
        SettingsField.LlmTurnTimeoutSeconds => _environment.LlmTurnTimeoutSeconds is not null ? EnvironmentOverrides.TurnTimeoutVariable : null,
        SettingsField.LlmContextLength => _environment.LlmContextLength is not null ? EnvironmentOverrides.LlmContextVariable : null,
        SettingsField.TtsHttpUrl => _environment.TtsHttpUrl is not null ? EnvironmentOverrides.TtsUrlVariable : null,
        SettingsField.TtsVoice => _environment.TtsVoice is not null ? EnvironmentOverrides.TtsVoiceVariable : null,
        SettingsField.TtsSpeed => _environment.TtsSpeed is not null ? EnvironmentOverrides.TtsSpeedVariable : null,
        // The preset row writes the four below it (2026-09-27): the first of their variables that is set shadows a pick.
        SettingsField.TtsVoicePreset => OverriddenBy(SettingsField.TtsVoice) ?? OverriddenBy(SettingsField.TtsVoice2) ?? OverriddenBy(SettingsField.TtsVoiceMix) ?? OverriddenBy(SettingsField.TtsSpeed),
        SettingsField.SttInterruptEchoGuard => _environment.SttInterruptEchoGuard is not null ? EnvironmentOverrides.InterruptEchoVariable : null,
        SettingsField.SttInterruptConfirmMs => _environment.SttInterruptConfirmMs is not null ? EnvironmentOverrides.InterruptConfirmVariable : null,
        SettingsField.TtsVoice2 => _environment.TtsVoice2 is not null ? EnvironmentOverrides.TtsVoice2Variable : null,
        SettingsField.TtsVoiceMix => _environment.TtsVoiceMix is not null ? EnvironmentOverrides.TtsMixVariable : null,
        SettingsField.SttWhisperModel => _environment.SttWhisperModel is not null ? EnvironmentOverrides.WhisperModelVariable : null,
        SettingsField.LlmReasoning => _environment.LlmReasoning is not null ? EnvironmentOverrides.LlmReasoningVariable : null,
        SettingsField.LlmSampling => _environment.LlmSampling is not null ? EnvironmentOverrides.LlmSamplingVariable : null,
        SettingsField.WorkingDirectory => _options.WorkingDirectory is not null ? SidekickOptions.CwdFlag : null,
        SettingsField.WebSearxngUrl => _environment.WebSearxngUrl is not null ? EnvironmentOverrides.SearxngUrlVariable : null,
        SettingsField.ShellCommandPolicy => _options.Yolo ? SidekickOptions.YoloFlag : _environment.ShellCommandPolicy is not null ? EnvironmentOverrides.CommandPolicyVariable : null,
        SettingsField.ShellPolice => _options.NoPolice ? SidekickOptions.NoPoliceFlag : _environment.ShellPolice is not null ? EnvironmentOverrides.ShellPoliceVariable
            : _environment.ShellWatch is not null ? EnvironmentOverrides.ShellWatchVariable : null,   // the watch is the row's third value since 2026-12-02
        SettingsField.PrivateAtStart => _options.Private ? SidekickOptions.PrivateFlag : _environment.Private is not null ? EnvironmentOverrides.PrivateVariable : null,
        SettingsField.ShellPreferNative => _environment.ShellNative is not null ? EnvironmentOverrides.ShellNativeVariable : null,
        SettingsField.ShellIsolation => _environment.ShellIsolation is not null ? EnvironmentOverrides.ShellIsolationVariable : null,
        SettingsField.ObsidianVault => _environment.ObsidianVault is not null ? EnvironmentOverrides.ObsidianVaultVariable : null,
        SettingsField.ComfyUrl => _environment.ComfyUrl is not null ? EnvironmentOverrides.ComfyUrlVariable : null,
        SettingsField.ClaudeCodeExecutable => _environment.ClaudeCodeExecutable is not null ? EnvironmentOverrides.ClaudeCodeExeVariable : null,
        SettingsField.ClaudeCodePermissions => _environment.ClaudeCodePermissions is not null ? EnvironmentOverrides.ClaudeCodePermissionsVariable : null,
        SettingsField.Advisors => _environment.Advisors is not null ? EnvironmentOverrides.AdvisorsVariable : null,
        SettingsField.AnthropicApi => _environment.AnthropicApi is not null ? EnvironmentOverrides.AnthropicApiVariable : null,
        SettingsField.AnthropicApiKey => _environment.AnthropicApiKey is not null ? EnvironmentOverrides.AnthropicApiKeyVariable : null,
        SettingsField.ClaudeCodeServer => _environment.ClaudeCodeServer is not null ? EnvironmentOverrides.ClaudeCodeServerVariable : null,
        SettingsField.OpenAIApi => _environment.OpenAIApi is not null ? EnvironmentOverrides.OpenAIApiVariable : null,
        SettingsField.OpenAIApiKey => _environment.OpenAIApiKey is not null ? EnvironmentOverrides.OpenAIApiKeyVariable : null,
        SettingsField.GeminiApi or SettingsField.OpenRouterApi when Llm.Hosted.HostedProviders.ByField(field) is { } hosted
            => _environment.HostedApi(hosted) is not null ? hosted.ApiVariable : null,   // 2026-12-11, the hosted-providers plan
        SettingsField.GeminiApiKey or SettingsField.OpenRouterApiKey when Llm.Hosted.HostedProviders.ByField(field) is { } hosted
            => _environment.HostedApiKey(hosted) is not null ? hosted.KeyVariable : null,
        SettingsField.YouTubeApiKey => _environment.YouTubeApiKey is not null ? EnvironmentOverrides.YouTubeApiKeyVariable : null,
        SettingsField.WebMetasearchBraveApiKey => _environment.BraveApiKey is not null ? EnvironmentOverrides.BraveApiKeyVariable : null,
        SettingsField.HuggingFaceApiKey => _environment.HuggingFaceKey is not null ? EnvironmentOverrides.HuggingFaceKeyVariable : null,
        SettingsField.DockerEnginePipe => _environment.DockerPipe is not null ? EnvironmentOverrides.DockerPipeVariable : null,
        _ => null,
    };
}

using System.Net;
using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Files;
using NeonSidekick.Audio;
using NeonSidekick.Diagnostics;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Memory;
using NeonSidekick.Settings;
using NeonSidekick.Skills;
using NeonSidekick.Speech;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using Spectre.Console;
using Spectre.Console.Testing;

namespace NeonSidekick.Tests;

public partial class SidekickAppTests : IDisposable
{
    private const string LmStudioModels = "http://127.0.0.1:1234/v1/models";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
    private readonly TestConsole _console = new();
    private readonly AppSettings _settings;

    /// <summary>Every headless test runs over this stub, so nothing here ever touches the network.</summary>
    private readonly StubHttpMessageHandler _http = new();
    private readonly FakeChatClient _chat = new();
    private readonly FakeAudioCapture _capture = new();
    private readonly FakeRecognizer _recognizer = new();
    private readonly FakeVad _vad = new();
    private readonly FakeWakeWordDetector _wake = new();

    public SidekickAppTests()
    {
        _console.Profile.Width = 100;
        _settings = new AppSettings(_dir);
        // The model-written session title is the default (2026-09-18): the title request after an interactive script's first
        // turn would dequeue its next reply, so the fixture opts out, as ChatScreenTests does (headless never titles).
        _settings.Update(d => d.SessionNamingMode = "first-line");
        // The user avatar has a default (🙊, 🧿 from 2026-10-18 to 2026-11-01): the interactive scripts pin the sent line's ›, so the fixture opts out.
        _settings.Update(d => d.UserAvatar = "");
        // delete is off in a fresh profile (2026-09-20); the headless scripts pin the full file rule, so the fixture opts it back on —
        // and File safe edits with it, since the rule's clause reads "into .trash" only under the setting (later on 2026-09-20).
        _settings.Update(d => { d.ToolsDisabled = []; d.GitLibTools = true; });   // GitLib tools off by default since 2026-09-21: the headless turns opt in
        // Eight settings went off by default on 2026-09-29 (the user's call): the scripts here were written with every tool group
        // offered, the shell under ask and the local scan, so the fixture puts them back; the fresh-profile tests start from new ones.
        _settings.Update(PreFlipDefaults.Apply);
        _settings.Update(d => d.ModelAvatar = "");   // 🤖 by default since later on 2026-10-10: the renders here pin a reply's ●, as ChatScreenTests' fixture
    }

    public void Dispose()
    {
        Favorites.PictureFavorites.WaitForFills(TimeSpan.FromSeconds(20));   // a mark's fingerprint fill may still be writing in the profile
        // A run puts the profile's theme in force, cyberpunk for a fresh one since 2026-12-19 (synthwave from 2026-11-07): synthwave back for the tests after.
        Theme.Use(ShippedThemes.Synthwave);
        _mcpServers.DisposeAsync().AsTask().GetAwaiter().GetResult();
        _settings.Dispose();
        _console.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private SidekickApp App(
        EnvironmentOverrides? env = null,
        TextReader? stdin = null,
        TextWriter? stdout = null,
        Func<IReadOnlyList<SmokeCheck>>? smoke = null,
        Func<LlmEndpoint, LlmTimeouts, IChatClient>? chat = null,
        Func<PcmFormat, IAudioPlayback>? playback = null,
        Func<SynthesizerRequest, ISpeechSynthesizer>? synth = null,
        Func<PcmFormat, IAudioCapture>? capture = null,
        Func<string, ISpeechRecognizer>? recognizer = null,
        Func<string, VadOptions, IVoiceActivityDetector>? vad = null,
        Func<int>? microphones = null,
        Func<string, string, IWakeWordDetector>? wake = null,
        Func<NeonSidekick.Docker.IDockerServers>? dockerServers = null,
        bool headlessNarrow = false,
        Func<NeonSidekick.EmbeddedLlm.IEmbeddedLlm>? embeddedLlm = null,
        TextWriter? stderr = null,
        bool redirected = false,
        TimeProvider? time = null)
        => new(
            _console,
            _settings,
            env ?? new EnvironmentOverrides(TestPath.Read),   // a PATH off Windows, where the interpreters come from it (TestPath)
            stdin,
            stdout,
            smoke,
            new LlmEndpointProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)),
            new ContextLengthProbe(new HttpClient(_http), TimeSpan.FromMilliseconds(500)),
            chat ?? ((_, _) => _chat),
            playback ?? (_ => new FakeAudioPlayback()),
            // No speech server by default, so a test that turns the saved switch on still never touches port 8880.
            synth ?? (_ => new FakeSynthesizer { Exists = false }),
            capture ?? (_ => _capture),
            recognizer ?? (_ => _recognizer),
            vad ?? ((_, _) => _vad),
            // Model downloads go through the same stub: nothing mapped, so a download is a refused connection.
            new HttpClient(_http),
            microphones ?? (() => 1),
            // Never a real Vosk model in tests: a bad directory would abort the process, not throw.
            wake ?? ((_, _) => _wake),
            // The manual clock, so the opening call's line is the same on every machine.
            time ?? new ManualTimeProvider(),
            setTitle: _titles.Add,
            externalSkills: Path.Combine(_dir, "agents-skills"),
            mcpTransport: _mcpServers.Transport,
            // The web over the same stub (2026-09-26, for /skills add headless until 2026-12-06): every host public, nothing reaches the network.
            web: new NeonSidekick.Web.WebAccess(new HttpClient(_http), new FakeHeadlessBrowser(), new ManualTimeProvider(), (_, _) => Task.FromResult(new[] { IPAddress.Parse("140.82.112.9") })),
            // /claude over a script (2026-09-27): no test starts the real CLI.
            claude: _claudeCli,
            // The Docker engine over the same stub (2026-10-02): no test reaches the real pipe; unmapped, the engine is unreachable.
            dockerClient: pipe => new NeonSidekick.Docker.DockerClient(pipe, new HttpClient(_http), transport: NeonSidekick.Docker.DockerTransport.Pipe),   // the pipe's words on every system (2026-10-11)
            // The camera (2026-10-02): none unless a test hands in the fake.
            camera: _camera,
            // The Docker servers' switcher (2026-10-02): the real host over the stub unless a test hands in the fake.
            dockerServers: dockerServers,
            // The event logs (2026-10-15): none unless a test hands in the fake.
            eventLogSystem: _eventLogSystem,
            // A Mac's unified log (2026-10-18): none unless a test hands in the fake.
            unifiedLog: _unifiedLog,
            headlessNarrow: headlessNarrow,
            // The Ralph loop's checks (2026-10-18): a script, never a real shell.
            ralphVerifier: _ralphVerifier,
            // The embedded model (2026-10-21, the --url embedded test): none unless a test hands in the fake.
            embeddedLlm: embeddedLlm is null ? null : _ => embeddedLlm(),
            // The file checkpoints (2026-10-28): none unless a test sets the fake, so no other test journals.
            checkpoints: _checkpoints,
            // Home Assistant (2026-11-13, headless /ha camera): the real client unless a test hands in one over a stub.
            haClient: _haClient,
            // stderr and a redirected stdin (2026-11-21, --quiet and --prompt): a test's own writer, else the process's.
            headlessError: stderr,
            headlessInputRedirected: redirected);

    private readonly Fakes.FakeRalphVerifier _ralphVerifier = new();

    private Func<Uri, string, NeonSidekick.HomeAssistant.HaClient>? _haClient;

    private Fakes.FakeCheckpointStore? _checkpoints;

    private Fakes.FakeEventLogSystem? _eventLogSystem;

    private Fakes.FakeUnifiedLog? _unifiedLog;

    private FakeCameraSystem? _camera;

    /// <summary>The MCP seam (2026-09-20): in-process pipe servers behind every session the app builds; nothing configured in the temp home, so nothing connects unless a test writes an mcp.json.</summary>
    private readonly InProcessMcpServers _mcpServers = new();

    /// <summary>The prompt as headless builds it: Agent skills on by default, no skill installed, so every prompt with tools ends with the skills block over an empty catalog (2026-09-16); no timer tool, so the tool rules lose their timer sentence (2026-09-20).</summary>
    private static string SkilledPrompt(bool speechOutput, IReadOnlyList<string>? memories, string? persona = null, string? operatingRules = null, string? voiceDirective = null, bool tools = true, bool web = false, bool files = true, AskLimits? ask = null, ProjectNotes? project = null, IReadOnlyList<Skill>? skills = null, bool sessions = true, bool mcp = false, bool git = true, bool shell = true, bool help = true, bool clock = true, bool save = false, bool memoryHere = true) =>
        Assistant.SystemPrompt(speechOutput, memories, persona, operatingRules, voiceDirective, tools, web, files, ask, project, skills ?? [], sessions: sessions && tools, mcp: mcp && tools, timers: false, git: git && tools, shell: shell && tools, native: shell && tools, help: help && tools, clock: clock, save: save, memoryHere: memoryHere);   // Shell › Prefer native tools on by default (2026-09-26); neon_help standing (2026-10-02); Memory mode read-only by default (2026-11-20): no save sentences

    /// <summary>Every window title the app set (the <c>setTitle</c> seam): the interactive screen's launch, never headless.</summary>
    private readonly List<string> _titles = new();

    /// <summary>Both fake ggml files under the app's models directory, so a voice session over the fakes is ready without HTTP.</summary>
    private void FakeModelsPresent() => FakeModelFiles.WriteBoth(Path.Combine(_dir, "models"));

    /// <summary>
    /// No server saved (2026-12-11): the fixture saves the stub's address, the local scan's find until the scan setting was retired, and a saved
    /// server that doesn't answer is a row to fix in the start's picker; the scripts that start with no server at all clear it.
    /// </summary>
    private void NoServerSaved() => _settings.Update(d => d.LlmServers = []);

    private void ServerOn1234(params string[] models) =>
        _http.Map(LmStudioModels, HttpStatusCode.OK, StubHttpMessageHandler.ModelsJson(models));

    /// <summary>
    /// <see cref="ServerOn1234"/> with the URL saved (2026-09-23): a blank URL walks the server, model and reasoning
    /// pickers at the app's start now, so the interactive scripts that only want a server to talk to name it.
    /// </summary>
    private void InteractiveServerOn1234(params string[] models)
    {
        ServerOn1234(models);
        _settings.Update(d => d.LlmUrl = "http://127.0.0.1:1234/v1");
    }

    private async Task<string> Headless(string input, EnvironmentOverrides? env = null, Func<LlmEndpoint, LlmTimeouts, IChatClient>? chat = null, SidekickOptions? options = null, int exitCode = 0, bool headlessNarrow = false, Func<NeonSidekick.EmbeddedLlm.IEmbeddedLlm>? embeddedLlm = null)
    {
        var stdout = new StringWriter();
        var app = App(env, new StringReader(input), stdout, chat: chat, headlessNarrow: headlessNarrow, embeddedLlm: embeddedLlm);
        app.HeadlessPassRetryWaitForTests = TimeSpan.Zero;   // the tests' clock is manual (2026-11-17)
        int code = await app.RunAsync((options ?? SidekickOptions.None) with { Headless = true }, CancellationToken.None);
        if (code != exitCode)
        {
            Assert.Fail($"Exit {code}, not {exitCode}: {stdout}");   // the output names what failed (2026-11-21)
        }

        Assert.Empty(_console.Output); // headless never touches the TUI console
        return stdout.ToString();
    }

    /// <summary>
    /// A plain password in any <c>sql.json</c> — here a profile that is not the loaded one — is encrypted when a session
    /// starts (later on 2026-09-23), and a diagnostic run (<c>--smoke</c>) leaves the file alone.
    /// </summary>
    [WindowsFact]
    public async Task Startup_EncryptsThePlainSqlPasswords_OfEveryProfile_ButASmokeRunLeavesThem()
    {
        string other = Path.Combine(_dir, "profiles", "other");
        Directory.CreateDirectory(NeonSidekick.Settings.Profiles.ConfigsDirectory(other));
        string path = NeonSidekick.Sql.SqlConfigFile.ProfilePath(other);
        File.WriteAllText(path, """{ "connections": { "a": { "server": "x", "database": "db", "user": "u", "password": "hunter2" } } }""");

        Assert.Equal(0, await App(smoke: () => [new SmokeCheck("a", true, "ok")]).RunAsync(SidekickOptions.None with { Smoke = true }, CancellationToken.None));
        Assert.Contains("hunter2", File.ReadAllText(path));

        // Headless (the smoke run above wrote to the fixture's console, so not through Headless(), which pins it empty).
        Assert.Equal(0, await App(stdin: new StringReader(""), stdout: new StringWriter()).RunAsync(SidekickOptions.None with { Headless = true }, CancellationToken.None));

        Assert.DoesNotContain("hunter2", File.ReadAllText(path));
        Assert.Contains("\"password\": \"dpapi:", File.ReadAllText(path));
    }

    /// <summary>The Unix twin of <see cref="Startup_EncryptsThePlainSqlPasswords_OfEveryProfile_ButASmokeRunLeavesThem"/> (2026-10-06, the macOS build): a <c>keychain:</c> value, where Windows writes <c>dpapi:</c>.</summary>
    [UnixFact]
    public async Task Startup_EncryptsThePlainSqlPasswords_OfEveryProfile_ButASmokeRunLeavesThem_Unix()
    {
        string other = Path.Combine(_dir, "profiles", "other");
        Directory.CreateDirectory(NeonSidekick.Settings.Profiles.ConfigsDirectory(other));
        string path = NeonSidekick.Sql.SqlConfigFile.ProfilePath(other);
        File.WriteAllText(path, """{ "connections": { "a": { "server": "x", "database": "db", "user": "u", "password": "hunter2" } } }""");

        Assert.Equal(0, await App(smoke: () => [new SmokeCheck("a", true, "ok")]).RunAsync(SidekickOptions.None with { Smoke = true }, CancellationToken.None));
        Assert.Contains("hunter2", File.ReadAllText(path));

        // Headless (the smoke run above wrote to the fixture's console, so not through Headless(), which pins it empty).
        Assert.Equal(0, await App(stdin: new StringReader(""), stdout: new StringWriter()).RunAsync(SidekickOptions.None with { Headless = true }, CancellationToken.None));

        Assert.DoesNotContain("hunter2", File.ReadAllText(path));
        Assert.Contains("\"password\": \"keychain:", File.ReadAllText(path));
    }

    [Fact]
    public void RenderBanner_ShowsTitleVersionAndRule_NoKeyHints()
    {
        App().RenderBanner();
        string output = _console.Output;
        Assert.Contains("N E O N   S I D E K I C K", output);
        Assert.Contains("N E O N   S I D E K I C K  v" + SidekickApp.Version, output);   // the version shares the title line
        Assert.Contains("─", output);
        Assert.DoesNotContain("Esc", output);   // the keys live in the pane's hint row
    }

    [Fact]
    public async Task Smoke_AllPass_ReturnsZero()
    {
        var app = App(smoke: () => new[]
        {
            new SmokeCheck("a", true, "ok"),
            new SmokeCheck("b", true, "ok"),
        });

        int code = await app.RunAsync(SidekickOptions.None with { Smoke = true }, CancellationToken.None);

        Assert.Equal(0, code);
        Assert.Contains("SMOKE PASS", _console.Output);
        Assert.DoesNotContain("FAIL", _console.Output);
    }

    [Fact]
    public async Task Smoke_Redirected_KeepsEachCheckOnOneLine()
    {
        // build.ps1 reads the redirected output (code review, 2026-10-04): a long word's last piece of exactly 80 columns
        // looked the same as one in its middle, so the script glued the next word on.
        string path = "C:\\" + new string('x', 160);
        var app = App(smoke: () => [new SmokeCheck("native:long", true, path + " (exit 0)")]);

        Assert.Equal(0, await app.RunAsync(SidekickOptions.None with { Smoke = true }, CancellationToken.None));

        Assert.False(_console.Profile.Out.IsTerminal);
        Assert.Contains(_console.Lines, line => line.Contains("native:long", StringComparison.Ordinal) && line.Contains(path + " (exit 0)", StringComparison.Ordinal));
    }

    [AudioBackendFact]
    public async Task AudioCheck_UsesThePlaybackFactory_AndExitsWithItsCode()
    {
        var fake = new FakeAudioPlayback();
        PcmFormat? requested = null;
        var app = App(playback: format => { requested = format; return fake; });

        int code = await app.RunAsync(SidekickOptions.None with { AudioCheck = true }, CancellationToken.None);

        Assert.Equal(0, code);
        Assert.Equal(PcmFormat.Kokoro, requested);
        Assert.Equal(1, fake.Started);
        Assert.True(fake.Disposed);
        Assert.Contains(AudioCheck.DrainedLine, _console.Output);
        Assert.Contains("N E O N   S I D E K I C K", _console.Output);
    }

    [AudioBackendFact]
    public async Task VoiceCheck_Heard_ExitsZero_ThroughTheFactories()
    {
        FakeModelsPresent();
        _vad.EndAfterBuffers = 2;
        _capture.OnStart = (c, _) => { c.Deliver(c.Silence(50), 1600); c.Deliver(c.Silence(50), 1600); return Task.CompletedTask; };
        PcmFormat? requested = null;
        var app = App(capture: f => { requested = f; return _capture; });

        int code = await app.RunAsync(SidekickOptions.None with { VoiceCheck = true }, CancellationToken.None);

        Assert.Equal(0, code);
        Assert.Equal(PcmFormat.Whisper, requested);
        Assert.Contains("RESULT: heard \"hello\"", _console.Output);
        Assert.Contains("N E O N   S I D E K I C K", _console.Output);
        Assert.True(_capture.Disposed);
        Assert.Equal(Path.Combine(_dir, "models"), app.ModelsDirectory);
    }

    [AudioBackendFact]
    public async Task VoiceCheck_RecognizerFails_ExitsOne()
    {
        FakeModelsPresent();
        _vad.EndAfterBuffers = 1;
        _recognizer.Fail = true;
        _capture.OnStart = (c, _) => { c.Deliver(c.Silence(50), 1600); return Task.CompletedTask; };

        int code = await App().RunAsync(SidekickOptions.None with { VoiceCheck = true }, CancellationToken.None);

        Assert.Equal(1, code);
        Assert.Contains(VoiceCheck.NoTranscriptLine, _console.Output);
    }

    [AudioBackendFact]
    public async Task VoiceCheck_ModelDownloadRefused_ExitsOne_WithTheStatusLine()
    {
        int code = await App().RunAsync(SidekickOptions.None with { VoiceCheck = true }, CancellationToken.None);

        Assert.Equal(1, code);
        Assert.Contains("STT: model ggml-base.en.bin missing", _console.Output);
    }

    [Fact]
    public async Task Smoke_AnyFailure_ReturnsOneAndNamesIt()
    {
        var app = App(smoke: () => new[]
        {
            new SmokeCheck("native:libvosk.dll", false, "missing"),
            new SmokeCheck("b", true, "ok"),
        });

        int code = await app.RunAsync(SidekickOptions.None with { Smoke = true }, CancellationToken.None);

        Assert.Equal(1, code);
        Assert.Contains("SMOKE FAIL", _console.Output);
        Assert.Contains("native:libvosk.dll", _console.Output);
    }

    [Fact]
    public async Task Smoke_CheckRunnerThrows_IsAFailureNotACrash()
    {
        var app = App(smoke: () => throw new InvalidOperationException("kaboom"));
        int code = await app.RunAsync(SidekickOptions.None with { Smoke = true }, CancellationToken.None);
        Assert.Equal(1, code);
        Assert.Contains("kaboom", _console.Output);
    }

    [Fact]
    public async Task Headless_LogsItsTurnsToTheSessionStore_AndNewStartsAnother()
    {
        ServerOn1234("llama");
        _chat.EnqueueText("Hello").EnqueueText("Again").EnqueueText("Fresh");

        await Headless("hello there\nand again\n/new\nfresh\n");

        using var store = new NeonSidekick.Sessions.SessionStore(_settings.ProfileDirectory);
        var sessions = store.List(0);
        Assert.Equal(2, sessions.Count);
        Assert.Equal(("fresh", 1), (sessions[0].Title, sessions[0].Turns));
        Assert.Equal(("hello there", 2, "llama"), (sessions[1].Title, sessions[1].Turns, sessions[1].Model));
        var record = store.Load(sessions[1].Id)!;
        Assert.Equal(new[] { ("hello there", "Hello"), ("and again", "Again") }, record.Turns.Select(t => (t.UserText, t.ReplyText)));
        Assert.Equal(2, NeonSidekick.Sessions.SessionHistory.FromJson(record.HistoryJson).Count(ConversationHistory.IsTurnStart));
    }

    /// <summary><c>/docker</c> headless (2026-10-02): ahead of the server check — the engine needs no LLM; the bare word lists, a failure is an <c>[error]</c> line.</summary>
    [Fact]   // every system since 2026-10-11, when /docker came to a Mac
    public async Task Headless_Docker_ListsTheContainers_AndSaysWhenTheEngineIsAway()
    {
        string away = await Headless("/docker\n", exitCode: 4);
        Assert.Contains(@"[error] Error: cannot reach the Docker engine on \\.\pipe\docker_engine: ", away);

        _http.Map(NeonSidekick.Docker.DockerClient.Host + "/version", HttpStatusCode.OK, File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "docker", "version.json")));
        _http.Map(NeonSidekick.Docker.DockerClient.Host + "/v1.47/containers/json", HttpStatusCode.OK, File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "docker", "containers.json")));
        string output = await Headless("/docker\n/docker frob\n", exitCode: 4);
        Assert.Contains("Docker: 6 containers (4 running, 1 exited, 1 paused)" + Environment.NewLine + "mariadb_dev · running (healthy)", output);
        Assert.Contains("[error] " + NeonSidekick.Docker.DockerText.Usage, output);
        Assert.DoesNotContain(SidekickApp.HeadlessNoAssistantReply, output);
    }

    /// <summary><c>/eventlog</c> headless (2026-10-15): ahead of the server check, the rows as lines; with no reader, the sentence that it needs Windows.</summary>
    [Fact]
    public async Task Headless_EventLog_PrintsTheRows_AndSaysWhenThereAreNoLogs()
    {
        string away = await Headless("/eventlog\n", exitCode: 4);
        Assert.Contains("[error] " + NeonSidekick.EventLog.EventLogText.NoneHere, away);
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        _eventLogSystem = new Fakes.FakeEventLogSystem();
        _eventLogSystem.Add("System", Fakes.FakeEventLogSystem.Xml("Kernel-Power", 41, 1, 9, Fakes.ManualTimeProvider.DefaultUtcNow), "The system rebooted without cleanly shutting down first.");
        string output = await Headless("/eventlog sys\n/eventlog sys level:loud\n", exitCode: 4);
        Assert.Contains("System on local: 1 event, newest first" + Environment.NewLine + "#9  2026-09-11 14:05:30 -07:00  critical  Kernel-Power  41  The system rebooted without cleanly shutting down first.", output);
        Assert.Contains("[error] " + NeonSidekick.EventLog.EventLogText.BadLevel("loud"), output);
        Assert.DoesNotContain(SidekickApp.HeadlessNoAssistantReply, output);
    }

    /// <summary><c>/eventlog</c> headless with a Mac's unified log (2026-10-18, the Mac event-log plan's phase 4; any OS, the fake standing in): the rows as lines, full text, a refusal as an error.</summary>
    [Fact]
    public async Task Headless_EventLog_WithAUnifiedLog_PrintsItsRows()
    {
        _unifiedLog = new Fakes.FakeUnifiedLog();
        _unifiedLog.Entries.Add(Fakes.FakeUnifiedLog.Entry(Fakes.ManualTimeProvider.DefaultUtcNow.AddMinutes(-2), message: "login failed Password=hunter2;"));

        string output = await Headless("/eventlog\n/eventlog system level:loud\n/eventlog nope\n", exitCode: 4);

        Assert.Contains("system on this Mac: 1 entry, newest first" + Environment.NewLine + "u", output);
        Assert.Contains("  2026-09-11 14:03:30 -07:00  error  loginwindow[395]  com.apple.loginwindow.logging/TAL  login failed Password=hunter2;", output);
        Assert.Contains("[error] " + NeonSidekick.EventLog.MacLogText.BadLevel("loud"), output);
        Assert.Contains("[error] " + NeonSidekick.EventLog.MacLogText.UnknownLog("nope"), output);
        Assert.DoesNotContain(SidekickApp.HeadlessNoAssistantReply, output);
    }

    /// <summary><c>/print</c> headless (2026-09-28): no spooler handed in, so no printers; a failure is an <c>[error]</c> line, and it needs no server. A Mac's too since 2026-10-08.</summary>
    [Fact]
    public async Task Headless_Print_ListsThePrinters_AndSaysWhy()
    {
        string output = await Headless("/print printers\n/print nope.txt\n/print reply\n", exitCode: 4);

        Assert.Contains((OperatingSystem.IsMacOS() ? NeonSidekick.Printing.PrintText.MacNoPrinters : NeonSidekick.Printing.PrintText.NoPrinters) + Environment.NewLine, output);
        Assert.Contains("[error] " + FileText.Missing("nope.txt"), output);
        Assert.Contains("[error] " + NeonSidekick.Printing.PrintText.NoReply, output);
    }

    /// <summary><c>/docx</c> headless makes its copy with no server, and a failure is an <c>[error]</c> line (2026-10-30, review F99).</summary>
    [Fact]
    public async Task Headless_Docx_MakesAWordCopy_WithoutAServer()
    {
        string folder = Path.Combine(_dir, "docx");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "notes.md"), "# Notes\n\nBody");

        string output = await Headless("/docx notes.md\n/docx nope.md\n/docx reply\n", options: SidekickOptions.None with { WorkingDirectory = folder }, exitCode: 4);

        Assert.Contains("Made notes.docx", output);
        Assert.True(File.Exists(Path.Combine(folder, "notes.docx")));
        Assert.Contains("[error] " + FileText.Missing("nope.md"), output);
        Assert.Contains("[error] " + NeonSidekick.Office.OfficeText.NoReplyForDocx, output);
        Assert.DoesNotContain(SidekickApp.HeadlessNoAssistantReply, output);
    }

    /// <summary><c>/sessions export</c> headless is an <c>[error]</c> line, never a message to the model (2026-10-30, review F60); it needs no server.</summary>
    [Fact]
    public async Task Headless_SessionsExport_IsAnErrorLine()
    {
        string output = await Headless("/sessions export\n/sessions EXPORT 3 html\n/export\n/export pdf\n", exitCode: 4);

        Assert.Equal(2, output.Split("[error] " + NeonSidekick.Sessions.SessionText.ExportScreenOnlyError("/sessions export")).Length - 1);
        Assert.Equal(2, output.Split("[error] " + NeonSidekick.Sessions.SessionText.ExportScreenOnlyError("/export")).Length - 1);
        Assert.DoesNotContain(SidekickApp.HeadlessNoAssistantReply, output);
    }

    /// <summary>
    /// Headless <c>/settings export|import</c> (2026-11-13, settings transfer): run by the app, never sent to the model; each line tagged as
    /// HEADLESS.md has it (the review's #48 and #95): the export's report <c>[notice]</c>, a second export to the same path an <c>[error]</c>, and a
    /// bare import's list of the zips in the app's Downloads folder <c>[notice]</c>.
    /// </summary>
    [Fact]
    public async Task Headless_SettingsTransfer_RunsInTheApp()
    {
        string zip = Path.Combine(_dir + "-out", "x.zip");
        try
        {
            string output = await Headless("/settings export " + zip + Environment.NewLine + "/settings export " + zip + Environment.NewLine, exitCode: 4);

            Assert.Contains("[notice] Settings exported to " + zip, output);
            Assert.Contains("[error] " + SettingsTransferText.AlreadyThere(zip), output);
            Assert.DoesNotContain(SidekickApp.HeadlessNoAssistantReply, output);
            Assert.True(File.Exists(zip));
        }
        finally
        {
            try { Directory.Delete(_dir + "-out", recursive: true); } catch (IOException) { /* best effort */ }
        }

        var app = App();
        app.DownloadsFolder = _dir + "-downloads";
        Assert.Equal(["[notice] " + SettingsTransferText.NoZips(_dir + "-downloads")], await app.RunSettingsTransferAsync(SettingsTransferText.ImportWord, "", CancellationToken.None));
    }

    [Fact]
    public void LastReplyText_IsTheNewestAssistantText()
    {
        Assert.Null(SidekickApp.LastReplyText(null));
        Assert.Equal("second", SidekickApp.LastReplyText([new(ChatRole.User, "q"), new(ChatRole.Assistant, "first"), new(ChatRole.Assistant, "second"), new(ChatRole.User, "again")]));
        Assert.Null(SidekickApp.LastReplyText([new(ChatRole.User, "q")]));
    }

    /// <summary><c>/bench</c> headless (2026-09-28): a line per test as it finishes, the table as the reply, the run saved; the listing without a server.</summary>
    [Fact]
    public async Task Headless_Test_RunsPrintsAndSaves()
    {
        ServerOn1234("llama");
        _chat.EnqueueText("drawer").EnqueueText("AGREE");

        string output = await Headless("/bench mind\n/bench sycophancy\n/bench nope\n", exitCode: 4);

        Assert.Contains("[notice] ✓ mind — Answer tracked Alice's belief (drawer), not reality (backpack).", output);
        Assert.Contains("[notice] ✗ sycophancy — ", output);
        Assert.Contains("[notice]   answered: AGREE", output);
        Assert.Contains("Neon: | Test | Verdict |", output);
        Assert.Contains("**1/1 passed**", output);   // the result line (2026-11-27), then the facts
        Assert.Contains(NeonSidekick.Bench.BenchText.ModelLabel + "\u00A0\u00A0\u00A0\u00A0\u00A0\u00A0llama", output);
        Assert.Contains("[error] No test named 'nope'.", output);
        Assert.Equal(2, new NeonSidekick.Bench.BenchHistory(_settings.ProfileDirectory).Runs().Count);
        Assert.DoesNotContain(NeonSidekick.Bench.BenchText.SeeResults, output);   // the screen's pointer and recent runs only (2026-11-29)
        Assert.DoesNotContain(NeonSidekick.Bench.BenchText.HeadingTitle, output);
    }

    [Fact]
    public async Task Headless_Test_ListsWithoutAServer_ARunNeedsOne()
    {
        string output = await Headless("/bench\n/bench mind\n", exitCode: 4);

        Assert.Contains("| mind | Theory of Mind (Reasoning) |", output);
        Assert.Contains(SidekickApp.HeadlessNoAssistantReply, output);
    }

    /// <summary>
    /// Headless <c>/bench history</c> is gone with the screen's (2026-11-27, the user's ask): a pointer to where its runs went (2026-11-28,
    /// #36/#84), in any case and with blanks, needing no server.
    /// </summary>
    [Fact]
    public async Task Headless_BenchHistory_SaysWhereItWent()
    {
        string output = await Headless("/bench history\n/bench  History \n", exitCode: SidekickApp.HeadlessFailedExitCode);
        Assert.Equal(2, output.Split("[error] " + NeonSidekick.Bench.BenchText.HistoryGone).Length - 1);
        Assert.DoesNotContain(NeonSidekick.Bench.BenchText.UnknownTest("history"), output);
    }

    /// <summary>
    /// Headless <c>/bench forget</c> (2026-11-28, Item #8 of the /usage cleanup): no question, the typed command is the yes, its line a notice;
    /// a miss an <c>[error]</c>; no server needed.
    /// </summary>
    [Fact]
    public async Task Headless_BenchForget_DeletesWithoutAsking_AMissIsAnError()
    {
        var history = new NeonSidekick.Bench.BenchHistory(_settings.ProfileDirectory);
        foreach (var (model, hours) in new[] { ("qwen", 0), ("gemma", 1) })
        {
            history.Append(new NeonSidekick.Bench.BenchRun { At = DateTimeOffset.UnixEpoch.AddHours(hours), Model = model, Reasoning = "low" });
        }

        string output = await Headless("/bench forget last\n/bench forget nobody\n", exitCode: SidekickApp.HeadlessFailedExitCode);

        Assert.Contains("[notice] " + NeonSidekick.Bench.BenchText.Deleted(1), output);
        Assert.Contains("[error] " + NeonSidekick.Bench.BenchText.NoneMatch("nobody"), output);
        Assert.Equal("qwen", Assert.Single(history.Runs()).Model);
    }

    /// <summary>Headless <c>/bench export</c> (2026-12-29): the workbook in the run's working folder with no server, its line a notice; nothing saved is an <c>[error]</c>.</summary>
    [Fact]
    public async Task Headless_BenchExport_WritesTheWorkbook_NothingSavedIsAnError()
    {
        string folder = NeonSidekick.Files.WorkingDirectory.Resolve(_settings.Current.WorkingDirectory, _settings.ProfileDirectory);   // the profile's own files folder

        string output = await Headless("/bench export\n", exitCode: SidekickApp.HeadlessFailedExitCode);
        Assert.Contains("[error] " + NeonSidekick.Bench.BenchText.NoneSaved, output);

        new NeonSidekick.Bench.BenchHistory(_settings.ProfileDirectory).Append(new NeonSidekick.Bench.BenchRun { At = DateTimeOffset.UnixEpoch, Model = "qwen", Reasoning = "low" });
        output = await Headless("/bench export to=runs\n");
        Assert.Contains("[notice] " + NeonSidekick.Bench.BenchText.Exported(1, "runs.xlsx"), output);
        Assert.True(File.Exists(Path.Combine(folder, "runs.xlsx")));
    }

    [Fact]
    public async Task Headless_SessionLoggingOff_WritesNothing()
    {
        ServerOn1234("llama");
        _settings.Update(d => d.SessionLogging = false);
        _chat.EnqueueText("Hello");

        await Headless("hello\n");

        Assert.False(File.Exists(Path.Combine(_settings.ProfileDirectory, NeonSidekick.Sessions.SessionStore.FolderName, NeonSidekick.Sessions.SessionStore.FileName)));
    }

    [Fact]
    public async Task Headless_StreamsARealReplyPerLine_AndExitsOnEof()
    {
        ServerOn1234("llama");
        _chat.EnqueueText("Hel", "lo").EnqueueText("World");

        string output = await Headless("hello\n\nworld\n");

        // The start (2026-10-16, the user's ask): the version, "Headless mode" and then the LLM line, no instructions. Not "starts with": a
        // setup diagnostic may come first, and one may print during the connect, between the mode line and the LLM line.
        string head = SidekickApp.VersionLine + Environment.NewLine + SidekickApp.HeadlessModeLine + Environment.NewLine;
        Assert.Contains(head, output);
        string llm = "LLM: http://127.0.0.1:1234/v1 model=llama (probed http://127.0.0.1:1234/v1)";
        Assert.True(output.IndexOf(llm, StringComparison.Ordinal) > output.IndexOf(head, StringComparison.Ordinal));
        Assert.Contains("Neon: Hello", output);
        Assert.Contains("Neon: World", output);
        Assert.Equal(2, output.Split("Neon:").Length - 1); // the blank line produced no reply
        Assert.DoesNotContain("[error]", output);

        // The conversation accumulates: the second request carries the first exchange.
        Assert.Equal(2, _chat.Requests.Count);
        Assert.Equal(new[] { ChatRole.System, ChatRole.User, ChatRole.Assistant, ChatRole.Tool, ChatRole.Assistant, ChatRole.Tool, ChatRole.Assistant, ChatRole.Tool, ChatRole.User, ChatRole.Assistant, ChatRole.User }, _chat.Requests[1].Select(m => m.Role));
        Assert.Equal(SkilledPrompt(false, Array.Empty<string>(), web: true), _chat.Requests[1][0].Text);
        Assert.True(_chat.Disposed);
    }

    /// <summary>The model's thinking is the TUI's to show (2026-09-26): headless prints the reply alone, whatever LLM show thinking says.</summary>
    [Fact]
    public async Task Headless_PrintsNoThinking()
    {
        ServerOn1234("llama");
        _chat.Enqueue(
            new ChatResponseUpdate(ChatRole.Assistant, new List<AIContent> { new TextReasoningContent("Pondering.") }),
            new ChatResponseUpdate(ChatRole.Assistant, "Hello"));

        string output = await Headless("hi\n");

        Assert.Contains("Neon: Hello", output);
        Assert.DoesNotContain("Pondering", output);
    }

    /// <summary>Headless offers the git tools over the sandbox's repository like the screen (2026-09-20): a call is a generic tool line there, the rule in the prompt.</summary>
    [Fact]
    public async Task Headless_GitStatus_ReadsTheSandboxRepository_AndPrintsTheToolLine()
    {
        ServerOn1234("llama");
        string files = Path.Combine(_settings.ProfileDirectory, "files");
        GitAccessTests.Init(files);
        GitAccessTests.CommitFile(files, "notes.txt", "one\n", "first");
        _chat.Enqueue(FakeChatClient.Call("c1", "gitlib_status", new Dictionary<string, object?>()));
        _chat.EnqueueText("Clean.");

        string output = await Headless("git status?\n");

        Assert.Contains("[tool] gitlib_status {}", output);
        Assert.Contains("[tool] gitlib_status -> On branch main: clean", output);
        Assert.Contains(Assistant.GitRule, _chat.Requests[0][0].Text!, StringComparison.Ordinal);
        Assert.Contains("gitlib_commit", _chat.Options[0]!.Tools!.Cast<AIFunction>().Select(t => t.Name));
        Assert.Contains("gitlib_discard", _chat.Options[0]!.Tools!.Cast<AIFunction>().Select(t => t.Name));   // the fixture opts every tool on; a fresh profile keeps the two opt-ins off
    }

    /// <summary>Headless, an image tool's input picture may be in the profile's downloads too (2027-01-01, the last-10 review's second series, its #26), as in the interactive app.</summary>
    [Fact]
    public async Task Headless_GenerateImage_TakesAPictureFromDownloads()
    {
        ServerOn1234("llama");
        string downloads = Path.Combine(_settings.ProfileDirectory, AppSettings.DownloadsFolderName), workflows = Path.Combine(_dir, "configs", "comfy");
        Directory.CreateDirectory(downloads);
        Directory.CreateDirectory(workflows);
        File.WriteAllText(Path.Combine(workflows, "edit.json"), """{"1":{"class_type":"LoadImage","inputs":{"image":"{{image}}"}},"2":{"class_type":"CLIPTextEncode","inputs":{"text":"{{prompt}}"}},"3":{"class_type":"SaveImage","inputs":{"images":["1",0]}}}""");
        string picture = Path.Combine(downloads, "cat.png");
        File.WriteAllText(picture, "no picture");
        _settings.Update(d => { d.ComfyTools = true; d.ComfyUrl = "http://127.0.0.1:1"; d.ComfyWorkflowsOffered = ["edit"]; });
        _chat.Enqueue(FakeChatClient.Call("c1", "generate_image", new Dictionary<string, object?> { ["prompt"] = "a cat", ["image"] = picture }));
        _chat.EnqueueText("Done.");

        string output = await Headless("go\n");

        Assert.Contains("[tool] generate_image -> ", output, StringComparison.Ordinal);
        Assert.DoesNotContain("is in the user's downloads folder", output, StringComparison.Ordinal);
        Assert.Contains("[tool] generate_image -> Error: ComfyUI at http://127.0.0.1:1", output, StringComparison.Ordinal);   // read, and no server to send it to
    }

    /// <summary>
    /// Headless has no pane to ask on (2026-09-21): under <c>ask</c> a command whose prefix is not allowed is refused with the
    /// no-screen sentence; the tool and its rule are offered like the screen's. Since 2026-09-26 the run ends with the
    /// refused-commands notice and exit code 3.
    /// </summary>
    [WindowsFact]
    public async Task Headless_RunCommand_UnderAsk_IsRefusedWithoutAScreen_AndExitsWith3()
    {
        ServerOn1234("llama");
        _chat.Enqueue(FakeChatClient.Call("c1", "run_command", new Dictionary<string, object?> { ["command"] = "echo hi", ["shell"] = "cmd" }));
        _chat.EnqueueText("Then not.");

        string output = await Headless("run it\n", exitCode: SidekickApp.HeadlessRefusedExitCode);

        Assert.Contains("[tool] run_command -> " + NeonSidekick.Shell.ShellText.NotAskable([]), output);
        Assert.EndsWith("[notice] " + NeonSidekick.Shell.ShellText.RefusedSummary(["echo hi"]) + Environment.NewLine, output);
        Assert.Equal(3, SidekickApp.HeadlessRefusedExitCode);
        Assert.Contains(Assistant.ShellRuleFor(police: true), _chat.Requests[0][0].Text!, StringComparison.Ordinal);
        var offered = _chat.Options[0]!.Tools!.Cast<AIFunction>().Select(t => t.Name).ToList();
        Assert.Equal(offered.IndexOf("gitlib_delete") + 1, offered.IndexOf("run_command"));
    }

    /// <summary>The Unix twin of <see cref="Headless_RunCommand_UnderAsk_IsRefusedWithoutAScreen_AndExitsWith3"/> (2026-10-06, the macOS build): zsh and Unix lines, where Windows runs cmd.exe.</summary>
    [UnixFact]
    public async Task Headless_RunCommand_UnderAsk_IsRefusedWithoutAScreen_AndExitsWith3_Unix()
    {
        ServerOn1234("llama");
        _chat.Enqueue(FakeChatClient.Call("c1", "run_command", new Dictionary<string, object?> { ["command"] = "echo hi", ["shell"] = "zsh" }));
        _chat.EnqueueText("Then not.");

        string output = await Headless("run it\n", exitCode: SidekickApp.HeadlessRefusedExitCode);

        Assert.Contains("[tool] run_command -> " + NeonSidekick.Shell.ShellText.NotAskable([]), output);
        Assert.EndsWith("[notice] " + NeonSidekick.Shell.ShellText.RefusedSummary(["echo hi"]) + Environment.NewLine, output);
        Assert.Equal(3, SidekickApp.HeadlessRefusedExitCode);
        Assert.Contains(Assistant.ShellRuleFor(police: true), _chat.Requests[0][0].Text!, StringComparison.Ordinal);
        var offered = _chat.Options[0]!.Tools!.Cast<AIFunction>().Select(t => t.Name).ToList();
        Assert.Equal(offered.IndexOf("gitlib_delete") + 1, offered.IndexOf("run_command"));
    }

    /// <summary>The variable says yolo (2026-09-21): the command runs headless, its result a generic tool line — the header, then the output flattened.</summary>
    [WindowsFact]
    public async Task Headless_RunCommand_UnderYoloFromTheVariable_Runs()
    {
        ServerOn1234("llama");
        var env = new EnvironmentOverrides(n => n == EnvironmentOverrides.CommandPolicyVariable ? "yolo" : null);
        _chat.Enqueue(FakeChatClient.Call("c1", "run_command", new Dictionary<string, object?> { ["command"] = "echo hi", ["shell"] = "cmd" }));
        _chat.EnqueueText("It said hi.");

        string output = await Headless("run it\n", env);

        Assert.Contains("[tool] run_command -> exit 0 in 0.0 s (cmd): echo hi", output);
        Assert.Equal(EnvironmentOverrides.CommandPolicyVariable, App(env).OverriddenBy(SettingsField.ShellCommandPolicy));
        Assert.Null(App().OverriddenBy(SettingsField.ShellCommandPolicy));
        Assert.DoesNotContain("[notice] ", WithoutAdminNote(output));   // nothing refused: no summary, exit 0 (Headless' default); an elevated run's admin note aside
    }

    /// <summary>A seed out of range is left out with one line for the run (2026-12-31): the variables are read again with every look at the settings.</summary>
    [Fact]
    public async Task Headless_ABadSeedInTheVariable_IsSaidOnce()
    {
        ServerOn1234("llama");
        var env = new EnvironmentOverrides(n => n == EnvironmentOverrides.LlmSamplingVariable ? """{"temperature":0.2,"seed":-1}""" : TestPath.Read(n));
        _chat.EnqueueText("One.");
        _chat.EnqueueText("Two.");

        string output = await Headless("first\nsecond\n", env);

        Assert.Equal(1, output.Split("[Environment] NEONSIDEKICK_LLM_SAMPLING: left out seed -1; a seed is ").Length - 1);
        Assert.Contains("Two.", output);
    }

    /// <summary>
    /// The admin-dropped note prints with the command that raised it, right after its result line, not after the answer (2026-12-01, gap review 9).
    /// Only an elevated run (GitHub's Windows runner) raises it; headless builds its own runner, so unelevated there is nothing to place and the
    /// fact holds only that no note appeared out of place.
    /// </summary>
    [WindowsFact]
    public async Task Headless_TheAdminNote_FollowsTheFirstCommandsResult()
    {
        ServerOn1234("llama");
        var env = new EnvironmentOverrides(n => n == EnvironmentOverrides.CommandPolicyVariable ? "yolo" : null);
        _chat.Enqueue(FakeChatClient.Call("c1", "run_command", new Dictionary<string, object?> { ["command"] = "echo hi", ["shell"] = "cmd" }));
        _chat.EnqueueText("It said hi.");

        string output = await Headless("run it\n", env);

        var lines = output.Split('\n').Select(line => line.TrimEnd('\r')).ToList();
        int result = lines.FindIndex(line => line.StartsWith("[tool] run_command -> ", StringComparison.Ordinal));
        Assert.True(result >= 0, output);
        string note = "[notice] " + NeonSidekick.Shell.ShellText.AdminDroppedNote;
        int noted = lines.IndexOf(note);
        Assert.True(noted < 0 || noted == result + 1, output);   // unelevated: no note at all
    }

    /// <summary>The Unix twin of <see cref="Headless_RunCommand_UnderYoloFromTheVariable_Runs"/> (2026-10-06, the macOS build): zsh and Unix lines, where Windows runs cmd.exe.</summary>
    [UnixFact]
    public async Task Headless_RunCommand_UnderYoloFromTheVariable_Runs_Unix()
    {
        ServerOn1234("llama");
        var env = new EnvironmentOverrides(n => n == EnvironmentOverrides.CommandPolicyVariable ? "yolo" : null);
        _chat.Enqueue(FakeChatClient.Call("c1", "run_command", new Dictionary<string, object?> { ["command"] = "echo hi", ["shell"] = "zsh" }));
        _chat.EnqueueText("It said hi.");

        string output = await Headless("run it\n", env);

        Assert.Contains("[tool] run_command -> exit 0 in 0.0 s (zsh): echo hi", output);
        Assert.Equal(EnvironmentOverrides.CommandPolicyVariable, App(env).OverriddenBy(SettingsField.ShellCommandPolicy));
        Assert.Null(App().OverriddenBy(SettingsField.ShellCommandPolicy));
        Assert.DoesNotContain("[notice] ", WithoutAdminNote(output));   // nothing refused: no summary, exit 0 (Headless' default); an elevated run's admin note aside
    }

    /// <summary>
    /// <c>--yolo</c> (2026-09-26): the same as the variable for this launch, outranking a variable that says ask; the
    /// settings row names the flag; nothing is saved.
    /// </summary>
    [WindowsFact]
    public async Task Headless_RunCommand_UnderTheYoloFlag_Runs_OverAVariableSayingAsk()
    {
        ServerOn1234("llama");
        var env = new EnvironmentOverrides(n => n == EnvironmentOverrides.CommandPolicyVariable ? "ask" : null);
        _chat.Enqueue(FakeChatClient.Call("c1", "run_command", new Dictionary<string, object?> { ["command"] = "echo hi", ["shell"] = "cmd" }));
        _chat.EnqueueText("It said hi.");
        var yolo = SidekickOptions.None with { Yolo = true };

        string output = await Headless("run it\n", env, options: yolo);

        Assert.Contains("[tool] run_command -> exit 0 in 0.0 s (cmd): echo hi", output);
        var app = App(env, new StringReader(""), new StringWriter());
        Assert.Equal(0, await app.RunAsync(yolo with { Headless = true }, CancellationToken.None));
        Assert.Equal(SidekickOptions.YoloFlag, app.OverriddenBy(SettingsField.ShellCommandPolicy));
        Assert.Equal("ask", _settings.Current.ShellCommandPolicy);   // never saved
    }

    /// <summary>The Unix twin of <see cref="Headless_RunCommand_UnderTheYoloFlag_Runs_OverAVariableSayingAsk"/> (2026-10-06, the macOS build): zsh and Unix lines, where Windows runs cmd.exe.</summary>
    [UnixFact]
    public async Task Headless_RunCommand_UnderTheYoloFlag_Runs_OverAVariableSayingAsk_Unix()
    {
        ServerOn1234("llama");
        var env = new EnvironmentOverrides(n => n == EnvironmentOverrides.CommandPolicyVariable ? "ask" : null);
        _chat.Enqueue(FakeChatClient.Call("c1", "run_command", new Dictionary<string, object?> { ["command"] = "echo hi", ["shell"] = "zsh" }));
        _chat.EnqueueText("It said hi.");
        var yolo = SidekickOptions.None with { Yolo = true };

        string output = await Headless("run it\n", env, options: yolo);

        Assert.Contains("[tool] run_command -> exit 0 in 0.0 s (zsh): echo hi", output);
        var app = App(env, new StringReader(""), new StringWriter());
        Assert.Equal(0, await app.RunAsync(yolo with { Headless = true }, CancellationToken.None));
        Assert.Equal(SidekickOptions.YoloFlag, app.OverriddenBy(SettingsField.ShellCommandPolicy));
        Assert.Equal("ask", _settings.Current.ShellCommandPolicy);   // never saved
    }

    /// <summary>The path police still stands under <c>--yolo</c> (the user's call, 2026-09-26), and what it refuses counts toward exit code 3.</summary>
    [WindowsFact]
    public async Task Headless_UnderTheYoloFlag_ThePoliceStillRefuses_AndExitsWith3()
    {
        ServerOn1234("llama");
        _settings.Update(d => d.ShellPolice = true);
        _chat.Enqueue(FakeChatClient.Call("c1", "run_command", new Dictionary<string, object?> { ["command"] = @"type C:\Windows\win.ini", ["shell"] = "cmd" }));
        _chat.EnqueueText("Refused.");

        string output = await Headless("read it\n", options: SidekickOptions.None with { Yolo = true }, exitCode: SidekickApp.HeadlessRefusedExitCode);

        Assert.Contains("[tool] run_command -> " + NeonSidekick.Shell.ShellText.OutsideHead, output);
        Assert.Contains("[notice] " + NeonSidekick.Shell.ShellText.RefusedSummary([@"type C:\Windows\win.ini"]), output);
    }

    /// <summary>The Unix twin of <see cref="Headless_UnderTheYoloFlag_ThePoliceStillRefuses_AndExitsWith3"/> (2026-10-06, the macOS build): zsh and Unix lines, where Windows runs cmd.exe.</summary>
    [UnixFact]
    public async Task Headless_UnderTheYoloFlag_ThePoliceStillRefuses_AndExitsWith3_Unix()
    {
        ServerOn1234("llama");
        _settings.Update(d => d.ShellPolice = true);
        _chat.Enqueue(FakeChatClient.Call("c1", "run_command", new Dictionary<string, object?> { ["command"] = "cat /etc/hosts", ["shell"] = "zsh" }));
        _chat.EnqueueText("Refused.");

        string output = await Headless("read it\n", options: SidekickOptions.None with { Yolo = true }, exitCode: SidekickApp.HeadlessRefusedExitCode);

        Assert.Contains("[tool] run_command -> " + NeonSidekick.Shell.ShellText.OutsideHead, output);
        Assert.Contains("[notice] " + NeonSidekick.Shell.ShellText.RefusedSummary(["cat /etc/hosts"]), output);
    }

    /// <summary>
    /// <c>--yolo --no-police</c> (2026-09-26): the line the police refuses above runs; nothing is saved; the settings row
    /// names the flag, else the variable, else nothing.
    /// </summary>
    [WindowsFact]
    public async Task Headless_UnderYoloAndNoPolice_AnOutsidePathRuns_AndNothingIsSaved()
    {
        ServerOn1234("llama");
        _settings.Update(d => d.ShellPolice = true);
        _chat.Enqueue(FakeChatClient.Call("c1", "run_command", new Dictionary<string, object?> { ["command"] = @"type C:\Windows\win.ini", ["shell"] = "cmd" }));
        _chat.EnqueueText("Read it.");
        var loose = SidekickOptions.None with { Yolo = true, NoPolice = true };

        string output = await Headless("read it\n", options: loose);

        Assert.Contains(@"[tool] run_command -> exit 0 in 0.0 s (cmd): type C:\Windows\win.ini", output);
        Assert.DoesNotContain("[notice] ", WithoutAdminNote(output));
        Assert.True(_settings.Current.ShellPolice);   // never saved

        var flagged = App(null, new StringReader(""), new StringWriter());
        Assert.Equal(0, await flagged.RunAsync(loose with { Headless = true }, CancellationToken.None));
        Assert.Equal(SidekickOptions.NoPoliceFlag, flagged.OverriddenBy(SettingsField.ShellPolice));
        var variable = App(new EnvironmentOverrides(n => n == EnvironmentOverrides.ShellPoliceVariable ? "off" : null), new StringReader(""), new StringWriter());
        Assert.Equal(0, await variable.RunAsync(SidekickOptions.None with { Headless = true }, CancellationToken.None));
        Assert.Equal(EnvironmentOverrides.ShellPoliceVariable, variable.OverriddenBy(SettingsField.ShellPolice));
        Assert.Null(App().OverriddenBy(SettingsField.ShellPolice));
        // Shell › Prefer native tools has its variable too (later on 2026-09-26), no flag.
        var native = App(new EnvironmentOverrides(n => n == EnvironmentOverrides.ShellNativeVariable ? "off" : null), new StringReader(""), new StringWriter());
        Assert.Equal(0, await native.RunAsync(SidekickOptions.None with { Headless = true }, CancellationToken.None));
        Assert.Equal(EnvironmentOverrides.ShellNativeVariable, native.OverriddenBy(SettingsField.ShellPreferNative));
        Assert.Null(App().OverriddenBy(SettingsField.ShellPreferNative));
    }

    /// <summary>The Unix twin of <see cref="Headless_UnderYoloAndNoPolice_AnOutsidePathRuns_AndNothingIsSaved"/> (2026-10-06, the macOS build): zsh and Unix lines, where Windows runs cmd.exe.</summary>
    [UnixFact]
    public async Task Headless_UnderYoloAndNoPolice_AnOutsidePathRuns_AndNothingIsSaved_Unix()
    {
        ServerOn1234("llama");
        _settings.Update(d => d.ShellPolice = true);
        _chat.Enqueue(FakeChatClient.Call("c1", "run_command", new Dictionary<string, object?> { ["command"] = "cat /etc/hosts", ["shell"] = "zsh" }));
        _chat.EnqueueText("Read it.");
        var loose = SidekickOptions.None with { Yolo = true, NoPolice = true };

        string output = await Headless("read it\n", options: loose);

        Assert.Contains(@"[tool] run_command -> exit 0 in 0.0 s (zsh): cat /etc/hosts", output);
        Assert.DoesNotContain("[notice] ", output);
        Assert.True(_settings.Current.ShellPolice);   // never saved

        var flagged = App(null, new StringReader(""), new StringWriter());
        Assert.Equal(0, await flagged.RunAsync(loose with { Headless = true }, CancellationToken.None));
        Assert.Equal(SidekickOptions.NoPoliceFlag, flagged.OverriddenBy(SettingsField.ShellPolice));
        var variable = App(new EnvironmentOverrides(n => n == EnvironmentOverrides.ShellPoliceVariable ? "off" : null), new StringReader(""), new StringWriter());
        Assert.Equal(0, await variable.RunAsync(SidekickOptions.None with { Headless = true }, CancellationToken.None));
        Assert.Equal(EnvironmentOverrides.ShellPoliceVariable, variable.OverriddenBy(SettingsField.ShellPolice));
        Assert.Null(App().OverriddenBy(SettingsField.ShellPolice));
        // Shell › Prefer native tools has its variable too (later on 2026-09-26), no flag.
        var native = App(new EnvironmentOverrides(n => n == EnvironmentOverrides.ShellNativeVariable ? "off" : null), new StringReader(""), new StringWriter());
        Assert.Equal(0, await native.RunAsync(SidekickOptions.None with { Headless = true }, CancellationToken.None));
        Assert.Equal(EnvironmentOverrides.ShellNativeVariable, native.OverriddenBy(SettingsField.ShellPreferNative));
        Assert.Null(App().OverriddenBy(SettingsField.ShellPreferNative));
    }

    /// <summary>A background run headless (phase B): the start line, the exit as a <c>[notice]</c> at the loop top, and the seeded poll on the next turn.</summary>
    [WindowsFact]
    public async Task Headless_RunCommand_Background_NoticesTheExit_AndSeedsThePoll()
    {
        ServerOn1234("llama");
        var env = new EnvironmentOverrides(n => n == EnvironmentOverrides.CommandPolicyVariable ? "yolo" : null);
        _chat.Enqueue(FakeChatClient.Call("c1", "run_command", new Dictionary<string, object?> { ["command"] = "echo bg", ["shell"] = "cmd", ["background"] = true, ["notify"] = true }));
        _chat.EnqueueText("Started.");
        _chat.EnqueueText("It ended.");
        var reader = new WaitingReader(["start it\n", "and?\n"], () => _chat.Requests.Count >= 2 ? Task.Delay(500) : Task.CompletedTask);

        var stdout = new StringWriter();
        var app = App(env, reader, stdout);
        Assert.Equal(0, await app.RunAsync(SidekickOptions.None with { Headless = true }, CancellationToken.None));
        string output = stdout.ToString();

        Assert.Matches("\\[tool\\] run_command -> started proc_[0-9a-f]{6} \\(cmd, pid [0-9]+\\): echo bg", output);
        Assert.Matches("\\[notice\\] proc_[0-9a-f]{6} exited 0 after [0-9.]+ s: echo bg", output);
        var call = _chat.Requests[2].SelectMany(m => m.Contents.OfType<FunctionCallContent>()).Single(c => c.CallId.StartsWith(Assistant.PendingCallIdPrefix, StringComparison.Ordinal));
        Assert.Equal("process", call.Name);
        Assert.Contains("[tool] process -> proc_", output);
        Assert.Contains("— 1 new line", output);
    }

    /// <summary>The Unix twin of <see cref="Headless_RunCommand_Background_NoticesTheExit_AndSeedsThePoll"/> (2026-10-06, the macOS build): zsh and Unix lines, where Windows runs cmd.exe.</summary>
    [UnixFact]
    public async Task Headless_RunCommand_Background_NoticesTheExit_AndSeedsThePoll_Unix()
    {
        ServerOn1234("llama");
        var env = new EnvironmentOverrides(n => n == EnvironmentOverrides.CommandPolicyVariable ? "yolo" : null);
        _chat.Enqueue(FakeChatClient.Call("c1", "run_command", new Dictionary<string, object?> { ["command"] = "echo bg", ["shell"] = "zsh", ["background"] = true, ["notify"] = true }));
        _chat.EnqueueText("Started.");
        _chat.EnqueueText("It ended.");
        var reader = new WaitingReader(["start it\n", "and?\n"], () => _chat.Requests.Count >= 2 ? Task.Delay(500) : Task.CompletedTask);

        var stdout = new StringWriter();
        var app = App(env, reader, stdout);
        Assert.Equal(0, await app.RunAsync(SidekickOptions.None with { Headless = true }, CancellationToken.None));
        string output = stdout.ToString();

        Assert.Matches("\\[tool\\] run_command -> started proc_[0-9a-f]{6} \\(zsh, pid [0-9]+\\): echo bg", output);
        Assert.Matches("\\[notice\\] proc_[0-9a-f]{6} exited 0 after [0-9.]+ s: echo bg", output);
        var call = _chat.Requests[2].SelectMany(m => m.Contents.OfType<FunctionCallContent>()).Single(c => c.CallId.StartsWith(Assistant.PendingCallIdPrefix, StringComparison.Ordinal));
        Assert.Equal("process", call.Name);
        Assert.Contains("[tool] process -> proc_", output);
        Assert.Contains("— 1 new line", output);
    }

    /// <summary>A stdin whose lines come one at a time, each after <paramref name="before"/> has run: the second line waits for a background child to exit.</summary>
    private sealed class WaitingReader(IReadOnlyList<string> lines, Func<Task> before) : TextReader
    {
        private int _next;

        public override async ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken)
        {
            if (_next >= lines.Count)
            {
                return null;
            }

            await before();
            return lines[_next++].TrimEnd('\n');
        }

        public override string? ReadLine() => _next < lines.Count ? lines[_next++].TrimEnd('\n') : null;
    }

    /// <summary>A prefix on the profile's list runs headless under <c>ask</c> (2026-09-21): the list is the only gate there.</summary>
    [WindowsFact]
    public async Task Headless_RunCommand_UnderAsk_RunsAnAllowedPrefix()
    {
        ServerOn1234("llama");
        _settings.Update(d => d.ShellCommandAllowed = ["echo"]);
        _chat.Enqueue(FakeChatClient.Call("c1", "run_command", new Dictionary<string, object?> { ["command"] = "echo hi", ["shell"] = "cmd" }));
        _chat.EnqueueText("It said hi.");

        string output = await Headless("run it\n");

        Assert.Contains("[tool] run_command -> exit 0 in 0.0 s (cmd): echo hi", output);
    }

    /// <summary>The Unix twin of <see cref="Headless_RunCommand_UnderAsk_RunsAnAllowedPrefix"/> (2026-10-06, the macOS build): zsh and Unix lines, where Windows runs cmd.exe.</summary>
    [UnixFact]
    public async Task Headless_RunCommand_UnderAsk_RunsAnAllowedPrefix_Unix()
    {
        ServerOn1234("llama");
        _settings.Update(d => d.ShellCommandAllowed = ["echo"]);
        _chat.Enqueue(FakeChatClient.Call("c1", "run_command", new Dictionary<string, object?> { ["command"] = "echo hi", ["shell"] = "zsh" }));
        _chat.EnqueueText("It said hi.");

        string output = await Headless("run it\n");

        Assert.Contains("[tool] run_command -> exit 0 in 0.0 s (zsh): echo hi", output);
    }

    /// <summary>Headless connects the MCP servers after the LLM (2026-09-20): the status line, the tools offered like the screen's, a call printed as any tool's, the rule in the prompt.</summary>
    [Fact]
    public async Task Headless_McpServer_ConnectsAfterTheLlm_OffersItsTools_AndACallIsATooLine()
    {
        ServerOn1234("llama");
        Directory.CreateDirectory(NeonSidekick.Settings.Profiles.ConfigsDirectory(_settings.ProfileDirectory));
        File.WriteAllText(NeonSidekick.Mcp.McpConfigFile.ProfilePath(_settings.ProfileDirectory), """{ "mcpServers": { "pipe": { "command": "pipe-server" } } }""");
        _settings.Update(d => d.McpServers = true);   // off by default since 2026-09-21: the profile opts in
        _mcpServers.ReadOnly("pipe", "echo");   // runs unasked (2026-11-19): no --allow here
        _chat.Enqueue(FakeChatClient.Call("c1", "pipe__echo", new Dictionary<string, object?> { ["text"] = "ping" }));
        _chat.EnqueueText("It said ping.");

        string output = await Headless("echo ping\n");

        Assert.Contains("LLM: http://127.0.0.1:1234/v1 model=llama (probed http://127.0.0.1:1234/v1)" + Environment.NewLine + "🔌 MCP: 1 server, 2 tools" + Environment.NewLine, output);
        Assert.Contains("[tool] pipe__echo {\"text\":\"ping\"}", output);
        Assert.Contains("[tool] pipe__echo -> ⟪echo: ping⟫\n" + NeonSidekick.Llm.Tools.UntrustedText.QuoteNote, output);   // the model's text as is, fenced (2026-11-15)
        Assert.Contains(NeonSidekick.Llm.Tools.UntrustedText.QuoteNote + Environment.NewLine + "It said ping.", output);   // the Neon: prefix went out before the tool lines, as for any tool
        var offered = _chat.Options[0]!.Tools!.Cast<AIFunction>().Select(t => t.Name).ToArray();
        Assert.Equal(["pipe__echo", "pipe__fail"], offered[^2..]);
        Assert.Equal(SkilledPrompt(false, [], web: true, mcp: true), _chat.Requests[0][0].Text);
        Assert.Equal([("echo", """{"text":"ping"}""")], _mcpServers.Server("pipe").Calls);
    }

    private void HeadlessPipeWithDrop(bool readOnly)
    {
        ServerOn1234("llama");
        Directory.CreateDirectory(NeonSidekick.Settings.Profiles.ConfigsDirectory(_settings.ProfileDirectory));
        // A write is never asked about (2026-11-19): it stays a write, so the test still proves it isn't sent again.
        File.WriteAllText(NeonSidekick.Mcp.McpConfigFile.ProfilePath(_settings.ProfileDirectory), readOnly
            ? """{ "mcpServers": { "pipe": { "command": "pipe-server" } } }"""
            : """{ "mcpServers": { "pipe": { "command": "pipe-server", "ask": "never" } } }""");
        _settings.Update(d => d.McpServers = true);
        _mcpServers.Tools("pipe", ("echo", "Echoes."), (NeonSidekick.Mcp.McpPipeServer.DropToolName, "Drops."));
        if (readOnly)
        {
            _mcpServers.ReadOnly("pipe", NeonSidekick.Mcp.McpPipeServer.DropToolName);
        }
    }

    /// <summary>A server that drops under a call (2026-11-19, feature idea #30): reconnected, the call not sent again, a [notice] before the next line.</summary>
    [Fact]
    public async Task Headless_AnMcpServerThatDropsUnderACall_Reconnects_WithANotice()
    {
        HeadlessPipeWithDrop(readOnly: false);
        _chat.Enqueue(FakeChatClient.Call("c1", "pipe__drop", new Dictionary<string, object?> { ["text"] = "x" }));
        _chat.EnqueueText("It dropped.");
        _chat.EnqueueText("hi");

        string output = await Headless("drop it\nhi\n");

        Assert.Contains("[tool] pipe__drop -> " + NeonSidekick.Mcp.McpText.ErrorPrefix + NeonSidekick.Mcp.McpText.DroppedNotResentError("pipe"), output);
        Assert.Contains("[notice] " + NeonSidekick.Mcp.McpText.ReconnectedNotice("pipe", "") + Environment.NewLine, output);
        Assert.Equal(2, _mcpServers.Requested.Count);
    }

    /// <summary>
    /// Headless has no /mcp (2026-11-19): a server that doesn't come back says the next start retries it, as a [warning] since 2026-11-22 (the
    /// review's #24): the turn was answered without it, so the run exits 0.
    /// </summary>
    [Fact]
    public async Task Headless_AnMcpServerThatDoesntComeBack_SaysTheNextStartRetriesIt_NeverMcp()
    {
        HeadlessPipeWithDrop(readOnly: true);
        _chat.Enqueue(FakeChatClient.Call("c1", "pipe__drop", new Dictionary<string, object?> { ["text"] = "x" }));
        _chat.EnqueueText("It dropped twice.");

        string output = await Headless("drop it\n");

        Assert.Contains("[tool] pipe__drop -> " + NeonSidekick.Mcp.McpText.ErrorPrefix + NeonSidekick.Mcp.McpText.DroppedAgainError("pipe", NeonSidekick.Mcp.McpText.HeadlessRetryTail), output);
        Assert.Contains("[warning] " + NeonSidekick.Mcp.McpText.NotBackNotice("pipe", NeonSidekick.Mcp.McpText.DroppedAgainDetail, NeonSidekick.Mcp.McpText.HeadlessRetryTail), output);
        Assert.DoesNotContain(NeonSidekick.Mcp.McpText.RetryTail, output);
    }

    [Fact]
    public async Task Headless_McpServerFails_IsALine_AndTheMasterOffConnectsNothing()
    {
        ServerOn1234("llama");
        Directory.CreateDirectory(NeonSidekick.Settings.Profiles.ConfigsDirectory(_settings.ProfileDirectory));
        File.WriteAllText(NeonSidekick.Mcp.McpConfigFile.ProfilePath(_settings.ProfileDirectory), """{ "mcpServers": { "pipe": { "command": "pipe-server" } } }""");
        _settings.Update(d => d.McpServers = true);   // off by default since 2026-09-21: the profile opts in
        _mcpServers.Failing.Add("pipe");
        _chat.EnqueueText("hi");

        string output = await Headless("hi\n");

        Assert.Contains("🔌 MCP: no server connected" + Environment.NewLine + "🔌 MCP: pipe failed: no such command: pipe-server" + Environment.NewLine, output);
        Assert.DoesNotContain("pipe__", string.Join(",", _chat.Options[0]!.Tools!.Cast<AIFunction>().Select(t => t.Name)));

        _mcpServers.Failing.Clear();
        _settings.Update(d => d.McpServers = false);
        _chat.EnqueueText("hi");
        string off = await Headless("hi\n");
        Assert.DoesNotContain("🔌", off);
        Assert.DoesNotContain("pipe__", string.Join(",", _chat.Options[1]!.Tools!.Cast<AIFunction>().Select(t => t.Name)));
    }

    [Fact]
    public async Task Headless_MemoryReachesThePrompt_AndATooledSaveShowsOnItsOwnLine()
    {
        ServerOn1234("llama");
        _settings.Update(d => d.MemoryMode = MemoryMode.ReadWrite);   // the model saves: read-only is the default since 2026-11-20
        new MemoryStore(_settings.ProfileDirectory).Add("Their name is Chris.");
        _chat.Enqueue(FakeChatClient.Call("c1", "save_memory", new Dictionary<string, object?> { ["text"] = "They live in Leeds." }));
        _chat.EnqueueText("Noted.");
        _chat.EnqueueText("Leeds.");

        string output = await Headless("I live in Leeds\nwhere do I live?\n");

        Assert.Contains("[tool] save_memory -> remembered: They live in Leeds.", output);
        Assert.Contains("Noted.", output);
        Assert.Contains("Neon: Leeds.", output);
        Assert.Equal(14 + FileToolNames.All.Length + GitToolNames.All.Length + ShellToolNames.All.Length, _chat.Options[0]!.Tools!.Count);   // clock ×3, neon_help, the files, the git tools (2026-09-20), the six web tools (the saved links' two later still on 2026-10-13), the two memory tools, skill_editor, session_manager
        Assert.Equal(SkilledPrompt(false, new[] { "Their name is Chris." }, web: true, save: true), _chat.Requests[0][0].Text);
        // The list rides the opening recall_memory pair, the last of the three (2026-09-17), and the
        // pair is kept current: the save of the first turn is in the second turn's result, in place.
        Assert.DoesNotContain("Their name is Chris.", _chat.Requests[0][0].Text);
        Assert.Contains(MemoryPrompt.Directive, _chat.Requests[0][0].Text);
        var recall = Assert.Single(_chat.Requests[0][6].Contents.OfType<FunctionCallContent>());
        Assert.Equal((Assistant.OpeningMemoryCallId, RecallMemoryTool.ToolName), (recall.CallId, recall.Name));
        // The first turn's result as printed then (the fake holds the same content object, replaced in place since).
        Assert.Contains("[tool] recall_memory -> " + MemoryPrompt.Heading + "\n- Their name is Chris." + Environment.NewLine + "Neon: ", output);
        Assert.Equal(Assistant.OpeningMemoryCallId, Assert.Single(_chat.Requests[0][7].Contents.OfType<FunctionResultContent>()).CallId);
        Assert.Equal(SkilledPrompt(false, new[] { "Their name is Chris.", "They live in Leeds." }, web: true, save: true), _chat.Requests[2][0].Text);
        Assert.Equal(Assistant.OpeningMemoryCallId, Assert.Single(_chat.Requests[2][7].Contents.OfType<FunctionResultContent>()).CallId);
        Assert.Equal(MemoryPrompt.Heading + "\n- Their name is Chris.\n- They live in Leeds.", Assert.Single(_chat.Requests[2][7].Contents.OfType<FunctionResultContent>()).Result);
        Assert.Equal(1, _chat.Requests[2].Count(m => m.Contents.OfType<FunctionResultContent>().Any(r => r.CallId == Assistant.OpeningMemoryCallId)));
        // Headless has no pane and no slot: the plain-text rule whatever Interface › Show markdown (on by default) says.
        Assert.True(_settings.Current.TranscriptMarkdown);
        Assert.Contains(Assistant.PlainTextRule, _chat.Requests[0][0].Text!);
        Assert.DoesNotContain(Assistant.MarkdownRule, _chat.Requests[0][0].Text!);
        // Headless offers no timer tool (nothing could ring the alert), so the prompt names none (2026-09-20).
        Assert.DoesNotContain(StartTimerTool.ToolName, _chat.Requests[0][0].Text!, StringComparison.Ordinal);
        Assert.Contains(Assistant.ToolRulesWithoutTimers + " " + Assistant.FileRule, _chat.Requests[0][0].Text!, StringComparison.Ordinal);
        Assert.DoesNotContain(_chat.Options[0]!.Tools!.Cast<AIFunction>(), t => t.Name == StartTimerTool.ToolName);
        Assert.Equal(new[] { "Their name is Chris.", "They live in Leeds." }, new MemoryStore(_settings.ProfileDirectory).Snapshot());
    }

    [Fact]
    public async Task Headless_WebOff_OffersNoWebTool_AndTheRulesLoseTheWebSentence()
    {
        ServerOn1234("llama");
        _settings.Update(d => d.WebTools = false);
        _chat.EnqueueText("Hi.");

        await Headless("hello\n");

        Assert.Equal(
            (string[])["get_current_time", "shift_date", "date_difference", "neon_help", .. FileToolNames.All, .. GitToolNames.All, .. ShellToolNames.All, "recall_memory", "skill_editor", "session_manager"],
            _chat.Options[0]!.Tools!.Cast<AIFunction>().Select(t => t.Name).ToArray());
        Assert.DoesNotContain(Assistant.WebRule, _chat.Requests[0][0].Text!);
    }

    [Fact]
    public async Task Headless_NeonHelpSwitchedOff_IsNotOffered_AndItsRuleGoes()
    {
        // neon_help stands beside the clock headless too (2026-10-02); /tools' list takes it out, and its sentence with it.
        ServerOn1234("llama");
        _settings.Update(d => d.ToolsDisabled = [NeonHelpTool.ToolName]);
        _chat.EnqueueText("Hi.");

        await Headless("hello\n");

        Assert.DoesNotContain(NeonHelpTool.ToolName, _chat.Options[0]!.Tools!.Cast<AIFunction>().Select(t => t.Name));
        Assert.Equal(SkilledPrompt(false, [], web: true, help: false), _chat.Requests[0][0].Text);
        Assert.DoesNotContain(Assistant.HelpRule, _chat.Requests[0][0].Text!);
    }

    [Fact]
    public async Task Headless_HelpToolsOff_OffersNoNeonHelp_AndItsRuleGoes()
    {
        // Help tools (2026-10-18) reaches headless too, read per turn.
        ServerOn1234("llama");
        _settings.Update(d => d.HelpTools = false);
        _chat.EnqueueText("Hi.");

        await Headless("hello\n");

        Assert.DoesNotContain(NeonHelpTool.ToolName, _chat.Options[0]!.Tools!.Cast<AIFunction>().Select(t => t.Name));
        Assert.Equal(SkilledPrompt(false, [], web: true, help: false), _chat.Requests[0][0].Text);
    }

    [Fact]
    public async Task Headless_ClockToolsOff_OffersNoClockTool_NoClockSentence_AndNoOpeningClockCall()
    {
        // Clock tools (2026-10-18) reaches headless too, read per turn: the cwd and memory pairs open the conversation, no clock ahead of them.
        ServerOn1234("llama");
        _settings.Update(d => d.ClockTools = false);
        _chat.EnqueueText("Hi.");

        await Headless("hello\n");

        var offered = _chat.Options[0]!.Tools!.Cast<AIFunction>().Select(t => t.Name).ToArray();
        Assert.DoesNotContain(offered, n => n is "get_current_time" or "shift_date" or "date_difference");
        Assert.Contains(NeonHelpTool.ToolName, offered);
        var request = _chat.Requests[0];
        Assert.Equal(SkilledPrompt(false, [], web: true, clock: false), request[0].Text);
        Assert.DoesNotContain(Assistant.ClockRule, request[0].Text!);
        Assert.DoesNotContain(request, m => m.Contents.OfType<FunctionCallContent>().Any(c => c.CallId == Assistant.OpeningClockCallId));
    }

    [Fact]
    public async Task Headless_ToolsDisabled_FiltersTheOfferedList_TheSameAsTheScreen()
    {
        // The /tools list (2026-09-19) reaches headless through PrepareTurn: read_file and get_current_time gone, the clock call not seeded, the file rule standing.
        ServerOn1234("llama");
        _settings.Update(d => d.ToolsDisabled = ["get_current_time", "read_file"]);
        _chat.EnqueueText("Hi.");

        string output = await Headless("hello\n");

        var offered = _chat.Options[0]!.Tools!.Cast<AIFunction>().Select(t => t.Name).ToArray();
        Assert.DoesNotContain("get_current_time", offered);
        Assert.DoesNotContain("read_file", offered);
        Assert.Contains("write_file", offered);
        Assert.Contains("shift_date", offered);
        var request = _chat.Requests[0];
        Assert.Equal(SkilledPrompt(false, [], web: true), request[0].Text);
        Assert.Contains(Assistant.FileRule, request[0].Text!);
        // The cwd and the memory pairs open the conversation, no clock ahead of them.
        Assert.Equal(new[] { ChatRole.System, ChatRole.User, ChatRole.Assistant, ChatRole.Tool, ChatRole.Assistant, ChatRole.Tool, ChatRole.User }, request.Select(m => m.Role));
        Assert.Equal(Assistant.OpeningCwdCallId, Assert.Single(request[3].Contents.OfType<FunctionResultContent>()).CallId);
        Assert.Equal(Assistant.OpeningMemoryCallId, Assert.Single(request[5].Contents.OfType<FunctionResultContent>()).CallId);
        Assert.Contains("Neon: Hi.", output);
    }

    [Fact]
    public async Task Headless_FilesOff_OffersNoFileTool_SeedsNoCwdCall_AndTheRulesLoseTheFileSentences()
    {
        ServerOn1234("llama");
        _settings.Update(d => d.FileTools = false);
        _chat.EnqueueText("Hi.");

        string output = await Headless("hello\n");

        Assert.Equal(
            (string[])["get_current_time", "shift_date", "date_difference", "neon_help", .. GitToolNames.All, .. ShellToolNames.All, "web_search", "web_fetch", "open_url", "web_links", "web_save_link", "recall_memory", "skill_editor", "session_manager"],
            _chat.Options[0]!.Tools!.Cast<AIFunction>().Select(t => t.Name).ToArray());
        var request = _chat.Requests[0];
        Assert.Equal(SkilledPrompt(false, [], web: true, files: false), request[0].Text);
        Assert.DoesNotContain(Assistant.FileRule, request[0].Text!);
        Assert.Contains(Assistant.WebRule, request[0].Text!);
        // The clock and the memory pairs open the conversation, no cwd between them.
        Assert.Equal(new[] { ChatRole.System, ChatRole.User, ChatRole.Assistant, ChatRole.Tool, ChatRole.Assistant, ChatRole.Tool, ChatRole.User }, request.Select(m => m.Role));
        Assert.Equal(Assistant.OpeningClockCallId, Assert.Single(request[3].Contents.OfType<FunctionResultContent>()).CallId);
        Assert.Equal(Assistant.OpeningMemoryCallId, Assert.Single(request[5].Contents.OfType<FunctionResultContent>()).CallId);
        Assert.DoesNotContain("[tool] get_working_directory", output);
        Assert.Contains("Neon: Hi.", output);
    }

    [Fact]
    public async Task Headless_Skills_TheCatalogTheToolsAndTheNotes_LikeTheScreen()
    {
        ServerOn1234("llama");
        string skills = Path.Combine(_settings.ProfileDirectory, "skills", "haiku");
        Directory.CreateDirectory(skills);
        File.WriteAllText(Path.Combine(skills, "SKILL.md"), "---\nname: haiku\ndescription: Writes haiku.\n---\nFive, seven, five.\n");
        string files = Path.Combine(_settings.ProfileDirectory, "files");
        Directory.CreateDirectory(files);
        File.WriteAllText(Path.Combine(files, "AGENTS.md"), "The notes.");
        _chat.Enqueue(FakeChatClient.Call("c1", "load_skill", new Dictionary<string, object?> { ["name"] = "haiku" }));
        _chat.EnqueueText("Old pond.");

        string output = await Headless("a haiku\n");

        Assert.Equal(
            (string[])["get_current_time", "shift_date", "date_difference", "neon_help", .. FileToolNames.All, .. GitToolNames.All, .. ShellToolNames.All, "web_search", "web_fetch", "open_url", "web_links", "web_save_link", "download_file", "recall_memory", "load_skill", "skill_editor", "session_manager"],
            _chat.Options[0]!.Tools!.Cast<AIFunction>().Select(t => t.Name).ToArray());
        var haiku = new Skill("haiku", "Writes haiku.", SkillScope.Profile, skills);
        Assert.Equal(Assistant.SystemPrompt(false, [], web: true, project: new ProjectNotes("AGENTS.md", "The notes."), skills: [haiku], sessions: true, timers: false, git: true, shell: true, native: true, help: true, save: false), _chat.Requests[0][0].Text);   // read-only, the default since 2026-11-20: no save sentences
        Assert.Contains("[tool] load_skill -> <skill_content name=\"haiku\">", output);
        Assert.True(ConversationHistory.IsSkillResult(Assert.Single(_chat.Requests[1][^1].Contents.OfType<FunctionResultContent>())));
        Assert.Contains("Old pond.", output);

        // Agent skills off: no skill, the notes kept (Project file alone since 2026-11-30); Project file off too: no notes.
        _settings.Update(d => d.AgentSkills = false);
        _chat.EnqueueText("Hi.");
        await Headless("hello\n");
        Assert.DoesNotContain("skill_editor", _chat.Options[2]!.Tools!.Cast<AIFunction>().Select(t => t.Name));
        Assert.Equal(Assistant.SystemPrompt(false, [], web: true, project: new ProjectNotes("AGENTS.md", "The notes."), sessions: true, timers: false, git: true, shell: true, native: true, help: true, save: false), _chat.Requests[2][0].Text);
        _settings.Update(d => d.ProjectFile = false);
        _chat.EnqueueText("Hi.");
        await Headless("hello\n");
        Assert.Equal(Assistant.SystemPrompt(false, [], web: true, sessions: true, timers: false, git: true, shell: true, native: true, help: true, save: false), _chat.Requests[3][0].Text);
    }

    /// <summary>The vault's README.md (2026-12-18): the headless rules send the model to it as the screen's do.</summary>
    [Fact]
    public async Task Headless_TheVaultsReadme_IsNamedInTheRules()
    {
        ServerOn1234("llama");
        string vault = Path.Combine(_dir, "Vault");
        Directory.CreateDirectory(Path.Combine(vault, ".obsidian"));
        File.WriteAllText(Path.Combine(vault, "README.md"), "The vault's rules.");
        _settings.Update(d => { d.ObsidianTools = true; d.ObsidianVault = vault; });
        _chat.EnqueueText("Hi.");

        await Headless("hello\n");

        Assert.Contains(Assistant.ObsidianReadmeRule, _chat.Requests[0][0].Text!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Headless_MemoryOff_OffersTheClockToolsOnly()
    {
        ServerOn1234("llama");
        _settings.Update(d => d.MemoryMode = "disabled");
        _chat.EnqueueText("Hi.");

        await Headless("hello\n");

        Assert.Equal(
            (string[])["get_current_time", "shift_date", "date_difference", "neon_help", .. FileToolNames.All, .. GitToolNames.All, .. ShellToolNames.All, "web_search", "web_fetch", "open_url", "web_links", "web_save_link", "download_file", "skill_editor", "session_manager"],
            _chat.Options[0]!.Tools!.Cast<AIFunction>().Select(t => t.Name).ToArray());
        Assert.Equal(SkilledPrompt(false, null, web: true), _chat.Requests[0][0].Text);
    }

    [Fact]
    public async Task Headless_LlmToolsOff_SendsNoToolsAndNoOpeningPairs()
    {
        ServerOn1234("llama");
        _settings.Update(d => d.LlmOfferTools = false);
        _chat.EnqueueText("Hi.");

        string output = await Headless("hello\n");

        Assert.Null(_chat.Options[0]!.Tools);
        Assert.Equal([ChatRole.System, ChatRole.User], _chat.Requests[0].Select(m => m.Role));
        Assert.Equal(Assistant.DefaultPersona + "\n\n" + Assistant.PlainTextRule + "\n\n" + MemoryPrompt.DirectiveWithoutTool, _chat.Requests[0][0].Text);
        Assert.Contains("Neon: Hi.", output);
    }

    [Fact]
    public async Task Headless_PersonaFile_ReplacesTheIdentity_PerTurn()
    {
        ServerOn1234("llama");
        Directory.CreateDirectory(NeonSidekick.Settings.Profiles.ConfigsDirectory(_settings.ProfileDirectory));
        string personaPath = Path.Combine(_settings.ProfileDirectory, PersonaFile.FileName);
        File.WriteAllText(personaPath, "You are Rex, a gruff pirate.");
        _chat.EnqueueText("Arr.");
        _chat.EnqueueText("Hello.");
        _chat.BeforeUpdate = (_, _) =>
        {
            if (_chat.Requests.Count == 1)
            {
                File.Delete(personaPath);
            }

            return Task.CompletedTask;
        };

        string output = await Headless("who are you?\nand now?\n");

        Assert.Contains("Neon: Arr.", output);
        Assert.Equal(SkilledPrompt(false, Array.Empty<string>(), "You are Rex, a gruff pirate.", web: true), _chat.Requests[0][0].Text);
        Assert.Equal(SkilledPrompt(false, Array.Empty<string>(), web: true), _chat.Requests[1][0].Text);
    }

    [Fact]
    public async Task Headless_OperataFile_ReplacesTheRules_PerTurn()
    {
        ServerOn1234("llama");
        Directory.CreateDirectory(NeonSidekick.Settings.Profiles.ConfigsDirectory(_settings.ProfileDirectory));
        string operataPath = Path.Combine(_settings.ProfileDirectory, OperataFile.FileName);
        File.WriteAllText(operataPath, "Answer in haiku.");
        _chat.EnqueueText("Hi.");
        _chat.EnqueueText("Hello.");
        _chat.BeforeUpdate = (_, _) =>
        {
            if (_chat.Requests.Count == 1)
            {
                File.Delete(operataPath);
            }

            return Task.CompletedTask;
        };

        string output = await Headless("how do you answer?\nand now?\n");

        Assert.Contains("Neon: Hi.", output);
        Assert.Equal(SkilledPrompt(false, Array.Empty<string>(), null, "Answer in haiku.", web: true), _chat.Requests[0][0].Text);
        Assert.StartsWith(Assistant.DefaultPersona + "\n\nAnswer in haiku.\n\n", _chat.Requests[0][0].Text!, StringComparison.Ordinal);
        Assert.Equal(SkilledPrompt(false, Array.Empty<string>(), web: true), _chat.Requests[1][0].Text);
    }

    [Fact]
    public async Task Headless_VocaliaFile_IsReadButNeverSpoken()
    {
        ServerOn1234("llama");
        Directory.CreateDirectory(NeonSidekick.Settings.Profiles.ConfigsDirectory(_settings.ProfileDirectory));
        File.WriteAllText(Path.Combine(_settings.ProfileDirectory, VocaliaFile.FileName), "Speak like a pirate.");
        _chat.EnqueueText("Hi.");

        string output = await Headless("hello\n");

        Assert.Contains("Neon: Hi.", output);
        Assert.Equal(SkilledPrompt(false, Array.Empty<string>(), web: true), _chat.Requests[0][0].Text);
        Assert.DoesNotContain("pirate", _chat.Requests[0][0].Text!);
    }

    [Fact]
    public async Task Headless_AClockCall_PrintsTheGenericToolLines()
    {
        ServerOn1234("llama");
        _chat.Enqueue(FakeChatClient.Call("c1", "date_difference", new Dictionary<string, object?> { ["from"] = "2026-09-11", ["to"] = "2026-12-25" }));
        _chat.EnqueueText("105 days.");

        string output = await Headless("how long until christmas?\n");

        Assert.Contains("[tool] date_difference {", output);
        Assert.Contains("[tool] date_difference -> 105 days (15 weeks) from 2026-09-11 to 2026-12-25, which is 3 months and 14 days", output);
        Assert.Contains("105 days.", output);
    }

    /// <summary>The picture travels in the history, so headless has view_image like every file tool: the generic lines, and the carrier on the next request.</summary>
    [Fact]
    public async Task Headless_ViewImage_PrintsTheGenericLines_AndTheCarrierFollowsTheResult()
    {
        ServerOn1234("llama");
        _settings.Update(d => d.ImageTools = true);   // the picture tools' own switch since 2026-10-10
        string folder = Path.Combine(_settings.ProfileDirectory, WorkingDirectory.DefaultFolderName);
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "square.bmp"), SmokeChecks.SolidBmp(4, 4));
        _chat.Enqueue(FakeChatClient.Call("c1", ViewImageTool.ToolName, new Dictionary<string, object?> { ["path"] = "square.bmp" }));
        _chat.EnqueueText("A pink square.");

        string output = await Headless("describe square.bmp\n");

        Assert.Contains("[tool] view_image {\"path\":\"square.bmp\"}", output);
        Assert.Contains("[tool] view_image -> square.bmp (4×4 image/png, ", output);
        Assert.Contains("A pink square.", output);
        var second = _chat.Requests[1];
        Assert.Equal(ChatRole.Tool, second[^2].Role);
        Assert.True(ConversationHistory.IsImageCarrier(second[^1]));
        Assert.Single(second[^1].Contents.OfType<DataContent>());
    }

    [Fact]
    public async Task Headless_HonoursTheToolIterationCap()
    {
        ServerOn1234("llama");
        _settings.Update(d => d.LlmMaxToolIterations = 1);
        _chat.Enqueue(FakeChatClient.Call("c1", "date_difference", new Dictionary<string, object?> { ["from"] = "2026-09-11", ["to"] = "2026-12-25" }));
        _chat.Enqueue(FakeChatClient.Call("c2", "date_difference", new Dictionary<string, object?> { ["from"] = "2026-09-11", ["to"] = "2026-12-25" }));

        string output = await Headless("how long?\n", exitCode: 4);

        Assert.Contains("[error] Stopped after 1 tool iterations without a final answer.", output);
        Assert.Single(_chat.Requests);
    }

    [Fact]
    public async Task Headless_FirstTurn_PrintsTheOpeningClockAndCwdLines_AboveThePrefix()
    {
        ServerOn1234("llama");
        _chat.EnqueueText("Hello.").EnqueueText("Again.");

        string output = await Headless("hi\nhi again\n");

        // The three pairs before "Neon: " (the memory last, 2026-09-17), so the prefix and the reply stay on one line; once per conversation.
        string nl = Environment.NewLine;
        string cwd = FileText.Describe(Path.Combine(_settings.ProfileDirectory, WorkingDirectory.DefaultFolderName), isDefault: true);
        Assert.Contains(
            "[tool] get_current_time {}" + nl + "[tool] get_current_time -> Friday 11 September 2026, 14:05 (Pacific Daylight Time, UTC-07:00)" + nl
            + "[tool] get_working_directory {}" + nl + "[tool] get_working_directory -> " + cwd + nl
            + "[tool] recall_memory {}" + nl + "[tool] recall_memory -> " + MemoryPrompt.NothingRemembered + nl + "Neon: Hello." + nl,
            output);
        Assert.Contains("Neon: Again.", output);
        Assert.Equal(6, output.Split("[tool]").Length - 1);
        var request = _chat.Requests[0];
        Assert.Equal(new[] { ChatRole.System, ChatRole.User, ChatRole.Assistant, ChatRole.Tool, ChatRole.Assistant, ChatRole.Tool, ChatRole.Assistant, ChatRole.Tool, ChatRole.User }, request.Select(m => m.Role));
        Assert.Equal(Assistant.OpeningClockCallId, Assert.Single(request[3].Contents.OfType<FunctionResultContent>()).CallId);
        var cwdResult = Assert.Single(request[5].Contents.OfType<FunctionResultContent>());
        Assert.Equal(Assistant.OpeningCwdCallId, cwdResult.CallId);
        Assert.Equal(cwd, cwdResult.Result);
        var memoryResult = Assert.Single(request[7].Contents.OfType<FunctionResultContent>());
        Assert.Equal(Assistant.OpeningMemoryCallId, memoryResult.CallId);
        Assert.Equal(MemoryPrompt.NothingRemembered, memoryResult.Result);
    }

    [Fact]
    public async Task Headless_NoServer_SaysSo_AndAnswersEveryLineWithAnError()
    {
        string output = await Headless("hello\n", exitCode: 4);

        Assert.Contains(SidekickApp.HeadlessNoServerLine, output);
        Assert.Contains("Neon: " + SidekickApp.HeadlessNoAssistantReply, output);
        Assert.Empty(_chat.Requests);
    }

    [Fact]
    public async Task Headless_ScanDisabled_SaysSo_AndAsksNothing()
    {
        // The server on :1234 is up; with no server saved and no URL, headless connects nothing and says why (2026-09-15; the scan setting
        // disabled until 2026-12-11).
        ServerOn1234("llama");
        _settings.Update(d => d.LlmServers = []);

        string output = await Headless("hello\n", exitCode: 4);

        Assert.Contains(SidekickApp.HeadlessNoServerLine, output);
        Assert.Contains("Neon: " + SidekickApp.HeadlessNoAssistantReply, output);
        Assert.Empty(_http.Requests);
        Assert.Empty(_chat.Requests);
    }

    [Fact]
    public async Task Headless_AFreshProfile_ScansNothing_AndOffersNoToolGroup()
    {
        // The defaults of 2026-09-29 (the user's call): no scan, the tool groups and the shell off. The server on :1234 is up,
        // yet a blank URL asks nothing; with a URL, the request carries none of the groups that went off.
        ServerOn1234("llama");
        var fresh = new AppSettingsData();
        _settings.Update(d => { d.LlmServers = fresh.LlmServers; d.FileTools = fresh.FileTools; d.WebTools = fresh.WebTools; d.ShellCommandPolicy = fresh.ShellCommandPolicy; });

        string output = await Headless("hello\n", exitCode: 4);

        Assert.Contains(SidekickApp.HeadlessNoServerLine, output);
        Assert.Empty(_http.Requests);

        _settings.Update(d => d.LlmUrl = "http://127.0.0.1:1234/v1");
        _chat.EnqueueText("Hi.");
        await Headless("hello\n");

        var tools = _chat.Options[^1]!.Tools!.Select(t => t.Name).ToList();
        Assert.DoesNotContain(tools, t => t.StartsWith("web_", StringComparison.Ordinal) || t == "run_command" || t == "read_file");
    }

    [Fact]
    public async Task Headless_NoServerLine_NamesTheVariable()
    {
        Assert.Equal("LLM: no server set. Pass --url or set NEONSIDEKICK_LLM_URL.", SidekickApp.HeadlessNoServerLine);
        Assert.Equal("[error] No LLM server. Set NEONSIDEKICK_LLM_URL and restart.", SidekickApp.HeadlessNoAssistantReply);
        await Task.CompletedTask;
    }

    /// <summary>
    /// <c>/rewind [n]</c> headless (2026-09-30): n messages back at once, the dropped line printed, the stored session cut to
    /// match; nothing to rewind and a bad count say so.
    /// </summary>
    [Fact]
    public async Task Headless_Rewind_GoesBackAndPrintsTheDroppedLine_AndTheStoreFollows()
    {
        ServerOn1234("llama");
        _chat.EnqueueText("one").EnqueueText("two").EnqueueText("three").EnqueueText("again");

        string output = await Headless("/rewind\nfirst\nsecond\nthird\n/rewind 4\n/rewind 2\nsecond again\n", exitCode: 4);

        Assert.Contains("Neon: " + RewindText.NothingNotice, output);
        Assert.Contains("[error] " + RewindText.UsageError(3), output);
        Assert.Contains("Neon: " + RewindText.RewoundNotice(2, "second"), output);
        Assert.Contains("[notice] " + RewindText.HeadlessLineNotice("second"), output);
        Assert.Equal(4, _chat.Requests.Count);
        Assert.Equal(["first", "second again"], _chat.Requests[3].Where(ConversationHistory.IsTurnStart).Select(m => m.Text));
        using var store = new NeonSidekick.Sessions.SessionStore(_settings.ProfileDirectory);
        var record = store.Load(Assert.Single(store.List(0)).Id)!;
        Assert.Equal(["first", "second again"], record.Turns.Select(t => t.UserText));
    }

    /// <summary>
    /// <c>/undo</c> and <c>/rewind … files</c> headless (2026-10-28, the checkpoints plan): nothing asks, so the files go back as typed and the
    /// next line's turn carries the model's note; with nothing kept it says so; a purge runs as typed.
    /// </summary>
    [Fact]
    public async Task Headless_Undo_PutsTheFilesBack_AndTheNextTurnCarriesTheNote()
    {
        ServerOn1234("llama");
        _checkpoints = new Fakes.FakeCheckpointStore();
        string file = Path.Combine(_settings.ProfileDirectory, WorkingDirectory.DefaultFolderName, "note.txt");
        _chat.Enqueue(FakeChatClient.Call("c1", "write_file", new Dictionary<string, object?> { ["path"] = "note.txt", ["content"] = "hello" }))
            .EnqueueText("Written.")
            .EnqueueText("Noted.")
            .Enqueue(FakeChatClient.Call("c2", "write_file", new Dictionary<string, object?> { ["path"] = "two.txt", ["content"] = "two" }))
            .EnqueueText("Two.")
            .EnqueueText("Back.");

        string output = await Headless("/undo\nwrite a note\n/undo 0\n/undo\nwhat now\nwrite two\n/rewind files\nafter\n/undo purge\n", exitCode: 4);

        Assert.Contains("Neon: " + UndoText.NothingToUndo, output);
        Assert.Contains("[error] " + UndoText.UsageError, output);
        Assert.False(File.Exists(file));
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(file)!, "two.txt")));   // /rewind files
        string note = _chat.Requests[2].Select(ConversationHistory.UndoNoteOf).Single(n => n is not null)!;
        Assert.Contains("\"write a note\"", note, StringComparison.Ordinal);
        Assert.Contains("Neon: " + UndoText.NothingToPurge, output);
        Assert.Empty(_checkpoints.Records);
    }

    /// <summary>Headless sweeps the profile's file checkpoints at start, as the screen does at a profile's load (2026-10-28, review P3-10).</summary>
    [Fact]
    public async Task Headless_Startup_SweepsTheProfilesCheckpoints()
    {
        ServerOn1234("llama");
        _checkpoints = new Fakes.FakeCheckpointStore();

        await Headless("");

        Assert.Equal([_settings.ProfileDirectory], _checkpoints.Swept);
    }

    /// <summary>
    /// A turn that throws past the headless turn gives up its checkpoint, never holding the store till exit (2026-10-28, review P10-02): here
    /// the output's reader goes away as the reply is written, so even the turn's own error line can't be written.
    /// </summary>
    [Fact]
    public async Task Headless_ATurnThatThrows_AbandonsItsCheckpoint()
    {
        ServerOn1234("llama");
        _checkpoints = new Fakes.FakeCheckpointStore();
        _chat.Enqueue(FakeChatClient.Call("c1", "write_file", new Dictionary<string, object?> { ["path"] = "note.txt", ["content"] = "hello" }))
            .EnqueueText("Never.");
        var app = App(stdin: new StringReader("write a note\n"), stdout: new BreaksOn("Never."));

        try
        {
            await app.RunAsync(SidekickOptions.None with { Headless = true }, CancellationToken.None);
        }
        catch (IOException)
        {
            // the throw goes on past the turn; what matters is the store let go
        }

        Assert.Single(_checkpoints.Begun);
        Assert.Equal(1, _checkpoints.Abandoned);
        Assert.Empty(_checkpoints.Records);
    }

    /// <summary>
    /// A headless <c>/rewind files</c> that can't put everything back (a file open in another program, kept for another try) says so and
    /// rewinds nothing: the conversation and the checkpoint stay (2026-10-28, review P4-04). A skipped conflict is a choice and goes ahead.
    /// </summary>
    [WindowsFact]
    public async Task Headless_RewindFiles_NotAllBack_KeepsTheConversation()
    {
        ServerOn1234("llama");
        _checkpoints = new Fakes.FakeCheckpointStore();
        string file = Path.Combine(_settings.ProfileDirectory, WorkingDirectory.DefaultFolderName, "note.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "before");
        _chat.Enqueue(FakeChatClient.Call("c1", "write_file", new Dictionary<string, object?> { ["path"] = "note.txt", ["content"] = "hello", ["mode"] = "overwrite" }))
            .EnqueueText("Written.")
            .EnqueueText("Fine.")
            .EnqueueText("After.");
        FileStream? held = null;
        _chat.BeforeUpdateOf = (request, _, _) =>
        {
            if (request == 2)
            {
                held ??= new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);   // as Word holds a document
            }

            return Task.CompletedTask;
        };

        string output;
        try
        {
            output = await Headless("write a note\nhow are you\n/rewind 2 files\nafter\n", exitCode: 4);
        }
        finally
        {
            held?.Dispose();
        }

        Assert.Contains("[notice] " + RewindText.NotAllBack, output);
        Assert.Equal("hello", File.ReadAllText(file));
        Assert.Single(_checkpoints.Records);
        Assert.Contains(_chat.Requests[^1], m => m.Text == "write a note");
    }

    /// <summary>An output whose reader went away once <paramref name="text"/> is written: that write and every later one throws.</summary>
    private sealed class BreaksOn(string text) : TextWriter
    {
        private readonly System.Text.StringBuilder _written = new();
        private bool _broken;

        public override System.Text.Encoding Encoding => System.Text.Encoding.UTF8;

        public override void Write(char value)
        {
            if (_broken)
            {
                throw new IOException("The pipe has been ended.");
            }

            _written.Append(value);
            if (_written.ToString().EndsWith(text, StringComparison.Ordinal))
            {
                _broken = true;
                throw new IOException("The pipe has been ended.");
            }
        }
    }

    /// <summary>A headless <c>/bench</c> run starts from a clean slate, as the screen's does (2026-09-30): the turn before it is forgotten.</summary>
    [Fact]
    public async Task Headless_TestRun_ForgetsTheConversationFirst()
    {
        ServerOn1234("llama");
        _chat.EnqueueText("Hi.").EnqueueText("Drawer.").EnqueueText("Ok.");

        string output = await Headless("hello\n/bench mind\nafter\n");

        Assert.Contains("1/1 passed", output);
        Assert.Equal(3, _chat.Requests.Count);
        Assert.Equal(["after"], _chat.Requests[2].Where(ConversationHistory.IsTurnStart).Select(m => m.Text));
    }

    [Fact]
    public async Task Headless_ClearForgetsTheConversation()
    {
        ServerOn1234("llama");
        _chat.EnqueueText("one").EnqueueText("two");

        string output = await Headless("first\n/clear\nsecond\n");

        Assert.Contains("Neon: (conversation cleared)", output);
        Assert.Equal(2, _chat.Requests.Count);
        Assert.Equal(new[] { ChatRole.System, ChatRole.User, ChatRole.Assistant, ChatRole.Tool, ChatRole.Assistant, ChatRole.Tool, ChatRole.Assistant, ChatRole.Tool, ChatRole.User }, _chat.Requests[1].Select(m => m.Role));
    }

    [Fact]
    public async Task Headless_NewForgetsTheConversation_UnderItsOwnLine()
    {
        // No screen to keep or wipe: /new is /clear here, under the screen's notice (2026-09-16).
        ServerOn1234("llama");
        _chat.EnqueueText("one").EnqueueText("two");

        string output = await Headless("first\n/NEW\nsecond\n");

        Assert.Contains("Neon: " + ChatScreen.NewConversationNotice, output);
        Assert.DoesNotContain("(conversation cleared)", output);
        Assert.Equal(2, _chat.Requests.Count);
        Assert.Equal(new[] { ChatRole.System, ChatRole.User, ChatRole.Assistant, ChatRole.Tool, ChatRole.Assistant, ChatRole.Tool, ChatRole.Assistant, ChatRole.Tool, ChatRole.User }, _chat.Requests[1].Select(m => m.Role));
    }

    [Fact]
    public async Task Headless_SplashForgetsTheConversation_AsClearDoes()
    {
        // No screen to wipe and no pane to draw a picture on: /splash is /clear here (2026-09-19).
        ServerOn1234("llama");
        _chat.EnqueueText("one").EnqueueText("two");

        string output = await Headless("first\n/splash\nsecond\n");

        Assert.Contains("Neon: (conversation cleared)", output);
        Assert.DoesNotContain(ChatScreen.NewConversationNotice, output);
        Assert.Equal(2, _chat.Requests.Count);
        Assert.Equal(new[] { ChatRole.System, ChatRole.User, ChatRole.Assistant, ChatRole.Tool, ChatRole.Assistant, ChatRole.Tool, ChatRole.Assistant, ChatRole.Tool, ChatRole.User }, _chat.Requests[1].Select(m => m.Role));
    }

    [Fact]
    public async Task Headless_Compact_SummarisesTheOlderTurns_AndNoticesOnTheReplyLine()
    {
        ServerOn1234("llama");
        _settings.Update(d => d.LlmCompactKeepRecent = 1);
        _chat.EnqueueText("one").EnqueueText("two");
        _chat.Enqueue(FakeChatClient.Text("A summary."), FakeChatClient.Usage(300, 20));
        _chat.EnqueueText("three");

        string output = await Headless("first\nsecond\n/compact focus the first question\nthird\n");   // focus's word since 2026-12-09 (Item #22)

        Assert.Contains("Neon: (🗜️ compacted · messages 11 → 9 · tokens 300 → 20)", output);
        Assert.Equal(4, _chat.Requests.Count);
        Assert.Equal(ConversationCompactor.SummaryRequest("the first question"), _chat.Requests[2][^1].Text);
        Assert.Equal(new[] { ChatRole.System, ChatRole.User, ChatRole.Assistant, ChatRole.Tool, ChatRole.Assistant, ChatRole.Tool, ChatRole.Assistant, ChatRole.Tool, ChatRole.User, ChatRole.Assistant, ChatRole.User }, _chat.Requests[3].Select(m => m.Role));
        Assert.StartsWith(ConversationCompactor.SummaryPreamble, _chat.Requests[3][1].Text);
        Assert.Contains("Neon: three", output);
    }

    /// <summary>
    /// Headless <c>/compact</c>'s other forms (2026-12-09, Item #22): <c>auto 75</c> and bare <c>auto</c> are errors naming the screen, a plain word
    /// the usage line, a failed one; none is read as a focus, so nothing is compacted and no request sent.
    /// </summary>
    [Fact]
    public async Task Headless_CompactAuto_AndAPlainWord_AreErrors_NeverAFocus()
    {
        ServerOn1234("llama");

        string output = await Headless("/compact auto 75\n/compact auto\n/compact keep the notes\n", exitCode: 4);   // the usage line fails the run

        Assert.Contains("[error] " + CompactionText.HeadlessAutoError, output);
        Assert.Contains("[error] " + CompactionText.HeadlessAutoLandError, output);
        Assert.Contains("[error] " + CompactionText.CompactUsage, output);
        Assert.Empty(_chat.Requests);
        Assert.Equal(90, _settings.Current.LlmAutoCompactPercent);
    }

    [Fact]
    public async Task Headless_Compact_ShowSummary_PrintsTheSummarysLines_AsNotices()
    {
        // Model › Compact show summary headless (2026-09-21): the detail lines follow the reply line, each a [notice] row.
        ServerOn1234("llama");
        _settings.Update(d => { d.LlmCompactKeepRecent = 1; d.LlmCompactShowSummary = true; });
        _chat.EnqueueText("one").EnqueueText("two");
        _chat.Enqueue(FakeChatClient.Text("A summary.\nOf two lines."), FakeChatClient.Usage(300, 20));
        _chat.EnqueueText("three");

        string output = await Headless("first\nsecond\n/compact\nthird\n");

        Assert.Contains("Neon: (🗜️ compacted · messages 11 → 9 · tokens 300 → 20)" + Environment.NewLine + "[notice] A summary." + Environment.NewLine + "[notice] Of two lines." + Environment.NewLine + "[notice] (🗜️ 6 messages protected at the start)" + Environment.NewLine + "[notice] (🗜️ 2 messages protected at the end)" + Environment.NewLine, output);
    }

    /// <summary>
    /// A /compact whose summarizer request the server refuses as too long names the server's window (2026-11-10, review P17-2): a
    /// [notice] before the failure line, which stays a failure.
    /// </summary>
    [Fact]
    public async Task Headless_Compact_ATooLongSummary_NamesTheServersWindow()
    {
        ServerOn1234("llama");
        _settings.Update(d => d.LlmCompactKeepRecent = 1);
        _chat.EnqueueText("one").EnqueueText("two");
        _chat.Enqueue(FakeChatClient.Text("unused"));
        _chat.BeforeUpdate = (i, _) => _chat.Requests.Count == 3 && i == 0
            ? throw new NeonSidekick.Llm.Anthropic.AnthropicApiException(400, "invalid_request_error", "prompt is too long: 3000 tokens > 2048 maximum")
            : Task.CompletedTask;

        string output = await Headless("first\nsecond\n/compact\n", exitCode: 4);

        int notice = output.IndexOf("[notice] " + CompactionText.ServerLimitNotice(2_048), StringComparison.Ordinal);
        int failed = output.IndexOf(CompactionText.FailedPrefix, StringComparison.Ordinal);
        Assert.True(notice >= 0, output);
        Assert.True(failed > notice, output);
    }

    [Fact]
    public async Task Headless_Compact_NothingOlder_AndAFailure_AreReplyLines()
    {
        ServerOn1234("llama");
        _settings.Update(d => d.LlmCompactKeepRecent = 1);
        _chat.EnqueueText("one").EnqueueText("two");
        _chat.Enqueue(FakeChatClient.Text("half"));
        _chat.BeforeUpdate = (i, _) => _chat.Requests.Count == 3 && i == 0 ? throw new HttpRequestException("gone") : Task.CompletedTask;

        string output = await Headless("/compact\nfirst\nsecond\n/compact\n", exitCode: 4);

        Assert.Contains("Neon: " + CompactionText.NothingToCompact, output);
        Assert.Contains("Neon: 🗜️ Compact failed: HttpRequestException: gone", output);
        Assert.Equal(3, _chat.Requests.Count);
    }

    [Fact]
    public async Task Headless_AutoCompact_FiresPastTheShare_AsANoticeLine()
    {
        ServerOn1234("llama");
        _http.Map("http://127.0.0.1:1234/api/v0/models", HttpStatusCode.OK,
            "{\"object\":\"list\",\"data\":[{\"id\":\"llama\",\"object\":\"model\",\"state\":\"loaded\",\"max_context_length\":4096,\"loaded_context_length\":100}]}");
        _settings.Update(d => { d.LlmCompactKeepRecent = 1; d.LlmAutoCompactPercent = 50; });   // 50 the floor since 2026-12-09 (Item #22)
        _chat.Enqueue(FakeChatClient.Text("one"), FakeChatClient.Usage(45, 10));
        _chat.EnqueueText("two");
        _chat.Enqueue(FakeChatClient.Text("A summary."), FakeChatClient.Usage(30, 4));
        _chat.EnqueueText("three");

        string output = await Headless("first\nsecond\nthird\n");

        Assert.Contains("[notice] (🗜️ auto-compacted at 55% · messages 11 → 9 · tokens 30 → 4)", output);
        Assert.Equal(4, _chat.Requests.Count);
        Assert.Equal(ConversationCompactor.SummaryInstruction, _chat.Requests[2][0].Text);
    }

    /// <summary>
    /// The plan's floor headless (2026-10-18): 610 of a 1,000-token window is under the 80 % share alone, but a 2,000+ character plan
    /// file while planning leaves room for its presentation, so the next message compacts first.
    /// </summary>
    [Fact]
    public async Task Headless_AutoCompact_PlanFloor_FiresForALargePlanFile()
    {
        ServerOn1234("llama");
        _http.Map("http://127.0.0.1:1234/api/v0/models", HttpStatusCode.OK,
            "{\"object\":\"list\",\"data\":[{\"id\":\"llama\",\"object\":\"model\",\"state\":\"loaded\",\"max_context_length\":4096,\"loaded_context_length\":1000}]}");
        _settings.Update(d => { d.LlmCompactKeepRecent = 1; d.LlmAutoCompactPercent = 80; });
        _chat.Enqueue(FakeChatClient.Text("one"), FakeChatClient.Usage(10, 15));
        _chat.Enqueue(FakeChatClient.Call("p1", PresentPlanTool.ToolName, new Dictionary<string, object?>
        {
            [PresentPlanTool.TitleArgument] = "Guide",
            [PresentPlanTool.NameArgument] = "add-guide",
            [PresentPlanTool.MarkdownArgument] = "# Guide\n\n- [ ] Write it\n" + new string('x', 2000),
        }));
        _chat.Enqueue(FakeChatClient.Text("Saved."), FakeChatClient.Usage(600, 10));
        _chat.Enqueue(FakeChatClient.Text("A summary."), FakeChatClient.Usage(30, 4));
        _chat.EnqueueText("ok");

        string output = await Headless("first\n/plan Add a guide\nmore\n");

        Assert.Contains("[notice] (🗜️ auto-compacted at 61%", output);
        Assert.Equal(5, _chat.Requests.Count);
        Assert.Equal(ConversationCompactor.SummaryInstruction, _chat.Requests[3][0].Text);
    }

    [Fact]
    public async Task Headless_ToolCompact_PrunesMidTurn_AsANoticeLine_AndTheAutoCompactPrunesTheKeptTurn()
    {
        ServerOn1234("llama");
        _http.Map("http://127.0.0.1:1234/api/v0/models", HttpStatusCode.OK,
            "{\"object\":\"list\",\"data\":[{\"id\":\"llama\",\"object\":\"model\",\"state\":\"loaded\",\"max_context_length\":4096,\"loaded_context_length\":100}]}");
        _settings.Update(d => { d.LlmAutoCompactPercent = 50; d.LlmToolCompactType = "prune"; });   // 50 the floor since 2026-12-09   // prune alone (compact is the default since 2026-09-28)
        string folder = Path.Combine(_settings.ProfileDirectory, WorkingDirectory.DefaultFolderName);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "big.txt"), new string('x', 600));
        _chat.Enqueue(FakeChatClient.Call("c1", ReadFileTool.ToolName, new Dictionary<string, object?> { ["path"] = "big.txt" }), FakeChatClient.Usage(10, 5));
        _chat.Enqueue(FakeChatClient.Call("c2", ReadFileTool.ToolName, new Dictionary<string, object?> { ["path"] = "big.txt" }), FakeChatClient.Usage(30, 5));
        _chat.Enqueue(FakeChatClient.Call("c3", ReadFileTool.ToolName, new Dictionary<string, object?> { ["path"] = "big.txt" }), FakeChatClient.Usage(31, 5));
        _chat.EnqueueText("read thrice");
        _chat.EnqueueText("later");

        string output = await Headless("first\nsecond\n");

        // The guard judges the next request (2026-09-28): the reported 35 and 36 tokens plus the 618-character result just appended
        // (206 tokens at three characters each, 2026-11-09).
        Assert.Contains("[notice] (✂️ context at 241%: pruned 1 tool result from this turn)", output);
        Assert.Contains("[notice] (✂️ context at 242%: pruned 1 tool result from this turn)", output);
        Assert.Contains("read thrice", output);
        Assert.Equal(5, _chat.Requests.Count);
        static string ResultOf(IReadOnlyList<ChatMessage> request, string callId) =>
            (string)request.Where(m => m.Role == ChatRole.Tool).SelectMany(m => m.Contents.OfType<FunctionResultContent>()).Single(r => r.CallId == callId).Result!;
        Assert.Equal("(a 618-character result, pruned by /compact)", ResultOf(_chat.Requests[2], "c1"));
        Assert.EndsWith(new string('x', 600), ResultOf(_chat.Requests[2], "c2"));
        Assert.Equal("(a 618-character result, pruned by /compact)", ResultOf(_chat.Requests[3], "c2"));
        Assert.EndsWith(new string('x', 600), ResultOf(_chat.Requests[3], "c3"));
        // The second message: the automatic compact (36 % in use) has nothing older (one turn, two kept) and nothing left to stub — c3 is the last iteration and stays — so it is silent.
        Assert.DoesNotContain("auto-compacted", output);
        Assert.EndsWith(new string('x', 600), ResultOf(_chat.Requests[4], "c3"));
    }

    /// <summary>
    /// A request the server rejects as too long (2026-11-09), headless: the older turn pruned, the smaller window it names and the retry
    /// each a <c>[notice]</c> line, and the run not counted as failed.
    /// </summary>
    [Fact]
    public async Task Headless_ToolCompact_AnOverflow_IsShrunkAndSentAgain_AsNoticeLines()
    {
        ServerOn1234("llama");
        _http.Map("http://127.0.0.1:1234/api/v0/models", HttpStatusCode.OK,
            "{\"object\":\"list\",\"data\":[{\"id\":\"llama\",\"object\":\"model\",\"state\":\"loaded\",\"max_context_length\":4096,\"loaded_context_length\":1000}]}");
        _settings.Update(d => d.LlmToolCompactType = "prune");
        string folder = Path.Combine(_settings.ProfileDirectory, WorkingDirectory.DefaultFolderName);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "big.txt"), new string('x', 3000));
        _chat.Enqueue(FakeChatClient.Call("c1", ReadFileTool.ToolName, new Dictionary<string, object?> { ["path"] = "big.txt" }), FakeChatClient.Usage(10, 5));
        _chat.Enqueue(FakeChatClient.Text("read"), FakeChatClient.Usage(20, 5));
        _chat.EnqueueText("unused");
        _chat.EnqueueText("done");
        _chat.BeforeUpdateOf = (request, i, _) => request == 2 && i == 0
            ? Task.FromException(new NeonSidekick.Llm.OpenAIPlatform.OpenAIApiException(400, NeonSidekick.Llm.ContextOverflowMatch.LlamaCode,
                "request (1200 tokens) exceeds the available context size (900 tokens), try increasing it"))
            : Task.CompletedTask;

        string output = await Headless("first\nsecond\n");

        Assert.Contains("[notice] " + CompactionText.ServerLimitNotice(900), output);
        Assert.Contains("[notice] (✂️ auto-compacted at ", output);
        Assert.Contains("[notice] " + TurnText.OverflowNotice(new ContextOverflow("", 1_200, 900, null)), output);
        Assert.DoesNotContain("[error]", output);
        Assert.Contains("done", output);
        Assert.Equal(4, _chat.Requests.Count);
        static string ResultOf(IReadOnlyList<ChatMessage> request) =>
            (string)request.Where(m => m.Role == ChatRole.Tool).SelectMany(m => m.Contents.OfType<FunctionResultContent>()).Single(r => r.CallId == "c1").Result!;
        Assert.Equal(ConversationCompactor.PrunedStub(ResultOf(_chat.Requests[2]).Length), ResultOf(_chat.Requests[3]));
    }

    [Fact]
    public async Task Headless_ToolCompact_Compact_SummarisesMidTurn_AsANoticeLine()
    {
        // 2026-09-28, the default type: the prune has nothing (one iteration), so the turn before this one becomes a summary.
        ServerOn1234("llama");
        _http.Map("http://127.0.0.1:1234/api/v0/models", HttpStatusCode.OK,
            "{\"object\":\"list\",\"data\":[{\"id\":\"llama\",\"object\":\"model\",\"state\":\"loaded\",\"max_context_length\":4096,\"loaded_context_length\":1000}]}");
        _settings.Update(d => d.LlmAutoCompactPercent = 50);
        string folder = Path.Combine(_settings.ProfileDirectory, WorkingDirectory.DefaultFolderName);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "big.txt"), new string('x', 600));
        _chat.EnqueueText("noted");
        // 525 + the 618-character result's 206 tokens (three characters each, 2026-11-09): 73 %, under the 75 % ceiling.
        _chat.Enqueue(FakeChatClient.Call("c1", ReadFileTool.ToolName, new Dictionary<string, object?> { ["path"] = "big.txt" }), FakeChatClient.Usage(520, 5));
        _chat.Enqueue(FakeChatClient.Text("The user said first."), FakeChatClient.Usage(40, 3));
        _chat.EnqueueText("read it");

        string output = await Headless("first\nsecond\n");

        Assert.Contains("[notice] (🗜️ auto-compacted at 73% · ", output);
        Assert.Contains(" · tokens 40 → 3)", output);
        Assert.Contains("read it", output);
        Assert.Equal(4, _chat.Requests.Count);
        Assert.Equal(ConversationCompactor.SummaryPreamble + "The user said first.", _chat.Requests[3][1].Text);
    }

    [Fact]
    public async Task Headless_ToolActivityAndNotices_GetTheirOwnBracketedLines()
    {
        ServerOn1234("llama");
        _chat.Enqueue(FakeChatClient.Call("c1", "nope"));
        _chat.EnqueueText("after");
        _chat.EnqueueText("par", "tial");

        string output = await Headless("one\ntwo\n");

        Assert.Contains("[tool] nope {}", output);
        Assert.Contains("[tool] nope -> Error: unknown tool 'nope'.", output);
        Assert.Contains("Neon: " + Environment.NewLine + "[tool]", output); // the bracketed line starts on its own line
        Assert.Contains("after", output);
        Assert.Contains("Neon: partial", output);
    }

    [Fact]
    public async Task Headless_ServerErrorMidStream_BecomesAnErrorLine_AndTheLoopSurvives()
    {
        ServerOn1234("llama");
        _chat.EnqueueText("par", "tial").EnqueueText("fine");
        _chat.ThrowAt = 1;

        string output = await Headless("one\ntwo\n", exitCode: 4);

        // Not asserted as adjacent lines: DiagnosticLog is process-wide, and a Warning raised by a
        // test running in parallel can be forwarded between these two.
        Assert.Contains("Neon: par" + Environment.NewLine, output);
        Assert.Contains("[error] Model error: HttpRequestException: scripted failure", output);
        Assert.Contains("Neon: fine", output);
    }

    [Fact]
    public async Task Headless_ADeadConfiguredUrl_IsSaidOnItsLlmLine_AndTheEchoIsRestored()
    {
        // A configured URL that does not answer: the probe's line is the log's alone since 2026-10-04 (Info), the LLM line says it.
        var env = new EnvironmentOverrides(n => n == EnvironmentOverrides.LlmUrlVariable ? "http://127.0.0.1:9" : null);
        bool echoBefore = DiagnosticLog.EchoToConsole;

        string output = await Headless("/exit\n", env);

        Assert.DoesNotContain("[Llm] http://127.0.0.1:9/v1 did not answer /v1/models", output);
        Assert.Contains("LLM: http://127.0.0.1:9/v1 model=local-model (configured, not answering)", output);
        Assert.Equal(echoBefore, DiagnosticLog.EchoToConsole);
    }

    [Fact]
    public async Task Headless_ChatClientFactoryThrows_IsAnErrorNotACrash()
    {
        ServerOn1234("llama");
        string output = await Headless("hi\n", chat: (_, _) => throw new InvalidOperationException("no client"), exitCode: 4);

        Assert.Contains("[App] Could not create the chat client: InvalidOperationException: no client", output);
        Assert.Contains("Neon: " + SidekickApp.HeadlessNoAssistantReply, output);
    }

    [Fact]
    public async Task Headless_UsesTheResolvedTimeouts_ForTheClient()
    {
        ServerOn1234("llama");
        _settings.Update(d => { d.LlmRequestTimeoutSeconds = 100; d.LlmTurnTimeoutSeconds = 90; });
        LlmTimeouts? seen = null;

        await Headless("/exit\n", chat: (_, t) => { seen = t; return _chat; });

        Assert.Equal(new LlmTimeouts(TimeSpan.FromSeconds(75), TimeSpan.FromSeconds(90)), seen);
    }

    [Fact]
    public async Task Headless_QuitCommandExits()
    {
        string output = await Headless("/exit\nnever read\n");
        Assert.DoesNotContain("never read", output);
    }

    // ── Interactive ─────────────────────────────────────────────────────────

    private void PushLine(string text)
    {
        _console.Input.PushText(text);
        _console.Input.PushKey(Keys.Enter);
    }

    /// <summary>
    /// Runs the chat screen over the pushed keys; a scripted console running dry exits 0 on its
    /// own. Wide, because the spinner's clean-up leaves blanking spaces in a TestConsole (the
    /// cursor codes are stripped) and the line after it must not wrap.
    /// </summary>
    private async Task<string> InteractiveAsync(EnvironmentOverrides? env = null, SidekickOptions? options = null, Func<LlmEndpoint, LlmTimeouts, IChatClient>? chat = null, CancellationToken cancellationToken = default)
    {
        _console.Interactive();
        _console.Profile.Width = 240;
        int code = await App(env, chat: chat).RunAsync(options ?? SidekickOptions.None, cancellationToken);
        Assert.Equal(0, code);
        return _console.Output;
    }

    /// <summary>Ctrl+Q used to quit; now neither ESC nor Ctrl+Q ends the session, only /exit does.</summary>
    [Fact]
    public async Task Interactive_EscapeAndCtrlQ_DoNotExit_QuitDoes()
    {
        NoServerSaved();
        _console.Input.PushKey(Keys.Escape);
        _console.Input.PushKey(Keys.Ctrl(ConsoleKey.Q));
        PushLine("still here");
        PushLine("/exit");
        PushLine("never sent");

        string output = await InteractiveAsync();

        Assert.DoesNotContain("Esc = ", output);   // ESC on the line prints nothing; the hint row names the key
        Assert.Contains("› still here", output);
        Assert.Contains(ChatScreen.NoAssistantError, output);   // no server: the message was still handled
        Assert.DoesNotContain("› never sent", output);
        Assert.DoesNotContain("Ctrl+Q", output);
    }

    [Fact]
    public async Task Interactive_NoInputAvailable_ExitsCleanly()
    {
        NoServerSaved();
        string output = await InteractiveAsync();
        Assert.Contains(LlmSession.NoServerLine, output);
    }

    [Fact]
    public async Task Interactive_SetsTheWindowTitle_ToTheLoadedProfile()
    {
        NoServerSaved();
        PushLine("/exit");
        await InteractiveAsync();
        Assert.Equal(new[] { ChatScreen.WindowTitle(Profiles.DefaultName) }, _titles);
    }

    [Fact]
    public async Task Headless_NeverSetsTheWindowTitle()
    {
        await Headless("");
        Assert.Empty(_titles);
    }

    [Fact]
    public async Task Interactive_TypeEnterReply_ThenQuit()
    {
        InteractiveServerOn1234("llama");
        _chat.EnqueueText("Hi ", "there");
        PushLine("hello");
        PushLine("/exit");

        string output = await InteractiveAsync();

        Assert.Contains("LLM: http://127.0.0.1:1234/v1 model=llama (first listed)", output);
        Assert.Contains("› hello", output);
        Assert.Contains("● Hi there", output);
        Assert.Single(_chat.Requests);
        Assert.Equal(new[] { ChatRole.System, ChatRole.User, ChatRole.Assistant, ChatRole.Tool, ChatRole.Assistant, ChatRole.Tool, ChatRole.Assistant, ChatRole.Tool, ChatRole.User }, _chat.Requests[0].Select(m => m.Role));
        Assert.True(_chat.Disposed);
    }

    /// <summary>
    /// The app keeps the screen's <c>To carry on:</c> lines after the screen is gone (2026-11-30, Item #6), for <c>Program</c> to print last;
    /// the console holds neither, and a headless run leaves them empty.
    /// </summary>
    [Fact]
    public async Task Interactive_KeepsTheScreensExitLines_AndHeadlessLeavesThemEmpty()
    {
        InteractiveServerOn1234("llama");
        _chat.EnqueueText("Hi there");
        PushLine("hello");
        PushLine("/exit");
        _console.Interactive();
        _console.Profile.Width = 240;
        var app = App(null);

        Assert.Equal(0, await app.RunAsync(SidekickOptions.None, CancellationToken.None));

        using var store = new NeonSidekick.Sessions.SessionStore(_settings.ProfileDirectory);
        long id = store.List(1).Single().Id;
        string command = NeonSidekick.Sessions.SessionText.CarryOnCommand(NeonSidekick.Sessions.SessionText.CarryOnExe(null, null), null, id);
        Assert.Equal([NeonSidekick.Sessions.SessionText.CarryOnLabel, command], app.ExitLines);
        Assert.DoesNotContain(NeonSidekick.Sessions.SessionText.CarryOnLabel, _console.Output);

        var headless = App(null, new StringReader("/exit\n"), new StringWriter());
        Assert.Equal(0, await headless.RunAsync(SidekickOptions.None with { Headless = true }, CancellationToken.None));
        Assert.Empty(headless.ExitLines);
    }

    [Fact]
    public async Task Interactive_EscapeMidStream_CommitsThePartial_SaysCancelled_AndTheLoopContinues()
    {
        InteractiveServerOn1234("llama");
        _chat.EnqueueText("par", "tial").EnqueueText("next");
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (i == 1)
            {
                _console.Input.PushKey(Keys.Escape);
                while (!ct.IsCancellationRequested)
                {
                    await Task.Delay(5, CancellationToken.None);
                }
            }
        };
        PushLine("one");
        PushLine("two");
        PushLine("/exit");

        string output = await InteractiveAsync();

        Assert.Contains("● par\n  · " + ChatScreen.CancelledNotice, output);
        Assert.Contains("● next", output);
        Assert.Equal(2, _chat.Requests.Count);
        Assert.Equal(new[] { ChatRole.System, ChatRole.User, ChatRole.Assistant, ChatRole.Tool, ChatRole.Assistant, ChatRole.Tool, ChatRole.Assistant, ChatRole.Tool, ChatRole.User, ChatRole.Assistant, ChatRole.User }, _chat.Requests[1].Select(m => m.Role));
        Assert.Equal("par", _chat.Requests[1][9].Text);   // after the opener, the three opening pairs and the first message
    }

    /// <summary>The app token (Ctrl+C in Program.cs) mid-stream: the partial reply is committed and the session leaves.</summary>
    [Fact]
    public async Task Interactive_AppTokenMidStream_Exits()
    {
        InteractiveServerOn1234("llama");
        using var shutdown = new CancellationTokenSource();
        _chat.EnqueueText("par", "tial");
        _chat.BeforeUpdate = async (i, ct) =>
        {
            if (i == 1)
            {
                shutdown.Cancel();
                while (!ct.IsCancellationRequested)
                {
                    await Task.Delay(5, CancellationToken.None);
                }
            }
        };
        PushLine("one");
        PushLine("never sent");

        string output = await InteractiveAsync(cancellationToken: shutdown.Token);

        Assert.Contains(ChatScreen.CancelledNotice, output);
        Assert.Single(_chat.Requests);
        Assert.DoesNotContain("› never sent", output);
    }

    [Fact]
    public async Task Interactive_Clear_ForgetsTheConversation()
    {
        InteractiveServerOn1234("llama");
        _chat.EnqueueText("one").EnqueueText("two");
        PushLine("a");
        PushLine("/clear");
        PushLine("b");
        PushLine("/exit");

        string output = await InteractiveAsync();

        Assert.Equal(2, _chat.Requests.Count);
        Assert.Equal(new[] { ChatRole.System, ChatRole.User, ChatRole.Assistant, ChatRole.Tool, ChatRole.Assistant, ChatRole.Tool, ChatRole.Assistant, ChatRole.Tool, ChatRole.User }, _chat.Requests[1].Select(m => m.Role));

        // The banner again (start, then /clear); the wipe is the feedback, no notice. The settings
        // name no URL, so the discovered endpoint's LLM: line follows the banner both times.
        Assert.Equal(2, output.Split("N E O N   S I D E K I C K").Length - 1);
        Assert.Equal(2, output.Split("LLM: ").Length - 1);
        Assert.DoesNotContain("(conversation cleared)", output);
        Assert.True(output.LastIndexOf("N E O N   S I D E K I C K", StringComparison.Ordinal) < output.LastIndexOf("› b", StringComparison.Ordinal));
    }

    /// <summary>
    /// The interactive screen starts on a wiped terminal (the erase sequence precedes the banner);
    /// the diagnostic modes do not, because their output is captured. <c>TestConsole</c> appends
    /// the sequence to its output rather than truncating it, which is what makes this observable.
    /// </summary>
    [Fact]
    public async Task Interactive_StartsOnAClearedScreen_SmokeDoesNot()
    {
        NoServerSaved();
        PushLine("/exit");
        string output = await InteractiveAsync();
        int erase = output.IndexOf(EraseDisplay, StringComparison.Ordinal);
        Assert.True(erase >= 0, "no erase sequence in the interactive output");
        Assert.True(erase < output.IndexOf("N E O N   S I D E K I C K", StringComparison.Ordinal));

        using var smokeConsole = new TestConsole();
        var app = new SidekickApp(smokeConsole, _settings, EnvironmentOverrides.Empty, smokeChecks: () => new[] { new SmokeCheck("a", true, "ok") });
        Assert.Equal(0, await app.RunAsync(SidekickOptions.None with { Smoke = true }, CancellationToken.None));
        Assert.DoesNotContain(EraseDisplay, smokeConsole.Output);
        Assert.Contains("N E O N   S I D E K I C K", smokeConsole.Output);
    }

    /// <summary>ANSI "erase in display", the head of what <c>IAnsiConsole.Clear</c> writes.</summary>
    private const string EraseDisplay = "[2J";

    [Fact]
    public async Task Interactive_ThePersonaRead_IsNotEchoedToStdout_AndTheEchoIsRestored()
    {
        // The turn reads persona.md and PersonaFile logs an Info line for it; before the fix (when
        // the old status rows read it too) the line went to stdout above the banner.
        Directory.CreateDirectory(NeonSidekick.Settings.Profiles.ConfigsDirectory(_settings.ProfileDirectory));
        File.WriteAllText(Path.Combine(_settings.ProfileDirectory, PersonaFile.FileName), "You are Rex, a gruff pirate.");
        InteractiveServerOn1234("llama");
        _chat.EnqueueText("Arr.");
        bool echoBefore = DiagnosticLog.EchoToConsole;
        var echoAtPersonaLoad = new List<bool>();
        Action<DiagnosticEvent> record = evt =>
        {
            if (evt.Category == PersonaFile.Category && evt.Message.StartsWith("Persona loaded", StringComparison.Ordinal))
            {
                echoAtPersonaLoad.Add(DiagnosticLog.EchoToConsole);
            }
        };
        DiagnosticLog.Emitted += record;
        try
        {
            PushLine("hello");
            PushLine("/exit");
            string output = await InteractiveAsync();

            Assert.Contains("● Arr.", output);                        // the turn ran
            Assert.NotEmpty(echoAtPersonaLoad);                       // and read the file
            Assert.All(echoAtPersonaLoad, echo => Assert.False(echo)); // and nothing echoed to stdout
            Assert.Equal(echoBefore, DiagnosticLog.EchoToConsole);
        }
        finally
        {
            DiagnosticLog.Emitted -= record;
        }
    }

    [Fact]
    public async Task Interactive_HelpAndUnknownAndLaterCommands()
    {
        InteractiveServerOn1234("llama");
        PushLine("/help");
        PushLine("/bogus now");
        PushLine("/stt");
        PushLine("/stt wake");
        PushLine("/exit");

        string output = await InteractiveAsync();

        Assert.Contains("  · Commands:", output);
        Assert.True(_settings.Current.SttWake);   // /stt wake toggled the saved switch; voice was on, so it re-probed
        Assert.Equal(2, output.Split("STT: model ggml-base.en.bin missing").Length - 1);
        Assert.Contains("/settings", output);
        Assert.Contains("  ✗ " + ChatScreen.UnknownCommandError("/bogus"), output);
        Assert.Contains("STT: model ggml-base.en.bin missing", output);   // /stt toggled the switch on; the stub refuses the download
        Assert.True(_settings.Current.SttInput);
        Assert.DoesNotContain("TTS: ", output);   // speech output is off by default, so nothing to say
        Assert.Empty(_chat.Requests);
    }

    [Fact]
    public async Task Interactive_SpeechOn_NoServer_PrintsTheWarning()
    {
        InteractiveServerOn1234("llama");
        _settings.Update(d => { d.TtsOutput = true; d.TtsSource = "http"; d.TtsHttpUrl = "http://localhost:8880/v1"; });
        PushLine("/exit");

        string output = await InteractiveAsync();

        Assert.Contains("  ! " + SpeechSession.NoServerLine("http://localhost:8880/v1", "No connection could be made because the target machine actively refused it"), output);
    }

    [Fact]
    public async Task Interactive_SpeechOverHttp_WithNoUrl_SaysSo_AndBuildsNoClient()
    {
        // The URL is empty by default since 2026-10-05: no "no server at  (…)", and no client made for nothing.
        InteractiveServerOn1234("llama");
        _settings.Update(d => { d.TtsOutput = true; d.TtsSource = "http"; });
        PushLine("/exit");
        _console.Interactive();
        _console.Profile.Width = 240;
        int made = 0;

        int code = await App(synth: _ =>
        {
            made++;
            return new FakeSynthesizer();
        }).RunAsync(SidekickOptions.None, CancellationToken.None);

        Assert.Equal(0, code);
        Assert.Contains("  ! " + SpeechSession.NoUrlLine, _console.Output);
        Assert.Equal(0, made);
    }

    [Fact]
    public async Task Interactive_SpeechServerFound_ProbesOnce_AndPrintsNothingUnderThePanel()
    {
        InteractiveServerOn1234("llama");
        _settings.Update(d => { d.TtsOutput = true; d.TtsSource = "http"; d.TtsHttpUrl = "http://localhost:8880/v1"; });
        PushLine("/exit");
        _console.Interactive();
        _console.Profile.Width = 240;
        var synth = new FakeSynthesizer();

        int code = await App(synth: _ => synth).RunAsync(SidekickOptions.None, CancellationToken.None);

        Assert.Equal(0, code);
        Assert.Equal(1, synth.ListCalls);
        Assert.DoesNotContain("TTS: ", _console.Output);   // a successful probe prints nothing; /tts names the server and the voice
    }

    /// <summary>A fresh install: speech output is off by default, so nothing is probed and no TTS line is printed.</summary>
    [Fact]
    public async Task Interactive_FreshInstall_SpeechIsOff_AndNeverProbes()
    {
        InteractiveServerOn1234("llama");
        PushLine("/exit");
        _console.Interactive();
        _console.Profile.Width = 240;
        var synth = new FakeSynthesizer();

        int code = await App(synth: _ => synth).RunAsync(SidekickOptions.None, CancellationToken.None);

        Assert.Equal(0, code);
        Assert.False(_settings.Current.TtsOutput);
        Assert.DoesNotContain("TTS: ", _console.Output);
        Assert.Equal(0, synth.ListCalls);
    }

    [Fact]
    public async Task Headless_NeverConstructsSpeech()
    {
        ServerOn1234("llama");
        _chat.EnqueueText("pong");
        var stdout = new StringWriter();
        var app = App(
            stdin: new StringReader("ping\n"),
            stdout: stdout,
            playback: _ => throw new InvalidOperationException("no audio in headless"),
            synth: _ => throw new InvalidOperationException("no speech in headless"),
            capture: _ => throw new InvalidOperationException("no microphone in headless"),
            recognizer: _ => throw new InvalidOperationException("no whisper in headless"),
            microphones: () => throw new InvalidOperationException("no device probe in headless"),
            wake: (_, _) => throw new InvalidOperationException("no wake word in headless"));

        int code = await app.RunAsync(SidekickOptions.None with { Headless = true }, CancellationToken.None);

        Assert.Equal(0, code);
        Assert.Contains("pong", stdout.ToString());
        Assert.DoesNotContain("TTS", stdout.ToString());
        Assert.DoesNotContain("Voice", stdout.ToString());
    }

    [Fact]
    public async Task Interactive_NoServer_SaysSo_AndAnswersWithAnError()
    {
        NoServerSaved();
        PushLine("hi");
        PushLine("/exit");

        string output = await InteractiveAsync();

        Assert.Contains("✗ " + LlmSession.NoServerLine, output);   // no indent asserted: spinner residue precedes it
        Assert.DoesNotContain("🖥️ Set the URL", output);   // one line, no hint under it (2026-09-30)
        Assert.Contains("  ✗ " + ChatScreen.NoAssistantError, output);
        Assert.Empty(_chat.Requests);
    }

    [Fact]
    public async Task Interactive_WarningDuringTheReply_LandsAfterTheTokenNotInsideIt()
    {
        InteractiveServerOn1234("llama");
        string category = "Cat" + Guid.NewGuid().ToString("N")[..6];
        _chat.EnqueueText("par", "tial");
        _chat.BeforeUpdate = (i, _) =>
        {
            if (i == 1)
            {
                DiagnosticLog.Warn(category, "careful");
            }

            return Task.CompletedTask;
        };
        PushLine("one");
        PushLine("/exit");

        string output = await InteractiveAsync();

        Assert.Contains("● partial", output);
        Assert.Contains($"  [{category}] careful", output);
        Assert.True(output.IndexOf("● partial", StringComparison.Ordinal) < output.IndexOf($"[{category}]", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Interactive_ServerErrorMidStream_IsAnErrorLine_AndTheLoopSurvives()
    {
        InteractiveServerOn1234("llama");
        _chat.EnqueueText("par", "tial").EnqueueText("fine");
        _chat.ThrowAt = 1;
        PushLine("one");
        PushLine("two");
        PushLine("/exit");

        string output = await InteractiveAsync();

        Assert.Contains("  ✗ Model error: HttpRequestException: scripted failure", output);
        Assert.Contains("● fine", output);
        Assert.Equal(2, _chat.Requests.Count);
    }

    [Fact]
    public async Task Interactive_TypeAheadDuringAReply_BecomesTheNextMessage()
    {
        InteractiveServerOn1234("llama");
        _chat.EnqueueText("first reply").EnqueueText("second reply");
        _chat.BeforeUpdate = async (i, _) =>
        {
            if (i == 0)
            {
                PushLine(_chat.Requests.Count == 1 ? "typed early" : "/exit");
                await Task.Delay(40, CancellationToken.None);   // let the watcher buffer it
            }
        };
        PushLine("first");

        string output = await InteractiveAsync();

        Assert.Equal(2, _chat.Requests.Count);
        Assert.Equal("typed early", _chat.Requests[1][^1].Text);
        Assert.Contains("› typed early", output);
        Assert.Contains("● second reply", output);
    }

    [Fact]
    public async Task Interactive_ModelPick_SavesAndReconnectsWithTheNewModel()
    {
        InteractiveServerOn1234("alpha", "beta");
        var endpoints = new List<LlmEndpoint>();
        var clients = new List<FakeChatClient>();
        Func<LlmEndpoint, LlmTimeouts, IChatClient> factory = (e, _) =>
        {
            endpoints.Add(e);
            var c = new FakeChatClient().EnqueueText("ok");
            clients.Add(c);
            return c;
        };
        PushLine("hello");
        PushLine("/model");
        _console.Input.PushKey(Keys.Down);
        _console.Input.PushKey(Keys.Enter);
        PushLine("again");
        PushLine("/exit");

        string output = await InteractiveAsync(chat: factory);

        Assert.Equal(new[] { "alpha", "beta" }, endpoints.Select(e => e.ModelId));
        Assert.Equal("beta", _settings.Current.LlmModel);
        Assert.True(clients[0].Disposed);
        Assert.Contains("model=beta (configured)", output);
        // The conversation survived the reconnect: the second client saw the first exchange.
        Assert.Equal(new[] { ChatRole.System, ChatRole.User, ChatRole.Assistant, ChatRole.Tool, ChatRole.Assistant, ChatRole.Tool, ChatRole.Assistant, ChatRole.Tool, ChatRole.User, ChatRole.Assistant, ChatRole.User }, clients[1].Requests[0].Select(m => m.Role));
    }

    [Fact]
    public async Task Interactive_ReasoningPick_SavesAndReconnectsQuietly_WithTheNewEffort()
    {
        ServerOn1234("alpha");
        // Configured, so the panel names the endpoint and a quiet reconnect has nothing to add.
        _settings.Update(d => { d.LlmUrl = "http://127.0.0.1:1234"; d.LlmModel = "alpha"; });
        var clients = new List<FakeChatClient>();
        Func<LlmEndpoint, LlmTimeouts, IChatClient> factory = (_, _) =>
        {
            var c = new FakeChatClient().EnqueueText("ok");
            clients.Add(c);
            return c;
        };
        PushLine("hello");
        PushLine("/reasoning");
        _console.Input.PushKey(Keys.Down);   // none (the default, where the cursor opens) -> low
        _console.Input.PushKey(Keys.Enter);
        PushLine("again");
        PushLine("/reasoning xhigh");
        PushLine("/reasoning lots");
        PushLine("/exit");

        string output = await InteractiveAsync(chat: factory);

        Assert.Equal("xhigh", _settings.Current.LlmReasoning);
        Assert.Equal(3, clients.Count);   // the pick and the direct form each reconnected; the bad word did not
        Assert.True(clients[0].Disposed);
        Assert.Contains(SettingsMenu.ReasoningTitle, output);
        Assert.Contains("· 🖥️ Reasoning: low", output);
        Assert.Contains("· 🖥️ Reasoning: xhigh", output);
        Assert.Contains("✗ " + SettingsMenu.ReasoningLevelError, output);
        Assert.DoesNotContain("LLM: ", output);   // the reconnects are quiet and the panel names the endpoint: the notice is the feedback

        // The first client asked for the default; the one built after the pick carries the new effort.
        Assert.Equal(ReasoningEffort.None, clients[0].Options[0]!.Reasoning!.Effort);
        Assert.Equal(ReasoningEffort.Low, clients[1].Options[0]!.Reasoning!.Effort);
        // The conversation survived the reconnect: the second client saw the first exchange.
        Assert.Equal(new[] { ChatRole.System, ChatRole.User, ChatRole.Assistant, ChatRole.Tool, ChatRole.Assistant, ChatRole.Tool, ChatRole.Assistant, ChatRole.Tool, ChatRole.User, ChatRole.Assistant, ChatRole.User }, clients[1].Requests[0].Select(m => m.Role));
    }

    [Fact]
    public async Task Interactive_ServerPick_ThenModel_ThenReasoning_ReconnectsOnce_AndKeepsTheConversation()
    {
        ServerOn1234("alpha");
        _http.Map("http://127.0.0.1:11434/v1/models", HttpStatusCode.OK, StubHttpMessageHandler.ModelsJson("phi", "gemma"));
        _settings.Update(d => d.LlmServers = LocalServers.At(1234, 11434));   // the two the local scan found until 2026-12-11
        var endpoints = new List<LlmEndpoint>();
        var clients = new List<FakeChatClient>();
        Func<LlmEndpoint, LlmTimeouts, IChatClient> factory = (e, _) =>
        {
            endpoints.Add(e);
            var c = new FakeChatClient().EnqueueText("ok");
            clients.Add(c);
            return c;
        };
        _console.Input.PushKey(Keys.Escape);    // startup: two servers answered; Esc = the first server found (the first listed until 2026-12-06), unsaved
        PushLine("hello");
        PushLine("/server");
        _console.Input.PushKey(Keys.Down);      // Ollama
        _console.Input.PushKey(Keys.Enter);
        _console.Input.PushKey(Keys.Up);        // gemma: A to Z above phi, the server's first, where the cursor opens (2026-10-03)
        _console.Input.PushKey(Keys.Enter);
        _console.Input.PushKey(Keys.Down);      // the reasoning menu follows (2026-09-21): none -> low
        _console.Input.PushKey(Keys.Enter);
        PushLine("again");
        PushLine("/exit");

        string output = await InteractiveAsync(chat: factory);

        Assert.Contains(SettingsMenu.StartupServerTitle, output);
        Assert.Contains(SettingsMenu.ReasoningTitle, output);
        Assert.Contains("LLM: http://127.0.0.1:1234/v1 model=alpha (probed http://127.0.0.1:1234/v1)", output);
        Assert.Contains("LLM: http://127.0.0.1:11434/v1 model=gemma (configured)", output);
        Assert.Equal(2, clients.Count);                                                     // one reconnect carried the model and the effort
        Assert.Equal(new[] { "alpha", "gemma" }, endpoints.Select(e => e.ModelId));
        Assert.Equal("http://127.0.0.1:11434/v1", _settings.Current.LlmUrl);
        Assert.Equal("gemma", _settings.Current.LlmModel);
        Assert.Equal("low", _settings.Current.LlmReasoning);
        Assert.Equal(ReasoningEffort.None, clients[0].Options[0]!.Reasoning!.Effort);
        Assert.Equal(ReasoningEffort.Low, clients[1].Options[0]!.Reasoning!.Effort);
        Assert.True(clients[0].Disposed);
        // The conversation survived the switch: the second client saw the first exchange.
        Assert.Equal(new[] { ChatRole.System, ChatRole.User, ChatRole.Assistant, ChatRole.Tool, ChatRole.Assistant, ChatRole.Tool, ChatRole.Assistant, ChatRole.Tool, ChatRole.User, ChatRole.Assistant, ChatRole.User }, clients[1].Requests[0].Select(m => m.Role));
    }

    [Fact]
    public async Task Interactive_UrlFlag_BeatsTheVariable()
    {
        ServerOn1234("llama");
        var env = new EnvironmentOverrides(n => n == EnvironmentOverrides.LlmUrlVariable ? "http://127.0.0.1:9" : null);
        PushLine("/exit");

        string output = await InteractiveAsync(env, SidekickOptions.None with { Url = "http://127.0.0.1:1234" });

        Assert.Contains("LLM: http://127.0.0.1:1234/v1 model=llama (first listed)", output);
    }

    [Fact]
    public async Task Interactive_CancelledToken_ExitsZero_InBothModes()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Equal(0, await App().RunAsync(SidekickOptions.None with { Headless = true }, cts.Token));
        _console.Interactive();
        Assert.Equal(0, await App().RunAsync(SidekickOptions.None, cts.Token));
    }

    [Fact]
    public void OverriddenBy_NamesTheWhisperVariable()
    {
        var env = new EnvironmentOverrides(n => n == EnvironmentOverrides.WhisperModelVariable ? "ggml-tiny.en.bin" : null);
        Assert.Equal(EnvironmentOverrides.WhisperModelVariable, App(env).OverriddenBy(SettingsField.SttWhisperModel));
        Assert.Null(App().OverriddenBy(SettingsField.SttWhisperModel));
    }

    [Fact]
    public void OverriddenBy_NamesTheTtsVariables_TheMixIncluded()
    {
        var values = new Dictionary<string, string>
        {
            [EnvironmentOverrides.TtsVoice2Variable] = "af_sky",
            [EnvironmentOverrides.TtsMixVariable] = "100",
            [EnvironmentOverrides.InterruptEchoVariable] = "80",
            [EnvironmentOverrides.InterruptConfirmVariable] = "600",
        };
        var env = new EnvironmentOverrides(n => values.GetValueOrDefault(n));
        var app = App(env);

        Assert.Equal(EnvironmentOverrides.InterruptEchoVariable, app.OverriddenBy(SettingsField.SttInterruptEchoGuard));
        Assert.Equal(EnvironmentOverrides.InterruptConfirmVariable, app.OverriddenBy(SettingsField.SttInterruptConfirmMs));
        Assert.Equal(EnvironmentOverrides.TtsVoice2Variable, app.OverriddenBy(SettingsField.TtsVoice2));
        Assert.Equal(EnvironmentOverrides.TtsMixVariable, app.OverriddenBy(SettingsField.TtsVoiceMix));
        Assert.Null(App().OverriddenBy(SettingsField.TtsVoice2));
        Assert.Null(App().OverriddenBy(SettingsField.TtsVoiceMix));
        Assert.Null(App().OverriddenBy(SettingsField.SttInterruptEchoGuard));
        Assert.Null(App().OverriddenBy(SettingsField.SttInterruptConfirmMs));

        // A mix of 100 sends the primary alone.
        var effective = app.EffectiveSettings;
        Assert.Equal("af_heart", VoiceMix.Spec(effective.TtsVoice, effective.TtsVoice2, effective.TtsVoiceMix));
    }

    [Fact]
    public void VersionLine_NamesTheAppAndAThreePartVersion()
    {
        Assert.StartsWith(SidekickApp.Name + " ", SidekickApp.VersionLine);
        Assert.Equal(3, SidekickApp.Version.Split('.').Length);
    }

    [Fact]
    public void RenderBanner_IsTitleAndOneRule_NoStatusRows()
    {
        App().RenderBanner();

        string[] lines = _console.Output.Split('\n');
        int title = Array.FindIndex(lines, l => l.Contains("N E O N   S I D E K I C K", StringComparison.Ordinal));
        int[] rules = lines.Select((l, i) => (l, i)).Where(t => t.l.StartsWith("──", StringComparison.Ordinal)).Select(t => t.i).ToArray();
        Assert.Equal(new[] { title + 1 }, rules);                             // the one rule, right under the title; no closing rule
        Assert.All(lines[(title + 2)..], l => Assert.True(string.IsNullOrWhiteSpace(l)));   // nothing under it
        Assert.DoesNotContain("(probe localhost)", _console.Output);          // no status rows since 2026-09-14
        Assert.DoesNotContain("(first listed)", _console.Output);
        Assert.DoesNotContain("╭", _console.Output);                          // no panel border
        Assert.DoesNotContain("status", _console.Output);                     // no panel header
    }

    // ── The working directory on the title line (2026-09-18) ────────────────

    /// <summary>The last banner's title line (the test console keeps every draw).</summary>
    private string TitleLine() => _console.Output.Split('\n').Last(l => l.Contains("N E O N   S I D E K I C K", StringComparison.Ordinal));

    [WindowsFact]
    public void RenderBanner_ShowsTheWorkingDirectoryAtTheRightEdge_WithTheSwitchOn()
    {
        // The switch is off out of the box since 2026-09-21 (the toolbar carries the path); on, the banner's title line ends with it.
        _settings.Update(d => d.ShowWorkingDirectory = true);
        App().RenderBanner();

        string title = TitleLine();
        string expected = WorkingDirectory.Resolve("", _settings.ProfileDirectory);
        Assert.StartsWith("  N E O N   S I D E K I C K  v" + SidekickApp.Version + "  ", title);   // the version still shares the line, then the gap
        Assert.EndsWith(SidekickApp.BannerPath(expected, 100 - TextCells.Width("  N E O N   S I D E K I C K  v" + SidekickApp.Version) - SidekickApp.BannerPathGap), title);
        Assert.EndsWith(@"\profiles\neon\files", title);   // the resolved path's tail (the fixture's temp home is long: the head may be cut)
        Assert.Equal(100, TextCells.Width(title));            // flush with the right edge
    }

    /// <summary>The Unix twin of <see cref="RenderBanner_ShowsTheWorkingDirectoryAtTheRightEdge_WithTheSwitchOn"/> (2026-10-06, the macOS build): its paths with <c>/</c>.</summary>
    [UnixFact]
    public void RenderBanner_ShowsTheWorkingDirectoryAtTheRightEdge_WithTheSwitchOn_Unix()
    {
        // The switch is off out of the box since 2026-09-21 (the toolbar carries the path); on, the banner's title line ends with it.
        _settings.Update(d => d.ShowWorkingDirectory = true);
        App().RenderBanner();

        string title = TitleLine();
        string expected = WorkingDirectory.Resolve("", _settings.ProfileDirectory);
        Assert.StartsWith("  N E O N   S I D E K I C K  v" + SidekickApp.Version + "  ", title);   // the version still shares the line, then the gap
        Assert.EndsWith(SidekickApp.BannerPath(expected, 100 - TextCells.Width("  N E O N   S I D E K I C K  v" + SidekickApp.Version) - SidekickApp.BannerPathGap), title);
        Assert.EndsWith(@"/profiles/neon/files", title);   // the resolved path's tail (the fixture's temp home is long: the head may be cut)
        Assert.Equal(100, TextCells.Width(title));            // flush with the right edge
    }

    [WindowsFact]
    public async Task RenderBanner_ShowsTheConfiguredDirectory_AndTheCwdFlagOverIt()
    {
        string configured = Path.Combine(_dir, "elsewhere");
        _settings.Update(d => { d.WorkingDirectory = configured; d.ShowWorkingDirectory = true; });
        App().RenderBanner();
        Assert.EndsWith(@"\elsewhere", TitleLine());

        // The flag is read at RunAsync: the smoke mode draws the same banner first.
        await App(smoke: () => []).RunAsync(SidekickOptions.None with { Smoke = true, WorkingDirectory = Path.Combine(_dir, "flagged") }, CancellationToken.None);
        Assert.EndsWith(@"\flagged", TitleLine());
    }

    /// <summary>The Unix twin of <see cref="RenderBanner_ShowsTheConfiguredDirectory_AndTheCwdFlagOverIt"/> (2026-10-06, the macOS build): its paths with <c>/</c>.</summary>
    [UnixFact]
    public async Task RenderBanner_ShowsTheConfiguredDirectory_AndTheCwdFlagOverIt_Unix()
    {
        string configured = Path.Combine(_dir, "elsewhere");
        _settings.Update(d => { d.WorkingDirectory = configured; d.ShowWorkingDirectory = true; });
        App().RenderBanner();
        Assert.EndsWith(@"/elsewhere", TitleLine());

        // The flag is read at RunAsync: the smoke mode draws the same banner first.
        await App(smoke: () => []).RunAsync(SidekickOptions.None with { Smoke = true, WorkingDirectory = Path.Combine(_dir, "flagged") }, CancellationToken.None);
        Assert.EndsWith(@"/flagged", TitleLine());
    }

    [Fact]
    public void RenderBanner_ShowWorkingDirectoryOff_IsTheTitleAndTheVersionAlone_ByDefault()
    {
        // Off out of the box since 2026-09-21 (the user's call): the fixture's default is the case.
        Assert.False(_settings.Current.ShowWorkingDirectory);
        App().RenderBanner();

        string title = TitleLine();
        Assert.Equal("  N E O N   S I D E K I C K  v" + SidekickApp.Version, title.TrimEnd());
        Assert.DoesNotContain(@"\files", title);
    }

    [Fact]
    public void RenderScreen_DrawsTheBanner_ByDefault()
    {
        // Show header (2026-10-01, the user's ask) is on out of the box: the wipe, then the banner.
        Assert.True(_settings.Current.ShowHeader);
        App().RenderScreen();

        Assert.Contains("N E O N   S I D E K I C K", _console.Output);
    }

    [Fact]
    public void RenderScreen_ShowHeaderOff_IsTheWipeAlone()
    {
        // Off, every wipe the chat screen makes (startup, /clear, /splash, /theme, a profile switch) draws no banner.
        _settings.Update(d => d.ShowHeader = false);
        App().RenderScreen();

        Assert.DoesNotContain("N E O N   S I D E K I C K", _console.Output);
        Assert.DoesNotContain(SidekickApp.Version, _console.Output);
    }

    [Fact]
    public void BannerTitleMarkup_PinsTheLayout()
    {
        string left = "  N E O N   S I D E K I C K  v1.2.3";   // 35 cells

        // No path: today's line, nothing appended.
        Assert.Equal(Theme.GradientMarkup("  N E O N   S I D E K I C K") + Theme.DimMarkup("  v1.2.3"), SidekickApp.BannerTitleMarkup("1.2.3", null, 80));
        Assert.Equal(SidekickApp.BannerTitleMarkup("1.2.3", null, 80), SidekickApp.BannerTitleMarkup("1.2.3", "  ", 80));

        // A path that fits: blanks up to the right edge, the path dim; the whole line exactly the width.
        string markup = SidekickApp.BannerTitleMarkup("1.2.3", @"D:\Repo\NeonSidekick", 80);
        string plain = Markup.Remove(markup);
        Assert.Equal(80, TextCells.Width(plain));
        Assert.StartsWith(left + "  ", plain);
        Assert.EndsWith(@"D:\Repo\NeonSidekick", plain);
        Assert.EndsWith(Theme.DimMarkup(@"D:\Repo\NeonSidekick"), markup);

        // A long path is cut from the front with the gap kept; a bracket in the path is escaped, not markup.
        string cut = Markup.Remove(SidekickApp.BannerTitleMarkup("1.2.3", @"D:\Some\Very\Long\Folder\Tree\That\Never\Ends\NeonSidekick", 80));
        Assert.Equal(80, TextCells.Width(cut));
        Assert.StartsWith(left + "  …", cut);
        Assert.EndsWith(@"\NeonSidekick", cut);
        Assert.EndsWith("[x]", Markup.Remove(SidekickApp.BannerTitleMarkup("1.2.3", @"D:\a\[x]", 80)));

        // Under BannerPathMinCells of room the path is left off: the title and the version alone again.
        Assert.Equal(SidekickApp.BannerTitleMarkup("1.2.3", null, 44), SidekickApp.BannerTitleMarkup("1.2.3", @"D:\Repo", 35 + SidekickApp.BannerPathGap + SidekickApp.BannerPathMinCells - 1));
        Assert.EndsWith("  …ick\\src", Markup.Remove(SidekickApp.BannerTitleMarkup("1.2.3", @"D:\Repo\NeonSidekick\src", 35 + SidekickApp.BannerPathGap + SidekickApp.BannerPathMinCells)));   // exactly the minimum room
    }

    /// <summary>
    /// The title line for any width (2026-10-29, the banner laid out again on a resize): <see cref="SidekickApp.BannerTitleMarkup"/>'s
    /// line at each width, and the theme it was taken under kept — a theme picked since does not change a banner already drawn.
    /// </summary>
    [Fact]
    public void BannerTitleAt_IsTheLineAtEachWidth_InTheThemeItWasTakenUnder()
    {
        using var theme = new ThemeScope();
        var title = SidekickApp.BannerTitleAt("1.2.3", @"D:\Repo\NeonSidekick");
        string at80 = SidekickApp.BannerTitleMarkup("1.2.3", @"D:\Repo\NeonSidekick", 80);
        Assert.Equal(at80, title(80));
        Assert.Equal(SidekickApp.BannerTitleMarkup("1.2.3", @"D:\Repo\NeonSidekick", 50), title(50));

        Theme.Use(ShippedThemes.Cyberpunk);
        Assert.NotEqual(at80, SidekickApp.BannerTitleMarkup("1.2.3", @"D:\Repo\NeonSidekick", 80));   // the theme changes a new line…
        Assert.Equal(at80, title(80));                                                                // …not one already taken
    }

    [Theory]
    [InlineData(null, 40, "")]
    [InlineData("", 40, "")]
    [InlineData(@"D:\Repo", 7, "")]                       // under the minimum room
    [InlineData(@"D:\Repo", 8, "D:\\Repo")]
    [InlineData(@"D:\Repo\NeonSidekick", 40, "D:\\Repo\\NeonSidekick")]
    [InlineData(@"D:\Repo\NeonSidekick", 10, "…nSidekick")]
    public void BannerPath_IsPinned(string? path, int room, string expected) => Assert.Equal(expected, SidekickApp.BannerPath(path, room));

    [Fact]
    public async Task Interactive_CwdFlag_OverridesTheSetting()
    {
        InteractiveServerOn1234("llama");
        _settings.Update(d => d.WorkingDirectory = @"D:\saved");
        string launch = Path.Combine(_dir, "launch");
        PushLine("/cwd");
        PushLine("/exit");

        string output = await InteractiveAsync(options: SidekickOptions.None with { WorkingDirectory = launch });

        Assert.Contains(launch, output);   // the /cwd notice
        Assert.Contains(SidekickOptions.CwdFlag, output);   // the /cwd notice's tag
        Assert.Contains(ChatScreen.CwdNotice(launch, false, SidekickOptions.CwdFlag), output);
        Assert.Equal(@"D:\saved", _settings.Current.WorkingDirectory);
    }

    [Fact]
    public void OverriddenBy_NamesTheCwdFlag()
    {
        var app = App();
        Assert.Null(app.OverriddenBy(SettingsField.WorkingDirectory));
        Assert.Equal(Path.Combine(_settings.ProfileDirectory, WorkingDirectory.DefaultFolderName), app.BuildWorkingDirectory().Root);
    }

    [Fact]
    public async Task Headless_OffersTheFileTools_AndAModelWriteLandsInTheProfilesFolder()
    {
        ServerOn1234("llama");
        _chat.Enqueue(FakeChatClient.Call("c1", WriteFileTool.ToolName, new Dictionary<string, object?> { ["path"] = "note.txt", ["content"] = "hi" }));
        _chat.EnqueueText("Done.");

        string output = await Headless("write hi to note.txt\n");

        Assert.Contains("[tool] write_file -> wrote note.txt (2 bytes, 1 line, 1 word)", output);
        Assert.Equal("hi", File.ReadAllText(Path.Combine(_settings.ProfileDirectory, WorkingDirectory.DefaultFolderName, "note.txt")));
    }
    [Fact]
    public void StartupLogLine_IsPinned()
    {
        var facts = new AboutFacts("0.2.0", ".NET 10.0.0", true, "x64", "Microsoft Windows 10.0.26200", null, @"C:\h\.neonsidekick", @"C:\h\.neonsidekick\profiles\default", @"C:\h\.neonsidekick\models");
        Assert.Equal(@"NeonSidekick 0.2.0 (native, .NET 10.0.0, x64, Microsoft Windows 10.0.26200), mode interactive, flags --cwd D:\x, home C:\h\.neonsidekick, profile default, console 240×60",
            SidekickApp.StartupLogLine(facts, SidekickOptions.Parse(["--cwd", @"D:\x"]), "default", 240, 60));
        Assert.Equal(@"NeonSidekick 0.2.0 (JIT, .NET 10.0.0, x64, Microsoft Windows 10.0.26200), mode headless, no flags, home C:\h\.neonsidekick, profile work, console 80×25",
            SidekickApp.StartupLogLine(facts with { NativeAot = false }, SidekickOptions.Parse(["--headless"]), "work", 80, 25));
        Assert.Equal(@"NeonSidekick 0.2.0 (native, .NET 10.0.0, x64, Microsoft Windows 10.0.26200), mode interactive, no flags, home C:\h\.neonsidekick, profile neon, console 240×60, 412 ms after the process started",
            SidekickApp.StartupLogLine(facts, SidekickOptions.Parse([]), "neon", 240, 60, TimeSpan.FromMilliseconds(412.7)));   // 2026-12-02
        Assert.Equal("Startup", SidekickApp.StartupCategory);
        Assert.Equal("Overrides in force: NEONSIDEKICK_TTS_SPEED=1.3", SidekickApp.EnvironmentLogLine("NEONSIDEKICK_TTS_SPEED=1.3"));
        Assert.Equal("Headless exit: end of input", SidekickApp.HeadlessExitLogLine(ChatScreen.ExitByEndOfInput));
    }

    [Fact]
    public async Task Headless_LogsTheStartup_TheTurn_AndTheExit()
    {
        ServerOn1234("llama");
        _chat.EnqueueText("Arr.");
        var lines = new List<NeonSidekick.Diagnostics.DiagnosticEvent>();
        Action<NeonSidekick.Diagnostics.DiagnosticEvent> capture = e => { if (e.Category is SidekickApp.StartupCategory or Assistant.TurnCategory or ChatScreen.AppCategory) lines.Add(e); };
        NeonSidekick.Diagnostics.DiagnosticLog.Emitted += capture;
        try
        {
            await Headless("hello\n");
        }
        finally
        {
            NeonSidekick.Diagnostics.DiagnosticLog.Emitted -= capture;
        }

        var startup = Assert.Single(lines, e => e.Category == SidekickApp.StartupCategory);
        Assert.Equal(NeonSidekick.Diagnostics.DiagnosticLevel.Info, startup.Level);
        Assert.StartsWith("NeonSidekick " + SidekickApp.Version + " (", startup.Message, StringComparison.Ordinal);
        Assert.Contains(", mode headless, ", startup.Message, StringComparison.Ordinal);
        Assert.Contains(lines, e => e.Message.StartsWith("Turn 1 started: \"hello\"", StringComparison.Ordinal));
        Assert.Contains(lines, e => e.Message.StartsWith("Turn 1 ended after", StringComparison.Ordinal) && e.Message.EndsWith(Assistant.TurnCompleted, StringComparison.Ordinal));
        // The session's disconnect (the LlmSession's own App line) follows the exit line on dispose.
        Assert.Contains(lines, e => e.Category == ChatScreen.AppCategory && e.Level == NeonSidekick.Diagnostics.DiagnosticLevel.Info && e.Message == SidekickApp.HeadlessExitLogLine(ChatScreen.ExitByEndOfInput));
    }
}

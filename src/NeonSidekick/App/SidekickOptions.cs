using System.Globalization;
using NeonSidekick.Settings;

namespace NeonSidekick.App;

/// <summary>
/// Command-line flags, parsed by hand.
///
/// <para>Hand-rolled rather than Spectre.Console.Cli or System.CommandLine: both bind options by
/// reflection over attributes, which is exactly the surface NativeAOT trims. Six flags do not
/// justify a framework.</para>
/// </summary>
/// <param name="Smoke">Render the banner, verify native dependencies, exit 0/1. Run by
/// <c>build.ps1</c> against the <em>published</em> binary.</param>
/// <param name="Headless">A stdin/stdout REPL with no TUI, for piped and scripted use.</param>
/// <param name="AudioCheck">Play a tone through the speech output path and report whether it drained; exit 0/1. Needs a device, so not in the build gate.</param>
/// <param name="VoiceCheck">Record a few seconds from the microphone, transcribe them, exit 0/1. Needs a microphone and a speaker, so not in the build gate.</param>
/// <param name="ShowHelp"><c>-h</c> / <c>--help</c>.</param>
/// <param name="ShowVersion"><c>--version</c>.</param>
/// <param name="Url"><c>--url</c>: the LLM base URL for this launch; outranks the variable and the file.</param>
/// <param name="Model"><c>--model</c>: the model id for this launch; outranks the variable and the file.</param>
/// <param name="WorkingDirectory"><c>--cwd</c>: the working directory for this launch, made full against the
/// launch directory (the point of the flag: start the app from a project folder); outranks the saved setting.</param>
/// <param name="LogPath"><c>--log</c>: a file every diagnostic line (Trace and up) is appended to.
/// The TUI shows only warnings and errors; the Debug and Info lines (what the wake recogniser
/// heard, why a hit was ignored) are how a voice problem is diagnosed in the field. As typed, <see cref="LogStampToken"/>
/// and all, until <see cref="WithLogStamp"/>.</param>
/// <param name="Profile"><c>--profile</c>: the profile this launch loads (2026-09-26, the user's ask: a scripted
/// headless run must not follow whichever profile was last clicked into). Outranks <c>NEONSIDEKICK_PROFILE</c>; a desktop
/// shortcut is this flag. Not part of <see cref="ApplyTo"/>: it picks which <c>profile.json</c> is read, not a value in it;
/// <c>Program.cs</c> hands it to <see cref="AppSettings"/> through <see cref="LaunchProfile"/>, which gives every launch
/// <c>neon</c> when neither is set (2026-10-16).</param>
/// <param name="Yolo"><c>--yolo</c>: every shell command and script runs without asking, this launch only
/// (2026-09-26, the user's ask: a scripted run named the policy only through <c>NEONSIDEKICK_COMMAND_POLICY</c>, awkward
/// to set for one command in PowerShell or cmd). <see cref="ApplyTo"/> sets <c>Shell command policy</c> to <c>yolo</c>, so it
/// outranks the variable and the saved setting and is never saved; every mode, the screen included (no approval pane
/// this launch). The path police is a setting of its own and still applies (the user's call) unless <see cref="NoPolice"/>.</param>
/// <param name="NoPolice"><c>--no-police</c>: <c>Shell police</c> off for this launch (2026-09-26, the user's
/// ask: the police could only be turned off by saving the profile). Outranks <c>NEONSIDEKICK_SHELL_POLICE</c> and the saved
/// setting and is never saved; every mode. Never implied by <see cref="Yolo"/>: the two together leave no guard at all, so
/// each has to be asked for.</param>
/// <param name="Error">Set when an argument was not understood; the caller prints it with
/// <see cref="Usage"/> and exits 2.</param>
public sealed record SidekickOptions(
    bool Smoke,
    bool Headless,
    bool AudioCheck,
    bool VoiceCheck,
    bool ShowHelp,
    bool ShowVersion,
    string? Url,
    string? Model,
    string? WorkingDirectory,
    string? LogPath,
    string? Profile,
    bool Yolo,
    bool NoPolice,
    string? Error)
{
    public const string UrlFlag = "--url";
    public const string ModelFlag = "--model";
    public const string CwdFlag = "--cwd";
    public const string LogFlag = "--log";
    public const string ProfileFlag = "--profile";
    public const string ImportSettingsFlag = "--import-settings";
    public const string YoloFlag = "--yolo";
    public const string NoPoliceFlag = "--no-police";
    public const string PrivateFlag = "--private";
    public const string AllowFlag = "--allow";
    public const string PromptFlag = "--prompt";
    public const string PromptFileFlag = "--prompt-file";
    public const string QuietFlag = "--quiet";
    public const string SessionFlag = "--session";
    public const string SqlCheckFlag = "--sql-check";
    public const string OracleCheckFlag = "--oracle-check";
    public const string MySqlCheckFlag = "--mysql-check";
    public const string SqliteCheckFlag = "--sqlite-check";
    public const string DuckDbCheckFlag = "--duckdb-check";
    public const string PostgresCheckFlag = "--postgres-check";
    public const string UncCheckFlag = "--unc-check";
    public const string EventLogCheckFlag = "--eventlog-check";
    public const string NetworkCheckFlag = "--network-check";
    public const string ServicesCheckFlag = "--services-check";
    public const string TasksCheckFlag = "--tasks-check";
    public const string AdCheckFlag = "--ad-check";
    public const string DockerCheckFlag = "--docker-check";
    public const string CameraCheckFlag = "--camera-check";
    public const string MonitorCheckFlag = "--monitor-check";
    public const string MidiCheckFlag = "--midi-check";

    /// <summary>
    /// <c>--allow &lt;list&gt;</c> (2026-11-19, feature idea #45): the calls a headless run may make that would ask, for this run only
    /// (<see cref="HeadlessAllowances"/>): <c>docker</c>, <c>print</c>, <c>ha</c>, <c>advisor</c>, <c>mcp</c>, <c>mcp:&lt;server&gt;</c>. Each
    /// <c>--allow</c> adds to the list (a repeat kept once). Never saved, never in <see cref="ActiveFlags"/> (it overrides no setting); without
    /// <c>--headless</c> it's a bad argument.
    /// </summary>
    public IReadOnlyList<string> AllowList { get; init; } = [];

    /// <summary>The refusal for <c>--allow</c> without <c>--headless</c>. Pinned through the parse tests.</summary>
    public const string AllowNeedsHeadless = "--allow is for --headless or --prompt runs; the screen asks instead";

    /// <summary>
    /// <c>--prompt "&lt;text&gt;"</c> (2026-11-21, feature idea #42): one input line, then the run ends; it implies <c>--headless</c> (the
    /// user's call), and stdout carries the reply alone. Piped stdin joins it as context.
    /// </summary>
    public string? Prompt { get; init; }

    /// <summary>
    /// <c>--prompt-file &lt;file&gt;</c> (2026-11-21): <see cref="Prompt"/>'s twin, the whole file one message (never a command, whatever it starts
    /// with), read at the start. Made full against the process's own folder at the parse, as a shell user expects, never <c>--cwd</c>'s.
    /// </summary>
    public string? PromptFile { get; init; }

    /// <summary>
    /// <c>--private</c> (2026-11-25, the private-conversations plan): every conversation of this run private, the screen's and headless alike. Sets
    /// <c>Private at start</c> through <see cref="ApplyTo"/>, so it outranks <c>NEONSIDEKICK_PRIVATE</c> and is never saved; <c>/private off</c> is refused under it.
    /// </summary>
    public bool Private { get; init; }

    /// <summary><c>--quiet</c> (2026-11-21, feature idea #43): stdout carries only the replies, everything else going to stderr. Headless only.</summary>
    public bool Quiet { get; init; }

    /// <summary>
    /// <c>--session &lt;id&gt;|last</c> (2026-11-21, feature idea #44): the headless run carries on that stored session (<see cref="SessionLast"/>
    /// for <c>last</c>, the row most recently updated). A malformed value is a bad argument before any profile loads. Headless only until
    /// 2026-11-30 (the user's ask): the full screen restores it too, as a typed <c>/sessions &lt;id&gt;</c> would; only a check mode refuses it.
    /// </summary>
    public long? SessionId { get; init; }

    /// <summary><c>--session last</c>.</summary>
    public bool SessionLast { get; init; }

    /// <summary>Whether a <c>--session</c> was given.</summary>
    public bool ResumesSession => SessionId is not null || SessionLast;

    /// <summary>Whether stdout carries the replies alone (<c>--quiet</c> or a one-shot prompt).</summary>
    public bool RepliesOnly => Quiet || Prompt is not null || PromptFile is not null;

    /// <summary>The refusals of the new flags. Pinned through the parse tests.</summary>
    public const string PromptConflict = "--prompt and --prompt-file don't go together";

    public const string QuietNeedsHeadless = "--quiet is for --headless or --prompt runs";

    public const string SessionNeedsHeadless = "--session is for the screen, --headless or --prompt runs";

    public static string SessionBad(string value) => "--session takes a session id (12 or #12) or last, not \"" + value + "\"";

    /// <summary>The refusal for a blank server after <c>mcp:</c>.</summary>
    public const string AllowBlankServer = "--allow mcp: needs a server's name";

    /// <summary>The refusal for an entry <c>--allow</c> doesn't know, naming the ones it does.</summary>
    public static string AllowUnknown(string entry) =>
        "--allow doesn't know " + (entry.Length == 0 ? "an empty entry" : "\"" + entry + "\"") + "; use " + string.Join(", ", HeadlessAllowances.Words) + ", mcp:<server> or code:<language>";

    /// <summary>The refusal for a <c>code:&lt;language&gt;</c> naming no language it knows, or none (2026-11-24). Pinned through the parse tests.</summary>
    public static string AllowUnknownLanguage(string language) =>
        "--allow code: doesn't know " + (language.Length == 0 ? "an empty language" : "\"" + language + "\"") + "; use " + string.Join(", ", Shell.CodeLanguages.Names);

    /// <summary>
    /// <c>--midi-check</c> (2026-11-12, the MIDI plan): run <see cref="App.MidiCheck"/> and exit 0/1 — the inputs listed and opened, every message
    /// heard printed raw and decoded until Ctrl+C or 60 seconds, then closed. Nothing saved. Needs a device, so not in the build gate.
    /// </summary>
    public bool MidiCheck { get; init; }

    /// <summary>
    /// <c>--monitor-check</c> (2026-10-23, the monitors plan): run <see cref="App.MonitorCheck"/> on this PC's monitors and exit 0/1 — the CCD
    /// and DDC/CI layers' proof on the published binary. Read-only: no input switched, no layout changed. Needs monitors, so not in the build gate.
    /// </summary>
    public bool MonitorCheck { get; init; }

    /// <summary>
    /// <c>--camera-check</c> (2026-10-02): run <see cref="App.CameraCheck"/> on the camera the settings name and exit 0/1 — the
    /// Media Foundation layer's proof on the published binary on a real camera (its LED lights for a few seconds). Nothing is
    /// saved. Needs a camera, so not in the build gate.
    /// </summary>
    public bool CameraCheck { get; init; }

    /// <summary>
    /// <c>--docker-check</c> (2026-10-02): run <see cref="App.DockerCheck"/> over the engine pipe the settings name (a Mac's socket since 2026-10-11) and exit 0/1 —
    /// the Docker tools' proof on the published binary, reads only. Needs Docker Desktop running, so not in the build gate.
    /// </summary>
    public bool DockerCheck { get; init; }

    /// <summary><c>--unc-check &lt;share&gt;</c> (2026-09-30): run <see cref="UncCheck"/> over that share of <c>unc.json</c> and exit 0/1 — the UNC tools' proof, reads only.</summary>
    public string? UncCheck { get; init; }

    /// <summary><c>--eventlog-check &lt;computer&gt;</c> (2026-10-15): run <see cref="App.EventLogCheck"/> over that computer of <c>eventlog.json</c> (or <c>local</c>) and exit 0/1 — the event-log tools' proof, reads only.</summary>
    public string? EventLogCheck { get; init; }

    /// <summary><c>--network-check &lt;host&gt;</c> (2026-10-15, the admin-tools plan): DNS, ping, the port and TLS on 443 against that host, an HTTP HEAD of its root (2026-11-17), and the certificate store opened; exit 0/1. Reads only.</summary>
    public string? NetworkCheck { get; init; }

    /// <summary><c>--services-check &lt;computer&gt;</c> (2026-10-15): the services listed on that computer of <c>services.json</c> (or <c>local</c>) and one read whole; exit 0/1. Changes nothing.</summary>
    public string? ServicesCheck { get; init; }

    /// <summary><c>--tasks-check &lt;computer&gt;</c> (2026-10-15): the Task Scheduler connected on that computer of <c>tasks.json</c> (or <c>local</c>), the tasks listed and one read; exit 0/1.</summary>
    public string? TasksCheck { get; init; }

    /// <summary>
    /// <c>--import-settings &lt;zip&gt;</c> (2026-11-13, settings transfer): a <c>/settings export</c> zip imported at the start, before the
    /// profile is resolved, so <c>--profile</c> may name one of its profiles; runs in every mode (the user's explicit act). A refused zip exits 2.
    /// </summary>
    public string? ImportSettings { get; init; }

    /// <summary><c>--ad-check &lt;domain&gt;</c> (2026-10-15): RootDSE, the bind, the domain's policy and one user read on that domain of <c>ad.json</c> (or <c>current</c>); exit 0/1.</summary>
    public string? AdCheck { get; init; }

    /// <summary>
    /// <c>--sql-check &lt;connection&gt;</c> (2026-10-03, the user's ask): run <see cref="SqlCheck"/> over that connection of
    /// <c>sql.json</c> and exit 0/1. The SQL tools came a week before the check modes and had only <c>--smoke</c>'s
    /// server-less probes on the published binary, though SqlClient declares no AOT support either; this is their live proof.
    /// </summary>
    public string? SqlCheck { get; init; }

    /// <summary><c>--mysql-check &lt;connection&gt;</c> (2026-09-30): run <see cref="MySqlCheck"/> over that connection of <c>mysql.json</c> and exit 0/1, <see cref="OracleCheck"/>'s twin.</summary>
    public string? MySqlCheck { get; init; }

    /// <summary><c>--sqlite-check &lt;name|path&gt;</c> (2026-10-04): run <see cref="App.SqliteCheck"/> over that database of <c>sqlite.json</c> (or file of the working directory) and exit 0/1, <see cref="MySqlCheck"/>'s twin.</summary>
    public string? SqliteCheck { get; init; }

    /// <summary><c>--duckdb-check &lt;name|path&gt;</c> (2026-10-25): run <see cref="App.DuckDbCheck"/> over that database of <c>duckdb.json</c> (or file of the working directory) and exit 0/1, <see cref="SqliteCheck"/>'s twin.</summary>
    public string? DuckDbCheck { get; init; }

    /// <summary><c>--postgres-check &lt;connection&gt;</c> (2026-10-04): run <see cref="App.PostgresCheck"/> over that connection of <c>postgres.json</c> and exit 0/1, <see cref="MySqlCheck"/>'s twin.</summary>
    public string? PostgresCheck { get; init; }

    /// <summary>
    /// <c>--oracle-check &lt;connection&gt;</c> (2026-09-30): run <see cref="OracleCheck"/> over that connection of the loaded
    /// profile's <c>oracle.json</c> and exit 0/1 — the Oracle tools' proof on the published binary. A check mode: no screen, no
    /// turn; needs a server, so not in the build gate. A property rather than a positional member, so every existing
    /// construction stands.
    /// </summary>
    public string? OracleCheck { get; init; }

    /// <summary>
    /// The help text. Pinned wording; tests assert on it. On a Mac (2026-10-11) <c>--docker-check</c>'s line names the engine's socket
    /// instead of Docker Desktop's pipe; Windows' text stays as it was, byte for byte. <c>--help</c> and <c>neon_help</c>'s flag answers both read
    /// it (<see cref="Help.HelpStartup"/>).
    /// </summary>
    public static string Usage => UsageFor(OperatingSystem.IsMacOS());

    /// <summary>
    /// The help text for a Mac or not, whatever this machine is (2026-11-03, the docs pass), so the tests read both. On a Mac
    /// <c>--eventlog-check</c> reads only <c>local</c> (<see cref="App.EventLogCheck.RunMac"/>) and <c>--ad-check</c> has no <c>current</c> domain
    /// (<see cref="App.AdminChecks.DirectoryAsync"/> finds none), so those two lines are the Mac's own; the services and tasks checks carry
    /// "Windows" in both texts, as the monitor check does. Pure.
    /// </summary>
    public static string UsageFor(bool mac) => mac
        ? UsageText.Replace(DockerCheckPipeLine, DockerCheckSocketLine, StringComparison.Ordinal)
            .Replace(EventLogCheckWindowsLine, EventLogCheckMacLine, StringComparison.Ordinal)
            .Replace(AdCheckWindowsLine, AdCheckMacLine, StringComparison.Ordinal)
        : UsageText;

    private const string DockerCheckPipeLine = "prove the Docker tools against Docker Desktop's engine pipe (reads only)";

    /// <summary><c>--docker-check</c>'s words on a Mac (2026-10-11). Pinned.</summary>
    public const string DockerCheckSocketLine = "prove the Docker tools against the Docker engine's socket (reads only)";

    private const string EventLogCheckWindowsLine = "prove the event-log tools against that computer of eventlog.json, or local (reads only)";

    /// <summary><c>--eventlog-check</c>'s words on a Mac (2026-11-03): a Mac reads only its own logs. Pinned.</summary>
    public const string EventLogCheckMacLine = "prove the event-log tools against this Mac's own logs: local (reads only)";

    private const string AdCheckWindowsLine = "prove the directory tools against that domain of ad.json, or current (reads only)";

    /// <summary><c>--ad-check</c>'s words on a Mac (2026-11-03): a Mac has no built-in <c>current</c> domain. Pinned.</summary>
    public const string AdCheckMacLine = "prove the directory tools against that domain of ad.json (reads only)";

    private const string UsageText =
        "Usage: NeonSidekick [--headless] [--smoke] [--audio-check] [--voice-check] [--sql-check <connection>] [--oracle-check <connection>] [--mysql-check <connection>] [--sqlite-check <database>] [--duckdb-check <database>] [--postgres-check <connection>] [--unc-check <share>] [--eventlog-check <computer>] [--network-check <host>] [--services-check <computer>] [--tasks-check <computer>] [--ad-check <domain>] [--docker-check] [--camera-check] [--monitor-check] [--midi-check] [--url <url>] [--model <id>] [--cwd <path>] [--profile <name>] [--import-settings <zip>] [--yolo] [--no-police] [--private] [--allow <list>] [--log <path>] [--version] [--help]\n" +
        "\n" +
        "  (no flags)     interactive TUI\n" +
        "  --headless     stdin/stdout REPL, no TUI (profile \"neon\" unless --profile or NEONSIDEKICK_PROFILE names one)\n" +
        "  --smoke        render the banner, verify native dependencies, exit 0/1\n" +
        "  --audio-check  play a 440 Hz tone through the speech output path, exit 0/1\n" +
        "  --voice-check  record up to 5 s from the microphone, transcribe it, exit 0/1\n" +
        "  --sql-check <connection>     prove the SQL tools against that connection of sql.json (nothing kept), exit 0/1\n" +
        "  --oracle-check <connection>  prove the Oracle tools against that connection of oracle.json (reads only), exit 0/1\n" +
        "  --mysql-check <connection>   prove the MySQL tools against that connection of mysql.json (reads only), exit 0/1\n" +
        "  --sqlite-check <database>    prove the SQLite tools against that database of sqlite.json, or a file in the working directory (reads only), exit 0/1\n" +
        "  --duckdb-check <database>    prove the DuckDB tools against that database of duckdb.json, or a file in the working directory (reads only), exit 0/1\n" +
        "  --postgres-check <connection>  prove the PostgreSQL tools against that connection of postgres.json (reads only), exit 0/1\n" +
        "  --unc-check <share>          prove the UNC tools against that share of unc.json (reads only), exit 0/1\n" +
        "  --eventlog-check <computer>  prove the event-log tools against that computer of eventlog.json, or local (reads only), exit 0/1\n" +
        "  --network-check <host>       prove the network tools against that host: DNS, ping, port 443, TLS, an HTTP HEAD (reads only), exit 0/1\n" +
        "  --services-check <computer>  prove the services tools against that computer of services.json, or local (reads only; Windows), exit 0/1\n" +
        "  --tasks-check <computer>     prove the task tools against that computer of tasks.json, or local (reads only; Windows), exit 0/1\n" +
        "  --ad-check <domain>          prove the directory tools against that domain of ad.json, or current (reads only), exit 0/1\n" +
        "  --docker-check               prove the Docker tools against Docker Desktop's engine pipe (reads only), exit 0/1\n" +
        "  --camera-check               open the camera, read frames and encode one (nothing saved), exit 0/1\n" +
        "  --monitor-check              read the monitors, their capabilities and inputs (nothing changed; Windows), exit 0/1\n" +
        "  --midi-check                 open the MIDI inputs and print what each button sends (60 s or Ctrl+C), exit 0/1\n" +
        "  --url <url>    LLM base URL for this launch (outranks NEONSIDEKICK_LLM_URL and the saved setting)\n" +
        "  --model <id>   model id for this launch (outranks NEONSIDEKICK_LLM_MODEL and the saved setting)\n" +
        "  --cwd <path>   working directory for this launch (outranks the saved setting)\n" +
        "  --profile <name>  profile for this launch (outranks NEONSIDEKICK_PROFILE; default neon)\n" +
        "  --import-settings <zip>  add a /settings export zip's profiles and files before the start; a refused zip exits 2, one already imported is skipped\n" +
        "  --yolo         run every shell command without asking, this launch only (outranks NEONSIDEKICK_COMMAND_POLICY; the path police still applies unless --no-police)\n" +
        "  --no-police    let shell commands name paths outside the working directory, this launch only (outranks NEONSIDEKICK_SHELL_POLICE)\n" +
        "  --private      every conversation of this run private: nothing of it saved (outranks NEONSIDEKICK_PRIVATE)\n" +
        "  --allow <list>  --headless or --prompt only: run the calls that would ask, this run only: docker, print, ha, advisor, favorites, mcp, code, mcp:<server> or code:<language>, comma-separated\n" +
        "  --prompt <text>  one input line, then exit; implies --headless; stdout carries the reply alone; piped stdin joins it as context\n" +
        "  --prompt-file <file>  as --prompt, the whole file one message (never a command)\n" +
        "  --quiet        --headless only: stdout carries only the replies; everything else goes to stderr\n" +
        "  --session <id>|last  carry on a stored session (last: the one updated most recently); at the screen, as /sessions <id>\n" +
        "  --log <path>   append every diagnostic line (Trace and up) to a file; {ts} in the path becomes the start time (yyyyMMdd-HHmmss)\n" +
        "  --version      print the version and exit\n" +
        "  -h, --help     this text\n" +
        "\n" +
        "Exit codes: 0 done, 1 a check failed, 2 bad argument or unknown profile, 3 headless run in which a shell command or a call --allow covers was refused, 4 headless run in which a message or a command failed (4 beats 3)\n" +
        "\n" +
        "Keys: Esc = cancel/back";

    /// <summary>The empty option set; every flag false, no values, no error.</summary>
    public static SidekickOptions None { get; } = new(false, false, false, false, false, false, null, null, null, null, null, false, false, null);

    /// <summary>Parses <paramref name="args"/>. Never throws; an unknown argument or a missing value sets <see cref="Error"/>.</summary>
    public static SidekickOptions Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var result = None;
        for (int i = 0; i < args.Count; i++)
        {
            var raw = args[i];
            var arg = raw.Trim();
            string lower = arg.ToLowerInvariant();

            if (TryValueFlag(UrlFlag, args, ref i, arg, lower, out var url, out var error))
            {
                if (error is not null)
                {
                    return result with { Error = error };
                }

                result = result with { Url = url };
                continue;
            }

            if (TryValueFlag(ModelFlag, args, ref i, arg, lower, out var model, out error))
            {
                if (error is not null)
                {
                    return result with { Error = error };
                }

                result = result with { Model = model };
                continue;
            }

            if (TryValueFlag(CwdFlag, args, ref i, arg, lower, out var cwd, out error))
            {
                if (error is not null)
                {
                    return result with { Error = error };
                }

                result = result with { WorkingDirectory = cwd };
                continue;
            }

            if (TryValueFlag(LogFlag, args, ref i, arg, lower, out var logPath, out error))
            {
                if (error is not null)
                {
                    return result with { Error = error };
                }

                result = result with { LogPath = logPath };
                continue;
            }

            if (TryValueFlag(ProfileFlag, args, ref i, arg, lower, out var profile, out error))
            {
                if (error is not null)
                {
                    return result with { Error = error };
                }

                result = result with { Profile = profile };
                continue;
            }

            if (TryValueFlag(ImportSettingsFlag, args, ref i, arg, lower, out var importSettings, out error))
            {
                if (error is not null)
                {
                    return result with { Error = error };
                }

                result = result with { ImportSettings = importSettings };
                continue;
            }

            if (TryValueFlag(SqlCheckFlag, args, ref i, arg, lower, out var sql, out error))
            {
                if (error is not null)
                {
                    return result with { Error = error };
                }

                result = result with { SqlCheck = sql };
                continue;
            }

            if (TryValueFlag(OracleCheckFlag, args, ref i, arg, lower, out var oracle, out error))
            {
                if (error is not null)
                {
                    return result with { Error = error };
                }

                result = result with { OracleCheck = oracle };
                continue;
            }

            if (TryValueFlag(MySqlCheckFlag, args, ref i, arg, lower, out var mysql, out error))
            {
                if (error is not null)
                {
                    return result with { Error = error };
                }

                result = result with { MySqlCheck = mysql };
                continue;
            }

            if (TryValueFlag(SqliteCheckFlag, args, ref i, arg, lower, out var sqlite, out error))
            {
                if (error is not null)
                {
                    return result with { Error = error };
                }

                result = result with { SqliteCheck = sqlite };
                continue;
            }

            if (TryValueFlag(DuckDbCheckFlag, args, ref i, arg, lower, out var duckDb, out error))
            {
                if (error is not null)
                {
                    return result with { Error = error };
                }

                result = result with { DuckDbCheck = duckDb };
                continue;
            }

            if (TryValueFlag(PostgresCheckFlag, args, ref i, arg, lower, out var postgres, out error))
            {
                if (error is not null)
                {
                    return result with { Error = error };
                }

                result = result with { PostgresCheck = postgres };
                continue;
            }

            if (TryValueFlag(UncCheckFlag, args, ref i, arg, lower, out var unc, out error))
            {
                if (error is not null)
                {
                    return result with { Error = error };
                }

                result = result with { UncCheck = unc };
                continue;
            }

            if (TryValueFlag(EventLogCheckFlag, args, ref i, arg, lower, out var eventLog, out error))
            {
                if (error is not null)
                {
                    return result with { Error = error };
                }

                result = result with { EventLogCheck = eventLog };
                continue;
            }

            // The admin families' checks (2026-10-15, the admin-tools plan).
            if (TryValueFlag(NetworkCheckFlag, args, ref i, arg, lower, out var networkHost, out error))
            {
                if (error is not null)
                {
                    return result with { Error = error };
                }

                result = result with { NetworkCheck = networkHost };
                continue;
            }

            if (TryValueFlag(ServicesCheckFlag, args, ref i, arg, lower, out var servicesComputer, out error))
            {
                if (error is not null)
                {
                    return result with { Error = error };
                }

                result = result with { ServicesCheck = servicesComputer };
                continue;
            }

            if (TryValueFlag(TasksCheckFlag, args, ref i, arg, lower, out var tasksComputer, out error))
            {
                if (error is not null)
                {
                    return result with { Error = error };
                }

                result = result with { TasksCheck = tasksComputer };
                continue;
            }

            if (TryValueFlag(AdCheckFlag, args, ref i, arg, lower, out var adDomain, out error))
            {
                if (error is not null)
                {
                    return result with { Error = error };
                }

                result = result with { AdCheck = adDomain };
                continue;
            }

            if (TryValueFlag(AllowFlag, args, ref i, arg, lower, out var allow, out error))
            {
                if (error is not null)
                {
                    return result with { Error = error };
                }

                // Each --allow adds to the list (2026-11-19): the other value flags let the last one win.
                var entries = new List<string>(result.AllowList);
                if (!HeadlessAllowances.TryParse(allow!, entries, out error))
                {
                    return result with { Error = error };
                }

                result = result with { AllowList = entries };
                continue;
            }

            // The one-shot prompt (2026-11-21, feature idea #42): implies --headless at once, so every later check that reads Headless sees it.
            if (TryValueFlag(PromptFlag, args, ref i, arg, lower, out var prompt, out error, raw: true))
            {
                if (error is not null)
                {
                    return result with { Error = error };
                }

                result = result with { Prompt = prompt, Headless = true };
                continue;
            }

            if (TryValueFlag(PromptFileFlag, args, ref i, arg, lower, out var promptFile, out error, raw: true))
            {
                if (error is not null)
                {
                    return result with { Error = error };
                }

                string full;
                try
                {
                    full = Path.GetFullPath(promptFile!);   // the process's own folder (2026-11-21), never --cwd's
                }
                catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
                {
                    return result with { Error = $"{PromptFileFlag}: {ex.Message}" };
                }

                result = result with { PromptFile = full, Headless = true };
                continue;
            }

            if (TryValueFlag(SessionFlag, args, ref i, arg, lower, out var resume, out error))
            {
                if (error is not null)
                {
                    return result with { Error = error };
                }

                if (resume!.Equals("last", StringComparison.OrdinalIgnoreCase))
                {
                    result = result with { SessionLast = true, SessionId = null };
                }
                else if (ChatScreen.TryParseSessionId(resume, out long sessionId))
                {
                    result = result with { SessionId = sessionId, SessionLast = false };
                }
                else
                {
                    return result with { Error = SessionBad(resume) };
                }

                continue;
            }

            switch (lower)
            {
                case "--smoke":
                    result = result with { Smoke = true };
                    break;
                case "--headless":
                    result = result with { Headless = true };
                    break;
                case "--audio-check":
                    result = result with { AudioCheck = true };
                    break;
                case "--voice-check":
                    result = result with { VoiceCheck = true };
                    break;
                case DockerCheckFlag:
                    result = result with { DockerCheck = true };
                    break;
                case CameraCheckFlag:
                    result = result with { CameraCheck = true };
                    break;
                case MidiCheckFlag:
                    result = result with { MidiCheck = true };
                    break;
                case MonitorCheckFlag:
                    result = result with { MonitorCheck = true };
                    break;
                case YoloFlag:
                    result = result with { Yolo = true };
                    break;
                case NoPoliceFlag:
                    result = result with { NoPolice = true };
                    break;
                case PrivateFlag:
                    result = result with { Private = true };
                    break;
                case QuietFlag:
                    result = result with { Quiet = true };
                    break;
                case "--version":
                    result = result with { ShowVersion = true };
                    break;
                case "-h":
                case "--help":
                case "-?":
                case "/?":
                    result = result with { ShowHelp = true };
                    break;
                case "":
                    break;
                default:
                    return result with { Error = $"Unknown argument: {raw}" };
            }
        }

        // After the loop (2026-11-19): arguments are read in order, so a check at the case would refuse "--allow mcp --headless".
        // --help and --version answer first (2026-11-20, the mcp-ask review's #26): "--allow mcp --help" shows the help, not this error.
        if (result.ShowHelp || result.ShowVersion)
        {
            return result;
        }

        return result.Prompt is not null && result.PromptFile is not null ? result with { Error = PromptConflict }
            : result.AllowList.Count > 0 && !result.Headless ? result with { Error = AllowNeedsHeadless }
            : result.Quiet && !result.Headless ? result with { Error = QuietNeedsHeadless }
            : result.ResumesSession && result.IsCheck && !result.Headless ? result with { Error = SessionNeedsHeadless }
            : result;
    }

    /// <summary>The flags that carry a value this launch (a test seam since the status panel went, 2026-09-14).</summary>
    public IReadOnlyList<string> ActiveFlags()
    {
        var flags = new List<string>(3);
        if (Url is not null)
        {
            flags.Add(UrlFlag);
        }

        if (Model is not null)
        {
            flags.Add(ModelFlag);
        }

        if (WorkingDirectory is not null)
        {
            flags.Add(CwdFlag);
        }

        if (Profile is not null)
        {
            flags.Add(ProfileFlag);
        }

        if (ImportSettings is not null)
        {
            flags.Add(ImportSettingsFlag);
        }

        if (Yolo)
        {
            flags.Add(YoloFlag);
        }

        if (NoPolice)
        {
            flags.Add(NoPoliceFlag);
        }

        if (Private)
        {
            flags.Add(PrivateFlag);
        }

        return flags;
    }

    /// <summary>
    /// The profile this launch loads: <c>--profile</c>, else <paramref name="environmentProfile"/>
    /// (<c>NEONSIDEKICK_PROFILE</c>), else <c>neon</c>. The headless default is 2026-09-26, the user's call (a scripted run must
    /// not follow whichever profile the TUI last switched to); every launch's since 2026-10-16, when the home's
    /// <c>settings.json</c> that remembered that switch was retired (the user's call). <c>neon</c> always exists, so it can never
    /// end the launch with 2.
    /// </summary>
    public string LaunchProfile(string? environmentProfile) =>
        Profile ?? environmentProfile ?? Profiles.DefaultName;

    /// <summary>The mode this launch runs: <c>interactive</c>, <c>headless</c>, <c>smoke</c>, <c>audio-check</c>, <c>voice-check</c>, <c>sql-check</c>, <c>oracle-check</c>, <c>mysql-check</c>, <c>sqlite-check</c>, <c>postgres-check</c>, <c>unc-check</c>, <c>docker-check</c>, <c>camera-check</c>.</summary>
    public string Mode =>
        Headless ? "headless"
        : Smoke ? "smoke"
        : AudioCheck ? "audio-check"
        : VoiceCheck ? "voice-check"
        : SqlCheck is not null ? "sql-check"
        : OracleCheck is not null ? "oracle-check"
        : MySqlCheck is not null ? "mysql-check"
        : SqliteCheck is not null ? "sqlite-check"
        : DuckDbCheck is not null ? "duckdb-check"
        : PostgresCheck is not null ? "postgres-check"
        : UncCheck is not null ? "unc-check"
        : EventLogCheck is not null ? "eventlog-check"
        : NetworkCheck is not null ? "network-check"
        : ServicesCheck is not null ? "services-check"
        : TasksCheck is not null ? "tasks-check"
        : AdCheck is not null ? "ad-check"
        : DockerCheck ? "docker-check"
        : CameraCheck ? "camera-check"
        : MonitorCheck ? "monitor-check"
        : MidiCheck ? "midi-check"
        : "interactive";

    /// <summary>Whether this launch runs one of the check modes (<c>--smoke</c>, <c>--audio-check</c>, <c>--voice-check</c>, <c>--sql-check</c>, <c>--oracle-check</c>, <c>--mysql-check</c>, <c>--sqlite-check</c>, <c>--postgres-check</c>, <c>--unc-check</c>, <c>--docker-check</c>, <c>--camera-check</c>): no screen, no input reader.</summary>
    public bool IsCheck => Smoke || AudioCheck || VoiceCheck || SqlCheck is not null || OracleCheck is not null || MySqlCheck is not null || SqliteCheck is not null || DuckDbCheck is not null || PostgresCheck is not null || UncCheck is not null || EventLogCheck is not null || NetworkCheck is not null || ServicesCheck is not null || TasksCheck is not null || AdCheck is not null || DockerCheck || CameraCheck || MonitorCheck || MidiCheck;

    /// <summary>
    /// The value flags as typed, for the log at startup: <c>--cwd D:\x --log C:\t.log</c>; null when
    /// none was given. The mode flags are <see cref="Mode"/>'s.
    /// </summary>
    public string? Describe()
    {
        var parts = new List<string>(4);
        if (Url is not null)
        {
            parts.Add(UrlFlag + " " + Url);
        }

        if (Model is not null)
        {
            parts.Add(ModelFlag + " " + Model);
        }

        if (WorkingDirectory is not null)
        {
            parts.Add(CwdFlag + " " + WorkingDirectory);
        }

        if (Profile is not null)
        {
            parts.Add(ProfileFlag + " " + Profile);
        }

        if (ImportSettings is not null)
        {
            parts.Add(ImportSettingsFlag + " " + ImportSettings);
        }

        if (Yolo)
        {
            parts.Add(YoloFlag);
        }

        if (NoPolice)
        {
            parts.Add(NoPoliceFlag);
        }

        if (Private)
        {
            parts.Add(PrivateFlag);
        }

        if (AllowList.Count > 0)
        {
            parts.Add(AllowFlag + " " + string.Join(",", AllowList));
        }

        // The one-shot flags (2026-11-21): named, never the prompt's text, which may be private; the file's path is the user's own.
        if (Prompt is not null)
        {
            parts.Add(PromptFlag);
        }

        if (PromptFile is not null)
        {
            parts.Add(PromptFileFlag + " " + PromptFile);
        }

        if (Quiet)
        {
            parts.Add(QuietFlag);
        }

        if (ResumesSession)
        {
            parts.Add(SessionFlag + " " + (SessionLast ? "last" : SessionId!.Value.ToString(CultureInfo.InvariantCulture)));
        }

        if (LogPath is not null)
        {
            parts.Add(LogFlag + " " + LogPath);
        }

        return parts.Count == 0 ? null : string.Join(" ", parts);
    }

    /// <summary>The placeholder in a <c>--log</c> path that becomes the run's start time (<see cref="WithLogStamp"/>). Pinned.</summary>
    public const string LogStampToken = "{ts}";

    /// <summary>The form of <see cref="LogStampToken"/>'s time: <c>20261003-142530</c>, local, sorting by name sorts by time. Pinned.</summary>
    public const string LogStampFormat = "yyyyMMdd-HHmmss";

    /// <summary>
    /// A copy with every <see cref="LogStampToken"/> in <see cref="LogPath"/> (any case) replaced by
    /// <paramref name="localNow"/> as <see cref="LogStampFormat"/>, so each run gets a log of its own:
    /// <c>--log logs\NeonSidekick_{ts}.log</c> writes <c>logs\NeonSidekick_20261003-142530.log</c> (2026-10-03, the user's
    /// ask and picks: before it a dated log took a name built by the calling script, HEADLESS.md's <c>-f (Get-Date)</c>).
    /// Braces because a mid-word <c>{…}</c> passes through cmd and PowerShell as typed, where <c>&lt;ts&gt;</c> is
    /// redirection in both and <c>$ts</c>/<c>%ts%</c> are the shells' own variables. Seconds only: two runs started in the
    /// same second share the file, appended as any <c>--log</c> file is. <see cref="Parse"/> keeps the path as typed;
    /// <c>Program</c> calls this once before the sink opens, so the startup line, <c>/log file</c> and the
    /// cannot-open message all name the file actually written. <c>this</c> when there is nothing to replace.
    /// </summary>
    public SidekickOptions WithLogStamp(DateTime localNow)
    {
        if (LogPath is null || !LogPath.Contains(LogStampToken, StringComparison.OrdinalIgnoreCase))
        {
            return this;
        }

        string stamp = localNow.ToString(LogStampFormat, CultureInfo.InvariantCulture);
        return this with { LogPath = LogPath.Replace(LogStampToken, stamp, StringComparison.OrdinalIgnoreCase) };
    }

    /// <summary>
    /// A copy of <paramref name="effective"/> with this launch's flags applied on top. Mirrors
    /// <see cref="EnvironmentOverrides.ApplyTo"/>, so the whole precedence is one expression:
    /// <c>options.ApplyTo(environment.ApplyTo(settings.Current))</c>.
    /// </summary>
    public AppSettingsData ApplyTo(AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        var result = AppSettings.Copy(effective);
        if (Url is not null)
        {
            result.LlmUrl = Url;
        }

        if (Model is not null)
        {
            result.LlmModel = Model;
        }

        if (WorkingDirectory is not null)
        {
            result.WorkingDirectory = Path.GetFullPath(WorkingDirectory);
        }

        if (Yolo)
        {
            result.ShellCommandPolicy = Shell.CommandPolicy.Name(Shell.CommandPolicyMode.Yolo);
        }

        if (NoPolice)
        {
            result.ShellPolice = false;
        }

        if (Private)
        {
            result.PrivateAtStart = true;
        }

        return result;
    }

    /// <summary>
    /// Matches <c>--flag value</c> and <c>--flag=value</c>. A missing value, or one that looks like
    /// another flag, is an error naming the flag. <paramref name="raw"/> (2026-11-22, the review's #44 and #143: <c>--prompt</c> and
    /// <c>--prompt-file</c>) keeps the value as given, untrimmed, and takes one that starts with a single <c>-</c> (<c>"- list the files"</c>):
    /// only <c>--…</c>, <c>-h</c> and <c>-?</c> read as another flag.
    /// </summary>
    private static bool TryValueFlag(string flag, IReadOnlyList<string> args, ref int i, string arg, string lower, out string? value, out string? error, bool raw = false)
    {
        value = null;
        error = null;

        if (lower.StartsWith(flag + "=", StringComparison.Ordinal))
        {
            value = raw ? args[i].TrimStart()[(flag.Length + 1)..] : arg[(flag.Length + 1)..].Trim();   // raw: the argument before Parse trimmed it
            if (string.IsNullOrWhiteSpace(value))
            {
                error = $"{flag} needs a value";
            }

            return true;
        }

        if (lower != flag)
        {
            return false;
        }

        if (i + 1 >= args.Count || args[i + 1].Trim().Length == 0 || (raw ? LooksLikeFlag(args[i + 1].Trim()) : args[i + 1].Trim().StartsWith('-')))
        {
            error = $"{flag} needs a value";
            return true;
        }

        i++;
        value = raw ? args[i] : args[i].Trim();
        return true;
    }

    /// <summary>A raw value's test for another flag: <c>--…</c>, <c>-h</c>, <c>-?</c> (#44).</summary>
    private static bool LooksLikeFlag(string next) =>
        next.StartsWith("--", StringComparison.Ordinal) || next.Equals("-h", StringComparison.OrdinalIgnoreCase) || next.Equals("-?", StringComparison.Ordinal);
}

using NeonSidekick.App;
using NeonSidekick.Diagnostics;
using NeonSidekick.Settings;
using NeonSidekick.UI;
using Spectre.Console;

// NeonSidekick — a terminal chat sidekick
// Copyright (C) 2026 Christopher Nelson
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program.  If not, see <https://www.gnu.org/licenses/>.

// NeonSidekick — a NativeAOT terminal chat assistant (Spectre.Console TUI, cyberpunk).
//
// Usage:
//   NeonSidekick              interactive TUI
//   NeonSidekick --headless   stdin/stdout REPL (stdout IS the interface; no TUI)
//   NeonSidekick --smoke      render the banner, verify native dependencies, exit 0/1
//   NeonSidekick --version | --help
//
// Keys: ESC = cancel/back from anywhere; Ctrl+C = copy / stop the speech / cancel, twice to exit; /exit exits.

// Every culture invariant before anything formats a number or a date (2026-09-23): InvariantGlobalization
// is off since SqlClient refuses it, and this keeps what the flag gave (App/CulturePin.cs).
CulturePin.Apply();

// The update probe (2026-11-04, self-update): this executable, staged, started by the copy that's installing it, or by build.ps1 from the package. Before anything touches the console, the options,
// the home or the Mac sweeps, so no startup line can reach its result. It has native libraries loaded when it ends, so on Windows it ends through ProcessEnd: ExitProcess's DLL detaches can hang, and a hung
// probe would time out and reject a good release.
if (NeonSidekick.Updates.UpdateProbe.Asked(args))
{
    int probed = NeonSidekick.Updates.UpdateProbe.Run(args[1]);
    if (OperatingSystem.IsWindows())
    {
        ProcessEnd.Now(unchecked((uint)probed));
    }

    return probed;
}

// Pictures on a Mac (2026-10-07): ImageIO registered as MagicScaler's codecs before anything touches MagicScaler, which fixes
// its codec list on first use (Images/ImageIOCodecs). Windows keeps WIC and never calls this. Without the console echo (the v0.5.0
// release run, 2026-10-07): no sink is open this early, so its line went to stdout, ahead of --version's (the package step refused
// it) and onto --headless's stdout and --mcp-relay's pipe.
if (OperatingSystem.IsMacOS())
{
    bool echo = DiagnosticLog.EchoToConsole;
    DiagnosticLog.EchoToConsole = false;
    NeonSidekick.Images.ImageIOCodecs.Register();
    DiagnosticLog.EchoToConsole = echo;
}

// The Claude Code server's MCP relay (2026-09-30): this executable started by the claude CLI as its MCP server
// (NeonSidekick --mcp-relay <address> <key>), copying the CLI's stdio to the app's loopback listener. Before anything
// touches the console: stdout is the MCP pipe, not a screen.
if (NeonSidekick.Claude.McpRelay.Asked(args))
{
    return await NeonSidekick.Claude.McpRelay.RunAsync(args[1], args[2]);
}

// The embedded LLM's guard on a Mac (2026-10-07): this executable started by LlamaServerHost to start llama-server and kill it
// when this process's stdin closes — which the kernel does when the app dies, however it dies. Before anything touches the
// console: stdout and stderr are the app's pipes, shared with llama-server's lines.
if (NeonSidekick.EmbeddedLlm.LlamaGuard.Asked(args))
{
    return await NeonSidekick.EmbeddedLlm.LlamaGuard.RunAsync(args);
}

// The shell's crash watcher on a Mac (2026-10-12): this executable started by ShellGroups at the first background command, killing
// the app's background command groups when its stdin closes — the app's death, however it comes. It prints nothing.
if (OperatingSystem.IsMacOS() && NeonSidekick.Shell.ShellGuard.Asked(args))
{
    return await NeonSidekick.Shell.ShellGuard.RunAsync(args);
}

// Force UTF-8 console output. On Windows the NativeAOT build (InvariantGlobalization) falls back
// to the console's OEM code page (CP437/CP850); the themed UI's box-drawing, bullets and braille
// spinner frames are not in that code page and print as '?'. Wrapped in try/catch because the
// call can fail on detached or unusual consoles, where '?' beats a crash.
bool outputPinned = false;
try
{
    Console.OutputEncoding = System.Text.Encoding.UTF8;
    outputPinned = true;   // headless's stderr writes UTF-8 to the console only when this held (2026-11-22, the review's #121)
}
catch
{
    // Leave the runtime default in place.
}

// The environment is read through one injectable reader so nothing else in the process ever
// calls Environment.GetEnvironmentVariable directly; tests hand the same class a dictionary.
var environment = new EnvironmentOverrides(Environment.GetEnvironmentVariable);
// Shell isolation's host reads DOCKER_HOST on a Mac through the one environment reader (2026-11-30, the shell sandboxing plan).
NeonSidekick.Shell.ShellHost.Here = NeonSidekick.Shell.ShellHost.Here with { Variable = environment.System };
// Terminal.app (and iTerm2 on the alternate screen) draws ⚙️, 🛠️ and the other text-default emoji with U+FE0F one cell wide where other terminals draw two
// (2026-10-06, measured there): the cell arithmetic follows the terminal, or the toolbar's clicks land on the wrong button.
NeonSidekick.UI.TextCells.NarrowSelectorSequences = NeonSidekick.UI.TextCells.ForTerminal(environment.TerminalProgram);
// The app macOS asks about the microphone (2026-10-07, sound on a Mac): the terminal, named in the permission's sentences.
NeonSidekick.Audio.MicrophoneText.Terminal = NeonSidekick.Audio.MicrophoneText.TerminalName(environment.TerminalProgram);
// The link chord the hover hint names (2026-11-01, clickable links and paths): Ctrl+click on Windows; on a Mac Shift+click in iTerm2, else Option+click.
NeonSidekick.UI.LinkText.Chord = NeonSidekick.UI.LinkText.ChordFor(OperatingSystem.IsMacOS(), environment.TerminalProgram);
// DOCKER_HOST and the CLI's context for the Docker engine socket row's "auto: …" on a Mac (2026-10-11); the clients get the reader through their session.
NeonSidekick.Docker.DockerSocket.MachineEnvironment = environment.System;

// stdout as a FrameWriter (2026-09-29, the user's report: the hint row, the toolbar and the performance bar flickered at
// every turn's end): it flushes every write as the console's own writer did, and the pane holds each synchronized frame
// and lets it go as one write. Installed with SetOut before the Spectre console, which takes Console.Out and asks whether
// its writer is stdout's for its width and terminal detection.
var frames = new FrameWriter(Console.OpenStandardOutput());
Console.SetOut(frames);

var console = AnsiConsole.Create(new AnsiConsoleSettings
{
    Ansi = AnsiSupport.Detect,
    ColorSystem = ColorSystemSupport.Detect,
});
// Terminal.app before macOS 26 shows 256 colors whatever COLORTERM it inherited from the terminal it was opened from (2026-12-16, the Mac pass).
console.Profile.Capabilities.ColorSystem = NeonSidekick.UI.TerminalColors.For(
    console.Profile.Capabilities.ColorSystem, environment.TerminalProgram, OperatingSystem.IsMacOS() ? Environment.OSVersion.Version.Major : null);
// A 256-color terminal (Terminal.app) gets the diff slabs it can tell apart (2026-12-16, the Mac pass).
NeonSidekick.UI.Theme.Indexed = console.Profile.Capabilities.ColorSystem == ColorSystem.EightBit;
if (OperatingSystem.IsWindows())
{
    // OSC 8 links only where the terminal owns their Ctrl+click (2026-11-01, clickable links and paths): Windows Terminal and VS Code
    // open them themselves, so the app writes them there and its own opener stands down; anywhere else none are written and the app
    // opens a link itself, so no terminal can open one a second time. On a Mac Spectre's default stands (Cmd+click is the terminal's).
    // Under a pseudo console only (2026-11-02, review P1-10): a conhost window opened from a Windows Terminal tab inherits WT_SESSION.
    console.Profile.Capabilities.Links = environment.TerminalOpensLinks(NeonSidekick.Viewer.ViewerNative.UnderPseudoConsole());
}

#if UPDATE_SIM
var updateSim = NeonSidekick.Updates.UpdateSimFlags.Take(ref args);   // a simulation build's flags (2026-11-04), off the arguments before the app's own parser sees them
if (updateSim.Problem is { } updateSimProblem)
{
    Console.Error.WriteLine(updateSimProblem);
    return 2;
}
#endif
var options = SidekickOptions.Parse(args);
if (options.Error is not null)
{
    console.WriteLine(options.Error);
    console.WriteLine(SidekickOptions.Usage);
    return 2;
}

if (options.ShowHelp)
{
    console.WriteLine(SidekickOptions.Usage);
    return 0;
}

if (options.ShowVersion)
{
    console.WriteLine(SidekickApp.VersionLine);
    return 0;
}

// A headless run's stdout is its answers (2026-12-16, the Mac pass): what is logged here, before the run takes the log over and after it gives it
// back, is warnings alone, on stderr. The check modes keep the plain echo, their lines being the report.
DiagnosticLog.EchoWarningsToStderr = options.Headless && !options.IsCheck;

// The run's diagnostic lines in memory (2026-10-02): /log's window shows them, --log or not. Attached before the --log sink
// opens, so the window starts at the run's first line; the interactive screen alone has the window.
using var logBuffer = !options.Headless && !options.IsCheck ? DiagnosticBuffer.Attach() : null;

// --log <path>: every diagnostic line, Trace and up, appended to a file. The TUI shows only
// warnings, so this is how "what did the wake recogniser hear" is answered in the field. A path
// that cannot be opened is reported once and the run goes on without it. A {ts} in the path is the
// run's start time (2026-10-03), stamped here once, so everything after names the file written.
options = options.WithLogStamp(DateTime.Now);
DiagnosticFileSink? logSink = null;
if (options.LogPath is { } logPath)
{
    try
    {
        logSink = DiagnosticFileSink.Open(logPath);
    }
    catch (Exception ex)
    {
        console.WriteLine($"--log: cannot open {logPath} ({ex.Message}); continuing without a log file.");
    }
}

using var logSinkScope = logSink;

// The update's start step and its exit (2026-11-04, self-update): after the --log sink opens, so it's logged, and before the home is resolved and any bundled native library loads, in every mode that gets
// this far. --version and the helper modes end above, so they take no lock. An interactive run says it's waiting; a headless or check run adds nothing to its stdout.
bool updateInteractive = !options.Headless && !options.IsCheck;
NeonSidekick.Updates.UpdateExit? updateExit = null;
NeonSidekick.Updates.UpdateStartResult? updateKeptStart = null;
string? updateGuarded = null;
NeonSidekick.Updates.UpdateContext? updateKept = null;
NeonSidekick.Updates.UpdateSource? updateSource = null;

// An exe started from under a package's .update (2026-11-04, review P15-3): no install of its own, so no lock and no update, but the guard still holds the real one above it.
string? updateInstall = NeonSidekick.Updates.UpdateInstall.Find(Environment.ProcessPath, out string? updateRealInstall);
if (updateRealInstall is not null)
{
    updateGuarded = NeonSidekick.Updates.UpdateInstall.Guarded(new NeonSidekick.Updates.UpdateFolder(updateRealInstall));
}
else if (updateInstall is not null)
{
    var updateContext = new NeonSidekick.Updates.UpdateContext(
        new NeonSidekick.Updates.UpdateFolder(updateInstall),
        NeonSidekick.Updates.UpdateVersion.TryParse(SidekickApp.Version, out var updateRunning) ? updateRunning : default,
        NeonSidekick.Updates.UpdateKeys.Embedded,
        NeonSidekick.Updates.UpdateInstall.ExeName(Environment.ProcessPath));
#if UPDATE_SIM
    updateContext = updateSim.Apply(updateContext);
    updateSource = updateSim.SourceOrNull();
#endif
    var updateStart = NeonSidekick.Updates.UpdateStartup.Run(updateContext, updateInteractive, updateInteractive ? console.WriteLine : null);
    if (updateStart.StartAgain)
    {
        // A run with no screen says why it ended on stderr (2026-11-04, review P3-11), so stdout stays what a headless caller reads, and exit 2 isn't silent.
        if (!updateInteractive && updateStart.StartAgainLine is { } startAgainLine)
        {
            Console.Error.WriteLine(startAgainLine);
        }

        updateStart.Held?.Dispose();
        return 2;
    }

    updateKeptStart = updateStart;
    updateKept = updateContext;
    updateGuarded = NeonSidekick.Updates.UpdateInstall.Guarded(updateContext.Folder);
    updateExit = new NeonSidekick.Updates.UpdateExit(updateContext, updateStart.Held);
#if UPDATE_SIM
    if (updateSim.Check is not null)
    {
        // Plain stdout: this mode has no screen, and Spectre would wrap a long line at a piped console's width, where UpdateSim reads it.
        return await NeonSidekick.Updates.UpdateSimMode.RunAsync(updateSim, updateContext, updateStart, updateExit, Console.Out.WriteLine);
    }
#endif
}

string home = AppSettings.ResolveStorageDirectory(environment.Home);

// --import-settings <zip> (2026-11-13, plan parsed-yawning-papert): before the profile is resolved, so --profile may name a profile it adds.
// A refused zip ends the launch like a bad argument (exit 2), nothing written; one this home took at an earlier start is skipped with a line.
// The report is carried to the screen and shown after its first draw (the screen's clear would wipe a line printed now); headless and in a
// check it goes to stderr at once, keeping stdout for the caller. The review's fixes: the update step's interactive test reused (#61), the
// console echo off so the archive's log lines never reach stdout (#63, as the Mac's ImageIO step above), and a waiting line first (#108).
IReadOnlyList<NeonSidekick.Settings.SettingsReportLine> importNotices = [];
if (options.ImportSettings is { } importZip)
{
    if (updateInteractive)
    {
        console.WriteLine(NeonSidekick.App.SettingsTransferText.ImportingWait);
    }

    bool importEcho = DiagnosticLog.EchoToConsole;
    DiagnosticLog.EchoToConsole = false;
    NeonSidekick.Settings.SettingsTransferOutcome imported;
    try
    {
        imported = NeonSidekick.Settings.SettingsArchive.RunAtStart(home, importZip, NeonSidekick.Settings.ImportEnvironment.Live);
    }
    finally
    {
        DiagnosticLog.EchoToConsole = importEcho;
    }

    if (imported.Error is { } importError)
    {
        if (updateInteractive)
        {
            console.WriteLine(importError);
        }
        else
        {
            Console.Error.WriteLine(importError);
        }

        return 2;
    }

    if (updateInteractive)
    {
        importNotices = imported.Lines;
    }
    else
    {
        foreach (var importLine in imported.Lines)
        {
            Console.Error.WriteLine(importLine.Text);
        }
    }
}

// The profile for this launch (2026-09-26): --profile over NEONSIDEKICK_PROFILE over "neon" (SidekickOptions.LaunchProfile;
// every launch's default since 2026-10-16, the home's settings.json retired). A name that is not a profile ends the launch
// like a bad argument does, before anything is created under the home. What a start import added is said first (the review's #86: the
// queued report was lost, and a run again with the right name would add the zip twice).
string profile = options.LaunchProfile(environment.Profile);
if (!Profiles.Exists(home, profile))
{
    foreach (var importLine in importNotices)
    {
        console.WriteLine(importLine.Text);
    }

    console.WriteLine(AppSettings.UnknownProfileMessage(profile, Profiles.List(home)));
    return 2;
}

using var settings = new AppSettings(home, profile);

// This machine's id for the plan and audit locks (2026-10-30, review F41: a Mac's host name changes with the network, and its own lock then read
// as another machine's): <home>/machine-id, made once, set before anything reads OwnerLock.Me.
NeonSidekick.Files.OwnerLock.UseMachineId(NeonSidekick.Files.OwnerLock.ReadOrCreateMachineId(home));

// A Mac's UNC shares (2026-10-11): one set of mounts for the run, every UncAccess's, unmounted at every exit below and in
// OnClosing; what an app that is gone left mounted is swept off the start's path.
if (OperatingSystem.IsMacOS())
{
    var mounts = new NeonSidekick.Unc.ShareMounts(new NeonSidekick.Unc.MacMountSystem(), home, NeonSidekick.Unc.MacMountSystem.UserId);
    NeonSidekick.Unc.UncAccess.Mounts = mounts;
    _ = Task.Run(mounts.Sweep);
}

// A Mac's background command groups (2026-10-12, the crash watcher): recorded as they start, killed by the guard should the app die
// and by OnClosing at the exit signals; what an app that died with its guard left running is swept off the start's path.
if (OperatingSystem.IsMacOS())
{
    var groups = new NeonSidekick.Shell.ShellGroups(NeonSidekick.Shell.ShellRecords.FolderIn(home), NeonSidekick.EmbeddedLlm.LlamaGuard.DefaultExecutable());
    NeonSidekick.Shell.ShellGroups.Current = groups;
    _ = Task.Run(groups.Sweep);
}

// The DuckDB tools' spill folders (2026-10-25): a folder per process under the temp folder; those of processes that are gone are swept
// off the start's path (DuckDB deletes its own files as it closes, but not a crashed run's), and the exit waits for it (FinishSweep).
var spillSweep = Task.Run(() => NeonSidekick.DuckDb.DuckDbAccess.Sweep());

// A crash lands in crash.log beside the profiles, stack and all: the terminal window closes with
// the process, so the runtime's stderr print is never read, and --log carries no stack. The
// domain handler sees a throw on any thread (an audio pump, a pool continuation); the catch
// around the run below sees the main path and lets the console mode and the settings' flush
// happen on the way out. Neither handler may throw.
AppDomain.CurrentDomain.UnhandledException += (_, e) =>
{
    if (e.ExceptionObject is Exception ex)
    {
        CrashReport.LogCrash(CrashReport.Write(home, ex, DateTime.UtcNow), ex);
    }
};
TaskScheduler.UnobservedTaskException += (_, e) => DiagnosticLog.Error(CrashReport.Category, "Unobserved task exception", e.Exception);

// The app token: Ctrl+Break, and Ctrl+C wherever the console input is not the app's (headless,
// the check modes, a redirected console). It cancels the turn in flight and ends the loop, so
// settings are still flushed on the way out. On the interactive screen Ctrl+C is a key record
// (WindowsConsoleInput drops ENABLE_PROCESSED_INPUT, 2026-09-17) that the screen decides about.
// In headless mode a Console.ReadLine that is already waiting cannot be interrupted on
// Windows; the process leaves at the next line instead.
using var shutdown = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    try
    {
        shutdown.Cancel();
    }
    catch (ObjectDisposedException)
    {
        // The app is already on its way out (2026-10-07, the user's Mac run: Ctrl+C twice to quit mid-reply). The token is
        // disposed as Main returns, the handler stays registered until the process is gone, and once raw mode is put back the
        // terminal turns a late Ctrl+C into SIGINT: unhandled here, it aborted the exit (SIGABRT, crash.log). Nothing is left
        // to cancel.
    }
};

// The bottom pane needs to know where the cursor is; a console that cannot say (redirected
// stdout) gets the plain transcript. With a pane, the chat screen also reads the console's input
// buffer itself (keys and mouse clicks) and takes the mouse; the diagnostic modes and headless
// never do, and the original console mode is restored when the input is disposed, after the run.
var geometry = ScreenGeometry.ForConsole();
bool interactive = !options.Headless && !options.IsCheck;
using var windowsInput = interactive && geometry is not null ? WindowsConsoleInput.TryCreate() : null;
// macOS (2026-10-06, the macOS build): the termios reader. It owns stdin, so the cursor queries the geometry makes go through it
// from here on (Console.CursorTop on Unix reads its answer from stdin itself and resets the terminal's mode around the read);
// the one probe above ran before raw mode, when .NET's own query was still safe.
UnixConsoleInput? unixInput = null;
if (OperatingSystem.IsMacOS() && interactive && geometry is not null && windowsInput is null)
{
    unixInput = UnixConsoleInput.TryCreate();
    if (unixInput is { } reader)
    {
        reader.Frames = frames;
        geometry = reader.Geometry();
    }
}

using var unixInputScope = unixInput;

// The app's own windows on a Mac (2026-10-07, over AppKit): AppKit runs only on the process's main thread, this one, which the
// run below gives up to it (AppKitHost.Run) for the interactive screen and the smoke. Checked here, before the app is made,
// since the windows are offered to it only when this is the main thread and a window server is there (none over SSH).
bool appKit = OperatingSystem.IsMacOS() && (interactive || options.Smoke) && NeonSidekick.Viewer.AppKitHost.Enable();

// The clipboard: Win32's on Windows, the general pasteboard on macOS (pbcopy/pbpaste from 2026-10-06; NSPasteboard, pictures too, since 2026-10-07).
Func<string?> readClipboard = WindowsClipboard.TryReadText;
Func<string, bool> copyToClipboard = WindowsClipboard.TrySetText;
Func<byte[]?> readClipboardImage = WindowsClipboard.TryReadImage;
if (OperatingSystem.IsMacOS())
{
    readClipboard = MacClipboard.TryReadText;
    copyToClipboard = MacClipboard.TrySetText;
    readClipboardImage = MacClipboard.TryReadImage;
}
IAnsiConsoleInput? consoleInput = (IAnsiConsoleInput?)windowsInput ?? unixInput;
// The system's Recycle bin (later on 2026-10-15): Windows' shell, a Mac's Trash, none elsewhere.
var recycleBin = NeonSidekick.Files.RecycleBin.Platform();
// The file checkpoints' store (2026-10-28, the checkpoints plan): portable, the same line on both systems; held here for the exits' flush.
var checkpoints = new NeonSidekick.Files.CheckpointStore(TimeProvider.System);
// Tailscale Serve's rules for /webui's HTTPS tab (2026-10-31): one client for the process, asked over Tailscale's pipe only while its
// adapter is up (the detector's gate, read at each ask). Windows only: a Mac types the address into WebUI › HTTPS address.
Func<int, CancellationToken, Task<NeonSidekick.WebUi.TailscaleServeResult?>>? tailscaleServe = null;
Func<NeonSidekick.WebUi.TailscaleServeResult?, CancellationToken, Task<NeonSidekick.WebUi.TailscaleSetup>>? tailscaleSetup = null;   // and the Set up HTTPS tab's state (2026-12-23)
if (OperatingSystem.IsWindows())
{
    var serveClient = new NeonSidekick.WebUi.TailscaleServeClient();
    tailscaleServe = new NeonSidekick.WebUi.TailscaleServeDetector(NeonSidekick.WebUi.WebUiController.UpAdapters, serveClient.FindAsync, TimeProvider.System).FindAsync;
    tailscaleSetup = new NeonSidekick.WebUi.TailscaleSetupCheck(NeonSidekick.WebUi.TailscaleSetupCheck.Installed, serveClient.HttpsOnAsync).LookAsync;
}

// Headless's own streams (2026-11-21, feature ideas #42 and #43; picked by what each is since 2026-11-22, the review's #4 and #121):
// HeadlessStreams says which.
TextReader? headlessIn = options.Headless
    ? NeonSidekick.App.HeadlessStreams.Input(Console.IsInputRedirected, Console.OpenStandardInput, () => Console.In,
        OperatingSystem.IsWindows() ? () => Console.InputEncoding = System.Text.Encoding.Unicode : null)
    : null;
TextWriter? headlessErr = options.Headless ? NeonSidekick.App.HeadlessStreams.Error(Console.IsErrorRedirected, outputPinned, Console.OpenStandardError, () => Console.Error) : null;
// Shell isolation's Windows side (2026-11-30, the shell sandboxing plan's §4): one per process over the real AppContainer and ACL calls; none elsewhere.
var shellContainer = OperatingSystem.IsWindows() ? new NeonSidekick.Shell.ShellContainer(new NeonSidekick.Shell.WindowsShellContainerSystem(),
    new NeonSidekick.Shell.ShellContainerOptions { Firewall = new NeonSidekick.Shell.WindowsFirewallSystem(new NeonSidekick.Services.WindowsServiceSystem()), Elevated = new NeonSidekick.Shell.WindowsElevatedPowerShell() }) : null;
// Where every browser session's downloads go (2026-12-31, the user's ask): the loaded profile's folder, one object for the window and the screen.
var browserDownloads = new NeonSidekick.Web.BrowserDownloads(() => settings.ProfileDownloadsDirectory, TimeProvider.System);
var app = new SidekickApp(console, settings, environment, headlessInput: headlessIn, headlessError: headlessErr, headlessInputRedirected: options.Headless && Console.IsInputRedirected, geometry: geometry, input: consoleInput, clipboard: readClipboard, copyToClipboard: copyToClipboard, clipboardImage: readClipboardImage, setTitle: title => ConsoleTitle.TrySet(title), openViewer: NeonSidekick.Viewer.PictureWindow.IsAvailable ? NeonSidekick.Viewer.PictureWindow.Open : null, viewPicture: NeonSidekick.Viewer.PictureWindow.IsAvailable ? NeonSidekick.Viewer.PictureWindow.OpenAt : null, followViewer: NeonSidekick.Viewer.PictureWindow.IsAvailable ? NeonSidekick.Viewer.PictureWindow.Follow : null, printSpooler: OperatingSystem.IsWindows() ? new NeonSidekick.Printing.WindowsPrintSpooler() : OperatingSystem.IsMacOS() ? new NeonSidekick.Printing.MacPrintSpooler() : null, embeddedLlm: NeonSidekick.EmbeddedLlm.EmbeddedEndpoint.Offered ? hfToken => NeonSidekick.EmbeddedLlm.EmbeddedLlmService.Create(settings.EmbeddedModelsDirectory, settings.LlamaDirectory, hfToken) : null, perfSource: NeonSidekick.Perf.PerfSources.CreateDefault, frames: frames, camera: OperatingSystem.IsWindows() ? new NeonSidekick.Camera.MediaFoundationCameraSystem() : OperatingSystem.IsMacOSVersionAtLeast(14) ? new NeonSidekick.Camera.MacCameraSystem() : null, liveView: OperatingSystem.IsWindows() || NeonSidekick.Viewer.PictureWindow.IsAvailable ? NeonSidekick.Viewer.PictureWindow.ShowLive : null, showShot: NeonSidekick.Viewer.PictureWindow.IsAvailable ? picture => NeonSidekick.Viewer.PictureWindow.OpenAt(picture, activate: false) : null, openLogWindow: NeonSidekick.Viewer.LogWindow.IsAvailable && logBuffer is not null ? () => NeonSidekick.Viewer.LogWindow.Show(logBuffer) : null, openLogWindowBehind: NeonSidekick.Viewer.LogWindow.IsAvailable && logBuffer is not null ? () => NeonSidekick.Viewer.LogWindow.Show(logBuffer, activate: false) : null, openViewerBehind: NeonSidekick.Viewer.PictureWindow.IsAvailable ? folder => NeonSidekick.Viewer.PictureWindow.Open(folder, activate: false) : null, openProcessWindow: NeonSidekick.Viewer.ProcessWindow.IsAvailable ? NeonSidekick.Viewer.ProcessWindow.Show : null, openDockerLogWindow: NeonSidekick.Viewer.DockerLogWindow.IsAvailable ? NeonSidekick.Viewer.DockerLogWindow.Show : null, closeDockerLogWindow: NeonSidekick.Viewer.DockerLogWindow.IsAvailable ? NeonSidekick.Viewer.DockerLogWindow.Close : null,closeLogWindow: NeonSidekick.Viewer.LogWindow.IsAvailable && logBuffer is not null ? NeonSidekick.Viewer.LogWindow.Close : null, closeViewer: NeonSidekick.Viewer.PictureWindow.IsAvailable ? NeonSidekick.Viewer.PictureWindow.CloseViewer : null, screenSystem: OperatingSystem.IsWindows() ? new NeonSidekick.Screen.WindowsScreenSystem() : OperatingSystem.IsMacOSVersionAtLeast(14) ? new NeonSidekick.Screen.MacScreenSystem() : null, hotkeyProbe: OperatingSystem.IsWindows() ? new NeonSidekick.Hotkeys.WindowsHotkeyProbe() : OperatingSystem.IsMacOS() ? new NeonSidekick.Hotkeys.MacHotkeyProbe(environment.TerminalProgram, environment.ItermProfile) : null, shortcutWriter: OperatingSystem.IsWindows() ? new NeonSidekick.Shortcuts.WindowsShortcutWriter() : OperatingSystem.IsMacOS() ? new NeonSidekick.Shortcuts.MacShortcutWriter() : null, openThumbs: NeonSidekick.Viewer.ThumbsWindow.IsAvailable ? NeonSidekick.Viewer.ThumbsWindow.Open : null, followThumbs: NeonSidekick.Viewer.ThumbsWindow.IsAvailable ? NeonSidekick.Viewer.ThumbsWindow.Follow : null, closeThumbs: NeonSidekick.Viewer.ThumbsWindow.IsAvailable ? NeonSidekick.Viewer.ThumbsWindow.Close : null, closeWindows: CloseAppWindows, waitLiveClosed: NeonSidekick.Viewer.PictureWindow.IsAvailable ? NeonSidekick.Viewer.PictureWindow.WaitLiveClosed : null, showInViewer: NeonSidekick.Viewer.PictureWindow.IsAvailable ? NeonSidekick.Viewer.PictureWindow.ShowQuietly : null, moveViewer: NeonSidekick.Viewer.PictureWindow.IsAvailable ? NeonSidekick.Viewer.PictureWindow.MoveOpen : null, videoPlayer: OperatingSystem.IsWindows() ? NeonSidekick.Viewer.VideoWindow.Player : OperatingSystem.IsMacOSVersionAtLeast(14) && NeonSidekick.Viewer.MacVideoWindows.IsAvailable ? NeonSidekick.Viewer.MacVideoWindows.Player : null, browserDownloads: browserDownloads, browserWindow: OperatingSystem.IsWindows() ? NeonSidekick.Viewer.BrowserWindow.Window : OperatingSystem.IsMacOSVersionAtLeast(14) && NeonSidekick.Viewer.MacBrowserWindows.IsAvailable ? NeonSidekick.Viewer.MacBrowserWindows.Window : null, webUiHost: backend => new NeonSidekick.WebUi.WebUiHost(backend, settings.StorageDirectory), tailscaleServe: tailscaleServe, tailscaleSetup: tailscaleSetup, eventLogSystem: OperatingSystem.IsWindows() ? new NeonSidekick.EventLog.WindowsEventLogSystem() : null, unifiedLog: OperatingSystem.IsMacOS() ? new NeonSidekick.EventLog.MacUnifiedLog() : null, recycleBin: recycleBin, checkpoints: checkpoints, pinger: OperatingSystem.IsWindows() ? new NeonSidekick.Network.WindowsPinger() : new NeonSidekick.Network.IcmpSocketPinger(), serviceSystem: OperatingSystem.IsWindows() ? new NeonSidekick.Services.WindowsServiceSystem() : null, taskSystem: OperatingSystem.IsWindows() ? new NeonSidekick.Tasks.WindowsTaskSystem() : null, directorySystem: OperatingSystem.IsWindows() ? new NeonSidekick.ActiveDirectory.WindowsDirectorySystem() : OperatingSystem.IsMacOS() ? new NeonSidekick.ActiveDirectory.Ldap.ManagedDirectorySystem() : null, monitorSystem: OperatingSystem.IsWindows() ? new NeonSidekick.Monitors.WindowsMonitorSystem() : null, midiSystem: OperatingSystem.IsWindows() ? new NeonSidekick.Midi.WindowsMidiSystem() : OperatingSystem.IsMacOS() ? new NeonSidekick.Midi.MacMidiSystem() : null, headlessNarrow: NeonSidekick.UI.TextCells.NarrowOnMainScreen(environment.TerminalProgram) && !Console.IsOutputRedirected, installFolder: updateGuarded, updater: updateKept is { } keptContext ? () => new NeonSidekick.Updates.AppUpdater(keptContext, updateKeptStart, source: updateSource) : null, shellContainer: shellContainer);
app.StartNotices = importNotices;   // --import-settings' report, shown after the screen's first draw (2026-11-13)

System.Diagnostics.Stopwatch? closeStarted = null;   // when the window's close began, for what's left of its deadline (2026-11-04, review P1-3)

// The console window closed by its X button (2026-10-02, the user's report: Docker containers stop on exit never ran then).
// SIGHUP is CTRL_CLOSE_EVENT on Windows (a hangup elsewhere): no finally of the run's runs after it, so the handler does the
// exit's work itself, on the console's control thread. On Windows (2026-10-24, the leftover process) it then ends the process
// itself through ProcessEnd: returning let the default handler call ExitProcess, whose DLL detaches can hang for good, and the
// 5 s kill Windows promises after the close is the classic console's, unconfirmed under ConPTY. The work runs on a thread of its
// own under CloseDeadline, so a stall in it ends no later. Elsewhere it returns as before. Ctrl+C, Ctrl+Break and /exit take
// the usual way out.
void OnClosing(System.Runtime.InteropServices.PosixSignalContext context)
{
    closeStarted = System.Diagnostics.Stopwatch.StartNew();
    if (OperatingSystem.IsWindows())
    {
        DiagnosticLog.Info(ChatScreen.AppCategory, SidekickApp.WindowClosedLogLine);
        var work = new Thread(CloseWork) { IsBackground = true, Name = "Window close" };
        work.Start();
        work.Join(SidekickApp.CloseDeadline);
        logSink?.Dispose();   // "--- log closed ---"; a line another thread logs after this is dropped
        ProcessEnd.Now(ProcessEnd.ControlCExit);
        return;   // only if the call failed: the default handler ends it as before
    }

    try
    {
        CloseWork();
    }
    finally
    {
        // A kill or Activity Monitor's Quit leaves the terminal open (2026-11-06, the self-update Mac pass): the default action ends the
        // process right after this returns, with no finally of the run's and no Dispose, so the shell got the app's last frame, raw mode
        // and a reporting mouse. Last, after the swap. Not on SIGHUP: the window is gone, whether or not a write has found that out yet.
        if (OperatingSystem.IsMacOS() && context.Signal != System.Runtime.InteropServices.PosixSignal.SIGHUP)
        {
            GiveBackTerminal();
        }
    }
}

// The pane's end, then the reader's (the run's own order: the screen's teardown, then Program's using), on a thread of its own: a
// draw holding the pane's lock can't stall the end past a second. Settle flushes a frame still held, or the leave dies with the process.
void GiveBackTerminal()
{
    if (frames.Gone)
    {
        return;
    }

    var giving = new Thread(() =>
    {
        try
        {
            app.GiveBackTerminal();
            frames.Settle();
            // The terminal's own title back here too (2026-12-08, review #31): a crash or a signal ends the process before the normal exit's.
            ConsoleTitle.Restore();
            unixInput?.Restore();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DiagnosticLog.Warn(ChatScreen.AppCategory, "Giving the terminal back: " + ex.Message);
        }
    })
    { IsBackground = true, Name = "Terminal back" };
    giving.Start();
    if (!giving.Join(TimeSpan.FromSeconds(1)))
    {
        DiagnosticLog.Warn(ChatScreen.AppCategory, SidekickApp.TerminalBackLateLogLine);
    }
}

// /window reset (2026-12-20, the user's ask): each of the app's own windows closed with its own Close, which waits briefly for it to write its
// place, and how many were open. The Browser window (closed as the user's close does) and the camera's live window go through the screen's seams.
static int CloseAppWindows()
{
    int closed = 0;
    closed += NeonSidekick.Viewer.PictureWindow.IsAvailable && NeonSidekick.Viewer.PictureWindow.CloseViewer() ? 1 : 0;
    closed += NeonSidekick.Viewer.ThumbsWindow.IsAvailable && NeonSidekick.Viewer.ThumbsWindow.Close() ? 1 : 0;
    closed += NeonSidekick.Viewer.LogWindow.IsAvailable && NeonSidekick.Viewer.LogWindow.Close() ? 1 : 0;
    closed += NeonSidekick.Viewer.ProcessWindow.IsAvailable && NeonSidekick.Viewer.ProcessWindow.Close() ? 1 : 0;
    closed += NeonSidekick.Viewer.DockerLogWindow.IsAvailable && NeonSidekick.Viewer.DockerLogWindow.Close() ? 1 : 0;
    if (OperatingSystem.IsWindows())
    {
        closed += NeonSidekick.Viewer.VideoWindow.Close() ? 1 : 0;
    }
    else if (OperatingSystem.IsMacOSVersionAtLeast(14) && NeonSidekick.Viewer.MacVideoWindows.IsAvailable)
    {
        closed += NeonSidekick.Viewer.MacVideoWindows.Close() ? 1 : 0;
    }

    return closed;
}

void CloseWork()
{
    app.ConsoleClosing();
    // A turn's checkpoint still committing gets about 2 s (2026-10-28); one left is the "crash mid-turn" case, logged.
    if (!checkpoints.FlushPending(TimeSpan.FromSeconds(2)))
    {
        DiagnosticLog.Warn(NeonSidekick.Files.CheckpointStore.Category, "A file checkpoint was still being kept at the close; that turn can't be undone.");
    }

    NeonSidekick.Unc.UncAccess.Mounts?.UnmountAll();
    if (OperatingSystem.IsMacOS())
    {
        // No finally runs after these signals, so the registries are never disposed: the background command groups go here.
        NeonSidekick.Shell.ShellGroups.Current?.KillTracked();
    }

    // The debounced save the normal exit flushes below, as the quarter-second rule asks. A failure must not throw here.
    try
    {
        settings.FlushAsync().GetAwaiter().GetResult();
    }
    catch (Exception ex)
    {
        DiagnosticLog.Warn(AppSettings.Category, "Settings flush on window close: " + ex.Message);
    }

    // Last, in what's left of the deadline less a margin for the moves (2026-11-04, reviews P1-3, P6-3): a flat 4 s from here could start the swap with no time left, and the kill would land mid-move. A window close can't show anything, so a failure is reported at next start.
    // On a Mac this path also runs on kill and Activity Monitor's Quit, where no deadline kills it: the deadline's length limits only the recheck, with nothing taken off (review P14-6), and the moves run to their end.
    // Not on a logout under Terminal.app (2026-11-06, the Mac pass): the terminal closed first, so the app took the exit's own way, on end of input.
    if (updateInteractive)
    {
        updateExit?.Run(null, NeonSidekick.Updates.UpdateExit.CloseBudget(SidekickApp.CloseDeadline, closeStarted?.Elapsed ?? TimeSpan.Zero, OperatingSystem.IsWindows()));
    }
}

using var closing = System.Runtime.InteropServices.PosixSignalRegistration.Create(System.Runtime.InteropServices.PosixSignal.SIGHUP, OnClosing);

// On a Mac (2026-10-07, the embedded LLM there) a SIGTERM or SIGQUIT — `kill`, a logout, Activity Monitor's Quit — ends the
// process with no ProcessExit and no finally (measured that day on .NET 10), so it takes the window close's way out too:
// the embedded servers killed, the settings flushed. Windows keeps its own (its console has no such signals to send).
using var terminating = OperatingSystem.IsMacOS() ? System.Runtime.InteropServices.PosixSignalRegistration.Create(System.Runtime.InteropServices.PosixSignal.SIGTERM, OnClosing) : null;
using var quitting = OperatingSystem.IsMacOS() ? System.Runtime.InteropServices.PosixSignalRegistration.Create(System.Runtime.InteropServices.PosixSignal.SIGQUIT, OnClosing) : null;

// The Themed external windows switch (later on 2026-09-27 for the viewer; every window of ours since 2026-10-03), read from the effective settings on the window's thread.
NeonSidekick.Viewer.PictureWindow.Themed = () => app.EffectiveSettings.ThemedExternalWindows;
// The viewer's keys highlight the same picture in the strip (2026-09-28), and in the thumbnail browser (2026-10-04).
NeonSidekick.Viewer.PictureWindow.Browsed = app.ViewerBrowsed;
// The thumbnail browser's picks move the viewer and the strip; the picture menu's edits read the effective settings, and its
// attach, print and lines go to the chat (2026-10-04).
NeonSidekick.Viewer.ThumbsWindow.Picked = app.ThumbsPicked;
// The pictures' deletes follow File › Delete to Recycle bin (later on 2026-10-15), read at each delete.
NeonSidekick.Viewer.PictureDeletes.Bin = recycleBin;
NeonSidekick.Viewer.PictureDeletes.ToRecycleBin = () => app.EffectiveSettings.FileDeletesToRecycleBin;
NeonSidekick.Viewer.PictureMenu.Settings = () => NeonSidekick.Images.PictureEditSettings.From(app.EffectiveSettings);
NeonSidekick.Viewer.PictureMenu.Attach = app.AttachPicture;
NeonSidekick.Viewer.PictureMenu.Print = app.PrintPicture;
NeonSidekick.Viewer.PictureMenu.ComfyOffered = () => app.PictureComfyOffered;
NeonSidekick.Viewer.PictureMenu.ComfyInput = app.ComfyInputPicture;
NeonSidekick.Viewer.PictureMenu.Reported = app.PictureReported;
NeonSidekick.Viewer.PictureMenu.IsPrivate = app.PictureIsPrivate;
NeonSidekick.Viewer.PictureMenu.Created = app.PictureCreated;
NeonSidekick.Viewer.PictureMenu.SplashFolder = () => app.PictureSplashFolder;   // Add to the splash images (2026-11-23), both systems
NeonSidekick.Viewer.PictureMenu.RobotSplash = () => app.PictureRobotSplash;
NeonSidekick.Viewer.PictureMenu.FavoritesProfile = () => app.FavoritesProfileDirectory;   // the picture favorites (2026-11-29), both systems
if (NeonSidekick.Viewer.PictureWindow.IsAvailable)
{
    NeonSidekick.App.ChatScreen.FavoritesViewer = NeonSidekick.Viewer.PictureWindow.OpenSet;   // /favorites view|show (2026-11-29, phase 4b)
    NeonSidekick.App.ChatScreen.PicturesViewer = NeonSidekick.Viewer.PictureWindow.OpenFolderQuietly;   // a picture folder's pane (2026-12-19)
    NeonSidekick.App.ChatScreen.FavoritesViewerQuietly = NeonSidekick.Viewer.PictureWindow.OpenPicked;   // one favorite from /favorites' pane, a show stopped (2026-12-20)
}

if (NeonSidekick.Viewer.ThumbsWindow.IsAvailable)
{
    NeonSidekick.App.ChatScreen.FavoritesThumbs = NeonSidekick.Viewer.ThumbsWindow.OpenSet;   // /favorites thumbs
    NeonSidekick.App.ChatScreen.FavoritesThumbsQuietly = (folder, select) => NeonSidekick.Viewer.ThumbsWindow.Open(folder, select, activate: false);   // one favorite, from its pane
}

if (OperatingSystem.IsWindows() || (OperatingSystem.IsMacOS() && NeonSidekick.Viewer.AppKitHost.IsEnabled))
{
    NeonSidekick.App.ChatScreen.FavoritesReveal = NeonSidekick.Viewer.PictureMenu.ShowInFolderAsync;   // the panes' Show in Explorer, or Finder (2026-12-20)
}

if (NeonSidekick.Viewer.PictureWindow.IsAvailable || NeonSidekick.Viewer.ThumbsWindow.IsAvailable)
{
    NeonSidekick.App.ChatScreen.FavoritesCloseSets = () => NeonSidekick.Viewer.PictureWindow.CloseSet() | NeonSidekick.Viewer.ThumbsWindow.CloseSet();   // a profile switch (G30)
    NeonSidekick.App.ChatScreen.FavoritesMoveSet = NeonSidekick.Viewer.PictureWindow.MoveOpenSet;   // a pick in the thumbnails on a set (review #35)
    NeonSidekick.App.ChatScreen.FavoritesSetRenamed = (from, to) =>
    {
        NeonSidekick.Viewer.PictureWindow.SetRenamed(from, to);   // a rename or delete in the pane (review #41)
        NeonSidekick.Viewer.ThumbsWindow.SetRenamed(from, to);
    };
}
NeonSidekick.Viewer.PictureDeletes.Protected = NeonSidekick.Viewer.PictureMenu.Protects;   // the delete backstop: a favorite is unmarked first (and none while unsure)
NeonSidekick.Favorites.PictureFavorites.Changed += _ =>
{
    // Any thread: each posts to its window's own thread (the ★ in titles and captions).
    if (NeonSidekick.Viewer.PictureWindow.IsAvailable)
    {
        NeonSidekick.Viewer.PictureWindow.FavoritesChanged();
    }

    if (NeonSidekick.Viewer.ThumbsWindow.IsAvailable)
    {
        NeonSidekick.Viewer.ThumbsWindow.FavoritesChanged();
    }
};
// The Browser window's address box searches words with the Web search method in force, and its home button and a bare /browser
// go to Web › Browser home page (2026-10-13, the navigation bar), both read from the effective settings when used.
if (OperatingSystem.IsWindows())
{
    NeonSidekick.Viewer.BrowserWindow.SearchUrl = words => NeonSidekick.Viewer.BrowserAddress.SearchUrl(app.EffectiveSettings, words);
    NeonSidekick.Viewer.BrowserWindow.HomePage = () => app.EffectiveSettings.WebBrowserHomePage;
    NeonSidekick.Viewer.BrowserWindow.Privacy = () => NeonSidekick.Viewer.BrowserPrivacy.Resolve(app.EffectiveSettings);   // Web › Browser privacy, read when it acts
}

// The app's own windows hand back what they have no use for (2026-10-03): TAB brings the terminal forward, found now, while
// it is still the window in front, and a Ctrl or Alt chord is queued on the console input as though typed there.
// On a Mac (2026-10-07) the terminal app is found from this process's parents and TERM_PROGRAM, and a chord goes to the termios reader.
NeonSidekick.Viewer.TerminalHandoff.Remember(environment.TerminalProgram);
NeonSidekick.Viewer.TerminalHandoff.Passed = windowsInput is not null ? windowsInput.Inject : OperatingSystem.IsMacOS() && unixInput is not null ? unixInput.Inject : null;
// The viewer opens where it last closed (2026-09-28): the profile keeps the corner, written only when it moved, so a close
// in place logs no change. On the viewer's thread; Update is locked and nothing listens to Changed.
NeonSidekick.Viewer.PictureWindow.Position = () => settings.Current is { ViewerLeft: int x, ViewerTop: int y } ? (x, y) : null;
NeonSidekick.Viewer.PictureWindow.Placed = (x, y) =>
{
    if (settings.Current is not { ViewerLeft: int left, ViewerTop: int top } || left != x || top != y)
    {
        settings.Update(d =>
        {
            d.ViewerLeft = x;
            d.ViewerTop = y;
        });
    }
};
// The camera's live window keeps a place of its own (2026-10-02), the viewer's pair's twin.
NeonSidekick.Viewer.PictureWindow.LivePosition = () => settings.Current is { CameraWindowLeft: int x, CameraWindowTop: int y } ? (x, y) : null;
NeonSidekick.Viewer.PictureWindow.LivePlaced = (x, y) =>
{
    if (settings.Current is not { CameraWindowLeft: int left, CameraWindowTop: int top } || left != x || top != y)
    {
        settings.Update(d =>
        {
            d.CameraWindowLeft = x;
            d.CameraWindowTop = y;
        });
    }
};
// The log window keeps a place of its own too (2026-10-02).
NeonSidekick.Viewer.LogWindow.Position = () => settings.Current is { LogWindowLeft: int x, LogWindowTop: int y } ? (x, y) : null;
NeonSidekick.Viewer.LogWindow.Placed = (x, y) =>
{
    if (settings.Current is not { LogWindowLeft: int left, LogWindowTop: int top } || left != x || top != y)
    {
        settings.Update(d =>
        {
            d.LogWindowLeft = x;
            d.LogWindowTop = y;
        });
    }
};
// The process window keeps a place of its own too (2026-10-05), whichever process it shows.
NeonSidekick.Viewer.ProcessWindow.Position = () => settings.Current is { ProcessWindowLeft: int x, ProcessWindowTop: int y } ? (x, y) : null;
NeonSidekick.Viewer.ProcessWindow.Placed = (x, y) =>
{
    if (settings.Current is not { ProcessWindowLeft: int left, ProcessWindowTop: int top } || left != x || top != y)
    {
        settings.Update(d =>
        {
            d.ProcessWindowLeft = x;
            d.ProcessWindowTop = y;
        });
    }
};
// The Docker log window keeps a place of its own too (2026-10-23), whichever container it shows.
NeonSidekick.Viewer.DockerLogWindow.Position = () => settings.Current is { DockerLogWindowLeft: int x, DockerLogWindowTop: int y } ? (x, y) : null;
NeonSidekick.Viewer.DockerLogWindow.Placed = (x, y) =>
{
    if (settings.Current is not { DockerLogWindowLeft: int left, DockerLogWindowTop: int top } || left != x || top != y)
    {
        settings.Update(d =>
        {
            d.DockerLogWindowLeft = x;
            d.DockerLogWindowTop = y;
        });
    }
};
// The thumbnail browser keeps a place of its own too (2026-10-04).
NeonSidekick.Viewer.ThumbsWindow.Position = () => settings.Current is { ThumbsWindowLeft: int x, ThumbsWindowTop: int y } ? (x, y) : null;
NeonSidekick.Viewer.ThumbsWindow.Placed = (x, y) =>
{
    if (settings.Current is not { ThumbsWindowLeft: int left, ThumbsWindowTop: int top } || left != x || top != y)
    {
        settings.Update(d =>
        {
            d.ThumbsWindowLeft = x;
            d.ThumbsWindowTop = y;
        });
    }
};
// The video window (2026-10-05) keeps a place of its own too, and its WebView2 profile and page under the home.
if (OperatingSystem.IsWindows())
{
    NeonSidekick.Viewer.VideoWindow.Home = home;
    // Its links go where YouTube › Open links in says (2026-10-16): the window's own default, read before it is replaced, is the fallback.
    var videoDefaultBrowser = NeonSidekick.Viewer.VideoWindow.OpenLink;
    NeonSidekick.Viewer.VideoWindow.OpenLink = url => app.OpenVideoLink(url, videoDefaultBrowser);
    NeonSidekick.Viewer.VideoWindow.Position = () => settings.Current is { VideoWindowLeft: int x, VideoWindowTop: int y } ? (x, y) : null;
    NeonSidekick.Viewer.VideoWindow.Placed = (x, y) =>
    {
        if (settings.Current is not { VideoWindowLeft: int left, VideoWindowTop: int top } || left != x || top != y)
        {
            settings.Update(d =>
            {
                d.VideoWindowLeft = x;
                d.VideoWindowTop = y;
            });
        }
    };

    // The Browser window (2026-10-13, the bot checks) likewise: a place of its own, its WebView2 profile under the home.
    NeonSidekick.Viewer.BrowserWindow.Downloads = browserDownloads;
    NeonSidekick.Viewer.BrowserWindow.ProfileDirectory = () => settings.ProfileDirectory;   // the loaded profile's own browser (later on 2026-10-13)
    NeonSidekick.Viewer.BrowserWindow.Position = () => settings.Current is { BrowserWindowLeft: int x, BrowserWindowTop: int y } ? (x, y) : null;
    NeonSidekick.Viewer.BrowserWindow.Placed = (x, y) =>
    {
        if (settings.Current is not { BrowserWindowLeft: int left, BrowserWindowTop: int top } || left != x || top != y)
        {
            settings.Update(d =>
            {
                d.BrowserWindowLeft = x;
                d.BrowserWindowTop = y;
            });
        }
    };
}

// On a Mac (2026-10-07) the video window keeps the same place, and its WebKit data store is named for the home
// (WebKitPage.StoreId; WebKit keeps it under ~/Library/WebKit/NeonSidekick/WebsiteDataStore/).
if (OperatingSystem.IsMacOSVersionAtLeast(14) && appKit)
{
    NeonSidekick.Viewer.MacVideoWindows.Home = home;
    // Its links likewise (2026-10-16), the WebKit opener the fallback, posted to the AppKit thread when a pool thread falls back.
    var macDefaultBrowser = NeonSidekick.Viewer.MacVideoWindows.OpenLink;
    NeonSidekick.Viewer.MacVideoWindows.OpenLink = url => app.OpenVideoLink(url, link =>
    {
        if (OperatingSystem.IsMacOS())
        {
            NeonSidekick.Viewer.AppKitHost.Post(() => macDefaultBrowser(link));
        }
    });
    // The Browser window (2026-10-18, the Mac Browser plan) likewise: Windows' place and settings, the loaded profile's own WebKit store.
    NeonSidekick.App.BrowserCommand.WindowHere = () => OperatingSystem.IsMacOSVersionAtLeast(14) && NeonSidekick.Viewer.MacBrowserWindows.IsAvailable;
    NeonSidekick.Viewer.MacBrowserWindows.Downloads = browserDownloads;
    NeonSidekick.Viewer.MacBrowserWindows.ProfileDirectory = () => settings.ProfileDirectory;
    NeonSidekick.Viewer.MacBrowserWindows.SearchUrl = words => NeonSidekick.Viewer.BrowserAddress.SearchUrl(app.EffectiveSettings, words);
    NeonSidekick.Viewer.MacBrowserWindows.HomePage = () => app.EffectiveSettings.WebBrowserHomePage;
    NeonSidekick.Viewer.MacBrowserWindows.Privacy = () => NeonSidekick.Viewer.BrowserPrivacy.Resolve(app.EffectiveSettings);
    NeonSidekick.Viewer.MacBrowserWindows.Position = () => settings.Current is { BrowserWindowLeft: int bx, BrowserWindowTop: int by } ? (bx, by) : null;
    NeonSidekick.Viewer.MacBrowserWindows.Placed = (x, y) =>
    {
        if (settings.Current is not { BrowserWindowLeft: int left, BrowserWindowTop: int top } || left != x || top != y)
        {
            settings.Update(d =>
            {
                d.BrowserWindowLeft = x;
                d.BrowserWindowTop = y;
            });
        }
    };
    NeonSidekick.Viewer.MacVideoWindows.Position = () => settings.Current is { VideoWindowLeft: int x, VideoWindowTop: int y } ? (x, y) : null;
    NeonSidekick.Viewer.MacVideoWindows.Placed = (x, y) =>
    {
        if (settings.Current is not { VideoWindowLeft: int left, VideoWindowTop: int top } || left != x || top != y)
        {
            settings.Update(d =>
            {
                d.VideoWindowLeft = x;
                d.VideoWindowTop = y;
            });
        }
    };
}

// AppKit's own quit (a logout, an Apple event) ends the app as Ctrl+C would, never by AppKit's exit() past the flush below.
if (OperatingSystem.IsMacOS() && appKit)
{
    NeonSidekick.Viewer.AppKitHost.QuitRequested = () =>
    {
        try
        {
            shutdown.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Already on the way out.
        }
    };
}

int exitCode;
try
{
    // On a Mac with windows (2026-10-07) the run goes to the pool and this thread runs AppKit's loop until it ends; the windows
    // still open are closed at its end, and everything below runs here as before.
    exitCode = OperatingSystem.IsMacOS() && appKit
        ? NeonSidekick.Viewer.AppKitHost.Run(() => app.RunAsync(options, shutdown.Token))
        : await app.RunAsync(options, shutdown.Token).ConfigureAwait(false);
}
catch (Exception ex) when (ex is not OperationCanceledException)
{
    string? crashPath = CrashReport.Write(home, ex, DateTime.UtcNow);
    // The --log line without its console echo: the notice below is the one line the user sees.
    bool echo = DiagnosticLog.EchoToConsole;
    DiagnosticLog.EchoToConsole = false;
    CrashReport.LogCrash(crashPath, ex);
    DiagnosticLog.EchoToConsole = echo;
    console.WriteLine(CrashReport.Notice(crashPath, ex));
    exitCode = 1;
}

// A turn's checkpoint still committing is waited for briefly (2026-10-28, the checkpoints plan) before the process ends.
if (!checkpoints.FlushPending(TimeSpan.FromSeconds(2)))
{
    DiagnosticLog.Warn(NeonSidekick.Files.CheckpointStore.Category, "A file checkpoint was still being kept at the exit; that turn can't be undone.");
}

// A private conversation's checkpoints whose store was busy at its end are pruned now (2026-11-26, the review's #31).
checkpoints.PruneOwed();

// The picture viewer (2026-09-27) and the log window (2026-10-02) close with the app; their threads are background ones,
// this is the tidy way (and the log window remembers its place).
NeonSidekick.Viewer.PictureWindow.CloseAll();
NeonSidekick.Viewer.LogWindow.Close();
NeonSidekick.Viewer.ProcessWindow.Close();
NeonSidekick.Viewer.DockerLogWindow.Close();   // the screen closes it first (2026-10-23); this is the backstop
NeonSidekick.Viewer.ThumbsWindow.Close();
if (OperatingSystem.IsWindows())
{
    NeonSidekick.Viewer.VideoWindow.Close();
    NeonSidekick.Viewer.BrowserWindow.Close();
}
else if (OperatingSystem.IsMacOSVersionAtLeast(14) && appKit)
{
    NeonSidekick.Viewer.MacBrowserWindows.Close();   // a backstop: the AppKit host's end closed it while its loop still ran
}

// The PDFs /view staged go with the run, the window closed (2026-10-20, review: a copy whose visit's own clear never ran stayed in
// %TEMP% until another run's Sweep).
NeonSidekick.Viewer.PdfView.Clear();

// A Mac's share mounts (2026-10-11) go with the run: none is left in /Volumes (one NetFS is still making as the process ends aside).
NeonSidekick.Unc.UncAccess.Mounts?.UnmountAll();

// What a foreground command left running ends with the app (2026-10-22, review F1/F2, the fix plan's D9): on Windows its kept
// kill-on-close job closes with the process; a Mac's groups are killed here, as the exit signals kill them.
if (OperatingSystem.IsMacOS())
{
    NeonSidekick.Shell.ShellGroups.Current?.KillTracked();
}

// The start's spill sweep ends before the process does (2026-10-25, the Mac pass: a run that ended at once cut it mid-delete).
NeonSidekick.DuckDb.DuckDbAccess.FinishSweep(spillSweep);

// A change made in the last quarter-second before quitting must not be lost to the debounce.
await settings.FlushAsync().ConfigureAwait(false);

// ONNX Runtime 1.22 aborts the process at exit on macOS while its environment lives ("mutex lock failed: Invalid argument"
// from its static destructors, exit code 134; the first Mac smoke, 2026-10-06, after kokoro:ort made one): released here, last,
// only when something made one (Speech/OnnxRuntimeExit, which names the destructor; the test assembly calls it too since 2026-12-18).
NeonSidekick.Speech.OnnxRuntimeExit.Release();

// The update installs here (2026-11-04, self-update): the interactive app's way out, after a caught crash too, with the log still open, and before the Windows-only end below, so a Mac runs it as well. It never changes the exit code.
if (updateInteractive)
{
    updateExit?.Run(console.WriteLine, terminalGone: () => frames.Gone);   // a closed Terminal's exit can get here first, and a line to it reaches nobody (review P19-2)

    // The To carry on: lines (2026-11-30, the user's ask), last of all: the raw writer, not Spectre's WriteLine, so a narrow window wraps the
    // command as the terminal wraps it and a triple-click still copies it whole.
    if (!frames.Gone)
    {
        foreach (string line in app.ExitLines)
        {
            console.Profile.Out.Writer.WriteLine(line);
        }
    }
}

// The terminal's title as the app found it (2026-12-08, review fix #85): Sessions › Tab title names the conversation, which must not stay on the
// tab once the app is gone. Before ProcessEnd on Windows; a closed window has no title to put back.
if (!frames.Gone)
{
    ConsoleTitle.Restore();
}

// Windows ends here by ProcessEnd (2026-10-24, the leftover process; see OnClosing and ProcessEnd): what the using declarations
// would dispose as Main returns goes first, in their reverse order — the console's input mode back for the shell the app was
// started from, the log's last line written last — and stdout's held frames go out, so headless and smoke output is whole.
// The signal registrations stay: one of them may be running this exit. The exit code is kept for scripts and the smoke.
if (OperatingSystem.IsWindows())
{
    windowsInput?.Dispose();
    shutdown.Dispose();
    settings.Dispose();
    logBuffer?.Dispose();
    logSink?.Dispose();
    frames.Settle();
    ProcessEnd.Now(unchecked((uint)exitCode));
}

return exitCode;

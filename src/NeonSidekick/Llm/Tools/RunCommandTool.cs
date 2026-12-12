using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Diagnostics;
using NeonSidekick.Files;
using NeonSidekick.Settings;
using NeonSidekick.Shell;

namespace NeonSidekick.Llm.Tools;

/// <summary>
/// <c>run_command(command, shell?, workdir?, timeout?, background?, notify?)</c> (2026-09-21): a command
/// line in a shell on the user's machine, its exit code and output back as one text
/// (<see cref="ShellText.Result"/>) — or, with <c>background</c> (or a <c>timeout</c> over the
/// foreground cap, which promotes the call rather than refusing it), started under the
/// <see cref="ProcessRegistry"/> and answered at once with its id for the <c>process</c> tool; with
/// <c>notify</c> the user sees an alert when it exits and the model a seeded poll at its next turn, unless the model already read the ending
/// (<see cref="ProcessRegistry.Seen"/>, 2026-12-07). It starts in the working directory (or a folder under it —
/// <c>workdir</c> goes through the sandbox's judge) but is not confined to it: the sandbox is where
/// a command begins, and the guard is the gate (<see cref="CommandGate"/>) — under the default
/// policy the user approves a command whose prefixes are not on the allow list before it runs,
/// and a denial is an <c>Error:</c> sentence the model is told not to work around. Since 2026-09-22
/// the police stands before the gate (<see cref="PathPolice"/>, the setting <c>Shell
/// police</c>, on by default): a line whose text names a path outside the working directory is refused
/// with <see cref="ShellText.OutsidePath"/> and never put to the pane; since 2026-09-26 a line a native tool offered
/// that turn covers (<see cref="NativeRedirect"/>, the setting <c>Shell › Prefer native tools</c>) is sent back to that tool
/// once a turn, the pane not asked either — lexical, the text and not what
/// runs — and the description says the command stays under the working directory (off, it says only
/// where the command starts). The shell is the
/// argument's, else the setting <c>Shell default</c>; the <c>shell</c> enum the model sees is the
/// shells actually installed (<see cref="Interpreters.AvailableShells"/>), rebuilt when that set or
/// the default changes (the <see cref="AskUserTool"/> shape). The wait is bounded by <c>timeout</c>
/// (the setting <c>Shell timeout (s)</c> by default, the foreground cap at most); on the timeout
/// the child and everything it started are killed and what it wrote so far comes back under a
/// timed-out header. Output over <c>Shell › Output max chars</c> keeps its head and tail, the whole
/// text written to <c>.neon\shell\&lt;id&gt;.log</c> under the working directory, where <c>read_file</c>
/// can reach it. Stdin is closed at once: a command that reads it sees end of input, never a hang.
/// </summary>
public sealed class RunCommandTool : AIFunction
{
    public const string ToolName = "run_command";
    public const string CommandArgument = "command";
    public const string ShellArgument = "shell";
    public const string WorkdirArgument = "workdir";
    public const string TimeoutArgument = "timeout";
    public const string BackgroundArgument = "background";
    public const string NotifyArgument = "notify";

    /// <summary>The id prefix of a foreground run: the spill file's name and the log's.</summary>
    public const string IdPrefix = "run_";

    /// <summary>How long a killed child gets to drain its pipes before the result is built from what arrived.</summary>
    public static readonly TimeSpan KillGrace = TimeSpan.FromSeconds(5);

    private readonly ShellRunner _runner;
    private readonly ProcessRegistry _registry;
    private readonly WorkingDirectory _files;
    private readonly CommandGate _gate;
    private readonly Interpreters _interpreters;
    private readonly Func<AppSettingsData> _effective;
    private readonly Random _random;

    // The turn's offer and the lines already sent back to a native tool in it (Shell › Prefer native tools, 2026-09-26): BeginTurn resets both; the lock because a turn may call tools side by side.
    private readonly Lock _turnLock = new();
    private IReadOnlySet<string> _offered = new HashSet<string>(StringComparer.Ordinal);
    private readonly HashSet<string> _redirected = new(StringComparer.Ordinal);

    // The schema for the shells last seen: a request reads JsonSchema once per tool, and the set
    // changes only on an install or a settings edit, so one parse per change.
    private string _schemaKey = "";
    private JsonElement _schema;

    /// <summary>Told each cut-output log's full path (2026-11-26: the conversation's, which a private end deletes); null = nobody.</summary>
    public Action<string>? Spilled { get; init; }

    /// <summary>Shell › Isolation's Windows side (2026-11-30, the shell sandboxing plan's §4): prepares the container before each isolated start; null where there is none.</summary>
    public ShellContainer? Container { get; init; }

    /// <summary>The lower rule's status while a first grant or a wait has real work (§4): held around the prepare; null for none (tests).</summary>
    public Func<string, IDisposable>? Preparing { get; init; }

    /// <summary>
    /// The view a foreground run streams into (2026-12-06, Item #9: the screen's transcript block, while <c>Chat › Show command output</c> is on
    /// and the styled path draws); null (headless, the tests, the plain path) waits as before, showing nothing until the end.
    /// </summary>
    public Func<ProcessSession, IShellRunView?>? Watching { get; init; }

    public RunCommandTool(ShellRunner runner, ProcessRegistry registry, WorkingDirectory files, CommandGate gate, Interpreters interpreters, Func<AppSettingsData> effective, Random random)
    {
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _files = files ?? throw new ArgumentNullException(nameof(files));
        _gate = gate ?? throw new ArgumentNullException(nameof(gate));
        _interpreters = interpreters ?? throw new ArgumentNullException(nameof(interpreters));
        _effective = effective ?? throw new ArgumentNullException(nameof(effective));
        _random = random ?? throw new ArgumentNullException(nameof(random));
    }

    public override string Name => ToolName;

    /// <summary>
    /// What the model reads with the setting <c>Shell › Police</c> on (2026-09-22): the command may only
    /// name paths under the working directory, and a refusal is final like a denial. Until that day the one
    /// description said the command "is not confined to" the working directory; neither variant says so now. Pinned.
    /// </summary>
    public const string DescriptionPoliced =
        "Runs a command line in a shell on the user's computer and returns its exit code and output. " +
        "It runs in the working directory and may only name paths under it (relative, or absolute under it); the user approves a command before it runs and may deny it. " +
        "Use it for a program, a build, a test or a script the user asks for, never for what another tool does (files, git, the web, SQL); a denied or refused command must not be retried or worked around. " +
        "Use background for a server or a long job and the process tool to read it.";

    /// <summary>… and with the police off: the command starts in the working directory, and not a word about where it may reach. Pinned.</summary>
    public const string DescriptionUnpoliced =
        "Runs a command line in a shell on the user's computer and returns its exit code and output. " +
        "It starts in the working directory; the user approves a command before it runs and may deny it. " +
        "Use it for a program, a build, a test or a script the user asks for, never for what another tool does (files, git, the web, SQL); a denied command must not be retried or worked around. " +
        "Use background for a server or a long job and the process tool to read it.";

    /// <summary>The two descriptions by the setting (<see cref="DescriptionPoliced"/>, <see cref="DescriptionUnpoliced"/>).</summary>
    public static string DescribeTool(bool police) => police ? DescriptionPoliced : DescriptionUnpoliced;

    /// <summary><see cref="DescribeTool(bool)"/> with <paramref name="isolation"/> after it (<see cref="ShellText.IsolatedDescription"/>, empty while isolation is off).</summary>
    public static string DescribeTool(bool police, string isolation) => DescribeTool(police) + isolation;

    public override string Description
    {
        get
        {
            var effective = _effective();
            // Whether PowerShell runs as 5.1 isolated (2026-12-03, the review's #75): the Store's pwsh gives way to it, whatever the default shell.
            bool pwshFallsBack = OperatingSystem.IsWindows() && effective.ShellIsolation
                && ShellContainment.StoreFallback(_interpreters.Locate(ShellKind.PowerShell) ?? "", ShellContainment.WindowsPowerShellPath(), File.Exists) is not null;
            return DescribeTool(effective.ShellPolice, ShellText.IsolationDescriptionFor(effective, pwshFallsBack));
        }
    }

    /// <summary>The shells the model may name right now, in <see cref="ShellKinds.Names"/> order.</summary>
    public IReadOnlyList<string> AvailableShells => _interpreters.AvailableShells().Select(ShellKinds.Name).ToList();

    /// <summary>The default shell as the settings stand now.</summary>
    public string DefaultShell => ShellKinds.Name(ShellKinds.Resolve(_effective()));

    /// <summary>
    /// A new turn (2026-09-26): the names it offers, which <see cref="NativeRedirect"/> may send a line to, and no line
    /// sent back yet — the once-a-turn rule of <c>Shell › Prefer native tools</c> starts over. Called by
    /// <see cref="App.ChatScreen.PrepareTurn"/>, headless too; never called (tests over the tool alone), nothing is offered and nothing redirected.
    /// </summary>
    public void BeginTurn(IEnumerable<string> offeredNames)
    {
        ArgumentNullException.ThrowIfNull(offeredNames);
        var offered = new HashSet<string>(offeredNames, StringComparer.Ordinal);
        lock (_turnLock)
        {
            _offered = offered;
            _redirected.Clear();
        }
    }

    /// <summary>The native tool this line goes back to, or null: the first time this turn a line a tool offered this turn covers is seen.</summary>
    private (string Prefix, string Tool)? Redirect(string command, ShellKind kind)
    {
        lock (_turnLock)
        {
            return NativeRedirect.For(command, _offered, kind) is { } native && _redirected.Add(command) ? native : null;
        }
    }

    public override JsonElement JsonSchema
    {
        get
        {
            var shells = AvailableShells;
            string fallback = DefaultShell;
            int cap = ForegroundCap(_effective());
            string key = string.Join(",", shells) + "|" + fallback + "|" + N(cap);
            if (_schema.ValueKind == JsonValueKind.Undefined || !string.Equals(key, _schemaKey, StringComparison.Ordinal))
            {
                _schema = SchemaFor(shells, fallback, AppSettingsData.MinShellTimeoutSeconds, AppSettingsData.MaxShellTimeoutSeconds, cap);
                _schemaKey = key;
            }

            return _schema;
        }
    }

    /// <summary>The schema over the shells installed, naming the default and the foreground cap. Pinned.</summary>
    public static JsonElement SchemaFor(IReadOnlyList<string> shells, string defaultShell, int minTimeout, int maxTimeout, int cap)
    {
        ArgumentNullException.ThrowIfNull(shells);
        string names = string.Join(", ", shells.Select(s => "\"" + s + "\""));
        return ToolSchema.Parse(
            $$"""
            {
              "type": "object",
              "properties": {
                "command": { "type": "string", "description": "The command line, as you would type it in that shell." },
                "shell": { "type": "string", "enum": [{{names}}], "description": "The shell that runs it; leave it out for the user's default ({{defaultShell}})." },
                "workdir": { "type": "string", "description": "A folder relative to the working directory to run in; leave it out for the working directory itself." },
                "timeout": { "type": "integer", "description": "Seconds to wait before the command is stopped, {{N(minTimeout)}} to {{N(maxTimeout)}}; leave it out for the user's default. Over {{N(cap)}} the command runs in the background instead." },
                "background": { "type": "boolean", "description": "true starts it and returns a session id at once (a server, a watcher, a long build); read it with the process tool, whose wait holds your turn until it exits (until for a ready line)." },
                "notify": { "type": "boolean", "description": "With background: true tells the user and you when it exits." }
              },
              "required": ["command"]
            }
            """);
    }

    protected override async ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        var effective = _effective();
        string command = ToolArguments.ReadString(arguments, CommandArgument).Trim();
        if (command.Length == 0)
        {
            return ShellText.CommandRequired;
        }

        string shellText = ToolArguments.ReadString(arguments, ShellArgument).Trim();
        ShellKind kind;
        if (shellText.Length == 0)
        {
            kind = ShellKinds.Resolve(effective);
        }
        else if (!ShellKinds.TryParse(shellText, out kind))
        {
            return FileText.BadChoice(ShellArgument, shellText, string.Join(", ", ShellKinds.Names));
        }

        if (kind == ShellKind.PowerShell && command.Length > ShellCommandLine.MaxCommandChars)
        {
            return ShellText.CommandTooLong(ShellCommandLine.MaxCommandChars);
        }

        if (_interpreters.Locate(kind) is not { } executable)
        {
            return ShellText.ShellNotInstalled(kind);
        }

        string workdirText = ToolArguments.ReadString(arguments, WorkdirArgument).Trim();
        string workdir;
        if (workdirText.Length == 0)
        {
            try
            {
                workdir = _files.EnsureExists();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
            {
                return FileText.CouldNot("create", _files.Root, ex.Message);
            }
        }
        else
        {
            if (_files.Resolve(workdirText, forWrite: false, out workdir) is FileOutcome.OutsideRoot or FileOutcome.InImagesFolder or FileOutcome.InSkillFolder or FileOutcome.InProjectSkillFolder)
            {
                return ShellText.WorkdirOutside(workdirText);
            }

            if (!Directory.Exists(workdir))
            {
                return ShellText.WorkdirNotFolder(workdirText);
            }
        }

        int cap = ForegroundCap(effective);
        if (!ToolArguments.TryReadInt32(arguments, TimeoutArgument, out int? timeoutSeconds, out _)
            || (timeoutSeconds is { } given && (given < AppSettingsData.MinShellTimeoutSeconds || given > AppSettingsData.MaxShellTimeoutSeconds)))
        {
            return ShellText.BadTimeout(AppSettingsData.MinShellTimeoutSeconds, AppSettingsData.MaxShellTimeoutSeconds);
        }

        if (!ToolArguments.TryReadBoolean(arguments, BackgroundArgument, out bool? backgroundFlag, out string rawBackground))
        {
            return FileText.BadChoice(BackgroundArgument, rawBackground, "true, false");
        }

        if (!ToolArguments.TryReadBoolean(arguments, NotifyArgument, out bool? notifyFlag, out string rawNotify))
        {
            return FileText.BadChoice(NotifyArgument, rawNotify, "true, false");
        }

        // The argument, else the setting clamped to its range and to the foreground cap; an argument over the cap promotes the call to the background (2026-09-21, the Hermes shape).
        bool promoted = timeoutSeconds is { } asked && asked > cap;
        bool background = backgroundFlag == true || promoted;
        int seconds = timeoutSeconds ?? Math.Min(cap, Math.Clamp(effective.ShellTimeoutSeconds, AppSettingsData.MinShellTimeoutSeconds, AppSettingsData.MaxShellTimeoutSeconds));
        var timeout = TimeSpan.FromSeconds(seconds);

        var request = new CommandRequest(ShellKinds.Name(kind), command, CommandPrefix.All(command, kind));
        // The police before the gate (Shell police, 2026-09-22; the forbidden strings, the SQLite and server-database police and an
        // outside path, in that order, shared with /cmd since 2026-10-09): refused whatever the policy, the pane never asked.
        if (ShellPoliceChecks.Judge(request, command, workdir, _files, effective) is { } policed)
        {
            _gate.NoteRefused(request);
            return policed.Shown is { } shown ? new ToolShownResult(policed.ModelText, shown) : policed.ModelText;
        }

        // Then a native tool's own line (Shell › Prefer native tools, 2026-09-26): sent back once a turn, before the pane is asked. A path outside the working directory
        // with the police off is the shell's alone, no native tool reaching there.
        if (effective.ShellPreferNative
            && (effective.ShellPolice || PathPolice.Judge(command, _files, workdir, isScript: false, request.Kind) is null)
            && Redirect(command, kind) is { } native)
        {
            DiagnosticLog.Info(ShellKinds.Category, ShellText.NativeLogLine(request, native.Prefix, native.Tool));
            return ShellText.UseNative(native.Prefix, native.Tool);
        }

        var verdict = await _gate.JudgeAsync(request, cancellationToken).ConfigureAwait(false);
        if (!verdict.Allowed)
        {
            return verdict.Error;
        }

        // The containment (2026-11-30, the shell sandboxing plan): the job's caps, the watch's police and isolation, judged here; an isolated
        // start's container prepared before ShellRunner.Start, never inside it, under the turn's cancellation.
        var containment = ShellContainment.From(effective, request, _files);
        if (await ShellContainer.PrepareOrRefuseAsync(Container, containment, Preparing, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            // A cancel while it set up is the turn's stop, as /cmd's (2026-12-03, the review's #54), never a refusal for the model.
            cancellationToken.ThrowIfCancellationRequested();
            return refused;
        }

        var launch = ShellCommandLine.For(kind, command, executable, workdir) with { Containment = containment };
        if (background)
        {
            bool notify = notifyFlag == true;
            try
            {
                var started = _registry.Start(launch, notify);
                DiagnosticLog.Info(ShellKinds.Category, ShellText.RunLogLine(request.Kind, command, ShellText.Tagged("started " + started.Id + " in the background", started.Isolated), 0));
                return promoted
                    ? ShellText.Promoted(started.Id, request.Kind, started.Pid, command, timeoutSeconds!.Value, cap, notify, ProcessTool.MaxWaitSeconds)
                    : ShellText.Started(started.Id, request.Kind, started.Pid, command, notify, ProcessTool.MaxWaitSeconds);
            }
            catch (ShellStartException ex)
            {
                return ex.Message;
            }
            catch (ObjectDisposedException)
            {
                // The registry was disposed as the app shuts down (2026-10-22, the shell-review fixes): a clean refusal, not an unhandled throw into the turn loop.
                return ShellText.CouldNotStart(executable, "the app is shutting down");
            }
        }

        ProcessSession session;
        try
        {
            session = _runner.Start(launch, ShellRunner.NewId(_random, IdPrefix), owner: ForegroundOwner.RunCommand);
        }
        catch (ShellStartException ex)
        {
            return ex.Message;
        }

        // Disposed by hand, not by an await using (2026-12-05, the user's ask: /process can move the run to the background, and the registry owns
        // it from then on). Every end goes through the session's one claim: a move that won it means no kill and no dispose here.
        bool detached = false;
        IShellRunView? view = null;
        long cursor = 0;
        // The last draw takes the streams' unfinished lines too (2026-12-08, review fix #69): a prompt with no newline the result shows; lines the
        // buffer dropped before a draw are said (review #5). ShellRunDraw's.
        int Draw(bool last = false) => ShellRunDraw.Draw(view, session.Output, ref cursor, last);
        try
        {
            session.CloseInput();
            bool exited;
            view = Watching?.Invoke(session);
            try
            {
                exited = view is null
                    ? await session.WaitAsync(timeout, cancellationToken, session.Detached).ConfigureAwait(false)
                    : await session.WatchAsync(timeout, ProcessSession.DrawInterval, () => Draw(), cancellationToken, session.Detached).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // ESC ended the turn: the child goes with it, unless it was moved to the background as the turn stopped.
                if (!session.TryClaimEnd())
                {
                    detached = true;
                    throw;
                }

                session.Kill();
                DiagnosticLog.Info(ShellKinds.Category, ShellText.RunLogLine(request.Kind, command, ShellText.Tagged("canceled after " + ShellText.Elapsed(session.Elapsed), session.Isolated), session.Output.TotalChars));
                throw;
            }

            int maxChars = Math.Clamp(effective.ShellOutputMaxChars, AppSettingsData.MinShellOutputMaxChars, AppSettingsData.MaxShellOutputMaxChars);
            if (!session.TryClaimEnd())
            {
                // Moved to the background (Detached completed the wait, or won the claim as it ended): the output so far, the process tool's hint.
                detached = true;
                // The cursor from the same read as the lines (2026-12-07, review #40): a line landing between two reads was neither shown nor polled.
                var sofar = session.Output.Snapshot(out long gone);
                session.PollCursor = gone + sofar.Count;
                DiagnosticLog.Info(ShellKinds.Category, ShellText.RunLogLine(request.Kind, command, ShellText.Tagged("moved to the background after " + ShellText.Elapsed(session.Elapsed), session.Isolated), session.Output.TotalChars));
                return ShellText.Background(ShellText.MovedToBackground(session.Id, request.Kind, session.Elapsed, session.Pid, command), sofar, maxChars);
            }

            if (!exited)
            {
                session.Kill();
                await session.WaitAsync(KillGrace, CancellationToken.None).ConfigureAwait(false);
            }

            string header = exited
                ? ShellText.EndHeader(session, request.Kind, command)
                : ShellText.WithLimit(ShellText.Tagged(ShellText.TimedOutHeader(request.Kind, timeout, command), session.Isolated), session.LimitHit);
            var lines = session.Output.Snapshot(out long dropped);
            string body = ShellText.Body(lines, dropped);
            string? spill = body.Length > maxChars ? ShellPoliceChecks.Spill(_files.Root, session.Id, body, Spilled) : null;
            DiagnosticLog.Info(ShellKinds.Category, ShellText.RunLogLine(request.Kind, command, exited ? ShellText.EndOutcome(session) : ShellText.Tagged("timed out after " + ShellText.Elapsed(timeout), session.Isolated), body.Length));
            // A program the isolated shell couldn't find that is installed where isolation can't reach (2026-12-01, the user's ask): the fix
            // after the output, for the model, and as the user's warning line (ToolShownResult.Shown).
            string result = ShellText.Result(header, lines, maxChars, spill, dropped);
            string? hint = IsolationMiss.For(session, lines, _interpreters, ShellHost.Here);
            return ShellText.Finished(session, hint is null ? result : result + "\n\n" + hint, hint);
        }
        finally
        {
            // The view folds ahead of the result (so the fold comes before the 🛠️ note) and of the disposal, the lines printed since its last
            // draw (a timeout's kill grace) drawn first; on a move to the background, what came so far (the rest is /process's).
            if (view is not null)
            {
                view.Ended(Draw(last: true));
            }

            // Disposed only while nothing moved it (2026-12-08, review fix #118): a throw other than a cancel after the registry's move left the
            // local flag unset, and the run the registry owns was disposed. The claim also shuts out a move landing from here on.
            if (!detached && session.TryClaimEnd())
            {
                await session.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>The setting <c>Shell foreground cap (s)</c>, clamped to its range: the most a foreground wait may be.</summary>
    public static int ForegroundCap(AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(effective);
        return Math.Clamp(effective.ShellForegroundCapSeconds, AppSettingsData.MinShellForegroundCapSeconds, AppSettingsData.MaxShellForegroundCapSeconds);
    }

    private static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
}

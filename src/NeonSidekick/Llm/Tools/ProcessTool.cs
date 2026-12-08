using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Diagnostics;
using NeonSidekick.Files;
using NeonSidekick.Settings;
using NeonSidekick.Shell;

namespace NeonSidekick.Llm.Tools;

/// <summary>
/// <c>process(action, session_id?, data?, timeout?, until?, offset?, limit?)</c> (2026-09-21; <c>until</c> 2026-10-12): the model's
/// hands on the background processes <c>run_command</c> started (<see cref="ProcessRegistry"/>).
/// <c>list</c> shows them all; <c>poll</c> answers the state and the lines since the last poll;
/// <c>log</c> a numbered window of lines (the last <see cref="DefaultLogLimit"/> without
/// <c>offset</c>); <c>wait</c> blocks up to <c>timeout</c> seconds (on the tool's clock, so a manual
/// one drives it in tests) and answers as a poll would; <c>kill</c> ends the tree; <c>write</c> /
/// <c>submit</c> send text to stdin (submit with a newline); <c>close</c> forgets a finished one.
/// Every result is one text with a header line (<see cref="ShellText"/>), the output cut at
/// <c>Shell output max chars</c> without a spill — the ring keeps the last lines, <c>log</c> reaches
/// them. Since 2026-10-12 <c>poll</c>, <c>wait</c> and a tail <c>log</c> end with a stream's unfinished line, a prompt waiting for input. Any unique prefix of an id will do. Offered with <c>run_command</c>; the gate is not
/// consulted here — what runs was approved when it started. The police is (2026-09-22, the user's
/// call): with <c>Shell police</c> on, the text <c>write</c> / <c>submit</c> send is read by
/// <see cref="PathPolice"/> before it goes — a background shell typed <c>cd C:\</c> would be the one
/// hole left — and refused with <see cref="ShellText.OutsidePath"/>, nothing sent.
/// </summary>
public sealed class ProcessTool : AIFunction
{
    public const string ToolName = "process";
    public const string ActionArgument = "action";
    public const string SessionIdArgument = "session_id";
    public const string DataArgument = "data";
    public const string TimeoutArgument = "timeout";
    public const string UntilArgument = "until";
    public const string OffsetArgument = "offset";
    public const string LimitArgument = "limit";

    public const string ListAction = "list";
    public const string PollAction = "poll";
    public const string LogAction = "log";
    public const string WaitAction = "wait";
    public const string KillAction = "kill";
    public const string WriteAction = "write";
    public const string SubmitAction = "submit";
    public const string CloseAction = "close";

    public static readonly IReadOnlyList<string> Actions = [ListAction, PollAction, LogAction, WaitAction, KillAction, WriteAction, SubmitAction, CloseAction];

    public const int MinWaitSeconds = 1;
    public const int MaxWaitSeconds = 600;
    public const int DefaultWaitSeconds = 60;
    public const int MinLogLimit = 1;
    public const int MaxLogLimit = 2000;
    public const int DefaultLogLimit = 200;

    /// <summary>How long a killed child gets to drain before the kill line is answered.</summary>
    public static readonly TimeSpan KillGrace = TimeSpan.FromSeconds(5);

    private static readonly JsonElement Schema = ToolSchema.Parse(
        $$"""
        {
          "type": "object",
          "properties": {
            "action": { "type": "string", "enum": ["list", "poll", "log", "wait", "kill", "write", "submit", "close"], "description": "list: every background process. poll: its state and the output since the last poll. log: a range of its lines. wait: block until it exits. kill: stop it. write / submit: text to its stdin (submit adds a newline). close: forget a finished one." },
            "session_id": { "type": "string", "description": "The id run_command gave (proc_ or run_ and hex); a unique prefix is enough. Every action but list needs it." },
            "data": { "type": "string", "description": "For write and submit: the text to send." },
            "timeout": { "type": "integer", "description": "For wait: seconds to block, {{MinWaitSeconds}} to {{MaxWaitSeconds}} (default {{DefaultWaitSeconds}}); what arrived so far comes back on a timeout." },
            "until": { "type": "string", "description": "For wait: also stop as soon as a line not yet polled contains this text, case ignored (a server's 'Listening on', a prompt)." },
            "offset": { "type": "integer", "description": "For log: the first line to show, 1-based; leave it out for the last lines." },
            "limit": { "type": "integer", "description": "For log: how many lines, {{MinLogLimit}} to {{MaxLogLimit}} (default {{DefaultLogLimit}})." }
          },
          "required": ["action"]
        }
        """);

    private readonly ProcessRegistry _registry;
    private readonly WorkingDirectory _files;
    private readonly Func<AppSettingsData> _effective;
    private readonly CommandGate? _gate;

    /// <param name="gate">Where a write the police refuses is noted (<see cref="CommandGate.NoteRefused"/>, 2026-09-26: headless ends with exit code 3 on any refusal); null notes nothing. Writes are never judged by it — the process was approved when it started.</param>
    public ProcessTool(ProcessRegistry registry, WorkingDirectory files, Func<AppSettingsData> effective, CommandGate? gate = null)
    {
        _gate = gate;
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _files = files ?? throw new ArgumentNullException(nameof(files));
        _effective = effective ?? throw new ArgumentNullException(nameof(effective));
    }

    /// <summary>
    /// The view a background run streams into while <c>wait</c> holds the turn on it (2026-12-07, the user's ask: with <c>Transcript command
    /// output</c> on, a waited run showed nothing until the wait ended), given the session and the view's start cursor (<see cref="ProcessSession.PollCursor"/>
    /// as the wait begins: the lines the model hasn't polled). Its own delegate, not <see cref="RunCommandTool.Watching"/>'s: a moved run keeps
    /// its foreground owner, so the screen couldn't tell a waited run from a foreground one. Null (headless, the tests) waits as before.
    /// </summary>
    public Func<ProcessSession, long, IShellRunView?>? Watching { get; init; }

    public override string Name => ToolName;

    public override string Description =>
        "The background processes run_command started: list them, poll or wait for one, read its log, send it input, kill it or forget it. " +
        "wait holds your turn until it exits (until for a ready line); poll returns only what arrived since your last poll; log a numbered window of its lines.";

    public override JsonElement JsonSchema => Schema;

    /// <summary>The arguments of the seeded poll a notified exit rides into the next turn (<c>Assistant.PendingCalls</c>).</summary>
    public static IReadOnlyDictionary<string, object?> PollArguments(string sessionId) =>
        new Dictionary<string, object?> { [ActionArgument] = PollAction, [SessionIdArgument] = sessionId };

    protected override async ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        string action = ToolArguments.ReadString(arguments, ActionArgument).Trim().ToLowerInvariant();
        if (!Actions.Contains(action, StringComparer.Ordinal))
        {
            return ShellText.BadAction(action, string.Join(", ", Actions));
        }

        // Only log reads limit (#153): refused elsewhere, so a hint toward it never leads to a value silently dropped.
        if (action != LogAction && ToolArguments.Has(arguments, LimitArgument))
        {
            return ArgumentText.NotReadBy(LimitArgument, action, LogAction);
        }

        int maxChars = Math.Clamp(_effective().ShellOutputMaxChars, AppSettingsData.MinShellOutputMaxChars, AppSettingsData.MaxShellOutputMaxChars);
        if (action == ListAction)
        {
            var all = _registry.ListForModel();
            var lines = new List<string> { ShellText.ListHeader(all.Count, all.Count(s => !s.HasExited)) };
            lines.AddRange(all.Select(ShellText.ListRow));
            return string.Join("\n", lines);
        }

        string prefix = ToolArguments.ReadString(arguments, SessionIdArgument).Trim();
        if (prefix.Length == 0)
        {
            return ShellText.SessionRequired;
        }

        // The model's view (2026-10-11): the user's own /cmd --bg runs are not there, so their ids read as no process.
        switch (_registry.FindForModel(prefix, out var session, out var matches))
        {
            case FindOutcome.None:
                return ShellText.NoProcess(prefix);
            case FindOutcome.Ambiguous:
                return ShellText.Ambiguous(prefix, matches);
        }

        switch (action)
        {
            case PollAction:
                return Poll(session!, maxChars);

            case WaitAction:
            {
                if (!ToolArguments.TryReadInt32(arguments, TimeoutArgument, out int? seconds, out _) || (seconds is { } given && (given < MinWaitSeconds || given > MaxWaitSeconds)))
                {
                    return ShellText.BadWait(MinWaitSeconds, MaxWaitSeconds);
                }

                int wait = seconds ?? DefaultWaitSeconds;
                string until = ToolArguments.ReadString(arguments, UntilArgument).Trim();
                using var match = until.Length == 0 ? null : new UntilMatch(session!, until);
                // The view streams from the lines the model hasn't polled, on its own cursor (2026-12-07): the model's PollCursor never moves here.
                long cursor = session!.PollCursor;
                IShellRunView? view = null;
                // Lines dropped from the buffer before a draw could show them are said, not passed over (2026-12-08, review fix #32); the last draw
                // takes the streams' unfinished lines too, a prompt with no newline the model's answer shows (review fix #69).
                void Draw(bool last = false)
                {
                    if (view is null)
                    {
                        return;
                    }

                    var lines = session.Output.Since(cursor, out cursor, out long skipped);
                    if (skipped > 0)
                    {
                        view.Gap(skipped);
                    }

                    view.Lines(last ? [.. lines, .. session.Output.Unfinished()] : lines);
                }

                session.ModelWaiting = true;
                try
                {
                    view = Watching?.Invoke(session, cursor);
                    _ = view is null
                        ? await session.WaitAsync(TimeSpan.FromSeconds(wait), cancellationToken, match?.Found).ConfigureAwait(false)
                        : await session.WatchAsync(TimeSpan.FromSeconds(wait), ProcessSession.DrawInterval, () => Draw(), cancellationToken, match?.Found).ConfigureAwait(false);
                }
                finally
                {
                    // Cleared before the result is built (2026-12-07): /process' footer stops naming the wait as its answer goes back.
                    session.ModelWaiting = false;
                    if (view is not null)
                    {
                        Draw(last: true);
                        view.Ended();
                    }
                }

                if (session.HasExited)
                {
                    return Poll(session, maxChars);
                }

                var fresh = Fresh(session);
                string header = match?.Found.IsCompleted == true ? ShellText.Matched(session, until, fresh.Count) : ShellText.StillRunning(session, wait, fresh.Count);
                return ShellText.Background(header, fresh, maxChars);
            }

            case LogAction:
            {
                if (!ToolArguments.TryReadInt32(arguments, LimitArgument, out int? limitGiven, out _) || (limitGiven is { } l && (l < MinLogLimit || l > MaxLogLimit)))
                {
                    return ShellText.BadLimit(MinLogLimit, MaxLogLimit);
                }

                if (!ToolArguments.TryReadInt32(arguments, OffsetArgument, out int? offset, out _) || (offset is { } o && o < 1))
                {
                    return ShellText.BadOffset;
                }

                int limit = limitGiven ?? DefaultLogLimit;
                // The last lines end with what the streams have written since their last newline (2026-10-12): a prompt waiting for input.
                var window = offset is { } from
                    ? session!.Output.Slice(from, limit, out long first, out long last)
                    : [.. session!.Output.Tail(limit, out first, out last), .. session.Output.Unfinished()];
                string header = ShellText.LogHeader(session, first, last);
                long firstKept = session.Output.FirstKeptLine;
                if (firstKept > 1 && (offset is null || offset < firstKept))
                {
                    header += "\n" + ShellText.LogGone(firstKept, OutputBuffer.DefaultMaxLines);
                }

                return ShellText.Background(header, window, maxChars);
            }

            case KillAction:
            {
                if (session!.HasExited)
                {
                    return ShellText.HasExited(session.Id, action);
                }

                session.Kill();
                // The post-kill drain rides no turn token (2026-10-22, the shell-review fixes: an ESC in the grace would throw and lose the
                // kill line), as run_command's and execute_code's do.
                await session.WaitAsync(KillGrace, CancellationToken.None).ConfigureAwait(false);
                return ShellText.KilledLine(session);
            }

            case WriteAction:
            case SubmitAction:
            {
                if (session!.HasExited)
                {
                    return ShellText.HasExited(session.Id, action);
                }

                string data = ToolArguments.ReadString(arguments, DataArgument);
                if (data.Length == 0 && action == WriteAction)
                {
                    return ShellText.DataRequired;
                }

                // The forbidden strings first (Shell police forbidden, 2026-10-03), under the police's own switch: a shell's stdin is a command line too.
                // Only while they're in its jurisdiction (2026-12-04, the user's ask; so are the database and admin tripwires below).
                var effective = _effective();
                if (ShellPoliceChecks.Covers(effective, PoliceJurisdiction.Strings) && ForbiddenStrings.Find(data, effective.ShellPoliceForbiddenStrings) is { } forbidden)
                {
                    var refused = new CommandRequest(session.Kind, data, []);
                    DiagnosticLog.Info(ShellKinds.Category, ShellText.ForbiddenLogLine(refused, forbidden));
                    _gate?.NoteRefused(refused);
                    return new ToolShownResult(ShellText.Forbidden, ShellText.ForbiddenShown(forbidden));
                }

                // The script files the stdin runs, read once for every police and only if one needs them, as a run_command line's are
                // (2026-10-22, the shell-review fixes: the SQLite/server/admin police read only the stdin text, so `bash reach.sh` reached a
                // family a run_command line would have been refused for).
                string workdir = session.Launch.WorkingDirectory;
                var scripts = new Lazy<IReadOnlyList<(string Name, string Text)>>(() => SqlitePolice.ScriptFiles(data, workdir, _files.Root));

                // The SQLite police (2026-10-05), under Shell police while the SQLite tools are on: a process's stdin (a shell, a REPL) is read as a
                // script, and so are the script files it runs.
                if (ShellPoliceChecks.Covers(effective, PoliceJurisdiction.Databases) && _files.Databases?.Invoke() is { } databases)
                {
                    string? token = SqlitePolice.Find(PackageCommands.Strip(data), script: true, databases);
                    string? file = null;
                    if (token is null)
                    {
                        foreach (var (name, text) in scripts.Value)
                        {
                            if (SqlitePolice.Find(text, script: true, databases) is { } inScript)
                            {
                                (token, file) = (inScript, name);
                                break;
                            }
                        }
                    }

                    if (token is not null)
                    {
                        var refused = new CommandRequest(session.Kind, data, []);
                        var (result, shown) = ShellText.FileDatabasePoliced(refused, databases, token, file);   // DuckDB's family too since 2026-10-25
                        _gate?.NoteRefused(refused);
                        return new ToolShownResult(result, shown);
                    }
                }

                // The server-database police (2026-10-05): a process's stdin, or a script file it runs, that reaches a server family whose tools are on.
                if (ShellPoliceChecks.Covers(effective, PoliceJurisdiction.Databases) && _files.ServerDatabases?.Invoke() is { } servers && ServerDatabasePolice.Judge(data, scripts, servers) is { } server)
                {
                    var refused = new CommandRequest(session.Kind, data, []);
                    DiagnosticLog.Info(ShellKinds.Category, ShellText.ServerDatabaseLogLine(refused, server.Family, server.Token, server.File));
                    _gate?.NoteRefused(refused);
                    return new ToolShownResult(ShellText.ServerDatabasePoliced(ServerDatabasePolice.FamilyOf(servers, server.Family)), ShellText.ServerDatabaseShown(server.Family, server.Token, server.File));
                }

                // The admin police (2026-10-15, the admin-tools plan): a process's stdin, or a script file it runs, that changes a service, a task or the directory.
                if (ShellPoliceChecks.Covers(effective, PoliceJurisdiction.Admin) && _files.AdminFamilies?.Invoke() is { } admin && AdminPolice.Judge(data, scripts, admin) is { } changed)
                {
                    var refused = new CommandRequest(session.Kind, data, []);
                    DiagnosticLog.Info(ShellKinds.Category, ShellText.AdminLogLine(refused, changed.Family, changed.Token, changed.File));
                    _gate?.NoteRefused(refused);
                    return new ToolShownResult(ShellText.AdminPoliced(changed.Family), ShellText.AdminShown(changed.Family, changed.Token, changed.File));
                }

                // The scripts it runs, and the trusted files (2026-10-22, review L4, the fix plan's D8): read as a command line's are.
                if (ShellPoliceChecks.ScriptChecks(new CommandRequest(session.Kind, data, []), data, workdir, _files, effective, scripts) is { } scripted)
                {
                    _gate?.NoteRefused(new CommandRequest(session.Kind, data, []));
                    return scripted.Shown is { } shown ? new ToolShownResult(scripted.ModelText, shown) : scripted.ModelText;
                }

                // The police (Shell police, 2026-09-22): what goes to a process's stdin is read like a command line, relative paths from where it started.
                if (effective.ShellPolice && PathPolice.Judge(data, _files, session.Launch.WorkingDirectory, isScript: false, session.Kind) is { } outside)
                {
                    var refused = new CommandRequest(session.Kind, data, []);
                    DiagnosticLog.Info(ShellKinds.Category, ShellText.PolicedLogLine(refused, outside));
                    _gate?.NoteRefused(refused);
                    return ShellText.OutsidePath(outside);
                }

                bool line = action == SubmitAction;
                bool sent = await session.WriteAsync(line ? data + "\n" : data, cancellationToken).ConfigureAwait(false);
                return sent ? ShellText.Sent(session.Id, data.Length, line) : ShellText.HasExited(session.Id, action);
            }

            case CloseAction:
                return _registry.Close(session!) ? ShellText.Closed(session!) : ShellText.StillRunningError(session!.Id);

            default:
                return ShellText.BadAction(action, string.Join(", ", Actions));
        }
    }

    /// <summary>
    /// <c>poll</c>'s answer, and <c>wait</c>'s on an exited run. An exited run's answer is its whole ending, the exit and every unread line,
    /// so the registry marks it read (<see cref="ProcessRegistry.Seen"/>, 2026-12-07): no seeded poll repeats it next turn. The exit is read
    /// once, before the answer is built: one landing between the header (which reads it too) and a later check would be marked read under a
    /// "running" header, and the model would never hear of it. Read false, the seeded poll stays, as before.
    /// </summary>
    private string Poll(ProcessSession session, int maxChars)
    {
        bool ended = session.HasExited;
        var fresh = Fresh(session);
        string answer = ShellText.Background(ShellText.PollHeader(session, fresh.Count), fresh, maxChars);
        if (ended)
        {
            _registry.Seen(session);
        }

        return answer;
    }

    /// <summary>
    /// <c>wait</c>'s <c>until</c> (2026-10-12, the shell review: waiting for a server to come up was a loop of polls, a turn each):
    /// <see cref="Found"/> completes once a line the model has not polled, or a stream's unfinished line, contains the text, case
    /// ignored. It reads on each <see cref="OutputBuffer.Appended"/>, from the newest end (<see cref="OutputBuffer.CopyFrom"/>) and
    /// only past what it read before, so a chatty child costs a line a line; the pumps raise it from two threads, hence the lock.
    ///
    /// <para>What the last poll showed is passed over (2026-10-19, the second shell review): a <c>Password:</c> seen, answered, then waited
    /// for again matched at once on the old prompt. A stream's unfinished line poll showed (<see cref="ProcessSession.ShownUnfinished"/>)
    /// counts only for what it grew since, and so does the first new line on that stream, the one its newline made of it; a line after
    /// that, a prompt drawn again, counts whole. (A line ending in the instant between poll's read of the lines and of the unfinished
    /// ones can leave the new prompt read as the old: the wait then runs to its timeout.)</para>
    /// </summary>
    private sealed class UntilMatch : IDisposable
    {
        private readonly ProcessSession _session;
        private readonly string _text;
        private readonly TaskCompletionSource _found = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Lock _lock = new();
        private readonly List<OutputLine> _fresh = new();
        private readonly Dictionary<bool, string> _shown = new();
        private long _next;

        public UntilMatch(ProcessSession session, string text)
        {
            _session = session;
            _text = text;
            _next = session.PollCursor + 1;
            foreach (var line in session.ShownUnfinished)
            {
                _shown[line.IsError] = line.Text;
            }

            session.Output.Appended += Check;
            Check();
        }

        public Task Found => _found.Task;

        private void Check()
        {
            lock (_lock)
            {
                if (_found.Task.IsCompleted)
                {
                    return;
                }

                _fresh.Clear();
                long first = Math.Max(_next, _session.Output.CopyFrom(_next, _fresh));
                _next = first + _fresh.Count;
                bool found = false;
                foreach (var line in _fresh)
                {
                    // The first new line on a stream is its shown unfinished line ended: only what came after counts.
                    found |= _shown.Remove(line.IsError, out string? shown) ? Holds(Past(line.Text, shown)) : Holds(line.Text);
                }

                foreach (var line in _session.Output.Unfinished())
                {
                    found |= Holds(_shown.TryGetValue(line.IsError, out string? shown) ? Past(line.Text, shown) : line.Text);
                }

                if (found)
                {
                    _found.TrySetResult();
                }
            }
        }

        /// <summary><paramref name="text"/> past <paramref name="shown"/> when it starts with it; whole when it was drawn over.</summary>
        private static string Past(string text, string shown) =>
            text.StartsWith(shown, StringComparison.Ordinal) ? text[shown.Length..] : text;

        private bool Holds(string text) => text.Contains(_text, StringComparison.OrdinalIgnoreCase);

        public void Dispose() => _session.Output.Appended -= Check;
    }

    /// <summary>
    /// The lines since the last poll, the cursor moved past them, then each stream's unfinished line (2026-10-12, the shell review: a
    /// prompt with no newline — <c>Password:</c>, <c>&gt;&gt;&gt; </c> — never reached a poll, so the model could not see what a <c>write</c>
    /// would answer). The unfinished line moves no cursor; once its newline comes it is polled again as a line, as a terminal shows it.
    /// </summary>
    private static IReadOnlyList<OutputLine> Fresh(ProcessSession session)
    {
        var lines = session.Output.Since(session.PollCursor, out long next);
        session.PollCursor = next;
        var unfinished = session.Output.Unfinished();
        session.ShownUnfinished = unfinished;
        return unfinished.Count == 0 ? lines : [.. lines, .. unfinished];
    }
}

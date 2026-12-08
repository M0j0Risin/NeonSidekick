using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.Diagnostics;
using NeonSidekick.Files;
using NeonSidekick.Settings;
using NeonSidekick.Shell;

namespace NeonSidekick.Llm.Tools;

/// <summary>
/// <c>execute_code(language, code, timeout?)</c> (2026-09-21): a script in a fresh interpreter
/// process — python, node or powershell, whichever the setting <c>Shell code languages</c> allows
/// and the machine has (the enum the model sees is that intersection, rebuilt when it changes) —
/// that does everything itself (<see cref="CodeLaunch"/> lays out the run). The gate judges the script
/// under the pseudo-prefix <c>code:&lt;language&gt;</c>, so "allow python scripts for this session" is one
/// pick. The result is the <c>run_command</c> shape; the run folder under the temp directory goes when
/// the run does. No kernel: state lives in files the script writes.
/// Since 2026-09-22 the police reads the script before the gate (<see cref="PathPolice"/>, the setting
/// <c>Shell police</c>, on by default): a script whose text names a path outside the
/// working directory is refused with <see cref="ShellText.OutsidePath"/>, and the description and the
/// <c>code</c> property say the script stays under it (off, neither says a word about where it may reach).
/// The tool bridge (<c>Shell tool bridge</c>: a <c>neon_tools</c> module through which a script called the app's other tools over a
/// loopback socket, 2026-09-21) was retired on 2026-10-23 (the user's call: it earned little, and every review found another hole in it);
/// scripts are on their own since.
/// </summary>
public sealed class ExecuteCodeTool : AIFunction
{
    public const string ToolName = "execute_code";
    public const string LanguageArgument = "language";
    public const string CodeArgument = "code";
    public const string TimeoutArgument = "timeout";

    /// <summary>The id prefix of a run: the run folder's name and the spill file's.</summary>
    public const string IdPrefix = "code_";

    /// <summary>The folder every run's folder sits in, under the temp directory.</summary>
    public const string RunsFolderName = "neonsidekick-code";

    private readonly ShellRunner _runner;
    private readonly WorkingDirectory _files;
    private readonly CommandGate _gate;
    private readonly Interpreters _interpreters;
    private readonly Func<AppSettingsData> _effective;
    private readonly Random _random;
    private readonly string _runsFolder;
    private readonly bool _runsGiven;
    private readonly HashSet<string> _sweptFolders = new(StringComparer.OrdinalIgnoreCase);

    private string _schemaKey = "";
    private JsonElement _schema;

    /// <summary>How old a run folder left behind must be before <see cref="SweepLeftovers"/> takes it.</summary>
    public static readonly TimeSpan LeftoverAge = TimeSpan.FromDays(1);

    /// <param name="runsFolder">Where run folders are made; the temp directory's <see cref="RunsFolderName"/> by default, a temp folder in tests.</param>
    /// <summary>Told each cut-output log's full path (2026-11-26: the conversation's, which a private end deletes); null = nobody.</summary>
    public Action<string>? Spilled { get; init; }

    /// <summary>Shell isolation's Windows side (2026-11-30): prepares the container before an isolated run; null where there is none.</summary>
    public ShellContainer? Container { get; init; }

    /// <summary>The lower rule's status while a first grant or a wait has real work; null for none (tests).</summary>
    public Func<string, IDisposable>? Preparing { get; init; }

    /// <summary>The view a run streams into (2026-12-06, Item #9; <see cref="RunCommandTool.Watching"/>'s rule); null waits as before.</summary>
    public Func<ProcessSession, IShellRunView?>? Watching { get; init; }

    public ExecuteCodeTool(ShellRunner runner, WorkingDirectory files, CommandGate gate, Interpreters interpreters, Func<AppSettingsData> effective, Random random, string? runsFolder = null)
    {
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        _files = files ?? throw new ArgumentNullException(nameof(files));
        _gate = gate ?? throw new ArgumentNullException(nameof(gate));
        _interpreters = interpreters ?? throw new ArgumentNullException(nameof(interpreters));
        _effective = effective ?? throw new ArgumentNullException(nameof(effective));
        _random = random ?? throw new ArgumentNullException(nameof(random));
        _runsFolder = runsFolder ?? Path.Combine(Path.GetTempPath(), RunsFolderName);
        _runsGiven = runsFolder is not null;
    }

    public override string Name => ToolName;

    /// <summary>What the model reads with the police on (2026-09-22, the default): the script stays under the working directory. Pinned.</summary>
    public const string DescriptionPoliced =
        "Runs a script (python, node or powershell) in a fresh process and returns what it printed; " +
        "it runs in the working directory and may only name paths under it, the same approval as run_command applies, and a denied or refused script must not be retried or worked around.";

    /// <summary><see cref="DescriptionPoliced"/> with the police off (<c>Shell police</c>, 2026-09-22): not a word about where the script may reach. Pinned.</summary>
    public const string DescriptionUnpoliced =
        "Runs a script (python, node or powershell) in a fresh process and returns what it printed; " +
        "the same approval as run_command applies, and a denied script must not be retried or worked around.";

    /// <summary>The description the police picks, read at each look.</summary>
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

    /// <summary>The languages the model may name right now: the setting's, whose interpreter is found, in <see cref="CodeLanguages.Names"/> order.</summary>
    public IReadOnlyList<string> AvailableLanguages => _interpreters.AvailableLanguages(CodeLanguages.Resolve(_effective())).Select(CodeLanguages.Name).ToList();

    public override JsonElement JsonSchema
    {
        get
        {
            var languages = AvailableLanguages;
            var effective = _effective();
            int cap = Math.Clamp(effective.ShellCodeTimeoutSeconds, AppSettingsData.MinShellCodeTimeoutSeconds, AppSettingsData.MaxShellCodeTimeoutSeconds);
            bool police = effective.ShellPolice;
            string key = string.Join(",", languages) + "|" + cap.ToString(CultureInfo.InvariantCulture) + (police ? "|police" : "");
            if (_schema.ValueKind == JsonValueKind.Undefined || !string.Equals(key, _schemaKey, StringComparison.Ordinal))
            {
                _schema = SchemaFor(languages, cap, police);
                _schemaKey = key;
            }

            return _schema;
        }
    }

    /// <summary>The <c>code</c> property's description: the script alone. Pinned.</summary>
    public const string CodeDescription = "The script; print what you want back.";

    /// <summary>What the <c>code</c> property's description gains with the police on (2026-09-22): the one rule a script must keep. Pinned.</summary>
    public const string CodeDescriptionPolicedSuffix = " Every path in it must stay under the working directory.";

    /// <summary>The schema over the languages offered; with <paramref name="police"/> the <c>code</c> property ends with <see cref="CodeDescriptionPolicedSuffix"/> (2026-09-22). Pinned.</summary>
    public static JsonElement SchemaFor(IReadOnlyList<string> languages, int defaultTimeout, bool police = true)
    {
        ArgumentNullException.ThrowIfNull(languages);
        string names = string.Join(", ", languages.Select(l => "\"" + l + "\""));
        string code = CodeDescription + (police ? CodeDescriptionPolicedSuffix : "");
        return ToolSchema.Parse(
            $$"""
            {
              "type": "object",
              "properties": {
                "language": { "type": "string", "enum": [{{names}}], "description": "Which interpreter runs the script." },
                "code": { "type": "string", "description": "{{code}}" },
                "timeout": { "type": "integer", "description": "Seconds before the script is stopped, {{AppSettingsData.MinShellCodeTimeoutSeconds}} to {{AppSettingsData.MaxShellCodeTimeoutSeconds}} (default {{defaultTimeout}})." }
              },
              "required": ["language", "code"]
            }
            """);
    }

    protected override async ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        var effective = _effective();
        string code = ToolArguments.ReadString(arguments, CodeArgument);
        if (code.Trim().Length == 0)
        {
            return ShellText.CodeRequired;
        }

        string languageText = ToolArguments.ReadString(arguments, LanguageArgument).Trim();
        if (!CodeLanguages.TryParse(languageText, out var language))
        {
            return FileText.BadChoice(LanguageArgument, languageText, string.Join(", ", CodeLanguages.Names));
        }

        if (!CodeLanguages.Resolve(effective).Contains(language))
        {
            return ShellText.LanguageNotEnabled(CodeLanguages.Name(language));
        }

        if (_interpreters.Locate(language) is not { } executable)
        {
            return ShellText.LanguageNotInstalled(language);
        }

        if (!ToolArguments.TryReadInt32(arguments, TimeoutArgument, out int? timeoutSeconds, out _)
            || (timeoutSeconds is { } given && (given < AppSettingsData.MinShellCodeTimeoutSeconds || given > AppSettingsData.MaxShellCodeTimeoutSeconds)))
        {
            return ShellText.BadTimeout(AppSettingsData.MinShellCodeTimeoutSeconds, AppSettingsData.MaxShellCodeTimeoutSeconds);
        }

        int seconds = timeoutSeconds ?? Math.Clamp(effective.ShellCodeTimeoutSeconds, AppSettingsData.MinShellCodeTimeoutSeconds, AppSettingsData.MaxShellCodeTimeoutSeconds);
        var timeout = TimeSpan.FromSeconds(seconds);
        int maxChars = Math.Clamp(effective.ShellOutputMaxChars, AppSettingsData.MinShellOutputMaxChars, AppSettingsData.MaxShellOutputMaxChars);
        string name = CodeLanguages.Name(language);
        string firstLine = ShellText.FirstLine(code);

        string workingDirectory;
        try
        {
            workingDirectory = _files.EnsureExists();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return FileText.CouldNot("create", _files.Root, ex.Message);
        }

        var request = new CommandRequest(name, code, [ShellText.ScriptPrefix(name)], IsScript: true);
        // The forbidden strings first (Shell police forbidden, 2026-10-03), anywhere in the script, under the police's own switch, while they're
        // in its jurisdiction (2026-12-04, the user's ask; so are the database and admin tripwires below).
        if (ShellPoliceChecks.Covers(effective, PoliceJurisdiction.Strings) && ForbiddenStrings.Find(code, effective.ShellPoliceForbiddenStrings) is { } forbidden)
        {
            DiagnosticLog.Info(ShellKinds.Category, ShellText.ForbiddenLogLine(request, forbidden));
            _gate.NoteRefused(request);
            return new ToolShownResult(ShellText.Forbidden, ShellText.ForbiddenShown(forbidden));
        }

        // The trusted files' tripwire (2026-10-22, the fix plan's D8): a script naming .git, .neon, .claude or .mcp.json (2026-11-02, review
        // P12-2), the project file, the app's home or its install. It runs at the root, and it's read as a script (2026-11-04, review P14-3).
        if (effective.ShellPolice && ShellPoliceChecks.TrustedIn(request, code, null, _files.Root, _files, isScript: true, ShellPoliceChecks.Covers(effective, PoliceJurisdiction.ProjectFile)) is { } trusted)
        {
            _gate.NoteRefused(request);
            return new ToolShownResult(trusted.ModelText, trusted.Shown ?? trusted.ModelText);
        }

        // The SQLite police (2026-10-05), under Shell police while the SQLite tools are on: a script that reaches SQLite is refused whatever the policy.
        if (ShellPoliceChecks.Covers(effective, PoliceJurisdiction.Databases) && _files.Databases?.Invoke() is { } databases && SqlitePolice.Find(code, script: true, databases) is { } sqlite)
        {
            var (result, shown) = ShellText.FileDatabasePoliced(request, databases, sqlite, null);   // DuckDB's family too since 2026-10-25
            _gate.NoteRefused(request);
            return new ToolShownResult(result, shown);
        }

        // The server-database police (2026-10-05): a script that reaches a server family whose tools are on is refused whatever the policy.
        if (ShellPoliceChecks.Covers(effective, PoliceJurisdiction.Databases) && _files.ServerDatabases?.Invoke() is { } servers && ServerDatabasePolice.Find(code, servers) is { } server)
        {
            DiagnosticLog.Info(ShellKinds.Category, ShellText.ServerDatabaseLogLine(request, server.Family, server.Token, null));
            _gate.NoteRefused(request);
            return new ToolShownResult(ShellText.ServerDatabasePoliced(ServerDatabasePolice.FamilyOf(servers, server.Family)), ShellText.ServerDatabaseShown(server.Family, server.Token, null));
        }

        // The admin police (2026-10-15, the admin-tools plan): a script that changes a service, a task or the directory while their tools are on.
        if (ShellPoliceChecks.Covers(effective, PoliceJurisdiction.Admin) && _files.AdminFamilies?.Invoke() is { } admin && AdminPolice.Find(code, admin) is { } changed)
        {
            DiagnosticLog.Info(ShellKinds.Category, ShellText.AdminLogLine(request, changed.Family, changed.Token, null));
            _gate.NoteRefused(request);
            return new ToolShownResult(ShellText.AdminPoliced(changed.Family), ShellText.AdminShown(changed.Family, changed.Token, null));
        }

        // The script files the code runs, read as a line's are (2026-10-24, the database review's Q3).
        if (ShellPoliceChecks.CodeScripts(request, code, workingDirectory, _files, effective) is { } scripted)
        {
            _gate.NoteRefused(request);
            return scripted.Shown is { } shown ? new ToolShownResult(scripted.ModelText, shown) : (object)scripted.ModelText;
        }

        // The police before the gate (Shell police, 2026-09-22): a script naming a path outside the working directory is refused, and the pane is never asked about it.
        if (effective.ShellPolice && PathPolice.Judge(code, _files, workingDirectory, isScript: true) is { } outside)
        {
            DiagnosticLog.Info(ShellKinds.Category, ShellText.PolicedLogLine(request, outside));
            _gate.NoteRefused(request);
            return ShellText.OutsidePath(outside);
        }

        var verdict = await _gate.JudgeAsync(request, cancellationToken).ConfigureAwait(false);
        if (!verdict.Allowed)
        {
            return verdict.Error;
        }

        // The containment (2026-11-30, the shell sandboxing plan), prepared first: an isolated script goes into the container's own Temp, which
        // the container can read, before the start; a refusal here leaves no run folder to delete.
        var containment = ShellContainment.From(effective, request, _files);
        // A PowerShell script that opens a URL or file in its app, judged whole (2026-12-03, the review's #4): the runner reads only its label.
        if (containment.Backend == ShellBackend.AppContainer && language == CodeLanguage.PowerShell && ShellContainment.ShellOpenRefusal(code, ShellKind.PowerShell) is { } open)
        {
            _gate.NoteRefused(request);
            return open;
        }

        if (await ShellContainer.PrepareOrRefuseAsync(Container, containment, Preparing, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            // A cancel while it set up is the turn's stop, as /cmd's (2026-12-03, the review's #54), never a refusal for the model.
            cancellationToken.ThrowIfCancellationRequested();
            return refused;
        }

        string runsFolder = RunsFolderFor(containment);
        if (containment.Prepared is not null)
        {
            // The container can write its own Temp: a link it planted as the runs folder would carry the app's writes out (2026-12-03, the review's #51).
            try
            {
                ContainerLinks.Unlink(runsFolder);
            }
            catch (IOException ex)
            {
                return ShellText.CouldNotWriteScript(ex.Message);
            }
        }

        bool sweep;
        lock (_sweptFolders)
        {
            sweep = _sweptFolders.Add(runsFolder);
        }

        if (sweep)
        {
            SweepLeftovers(runsFolder, DateTime.UtcNow);
        }

        string id = ShellRunner.NewId(_random, IdPrefix);
        string runFolder = Path.Combine(runsFolder, id);
        var files = CodeLaunch.Files(language, code);
        try
        {
            Directory.CreateDirectory(runFolder);
            if (ContainerLinks.IsLink(runFolder))
            {
                throw new IOException("a link stands where the run folder goes: " + runFolder);   // the catch takes the link out, never what it points at
            }

            // A BOM for PowerShell alone: 5.1 reads a .ps1 without one as ANSI, and an é in the script would come out wrong; python and node take plain UTF-8.
            var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: language == CodeLanguage.PowerShell);
            // A new file only (2026-12-03, the review's #95): a file or link already there is never written through.
            using (var script = new FileStream(Path.Combine(runFolder, files.ScriptName), FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(script, encoding))
            {
                writer.Write(files.ScriptText);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // The run folder is created above, before the try/finally below that deletes it (2026-10-22, the shell-review fixes: a write
            // failure returned here and left the folder for the day-later sweep).
            TryDelete(runFolder);
            return ShellText.CouldNotWriteScript(ex.Message);
        }

        try
        {
            ProcessSession session;
            try
            {
                session = _runner.Start(CodeLaunch.For(language, executable, runFolder, files.ScriptName, workingDirectory, firstLine) with { Containment = containment }, id, owner: ForegroundOwner.ExecuteCode);
            }
            catch (ShellStartException ex)
            {
                return ex.Message;
            }

            await using (session.ConfigureAwait(false))
            {
                // The view (2026-12-06, Item #9) folds in its own finally, inside the session's block, so ahead of its disposal and the result.
                var view = Watching?.Invoke(session);
                long cursor = 0;
                // The last draw takes the streams' unfinished lines too (2026-12-08, review fix #69): a prompt with no newline the result shows.
                void Draw(bool last = false) => view?.Lines(last ? [.. session.Output.Since(cursor, out cursor), .. session.Output.Unfinished()] : session.Output.Since(cursor, out cursor));
                try
                {
                    session.CloseInput();
                    bool exited;
                    try
                    {
                        exited = view is null
                            ? await session.WaitAsync(timeout, cancellationToken).ConfigureAwait(false)
                            : await session.WatchAsync(timeout, ProcessSession.DrawInterval, () => Draw(), cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        session.TryClaimEnd();   // never moved: execute_code's runs stay (ProcessRegistry.Background refuses them)
                        session.Kill();
                        DiagnosticLog.Info(ShellKinds.Category, ShellText.ScriptLogLine(name, firstLine, ShellText.Tagged("canceled after " + ShellText.Elapsed(session.Elapsed), session.Isolated), session.Output.TotalChars));
                        throw;
                    }

                    if (!exited)
                    {
                        session.Kill();
                        await session.WaitAsync(RunCommandTool.KillGrace, CancellationToken.None).ConfigureAwait(false);
                    }

                    string header = exited
                        ? ShellText.ScriptEndHeader(session, name, firstLine)
                        : ShellText.WithLimit(ShellText.Tagged(ShellText.ScriptTimedOutHeader(name, timeout, firstLine), session.Isolated), session.LimitHit);
                    var lines = session.Output.Snapshot(out long dropped);
                    string body = ShellText.Body(lines, dropped);
                    string? spill = body.Length > maxChars ? ShellPoliceChecks.Spill(_files.Root, id, body, Spilled) : null;
                    DiagnosticLog.Info(ShellKinds.Category, ShellText.ScriptLogLine(name, firstLine, exited ? ShellText.EndOutcome(session) : ShellText.Tagged("timed out after " + ShellText.Elapsed(timeout), session.Isolated), body.Length));
                    return ShellText.Finished(session, ShellText.Result(header, lines, maxChars, spill, dropped));
                }
                finally
                {
                    if (view is not null)
                    {
                        Draw(last: true);
                        view.Ended();
                    }
                }
            }
        }
        finally
        {
            TryDelete(runFolder);
        }
    }

    /// <summary>
    /// Where this run's folder goes (2026-11-30, the shell sandboxing plan's §4): an injected folder (the tests') always; under an AppContainer the
    /// container's own <c>Temp</c>, which it can read and write; otherwise the temp folder's <see cref="RunsFolderName"/>, as before (a Mac's
    /// Seatbelt profile allows <c>$TMPDIR</c>, so it stays).
    /// </summary>
    internal string RunsFolderFor(ShellContainment containment) =>
        !_runsGiven && containment.Prepared is { } prepared ? Path.Combine(prepared.TempFolder, RunsFolderName) : _runsFolder;

    /// <summary>
    /// The run folders a crash, or a child still holding a file, left under <paramref name="runsFolder"/> (2026-10-12, the shell
    /// review: each run deletes its own, but nothing ever took one that stayed): every <c>code_…</c> folder last written more than
    /// <see cref="LeftoverAge"/> before <paramref name="now"/>, once a process, at its first run. Its age alone is safe (2026-10-20, the code
    /// review, the user's call: an owner record kept in each folder for a script running past a day was taken out again, since none can):
    /// a run is stopped at its timeout, which is capped at <see cref="AppSettingsData.MaxShellCodeTimeoutSeconds"/> (an hour), its group
    /// killed, and its folder removed as it ends; a script writing into its folder only makes it look younger. So a folder a day old is never
    /// a live run's, whichever copy of the app sweeps it; what a killed run's stray child still holds is the leftover this takes.
    /// </summary>
    public static void SweepLeftovers(string runsFolder, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(runsFolder);
        try
        {
            // Never through a link (2026-12-03, the review's #100): the container could point one at a folder of yours.
            if (!Directory.Exists(runsFolder) || ContainerLinks.IsLink(runsFolder))
            {
                return;
            }

            foreach (string folder in Directory.EnumerateDirectories(runsFolder, IdPrefix + "*"))
            {
                if (ContainerLinks.IsLink(folder))
                {
                    continue;
                }

                if (now - Directory.GetLastWriteTimeUtc(folder) > LeftoverAge)
                {
                    TryDelete(folder);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Debug(ShellKinds.Category, $"could not sweep {runsFolder} ({ex.Message})");
        }
    }

    private static void TryDelete(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A child still holding a file: the temp folder is the OS's to sweep.
            DiagnosticLog.Debug(ShellKinds.Category, $"could not remove {folder} ({ex.Message})");
        }
    }
}

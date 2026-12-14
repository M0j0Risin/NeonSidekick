using System.Text.RegularExpressions;
using NeonSidekick.Diagnostics;
using NeonSidekick.Files;
using NeonSidekick.Settings;

namespace NeonSidekick.Shell;

/// <summary>
/// What the police refused a line with: <paramref name="ModelText"/> the model is told, <paramref name="Shown"/> the user's 👮
/// line — null for an outside path, whose refusal is one sentence for both.
/// </summary>
public sealed record ShellPoliceRefusal(string ModelText, string? Shown);

/// <summary>
/// What the shell police checks (2026-12-04, the user's ask): <see cref="OutsideAndTrustedPaths"/> always while it is on, the other four each
/// switchable (<see cref="AppSettingsData.ShellPoliceProjectFile"/>, <see cref="AppSettingsData.ShellPoliceStrings"/>,
/// <see cref="AppSettingsData.ShellPoliceDatabases"/>, <see cref="AppSettingsData.ShellPoliceAdmin"/>). The detective's program watch is how it
/// enforces, not an area it covers.
/// </summary>
public enum PoliceJurisdiction
{
    /// <summary>
    /// A path outside the working directory and the app's trusted paths (<c>.git</c>, <c>.neon</c>, Claude Code's files, the home, the install,
    /// a repo's skills): the one required jurisdiction, always while the police is on (2026-12-04, the user's ask: Paths and Trusted files merged
    /// once the project file left the trusted files).
    /// </summary>
    OutsideAndTrustedPaths,

    /// <summary>The forbidden strings: above the project file since 2026-12-09 (Item #14, the user's ask), the checklist's order, which casts its rows to this.</summary>
    Strings,

    /// <summary>The project file (2026-12-04, the user's ask: out of the trusted files, its own switch, which the file tools' ask follows too).</summary>
    ProjectFile,
    Databases,
    Admin,
}

/// <summary>
/// The police before the gate, in their order (2026-10-09, lifted out of <c>run_command</c> for <c>/cmd</c>, the user's ask: the
/// user's own line passes the same checks): the forbidden strings (<see cref="ForbiddenStrings"/>), the SQLite police
/// (<see cref="SqlitePolice"/>, while the SQLite tools are on), the server-database police (<see cref="ServerDatabasePolice"/>,
/// while a server family's tools are on) and a path outside the working directory (<see cref="PathPolice"/>) — all under the
/// <c>Shell › Police</c> switch and whatever the policy. Each refusal logs its line; noting it for the gate's refusals is the caller's.
/// </summary>
public static partial class ShellPoliceChecks
{
    /// <summary>
    /// Whether the police enforces <paramref name="jurisdiction"/> under <paramref name="effective"/> (2026-12-04, the user's ask): never with the
    /// police off; the outside and trusted paths always while it is on; the others while their switch is on. Every check site asks it. Pure.
    /// </summary>
    public static bool Covers(AppSettingsData effective, PoliceJurisdiction jurisdiction)
    {
        ArgumentNullException.ThrowIfNull(effective);
        return effective.ShellPolice && jurisdiction switch
        {
            PoliceJurisdiction.ProjectFile => effective.ShellPoliceProjectFile,
            PoliceJurisdiction.Strings => effective.ShellPoliceStrings,
            PoliceJurisdiction.Databases => effective.ShellPoliceDatabases,
            PoliceJurisdiction.Admin => effective.ShellPoliceAdmin,
            _ => true,
        };
    }

    /// <summary>Whether <paramref name="jurisdiction"/> is always checked while the police is on (the outside and trusted paths): the checklist's locked row.</summary>
    public static bool Always(PoliceJurisdiction jurisdiction) => jurisdiction is PoliceJurisdiction.OutsideAndTrustedPaths;

    /// <summary>The switchable jurisdictions, in the checklist's order.</summary>
    public static readonly PoliceJurisdiction[] Switchable = [PoliceJurisdiction.Strings, PoliceJurisdiction.ProjectFile, PoliceJurisdiction.Databases, PoliceJurisdiction.Admin];

    /// <summary>Whether <paramref name="data"/>'s switch for a switchable <paramref name="jurisdiction"/> is on (true for the always-on ones).</summary>
    public static bool SwitchOn(AppSettingsData data, PoliceJurisdiction jurisdiction)
    {
        ArgumentNullException.ThrowIfNull(data);
        return jurisdiction switch
        {
            PoliceJurisdiction.ProjectFile => data.ShellPoliceProjectFile,
            PoliceJurisdiction.Strings => data.ShellPoliceStrings,
            PoliceJurisdiction.Databases => data.ShellPoliceDatabases,
            PoliceJurisdiction.Admin => data.ShellPoliceAdmin,
            _ => true,
        };
    }

    /// <summary>Sets <paramref name="data"/>'s switch for a switchable <paramref name="jurisdiction"/>; the always-on ones have none.</summary>
    public static void SetSwitch(AppSettingsData data, PoliceJurisdiction jurisdiction, bool on)
    {
        ArgumentNullException.ThrowIfNull(data);
        switch (jurisdiction)
        {
            case PoliceJurisdiction.ProjectFile:
                data.ShellPoliceProjectFile = on;
                break;
            case PoliceJurisdiction.Strings:
                data.ShellPoliceStrings = on;
                break;
            case PoliceJurisdiction.Databases:
                data.ShellPoliceDatabases = on;
                break;
            case PoliceJurisdiction.Admin:
                data.ShellPoliceAdmin = on;
                break;
        }
    }

    /// <summary>
    /// The first check <paramref name="command"/> fails, run from <paramref name="workdir"/>; null when it passes them all, or the police are off.
    /// <paramref name="missingScriptsPass"/> lets a script that isn't there yet through (<see cref="ScriptChecks"/>).
    /// </summary>
    public static ShellPoliceRefusal? Judge(CommandRequest request, string command, string workdir, WorkingDirectory files, AppSettingsData effective, bool missingScriptsPass = false)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(workdir);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(effective);
        if (!effective.ShellPolice)
        {
            return null;
        }

        // The forbidden strings first (Shell › Police forbidden, 2026-10-03): the model is told it was refused, never which string. Only while
        // they're in the police's jurisdiction (2026-12-04).
        if (Covers(effective, PoliceJurisdiction.Strings) && ForbiddenStrings.Find(command, effective.ShellPoliceForbiddenStrings) is { } forbidden)
        {
            DiagnosticLog.Info(ShellKinds.Category, ShellText.ForbiddenLogLine(request, forbidden));
            return new ShellPoliceRefusal(ShellText.Forbidden, ShellText.ForbiddenShown(forbidden));
        }

        // The line's script files, read once for every police and only if one needs them (2026-10-12).
        // The database and admin tripwires only while they're in the police's jurisdiction (2026-12-04, the user's ask). The delegates stay set:
        // the file tools' write guard reads Databases too, and isn't the police.
        var scripts = new Lazy<IReadOnlyList<(string Name, string Text)>>(() => SqlitePolice.ScriptFiles(command, workdir, files.Root));
        bool policeDatabases = Covers(effective, PoliceJurisdiction.Databases);
        var databases = policeDatabases ? files.Databases?.Invoke() : null;
        var servers = policeDatabases ? files.ServerDatabases?.Invoke() : null;
        var admin = Covers(effective, PoliceJurisdiction.Admin) ? files.AdminFamilies?.Invoke() : null;
        if (ScriptChecks(request, command, workdir, files, effective, scripts, missingScriptsPass) is { } scripted)
        {
            return scripted;
        }

        // The SQLite police (2026-10-05, the user's call), while the SQLite tools are on: a line, or a script
        // file it runs, that reaches SQLite is refused whatever the policy, so a database is reached only through the sqlite_ tools.
        if (databases is not null && SqlitePolice.Judge(command, scripts, databases) is { } sqlite)
        {
            // DuckDB's family through the same rule since 2026-10-25: the words follow the guard.
            var (result, shown) = ShellText.FileDatabasePoliced(request, databases, sqlite.Token, sqlite.File);
            return new ShellPoliceRefusal(result, shown);
        }

        // The server-database police (2026-10-05, SQLite's rule mirrored): while a server family's tools are on, a line, or a script
        // file it runs, that reaches one (its clients, its drivers, its connections' hosts) is refused whatever the policy.
        if (servers is not null && ServerDatabasePolice.Judge(command, scripts, servers) is { } server)
        {
            DiagnosticLog.Info(ShellKinds.Category, ShellText.ServerDatabaseLogLine(request, server.Family, server.Token, server.File));
            return new ShellPoliceRefusal(ShellText.ServerDatabasePoliced(ServerDatabasePolice.FamilyOf(servers, server.Family)), ShellText.ServerDatabaseShown(server.Family, server.Token, server.File));
        }

        // The admin police (2026-10-15, the admin-tools plan): while the services, tasks or directory tools are on, a line, or a script file it
        // runs, that changes one of them is refused whatever the policy; the families' tools (their checks, their pane) are the one way.
        if (admin is not null && AdminPolice.Judge(command, scripts, admin) is { } changed)
        {
            DiagnosticLog.Info(ShellKinds.Category, ShellText.AdminLogLine(request, changed.Family, changed.Token, changed.File));
            return new ShellPoliceRefusal(ShellText.AdminPoliced(changed.Family), ShellText.AdminShown(changed.Family, changed.Token, changed.File));
        }

        // A line naming a path outside the working directory (Shell police, 2026-09-22): refused, the pane never asked about it.
        if (PathPolice.Judge(command, files, workdir, isScript: false, request.Kind) is { } outside)
        {
            DiagnosticLog.Info(ShellKinds.Category, ShellText.PolicedLogLine(request, outside));
            return new ShellPoliceRefusal(ShellText.OutsidePath(outside), null);
        }

        return null;
    }

    /// <summary>
    /// What every police reads past the line itself (2026-10-22, review L4): a script the line runs that isn't there yet (the line writes
    /// it, then runs it), one too big to read — refused under the police whatever else is on, since the forbidden strings and the trusted
    /// files read scripts too — the forbidden strings in a script, and the trusted files in the line and its scripts (the fix plan's D8).
    /// Shared with <c>process</c>'s writes. Null when they all pass.
    /// <para>
    /// <paramref name="missingScriptsPass"/> (2026-10-24, the user's report: a Ralph plan whose Step 1 writes <c>hello_world.py</c> and whose
    /// <c>verify:</c> runs it was refused before it started) skips only the missing-script refusal, every other check still read. Only the Ralph
    /// start's pre-check passes true, where nothing runs: each check run asks again without it, after <c>RalphVerifier.NotThereYet</c>.
    /// </para>
    /// </summary>
    public static ShellPoliceRefusal? ScriptChecks(CommandRequest request, string command, string workdir, WorkingDirectory files, AppSettingsData effective, Lazy<IReadOnlyList<(string Name, string Text)>>? scripts = null, bool missingScriptsPass = false)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(effective);
        if (!effective.ShellPolice)
        {
            return null;
        }

        scripts ??= new Lazy<IReadOnlyList<(string Name, string Text)>>(() => SqlitePolice.ScriptFiles(command, workdir, files.Root));
        ShellKinds.TryParse(request.Kind, out var shell);   // the line's own shell reads its substitutions (2026-12-14, review #8)
        if (!missingScriptsPass && SqlitePolice.MissingScripts(command, workdir, files.Root, shell) is [var missing, ..])
        {
            DiagnosticLog.Info(ShellKinds.Category, ShellText.ScriptMissingLogLine(request, missing));
            return new ShellPoliceRefusal(ShellText.ScriptMissing(missing), null);
        }

        if (SqlitePolice.OversizedScript(command, workdir, files.Root) is { } oversized)
        {
            DiagnosticLog.Info(ShellKinds.Category, ShellText.ScriptTooLargeLogLine(request, oversized));
            return new ShellPoliceRefusal(ShellText.ScriptTooLarge(SqlitePolice.MaxScriptBytes), ShellText.ScriptTooLargeShown(oversized));
        }

        // The early exit, the missing script and the oversized one stay on the police alone: they serve every jurisdiction's reading, the
        // always-on trusted files' too (2026-12-04). The strings in a script only while they're in the jurisdiction.
        foreach (var (name, text) in Covers(effective, PoliceJurisdiction.Strings) ? scripts.Value : [])
        {
            if (ForbiddenStrings.Find(text, effective.ShellPoliceForbiddenStrings) is { } forbidden)
            {
                DiagnosticLog.Info(ShellKinds.Category, ShellText.ForbiddenLogLine(request, forbidden));
                return new ShellPoliceRefusal(ShellText.Forbidden, ShellText.ForbiddenShown(forbidden));
            }
        }

        bool projectFile = Covers(effective, PoliceJurisdiction.ProjectFile);
        if (TrustedIn(request, command, null, workdir, files, request.IsScript, projectFile) is { } named)
        {
            return named;
        }

        foreach (var (name, text) in scripts.Value)
        {
            if (TrustedIn(request, text, name, workdir, files, isScript: true, projectFile) is { } inScript)
            {
                return inScript;
            }
        }

        return null;
    }

    /// <summary>
    /// The trusted files' tripwire over one text, and the words it says back, the one helper for a line, a script file and <c>execute_code</c>'s own check before its run (2026-11-04, review P14-3). A relative word means what it means from <paramref name="workdir"/> (reviews P8-3, P16-1). Null when it passes, or with no facts set.
    /// <paramref name="projectFile"/>: whether the project file is in the police's jurisdiction (2026-12-04, <see cref="PoliceJurisdiction.ProjectFile"/>).
    /// </summary>
    public static ShellPoliceRefusal? TrustedIn(CommandRequest request, string text, string? file, string workdir, WorkingDirectory files, bool isScript, bool projectFile = true)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(files);
        if (TrustedFilesPolice.For(files.Root, workdir) is not { } guard || TrustedFilesPolice.Find(text, guard with { ProjectFile = projectFile }, out var finding, request.Kind, isScript) is not { } named)
        {
            return null;
        }

        DiagnosticLog.Info(ShellKinds.Category, ShellText.TrustedLogLine(request, named, file));
        return new ShellPoliceRefusal(ShellText.TrustedPolicedFor(named, finding, projectFileFree: !projectFile), ShellText.TrustedShown(named, file, finding));
    }

    /// <summary>
    /// What the police read past an <c>execute_code</c> script (2026-10-24, the database review's Q3: the script itself was judged, the files it
    /// runs never read): the script files its code names, as a line's are (<see cref="ScriptChecks"/>, a missing one passing — the code may
    /// write it first), and each one under the SQLite, server-database and admin police. Null when they all pass.
    /// </summary>
    public static ShellPoliceRefusal? CodeScripts(CommandRequest request, string code, string workdir, WorkingDirectory files, AppSettingsData effective)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(code);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(effective);
        if (!effective.ShellPolice)
        {
            return null;
        }

        var scripts = new Lazy<IReadOnlyList<(string Name, string Text)>>(() => SqlitePolice.ScriptFiles(code, workdir, files.Root));
        if (ScriptChecks(request, code, workdir, files, effective, scripts, missingScriptsPass: true) is { } scripted)
        {
            return scripted;
        }

        bool policeDatabases = Covers(effective, PoliceJurisdiction.Databases);   // the jurisdiction (2026-12-04)
        var databases = policeDatabases ? files.Databases?.Invoke() : null;
        var servers = policeDatabases ? files.ServerDatabases?.Invoke() : null;
        var admin = Covers(effective, PoliceJurisdiction.Admin) ? files.AdminFamilies?.Invoke() : null;
        foreach (var (name, text) in databases is null && servers is null && admin is null ? [] : scripts.Value)
        {
            if (databases is not null && SqlitePolice.Find(text, script: true, databases) is { } sqlite)
            {
                var (result, shown) = ShellText.FileDatabasePoliced(request, databases, sqlite, name);
                return new ShellPoliceRefusal(result, shown);
            }

            if (servers is not null && ServerDatabasePolice.Find(text, servers) is { } server)
            {
                DiagnosticLog.Info(ShellKinds.Category, ShellText.ServerDatabaseLogLine(request, server.Family, server.Token, name));
                return new ShellPoliceRefusal(ShellText.ServerDatabasePoliced(ServerDatabasePolice.FamilyOf(servers, server.Family)), ShellText.ServerDatabaseShown(server.Family, server.Token, name));
            }

            if (admin is not null && AdminPolice.Find(text, admin) is { } changed)
            {
                DiagnosticLog.Info(ShellKinds.Category, ShellText.AdminLogLine(request, changed.Family, changed.Token, name));
                return new ShellPoliceRefusal(ShellText.AdminPoliced(changed.Family), ShellText.AdminShown(changed.Family, changed.Token, name));
            }
        }

        return null;
    }

    /// <summary>How many spill files <see cref="Spill"/> keeps; the oldest beyond go when it writes one.</summary>
    public const int SpillKept = 50;

    /// <summary>
    /// The whole output into <c>.neon\shell\&lt;id&gt;.log</c> under <paramref name="root"/> (<see cref="ShellText.SpillFolderName"/>; <c>.shell</c> until
    /// 2026-10-21, the user's ask: one app folder in the working directory) (<c>run_command</c>'s, <c>execute_code</c>'s and
    /// <c>/cmd</c>'s cut output); the relative path, or null when it could not be written (logged). Since 2026-10-12 (the shell
    /// review: the folder grew a file a long run, for good, in what is often the user's repository) it keeps the newest
    /// <see cref="SpillKept"/> and holds a <c>.gitignore</c> of <c>*</c>, so <c>git status</c> never lists it. Since 2026-10-19 (the second
    /// shell review: a repository's own <c>.shell</c> folder lost its older logs and was hidden from git) only the app's own logs
    /// (<see cref="IsSpillName"/>) are counted and deleted, and the <c>.gitignore</c> goes only into a folder holding nothing else.
    /// </summary>
    public static string? Spill(string root, string id, string body)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(body);
        string relative = Path.Combine(ShellText.SpillFolderName, id + ".log");
        string folder = Path.Combine(root, ShellText.SpillFolderName);
        try
        {
            // Never through a link that leads out of the working directory (2026-10-22, review L6: a .neon link sent the spill elsewhere).
            if (WorkingDirectory.LinkEscape(root, Path.Combine(folder, id + ".log"), WorkingDirectory.RealLinkTarget) is not null)
            {
                DiagnosticLog.Warn(ShellKinds.Category, $"{id}: {relative} not written: a link on its way leads outside the working directory");
                return null;
            }

            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, id + ".log"), body);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            DiagnosticLog.Warn(ShellKinds.Category, $"{id}: could not write {relative} ({ex.Message})");
            return null;
        }

        Tidy(folder);
        return relative;
    }

    /// <summary>
    /// <see cref="Spill(string, string, string)"/> that tells <paramref name="spilled"/> the written log's full path (2026-11-26, the review's #5: a private
    /// conversation deletes its spill logs at its end), joined with the same <paramref name="root"/> it was written under, so a later <c>/cd</c> can't
    /// move it. A listener's throw never fails the run.
    /// </summary>
    public static string? Spill(string root, string id, string body, Action<string>? spilled)
    {
        string? relative = Spill(root, id, body);
        if (relative is not null && spilled is not null)
        {
            try
            {
                spilled(Path.Combine(root, relative));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                DiagnosticLog.Warn(ShellKinds.Category, Files.FileText.CreatedListenerFailedLogLine(ex.GetType().Name), ex);
            }
        }

        return relative;
    }

    /// <summary>
    /// Whether <paramref name="fileName"/> is a spill this app writes: <c>run_</c>, <c>proc_</c>, <c>code_</c> or <c>cmd_</c> and six hex
    /// digits (<see cref="ShellRunner.NewId"/>), then <c>.log</c>. Pinned against each prefix.
    /// </summary>
    public static bool IsSpillName(string fileName) => SpillNamePattern().IsMatch(fileName);

    [GeneratedRegex(@"^(?:run|proc|code|cmd)_[0-9a-f]{6}\.log$", RegexOptions.CultureInvariant)]
    private static partial Regex SpillNamePattern();

    /// <summary>The spill folder's <c>.gitignore</c> written when missing and nothing but spills is there, and the spills past <see cref="SpillKept"/> deleted, oldest first; each failure is logged and the rest go on.</summary>
    private static void Tidy(string folder)
    {
        FileInfo[] files;
        bool hasFolders;
        try
        {
            var directory = new DirectoryInfo(folder);
            files = directory.GetFiles();
            hasFolders = directory.EnumerateDirectories().Any();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            DiagnosticLog.Debug(ShellKinds.Category, $"could not tidy {folder} ({ex.Message})");
            return;
        }

        string ignore = Path.Combine(folder, ".gitignore");
        if (!hasFolders && files.All(f => IsSpillName(f.Name)))
        {
            try
            {
                File.WriteAllText(ignore, "*\n");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                DiagnosticLog.Debug(ShellKinds.Category, $"could not write {ignore} ({ex.Message})");
            }
        }

        foreach (var old in files.Where(f => IsSpillName(f.Name)).OrderByDescending(f => f.LastWriteTimeUtc).Skip(SpillKept))
        {
            try
            {
                old.Delete();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                DiagnosticLog.Debug(ShellKinds.Category, $"could not delete {old.FullName} ({ex.Message})");
            }
        }
    }
}

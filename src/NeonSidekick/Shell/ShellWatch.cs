using NeonSidekick.Diagnostics;
using NeonSidekick.Files;
using NeonSidekick.Llm.Tools;

namespace NeonSidekick.Shell;

/// <summary>What the watch found in a program a command started: the family, the entry or token that tripped it, the program, and the words for the model and the user.</summary>
public sealed record WatchHit(string Family, string Entry, string Program, string ModelText, string Shown);

/// <summary>Who stopped a command besides a kill (2026-11-30): nobody, or the descendant watch.</summary>
public enum ShellStop
{
    None,
    Watch,
}

/// <summary>What the watch reads of one process a job reported: its image and command line, or why it couldn't (gone, refused, an id another program reused).</summary>
public sealed record WatchedProcess(string? Program, string? CommandLine, string Why);

/// <summary>
/// The watch's process-info seam (2026-11-30, the shell sandboxing plan's §2): open a pid the job reported, check it really is in that job
/// (<c>IsProcessInJob</c>: a reported id can be another program's by the time it opens), read its image and command line. The Windows side is
/// <see cref="WindowsJobWatchPort"/>; tests pass a fake, so the judging, the table and the ordering stay covered on both legs.
/// </summary>
public interface IWatchProcesses
{
    /// <summary>The process <paramref name="pid"/> as read, provided it is in <paramref name="job"/>.</summary>
    WatchedProcess Read(int pid, nint job);
}

/// <summary>
/// The descendant watch (2026-11-30, the shell sandboxing plan's §2): process-wide and static, as <c>ChildJob</c>'s kept list is, since the
/// static job closes must reach its table. Every shell job on Windows joins one completion port under a table id (<see cref="Join"/>), whatever
/// <i>Shell police watch</i> says, so the job limits' messages come through it too. With the watch on (the launch's
/// <see cref="ShellContainment.Watch"/>), each process the job reports past its first (the shell, whose line was judged) is opened, checked to
/// be in the job, read and judged by the line-level police; a hit ends the job, the reason written to the entry first so whoever sees the exit
/// sees why. Best effort, said so: Windows doesn't guarantee job messages, and a program runs briefly before it is stopped. A tripwire.
/// <para>
/// Lock order: the kept list's lock (in <c>ChildJob</c>) comes first and this table's second; nothing holding this table's lock takes the kept
/// list's. The watch's lookup, its reason write and the terminate run under this lock, and so does <see cref="Forget"/>'s removal, which
/// <c>ChildJob.Close</c> calls before <c>CloseHandle</c>, so a reused handle value never meets a stale entry.
/// </para>
/// </summary>
public static class ShellWatch
{
    /// <summary>One shell job's entry: its handle, the launch's containment, its session's id, and what the watch or a limit recorded.</summary>
    internal sealed class Entry
    {
        public required nint Job { get; init; }

        public required ShellContainment Containment { get; init; }

        public required string Id { get; init; }

        public bool SeenFirst { get; set; }

        /// <summary>The shell's own pid when its launch said so (<see cref="SetShell"/>), so the watch skips that process and judges the rest.</summary>
        public int? ShellPid { get; set; }

        public WatchHit? Hit { get; set; }

        public ShellLimitHit? Limit { get; set; }
    }

    private static readonly Lock s_table = new();
    private static readonly Dictionary<long, Entry> s_entries = [];
    private static readonly Dictionary<nint, long> s_keys = [];
    private static long s_next;
    private static readonly Dictionary<string, int> s_starts = new(StringComparer.Ordinal);

    /// <summary>
    /// Raised when a container's last job has gone or emptied (an entry removed, or our job's count read zero), with the container id and the
    /// profile folder its containment names: <c>ShellContainer</c> queues that profile's reconcile. Handlers run on the producing thread and
    /// only queue.
    /// </summary>
    public static event Action<string, string?>? ContainerEmptied;

    /// <summary>The process seam the port thread reads through (the tests' fake; <see cref="WindowsJobWatchPort"/> otherwise).</summary>
    internal static IWatchProcesses? Processes { get; set; }

    /// <summary>
    /// Adds <paramref name="job"/> to the table under a fresh id and asks <paramref name="associate"/> to join it to the port under that id
    /// (while the job is still empty, before the child exists); null when done, else why (the entry removed again). The containment's
    /// <see cref="ShellContainment.Watch"/> decides whether its new processes are judged.
    /// </summary>
    internal static string? Join(nint job, ShellContainment containment, string id, Func<nint, long, string?> associate)
    {
        ArgumentNullException.ThrowIfNull(containment);
        ArgumentNullException.ThrowIfNull(associate);
        long key;
        lock (s_table)
        {
            key = ++s_next;
            s_entries[key] = new Entry { Job = job, Containment = containment, Id = id };
            s_keys[job] = key;
        }

        string? error = associate(job, key);
        if (error is not null)
        {
            Remove(job);
        }

        return error;
    }

    /// <summary><see cref="Join"/> over this machine's port (<see cref="WindowsJobWatchPort.Associate"/>); a no-op off Windows.</summary>
    internal static string? JoinHere(nint job, ShellContainment containment, string id) =>
        OperatingSystem.IsWindows() ? Join(job, containment, id, WindowsJobWatchPort.Associate) : null;

    /// <summary>
    /// Removes <paramref name="job"/>'s entry (<c>ChildJob.Close</c> calls it before <c>CloseHandle</c>), raising <see cref="ContainerEmptied"/>
    /// when it was its container's last. A job never joined is a no-op.
    /// </summary>
    internal static void Forget(nint job) => Remove(job);

    private static void Remove(nint job)
    {
        (string Id, string? Profile)? emptied = null;
        lock (s_table)
        {
            if (!s_keys.Remove(job, out long key) || !s_entries.Remove(key, out var entry))
            {
                return;
            }

            if (ContainerOf(entry) is { } container && !s_entries.Values.Any(other => ContainerOf(other) == container))
            {
                emptied = (container, entry.Containment.Isolation?.ProfileFolder);
            }
        }

        if (emptied is { } gone)
        {
            ContainerEmptied?.Invoke(gone.Id, gone.Profile);
        }
    }

    /// <summary>
    /// Names <paramref name="pid"/> as <paramref name="job"/>'s shell (2026-12-03, the review's #5), called just before the shell is assigned to
    /// the job: the watch skips that process by id, instead of taking whichever message comes first as the shell's (a grandchild's message can
    /// arrive first). A job never joined is a no-op.
    /// </summary>
    internal static void SetShell(nint job, int pid)
    {
        lock (s_table)
        {
            if (s_keys.TryGetValue(job, out long key) && s_entries.TryGetValue(key, out var entry))
            {
                entry.ShellPid = pid;
            }
        }
    }

    /// <summary>What the table holds for <paramref name="job"/>: its hit and limit, or nulls for a job never joined.</summary>
    internal static (WatchHit? Hit, ShellLimitHit? Limit) Of(nint job)
    {
        lock (s_table)
        {
            return s_keys.TryGetValue(job, out long key) && s_entries.TryGetValue(key, out var entry) ? (entry.Hit, entry.Limit) : (null, null);
        }
    }

    /// <summary>The jobs of the container <paramref name="containerId"/> that still hold a process, live or kept, read from our own jobs.</summary>
    public static IReadOnlyList<nint> JobsOf(string containerId)
    {
        ArgumentNullException.ThrowIfNull(containerId);
        lock (s_table)
        {
            return [.. s_entries.Values.Where(entry => ContainerOf(entry) == containerId && EmbeddedLlm.ChildJob.HoldsProcesses(entry.Job)).Select(entry => entry.Job)];
        }
    }

    /// <summary>
    /// A start of the container <paramref name="containerId"/> under way, from before its last check until its process is in its job (2026-12-26, the
    /// review's #1): <see cref="JobsOf"/> can't see it yet. Counted, as starts overlap; disposed once.
    /// </summary>
    internal static IDisposable Starting(string containerId)
    {
        ArgumentNullException.ThrowIfNull(containerId);
        lock (s_table)
        {
            s_starts[containerId] = s_starts.GetValueOrDefault(containerId) + 1;
        }

        return new StartHold(containerId);
    }

    /// <summary>How many starts of <paramref name="containerId"/> are under way (<see cref="Starting"/>).</summary>
    public static int StartsOf(string containerId)
    {
        ArgumentNullException.ThrowIfNull(containerId);
        lock (s_table)
        {
            return s_starts.GetValueOrDefault(containerId);
        }
    }

    private sealed class StartHold(string containerId) : IDisposable
    {
        private int _ended;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _ended, 1) != 0)
            {
                return;
            }

            lock (s_table)
            {
                if (--s_starts[containerId] == 0)
                {
                    s_starts.Remove(containerId);
                }
            }
        }
    }

    /// <summary>Ends every job of <paramref name="containerId"/> (a profile delete: its processes may hold the container's <c>Temp</c>); how many.</summary>
    public static int TerminateJobsOf(string containerId)
    {
        ArgumentNullException.ThrowIfNull(containerId);
        lock (s_table)
        {
            int ended = 0;
            foreach (var entry in s_entries.Values.Where(entry => ContainerOf(entry) == containerId))
            {
                if (EmbeddedLlm.ChildJob.Terminate(entry.Job, 1))
                {
                    ended++;
                }
            }

            return ended;
        }
    }

    /// <summary>How many jobs the table holds (the tests').</summary>
    internal static int Count
    {
        get
        {
            lock (s_table)
            {
                return s_entries.Count;
            }
        }
    }

    private static string? ContainerOf(Entry entry) => entry.Containment.Prepared?.ContainerId;

    // ── The port's messages ──────────────────────────────────────────────────

    /// <summary><c>JOB_OBJECT_MSG_ACTIVE_PROCESS_LIMIT</c>.</summary>
    internal const uint MessageActiveProcessLimit = 3;

    /// <summary><c>JOB_OBJECT_MSG_ACTIVE_PROCESS_ZERO</c>.</summary>
    internal const uint MessageActiveProcessZero = 4;

    /// <summary><c>JOB_OBJECT_MSG_NEW_PROCESS</c>.</summary>
    internal const uint MessageNewProcess = 6;

    /// <summary><c>JOB_OBJECT_MSG_JOB_MEMORY_LIMIT</c>.</summary>
    internal const uint MessageJobMemoryLimit = 10;

    /// <summary><c>JOB_OBJECT_MSG_NOTIFICATION_LIMIT</c>.</summary>
    internal const uint MessageNotificationLimit = 11;

    /// <summary>
    /// One message from the port (its thread calls this): <paramref name="key"/> the table id, <paramref name="value"/> the process id where
    /// the message names one. A message for an unknown key is dropped (its job has closed). Messages climb the job chain, so a count message
    /// may be about a program's own nested job: our job's state is read from our job, never inferred from a message.
    /// </summary>
    internal static void OnMessage(uint message, long key, int value)
    {
        Entry? entry;
        lock (s_table)
        {
            s_entries.TryGetValue(key, out entry);
        }

        if (entry is null)
        {
            return;
        }

        switch (message)
        {
            case MessageNewProcess:
                OnNewProcess(entry, value);
                break;
            case MessageNotificationLimit:
                RecordLimit(entry, ShellLimitHit.MemoryNear);
                break;
            case MessageJobMemoryLimit:
                RecordLimit(entry, ShellLimitHit.Memory);
                break;
            case MessageActiveProcessLimit:
                RecordLimit(entry, ShellLimitHit.Processes);
                break;
            case MessageActiveProcessZero:
                OnZero(entry);
                break;
        }
    }

    private static void RecordLimit(Entry entry, ShellLimitHit hit)
    {
        lock (s_table)
        {
            // The hard cap outranks the near notice, and the process cap stands once set.
            if (entry.Limit is null || (entry.Limit == ShellLimitHit.MemoryNear && hit == ShellLimitHit.Memory))
            {
                entry.Limit = hit;
            }
        }

        DiagnosticLog.Info(ShellKinds.Category, $"{entry.Id}: {ShellText.LimitNote(hit)}");
    }

    private static void OnZero(Entry entry)
    {
        if (ContainerOf(entry) is not { } container)
        {
            return;
        }

        bool emptied;
        lock (s_table)
        {
            // 2026-12-03 (the review's #46): the job's own read under the table's lock, behind the entry still being there, as OnNewProcess's
            // terminate: a close on another thread can't slip a CloseHandle (and a reused handle value) between the lookup and the read.
            if (!s_entries.ContainsValue(entry) || EmbeddedLlm.ChildJob.HoldsProcesses(entry.Job))
            {
                return;
            }

            emptied = !s_entries.Values.Any(other => ContainerOf(other) == container && EmbeddedLlm.ChildJob.HoldsProcesses(other.Job));
        }

        if (emptied)
        {
            ContainerEmptied?.Invoke(container, entry.Containment.Isolation?.ProfileFolder);
        }
    }

    private static void OnNewProcess(Entry entry, int pid)
    {
        bool first;
        lock (s_table)
        {
            if (entry.ShellPid is { } shell)
            {
                first = pid == shell;
            }
            else
            {
                first = !entry.SeenFirst;
                entry.SeenFirst = true;
            }
        }

        // The shell, whose line the police judged (by its pid when known, else the job's first process); and with the watch off nothing is opened or read.
        if (first || entry.Containment.Watch is not { } police || Processes is not { } processes)
        {
            return;
        }

        var read = processes.Read(pid, entry.Job);
        if (read.Program is null || read.CommandLine is null)
        {
            DiagnosticLog.Debug(ShellKinds.Category, ShellText.WatchUnreadLogLine(entry.Id, pid, read.Why));
            return;
        }

        string program = Path.GetFileName(read.Program);
        DiagnosticLog.Debug(ShellKinds.Category, ShellText.WatchSawLogLine(entry.Id, program, ToolRedaction.Text(read.CommandLine)));
        if (Judge(read.CommandLine, program, police, entry.Containment.Request ?? new CommandRequest("shell", entry.Id, [])) is not { } hit)
        {
            return;
        }

        // The reason first, then the terminate, under the table's lock: whoever sees the exit sees why, and a close on another thread can't
        // slip a CloseHandle (and a reused handle value) between the lookup and the terminate.
        lock (s_table)
        {
            if (!s_entries.ContainsValue(entry))
            {
                return;
            }

            entry.Hit = hit;
            EmbeddedLlm.ChildJob.Terminate(entry.Job, 1);
        }
    }

    /// <summary>
    /// The line-level police over one started program's command line (pure but for the police's own facts): the forbidden strings, the SQLite,
    /// server-database and admin tripwires (a null guard skips its family, as the police do), and the trusted files' tripwire for the app's home
    /// and the install folder alone: git, MSBuild and SourceLink start grandchildren naming <c>.git</c> and the project's files all the time, so
    /// those findings would stop ordinary builds. Not the path police (build tools pass outside paths). Each hit logs as the police do, redacted.
    /// </summary>
    internal static WatchHit? Judge(string line, string program, ShellWatchPolice police, CommandRequest request)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(police);
        ArgumentNullException.ThrowIfNull(request);
        if (ForbiddenStrings.Find(line, police.Forbidden) is { } forbidden)
        {
            DiagnosticLog.Info(ShellKinds.Category, ToolRedaction.Text(ShellText.ForbiddenLogLine(request, forbidden, program)));
            return new WatchHit("forbidden", forbidden, program, ShellText.Forbidden, ShellText.ForbiddenShown(forbidden, program, stopped: true));
        }

        if (police.Databases is { } databases && SqlitePolice.Find(line, script: false, databases) is { } sqlite)
        {
            var (result, shown) = ShellText.FileDatabasePoliced(request, databases, sqlite, program);
            return new WatchHit("sqlite", sqlite, program, result, ShellText.Stopped(shown));
        }

        if (police.Servers is { } servers && ServerDatabasePolice.Find(line, servers) is { } server)
        {
            DiagnosticLog.Info(ShellKinds.Category, ToolRedaction.Text(ShellText.ServerDatabaseLogLine(request, server.Family, server.Token, program)));
            return new WatchHit(server.Family, server.Token, program, ShellText.ServerDatabasePoliced(ServerDatabasePolice.FamilyOf(servers, server.Family)), ShellText.Stopped(ShellText.ServerDatabaseShown(server.Family, server.Token, program)));
        }

        if (police.Admin is { } admin && AdminPolice.Find(line, admin) is { } changed)
        {
            DiagnosticLog.Info(ShellKinds.Category, ToolRedaction.Text(ShellText.AdminLogLine(request, changed.Family, changed.Token, program)));
            return new WatchHit(changed.Family, changed.Token, program, ShellText.AdminPoliced(changed.Family), ShellText.Stopped(ShellText.AdminShown(changed.Family, changed.Token, program)));
        }

        if (police.Trusted is { } trusted && TrustedFilesPolice.Find(line, trusted, out var finding) is { } named && IsAppFolderFinding(named, finding))
        {
            DiagnosticLog.Info(ShellKinds.Category, ToolRedaction.Text(ShellText.TrustedLogLine(request, named, program)));
            return new WatchHit("trusted", named, program, ShellText.TrustedPolicedFor(named, finding), ShellText.Stopped(ShellText.TrustedShown(named, program, finding)));
        }

        return null;
    }

    /// <summary>Whether a trusted-files finding is the app's own folders (the install, a folder holding it or the home, or a word naming the home) rather than <c>.git</c>, <c>.neon</c>, <c>.claude</c>, <c>.mcp.json</c> or the project file.</summary>
    internal static bool IsAppFolderFinding(string token, TrustedFinding finding)
    {
        if (finding is TrustedFinding.Install or TrustedFinding.HoldsAppFolder)
        {
            return true;
        }

        if (finding != TrustedFinding.Trusted)
        {
            return false;
        }

        var parts = token.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        bool projectNamed = parts.Any(part => part.Equals(".git", StringComparison.OrdinalIgnoreCase) || part.Equals(".neon", StringComparison.OrdinalIgnoreCase)
            || part.Equals(".claude", StringComparison.OrdinalIgnoreCase) || part.EndsWith(".mcp.json", StringComparison.OrdinalIgnoreCase)
            || part.Equals(".mcp.json", StringComparison.OrdinalIgnoreCase)
            || Llm.ProjectFile.FileNames.Any(name => part.Equals(name, StringComparison.OrdinalIgnoreCase)));
        return !projectNamed;
    }
}
